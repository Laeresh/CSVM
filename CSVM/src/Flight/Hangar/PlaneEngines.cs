using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hangar;

/// <summary>
/// Where each airframe's engines sit, the table in <c>CSVM/data/plane_engines.json</c>. Per stock model node, it holds
/// each propeller hub's plane-frame position, read from the model's <c>geometry/dontmove/staticpropN</c> discs. No
/// marker names an engine (docs/formats/markers.md), and four airframes carry theirs at the back. A plane mod takes
/// its <c>plane.json</c>'s <c>engines</c>, else its parent's entry. The hangar's blueprint pins them. Engine-free but
/// for <see cref="Load"/>'s read of a <c>res://</c> path.
/// </summary>
public sealed class PlaneEngines
{
    /// <summary>A table naming no airframe, which a missing or unreadable file leaves.</summary>
    public static readonly PlaneEngines Empty = new(new Dictionary<string, IReadOnlyList<Vector3>>(StringComparer.OrdinalIgnoreCase));

    private static PlaneEngines? _shipped;

    private readonly Dictionary<string, IReadOnlyList<Vector3>> _planes;

    private PlaneEngines(Dictionary<string, IReadOnlyList<Vector3>> planes) => _planes = planes;

    /// <summary>The committed file, read through Godot's file access since an exported build keeps it in the pck.</summary>
    public static string DefaultPath => "res://data/plane_engines.json";

    /// <summary>The committed table, read on first use.</summary>
    public static PlaneEngines Shipped => _shipped ??= Load(DefaultPath);

    /// <summary>The airframes the table names, as read.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<Vector3>> Planes => _planes;

    /// <summary>The table at <paramref name="path"/>. Never throws: a missing or malformed file warns and yields
    /// <see cref="Empty"/>, so the blueprint pins no engine.</summary>
    public static PlaneEngines Load(string path)
    {
        bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
        try
        {
            byte[]? bytes = viaGodot ? (Godot.FileAccess.FileExists(path) ? Godot.FileAccess.GetFileAsBytes(path) : null) : (File.Exists(path) ? File.ReadAllBytes(path) : null);
            if (bytes == null)
            {
                Log.Warn("flight", $"plane engines: {path} not found, the blueprint pins no engine");
                return Empty;
            }

            var table = Parse(bytes);
            Log.Info("flight", $"plane engines: {table._planes.Count} airframe(s) read from {path}");
            return table;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("flight", $"plane engines: {path} could not be read ({e.Message}), the blueprint pins no engine");
            return Empty;
        }
    }

    /// <summary>The table in <paramref name="json"/>: a <c>planes</c> object of node to a list of positions. Throws
    /// <see cref="InvalidDataException"/> on a malformed entry and <see cref="JsonException"/> on bytes that are not JSON.</summary>
    public static PlaneEngines Parse(byte[] json)
    {
        ArgumentNullException.ThrowIfNull(json);
        int bom = json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF ? 3 : 0;
        using var doc = JsonDocument.Parse(json.AsMemory(bom));
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("planes", out var planes)
            || planes.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("no \"planes\" object");
        }

        var table = new Dictionary<string, IReadOnlyList<Vector3>>(StringComparer.OrdinalIgnoreCase);
        foreach (var plane in planes.EnumerateObject())
        {
            table[plane.Name] = Points(plane.Value) ?? throw new InvalidDataException($"\"{plane.Name}\" is not a list of [x, y, z] positions");
        }

        return new PlaneEngines(table);
    }

    /// <summary>A list of [x, y, z] positions in metres, each a finite number, or null for anything else. An empty
    /// list is a plane with no engine.</summary>
    public static IReadOnlyList<Vector3>? Points(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var points = new List<Vector3>();
        foreach (var point in list.EnumerateArray())
        {
            var xyz = point.ValueKind == JsonValueKind.Array && point.GetArrayLength() == 3
                ? point.EnumerateArray().Select(n => n.ValueKind == JsonValueKind.Number ? n.GetSingle() : float.NaN).ToArray()
                : null;
            if (xyz == null || !xyz.All(float.IsFinite))
            {
                return null;
            }

            points.Add(new Vector3(xyz[0], xyz[1], xyz[2]));
        }

        return points;
    }

    /// <summary>Stock node <paramref name="node"/>'s engines, none for a node the table leaves out.</summary>
    public IReadOnlyList<Vector3> Of(string node) => _planes.TryGetValue(node, out var engines) ? engines : Array.Empty<Vector3>();

    /// <summary>The engines <paramref name="node"/> flies with: a loaded mod's own <see cref="ModPlane.Engines"/>, else
    /// its parent's entry; a stock node's own entry.</summary>
    public IReadOnlyList<Vector3> For(string node, ModPlanes mods)
    {
        ArgumentNullException.ThrowIfNull(mods);
        return mods.Find(node) is { } mod ? mod.Engines ?? Of(mod.KindOf) : Of(node);
    }
}
