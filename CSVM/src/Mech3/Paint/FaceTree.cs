using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace CSVM.Mech3.Paint;

/// <summary>The painter counts in the runtime's own vectors, which the compiler turns into vector instructions. The
/// editor build of Godot's library runs its vector operators as calls, and they came to a third of a brush stroke.</summary>
internal static class PaintVectors
{
    public static Vector3 Plain(this Godot.Vector3 v) => new(v.X, v.Y, v.Z);

    public static Vector2 Plain(this Godot.Vector2 v) => new(v.X, v.Y);

    public static Godot.Vector3 Godot(this Vector3 v) => new(v.X, v.Y, v.Z);
}

/// <summary>One face of a drawn plane, seen from its front alone. A two-sided triangle is two of them.</summary>
internal sealed class PaintFace
{
    public required Vector3 A { get; init; }

    public required Vector3 AB { get; init; }

    public required Vector3 AC { get; init; }

    /// <summary>The outward normal, of length 1.</summary>
    public required Vector3 Normal { get; init; }

    /// <summary>Texture positions, in texels where a skin is painted and in texture units elsewhere.</summary>
    public required Vector2 Ua { get; init; }

    public required Vector2 UAB { get; init; }

    public required Vector2 UAC { get; init; }

    public PaintHoles? Holes { get; init; }

    /// <summary>What turns <see cref="Uv"/> into texture units.</summary>
    public required Vector2 Unit { get; init; }

    /// <summary>The surface's sheet and the one all surfaces of its skin share, both null where it takes no paint.</summary>
    public PaintSheet? Own { get; init; }

    public PaintSheet? Shared { get; init; }

    /// <summary>False for what the view looks past: a decal, a propeller.</summary>
    public required bool Hides { get; init; }

    /// <summary>The number of the plane's part it belongs to (<see cref="PaintParts"/>), or -1 where none is known.</summary>
    public required int Part { get; init; }

    /// <summary>The metres one texel spans on it.</summary>
    public required float Texel { get; init; }

    /// <summary>Too narrow in the texture for texel centres to find it, so it is sampled from its own points.</summary>
    public required bool Thin { get; init; }

    public Vector3 At(float b, float c) => A + (AB * b) + (AC * c);

    public Vector2 Uv(float b, float c) => Ua + (UAB * b) + (UAC * c);
}

/// <summary>The faces of a plane in a tree of boxes, so a ray or a brush meets a few of them instead of all.
/// It never changes once made, so any number of threads may ask it.</summary>
internal sealed class FaceTree
{
    private const int Leaf = 4;

    // A ray along the edge of two faces must not slip between them.
    private const float Rim = 1e-5f;

    // A face lying this little above a patch, in metres, is its neighbour and hides none of it.
    private const float Flush = 5e-4f;

    private readonly PaintFace[] _faces;
    private readonly int[] _order;

    // Each box with its faces in _order. An inner one has Count 0, its first child next to it and the other at From.
    private readonly List<(Vector3 Low, Vector3 High, int From, int Count)> _boxes = new();

    /// <param name="holds">Which of the faces it holds, or null for all. It answers their numbers among all.</param>
    public FaceTree(PaintFace[] faces, Func<PaintFace, bool>? holds = null)
    {
        _faces = faces;
        _order = Enumerable.Range(0, faces.Length).Where(f => holds?.Invoke(faces[f]) != false).ToArray();
        var centres = Array.ConvertAll(faces, f => f.At(1f / 3, 1f / 3));
        if (_order.Length > 0)
            Build(centres, 0, _order.Length);
    }

    /// <summary>Adds every face whose box meets the one given.</summary>
    public void Near(Vector3 low, Vector3 high, ICollection<int> into)
    {
        Span<int> todo = stackalloc int[64];
        int left = 0;
        if (_boxes.Count > 0)
            todo[left++] = 0;
        while (left > 0)
        {
            int at = todo[--left];
            var box = _boxes[at];
            if (!Meet(box.Low, box.High, low, high))
                continue;
            if (box.Count == 0)
            {
                todo[left++] = box.From;
                todo[left++] = at + 1;
                continue;
            }

            for (int i = box.From; i < box.From + box.Count; i++)
            {
                var (faceLow, faceHigh) = BoxOf(_faces[_order[i]]);
                if (Meet(faceLow, faceHigh, low, high))
                    into.Add(_order[i]);
            }
        }
    }

