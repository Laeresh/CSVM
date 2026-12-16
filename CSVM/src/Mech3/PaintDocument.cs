using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CSVM.Mech3;

/// <summary>
/// One plane of a <see cref="PaintJob"/> while it is painted: its layers, the strokes on them, undo, and the
/// finished skins kept up to date. Every change comes back as one area per skin or copy, so a preview uploads
/// only that. Painting a surface gives it its own copy.
/// Layers lie in tiles that exist only where something was painted, and undo holds the tiles a step replaced.
/// ⚠ Not thread-safe. It spreads its own work over the cores and answers when that is done.
/// </summary>
public sealed class PaintDocument
{
    private const int Side = 64;
    private static readonly PaintLayer[] Order = Enum.GetValues<PaintLayer>();

    private readonly int _scale;
    private readonly string _base;
    private readonly bool _blank;
    private readonly Func<string, string, PaintBitmap?> _patterns;
    private readonly long _undoBytes;
    private readonly SortedDictionary<string, Sheet> _skins = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<PaintItem> _items;
    private readonly List<Step> _undo = new();
    private readonly List<Step> _redo = new();
    private Step? _open;

    /// <summary>Opens <paramref name="plane"/> of <paramref name="job"/>, which is not changed.
    /// <paramref name="patterns"/> answers as for <see cref="PaintJobSkins.Skin"/>. Throws an
    /// <see cref="InvalidDataException"/> when a picture does not read, since the next save would lose it, and
    /// when the base pattern does not fit. Undo holds <paramref name="undoBytes"/>, but always the last step.</summary>
    public PaintDocument(PaintJob job, string plane, Func<string, string, PaintBitmap?> patterns, long undoBytes = 256L * 1024 * 1024)
    {
        var part = job.Planes[plane];
        (_scale, _base, _blank, _patterns, _undoBytes) = (job.Scale, part.Base, part.Blank, patterns, undoBytes);
        Colors = job.Colors.Select(c => (byte[])c.Clone()).ToArray();
        _items = part.Items.ToList();
        foreach (var (name, skin) in part.Skins)
        {
            AddSkin(name, skin.Width, skin.Height);
            Load(_skins[name], skin.Layers);
            foreach (var (surface, layers) in skin.Surfaces)
            {
                Load(Find(new PaintTarget(name, surface)), layers);
            }
        }

        foreach (var item in _items)
        {
            foreach (var piece in item.Drawn)
            {
                Find(new PaintTarget(piece.Skin, piece.Surface)).Pieces.Add((item.Layer, AreaOf(piece.Image), Pixels(piece.Image)));
            }
        }
    }

    private delegate void RowCover(int x, int y, Span<byte> into);

    /// <summary>The paint colours <see cref="Pick"/> and <see cref="Fill"/> see the plane in, as
    /// <see cref="PaintJob.Colors"/> holds them. The finished skins do not depend on them.</summary>
    public byte[][] Colors { get; set; }

    public bool CanUndo => _open == null && _undo.Count > 0;

    public bool CanRedo => _open == null && _redo.Count > 0;

    /// <summary>Every open skin, each followed by its surface copies.</summary>
    public IEnumerable<PaintTarget> Targets => _skins.Values.SelectMany(s => s.Copies.Values.Where(c => c.Listed).Prepend(s)).Select(s => s.Target);

    internal long HeldBytes => _undo.Concat(_redo).Sum(s => s.Bytes);

    private Step Open => _open ?? throw new InvalidOperationException("no stroke is open");

    /// <summary>Opens a skin the job has not painted yet. ⚠ The size is the game texture's, never the
    /// <c>.BM</c>'s. The skin joins the job with its first stroke. Nothing happens when it is open at that size.</summary>
    public void AddSkin(string skin, int width, int height)
    {
        int w = width * _scale, h = height * _scale;
        if (_skins.TryGetValue(skin, out var open))
        {
            if ((open.Width, open.Height) != (w, h))
            {
                throw new ArgumentException($"{skin} is open at {open.Width}x{open.Height}");
            }

            return;
        }

        if (_patterns(_base, skin) is not { } source || w < 1 || h < 1 || w % source.Width != 0 || h % source.Height != 0 || Math.Max(w, h) > PaintJobFile.MaxSide)
        {
            throw new InvalidDataException($"{_base} has no {skin} that fits {w}x{h}");
        }

        _skins.Add(skin, new Sheet(new PaintTarget(skin), null, w, h, () => PaintJobSkins.Scaled(source, w / source.Width, h / source.Height, _blank)));
    }

