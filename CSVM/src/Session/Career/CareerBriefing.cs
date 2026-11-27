using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A short briefing in the campaign's manner, written from a <see cref="MissionSpec"/>. It names the
/// job and threat, where the area lies from the start, and the opposition by wave. Then the reserve's
/// release, the targets with their flak, and the objectives. Engine-free, so the text is
/// unit-tested; the session logs it and the flight check shows it.
/// </summary>
public static class CareerBriefing
{
    private static readonly string[] CompassPoints =
        { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

    /// <summary>The briefing, one sentence a line.</summary>
    public static IReadOnlyList<string> Lines(MissionSpec spec)
    {
        var to = spec.Centre - spec.PlayerStart;
        float bearing = Bearing(to);
        float km = new Vector2(to.X, to.Z).Length() / 1000f;
        int first = spec.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        int reserve = spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve);
        var lines = new List<string>
        {
            spec.Job == JobType.Defence
                ? Inv($"Base defence, threat {spec.Threat} of 5: raiders are closing in on the zeppelin.")
                : Inv($"{spec.Job} contract, threat {spec.Threat} of 5."),
            Inv($"The area lies {km:0.0} km {CompassPoint(bearing)} of your start, bearing {bearing:000}."),
            spec.Job switch
            {
                JobType.Patrol => Inv($"{first} enemy aircraft on the patrol route."),
                JobType.Defence => Inv($"{first} raiders in the first wave."),
                _ => Inv($"{first} enemy aircraft defending the targets."),
            },
        };
        if (reserve > 0)
        {
            lines.Add(spec.ReserveTrigger switch
            {
                ReserveTrigger.TimeElapsed => Inv($"A reserve of {reserve} aircraft comes in {spec.ReserveDelaySeconds} seconds after the start, or as soon as the first wave is down."),
                ReserveTrigger.HalfFirstWaveDown => Inv($"A second wave of {reserve} raiders comes in once half the first is down."),
                _ => Inv($"A reserve of {reserve} aircraft comes in once the first target is destroyed."),
            });
        }

        var targets = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
            .GroupBy(t => t.Prefab)
            .Select(g => Noun(g.Key, g.Count()))
            .ToList();
        int flak = spec.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab);
        if (targets.Count > 0)
        {
            lines.Add(flak > 0
                ? Inv($"Targets: {string.Join(", ", targets)}, guarded by {Noun(MissionGenerator.FlakPrefab, flak)}.")
                : Inv($"Targets: {string.Join(", ", targets)}."));
        }

        lines.AddRange(spec.Objectives.Select(o => $"{(o.Primary ? "Primary" : "Secondary")}: {Objective(o)}."));
        return lines;
    }

    /// <summary>What <paramref name="objective"/> asks, in the briefing's words.</summary>
    public static string Objective(MissionObjective objective) => objective.Kind switch
    {
        ObjectiveKind.DestroyTargets => "destroy every ground target",
        _ => objective.Wave == EnemyWave.Reserve ? "shoot down the reserve fighters" : "shoot down the enemy fighters",
    };

    // Degrees clockwise from north, which is world -Z: the compass tape's convention.
    private static float Bearing(Vector3 to) =>
        Mathf.PosMod(Mathf.RadToDeg(MathF.Atan2(to.X, -to.Z)), 360f);

    private static string CompassPoint(float bearing) =>
        CompassPoints[(int)MathF.Round(bearing / 45f) % CompassPoints.Length];

    // A prefab id as a counted noun: "supply_dump" twice reads "2 supply dumps".
    private static string Noun(string prefab, int count)
    {
        string name = prefab.Replace('_', ' ');
        string plural = count == 1 ? name : name.EndsWith('y') ? name[..^1] + "ies" : name + "s";
        return Inv($"{count} {plural}");
    }

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
