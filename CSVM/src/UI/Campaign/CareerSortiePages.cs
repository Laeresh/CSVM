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
using CSVM.UI.Hangar;
using CSVM.UI.Menu;
using CSVM.UI.Overlays;

namespace CSVM.UI.Campaign;

/// <summary>
/// One contract's way to FLY, between the career's contract board and the launch. It holds the
/// generated sortie and the chapter map it is drawn over. It holds each seat's plane and loads as the
/// flight check and ammo selection edit them. Engine-free; <see cref="Open"/> reads the game data once per FLY.
/// </summary>
public sealed class CareerSortieDraft
{
    // TUNE. Inside the dark border of the sheets' chart frame, measured off C2's sheet on a 1600x1200 briefing. Wider and
    // taller than the pause screen's 573x500 crop, whose strips would show the chapter's own map round a generated one.
    private static readonly EscapeRect ChartFrame = new(213, 19, 780, 580);

    private readonly Func<string, int> _cluster;
    private readonly Func<string, WeaponDef?>? _weapon;

    /// <summary>A draft over <paramref name="career"/>'s active contract. <paramref name="cluster"/>
    /// answers a weapon id's cluster size, 0 for an unknown one, and <paramref name="weapon"/> its data. A duel seats the
    /// captain alone, so its wingmen's planes stay aboard. The draft is of <paramref name="contract"/>, else the active one.</summary>
    public CareerSortieDraft(CareerFeature career, MissionSpec? mission, EscapeMap? map, Func<string, int> cluster, BoardPicture? chart = null,
        Contract? contract = null, Func<string, WeaponDef?>? weapon = null)
    {
        Career = career ?? throw new ArgumentNullException(nameof(career));
        Mission = mission;
        Map = map;
        Chart = chart;
        _cluster = cluster ?? throw new ArgumentNullException(nameof(cluster));
        _weapon = weapon;
        Contract = contract ?? State.Jobs.ActiveContract;
        var planes = SortieOrder.DefaultPlanes(State, Contract?.Job == JobType.Duel ? 1 : SortieOrder.MaxSeats);
        var fliers = SortieOrder.DefaultPilots(State, planes.Skip(1).ToList()).Prepend(State.Hands.Captain.Id).ToList();
        Picks = planes.Select((plane, seat) => Kept(plane) with { Pilot = fliers[seat] }).ToList();
    }

    public CareerFeature Career { get; }

    public CareerState State => Career.Current ?? throw new InvalidOperationException("no career is open");

    /// <summary>The contract the sortie flies, which its debrief matches (C36); null with none taken.</summary>
    public Contract? Contract { get; }

    /// <summary>The generated sortie, or null where the chapter's sites could not be read.</summary>
    public MissionSpec? Mission { get; }

    /// <summary>The chapter dialog's map window the briefing draws, or null with no data.</summary>
    public EscapeMap? Map { get; }

    /// <summary>A generated world's rendered map, drawn over <see cref="Map"/>'s chart window, whose world window it
    /// fills; null over a chapter.</summary>
    public BoardPicture? Chart { get; }

    /// <summary>Each seat's pick, seat 0 the captain's.</summary>
    public List<SeatPick> Picks { get; }

    /// <summary>The seat ammo selection edits.</summary>
    public int AmmoSeat { get; set; }

    /// <summary>Where the sortie's chart is, its title card's name: a generated world's place, else the name of the port
    /// that flies the chapter's world. Null with no contract or no such port.</summary>
    public string? ChartName => Contract is not { } c ? null
        : CareerPorts.PlaceOf(c.Generated) ?? CareerPorts.All.FirstOrDefault(p => p.Biome == null && p.World == CareerSorties.ChapterOf(c))?.Name;