    /// <summary>The finished skin, up to date and never to be changed. Ask again after each change: a copy
    /// nobody painted answers with the skin's own bitmap. ⚠ Its rows run bottom-up, an area's top-down.</summary>
    public PaintBitmap Finished(PaintTarget target) => Find(target).Finished;

    /// <summary>False where a new copy would take the plane past <see cref="PaintJobFile.MaxPlaneTexels"/>, so the
    /// job could not be saved. A stroke there paints nothing.</summary>
    public bool CanPaint(PaintTarget target)
    {
        var sheet = Find(target);
        if (sheet.Skin == null ? sheet.InJob : sheet.Listed)
        {
            return true;
        }

        long more = (long)sheet.Width * sheet.Height * (sheet.Skin is { InJob: false } ? 2 : 1);
        return _skins.Values.Where(s => s.InJob).Sum(s => (long)s.Width * s.Height * (1 + s.Copies.Values.Count(c => c.Listed))) + more <= PaintJobFile.MaxPlaneTexels;
    }

    /// <summary>Starts one undo step. All that is painted until <see cref="End"/>, on any number of skins, is one
    /// stroke. Where it passes twice, the stronger pass counts and nothing adds up.</summary>
    public void Begin(PaintBrush brush)
    {
        if (_open != null || brush.Layer == PaintLayer.Erase)
        {
            throw new InvalidOperationException(_open != null ? "a stroke is open" : "Erase is no layer to paint on");
        }

        _open = new Step(brush);
    }

    /// <summary>Closes the step. One that changed nothing leaves undo and redo as they were.</summary>
    public void End()
    {
        var step = Open;
        _open = null;
        if (step.Tiles.Count == 0)
        {
            return;
        }

        step.Masks.Clear();
        Push(step);
    }

    /// <summary>Drops a surface's own copy, so it shows the shared skin again. It is one undo step. What placed items draw
    /// there stays. Nothing happens without a copy, or while a stroke is open.</summary>
    public IReadOnlyList<PaintChange> Reset(PaintTarget target)
    {
        var copy = Find(target);
        if (_open != null || copy.Skin == null || !copy.Listed)
        {
            return Array.Empty<PaintChange>();
        }

        var step = new Step(new PaintBrush(PaintLayer.Paint));
        foreach (var layer in Order)
        {
            for (int tile = 0; tile < copy.TileCount; tile++)
            {
                if (copy.Get(layer, tile) is { } held)
                {
                    step.Tiles.Add((copy, layer, tile), held);
                    copy.Set(layer, tile, null);
                }
            }
        }

        step.Listed.Add(copy, true);
        copy.Listed = copy.Pieces.Count > 0;
        if (copy.Listed && step.Tiles.Count == 0)
        {
            return Array.Empty<PaintChange>();
        }

        Push(step);
        return Changed(new Dictionary<Sheet, PaintArea> { [copy] = copy.Area });
    }

    /// <summary>Takes the last step back. Does nothing while a stroke is open.</summary>
    public IReadOnlyList<PaintChange> Undo() => Swap(_undo, _redo);

    public IReadOnlyList<PaintChange> Redo() => Swap(_redo, _undo);

    /// <summary>One touch of the brush, centred on a point of the grid. A texel's centre lies at its half.</summary>
    public IReadOnlyList<PaintChange> Dab(PaintTarget target, double x, double y, PaintMask? selection = null) => Line(target, x, y, x, y, selection);

