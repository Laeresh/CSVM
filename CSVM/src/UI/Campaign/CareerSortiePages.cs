using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Overlays;
using CSVM.Utils;

namespace CSVM.UI.Campaign;

/// <summary>
/// One contract's way to FLY, between the career's contract board and the launch. It holds the
/// generated sortie and the chapter map it is drawn over. It holds each seat's plane and loads as the
/// flight check and ammo selection edit them. Engine-free; <see cref="Open"/> reads the game data once per FLY.
/// </summary>
public sealed class CareerSortieDraft
{
    /// <summary>The logbook chart's sheet, committed under a name the editor does not import. Its deckled shape is the
    /// sibling <c>.mask.png.bin</c>.</summary>
    public const string ChartArt = "res://data/career_map_chart.jpg.bin";

    // TUNE. Inside the dark border of the sheets' chart frame, measured off C2's sheet on a 1600x1200 briefing. Wider and
    // taller than the pause screen's 573x500 crop, whose strips would show the chapter's own map round a generated one.
    internal static readonly EscapeRect ChartFrame = new(213, 19, 780, 580);

    // TUNE. A crossing's world window spans twice this times the fight's span.
    private const float OpenSeaMargin = 0.6f;

    // The fight's depth counts this much over its width: the briefing's band shows some three quarters of the frame's height.
    private const float OpenSeaDepth = 1.4f;

    // The campaign briefing board's authored size, which a story mission's map and reveal are placed on.
    private const int StoryWidth = 800;
    private const int StoryHeight = 600;

    // TUNE. A crossing's chart: plain open Pacific off the logbook chart's art, in its pixels. It is as tall for its width as
    // the chart frame.
    private static readonly BoardCrop OpenSeaCrop = new(250, 150, 500, 495);

    // The last contract's generated world, solved and its map drawn off the main thread, so a briefing re-entered solves nothing.
    private static (ulong Seed, GeneratedStage Stage, System.Threading.Tasks.Task<(SeamTiles? Tiles, GeneratedWorld.Grid? Grid)> World)? _world;

    private readonly Func<string, int> _cluster;
    private readonly Func<string, WeaponDef?>? _weapon;

    // The seats the draft opened with, the gang's; an act's guests' come after them.
    private readonly int _gangSeats;

    private CustomPlaneDef? _loaner;

    /// <summary>A draft over <paramref name="career"/>'s active contract. <paramref name="cluster"/>
    /// answers a weapon id's cluster size, 0 for an unknown one, and <paramref name="weapon"/> its data. A duel seats the
    /// captain alone until co-op guests join (<see cref="SeatDuelGuests"/>). The draft is of <paramref name="contract"/>, else the active one.
    /// With <paramref name="story"/> it is the running Legends act's next mission instead (C22), with no contract. With
    /// <paramref name="loans"/> (<see cref="SortieOrder.Loans"/>) it seats exactly a scenario's seats, a loan seat on its build.
    /// An air race's <paramref name="course"/> is its start and gates.</summary>
    public CareerSortieDraft(CareerFeature career, MissionSpec? mission, EscapeMap? map, Func<string, int> cluster, BoardPicture? chart = null,
        Contract? contract = null, Func<string, WeaponDef?>? weapon = null, LegendsBriefing? story = null, IReadOnlyList<CustomPlaneDef?>? loans = null,
        IReadOnlyList<(float X, float Z)>? course = null)
    {
        Career = career ?? throw new ArgumentNullException(nameof(career));
        Mission = mission;
        Map = map;
        Course = course;
        Chart = chart;
        Story = story;
        _cluster = cluster ?? throw new ArgumentNullException(nameof(cluster));
        _weapon = weapon;
        Contract = story != null ? null : contract ?? State.Jobs.ActiveContract;
        Loans = loans;
        Seats = loans?.Count ?? (story != null ? (story.Wingman ? 2 : 1) : Contract?.Job == JobType.Duel ? 1 : SortieOrder.MaxSeats);
        Stake = Math.Min(State.Tunes.AirRaceStakeStep, State.Jobs.MaxStake);
        // A loan seat names its loan, never a gang plane; the gang's planes fill the open seats in their default order.
        var open = new Queue<int>(SortieOrder.DefaultPlanes(State, loans?.Count(l => l == null) ?? Seats));
        var planes = Enumerable.Range(0, Seats).Select(s => loans?[s] != null ? SortieOrder.LoanPlane(s) : open.TryDequeue(out int p) ? p : (int?)null)
            .TakeWhile(p => p != null).Select(p => p!.Value).ToList();
        var paired = SortieOrder.DefaultPilots(State, planes.Skip(1).Where(p => p >= 0).ToList());
        var spare = new Queue<int>(State.Hands.Crew.Where(c => c.IsPilot && c.IsFit && !paired.Contains(c.Id)).Select(c => c.Id));
        int next = 0;
        var fliers = planes.Skip(1).Select(p => p >= 0 ? paired[next++] : spare.TryDequeue(out int id) ? id : (int?)null).Prepend(State.Hands.Captain.Id).ToList();
        Picks = new List<SeatPick>();
        for (int seat = 0; seat < planes.Count; seat++)
        {
            Picks.Add(Kept(planes[seat], Picks) with { Pilot = fliers[seat] });
        }

        _gangSeats = Picks.Count;
    }

    /// <summary>A scenario's seats (<see cref="SortieOrder.Loans"/>): a loaned build where the scenario fixes the plane, null where the
    /// gang picks. Null for a contract's sortie, which seats the gang's planes alone.</summary>
    public IReadOnlyList<CustomPlaneDef?>? Loans { get; }

    public CareerFeature Career { get; }

    public CareerState State => Career.Current ?? throw new InvalidOperationException("no career is open");

    /// <summary>The contract the sortie flies, which its debrief matches (C36); null with none taken or for a Legends mission.</summary>
    public Contract? Contract { get; }

    /// <summary>The Legends mission the draft flies and its original briefing (C22), null for a contract's.</summary>
    public LegendsBriefing? Story { get; }

    /// <summary>The most seats the draft opens with: the captain and, where the story mission authors one, a wingman. A duel
    /// opens with the captain alone (<see cref="SeatDuelGuests"/>); any other draft with <see cref="SortieOrder.MaxSeats"/>.</summary>
    public int Seats { get; }

    /// <summary>The generated sortie, or null where the chapter's sites could not be read.</summary>
    public MissionSpec? Mission { get; }

    /// <summary>An air race's start and gates in world X and Z, which stand in for a mission's marks; null for any other sortie.</summary>
    public IReadOnlyList<(float X, float Z)>? Course { get; }

    /// <summary>The chapter dialog's map window the briefing draws, or null with no data.</summary>
    public EscapeMap? Map { get; }

    /// <summary>A generated world's rendered map, drawn over <see cref="Map"/>'s chart window, whose world window it
    /// fills; null over a chapter.</summary>
    public BoardPicture? Chart { get; }

    /// <summary>Each seat's pick, seat 0 the captain's.</summary>
    public List<SeatPick> Picks { get; }

    /// <summary>The seat ammo selection edits.</summary>
    public int AmmoSeat { get; set; }

    /// <summary>The stake an air race launches on, <see cref="StepStake"/>'s; the launch places it (<see cref="Jobs.PlaceStake"/>).</summary>
    public int Stake { get; private set; }

    /// <summary>Where the sortie's chart is, its title card's name: a crossing's trip, a generated world's place, else the
    /// port flying the chapter's world. Null with no contract or no such port.</summary>
    public string? ChartName => Story is { } story ? Port(story.Mission.ChapterFolder)
        : Contract is not { } c ? null
        : OpenSea(Mission) ? HeldTrip(State) ?? Lines.Text("career_sortie.open_sea")
        : CareerPorts.PlaceOf(c.Generated) ?? Port(CareerSorties.ChapterOf(c));