    /// <summary>The nearest face a ray meets from its front before <paramref name="reach"/> times
    /// <paramref name="ray"/>, or -1. It passes holes and what hides nothing. <paramref name="reach"/> becomes
    /// the distance, <paramref name="b"/> and <paramref name="c"/> the place on the face. With
    /// <paramref name="any"/> the first one found will do. With <paramref name="part"/> only that part's faces count.</summary>
    public int Hit(Vector3 from, Vector3 ray, ref float reach, bool any, out float b, out float c, int? part = null)
    {
        (b, c) = (0f, 0f);
        int found = -1;
        var inverse = new Vector3(Inverse(ray.X), Inverse(ray.Y), Inverse(ray.Z));
        Span<int> todo = stackalloc int[64];
        int left = 0;
        if (_boxes.Count > 0)
            todo[left++] = 0;
        while (left > 0)
        {
            int at = todo[--left];
            var box = _boxes[at];
            Vector3 p = (box.Low - from) * inverse, q = (box.High - from) * inverse, near = Vector3.Min(p, q), far = Vector3.Max(p, q);
            if (MathF.Max(MathF.Max(near.X, near.Y), MathF.Max(near.Z, 0f)) > MathF.Min(MathF.Min(far.X, far.Y), MathF.Min(far.Z, reach)))
                continue;
            if (box.Count == 0)
            {
                todo[left++] = box.From;
                todo[left++] = at + 1;
                continue;
            }

            for (int i = box.From; i < box.From + box.Count; i++)
            {
                if ((part != null && _faces[_order[i]].Part != part) || !Meets(_faces[_order[i]], from, ray, reach, out float t, out float u, out float v))
                    continue;
                (reach, b, c, found) = (t, u, v, _order[i]);
                if (any)
                    return found;
            }
        }

        return found;
    }

    /// <summary>Adds every face that could hide some of a flat four-cornered patch from <paramref name="eye"/>.
    /// The corners go round it. A whole patch asks once, and its points then test these few with
    /// <see cref="Hides"/>.</summary>
    public void Between(Vector3 eye, ReadOnlySpan<Vector3> corners, Vector3 normal, ICollection<int> into)
    {
        // The sides of the pyramid from the eye to the patch, each looking inwards. They count from the patch, since a far
        // eye leaves a float too little of it.
        Span<Vector3> sides = stackalloc Vector3[4];
        var middle = (corners[0] + corners[2]) / 2f;
        for (int i = 0; i < 4; i++)
        {
            var side = Vector3.Normalize(Vector3.Cross(corners[i] - eye, corners[(i + 1) & 3] - corners[i]));
            sides[i] = Vector3.Dot(side, middle - corners[i]) < 0f ? -side : side;
        }

        Span<int> todo = stackalloc int[64];
        int left = 0;
        if (_boxes.Count > 0)
            todo[left++] = 0;
        while (left > 0)
        {
            int at = todo[--left];
            var box = _boxes[at];
            if (!InFront(box.Low, box.High, corners, sides, normal, middle))
                continue;
            if (box.Count == 0)
            {
                todo[left++] = box.From;
                todo[left++] = at + 1;
                continue;
            }

            for (int i = box.From; i < box.From + box.Count; i++)
            {
                var face = _faces[_order[i]];
                var (low, high) = BoxOf(face);
                float above = MathF.Max(Vector3.Dot(face.A - middle, normal), MathF.Max(Vector3.Dot(face.A + face.AB - middle, normal), Vector3.Dot(face.A + face.AC - middle, normal)));
                if (face.Hides && above > Flush && Vector3.Dot(face.Normal, eye - face.A) > 0f && InFront(low, high, corners, sides, normal, middle))
                    into.Add(_order[i]);
            }
        }
    }

