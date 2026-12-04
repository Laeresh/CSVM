using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// Which ground candidates stand on land, per chapter, as measured in the built world by the
/// <c>career-land-sites</c> suite and committed in <c>CSVM/data/career_land_sites.json</c>. The
/// generator reads it before the world exists, so a strike never aims at the sea and the briefing
/// matches what flies. A chapter the file does not list keeps every candidate, and the placer
/// drops what the world refuses.
/// </summary>
public sealed class CareerLandSites
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_land_sites.json";

    private readonly Dictionary<string, HashSet<(int X, int Z)>> _land;

    private CareerLandSites(Dictionary<string, HashSet<(int X, int Z)>> land)
    {
        _land = land;
    }

    /// <summary>Nothing measured: every chapter keeps every candidate.</summary>
    public static CareerLandSites None { get; } = new(new Dictionary<string, HashSet<(int X, int Z)>>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The key a candidate is listed under: its ground point to the metre.</summary>
    public static (int X, int Z) Key(GroundCandidate c) => ((int)MathF.Round(c.X), (int)MathF.Round(c.Z));

    /// <summary>The file's text: each chapter's land candidates as <c>[x, z]</c> pairs, sorted.</summary>
    public static string Write(IReadOnlyDictionary<string, IEnumerable<GroundCandidate>> land)
    {
        var doc = land
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .ToDictionary(kv => kv.Key, kv => kv.Value.Select(Key).Distinct().OrderBy(k => k.X).ThenBy(k => k.Z).Select(k => new[] { k.X, k.Z }).ToArray());
        return JsonSerializer.Serialize(doc) + "\n";
    }

    public static CareerLandSites Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<Dictionary<string, int[][]>>(json) ?? new();
        var land = new Dictionary<string, HashSet<(int X, int Z)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (chapter, points) in doc)
        {
            land[chapter] = points.Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToHashSet();
        }

        return new CareerLandSites(land);
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CareerLandSites Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no land sites at {path}, strikes may aim at the sea");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("core", $"career: cannot read land sites at {path} ({e.Message}), strikes may aim at the sea");
            return None;
        }
    }

    /// <summary>Whether <paramref name="chapter"/> was measured.</summary>
    public bool Knows(string chapter) => _land.ContainsKey(chapter);

    /// <summary><paramref name="catalogue"/> with only its land candidates, or unchanged for a
    /// chapter never measured.</summary>
    public SiteCatalogue OnLand(string chapter, SiteCatalogue catalogue) =>
        _land.TryGetValue(chapter, out var land) ? catalogue.WithGround(c => land.Contains(Key(c))) : catalogue;
}