    /// <summary>The briefing's lines: the employer's story alone where the prose pool has one. Else the generated text in
    /// the campaign's manner without its objectives, which the slip lists with <see cref="Sides"/> (F72). Over a generated
    /// world, the place comes second. The last says whether the gang's zeppelin is on the map, near the mooring.</summary>
    public IReadOnlyList<string> Briefing
    {
        get
        {
            if (Story is { } story)
            {
                return story.Objectives;
            }

            if (Contract is { Job: JobType.AirRace } race)
            {
                return CareerBriefing.RaceLines(race, State.Tunes);
            }

            if (Mission == null)
            {
                return new[] { Lines.Text("career_sortie.no_sortie_could_be") };
            }

            // The employer's story says the job, its sides and where to go, so it stands alone. A scenario's own briefing
            // (CareerBriefing.Lines) stands instead of it.
            if (Contract is { Scenario: null } c && Pitch(c) is { } pitch)
            {
                return new[] { pitch };
            }

            // The objectives' lines close CareerBriefing's text, one each.
            var lines = CareerBriefing.Lines(Mission, Contract?.Generated is { } stage ? BiomeProfile.Named(stage.Biome)?.Sortie : null).SkipLast(Mission.Objectives.Count).ToList();
            if (CareerPorts.PlaceOf(State.Jobs.ActiveContract?.Generated) is { } place)
            {
                lines.Insert(1, Lines.Format("career_sortie.over_place", place));
            }

            if (Mission.Zeppelin != null)
            {
                lines.Add(Lines.Text("career_sortie.zeppelin_near"));
            }

            return lines;
        }
    }

    /// <summary>Who the sortie is flown for and against, by name, either null where the contract names none (C23). A base
    /// defence or an ambush names whoever the launch sends (B15).</summary>
    public (string? Employer, string? Target) Sides
    {
        get
        {
            if (State.Jobs.ActiveContract is not { } c)
            {
                return (null, null);
            }

            string? target = c.TargetFaction ?? (c.Job == JobType.Defence
                ? CareerSorties.DefenceFaction(State.Jobs.PendingDefenceKind, State.Jobs.PendingDefence ?? State.Voyage.Moored, State.Notoriety.HeatRegion, c.Seed)
                : null);
            string? Name(string? id) => id == null ? null : Factions.Shipped.Of(id)?.Name ?? id;
            return (c.Tip ? CareerProse.Shipped.SourceOf(c) : Name(c.EmployerFaction), Name(target));
        }
    }

    // Each AmmoKind's abbreviation, the game's IDS_AMMOABBRNAME (langui 3365).
    private static string[] GunShort => new[] { Lines.Text("career_sortie.slug"), Lines.Text("career_sortie.dd"), Lines.Text("career_sortie.ap"), Lines.Text("career_sortie.ex") };

    // The loaned build by seat: a scenario's, or an act's guest's loaner on every seat. Null for neither.
    private IReadOnlyList<CustomPlaneDef?>? Builds => Loans ?? (Story == null ? null
        : Enumerable.Repeat(_loaner ??= CareerSorties.LoanerBuild(Career.Stock), Picks.Count + 1).ToList());

