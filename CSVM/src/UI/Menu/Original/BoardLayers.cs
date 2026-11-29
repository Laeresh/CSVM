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
    public float Revs { get; init; }

    /// <summary>The authored point a turned page turns about.</summary>
    public (float X, float Y) Pivot { get; init; }

    /// <summary>Whether <see cref="AddPage"/> lays these layers sampled smoothly, as a turned page is, though square: a
    /// picture drawn at another size than its pixels.</summary>
    public bool Linear { get; init; }

    /// <summary>Lays a page composed into its own layers over everything added so far, the open log
    /// over the chart. None of the screen's text shows through the page. A <paramref name="dim"/>
    /// over 0 darkens the screen under the page by that opacity. The page's own overlays follow it,
    /// and an overlay added after this call, a dialog, covers the page.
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

        Overlays.Add(new BoardPanel(page.Fills, page.Pictures, page.Lines)
        {
            Backdrop = page.Backdrop,
            Strokes = page.Strokes,
            Notes = page.Notes,
            Plaques = page.Plaques,
            Revs = page.Revs,
            Pivot = page.Pivot,
            Linear = page.Linear,
        });
        Overlays.AddRange(page.Overlays);
    }
}
