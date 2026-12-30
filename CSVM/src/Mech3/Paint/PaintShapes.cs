using System;

namespace CSVM.Mech3.Paint;

/// <summary>Shapes as masks for <see cref="PaintDocument.Cover"/> on the painted grid. A rectangle or an ellipse lies between
/// two opposite corners and is then turned about its middle by <c>turn</c> radians, edges one texel soft. Each is filled, or
/// with a <c>line</c> its outline alone, that many texels wide and centred on the edge. Null where the shape covers
/// nothing of <c>skin</c>.</summary>
public static class PaintShapes
{
    public static PaintMask? Rectangle(PaintArea skin, double x0, double y0, double x1, double y1, double? line = null, double turn = 0)
    {
        double left = Math.Min(x0, x1), right = Math.Max(x0, x1), top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
        static double Along(double at, double from, double to) => Math.Max(0, Math.Min(at + 1, to) - Math.Max(at, from));
        double Box(double x, double y, double grow) => Along(x, left - grow, right + grow) * Along(y, top - grow, bottom + grow);
        return Cover(skin, left, top, right, bottom, line, turn, Box);
    }

    public static PaintMask? Ellipse(PaintArea skin, double x0, double y0, double x1, double y1, double? line = null, double turn = 0)
    {
        double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, rx = Math.Abs(x1 - x0) / 2, ry = Math.Abs(y1 - y0) / 2;
        double Round(double x, double y, double grow)
        {
            double a = rx + grow, b = ry + grow;
            if (a <= 0 || b <= 0)
            {
                return 0;
            }

            // The distance to the edge, close enough near it, where alone it counts.
            double px = (x + 0.5 - cx) / a, py = (y + 0.5 - cy) / b;
            double reach = Math.Sqrt((px * px) + (py * py)), steep = Math.Sqrt((px * px / (a * a)) + (py * py / (b * b)));
            return steep == 0 ? 1 : Math.Clamp(0.5 - (reach * (reach - 1) / steep), 0, 1);
        }

        return Cover(skin, cx - rx, cy - ry, cx + rx, cy + ry, line, turn, Round);
    }

    /// <summary>The way of a brush <paramref name="size"/> texels wide from one point to another.</summary>
    public static PaintMask? Line(PaintArea skin, double x0, double y0, double x1, double y1, double size, double hardness)
    {
        double radius = Math.Max(size, 1) / 2, edge = Soft(radius, hardness);
        var area = Around(x0, y0, x1, y1, radius).And(skin);
        if (area.IsEmpty)
        {
            return null;
        }

        var amounts = new byte[area.Width * area.Height];
        System.Threading.Tasks.Parallel.For(0, area.Height, row => Along(area.X, area.Y + row, x0, y0, x1 - x0, y1 - y0, radius, edge, amounts.AsSpan(row * area.Width, area.Width)));
        return new PaintMask(area, amounts);
    }

    /// <summary>The texels the brush's edge fades over.</summary>
    internal static double Soft(double radius, double hardness) => Math.Max(1, (1 - Math.Clamp(hardness, 0, 1)) * radius);

    /// <summary>The area a brush can reach on its way from one point to another.</summary>
    internal static PaintArea Around(double x0, double y0, double x1, double y1, double radius)
    {
        int left = (int)Math.Floor(Math.Min(x0, x1) - radius - 1), top = (int)Math.Floor(Math.Min(y0, y1) - radius - 1);
        return new PaintArea(left, top, (int)Math.Ceiling(Math.Max(x0, x1) + radius + 1) - left, (int)Math.Ceiling(Math.Max(y0, y1) + radius + 1) - top);
    }

    /// <summary>How far that way, <paramref name="dx"/> by <paramref name="dy"/> long, covers a run of texels from
    /// <paramref name="x"/>, <paramref name="y"/> on. The strongest of endlessly many dabs along it is the one at its
    /// nearest point.</summary>
    internal static void Along(int x, int y, double x0, double y0, double dx, double dy, double radius, double edge, Span<byte> into)
    {
        double length = (dx * dx) + (dy * dy), py = y + 0.5 - y0;
        for (int i = 0; i < into.Length; i++)
        {
            double px = x + i + 0.5 - x0;
            double along = length > 0 ? Math.Clamp(((px * dx) + (py * dy)) / length, 0, 1) : 0;
            double ox = px - (along * dx), oy = py - (along * dy);
            double t = Math.Clamp((radius + 0.5 - Math.Sqrt((ox * ox) + (oy * oy))) / edge, 0, 1);
            into[i] = (byte)((t * t * (3 - (2 * t)) * 255) + 0.5);
        }
    }

    // shape answers how far it covers a texel when grown by some texels on every side. It is asked by the texel's corner
    // before the turn.
    private static PaintMask? Cover(PaintArea skin, double left, double top, double right, double bottom, double? line, double turn, Func<double, double, double, double> shape)
    {
        double half = (line ?? 0) / 2, cos = Math.Cos(turn), sin = Math.Sin(turn);
        double cx = (left + right) / 2, cy = (top + bottom) / 2, wide = ((right - left) / 2) + half, high = ((bottom - top) / 2) + half;
        double across = (wide * Math.Abs(cos)) + (high * Math.Abs(sin)), down = (wide * Math.Abs(sin)) + (high * Math.Abs(cos));
        int x = (int)Math.Floor(cx - across), y = (int)Math.Floor(cy - down);
        var area = new PaintArea(x, y, (int)Math.Ceiling(cx + across) - x, (int)Math.Ceiling(cy + down) - y).And(skin);
        if (area.IsEmpty || (line == null && (left == right || top == bottom)))
        {
            return null;
        }

        var amounts = new byte[area.Width * area.Height];
        System.Threading.Tasks.Parallel.For(0, area.Height, row =>
        {
            for (int col = 0; col < area.Width; col++)
            {
                double px = area.X + col + 0.5 - cx, py = area.Y + row + 0.5 - cy;
                double sx = cx + (px * cos) + (py * sin) - 0.5, sy = cy + (py * cos) - (px * sin) - 0.5;
                double cover = shape(sx, sy, half) - (line == null ? 0 : shape(sx, sy, -half));
                amounts[(row * area.Width) + col] = (byte)((Math.Clamp(cover, 0, 1) * 255) + 0.5);
            }
        });
        return new PaintMask(area, amounts);
    }
}
