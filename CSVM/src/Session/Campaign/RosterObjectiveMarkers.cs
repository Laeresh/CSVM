using System;
using System.Collections.Generic;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using Godot;

namespace CSVM.Session.Campaign;

/// <summary>The objective markers a mission authors on its roster blocks (aiv slot 37), not through a <c>targets.zrd</c>
/// entry. The spawn stamps the marker onto the block's aircraft. This is the record of which blocks carry one, and what
/// the script's label writes and retirements then do to it.</summary>
internal sealed class RosterObjectiveMarkers
{
    private readonly ObjectiveScript _script;
    private readonly IReadOnlyDictionary<string, FlightController> _roster;
    private readonly Func<ObjectiveGraph?> _graph;
    private readonly Dictionary<string, string> _booked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Nothing is booked yet. <paramref name="roster"/> is the live aircraft by block name, and
    /// <paramref name="graph"/> answers null before the objectives run.</summary>
    public RosterObjectiveMarkers(ObjectiveScript script, IReadOnlyDictionary<string, FlightController> roster, Func<ObjectiveGraph?> graph)
    {
        _script = script;
        _roster = roster;
        _graph = graph;
    }

    /// <summary><see cref="CampaignDirector.RosterObjectiveMarkers"/>.</summary>
    public IReadOnlyDictionary<string, string> Booked => _booked;

    /// <summary>The message table the labels resolve against. Without one every label is blank.</summary>
    public Messages? Strings { get; set; }

    /// <summary>Books a spawned block's own objective-target flag and label under its roster name, as
    /// <c>targets.zrd</c>'s objective-flagged entries are known by their target key.</summary>
    public void Register(string name, RosterSpawnPlan spawn)
    {
        if (spawn.ObjectiveTarget && spawn.HelpLabel != null)
        {
            _booked[name] = spawn.HelpLabel;
        }

        // A bay launch can arrive AFTER the script wrote its label. C5/M04 sets Miles's to Destroy
        // and only then credits the generator that builds him. The launch is booked under the very
        // name the write used (block 'stihellhound_5_7' launches as 'stihellhound_5_eg0').
        ApplyLabel(name);
    }

    /// <summary>Every <c>SET_HELP_LABEL</c> over an aircraft that carries its own marker. The script's category outranks
    /// the block's slot 39. The aeroplane owns the resolved string, so the write lands on it once here and no pane reads
    /// the graph for it.</summary>
    public void ApplyLabels()
    {
        if (_graph() is not { } graph)
        {
            return;
        }

        foreach (var key in graph.HelpLabels.Keys)
        {
            ApplyLabel(key);
        }
    }

    /// <summary>A completing objective's <c>REMOVE_OBJECTIVE_TARGET</c>, which retires a block's marker as it retires a
    /// <c>targets.zrd</c> site. CM11's OBJECTIVE1 does this to both stunt planes when the follow ends. The stamp is the
    /// aeroplane's, so it is cleared once here.</summary>
    public void Retire(int number)
    {
        foreach (var def in _script.Objectives)
        {
            if (def.Number != number)
            {
                continue;
            }

            foreach (var target in def.RemoveObjectiveTarget)
            {
                _booked.Remove(target.Key);
                if (_roster.TryGetValue(target.Key, out var rig) && GodotObject.IsInstanceValid(rig))
                {
                    rig.Objective = rig.Objective with { Stands = false };
                }
            }
        }
    }

    private void ApplyLabel(string name)
    {
        if (_graph() is not { } graph
            || !graph.HelpLabels.TryGetValue(name, out var key)
            || !_roster.TryGetValue(name, out var rig)
            || !GodotObject.IsInstanceValid(rig)
            || !rig.Objective.Stands)
        {
            return;
        }

        // A blank write is how a mission clears a label. An unresolved key printed verbatim is right
        // for a readout and wrong for a marker. Both read as no label at all.
        string text = Strings == null || string.IsNullOrWhiteSpace(key) ? "" : Strings.Get(key).Trim();
        string? label = text.Length == 0 || text.StartsWith("MSG_", StringComparison.Ordinal) ? null : text;
        rig.Objective = rig.Objective with { Category = label, CategoryId = TargetRef.CategoryOf(key) };
    }
}
