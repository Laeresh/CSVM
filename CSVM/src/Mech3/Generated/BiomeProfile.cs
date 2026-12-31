using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSVM.Mech3.Vegetation;

namespace CSVM.Mech3.Generated;

/// <summary>
/// A generated world's biome as data. It names the borrowed chapter and the textures and plants of its ground kinds,
/// and holds the numbers its fields are tuned by. One file per biome, <c>data/generated_tiles/&lt;biome&gt;_profile.json</c>
/// beside its tiles, in snake_case JSON the tile tools read too. The mechanics stay in <see cref="GeneratedWorld"/>,
/// <see cref="GeneratedStones"/> and <see cref="GeneratedMap"/>, and the ground kinds keep their fixed roles there.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/BiomeProfile.cs.
/// </summary>
public sealed record BiomeProfile
{
    /// <summary>The sea layout of a world with no sea.</summary>
    public const string Landlocked = "landlocked";

    /// <summary>The sea layout a <c>&lt;biome&gt;-coast</c> stage asks for: open sea along -z, the coast inland of it.</summary>
    public const string Coast = "coast";

    /// <summary>The sea layout of an island world: the border all sea and several islands in it.</summary>
    public const string Archipelago = "archipelago";

    /// <summary>A biome's own lighting table and cloud shadow table (<see cref="SkyFile"/>), each in the shared table's form.</summary>
    public const string LightingFile = "lighting.json", CloudShadowFile = "cloud_shadows.json";

    private const string FileSuffix = "_profile.json";

    // Every key must be present (the members are required) and none unknown, so a misspelt value fails the load. An
    // enum is its lower-case name, never a number.
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    // The sea layouts the code lays; a profile listing another fails its load.
    private static readonly string[] SeaLayouts = { Landlocked, Coast, Archipelago };

    // Each profile read once, by path.
    private static readonly ConcurrentDictionary<string, BiomeProfile> Read = new(StringComparer.Ordinal);

    /// <summary>The time of day a sky state (<see cref="SkyState"/>) stands for.</summary>
    public enum SkyTime
    {
        Dawn,
        Day,
        Dusk,
        Night,
    }

    /// <summary>A weather overlaid on a sky (data/weather_kinds.json, read by <c>WeatherState.Overlay</c>). The two defaults
    /// change nothing: <see cref="Authored"/> is a chapter's own weather, <see cref="Light"/> a biome's own sky.</summary>
    public enum WeatherKind
    {
        Authored,
        Clear,
        Light,
        Medium,
        Heavy,
        Rain,
        Storm,
        Sandstorm,
    }

    /// <summary>The kinds a chapter offers outside the campaign, its default first. No chapter has a sandstorm.</summary>
    public static IReadOnlyList<WeatherKind> ChapterKinds { get; } =
        new[] { WeatherKind.Authored, WeatherKind.Clear, WeatherKind.Medium, WeatherKind.Heavy, WeatherKind.Rain, WeatherKind.Storm };

    /// <summary>Where the profiles sit, beside their tile sets, read through Godot so an exported build finds them in the pck.
    /// The test assembly binds the repository's folder, since <c>res://</c> needs the engine.</summary>
    public static string Folder { get; internal set; } = "res://data/generated_tiles";

    /// <summary>The biomes a stage can name: one per <c>&lt;biome&gt;_profile.json</c> in <see cref="Folder"/>, sorted.</summary>
    public static IReadOnlyList<string> Known =>
        (Folder.StartsWith("res://", StringComparison.Ordinal) ? Godot.DirAccess.GetFilesAt(Folder) : Directory.GetFiles(Folder).Select(Path.GetFileName))
        .Where(f => f!.EndsWith(FileSuffix, StringComparison.Ordinal)).Select(f => f![..^FileSuffix.Length]).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Every number a lab can tune: its key, the dotted snake_case path of the file (<c>hills.depth</c>), and
    /// whether it is whole. The lists (the sea colour) are left out.</summary>
    public static IReadOnlyList<(string Key, bool Whole)> Numbers { get; } = NumbersOf(typeof(BiomeProfile), string.Empty);

    /// <summary>The biome's name, as the stage spec and a port name it.</summary>
    public required string Biome { get; init; }

    /// <summary>The chapter whose world, sky, sea and clutter the biome borrows.</summary>
    public required string Chapter { get; init; }

    /// <summary>Where a flight starts when nothing placed it, metres over the middle.</summary>
    public required float SpawnAltitude { get; init; }

    /// <summary>Metres a career lane flies over the highest ground near each of its points.</summary>
    public required float LaneClearance { get; init; }

    /// <summary>Metres a valley lane flies over the highest ground near it. Above 0 a world with valley lines flies its
    /// patrols down its valleys and through its water gaps (<c>GeneratedSites</c>). At 0 it keeps the tile lanes.</summary>
    public required float ValleyClearance { get; init; }

    public required GroundNames Grounds { get; init; }

    /// <summary>The tile tool's rock rule: a 64 m quad whose corners spread more than this a metre is rock.</summary>
    public required float RockSlope { get; init; }

    /// <summary>Degrees the rock's texture turns from world x. A world with <see cref="ParallelRidges"/> adds its strike's
    /// heading, so the beds run along the contour. A turn of 0 with no ridges maps rock unturned.</summary>
    public required float RockTurn { get; init; }

    /// <summary>Sand or scrub whose lowest corner stands below this, metres, is beach.</summary>
    public required float BeachTop { get; init; }

    /// <summary>Metres across the ground above <see cref="BeachTop"/> over which the beach's edge overlay fades. Above 0
    /// the beach is cut along the height contour and the waterline; 0 draws it per quad.</summary>
    public required float BeachBlend { get; init; }

    public required GroundEdgeTune GroundEdges { get; init; }

    public required RockFaceTune RockFace { get; init; }

    public required ShallowsTune Shallows { get; init; }

    public required SurfTune Surf { get; init; }

    public required SeaTune Sea { get; init; }

    public required ToneTune Tone { get; init; }

    public required DensityTune Density { get; init; }

    public required SwellTune Swell { get; init; }

    public required HillTune Hills { get; init; }

    public required RidgeTune Ridges { get; init; }

    public required ParallelRidgeTune ParallelRidges { get; init; }

    public required LineTune Lines { get; init; }

    public required VolcanoTune Volcanoes { get; init; }

    public required ReefTune Reefs { get; init; }

    public required ChannelTune Channels { get; init; }

    public required PlantTune Plants { get; init; }

    public required JungleTune Jungle { get; init; }

    public required BeachPalmTune BeachPalms { get; init; }

    public required StoneTune Stones { get; init; }

    public required TumbleweedTune Tumbleweeds { get; init; }

    public required MapTune Map { get; init; }

    public required PadTune Pads { get; init; }

    public required SetPieceTune SetPieces { get; init; }

    public required BreaksTune Breaks { get; init; }

    public required ButteTune Buttes { get; init; }

    public required MesaTune Mesas { get; init; }

    public required FieldTune Fields { get; init; }

    public required SettlementTune Settlements { get; init; }

    public required CoalTownTune CoalTowns { get; init; }

    public required FarmTune Farms { get; init; }

    public required CampTune Camps { get; init; }

    public required RoadTune Roads { get; init; }

    public required TreeTune Trees { get; init; }

    public required ForestTune Forest { get; init; }

    public required SkyTune Sky { get; init; }

    public required SortieTune Sortie { get; init; }

    /// <summary>The dirt track's picture, which a survey track and a farm's or camp's road draw alike. The fields or the
    /// roads name it, and <see cref="Parse"/> refuses two names for it.</summary>
    internal string TrackPicture => Fields.TrackEdge.Length > 0 ? Fields.TrackEdge : Roads.Texture;

    /// <summary>A valley farmstead's yard and its edge: the farms' own where they name one, else the settlements' yard ground.
    /// The two differ only where <see cref="GroundNames.Yard"/> is a coal town's waste.</summary>
    internal (string Ground, string Edge) FarmYard => Farms.YardTexture.Length > 0 ? (Farms.YardTexture, Farms.YardTexture + "_edge")
        : (Grounds.Yard?.Texture ?? string.Empty, Grounds.Yard?.Edge ?? string.Empty);

    /// <summary>The ground a coal town's spoil heaps and works draw: their own where the profile names it, else the yard's.</summary>
    internal GroundLook? Waste => Grounds.Waste ?? Grounds.Yard;

    /// <summary>The kind <paramref name="name"/> names, its lower-case name in any case; null for none.</summary>
    public static WeatherKind? KindNamed(string? name) =>
        name is { Length: > 0 } && char.IsLetter(name[0]) && Enum.TryParse<WeatherKind>(name, ignoreCase: true, out var kind) ? kind : null;

