using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>
/// The paint a replacement airframe brings for itself, read from its <c>paint/</c> folder and its tint
/// block, which <see cref="PlanePainter"/> consults before crimson.rof's patterns. A plane mod's comes from
/// its folder, a stock airframe's from the model pack (<see cref="For"/>). Layout and precedence:
/// docs/formats/model-packs.md, "Liveries".
/// </summary>
public sealed class AirframeLivery
{
    private const string PaintFolder = "paint/";
    private const string MaskSuffix = ".mask.png";
    private const string DetailSuffix = ".detail.png";

    // Each model pack's liveries by airframe node, read once per pack: a tint decodes two PNGs.
    private static readonly ConditionalWeakTable<HdModels, Dictionary<string, AirframeLivery?>> Packs = new();

    // The paint each plane mod brings, by the file its graft draws from, so grafting an id anew drops it.
    private static readonly ConditionalWeakTable<HdModelMeshes, AirframeLivery> Brought = new();

    // Every file path, slashes, matched without case, to the path the reader takes.
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PaintBitmap?> _masks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModTint?> _parts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, byte[]?> _read;

    /// <param name="tint">The tint block's images and materials, paths relative to the airframe's folder.</param>
    /// <param name="files">The airframe's file paths relative to its folder.</param>
    /// <param name="read">The bytes of one of <paramref name="files"/>, or null.</param>
    /// <exception cref="InvalidDataException">A tint block image that does not read or decode.</exception>
    public AirframeLivery(RigTint? tint, IEnumerable<string> files, Func<string, byte[]?> read)
    {
        _read = read;
        foreach (string file in files)
        {
            _files[file.Replace('\\', '/')] = file;
        }

        Tint = tint == null ? null
            : ModTint.Decode(tint.Materials, Bytes(tint.Mask) ?? throw Missing(tint.Mask), Bytes(tint.Detail) ?? throw Missing(tint.Detail));
    }

    /// <summary>The tint block, the one-atlas shorthand over its listed materials, or null.</summary>
    public ModTint? Tint { get; }

    /// <summary>The livery of the airframe whose model node is <paramref name="node"/>: a plane mod's own,
    /// else the current model pack's, else null.</summary>
    public static AirframeLivery? For(string node) => OfMod(node) ?? FromPack(HdModels.Current, node);

    /// <summary>The paint the plane mod grafted as <paramref name="node"/> brings, or null.</summary>
    public static AirframeLivery? OfMod(string node) =>
        ModAirframes.MeshesFor(node) is { } file && Brought.TryGetValue(file, out var livery) ? livery : null;

    /// <summary>Gives the plane mod <see cref="ModAirframes.Add"/> grafted as <paramref name="id"/> its paint.</summary>
    public static void Bring(string id, AirframeLivery livery) =>
        Brought.AddOrUpdate(ModAirframes.MeshesFor(id) ?? throw new ArgumentException($"no plane mod is grafted as {id}", nameof(id)), livery);

    /// <summary>The pack's livery for <paramref name="node"/>: its <c>paint/</c> files and its rig.json
    /// tint. Null when it has neither. A tint that does not load is logged and left out.</summary>
    public static AirframeLivery? FromPack(HdModels pack, string node)
    {
        var known = Packs.GetOrCreateValue(pack);
        lock (known)
        {
            if (!known.TryGetValue(node, out var livery))
            {
                known[node] = livery = ReadPack(pack, node);
            }

            return livery;
        }
    }

    /// <summary>Whether <paramref name="pattern"/> paints anything of this airframe's own: a tint block, a
    /// part mask for every pattern, or a mask in <c>paint/&lt;pattern&gt;/</c>.</summary>
    public bool Paints(string pattern) =>
        Tint != null || _files.Keys.Any(k => IsTopMask(k)
            || (k.StartsWith(PaintFolder + pattern + "/", StringComparison.OrdinalIgnoreCase)
                && (k.EndsWith(".bm", StringComparison.OrdinalIgnoreCase) || k.EndsWith(MaskSuffix, StringComparison.OrdinalIgnoreCase))));

    /// <summary>The <c>paint/&lt;pattern&gt;/&lt;skin&gt;.BM</c> in the original's format, or null. A file
    /// that does not load is null, logged once.</summary>
    public PaintBitmap? Mask(string pattern, string skin)
    {
        string path = $"{PaintFolder}{pattern}/{skin}.bm";
        if (!_files.ContainsKey(path))
        {
            return null;
        }

        lock (_masks)
        {
            if (!_masks.TryGetValue(path, out var bm))
            {
                _masks[path] = bm = PaintBitmap.Load(Bytes(path));
                if (bm == null)
                {
                    Log.Warn("world", $"[paint] {path} is not a readable .BM, {skin} paints as if it were absent");
                }
            }

            return bm;
        }
    }

    /// <summary>The tint <paramref name="material"/> paints through under <paramref name="pattern"/>:
    /// <c>paint/&lt;pattern&gt;/&lt;material&gt;.mask.png</c>, else <c>paint/&lt;material&gt;.mask.png</c>,
    /// else the tint block where it lists the material, else null.</summary>
    public ModTint? TintFor(string pattern, string material)
    {
        string key = $"{pattern}/{material}";
        lock (_parts)
        {
            if (!_parts.TryGetValue(key, out var tint))
            {
                _parts[key] = tint = Part($"{PaintFolder}{pattern}/{material}", material)
                    ?? Part(PaintFolder + material, material)
                    ?? (Tint?.Covers(material) == true ? Tint : null);
            }

            return tint;
        }
    }

    private static AirframeLivery? ReadPack(HdModels pack, string node)
    {
        var files = pack.PaintFiles(node).ToList();
        AirframeLivery livery;
        try
        {
            livery = new AirframeLivery(PlaneRig.Load(pack, node)?.Tint, files, path => pack.PaintFile(node, path));
        }
        catch (InvalidDataException e)
        {
            Log.Warn("world", $"[paint] {node}: {e.Message}; it paints without the pack's tint");
            livery = new AirframeLivery(null, files, path => pack.PaintFile(node, path));
        }

        return livery.Tint == null && !files.Any(f => f.StartsWith(PaintFolder, StringComparison.OrdinalIgnoreCase)) ? null : livery;
    }

    private static InvalidDataException Missing(string path) => new($"tint image {path} is not in the airframe's files or does not read");

    // paint/<material>.mask.png, directly in paint/.
    private static bool IsTopMask(string path) =>
        path.StartsWith(PaintFolder, StringComparison.OrdinalIgnoreCase) && path.IndexOf('/', PaintFolder.Length) < 0
        && path.EndsWith(MaskSuffix, StringComparison.OrdinalIgnoreCase);

    // One material's tint from <stem>.mask.png, a part mask that does not load logged and skipped. Its
    // detail is <stem>.detail.png, else paint/<material>.detail.png, else neutral.
    private ModTint? Part(string stem, string material)
    {
        if (Bytes(stem + MaskSuffix) is not { } mask)
        {
            return null;
        }

        try
        {
            return ModTint.Decode(new[] { material }, mask, Bytes(stem + DetailSuffix) ?? Bytes(PaintFolder + material + DetailSuffix));
        }
        catch (InvalidDataException e)
        {
            Log.Warn("world", $"[paint] {stem}{MaskSuffix}: {e.Message}; skipped");
            return null;
        }
    }

    private byte[]? Bytes(string path) => _files.TryGetValue(path.Replace('\\', '/'), out string? at) ? _read(at) : null;
}