    /// <summary>Whether a face meets a ray from its front before <paramref name="reach"/> times it, not at a hole.</summary>
    public bool Hides(int f, Vector3 from, Vector3 ray, float reach) => Meets(_faces[f], from, ray, reach, out _, out _, out _);

    // Whether some of a box can lie over the patch and between the sides.
    private static bool InFront(Vector3 low, Vector3 high, ReadOnlySpan<Vector3> corners, ReadOnlySpan<Vector3> sides, Vector3 normal, Vector3 middle)
    {
        Vector3 centre = (low + high) / 2f, half = (high - low) / 2f;
        if (Vector3.Dot(centre - middle, normal) + Vector3.Dot(half, Vector3.Abs(normal)) < 0f)
            return false;
        for (int i = 0; i < sides.Length; i++)
        {
            if (Vector3.Dot(centre - corners[i], sides[i]) + Vector3.Dot(half, Vector3.Abs(sides[i])) < -1e-4f)
                return false;
        }

        return true;
    }

    private static bool Meets(PaintFace face, Vector3 from, Vector3 ray, float reach, out float t, out float b, out float c)
    {
        (t, b, c) = (0f, 0f, 0f);
        if (!face.Hides || Vector3.Dot(face.Normal, ray) >= 0f)
            return false;

        // Moller-Trumbore.
        Vector3 across = Vector3.Cross(ray, face.AC), to = from - face.A, turn = Vector3.Cross(to, face.AB);
        float det = Vector3.Dot(face.AB, across);
        if (MathF.Abs(det) < 1e-12f)
            return false;
        (t, b, c) = (Vector3.Dot(face.AC, turn) / det, Vector3.Dot(to, across) / det, Vector3.Dot(ray, turn) / det);
        return b >= -Rim && c >= -Rim && b + c <= 1f + Rim && t > 0f && t < reach && !Open(face, b, c);
    }

    private static bool Open(PaintFace face, float b, float c)
    {
        if (face.Holes is not { } holes)
            return false;
        var uv = face.Uv(b, c) * face.Unit;
        return holes.At(uv.X, uv.Y);
    }

    private static float Inverse(float v) => 1f / (MathF.Abs(v) < 1e-12f ? 1e-12f : v);

    private static bool Meet(Vector3 low, Vector3 high, Vector3 otherLow, Vector3 otherHigh) =>
        low.X <= otherHigh.X && low.Y <= otherHigh.Y && low.Z <= otherHigh.Z && high.X >= otherLow.X && high.Y >= otherLow.Y && high.Z >= otherLow.Z;

    private static (Vector3 Low, Vector3 High) BoxOf(PaintFace f)
    {
        Vector3 b = f.A + f.AB, c = f.A + f.AC;
        return (Vector3.Min(f.A, Vector3.Min(b, c)), Vector3.Max(f.A, Vector3.Max(b, c)));
    }

    private void Build(Vector3[] centres, int from, int count)
    {
        var (low, high) = BoxOf(_faces[_order[from]]);
        Vector3 least = centres[_order[from]], most = least;
        for (int i = from + 1; i < from + count; i++)
        {
            var (l, h) = BoxOf(_faces[_order[i]]);
            (low, high) = (Vector3.Min(low, l), Vector3.Max(high, h));
            (least, most) = (Vector3.Min(least, centres[_order[i]]), Vector3.Max(most, centres[_order[i]]));
        }

        int at = _boxes.Count;
        _boxes.Add((low, high, from, count));
        if (count <= Leaf)
            return;
        var wide = most - least;
        int axis = wide.X >= wide.Y && wide.X >= wide.Z ? 0 : wide.Y >= wide.Z ? 1 : 2;
        Array.Sort(_order, from, count, Comparer<int>.Create((f, g) => centres[f][axis].CompareTo(centres[g][axis])));
        Build(centres, from, count / 2);
        _boxes[at] = (low, high, _boxes.Count, 0);
        Build(centres, from + (count / 2), count - (count / 2));
    }
}