    /// <summary>The brush drawn from one point to the next, without gaps at any speed.</summary>
    public IReadOnlyList<PaintChange> Line(PaintTarget target, double x0, double y0, double x1, double y1, PaintMask? selection = null)
    {
        var brush = Open.Brush;
        double radius = Math.Max(brush.Size, 1) / 2, edge = Math.Max(1, (1 - Math.Clamp(brush.Hardness, 0, 1)) * radius);
        double dx = x1 - x0, dy = y1 - y0, length = (dx * dx) + (dy * dy);
        int left = (int)Math.Floor(Math.Min(x0, x1) - radius - 1), top = (int)Math.Floor(Math.Min(y0, y1) - radius - 1);
        int right = (int)Math.Ceiling(Math.Max(x0, x1) + radius + 1), bottom = (int)Math.Ceiling(Math.Max(y0, y1) + radius + 1);

        // The strongest of endlessly many dabs along the line is the one at the nearest point of it.
        return Put(target, new PaintArea(left, top, right - left, bottom - top), selection, (x, y, into) =>
        {
            double py = y + 0.5 - y0;
            for (int i = 0; i < into.Length; i++)
            {
                double px = x + i + 0.5 - x0;
                double along = length > 0 ? Math.Clamp(((px * dx) + (py * dy)) / length, 0, 1) : 0;
                double ox = px - (along * dx), oy = py - (along * dy);
                double t = Math.Clamp((radius + 0.5 - Math.Sqrt((ox * ox) + (oy * oy))) / edge, 0, 1);
                into[i] = (byte)((t * t * (3 - (2 * t)) * 255) + 0.5);
            }
        });
    }

    /// <summary>Paints each texel as far as <paramref name="cover"/> says: an area projected from the view, or a
    /// polygon's.</summary>
    public IReadOnlyList<PaintChange> Cover(PaintTarget target, PaintMask cover, PaintMask? selection = null) =>
        Put(target, cover.Area, selection, (x, y, into) => cover.Row(x, y)[..into.Length].CopyTo(into));

    /// <summary>Fills the <see cref="Region"/> of a texel. On a plane's UV islands use <see cref="PaintedPlane.Fill"/>, which
    /// takes their margin along.</summary>
    public IReadOnlyList<PaintChange> Fill(PaintTarget target, int x, int y, int tolerance, PaintMask? within = null, PaintMask? selection = null) =>
        Region(target, x, y, tolerance, within, selection) is { } found ? Cover(target, found, selection) : Array.Empty<PaintChange>();

    /// <summary>The connected texels around one whose finished colour differs from its own by at most
    /// <paramref name="tolerance"/> in each channel, or null for a texel outside. They never leave
    /// <paramref name="within"/> nor the selection.</summary>
    public PaintMask? Region(PaintTarget target, int x, int y, int tolerance, PaintMask? within = null, PaintMask? selection = null)
    {
        var sheet = Find(target);
        var bm = sheet.Finished;
        var area = sheet.Area.And(within?.Area ?? sheet.Area).And(selection?.Area ?? sheet.Area);
        if (!area.Has(x, y))
        {
            return null;
        }

        var seed = bm.Tinted(bm.At(x, y), Colors);
        var found = new byte[area.Width * area.Height];
        var todo = new Stack<(int X, int Y)>();
        bool Joins(int px, int py)
        {
            if (!area.Has(px, py) || found[((py - area.Y) * area.Width) + px - area.X] != 0
                || within?.Row(px, py)[0] == 0 || selection?.Row(px, py)[0] == 0)
            {
                return false;
            }

            var c = bm.Tinted(bm.At(px, py), Colors);
            return Math.Abs(c.R - seed.R) <= tolerance && Math.Abs(c.G - seed.G) <= tolerance && Math.Abs(c.B - seed.B) <= tolerance;
        }

        todo.Push((x, y));
        while (todo.TryPop(out var at))
        {
            if (!Joins(at.X, at.Y))
            {
                continue;
            }

            // A whole run of the row at once, then one start for each run it touches above and below.
            int left = at.X, right = at.X + 1;
            while (Joins(left - 1, at.Y))
            {
                left--;
            }

            while (Joins(right, at.Y))
            {
                right++;
            }

            found.AsSpan(((at.Y - area.Y) * area.Width) + left - area.X, right - left).Fill(255);
            for (int row = at.Y - 1; row <= at.Y + 1; row += 2)
            {
                bool before = false;
                for (int px = left; px < right; px++)
                {
                    bool joins = Joins(px, row);
                    if (joins && !before)
                    {
                        todo.Push((px, row));
                    }

                    before = joins;
                }
            }
        }

        return new PaintMask(area, found);
    }

