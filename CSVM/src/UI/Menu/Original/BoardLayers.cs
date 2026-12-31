using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>The layers one Original screen is composed into, the eight lists a
/// <see cref="ComposedBoard"/> is built out of. Every composer takes this one collector rather
/// than the same eight parameters in an order of its own. A composer adds to the layer its shape
/// belongs to by name, so no argument order can move a shape between layers. Draw order is the
/// board's own and no rule of this type's. The shell builds one per compose and hands its lists
/// to the board. A module, a page and a row composer all write into that same one.</summary>
public sealed class BoardLayers
{
    /// <summary>The screen's fixed art under everything: its background movie and panes.</summary>
    public List<BoardPicture> Backdrop { get; } = new();

    /// <summary>Rectangles over the backdrop and under the pictures.</summary>
    public List<BoardFill> Fills { get; } = new();

    /// <summary>The page's own pictures, over the fills.</summary>
    public List<BoardPicture> Pictures { get; } = new();

    /// <summary>Connector lines over the pictures.</summary>
    public List<BoardStroke> Strokes { get; } = new();

    /// <summary>Text over the pictures.</summary>
    public List<BoardLine> Lines { get; } = new();

    /// <summary>Button plaques, one layer over every picture.</summary>
    public List<BoardPlaque> Plaques { get; } = new();

    /// <summary>List widgets whose entries flow, drawn with the text.</summary>
    public List<BoardNote> Notes { get; } = new();

    /// <summary>What is drawn over the finished screen: an open list, then a dialog over it.</summary>
    public List<BoardPanel> Overlays { get; } = new();

    /// <summary>The board's authored width, 800 unless a screen module composes a wide career screen.</summary>
    public int AuthoredWidth { get; set; } = BoardFit.AuthoredWidth;

    /// <summary>The turn <see cref="AddPage"/> lays these layers at, in revolutions about <see cref="Pivot"/>:
    /// a card thrown on a chart. 0 lays them square.</summary>
    public float Revs { get; set; }

    /// <summary>The authored point a turned page turns about.</summary>
    public (float X, float Y) Pivot { get; set; }

    /// <summary>Whether <see cref="AddPage"/> lays these layers sampled smoothly, as a turned page is, though square: a
    /// picture drawn at another size than its pixels.</summary>
    public bool Linear { get; init; }

    /// <summary>The growth <see cref="AddPage"/> lays these layers at about <see cref="Pivot"/>, as a stamp lands. 1 lays them at size.</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>How far <see cref="AddPage"/> moves these layers and the pages already laid into them, in authored pixels.</summary>
    public (float X, float Y) Shift { get; set; }

    /// <summary>The opacity <see cref="AddPage"/> lays these layers and the pages already laid into them at, 1 by default.</summary>
    public float Fade { get; set; } = 1f;

    /// <summary>Adds a whole board the shared component composed, each shape to its own layer.</summary>
    public void Add(ComposedBoard board)
    {
        ArgumentNullException.ThrowIfNull(board);
        Backdrop.AddRange(board.Backdrop);
        Fills.AddRange(board.Fills);
        Pictures.AddRange(board.Pictures);
        Strokes.AddRange(board.Strokes);
        Lines.AddRange(board.Lines);
        Plaques.AddRange(board.Plaques);
        Notes.AddRange(board.Notes);
        Overlays.AddRange(board.Overlays);
    }

    /// <summary>Lays a page composed into its own layers over everything added so far, the open log over the chart. None
    /// of the screen's text shows through the page. A <paramref name="dim"/> over 0 darkens the screen under the page by
    /// that opacity. The page's own overlays follow it with its turn, growth, shift and fade. An overlay
    /// added after this call, a dialog, covers the page.
    /// ⚠ Its rows need an <see cref="OriginalRow.Cover"/> over the page's area, or a press on the page
    /// reaches a screen row under it.</summary>
    public void AddPage(BoardLayers page, float dim)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (dim > 0f)
        {
            Overlays.Add(new BoardPanel(
                new[] { new BoardFill(0, 0, AuthoredWidth, BoardFit.AuthoredHeight, 0, 0, 0, dim) },
                Array.Empty<BoardPicture>(),
                Array.Empty<BoardLine>()));
        }

        Overlays.Add(page.Panel());
        foreach (var overlay in page.Overlays)
        {
            Overlays.Add(page.Shift == default && page.Fade == 1f && page.Scale == 1f && page.Revs == 0f ? overlay : Within(overlay, page));
        }
    }

    /// <summary>Lays a panel that follows a clock over everything added so far. The view calls <paramref name="compose"/>
    /// anew each frame while the rest of the board stands.
    /// ⚠ It may read only the clock and what holds until the next compose. Any other change shows only with that compose.</summary>
    public void AddMoving(Action<BoardLayers> compose)
    {
        ArgumentNullException.ThrowIfNull(compose);
        int width = AuthoredWidth;
        BoardPanel Pose()
        {
            var now = new BoardLayers { AuthoredWidth = width };
            compose(now);
            return now.Panel();
        }

        Overlays.Add(Pose() with { Repose = Pose });
    }

    // An overlay laid inside `page`: the page's turn and growth about its pivot after the overlay's own, then its shift. The
    // overlay keeps its pivot, so its own turn and growth stay about its middle and the page's move that middle instead.
    private static BoardPanel Within(BoardPanel overlay, BoardLayers page)
    {
        float s = page.Scale;
        double angle = page.Revs * Math.Tau;
        float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
        float dx = overlay.Pivot.X + overlay.Shift.X - page.Pivot.X, dy = overlay.Pivot.Y + overlay.Shift.Y - page.Pivot.Y;
        float x = (s * ((cos * dx) - (sin * dy))) + page.Pivot.X + page.Shift.X - overlay.Pivot.X;
        float y = (s * ((sin * dx) + (cos * dy))) + page.Pivot.Y + page.Shift.Y - overlay.Pivot.Y;
        return overlay with { Revs = overlay.Revs + page.Revs, Scale = overlay.Scale * s, Shift = (x, y), Fade = overlay.Fade * page.Fade };
    }

    // These layers as one panel at their own turn, growth, shift and fade, without the pages laid into them.
    private BoardPanel Panel() => new(Fills, Pictures, Lines)
    {
        Backdrop = Backdrop,
        Strokes = Strokes,
        Notes = Notes,
        Plaques = Plaques,
        Revs = Revs,
        Pivot = Pivot,
        Linear = Linear,
        Scale = Scale,
        Shift = Shift,
        Fade = Fade,
    };
}
