using System;

namespace CSVM.UI.Paint;

/// <summary>
/// A plane's picture in the form of the paint screen's own art, so that any three colours can go on it later. It is a mask for
/// each colour, drawn in turn, and a plate over them. The four come from four pictures of the plane, one all in black and one with each
/// slot white. That works because a paint colour enters every step of the paint linearly. Engine-free.
/// </summary>
internal static class PaintPlates
{
    /// <summary>The plate and the three masks, as RGBA8 with straight alpha. The pictures are RGBA8 with their colours already
    /// multiplied by their alpha, <paramref name="white"/> by slot.</summary>
    public static byte[][] Of(byte[] black, byte[][] white)
    {
        var plates = new[] { new byte[black.Length], new byte[black.Length], new byte[black.Length], new byte[black.Length] };
        Span<float> share = stackalloc float[3];
        for (int i = 0; i < black.Length; i += 4)
        {
            float sum = 0f, shown = black[i + 3] / 255f;
            for (int slot = 0; slot < 3; slot++)
            {
                int light = 0;
                for (int c = 0; c < 3; c++)
                {
                    light += white[slot][i + c] - black[i + c];
                }

                share[slot] = Math.Clamp(light / 765f, 0f, 1f);
                sum += share[slot];
            }

            // The plate hides what no colour reaches. The masks under it share the rest, the last one drawn first served.
            float plate = Math.Clamp(shown - sum, 0f, 1f), left = 1f - plate;
            for (int slot = 2; slot >= 0; slot--)
            {
                plates[slot + 1][i + 3] = Whole(left <= 0f ? 0f : share[slot] / left);
                left -= share[slot];
            }

            for (int c = 0; c < 3 && plate > 0f; c++)
            {
                plates[0][i + c] = Whole(black[i + c] / 255f / plate);
            }

            plates[0][i + 3] = Whole(plate);
        }

        return plates;
    }

    private static byte Whole(float value) => (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
}