    /// <summary>The draft for <paramref name="career"/>'s active contract, or a settled <paramref name="flown"/> one for the
    /// debrief's pose, on <paramref name="chapter"/> or else the contract's world. The chapter's sites are harvested from its
    /// missions' readers and filtered to land, as the session does. The map is the chapter dialog whose window holds the most
    /// of the sortie's marks. Over the contract's generated world the sites are its ground's, as a launch's, and the rendered
    /// map fills the borrowed chapter's sheet's chart frame. Its first solve is kept on the contract, so the flight lays the grid shown.</summary>
    public static CareerSortieDraft Open(CareerFeature career, Spec.GameData data, string? chapter = null, Contract? flown = null)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(data);
        var contract = flown ?? career.Current?.Jobs.ActiveContract ?? throw new InvalidOperationException("no contract taken");
        var stage = contract.Generated;
        string world = stage != null ? CareerSorties.ChapterOf(contract) : chapter ?? CareerSorties.ChapterOf(contract);
        MissionSpec? mission = null;
        EscapeMap? map = null;
        BoardPicture? chart = null;
        IReadOnlyList<(float X, float Z)>? course = null;
        Func<string, int> cluster = _ => 0;
        Func<string, WeaponDef?>? weapon = null;
        try
        {
            IReadOnlyList<(float X, float Z)>? Points() => mission != null ? MarksAndStart(mission) : course;
            var aces = contract.Job is JobType.Bounty or JobType.Duel ? AceNames.Load() : null;
            var ace = career.Current!.Rivals.Target(contract, career.Current.Week)?.Spec;
            // A settled defence no longer pends, so a flown one met on the way says so itself.
            var defence = contract.OnTheWay ?? career.Current.Jobs.PendingDefenceKind;
            var harvested = CareerSorties.HarvestSites(world, data.Zrdr,
                data.LoadChapter(world, CareerDirector.HostMission).ChapterZrdr, data.LoadMissionZrdr);

            // A race generates no mission, so its course's start and gates choose the sheet and centre the window. With
            // none loaded the window stands mid-frame. Only a real harvest reads the course, which goes through Godot.
            if (contract.Job == JobType.AirRace)
            {
                // shortcut: shipped courses alone, so a game-folder course centres nothing; pass the launch's library in if a dropped-in course's chart must centre.
                var race = harvested.GroundCandidates.Count > 0 && CareerSorties.RaceFile(contract.Chapter, contract.Seed, contract.Generated) is { } file
                    ? new Flight.Modes.CourseLibrary(Flight.Modes.CourseLibrary.ShippedRoot, null).Load(file.Folder, file.Name, out _)
                    : null;
                course = race == null ? Array.Empty<(float, float)>()
                    : race.Gates.Select(g => (g.Position.X, g.Position.Z)).Prepend((race.Start.Position.X, race.Start.Position.Z)).ToList();
            }
            if (stage != null)
            {
                var (tiles, solved) = World(contract)!.GetAwaiter().GetResult();
                var grid = solved ?? throw new InvalidOperationException($"no {stage.Biome} tile set fits the generated world");
                if (stage.Grid == null)
                {
                    career.KeepGrid(grid.Saved);
                }

                mission = CareerSorties.Generate(world, contract, GeneratedSites.From(grid, hulls: harvested.Zeppelins), MissionGenerator.MaxWingmen, aces, ace, defence);
                if (Points() is { } points && GeneratedMap.Ensure(tiles!, grid) is { } file)
                {
                    (map, chart) = GeneratedChart(MapFor(data.Zrdr, world, points)?.Bitmap, file, GeneratedMap.ExtentOf(grid));
                }
            }
            else
            {
                // Only a real harvest reads the committed land file, which goes through Godot.
                var catalogue = harvested.GroundCandidates.Count > 0
                    ? CareerLandSites.Load().OnLand(world, harvested)
                    : harvested;
                mission = CareerSorties.Generate(world, contract, catalogue, MissionGenerator.MaxWingmen, aces, ace, defence);
                (map, chart) = OpenSea(mission) ? OpenSeaChart(mission!) : (Points() is { } points ? MapFor(data.Zrdr, world, points) : null, null);
            }

            if (mission?.Job == JobType.Exhibition && data.LoadChapter(world, CareerDirector.HostMission).Gamez is { } gamez
                && StuntMission.Load(gamez, data.LoadMissionZrdr(world, CareerDirector.HostMission), data.Messages) is { } show)
            {
                mission = UniqueContracts.WithZones(mission, show.Zones.Select(z => z.Position).ToList());
            }

            var weapons = WeaponDefs.Load(data.Zrdr);
            cluster = id => weapons.Get(id)?.ClusterSize ?? 0;
            weapon = weapons.Get;
        }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException
            or InvalidOperationException or System.Text.Json.JsonException)
        {
            Utils.Log.Warn("ui", $"career: no briefing for {contract.Job} seed {contract.Seed} ({e.Message})");
        }

        return new CareerSortieDraft(career, mission, map, cluster, chart, contract, weapon, loans: SortieOrder.Loans(contract, career.Stock), course: course);
    }

    /// <summary>Starts solving <paramref name="contract"/>'s generated world off the main thread, so its briefing opens
    /// without the wait. Nothing for a contract over an original world.</summary>
    public static void Warm(Contract? contract) => World(contract);

    /// <summary>The draft for the running Legends act's next mission (C22): its <c>cm_sequence</c> entry and its long name
    /// off <paramref name="strings"/>. Its original briefing comes too: the map, the reveal run to its end, the objectives
    /// note. Where the install holds its narration wav, the briefing that plays it comes as well (#474). A briefing the data lacks
    /// leaves the bare paper and the captain alone. A debrief passes the <paramref name="flown"/> mission's seq, as the
    /// act has moved on.</summary>
    public static CareerSortieDraft OpenLegends(CareerFeature career, Spec.GameData data, UiStrings? strings = null, int? flown = null)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(data);
        int seq = flown ?? career.Current?.Legends.Running?.NextMission ?? throw new InvalidOperationException("no act running");
        var story = new LegendsBriefing(new CampaignMission(seq, string.Empty, 0, 0, string.Empty, false), LegendsBriefing.NameOf(strings, seq), string.Empty, Array.Empty<string>(),
            Array.Empty<BoardPicture>(), Array.Empty<BoardStroke>());
        Func<string, int> cluster = _ => 0;
        Func<string, WeaponDef?>? weapon = null;
        try
        {
            if (CampaignSequence.Load(data.Zrdr).Where(m => m.Seq == seq).Select(m => (CampaignMission?)m).FirstOrDefault() is { } entry)
            {
                story = story with { Mission = entry };
            }

            if (CampaignBriefing.Load(data, data.Messages, data.Sounds, seq) is { State: { } state } briefing)
            {
                // The end state, run with no marker holding it: the authored composition the later steps show.
                var reveal = new BriefingReveal(state.Steps, Array.Empty<double>());
                for (int i = 0; i < 4000 && !reveal.Complete; i++)
                {
                    reveal.Advance(0.25);
                }

                var (pictures, strokes) = LegendsBriefing.Frame(reveal);
                story = story with
                {
                    Background = state.Background,
                    Objectives = briefing.Objectives.Select(o => o.Text).ToList(),
                    Pictures = pictures,
                    Strokes = strokes,
                    // Without its wav the briefing has no cue points to time the reveal, so it keeps the end state.
                    Playing = briefing.Reveal != null && data.Sounds?.ReadWavBytes(briefing.NarrationWav) != null ? briefing : null,
                };
            }

            var weapons = WeaponDefs.Load(data.Zrdr);
            cluster = id => weapons.Get(id)?.ClusterSize ?? 0;
            weapon = weapons.Get;
        }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException
            or InvalidOperationException or System.Text.Json.JsonException)
        {
            Utils.Log.Warn("ui", $"career: no briefing for Legends mission {seq} ({e.Message})");
        }

        return new CareerSortieDraft(career, null, null, cluster, weapon: weapon, story: story);
    }

    /// <summary>A generated world's chart inside the frame of chapter <paramref name="sheet"/>, whose bitmap the briefing
    /// draws under it. The window is the world's middle at one scale filling the frame. The map <paramref name="file"/>,
    /// north up over the whole world and <paramref name="pixels"/> wide, is cropped to that window there. A grid's own
    /// <paramref name="world"/> extent (<see cref="GeneratedMap.ExtentOf"/>) stands in for the default world's, whose centre an island's is not.</summary>
    public static (EscapeMap Map, BoardPicture Chart) GeneratedChart(string? sheet, string file, Godot.Rect2? world = null, int pixels = GeneratedWorld.ChunksPerSide * GeneratedMap.TilePixels)
    {
        var clip = ChartFrame;
        var extent = world ?? GeneratedMap.Extent;
        float metresPerPixel = extent.Size.X / Math.Max(clip.Width, clip.Height);
        var centre = extent.GetCenter();
        int left = (int)MathF.Round(centre.X - (clip.Width * metresPerPixel / 2f));
        int top = (int)MathF.Round(centre.Y - (clip.Height * metresPerPixel / 2f));
        int right = (int)MathF.Round(centre.X + (clip.Width * metresPerPixel / 2f));
        int bottom = (int)MathF.Round(centre.Y + (clip.Height * metresPerPixel / 2f));

        // The window authors -z, so its rows run from the map's top, the low z edge, downwards.
        var map = new EscapeMap(sheet ?? string.Empty, new BriefingPoint(clip.X0, clip.Y0), clip, new EscapeRect(left, -top, right, -bottom));
        var (x0, y0) = GeneratedMap.MapPixel(extent, left, top, pixels);
        var (x1, y1) = GeneratedMap.MapPixel(extent, right, bottom, pixels);
        var chart = new BoardPicture(new BoardArt(BoardArtLibrary.Loose, file), clip.X0, clip.Y0, Width: clip.Width, Height: clip.Height,
            Crop: new BoardCrop(x0, y0, x1 - x0, y1 - y0));
        return (map, chart);
    }

    /// <summary>A crossing's chart: open Pacific off the logbook chart's art in the sheets' chart frame, its world window
    /// round the start and the raiders. The fight's world is no chapter's sheet, so none is borrowed.</summary>
    public static (EscapeMap Map, BoardPicture Chart) OpenSeaChart(MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        var points = Marks(mission).Append((mission.PlayerStart.X, mission.PlayerStart.Z)).ToList();
        float x0 = points.Min(p => p.X), x1 = points.Max(p => p.X), z0 = points.Min(p => p.Z), z1 = points.Max(p => p.Z);
        float half = OpenSeaMargin * Math.Max(x1 - x0, (z1 - z0) * OpenSeaDepth), cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f;
        var clip = ChartFrame;
        var world = new EscapeRect((int)(cx - half), (int)-(cz - half), (int)(cx + half), (int)-(cz + half));
        return (new EscapeMap(string.Empty, new BriefingPoint(clip.X0, clip.Y0), clip, world),
            new BoardPicture(new BoardArt(BoardArtLibrary.Loose, ChartArt), clip.X0, clip.Y0, Width: clip.Width, Height: clip.Height, Crop: OpenSeaCrop));
    }

    /// <summary>Where the briefing's marks go, in world X and Z: a strike's targets, every other job's
    /// first wave and waypoints. A bounty's ace leads it; an assault's zeppelin comes first.</summary>
    public static IReadOnlyList<(float X, float Z)> Marks(MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Job == JobType.Strike)
        {
            return mission.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).Select(t => (t.X, t.Z)).ToList();
        }

        var hull = mission.EnemyZeppelin is { } zep ? new[] { (zep.Position.X, zep.Position.Z) } : Array.Empty<(float, float)>();
        return hull.Concat(mission.Enemies.Where(e => e.Wave == EnemyWave.Initial).Select(e => (e.Position.X, e.Position.Z)))
            .Concat(mission.Waypoints.Select(w => (w.X, w.Z))).ToList();
    }

    /// <summary>Where <paramref name="objective"/> can be pinned before the flight, in world X and Z. That is a strike's
    /// targets, a waypoint, the ace, the first wave's flights, the enemy hull or the client's, or a train's end or start. The ace with its own objective leaves
    /// the wave's. The reserve comes in during the flight, so its objective has none.</summary>
    public static IReadOnlyList<(float X, float Z)> Sites(MissionSpec mission, MissionObjective objective)
    {
        ArgumentNullException.ThrowIfNull(mission);
        bool ace = mission.Objectives.Any(o => o.Kind == ObjectiveKind.DestroyAce);
        IReadOnlyList<(float X, float Z)> Hull(ZeppelinSite? site) =>
            site is { } hull ? new[] { (hull.Position.X, hull.Position.Z) } : Array.Empty<(float, float)>();
        IReadOnlyList<(float X, float Z)> First(Func<EnemyFlight, bool> pick) =>
            mission.Enemies.Where(e => e.Wave == EnemyWave.Initial && pick(e)).Select(e => (e.Position.X, e.Position.Z)).ToList();
        return objective.Kind switch
        {
            // A pirate base's targets are its own models, pinned at its middle.
            ObjectiveKind.DestroyTargets when mission.Settlement is { } camp && MissionGenerator.OwnTargets(camp) => new[] { (camp.Position.X, camp.Position.Z) },
            ObjectiveKind.DestroyTargets => mission.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab && (objective.Site < 0 || t.Site == objective.Site))
                .Select(t => (t.X, t.Z)).ToList(),
            ObjectiveKind.DestroyAce => First(e => e.Ace),
            ObjectiveKind.DestroyWave when objective.Wave == EnemyWave.Initial => First(e => !(ace && e.Ace)),
            ObjectiveKind.DestroyCannons or ObjectiveKind.DestroyZeppelin or ObjectiveKind.CaptureCargo => Hull(mission.EnemyZeppelin),
            ObjectiveKind.EscortHull => Hull(mission.Client),
            ObjectiveKind.TrainSafe when mission.Train is { } run => new[] { (run.End.X, run.End.Z) },
            ObjectiveKind.StopTrain when mission.Train is { } run => new[] { (run.Start.X, run.Start.Z) },
            ObjectiveKind.ReachWaypoint when objective.Site >= 0 && objective.Site < mission.Waypoints.Count =>
                new[] { (mission.Waypoints[objective.Site].X, mission.Waypoints[objective.Site].Z) },
            ObjectiveKind.FlyZones => mission.Waypoints.Select(w => (w.X, w.Z)).ToList(),
            _ => Array.Empty<(float, float)>(),
        };
    }

    /// <summary>Where <paramref name="sites"/> are pinned in world X and Z, with how many each pin stands for. A pin stands on
    /// each of the mission's pads its sites stand on, and one at the middle of the rest. Off the pads, as on every chapter
    /// world, that is one pin at the middle of them all. An exhibition's danger zones each keep their own.</summary>
    public static IReadOnlyList<(float X, float Z, int Count)> PinGroups(MissionSpec mission, IReadOnlyList<(float X, float Z)> sites)
    {
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(sites);
        if (mission.Job == JobType.Exhibition)
        {
            return sites.Select(s => (s.X, s.Z, 1)).ToList();
        }

        bool On(PadSite pad, (float X, float Z) s) => new Godot.Vector2(s.X - pad.Position.X, s.Z - pad.Position.Z).Length() <= pad.Radius;
        var groups = mission.Pads.Select(pad => (pad.Position.X, pad.Position.Z, Count: sites.Count(s => On(pad, s)))).Where(g => g.Count > 0).ToList();
        var rest = sites.Where(s => !mission.Pads.Any(pad => On(pad, s))).ToList();
        if (rest.Count > 0)
        {
            groups.Add((rest.Average(p => p.X), rest.Average(p => p.Z), rest.Count));
        }

        return groups;
    }

    /// <summary>The known threats no objective pins, in world X and Z: the first wave's other flights and a strike's
    /// flak. The ambush, third parties and a double-cross are rolled at the launch, so the draft holds none of them.</summary>
    public static IReadOnlyList<(float X, float Z)> Threats(MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        var pinned = mission.Objectives.SelectMany(o => Sites(mission, o)).ToHashSet();
        var flak = mission.Job == JobType.GroundDefence ? Enumerable.Empty<(float, float)>()
            : mission.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).Select(t => (t.X, t.Z));
        return mission.Enemies.Where(e => e.Wave == EnemyWave.Initial).Select(e => (e.Position.X, e.Position.Z))
            .Where(p => !pinned.Contains(p)).Concat(flak).ToList();
    }

    /// <summary><paramref name="map"/>'s window over its own bitmap's pixels. The briefing draws the
    /// whole sheet at the origin where the pause screen draws its crop. So the crop's corner stands in
    /// for the pause screen's position.</summary>
    public static EscapeMap OnSheet(EscapeMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map with { Position = new BriefingPoint(map.Clip.X0, map.Clip.Y0) };
    }

    /// <summary><paramref name="chapter"/>'s own pause-screen map that shows the most of the sortie's
    /// marks and its start. The earlier mission wins a tie; null where the chapter's dialogs carry none.</summary>
    public static EscapeMap? MapFor(ZrdrSet root, string chapter, MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return MapFor(root, chapter, MarksAndStart(mission));
    }

    /// <summary><see cref="Marks"/> and the player's start, in world X and Z: what a chart must hold.</summary>
    public static IReadOnlyList<(float X, float Z)> MarksAndStart(MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return Marks(mission).Append((mission.PlayerStart.X, mission.PlayerStart.Z)).ToList();
    }

    /// <summary><paramref name="chapter"/>'s own pause-screen map that shows the most of <paramref name="points"/>, in world
    /// X and Z. The earlier mission wins a tie; null where the chapter's dialogs carry none.</summary>
    public static EscapeMap? MapFor(ZrdrSet root, string chapter, IReadOnlyList<(float X, float Z)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var escape = EscapeDialog.Load(root, EscapeDialog.CampaignFile);
        return CampaignSequence.Load(root)
            .Where(m => string.Equals(m.ChapterFolder, chapter, StringComparison.OrdinalIgnoreCase))
            .Select(m => escape.Find(EscapeDialog.CampaignKey(m.Campaign, m.Mission))?.Map)
            .OfType<EscapeMap>()
            .OrderByDescending(map => points.Count(p => OnSheet(map).TryProject(p.X, p.Z, out _)))
            .FirstOrDefault();
    }

    /// <summary>The sortie's map cut to a window <paramref name="aspect"/> times as wide as tall, and the world rectangle
    /// it shows. It is a band of the sheet's chart frame, the chapter's sheet or a generated world's chart over it. The
    /// band is as wide as the frame, slid up or down to centre the pins. Null with no map.</summary>
    public (BoardPicture Picture, EscapeRect World)? Window(float aspect)
    {
        if (Story is { Background.Length: > 0 } story)
        {
            // A story map is the briefing board's: a full-width band of it, slid to centre the reveal's pictures. Its
            // "world" is the band in board pixels, so the pages place the pictures through the window (negated, as Z is).
            int high = (int)MathF.Round(StoryWidth / aspect);
            var ys = story.Pictures.Select(p => p.Y).ToList();
            float mid = ys.Count > 0 ? (ys.Min() + ys.Max()) / 2f : StoryHeight / 2f;
            int band = (int)Math.Clamp(MathF.Round(mid - (high / 2f)), 0, Math.Max(0, StoryHeight - high));
            return (new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, story.Background), 0, band, Crop: new BoardCrop(0, band, StoryWidth, high)),
                new EscapeRect(0, band, StoryWidth, band + high));
        }

        if (Map is not { } map)
        {
            return null;
        }

        var frame = ChartFrame;
        float width = Math.Min(frame.Width, frame.Height * aspect), height = width / aspect;
        var sheet = OnSheet(map);
        var pins = Mission is { } mission ? mission.Objectives.SelectMany(o => Sites(mission, o)).Concat(Threats(mission)) : Course ?? Enumerable.Empty<(float X, float Z)>();
        var rows = pins.Select(p => Projected(sheet, p)).Where(at => at.X >= frame.X0 && at.X <= frame.X1).Select(at => at.Y).ToList();
        float middle = rows.Count > 0 ? (rows.Min() + rows.Max()) / 2f : (frame.Y0 + frame.Y1) / 2f;
        float left = frame.X0 + ((frame.Width - width) / 2f), top = Math.Clamp(middle - (height / 2f), frame.Y0, frame.Y1 - height);

        // The band's corners through the map's own window, which runs on past its clip at the same scale.
        int X(float px) => (int)MathF.Round(map.World.X0 + ((px - map.Clip.X0) / map.Clip.Width * map.World.Width));
        int Y(float py) => (int)MathF.Round(map.World.Y0 + ((py - map.Clip.Y0) / map.Clip.Height * map.World.Height));
        var world = new EscapeRect(X(left), Y(top), X(left + width), Y(top + height));
        var picture = Chart is { Crop: { } c } chart
            ? chart with
            {
                Crop = new BoardCrop(c.X + ((left - chart.X) / chart.Width * c.Width), c.Y + ((top - chart.Y) / chart.Height * c.Height),
                    width / chart.Width * c.Width, height / chart.Height * c.Height),
            }
            : new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, map.Bitmap), left, top, Crop: new BoardCrop(left, top, width, height));
        return (picture, world);
    }

    /// <summary>The order the picks make, or null with the refusal. A wingman seat with no pilot
    /// stays out of it, so its plane does not fly (wingmen-market decision 27).</summary>
    public SortieOrder? Order(out string? refusal) => Order(Picks, out refusal);

    /// <summary>Whether seat <paramref name="seat"/> is an act's co-op guest's, in a spare or loaner after the gang's own
    /// seats (<see cref="SeatSpareGuests"/>). It has no pilot.</summary>
    public bool IsSpare(int seat) => Story != null && seat >= _gangSeats;

    /// <summary>An act's seats for <paramref name="guests"/> co-op guests after the gang's own, in join order. Each keeps its
    /// plane while nobody else flies it, else takes the first free one on its kept loads, a home wingman's last. With none
    /// free it flies a loaner (<see cref="CareerSorties.LoanerBuild"/>). Nothing on any other draft.</summary>
    public void SeatSpareGuests(int guests)
    {
        if (Story == null)
        {
            return;
        }

        int want = _gangSeats + guests;
        if (Picks.Count > want)
        {
            Picks.RemoveRange(want, Picks.Count - want);
        }

        for (int seat = _gangSeats; seat < want; seat++)
        {
            int own = seat;
            bool Free(int plane) => CanSeatPlane(plane) && !Picks.Where((p, s) => s != own && p.Plane == plane && Flies(s, p)).Any();
            if (seat < Picks.Count && Free(Picks[seat].Plane))
            {
                continue;
            }

            int plane = Enumerable.Range(0, State.Planes.Count).Where(Free).OrderBy(p => Picks.Any(k => k.Plane == p))
                .FirstOrDefault(SortieOrder.LoanPlane(seat));
            if (seat == Picks.Count)
            {
                Picks.Add(Kept(plane, Picks.Where(p => p.Plane != plane)));
            }
            else if (Picks[seat].Plane != plane)
            {
                Picks[seat] = Kept(plane, Picks.Where((p, s) => s != own && p.Plane != plane));
            }
        }
    }

    /// <summary>A duel's seats for <paramref name="guests"/> co-op guests: the captain's and one per guest, never an AI
    /// wingman's. A seat added takes the next fit plane and fit pilot no seat holds, whom the guest takes over; a guest
    /// past them gets none. Nothing on any other draft.</summary>
    public void SeatDuelGuests(int guests)
    {
        // An authored scenario's seats stay as authored; its guests fly seats the launch adds (CareerSorties.SeatGuests).
        if (Contract?.Job != JobType.Duel || Story != null || CareerSorties.AuthoredScenario(Contract))
        {
            return;
        }

        int want = Math.Clamp(1 + guests, 1, SortieOrder.MaxSeats);
        if (Picks.Count > want)
        {
            Picks.RemoveRange(want, Picks.Count - want);
        }

        var planes = new Queue<int>(SortieOrder.DefaultPlanes(State, State.Planes.Count).Where(p => Picks.All(k => k.Plane != p)));
        var pilots = new Queue<int>(State.Hands.Crew.Where(c => c.IsPilot && c.IsFit && Picks.All(k => k.Pilot != c.Id)).Select(c => c.Id));
        while (Picks.Count < want && planes.TryDequeue(out int plane) && pilots.TryDequeue(out int pilot))
        {
            Picks.Add(Kept(plane, Picks) with { Pilot = pilot });
        }
    }

    /// <summary>Moves <see cref="Stake"/> one <see cref="CareerTunes.AirRaceStakeStep"/> up or down, held between one step and
    /// <see cref="Jobs.MaxStake"/>; with <paramref name="wrap"/> a step up past the most comes back to the least.</summary>
    public void StepStake(int direction, bool wrap = false)
    {
        int step = State.Tunes.AirRaceStakeStep, most = State.Jobs.MaxStake, least = Math.Min(step, most);
        int next = Stake + (Math.Sign(direction) * step);
        Stake = wrap && next > most ? least : Math.Clamp(next, least, most);
    }

    /// <summary>Whether seat <paramref name="seat"/> may take <paramref name="pick"/> beside the
    /// other seats' picks: the order would still stand and, for pylon <paramref name="cell"/>, load
    /// the rocket the pick names there. Other pylons are not judged, so a kept rack that flies empty
    /// does not grey the seat's other fields.</summary>
    public bool Allows(int seat, SeatPick pick, int? cell = null)
    {
        var order = OrderWith(seat, pick);
        return order != null && (cell is not { } c || pick.Pylons[c] == null || Loads(order, pick, c));
    }

    /// <summary>The order the picks make with seat <paramref name="seat"/> as <paramref name="pick"/>, or null.</summary>
    public SortieOrder? OrderWith(int seat, SeatPick pick)
    {
        var picks = Picks.ToList();
        picks[seat] = pick;
        return Order(picks, out _);
    }

    /// <summary>What mount <paramref name="mount"/> of seat <paramref name="seat"/> carries as <paramref name="pick"/> loads
    /// it, and that stock's catalogue value. Mounts are the ammo board's rows: the gun groups, then the pylon cells. A gun
    /// group carries its full load, slug's at no cost; a pylon its rack where the hold fills it, else nothing.</summary>
    public (int Count, int Cost) Mount(int seat, SeatPick pick, int mount)
    {
        ArgumentNullException.ThrowIfNull(pick);
        var build = BuildOf(pick.Plane);
        if (mount < CustomPlaneDef.GunSlots)
        {
            if (build.Guns[mount].Calibre is not { } calibre)
            {
                return (0, 0);
            }

            var kind = pick.Guns[mount];
            int rounds = SortieOrder.FullLoad(build.Guns[mount], kind, _cluster);
            return (rounds, (int)Math.Round(PortShelf.RoundsValue(new AmmoLine(calibre, kind), rounds, State.Tunes)));
        }

        int cell = mount - CustomPlaneDef.GunSlots;
        if (pick.Pylons[cell] is not { } rocket || !Loads(OrderWith(seat, pick), pick, cell))
        {
            return (0, 0);
        }

        int rack = _cluster(rocket);
        return (rack, rack * State.Tunes.RocketPrice(rocket));
    }

    /// <summary>The rounds of <paramref name="line"/> the hold keeps once every flying seat is loaded, seat
    /// <paramref name="seat"/> as <paramref name="pick"/>. Slug has no limit, so null. While the picks make no order, the
    /// whole hold.</summary>
    public int? Left(int seat, SeatPick pick, AmmoLine line) => line.Kind == AmmoKind.Slug ? null
        : State.Hold.RoundsOf(line) - (OrderWith(seat, pick)?.Flown.SelectMany(s => s.Guns).Sum(g => g?.Line == line ? g.Value.Rounds : 0) ?? 0);

    /// <summary>The rockets <paramref name="rocket"/> the hold keeps once every flying seat is loaded, as
    /// <see cref="Left(int, SeatPick, AmmoLine)"/> counts them.</summary>
    public int Left(int seat, SeatPick pick, string rocket) =>
        State.Hold.RocketsOf(rocket) - (OrderWith(seat, pick)?.Flown.SelectMany(s => s.Pylons).Sum(p => p?.Weapon == rocket ? p.Value.Rockets : 0) ?? 0);

    /// <summary>A weapon id's data, or null where the draft was made without the game's.</summary>
    public WeaponDef? Weapon(string id) => _weapon?.Invoke(id);

    /// <summary>Whether the sortie as picked loads seat <paramref name="seat"/>'s rocket on pylon
    /// <paramref name="cell"/>; false for an empty pylon.</summary>
    public bool Loaded(int seat, int cell) => Loads(Order(out _), Picks[seat], cell);

    /// <summary>Whether gang plane <paramref name="plane"/> may take a seat: it is fit to fly and no rebel's (B16).</summary>
    public bool CanSeatPlane(int plane) => plane >= 0 && plane < State.Planes.Count && SortieOrder.Offered(State.Planes[plane])
        && State.Jobs.EventRebels.All(r => r.Plane != plane);

    /// <summary>Seats plane <paramref name="plane"/> on seat <paramref name="seat"/>, swapping with the
    /// seat flying it. Each seat keeps its pilot and takes its plane's kept rockets; guns go back to
    /// slug, since a new plane mounts other guns. Refused for a plane that cannot fly.</summary>
    public bool SeatPlane(int seat, int plane)
    {
        if (!CanSeatPlane(plane) || Loans?[seat] != null)
        {
            return false;
        }

        if (Picks[seat].Plane == plane)
        {
            return true;
        }

        int other = Picks.FindIndex(p => p.Plane == plane);
        if (other >= 0)
        {
            // A guest's loaner is no plane the gang may swap for.
            if (Picks[seat].Plane < 0)
            {
                return false;
            }

            Picks[other] = Kept(Picks[seat].Plane, Picks.Where((_, s) => s != other && s != seat)) with { Pilot = Picks[other].Pilot };
        }

        Picks[seat] = Kept(plane, Picks.Where((_, s) => s != seat)) with { Pilot = Picks[seat].Pilot };
        return true;
    }

    /// <summary>Writes seat <paramref name="seat"/>'s pick and keeps its rounds and rockets on its plane, saved,
    /// so they stay through seat changes and later sorties.</summary>
    public void Commit(int seat, SeatPick pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        Picks[seat] = pick;
        // A loan keeps nothing past its sortie.
        if (pick.Plane < 0)
        {
            return;
        }

        var kept = State.Planes[pick.Plane].Rockets;
        for (int c = 0; c < kept.Length; c++)
        {
            kept[c] = c < pick.Pylons.Count ? pick.Pylons[c] : null;
        }

        var ammo = State.Planes[pick.Plane].GunAmmo;
        for (int g = 0; g < ammo.Length; g++)
        {
            ammo[g] = g < pick.Guns.Count ? pick.Guns[g] : AmmoKind.Slug;
        }

        Career.Save();
    }

    /// <summary>Whether wingman seat <paramref name="seat"/> may take <paramref name="pilot"/> by
    /// <see cref="SwapPilot"/>: a fit pilot, seated elsewhere or not, or null for none.</summary>
    public bool CanSwapPilot(int seat, int? pilot) => seat > 0 && seat < Picks.Count && !IsSpare(seat)
        && (pilot == null || State.Hands.Crew.FirstOrDefault(c => c.Id == pilot) is { IsPilot: true, IsFit: true });

    /// <summary>Seats <paramref name="pilot"/> on wingman seat <paramref name="seat"/>, or empties it
    /// with null. A pilot another seat names swaps places, that seat taking this seat's pilot, as
    /// <see cref="SeatPlane"/> swaps planes (the logbook's flight check, C34). Refused where
    /// <see cref="CanSwapPilot"/> refuses.</summary>
    public bool SwapPilot(int seat, int? pilot)
    {
        if (!CanSwapPilot(seat, pilot))
        {
            return false;
        }

        int other = pilot == null ? -1 : Picks.FindIndex(p => p.Pilot == pilot);
        if (other > 0 && other != seat)
        {
            Picks[other] = Picks[other] with { Pilot = Picks[seat].Pilot };
        }

        Picks[seat] = Picks[seat] with { Pilot = pilot };
        return true;
    }

    /// <summary>The flying seat other than <paramref name="seat"/> that holds plane <paramref name="plane"/>, or -1. A seat
    /// with no pilot stays home, so its plane is a spare any seat may take.</summary>
    public int PlaneHolder(int seat, int plane) =>
        Enumerable.Range(0, Picks.Count).FirstOrDefault(s => s != seat && Picks[s].Plane == plane && (s == 0 || Picks[s].Pilot != null), -1);

    /// <summary>The seat other than <paramref name="seat"/> that names <paramref name="pilot"/>, or -1.</summary>
    public int PilotHolder(int seat, int? pilot) =>
        pilot == null ? -1 : Enumerable.Range(0, Picks.Count).FirstOrDefault(s => s != seat && Picks[s].Pilot == pilot, -1);

    /// <summary>The seat other than <paramref name="seat"/> a player flies that holds plane <paramref name="plane"/>, or -1: the
    /// captain's, or one <paramref name="guestFlies"/> names a co-op guest's. An AI wingman's plane is not held, so a
    /// guest's pick swaps with it as <see cref="SeatPlane"/> does.</summary>
    public int PlayerPlaneHolder(int seat, int plane, Func<int, bool> guestFlies)
    {
        ArgumentNullException.ThrowIfNull(guestFlies);
        return Enumerable.Range(0, Picks.Count).FirstOrDefault(s => s != seat && Picks[s].Plane == plane && (s == 0 || guestFlies(s)), -1);
    }

    /// <summary>A co-op guest's pick for seat <paramref name="seat"/>, settled as it arrives (phase 6 C23). It names the plane,
    /// the pilot the guest takes over (null keeps the seat's) and the loads. A plane a player flies
    /// (<see cref="PlayerPlaneHolder"/>) or a pilot another seat names is refused, so the first pick holds it. An AI
    /// wingman's plane swaps. Null when taken whole; else the refusal, with every seat unchanged.</summary>
    public string? SettleGuestPick(int seat, SeatPick pick, Func<int, bool> guestFlies)
    {
        ArgumentNullException.ThrowIfNull(pick);
        var before = Picks.ToList();
        string? refusal = pick.Plane != Picks[seat].Plane && !CanSeatPlane(pick.Plane) ? Lines.Text("career_sortie.that_plane_cannot_fly")
            : pick.Plane != Picks[seat].Plane && PlayerPlaneHolder(seat, pick.Plane, guestFlies) >= 0 ? Lines.Text("career_sortie.another_seat_flies_that")
            : PilotHolder(seat, pick.Pilot) >= 0 ? Lines.Text("career_sortie.another_seats_pilot")
            : pick.Pilot != null && !CanSwapPilot(seat, pick.Pilot) ? Lines.Text("career_sortie.that_pilot_cannot_fly")
            : null;
        if (refusal == null)
        {
            SeatPlane(seat, pick.Plane);
            Picks[seat] = Picks[seat] with { Pilot = IsSpare(seat) ? null : pick.Pilot ?? Picks[seat].Pilot, Guns = pick.Guns.ToArray(), Pylons = pick.Pylons.ToArray() };
            refusal = Allows(seat, Picks[seat]) ? null : Lines.Text("career_sortie.the_hold_cannot_load");
        }

        if (refusal != null)
        {
            Picks.Clear();
            Picks.AddRange(before);
        }

        return refusal;
    }

    /// <summary>The build seat plane <paramref name="plane"/> names: a gang plane's, or a loan seat's
    /// (<see cref="SortieOrder.LoanPlane"/>) loaned build, an act's guest's loaner among them.</summary>
    public CustomPlaneDef BuildOf(int plane) => plane >= 0 ? State.Planes[plane].Build : Builds![SortieOrder.LoanSeat(plane)]!;

    /// <summary>A gun group's full load in <paramref name="kind"/> on seat <paramref name="seat"/>'s plane.</summary>
    public int FullLoad(int seat, int group, AmmoKind kind) =>
        SortieOrder.FullLoad(BuildOf(Picks[seat].Plane).Guns[group], kind, _cluster);

    /// <summary>Seat <paramref name="seat"/>'s loads as the flight check's load cell lists them. Row n holds the plane's nth
    /// gun's round and its nth hardpoint's rocket by short name. A missing gun or hardpoint, or an empty rack, is blank.</summary>
    public IReadOnlyList<(string Gun, string Rocket)> LoadRows(int seat)
    {
        var pick = Picks[seat];
        var build = BuildOf(pick.Plane);
        var guns = Enumerable.Range(0, CustomPlaneDef.GunSlots).Where(g => build.Guns[g].Calibre != null).Select(g => GunShort[(int)pick.Guns[g]]).ToList();
        var rockets = Enumerable.Range(0, pick.Pylons.Count).Where(c => SortieOrder.HasPylon(build, c))
            .Select(c => Loaded(seat, c) ? RocketShort(Career.RocketLabel(pick.Pylons[c]!)) : string.Empty).ToList();
        return Enumerable.Range(0, Math.Max(guns.Count, rockets.Count))
            .Select(n => (guns.ElementAtOrDefault(n) ?? string.Empty, rockets.ElementAtOrDefault(n) ?? string.Empty)).ToList();
    }

    /// <summary>Seat <paramref name="seat"/>'s <see cref="LoadRows"/> on one line, the load cell's label.</summary>
    public string LoadLine(int seat) => string.Join(", ", LoadRows(seat).Select(r => (r.Gun + " " + r.Rocket).Trim()).Where(r => r.Length > 0));

    /// <summary>What REARM buys for the flying seats (<see cref="Market.RearmLines"/>, #462). A seat <paramref name="rearms"/>
    /// takes asks for its plane's chosen loads, the ones <see cref="Kept"/> reads; any other seat for its pick as it stands.</summary>
    public IReadOnlyList<RearmLine> RearmLines(Func<int, bool> rearms) => State.Market.RearmLines(Wanted(rearms), _cluster, Builds);

    /// <summary>REARM: buys <see cref="RearmLines"/>, then each flying seat <paramref name="rearms"/> takes loads its plane's
    /// chosen loads where the hold now covers them, the other seats' claims kept. Saved.</summary>
    public IReadOnlyList<RearmLine> Rearm(Func<int, bool> rearms)
    {
        ArgumentNullException.ThrowIfNull(rearms);
        var lines = State.Market.Rearm(Wanted(rearms), _cluster, Builds);
        for (int seat = 0; seat < Picks.Count; seat++)
        {
            if (rearms(seat) && Flies(seat, Picks[seat]))
            {
                int s = seat;
                Picks[seat] = Kept(Picks[seat].Plane, Flying(Picks).Where(p => p.Plane != Picks[s].Plane)) with { Pilot = Picks[seat].Pilot };
            }
        }

        Career.Save();
        return lines;
    }

    // The contract's world task, started once per contract and stage. The same pins and coast as the flight's world build, so
    // a strike's base is where the map shows it. The map is drawn too where its tile pictures are cached; a missing one renders on the main thread in Open.
    private static System.Threading.Tasks.Task<(SeamTiles? Tiles, GeneratedWorld.Grid? Grid)>? World(Contract? contract)
    {
        if (contract?.Generated is not { } stage)
        {
            return null;
        }

        var key = stage with { Grid = null };
        if (_world is { } w && w.Seed == contract.Seed && w.Stage == key)
        {
            return w.World;
        }

        var task = System.Threading.Tasks.Task.Run(() =>
        {
            var tiles = SeamTiles.Load(stage.Biome);
            var grid = GeneratedWorld.Solve(tiles, stage.Seed, GeneratedSites.PinsFor(contract, tiles, stage.Coast), stage.Coast, stage.Grid);
            if (grid != null)
            {
                GeneratedMap.Ensure(tiles!, grid, render: false);
            }

            return (tiles, grid);
        });
        _world = (contract.Seed, key, task);
        return task;
    }

    // Where a point falls on the map's sheet, on its window or past it.
    private static BriefingPoint Projected(EscapeMap sheet, (float X, float Z) point)
    {
        _ = sheet.TryProject(point.X, point.Z, out var at);
        return at;
    }

    // A rocket's dropdown word as the load cell writes it: AP and HE as initials; "Rear flash" overruns the column, so R-Flash.
    private static string RocketShort(string label) => label switch
    {
        "Rear flash" => Lines.Text("career_sortie.r_flash"),
        _ when label.Contains(' ', StringComparison.Ordinal) || label.Contains('-', StringComparison.Ordinal) =>
            string.Concat(label.Split(' ', '-').Select(w => char.ToUpperInvariant(w[0]))),
        _ => label,
    };

    // Whether the sortie is a crossing's, flown over a world that is open sea and no chapter's sheet.
    private static bool OpenSea(MissionSpec? mission) => mission is { OnTheWay: DefenceKind.Crossing };

    // The trip raiders held, from its port to the one the zeppelin moors at on departure; null with none held.
    private static string? HeldTrip(CareerState state) => state.Voyage.Held is { From: var from } ? Lines.Format("career_sortie.trip", from.Name, state.Voyage.Moored.Name) : null;

    // The name of the port that flies chapter world `world`, the title card's for a chapter's chart.
    // A story mission's chapter folder is lower case ("c3"), the ports' worlds upper.
    private static string? Port(string world) =>
        CareerPorts.All.FirstOrDefault(p => p.Biome == null && string.Equals(p.World, world, StringComparison.OrdinalIgnoreCase))?.Name;

    // The seats that fly: the captain's, each wingman seat with a pilot and an act's guests'.
    private bool Flies(int seat, SeatPick pick) => seat == 0 || pick.Pilot != null || IsSpare(seat);

    private List<SeatPick> Flying(IEnumerable<SeatPick> picks) => picks.Where((p, seat) => Flies(seat, p)).ToList();

    // The order of `picks`: the gang's seats, then an act's guests' in their spares.
    private SortieOrder? Order(IReadOnlyList<SeatPick> picks, out string? refusal) =>
        SortieOrder.Create(State, picks.Where((p, seat) => !IsSpare(seat) && Flies(seat, p)).ToList(), _cluster, out refusal, Story != null, Loans,
            picks.Where((_, seat) => IsSpare(seat)).Select(p => (p, p.Plane < 0 ? BuildOf(p.Plane) : null)).ToList());

    // A seat on the plane with the rounds and rockets it keeps. A kept round the hold no longer covers past the other
    // seats' loads flies slug and the plane keeps its choice. An uncovered rack flies empty the same way.
    private SeatPick Kept(int plane, IEnumerable<SeatPick> others)
    {
        var claimed = new Dictionary<AmmoLine, int>();
        foreach (var (line, rounds) in others.SelectMany(GunClaims))
        {
            claimed[line] = claimed.GetValueOrDefault(line) + rounds;
        }

        // A loan flies slug and empty racks until the armourer loads it; it keeps no choice of its own.
        if (plane < 0)
        {
            return SeatPick.Slug(plane);
        }

        var guns = State.Planes[plane].GunAmmo.ToArray();
        var build = State.Planes[plane].Build;
        for (int g = 0; g < guns.Length; g++)
        {
            if (guns[g] == AmmoKind.Slug || build.Guns[g].Calibre is not { } calibre)
            {
                continue;
            }

            var line = new AmmoLine(calibre, guns[g]);
            int full = FullLoad(build, g, guns[g]);
            if (full <= 0 || State.Hold.RoundsOf(line) - claimed.GetValueOrDefault(line) < full)
            {
                guns[g] = AmmoKind.Slug;
                continue;
            }

            claimed[line] = claimed.GetValueOrDefault(line) + full;
        }

        return SeatPick.Slug(plane) with { Guns = guns, Pylons = State.Planes[plane].Rockets.ToArray() };
    }

    // The flying seats as REARM asks for them: a seat `rearms` takes with its plane's kept rounds and racks, the rest as picked.
    private List<SeatPick> Wanted(Func<int, bool> rearms) => Flying(Picks.Select((p, seat) => rearms(seat) && p.Plane >= 0
        ? p with { Guns = State.Planes[p.Plane].GunAmmo.ToArray(), Pylons = State.Planes[p.Plane].Rockets.ToArray() }
        : p));

    // The hold's rounds a pick's specialist loads take, slug drawing none.
    private IEnumerable<(AmmoLine Line, int Rounds)> GunClaims(SeatPick pick)
    {
        var build = BuildOf(pick.Plane);
        for (int g = 0; g < pick.Guns.Count && g < CustomPlaneDef.GunSlots; g++)
        {
            if (pick.Guns[g] != AmmoKind.Slug && build.Guns[g].Calibre is { } calibre)
            {
                yield return (new AmmoLine(calibre, pick.Guns[g]), FullLoad(build, g, pick.Guns[g]));
            }
        }
    }

    private int FullLoad(CustomPlaneDef build, int group, AmmoKind kind) => SortieOrder.FullLoad(build.Guns[group], kind, _cluster);

    // Whether the pick's rocket on the cell loads. A seat that flies reads the order; one that stays
    // home asks whether the hold alone covers a rack.
    private bool Loads(SortieOrder? order, SeatPick pick, int cell)
    {
        if (pick.Pylons[cell] is not { } id)
        {
            return false;
        }

        if (order?.Flown.FirstOrDefault(s => s.Plane == pick.Plane) is { } flown)
        {
            return flown.Pylons[cell]?.Weapon == id;
        }

        int rack = _cluster(id);
        return rack > 0 && State.Hold.RocketsOf(id) >= rack && SortieOrder.HasPylon(BuildOf(pick.Plane), cell);
    }

    // The board's story of the contract with what its employer adds at the briefing, the fee as the board showed it.
    private string? Pitch(Contract c)
    {
        int fee = ContractModifiers.Roll(c, Career.Weather, State.Tunes).Fee(c.Fee, State.Tunes);
        return CareerProse.Shipped.Story(State, c, fee) is not { } story ? null
            : Mission != null && CareerProse.Shipped.Tail(c, Mission) is { } tail ? story + " " + tail
            : story;
    }
}

