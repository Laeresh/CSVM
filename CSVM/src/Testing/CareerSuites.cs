using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CSVM.Bindings;
using CSVM.Effects;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.UI.Campaign;
using CSVM.UI.Labs;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Suites for the career's sortie seam: what a generated strike stands in an original
/// world.</summary>
internal static class CareerSuites
{
    // A threat 3 strike that keeps its three targets, two of four flak and one reserve on Hawaii.
    // Most C3 strike seeds lose targets to the sea. The patrol is threat 3 near the mooring with two
    // reserve aircraft, and its captain rolls unhurt at a down, so the relaunch is offered.
    private const ulong StrikeSeed = 70;
    private const ulong PatrolSeed = 14136;

    // The livery a base defence on a class picks for the gang's hull, a faction's rather than the gang's own.
    private const string DefenceLivery = "black-hat";

    // The name a class hull's gang gave its ship.
    private const string GangShip = "Night Heron";

    // A threat 3 C3 strike on Black Swan whose first dump an ordered top wingman destroys in about 30 s. Most seeds take over 75 s.
    private const ulong WingmanStrikeSeed = 1707;

    // A threat 2 C3 strike far from the mooring naming two sites (MissionGenerator.WithSites), two dumps and two flak at each.
    private const ulong MultiSiteSeed = 108;

    // A threat 2 C3 patrol far from the mooring flown along three waypoints (MissionGenerator.WithWaypoints), its groups two, one and one.
    private const ulong WaypointSeed = 179;

    // D31: the board's first offer, a single-site C3 strike flown from the launch point that leaves a crate to hook.
    private const ulong CrateSeed = 2198;

    // D31: a single-site C3 strike with a crate whose dumps are drawn in the shallows and move far to clear ground.
    private const ulong ShallowsSeed = 136;

    // A threat 2 C3 recon far from the mooring naming three checkpoints, flak at each and a net of two off each.
    private const ulong ReconSeed = 63;

    // A threat 1 smuggling run on Hawaii over three checkpoints, launched from the moored hull (B12).
    private const ulong SmuggleSeed = 399;

    // A threat 1 C3 rescue, the board's first offer on ContractBoard.RescueStream, and the plains world it is flown over too.
    private const ulong RescueSeed = 42;
    private const string RescueStage = "generated:plains,1";
    private const ulong PieceSeed = 1;
    private const int FortGunCount = 8;
    private const string AppalachiaRescueStage = "generated:appalachia,1";

    // A threat 3 train defence or attack over the Appalachia world 1, a train world whose rail has the built viaduct and tunnels.
    private const ulong TrainSeed = 1;
    private const string TrainBiome = "appalachia";
    private const int TrainWorld = 1;

    // F51: a threat 3 Kingdom of Hawaii patrol on C3 turned on its rival nation, the British.
    private const ulong RivalNationSeed = 360;

    // A threat 3 bounty near the mooring and a threat 3 duel, both on Hawaii (B15).
    private const ulong BountySeed = 598;
    private const ulong DuelSeed = 284;

    // Threat 3 client defences on Hawaii near the mooring (five raiders then three) and far from it (six then two) (B16). The
    // client flies Imperial near and Chicago far (HullChoice).
    private const ulong ClientSeed = 1086;
    private const ulong FarClientSeed = 2963;

    // A threat 3 zeppelin assault on Hawaii near the mooring, five escorts and three reserves (B12), its target Kyritz (HullChoice).
    private const ulong AssaultSeed = 32;

    // A threat 3 cargo raid on Hawaii (B11): cargozep1 from M01 and its escort.
    private const ulong RaidSeed = 47;

    // The world whose transport the cargo raid photographs beside Hawaii's: C2's cargozep2 from M05.
    private const string RaidWorld = "C2";
    // A threat 3 escort on Hawaii far from the mooring (B14): Chicago on cargozep1's record from M01 (HullChoice), seven raiders then two.
    private const ulong EscortSeed = 9;

    // A threat 3 ground defence on Hawaii far from the mooring (B19): three buildings, four flak, five raiders then two.
    private const ulong GroundSeed = 623;

    // A threat 4 C3 patrol whose first wave starts beyond the mooring's radius; the patrol seed lies within it.
    private const ulong FarSeed = 10;

    // A threat 2 C3 patrol far from the mooring whose bounty hunters come at heat 100, at their 25 % there.
    private const ulong ThirdPartySeed = 656;

    // A C4 patrol whose contract rolls M05's rain and fog (B17), pinned in CareerModifiersTests.
    private const ulong WeatherSeed = 3;
    private const string WeatherWorld = "C4";

    // A world whose own weather authors no precipitation, so its jobs roll a weather kind.
    private const string DryWeatherWorld = "C1";
    private const string RolledWeather = "M05";

    // A C3 patrol whose contract rolls an ambush (B17), pinned in CareerAmbushTests.
    private const ulong AmbushSeed = 46;

    // Manhattan, an original night world (career_weather.json).
    private const string NightWorld = "C5";

    // How long the night strike flies for its wingmen and enemies to find each other.
    private const float NightFightSeconds = 60f;

    // How many strike seeds the land suite stands in the built world.
    private const ulong StrikeSurvey = 50;

    // The contract seed each world's sortie in the career-worlds suites flies.
    private const ulong WorldSeed = 1;

    // A contract seed whose client keeps the world's own hull (HullChoice), so career-borrowed-hulls sees the borrowed hull.
    private const ulong BorrowedSeed = 4;

    // A C3 client defence whose traffic is two hulls (Traffic.Choose).
    private const ulong TrafficSeed = 59;

    // A C2 raid whose transport is Hercules (HullChoice), boarded on its trapeze.
    private const ulong ClassRaidSeed = 47;

    // A C2 raid whose cargo zeppelin shows its landing deck beside the stern crane: boarded on the crane as rolled, on the deck asked for.
    private const ulong DeckRaidSeed = 57;

    // A threat 3 assault on Hawaii whose target is IA1's own hull (HullChoice), boarded at its cargo bay.
    private const ulong BayAssaultSeed = 196;

    // What a career-worlds suite checks on each original world it names.
    private const string OriginalWorldWhat = "one built world and one sortie each: CSVM/data/career_land_sites.json lists exactly the world's "
        + "ground candidates on land, harvested from its campaign and Instant Action missions, and no threat 3 strike drawn over them "
        + "loses a target to placement; CSVM/data/career_pickup_sites.json lists exactly its land candidates holding a rescue pickup's "
        + "run, and a world offering rescues holds one; its target models copy, die through their own death sequence and leave the "
        + "original standing, a flak gun's copy adopting its emplacement; a threat 3 strike (a patrol on a world with no target model), "
        + "the first seed near the mooring, builds headless with every specced enemy spawned, every target placed with its own pool, "
        + "each flak copy armed and a strike's targets the placer's spacing apart, and stands the Pandora alone at the mooring on the "
        + "player's team; every co-op guest seat's slot off the trapeze's drop stands below the hull's lowest live collision and over "
        + "the ground or sea, touching no collider within the largest gang airframe's bound radius, apart from the other seats' slots "
        + "and the captain's line out, and a guest in any gang airframe leaves it at the launch speed or more, above its stall speed; "
        + "on a land or pickup mismatch the committed file with these worlds' measured lists is written to the scratch folder";

    // What a career-worlds suite checks on the generated world it names.
    private const string GeneratedWorldWhat = "every sortie kind but the trains' and the air race, and a base defence at its port and on "
        + "an overland trip, builds none of the borrowed chapter's own objects off its partition (by gamez index) but the sortie's "
        + "hulls, and stands every target, hull keel at bow, middle and stern, and aircraft on or above the ground; one launched from "
        + "a moored hull keeps every co-op guest seat's slot clear, as on the original worlds";

    // How far under a generated world's ground a placed object may read, metres: float slack on the mesh's own triangles.
    private const float GeneratedGroundTie = 0.5f;

    // The sea's surface, y = 0 on every world (OceanMaskRaster.SeaLevelBand).
    private const float SeaLevelY = 0f;

    // How far over the ground or sea a co-op guest's slot stands at the least, past the airframe's bound radius. It leaves
    // room for the first second's sink at the release, the suite's own margin.
    private const float SlotOverGroundM = 30f;

    // The crew id of career-event-sorties' first deserter, past any fresh gang's.
    private const int DeserterCrew = 90;

    // The top of ContractBoard's threat roll; MissionGenerator then buys only Veteran and Ace planes.
    private const int MaxThreat = 5;

    // The worst-case flight's length in fixed steps: a smoke check, not a frame-budget measurement (wingmen-market decision 23).
    // Long enough for the last wingman, out of the bay some 8 s in, to fly 100 m.
    private const int SmokeSteps = 720;

    // Long enough for a chase begun 2.6 km off to pass the 1200 m return range and close to guns.
    private const float ChaseSeconds = 30f;

    // The wingman's budget to destroy an ordered dump 3 km off, about two passes. Measured 77 s; the
    // return-range revert and the approach spending the 20 s dwell made it 111 s.
    private const float StrikeSeconds = 90f;

    // The Pandora's manual hookup row, its approach node in every world's landings.zrd.
    private const string ManualApproach = "pz_manual_land";

    // The row authors 50 to 220 mph (22 to 98 m/s); this flies inside it.
    private const float ApproachSpeed = 50f;

    // The Pandora's auto-land row, a sphere with no speed band. The speed sits under the manual row's
    // band, so a pass at it can start only the auto-land.
    private const string AutoApproach = "pz_auto_land";
    private const float AutoLandSpeed = 15f;

    // How long the captain holds the guns down while the launch plays, and after it as the control.
    private const float LaunchFireSeconds = 0.25f;

    // The launch moment photographed close on the hook: the hold under the doors.
    private const float HookShotAt = 10.4f;

    // gi_player2 ends the drop 57.7 m under piratezep's origin and holds 30.1 m under it; between them.
    private const float DropEndBelowHull = -50f;

    // The budget for the hookup film to raise its mission-complete code and the fade to run out, not a measured length.
    private const float HookupSeconds = 60f;

    // Under the shortest scripted path to the code, cam1a, cam2 and cam1b (3 + 9.6 + 6.6 s), and
    // far over the zero-time reader form.
    private const float MinHookupFilm = 15f;

    // pirate_hook_extend's last arm motion ends 3 s in: rotate_larm3/rotate_rarm3 from 1 s for 2 s.
    private const float HookExtendSeconds = 3f;

    // One of the Pandora's two launch doors open_pzeplaunchdoors swings 110 degrees.
    private const string LaunchDoor = "front_door_left";

    // The hookup film's photographed second: into its long camera script, the player on the hook.
    private const float FilmShotAt = 8f;

    // The photographs' size, each a tile of the montage.
    private const int ShotWidth = 960;
    private const int ShotHeight = 540;

    // Rounds the strike's captain draws from one gun before the sortie ends.
    private const int FiredBurst = 25;

    // The world these suites' seeds were chosen on, where a --career-seed= sortie flies.
    private const string Hawaii = "C3";

    // The relaunch suites' spare: a stock airframe no starter flies, so the swap shows, and its name.
    private const int SpareAirframe = 0;
    private const string SpareName = "Spare Plane";
    private const string SpareRocket = "wep_06";

    // The gang's launch: how long it is watched past the last drop, and at the longest. Then the least time between two drops and
    // the least distance between two gang planes, several wingspans.
    private const float LaunchWatchSeconds = 15f;
    private const float LaunchWatchLimit = 60f;
    private const float LaunchGapSeconds = 3.9f;
    private const float LaunchClearM = 50f;

    // The launch's photographed seconds, CM01's gi_1stperson start (28.3 s) plus these: in the
    // hangar, over the doors, the hold under them, the fall.
    private static readonly float[] LaunchShotsAt = { 1f, 5f, 9.5f, HookShotAt, 11.5f };

    // Every world a port flies, in the install's order.
    private static readonly string[] Worlds = { "C1", "C1B", "C1C", "C2", "C2B", "C3", "C4", "C5" };

    // C2's raids on the cargo zeppelin, one per crane it may fly: 23 flies the stern crane, 42 the side crane and 49 the trapeze.
    private static readonly ulong[] RaidHookSeeds = { 23, 42, 49 };
    // A near sortie on a generated world, whose mooring flies its racetrack (career-worlds-desert's).
    private static readonly Contract DriftingMooring =
        new(0, JobType.Bounty, EmployerKind.Broker, 3, 0, 0, 0, 1, "C2", Generated: new GeneratedStage("desert", 1, false));

    // The raids flown with their zeppelin too low at the controls, by their menu contracts. Then C5's escort, whose client
    // starts at the terminal tower, and C4's assault, whose IAZep route passes over pod4_hi. Then IA1's assault hull on C3
    // and C1, and C3's cargo raid on cargozep1.
    private static readonly Contract[] LowHullSorties =
    {
        new(0, JobType.CargoRaid, EmployerKind.Broker, 4, 0, 0, 0, 2124785650583809831, "C5"),
        new(0, JobType.Escort, EmployerKind.Broker, 3, 0, 0, 0, 2124785650583809831, "C5"),
        new(0, JobType.ZeppelinAssault, EmployerKind.Broker, 3, 0, 0, 0, 2124785650583809831, "C4"),
        new(0, JobType.ZeppelinAssault, EmployerKind.Broker, 3, 0, 0, 0, 2124785650583809831, "C3"),
        new(0, JobType.ZeppelinAssault, EmployerKind.Broker, 3, 0, 0, 0, 2124785650583809831, "C1"),
        new(0, JobType.CargoRaid, EmployerKind.Broker, 3, 0, 0, 0, 2124785650583809831, "C3"),
        new(0, JobType.CargoRaid, EmployerKind.Broker, 3, 0, 0, 0, 8036336711279731981, "C2", Generated: new GeneratedStage("plains", 1357640977, false)),
        new(0, JobType.CargoRaid, EmployerKind.Broker, 5, 0, 0, 0, 3309309057508545850, "C2", Generated: new GeneratedStage("plains", 892308632, false)),

        // G18: Bluefield's cargo raid over the ridge-and-valley, its hulls level over 350 m ridges.
        new(0, JobType.CargoRaid, EmployerKind.Broker, 4, 0, 0, 0, 9904933811496376502, "C2", Generated: new GeneratedStage("appalachia", 2007901793, false)),
    };

    // A raid over the ridge-and-valley whose transport is the cargo zeppelin (HullChoice), for the checks on its own fittings.
    private static readonly Contract OurHullSortie = LowHullSorties[^1] with { Seed = 3 };

    // Far from either original, on open ground or sea, which this suite does not care about.
    private static readonly Vector3 CopyAt = new(6000f, 200f, 6000f);

    // Three wingman pilots, none on the flat rating 5 and one a Gunslinger, so each spawn's stats are its own.
    private static readonly CareerPilotSpec[] WorstCasePilots =
    {
        new(901, CrewMember.FromFour(new[] { 9, 9, 9, 9 }), 0),
        new(902, CrewMember.FromFour(new[] { 7, 3, 8, 2 }), (int)PilotTraits.Gunslinger),
        new(903, CrewMember.FromFour(new[] { 2, 8, 4, 6 }), 0),
    };

    // What a rescue flight shoots down once the pickup comes in: nothing, the pickup or the captain.
    private enum Lose
    {
        None,
        Pickup,
        Captain,
        NoPath,
    }

    /// <summary>Career orders whose chart is the world itself, X and Z as they are, so a suite reads a plane's position off the pause board.</summary>
    internal static CSVM.UI.Boards.ComposedBoard PlainChart { get; } = new(Array.Empty<CSVM.UI.Boards.BoardPicture>(),
        Array.Empty<CSVM.UI.Boards.BoardStroke>(), Array.Empty<CSVM.UI.Boards.BoardLine>(), Array.Empty<CSVM.UI.Boards.BoardPlaque>())
    {
        ChartAt = (x, z) => (x, z),
    };

    [Suite("career-target-copy",
        "a strike target copied from a placed Hawaii model (camp building unit31, AA gun aagun01) gets a damage pool "
        + "of its own at the def's health, dies through its own death sequence to its destroyed pose, and leaves the "
        + "original standing at full health; the copied gun is adopted as an emplacement of its own, alive until the copy dies")]
    internal static void CareerTargetCopy(TestContext ctx)
    {
        // The mission-override form, which is never cached: this suite adds nodes to the world.
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        ctx.WithWorld(Hawaii, collision: true, "M01", world => CopyAndKillModels(ctx, world));
    }

    [Suite("career-placement-spawns",
        "a strike's placed sites are a function of the world and the seed alone (#427): the --career-seed=70 strike on C3 flown at "
        + "threat 1 and at threat 5 specs the same targets over different enemy counts, and every target stands at the same spot on both flights. The --career-seed=136 "
        + "strike, whose dumps move off the shallows to clear ground (D31), stands every dump, flak gun and its crate at the same spots on three flights")]
    internal static void CareerPlacementSpawns(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        var flown = new List<(int Enemies, IReadOnlyList<TargetPlacement> Specced, string Placed)>();
        foreach (int threat in new[] { 1, MaxThreat })
        {
            FlySortie(ctx, StrikeSeed, (_, _, career, _) => flown.Add((career.Opposition.Enemies.Count, career.Mission.Targets,
                    string.Join(", ", career.Site.Targets.Select(t => $"{t.Prefab} at {((Node3D)t.Copy.GetParent()).Position:F1}")))),
                Flying(ContractBoard.FirstOffer(StrikeSeed) with { Threat = threat }));
        }

        if (flown.Count != 2)
        {
            ctx.Check(false, $"both strikes build ({flown.Count} of 2)");
            return;
        }

        var (few, many) = (flown[0], flown[1]);
        ctx.Check(few.Enemies != many.Enemies && few.Specced.SequenceEqual(many.Specced),
            $"threat 1 and threat {MaxThreat} spec the same {few.Specced.Count} targets over {few.Enemies} and {many.Enemies} enemies");
        ctx.Check(few.Placed == many.Placed, $"every target stands at the same spot on both flights: [{few.Placed}] and [{many.Placed}]");

        // D31: seed 136 moves both dumps far off the shallows, its flak with them, and stands a crate. A guest rebuilds the same
        // search, so three flights must agree to the bit.
        var settled = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            FlySortie(ctx, ShallowsSeed, (_, _, career, _) => settled.Add(string.Join(", ", career.Site.Moves.Select(m => $"{m.Standing.Prefab} {m.Standing.Position:R}"))
                + $"; crate {(career.Site.Crate?.Node.GlobalPosition is { } c ? c.ToString("R") : "none")}"));
        }

        ctx.Check(settled.Count == 3 && settled.Distinct().Count() == 1 && settled[0].Contains("crate (", StringComparison.Ordinal),
            $"seed {ShallowsSeed}'s moved dumps, flak and crate stand at the same spots on three flights: {string.Join(" | ", settled)}");
    }

    [Suite("career-scenario-flight",
        "a scenario's test flight with no career (C21): a placed C3 strike with waves 1, 2 and 3, a flight and a named ace rated by one rating alone, and "
        + "a loaned Fury wingman, launched as the flight check's LAUNCH does. It builds on C3 with every target at its marker, every "
        + "specced enemy spawned with the later waves as reserve stages 0 and 1, the ratings left out flown at the airframe's own, "
        + "the ace named, and the wingman in the loaned Fury. "
        + "No career or profile file is written")]
    internal static void CareerScenarioFlight(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        // Two of the island's land sites (career_land_sites.json), ground a dump stands on.
        var markers = new[]
        {
            new ScenarioMarker(ScenarioMarkerKind.Start, -1000, -1000),
            new ScenarioMarker(ScenarioMarkerKind.Target, -5000, -4686),
            new ScenarioMarker(ScenarioMarkerKind.Target, -4627, -4849),
        };
        var scenario = new Scenario("Depots", Hawaii, null, JobType.Strike, string.Empty, ScenarioPlacement.Here, null, new string?[] { "Fury" }, markers,
            new[]
            {
                new ScenarioFlight("Kestrel", 2, "Medusa", 1, SkillTier.Veteran, null),
                new ScenarioFlight("Kestrel", 1, "Medusa", 2, null, new AiSkillVector { DeadEye = 9 }, Ace: true, AceName: "Bianca"),
                new ScenarioFlight("Fury", 1, null, 3, null, new AiSkillVector { DeadEye = 9 }),
            },
            ReserveTrigger.FirstTargetDestroyed, null, null, Array.Empty<ScenarioFlight>(), null, null);
        var saves = new[] { System.IO.Path.Combine(UserData.Root, "Careers"), System.IO.Path.Combine(UserData.Root, "Profiles") };
        string Written() => string.Join("; ", saves.Where(System.IO.Directory.Exists).SelectMany(d => System.IO.Directory.EnumerateFiles(d, "*", System.IO.SearchOption.AllDirectories))
            .Select(f => $"{f} {System.IO.File.GetLastWriteTimeUtc(f).Ticks}").Order());
        string before = Written();

        var cli = SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads" });
        var spec = ScenarioTestFlight.SpecOf(cli, scenario, new[] { "Warhawk", "Fury" }, StockLoadouts.Load(), out string? refusal);
        if (spec == null)
        {
            ctx.Check(false, $"the test flight's spec builds ({refusal})");
            return;
        }

        FlyTestFlight(ctx, spec, (session, career) =>
        {
            var mission = career.Mission;
            ctx.Check(session.Spec.World.Chapter == Hawaii && mission.Job == JobType.Strike, $"the test flight flies a strike on {session.Spec.World.Chapter}");
            ctx.Check(mission.Targets.Select(t => (t.X, t.Z)).SequenceEqual(new[] { (-5000f, -4686f), (-4627f, -4849f) })
                    && career.Site.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab) == 2,
                $"every target stands at its marker: {string.Join(", ", mission.Targets.Select(t => $"({t.X:0}, {t.Z:0})"))}; placed {string.Join(", ", career.Site.Targets.Select(t => t.Prefab))}");
            ctx.Same(4, career.Opposition.Enemies.Count, $"every specced enemy spawned");
            ctx.Check(mission.Enemies.Select(e => (e.Wave, e.Stage)).SequenceEqual(new[] { (EnemyWave.Initial, 0), (EnemyWave.Initial, 0), (EnemyWave.Reserve, 0), (EnemyWave.Reserve, 1) })
                    && career.Opposition.Enemies.All(e => e.Flight.Wave == EnemyWave.Initial ? e.Aircraft.InPlay : e.Aircraft.Inert),
                $"wave 1 flies and waves 2 and 3 wait as reserve stages 0 and 1: {string.Join(", ", mission.Enemies.Select(e => $"{e.Wave}/{e.Stage}"))}");
            // The other eight are the airframe's own, 4 and a quick draw of 2, never the 9 the flight sets.
            var rated = career.Opposition.Enemies.Where(e => e.Flight.Stats != null).Select(e => e.Aircraft).ToList();
            var skills = AiSkills.Load(ctx.Zrdr);
            var flown = new AiSkillVector { DareDevil = 4, NaturalTouch = 4, SixthSense = 4, DeadEye = 9, QuickDraw = 2, SteadyHand = 4, StunRecovery = 4 };
            ctx.Check(rated.Count == 2 && rated.All(a => a.Pilot is { Gunner: not null, Machine: not null, Talker: 4, Constitution: 4 } && NetBotSkillSuites.ArmedOn(a, flown, skills)
                    && a.BailChance == skills.At("constitution_chance", 4)),
                $"the ace and the flight rated by a dead eye of 9 alone fly it and the airframe's own on the rest: {string.Join("; ", rated.Select(a => $"{a.Pilot?.Gunner?.DeadEyeAngleDeg:0.00} deg, quick draw {a.Pilot?.Gunner?.QuickDrawAngleDeg:0} deg, natural touch {a.Pilot?.Machine?.NaturalTouch}, voice {a.Pilot?.Talker} and {a.Pilot?.Constitution}"))} ({skills.DeadEyeAngleDeg(9):0.00} and {skills.QuickDrawAngleDeg(2):0} deg wanted)");
            ctx.Check(mission.Ace?.Name == "Bianca" && mission.Enemies.Count(e => e.Ace) == 1, $"the ace flies as Bianca ({mission.Ace?.Name ?? "none"})");
            var seats = session.Spec.World.CareerSortie!.Value.Seats!;
            var wingman = career.GangFlight.Gang.ElementAtOrDefault(1);
            ctx.Check(career.GangFlight.Gang.Count == 2 && seats[1].Plane == SortieOrder.LoanPlane(1) && seats[1].Build.Name == "Fury"
                    && wingman.Aircraft?.Stats?.NodeName == StockAirframes.Node(seats[1].Build.Airframe),
                $"the wingman flies the loaned Fury ({wingman.Aircraft?.Stats?.NodeName}, seat plane {seats[1].Plane})");
        });

        string after = Written();
        ctx.Check(before == after, $"the test flight writes no career or profile file ({(before == after ? "unchanged" : after)})");
    }

    [Suite("career-scenario-waves",
        "a scenario's own wave triggers on a C3 strike test flight: waves 2 and 3 join at the mission start on the same step while "
        + "wave 4, set to join once wave 3 is all down, waits through wave 2's downing and joins once wave 3 is down")]
    internal static void CareerScenarioWaves(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        var markers = new[] { new ScenarioMarker(ScenarioMarkerKind.Start, -1000, -1000), new ScenarioMarker(ScenarioMarkerKind.Target, -5000, -4686) };
        var scenario = new Scenario("Waves", Hawaii, null, JobType.Strike, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(), markers,
            Enumerable.Range(1, 4).Select(w => new ScenarioFlight("Kestrel", 1, null, w, SkillTier.Regular, null)).ToArray(),
            ReserveTrigger.FirstTargetDestroyed, null, null, Array.Empty<ScenarioFlight>(), null, null,
            new[] { new ScenarioWave(2, WaveJoinWhen.MissionStart), new ScenarioWave(3, WaveJoinWhen.MissionStart), new ScenarioWave(4, WaveJoinWhen.WaveAllDown, AfterWave: 3) });
        var cli = SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads" });
        if (ScenarioTestFlight.SpecOf(cli, scenario, new[] { "Warhawk" }, StockLoadouts.Load(), out string? refusal) is not { } spec)
        {
            ctx.Check(false, $"the test flight's spec builds ({refusal})");
            return;
        }

        FlyTestFlight(ctx, spec, (session, career) =>
        {
            PastTheLaunch(session);
            List<FlightController> Wave(int wave) => career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve && e.Flight.Stage == wave - 2).Select(e => e.Aircraft).ToList();
            string States() => string.Join(", ", Enumerable.Range(2, 3).Select(w => $"wave {w} {(Wave(w).All(a => a.InPlay) ? "flying" : Wave(w).All(a => a.Inert) ? "waiting" : "mixed")}"));
            career.Step(GameClock.FixedDt);
            ctx.Check(Wave(2).All(a => a.InPlay) && Wave(3).All(a => a.InPlay) && Wave(4).All(a => a.Inert), $"the first step: {States()}");
            // A Regular flies 5 on every rating less the 2 Normal takes off, its bail chance included.
            float bail = AiSkills.Load(ctx.Zrdr).At("constitution_chance", 3);
            ctx.Check(career.Opposition.Enemies.All(e => e.Aircraft.BailChance == bail && e.Aircraft.Pilot?.Machine?.NaturalTouch == 3),
                $"every Regular's bail chance and natural touch take the tier's offset: {string.Join(", ", career.Opposition.Enemies.Select(e => $"{e.Aircraft.BailChance:0.000} at {e.Aircraft.Pilot?.Machine?.NaturalTouch}"))} ({bail:0.000} at 3 wanted)");

            void Down(int wave)
            {
                foreach (var plane in Wave(wave))
                {
                    plane.DebugForceCrash();
                }

                career.Step(GameClock.FixedDt);
                career.Step(GameClock.FixedDt);
            }

            Down(2);
            ctx.Check(Wave(4).All(a => a.Inert), $"wave 2 down, wave 4 waits on wave 3: {States()}");
            Down(3);
            ctx.Check(Wave(4).All(a => a.InPlay), $"wave 3 down, wave 4 joins: {States()}");
        });
    }

    [Suite("career-scenario-leash",
        "a scenario's ringed wave 1 flight on C3 at the default engage range and leash. The gang held 2500 m off its ring leaves it asleep; 1500 m off "
        + "wakes it. Dragged 3300 m off its ring with the gang beside it, it disengages and steers its ring, and 30 s on it has flown back inside its leash past the gang without waking. Met 4000 m out it engages "
        + "where it is and breaks off 3000 m from that point")]
    internal static void CareerScenarioLeash(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        var markers = new[]
        {
            new ScenarioMarker(ScenarioMarkerKind.Start, -1000, -1000),
            new ScenarioMarker(ScenarioMarkerKind.Entry, 2000, -1000),
            new ScenarioMarker(ScenarioMarkerKind.Target, -5000, -4686),
        };
        var scenario = new Scenario("Leash", Hawaii, null, JobType.Strike, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(), markers,
            new[] { new ScenarioFlight("Kestrel", 1, null, 1, SkillTier.Regular, null) },
            ReserveTrigger.FirstTargetDestroyed, null, null, Array.Empty<ScenarioFlight>(), null, null);
        var cli = SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads" });
        if (ScenarioTestFlight.SpecOf(cli, scenario, new[] { "Warhawk" }, StockLoadouts.Load(), out string? refusal) is not { } spec)
        {
            ctx.Check(false, $"the test flight's spec builds ({refusal})");
            return;
        }

        FlyTestFlight(ctx, spec, (session, career) =>
        {
            PastTheLaunch(session);
            var (flight, plane) = career.Opposition.Enemies.First(e => e.Flight.Leash > 0f);
            var pilot = plane.Pilot!;
            var ring = pilot.Patrol!.Net;
            var centre = flight.Position;
            var gang = career.GangFlight.Flying.ToList();
            float Ground(Vector3 p) => career.Site.Ground?.Sample(p.X, p.Z)?.Height ?? 0f;
            Vector3 Off(float metres, float dir) => centre + new Vector3(dir * (flight.Ring + metres), 0f, 0f);

            void Hold(Vector3 at)
            {
                for (int i = 0; i < gang.Count; i++)
                {
                    var p = at + new Vector3(0f, 0f, 30f * i);
                    gang[i].WarpTo(p with { Y = Ground(p) + 600f }, 0f, 60f);
                }

                career.Step(1f / 60f);
            }

            float engage = Opposition.EngageOf(flight, career.Sight);
            ctx.Check(flight is { Ring: 800f, Leash: 3000f } && engage == 2000f, $"the flight rings at 800 m with the default ranges ({flight.Ring:0}, {engage:0}, {flight.Leash:0})");
            Hold(Off(2500f, -1f));
            ctx.Check(pilot.Tether is { Radius: 0f } && pilot.Gunner?.Disengaged == true, $"the gang 2500 m off its ring leaves it asleep (tether {pilot.Tether?.Radius:0})");
            Hold(Off(1500f, -1f));
            plane.NextPilotInput(1f / 60f);
            ctx.Check(pilot.Tether == null && pilot.Gunner?.Disengaged == false, $"the gang 1500 m off its ring wakes it (tether {pilot.Tether?.Radius:0}, disengaged {pilot.Gunner?.Disengaged})");

            var dragged = Off(3300f, 1f);
            Hold(dragged + new Vector3(200f, 0f, 0f));
            plane.WarpTo(dragged with { Y = Ground(dragged) + 600f }, MissionGenerator.HeadingTo(centre, dragged), 60f);
            career.Step(1f / 60f);
            plane.NextPilotInput(1f / 60f);
            ctx.Check(pilot.Tether is { Radius: 0f } && pilot.Gunner?.Disengaged == true && pilot.SteeringPatrol,
                $"3300 m off its ring with the gang beside it, it breaks off and steers its ring (tether {pilot.Tether?.Radius:0}, disengaged {pilot.Gunner?.Disengaged}, on its patrol {pilot.SteeringPatrol})");

            // The gang stays where it broke off for 15 s, inside its engage range as it flies home, then parks far out.
            float left = Opposition.OffNet(ring, plane.WorldPosition);
            var parked = gang.Select(a => a.WorldPosition).ToList();
            float nearest = float.MaxValue;
            bool slept = true;
            for (int i = 0; i < 1800; i++)
            {
                for (int g = 0; g < gang.Count; g++)
                {
                    gang[g].WarpTo(i < 900 ? parked[g] : parked[g] + new Vector3(3000f, 0f, 0f), 0f, 60f);
                }

                StepLive(session);
                if (i < 900)
                {
                    nearest = Math.Min(nearest, new Vector2(plane.WorldPosition.X - parked[0].X, plane.WorldPosition.Z - parked[0].Z).Length());
                    slept &= pilot.Tether is { Radius: 0f };
                }
            }

            float now = Opposition.OffNet(ring, plane.WorldPosition);
            ctx.Note($"scenario leash: the flight flies back from {left:0} m to {now:0} m off its ring in 30 s");
            ctx.Check(slept && nearest < engage, $"flying home it stays asleep for 15 s with the gang {nearest:0} m off it at the nearest");
            ctx.Check(now < flight.Leash - 1000f && pilot.Tether is { Radius: 0f },
                $"30 s on it flies back from {left:0} m to {now:0} m off its ring, asleep, the gang 3000 m farther out");

            // Met on its way in, past its leash: it engages where it is and is leashed to that point.
            void Put(float metres)
            {
                var p = Off(metres, 1f);
                plane.WarpTo(p with { Y = Ground(p) + 600f }, 90f, 60f);
                career.Step(1f / 60f);
            }

            Put(4000f);
            Hold(Off(5000f, 1f));
            bool met = pilot.Tether == null;
            Put(6500f);
            bool held = pilot.Tether == null;
            Put(7200f);
            ctx.Check(met && held && pilot.Tether is { Radius: 0f },
                $"met 1000 m off 4000 m out it engages, chases 6500 m out, and breaks off 3200 m from where it engaged (engaged {met}, at 6500 m {held}, tether {pilot.Tether?.Radius:0})");
        });
    }

    [Suite("career-shipped-scenarios",
        "every shipped scenario (CSVM/data/scenarios, D32) loads with no reason and flies a test flight as the flight check's LAUNCH makes "
        + "it, each open seat a Fury: it builds on its world with its job, its placed targets stand, and every specced enemy spawns")]
    internal static void CareerShippedScenarios(TestContext ctx)
    {
        var library = ScenarioLibrary.Current;
        ctx.Check(library.Skipped.Count == 0, $"no shipped scenario is skipped: {string.Join("; ", library.Skipped.Select(s => $"{s.Id}: {s.Reason}"))}");
        var shipped = library.Scenarios.Where(s => s.Shipped).ToList();
        ctx.Check(shipped.Count > 0, $"some scenario ships ({shipped.Count})");
        var cli = SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads" });
        foreach (var loaded in shipped)
        {
            var scenario = loaded.Scenario;
            ctx.RequireData(ctx.ChapterGamez(BiomeProfile.Named(scenario.Map)?.Chapter ?? scenario.Map), $"{loaded.Id}'s world");
            var picks = ScenarioTestFlight.Picks(scenario, ModPlanes.Current);
            if (ScenarioTestFlight.SpecOf(cli, scenario, picks, StockLoadouts.Load(), out string? refusal) is not { } spec)
            {
                ctx.Check(false, $"{loaded.Id}'s test flight builds its spec ({refusal})");
                continue;
            }

            FlyTestFlight(ctx, spec, (session, career) =>
            {
                var mission = career.Mission;
                ctx.Check(mission.Job == scenario.Job && session.Spec.World.GeneratedBiome == BiomeProfile.Named(scenario.Map)?.Biome,
                    $"{loaded.Id} flies a {mission.Job} on {session.Spec.World.Chapter} ({session.Spec.World.GeneratedBiome ?? "its chapter"})");
                if (mission.Job == JobType.Strike)
                {
                    int placed = career.Site.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab);
                    ctx.Check(placed > 0 && placed == mission.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab),
                        $"{loaded.Id}'s {placed} targets all stand");
                }

                ctx.Same(scenario.Enemies.Sum(f => f.Count), career.Opposition.Enemies.Count, $"{loaded.Id}'s specced enemies all spawn");
            });
        }
    }

    [Suite("career-multi-site-strike",
        "the --career-seed=108 strike on C3 names two sites: each site's targets stand in the world, every dump our own crate models "
        + "(#464), and each site is its own primary. "
        + "The first site destroyed meets its objective alone and the sortie flies on; a quit then stamps the first site MET and the second "
        + "MISSED, the quit's result carries the share of a tip's haul its targets down took, and on a second flight every site and enemy down wins it with every site stamped MET")]
    internal static void CareerMultiSiteStrike(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        static SessionSpec Tip(SessionSpec spec)
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            return seated.WithCareerSortie(seated.World.CareerSortie!.Value with { Haul = 4_000 });
        }

        FlySortie(ctx, MultiSiteSeed, (c, session, career, _) => StrikeSites(c, session, career, all: false), Tip);
        FlySortie(ctx, MultiSiteSeed, (c, session, career, _) => StrikeSites(c, session, career, all: true));
    }

    [Suite("career-waypoint-patrol",
        "the --career-seed=179 patrol on C3 flies three waypoints (MissionGenerator.WithWaypoints): the first leg's group flies from the start and "
        + "each later one waits inert. Reaching the first waypoint meets its objective alone, releases the next leg's group and the sortie flies on; "
        + "a quit then stamps the first waypoint MET and the rest MISSED, and on a second flight every waypoint reached in order and every enemy down "
        + "wins it with every objective stamped MET")]
    internal static void CareerWaypointPatrol(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        // The quit flight keeps the world's map area, so the route is checked inside it.
        FlySortie(ctx, WaypointSeed, (c, session, career, captain) => FlyWaypoints(c, session, career, captain, all: false), wayOut: true);
        FlySortie(ctx, WaypointSeed, (c, session, career, captain) => FlyWaypoints(c, session, career, captain, all: true));
    }

    [Suite("career-crate-hook",
        "the --career-seed=2198 strike on C3 leaves a loose crate beside its dump on clear ground (D31). A level pass through the sensor over it puts the "
        + "hook out and hooks it, and the crate hangs under the plane and meets its secondary. Carried to a won ending it goes into the "
        + "result's crates with no secondary pay; on a second flight the carrier down loses it")]
    internal static void CareerCrateHook(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, CrateSeed, (c, session, career, captain) => HookTheCrate(c, session, career, captain, carry: true));
        FlySortie(ctx, CrateSeed, (c, session, career, captain) => HookTheCrate(c, session, career, captain, carry: false));
    }

    [Suite("career-recon",
        "the --career-seed=63 recon on C3 names two checkpoints, each with its flak standing by it. A pass over a checkpoint above its ceiling "
        + "counts nothing and one under it meets it; every checkpoint passed leaves the sortie open until the captain leaves, wingmen or not, which wins it with "
        + "every objective stamped MET and no enemy down; every checkpoint stands clear of the gang's zeppelin by the leave distance. On a second flight the captain shot down loses it")]
    internal static void CareerRecon(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, ReconSeed, (c, session, career, captain) => FlyRecon(c, session, career, captain));
        FlySortie(ctx, ReconSeed, (c, session, career, captain) =>
        {
            PastTheLaunch(session);
            captain.DebugForceCrash();
            career.Step(1f / 60f);
            c.Check(career.Ending is { PrimaryMet: false, CaptainDown: true } && !career.Mission.Objectives.Any(career.Site.IsMet),
                $"the captain shot down before any checkpoint loses the recon: {career.Ending?.ToString() ?? "no ending"}");
        });
    }

    [Suite("career-recon-nets",
        "the --career-seed=63 recon's air sleeps in nets off its checkpoints. The gang flown along the route on the deck reaches the end with no "
        + "net woken; 900 m off a net on the deck wakes nothing and 900 m off it above the ceiling wakes it with SPOTTED! on the HUD. A woken "
        + "plane dragged past its leash with its quarry beside it disengages and steers back to its net, which wakes again as the gang returns")]
    internal static void CareerReconNets(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, ReconSeed, (c, session, career, captain) => FlyReconOnTheDeck(c, session, career, captain));
        FlySortie(ctx, ReconSeed, (c, session, career, captain) => WakeAndLeashANet(c, session, career, captain));
    }

    [Suite("career-briefing-pins",
        "on every chapter, each patrol, strike, recon and smuggling run of a spread of seeds pins every objective inside the briefing "
        + "chart's map window, a site past it at the window's edge (G90)")]
    internal static void CareerBriefingPins(TestContext ctx)
    {
        var feature = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(ctx.ScratchDir, "pin-careers")));
        feature.Start("Pins Gang");
        var window = CSVM.UI.Menu.Original.CareerSortiePage.MapWindow;
        foreach (string chapter in Worlds)
        {
            foreach (var job in new[] { JobType.Patrol, JobType.Strike, JobType.Recon, JobType.Smuggling })
            {
                int drafts = 0, missing = 0;
                var lost = new List<string>();
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    var draft = CareerSortieDraft.Open(feature, ctx.Data, chapter, Job(job, seed, chapter));
                    if (draft.Mission is not { } mission || draft.Window(window.Width / window.Height) is not { } band)
                    {
                        continue;
                    }

                    drafts++;
                    var shown = new EscapeMap(string.Empty, new BriefingPoint(window.X, window.Y), new EscapeRect(0, 0, (int)window.Width, (int)window.Height), band.World);
                    var pins = CSVM.UI.Menu.Original.CareerSortieBriefing.ComposePins(shown, new CSVM.UI.Menu.Original.BoardLayers(), mission);
                    for (int i = 0; i < mission.Objectives.Count; i++)
                    {
                        int sites = CareerSortieDraft.PinGroups(mission, CareerSortieDraft.Sites(mission, mission.Objectives[i])).Count;
                        var mine = pins.Where(p => p.Objective == i).ToList();
                        if (mine.Count != sites || !mine.All(p => p.X >= shown.ScreenX0 && p.X <= shown.ScreenX1 && p.Y >= shown.ScreenY0 && p.Y <= shown.ScreenY1))
                        {
                            missing++;
                            lost.Add($"seed {seed} objective {i + 1}: {mine.Count} of {sites} pin(s) at {string.Join(", ", mine.Select(p => $"({p.X:0},{p.Y:0})"))}");
                        }
                    }
                }

                ctx.Check(missing == 0, $"{chapter}'s {job}: {drafts} draft(s), {missing} objective pin(s) off the window {string.Join("; ", lost.Take(6))}");
            }
        }
    }

    [Suite("career-sortie-orders",
        "a patrol's and a strike's loading and pause board is the briefing's wide chart, pins and orders slip, and the pause's five strips "
        + "stand under the slip on the wide board, hit and walked as the pause dialog's (G91)")]
    internal static void CareerSortieOrders(TestContext ctx)
    {
        var feature = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(ctx.ScratchDir, "orders-careers")));
        feature.Start("Orders Gang");
        foreach (var job in new[] { JobType.Patrol, JobType.Strike })
        {
            var draft = CareerSortieDraft.Open(feature, ctx.Data, "C2", Job(job, 3, "C2"));
            var orders = CSVM.UI.Menu.Original.CareerSortieBriefing.Orders(draft);
            var lines = orders.Lines.Concat(orders.Overlays.SelectMany(p => p.Lines)).Select(l => l.Text).ToList();
            ctx.Check(orders.AuthoredWidth == CSVM.Display.BoardFit.WideWidth, $"{job}: the orders board is wide ({orders.AuthoredWidth})");
            var start = draft.Mission!.PlayerStart;
            var map = CSVM.UI.Menu.Original.CareerSortiePage.MapWindow;
            bool Inside((float X, float Y)? at) => at is { } p && p.X >= map.X && p.X <= map.X + map.Width && p.Y >= map.Y && p.Y <= map.Y + map.Height;
            ctx.Check(Inside(orders.ChartAt?.Invoke(start.X, start.Z)) && Inside(orders.ChartAt?.Invoke(1e6f, -1e6f)),
                $"{job}: the chart places a plane at the start and holds one far past it at the edge ({orders.ChartAt?.Invoke(start.X, start.Z)}, {orders.ChartAt?.Invoke(1e6f, -1e6f)})");
            ctx.Check(lines.Contains("SORTIE ORDERS") && lines.Contains("1"), $"{job}: the board writes the slip and pin 1: {string.Join(" | ", lines.Take(8))}");
        }

        if (CSVM.UI.Screens.PauseSheet.LoadOwnMode(ctx.Zrdr, ctx.Data.Messages, string.Empty) is not { } sheet)
        {
            ctx.Check(false, $"the own-mode pause sheet reads");
            return;
        }

        var strips = CSVM.UI.Menu.Original.CareerSortieBriefing.PauseStrips(sheet.Strips);
        var moved = sheet with { Strips = strips };
        var doc = CSVM.UI.Menu.Original.CareerSortiePage.Document;
        float slipFoot = CSVM.UI.Menu.Original.CareerSortieBriefing.Slip.Y + CSVM.UI.Menu.Original.CareerSortieBriefing.Slip.Height;
        ctx.Check(strips.Count == 5 && strips.All(s => s is { } b && b.At.X >= doc.X && b.At.X + CSVM.UI.Screens.PauseScreens.StripWidth <= doc.X + doc.Width
            && b.At.Y >= slipFoot && b.At.Y + CSVM.UI.Screens.PauseScreens.StripHeight <= CSVM.Display.BoardFit.AuthoredHeight),
            $"the five strips stand under the slip in the document column: {string.Join(", ", strips.Select(s => s is { } b ? $"({b.At.X:0},{b.At.Y:0})" : "none"))}");
        for (int row = 0; row < strips.Count; row++)
        {
            if (strips[row] is { } b)
            {
                int hit = CSVM.UI.Screens.PauseScreens.RowAt(moved, b.At.X + 10f, b.At.Y + 10f);
                ctx.Check(hit == row, $"strip {row} is hit at its own plate ({hit})");
            }
        }

        // RESUME(0) RESTART(2) PREFERENCES(3) across, PHOTO MODE(1) under RESTART, QUIT(4) under PREFERENCES.
        ctx.Check(CSVM.UI.Screens.PauseScreens.Step(strips, 0, 1, 0) == 2 && CSVM.UI.Screens.PauseScreens.Step(strips, 2, 0, 1) == 1
            && CSVM.UI.Screens.PauseScreens.Step(strips, 3, 0, 1) == 4 && CSVM.UI.Screens.PauseScreens.Step(strips, 1, 1, 0) == 4,
            $"the strips walk RESUME to RESTART, down to PHOTO MODE, PREFERENCES down to QUIT, PHOTO MODE right to QUIT");
    }

    [Suite("career-smuggling",
        "the --career-seed=399 smuggling run on C3 holds its whole patrol inert. Flown under the ceiling through every checkpoint in time it "
        + "wins with no alert and the full fee; on a second flight 4 s over the ceiling raises one alert, which releases the patrol on the "
        + "captain and cuts the fee by a fifth; on a third the clock runs out and loses it")]
    internal static void CareerSmuggling(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, SmuggleSeed, (c, session, career, captain) => FlySmuggling(c, session, career, captain, climb: false));
        FlySortie(ctx, SmuggleSeed, (c, session, career, captain) => FlySmuggling(c, session, career, captain, climb: true));
        FlySortie(ctx, SmuggleSeed, (c, session, career, captain) => OutOfTime(c, session, career, captain));
    }

    [Suite("career-rescue",
        "the --career-seed=42 rescue on C3 and the same contract over the plains world 1 (--stage=generated:plains,1) and the Appalachia world 1 "
        + "(--stage=generated:appalachia,1) hold the pickup inert until the "
        + "site is reached. It then comes in on the take-off run's path follower, its approach clear of the built ground, its nose level, stops "
        + "with its wheels on the site's ground for its wait, takes off and is handed to its pilot, and its leaving the area wins the rescue with "
        + "every objective stamped MET. An enemy's airframe flown in as the pickup stands on its wheels too. On three "
        + "more C3 flights the pickup shot down loses it, so does the captain shot down, and so does a ground that holds no pickup path. "
        + "The plains world rolls its profile's tumbleweeds, one MultiMesh with no collider under it, moved by frame time")]
    internal static void CareerRescue(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, RescueSeed, (c, session, career, captain) => FlyRescue(c, session, career, captain, Lose.None));
        FlySortie(ctx, RescueSeed, (c, session, career, captain) => FlyRescue(c, session, career, captain, Lose.None, otherAirframe: true));
        FlySortie(ctx, RescueSeed, (c, session, career, captain) => FlyRescue(c, session, career, captain, Lose.Pickup));
        FlySortie(ctx, RescueSeed, (c, session, career, captain) => FlyRescue(c, session, career, captain, Lose.Captain));
        FlySortie(ctx, RescueSeed, (c, session, career, captain) => FlyRescue(c, session, career, captain, Lose.NoPath));
        string plains = BiomeProfile.Named("plains")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(plains), $"{plains}'s world");
        FlySortie(ctx, RescueSeed, (c, session, career, captain) =>
        {
            TumbleweedsRoll(c, session);
            FlyRescue(c, session, career, captain, Lose.None);
        }, chapter: plains, stage: RescueStage);
        string appalachia = BiomeProfile.Named("appalachia")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(appalachia), $"{appalachia}'s world");
        FlySortie(ctx, RescueSeed, (c, session, career, captain) => FlyRescue(c, session, career, captain, Lose.None), chapter: appalachia, stage: AppalachiaRescueStage);
    }

    [Suite("career-strip-launch",
        "a strike on an Appalachian hideout (world 1, contract 1) launches its reserve off the hideout's strip, a generator launch's law: "
        + "each plane rolls with its lowest drawn point on the strip and its nose level, is released climbing, and is alive 30 s later "
        + "without ever coming back down to the strip")]
    internal static void CareerStripLaunch(TestContext ctx)
    {
        string appalachia = BiomeProfile.Named("appalachia")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(appalachia), $"{appalachia}'s world");
        var contract = Job(JobType.Strike, 1, appalachia) with { Generated = new GeneratedStage("appalachia", 1, false) };
        FlySortie(ctx, contract.Seed, StripLaunch, Flying(contract), appalachia);
    }

    [Suite("career-rival-nation",
        "the --career-seed=360 patrol on C3, a Kingdom of Hawaii contract turned on its rival nation the British (F51, Factions.RivalStream), "
        + "builds with every enemy but an ace in the British livery and on the British group's airframes")]
    internal static void CareerRivalNation(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, RivalNationSeed, (c, _, career, _) =>
        {
            var contract = career.Contract;
            c.Check(contract.EmployerFaction == "Kingdom of Hawaii" && contract.TargetFaction == "british",
                $"the contract is the Kingdom of Hawaii's against the British ({contract.EmployerFaction} against {contract.TargetFaction})");
            CheckLivery(c, career, contract);
            var own = Factions.Shipped.AirframesOf(contract.TargetFaction);
            var flown = career.Mission.Enemies.Where(e => e.Faction == null && !e.Ace).Select(e => e.Airframe).Distinct().ToList();
            c.Check(own.Count > 0 && flown.Count > 0 && flown.All(own.Contains),
                $"the enemies fly airframes [{string.Join(", ", flown)}] of the British group's [{string.Join(", ", own)}]");
        });
    }

    /// <summary>Flies the rival nation's sortie for <see cref="PaintAssignSuites"/>, whose own paint the British wear.</summary>
    internal static void FlyRivalNation(TestContext ctx, Action<TestContext, GameSession, CareerDirector, FlightController> ending) => FlySortie(ctx, RivalNationSeed, ending);

    [Suite("career-ground-ties",
        "the placer's ground probe answers two coplanar sheets the same in either order they join the physics space (#427): "
        + "ground level with water reads as land, and a node level with ground is floor that leaves the spot free")]
    internal static void CareerGroundTies(TestContext ctx)
    {
        foreach (var (first, second) in new[] { ("ground", "water"), ("water", "ground"), ("ground", "node"), ("node", "ground") })
        {
            var pane = new SubViewport { OwnWorld3D = true, World3D = new World3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
            var root = new Node3D();
            pane.AddChild(root);
            ctx.Host.AddChild(pane);
            try
            {
                foreach (string name in new[] { first, second })
                {
                    // A slab whose top lies at y = 0, under the probe's ray at the origin.
                    var body = new StaticBody3D { Name = name, Position = new Vector3(0f, -1f, 0f) };
                    body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(100f, 2f, 100f) } });
                    root.AddChild(body);
                }

                var probe = new WorldGroundProbe(new GodotWorldQuery(root), hit => hit.Collider?.Name.ToString() == "ground", hit => hit.Collider?.Name.ToString() == "water");
                if (first == "water" || second == "water")
                {
                    var sample = probe.Sample(0f, 0f);
                    ctx.Check(sample is { Water: false } s && Math.Abs(s.Height) < WorldGroundProbe.SheetTie, $"{first} then {second}: the sample reads land at 0 m ({sample})");
                }
                else
                {
                    ctx.Check(!probe.Occupied(0f, 0f, 10f), $"{first} then {second}: the spot is free");
                }
            }
            finally
            {
                pane.Free();
            }
        }
    }

    [Suite("career-sortie",
        "a career session builds the generated sortie on C3/IA1: a strike (seed 70) launched the menu's way from a scratch career's "
        + "flight check order, its enemies in the contract's target faction's livery, and a patrol (seed 14136) from --career-seed=: "
        + "the captain at the spec's start and heading, every seat in its gang plane with its starting wear on the armour, "
        + "every specced enemy spawned with the reserve inert until its trigger, strike targets copied into the world with their "
        + "flak adopted, awake and on the enemy team; the strike's every enemy and target downed ends it with the primary met and "
        + "a result carrying the captain's rounds fired and kill, which the career applies and saves once, crediting each seated "
        + "flier the sortie and keeping who flew which plane; the win's 3 s fly-out keeps the stick, a crash in it changes nothing "
        + "settled, and its last half second fades to black; the patrol's first wave down releases the reserve before its timer, "
        + "the captain then down ends it paying that primary with the captain crashed, and a pause-menu quit ends it unmet while Restart "
        + "stays offered; a carried damaged gun and engine leave guns that cannot fire and an engine with a lower top speed, "
        + "a graze of a wing's structure breaks nothing, that wing with no structure breaks only its muzzles so a pair fires on "
        + "from its other side, and every zone with no structure leaves no gun able to fire, on gang planes only")]
    internal static void CareerSortie(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlyMenuStrike(ctx);
        FlySortie(ctx, PatrolSeed, CaptainDown);
        FlySortie(ctx, PatrolSeed, BreakAndQuit, CarryDamagedGunAndEngine);
    }

    [Suite("career-ironman",
        "an Ironman career over a scratch store, launched the menu's way (A2): the options read second chances off and no restart "
        + "snapshot is taken; the flight check's launch is saved before the world builds; the strike (seed 70) flies with no Restart "
        + "on the pause board; a pause-menu quit counts as the saved failure; and the career reopened without that result, as after "
        + "a crash, settles it: no fee, the contract lost, the armour-piercing load spent, the planes at their launch damage, nobody hurt")]
    internal static void CareerIronman(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlyIronmanQuit(ctx);
    }

    [Suite("career-legends",
        "a running Legends act's story missions flown in the gang's seats (phase 6 B11), over no campaign profile and no career store: "
        + "CM01 seats the captain's damaged Warhawk with its armour loss on the aircraft and the mission's wingman block in the gang's "
        + "second plane, builds no career director, offers Restart, and a docking win ends it as a met sortie with both planes reported; "
        + "CM02 flown on an Ironman's seats offers no Restart, and the captain's crash ends it failed with the captain down. Each result "
        + "applied to the career pays CM01's fee, wrecks the crashed plane and moves the act on only on the win")]
    internal static void CareerLegends(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, CampaignSequence.FileName);
        var story = CampaignSequence.Load(ctx.Zrdr);
        ctx.RequireData(ctx.ChapterGamez(story[0].ChapterFolder), $"{story[0].ChapterFolder}'s world");

        var warhawks = Enumerable.Range(0, 2).Select(i =>
        {
            var build = new CustomPlaneDef { Name = $"Legend {i + 1}", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
            build.Guns[0] = new GunChoice(2, false);
            return build;
        }).ToArray();
        var gang = CareerState.New("Legends Suite", 7, warhawks, CareerTunes.Quiet with { Heat = CareerTunes.Quiet.Heat with { LegendsOn = true } });
        gang.AdvanceDays(21);
        gang.Planes[0].Damage(ArmourZone.Nose, 2);
        int pilot = gang.Hands.Crew.First(c => c.IsPilot && c.IsFit && c != gang.Hands.Captain).Id;
        var seats = CareerSorties.LegendsOf(gang, 0, 1, pilot, out string? refusal);
        if (gang.Legends.Running is not { } act || seats is not { } cm01)
        {
            ctx.Check(false, $"the act runs and seats the captain and a wingman ({refusal})");
            return;
        }

        var won = FlyLegends(ctx, cm01, 0, (session, captain) =>
        {
            var nose = captain.Damage!.Parts["nose"];
            ctx.Check(nose.Armor < nose.Def.MaxArmor && session.Career == null && session.RestartOffered,
                $"CM01 flies the captain's plane with its nose armour at {nose.Armor:0.#} of {nose.Def.MaxArmor:0.#}, no career director, Restart offered");
            var wingman = session.Campaign!.Roster.GetValueOrDefault(Session.Campaign.CampaignDirector.WingmanName);
            ctx.Check(session.Campaign.WingmanSeat is { Plane: 1 } && session.Campaign.WingmanNode == StockAirframes.Node(10)
                      && wingman != null && ReferenceEquals(session.Legends!.Aircraft[1], wingman),
                $"the mission's wingman block flies the gang's second Warhawk (seat {session.Campaign.WingmanSeat?.Plane}, {session.Campaign.WingmanNode})");
            ctx.Check(!session.Campaign.HasStore, $"the mission keeps no campaign profile");
            ctx.Check(session.Campaign.Graph!.NotifyDockingComplete(), $"the docking win lands");
        });
        if (won != null)
        {
            ctx.Check(won.Result.PrimaryMet && !won.CaptainDown && won.Result.Planes.Select(p => p.Plane).SequenceEqual(new[] { 0, 1 }),
                $"the win ends a met sortie reporting planes {string.Join(", ", won.Result.Planes.Select(p => p.Plane))}");
            var paid = gang.CompleteLegendsMission(won.Result.PrimaryMet, won.Result.Objectives, won.Result)!;
            ctx.Check(paid.Fee > 0 && act.NextMission == 1 && gang.Planes.All(p => p.CanFly),
                $"the career pays CM01's fee {paid.Fee} and moves the act to mission {act.NextMission}");
        }

        var cm02 = CareerSorties.LegendsOf(gang, 0, null, null, out refusal);
        if (cm02 is not { } solo)
        {
            ctx.Check(false, $"the act seats CM02's captain ({refusal})");
            return;
        }

        var lost = FlyLegends(ctx, solo with { SecondChances = false, Ironman = true }, act.NextMission ?? -1, (session, captain) =>
        {
            ctx.Check(!session.RestartOffered, $"an Ironman's Legends mission offers no Restart");
            captain.DebugForceCrash();
        });
        if (lost != null)
        {
            ctx.Check(!lost.Result.PrimaryMet && lost.CaptainDown && lost.Result.Planes is [{ Plane: 0, Crashed: true }],
                $"the captain's crash ends CM02 failed with the captain down");
            var failed = gang.CompleteLegendsMission(lost.Result.PrimaryMet, lost.Result.Objectives, lost.Result)!;
            ctx.Check(failed.Fee == 0 && failed.Flown!.Wrecked.SequenceEqual(new[] { 0 }) && !gang.Planes[0].CanFly && act.NextMission == 1,
                $"the career pays nothing, wrecks the captain's plane and keeps the act on mission {act.NextMission}");
        }
    }

    /// <summary>Checks that <paramref name="session"/>'s standing pause board charts <paramref name="own"/> in the ownship
    /// art and exactly <paramref name="wingmen"/> in the grey, each where it flies now. The session stands on <see cref="PlainChart"/>.</summary>
    internal static void CheckChart(TestContext ctx, GameSession session, string who, FlightController own, params FlightController[] wingmen)
    {
        var planes = (session.Boards?.PauseSheetBoard?.Shown?.Overlays ?? Array.Empty<CSVM.UI.Boards.BoardPanel>()).SelectMany(p => p.Pictures).ToList();
        List<Vector2> At(string art) => planes.Where(p => p.Art.Name == art).Select(p => new Vector2(p.X, p.Y)).ToList();
        bool Stands(List<Vector2> shown, FlightController plane) =>
            shown.Any(at => at.DistanceTo(new Vector2(plane.GlobalPosition.X, plane.GlobalPosition.Z)) < 0.5f);
        var mine = At(CSVM.UI.Campaign.MissionMap.OwnShipArt);
        var others = At(CSVM.UI.Campaign.MissionMap.WingmanArt);
        ctx.Check(mine.Count == 1 && Stands(mine, own) && others.Count == wingmen.Length && wingmen.All(w => Stands(others, w)),
            $"{who} charts its own plane at [{string.Join(" ", mine)}] and {wingmen.Length} wingman(s) at [{string.Join(" ", others)}]");
    }

    [Suite("career-orders",
        "the captain's four flight orders on a --career-seed= patrol's AI wingman, issued programmatically: the wingman starts "
        + "on Cover, an order shows on the captain's d-pad with no HUD line and takes hold only after the pilot's Talker delay; Engage at will frees "
        + "the escort to chase, Use rockets shortens the rocket wait, Attack my target puts the captain's target on the gunner, "
        + "Cover holds the Talker leash and turns on an enemy attacking the captain, then on one attacking the wingman; a Hothead starts on Engage at will, "
        + "ignores Cover and obeys Attack my target. The pause's chart shows the captain and that wingman, and a downed wingman leaves it")]
    internal static void CareerOrders(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, PatrolSeed, PausedOnTheChart);
        FlySortie(ctx, PatrolSeed, ObeyOrders);
        FlySortie(ctx, PatrolSeed, HotheadIgnoresCoverMe, SeatHothead);
    }

    [Suite("career-worst-case",
        "a smoke check of the heaviest career sortie the generator makes: the captain and three AI wingmen, each with a seated "
        + "pilot of its own skills, on a threat 5 strike (seed 70: Veteran and Ace planes, four flak batteries, a reserve released "
        + "by the first target down) build and spawn every enemy and every wingman on its pilot's stats, fly 12 s of fixed steps past the launch film "
        + "with no new engine error, and end cleanly with a result for every gang plane; the generator places no enemy zeppelin")]
    internal static void CareerWorstCase(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, StrikeSeed, FlyWorstCase, SeatWorstCase);
    }

    [Suite("career-wingman-launch",
        "the gang's launch from its zeppelin flown whole: on the --career-seed=14136 patrol with two and with three AI wingmen, from the Pandora "
        + "and from Imperial's hangar bay, the wingmen leave the bay one after another, each out of play and not drawn until its own drop, and "
        + "15 s after the last drop every wingman still flies, no two gang planes, the captain included, ever within 50 m of each other; the "
        + "same with the Pandora's launch film skipped at 2 s and at 5 s; under --debug-spectate=enemies no wingman ever leaves the bay")]
    internal static void CareerWingmanLaunch(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, PatrolSeed, (c, session, career, captain) => DropInTurn(c, session, career, captain, skipAt: 2f), WithWingmen(2));
        FlySortie(ctx, PatrolSeed, (c, session, career, captain) => DropInTurn(c, session, career, captain, skipAt: 5f), WithWingmen(3));
        FlySortie(ctx, PatrolSeed, (c, session, career, captain) => DropInTurn(c, session, career, captain), WithWingmen(3));
        foreach (int wingmen in new[] { 2, 3 })
        {
            FlySortie(ctx, PatrolSeed, (c, session, career, captain) => DropInTurn(c, session, career, captain), WithWingmen(wingmen, "--career-own-zep=imperial"));
        }

        FlySortie(ctx, PatrolSeed, StayAboard, WithWingmen(3, "--debug-spectate=enemies"));
    }

    [Suite("career-wingman-runs",
        "an ordered AI wingman flies its chase through: on a --career-seed= patrol, Engage at will chases an enemy past the "
        + "airframe's 1200 m return range from where the chase began with no revert to the formation station, since the "
        + "escort's break-off from the captain is its leash, its gunner never holds a part of the gang's moored zeppelin, "
        + "and the zeppelin holds its mooring; on the strike, every supply dump stands on the enemy team in the "
        + "AI's structure list, and Attack my target to a top-skill wingman on a dump 3 km off, with the captain held 600 m from it and 500 m above, "
        + "keeps the ordered dump on the gunner through the long approach and the dives under the captain, and the wingman destroys it inside 90 s")]
    internal static void CareerWingmanRuns(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, PatrolSeed, ChaseThroughTheReturnRange);
        FlySortie(ctx, WingmanStrikeSeed, StrikeTheOrderedDump, SeatTopWingman);
    }

    [Suite("career-bomb-drop",
        "the career's glidebomb (E41) on a --career-seed= strike: the captain's first left pylon hangs wep_25 as our own glidebomb, wings folded, "
        + "the bomb ring lies on the ground ahead and hides once the pylon is dry, one rocket-trigger pull from level flight short of a supply dump releases it at the plane's velocity, the round keeps "
        + "that horizontal velocity, falls under gravity alone and turns nose-down all the way, detonates on the ground, and the dump "
        + "takes wep_25's 10 HEALTH_DAMAGE scaled by the 1 - d²/155² falloff at its nearest distance from the burst, within 3 m of the ring's point; "
        + "the AI wingman ordered the same bomb flies that pylon empty; photographs the hung bomb, the ring, the unfold, the glide, the fall and the burst")]
    internal static void CareerBombDrop(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, StrikeSeed, DropTheBomb, SeatBombers);
    }

    [Suite("career-mooring",
        "a --career-seed= patrol on C3 far from the mooring (seed 10) builds no zeppelin and shows no Pandora hull, and with a spare "
        + "plane aboard the captain's down ends it at once with no relaunch offered and the HUD saying why; its win with no hookup opens a way out on the line inside "
        + "the nearest map edge still ahead, named by its compass side, marked for the captain and offering the auto-dock button, and crossing that line or pressing that button ends it won with the captain's kill counted; every other career "
        + "flight checks its sortie's zeppelin, and a near one (seed 14136, seed 70) stands the mooring's Pandora alone at its record's seat, "
        + "every damage pool and gun on it on the player's team")]
    internal static void CareerMooring(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, FarSeed, (c, _, career, captain) =>
        {
            c.Check(career.Mission.Zeppelin == null, $"seed {FarSeed} is far from the mooring");
            captain.DebugForceCrash();
            c.Check(career.Ending is { CaptainDown: true } && career.Relaunch.Offered == null && career.Relaunch.Spares.Count == 1
                    && HudLines(captain).Contains("NO RELAUNCH: NO ZEPPELIN ON THE MAP", StringComparison.Ordinal),
                $"the far sortie ends at the captain's down with {career.Relaunch.Spares.Count} spare aboard and no relaunch offered, the HUD saying why ({career.Ending}; {HudLines(captain)})");
        }, SeatSpare);
        FlySortie(ctx, FarSeed, (c, session, career, captain) => FlyOutAtTheEdge(c, session, career, captain, press: false), wayOut: true);
        FlySortie(ctx, FarSeed, (c, session, career, captain) => FlyOutAtTheEdge(c, session, career, captain, press: true), wayOut: true);
    }

    [Suite("career-hookup",
        "a --career-seed= patrol on C3 near the mooring (seed 14136) launches from the gang's Pandora and ends on its hook: the launch "
        + "doors open and the trapeze rides the captain through the hangar and drops it, CM01's launch, played as a skippable film with "
        + "the letterbox up, camera1 on its own script and the captain's docking hook out, the guns refused until the drop; the wingman drops "
        + "out of the cargo bay and flies on, the gang's rounds are refused on every pool of its hull while an enemy's pass, the hull's "
        + "hookup rows arm, a pass through the approach cone before the objectives are met starts nothing, the objectives met show "
        + "MISSION COMPLETED, open the hookup without handing the result on, mark the docking hook for the captain and leave every "
        + "control live; in the auto-land sphere the rows' arming offers the auto-land, and its key plays the hookup film, "
        + "compiled from the mooring's mission, for over 15 s until its mission-complete code ends the sortie on the hook, its "
        + "result not ferried, and the career's debrief charges no ferry fee; then the same on a generated world, whose Pandora drifts round its racetrack; "
        + "the same patrol from a save on Echo moors Echo in the Pandora's place in the gang's colours, hangs the captain on its "
        + "deployed trapeze with no film and drops it after the hang, and the trapeze stows; a pass on the trapeze's approach before the objectives "
        + "hooks nothing, and once they are met the trapeze swings out for the hookup with nobody near, stands out and takes the captain on its approach, "
        + "ending the sortie on the hook with no ferry; Echo at the mooring and the captain on its trapeze are photographed")]
    internal static void CareerHookup(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, PatrolSeed, HookUpHome);

        // A generated world's Pandora drifts round its racetrack, so the launch and the hookup ride a hull under way.
        FlySortie(ctx, DriftingMooring.Seed, HookUpHome, Flying(DriftingMooring), DriftingMooring.Chapter);
        FlySortie(ctx, PatrolSeed, HookUpOnClass, OnClass("echo"));
    }

    [Suite("career-relaunch",
        "a --career-seed= patrol on C3 near the mooring (seed 14136) with a third plane aboard offers the downed captain the relaunch "
        + "(zeppelin-travel decision 15): the seat is held whole, a respawn held through the crash opens nothing and respawns nothing, a fresh press "
        + "opens the list of the one fit spare and the pad's A picks it, its line shown before the captain is rebuilt in the spare's airframe and hung on the "
        + "trapeze while the launch doors open again and CM01's launch replays from its first pose as the same film, then dropped; the wingman's escort follows "
        + "the new plane, a second down ends the sortie with both of the captain's planes reported and the wingman withdrawn; on a "
        + "second flight with three spares a skip 1 s into the launch drops the captain at once, the list opened just before the relaunch wait runs out "
        + "gets a whole wait of its own, the d-pad reaches every spare under a drifting stick, and no pick ends the sortie at the list's end; "
        + "the open list and the relaunch's film are photographed for the user")]
    internal static void CareerRelaunch(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, PatrolSeed, RelaunchFromTheTrapeze, SeatSpare);
        FlySortie(ctx, PatrolSeed, WaitOutTheRelaunch, SeatThreeSpares);
    }

    [Suite("career-defence",
        "a base defence flown the menu's way on C3 (B15): a scratch gang ambushed on its way to Kapuai takes the defence as its contract "
        + "of no fee, with a gunner of skill 6, the gun deck at level 2 and the gas cells at level 3. The gang's Pandora stands at the mooring "
        + "on the player's team, its turrets awake at the gunner's scatter and the gun deck's rate of fire and its broadside stowed, its gas bags "
        + "at the cells' hp and self-sealing, which level 2 lacks; every raider carries a gas bag round and ranks its own targets, the first wave going for a gas bag. The "
        + "turrets hold their fire on the captain hanging on the trapeze while a dented bag seals back to its maximum and no further, "
        + "and fire on a raider held off the hull's side; the second wave holds until half the first is down; every "
        + "raider down wins it, and the career pays no fee and no ferry, picks salvage at the threat floor and clears the defence. "
        + "The turrets engaging are photographed for the user. The same defence from a save on Stonewall moors Stonewall in the "
        + "Pandora's place painted in the save's Black Hat livery, its trapeze deployed, its wingmen dropping from its hangar bay, its turrets awake "
        + "and its gas bags at the cells' hp, photographed at the mooring")]
    internal static void CareerDefence(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlyDefence(ctx);
        FlyDefence(ctx, "stonewall");
    }

    [Suite("career-decals",
        "the player's own decal pictures in a career sortie: a save with one picture on the captain's nose and the wingman's wing and another on "
        + "the gang's hull, read back from its text, flies the base defence. The captain's and the wingman's planes paint the picture off one "
        + "texture, the captain's still wears it as a wreck, and the hull's logo panels show the hull's own over the livery's. With a --decals= folder "
        + "named the smallest logo's class and the largest's wear its first picture and are photographed for the user from 30 and 300 m, the captain's plane with them")]
    internal static void CareerDecals(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        var worn = UI.Hangar.DecalFolder.Current.Pictures is { Count: > 0 } named ? named[0].Pixels : null;
        byte[] plane = worn ?? NetCustomPlaneSuites.OwnPicture(64), logo = worn ?? NetCustomPlaneSuites.OwnPicture(144);
        foreach (string cls in worn == null ? new[] { "altsoba" } : new[] { "altsoba", "san_jacinto" })
        {
            FlyDefence(ctx, cls, state =>
            {
                state.Planes[0].Build.CustomDecals[0] = state.Planes[1].Build.CustomDecals[2] = plane;
                state.Zeppelin.PickLogo(null, logo);
            }, (c, session, career, captain) => OwnDecalsWorn(c, session, career, captain, plane, logo));
        }
    }

    // The textures of a model's materials that hold `pixels`.
    internal static List<Texture2D> OwnTextures(Node? model, byte[] pixels)
    {
        var picture = PictureOf(pixels);
        return Textures(model?.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>() ?? Array.Empty<MeshInstance3D>())
            .Where(t => t.GetImage() is { } image && Near(image, picture)).ToList();
    }

    // The pictures on the gang's hull's logo panels and how many panels show one.
    internal static (List<Image> Pictures, int Panels) LogoShown(GameSession session, CareerDirector career)
    {
        var panels = session.WorldRuntime?.FindNodes(career.GangHull?.Node ?? string.Empty).FirstOrDefault() is Node3D hull ? LogoPanels(hull) : new List<MeshInstance3D>();
        return (Textures(panels).Select(t => t.GetImage()).ToList(), panels.Count);
    }

    // Whether a texture's picture is `drawn`, sampled on a coarse grid and within what a four-bit alpha rounds away.
    internal static bool Near(Image shown, Image? drawn)
    {
        if (shown.GetSize() != drawn?.GetSize())
        {
            return false;
        }

        if (shown.IsCompressed())
        {
            shown.Decompress();
        }

        return Enumerable.Range(0, 256).All(i =>
        {
            int x = (i % 16 * 16) + 8, y = (i / 16 * 16) + 8;
            Color a = shown.GetPixel(x, y), b = drawn.GetPixel(x, y);
            return MathF.Abs(a.A - b.A) < 0.07f && (b.A < 0.1f || (MathF.Abs(a.R - b.R) < 0.07f && MathF.Abs(a.G - b.G) < 0.07f && MathF.Abs(a.B - b.B) < 0.07f));
        });
    }

    // Stock decal `index` as a hull's logo panel shows it, null where the install lacks it.
    internal static Image? StockPicture(GameSession session, int index)
    {
        var picture = session.SessionTextures is { } decals && decals.FindByDecalIndex(index) is { } name ? decals.FindImage(name) : null;
        picture?.FlipY();
        picture?.Resize(Mech3.Paint.DecalPixels.Side, Mech3.Paint.DecalPixels.Side, Image.Interpolation.Cubic);
        return picture;
    }

    internal static Image PictureOf(byte[] pixels) => Image.CreateFromData(Mech3.Paint.DecalPixels.Side, Mech3.Paint.DecalPixels.Side, false, Image.Format.Rgba8, pixels);

    [Suite("career-collectors",
        "the debt collectors' base defence flown the menu's way on C3 (phase 5 B15): a scratch gang with a missed instalment standing takes "
        + "the collectors at Kapuai as its contract. Their two raider waves fly a security company's planes in its livery, every raider "
        + "carrying a gas bag round, the second wave held until half the first is down; every raider down wins it, and the debrief "
        + "clears the debt warning, leaves their wrecks as salvage and keeps the career going. A second flight brings the gang's hull down, "
        + "which loses it with the hull lost, and the debrief finishes the career, plundering nothing, refusing the next defence and "
        + "reading back finished from the save's text")]
    internal static void CareerCollectors(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        if (RaisedDefence(ctx, DefenceKind.Collectors) is { } won)
        {
            FlySortie(ctx, PatrolSeed, (c, session, career, captain) => BeatTheCollectors(c, session, career, captain, won.State, won.Sortie), won.FromMenu);
        }

        if (RaisedDefence(ctx, DefenceKind.Collectors) is { } lost)
        {
            FlySortie(ctx, PatrolSeed, (c, session, career, _) => FallToTheCollectors(c, session, career, lost.State), lost.FromMenu);
        }
    }

    [Suite("career-hunt",
        "the law's heat-100 hunt flown the menu's way on C3 (phase 5 B15): a scratch gang at heat 100 takes the hunt at Kapuai as its contract. "
        + "IA1's multiplayer1zep holds off the mooring on the enemy team as the navy's hull, its damage pools on that team and its "
        + "broadside engaged once the gang is in range, where it runs out and spares aircraft, beside the gang's Pandora; the Kingdom of Hawaii's law ace, minted on the "
        + "career's roster, leads the first raider wave with its name, skills and an objective marker. Every raider down wins it with the "
        + "navy hull still flying, and the debrief settles the law ace as killed or captured")]
    internal static void CareerHunt(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        if (RaisedDefence(ctx, DefenceKind.Hunt) is { } hunt)
        {
            FlySortie(ctx, PatrolSeed, (c, session, career, captain) => BeatTheHunt(c, session, career, captain, hunt.State, hunt.Sortie), hunt.FromMenu);
        }
    }

    [Suite("career-air-race",
        "an air race off a scratch gang's board, staked at the most the gang may stake and settled as the launcher settles it "
        + "(Launcher.CareerRaceEnding, then ApplyCareerEnding, the menu career's save): every world's race course loads from the shipped "
        + "courses, and the race flies its course as a Stunt Race of the wing, the captain and an AI wingman seated as a bot under its "
        + "pilot's name in its plane's airframe, against the tunes' rivals seated after it, its Restart offered under second chances and "
        + "its bests never saved, and leaving the solo race drops its roster. Its briefing, on its chapter and over PLAINS-1, draws the "
        + "world's chart with the course's start in the window, and its launch carries that chart and orders to the load and pause "
        + "screens, where a lobby race takes none. The wingman's posted run beats the captain's, and a quit "
        + "while that first is provisional loses the stake. At time up the finished captain, handed to spectating on the final run's first step with no crash "
        + "camera's wait, leaves the world unharmed and settles nothing while a rival's run goes on. The docking button does nothing to the race before "
        + "the captain has finished, nor while a seat posed as a person is in a run; with only bots in a run the spectating captain is shown it worded "
        + "as leaving, and its press ends the race with the rival's run unfinished. The board's first is then final and pays four times the stake; put "
        + "back by the restart's snapshot, the captain's crash and then its quit each keep that paying first. "
        + "ABLE-TO-FAIL CONTROL: a race still running settles nothing, and a lobby race keeps its bests")]
    internal static void AnAirRaceSettlesItsStakeByPlace(TestContext ctx)
    {
        const string cell = "air race";
        foreach (var (chapter, name) in CareerSorties.AllRaceCourses)
        {
            ctx.Check(Flight.Modes.CourseLibrary.ShippedChoices(chapter).Any(c => c.Name == name), $"[{cell}] {chapter} ships the course {name}");
        }

        // The menu's career feature over a scratch store, the first seed whose start board offers a race.
        var store = new CareerStore(System.IO.Path.Combine(ctx.ScratchDir, "air-race-careers"));
        var career = Enumerable.Range(1, 500).Select(s =>
        {
            var f = new CareerFeature(() => store, newSeed: () => (ulong)s);
            return f.Start("Racing Gang " + s) ? f : null;
        }).First(f => f?.Current?.Voyage.Board.Offers.Any(o => o.Job == JobType.AirRace) == true)!;
        var state = career.Current!;
        var tunes = state.Tunes;
        var offer = state.Voyage.Board.Offers.First(o => o.Job == JobType.AirRace);
        string world = offer.Chapter!;
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterGamez(world), $"{world} gamez");
        career.Accept(offer.Id);
        int stake = state.Jobs.MaxStake;
        ctx.Check(stake > 0 && !state.Jobs.PlaceStake(stake + 1) && state.Jobs.PlaceStake(stake),
            $"[{cell}] the stake takes the most the gang may stake (${stake}) and refuses a dollar over it");
        var flown = state.Jobs.ActiveContract!;
        string snapshot = career.RestartSnapshot()!;
        var lobby = CareerSorties.RaceSpec(SessionSpec.Parse(Array.Empty<string>()), flown, "player_pfighter", null, null, tunes);
        ctx.Check(lobby.WithCareerRace(true).ScoresThrowaway && !lobby.ScoresThrowaway,
            $"[{cell}] a career race's bests are never saved, where a lobby race's are (the control)");
        // The wing: the captain and one AI wingman in the gang's second plane under its first pilot.
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        var wing = new[] { CareerSorties.SeatOf(state.Planes[0], 0, null), CareerSorties.SeatOf(state.Planes[1], 1, null) with { Pilot = SortieOrder.PilotOf(pilot, tunes) } };
        var spec = CareerSorties.RaceSpec(SessionSpec.Parse(NetStuntRaceSuites.RaceArgs(ctx)), flown, "player_pfighter", null, null, tunes, wing).WithCareerRace(true);
        var roster = SeatFields.LocalVersusField(spec.Aircraft, spec.Match, ctx.Data.Messages);
        ctx.Check(spec is { Kind.Stunt: true } && roster?.Length == 2 + tunes.AirRaceRivals && roster[1] is { IsBot: true } wingman && wingman.Callsign.Length > 0 && pilot.Name.StartsWith(wingman.Callsign, StringComparison.Ordinal)
                  && wingman.PlaneNode == StockAirframes.Node(state.Planes[1].Build.Airframe) && roster.Skip(2).All(s => s.IsBot),
            $"[{cell}] the race is a Stunt Race of the captain, wingman {pilot.Name} in seat 1 in {StockAirframes.Node(state.Planes[1].Build.Airframe)} and {tunes.AirRaceRivals} rivals after it on {world} ({spec.Match.VsBots.Count} bot(s), roster {string.Join(", ", roster?.Select(s => s.Callsign + "/" + s.PlaneNode) ?? Array.Empty<string>())})");
        CheckRaceChart(ctx, $"{cell} on {world}", CareerSortieDraft.Open(career, ctx.Data), spec, lobby);
        var plains = GeneratedWorld.ParseCourseFolder("PLAINS-1")!;
        using (GeneratedRaceCourses.With(new[] { ("PLAINS-1", "Plains_Oval") }))
        {
            // Without a renderer the chart would hang on what the machine's map cache holds.
            using var tiles = DisplayServer.GetName() == "headless" ? new BlankMapTiles(System.IO.Path.Combine(ctx.ScratchDir, "air-race-maps")) : null;
            var over = flown with { Chapter = BiomeProfile.Named(plains.Biome)!.Chapter, Generated = plains };
            CheckRaceChart(ctx, $"{cell} over PLAINS-1", CareerSortieDraft.Open(career, ctx.Data, flown: over),
                CareerSorties.RaceSpec(SessionSpec.Parse(Array.Empty<string>()), over, "player_pfighter", null, null, tunes).WithCareerRace(true), lobby: null);
        }

        if (roster == null)
        {
            return;
        }

        // The launcher's own field seats the solo race, and leaving it drops the roster, so a solo sortie after it flies none.
        var net = new NetFlight(_ => { }, () => { });
        net.SeatRaceBots(spec, ctx.Data.Messages, Flight.Modes.CourseLibrary.ForLaunch(ctx.DataRoot, spec.Det));
        int raced = net.Roster?.Count ?? 0;
        net.Close();
        ctx.Check(raced == roster.Length && net.Roster == null,
            $"[{cell}] a solo race seats {raced} of {roster.Length} seats, and leaving it leaves no roster for a solo sortie after it ({net.Roster?.Count ?? 0} seats)");

        var ambient = NetCombatSuites.Ambient.Save();
        var end = NetCombatSuites.Ends.Open(ctx, spec, transport: null, isHost: true, offer.Seed, roster);
        try
        {
            var session = end.Session;
            if (!end.Built || session.RaceDirector?.Race is not { } race || session.SeatRigs.Count == 0 || session.SeatRigs[0].Controller is not { } captain)
            {
                ctx.Check(false, $"[{cell}] the session builds the race");
                return;
            }

            for (int step = 0; race.Phase == Flight.Modes.StuntRacePhase.Opening && step < Mathf.RoundToInt(10f / GameClock.FixedDt); step++)
            {
                session._PhysicsProcess(GameClock.FixedDt);
            }

            ctx.Check(session.RestartOffered, $"[{cell}] a career race under second chances offers Restart");

            // Runs are posted rather than flown: the course's own gate tests are stunt-race-bot's. The captain finishes first.
            // The docking button through the seat's own read, as a held key reaches it.
            void Dock(bool held) => captain.HoldActionForTest(InputAction.AutoLand, held);
            race.RunStarted(0);
            Dock(true);
            session._PhysicsProcess(GameClock.FixedDt);
            Dock(false);
            ctx.Check(!race.Ended && !captain.AutoLandOffered,
                $"[{cell}] the docking button does nothing to the race before the captain has finished (offered {captain.AutoLandOffered}, {race.Phase})");
            race.RunFinished(0, 2f);
            ctx.Check(Launcher.CareerRaceEnding(session, quit: false, tunes, wingmen: 1) == null,
                $"ABLE-TO-FAIL CONTROL: [{cell}] a race still running settles nothing ({race.Phase})");

            // Each settlement through the launcher's own seams; the wager is the Wager lines the career saved.
            int Wager() => career.Current!.Ledger.Entries.Where(e => e.Category == LedgerCategory.Wager).Sum(e => e.Cash);
            (SortieEnding? Ending, SortieOutcome? Outcome) Settle(bool quit) =>
                Launcher.CareerRaceEnding(session, quit, tunes, wingmen: 1) is { } ending ? Launcher.ApplyCareerEnding(career, flown, ending) : (null, null);

            // The wingman's posted run beats the captain's, a first only until the race ends; a quit then is the wing's exit.
            ctx.Check(race.Of(1) != null && race.RunStarted(1), $"[{cell}] the AI wingman races as racer 1");
            race.RunFinished(1, 1f);
            var (left, _) = Settle(quit: true);
            int quitLoss = Wager();
            ctx.Check(race.PlaceOf(1) == 1 && !race.Ended && left is { Quit: true, Result.RacePlace: 0, PrimaryMet: false } && quitLoss == -stake,
                $"[{cell}] a quit while the wingman's first is provisional loses the stake (place {left?.Result.RacePlace}, wager {quitLoss}, {race.Phase})");

            // The race's end makes that first final, and it settles on the wing's best place.
            career.Restore(snapshot);

            // Time up with a rival still in a run. On the first final-run step the finished captain spectates and its
            // aeroplane leaves the world unharmed. No crash camera's wait leaves time for a crash to lose the place.
            race.RunStarted(2);
            race.Advance(race.TimeLeft + 1f);
            int handoffSteps = 0;
            for (; !captain.Spectating && !race.Ended && handoffSteps < Mathf.RoundToInt((captain.CrashCameraSeconds + 2f) / GameClock.FixedDt); handoffSteps++)
            {
                session._PhysicsProcess(GameClock.FixedDt);
            }

            var handedAt = captain.WorldPosition;
            for (int step = 0; step < 30 && !race.Ended; step++)
            {
                session._PhysicsProcess(GameClock.FixedDt);
            }

            bool despawned = captain is { Spectating: true, Inert: true, InPlay: false, Crashed: false } && captain.WorldPosition == handedAt;
            var watching = race.Ended ? null : Launcher.CareerRaceEnding(session, quit: false, tunes, wingmen: 1);
            ctx.Check(despawned && handoffSteps <= 1 && race.Phase == Flight.Modes.StuntRacePhase.FinalRun && watching == null,
                $"[{cell}] on the final run's first step the captain, its run finished, spectates ({handoffSteps} step(s), crash camera {captain.CrashCameraSeconds:0.0} s unwaited) and its aeroplane leaves the world, still and never crashed, settling nothing while the race runs (spectating {captain.Spectating}, inert {captain.Inert}, crashed {captain.Crashed}, moved {captain.WorldPosition.DistanceTo(handedAt):0.0} m, {race.Phase})");

            // A rival seat posed as a person still in a run withholds the offer, and the button then ends nothing.
            var rival = session.SeatRigs[2].Controller!;
            rival.IsBotSeat = false;
            Dock(true);
            session._PhysicsProcess(GameClock.FixedDt);
            Dock(false);
            rival.IsBotSeat = true;
            ctx.Check(!race.Ended && !captain.AutoLandOffered && race.Of(2) is { InRun: true },
                $"[{cell}] while another person is in a run the finished captain is offered nothing and the button ends nothing (offered {captain.AutoLandOffered}, {race.Phase})");

            // With only bots in a run the spectating captain is offered the button, worded as leaving, and its press ends the race.
            session._PhysicsProcess(GameClock.FixedDt);
            captain._Process(GameClock.FixedDt);
            string prompt = captain.PilotHud.AutoDock is { Visible: true } dock ? dock.Line : "";
            ctx.Check(captain is { AutoLandOffered: true, Spectating: true, Inert: true } && prompt.StartsWith("Press ", StringComparison.Ordinal) && prompt.EndsWith(" to leave", StringComparison.Ordinal),
                $"[{cell}] the finished captain, spectating with its aeroplane gone, is shown the button to end the race ('{prompt}')");
            int boardPlace = race.PlaceOf(1);
            Dock(true);
            session._PhysicsProcess(GameClock.FixedDt);
            Dock(false);
            var (won, outcome) = Settle(quit: false);
            int wager = Wager();
            ctx.Check(race.Ended && race.Of(2) is { InRun: false, Finished: false } && boardPlace == 1 && won is { Result.RacePlace: 1, PrimaryMet: true } && outcome?.Fee == 4 * stake && wager == 3 * stake
                      && career.Current!.Jobs.ActiveContract == null,
                $"[{cell}] the button ends the race with a rival's run unfinished, and the wingman's first on the board pays four times the stake, ${3 * stake} up on the wager (ended {race.Ended}, board place {boardPlace}, place {won?.Result.RacePlace}, purse {outcome?.Fee}, wager {wager})");

            // After the end, a crash and a quit by the captain each leave the wingman's final first standing.
            career.Restore(snapshot);
            captain.DebugForceCrash();
            var (crashed, _) = Settle(quit: false);
            int crashWin = Wager();
            career.Restore(snapshot);
            var (quitted, _) = Settle(quit: true);
            int quitWin = Wager();
            ctx.Check(crashed is { Result.RacePlace: 1, PrimaryMet: true } && crashWin == 3 * stake && quitted is { Quit: true, Result.RacePlace: 1 } && quitWin == 3 * stake,
                $"[{cell}] put back by the restart's snapshot, the captain's crash and then its quit each keep the wingman's first, which pays (wager {crashWin} and {quitWin})");
        }
        finally
        {
            end.Close();
            ambient.Restore();
        }
    }

    [Suite("career-air-race-flags",
        "an air race launched from the command line on the live launcher, with no board, save or menu: --career-contract-seed= with "
        + "--career-job=air-race over C3 flies the Stunt Race the career board launches, its chart and orders kept for the pause screen. "
        + "The race flies the course the contract's seed draws, its window opens, and its field is the captain, two named AI wingmen in the "
        + "fresh gang's airframe and the tunes' rivals. --plane=, --loadout=, --infinite-ammo and --no-damage hold on the captain, "
        + "and the bots keep their own plane, guns and damage. Over PLAINS-1 the race takes the course laid on that world. "
        + "ABLE-TO-FAIL CONTROL: C1C, a world with no course, flies a patrol")]
    internal static void AnAirRaceFliesFromItsFlags(TestContext ctx)
    {
        const string world = "C3";
        const ulong seed = 23;
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterGamez(world), $"{world} gamez");
        if (ctx.Host.GetParent() is not Launcher launcher)
        {
            ctx.Check(false, $"the suite runs under the launcher");
            return;
        }

        SessionSpec Flags(params string[] more) => CareerSorties.ResolveSpec(SessionSpec.Parse(
            new[] { $"--career-contract-seed={seed}", "--career-job=air-race", "--det", "--mute", "--no-pads" }.Concat(more).ToArray()));
        var plain = Flags("--chapter=C1C");
        var ambient = NetCombatSuites.Ambient.Save();
        var restore = launcher.ExitDestination;
        NetCombatSuites.Ends? end = null;
        try
        {
            ctx.Check(ReferenceEquals(launcher.SeedRace(plain), plain) && CareerSorties.ContractFor(plain.World)?.Contract.Job == JobType.Patrol,
                $"ABLE-TO-FAIL CONTROL: C1C has no race course and flies a {CareerSorties.ContractFor(plain.World)?.Contract.Job}");
            var generated = launcher.SeedRace(Flags("--stage=generated:plains,1"));
            ctx.Check(generated is { Kind.Course: ("PLAINS-1", "Plains_Oval"), World: { CareerRace: true, GeneratedSeed: 1 } },
                $"over PLAINS-1 the race flies the course laid on that world ({generated.Kind.Course}, {generated.World.Stage})");

            launcher.LaunchedFrom(new CareerSortieExit(CareerSorties.DirectContract(JobType.AirRace, seed, world), 0, Array.Empty<MenuSeatChoice>()));
            var spec = launcher.SeedRace(Flags($"--chapter={world}", "--career-wingmen=2", "--plane=player_fury", "--loadout=pbloodhawk", "--infinite-ammo", "--no-damage", "--career-captain-skill=9"));
            ctx.Check(launcher.CareerOrders(spec) is { ChartAt: not null }, $"the race's launch carries the contract's chart and orders");

            var net = new NetFlight(_ => { }, () => { });
            net.SeatLocalField(spec, ctx.Data.Messages, CourseLibrary.ForLaunch(ctx.DataRoot, spec.Det));
            var roster = net.Roster ?? Array.Empty<NetSeat>();
            net.Close();
            end = NetCombatSuites.Ends.Open(ctx, spec, transport: null, isHost: true, seed, roster);
            var session = end.Session;
            var seats = end.Built ? session.SeatRigs.Select(r => r.Controller).OfType<FlightController>().ToArray() : Array.Empty<FlightController>();
            if (session.RaceDirector?.Race is not { } race || seats.Length == 0 || seats[0].Modes.Stunt?.Course is not { } course)
            {
                ctx.Check(false, $"the session builds the race ({seats.Length} seat(s), {session.MenuRefusal})");
                return;
            }

            string drawn = CareerSorties.RaceCourse(world, seed)!;
            ctx.Check(session.Career == null && course.Chapter == world && course.Name == drawn && course.Sequence.Count > 0,
                $"the race flies {course.Chapter}/{course.Name}, {course.Sequence.Count} entries, the course seed {seed} draws ({drawn})");
            var tunes = CareerTunes.Default;
            string starter = StockAirframes.Node(tunes.Sortie.StartingAirframes[0]);
            ctx.Check(seats.Length == 3 + tunes.AirRaceRivals && !seats[0].IsBotSeat && seats.Skip(1).All(s => s.IsBotSeat)
                    && roster.Skip(1).Take(2).All(s => s.PlaneNode == starter && s.Callsign.Length > 0),
                $"the field is the captain, 2 wingmen in {starter} and {tunes.AirRaceRivals} rivals ({string.Join(", ", roster.Select(s => s.Callsign + "/" + s.PlaneNode))})");
            for (int step = 0; !race.MayStartRun && step < Mathf.RoundToInt(10f / GameClock.FixedDt); step++)
            {
                session._PhysicsProcess(GameClock.FixedDt);
            }

            ctx.Check(race.MayStartRun && session.RestartOffered, $"the race's window opens and its Restart is offered ({race.Phase}, {race.TimeLeft:0} s left)");
            var stock = StockLoadouts.Load();
            string Guns(FlightController s) => string.Join(" ", s.Weapons.Loadout!.FirableGuns.Select(g => g.Weapon.Id));
            string Stock(string def) => string.Join(" ", stock.For(def)!.Guns.Where(g => !g.Turret).Select(g => StockLoadouts.GunWeaponId(g.Caliber, g.Ammo)));
            string wingStock = stock.All.First(d => d.Value.Model == starter).Key;
            ctx.Check(spec.Aircraft.PlaneName == "player_fury" && Guns(seats[0]) == Stock("pbloodhawk") && Guns(seats[0]) != Stock("pfury") && Guns(seats[1]) == Stock(wingStock),
                $"--plane= and --loadout= hold on the captain alone (captain's guns {Guns(seats[0])}, a wingman's {Guns(seats[1])})");
            ctx.Check(seats[0].Bonus == tunes.Sortie.FullPilotBonus && seats.Skip(1).All(s => ReferenceEquals(s.Bonus, PilotBonus.None)) && spec.ScoresThrowaway,
                $"--career-captain-skill=9 is felt by the captain alone, and the race's times are kept from the player's course records");
            ctx.Check(seats[0] is { NoDamage: true, Weapons.InfiniteAmmo: true } && seats.Skip(1).All(s => !s.NoDamage),
                $"--infinite-ammo and --no-damage hold on the captain, and no bot is spared damage");
        }
        finally
        {
            end?.Close();
            ambient.Restore();
            launcher.LaunchedFrom(new CareerSortieExit(CareerSorties.DirectContract(JobType.AirRace, seed, world), 0, Array.Empty<MenuSeatChoice>()));
            launcher.ExitDestination = restore;
            // No later suite's board may roll races the launcher listed here.
            GeneratedRaceCourses.Set(new CourseLibrary("res://data/no_courses", null));
        }
    }

    [Suite("career-crossing",
        "an ambush on a Hawaii crossing flown the menu's way (C21): the first scratch gang ambushed on its trip from Kapuai to Hollywood "
        + "takes the defence of no fee at Hollywood's threat floor over the open-sea world its seed draws, not Hollywood's. Its briefing's "
        + "title card names the trip, not the borrowed world's port, and its map is open sea, no chapter's sheet, pinning the raiders; "
        + "so does the debrief's once the defence is settled. On C1C and C2B "
        + "the built world's ground is water under the fight's middle, the start and every raider, and the middle lies beyond the mooring "
        + "radius of the world's Pandora record. The flight starts in the air at the spec's start with no zeppelin of the gang's, every raider "
        + "spawns, the second wave holds until half the first is down, and every raider down wins it, paying no fee and clearing the defence; "
        + "the wrecks sink, so it leaves no salvage. A frame over the water is photographed for the user")]
    internal static void CareerCrossing(TestContext ctx)
    {
        foreach (string sea in CareerSorties.OpenSeaWorlds)
        {
            ctx.RequireData(ctx.ChapterGamez(sea), $"{sea}'s world");
        }

        var tunes = CareerTunes.Default;
        var stock = StockLoadouts.Load();
        CareerState? state = null;
        for (ulong seed = 0; seed < 500 && state == null; seed++)
        {
            var gang = CareerState.New("Crossing Gang", seed, tunes.Sortie.StartingAirframes.Select((airframe, i) =>
                CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
            state = gang.Travel("hollywood").Ambush ? gang : null;
        }

        if (state?.Jobs.TakeDefence() is not { Job: JobType.Defence, Fee: 0, Generated: null } defence || state.Jobs.PendingDefenceKind != DefenceKind.Crossing)
        {
            ctx.Check(false, $"a gang ambushed on its crossing to Hollywood takes a defence of no fee at sea ({state?.Jobs.ActiveContract}, {state?.Jobs.PendingDefenceKind})");
            return;
        }

        ctx.Check(CareerSorties.OpenSeaWorlds.Contains(defence.Chapter) && defence.Threat == tunes.ThreatFloorOf(CareerRegion.Hollywood),
            $"career seed {state.Seed}'s crossing flies {defence.Chapter} at threat {defence.Threat}");
        CrossingBriefing(ctx, state);
        foreach (string sea in CareerSorties.OpenSeaWorlds)
        {
            var catalogue = CareerLandSites.Load().OnLand(sea, CareerSorties.HarvestSites(sea, ctx.Zrdr, ctx.ChapterZrdr(sea), ctx.Data.LoadMissionZrdr));
            var mission = CareerSorties.Generate(sea, defence with { Chapter = sea }, catalogue, CareerSorties.SeedWingmen, defence: DefenceKind.Crossing);
            ctx.WithPrivateWorld(sea, collision: true, world =>
            {
                var probe = WorldGroundProbe.ForScene(new GodotWorldQuery(world.Session.Root), world.Session.Builder.Scene);
                var points = mission == null ? new List<Vector3>() : mission.Enemies.Select(e => e.Position).Prepend(mission.PlayerStart).Prepend(mission.Centre).ToList();
                var dry = points.Where(p => probe.Sample(p.X, p.Z) is not { Water: true }).ToList();
                float off = mission == null || catalogue.Mooring is not { } m ? 0f : new Vector2(mission.Centre.X - m.Position.X, mission.Centre.Z - m.Position.Z).Length();
                ctx.Check(mission is { Zeppelin: null } && dry.Count == 0 && off > tunes.Sortie.MooringRadius,
                    $"{sea}: water under the middle, the start and {points.Count - 2} raiders ({string.Join(", ", dry.Select(p => $"({p.X:0},{p.Z:0})"))} dry), the middle {off:0} m from the Pandora record");
            });
        }

        var wingmen = SortieOrder.DefaultPilots(state, Enumerable.Range(1, state.Planes.Count - 1).ToList());
        var picks = state.Planes.Select((_, i) => SeatPick.Slug(i) with { Pilot = i == 0 ? null : wingmen[i - 1] }).ToList();
        if (SortieOrder.Create(state, picks, _ => 0, out string? refusal) is not { } order)
        {
            ctx.Check(false, $"the gang makes a flight check order for the crossing: {refusal}");
            return;
        }

        var sortie = CareerSorties.SortieOf(order, state);
        ctx.Check(sortie.Defence?.Kind == (int)DefenceKind.Crossing && sortie.Target == null, $"the launch carries the crossing ({sortie.Defence?.Kind}) and no faction ({sortie.Target})");
        var build = state.Planes[order.Seats[0].Plane].Build;
        SessionSpec FromMenu(SessionSpec cli) => SessionSpec.FromCareer(cli, defence.Chapter, sortie,
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { order.Seats[0].Fit() }, new CustomPlaneDef?[] { build });
        FlySortie(ctx, PatrolSeed, (c, session, career, captain) => MeetTheRaidersAtSea(c, session, career, captain, state), FromMenu, defence.Chapter);
    }

    [Suite("career-overland",
        "an ambush into a region with a generated biome flown the menu's way (C22): the first scratch gang moored at Hollywood and ambushed "
        + "on its trip to Sky Haven takes the defence of no fee at Sky Haven's threat floor over a plains world drawn on its own stream from "
        + "the ambush's seed. The world builds, the flight starts in the air at the spec's start with no zeppelin of the gang's, the captain "
        + "and every raider stand over the world's square and above its ground, every raider spawns, the second wave holds until half the "
        + "first is down, and every raider down wins it, paying no fee and clearing the defence. A frame of the fight is photographed for the user")]
    internal static void CareerOverland(TestContext ctx)
    {
        string borrowed = BiomeProfile.Named("plains")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(borrowed), $"{borrowed}'s world");
        var tunes = CareerTunes.Default;
        var stock = StockLoadouts.Load();
        CareerState? state = null;
        for (ulong seed = 0; seed < 500 && state == null; seed++)
        {
            var gang = CareerState.New("Overland Gang", seed, tunes.Sortie.StartingAirframes.Select((airframe, i) =>
                CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
            state = gang.Voyage.MoorAt("hollywood") && gang.Travel("sky-haven").Ambush ? gang : null;
        }

        if (state?.Jobs.TakeDefence() is not { Job: JobType.Defence, Fee: 0, Generated: { Biome: "plains" } stage } defence || state.Jobs.PendingDefenceKind != DefenceKind.Overland)
        {
            ctx.Check(false, $"a gang ambushed on its trip to Sky Haven takes a defence of no fee over the plains ({state?.Jobs.ActiveContract}, {state?.Jobs.PendingDefenceKind})");
            return;
        }

        // The seeds, so a later change to the generated ground can refly this fight.
        ctx.Note($"career seed {state.Seed}'s overland ambush flies the {stage.Biome} world {stage.Seed}{(stage.Coast ? " coast" : "")} over {defence.Chapter} at threat {defence.Threat}, contract seed {defence.Seed}");
        ctx.Check(defence.Threat == tunes.ThreatFloorOf(CareerRegion.Colorado) && stage == CareerPorts.Of("amarillo")!.StageFor(defence.Seed, tunes, CareerSorties.OverlandStream),
            $"the ambush flies Amarillo's {stage.Biome} on the overland stream at Sky Haven's threat floor ({defence.Threat})");
        var grid = GeneratedSites.Solve(stage.Biome, stage.Seed, defence, stage.Coast);
        var wingmen = SortieOrder.DefaultPilots(state, Enumerable.Range(1, state.Planes.Count - 1).ToList());
        var picks = state.Planes.Select((_, i) => SeatPick.Slug(i) with { Pilot = i == 0 ? null : wingmen[i - 1] }).ToList();
        if (SortieOrder.Create(state, picks, _ => 0, out string? refusal) is not { } order)
        {
            ctx.Check(false, $"the gang makes a flight check order for the overland ambush: {refusal}");
            return;
        }

        var sortie = CareerSorties.SortieOf(order, state);
        ctx.Check(sortie.Defence?.Kind == (int)DefenceKind.Overland && sortie.Target == null && sortie.Generated == stage,
            $"the launch carries the overland ambush ({sortie.Defence?.Kind}), its world ({sortie.Generated}) and no faction ({sortie.Target})");
        var build = state.Planes[order.Seats[0].Plane].Build;
        SessionSpec FromMenu(SessionSpec cli) => SessionSpec.FromCareer(cli, defence.Chapter, sortie,
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { order.Seats[0].Fit() }, new CustomPlaneDef?[] { build });
        FlySortie(ctx, PatrolSeed, (c, session, career, captain) => MeetTheRaidersOverland(c, session, career, captain, state, grid), FromMenu, defence.Chapter);
    }

    [Suite("career-hangar-shots",
        "photographs the gang's Pandora on C3's near patrol (seed 14136) for the user to judge, its hangar's four lamps lit by the launch: the hull whole and stowed, the captain "
        + "launched at five of CM01's launch moments through the film's letterboxed camera and from outside, its hook close up, a second "
        + "launch replaying from the first pose, and the hookup film mid-play through its own camera and from outside, into a montage in the run's scratch")]
    internal static void CareerHangarShots(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, PatrolSeed, PhotographHangar);
    }

    [Suite("career-bounty-duel",
        "a --career-seed= duel (seed 284) and bounty (seed 598) on C3 (B15): each spawns its target Broadway Bomber's roster ace (B12), "
        + "the one a fresh career of the seed hunts, on the enemy team "
        + "with its name, its nine stats from its four skills and an objective marker. The duel seats no "
        + "wingman, starts the ace 2 km ahead head-on at the captain's altitude with stock guns and empty pylons, keeps the "
        + "captain's rocket rack hung but empty, and the captain's down ends it unpaid with a spare aboard and no relaunch "
        + "offered. With every hidden item revealed, the duel's hit-rate bonus (B18) is on the HUD and its down meets none. The bounty's ace leads an escort on its route, and the ace down then a quit pays the primary. The career "
        + "of each seed settles its ace from the result: the duel's, still up, escapes, and the bounty's, downed, is killed or jailed. Each ace is "
        + "photographed for the user")]
    internal static void CareerBountyDuel(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        // B18: the board revealing everything, the duel's hit-rate bonus is posted.
        FlySortie(ctx, DuelSeed, FlyDuel, spec => RevealAll(SeatRocketCaptain(SeatSpare(spec))));
        FlySortie(ctx, BountySeed, FlyBounty);
    }

    [Suite("career-client-defence",
        "a --career-seed= client defence on C3 (B16), near the mooring (seed 1086, the client flying Imperial) and far from it (seed 2963, the "
        + "client flying Chicago), each class on M01's cargozep1 record (HullChoice): the client's hull stands on the player's team at that record's position and holds there, beside the gang's Pandora near the mooring and alone far from "
        + "it; the captain's rounds are refused on its pools and a raider's torpedo passes; every raider carries a gas bag round, the first wave going for a gas bag, and ranks "
        + "its own targets. Near, the second wave holds until half the first is down and every raider down wins it; far, the client's hull "
        + "holds with fewer than half its gas bags down and falls at half, rounded up, which loses it unpaid. A third flight puts the captain on a raider's tail, and the raider, its torpedo ready, holds its gas "
        + "bag. The client's hull is photographed for the user. Over the plains world 1 the client is the class its draw gives, "
        + "every turret on it awake on the player's team, and a raider brought over the top one is taken as a target")]
    internal static void CareerClientDefence(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, ClientSeed, DefendTheClient);
        FlySortie(ctx, FarClientSeed, LoseTheClient);
        FlySortie(ctx, FarClientSeed, PressPastThePursuer);
        FlyOurClient(ctx, JobType.ClientDefence);
    }

    [Suite("career-weather-flown",
        "a C4 patrol launched the menu's way (seed 3) whose contract rolls M05's weather (B17) carries M05 as its spec's weather "
        + "source, and its sky flies M05's weather.json in place of IA1's: every fog zone and the precipitation are M05's, which "
        + "differ from IA1's, the Enhanced lighting tune reads C4/M05's lighting.json block, and the world keeps its own day. "
        + "A --career-seed= patrol on C3 (seed 46) whose contract rolls an ambush, revealed: the radio calls it at the start, its wave "
        + "stands inert above the flight's start until half the first wave is down, then flies in with AMBUSH! on the HUD; with every "
        + "objective met the sortie flies on while the ambush flies, and the ambush down wins it. Its result records where the ambush came "
        + "in and where each enemy fell, for the debrief's chart. A patrol over generated Islands whose contract rolls rain flies rain: "
        + "its spec's weather and the sky's laid kind are the contract's, the overlay's rain falls, and the mission flies the rolled kind, "
        + "which pays its share. A " + DryWeatherWorld + " patrol whose contract rolls rain over a dry mission sky flies it the same way")]
    internal static void CareerWeatherFlown(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(WeatherWorld), $"{WeatherWorld}'s world");
        FlySortie(ctx, WeatherSeed, FliesTheRolledWeather, OnWorld(WeatherWorld, JobType.Patrol, WeatherSeed), WeatherWorld);
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, AmbushSeed, FlyIntoTheAmbush, spec => RevealAll(CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load())));

        string islands = BiomeProfile.Named("islands")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(islands), $"{islands}'s world");
        var wet = Enumerable.Range(1, 400).Select(s => Job(JobType.Patrol, (ulong)s, islands) with { Generated = new GeneratedStage("islands", 1, false) })
            .First(c => ContractModifiers.OverlayOf(c) == BiomeProfile.WeatherKind.Rain);
        FlySortie(ctx, wet.Seed, (c, session, career, captain) =>
        {
            var laid = session.Weather?.Mission;
            c.Check(session.Spec.World.Weather == BiomeProfile.WeatherKind.Rain && laid?.Kind == BiomeProfile.WeatherKind.Rain && laid.RainLaid && career.Mission.OverlayFlown,
                $"seed {wet.Seed}'s islands patrol rolls rain and flies {BiomeProfile.NameOf(session.Spec.World.Weather)}, its sky laid with {(laid == null ? "nothing" : BiomeProfile.NameOf(laid.Kind))}{(laid?.RainLaid == true ? " and rain falling" : ", no rain")}, the rolled kind {(career.Mission.OverlayFlown ? "flown" : "not flown")} for its share");
        }, Flying(wet), islands);

        // A chapter job lays its rolled kind over the mission sky it flies, on a dry world.
        ctx.RequireData(ctx.ChapterGamez(DryWeatherWorld), $"{DryWeatherWorld}'s world");
        var chapterWet = Enumerable.Range(1, 400).Select(s => Job(JobType.Patrol, (ulong)s, DryWeatherWorld))
            .First(c => ContractModifiers.Roll(c, CareerWeather.Shipped, CareerTunes.Default).Overlay == BiomeProfile.WeatherKind.Rain);
        FlySortie(ctx, chapterWet.Seed, (c, session, career, captain) =>
        {
            var laid = session.Weather?.Mission;
            c.Check(session.Spec.World.Weather == BiomeProfile.WeatherKind.Rain && laid?.Kind == BiomeProfile.WeatherKind.Rain && laid.RainLaid && career.Mission.OverlayFlown,
                $"seed {chapterWet.Seed}'s {DryWeatherWorld} patrol rolls rain over {career.Mission.WeatherMission ?? "the world's own"} sky and flies {BiomeProfile.NameOf(session.Spec.World.Weather)}, its sky laid with {(laid == null ? "nothing" : BiomeProfile.NameOf(laid.Kind))}{(laid?.RainLaid == true ? " and rain falling" : ", no rain")}, the rolled kind {(career.Mission.OverlayFlown ? "flown" : "not flown")} for its share");
        }, Flying(chapterWet), DryWeatherWorld);
    }

    [Suite("career-night-sight",
        "a career night shortens every notice range to SortieTunes.NightSight, and nothing else does: an AI off a career night's roster "
        + "(a strike on generated Appalachia whose contract rolls night and no rain or storm, a patrol on C5) takes 1200 m of its airframe's 2000 m attack "
        + "range, and one off a day career (C3), a campaign launch and an Instant Action flight on C5 the 2000 m. On the night strike "
        + "every enemy and wingman flies 6000 m of Instant Action's 10000 m and every world gun and flak gun 60 % of its decoded "
        + "DETECTION_RANGE; on the C5 patrol every world gun the same, where an Instant Action flight of C5 keeps the decoded range. "
        + "Over the night strike the flak places stand Appalachia's flak pit and its machine-gun nest (Site.FlakModels), each awake on its own round; "
        + "the freed wingmen and the enemies take one another as targets and fire, and a flight past the map's corner builds no "
        + "canopy sheet the load did not. A quit ends it cleanly")]
    internal static void CareerNightSight(TestContext ctx)
    {
        string appalachia = BiomeProfile.Named("appalachia")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(appalachia), $"{appalachia}'s world");
        ctx.RequireData(ctx.ChapterGamez(NightWorld), $"{NightWorld}'s world");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        var cli = SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads" });
        var night = Enumerable.Range(1, 400).Select(s => Job(JobType.Strike, (ulong)s, appalachia) with { Generated = new GeneratedStage("appalachia", 1, false) })
            .First(c => ContractModifiers.SkyOf(c, CareerTunes.Default)?.Time == BiomeProfile.SkyTime.Night && CareerDirector.WeatherSightOf(Flying(c)(cli).World) == 1f);
        var c5 = Job(JobType.Patrol, WorldSeed, NightWorld);
        foreach (var (label, spec, sight) in new[]
        {
            ("a career night on generated Appalachia", Flying(night)(cli), 0.6f),
            ($"a career on {NightWorld}", Flying(c5)(cli), 0.6f),
            ($"a career day on {Hawaii}", Flying(Job(JobType.Patrol, PatrolSeed, Hawaii))(cli), 1f),
            ($"a campaign launch on {NightWorld}", SessionSpec.Parse(new[] { "--campaign=night-sight:20", $"--chapter={NightWorld}" }), 1f),
            ($"Instant Action on {NightWorld}", SessionSpec.Parse(new[] { $"--chapter={NightWorld}", "--mission=IA1" }), 1f),
        })
        {
            RosterAttack(ctx, label, spec, sight);
        }

        FlySortie(ctx, night.Seed, (c, session, career, captain) =>
        {
            NightRanges(c, session, career, 0.6f);
            FlakMix(c, career, "appalachia");
            FindEachOther(c, session, career);
            // A sheet a crossing has to build itself froze the flight, 25 ms each and a row of them in one frame.
            var edge = session.EdgeExtender!;
            int sheets = edge.ForestSheets;
            edge.Update(edge.BeyondCorner, int.MaxValue);
            c.Check(sheets > 0 && edge.ForestSheets == sheets, $"the load builds every canopy sheet the map edge copies, so a flight past the corner builds none ({sheets} then {edge.ForestSheets})");
        }, Flying(night), appalachia);
        FlySortie(ctx, c5.Seed, (c, session, career, captain) => NightRanges(c, session, career, 0.6f), Flying(c5), NightWorld);
        WithSession(ctx, SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads", $"--chapter={NightWorld}", "--mission=IA1" }),
            session => GunsSee(ctx, session, 1f, $"an Instant Action flight of {NightWorld}"));
    }

    [Suite("career-weather-sight",
        "a career sortie's rain, storm or sandstorm cuts every notice range while the watcher or the target is inside the weather: "
        + "over generated Islands a strike rolling a stormy night flies its storm under the cloud layer's top, and an enemy pilot's "
        + "night attack range (6000 m) ranks a target inside 40 % of the decoded 10000 m in every case but neither ranks one between that "
        + "and 6000 m while either is below the ceiling, where both above rank it; every world gun's live gate takes that same "
        + "share of its range with either below the ceiling and all of it with both above. Over generated Plains a strike rolling a sandstorm cuts the same way, by half, "
        + "under its dust layer's top. Each sortie's end clears the cut")]
    internal static void CareerWeatherSight(TestContext ctx)
    {
        string islands = BiomeProfile.Named("islands")!.Chapter, plains = BiomeProfile.Named("plains")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(islands), $"{islands}'s world");
        ctx.RequireData(ctx.ChapterGamez(plains), $"{plains}'s world");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        Contract Rolling(string biome, string chapter, BiomeProfile.WeatherKind kind, bool night) =>
            Enumerable.Range(1, 4000).Select(s => Job(JobType.Strike, (ulong)s, chapter) with { Generated = new GeneratedStage(biome, 1, false) })
                .First(c => ContractModifiers.OverlayOf(c) == kind && (ContractModifiers.SkyOf(c, CareerTunes.Default)?.Time == BiomeProfile.SkyTime.Night) == night);
        var tunes = CareerTunes.Default;
        foreach (var (contract, chapter, kind, night, share) in new[]
        {
            (Rolling("islands", islands, BiomeProfile.WeatherKind.Storm, true), islands, BiomeProfile.WeatherKind.Storm, tunes.Sortie.NightSight, tunes.Sortie.MinSight / tunes.Sortie.NightSight),
            (Rolling("plains", plains, BiomeProfile.WeatherKind.Sandstorm, false), plains, BiomeProfile.WeatherKind.Sandstorm, 1f, tunes.Sortie.SandstormSight),
        })
        {
            FlySortie(ctx, contract.Seed, (c, session, career, captain) => SeesInsideTheWeather(c, session, career, kind, night, share), Flying(contract), chapter);
            ctx.Check(WeatherSight.Share == 1f && WeatherSight.Ceiling == null, $"the {BiomeProfile.NameOf(kind)} sortie's end clears the cut (share {WeatherSight.Share:0.##}, ceiling {WeatherSight.Ceiling})");
        }
    }

    [Suite("career-zeppelin-assault",
        "a --career-seed= zeppelin assault on C3 (B12, seed 32, near the mooring): Kyritz, the class the seed picks (HullChoice) on "
        + "IA1's multiplayer1zep record, is shown and flies its IAZep route on the enemy team, every damage pool live and every gun woken on that team, beside the gang's Pandora on the player's "
        + "team; the captain's rounds pass on the target and stay refused on the Pandora; its broadside, re-aimed at player, engages "
        + "once a gang plane is within its cannon_fire_range, and runs its guns out without firing at a plane. The hull is marked for the captain by its class's title. Every cannon "
        + "down meets the secondary and the sortie flies on; its whole escort down holds its colours while its engines run (#433); every "
        + "engine dead then strikes its colours (B13): the hull slows to its drift along its route, its broadside disengaged and its guns off, every "
        + "round of the captain's refused on its pools, and its gas bags killed past the gate do not burst it. A second flight on seed 32 "
        + "finds no generator at the hull, so its hangar bay launches nothing, strikes it with its escort down and half its engines dead, "
        + "and boards it from astern on its trapeze, which swings out once the hull strikes, taking it as the prize. A third flight, on seed "
        + "196, whose target is IA1's own multiplayer1zep, strikes it as a player does, its escort down and half its engines dead (#433), and the struck hull stays alive with every gas bag "
        + "healthy and none drawing its destroyed part. Having no crane, it docks at its cargo bay, marked in the hull's place (#433); "
        + "a head-on pass under the bay boards nothing, and the captain caught up from astern on C4's crane approach (#431) boards the "
        + "still whole hull, which meets the primary and wins the assault with the zeppelin, its crates and its prisoners on the result, "
        + "and the career's debrief pays the fee and holds the prize, the crates and the captain in the brig. The target, and the "
        + "boarding at the bay of the whole hull, are photographed for the user")]
    internal static void CareerZeppelinAssault(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, AssaultSeed, AssaultTheZeppelin);
        FlySortie(ctx, AssaultSeed, BoardTheClass);
        FlySortie(ctx, BayAssaultSeed, BoardAtTheBay);
    }

    [Suite("career-cargo-raid",
        "a --career-seed= cargo raid on C3 (B11, seed 47): M01's cargozep1, deactivated in its record, is woken, shown and flies its "
        + "M1CargoAlt route on the enemy team, every damage pool live on that team, its escort in a ring about it on the enemy team, "
        + "the transport marked for the captain as 'Cargo Zeppelin' (#433); its engines dead strike its colours (B13) and its side "
        + "crane's hook, marked for the captain, is the boarding point. The approach is C4's own cg_initiate_hookup row on "
        + "cg_manual_hook (#431), read from C4's landings.zrd and gamez: under the hull's centre and head-on under the hook board "
        + "nothing, caught up from astern under the hook hooks the captain on for C4/M03's docking film, and the crane letting it go "
        + "meets the one primary with a transport prize, the raid's crates and its crew on the result, and the career's debrief stows the "
        + "crates and jails the crew and keeps no zeppelin. A second flight brings the transport down on its gas bags, which ends "
        + "the raid with the primary unmet and nothing taken. A third flies C2's raid: M05's cargozep2 stands posed by M05's resets "
        + "with no burnt or broken part shown and M05's hanging pods hidden, its escort down strikes it (none of its engines carries a "
        + "pool, so it has no engine share, and it is marked 'Cargo Zeppelin' with no action and briefed on its escort "
        + "alone while C3's still names its engines) and the captain boards on its crane through the same film. "
        + "C2's raid flies the career's own cargo_hull on seeds 23, 42 and 49, one per crane (stern, side, trapeze), and Hercules on "
        + "seed 47, each the class the seed picks (HullChoice): each crane "
        + "stands stowed, swings out once the hull strikes with the captain far off its approach, carrying its hook point to where the hook-on "
        + "volume hangs, takes the captain only once out, and stows again after it lets the captain go; a hull's other cranes stow as the captain boards. "
        + "On seed 57 the cargo_hull shows its landing deck as decoration and is boarded on its stern crane as any other; on each crane "
        + "the hanging captain's collision boxes clear the deck's plate and island from hook-on through the release. "
        + "Flown with --career-enemy-zep=cargo_hull,deck, seed 57's deck takes its crane's place: struck, it is marked on its deckpoint, a "
        + "head-on pass over the deck boards nothing, and the captain coming down onto the deck from astern touches down on it under "
        + "an unskippable shot the remake frames, is handed back over the deck flying clear, and wins the raid as at a crane. "
        + "A fourth flies a generated world's raid (seed 3), whose transport is the career's own cargo_hull, built with every engine and gas "
        + "bag its record names and each engine pooled; its four turrets are awake on its team and one shot dead goes quiet, one engine shot dead gives way to its wreck, a gas bag shot dead burns its canvas off the frame, and three bags down kill the hull, which sinks. Each transport is photographed for the user. Every docking (#431) is C4/M03's film, letterboxed with no skip and "
        + "camera1 on its own script under the transport, the captain's hook out on the crane and retracted after, and the marker "
        + "reads the campaign's own 'Cargo Crane' / 'Dock' (#432). C3's raid launches from the gang's zeppelin and C2's flies far from it")]
    internal static void CareerCargoRaid(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        ApproachIsC4s(ctx);
        FlySortie(ctx, RaidSeed, RaidTheTransport);
        FlySortie(ctx, RaidSeed, DestroyTheTransport);
        ctx.RequireData(ctx.ChapterGamez(RaidWorld), $"{RaidWorld}'s world");
        foreach (ulong seed in RaidHookSeeds.Append(ClassRaidSeed).Append(DeckRaidSeed))
            FlySortie(ctx, seed, PhotographTransport, OnWorld(RaidWorld, JobType.CargoRaid, seed), RaidWorld);
        FlySortie(ctx, DeckRaidSeed, BoardTheDeck, Flying(Job(JobType.CargoRaid, DeckRaidSeed, RaidWorld), fitting: Boarding.DeckPart), RaidWorld);
        FlySortie(ctx, OurHullSortie.Seed, (c, s, career, captain) => OurHullFlies(c, s, career, captain, looks: false), Flying(OurHullSortie), OurHullSortie.Chapter);
    }

    [Suite("career-cargo-hull-looks",
        "our cargo hull on a generated world's raid, for the user's eye: the flight career-cargo-raid checks, then the killed hull "
        + "falls until it lies on the ground and stays shown, and one hull per livery layout is built in a "
        + "faction's colours with its logo on four panels, each on a seed that flies another crane or the deck under the H tail, "
        + "its rolled tail and fin logos drawn past the mid and the far switch, photographed from both sides and close on the flank")]
    internal static void CareerCargoHullLooks(TestContext ctx)
    {
        FlySortie(ctx, OurHullSortie.Seed, (c, s, career, captain) => OurHullFlies(c, s, career, captain, looks: true), Flying(OurHullSortie), OurHullSortie.Chapter);
    }

    [Suite("career-raid-engines",
        "every world's cargo raid transport, flown at --career-seed=1: the built hull pools every engine its record names "
        + "(ZeppelinRuntime.PooledEngines), C3's cargozep1 its own and every other world's the class the seed picks (HullChoice) its class's, so each "
        + "briefing's engine goal holds. On C3 and C5 the escort down alone holds the transport's colours, and half its pooled "
        + "engines dead with it strikes them")]
    internal static void CareerRaidEngines(TestContext ctx)
    {
        foreach (string chapter in Worlds)
        {
            ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter}'s world");
            bool strike = chapter is "C3" or "C5";
            FlySortie(ctx, WorldSeed, (c, s, career, captain) => RaidEngines(c, s, career, captain, strike), OnWorld(chapter, JobType.CargoRaid, WorldSeed), chapter);
        }

        // A generated plains stage borrows C2 and its cargozep2.
        var plains = LowHullSorties[^1];
        FlySortie(ctx, plains.Seed, (c, s, career, captain) => RaidEngines(c, s, career, captain, strike: false), Flying(plains), plains.Chapter);
    }

    [Suite("career-zeppelin-heights",
        "the career's one height rule: every hull a sortie flies along a route keeps its keel above whatever stands under the route, "
        + "ground, water or building, by at least the sortie's HullClearance tune, along every leg and past its ends by half the hull, "
        + "and every held hull holds its seat on a one-node net, each slot flying the hull its contract picks (HullChoice) on its "
        + "record: C5's cargo raid (M03's cargozep3 on M3Cargo3), C5's escort (M02's "
        + "workersvoyagezep from the terminal tower), the zeppelin assault (IA1's multiplayer1zep on IAZep) on C4, over pod4_hi, on "
        + "C3 and on C1, C3's cargo raid (M01's cargozep1), two raids over a generated plains world and a raid over the ridge-and-valley")]
    internal static void CareerZeppelinHeights(TestContext ctx)
    {
        foreach (var contract in LowHullSorties)
        {
            ctx.RequireData(ctx.ChapterGamez(contract.Chapter), $"{contract.Chapter}'s world");
            FlySortie(ctx, contract.Seed, HullsClear, Flying(contract), contract.Chapter);
        }
    }

    [Suite("career-borrowed-hulls",
        "G63: every job that switches on a hull from a mission other than IA1, on every world whose catalogue borrows one (a client "
        + "defence's and an escort's client, a cargo raid's transport), flown on contract seed 11, whose clients keep the world's own "
        + "hull (HullChoice), builds it posed by its own mission's resets where no class flies in its place: at spawn no "
        + "destroyed-state part, read off that mission's definitions, draws beside its healthy twin. Each hull is photographed for the user")]
    internal static void CareerBorrowedHulls(TestContext ctx)
    {
        foreach (string chapter in Worlds)
        {
            var catalogue = CareerSorties.HarvestSites(chapter, ctx.Zrdr, ctx.ChapterZrdr(chapter), ctx.Data.LoadMissionZrdr);
            foreach (var (job, site) in new[] { (JobType.ClientDefence, catalogue.Client), (JobType.Escort, catalogue.Client), (JobType.CargoRaid, catalogue.Cargo) })
            {
                if (site is { } hull && hull.Mission != CareerDirector.HostMission)
                {
                    ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter}'s world");
                    FlySortie(ctx, BorrowedSeed, (c, s, career, _) =>
                    {
                        BorrowedHullsWhole(c, s, career, "the host");
                        if (s.WorldRuntime?.FindNodes(hull.Node).FirstOrDefault() is { } node)
                        {
                            PhotographClient(c, s, career, node.GlobalPosition, $"career-borrowed-hulls/{chapter}-{job}");
                        }
                    }, OnWorld(chapter, job, BorrowedSeed), chapter);
                }
            }
        }
    }

    [Suite("career-traffic",
        "a C3 client defence flown with --traffic under --det builds two neutral class hulls after the job's hulls, each named "
        + "traffic<index>_<class>, on chapter routes no slot or mooring flies, each a different route; their gas bags, engines and turrets stand "
        + "on the neutral team; an enemy round on the first turns nothing; a player's gun round on it moves that hull's pools and turrets to the "
        + "enemy team, wakes its guns and engages its broadside, while the second stays neutral; C3/M01 flown as a campaign mission with --traffic builds no "
        + "traffic hull. Each traffic hull is photographed")]
    internal static void CareerTraffic(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, TrafficSeed, TrafficTurns, _ => SessionSpec.Parse(new[] { $"--career-seed={TrafficSeed}", "--det", "--mute", "--no-pads", "--traffic" }));

        var mission = CampaignSequence.Load(ctx.Zrdr).Where(m => m.ChapterFolder.Equals(Hawaii, StringComparison.OrdinalIgnoreCase) && m.MissionFolder.Equals("M01", StringComparison.OrdinalIgnoreCase)).Cast<CampaignMission?>().FirstOrDefault();
        ctx.RequireData(ctx.MissionZrdr(Hawaii, "M01"), $"{Hawaii}/M01 zrdr");
        var spec = SessionSpec.FromCampaign(SessionSpec.Parse(new[] { "--mute", "--no-pads", "--traffic" }), "", mission?.Seq ?? -1, new[] { "player_bhawk" }, players: 1);
        var ambient = NetCombatSuites.Ambient.Save();
        var end = NetCombatSuites.Ends.Open(ctx, spec, transport: null, isHost: true, seed: 1, roster: null);
        try
        {
            var hulls = end.Session.ZeppelinHulls;
            var nodes = Enumerable.Range(0, hulls?.LiveCount ?? 0).Select(i => hulls!.NodeAt(i)).ToList();
            ctx.Check(mission != null && end.Built && nodes.Count > 0 && !nodes.Any(n => n!.StartsWith(Traffic.NodePrefix, StringComparison.Ordinal)),
                $"{Hawaii}/M01 as a campaign mission builds its own zeppelins and no traffic ({string.Join(", ", nodes)})");
        }
        finally
        {
            end.Close();
            ambient.Restore();
        }
    }

    // Each broadside cannon of the gang's hull. Stowed is the deploy's RESET_STATE (gunback off, the hatch at
    // zero). Out is the deploy played (gunback on, the hatch swung).
    internal static List<(string Node, bool Stowed, bool Out, float HatchDeg)> Broadside(AnimRuntime world, Node3D hull, ZeppelinDef def) =>
        def.LeftCannons.Concat(def.RightCannons).Select(c => world.FindNodes(c.Node, hull).FirstOrDefault()).OfType<Node3D>().Select(cannon =>
        {
            bool gun = world.FindNodes("gunback", cannon).FirstOrDefault()?.Visible == true;
            var swing = world.FindNodes("upper_br_door", cannon).FirstOrDefault()?.Rotation.Abs() ?? Vector3.Zero;
            float hatch = Mathf.RadToDeg(Mathf.Max(swing.X, Mathf.Max(swing.Y, swing.Z)));
            return (cannon.Name.ToString(), !gun && hatch < 3f, gun && hatch > 30f, hatch);
        }).ToList();

    /// <summary>G63: each hull <paramref name="career"/> borrows from a mission other than IA1 stands whole on
    /// <paramref name="machine"/>'s world: no part of <see cref="MixedParts"/> draws.</summary>
    internal static void BorrowedHullsWhole(TestContext ctx, GameSession session, CareerDirector career, string machine)
    {
        string chapter = session.Spec.World.Chapter;
        var borrowed = new[] { career.Mission.Client, career.Mission.EnemyZeppelin }.OfType<ZeppelinSite>()
            .Where(s => s.Mission != CareerDirector.HostMission).ToList();
        ctx.Check(borrowed.Count > 0, $"{machine}: {chapter}'s {career.Contract.Job} borrows a hull from another mission ({career.Mission.Client?.Node}, {career.Mission.EnemyZeppelin?.Node})");
        foreach (var site in borrowed)
        {
            // A class flies on the borrowed record's route, and the borrowed hull stays switched off.
            if (new[] { career.EnemyHull, career.ClientHull }.Any(h => h != null && ZeppelinCatalogue.Shipped.Classes.ContainsKey(h.Node)))
                continue;

            if (session.WorldRuntime is not { } world || world.FindNodes(site.Node).FirstOrDefault() is not { } hull || ctx.Data.LoadMissionAnim(chapter, site.Mission) is not { } own)
            {
                ctx.Check(false, $"{machine}: {chapter}'s {site.Node} and {site.Mission}'s animation archive are built");
                continue;
            }

            var mixed = MixedParts(hull, own);
            ctx.Check(hull.IsVisibleInTree() && mixed.Count == 0,
                $"{machine}: {chapter}'s {career.Contract.Job} shows {site.Node} from {site.Mission} whole at spawn, destroyed-state parts drawing beside their twins: {(mixed.Count == 0 ? "none" : string.Join(", ", mixed))}");
        }
    }

    // A suite never reaches the frame's transform flush, so every pose a render reads is pushed first.
    internal static void Settle(Node node)
    {
        (node as Node3D)?.ForceUpdateTransform();
        foreach (var child in node.GetChildren())
        {
            Settle(child);
        }
    }

    [Suite("career-escort",
        "a --career-seed= escort on C3 (B14, seed 9, far from the mooring): Chicago, the class the seed picks (HullChoice) on M01's "
        + "cargozep1 record, deactivated in that record, is woken, shown and flies its M1CargoAlt route on the player's team, every damage pool on that team; the captain's rounds are refused "
        + "on its pools and a raider's torpedo passes; every raider carries a gas bag round and ranks its own targets, the first wave going for a gas bag. A first flight "
        + "downs the first wave, which releases the second and ends nothing, then reaches the escort's time and wins it with raiders "
        + "still up; a second downs every raider and wins it early; a third brings the hull down at half its gas bags, rounded up, "
        + "which loses it unpaid. A fourth puts the captain on a raider's tail, and the raider, its torpedo ready, holds its gas bag. "
        + "The escorted hull is photographed for the user. Over the plains world 1 the client is the class its draw gives, "
        + "every turret on it awake on the player's team, and a raider brought over the top one is taken as a target")]
    internal static void CareerEscort(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, EscortSeed, EscortToTheTime);
        FlySortie(ctx, EscortSeed, EscortPastEveryRaider);
        FlySortie(ctx, EscortSeed, LoseTheClient);
        FlySortie(ctx, EscortSeed, PressPastThePursuer);
        FlyOurClient(ctx, JobType.Escort);
    }

    [Suite("career-train",
        "the train jobs over the Appalachia world 1 (contract seed 1). A defence: the client's train of six cars stands at the start of its run on the "
        + "player's team, every car's pool in the AI's structure list; the captain's rounds are refused on its pools and a raider's pass. Every "
        + "raider flies its stock fit and ranks its own targets with the train's bias, and one held near the train goes for a car. The train "
        + "runs at its speed; the first wave down releases the second, every raider down wins it with the train under way, and the train runs on "
        + "to arrive at the end of its run. An attack: the armed train stands at the start of its run on the "
        + "enemy team, every car's pool in the AI's structure list and the captain's rounds passing on it, an assault's escort floor in the "
        + "air and each gun car's gun awake. The train runs at its speed with the guns riding it, a minute on its "
        + "escort still circles the locomotive, and both "
        + "guns fire at the captain flown past. The locomotive destroyed stops every car and wins it")]
    internal static void CareerTrain(TestContext ctx)
    {
        string chapter = BiomeProfile.Named(TrainBiome)!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter}'s world");
        // Each job's loss is the director's rule on the train's state, which CareerTrainDefenceTests and CareerTrainAttackTests step.
        // A flown loss would cost a world build of its own, as a sortie ends once.
        Contract Sortie(JobType job) => Job(job, TrainSeed, chapter) with { Generated = new GeneratedStage(TrainBiome, TrainWorld, false) };
        FlySortie(ctx, WorldSeed, DefendTheTrain, Flying(Sortie(JobType.TrainDefence)), chapter);
        FlySortie(ctx, WorldSeed, StopTheTrain, Flying(Sortie(JobType.TrainAttack)), chapter);
    }

    [Suite("career-piece-dam",
        "jobs about the dam of the Appalachia world 9: a strike takes the powerhouse, the transformer yard and the pylons as its targets, "
        + "with flak placed round them, and all of them down wins it; a ground defence has them on the player's team, is won with every "
        + "raider down and lost with the works. The dam's wall is never a target")]
    internal static void CareerPieceDam(TestContext ctx) => FlyPiece(ctx, SetPieceKind.Dam, "appalachia", 9);

    [Suite("career-piece-harbour",
        "jobs about the harbour of the islands world 1, as career-piece-dam flies them: the steamers and the oil tanks are the targets")]
    internal static void CareerPieceHarbour(TestContext ctx) => FlyPiece(ctx, SetPieceKind.Harbour, "islands", 1);

    [Suite("career-piece-fort",
        "jobs about the fort of the plains world 11, as career-piece-dam flies them: the magazine and the barracks are the targets, and "
        + "the fort's own eight guns fight on the site's team with no flak placed. A patrol that is about no piece leaves the same "
        + "guns asleep on no team and none of the fort a target")]
    internal static void CareerPieceFort(TestContext ctx)
    {
        FlyPiece(ctx, SetPieceKind.Fort, "plains", 11);
        string plains = BiomeProfile.Named("plains")!.Chapter;
        FlySortie(ctx, PieceSeed, (c, session, career, _) =>
        {
            var guns = FortGuns(session);
            c.Check(guns.Count == FortGunCount && guns.All(g => !g.Activated && g.Team == AimAssist.NeutralTeam) && career.Site.Targets.Count == 0,
                $"a {career.Mission.Job} about no piece leaves the fort's {guns.Count} guns asleep on no team ({guns.Count(g => g.Activated)} awake, teams {string.Join("/", guns.Select(g => g.Team).Distinct())}) with {career.Site.Targets.Count} targets");
        }, Flying(Job(JobType.Patrol, PieceSeed, plains) with { Generated = new GeneratedStage("plains", 11, false) }), plains);
    }

    [Suite("career-ground-defence",
        "a --career-seed= ground defence on C3 (B19, seed 623, far from the mooring): the client's site, three supply dumps and four flak "
        + "batteries, stands on the player's team, every dump in the AI's structure list and every flak gun awake on that team; the "
        + "captain's rounds are refused on every pool of the site and a raider's pass. Every raider flies its stock fit with no gas bag "
        + "round, ranks its own targets and opts out of the aircraft-first preference, which no wingman does; the captain's Attack my target "
        + "on a defended dump, then Engage at will, sets no wingman on a dump (F52); a raider within reach of "
        + "the site holds one of its dumps within 5 live seconds while the captain is held 400 m beyond it. The second wave holds until "
        + "half the first is down and every raider down wins it; a second flight loses one dump with the sortie flying on and the reserve "
        + "held, and the second lost loses it unpaid. The site is photographed for the user")]
    internal static void CareerGroundDefence(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, GroundSeed, DefendTheSite);
        FlySortie(ctx, GroundSeed, LoseTheSite);
    }

    [Suite("career-third-party",
        "a --career-seed= patrol on C3 far from the mooring (seed 656, whose bounty hunters come) flown at heat 100 with support from its employer and a rival "
        + "gang of grudge 100 (B11): the support flight flies from the start on the player's team in its employer's planes, escorting the "
        + "captain free to engage and taking no orders, and fights an enemy brought before it; the bounty hunters, on the enemy team "
        + "after the captain, and the rival, on team 3 ranking its own targets, stand inert until their time and fly in announced on "
        + "the HUD. The rival engages the gang with only the captain near and the enemy with only an enemy near. Every hunter down "
        + "meets no objective and ends nothing, each marked a bounty hunter's down for the heat it cools, a rival plane the captain downs is counted on team 3 and marked for its fame, and "
        + "the contract's enemies down win the patrol with the rest of the rival still flying")]
    internal static void CareerThirdParty(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, ThirdPartySeed, FlyAmongThirdParties, spec =>
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            string? target = ContractBoard.FirstOffer(ThirdPartySeed).TargetFaction;
            string rival = Factions.Shipped.All.First(f => f.Kind == FactionKind.PirateGang && f.Id != target).Id;
            return seated.WithCareerSortie(seated.World.CareerSortie!.Value with { Heat = Heat.Max, Support = true, Rival = rival, Grudge = Rival.MaxGrudge });
        });
    }

    [Suite("career-double-cross",
        "a --career-seed= patrol on C3 far from the mooring (seed 10) flown with a double-cross forced and revealed (B13): the radio calls "
        + "it at the start, and the employer's flight, in its planes on the enemy team after the captain, stands inert while the first "
        + "wave flies. The first wave down meets the primary and turns it with DOUBLE-CROSS! on the HUD; the reserve down ends nothing "
        + "while it flies, and its planes downed by the captain win the patrol with their wrecks on the result. The career's debrief of a "
        + "crossed contract pays the fee and drops the employer's standing by the tune. A second flight leaves the flight up past its "
        + "escape window, which wins the patrol with the employer's planes still flying")]
    internal static void CareerDoubleCross(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        static SessionSpec Crossed(SessionSpec spec)
        {
            var seated = RevealAll(CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load()));
            return seated.WithCareerSortie(seated.World.CareerSortie!.Value with { DoubleCross = true });
        }

        FlySortie(ctx, FarSeed, BeatTheDoubleCross, Crossed);
        FlySortie(ctx, FarSeed, EscapeTheDoubleCross, Crossed);
    }

    [Suite("career-traitor",
        "a --career-seed= patrol on C3 far from the mooring (seed 10) whose wingman is forced to turn traitor: the radio warning is posted "
        + "on the HUD with the wingman still on the player's team and in the orders; after the gap it is on the enemy team, out of the escort "
        + "and the orders and after the captain, and flown live it holds the captain. Downed by the captain it meets no objective and is no "
        + "enemy down; the contract's enemies down win the patrol, and the debrief of that seed's career keeps the plane in the hangar "
        + "wrecked, out of the salvage pool, the traitor killed or, bailed out, in the brig")]
    internal static void CareerTraitor(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, FarSeed, FlyWithATraitor, spec =>
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            var sortie = seated.World.CareerSortie!.Value;
            return seated.WithCareerSortie(sortie with { Traitor = sortie.Seats?.ElementAtOrDefault(1)?.Pilot?.Id });
        });
    }

    [Suite("career-event-sorties",
        "two --career-seed= sorties on C3 from seed 10 with an event sortie forced (B16). The mutiny: the deserters fly the gang's own "
        + "builds on the enemy team after the captain, guns only; one downed ends nothing, and at the escape time the other gets away, "
        + "which loses the fight with the downed one and the escaped one on the result and no enemy down for the salvage. The camera "
        + "plane: the patrol flies the studio's plane on the player's team from the start, keeping formation on the captain and never "
        + "free to engage, the HUD names the bonus, and the contract's enemies down win the patrol with the camera plane filmed")]
    internal static void CareerEventSorties(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Hawaii), $"{Hawaii}'s world");
        FlySortie(ctx, FarSeed, DesertersGetAway, spec =>
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            var sortie = seated.World.CareerSortie!.Value;
            var seats = sortie.Seats!;
            // The deserters fly the fresh gang's builds under crew ids no seat names, past its planes.
            var rebels = Enumerable.Range(0, CareerTunes.Default.Contracts.MutinyDeserters).Select(i => seats[i % seats.Count] with
            {
                Plane = seats.Count + i,
                Pilot = new CareerPilotSpec(DeserterCrew + i, new[] { 4, 4, 4, 4, 4, 4 }, 0),
            }).ToList();
            return seated.WithCareerSortie(sortie with { Job = (int)JobType.Patrol, Event = (int)EventSortieKind.Mutiny, Rebels = rebels });
        });
        FlySortie(ctx, FarSeed, FilmTheWin, spec =>
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            return seated.WithCareerSortie(seated.World.CareerSortie!.Value with { Event = (int)EventSortieKind.CameraPlane });
        });
    }

    [Suite("career-unique-contracts",
        "two --career-seed= sorties on C1 from seed 10, each forced to a unique contract's Instant Action preset. Hat Trick: a patrol "
        + "against the preset's three Black Hat Warhawks at veteran, all in the first wave, with no patrol until one with no target flies off "
        + "past its ring; downed, they win the sortie and the settlement pays the fee. Swan's Gauntlet: an exhibition over IA1's danger zones, flown in any order through both gates by one person, with the preset's four Black Swan "
        + "Furies at ace and the studio's two camera autogyros on the gang's team; every zone flown wins it and the settlement pays the "
        + "whole fee and the exhibition's fame")]
    internal static void CareerUniqueContracts(TestContext ctx)
    {
        const string world = "C1";
        ctx.RequireData(ctx.ChapterGamez(world), $"{world}'s world");
        FlySortie(ctx, FarSeed, DownTheSquadron, spec => Unique(spec, 4), world);
        FlySortie(ctx, FarSeed, FlyTheShow, spec => Unique(spec, 9), world);

        static SessionSpec Unique(SessionSpec spec, int preset)
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            var row = UniqueContracts.PresetOf(preset)!;
            var job = UniqueContracts.JobOf(row);
            var target = UniqueContracts.FactionOf(row.Waves[0].Militia);
            return seated.WithCareerSortie(seated.World.CareerSortie!.Value with
            {
                Job = (int)job,
                Preset = preset,
                Target = target,
                Livery = Factions.Shipped.Of(target)?.Livery,
            });
        }
    }

    [Suite("career-worlds-c1-c1b", "the career on C1 and C1B, " + OriginalWorldWhat)]
    internal static void CareerWorldsC1(TestContext ctx) => OriginalWorlds(ctx, "C1", "C1B");

    [Suite("career-worlds-c1c-c2", "the career on C1C and C2, " + OriginalWorldWhat)]
    internal static void CareerWorldsC1C(TestContext ctx) => OriginalWorlds(ctx, "C1C", "C2");

    [Suite("career-worlds-c2b-c3", "the career on C2B and C3, " + OriginalWorldWhat)]
    internal static void CareerWorldsC2B(TestContext ctx) => OriginalWorlds(ctx, "C2B", "C3");

    [Suite("career-worlds-c4-c5", "the career on C4 and C5, " + OriginalWorldWhat)]
    internal static void CareerWorldsC4(TestContext ctx) => OriginalWorlds(ctx, "C4", "C5");

    [Suite("career-worlds-desert", "the career on a generated desert world (stage 1): " + GeneratedWorldWhat)]
    internal static void CareerWorldsDesert(TestContext ctx) => GeneratedWorldSorties(ctx, "desert", 1);

    [Suite("career-worlds-islands", "the career on a generated islands world (stage 1591015971): " + GeneratedWorldWhat)]
    internal static void CareerWorldsIslands(TestContext ctx) => GeneratedWorldSorties(ctx, "islands", 1591015971);

    // Each world's land lists, its target models' copies and one threat 3 sortie near its mooring. One built world serves the lists
    // and the copies. The suites take two worlds each, so the shard balancer can spread them.
    private static void OriginalWorlds(TestContext ctx, params string[] chapters)
    {
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        var measured = new Dictionary<string, IEnumerable<GroundCandidate>>();
        var pickups = new Dictionary<string, IEnumerable<(GroundCandidate, float)>>();
        foreach (string chapter in chapters)
        {
            ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter}'s world");
            var catalogue = CareerSorties.HarvestSites(chapter, ctx.Zrdr, ctx.ChapterZrdr(chapter), ctx.Data.LoadMissionZrdr);
            ctx.WithPrivateWorld(chapter, collision: true, world =>
            {
                (var land, var runs) = MeasureLand(ctx, world, catalogue);
                (measured[chapter], pickups[chapter]) = (land, runs.Select(r => (r.Site, r.HeadingDeg)));
                CopyAndKillModels(ctx, world);
            });
            bool strikes = MissionGenerator.TargetPrefabs.All(p => CareerSorties.ModelFor(chapter, p) != null);
            var job = strikes ? JobType.Strike : JobType.Patrol;
            var sites = CareerLandSites.Load().OnLand(chapter, catalogue);
            ulong seed = WorldSeed;
            while (seed < WorldSeed + StrikeSurvey && CareerSorties.Generate(chapter, Job(job, seed, chapter), sites, 1)?.Zeppelin == null)
            {
                seed++;
            }

            FlySortie(ctx, seed, (c, s, career, captain) =>
            {
                PlacesEveryTarget(c, s, career);
                c.Check(career.Mission.Zeppelin != null, $"{chapter} flies a sortie near its mooring (seed {seed}), so its zeppelin was checked");
                GuestSlotsClear(c, s, career);
            }, OnWorld(chapter, job, seed), chapter);
        }

        // A shard's suites share one scratch folder, so the file is named by its worlds. It is the committed file with these
        // worlds' measured lists in place, ready to copy over it.
        foreach (var (path, fresh) in new[] { (CareerLandSites.DefaultPath, CareerLandSites.Write(measured)), (CareerLandSites.PickupPath, CareerLandSites.WritePickups(pickups)) })
        {
            // Through res://, since an exported build has no checkout to read.
            string file = System.IO.Path.GetFileName(path);
            var committed = Godot.FileAccess.FileExists(path) ? Lists(Godot.FileAccess.GetFileAsString(path)) : new();
            var lists = Lists(fresh);
            var drifted = chapters.Where(c => !committed.TryGetValue(c, out var listed) || JsonSerializer.Serialize(listed) != JsonSerializer.Serialize(lists[c])).ToList();
            if (drifted.Count > 0)
            {
                foreach (string c in chapters)
                {
                    committed[c] = lists[c];
                }

                string name = $"{string.Join("-", chapters)}.{file}";
                ctx.WriteArtifact(name, JsonSerializer.Serialize(new SortedDictionary<string, int[][]>(committed, StringComparer.Ordinal)) + "\n");
                ctx.Check(false, $"the committed {file} differs from {string.Join(", ", drifted)}; the file with their measured lists is {name} in {ctx.ScratchDir}");
            }
        }

        static Dictionary<string, int[][]> Lists(string json) => JsonSerializer.Deserialize<Dictionary<string, int[][]>>(json) ?? new();
    }

    // Every sortie kind on a generated world. Of the borrowed chapter's own objects only the hulls it flies are built, and what
    // it places stands on or above the ground. The world gives no train a route; career-train flies one.
    private static void GeneratedWorldSorties(TestContext ctx, string biome, int stage)
    {
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        string borrowed = BiomeProfile.Named(biome)!.Chapter;
        var gamez = ctx.ChapterGamez(borrowed);
        ctx.RequireData(gamez, $"{borrowed}'s world");
        var objects = GeneratedWorld.ChapterObjects(gamez!, gamez!.FindByName("world1")!).Select(i => (i, gamez.Nodes[i].Name)).ToList();
        int moorings = 0;
        foreach (var job in Enum.GetValues<JobType>().Where(j => j is not (JobType.Defence or JobType.AirRace or JobType.TrainDefence or JobType.TrainAttack)))
        {
            var sortie = Job(job, WorldSeed, borrowed) with { Generated = new GeneratedStage(biome, stage, false) };
            FlySortie(ctx, WorldSeed, (c, s, career, captain) =>
            {
                NothingBuried(c, s, career, captain, objects);
                if (career.Mooring.Trapeze != null)
                {
                    moorings++;
                    GuestSlotsClear(c, s, career);
                }
            }, Flying(sortie), borrowed);
        }

        // A base defence flies a generated world at its port (a hunt, the gang's hull under way beside the navy's) and on an overland trip.
        foreach (var kind in new[] { DefenceKind.Hunt, DefenceKind.Overland })
        {
            var defence = Job(JobType.Defence, WorldSeed, borrowed) with { Generated = new GeneratedStage(biome, stage, false) };
            FlySortie(ctx, WorldSeed, (c, s, career, captain) =>
            {
                NothingBuried(c, s, career, captain, objects);
                if (kind == DefenceKind.Hunt)
                {
                    FightsUnderWay(c, s, career);
                }
            }, Flying(defence, kind), borrowed);
        }

        ctx.Note($"{biome}: {moorings} sortie(s) launch from a moored hull, their guest slots checked");
    }

    // A generated world's base defence: the gang's hull crawls for the launch, then flies its racetrack under full power.
    // Every point of it is clear of the navy's hull and inside the reach of that hull's broadside.
    private static void FightsUnderWay(TestContext ctx, GameSession session, CareerDirector career)
    {
        var motion = session.ZeppelinHulls!.MotionFor(SiteCatalogue.PandoraNode)!;
        var navy = career.Mission.EnemyZeppelin!.Value.Position;
        var off = motion.Follower.Net.Nodes.Select(n => new Vector2(n.Position.X - navy.X, n.Position.Z - navy.Z).Length()).ToList();
        ctx.Check(off.Min() > career.Tunes.Contracts.HuntStandoff - 1f && off.Max() < career.EnemyHull!.CannonFireRange,
            $"the gang's racetrack lies {off.Min():0} to {off.Max():0} m off the navy's hull, whose broadside reaches {career.EnemyHull!.CannonFireRange:0} m");
        FlyLive(session, career.Mooring.TrapezeHang - 1f);
        float launching = motion.Speed;
        FlyLive(session, 12f);
        ctx.Check(Mathf.Abs(launching - career.Tunes.Sortie.HullDriftSpeed) < 0.1f && motion.Speed > motion.EffectiveMaxSpeed - 0.1f && motion.Speed > launching,
            $"the gang's hull launches the captain at {launching:0.0} m/s and fights at {motion.Speed:0.0} of its {motion.Def.MaxSpeed:0.0} m/s");
    }

    // The catalogue's ground candidates world's ground probe finds on land. A strike drawn over them,
    // where the world can place one, must keep its every target through the placer's rules.
    private static (List<GroundCandidate> Land, List<(GroundCandidate Site, float HeadingDeg)> Pickups) MeasureLand(TestContext ctx, TestWorld world, SiteCatalogue catalogue)
    {
        var probe = WorldGroundProbe.ForScene(new GodotWorldQuery(world.Session.Root), world.Session.Builder.Scene);
        var land = catalogue.GroundCandidates.Where(c => probe.Sample(c.X, c.Z) is { Water: false } && Stands(c, probe)).ToList();
        ctx.Note($"{world.Chapter}: {land.Count} of {catalogue.GroundCandidates.Count} ground candidates on land, {catalogue.Routes.Count} routes, {catalogue.Spawns.Count} mission starts, {catalogue.Zeppelins.Count} zeppelin starts");
        var pickups = land.Select(c => (Site: c, Heading: Pickup.HeadingFor(new Vector3(c.X, c.Altitude, c.Z), probe, CareerTunes.Default)))
            .Where(p => p.Heading != null).Select(p => (p.Site, p.Heading!.Value)).ToList();
        ctx.Note($"{world.Chapter}: {pickups.Count} of {land.Count} land candidates hold a pickup's run");
        ctx.Check(pickups.Count > 0 || !CareerSorties.CanFly(world.Chapter, JobType.Rescue),
            $"{world.Chapter} offers rescues and holds a pickup's run on {pickups.Count} land candidates");

        // What the list buys: strikes drawn over land only keep their targets in the built world.
        var onLand = catalogue.WithGround(c => land.Contains(c));
        int short_ = 0, empty = 0;
        ulong refused = 0;
        for (ulong seed = 1; seed <= StrikeSurvey; seed++)
        {
            var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, seed, world.Chapter);
            if (CareerSorties.Generate(world.Chapter, contract, onLand, 1) is not { } spec)
            {
                refused++;
                continue;
            }

            var placed = GroundPlacer.Place(spec, probe);
            int wanted = spec.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab);
            int stood = placed.Placed.Count(t => t.Prefab != MissionGenerator.FlakPrefab);
            short_ += stood < wanted ? 1 : 0;
            empty += stood == 0 ? 1 : 0;
            if (stood < wanted)
            {
                ctx.Note($"{world.Chapter} strike seed {seed} drops {string.Join(", ", placed.Dropped.Select(d => $"{d.Prefab} at ({d.X:0},{d.Z:0})"))}");
            }
        }

        ctx.Note($"{world.Chapter}: {StrikeSurvey} threat 3 strikes over land: {refused} refused, {short_} lose a target to placement, {empty} lose every one");
        ctx.Check(short_ == 0, $"no {world.Chapter} strike drawn over land loses a target to placement ({short_} of {StrikeSurvey - refused} did, {empty} lost all)");
        return (land, pickups);
    }

    // Whether a lone supply dump finds a spot near c by the placer's own ring search. A candidate on
    // land where nothing can stand is no strike site either.
    private static bool Stands(GroundCandidate c, IGroundProbe probe)
    {
        var tunes = CareerTunes.Default;
        float radius = GroundPlacer.Footprint(MissionGenerator.TargetPrefabs[0], tunes);
        for (float shift = 0f; shift <= tunes.Sortie.MaxPlacementShift; shift += tunes.Sortie.PlacementSearchStep)
        {
            for (int i = 0; i < (shift == 0f ? 1 : GroundPlacer.RingPoints); i++)
            {
                double a = Math.Tau * i / GroundPlacer.RingPoints;
                if (GroundPlacer.Fits(c.X + (shift * (float)Math.Sin(a)), c.Z + (shift * (float)Math.Cos(a)), radius, probe, tunes) != null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Each of the world's target models through CopyAndKill, with the world's emplacements to adopt its gun.
    private static void CopyAndKillModels(TestContext ctx, TestWorld world)
    {
        ProjectilePool? live = null;
        TurretEmplacementRuntime? emplacements = null;
        try
        {
            live = new ProjectilePool(world.Textures, null, null);
            ctx.Host.AddChild(live);
            emplacements = new TurretEmplacementRuntime(TurretDefs.Load(ctx.Zrdr), WeaponDefs.Load(ctx.Zrdr, null),
                (pattern, scope) => world.Runtime.FindNodes(pattern, scope), live);
            foreach (string prefab in MissionGenerator.TargetPrefabs.Append(MissionGenerator.FlakPrefab))
            {
                if (CareerSorties.ModelFor(world.Chapter, prefab) is { } name)
                {
                    CopyAndKill(ctx, world, name, emplacements, gun: prefab == MissionGenerator.FlakPrefab);
                }
            }
        }
        finally
        {
            emplacements?.Free();
            live?.Free();
        }
    }

    // A threat 3 job of seed on chapter, the contract the career-worlds suites fly.
    // The job over the plains world 1 on the first contract seed whose client class (or the world's own hull) carries turrets.
    private static void FlyOurClient(TestContext ctx, JobType job)
    {
        string plains = BiomeProfile.Named("plains")!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(plains), $"{plains}'s world");
        var classes = ZeppelinCatalogue.Shipped.Classes;
        bool Armed(Contract c) => new[] { false, true }.All(o => HullChoice.Choose(c, o, classes.Values) is not { } name || classes[name].Turrets.Count > 0);
        var contract = Enumerable.Range(0, 200).Select(i => Job(job, WorldSeed + (ulong)i, plains) with { Generated = new GeneratedStage("plains", 1, false) }).First(Armed);
        FlySortie(ctx, contract.Seed, OurClientFights, Flying(contract), plains);
    }

    // A generated world's client is one of our class hulls. Its turrets are awake on the player's team and take a
    // raider brought over the top one.
    private static void OurClientFights(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var hulls = session.ZeppelinHulls;
        string? node = career.ClientHull?.Node;
        int index = hulls == null || node == null ? -1 : Enumerable.Range(0, hulls.LiveCount).FirstOrDefault(i => hulls.NodeAt(i) == node, -1);
        ctx.Check((career.Escort || career.ClientDefence) && index >= 0,
            $"a generated world's {career.Contract.Job} flies a client hull (record {node ?? "none"}, hull {index})");
        if (index < 0)
        {
            return;
        }

        var parts = new List<HullPart>();
        hulls!.CollectHullParts(index, parts);
        var turrets = parts.Where(p => p.Kind == HullPartKind.Turret).Select(p => p.Source).OfType<TurretController>().ToList();
        ctx.Check(turrets.Count > 0 && turrets.All(t => t.Alive && t.Activated && t.Team == AimAssist.PlayerTeam),
            $"the client {node}'s {turrets.Count} turret(s) are awake and alive on the player's team {AimAssist.PlayerTeam}: {string.Join(", ", turrets.Select(t => $"{t.Label} {(t.Activated ? "awake" : "asleep")} team {t.Team}"))}");
        if (turrets.Count == 0)
        {
            return;
        }

        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        var top = turrets.MaxBy(t => t.WorldPosition.Y)!;
        raider.WarpTo(top.WorldPosition + (Vector3.Up * 150f), 0f, 40f);
        FlyLive(session, 2f);
        ctx.Check(turrets.Any(t => t.TargetSource == raider),
            $"a raider 150 m over the client's top turret is taken as a target: {string.Join(", ", turrets.Select(t => $"{t.Label} {t.Gate} on {TargetPool.TargetLabel(t.TargetSource)}"))}");
    }

    // The contract --career-contract-seed= flies for the same job, seed and world.
    private static Contract Job(JobType job, ulong seed, string chapter) => CareerSorties.DirectContract(job, seed, chapter);

    // A career race's draft has a chart whose window holds the course's start. Its orders board rides the launch to the load
    // and pause screens. A lobby race given the same exit takes none.
    private static void CheckRaceChart(TestContext ctx, string cell, CareerSortieDraft draft, SessionSpec race, SessionSpec? lobby)
    {
        var shown = draft.Window(CSVM.UI.Menu.Original.CareerSortiePage.MapWindow.Width / CSVM.UI.Menu.Original.CareerSortiePage.MapWindow.Height);
        var start = draft.Course is { Count: > 1 } course ? course[0] : default((float X, float Z)?);
        bool Holds(EscapeRect w, (float X, float Z) p) =>
            p.X >= Math.Min(w.X0, w.X1) && p.X <= Math.Max(w.X0, w.X1) && -p.Z >= Math.Min(w.Y0, w.Y1) && -p.Z <= Math.Max(w.Y0, w.Y1);
        ctx.Check(draft.Map != null && shown is { } window && start is { } at && Holds(window.World, at),
            $"[{cell}] the race's briefing draws a chart ({draft.Map?.Bitmap ?? "none"}) whose window holds the course's start ({draft.Course?.Count ?? 0} course point(s), start {start}, window {shown?.World})");
        var orders = CSVM.UI.Menu.Original.CareerSortieBriefing.Orders(draft);
        if (ctx.Host.GetParent() is not Launcher launcher)
        {
            ctx.Check(false, $"[{cell}] the suite runs under the launcher");
            return;
        }

        var restore = launcher.ExitDestination;
        try
        {
            launcher.LaunchedFrom(new CareerSortieExit(draft.Contract!, 0, Array.Empty<MenuSeatChoice>(), Orders: orders));
            bool carried = orders.ChartAt != null && ReferenceEquals(launcher.CareerOrders(race), orders);
            bool lobbyNone = lobby == null || launcher.CareerOrders(lobby) == null;
            ctx.Check(carried && lobbyNone, $"[{cell}] the race's launch carries its chart and orders to the load and pause screens (carried {carried}), a lobby race none ({lobbyNone})");
        }
        finally
        {
            launcher.LaunchedFrom(new CareerSortieExit(draft.Contract!, 0, Array.Empty<MenuSeatChoice>()));
            launcher.ExitDestination = restore;
        }
    }

    // A fresh gang flying a threat 3 job of seed on chapter, the menu's way in.
    private static Func<SessionSpec, SessionSpec> OnWorld(string chapter, JobType job, ulong seed) => Flying(Job(job, seed, chapter));

    // A fresh gang flying contract, the menu's way in; a base defence of defence, with a fresh gang's untrained gunner and stock hull.
    // Its fitting is the cargo hull's, as --career-enemy-zep= names it.
    private static Func<SessionSpec, SessionSpec> Flying(Contract contract, DefenceKind? defence = null, string? fitting = null) => cli =>
    {
        var seats = CareerSorties.FreshGangSeats(StockLoadouts.Load());
        var build = seats[0].Build;
        var sortie = CareerSorties.SortieOf(contract, CareerSorties.SeedWingmen) with
        {
            Seats = seats,
            Defence = defence is { } kind ? new CareerDefenceSpec(0, 1.0, 1.0, 0.0, (int)kind) : null,
            HullFitting = fitting,
        };
        return SessionSpec.FromCareer(cli, contract.Chapter, sortie,
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { seats[0].Fit }, new CustomPlaneDef?[] { build });
    };

    // The sky flies the rolled mission's weather.json, its tune keyed on that mission, under the world's own day.
    private static void FliesTheRolledWeather(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        string chapter = session.Spec.World.Chapter;
        var rolled = WeatherState.Load(ctx.Data.LoadMissionZrdr(chapter, RolledWeather));
        var host = WeatherState.Load(ctx.Data.LoadMissionZrdr(chapter, CareerDirector.HostMission));
        ctx.Check(career.Mission.WeatherMission == RolledWeather, $"seed {WeatherSeed}'s spec flies {career.Mission.WeatherMission ?? "the world's own"} weather");
        if (session.Weather is not { Mission: { } flown } rig || rolled == null || host == null)
        {
            ctx.Check(false, $"the sortie builds a weather rig over a loaded weather.json, and {chapter} ships {RolledWeather}'s and IA1's");
            return;
        }

        static bool Same(WeatherState a, WeatherState b) =>
            a.ZoneNames.SequenceEqual(b.ZoneNames) && a.ZoneNames.All(z => a.Zone(z) == b.Zone(z)) && a.Precip?.Kind == b.Precip?.Kind;
        ctx.Check(Same(flown, rolled) && !Same(flown, host),
            $"the sky's fog zones and precipitation are {RolledWeather}'s ({flown.Precip?.Kind.ToString() ?? "dry"}), not IA1's ({host.Precip?.Kind.ToString() ?? "dry"})");

        // A tune only C4/M05 holds reaches the rig, so the lighting key is the weather's mission.
        string zone = flown.ZoneForState(1);
        rig.ReloadLighting(LightingTable.Parse($"{{\"{chapter}\": {{\"{RolledWeather}\": {{\"{zone.ToUpperInvariant()}\": {{\"exposure\": 1.7}}}}}}}}"));
        ctx.Check(Mathf.IsEqualApprox(rig.LightingFor(zone).Exposure, 1.7f), $"the Enhanced tune of '{zone}' reads {chapter}/{RolledWeather}'s block (exposure {rig.LightingFor(zone).Exposure:0.##})");
        ctx.Check(!rig.Moonlit && !rig.NightApplied, $"{chapter} keeps its day under {RolledWeather}'s weather");
    }

    // B17: the revealed ambush is called at the start, waits for half the first wave, and holds the ending until it is down.
    private static void FlyIntoTheAmbush(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        var ambush = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Ambush).ToList();
        var first = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        ctx.Check(career.Contract.Job == JobType.Patrol && ambush.Count > 0 && first.Count > 0
                && ambush.All(e => e.Aircraft.Inert && e.Flight.Position.Y > mission.PlayerStart.Y),
            $"seed {AmbushSeed}'s {career.Contract.Job} specs {ambush.Count} ambush aircraft, inert above the flight's start, beside {first.Count} in the first wave");
        ctx.Check(mission.AmbushRevealed && HudLines(captain).Contains("RADIO: AMBUSH EXPECTED", StringComparison.Ordinal),
            $"the revealed ambush is called on the HUD at the start ({HudLines(captain)})");
        if (ambush.Count == 0 || first.Count == 0)
        {
            return;
        }

        career.Step(1f);
        int half = (first.Count + 1) / 2;
        foreach (var plane in first.Take(half - 1))
        {
            plane.DebugForceCrash();
        }

        career.Step(1f / 60f);
        ctx.Check(!career.Opposition.AmbushReleased && ambush.All(e => e.Aircraft.Inert),
            $"the ambush holds with {half - 1} of {first.Count} of the first wave down");
        foreach (var plane in first.Skip(half - 1))
        {
            plane.DebugForceCrash();
        }

        career.Step(1f / 60f);
        ctx.Check(career.Opposition.AmbushReleased && ambush.All(e => e.Aircraft.InPlay) && HudLines(captain).Contains("AMBUSH!", StringComparison.Ordinal),
            $"half the first wave down releases the ambush with AMBUSH! on the HUD ({HudLines(captain)})");
        foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve))
        {
            plane.DebugForceCrash();
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending == null && HudLines(captain).Contains("PRIMARY COMPLETE", StringComparison.Ordinal),
            $"every objective met, the sortie flies on while the ambush flies ({career.Ending}): {HudLines(captain)}");
        foreach (var (_, plane) in ambush)
        {
            plane.DebugForceCrash();
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } end && end.Met.Count == mission.Objectives.Count,
            $"the ambush down wins the sortie: {career.Ending}");

        // C36: the result records where the ambush came in, its wave's mean spawn point, and where each enemy fell.
        var result = career.Ending?.Result;
        var spawn = (X: ambush.Average(e => e.Flight.Position.X), Z: ambush.Average(e => e.Flight.Position.Z));
        ctx.Check(result?.Ambush is { } came && Mathf.Abs(came.X - spawn.X) < 0.5f && Mathf.Abs(came.Z - spawn.Z) < 0.5f
                && result.EnemyDowns.Count > 0 && result.EnemyDowns.All(d => d.At != null),
            $"the result records the ambush at {result?.Ambush} (its wave spawned round ({spawn.X:0},{spawn.Z:0})) and {result?.EnemyDowns.Count(d => d.At != null)} of {result?.EnemyDowns.Count} downs' positions");
    }

    // B11: the three kinds of third party on one patrol, each on its own team, none of them an objective.
    private static void FlyAmongThirdParties(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        var third = career.Opposition.ThirdParties;
        var allied = third.Where(t => t.Flight.Team == AimAssist.PlayerTeam).Select(t => t.Aircraft).ToList();
        var hunters = third.Where(t => t.Flight.Team == InstantActionRuntime.EnemyTeam).Select(t => t.Aircraft).ToList();
        var rivals = third.Where(t => t.Flight.Team == MissionGenerator.ThirdTeam).Select(t => t.Aircraft).ToList();
        ctx.Check(third.Count == mission.ThirdParties.Count && allied.Count > 0 && hunters.Count > 0 && rivals.Count > 0
                && third.All(t => t.Aircraft.Team == t.Flight.Team),
            $"every third-party plane spawned on its team: {allied.Count} support, {hunters.Count} hunters, {rivals.Count} rival ({mission.ThirdParties.Count} specced)");
        if (allied.Count == 0 || hunters.Count == 0 || rivals.Count == 0)
        {
            return;
        }

        ctx.Check(allied.All(a => a.InPlay && a.Pilot?.Escort is { FreeToEngage: true } escort && ReferenceEquals(escort.Leader, captain) && a.Pilot.Gunner?.PrimaryTargetName == null)
                && third.Where(t => t.Flight.Team == AimAssist.PlayerTeam).All(t => t.Flight.Faction == career.Contract.EmployerFaction)
                && career.GangFlight.Orders.Count == career.Mission.WingmanSeats && hunters.Concat(rivals).All(p => p.Inert),
            $"the support flight of {career.Contract.EmployerFaction} flies from the start escorting the captain free to engage, outside the {career.GangFlight.Orders.Count} ordered wingmen; the hunters and the rival wait inert");
        ctx.Check(hunters.All(h => h.Pilot?.Gunner?.PrimaryTargetName == "player") && rivals.All(r => r.Pilot?.Gunner?.PrimaryTargetName == null),
            $"the hunters are after the captain and the rival ranks its own targets");

        // An enemy in front of a support plane, the captain beside it.
        var friend = allied[0];
        var enemy = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        Engage(session, friend, enemy, friend.WorldPosition, InstantActionRuntime.EnemyTeam);
        ctx.Check(friend.Pilot?.Gunner?.Target is FlightController { Team: InstantActionRuntime.EnemyTeam },
            $"the support flight fights the enemy: {friend.Name} holds {TargetPool.TargetLabel(friend.Pilot?.Gunner?.Target)}");

        career.Step(CareerTunes.Default.Contracts.ThirdArrivalSeconds.Max() + 1f);
        ctx.Check(hunters.Concat(rivals).All(p => p.InPlay) && HudLines(captain).Contains("BOUNTY HUNTERS INBOUND", StringComparison.Ordinal)
                && HudLines(captain).Contains("RIVAL GANG INBOUND, HOSTILE TO ALL", StringComparison.Ordinal),
            $"at their time the hunters and the rival fly in, called on the HUD ({HudLines(captain)})");

        // The rival with only the captain near, then with only an enemy near, the captain held 10 km off. Everyone
        // else stands down for the first: three of them on the captain leave the rival no place (AiTargetRanking.MaxHolders).
        var rival = rivals[0];
        var others = career.Opposition.Enemies.Concat(third).Select(e => e.Aircraft.Pilot?.Gunner).OfType<AiGunner>()
            .Where(g => !ReferenceEquals(g, rival.Pilot?.Gunner) && g.AutoTarget).ToList();
        others.ForEach(g => (g.AutoTarget, g.Target) = (false, null));
        var far = mission.Centre + new Vector3(0f, 1500f, 8000f);
        captain.Held = true;
        captain.PlaceHeld(far, far + Vector3.Forward);
        Engage(session, rival, captain, far, AimAssist.PlayerTeam);
        ctx.Check(rival.Pilot?.Gunner?.Target is FlightController { Team: AimAssist.PlayerTeam },
            $"team 3 engages the gang: {rival.Name} holds {TargetPool.TargetLabel(rival.Pilot?.Gunner?.Target)} with the captain {rival.WorldPosition.DistanceTo(captain.WorldPosition):0} m off");
        others.ForEach(g => g.AutoTarget = true);
        enemy = career.Opposition.Enemies.Select(e => e.Aircraft).First(e => e.InPlay);
        Engage(session, rival, enemy, far + new Vector3(10000f, 0f, 0f), InstantActionRuntime.EnemyTeam);
        ctx.Check(rival.Pilot?.Gunner?.Target is FlightController { Team: InstantActionRuntime.EnemyTeam },
            $"team 3 engages the enemy: {rival.Name} holds {TargetPool.TargetLabel(rival.Pilot?.Gunner?.Target)} with the captain {rival.WorldPosition.DistanceTo(captain.WorldPosition):0} m off");

        // A rival plane the captain downs, then every hunter: neither meets an objective.
        rival.DebugForceCrash(captain.PlayerIndex);
        foreach (var hunter in hunters)
        {
            hunter.DebugForceCrash(captain.PlayerIndex);
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending == null && career.Opposition.DownsOf(MissionGenerator.ThirdTeam) == 1 && career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam) == hunters.Count
                && !HudLines(captain).Contains("COMPLETE", StringComparison.Ordinal),
            $"one rival and {hunters.Count} hunters down meet no objective ({career.Ending}): team 3 down {career.Opposition.DownsOf(MissionGenerator.ThirdTeam)}, the enemy team {career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam)} ({HudLines(captain)})");

        // The first wave, then the reserve its down releases.
        foreach (var wave in new[] { EnemyWave.Initial, EnemyWave.Reserve })
        {
            foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == wave))
            {
                plane.DebugForceCrash(captain.PlayerIndex);
            }

            career.Step(1f / 60f);
        }

        var downs = career.Ending?.Result.EnemyDowns ?? new List<EnemyDown>();
        ctx.Check(career.Ending is { PrimaryMet: true } end && end.Met.Count == mission.Objectives.Count && (rivals.Count == 1 || rivals.Skip(1).Any(r => r.InPlay))
                && downs.Count(d => d.Third && d.ByGang) == 1 && downs.Count == career.Opposition.Enemies.Count + hunters.Count + 1,
            $"the contract's enemies down win it with {rivals.Count(r => r.InPlay)} rival plane(s) still up: {career.Ending}; {downs.Count} downs, {downs.Count(d => d.Third)} on team 3");
        int flown = career.Ending?.Result.HuntersFlown ?? 0;
        ctx.Check(flown == hunters.Count && downs.Count(d => d.Hunter && d.ByGang) == hunters.Count && downs.Count(d => d.Hunter && d.Third) == 0,
            $"every hunter down is marked a bounty hunter's, all {flown} flown: {downs.Count(d => d.Hunter)} hunter downs, which cool the heat by {Heat.HunterRelief(career.Ending!.Result, career.Tunes)}");
    }

    // B13: the employer's flight held inert until the primary, then turned on the gang; downed, it wins and pays.
    private static void BeatTheDoubleCross(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (TurnTheDoubleCross(ctx, career, captain) is not { } cross)
        {
            return;
        }

        foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve))
        {
            plane.DebugForceCrash(captain.PlayerIndex);
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending == null,
            $"every contract enemy down, the sortie flies on while the double-cross flies ({career.Ending}): {HudLines(captain)}");
        foreach (var plane in cross)
        {
            plane.DebugForceCrash(captain.PlayerIndex);
        }

        career.Step(1f / 60f);
        var downs = career.Ending?.Result.EnemyDowns ?? new List<EnemyDown>();
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } end && end.Met.Count == career.Mission.Objectives.Count
                && downs.Count == career.Opposition.Enemies.Count + cross.Count && downs.All(d => d.ByGang && !d.Third),
            $"the double-cross down wins the patrol with every wreck the gang's on the result: {career.Ending}; {downs.Count} downs");
        if (career.Ending is not { } ending)
        {
            return;
        }

        // A career whose accepted offer hides a double-cross, its result the flown one.
        var tunes = CareerTunes.Default.Paid();
        var starters = Enumerable.Range(0, ending.Result.Planes.Max(p => p.Plane) + 1)
            .Select(i => new CustomPlaneDef { Name = "Crossed Plane " + i, Airframe = 5, Engine = 1 });
        var (state, crossed) = Enumerable.Range(1, 500).Select(s => CareerState.New("Crossed Gang", (ulong)s, starters, tunes))
            .Select(s => (s, s.Voyage.Board.Offers.FirstOrDefault(o => o.DoubleCross))).First(p => p.Item2 != null);
        state.Hands.Captain.Sorties = tunes.Contracts.DoubleCrossGraceSorties;
        state.Jobs.Accept(crossed!.Id);
        var outcome = state.CompleteSortie(ending.Result);
        bool overLand = downs.TakeLast(cross.Count).Any(d => d.OverLand);
        ctx.Check(outcome.Fee > 0 && state.Standing.Of(crossed.EmployerFaction) == -tunes.DoubleCrossStandingLoss && (state.Spoils.Salvage.Count > 0 || !overLand),
            $"the debrief pays {outcome.Fee}, leaves {state.Spoils.Salvage.Count} salvage item(s) (a cross wreck over land: {overLand}) and drops {crossed.EmployerFaction}'s standing to {state.Standing.Of(crossed.EmployerFaction)}");
    }

    // B13: far from the zeppelin, the captain still flying past the escape window is home, the flight left up.
    private static void EscapeTheDoubleCross(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (TurnTheDoubleCross(ctx, career, captain) is not { } cross)
        {
            return;
        }

        foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve))
        {
            plane.DebugForceCrash(captain.PlayerIndex);
        }

        float window = CareerTunes.Default.Sortie.DoubleCrossEscapeSeconds;
        career.Step(window - 1f);
        ctx.Check(career.Ending == null && !career.HookOpen, $"{window - 1f:0} s after the turn the sortie still flies ({career.Ending})");
        career.Step(2f);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } && cross.All(p => p.InPlay),
            $"past the {window:0} s escape window the patrol is won with the employer's {cross.Count} plane(s) still flying: {career.Ending}");
    }

    // The forced double-cross specced, inert and called; the first wave down meets the primary and turns it. Null when it never turns.
    private static List<FlightController>? TurnTheDoubleCross(TestContext ctx, CareerDirector career, FlightController captain)
    {
        var contract = career.Contract;
        var cross = career.Opposition.ThirdParties.Where(t => t.Flight.Wave == EnemyWave.DoubleCross).ToList();
        var planes = MissionGenerator.EnemyAirframes(contract.EmployerFaction, contract.Threat, CareerTunes.Default);
        ctx.Check(cross.Count > 0 && cross.All(t => t.Flight.Faction == contract.EmployerFaction && planes.Contains(t.Flight.Airframe)
                && t.Aircraft.Team == InstantActionRuntime.EnemyTeam && t.Aircraft.Inert && t.Aircraft.Pilot?.Gunner?.PrimaryTargetName == "player"),
            $"{cross.Count} plane(s) of {contract.EmployerFaction} in its own airframes stand inert on the enemy team, after the captain");
        ctx.Check(career.Mission.DoubleCrossRevealed && HudLines(captain).Contains("RADIO: DOUBLE-CROSS EXPECTED", StringComparison.Ordinal),
            $"the revealed double-cross is called on the HUD at the start ({HudLines(captain)})");
        if (cross.Count == 0)
        {
            return null;
        }

        career.Step(1f);
        ctx.Check(!career.Opposition.DoubleCrossReleased && cross.All(t => t.Aircraft.Inert), $"one second in, the double-cross holds");
        foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial))
        {
            plane.DebugForceCrash(captain.PlayerIndex);
        }

        career.Step(1f / 60f);
        ctx.Check(career.Opposition.DoubleCrossReleased && cross.All(t => t.Aircraft.InPlay) && career.Ending == null
                && HudLines(captain).Contains("PRIMARY COMPLETE", StringComparison.Ordinal) && HudLines(captain).Contains("DOUBLE-CROSS!", StringComparison.Ordinal),
            $"the primary met turns the double-cross with DOUBLE-CROSS! on the HUD ({career.Ending}): {HudLines(captain)}");
        return career.Opposition.DoubleCrossReleased ? cross.Select(t => t.Aircraft).ToList() : null;
    }

    // The mark at about and the shooter 600 m off nosed at it, its target cleared. It is flown live until
    // the shooter holds a plane of the wanted team, or for five seconds.
    private static void Engage(GameSession session, FlightController shooter, FlightController mark, Vector3 about, int team)
    {
        if (!mark.Held)
        {
            mark.WarpTo(about, 0f, 50f);
        }

        var from = about + new Vector3(600f, 0f, 0f);
        shooter.WarpTo(from, MissionGenerator.HeadingTo(from, about), 50f);
        if (shooter.Pilot?.Gunner is { } gunner)
        {
            gunner.Target = null;
        }

        bool Holds() => shooter.Pilot?.Gunner?.Target is FlightController held && held.Team == team;
        for (float flown = 0f; flown < 5f && !Holds(); flown += GameClock.FixedDt)
        {
            StepLive(session);
        }
    }

    // The forced traitor's warning, its turn after the gap, its attack on the captain and its down. Then the
    // win, and the debrief of a career of the same seed.
    private static void FlyWithATraitor(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var tunes = CareerTunes.Default;
        int? id = session.Spec.World.CareerSortie?.Traitor;
        var wingman = career.GangFlight.Gang.Skip(1).Select(g => g.Aircraft).FirstOrDefault();
        int ordered = career.GangFlight.Orders.Count;
        if (id == null || wingman == null || ordered == 0)
        {
            ctx.Check(false, $"the patrol flies the traitor's wingman (crew {id}, {career.GangFlight.Gang.Count - 1} wingmen, {ordered} ordered)");
            return;
        }

        career.Step(tunes.Sortie.TraitorWarnSeconds + 0.1f);
        ctx.Check(HudLines(captain).Contains("RADIO: WINGMAN ON A PRIVATE CHANNEL", StringComparison.Ordinal) && career.GangFlight.Turncoat == wingman
                && wingman.Team == AimAssist.PlayerTeam && career.GangFlight.Orders.Count == ordered && wingman.Pilot?.Escort != null,
            $"the warning comes first, the wingman still on team {wingman.Team} in {career.GangFlight.Orders.Count} ordered ({HudLines(captain)})");

        career.Step(tunes.Sortie.TraitorTurnGapSeconds);
        ctx.Check(wingman.Team == InstantActionRuntime.EnemyTeam && career.GangFlight.Orders.Count == ordered - 1 && wingman.Pilot?.Escort == null
                && wingman.Pilot?.Gunner?.Target == captain && HudLines(captain).Contains("TURNED TRAITOR", StringComparison.Ordinal),
            $"after the gap the wingman flies on team {wingman.Team}, {career.GangFlight.Orders.Count} ordered, holding {TargetPool.TargetLabel(wingman.Pilot?.Gunner?.Target)} ({HudLines(captain)})");

        var far = career.Mission.Centre + new Vector3(0f, 1500f, 8000f);
        Engage(session, wingman, captain, far, AimAssist.PlayerTeam);
        ctx.Check(wingman.Pilot?.Gunner?.Target == captain,
            $"flown live, the traitor goes for the captain: holds {TargetPool.TargetLabel(wingman.Pilot?.Gunner?.Target)}");

        int enemyDowns = career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam);
        wingman.DebugForceCrash(captain.PlayerIndex);
        career.Step(1f / 60f);
        ctx.Check(career.Ending == null && career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam) == enemyDowns && !HudLines(captain).Contains("COMPLETE", StringComparison.Ordinal),
            $"the traitor's down meets no objective and is no enemy down ({career.Ending}, {career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam)} enemy downs)");

        foreach (var wave in new[] { EnemyWave.Initial, EnemyWave.Reserve })
        {
            foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == wave))
            {
                plane.DebugForceCrash(captain.PlayerIndex);
            }

            career.Step(1f / 60f);
        }

        var result = career.Ending?.Result;
        var report = result?.Planes.FirstOrDefault(p => p.Pilot == id);
        ctx.Check(career.Ending is { PrimaryMet: true } && result!.Turned == id && report is { Crashed: true } && result.EnemyDowns.Count == career.Opposition.Enemies.Count,
            $"the contract's enemies down win it, the result naming crew {result?.Turned} turned, its plane {(report?.Crashed == true ? "crashed" : "not crashed")}, {result?.EnemyDowns.Count} enemy downs of {career.Opposition.Enemies.Count}");
        if (result == null || report == null)
        {
            return;
        }

        var stock = StockLoadouts.Load();
        var state = CareerState.New("Traitor Gang", FarSeed, tunes.Sortie.StartingAirframes.Select((airframe, i) =>
            CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
        if (state.Hands.Crew.FirstOrDefault(c => c.Id == id) is not { } traitor)
        {
            ctx.Check(false, $"a career of seed {FarSeed} has the traitor's crew id {id}");
            return;
        }

        int planes = state.Planes.Count;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var outcome = state.CompleteSortie(result);
        var want = report.Bailed ? AceFate.Captured : AceFate.Killed;
        ctx.Check(outcome.Traitor == new TraitorOutcome(traitor, want) && state.Planes.Count == planes && !state.Planes[report.Plane].CanFly
                && outcome.Wrecked.Contains(report.Plane) && !state.Hands.Crew.Contains(traitor) && state.Spoils.Captives.Any(c => c.AceName == traitor.Name) == report.Bailed,
            $"the debrief keeps plane {report.Plane} wrecked in the hangar ({state.Planes.Count} of {planes} planes, {state.Spoils.Salvage.Count} salvage item(s) from the enemy) and the traitor {outcome.Traitor?.Fate}, {want} wanted");
    }

    // B16: the deserters in the gang's builds, guns only, after the captain; one downed, the other away at the escape time.
    private static void DesertersGetAway(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var seats = session.Spec.World.CareerSortie?.Rebels ?? Array.Empty<CareerSeatSpec>();
        var rebels = career.Opposition.Enemies.Where(e => e.Flight.Rebel >= 0).ToList();
        ctx.Check(career.Mission.Event == EventSortieKind.Mutiny && rebels.Count == seats.Count && seats.Count > 1
                && rebels.All(r => r.Aircraft.Team == InstantActionRuntime.EnemyTeam && r.Flight.Airframe == seats[r.Flight.Rebel].Build.Airframe
                    && r.Aircraft.Pilot?.Gunner?.PrimaryTargetName == "player" && r.Aircraft.Weapons.Loadout?.Hardpoints.All(p => p.Ammo == 0) != false),
            $"the mutiny flies {rebels.Count} of {seats.Count} deserters on team {rebels.FirstOrDefault().Aircraft?.Team} in the gang's builds, guns only, after the captain");
        if (rebels.Count < 2)
        {
            return;
        }

        rebels[0].Aircraft.DebugForceCrash(captain.PlayerIndex);
        career.Step(1f / 60f);
        ctx.Check(career.Ending == null && career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam) == 1,
            $"one deserter down ends nothing ({career.Ending}, {career.Opposition.DownsOf(InstantActionRuntime.EnemyTeam)} down)");

        career.Step(CareerTunes.Default.DeserterEscapeSeconds);
        var result = career.Ending?.Result;
        var reports = result?.Rebels ?? new List<RebelReport>();
        ctx.Check(career.Ending is { PrimaryMet: false } && HudLines(captain).Contains("THE DESERTERS GET AWAY", StringComparison.Ordinal)
                && reports.Count == rebels.Count && reports.Count(r => r.Downed) == 1 && reports[0] == new RebelReport(DeserterCrew, seats[0].Plane, true, rebels[0].Aircraft.BailedOut)
                && result!.EnemyDowns.Count == 0,
            $"at the escape time the other gets away, the fight lost: {string.Join(", ", reports)}, {result?.EnemyDowns.Count} enemy downs ({HudLines(captain)})");
    }

    // B16: the studio's camera plane on the gang's team, in formation on the captain, filmed through the win.
    private static void FilmTheWin(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var camera = career.Opposition.ThirdParties.FirstOrDefault(t => t.Flight.Camera).Aircraft;
        ctx.Check(camera is { Team: AimAssist.PlayerTeam, InPlay: true } && camera.Pilot?.Escort is { FreeToEngage: false } escort && escort.Leader == captain
                && HudLines(captain).Contains("BONUS: KEEP THE STUDIO'S CAMERA PLANE FLYING", StringComparison.Ordinal),
            $"the camera plane flies on team {camera?.Team} in formation on the captain, never free to engage ({HudLines(captain)})");
        foreach (var wave in new[] { EnemyWave.Initial, EnemyWave.Reserve })
        {
            foreach (var (_, plane) in career.Opposition.Enemies.Where(e => e.Flight.Wave == wave))
            {
                plane.DebugForceCrash(captain.PlayerIndex);
            }

            career.Step(1f / 60f);
        }

        ctx.Check(career.Ending is { PrimaryMet: true, Result.CameraFilmed: true },
            $"the contract's enemies down win the patrol with the camera plane filmed ({career.Ending?.PrimaryMet}, filmed {career.Ending?.Result.CameraFilmed})");
    }

    // A unique contract's enemies are its preset's waves, by airframe, skill, faction and paint, in order, and nothing more.
    private static void FliesThePreset(TestContext ctx, CareerDirector career, int preset, JobType job)
    {
        var waves = UniqueContracts.PresetOf(preset)!.Waves;
        var want = waves.SelectMany((w, k) => Enumerable.Repeat($"{w.Aircraft} {UniqueContracts.SkillOf(w.Skill)} {UniqueContracts.FactionOf(w.Militia)} {w.Militia} {(k == 0 ? EnemyWave.Initial : EnemyWave.Reserve)}", w.Count));
        var flown = career.Opposition.Enemies.Select(e =>
            $"{Mech3.InstantAction.Airframes[e.Flight.Airframe].Name} {e.Flight.Skill} {e.Flight.Faction} {e.Flight.Livery} {e.Flight.Wave}").ToList();
        ctx.Check(career.Contract.Preset == preset && career.Contract.Job == job && career.Mission.Job == job && want.SequenceEqual(flown),
            $"{UniqueContracts.PresetOf(preset)!.Name} flies a {career.Contract.Job} against [{string.Join(", ", flown)}]");
    }

    // The flown sortie applied to a fresh career holding its contract: the fee its result earns and the fame it brings.
    private static void Settle(TestContext ctx, CareerDirector career, double share)
    {
        var state = CareerState.New("Unique Gang", FarSeed, new[] { new CustomPlaneDef { Name = "Unique Plane", Airframe = 5, Engine = 1 } }, CareerTunes.Quiet);
        state.Jobs.ActiveContract = career.Contract;
        var end = career.Ending!.Result;
        var result = new SortieResult { PrimaryMet = career.Ending.PrimaryMet, Zones = end.Zones, ZonesFlown = end.ZonesFlown };
        int fame = state.Notoriety.Fame;
        state.CompleteSortie(result);
        int paid = state.Ledger.Entries.Where(e => e.Category == LedgerCategory.ContractFee).Sum(e => e.Cash);
        ctx.Check(paid == (int)Math.Round(career.Contract.Fee * share, MidpointRounding.AwayFromZero) && state.Notoriety.Fame - fame == Heat.FameOf(career.Contract, result, state.Tunes)
                && state.Jobs.ActiveContract == null,
            $"the settlement pays {paid} of the {career.Contract.Fee} fee at {share * 100:0} % and {state.Notoriety.Fame - fame} fame");
    }

    // A unique squadron patrol: the preset's waves, downed, win it and the fee is paid.
    private static void DownTheSquadron(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        FliesThePreset(ctx, career, 4, JobType.Patrol);
        RingsOnlyTheLost(ctx, career, captain);
        foreach (var (_, plane) in career.Opposition.Enemies)
        {
            plane.DebugForceCrash(captain.PlayerIndex);
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending is { PrimaryMet: true }, $"the squadron down wins the unique patrol ({career.Ending?.PrimaryMet})");
        if (career.Ending != null)
        {
            Settle(ctx, career, 1.0);
        }
    }

    // Opposition.StepRings on a preset's plane, authored with no patrol: its ring comes only with no target, past the ring and flying off.
    private static void RingsOnlyTheLost(TestContext ctx, CareerDirector career, FlightController captain)
    {
        var plane = career.Opposition.Enemies[0].Aircraft;
        var pilot = plane.Pilot!;
        ctx.Check(career.Opposition.Enemies.All(e => e.Flight.Ring == 0f && e.Aircraft.Pilot?.Patrol == null), $"the preset's planes fly no patrol");

        // South of the centre, so heading 0 leads home and 180 leads off.
        bool Ringed(float off, float heading, object? target)
        {
            plane.WarpTo(career.Mission.Centre + new Vector3(0f, 1500f, off), heading, 70f);
            (pilot.TargetHeadingDeg, pilot.Gunner!.Target) = (heading, target);
            career.Step(1f / 60f);
            return pilot.Patrol != null;
        }

        float ring = CareerTunes.Default.DefenderRing;
        ctx.Check(!Ringed(ring * 3f, 0f, null) && !Ringed(ring * 0.5f, 180f, null) && !Ringed(ring * 1.5f, 180f, captain),
            $"heading in, inside its ring or with a target it keeps its course");
        ctx.Check(Ringed(ring * 1.5f, 180f, null) && Ringed(ring * 0.9f, 0f, null) && !Ringed(ring * 0.9f, 0f, captain),
            $"with no target and flying off past its ring it circles back, until it holds a target again");
    }

    // An exhibition: IA1's danger zones, last first, filmed by two camera autogyros, every one flown for the whole fee.
    private static void FlyTheShow(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        FliesThePreset(ctx, career, 9, JobType.Exhibition);
        var zones = career.Mission.Waypoints;
        var cameras = career.Opposition.ThirdParties.Where(t => t.Flight.Camera).Select(t => t.Aircraft).ToList();
        var show = career.Site.Show;
        ctx.Check(show != null && show.Zones.Count == zones.Count && career.Mission.Objectives.SequenceEqual(new[] { new MissionObjective(ObjectiveKind.FlyZones, true) }),
            $"the exhibition flies {zones.Count} danger zone(s), all of them its one primary");
        if (show == null)
        {
            return;
        }

        ctx.Check(cameras.Count == 2 && cameras.All(c => c is { Team: AimAssist.PlayerTeam, InPlay: true } && c.Pilot?.Escort is { FreeToEngage: false })
                && !HudLines(captain).Contains("CAMERA PLANE", StringComparison.Ordinal),
            $"two camera autogyros fly on the gang's team, never free to engage, and no camera bonus is posted ({cameras.Count} cameras; {HudLines(captain)})");
        PastTheLaunch(session);
        int[] sent = { 0 };
        career.SendWord = word => sent[0] = (NetWorldEvent)word.Code == NetWorldEvent.CareerZones ? word.Argument : sent[0];
        HalfZonesCountNothing(ctx, career, captain, show);
        for (int k = zones.Count - 1; k >= 0 && career.Ending == null; k--)
        {
            CrossGate(captain, show.Zones[k].RedGate, () => career.Step(1f / 60f));
            CrossGate(captain, show.Zones[k].GreenGate, () => career.Step(1f / 60f));
            if (k == zones.Count - 1)
            {
                career.Step(1f / 60f);
                var open = new List<AimCandidate>();
                career.Site.Sites(ctx.Data.Messages)!.Collect(open);
                ctx.Check(show.Count == 1 && show.IsFlown(k) && sent[0] == 1 << k && open.Count == zones.Count - 1 && career.Ending == null,
                    $"the last zone of the list counts first: {show.Count} flown, {open.Count} still marked, the guests told {sent[0]:x}");
                ctx.Check(HudLines(captain).Contains($"DANGER ZONES FLOWN 1 OF {zones.Count}", StringComparison.Ordinal), $"the HUD counts it ({HudLines(captain)})");
            }
        }

        ctx.Check(career.Ending is { PrimaryMet: true, Result: { ZonesFlown: var flown, Zones: var all } } && flown == all && all == zones.Count,
            $"every zone flown wins the show ({career.Ending?.Result.ZonesFlown} of {career.Ending?.Result.Zones} zones, primary {career.Ending?.PrimaryMet})");
        if (career.Ending != null)
        {
            Settle(ctx, career, 1.0);
        }
    }

    // Passing over a zone's marker, one gate alone, a wingman's AI, a zone split between two people and one broken by a down.
    private static void HalfZonesCountNothing(TestContext ctx, CareerDirector career, FlightController captain, ExhibitionShow show)
    {
        var zone = show.Zones[0];
        void Step() => career.Step(1f / 60f);
        captain.WarpTo(zone.Position + new Vector3(0f, 150f, 0f), 0f, 60f);
        Step();
        ctx.Check(show.Count == 0, $"150 m over a zone's marker flies nothing ({show.Count})");
        CrossGate(captain, zone.GreenGate, Step);
        CrossGate(captain, zone.GreenGate, Step);
        ctx.Check(show.Count == 0, $"one gate flown twice is no zone ({show.Count})");

        var wingman = career.GangFlight.Gang.Skip(1).Select(g => g.Aircraft).FirstOrDefault();
        if (wingman == null)
        {
            ctx.Check(false, $"the exhibition flies a wingman");
            return;
        }

        CrossGate(wingman, zone.GreenGate, Step);
        CrossGate(wingman, zone.RedGate, Step);
        ctx.Check(show.Count == 0, $"a wingman's AI flies no zone ({show.Count})");

        // The wingman's plane as a second person's, on a show of its own.
        var split = new ExhibitionShow(StuntMission.Load(ctx.ChapterGamez("C1")!, ctx.MissionZrdr("C1", CareerDirector.HostMission), ctx.Data.Messages)!);
        var both = new[] { captain, wingman };
        void StepBoth() => split.Step(both);
        wingman.IsHumanPiloted = true;
        CrossGate(captain, zone.GreenGate, StepBoth);
        CrossGate(wingman, zone.RedGate, StepBoth);
        ctx.Check(split.Count == 0, $"a zone's gates split between two people are no zone ({split.Count})");
        wingman.Inert = true;
        StepBoth();
        wingman.Inert = false;
        CrossGate(wingman, zone.GreenGate, StepBoth);
        ctx.Check(split.Count == 0, $"a gate flown before a down does not count after it ({split.Count})");
        CrossGate(wingman, zone.RedGate, StepBoth);
        ctx.Check(split.Count == 1, $"a second person's whole zone counts for the gang ({split.Count})");
        wingman.IsHumanPiloted = false;
    }

    // The plane stood just short of the gate and just past it, a step at each.
    private static void CrossGate(FlightController plane, StuntGate gate, Action step)
    {
        foreach (float side in new[] { -2f, 2f })
        {
            plane.WarpTo(gate.Center + (gate.Normal * side), 0f, 60f);
            step();
        }
    }

    // Every specced target stands with its own pool, each flak copy's guns awake on the enemy team. D31: a strike's targets, a
    // moved dump's too, keep the placer's spacing from one another, so no two pens overlap.
    private static void PlacesEveryTarget(TestContext ctx, GameSession session, CareerDirector career)
    {
        string chapter = session.Spec.World.Chapter;
        var flak = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
        int specced = career.Mission.Targets.Count;
        ctx.Check(career.Site.Targets.Count == specced && career.Site.Targets.All(t => t.Pool != null && t.Copy.IsInsideTree())
                && flak.All(f => f.Guns.Count > 0 && f.Guns.All(g => g.Activated && g.Team == (career.GroundDefence ? AimAssist.PlayerTeam : InstantActionRuntime.EnemyTeam))),
            $"{chapter}'s {career.Contract.Job}: {career.Site.Targets.Count} of {specced} specced targets stand with their own pools, {flak.Count} flak copies armed ({string.Join(", ", career.Site.Targets.Select(t => t.Copy.Name))})");
        if (career.Contract.Job != JobType.Strike)
        {
            return;
        }

        var standing = career.Site.Moves.Select(m => m.Standing).ToList();
        var close = standing.SelectMany((a, i) => standing.Skip(i + 1).Select(b => (a, b,
                Gap: new Vector2(a.Position.X - b.Position.X, a.Position.Z - b.Position.Z).Length()
                    - GroundPlacer.Footprint(a.Prefab, CareerTunes.Default) - GroundPlacer.Footprint(b.Prefab, CareerTunes.Default))))
            .OrderBy(p => p.Gap).FirstOrDefault();
        ctx.Check(standing.Count < 2 || close.Gap >= -0.01f,
            $"{chapter}'s targets keep the placer's spacing; the closest pair, {close.a.Prefab} and {close.b.Prefab}, stand {close.Gap:0.0} m beyond their footprints");
    }

    // Of the chapter's own objects, by gamez index, a generated world builds only the hulls the sortie flies. A tile object
    // copied under a chapter name is a node of its own. Every target, hull keel (bow, middle and stern) and aircraft the
    // sortie places stands on or above the solved ground's mesh.
    private static void NothingBuried(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, IReadOnlyList<(int Index, string Name)> objects)
    {
        var world = session.Spec.World;
        string place = $"{world.GeneratedBiome} {career.Contract.Job}";
        var grid = GeneratedSites.Solve(world.GeneratedBiome!, world.GeneratedSeed!.Value, career.Contract, world.GeneratedCoast);
        var hulls = career.Hulls.Select(h => h.Def.Node).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var built = objects.Where(o => !hulls.Contains(o.Name) && session.WorldRuntime?.FindNodeByIndex(o.Index) != null).Select(o => o.Name).ToList();
        ctx.Check(built.Count == 0,
            $"{place} builds none of {world.Chapter}'s {objects.Count} own objects but its hulls ({string.Join(", ", hulls)}){(built.Count > 0 ? $", yet builds {string.Join(", ", built)}" : "")}");

        // A target stands on the lowest ground under its footprint (GroundPlacer), so it is read against that.
        var placed = career.Site.Targets.Select(t => (What: t.Copy.Name.ToString(), At: t.Copy.GlobalPosition, Radius: GroundPlacer.Footprint(t.Prefab, career.Tunes))).ToList();
        if (career.Site.Zeppelins is { } zeppelins)
        {
            var hosts = new List<Node3D>();
            zeppelins.CollectHosts(hosts);
            foreach (var h in hosts)
            {
                var box = ZeppelinRigger.HullBox(h);
                var middle = box.GetCenter();
                foreach (var (part, z) in new[] { ("bow", box.Position.Z), ("middle", middle.Z), ("stern", box.End.Z) })
                {
                    placed.Add(($"{h.Name} keel {part}", h.GlobalTransform * new Vector3(middle.X, box.Position.Y, z), 0f));
                }
            }
        }

        placed.AddRange(career.Opposition.Enemies.Select(e => (e.Aircraft.Name.ToString(), e.Aircraft.WorldPosition, 0f)));
        placed.Add(("captain", captain.WorldPosition, 0f));
        float Ground(Vector3 at, float radius) => Enumerable.Range(0, GroundPlacer.RingPoints + 1).Min(k => k == 0 ? grid.HeightAt(at.X, at.Z)
            : grid.HeightAt(at.X + (radius * MathF.Sin(MathF.Tau * k / GroundPlacer.RingPoints)), at.Z + (radius * MathF.Cos(MathF.Tau * k / GroundPlacer.RingPoints))));
        var under = placed.Where(p => p.At.Y < Ground(p.At, p.Radius) - GeneratedGroundTie).ToList();
        ctx.Check(under.Count == 0,
            $"{place}: each of {placed.Count} placed objects stands on or above the ground{(under.Count > 0 ? $", but {string.Join(", ", under.Select(u => $"{u.What} at ({u.At.X:0},{u.At.Y:0},{u.At.Z:0}) over ground {Ground(u.At, u.Radius):0} m"))}" : "")}");
    }

    // #464: every supply dump stands our own models, never the world's building. Its counted stack is on the site's team,
    // marked "Supply Dump".
    private static void OwnDumps(TestContext ctx, GameSession session, CareerDirector career)
    {
        string chapter = session.Spec.World.Chapter;
        var dumps = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        string? world = CareerSorties.ModelFor(chapter, MissionGenerator.TargetPrefabs[0]);
        bool Ours(CareerTarget t) => t.Pool?.Anchor.Name.ToString().StartsWith("pm_crate_stack_dump", StringComparison.Ordinal) == true
            && t.Copy.IsAncestorOf(t.Pool.Anchor) && t.Copy.FindChild(world ?? "-", recursive: true, owned: false) == null;
        var sides = career.Site.Sites(ctx.Data.Messages);
        ctx.Check(dumps.Count > 0 && dumps.All(Ours) && dumps.All(t => t.Pool!.Team == InstantActionRuntime.EnemyTeam)
                && dumps.All(t => sides?.Sides?.Invoke(Site.KeyOf(t)) is { Name: "Supply Dump" }),
            $"{chapter}'s {dumps.Count} supply dump(s) stand our own models, not {world}, counted on the enemy team and marked Supply Dump ({string.Join(", ", dumps.Select(t => $"{t.Copy.Name}: {t.Pool?.Anchor.Name} of {t.Copy.GetChildCount()} part(s), {t.Pool?.MaxHealth:0} HP"))})");
    }

    // A near sortie's zeppelin: the mooring's hull first, shown at its seat, every pool and gun on it on
    // the player's team. A client defence's or an assault's hull is built beside it.
    private static void Moored(TestContext ctx, GameSession session, CareerDirector career)
    {
        if (career.GangClass != null)
        {
            ClassMoored(ctx, session, career);
            return;
        }

        string chapter = session.Spec.World.Chapter;
        var hulls = session.ZeppelinHulls;
        int built = career.Hulls.Count;
        ctx.Check(career.Mission.Zeppelin is { Node: SiteCatalogue.PandoraNode } && career.GangHull != null && hulls?.LiveCount == built,
            $"{chapter}'s near {career.Contract.Job} (seed {career.Contract.Seed}) builds the mooring's Pandora alone ({career.Mission.Zeppelin?.Node} from {career.Mission.Zeppelin?.Mission}, {hulls?.LiveCount ?? 0} hull(s), {built} wanted)");
        if (career.Mission.Zeppelin is not { } mooring || hulls?.LiveCount != built || hulls.HullPositionAt(0) is not { } at)
        {
            return;
        }

        var host = session.WorldRuntime?.FindNodes(mooring.Node).FirstOrDefault();
        var seat = mooring.Position + (Vector3.Up * (hulls.MotionFor(mooring.Node)?.Lift ?? 0f));
        ctx.Check(hulls.NodeAt(0) == mooring.Node && at.DistanceTo(seat) < 1f && host != null && host.IsVisibleInTree(),
            $"{chapter}'s {mooring.Node} is shown {at.DistanceTo(seat):0.0} m from the mooring ({mooring.Position.X:0},{mooring.Position.Y:0},{mooring.Position.Z:0})");
        var parts = new List<HullPart>();
        hulls.CollectHullParts(0, parts);
        var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var guns = parts.Select(p => p.Source).OfType<TurretController>().ToList();
        ctx.Check(pools.Count > 0 && pools.All(p => p.Team == AimAssist.PlayerTeam) && guns.All(g => g.Team == AimAssist.PlayerTeam),
            $"{chapter}'s {mooring.Node}: {pools.Count} damage pools and {guns.Count} guns, all on the player's team {AimAssist.PlayerTeam}");
        ctx.Note($"{chapter}: the gang's {mooring.Node} from {mooring.Mission} at ({at.X:0},{at.Y:0},{at.Z:0}), {pools.Count} pools, {guns.Count} guns ({guns.Count(g => g.Activated)} awake)");
        if (host != null)
        {
            Stowed(ctx, session, host);
        }
    }

    // A co-op guest waits out the trapeze launch in its slot off the drop and joins there flying. Every guest seat's slot must
    // touch nothing and stand clear of the ground. The physics space answers, and the hull's lowest point proves it holds the hull.
    private static void GuestSlotsClear(TestContext ctx, GameSession session, CareerDirector career)
    {
        var world = session.Spec.World;
        string place = world.GeneratedBiome is { } biome ? $"{biome} {career.Contract.Job}" : world.Chapter;
        if (career.Mooring.Trapeze is not { } trapeze || career.GangHull == null
            || session.WorldRuntime?.FindNodes(career.GangHull.Node).FirstOrDefault() is not { } hull
            || CareerDirector.LowestCollision(hull, live: true) is not { } keel || CareerDirector.LowestCollision(hull, live: false) is not { } any)
        {
            ctx.Check(false, $"{place}'s mooring has a trapeze and a hull with collision");
            return;
        }

        var planes = career.GangFlight.Gang.Select(g => g.Aircraft).ToList();
        float radius = planes.Max(p => p.Body?.BoundRadius ?? 0f);
        ctx.SyncPhysics();
        var space = session.GetWorld3D().DirectSpaceState;
        List<string> Touching(Vector3 at, float r) => space.IntersectShape(
                new PhysicsShapeQueryParameters3D
                {
                    Shape = new SphereShape3D { Radius = r },
                    Transform = new Transform3D(Basis.Identity, at),
                    CollisionMask = CollisionLayers.World,
                }, 8)
            .Select(hit => hit["collider"].AsGodotObject() is Node body
                ? $"{body.GetParent()?.Name}/{body.Name}{(hull.IsAncestorOf(body) ? " (hull)" : string.Empty)}" : "?")
            .ToList();
        static string Part((Vector3 At, CollisionShape3D Shape) low) =>
            $"{low.Shape.GetParent()?.GetParent()?.Name}/{low.Shape.GetParent()?.Name} at {low.At.Y:0} m";

        var control = Touching(keel.At, 1f);
        ctx.Note($"{place}: the {hull.Name}'s lowest live collision is {Part(keel)}, its lowest of any shape {Part(any)}, the drop at {trapeze.GlobalPosition.Y:0} m");
        ctx.Check(control.Any(t => t.EndsWith("(hull)", StringComparison.Ordinal)),
            $"{place}: the physics space holds the {hull.Name}'s collision, its lowest live point ({Part(keel)}) touching {string.Join(", ", control)}");
        var drop = trapeze.GlobalPosition;
        var ahead = career.Ahead(drop);
        // Up to an authored scenario's three wingmen and three guests, whose seats are added after them.
        var slots = Enumerable.Range(1, MissionGenerator.MaxWingmen + NetPlayFeature.CoopHumans - 1).Select(career.GuestSlot).ToList();
        for (int i = 0; i < slots.Count; i++)
        {
            var at = slots[i];
            var touched = Touching(at, radius);
            var off = at - drop;
            float offLine = (off - (ahead * off.Dot(ahead))).Length();
            float apart = slots.Where((_, j) => j != i).Min(other => other.DistanceTo(at));
            var down = space.IntersectRay(PhysicsRayQueryParameters3D.Create(at, at + (Vector3.Down * 10000f), CollisionLayers.World));
            float ground = Math.Max(down.Count > 0 ? down["position"].AsVector3().Y : float.NegativeInfinity, SeaLevelY);
            float over = at.Y - ground;
            var level = InstantActionRuntime.WingmanSlotFor(i);
            var former = drop + (ahead.Rotated(Vector3.Up, Mathf.DegToRad(level.OffsetDeg)) * level.MetresOut);
            string before = string.Join(", ", Touching(former, radius).DefaultIfEmpty("nothing"));
            ctx.Note($"{place}: guest seat {i + 1}'s slot stands {drop.Y - at.Y:0} m under the drop and {over:0} m over the ground or sea; the slot level with the drop ahead of it touched {before}");
            ctx.Check(touched.Count == 0 && at.Y < keel.At.Y - radius && offLine > 2f * radius && apart > 2f * radius && over > radius + SlotOverGroundM,
                $"{place}: guest seat {i + 1}'s slot ({at.X:0},{at.Y:0},{at.Z:0}) stands {keel.At.Y - at.Y:0} m under the hull's lowest live collision and {over:0} m over the ground or sea, {offLine:0} m off the captain's line out and {apart:0} m from the next seat's, touching nothing within {radius:0.0} m ({string.Join(", ", touched)})");
        }

        var stall = planes.Where(p => p.Stats != null).Select(p => (p.Name, Stall: new FlightModel(p.Stats!).StallSpeed, Leaves: career.GuestSpeed(p))).ToList();
        ctx.Check(stall.Count > 0 && stall.All(p => p.Leaves > p.Stall && p.Leaves >= career.Mooring.LaunchSpeed),
            $"{place}: a guest in any gang airframe leaves its slot above its stall, at the launch speed {career.Mooring.LaunchSpeed:0.0} m/s or more ({string.Join(", ", stall.Select(p => $"{p.Name} {p.Leaves:0.0} over {p.Stall:0.0}"))})");
    }

    // The mooring mission's own resets leave the hull whole. Every gas bag shows its panels and hides
    // its burnt ones (finish_pzepgasbagN). The still props, damaged broadside panels and cargo crane
    // are hidden (destroy_pzlengNN, pzep_lbroadmarkN, pzep_crane).
    private static void Stowed(TestContext ctx, GameSession session, Node3D hull)
    {
        var runtime = session.WorldRuntime!;
        string[] stowed = { "burnpl1", "burnpr1", "burnplb1", "structureleft", "structureright", "gasbagleft", "gasbagright", "propstill", "pleftb1d", "prightb1d", "pzep_cargo_point", "crane", "cargo" };
        var parts = stowed.SelectMany(n => runtime.FindNodes(n, hull)).ToList();
        var shown = parts.Where(n => n.Visible).Select(n => n.Name.ToString()).Distinct().ToList();
        var panels = runtime.FindNodes("panels", hull);
        ctx.Check(parts.Count > 0 && shown.Count == 0 && panels.Count > 0 && panels.All(p => p.Visible),
            $"{session.Spec.World.Chapter}'s {hull.Name} stands whole: {panels.Count(p => p.Visible)} of {panels.Count} gas bags' panels shown, {parts.Count} burnt, still or stowed part(s) hidden but {shown.Count} ({string.Join(", ", shown)})");
    }

    // The crossing's chart for the briefing, and for the debrief once the defence is settled. The title card names the trip.
    // The map window is the open-sea crop, no chapter's sheet, with the raiders pinned.
    private static void CrossingBriefing(TestContext ctx, CareerState state)
    {
        var feature = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(ctx.ScratchDir, "crossing-careers")));
        feature.Restore(CareerStore.Serialize(state));
        var contract = feature.Current!.Jobs.ActiveContract!;
        CrossingChart(ctx, "briefing", CareerSortieDraft.Open(feature, ctx.Data));
        feature.Current.Jobs.EndDefence(lost: false, gasbagsLost: 0);
        CrossingChart(ctx, "debrief", CareerSortieDraft.Open(feature, ctx.Data, flown: contract));
    }

    private static void CrossingChart(TestContext ctx, string page, CareerSortieDraft draft)
    {
        var map = CSVM.UI.Menu.Original.CareerSortiePage.MapWindow;
        var shown = draft.Window(map.Width / map.Height);
        int pins = draft.Mission is not { } mission || shown is not { } band ? 0
            : CSVM.UI.Menu.Original.CareerSortieBriefing.ComposePins(new EscapeMap(string.Empty, new BriefingPoint(map.X, map.Y), new EscapeRect(0, 0, (int)map.Width, (int)map.Height), band.World),
                new CSVM.UI.Menu.Original.BoardLayers(), mission).Count;
        ctx.Note($"crossing {page}: card '{draft.ChartName}', sheet '{draft.Map?.Bitmap}', art {shown?.Picture.Art.Name}, window {shown?.World}, centre {draft.Mission?.Centre}");
        ctx.Check(draft.ChartName == "Kapuai Islands to Hollywood" && draft.Map?.Bitmap == string.Empty && shown?.Picture.Art.Name == CareerSortieDraft.ChartArt && pins > 0,
            $"the crossing's {page} card reads '{draft.ChartName}', its map is the open-sea crop (sheet '{draft.Map?.Bitmap}', art {shown?.Picture.Art.Name}) and pins {pins} objective(s)");
    }

    // A near sortie launches from the gang's zeppelin. The captain hangs held on its trapeze, and the first wingman drops
    // out of its cargo bay at the hangar launch's downward speed. The others wait in the bay, out of play and not drawn.
    private static void Launched(TestContext ctx, CareerDirector career, FlightController captain)
    {
        var hook = career.Mooring.Trapeze;
        ctx.Check(hook != null && captain.Held && captain.WorldPosition.DistanceTo(hook.GlobalPosition) < 1f,
            $"the captain hangs on the {(career.GangClass != null ? "class hull's" : SiteCatalogue.TrapezeNode)} trapeze, held {captain.Held}, {(hook == null ? "no trapeze found" : $"{captain.WorldPosition.DistanceTo(hook.GlobalPosition):0.00} m off it")}");
        var bay = career.Mooring.CargoBay;
        // A class with no hangar bay has nothing to drop its wingmen from, so they fly from the flight's start.
        if (career.GangClass is { Hangars: 0 })
        {
            ctx.Check(bay == null && career.GangFlight.Gang.Skip(1).All(g => g.Aircraft.InPlay),
                $"the {career.GangClass.Name} has no hangar bay, and its {career.GangFlight.Gang.Count - 1} wingmen fly from the start");
            return;
        }

        var wingmen = career.GangFlight.Gang.Skip(1).Select(g => g.Aircraft).ToList();
        ctx.Check(bay != null && wingmen.All(w => w.WorldPosition.DistanceTo(bay.GlobalPosition) < 1f)
                && wingmen.Take(1).All(w => w.InPlay && w.PlaneModel?.IsVisibleInTree() == true && w.WorldVelocity.Y < -0.9f * EnemyGenerators.CarrierLaunchDownwardSpeed)
                && wingmen.Skip(1).All(WaitsUnseen),
            $"the first of {wingmen.Count} wingmen drops from the {SiteCatalogue.CargoBayNode} and the others wait in it unseen ({string.Join(", ", wingmen.Select(w => $"{(bay == null ? -1f : w.WorldPosition.DistanceTo(bay.GlobalPosition)):0.0} m off at {w.WorldVelocity.Y:0.0} m/s, in play {w.InPlay}"))})");
    }

    private static bool WaitsUnseen(FlightController plane) => plane is { Inert: true, Crashed: false } && plane.PlaneModel?.IsVisibleInTree() == false;

    // The patrol from the mooring with this many wingmen and any further flags.
    private static Func<SessionSpec, SessionSpec> WithWingmen(int wingmen, params string[] flags) =>
        _ => SessionSpec.Parse(flags.Concat(new[] { $"--career-seed={PatrolSeed}", $"--career-wingmen={wingmen}", "--det", "--mute", "--no-pads" }).ToArray());

    // The gang pinned for the enemies' sake: the wingmen still in the bay stay there past the captain's launch.
    private static void StayAboard(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        FlyLive(session, career.Mooring.TrapezeHang + LaunchGapSeconds);
        var wingmen = career.GangFlight.Wingmen;
        ctx.Check(wingmen.Count > 1 && wingmen.All(WaitsUnseen),
            $"under --debug-spectate=enemies {wingmen.Count(WaitsUnseen)} of {wingmen.Count} wingmen stay out of play past the {career.Mooring.TrapezeHang:0.#} s launch");
    }

    // The whole launch, its film skipped at skipAt, flown on until the last wingman has been out for LaunchWatchSeconds. The captain
    // leaves the trapeze on his own and, with nobody at the controls, may meet the sea later. A wingman still in the bay stays unseen.
    // ⚠ Check the distance, not the survivors alone: a suite spends one engine frame, so two planes that overlap never ram here.
    private static void DropInTurn(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, float skipAt = float.MaxValue)
    {
        var wingmen = career.GangFlight.Wingmen;
        var dropped = new float[wingmen.Count];
        Array.Fill(dropped, -1f);
        dropped[0] = 0f;
        bool unseen = true;
        float nearest = float.MaxValue;
        string pair = "none";
        float t = 0f;
        for (; t < LaunchWatchLimit && (dropped[^1] < 0f || t < dropped[^1] + LaunchWatchSeconds); t += GameClock.FixedDt)
        {
            if (t >= skipAt && captain.Held)
                PastTheLaunch(session);
            StepLive(session);
            for (int i = 0; i < wingmen.Count; i++)
            {
                if (dropped[i] < 0f && wingmen[i].InPlay)
                    dropped[i] = t;
                unseen &= dropped[i] >= 0f || WaitsUnseen(wingmen[i]);
            }

            var flying = wingmen.Append(captain).Where(p => p is { InPlay: true, Held: false }).ToList();
            foreach (var (a, b) in flying.SelectMany((a, i) => flying.Skip(i + 1).Select(b => (a, b))))
            {
                float apart = a.WorldPosition.DistanceTo(b.WorldPosition);
                if (apart < nearest)
                    (nearest, pair) = (apart, $"{a.Name} and {b.Name} at {t:0.0} s");
            }
        }

        string hull = (career.GangClass?.Name ?? SiteCatalogue.PandoraNode) + (skipAt < LaunchWatchLimit ? $", the film skipped at {skipAt:0.#} s" : string.Empty);
        ctx.Check(unseen && dropped.Zip(dropped.Skip(1)).All(p => p.Second - p.First > LaunchGapSeconds),
            $"{hull}: {wingmen.Count} wingmen leave the bay one after another, at {string.Join(", ", dropped.Select(o => $"{o:0.0}"))} s, each unseen until then ({unseen})");
        ctx.Check(!captain.Held && wingmen.All(w => w.InPlay) && nearest > LaunchClearM,
            $"{hull}: {LaunchWatchSeconds:0} s after the last drop {wingmen.Count(w => w.InPlay)} of {wingmen.Count} wingmen fly, the nearest pair, the captain counted, {nearest:0} m apart ({pair})");
    }

    // A far sortie builds no zeppelin of the gang's (a client defence or an assault only its own) and shows no Pandora.
    private static void NoZeppelin(TestContext ctx, GameSession session, CareerDirector career)
    {
        var hulls = session.WorldRuntime?.FindNodes(SiteCatalogue.PandoraNode) ?? Array.Empty<Node3D>();
        bool clientsAlone = career.Hulls.Count == 0 ? session.ZeppelinHulls == null
            : session.ZeppelinHulls is { } held && held.LiveCount == career.Hulls.Count && held.NodeAt(0) == career.Hulls[0].Def.Node;
        ctx.Check(career.Mission.Zeppelin == null && career.GangHull == null && clientsAlone,
            $"the far {career.Contract.Job} (seed {career.Contract.Seed}) has no zeppelin of the gang's (runtime {(session.ZeppelinHulls == null ? "not built" : $"holding {session.ZeppelinHulls.NodeAt(0)}")})");
        ctx.Check((hulls.Count > 0 || session.Spec.World.GeneratedSeed != null) && hulls.All(h => !h.IsVisibleInTree()),
            $"its {hulls.Count} {SiteCatalogue.PandoraNode} node(s) are hidden, none built on a generated world");
    }

    // A copy of world model name dies through its own death sequence, leaving the original
    // standing. A gun's copy adopts its emplacement, which dies with it.
    private static void CopyAndKill(TestContext ctx, TestWorld world, string name, TurretEmplacementRuntime emplacements, bool gun)
    {
        var model = world.Gamez.FindByName(name);
        var original = world.Runtime.Destructibles.All.FirstOrDefault(i => BuiltNode.NameOf(i.Anchor) == name);
        ctx.Check(model != null && world.Gamez.IsPlaced(model) && original != null,
            $"{world.Chapter}'s {name} is placed world content with a damage pool of its own");
        if (model == null || original == null || world.Session.Builder.Scene.BuildSubtree(model) is not { } copy)
        {
            return;
        }

        // The original's pose before, which a mission may already hide; the copy must not move it.
        var before = Pose(original.Anchor);
        copy.Name = name;
        copy.Position = CopyAt;
        world.Session.Root.AddChild(copy);
        var pool = world.Runtime.IndexSpawnedCopy(copy).FirstOrDefault(p => p.Anchor == copy || copy.IsAncestorOf(p.Anchor));
        ctx.Check(pool != null && pool != original && Mathf.IsEqualApprox(pool.MaxHealth, original.MaxHealth),
            $"{name}'s copy registered its own pool at {pool?.MaxHealth ?? 0f:0} HP (the original's is {original.MaxHealth:0})");
        if (pool == null)
        {
            return;
        }

        // Only a gun has an ai.zrd site; a building adopts nothing and leaves the world's count alone.
        int before0 = emplacements.Count;
        var guns = emplacements.Adopt(copy);
        ctx.Check(gun ? guns.Count == 1 && guns[0].Site is { } site && (site == copy || copy.IsAncestorOf(site)) && guns[0].Alive : guns.Count == 0,
            $"{name}'s copy adopted {guns.Count} emplacement(s){(gun ? ", standing on the copy and alive" : "")} ({before0} before, {emplacements.Count} after)");

        var alive = Pose(copy);
        int hits = 0;
        while (pool.Status != DestructibleRegistry.State.Destroyed && hits < 100)
        {
            hits++;
            world.Runtime.DamageAt(pool.Anchor, 5f);
        }

        for (int i = 0; i < 60; i++)
        {
            world.Runtime.Advance(1f / 60f);
        }

        ctx.Check(pool.Status == DestructibleRegistry.State.Destroyed, $"{name}'s copy died after {hits} hits of 5");
        ctx.Check(guns.All(g => !g.Alive), $"{name}'s adopted emplacement died with the copy");
        ctx.Check(original.Status == DestructibleRegistry.State.Healthy && Mathf.IsEqualApprox(original.Health, original.MaxHealth),
            $"{name}'s original stands untouched ({original.Status}, {original.Health:0}/{original.MaxHealth:0} HP)");
        var dead = Pose(copy);
        var after = Pose(original.Anchor);
        bool strict = NamesPose(copy);
        if (strict)
        {
            // A model with healthy and destroyed parts must swap them outright, as Hawaii's do.
            ctx.Check(Shown(dead, "healthy") == 0 && Shown(dead, "destroyed") > 0,
                $"{name}'s copy took its destroyed pose ({Shown(dead, "healthy")} healthy, {Shown(dead, "destroyed")} destroyed nodes shown)");
            ctx.Check(after.SetEquals(before) && Shown(before, "healthy") > 0 && Shown(before, "destroyed") == 0,
                $"{name}'s original keeps its pose ({Shown(after, "healthy")} healthy, {Shown(after, "destroyed")} destroyed nodes shown, {Shown(before, "healthy")} and {Shown(before, "destroyed")} before)");
        }
        else
        {
            ctx.Check(!dead.SetEquals(alive),
                $"{name}'s copy took its destroyed pose ({alive.Count} nodes shown alive, {dead.Count} dead, {dead.Except(alive).Count()} newly shown)");
            ctx.Check(after.SetEquals(before) && before.Count > 0,
                $"{name}'s original keeps its pose ({after.Count} nodes shown, {before.Count} before)");
        }
        ctx.Note($"{name}: copy at {CopyAt} died in {hits} hits of 5 HP ({(strict ? "healthy swapped for destroyed" : "no destroyed part, its shown parts changed")}); the original kept its pose");
    }

    // Engage at will on the patrol's far enemies: the chase outruns the return cylinder and stays on.
    private static void ChaseThroughTheReturnRange(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var wing = career.GangFlight.Gang[1].Aircraft;
        var machine = wing.Pilot!.Machine!;
        var reverts = new List<string>();
        machine.ModeChanged += (from, to, why) =>
        {
            if (to == Flight.Ai.AiMode.Patrol)
            {
                reverts.Add(why);
            }
        };
        career.GangFlight.Order(FlightOrder.EngageAtWill, null);
        int ammo = wing.Weapons.Loadout?.Guns.Sum(g => g.Ammo) ?? 0;
        float farthest = 0f;
        var own = HullParts(session);
        int aimed = 0;
        for (int i = 0; i < (int)(ChaseSeconds / GameClock.FixedDt); i++)
        {
            session._Process(GameClock.FixedDt);
            if (machine.Mode == Flight.Ai.AiMode.Pursue && machine.PursuitAnchor is { } anchor)
            {
                farthest = Math.Max(farthest, wing.WorldPosition.DistanceTo(anchor));
            }

            aimed += wing.Pilot?.Gunner?.Target is { } target && own.Contains(target) ? 1 : 0;
        }

        int fired = ammo - (wing.Weapons.Loadout?.Guns.Sum(g => g.Ammo) ?? 0);
        // The wingman flies Instant Action's actor volumes, so the airframe's own 1200 m is the distance to outrun.
        const float airframeReturnM = 1200f;
        ctx.Check(machine.ReturnRange == InstantActionRuntime.ActorVolumeRadiusM && machine.AttackRange == InstantActionRuntime.ActorVolumeRadiusM,
            $"the wingman flies the actor volumes: return {machine.ReturnRange:0} m, attack {machine.AttackRange:0} m ({InstantActionRuntime.ActorVolumeRadiusM:0} wanted)");
        ctx.Check(farthest > airframeReturnM && fired > 0 && !reverts.Any(r => r.Contains("return range", StringComparison.Ordinal)),
            $"Engage at will chases {farthest:0} m from where the chase began, past the airframe's {airframeReturnM:0} m return range, firing {fired} rounds, with no return-range revert (reverts: {string.Join("; ", reverts)})");
        ctx.Check(own.Count > 0 && aimed == 0, $"through the chase the gunner never held a part of the gang's zeppelin ({own.Count} parts, {aimed} steps on one)");
        float drift = session.ZeppelinHulls?.HullPositionAt(0) is { } at && career.Mission.Zeppelin is { } mooring ? at.DistanceTo(mooring.Position) : float.MaxValue;
        ctx.Check(drift < 5f, $"the zeppelin holds its mooring, {drift:0.0} m off after {ChaseSeconds:0} s");
    }

    // The trapeze drop, a pass through the approach cone before and after the objectives, and the
    // hookup's ending applied to a scratch career.
    private static void HookUpHome(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var trapeze = career.Mooring.Trapeze!;
        var stowed = trapeze.GlobalPosition;
        float hang = career.Mooring.TrapezeHang;
        var hull = session.WorldRuntime!.FindNodes(SiteCatalogue.PandoraNode).First();
        bool drifts = career.Hulls[0].Flown;
        var moored = hull.GlobalPosition;
        ctx.Check(drifts == (session.Spec.World.GeneratedSeed != null), $"the gang's hull {(drifts ? "flies its racetrack" : "holds its seat")} on {session.Spec.World.GeneratedBiome ?? session.Spec.World.Chapter}");
        var guns = Broadside(session.WorldRuntime, hull, career.GangHull!);
        ctx.Check(guns.Count == career.GangHull!.LeftCannons.Count + career.GangHull.RightCannons.Count && guns.All(g => g.Stowed),
            $"no base defence, the gang's broadside stands stowed: {guns.Count(g => g.Stowed)} of {guns.Count} cannons with the gun in and the hatch shut");
        FlyLive(session, hang - 0.5f);
        var door = session.WorldRuntime.FindNodes(LaunchDoor, hull).MaxBy(n => Mathf.Abs(n.Rotation.Z));
        var hook = trapeze.GlobalPosition;
        ctx.Check(hang >= CareerTunes.Default.Sortie.TrapezeHangSeconds && captain.Held && captain.WorldPosition.DistanceTo(hook) < 1f && hook.DistanceTo(stowed) > 1f,
            $"{hang - 0.5f:0.#} s into its {hang:0.#} s hang the captain rides the trapeze {captain.WorldPosition.DistanceTo(hook):0.00} m off it, having moved {hook.DistanceTo(stowed):0.0} m from its first pose");
        ctx.Check(door != null && Mathf.Abs(door.Rotation.Z) > 1.5f,
            $"the hull's {LaunchDoor} stands open at {(door == null ? "missing" : $"{Mathf.RadToDeg(door.Rotation.Z):0} deg")}");
        LaunchFilmed(ctx, session, captain, hull);
        int rounds = session.Projectiles?.CannonRoundsFired ?? -1;
        captain.Weapons.AutoFire = true;
        FlyLive(session, LaunchFireSeconds);
        captain.Weapons.AutoFire = false;
        ctx.Check(rounds >= 0 && session.Projectiles!.CannonRoundsFired == rounds,
            $"the guns held down for {LaunchFireSeconds:0.##} s of the launch fire nothing ({(session.Projectiles?.CannonRoundsFired ?? 0) - rounds} rounds)");
        FlyLive(session, 1f);
        FriendlyFire(ctx, session, captain);
        var wingman = career.GangFlight.Gang[1].Aircraft;
        ctx.Check(!captain.Held && captain.InPlay && captain.WorldPosition.DistanceTo(hook) > 10f && wingman.InPlay,
            $"past its {hang:0.#} s hang the captain has dropped, {captain.WorldPosition.DistanceTo(hook):0} m off the hook at {captain.WorldVelocity.Length():0} m/s, and the wingman flies on at ({wingman.WorldPosition.X:0},{wingman.WorldPosition.Y:0},{wingman.WorldPosition.Z:0})");
        ctx.Check(session.Cutscene is { Playing: false, FilmRowsShown: null } && !captain.Inert,
            $"the drop hands the view back, the letterbox down and the captain in flight (playing {session.Cutscene?.Playing}, inert {captain.Inert})");
        rounds = session.Projectiles!.CannonRoundsFired;
        captain.Weapons.AutoFire = true;
        FlyLive(session, LaunchFireSeconds);
        captain.Weapons.AutoFire = false;
        ctx.Check(session.Projectiles.CannonRoundsFired > rounds,
            $"CONTROL: flying, the same trigger fires {session.Projectiles.CannonRoundsFired - rounds} rounds");

        var landings = session.Landings;
        var row = landings?.Approaches.FirstOrDefault(a => a.Node == ManualApproach && !a.Auto);
        ctx.Check(career.Mooring.HookArmed && landings is { Armed: > 0 } && row != null,
            $"the gang's zeppelin arms its hookup ({landings?.Armed ?? 0} row(s), {ManualApproach} {(row == null ? "missing" : $"starts '{row.Anim}'")})");
        if (row == null || session.WorldRuntime?.FindNodes(row.Node).FirstOrDefault() is not { } cone || session.Cutscene is not { } cutscene)
        {
            return;
        }

        IntoTheCone(captain, cone, row);
        FlyLive(session, 0.5f);
        ctx.Check(!cutscene.Playing && landings!.LastStarted == null && career.Ending == null && !career.HookOpen,
            $"a pass through the cone before the objectives are met starts nothing (playing {cutscene.Playing}, started {landings!.LastStarted ?? "nothing"})");

        SortieEnding? handed = null;
        career.Ended += e => handed = e;
        // The first wave down releases the reserve, which then falls in its turn.
        for (int wave = 0; wave < 2 && career.Ending == null; wave++)
        {
            foreach (var (_, aircraft) in career.Opposition.Enemies.Where(e => e.Aircraft.InPlay))
            {
                aircraft.DebugForceCrash();
            }

            FlyLive(session, GameClock.FixedDt);
        }

        ctx.Check(career.Ending is { PrimaryMet: true } && career.HookOpen && handed == null && HudLines(captain).Contains("MISSION COMPLETED"),
            $"the objectives met show MISSION COMPLETED and open the hookup with the result not yet handed on: {HudLines(captain)}");
        DockMarked(ctx, session, career, captain);
        float speed = session.ZeppelinHulls!.MotionFor(SiteCatalogue.PandoraNode)!.Speed, gone = hull.GlobalPosition.DistanceTo(moored);
        ctx.Check(drifts ? Mathf.Abs(speed - career.Tunes.Sortie.HullDriftSpeed) < 0.1f && gone > 10f : speed == 0f && gone < 1f,
            $"the hull to hook up on moves at {speed:0.0} m/s, {gone:0} m from where it launched the gang");

        // Held in the auto-land sphere, under the manual row's speed band, until the rows arm as the
        // hull's hook comes down. Offered, nothing starts until the auto-land key is pressed.
        var auto = landings.Approaches.FirstOrDefault(a => a.Node == AutoApproach && a.Auto);
        var sphere = auto == null ? null : session.WorldRuntime.FindNodes(auto.Node).FirstOrDefault();
        if (auto == null || sphere == null)
        {
            ctx.Check(false, $"the hull's {AutoApproach} row binds ({auto?.Anim ?? "missing"})");
            return;
        }

        float flown = 0f, started = -1f, offered = -1f;
        bool early = false;
        for (; flown < HookupSeconds && !career.FlownOut; flown += GameClock.FixedDt)
        {
            if (started < 0f && cutscene.Playing)
            {
                started = flown;
            }

            if (started < 0f)
            {
                var nose = -sphere.GlobalTransform.Basis.Z;
                captain.WarpTo(sphere.GlobalTransform * auto.Apex, Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), AutoLandSpeed);
            }

            StepLive(session);
            if (offered < 0f && landings.OffersAutoLandTo(0))
            {
                offered = flown;
                early = landings.LastStarted != null || cutscene.Playing;
                captain.AutoLand = true;
            }
        }

        captain.AutoLand = false;
        ctx.Check(offered >= 0f && !early && started > offered,
            $"in the {AutoApproach} sphere the rows arm and offer the auto-land at {offered:0.0} s with nothing started, and its key starts the hookup at {started:0.0} s");
        ctx.Check(landings.LastStarted == auto.Anim && career.LeavingOnHook && career.FlownOut && handed is { Result.Ferried: false },
            $"the auto-land plays '{landings.LastStarted}' from {started:0.0} s and its mission-complete code ends the sortie on the hook by {flown:0.0} s (on the hook {career.LeavingOnHook}, flown out {career.FlownOut}, ferried {handed?.Result.Ferried})");
        ctx.Check(started >= 0f && flown - started > MinHookupFilm,
            $"the hookup film plays its camera and player scripts for {flown - started:0.0} s, past {MinHookupFilm:0} s, before its code");
        NoMenuBoard(ctx, session, career);
        ctx.Note($"launch hang {hang:0.#} s; hookup film from {started:0.0} s to the fade's end at {flown:0.0} s");
        if (handed == null)
        {
            return;
        }

        var starters = new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Hook Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("Hook Gang", 7, starters, CareerTunes.Default.Paid());
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var outcome = state.CompleteSortie(handed.Result);
        ctx.Check(outcome.Ferry == 0 && outcome.Fee > 0 && state.Ledger.Entries.All(e => e.Category != LedgerCategory.Ferry),
            $"the career's debrief pays {outcome.Paid} and charges no ferry fee ({outcome.Ferry})");
    }

    // A save's class flown in a --career-seed= launch: the spec carries it as the menu's flight check does.
    private static Func<SessionSpec, SessionSpec> OnClass(string cls) =>
        spec =>
        {
            var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
            return seated.WithCareerSortie(seated.World.CareerSortie!.Value with { ZeppelinClass = cls, ZeppelinName = GangShip });
        };

    // A save's class moors in the Pandora's place, under the gang's node at the record's seat and in the gang's colours.
    // Every pool and gun is on the player's team, its trapeze is deployed with the hookup armed, and no Pandora shows.
    private static void ClassMoored(TestContext ctx, GameSession session, CareerDirector career)
    {
        var cls = career.GangClass!;
        string node = CareerDirector.GangNodePrefix + cls.Name;
        var hulls = session.ZeppelinHulls;
        var host = session.WorldRuntime?.FindNodes(node).FirstOrDefault();
        var pandoras = session.WorldRuntime?.FindNodes(SiteCatalogue.PandoraNode) ?? Array.Empty<Node3D>();
        float off = hulls?.HullPositionAt(0) is { } at && career.Mission.Zeppelin is { } mooring ? at.DistanceTo(mooring.Position) : float.MaxValue;
        ctx.Check(career.GangHull?.Node == node && hulls?.LiveCount == career.Hulls.Count && hulls.NodeAt(0) == node && host != null && host.IsVisibleInTree()
                && off < 1f && pandoras.All(p => !p.IsVisibleInTree()) && CargoHull.Livery(CargoHull.Gang, HangarPaintTables.Default) != null,
            $"the save's {cls.Name} moors as {career.GangHull?.Node} ({hulls?.LiveCount ?? 0} hull(s), the first {hulls?.NodeAt(0)}), shown {host?.IsVisibleInTree()} {off:0.0} m off the mooring in the gang's colours, {pandoras.Count(p => p.IsVisibleInTree())} Pandora shown");
        var parts = new List<HullPart>();
        hulls?.CollectHullParts(0, parts);
        var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var guns = parts.Select(p => p.Source).OfType<TurretController>().ToList();
        ctx.Check(pools.Count > 0 && pools.All(p => p.Team == AimAssist.PlayerTeam) && guns.All(g => g.Team == AimAssist.PlayerTeam),
            $"the {cls.Name}: {pools.Count} damage pools and {guns.Count} guns, all on the player's team {AimAssist.PlayerTeam}");
        var hooks = career.Mooring.Hooks;
        var trapeze = hooks?.All.FirstOrDefault(h => h.Kind == "trapeze");
        ctx.Check(trapeze != null && hooks!.Ready(trapeze) && career.Mooring.HookArmed && career.Mooring.DockHook == trapeze.Point && session.Landings == null,
            $"the {cls.Name}'s trapeze stands deployed ({(trapeze == null ? "none" : $"ready {hooks!.Ready(trapeze)}")}) and arms the hookup on its own approach ({career.Mooring.HookArmed}), no landing row bound");
    }

    // The launch on a class hull's trapeze and the hookup home on its approach. The captain hangs with no film and drops
    // after the hang, and the trapeze stows. Once the objectives are met, it swings out for the hookup and takes the captain on its approach.
    // That ends the sortie on the hook with no ferry. The hull and the hanging captain are photographed for the user.
    private static void HookUpOnClass(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var hooks = career.Mooring.Hooks;
        var hook = hooks?.All.FirstOrDefault(h => h.Kind == "trapeze");
        if (hooks == null || hook == null || career.Mooring.Trapeze is not { } trapeze || session.WorldRuntime?.FindNodes(career.GangHull!.Node).FirstOrDefault() is not { } host)
        {
            ctx.Check(false, $"the {career.GangClass?.Name}'s hull stands with a trapeze");
            return;
        }

        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-hookup");
        System.IO.Directory.CreateDirectory(dir);
        var forward = -host.GlobalBasis.Z.Normalized();
        var side = host.GlobalBasis.X.Normalized();
        float length = career.GangClass!.LengthM;
        Shoot(ctx, session, System.IO.Path.Combine(dir, career.GangClass.Name + "-moored.png"),
            Transform3D.Identity.Translated(host.GlobalPosition + (side * length * 1.1f) + (forward * length * 0.3f) + (Vector3.Up * length * 0.15f)).LookingAt(host.GlobalPosition, Vector3.Up));
        Shoot(ctx, session, System.IO.Path.Combine(dir, career.GangClass.Name + "-launch.png"),
            Transform3D.Identity.Translated(trapeze.GlobalPosition + (side * 35f) - (forward * 25f) - (Vector3.Up * 8f)).LookingAt(trapeze.GlobalPosition, Vector3.Up));

        float hang = career.Mooring.TrapezeHang;
        ctx.Check(captain.Held && session.Cutscene is not { Playing: true } && Mathf.IsEqualApprox(hang - ZeppelinHooks.DropSeconds, CareerTunes.Default.Sortie.TrapezeHangSeconds),
            $"the captain hangs on the deployed trapeze with no film (playing {session.Cutscene?.Playing}), for the tunes' {hang:0.#} s");
        static Vector3 Level(Vector3 v) => new Vector3(v.X, 0f, v.Z).Normalized();
        var heading = Level(-hooks.Hung(hook).Basis.Z);
        FlyLive(session, hang + 1f);
        float along = Level(captain.WorldVelocity).Dot(heading);
        ctx.Check(!captain.Held && captain.InPlay && captain.WorldPosition.DistanceTo(trapeze.GlobalPosition) > 10f && along > 0.95f,
            $"past its hang the captain has dropped, {captain.WorldPosition.DistanceTo(trapeze.GlobalPosition):0} m off the trapeze at {captain.WorldVelocity.Length():0} m/s, flying along the hook's heading (cos {along:0.00})");

        // The launch done, the trapeze stows. The suite steps the hull's animations, which the engine's own frames step in play.
        var animations = ModelAnimations.Of(host);
        for (float t = 0f; t < hooks.LengthOf(hook) + 0.1f; t += GameClock.FixedDt)
            animations?.Step(GameClock.FixedDt);
        float stowedOff = animations?.Off(hook.Animation!) ?? float.MaxValue;
        ctx.Check(!hooks.Ready(hook) && stowedOff < 0.01f, $"the launch done, the trapeze stows ({stowedOff:0.000} off its stowed pose)");

        WarpOnApproach(captain, hooks.Frame(hook));
        FlyLive(session, 0.5f);
        ctx.Check(career.Mooring.HookedOn == null && career.Ending == null && !career.HookOpen,
            $"on the trapeze's approach before the objectives are met nothing hooks on ({career.Mooring.HookedOn?.Name ?? "nobody"}, ending {career.Ending})");

        SortieEnding? handed = null;
        career.Ended += e => handed = e;
        for (int wave = 0; wave < 2 && career.Ending == null; wave++)
        {
            foreach (var (_, aircraft) in career.Opposition.Enemies.Where(e => e.Aircraft.InPlay))
            {
                aircraft.DebugForceCrash();
            }

            FlyLive(session, GameClock.FixedDt);
        }

        ctx.Check(career.Ending is { PrimaryMet: true } && career.HookOpen && handed == null,
            $"the objectives met open the hookup with the result not yet handed on ({career.Ending})");
        DockNamed(ctx, career, captain);

        // The open hookup swings the stowed trapeze out with the captain far off its approach, and keeps it out.
        bool stowedAtOpen = !hooks.Ready(hook);
        float swing = -1f;
        bool outAll = true;
        for (float t = 0f; t < hooks.LengthOf(hook) + 5f; t += GameClock.FixedDt)
        {
            captain.WarpTo(host.GlobalPosition + (Vector3.Up * 2000f), 0f, 60f);
            StepLive(session);
            animations?.Step(GameClock.FixedDt);
            if (swing < 0f && hooks.Ready(hook))
                swing = t;
            else if (swing >= 0f)
                outAll &= hooks.Ready(hook);
        }

        ctx.Check(stowedAtOpen && swing >= 0f && outAll && career.Mooring.HookedOn == null,
            $"the stowed trapeze ({stowedAtOpen}) swings out over {swing:0.0} s as the hookup opens with the captain 2000 m above the hull and stands out (throughout {outAll}), nothing hooked");
        float hooked = 0f;
        for (; hooked < 5f && career.Mooring.HookedOn == null; hooked += GameClock.FixedDt)
        {
            WarpOnApproach(captain, hooks.Frame(hook));
            StepLive(session);
            ModelAnimations.Of(host)?.Step(GameClock.FixedDt);
        }

        var at = hooks.Hung(hook).Origin;
        ctx.Check(career.Mooring.HookedOn == captain && captain.Held && captain.WorldPosition.DistanceTo(at) < 1f && career.LeavingOnHook,
            $"on the boarding approach the captain hooks on after {hooked:0.0} s and hangs {captain.WorldPosition.DistanceTo(at):0.00} m off where a plane hangs (leaving on the hook {career.LeavingOnHook})");
        float flown = 0f;
        for (; flown < HookupSeconds && !career.FlownOut; flown += GameClock.FixedDt)
        {
            StepLive(session);
        }

        ctx.Check(career.FlownOut && handed is { Result.Ferried: false } && captain.Held && captain.WorldPosition.DistanceTo(at) < 1f,
            $"the sortie ends on the hook by {flown:0.0} s with the captain still hung there (flown out {career.FlownOut}, ferried {handed?.Result.Ferried})");
    }

    // The gang flies the pictures its save brought. The captain's and the wingman's planes share one texture, and the hull's own
    // stands in place of its livery's.
    private static void OwnDecalsWorn(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, byte[] plane, byte[] logo)
    {
        var wingman = career.GangFlight.Gang.Skip(1).Select(g => g.Aircraft).FirstOrDefault();
        var mine = OwnTextures(captain.PlaneModel, plane);
        var theirs = OwnTextures(wingman?.PlaneModel, plane);
        ctx.Check(mine.Count == 1 && theirs.Count == 1 && ReferenceEquals(mine[0], theirs[0]) && captain.Presentation.Scheme?.CustomDecals?[0] == wingman?.Presentation.Scheme?.CustomDecals?[2],
            $"the captain's plane and the wingman's paint the one picture off one texture ({mine.Count} and {theirs.Count} texture(s))");

        // The panel's mesh is mirrored top to bottom, so its picture stands flipped in it.
        var expected = PictureOf(logo);
        expected.FlipY();
        var (pictures, panels) = LogoShown(session, career);
        ctx.Check(panels > 0 && pictures.Count == 1 && Near(pictures[0], expected),
            $"the {career.GangClass?.Name} shows the gang's own logo on {panels} panel(s) ({pictures.Count} picture(s))");
        if (session.WorldRuntime?.FindNodes(career.GangHull?.Node ?? string.Empty).FirstOrDefault() is Node3D hull && LogoPanels(hull).MaxBy(p => p.GetAabb().GetLongestAxisSize()) is { } panel)
        {
            var box = panel.GlobalTransform * panel.GetAabb();
            var at = box.GetCenter();
            var side = hull.GlobalBasis.X.Normalized();
            var off = side.Dot(at - hull.GlobalPosition) < 0f ? -side : side;
            foreach (float range in new[] { 30f, 300f })
            {
                Shoot(ctx, session, System.IO.Path.Combine(ctx.ScratchDir, "career-decals", FormattableString.Invariant($"{career.GangClass!.Name}-{range:0}m.png")),
                    Transform3D.Identity.Translated(at + (off * range)).LookingAt(at, Vector3.Up));
            }
        }

        // The plane as flown, then as the wreck it falls as.
        var nose = captain.NoseDirection;
        Shoot(ctx, session, System.IO.Path.Combine(ctx.ScratchDir, "career-decals", career.GangClass?.Name + "-plane.png"),
            Transform3D.Identity.Translated(captain.WorldPosition + (nose * 5f) + (nose.Cross(Vector3.Up).Normalized() * 8f) + (Vector3.Up * 1.5f)).LookingAt(captain.WorldPosition + (nose * 2f), Vector3.Up));
        captain.DebugForceCrash(captain.PlayerIndex);
        ctx.Check(OwnTextures(captain.PlaneModel, plane).Count == 1, $"the captain's plane shot down still wears its picture");
    }

    private static List<MeshInstance3D> LogoPanels(Node3D hull) => hull.FindChildren("logo*", nameof(Node3D), true, false).OfType<Node3D>().Where(n => n.IsVisibleInTree())
        .SelectMany(n => n.FindChildren("*", nameof(MeshInstance3D), true, false).Append(n)).OfType<MeshInstance3D>().Distinct().ToList();

    private static List<Texture2D> Textures(IEnumerable<MeshInstance3D> meshes) => meshes
        .SelectMany(m => Enumerable.Range(0, m.Mesh?.GetSurfaceCount() ?? 0).Select(i => m.GetActiveMaterial(i))).OfType<ShaderMaterial>()
        .Select(m => m.GetShaderParameter("albedo_tex").As<Texture2D>()).OfType<Texture2D>().Distinct().ToList();

    // A base defence from a save on a class with a broadside. The defended hull is the class's, with its broadside engaged
    // and its gas bags at the cells' hp. Moored checked the hull at the mooring; it is photographed there for the user.
    private static void DefendOnClass(TestContext ctx, GameSession session, CareerDirector career, CareerDefenceSpec defence)
    {
        var def = career.GangHull;
        var hulls = session.ZeppelinHulls;
        var broadside = def == null ? null : hulls?.BroadsideOf(def.Node);
        var parts = new List<HullPart>();
        hulls?.CollectHullParts(0, parts);
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var guns = parts.Select(p => p.Source).OfType<TurretController>().ToList();
        float hp = (def?.Gasbags.FirstOrDefault().Hp ?? 0f) * (float)defence.GasCellsHullFactor;
        ctx.Check(career.Defence && career.GangClass != null && def?.Node == CareerDirector.GangNodePrefix + career.GangClass.Name && broadside is { CannonsEngaged: false }
                && guns.Count == career.GangClass.Turrets.Count && guns.All(g => g.Activated && g.Team == AimAssist.PlayerTeam)
                && bags.Count == career.GangClass.GasBags && bags.All(b => Mathf.IsEqualApprox(b.MaxHealth, hp)),
            $"the base defence defends the save's {career.GangClass?.Name} ({def?.Node}), its {guns.Count(g => g.Activated)} of {guns.Count} turrets awake and its broadside engaged {broadside?.CannonsEngaged}, {bags.Count} gas bags at the cells' {hp:0} hp");
        var painted = session.WorldRuntime?.FindNodes(def?.Node ?? string.Empty).FirstOrDefault();
        string? owner = painted?.GetMeta(CargoHull.OwnerMeta, string.Empty).AsString();
        ctx.Check(owner == DefenceLivery && CargoHull.Livery(CargoHull.Wearing(owner), HangarPaintTables.Default) != null,
            $"the {career.GangClass?.Name} stands painted in the save's {DefenceLivery} livery (painted as '{owner}')");
        if (painted is { } host)
        {
            var side = host.GlobalBasis.X.Normalized();
            float length = career.GangClass!.LengthM;
            Shoot(ctx, session, System.IO.Path.Combine(ctx.ScratchDir, "career-defence", career.GangClass.Name + "-moored.png"),
                Transform3D.Identity.Translated(host.GlobalPosition + (side * length * 1.1f) + (Vector3.Up * length * 0.15f)).LookingAt(host.GlobalPosition, Vector3.Up));
        }
    }

    // One photograph for the user, saved to png; a process that draws nothing leaves a note.
    private static void Shoot(TestContext ctx, GameSession session, string png, Transform3D eye)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
        if (Photograph(ctx, session, eye, 50f) is { } shot)
        {
            shot.SavePng(png);
            ctx.Note($"photographed: {png}");
        }
        else
        {
            ctx.Note($"{png}: no image, the process draws nothing");
        }
    }

    // The launch plays as a film. The scripted episode holds the view with the letterbox up and every
    // pane on camera1, which flies its own script under the hull. The captain is out of flight, its
    // docking hook out.
    private static void LaunchFilmed(TestContext ctx, GameSession session, FlightController captain, Node3D hull)
    {
        var cutscene = session.Cutscene;
        var camera = session.WorldRuntime?.FindNodes(CutsceneController.CameraNode).FirstOrDefault();
        var eye = session.SeatRigs[0].Camera;
        ctx.Check(cutscene is { Playing: true, Skippable: true, Anim: Mooring.LaunchFilm, FilmRowsShown: not null } && camera != null && hull.IsAncestorOf(camera)
                && eye.GlobalPosition.DistanceTo(camera.GlobalPosition) < 0.01f && captain.Inert,
            $"the launch is a skippable film (playing {cutscene?.Playing} '{cutscene?.Anim}', skippable {cutscene?.Skippable}, letterbox rows {cutscene?.FilmRowsShown}), camera1 under the hull {camera != null && hull.IsAncestorOf(camera)} with the pane {(camera == null ? -1f : eye.GlobalPosition.DistanceTo(camera.GlobalPosition)):0.00} m off it, the captain out of flight {captain.Inert}");
        var hook = DockingHook(captain);
        ctx.Check(hook != null && hook.IsVisibleInTree(),
            $"the captain's aircraft is drawn on the trapeze with its docking hook {hook?.Name.ToString() ?? "(none found)"} out, as the hookup shows it (airframe drawn {captain.PlaneModel?.IsVisibleInTree()})");
    }

    // #431: the crane's docking is C4/M03's film, letterboxed with no skip and camera1 on cghookupcam1 under the
    // transport. The captain is out of flight with its docking hook out. Photographed through the film's eye.
    private static float DockingFilmed(TestContext ctx, GameSession session, FlightController captain, Node3D hull, string shot)
    {
        var cutscene = session.Cutscene;
        var camera = session.WorldRuntime?.FindNodes(CutsceneController.CameraNode).FirstOrDefault();
        var eye = session.SeatRigs[0].Camera;
        ctx.Check(cutscene is { Playing: true, Skippable: false, Anim: Site.DockingFilm, FilmRowsShown: not null } && camera != null && hull.IsAncestorOf(camera)
                && eye.GlobalPosition.DistanceTo(camera.GlobalPosition) < 0.01f && captain.Inert,
            $"the docking is an unskippable film (playing {cutscene?.Playing} '{cutscene?.Anim}', skippable {cutscene?.Skippable}, letterbox rows {cutscene?.FilmRowsShown}), camera1 under the hull {camera != null && hull.IsAncestorOf(camera)} with the pane {(camera == null ? -1f : eye.GlobalPosition.DistanceTo(camera.GlobalPosition)):0.00} m off it, the captain out of flight {captain.Inert}");
        var hook = DockingHook(captain);
        float atStart = hook == null ? 0f : HookReach(hook);

        // ⚠ Read once the extend has run, never at its start: its arms scale out from 1 s. Until then a
        // retract the docking stopped holds them collapsed by its RESET_STATE.
        FlyLive(session, HookExtendSeconds);
        ctx.Note($"the hook's arm scale {atStart:0.00} as the docking starts, {(hook == null ? 0f : HookReach(hook)):0.00} {HookExtendSeconds:0} s in");
        ctx.Check(hook != null && hook.IsVisibleInTree() && HookReach(hook) > 1f,
            $"the captain's docking hook {hook?.Name.ToString() ?? "(none found)"} is out on the crane (shown {hook?.IsVisibleInTree()}, arm scale {(hook == null ? 0f : HookReach(hook)):0.00})");
        if (Photograph(ctx, session, eye.GlobalTransform, eye.Fov) is { } image)
        {
            string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid", shot + ".png");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
            image.SavePng(png);
            ctx.Note($"the docking film's shot: {png}");
        }

        return hook == null ? 0f : HookReach(hook);
    }

    // #431: the film let go, the view is the captain's again and the hook retracted (player_retract_hook).
    // A retract leaves its group active and collapses the arms, so the arms' scale is what reads.
    private static void DockingEnded(TestContext ctx, GameSession session, FlightController captain, float reach)
    {
        FlyLive(session, 3f);
        var hook = DockingHook(captain);
        ctx.Check(session.Cutscene is not { Playing: true } && hook != null && HookReach(hook) < reach - 0.5f,
            $"after the release the film is over ({session.Cutscene?.Playing}) and the captain's docking hook {hook?.Name.ToString() ?? "(none found)"} is retracted (arm scale {(hook == null ? 0f : HookReach(hook)):0.00}, {reach:0.00} on the crane)");
    }

    // How far a hook group's arms reach out: each arm node's smallest scale axis, 0 for a collapsed arm, summed.
    private static float HookReach(Node3D hook) =>
        hook.FindChildren("*arm*", "Node3D", true, false).OfType<Node3D>().Sum(arm => Mathf.Min(Mathf.Min(arm.Scale.X, arm.Scale.Y), arm.Scale.Z));

    // The flown airframe's docking-hook group, the `<x>_hook` node its extend definition activates.
    private static Node3D? DockingHook(FlightController plane)
    {
        Node3D? Find(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is Node3D n && n.Name.ToString().EndsWith("_hook", StringComparison.OrdinalIgnoreCase))
                {
                    return n;
                }

                if (Find(child) is { } deeper)
                {
                    return deeper;
                }
            }

            return null;
        }

        return Find(plane);
    }

    // A gang that named its ship reads that name on the docking hook's marker. A launch with no career reads the Pandora's own label.
    private static void DockNamed(TestContext ctx, CareerDirector career, FlightController captain)
    {
        string name = career.GangClass != null ? GangShip + " Docking Hook" : ctx.Data.Messages.Get("MSG_OBJ_KLONDIKEHOOK");
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        string? marked = feed.Select(c => c.Source).OfType<ObjectiveSite>().FirstOrDefault(s => s.Node == Mooring.DockSite)?.Side?.Name;
        string line = career.GangClass != null ? "HOOK UP ON THE NIGHT HERON" : "HOOK UP ON THE ZEPPELIN";
        ctx.Check(marked == name && HudLines(captain).Contains(line, StringComparison.Ordinal), $"the way home is marked '{marked}' for '{name}', and the radio says {line}: {HudLines(captain)}");
    }

    // The way home marks the hull's docking hook for the captain, on the player's team. The
    // captain keeps every control, the auto-land key among them.
    private static void DockMarked(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var hook = session.WorldRuntime!.FindNodes(SiteCatalogue.TrapezeNode, session.WorldRuntime.FindNodes(career.GangHull!.Node).First()).First();
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        var dock = feed.FirstOrDefault(c => c.Source is ObjectiveSite { Node: Mooring.DockSite });
        DockNamed(ctx, career, captain);

        // The frame's targeting pass, which a suite's session step does not reach, then the director's pick.
        captain._Process(GameClock.FixedDt);
        StepLive(session);
        captain._Process(GameClock.FixedDt);
        ctx.Check(dock.Source is ObjectiveSite site && site.Position.DistanceTo(hook.GlobalPosition) < 1f && dock.Team == AimAssist.PlayerTeam
                && captain.Targeting.Selection?.Current?.Source == site,
            $"the way home marks the docking hook for the captain ({(dock.Source is ObjectiveSite s ? Log.Format($"{s.Position.DistanceTo(hook.GlobalPosition):0.0} m off it, team {dock.Team}") : "no marker")}, selected {captain.Targeting.Selection?.Current?.Name ?? "nothing"})");
        ctx.Check(captain.ControlHold == FlightControlHold.None,
            $"flying home the captain keeps every control, so the auto-land key reaches the hookup (hold {captain.ControlHold})");
    }

    // zeppelin-travel decision 26 on the gate the session's round pool asks for every struck body. A gang round is
    // refused on every pool of the hull, an enemy's passes but for the gasbag rule. The live round's
    // path through that gate is zeppelin-damage's, since one suite frame leaves the moved hull's
    // colliders at its built pose.
    private static void FriendlyFire(TestContext ctx, GameSession session, FlightController captain, string node = SiteCatalogue.PandoraNode, int index = 0)
    {
        var runtime = session.WorldRuntime!;
        var hull = runtime.FindNodes(node).First();
        var weapons = WeaponDefs.Load(ctx.Zrdr, null).All;
        var torpedo = weapons.FirstOrDefault(w => w.DamagesZeppelin && w.HealthDamage is > 0f);
        var gun = weapons.FirstOrDefault(w => w.IsGun && !w.DamagesZeppelin && w.HealthDamage is > 0f);
        var pools = runtime.Destructibles.All.Where(i => i.Anchor == hull || hull.IsAncestorOf(i.Anchor)).ToList();
        if (session.Projectiles?.WorldDamageGate is not { } gate || torpedo == null || gun == null || pools.Count == 0)
        {
            ctx.Check(false, $"the friendly-fire check finds the round pool's gate, a torpedo, a gun and the hull's pools ({pools.Count})");
            return;
        }

        int team = captain.Team;
        var parts = new List<HullPart>();
        session.ZeppelinHulls?.CollectHullParts(index, parts);
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        ctx.Check(pools.All(p => !gate(p.DamageNode, torpedo, team) && !gate(p.DamageNode, gun, team)),
            $"the captain's team {team} rounds, {torpedo.Id} and {gun.Id}, are refused on all {pools.Count} of {node}'s pools");
        ctx.Check(pools.All(p => gate(p.DamageNode, torpedo, InstantActionRuntime.EnemyTeam)) && bags.Count > 0
                && pools.Except(bags).All(p => gate(p.DamageNode, gun, InstantActionRuntime.EnemyTeam)),
            $"an enemy's {torpedo.Id} passes on all {pools.Count}, its {gun.Id} on the {pools.Count - bags.Count} that are no gasbag");
    }

    // Two moments of the launch and two of the hookup film, each from an eye of its own, then the montage.
    private static void PhotographHangar(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var runtime = session.WorldRuntime!;
        var hull = runtime.FindNodes(SiteCatalogue.PandoraNode).First();
        var side = hull.GlobalTransform.Basis.X.Normalized();
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-hangar");
        System.IO.Directory.CreateDirectory(dir);
        var images = new List<Image>();
        void Shoot(string name, Transform3D eye, float fov = 60f)
        {
            if (Photograph(ctx, session, eye, fov) is { } image)
            {
                image.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                images.Add(image);
            }
            else
            {
                ctx.Note($"{name}: no image, the process draws nothing");
            }
        }

        Transform3D Looking(Vector3 eye, Vector3 at) => Transform3D.Identity.Translated(eye).LookingAt(at, Vector3.Up);

        var lamps = runtime.LightSnapshot().Where(l => l.Name.StartsWith("pzlite", StringComparison.Ordinal)).ToList();
        ctx.Check(lamps.Count == 4 && lamps.All(l => l.Active),
            $"the launch lights the hangar's four lamps, as the hookup film does ({string.Join(", ", lamps.Select(l => $"{l.Name} {(l.Active ? "on" : "off")}"))})");

        // The hull whole and stowed, from abeam.
        var centre = hull.GlobalPosition;
        Shoot("hull-whole", Looking(centre + (side * 320f) + (Vector3.Up * 40f), centre));

        // CM01's launch moments, each through the pane's camera (the film's, letterboxed) and from
        // beside the hull; under the doors also close up on the hook.
        var trapeze = career.Mooring.Trapeze!;
        var start = trapeze.Transform;
        float flown = 0f;
        foreach (float at in LaunchShotsAt)
        {
            FlyLive(session, at - flown);
            flown = at;
            var chase = session.SeatRigs[0].Camera;
            Shoot($"launch-{at:00.0}-film", chase.GlobalTransform, chase.Fov);
            var ride = trapeze.GlobalPosition;
            Shoot($"launch-{at:00.0}-side", Looking(ride + (side * 45f) + (Vector3.Down * 12f), ride + (Vector3.Up * 6f)));
            if (at == HookShotAt)
            {
                Shoot($"launch-{at:00.0}-hook", Looking(ride + (side * 9f) + (Vector3.Down * 2f), ride));
            }
        }

        FlyLive(session, career.Mooring.TrapezeHang + 0.5f - flown);
        ctx.Check(!captain.Held && captain.InPlay, $"the captain dropped after the {career.Mooring.TrapezeHang:0.##} s launch, flying at {captain.WorldVelocity.Length():0} m/s");

        // The relaunch's path: a second launch on the same sortie replays from the first frame.
        bool hung = career.Mooring.HangOnTrapeze(captain);
        ctx.Check(hung && captain.Held && trapeze.Transform.IsEqualApprox(start) && captain.WorldPosition.DistanceTo(trapeze.GlobalPosition) < 1f,
            $"a second launch starts the trapeze at its first pose again ({trapeze.Transform.Origin.DistanceTo(start.Origin):0.000} m off) with the captain held on it");
        FlyLive(session, career.Mooring.TrapezeHang + 0.5f);
        ctx.Check(!captain.Held && captain.InPlay, $"and drops it again after {career.Mooring.TrapezeHang:0.##} s");

        var row = session.Landings?.Approaches.FirstOrDefault(a => a.Node == ManualApproach && !a.Auto);
        if (row == null || runtime.FindNodes(row.Node).FirstOrDefault() is not { } cone || session.Cutscene is not { } cutscene)
        {
            ctx.Check(false, $"the hookup row and the cutscene host stand (row {row?.Anim ?? "missing"})");
            return;
        }

        // The first wave down releases the reserve, which then falls in its turn.
        for (int wave = 0; wave < 2 && career.Ending == null; wave++)
        {
            foreach (var (_, aircraft) in career.Opposition.Enemies.Where(e => e.Aircraft.InPlay))
            {
                aircraft.DebugForceCrash();
            }

            FlyLive(session, GameClock.FixedDt);
        }

        for (float t = 0f; t < HookupSeconds && !cutscene.Playing; t += GameClock.FixedDt)
        {
            IntoTheCone(captain, cone, row);
            StepLive(session);
        }

        ctx.Check(cutscene.Playing, $"the hookup film plays (HookOpen {career.HookOpen})");
        FlyLive(session, FilmShotAt);
        var rig = session.SeatRigs[0].Camera;
        Shoot("hookup-film", rig.GlobalTransform, rig.Fov);
        var hook = runtime.FindNodes(SiteCatalogue.TrapezeNode, hull).First().GlobalPosition;
        ctx.Note($"{FilmShotAt:0} s into the film the captain's aircraft stands {captain.WorldPosition.DistanceTo(hook):0.0} m from the hook, visible {captain.IsVisibleInTree()}, inert {captain.Inert}");
        Shoot("hookup-outside", Looking(hook + (side * 60f) + (Vector3.Down * 20f), hook));
        Shoot("hookup-close", Looking(hook + (side * 25f) + (Vector3.Down * 6f), hook));
        if (images.Count > 0)
        {
            string montage = System.IO.Path.Combine(dir, "montage.png");
            Grid(images, 2).SavePng(montage);
            ctx.Note($"montage {montage}");
        }
    }

    // One frame of the session's world from eye, rendered into a view of its own.
    private static Image? Photograph(TestContext ctx, GameSession session, Transform3D eye, float fov)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(ShotWidth, ShotHeight),
            World3D = session.GetViewport().FindWorld3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        var seat = session.SeatRigs[0].Camera;
        var camera = new Camera3D { Fov = fov, Far = 20000f, Current = true, Environment = seat.Environment, CullMask = seat.CullMask };
        view.AddChild(camera);
        ctx.Host.AddChild(view);
        try
        {
            camera.MakeCurrent();
            camera.GlobalTransform = eye;
            Settle(session.GetViewport());
            Settle(view);
            view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            RenderingServer.ForceDraw();
            RenderingServer.ForceDraw();
            var image = view.GetTexture()?.GetImage();
            return image == null || image.IsEmpty() ? null : image;
        }
        finally
        {
            view.Free();
        }
    }

    private static Image Grid(IReadOnlyList<Image> tiles, int columns)
    {
        int rows = (tiles.Count + columns - 1) / columns;
        var grid = Image.CreateEmpty(ShotWidth * columns, ShotHeight * rows, false, Image.Format.Rgb8);
        for (int i = 0; i < tiles.Count; i++)
        {
            var tile = (Image)tiles[i].Duplicate();
            tile.Convert(Image.Format.Rgb8);
            grid.BlitRect(tile, new Rect2I(0, 0, ShotWidth, ShotHeight), new Vector2I(i % columns * ShotWidth, i / columns * ShotHeight));
        }

        return grid;
    }

    // The captain flying the approach node's heading at a speed inside the manual row's band. It sits
    // halfway down the cone's axis, a quarter radius into the half the row keeps.
    private static void IntoTheCone(FlightController captain, Node3D cone, LandingApproach row)
    {
        var local = row.Apex.Lerp(row.BaseCentre, 0.5f) + (row.HalfNormal * row.Radius * 0.25f);
        var nose = -cone.GlobalTransform.Basis.Z;
        captain.WarpTo(cone.GlobalTransform * local, Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), ApproachSpeed);
    }

    // The session flown for seconds of fixed steps, as --det's parent-driven clock steps it.
    private static void Fly(GameSession session, float seconds)
    {
        for (float t = 0f; t < seconds; t += GameClock.FixedDt)
        {
            session._Process(GameClock.FixedDt);
        }
    }

    // Fly with the world's films running. A suite spends one engine frame, so the animation runtime
    // and the cutscene host, which tick on frames, are stepped here beside the session.
    private static void FlyLive(GameSession session, float seconds)
    {
        for (float t = 0f; t < seconds; t += GameClock.FixedDt)
        {
            StepLive(session);
        }
    }

    private static void StepLive(GameSession session)
    {
        session._Process(GameClock.FixedDt);
        session.WorldRuntime?.Advance(GameClock.FixedDt);
        session.Cutscene?.Tick();
    }

    // Every part of the gang's zeppelin a gunner could hold, empty without one.
    private static HashSet<object> HullParts(GameSession session)
    {
        var parts = new List<HullPart>();
        session.ZeppelinHulls?.CollectHullParts(0, parts);
        return parts.Select(p => p.Source).ToHashSet();
    }

    // Attack my target on a supply dump: the wingman flies the approach and its dives through to the kill.
    private static void StrikeTheOrderedDump(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        // The launch flown out first. A starting pilot's dives after its first pass are chaotic, so the
        // strike seats a top one (SeatTopWingman).
        Fly(session, career.Mooring.TrapezeHang + 0.5f);
        var dumps = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        var listed = new AimCandidateSet();
        listed.AddMissionStructures(session.WorldRuntime!.Destructibles);
        ctx.Check(dumps.Count > 0 && dumps.All(t => t.Pool is { Team: InstantActionRuntime.EnemyTeam } pool && listed.Structures.Any(s => s.Source == pool)),
            $"every supply dump stands on the enemy team in the AI's structure list ({dumps.Count(t => t.Pool?.Team == InstantActionRuntime.EnemyTeam)} of {dumps.Count})");
        foreach (var (_, aircraft) in career.Opposition.Enemies)
        {
            aircraft.DebugForceCrash();
        }

        var wing = career.GangFlight.Gang[1].Aircraft;
        var gunner = wing.Pilot!.Gunner!;
        var dump = dumps[0].Pool!;
        captain.Held = true;
        captain.PlaceHeld(dump.Centre + new Vector3(600f, 500f, 0f), dump.Centre);
        float start = wing.WorldPosition.DistanceTo(dump.Centre);
        float obeyed = CareerTunes.Default.Sortie.OrderDelay(CareerSorties.SkillsOf(career.GangFlight.Gang[1].Seat.Pilot!, CareerTunes.Default).Talker!.Value) + 0.1f;
        // The gunner ranked this dump itself before the order, as Engage at will can leave it.
        gunner.TakeTarget(dump, default, GameClock.Current?.Time ?? 0.0);
        career.GangFlight.Order(FlightOrder.AttackMyTarget, dump);
        float flown = 0f;
        string? dropped = null;
        bool ranked = false;
        for (; flown < StrikeSeconds && dump.Status != DestructibleRegistry.State.Destroyed; flown += GameClock.FixedDt)
        {
            session._Process(GameClock.FixedDt);
            // Inside the order's delay the wingman's actor volumes keep its own rank on the dump.
            ranked |= flown >= obeyed && ReferenceEquals(gunner.Target, dump) && gunner.TargetRankFor != null;
            // The step that kills the dump also lets the gunner rank the next one.
            if (dropped == null && flown >= obeyed && !ReferenceEquals(gunner.Target, dump) && dump.Status != DestructibleRegistry.State.Destroyed)
            {
                dropped = FormattableString.Invariant($"{TargetPool.TargetLabel(gunner.Target)} at {flown:0.0} s");
            }
        }

        ctx.Check(dropped == null && !ranked,
            $"the ordered dump stays on the gunner, ordered rather than ranked ({ranked}), from {start:0} m out until it falls (dropped for {dropped ?? "nothing"})");
        ctx.Note($"ordered dump down after {flown:0.0} s, {dump.Health:0}/{dump.MaxHealth:0} HP left");
        ctx.Check(dump.Status == DestructibleRegistry.State.Destroyed && dump.LastShooter == wing.PlayerIndex,
            $"the wingman destroys the ordered dump in {flown:0.0} s of {StrikeSeconds:0} ({dump.Status}, {dump.Health:0}/{dump.MaxHealth:0} HP, last hit by {dump.LastShooter})");
    }

    // One bomb dropped from level flight to land short of a dump, so the dump takes a falloff share rather than a direct hit.
    private static void DropTheBomb(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (career.Mission.Zeppelin != null)
        {
            Fly(session, career.Mooring.TrapezeHang + 0.5f);
        }

        foreach (var (_, aircraft) in career.Opposition.Enemies)
        {
            aircraft.DebugForceCrash();
        }

        var pool = captain.Weapons.Projectiles!;
        var hp = captain.Weapons.Loadout!.Hardpoints.Single(h => h.Weapon.IsBomb);
        var wingBombs = career.GangFlight.Gang[1].Aircraft.Weapons.Loadout!.Hardpoints.Where(h => h.Weapon.IsBomb).ToList();
        ctx.Check(wingBombs.Count == 1 && wingBombs.All(h => h.Ammo == 0 && h.Capacity == 0),
            $"the AI wingman ordered the same bomb flies its pylon empty ({string.Join(", ", wingBombs.Select(h => $"pylon{h.Index} {h.Ammo}/{h.Capacity}"))})");
        var hung = hp.Pylon.GetNodeOrNull<Node3D>($"ordnance{hp.Index}");
        var meshes = hung?.FindChildren("*", nameof(MeshInstance3D), true, false).Count ?? 0;
        ctx.Check(hp.Ammo == 1 && hung is { Visible: true } && meshes > 0,
            $"the captain's pylon{hp.Index} hangs one {hp.Weapon.Id} ({hp.Ammo} aboard), its body shown with {meshes} mesh(es)");
        var hungWing = hung?.GetNodeOrNull<Node3D>("wing_r");
        ctx.Check(hungWing != null && hungWing.Basis.X.Dot(Vector3.Back) > 0.99f,
            $"the hung body is our own glidebomb, its right wing folded back along the body ({hungWing?.Basis.X})");

        var dump = career.Site.Targets.First(t => t.Prefab != MissionGenerator.FlakPrefab).Pool!;
        const float height = 300f, speed = 60f, shortOf = 60f;
        float fall = Mathf.Sqrt(2f * height / ProjectilePool.BombGravity);
        var approach = (dump.Centre - captain.WorldPosition) with { Y = 0f };
        approach = approach.Normalized();
        var release = dump.Centre - (approach * ((speed * fall) + shortOf)) + (Vector3.Up * height);

        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-bomb-drop");
        System.IO.Directory.CreateDirectory(dir);
        var images = new List<Image>();
        void Shoot(string name, Vector3 eye, Vector3 at, float fov = 50f)
        {
            pool._Process(0.0);
            if (Photograph(ctx, session, Transform3D.Identity.Translated(eye).LookingAt(at, Vector3.Up), fov) is { } image)
            {
                image.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                images.Add(image);
            }
            else
            {
                ctx.Note($"{name}: no image, the process draws nothing");
            }
        }

        // Held at the release point for the hung shot, so the drawn pose and the pylon agree; then flown level.
        captain.Held = true;
        captain.PlaceHeld(release, release + approach);
        var side = captain.GlobalTransform.Basis.X.Normalized();
        Shoot("hung", release + (side * -3f) + (Vector3.Down * 9f) + (approach * 2f), release, 60f);
        captain.Held = false;
        captain.WarpTo(release, Mathf.RadToDeg(Mathf.Atan2(-approach.X, -approach.Z)), speed);

        // The bomb is the captain's one round: the slots line up with the shooters.
        var rounds = new List<(Vector3 Pos, Vector3 Velocity)>();
        var shooters = new List<int>();
        (Vector3 Pos, Vector3 Velocity)? Bomb()
        {
            rounds.Clear();
            shooters.Clear();
            pool.CollectLiveRounds(rounds);
            pool.CollectLiveShooters(shooters);
            int slot = shooters.IndexOf(captain.PlayerIndex);
            return slot < 0 ? null : rounds[slot];
        }

        // The ring with the bomb selected, where a drop now would land; photographed from behind the plane and from above.
        var ring = captain.GetNodeOrNull<BombRing>("bomb_ring");
        ring?.Place(null);
        var predicted = ring?.Point;
        ctx.Check(predicted != null && ring!.Visible, $"the bomb ring lies on the ground ahead with the bomb selected ({predicted})");
        if (predicted is { } spot)
        {
            Shoot("ring", release - (approach * 25f) + (Vector3.Up * 8f), spot, 50f);
            Shoot("ring-above", spot - (approach * 40f) + (Vector3.Up * 70f), spot, 50f);
        }

        var launched = captain.WorldVelocity;
        captain.Weapons.AutoFireRockets = true;
        session._Process(GameClock.FixedDt);
        captain.Weapons.AutoFireRockets = false;
        var first = Bomb();
        ctx.Check(first is { } f && hp.Ammo == 0 && f.Velocity.DistanceTo(launched) < 1f,
            $"one pull releases the bomb at the plane's velocity: {first?.Velocity} against {launched}, {hp.Ammo} left on pylon{hp.Index}");
        session._Process(GameClock.FixedDt);
        ctx.Check(hung is { Visible: false }, $"the pylon's body hides with the bomb gone");
        ring?.Place(null);
        ctx.Check(ring is { Visible: false }, $"the ring hides with the pylon dry");

        // Damage reaching the dump, read where the session's sink applies it.
        var shares = new List<(Node? Body, float Damage, float Lost)>();
        var shooterSink = pool.ShooterDamageSink;
        var plainSink = pool.DamageSink;
        bool Record(Node? body, float damage, Func<bool> sink)
        {
            float before = dump.Health;
            bool taken = sink();
            if (dump.Health != before)
            {
                shares.Add((body, damage, before - dump.Health));
            }

            return taken;
        }

        var effectSink = pool.EffectSink;
        var effects = new List<(string Name, Vector3 Point)>();
        pool.EffectSink = (name, point, orient, ttl) =>
        {
            effects.Add((name, point));
            effectSink?.Invoke(name, point, orient, ttl);
        };
        if (shooterSink != null)
        {
            pool.ShooterDamageSink = (b, d, s) => Record(b, d, () => shooterSink(b, d, s));
        }
        else if (plainSink != null)
        {
            pool.DamageSink = (b, d) => Record(b, d, () => plainSink(b, d));
        }

        var last = first ?? default;
        float lastDip = last.Velocity.Normalized().Dot(Vector3.Down);
        bool dipping = true, level = true, shotFalling = false, shotUnfold = false, shotGlide = false;
        float flown = 0f;
        for (; flown < 2f * fall && Bomb() is { } now; flown += GameClock.FixedDt)
        {
            float dip = now.Velocity.Normalized().Dot(Vector3.Down);
            dipping &= dip > lastDip;
            level &= new Vector2(now.Velocity.X - last.Velocity.X, now.Velocity.Z - last.Velocity.Z).Length() < 0.001f;
            (last, lastDip) = (now, dip);
            if (!shotUnfold && flown >= GlidebombModel.UnfoldDelay + (GlidebombModel.UnfoldSeconds * 0.5f))
            {
                shotUnfold = true;
                Shoot("unfold", now.Pos + (side * 4f) + (Vector3.Down * 2.5f) + (approach * 1.5f), now.Pos, 40f);
            }

            if (!shotGlide && flown >= 2.5f)
            {
                shotGlide = true;
                Shoot("glide", now.Pos + (side * 9f) + (Vector3.Up * 3f) - (approach * 10f), now.Pos - (approach * 5f), 50f);
            }

            if (!shotFalling && flown >= fall * 0.6f)
            {
                shotFalling = true;
                Shoot("falling", now.Pos + (side * 12f) + (Vector3.Up * 2f), now.Pos, 40f);
            }

            session._Process(GameClock.FixedDt);

            // The trail's puffs age in their own frame callback, which a hand-stepped session never runs.
            foreach (var puffer in pool.GetChildren().OfType<Puffer>())
            {
                puffer._Process(GameClock.FixedDt);
            }
        }

        (pool.ShooterDamageSink, pool.DamageSink, pool.EffectSink) = (shooterSink, plainSink, effectSink);
        float expectedVy = launched.Y - (ProjectilePool.BombGravity * flown);
        ctx.Check(dipping && level && Mathf.Abs(last.Velocity.Y - expectedVy) < 0.5f,
            $"the bomb falls under gravity alone for {flown:0.00} s, nose dipping every step ({dipping}) to {lastDip:0.00} down, horizontal velocity kept ({level}), vertical {last.Velocity.Y:0.0} m/s against {expectedVy:0.0}");

        // The burst on the round's last swept segment, as the pool's own hit ray finds it.
        var space = captain.GetWorld3D().DirectSpaceState;
        var ray = PhysicsRayQueryParameters3D.Create(last.Pos, last.Pos + (last.Velocity * GameClock.FixedDt * 2f), CollisionLayers.WorldAndAircraft);
        var hit = space.IntersectRay(ray);
        bool ground = hit.Count > 0 && hit["collider"].Obj is not AircraftBody;
        var burst = ground ? (Vector3)hit["position"] : last.Pos;
        var normal = ground ? (Vector3)hit["normal"] : Vector3.Zero;
        int surface = ProjectilePool.SurfaceIdOf(ground ? hit["collider"].Obj as Node : null);
        var effect = ImpactOutcome.Resolve(hp.Weapon, surface, modelResolved: false, hasEffectsRuntime: true);
        var played = effects.Where(e => e.Point.DistanceTo(burst) < 2f).Select(e => e.Name).ToList();
        ctx.Check(ground && effect.HasBlastDamage && effect.BlastRadius == 155f && played.Contains(effect.EffectName!),
            $"the bomb detonates on the ground ({hit.Count} hit, surface {surface}) {burst.DistanceTo(dump.Centre):0} m from the dump's centre, playing {string.Join(", ", played)} ({effect.EffectName} with {effect.Sound} wanted)");
        // The ring was placed one step before the release, about a metre of flight short of it.
        float ringMiss = predicted is { } ringAt ? ringAt.DistanceTo(burst) : float.PositiveInfinity;
        ctx.Check(ringMiss < 3f, $"the ring lay {ringMiss:0.0} m from the burst");
        var census = new List<Blast.CoverRow>();
        pool.Blast.CoverCensus(space, burst, normal, hp.Weapon.ImpactProximity ?? 0f, census);
        var share = shares.FirstOrDefault();
        var row = census.FirstOrDefault(r => r.Body == share.Body);
        float want = hp.Weapon.HealthDamage!.Value * Blast.Falloff(row.Distance * row.Distance, hp.Weapon.ImpactProximitySqM!.Value);
        ctx.Check(shares.Count == 1 && row.Body != null && !row.Covered && Mathf.Abs(share.Damage - want) < 0.05f && Mathf.Abs(share.Lost - Mathf.Min(want, dump.MaxHealth)) < 0.05f,
            $"the dump takes {share.Lost:0.00} HP of a {share.Damage:0.00} share, {want:0.00} wanted at {row.Distance:0.0} m ({shares.Count} share(s), {dump.Health:0.0}/{dump.MaxHealth:0} left, last hit by {dump.LastShooter}, captain {captain.PlayerIndex})");
        ctx.Note($"bomb: {flown:0.00} s fall, burst {burst.DistanceTo(dump.Centre):0} m from the dump's centre and {row.Distance:0.0} m from its nearest body, {share.Lost:0.00} HP taken ({want:0.00} wanted)");

        FlyLive(session, 0.05f);
        Shoot("burst", burst + (side * 22f) + (Vector3.Up * 10f) - (approach * 18f), burst + (Vector3.Up * 2f), 50f);
        if (images.Count > 0)
        {
            string montage = System.IO.Path.Combine(dir, "montage.png");
            Grid(images, 3).SavePng(montage);
            ctx.Note($"montage {montage}");
        }
    }

    // A built body's mesh bounds in its own frame, walked by local transforms so a body outside the tree reads too.
    private static Aabb Bounds(Node node, Transform3D frame)
    {
        var box = node is MeshInstance3D mesh ? frame * mesh.GetAabb() : default;
        foreach (var child in node.GetChildren())
        {
            var inner = Bounds(child, child is Node3D c3 ? frame * c3.Transform : frame);
            box = box.Size == Vector3.Zero ? inner : inner.Size == Vector3.Zero ? box : box.Merge(inner);
        }

        return box;
    }

    // Every enemy but the ace wears the contract's target faction's livery. Only for a target with a livery and no paint of its own.
    private static void CheckLivery(TestContext ctx, CareerDirector career, Contract contract)
    {
        string? livery = Factions.Shipped.Of(contract.TargetFaction)?.Livery;
        string? pattern = livery == null ? null : MilitiaPaint.PatternFor(MilitiaPaint.PatternByMilitia(ctx.Zrdr, ctx.Data.Messages), livery);
        var worn = career.Opposition.Enemies.Where(e => !e.Flight.Ace).Select(e => e.Aircraft.Presentation.Scheme?.Pattern).Distinct().ToList();
        ctx.Check(contract.TargetFaction != null && worn.Count == 1 && worn[0] == pattern,
            $"the enemies of {contract.TargetFaction ?? "no target"} wear {string.Join(", ", worn.Select(p => p ?? "shipped skins"))} ({livery}'s {pattern ?? "shipped skins"} wanted)");
    }

    // The menu's way in, as the launcher takes it. A scratch career takes the strike seed's first
    // offer, and its flight check's order seats the gang. The won result then lands on the save once.
    private static void FlyMenuStrike(TestContext ctx)
    {
        const string gang = "Suite Gang";
        var store = new CareerStore(System.IO.Path.Combine(ctx.ScratchDir, "careers"));
        var feature = new CareerFeature(() => store, () => StockLoadouts.Load(), () => StrikeSeed);
        feature.Start(gang);
        var state = feature.Current!;
        // The seed's strike as FirstOffer has it, since the career's own board may make it a tip.
        var contract = ContractBoard.FirstOffer(StrikeSeed);
        state.Voyage.Board.Restore(state.Voyage.Board.NextId, new[] { contract });
        feature.Accept(contract.Id);
        contract = state.Jobs.ActiveContract!;
        var wingmen = SortieOrder.DefaultPilots(state, Enumerable.Range(1, state.Planes.Count - 1).ToList());
        var picks = state.Planes.Select((_, i) => SeatPick.Slug(i) with { Pilot = i == 0 ? null : wingmen[i - 1] }).ToList();
        if (SortieOrder.Create(state, picks, _ => 0, out string? refusal) is not { } order)
        {
            ctx.Check(false, $"the fresh gang makes a flight check order: {refusal}");
            return;
        }

        var build = state.Planes[order.Seats[0].Plane].Build;
        SessionSpec FromMenu(SessionSpec cli) => SessionSpec.FromCareer(cli, Hawaii, CareerSorties.SortieOf(order, state),
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { order.Seats[0].Fit() }, new CustomPlaneDef?[] { build });
        FlySortie(ctx, StrikeSeed, (c, session, career, captain) =>
        {
            CheckLivery(c, career, contract);
            Win(c, session, career, captain);
            if (career.Ending is not { } ending)
            {
                return;
            }

            // The award may cross a level, which spends its cost out of Experience, so the check adds those costs back.
            var levels = state.Hands.Crew.ToDictionary(m => m.Id, m => m.Level);
            var outcome = feature.CompleteSortie(contract, ending.Result);
            var saved = store.Load(gang);
            int Earned(CrewMember m) => m.Experience + Enumerable.Range(levels[m.Id], m.Level - levels[m.Id])
                .Sum(l => saved!.Tunes.Crew.LevelExperience[Math.Min(l, saved.Tunes.Crew.LevelExperience.Count - 1)]);
            c.Check(outcome is { Fee: > 0 } && saved is { Jobs.ActiveContract: null } && saved.Planes[0].Kills == 1
                    && saved.Ledger.Entries.Any(e => e.Category == LedgerCategory.ContractFee && e.Cash == outcome.Paid),
                $"the won result pays {outcome?.Paid} and lands on the save with the contract closed and the captain's kill");
            var pairing = order.Seats.ToDictionary(s => state.Planes[s.Plane].Build.Name, s => s.Pilot.Id);
            var flown = pairing.Values.Select(id => saved?.Hands.Crew.FirstOrDefault(m => m.Id == id)).ToList();
            string reports = string.Join(", ", ending.Result.Planes.Select(r => $"plane {r.Plane}: crew {r.Pilot}"));
            string credited = string.Join(", ", flown.Select(m => $"{m?.Id}: {m?.Sorties} sorties {m?.Kills} kills {m?.Experience} xp"));
            c.Check(saved != null && pairing.Count == ending.Result.Planes.Count && saved.LastPairing.OrderBy(p => p.Key).SequenceEqual(pairing.OrderBy(p => p.Key))
                    && flown.All(m => m is { Sorties: 1 }) && saved.Hands.Captain.Kills == 1
                    && flown.Where(m => m is { IsPilot: true }).All(m => Earned(m!) == saved.Tunes.Crew.ExperiencePerSortie + (m!.Kills * saved.Tunes.Crew.ExperiencePerKill)),
                $"every seated flier is credited the sortie through its report, the captain's kill counted, and the pairing is saved (reports {reports}; credited {credited})");
            c.Check(feature.CompleteSortie(contract, ending.Result) == null && store.Load(gang)?.Ledger.Cash == saved?.Ledger.Cash,
                $"a second delivery of the same ending applies nothing");
        }, FromMenu);
    }

    // A2's flight: the launcher's steps around a sortie (the restart snapshot, the saved launch) on a scratch Ironman career.
    // Then a quit, and the open a restarted game makes. Nothing here writes user://Careers.
    private static void FlyIronmanQuit(TestContext ctx)
    {
        const string gang = "Iron Gang";
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-ironman");
        System.IO.Directory.CreateDirectory(dir);
        var store = new CareerStore(dir);
        store.Delete(gang);
        var feature = new CareerFeature(() => store, () => StockLoadouts.Load(), () => StrikeSeed);
        feature.Start(gang, new CareerOptions(SecondChances: true, Ironman: true));
        var state = feature.Current!;
        // The seed's strike as FirstOffer has it, since the career's own board may make it a tip.
        var contract = ContractBoard.FirstOffer(StrikeSeed);
        state.Voyage.Board.Restore(state.Voyage.Board.NextId, new[] { contract });
        feature.Accept(contract.Id);
        ctx.Check(!state.Options.SecondChances && feature.RestartSnapshot() == null,
            $"Ironman reads second chances off ({state.Options.SecondChances}) and the launch takes no restart snapshot");

        // The captain's first gun loads armour-piercing from the hold, so the failure has a load to spend.
        var line = new AmmoLine(state.Planes[0].Build.Guns.First(g => g.Calibre != null).Calibre!.Value, AmmoKind.ArmourPiercing);
        state.Hold.AddRounds(line, 500);
        var guns = state.Planes[0].Build.Guns.Select(g => g.Calibre == line.Calibre ? AmmoKind.ArmourPiercing : AmmoKind.Slug).ToArray();
        var wingmen = SortieOrder.DefaultPilots(state, Enumerable.Range(1, state.Planes.Count - 1).ToList());
        var picks = state.Planes.Select((_, i) => SeatPick.Slug(i) with { Pilot = i == 0 ? null : wingmen[i - 1], Guns = i == 0 ? guns : SeatPick.Slug(i).Guns }).ToList();
        if (SortieOrder.Create(state, picks, _ => 100, out string? refusal) is not { } order)
        {
            ctx.Check(false, $"the Ironman gang makes a flight check order: {refusal}");
            return;
        }

        int loaded = order.Seats[0].Guns.OfType<GunLoad>().Where(g => g.Line == line).Sum(g => g.Rounds);
        var damage = state.Planes.Select(p => Enum.GetValues<ArmourZone>().Select(p.ZoneDamage).ToArray()).ToList();
        int rounds = state.Hold.RoundsOf(line);
        ctx.Check(feature.MarkLaunch(order) && store.Load(gang)?.Jobs.Launch is { Count: > 0 } saved && saved[0].RoundsFired.GetValueOrDefault(line) == loaded,
            $"the launch is on the save before the world builds, the captain's {loaded} armour-piercing rounds among its loads");

        var build = state.Planes[order.Seats[0].Plane].Build;
        var sortie = CareerSorties.SortieOf(order, state);
        SessionSpec FromMenu(SessionSpec cli) => SessionSpec.FromCareer(cli, Hawaii, sortie,
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { order.Seats[0].Fit() }, new CustomPlaneDef?[] { build });
        FlySortie(ctx, StrikeSeed, (c, session, career, captain) =>
        {
            c.Check(sortie is { Ironman: true, SecondChances: false } && !session.RestartOffered && session.Boards?.PauseRestart == null,
                $"an Ironman sortie's pause board offers no Restart (offered {session.RestartOffered})");
            FlyLive(session, 2f);
            session.LeaveFlight();
            if (career.Ending is not { Quit: true } ending)
            {
                c.Check(false, $"the pause-menu quit ends the sortie ({career.Ending})");
                return;
            }

            var counted = state.Jobs.Counted(ending);
            c.Check(counted is { PrimaryMet: false, Result.PrimaryMet: false } && counted.Result.Planes.Count == order.Seats.Count
                    && counted.Result.Planes.All(p => !p.Crashed && p.ZoneDamage.Sum() == 0 && p.Kills == 0),
                $"the quit counts as the saved failure: {counted.Result.Planes.Count} seat(s), no damage, no kills, nobody down");

            // The result is never applied: the game died here. The next open settles the saved launch.
            var reopened = new CareerFeature(() => store, () => StockLoadouts.Load());
            var after = reopened.Open(gang) ? reopened.Current : null;
            c.Check(after is { Jobs.ActiveContract: null, Jobs.Launch: null, Finished: false } && after.Hold.RoundsOf(line) == rounds - loaded
                    && !after.Ledger.Entries.Any(e => e.Category == LedgerCategory.ContractFee) && after.Hands.Crew.All(m => m.InjuryDaysLeft == 0)
                    && after.Planes.Select(p => Enum.GetValues<ArmourZone>().Select(p.ZoneDamage).ToArray()).Zip(damage).All(z => z.First.SequenceEqual(z.Second)),
                $"the reopened career settles the launch: contract {after?.Jobs.ActiveContract?.Id}, armour-piercing {after?.Hold.RoundsOf(line)} of {rounds} ({loaded} loaded), no fee, nobody hurt, the planes at their launch damage");
            c.Check(store.Load(gang) is { Jobs.Launch: null, Jobs.ActiveContract: null }, $"the settled career is saved, so it settles once");
        }, FromMenu);
    }

    // B15's flight: a scratch gang ambushed at Kapuai, with a gunner aboard and two modules raised,
    // flies the defence its flight check orders. No store: nothing here writes a career.
    // The base defence; a class flies it from a save on that class, else the spec names none and the Pandora defends.
    // A given `dress` changes the gang before its flight check, through a save's text and back. A given `look` takes the place of the defence's own checks.
    private static void FlyDefence(TestContext ctx, string? zeppelinClass = null, Action<CareerState>? dress = null,
        Action<TestContext, GameSession, CareerDirector, FlightController>? look = null)
    {
        var tunes = CareerTunes.Default;
        var stock = StockLoadouts.Load();
        var state = CareerState.New("Defence Gang", 15, tunes.Sortie.StartingAirframes.Select((airframe, i) =>
            CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
        state.Hands.Enlist(new CrewMember("Hal Ober", CrewRole.Gunner) { Skill = 6 });
        state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 2);
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 3);
        state.Zeppelin.Class = zeppelinClass ?? state.Zeppelin.Class;
        if (zeppelinClass != null && !state.Zeppelin.PickLivery(DefenceLivery))
        {
            ctx.Check(false, $"the gang picks the {DefenceLivery} livery for its hull");
            return;
        }
        if (dress != null)
        {
            dress(state);
            state = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        }

        state.Jobs.PendingDefence = CareerPorts.Of("kapuai");
        if (state.Jobs.TakeDefence() is not { Job: JobType.Defence, Fee: 0 } defence)
        {
            ctx.Check(false, $"the ambushed gang takes the defence as a contract of no fee ({state.Jobs.ActiveContract})");
            return;
        }

        var wingmen = SortieOrder.DefaultPilots(state, Enumerable.Range(1, state.Planes.Count - 1).ToList());
        var picks = state.Planes.Select((_, i) => SeatPick.Slug(i) with { Pilot = i == 0 ? null : wingmen[i - 1] }).ToList();
        if (SortieOrder.Create(state, picks, _ => 0, out string? refusal) is not { } order)
        {
            ctx.Check(false, $"the gang makes a flight check order for the defence: {refusal}");
            return;
        }

        var sortie = CareerSorties.SortieOf(order, state);
        ctx.Check(sortie.Defence == new CareerDefenceSpec(6, state.Zeppelin.GunDeckFactor, state.Zeppelin.GasCellsHullFactor, state.Zeppelin.GasCellsSealRate) && defence.Chapter == Hawaii,
            $"the launch carries the gunner and the modules ({sortie.Defence}) onto {defence.Chapter}");
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 2);
        var unsealed = CareerSorties.SortieOf(order, state).Defence;
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 3);
        ctx.Check(sortie.Defence?.GasCellsSealRate > 0 && unsealed is { GasCellsSealRate: 0 } && unsealed?.GasCellsHullFactor == sortie.Defence?.GasCellsHullFactor,
            $"gas cells level 3 seal at {sortie.Defence?.GasCellsSealRate} hp/s, level 2 at {unsealed?.GasCellsSealRate}, both x{unsealed?.GasCellsHullFactor}");
        var build = state.Planes[order.Seats[0].Plane].Build;
        SessionSpec FromMenu(SessionSpec cli) => SessionSpec.FromCareer(cli, Hawaii, sortie,
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { order.Seats[0].Fit() }, new CustomPlaneDef?[] { build });
        ctx.Check(sortie.ZeppelinClass == state.Zeppelin.Class && sortie.ZeppelinLivery == state.Zeppelin.Livery,
            $"the launch carries the save's class {sortie.ZeppelinClass} and livery {sortie.ZeppelinLivery}");
        if (look != null)
        {
            FlySortie(ctx, PatrolSeed, look, FromMenu);
            return;
        }

        if (zeppelinClass != null)
        {
            FlySortie(ctx, PatrolSeed, (c, session, career, _) => DefendOnClass(c, session, career, sortie.Defence!.Value), FromMenu);
            return;
        }

        // The Pandora's broadside, hatches and hookup are checked on the mooring's own hull, which a spec naming no class moors.
        sortie = sortie with { ZeppelinClass = null };
        FlySortie(ctx, PatrolSeed, (c, session, career, captain) => DefendTheMooring(c, session, career, captain, state, sortie.Defence!.Value), FromMenu);
    }

    private static void DefendTheMooring(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, CareerState state, CareerDefenceSpec defence)
    {
        var mission = career.Mission;
        int first = mission.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        ctx.Check(career.Defence && mission.ReserveTrigger == ReserveTrigger.HalfFirstWaveDown && first > 0 && mission.Enemies.Count > first,
            $"a {mission.Job} at threat {mission.Threat}: {first} raiders in the first wave, {mission.Enemies.Count - first} in the second, released by {mission.ReserveTrigger}");
        if (session.ZeppelinHulls is not { } hulls || career.GangHull is not { } def || hulls.BroadsideOf(def.Node) is not { } broadside
            || hulls.MotionFor(def.Node) is not { } motion || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"the gang's hull stands with its broadside");
            return;
        }

        var tunes = CareerTunes.Default;
        var parts = new List<HullPart>();
        hulls.CollectHullParts(0, parts);
        var turrets = parts.Select(p => p.Source).OfType<TurretController>().ToList();
        float aim = CareerSorties.GunnerScatter(defence.GunnerSkill, tunes);
        ctx.Check(turrets.Count > 0 && !broadside.CannonsEngaged && turrets.All(t => t.Activated && t.Team == AimAssist.PlayerTeam
                && Mathf.IsEqualApprox(t.ScatterDeg, t.Def.InaccuracyDeg * aim) && Mathf.IsEqualApprox(t.RefireWindow.Max, t.Def.FireRateMax / (float)defence.GunDeckFactor)),
            $"{turrets.Count(t => t.Activated)} of {turrets.Count} turrets are awake, firing x{defence.GunDeckFactor:0.##} as often at x{aim:0.##} the scatter for gunner skill {defence.GunnerSkill} ({string.Join(", ", turrets.Take(2).Select(t => $"{t.Def.FireRateMax:0.##} to {t.RefireWindow.Max:0.##} s, {t.Def.InaccuracyDeg:0.#} to {t.ScatterDeg:0.#} deg"))}), the broadside engaged {broadside.CannonsEngaged}");
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        float hp = def.Gasbags.FirstOrDefault().Hp * (float)defence.GasCellsHullFactor;
        ctx.Check(bags.Count > 0 && bags.All(b => Mathf.IsEqualApprox(b.MaxHealth, hp) && Mathf.IsEqualApprox(b.Health, hp)),
            $"{bags.Count} gas bags at the cells' {hp:0} hp ({string.Join(", ", bags.Select(b => b.MaxHealth.ToString("0", System.Globalization.CultureInfo.InvariantCulture)))})");
        var raiders = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
        ctx.Check(raiders.All(r => r.Weapons.Loadout?.Hardpoints.Any(h => h.Weapon.DamagesZeppelin && h.Ammo > 0) == true && r.Pilot?.Gunner?.PrimaryTargetName == null),
            $"every raider carries {tunes.Sortie.DefenceRaiderOrdnance} and ranks its own targets ({string.Join(", ", raiders.Select(r => $"{r.Name}: {r.Weapons.Loadout?.Hardpoints.Count(h => h.Weapon.DamagesZeppelin)} pylon(s)"))})");

        // The captain hangs on the trapeze among the turrets, the raiders kilometres out.
        // A bag hit for 15 hp meanwhile seals back to its maximum after the quiet spell, and no further.
        var hull = hulls.HullPositionAt(0)!.Value;
        var dented = bags.FirstOrDefault();
        world.DamageAt(dented?.Anchor, 15f);
        float hit = dented?.Health ?? -1f;
        FlyLive(session, 3f);
        ctx.Check(turrets.All(t => t.ShotsFired == 0),
            $"no shot at the gang: {turrets.Sum(t => t.ShotsFired)} fired with the captain {captain.WorldPosition.DistanceTo(hull):0} m off and the nearest raider {raiders.Min(r => r.WorldPosition.DistanceTo(hull)):0} m");
        var bagSet = bags.Cast<object>().ToHashSet();
        var opening = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        ctx.Check(opening.All(r => r.Pilot?.Gunner?.Target is { } t && bagSet.Contains(t)),
            $"a torpedo ready and no pursuer, every first-wave raider is on one of the gang's gas bags ({string.Join(", ", opening.Select(r => $"{r.Name}: {TargetPool.TargetLabel(r.Pilot?.Gunner?.Target)}"))})");
        FlyLive(session, (float)tunes.Sortie.GasCellsSealDelaySeconds);
        ctx.Check(dented != null && Mathf.IsEqualApprox(hit, hp - 15f) && Mathf.IsEqualApprox(hulls.SealRateOf(def.Node), (float)defence.GasCellsSealRate) && dented.Health == dented.MaxHealth,
            $"the self-sealing cells ({hulls.SealRateOf(def.Node)} hp/s after {tunes.Sortie.GasCellsSealDelaySeconds} s quiet) bring a bag hit to {hit:0} hp back to {dented?.Health:0} of {dented?.MaxHealth:0}");

        var pandora = world.FindNodes(def.Node).First();
        var guns = Broadside(world, pandora, def);
        ctx.Check(guns.Count == def.LeftCannons.Count + def.RightCannons.Count && guns.All(g => g.Stowed),
            $"the broadside stands stowed: {guns.Count(g => g.Stowed)} of {guns.Count} cannons with the gun in and the hatch shut");

        // A raider held 350 m off the starboard side, flying along the hull.
        var target = raiders[0];
        var side = ZeppelinBroadside.SideNormal(motion.YawRad, motion.PitchRad, BroadsideSide.Right, broadside.RightSign);
        float along = Mathf.RadToDeg(motion.YawRad);
        for (float t = 0f; t < 15f && target.InPlay && turrets.All(g => g.ShotsFired == 0); t += GameClock.FixedDt)
        {
            target.WarpTo(hull + (side * 350f), along, 40f);
            StepLive(session);
        }

        guns = Broadside(world, pandora, def);
        ctx.Check(turrets.Any(t => t.ShotsFired > 0) && hulls.BroadsideShotsOf(def.Node) == 0 && guns.All(g => g.Stowed),
            $"the turrets fire {turrets.Sum(t => t.ShotsFired)} round(s) at the raider off the hull's side, and the broadside stays in, {hulls.BroadsideShotsOf(def.Node)} fired");
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-defence");
        System.IO.Directory.CreateDirectory(dir);
        // From beyond the raider, so the hull's side, the turrets' fire and the raider share the frame.
        var eye = Transform3D.Identity.Translated(hull + (side * 900f) + (motion.Forward * 250f) + (Vector3.Up * 150f)).LookingAt(hull + (side * 175f), Vector3.Up);
        if (Photograph(ctx, session, eye, 60f) is { } shot)
        {
            string png = System.IO.Path.Combine(dir, "turrets.png");
            shot.SavePng(png);
            ctx.Note($"the turrets engaging: {png}");
        }
        else
        {
            ctx.Note($"the turrets' shot: no image, the process draws nothing");
        }

        // Downed over the hull, on land, by the captain, so the win's salvage is the raiders'.
        void Down(FlightController raider)
        {
            raider.WarpTo(hull + (Vector3.Up * 60f), along, 40f);
            raider.DebugForceCrash(captain.PlayerIndex);
        }

        // Half is the fewest downs whose double reaches the wave; the turrets may have taken some.
        var wave = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        int half = (wave.Count + 1) / 2;
        int Downed() => wave.Count(a => !a.InPlay);
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - 1 - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(Downed() >= half || !career.Opposition.ReserveReleased, $"the second wave holds with {Downed()} of {wave.Count} down");
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Opposition.ReserveReleased && career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve).All(e => e.Aircraft.InPlay),
            $"half the first wave down ({Downed()} of {wave.Count}) releases the second");
        foreach (var raider in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert))
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        if (career.Ending is not { PrimaryMet: true } ending)
        {
            ctx.Check(false, $"every raider down wins the defence ({career.Ending})");
            return;
        }

        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check(outcome is { Paid: 0, Ferry: 0, Plunder: 0 } && state.Jobs.PendingDefence == null && state.Jobs.ActiveContract == null
                && state.Spoils.Salvage.Count > 0 && state.Spoils.SalvagePoints == tunes.SalvagePoints(tunes.ThreatFloorOf(CareerRegion.Hawaii))
                && state.Zeppelin.GasCellsWrecked == ending.Result.GasbagsLost > 0,
            $"the win pays {outcome.Paid} and ferries {outcome.Ferry}, clears the defence, leaves {state.Spoils.Salvage.Count} salvage item(s) on {state.Spoils.SalvagePoints} point(s), {ending.Result.GasbagsLost} gas bag(s) lost and the cells {(state.Zeppelin.GasCellsWrecked ? "wrecked" : "sound")}");
    }

    // C21's flight: the raiders met in the air over the open sea, photographed, then every one downed over the water.
    private static void MeetTheRaidersAtSea(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, CareerState state)
    {
        var centre = CareerSorties.OpenSeaCentre(career.Contract.Chapter)!.Value with { Y = CareerTunes.Default.MinStartAltitude };
        if (MeetTheRaidersOnTheWay(ctx, session, career, captain, centre, "crossing") is not { } ending)
        {
            return;
        }

        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check(outcome is { Paid: 0, Ferry: 0, Plunder: 0 } && state.Jobs.PendingDefence == null && state.Jobs.ActiveContract == null && state.Spoils.Salvage.Count == 0
                && ending.Result.EnemyDowns.All(d => !d.OverLand),
            $"the win pays {outcome.Paid} and ferries {outcome.Ferry}, clears the defence, and its {ending.Result.EnemyDowns.Count} wrecks over water leave {state.Spoils.Salvage.Count} salvage item(s)");
    }

    // C22's flight: the raiders met in the air over the generated world, photographed, then every one downed. Each, and the
    // captain, starts over its square and above its ground.
    private static void MeetTheRaidersOverland(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, CareerState state, GeneratedWorld.Grid grid)
    {
        var tunes = CareerTunes.Default;
        if (CareerSorties.OverlandCentre(GeneratedSites.From(grid), tunes) is not { } centre)
        {
            ctx.Check(false, $"the generated world lays lanes for the fight's middle ({grid.Seed})");
            return;
        }

        var aircraft = career.Opposition.Enemies.Select(e => e.Aircraft).Prepend(captain).ToList();
        float Reach(Vector3 p) => MathF.Max(MathF.Abs(p.X - grid.Centre.X), MathF.Abs(p.Z - grid.Centre.Y));
        var off = aircraft.Select(a => a.WorldPosition).Where(p => Reach(p) >= grid.HalfExtent || p.Y <= grid.HeightAt(p.X, p.Z)).ToList();
        float reach = aircraft.Max(a => Reach(a.WorldPosition));
        string offList = string.Join(", ", off.Select(p => $"({p.X:0},{p.Y:0},{p.Z:0})"));
        ctx.Check(session.Spec.World.GeneratedSeed == grid.Seed && off.Count == 0,
            $"the {session.Spec.World.GeneratedBiome} world {session.Spec.World.GeneratedSeed} built; the captain and {aircraft.Count - 1} raiders over its {grid.HalfExtent:0} m half-square and above its ground, the farthest {reach:0} m off its middle ({offList} not)");
        if (MeetTheRaidersOnTheWay(ctx, session, career, captain, centre, "overland") is not { } ending)
        {
            return;
        }

        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check(outcome is { Paid: 0, Ferry: 0, Plunder: 0 } && state.Jobs.PendingDefence == null && state.Jobs.ActiveContract == null,
            $"the win pays {outcome.Paid} and ferries {outcome.Ferry}, clears the defence, and its {ending.Result.EnemyDowns.Count} wrecks leave {state.Spoils.Salvage.Count} salvage item(s)");
    }

    // C21's and C22's flight: the raiders met in the air on the way, about centre with no gang hull, photographed as shot. The
    // second wave holds until half the first is down, then every one is downed. The ending when that wins, else null.
    private static SortieEnding? MeetTheRaidersOnTheWay(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, Vector3 centre, string shot)
    {
        var mission = career.Mission;
        var tunes = CareerTunes.Default;
        int first = mission.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        ctx.Check(career.Defence && career.GangHull == null && mission.Centre == centre
                && mission.ReserveTrigger == ReserveTrigger.HalfFirstWaveDown && first > 0 && mission.Enemies.Count > first,
            $"a {mission.Job} on the way: {first} raiders in the first wave, {mission.Enemies.Count - first} in the second, about ({mission.Centre.X:0},{mission.Centre.Y:0},{mission.Centre.Z:0})");
        var raiders = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
        ctx.Check(raiders.All(r => r.Weapons.Loadout?.Hardpoints.Any(h => h.Weapon.DamagesZeppelin) != true && r.Pilot?.Gunner?.PrimaryTargetName == "player"),
            $"no raider carries {tunes.Sortie.DefenceRaiderOrdnance} with no hull to hit, each after the player ({string.Join(", ", raiders.Select(r => $"{r.Name}: {r.Weapons.Loadout?.Hardpoints.Count(h => h.Weapon.DamagesZeppelin)} pylon(s), {r.Pilot?.Gunner?.PrimaryTargetName ?? "own pick"}"))})");
        FlyLive(session, 2f);
        ctx.Check(captain.InPlay && captain.WorldPosition.Y > tunes.MinStartAltitude * 0.5f && captain.WorldVelocity.Length() > 20f,
            $"the captain flies {captain.WorldPosition.Y:0} m up at {captain.WorldVelocity.Length():0} m/s two seconds in");

        // From behind and above the captain, along its nose toward the fight's middle, the ground or sea below.
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-" + shot);
        System.IO.Directory.CreateDirectory(dir);
        var at = captain.WorldPosition;
        var ahead = captain.NoseDirection with { Y = 0f };
        var eye = Transform3D.Identity.Translated(at - (ahead.Normalized() * 40f) + (Vector3.Up * 12f)).LookingAt(at + (ahead.Normalized() * 600f) + (Vector3.Down * 150f), Vector3.Up);
        if (Photograph(ctx, session, eye, 70f) is { } image)
        {
            string png = System.IO.Path.Combine(dir, shot + ".png");
            image.SavePng(png);
            ctx.Note($"the {shot}'s fight over {career.Contract.Chapter}{(session.Spec.World.GeneratedBiome is { } biome ? $"'s generated {biome}" : "'s sea")}: {png}");
        }
        else
        {
            ctx.Note($"the {shot} shot: no image, the process draws nothing");
        }

        void Down(FlightController raider)
        {
            raider.WarpTo(mission.Centre + (Vector3.Up * 60f), 0f, 40f);
            raider.DebugForceCrash(captain.PlayerIndex);
        }

        var wave = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        int half = (wave.Count + 1) / 2;
        int Downed() => wave.Count(a => !a.InPlay);
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - 1 - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(Downed() >= half || !career.Opposition.ReserveReleased, $"the second wave holds with {Downed()} of {wave.Count} down");
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Opposition.ReserveReleased, $"half the first wave down ({Downed()} of {wave.Count}) releases the second");
        foreach (var raider in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert))
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        if (career.Ending is not { PrimaryMet: true } ending)
        {
            ctx.Check(false, $"every raider down wins the {shot} ({career.Ending})");
            return null;
        }

        return ending;
    }

    // Phase 5 B15: a scratch gang at Kapuai takes a pending defence of kind as its contract, with its flight check's launch.
    // The collectors come behind a missed instalment, the hunt at heat 100. No store: nothing here writes a career.
    private static (CareerState State, CareerSortieSpec Sortie, Func<SessionSpec, SessionSpec> FromMenu)? RaisedDefence(TestContext ctx, DefenceKind kind)
    {
        var tunes = CareerTunes.Default;
        var stock = StockLoadouts.Load();
        var state = CareerState.New("Defence Gang", 15, tunes.Sortie.StartingAirframes.Select((airframe, i) =>
            CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
        state.Notoriety.Heat = kind == DefenceKind.Hunt ? Heat.Max : 0;
        state.Jobs.MissedInstalment = kind == DefenceKind.Collectors ? tunes.Contracts.ArrearsPenalty : 0;
        state.Jobs.PendingDefence = CareerPorts.Of("kapuai");
        state.Jobs.PendingDefenceKind = kind;
        var wingmen = SortieOrder.DefaultPilots(state, Enumerable.Range(1, state.Planes.Count - 1).ToList());
        var picks = state.Planes.Select((_, i) => SeatPick.Slug(i) with { Pilot = i == 0 ? null : wingmen[i - 1] }).ToList();
        string? refusal = null;
        if (state.Jobs.TakeDefence() is not { Job: JobType.Defence } || SortieOrder.Create(state, picks, _ => 0, out refusal) is not { } order)
        {
            ctx.Check(false, $"the gang takes the {kind} defence and makes a flight check order ({state.Jobs.ActiveContract}; {refusal})");
            return null;
        }

        var sortie = CareerSorties.SortieOf(order, state);
        ctx.Check(sortie.Defence?.Kind == (int)kind && sortie.Target != null && sortie.Livery == Factions.Shipped.Of(sortie.Target)?.Livery,
            $"the {kind} launch carries its kind ({sortie.Defence?.Kind}) and its fliers, {sortie.Target} in {sortie.Livery ?? "shipped skins"}");
        var build = state.Planes[order.Seats[0].Plane].Build;
        return (state, sortie, cli => SessionSpec.FromCareer(cli, Hawaii, sortie,
            new[] { StockAirframes.Node(build.Airframe) }, new LoadoutChoice?[] { order.Seats[0].Fit() }, new CustomPlaneDef?[] { build }));
    }

    // Every raider downed by the captain over the land candidate nearest the mooring, so the wrecks are salvage: Kapuai's
    // Pandora moors over a crater lake. The second wave holds until half the first is down. Answers the ending.
    private static SortieEnding? DownEveryRaider(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mooring = career.Mission.Centre;
        var land = CareerLandSites.Load().OnLand(Hawaii, CareerSorties.HarvestSites(Hawaii, ctx.Zrdr, ctx.ChapterZrdr(Hawaii), ctx.Data.LoadMissionZrdr))
            .GroundCandidates.MinBy(c => new Vector2(c.X - mooring.X, c.Z - mooring.Z).LengthSquared());
        var over = new Vector3(land.X, mooring.Y, land.Z);
        void Down(FlightController raider)
        {
            raider.WarpTo(over, 0f, 40f);
            raider.DebugForceCrash(captain.PlayerIndex);
        }

        var wave = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        int half = (wave.Count + 1) / 2;
        int Downed() => wave.Count(a => !a.InPlay);
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - 1 - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(Downed() >= half || !career.Opposition.ReserveReleased, $"the second wave holds with {Downed()} of {wave.Count} down");
        foreach (var raider in wave.Where(a => a.InPlay).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Opposition.ReserveReleased, $"the first wave down ({Downed()} of {wave.Count}) releases the second");
        foreach (var raider in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        return career.Ending;
    }

    // B15: the collectors fly their firm's planes in its livery on torpedoes; beaten, they clear the warning and leave salvage.
    private static void BeatTheCollectors(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, CareerState state, CareerSortieSpec sortie)
    {
        var mission = career.Mission;
        int first = mission.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        var firm = Factions.Shipped.AirframesOf(sortie.Target);
        ctx.Check(career.Defence && career.Contract.TargetFaction == sortie.Target && Factions.Shipped.Of(sortie.Target)?.Kind == FactionKind.SecurityCompany
                && mission.ReserveTrigger == ReserveTrigger.HalfFirstWaveDown && first > 0 && mission.Enemies.Count > first && mission.EnemyZeppelin == null
                && firm.Count > 0 && mission.Enemies.All(e => firm.Contains(e.Airframe)),
            $"the collectors of {sortie.Target}: {first} raiders then {mission.Enemies.Count - first}, released by {mission.ReserveTrigger}, flying {string.Join(", ", mission.Enemies.Select(e => StockAirframes.Node(e.Airframe)).Distinct())}");
        CheckLivery(ctx, career, career.Contract);
        var raiders = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
        ctx.Check(raiders.All(r => r.Weapons.Loadout?.Hardpoints.Any(h => h.Weapon.DamagesZeppelin && h.Ammo > 0) == true),
            $"every collector carries {CareerTunes.Default.Sortie.DefenceRaiderOrdnance} ({string.Join(", ", raiders.Select(r => $"{r.Name}: {r.Weapons.Loadout?.Hardpoints.Count(h => h.Weapon.DamagesZeppelin)} pylon(s)"))})");
        if (DownEveryRaider(ctx, session, career, captain) is not { PrimaryMet: true } ending)
        {
            ctx.Check(false, $"every collector down wins the defence ({career.Ending})");
            return;
        }

        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check(outcome is { Paid: 0, Plunder: 0 } && !state.Finished && state.Jobs.MissedInstalment == 0 && state.Jobs.PendingDefence == null && state.Spoils.Salvage.Count > 0,
            $"the win clears the warning ({state.Jobs.MissedInstalment} standing), plunders {outcome.Plunder}, leaves {state.Spoils.Salvage.Count} salvage item(s) from {ending.Result.EnemyDowns.Count(d => d.ByGang && d.OverLand)} of {ending.Result.EnemyDowns.Count} downs by the gang over land, and the career {(state.Finished ? "finished" : "going")}");
    }

    // living-sky B15 and decision 4: the gang's hull down to the collectors ends the career at the debrief, the save kept.
    private static void FallToTheCollectors(TestContext ctx, GameSession session, CareerDirector career, CareerState state)
    {
        if (session.ZeppelinHulls is not { } hulls || career.GangHull is not { } def || session.WorldRuntime is not { } world || hulls.NodeAt(0) != def.Node)
        {
            ctx.Check(false, $"the gang's hull stands ({career.GangHull?.Node}, runtime {session.ZeppelinHulls != null})");
            return;
        }

        var parts = new List<HullPart>();
        hulls.CollectHullParts(0, parts);
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        foreach (var bag in parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            world.DamageAt(bag.Anchor, bag.MaxHealth * 10f, raider.PlayerIndex);
        }

        for (int i = 0; i < 30 && career.Ending == null; i++)
        {
            StepLive(session);
        }

        if (career.Ending is not { PrimaryMet: false, Result.HullLost: true } ending)
        {
            ctx.Check(false, $"the gang's {def.Node} down loses the defence with the hull ({hulls.SurvivorsOf(def.Node)} bag(s) standing, {career.Ending})");
            return;
        }

        var outcome = state.CompleteSortie(ending.Result);
        var reread = CareerStore.Deserialize(CareerStore.Serialize(state));
        ctx.Check(state.Finished && outcome.Plunder == 0 && state.Jobs.PendingDefence == null && state.Jobs.TakeDefence() == null && reread is { Finished: true },
            $"the debrief finishes the career ({state.Finished}), plunders {outcome.Plunder}, refuses the next defence and reads back finished ({reread?.Finished})");
    }

    // B15: the navy's hull holds off the mooring on the enemy team, and the law's roster ace leads the raid. The raiders
    // down win it with the hull still up, and the debrief settles the ace.
    private static void BeatTheHunt(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, CareerState state, CareerSortieSpec sortie)
    {
        var mission = career.Mission;
        var law = sortie.Ace is { } spec ? state.Rivals.Ace(spec.Id) : null;
        ctx.Check(career.Defence && sortie.Target == CareerPorts.Of("kapuai")?.Nation && law is { State: AceState.Active } && law.Gang == sortie.Target && mission.Ace?.Roster == law.Id,
            $"the hunt is {sortie.Target}'s law, led by its roster ace {law?.Name} ({law?.Id}, flying {mission.Ace?.Name} {mission.Ace?.Roster})");
        if (law == null || mission.EnemyZeppelin is not { } site || career.EnemyHull is not { } def || session.ZeppelinHulls is not { } hulls || career.GangHull == null)
        {
            ctx.Check(false, $"the navy's hull is built ({mission.EnemyZeppelin?.Node}, record read {career.EnemyHull != null}, runtime {session.ZeppelinHulls != null})");
            return;
        }

        int index = Enumerable.Range(0, hulls.LiveCount).FirstOrDefault(i => hulls.NodeAt(i) == def.Node, -1);
        float off = index < 0 ? float.MaxValue : hulls.HullPositionAt(index)?.DistanceTo(site.Position) ?? float.MaxValue;
        float standoff = new Vector2(site.Position.X - mission.Centre.X, site.Position.Z - mission.Centre.Z).Length();
        ctx.Check(def.Node == SiteCatalogue.ClientFallbackNode && hulls.LiveCount == 2 && hulls.NodeAt(0) == career.GangHull.Node && off < 1f
                && Mathf.IsEqualApprox(standoff, CareerTunes.Default.Contracts.HuntStandoff, 1f),
            $"the navy's {def.Node} holds {off:0.0} m from its seat, {standoff:0} m off the mooring, beside the gang's {hulls.NodeAt(0)} ({hulls.LiveCount} hulls)");
        var parts = new List<HullPart>();
        hulls.CollectHullParts(Math.Max(0, index), parts);
        var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        ctx.Check(pools.Count > 0 && pools.All(p => p.Team == InstantActionRuntime.EnemyTeam) && hulls.BroadsideSparesAircraft && hulls.BroadsideOf(def.Node) != null,
            $"its {pools.Count} damage pools are on the enemy team {InstantActionRuntime.EnemyTeam}, its broadside sparing aircraft ({hulls.BroadsideSparesAircraft})");
        CheckAce(ctx, session, career);
        for (float t = 0f; t < 15f && hulls.BroadsideOf(def.Node)?.CannonsEngaged != true; t += GameClock.FixedDt)
        {
            StepLive(session);
        }

        ctx.Check(hulls.BroadsideOf(def.Node)?.CannonsEngaged == true,
            $"its broadside engages with the gang within {def.CannonFireRange ?? 0f:0} m (nearest {career.GangFlight.Gang.Min(g => g.Aircraft.WorldPosition.DistanceTo(site.Position)):0} m)");
        if (DownEveryRaider(ctx, session, career, captain) is not { PrimaryMet: true } ending || hulls.IsDead(def.Node))
        {
            ctx.Check(false, $"every raider down wins the hunt with the navy's hull up ({career.Ending}, hull dead {hulls.IsDead(def.Node)})");
            return;
        }

        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check(outcome.Aces.GetValueOrDefault(law.Id) is AceFate.Killed or AceFate.Captured && law.State != AceState.Active && !state.Finished,
            $"the debrief settles the law's ace {law.Name}: {string.Join(", ", outcome.Aces.Select(a => $"{a.Key} {a.Value}"))}, now {law.State}");
    }

    // One Legends mission in its seats, the session built as the menu would with the sortie ending caught. The film is
    // skipped, then the flight runs until the ending or 60 s.
    private static SortieEnding? FlyLegends(TestContext ctx, CareerSortieSpec seats, int seq, Action<GameSession, FlightController> fly)
    {
        var ambient = NetCombatSuites.Ambient.Save();
        var captainSeat = seats.Seats![0];
        var spec = SessionSpec.FromLegends(SessionSpec.Parse(new[] { "--det", "--mute", "--no-pads" }), seq, seats,
            new[] { StockAirframes.Node(captainSeat.Build.Airframe) }, new[] { captainSeat.Fit }, new[] { captainSeat.Build });
        var pane = new SubViewport { Size = new Vector2I(320, 180), OwnWorld3D = true, World3D = new World3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var camera = new Camera3D();
        var sun = new DirectionalLight3D();
        pane.AddChild(camera);
        pane.AddChild(sun);
        ctx.Host.AddChild(pane);
        SortieEnding? ended = null;
        var paths = new BasePaths(RepoRoot: ctx.RepoRoot, DataRoot: ctx.DataRoot) { Game = ctx.Game, Data = ctx.Data };
        var session = new GameSession(spec, new LauncherContext
        {
            Decode = ctx.Decode,
            Paths = paths,
            ProbeRunner = new ProbeRunner(paths),
            CaptureDirector = new CaptureDirector(spec),
            MasterSeed = 1,
            Camera = camera,
            Orbit = new Flight.Camera.OrbitCamera(camera),
            Sun = sun,
            Env = new Godot.Environment(),
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
            CareerSortieEnded = e => ended ??= e,
        });
        pane.AddChild(session);
        try
        {
            if (!session.StartSession() || session.Campaign == null || session.Legends == null || session.SeatRigs.FirstOrDefault()?.Controller is not { } captain)
            {
                ctx.Check(false, $"Legends seq {seq} builds a campaign mission with the gang's seats (campaign={session.Campaign != null}, legends={session.Legends != null})");
                return null;
            }

            PastTheLaunch(session);
            StepLive(session);
            ctx.Check(ReferenceEquals(session.Legends.Aircraft[0], captain), $"seq {seq} seats the captain's aircraft");
            fly(session, captain);
            for (float t = 0f; t < 60f && ended == null; t += GameClock.FixedDt)
            {
                StepLive(session);
            }

            ctx.Check(ended != null && ReferenceEquals(ended, session.Legends.Ended), $"seq {seq} ends as a career sortie ending, once");
            return ended;
        }
        finally
        {
            session.Free();
            pane.Free();
            ambient.Restore();
        }
    }

    private static void FlySortie(TestContext ctx, ulong seed, Action<TestContext, GameSession, CareerDirector, FlightController> ending,
        Func<SessionSpec, SessionSpec>? seat = null, string chapter = Hawaii, bool wayOut = false, string? stage = null)
    {
        var ambient = NetCombatSuites.Ambient.Save();
        var args = new[] { $"--career-seed={seed}", "--det", "--mute", "--no-pads" };
        var spec = SessionSpec.Parse(stage == null ? args : args.Append($"--stage={stage}").ToArray());
        spec = seat?.Invoke(spec) ?? spec;
        var pane = new SubViewport { Size = new Vector2I(320, 180), OwnWorld3D = true, World3D = new World3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var camera = new Camera3D();
        var sun = new DirectionalLight3D();
        pane.AddChild(camera);
        pane.AddChild(sun);
        ctx.Host.AddChild(pane);
        var paths = new BasePaths(RepoRoot: ctx.RepoRoot, DataRoot: ctx.DataRoot) { Game = ctx.Game, Data = ctx.Data };
        var session = new GameSession(spec, new LauncherContext
        {
            Decode = ctx.Decode,
            Paths = paths,
            ProbeRunner = new ProbeRunner(paths),
            CaptureDirector = new CaptureDirector(spec),
            MasterSeed = 1,
            Camera = camera,
            Orbit = new Flight.Camera.OrbitCamera(camera),
            Sun = sun,
            Env = new Godot.Environment(),
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
            CareerOrders = PlainChart,
        });
        pane.AddChild(session);
        try
        {
            bool built = session.StartSession();
            if (!built || session.Career is not { } career || session.SeatRigs.FirstOrDefault()?.Controller is not { } captain)
            {
                ctx.Check(false, $"--career-seed={seed} builds a career sortie with a captain (built={built}, director={session.Career != null})");
                return;
            }

            // A gang pinned out of flight never launches, and its ending asks only that. The sortie's own checks run without the flag.
            if (spec.Labs.DebugSpectateEnemies)
            {
                ending(ctx, session, career, captain);
                return;
            }

            var mission = career.Mission;
            ctx.Note($"--career-seed={seed}: {career.Contract.Job} threat {career.Contract.Threat}, {mission.Enemies.Count} enemies, {mission.Targets.Count} targets");
            ctx.Check(session.Spec.World.Chapter == chapter && session.Spec.World.Mission == CareerDirector.HostMission && session.InstantAction == null,
                $"the sortie flies {session.Spec.World.Chapter}/{session.Spec.World.Mission} with no Instant Action mission");
            if (mission.Zeppelin != null)
            {
                Launched(ctx, career, captain);
            }
            else
            {
                ctx.Check(captain.WorldPosition.DistanceTo(mission.PlayerStart) < 1f && captain.NoseDirection.Dot(career.Start.Forward) > 0.999f,
                    $"the captain starts {captain.WorldPosition.DistanceTo(mission.PlayerStart):0.00} m from the spec's start, nose on its heading");
            }

            ctx.Same(mission.Enemies.Count, career.Opposition.Enemies.Count, $"every specced enemy spawned");
            ctx.Check(career.Opposition.Enemies.All(e => e.Flight.Wave != EnemyWave.Initial || e.Flight.Leg > 0 ? e.Aircraft.Inert : e.Aircraft.InPlay),
                $"the first wave flies and the reserve, any ambush and any later leg's group stand inert ({career.Opposition.Enemies.Count(e => e.Aircraft.Inert)} inert)");
            CheckSeats(ctx, session, career, captain);
            if (career.Mission.Zeppelin != null)
            {
                Moored(ctx, session, career);
            }
            else
            {
                NoZeppelin(ctx, session, career);
            }

            // B12: IA1 builds Instant Action's zeppelin switched off; a sortie shows it only where it builds it. A generated
            // world builds it only when flown.
            bool flown = career.Hulls.Any(h => h.Def.Node == SiteCatalogue.ClientFallbackNode);
            var mp1 = session.WorldRuntime?.FindNodes(SiteCatalogue.ClientFallbackNode) ?? Array.Empty<Node3D>();
            ctx.Check((mp1.Count > 0 || (!flown && session.Spec.World.GeneratedSeed != null)) && mp1.All(n => n.IsVisibleInTree() == flown),
                $"{SiteCatalogue.ClientFallbackNode} is {(flown ? "shown" : "hidden")} on this {career.Contract.Job} ({mp1.Count} node(s), {mp1.Count(n => n.IsVisibleInTree())} shown)");

            // Only the way-out flight flies to the map's edge; every other win ends the step its objectives are met.
            if (!wayOut)
            {
                career.MapArea = null;
            }

            ending(ctx, session, career, captain);
        }
        finally
        {
            session.Free();
            pane.Free();
            ambient.Restore();
        }
    }

    // A strike: the reserve waits for the first target, then every target and enemy down wins it.
    private static void Win(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var targets = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        var flak = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
        ctx.Check(targets.Count > 0 && targets.All(t => t.Pool != null && t.Copy.IsInsideTree()),
            $"{targets.Count} target copies stand in the world, each with its own damage pool");
        ctx.Check(flak.All(f => f.Guns.Count > 0 && f.Guns.All(g => g.Activated && g.Team == InstantActionRuntime.EnemyTeam)),
            $"{flak.Count} flak copies, every adopted gun awake and on the enemy team");
        if (targets.Count == 0 || session.WorldRuntime is not { } world)
        {
            return;
        }

        bool reserve = career.Opposition.Enemies.Any(e => e.Flight.Wave == EnemyWave.Reserve);
        career.Step(1f);
        ctx.Check(!career.Opposition.ReserveReleased, $"the reserve holds before any target is destroyed");
        int offered = OfferedTargets(captain);
        ctx.Check(offered == targets.Count, $"the captain's target cycle offers every target as a live enemy objective ({offered} of {targets.Count})");
        Destroy(world, targets[0]);
        ctx.Check(OfferedTargets(captain) == targets.Count - 1, $"a destroyed target leaves the cycle ({OfferedTargets(captain)} offered)");
        career.Step(1f / 60f);
        ctx.Check(career.Opposition.ReserveReleased && career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve).All(e => e.Aircraft.InPlay),
            $"the first target destroyed releases the reserve ({(reserve ? "some" : "none")} specced)");
        foreach (var target in targets)
        {
            Destroy(world, target);
        }

        // The trigger's draw, as FireControl makes it: a burst out of the captain's first gun.
        var gun = captain.Weapons.Loadout?.FirableGuns.FirstOrDefault(g => g.Ammo >= FiredBurst);
        if (gun != null)
        {
            gun.Ammo -= FiredBurst;
        }

        bool first = true;
        foreach (var (_, aircraft) in career.Opposition.Enemies)
        {
            // The captain's shot credits the first; every other falls to no one.
            aircraft.DebugForceCrash(first ? captain.PlayerIndex : null);
            first = false;
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false, Quit: false } end && end.Met.Count == career.Mission.Objectives.Count,
            $"every target and enemy down ends the sortie won: primary {career.Ending?.PrimaryMet}, {career.Ending?.Met.Count} of {career.Mission.Objectives.Count} objectives");
        FlyOut(ctx, session, career, captain);
        var result = career.Ending?.Result;
        var report = result?.Planes.FirstOrDefault(p => p.Plane == 0);
        int fired = report?.RoundsFired.Values.Sum() ?? 0;
        ctx.Check(result is { PrimaryMet: true } && report is { Crashed: false, Kills: 1 } && gun != null && fired == FiredBurst,
            $"the result pays the primary and the captain's plane reports {fired} round(s) fired of a {FiredBurst} burst and {report?.Kills} kill(s) ({string.Join(", ", report?.RoundsFired.Select(r => $"{r.Key}={r.Value}") ?? Array.Empty<string>())})");
        ctx.Check(result?.Planes.Count == career.GangFlight.Gang.Count && result.Planes.Skip(1).All(p => !p.Crashed && p.Kills == 0),
            $"every seated gang plane reports: {result?.Planes.Count} of {career.GangFlight.Gang.Count}");

        // B12: a record per enemy down, its fit read off the spawned plane and its bail the down's own fact.
        var downs = result?.EnemyDowns ?? new List<EnemyDown>();
        var enemies = career.Opposition.Enemies;
        bool matched = downs.Count == enemies.Count && downs.Zip(enemies).All(p =>
            p.First.Airframe == p.Second.Flight.Airframe && p.First.Bailed == p.Second.Aircraft.BailedOut
            && p.First.Guns.Count == CustomPlaneDef.GunSlots && p.First.Engine == 1);
        string listed = string.Join("; ", downs.Select(d => FormattableString.Invariant($"airframe {d.Airframe} guns {string.Join("/", d.Guns.Select(g => g.Calibre?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"))} rockets {d.Rockets.Values.Sum()} {(d.OverLand ? "land" : "water")} bailed={d.Bailed} gang={d.ByGang}")));
        ctx.Check(matched && downs.Count > 0 && downs[0].ByGang && downs.Skip(1).All(d => !d.ByGang) && downs.All(d => d.Guns.Any(g => !g.IsEmpty)),
            $"every enemy down leaves a record with its airframe, guns and the stock engine, the captain's kill alone by the gang ({downs.Count} of {enemies.Count}: {listed})");
    }

    // A strike naming several sites: the first site down meets its own primary alone. Then a quit, or every site and enemy down.
    private static void StrikeSites(TestContext ctx, GameSession session, CareerDirector career, bool all)
    {
        PastTheLaunch(session);
        OwnDumps(ctx, session, career);
        var sites = career.Mission.Objectives.Where(o => o.Kind == ObjectiveKind.DestroyTargets).ToList();
        var standing = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        ctx.Check(sites.Count >= 2 && sites.All(o => o.Primary) && sites.Select(o => o.Site).SequenceEqual(Enumerable.Range(0, sites.Count)),
            $"the strike names {sites.Count} sites, each its own primary");
        ctx.Check(sites.All(o => standing.Any(t => t.Site == o.Site)),
            $"every site's targets stand in the world: {string.Join(", ", sites.Select(o => $"site {o.Site + 1} {standing.Count(t => t.Site == o.Site)}"))}");
        if (sites.Count < 2 || session.WorldRuntime is not { } world)
        {
            return;
        }

        foreach (var target in standing.Where(t => t.Site == 0))
        {
            Destroy(world, target);
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending == null && career.Site.IsMet(sites[0]) && !sites.Skip(1).Any(career.Site.IsMet),
            $"the first site destroyed meets its own objective alone and the sortie flies on (ending {career.Ending?.ToString() ?? "none"})");
        if (!all)
        {
            career.Quit();
            var stamps = career.Ending is { } quit ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, quit) : Array.Empty<bool>();
            ctx.Check(career.Ending is { PrimaryMet: false, Quit: true } && stamps.Take(sites.Count).SequenceEqual(sites.Select(o => o.Site == 0)),
                $"a quit fails the contract and the debrief stamps the first site MET and every other MISSED: [{string.Join(", ", stamps)}]");
            double share = standing.Count(t => t.Site == 0) / (double)standing.Count;
            ctx.Check(career.Contract.Tip && career.Ending?.Result.LootShare == share && share is > 0.0 and < 1.0,
                $"the quit keeps the loot of the targets down: {career.Ending?.Result.LootShare:0.00} of the haul, {share:0.00} of the targets");
            return;
        }

        foreach (var target in standing)
        {
            Destroy(world, target);
        }

        foreach (var (_, aircraft) in career.Opposition.Enemies)
        {
            aircraft.DebugForceCrash();
        }

        career.Step(1f / 60f);
        var won = career.Ending is { } end ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, end) : Array.Empty<bool>();
        ctx.Check(career.Ending is { PrimaryMet: true, Quit: false } && won.Count == career.Mission.Objectives.Count && won.All(met => met),
            $"every site and enemy down wins the strike and the debrief stamps every objective MET: [{string.Join(", ", won)}]");
    }

    // A waypoint patrol: the first waypoint reached meets its own primary alone and wakes the next leg. Then a quit, or the rest and every enemy.
    private static void FlyWaypoints(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, bool all)
    {
        PastTheLaunch(session);
        var route = career.Mission.Waypoints;
        var points = career.Mission.Objectives.Where(o => o.Kind == ObjectiveKind.ReachWaypoint).ToList();
        ctx.Check(route.Count >= 3 && points.All(o => o.Primary) && points.Select(o => o.Site).SequenceEqual(Enumerable.Range(0, route.Count)),
            $"the patrol flies {route.Count} waypoints, each its own primary");
        if (career.MapArea is { } area)
        {
            ctx.Note($"waypoints {string.Join(", ", route.Select(w => $"({w.X:0},{w.Y:0},{w.Z:0})"))} in the map area {area}, launch ({career.Mission.PlayerStart.X:0},{career.Mission.PlayerStart.Z:0})");
            ctx.Check(route.All(w => area.HasPoint(new Vector2(w.X, w.Z))),
                $"every waypoint lies inside the world's map area {area}: {string.Join(", ", route.Select(w => $"({w.X:0},{w.Y:0},{w.Z:0})"))}");
        }

        var groups = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).ToList();
        ctx.Check(groups.Count > 0 && groups.All(e => e.Flight.Leg >= 0 && e.Aircraft.Inert == e.Flight.Leg > 0),
            $"each leg's group spawned, the first's flying and the later ones inert: {string.Join(", ", groups.GroupBy(e => e.Flight.Leg).Select(g => $"leg {g.Key + 1} {g.Count()}{(g.All(e => e.Aircraft.Inert) ? " inert" : "")}"))}");
        if (route.Count < 3)
        {
            return;
        }

        void Reach(int k)
        {
            captain.WarpTo(route[k], MissionGenerator.HeadingTo(route[k], route[Math.Min(k + 1, route.Count - 1)]), 60f);
            career.Step(1f / 60f);
        }

        // The captain flown out of reach first: nothing is met.
        captain.WarpTo(route[0] + new Vector3(CareerTunes.Default.Sortie.WaypointRadius * 2f, 0f, 0f), 0f, 60f);
        career.Step(1f / 60f);
        ctx.Check(career.Site.Reached == 0 && !career.Site.IsMet(points[0]), $"{CareerTunes.Default.Sortie.WaypointRadius * 2f:0} m off the first waypoint reaches nothing");
        Reach(0);
        ctx.Check(career.Ending == null && career.Site.IsMet(points[0]) && !points.Skip(1).Any(career.Site.IsMet),
            $"the first waypoint reached meets its own objective alone and the sortie flies on (ending {career.Ending?.ToString() ?? "none"})");
        ctx.Check(groups.All(e => e.Aircraft.Inert == e.Flight.Leg > 1),
            $"the second leg's group comes in, the later ones still wait: {string.Join(", ", groups.Select(e => $"leg {e.Flight.Leg + 1} {(e.Aircraft.Inert ? "inert" : "flying")}"))}");
        if (!all)
        {
            // The third waypoint before the second counts for nothing: the route is flown in order.
            Reach(2);
            ctx.Check(career.Site.Reached == 1, $"the third waypoint before the second reaches nothing ({career.Site.Reached} reached)");
            career.Quit();
            var stamps = career.Ending is { } quit ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, quit) : Array.Empty<bool>();
            ctx.Check(career.Ending is { PrimaryMet: false, Quit: true } && stamps.Take(points.Count).SequenceEqual(points.Select(o => o.Site == 0)),
                $"a quit fails the contract and the debrief stamps the first waypoint MET and every other MISSED: [{string.Join(", ", stamps)}]");
            return;
        }

        for (int k = 1; k < route.Count; k++)
        {
            Reach(k);
        }

        ctx.Check(career.Ending == null && points.All(career.Site.IsMet) && groups.All(e => !e.Aircraft.Inert),
            $"every waypoint reached in order with the first wave up leaves the sortie open, every group flying (ending {career.Ending?.ToString() ?? "none"})");

        // The first wave down releases the reserve, which goes down on the next pass.
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var (_, aircraft) in career.Opposition.Enemies)
            {
                aircraft.DebugForceCrash();
            }

            career.Step(1f / 60f);
        }

        var won = career.Ending is { } end ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, end) : Array.Empty<bool>();
        ctx.Check(career.Ending is { PrimaryMet: true, Quit: false } && won.Count == career.Mission.Objectives.Count && won.All(met => met),
            $"every waypoint and enemy down wins the patrol and the debrief stamps every objective MET: [{string.Join(", ", won)}]");
    }

    // D31: a level pass through the crate's sensor hooks it. Then a win carries it home, or the carrier down loses it.
    private static void HookTheCrate(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, bool carry)
    {
        PastTheLaunch(session);
        var tunes = career.Tunes;
        var objectives = career.Mission.Objectives.ToList();
        int index = objectives.FindIndex(o => o.Kind == ObjectiveKind.HookCrate);
        var dump = career.Site.Targets.FirstOrDefault(t => t.Prefab != MissionGenerator.FlakPrefab);
        if (career.Site.Crate is not { } crate || index < 0 || dump?.Copy is not { } holder || captain.PlaneModel is not { } model)
        {
            ctx.Check(false, $"the strike specs a crate to hook (objective {index}) and places it ({career.Site.Crate != null}) by a dump ({dump != null})");
            return;
        }

        // The crate stands clear of the dump's blast, on no collider and no pool, its hook in and its secondary open.
        float off = new Vector2(crate.Node.GlobalPosition.X - holder.GlobalPosition.X, crate.Node.GlobalPosition.Z - holder.GlobalPosition.Z).Length();
        ctx.Check(crate.Node.IsVisibleInTree() && off > tunes.Sortie.CrateOffset - 0.5f && off < (2f * tunes.Sortie.CrateOffset) + 0.5f && crate.Node.FindChildren("*", "CollisionObject3D", true, false).Count == 0
                && career.Site.Targets.All(t => t.Copy != crate.Node) && !crate.HookOut && !career.Site.IsMet(objectives[index]),
            $"the crate stands {off:0.0} m off {holder.Name} with no collider and no pool, the hook in and its secondary open");
        var ground = crate.Node.GlobalPosition.Lerp(holder.GlobalPosition, 0.5f);
        var standing = Transform3D.Identity.Translated(ground + (holder.GlobalBasis.Z * 60f) + new Vector3(0f, 30f, 0f)).LookingAt(ground, Vector3.Up);
        if (carry && Photograph(ctx, session, standing, 55f) is { } before)
        {
            string png = System.IO.Path.Combine(ctx.ScratchDir, "career-crate-hook", "standing.png");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
            before.SavePng(png);
            ctx.Note($"the dump and its loose crate: {png}");
        }

        // The enemies down first, so nothing but the pass moves the sortie.
        foreach (var (_, aircraft) in career.Opposition.Enemies)
        {
            aircraft.DebugForceCrash();
        }

        // The run in from the side where the ground lies lowest, so the pass never meets the hill a site stands under.
        float Rise(Vector3 way) => new[] { 20f, 40f, 60f, 80f }.Max(d =>
            career.Site.Ground?.Sample(crate.Sensor.X + (way.X * d), crate.Sensor.Z + (way.Z * d)) is { } g ? g.Height : float.MaxValue);
        var away = Enumerable.Range(0, 16).Select(i => new Vector3(Mathf.Sin(i * Mathf.Tau / 16f), 0f, Mathf.Cos(i * Mathf.Tau / 16f))).MinBy(Rise);
        var from = crate.Sensor + (away * 80f);
        captain.WarpTo(from, MissionGenerator.HeadingTo(from, crate.Sensor), 40f);
        StepLive(session);
        ctx.Check(crate.HookOut && crate.Carrier == null, $"a level plane {from.DistanceTo(crate.Sensor):0} m off the sensor puts the hook out (out {crate.HookOut})");
        float closest = float.MaxValue;
        for (int step = 0; step < 6f / GameClock.FixedDt && crate.Carrier == null; step++)
        {
            StepLive(session);
            closest = Mathf.Min(closest, captain.WorldPosition.DistanceTo(crate.Sensor));
        }

        StepLive(session);
        var hung = model.GlobalPosition - crate.Node.GlobalPosition;
        ctx.Check(crate.Carrier == captain && crate.Node.GetParent() == model && Mathf.Abs(hung.Length() - CrateHook.HangMetres) < 0.5f && crate.Node.IsVisibleInTree(),
            $"the pass hooks the crate {closest:0.0} m from the sensor's middle and it hangs {hung.Length():0.0} m under the plane (carrier {crate.Carrier?.Name})");
        ctx.Check(career.Site.IsMet(objectives[index]) && HudLines(captain).Contains("SECONDARY COMPLETE: HOOK THE LOOSE CRATE", StringComparison.Ordinal) && career.Ending == null,
            $"the hooked crate meets its secondary and the sortie flies on: {HudLines(captain)}");
        var hook = DockingHook(captain);
        ctx.Check(hook != null && hook.IsVisibleInTree() && HookReach(hook) > 0f,
            $"the plane's hook {hook?.Name.ToString() ?? "(none found)"} is swinging out (arm scale {(hook == null ? 0f : HookReach(hook)):0.00})");

        // The crate under the plane in flight, for the user.
        var at = model.GlobalPosition;
        var side = captain.GlobalBasis.X;
        var eye = Transform3D.Identity.Translated(at + (side * 22f) + (captain.NoseDirection * 10f) + (Vector3.Down * 2f)).LookingAt(at + (Vector3.Down * (CrateHook.HangMetres * 0.5f)), Vector3.Up);
        if (carry && Photograph(ctx, session, eye, 50f) is { } shot)
        {
            string png = System.IO.Path.Combine(ctx.ScratchDir, "career-crate-hook", "hooked.png");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
            shot.SavePng(png);
            ctx.Note($"the hooked crate under the plane: {png}");
        }

        if (!carry)
        {
            captain.DebugForceCrash();
            career.Step(1f / 60f);
            ctx.Check(career.Ending is { CaptainDown: true } lost && !lost.Met.Contains(objectives[index]) && lost.Result.Crates.Values.Sum() == 0 && !crate.Carried,
                $"the carrier down loses the crate: the secondary unmet and no crate in the result ({career.Ending})");
            return;
        }

        if (session.WorldRuntime is { } world)
        {
            foreach (var target in career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab))
            {
                Destroy(world, target);
            }
        }

        // The first target down released the reserve, so it goes down too.
        foreach (var (_, aircraft) in career.Opposition.Enemies.Where(e => e.Aircraft.InPlay))
        {
            aircraft.DebugForceCrash();
        }

        career.Step(1f / 60f);
        var stamps = career.Ending is { } end ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, end) : Array.Empty<bool>();
        var result = career.Ending?.Result;
        var cargo = CrateHook.Cargo(career.Contract.Seed);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } && stamps.Count == objectives.Count && stamps.All(met => met),
            $"the dump destroyed wins the strike with the crate still hooked, every objective stamped MET: [{string.Join(", ", stamps)}]");
        ctx.Check(result != null && result.SecondariesMet == objectives.Count(o => !o.Primary && o.Kind != ObjectiveKind.HookCrate)
                && result.Crates.Count == cargo.Count && result.Crates.All(c => cargo.GetValueOrDefault(c.Key) == c.Value),
            $"the result carries the crate as cargo and pays no secondary for it: {result?.SecondariesMet} secondaries, crates [{string.Join(", ", result?.Crates.Select(c => $"{c.Key} {c.Value}") ?? Array.Empty<string>())}]");
    }

    // A recon: each checkpoint met only under its ceiling, in order, then the captain leaving the last wins with no enemy down.
    private static void FlyRecon(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var tunes = CareerTunes.Default;
        var route = career.Mission.Waypoints;
        var points = career.Mission.Objectives.Where(o => o.Kind == ObjectiveKind.ReachWaypoint).ToList();
        var flak = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
        ctx.Check(route.Count >= tunes.Contracts.ReconCheckpoints.Min && points.Select(o => o.Site).SequenceEqual(Enumerable.Range(0, route.Count)) && points.All(o => o.Primary)
                && career.Mission.Objectives[^1] == new MissionObjective(ObjectiveKind.LeaveArea, true),
            $"the recon names {route.Count} checkpoints, each its own primary, then leaving");
        ctx.Check(flak.Count == career.Mission.Targets.Count && flak.All(f => f.Copy.IsInsideTree() && f.Guns.All(g => g.Activated))
                && flak.All(f => new Vector2(f.Copy.GlobalPosition.X - route[f.Site].X, f.Copy.GlobalPosition.Z - route[f.Site].Z).Length() <= 200f + tunes.Sortie.MaxPlacementShift),
            $"{flak.Count} of {career.Mission.Targets.Count} flak copies stand armed within 200 m and the ground fit's shift of their checkpoints: {string.Join(", ", flak.Select(f => $"site {f.Site} {(f.Copy.IsInsideTree() ? "in" : "out")} {f.Guns.Count(g => g.Activated)}/{f.Guns.Count} armed {new Vector2(f.Copy.GlobalPosition.X - route[f.Site].X, f.Copy.GlobalPosition.Z - route[f.Site].Z).Length():0} m"))}");
        ctx.Check(career.Site.Ground != null && Enumerable.Range(0, route.Count).All(k => career.Site.Ceiling(k) > tunes.CheckpointCeiling - 1f),
            $"each ceiling stands {tunes.CheckpointCeiling:0} m over the built ground: {string.Join(", ", Enumerable.Range(0, route.Count).Select(k => $"{career.Site.Ceiling(k):0} m"))}");
        if (route.Count < tunes.Contracts.ReconCheckpoints.Min)
        {
            return;
        }

        void Pass(int k, float over)
        {
            var at = route[k] with { Y = career.Site.Ceiling(k) + over };
            captain.WarpTo(at, MissionGenerator.HeadingTo(at, route[Math.Min(k + 1, route.Count - 1)]), 60f);
            career.Step(1f / 60f);
        }

        Pass(0, 100f);
        ctx.Check(career.Site.Reached == 0 && !career.Site.IsMet(points[0]), $"a pass 100 m over the first checkpoint's ceiling counts nothing ({career.Site.Reached} reached)");
        Pass(0, -50f);
        ctx.Check(career.Site.IsMet(points[0]) && !points.Skip(1).Any(career.Site.IsMet) && career.Ending == null,
            $"a pass 50 m under it meets the first checkpoint alone and the sortie flies on ({career.Site.Reached} reached)");
        for (int k = 1; k < route.Count; k++)
        {
            Pass(k, -50f);
        }

        var leave = career.Mission.Objectives[^1];
        ctx.Check(points.All(career.Site.IsMet) && !career.Site.IsMet(leave) && career.Ending == null,
            $"every checkpoint passed leaves the sortie open until the flight leaves (ending {career.Ending?.ToString() ?? "none"})");
        var away = new Vector3(route[^1].X - route[0].X, 0f, route[^1].Z - route[0].Z).Normalized();
        var gone = route[^1] + (away * (tunes.ReconLeave + 200f)) + new Vector3(0f, 300f, 0f);
        // The wingmen held over the last checkpoint while the captain alone flies clear.
        var wingmen = career.GangFlight.Flying.Where(p => p != captain).ToList();
        int abreast = 0;
        foreach (var plane in wingmen)
        {
            plane.WarpTo(route[^1] + new Vector3(200f * ++abreast, 300f, 0f), 0f, 60f);
        }

        captain.WarpTo(gone, MissionGenerator.HeadingTo(route[^1], gone), 60f);
        career.Step(1f / 60f);
        var won = career.Ending is { } end ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, end) : Array.Empty<bool>();
        ctx.Check(wingmen.Count > 0 && career.Ending is { PrimaryMet: true, Quit: false } && won.Count == career.Mission.Objectives.Count && won.All(met => met)
                && career.Ending.Result.EnemyDowns.Count == 0,
            $"the captain {tunes.ReconLeave + 200f:0} m past the last checkpoint, {wingmen.Count} wingman(s) still over it, wins the recon with no enemy down and every objective stamped MET: [{string.Join(", ", won)}]");
        if (career.Mission.Zeppelin is { } hull)
        {
            float ring = tunes.ReconLeave + tunes.CheckpointRadius;
            ctx.Check(route.All(p => new Vector2(p.X - hull.Position.X, p.Z - hull.Position.Z).Length() >= ring),
                $"every checkpoint stands {ring:0} m or more from the gang's zeppelin: {string.Join(", ", route.Select(p => $"{new Vector2(p.X - hull.Position.X, p.Z - hull.Position.Z).Length():0} m"))}");
        }
    }

    // The whole gang warped abreast in 50 m steps along the launch, every checkpoint and the way out, 60 m over the ground under it.
    // The way out leaves the last checkpoint on the bearing farthest from every net.
    private static void FlyReconOnTheDeck(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var tunes = career.Tunes;
        var route = career.Mission.Waypoints;
        var nets = career.Opposition.Enemies.Where(e => e.Flight.Net >= 0).ToList();
        var middles = nets.Select(e => career.Opposition.NetCentre(e.Flight.Net)).Distinct().ToList();
        ctx.Check(nets.Count == career.Opposition.Enemies.Count && nets.Count > 0 && nets.All(e => e.Aircraft.InPlay && e.Aircraft.Pilot?.Tether is { Radius: 0f }),
            $"every one of {nets.Count} enemies flies asleep in a net, {middles.Count} nets");
        var out1 = Enumerable.Range(0, 12).Select(i => new Vector3(MathF.Sin(MathF.Tau * i / 12f), 0f, MathF.Cos(MathF.Tau * i / 12f)))
            .MaxBy(d => middles.Min(m => new Vector2(m.X - route[^1].X - (d.X * 1200f), m.Z - route[^1].Z - (d.Z * 1200f)).Length()));
        var path = new List<Vector3> { captain.WorldPosition };
        path.AddRange(route);
        path.Add(route[^1] + (out1 * (tunes.ReconLeave + 200f)));
        var gang = career.GangFlight.Flying.ToList();
        float lowest = float.MaxValue;
        for (int leg = 1; leg < path.Count && career.Ending == null; leg++)
        {
            var from = path[leg - 1] with { Y = 0f };
            var to = path[leg] with { Y = 0f };
            int steps = Math.Max(1, (int)(from.DistanceTo(to) / 50f));
            for (int s = 1; s <= steps && career.Ending == null; s++)
            {
                var at = from.Lerp(to, (float)s / steps);
                for (int i = 0; i < gang.Count; i++)
                {
                    var p = at + new Vector3(60f * i, 0f, 0f);
                    gang[i].WarpTo(p with { Y = (career.Site.Ground?.Sample(p.X, p.Z)?.Height ?? 0f) + 60f }, MissionGenerator.HeadingTo(from, to), 60f);
                }

                lowest = Math.Min(lowest, middles.Min(m => new Vector2(m.X - at.X, m.Z - at.Z).Length()));
                career.Step(1f / 60f);
            }
        }

        ctx.Note($"recon on the deck: {lowest:0} m from the nearest net at the closest");
        ctx.Check(career.Ending is { PrimaryMet: true } && career.Opposition.NetsWoken == 0 && nets.All(e => e.Aircraft.Pilot?.Tether is { Radius: 0f })
                && !HudLines(captain).Contains("SPOTTED", StringComparison.Ordinal),
            $"the gang on the deck along {route.Count} checkpoints and out, {lowest:0} m from the nearest net at its closest, wins with no net woken ({career.Opposition.NetsWoken} woken, ending {career.Ending?.ToString() ?? "none"})");
    }

    // Net 1 approached on the deck then above the ceiling; one of its planes dragged past its leash and stepped once, then the gang back.
    private static void WakeAndLeashANet(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var tunes = career.Tunes;
        var net = career.Opposition.Enemies.Where(e => e.Flight.Net == 0).Select(e => e.Aircraft).ToList();
        var middle = career.Opposition.NetCentre(0);
        var away = new Vector3(middle.X - career.Mission.Waypoints[0].X, 0f, middle.Z - career.Mission.Waypoints[0].Z).Normalized();
        float Ground(Vector3 p) => career.Site.Ground?.Sample(p.X, p.Z)?.Height ?? 0f;
        var gang = career.GangFlight.Flying.ToList();

        void Hold(Vector3 at, float over)
        {
            for (int i = 0; i < gang.Count; i++)
            {
                var p = at + new Vector3(0f, 0f, 30f * i);
                gang[i].WarpTo(p with { Y = Ground(p) + over }, 0f, 60f);
            }

            career.Step(1f / 60f);
        }

        var near = middle with { Y = 0f } + (away * 900f);
        Hold(near, 60f);
        ctx.Check(net.Count > 0 && career.Opposition.NetsWoken == 0 && net.All(a => a.Pilot?.Tether is { Radius: 0f }),
            $"900 m off net 1 at 60 m over the ground wakes none of its {net.Count} aircraft ({career.Opposition.NetsWoken} woken)");
        Hold(near, tunes.CheckpointCeiling + 150f);
        ctx.Check(career.Opposition.NetsWoken == 1 && net.All(a => a.Pilot?.Tether is { } t && t.Radius == tunes.Sortie.ReconNetLeash) && HudLines(captain).Contains("SPOTTED!", StringComparison.Ordinal),
            $"900 m off it {tunes.CheckpointCeiling + 150f:0} m over the ground wakes it with SPOTTED! ({career.Opposition.NetsWoken} woken, HUD {HudLines(captain)})");

        var pursuer = net[0];
        pursuer.NextPilotInput(1f / 60f);
        bool engaged = pursuer.Pilot?.Gunner?.Disengaged == false;
        var dragged = middle with { Y = 0f } + (away * (tunes.Sortie.ReconNetLeash + 300f));
        Hold(dragged + (away * 200f), tunes.CheckpointCeiling + 150f);
        pursuer.WarpTo(dragged with { Y = Ground(dragged) + 300f }, MissionGenerator.HeadingTo(middle, dragged), 60f);
        career.Step(1f / 60f);
        pursuer.NextPilotInput(1f / 60f);
        var pilot = pursuer.Pilot!;
        var node = pilot.Patrol is { CurrentIndex: >= 0 } walk ? walk.Net.Nodes[walk.CurrentIndex].Position : pursuer.WorldPosition;
        var home = middle - pursuer.WorldPosition;
        bool back = new Vector2(node.X - pursuer.WorldPosition.X, node.Z - pursuer.WorldPosition.Z).Dot(new Vector2(home.X, home.Z)) > 0f;
        ctx.Check(engaged && pilot.Tether is { Radius: 0f } && pilot.Gunner?.Disengaged == true && pilot.SteeringPatrol && back,
            $"woken it engages, and {tunes.Sortie.ReconNetLeash + 300f:0} m from its net with the captain 200 m off it breaks off and steers for its net (engaged {engaged}, tether {pilot.Tether?.Radius:0}, disengaged {pilot.Gunner?.Disengaged}, on its patrol {pilot.SteeringPatrol}, node toward home {back})");

        // The session's own steps fly it, the gang held where it was each step.
        float Off() => new Vector2(pursuer.WorldPosition.X - middle.X, pursuer.WorldPosition.Z - middle.Z).Length();
        float left = Off();
        var parked = gang.Select(a => a.WorldPosition).ToList();
        for (int i = 0; i < 1800; i++)
        {
            for (int g = 0; g < gang.Count; g++)
            {
                gang[g].WarpTo(parked[g], 0f, 60f);
            }

            StepLive(session);
        }

        ctx.Note($"recon leash: the pursuer flies back from {left:0} m to {Off():0} m off its net in 30 s");
        ctx.Check(Off() < tunes.Sortie.ReconNetLeash - 1000f && pilot.Tether is { Radius: 0f } && pilot.Gunner?.Disengaged == true && career.Opposition.NetsWoken == 1,
            $"30 s on it flies back from {left:0} m to {Off():0} m off its net, asleep, the captain still beside the leash ({career.Opposition.NetsWoken} woken)");

        Hold(near, tunes.CheckpointCeiling + 150f);
        ctx.Check(career.Opposition.NetsWoken == 2 && pilot.Tether is { } again && again.Radius == tunes.Sortie.ReconNetLeash,
            $"the gang back 900 m off the net wakes it again ({career.Opposition.NetsWoken} woken, tether {pilot.Tether?.Radius:0})");
    }

    // B12: a smuggling run flown under its ceiling through every checkpoint, after a 4 s climb over it at the first when climb is set.
    private static void FlySmuggling(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, bool climb)
    {
        PastTheLaunch(session);
        var tunes = career.Tunes;
        var route = career.Mission.Waypoints;
        var patrol = career.Opposition.Enemies.ToList();
        ctx.Check(route.Count >= tunes.Contracts.SmuggleCheckpoints.Min && career.Mission.Objectives.All(o => o is { Kind: ObjectiveKind.ReachWaypoint, Primary: true })
                && career.Mission.Targets.Count == 0 && patrol.Count > 0 && patrol.All(e => e.Flight.Wave == EnemyWave.Reserve && e.Aircraft.Inert),
            $"the run names {route.Count} checkpoints and no target, its {patrol.Count} patrol plane(s) all held inert");
        ctx.Check(HudLines(captain).Contains($"MAKE THE DROP IN {CareerBriefing.Clock(career.SmuggleClock)}", StringComparison.Ordinal),
            $"the HUD names the clock {CareerBriefing.Clock(career.SmuggleClock)}: {HudLines(captain)}");

        void Fly(Vector3 at, float over, int k, float seconds)
        {
            var point = at with { Y = career.Site.Ceiling(k) + over };
            captain.WarpTo(point, MissionGenerator.HeadingTo(point, route[Math.Min(k + 1, route.Count - 1)]), 60f);
            for (float t = 0f; t < seconds; t += 1f / 60f)
            {
                career.Step(1f / 60f);
            }
        }

        Fly(route[0], -60f, 0, 1f / 60f);
        ctx.Check(career.Site.Reached == 1 && career.Ending == null, $"the first checkpoint passed 60 m under the ceiling ({career.Site.Reached} reached)");
        ctx.Check(HudLines(captain).Contains($"GET UNDER {tunes.SmuggleCeiling:0} M ABOVE GROUND WITHIN {tunes.Sortie.SmuggleLaunchGrace:0} S", StringComparison.Ordinal),
            $"the drop off the trapeze warns of the ceiling: {HudLines(captain)}");
        if (climb)
        {
            var beside = route[0] + new Vector3(tunes.Sortie.WaypointRadius * 3f, 0f, 0f);
            Fly(beside, 200f, 0, tunes.Sortie.SmuggleLaunchGrace);
            ctx.Check(career.Site.Alerts == 0, $"the {tunes.Sortie.SmuggleLaunchGrace:0} s after the launch flown over the ceiling raise nothing ({career.Site.Alerts} alerts)");
            Fly(route[0], -60f, 0, 1f / 60f);
            Fly(beside, 200f, 0, 2.9f);
            ctx.Check(career.Site.Alerts == 0 && patrol.All(e => e.Aircraft.Inert), $"2.9 s over the ceiling raises nothing ({career.Site.Alerts} alerts)");
            string? warning = captain.MessageStack?.Warning;
            Fly(route[0], -60f, 0, 2f / 60f);
            ctx.Check(warning?.StartsWith("TOO HIGH", StringComparison.Ordinal) == true && captain.MessageStack?.Warning == null,
                $"the red warning shows over the ceiling ({warning}) and clears under it ({captain.MessageStack?.Warning ?? "none"})");
            Fly(beside, 200f, 0, 2.9f);
            Fly(beside, 200f, 0, 1.1f);
            ctx.Check(career.Site.Alerts == 1 && career.Opposition.ReserveReleased && patrol.All(e => e.Aircraft.InPlay && e.Aircraft.Pilot?.Gunner?.Target == captain),
                $"4 s over the ceiling raises one alert and the patrol hunts the captain ({career.Site.Alerts} alerts, {patrol.Count(e => e.Aircraft.Pilot?.Gunner?.Target == captain)} of {patrol.Count} on him)");
        }

        for (int k = 1; k < route.Count; k++)
        {
            Fly(route[k], -60f, k, 1f / 60f);
        }

        int alerts = climb ? 1 : 0;
        var won = career.Ending is { } end ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, end) : Array.Empty<bool>();
        ctx.Check(career.Ending is { PrimaryMet: true, Quit: false } && career.Ending.Result.Alerts == alerts && won.All(met => met)
                && Math.Abs(tunes.Contracts.SmugglePay(alerts) - (climb ? 0.8 : 1.0)) < 1e-9 && patrol.All(e => e.Aircraft.Inert != climb),
            $"the drop made in time wins with {career.Ending?.Result.Alerts} alert(s), the fee paid at {tunes.Contracts.SmugglePay(alerts) * 100:0} %, every checkpoint stamped MET: [{string.Join(", ", won)}]");
    }

    // A rescue with every raider downed as it comes into play, so the pickup is measured alone. The captain is held over the site. The
    // landing and the wait run on the director's step, which drives the puppet; the fly-off runs live. A loss shoots down the
    // pickup or the captain once the pickup is coming in.
    // A generated plains world's tumbleweeds: the profile's count of instances, no collider, and half a second of frame time moving each.
    private static void TumbleweedsRoll(TestContext ctx, GameSession session)
    {
        int want = BiomeProfile.Named("plains")!.Tumbleweeds.Count;
        var weeds = session.FindChild(GeneratedTumbleweeds.NodeName, true, false) as GeneratedTumbleweeds;
        ctx.Check(weeds != null && weeds.Multimesh.InstanceCount == want,
            $"the plains world rolls the profile's {want} tumbleweeds ({(weeds == null ? "no node" : $"{weeds.Multimesh.InstanceCount}")})");
        if (weeds == null)
        {
            return;
        }

        ctx.Check(weeds.FindChildren("*", nameof(CollisionObject3D), true, false).Count == 0, $"no collider stands under the tumbleweeds");
        weeds.Roll(0.5, Vector2.Zero);
        var before = weeds.Poses.Select(p => p.Origin).ToArray();
        weeds.Roll(0.5, Vector2.Zero);
        int moved = Enumerable.Range(0, want).Count(i => weeds.Poses[i].Origin.DistanceTo(before[i]) > 0.5f);
        ctx.Check(moved == want, $"half a second of frame time moves every tumbleweed ({moved} of {want})");
    }

    private static void FlyRescue(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, Lose lose, bool otherAirframe = false)
    {
        PastTheLaunch(session);
        var tunes = career.Tunes;
        var spot = career.Mission.Waypoints.FirstOrDefault();
        var pickup = career.Pickup.Aircraft;
        ctx.Check(pickup is { Inert: true, Team: AimAssist.PlayerTeam } && career.Mission.Waypoints.Count == 1
                && career.Mission.Objectives.Select(o => o.Kind).SequenceEqual(new[] { ObjectiveKind.ReachWaypoint, ObjectiveKind.PickUp }),
            $"the rescue names one site and two primaries, its pickup inert on the gang's team ({pickup?.Inert}, team {pickup?.Team})");
        if (pickup == null)
        {
            return;
        }

        if (otherAirframe)
        {
            pickup = career.Opposition.Enemies.First(e => e.Flight.Airframe != tunes.Sortie.RescuePickupAirframe).Aircraft;
            pickup.Inert = true;
            career.Pickup.Aircraft = pickup;
        }

        const float dt = 1f / 60f;
        float tilt = 0f;
        void Clear()
        {
            tilt = pickup.Held ? Mathf.Max(tilt, Mathf.Abs(pickup.NoseDirection.Y)) : tilt;
            foreach (var (_, enemy) in career.Opposition.Enemies.Where(e => e.Aircraft != pickup && e.Aircraft.InPlay && !e.Aircraft.Crashed))
            {
                enemy.DebugForceCrash();
            }
        }

        var over = spot + new Vector3(0f, 300f, 0f);
        captain.WarpTo(over, MissionGenerator.HeadingTo(career.Mission.PlayerStart, spot), 60f);
        captain.Held = true;
        captain.PlaceHeld(over, over + captain.NoseDirection);
        career.Step(dt);
        ctx.Check(career.Site.Reached == 1 && pickup.Inert, $"the captain over the site reaches it and the pickup still waits ({career.Site.Reached} reached)");
        if (lose == Lose.NoPath)
        {
            // A world whose ground holds no run calls in no pickup, and the rescue ends lost instead of waiting forever.
            career.Site.Ground = null;
            for (float t = 0f; t < tunes.Sortie.RescuePickupDelay + 1f && career.Ending == null; t += dt)
            {
                Clear();
                career.Step(dt);
            }

            ctx.Check(career.Pickup.Stranded && career.Pickup.Aircraft == null && career.Ending is { PrimaryMet: false, CaptainDown: false },
                $"a pickup with no path loses the rescue (ending {career.Ending?.ToString() ?? "none"})");
            return;
        }

        float called = 0f;
        for (; called < tunes.Sortie.RescuePickupDelay + 1f && pickup.Inert; called += dt)
        {
            Clear();
            career.Step(dt);
        }

        var path = career.Pickup.Path;
        ctx.Check(!pickup.Inert && pickup.Held && path != null && called >= tunes.Sortie.RescuePickupDelay - dt,
            $"the pickup comes in held on its path {called:0.0} s after the site is reached ({tunes.Sortie.RescuePickupDelay:0} s wanted)");
        if (path == null)
        {
            return;
        }

        // The approach and the flare, every 2 m, over the built world's ground the site was screened on.
        float under = float.MaxValue;
        for (int leg = 0; leg < 2; leg++)
        {
            for (float f = 0f; f <= 1f; f += 2f / path[leg].DistanceTo(path[leg + 1]))
            {
                var p = path[leg].Lerp(path[leg + 1], f);
                under = Mathf.Min(under, p.Y - (career.Site.Ground?.Sample(p.X, p.Z)?.Height ?? float.MaxValue));
            }
        }

        var touch = career.Site.Ground?.Sample(path[2].X, path[2].Z)?.Height;
        ctx.Note($"the pickup's site {spot.X:0},{spot.Z:0}: its path {string.Join(" > ", path.Select(p => $"({p.X:0},{p.Y:0},{p.Z:0})"))}, clear by {under:0.0} m");
        ctx.Check(under > -0.5f && touch is { } down && Mathf.Abs(path[2].Y - down) < 0.01f,
            $"its approach from {path[0].Y - path[2].Y:0} m over touchdown clears the ground by at least {under:0.0} m and touches down on it, heading {career.Mission.Pickup?.HeadingDeg:0}");
        if (lose == Lose.Pickup)
        {
            pickup.DebugForceCrash();
            career.Step(dt);
            ctx.Check(career.Pickup.Lost && career.Ending is { PrimaryMet: false, CaptainDown: false },
                $"the pickup shot down loses the rescue (ending {career.Ending?.ToString() ?? "none"})");
            return;
        }

        if (lose == Lose.Captain)
        {
            captain.Held = false;
            captain.DebugForceCrash();
            // A relaunch offered holds the ending until it is waited out.
            for (float t = 0f; t < tunes.RelaunchWaitSeconds + 2f && career.Ending == null; t += dt)
            {
                Clear();
                career.Step(dt);
            }

            ctx.Check(!career.Pickup.Lost && career.Ending is { PrimaryMet: false, CaptainDown: true },
                $"the captain shot down with the pickup flying loses the rescue (ending {career.Ending?.ToString() ?? "none"})");
            return;
        }

        float inbound = 0f;
        for (; inbound < 120f && !career.Pickup.Waiting; inbound += dt)
        {
            Clear();
            career.Step(dt);
        }

        var landed = pickup.WorldPosition;
        float ground = career.Site.Ground?.Sample(landed.X, landed.Z)?.Height ?? float.NaN;
        float wheels = landed.Y + WorldFidelitySuites.LowestDrawn(pickup) - ground;
        ctx.Note($"{pickup.Name} waits with its lowest drawn point {wheels:0.000} m over the ground, its origin {landed.Y - ground:0.00} m over it");
        ctx.Check(career.Pickup.Waiting && Mathf.Abs(wheels) < 0.1f && new Vector2(landed.X - path[3].X, landed.Z - path[3].Z).Length() < 10f,
            $"the pickup, {pickup.Name}, lands and stops {new Vector2(landed.X - path[3].X, landed.Z - path[3].Z).Length():0.0} m from its stop after {inbound:0} s, its lowest drawn point {wheels:0.00} m over the site's ground at {ground:0} m");
        for (float t = 0f; t < tunes.RescueWaitSeconds - 1f; t += dt)
        {
            Clear();
            career.Step(dt);
        }

        ctx.Check(career.Pickup.Waiting && pickup.WorldPosition.DistanceTo(landed) < 0.01f && career.Ending == null,
            $"it waits on the ground {tunes.RescueWaitSeconds - 1f:0} s, unmoved, and the sortie flies on");
        if (otherAirframe)
        {
            return;
        }

        float run = 0f;
        for (; run < 60f && pickup.Held; run += dt)
        {
            Clear();
            career.Step(dt);
        }

        float speed = pickup.WorldVelocity.Length();
        ctx.Check(tilt < 0.001f && Mathf.Abs(pickup.NoseDirection.Y) < 0.001f && pickup.WorldVelocity.Y > PathFollower.HandoffUpwardSpeed + 1f,
            $"its nose stays level down the approach and the take-off ({tilt:0.0000} at most) while it is released climbing at {pickup.WorldVelocity.Y:0.0} m/s");
        ctx.Check(!pickup.Held && pickup.InPlay && speed > PathFollower.TaxiSpeed && pickup.WorldPosition.Y > path[3].Y + 10f && !career.Pickup.Left,
            $"it takes off down the run and is handed to its pilot at {speed:0} m/s, {pickup.WorldPosition.Y - path[3].Y:0} m over the stop, {run:0.0} s after the wait");
        float flown = 0f;
        for (; flown < 90f && career.Ending == null; flown += 1f)
        {
            Clear();
            FlyLive(session, 1f);
        }

        var won = career.Ending is { } end ? CSVM.UI.Menu.Original.CareerSortieDebrief.Stamps(career.Mission, end) : Array.Empty<bool>();
        var off = pickup.WorldPosition - spot;
        ctx.Check(career.Pickup.Left && career.Ending is { PrimaryMet: true, CaptainDown: false } && won.Count == 2 && won.All(met => met),
            $"the pickup {new Vector2(off.X, off.Z).Length():0} m from the site after {flown:0} s flown wins the rescue with every objective stamped MET: [{string.Join(", ", won)}] (ending {career.Ending?.ToString() ?? "none"})");
    }

    // The reserve scrambles off the strip once a target falls. The gang is held far off, so nothing but the climb-out can down a plane.
    private static void StripLaunch(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var reserve = career.Opposition.Enemies.Where(e => e.Flight.TakeOff != null).ToList();
        ctx.Check(reserve.Count > 1, $"{reserve.Count} reserve plane(s) stand on the hideout's strip");
        if (reserve.Count == 0 || session.WorldRuntime is not { } world)
        {
            return;
        }

        foreach (var (_, enemy) in career.Opposition.Enemies.Where(e => e.Flight.TakeOff == null))
        {
            enemy.DebugForceCrash();
        }

        foreach (var (_, plane) in career.GangFlight.Gang)
        {
            var off = reserve[0].Flight.Position + new Vector3(0f, 600f, 6000f);
            (plane.Held, plane.Damage) = (true, null);
            plane.PlaceHeld(off, off + Vector3.Forward);
        }

        Destroy(world, career.Site.Targets.First(t => t.Prefab != MissionGenerator.FlakPrefab));
        var runs = reserve.Select(e => new StripRun(e.Flight, e.Aircraft)).ToList();
        for (int i = 0; i < 60 * 180 && runs.Any(r => r.Flown < 30f && !r.Lost); i++)
        {
            StepLive(session);
            foreach (var run in runs)
            {
                run.Read();
            }
        }

        foreach (var run in runs)
        {
            string who = $"{run.Aircraft.Name} ({StockAirframes.Node(run.Flight.Airframe)})";
            ctx.Note($"{who}: wheels {run.Wheels:0.000} m over the strip, released {run.At.Y - run.Flight.Position.Y:0} m up at {run.Released}, lowest {run.Lowest - run.Flight.Position.Y:0} m up in {run.Flown:0} s after it");
            ctx.Check(run.Rolled && Mathf.Abs(run.Wheels) < 0.1f, $"{who} starts its roll with its lowest drawn point {run.Wheels:0.00} m over the strip");
            ctx.Check(run.Released is { Y: > PathFollower.HandoffUpwardSpeed + 1f } && run.Tilt < 0.001f,
                $"…its nose level ({run.Tilt:0.0000} at most) up to its release {run.At.Y - run.Flight.Position.Y:0} m up, climbing at {run.Released?.Y ?? 0f:0.0} m/s");
            ctx.Check(!run.Lost && run.Flown >= 30f && run.Lowest > run.Flight.Position.Y + 5f,
                $"…alive {run.Flown:0} s on, never lower than {run.Lowest - run.Flight.Position.Y:0} m over the strip (released at {run.At.Y - run.Flight.Position.Y:0} m, now {run.Aircraft.WorldPosition.Y - run.Flight.Position.Y:0} m)");
        }
    }

    // B12: a smuggling run whose captain idles under the ceiling past the first checkpoint until its clock runs out.
    private static void OutOfTime(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var route = career.Mission.Waypoints;
        var at = route[0] with { Y = career.Site.Ceiling(0) - 60f };
        captain.WarpTo(at, 0f, 60f);
        const float dt = 0.25f;
        float flown = 0f;
        bool warned = false;
        for (; career.Ending == null && flown < career.SmuggleClock + 5f; flown += dt)
        {
            career.Step(dt);
            warned |= HudLines(captain).Contains("ONE MINUTE TO THE DROP", StringComparison.Ordinal);
        }

        ctx.Check(warned, $"the HUD warns a minute before the clock runs out");
        ctx.Check(career.Ending is { PrimaryMet: false, Quit: false, CaptainDown: false } && career.Site.Reached == 1
                && career.Ending.Elapsed >= career.SmuggleClock && career.Ending.Elapsed < career.SmuggleClock + dt && career.Ending.Result.Alerts == 0 && career.Opposition.Enemies.All(e => e.Aircraft.Inert),
            $"the clock run out at {career.SmuggleClock:0.0} s loses the run at {career.Ending?.Elapsed:0.0} s, the patrol never alerted (ending {career.Ending?.ToString() ?? "none"})");
    }

    // A patrol: the reserve waits for its delay or the first wave down, and the captain's loss then ends it.
    private static void CaptainDown(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        career.Step(1f);
        ctx.Check(!career.Opposition.ReserveReleased && career.Ending == null, $"one second in, the reserve holds and the sortie flies");
        foreach (var (_, aircraft) in career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial))
        {
            aircraft.DebugForceCrash();
        }

        career.Step(1f / 60f);
        ctx.Check(career.Opposition.ReserveReleased && career.Ending == null && career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve).All(e => e.Aircraft.InPlay),
            $"the first wave down releases the reserve {career.Mission.ReserveDelaySeconds - 1} s before its timer, and the sortie flies on for it");
        captain.DebugForceCrash();
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: true, Result: { PrimaryMet: true, SecondariesMet: 0 } },
            $"the captain down ends the sortie paying the primary met before it: {career.Ending}");
        ctx.Check(career.Ending?.Result.Planes.FirstOrDefault(p => p.Plane == 0) is { Crashed: true, Bailed: false },
            $"the result reports the captain's plane crashed, to come back a wreck, and flown into the ground the captain did not bail");
        ctx.Check(captain.ControlHold == FlightControlHold.All && !career.FlownOut,
            $"a loss holds the captain's seat whole through the fly-out ({captain.ControlHold})");
    }

    // The fly-out after a win: the seat keeps its stick, and a crash in it changes nothing settled.
    private static void FlyOut(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (career.Ending is not { } end)
        {
            return;
        }

        var settled = end.Result.Planes.FirstOrDefault(p => p.Plane == 0);
        int downs = end.Result.EnemyDowns.Count;
        // The way home keeps every control, the auto-land key among them; a fly-out keeps only the stick.
        var hold = career.HookOpen ? FlightControlHold.None : FlightControlHold.CommandsOnly;
        ctx.Check(captain.ControlHold == hold && HudLines(captain).Contains("MISSION COMPLETED") && career.LeavingFade == 0f,
            $"a win shows MISSION COMPLETED and flies on with the stick live ({captain.ControlHold}, {hold} wanted, fade {career.LeavingFade}): {HudLines(captain)}");
        ctx.Check(career.HookOpen == career.Mooring.HookArmed,
            $"a win {(career.Mooring.HookArmed ? "near the zeppelin flies home with the hookup open" : "with no hookup armed flies out")} (open {career.HookOpen})");
        captain.DebugForceCrash();
        ctx.Check(!career.HookOpen && end.Result.Ferried == career.Mooring.HookArmed,
            $"a crash on the way out ends it {(career.Mooring.HookArmed ? "with the planes ferried" : "with nothing to ferry")} (ferried {end.Result.Ferried})");
        career.Step(CareerDirector.FlyOutSeconds - CareerDirector.FlyOutFadeSeconds - 0.1f);
        ctx.Check(ReferenceEquals(career.Ending, end) && career.Ending.Result.Planes.FirstOrDefault(p => p.Plane == 0) is { Crashed: false } report
                && report == settled && career.Ending.Result.EnemyDowns.Count == downs && !career.FlownOut && career.LeavingFade == 0f,
            $"a crash in the fly-out leaves the settled ending, the captain's plane reported home, and the screen unfaded");
        career.Step(0.35f);
        float midFade = career.LeavingFade;
        career.Step(0.5f);
        ctx.Check(midFade is > 0f and < 1f && career.FlownOut,
            $"the last {CareerDirector.FlyOutFadeSeconds} s fade to black ({midFade:0.00} midway) and the {CareerDirector.FlyOutSeconds} s fly-out ends");
        NoMenuBoard(ctx, session, career);
    }

    // A launch with no menu: once flown out, the fade lifts under the pause board and its Restart.
    private static void NoMenuBoard(TestContext ctx, GameSession session, CareerDirector career)
    {
        ctx.Check(career.FadeLifted && career.LeavingFade == 0f && session.Pause is { Paused: true } && session.Boards?.PauseRestart != null,
            $"with no menu to return to, the fade lifts (fade {career.LeavingFade}) under the pause board (paused {session.Pause?.Paused}) and its Restart ({session.Boards?.PauseRestart != null})");
    }

    // A fresh gang whose wingman carries a damaged gun and engine from an earlier sortie.
    private static SessionSpec CarryDamagedGunAndEngine(SessionSpec spec)
    {
        var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
        var sortie = seated.World.CareerSortie!.Value;
        var seats = sortie.Seats!.ToList();
        int slot = Array.FindIndex(seats[1].Build.Guns, g => !g.IsEmpty);
        seats[1] = seats[1] with { DamagedParts = (int)(PlaneInstance.GunPart(slot) | PlaneParts.Engine) };
        return seated.WithCareerSortie(sortie with { Seats = seats });
    }

    // A seeded sortie whose board revealed every hidden item, as a radio room at level 3 with an operator does.
    private static SessionSpec RevealAll(SessionSpec spec) =>
        spec.WithCareerSortie(spec.World.CareerSortie!.Value with { Shown = CareerTunes.RevealAll });

    // A fresh gang with a third plane aboard, unworn, on an airframe no starter flies. It is the
    // captain's spare, seated past the flown seats as a menu launch seats it.
    private static SessionSpec SeatSpare(SessionSpec spec) => SeatSpares(spec, 1);

    // Three spares, the list a gang with a full hangar is offered; the first keeps SpareName.
    private static SessionSpec SeatThreeSpares(SessionSpec spec) => SeatSpares(spec, 3);

    private static SessionSpec SeatSpares(SessionSpec spec, int count)
    {
        var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
        var sortie = seated.World.CareerSortie!.Value;
        var seats = sortie.Seats!.ToList();
        for (int spare = 0; spare < count; spare++)
        {
            var build = CareerState.Starter(SpareAirframe, seats.Count, StockLoadouts.Load().ForModel(StockAirframes.Node(SpareAirframe)));
            build.Name = spare == 0 ? SpareName : $"{SpareName} {spare + 1}";
            // Its own fit, as a menu order hands a spare: one rack on the first left pylon, the rest empty.
            var fit = new LoadoutChoice();
            for (int cell = 0; cell < CustomPlaneDef.MaxHardpointsPerWing * 2; cell++)
            {
                fit.SetWingCell(cell, cell == 0 ? SpareRocket : LoadoutChoice.None);
            }

            seats.Add(CareerSorties.SeatOf(new PlaneInstance(build), seats.Count, fit) with { Pilot = seats[0].Pilot });
        }

        return seated.WithCareerSortie(sortie with { Seats = seats });
    }

    // zeppelin-travel decision 15 through the seat's own reads: the respawn held through the crash, then a press to
    // open the list and one to launch. The trapeze replays, and a second down ends the sortie.
    private static void RelaunchFromTheTrapeze(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        FlyLive(session, career.Mooring.TrapezeHang + 1f);
        var trapeze = career.Mooring.Trapeze!;
        ctx.Check(!captain.Held && career.Relaunch.Spares.Count == 1 && career.Relaunch.SwapCaptain != null,
            $"past the first drop the captain flies, with {career.Relaunch.Spares.Count} spare aboard and the session's swap wired ({career.Relaunch.SwapCaptain != null})");
        captain.HoldActionForTest(InputAction.Respawn, true);
        captain.DebugForceCrash();
        int respawns = captain.RespawnCount;
        ctx.Check(career.Ending == null && career.Relaunch.Offered is { Open: false } && captain.ControlHold == FlightControlHold.All,
            $"the captain's down offers the relaunch instead of ending the sortie (ending {career.Ending?.ToString() ?? "none"}, hold {captain.ControlHold})");
        FlyLive(session, 1f);
        ctx.Check(career.Relaunch.Offered is { Open: false } && captain.Crashed && captain.RespawnCount == respawns,
            $"the respawn held through the crash opens nothing and respawns nothing (open {career.Relaunch.Offered?.Open}, crashed {captain.Crashed}, respawns {captain.RespawnCount - respawns})");

        Press(session, captain);
        var hud = captain.PilotHud.RelaunchHud;
        ctx.Check(career.Relaunch.Offered is { Open: true, Pick: 0 } && hud is { Rows.Count: 1, Pick: 0 } && hud.Rows[0] == SpareName && hud.Line.Text.StartsWith("Select a plane or fail the mission", StringComparison.Ordinal),
            $"a fresh press opens the list: '{hud?.Line.Text}' over [{string.Join(", ", hud?.Rows ?? Array.Empty<string>())}]");
        if (hud != null)
        {
            // A glyph draws only inside a real draw pass, which a suite never reaches: the shot reads the line in words.
            hud.Show(Display.ControlLine.Plain(hud.Line.Text), hud.Rows, hud.Pick);
        }

        ShootPane(ctx, session, hud, "pick-list");

        // The pad's A (rockets) confirms; the picked plane's line shows before its build stalls a frame.
        Press(session, captain, InputAction.FireRockets);
        ctx.Check(career.Relaunch.Offered is { Launching: true } && !career.Relaunch.Used && hud?.Line.Text == $"Launching {SpareName}",
            $"A picks the spare and its line shows before the launch: '{hud?.Line.Text}', used {career.Relaunch.Used}");
        // The step that swaps restarts the trapeze at its first pose, and the plane rides it there.
        for (int step = 0; step < 60 && !career.Relaunch.Used; step++)
        {
            StepLive(session);
        }

        var plane = session.SeatRigs[0].Controller;
        var stowed = trapeze.GlobalPosition;
        ctx.Check(career.Relaunch.Used && plane != null && plane != captain && plane.Held && plane.WorldPosition.DistanceTo(stowed) < 1f
                && plane.Stats?.NodeName == StockAirframes.Node(SpareAirframe) && career.GangFlight.Gang.Count == 3 && career.GangFlight.Gang[2].Aircraft == plane,
            $"the pick launches the spare from the trapeze: {plane?.Stats?.NodeName} ({StockAirframes.Node(SpareAirframe)} wanted), held {plane?.Held}, {(plane == null ? -1f : plane.WorldPosition.DistanceTo(stowed)):0.0} m off the hook, {career.GangFlight.Gang.Count} gang planes");
        if (plane == null || plane == captain)
        {
            return;
        }

        var racks = plane.Weapons.Loadout?.Hardpoints.Where(h => h.Ammo > 0).ToList() ?? new List<Hardpoint>();
        int pylons = session.Spec.World.CareerSortie!.Value.Seats![^1].Build.LeftHardpoints;
        ctx.Check(pylons == 0 ? racks.Count == 0 : racks.Count == 1 && racks[0].Weapon.Id == SpareRocket,
            $"the spare flies its own fit: {racks.Count} loaded rack(s) ({string.Join(", ", racks.Select(r => $"{r.Weapon.Id} x{r.Ammo}"))}) of one {SpareRocket} cell over {pylons} left pylon(s)");

        var hull = session.WorldRuntime!.FindNodes(SiteCatalogue.PandoraNode).First();
        FlyLive(session, career.Mooring.TrapezeHang - 0.5f - GameClock.FixedDt);
        var door = session.WorldRuntime.FindNodes(LaunchDoor, hull).MaxBy(n => Mathf.Abs(n.Rotation.Z));
        var hook = trapeze.GlobalPosition;
        ctx.Check(plane.Held && plane.WorldPosition.DistanceTo(hook) < 1f && hook.DistanceTo(stowed) > 1f && door != null && Mathf.Abs(door.Rotation.Z) > 1.5f,
            $"the second launch replays CM01's: the trapeze moved {hook.DistanceTo(stowed):0.0} m with the spare {plane.WorldPosition.DistanceTo(hook):0.00} m off it, the {LaunchDoor} at {(door == null ? "missing" : $"{Mathf.RadToDeg(door.Rotation.Z):0} deg")}");
        LaunchFilmed(ctx, session, plane, hull);
        ShootPane(ctx, session, null, "relaunch-film");
        FlyLive(session, 1f);
        var wingman = career.GangFlight.Gang[1].Aircraft;
        ctx.Check(!plane.Held && plane.InPlay && plane.WorldPosition.DistanceTo(hook) > 10f && wingman.Pilot?.Escort?.Leader == plane,
            $"the spare drops {plane.WorldPosition.DistanceTo(hook):0} m off the hook at {plane.WorldVelocity.Length():0} m/s, the wingman escorting it ({wingman.Pilot?.Escort?.Leader == plane})");

        plane.DebugForceCrash();
        var planes = career.Ending?.Result.Planes ?? new List<PlaneReport>();
        ctx.Check(career.Ending is { CaptainDown: true } && career.Relaunch.Offered == null && planes.Count == 3
                && planes[0] is { Plane: 0, Crashed: true, Injury: not null } && planes[2] is { Crashed: true, Injury: not null } && planes[2].Pilot == planes[0].Pilot
                && (planes[1].Crashed || planes[1].Withdrawn),
            $"a second down ends the sortie with both of the captain's planes reported and the wingman withdrawn: {string.Join("; ", planes.Select(p => $"plane {p.Plane} pilot {p.Pilot} crashed {p.Crashed} withdrawn {p.Withdrawn} rolled {p.Injury}"))}");
    }

    // The launch skipped drops the captain at once, then no pick for the relaunch wait ends the
    // sortie at its end, the captain down.
    private static void WaitOutTheRelaunch(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        float wait = CareerTunes.Default.RelaunchWaitSeconds;
        SkipTheLaunch(ctx, session, career, captain);
        FlyLive(session, career.Mooring.TrapezeHang + 1f);
        captain.DebugForceCrash();
        FlyLive(session, wait - 0.5f);
        string line = captain.PilotHud.RelaunchHud?.Line.Text ?? "";
        ctx.Check(career.Ending == null && career.Relaunch.Offered is { Open: false } && line.Contains("for a spare plane", StringComparison.Ordinal),
            $"{wait - 0.5f:0.#} s after the down the offer stands: '{line}'");

        // G83: the list opened late gets its whole countdown, and a drifting stick leaves the d-pad reaching every spare.
        Press(session, captain);
        captain.TiltActionForTest(InputAction.PitchUp, 0.05f);
        var reached = new List<int>();
        for (int press = 0; press < 3; press++)
        {
            Press(session, captain, InputAction.OrderCoverMe);
            reached.Add(career.Relaunch.Offered?.Pick ?? -1);
        }

        var hud = captain.PilotHud.RelaunchHud;
        ctx.Check(career.Relaunch.Offered is { Open: true } offer && offer.Left > wait - 1f && reached.SequenceEqual(new[] { 1, 2, 0 }) && hud is { Rows.Count: 3 },
            $"opened {wait - 0.5f:0.#} s after the down, the list counts {career.Relaunch.Offered?.Left:0.0} s, and d-pad down under a drifting stick reaches [{string.Join(", ", reached)}] of {hud?.Rows.Count} rows: '{hud?.Line.Text}'");
        FlyLive(session, wait - 1f);
        ctx.Check(career.Ending == null && career.Relaunch.Offered is { Open: true },
            $"{(2 * wait) - 1.5f:0.#} s after the down the open list still stands, the wait before it opened not taken from the pick ({career.Ending})");
        FlyLive(session, 1f);
        var planes = career.Ending?.Result.Planes ?? new List<PlaneReport>();
        ctx.Check(career.Ending is { CaptainDown: true } && !career.Relaunch.Used && planes.Count == 2 && planes.Skip(1).All(p => p.Crashed || p.Withdrawn)
                && captain.PilotHud.RelaunchHud?.Line.IsEmpty == true,
            $"past the {wait:0} s wait the sortie ends on the down, the wingman withdrawn and the offer cleared ({career.Ending})");
    }

    // A second into the launch, the skip a key press gives a mission's intro. The next step drops the
    // captain from the drop's last pose at the launch's speed, with the view handed back.
    private static void SkipTheLaunch(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        FlyLive(session, 1f);
        float speed = captain.WorldVelocity.Length();
        bool skipped = session.Cutscene?.Skip() == true;
        StepLive(session);
        var trapeze = career.Mooring.Trapeze!;
        ctx.Check(skipped && !captain.Held && captain.InPlay && !captain.Inert && session.Cutscene is { Playing: false }
                && trapeze.Position.Y < DropEndBelowHull && captain.WorldPosition.DistanceTo(trapeze.GlobalPosition) < 5f
                && captain.WorldVelocity.Length() > 10f && Mathf.Abs(captain.WorldVelocity.Y) < 1f,
            $"a skip 1 s into the {career.Mooring.TrapezeHang:0.##} s launch drops the captain on the next step, {captain.WorldPosition.DistanceTo(trapeze.GlobalPosition):0.0} m off the trapeze at the drop's end ({trapeze.Position.Y:0.0} m under the hull's origin), flying level at {captain.WorldVelocity.Length():0} m/s (held {captain.Held}, inert {captain.Inert}, skipped {skipped}, {speed:0} m/s before)");
    }

    // C21: a test flight launched as the flight check's LAUNCH does, in its own pane. `check` reads the built sortie
    // before 30 steps fly it.
    private static void FlyTestFlight(TestContext ctx, SessionSpec spec, Action<GameSession, CareerDirector> check) => WithSession(ctx, spec, session =>
    {
        if (session.Career is not { } career)
        {
            ctx.Check(false, $"the test flight builds a career sortie (no director)");
            return;
        }

        check(session, career);
        PastTheLaunch(session);
        for (int i = 0; i < 30; i++)
        {
            session._PhysicsProcess(GameClock.FixedDt);
        }
    });

    // A headless session of spec, started and handed to fly, then freed.
    private static void WithSession(TestContext ctx, SessionSpec spec, Action<GameSession> fly)
    {
        var ambient = NetCombatSuites.Ambient.Save();
        var pane = new SubViewport { Size = new Vector2I(320, 180), OwnWorld3D = true, World3D = new World3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var camera = new Camera3D();
        var sun = new DirectionalLight3D();
        pane.AddChild(camera);
        pane.AddChild(sun);
        ctx.Host.AddChild(pane);
        var paths = new BasePaths(RepoRoot: ctx.RepoRoot, DataRoot: ctx.DataRoot) { Game = ctx.Game, Data = ctx.Data };
        var session = new GameSession(spec, new LauncherContext
        {
            Decode = ctx.Decode,
            Paths = paths,
            ProbeRunner = new ProbeRunner(paths),
            CaptureDirector = new CaptureDirector(spec),
            MasterSeed = 1,
            Camera = camera,
            Orbit = new Flight.Camera.OrbitCamera(camera),
            Sun = sun,
            Env = new Godot.Environment(),
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
        });
        pane.AddChild(session);
        try
        {
            if (!session.StartSession())
            {
                ctx.Check(false, $"the session on {spec.World.Chapter} builds");
                return;
            }

            fly(session);
        }
        finally
        {
            session.Free();
            pane.Free();
            ambient.Restore();
        }
    }

    // An AI spawned off spec's roster takes its airframe's attack range times sight, the decoded 2000 m at 1.
    private static void RosterAttack(TestContext ctx, string label, SessionSpec spec, float sight)
    {
        string plane = ctx.SyntheticData ? ctx.PlaneName : InstantAction.PlaneNodeFor("Fury")!;
        var textures = new TextureArchive(ctx.ChapterTextures(Hawaii));
        var live = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(live);
        FlightController? ai = null;
        try
        {
            var inputs = new Session.Roster.AircraftAssemblyResources
            {
                PlanesGamez = ctx.Planes,
                StatsFor = p => PlaneStats.Load(ctx.Zrdr, p),
                AiStatsFor = (p, def) => PlaneStats.LoadForAi(ctx.Zrdr, p, def),
                PaintRng = new RandomNumberGenerator(),
                Zrdr = ctx.Zrdr,
                StockLoadouts = StockLoadouts.Load(),
                WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
                Textures = textures,
                Shakes = Flight.Airframe.ShakeDefs.Load(ctx.Zrdr),
            };
            var roster = new Session.Roster.FlightRoster(Session.Roster.FlightRosterPolicy.From(spec, sight: CareerDirector.SightOf(spec.World)), new Session.Roster.LiveryResolver(spec.Aircraft, ctx.DataRoot),
                null!, ctx.Host, inputs, new Session.Roster.FlightWorldBindings { Projectiles = live, Gamez = ctx.Planes }, new Session.Roster.HumanRosterBindings());
            var at = new Vector3(0f, 500f, 0f);
            var pilot = AiPilot.HoldingCourse(at, at + Vector3.Forward);
            pilot.Machine = new AiModeMachine(new Random(7));
            ai = roster.SpawnAi(new Session.Roster.AiSpawn(plane, at, at + Vector3.Forward, pilot, Team: InstantActionRuntime.EnemyTeam));
            float airframe = PlaneStats.LoadForAi(ctx.Zrdr, plane, null).AiAttackRange;
            ctx.Note($"{label}: roster AI attack {pilot.Machine.AttackRange:0} m");
            ctx.Check(pilot.Machine.AttackRange == airframe * sight && (ctx.SyntheticData || airframe == 2000f),
                $"{label}: an AI off its roster takes {pilot.Machine.AttackRange:0} m of its airframe's {airframe:0} m attack range ({sight:0.0#} wanted)");
        }
        finally
        {
            ai?.Free();
            live.Free();
        }
    }

    // Every enemy and wingman flies Instant Action's attack radius times sight, and every world gun its decoded range times sight.
    private static void NightRanges(TestContext ctx, GameSession session, CareerDirector career, float sight)
    {
        var flown = career.Opposition.Enemies.Select(e => e.Aircraft).Concat(career.GangFlight.Gang.Skip(1).Select(g => g.Aircraft))
            .Select(a => a.Pilot?.Machine?.AttackRange ?? -1f).ToList();
        string world = session.Spec.World.GeneratedBiome ?? session.Spec.World.Chapter;
        string time = session.Spec.World.SkyTime?.ToString() ?? "its own night";
        string ranges = string.Join(", ", flown.Distinct().Select(r => $"{r:0}"));
        ctx.Note($"{world} at {time}: {flown.Count} AI pilots at {ranges} m");
        ctx.Check(career.Sight == sight && flown.Count > career.Opposition.Enemies.Count && flown.All(r => r == InstantActionRuntime.ActorVolumeRadiusM * sight),
            $"{world} at {time}: sight {career.Sight:0.0#}, {career.Opposition.Enemies.Count} enemies and {career.GangFlight.Gang.Count - 1} wingmen at {ranges} m");
        GunsSee(ctx, session, sight, $"the career sortie on {world}");
    }

    // A strike over a biome naming a light gun stands each flak place as Site.FlakModels says, a train's gun cars aside. Each
    // is armed by its own entry. The battery fires the AA flak rocket, the light gun a plane's .30 in bursts.
    private static void FlakMix(TestContext ctx, CareerDirector career, string biome)
    {
        var sortie = BiomeProfile.Named(biome)!.Sortie;
        var flak = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab && t.Copy.Name.ToString().EndsWith("_battery", StringComparison.Ordinal)).ToList();
        var want = Site.FlakModels(career.Mission, sortie) ?? Array.Empty<string>();
        string Round(string model) => model == sortie.Gun ? "wep_130 0.1-0.1 s" : "wep_27 1-1.8 s";
        string Of(TurretController g) => Log.Format($"{g.Weapon.Id} {g.RefireWindow.Min:0.##}-{g.RefireWindow.Max:0.##} s");
        string seen = string.Join(", ", flak.Select(t => $"{t.Copy.Name} {string.Join("+", t.Guns.Select(Of))}"));
        ctx.Check(flak.Count == want.Count && want.Contains(sortie.Gun!) && want.Contains(sortie.Battery!)
                && flak.Zip(want).All(p => p.First.Copy.Name == $"pm_{p.Second}_battery" && p.First.Guns.Count == 1
                    && Of(p.First.Guns[0]) == Round(p.Second) && p.First.Guns[0].Activated),
            $"{biome}'s threat {career.Mission.Threat} strike stands {want.Count(w => w == sortie.Battery)} {sortie.Battery} and {want.Count(w => w == sortie.Gun)} {sortie.Gun}, each awake on its own round and refire ({seen})");
    }

    // Every standalone gun of the session takes its own ai.zrd entry's DETECTION_RANGE times sight.
    private static void GunsSee(TestContext ctx, GameSession session, float sight, string label)
    {
        var table = TurretDefs.Load(ctx.Zrdr);
        table.AddNest(WeaponDefs.Load(ctx.Zrdr, null), PlaneStats.Load(ctx.Zrdr, AircraftSpec.DefaultPlane).GunRefireSeconds);
        var decoded = table.All;
        var guns = session.Emplacements;
        var off = guns.Where(g => !decoded.Any(d => d.Title == g.Def.Title && d.WeaponName == g.Def.WeaponName && d.DetectionRange * sight == g.Def.DetectionRange)).ToList();
        string seen = string.Join(", ", guns.Select(g => $"{g.Def.Title} {g.Def.DetectionRange:0} m").Distinct());
        string wrong = string.Join(", ", off.Select(g => g.Def.Title));
        ctx.Note($"{label}: {guns.Count} world guns at {seen}");
        ctx.Check(guns.Count > 0 && off.Count == 0, $"{label}: {guns.Count} world guns, each at {sight * 100f:0} % of its decoded range ({seen}; off: {wrong})");
    }

    // The four placements about the ceiling, for an enemy pilot through the live ranking and for every world gun through its live gate.
    private static void SeesInsideTheWeather(TestContext ctx, GameSession session, CareerDirector career, BiomeProfile.WeatherKind kind, float night, float share)
    {
        var laid = session.Weather?.Mission;
        string name = BiomeProfile.NameOf(kind);
        ctx.Check(session.Spec.World.Weather == kind && laid?.Kind == kind && career.Sight == night && WeatherSight.Share == share
            && laid.WeatherCeiling is { } top && WeatherSight.Ceiling == top && top > 0f,
            $"the {name} sortie flies {BiomeProfile.NameOf(session.Spec.World.Weather)}, night share {career.Sight:0.##}, cut {WeatherSight.Share:0.##} under {WeatherSight.Ceiling:0} m (its sky's {laid?.WeatherCeiling:0})");
        if (WeatherSight.Ceiling is not { } ceiling || career.Opposition.Enemies.Select(e => e.Aircraft.Pilot?.Machine).FirstOrDefault(m => m != null) is not { } machine)
        {
            ctx.Check(false, $"the {name} sortie has a ceiling and an enemy pilot");
            return;
        }

        float attack = machine.AttackRange, below = ceiling - 200f, above = ceiling + 200f;
        ctx.Check(attack == InstantActionRuntime.ActorVolumeRadiusM * night, $"the {name} sortie's enemy attacks at {attack:0} m");
        bool Ranks(float watcherY, float targetY, float d)
        {
            float flat = MathF.Sqrt((d * d) - ((targetY - watcherY) * (targetY - watcherY)));
            var target = new RankedTargetCandidate { Position = new Vector3(flat, targetY, 0f) };
            return AiTargetRanking.Score(new Vector3(0f, watcherY, 0f), Vector3.Forward, attack, AiScorer.Jet, target).Rank < AiTargetRanking.NotRanked;
        }

        float between = attack * (1f + share) / 2f, inside = attack * share * 0.95f;
        var cases = new[] { (below, below), (below, above), (above, below), (above, above) };
        string seen = string.Join(", ", cases.Select(p => $"{p.Item1:0}/{p.Item2:0} m: {(Ranks(p.Item1, p.Item2, between) ? "ranks" : "not")}"));
        ctx.Note($"{name}: attack {attack:0} m, a target {between:0} m off, {seen}");
        ctx.Check(!Ranks(below, below, between) && !Ranks(below, above, between) && !Ranks(above, below, between) && Ranks(above, above, between)
            && cases.All(p => Ranks(p.Item1, p.Item2, inside)),
            $"{name}: an enemy pilot ranks a target {between:0} m off only with both above {ceiling:0} m ({seen}), and one {inside:0} m off in all four");

        var guns = session.Emplacements;
        var off = guns.Where(g => g.Def.DetectionRange > 0f && !(WeatherSight.Range(g.Def.DetectionRange, below, above) == g.Def.DetectionRange * share
            && WeatherSight.Range(g.Def.DetectionRange, above, below) == g.Def.DetectionRange * share
            && WeatherSight.Range(g.Def.DetectionRange, above, above) == g.Def.DetectionRange)).ToList();
        ctx.Check(guns.Count > 0 && off.Count == 0, $"{name}: every one of {guns.Count} world guns sees {share * 100f:0} % of its {night * 100f:0} % range with either below the ceiling, all of it above (off: {string.Join(", ", off.Select(g => g.Def.Title))})");
    }

    // The freed wingmen and the enemies take one another as targets and fire, and a quit ends the night cleanly.
    private static void FindEachOther(TestContext ctx, GameSession session, CareerDirector career)
    {
        PastTheLaunch(session);
        career.GangFlight.Order(FlightOrder.EngageAtWill, null);
        var wingmen = career.GangFlight.Gang.Skip(1).Select(g => g.Aircraft).ToHashSet();
        var gang = career.GangFlight.Gang.Select(g => (object)g.Aircraft).ToHashSet();
        var enemies = career.Opposition.Enemies.Select(e => (object)e.Aircraft).ToHashSet();
        int Ammo(IEnumerable<FlightController> planes) => planes.Sum(p => p.Weapons.Loadout?.Guns.Sum(g => g.Ammo) ?? 0);
        int wingAmmo = Ammo(wingmen), enemyAmmo = Ammo(career.Opposition.Enemies.Select(e => e.Aircraft));
        float wingFound = -1f, enemyFound = -1f, nearest = float.MaxValue;
        for (float t = 0f; t < NightFightSeconds && career.Ending == null; t += GameClock.FixedDt)
        {
            StepLive(session);
            nearest = Math.Min(nearest, career.Opposition.Enemies.Where(e => e.Aircraft.InPlay)
                .SelectMany(e => career.GangFlight.Gang.Select(g => e.Aircraft.WorldPosition.DistanceTo(g.Aircraft.WorldPosition))).DefaultIfEmpty(float.MaxValue).Min());
            if (wingFound < 0f && wingmen.Any(w => w.Pilot?.Gunner?.Target is { } target && enemies.Contains(target)))
            {
                wingFound = t;
            }

            if (enemyFound < 0f && career.Opposition.Enemies.Any(e => e.Aircraft.Pilot?.Gunner?.Target is { } target && gang.Contains(target)))
            {
                enemyFound = t;
            }
        }

        int wingFired = wingAmmo - Ammo(wingmen), enemyFired = enemyAmmo - Ammo(career.Opposition.Enemies.Select(e => e.Aircraft));
        int down = career.Opposition.Enemies.Count(e => !e.Aircraft.InPlay);
        ctx.Note($"night fight: wingmen on an enemy at {wingFound:0.0} s, enemies on the gang at {enemyFound:0.0} s, {wingFired}/{enemyFired} rounds, nearest {nearest:0} m, {down} down");
        ctx.Check(wingFound >= 0f && enemyFound >= 0f && wingFired > 0 && enemyFired > 0,
            $"in {NightFightSeconds:0} s of the night the wingmen take an enemy at {wingFound:0.0} s and the enemies a gang plane at {enemyFound:0.0} s, firing {wingFired} and {enemyFired} rounds, the nearest pair {nearest:0} m apart, {down} enemies down");
        session.LeaveFlight();
        ctx.Check(career.Ending != null, $"a quit ends the night sortie ({career.Ending?.Result.PrimaryMet})");
    }

    // A flight that tests what follows the launch skips its film, as a player's key press does. On the
    // trapeze the captain is out of flight, so it can be neither downed nor followed.
    private static void PastTheLaunch(GameSession session)
    {
        if (session.Cutscene?.Skip() == true)
        {
            session._Process(GameClock.FixedDt);
        }
    }

    // One fresh press of the respawn control, through the seat's own read: released for a step, then down.
    private static void Press(GameSession session, FlightController seat, InputAction action = InputAction.Respawn)
    {
        seat.HoldActionForTest(action, false);
        StepLive(session);
        seat.HoldActionForTest(action, true);
        StepLive(session);
    }

    // The session's own pane, HUD and message layers included, rendered once at the shots' size into the run's scratch.
    private static void ShootPane(TestContext ctx, GameSession session, Control? hud, string name)
    {
        if (session.GetViewport() is not SubViewport pane)
        {
            return;
        }

        var size = pane.Size;
        var mode = pane.RenderTargetUpdateMode;
        try
        {
            pane.Size = new Vector2I(ShotWidth, ShotHeight);
            // A suite spends one engine frame, so the HUD's sizing and draw are run here, as course-hud does.
            if (hud != null)
            {
                hud._Process(0);
                RenderingServer.CanvasItemClear(hud.GetCanvasItem());
                hud._Draw();
            }

            Settle(pane);
            pane.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            RenderingServer.ForceDraw();
            RenderingServer.ForceDraw();
            var image = pane.GetTexture()?.GetImage();
            if (image == null || image.IsEmpty())
            {
                ctx.Note($"{name}: no image, the process draws nothing");
                return;
            }

            string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-relaunch");
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, name + ".png");
            image.SavePng(path);
            ctx.Note($"{name}: {path}");
        }
        finally
        {
            pane.RenderTargetUpdateMode = mode;
            pane.Size = size;
        }
    }

    // career-loop decision 14: the wingman's carried parts, then every zone of the captain's emptied of structure. A
    // pause-menu quit then fails the sortie and still reports what was damaged.
    private static void BreakAndQuit(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        float tune = CareerTunes.Default.Sortie.DamagedEngineThrust;
        if (career.GangFlight.Gang.Count < 2 || captain.Damage is not { } damage || captain.Stats is not { } stats)
        {
            ctx.Check(false, $"a wingman and the captain's damage ledger to break ({career.GangFlight.Gang.Count} gang planes)");
            return;
        }

        var (seat, wingman) = career.GangFlight.Gang[1];
        int slot = System.Numerics.BitOperations.TrailingZeroCount(seat.DamagedParts & 15) + 1;
        var guns = wingman.Weapons.Loadout?.FirableGuns.ToList() ?? new();
        ctx.Check(guns.Any(g => g.Slot == slot) && guns.All(g => g.Slot == slot ? !g.Armed(wingman.Weapons.InfiniteAmmo) : g.Ammo > 0)
                && Mathf.IsEqualApprox(wingman.ThrustScale, tune),
            $"the wingman's carried damaged gun (slot {slot}) cannot fire, its others can, and its engine runs at {wingman.ThrustScale:0.00} thrust");

        float whole = FlightModel.LevelTopSpeed(stats, aiForcePath: false);
        ctx.Check(Mathf.IsEqualApprox(captain.ThrustScale, 1f), $"the captain's whole engine runs at full thrust");

        // career-loop decision 44: a graze of 0.1 % of the structure gives each part a 0.1 % chance. A part rolls once
        // per hit, never per step.
        var before = (captain.Weapons.Loadout?.FirableGuns ?? Array.Empty<GunGroup>()).ToDictionary(g => g, g => g.MuzzleCount);
        if (damage.Parts.TryGetValue("leftwing", out var left))
        {
            damage.Apply("leftwing", 0f, left.Armor);
            damage.Apply("leftwing", left.Def.MaxHp * 0.001f, 0f);
        }

        career.Step(1f / 60f);
        career.Step(1f / 60f);
        ctx.Check(before.All(p => p.Key.MuzzleCount == p.Value) && Mathf.IsEqualApprox(captain.ThrustScale, 1f),
            $"a graze of the left wing's structure leaves every muzzle firing: {string.Join(", ", before.Select(p => $"slot {p.Key.Slot} {p.Value}->{p.Key.MuzzleCount}"))}");

        // career-loop decision 43: the left wing's structure gone breaks each of its muzzles; a pair fires on from the right.
        if (left != null)
        {
            damage.Apply("leftwing", left.Hp, 0f);
        }

        career.Step(1f / 60f);
        var halved = before.Where(p => p.Key.MuzzleCount < p.Value).Select(p => p.Key).ToList();
        ctx.Check(halved.Count > 0 && halved.All(g => g.Armed(captain.Weapons.InfiniteAmmo)),
            $"a left wing with no structure leaves each of its pairs firing from the right: {string.Join(", ", before.Select(p => $"slot {p.Key.Slot} {p.Value}->{p.Key.MuzzleCount} muzzle(s), {p.Key.Ammo} rounds"))}");

        for (int z = 0; z < damage.Zones.Count; z++)
        {
            // Every zone's structure gone breaks every part for certain. A mirror write spares the whole pool, so the plane flies on.
            damage.MirrorZone(z, 0f, 0f);
        }

        career.Step(1f / 60f);
        var captainGuns = captain.Weapons.Loadout?.FirableGuns.ToList() ?? new();
        ctx.Check(captainGuns.Count > 0 && captainGuns.All(g => !g.Armed(captain.Weapons.InfiniteAmmo)),
            $"every zone with no structure has its guns damaged and none of the captain's {captainGuns.Count} guns can fire");
        float slowed = FlightModel.LevelTopSpeed(stats, aiForcePath: false, captain.ThrustScale);
        ctx.Check(Mathf.IsEqualApprox(captain.ThrustScale, tune) && slowed < whole,
            $"the captain's damaged engine flies a lower top speed: {whole:0.0} to {slowed:0.0} m/s ({(1f - (slowed / whole)) * 100f:0.0} % lost) at {tune:0.00} thrust");
        ctx.Note($"career-loop decision 14: a {(1f - tune) * 100f:0} % thrust loss costs the captain's {stats.NodeName} {(1f - (slowed / whole)) * 100f:0.0} % of its level top speed");
        // F19 twice in a row repairs the plane and its guns, and the repaired parts can break again.
        var lab = session.FindChildren("damage_lab", "Node", true, false).OfType<DamageLab>().FirstOrDefault();
        lab?.Toggle();
        lab?.Toggle();
        ctx.Check(lab != null && damage.IsFull && Mathf.IsEqualApprox(captain.ThrustScale, 1f)
                && before.All(p => p.Key.MuzzleCount == p.Value && p.Key.Armed(false) && p.Key.Ammo <= p.Key.Capacity),
            $"a quick close of the damage lab repairs the hull, the engine and every gun: {string.Join(", ", before.Select(p => $"slot {p.Key.Slot} {p.Key.MuzzleCount}/{p.Value} muzzle(s), {p.Key.Ammo} rounds"))}");
        for (int z = 0; z < damage.Zones.Count; z++)
        {
            damage.MirrorZone(z, 0f, 0f);
        }

        career.Step(1f / 60f);
        ctx.Check(captainGuns.All(g => !g.Armed(captain.Weapons.InfiniteAmmo)) && Mathf.IsEqualApprox(captain.ThrustScale, tune),
            $"the repaired guns and engine break again with their zones' structure gone");
        ctx.Check(career.Opposition.Enemies.All(e => Mathf.IsEqualApprox(e.Aircraft.ThrustScale, 1f)),
            $"no enemy's engine loses thrust: the rule is the gang's alone");

        ctx.Check(session.RestartOffered && session.Boards?.PauseRestart != null,
            $"the pause menu offers Restart in a career sortie, which discards the attempt");
        session.LeaveFlight();
        var end = career.Ending;
        var report = end?.Result.Planes.FirstOrDefault(p => p.Plane == 0);
        var wingReport = end?.Result.Planes.FirstOrDefault(p => p.Plane == seat.Plane);
        ctx.Check(end is { Quit: true, PrimaryMet: false, CaptainDown: false, Result: { PrimaryMet: false, SecondariesMet: 0 } },
            $"a pause-menu quit ends the sortie a failure: {end}");
        ctx.Check(report is { Crashed: false } && report.PartsHit.HasFlag(PlaneParts.Engine) && report.ZoneDamage.Sum() > 0,
            $"the quit still reports the captain's damage: parts {report?.PartsHit}, armour lost {string.Join("/", report?.ZoneDamage ?? Array.Empty<int>())}");
        ctx.Check(wingReport is { PartsHit: PlaneParts.None },
            $"the wingman's carried parts are not reported as hit this sortie ({wingReport?.PartsHit})");
    }

    // A fresh gang whose wingman is a Hothead.
    // The captain's own fit with one rack on the first left pylon, so the duel's emptied rack is able to fail.
    private static SessionSpec SeatRocketCaptain(SessionSpec spec) => SeatRocketCaptain(spec, SpareRocket);

    // The captain and its AI wingman both ordered a bomb on the first left pylon.
    private static SessionSpec SeatBombers(SessionSpec spec)
    {
        var seated = SeatRocketCaptain(CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load()), WeaponDefs.GlidebombId);
        var sortie = seated.World.CareerSortie!.Value;
        var seats = sortie.Seats!.ToList();
        seats[1] = seats[1] with { Fit = seats[0].Fit };
        return seated.WithCareerSortie(sortie with { Seats = seats });
    }

    private static SessionSpec SeatRocketCaptain(SessionSpec spec, string rocket)
    {
        var sortie = spec.World.CareerSortie!.Value;
        var seats = sortie.Seats!.ToList();
        var fit = new LoadoutChoice();
        for (int cell = 0; cell < CustomPlaneDef.MaxHardpointsPerWing * 2; cell++)
        {
            fit.SetWingCell(cell, cell == 0 ? rocket : LoadoutChoice.None);
        }

        seats[0] = seats[0] with { Fit = fit };
        return spec.WithCareerSortie(sortie with { Seats = seats })
            .WithSeatedAircraft(StockAirframes.Node(seats[0].Build.Airframe), seats[0].Build, fit);
    }

    // The ace as B15 spawns it: on the enemy team, named, on its pilot's stats, marked. Its paint follows the
    // shipped liveries, so FactionPaint.Ace's unit tests own it on synthetic paint.
    private static FlightController? CheckAce(TestContext ctx, GameSession session, CareerDirector career)
    {
        if (career.Mission.Ace is not { } ace || career.Opposition.Enemies.Where(e => e.Flight.Ace).Select(e => e.Aircraft).SingleOrDefault() is not { } plane)
        {
            ctx.Check(false, $"the {career.Contract.Job} spawns its one ace ({career.Opposition.Enemies.Count(e => e.Flight.Ace)} flagged)");
            return null;
        }

        var skills = AiSkills.Load(ctx.Zrdr);
        var want = ace.Stats(CareerTunes.Default);
        ctx.Check(plane.Stats?.NodeName == ace.Node && plane.Stats.AiTitle == ace.Name && plane.Team == InstantActionRuntime.EnemyTeam && plane.Objective.Stands,
            $"the ace {plane.Stats?.AiTitle} ({ace.Name} wanted) on the readout flies {plane.Stats?.NodeName} ({ace.Node}) on team {plane.Team}, objective marker {plane.Objective.Stands}");
        ctx.Check(NetBotSkillSuites.ArmedOn(plane, want, skills),
            $"the ace is armed on its skills {string.Join("/", ace.Skills)}: dead-eye {plane.Pilot?.Gunner?.DeadEyeAngleDeg:0.00}, natural touch {plane.Pilot?.Machine?.NaturalTouch}");
        PhotographAce(ctx, session, career, plane);
        return plane;
    }

    private static void PhotographAce(TestContext ctx, GameSession session, CareerDirector career, FlightController plane)
    {
        var at = plane.WorldPosition;
        var eye = Transform3D.Identity.Translated(at + (plane.NoseDirection * 18f) + (Vector3.Up * 4f) + (plane.GlobalBasis.X * 8f)).LookingAt(at, Vector3.Up);
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-bounty-duel");
        System.IO.Directory.CreateDirectory(dir);
        if (Photograph(ctx, session, eye, 50f) is { } shot)
        {
            string png = System.IO.Path.Combine(dir, $"{career.Contract.Job.ToString().ToLowerInvariant()}-ace.png");
            shot.SavePng(png);
            ctx.Note($"the {career.Contract.Job}'s ace {career.Mission.Ace?.Name}: {png}");
        }
        else
        {
            ctx.Note($"the ace shot: no image, the process draws nothing");
        }
    }

    // B15's duel: the ace alone and head-on, guns only on both planes, and no relaunch.
    private static void FlyDuel(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        ctx.Check(career.Contract.Job == JobType.Duel && career.Mission.Zeppelin == null && career.Mission.WingmanSeats == 0 && career.GangFlight.Gang.Count == 1,
            $"seed {DuelSeed} flies a {career.Contract.Job} with no zeppelin and the captain alone ({career.GangFlight.Gang.Count} flying, {career.Relaunch.Spares.Count} spare)");
        if (CheckAce(ctx, session, career) is not { } ace)
        {
            return;
        }

        ctx.Same(1, career.Opposition.Enemies.Count, $"the duel's one enemy");
        var to = ace.WorldPosition - captain.WorldPosition;
        ctx.Check(Mathf.Abs(to.Length() - CareerTunes.Default.Contracts.DuelDistance) < 5f && Mathf.Abs(to.Y) < 1f
                && captain.NoseDirection.Dot(to.Normalized()) > 0.99f && ace.NoseDirection.Dot(-to.Normalized()) > 0.99f,
            $"the ace starts {to.Length():0} m ahead, {to.Y:0.0} m above, head-on");
        ctx.Check(ace.Weapons.Loadout is { } aceLoad && aceLoad.Guns.Count > 0 && aceLoad.Hardpoints.All(h => h.Ammo == 0),
            $"the ace flies guns only ({ace.Weapons.Loadout?.Guns.Count} gun group(s), {ace.Weapons.Loadout?.Hardpoints.Sum(h => h.Ammo)} rockets)");
        ctx.Check(captain.Weapons.Loadout is { } load && load.Hardpoints.Any(h => h.Weapon.Id == SpareRocket) && load.Hardpoints.All(h => h.Ammo == 0),
            $"the captain's {SpareRocket} rack stays hung and empty ({captain.Weapons.Loadout?.Hardpoints.Count(h => h.Weapon.Id == SpareRocket)} rack(s), {captain.Weapons.Loadout?.Hardpoints.Sum(h => h.Ammo)} rockets)");
        ctx.Check(career.Mission.Bonuses.Select(b => b.Kind).SequenceEqual(new[] { BonusKind.HitRate }) && career.Mission.RevealedBonuses == 1
                && HudLines(captain).Contains("BONUS: A GUN HIT RATE ABOVE 70 %", StringComparison.Ordinal),
            $"the duel's revealed hit-rate bonus is on the HUD ({HudLines(captain)})");

        FlyLive(session, 3f);
        ctx.Check(career.Ending == null && ace.InPlay, $"three seconds in, the duel flies ({career.Ending})");
        captain.DebugForceCrash();
        ctx.Check(career.Ending is { CaptainDown: true, PrimaryMet: false } ending && career.Relaunch.Offered == null && career.Relaunch.Spares.Count > 0
                && ending.Result.Planes.Count == 1 && ending.Result.Planes.Sum(p => p.RocketsFired.Values.Sum()) == 0 && ending.Result.BonusesMet.Count == 0,
            $"the captain's down ends the duel unpaid with {career.Relaunch.Spares.Count} spare aboard and no relaunch offered ({career.Ending})");
        SettleTheAce(ctx, career, DuelSeed);
    }

    // B12: the pin's ace is its rival's roster ace, which the career of that seed settles from the result.
    // Still up it escapes; downed it is killed or, bailed out, jailed.
    private static void SettleTheAce(TestContext ctx, CareerDirector career, ulong seed)
    {
        var tunes = CareerTunes.Default;
        int planes = (career.Ending?.Result.Planes.Select(p => p.Plane).DefaultIfEmpty(0).Max() ?? 0) + 1;
        var state = CareerState.New("Ace Gang", seed, Enumerable.Range(0, planes).Select(i => new CustomPlaneDef { Name = "Ace Plane " + i, Airframe = 5, Engine = 1 }), tunes);
        var hunted = state.Rivals.Target(career.Contract, state.Week);
        if (career.Ending is not { } ending || career.Mission.Ace?.Roster is not { } id || hunted?.Id != id)
        {
            ctx.Check(false, $"the {career.Contract.Job} hunts {career.Contract.TargetFaction}'s roster ace {hunted?.Name} ({hunted?.Id}), flying {career.Mission.Ace?.Name} ({career.Mission.Ace?.Roster}), ended {career.Ending != null}");
            return;
        }

        var down = ending.Result.EnemyDowns.SingleOrDefault(d => d.Ace == id);
        bool alive = ending.Result.AcesAlive.Contains(id);
        var want = alive ? AceFate.Escaped : down?.Bailed == true ? AceFate.Captured : AceFate.Killed;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check((down != null) != alive && outcome.Aces.GetValueOrDefault(id) == want && outcome.Aces.Count == 1
                && hunted.State == (want switch { AceFate.Escaped => AceState.Active, AceFate.Captured => AceState.Captive, _ => AceState.Dead })
                && (want != AceFate.Escaped || !hunted.Available(state.Week)) && (want != AceFate.Captured || state.Spoils.Captives.Any(c => c.Ace == id)),
            $"the debrief settles roster ace {hunted.Name} ({id}), {(alive ? "still up" : down == null ? "never reported" : down.Bailed ? "downed, bailed" : "downed, no chute")}: {string.Join(", ", outcome.Aces.Select(a => $"{a.Key} {a.Value}"))}, {want} wanted, now {hunted.State}");
    }

    // B15's bounty: the ace at the head of its escort, its down the primary.
    private static void FlyBounty(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        ctx.Check(career.Contract.Job == JobType.Bounty && career.Mission.Objectives[0] == new MissionObjective(ObjectiveKind.DestroyAce, true),
            $"seed {BountySeed} flies a {career.Contract.Job} whose primary is the ace");
        if (CheckAce(ctx, session, career) is not { } ace)
        {
            return;
        }

        var escort = career.Opposition.Enemies.Where(e => !e.Flight.Ace).ToList();
        ctx.Check(escort.Count > 0 && career.Opposition.Enemies.First().Flight.Ace && career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).All(e => e.Flight.Route == career.Mission.Route),
            $"the ace leads {escort.Count} escort on route {career.Mission.Route}");
        FlyLive(session, 3f);
        ace.DebugForceCrash(captain.PlayerIndex);
        career.Step(GameClock.FixedDt);
        career.Quit();
        ctx.Check(career.Ending is { PrimaryMet: true, Quit: true } ending && ending.Met.Contains(new MissionObjective(ObjectiveKind.DestroyAce, true)),
            $"the ace down, then a quit, pays the bounty's primary ({career.Ending})");
        SettleTheAce(ctx, career, BountySeed);
    }

    // B16's hull: the client's on the player's team at its record, the last hull built, held there (B14:
    // flying its record's route on an escort). The gang's rounds are refused on it and every raider is on
    // torpedoes. Answers its index, -1 when missing.
    private static int CheckClient(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        int first = mission.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        ctx.Check((career.ClientDefence || career.Escort) && mission.ReserveTrigger == ReserveTrigger.HalfFirstWaveDown && first > 0 && mission.Enemies.Count > first,
            $"a {mission.Job} at threat {mission.Threat}: {first} raiders in the first wave, {mission.Enemies.Count - first} in the second, released by {mission.ReserveTrigger}");
        if (mission.Client is not { } site || career.ClientHull is not { } def || session.ZeppelinHulls is not { } hulls || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"the client's hull is built ({mission.Client?.Node}, record read {career.ClientHull != null}, runtime {session.ZeppelinHulls != null})");
            return -1;
        }

        int index = hulls.LiveCount - 1;
        var host = world.FindNodes(def.Node).FirstOrDefault();
        // The career's clearance rule may raise the hull straight up off its record.
        float lift = hulls.LiftAt(index);
        float off = hulls.HullPositionAt(index)?.DistanceTo(site.Position + (Vector3.Up * lift)) ?? float.MaxValue;
        ctx.Check(hulls.NodeAt(index) == def.Node && off < 1f && host != null && host.IsVisibleInTree() && !hulls.IsDormant(def.Node),
            $"the client's {def.Node} from {site.Mission} is woken and shown {off:0.0} m from its record raised {lift:0.0} m ({site.Position.X:0},{site.Position.Y:0},{site.Position.Z:0}), hull {index} of {hulls.LiveCount} ({hulls.NodeAt(index)})");
        if (hulls.NodeAt(index) != def.Node)
        {
            return -1;
        }

        var parts = new List<HullPart>();
        hulls.CollectHullParts(index, parts);
        var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var guns = parts.Select(p => p.Source).OfType<TurretController>().ToList();
        ctx.Check(pools.Count > 0 && pools.All(p => p.Team == AimAssist.PlayerTeam) && guns.All(g => g.Team == AimAssist.PlayerTeam),
            $"the client's {pools.Count} damage pools and {guns.Count} guns are on the player's team {AimAssist.PlayerTeam}");
        FriendlyFire(ctx, session, captain, def.Node, index);
        ctx.Check(guns.All(g => g.Activated) && hulls.BroadsideOf(def.Node) is not { CannonsEngaged: true },
            $"{guns.Count(g => g.Activated)} of the client's {guns.Count} guns are awake, its broadside engaged {hulls.BroadsideOf(def.Node)?.CannonsEngaged.ToString() ?? "(none)"}");
        var raiders = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
        ctx.Check(raiders.All(r => r.Weapons.Loadout?.Hardpoints.Any(h => h.Weapon.DamagesZeppelin && h.Ammo > 0) == true && r.Pilot?.Gunner?.PrimaryTargetName == null),
            $"every raider carries {CareerTunes.Default.Sortie.DefenceRaiderOrdnance} and ranks its own targets ({string.Join(", ", raiders.Select(r => $"{r.Name}: {r.Weapons.Loadout?.Hardpoints.Count(h => h.Weapon.DamagesZeppelin)} pylon(s)"))})");

        FlyLive(session, 3f);
        off = hulls.HullPositionAt(index)?.DistanceTo(site.Position) ?? float.MaxValue;
        if (career.Escort)
        {
            ctx.Check(off > 1f && hulls.MotionFor(def.Node)?.Follower.Net.Name == site.Net && career.Ending == null,
                $"three seconds in, the escorted hull has flown {off:0.0} m along its {hulls.MotionFor(def.Node)?.Follower.Net.Name} route ({career.Ending})");
        }
        else
        {
            ctx.Check(off < 5f && career.Ending == null, $"three seconds in, the client's hull holds {off:0.0} m from its record ({career.Ending})");
        }

        // A torpedo ready and no pursuer, each raider of the first wave goes for one of the client's gas bags.
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).ToHashSet();
        var wave = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        ctx.Check(wave.Count > 0 && wave.All(r => r.Pilot?.Gunner?.Target is { } t && bags.Contains(t)),
            $"three seconds in, every first-wave raider is on a gas bag of the client's ({string.Join(", ", wave.Select(r => $"{r.Name}: {TargetPool.TargetLabel(r.Pilot?.Gunner?.Target)}"))})");
        return index;
    }

    // B16 near the mooring: both hulls, the waves as a base defence's, every raider down wins it.
    private static void DefendTheClient(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        ctx.Check(career.Mission.Zeppelin != null && session.ZeppelinHulls?.NodeAt(0) == SiteCatalogue.PandoraNode,
            $"seed {ClientSeed} is near the mooring: the gang's {session.ZeppelinHulls?.NodeAt(0)} flies beside the client's");
        if (CheckClient(ctx, session, career, captain) is not (>= 0 and var index))
        {
            return;
        }

        var hull = session.ZeppelinHulls!.HullPositionAt(index)!.Value;
        PhotographClient(ctx, session, career, hull);
        void Down(FlightController raider)
        {
            raider.WarpTo(hull + (Vector3.Up * 120f), 0f, 40f);
            raider.DebugForceCrash(captain.PlayerIndex);
        }

        var wave = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        int half = (wave.Count + 1) / 2;
        int Downed() => wave.Count(a => !a.InPlay);
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - 1 - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(Downed() >= half || !career.Opposition.ReserveReleased, $"the second wave holds with {Downed()} of {wave.Count} down");
        foreach (var raider in wave.Where(a => a.InPlay).Take(Math.Max(0, half - Downed())).ToList())
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Opposition.ReserveReleased, $"half the first wave down ({Downed()} of {wave.Count}) releases the second");
        foreach (var raider in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert))
        {
            Down(raider);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } ending && ending.Met.Count == 2,
            $"every raider down wins the client defence ({career.Ending})");
    }

    // B16 far from the mooring: the client's hull alone, lost with its gas bags, unpaid. B14's escort is lost the same way.
    private static void LoseTheClient(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        ctx.Check(career.Mission.Zeppelin == null && session.ZeppelinHulls?.LiveCount == 1,
            $"seed {career.Contract.Seed} is far from the mooring: the client's hull flies alone ({session.ZeppelinHulls?.LiveCount} hull(s))");
        if (CheckClient(ctx, session, career, captain) is not (>= 0 and var index) || session.WorldRuntime is not { } world)
        {
            return;
        }

        var parts = new List<HullPart>();
        var hulls = session.ZeppelinHulls!;
        hulls.CollectHullParts(index, parts);
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var def = career.ClientHull!;

        // full-board decision 13: lost at half its bags down, rounded up, whatever the record's own threshold.
        int lostAt = (bags.Count + 1) / 2;
        foreach (var bag in bags.Take(lostAt - 1))
        {
            world.DamageAt(bag.Anchor, bag.MaxHealth * 10f, raider.PlayerIndex);
        }

        for (int i = 0; i < 5; i++)
        {
            StepLive(session);
        }

        ctx.Check(def.NumHealthyRequired == CareerSorties.ClientRequired(def.Healthy.Count) && bags.Count == def.Healthy.Count && !hulls.IsDead(def.Node) && career.Ending == null,
            $"{lostAt - 1} of {bags.Count} gas bags down hold the client's hull, lost below {def.NumHealthyRequired} of {def.Healthy.Count} ({hulls.SurvivorsOf(def.Node)} standing, {career.Ending})");
        foreach (var bag in bags.Skip(lostAt - 1).Take(1))
        {
            world.DamageAt(bag.Anchor, bag.MaxHealth * 10f, raider.PlayerIndex);
        }

        for (int i = 0; i < 30 && career.Ending == null; i++)
        {
            StepLive(session);
        }

        ctx.Check(session.ZeppelinHulls!.IsDead(career.ClientHull!.Node) && career.Ending is { PrimaryMet: false, CaptainDown: false, Quit: false },
            $"the client's gas bags down lose the defence unpaid ({session.ZeppelinHulls.SurvivorsOf(career.ClientHull!.Node)} bag(s) standing, {career.Ending})");
        ctx.Check(career.Mission.ClientName != null && HudLines(captain).Contains("THE " + CareerDirector.RadioName(career.Mission.ClientName) + " IS LOST", StringComparison.Ordinal),
            $"the radio says '{career.Mission.ClientName}' is lost: {HudLines(captain)}");
    }

    // B14: an escort flies the first wave down, which ends nothing, then wins at the escort's time with raiders still up.
    private static void EscortToTheTime(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var escort = new[] { new MissionObjective(ObjectiveKind.EscortHull, true) };
        ctx.Check(career.Mission.Zeppelin == null && session.ZeppelinHulls?.LiveCount == 1 && career.Mission.Objectives.SequenceEqual(escort),
            $"seed {EscortSeed} is a far {career.Contract.Job}: the client's hull flies alone ({session.ZeppelinHulls?.LiveCount} hull(s)), its one primary {CareerBriefing.Objective(escort[0])}");
        if (CheckClient(ctx, session, career, captain) is not (>= 0 and var index))
        {
            return;
        }

        PhotographClient(ctx, session, career, session.ZeppelinHulls!.HullPositionAt(index)!.Value, "career-escort");
        var rocketeers = career.Opposition.Enemies.Select(e => e.Aircraft.Pilot?.Rocketeer).ToList();
        ctx.Check(rocketeers.Count > 0 && rocketeers.All(r => r is { FiresOnFailedRoll: true }),
            $"every raider launches on a lost roll, so a low rating still torpedoes ({rocketeers.Count(r => r?.FiresOnFailedRoll == true)} of {rocketeers.Count})");
        foreach (var raider in career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).Where(a => a.InPlay).ToList())
        {
            raider.DebugForceCrash(captain.PlayerIndex);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Opposition.ReserveReleased && career.Ending == null, $"the first wave down releases the second and ends nothing ({career.Ending})");
        career.Step(CareerTunes.Default.EscortSeconds);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } ending && ending.Elapsed >= CareerTunes.Default.EscortSeconds
                && career.Opposition.Enemies.Any(e => e.Aircraft.InPlay) && HudLines(captain).Contains("MISSION COMPLETED"),
            $"the escort's {CareerTunes.Default.EscortSeconds:0} s with the hull flying win it, {career.Opposition.Enemies.Count(e => e.Aircraft.InPlay)} raider(s) still up ({career.Ending}): {HudLines(captain)}");
    }

    // A raider with its torpedo ready presses its run on the client's gas bag with the captain on its tail.
    // Hits on the moved hull are not measured here: a moved body misses the space queries inside one frame.
    private static void PressPastThePursuer(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (CheckClient(ctx, session, career, captain) is not (>= 0 and var index))
        {
            return;
        }

        var parts = new List<HullPart>();
        session.ZeppelinHulls!.CollectHullParts(index, parts);
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).ToHashSet();
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial && e.Aircraft.InPlay).Aircraft;
        var nose = raider.NoseDirection.Normalized();
        var tail = raider.WorldPosition - (nose * 300f);
        captain.WarpTo(tail, MissionGenerator.HeadingTo(tail, raider.WorldPosition), 80f);
        bool pursued = AiModeMachine.IsPursuedBy(nose, raider.WorldPosition, captain.WorldPosition, captain.WorldVelocity);
        career.Step(GameClock.FixedDt);
        ctx.Check(pursued && raider.Pilot?.Gunner?.Target is { } t && bags.Contains(t),
            $"the {career.Contract.Job}'s raider {raider.Name}, its torpedo ready and the captain on its tail (pursued {pursued}), holds {TargetPool.TargetLabel(raider.Pilot?.Gunner?.Target)}");
    }
    // B14: every raider down, the second wave too, wins the escort before its time.
    private static void EscortPastEveryRaider(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (CheckClient(ctx, session, career, captain) < 0)
        {
            return;
        }

        foreach (var wave in new[] { EnemyWave.Initial, EnemyWave.Reserve })
        {
            foreach (var raider in career.Opposition.Enemies.Where(e => e.Flight.Wave == wave).Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert).ToList())
            {
                raider.DebugForceCrash(captain.PlayerIndex);
            }

            career.Step(GameClock.FixedDt);
        }

        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } ending && ending.Elapsed < CareerTunes.Default.EscortSeconds,
            $"every raider down wins the escort before its time ({career.Ending})");
    }


    // The destroyed-state parts of hull drawing beside a healthy twin, read off its own mission's definitions (Site.DestroyedStates).
    private static List<string> MixedParts(Node3D hull, AnimArchive own)
    {
        var shown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        void Walk(Node3D n)
        {
            string name = BuiltNode.NameOf(n);
            shown[name] = shown.GetValueOrDefault(name) || n.IsVisibleInTree();
            foreach (var child in n.GetChildren().OfType<Node3D>())
            {
                Walk(child);
            }
        }

        Walk(hull);
        return Site.DestroyedStates(own.Defs).Where(s => shown.GetValueOrDefault(s.Part) && shown.GetValueOrDefault(s.Twin))
            .GroupBy(s => s.Part, StringComparer.OrdinalIgnoreCase).Select(g => $"{g.Key} beside {g.First().Twin}")
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void PhotographClient(TestContext ctx, GameSession session, CareerDirector career, Vector3 hull, string suite = "career-client-defence")
    {
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        raider.WarpTo(hull + new Vector3(220f, 40f, 0f), 0f, 40f);
        var eye = Transform3D.Identity.Translated(hull + new Vector3(520f, 140f, 380f)).LookingAt(hull + new Vector3(110f, 20f, 0f), Vector3.Up);
        string dir = System.IO.Path.Combine(ctx.ScratchDir, suite);
        System.IO.Directory.CreateDirectory(dir);
        if (Photograph(ctx, session, eye, 55f) is { } shot)
        {
            string png = System.IO.Path.Combine(dir, "client.png");
            shot.SavePng(png);
            ctx.Note($"{career.ClientHull?.Node ?? career.EnemyHull?.Node} and a raider: {png}");
        }
        else
        {
            ctx.Note($"the client shot: no image, the process draws nothing");
        }
    }

    // A generated world's raid flies the career's own hull, built under its record's name with every named zone and
    // engine found on it. It is photographed for the user.
    private static void OurHullFlies(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, bool looks)
    {
        var host = session.WorldRuntime?.FindNodes(CargoHull.Node).FirstOrDefault();
        ctx.Check(career.EnemyHull?.Node == CargoHull.Node && host != null,
            $"a generated world's cargo raid flies the career's own hull (record {career.EnemyHull?.Node ?? "none"}, built {host != null})");
        if (host == null || career.EnemyHull is not { } def)
            return;
        var missing = def.Engines.Concat(def.Gasbags.Select(g => g.Node)).Where(n => session.WorldRuntime!.FindNodes(n, host).Count == 0).ToList();
        ctx.Check(missing.Count == 0, $"every engine and gas bag the record names is a node of the hull (missing: {string.Join(", ", missing)})");
        ctx.Check(session.ZeppelinHulls?.PooledEngines(def.Node) == def.Engines.Count, $"each of its {def.Engines.Count} engines carries a pool");
        // A part that took a compiled index would answer for the chapter's own node, as a volcano's world1 did.
        var claimed = Enumerable.Range(0, 200).Select(i => session.WorldRuntime!.ClaimedByIndex(i)).OfType<Node3D>().Where(n => host.IsAncestorOf(n)).Select(BuiltNode.NameOf).ToList();
        ctx.Check(claimed.Count == 0, $"no part of the hull answers a chapter's compiled node index [{string.Join(", ", claimed.Take(6))}]");
        PhotographClient(ctx, session, career, host.GlobalPosition, "career-cargo-raid/cargo-hull");

        // Its four turrets are the raid's guns: awake, on the hull's team, and one shot dead goes quiet.
        var guns = new List<HullPart>();
        session.ZeppelinHulls!.CollectHullParts(Enumerable.Range(0, session.ZeppelinHulls.LiveCount).First(i => session.ZeppelinHulls.NodeAt(i) == def.Node), guns);
        var turrets = guns.Where(p => p.Kind == HullPartKind.Turret).Select(p => p.Source).OfType<TurretController>().ToList();
        bool armed = turrets.Count == 4 && turrets.All(t => t.Alive && t.Activated && t.Team == InstantActionRuntime.EnemyTeam);
        if (turrets.Count > 0 && Photograph(ctx, session, Transform3D.Identity.Translated(host.ToGlobal(new Vector3(45f, 75f, -120f))).LookingAt(turrets[0].WorldPosition, Vector3.Up), 30f) is { } top)
        {
            string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid/cargo-hull", "turret.png");
            top.SavePng(png);
            ctx.Note($"a dorsal turret (teams {string.Join(",", turrets.Select(t => t.Team))}): {png}");
        }
        // A shot reaches each part: a ray from outboard meets a collider under the part before anything else.
        string Struck(Node3D part, Vector3 from, Vector3 to)
        {
            using var hit = host.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, CollisionLayers.World));
            return hit.Count > 0 && hit["collider"].As<Node>() is { } struck ? (part.IsAncestorOf(struck) ? "ok" : host.GetPathTo(struck).ToString()) : "nothing";
        }

        var pod = session.WorldRuntime!.FindNodes("reng2", host)[0];
        var boss = pod.FindChild("reng2_hub", recursive: true, owned: false) as Node3D ?? pod;
        var aim = session.WorldRuntime.Destructibles.All.First(i => i.Anchor == pod).Centre;
        string onAim = Struck(pod, aim + (host.GlobalBasis.X.Normalized() * 60f), aim);
        float off = Mathf.Abs((host.GlobalTransform.AffineInverse() * aim).Z - (host.GlobalTransform.AffineInverse() * boss.GlobalPosition).Z);
        ctx.Check(onAim == "ok" && off is > 5f and < 15f, $"the gun assist's aim point of an engine is inside its nacelle ({onAim}), {off:0.0} m behind the propeller's hub");
        string onEngine = Struck(pod, boss.GlobalPosition + (host.GlobalBasis.X.Normalized() * 60f), boss.GlobalPosition);
        string onTurret = turrets.Count > 0 ? Struck(turrets[0].Site!, turrets[0].WorldPosition + (Vector3.Up * 60f), turrets[0].WorldPosition) : "no turret";
        ctx.Check(onEngine == "ok" && onTurret == "ok", $"a shot from outboard strikes an engine ({onEngine}) and a turret ({onTurret})");
        static List<string> Stray(Node3D hull) => hull.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
            .Where(m => m.IsVisibleInTree() && hull.GetPathTo(m).ToString() is var path && (path.Contains("collision", StringComparison.Ordinal) || path.Contains('@', StringComparison.Ordinal) || (path.StartsWith("mid", StringComparison.Ordinal) && m.VisibilityRangeBegin <= 0f)))
            .Select(m => hull.GetPathTo(m).ToString()).ToList();
        var stray = Stray(host);
        var ranged = host.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.VisibilityRangeBegin + m.VisibilityRangeEnd > 0f && !host.GetPathTo(m).GetName(0).ToString().StartsWith("aagun", StringComparison.Ordinal))
            .Select(m => (m.GlobalTransform * m.CustomAabb).GetCenter()).ToList();
        float spread = ranged.Max(c => c.DistanceTo(ranged[0]));
        ctx.Check(spread < 1f, $"every mesh of the hull but its turrets' ranges from one point, so its stand-ins switch whole ({spread:0.0} m apart)");
        ctx.Check(host.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Any(m => m.IsVisibleInTree() && host.GetPathTo(m).ToString().StartsWith("fins", StringComparison.Ordinal) && m.VisibilityRangeEnd == 0f),
            $"the tail stays drawn beside the stand-ins, which hold none");
        ctx.Check(stray.Count == 0, $"no collision hull and no unranged stand-in is drawn [{string.Join(", ", stray.Take(6))}]");

        if (turrets.Count > 0)
            session.WorldRuntime!.DamageAt(turrets[0].Site!, 1000f, captain.PlayerIndex);
        FlyLive(session, 0.3f);
        bool burnt = turrets.Count > 0 && turrets[0].Site!.FindChild("turret0_wreck", recursive: false, owned: false) is Node3D left && left.IsVisibleInTree();
        ctx.Check(armed && !turrets[0].Alive && burnt && turrets.Skip(1).All(t => t.Alive),
            $"{def.Node} carries {turrets.Count} turret(s), awake and alive ({armed}); one shot dead leaves its burnt cupola ({burnt}) and {turrets.Count(t => t.Alive)} alive");

        // An engine shot dead: its nacelle and propeller give way to its wreck, and the hull counts one engine fewer.
        const string Engine = "reng2";
        bool Drawn(string node) => session.WorldRuntime!.FindNodes(node, host).FirstOrDefault() is { } n && n.IsVisibleInTree();
        bool ran = pod.FindChild("body", recursive: false, owned: false) is Node3D running && running.IsVisibleInTree() && Drawn(Engine + "_prop") && !Drawn(Engine + "_wreck");
        var routed = new List<string>();
        var burst = new List<Vector3>();
        var seats = new List<Vector3>();
        var play = session.WorldRuntime!.ExternalEffect;
        session.WorldRuntime.ExternalEffect = (name, at, node, tracks) =>
        {
            burst.Add(host.GlobalTransform.AffineInverse() * at);
            seats.Add(node == null ? Vector3.Inf : host.GlobalTransform.AffineInverse() * AnimRuntime.VisualOriginOf(node));
            routed.Add($"{name}@{(at - host.GlobalPosition).Length():0}m");
            return play?.Invoke(name, at, node, tracks) ?? false;
        };
        // The cowling tears open 4.4 m ahead of the nacelle's middle, and the engine burns there.
        var inHull = (host.GlobalTransform.AffineInverse() * session.WorldRuntime.Destructibles.All.First(i => i.Anchor == pod).Centre) + new Vector3(0f, 0f, -4.4f);
        session.WorldRuntime!.DamageAt(pod, 40f, captain.PlayerIndex);
        FlyLive(session, 0.2f);
        int staged = burst.Count;
        session.WorldRuntime!.DamageAt(pod, 1000f, captain.PlayerIndex);
        FlyLive(session, 0.3f);
        // A turret killed just before still smokes in these steps, so the engine's own four effects are counted.
        bool own = burst.Count(at => at.DistanceTo(inHull) < 2f) >= 4 && seats.Count(at => at.DistanceTo(inHull) < 2f) >= 4;
        ctx.Check(routed.Any(r => r.StartsWith(GeneratedEffects.SmallBlast, StringComparison.Ordinal)) && staged > 0 && own,
            $"{Engine}'s damage smoke ({staged} effect(s)) and death bursts and the nodes they burn on sit within 2 m of where its cowling tears open ({seats.Count(at => at.DistanceTo(inHull) < 2f)} node(s), {burst.Count(at => at.DistanceTo(inHull) < 2f)} of {burst.Count}) [{string.Join(",", routed)}]");
        routed.Clear();
        var nacelle = session.WorldRuntime.FindNodes(Engine, host)[0];
        bool body = nacelle.FindChild("body", recursive: false, owned: false) is Node3D b && b.Visible;
        ctx.Check(ran && !body && !Drawn(Engine + "_prop") && Drawn(Engine + "_wreck"),
            $"{Engine} runs with its nacelle and propeller drawn ({ran}); dead, its wreck replaces them (body {body}, propeller {Drawn(Engine + "_prop")}, wreck {Drawn(Engine + "_wreck")})");
        var eye = Transform3D.Identity.Translated(nacelle.ToGlobal(new Vector3(140f, -10f, 110f))).LookingAt(host.ToGlobal(new Vector3(60f, -26f, 5f)), Vector3.Up);
        if (Photograph(ctx, session, eye, 40f) is { } shot)
        {
            string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid/cargo-hull", "engine-dead.png");
            shot.SavePng(png);
            ctx.Note($"{Engine} dead beside its running neighbours: {png}");
        }

        // A gas bag shot dead burns its canvas off the frame; the third one down kills the hull, which then falls burning.
        void Shot(Transform3D from, string name)
        {
            if (Photograph(ctx, session, from, 55f) is { } image)
            {
                string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid/cargo-hull", name + ".png");
                image.SavePng(png);
                ctx.Note($"{name}: {png}");
            }
        }

        Transform3D Wide() => Transform3D.Identity.Translated(host.ToGlobal(new Vector3(430f, 90f, -330f))).LookingAt(host.GlobalPosition, Vector3.Up);
        var bag = session.WorldRuntime.FindNodes("envelope2", host)[0];
        session.WorldRuntime.DamageAt(bag, 1000f, captain.PlayerIndex);
        FlyLive(session, 2.5f);
        Shot(Wide(), "bag-burning");
        ctx.Check(routed.Any(r => r.StartsWith(GeneratedEffects.GasBlast, StringComparison.Ordinal)), $"envelope2 burns under fireballs [{string.Join(",", routed)}]");
        // The dead bag's section: every engine and turret nearest it along the hull dies with it, and the others run on.
        var onHull = session.WorldRuntime.Destructibles.All.Where(i => host.IsAncestorOf(i.Anchor)).ToList();
        var sections = onHull.Where(i => BuiltNode.NameOf(i.Anchor).StartsWith("envelope", StringComparison.Ordinal)).ToList();
        float Along(DestructibleRegistry.Instance i) => (host.GlobalTransform.AffineInverse() * i.Centre).Z;
        var mounted = onHull.Except(sections).ToLookup(i => sections.MinBy(b => Mathf.Abs(Along(b) - Along(i)))!.Anchor == bag);
        bool Dead(DestructibleRegistry.Instance i) => i.Status == DestructibleRegistry.State.Destroyed;
        ctx.Check(mounted[true].Count() >= 2 && mounted[true].All(Dead) && mounted[false].Count(Dead) <= 2 && mounted[false].Any(i => !Dead(i)),
            $"envelope2 dead takes its section's {mounted[true].Count()} engine(s) and turret(s) with it ({mounted[true].Count(Dead)} dead), and of the {mounted[false].Count()} elsewhere only those shot before are dead ({mounted[false].Count(Dead)})");
        session.WorldRuntime.ExternalEffect = play;
        FlyLive(session, 5f);
        bool canvas = bag.FindChild("body", recursive: false, owned: false) is Node3D skin && skin.Visible;
        ctx.Check(!canvas && Drawn("frame2") && !session.ZeppelinHulls!.IsDead(def.Node),
            $"envelope2 dead: its canvas is gone ({!canvas}), its frame shows ({Drawn("frame2")}) and the hull lives on four bags ({!session.ZeppelinHulls.IsDead(def.Node)})");
        var slung = onHull.Except(sections).Where(i => !BuiltNode.NameOf(i.Anchor).Contains("eng", StringComparison.Ordinal)
            && (host.GlobalTransform.AffineInverse() * i.Centre).Y < 0f).ToList();
        ctx.Check(slung.Count == 2 && !slung.Any(Dead), $"the {slung.Count} turrets under the gallery outlive the bag burnt above them ({slung.Count(Dead)} dead)");
        Shot(Wide(), "bag-burnt");
        foreach (string other in new[] { "envelope0", "envelope4" })
            session.WorldRuntime.DamageAt(session.WorldRuntime.FindNodes(other, host)[0], 1000f, captain.PlayerIndex);
        FlyLive(session, 1f);
        float height = host.GlobalPosition.Y;
        FlyLive(session, 8f);
        ctx.Check(session.ZeppelinHulls.IsDead(def.Node) && host.GlobalPosition.Y < height - 20f,
            $"three bags down kill the hull ({session.ZeppelinHulls.IsDead(def.Node)}), and it falls ({height:0} to {host.GlobalPosition.Y:0} m in 8 s)");
        ctx.Check(sections.All(Dead) && slung.All(Dead), $"the fire takes the other bags too ({sections.Count(Dead)} of {sections.Count} dead), and the turrets under the gallery ({slung.Count(Dead)} dead)");
        var shed = host.GetParent().GetChildren().OfType<Node3D>().Where(n => BuiltNode.NameOf(n).StartsWith("debris", StringComparison.Ordinal)).ToList();
        ctx.Check(shed.Count >= 5 && shed.All(n => n.IsVisibleInTree()) && shed.Any(n => n.GlobalPosition.Y < host.GlobalPosition.Y - 30f),
            $"the falling hull sheds its loose pieces, {shed.Count} in 9 s, which fall away below it");
        Shot(Wide(), "hull-falling");
        HullsAsBefore(ctx, session, host);
        if (!looks)
        {
            return;
        }

        // It falls until it meets the ground, and lies there.
        for (int i = 0; i < 90; i++)
        {
            var before = host.GlobalTransform;
            FlyLive(session, 1f);
            if (host.GlobalTransform.IsEqualApprox(before))
                break;
        }

        var lies = host.GlobalPosition;
        FlyLive(session, 1f);
        // Its keel is 62 m under the node (cargo_hull.py's freight deck) and is crushed where it struck.
        float over = lies.Y - session.ZeppelinHulls.GroundUnder!(lies);
        ctx.Check(host.GlobalPosition.IsEqualApprox(lies) && host.IsVisibleInTree() && over is > 5f and < 75f,
            $"the wreck comes to rest and stays shown at {lies.Y:0} m, its middle {over:0.0} m over the ground");
        Shot(Transform3D.Identity.Translated(lies + new Vector3(420f, 160f, -420f)).LookingAt(lies, Vector3.Up), "hull-wreck");

        // One hull per livery layout, in a faction's colours, photographed for the user.
        int liveries = 0;
        foreach (string owner in new[] { "black-hat", "blake-aviation", "sacred-trust", "Pacifica" })
        {
            var stand = new Node3D { Position = host.GlobalPosition + new Vector3(0f, 2500f, 0f) };
            session.WorldRuntime.WorldRoot!.AddChild(stand);
            // Seeds that between them fly each crane and the deck.
            ulong fitted = (ulong)Enumerable.Range(0, 4000).First(i => CargoHull.Fittings((ulong)i) is var f && f.Crane == new[] { "side", "trapeze", "stern", "side" }[liveries] && f.Deck == (liveries == 3)
                && (f.Deck || f.Tail == new[] { "fins_flat", "fins_swept", "fins_arc" }[liveries]));
            var want = CargoHull.Fittings(fitted);
            liveries++;
            var painted = CargoHull.Build(stand, session.WorldRuntime, Factions.Shipped.Of(owner), session.SessionTextures, fitted);
            bool Up(string part) => painted?.FindChild(part, recursive: false, owned: false) is Node3D n && n.Visible;
            int logos = painted?.FindChildren("logo*", nameof(Node3D), true, false).OfType<Node3D>().Count(n => n.Visible) ?? 0;
            var astray = painted == null ? new List<string>() : Stray(painted);
            ctx.Check(astray.Count == 0, $"seed {fitted}'s hull draws no collision hull and no unranged stand-in [{string.Join(", ", astray.Take(6))}]");
            bool hooked = painted != null && ZeppelinRigger.Hooks(painted).SingleOrDefault(h => h.Crane!.Visible) is { } shownHook
                && shownHook.Kind == want.Crane && shownHook.Point.GetParent()?.GetParent() == shownHook.Crane;
            ctx.Check(logos == 4 && hooked && new[] { "side", "trapeze", "stern" }.All(c => Up("crane_" + c) == (c == want.Crane))
                    && Up("deck") == want.Deck && new[] { "fins", "fins_flat", "fins_steep", "fins_long", "fins_swept", "fins_arc", "fins_h" }.All(t => Up(t) == (t == want.Tail)),
                $"seed {fitted}'s cargo hull builds in {owner}'s colours with its logo on {logos} panel(s), its {want.Crane} crane alone carrying the hookpoint ({hooked}), {(want.Deck ? "decked" : "no deck")}, its tail {want.Tail} alone shown");
            // The stand-ins carry no tail, so the rolled tail and its fin logos draw past the mid and the far switch.
            string fin = want.Deck ? "logo_finh_" : "logo_fin_";
            var tail = new[] { want.Tail, fin + "r", fin + "l" }.Select(p => painted?.FindChild(p, recursive: false, owned: false)).OfType<Node>()
                .SelectMany(n => n.FindChildren("*", nameof(MeshInstance3D), true, false).Append(n)).OfType<MeshInstance3D>().ToList();
            var cut = tail.Where(m => m.VisibilityRangeBegin > 0f || m.VisibilityRangeEnd > 0f).Select(m => painted!.GetPathTo(m).ToString()).ToList();
            ctx.Check(tail.Count >= 3 && cut.Count == 0, $"seed {fitted}'s tail {want.Tail} and its fin logos ({tail.Count} mesh(es)) draw at every distance [{string.Join(", ", cut.Take(6))}]");
            Shot(Transform3D.Identity.Translated(stand.Position + new Vector3(-420f, -60f, 260f)).LookingAt(stand.Position + new Vector3(0f, -20f, 80f), Vector3.Up), "port-" + owner.Replace(' ', '-'));
            Shot(Transform3D.Identity.Translated(stand.Position + new Vector3(470f, 90f, 150f)).LookingAt(stand.Position + new Vector3(0f, 0f, 60f), Vector3.Up), "livery-" + owner.Replace(' ', '-'));
            Shot(Transform3D.Identity.Translated(stand.Position + new Vector3(160f, 60f, 0f)).LookingAt(stand.Position + new Vector3(0f, 25f, 0f), Vector3.Up), "logo-" + owner.Replace(' ', '-'));

            // The tail on the mid and the far stand-in, from past each switch, zoomed to the hull's length.
            foreach (float range in new[] { 5000f, 10000f })
            {
                var far = Transform3D.Identity.Translated(stand.Position + (new Vector3(0.8f, 0.1f, 0.6f).Normalized() * range)).LookingAt(stand.Position, Vector3.Up);
                if (Photograph(ctx, session, far, Mathf.RadToDeg(2f * MathF.Atan(500f / range))) is { } image)
                {
                    string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid/cargo-hull", $"range{range:0}-{want.Tail}.png");
                    image.SavePng(png);
                    ctx.Note($"{want.Tail} at {range:0} m: {png}");
                }
            }
            stand.Visible = false;
        }
    }

    // The cargo hull as a pirate raid's transport and as a nation's client, on a plain and a decked seed, matches its
    // pinned print. A changed rigging fails here.
    private static void HullsAsBefore(TestContext ctx, GameSession session, Node3D host)
    {
        const string Parts = "pools pm_turret0:75 pm_turret1:75 pm_turret2:75 pm_turret3:75 pm_leng1:88 pm_leng2:88 pm_leng3:88 pm_leng4:88 "
            + "pm_reng1:88 pm_reng2:88 pm_reng3:88 pm_reng4:88 pm_envelope0:150 pm_envelope1:150 pm_envelope2:150 pm_envelope3:150 pm_envelope4:150; "
            + "turrets 4; engines 8; ranges 0-0x26 0-4000x135 4000-9000x2 9000-0x1; shown ";
        var pinned = new Dictionary<ulong, string>
        {
            [3] = Parts + "crane_side_door_r crane_trapeze fins_swept deckpoint; hook on crane_trapeze",
            [22] = Parts + "crane_side crane_side_door_r crane_side_hoist deck fins_h mid_deck deckpoint; hook on crane_side",
        };
        foreach (var (seed, print) in pinned)
        {
            foreach (string owner in new[] { "black-hat", "Pacifica" })
            {
                var stand = new Node3D { Position = host.GlobalPosition + new Vector3(0f, 2500f, 0f) };
                session.WorldRuntime!.WorldRoot!.AddChild(stand);
                var hull = CargoHull.Build(stand, session.WorldRuntime, Factions.Shipped.Of(owner), session.SessionTextures, seed);
                string got = hull == null ? "not built" : HullPrint(session, hull);
                ctx.Check(got == print, $"seed {seed}'s cargo hull in {owner}'s colours is built as before: {got}");
                stand.Visible = false;
            }
        }
    }

    // The least gap in the hull's frame from the captain's collision boxes to the deck's mesh boxes, plate and island, and that mesh.
    // Read shown or hidden, so an undecked hull measures its crane's hang too.
    private static (float Gap, string Part) DeckGap(Node3D host, FlightController captain)
    {
        var inHull = host.GlobalTransform.AffineInverse();
        var plane = captain.Collider?.Parts.Select(p => inHull * captain.GlobalTransform * (p.Local * p.Hull.Bounds)).ToList() ?? new List<Aabb>();
        var deck = host.FindChild(Boarding.DeckPart, recursive: false, owned: false)?.FindChildren("*", nameof(MeshInstance3D), true, false)
            .OfType<MeshInstance3D>().Where(m => m.Mesh != null).Select(m => (Box: inHull * m.GlobalTransform * m.Mesh.GetAabb(), Part: m.GetParent().Name + "/" + m.Name)).ToList();
        static float Apart(Aabb a, Aabb b) => new Vector3(
            Mathf.Max(0f, Mathf.Max(a.Position.X - b.End.X, b.Position.X - a.End.X)),
            Mathf.Max(0f, Mathf.Max(a.Position.Y - b.End.Y, b.Position.Y - a.End.Y)),
            Mathf.Max(0f, Mathf.Max(a.Position.Z - b.End.Z, b.Position.Z - a.End.Z))).Length();
        return plane.Count == 0 || deck is not { Count: > 0 } ? (-1f, "no plane or deck boxes")
            : deck.SelectMany(d => plane.Select(p => (Gap: Apart(p, d.Box), d.Part))).MinBy(g => g.Gap);
    }

    // A built hull's pools in registration order with their hit points, its meshes per draw range
    // and the fittings its seed shows.
    private static string HullPrint(GameSession session, Node3D hull)
    {
        var pools = session.WorldRuntime!.Destructibles.All.Where(i => hull.IsAncestorOf(i.Anchor)).ToList();
        int Count(string part) => pools.Count(p => p.Def.Name.Contains(part, StringComparison.Ordinal));
        var ranges = hull.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null)
            .GroupBy(m => $"{m.VisibilityRangeBegin:0}-{m.VisibilityRangeEnd:0}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}x{g.Count()}");
        var shown = hull.GetChildren().OfType<Node3D>().Where(n => n.Visible && n.Name.ToString() is var name
            && (name.StartsWith("crane_", StringComparison.Ordinal) || name.StartsWith("fins", StringComparison.Ordinal) || name.Contains("deck", StringComparison.Ordinal))).Select(n => n.Name.ToString());
        string hook = ZeppelinRigger.Hooks(hull).FirstOrDefault(h => h.Crane!.Visible) is { } shownHook && shownHook.Point.GetParent()?.GetParent() is Node3D crane ? crane.Name : "none";
        return $"pools {string.Join(" ", pools.Select(p => $"{p.Def.Name}:{p.MaxHealth:0}"))}; turrets {Count("turret")}; engines {Count("eng")}; "
            + $"ranges {string.Join(" ", ranges)}; shown {string.Join(" ", shown)}; hook on {hook}";
    }

    // The client's train stands on the player's team at the start of its run, the gang's rounds refused on every car.
    // Every raider flies its stock fit with the train's bias. Answers the train, null where it did not build.
    private static Train? CheckTrain(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        ctx.Check(career.TrainDefence && mission.Train is { } run && Math.Abs(run.To - run.From) >= Train.ShortestRoute
                && mission.Objectives.SequenceEqual(new[] { new MissionObjective(ObjectiveKind.TrainSafe, true) }),
            $"the contract is a {mission.Job} on the run {mission.Train?.From:0} to {mission.Train?.To:0} m, its one primary {CareerBriefing.Objective(CareerBriefing.Primary(JobType.TrainDefence))}");
        if (career.Site.ClientTrain is not { } train || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"the client's train stands in the world");
            return null;
        }

        var listed = new AimCandidateSet();
        listed.AddMissionStructures(world.Destructibles);
        ctx.Check(train.Cars.Count == Train.Consist.Count && !train.Arrived && !train.Stopped
                && train.Cars.All(c => c.Pool.Team == AimAssist.PlayerTeam && listed.Structures.Any(s => s.Source == c.Pool)),
            $"the train's {train.Cars.Count} cars stand on the player's team {AimAssist.PlayerTeam}, each in the AI's structure list, head at {train.Head:0} m");

        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var rocket = weapons.Get(SpareRocket);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun && w.HealthDamage is > 0f);
        var pools = world.Destructibles.All.Where(i => train.Cars.Any(c => c.Root == i.Anchor || c.Root.IsAncestorOf(i.Anchor))).ToList();
        if (session.Projectiles?.WorldDamageGate is { } gate && rocket != null && gun != null && pools.Count > 0)
        {
            ctx.Check(pools.All(p => !gate(p.DamageNode, rocket, captain.Team) && !gate(p.DamageNode, gun, captain.Team))
                    && pools.All(p => gate(p.DamageNode, rocket, InstantActionRuntime.EnemyTeam) && gate(p.DamageNode, gun, InstantActionRuntime.EnemyTeam)),
                $"the captain's team {captain.Team} {rocket.Id} and {gun.Id} are refused on all {pools.Count} of the train's pools, a raider's pass");
        }
        else
        {
            ctx.Check(false, $"the friendly-fire check finds the round pool's gate, {SpareRocket}, a gun and the train's pools ({pools.Count})");
        }

        var raiders = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
        ctx.Check(raiders.Count > 0 && raiders.All(r => r.Pilot?.Gunner is { PrimaryTargetName: null, StructuresWithAircraft: true } g && g.RatingBiases?.Any(b => b.Pattern == Train.BiasPattern) == true
                    && r.Weapons.Loadout?.Hardpoints.Any(h => h.Weapon.DamagesZeppelin) == false),
            $"every one of {raiders.Count} raiders flies its stock fit and ranks its own targets with the train's bias {Train.BiasPattern}");
        return train;
    }

    // A raider held near the train goes for a car and the train runs at its speed. Every raider down wins it with the train under way,
    // and the train runs on to the end of its run.
    private static void DefendTheTrain(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (CheckTrain(ctx, session, career, captain) is not { } train)
        {
            return;
        }

        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        var pools = train.Cars.Select(c => (object)c.Pool).ToHashSet();
        var engine = train.Cars[0].Root.GlobalPosition;
        var from = engine + new Vector3(600f, 200f, 0f);
        raider.WarpTo(from, MissionGenerator.HeadingTo(from, engine), 50f);
        captain.Held = true;
        captain.PlaceHeld(engine + new Vector3(-1500f, 300f, 0f), engine);
        career.Step(GameClock.FixedDt);
        ctx.Check(pools.Contains(raider.Pilot?.Gunner?.Target!),
            $"the raider {raider.Name} {raider.WorldPosition.DistanceTo(engine):0} m off the engine holds {TargetPool.TargetLabel(raider.Pilot?.Gunner?.Target)}");

        float head = train.Head;
        for (int i = 0; i < 120; i++)
        {
            train.Step(GameClock.FixedDt);
            StepLive(session);
        }

        float ran = Math.Abs(train.Head - head), expected = Train.Speed * 120 * GameClock.FixedDt;
        ctx.Check(Math.Abs(ran - expected) < 0.5f && train.Cars[0].Pool.Velocity.Length() is > Train.Speed - 0.5f and < Train.Speed + 0.5f,
            $"the train runs {ran:0.0} m in 120 steps ({expected:0.0} expected), its engine's pool at {train.Cars[0].Pool.Velocity.Length():0.0} m/s");
        TrainMarked(ctx, session, captain, train, "Defend");

        void Down(IEnumerable<FlightController> raiders)
        {
            foreach (var down in raiders.Where(a => a.InPlay && !a.Inert).ToList())
            {
                down.WarpTo(down.WorldPosition + (Vector3.Up * 60f), 0f, 40f);
                down.DebugForceCrash(captain.PlayerIndex);
            }
        }

        Down(career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft));
        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending == null && career.Opposition.ReserveReleased, $"the first wave down releases the second and wins nothing yet ({career.Ending})");
        Down(career.Opposition.Enemies.Select(e => e.Aircraft));
        career.Step(GameClock.FixedDt);
        ctx.Check(!train.Arrived && !train.Stopped && career.Ending is { PrimaryMet: true, CaptainDown: false } ending && !ending.Result.HullLost
                && HudLines(captain).Contains("MISSION COMPLETED"),
            $"every raider down wins it with the train under way at {train.Head:0} m of its run to {career.Mission.Train?.To:0} ({career.Ending}): {HudLines(captain)}");
        TrainUnmarked(ctx, captain, "the defence won");

        for (int i = 0; i < 1000 && !train.Arrived; i++)
        {
            train.Step(1f);
        }

        ctx.Check(train.Arrived && !train.Stopped, $"the train runs on to arrive at {train.Head:0} m, the end of its run at {career.Mission.Train?.To:0}");
    }

    // The train's locomotive marked for the captain on the moving engine, an objective on the train's team selected once.
    private static void TrainMarked(TestContext ctx, GameSession session, FlightController captain, Train train, string action)
    {
        // The frame's targeting pass, which a suite's session step does not reach, then the director's pick.
        captain._Process(GameClock.FixedDt);
        StepLive(session);
        captain._Process(GameClock.FixedDt);
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        var mark = feed.FirstOrDefault(c => c.Source is ObjectiveSite { Node: Site.TrainSite });
        var engine = train.Cars[0];
        float off = mark.Source is ObjectiveSite at ? at.Position.DistanceTo(engine.Root.GlobalPosition) : float.NaN;
        ctx.Check(mark.Source is ObjectiveSite { Objective: true } site && mark.Live && mark.Team == engine.Pool.Team && site.CategoryFor(captain.Team) == action
                && off < engine.Length && captain.Targeting.Selection?.Current?.Source == site,
            $"the locomotive is marked for the captain as '{(mark.Source as ObjectiveSite)?.DisplayName}' / '{(mark.Source as ObjectiveSite)?.CategoryFor(captain.Team)}' on team {mark.Team}, {off:0.0} m off its root, selected {captain.Targeting.Selection?.Current?.Name ?? "nothing"}");
    }

    // The locomotive's marker leaves the captain's cycle once the train job is settled.
    private static void TrainUnmarked(TestContext ctx, FlightController captain, string why)
    {
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        ctx.Check(!feed.Any(c => c.Source is ObjectiveSite { Node: Site.TrainSite }), $"{why}, the locomotive is marked no more");
    }

    // The enemy train stands on the enemy team at the start of its run, every car listed and the captain's rounds passing on it.
    // A flak gun is awake on its boxcar and an assault's escort floor flies. Answers the train and its gun.
    private static (Train Train, CareerTarget Gun)? CheckEnemyTrain(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        int escorts = mission.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        ctx.Check(career.TrainAttack && mission.Train is { } run && Math.Abs(run.To - run.From) >= Train.ShortestRoute
                && mission.Objectives.SequenceEqual(new[] { new MissionObjective(ObjectiveKind.StopTrain, true) })
                && escorts >= mission.Threat + CareerTunes.Default.Contracts.MinHullEscortOverThreat,
            $"the contract is a {mission.Job} on the run {mission.Train?.From:0} to {mission.Train?.To:0} m with {escorts} escorts, its one primary {CareerBriefing.Objective(CareerBriefing.Primary(JobType.TrainAttack))}");
        if (career.Site.EnemyTrain is not { } train || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"the enemy train stands in the world");
            return null;
        }

        var listed = new AimCandidateSet();
        listed.AddMissionStructures(world.Destructibles);
        ctx.Check(train.Cars.Count == Train.Armed.Count && !train.Arrived && !train.Stopped
                && train.Cars.All(c => c.Pool.Team == InstantActionRuntime.EnemyTeam && listed.Structures.Any(s => s.Source == c.Pool)),
            $"the train's {train.Cars.Count} cars stand on the enemy team {InstantActionRuntime.EnemyTeam}, each in the AI's structure list, head at {train.Head:0} m");

        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun && w.HealthDamage is > 0f);
        var gate = session.Projectiles?.WorldDamageGate;
        ctx.Check(gun != null && train.Cars.All(c => gate?.Invoke(c.Pool.DamageNode, gun, captain.Team) ?? true),
            $"the captain's team {captain.Team} {gun?.Id} pass on all {train.Cars.Count} of the train's pools (gate {(gate == null ? "none" : "installed")})");

        var gunned = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab && train.Cars.Any(c => c.Root == t.Copy && c.Pool == t.Pool)).ToList();
        ctx.Check(gunned.Count == Train.ArmedGuns && gunned.All(t => t.Guns.Count == 1 && t.Guns.All(g => g.Activated && g.Alive && g.Team == InstantActionRuntime.EnemyTeam)),
            $"each gun car carries its gun: {string.Join(", ", gunned.Select(t => $"{t.Copy.Name} {string.Join("/", t.Guns.Select(g => $"{g.Def.Title} {(g.Activated ? "awake" : "asleep")} team {g.Team}"))}"))}");
        var quadGun = gunned.FirstOrDefault(t => t.Copy.Name.ToString().Contains(Train.QuadCar, StringComparison.Ordinal))?.Guns.FirstOrDefault();
        ctx.Check(quadGun != null && Mathf.IsEqualApprox(quadGun.RefireWindow.Max, quadGun.Def.FireRateMax / Train.QuadBarrels),
            $"the four-barrel car fires every {quadGun?.RefireWindow.Max:0.###} s, its gunner's {quadGun?.Def.FireRateMax:0.##} s over {Train.QuadBarrels} barrels");
        var battery = gunned.FirstOrDefault(t => t.Copy.Name.ToString().Contains("flak_car", StringComparison.Ordinal));
        return battery is { Guns.Count: > 0 } && gunned.Count == Train.ArmedGuns ? (train, battery) : null;
    }

    // The train runs at its speed with its gun cars, and both guns fire at the captain flown past them. The locomotive
    // destroyed stops every car and wins it.
    private static void StopTheTrain(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (CheckEnemyTrain(ctx, session, career, captain) is not var (train, battery) || session.WorldRuntime is not { } world)
        {
            return;
        }

        PastTheLaunch(session);
        var gun = battery.Guns[0];
        var (head, at) = (train.Head, gun.WorldPosition);
        var engine = train.Cars[0].Root;
        Node3D Part(Node3D car, string name) => (Node3D)car.FindChild(name, recursive: true, owned: false);
        var (axle, rods, truck) = (Part(engine, "axle0"), Part(engine, "rods1"), Part(train.Cars[1].Root, "truck0"));
        var (axleWas, rodsWas) = (axle.Transform, rods.Position);
        for (int i = 0; i < 120; i++)
        {
            train.Step(GameClock.FixedDt);
            StepLive(session);
        }

        float ran = Math.Abs(train.Head - head), expected = Train.Speed * 120 * GameClock.FixedDt;
        float turned = Mathf.AngleDifference(axleWas.Basis.GetEuler().Z, axle.Transform.Basis.GetEuler().Z), want = Mathf.AngleDifference(0f, -ran / axle.Position.Y);
        ctx.Check(Mathf.Abs(turned - want) < 0.01f && rods.Position.DistanceTo(rodsWas) > 0.01f,
            $"the drivers turn {turned:0.000} rad over {ran:0.0} m ({want:0.000} expected), the coupling rod moved {rods.Position.DistanceTo(rodsWas):0.000} m");
        ctx.Check(Math.Abs(ran - expected) < 0.5f && Math.Abs(gun.WorldPosition.DistanceTo(at) - ran) < 2f && Math.Abs(gun.PlatformVelocity.Length() - Train.Speed) < 1.5f,
            $"the train runs {ran:0.0} m in 120 steps ({expected:0.0} expected), its gun {gun.WorldPosition.DistanceTo(at):0.0} m with it at {gun.PlatformVelocity.Length():0.0} m/s");

        // The escort circles the locomotive, not the start it left. A zero tether (a recon net's sleep) holds it off the captain.
        // A minute on, every escort flies within its ring and a margin of it. Woken again after.
        var start = train.Cars[0].Root.GlobalPosition;
        TrainMarked(ctx, session, captain, train, "Destroy");
        var pilots = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft.Pilot).OfType<AiPilot>().ToList();
        pilots.ForEach(p => p.Tether = (start, 0f));
        var track = new List<string>();
        float swivel = 0f;
        for (int i = 0; i < 3600; i++)
        {
            train.Step(GameClock.FixedDt);
            StepLive(session);
            swivel = Math.Max(swivel, Mathf.Abs(truck.Transform.Basis.GetEuler().Y));
            if (i % 600 == 599)
            {
                var now = train.Cars[0].Root.GlobalPosition;
                track.Add(Log.Format($"{(i + 1) * GameClock.FixedDt:0} s: {string.Join("/", career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial && e.Aircraft.InPlay).Select(e => Log.Format($"{Flat(e.Aircraft.WorldPosition, now):0}")))} m"));
            }
        }

        ctx.Note($"escort to locomotive over the minute: {string.Join(", ", track)}");
        ctx.Check(swivel > 0.002f, $"the car behind the locomotive turns its front truck up to {Mathf.RadToDeg(swivel):0.00} degrees on the minute's curves");
        TrainMarked(ctx, session, captain, train, "Destroy");

        pilots.ForEach(p => p.Tether = null);

        var loco = train.Cars[0].Root.GlobalPosition;
        var escort = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial && e.Aircraft.InPlay).Select(e => Flat(e.Aircraft.WorldPosition, loco)).ToList();
        ctx.Check(Flat(loco, start) > 500f && escort.Count > 0 && escort.All(d => d < CareerTunes.Default.DefenderRing * 1.5f),
            $"a minute on, the locomotive {Flat(loco, start):0} m from where it was, its {escort.Count} escort fly {string.Join(", ", escort.Select(d => $"{d:0}"))} m off it (ring {CareerTunes.Default.DefenderRing:0} m)");

        var mount = battery.Copy.GlobalPosition;
        var from = mount + new Vector3(0f, 150f, 350f);
        captain.WarpTo(from, MissionGenerator.HeadingTo(from, mount), 60f);
        var all = career.Site.Targets.Where(t => train.Cars.Any(c => c.Root == t.Copy)).SelectMany(t => t.Guns).ToList();
        for (int i = 0; i < 600 && all.Any(g => g.ShotsFired == 0); i++)
        {
            train.Step(GameClock.FixedDt);
            session._Process(GameClock.FixedDt);
        }

        ctx.Check(all.Count == Train.ArmedGuns && all.All(g => g.ShotsFired > 0),
            $"the train's guns fire at the captain flown past them: {string.Join(", ", all.Select(g => $"{g.Def.Title} {g.ShotsFired} round(s) of {g.Weapon.Id} (gate {g.Gate})"))}");

        // A gun car killed on the moving train takes its gun down with it and stands as its wreck.
        var quad = train.Cars.First(c => c.Model == "quad_car");
        var quadGuns = career.Site.Targets.Where(t => t.Copy == quad.Root).SelectMany(t => t.Guns).ToList();
        world.DamageAt(quad.Pool.Anchor, quad.Pool.MaxHealth * 10f, captain.PlayerIndex);
        for (int i = 0; i < 6; i++)
        {
            train.Step(GameClock.FixedDt);
            session._Process(GameClock.FixedDt);
        }

        var wreck = quad.Root.FindChild(GeneratedModels.DestroyedName, recursive: true, owned: false) as Node3D;
        ctx.Check(quad.Pool.Status == DestructibleRegistry.State.Destroyed && quadGuns.Count == 1 && quadGuns.All(g => !g.Alive) && wreck is { Visible: true },
            $"the killed {quad.Root.Name} takes its {quadGuns.Count} gun down (alive {string.Join("/", quadGuns.Select(g => g.Alive))}) and shows its wreck ({wreck?.Visible})");

        world.DamageAt(train.Cars[0].Pool.Anchor, train.Cars[0].Pool.MaxHealth * 10f, captain.PlayerIndex);
        train.Step(GameClock.FixedDt);
        float stoppedAt = train.Head;
        var (axleStopped, truckStopped) = (axle.Transform, truck.Transform);
        train.Step(1f);
        ctx.Check(axle.Transform == axleStopped && truck.Transform == truckStopped, $"the stopped train's drivers and trucks stand still");
        ctx.Check(train.Stopped && train.Head == stoppedAt && train.Cars.All(c => c.Pool.Velocity == Vector3.Zero),
            $"the dead locomotive stops every car at {train.Head:0} m (stopped {train.Stopped})");
        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } ending && !ending.Result.HullLost && HudLines(captain).Contains("MISSION COMPLETED"),
            $"the dead locomotive wins the train attack ({career.Ending}): {HudLines(captain)}");
        TrainUnmarked(ctx, captain, "the locomotive dead");

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
    }

    // A strike won, a ground defence won and one lost at the world's piece. A strike's loss is any strike's, which career-multi-site-strike quits.
    private static void FlyPiece(TestContext ctx, SetPieceKind kind, string biome, int world)
    {
        string chapter = BiomeProfile.Named(biome)!.Chapter;
        ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter}'s world");
        Contract Sortie(JobType job) => Job(job, PieceSeed, chapter) with { Generated = new GeneratedStage(biome, world, false, Piece: kind) };
        FlySortie(ctx, PieceSeed, StrikeThePiece, Flying(Sortie(JobType.Strike)), chapter);
        FlySortie(ctx, PieceSeed, DefendThePiece, Flying(Sortie(JobType.GroundDefence)), chapter);
        FlySortie(ctx, PieceSeed, LoseThePiece, Flying(Sortie(JobType.GroundDefence)), chapter);
    }

    // The turrets standing in a fort's gun models.
    private static List<TurretController> FortGuns(GameSession session) => session.WorldRuntime!.Destructibles.All
        .Where(p => new[] { "pm_fort_tower_", "pm_flak_pit_", "pm_mg_nest_" }.Any(m => p.Anchor.Name.ToString().StartsWith(m, StringComparison.Ordinal)))
        .SelectMany(p => session.Emplacements.Where(t => t.Site is { } gun && p.Anchor.IsAncestorOf(gun))).Distinct().ToList();

    // The piece's own works stand as the site's targets on its team, their pools whole, with the guns that guard them awake on it.
    // Answers the works.
    private static List<CareerTarget> CheckPiece(TestContext ctx, GameSession session, CareerDirector career, int team)
    {
        var piece = GeneratedSites.PieceOf(career.Mission.Settlement?.Kind);
        var works = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        var guns = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
        var listed = new AimCandidateSet();
        listed.AddMissionStructures(session.WorldRuntime!.Destructibles);
        ctx.Check(piece != null && works.Count >= 3 && works.All(t => SetPieceKit.WorksOf(piece.Value).Any(m => t.Prefab.StartsWith($"pm_{m}_", StringComparison.Ordinal)))
                && works.All(t => t.Pool is { } pool && pool.Team == team && pool.Health == pool.MaxHealth && listed.Structures.Any(s => s.Source == pool)),
            $"the {piece}'s {works.Count} works stand whole on team {team} in the AI's structure list: {string.Join(", ", works.Select(t => $"{t.Prefab} {t.Pool?.Health:0}/{t.Pool?.MaxHealth:0} HP team {t.Pool?.Team}"))}");
        // The marker, and the point the AI fires at, against the middle of the model as it stands. A toppled wreck once pulled both 12 m aside.
        float Off(CareerTarget t)
        {
            var stands = SubtreeBounds.WorldAabb((Node3D)t.Copy.FindChild(GeneratedModels.HealthyName, recursive: false, owned: false)).GetCenter();
            return Mathf.Max(stands.DistanceTo(ObjectiveSites.SiteAnchor(t.Copy)), stands.DistanceTo(t.Pool!.Centre));
        }

        ctx.Check(works.All(t => Off(t) < 1f), $"each is marked and aimed at on its middle: {string.Join(", ", works.Select(t => $"{t.Prefab} {Off(t):0.0} m off"))}");
        ctx.Check((piece == SetPieceKind.Fort ? guns.Count == FortGunCount : guns.Count == career.Mission.Targets.Count && guns.Count > 0)
                && guns.All(g => g.Guns.Count > 0 && g.Guns.All(t => t.Activated && t.Team == team)),
            $"its {guns.Count} gun position(s) ({career.Mission.Targets.Count} placed) are awake on team {team}: {string.Join(", ", guns.Select(g => $"{g.Copy.Name} {g.Guns.Count} gun(s)"))}");
        return works;
    }

    private static void StrikeThePiece(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var works = CheckPiece(ctx, session, career, InstantActionRuntime.EnemyTeam);
        foreach (var target in works.Skip(1))
        {
            Destroy(session.WorldRuntime!, target);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending == null, $"one of the {works.Count} works standing flies on ({career.Ending?.ToString() ?? "none"})");
        Destroy(session.WorldRuntime!, works[0]);
        foreach (var (_, aircraft) in career.Opposition.Enemies)
        {
            aircraft.DebugForceCrash();
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } && HudLines(captain).Contains("MISSION COMPLETED", StringComparison.Ordinal),
            $"every one of its works down wins the strike ({career.Ending}): {HudLines(captain)}");
    }

    private static void DefendThePiece(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var works = CheckPiece(ctx, session, career, AimAssist.PlayerTeam);
        if (works.Count == 0)
        {
            return;
        }

        // The raiders' bias has to name the works, or they fly past them for the guns.
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        var site = works[0].Pool!.Centre;
        var from = site + new Vector3(900f, 250f, 0f);
        raider.WarpTo(from, MissionGenerator.HeadingTo(from, site), 50f);
        captain.Held = true;
        captain.PlaceHeld(site + new Vector3(-400f, 200f, 0f), site);
        bool On() => works.Any(w => ReferenceEquals(w.Pool, raider.Pilot?.Gunner?.Target));
        float flown = 0f;
        for (; flown < 5f && raider.InPlay && !On(); flown += GameClock.FixedDt)
        {
            StepLive(session);
        }

        ctx.Check(On(), $"a raider in reach holds one of the works, {TargetPool.TargetLabel(raider.Pilot?.Gunner?.Target)}, after {flown:0.0} s");
        for (int wave = 0; wave < 2; wave++)
        {
            foreach (var plane in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert).ToList())
            {
                plane.WarpTo(site + (Vector3.Up * 300f), 0f, 40f);
                plane.DebugForceCrash(captain.PlayerIndex);
            }

            career.Step(GameClock.FixedDt);
        }

        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false }, $"every raider down wins the defence ({career.Ending}): {HudLines(captain)}");
    }

    private static void LoseThePiece(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var works = CheckPiece(ctx, session, career, AimAssist.PlayerTeam);
        int lostAt = Enumerable.Range(1, works.Count).FirstOrDefault(n => CareerSorties.SiteLost(works.Count, n, CareerTunes.Default));
        foreach (var target in works.Take(lostAt - 1))
        {
            Destroy(session.WorldRuntime!, target);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(lostAt > 0 && career.Ending == null, $"{lostAt - 1} of {works.Count} works down fly on ({career.Ending?.ToString() ?? "none"}): {HudLines(captain)}");
        Destroy(session.WorldRuntime!, works[Math.Max(0, lostAt - 1)]);
        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending is { PrimaryMet: false, CaptainDown: false, Quit: false }, $"{lostAt} of {works.Count} works down lose the defence ({career.Ending}): {HudLines(captain)}");
    }

    // B19's site: the strike's copies on the player's team, the gang's rounds refused on every pool of them.
    // Every raider flies its stock fit and ranks its own targets with the opt-out. Answers the site's dumps.
    private static List<CareerTarget> CheckSite(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        var dumps = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        var flak = career.Site.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
        int first = mission.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        ctx.Check(career.GroundDefence && mission.Zeppelin == null && mission.ReserveTrigger == ReserveTrigger.HalfFirstWaveDown && first > 0 && mission.Enemies.Count > first,
            $"seed {GroundSeed} is a far {mission.Job} at threat {mission.Threat}: {first} raiders in the first wave, {mission.Enemies.Count - first} in the second, released by {mission.ReserveTrigger}");
        if (session.WorldRuntime is not { } world || dumps.Count == 0)
        {
            ctx.Check(false, $"the site stands ({dumps.Count} dumps placed)");
            return new List<CareerTarget>();
        }

        var listed = new AimCandidateSet();
        listed.AddMissionStructures(world.Destructibles);
        ctx.Check(career.Site.Targets.Count == mission.Targets.Count && dumps.All(t => t.Pool?.Team == AimAssist.PlayerTeam && listed.Structures.Any(s => s.Source == t.Pool))
                && flak.Count > 0 && flak.All(f => f.Guns.Count > 0 && f.Guns.All(g => g.Activated && g.Team == AimAssist.PlayerTeam)),
            $"the site's {dumps.Count} dumps stand on the player's team {AimAssist.PlayerTeam} in the AI's structure list, its {flak.Count} flak copies' guns awake on that team ({career.Site.Targets.Count} of {mission.Targets.Count} placed)");

        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var rocket = weapons.Get(SpareRocket);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun && w.HealthDamage is > 0f);
        var pools = world.Destructibles.All.Where(i => career.Site.Targets.Any(t => t.Copy == i.Anchor || t.Copy.IsAncestorOf(i.Anchor))).ToList();
        if (session.Projectiles?.WorldDamageGate is { } gate && rocket != null && gun != null && pools.Count > 0)
        {
            ctx.Check(pools.All(p => !gate(p.DamageNode, rocket, captain.Team) && !gate(p.DamageNode, gun, captain.Team))
                    && pools.All(p => gate(p.DamageNode, rocket, InstantActionRuntime.EnemyTeam) && gate(p.DamageNode, gun, InstantActionRuntime.EnemyTeam)),
                $"the captain's team {captain.Team} {rocket.Id} and {gun.Id} are refused on all {pools.Count} of the site's pools, a raider's pass");
        }
        else
        {
            ctx.Check(false, $"the friendly-fire check finds the round pool's gate, {SpareRocket}, a gun and the site's pools ({pools.Count})");
        }

        var raiders = career.Opposition.Enemies.Select(e => e.Aircraft).ToList();
        ctx.Check(raiders.All(r => r.Pilot?.Gunner is { PrimaryTargetName: null, StructuresWithAircraft: true, RatingBiases.Count: > 0 }
                    && r.Weapons.Loadout?.Hardpoints.Any(h => h.Weapon.DamagesZeppelin) == false)
                && career.GangFlight.Gang.Skip(1).All(g => g.Aircraft.Pilot?.Gunner?.StructuresWithAircraft == false),
            $"every raider flies its stock fit, ranks its own targets and opts out of the aircraft-first preference, no wingman does ({string.Join(", ", raiders.Select(r => $"{r.Name}: {string.Join("/", r.Weapons.Loadout?.Hardpoints.Select(h => $"{h.Weapon.Id}x{h.Ammo}") ?? Array.Empty<string>())}"))})");
        return dumps;
    }

    // B19: a raider in reach takes a dump with the captain held near the site. The second wave waits for
    // half the first, and every raider down wins it.
    private static void DefendTheSite(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var dumps = CheckSite(ctx, session, career, captain);
        if (dumps.Count == 0)
        {
            return;
        }

        OrderOntoTheSite(ctx, session, career, captain, dumps);

        // The captain inside the raider's 2,000 m attack range: under the preference it would drop every structure.
        var site = dumps[0].Pool!.Centre;
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        var from = site + new Vector3(900f, 250f, 0f);
        raider.WarpTo(from, MissionGenerator.HeadingTo(from, site), 50f);
        captain.Held = true;
        captain.PlaceHeld(site + new Vector3(-400f, 150f, 0f), site);
        float flown = 0f;
        for (; flown < 5f && raider.InPlay && !dumps.Any(d => ReferenceEquals(d.Pool, raider.Pilot?.Gunner?.Target)); flown += GameClock.FixedDt)
        {
            StepLive(session);
        }

        ctx.Check(dumps.Any(d => ReferenceEquals(d.Pool, raider.Pilot?.Gunner?.Target)),
            $"the raider holds {TargetPool.TargetLabel(raider.Pilot?.Gunner?.Target)} after {flown:0.0} s with the captain {raider.WorldPosition.DistanceTo(captain.WorldPosition):0} m off and the site {raider.WorldPosition.DistanceTo(site):0} m");
        PhotographSite(ctx, session, career, site);

        void Down(FlightController plane)
        {
            plane.WarpTo(site + (Vector3.Up * 120f), 0f, 40f);
            plane.DebugForceCrash(captain.PlayerIndex);
        }

        var wave = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        int half = (wave.Count + 1) / 2;
        int Downed() => wave.Count(a => !a.InPlay);
        foreach (var plane in wave.Where(a => a.InPlay).Take(Math.Max(0, half - 1 - Downed())).ToList())
        {
            Down(plane);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(Downed() >= half || !career.Opposition.ReserveReleased, $"the second wave holds with {Downed()} of {wave.Count} down");
        foreach (var plane in wave.Where(a => a.InPlay).Take(Math.Max(0, half - Downed())).ToList())
        {
            Down(plane);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Opposition.ReserveReleased, $"half the first wave down ({Downed()} of {wave.Count}) releases the second");
        foreach (var plane in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert).ToList())
        {
            Down(plane);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } ending && ending.Met.Count == 2 && HudLines(captain).Contains("MISSION COMPLETED", StringComparison.Ordinal),
            $"every raider down wins the ground defence ({career.Ending}): {HudLines(captain)}");
    }

    // F52: the captain's selection on a defended dump, then Attack my target and Engage at will, sets no wingman on the site.
    private static void OrderOntoTheSite(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, List<CareerTarget> dumps)
    {
        // The frame's targeting pass, which a suite's session step does not reach.
        captain._Process(GameClock.FixedDt);
        bool selected = captain.Targeting.Selection?.Select(Site.KeyOf(dumps[0])) == true;
        captain.Seat.FlightOrdered?.Invoke(FlightOrder.AttackMyTarget);
        captain.Seat.FlightOrdered?.Invoke(FlightOrder.EngageAtWill);
        var wingmen = career.GangFlight.Wingmen;
        var pools = dumps.Select(d => (object?)d.Pool).ToHashSet();
        string? held = null;
        for (float flown = 0f; flown < CareerTunes.Default.Sortie.OrderDelaySeconds.AtZero + 0.5f; flown += GameClock.FixedDt)
        {
            StepLive(session);
            held ??= wingmen.FirstOrDefault(w => pools.Contains(w.Pilot?.Gunner?.Target)) is { } on
                ? FormattableString.Invariant($"{on.Name} on {TargetPool.TargetLabel(on.Pilot!.Gunner!.Target)} at {flown:0.0} s") : null;
        }

        ctx.Check(selected && wingmen.Count > 0 && held == null,
            $"the captain's selection on the defended {Site.KeyOf(dumps[0])} (selected {selected}) ordered and engaged sets none of {wingmen.Count} wingmen on a dump ({held ?? "none held"})");
    }

    // B19: one dump down flies on and releases nothing; the loss share passed loses it unpaid.
    private static void LoseTheSite(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var dumps = CheckSite(ctx, session, career, captain);
        if (dumps.Count == 0 || session.WorldRuntime is not { } world)
        {
            return;
        }

        int lostAt = Enumerable.Range(1, dumps.Count).First(n => CareerSorties.SiteLost(dumps.Count, n, CareerTunes.Default));
        foreach (var dump in dumps.Take(lostAt - 1))
        {
            Destroy(world, dump);
        }

        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending == null && !career.Opposition.ReserveReleased && HudLines(captain).Contains("THE SITE LOSES A BUILDING", StringComparison.Ordinal),
            $"{lostAt - 1} of {dumps.Count} dumps down fly on with the reserve held ({career.Ending}): {HudLines(captain)}");
        Destroy(world, dumps[lostAt - 1]);
        career.Step(GameClock.FixedDt);
        ctx.Check(career.Ending is { PrimaryMet: false, CaptainDown: false, Quit: false } && HudLines(captain).Contains("THE SITE IS LOST", StringComparison.Ordinal),
            $"{lostAt} of {dumps.Count} dumps down lose the ground defence unpaid ({career.Ending}): {HudLines(captain)}");
    }

    private static void PhotographSite(TestContext ctx, GameSession session, CareerDirector career, Vector3 site)
    {
        var raider = career.Opposition.Enemies.First(e => e.Flight.Wave == EnemyWave.Initial).Aircraft;
        raider.WarpTo(site + new Vector3(90f, 45f, 40f), MissionGenerator.HeadingTo(site + new Vector3(90f, 45f, 40f), site), 40f);
        var eye = Transform3D.Identity.Translated(site + new Vector3(260f, 110f, 210f)).LookingAt(site + new Vector3(40f, 15f, 0f), Vector3.Up);
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-ground-defence");
        System.IO.Directory.CreateDirectory(dir);
        if (Photograph(ctx, session, eye, 55f) is { } shot)
        {
            string png = System.IO.Path.Combine(dir, "site.png");
            shot.SavePng(png);
            ctx.Note($"the client's site, {career.Site.Targets.Count} copies, and a raider on it: {png}");
        }
        else
        {
            ctx.Note($"the site shot: no image, the process draws nothing");
        }
    }

    // B12: the target on the enemy team flying its net, the gang's Pandora on the player's beside it.
    private static void AssaultTheZeppelin(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var mission = career.Mission;
        ctx.Check(career.Assault && mission.Zeppelin != null && session.ZeppelinHulls?.NodeAt(0) == SiteCatalogue.PandoraNode,
            $"seed {AssaultSeed} is a {mission.Job} near the mooring: the gang's {session.ZeppelinHulls?.NodeAt(0)} flies beside the target");
        if (mission.EnemyZeppelin is not { } site || career.EnemyHull is not { } def || session.ZeppelinHulls is not { } hulls
            || session.WorldRuntime is not { } world || hulls.BroadsideOf(def.Node) is not { } broadside)
        {
            ctx.Check(false, $"the assault's hull is built with its broadside ({mission.EnemyZeppelin?.Node}, record read {career.EnemyHull != null}, runtime {session.ZeppelinHulls != null})");
            return;
        }

        int index = hulls.LiveCount - 1;
        var host = world.FindNodes(def.Node).First();
        ctx.Check(hulls.NodeAt(index) == def.Node && site.Node == SiteCatalogue.ClientFallbackNode && site.Mission == CareerDirector.HostMission && host.IsVisibleInTree(),
            $"the target {hulls.NodeAt(index)} from {site.Mission} is hull {index} of {hulls.LiveCount}, shown (so its colliders stand) {host.IsVisibleInTree()}");
        var parts = new List<HullPart>();
        hulls.CollectHullParts(index, parts);
        var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var guns = parts.Select(p => p.Source).OfType<TurretController>().ToList();
        ctx.Check(pools.Count > 0 && pools.All(p => p.Team == InstantActionRuntime.EnemyTeam && p.Status == DestructibleRegistry.State.Healthy && p.Health > 0f)
                && guns.All(g => g.Team == InstantActionRuntime.EnemyTeam && g.Activated),
            $"its {pools.Count} damage pools are live and its {guns.Count} guns awake, all on the enemy team {InstantActionRuntime.EnemyTeam}");

        // The gang's block stays on its own hull; the captain's rounds reach the target.
        FriendlyFire(ctx, session, captain);
        var weapons = WeaponDefs.Load(ctx.Zrdr, null).All;
        var torpedo = weapons.First(w => w.DamagesZeppelin && w.HealthDamage is > 0f);
        var gun = weapons.First(w => w.IsGun && !w.DamagesZeppelin && w.HealthDamage is > 0f);
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var gate = session.Projectiles!.WorldDamageGate!;
        ctx.Check(bags.Count > 0 && pools.All(p => gate(p.DamageNode, torpedo, captain.Team)) && pools.Except(bags).All(p => gate(p.DamageNode, gun, captain.Team)),
            $"the captain's {torpedo.Id} passes on all {pools.Count} of the target's pools, its {gun.Id} on the {pools.Count - bags.Count} that are no gasbag");

        float range = def.CannonFireRange ?? 0f;
        bool near = career.GangFlight.Gang.Any(g => g.Aircraft.InPlay && g.Aircraft.WorldPosition.DistanceTo(host.GlobalPosition) <= range);
        ctx.Check(def.Targets.SequenceEqual(new[] { "player" }) && hulls.BroadsideSparesAircraft && broadside.CannonsEngaged == near,
            $"its broadside aims at [{string.Join(",", def.Targets)}], engaged {broadside.CannonsEngaged} with the nearest gang plane {career.GangFlight.Gang.Min(g => g.Aircraft.WorldPosition.DistanceTo(host.GlobalPosition)):0} m off (range {range:0} m)");

        FlyLive(session, 3f);
        float moved = hulls.HullPositionAt(index)!.Value.DistanceTo(site.Position);
        ctx.Check(moved > 1f && hulls.MotionFor(def.Node)?.Follower.Net.Name == site.Net,
            $"three seconds in, the target has flown {moved:0.0} m along its {hulls.MotionFor(def.Node)?.Follower.Net.Name} route");

        var plane = career.GangFlight.Gang.Select(g => g.Aircraft).Last();
        plane.WarpTo(host.GlobalPosition + new Vector3(range * 0.5f, 0f, 0f), 0f, 40f);
        StepLive(session);
        ctx.Check(broadside.CannonsEngaged, $"{plane.Name} within {range * 0.5f:0} m engages the broadside on [{string.Join(",", def.Targets)}]");
        ctx.Check(HudLines(captain).Contains(CareerDirector.RadioName(career.Mission.EnemyZeppelinName) + " OPENS ITS GUN PORTS", StringComparison.Ordinal),
            $"the radio names '{career.Mission.EnemyZeppelinName}' as it opens its gun ports: {HudLines(captain)}");
        for (int i = 0; i < 60 * 8; i++)
        {
            var beam = ZeppelinBroadside.SideNormal(hulls.MotionFor(def.Node)!.YawRad, hulls.MotionFor(def.Node)!.PitchRad, BroadsideSide.Right, broadside.RightSign);
            captain.WarpTo(host.GlobalPosition + (beam * range * 0.5f), 0f, 40f);
            StepLive(session);
        }

        ctx.Check(broadside.Cannons.Any(c => c.State == ZeppelinCannonState.Ready) && hulls.BroadsideShotsOf(def.Node) == 0,
            $"its guns run out to be shot at ({broadside.Cannons.Count(c => c.State == ZeppelinCannonState.Ready)} of {broadside.Cannons.Count}) and fire {hulls.BroadsideShotsOf(def.Node)} round(s) at a plane abeam");
        PhotographTarget(ctx, session, host, plane);
        PrizeMarked(ctx, career, captain, host);

        foreach (var cannon in parts.Where(p => p.Kind == HullPartKind.Cannon).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            world.DamageAt(cannon.Anchor, cannon.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.CannonsDown(def.Node); i++)
        {
            StepLive(session);
        }

        StepLive(session);
        ctx.Check(hulls.CannonsDown(def.Node) && career.Ending == null,
            $"every cannon down meets the secondary and the sortie flies on (cannons down {hulls.CannonsDown(def.Node)}, {career.Ending})");

        // #433: its whole escort down does not strike it while its engines run.
        var downed = new HashSet<FlightController>();
        for (int i = 0; i < 60 && downed.Count < career.Opposition.Enemies.Count; i++)
        {
            foreach (var escort in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert && downed.Add(a)).ToList())
            {
                escort.DebugForceCrash(captain.PlayerIndex);
            }

            StepLive(session);
        }

        FlyLive(session, 0.5f);
        ctx.Check(downed.Count == career.Opposition.Enemies.Count && !hulls.IsSurrendered(def.Node) && career.Ending == null,
            $"its escort of {downed.Count} of {career.Opposition.Enemies.Count} down holds its colours with its engines running (struck {hulls.IsSurrendered(def.Node)}, {career.Ending})");
        foreach (var engine in parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            world.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        // B13: dead engines strike its colours instead of winning.
        FlyLive(session, 1f);
        ctx.Check(hulls.EnginesDead(def.Node) && hulls.IsSurrendered(def.Node) && career.Ending == null && HudLines(captain).Contains("BOARD UNDER"),
            $"every engine dead strikes the target's colours and the sortie flies on ({hulls.MotionFor(def.Node)?.AliveEngines} engine(s) live, {career.Ending}): {HudLines(captain)}");

        // With every engine dead a hull keeps a fifth of its class's acceleration to slow with.
        FlyLive(session, (def.MaxSpeed - career.Tunes.Sortie.HullDriftSpeed) / (0.2f * def.MaxAccel));
        var struck = hulls.HullPositionAt(index)!.Value;
        FlyLive(session, 1f);
        float drifted = hulls.HullPositionAt(index)!.Value.DistanceTo(struck);
        ctx.Check(Mathf.Abs(drifted - career.Tunes.Sortie.HullDriftSpeed) < 0.2f && !broadside.CannonsEngaged && guns.All(g => !g.Activated),
            $"the surrendered hull drifts on along its route (moved {drifted:0.00} m in 1 s), its broadside disengaged and its {guns.Count} guns off");
        ctx.Check(pools.All(p => !gate(p.DamageNode, torpedo, captain.Team) && !gate(p.DamageNode, gun, captain.Team)),
            $"the captain's {torpedo.Id} and {gun.Id} are refused on all {pools.Count} of the surrendered hull's pools");
        foreach (var bag in bags)
        {
            world.DamageAt(bag.Anchor, bag.MaxHealth * 10f, captain.PlayerIndex);
        }

        FlyLive(session, 0.5f);
        ctx.Check(!hulls.IsDead(def.Node) && career.Ending == null, $"a kill forced on its gas bags past the gate does not burst the held hull ({hulls.SurvivorsOf(def.Node)} survivors)");
    }

    // #433: the assault struck as a player strikes it, escort down and half its engines dead. It stays whole, every gas
    // bag up and drawn. Having no crane, it docks at its cargo bay, where the captain boards it from astern.
    private static void BoardAtTheBay(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (career.EnemyHull is not { } def || session.ZeppelinHulls is not { } hulls || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"the assault's hull is built ({career.Mission.EnemyZeppelin?.Node})");
            return;
        }

        ctx.Check(def.Node == SiteCatalogue.ClientFallbackNode, $"seed {BayAssaultSeed}'s target is IA1's own {SiteCatalogue.ClientFallbackNode} ({def.Node})");
        int index = hulls.LiveCount - 1;
        var host = world.FindNodes(def.Node).First();
        var parts = new List<HullPart>();
        hulls.CollectHullParts(index, parts);
        var bags = parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var engines = parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var tunes = CareerTunes.Default;

        // Alive, every gas bag healthy and none drawing its destroyed part: the skin the user sees.
        string Whole() => Log.Format($"dead {hulls.IsDead(def.Node)}, {hulls.SurvivorsOf(def.Node)} of {def.Healthy.Count} gas bags surviving, {bags.Count(b => b.Status == DestructibleRegistry.State.Healthy)} of {bags.Count} pools healthy, {bags.Sum(b => world.FindNodes("destroyed", b.Anchor).Count(n => n.IsVisibleInTree()))} destroyed part(s) shown on them");
        bool IsWhole() => !hulls.IsDead(def.Node) && hulls.SurvivorsOf(def.Node) == def.Healthy.Count && bags.Count > 0
            && bags.All(b => b.Status == DestructibleRegistry.State.Healthy && b.Anchor.IsVisibleInTree() && !world.FindNodes("destroyed", b.Anchor).Any(n => n.IsVisibleInTree()));

        var downed = new HashSet<FlightController>();
        for (int i = 0; i < 60 && downed.Count < career.Opposition.Enemies.Count; i++)
        {
            foreach (var escort in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert && downed.Add(a)).ToList())
            {
                escort.DebugForceCrash(captain.PlayerIndex);
            }

            StepLive(session);
        }

        int half = (int)Math.Ceiling(engines.Count * tunes.Sortie.SurrenderEngineShare);
        foreach (var engine in engines.Take(half))
        {
            world.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        FlyLive(session, 1f);
        ctx.Check(hulls.IsSurrendered(def.Node) && !hulls.EnginesDead(def.Node) && career.Ending == null && IsWhole(),
            $"its escort of {downed.Count} down and {half} of its {engines.Count} engines dead strike its colours with the hull whole (struck {hulls.IsSurrendered(def.Node)}, {Whole()})");

        // multiplayer1zep has no crane, so it docks at its cargo bay, marked for the captain once it strikes.
        var bay = career.Site.DockNode;
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        ctx.Check(bay != null && bay.Name == SiteCatalogue.CargoBayNode && career.Site.HookPointNode == null
                && feed.Any(c => c.Source is ObjectiveSite { Node: Site.BoardingSite } s && s.Position.DistanceTo(bay.GlobalPosition) < 1f && c.Team == AimAssist.PlayerTeam)
                && !feed.Any(c => c.Source is ObjectiveSite { Node: var n } && n == def.Node),
            $"the struck hull docks at its {bay?.Name}, marked for the captain in place of the hull ({string.Join(", ", feed.Select(c => (c.Source as ObjectiveSite)?.Node))})");
        if (bay == null)
        {
            return;
        }

        // Still in the launch's film this early: skipped, as a key press does, so the captain flies.
        PastTheLaunch(session);
        WarpOnApproach(captain, career.Site.ApproachFrame!.Value, headOn: true);
        StepLive(session);
        ctx.Check(career.Ending == null, $"#431: head-on under the cargo bay boards nothing ({career.Ending})");
        WarpOnApproach(captain, career.Site.ApproachFrame!.Value);
        StepLive(session);
        var off = career.Site.ApproachFrame!.Value.AffineInverse() * captain.WorldPosition;
        if (career.Ending is not { PrimaryMet: true, CaptainDown: false } ending)
        {
            ctx.Check(false, $"the captain caught up from astern under the cargo bay boards the surrendered hull and wins the assault ({career.Ending}; captain at ({off.X:0},{off.Y:0},{off.Z:0}) in the dock's frame, at {captain.WorldVelocity.Length():0} m/s, in play {captain.InPlay}, held {captain.Held})");
            return;
        }

        ctx.Check(IsWhole() && captain.InPlay && off.Length() < 40f,
            $"the boarded hull is alive and drawn whole, the captain at its bay ({off.X:0},{off.Y:0},{off.Z:0}) m in the dock's frame ({Whole()})");

        // The boarding at the cargo bay, for the user's eye: close abeam of the bay, and the whole hull from below.
        var side = host.GlobalTransform.Basis.X.Normalized();
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-zeppelin-assault");
        System.IO.Directory.CreateDirectory(dir);
        foreach (var (name, eye, look, fov) in new[]
        {
            ("boarding-at-bay", bay.GlobalPosition + (side * 110f) + (Vector3.Down * 30f), captain.WorldPosition, 50f),
            ("boarding-whole-hull", host.GlobalPosition + (side * 520f) + (Vector3.Down * 120f), host.GlobalPosition + (Vector3.Down * 40f), 55f),
        })
        {
            if (Photograph(ctx, session, Transform3D.Identity.Translated(eye).LookingAt(look, Vector3.Up), fov) is { } shot)
            {
                string png = System.IO.Path.Combine(dir, name + ".png");
                shot.SavePng(png);
                ctx.Note($"the captain boarding the struck, whole {def.Node} at its cargo bay: {png}");
            }
        }

        var prize = ending.Result.Prizes.SingleOrDefault();
        ctx.Check(prize is { Kind: PrizeKind.Zeppelin, Name: not null } && prize.Node == def.Node && prize.Name == career.Mission.EnemyZeppelinName && prize.Captives == tunes.Sortie.PrizeZeppelinCaptives
                && ending.Result.Crates.Values.Sum() == tunes.Sortie.PrizeZeppelinCrates,
            $"the captain under the cargo bay boards it: the primary met, the result carries {prize} and {string.Join(", ", ending.Result.Crates)}");

        var starters = Enumerable.Range(0, ending.Result.Planes.Max(p => p.Plane) + 1)
            .Select(i => new CustomPlaneDef { Name = "Prize Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("Prize Gang", 7, starters, tunes.Paid());
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var outcome = state.CompleteSortie(ending.Result);
        ctx.Check(outcome.Fee > 0 && state.Spoils.ZeppelinPrizes.SingleOrDefault()?.Node == def.Node && state.Spoils.CrateCount == tunes.Sortie.PrizeZeppelinCrates
                && outcome.Captives is { Held.Count: > 0 } captives && captives.Held[0].Rank == CaptiveRank.Pilot,
            $"the career is paid {outcome.Fee} and holds the prize {state.Spoils.ZeppelinPrizes.SingleOrDefault()?.Node}, {state.Spoils.CrateCount} crate(s) and {outcome.Captives?.Held.Count} captive(s), its captain first");
    }

    // A class flown as the assault's target, struck as a player strikes it, boards on its hook's crane and is taken as the prize.
    // Its hangar bays launch nothing: no generator runs at the hull.
    private static void BoardTheClass(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (career.EnemyHull is not { } def || session.ZeppelinHulls is not { } hulls || session.WorldRuntime?.FindNodes(def.Node).FirstOrDefault() is not { } host
            || !ZeppelinCatalogue.Shipped.Classes.TryGetValue(def.Node, out var cls))
        {
            ctx.Check(false, $"seed {career.Contract.Seed}'s assault flies a zeppelin class ({career.EnemyHull?.Node})");
            return;
        }

        ctx.Check(session.Generators?.ReserveOf(def.Node) == null, $"{def.Node}'s {cls.Hangars} hangar bay(s) launch nothing in a career job: no generator runs at the hull");
        var parts = new List<HullPart>();
        hulls.CollectHullParts(hulls.LiveCount - 1, parts);
        var engines = parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var downed = DownTheEscort(session, career, captain);
        foreach (var engine in engines.Take((int)Math.Ceiling(engines.Count * CareerTunes.Default.Sortie.SurrenderEngineShare)))
        {
            session.WorldRuntime!.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        ctx.Check(hulls.IsSurrendered(def.Node) && career.Ending == null, $"{def.Node}'s escort of {downed.Count} down and half its {engines.Count} engines dead strike its colours ({career.Ending})");
        PastTheLaunch(session);
        if (CraneSwingsOut(ctx, session, career, captain, host) == null)
        {
            return;
        }

        // Boarding a prize meets the assault's primary at once, so the sortie ends on the hook.
        WarpOnApproach(captain, career.Site.ApproachFrame!.Value);
        for (float t = 0f; t < HookupSeconds && career.Ending == null; t += GameClock.FixedDt)
        {
            StepLive(session);
        }

        ctx.Check(career.Site.HookPointNode != null && career.Ending is { PrimaryMet: true } ending && ending.Result.Prizes.SingleOrDefault() is { Kind: PrizeKind.Zeppelin } prize && prize.Node == def.Node,
            $"caught up from astern on its {career.Site.Hook?.Kind} crane's approach the captain boards {def.Node}, taken as the prize, and wins the assault ({career.Ending})");
    }

    // #431: Boarding.Approach is C4's own crane docking row, resolved from its landings.zrd and gamez. The side crane's
    // approach hangs it where cg_manual_hook stands over the hook point on zcrane_hook.
    private static void ApproachIsC4s(TestContext ctx)
    {
        const string docking = "C4";
        var c4 = ctx.ChapterGamez(docking);
        ctx.RequireData(c4, $"{docking}'s world");
        var gamez = c4!;
        var ours = Boarding.Approach;
        var row = LandingApproaches.Resolve(ctx.ChapterZrdr(docking), gamez, anim => anim == ours.Anim).SingleOrDefault(r => r.Node == ours.Node);
        var node = gamez.FindByName(ours.Node);
        var hook = node == null ? null : gamez.ParentOf(node) is { } crane ? gamez.ChildrenOf(crane).FirstOrDefault(n => n.Name == "hookpoint") : null;
        var offset = (node?.Local?.Origin ?? Vector3.Zero) - (hook?.Local?.Origin ?? Vector3.Zero);
        ctx.Check(row != null && row.Shape == ours.Shape && Mathf.IsEqualApprox(row.AngleRad, ours.AngleRad)
                && Mathf.IsEqualApprox(row.MinSpeedMps, ours.MinSpeedMps) && Mathf.IsEqualApprox(row.MaxSpeedMps, ours.MaxSpeedMps)
                && row.Apex.IsEqualApprox(ours.Apex) && row.BaseCentre.IsEqualApprox(ours.BaseCentre) && row.Axis.IsEqualApprox(ours.Axis)
                && row.HalfNormal.IsEqualApprox(ours.HalfNormal) && Mathf.IsEqualApprox(row.Radius, ours.Radius)
                && hook != null && offset.DistanceTo(ZeppelinCatalogue.Shipped.Rules.Hooks["side"].Offset) < 0.01f,
            $"the boarding approach is {docking}'s {ours.Anim} row on {ours.Node}: {row?.Shape} apex {row?.Apex} base {row?.BaseCentre} radius {row?.Radius:0.#} angle {Mathf.RadToDeg(row?.AngleRad ?? 0f):0} deg speed {row?.MinSpeedMps:0.#}..{row?.MaxSpeedMps:0.#} m/s, {offset} over the hook point");
    }

    // The prize marked for the captain before it strikes, an objective on the enemy team, by its ship's name. A prize with
    // no engine that can die carries no action.
    private static void PrizeMarked(TestContext ctx, CareerDirector career, FlightController captain, Node3D hull, bool engineGoal = true)
    {
        string node = career.EnemyHull!.Node;
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        var mark = feed.FirstOrDefault(c => c.Source is ObjectiveSite s && s.Node == node);
        var messages = ctx.Data.Messages;
        string? action = engineGoal ? messages.Get("MSG_OBJ_DISABLEENG") : null;
        string? name = career.Mission.EnemyZeppelinName;
        ctx.Check(ShipNames.Shipped.PoolOf(career.Contract.TargetFaction).Contains(name) && CareerBriefing.Lines(career.Mission)[0].Contains("the " + name, StringComparison.Ordinal),
            $"the prize sails for {career.Contract.TargetFaction ?? "no faction"} as '{name}', and the briefing names it");
        ctx.Check(mark.Source is ObjectiveSite { Objective: true, Side: { } side } site && mark.Live && mark.Team == InstantActionRuntime.EnemyTeam
                && side.Name == name && site.CategoryFor(captain.Team) == action
                && site.Position.DistanceTo(hull.GlobalPosition) < 150f,
            $"the prize {node} is marked for the captain as '{name}' / '{action}' (marked {(mark.Source is ObjectiveSite m ? Log.Format($"'{m.Side?.Name}' / '{m.CategoryFor(captain.Team)}' {m.Position.DistanceTo(hull.GlobalPosition):0} m off the hull, live {mark.Live}, team {mark.Team}") : "nowhere")})");
    }

    // Every escort crashed, the reserve too as it takes off when the first wave falls. Answers the planes downed.
    private static HashSet<FlightController> DownTheEscort(GameSession session, CareerDirector career, FlightController captain)
    {
        var downed = new HashSet<FlightController>();
        for (int i = 0; i < 60 && downed.Count < career.Opposition.Enemies.Count; i++)
        {
            foreach (var escort in career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay && !a.Inert && downed.Add(a)).ToList())
            {
                escort.DebugForceCrash(captain.PlayerIndex);
            }

            StepLive(session);
        }

        return downed;
    }

    // One world's raid transport: the briefing's engine goal matches the built hull's pooled engines. With strike set, a hull
    // pooling none strikes on its escort alone; one with pooled engines holds until half of them die too.
    private static void RaidEngines(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, bool strike)
    {
        string chapter = session.Spec.World.Chapter;
        if (!career.CargoRaid || career.EnemyHull is not { } def || session.ZeppelinHulls is not { } hulls || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"{chapter}'s sortie is a cargo raid with its transport built ({career.Mission.Job}, record read {career.EnemyHull != null})");
            return;
        }

        int? pooled = hulls.PooledEngines(def.Node);
        const bool goal = true;
        ctx.Note($"{chapter}'s raid transport {def.Node}: {pooled} of {def.Engines.Count} record engines pooled");
        ctx.Check(pooled is { } n && (n > 0) == goal && career.Site.PrizeEngines == n,
            $"{chapter}'s {def.Node}: {pooled} of its {def.Engines.Count} record engines pooled (the site counts {career.Site.PrizeEngines}), briefed {(goal ? "with" : "without")} the engine goal");
        if (!strike || pooled is not { } count)
        {
            return;
        }

        int index = Enumerable.Range(0, hulls.LiveCount).First(i => hulls.NodeAt(i) == def.Node);
        var parts = new List<HullPart>();
        hulls.CollectHullParts(index, parts);
        var engines = parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        var downed = DownTheEscort(session, career, captain);
        FlyLive(session, 0.5f);
        if (count == 0)
        {
            ctx.Check(hulls.IsSurrendered(def.Node), $"{chapter}'s {def.Node}, pooling no engine, strikes on its escort of {downed.Count} down alone (struck {hulls.IsSurrendered(def.Node)})");
            return;
        }

        bool held = !hulls.IsSurrendered(def.Node);
        int half = (int)Math.Ceiling(count * CareerTunes.Default.Sortie.SurrenderEngineShare);
        foreach (var engine in engines.Take(half))
        {
            world.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        ctx.Check(held && downed.Count == career.Opposition.Enemies.Count && engines.Count == pooled && hulls.IsSurrendered(def.Node),
            $"{chapter}'s {def.Node}: its escort of {downed.Count} of {career.Opposition.Enemies.Count} down alone {(held ? "holds" : "strikes")} its colours, and {half} of its {engines.Count} live engine pool(s) dead with it {(hulls.IsSurrendered(def.Node) ? "strike" : "hold")} them");
    }

    // The raid's briefing as the page and the log show it, written before the world was built.
    private static void RaidBriefed(TestContext ctx, CareerDirector career, string node, bool engineGoal)
    {
        string first = CareerBriefing.Lines(career.Mission)[0];
        ctx.Check(first.Contains("Kill its engines", StringComparison.Ordinal) == engineGoal && first.Contains("board it from astern", StringComparison.Ordinal)
                && (engineGoal || !first.Contains("engine", StringComparison.OrdinalIgnoreCase)),
            $"{node}, {career.Site.PrizeEngines} engine(s) that can die, is briefed {(engineGoal ? "with" : "without")} the engine kill: {first}");
    }

    // #431: the captain on the crane docking's approach under the prize's dock, 8 m under it and astern, nose with the hull's or against it.
    private static void WarpOnApproach(FlightController captain, Transform3D frame, bool headOn = false)
    {
        var nose = frame.Basis.Z * (headOn ? 1f : -1f);
        captain.WarpTo(frame * new Vector3(0f, -8f, 20f), Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), 60f);
    }

    // B11: the transport woken on the enemy team flying its route, its escort about it. The engines'
    // death strikes it and a boarding takes its cargo, never the hull.
    private static void RaidTheTransport(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (RaidHull(ctx, session, career) is not { } raid)
        {
            return;
        }

        var (site, def, hulls, world, index, host, parts) = raid;
        var tunes = CareerTunes.Default;
        ctx.Check((site.Node, site.Mission) == ("cargozep1", "M01"), $"seed {RaidSeed}'s transport is M01's cargozep1 ({site.Node} from {site.Mission})");
        var escort = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        FlyLive(session, 3f);
        float moved = hulls.HullPositionAt(index)!.Value.DistanceTo(site.Position);
        ctx.Check(moved > 1f && hulls.MotionFor(def.Node)?.Follower.Net.Name == site.Net,
            $"three seconds in, the transport has flown {moved:0.0} m along its {hulls.MotionFor(def.Node)?.Follower.Net.Name} route");
        PhotographTarget(ctx, session, host, escort[0], "career-cargo-raid");
        PrizeMarked(ctx, career, captain, host);
        RaidBriefed(ctx, career, def.Node, engineGoal: true);

        foreach (var engine in parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            world.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        ctx.Check(hulls.IsSurrendered(def.Node) && career.Ending == null && HudLines(captain).Contains("BOARD UNDER"),
            $"every engine dead strikes the transport's colours and the raid flies on ({career.Ending}): {HudLines(captain)}");

        // The boarding point is the side crane's hook, marked for the captain on the player's team.
        var hook = career.Site.HookPointNode;
        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        var mark = feed.FirstOrDefault(c => c.Source is ObjectiveSite { Node: Site.BoardingSite });
        float abeam = hook == null ? 0f : new Vector2(hook.GlobalPosition.X - host.GlobalPosition.X, hook.GlobalPosition.Z - host.GlobalPosition.Z).Length();
        ctx.Check(hook != null && abeam > 50f && mark.Source is ObjectiveSite marked && marked.Position.DistanceTo(hook.GlobalPosition) < 1f && mark.Team == AimAssist.PlayerTeam,
            $"the boarding point is the crane's {hook?.Name} {abeam:0} m off the hull's centreline, marked {(mark.Source is ObjectiveSite s ? Log.Format($"{s.Position.DistanceTo(hook!.GlobalPosition):0.0} m off it") : "nowhere")}");

        // #432: C4/M03's own labels for its cargo crane, "Cargo Crane" to "Dock", never "Fly Through".
        var messages = ctx.Data.Messages;
        ctx.Check(mark.Source is ObjectiveSite { Side: { } side } labelled && side.Name == messages.Get("MSG_TRGT_CARGO_CRANE")
                && labelled.CategoryFor(captain.Team) == messages.Get("MSG_OBJ_DOCK") && labelled.CategoryIdFor(captain.Team) == CategoryId.Other,
            $"the boarding marker reads the campaign's '{messages.Get("MSG_TRGT_CARGO_CRANE")}' / '{messages.Get("MSG_OBJ_DOCK")}' (reads '{(mark.Source as ObjectiveSite)?.Side?.Name}' / '{(mark.Source as ObjectiveSite)?.CategoryFor(captain.Team)}')");

        // Still in the launch's film this early: skipped, as a key press does, so the captain flies.
        PastTheLaunch(session);
        var frame = career.Site.ApproachFrame!.Value;
        captain.WarpTo(host.GlobalPosition + new Vector3(5f, -72f, 5f), Mathf.RadToDeg(Mathf.Atan2(frame.Basis.Z.X, frame.Basis.Z.Z)), 40f);
        StepLive(session);
        ctx.Check(career.Ending == null && !career.Site.OnTheDock, $"under the hull's centre, away from the crane, boards nothing ({career.Ending})");
        // #431: C4's crane approach opens astern, so a head-on pass under the hook boards nothing.
        WarpOnApproach(captain, frame, headOn: true);
        StepLive(session);
        ctx.Check(career.Ending == null && !career.Site.OnTheDock, $"head-on under the crane's hook boards nothing ({career.Ending})");
        WarpOnApproach(captain, frame);
        StepLive(session);
        ctx.Check(career.Site.OnTheDock && captain.Held && career.Ending == null,
            $"caught up from astern under the crane's hook the captain is hooked on and C4/M03's docking film plays (held {captain.Held}, ending {career.Ending})");
        float reach = DockingFilmed(ctx, session, captain, host, "docking-film");
        float film = 0f;
        for (; film < HookupSeconds && career.Ending == null; film += GameClock.FixedDt)
        {
            StepLive(session);
        }

        ctx.Check(film > 5f && !captain.Held && captain.InPlay && captain.WorldVelocity.Length() > 20f,
            $"the crane lets the captain go after {film:0.0} s of film, flying at {captain.WorldVelocity.Length():0} m/s");
        DockingEnded(ctx, session, captain, reach);
        if (career.Ending is not { PrimaryMet: true, CaptainDown: false } ending)
        {
            ctx.Check(false, $"the captain boarded on the surrendered transport's crane wins the raid ({career.Ending})");
            return;
        }

        var prize = ending.Result.Prizes.SingleOrDefault();
        var crates = Boarding.RaidCargo(career.Contract.Seed, career.Contract.Threat, tunes);
        ctx.Check(prize is { Kind: PrizeKind.Transport } && prize.Node == def.Node && prize.Captives == tunes.Sortie.PrizeZeppelinCaptives
                && ending.Result.Crates.OrderBy(c => c.Key).SequenceEqual(crates.OrderBy(c => c.Key)) && crates.Values.Sum() > tunes.Sortie.PrizeZeppelinCrates,
            $"the boarding meets the primary: the result carries {prize} and {string.Join(", ", ending.Result.Crates)}");

        var starters = Enumerable.Range(0, ending.Result.Planes.Max(p => p.Plane) + 1)
            .Select(i => new CustomPlaneDef { Name = "Raid Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("Raid Gang", 7, starters, tunes.Paid());
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var outcome = state.CompleteSortie(ending.Result);
        int taken = crates.Values.Sum();
        ctx.Check(outcome.Fee > 0 && state.Spoils.ZeppelinPrizes.Count == 0 && state.Spoils.CrateCount == Math.Min(taken, state.Zeppelin.CargoHoldCap)
                && outcome.Prizes is { } stowed && stowed.Stowed.Values.Sum() + stowed.SoldAtOnce.Values.Sum() == taken
                && outcome.Captives is { Held.Count: > 0 },
            $"the career is paid {outcome.Fee}, keeps no zeppelin ({state.Spoils.ZeppelinPrizes.Count}), holds {state.Spoils.CrateCount} of {taken} crate(s) (hold {state.Zeppelin.CargoHoldCap}, the rest sold at once) and {outcome.Captives?.Held.Count} captive(s)");
    }

    // full-board B11 and decision 12: the transport brought down on its gas bags takes nothing, and the raid ends unmet.
    private static void DestroyTheTransport(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (RaidHull(ctx, session, career) is not { } raid)
        {
            return;
        }

        var (_, def, hulls, world, _, _, parts) = raid;
        foreach (var bag in parts.Where(p => p.Kind == HullPartKind.Gasbag).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            world.DamageAt(bag.Anchor, bag.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && career.Ending == null; i++)
        {
            StepLive(session);
        }

        ctx.Check(hulls.IsDead(def.Node) && career.Ending is { PrimaryMet: false, CaptainDown: false } ending
                && ending.Result.Prizes.Count == 0 && ending.Result.Crates.Count == 0 && HudLines(captain).Contains(CareerDirector.RadioName(career.Mission.EnemyZeppelinName) + " FALLS, ITS CARGO LOST"),
            $"the transport down on its gas bags ends the raid unmet with nothing taken ({career.Ending}): {HudLines(captain)}");
    }

    // The raid's transport built on the enemy team: cargozep1 from M01, woken, shown, every pool live.
    private static (ZeppelinSite Site, ZeppelinDef Def, ZeppelinRuntime Hulls, AnimRuntime World, int Index, Node3D Host, List<HullPart> Parts)? RaidHull(
        TestContext ctx, GameSession session, CareerDirector career)
    {
        var mission = career.Mission;
        if (!career.CargoRaid || mission.EnemyZeppelin is not { } site || career.EnemyHull is not { } def || session.ZeppelinHulls is not { } hulls
            || session.WorldRuntime is not { } world)
        {
            ctx.Check(false, $"seed {RaidSeed} is a cargo raid with its transport built ({mission.Job}, {mission.EnemyZeppelin?.Node}, record read {career.EnemyHull != null}, runtime {session.ZeppelinHulls != null})");
            return null;
        }

        int index = hulls.LiveCount - 1;
        var host = world.FindNodes(def.Node).First();
        string chapter = session.Spec.World.Chapter;
        ctx.Check(hulls.NodeAt(index) == def.Node && !hulls.IsDormant(def.Node) && host.IsVisibleInTree(),
            $"{chapter}'s transport {hulls.NodeAt(index)} from {site.Mission} is hull {index} of {hulls.LiveCount}, woken {!hulls.IsDormant(def.Node)}, shown {host.IsVisibleInTree()}");
        var parts = new List<HullPart>();
        hulls.CollectHullParts(index, parts);
        var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        ctx.Check(pools.Count > 0 && pools.All(p => p.Team == InstantActionRuntime.EnemyTeam && p.Status == DestructibleRegistry.State.Healthy),
            $"its {pools.Count} damage pools are live on the enemy team {InstantActionRuntime.EnemyTeam}");
        var escort = career.Opposition.Enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).Select(e => e.Aircraft).ToList();
        float ring = CareerTunes.Default.DefenderRing + 50f;
        ctx.Check(escort.Count > 0 && escort.All(e => e.InPlay && e.Team == InstantActionRuntime.EnemyTeam && e.WorldPosition.DistanceTo(host.GlobalPosition) < ring),
            $"its escort of {escort.Count} flies on the enemy team within {ring:0} m of it ({string.Join(", ", escort.Select(e => $"{e.WorldPosition.DistanceTo(host.GlobalPosition):0} m"))})");
        return (site, def, hulls, world, index, host, parts);
    }

    // C2's transport, from M05, posed by M05's resets: no burnt panel or broken crane beside the healthy
    // ones. Its escort down strikes it, and the captain boards on its side crane through C4/M03's docking
    // film. Photographed for the user from abeam, below and on the crane.
    private static void PhotographTransport(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (RaidHull(ctx, session, career) is not { } raid)
        {
            return;
        }

        var (_, def, hulls, world, _, host, parts) = raid;
        var burnt = new[] { "burnpl1", "burnpr1", "gasbagleft", "gasbagright", "destroyed", "brokenzep" }
            .SelectMany(n => world.FindNodes(n, host)).Where(n => n.IsVisibleInTree()).Select(n => n.Name.ToString()).ToList();
        var whole = def.Gasbags.SelectMany(g => world.FindNodes(g.Node, host)).ToList();
        ctx.Check(burnt.Count == 0 && whole.Count == def.Gasbags.Count && whole.Count > 0 && whole.All(n => n.IsVisibleInTree()),
            $"{RaidWorld}'s {def.Node} stands whole: {whole.Count(n => n.IsVisibleInTree())} of {whole.Count} panel sets shown, burnt or broken parts shown: {(burnt.Count == 0 ? "none" : string.Join(", ", burnt))}");
        PrizeMarked(ctx, career, captain, host);
        RaidBriefed(ctx, career, def.Node, engineGoal: true);

        var at = host.GlobalPosition;
        var side = host.GlobalTransform.Basis.X.Normalized();
        bool decked = host.FindChild(Boarding.DeckPart, recursive: false, owned: false) is Node3D { Visible: true };
        string where = session.Spec.World.Chapter + (def.Node == CargoHull.Node ? string.Empty : "-" + def.Node) + (career.Site.Hook is { Crane: not null } fitted ? "-" + fitted.Kind : string.Empty)
            + (decked ? "-decked" : string.Empty);
        ctx.Check(!decked || career.Site.DeckPointNode == null, $"{where}: a rolled deck is decoration, the hull docks on its crane (deckpoint {career.Site.DeckPointNode?.Name ?? "none"})");
        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid", where);
        System.IO.Directory.CreateDirectory(dir);
        var images = new List<Image>();
        void Shoot(string name, Vector3 eye, Vector3 look)
        {
            if (Photograph(ctx, session, Transform3D.Identity.Translated(eye).LookingAt(look, Vector3.Up), 60f) is { } image)
            {
                image.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                images.Add(image);
            }
        }

        Shoot("transport-abeam", at + (side * 320f) + (Vector3.Up * 40f), at);
        Shoot("transport-other-side", at - (side * 320f) + (Vector3.Up * 40f), at);
        Shoot("transport-below", at + (side * 120f) + (Vector3.Down * 110f), at);
        if (career.Site.HookPointNode is { } crane)
        {
            // #431: the crane and its hook from close by, where the boarding cone's apex hangs.
            var tip = crane.GlobalPosition;
            Shoot("transport-hook", tip + (side * 25f) + (Vector3.Down * 12f) + (host.GlobalTransform.Basis.Z.Normalized() * 25f), tip);
        }

        var downed = DownTheEscort(session, career, captain);

        // #433: the escort down strikes it only once half its engines that can die are dead too. M05's cargozep2
        // pools none of its engines, so its escort alone strikes it.
        FlyLive(session, 0.5f);
        bool held = hulls.IsSurrendered(def.Node);
        var engines = parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        int half = (int)Math.Ceiling(engines.Count * CareerTunes.Default.Sortie.SurrenderEngineShare);
        foreach (var engine in engines.Take(half))
        {
            world.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        ctx.Check(held == (half == 0) && hulls.IsSurrendered(def.Node),
            $"its escort of {downed.Count} down {(held ? "strikes" : "holds")} {def.Node}'s colours, {half} of its {engines.Count} pooled engine(s) asked for (struck {hulls.IsSurrendered(def.Node)})");
        PastTheLaunch(session);
        if (career.Site.HookPointNode is not { } hook || !hulls.IsSurrendered(def.Node))
        {
            ctx.Check(false, $"the escort down strikes {def.Node}'s colours and it has a crane hook ({career.Site.HookPointNode?.Name ?? "none"})");
            return;
        }

        // A class's hull cuts the film's ride short under a camera of its own (Site.DockingRun).
        bool ours = ZeppelinCatalogue.Shipped.Classes.ContainsKey(def.Node);
        var stowed = ours ? CraneSwingsOut(ctx, session, career, captain, host) : null;
        if (ours && stowed == null)
        {
            return;
        }

        WarpOnApproach(captain, career.Site.ApproachFrame!.Value);
        StepLive(session);
        FlyLive(session, ours ? 0.5f : 4f);
        var on = hook.GlobalPosition;
        ctx.Check(career.Site.OnTheDock && captain.Held, $"the captain rides {def.Node}'s crane on the docking film (held {captain.Held})");
        // A long name splits the line over two of the stack's rows.
        ctx.Check(career.Mission.EnemyZeppelinName != null && HudLines(captain).Replace(" / ", " ", StringComparison.Ordinal).Contains(CareerDirector.RadioName(career.Mission.EnemyZeppelinName) + " IS BOARDED", StringComparison.Ordinal),
            $"the radio names the boarded '{career.Mission.EnemyZeppelinName}': {HudLines(captain)}");
        var others = career.Site.Hooks?.All.Where(h => h != career.Site.Hook && h.Animation != null).ToList() ?? new List<HullHook>();
        ctx.Check(others.All(h => !career.Site.Hooks!.Ready(h)), $"boarded, the hull's other {others.Count} crane(s) stow ([{string.Join(", ", others.Select(h => h.Kind))}])");

        var gaps = new List<(string Phase, float Gap, string Part)>();
        void Gap(string phase)
        {
            if (def.Node == CargoHull.Node && DeckGap(host, captain) is var (gap, part))
                gaps.Add((phase, gap, part));
        }

        Gap("hook-on");
        float reach = 0f;
        if (ours)
        {
            var before = captain.GlobalPosition - host.GlobalPosition;
            FlyLive(session, 2.5f);
            Gap("reel-in");
            var eye = session.SeatRigs[0].Camera;
            float moved = (captain.GlobalPosition - host.GlobalPosition).DistanceTo(before);
            bool seen = !eye.IsPositionBehind(captain.GlobalPosition) && eye.GlobalPosition.DistanceTo(captain.GlobalPosition) is > 15f and < 120f;
            ctx.Check(session.Cutscene is { Playing: true, Skippable: false } && captain.Inert && moved > 0.5f && seen,
                $"our hull's docking shot plays unskippable ({session.Cutscene?.Playing}), the plane moved {moved:0.0} m on the film's ride, in front of the camera ({seen}, {eye.GlobalPosition.DistanceTo(captain.GlobalPosition):0} m off)");
            if (Photograph(ctx, session, eye.GlobalTransform, eye.Fov) is { } frame)
            {
                string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid", where, "docking-film.png");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
                frame.SavePng(png);
                ctx.Note($"our hull's docking shot: {png}");
            }
        }
        else
        {
            reach = DockingFilmed(ctx, session, captain, host, System.IO.Path.Combine(where, "docking-film"));
        }

        Shoot("transport-docking", on + (side * 70f) + (Vector3.Down * 25f), on);
        Shoot("transport-docking-wide", at + (side * 260f) + (Vector3.Down * 60f), at);
        for (float t = 0f; t < HookupSeconds && career.Ending == null; t += GameClock.FixedDt)
        {
            StepLive(session);
            Gap(captain.Held ? "hanging" : "release");
        }

        Gap("release");

        ctx.Check(career.Ending is { PrimaryMet: true } && !captain.Held,
            $"the crane lets the captain go and the boarding wins the raid on {where} ({career.Ending})");
        if (gaps.Count > 0)
        {
            // Measured on every crane, the deck shown or not: a crane hangs the plane the same way on a decked hull.
            var least = gaps.GroupBy(g => g.Phase).Select(p => p.MinBy(g => g.Gap)).ToList();
            ctx.Check(least.All(g => g.Gap > 0f),
                $"{where}: the hanging captain clears the deck and its island, least gap by phase: {string.Join(", ", least.Select(g => Log.Format($"{g.Phase} {g.Gap:0.00} m to {g.Part}")))}");
        }
        var torpedo = WeaponDefs.Load(ctx.Zrdr, null).All.FirstOrDefault(w => w.DamagesZeppelin && w.HealthDamage is > 0f);
        var struck = session.WorldRuntime!.Destructibles.All.Where(i => host.IsAncestorOf(i.Anchor)).ToList();
        ctx.Check(torpedo != null && struck.Count > 0 && struck.All(p => session.Projectiles!.WorldDamageGate!(p.DamageNode, torpedo, captain.Team)),
            $"boarded, the hull's {struck.Count} pools take the captain's {torpedo?.Id} again");
        if (ours)
        {
            // The cut lets the plane fall clear from under the hook, with nothing of the hull on the way it flies.
            float off = captain.GlobalPosition.DistanceTo(hook.GlobalPosition), under = hook.GlobalPosition.Y - captain.GlobalPosition.Y;
            var ahead = captain.GlobalPosition + (captain.WorldVelocity.Normalized() * 150f);
            using var hit = host.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(captain.GlobalPosition, ahead, CollisionLayers.World));
            ctx.Check(off < 40f && under > 6f && hit.Count == 0,
                $"the cut lets the captain fall clear {under:0.0} m under the hook, {off:0.0} m from it, with a clear way ahead ({(hit.Count == 0 ? "clear" : host.GetPathTo(hit["collider"].As<Node>()))}, plane at {host.ToLocal(captain.GlobalPosition)}, hook at {host.ToLocal(hook.GlobalPosition)}, flying {host.GlobalBasis.Inverse() * captain.WorldVelocity})");
            FlyLive(session, 1f);
            ctx.Check(session.Cutscene is not { Playing: true }, $"after the cut the shot is over (playing {session.Cutscene?.Playing})");
            var logos = new[] { "logo_r", "logo_l" }.SelectMany(n => session.WorldRuntime.FindNodes(n, host)).ToList();
            ctx.Check(def.Node != CargoHull.Node || (logos.Count == 2 && logos.All(l => l.GetParent()?.GetParent()?.Name == "envelope2"
                    && l.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().All(m => m.Mesh.SurfaceGetMaterial(0) is ShaderMaterial { Shader.Code: var code } && code.Contains("csky_front", StringComparison.Ordinal)))),
                $"the cargo zeppelin's flank logos hang under the middle bag's canvas and burn on its front ({logos.Count} found)");
            foreach (var bag in def.Gasbags)
            {
                session.WorldRuntime.DamageAt(session.WorldRuntime.FindNodes(bag.Node, host)[0], bag.Hp * 10f, captain.PlayerIndex);
            }

            FlyLive(session, 1f);
            ctx.Check(session.ZeppelinHulls!.IsDead(def.Node), $"boarded and held, the hull still goes down with its gas bags burst (dead {session.ZeppelinHulls.IsDead(def.Node)})");

            // Let go, the crane swings back to where it stood stowed.
            var swung = career.Site.Hook!;
            for (float t = 0f; t < career.Site.Hooks!.LengthOf(swung) + 0.5f; t += GameClock.FixedDt)
                ModelAnimations.Of(host)?.Step(GameClock.FixedDt);
            var back = host.ToLocal(swung.Point.GlobalPosition);
            ctx.Check(!career.Site.Hooks.Ready(swung) && back.DistanceTo(stowed!.Value) < 0.5f,
                $"the {swung.Kind} crane stows again after the captain is let go, its hook point {back.DistanceTo(stowed!.Value):0.00} m from its stowed place");
        }
        else
        {
            DockingEnded(ctx, session, captain, reach);
        }

        if (images.Count > 0)
        {
            string montage = System.IO.Path.Combine(dir, "transport-montage.png");
            Grid(images, 1).SavePng(montage);
            ctx.Note($"{session.Spec.World.Chapter}'s transport {host.Name}: {montage}");
        }
    }

    // The cargo hull asked to land on its deck is boarded there in place of its crane. The captain comes down onto it
    // from astern and touches down under the remake's shot. Handed back over the deck, it has won the raid as at a crane.
    private static void BoardTheDeck(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (RaidHull(ctx, session, career) is not { } raid)
        {
            return;
        }

        var (_, def, hulls, world, _, host, parts) = raid;
        DownTheEscort(session, career, captain);
        foreach (var engine in parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>())
        {
            world.DamageAt(engine.Anchor, engine.MaxHealth * 10f, captain.PlayerIndex);
        }

        for (int i = 0; i < 30 && !hulls.IsSurrendered(def.Node); i++)
        {
            StepLive(session);
        }

        var deck = career.Site.DeckPointNode;
        ctx.Check(def.Node == CargoHull.Node && CargoHull.Fittings(DeckRaidSeed).Deck && hulls.IsSurrendered(def.Node) && deck != null
                && career.Site.HookPointNode == null && career.Site.Hooks == null && HudLines(captain).Contains("LAND ON ITS DECK"),
            $"seed {DeckRaidSeed}'s {def.Node} shows its deck, strikes and is boarded on its {deck?.Name ?? "no deckpoint"} in place of a crane (hook {career.Site.HookPointNode?.Name ?? "none"}): {HudLines(captain)}");
        if (deck == null)
        {
            return;
        }

        var feed = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(feed);
        var mark = feed.FirstOrDefault(c => c.Source is ObjectiveSite { Node: Site.BoardingSite });
        ctx.Check(mark.Source is ObjectiveSite marked && marked.Position.DistanceTo(deck.GlobalPosition) < 1f && marked.Side?.Name == Lines.Text("career_flight.landing_deck"),
            $"the boarding marker stands on the deckpoint and reads '{(mark.Source as ObjectiveSite)?.Side?.Name}'");

        PastTheLaunch(session);
        var frame = career.Site.ApproachFrame!.Value;
        void Over(bool headOn)
        {
            var nose = frame.Basis.Z * (headOn ? 1f : -1f);
            captain.WarpTo(frame * new Vector3(0f, 8f, 20f), Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), 60f);
        }

        Over(headOn: true);
        StepLive(session);
        ctx.Check(career.Ending == null && !career.Site.OnTheDock, $"head-on over the deck boards nothing ({career.Ending})");
        Over(headOn: false);
        StepLive(session);
        ctx.Check(career.Site.OnTheDock && captain.Held && career.Ending == null && HudLines(captain).Contains("TOUCH DOWN"),
            $"coming down onto the deck from astern boards it (held {captain.Held}, ending {career.Ending}): {HudLines(captain)}");

        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid", session.Spec.World.Chapter + "-deck");
        System.IO.Directory.CreateDirectory(dir);
        var eye = session.SeatRigs[0].Camera;
        void Shoot(string name)
        {
            if (Photograph(ctx, session, eye.GlobalTransform, eye.Fov) is { } image)
            {
                image.SavePng(System.IO.Path.Combine(dir, name + ".png"));
                ctx.Note($"the deck touchdown's shot, {name}: {System.IO.Path.Combine(dir, name + ".png")}");
            }
        }

        FlyLive(session, 1f);
        Shoot("touchdown-glide");
        FlyLive(session, 1.8f);
        var down = Boarding.Touchdown(deck.GlobalTransform).Origin;
        bool seen = !eye.IsPositionBehind(captain.GlobalPosition) && eye.GlobalPosition.DistanceTo(captain.GlobalPosition) is > 15f and < 120f;
        ctx.Check(session.Cutscene is { Playing: true, Skippable: false } && captain.Held && captain.GlobalPosition.DistanceTo(down) < 0.5f && seen,
            $"the captain stands on the deck {captain.GlobalPosition.DistanceTo(down):0.00} m from its touchdown, under an unskippable shot ({session.Cutscene?.Playing}) that sees it ({seen}, {eye.GlobalPosition.DistanceTo(captain.GlobalPosition):0} m off)");
        Shoot("touchdown-landed");

        for (float t = 0f; t < HookupSeconds && career.Ending == null; t += GameClock.FixedDt)
        {
            StepLive(session);
        }

        if (career.Ending is not { PrimaryMet: true } ending)
        {
            ctx.Check(false, $"the touchdown on the deck wins the raid ({career.Ending})");
            return;
        }

        var crates = Boarding.RaidCargo(career.Contract.Seed, career.Contract.Threat, CareerTunes.Default);
        ctx.Check(ending.Result.Prizes.SingleOrDefault() is { Kind: PrizeKind.Transport } prize && prize.Node == def.Node
                && ending.Result.Crates.OrderBy(c => c.Key).SequenceEqual(crates.OrderBy(c => c.Key)),
            $"the touchdown meets the primary as a crane's boarding does: {string.Join(", ", ending.Result.Prizes)}, {string.Join(", ", ending.Result.Crates)}");

        // Handed back over the deck on the hull's heading, with nothing of the hull on the way it flies.
        float over = captain.GlobalPosition.Y - deck.GlobalPosition.Y;
        var ahead = captain.GlobalPosition + (captain.WorldVelocity.Normalized() * 150f);
        using var hit = host.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(captain.GlobalPosition, ahead, CollisionLayers.World));
        ctx.Check(!captain.Held && captain.InPlay && captain.WorldVelocity.Length() > 20f && over > 10f && hit.Count == 0,
            $"the cut hands the captain back {over:0.0} m over the deck at {captain.WorldVelocity.Length():0} m/s with a clear way ahead ({(hit.Count == 0 ? "clear" : host.GetPathTo(hit["collider"].As<Node>()))})");
        FlyLive(session, 1f);
        ctx.Check(session.Cutscene is not { Playing: true } && captain.InPlay, $"after the cut the shot is over and the captain flies on (playing {session.Cutscene?.Playing}, in play {captain.InPlay})");
    }

    // A struck prize's crane swings out with the captain nowhere near its approach. Its hook point
    // moves with it to where the hook-on volume hangs, and it takes no plane until it stands out. Answers the stowed hook point in
    // the hull's frame, null where the hull shows no crane.
    private static Vector3? CraneSwingsOut(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, Node3D host)
    {
        if (career.Site.Hooks is not { } hooks || career.Site.Hook is not { Crane: not null } hook)
        {
            ctx.Check(false, $"our hull shows a crane to board on ({career.Site.Hook?.Kind ?? "none"})");
            return null;
        }

        var stowed = host.ToLocal(hook.Point.GlobalPosition);
        bool shut = !hooks.Ready(hook);
        float swing = 0f;
        var path = new List<float>();
        for (; swing < 10f && !hooks.Ready(hook); swing += GameClock.FixedDt)
        {
            // Held far off the approach, so the strike alone swings it. The suite steps the hull's animations, which the
            // engine's own frames step in play.
            captain.WarpTo(host.GlobalPosition + (Vector3.Up * 2000f), 0f, 60f);
            StepLive(session);
            ModelAnimations.Of(host)?.Step(GameClock.FixedDt);
            path.Add(host.ToLocal(hook.Point.GlobalPosition).DistanceTo(stowed));
        }

        var standing = hook.Approach.Frame(hook.Point.GlobalTransform).Origin.DistanceTo(hooks.Frame(hook).Origin);
        ctx.Check(shut && hooks.Ready(hook) && career.Ending == null && !career.Site.OnTheDock && standing < 0.1f && path.Max() > 5f
                && path.Zip(path.Skip(1)).Count(p => p.Second > p.First + 0.001f) > path.Count / 2,
            $"the {hook.Kind} crane stands stowed, swings out over {swing:0.0} s once the prize strikes with the captain 2000 m above the hull, its hook point moving with it {path.LastOrDefault():0.0} m, and stands deployed {standing:0.00} m off where the hook-on volume hangs, nothing boarded on the way ({career.Ending})");
        if (Photograph(ctx, session, Transform3D.Identity.Translated(host.ToGlobal(stowed + new Vector3(stowed.X >= 0f ? 90f : -90f, -40f, 90f))).LookingAt(hook.Point.GlobalPosition, Vector3.Up), 55f) is { } image)
        {
            string png = System.IO.Path.Combine(ctx.ScratchDir, "career-cargo-raid", session.Spec.World.Chapter + (host.Name == CargoHull.Node ? string.Empty : "-" + host.Name) + "-" + hook.Kind, "crane-out.png");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(png)!);
            image.SavePng(png);
            ctx.Note($"the {hook.Kind} crane swung out: {png}");
        }

        return stowed;
    }

    // Each flown hull's lowest keel clearance along the net its follower flies, measured on its drawn model in the flown world.
    // A held hull holds its seat on a one-node net, which is checked, and its clearance is noted only.
    private static void HullsClear(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (career.Site.Zeppelins is not { } zeppelins || zeppelins.LiveCount == 0)
        {
            ctx.Check(false, $"the {career.Contract.Job} on {session.Spec.World.Chapter} places a hull");
            return;
        }

        var hosts = new List<Node3D>();
        zeppelins.CollectHosts(hosts);
        var under = KeelClearance.Under(new GodotWorldQuery(captain), hosts);
        float clearance = career.Tunes.Sortie.HullClearance;
        int flown = 0;
        for (int i = 0; i < hosts.Count; i++)
        {
            string node = zeppelins.NodeAt(i)!;
            var motion = zeppelins.MotionFor(node)!;
            var net = motion.Follower.Net;
            var box = ZeppelinRigger.HullBox(hosts[i]);
            var worst = KeelClearance.Keel(net, box, under, motion.Lift);
            bool held = !career.Hulls.FirstOrDefault(h => h.Def.Node == node).Flown;
            ctx.Note($"{session.Spec.World.Chapter} {career.Contract.Job}: {node}{(held ? " (held)" : "")} on {net.Name} ({net.Nodes.Count} nodes, {net.Nodes.Min(p => p.Position.Y):0}-{net.Nodes.Max(p => p.Position.Y):0} m, raised {motion.Lift:0} m), hull {box.Size.X:0} x {box.Size.Y:0} x {box.Size.Z:0} m, keel {-box.Position.Y:0} m under its node, lowest clearance {worst.Clearance:0} m over '{worst.What}' at ({worst.At.X:0},{worst.At.Z:0})");
            if (held)
            {
                ctx.Check(net.Nodes.Count == 1 && motion.Lift == 0f, $"{node} holds its seat on a one-node net, unraised ({net.Nodes.Count} nodes, raised {motion.Lift:0} m)");
            }
            else
            {
                flown++;
                ctx.Check(worst.Clearance >= clearance - 0.5f, $"{node}'s keel clears everything under its route on {net.Name} by {clearance:0} m ({worst.Clearance:0} m at its lowest, over '{worst.What}')");
            }
        }

        ctx.Check(flown > 0, $"the {career.Contract.Job} on {session.Spec.World.Chapter} flies a hull along a route");
    }

    private static void PhotographTarget(TestContext ctx, GameSession session, Node3D hull, FlightController plane, string suite = "career-zeppelin-assault")
    {
        var at = hull.GlobalPosition;
        var eye = Transform3D.Identity.Translated(at + new Vector3(600f, 160f, 450f)).LookingAt(at, Vector3.Up);
        string dir = System.IO.Path.Combine(ctx.ScratchDir, suite);
        System.IO.Directory.CreateDirectory(dir);
        if (Photograph(ctx, session, eye, 55f) is { } shot)
        {
            string png = System.IO.Path.Combine(dir, "target.png");
            shot.SavePng(png);
            ctx.Note($"the {suite} hull {hull.Name} and {plane.Name}: {png}");
        }
        else
        {
            ctx.Note($"the target shot: no image, the process draws nothing");
        }
    }

    // A far win opens the way out at the map's edge; crossing its line, or the auto-dock button, ends the sortie won.
    private static void FlyOutAtTheEdge(TestContext ctx, GameSession session, CareerDirector career, FlightController captain, bool press)
    {
        ctx.Check(career.MapArea is { Size: { X: > 0f, Y: > 0f } } && !career.Mooring.HookArmed,
            $"the session hands the far sortie world1's area ({career.MapArea}) and arms no hookup ({career.Mooring.HookArmed})");
        if (career.MapArea is not { } area)
        {
            return;
        }

        // The first wave down releases the reserve, which is downed the next round.
        bool first = true;
        for (int round = 0; round < 3 && career.WayOut == null && career.Ending == null; round++)
        {
            foreach (var (_, aircraft) in career.Opposition.Enemies.Where(e => e.Aircraft.InPlay))
            {
                aircraft.DebugForceCrash(first ? captain.PlayerIndex : null);
                first = false;
            }

            career.Step(1f / 60f);
        }

        // A few frames for the target cycle to take the shown site.
        for (int i = 0; i < 2; i++)
        {
            StepLive(session);
            captain._Process(GameClock.FixedDt);
        }

        var marker = captain.Targeting.Selection?.Current;
        ctx.Check(career.Ending == null && career.WayOut is { } way && CareerDirector.PastEdge(area, way, CareerDirector.ExitInsetM, career.ExitEdge)
                && marker?.Source is ObjectiveSite { Node: CareerDirector.ExitSite } && HudLines(captain).Contains(CareerDirector.LeaveLine(career.ExitEdge), StringComparison.Ordinal),
            $"every enemy down opens the way out on the inset line, selected for the captain, and ends nothing yet (way out {career.WayOut}, selected {TargetPool.TargetLabel(marker?.Source)}, ending {career.Ending}; {HudLines(captain)})");
        career.Step(1f);
        ctx.Check(career.Ending == null, $"ABLE-TO-FAIL CONTROL: a second on, short of the line, the sortie still flies ({career.Ending})");
        captain._Process(GameClock.FixedDt);
        ctx.Check(captain.AutoLandOffered && captain.PilotHud.AutoDock?.Line.StartsWith("Press ", StringComparison.Ordinal) == true
                && captain.PilotHud.AutoDock.Line.EndsWith(" to leave", StringComparison.Ordinal),
            $"the open way out offers the captain the auto-dock button, worded as leaving ('{captain.PilotHud.AutoDock?.Line}')");

        if (press)
        {
            captain.AutoLand = true;
            StepLive(session);
            captain.AutoLand = false;
            ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false, Quit: false } pressed && pressed.Result.Ferried == false,
                $"the auto-dock button short of the line ends it won with nothing ferried (ending {career.Ending})");
            StepLive(session);
            ctx.Check(!captain.AutoLandOffered, $"the ended sortie offers the button no more ({captain.AutoLandOffered})");
            return;
        }

        if (career.WayOut is not { } exit)
        {
            return;
        }

        var centre = area.GetCenter();
        captain.WarpTo(exit + (new Vector3(exit.X - centre.X, 0f, exit.Z - centre.Y).Normalized() * 50f), 0f, 80f);
        career.Step(1f / 60f);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false, Quit: false } end && end.Result.Planes[0].Kills == 1 && end.Result.Ferried == false,
            $"crossing the line ends it won, the captain's kill counted and nothing ferried (ending {career.Ending}, kills {career.Ending?.Result.Planes[0].Kills})");
    }

    // The strike's wingman at every skill's top, so its dives finish the dump rather than test its aim.
    private static SessionSpec SeatTopWingman(SessionSpec spec)
    {
        var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
        var sortie = seated.World.CareerSortie!.Value;
        var seats = sortie.Seats!.ToList();
        int top = CrewMember.MaxSkill;
        seats[1] = seats[1] with { Pilot = seats[1].Pilot! with { Skills = Enumerable.Repeat(top, seats[1].Pilot!.Skills.Count).ToArray(), Hidden = new HiddenStats(top, top, top) } };
        return seated.WithCareerSortie(sortie with { Seats = seats });
    }

    private static SessionSpec SeatHothead(SessionSpec spec)
    {
        var seated = CareerSorties.SeatFreshGang(spec, () => StockLoadouts.Load());
        var sortie = seated.World.CareerSortie!.Value;
        var seats = sortie.Seats!.ToList();
        seats[1] = seats[1] with { Pilot = seats[1].Pilot! with { Traits = seats[1].Pilot!.Traits | (int)PilotTraits.Hothead } };
        return seated.WithCareerSortie(sortie with { Seats = seats });
    }

    // The pause board's chart holds the captain in the ownship art and each wingman still flying in the grey one.
    private static void PausedOnTheChart(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        PastTheLaunch(session);
        var wingman = career.GangFlight.Wingmen.Single();
        session.Pause!.TryToggle(0);
        CheckChart(ctx, session, "the captain's pause", captain, wingman);
        session.Pause.ForceResume();
        wingman.DebugForceCrash();
        session.Pause.TryToggle(0);
        CheckChart(ctx, session, "with the wingman down, the captain's pause", captain);
    }

    // wingmen-market decisions 21 and 22 on the one wingman, each order given the way the captain's input gives it.
    private static void ObeyOrders(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (OrderedWingman(ctx, career, captain) is not (var orders, var pilot, var delay, var leash))
        {
            return;
        }

        var tunes = CareerTunes.Default;
        var escort = pilot.Escort!;
        var gunner = pilot.Gunner!;
        career.Step(1f / 60f);
        ctx.Check(orders.Order(0) == FlightOrder.CoverMe && !escort.FreeToEngage && escort.LeashM == leash && pilot.Rocketeer?.RefireScale == 1f,
            $"the wingman starts on Cover: held on station ({escort.FreeToEngage}), leash {escort.LeashM:0} m ({leash:0} wanted), rocket wait x{pilot.Rocketeer?.RefireScale}");

        var pad = captain.PilotHud.AttachOrderPad()?.Pad;
        ctx.Check(pad is { Visible: false, Standing: FlightOrder.CoverMe, Rockets: false },
            $"the captain's order d-pad is down, COVER glowing for the wingmen's starting order ({pad?.Standing})");
        captain.GiveFlightOrder(FlightOrder.EngageAtWill);
        ctx.Check(pad is { Visible: true, Standing: FlightOrder.EngageAtWill } && pad.Flashing(FlightOrder.EngageAtWill) && !pad.Glows(FlightOrder.CoverMe)
                && !HudLines(captain).Contains("WINGMEN"),
            $"a keyboard order puts the d-pad up with ENGAGE flashing and posts no HUD line: {HudLines(captain)}");
        pad?.Advance(OrderPad.KeyShowSeconds, held: false);
        ctx.Check(pad is { Visible: false } && pad.Glows(FlightOrder.EngageAtWill) && !pad.Flashing(FlightOrder.EngageAtWill),
            $"…and {OrderPad.KeyShowSeconds} s on the d-pad hides again, ENGAGE left glowing");
        career.Step(delay - 0.1f);
        ctx.Check(!escort.FreeToEngage, $"ABLE-TO-FAIL CONTROL: {delay - 0.1f:0.00} s in, inside the {delay:0.00} s Talker delay, the wingman still covers");
        career.Step(0.2f);
        ctx.Check(orders.Order(0) == FlightOrder.EngageAtWill && escort.FreeToEngage && escort.LeashM == null,
            $"after the delay Engage at will frees the escort to chase its ranked target (free {escort.FreeToEngage}, leash {escort.LeashM})");

        career.GangFlight.Order(FlightOrder.UseRockets, null);
        career.Step(delay + 0.1f);
        ctx.Check(pilot.Rocketeer?.RefireScale == tunes.Sortie.RocketOrderRefireShare && orders.Order(0) == FlightOrder.EngageAtWill,
            $"Use rockets shortens the rocket wait to x{pilot.Rocketeer?.RefireScale} and keeps the targeting order {orders.Order(0)}");
        career.GangFlight.Order(FlightOrder.UseRockets, null);
        career.Step(delay + 0.1f);
        ctx.Check(pilot.Rocketeer?.RefireScale == 1f && orders.Order(0) == FlightOrder.EngageAtWill,
            $"a second Use rockets returns the rocket wait to x{pilot.Rocketeer?.RefireScale}");

        var enemies = career.Opposition.Enemies.Select(e => e.Aircraft).Where(a => a.InPlay).ToList();
        if (enemies.Count < 2)
        {
            ctx.Check(false, $"two flying enemies to order against ({enemies.Count})");
            return;
        }

        var mark = enemies.First(e => !ReferenceEquals(e, gunner.Target));
        career.GangFlight.Order(FlightOrder.AttackMyTarget, mark);
        career.Step(delay - 0.1f);
        ctx.Check(!ReferenceEquals(gunner.Target, mark), $"ABLE-TO-FAIL CONTROL: inside the delay the gunner is not yet on {mark.Name}");
        career.Step(0.2f);
        ctx.Check(ReferenceEquals(gunner.Target, mark) && orders.Order(0) == FlightOrder.AttackMyTarget,
            $"Attack my target puts the captain's target {mark.Name} on the wingman's gunner ({TargetPool.TargetLabel(gunner.Target)})");

        // career.Step steps no AI, so a cleared enemy gunner stays clear: nothing attacks the gang's side.
        foreach (var enemy in enemies)
        {
            enemy.Pilot!.Gunner!.Target = null;
        }

        career.GangFlight.Order(FlightOrder.CoverMe, null);
        career.Step(delay + 0.1f);
        ctx.Check(orders.Order(0) == FlightOrder.CoverMe && escort.LeashM == leash && !escort.FreeToEngage,
            $"Cover holds the {leash:0} m Talker leash and keeps station while nothing attacks the gang's side (free {escort.FreeToEngage})");
        var attacker = enemies.First(e => !ReferenceEquals(e, mark));
        attacker.Pilot!.Gunner!.Target = captain;
        career.Step(1f / 60f);
        ctx.Check(ReferenceEquals(gunner.Target, attacker) && escort.FreeToEngage,
            $"Cover turns on {attacker.Name}, the enemy attacking the captain (gunner on {TargetPool.TargetLabel(gunner.Target)}, free {escort.FreeToEngage})");
        attacker.Pilot!.Gunner!.Target = null;
        var raider = enemies.First(e => !ReferenceEquals(e, attacker));
        raider.Pilot!.Gunner!.Target = career.GangFlight.Gang[1].Aircraft;
        career.Step(1f / 60f);
        ctx.Check(ReferenceEquals(gunner.Target, raider) && escort.FreeToEngage,
            $"…and on {raider.Name} attacking the wingman itself once the captain's attacker lets go (gunner on {TargetPool.TargetLabel(gunner.Target)}, free {escort.FreeToEngage})");
    }

    // wingmen-market decision 22's Hothead: no Cover, from the start or when ordered; every other order stands.
    private static void HotheadIgnoresCoverMe(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        if (OrderedWingman(ctx, career, captain) is not (var orders, var pilot, var delay, _))
        {
            return;
        }

        var escort = pilot.Escort!;
        career.Step(1f / 60f);
        ctx.Check(orders.Order(0) == FlightOrder.EngageAtWill && escort.FreeToEngage, $"the Hothead starts on Engage at will ({orders.Order(0)})");
        career.GangFlight.Order(FlightOrder.CoverMe, null);
        career.Step(CareerTunes.Default.Sortie.OrderDelay(0) + 0.1f);
        ctx.Check(orders.Order(0) == FlightOrder.EngageAtWill && escort.FreeToEngage && escort.LeashM == null,
            $"the Hothead ignores Cover past every delay ({orders.Order(0)}, leash {escort.LeashM})");

        var mark = career.Opposition.Enemies.Select(e => e.Aircraft).FirstOrDefault(a => a.InPlay && !ReferenceEquals(a, pilot.Gunner!.Target));
        career.GangFlight.Order(FlightOrder.AttackMyTarget, mark);
        career.Step(delay + 0.1f);
        ctx.Check(mark != null && orders.Order(0) == FlightOrder.AttackMyTarget && ReferenceEquals(pilot.Gunner!.Target, mark),
            $"the Hothead obeys Attack my target ({orders.Order(0)}, gunner on {TargetPool.TargetLabel(pilot.Gunner!.Target)})");
    }

    // Four starter planes on a threat 5 strike: the captain first, then a wingman seat per pilot.
    private static SessionSpec SeatWorstCase(SessionSpec cli)
    {
        var tunes = CareerTunes.Default;
        int airframe = tunes.Sortie.StartingAirframes[0];
        string node = StockAirframes.Node(airframe);
        var fit = StockLoadouts.Load()?.ForModel(node);
        var gang = CareerState.New("flag", 0, Enumerable.Range(0, 1 + MissionGenerator.MaxWingmen).Select(i => CareerState.Starter(airframe, i, fit)), tunes);
        var seats = gang.Planes.Select((plane, i) => CareerSorties.SeatOf(plane, i, null) with
        {
            Pilot = i == 0 ? SortieOrder.PilotOf(gang.Hands.Captain) : WorstCasePilots[i - 1],
        }).ToList();
        var sortie = new CareerSortieSpec((int)JobType.Strike, MaxThreat, StrikeSeed, MissionGenerator.MaxWingmen, seats);
        return SessionSpec.FromCareer(cli, Hawaii, sortie, new[] { node }, new LoadoutChoice?[] { null }, new CustomPlaneDef?[] { seats[0].Build });
    }

    // wingmen-market decision 23's smoke check: the reserve released, the whole field flown a bounded time, then a quit.
    private static void FlyWorstCase(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var flak = career.Site.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab);
        string field = string.Join(", ", career.Opposition.Enemies.GroupBy(e => (e.Flight.Wave, e.Flight.Skill)).Select(g => $"{g.Count()} {g.Key.Skill} {g.Key.Wave}"));
        ctx.Note($"worst case: {career.GangFlight.Gang.Count} gang planes against {field}, {flak} flak, {career.Mission.Spent} of a {career.Mission.Budget} budget");
        ctx.Check(career.Mission.Threat == MaxThreat && career.GangFlight.Gang.Count == 1 + MissionGenerator.MaxWingmen && career.Opposition.Enemies.Count > 0
                && career.Opposition.Enemies.All(e => e.Flight.Skill >= SkillTier.Veteran) && flak > 0,
            $"the sortie is threat {career.Mission.Threat} with {career.GangFlight.Gang.Count} gang planes, {career.Opposition.Enemies.Count} Veteran or Ace enemies and {flak} flak");

        var targets = career.Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        if (targets.Count > 0 && session.WorldRuntime is { } world)
        {
            Destroy(world, targets[0]);
        }

        // The last wingmen leave the bay only once the captain is out and clear of it.
        PastTheLaunch(session);
        var from = career.GangFlight.Gang.Select(g => g.Aircraft.WorldPosition).ToList();
        int? errorsBefore = TestHarness.EngineErrorsSoFar();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int steps = 0;
        for (; steps < SmokeSteps && career.Ending == null; steps++)
        {
            // --det's fixed-step clock is parent-driven: the frame, not the physics tick, steps the simulation.
            session._Process(GameClock.FixedDt);
        }

        watch.Stop();
        int? errorsAfter = TestHarness.EngineErrorsSoFar();
        ctx.Note($"flew {steps} steps in {watch.ElapsedMilliseconds} ms wall ({(double)watch.ElapsedMilliseconds / Math.Max(1, steps):0.00} ms a step, headless, not a frame-budget figure)");
        ctx.Check(steps == SmokeSteps && career.Opposition.ReserveReleased,
            $"the field flies all {SmokeSteps} steps with the reserve released ({steps} flown, ending {career.Ending})");
        var moved = career.GangFlight.Gang.Zip(from, (g, p) => g.Aircraft.WorldPosition.DistanceTo(p)).ToList();
        ctx.Check(moved.All(m => m > 100f), $"every gang plane flew: {string.Join(", ", moved.Select(m => $"{m:0} m"))}");
        ctx.Check((errorsAfter ?? 0) == (errorsBefore ?? 0),
            $"with no engine error ({(errorsAfter ?? 0) - (errorsBefore ?? 0)} new line(s), log {(errorsBefore != null ? "read" : "missing")})");

        session.LeaveFlight();
        ctx.Check(career.Ending is { Quit: true } end && end.Result.Planes.Count == career.GangFlight.Gang.Count,
            $"a quit ends it cleanly with a report per gang plane ({career.Ending?.Result.Planes.Count} of {career.GangFlight.Gang.Count})");
    }

    // The patrol's one AI wingman, its orders, and the Talker delay and leash its pilot flies by.
    private static (FlightOrders Orders, Flight.Ai.AiPilot Pilot, float Delay, float Leash)? OrderedWingman(TestContext ctx, CareerDirector career, FlightController captain)
    {
        if (career.GangFlight.Gang.Count < 2 || career.GangFlight.Orders.Count != career.GangFlight.Gang.Count - 1 || captain.Seat.FlightOrdered == null
            || career.GangFlight.Gang[1].Aircraft.Pilot is not { Escort: not null, Gunner: not null } pilot)
        {
            ctx.Check(false, $"an AI wingman with an escort and a gunner takes the captain's orders ({career.GangFlight.Gang.Count} gang planes, {career.GangFlight.Orders.Count} ordered)");
            return null;
        }

        int talker = CareerSorties.SkillsOf(career.GangFlight.Gang[1].Seat.Pilot!, CareerTunes.Default).Talker!.Value;
        ctx.Note($"wingman pilot talker {talker}, traits {(PilotTraits)career.GangFlight.Gang[1].Seat.Pilot!.Traits}");
        return (career.GangFlight.Orders, pilot, CareerTunes.Default.Sortie.OrderDelay(talker), CareerTunes.Default.Sortie.CoverLeash(talker));
    }

    private static string HudLines(FlightController captain) =>
        string.Join(" / ", Enumerable.Range(0, HudMessages.Slots).Select(s => captain.MessageStack?.LineAt(s)));

    // Each seat flies its gang plane, its armour short by the seat's carried zone damage.
    private static void CheckSeats(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var seats = session.Spec.World.CareerSortie?.Seats ?? Array.Empty<CareerSeatSpec>();
        ctx.Check(seats.Count >= CareerTunes.Default.Sortie.StartingAirframes.Count && career.GangFlight.Gang.Count == 1 + career.Mission.WingmanSeats
                && career.GangFlight.Gang.Count + career.Relaunch.Spares.Count == seats.Count && career.GangFlight.Gang[0].Aircraft == captain,
            $"the fresh gang's {seats.Count} planes are seated, the captain first ({career.GangFlight.Gang.Count} flying, {career.Mission.WingmanSeats} wingmen, {career.Relaunch.Spares.Count} spare)");
        foreach (var (seat, aircraft) in career.GangFlight.Gang)
        {
            string node = StockAirframes.Node(seat.Build.Airframe);
            var zones = aircraft.Damage?.Zones.Where(z => CustomPlaneBuild.UnitsFor(seat.Build, z.Def.Name) != null).ToList() ?? new();
            bool worn = zones.Count == 4 && zones.All(z =>
                Mathf.IsEqualApprox(z.Def.MaxArmor, CustomPlaneBuild.UnitsFor(seat.Build, z.Def.Name)!.Value * CustomPlaneBuild.ArmourUnitScale)
                && Mathf.IsEqualApprox(z.Armor, z.Def.MaxArmor - Carried(seat, z.Def.Name)));
            ctx.Check(aircraft.Stats?.NodeName == node && worn && seats.Sum(s => s.ZoneDamage.Sum()) > 0,
                $"gang plane {seat.Plane} flies {aircraft.Stats?.NodeName} ({node} wanted) with its bought armour less the carried wear: {string.Join(", ", zones.Select(z => $"{z.Def.Name} {z.Armor:0}/{z.Def.MaxArmor:0}"))}");
        }

        // B11: each wingman flies its pilot's six stats and rolled hidden three, unshifted on the player's team, and bails by
        // its Constitution.
        var skills = AiSkills.Load(ctx.Zrdr);
        var flat = new AiSkillVector { DareDevil = 5, NaturalTouch = 5, SixthSense = 5, DeadEye = 5, QuickDraw = 5, SteadyHand = 5, StunRecovery = 5 };
        foreach (var (seat, aircraft) in career.GangFlight.Gang.Skip(1))
        {
            var want = CareerSorties.SkillsOf(seat.Pilot!, CareerTunes.Default);
            // A seat a suite seats by hand may carry no hidden stats, as a rolled ace does.
            ctx.Check(seat.Pilot!.Skills.Count == CrewMember.StatCount && (seat.Pilot.Hidden is not { } hidden || (want.DareDevil == hidden.DareDevil && want.StunRecovery == hidden.StunRecovery && want.Talker == hidden.Talker)),
                $"wingman {seat.Plane} carries six stats and flies its hidden DareDevil, StunRecovery and Talker {seat.Pilot.Hidden}");
            float bail = skills.At("constitution_chance", want.Constitution!.Value);
            ctx.Check(aircraft.Pilot?.Gunner != null && aircraft.Pilot.Machine != null && NetBotSkillSuites.ArmedOn(aircraft, want, skills)
                    && aircraft.BailChance == bail,
                $"wingman {seat.Plane} (pilot {seat.Pilot!.Id}, skills {string.Join("/", seat.Pilot.Skills)}) is armed on its pilot's stats: dead-eye {aircraft.Pilot?.Gunner?.DeadEyeAngleDeg:0.00}, natural touch {aircraft.Pilot?.Machine?.NaturalTouch}, bail {aircraft.BailChance:0.00} ({bail:0.00} wanted)");
            ctx.Check(!NetBotSkillSuites.ArmedOn(aircraft, flat, skills),
                $"ABLE-TO-FAIL CONTROL: wingman {seat.Plane} is not armed on the flat rating 5 it spawned with before");
        }
    }

    private static int Carried(CareerSeatSpec seat, string zone) =>
        seat.ZoneDamage[Array.IndexOf(new[] { "nose", "tail", "leftwing", "rightwing" }, zone)];

    // The live enemy objective sites the captain's own objective feed offers this frame.
    private static int OfferedTargets(FlightController captain)
    {
        var offered = new List<AimCandidate>();
        captain.Targeting.Objectives?.Invoke(offered);
        return offered.Count(c => c.Live && c.Team == InstantActionRuntime.EnemyTeam && c.Source is ObjectiveSite { Objective: true });
    }

    private static void Destroy(AnimRuntime world, CareerTarget target)
    {
        for (int hits = 0; !target.Destroyed && hits < 1000; hits++)
        {
            world.DamageAt(target.Pool!.Anchor, 5f);
        }
    }

    // The nodes under root with their own visible flag set. A death sequence flips those flags, so
    // the set holds even under an ancestor a mission hides; models name their parts differently.
    private static HashSet<Node3D> Pose(Node3D root)
    {
        var shown = new HashSet<Node3D>();
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is Node3D { Visible: true } n3)
            {
                shown.Add(n3);
            }

            foreach (var child in n.GetChildren())
            {
                stack.Push(child);
            }
        }

        return shown;
    }

    // How many of the shown nodes carry the gamez name part.
    private static int Shown(HashSet<Node3D> shown, string part) => shown.Count(n => BuiltNode.NameOf(n) == part);

    // Whether root has a destroyed part at all, shown or not: the models that swap healthy for it.
    private static bool NamesPose(Node3D root) =>
        root.FindChildren("*", owned: false).Prepend(root).OfType<Node3D>().Any(n => BuiltNode.NameOf(n) == "destroyed");

    // The first traffic hull turns on a player's round, the second stays neutral, and both are photographed.
    private static void TrafficTurns(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var traffic = career.TrafficHulls;
        var slots = new[] { career.Mission.Zeppelin, career.Mission.Client, career.Mission.EnemyZeppelin }.OfType<ZeppelinSite>().Select(z => z.Net).ToList();
        ctx.Check(traffic.Count == 2 && career.Hulls.TakeLast(2).Select(h => h.Def.Node).SequenceEqual(traffic.Select(t => t.Hull.Def.Node))
                && traffic.Select((t, i) => t.Hull.Def.Node == $"{Traffic.NodePrefix}{i}_{t.Class.Name}").All(b => b)
                && traffic.All(t => !slots.Contains(t.Hull.Def.Net, StringComparer.OrdinalIgnoreCase)) && traffic.Select(t => t.Hull.Def.Net).Distinct().Count() == 2,
            $"{traffic.Count} traffic hull(s) after the job's: {string.Join(", ", traffic.Select(t => $"{t.Hull.Def.Node} in {t.Owner.Id}'s colours on {t.Hull.Def.Net}"))}; the slots fly {string.Join(", ", slots)}");
        if (traffic.Count < 2 || session.ZeppelinHulls is not { } hulls || session.Projectiles?.WorldDamageGate is not { } gate)
            return;

        (List<int> Pools, List<int> Guns, DestructibleRegistry.Instance? Part, int Awake) Teams(string node)
        {
            var parts = new List<HullPart>();
            hulls.CollectHullParts(Enumerable.Range(0, hulls.LiveCount).FirstOrDefault(i => hulls.NodeAt(i) == node, -1), parts);
            var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
            return (pools.Select(p => p.Team ?? -1).ToList(), parts.Select(p => p.Source).OfType<TurretController>().Select(t => t.Team).ToList(), pools.FirstOrDefault(p => !p.Gasbag),
                parts.Select(p => p.Source).OfType<TurretController>().Count(t => t.Activated));
        }

        string Show((List<int> Pools, List<int> Guns, DestructibleRegistry.Instance? Part, int Awake) t) =>
            $"{t.Pools.Count} pool(s) on team(s) {string.Join(",", t.Pools.Distinct())}, {t.Guns.Count} gun(s) on {string.Join(",", t.Guns.Distinct())}";
        bool On((List<int> Pools, List<int> Guns, DestructibleRegistry.Instance? Part, int Awake) t, int team) => t.Pools.Count > 0 && t.Pools.All(p => p == team) && t.Guns.All(g => g == team);

        string first = traffic[0].Hull.Def.Node;
        string second = traffic[1].Hull.Def.Node;
        var before = Teams(first);
        ctx.Check(On(before, AimAssist.NeutralTeam) && On(Teams(second), AimAssist.NeutralTeam) && hulls.BroadsideOf(first) is not { CannonsEngaged: true },
            $"both traffic hulls start neutral: {first} {Show(before)}, {second} {Show(Teams(second))}");
        var gun = WeaponDefs.Load(ctx.Zrdr, null).All.FirstOrDefault(w => w.IsGun && w.HealthDamage is > 0f);
        if (gun == null || before.Part == null)
        {
            ctx.Check(false, $"a gun and a part of the first hull that a gun damages ({gun?.Id ?? "no gun"})");
            return;
        }

        gate(before.Part.DamageNode, gun, InstantActionRuntime.EnemyTeam);
        ctx.Check(On(Teams(first), AimAssist.NeutralTeam), $"an enemy round on {first} leaves it neutral: {Show(Teams(first))}");
        bool passed = gate(before.Part.DamageNode, gun, captain.Team);
        var after = Teams(first);
        ctx.Check(passed && captain.Team == AimAssist.PlayerTeam && On(after, InstantActionRuntime.EnemyTeam) && after.Awake == after.Guns.Count && hulls.BroadsideOf(first) is not { CannonsEngaged: false },
            $"the captain's {gun.Id} on {first} deals its damage and turns it to the enemy team {InstantActionRuntime.EnemyTeam}, {after.Awake} of its {after.Guns.Count} guns awake: {Show(after)}, broadside engaged {hulls.BroadsideOf(first)?.CannonsEngaged.ToString() ?? "(none)"}");
        ctx.Check(On(Teams(second), AimAssist.NeutralTeam), $"{second} stays neutral: {Show(Teams(second))}");

        string dir = System.IO.Path.Combine(ctx.ScratchDir, "career-traffic");
        System.IO.Directory.CreateDirectory(dir);
        foreach (var hull in traffic)
        {
            if (session.WorldRuntime?.FindNodes(hull.Hull.Def.Node).FirstOrDefault() is not { } host)
                continue;
            var at = host.GlobalPosition;
            var eye = Transform3D.Identity.Translated(at + new Vector3(420f, 120f, 320f)).LookingAt(at, Vector3.Up);
            if (Photograph(ctx, session, eye, 50f) is { } shot)
            {
                string png = System.IO.Path.Combine(dir, $"{hull.Hull.Def.Node}.png");
                shot.SavePng(png);
                ctx.Note($"{hull.Hull.Def.Node} in {hull.Owner.Id}'s colours: {png}");
            }
        }
    }

    // One reserve plane's take-off off the strip, read every step: on its roll, at its release and for the flight after it.
    private sealed class StripRun(EnemyFlight flight, FlightController aircraft)
    {
        public EnemyFlight Flight { get; } = flight;

        public FlightController Aircraft { get; } = aircraft;

        public bool Rolled { get; private set; }

        public float Wheels { get; private set; }

        public float Tilt { get; private set; }

        public Vector3? Released { get; private set; }

        public Vector3 At { get; private set; }

        public float Flown { get; private set; }

        public float Lowest { get; private set; } = float.MaxValue;

        public bool Lost => Rolled && (!Aircraft.InPlay || Aircraft.Crashed);

        public void Read()
        {
            if (Aircraft.Inert || Lost)
            {
                return;
            }

            if (!Rolled)
            {
                Rolled = true;
                Wheels = Aircraft.WorldPosition.Y + WorldFidelitySuites.LowestDrawn(Aircraft) - Flight.Position.Y;
            }

            if (Aircraft.Held)
            {
                (Tilt, At) = (Mathf.Max(Tilt, Mathf.Abs(Aircraft.NoseDirection.Y)), Aircraft.WorldPosition);
                return;
            }

            Released ??= Aircraft.WorldVelocity;
            Flown += GameClock.FixedDt;
            Lowest = Mathf.Min(Lowest, Aircraft.WorldPosition.Y);
        }
    }
}
