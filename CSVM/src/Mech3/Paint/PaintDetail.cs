using System;
using System.Collections.Generic;
using System.Numerics;

namespace CSVM.Mech3.Paint;

/// <summary>What a brush for detail puts on the surface layer.</summary>
public enum PaintDetailKind
{
    Rivets,
    Line,
    Wear,
    Smooth,
}

/// <summary>
/// One stroke of a detail brush, its sizes in metres on the plane: how far it covers a place, and with which brightness.
/// Nothing here is random. Wear is a fixed pattern over the plane, and a row of rivets counts its way along the surface, over
/// any seam. The stroke's pieces have to come in order, one at a time, since the row goes on from one to the next.
/// </summary>
/// <param name="width">A rivet's or a line's width, or the brush's.</param>
/// <param name="spacing">From the middle of one rivet to the next.</param>
public sealed class PaintDetail(PaintDetailKind kind, float width, float spacing = 0.1f)
{
    // TUNE: how strongly each covers what lies below it, by eye beside the original's own rivets and lines. What worn metal
    // leaves keeps it from looking like flat grey paint.
    private const float Head = 0.8f, Rim = 0.45f, Core = 0.5f, Glint = 0.3f, Bare = 0.95f;

    // TUNE: the grey of bare metal, how far its mottling and its scratches go, and the grey where the paint breaks off. Metal
    // with half of the next two has to stay within 255.
    private const float Metal = 138f, Mottle = 50f, Scratch = 70f, Broken = 20f;

    // TUNE: the part of the plane's grain at which a flake size is gone, and the width in grains of the thinnest scratch. Higher
    // values look blurred on a plane with coarse textures, and lower ones ask for detail under a texel.
    private const float Fade = 0.25f, Thinnest = 0.9f;

    // TUNE: the sizes in metres of the wear's flakes, coarse to fine.
    private static readonly (float Size, float Share)[] Flakes = { (0.06f, 0.5f), (0.025f, 0.3f), (0.01f, 0.2f) };

    // TUNE: the width and the length in metres of the scratches in the metal, which run as the wind and the cloth leave them.
    private static readonly (float Width, float Length) Scratches = (0.007f, 0.12f);

    // A line's light edge lies on the side that looks this way. It is along no axis, so no usual line has both sides alike.
    private static readonly Vector3 Light = new(0.2f, 1f, -0.5f);

    private float _next;

    public float Width { get; } = width;

    /// <summary>Whether it has a brightness for each texel. Else all of the stroke has the brush's.</summary>
    public bool HasValues => kind != PaintDetailKind.Smooth;

    /// <summary>The metres from its way past which it covers nothing on texels of this size.</summary>
    /// <param name="grain">The plane's <see cref="PaintedPlane.Grain"/>.</param>
    internal float Reach(float texel, float grain) => kind switch
    {
        PaintDetailKind.Wear => (MathF.Max(Width, grain) / 2f) + texel,
        PaintDetailKind.Smooth => (MathF.Max(Width, texel) / 2f) + texel,
        _ => (MathF.Max(Width, texel) * 1.5f) + (2f * texel),
    };

    /// <summary>Where it marks along the next piece of its way. For rivets those are the places of the heads.</summary>
    internal List<(Vector3 From, Vector3 To)> Marks(List<(Vector3 From, Vector3 To)> way)
    {
        if (kind != PaintDetailKind.Rivets)
        {
            return way;
        }

        var heads = new List<(Vector3 From, Vector3 To)>();
        foreach (var (from, to) in way)
        {
            float length = Vector3.Distance(from, to);
            for (; _next <= length; _next += MathF.Max(spacing, 1e-3f))
            {
                var head = length > 0f ? Vector3.Lerp(from, to, _next / length) : from;
                heads.Add((head, head));
            }

            _next -= length;
        }

        return heads;
    }

