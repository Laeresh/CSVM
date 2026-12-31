using System;
using System.Collections.Generic;
using System.Linq;
using Vector2 = System.Numerics.Vector2;

namespace CSVM.Mech3.Paint;

/// <summary>The outlines of a plane's surfaces. On a skin, for the flat view, an edge counts where a surface's faces end in the
/// texture. On the plane it counts where they end there. The lines inside a piece are left out.</summary>
public static class PaintOutline
{
    /// <summary>Pairs of points in painted texels, inside the skin. A texture that repeats shows each repeat's lines.</summary>
    /// <param name="surface">The one surface to outline, or null for all of the skin.</param>
    public static Godot.Vector2[] Of(PaintedPlane plane, string skin, string? surface = null)
    {
        var edges = new HashSet<(PaintSheet Sheet, (int, int) From, (int, int) To)>();
        var sides = new List<(PaintFace Face, Vector2[] Corners)>();
        foreach (var face in plane.Faces.Where(f => f is { Own: not null, Thin: false } && string.Equals(f.Own.Target.Skin, skin, StringComparison.OrdinalIgnoreCase)
            && (surface == null || f.Own.Target.Surface == surface)))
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

    /// <summary>The edge of a surface on the plane, as pairs of points in its frame.</summary>
    public static Godot.Vector3[] On(PaintedPlane plane, PaintTarget target) =>
        Around(plane.Faces.Where(f => f.Own?.Target == target).Select(f => new[] { f.A.Godot(), (f.A + f.AB).Godot(), (f.A + f.AC).Godot() }));

    /// <summary>The edge around convex pieces such as a <see cref="PaintPlace"/> holds, as pairs of points. A side two of them
    /// share is none.</summary>
    public static Godot.Vector3[] Around(IEnumerable<Godot.Vector3[]> pieces)
    {
        var edges = new Dictionary<((int, int, int), (int, int, int)), (Godot.Vector3 From, Godot.Vector3 To, int Pieces)>();
        foreach (var piece in pieces)
        {
            for (int i = 0; i < piece.Length; i++)
            {
                var (a, b) = (piece[i], piece[(i + 1) % piece.Length]);
                var (p, q) = (Key(a), Key(b));
                if (p != q)
                {
                    var key = p.CompareTo(q) < 0 ? (p, q) : (q, p);
                    edges[key] = (a, b, edges.GetValueOrDefault(key).Pieces + 1);
                }
            }
        }

        return edges.Values.Where(e => e.Pieces == 1).SelectMany(e => new[] { e.From, e.To }).ToArray();
    }

    // Two millimetres, under which two corners are one.
    private static (int X, int Y, int Z) Key(Godot.Vector3 at) => ((int)MathF.Round(at.X * 512f), (int)MathF.Round(at.Y * 512f), (int)MathF.Round(at.Z * 512f));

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
