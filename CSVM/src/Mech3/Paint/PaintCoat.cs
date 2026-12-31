using System;

namespace CSVM.Mech3.Paint;

/// <summary>
/// What a layer has to put over a texel so that it shows a wanted one. A job may hold no original texel, and a finished texel
/// made by a soft brush is mostly the original one. So the coat is the least one: the purest colour at the lowest opacity.
/// Only where the wanted texels are flat over detail of the original are they the painter's own, and taken whole.
/// Engine-free. Rule and reasons: docs/formats/paint-jobs.md, "Layers edited in another program".
/// </summary>
internal static class PaintCoat
{
    /// <summary>A difference of up to this many of 255 is nobody's paint.</summary>
    public const int Tolerance = 4;

    // TUNE: the wanted texels count as flat where they vary by less than this share of what lies under them.
    private const int Flat = 8;

    /// <summary>How far two texels are apart, each colour counted by its alpha, since a transparent one has none.</summary>
    public static int Apart(ReadOnlySpan<byte> one, ReadOnlySpan<byte> other)
    {
        int most = Math.Abs(one[3] - other[3]);
        for (int c = 0; c < 3; c++)
        {
            most = Math.Max(most, Math.Abs((one[c] * one[3]) - (other[c] * other[3])) / 255);
        }

        return most;
    }

    /// <summary>Whether the wanted texels are the painter's own rather than the original's under some paint.</summary>
    /// <param name="under">How far the texels below vary around this one.</param>
    public static bool IsOwn(int wanted, int under) => wanted * Flat < under;

    /// <summary>The coat that turns <paramref name="under"/> into <paramref name="goal"/>, to within rounding, and how much of
    /// the artwork below goes first. Nothing where the two are the same within <see cref="Tolerance"/>.</summary>
    /// <param name="under">The texel below the layer. Its alpha is 255 but for artwork.</param>
    /// <param name="own">Takes the goal whole, as <see cref="IsOwn"/> says.</param>
    public static byte Of(PaintLayer layer, ReadOnlySpan<byte> under, ReadOnlySpan<byte> goal, bool own, Span<byte> coat)
    {
        coat[..4].Clear();
        if (Apart(under, goal) <= Tolerance)
        {
            return 0;
        }

        if (layer == PaintLayer.Paint && (goal[3] == 0 || under[3] == 0 || own))
        {
            if (goal[3] > 0)
            {
                goal[..4].CopyTo(coat);
            }

            return under[3] == 0 || goal[3] == 255 ? (byte)0 : (byte)255;
        }

        if (own)
        {
            goal[..4].CopyTo(coat);
            return 0;
        }

        // The most of the texel below that may stay: no colour of the coat can be under 0 or over 255.
        double stays = 1;
        for (int c = 0; c < 3; c++)
        {
            stays = Math.Min(stays, Stays(under[c], goal[c]));
        }

        if (layer == PaintLayer.Zones)
        {
            // The share without paint is a fourth amount. With it the coat's own amounts sum to 255 at most.
            stays = Math.Min(stays, Stays(Math.Max(0, 255 - under[0] - under[1] - under[2]), Math.Max(0, 255 - goal[0] - goal[1] - goal[2])));
        }

        int erased = 0, left = 255, alpha = 255 - (int)(stays * 255);
        if (layer == PaintLayer.Paint)
        {
            // Of the goal's opacity this much is the artwork's. Thinner artwork may be needed for that.
            double whole = goal[3] / 255.0, kept = whole * stays, art = kept > 0 ? kept / (1 - whole + kept) : 0;
            erased = Math.Max(0, 255 - (int)Math.Round(art * 255 * 255 / under[3]));
            left = PlanePainter.Div255(under[3] * (255 - erased));
            if (left < 255)
            {
                alpha = Math.Clamp(255 - (int)Math.Round((255 - goal[3]) * 255.0 / (255 - left)), 0, 255);
            }
        }

        if (alpha == 0)
        {
            return (byte)erased;
        }

        int over = alpha * 255, below = (255 - alpha) * left;
        for (int c = 0; c < 3; c++)
        {
            coat[c] = (byte)Math.Clamp((int)Math.Round(((goal[c] * (double)(over + below)) - (under[c] * (double)below)) / over), 0, 255);
        }

        coat[3] = (byte)alpha;
        return (byte)erased;
    }

    private static double Stays(int under, int goal) =>
        goal < under ? goal / (double)under : goal > under ? (255 - goal) / (double)(255 - under) : 1;
}
