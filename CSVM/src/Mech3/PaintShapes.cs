using System;

namespace CSVM.Mech3;

/// <summary>Rectangles and ellipses as masks for <see cref="PaintDocument.Cover"/>, between two opposite corners on the
/// painted grid, edges one texel soft. Each is filled, or with a <c>line</c> its outline alone, that many texels wide and
/// centred on the edge. Null where the shape covers nothing of <c>skin</c>.</summary>
public static class PaintShapes
{
    public static PaintMask? Rectangle(PaintArea skin, double x0, double y0, double x1, double y1, double? line = null)
    {
        double left = Math.Min(x0, x1), right = Math.Max(x0, x1), top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
        static double Along(int at, double from, double to) => Math.Max(0, Math.Min(at + 1, to) - Math.Max(at, from));
        double Box(int x, int y, double grow) => Along(x, left - grow, right + grow) * Along(y, top - grow, bottom + grow);
        return Cover(skin, left, top, right, bottom, line, Box);
    }

    public static PaintMask? Ellipse(PaintArea skin, double x0, double y0, double x1, double y1, double? line = null)
    {
        double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, rx = Math.Abs(x1 - x0) / 2, ry = Math.Abs(y1 - y0) / 2;
        double Round(int x, int y, double grow)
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

        return Cover(skin, cx - rx, cy - ry, cx + rx, cy + ry, line, Round);
    }

    // shape answers how far it covers a texel when grown by some texels on every side.
    private static PaintMask? Cover(PaintArea skin, double left, double top, double right, double bottom, double? line, Func<int, int, double, double> shape)
    {
        double half = (line ?? 0) / 2;
        int x = (int)Math.Floor(left - half), y = (int)Math.Floor(top - half);
        var area = new PaintArea(x, y, (int)Math.Ceiling(right + half) - x, (int)Math.Ceiling(bottom + half) - y).And(skin);
        if (area.IsEmpty || (line == null && (left == right || top == bottom)))
        {
            return null;
        }

        var amounts = new byte[area.Width * area.Height];
        System.Threading.Tasks.Parallel.For(0, area.Height, row =>
        {
            for (int col = 0; col < area.Width; col++)
            {
                double cover = shape(area.X + col, area.Y + row, half) - (line == null ? 0 : shape(area.X + col, area.Y + row, -half));
                amounts[(row * area.Width) + col] = (byte)((Math.Clamp(cover, 0, 1) * 255) + 0.5);
            }
        });
        return new PaintMask(area, amounts);
    }
}