    /// <summary>What lies at a texel, or null outside the skin.</summary>
    public PaintPick? Pick(PaintTarget target, int x, int y)
    {
        var sheet = Find(target);
        if (!sheet.Area.Has(x, y))
        {
            return null;
        }

        var bm = sheet.Finished;
        int at = bm.At(x, y);
        Span<byte> over = bm.HasOverlay ? bm.Overlay.AsSpan(at * 4, 4) : stackalloc byte[4];
        return new PaintPick(
            bm.Tinted(at, Colors),
            (bm.Slot1[at], bm.Slot2[at], bm.Slot3[at]),
            (over[0], over[1], over[2], over[3]),
            (bm.Shading[at * 3], bm.Shading[(at * 3) + 1], bm.Shading[(at * 3) + 2]));
    }

    /// <summary>The plane as the job stores it, for the caller to put into the job before a save. Only layers
    /// changed since the last call are packed again. Items are the ones the plane came with.</summary>
    public PaintJobPlane ToPlane()
    {
        var plane = new PaintJobPlane { Base = _base, Blank = _blank };
        foreach (var (name, sheet) in _skins.Where(s => s.Value.InJob))
        {
            var skin = new PaintJobSkin(sheet.Width / _scale, sheet.Height / _scale);
            Save(sheet, skin.Layers);
            foreach (var (surface, copy) in sheet.Copies.Where(c => c.Value.Listed))
            {
                Save(copy, skin.Surfaces[surface] = new SortedDictionary<PaintLayer, PaintImage>());
            }

            plane.Skins.Add(name, skin);
        }

        plane.Items.AddRange(_items);
        return plane;
    }

    private static PaintArea AreaOf(PaintImage image) => new(image.X, image.Y, image.Width, image.Height);

    private static byte[] Pixels(PaintImage image) =>
        image.Rgba() ?? throw new InvalidDataException($"{image.File}.png does not read");

    private static void Load(Sheet sheet, SortedDictionary<PaintLayer, PaintImage> layers)
    {
        sheet.Listed = true;
        foreach (var (layer, image) in layers)
        {
            byte[] rgba = Pixels(image);
            var area = AreaOf(image);
            foreach (int t in sheet.TilesOn(area))
            {
                var tile = sheet.TileArea(t);
                var part = tile.And(area);
                var into = new byte[Side * Side * 4];
                for (int y = part.Y; y < part.Bottom; y++)
                {
                    rgba.AsSpan((((y - area.Y) * area.Width) + part.X - area.X) * 4, part.Width * 4)
                        .CopyTo(into.AsSpan((((y - tile.Y) * Side) + part.X - tile.X) * 4));
                }

                sheet.Set(layer, t, into.AsSpan().ContainsAnyExcept((byte)0) ? into : null);
            }

            sheet.Pictures[(int)layer] = image;
        }
    }

    private static void Save(Sheet sheet, SortedDictionary<PaintLayer, PaintImage> into)
    {
        foreach (var layer in Order)
        {
            if (sheet.Pictures[(int)layer] == null && sheet.Has(layer))
            {
                var rgba = new byte[sheet.Width * sheet.Height * 4];
                foreach (int t in sheet.TilesOn(sheet.Area))
                {
                    if (sheet.Get(layer, t) is { } tile)
                    {
                        var part = sheet.TileArea(t).And(sheet.Area);
                        for (int y = 0; y < part.Height; y++)
                        {
                            tile.AsSpan(y * Side * 4, part.Width * 4).CopyTo(rgba.AsSpan((((part.Y + y) * sheet.Width) + part.X) * 4));
                        }
                    }
                }

                sheet.Pictures[(int)layer] = PaintImage.Edited(sheet.Width, sheet.Height, rgba);
            }

            if (sheet.Pictures[(int)layer] is { } image)
            {
                into[layer] = image;
            }
        }
    }

