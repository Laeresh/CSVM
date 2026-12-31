using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSVM.Mech3.Generated;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>The strategic map's five regions, easiest first (zeppelin-travel decision 8).</summary>
public enum CareerRegion
{
    Hawaii,
    Northwest,
    Hollywood,
    Colorado,
    Manhattan,
}

/// <summary>
/// One port the zeppelin can moor at. Its contracts fly <see cref="World"/>, a chapter folder. Its
/// <see cref="Nation"/> is the map nation it lies in, the <see cref="Factions"/> id that owns it and is the law
/// there (the polygons' own, docs/architecture/Session.md). A <see cref="Lawless"/> port answers to no one: no
/// law's fee, never closed, never refused. A port with a <see cref="Biome"/> flies a generated world of that biome over
/// <see cref="World"/>, the chapter it borrows, and the board and briefing call it <see cref="Place"/>. A crate of
/// a <see cref="Dear"/> kind sells there at <see cref="MarketTunes.CargoDearFactor"/>, one of a <see cref="Cheap"/> kind at
/// <see cref="MarketTunes.CargoCheapFactor"/>, and every other kind at the base; <see cref="RegionStart"/> marks <see cref="CareerPorts.StartOf"/>.
/// </summary>
public sealed record Port(string Id, string Name, string World, CareerRegion Region, double Lat, double Lon, bool Shipyard, string Nation, bool Lawless = false,
    string? Biome = null, string? Place = null, IReadOnlyList<GoodsKind>? Dear = null, IReadOnlyList<GoodsKind>? Cheap = null, bool RegionStart = false)
{
    /// <summary>The dice stream a contract's generated world is drawn on, keyed by the contract's seed.</summary>
    public const string StageStream = "generated world";

    /// <summary>The generated world a contract seeded <paramref name="seed"/> flies at this port, null at an original world's.
    /// Its world seed and coast are draws on the contract's seed, so a contract always flies the same world (PLAN-generated-worlds decision 28).
    /// A biome whose profile lays no coast (the islands' archipelago) never flies one. Another <paramref name="stream"/> draws another world.</summary>
    public GeneratedStage? StageFor(ulong seed, CareerTunes tunes, string stream = StageStream)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        if (Biome == null)
        {
            return null;
        }

        var dice = CareerDice.For(seed, stream);
        bool coast = BiomeProfile.Named(Biome)?.Sea.Layouts.Contains(BiomeProfile.Coast) == true && dice.Unit(1) < tunes.GeneratedCoastShare;
        return new GeneratedStage(Biome, dice.Range(0, 0, int.MaxValue), coast);
    }
}