/// <summary>A Legends mission's original briefing on the logbook's sortie chart (phase 6 C22). It holds the <c>cm_sequence</c>
/// entry, the long name, the map's bitmap and the objectives note's lines. The reveal's pictures and strokes come
/// at its end, in the 800x600 briefing board's pixels. The page adds no story text (the plan's trap).</summary>
public sealed record LegendsBriefing(CampaignMission Mission, string Name, string Background, IReadOnlyList<string> Objectives,
    IReadOnlyList<BoardPicture> Pictures, IReadOnlyList<BoardStroke> Strokes)
{
    /// <summary>The briefing whose timed reveal and narration the sortie's briefing step plays, as the campaign's briefing
    /// page does (#474). Null where the mission has no reveal or the install no narration wav, which shows the end state.</summary>
    public CampaignBriefing? Playing { get; init; }


    /// <summary>Whether the mission authors a wingman's seat, which the gang's wingman takes.</summary>
    public bool Wingman => Mission.Wingman;

    /// <summary>Story mission <paramref name="seq"/>'s long name, langui <c>3450 + seq</c> as the campaign's screens read it,
    /// else "Mission N".</summary>
    public static string NameOf(UiStrings? strings, int seq) =>
        strings?.Text(3450 + seq, string.Empty) is { Length: > 0 } text ? text : Lines.Format("career.mission", seq + 1);

    /// <summary><paramref name="reveal"/>'s pictures, the back ones first, and its strokes as they stand now.</summary>
    public static (IReadOnlyList<BoardPicture> Pictures, IReadOnlyList<BoardStroke> Strokes) Frame(BriefingReveal reveal)
    {
        var pictures = new List<BoardPicture>();
        MissionMap.Elements(pictures, reveal, back: true);
        MissionMap.Elements(pictures, reveal, back: false);
        return (pictures, MissionMap.Strokes(reveal));
    }
}