    /// <summary>The briefing's lines, the generated text in the campaign's manner, the employer and the target
    /// under the first (C23). Over a generated world, the place comes second. The last says whether the gang's zeppelin is
    /// on the map, near the mooring.</summary>
    public IReadOnlyList<string> Briefing
    {
        get
        {
            if (Mission == null)
            {
                return new[] { "No sortie could be generated from this chapter's data." };
            }

            var lines = CareerBriefing.Lines(Mission).ToList();
            if (Sides() is { } sides)
            {
                lines.Insert(1, sides);
            }

            if (CareerPorts.PlaceOf(State.Jobs.ActiveContract?.Generated) is { } place)
            {
                lines.Insert(1, "Over " + place + ".");
            }

            lines.Add(Mission.Zeppelin != null ? "Near the mooring: the zeppelin is on the map." : "Far from the mooring: no zeppelin on the map.");
            return lines;
        }
    }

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
        Func<string, int> cluster = _ => 0;
        Func<string, WeaponDef?>? weapon = null;
        try
        {
            var aces = contract.Job is JobType.Bounty or JobType.Duel ? AceNames.Load() : null;
            var ace = career.Current!.Rivals.Target(contract, career.Current.Week)?.Spec;
            var defence = career.Current.Jobs.PendingDefenceKind;
            var harvested = CareerSorties.HarvestSites(world, data.Zrdr,
                data.LoadChapter(world, CareerDirector.HostMission).ChapterZrdr, data.LoadMissionZrdr);
            if (stage != null)
            {
                var tiles = SeamTiles.Load(stage.Biome);
                // The same pins and coast as the flight's world build, so a strike's base is where the map shows it.
                var grid = GeneratedWorld.Solve(tiles, stage.Seed, GeneratedSites.PinsFor(contract, tiles, stage.Coast), stage.Coast, stage.Grid)
                    ?? throw new InvalidOperationException($"no {stage.Biome} tile set fits the generated world");
                if (stage.Grid == null)
                {
                    career.KeepGrid(grid.Saved);
                }

                mission = CareerSorties.Generate(world, contract, GeneratedSites.From(grid, hulls: harvested.Zeppelins), MissionGenerator.MaxWingmen, aces, ace, defence);
                if (mission != null && GeneratedMap.Ensure(tiles!, grid) is { } file)
                {
                    (map, chart) = GeneratedChart(MapFor(data.Zrdr, world, mission)?.Bitmap, file);
                }
            }
            else
            {
                // Only a real harvest reads the committed land file, which goes through Godot.
                var catalogue = harvested.GroundCandidates.Count > 0
                    ? CareerLandSites.Load().OnLand(world, harvested)
                    : harvested;
                mission = CareerSorties.Generate(world, contract, catalogue, MissionGenerator.MaxWingmen, aces, ace, defence);
                map = mission != null ? MapFor(data.Zrdr, world, mission) : null;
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

        return new CareerSortieDraft(career, mission, map, cluster, chart, contract, weapon);
    }

    /// <summary>A generated world's chart inside the frame of chapter <paramref name="sheet"/>, whose bitmap the briefing
    /// draws under it. The window is the world's middle at one scale filling the frame. The map <paramref name="file"/>,
    /// north up over the whole world and <paramref name="pixels"/> wide, is cropped to that window there.</summary>
    public static (EscapeMap Map, BoardPicture Chart) GeneratedChart(string? sheet, string file, int pixels = GeneratedWorld.ChunksPerSide * GeneratedMap.TilePixels)
    {
        var clip = ChartFrame;
        var extent = GeneratedMap.Extent;
        float metresPerPixel = extent.Size.X / Math.Max(clip.Width, clip.Height);
        var centre = extent.GetCenter();
        int left = (int)MathF.Round(centre.X - (clip.Width * metresPerPixel / 2f));
        int top = (int)MathF.Round(centre.Y - (clip.Height * metresPerPixel / 2f));
        int right = (int)MathF.Round(centre.X + (clip.Width * metresPerPixel / 2f));
        int bottom = (int)MathF.Round(centre.Y + (clip.Height * metresPerPixel / 2f));

        // The window authors -z, so its rows run from the map's top, the low z edge, downwards.
        var map = new EscapeMap(sheet ?? string.Empty, new BriefingPoint(clip.X0, clip.Y0), clip, new EscapeRect(left, -top, right, -bottom));
        var (x0, y0) = GeneratedMap.MapPixel(left, top, pixels);
        var (x1, y1) = GeneratedMap.MapPixel(right, bottom, pixels);
        var chart = new BoardPicture(new BoardArt(BoardArtLibrary.Loose, file), clip.X0, clip.Y0, Width: clip.Width, Height: clip.Height,
            Crop: new BoardCrop(x0, y0, x1 - x0, y1 - y0));
        return (map, chart);
    }

    /// <summary>Where the briefing's marks go, in world X and Z: a strike's targets, every other job's
    /// first wave. A bounty's ace leads it; an assault's zeppelin comes first.</summary>
    public static IReadOnlyList<(float X, float Z)> Marks(MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.Job == JobType.Strike)
        {
            return mission.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).Select(t => (t.X, t.Z)).ToList();
        }

