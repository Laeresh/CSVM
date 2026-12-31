using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// The pure builders of a career sortie, engine-free and stateless. They give the world a contract flies,
/// what it can place (<see cref="CanFly"/>) and the <see cref="MissionSpec"/> it generates. They make the
/// launch spec (<see cref="SortieOf(SortieOrder, CareerState)"/>) and the seats and skills a gang flies.
/// The rest are rules <see cref="CareerDirector"/> asks in flight: the reserve, the relaunch and the losses.
/// </summary>
public static class CareerSorties
{
    /// <summary>The wingmen a <c>--career-seed=</c> flight takes: a new gang's one pilot.</summary>
    public const int SeedWingmen = 1;

    /// <summary>The threat a <see cref="DirectContract"/> flies, a board's middle band.</summary>
    public const int DirectThreat = 3;

    /// <summary>The dice stream the collectors' security company is drawn on (B15), keyed by the contract's seed.</summary>
    public const string CollectorsStream = "collectors-firm";

    /// <summary>The dice stream a crossing's open-sea world is drawn on (C21), keyed by the contract's seed.</summary>
    public const string OpenSeaStream = "open sea";

    /// <summary>The dice stream an overland ambush's generated world is drawn on (C22), keyed by the contract's seed.</summary>
    public const string OverlandStream = "overland world";

    /// <summary>The dice stream an air race's course is drawn on, keyed by the contract's seed.</summary>
    public const string RaceCourseStream = "air-race-course";

