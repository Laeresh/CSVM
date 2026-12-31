using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Rigs;
using CSVM.Session.Objectives;
using CSVM.Utils;

namespace CSVM.Session.Campaign;

/// <summary>The loss of a campaign mission by its humans' deaths, for the <see cref="CampaignDirector"/>. It holds who
/// of the field is down, and says when the last of them ends the mission.</summary>
internal sealed class CampaignFieldLoss
{
    private readonly Func<IReadOnlyList<FlightController>?> _humans;
    private readonly Func<ObjectiveGraph?> _graph;

    // The death wiring and the loss latch, both keyed by SEAT (the rig's PlayerIndex) rather than
    // by aircraft or by place in the field. A 967 swap rebuilds one seat's aeroplane, and a death
    // in the new one counts too. A guest that leaves drops out of the field and shifts every place
    // after it. The seat is what stays down once it has.
    private readonly Dictionary<int, FlightController> _wiredTo = new();
    private readonly HashSet<int> _seatsDown = new();
    private bool _lost;

    /// <summary>The rule over the field <paramref name="humans"/> answers, null before the world is up, and the mission's
    /// objectives.</summary>
    public CampaignFieldLoss(Func<IReadOnlyList<FlightController>?> humans, Func<ObjectiveGraph?> graph)
    {
        _humans = humans;
        _graph = graph;
    }

    /// <summary><see cref="CampaignDirector.EndsOnPlayerDeath"/>.</summary>
    public bool EndsMission { get; set; } = true;

    /// <summary>What a downed human does while others still fly.</summary>
    public Action<FlightController>? BeginSpectate { get; set; }

    /// <summary>Subscribes every human's death, on the first step that finds that seat's aircraft, since the flight rigs
    /// are built after the director's <c>Attach</c>. Wired by identity per seat, so a 967 swap's new aeroplane is hooked
    /// as well.</summary>
    public void Wire()
    {
        var humans = _humans();
        if (humans == null)
        {
            return;
        }

        foreach (var human in humans)
        {
            int seat = human.PlayerIndex;
            if (_wiredTo.TryGetValue(seat, out var wired) && ReferenceEquals(human, wired))
            {
                continue;
            }

            bool first = wired == null;
            _wiredTo[seat] = human;
            human.Downed += (_, _) => OnDowned(seat, human);
            // Set on the seat's first aeroplane only: a 967 swap's new one carries the rule over.
            if (first)
            {
                human.Rule = RespawnRule.Campaign;
            }
        }
    }

    /// <summary>Loses the mission once every human still in the field is down. The last death reaches that. So does the
    /// last flying guest leaving a field whose other seats are down, which raises no death at all.</summary>
    public void Decide()
    {
        if (_seatsDown.Count == 0 || _graph() is not { } graph)
        {
            return;
        }

        var (seats, down) = FieldDown();
        if (down < seats || !graph.NotifyPlayerLost())
        {
            return;
        }

        _lost = true;
        Log.Info("core", $"campaign: the last of {seats} human aircraft is lost, the objectives stop, and the mission ends where the wreck does");
    }

    /// <summary>The second stage. A hull that is still falling has not landed yet, and that is the whole of the delay
    /// between the kill and the debrief. With N humans that is N wrecks, and the wait is for the last of
    /// them.</summary>
    public void Step()
    {
        if (!_lost || _graph() is not { } graph)
        {
            return;
        }

        foreach (var human in _humans()!)
        {
            if (human.WreckFalling)
            {
                return;
            }
        }

        _lost = false;
        graph.EndAfterPlayerLost();
    }

    // Losing the aircraft loses the mission, in the original's two stages: the death stops the
    // objectives, and the wreck reaching the ground reaches the debrief. With a human field it is
    // the LAST seat's death that stops them, and an earlier one only takes that human out of the
    // flight. The downed pilot does not respawn, and the survivors fly on. ⚠ Read the aircraft's own Downed
    // report, which is raised once per real death, never an altitude. A campaign pilot under the
    // world reports one too, since the backstop crashes it (docs/verification.md INSTR-22).
    private void OnDowned(int seat, FlightController human)
    {
        // --no-crash-loss is a debugging session flying on past a crash. The wreck is NOT pinned and R
        // still flies it again, so taking the pane would leave that pilot blind.
        if (!EndsMission || !_seatsDown.Add(seat))
        {
            return;
        }

        // Pinned on every seat's death, the last included: no seat that loses its aircraft flies
        // again, and the HUD's respawn prompt reads the same pin.
        human.CrashIsFinal = true;

        var (seats, down) = FieldDown();
        if (down < seats)
        {
            BeginSpectate?.Invoke(human);
            Log.Info("core", $"campaign: seat {seat + 1} is lost, spectating; {seats - down} of {seats} human(s) still flying");
            return;
        }

        Decide();
    }

    // The human field's size now, and how many of its seats are down. A seat that left is out of
    // both counts.
    private (int Seats, int Down) FieldDown()
    {
        if (_humans() is not { } humans)
        {
            return (1, _seatsDown.Count);
        }

        int down = 0;
        foreach (var human in humans)
        {
            if (_seatsDown.Contains(human.PlayerIndex))
            {
                down++;
            }
        }

        return (humans.Count, down);
    }
}
