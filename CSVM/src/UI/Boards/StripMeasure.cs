using System;

namespace CSVM.UI.Boards;

/// <summary>What one frame of a board's art measures. A strip stacks its frames, so the file's
/// height is divided by their count.</summary>
internal static class StripMeasure
{
    // A plaque whose art the measurer cannot see. The briefing's brief_button1 is mission art
    // under extracted/rimage, 196x32 in the shipped file. Every other plaque is a rof strip.
    private const float BriefPlaqueWidth = 196f;
    private const float BriefPlaqueHeight = 32f;

    // The roster's CONTINUE strip, the size a plaque falls back to where its own file is missing.
    private const float FallbackPlaqueWidth = 113f;
    private const float FallbackPlaqueHeight = 34f;

    /// <summary>A strip's one-frame size from the measurer, or the fallback when the file is not
    /// there.</summary>
    internal static (float Width, float Height) StripSize(
        BoardArt? art, Func<string, (int Width, int Height)?> measure, float fallbackWidth, float fallbackHeight)
    {
        if (art == null || measure(art.Name) is not { } size)
        {
            return (fallbackWidth, fallbackHeight);
        }

        return (size.Width, (float)Math.Floor(size.Height / (float)Math.Max(1, art.Frames)));
    }

    /// <summary>A plaque's one-frame size. A rof bitmap is measured as a strip, and the briefing's
    /// rimage plaque takes its shipped size. The roster's CONTINUE strip is the fallback.</summary>
    internal static (float Width, float Height) PlaqueSizeOf(BoardArt art, Func<string, (int Width, int Height)?> measure)
    {
        if (art.Library == BoardArtLibrary.Rimage)
        {
            return (BriefPlaqueWidth, BriefPlaqueHeight);
        }

        return StripSize(art, measure, FallbackPlaqueWidth, FallbackPlaqueHeight);
    }
}