    /// <summary>The share of a place it covers, and how bright it is there.</summary>
    /// <param name="off">The way to the place from the nearest point of the marks.</param>
    /// <param name="beyond">Whether that point is an end.</param>
    /// <param name="normal">Which way the surface looks there.</param>
    /// <param name="grain">The plane's <see cref="PaintedPlane.Grain"/>. ⚠ Wear takes every size from it and none from
    /// <paramref name="texel"/>, or its look changes from one texture to the next.</param>
    internal (float Amount, byte Value) At(Vector3 place, Vector3 off, bool beyond, float texel, Vector3 normal, float grain)
    {
        float far = off.Length(), half = Width / 2f;
        float Disc(float radius) => Math.Clamp(((radius - far) / texel) + 0.5f, 0f, 1f);
        switch (kind)
        {
            case PaintDetailKind.Rivets:
                // Never so small that a head between four texels is lost.
                float head = MathF.Max(half * 0.65f, texel * 0.7f), inner = Disc(head);
                return Stronger(Head * inner, Rim * (Disc(MathF.Max(half, head + (texel / 2f))) - inner));
            case PaintDetailKind.Line:
                half = MathF.Max(half, texel / 2f);
                float core = Disc(half), edge = beyond || Vector3.Dot(off, Light) <= 0f ? 0f : Disc(half + MathF.Max(half, texel * 0.75f)) - core;
                return Stronger(Glint * edge, Core * core);
            case PaintDetailKind.Wear:
                half = MathF.Max(half, grain / 2f);
                float flakes = far < half ? Flaked(place, grain) : 0f, worn = Math.Clamp(((1.2f * (1f - (far / half))) + flakes - 1f) / 0.2f, 0f, 1f);
                if (worn == 0f)
                {
                    return (0f, 0);
                }

                // The grey and the cover both rise with the wear alone. Else a later piece of the stroke could leave the edge an
                // earlier one had there.
                float metal = Metal + (Mottle * (flakes - 0.5f)) + (Scratch * (Scratched(place, normal, grain) - 0.5f));
                return (Bare * MathF.Sqrt(worn), (byte)float.Lerp(Broken, metal, worn * worn * (3f - (2f * worn))));
            default:
                float soft = Math.Clamp((half + (texel / 2f) - far) / MathF.Max(texel, half / 2f), 0f, 1f);
                return (soft * soft * (3f - (2f * soft)), 0);
        }
    }

    private static (float Amount, byte Value) Stronger(float light, float dark) => light > dark ? (light, (byte)255) : (dark, (byte)0);

    // From 0 to 1, about even, the same at one place always. Flakes fade out as they near the grain, the coarsest never.
    private static float Flaked(Vector3 place, float grain)
    {
        float sum = 0f, power = 0f;
        foreach (var (size, share) in Flakes)
        {
            float shown = size == Flakes[0].Size ? share : share * Math.Clamp((size / grain) - Fade, 0f, 1f);
            if (shown > 0f)
            {
                sum += shown * (Noise(place / size) - 0.5f);
                power += shown * shown;
            }
        }

        // Blended values crowd around the middle, the more of them the closer.
        return Math.Clamp((sum * 1.23f / MathF.Sqrt(power)) + 0.5f, 0f, 1f);
    }

    // From 0 to 1. The scratches run along the plane, and down an edge that faces the wind. So they lie in every surface, and go on
    // from the wing onto its edge. On the sides they are thin in height, elsewhere in span.
    private static float Scratched(Vector3 place, Vector3 normal, float grain)
    {
        bool side = MathF.Abs(normal.X) > MathF.Max(MathF.Abs(normal.Y), MathF.Abs(normal.Z));
        float width = MathF.Max(Scratches.Width, grain * Thinnest);
        var sizes = side ? new Vector3(Scratches.Length, width, Scratches.Length) : new Vector3(width, Scratches.Length, Scratches.Length);
        return Noise(place / sizes);
    }

    // From 0 to 1, with a new value at each whole place and blended between them.
    private static float Noise(Vector3 at)
    {
        var cell = new Vector3(MathF.Floor(at.X), MathF.Floor(at.Y), MathF.Floor(at.Z));
        var t = at - cell;
        t = t * t * ((Vector3.One * 3f) - (2f * t));
        float sum = 0f;
        for (int i = 0; i < 8; i++)
        {
            int x = i & 1, y = (i >> 1) & 1, z = i >> 2;
            float weight = (x == 0 ? 1f - t.X : t.X) * (y == 0 ? 1f - t.Y : t.Y) * (z == 0 ? 1f - t.Z : t.Z);
            sum += weight * Dice((int)cell.X + x, (int)cell.Y + y, (int)cell.Z + z);
        }

        return sum;
    }

    private static float Dice(int x, int y, int z)
    {
        uint h = unchecked(((uint)x * 0x8da6b343u) ^ ((uint)y * 0xd8163841u) ^ ((uint)z * 0xcb1ab31fu));
        h = unchecked((h ^ (h >> 15)) * 0x2c1b3c6du);
        h = unchecked((h ^ (h >> 12)) * 0x297a2d39u);
        return (h ^ (h >> 15)) / (float)uint.MaxValue;
    }
}