        var hull = mission.EnemyZeppelin is { } zep ? new[] { (zep.Position.X, zep.Position.Z) } : Array.Empty<(float, float)>();
        return hull.Concat(mission.Enemies.Where(e => e.Wave == EnemyWave.Initial).Select(e => (e.Position.X, e.Position.Z))).ToList();
    }

    /// <summary>Where <paramref name="objective"/> can be pinned before the flight, in world X and Z. That is a strike's
    /// targets, the ace, the first wave's flights, the enemy hull or the client's. The ace with its own objective leaves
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
            ObjectiveKind.DestroyTargets => mission.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).Select(t => (t.X, t.Z)).ToList(),
            ObjectiveKind.DestroyAce => First(e => e.Ace),
            ObjectiveKind.DestroyWave when objective.Wave == EnemyWave.Initial => First(e => !(ace && e.Ace)),
            ObjectiveKind.DestroyCannons or ObjectiveKind.DestroyZeppelin or ObjectiveKind.CaptureCargo => Hull(mission.EnemyZeppelin),
            ObjectiveKind.EscortHull => Hull(mission.Client),
            _ => Array.Empty<(float, float)>(),
        };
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
        var points = Marks(mission).Append((mission.PlayerStart.X, mission.PlayerStart.Z)).ToList();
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
        if (Map is not { } map)
        {
            return null;
        }

        var frame = ChartFrame;
        float width = Math.Min(frame.Width, frame.Height * aspect), height = width / aspect;
        var sheet = OnSheet(map);
        var pins = Mission is { } mission ? mission.Objectives.SelectMany(o => Sites(mission, o)).Concat(Threats(mission)) : Enumerable.Empty<(float X, float Z)>();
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
    /// stays out of it, so its plane does not fly (decision 27).</summary>
    public SortieOrder? Order(out string? refusal) => SortieOrder.Create(State, Flying(Picks), _cluster, out refusal);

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
        return SortieOrder.Create(State, Flying(picks), _cluster, out _);
    }

    /// <summary>What mount <paramref name="mount"/> of seat <paramref name="seat"/> carries as <paramref name="pick"/> loads
    /// it, and that stock's catalogue value. Mounts are the ammo board's rows: the gun groups, then the pylon cells. A gun
    /// group carries its full load, slug's at no cost; a pylon its rack where the hold fills it, else nothing. The roster's
    /// load cell sums these (<see cref="LoadCost"/>), so it and the armourer's chit show one cost.</summary>
    public (int Count, int Cost) Mount(int seat, SeatPick pick, int mount)
    {
        ArgumentNullException.ThrowIfNull(pick);
        var build = State.Planes[pick.Plane].Build;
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

    /// <summary>The catalogue value of seat <paramref name="seat"/>'s whole load, every mount's (<see cref="Mount"/>).</summary>
    public int LoadCost(int seat) =>
        Enumerable.Range(0, CustomPlaneDef.GunSlots + Picks[seat].Pylons.Count).Sum(m => Mount(seat, Picks[seat], m).Cost);

    /// <summary>The rounds of <paramref name="line"/> the hold keeps once every flying seat is loaded, seat
    /// <paramref name="seat"/> as <paramref name="pick"/>. Slug has no limit, so null. While the picks make no order, the
    /// whole hold.</summary>
    public int? Left(int seat, SeatPick pick, AmmoLine line) => line.Kind == AmmoKind.Slug ? null
        : State.Hold.RoundsOf(line) - (OrderWith(seat, pick)?.Seats.SelectMany(s => s.Guns).Sum(g => g?.Line == line ? g.Value.Rounds : 0) ?? 0);

    /// <summary>The rockets <paramref name="rocket"/> the hold keeps once every flying seat is loaded, as
    /// <see cref="Left(int, SeatPick, AmmoLine)"/> counts them.</summary>
    public int Left(int seat, SeatPick pick, string rocket) =>
        State.Hold.RocketsOf(rocket) - (OrderWith(seat, pick)?.Seats.SelectMany(s => s.Pylons).Sum(p => p?.Weapon == rocket ? p.Value.Rockets : 0) ?? 0);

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
        if (!CanSeatPlane(plane))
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
            Picks[other] = Kept(Picks[seat].Plane) with { Pilot = Picks[other].Pilot };
        }

        Picks[seat] = Kept(plane) with { Pilot = Picks[seat].Pilot };
        return true;
    }

    /// <summary>Writes seat <paramref name="seat"/>'s pick and keeps its rockets on its plane, saved,
    /// so they stay through seat changes and later sorties.</summary>
    public void Commit(int seat, SeatPick pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        Picks[seat] = pick;
        var kept = State.Planes[pick.Plane].Rockets;
        for (int c = 0; c < kept.Length; c++)
        {
            kept[c] = c < pick.Pylons.Count ? pick.Pylons[c] : null;
        }

        Career.Save();
    }

    /// <summary>Whether wingman seat <paramref name="seat"/> may take crew member
    /// <paramref name="pilot"/>: a fit pilot no other seat names, or null for none.</summary>
    public bool CanSeat(int seat, int? pilot) => pilot == null
        || (State.Hands.Crew.FirstOrDefault(c => c.Id == pilot) is { IsPilot: true, IsFit: true }
            && !Picks.Where((_, s) => s != seat).Any(p => p.Pilot == pilot));

    /// <summary>Seats <paramref name="pilot"/> on wingman seat <paramref name="seat"/>, or empties it
    /// with null; refused where <see cref="CanSeat"/> refuses.</summary>
    public bool SeatPilot(int seat, int? pilot)
    {
        if (seat == 0 || !CanSeat(seat, pilot))
        {
            return false;
        }

        Picks[seat] = Picks[seat] with { Pilot = pilot };
        return true;
    }

    /// <summary>Whether wingman seat <paramref name="seat"/> may take <paramref name="pilot"/> by
    /// <see cref="SwapPilot"/>: a fit pilot, seated elsewhere or not, or null for none.</summary>
    public bool CanSwapPilot(int seat, int? pilot) => seat > 0 && seat < Picks.Count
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

    /// <summary>A gun group's full load in <paramref name="kind"/> on seat <paramref name="seat"/>'s plane.</summary>
    public int FullLoad(int seat, int group, AmmoKind kind) =>
        SortieOrder.FullLoad(State.Planes[Picks[seat].Plane].Build.Guns[group], kind, _cluster);

    /// <summary>A rocket's full rack.</summary>
    public int Rack(string weapon) => _cluster(weapon);

    // Where a point falls on the map's sheet, on its window or past it.
    private static BriefingPoint Projected(EscapeMap sheet, (float X, float Z) point)
    {
        _ = sheet.TryProject(point.X, point.Z, out var at);
        return at;
    }

    // The seats that fly: the captain's, and each wingman seat with a pilot.
    private static List<SeatPick> Flying(IEnumerable<SeatPick> picks) => picks.Where((p, seat) => seat == 0 || p.Pilot != null).ToList();

    // A seat on the plane in slug with the rockets the plane keeps.
    private SeatPick Kept(int plane) => SeatPick.Slug(plane) with { Pylons = State.Planes[plane].Rockets.ToArray() };

    // Whether the pick's rocket on the cell loads. A seat that flies reads the order; one that stays
    // home asks whether the hold alone covers a rack.
    private bool Loads(SortieOrder? order, SeatPick pick, int cell)
    {
        if (pick.Pylons[cell] is not { } id)
        {
            return false;
        }

        if (order?.Seats.FirstOrDefault(s => s.Plane == pick.Plane) is { } flown)
        {
            return flown.Pylons[cell]?.Weapon == id;
        }

        int rack = _cluster(id);
        return rack > 0 && State.Hold.RocketsOf(id) >= rack && SortieOrder.HasPylon(State.Planes[pick.Plane].Build, cell);
    }

    // C23: who the sortie is flown for and against, by name. A base defence names whoever the launch sends (B15).
    private string? Sides()
    {
        if (State.Jobs.ActiveContract is not { } c)
        {
            return null;
        }

        string? target = c.TargetFaction ?? (c.Job == JobType.Defence
            ? CareerSorties.DefenceFaction(State.Jobs.PendingDefenceKind, State.Jobs.PendingDefence ?? State.Voyage.Moored, State.Notoriety.HeatRegion, c.Seed)
            : null);
        string? Name(string? id) => id == null ? null : Factions.Shipped.Of(id)?.Name ?? id;
        return (Name(c.EmployerFaction), Name(target)) switch
        {
            ({ } employer, { } against) => "For " + employer + ", against " + against + ".",
            ({ } employer, null) => "For " + employer + ".",
            (null, { } against) => "Against " + against + ".",
            _ => null,
        };
    }
}