    // Lifts the stroke's amounts of one tile to the new ones where those are higher.
    private static bool Raise(byte[]?[] masks, int tile, PaintArea part, PaintBrush brush, PaintMask? selection, RowCover cover)
    {
        int strength = (int)((Math.Clamp(brush.Strength, 0, 1) * 255) + 0.5);
        var mask = masks[tile] ??= new byte[Side * Side];
        Span<byte> row = stackalloc byte[Side];
        row = row[..part.Width];
        bool rose = false;
        for (int y = part.Y; y < part.Bottom; y++)
        {
            cover(part.X, y, row);
            var chosen = selection == null ? default : selection.Row(part.X, y);
            var held = mask.AsSpan(((y % Side) * Side) + (part.X % Side), part.Width);
            for (int x = 0; x < row.Length; x++)
            {
                int amount = PlanePainter.Div255(row[x] * strength);
                if (selection != null)
                {
                    amount = PlanePainter.Div255(amount * chosen[x]);
                }

                if (amount > held[x])
                {
                    held[x] = (byte)amount;
                    rose = true;
                }
            }
        }

        return rose;
    }

    // ⚠ Always from the tile as it was before the stroke. Painting on the current one would add up where
    // the stroke passes twice. A brush whose value differs from texel to texel would set put here.
    private static bool Paint(Step step, Sheet sheet, int tile, PaintArea part, byte[] mask, PaintBitmap below)
    {
        var brush = step.Brush;
        var (was, now) = step.Take(sheet, brush.Layer, tile);
        bool clears = brush.Erases && brush.Layer == PaintLayer.Paint && below.HasOverlay;
        var (wasGone, gone) = clears ? step.Take(sheet, PaintLayer.Erase, tile) : default;
        Span<byte> put = stackalloc byte[] { brush.R, brush.G, brush.B, 0 };
        for (int y = part.Y; y < part.Bottom; y++)
        {
            for (int x = part.X; x < part.Right; x++)
            {
                int at = ((y % Side) * Side) + (x % Side), amount = mask[at];
                if (amount == 0)
                {
                    continue;
                }

                var texel = now.AsSpan(at * 4, 4);
                if (was == null)
                {
                    texel.Clear();
                }
                else
                {
                    was.AsSpan(at * 4, 4).CopyTo(texel);
                }

                if (!brush.Erases)
                {
                    put[3] = (byte)amount;
                    PaintJobSkins.PaintOver(texel, put);
                    continue;
                }

                int held = texel[3], left = PlanePainter.Div255(held * (255 - amount));
                texel[3] = (byte)left;
                if (left == 0)
                {
                    texel.Clear();
                }

                if (clears && below.Overlay![(below.At(x, y) * 4) + 3] != 0)
                {
                    // Thinner paint would bring back the artwork it hid, so that goes too. The finished
                    // artwork keeps its colour and loses the eraser's share.
                    int kept = 255 - (wasGone == null ? 0 : wasGone[(at * 4) + 3]), whole = 255 * (255 - left);
                    gone![(at * 4) + 3] = (byte)(255 - Math.Min(kept, (((255 - amount) * (255 - held) * kept) + (whole / 2)) / whole));
                }
            }
        }

        return step.Keep(sheet, brush.Layer, tile, was, now) | (clears && step.Keep(sheet, PaintLayer.Erase, tile, wasGone, gone!));
    }

    // Paint on the shared skin has to show on a surface whose own paint would hide it. There that paint turns to the brush's
    // colour, or goes as far as the eraser takes it. Where the copy has none, the skin shows through.
    private static bool Echo(Step step, Sheet copy, int tile, PaintArea part, byte[] mask)
    {
        var brush = step.Brush;
        var (was, now) = step.Take(copy, brush.Layer, tile);
        byte[]? gone = brush is { Layer: PaintLayer.Paint, Erases: false } ? copy.Get(PaintLayer.Erase, tile) : null;
        if (was == null && gone == null)
        {
            return false;
        }

        Span<byte> put = stackalloc byte[] { brush.R, brush.G, brush.B, 0 };
        for (int y = part.Y; y < part.Bottom; y++)
        {
            for (int x = part.X; x < part.Right; x++)
            {
                int at = ((y % Side) * Side) + (x % Side), amount = mask[at];
                if (amount == 0)
                {
                    continue;
                }

                var texel = now.AsSpan(at * 4, 4);
                texel.Clear();
                was?.AsSpan(at * 4, 4).CopyTo(texel);
                if (brush.Erases)
                {
                    texel[3] = (byte)PlanePainter.Div255(texel[3] * (255 - amount));
                    if (texel[3] == 0)
                    {
                        texel.Clear();
                    }

                    continue;
                }

                for (int c = 0; c < 3 && texel[3] != 0; c++)
                {
                    texel[c] = (byte)PlanePainter.Div255((texel[c] * (255 - amount)) + (put[c] * amount));
                }

                // The copy's eraser thins the skin's paint too, so the share it takes goes on top.
                int lost = gone == null ? 0 : PlanePainter.Div255(amount * gone[(at * 4) + 3]);
                if (lost > 0)
                {
                    put[3] = (byte)(lost * 255 / (255 - amount + lost));
                    PaintJobSkins.PaintOver(texel, put);
                }
            }
        }

        return step.Keep(copy, brush.Layer, tile, was, now);
    }

