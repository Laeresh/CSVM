using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// Which ground candidates stand on land, per chapter, as measured in the built world by the
/// <c>career-land-sites</c> suite and committed in <c>CSVM/data/career_land_sites.json</c>. The
/// generator reads it before the world exists, so a strike never aims at the sea and the briefing
/// matches what flies. A chapter the file does not list keeps every candidate, and the placer
/// drops what the world refuses. The same suites measure which land candidates hold a rescue's pickup run
/// (<see cref="Pickup.HeadingFor"/>) into <c>CSVM/data/career_pickup_sites.json</c>; a chapter it does not list has none.
/// </summary>
public sealed class CareerLandSites
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_land_sites.json";

    /// <summary>The committed pickup sites, read as the land file is.</summary>
    public const string PickupPath = "res://data/career_pickup_sites.json";

    private readonly Dictionary<string, HashSet<(int X, int Z)>> _land;
    private readonly Dictionary<string, Dictionary<(int X, int Z), float>> _pickups;

    private CareerLandSites(Dictionary<string, HashSet<(int X, int Z)>> land, Dictionary<string, Dictionary<(int X, int Z), float>>? pickups = null)
    {
        _land = land;
        _pickups = pickups ?? new(StringComparer.OrdinalIgnoreCase);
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

    /// <summary>The pickup file's text: each chapter's pickup candidates as <c>[x, z, heading]</c>, sorted, the heading in whole degrees.</summary>
    public static string WritePickups(IReadOnlyDictionary<string, IEnumerable<(GroundCandidate Site, float HeadingDeg)>> pickups)
    {
        var doc = pickups
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .ToDictionary(kv => kv.Key, kv => kv.Value.Select(p => new[] { Key(p.Site).X, Key(p.Site).Z, (int)MathF.Round(p.HeadingDeg) })
                .DistinctBy(p => (p[0], p[1])).OrderBy(p => p[0]).ThenBy(p => p[1]).ToArray());
        return JsonSerializer.Serialize(doc) + "\n";
    }

    public static CareerLandSites Parse(string json, string? pickups = null)
    {
        var land = new Dictionary<string, HashSet<(int X, int Z)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (chapter, points) in JsonSerializer.Deserialize<Dictionary<string, int[][]>>(json) ?? new())
        {
            land[chapter] = points.Where(p => p.Length == 2).Select(p => (p[0], p[1])).ToHashSet();
        }

        var runs = new Dictionary<string, Dictionary<(int X, int Z), float>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (chapter, points) in pickups == null ? new() : JsonSerializer.Deserialize<Dictionary<string, int[][]>>(pickups) ?? new())
        {
            runs[chapter] = points.Where(p => p.Length == 3).ToDictionary(p => (p[0], p[1]), p => (float)p[2]);
        }

        return new CareerLandSites(land, runs);
    }

    /// <summary>The committed files, or <see cref="None"/> when the land file is missing or unreadable. The pickup file is the one
    /// beside the land file; a missing one lists none.</summary>
    public static CareerLandSites Load(string path = DefaultPath)
    {
        try
        {
            string pickups = path == DefaultPath ? PickupPath : Path.Combine(Path.GetDirectoryName(path) ?? ".", Path.GetFileName(PickupPath));
            return Read(path) is { } land ? Parse(land, Read(pickups)) : None;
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
    /// chapter never measured. Its pickups are the listed candidates on their headings.</summary>
    public SiteCatalogue OnLand(string chapter, SiteCatalogue catalogue)
    {
        var landed = _land.TryGetValue(chapter, out var land) ? catalogue.WithGround(c => land.Contains(Key(c))) : catalogue;
        return _pickups.TryGetValue(chapter, out var runs)
            ? landed.WithPickups(landed.GroundCandidates.Where(c => runs.ContainsKey(Key(c))).Select(c => new PickupSite(new Vector3(c.X, c.Altitude, c.Z), runs[Key(c)])))
            : landed;
    }

    // The file's text, through Godot for a res:// path, or null where it is missing.
    private static string? Read(string path)
    {
        bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
        if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
        {
            Log.Warn("core", $"career: no career sites file at {path}");
            return null;
        }

        return viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path);
    }
}