/// <summary>What every career page on a campaign board leaves as a plain screen does: no art, text
/// entry, strokes, fills, notes, combos or secondary press.</summary>
public abstract class CareerPage : ICampaignPage
{
    /// <summary>Binds the page to the decoded layout.</summary>
    protected CareerPage(CampaignLayout layout)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
    }

    public abstract CampaignScreen Screen { get; }

    public virtual string Title => string.Empty;

    public abstract int RowCount { get; }

    public int OpeningRow => 0;

    public string Footer => string.Empty;

    public HangarArt? Art => null;

    public CampaignTextEntry? TextEntry => null;

    public virtual IReadOnlyList<BoardPicture> Pictures => Array.Empty<BoardPicture>();

    public IReadOnlyList<BoardStroke> Strokes => Array.Empty<BoardStroke>();

    public IReadOnlyList<BoardFill> Fills => Array.Empty<BoardFill>();

    public virtual IReadOnlyList<BoardLine> Captions => Array.Empty<BoardLine>();

    public virtual IReadOnlyList<BoardNote> Notes => Array.Empty<BoardNote>();

    /// <summary>The decoded layout the page's widgets are read from.</summary>
    protected CampaignLayout Layout { get; }

    public abstract BoardButtonRef Button(int row);

    public virtual CampaignCombo? Combo(int row) => null;

    public HangarArt? RowArt(int row) => null;

    public virtual bool Focusable(int row) => true;

    public abstract string RowText(int row);

    public virtual string Detail(int row) => string.Empty;

    public virtual int DetailRow(BoardDetailPane pane, int row) => pane == BoardDetailPane.Upper ? row : -1;

    public virtual bool Step(int row, int dir) => false;

    public virtual bool Accept(int row) => false;

    public bool Secondary(int row) => false;

    public virtual bool Back() => false;

    /// <summary>A gun's calibre as the port names it, <c>.50</c>.</summary>
    protected static string Calibre(int calibre) =>
        string.Create(CultureInfo.InvariantCulture, $".{(calibre + 3) * 10}");
}

/// <summary>A career page over one sortie being readied.</summary>
public abstract class CareerSortiePage : CareerPage
{
    /// <summary>Binds the page to its draft.</summary>
    protected CareerSortiePage(CareerSortieDraft draft, CampaignLayout layout)
        : base(layout)
    {
        Draft = draft ?? throw new ArgumentNullException(nameof(draft));
    }

    /// <summary>The sortie this page edits.</summary>
    protected CareerSortieDraft Draft { get; }
}

/// <summary>The career sortie's briefing: the original briefing page over the chapter's map, the
/// sortie's marks pinned on it and the generated text on the parchment. A generated sortie has no
/// reveal script, so the page shows the final state.</summary>
public sealed class CareerBriefingPage : CareerSortiePage
{
    /// <summary>BACK TO THE BOARD, on the briefing's middle plaque.</summary>
    public const int BoardRow = 0;

    /// <summary>GO TO FLIGHT CHECK, on its right plaque.</summary>
    public const int FlightCheckRow = 1;

    // The parchment and its title widget, the dialog's own placements (CampaignBriefingPage).
    private const int ParchmentY = 295;
    private static readonly BoardArt Parchment = new(BoardArtLibrary.Rimage, "parchment");

    public CareerBriefingPage(CareerSortieDraft draft, CampaignLayout layout)
        : base(draft, layout)
    {
    }

    public override CampaignScreen Screen => CampaignScreen.Briefing;

    public override int RowCount => 2;

    /// <summary>The chapter's map, a generated world's chart over it, and the parchment. Then a numbered pin on each mark
    /// and the pause screen's ownship icon on the start, each through the map's own world window.</summary>
    public override IReadOnlyList<BoardPicture> Pictures
    {
        get
        {
            var pictures = new List<BoardPicture>();
            if (Draft.Map is { } map)
            {
                pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, map.Bitmap), 0, 0));
            }

            if (Draft.Chart is { } generated)
            {
                pictures.Add(generated);
            }

            pictures.Add(new BoardPicture(Parchment, 0, ParchmentY));
            if (Draft.Map is not { } chart || Draft.Mission is not { } mission)
            {
                return pictures;
            }

            var sheet = CareerSortieDraft.OnSheet(chart);
            var marks = CareerSortieDraft.Marks(mission);
            for (int i = 0; i < marks.Count; i++)
            {
                if (MissionMap.Icon(sheet, Pin(i), marks[i].X, marks[i].Z) is { } pin)
                {
                    pictures.Add(pin);
                }
            }

            var forward = new SpawnPoint(mission.PlayerStart, mission.PlayerHeadingDeg).Forward;
            if (MissionMap.Icon(sheet, "singledev", mission.PlayerStart.X, mission.PlayerStart.Z,
                MissionMap.IconRevs("singledev", forward.X, forward.Z)) is { } start)
            {
                pictures.Add(start);
            }

            return pictures;
        }
    }

    /// <summary>The parchment's title widget, at the dialog's authored position.</summary>
    public override IReadOnlyList<BoardLine> Captions =>
        new[] { new BoardLine(Draft.Mission is { } mission ? CareerBriefing.Title(mission.Job) : string.Empty, 35, 315, 185, 17, BoardInk.Heading) };

    /// <summary>The generated briefing on the parchment's own list widget, shrunk to fit its paper.</summary>
    public override IReadOnlyList<BoardNote> Notes =>
        new[] { CampaignBoards.ObjectivesNote(Draft.Briefing) with { Shrink = true } };

    public override BoardButtonRef Button(int row) => row switch
    {
        BoardRow => new BoardButtonRef(BoardButton.ReturnToCabin),
        FlightCheckRow => new BoardButtonRef(BoardButton.GoToFlightCheck),
        _ => BoardButtonRef.None,
    };

    public override string RowText(int row) => row == BoardRow ? "BACK TO THE BOARD" : "GO TO FLIGHT CHECK";

    // The original's flag set: pin1 to pin8, where pin6 is the question mark and pin6_1 the six.
    private static string Pin(int index) => index switch
    {
        5 => "pin6_1",
        < 8 => string.Create(CultureInfo.InvariantCulture, $"pin{index + 1}"),
        _ => "pin8",
    };
}

