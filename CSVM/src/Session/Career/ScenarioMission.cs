using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A <see cref="Scenario"/> as the sortie a career flies. It starts from the spec <see cref="MissionGenerator.Generate"/> made for the
/// scenario's contract. The scenario's flights become the enemies, and placed <see cref="ScenarioPlacement.Here"/> its markers move the
/// start and the targets. A unique contract flies its preset this way through <see cref="UniqueContracts.ScenarioOf"/>.
/// </summary>
public static class ScenarioMission
{
    // What an airframe's own def flies where a flight leaves a rating open, the P_Wingman record (docs/formats/vehicle.md "The def's pilot").
    // The career builds a sortie without the extracted data, so the value stands here and a test holds it to the shipped defs.
    internal const int OwnRating = 4;
    internal const int OwnQuickDraw = 2;

    /// <summary><paramref name="spec"/>, generated for <paramref name="scenario"/>'s job, flying the scenario. Placed here, its <see cref="Placed"/>
    /// markers move the start and the area, and <see cref="Arrive"/> then lays its waves on their legs and entries. Its enemy flights, if any, replace the
    /// generated enemies but an ace's, that too when a flight marked ace leads with its own (<see cref="MissionSpec.Ace"/>). Wave 1 rings the centre (or
    /// the enemy hull), each later wave a reserve stage joining on its <see cref="Scenario.Waves"/> trigger, else the scenario's. A patrol's every wave is a primary after its
    /// waypoints, an exhibition's the danger zones alone; every other job keeps its generated objectives. Its zeppelins and allies take the career's hulls and support flight
    /// (<see cref="Hulls"/>, <see cref="Allied"/>); a generated scenario with no flight, a preset's duel, is <paramref name="spec"/> itself.</summary>
    public static MissionSpec Fly(MissionSpec spec, Scenario scenario, CareerTunes tunes, SiteCatalogue? catalogue = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(tunes);
        spec = Hulls(spec, scenario, catalogue);
        bool here = scenario.Placement == ScenarioPlacement.Here;
        if (here)
        {
            spec = Placed(spec, scenario.Markers, tunes, catalogue);
        }

        if (scenario.Enemies.Count == 0)
        {
            return Allied(here ? Arrive(spec, scenario, tunes, catalogue) : spec, scenario, tunes);
        }

        var hub = spec.EnemyZeppelin?.Position ?? spec.Centre;
        float bearing = MathF.Atan2(spec.PlayerStart.X - spec.Centre.X, spec.PlayerStart.Z - spec.Centre.Z);
        var flights = Flights(scenario, tunes).ToList();
        int first = flights.Count(f => f.Wave == EnemyWave.Initial);
        var named = flights.Where(f => f.Ace).Select(f => NamedAce(f.Airframe, f.Skill, f.Militia, f.AceName, f.Value)).FirstOrDefault();
        // A named ace replaces the contract's alone: a co-op duel's guest aces (GuestAce) stay, one per human.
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
        }).Concat(spec.Enemies.Where(e => e.Ace && (named == null || e.GuestAce >= 0))).ToList();
        bool reserve = enemies.Any(e => e.Wave == EnemyWave.Reserve);
        var waves = scenario.Job switch
        {
            JobType.Patrol when reserve => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Reserve) },
            JobType.Patrol => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true) },
            JobType.Exhibition => new[] { new MissionObjective(ObjectiveKind.FlyZones, true) },
            _ => null,
        };
        var flown = spec with
        {
            Ace = named ?? spec.Ace,
            Enemies = enemies,
            Objectives = waves == null ? spec.Objectives : spec.Objectives.Where(o => o.Kind == ObjectiveKind.ReachWaypoint).Concat(waves).ToList(),
            ReserveTrigger = scenario.LaterWavesJoinWhen,
            ReserveDelaySeconds = scenario.DelaySeconds ?? spec.ReserveDelaySeconds,
            StageJoins = scenario.Waves is { Count: > 0 } ? StageJoins(scenario) : spec.StageJoins,
            Spent = enemies.Sum(e => e.Value) + (spec.EnemyZeppelin != null ? tunes.Contracts.ZeppelinHullValue : 0),
        };
        // After Arrive, which clears the generator's routes off the planes it places: each plane of a flight patrols its ring or net.
        var placed = here ? Arrive(flown, scenario, tunes, catalogue) : flown;
        placed = placed with { Enemies = placed.Enemies.Select((e, i) => i < flights.Count ? e with { Route = flights[i].Net, Ring = flights[i].Ring, Engage = flights[i].Engage, Leash = flights[i].Leash } : e).ToList() };
        return Allied(placed, scenario, tunes);
    }

    /// <summary><paramref name="spec"/> with the <paramref name="markers"/> its job reads (<see cref="Scenario.Reads"/>) placing it. Target and asset
    /// markers are its ground targets by id, in place of every generated target, pad and settlement. A patrol's waypoints, or a recon's or smuggling
    /// run's checkpoints with the drop last, are its route. Their middle is the centre, and the generated start, enemies and flak move with it
    /// (docs/architecture/Session.md). The first start marker is the start, nosed by its heading or at the centre. A point with no height flies at the
    /// nearest ground candidate's.</summary>
    public static MissionSpec Placed(MissionSpec spec, IReadOnlyList<ScenarioMarker> markers, CareerTunes tunes, SiteCatalogue? catalogue = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(markers);
        ArgumentNullException.ThrowIfNull(tunes);
        var area = markers.Where(m => m.Kind is not (ScenarioMarkerKind.Start or ScenarioMarkerKind.Entry) && Scenario.Reads(spec.Job, m.Kind))
            .OrderBy(m => m.Kind == ScenarioMarkerKind.Drop).ToList();
        var move = Vector3.Zero;
        if (area.Count > 0)
        {
            float x = area.Average(m => (float)m.X), z = area.Average(m => (float)m.Z);
            var centre = new Vector3(x, FlyingHeight(catalogue, x, z, tunes) ?? spec.Centre.Y, z);
            move = new Vector3(centre.X - spec.Centre.X, 0f, centre.Z - spec.Centre.Z);
            bool ground = spec.Job is JobType.Strike or JobType.GroundDefence;
            float floor = Mathf.Max(centre.Y, tunes.MinStartAltitude);
            var was = spec.Waypoints;
            var route = ground ? was : area.Select(m => Point(m.X, m.Z, null, floor)).ToList();

            Vector3 Home(Vector3 p, int k) => k >= 0 && k < was.Count ? p + Flat(route[k % route.Count] - was[k]) : p + move;
            spec = spec with
            {
                Centre = centre,
                Enemies = spec.Enemies.Select(e => e with { Position = Home(e.Position, e.Net), Net = e.Net < 0 ? e.Net : e.Net % route.Count }).ToList(),
                Targets = ground ? area.Select(m => new TargetPlacement(m.Id ?? MissionGenerator.TargetPrefabs[0], (float)m.X, (float)m.Z, 0)).ToList()
                    : spec.Targets.Select(t => Home(new Vector3(t.X, 0f, t.Z), t.Site) is var p ? t with { X = p.X, Z = p.Z, Site = t.Site % route.Count } : t).ToList(),
                Pads = ground ? Array.Empty<PadSite>() : spec.Pads,
                Settlement = ground ? null : spec.Settlement,
                Waypoints = route,
                Objectives = ground ? spec.Objectives : Enumerable.Range(0, route.Count).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k))
                    .Concat(spec.Objectives.Where(o => o.Kind != ObjectiveKind.ReachWaypoint)).ToList(),
            };
        }

        var start = markers.FirstOrDefault(m => m.Kind == ScenarioMarkerKind.Start);
        var at = start == null ? spec.PlayerStart + move : Point(start.X, start.Z, start.Height, spec.PlayerStart.Y);
        return start == null && area.Count == 0 ? spec
            : spec with { PlayerStart = at, PlayerHeadingDeg = start?.Heading is { } h ? -h : MissionGenerator.HeadingTo(at, spec.Centre) };

        Vector3 Point(double x, double z, int? height, float fallback) => new((float)x, height ?? FlyingHeight(catalogue, x, z, tunes) ?? fallback, (float)z);
    }

    /// <summary>The tier a flight rated by <paramref name="stats"/> is valued at. It is the tier whose flown rating is nearest the mean of the
    /// nine the flight flies, the higher on a tie. An unset one flies the airframe's own. A tier flies <see cref="Opposition.RatingOf"/> shifted
    /// by its <see cref="Opposition.DifficultyOf"/>: 1, 3, 7, 9.</summary>
    public static SkillTier TierOf(AiSkillVector stats)
    {
        int mean = (int)Math.Round(((stats.DareDevil ?? OwnRating) + (stats.NaturalTouch ?? OwnRating) + (stats.SixthSense ?? OwnRating)
            + (stats.DeadEye ?? OwnRating) + (stats.QuickDraw ?? OwnQuickDraw) + (stats.SteadyHand ?? OwnRating)
            + (stats.StunRecovery ?? OwnRating) + (stats.Talker ?? OwnRating) + (stats.Constitution ?? OwnRating)) / 9.0);
        return Enum.GetValues<SkillTier>().OrderBy(t => Math.Abs(Difficulty.ShiftRating(Opposition.RatingOf(t), Opposition.DifficultyOf(t)) - mean))
            .ThenByDescending(t => t).First();
    }

    // Every plane of the scenario's enemy flights, wave by wave in file order. Wave 1 is the initial one. Every later wave is a reserve stage
    // by its rank among the later waves, so a missing wave 2 leaves no empty stage.
    // A plane's airframe is its name's stock id, its value the generator's at its tier (TierOf for stats), its paint its militia's.
    // Its faction is the livery's, and the lead plane of the first flight marked ace is the ace.
    // An unwritten engage range stays 0, so the sortie scales the default at night and never the author's.
    internal static IEnumerable<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave, string? Faction, string? Militia, int Stage, AiSkillVector? Stats, bool Ace, string? AceName, string? Net, float Ring, float Engage, float Leash)> Flights(
        Scenario scenario, CareerTunes tunes)
    {
        var later = scenario.Enemies.Select(f => f.Wave).Where(w => w > 1).Distinct().Order().ToList();
        var ace = scenario.Enemies.FirstOrDefault(f => f.Ace);
        return scenario.Enemies.OrderBy(f => f.Wave).SelectMany(f => Enumerable.Range(0, f.Count).Select(k =>
        {
            int airframe = AirframeOf(f.Plane);
            var skill = f.Skill ?? TierOf(f.Stats ?? default);
            bool patrols = f.Net != null || f.Ring != 0;
            return (airframe, skill, (int)Math.Round(MissionGenerator.PlaneValue(airframe) * tunes.Contracts.SkillFactors[(int)skill]),
                f.Wave == 1 ? EnemyWave.Initial : EnemyWave.Reserve, f.Militia is { } m ? UniqueContracts.FactionOf(m) : null, f.Militia, Math.Max(0, later.IndexOf(f.Wave)),
                f.Skill == null ? f.Stats : null, ReferenceEquals(f, ace) && k == 0, f.AceName, f.Net, (float)(f.Ring ?? Scenario.DefaultRing),
                patrols ? f.Engage ?? 0f : 0f, patrols ? f.Leash ?? Scenario.DefaultLeash : 0f);
        }));
    }

    // Each reserve stage's own trigger, by the stage its wave flies as (Flights), its counted wave as a stage too.
    private static List<StageJoin?> StageJoins(Scenario scenario)
    {
        var later = scenario.Enemies.Select(f => f.Wave).Where(w => w > 1).Distinct().Order().ToList();
        return later.Select(w => scenario.Waves?.FirstOrDefault(v => v.Wave == w) is { } v
            ? new StageJoin(v.JoinWhen, v.DelaySeconds ?? 0, v.AfterWave is { } a && a > 1 ? later.IndexOf(a) : -1) : null).ToList();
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

    // Placed here: a patrol's first wave waits on its waypoints' legs (MissionGenerator.OnLegs). Each entry marker brings its wave in abreast
    // across its line to the centre, at its height and heading. ClearSpawns' head start and clearance still apply. Wave 2 and up is the
    // reserve stage that wave flies as; with no flight, wave 2 is the reserve.
    private static MissionSpec Arrive(MissionSpec spec, Scenario scenario, CareerTunes tunes, SiteCatalogue? catalogue)
    {
        var enemies = spec.Job == JobType.Patrol && spec.Waypoints.Count > 0
            ? MissionGenerator.OnLegs(spec.Enemies, spec.PlayerStart, spec.Waypoints, tunes) : spec.Enemies.ToList();
        var later = scenario.Enemies.Count > 0 ? scenario.Enemies.Select(f => f.Wave).Where(w => w > 1).Distinct().Order().ToList() : new List<int> { 2 };
        var hub = spec.EnemyZeppelin?.Position ?? spec.Centre;
        foreach (var entry in scenario.Markers.Where(m => m.Kind == ScenarioMarkerKind.Entry))
        {
            int wave = entry.Wave ?? 1, stage = later.IndexOf(wave);
            var group = Enumerable.Range(0, enemies.Count)
                .Where(i => wave == 1 ? enemies[i].Wave == EnemyWave.Initial : stage >= 0 && enemies[i].Wave == EnemyWave.Reserve && enemies[i].Stage == stage).ToList();
            var at = new Vector3((float)entry.X, entry.Height ?? FlyingHeight(catalogue, entry.X, entry.Z, tunes) ?? Mathf.Max(hub.Y, tunes.MinStartAltitude), (float)entry.Z);
            var line = Flat(hub - at);
            var across = line.LengthSquared() > 1f ? new Vector3(-line.Z, 0f, line.X).Normalized() : Vector3.Right;
            for (int j = 0; j < group.Count; j++)
            {
                var p = at + (across * (200f * (j - ((group.Count - 1) / 2f))));
                enemies[group[j]] = enemies[group[j]] with { Position = p, HeadingDeg = entry.Heading is { } h ? -h : MissionGenerator.HeadingTo(p, hub), Route = null, Leg = -1, Net = -1, AtEntry = true };
            }
        }

        return spec with { Enemies = enemies };
    }

    // The scenario's zeppelins on the career's own hulls. An enemy hull starts at its `at`. The allied zeppelin is the client's hull, at its `at`
    // if given. That is a client defence's or an escort's own, else the catalogue's held on the gang's team if no other hull is it.
    // Where the hull is the sortie's centre (an assault's, a raid's, a client's), the generated sortie moves with it, as it does with placed targets.
    private static MissionSpec Hulls(MissionSpec spec, Scenario scenario, SiteCatalogue? catalogue)
    {
        if (scenario.EnemyZeppelin?.At is { } at && spec.EnemyZeppelin is { } hull)
        {
            var by = Offset(hull, at);
            spec = Shifted(spec, by) with { EnemyZeppelin = hull with { Position = hull.Position + by } };
        }

        bool Other(ZeppelinSite c) => !Same(c, spec.EnemyZeppelin) && !Same(c, catalogue?.Mooring);
        if (scenario.AllyZeppelin is { } ally && (spec.Client ?? (catalogue?.Client is { } c && Other(c) ? c : null)) is { } client)
        {
            var by = ally.At is { } to ? Offset(client, to) : Vector3.Zero;
            spec = (spec.Client != null ? Shifted(spec, by) : spec) with { Client = client with { Position = client.Position + by } };
        }

        return spec;

        static Vector3 Offset(ZeppelinSite z, (double X, double Z) to) => new((float)to.X - z.Position.X, 0f, (float)to.Z - z.Position.Z);
        static bool Same(ZeppelinSite z, ZeppelinSite? other) => string.Equals(z.Node, other?.Node, StringComparison.OrdinalIgnoreCase);
        static MissionSpec Shifted(MissionSpec s, Vector3 by) => s with
        {
            Centre = s.Centre + by,
            PlayerStart = s.PlayerStart + by,
            Enemies = s.Enemies.Select(e => e with { Position = e.Position + by }).ToList(),
        };
    }

    // The scenario's allied flights, flown as the employer's support is (MissionGenerator.WithThirdParties). They fly on the gang's team from the
    // start, abreast 300 m behind the flight's start and nosed its way. Like every third party they cost the opposition nothing.
    private static MissionSpec Allied(MissionSpec spec, Scenario scenario, CareerTunes tunes)
    {
        if (scenario.Allies.Count == 0)
        {
            return spec;
        }

        // A start on the centre has no way back from it: the start heading's back then.
        float h = Mathf.DegToRad(spec.PlayerHeadingDeg);
        var away = Flat(spec.PlayerStart - spec.Centre);
        var back = away.LengthSquared() > 1f ? away.Normalized() : new Vector3(MathF.Sin(h), 0f, MathF.Cos(h));
        var across = new Vector3(-back.Z, 0f, back.X);
        var planes = Flights(scenario with { Enemies = scenario.Allies }, tunes).ToList();
        var allies = planes.Select((f, i) => new EnemyFlight(f.Airframe, f.Skill, spec.PlayerStart + (back * 300f) + (across * (200f * (i - ((planes.Count - 1) / 2f)))),
            spec.PlayerHeadingDeg, null, EnemyWave.Third, f.Value, Team: AimAssist.PlayerTeam, Faction: f.Faction, Livery: f.Militia, Party: ThirdParty.Support, Stats: f.Stats));
        return spec with { ThirdParties = spec.ThirdParties.Concat(allies).ToList() };
    }

    // The flying height over (x, z): the nearest ground candidate's route height, floored at MinStartAltitude; null with no candidate.
    private static float? FlyingHeight(SiteCatalogue? catalogue, double x, double z, CareerTunes tunes) =>
        catalogue is { GroundCandidates.Count: > 0 } c
            ? Mathf.Max(c.GroundCandidates.MinBy(g => ((g.X - x) * (g.X - x)) + ((g.Z - z) * (g.Z - z))).Altitude, tunes.MinStartAltitude)
            : null;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);
}
