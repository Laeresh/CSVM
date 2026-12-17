using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// The North American nations as lat/long polygons, and which nation a position lies in. The file,
/// <c>CSVM/data/career_nations.json</c>, is converted from the fan atlas's KMZ by
/// <c>scripts/ConvertCareerNations.ps1</c>. A nation is several rings (an island group, a split territory); a point inside
/// any of them is in the nation.
/// </summary>
public sealed class CareerNations
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_nations.json";

    private readonly (string Name, double[][][] Rings)[] _nations;

    private CareerNations((string Name, double[][][] Rings)[] nations)
    {
        _nations = nations;
    }

    /// <summary>No polygons: every position is at sea.</summary>
    public static CareerNations None { get; } = new(Array.Empty<(string, double[][][])>());

    /// <summary>Each nation's rings of <c>[lon, lat]</c> points in degrees, in the file's (name) order.</summary>
    public IReadOnlyList<(string Name, double[][][] Rings)> Nations => _nations;

    public static CareerNations Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var nations = doc.RootElement.GetProperty("nations").EnumerateObject()
            .Select(p => (p.Name, p.Value.Deserialize<double[][][]>() ?? Array.Empty<double[][]>()))
            .ToArray();
        return new CareerNations(nations);
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CareerNations Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no nations at {path}, every position reads as sea");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn("core", $"career: cannot read nations at {path} ({e.Message}), every position reads as sea");
            return None;
        }
    }

    /// <summary>The nation the position lies in, or null at sea. Where two nations' borders overlap
    /// the first by name wins.</summary>
    public string? NationAt(double lat, double lon)
    {
        foreach (var (name, rings) in _nations)
        {
            if (rings.Any(r => Contains(r, lon, lat)))
            {
                return name;
            }
        }

        return null;
    }

    // Even-odd ray cast in planar degrees; no kept nation crosses the antimeridian.
    private static bool Contains(double[][] ring, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            double xi = ring[i][0], yi = ring[i][1], xj = ring[j][0], yj = ring[j][1];
            if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi) / (yj - yi)) + xi)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
