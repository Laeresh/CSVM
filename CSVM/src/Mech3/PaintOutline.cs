using System;
using System.Collections.Generic;
using System.Linq;
using Vector2 = System.Numerics.Vector2;

namespace CSVM.Mech3;

/// <summary>The outline of a plane's surfaces on one of its skins, for the flat view. An edge counts where a surface's faces
/// end in the texture, so the lines inside a piece are left out.</summary>
public static class PaintOutline
{
    /// <summary>Pairs of points in painted texels, inside the skin. A texture that repeats shows each repeat's lines.</summary>
    public static Godot.Vector2[] Of(PaintedPlane plane, string skin)
    {
        var edges = new HashSet<(PaintSheet Sheet, (int, int) From, (int, int) To)>();
        var sides = new List<(PaintFace Face, Vector2[] Corners)>();
        foreach (var face in plane.Faces.Where(f => f is { Own: not null, Thin: false } && string.Equals(f.Own.Target.Skin, skin, StringComparison.OrdinalIgnoreCase)))
        {
            // All are wound one way in the texture. Two faces that meet then run along their edge in opposite directions, and
            // two that lie over each other in the same one.
            bool turned = (face.UAB.X * face.UAC.Y) < (face.UAB.Y * face.UAC.X);
            var corners = new[] { face.Ua, face.Ua + (turned ? face.UAC : face.UAB), face.Ua + (turned ? face.UAB : face.UAC) };
            sides.Add((face, corners));
            for (int i = 0; i < 3; i++)
            {
                edges.Add((face.Own!, Key(corners[i]), Key(corners[(i + 1) % 3])));
            }
        }

        var lines = new Dictionary<((int, int), (int, int)), (Vector2 From, Vector2 To)>();
        foreach (var (face, corners) in sides)
        {
            var low = Vector2.Min(corners[0], Vector2.Min(corners[1], corners[2]));
            var high = Vector2.Max(corners[0], Vector2.Max(corners[1], corners[2]));
            var (x0, x1) = Tiles(low.X, high.X, face.Own!.Width);
            var (y0, y1) = Tiles(low.Y, high.Y, face.Own.Height);
            for (int i = 0; i < 3; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % 3]);
                if (edges.Contains((face.Own, Key(b), Key(a))))
                {
                    continue;
                }

                for (int ty = y0; ty <= y1; ty++)
                {
                    for (int tx = x0; tx <= x1; tx++)
                    {
                        var tile = new Vector2(tx * face.Own.Width, ty * face.Own.Height);
                        if (Inside(a - tile, b - tile, face.Own.Width, face.Own.Height) is { } line)
                        {
                            var (p, q) = (Key(line.From), Key(line.To));
                            lines[p.CompareTo(q) < 0 ? (p, q) : (q, p)] = line;
                        }
                    }
                }
            }
        }

        return lines.Values.SelectMany(l => new[] { new Godot.Vector2(l.From.X, l.From.Y), new Godot.Vector2(l.To.X, l.To.Y) }).ToArray();
    }

    // A quarter texel, under which two corners are one.
    private static (int X, int Y) Key(Vector2 at) => ((int)MathF.Round(at.X * 4f), (int)MathF.Round(at.Y * 4f));

    // The repeats of the texture a face lies on. An edge on the skin's own end is not past it.
    private static (int First, int Last) Tiles(float low, float high, int side) =>
        ((int)MathF.Floor((low + 0.01f) / side), (int)MathF.Ceiling((high - 0.01f) / side) - 1);

    // The part of a line inside the skin, or null.
    private static (Vector2 From, Vector2 To)? Inside(Vector2 a, Vector2 b, int width, int height)
    {
        float from = 0f, to = 1f;
        var way = b - a;
        foreach (var (start, step, side) in new[] { (a.X, way.X, width), (a.Y, way.Y, height) })
        {
            if (step == 0f)
            {
                if (start < -0.01f || start > side + 0.01f)
                {
                    return null;
                }

                continue;
            }

            float enter = -start / step, leave = (side - start) / step;
            (from, to) = (MathF.Max(from, MathF.Min(enter, leave)), MathF.Min(to, MathF.Max(enter, leave)));
        }

        return from < to && Key(a + (way * from)) != Key(a + (way * to)) ? (a + (way * from), a + (way * to)) : null;
    }
}
