using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// A tooltip drawn as a luggage tag tied to a point on an Original screen. The card is the
/// scrapbook's own paper with a shadow and an outline. Its eyelet faces the point, and a string sags
/// from the eyelet to the point. Its first line is bold. It stands right of the point, or
/// left where it would pass the bounds' right edge, and is kept inside the bounds. A page names the
/// point, its lines and the area; the contract board's tag also hangs on its own pin.
/// </summary>
internal static class OriginalTooltip
{
    private const float Pad = 6f;
    private const float EyeletRoom = 12f;
    private const float Eyelet = 7f;
    private const float Gap = 24f;
    private const float PinHead = 9f;

    // The string's sag: a share of its span across, never less than a few pixels, over a curve of segments.
    private const float SagShare = 0.25f;
    private const float MinSag = 4f;
    private const int ThreadSegments = 12;

    // A composer cannot measure text, so a line's width is estimated from this share of the size.
    private const float CharShare = 0.55f;

    // Plain paper off the scrapbook's right page, stretched to the tag.
    private static readonly BoardArt Paper = new(BoardArtLibrary.Ui, OriginalCareerScreen.Background);
    private static readonly BoardCrop PaperCrop = new(470f, 200f, 220f, 140f);
    private static readonly BoardTint Ink = new(40, 28, 20);

    /// <summary>The tag for <paramref name="lines"/> tied to (<paramref name="x"/>, <paramref name="y"/>),
    /// inside <paramref name="bounds"/>. The string goes on the strokes, under every overlay; the
    /// tag goes on the overlays, so a dialog raised later covers it. A <paramref name="pinned"/> tag
    /// hangs on a pin through its eyelet, for a point that has no pin of its own.</summary>
    public static void Compose(
        BoardLayers layers, float x, float y, IReadOnlyList<string> lines, float size, (float X, float Y, float Width, float Height) bounds,
        bool pinned = false)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return;
        }

        float pitch = size + 3f;
        float width = (lines.Max(l => l.Length) * size * CharShare) + (2f * Pad) + EyeletRoom;
        float height = (lines.Count * pitch) + (2f * Pad);
        // A pinned tag stands twice as far out with its top level with the point, so its longer
        // thread droops between them.
        float gap = pinned ? 2f * Gap : Gap;
        bool right = x + gap + width <= bounds.X + bounds.Width;
        float left = Math.Clamp(right ? x + gap : x - gap - width, bounds.X, Math.Max(bounds.X, bounds.X + bounds.Width - width));
        float top = Math.Clamp(pinned ? y : y - Gap, bounds.Y, Math.Max(bounds.Y, bounds.Y + bounds.Height - height));

        // The eyelet on the end facing the point, with the string tied through it.
        float eyeX = right ? left + (EyeletRoom / 2f) : left + width - (EyeletRoom / 2f);
        float eyeY = top + (Eyelet / 2f) + Pad;
        Thread(layers, x, y, eyeX, eyeY);

        layers.Overlays.Add(new BoardPanel(
            new[] { new BoardFill(left + 3f, top + 3f, width, height, 0, 0, 0, 0.35f) },
            new[] { new BoardPicture(Paper, left, top, Width: width, Height: height, Crop: PaperCrop) },
            Array.Empty<BoardLine>()));
        float textX = right ? left + EyeletRoom + Pad : left + Pad;
        var fills = new List<BoardFill>
        {
            new(left, top, width, height, 84, 58, 38, Border: true),
            new(eyeX - (Eyelet / 2f), eyeY - (Eyelet / 2f), Eyelet, Eyelet, 200, 176, 128),
            new(eyeX - (Eyelet / 2f), eyeY - (Eyelet / 2f), Eyelet, Eyelet, 84, 58, 38, Border: true),
            new(eyeX - 1.5f, eyeY - 1.5f, 3f, 3f, 40, 28, 20),
        };
        if (pinned)
        {
            // A red pin head over the eyelet with a glint, the map's pin colour.
            fills.Add(new BoardFill(eyeX - (PinHead / 2f), eyeY - (PinHead / 2f), PinHead, PinHead, 170, 28, 24));
            fills.Add(new BoardFill(eyeX - (PinHead / 2f), eyeY - (PinHead / 2f), PinHead, PinHead, 90, 12, 10, Border: true));
            fills.Add(new BoardFill(eyeX - 2.5f, eyeY - 2.5f, 2f, 2f, 245, 170, 160));
        }

        layers.Overlays.Add(new BoardPanel(
            fills,
            Array.Empty<BoardPicture>(),
            lines.Select((l, i) => new BoardLine(l, textX, top + Pad + (i * pitch), 0f, size, BoardInk.Row, Bold: i == 0, Colour: Ink)).ToList()));
    }

    // The string from the point to the eyelet, a quadratic curve sagging below the chord by a share of
    // its span across. A string hanging nearly straight down barely sags. It is drawn twice for a
    // shadowed cord.
    private static void Thread(BoardLayers layers, float x, float y, float eyeX, float eyeY)
    {
        float sag = Math.Max(MinSag, SagShare * Math.Abs(eyeX - x));
        float midX = (x + eyeX) / 2f, midY = ((y + eyeY) / 2f) + sag;
        float px = x, py = y;
        for (int i = 1; i <= ThreadSegments; i++)
        {
            float t = i / (float)ThreadSegments, u = 1f - t;
            float qx = (u * u * x) + (2f * u * t * midX) + (t * t * eyeX);
            float qy = (u * u * y) + (2f * u * t * midY) + (t * t * eyeY);
            layers.Strokes.Add(new BoardStroke(px, py, qx, qy, 150, 118, 72));
            layers.Strokes.Add(new BoardStroke(px, py + 1f, qx, qy + 1f, 110, 84, 50));
            (px, py) = (qx, qy);
        }
    }
}
