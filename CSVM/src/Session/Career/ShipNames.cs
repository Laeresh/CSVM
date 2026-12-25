using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// The names of the career's zeppelins, read from the committed <c>CSVM/data/career_ship_names.json</c>: a pool for each nation of
/// <see cref="Factions"/> and one for each other <see cref="FactionKind"/>. A contract's hull draws its name from its owner's pool
/// on the contract's seed. A replay and every machine of a co-op sortie name it the same.
/// </summary>
public sealed class ShipNames
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_ship_names.json";

    /// <summary>The dice stream of the draw, keyed by the contract's seed: 0 the client's hull, 1 the enemy's. Its own stream, so
    /// no other draw moves.</summary>
    public const string Stream = "ship-name";

    /// <summary>The longest name, which a dock's marker line and the Zeppelin page's box both hold.</summary>
    public const int MaxLength = 20;

    /// <summary>The gang's own hull until the player renames it, and again once its name is emptied.</summary>
    public const string Gang = "Pandora";

    private static ShipNames? _shipped;

    private readonly IReadOnlyDictionary<string, List<string>> _pools;

    private ShipNames(IReadOnlyDictionary<string, List<string>> pools) => _pools = pools;

    /// <summary>No names: a hull goes by what it is.</summary>
    public static ShipNames None { get; } = new(new Dictionary<string, List<string>>());

    /// <summary>The committed names, read on first use. The test assembly binds it from the repository's file, since
    /// <c>res://</c> needs the engine.</summary>
    public static ShipNames Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static ShipNames Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no ship names at {path}, zeppelins go unnamed");
                return None;
            }

            using var doc = JsonDocument.Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
            return new ShipNames(doc.RootElement.GetProperty("pools").EnumerateObject()
                .ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(n => n.GetString()!).ToList(), StringComparer.Ordinal));
        }
        catch (Exception e) when (e is JsonException or IOException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn("core", $"career: cannot read the ship names at {path} ({e.Message}), zeppelins go unnamed");
            return None;
        }
    }

    /// <summary>Whether a ship's name takes <paramref name="c"/>: a letter or a digit of any script, a blank or one of <c>-'.&amp;</c>.</summary>
    public static bool Takes(char c) => char.IsLetterOrDigit(c) || " -'.&".Contains(c);

    /// <summary><paramref name="text"/> as a ship's name, or null where nothing of it is left. Every character no name takes is
    /// dropped, control and direction marks among them, and the rest cut to <see cref="MaxLength"/>. A leading "The" goes too, since
    /// every line that names a ship writes its own. A name from a save, the network or a scenario passes here before it is shown.</summary>
    public static string? Clean(string? text)
    {
        string kept = string.Concat((text ?? string.Empty).Where(Takes)).Trim();
        kept = kept.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? kept[4..].TrimStart() : kept;
        return kept.Length == 0 ? null : kept.Length > MaxLength ? kept[..MaxLength].TrimEnd() : kept;
    }

    /// <summary>The names faction <paramref name="owner"/>'s ships draw from: its own pool, else its kind's. An owner the table lacks,
    /// or none, sails as a company.</summary>
    public IReadOnlyList<string> PoolOf(string? owner) =>
        _pools.GetValueOrDefault(owner ?? string.Empty) ?? _pools.GetValueOrDefault((Factions.Shipped.Of(owner)?.Kind ?? FactionKind.Corporation).ToString()) ?? new List<string>();

    /// <summary>The name of <paramref name="contract"/>'s client hull, or with <paramref name="enemy"/> of the hull it is flown against.
    /// A story's own <paramref name="given"/> name beats the drawn one. The owner is the employer or the target, as
    /// <see cref="HullChoice"/> reads it. Two owners with one pool never draw one name. Null with no pool.</summary>
    public string? Of(Contract contract, bool enemy, string? given = null)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var pool = PoolOf(enemy ? contract.TargetFaction : contract.EmployerFaction);
        if (Clean(given) != null || pool.Count == 0)
        {
            return Clean(given);
        }

        int Drawn(int slot) => CareerDice.For(contract.Seed, Stream).Range(slot, 0, pool.Count - 1);
        bool taken = enemy && ReferenceEquals(pool, PoolOf(contract.EmployerFaction)) && Drawn(0) == Drawn(1);
        return pool[(Drawn(enemy ? 1 : 0) + (taken ? 1 : 0)) % pool.Count];
    }
}
