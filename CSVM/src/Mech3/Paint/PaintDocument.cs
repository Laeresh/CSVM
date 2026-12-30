using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace CSVM.Mech3.Paint;

/// <summary>
/// One plane of a <see cref="PaintJob"/> while it is painted: its layers and strokes, its placed items, undo, and
/// the finished skins kept up to date. Every change comes back as one area per skin or copy, so a preview uploads
/// only that. Painting a surface gives it its own copy, and so does an item there.
/// Layers lie in tiles that exist only where something was painted, and undo holds the tiles a step replaced.
/// ⚠ Not thread-safe. It spreads its own work over the cores and answers when that is done.
/// </summary>
public sealed class PaintDocument
{
    /// <summary>The most items a plane takes, so that <c>job.json</c> stays inside its own limit.</summary>
    public const int MostItems = 50;

    /// <summary>The side of the least area <see cref="Tone"/> takes a mean of, in texels of the game's own size.</summary>
    public const int LeastTone = 8;

    private const int Side = 64;
    private static readonly PaintLayer[] Order = Enum.GetValues<PaintLayer>();

    private readonly int _scale;
    private readonly Dictionary<string, int> _ownScales = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _base;
    private readonly bool _blank;
    private readonly Func<string, string, PaintBitmap?> _patterns;
    private readonly long _undoBytes;
    private readonly SortedDictionary<string, Sheet> _skins = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Step> _undo = new();
    private readonly List<Step> _redo = new();
    private readonly ConditionalWeakTable<PaintImage, byte[]> _pixels = new();
    private IReadOnlyList<PaintItem> _items;
    private PaintItem? _hidden;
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
            if (skin.Scale is { } own)
            {
                _ownScales[name] = own;
            }