/// <summary>The career sortie's ammo selection for the seat <see cref="CareerSortieDraft.AmmoSeat"/> names, which the
/// logbook's armourer's chit edits (C35). It picks a kind per gun group and a rocket per pylon, edited as a working copy
/// until ACCEPT. A specialist round or rocket the hold cannot fully cover is greyed (career-loop decision 36), and slug is
/// always there (career-loop decision 28).</summary>
public sealed class CareerAmmoPage
{
    private const string Section = CampaignLayout.AmmoSection;
    private const int Groups = CustomPlaneDef.GunSlots;
    private const int Cells = CustomPlaneDef.MaxHardpointsPerWing * 2;
    private const int Fields = Groups + Cells;

    private readonly CampaignCombo[] _fields = new CampaignCombo[Fields];

    // Each pylon field's entries as rocket ids, the first null for None.
    private readonly List<string?>[] _rockets = new List<string?>[Cells];
    private SeatPick? _working;

    public CareerAmmoPage(CareerSortieDraft draft, CampaignLayout layout)
    {
        Draft = draft ?? throw new ArgumentNullException(nameof(draft));
        ArgumentNullException.ThrowIfNull(layout);

        // [@OrdinanceLayout@]'s own fields, the fallbacks being CampaignAmmoPage's.
        for (int row = 0; row < Fields; row++)
        {
            string key = row < Groups ? $"OL_D_AMMO{row}" : $"OL_D_ROCKETS{row - Groups}";
            int cell = row - Groups;
            float x = row < Groups || cell < 4 ? 136f : 410f;
            float y = row < Groups ? 120f + (row * 42f) : 320f + (cell % 4 * 28f);
            var (fx, fy, width) = layout.Box(Section, key, x, y, 148f);
            _fields[row] = new CampaignCombo(fx, fy, width, layout.Int(Section, key, "ItemHeight", 15),
                layout.Int(Section, key, "TotalDisplayed", row < Groups ? 5 : 12));
        }
    }

