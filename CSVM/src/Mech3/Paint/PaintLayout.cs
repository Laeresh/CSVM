using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>
/// Where on a plane a skin's texels show, as a few points. Each is a place in the texture and the place in the model's rest
/// frame that shows it. A job wears a skin with one only on a model that shows those texels there. Form and
/// tolerance: docs/formats/paint-jobs.md, "The layout of a skin".
/// ⚠ Saved jobs hold the points. They may be chosen another way, but their numbers keep their meaning.
/// </summary>
public sealed class PaintLayout
{
    /// <summary>How many points a layout has.</summary>
    public const int Points = 64;

    /// <summary>The numbers of one point: the column and row in parts of <see cref="Parts"/>, then x, y and z in centimetres.</summary>
    public const int PerPoint = 5;

    /// <summary>The parts a side of the texture is counted in.</summary>
    public const int Parts = 4096;

    /// <summary>The furthest a point lies from the plane's own origin along an axis, in centimetres.</summary>
    public const int Reach = 10000;

    // How far from its place in metres a texel may show, and the share of points that have to.
    private const float Off = 0.2f;
    private const float Share = 0.85f;

    // A point stands out from its face by this much, in metres, which tells the two sides of a thin wing apart.
    private const float Lift = 0.1f;

    // A face with less texture than this, in texture units squared, shows no texel at a place of its own.
    private const float Line = 1e-9f;

    private readonly int[] _numbers;

    private PaintLayout(int[] numbers) => _numbers = numbers;

    /// <summary>Gets <see cref="Points"/> times <see cref="PerPoint"/> whole numbers.</summary>
    public IReadOnlyList<int> Numbers => _numbers;

    /// <summary>The layout of one texture's triangles, or null where none has a place in it. The points are spread by area.</summary>
    public static PaintLayout? Of(IReadOnlyList<PaintTriangle> triangles)
    {
        var faces = triangles.Where(HasTexels).ToList();
        if (faces.Count == 0)
            return null;
        float whole = faces.Sum(f => f.Normal.Length()), past = faces[0].Normal.Length();
        var numbers = new int[Points * PerPoint];
        int at = 0;
        for (int i = 0; i < Points; i++)
        {
            while (past < (i + 0.5f) / Points * whole && at + 1 < faces.Count)
                past += faces[++at].Normal.Length();

            // An even spread over the face, the same on every machine.
            var t = faces[at];
            float edge = MathF.Sqrt(Fraction(i * 0.754877666)), along = Fraction(i * 0.569840296);
            float b = edge * (1f - along), c = edge * along;
            var uv = (t.Ua + ((t.Ub - t.Ua) * b) + ((t.Uc - t.Ua) * c)) * Parts;
            var place = (t.A + ((t.B - t.A) * b) + ((t.C - t.A) * c) + Out(t)) * 100f;
            int n = i * PerPoint;
            (numbers[n], numbers[n + 1]) = (Mathf.PosMod(Mathf.RoundToInt(uv.X), Parts), Mathf.PosMod(Mathf.RoundToInt(uv.Y), Parts));
            for (int axis = 0; axis < 3; axis++)
                numbers[n + 2 + axis] = Math.Clamp(Mathf.RoundToInt(place[axis]), -Reach, Reach);
        }

        return new PaintLayout(numbers);
    }

    /// <summary>The layout a file holds, or null where its numbers are no layout.</summary>
    public static PaintLayout? Read(int[] numbers) =>
        numbers.Length == Points * PerPoint && !numbers.Where((n, i) => i % PerPoint < 2 ? n is < 0 or >= Parts : Math.Abs((long)n) > Reach).Any()
            ? new PaintLayout(numbers) : null;

    /// <summary>Whether a model with these triangles shows the layout's texels where it says, so paint made for one is right on
    /// the other.</summary>
    public bool Fits(IReadOnlyList<PaintTriangle> triangles) => Fitting(triangles, Off) >= Share;

    /// <summary>The share of points a model with these triangles shows within <paramref name="off"/> metres of their place.</summary>
    internal float Fitting(IReadOnlyList<PaintTriangle> triangles, float off)
    {
        var faces = triangles.Where(HasTexels).SelectMany(t => t.TwoSided ? new[] { t, t.Reversed } : new[] { t }).Select(t => (Face: t, Out: Out(t))).ToList();
        int held = 0;
        for (int i = 0; i < _numbers.Length; i += PerPoint)
        {
            var uv = new Vector2(_numbers[i], _numbers[i + 1]) / Parts;
            var place = new Vector3(_numbers[i + 2], _numbers[i + 3], _numbers[i + 4]) / 100f;
            held += faces.Exists(f => SkinSurfaces.Shown(f.Face, uv, place - f.Out) <= off) ? 1 : 0;
        }

        return held / (float)Points;
    }

    private static bool HasTexels(PaintTriangle t) => MathF.Abs((t.Ub - t.Ua).Cross(t.Uc - t.Ua)) > Line && t.Normal.LengthSquared() > 1e-12f;

    private static Vector3 Out(in PaintTriangle t) => t.Normal.Normalized() * Lift;

    private static float Fraction(double x) => (float)(x - Math.Floor(x));
}