    // A skin shows through its copies, so they follow it, and after it.
    private static List<PaintChange> Changed(Dictionary<Sheet, PaintArea> areas)
    {
        foreach (var (skin, area) in areas.Where(a => a.Key.Skin == null).ToArray())
        {
            skin.Compose(area);
            foreach (var copy in skin.Copies.Values.Where(c => c.Listed))
            {
                areas[copy] = areas.GetValueOrDefault(copy).With(area);
            }
        }

        foreach (var (copy, area) in areas.Where(a => a.Key.Skin != null))
        {
            copy.Compose(area);
        }

        return areas.OrderBy(a => a.Key.Skin != null).Select(a => new PaintChange(a.Key.Target, a.Value)).ToList();
    }

    private Sheet Find(PaintTarget target)
    {
        var skin = _skins.GetValueOrDefault(target.Skin) ?? throw new ArgumentException($"{target.Skin} is not open");
        if (target.Surface is not { } surface)
        {
            return skin;
        }

        if (!skin.Copies.TryGetValue(surface, out var copy))
        {
            copy = new Sheet(new PaintTarget(skin.Target.Skin, surface), skin, skin.Width, skin.Height, null);
            skin.Copies.Add(surface, copy);
        }

        return copy;
    }

    // Every tool ends here. cover fills a row of amounts from a texel on, before strength and selection.
    private IReadOnlyList<PaintChange> Put(PaintTarget target, PaintArea area, PaintMask? selection, RowCover cover)
    {
        var step = Open;
        var sheet = Find(target);
        area = area.And(sheet.Area).And(selection?.Area ?? sheet.Area);
        if (area.IsEmpty || !CanPaint(target))
        {
            return Array.Empty<PaintChange>();
        }

        if (!step.Masks.TryGetValue(sheet, out var masks))
        {
            step.Masks.Add(sheet, masks = new byte[]?[sheet.TileCount]);
        }

        var below = sheet.Below;
        var copies = sheet.Copies.Values.Where(c => c.Listed && !step.Masks.ContainsKey(c)).ToArray();
        int[] tiles = sheet.TilesOn(area);
        var changed = new bool[tiles.Length];
        Parallel.For(0, tiles.Length, i =>
        {
            var part = sheet.TileArea(tiles[i]).And(area);
            if (Raise(masks, tiles[i], part, step.Brush, selection, cover))
            {
                changed[i] = Paint(step, sheet, tiles[i], part, masks[tiles[i]]!, below);
                foreach (var copy in copies)
                {
                    changed[i] |= Echo(step, copy, tiles[i], part, masks[tiles[i]]!);
                }
            }
        });

        var touched = tiles.Where((_, i) => changed[i]).Aggregate(default(PaintArea), (a, t) => a.With(sheet.TileArea(t).And(area)));
        if (touched.IsEmpty)
        {
            return Array.Empty<PaintChange>();
        }

        if (!sheet.Listed && sheet.Skin != null)
        {
            touched = sheet.Area;
        }

        step.Listed.TryAdd(sheet, sheet.Listed);
        sheet.Listed = true;
        return Changed(new Dictionary<Sheet, PaintArea> { [sheet] = touched });
    }