    /// <summary>The working copy of the seat's pick, as edited since the open.</summary>
    public SeatPick Loadout => Working;

    // The sortie the page edits.
    private CareerSortieDraft Draft { get; }

    // The plane the edited seat flies.
    private CustomPlaneDef Build => Draft.BuildOf(Working.Plane);

    // The working copy, read from the seat's pick on first use after an open or a commit.
    private SeatPick Working => _working ??= Load();

    /// <summary>Drops the working copy, so the next open reads the seat's pick afresh.</summary>
    public void Discard() => _working = null;

    /// <summary>Row <paramref name="row"/>'s mount as the logbook's armourer's chit names it: a gun group's number and
    /// calibre, a pylon's wing and place on it.</summary>
    public string Mount(int row)
    {
        if (row < Groups)
        {
            var gun = Build.Guns[row];
            return gun.Twin ? Lines.Format("career_sortie.gun_twin", row + 1, Calibre(gun.Calibre ?? 0)) : Lines.Format("career_sortie.gun", row + 1, Calibre(gun.Calibre ?? 0));
        }

        int cell = row - Groups;
        int place = (cell % CustomPlaneDef.MaxHardpointsPerWing) + 1;
        return cell < CustomPlaneDef.MaxHardpointsPerWing ? Lines.Format("career_sortie.left_wing", place) : Lines.Format("career_sortie.right_wing", place);
    }