/// <summary>The career sortie's flight check on the original board. Per seat it shows the gang
/// plane and its loads with CHANGE AMMO and CHANGE PLANE, then RETURN TO BRIEFING and FLY MISSION.
/// A wingman seat also has a pilot field, a fit pilot or none (decision 27). With more than one
/// wingman the page goes compact: each wingman is a heading, its plaques and one line of loads.</summary>
public sealed class CareerFlightCheckPage : CareerSortiePage
{
    private const string Section = CampaignLayout.FlightCheckSection;
    private const int PlaneIconFrames = 12;

    // ponytail: the pilot field has no authored widget. It stands in the objectives' column level with
    // each wingman's CHANGE PLANE.
    private const float PilotX = 554f;
    private const float PilotY = 350f;
    private const float PilotWidth = 206f;

    // A compact wingman's loads line, under its 28-pixel plaque strip and clear of the next heading.
    private const float CompactLoadsDrop = 57f;
    private const float CompactLoadsFont = 10f;

    // The pitch of a seat's guns and rockets rows, one rocket line a pylon so each greys on its own.
    private const float LoadPitch = 12f;
    private static readonly string[] SeatNames = { "CAPTAIN", "WINGMAN" };

    private readonly Dictionary<int, CampaignCombo> _pilotFields = new();

    public CareerFlightCheckPage(CareerSortieDraft draft, CampaignLayout layout)
        : base(draft, layout)
    {
    }

    public override CampaignScreen Screen => CampaignScreen.FlightCheck;

    public override int RowCount => Rows().Count;

    /// <summary>Each seat's silhouette, its airframe's frame of the icon sheet; a compact page's
    /// wingmen have none.</summary>
    public override IReadOnlyList<BoardPicture> Pictures =>
        Draft.Picks.Take(Compact ? 1 : Draft.Picks.Count).Select((pick, seat) =>
        {
            string key = seat == 0 ? "FC_P_PILOTPLANE" : "FC_P_WINGPLANE";
            var (x, y) = Layout.At(Section, key, 144f, seat == 0 ? 190f : 408f);
            var art = Layout.Art(Section, key, new BoardArt(BoardArtLibrary.Ui, "FC_PlaneIcons.Png", PlaneIconFrames));
            return new BoardPicture(art, x, y, Draft.State.Planes[pick.Plane].Build.Airframe);
        }).ToList();

    /// <summary>The heading, the contract, the objectives note, and each seat's guns and rockets
    /// under its own GUNS and ROCKETS headings, each at its <c>FC_T_*</c> row.</summary>
    public override IReadOnlyList<BoardLine> Captions
    {
        get
        {
            var (_, titleY, titleWidth) = Layout.Box(Section, "FC_T_TITLE", 138f, 36f, 190f);
            var (missionX, missionY, missionWidth) = Layout.Box(Section, "FC_T_MISSION", 136f, 70f, 400f);
            var (objTitleX, objTitleY, objTitleWidth) = Layout.Box(Section, "FC_T_OBJTITLE", 558f, 80f, 130f);
            var (objX, objY, objWidth) = Layout.Box(Section, "FC_T_OBJECTIVES", 554f, 120f, 206f);
            var contract = Draft.State.Jobs.ActiveContract;
            string objectives = Draft.Mission is { } mission
                ? string.Join("\n", mission.Objectives.Select(o => (o.Primary ? "Primary: " : "Secondary: ") + CareerBriefing.Objective(o) + "."))
                : string.Empty;
            var lines = new List<BoardLine>
            {
                new("FLIGHT CHECK", 138f, titleY, titleWidth, 20f, BoardInk.Heading),
                new(contract == null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{CareerBriefing.Title(contract.Job)} contract, threat {contract.Threat} of 5"),
                    missionX, missionY, missionWidth, 15f, BoardInk.Detail),
                new("Objectives", objTitleX, objTitleY, objTitleWidth, 19f, BoardInk.Detail, Italic: true),
                new(objectives, objX, objY, objWidth, 16f, BoardInk.Detail, Italic: true),
            };
            for (int seat = 0; seat < Draft.Picks.Count; seat++)
            {
                if (seat > 0 && Compact)
                {
                    var (headX, headY, headWidth) = CampaignBoards.TextSlot(Screen, seat, Layout);
                    lines.Add(new BoardLine(LoadLine(Draft, seat), headX, headY + CompactLoadsDrop, headWidth, CompactLoadsFont, BoardInk.Row));
                    continue;
                }

                string crew = seat == 0 ? "P" : "W";
                float y = seat == 0 ? 167f : 382f;
                var (gunX, gunY, gunWidth) = Layout.Box(Section, "FC_T_GUNTITLE" + crew, 240f, y, 150f);
                var (rocketX, rocketY, rocketWidth) = Layout.Box(Section, "FC_T_ROCKETTITLE" + crew, 394f, y, 150f);
                lines.Add(new BoardLine("GUNS", gunX, gunY, gunWidth, 12f, BoardInk.Heading));
                lines.Add(new BoardLine("ROCKETS", rocketX, rocketY, rocketWidth, 12f, BoardInk.Heading));
                lines.Add(new BoardLine(Guns(seat), gunX, gunY + 17f, gunWidth, 10f, BoardInk.Row, Leading: LoadPitch));
                var rockets = Rockets(seat);
                for (int n = 0; n < rockets.Count; n++)
                {
                    lines.Add(new BoardLine(rockets[n].Text, rocketX, rocketY + 17f + (n * LoadPitch), rocketWidth, 10f,
                        rockets[n].Loaded ? BoardInk.Row : BoardInk.Detail));
                }
            }

            return lines;
        }
    }

    // More than one wingman: the authored WINGMAN block cannot hold them, so each takes a seat pitch.
    private bool Compact => Draft.Picks.Count > 2;

