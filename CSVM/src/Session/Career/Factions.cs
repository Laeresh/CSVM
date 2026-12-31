using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>What a faction is. The player's own Fortune Hunter is none: it is not a faction.</summary>
public enum FactionKind
{
    PirateGang,
    Corporation,
    SecurityCompany,
    Militia,
    Nation,

    /// <summary>A fence and informer with a standing of their own, never an employer or a target (<see cref="Session.Career.Broker"/>).</summary>
    Broker,
}

/// <summary>One faction of the table. Its <see cref="Livery"/> is the Instant Action militia its planes
/// are painted as, null for a map nation, which has a paint instead. Its <see cref="Enemies"/> are faction ids, and its
/// <see cref="Jobs"/> are the jobs it offers as an employer. A nation's <see cref="RivalNations"/> are the nation ids it
/// hires the gang against (F51), drawn apart from its enemies so no enemy draw moves. Its <see cref="Paint"/>, where it
/// has one, is worn over its livery's paint; the livery still names its airframes. Its <see cref="Port"/>
/// is a broker's alone, null for one that travels.</summary>
public sealed record Faction(string Id, string Name, FactionKind Kind, string? Livery, IReadOnlyList<string> Enemies, IReadOnlyList<JobType> Jobs,
    IReadOnlyList<string>? RivalNations = null, FactionPaint? Paint = null, string? Port = null);

/// <summary>A faction's own livery (#489): a pattern or a shipped paint job's id, with colours and decals. The three
/// 0-255 colours are body, dark trim and light trim, the three stock decals nose, tail and wing.
/// A plane the pattern or job has no skins for wears <see cref="WhereMissing"/>.
/// A slot's <see cref="Pictures"/> name is a picture of the player's decal folder worn over its decal where
/// that file exists. Its aces wear their own militia's paint or decals where the flags say so.</summary>
public sealed class FactionPaint
{
    /// <summary>The pattern a plane wears where the faction's ships no skins for it; it covers every airframe.</summary>
    public const string WhereMissing = "fortune";

    /// <summary>A decal slot showing nothing: a transparent picture over the plane's own logo.</summary>
    public const int NoDecal = -1;

    public string Pattern { get; set; } = WhereMissing;

    public List<int[]> Colors { get; set; } = new();

    public List<int> Decals { get; set; } = new();

    public List<string?>? Pictures { get; set; }

    public bool AceOwnPaint { get; set; }

    public bool AceOwnDecals { get; set; }

    /// <summary>The player's own job worn instead of <see cref="Pattern"/>, by its id in <see cref="PaintJobs.Current"/>. ⚠ Never
    /// public: the table's reader would then take one from the shipped file.</summary>
    internal string? Repaint { get; init; }

    /// <summary>The table's own paint under a <see cref="Repaint"/>, null where the faction has none.</summary>
    internal FactionPaint? Table { get; init; }

    /// <summary>What an ace flies: <paramref name="faction"/>, with its own militia's <paramref name="own"/> paint or
    /// decals where the flags say so. Null for the shipped skins.</summary>
    public static PaintScheme? Ace(FactionPaint? paint, PaintScheme? faction, PaintScheme? own)
    {
        if (paint == null || faction == null || (paint.AceOwnPaint && paint.AceOwnDecals))
        {
            return own;
        }

        var basis = paint.AceOwnPaint ? own : faction;
        if (basis == null)
        {
            return null;
        }

        var scheme = basis.Copy();
        if ((paint.AceOwnDecals ? own : faction) is { } decals)
        {
            (scheme.NoseDecal, scheme.TailDecal, scheme.WingDecal, scheme.CustomDecals) = (decals.NoseDecal, decals.TailDecal, decals.WingDecal, decals.CustomDecals);
        }

        return scheme;
    }

    /// <summary>Whether <paramref name="pattern"/> is one of the original's fourteen, which no shipped job can take the name of.</summary>
    public static bool IsPattern(string pattern) => CustomPlaneBuild.Patterns.Contains(pattern, StringComparer.OrdinalIgnoreCase);