    /// <summary>What entry <paramref name="entry"/> of row <paramref name="row"/>'s field loads: a gun group's round on its
    /// calibre's line, or a pylon's rocket id, neither for None.</summary>
    public (AmmoLine? Line, string? Rocket) EntryLoad(int row, int entry) => row < Groups
        ? (new AmmoLine(Build.Guns[row].Calibre ?? 0, (AmmoKind)entry), null)
        : (null, _rockets[row - Groups][entry]);

    /// <summary>Pylon row <paramref name="row"/>'s rocket taken onto every other pylon whose field allows it, in cell
    /// order, the logbook chit's one action for all hardpoints.</summary>
    public void RocketOnEveryPylon(int row)
    {
        string? rocket = Working.Pylons[row - Groups];
        for (int other = Groups; rocket != null && other < Fields; other++)
        {
            if (other != row && Combo(other) != null && _rockets[other - Groups].IndexOf(rocket) is >= 0 and var entry)
            {
                Take(other, entry);
            }
        }
    }

    /// <summary>A group with a gun and a pylon the plane has own a field; the rest own none.</summary>
    public CampaignCombo? Combo(int row)
    {
        _ = Working;
        if (row < Groups)
        {
            return Build.Guns[row].Calibre != null ? _fields[row] : null;
        }

        return row < Fields && SortieOrder.HasPylon(Build, row - Groups) ? _fields[row] : null;
    }

