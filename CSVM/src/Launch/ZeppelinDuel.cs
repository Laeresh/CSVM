using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;
using static System.FormattableString;

namespace CSVM.Launch;

/// <summary>
/// Runs <c>--zeppelin-duel=</c>: each hull fights on its own team, broadside engaged and guns awake. The flown plane is
/// held out of it, neutral and unhurt. It logs the parts each hull loses as they go. Once a hull
/// dies or the cap runs out it logs one <c>duel-result</c> line and quits. A scratch report for tuning, read by
/// <c>scripts/ZeppelinDuels.ps1</c>.
/// Module entry: docs/architecture/Launch.md on src/Launch/ZeppelinDuel.cs.
/// </summary>
internal sealed partial class ZeppelinDuel : Node
{
    // How often the hulls' parts are read for losses, sim seconds.
    private const float PollS = 0.25f;

    private readonly ZeppelinDuelSpec _duel;
    private readonly ZeppelinRuntime _zeppelins;
    private readonly AnimRuntime _world;
    private readonly FlightController _plane;
    private readonly string?[] _nodes = new string?[2];
    private readonly Node3D?[] _hosts = new Node3D?[2];
    private readonly List<(float At, string Part)>[] _lost = { new(), new() };
    private readonly HashSet<DestructibleRegistry.Instance> _seen = new();
    private readonly float[] _reach = new float[2];
    private float _time;
    private float _poll;
    private double _from;
    private bool _started;
    private bool _done;

    /// <summary>A duel over <paramref name="zeppelins"/>' first two hulls in <paramref name="world"/>, holding <paramref name="plane"/>.</summary>
    public ZeppelinDuel(ZeppelinDuelSpec duel, ZeppelinRuntime zeppelins, AnimRuntime world, FlightController plane)
    {
        (_duel, _zeppelins, _world, _plane) = (duel, zeppelins, world, plane);
        Name = "zeppelin_duel";
        // Without a window Godot sleeps this long every frame, which halves a duel table's pace.
        OS.LowProcessorUsageModeSleepUsec = 0;
    }

    // ⚠ Never on the physics tick. The wall clock paces it, so one duel would give another time each run.
    public override void _Process(double delta)
    {
        if (_done)
            return;
        if (!_started)
        {
            Start();
            if (_done)
                return;
        }

        // The session's sim clock, which a det run steps apart from the frame's delta.
        _time = (float)((GameClock.Current?.Time ?? 0.0) - _from);
        if (_time >= _poll)
        {
            _poll = _time + PollS;
            ReadLosses();
        }

        bool deadA = _zeppelins.IsDead(_nodes[0]!), deadB = _zeppelins.IsDead(_nodes[1]!);
        if (deadA || deadB || _time >= _duel.CapS)
        {
            ReadLosses();
            string winner = deadA == deadB ? "draw" : deadA ? _duel.B : _duel.A;
            Finish(Invariant($"winner={winner} ttk={(deadA || deadB ? _time.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "-")} ")
                + $"a_dead={deadA} b_dead={deadB} a_engines_dead={_zeppelins.EnginesDead(_nodes[0]!)} b_engines_dead={_zeppelins.EnginesDead(_nodes[1]!)} "
                + Invariant($"a_health={HealthLeft(0):0.00} b_health={HealthLeft(1):0.00} a_gun_m={_reach[0]:0} b_gun_m={_reach[1]:0} a_bounced={_zeppelins.ArmorBlocked(_nodes[1]!)} b_bounced={_zeppelins.ArmorBlocked(_nodes[0]!)} ") + $"a_lost={_lost[0].Count} b_lost={_lost[1].Count} a_first={First(_lost[0])} b_first={First(_lost[1])}");
        }
    }

    // The first five losses as part@seconds, joined by semicolons.
    private static string First(List<(float At, string Part)> lost) =>
        lost.Count == 0 ? "-" : string.Join(";", lost.Take(5).Select(l => Invariant($"{l.Part}@{l.At:0.0}")));

    // The two hulls on their teams with everything firing, the plane held neutral where it is and unhurt.
    private void Start()
    {
        _started = true;
        _from = GameClock.Current?.Time ?? 0.0;
        for (int i = 0; i < 2; i++)
        {
            _nodes[i] = _zeppelins.NodeAt(i);
            _hosts[i] = _nodes[i] == null ? null : _world.FindNodes(_nodes[i]!).FirstOrDefault();
        }

        if (_hosts.Any(h => h == null))
        {
            Finish("winner=none error=two-hulls-not-built");
            return;
        }

        (_plane.Team, _plane.Damage, _plane.Held) = (AimAssist.NeutralTeam, null, true);
        _plane.PlaceHeld(_plane.WorldPosition, _plane.WorldPosition - _plane.Attitude.Z);
        for (int i = 0; i < 2; i++)
        {
            _zeppelins.SetTeam(_nodes[i]!, i == 0 ? AimAssist.PlayerTeam : Session.InstantAction.InstantActionRuntime.EnemyTeam);
            _zeppelins.SetCannonsEngaged(_nodes[i]!, true, "the duel");
            _zeppelins.WakeTurrets(_nodes[i]!, "the duel");

            // How far the hull's guns see, since past it they never fire at the other hull.
            var parts = new List<HullPart>();
            _zeppelins.CollectHullParts(i, parts);
            var reach = parts.Select(p => p.Source).OfType<TurretController>().Distinct().Select(t => t.Def.DetectionRange).ToList();
            _reach[i] = reach.Count > 0 ? reach.Max() : 0f;
            Log.Info("world", $"duel: {_nodes[i]} has {reach.Count} gun turret(s), detection range {(reach.Count > 0 ? $"{reach.Min():0}-{reach.Max():0}" : "-")} m");
        }
    }

    // The share of hull i's part pools left, so a draw still says who took the worse of it.
    private float HealthLeft(int i)
    {
        var parts = _world.Destructibles.All.Where(p => _hosts[i]!.IsAncestorOf(p.DamageNode)).ToList();
        float max = parts.Sum(p => p.MaxHealth);
        return max > 0f ? parts.Sum(p => Mathf.Max(p.Health, 0f)) / max : 0f;
    }

    // Every part of either hull newly destroyed, named by the hull's own child it hangs under.
    private void ReadLosses()
    {
        foreach (var part in _world.Destructibles.All)
        {
            if (part.Status != DestructibleRegistry.State.Destroyed || _seen.Contains(part))
                continue;
            for (int i = 0; i < 2; i++)
            {
                if (!_hosts[i]!.IsAncestorOf(part.DamageNode))
                    continue;
                _seen.Add(part);
                // A class's gun site carries its part's name, since every site is built of the same node names.
                Node3D node = part.DamageNode;
                string? site = null;
                for (; node.GetParent() is Node3D parent && parent != _hosts[i]; node = parent)
                    site ??= node.HasMeta("part") ? node.GetMeta("part").AsString() : null;
                string name = site ?? (node.HasMeta("part") ? node.GetMeta("part").AsString() : BuiltNode.NameOf(node));
                _lost[i].Add((_time, name));
                Log.Info("world", $"duel: {_nodes[i]} lost {name} at {_time:0.0} s");
            }
        }
    }

    private void Finish(string result)
    {
        _done = true;
        Log.Info("world", $"duel-result a={_duel.A} b={_duel.B} range={_duel.RangeM:0} cap={_duel.CapS:0} t={_time:0.0} {result}");
        GetTree().Quit();
    }
}
