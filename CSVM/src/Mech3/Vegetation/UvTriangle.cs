using System;
using Godot;

namespace CSVM.Mech3.Vegetation;

/// <summary>Why <see cref="UvTriangle.Build"/> refused a triangle. The two faults are
/// independent. A fan or strip artifact of an n-gon with repeated or collinear corners has
/// zero WORLD area. Its UV area is perfectly ordinary, so a UV-area guard alone lets it through.
/// Its map collapses both axes onto a line, and a row of trees stands along that line. There are
/// 1,655 of them on C1's <c>terpat02</c> alone.</summary>
public enum UvTriangleFault
{
    /// <summary>The triangle has world-space area but no invertible UV map.</summary>
    ZeroUvArea,

    /// <summary>The triangle's three world vertices are collinear or coincident.</summary>
    ZeroWorldArea,
}

/// <summary>A world triangle the templates stamp though no polygon draws it (<c>ClutterBuilder.TemplateGround</c>). It carries the
/// texture a template keys on, its corners and UVs, and the node whose stamps hide with it.</summary>
public readonly record struct TemplateTriangle(string Texture, Vector3 A, Vector3 B, Vector3 C, Vector2 UvA, Vector2 UvB, Vector2 UvC, int Owner);

/// <summary>One world triangle as the original's stamper sees it. It holds the integer UV lattice its
/// texture coordinates span, a containment test in UV space, and the affine map back to the world.
/// ⚠ Keep everything double and round exactly once, in <see cref="World"/>. A float
/// intermediate moves a tree by an ulp, which is enough to move a forest golden.
/// ⚠ Never reuse one triangle's map for the next. Neighbouring triangles of one polygon carry
/// different UV frames, so that is a wrong answer rather than an optimisation.</summary>
public sealed class UvTriangle
{
    // Below this the world triangle is a sliver with no usable plane: 1e-4 m² is a square 1 cm on
    // a side. The artifacts this catches are exactly zero-area, not merely small.
    private const double MinWorldArea2 = 1e-8;

    // Likewise in UV space, where the quantity is the map's determinant.
    private const double MinUvArea2 = 1e-12;

    private readonly double _u0, _v0, _u1, _v1, _u2, _v2;
    private readonly double _p0X, _p0Y, _p0Z;
    private readonly double _aX, _aY, _aZ;   // world displacement per +1 U
    private readonly double _bX, _bY, _bZ;   // world displacement per +1 V
    private readonly double _sign;           // the UV winding, for the edge test

    private UvTriangle(Vector3 a, Vector2 uva, Vector2 uvb, Vector2 uvc,
        double[] axisU, double[] axisV, double det)
    {
        _u0 = uva.X;
        _v0 = uva.Y;
        _u1 = uvb.X;
        _v1 = uvb.Y;
        _u2 = uvc.X;
        _v2 = uvc.Y;
        _p0X = a.X;
        _p0Y = a.Y;
        _p0Z = a.Z;
        _aX = axisU[0];
        _aY = axisU[1];
        _aZ = axisU[2];
        _bX = axisV[0];
        _bY = axisV[1];
        _bZ = axisV[2];
        _sign = det > 0 ? 1.0 : -1.0;
        LowU = Math.Min(_u0, Math.Min(_u1, _u2));
        HighU = Math.Max(_u0, Math.Max(_u1, _u2));
        LowV = Math.Min(_v0, Math.Min(_v1, _v2));
        HighV = Math.Max(_v0, Math.Max(_v1, _v2));
        MinU = (int)Math.Floor(LowU);
        MaxU = (int)Math.Floor(HighU);
        MinV = (int)Math.Floor(LowV);
        MaxV = (int)Math.Floor(HighV);
    }

    /// <summary>The UV bounding box, unrounded.</summary>
    public double LowU { get; }

    /// <inheritdoc cref="LowU"/>
    public double HighU { get; }

    /// <inheritdoc cref="LowU"/>
    public double LowV { get; }

    /// <inheritdoc cref="LowU"/>
    public double HighV { get; }

    /// <summary>The UV bounding box floored to integers (step 4), inclusive on both ends.</summary>
    public int MinU { get; }

    /// <inheritdoc cref="MinU"/>
    public int MaxU { get; }

    /// <inheritdoc cref="MinU"/>
    public int MinV { get; }

    /// <inheritdoc cref="MinU"/>
    public int MaxV { get; }

    /// <summary>Integer lattice cells the walk would visit. <c>long</c> because a corrupt UV
    /// array could overflow an <c>int</c> before the caller's bound ever saw it.</summary>
    public long CellCount => ((long)MaxU - MinU + 1) * ((long)MaxV - MinV + 1);

