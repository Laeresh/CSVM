using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// A tooltip drawn as a luggage tag tied to a point on an Original screen. The card is the
/// scrapbook's own paper with a shadow and an outline. Its eyelet faces the point, and a string runs
/// from the eyelet to the point. Its first line is bold. It stands right of the point, or
/// left where it would pass the bounds' right edge, and is kept inside the bounds. Any page names
/// the point, its lines and the area it must stay in; the map's port pins are the first user.
/// </summary>
internal static class OriginalTooltip
{
    private const float Pad = 6f;
    private const float EyeletRoom = 12f;
    private const float Eyelet = 7f;
    private const float Gap = 24f;

    // A composer cannot measure text, so a line's width is estimated from this share of the size.
    private const float CharShare = 0.55f;

    // Plain paper off the scrapbook's right page, stretched to the tag.
    private static readonly BoardArt Paper = new(BoardArtLibrary.Ui, OriginalCareerScreen.Background);
    private static readonly BoardCrop PaperCrop = new(470f, 200f, 220f, 140f);
    private static readonly BoardTint Ink = new(40, 28, 20);

    /// <summary>The tag for <paramref name="lines"/> tied to (<paramref name="x"/>, <paramref name="y"/>),
    /// inside <paramref name="bounds"/>. The string goes on the strokes, under every overlay; the
    /// tag goes on the overlays, so a dialog raised later covers it.</summary>
    public static void Compose(
        BoardLayers layers, float x, float y, IReadOnlyList<string> lines, float size, (float X, float Y, float Width, float Height) bounds)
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
        bool right = x + Gap + width <= bounds.X + bounds.Width;
        float left = right ? x + Gap : x - Gap - width;
        float top = Math.Clamp(y - Gap, bounds.Y, Math.Max(bounds.Y, bounds.Y + bounds.Height - height));

        // The eyelet on the end facing the point, with the string tied through it.
        float eyeX = right ? left + (EyeletRoom / 2f) : left + width - (EyeletRoom / 2f);
        float eyeY = top + (Eyelet / 2f) + Pad;
        layers.Strokes.Add(new BoardStroke(x, y, eyeX, eyeY, 150, 118, 72));
        layers.Strokes.Add(new BoardStroke(x, y + 1f, eyeX, eyeY + 1f, 110, 84, 50));

        layers.Overlays.Add(new BoardPanel(
            new[] { new BoardFill(left + 3f, top + 3f, width, height, 0, 0, 0, 0.35f) },
            new[] { new BoardPicture(Paper, left, top, Width: width, Height: height, Crop: PaperCrop) },
            Array.Empty<BoardLine>()));
        float textX = right ? left + EyeletRoom + Pad : left + Pad;
        layers.Overlays.Add(new BoardPanel(
            new[]
            {
                new BoardFill(left, top, width, height, 84, 58, 38, Border: true),
                new BoardFill(eyeX - (Eyelet / 2f), eyeY - (Eyelet / 2f), Eyelet, Eyelet, 200, 176, 128),
                new BoardFill(eyeX - (Eyelet / 2f), eyeY - (Eyelet / 2f), Eyelet, Eyelet, 84, 58, 38, Border: true),
                new BoardFill(eyeX - 1.5f, eyeY - 1.5f, 3f, 3f, 40, 28, 20),
            },
            Array.Empty<BoardPicture>(),
            lines.Select((l, i) => new BoardLine(l, textX, top + Pad + (i * pitch), 0f, size, BoardInk.Row, Bold: i == 0, Colour: Ink)).ToList()));
    }
}