    // Each world's model per prefab, one whose copy gets its own damage pool and death sequence; a
    // gun's copy also adopts its AA emplacement. The career-worlds suites check each. A supply dump stands
    // our own models (SupplyDump, #464). Its entry names the worlds that offer strikes, and the copy placed
    // where our files are missing. C1B, C1C and C2B ship no such model. C2 and C5 ship no such gun, so our own
    // battery stands there (FlakBattery).
    private static readonly Dictionary<string, Dictionary<string, string>> PrefabModels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C1"] = new() { ["supply_dump"] = "m_build01", [MissionGenerator.FlakPrefab] = "aagun32" },
        ["C2"] = new() { ["supply_dump"] = "grasshut" },
        ["C3"] = new() { ["supply_dump"] = "unit31", [MissionGenerator.FlakPrefab] = "aagun01" },
        ["C4"] = new() { ["supply_dump"] = "switchhouse", [MissionGenerator.FlakPrefab] = "aagun95" },
        ["C5"] = new() { ["supply_dump"] = "man_gens" },
    };

    // C21: the day worlds whose ground probe reads water at every 1 km of the map, and the middle of a crossing's fight on each.
    // It lies over MooringRadius from the world's Pandora record, so no mooring is in reach. The start and raiders round it stay
    // over the map. career-crossing measures both. C1B is the same sea at night.
    private static readonly Dictionary<string, Vector3> OpenSea = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C1C"] = new(-6000f, 0f, -4000f),
        ["C2B"] = new(-8000f, 0f, -3500f),
    };

    // The shipped courses (res://data/courses) an air race flies on each world; career-air-race loads each.
    private static readonly Dictionary<string, string[]> RaceCourses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C1"] = new[] { "sample_out_and_back" },
        ["C1B"] = new[] { "Island_Loop" },
        ["C2"] = new[] { "Hollywood_Track_1" },
        ["C3"] = new[] { "Harbour_Ring_Run", "Valley_Run" },
        ["C4"] = new[] { "Crater_Lakes" },
        ["C5"] = new[] { "River_Run" },
    };

    /// <summary>Every world and course an air race may fly.</summary>
    public static IEnumerable<(string Chapter, string Name)> AllRaceCourses => RaceCourses.SelectMany(w => w.Value.Select(n => (w.Key, n)));

    /// <summary>The open-sea worlds a crossing's ambush may fly, in the install's order.</summary>
    public static IReadOnlyList<string> OpenSeaWorlds { get; } = OpenSea.Keys.Order(StringComparer.Ordinal).ToArray();

    // A scenario's seats are its author's, so its guests fly seats added beside them (SeatGuests).
    private static string ScenarioGuestRefusal => Lines.Text("career_sortie.a_scenario_guest_flies");

    /// <summary>The open-sea world a crossing's ambush seeded <paramref name="seed"/> flies, drawn on <see cref="OpenSeaStream"/>.</summary>
    public static string OpenSeaWorld(ulong seed) => OpenSeaWorlds[CareerDice.For(seed, OpenSeaStream).Range(0, 0, OpenSeaWorlds.Count - 1)];

    /// <summary>The middle of a crossing's fight on <paramref name="chapter"/> at sea level, or null on a world that is no open sea.</summary>
    public static Vector3? OpenSeaCentre(string chapter) => OpenSea.TryGetValue(chapter, out var centre) ? centre : null;

    /// <summary>The middle of an overland ambush's fight over a generated world's <paramref name="catalogue"/> (C22), held no lower
    /// than <see cref="CareerTunes.MinStartAltitude"/>. Null with no lanes.</summary>
    public static Vector3? OverlandCentre(SiteCatalogue catalogue, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        ArgumentNullException.ThrowIfNull(tunes);
        var points = catalogue.Routes.SelectMany(r => r.Points).ToList();
        if (points.Count == 0)
        {
            return null;
        }

        // The lanes lie inside the world's repeated border. The lane point nearest their bounds' middle keeps the raid's starts,
        // some 6 km round it, over the map. A lane point flies clear of its own ground.
        var middle = new Vector2((points.Min(p => p.X) + points.Max(p => p.X)) * 0.5f, (points.Min(p => p.Z) + points.Max(p => p.Z)) * 0.5f);
        var at = points.MinBy(p => new Vector2(p.X, p.Z).DistanceSquaredTo(middle));
        return at with { Y = Math.Max(at.Y, tunes.MinStartAltitude) };
    }

    /// <summary>The world <paramref name="contract"/> flies, its port's: the one source of a
    /// sortie's chapter.</summary>
    public static string ChapterOf(Contract contract) => contract.Chapter;

    /// <summary>A <c>--career-seed=</c> launch pointed at its contract's world, over its Instant
    /// Action folder. A generated stage keeps the chapter it borrows, since its ground replaces that
    /// world's, and a <c>--career-contract-seed=</c> launch the chapter it names. A menu sortie keeps the world <c>SessionSpec.FromCareer</c> gave it; any other
    /// launch is unchanged.</summary>
    public static SessionSpec ResolveSpec(SessionSpec spec) =>
        spec.World.CareerSeed is { } seed
            ? spec.WithCareerChapter(spec.World.GeneratedSeed != null || spec.World.CareerDirect ? spec.World.Chapter
                : UniqueContracts.PresetOf(spec.World.CareerSortie?.Preset) is { } preset ? preset.Environment : ChapterOf(ContractBoard.FirstOffer(seed)))
            : spec;

    /// <summary>The world model <paramref name="chapter"/> copies for <paramref name="prefab"/>, or
    /// null where that world ships none.</summary>
    public static string? ModelFor(string chapter, string prefab) =>
        PrefabModels.TryGetValue(chapter, out var models) && models.TryGetValue(prefab, out string? model) ? model : null;

    /// <summary>Whether a board on <paramref name="chapter"/> offers <paramref name="job"/>. A strike and a ground
    /// defence need a model for every target prefab. A recon, a smuggling run and a rescue need the ground candidates, which <see cref="Generate"/> keeps
    /// only on such a world. An air race needs a shipped course, a train job a biome with a train world that borrows the chapter.
    /// A base defence and an exhibition, only ever a unique contract, are never offered. Every other job flies on every world.</summary>
    public static bool CanFly(string chapter, JobType job) => job switch
    {
        JobType.Strike or JobType.GroundDefence or JobType.Recon or JobType.Smuggling or JobType.Rescue => MissionGenerator.TargetPrefabs.All(p => ModelFor(chapter, p) != null),
        JobType.AirRace => RaceCourses.ContainsKey(chapter),
        JobType.TrainDefence or JobType.TrainAttack => TrainWorlds.Rows.Any(r => string.Equals(BiomeProfile.Named(r.Biome)?.Chapter, chapter, StringComparison.OrdinalIgnoreCase)),
        JobType.Defence or JobType.Exhibition => false,
        _ => true,
    };

    /// <summary>The course an air race <paramref name="contract"/> flies on its world, drawn on <see cref="RaceCourseStream"/>; null on a world with none.</summary>
    public static string? RaceCourse(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return RaceCourse(contract.Chapter, contract.Seed, contract.Generated);
    }

    /// <summary><see cref="RaceCourse(Contract)"/> from a contract's world and seed, and the generated world it races over, if any.</summary>
    public static string? RaceCourse(string chapter, ulong seed, GeneratedStage? world = null) => RaceFile(chapter, seed, world)?.Name;

    /// <summary>The folder and name of the course a race flies: a chapter's from its table, a generated world's from the courses over it.</summary>
    public static (string Folder, string Name)? RaceFile(string chapter, ulong seed, GeneratedStage? world)
    {
        if (world != null)
        {
            var on = GeneratedRaceCourses.On(world);
            return on.Count == 0 ? null : on[CareerDice.For(seed, RaceCourseStream).Range(1, 0, on.Count - 1)];
        }

        return RaceCourses.TryGetValue(chapter, out var names) ? (chapter, names[CareerDice.For(seed, RaceCourseStream).Range(0, 0, names.Length - 1)]) : null;
    }

    /// <summary>The AI wingmen of a race's wing <paramref name="seats"/>: every seat past the captain's that no co-op guest flies.</summary>
    public static int RaceWingmen(IReadOnlyList<CareerSeatSpec>? seats) => seats?.Skip(1).Count(s => s.Guest == null) ?? 0;

    /// <summary>An air race <paramref name="contract"/>'s launch: a Stunt Race over its course, the captain in <paramref name="planeNode"/>
    /// on <paramref name="fit"/> and <paramref name="build"/>. The wing's <see cref="RaceWingmen"/> race as bots ahead of the rivals,
    /// in their stock airframes under their pilots' names. Wingmen and rivals fly at the threat's skill, novices to two skulls and aces
    /// at five (<see cref="CareerTunes.AirRaceMinutes"/>). ⚠ Derived from the pristine <paramref name="cli"/>.</summary>
    public static SessionSpec RaceSpec(SessionSpec cli, Contract contract, string planeNode, LoadoutChoice? fit, CustomPlaneDef? build, CareerTunes tunes,
        IReadOnlyList<CareerSeatSpec>? seats = null)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return RaceSpec(cli, contract.Chapter, contract.Threat, contract.Seed, planeNode, fit, build, tunes, seats, contract.Generated);
    }

    /// <summary><see cref="RaceSpec(SessionSpec, Contract, string, LoadoutChoice?, CustomPlaneDef?, CareerTunes, IReadOnlyList{CareerSeatSpec}?)"/>
    /// from the contract's world, threat and seed, as a co-op guest's word carries them. A race over a generated
    /// <paramref name="world"/> flies its course from that world's folder, so the launch builds the world the course was laid on.</summary>
    public static SessionSpec RaceSpec(SessionSpec cli, string chapter, int threat, ulong seed, string planeNode, LoadoutChoice? fit, CustomPlaneDef? build,
        CareerTunes tunes, IReadOnlyList<CareerSeatSpec>? seats = null, GeneratedStage? world = null)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var skill = (Net.NetBotSkill)Math.Clamp((threat - 1) / 2, 0, 2);
        var wing = (seats ?? Array.Empty<CareerSeatSpec>()).Skip(1).Where(s => s.Guest == null).Select(s => new VsBotEntry(StockAirframes.Node(s.Build.Airframe), skill, 0, s.Pilot?.Name ?? string.Empty));
        var rivals = Enumerable.Range(0, tunes.AirRaceRivals).Select(_ => new VsBotEntry(null, skill, 0, string.Empty));
        var course = RaceFile(chapter, seed, world);
        return SessionSpec.FromMenu(cli, course?.Folder ?? chapter, new[] { planeNode }, MenuMode.Stunt, loadouts: new[] { fit }, customPlanes: new[] { build },
            vsTimeMinutes: tunes.AirRaceMinutes, missionType: DogfightMissionType.StuntRace, bots: wing.Concat(rivals).ToArray(), course: course?.Name);
    }

    /// <summary>How a career air race ended for the wing, or null while it runs. The wing is the race's first <paramref name="wing"/>
    /// racers: the captain at 0, then its co-op guests and AI wingmen. At the race's end the place is the best any of them holds
    /// with a finished run, 0 for none. A crash or quit by the captain before the end is the wing's exit, place 0, since the
    /// board's places are not final until then. A paying place meets the primary.</summary>
    public static SortieEnding? RaceEnding(StuntRace race, int wing, bool crashed, bool quit, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(race);
        ArgumentNullException.ThrowIfNull(tunes);
        if (!crashed && !quit && !race.Ended)
        {
            return null;
        }

        int place = race.Ended
            ? Enumerable.Range(0, wing).Where(i => race.Of(i) is { Finished: true }).Select(race.PlaceOf).DefaultIfEmpty(0).Min()
            : 0;
        bool met = tunes.Contracts.AirRacePurse(1, place) > 0;
        return new SortieEnding(met, Array.Empty<MissionObjective>(), CaptainDown: false, quit, race.WindowElapsed, new SortieResult { PrimaryMet = met, RacePlace = place });
    }

    /// <summary>The sortie <paramref name="contract"/> makes over <paramref name="chapter"/>'s catalogue, or null where that world cannot place it.
    /// A world with no strike target model offers no ground site. A strike may name several
    /// (<see cref="MissionGenerator.WithSites"/>), a patrol fly waypoints (<see cref="MissionGenerator.WithWaypoints"/>). A sortie <see cref="NearMooring"/>
    /// the world's mooring, or any with <paramref name="moor"/>, never a duel, has the gang's zeppelin there, bought from no budget. A bounty's or a duel's ace is roster ace
    /// <paramref name="ace"/>, else rolled and named from <paramref name="aces"/>, and a duel's co-op <paramref name="guests"/> meet one each. A base
    /// defence's attackers are <paramref name="defence"/>'s, a hunt's ace <paramref name="ace"/>, and a <paramref name="scenario"/> flies over the spec.</summary>
    public static MissionSpec? Generate(string chapter, Contract contract, SiteCatalogue catalogue, int wingmen, AceNames? aces = null, CareerAceSpec? ace = null,
        DefenceKind defence = DefenceKind.Ambush, Scenario? scenario = null, int guests = 0, bool moor = false)
    {
        if (!CanFly(chapter, JobType.Strike))
        {
            catalogue = catalogue.WithGround(_ => false);
        }

        // A unique contract or a scenario flies its waves as placed, never spread over waypoints, further sites or a loop of its own.
        var mission = MissionGenerator.Generate(contract, catalogue, wingmen, CareerTunes.Default, aces, ace == null ? null : RolledAce.Of(ace, CareerTunes.Default), defence, scenario, guests) is { } one
            ? contract.Unique || scenario != null ? one : MissionGenerator.WithLoop(MissionGenerator.WithCrate(MissionGenerator.WithWaypoints(MissionGenerator.WithSites(one, catalogue, CareerTunes.Default), catalogue, CareerTunes.Default), CareerTunes.Default), catalogue)
            : null;
        // Held no lower than the tunes' floor: C3's record hangs the trapeze 13 m over the ground. A near sortie drops the gang
        // from the hull towards the flight's start, so the first wave is cleared of that launch too. A crossing or overland ambush is met on the way.
        // A scenario's gang zeppelin is aloft however far, at its `at` if it gives one.
        var gang = (scenario ?? UniqueContracts.ScenarioOf(contract))?.GangZeppelin;
        return mission != null && contract.Job != JobType.Duel && defence is not (DefenceKind.Crossing or DefenceKind.Overland) && catalogue.Mooring is { } mooring
            && (gang != null || moor || contract.Job == JobType.Defence || NearMooring(mission, mooring.Position, CareerTunes.Default.Sortie.MooringRadius))
            && (gang?.At is { } at ? mooring.Position with { X = (float)at.X, Z = (float)at.Z } : mooring.Position) is var seat
            && (contract.Job == JobType.Defence ? Moved(mission, seat - mooring.Position) : mission) is var flown
            ? MissionGenerator.ClearSpawns(flown, seat, MissionGenerator.HeadingTo(seat, flown.PlayerStart), CareerTunes.Default)
                with
            { Zeppelin = mooring with { Position = seat with { Y = Math.Max(seat.Y, CareerTunes.Default.MooringMinAltitude) } } }
            : mission;
    }

    /// <summary>Whether every place <paramref name="mission"/>'s objectives are fought lies within
    /// <paramref name="radius"/> metres of <paramref name="mooring"/> on the ground plane: its centre,
    /// every target, the first wave and every waypoint. The reserve flies in to the centre, and a recon's net
    /// is flown round. The radius defaults to <see cref="SortieTunes.MooringRadius"/>.</summary>
    public static bool NearMooring(MissionSpec mission, Vector3 mooring, float? radius = null)
    {
        ArgumentNullException.ThrowIfNull(mission);
        float within = radius ?? CareerTunes.Default.Sortie.MooringRadius;
        return mission.Targets.Select(t => new Vector2(t.X, t.Z))
            .Concat(mission.Enemies.Where(e => e.Wave == EnemyWave.Initial && e.Net < 0).Select(e => new Vector2(e.Position.X, e.Position.Z)))
            .Concat(mission.Waypoints.Select(w => new Vector2(w.X, w.Z)))
            .Append(new Vector2(mission.Centre.X, mission.Centre.Z))
            .All(p => p.DistanceTo(new Vector2(mooring.X, mooring.Z)) <= within);
    }

    /// <summary>The contract and wingmen a launch flies: the first offer of the board
    /// <c>--career-seed=</c> seeds, else the menu's sortie, else null. The wingmen are no more than
    /// the seats after the captain's.</summary>
    public static (Contract Contract, int Wingmen)? ContractFor(WorldSpec spec)
    {
        int seated = Math.Max(0, (spec.CareerSortie?.Seats?.Count ?? 0) - 1);
        if (spec.CareerSeed is { } seed)
        {
            // A suite may force the support, double-cross or event sortie (B16, with its job) its seat transform set;
            // a fresh gang's seats copy the offer's. A forced preset flies its unique contract at its world's port.
            if (spec.CareerSortie?.Preset is { } preset && UniqueContracts.PresetOf(preset) is { } row)
            {
                var port = CareerPorts.All.First(p => p.Biome == null && p.World == row.Environment);
                return (UniqueContracts.Offer(preset, port, seed, 1, CareerTunes.Default), Math.Min(SeedWingmen, seated));
            }

            var first = SeedOffer(spec, seed);
            return (spec.CareerSortie is { } fresh
                ? first with { Support = fresh.Support, DoubleCross = fresh.DoubleCross, Haul = fresh.Haul, Event = (EventSortieKind?)fresh.Event, Job = fresh.Event != null ? (JobType)fresh.Job : first.Job }
                : first, Math.Min(WingmenOf(spec), seated));
        }

        if (spec.CareerSortie is { } sortie)
        {
            // ponytail: only the generator's inputs and the world ride the spec; id, employer kind, fee and dates stay the career save's.
            return (new Contract(0, (JobType)sortie.Job, EmployerKind.Broker, sortie.Threat, 0, 0, 0, sortie.Seed, spec.Chapter,
                EmployerFaction: sortie.Employer, TargetFaction: sortie.Target, Support: sortie.Support, DoubleCross: sortie.DoubleCross,
                Event: (EventSortieKind?)sortie.Event, Generated: sortie.Generated, Preset: sortie.Preset, Scenario: sortie.Scenario, ScenarioHash: sortie.ScenarioHash, Haul: sortie.Haul), Math.Min(sortie.Wingmen, seated));
        }

        return null;
    }

    /// <summary>A contract built straight from its <paramref name="job"/>, <paramref name="seed"/> and world at <see cref="DirectThreat"/>,
    /// no board behind it: what <c>--career-contract-seed=</c> flies, and the suites' own contracts.</summary>
    public static Contract DirectContract(JobType job, ulong seed, string chapter, GeneratedStage? world = null) =>
        new(0, job, EmployerKind.Broker, DirectThreat, 0, 0, 0, seed, chapter, Generated: world);

    /// <summary>The first offer of the board <paramref name="seed"/> seeds, turned into the job <c>--career-job=</c> names
    /// (a <see cref="JobType"/> in kebab case) over the world the launch flies. A job that world cannot fly, a train job off a
    /// <see cref="TrainWorlds.WorldsOf"/> world among them, warns why and keeps the plain offer. A <c>--career-contract-seed=</c>
    /// launch flies <see cref="DirectContract"/> over its own world instead, the offer's job where none is named, and a patrol for one its world cannot fly.</summary>
    public static Contract SeedOffer(WorldSpec spec, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var first = ContractBoard.FirstOffer(seed);
        if (spec.CareerJob is not { } name && !spec.CareerDirect)
        {
            return first;
        }

        var stage = spec.GeneratedBiome is { } biome && spec.GeneratedSeed is { } at ? new GeneratedStage(biome, at, spec.GeneratedCoast, Piece: spec.CareerPiece) : null;
        string chapter = stage != null || spec.CareerDirect ? spec.Chapter : first.Chapter;
        JobType? job = spec.CareerJob is { } asked
            ? Enum.GetValues<JobType>().Select(j => (JobType?)j)
                .FirstOrDefault(j => string.Equals(j.ToString(), asked.Replace("-", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase))
            : first.Job;
        if (CannotFly(job, chapter, stage) is { } why)
        {
            string flag = spec.CareerJob is { } given ? $"--career-job={given}" : $"the offer's {first.Job}";
            Log.Warn("core", $"{flag} cannot fly on {(stage != null ? $"generated {stage.Biome} over {chapter}" : chapter)}: {why}; flying {(spec.CareerDirect ? "a patrol" : "the plain offer")}");
            return spec.CareerDirect ? DirectContract(JobType.Patrol, seed, chapter, stage == null ? null : stage with { Piece = null }) : first;
        }

        return spec.CareerDirect ? DirectContract(job!.Value, seed, chapter, stage) : first with { Job = job!.Value, Generated = stage };
    }

    /// <summary>Why <paramref name="job"/> cannot fly over <paramref name="chapter"/> (and <paramref name="stage"/>), or null when it can.
    /// An air race over a stage needs a course laid on that world, whatever the chapter it borrows ships.</summary>
    public static string? CannotFly(JobType? job, string chapter, GeneratedStage? stage) => job switch
    {
        null => $"it is no job type ({string.Join(", ", Enum.GetValues<JobType>())})",
        JobType.TrainDefence or JobType.TrainAttack when stage == null || !TrainWorlds.WorldsOf(stage.Biome).Contains(stage) =>
            "a train job needs a train world's --stage=generated:<biome>,<seed>",
        { } about when stage?.Piece is { } piece && (!SetPieceWorlds.KindsOf(about).Contains(piece) || !SetPieceWorlds.WorldsOf(piece, stage.Biome).Contains(stage)) =>
            $"no {about} is about a {piece} there; one that is needs a world of that kind's table",
        JobType.AirRace => RaceFile(chapter, 0, stage) == null ? "the world has no race course" : null,
        JobType.Defence or JobType.Exhibition => "it is only ever a unique contract",
        { } other when !CanFly(chapter, other) => "the world ships no model for a strike's targets",
        _ => null,
    };

    /// <summary>A contract and its wingmen as the plain values a launch spec carries, with no seats. Its generated world
    /// rides along, which <c>SessionSpec.FromCareer</c> builds the stage from, and the sky and weather kind the contract rolled.</summary>
    public static CareerSortieSpec SortieOf(Contract contract, int wingmen, CareerTunes? tunes = null)
    {
        var rolled = ContractModifiers.Roll(contract, CareerWeather.Shipped, tunes ?? CareerTunes.Default);
        return new((int)contract.Job, contract.Threat, contract.Seed, wingmen, Livery: Factions.Shipped.Of(contract.TargetFaction)?.Livery, Target: contract.TargetFaction,
            Employer: contract.EmployerFaction, Support: contract.Support, DoubleCross: contract.DoubleCross, Event: (int?)contract.Event, Generated: contract.Generated,
            Preset: contract.Preset, Scenario: contract.Scenario, ScenarioHash: contract.ScenarioHash,
            Sky: rolled.Sky?.Name, Weather: (rolled.Overlay ?? ScenarioWeather(contract.Scenario, contract.ScenarioHash)) is { } kind ? BiomeProfile.NameOf(kind) : null, Haul: contract.Haul);
    }

    /// <summary>The weather a board scenario's file names, null for its map's default or no scenario. A scenario contract rolls
    /// none, so this is its only kind. A co-op guest reads it from its own copy of the file, as it reads the mission.</summary>
    public static BiomeProfile.WeatherKind? ScenarioWeather(string? id, string? hash) =>
        UniqueContracts.ScenarioOf(id, hash) is { } scenario ? Scenario.WeatherOn(scenario.Map, scenario.Weather) : null;

    /// <summary>A flight check's <paramref name="order"/> as the launch spec: its contract and wingmen,
    /// and a seat per ordered plane of <paramref name="career"/> with its damage, loads and pilot. After
    /// them come the order's spares, the captain's for a relaunch (zeppelin-travel decision 15). A base defence also
    /// carries the zeppelin's gunner and its gun deck's and gas cells' factors.</summary>
    public static CareerSortieSpec SortieOf(SortieOrder order, CareerState career)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(career);
        var contract = order.Contract ?? throw new ArgumentException("a Legends order flies no contract", nameof(order));
        // B11: the rival of the moored port's region bearing the deepest grudge, from the line up.
        var rival = career.Rivals.All.Where(r => r.Home == career.Voyage.Moored.Region && r.Grudge >= career.Tunes.RivalGrudgeLine)
            .OrderByDescending(r => r.Grudge).FirstOrDefault();
        var sortie = SortieOf(contract, order.Wingmen, career.Tunes);
        var kind = contract.Job == JobType.Defence ? career.Jobs.PendingDefenceKind : DefenceKind.Ambush;
        // B15: the collectors' firm or the hunt's law flies the defence, in its livery; the career's contract names neither.
        if (DefenceFaction(kind, career.Jobs.PendingDefence ?? career.Voyage.Moored, career.Notoriety.HeatRegion, contract.Seed) is { } party)
        {
            sortie = sortie with { Target = party, Livery = Factions.Shipped.Of(party)?.Livery };
        }

        return sortie with
        {
            Heat = career.Notoriety.Heat,
            HuntersQuiet = career.Notoriety.HuntersQuietDays > 0,
            Fame = career.Notoriety.Fame,
            Rival = rival?.Faction,
            Grudge = rival?.Grudge ?? 0,
            // B12: the roster ace a bounty or duel hunts, and the one leading the rival's flight should it come.
            // B15: the hunt's law ace, minted for its nation when it has none.
            Ace = kind == DefenceKind.Hunt && sortie.Target is { } law ? career.Rivals.LawAce(law, career.Week, career.Tunes)?.Spec
                : career.Rivals.Target(contract, career.Week)?.Spec,
            RivalAce = career.Rivals.Flying(rival?.Faction, career.Week, contract.Seed)?.Spec,
            Ally = career.Rivals.Of(sortie.Target)?.Ally,
            Seats = order.Seats.Concat(order.Spares)
                .Select(s => SeatOf(s.Loan is { } loan ? new PlaneInstance(loan) : career.Planes[s.Plane], s.Plane, s.Fit()) with { Pilot = s.Pilot }).ToList(),
            Defence = contract.Job == JobType.Defence
                ? new CareerDefenceSpec(career.Hands.GunnerSkill, career.Zeppelin.GunDeckFactor, career.Zeppelin.GasCellsHullFactor, career.Zeppelin.GasCellsSealRate, (int)kind)
                : null,
            // The hidden count reads no weather, so no table is loaded here.
            Shown = career.Jobs.Reveals(ContractModifiers.Roll(contract, CareerWeather.None, career.Tunes).Hidden),
            Traitor = career.Hands.Turncoat(order),
            // B16: a pilot duel's opponent and a mutiny's deserters, each in the gang plane it takes, at its wear.
            Rebels = career.Jobs.EventRebels.Select(r => SeatOf(career.Planes[r.Plane], r.Plane, null) with { Pilot = SortieOrder.PilotOf(r.Member, career.Tunes) }).ToList(),
            PilotDeath = career.Options.PilotDeath,
            SecondChances = career.Options.SecondChances,
            Ironman = career.Options.Ironman,
            ZeppelinName = career.Zeppelin.Name,
            ZeppelinClass = career.Zeppelin.Class,
            ZeppelinLivery = career.Zeppelin.Livery,
            ZeppelinWires = career.Zeppelin.Wires,
            ZeppelinPaint = career.Zeppelin.Paint,
            ZeppelinDecal = career.Zeppelin.LogoDecal,
            ZeppelinPicture = career.Zeppelin.LogoPicture,
        };
    }

    /// <summary>The seats the running act's next mission flies (phase 6 B11): the captain in plane
    /// <paramref name="captain"/>, and crew <paramref name="pilot"/> in plane <paramref name="wingman"/> for the seat. Each loads slug and no rockets, drawing nothing from the hold. Job, threat and seed stay 0, since no
    /// contract is generated. Null with <paramref name="refusal"/> saying why.</summary>
    public static CareerSortieSpec? LegendsOf(CareerState career, int captain, int? wingman, int? pilot, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(career);
        bool Flies(int plane) => plane >= 0 && plane < career.Planes.Count && SortieOrder.Offered(career.Planes[plane]);
        var flier = career.Hands.Crew.FirstOrDefault(c => c.Id == pilot);
        refusal = career.Legends.Running?.NextMission == null ? Lines.Text("career_sortie.no_act_running")
            : career.Hands.CaptainDaysToFit > 0 ? Lines.Text("career_sortie.the_captain_is_hurt")
            : !Flies(captain) ? Lines.Text("career_sortie.the_captains_plane_cannot")
            : wingman is not { } seat ? null
            : seat == captain || !Flies(seat) ? Lines.Text("career_sortie.the_wingmans_plane_cannot")
            : flier is not { IsPilot: true, IsFit: true } ? Lines.Text("career_sortie.no_fit_pilot_for")
            : null;
        if (refusal != null)
        {
            return null;
        }

        var slug = Slug();
        var seats = new List<CareerSeatSpec> { SeatOf(career.Planes[captain], captain, slug) with { Pilot = SortieOrder.PilotOf(career.Hands.Captain, career.Tunes) } };
        if (wingman is { } w)
        {
            seats.Add(SeatOf(career.Planes[w], w, slug) with { Pilot = SortieOrder.PilotOf(flier!, career.Tunes) });
        }

        return new CareerSortieSpec(0, 0, 0, seats.Count - 1, seats, PilotDeath: career.Options.PilotDeath,
            SecondChances: career.Options.SecondChances, Ironman: career.Options.Ironman);
    }

    /// <summary>The seats of a Legends <paramref name="order"/> (<see cref="SortieOrder.Create"/> with legends), each with
    /// the loads its act's mission page picked (C22). Null with <paramref name="refusal"/>, as the planes' overload refuses.</summary>
    public static CareerSortieSpec? LegendsOf(CareerState career, SortieOrder order, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(order);
        var wingman = order.Seats.Count > 1 ? order.Seats[1] : null;
        return LegendsOf(career, order.Seats[0].Plane, wingman?.Plane, wingman?.Pilot.Id, out refusal) is { } spec
            ? spec with { Seats = spec.Seats!.Select((s, i) => s with { Fit = order.Seats[i].Fit() }).ToList() }
            : null;
    }

    /// <summary>The gang planes a contract's co-op guests no wingman seat takes fly, one per guest in join order. The host picks each in <paramref name="picks"/>, or leaves it <see cref="Campaign.CoopPlanePool.Unpicked"/>.
    /// They settle among the spares as the campaign's co-op settles its hangar (<see cref="Campaign.CoopPlanePool.Resolve"/>).
    /// A spare can fly and <paramref name="sortie"/> seats it nowhere; a guest left without one flies a <see cref="LoanerSeat"/>
    /// on <paramref name="stock"/>. Each loads slug and no rockets and carries no pilot. Null with <paramref name="refusal"/> for a
    /// pick that is no spare.</summary>
    public static List<CareerSeatSpec>? GuestSpares(CareerState career, CareerSortieSpec sortie, IReadOnlyList<int> picks, StockLoadouts? stock,
        out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(picks);
        int gang = sortie.Seats?.Count ?? 0;
        // A pilot duel's or a mutiny's rebels fly their planes against the gang.
        var seated = (sortie.Seats ?? Array.Empty<CareerSeatSpec>()).Concat(sortie.Rebels ?? Array.Empty<CareerSeatSpec>()).Select(s => s.Plane).ToHashSet();
        var spares = Enumerable.Range(0, career.Planes.Count).Where(p => !seated.Contains(p) && SortieOrder.Offered(career.Planes[p])).ToList();
        // The pool compares by name; a plane's index is its unique name here, since two gang planes may share one.
        var planes = Campaign.CoopPlanePool.Resolve(spares.Select(p => p.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList(),
            picks.Select(p => p == Campaign.CoopPlanePool.Unpicked ? p : spares.IndexOf(p)).ToList());
        refusal = picks.Any(p => p != Campaign.CoopPlanePool.Unpicked && !spares.Contains(p)) ? Lines.Text("career_sortie.a_guests_plane_is") : null;
        return refusal != null ? null
            : planes.Select((p, i) => p >= 0 ? SeatOf(career.Planes[spares[p]], spares[p], Slug()) : LoanerSeat(gang + i, stock)).ToList();
    }

    /// <summary>A co-op guest's seat <paramref name="seat"/> when no gang plane is free for it. It flies the campaign co-op's
    /// stock plane (<see cref="Campaign.CoopPlanePool.StockAirframe"/>) as an unworn loan (<see cref="SortieOrder.Loan"/>) on slug. Its plane is <see cref="SortieOrder.LoanPlane"/>, so the result settles no gang plane for it.</summary>
    public static CareerSeatSpec LoanerSeat(int seat, StockLoadouts? stock)
    {
        return SeatOf(new PlaneInstance(LoanerBuild(stock)), SortieOrder.LoanPlane(seat), Slug());
    }

    /// <summary>The build a <see cref="LoanerSeat"/> flies.</summary>
    public static CustomPlaneDef LoanerBuild(StockLoadouts? stock)
    {
        string node = StockAirframes.Node(Campaign.CoopPlanePool.StockAirframe);
        return SortieOrder.Loan(Mech3.InstantAction.Airframes.First(a => a.Node == node).Name, stock)!;
    }

    /// <summary>The co-op guests' seats of a Legends <paramref name="order"/> (<see cref="SortieOrder.Guests"/>), in join
    /// order, each with its picked loads and no pilot.</summary>
    public static List<CareerSeatSpec> GuestSeatsOf(CareerState career, SortieOrder order)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(order);
        return order.Guests.Select(s => SeatOf(s.Loan is { } loan ? new PlaneInstance(loan) : career.Planes[s.Plane], s.Plane, s.Fit())).ToList();
    }

    /// <summary><paramref name="sortie"/> with each of <paramref name="guests"/>, network seats in join order, in the spare at
    /// the same place of <paramref name="spares"/> (<see cref="GuestSpares"/>). The spares sit after the gang's own seats
    /// and the authored wingman's seat stays the gang's. A guest past the spares flies none.</summary>
    public static CareerSortieSpec SeatLegendsGuests(CareerSortieSpec sortie, IReadOnlyList<int> guests, IReadOnlyList<CareerSeatSpec> spares) =>
        sortie with
        {
            Seats = (sortie.Seats ?? Array.Empty<CareerSeatSpec>())
                .Concat(guests.Zip(spares, (guest, spare) => spare with { Pilot = null, Guest = guest })).ToList(),
        };

    /// <summary>Whether <paramref name="contract"/> flies an authored scenario. Its seats stay as authored, and its co-op
    /// guests fly seats added beside them (<see cref="SeatGuests"/>).</summary>
    public static bool AuthoredScenario(Contract? contract) => contract?.Scenario != null;

    /// <summary>Whether <paramref name="sortie"/> flies an authored scenario (<see cref="AuthoredScenario(Contract?)"/>).</summary>
    public static bool AuthoredScenario(CareerSortieSpec sortie) => sortie.Scenario != null;

    /// <summary>Why career seat <paramref name="seat"/> of <paramref name="sortie"/> takes no co-op guest, or null when it
    /// does. Only an AI wingman's seat takes one: never the captain's, a spare or a pilot duel's. A duel's wingman seats
    /// are its guests' alone, a loaner's included (<see cref="SeatGuests"/>), each met by an ace of its own. An authored
    /// scenario's seats stay as authored, its guests' added beside them.</summary>
    public static string? GuestRefusal(CareerSortieSpec sortie, int seat) =>
        (AuthoredScenario(sortie) ? ScenarioGuestRefusal : null) ?? GuestRefusal(sortie.Event, Math.Min(sortie.Wingmen, (sortie.Seats?.Count ?? 0) - 1), seat)
        ?? (sortie.Seats![seat].Guest != null ? Lines.Text("career_sortie.a_guest_already_flies") : null);

    /// <summary><see cref="GuestRefusal(CareerSortieSpec, int)"/> on a flight check's <paramref name="order"/> before its
    /// launch spec is built, which a page may ask every frame (phase 6 C23).</summary>
    public static string? GuestRefusal(SortieOrder order, int seat)
    {
        ArgumentNullException.ThrowIfNull(order);
        // A Legends order flies no contract; its guests take spares (GuestSpares), never its seats.
        return order.Contract is not { } contract ? Lines.Text("career_sortie.a_legends_guest_flies")
            : AuthoredScenario(contract) ? ScenarioGuestRefusal
            : GuestRefusal((int?)contract.Event, Math.Min(order.Wingmen, order.Seats.Count - 1), seat);
    }

    /// <summary>The refusal of both overloads by the sortie's event and wingman seats, before any guest is seated.</summary>
    public static string? GuestRefusal(int? sortieEvent, int wingmen, int seat) =>
        sortieEvent == (int)EventSortieKind.PilotDuel ? Lines.Text("career_sortie.a_duel_flies_no")
        : seat == 0 ? Lines.Text("career_sortie.the_captains_seat")
        : seat < 0 || seat > wingmen ? Lines.Text("career_sortie.no_wingmans_seat")
        : null;

    /// <summary><paramref name="sortie"/> with the guest at network seat <paramref name="guest"/> flying wingman seat
    /// <paramref name="seat"/>. The plane, build, damage, loads and pilot stay. The guest takes the pilot over, who earns
    /// the sortie's experience and rolls no injury (phase 6 C23). The pilot's skills ride on the
    /// seat for a later use on the guest's flying. A traitor in that seat turns no more. Throws on a seat
    /// <see cref="GuestRefusal"/> refuses.</summary>
    public static CareerSortieSpec SeatGuest(CareerSortieSpec sortie, int seat, int guest)
    {
        if (GuestRefusal(sortie, seat) is { } refusal)
        {
            throw new ArgumentException($"seat {seat} takes no guest: {refusal}", nameof(seat));
        }

        var seats = sortie.Seats!.ToList();
        int? pilot = seats[seat].Pilot?.Id;
        seats[seat] = seats[seat] with { Guest = guest };
        return sortie with { Seats = seats, Traitor = sortie.Traitor == pilot ? null : sortie.Traitor };
    }

    /// <summary>Each of <paramref name="guests"/>, network seats in join order, into the wingman seat
    /// <paramref name="seats"/> names at the same place, else the next one no guest flies. The host's guest-seat page
    /// offers a choice. Every guest flies but a pilot duel's: each one left flies one more wingman seat after the
    /// flying ones. A duel scenario's authored wingmen stay aboard. A relaunch spare a guest takes leaves the captain's.
    /// Its seat is the spare or loaner at the same place of <paramref name="spares"/> (<see cref="GuestSpares"/>), else a
    /// <see cref="LoanerSeat"/> on <paramref name="stock"/>, however many wingman seats that makes.</summary>
    public static CareerSortieSpec SeatGuests(CareerSortieSpec sortie, IReadOnlyList<int> guests, IReadOnlyList<int>? seats = null,
        IReadOnlyList<CareerSeatSpec>? spares = null, StockLoadouts? stock = null)
    {
        ArgumentNullException.ThrowIfNull(guests);
        var unseated = new List<int>();
        for (int i = 0; i < guests.Count; i++)
        {
            var spec = sortie;
            int seat = seats != null && i < seats.Count ? seats[i]
                : Enumerable.Range(1, Math.Max(0, sortie.Wingmen)).FirstOrDefault(s => GuestRefusal(spec, s) == null);
            if (seat > 0 && GuestRefusal(sortie, seat) == null)
            {
                sortie = SeatGuest(sortie, seat, guests[i]);
            }
            else
            {
                unseated.Add(guests[i]);
            }
        }

        // A pilot duel is two of the gang's pilots alone, and its mission spawns no wingman seat.
        if (sortie.Event == (int)EventSortieKind.PilotDuel || unseated.Count == 0)
        {
            return sortie;
        }

        // Before the spares and any wingman that stays aboard, so every guest's seat is among those the mission's slots count.
        var all = sortie.Seats ?? Array.Empty<CareerSeatSpec>();
        int flying = FlyingWingmen(sortie.Job, AuthoredScenario(sortie), sortie.Wingmen);
        int at = Math.Min(all.Count, 1 + flying);
        var added = unseated
            .Select((guest, i) => (spares != null && i < spares.Count ? spares[i] with { Pilot = null } : LoanerSeat(all.Count + i, stock)) with { Guest = guest }).ToList();
        var left = all.Skip(at).Where(s => added.All(a => a.Plane != s.Plane));
        return sortie with { Seats = all.Take(at).Concat(added).Concat(left).ToList(), Wingmen = sortie.Wingmen + added.Count };
    }

    /// <summary>Who flies a base defence of <paramref name="kind"/> at <paramref name="port"/> (B15), null for an ambush's
    /// raiders. The collectors are a security company drawn on the contract's <paramref name="seed"/>. The hunt is the port's
    /// law, else the law of a lawful port in <paramref name="heatRegion"/>, else none. Provisional, the user to confirm.</summary>
    public static string? DefenceFaction(DefenceKind kind, Port port, CareerRegion? heatRegion, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (kind == DefenceKind.Collectors)
        {
            var firms = Factions.Shipped.All.Where(f => f.Kind == FactionKind.SecurityCompany).ToList();
            return firms.Count == 0 ? null : firms[CareerDice.For(seed, CollectorsStream).Range(0, 0, firms.Count - 1)].Id;
        }

        return kind != DefenceKind.Hunt ? null
            : Heat.Lawful(port, Factions.Shipped) ? port.Nation
            : CareerPorts.All.FirstOrDefault(p => p.Region == heatRegion && Heat.Lawful(p, Factions.Shipped))?.Nation;
    }

    /// <summary>The gang's gunner's factor on its turrets' scatter on a base defence: 1 at skill 0, cut by
    /// <see cref="SortieTunes.GunnerScatterCutPerSkill"/> per point (zeppelin-travel decision 20).</summary>
    public static float GunnerScatter(int gunnerSkill, CareerTunes tunes) =>
        (float)Math.Max(0.0, 1.0 - (tunes.Sortie.GunnerScatterCutPerSkill * Math.Clamp(gunnerSkill, 0, CrewMember.MaxSkill)));

    /// <summary>Plane <paramref name="index"/> of a career as the seat a flight check hands the
    /// sortie: its build, zone damage, damaged parts and skins, with <paramref name="fit"/> loaded.</summary>
    public static CareerSeatSpec SeatOf(PlaneInstance plane, int index, LoadoutChoice? fit) =>
        new(index, plane.Build, Enum.GetValues<ArmourZone>().Select(plane.ZoneDamage).ToArray(), (int)plane.DamagedParts, fit,
            ShippedSkins: plane.ShippedSkins);

    /// <summary>The seats a new gang flies: each starting plane that can fly, in its starting wear,
    /// under the captain and the default pilots. Its guns load slug and its pylons
    /// nothing, since a new hold has no rockets (career-loop decision 36). Given <paramref name="wingmen"/>, the gang
    /// owns that many planes past the captain's, the last starting airframe repeated, each with a pilot of its own.</summary>
    public static IReadOnlyList<CareerSeatSpec> FreshGangSeats(StockLoadouts? stock, int? wingmen = null)
    {
        var tunes = CareerTunes.Default;
        var airframes = wingmen is { } count
            ? Enumerable.Range(0, count + 1).Select(i => tunes.Sortie.StartingAirframes[Math.Min(i, tunes.Sortie.StartingAirframes.Count - 1)])
            : tunes.Sortie.StartingAirframes;
        var gang = CareerState.New("flag", 0, airframes.Select((airframe, i) =>
            CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
        var noRockets = new LoadoutChoice();
        for (int pylon = 1; pylon <= LoadoutChoice.MaxPylon; pylon++)
        {
            noRockets.SetPylon(pylon, LoadoutChoice.None);
        }

        var fit = gang.Planes.Select((plane, i) => (plane, i)).Where(p => SortieOrder.Offered(p.plane)).ToList();
        var fliers = SortieOrder.DefaultPilots(gang, fit.Skip(1).Select(p => p.i).ToList()).Prepend(gang.Hands.Captain.Id).ToList();
        return fit.Select((p, seat) => SeatOf(p.plane, p.i, noRockets) with
        {
            // ⚠ The captain at 0: a launch off the flags flies the plane as it is.
            Pilot = gang.Hands.Crew.FirstOrDefault(c => c.Id == fliers[seat]) is { } flier
                ? flier.IsPilot ? SortieOrder.PilotOf(flier) : SortieOrder.PilotOf(flier) with { Skills = new int[CrewMember.StatCount] } : null,
        }).ToList();
    }

    /// <summary>A <c>--career-seed=</c> launch seated in <see cref="FreshGangSeats"/>, the captain in
    /// seat 0's plane over any <c>--plane=</c>, which a <c>--career-contract-seed=</c> launch keeps on its stock fit. The
    /// <c>--career-wingmen=</c>, <c>--career-own-zep=</c> and <c>--career-enemy-zep=</c> picks ride the sortie. Any other launch,
    /// or one already seated, unchanged. <paramref name="stock"/> is read only for a seed launch.</summary>
    public static SessionSpec SeatFreshGang(SessionSpec spec, Func<StockLoadouts?> stock)
    {
        if (spec.World.CareerSeed is not { } seed || spec.World.CareerSortie != null)
        {
            return spec;
        }

        int wingmen = WingmenOf(spec.World);
        var seats = FreshGangSeats(stock(), wingmen);
        var seated = spec.WithCareerSortie(Picked(SortieOf(SeedOffer(spec.World, seed), wingmen) with { Seats = seats }, spec.World));
        return seats.Count == 0 || (spec.World.CareerDirect && spec.Aircraft.PlaneNames.Count > 0) ? seated
            : seated.WithSeatedAircraft(StockAirframes.Node(seats[0].Build.Airframe), seats[0].Build, seats[0].Fit);
    }

    /// <summary>A <c>--career-seed=</c> or <c>--career-contract-seed=</c> launch whose <see cref="SeedOffer"/> is an air race, as the career board
    /// launches one: the <see cref="RaceSpec(SessionSpec, Contract, string, LoadoutChoice?, CustomPlaneDef?, CareerTunes, IReadOnlyList{CareerSeatSpec}?)"/>
    /// of the wing <see cref="SeatFreshGang"/> seats, for no stake. Any other launch is unchanged. ⚠ Resolve it before the launch seats its
    /// field, since the wingmen and rivals are the race's bots.</summary>
    public static SessionSpec SeedRace(SessionSpec spec, Func<StockLoadouts?> stock)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec is not { Kind.Fly: true, World.CareerSeed: { } seed } || SeedOffer(spec.World, seed) is not { Job: JobType.AirRace } race)
        {
            return spec;
        }

        if (spec.World.CareerOwnZep is { } own)
            Log.Warn("core", $"--career-own-zep={own}: an air race flies no gang hull");
        if (spec.World.CareerWingmanSkill is { } skill)
            Log.Warn("core", $"--career-wingman-skill={skill}: an air race's wingmen fly at the rivals' skill");
        if (spec.Aircraft.Players > 1)
            Log.Warn("core", $"--players={spec.Aircraft.Players}: an air race seats the captain alone on this machine");
        var seated = SeatFreshGang(spec, stock);
        var wing = seated.World.CareerSortie!.Value;
        var captain = seated.Aircraft;
        return RaceSpec(spec, race, captain.PlaneName, captain.MenuLoadouts.ElementAtOrDefault(0), captain.MenuCustomPlanes.ElementAtOrDefault(0),
            CareerTunes.Default, wing.Seats).WithCareerRace(secondChances: true, wing.Sky, wing.Weather, wing);
    }

    /// <summary>What a person's plane gains from its pilot's six <paramref name="ratings"/> (<see cref="CareerSortieSpec.FeltRatings"/>).
    /// A point gives a ninth of <see cref="SortieTunes.FullPilotBonus"/>, and the marker's reading has a table of its own.
    /// <see cref="PilotBonus.None"/> for no ratings, or for none above 0. Traits are not felt.</summary>
    public static PilotBonus BonusOf(IReadOnlyList<int>? ratings, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        if (ratings == null || ratings.All(r => r <= 0))
        {
            return PilotBonus.None;
        }

        var full = tunes.Sortie.FullPilotBonus;
        float At(PilotSkill skill, float value, float none = 1f) => none + ((value - none) * Math.Clamp(ratings[(int)skill], 0, CrewMember.MaxSkill) / CrewMember.MaxSkill);
        return new PilotBonus
        {
            Scatter = At(PilotSkill.DeadEye, full.Scatter),
            FlashSeconds = At(PilotSkill.DeadEye, full.FlashSeconds),
            FireRate = At(PilotSkill.QuickDraw, full.FireRate),
            Turn = At(PilotSkill.NaturalTouch, full.Turn),
            TopSpeed = At(PilotSkill.NaturalTouch, full.TopSpeed),
            HitShake = At(PilotSkill.SteadyHand, full.HitShake),
            AimCatchup = At(PilotSkill.SteadyHand, full.AimCatchup),
            NitroSeconds = At(PilotSkill.Constitution, full.NitroSeconds),
            Injury = At(PilotSkill.Constitution, full.Injury),
            SonicSeconds = At(PilotSkill.Constitution, full.SonicSeconds),
            Dodge = At(PilotSkill.SixthSense, full.Dodge, 0f),
            StatusStep = tunes.Sortie.SixthSenseStatusSteps[Math.Clamp(ratings[(int)PilotSkill.SixthSense], 0, CrewMember.MaxSkill)],
        };
    }

    /// <summary>A wingman's nine original stats from its pilot. Each of the six tabletop stats sets the AI stat of its
    /// name; the hidden three set the other three. A pilot without hidden stats, a rolled ace,
    /// flies DareDevil at its SteadyHand, StunRecovery at its Constitution and the tunes' Talker. A Gunslinger adds its
    /// tunes to DeadEye and QuickDraw, capped at 9.</summary>
    public static AiSkillVector SkillsOf(CareerPilotSpec pilot, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(pilot);
        ArgumentNullException.ThrowIfNull(tunes);
        int Skill(PilotSkill skill, int bonus = 0) => Math.Clamp(pilot.Skills[(int)skill] + bonus, 0, 9);
        bool gunslinger = ((PilotTraits)pilot.Traits).HasFlag(PilotTraits.Gunslinger);
        var hidden = CrewMember.HiddenOf(pilot.Skills, pilot.Hidden, tunes);
        return new AiSkillVector
        {
            DeadEye = Skill(PilotSkill.DeadEye, gunslinger ? tunes.GunslingerDeadEyeBonus : 0),
            QuickDraw = Skill(PilotSkill.QuickDraw, gunslinger ? tunes.GunslingerQuickDrawBonus : 0),
            NaturalTouch = Skill(PilotSkill.NaturalTouch),
            SteadyHand = Skill(PilotSkill.SteadyHand),
            SixthSense = Skill(PilotSkill.SixthSense),
            Constitution = Skill(PilotSkill.Constitution),
            DareDevil = hidden.DareDevil,
            StunRecovery = hidden.StunRecovery,
            Talker = hidden.Talker,
        };
    }

    /// <summary>The sites of <paramref name="chapter"/> over its campaign missions and its Instant
    /// Action mission, before the land filter. <paramref name="chapterZrdr"/> is its reader scope.</summary>
    public static SiteCatalogue HarvestSites(string chapter, ZrdrSet root, ZrdrSet chapterZrdr, Func<string, string, ZrdrSet> missionZrdr) =>
        SiteCatalogue.Harvest(chapterZrdr, CampaignSequence.Load(root)
            .Where(m => string.Equals(m.ChapterFolder, chapter, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.MissionFolder.ToUpperInvariant())
            .Append(CareerDirector.HostMission)
            .Select(mission => (mission, missionZrdr(chapter, mission)))
            .ToList());

    /// <summary>The same sites read off <paramref name="data"/>'s install.</summary>
    public static SiteCatalogue HarvestSites(string chapter, Spec.GameData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return HarvestSites(chapter, data.Zrdr, data.LoadChapter(chapter, CareerDirector.HostMission).ChapterZrdr, data.LoadMissionZrdr);
    }

    /// <summary><paramref name="mission"/> with its rolled ambush in <paramref name="target"/>'s planes when <paramref name="ambush"/>.
    /// On a generated stage its start and every aircraft are lifted clear of <paramref name="grid"/>'s ground (<see cref="GeneratedSites.Lift"/>).
    /// A chapter stage, with no grid, keeps the generator's heights.</summary>
    public static MissionSpec Lifted(MissionSpec mission, GeneratedWorld.Grid? grid, bool ambush, string? target = null)
    {
        MissionSpec Up(MissionSpec m) => grid == null ? m : GeneratedSites.Lift(m, grid);

        // Lifted before the ambush is added too, so it waits above the lifted start.
        return ambush ? Up(MissionGenerator.WithAmbush(Up(mission), target: target)) : Up(mission);
    }

    /// <summary>How many of a client hull's gas bags must stand (full-board decision 13). It is lost when
    /// half its bags, rounded up, are down, on every world, whatever its record's <c>num_healthy_required</c>.</summary>
    public static int ClientRequired(int bags) => Math.Min(bags, bags - ((bags + 1) / 2) + 1);

    /// <summary>Whether a ground defence is lost: more than <see cref="SortieTunes.GroundDefenceLossShare"/> of its
    /// <paramref name="buildings"/> are <paramref name="down"/>, flak not counted (B19). A site with none standing is never lost.</summary>
    public static bool SiteLost(int buildings, int down, CareerTunes tunes) =>
        buildings > 0 && down > buildings * tunes.Sortie.GroundDefenceLossShare;

    /// <summary>Whether the reserve comes in now. A timed reserve comes at its delay or once the first
    /// wave is all down, whichever is first. The others are the first target destroyed and, on a base
    /// defence, half the first wave down, and on a smuggling run its first alert.</summary>
    internal static bool ReserveDue(MissionSpec mission, float elapsed, bool firstWaveDown, bool targetDown, bool firstWaveHalfDown = false, bool alerted = false) =>
        mission.ReserveTrigger switch
        {
            ReserveTrigger.TimeElapsed => elapsed >= mission.ReserveDelaySeconds || firstWaveDown,
            ReserveTrigger.HalfFirstWaveDown => firstWaveHalfDown || firstWaveDown,
            ReserveTrigger.Alert => alerted,
            _ => targetDown,
        };

    /// <summary>Whether reserve <paramref name="stage"/> joins now. A stage with its own <see cref="MissionSpec.StageJoins"/> entry counts from the
    /// mission start, and a half- or all-down waits for the wave it names to have joined. Any other stage waits for the stage before to have joined.
    /// It is then <see cref="ReserveDue"/> counted from that join in <paramref name="joined"/>, all 0 for stage 0. The delay runs from it,
    /// and a target or alert must come after it. Past stage 0 the wave before all down releases on every trigger. <paramref name="joined"/> holds
    /// every released stage's sim second, targets destroyed and alerts at its join.</summary>
    internal static bool StageDue(MissionSpec mission, int stage, IReadOnlyList<(EnemyFlight Flight, bool Down)> enemies,
        IReadOnlyDictionary<int, (float At, int Targets, int Alerts)> joined, float elapsed, int targets, int alerts)
    {
        (int Count, int Down) Wave(int s)
        {
            int count = 0, down = 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                var (flight, isDown) = enemies[i];
                if (s < 0 ? flight.Wave == EnemyWave.Initial : flight.Wave == EnemyWave.Reserve && flight.Stage == s)
                {
                    count++;
                    down += isDown ? 1 : 0;
                }
            }

            return (count, down);
        }

        if (stage < mission.StageJoins.Count && mission.StageJoins[stage] is { } own)
        {
            var (count, down) = Wave(own.AfterStage);
            bool joinedYet = own.AfterStage < 0 || joined.ContainsKey(own.AfterStage);
            return own.When switch
            {
                WaveJoinWhen.MissionStart => true,
                WaveJoinWhen.TimeElapsed => elapsed >= own.DelaySeconds,
                WaveJoinWhen.WaveHalfDown => joinedYet && count > 0 && down * 2 >= count,
                WaveJoinWhen.WaveAllDown => joinedYet && count > 0 && down == count,
                WaveJoinWhen.FirstTargetDestroyed => targets > 0,
                _ => alerts > 0,
            };
        }

        var from = (At: 0f, Targets: 0, Alerts: 0);
        if (stage > 0 && !joined.TryGetValue(stage - 1, out from))
        {
            return false;
        }

        var (before, gone) = Wave(stage - 1);
        bool allDown = before > 0 && gone == before;
        return (stage > 0 && allDown) || ReserveDue(mission, elapsed - from.At, allDown, targets > from.Targets, before > 0 && gone * 2 >= before, alerts > from.Alerts);
    }

    /// <summary>Why a downed captain is offered no relaunch (zeppelin-travel decision 15), or null when one is. The
    /// refusals: a duel, no gang zeppelin, the one relaunch used, no fit spare, a killed or badly hurt roll at the down.</summary>
    internal static string? RelaunchRefusal(bool zeppelin, bool used, int spares, InjuryOutcome injury, bool duel = false) =>
        duel ? Lines.Text("career_sortie.a_duel_allows_no")
        : !zeppelin ? Lines.Text("career_sortie.no_zeppelin_on_the")
        : used ? Lines.Text("career_sortie.the_relaunch_is_used")
        : spares == 0 ? Lines.Text("career_sortie.no_fit_spare_plane")
        : injury == InjuryOutcome.Killed ? Lines.Text("career_sortie.the_captain_is_killed")
        : injury == InjuryOutcome.BadlyHurt ? Lines.Text("career_sortie.the_captain_is_badly")
        : null;

    // A Legends seat's loads until C22's page picks them: slug in the guns and nothing on the pylons.
    private static LoadoutChoice Slug()
    {
        var slug = new LoadoutChoice();
        for (int pylon = 1; pylon <= LoadoutChoice.MaxPylon; pylon++)
        {
            slug.SetPylon(pylon, LoadoutChoice.None);
        }

        return slug;
    }

    // A base defence is raised round the mooring, so a gang hull set elsewhere takes the raid, the start and the allies with it.
    private static MissionSpec Moved(MissionSpec s, Vector3 by) => by == Vector3.Zero ? s : s with
    {
        Centre = s.Centre + by,
        PlayerStart = s.PlayerStart + by,
        Enemies = s.Enemies.Select(e => e with { Position = e.Position + by }).ToList(),
        ThirdParties = s.ThirdParties.Select(e => e with { Position = e.Position + by }).ToList(),
    };

    // The wingman seats of a duel or an authored scenario that fly before SeatGuests adds the guests' seats. A duel scenario's
    // slots count its guests alone (MissionGenerator's duel), so its authored wingmen stay aboard.
    private static int FlyingWingmen(int job, bool authored, int wingmen) => authored && job == (int)JobType.Duel ? 0 : wingmen;

    // The wingmen a seed launch flies: --career-wingmen='s, no more than a sortie takes, else a new gang's one.
    private static int WingmenOf(WorldSpec spec) => Math.Clamp(spec.CareerWingmen ?? SeedWingmen, 0, MissionGenerator.MaxWingmen);

    // The launch's own and enemy hull picks on sortie. A class the catalogue lacks, or a fitting the cargo hull lacks, warns and is dropped.
    private static CareerSortieSpec Picked(CareerSortieSpec sortie, WorldSpec world)
    {
        var classes = ZeppelinCatalogue.Shipped.Classes;
        string? Known(string? name, string flag)
        {
            if (name == null || classes.ContainsKey(name))
                return name;
            Log.Warn("core", $"{flag}={name} is no zeppelin class ({string.Join(", ", classes.Keys.Order(StringComparer.Ordinal))}), ignoring it");
            return null;
        }

        string? enemy = Known(world.CareerEnemyZep, "--career-enemy-zep");
        string? fitting = world.CareerEnemyFitting;
        if (fitting != null && (enemy != CargoHull.Node || !CargoHull.FittingNames.Contains(fitting)))
        {
            Log.Warn("core", $"--career-enemy-zep={world.CareerEnemyZep},{fitting}: only {CargoHull.Node} takes a fitting ({string.Join(", ", CargoHull.FittingNames)}), ignoring it");
            fitting = null;
        }

        if (enemy != null && HullChoice.RolesOf((JobType)sortie.Job, sortie.Threat).Count == 0)
            Log.Warn("core", $"--career-enemy-zep={enemy}: a {(JobType)sortie.Job} flies no client or enemy hull");
        return sortie with { ZeppelinClass = Known(world.CareerOwnZep, "--career-own-zep") ?? sortie.ZeppelinClass, HullClass = enemy, HullFitting = fitting };
    }
}
