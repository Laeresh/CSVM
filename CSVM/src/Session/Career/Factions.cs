using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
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
}

/// <summary>One faction of the table. Its <see cref="Livery"/> is the Instant Action militia its planes
/// are painted as, null for the shipped skins. Its <see cref="Enemies"/> are faction ids. Its
/// <see cref="Jobs"/> are the jobs it offers as an employer.</summary>
public sealed record Faction(string Id, string Name, FactionKind Kind, string? Livery, IReadOnlyList<string> Enemies, IReadOnlyList<JobType> Jobs);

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
            .Select(r => new Faction(r.Id!, r.Name ?? r.Id!, r.Kind, r.Livery, r.Enemies ?? new List<string>(), r.Jobs ?? new List<JobType>())));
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
    /// passes on any faction's work.</summary>
    public static IReadOnlyList<FactionKind> KindsOf(EmployerKind employer) => employer switch
    {
        EmployerKind.Nation => new[] { FactionKind.Nation },
        EmployerKind.Corporation => new[] { FactionKind.Corporation, FactionKind.SecurityCompany },
        EmployerKind.Militia => new[] { FactionKind.Militia, FactionKind.PirateGang },
        _ => Enum.GetValues<FactionKind>(),
    };

    /// <summary>The faction <paramref name="id"/>, or null for none or an id the table lacks.</summary>
    public Faction? Of(string? id) => id == null ? null : Array.Find(_all, f => f.Id == id);

    /// <summary>The stock airframe ids faction <paramref name="id"/> flies: its livery's Instant Action
    /// group's aircraft. Empty for none, an unknown id or a faction with no livery.</summary>
    public IReadOnlyList<int> AirframesOf(string? id)
    {
        string? livery = Of(id)?.Livery;
        var group = Mech3.InstantAction.Militias.FirstOrDefault(m => m.Name == livery).Aircraft ?? Array.Empty<string>();
        var stock = Mech3.InstantAction.Airframes;
        return Enumerable.Range(0, stock.Count).Where(a => group.Contains(stock[a].Name)).ToList();
    }

    /// <summary><paramref name="contract"/> with its employer and target faction. The employer is of its
    /// <see cref="EmployerKind"/> and offers its job where one does. The port's owner weighs
    /// <see cref="CareerTunes.HomeNationWeight"/>: the port flying the contract's generated biome, else its chapter's. The target is one of the employer's enemies, a pirate
    /// gang on a defence job where it has one. A base defence names none.</summary>
    public Contract Assign(Contract contract, CareerTunes tunes)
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
        string? owner = ((contract.Generated == null ? null : CareerPorts.All.FirstOrDefault(p => p.Biome == contract.Generated.Biome))
            ?? CareerPorts.All.FirstOrDefault(p => p.World == contract.Chapter))?.Nation;
        var weights = pool.Select(f => f.Id == owner ? Math.Max(1, tunes.HomeNationWeight) : 1).ToList();
        int pick = dice.Range(EmployerDraw, 0, weights.Sum() - 1);
        int at = 0;
        while (pick >= weights[at])
        {
            pick -= weights[at++];
        }

        var employer = pool[at];
        var enemies = employer.Enemies.Where(id => id != employer.Id).Select(Of).OfType<Faction>().ToList();
        if (contract.Job is JobType.ClientDefence or JobType.Escort or JobType.GroundDefence
            && enemies.Where(f => f.Kind == FactionKind.PirateGang).ToList() is { Count: > 0 } raiders)
        {
            enemies = raiders;
        }

        var target = enemies.Count == 0 ? null : enemies[dice.Range(TargetDraw, 0, enemies.Count - 1)];
        return contract with { EmployerFaction = employer.Id, TargetFaction = target?.Id };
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
    }
}
