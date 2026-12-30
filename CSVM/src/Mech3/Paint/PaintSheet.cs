using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace CSVM.Mech3.Paint;

/// <summary>The texels of one <see cref="PaintTarget"/> that the plane shows, and which UV island each belongs to.
/// It also holds which of an island's texels the ones around it repeat. Worked out on first use, by whichever thread
/// asks first, and never changed after.</summary>
internal sealed class PaintSheet
{
    /// <summary>How many texels past an island's edge take the paint of the texel they lie nearest to. A mip level
    /// n reads up to 1.5 * 2^n texels past an edge, so this keeps two whole levels clean. At 4x those are
    /// the levels up to the original's own size.</summary>
    public const int Margin = 8;

    // Marks a texel of the margin. The rest of its word is the way to the texel it repeats, each axis plus Bias.
    private const int InMargin = 0x8000;
    private const int Bias = 64;

    private readonly Lazy<ushort[]> _map;
    private readonly List<PaintFace> _faces = new();

    public PaintSheet(PaintTarget target, int width, int height)
    {
        (Target, Width, Height) = (target, width, height);
        _map = new Lazy<ushort[]>(Build, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public PaintTarget Target { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Gets the faces that show it. ⚠ Complete before the first question about a texel.</summary>
    public IReadOnlyList<PaintFace> Faces => _faces;

    /// <summary>Gets the part of the skin that holds its islands and their margin.</summary>
    public PaintArea Area { get; private set; }

    private ushort[] Map => _map.Value;

    public void Add(PaintFace face)
    {
        _faces.Add(face);
        Vector2 b = face.Ua + face.UAB, c = face.Ua + face.UAC, low = Vector2.Min(face.Ua, Vector2.Min(b, c)), high = Vector2.Max(face.Ua, Vector2.Max(b, c));
        var (x, w) = Span(low.X, high.X, Width);
        var (y, h) = Span(low.Y, high.Y, Height);
        Area = Area.With(new PaintArea(x, y, w, h));
    }

    /// <summary>Works its texels out now.</summary>
    public void Ready() => _ = Map;

    /// <summary>Gives each margin texel in <paramref name="area"/> the amount of the texel it repeats, and its colour.</summary>
    public void Bleed(PaintArea area, byte[] amounts, byte[]? colours = null)
    {
        var map = Map;
        for (int y = area.Y; y < area.Bottom; y++)
        {
            int at = ((y - Area.Y) * Area.Width) + area.X - Area.X, to = (y - area.Y) * area.Width;
            for (int x = area.X; x < area.Right; x++, at++, to++)
            {
                if (map[at] < InMargin)
                    continue;
                int fromX = x + ((map[at] & 0x7f) - Bias), fromY = y + (((map[at] >> 7) & 0x7f) - Bias);
                if (!area.Has(fromX, fromY))
                    continue;
                int from = ((fromY - area.Y) * area.Width) + fromX - area.X;
                amounts[to] = amounts[from];
                colours?.AsSpan(from * 3, 3).CopyTo(colours.AsSpan(to * 3));
            }
        }
    }

    /// <summary>The texel itself, or for one of the margin the island's texel it repeats.</summary>
    public (int X, int Y) Repeated(int x, int y) =>
        Area.Has(x, y) && Map[((y - Area.Y) * Area.Width) + x - Area.X] is >= InMargin and var way
            ? (x + ((way & 0x7f) - Bias), y + (((way >> 7) & 0x7f) - Bias)) : (x, y);

    /// <summary>A mask of islands' texels with the margin around them added.</summary>
    public PaintMask WithMargin(PaintMask mask)
    {
        var held = mask.Area;
        var area = new PaintArea(held.X - Margin, held.Y - Margin, held.Width + (2 * Margin), held.Height + (2 * Margin)).And(Area);
        var amounts = new byte[area.Width * area.Height];
        var part = held.And(area);
        for (int y = part.Y; y < part.Bottom; y++)
            mask.Row(part.X, y)[..part.Width].CopyTo(amounts.AsSpan(((y - area.Y) * area.Width) + part.X - area.X));
        Bleed(area, amounts);
        return new PaintMask(area, amounts);
    }

    /// <summary>255 on every texel the plane shows, the margin included.</summary>
    public PaintMask All() => new(Area, Array.ConvertAll(Map, at => at == 0 ? (byte)0 : (byte)255));

    /// <summary>255 on every texel of the island at a texel and, unless left out, on its margin. Null where no island is.</summary>
    public PaintMask? Island(int x, int y, bool margin = true)
    {
        var map = Map;
        if (!Area.Has(x, y) || IslandAt(map, ((y - Area.Y) * Area.Width) + x - Area.X) is not (> 0 and var island))
            return null;
        var amounts = new byte[map.Length];
        int left = Area.Width, right = 0, top = Area.Height, bottom = 0;
        for (int at = 0; at < map.Length; at++)
        {
            if (IslandAt(map, at) != island || (!margin && map[at] >= InMargin))
                continue;
            amounts[at] = 255;
            int col = at % Area.Width, row = at / Area.Width;
            (left, right, top, bottom) = (Math.Min(left, col), Math.Max(right, col + 1), Math.Min(top, row), Math.Max(bottom, row + 1));
        }

        var area = new PaintArea(Area.X + left, Area.Y + top, right - left, bottom - top);
        var cut = new byte[area.Width * area.Height];
        for (int row = 0; row < area.Height; row++)
            amounts.AsSpan(((top + row) * Area.Width) + left, area.Width).CopyTo(cut.AsSpan(row * area.Width));
        return new PaintMask(area, cut);
    }

    /// <summary>255 on every texel that some faces show, without a margin.</summary>
    public PaintMask ShownBy(Func<PaintFace, bool> some)
    {
        var amounts = new byte[Area.Width * Area.Height];
        void Mark(int x, int y)
        {
            (x, y) = (Godot.Mathf.PosMod(x, Width), Godot.Mathf.PosMod(y, Height));
            if (Area.Has(x, y))
                amounts[((y - Area.Y) * Area.Width) + x - Area.X] = 255;
        }

        foreach (var face in _faces)
        {
            if (!some(face))
                continue;
            if (face.Thin)
            {
                Sample(face, float.MaxValue, this, (all, _, _, _, _) => all, (_, x, y, _) => Mark(x, y));
                continue;
            }

            PaintProjection.Blocks(face, this, (x0, y0, w, h) =>
            {
                for (int y = y0; y < y0 + h; y++)
                {
                    for (int x = x0; x < x0 + w; x++)
                    {
                        var (b, c) = PaintProjection.Weights(face, x + 0.5f, y + 0.5f);
                        if (b >= 0f && c >= 0f && b + c <= 1f)
                            Mark(x, y);
                    }
                }
            });
        }

        return new PaintMask(Area, amounts);
    }

    /// <summary>The texels a thin face shows, each with a point of the face that shows it. A texel the face
    /// stretches comes up many times. Its points lie up to <paramref name="grain"/> metres apart. One point can show four
    /// texels, as the texture is sampled between them.</summary>
    /// <param name="shape">What the points are asked for.</param>
    /// <param name="narrow">Gives what a part needs of it, by the part's four corners, or null to leave the part out.</param>
    internal static void Sample<T>(PaintFace face, float grain, T shape, Func<T, Vector3, Vector3, Vector3, Vector3, T?> narrow, Action<T, int, int, Vector3> texel)
        where T : class
    {
        // From the corner between its two shorter ways, a sliver takes few steps along one of them.
        int Steps(Vector3 side, Vector2 uv) => (int)Math.Clamp(MathF.Ceiling(MathF.Max(side.Length() / grain, uv.Length() * 2f)), 1f, 4096f);
        var (a, ab, ac, ua, uab, uac) = (face.A, face.AB, face.AC, face.Ua, face.UAB, face.UAC);
        long atA = (long)Steps(ab, uab) * Steps(ac, uac), atB = (long)Steps(ab, uab) * Steps(ac - ab, uac - uab), atC = (long)Steps(ac, uac) * Steps(ac - ab, uac - uab);
        if (atB < atA && atB <= atC)
            (a, ab, ac, ua, uab, uac) = (a + ab, ac - ab, -ab, ua + uab, uac - uab, -uab);
        else if (atC < atA)
            (a, ab, ac, ua, uab, uac) = (a + ac, -ac, ab - ac, ua + uac, -uac, uab - uac);
        int across = Steps(ab, uab), along = Steps(ac, uac);

        void Part(T of, int i, int j, int wide, int high)
        {
            float b = (float)i / across, c = (float)j / along, b1 = (float)(i + wide) / across, c1 = (float)(j + high) / along;
            if (b + c > 1f || narrow(of, a + (ab * b) + (ac * c), a + (ab * b1) + (ac * c), a + (ab * b) + (ac * c1), a + (ab * b1) + (ac * c1)) is not { } its)
                return;
            if (wide > 1 || high > 1)
            {
                bool split = wide >= high;
                Part(its, i, j, split ? wide / 2 : wide, split ? high : high / 2);
                Part(its, split ? i + (wide / 2) : i, split ? j : j + (high / 2), split ? wide - (wide / 2) : wide, split ? high : high - (high / 2));
                return;
            }

            (b, c) = ((b + b1) / 2f, (c + c1) / 2f);
            if (b + c > 1f)
                (b, c) = (b / (b + c), c / (b + c));
            var uv = ua + (uab * b) + (uac * c);
            for (int y = (int)MathF.Floor(uv.Y - 0.25f); y <= (int)MathF.Floor(uv.Y + 0.25f); y++)
            {
                for (int x = (int)MathF.Floor(uv.X - 0.25f); x <= (int)MathF.Floor(uv.X + 0.25f); x++)
                    texel(its, x, y, a + (ab * b) + (ac * c));
            }
        }

        Part(shape, 0, 0, across, along);
    }

    // The texels from low to high with the margin, or the whole side where the texture repeats across its end.
    private static (int From, int Length) Span(float low, float high, int side)
    {
        // An edge that lies on the skin's own end is not past it.
        int tile = (int)MathF.Floor(((low + high) / 2f) / side), from = (int)MathF.Floor(low + 0.01f) - (tile * side), to = (int)MathF.Ceiling(high - 0.01f) - (tile * side);
        if (from < 0 || to > side)
            return (0, side);
        from = Math.Max(0, from - Margin);
        return (from, Math.Min(side, to + Margin) - from);
    }

    private static int Root(int[] joined, int f)
    {
        while (joined[f] != f)
            f = joined[f] = joined[joined[f]];
        return f;
    }

    // The most metres one step of a texel covers on the face.
    private static float Stretch(PaintFace face)
    {
        float turn = Vector2.Cross(face.UAB, face.UAC);
        return face.Thin ? 0f : MathF.Max(
            ((face.AB * face.UAC.Y) - (face.AC * face.UAB.Y)).Length(), ((face.AC * face.UAB.X) - (face.AB * face.UAC.X)).Length()) / MathF.Abs(turn);
    }

    private int IslandAt(ushort[] map, int at) => map[at] < InMargin ? map[at]
        : map[at + (((((map[at] >> 7) & 0x7f) - Bias) * Area.Width) + ((map[at] & 0x7f) - Bias))];

    private ushort[] Build()
    {
        int width = Area.Width, height = Area.Height;
        var owner = new int[width * height];
        var place = new Vector3[owner.Length];
        var joined = new int[_faces.Count + 1];
        for (int f = 0; f < joined.Length; f++)
            joined[f] = f;
        int Index(int x, int y)
        {
            (x, y) = (Godot.Mathf.PosMod(x, Width), Godot.Mathf.PosMod(y, Height));
            return Area.Has(x, y) ? ((y - Area.Y) * width) + x - Area.X : -1;
        }

        for (int f = 1; f < joined.Length; f++)
        {
            var face = _faces[f - 1];
            if (face.Thin)
                continue;
            PaintProjection.Blocks(face, this, (x0, y0, w, h) =>
            {
                for (int y = y0; y < y0 + h; y++)
                {
                    for (int x = x0; x < x0 + w; x++)
                    {
                        var (b, c) = PaintProjection.Weights(face, x + 0.5f, y + 0.5f);
                        if (b < 0f || c < 0f || b + c > 1f)
                            continue;
                        int at = Index(x, y);
                        // A texel two faces show takes one paint, so they are one island. Not where they only touch.
                        if (owner[at] != 0 && b > 1e-3f && c > 1e-3f && b + c < 0.999f)
                            joined[Root(joined, f)] = Root(joined, owner[at]);
                        else
                            (owner[at], place[at]) = (f, face.At(b, c));
                    }
                }
            });
        }

        for (int f = 1; f < joined.Length; f++)
        {
            if (!_faces[f - 1].Thin)
                continue;
            int face = f;
            Sample(_faces[f - 1], float.MaxValue, this, (all, _, _, _, _) => all, (_, x, y, p) =>
            {
                int at = Index(x, y);
                if (at >= 0 && owner[at] == 0)
                    (owner[at], place[at]) = (face, p);
            });
        }

        // Two islands can touch in the texture. They are one only where they also meet on the plane.
        void Join(int at, int next)
        {
            int f = owner[at], g = owner[next];
            if (f == 0 || g == 0 || f == g || Root(joined, f) == Root(joined, g))
                return;
            if (Vector3.Distance(place[at], place[next]) < (2f * (Stretch(_faces[f - 1]) + Stretch(_faces[g - 1]))) + 0.01f)
                joined[Root(joined, f)] = Root(joined, g);
        }

        for (int at = 0; at < owner.Length; at++)
        {
            if (at % width != width - 1)
                Join(at, at + 1);
            else if (width == Width)
                Join(at, at + 1 - width);
            if (at + width < owner.Length)
                Join(at, at + width);
            else if (height == Height)
                Join(at, at + width - owner.Length);
        }

        return Grow(owner, joined);
    }

    // Numbers the islands, then spreads each into the free texels around it, nearest first, until they meet.
    private ushort[] Grow(int[] owner, int[] joined)
    {
        int width = Area.Width;
        var map = new ushort[owner.Length];
        var numbers = new Dictionary<int, ushort>();
        for (int at = 0; at < owner.Length; at++)
        {
            if (owner[at] == 0)
                continue;
            int root = Root(joined, owner[at]);
            if (!numbers.TryGetValue(root, out ushort number))
                numbers[root] = number = checked((ushort)Math.Min(numbers.Count + 1, InMargin - 1));
            map[at] = number;
        }

        var todo = new Queue<(int At, int From)>();
        void Spread(int at, int from)
        {
            int x = at % width, fromX = from % width, fromY = from / width;
            void Take(int next)
            {
                int dx = fromX - (next % width), dy = fromY - (next / width);
                if (map[next] != 0 || (dx * dx) + (dy * dy) > Margin * Margin)
                    return;
                map[next] = (ushort)(InMargin | ((dy + Bias) << 7) | (dx + Bias));
                todo.Enqueue((next, from));
            }

            if (x > 0)
                Take(at - 1);
            if (x < width - 1)
                Take(at + 1);
            if (at >= width)
                Take(at - width);
            if (at + width < map.Length)
                Take(at + width);
        }

        for (int at = 0; at < map.Length; at++)
        {
            if (owner[at] != 0)
                Spread(at, at);
        }

        while (todo.TryDequeue(out var next))
            Spread(next.At, next.From);
        return map;
    }
}