    /// <summary>A seat's loads on one line, a compact wingman's and the logbook roster's load cell. Its guns are grouped by
    /// kind, then come the pylons loaded of those it has. Grouping keeps four guns of four kinds inside the line's width.</summary>
    public static string LoadLine(CareerSortieDraft draft, int seat)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var pick = draft.Picks[seat];
        var build = draft.State.Planes[pick.Plane].Build;
        var guns = Enumerable.Range(0, CustomPlaneDef.GunSlots).Where(g => build.Guns[g].Calibre != null).GroupBy(g => pick.Guns[g])
            .Select(kind => string.Join(" ", kind.Select(g => Calibre(build.Guns[g].Calibre!.Value))) + " " + draft.Career.AmmoLabel(kind.Key))
            .DefaultIfEmpty("none");
        var pylons = Enumerable.Range(0, pick.Pylons.Count).Where(c => SortieOrder.HasPylon(build, c)).ToList();
        return string.Create(CultureInfo.InvariantCulture,
            $"Guns {string.Join(", ", guns)}. Rockets {pylons.Count(c => draft.Loaded(seat, c))} of {pylons.Count}.");
    }

    public override BoardButtonRef Button(int row) => Rows()[row].Button;

    /// <summary>A wingman seat's pilot field: none, then every pilot of the crew, the hurt and the
    /// seated greyed. It reloads from the draft whenever it is closed.</summary>
    public override CampaignCombo? Combo(int row)
    {
        int seat = Rows()[row].PilotSeat;
        if (seat < 0)
        {
            return null;
        }

        if (!_pilotFields.TryGetValue(seat, out var field))
        {
            float y = PilotY + ((seat - 1) * CampaignBoards.FlightCheckSeatPitch);
            field = _pilotFields[seat] = new CampaignCombo(PilotX, y, PilotWidth, 15f, 5);
            field.Allowed = entry => Draft.CanSeat(seat, Pilots()[entry]?.Id);
        }

        if (!field.Open)
        {
            var pilots = Pilots();
            field.Load(pilots.Select(p => p == null ? "No pilot" : Label(p)).ToList(), Math.Max(0, pilots.FindIndex(p => p?.Id == Draft.Picks[seat].Pilot)));
        }

        return field;
    }

    public override bool Focusable(int row) => Rows()[row].Button.Button != BoardButton.None || Rows()[row].PilotSeat >= 0;

    public override string RowText(int row) => Combo(row)?.Text ?? Rows()[row].Text;

    /// <summary>FLY MISSION's refusal, where the picks make no order; a pilot field's seated pilot.</summary>
    public override string Detail(int row)
    {
        var (_, button, seat) = Rows()[row];
        if (seat >= 0)
        {
            return Draft.State.Hands.Crew.FirstOrDefault(c => c.Id == Draft.Picks[seat].Pilot) is { } pilot
                ? string.Join(", ", Enum.GetValues<PilotSkill>().Select(s => string.Create(CultureInfo.InvariantCulture, $"{s} {pilot[s]}")))
                    + (pilot.Traits == PilotTraits.None ? "." : ". " + pilot.Traits + ".")
                : "No pilot: this plane stays home.";
        }

        return button.Button == BoardButton.FlyMission && Draft.Order(out string? refusal) == null ? refusal ?? string.Empty : string.Empty;
    }

    public override bool Step(int row, int dir) => dir != 0 && Combo(row) is { } combo && Take(row, combo, combo.Next(dir));

    public override bool Accept(int row) =>
        Combo(row) is { } combo && (combo.Confirm() is { } picked ? Take(row, combo, picked) : combo.Expand());

    /// <summary>Closes an open pilot list first; false when none was open.</summary>
    public override bool Back() => _pilotFields.Values.Any(f => f.Collapse());


    // A pilot's entry: name, the four skills, and why they cannot fly.
    private static string Label(CrewMember pilot) =>
        pilot.Name + " " + string.Join("/", Enum.GetValues<PilotSkill>().Select(s => pilot[s].ToString(CultureInfo.InvariantCulture)))
        + (pilot.IsFit ? string.Empty : " (hurt)");

    // A pilot field's entries: none, then the crew's pilots in enlistment order.
    private List<CrewMember?> Pilots() => Draft.State.Hands.Crew.Where(c => c.IsPilot).Prepend(null).ToList();

    // A picked entry seated, refused where the draft refuses it.
    private bool Take(int row, CampaignCombo combo, int entry)
    {
        if (entry == combo.Selected || !combo.IsAllowed(entry) || !Draft.SeatPilot(Rows()[row].PilotSeat, Pilots()[entry]?.Id))
        {
            return false;
        }

        combo.Select(entry);
        return true;
    }

    // The seat headings, each wingman's pilot field, each seat's two buttons, then the screen's own
    // pair. CHANGE PLANE stands only where the gang has another fit plane to change to.
    private List<(string Text, BoardButtonRef Button, int PilotSeat)> Rows()
    {
        var rows = new List<(string, BoardButtonRef, int)>();
        bool spare = Draft.State.Planes.Count(SortieOrder.Offered) > 1;
        for (int seat = 0; seat < Draft.Picks.Count; seat++)
        {
            string flier = Draft.State.Hands.Crew.FirstOrDefault(c => c.Id == Draft.Picks[seat].Pilot)?.Name ?? "no pilot";
            rows.Add((SeatNames[Math.Min(seat, SeatNames.Length - 1)] + "   " + flier + "   " + Draft.State.Planes[Draft.Picks[seat].Plane].Build.Name, BoardButtonRef.None, -1));
            if (seat > 0)
            {
                rows.Add((string.Empty, BoardButtonRef.None, seat));
            }

            rows.Add(("CHANGE AMMO", new BoardButtonRef(BoardButton.ChangeAmmo, seat), -1));
            if (spare)
            {
                rows.Add(("CHANGE PLANE", new BoardButtonRef(BoardButton.ChangePlane, seat), -1));
            }
        }

        rows.Add(("RETURN TO BRIEFING", new BoardButtonRef(BoardButton.ReturnToBriefing), -1));
        rows.Add(("FLY MISSION", new BoardButtonRef(BoardButton.FlyMission), -1));
        return rows;
    }

    // One seat's gun groups as the guns column, each row its number and load.
    private string Guns(int seat)
    {
        var pick = Draft.Picks[seat];
        var build = Draft.State.Planes[pick.Plane].Build;
        return string.Join("\n", Enumerable.Range(0, CustomPlaneDef.GunSlots).Select(g => build.Guns[g].Calibre is { } calibre
            ? string.Create(CultureInfo.InvariantCulture, $"{g + 1}) {Calibre(calibre)} {Draft.Career.AmmoLabel(pick.Guns[g])}")
            : string.Create(CultureInfo.InvariantCulture, $"{g + 1})")));
    }

    // One seat's pylons as the rockets column, each its number, the kept rocket and whether the hold
    // fills its rack. A kept rocket the hold cannot fill stays named, drawn greyed.
    private List<(string Text, bool Loaded)> Rockets(int seat)
    {
        var pick = Draft.Picks[seat];
        var build = Draft.State.Planes[pick.Plane].Build;
        return Enumerable.Range(0, pick.Pylons.Count).Where(c => SortieOrder.HasPylon(build, c)).Select((c, n) =>
            (string.Create(CultureInfo.InvariantCulture, $"{n + 1}){(pick.Pylons[c] is { } id ? Draft.Career.RocketLabel(id) : "None")}"),
                pick.Pylons[c] == null || Draft.Loaded(seat, c))).ToList();
    }
}