    /// <summary>Writes the working copy into the seat's pick.</summary>
    public void Commit()
    {
        Draft.Commit(Draft.AmmoSeat, Working);
        Discard();
    }

    /// <summary>Takes entry <paramref name="entry"/> of row <paramref name="row"/>'s field into the working copy, as a pick
    /// from its list. Refused where the field greys it.</summary>
    public bool Take(int row, int entry)
    {
        if (Combo(row) is not { } combo || entry == combo.Selected || !combo.IsAllowed(entry))
        {
            return false;
        }

        combo.Select(entry);
        _working = row < Groups
            ? With(row, (AmmoKind)entry, null)
            : With(null, null, (row - Groups, _rockets[row - Groups][entry]));
        return true;
    }

    // A gun's calibre as the port names it, ".50".
    private static string Calibre(int calibre) =>
        string.Create(CultureInfo.InvariantCulture, $".{(calibre + 3) * 10}");

    private SeatPick Load()
    {
        var pick = Draft.Picks[Draft.AmmoSeat];
        var held = Draft.State.Hold.Rockets.Select(r => r.Key).ToList();
        for (int g = 0; g < Groups; g++)
        {
            int group = g;
            _fields[g].Load(Enum.GetValues<AmmoKind>().Select(Draft.Career.AmmoLabel).ToList(), (int)pick.Guns[g]);
            _fields[g].Allowed = entry => Draft.Allows(Draft.AmmoSeat, With(group, (AmmoKind)entry, null)) && Covers(group, (AmmoKind)entry);
        }

        for (int c = 0; c < Cells; c++)
        {
            int cell = c;
            var ids = new List<string?> { null };
            ids.AddRange(held.Append(pick.Pylons[c]).OfType<string>().Distinct());
            _rockets[c] = ids;

            // The kept rocket the hold cannot fill stays picked, never set to None; its greyed count of 0 says it flies empty.
            _fields[Groups + c].Load(ids.Select(id => id == null ? Lines.Text("career.none") : Draft.Career.RocketLabel(id)).ToList(), ids.IndexOf(pick.Pylons[c]));
            _fields[Groups + c].Allowed = entry => Draft.Allows(Draft.AmmoSeat, With(null, null, (cell, _rockets[cell][entry])), cell);
        }

        return pick;
    }

    // Whether the hold alone holds a full load of `kind` for the group, slug always. A seat that stays home is outside the
    // order, so this greys its rounds the hold lacks, as Loads judges its rack.
    private bool Covers(int group, AmmoKind kind)
    {
        int full = Draft.FullLoad(Draft.AmmoSeat, group, kind);
        return kind == AmmoKind.Slug || (full > 0 && Draft.State.Hold.RoundsOf(new AmmoLine(Build.Guns[group].Calibre ?? 0, kind)) >= full);
    }

    // The working copy with one group's kind or one cell's rocket changed.
    private SeatPick With(int? group, AmmoKind? kind, (int Cell, string? Rocket)? pylon)
    {
        var guns = Working.Guns.ToArray();
        var pylons = Working.Pylons.ToArray();
        if (group is { } g)
        {
            guns[g] = kind!.Value;
        }

        if (pylon is { } p)
        {
            pylons[p.Cell] = p.Rocket;
        }

        return Working with { Guns = guns, Pylons = pylons };
    }
}