    /// <summary>The scheme the faction's <paramref name="plane"/>, a model node, wears. Each named picture is looked up through
    /// <paramref name="picture"/>. ⚠ Ask for each plane: a paint job covers some and leaves the rest to
    /// <see cref="WhereMissing"/>.</summary>
    public PaintScheme Scheme(string plane, Func<string, byte[]?> picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var pictures = Enumerable.Range(0, 3).Select(i => Pictures?.ElementAtOrDefault(i) is { Length: > 0 } name ? picture(name) : null)
            .Select((p, i) => p ?? (Decal(i) == NoDecal ? DecalPixels.Blank : null)).ToArray();
        var scheme = new PaintScheme
        {
            Pattern = Pattern,
            Color1 = Color(0),
            Color2 = Color(1),
            Color3 = Color(2),
            NoseDecal = Decal(0),
            TailDecal = Decal(1),
            WingDecal = Decal(2),
            CustomDecals = pictures.Any(p => p != null) ? pictures : null,
            WhereMissing = WhereMissing,
        };
        if (Repaint == null)
        {
            return IsPattern(Pattern) ? scheme : PaintJobs.Shipped.Wear(scheme, Pattern, plane);
        }

        // A skin the player's job does not fit wears the table's paint, as a plane it lacks does.
        PaintJobs.Current.Wear(scheme, Repaint, plane);
        scheme.Instead = Table?.Scheme(plane, picture) ?? scheme.Instead;
        return scheme;
    }

    private int Decal(int slot) => slot < Decals.Count ? Decals[slot] : NoDecal;

    // A missing colour repeats the one before, as --paint-color= does.
    private Godot.Color Color(int slot) => Colors.Count == 0 ? PaintScheme.FromBytes(223, 0, 41)
        : Colors[Math.Min(slot, Colors.Count - 1)] is { Length: >= 3 } c ? PaintScheme.FromBytes(c[0], c[1], c[2]) : PaintScheme.FromBytes(0, 0, 0);
}