    /// <summary>The name a file and a flag spell <paramref name="kind"/> with.</summary>
    public static string NameOf(WeatherKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>The profile of <paramref name="biome"/>, in any case, read on first use. Null for a name <see cref="Known"/>
    /// lacks; a profile whose <see cref="Biome"/> is not its file's name throws.</summary>
    public static BiomeProfile? Named(string biome) =>
        Known.FirstOrDefault(k => k.Equals(biome, StringComparison.OrdinalIgnoreCase)) is { } name
            ? Read.GetOrAdd(FileOf(name), path => Load(path) is { } p && p.Biome == name ? p
                : throw new InvalidOperationException($"generated world: the biome profile at {path} names another biome"))
            : null;

    /// <summary>The profile file of <paramref name="biome"/> in <see cref="Folder"/>.</summary>
    public static string FileOf(string biome) => $"{Folder}/{biome}{FileSuffix}";

    /// <summary>One of <paramref name="biome"/>'s own sky files beside its profile, <c>&lt;biome&gt;_&lt;file&gt;</c>: its
    /// <c>lighting.json</c>, its <c>cloud_shadows.json</c>, and a <c>&lt;state&gt;_weather.zrd.json</c> a state.</summary>
    public static string SkyFile(string biome, string file) => $"{Folder}/{biome.ToLowerInvariant()}_{file}";

    /// <summary>Puts <paramref name="profile"/> in place of its biome's read profile, so every later <see cref="Named"/>
    /// reader (the next solve, the next session build, a career's sites) lays it. The biome lab's apply.</summary>
    public static void Replace(BiomeProfile profile) => Read[FileOf(profile.Biome)] = profile;

    /// <summary>The profile in <paramref name="json"/>, no file IO and no engine call. A missing or unknown key, a ground
    /// name the code reads left out, or a sea colour not of three throws <see cref="JsonException"/>. So do sea layouts
    /// outside the known ones or listed twice, and an island count range below one or upside down.</summary>
    public static BiomeProfile Parse(string json)
    {
        var p = JsonSerializer.Deserialize<BiomeProfile>(json, Json) ?? throw new JsonException("no biome profile");
        var g = p.Grounds;
        var layouts = p.Sea.Layouts;
        if (g.Sand.Replaces == null || g.Sand.Bare == null || g.Scrub.Replaces == null || g.Scrub.Bare == null || g.Scrub.Edge == null
            || g.Rock.Replaces == null || g.Rock.Edge == null || g.Beach.Edge == null || p.Map.SeaColour.Count != 3 || p.Map.ShallowColour.Count != 3 || p.Map.RoadColour.Count != 3 || p.Map.YardColour.Count != 3
            || layouts.Count == 0 || layouts.Distinct().Count() != layouts.Count || layouts.Except(SeaLayouts).Any()
            || p.Sea.IslandsMin < 1 || p.Sea.IslandsMax < p.Sea.IslandsMin)
        {
            throw new JsonException($"a biome profile names sand's, scrub's and rock's chapter texture, sand's and scrub's bare, scrub's, rock's and beach's edge, a sea, shallow, road and yard colour of three each, its sea layouts from {string.Join(", ", SeaLayouts)}, each once, and at least one island, no more than its most");
        }
        if (p.Fields.SeedShare > 0 && (g.WheatRipe == null || g.WheatYoung == null || g.Fallow == null || g.Stubble == null || g.Scoured == null
            || p.TrackPicture.Length == 0 || p.Fields.TrackJunction.Length == 0 || p.Fields.Split < 2))
        {
            throw new JsonException("a biome profile that lays a survey grid names its five field grounds and its track textures, and splits a section at least in two");
        }
        if (p.Fields.TownRoad.Length > 0 && p.Fields.SeedShare <= 0)
        {
            throw new JsonException("a biome profile's town road runs on the survey grid's tracks");
        }
        if (p.Breaks.CrossingShare > 0f && (p.Fields.SeedShare <= 0 || p.Breaks.CrossingGrade <= 0f))
        {
            throw new JsonException("a biome profile's ways through the breaks follow the survey grid's lines, at a grade above 0");
        }
        if (p.Fields.TrackEdge.Length > 0 && p.Roads.Texture.Length > 0 && p.Fields.TrackEdge != p.Roads.Texture)
        {
            throw new JsonException("a biome profile's survey tracks and its roads draw one picture, named in either group or alike in both");
        }
        if ((p.Fields.CornShare > 0 && g.Corn == null) || (p.Fields.HayShare > 0 && g.Hay == null)
            || (p.Farms.FarmsMax > 0 && (g.WheatRipe == null || g.WheatYoung == null || g.Fallow == null || g.Stubble == null
                || p.Farms.FringeTexture.Length == 0 || p.FarmYard.Ground.Length == 0 || p.FarmYard.Edge.Length == 0 || p.TrackPicture.Length == 0 || p.Roads.Width <= 0f)))
        {
            throw new JsonException("a biome profile that grows corn or hay names its ground, and one that lays farms its four field grounds, fringe, yard, and a road's width and picture");
        }
        if (p.Camps.CampsMax + p.Camps.HideoutsMax > 0 && (p.Camps.DirtTexture.Length == 0 || p.Farms.FringeTexture.Length == 0
            || p.TrackPicture.Length == 0 || p.Roads.Width <= 0f))
        {
            throw new JsonException("a biome profile that lays camps names their dirt, the farms' fringe that edges it, and a road's width and picture");
        }
        CheckKits(p, "settlements.farm_kits", p.Settlements.FarmsPerSection > 0f, p.Settlements.FarmKits, GeneratedKits.YardFarms.Keys);
        CheckKits(p, "settlements.base_kits", p.Settlements.BasesMax > 0, p.Settlements.BaseKits, GeneratedKits.YardCamps.Keys);
        CheckKits(p, "settlements.town_kits", p.Settlements.TownsMax > 0, p.Settlements.TownKits, GeneratedKits.StreetTowns.Keys);
        CheckKits(p, "settlements.barn_kits", p.Settlements.BarnsMax > 0, p.Settlements.BarnKits, GeneratedKits.Barns.Keys);
        CheckKits(p, "coal_towns.kits", p.CoalTowns.TownsMax > 0, p.CoalTowns.Kits, GeneratedKits.CoalTowns.Keys);
        CheckKits(p, "farms.kits", p.Farms.FarmsMax > 0, p.Farms.Kits, GeneratedKits.Farmsteads.Keys);
        CheckFarmLines(p);
        CheckKits(p, "camps.camp_kits", p.Camps.CampsMax > 0, p.Camps.CampKits, GeneratedKits.LumberCamps.Keys);
        CheckKits(p, "camps.hideout_kits", p.Camps.HideoutsMax > 0, p.Camps.HideoutKits, GeneratedKits.Hideouts.Keys);
        CheckSearch(p, "camps.camp_search", p.Camps.CampsMax > 0, p.Camps.CampSearch, GeneratedCamps.CampSearches);
        CheckSearch(p, "camps.hideout_search", p.Camps.HideoutsMax > 0, p.Camps.HideoutSearch, GeneratedCamps.HideoutSearches);
        CheckTownsAndBelts(p);
        CheckForest(p);
        if (p.SetPieces.DamShare > 0 && (p.SetPieces.DamTile.Length == 0 || p.ParallelRidges.SeedShare <= 0 || p.SetPieces.DamLength <= 0f || p.SetPieces.DamCrest <= p.SetPieces.DamLevel))
        {
            throw new JsonException("a biome profile that lays dams (set_pieces.dam_share) lays parallel ridges and names the dam's tile, length, and a crest over its level");
        }
        if (p.SetPieces.HarbourShare > 0 && (p.SetPieces.HarbourTiles.Count == 0 || p.Grounds.Yard == null || p.Sea.Layouts.All(l => l == Landlocked)))
        {
            throw new JsonException("a biome profile that lays harbours (set_pieces.harbour_share) names their tiles and grounds.yard, and has a sea");
        }
        if (p.SetPieces.FortShare > 0 && p.Grounds.Yard == null)
        {
            throw new JsonException("a biome profile that lays forts (set_pieces.fort_share) names grounds.yard");
        }
        if (p.SetPieces.RuinShare > 0 && !SetPieceKit.Ruins.ContainsKey(p.SetPieces.Ruin))
        {
            throw new JsonException($"a biome profile that lays ruins (set_pieces.ruin_share) names one of {string.Join(", ", SetPieceKit.Ruins.Keys)} as set_pieces.ruin");
        }
        if (p.Tumbleweeds.Count > 0 && (p.Tumbleweeds.Folder.Length == 0 || p.Tumbleweeds.Model.Length == 0))
        {
            throw new JsonException("a biome profile that rolls tumbleweeds names their model's folder and file");
        }
        if (new[] { g.Sand, g.Scrub, g.Rock, g.Paved, g.Beach, g.WheatRipe, g.WheatYoung, g.Fallow, g.Stubble, g.Scoured, g.Corn, g.Hay, g.Yard, g.Waste }
            .Any(l => l?.Cover is { } c && !Enum.TryParse<GroundCover.Cover>(c, ignoreCase: true, out _)))
        {
            throw new JsonException("a ground's cover is grass or crop");
        }
        bool breaks = p.Lines.RiverSource == LineTune.BreaksRiver;
        if ((!breaks && p.Lines.RiverSource != LineTune.RidgesRiver)
            || (breaks && (p.Breaks.SeedShare <= 0 || (p.Lines.RailShare > 0 && p.Lines.RailRoute != LineTune.OpenRoute))))
        {
            throw new JsonException($"the {p.Biome} profile's lines.river_source is {LineTune.RidgesRiver} or {LineTune.BreaksRiver}, the latter with a breaks.seed_share and an open rail or none");
        }
        var names = p.Sky.States.Select(s => s.Name).ToList();
        if (names.Any(n => n.Length == 0) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count
            || (names.Count > 0 && p.Sky.Default(SkyTime.Day) == null))
        {
            throw new JsonException("a sky state has a name of its own, and a biome with any lists a day sky");
        }
        var kinds = p.Sky.Weather.Keys.Select(KindNamed).ToList();
        if (kinds.Any(k => k is null or WeatherKind.Authored) || !kinds.Contains(WeatherKind.Light) || p.Sky.Weather.Values.Any(w => w < 0)
            || (kinds.Contains(WeatherKind.Sandstorm) && p.Sky.DustColour is not { Count: 3 }))
        {
            throw new JsonException("a biome's sky weather weighs kinds of weather other than authored, light among them, none below zero, and one with a sandstorm names a dust colour of three");
        }
        if (new[] { p.Sortie.Battery, p.Sortie.Gun }.Any(g => g != null && (!GeneratedModels.Names.Contains(g) || GeneratedModels.RigOf(g) == null))
            || (p.Sortie.Gun != null && p.Sortie.Battery == null)
            || p.Sortie.Dump.Values.Any(m => !GeneratedModels.Names.Contains(m)))
        {
            throw new JsonException("a biome's sortie models are generated models, its battery and light gun ones with a gun rig, a light gun beside a battery");
        }

        return p;
    }

    /// <summary>The profile at <paramref name="path"/>, a <c>res://</c> path through Godot or a file path. A generated
    /// world cannot build without it, so a missing or unreadable file throws.</summary>
    public static BiomeProfile Load(string path)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                throw new FileNotFoundException("no biome profile", path);
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            throw new InvalidOperationException($"generated world: cannot read the biome profile at {path} ({e.Message})", e);
        }
    }

    /// <summary>The profile file <paramref name="text"/> carrying <paramref name="profile"/>'s numbers. A number that differs
    /// takes its shortest round-trip form and every other byte stays, so an unedited profile writes its file back as it was.
    /// Throws <see cref="InvalidOperationException"/> where the two differ in more than numbers.</summary>
    public static string Write(string text, BiomeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        byte[] file = Encoding.UTF8.GetBytes(text);
        var was = Raw(JsonSerializer.SerializeToUtf8Bytes(Parse(text), Json));
        var now = Raw(JsonSerializer.SerializeToUtf8Bytes(profile, Json));
        var written = new List<byte>(file.Length);
        int at = 0;
        foreach (var (key, start, length) in NumberSpans(file).Where(s => was[s.Key] != now[s.Key]))
        {
            written.AddRange(file[at..start]);
            written.AddRange(Encoding.UTF8.GetBytes(now[key]));
            at = start + length;
        }

        written.AddRange(file[at..]);
        string result = Encoding.UTF8.GetString(written.ToArray());
        return Parse(result).ToJson() == profile.ToJson() ? result
            : throw new InvalidOperationException($"the {profile.Biome} profile differs from its file in more than its numbers, which a write keeps");
    }

    /// <summary>Each number that differs between <paramref name="from"/> and <paramref name="to"/>, as
    /// <c>key from -&gt; to</c>, in <see cref="Numbers"/>' order.</summary>
    public static IReadOnlyList<string> Changes(BiomeProfile from, BiomeProfile to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var a = Raw(JsonSerializer.SerializeToUtf8Bytes(from, Json));
        var b = Raw(JsonSerializer.SerializeToUtf8Bytes(to, Json));
        return Numbers.Where(n => a[n.Key] != b[n.Key]).Select(n => $"{n.Key} {a[n.Key]} -> {b[n.Key]}").ToList();
    }

    /// <summary>The number at <paramref name="key"/>, one of <see cref="Numbers"/>.</summary>
    public double Number(string key) =>
        double.Parse(Raw(JsonSerializer.SerializeToUtf8Bytes(this, Json))[key], CultureInfo.InvariantCulture);

    /// <summary>A copy with the number at <paramref name="key"/> set to <paramref name="value"/>. Throws
    /// <see cref="ArgumentException"/> for a key naming no number, and <see cref="JsonException"/> for a fraction in a whole one.</summary>
    public BiomeProfile With(string key, double value)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(this, Json);
        var (_, start, length) = NumberSpans(json).FirstOrDefault(s => s.Key == key);
        if (length == 0)
        {
            throw new ArgumentException($"'{key}' names no number of a biome profile", nameof(key));
        }

        byte[] edited = [.. json[..start], .. Encoding.UTF8.GetBytes(value.ToString("R", CultureInfo.InvariantCulture)), .. json[(start + length)..]];
        return Parse(Encoding.UTF8.GetString(edited));
    }

    /// <summary>The profile as compact snake_case JSON, equal for equal profiles.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    // Refuses a kit the group's table lacks, a share not above 0, and a group that lays its feature and names no kit.
    private static void CheckKits(BiomeProfile p, string group, bool lays, IReadOnlyDictionary<string, double> kits, IEnumerable<string> known)
    {
        if (kits.Keys.Except(known).FirstOrDefault() is { } unknown)
        {
            throw new JsonException($"the {p.Biome} profile's {group} names '{unknown}', which is no kit of that kind: {string.Join(", ", known)}");
        }
        if (kits.Values.Any(s => s <= 0.0) || (lays && kits.Count == 0))
        {
            throw new JsonException($"the {p.Biome} profile's {group} gives each kit a share above 0, and names one where its count lays any");
        }
    }

    // Refuses a kind of line GeneratedFarms does not know, one no world of the profile holds, and farms with no line to follow.
    private static void CheckFarmLines(BiomeProfile p)
    {
        foreach (string kind in p.Farms.Lines)
        {
            if (!GeneratedFarms.Lines.TryGetValue(kind, out var line))
            {
                throw new JsonException($"the {p.Biome} profile's farms.lines names '{kind}', which is no kind of line: {string.Join(", ", GeneratedFarms.Lines.Keys)}");
            }
            if (!line.Held(p))
            {
                throw new JsonException($"the {p.Biome} profile's farms.lines names {kind}, and its worlds hold none without {line.Needs}");
            }
        }
        if (p.Farms.Lines.Distinct().Count() != p.Farms.Lines.Count || (p.Farms.FarmsMax > 0 && p.Farms.Lines.Count == 0))
        {
            throw new JsonException($"the {p.Biome} profile's farms.lines names each kind of line once, and at least one where farms_max lays any");
        }
    }

    // Refuses a search for ground the placer does not know, one no world of the profile can hold, and a feature laid with no search.
    private static void CheckSearch(BiomeProfile p, string key, bool lays, string search, IReadOnlyDictionary<string, (Func<BiomeProfile, bool> Held, string Needs)> known)
    {
        if (search.Length == 0 && !lays)
        {
            return;
        }
        if (!known.TryGetValue(search, out var found))
        {
            throw new JsonException($"the {p.Biome} profile's {key} names '{search}', which is no search of that kind: {string.Join(", ", known.Keys)}");
        }
        if (!found.Held(p))
        {
            throw new JsonException($"the {p.Biome} profile's {key} names {search}, and its worlds hold no such ground without {found.Needs}");
        }
    }

    // Refuses coal towns with no siding to stand at or no ground of their own for their waste. Refuses settlements and
    // section-line belts with no survey grid, and trees whose role names no model.
    private static void CheckTownsAndBelts(BiomeProfile p)
    {
        var (s, t, rail) = (p.Settlements, p.Trees, GeneratedFarms.Lines["rails"]);
        bool settled = s.FarmsPerSection > 0f || s.TownsMax > 0 || s.BasesMax > 0 || s.BarnsMax > 0;
        bool belts = t.BeltShare > 0 || t.FarmBeltShare > 0;
        int rows = Math.Max(t.RowsMin, t.RowsMax);
        void Refuse(bool bad, string says)
        {
            if (bad)
            {
                throw new JsonException($"the {p.Biome} profile's {says}");
            }
        }

        if (p.CoalTowns.TownsMax > 0)
        {
            Refuse(!rail.Held(p), $"coal_towns.towns_max lays coal towns, and its worlds hold no rail without {rail.Needs}");
            Refuse(p.Lines.SidingsMax <= 0, "coal_towns.towns_max lays coal towns at sidings, and lines.sidings_max lays none");
            Refuse(p.Waste == null, "coal_towns.towns_max lays coal towns, and neither grounds.waste nor grounds.yard names their waste");
            Refuse(p.Grounds.Waste == null && (settled || (p.Farms.FarmsMax > 0 && p.Farms.YardTexture.Length == 0)),
                "coal_towns.towns_max lays coal towns beside farm yards drawn in grounds.yard, so grounds.waste names the towns' own waste");
        }
        Refuse(p.Fields.SeedShare <= 0 && settled, "settlements lays settlements, and its worlds hold no survey grid without fields.seed_share");
        Refuse(p.Fields.SeedShare <= 0 && t.BeltShare > 0, "trees.belt_share lays belts on section lines, and its worlds hold no survey grid without fields.seed_share");
        foreach (var (key, look, stands) in new[]
        {
            ("middle_tree", t.MiddleTree, (belts && rows > 0) || t.YardTreesMax > 0),
            ("outer_tree", t.OuterTree, belts && rows > 1),
            ("dead_tree", t.DeadTree, t.DeadMax > 0),
        })
        {
            Refuse(look == null ? stands : look.Folder.Length == 0 || look.Model.Length == 0 || look.Far.Length == 0 || look.Width <= 0f,
                $"trees.{key} names a folder, a model, its far stand-in and a width above 0 where the trees counts stand any");
        }
    }

    // Refuses a forest with no trees, no floor picture, a length that divides at 0, or cut-overs with no line to lie by.
    private static void CheckForest(BiomeProfile p)
    {
        var t = p.Forest;
        if (t.SeedShare <= 0f)
        {
            return;
        }
        void Refuse(bool bad, string says)
        {
            if (bad)
            {
                throw new JsonException($"the {p.Biome} profile's {says}");
            }
        }

        Refuse(t.Models.Length == 0, "forest.seed_share lays a forest, and forest.models names no tree set");
        Refuse(t.Floor.Length == 0, "forest.seed_share lays a forest, and forest.floor names no picture for its ground");
        foreach (var (key, metres) in new[]
        {
            ("spacing", t.Spacing), ("gap_block", t.GapBlock), ("pine_clump_metres", t.PineClumpMetres), ("edge_soft", t.EdgeSoft), ("fray_metres", t.FrayMetres),
            ("woodlot_metres", t.WoodlotMetres), ("tile_metres", t.TileMetres), ("crown_metres", t.CrownMetres),
            ("patch_metres", t.PatchMetres.DefaultIfEmpty().Min()), ("age_metres", t.AgeMetres.DefaultIfEmpty().Min()),
            ("fencerow_along", t.FencerowShare > 0f ? t.FencerowAlong : 1f), ("fencerow_across", t.FencerowShare > 0f ? t.FencerowAcross : 1f),
        })
        {
            Refuse(metres <= 0f, $"forest.seed_share lays a forest, and forest.{key} is a length above 0");
        }
        Refuse(t.SheetMetres.DefaultIfEmpty().Min() <= 0f, "forest.seed_share lays a forest, and forest.sheet_metres starts its far canopy past 0 for every 3D Scenery word");
        var (rivers, rail) = (GeneratedFarms.Lines["rivers"], GeneratedFarms.Lines["rails"]);
        Refuse(t.CutsMax > 0 && !rivers.Held(p) && !rail.Held(p), $"forest.cuts_max lays cut-overs, and its worlds hold no line for them to lie by without {rivers.Needs} or {rail.Needs}");
    }

    // The numbers of a record type and the records nested in it, by reflection, so a new key needs no list kept beside it.
    private static List<(string Key, bool Whole)> NumbersOf(Type type, string prefix) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).SelectMany(p =>
        {
            string key = prefix + JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name);
            return p.PropertyType == typeof(int) ? new[] { (key, true) }
                : p.PropertyType == typeof(float) || p.PropertyType == typeof(double) ? new[] { (key, false) }
                : p.PropertyType.DeclaringType == typeof(BiomeProfile) ? NumbersOf(p.PropertyType, key + ".").ToArray()
                : Array.Empty<(string, bool)>();
        }).ToList();

    // Every number token's dotted key (a list element by its index), byte offset and length, in document order.
    private static List<(string Key, int Start, int Length)> NumberSpans(byte[] json)
    {
        var spans = new List<(string, int, int)>();
        var path = new List<string>();
        var next = new List<int>(); // per open container: an array's next index, or -1 for an object
        string name = string.Empty;
        var reader = new Utf8JsonReader(json);
        while (reader.Read())
        {
            var token = reader.TokenType;
            if (token == JsonTokenType.PropertyName)
            {
                name = reader.GetString()!;
                continue;
            }

            if (token is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                next.RemoveAt(next.Count - 1);
                if (path.Count > 0)
                {
                    path.RemoveAt(path.Count - 1);
                }

                continue;
            }

            string leaf = next.Count == 0 ? string.Empty : next[^1] < 0 ? name : (next[^1]++).ToString(CultureInfo.InvariantCulture);
            if (token is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                if (next.Count > 0)
                {
                    path.Add(leaf);
                }

                next.Add(token == JsonTokenType.StartArray ? 0 : -1);
            }
            else if (token == JsonTokenType.Number)
            {
                spans.Add((string.Join('.', path.Append(leaf)), (int)reader.TokenStartIndex, reader.ValueSpan.Length));
            }
        }

        return spans;
    }

    private static Dictionary<string, string> Raw(byte[] json) =>
        NumberSpans(json).ToDictionary(s => s.Key, s => Encoding.UTF8.GetString(json, s.Start, s.Length));

    /// <summary>The names each ground kind draws with. Sand, scrub and rock answer the borrowed chapter's
    /// <see cref="GroundLook.Replaces"/>, so its clutter templates and Rich picks key on them. The sea is the chapter's own.</summary>
    public sealed record GroundNames
    {
        public required GroundLook Sand { get; init; }
        public required GroundLook Scrub { get; init; }
        public required GroundLook Rock { get; init; }
        public required GroundLook Paved { get; init; }
        public required GroundLook Beach { get; init; }

        /// <summary>The strength of the ground pictures' fine detail near the camera (ShaderText.FineDetailFunction); 0 draws none.</summary>
        public required float Detail { get; init; }

        /// <summary>The survey grid's field kinds (<see cref="FieldTune"/>), named only by a biome that lays one.</summary>
        public GroundLook? WheatRipe { get; init; }
        public GroundLook? WheatYoung { get; init; }
        public GroundLook? Fallow { get; init; }
        public GroundLook? Stubble { get; init; }
        public GroundLook? Scoured { get; init; }

        /// <summary>Corn and hay, two more field kinds for a profile whose <see cref="FieldTune"/> shares grow them.</summary>
        public GroundLook? Corn { get; init; }
        public GroundLook? Hay { get; init; }

        /// <summary>The ground a farm, pirate base or town yard draws (<see cref="GeneratedSettlements"/>); without it a
        /// yard draws bare prairie.</summary>
        public GroundLook? Yard { get; init; }

        /// <summary>The waste a coal town's heaps and works draw (<see cref="GeneratedCoalTowns"/>). Without it they draw
        /// <see cref="Yard"/>, so a biome with farm yards in that ground names both.</summary>
        public GroundLook? Waste { get; init; }
    }

    /// <summary>A ground kind's texture and edge overlay (<c>data/generated_ground</c> file stems), the chapter texture it
    /// answers, and the name its bare quads take. A bare quad draws the same picture under a name nothing keys on.
    /// <see cref="Cover"/> names the ground cover it grows under Rich, <c>grass</c> or <c>crop</c>. Its height is a
    /// share of that cover's, and its keep the share of lattice points that grow.</summary>
    public sealed record GroundLook
    {
        public required string Texture { get; init; }
        public string? Replaces { get; init; }
        public string? Bare { get; init; }
        public string? Edge { get; init; }
        public string? Cover { get; init; }

        // Nullable, so the lab's number list (NumbersOf) leaves them out: a biome without the ground has no number there.
        public float? CoverHeight { get; init; }
        public float? CoverKeep { get; init; }

        /// <summary>The saturation a texel of the picture needs to grow the cover (<see cref="CoverPick.MinSaturation"/>), so
        /// a mown field's cards stand on its windrows alone.</summary>
        public float? CoverMinSaturation { get; init; }

        /// <summary>The picture's metres between its painted rows, which the cards then stand on (<see cref="CoverPick.RowM"/>).
        /// The picture's recipe paints a row's middle half a spacing past each multiple of it.</summary>
        public float? CoverRows { get; init; }

        /// <summary>The sRGB colour the cards' tops turn, from <see cref="CoverTopFrom"/> of their height up
        /// (<see cref="GroundCover.Look"/>): a crop's tassels or seed heads.</summary>
        public IReadOnlyList<float>? CoverTopTint { get; init; }
        public float? CoverTopFrom { get; init; }

        /// <summary>The metres along a row one card art spans, so a tall crop's stalks stand apart (<see cref="GroundCover.Look"/>).</summary>
        public float? CoverArtSpan { get; init; }
    }

    /// <summary>How rock, scrub and sand meet. Above a <see cref="Metres"/> of 0 each border follows the share of its ground
    /// round each mesh vertex, warped by a noise of <see cref="Metres"/> a cell and <see cref="Noise"/> deep. The edge overlay
    /// fades over <see cref="Fade"/> metres across the border. A <see cref="Metres"/> of 0 draws each ground per quad.</summary>
    public sealed record GroundEdgeTune
    {
        public required float Metres { get; init; }
        public required float Noise { get; init; }
        public required float Fade { get; init; }

        /// <summary>Per 3D Scenery word, how far from its middle a tile draws whole before its far version takes over. The far
        /// version lays no edge strips, ledges or fine cuts; 0 draws the whole tile at every distance.</summary>
        public required IReadOnlyList<float> FarMetres { get; init; }

        /// <summary>Per 3D Scenery word, how far from a tile's middle its edge overlays draw, fading over the last fifth. They
        /// are the edge strips, talus, bank mud and field fringes; 0 draws them at every distance.</summary>
        public required IReadOnlyList<float> EdgeMetres { get; init; }
    }

    /// <summary>How a rock face breaks up into a frayed edge, ledges and talus (<see cref="Mech3.Generated.RockFace"/>, whose keys
    /// docs/architecture/Mech3.md lists). A <see cref="CutMetres"/> of 0 draws rock as <see cref="GroundEdgeTune"/> alone.</summary>
    public sealed record RockFaceTune
    {
        public required float CutMetres { get; init; }
        public required float Fray { get; init; }
        public required float FrayMetres { get; init; }
        public required float LedgeHeight { get; init; }
        public required float BenchShare { get; init; }
        public required float BenchKeep { get; init; }
        public required float KnotMetres { get; init; }
        public required float LipShade { get; init; }
        public required float LipTilt { get; init; }
        public required float TalusMetres { get; init; }
        public required string TalusTexture { get; init; }
        public required float TalusPerHa { get; init; }
    }

    /// <summary>The sea's shallows. Its vertex tint lightens to white within <see cref="NearMetres"/> of the coast and over a
    /// lagoon, fading out by <see cref="FarMetres"/>, as C3's sea sheet is coloured. A <see cref="FarMetres"/> of 0 tints none.</summary>
    public sealed record ShallowsTune
    {
        public required float NearMetres { get; init; }
        public required float FarMetres { get; init; }
    }

    /// <summary>The surf ring's reach seaward of the waterline, and the metres its texture repeats along the shore. It draws the
    /// chapter's <see cref="Texture"/>, or its <c>srf</c> ring where that is empty. Its U is <see cref="ShoreU"/> at the
    /// waterline and <see cref="SeaU"/> at the seaward edge.</summary>
    public sealed record SurfTune
    {
        public required float RingMetres { get; init; }
        public required float AlongMetres { get; init; }
        public required string Texture { get; init; }
        public required float ShoreU { get; init; }
        public required float SeaU { get; init; }
    }

    /// <summary>The biome's sea. A plain stage lays the first of <see cref="Layouts"/>; a <c>-coast</c> stage asks for
    /// <see cref="Coast"/>, refused where it is not listed. A coast falls within <see cref="CoastCells"/> of the open-sea strip,
    /// so the sea never pits the basin landward of them. The sea noise has a knot every <see cref="KnotCorners"/> lattice
    /// corners and is stretched by <see cref="NoiseGain"/> about 0.5 before its threshold.</summary>
    public sealed record SeaTune
    {
        public required IReadOnlyList<string> Layouts { get; init; }
        public required int CoastCells { get; init; }
        public required int KnotCorners { get; init; }
        public required double NoiseGain { get; init; }

        /// <summary>An <see cref="Archipelago"/>'s land, a share of the lattice corners, in <see cref="IslandsMin"/> to
        /// <see cref="IslandsMax"/> islands. Each is <see cref="SizeSpread"/> times the one before, none within
        /// <see cref="MarginCells"/> of the edge repeat. Its noise takes the same knot, weighed by the same gain against the
        /// islands' bumps.</summary>
        public required double LandShare { get; init; }
        public required int IslandsMin { get; init; }
        public required int IslandsMax { get; init; }
        public required double SizeSpread { get; init; }
        public required int MarginCells { get; init; }
    }

    /// <summary>The world-scale tone: metres per noise cell and depth of the brightness the vertex colours darken by, and
    /// of their warm hue shift.</summary>
    public sealed record ToneTune
    {
        public required float Metres { get; init; }
        public required float Depth { get; init; }
        public required float HueMetres { get; init; }
        public required float HueDepth { get; init; }
    }

    /// <summary>The density noise: metres per cell, and the value below which a quad goes bare of clutter and plants. Above
    /// <see cref="DenseAbove"/> its factor on plants and open-ground stones is densest (2); neutral (1) lies halfway.</summary>
    public sealed record DensityTune
    {
        public required float Metres { get; init; }
        public required float BareBelow { get; init; }
        public required float DenseAbove { get; init; }
    }

    /// <summary>The world swell: metres per noise cell, depth, and the tile height below which it fades out, so the sea stays
    /// at y = 0. With it the land rises by up to <see cref="InlandRise"/> metres (0 for none). The rise grows with the share
    /// of land within <see cref="InlandMetres"/>, from a straight shore's half to all. So a coastal plain climbs inland, and
    /// a small island stays low.</summary>
    public sealed record SwellTune
    {
        public required float Metres { get; init; }
        public required float Depth { get; init; }
        public required float AboveSea { get; init; }
        public required float InlandRise { get; init; }
        public required float InlandMetres { get; init; }
    }

    /// <summary>The hill field. Crests follow the middle contour of a warped two-octave noise of <see cref="Metres"/> a step, up to
    /// <see cref="Depth"/> high, where a region noise passes <see cref="RegionAbove"/>. Hills lie whole on tile ground up to
    /// <see cref="Basin"/> and fade out from <see cref="SeaHigh"/> down to the beach top. A pin holds them flat, fading back
    /// <see cref="HoldBeyond"/> past its box. They thin where <see cref="ClearShare"/> of the ground within
    /// <see cref="ClearMetres"/> stands over the basin, so a butte keeps its cliff. A pin holds the hills and highlands at
    /// <see cref="HoldMean"/> times their mean over its held land, so a pad among high ground stands at its level.</summary>
    public sealed record HillTune
    {
        public required float Metres { get; init; }
        public required float Depth { get; init; }
        public required float Warp { get; init; }
        public required float RidgeWidth { get; init; }
        public required float RegionMetres { get; init; }
        public required float RegionAbove { get; init; }
        public required float RegionSoft { get; init; }
        public required float Basin { get; init; }
        public required float SeaHigh { get; init; }
        public required float Margin { get; init; }
        public required float HoldBeyond { get; init; }
        public required float ClearMetres { get; init; }
        public required float ClearShare { get; init; }
        public required float HoldMean { get; init; }
    }

    /// <summary>The highlands. Where a region noise of <see cref="RegionMetres"/> a step passes <see cref="RegionAbove"/>, the
    /// land stands <see cref="Lift"/> metres higher and carries ridges up to <see cref="Depth"/> high. The ridges are shaped
    /// as the hills are (<see cref="HillTune"/>), on their own noise. Both grow in over the first <see cref="CliffTile"/> metres of tile
    /// height above the sea, so a highland meets the sea in a cliff. A <see cref="Lift"/> and <see cref="Depth"/> of 0 lay none.</summary>
    public sealed record RidgeTune
    {
        public required float Lift { get; init; }
        public required float CliffTile { get; init; }
        public required float Metres { get; init; }
        public required float Depth { get; init; }
        public required float Warp { get; init; }
        public required float RidgeWidth { get; init; }
        public required float RegionMetres { get; init; }
        public required float RegionAbove { get; init; }
        public required float RegionSoft { get; init; }
    }

    /// <summary>The parallel ridges of a ridge-and-valley world (<see cref="Mech3.Generated.ParallelRidges"/>), on <see cref="SeedShare"/>
    /// of the seeds; 0 lays none. Crest lines run along one strike per world, <see cref="SpacingMin"/> to
    /// <see cref="SpacingMax"/> apart. Each bends <see cref="Meander"/> metres over <see cref="BendMetres"/>, and the border
    /// fold rounds over <see cref="FoldRound"/>.</summary>
    public sealed record ParallelRidgeTune
    {
        public required double SeedShare { get; init; }
        public required float SpacingMin { get; init; }
        public required float SpacingMax { get; init; }
        public required float Meander { get; init; }
        public required float BendMetres { get; init; }
        public required float FoldRound { get; init; }

        /// <summary>A ridge's crest over the floor, drawn between these peaking midway, varying
        /// <see cref="HeightVary"/> along it over <see cref="VaryMetres"/>.</summary>
        public required float HeightMin { get; init; }
        public required float HeightMax { get; init; }
        public required float HeightVary { get; init; }
        public required float VaryMetres { get; init; }

        /// <summary>The flanks. The steep one takes <see cref="SteepShare"/> of the two flanks' run, at a mean slope of
        /// <see cref="SteepSlope"/> where the valley has room. The two flanks never run under <see cref="FlankPerMetre"/>
        /// metres a metre of crest, and a floor is <see cref="FloorMin"/> wide at least. The concave foot takes
        /// <see cref="ToeShare"/> of a flank, and flanks that meet round into one another over <see cref="Smooth"/> metres.</summary>
        public required float SteepShare { get; init; }
        public required float SteepSlope { get; init; }
        public required float FlankPerMetre { get; init; }
        public required float FloorMin { get; init; }
        public required float ToeShare { get; init; }
        public required float Smooth { get; init; }

        /// <summary>The crest's width within 20 m of its top, <see cref="CrestWidth"/> typically, between
        /// <see cref="CrestMin"/> and <see cref="CrestMax"/> by a noise of <see cref="CrestMetres"/> along it.</summary>
        public required float CrestWidth { get; init; }
        public required float CrestMin { get; init; }
        public required float CrestMax { get; init; }
        public required float CrestMetres { get; init; }

        /// <summary>Up to <see cref="SaddlesMax"/> saddles a ridge within <see cref="SaddleReach"/> of the middle along the
        /// strike, each <see cref="SaddleDepthMin"/> to <see cref="SaddleDepthMax"/> deep and <see cref="SaddleWidth"/>
        /// wide at half its depth.</summary>
        public required int SaddlesMax { get; init; }
        public required float SaddleDepthMin { get; init; }
        public required float SaddleDepthMax { get; init; }
        public required float SaddleWidth { get; init; }
        public required float SaddleReach { get; init; }

        /// <summary><see cref="NoseShare"/> of the ridges end within the saddles' reach, plunging over
        /// <see cref="NoseMetres"/>.</summary>
        public required double NoseShare { get; init; }
        public required float NoseMetres { get; init; }

        /// <summary>The floor's rise along the strike, metres a metre, so a valley falls one way.</summary>
        public required float FloorFall { get; init; }

        /// <summary>Two low terraces <see cref="BenchHeight"/> high each, stepping down toward the middle of a floor wider
        /// than <see cref="BenchAbove"/>. The floor rolls <see cref="RollHeight"/> at its sides over
        /// <see cref="RollMetres"/>; its middle line stays smooth.</summary>
        public required float BenchHeight { get; init; }
        public required float BenchAbove { get; init; }
        public required float RollHeight { get; init; }
        public required float RollMetres { get; init; }

        /// <summary>Hollows down the flanks every <see cref="RavineMetres"/> or so along the strike, warped
        /// <see cref="RavineWarp"/>, <see cref="RavineDepth"/> deep on the gentle side and <see cref="RavineSteep"/> of
        /// that on the steep one. The spurs between them stand <see cref="SpurHeight"/> of a hollow's depth, and each hollow
        /// spreads a fan <see cref="FanHeight"/> high above its foot.</summary>
        public required float RavineMetres { get; init; }
        public required float RavineWarp { get; init; }
        public required float RavineDepth { get; init; }
        public required float RavineSteep { get; init; }
        public required float SpurHeight { get; init; }
        public required float FanHeight { get; init; }

        /// <summary>Knobs and sags along a crest, <see cref="KnobHeight"/> either way over <see cref="KnobMetres"/>.</summary>
        public required float KnobHeight { get; init; }
        public required float KnobMetres { get; init; }

        /// <summary>On <see cref="LedgeShare"/> of the ridges, a ledge just under the crest on the steep side drops
        /// <see cref="LedgeHeight"/> over <see cref="LedgeWidth"/>. A noise of <see cref="LedgeMetres"/> breaks it along
        /// the ridge. The rock draws there and on the steep hollows' walls only.</summary>
        public required double LedgeShare { get; init; }
        public required float LedgeHeight { get; init; }
        public required float LedgeWidth { get; init; }
        public required float LedgeMetres { get; init; }

        /// <summary>A gap through a ridge where a held box sits on it. It is at least <see cref="GapFloor"/> wide at the
        /// floor, or the box and <see cref="GapMargin"/> each side. Its walls are no steeper than <see cref="GapSlope"/>.</summary>
        public required float GapFloor { get; init; }
        public required float GapMargin { get; init; }
        public required float GapSlope { get; init; }

        /// <summary>The share of the relief taken out at the middle of each border corner, where both axes fold.</summary>
        public required float CornerFade { get; init; }
    }

    /// <summary>The world's lines (<see cref="Mech3.Generated.GeneratedLines"/>), on <see cref="SeedShare"/> of the seeds; 0 lays none.
    /// A river crosses <see cref="GapsMin"/> to <see cref="GapsMax"/> parallel ridges at water gaps, and creeks join it.</summary>
    public sealed record LineTune
    {
        /// <summary>The <see cref="RailRoute"/> beside the river.</summary>
        public const string RiverRoute = "river";

        /// <summary>The <see cref="RailRoute"/> across open country.</summary>
        public const string OpenRoute = "open";

        /// <summary>The <see cref="RiverSource"/> down the valleys of a world's parallel ridges.</summary>
        public const string RidgesRiver = "ridges";

        /// <summary>The <see cref="RiverSource"/> down the floor of a world's breaks.</summary>
        public const string BreaksRiver = "breaks";

        public required double SeedShare { get; init; }

        /// <summary>What the river runs down: <see cref="RidgesRiver"/> or <see cref="BreaksRiver"/>. A world with neither
        /// has none. Down the breaks its grade is their floor's, and it joins the open rail alone. There it is a Bezier curve
        /// through one control point a bend, two to <see cref="MeanderMetres"/>, each with its own swing and width.</summary>
        public required string RiverSource { get; init; }
        public required int GapsMin { get; init; }
        public required int GapsMax { get; init; }

        /// <summary>The share of gaps after which the river turns back along the next valley; the rest carry on its way.</summary>
        public required double TurnShare { get; init; }

        /// <summary>A valley the river follows runs at least <see cref="ReachMin"/> inside the fold. A gap stands
        /// <see cref="EndMargin"/> in from that, and the course keeps <see cref="PinMargin"/> plus its carve off a held box.</summary>
        public required float ReachMin { get; init; }
        public required float EndMargin { get; init; }
        public required float PinMargin { get; init; }

        /// <summary>The river widens from <see cref="WidthMin"/> to <see cref="WidthMax"/> downstream, and narrows to
        /// <see cref="GapNarrow"/> of that through a gap. Its bed lies <see cref="Depth"/> under the water, the water
        /// <see cref="Freeboard"/> under its lowest bank.</summary>
        public required float WidthMin { get; init; }
        public required float WidthMax { get; init; }
        public required float GapNarrow { get; init; }

        /// <summary>The width swings up to <see cref="WidthSwing"/> of itself either way over about <see cref="WidthMetres"/>,
        /// so wide shallow reaches alternate with narrow pools.</summary>
        public required float WidthSwing { get; init; }

        public required float WidthMetres { get; init; }
        public required float Depth { get; init; }
        public required float Freeboard { get; init; }

        /// <summary>The river's carved bed runs <see cref="ChannelMetres"/> past its water each side, then its banks ease
        /// into the ground over <see cref="BankMetres"/>. The drawn bed fades out over <see cref="FadeMetres"/> past the water.</summary>
        public required float ChannelMetres { get; init; }
        public required float BankMetres { get; init; }
        public required float FadeMetres { get; init; }

        /// <summary>Between gaps the water falls <see cref="PoolFall"/> a metre; each gap drops it <see cref="RapidMin"/> to
        /// <see cref="RapidMax"/>. The river's valleys are regraded to it, blended across each ridge over
        /// <see cref="RegradeMetres"/> either side of its crest.</summary>
        public required float PoolFall { get; init; }
        public required float RapidMin { get; init; }
        public required float RapidMax { get; init; }
        public required float RegradeMetres { get; init; }

        /// <summary>On a floor the river swings up to <see cref="Meander"/> of its half-width, at most
        /// <see cref="MeanderMost"/>, over <see cref="MeanderMetres"/>. Its turns into and out of a gap round over
        /// <see cref="TurnMetres"/>.</summary>
        public required float Meander { get; init; }
        public required float MeanderMost { get; init; }
        public required float MeanderMetres { get; init; }
        public required float TurnMetres { get; init; }

        /// <summary>A water gap is <see cref="GapFloor"/> wide at its floor, its walls no steeper than
        /// <see cref="GapSlope"/>. The river runs <see cref="GapOffset"/> off its middle, leaving a bench on one side.</summary>
        public required float GapFloor { get; init; }
        public required float GapSlope { get; init; }
        public required float GapOffset { get; init; }

        /// <summary>Creeks run down valleys at least <see cref="CreekMin"/> long, <see cref="CreekWidthMin"/> to
        /// <see cref="CreekWidthMax"/> wide. Each lies in a swale <see cref="SwaleMetres"/> each side, its bed
        /// <see cref="CreekDepth"/> under the water. <see cref="HollowCreeks"/> more run down the deepest hollows.</summary>
        public required float CreekMin { get; init; }
        public required float CreekWidthMin { get; init; }
        public required float CreekWidthMax { get; init; }
        public required float CreekDepth { get; init; }
        public required float SwaleMetres { get; init; }
        public required float CreekFadeMetres { get; init; }
        public required int HollowCreeks { get; init; }

        /// <summary>Where a creek's water falls <see cref="CreekSlopeGrade"/> or more it narrows to
        /// <see cref="CreekSlopeWidth"/>, starting at a quarter of that grade; 0 keeps every creek its planned width.</summary>
        public required float CreekSlopeWidth { get; init; }
        public required float CreekSlopeGrade { get; init; }

        /// <summary>The ground pictures the bed draws in, and its fade onto the bank; empty lays no material.</summary>
        public required string BedTexture { get; init; }
        public required string BankTexture { get; init; }

        /// <summary>The water (<see cref="GeneratedWater"/>) reaches <see cref="WaterEdgeMetres"/> past a river's width and
        /// <see cref="CreekWaterEdgeMetres"/> past a creek's, fading out there. It shoals over <see cref="ShelfShare"/> of
        /// the half-width from each bank.</summary>
        public required float WaterEdgeMetres { get; init; }
        public required float CreekWaterEdgeMetres { get; init; }
        public required float ShelfShare { get; init; }

        /// <summary>A gravel bar on a bend's inside rises up to <see cref="BarShare"/> of the river's depth over its bed.
        /// The water flows at <see cref="PoolSpeed"/> m/s in a pool, quickening to <see cref="RapidSpeed"/> in a rapid.</summary>
        public required float BarShare { get; init; }

        /// <summary>The share of a sandy river's bed its water covers, in one thread or two that wind between bars. At 0 it
        /// fills the bed.</summary>
        public required float BraidShare { get; init; }
        public required float PoolSpeed { get; init; }
        public required float RapidSpeed { get; init; }

        /// <summary>A rail line (<see cref="Mech3.Generated.GeneratedRail"/>) follows the river on <see cref="RailShare"/> of the seeds
        /// that lay one; 0 lays none. Its formation, <see cref="RailFormation"/> wide, runs <see cref="RailAbove"/> over the
        /// river's water, never under <see cref="RailAboveMin"/>, <see cref="RailClear"/> from the water's edge to its middle.</summary>
        public required double RailShare { get; init; }

        public required float RailAbove { get; init; }
        public required float RailAboveMin { get; init; }
        public required float RailClear { get; init; }
        public required float RailFormation { get; init; }

        /// <summary>The steepest grade, rise over run, and the tightest curve's radius, metres.</summary>
        public required float RailGrade { get; init; }

        public required float RailRadius { get; init; }

        /// <summary>The ground is graded to the formation <see cref="RailCore"/> past its edge, easing back over
        /// <see cref="RailEase"/>. A cut deeper than <see cref="RailTunnelDepth"/> is a tunnel's place.</summary>
        public required float RailCore { get; init; }

        public required float RailEase { get; init; }
        public required float RailTunnelDepth { get; init; }

        /// <summary>A creek bridge's deck stands <see cref="RailBridgeClear"/> over the creek's water, on spans of
        /// <see cref="RailSpan"/> metres.</summary>
        public required float RailBridgeClear { get; init; }

        public required float RailSpan { get; init; }

        /// <summary><see cref="SidingsMin"/> to <see cref="SidingsMax"/> sidings, each <see cref="SidingMin"/> to
        /// <see cref="SidingMax"/> metres long, on straight level reaches.</summary>
        public required int SidingsMin { get; init; }

        public required int SidingsMax { get; init; }
        public required float SidingMin { get; init; }
        public required float SidingMax { get; init; }

        /// <summary>The track's picture under data/generated_ground (<c>rail_textures.py</c>); empty draws no track.</summary>
        public required string RailTexture { get; init; }

        /// <summary>How the rail is routed: <see cref="RiverRoute"/> beside the river, or <see cref="OpenRoute"/> across open
        /// country between two map edges, along no river (<see cref="Mech3.Generated.RailRoute"/>), which rolls <see cref="RailShare"/> alone.</summary>
        public required string RailRoute { get; init; }

        /// <summary>The radius an open route's curves take where the land gives room, metres; never under <see cref="RailRadius"/>.</summary>
        public required float RailCurve { get; init; }

        /// <summary>The seeded bends an open route takes where its land asks fewer. Half the seeds take this many, the rest one
        /// fewer; 0 keeps the land's route.</summary>
        public required int RailBends { get; init; }

        /// <summary>The track's shoulder tints, three numbers each: the ballast's edge, then factors on the ground's tone on a fill and in a cut.</summary>
        public required IReadOnlyList<float> RailSkirt { get; init; }

        /// <summary>The strength of the track's earth slopes' fine detail near the camera (ShaderText.FineDetailFunction); 0 draws none.</summary>
        public required float RailDetail { get; init; }
    }

    /// <summary>The volcanic cones: up to <see cref="Cones"/> a map, <see cref="Spacing"/> apart, each where all ground within its
    /// foot is land and no highland. A cone stands <see cref="Summit"/> metres above the sea, its flanks falling at
    /// <see cref="Slope"/>. A crater <see cref="CraterMetres"/> from vent to rim sinks <see cref="CraterDepth"/> to its vent.
    /// On some seeds (<see cref="ActiveShare"/>) the first cone is an active volcano, where the chapter's def
    /// <see cref="Anim"/> emits its world puffers. Some other cones (<see cref="CalderaShare"/>) carry a crater too; a
    /// <see cref="Cones"/> of 0 lays none.</summary>
    public sealed record VolcanoTune
    {
        public required int Cones { get; init; }
        public required float Spacing { get; init; }
        public required float Summit { get; init; }
        public required float Slope { get; init; }
        public required float CraterMetres { get; init; }
        public required float CraterDepth { get; init; }
        public required double ActiveShare { get; init; }
        public required double CalderaShare { get; init; }
        public required string Anim { get; init; }

        /// <summary>The chapter texture a crater and its lip draw in, its rock's otherwise (empty).</summary>
        public required string CraterTexture { get; init; }

        /// <summary>The radius a dormant cone's top or caldera floor is level out to, room for a base. At most 0.9 of
        /// <see cref="CraterMetres"/> counts.</summary>
        public required float PadMetres { get; init; }
    }

    /// <summary>The reefs, on <see cref="SeedShare"/> of the seeds. A reef line lies where the share of land within <see cref="Metres"/> falls to <see cref="Share"/>,
    /// where a region noise of <see cref="RegionMetres"/> passes <see cref="RegionAbove"/> off the highlands. The surf breaks
    /// along it <see cref="SurfMetres"/> each way at <see cref="SurfU"/>, and its lagoon draws the chapter's
    /// <see cref="ShallowsTexture"/>, fading in over <see cref="FadeMetres"/>. A <see cref="Metres"/> of 0 lays none.</summary>
    public sealed record ReefTune
    {
        public required double SeedShare { get; init; }
        public required float Metres { get; init; }
        public required float Share { get; init; }
        public required float RegionMetres { get; init; }
        public required float RegionAbove { get; init; }
        public required float RegionSoft { get; init; }
        public required float SurfMetres { get; init; }
        public required float SurfU { get; init; }
        public required string ShallowsTexture { get; init; }

        /// <summary>Metres a repeat of the shallows' texture, across and along the lagoon.</summary>
        public required float ShallowsMetres { get; init; }
        public required float FadeMetres { get; init; }
    }

    /// <summary>The plateau channels. Beds <see cref="Depth"/> deep and <see cref="HalfWidth"/> to an edge run along
    /// <see cref="Keep"/> of the edges between cells of a jittered lattice <see cref="Metres"/> a step, bent by a warp. They run
    /// where the ground within <see cref="ClearMetres"/> is plateau top (<see cref="TopLow"/> to <see cref="TopHigh"/>),
    /// fading in from <see cref="ClearFrom"/> of it. So they keep off rims, sinks and upper mesas.</summary>
    public sealed record ChannelTune
    {
        public required float Depth { get; init; }
        public required float HalfWidth { get; init; }
        public required float Meander { get; init; }
        public required float Bend { get; init; }
        public required float Metres { get; init; }
        public required float Keep { get; init; }
        public required float TopLow { get; init; }
        public required float TopHigh { get; init; }
        public required float ClearMetres { get; init; }
        public required float ClearFrom { get; init; }
    }

    /// <summary>The Rich plants a hectare at neutral density: the chapter's sand set on sand, the same bushes on scrub as
    /// <see cref="ScrubSet"/>. A channel's bed takes the sand bushes and the listed trees nearer its middle, a hectare where its
    /// weight is a half.</summary>
    public sealed record PlantTune
    {
        public required float SandPerHa { get; init; }
        public required float ScrubPerHa { get; init; }
        public required string ScrubSet { get; init; }
        public required float BedBushesPerHa { get; init; }
        public required string BedBushSet { get; init; }
        public required float BedTreesPerHa { get; init; }
        public required string BedTreeSet { get; init; }
        public required IReadOnlyList<string> BedTreeModels { get; init; }

        /// <summary>The borrowed chapter's decorations this biome never stands, by model, whichever template or substitution
        /// stamps them: the Plains keep C2's palms out.</summary>
        public required IReadOnlyList<string> DropModels { get; init; }
    }

    /// <summary>The jungle valleys. Sand becomes scrub where the land stands <see cref="ValleyBelow"/> metres or more under the
    /// mean height within <see cref="ValleyMetres"/> (the sea counting as 0), its border rising over <see cref="ValleySoft"/>
    /// metres. A <see cref="ValleyMetres"/> of 0 lays none.</summary>
    public sealed record JungleTune
    {
        public required float ValleyMetres { get; init; }
        public required float ValleyBelow { get; init; }
        public required float ValleySoft { get; init; }
    }

    /// <summary>The palm strip along the beach's top: the sand within <see cref="Metres"/> across below the beach top
    /// stamps the chapter's clutter template on <see cref="Texture"/>. One texture repeat is a <see cref="RepeatMetres"/>
    /// square. The strip draws its own ground. It holds only where a noise of <see cref="ClumpMetres"/> a cell passes
    /// <see cref="ClumpAbove"/>, so the palms stand in groups. An empty <see cref="Texture"/> lays none.</summary>
    public sealed record BeachPalmTune
    {
        public required string Texture { get; init; }
        public required float Metres { get; init; }
        public required float RepeatMetres { get; init; }
        public required float ClumpMetres { get; init; }
        public required float ClumpAbove { get; init; }
    }

    /// <summary>The stones a hectare beside rock (scree), on gentle rock, and on open scrub and sand, the last two scaled by
    /// the density factor. None rests on a quad steeper than <see cref="MaxSlope"/>, a tangent. Sizes are metres across:
    /// open ground's lean small, scree's reach boulders.</summary>
    public sealed record StoneTune
    {
        public required float ScreePerHa { get; init; }
        public required float RockPerHa { get; init; }
        public required float ScrubPerHa { get; init; }
        public required float SandPerHa { get; init; }
        public required float MaxSlope { get; init; }
        public required float OpenMinM { get; init; }
        public required float OpenMaxM { get; init; }
        public required float ScreeMinM { get; init; }
        public required float ScreeMaxM { get; init; }
    }

    /// <summary>How many tumbleweeds roll about the camera at once (<see cref="GeneratedTumbleweeds"/>), 0 none. Their model is
    /// a file stem in a <see cref="Folder"/> of <c>data/vegetation_models</c>; a count of 0 may leave both empty.</summary>
    public sealed record TumbleweedTune
    {
        public required int Count { get; init; }
        public required string Folder { get; init; }
        public required string Model { get; init; }
    }

    /// <summary>The map's deep sea colour and the shallow colour it lightens to where <see cref="ShallowsTune"/> tints the sea.
    /// Each colour is three channels 0 to 1. <see cref="BedShade"/> is how much a channel's plants darken the map. The road
    /// and yard colours are what a track or lane and a yard's gravel draw on the map, apart from the fields.</summary>
    public sealed record MapTune
    {
        public required IReadOnlyList<float> SeaColour { get; init; }
        public required IReadOnlyList<float> ShallowColour { get; init; }
        public required float BedShade { get; init; }
        public required IReadOnlyList<float> RoadColour { get; init; }
        public required IReadOnlyList<float> YardColour { get; init; }
    }

    /// <summary>The flat base pads a world lays, a count per size drawn from each min to max (PLAN-generated-biomes C15).
    /// A small or medium pad levels the ground <see cref="SmallMetres"/> or <see cref="MediumMetres"/> round its middle,
    /// easing back over <see cref="FadeMetres"/>. It goes where that ground rose no more than <see cref="Relief"/>.
    /// A large pad is the tile set's flat base laid after the fill, offering <see cref="LargeMetres"/> round its middle.
    /// Pads stand <see cref="Spacing"/> apart. Every count 0 lays none.</summary>
    public sealed record PadTune
    {
        public required int SmallMin { get; init; }
        public required int SmallMax { get; init; }
        public required int MediumMin { get; init; }
        public required int MediumMax { get; init; }
        public required int LargeMin { get; init; }
        public required int LargeMax { get; init; }
        public required float SmallMetres { get; init; }
        public required float MediumMetres { get; init; }
        public required float LargeMetres { get; init; }
        public required float FadeMetres { get; init; }
        public required float Relief { get; init; }
        public required float Spacing { get; init; }
    }

    /// <summary>The set pieces a world lays, at most one of a kind, each on its share of the seeds
    /// (<see cref="GeneratedSetPieces"/>). A dam and a harbour are tiles of weight 0; a fort and a ruin (<see cref="SetPieceKit.Ruins"/>) stand
    /// on the finished land. The dam's block names its wall's middle on the unturned tile
    /// (<see cref="DamLineX"/>, <see cref="DamLineZ"/>), the wall running along x with the lake toward -z. Its crest and lake
    /// stand <see cref="DamCrest"/> and <see cref="DamLevel"/> over the ground there. The harbour's tiles are one design for each
    /// shape of coast it meets.</summary>
    public sealed record SetPieceTune
    {
        public required double DamShare { get; init; }
        public required string DamTile { get; init; }
        public required float DamLineX { get; init; }
        public required float DamLineZ { get; init; }
        public required float DamLength { get; init; }
        public required float DamCrest { get; init; }
        public required float DamLevel { get; init; }
        public required double HarbourShare { get; init; }
        public required IReadOnlyList<string> HarbourTiles { get; init; }
        public required double FortShare { get; init; }
        public required double RuinShare { get; init; }
        public required string Ruin { get; init; }
    }

    /// <summary>The breaks, on <see cref="SeedShare"/> of the seeds: one dry draw crossing the map, bent
    /// <see cref="Meander"/> metres each way over <see cref="Bend"/>. It is cut <see cref="DepthMin"/> to <see cref="DepthMax"/>
    /// deep, <see cref="DeepDepth"/> on <see cref="DeepShare"/> of them. Its floor reaches <see cref="FloorMetres"/> each side, its walls
    /// rise over <see cref="WallMetres"/>. It falls <see cref="FloorFall"/> metres a metre from one map edge to the other, whatever
    /// the ground beside it does, so the depth is a mean. Side gullies cut the ground out to <see cref="BandMetres"/>, shallowing
    /// outward. A <see cref="SeedShare"/> of 0 lays none.</summary>
    public sealed record BreaksTune
    {
        public required double SeedShare { get; init; }
        public required float DepthMin { get; init; }
        public required float DepthMax { get; init; }
        public required double DeepShare { get; init; }
        public required float DeepDepth { get; init; }
        public required float FloorMetres { get; init; }
        public required float FloorFall { get; init; }
        public required float WallMetres { get; init; }
        public required float BandMetres { get; init; }
        public required float Meander { get; init; }
        public required float Bend { get; init; }

        /// <summary>The side gullies: metres per noise step across the draw (stretched 3 times along it), warp, and width.</summary>
        public required float GullyMetres { get; init; }
        public required float GullyWarp { get; init; }
        public required float GullyWidth { get; init; }

        /// <summary>The share of the section lines over the breaks that a track follows down and up (<see cref="GeneratedDescents"/>).
        /// Then the most it climbs, as rise over run. A share of 0 opens none.</summary>
        public required float CrossingShare { get; init; }
        public required float CrossingGrade { get; init; }
    }

    /// <summary>A flat-topped butte on <see cref="SeedShare"/> of the seeds, <see cref="HeightMin"/> to <see cref="HeightMax"/>
    /// over the ground and <see cref="RadiusMin"/> to <see cref="RadiusMax"/> to its ragged rim (<see cref="Rag"/>). Its top rounds
    /// over <see cref="Shoulder"/> metres into flanks falling at <see cref="Slope"/>, which meet the ground over <see cref="Blend"/>
    /// metres. A <see cref="SeedShare"/> of 0 lays none.</summary>
    public sealed record ButteTune
    {
        public required double SeedShare { get; init; }
        public required float HeightMin { get; init; }
        public required float HeightMax { get; init; }
        public required float RadiusMin { get; init; }
        public required float RadiusMax { get; init; }
        public required float Rag { get; init; }
        public required float Shoulder { get; init; }
        public required float Slope { get; init; }
        public required float Blend { get; init; }
    }

    /// <summary>Caprock mesas on <see cref="SeedShare"/> of the seeds, <see cref="CountMin"/> to <see cref="CountMax"/> a world,
    /// each <see cref="HeightMin"/> to <see cref="HeightMax"/> high with a cap <see cref="RadiusMin"/> to <see cref="RadiusMax"/>
    /// to its ragged rim (<see cref="Rag"/>). The cap's edge rounds over <see cref="Cap"/> metres into a cliff at
    /// <see cref="CliffSlope"/> for <see cref="CliffShare"/> of the height, then a talus skirt at <see cref="TalusSlope"/> blends into
    /// the ground over <see cref="Blend"/> metres. Sites whose rim lies within <see cref="NearMetres"/> of the breaks come first.
    /// A <see cref="SeedShare"/> of 0 lays none.</summary>
    public sealed record MesaTune
    {
        public required double SeedShare { get; init; }
        public required int CountMin { get; init; }
        public required int CountMax { get; init; }
        public required float HeightMin { get; init; }
        public required float HeightMax { get; init; }
        public required float RadiusMin { get; init; }
        public required float RadiusMax { get; init; }
        public required float Rag { get; init; }
        public required float Cap { get; init; }
        public required float CliffSlope { get; init; }
        public required float CliffShare { get; init; }
        public required float TalusSlope { get; init; }
        public required float Blend { get; init; }
        public required float NearMetres { get; init; }
    }

    /// <summary>The survey grid on <see cref="SeedShare"/> of the seeds: section lines <see cref="SectionMetres"/> apart from a
    /// seeded origin, each cut <see cref="Split"/> ways into quarter-quarter fields. Every line lies on its nearest mesh quad edge.
    /// <see cref="PastureShare"/> of the quarter sections stay unbroken prairie. A field is wheat, fallow or stubble by the
    /// shares, <see cref="YoungShare"/> of the wheat young. A field is laid whole where <see cref="KeepShare"/> of its quads are
    /// no steeper than <see cref="MaxSlope"/> and off a draw's side (<see cref="BedAbove"/>). On <see cref="DroughtShare"/> of the seeds <see cref="ScouredMin"/> to <see cref="ScouredMax"/>
    /// of the field area is scoured, by a noise of <see cref="ScourMetres"/>, with drift sand along field edges within
    /// <see cref="DriftBand"/> of it. Tracks run on every section line and <see cref="HalfTrackShare"/> of the half-mile lines'
    /// sections, on ground no steeper than <see cref="TrackSlope"/>; a <see cref="SeedShare"/> of 0 lays none.</summary>
    public sealed record FieldTune
    {
        public required double SeedShare { get; init; }
        public required float SectionMetres { get; init; }
        public required int Split { get; init; }
        public required double PastureShare { get; init; }
        public required double WheatShare { get; init; }
        public required double FallowShare { get; init; }
        public required double YoungShare { get; init; }

        /// <summary>The shares of corn and of hay after the fallow, each needing its ground; stubble takes the rest.</summary>
        public required double CornShare { get; init; }
        public required double HayShare { get; init; }

        /// <summary>The share of fields whose kind is their own, not their quarter section's (one farm's crop).</summary>
        public required double OddShare { get; init; }
        public required float MaxSlope { get; init; }
        public required float BedAbove { get; init; }
        public required float KeepShare { get; init; }
        public required double DroughtShare { get; init; }
        public required float ScouredMin { get; init; }
        public required float ScouredMax { get; init; }
        public required float ScourMetres { get; init; }
        public required float DriftBand { get; init; }
        public required double HalfTrackShare { get; init; }
        public required float TrackSlope { get; init; }

        /// <summary>The track's edge strip (<see cref="TrackPicture"/>) and its corner junction (<c>data/generated_ground</c> file
        /// stems), empty where none.</summary>
        public required string TrackEdge { get; init; }
        public required string TrackJunction { get; init; }

        /// <summary>The town road's picture (<see cref="GeneratedTownRoads"/>), its street's and its junction's under the same stem
        /// and <c>_street</c> and <c>_junction</c>. Empty where no town road runs.</summary>
        public required string TownRoad { get; init; }
    }

    /// <summary>Settlements on the survey grid (<see cref="GeneratedSettlements"/>): <see cref="FarmsPerSection"/> farmsteads a
    /// section, <see cref="DerelictShare"/> of them derelict. A farm on scoured ground ranks <see cref="DroughtLean"/> nearer
    /// derelict. Towns, pirate bases at derelict farms and fly-through barns come by their counts. A barn's approach is
    /// clear for <see cref="BarnApproach"/> metres past either end. Farms and barns stand on quads no steeper than <see cref="SettleSlope"/>,
    /// towns on ones no steeper than <see cref="TownSlope"/>. All counts 0 lay none.</summary>
    public sealed record SettlementTune
    {
        /// <summary>The <see cref="GeneratedKits"/> each kind is built from, with a share each, and none where none is laid. A
        /// base's is what it adds to a derelict farmstead.</summary>
        public required IReadOnlyDictionary<string, double> FarmKits { get; init; }
        public required IReadOnlyDictionary<string, double> BaseKits { get; init; }
        public required IReadOnlyDictionary<string, double> TownKits { get; init; }
        public required IReadOnlyDictionary<string, double> BarnKits { get; init; }

        /// <summary>Whether <see cref="GeneratedFences"/> stands a fence, and some pens, at each farmstead and base.</summary>
        public required bool Fences { get; init; }
        public required float FarmsPerSection { get; init; }
        public required double DerelictShare { get; init; }
        public required double DroughtLean { get; init; }
        public required float SettleSlope { get; init; }
        public required int TownsMin { get; init; }
        public required int TownsMax { get; init; }
        public required float TownSlope { get; init; }
        public required int BasesMin { get; init; }
        public required int BasesMax { get; init; }
        public required int BarnsMin { get; init; }
        public required int BarnsMax { get; init; }
        public required float BarnApproach { get; init; }
    }

    /// <summary>Coal towns at the rail's sidings (<see cref="GeneratedCoalTowns"/>): <see cref="TownsMin"/> to
    /// <see cref="TownsMax"/> a world, each with <see cref="RowsMin"/> to <see cref="RowsMax"/> rows of company houses and
    /// <see cref="HeapsMin"/> to <see cref="HeapsMax"/> spoil heaps. A building's footprint rises no more than
    /// <see cref="Rise"/> metres, the mine's parts no more than <see cref="WorksRise"/>. A heap is
    /// <see cref="HeapHeightMin"/> to <see cref="HeapHeightMax"/> metres tall over a foot <see cref="HeapRadiusMin"/> to
    /// <see cref="HeapRadiusMax"/> metres in radius, a <see cref="RidgeShare"/> of them drawn out into ridges. The forest
    /// keeps <see cref="ForestClear"/> metres off every building and heap. A <see cref="TownsMax"/> of 0 lays none.</summary>
    public sealed record CoalTownTune
    {
        /// <summary>The <see cref="GeneratedKits.CoalTowns"/> a town is built from, with a share each.</summary>
        public required IReadOnlyDictionary<string, double> Kits { get; init; }
        public required int TownsMin { get; init; }
        public required int TownsMax { get; init; }
        public required int RowsMin { get; init; }
        public required int RowsMax { get; init; }
        public required float Rise { get; init; }
        public required float WorksRise { get; init; }
        public required int HeapsMin { get; init; }
        public required int HeapsMax { get; init; }
        public required float HeapHeightMin { get; init; }
        public required float HeapHeightMax { get; init; }
        public required float HeapRadiusMin { get; init; }
        public required float HeapRadiusMax { get; init; }
        public required float RidgeShare { get; init; }
        public required float ForestClear { get; init; }
    }

    /// <summary>Farm blocks along a world's lines (<see cref="GeneratedFarms"/>), a farmstead about every
    /// <see cref="FarmsteadSpacing"/> metres, at most <see cref="FarmsMax"/>. A field's kind comes by the <see cref="FieldTune"/>
    /// shares, <see cref="PastureShare"/> of them pasture. Each key is listed in docs/architecture/Mech3.md. A <see cref="FarmsMax"/> of 0 lays none.</summary>
    public sealed record FarmTune
    {
        /// <summary>The <see cref="GeneratedKits.Farmsteads"/> a farmstead is built from, with a share each.</summary>
        public required IReadOnlyDictionary<string, double> Kits { get; init; }

        /// <summary>The kinds of line the farms follow, in order (<see cref="GeneratedFarms.Lines"/>).</summary>
        public required IReadOnlyList<string> Lines { get; init; }

        /// <summary>Whether <see cref="GeneratedFences"/> stands a fence at each farmstead.</summary>
        public required bool Fences { get; init; }
        public required int FarmsMax { get; init; }
        public required float FarmsteadSpacing { get; init; }
        public required float BlockMin { get; init; }
        public required float BlockMax { get; init; }
        public required float StripMin { get; init; }
        public required float StripMax { get; init; }
        public required float StripWander { get; init; }
        public required float StripBend { get; init; }
        public required float BendStep { get; init; }
        public required float FieldMin { get; init; }
        public required float FieldMax { get; init; }
        public required float EndTilt { get; init; }
        public required float Reach { get; init; }
        public required float FloorAbove { get; init; }
        public required float MaxSlope { get; init; }
        public required float LineKeep { get; init; }
        public required float TownKeep { get; init; }
        public required float PastureShare { get; init; }
        public required float PastureTone { get; init; }
        public required float ToneSpread { get; init; }
        public required float YardRise { get; init; }
        public required float HedgeShare { get; init; }
        public required float HedgeWidth { get; init; }
        public required float HedgeTone { get; init; }
        public required float Fringe { get; init; }

        /// <summary>The meadow's soft edge over a field's open rim and the yard's ground (<c>data/generated_ground</c> stems).
        /// The yard's edge is its stem with <c>_edge</c>, and an empty yard is the settlements' (<see cref="FarmYard"/>).</summary>
        public required string FringeTexture { get; init; }
        public required string YardTexture { get; init; }
    }

    /// <summary>The roads <see cref="GeneratedRoads"/> plans: <see cref="Width"/> metres wide, no corner tighter than
    /// <see cref="TurnRadius"/> metres, a spur's mouth flared on a <see cref="JunctionRadius"/> metre curb return. Crops and wild growth keep
    /// <see cref="Keep"/> metres off a road's edge. A field a road cuts keeps no part narrower than <see cref="Sliver"/>
    /// metres. <see cref="Texture"/> is the track strip's <c>data/generated_ground</c> stem. Each key is listed in
    /// docs/architecture/Mech3.md; a biome that lays no roads holds zeros.</summary>
    public sealed record RoadTune
    {
        public required float Width { get; init; }
        public required float TurnRadius { get; init; }
        public required float JunctionRadius { get; init; }
        public required float Keep { get; init; }
        public required float Sliver { get; init; }
        public required string Texture { get; init; }
    }

    /// <summary>Lumber camps and pirate hideouts (<see cref="GeneratedCamps"/>): <see cref="CampsMin"/> to
    /// <see cref="CampsMax"/> camps, <see cref="HideoutsMin"/> to <see cref="HideoutsMax"/> hideouts, each
    /// with a dirt landing strip. They draw in the farms' fringe and the roads' picture, farms laid or not. Each key is listed in docs/architecture/Mech3.md.
    /// Both maxima 0 lay none.</summary>
    public sealed record CampTune
    {
        /// <summary>The <see cref="GeneratedKits.LumberCamps"/> and the <see cref="GeneratedKits.Hideouts"/> laid, with a share each.</summary>
        public required IReadOnlyDictionary<string, double> CampKits { get; init; }
        public required IReadOnlyDictionary<string, double> HideoutKits { get; init; }

        /// <summary>Where the camps and the hideouts look for their ground, by name (<see cref="GeneratedCamps.CampSearches"/>,
        /// <see cref="GeneratedCamps.HideoutSearches"/>), empty where none are laid.</summary>
        public required string CampSearch { get; init; }
        public required string HideoutSearch { get; init; }
        public required int CampsMin { get; init; }
        public required int CampsMax { get; init; }
        public required float CampCut { get; init; }
        public required float CampGrade { get; init; }
        public required float CampClear { get; init; }
        public required float TrackReach { get; init; }
        public required int HideoutsMin { get; init; }
        public required int HideoutsMax { get; init; }
        public required float HideoutKeep { get; init; }
        public required float HideoutSpacing { get; init; }
        public required float HideoutClear { get; init; }
        public required float HideoutRemote { get; init; }
        public required float StripLength { get; init; }
        public required float StripWidth { get; init; }
        public required float StripOverrun { get; init; }
        public required float DepartureMetres { get; init; }
        public required float StripGrade { get; init; }
        public required float StripCut { get; init; }
        public required float ApproachSlope { get; init; }
        public required float ApproachMetres { get; init; }
        public required string DirtTexture { get; init; }
    }

    /// <summary>Trees of either field layout (<see cref="GeneratedTrees"/>): shelterbelts along <see cref="BeltShare"/> of the
    /// section-line miles and north and west of <see cref="FarmBeltShare"/> of the living farmsteads. A belt has
    /// <see cref="RowsMin"/> to <see cref="RowsMax"/> rows <see cref="RowMetres"/> apart, a tree every <see cref="TreeMetres"/>.
    /// Its first row stands <see cref="OffsetMetres"/> off its line. A farmstead's yard holds <see cref="YardTreesMin"/> to
    /// <see cref="YardTreesMax"/> trees, a derelict one's <see cref="DeadMin"/> to <see cref="DeadMax"/> dead ones. No tree
    /// stands within <see cref="TrackClear"/> metres of a track or on a quad steeper than <see cref="MaxSlope"/>.
    /// All counts 0 stand none, and a role nothing stands may be left out.</summary>
    public sealed record TreeTune
    {
        /// <summary>A belt's middle rows and a living farmstead's yard.</summary>
        public TreeLook? MiddleTree { get; init; }

        /// <summary>A belt's outermost rows.</summary>
        public TreeLook? OuterTree { get; init; }

        /// <summary>The leafless trees of a derelict farm's or a pirate base's yard.</summary>
        public TreeLook? DeadTree { get; init; }
        public required double BeltShare { get; init; }
        public required double FarmBeltShare { get; init; }
        public required int RowsMin { get; init; }
        public required int RowsMax { get; init; }
        public required float RowMetres { get; init; }
        public required float TreeMetres { get; init; }
        public required float OffsetMetres { get; init; }
        public required float TrackClear { get; init; }
        public required float MaxSlope { get; init; }
        public required int YardTreesMin { get; init; }
        public required int YardTreesMax { get; init; }
        public required int DeadMin { get; init; }
        public required int DeadMax { get; init; }
    }

    /// <summary>One role's tree: its near model and far stand-in, file stems in a <see cref="Folder"/> of
    /// <c>data/vegetation_models</c>, and its width in metres for the sun-side gain.</summary>
    public sealed record TreeLook
    {
        public required string Folder { get; init; }
        public required string Model { get; init; }
        public required string Far { get; init; }

        // Nullable, so the lab's number list (NumbersOf) leaves it out, as a GroundLook's are.
        public required float? Width { get; init; }
    }

    /// <summary>The forest cover (<see cref="ForestCover"/>, drawn by <see cref="GeneratedForest"/>): where the trees of the
    /// <see cref="Models"/> folder stand, and how far each 3D Scenery word draws them. A <see cref="SeedShare"/> of 0 lays none. The keys are read in docs/generated-biomes.md.</summary>
    public sealed record ForestTune
    {
        public required string Models { get; init; }

        /// <summary>The forest floor's picture, a <c>data/generated_ground</c> file stem. It darkens the ground under the trees.</summary>
        public required string Floor { get; init; }
        public required float SeedShare { get; init; }
        public required float Spacing { get; init; }
        public required float MinSpacing { get; init; }
        public required float GapBlock { get; init; }
        public required float GapShare { get; init; }
        public required float CrestPine { get; init; }
        public required float HollowHemlock { get; init; }
        public required float PineClumpMetres { get; init; }
        public required float SnagGain { get; init; }
        public required float RockPine { get; init; }
        public required float RockWobble { get; init; }
        public required float RockMargin { get; init; }
        public required float RockKeep { get; init; }
        public required IReadOnlyList<float> PatchMetres { get; init; }
        public required IReadOnlyList<float> ClassHue { get; init; }
        public required IReadOnlyList<float> ClassValue { get; init; }
        public required float Jitter { get; init; }
        public required float ConiferJitter { get; init; }
        public required IReadOnlyList<float> AgeMetres { get; init; }
        public required float AgeSpread { get; init; }
        public required float RiparianPale { get; init; }
        public required float FloorWindow { get; init; }
        public required float OpenBelow { get; init; }
        public required float EdgeSoft { get; init; }
        public required float SlopeLift { get; init; }
        public required float FrayMetres { get; init; }
        public required float FrayDepth { get; init; }
        public required float WoodlotMetres { get; init; }
        public required float WoodlotShare { get; init; }
        public required float FencerowShare { get; init; }
        public required float FencerowAlong { get; init; }
        public required float FencerowAcross { get; init; }
        public required float FencerowWidth { get; init; }
        public required float RiparianMetres { get; init; }
        public required float BrushShare { get; init; }
        public required float BankClear { get; init; }
        public required float RailClear { get; init; }
        public required float SidingClear { get; init; }
        public required float SpanClear { get; init; }
        public required float PadClear { get; init; }
        public required float PinClear { get; init; }
        public required int CutsMin { get; init; }
        public required int CutsMax { get; init; }
        public required float CutMin { get; init; }
        public required float CutMax { get; init; }
        public required float CutSlopeMin { get; init; }
        public required float CutSlopeMax { get; init; }
        public required float CutNear { get; init; }
        public required float CutRag { get; init; }
        public required float CutYoung { get; init; }
        public required float CutStumps { get; init; }
        public required float CutSlash { get; init; }
        public required IReadOnlyList<float> HeroMetres { get; init; }
        public required IReadOnlyList<float> HeroFade { get; init; }
        public required IReadOnlyList<float> MidMetres { get; init; }
        public required IReadOnlyList<float> MidFade { get; init; }
        public required IReadOnlyList<float> HeroDither { get; init; }
        public required IReadOnlyList<float> MidDither { get; init; }
        public required float CardSaturation { get; init; }
        public required IReadOnlyList<float> StandMetres { get; init; }
        public required IReadOnlyList<float> CrestMetres { get; init; }
        public required IReadOnlyList<float> ThinMetres { get; init; }
        public required float ThinKeep { get; init; }
        public required float ThinWiden { get; init; }
        public required IReadOnlyList<float> SurfaceMetres { get; init; }
        public required IReadOnlyList<float> SurfaceFarMetres { get; init; }
        public required IReadOnlyList<float> SheetMetres { get; init; }
        public required IReadOnlyList<float> Grade { get; init; }
        public required IReadOnlyList<float> Light { get; init; }
        public required IReadOnlyList<float> Bark { get; init; }
        public required float Facing { get; init; }
        public required float SnagShade { get; init; }
        public required float Bump { get; init; }
        public required float TileGain { get; init; }
        public required float TileMetres { get; init; }
        public required float CrownMetres { get; init; }
        public required float Sheen { get; init; }
        public required float Sink { get; init; }
        public required IReadOnlyList<float> SurfaceTint { get; init; }
        public required float LitterDark { get; init; }
        public required float CutPale { get; init; }
    }

    /// <summary>One of the biome's own weather states: its name, which names its weather file (<see cref="SkyFile"/>), and
    /// the time of day it stands for.</summary>
    public sealed record SkyState
    {
        public required string Name { get; init; }
        public required SkyTime Time { get; init; }
    }

    /// <summary>The biome's own weather states, each a weather file beside the profile (<see cref="SkyFile"/>). A state
    /// stands in for the borrowed chapter's sky, fog, sun and clouds. Several may share a time, the first listed being
    /// that time's default, and a stage flies the default day. No state keeps the chapter's weather. The files are read
    /// in docs/generated-biomes.md.</summary>
    public sealed record SkyTune
    {
        public required IReadOnlyList<SkyState> States { get; init; }

        /// <summary>The weather kinds the biome flies, by name (<see cref="KindNamed"/>), each with its weight in a career's
        /// roll. The list is also the set a flag or a scenario may pick from.</summary>
        public required IReadOnlyDictionary<string, int> Weather { get; init; }

        /// <summary>The sandstorm's dust, an sRGB triple 0 to 255, null on a biome with no sandstorm.</summary>
        public required IReadOnlyList<float>? DustColour { get; init; }

        /// <summary>The kinds <see cref="Weather"/> lists, in file order.</summary>
        public IReadOnlyList<WeatherKind> Kinds => Weather.Keys.Select(k => KindNamed(k) ?? throw new InvalidOperationException($"no weather kind '{k}'")).ToList();

        /// <summary>The first state listed for <paramref name="time"/>, null for a time the biome has none of.</summary>
        public SkyState? Default(SkyTime time) => States.FirstOrDefault(s => s.Time == time);
    }

    /// <summary>The models a career sortie over the biome places in place of the shared ones. The battery is a
    /// generated model with a gun rig, null for none. The light gun is another, standing in some of the battery's
    /// places (<c>Site.Heavy</c>), null for none. The dump map renames a supply dump part to the biome's model.</summary>
    public sealed record SortieTune
    {
        public required string? Battery { get; init; }

        public string? Gun { get; init; }

        public required IReadOnlyDictionary<string, string> Dump { get; init; }

        /// <summary>The model a supply dump's <paramref name="part"/> is built from here.</summary>
        public string DumpPart(string part) => Dump.GetValueOrDefault(part, part);
    }
}