/// <summary>The career sortie's ammo selection on the original board, for the seat
/// <see cref="CareerSortieDraft.AmmoSeat"/> names. It picks a kind per gun group and a rocket per
/// pylon, edited as a working copy until ACCEPT. A specialist round or rocket the hold cannot cover as a
/// full load is greyed (decision 36), and slug is always there (decision 28). The logbook's armourer's chit edits the
/// same page (C35).</summary>
public sealed class CareerAmmoPage : CareerSortiePage
{
    private const string Section = CampaignLayout.AmmoSection;
    private const int Groups = CustomPlaneDef.GunSlots;
    private const int Cells = CustomPlaneDef.MaxHardpointsPerWing * 2;
    private const int AcceptRow = Groups + Cells;
    private const int CancelRow = AcceptRow + 1;
    private const int DiagramFrames = 11;
    private const string EmptyRack = " (empty)";

    private readonly CampaignCombo[] _fields = new CampaignCombo[AcceptRow];

    // Each pylon field's entries as rocket ids, the first null for None.
    private readonly List<string?>[] _rockets = new List<string?>[Cells];
    private SeatPick? _working;

    public CareerAmmoPage(CareerSortieDraft draft, CampaignLayout layout)
        : base(draft, layout)
    {
        // [@OrdinanceLayout@]'s own fields, the fallbacks being CampaignAmmoPage's.
        for (int row = 0; row < AcceptRow; row++)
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

    public override CampaignScreen Screen => CampaignScreen.Ammo;

    public override int RowCount => CancelRow + 1;

    /// <summary>The aircraft's two diagrams, its airframe's frame of each sheet.</summary>
    public override IReadOnlyList<BoardPicture> Pictures
    {
        get
        {
            int frame = Build.Airframe;
            var (topX, topY) = Layout.At(Section, "OL_P_PLANETOPICON", 305f, 96f);
            var (frontX, frontY) = Layout.At(Section, "OL_P_PLANEFRTICON", 225f, 437f);
            return new[]
            {
                new BoardPicture(Layout.Art(Section, "OL_P_PLANETOPICON", new BoardArt(BoardArtLibrary.Ui, "OL_PlaneDiagramsTop.png", DiagramFrames)), topX, topY, frame),
                new BoardPicture(Layout.Art(Section, "OL_P_PLANEFRTICON", new BoardArt(BoardArtLibrary.Ui, "OL_PlaneDiagramsFront.png", DiagramFrames)), frontX, frontY, frame),
            };
        }
    }

    /// <summary>The title, the two headings, the plane's name and each group's calibre.</summary>
    public override IReadOnlyList<BoardLine> Captions
    {
        get
        {
            var (_, titleY, titleWidth) = Layout.Box(Section, "OL_T_TITLE", 138f, 36f, 190f);
            var (ammoX, ammoY, ammoWidth) = Layout.Box(Section, "OL_T_AMMOTITLE", 136f, 74f, 150f);
            var (rocketX, rocketY, rocketWidth) = Layout.Box(Section, "OL_T_ROCKETTITLE", 136f, 290f, 200f);
            var (descX, descY, descWidth) = Layout.Box(Section, "OL_T_AMMODESCTITLE", 566f, 76f, 200f);
            var (rdescX, rdescY, rdescWidth) = Layout.Box(Section, "OL_T_ROCKETDESCTITLE", 566f, 312f, 200f);
            var lines = new List<BoardLine>
            {
                new("AMMO SELECTION", 138f, titleY, titleWidth, 20f, BoardInk.Heading),
                new("AMMUNITION", ammoX, ammoY, ammoWidth, 15f, BoardInk.Heading),
                new("ROCKETS", rocketX, rocketY, rocketWidth, 15f, BoardInk.Heading),
                new("FROM THE HOLD", descX, descY, descWidth, 15f, BoardInk.Heading),
                new(Build.Name, rdescX, rdescY, rdescWidth, 15f, BoardInk.Heading),
            };
            for (int g = 0; g < Groups; g++)
            {
                var (x, y, width) = Layout.Box(Section, $"OL_T_GunName{g}", 142f, 105f + (g * 42f), 200f);
                lines.Add(Build.Guns[g].Calibre is { } calibre
                    ? new BoardLine(Calibre(calibre), x, y, width, 11f, BoardInk.Row)
                    : new BoardLine("No Gun", x, y, width, 11f, BoardInk.Detail));
            }

            return lines;
        }
    }

    /// <summary>The working copy of the seat's pick, as edited since the open.</summary>
    public SeatPick Loadout => Working;

    // The plane the edited seat flies.
    private CustomPlaneDef Build => Draft.State.Planes[Working.Plane].Build;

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
            return string.Create(CultureInfo.InvariantCulture, $"Gun {row + 1}, {Calibre(gun.Calibre ?? 0)}{(gun.Twin ? " twin" : string.Empty)}");
        }