    /// <summary>World displacement per +1 of U. Public for the test that pins
    /// the worked example; the walk uses <see cref="World"/>.</summary>
    public Vector3 AxisU => new((float)_aX, (float)_aY, (float)_aZ);

    /// <summary>World displacement per +1 of V.</summary>
    public Vector3 AxisV => new((float)_bX, (float)_bY, (float)_bZ);

    /// <summary>The ground one texture repeat covers on this triangle's plane, in m².</summary>
    public double RepeatArea
    {
        get
        {
            double x = (_aY * _bZ) - (_aZ * _bY), y = (_aZ * _bX) - (_aX * _bZ), z = (_aX * _bY) - (_aY * _bX);
            return Math.Sqrt((x * x) + (y * y) + (z * z));
        }
    }

    /// <summary>Null when the triangle is degenerate in either space, with
    /// <paramref name="fault"/> saying which. The caller counts both, because they are
    /// different defects in the source mesh and netting them hides one.</summary>
    public static UvTriangle? Build(Vector3 a, Vector3 b, Vector3 c,
        Vector2 uva, Vector2 uvb, Vector2 uvc, out UvTriangleFault fault)
    {
        double[] e1 = { b.X - (double)a.X, b.Y - (double)a.Y, b.Z - (double)a.Z };
        double[] e2 = { c.X - (double)a.X, c.Y - (double)a.Y, c.Z - (double)a.Z };
        double[] n = Cross(e1, e2);
        if ((n[0] * n[0]) + (n[1] * n[1]) + (n[2] * n[2]) < MinWorldArea2)
        {
            fault = UvTriangleFault.ZeroWorldArea;
            return null;
        }

        double du1 = uvb.X - (double)uva.X, dv1 = uvb.Y - (double)uva.Y;
        double du2 = uvc.X - (double)uva.X, dv2 = uvc.Y - (double)uva.Y;
        double det = (du1 * dv2) - (du2 * dv1);
        if (Math.Abs(det) < MinUvArea2)
        {
            fault = UvTriangleFault.ZeroUvArea;
            return null;
        }

        // Solve A·du1 + B·dv1 = e1 and A·du2 + B·dv2 = e2 for the two world axes. This is
        // the same map step 7 builds, written as a 2×2 inverse rather than a ray-cast.
        var axisU = new double[3];
        var axisV = new double[3];
        for (int k = 0; k < 3; k++)
        {
            axisU[k] = ((e1[k] * dv2) - (e2[k] * dv1)) / det;
            axisV[k] = ((e2[k] * du1) - (e1[k] * du2)) / det;
        }

        fault = UvTriangleFault.ZeroUvArea;   // unused on the success path
        return new UvTriangle(a, uva, uvb, uvc, axisU, axisV, det);
    }

    /// <summary>Step 6: the three edge cross-products in UV space, on the side the triangle's
    /// own winding calls inside.
    /// ⚠ Keep this strict on the edge, matching the original. A candidate on the diagonal two
    /// triangles share must be claimed by neither; an inclusive test double-stamps it.
    /// ⚠ Keep it in double. A float32 boundary evaluation produces off-by-one instances in
    /// C5.</summary>
    public bool Contains(double u, double v)
    {
        double w0 = (((_u1 - _u0) * (v - _v0)) - ((_v1 - _v0) * (u - _u0))) * _sign;
        double w1 = (((_u2 - _u1) * (v - _v1)) - ((_v2 - _v1) * (u - _u1))) * _sign;
        double w2 = (((_u0 - _u2) * (v - _v2)) - ((_v0 - _v2) * (u - _u2))) * _sign;
        return w0 > 0 && w1 > 0 && w2 > 0;
    }

    /// <summary>Step 7: the world position at a texture coordinate. The single rounding of
    /// the whole walk happens here.</summary>
    public Vector3 World(double u, double v)
    {
        double du = u - _u0, dv = v - _v0;
        return new Vector3(
            (float)(_p0X + (_aX * du) + (_bX * dv)),
            (float)(_p0Y + (_aY * du) + (_bY * dv)),
            (float)(_p0Z + (_aZ * du) + (_bZ * dv)));
    }

    /// <summary>The cross product in double, rounded nowhere.</summary>
    internal static double[] Cross(double[] p, double[] q) => new[]
    {
        (p[1] * q[2]) - (p[2] * q[1]),
        (p[2] * q[0]) - (p[0] * q[2]),
        (p[0] * q[1]) - (p[1] * q[0]),
    };
}