            AddSkin(name, skin.Width, skin.Height);
            Load(_skins[name], skin.Layers);
            foreach (var (surface, layers) in skin.Surfaces)
            {
                Load(Find(new PaintTarget(name, surface)), layers);
            }
        }

        Relay();
    }

    private delegate void RowCover(int x, int y, Span<byte> into);

    /// <summary>The paint colours <see cref="Pick"/> and <see cref="Fill"/> see the plane in, as
    /// <see cref="PaintJob.Colors"/> holds them. The finished skins do not depend on them.</summary>
    public byte[][] Colors { get; set; }

    public bool CanUndo => _open == null && _undo.Count > 0;

    public bool CanRedo => _open == null && _redo.Count > 0;

    /// <summary>Every open skin, each followed by its surface copies.</summary>
    public IEnumerable<PaintTarget> Targets => _skins.Values.SelectMany(s => s.Copies.Values.Where(c => c.Listed).Prepend(s)).Select(s => s.Target);

    /// <summary>The placed items, bottom first. An item is never changed, only replaced.</summary>
    public IReadOnlyList<PaintItem> Items => _items;

    internal long HeldBytes => _undo.Concat(_redo).Sum(s => s.Bytes);

    /// <summary>Gets the texels of the finished skins a save lists, copies included, as the file's limit counts them.</summary>
    internal long FinishedTexels => _skins.Where(s => s.Value.InJob || _ownScales.ContainsKey(s.Key))
        .Sum(s => (long)s.Value.Width * s.Value.Height * (1 + s.Value.Copies.Values.Count(c => c.Listed)));

    // The texels of all pictures the job holds for the plane.
    private long Stored => _skins.Values.SelectMany(s => s.Copies.Values.Prepend(s)).Sum(s => s.Stored())
        + _items.SelectMany(i => i.Drawn.Select(d => d.Image).Append(i.Image)).OfType<PaintImage>().Sum(i => (long)i.Width * i.Height);

    private Step Open => _open ?? throw new InvalidOperationException("no stroke is open");

    /// <summary>Opens a skin the job has not painted yet. ⚠ The size is the game texture's, never the
    /// <c>.BM</c>'s. The skin joins the job with its first stroke. Nothing happens when it is open at that size.</summary>
    public void AddSkin(string skin, int width, int height)
    {
        int w = width * ScaleOf(skin), h = height * ScaleOf(skin);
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

    /// <summary>The painted texels along each side of one original texel on <paramref name="skin"/>.</summary>
    public int ScaleOf(string skin) => _ownScales.TryGetValue(skin, out int own) ? own : _scale;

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
        return FinishedTexels + more <= PaintJobFile.MaxPlaneTexels;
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

    /// <summary>Gives the open stroke the mean shading around a texel as its one value, over a square of at least
    /// <see cref="LeastTone"/> texels a side. ⚠ Never per texel nor over a smaller square: a job would then hold a blurred
    /// copy of the original.</summary>
    /// <param name="within">The texels that count, or null for all. It counts for nothing where it leaves under a quarter.</param>
    public void Tone(PaintTarget target, int x, int y, double radius, PaintMask? within = null)
    {
        var sheet = Find(target);
        int side = 2 * (int)Math.Max(Math.Min(radius, PaintJobFile.MaxSide), LeastTone * ScaleOf(target.Skin) / 2.0);
        int wide = Math.Min(side, sheet.Width), high = Math.Min(side, sheet.Height);
        var whole = new PaintArea(Math.Clamp(x - (side / 2), 0, sheet.Width - wide), Math.Clamp(y - (side / 2), 0, sheet.Height - high), wide, high);
        var area = whole.And(within?.Area ?? whole);
        var bm = sheet.Finished;
        long r = 0, g = 0, b = 0, count = 0;
        for (int py = area.Y; py < area.Bottom; py++)
        {
            for (int px = area.X; px < area.Right; px++)
            {
                if (within?.Row(px, py)[0] == 0)
                {
                    continue;
                }

                int at = bm.At(px, py) * 3;
                (r, g, b, count) = (r + bm.Shading[at], g + bm.Shading[at + 1], b + bm.Shading[at + 2], count + 1);
            }
        }

        if (within != null && count * 4 < (long)wide * high)
        {
            Tone(target, x, y, radius);
            return;
        }

        Open.Brush = Open.Brush with { R = (byte)(r / count), G = (byte)(g / count), B = (byte)(b / count) };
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

    /// <summary>The item <paramref name="placing"/> makes of the texels it covers, for <see cref="Place"/>. On a skin with
    /// surface copies it draws on those too, as far as their own paint would hide it. It has no pieces where it covers
    /// nothing.</summary>
    public PaintItem Made(PaintPlacing placing, IReadOnlyDictionary<PaintTarget, PaintMask> cover)
    {
        int strength = ((Math.Clamp(placing.Strength, 0, 100) * 255) + 50) / 100;
        var pieces = new List<PaintPiece>();

        // A text and a stencil have a picture too, of which only the alpha counts.
        bool own = placing.OwnColours;
        foreach (var (target, mask) in cover.OrderBy(c => c.Key.Skin, StringComparer.Ordinal).ThenBy(c => c.Key.Surface, StringComparer.Ordinal))
        {
            var sheet = Find(target);
            var area = mask.Area.And(sheet.Area);
            if (area.IsEmpty)
            {
                continue;
            }

            var rgba = new byte[area.Width * area.Height * 4];
            for (int to = 0; to < rgba.Length; to += 4)
            {
                int i = ((area.Y + (to / 4 / area.Width) - mask.Area.Y) * mask.Area.Width) + area.X + (to / 4 % area.Width) - mask.Area.X;
                var (r, g, b) = own && mask.Colours is { } rgb ? (rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2]) : placing.Ink;
                (rgba[to], rgba[to + 1], rgba[to + 2], rgba[to + 3]) = (r, g, b, (byte)PlanePainter.Div255(mask.Amounts[i] * strength));
            }

            Add(target, rgba);

            // shortcut: other items on the copy do not count, nor does paint it gets later. Work it out in Compose if painters miss it.
            foreach (var copy in sheet.Copies.Values.Where(c => c.Listed && !cover.ContainsKey(c.Target) && (c.Has(placing.Layer) || (placing.Layer == PaintLayer.Paint && c.Has(PaintLayer.Erase)))))
            {
                Add(copy.Target, Hidden(copy, placing.Layer, area, rgba));
            }

            void Add(PaintTarget on, byte[] texels)
            {
                if (PaintImage.Drawn(area, texels) is { } image)
                {
                    pieces.Add(new PaintPiece(on.Skin, on.Surface, image));
                }
            }
        }

        return placing.Write(pieces);
    }

    /// <summary>Whether <paramref name="items"/> adds one past <see cref="MostItems"/>, which <see cref="Place"/> refuses.</summary>
    public bool IsCrowdedBy(IReadOnlyList<PaintItem> items) => items.Count > MostItems && items.Count > _items.Count;

    /// <summary>Takes <paramref name="items"/> for the plane's items, bottom first: one undo step for placing, changing,
    /// reordering and deleting. Answers null where the job would grow past what a file may hold, and then nothing
    /// changes. Nothing happens while a stroke is open.</summary>
    public IReadOnlyList<PaintChange>? Place(IReadOnlyList<PaintItem> items)
    {
        if (_open != null || _items.SequenceEqual(items))
        {
            return Relaid();
        }

        if (IsCrowdedBy(items))
        {
            return null;
        }

        var hidden = _hidden;
        long before = Stored;
        var step = new Step(new PaintBrush(PaintLayer.Paint));
        var areas = Exchange(step, items.ToArray());
        if (Stored > before && (Stored > PaintJobFile.MaxPlaneTexels || FinishedTexels > PaintJobFile.MaxPlaneTexels))
        {
            Apply(step);
            _hidden = hidden;
            Relay();
            return null;
        }

        Push(step);
        return Changed(areas);
    }

    /// <summary>Shows the skins without one of the items, or whole again with null, while that one is moved. The job keeps it,
    /// and any step ends this.</summary>
    public IReadOnlyList<PaintChange> Hide(PaintItem? item)
    {
        _hidden = item;
        return Changed(Relay());
    }

    /// <summary>Turns an item into brushed texels of its layer, as one undo step that changes no finished texel. Items of the
    /// layer that it lies on go with it, since they would come to lie above it otherwise.</summary>
    public IReadOnlyList<PaintChange> Flatten(PaintItem item)
    {
        int top = _items.ToList().IndexOf(item);
        if (_open != null || top < 0)
        {
            return Array.Empty<PaintChange>();
        }

        _hidden = null;
        Relay();
        var flat = new List<PaintItem> { item };
        for (int i = top - 1; i >= 0; i--)
        {
            if (_items[i].Layer == item.Layer && flat.Any(f => Meet(f, _items[i])))
            {
                flat.Insert(0, _items[i]);
            }
        }

        var step = new Step(new PaintBrush(item.Layer));
        foreach (var on in flat.SelectMany(f => f.Drawn).GroupBy(d => Find(new PaintTarget(d.Skin, d.Surface))).ToArray())
        {
            var pieces = on.Select(d => (Area: AreaOf(d.Image), Rgba: Pixels(d.Image))).ToArray();
            var below = on.Key.Below;
            var area = pieces.Aggregate(default(PaintArea), (a, p) => a.With(p.Area)).And(on.Key.Area);
            if (!area.IsEmpty)
            {
                Parallel.ForEach(on.Key.TilesOn(area), tile => Settle(step, on.Key, tile, pieces, below));
            }
        }

        var areas = Exchange(step, _items.Except(flat).ToArray());
        Push(step);
        return Changed(areas);
    }

    /// <summary>Drops a surface's own copy, so it shows the shared skin again: its paint, and what placed items draw on it. An
    /// item that draws nowhere else goes. It is one undo step. Nothing happens without a copy, or while a stroke is
    /// open.</summary>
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

        bool Here(PaintPiece piece) => piece.Surface == target.Surface && string.Equals(piece.Skin, target.Skin, StringComparison.OrdinalIgnoreCase);
        var left = _items.Select(i => i.Drawn.Exists(Here) ? i.With(i.Drawn.Where(d => !Here(d))) : i).Where(i => i.Drawn.Count > 0 || _items.Contains(i));
        var areas = Exchange(step, left.ToArray());
        step.Listed.TryAdd(copy, true);
        copy.Listed = false;
        Push(step);
        areas[copy] = copy.Area;
        return Changed(areas);
    }

    /// <summary>A copy of the skin as its brushed layers leave it, without what placed items draw on it. Nothing changes it
    /// afterwards, so any thread may read it.</summary>
    public PaintBitmap Brushed(PaintTarget target) => Find(target).Brushed();

    /// <summary>Takes the texels of a layer that another program touched, as one undo step. Items stay above them. Answers null
    /// where the plane has no room for a new copy. Nothing happens while a stroke is open.
    /// ⚠ The texels are finished ones, so <see cref="PaintCoat"/> works out what the painter added to the original.</summary>
    /// <param name="rgba">The whole layer as <see cref="PaintExport"/> writes it</param>
    /// <param name="touched">Not 0 for each texel to take</param>
    public IReadOnlyList<PaintChange>? Bring(PaintTarget target, PaintLayer layer, byte[] rgba, byte[] touched)
    {
        if (_open != null)
        {
            return Array.Empty<PaintChange>();
        }

        if (!CanPaint(target))
        {
            return null;
        }

        var sheet = Find(target);
        var below = sheet.Below;
        var copies = sheet.Copies.Values.Where(c => c.Listed).ToArray();
        var brush = new PaintBrush(layer);
        var step = new Step(brush);
        Parallel.ForEach(sheet.TilesOn(sheet.Area), tile =>
        {
            var part = sheet.TileArea(tile).And(sheet.Area);
            if (!Enumerable.Range(part.Y, part.Height).Any(y => touched.AsSpan((y * sheet.Width) + part.X, part.Width).ContainsAnyExcept((byte)0)))
            {
                return;
            }

            var (mask, rubbed) = Bring(step, sheet, tile, part, below, rgba, touched);

            // Paint on the shared skin shows in every place, as a stroke's does.
            foreach (var copy in copies)
            {
                Echo(step, brush, copy, tile, part, mask);
                Echo(step, brush with { Erases = true }, copy, tile, part, rubbed);
            }
        });
        if (step.Tiles.Count == 0)
        {
            return Array.Empty<PaintChange>();
        }

        var areas = new Dictionary<Sheet, PaintArea>();
        foreach (var (on, _, tile) in step.Tiles.Keys)
        {
            areas[on] = areas.GetValueOrDefault(on).With(on.TileArea(tile).And(on.Area));
        }

        if (!sheet.Listed)
        {
            step.Listed.Add(sheet, false);
            sheet.Listed = true;
            areas[sheet] = sheet.Skin != null ? sheet.Area : areas[sheet];
        }

        Push(step);
        return Changed(areas);
    }

    /// <summary>Takes the last step back. Does nothing while a stroke is open.</summary>
    public IReadOnlyList<PaintChange> Undo() => Swap(_undo, _redo);

    /// <summary>Ends the undo history, so no step before this point comes back.</summary>
    public void Forget()
    {
        _undo.Clear();
        _redo.Clear();
    }

    public IReadOnlyList<PaintChange> Redo() => Swap(_redo, _undo);

    /// <summary>One touch of the brush, centred on a point of the grid. A texel's centre lies at its half.</summary>
    public IReadOnlyList<PaintChange> Dab(PaintTarget target, double x, double y, PaintMask? selection = null) => Line(target, x, y, x, y, selection);

    /// <summary>The brush drawn from one point to the next, without gaps at any speed.</summary>
    public IReadOnlyList<PaintChange> Line(PaintTarget target, double x0, double y0, double x1, double y1, PaintMask? selection = null)
    {
        var brush = Open.Brush;
        double radius = Math.Max(brush.Size, 1) / 2, edge = PaintShapes.Soft(radius, brush.Hardness);
        return Put(target, PaintShapes.Around(x0, y0, x1, y1, radius), selection, (x, y, into) => PaintShapes.Along(x, y, x0, y0, x1 - x0, y1 - y0, radius, edge, into));
    }

    /// <summary>Paints each texel as far as <paramref name="cover"/> says: an area projected from the view, or a
    /// polygon's. Its colours, where it has some, take the place of the brush's. Within one stroke all masks have them, or
    /// none.</summary>
    public IReadOnlyList<PaintChange> Cover(PaintTarget target, PaintMask cover, PaintMask? selection = null) =>
        Put(target, cover.Area, selection, (x, y, into) => cover.Row(x, y)[..into.Length].CopyTo(into), cover.Colours == null ? null : cover);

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
    /// changed since the last call are packed again.</summary>
    public PaintJobPlane ToPlane()
    {
        var plane = new PaintJobPlane { Base = _base, Blank = _blank };
        foreach (var (name, sheet) in _skins.Where(s => s.Value.InJob || _ownScales.ContainsKey(s.Key)))
        {
            var skin = new PaintJobSkin(sheet.Width / ScaleOf(name), sheet.Height / ScaleOf(name)) { Scale = _ownScales.TryGetValue(name, out int own) ? own : null };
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

    private static byte[] Read(PaintImage image) =>
        image.Rgba() ?? throw new InvalidDataException($"{image.File}.png does not read");

    // The share of what an item puts on a skin that a copy's own paint of that layer would hide there.
    // It is exact where that paint is whole or absent.
    private static byte[] Hidden(Sheet copy, PaintLayer layer, PaintArea area, byte[] rgba)
    {
        var part = (byte[])rgba.Clone();
        for (int y = area.Y; y < area.Bottom; y++)
        {
            for (int x = area.X; x < area.Right; x++)
            {
                int at = ((((y - area.Y) * area.Width) + x - area.X) * 4) + 3;
                if (part[at] == 0)
                {
                    continue;
                }

                int shown = 255 - copy.Alpha(layer, x, y);
                if (layer == PaintLayer.Paint)
                {
                    shown = PlanePainter.Div255(shown * (255 - copy.Alpha(PaintLayer.Erase, x, y)));
                }

                part[at] = (byte)PlanePainter.Div255(part[at] * (255 - shown));
            }
        }

        return part;
    }

    // Puts what some items draw on a tile into the sheet's own layer.
    private static void Settle(Step step, Sheet sheet, int tile, (PaintArea Area, byte[] Rgba)[] pieces, PaintBitmap below)
    {
        var layer = step.Brush.Layer;
        var (was, now) = step.Take(sheet, layer, tile);
        bool paint = layer == PaintLayer.Paint;
        var (wasGone, gone) = paint ? step.Take(sheet, PaintLayer.Erase, tile) : default;
        var area = sheet.TileArea(tile);
        var part = area.And(sheet.Area);
        Span<byte> under = stackalloc byte[4], goal = stackalloc byte[4], whole = stackalloc byte[4];
        for (int y = part.Y; y < part.Bottom; y++)
        {
            for (int x = part.X; x < part.Right; x++)
            {
                int at = (((y - area.Y) * Side) + x - area.X) * 4, i = below.At(x, y);
                var texel = now.AsSpan(at, 4);
                under.Clear();
                switch (layer)
                {
                    case PaintLayer.Zones:
                        (under[0], under[1], under[2]) = (below.Slot1[i], below.Slot2[i], below.Slot3[i]);
                        break;
                    case PaintLayer.Shading:
                        below.Shading.AsSpan(i * 3, 3).CopyTo(under);
                        break;
                    default:
                        below.Overlay?.AsSpan(i * 4, 4).CopyTo(under);
                        break;
                }

                byte artwork = under[3];
                int erased = paint ? gone![at + 3] : 0;
                under[3] = (byte)PlanePainter.Div255(artwork * (255 - erased));
                under.CopyTo(goal);
                texel.CopyTo(whole);
                bool covered = false;
                if (texel[3] != 0)
                {
                    Put(goal, texel, paint);
                }

                foreach (var (on, rgba) in pieces)
                {
                    if (!on.Has(x, y))
                    {
                        continue;
                    }

                    var put = rgba.AsSpan((((y - on.Y) * on.Width) + x - on.X) * 4, 4);
                    if (put[3] != 0)
                    {
                        Put(goal, put, paint);
                        PaintJobSkins.PaintOver(whole, put);
                        covered = true;
                    }
                }

                if (!covered)
                {
                    continue;
                }

                // Two coats round twice and one only once, so the one that ends on the same byte is looked for near by.
                while (!Solve(under, goal, whole, paint))
                {
                    // With the artwork below gone, the goal itself is the answer.
                    gone![at + 3] = (byte)++erased;
                    under[3] = (byte)PlanePainter.Div255(artwork * (255 - erased));
                }

                whole.CopyTo(texel);
            }
        }

        step.Keep(sheet, layer, tile, was, now);
        if (paint)
        {
            step.Keep(sheet, PaintLayer.Erase, tile, wasGone, gone!);
        }
    }

    private static void Put(Span<byte> onto, ReadOnlySpan<byte> put, bool paint)
    {
        if (paint)
        {
            PaintJobSkins.PaintOver(onto, put);
            return;
        }

        for (int c = 0; c < 3; c++)
        {
            onto[c] = (byte)PlanePainter.Over(onto[c], put[c], put[3]);
        }
    }

    // The coat that turns under into goal, with the alpha closest to that of coat. Only artwork that is partly there can
    // leave none.
    private static bool Solve(ReadOnlySpan<byte> under, ReadOnlySpan<byte> goal, Span<byte> coat, bool paint)
    {
        Span<byte> found = stackalloc byte[4], tried = stackalloc byte[4];
        under.CopyTo(tried);
        Put(tried, coat, paint);
        if (tried.SequenceEqual(goal))
        {
            return true;
        }

        int near = coat[3];
        for (int off = 0; off < 255; off++)
        {
            for (int side = off == 0 ? 1 : 0; side < 2; side++)
            {
                int alpha = side == 1 ? near + off : near - off;
                if (alpha is < 1 or > 255)
                {
                    continue;
                }

                coat.CopyTo(found);
                found[3] = (byte)alpha;
                int below = paint ? (255 - alpha) * under[3] : 255 * (255 - alpha), over = alpha * 255;
                bool all = true;
                for (int c = 0; c < 3 && all; c++)
                {
                    int guess = Math.Clamp((int)Math.Round(((goal[c] * (double)(over + below)) - (below * (double)under[c])) / over), 0, 255);
                    all = false;
                    for (int d = 0; d < 5 && !all; d++)
                    {
                        // 0, 1, -1, 2, -2
                        int value = guess + (d % 2 == 0 ? -d / 2 : (d + 1) / 2);
                        if (value is < 0 or > 255)
                        {
                            continue;
                        }

                        found[c] = (byte)value;
                        under.CopyTo(tried);
                        Put(tried, found, paint);
                        all = tried[c] == goal[c] && tried[3] == goal[3];
                    }
                }

                if (all)
                {
                    found.CopyTo(coat);
                    return true;
                }
            }
        }

        return false;
    }

    private static void Load(Sheet sheet, SortedDictionary<PaintLayer, PaintImage> layers)
    {
        sheet.Listed = true;
        foreach (var (layer, image) in layers)
        {
            byte[] rgba = Read(image);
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

    // Lifts the stroke's amounts of one tile to the new ones where those are higher. With colours, each texel's lie behind all
    // the amounts and come from the pass that covers it most.
    private static bool Raise(byte[]?[] masks, int tile, PaintArea part, PaintBrush brush, PaintMask? selection, RowCover cover, PaintMask? colours)
    {
        int strength = (int)((Math.Clamp(brush.Strength, 0, 1) * 255) + 0.5);
        var mask = masks[tile] ??= new byte[Side * Side * (colours == null ? 1 : 4)];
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
                    if (colours != null)
                    {
                        int from = ((y - colours.Area.Y) * colours.Area.Width) + part.X + x - colours.Area.X;
                        int to = (Side * Side) + ((((y % Side) * Side) + (part.X % Side) + x) * 3);
                        colours.Colours.AsSpan(from * 3, 3).CopyTo(mask.AsSpan(to));
                    }
                }
            }
        }

        return rose;
    }

    // The colour a texel gets: the brush's, or its own where the stroke has one for each.
    private static void Dip(Span<byte> put, byte[] mask, int at)
    {
        if (mask.Length > Side * Side)
        {
            mask.AsSpan((Side * Side) + (at * 3), 3).CopyTo(put);
        }
    }

    // ⚠ Always from the tile as it was before the stroke. Painting on the current one would add up where
    // the stroke passes twice.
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
                    Dip(put, mask, at);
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

    // Puts the touched texels of one tile into the sheet's own layer. Answers masks for Echo: what was painted, with its
    // colours, and where free paint was rubbed out whole.
    private static (byte[] Mask, byte[] Rubbed) Bring(Step step, Sheet sheet, int tile, PaintArea part, PaintBitmap below, byte[] rgba, byte[] touched)
    {
        var layer = step.Brush.Layer;
        byte[] mask = new byte[Side * Side * 4], rubbed = new byte[Side * Side];
        var (was, now) = step.Take(sheet, layer, tile);
        bool clears = layer == PaintLayer.Paint && below.HasOverlay;
        var (wasGone, gone) = clears ? step.Take(sheet, PaintLayer.Erase, tile) : default;
        Span<byte> under = stackalloc byte[4], goal = stackalloc byte[4];
        for (int y = part.Y; y < part.Bottom; y++)
        {
            for (int x = part.X; x < part.Right; x++)
            {
                if (touched[(y * sheet.Width) + x] == 0)
                {
                    continue;
                }

                int at = ((y % Side) * Side) + (x % Side);
                var texel = now.AsSpan(at * 4, 4);
                var (varies, lower) = Varies(x, y, below, layer, rgba);
                Wanted(x, y, below, layer, rgba, under, goal);
                byte erased = PaintCoat.Of(layer, under, goal, PaintCoat.IsOwn(varies, lower), texel);
                if (clears)
                {
                    gone![(at * 4) + 3] = erased;
                }

                mask[at] = texel[3];
                texel[..3].CopyTo(mask.AsSpan((Side * Side) + (at * 3)));
                rubbed[at] = layer == PaintLayer.Paint && goal[3] == 0 ? (byte)255 : (byte)0;
            }
        }

        step.Keep(sheet, layer, tile, was, now);
        if (clears)
        {
            step.Keep(sheet, PaintLayer.Erase, tile, wasGone, gone!);
        }

        return (mask, rubbed);
    }

    // A texel below a layer, and the one another program's file wants there. Only artwork has an alpha under 255.
    private static void Wanted(int x, int y, PaintBitmap below, PaintLayer layer, byte[] rgba, Span<byte> under, Span<byte> goal)
    {
        int i = below.At(x, y);
        under.Clear();
        rgba.AsSpan(((y * below.Width) + x) * 4, 4).CopyTo(goal);
        if (layer == PaintLayer.Paint)
        {
            below.Overlay?.AsSpan(i * 4, 4).CopyTo(under);
            return;
        }

        if (layer == PaintLayer.Zones)
        {
            (under[0], under[1], under[2]) = (below.Slot1[i], below.Slot2[i], below.Slot3[i]);

            // No texel holds more than one whole amount of paint, so colours that are lighter share it.
            int sum = goal[0] + goal[1] + goal[2];
            for (int c = 0; c < 3 && sum > 255; c++)
            {
                goal[c] = (byte)(goal[c] * 255 / sum);
            }
        }
        else
        {
            below.Shading.AsSpan(i * 3, 3).CopyTo(under);
        }

        // These two layers have no alpha. What the other program rubbed out shows the skin below again.
        for (int c = 0; c < 3; c++)
        {
            goal[c] = (byte)PlanePainter.Over(under[c], goal[c], goal[3]);
        }

        (under[3], goal[3]) = (255, 255);
    }

    // How far the wanted texels around one vary, and the ones below them.
    private static (int Wanted, int Under) Varies(int x, int y, PaintBitmap below, PaintLayer layer, byte[] rgba)
    {
        Span<byte> under = stackalloc byte[4], goal = stackalloc byte[4], most = stackalloc byte[8], least = stackalloc byte[8];
        most.Clear();
        least.Fill(255);
        for (int py = Math.Max(y - 1, 0); py <= Math.Min(y + 1, below.Height - 1); py++)
        {
            for (int px = Math.Max(x - 1, 0); px <= Math.Min(x + 1, below.Width - 1); px++)
            {
                Wanted(px, py, below, layer, rgba, under, goal);
                for (int c = 0; c < 8; c++)
                {
                    var texel = c < 4 ? goal : under;
                    byte value = c % 4 == 3 ? texel[3] : (byte)PlanePainter.Div255(texel[c % 4] * texel[3]);
                    (most[c], least[c]) = (Math.Max(most[c], value), Math.Min(least[c], value));
                }
            }
        }

        var (wanted, lower) = (0, 0);
        for (int c = 0; c < 4; c++)
        {
            (wanted, lower) = (Math.Max(wanted, most[c] - least[c]), Math.Max(lower, most[c + 4] - least[c + 4]));
        }

        return (wanted, lower);
    }

    // Paint on the shared skin has to show on a surface whose own paint would hide it. There that paint turns to the brush's
    // colour, or goes as far as the eraser takes it. Where the copy has none, the skin shows through.
    private static bool Echo(Step step, PaintBrush brush, Sheet copy, int tile, PaintArea part, byte[] mask)
    {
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

                Dip(put, mask, at);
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

    private byte[] Pixels(PaintImage image) => _pixels.GetValue(image, Read);

    // Whether two items cover a texel both.
    private bool Meet(PaintItem one, PaintItem other)
    {
        foreach (var a in one.Drawn)
        {
            foreach (var b in other.Drawn.Where(d => d.Surface == a.Surface && string.Equals(d.Skin, a.Skin, StringComparison.OrdinalIgnoreCase)))
            {
                var (first, second) = (AreaOf(a.Image), AreaOf(b.Image));
                var both = first.And(second);
                byte[] p = Pixels(a.Image), q = Pixels(b.Image);
                for (int y = both.Y; y < both.Bottom; y++)
                {
                    for (int x = both.X; x < both.Right; x++)
                    {
                        if (p[((((y - first.Y) * first.Width) + x - first.X) * 4) + 3] != 0 && q[((((y - second.Y) * second.Width) + x - second.X) * 4) + 3] != 0)
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    // Hands the sheets the items' pieces anew. Answers where the pieces or their order differ from before.
    private Dictionary<Sheet, PaintArea> Relay()
    {
        var now = _items.Where(i => i != _hidden).SelectMany(i => i.Drawn.Select(d => (i.Layer, d)))
            .ToLookup(p => Find(new PaintTarget(p.d.Skin, p.d.Surface)), p => (p.Layer, Area: AreaOf(p.d.Image), Rgba: Pixels(p.d.Image)));
        var areas = new Dictionary<Sheet, PaintArea>();
        foreach (var sheet in _skins.Values.SelectMany(s => s.Copies.Values.Prepend(s)).ToArray())
        {
            var (was, pieces) = (sheet.Pieces, now[sheet].ToList());
            int same = was.Zip(pieces).TakeWhile(p => p.First == p.Second).Count();
            int rest = Math.Min(was.Count, pieces.Count) - same;
            int tail = was.AsEnumerable().Reverse().Zip(pieces.AsEnumerable().Reverse()).Take(rest).TakeWhile(p => p.First == p.Second).Count();
            var area = was.Skip(same).SkipLast(tail).Concat(pieces.Skip(same).SkipLast(tail)).Aggregate(default(PaintArea), (a, p) => a.With(p.Area)).And(sheet.Area);
            sheet.Pieces = pieces;
            if (!area.IsEmpty)
            {
                areas[sheet] = area;
            }
        }

        return areas;
    }

    private IReadOnlyList<PaintChange> Relaid() => _hidden == null ? Array.Empty<PaintChange>() : Hide(null);

    // Puts other items in a step. A sheet that gains its first piece joins the job, and one that loses its last and has no
    // paint leaves it.
    private Dictionary<Sheet, PaintArea> Exchange(Step step, IReadOnlyList<PaintItem> items)
    {
        (step.Items, _items, _hidden) = (_items, items, null);
        step.ItemBytes = step.Items.Except(items).Concat(items.Except(step.Items)).SelectMany(i => i.Drawn.Select(d => d.Image).Append(i.Image)).OfType<PaintImage>()
            .Distinct().Sum(i => (long)i.Width * i.Height * 4);
        var areas = Relay();
        foreach (var sheet in areas.Keys.ToArray())
        {
            if (sheet.Listed != sheet.IsBare)
            {
                continue;
            }

            step.Listed.TryAdd(sheet, sheet.Listed);
            sheet.Listed = !sheet.IsBare;
            areas[sheet] = sheet.Skin != null ? sheet.Area : areas[sheet];
        }

        return areas;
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
    private IReadOnlyList<PaintChange> Put(PaintTarget target, PaintArea area, PaintMask? selection, RowCover cover, PaintMask? colours = null)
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
            if (Raise(masks, tiles[i], part, step.Brush, selection, cover, colours))
            {
                changed[i] = Paint(step, sheet, tiles[i], part, masks[tiles[i]]!, below);
                foreach (var copy in copies)
                {
                    changed[i] |= Echo(step, step.Brush, copy, tiles[i], part, masks[tiles[i]]!);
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
        return Changed(Apply(step));
    }

    // Puts back what a step replaced and has it hold what was there.
    private Dictionary<Sheet, PaintArea> Apply(Step step)
    {
        (step.Items, _items, _hidden) = (_items, step.Items ?? _items, null);
        var areas = Relay();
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

        return areas;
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
        public List<(PaintLayer Layer, PaintArea Area, byte[] Rgba)> Pieces { get; set; } = new();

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

        public bool IsBare => Pieces.Count == 0 && !Order.Any(Has);

        public bool Has(PaintLayer layer) => _layers[(int)layer] is { } tiles && Array.Exists(tiles, t => t != null);

        public byte[]? Get(PaintLayer layer, int tile) => _layers[(int)layer]?[tile];

        public byte Alpha(PaintLayer layer, int x, int y) =>
            Get(layer, (y / Side * _across) + (x / Side)) is { } tile ? tile[((((y % Side) * Side) + (x % Side)) * 4) + 3] : (byte)0;

        // The texels of the layers' pictures, at their full size until one is packed.
        public long Stored() => Order.Where(Has).Sum(l => Pictures[(int)l] is { } p ? (long)p.Width * p.Height : (long)Width * Height);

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

        // The skin without the items' pieces, in a bitmap of its own.
        public PaintBitmap Brushed()
        {
            var own = Empty();
            Build(own, Area, new());
            return own;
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

        private PaintBitmap Empty() => new()
        {
            Width = Width,
            Height = Height,
            Shading = new byte[Width * Height * 3],
            Slot1 = new byte[Width * Height],
            Slot2 = new byte[Width * Height],
            Slot3 = new byte[Width * Height],
        };

        private void Build(PaintArea area) => Build(_own ??= Empty(), area, Pieces);

        private void Build(PaintBitmap own, PaintArea area, List<(PaintLayer Layer, PaintArea Area, byte[] Rgba)> pieces)
        {
            var below = Below;
            if (below.Overlay != null || Has(PaintLayer.Paint) || Has(PaintLayer.Erase) || pieces.Any(p => p.Layer == PaintLayer.Paint))
            {
                own.Overlay ??= new byte[Width * Height * 4];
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

                foreach (var (layer, at, rgba) in pieces)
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
        public PaintBrush Brush { get; set; } = brush;

        public Dictionary<(Sheet Sheet, PaintLayer Layer, int Tile), byte[]?> Tiles { get; } = new();

        public Dictionary<Sheet, bool> Listed { get; } = new();

        // The items before the step, or after it once undone. Null while it has not touched them.
        public IReadOnlyList<PaintItem>? Items { get; set; }

        // The pictures of the items that only one side of the step has.
        public long ItemBytes { get; set; }

        // How far the open stroke covers each texel so far, by tile. A stroke with colours of its own holds those too.
        public Dictionary<Sheet, byte[]?[]> Masks { get; } = new();

        // 64 stands for the entry itself, so a history of empty tiles ends too.
        public long Bytes => ItemBytes + Tiles.Values.Sum(t => 64L + (t?.Length ?? 0));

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
