using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// A contract's story, read from the committed <c>CSVM/data/career_prose.json</c>, which
/// <c>CSVM/data/career_prose.py</c> writes. A template per job and employer faction kind is the employer's pitch,
/// a template per event kind or base defence kind the crew chief's. A job about a set piece has the piece's own.
/// Faction names, faction epithets, port areas and the ship's name fill its slots. Every pick is a draw on the contract's seed on <see cref="Stream"/>, so every page and reload shows the same text
/// and no other draw moves. A template whose slot this contract cannot fill is passed over.
/// </summary>
public sealed partial class CareerProse
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_prose.json";

    /// <summary>The dice stream every pick is drawn on, keyed by the contract's seed.</summary>
    public const string Stream = "prose";

    // The slot of the ship the story is about. The template writes its article, so it reads "the Night Heron" or "the zeppelin".
    private const string ShipSlot = "ship";

    private static CareerProse? _shipped;

    private readonly JsonElement _root;

    private CareerProse(JsonElement root) => _root = root;

    /// <summary>No prose: every story is null.</summary>
    public static CareerProse None { get; } = Parse("{}");

    /// <summary>The committed pool, read on first use. The test assembly binds it from the repository's file,
    /// since <c>res://</c> needs the engine.</summary>
    public static CareerProse Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    private static string[] CompassPoints => new[] { Lines.Text("career.north"), Lines.Text("career.northeast"), Lines.Text("career.east"), Lines.Text("career.southeast"), Lines.Text("career.south"), Lines.Text("career.southwest"), Lines.Text("career.west"), Lines.Text("career.northwest") };

    public static CareerProse Parse(string json) => new(JsonDocument.Parse(json).RootElement.Clone());

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CareerProse Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no prose at {path}, contracts carry no story");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("core", $"career: cannot read the prose at {path} ({e.Message}), contracts carry no story");
            return None;
        }
    }

    /// <summary>The port whose board offers <paramref name="contract"/>: its generated world's, else the one flying its chapter.</summary>
    public static Port? PortOf(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return contract.Generated is { } stage
            ? CareerPorts.All.FirstOrDefault(p => p.Biome == stage.Biome)
            : CareerPorts.All.FirstOrDefault(p => p.Biome == null && p.World == contract.Chapter);
    }

    /// <summary>Who told the gang of tip <paramref name="contract"/>: its broker or patron by name, else someone about the port, drawn on its seed.</summary>
    public string SourceOf(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var talkers = Texts("tips", "sources");
        return contract.Sponsor is { } sponsor ? Factions.NameOf(sponsor)
            : talkers.Length == 0 ? string.Empty : talkers[CareerDice.For(contract.Seed, Stream, 2).Range(0, 0, talkers.Length - 1)];
    }

    /// <summary>The board's story of <paramref name="contract"/>, its fee shown as <paramref name="fee"/>; null with no
    /// template for its job and employer or its kind. An event's story names a crew member and the top rival gang. A base
    /// defence's names the raiders and its port. A tip's is the gang's own talk and names its haul.</summary>
    public string? Story(CareerState state, Contract contract, int fee)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(contract);
        var slots = Slots(contract);
        slots["fee"] = new[] { string.Format(CultureInfo.InvariantCulture, "${0:N0}", fee) };
        Add(slots, ShipSlot, Ship(state, contract));
        if (contract.Event is { } kind and not EventSortieKind.CameraPlane)
        {
            Add(slots, "crew", state.Hands.Crew.Select(c => c.Name).ToArray());
            if (state.Rivals.Gangs.OrderByDescending(r => r.Grudge).FirstOrDefault() is { } rival)
            {
                Add(slots, "rival", Names(rival.Faction));
            }

            return Pick(contract.Seed, 0, Texts("events", kind.ToString(), "story"), slots);
        }

        if (contract.Job == JobType.Defence)
        {
            return Defence(state, contract);
        }

        if (contract.Tip)
        {
            slots["source"] = new[] { SourceOf(contract) };
            slots["haul"] = new[] { contract.Treasure?.Name ?? string.Format(CultureInfo.InvariantCulture, "${0:N0}", contract.Haul) };
            return Pick(contract.Seed, 0, Texts("tips", contract.Job.ToString(), contract.Treasure != null ? "treasure" : "story"), slots);
        }

        return Pick(contract.Seed, 0, Texts(PathOf(contract, "story")), slots);
    }

    /// <summary>What the employer adds at the briefing of <paramref name="mission"/>: where to go, and the ace's name on a
    /// hunt. Null for an event and with no template.</summary>
    public string? Tail(Contract contract, MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(mission);
        return Tail(contract, mission.Centre - mission.PlayerStart, mission.Ace?.Name);
    }

    /// <summary>The briefing's words for a sortie whose area lies <paramref name="to"/> from the start, its ace
    /// <paramref name="ace"/>, or none.</summary>
    public string? Tail(Contract contract, Godot.Vector3 to, string? ace)
    {
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.Event is { } and not EventSortieKind.CameraPlane)
        {
            return null;
        }

        var slots = Slots(contract);

        // Degrees clockwise from north, which is world -Z, as the compass tape reads.
        float bearing = ((MathF.Atan2(to.X, -to.Z) * 180f / MathF.PI) + 360f) % 360f;
        slots["direction"] = new[] { CompassPoints[(int)MathF.Round(bearing / 45f) % CompassPoints.Length] };
        if (ace != null)
        {
            slots["ace"] = new[] { ace };
        }

        return Pick(contract.Seed, 1, contract.Tip ? Texts("tips", "tail") : Texts(PathOf(contract, "tail")), slots);
    }

    private static void Add(Dictionary<string, string[]> slots, string slot, string[] values)
    {
        if (values.Length > 0)
        {
            slots[slot] = values;
        }
    }

    // The ship a story is about: the gang's own in a base defence, else the client's or the enemy's, named as MissionGenerator.Generate
    // names it. A contract with a story has no scenario, whose own name would win. None for a job about no ship.
    private static string[] Ship(CareerState state, Contract contract) => contract.Job switch
    {
        JobType.Defence => new[] { state.Zeppelin.Name },
        JobType.ClientDefence or JobType.Escort => new[] { ShipNames.Shipped.Of(contract, enemy: false) ?? Lines.Text("career_sortie.zeppelin") },
        JobType.ZeppelinAssault or JobType.CargoRaid => new[] { ShipNames.Shipped.Of(contract, enemy: true) ?? Lines.Text("career_sortie.zeppelin") },
        _ => Array.Empty<string>(),
    };

    private static string KindOf(Contract contract) => Factions.Shipped.Of(contract.EmployerFaction)?.Kind.ToString() ?? string.Empty;

    // Where a contract's templates lie: a job about a set piece has the piece's own, any other its job's by who hires.
    private static string[] PathOf(Contract contract, string part) => contract.Generated?.Piece is { } piece
        ? new[] { "pieces", piece.ToString(), contract.Job.ToString(), part }
        : new[] { "jobs", contract.Job.ToString(), KindOf(contract), part };

    // A template whose every slot fills, then each slot's value, each a draw on the seed's own stream.
    private static string? Pick(ulong seed, int which, string[] templates, Dictionary<string, string[]> slots)
    {
        var fit = templates.Where(t => SlotPattern().Matches(t).All(m => slots.ContainsKey(m.Groups[1].Value))).ToArray();
        if (fit.Length == 0)
        {
            return null;
        }

        var dice = CareerDice.For(seed, Stream, which);
        int draw = 0;
        string text = fit[dice.Range(draw++, 0, fit.Length - 1)];
        text = SlotPattern().Replace(text, m =>
        {
            var values = slots[m.Groups[1].Value];
            return m.Groups[1].Value == ShipSlot ? m.Value : values[dice.Range(draw++, 0, values.Length - 1)];
        });

        // A slot that opens a sentence reads "the Black Hat gang"; the sentence starts in capitals.
        text = SentenceStart().Replace(text, m => m.Groups[1].Value + char.ToUpperInvariant(m.Groups[2].Value[0]));

        // The ship's name goes in last and takes no draw: no other word hangs on it, and "St. mary" stays as the player wrote it.
        return slots.TryGetValue(ShipSlot, out var ship) ? text.Replace("{" + ShipSlot + "}", ship[0], StringComparison.Ordinal) : text;
    }

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex SlotPattern();

    [GeneratedRegex(@"(^|[.!?]\s+)([a-z])")]
    private static partial Regex SentenceStart();

    // The slots a contract fills before its fee, its mission or its gang are known.
    private Dictionary<string, string[]> Slots(Contract contract)
    {
        var slots = new Dictionary<string, string[]>(StringComparer.Ordinal);
        Add(slots, "employer", Names(contract.EmployerFaction));
        Add(slots, "target", Names(contract.TargetFaction));
        Add(slots, "target_epithet", Texts("factions", contract.TargetFaction, "epithets"));
        if (PortOf(contract) is { } port)
        {
            slots["port"] = new[] { port.Name };
            Add(slots, "place", Texts("ports", port.Id, "areas"));
        }

        // The biome's own ruin; the other set pieces' templates name them outright.
        Add(slots, "ruin", Texts("ruins", SetPieceWorlds.PlaceOf(contract.Generated)));
        return slots;
    }

    // The crew chief's story of the pending base defence or ambush, by its kind: who raids, its port and where it strikes.
    // An ambush's raiders fly no flag, as the slip's Target line says. A hunt with no law to send has no story.
    private string? Defence(CareerState state, Contract contract)
    {
        var kind = state.Jobs.PendingDefenceKind;
        var port = state.Jobs.PendingDefence ?? state.Voyage.Moored;
        var slots = new Dictionary<string, string[]>(StringComparer.Ordinal) { ["port"] = new[] { port.Name } };
        string? party = CareerSorties.DefenceFaction(kind, port, state.Notoriety.HeatRegion, contract.Seed);
        Add(slots, "raiders", party != null ? Names(party) : kind is DefenceKind.Collectors or DefenceKind.Hunt ? Array.Empty<string>() : new[] { Lines.Text("career.raiders_under_no_flag") });
        Add(slots, "place", kind switch
        {
            DefenceKind.Crossing => Array.Empty<string>(),
            DefenceKind.Overland => CareerPorts.PlaceOf(contract.Generated) is { } land ? new[] { Lines.Format("career.over", land) } : Array.Empty<string>(),
            _ => Texts("ports", port.Id, "areas"),
        });
        Add(slots, "crew", state.Hands.Crew.Select(c => c.Name).ToArray());
        Add(slots, ShipSlot, Ship(state, contract));
        return Pick(contract.Seed, 0, Texts("defences", kind.ToString(), "story"), slots);
    }

    // A faction the pool has no names for, a data row added alone, is called by its table name.
    private string[] Names(string? faction) =>
        Texts("factions", faction, "names") is { Length: > 0 } names ? names : faction == null ? Array.Empty<string>() : new[] { Factions.NameOf(faction) };

    // The strings at a path of the pool, none where any step is missing.
    private string[] Texts(params string?[] path)
    {
        var node = _root;
        foreach (string? step in path)
        {
            if (step == null || node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(step, out node))
            {
                return Array.Empty<string>();
            }
        }

        return node.ValueKind == JsonValueKind.Array ? node.EnumerateArray().Select(e => e.GetString() ?? string.Empty).ToArray() : Array.Empty<string>();
    }
}