/// <summary>
/// The career's factions, read from the committed <c>CSVM/data/career_factions.json</c>, so a later
/// faction is a row with no code change. A map nation's id is its polygon's name in
/// <see cref="CareerNations"/>. A port's <see cref="Port.Nation"/> names it as the owner.
/// The <see cref="Assign"/> draw gives a contract its employer and target, pure in its seed. It draws on the
/// <see cref="Stream"/> dice at fixed indices, so no board draw moves. The table's order is the draw order.
/// </summary>
public sealed class Factions
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_factions.json";

    /// <summary>The dice stream every faction draw takes. ⚠ Never the board's <c>"board"</c> stream:
    /// a draw there re-rolls every pinned seed's offer.</summary>
    public const string Stream = "faction";

    /// <summary>The dice stream turning a nation's offer on a rival nation (F51), keyed by the contract's seed: the chance, then
    /// the rival. Its name keeps every pinned suite seed's first offer unconverted.</summary>
    public const string RivalStream = "nation-rival";

    /// <summary>The jobs whose target a rival nation can be: its patrols, airfields, zeppelins, trains and the raiders on a client.</summary>
    public static readonly IReadOnlyList<JobType> RivalJobs = new[]
    {
        JobType.Patrol, JobType.Strike, JobType.ZeppelinAssault, JobType.CargoRaid, JobType.Escort, JobType.ClientDefence, JobType.GroundDefence, JobType.TrainDefence,
        JobType.TrainAttack,
    };

    private const int EmployerDraw = 0;
    private const int TargetDraw = 1;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static Factions? _shipped;

    private readonly Faction[] _all;

    public Factions(IEnumerable<Faction> factions)
    {
        _all = factions.ToArray();
    }

    /// <summary>No factions: a contract names neither employer nor target.</summary>
    public static Factions None { get; } = new(Array.Empty<Faction>());

    /// <summary>The committed table, read on first use. The test assembly binds it from the
    /// repository's file, since <c>res://</c> needs the engine.</summary>
    public static Factions Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    public IReadOnlyList<Faction> All => _all;

    public static Factions Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc();
        return new Factions((doc.Factions ?? new List<Row>())
            .Where(r => !string.IsNullOrEmpty(r.Id))
            .Select(r => new Faction(r.Id!, r.Name ?? r.Id!, r.Kind, r.Livery, r.Enemies ?? new List<string>(), r.Jobs ?? new List<JobType>(), r.RivalNations, r.Paint, r.Port)));
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static Factions Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no factions at {path}, contracts name no employer or target");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            Log.Warn("core", $"career: cannot read the factions at {path} ({e.Message}), contracts name no employer or target");
            return None;
        }
    }

    /// <summary>The faction kinds a contract of <paramref name="employer"/> is offered by. A broker
    /// passes on any other faction's work.</summary>
    public static IReadOnlyList<FactionKind> KindsOf(EmployerKind employer) => employer switch
    {
        EmployerKind.Nation => new[] { FactionKind.Nation },
        EmployerKind.Corporation => new[] { FactionKind.Corporation, FactionKind.SecurityCompany },
        EmployerKind.Militia => new[] { FactionKind.Militia, FactionKind.PirateGang },
        EmployerKind.Pirate => new[] { FactionKind.PirateGang },
        _ => Enum.GetValues<FactionKind>().Where(k => k != FactionKind.Broker).ToArray(),
    };

    /// <summary>The stock airframe ids Instant Action militia <paramref name="livery"/> flies; empty for none or an unknown one.</summary>
    public static IReadOnlyList<int> AirframesOfLivery(string? livery)
    {
        var group = Mech3.InstantAction.Militias.FirstOrDefault(m => m.Name == livery).Aircraft ?? Array.Empty<string>();
        var stock = Mech3.InstantAction.Airframes;
        return Enumerable.Range(0, stock.Count).Where(a => group.Contains(stock[a].Name)).ToList();
    }

    /// <summary>The shipped table's name of faction <paramref name="id"/>, the id itself for one it lacks.</summary>
    public static string NameOf(string id) => Shipped.Of(id)?.Name ?? id;

    /// <summary>Whether a faction of <paramref name="employer"/>'s kinds offers <paramref name="job"/>.</summary>
    public bool Offers(EmployerKind employer, JobType job) => _all.Any(f => KindsOf(employer).Contains(f.Kind) && f.Jobs.Contains(job));

    /// <summary>The faction <paramref name="id"/>, or null for none or an id the table lacks.</summary>
    public Faction? Of(string? id) => id == null ? null : Array.Find(_all, f => f.Id == id);

    /// <summary>What faction <paramref name="id"/> wears on <paramref name="plane"/>, a model node: the player's repaint where its job
    /// covers the plane, else the table's own paint. Without a plane it is the colours and decals of the faction as a whole.
    /// ⚠ This machine's alone, so ask for it where something is built and never put it in a save or a message.</summary>
    public FactionPaint? PaintOf(string? id, string? plane = null)
    {
        var shipped = Of(id)?.Paint;
        if (Of(id) == null || PaintJobs.Current.Repaint(id!) is not { } own || (plane != null && PaintJobs.Current.Covering(own.Job, plane) == null))
        {
            return shipped;
        }

        return new FactionPaint
        {
            Repaint = own.Job,
            Table = shipped,
            Colors = own.Colors.Select(c => Array.ConvertAll(c, v => (int)v)).ToList(),
            Decals = own.Decals?.ToList() ?? shipped?.Decals ?? new(),
            Pictures = own.Decals == null ? shipped?.Pictures : null,
            AceOwnPaint = shipped?.AceOwnPaint == true,
            AceOwnDecals = shipped?.AceOwnDecals == true,
        };
    }

    /// <summary>Whether faction <paramref name="id"/> is a pirate gang; false for none or an id the table lacks.</summary>
    public bool IsGang(string? id) => Of(id)?.Kind == FactionKind.PirateGang;

    /// <summary>The stock airframe ids faction <paramref name="id"/> flies: its livery's Instant Action
    /// group's aircraft. Empty for none, an unknown id or a faction with no livery.</summary>
    public IReadOnlyList<int> AirframesOf(string? id) => AirframesOfLivery(Of(id)?.Livery);

    /// <summary><paramref name="contract"/> with its employer and target faction. The employer is of its
    /// <see cref="EmployerKind"/> and offers its job where one does. The port's owner weighs
    /// <see cref="HeatTunes.HomeNationWeight"/>: the port flying the contract's generated biome, else its chapter's. The target is one of the employer's enemies, a pirate
    /// gang on a defence job where it has one. A target or pirate employer of <paramref name="rivals"/> homed in that port's region
    /// weighs <see cref="HeatTunes.HomeGangWeight"/>. A nation's offer may turn on a rival nation (<see cref="RivalStream"/>); a base defence names none, an air race only the owner.</summary>
    public Contract Assign(Contract contract, CareerTunes tunes, Rivals? rivals = null)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(tunes);
        if (contract.Job == JobType.Defence || _all.Length == 0)
        {
            return contract;
        }

        var dice = CareerDice.For(contract.Seed, Stream);
        var kinds = KindsOf(contract.Employer);
        var ofKind = _all.Where(f => kinds.Contains(f.Kind)).ToList();
        var pool = ofKind.Where(f => f.Jobs.Contains(contract.Job)).ToList() is { Count: > 0 } offering ? offering
            : ofKind.Count > 0 ? ofKind : _all.ToList();
        // A generated world belongs to the port flying its biome, not to the chapter it borrows.
        var port = (contract.Generated == null ? null : CareerPorts.All.FirstOrDefault(p => p.Biome == contract.Generated.Biome))
            ?? CareerPorts.All.FirstOrDefault(p => p.World == contract.Chapter);
        string? owner = port?.Nation;
        if (contract.Job == JobType.AirRace)
        {
            return contract with { EmployerFaction = owner, TargetFaction = null };
        }

        var homeGangs = port == null ? null : rivals?.HomeTo(port.Region);
        // Only a pirate hire weighs the home gangs, so every other kind's pick stays as it fell.
        bool Home(Faction f) => contract.Employer == EmployerKind.Pirate && homeGangs?.Contains(f.Id) == true;
        var employer = pool[Weighted(dice, EmployerDraw, pool.Select(f => f.Id == owner ? Math.Max(1, tunes.Heat.HomeNationWeight) : Home(f) ? Math.Max(1, tunes.Heat.HomeGangWeight) : 1).ToList())];
        var enemies = employer.Enemies.Where(id => id != employer.Id).Select(Of).OfType<Faction>().ToList();
        if (contract.Job is JobType.ClientDefence or JobType.Escort or JobType.GroundDefence or JobType.TrainDefence
            && enemies.Where(f => f.Kind == FactionKind.PirateGang).ToList() is { Count: > 0 } raiders)
        {
            enemies = raiders;
        }

        // With no home gang among them every weight is 1, which draws exactly the even pick pinned seeds keep.
        var target = enemies.Count == 0 ? null
            : enemies[Weighted(dice, TargetDraw, enemies.Select(f => homeGangs?.Contains(f.Id) == true ? Math.Max(1, tunes.Heat.HomeGangWeight) : 1).ToList())];
        return contract with { EmployerFaction = employer.Id, TargetFaction = RivalOf(contract, employer, tunes)?.Id ?? target?.Id };
    }

    // Index into weights drawn on dice draw: each index as likely as its weight.
    private static int Weighted(CareerDice dice, int draw, List<int> weights)
    {
        int pick = dice.Range(draw, 0, weights.Sum() - 1);
        int at = 0;
        while (pick >= weights[at])
        {
            pick -= weights[at++];
        }

        return at;
    }

    // F51: a nation hiring as a nation turns a RivalJobs offer on one of its rival nations at RivalTargetChance, both on RivalStream.
    private Faction? RivalOf(Contract contract, Faction employer, CareerTunes tunes)
    {
        if (contract.Employer != EmployerKind.Nation || employer.Kind != FactionKind.Nation || contract.Event != null || !RivalJobs.Contains(contract.Job))
        {
            return null;
        }

        var rivals = (employer.RivalNations ?? Array.Empty<string>()).Select(Of).Where(f => f?.Kind == FactionKind.Nation && f.Id != employer.Id).ToList();
        var dice = CareerDice.For(contract.Seed, RivalStream);
        return rivals.Count == 0 || dice.Unit(0) >= tunes.Heat.RivalTargetChance ? null : rivals[dice.Range(1, 0, rivals.Count - 1)];
    }

    private sealed class Doc
    {
        public List<Row>? Factions { get; set; }
    }

    private sealed class Row
    {
        public string? Id { get; set; }

        public string? Name { get; set; }

        public FactionKind Kind { get; set; }

        public string? Livery { get; set; }

        public List<string>? Enemies { get; set; }

        public List<JobType>? Jobs { get; set; }

        public List<string>? RivalNations { get; set; }

        public FactionPaint? Paint { get; set; }

        public string? Port { get; set; }
    }
}