    private void Push(Step step)
    {
        _redo.Clear();
        _undo.Add(step);
        long held = HeldBytes;
        int drop = 0;
        while (held > _undoBytes && drop < _undo.Count - 1)
        {
            held -= _undo[drop++].Bytes;
        }

        _undo.RemoveRange(0, drop);
    }

    private IReadOnlyList<PaintChange> Swap(List<Step> from, List<Step> to)
    {
        if (_open != null || from.Count == 0)
        {
            return Array.Empty<PaintChange>();
        }

        var step = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(step);
        var areas = new Dictionary<Sheet, PaintArea>();
        foreach (var (key, held) in step.Tiles.ToArray())
        {
            var (sheet, layer, tile) = key;
            step.Tiles[key] = sheet.Get(layer, tile);
            sheet.Set(layer, tile, held);
            areas[sheet] = areas.GetValueOrDefault(sheet).With(sheet.TileArea(tile).And(sheet.Area));
        }

        foreach (var (sheet, listed) in step.Listed.ToArray())
        {
            areas[sheet] = sheet.Listed != listed && sheet.Skin != null ? sheet.Area : areas.GetValueOrDefault(sheet);
            step.Listed[sheet] = sheet.Listed;
            sheet.Listed = listed;
        }

        return Changed(areas);
    }

    // A skin or one surface's copy: its tiles by layer, and the finished bitmap once somebody asked for it.
    private sealed class Sheet(PaintTarget target, Sheet? skin, int width, int height, Func<PaintBitmap>? scaled)
    {
        private readonly byte[]?[]?[] _layers = new byte[]?[]?[Order.Length];
        private readonly int _across = (width + Side - 1) / Side;
        private PaintBitmap? _base;
        private PaintBitmap? _own;

        public PaintTarget Target { get; } = target;

        public Sheet? Skin { get; } = skin;

        public int Width { get; } = width;

        public int Height { get; } = height;

        public PaintArea Area => new(0, 0, Width, Height);

        public int TileCount => _across * ((Height + Side - 1) / Side);

        public SortedDictionary<string, Sheet> Copies { get; } = new(StringComparer.Ordinal);

        // What the items draw here, in the items' order.
        public List<(PaintLayer Layer, PaintArea Area, byte[] Rgba)> Pieces { get; } = new();

        // Each layer as the job stores it, null once it has changed.
        public PaintImage?[] Pictures { get; } = new PaintImage?[Order.Length];

        // The job names it, painted or not.
        public bool Listed { get; set; }

        public bool InJob => Listed || Copies.Values.Any(c => c.Listed);

        public PaintBitmap Below => Skin?.Finished ?? (_base ??= scaled!());

        public PaintBitmap Finished
        {
            get
            {
                if (_own == null && !IsBare)
                {
                    Build(Area);
                }

                return _own ?? Below;
            }
        }

        private bool IsBare => Pieces.Count == 0 && !Order.Any(Has);

        public bool Has(PaintLayer layer) => _layers[(int)layer] is { } tiles && Array.Exists(tiles, t => t != null);

        public byte[]? Get(PaintLayer layer, int tile) => _layers[(int)layer]?[tile];

        public void Set(PaintLayer layer, int tile, byte[]? rgba)
        {
            Pictures[(int)layer] = null;
            if (rgba != null || _layers[(int)layer] != null)
            {
                (_layers[(int)layer] ??= new byte[]?[TileCount])[tile] = rgba;
            }
        }

        public PaintArea TileArea(int tile) => new(tile % _across * Side, tile / _across * Side, Side, Side);

        public int[] TilesOn(PaintArea area) =>
            Enumerable.Range(area.Y / Side, ((area.Bottom - 1) / Side) - (area.Y / Side) + 1)
                .SelectMany(y => Enumerable.Range((y * _across) + (area.X / Side), ((area.Right - 1) / Side) - (area.X / Side) + 1)).ToArray();

        // Brings an existing bitmap up to date. One nobody asked for is built when somebody does.
        public void Compose(PaintArea area)
        {
            if (IsBare)
            {
                _own = null;
            }
            else if (_own != null)
            {
                Build(area);
            }
        }