        int cell = row - Groups;
        return string.Create(CultureInfo.InvariantCulture,
            $"{(cell < CustomPlaneDef.MaxHardpointsPerWing ? "Left" : "Right")} wing {(cell % CustomPlaneDef.MaxHardpointsPerWing) + 1}");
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
        for (int other = Groups; rocket != null && other < AcceptRow; other++)
        {
            if (other != row && Combo(other) != null && _rockets[other - Groups].IndexOf(rocket) is >= 0 and var entry)
            {
                Take(other, entry);
            }
        }
    }

    public override BoardButtonRef Button(int row) => row switch
    {
        AcceptRow => new BoardButtonRef(BoardButton.AcceptLoadout),
        CancelRow => new BoardButtonRef(BoardButton.CancelLoadout),
        _ => BoardButtonRef.None,
    };

    /// <summary>A group with a gun and a pylon the plane has own a field; the rest own none.</summary>
    public override CampaignCombo? Combo(int row)
    {
        _ = Working;
        if (row < Groups)
        {
            return Build.Guns[row].Calibre != null ? _fields[row] : null;
        }

        return row < AcceptRow && SortieOrder.HasPylon(Build, row - Groups) ? _fields[row] : null;
    }

    public override bool Focusable(int row) => row >= AcceptRow || Combo(row) != null;

    public override string RowText(int row) => row switch
    {
        AcceptRow => "ACCEPT LOADOUT",
        CancelRow => "CANCEL LOADOUT",
        _ => Combo(row)?.Text ?? string.Empty,
    };

    /// <summary>A group's full load and what the hold has of it, or a pylon's rack and stock.</summary>
    public override string Detail(int row)
    {
        if (row < Groups && Build.Guns[row].Calibre is { } calibre)
        {
            var kind = Working.Guns[row];
            int full = Draft.FullLoad(Draft.AmmoSeat, row, kind);
            return kind == AmmoKind.Slug
                ? string.Create(CultureInfo.InvariantCulture, $"{full} rounds of slug, without limit.")
                : string.Create(CultureInfo.InvariantCulture, $"{full} rounds, {Draft.State.Hold.RoundsOf(new AmmoLine(calibre, kind))} in the hold.");
        }

        if (row >= Groups && row < AcceptRow && Working.Pylons[row - Groups] is { } rocket)
        {
            bool loads = Draft.Allows(Draft.AmmoSeat, Working, row - Groups);
            return string.Create(CultureInfo.InvariantCulture,
                $"A rack of {Draft.Rack(rocket)}, {Draft.State.Hold.RocketsOf(rocket)} in the hold.{(loads ? string.Empty : " Not enough: the pylon flies empty.")}");
        }

        return string.Empty;
    }

    /// <summary>Both panes at once, as the original's: the upper the group, the lower the pylon.</summary>
    public override int DetailRow(BoardDetailPane pane, int row) => pane == BoardDetailPane.Upper
        ? (row < Groups ? row : FirstWith(0, Groups))
        : (row >= Groups && row < AcceptRow ? row : FirstWith(Groups, AcceptRow));

    public override bool Step(int row, int dir) => dir != 0 && Combo(row) is { } combo && Take(row, combo.Next(dir));

    public override bool Accept(int row) =>
        Combo(row) is { } combo && (combo.Confirm() is { } picked ? Take(row, picked) : combo.Expand());

    /// <summary>Writes the working copy into the seat's pick.</summary>
    public void Commit()
    {
        Draft.Commit(Draft.AmmoSeat, Working);
        Discard();
    }

    /// <summary>Closes an open list first; false when none was open.</summary>
    public override bool Back() => _fields.Any(f => f.Collapse());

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

    private int FirstWith(int from, int to)
    {
        for (int row = from; row < to; row++)
        {
            if (Combo(row) != null)
            {
                return row;
            }
        }

        return -1;
    }

    private SeatPick Load()
    {
        var pick = Draft.Picks[Draft.AmmoSeat];
        var held = Draft.State.Hold.Rockets.Select(r => r.Key).ToList();
        for (int g = 0; g < Groups; g++)
        {
            int group = g;
            _fields[g].Load(Enum.GetValues<AmmoKind>().Select(Draft.Career.AmmoLabel).ToList(), (int)pick.Guns[g]);
            _fields[g].Allowed = entry => Draft.Allows(Draft.AmmoSeat, With(group, (AmmoKind)entry, null));
        }

        for (int c = 0; c < Cells; c++)
        {
            int cell = c;
            var ids = new List<string?> { null };
            ids.AddRange(held.Append(pick.Pylons[c]).OfType<string>().Distinct());
            _rockets[c] = ids;

            // The kept rocket the hold cannot fill stays picked, worded as flying empty, never set to None.
            bool empty = pick.Pylons[c] != null && !Draft.Loaded(Draft.AmmoSeat, c);
            _fields[Groups + c].Load(ids.Select(id => id == null ? "None"
                : Draft.Career.RocketLabel(id) + (empty && id == pick.Pylons[c] ? EmptyRack : string.Empty)).ToList(), ids.IndexOf(pick.Pylons[c]));
            _fields[Groups + c].Allowed = entry => Draft.Allows(Draft.AmmoSeat, With(null, null, (cell, _rockets[cell][entry])), cell);
        }

        return pick;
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