/// <summary>
/// The ports, read from the committed <c>CSVM/data/career_ports.json</c>, so a later port is a row with no code
/// change. A port flies an original chapter's world, one port per world, or a generated world over a borrowed chapter
/// (its <see cref="Port.Biome"/>). Positions are the design's Legends places where a world's missions sit, the rest the
/// plan's (PLAN-career-zeppelin-travel A1).
/// </summary>
public static class CareerPorts
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_ports.json";

    /// <summary>The world a new career, and a version 2 save, is moored on: Hawaii's. A unit test keeps the start
    /// port on it.</summary>
    public const string StartWorld = "C3";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static IReadOnlyList<Port>? _all;

    /// <summary>Every port in table order, the start port first. A save keys each by <see cref="Port.Id"/>,
    /// so an id never changes. Read on first use; the test assembly binds it from the repository's file,
    /// since <c>res://</c> needs the engine.</summary>
    public static IReadOnlyList<Port> All
    {
        get => _all ??= Load();
        internal set => _all = value;
    }

    /// <summary>The first port, Hawaii's start, which keeps the career's own seed (<see cref="PortState"/>) wherever a career starts.</summary>
    public static Port Start => All[0];

    /// <summary>The port a career started in <paramref name="region"/> moors at: the region's <see cref="Port.RegionStart"/>
    /// port, else its first, else <see cref="Start"/>.</summary>
    public static Port StartOf(CareerRegion region) =>
        All.FirstOrDefault(p => p.Region == region && p.RegionStart) ?? All.FirstOrDefault(p => p.Region == region) ?? Start;

    /// <summary>The port with <paramref name="id"/>, or null.</summary>
    public static Port? Of(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>The first port of <paramref name="region"/> that flies a generated biome, or null for a region with none. An
    /// overland ambush there flies its biome and world (C22).</summary>
    public static Port? BiomeOf(CareerRegion region) => All.FirstOrDefault(p => p.Region == region && p.Biome != null);

    /// <summary>The place the board and briefing name for <paramref name="stage"/>: its biome's port's, a coast's with
    /// " coast" after it. A biome no port flies takes the name of the port flying the chapter it borrows. Null for no stage.
    /// The ports are <see cref="All"/> unless <paramref name="ports"/> names others.</summary>
    public static string? PlaceOf(GeneratedStage? stage, IReadOnlyList<Port>? ports = null)
    {
        if (stage == null)
        {
            return null;
        }

        ports ??= All;
        string? place = ports.FirstOrDefault(p => p.Biome == stage.Biome)?.Place
            ?? (BiomeProfile.Named(stage.Biome) is { } profile ? ports.FirstOrDefault(p => p.Biome == null && p.World == profile.Chapter)?.Name : null);
        return place == null ? null : stage.Coast ? Lines.Format("career.coast", place) : place;
    }

    /// <summary>The ports of <paramref name="json"/> in its order. An unknown key or region, a row without an id,
    /// name, world, region or nation, or no port at all throws. So does a biome the game cannot build over that world,
    /// or one without a place, and a second start port in one region. A port naming one goods kind both dear and cheap throws.</summary>
    public static IReadOnlyList<Port> Parse(string json)
    {
        var rows = (JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc()).Ports ?? new List<Row>();
        if (rows.Count == 0 || rows.Any(r => string.IsNullOrEmpty(r.Id) || string.IsNullOrEmpty(r.Name) || string.IsNullOrEmpty(r.World) || string.IsNullOrEmpty(r.Nation) || r.Region == null))
        {
            throw new JsonException("a port needs an id, a name, a world, a region and a nation, and the table a port");
        }

        // A biome flies over the chapter its profile borrows, which the launch and the briefing build it on.
        if (rows.Any(r => r.Biome != null && (BiomeProfile.Named(r.Biome) is not { } biome || biome.Biome != r.Biome || r.World != biome.Chapter || string.IsNullOrEmpty(r.Place))))
        {
            throw new JsonException($"a port's biome is one of {string.Join(", ", BiomeProfile.Known)}, over the chapter its profile borrows, with a place");
        }

        if (rows.Where(r => r.RegionStart).GroupBy(r => r.Region).Any(g => g.Count() > 1))
        {
            throw new JsonException("a region has at most one start port");
        }

        if (rows.Any(r => r.Dear != null && r.Cheap != null && r.Dear.Intersect(r.Cheap).Any()))
        {
            throw new JsonException("a port's goods kind is dear or cheap, not both");
        }

        return rows.Select(r => new Port(r.Id!, r.Name!, r.World!, r.Region!.Value, r.Lat, r.Lon, r.Shipyard, r.Nation!, r.Lawless, r.Biome, r.Place, r.Dear, r.Cheap, r.RegionStart)).ToArray();
    }

    /// <summary>The committed file. A career cannot run without its ports, so a missing or unreadable file throws.</summary>
    public static IReadOnlyList<Port> Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                throw new FileNotFoundException("no career ports", path);
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            throw new InvalidOperationException($"career: cannot read the ports at {path} ({e.Message})", e);
        }
    }

    private sealed class Doc
    {
        public List<Row>? Ports { get; set; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed class Row
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public string? World { get; set; }

        public CareerRegion? Region { get; set; }

        public double Lat { get; set; }

        public double Lon { get; set; }

        public bool Shipyard { get; set; }

        public string? Nation { get; set; }

        public bool Lawless { get; set; }

        public string? Biome { get; set; }

        public string? Place { get; set; }

        public List<GoodsKind>? Dear { get; set; }

        public List<GoodsKind>? Cheap { get; set; }

        public bool RegionStart { get; set; }
    }
}

/// <summary>
/// What a career remembers of one port: its shelf, recruit pool and board, kept whether or not the
/// gang is moored there (zeppelin-travel decision 5). Each rolls on the port's own <see cref="Seed"/>.
/// </summary>
public sealed class PortState
{
    internal PortState(Port port, ulong careerSeed)
    {
        Port = port;

        // The start port keeps the career's own seed, so a version 2 save and phase 2's rolls stand.
        Seed = port == CareerPorts.Start ? careerSeed : CareerDice.For(careerSeed, "port-" + port.Id).Next(0);
        Board = new ContractBoard(port);
    }

    public Port Port { get; }

    public PortShelf Shelf { get; } = new();

    /// <summary>This week's candidates for hire at this port.</summary>
    public RecruitPool Recruits { get; } = new();

    public ContractBoard Board { get; }

    /// <summary>The seed this port's shelf, pool and board draw on.</summary>
    internal ulong Seed { get; }
}