        private static bool HasArtwork(PaintBitmap bm, PaintArea area)
        {
            for (int y = area.Y; y < area.Bottom; y++)
            {
                if (bm.Overlay.AsSpan(bm.At(area.X, y) * 4, area.Width * 4).ContainsAnyExcept((byte)0))
                {
                    return true;
                }
            }

            return false;
        }

        private void Build(PaintArea area)
        {
            var below = Below;
            int texels = Width * Height;
            var own = _own ??= new PaintBitmap
            {
                Width = Width,
                Height = Height,
                Shading = new byte[texels * 3],
                Slot1 = new byte[texels],
                Slot2 = new byte[texels],
                Slot3 = new byte[texels],
            };
            if (below.Overlay != null || Has(PaintLayer.Paint) || Has(PaintLayer.Erase) || Pieces.Any(p => p.Layer == PaintLayer.Paint))
            {
                own.Overlay ??= new byte[texels * 4];
            }

            int[] tiles = TilesOn(area);
            Parallel.For(0, tiles.Length, i =>
            {
                var tile = TileArea(tiles[i]);
                var part = tile.And(area);
                for (int y = part.Y; y < part.Bottom; y++)
                {
                    int at = own.At(part.X, y);
                    below.Shading.AsSpan(at * 3, part.Width * 3).CopyTo(own.Shading.AsSpan(at * 3));
                    below.Slot1.AsSpan(at, part.Width).CopyTo(own.Slot1.AsSpan(at));
                    below.Slot2.AsSpan(at, part.Width).CopyTo(own.Slot2.AsSpan(at));
                    below.Slot3.AsSpan(at, part.Width).CopyTo(own.Slot3.AsSpan(at));
                    if (below.Overlay != null)
                    {
                        below.Overlay.AsSpan(at * 4, part.Width * 4).CopyTo(own.Overlay.AsSpan(at * 4));
                    }
                    else if (own.Overlay != null)
                    {
                        own.Overlay.AsSpan(at * 4, part.Width * 4).Clear();
                    }
                }

                foreach (var layer in Order)
                {
                    if (Get(layer, tiles[i]) is { } rgba)
                    {
                        PaintJobSkins.Lay(own, layer, rgba, tile, part);
                    }
                }

                foreach (var (layer, at, rgba) in Pieces)
                {
                    PaintJobSkins.Lay(own, layer, rgba, at, part);
                }
            });

            own.HasOverlay = own.Overlay != null && (HasArtwork(own, area) || (own.HasOverlay && HasArtwork(own, Area)));
        }
    }

    // One undo step. Tiles holds what the step replaced, or after an undo what it had put there.
    private sealed class Step(PaintBrush brush)
    {
        public PaintBrush Brush { get; } = brush;

        public Dictionary<(Sheet Sheet, PaintLayer Layer, int Tile), byte[]?> Tiles { get; } = new();

        public Dictionary<Sheet, bool> Listed { get; } = new();

        // How far the open stroke covers each texel so far, by tile.
        public Dictionary<Sheet, byte[]?[]> Masks { get; } = new();

        // 64 stands for the entry itself, so a history of empty tiles ends too.
        public long Bytes => Tiles.Values.Sum(t => 64L + (t?.Length ?? 0));

        // The tile before the stroke, and the one to paint on.
        public (byte[]? Was, byte[] Now) Take(Sheet sheet, PaintLayer layer, int tile)
        {
            lock (Tiles)
            {
                byte[]? now = sheet.Get(layer, tile);
                return Tiles.TryGetValue((sheet, layer, tile), out byte[]? was)
                    ? (was, now!)
                    : (now, (byte[]?)now?.Clone() ?? new byte[Side * Side * 4]);
            }
        }

        // Puts a painted tile in its place, unless it is still the one it was.
        public bool Keep(Sheet sheet, PaintLayer layer, int tile, byte[]? was, byte[] now)
        {
            if (ReferenceEquals(sheet.Get(layer, tile), now))
            {
                sheet.Pictures[(int)layer] = null;
                return true;
            }

            if (was == null ? !now.AsSpan().ContainsAnyExcept((byte)0) : now.AsSpan().SequenceEqual(was))
            {
                return false;
            }

            lock (Tiles)
            {
                Tiles.Add((sheet, layer, tile), was);
                sheet.Set(layer, tile, now);
            }

            return true;
        }
    }
}
