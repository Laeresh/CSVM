using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Session.InstantAction;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A <see cref="Scenario"/> as the sortie a career flies. It starts from the spec <see cref="MissionGenerator.Generate"/> made for the
/// scenario's contract. The scenario's flights become the enemies, and placed <see cref="ScenarioPlacement.Here"/> its markers move the
/// start and the targets. A unique contract flies its preset this way through <see cref="UniqueContracts.ScenarioOf"/>.
/// </summary>
public static class ScenarioMission
{
    /// <summary><paramref name="spec"/>, generated for <paramref name="scenario"/>'s job, flying the scenario. Placed here, its
    /// <see cref="Placed"/> markers move the start and the targets. Its enemy flights, if any, replace the generated enemies but an
    /// ace's, that too when a flight marked ace leads with its own (<see cref="MissionSpec.Ace"/>). Wave 1 rings the centre (or the enemy hull); each later wave is a reserve stage joining on the trigger counted from the wave before. A patrol's every wave is a primary, an exhibition's first; every other job keeps its generated objectives. A
    /// generated scenario with no flight, a preset's duel, is <paramref name="spec"/> itself.</summary>
    public static MissionSpec Fly(MissionSpec spec, Scenario scenario, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(tunes);
        if (scenario.Placement == ScenarioPlacement.Here)
        {
            spec = Placed(spec, scenario.Markers);
        }

        if (scenario.Enemies.Count == 0)
        {
            return spec;
        }

        var hub = spec.EnemyZeppelin?.Position ?? spec.Centre;
        float bearing = MathF.Atan2(spec.PlayerStart.X - spec.Centre.X, spec.PlayerStart.Z - spec.Centre.Z);
        var flights = Flights(scenario, tunes).ToList();
        int first = flights.Count(f => f.Wave == EnemyWave.Initial);
        var named = flights.Where(f => f.Ace).Select(f => NamedAce(f.Airframe, f.Skill, f.Militia, f.AceName, f.Value)).FirstOrDefault();
        var enemies = flights.Select((f, i) =>
        {
            if (f.Wave != EnemyWave.Initial)
            {
                return MissionGenerator.Reserve(f.Airframe, f.Skill, f.Value, spec.Centre, bearing, tunes) with
                { Faction = f.Faction, Livery = f.Militia, Stage = f.Stage, Stats = f.Stats, Ace = f.Ace };
            }

            float angle = (float)(Math.Tau * i / first);
            var at = hub + new Vector3(tunes.DefenderRing * MathF.Sin(angle), 0f, tunes.DefenderRing * MathF.Cos(angle));
            at.Y = Mathf.Max(hub.Y, tunes.MinStartAltitude);
            return new EnemyFlight(f.Airframe, f.Skill, at, Mathf.RadToDeg(angle) + 90f, null, EnemyWave.Initial, f.Value, f.Ace, Faction: f.Faction, Livery: f.Militia, Stats: f.Stats);
        }).Concat(named == null ? spec.Enemies.Where(e => e.Ace) : Enumerable.Empty<EnemyFlight>()).ToList();
        bool reserve = enemies.Any(e => e.Wave == EnemyWave.Reserve);
        var objectives = scenario.Job switch
        {
            JobType.Patrol when reserve => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Reserve) },
            JobType.Patrol or JobType.Exhibition => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true) },
            _ => spec.Objectives,
        };
        return spec with
        {
            Ace = named ?? spec.Ace,
            Enemies = enemies,
            Objectives = objectives,
            ReserveTrigger = scenario.LaterWavesJoinWhen,
            ReserveDelaySeconds = scenario.DelaySeconds ?? spec.ReserveDelaySeconds,
            Spent = enemies.Sum(e => e.Value) + (spec.EnemyZeppelin != null ? tunes.ZeppelinHullValue : 0),
        };
    }

    /// <summary><paramref name="spec"/> with <paramref name="markers"/> placing it. The first start marker is the flight's start at the
    /// generated start's height, nosed at the centre. Each target marker is a <see cref="MissionGenerator.TargetPrefabs"/> dump at site 0,
    /// replacing every generated target, pad and settlement; their middle is the centre. A kind no marker gives stays as generated.</summary>
    public static MissionSpec Placed(MissionSpec spec, IReadOnlyList<ScenarioMarker> markers)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(markers);

        // shortcut: every target is the first dump prefab and other marker kinds are unread. B15 adds site ids, headings, heights and ground checks.
        var targets = markers.Where(m => m.Kind == ScenarioMarkerKind.Target)
            .Select(m => new TargetPlacement(MissionGenerator.TargetPrefabs[0], (float)m.X, (float)m.Z, 0)).ToList();
        if (targets.Count > 0)
        {
            spec = spec with
            {
                Targets = targets,
                Pads = Array.Empty<PadSite>(),
                Settlement = null,
                Centre = new Vector3(targets.Average(t => t.X), spec.Centre.Y, targets.Average(t => t.Z)),
            };
        }

        var start = markers.FirstOrDefault(m => m.Kind == ScenarioMarkerKind.Start);
        var at = start == null ? spec.PlayerStart : new Vector3((float)start.X, spec.PlayerStart.Y, (float)start.Z);
        return start == null && targets.Count == 0 ? spec : spec with { PlayerStart = at, PlayerHeadingDeg = MissionGenerator.HeadingTo(at, spec.Centre) };
    }

    /// <summary>The tier a flight rated by <paramref name="stats"/> is valued at. It is the tier whose flown rating is nearest the mean of the
    /// ratings set, the higher on a tie. A tier flies <see cref="Opposition.RatingOf"/> shifted by its <see cref="Opposition.DifficultyOf"/>: 1, 3, 7, 9.</summary>
    public static SkillTier TierOf(AiSkillVector stats)
    {
        int mean = InstantActionRuntime.RepresentativeRating(stats);
        return Enum.GetValues<SkillTier>().OrderBy(t => Math.Abs(Difficulty.ShiftRating(Opposition.RatingOf(t), Opposition.DifficultyOf(t)) - mean))
            .ThenByDescending(t => t).First();
    }

    // Every plane of the scenario's enemy flights, wave by wave in file order. Wave 1 is the initial one. Every later wave is a reserve stage
    // by its rank among the later waves, so a missing wave 2 leaves no empty stage.
    // A plane's airframe is its name's stock id and its value the generator's at its tier (TierOf for stats).
    // Its paint is its militia's and its faction the livery's. The lead plane of the first flight marked ace is the ace.
    internal static IEnumerable<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave, string? Faction, string? Militia, int Stage, AiSkillVector? Stats, bool Ace, string? AceName)> Flights(
        Scenario scenario, CareerTunes tunes)
    {
        var later = scenario.Enemies.Select(f => f.Wave).Where(w => w > 1).Distinct().Order().ToList();
        var ace = scenario.Enemies.FirstOrDefault(f => f.Ace);
        return scenario.Enemies.OrderBy(f => f.Wave).SelectMany(f => Enumerable.Range(0, f.Count).Select(k =>
        {
            int airframe = AirframeOf(f.Plane);
            var skill = f.Skill ?? TierOf(f.Stats ?? default);
            return (airframe, skill, (int)Math.Round(MissionGenerator.PlaneValue(airframe) * tunes.SkillFactors[(int)skill]),
                f.Wave == 1 ? EnemyWave.Initial : EnemyWave.Reserve, f.Militia is { } m ? UniqueContracts.FactionOf(m) : null, f.Militia, Math.Max(0, later.IndexOf(f.Wave)),
                f.Skill == null ? f.Stats : null, ReferenceEquals(f, ace) && k == 0, f.AceName);
        }));
    }

    // A plane's stock airframe: its own, or a loaded plane mod's parent, which Scenario.Read checked it flies as. A mod the session has
    // since lost has none, and throws as an unknown plane would.
    private static int AirframeOf(string plane)
    {
        var airframes = Mech3.InstantAction.Airframes;
        string stock = airframes.Any(a => a.Name == plane) ? plane
            : airframes.FirstOrDefault(a => string.Equals(a.Node, ModPlanes.Current.Find(plane)?.KindOf, StringComparison.OrdinalIgnoreCase)).Name ?? plane;
        return Enumerable.Range(0, airframes.Count).First(i => airframes[i].Name == stock);
    }

    // A scenario's named ace, flown as the career flies a rolled one (RolledAce). Its four skills are its tier's rating. It wears its
    // militia's paint, or with none the first militia flying its plane. A flight rated by stats flies those instead (Opposition).
    private static RolledAce NamedAce(int airframe, SkillTier skill, string? militia, string? name, int value) =>
        new(name ?? RolledAce.Unnamed, airframe, militia ?? RolledAce.MilitiasFlying(airframe)[0], Enumerable.Repeat(Opposition.RatingOf(skill), 4).ToArray(), PilotTraits.None, value);
}
