using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The scrapbook chrome every career page draws with. It holds the spread's layout (the two pages,
/// the pitches and the plaque column), and makes plaques, list rows, the name box and table rows.
/// It also draws scrolled tables' windows and count lines and the cash and day tag. One per
/// <see cref="OriginalCareerScreen"/>, over its host and the paper plaque strip.
/// </summary>
internal sealed class CareerChrome
{
    /// <summary>The scrapbook page every career screen is drawn on.</summary>
    internal const string Background = "SB_BackGround.jpg";

    // The left page: a heading, then lines or list rows at one pitch. The right page: a heading,
    // its lines, and a plaque column down its lower half.
    internal const float LeftX = 80f;
    internal const float RightX = 440f;
    internal const float HeadingY = 82f;
    internal const float BodyTop = 130f;
    internal const float LinePitch = 24f;
    internal const float ListTop = BodyTop + LinePitch;
    internal const float RowWidth = 300f;
    internal const float RowHeight = 22f;
    internal const float PlaqueX = 520f;
    internal const float PlaqueTop = 260f;
    internal const float PlaquePitch = 40f;

    // The caption lines' pitch under a row or a heading.
    internal const float CaptionPitch = 16f;

    // The paper's foot on the left page, which a tag or a scrolled block stays above.
    internal const float CrewFoot = 520f;

    // The spread's width from the left page's edge: the plane picker's rows, and the area a tag stays in.
    internal const float PickWidth = 660f;

    private const float FallbackPlaqueWidth = 162f;
    private const float FallbackPlaqueHeight = 28f;

    // A table row's leading count column and its right-aligned last column, the market's price.
    // The picker's rows lead with the plane's name and end on its state, so both run wider.
    private const float CountColumn = 34f;
    private const float PriceColumn = 84f;
    private const float PickNameColumn = 200f;
    private const float PickStateColumn = 260f;

    // The cash and day tag over the top edge, above the scrapbook's cover and the map's sheet.
    private const float StatusX = 280f;
    private const float StatusY = 2f;
    private const float StatusWidth = 240f;
    private const float StatusHeight = 20f;

    private static readonly BoardTint Black = new(0, 0, 0);

    private readonly BoardArt? _plaque;

    /// <summary>The chrome over <paramref name="host"/>, its plaques cut from <paramref name="plaque"/>.</summary>
    public CareerChrome(IOriginalScreenHost host, BoardArt? plaque)
    {
        Host = host ?? throw new ArgumentNullException(nameof(host));
        _plaque = plaque;
    }

    /// <summary>The shell the pages draw over and call back into.</summary>
    public IOriginalScreenHost Host { get; }

    internal static float HeadingFont { get; } = ChromeType.Size(ChromeSize.Heading);

    internal static float BodyFont { get; } = ChromeType.Size(ChromeSize.Body);

    internal static float SmallFont { get; } = ChromeType.Size(ChromeSize.Caption);

    /// <summary>A text line at (x, y).</summary>
    public static void Line(BoardLayers layers, string text, float x, float y, float size, BoardInk ink, bool bold = false) =>
        layers.Lines.Add(new BoardLine(text, x, y, 0f, size, ink, Bold: bold));

    /// <summary>Each refusal of a page's greyed rows once, on one red line at (x, y).</summary>
    public static void Refusals(BoardLayers layers, IEnumerable<string?> reasons, float x, float y)
    {
        var refused = reasons.OfType<string>().Distinct().ToList();
        if (refused.Count > 0)
        {
            Line(layers, string.Join(". ", refused), x, y, SmallFont, BoardInk.Alarm);
        }
    }

    /// <summary>A table row from its three tab-separated cells, each kept on one line in its column. The
    /// market leads with a narrow count and ends on the price. A <paramref name="wide"/> row, the picker's,
    /// leads with the plane's name and ends on its state. The last cell stands against the row's right edge.</summary>
    public static void TableRow(BoardLayers layers, string label, float x, float y, float width, BoardInk ink, bool wide = false)
    {
        var cells = label.Split('\t');
        float lead = wide ? PickNameColumn : CountColumn;
        float last = wide ? PickStateColumn : PriceColumn;
        layers.Lines.Add(new BoardLine(cells[0], x, y, lead - 6f, BodyFont, ink, Justify: wide ? BoardJustify.Left : BoardJustify.Right) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[1], x + lead, y, width - lead - last - 6f, BodyFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[2], x + width - last, y, last, BodyFont, ink, Justify: BoardJustify.Right) { Marquee = true });
    }

    /// <summary>The window of a scrolled table, its first row clamped to the list: the row indices it shows.</summary>
    public static IEnumerable<int> Shown(ref int top, int count, int window)
    {
        top = Math.Clamp(top, 0, Math.Max(0, count - window));
        return Enumerable.Range(top, Math.Min(window, count - top));
    }

    /// <summary>A scrolled table's window of rows at (x, y), with no bar: the wheel and a walk off its end scroll it.</summary>
    public static ListWindow TableWindow(float x, float y, int count, int shown, int top) =>
        new(x, y, RowWidth, shown * RowHeight, x + RowWidth, y, 0f, 0f, y, shown * RowHeight, count, shown, Math.Clamp(top, 0, Math.Max(0, count - shown)));

    /// <summary>The count line under a scrolled table at (x, y) while rows lie past its window.</summary>
    public static void Counted(BoardLayers layers, int top, int count, int shown, float x, float y)
    {
        if (count > shown)
        {
            top = Math.Clamp(top, 0, count - shown);
            Line(layers, string.Format(CultureInfo.InvariantCulture, "{0} to {1} of {2}; scroll for more.", top + 1, top + shown, count), x, y, SmallFont, BoardInk.Detail);
        }
    }

    /// <summary>A list row at (x, y), keyed by <paramref name="prefix"/> and its index.</summary>
    public static OriginalRow ListRow(string prefix, int index, string label, float x, float y, bool enabled = true) =>
        new(prefix + index.ToString(CultureInfo.InvariantCulture), label, OriginalRowKind.ListRow, x, y, RowWidth, RowHeight, enabled, 0, null);

    /// <summary>The cash and the day on one paper tag over the top edge, alike on every career screen.
    /// The day is the one a trip's run on the map has reached.</summary>
    public static void ComposeStatus(CareerState state, int day, BoardLayers layers)
    {
        layers.Overlays.Add(new BoardPanel(
            new[]
            {
                new BoardFill(StatusX + 2f, StatusY + 2f, StatusWidth, StatusHeight, 0, 0, 0, 0.35f),
                new BoardFill(StatusX, StatusY, StatusWidth, StatusHeight, 236, 224, 192),
                new BoardFill(StatusX, StatusY, StatusWidth, StatusHeight, 84, 58, 38, Border: true),
            },
            Array.Empty<BoardPicture>(),
            new[]
            {
                new BoardLine(CareerWords.Status(state, day), StatusX, BoardLine.InkCentredTop(StatusY, StatusHeight, SmallFont), StatusWidth, SmallFont, BoardInk.Row,
                    Justify: BoardJustify.Center, Bold: true, Colour: new BoardTint(40, 28, 20)),
            }));
    }

    /// <summary>A text box with its caret while focused, the roster's name box.</summary>
    public static void ComposeBox(OriginalRow row, bool focused, BoardLayers layers)
    {
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 209, 180, 120));
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, Border: true));
        var caret = focused ? new BoardCaret(0, 0, 0, 1f, row.Height - 4f) : (BoardCaret?)null;
        layers.Lines.Add(new BoardLine(row.Label, row.X + 4f, row.Y + 3f, row.Width - 8f, BodyFont, BoardInk.Row, -1,
            Caret: caret, Colour: Black));
    }

    /// <summary>A paper plaque in the right page's plaque column, at <paramref name="slot"/> pitches below its top.</summary>
    public OriginalRow Plaque(string key, string label, int slot, bool enabled = true)
    {
        var size = OriginalWidgets.StripSize(_plaque, Host.Measure, FallbackPlaqueWidth, FallbackPlaqueHeight);
        return new OriginalRow(key, label, OriginalRowKind.TextButton, PlaqueX, PlaqueTop + (slot * PlaquePitch),
            size.Width, size.Height, enabled, 0, _plaque);
    }

    /// <summary>A plaque in a corner under the book, the same spot on every career page. BACK stands at the lower
    /// right, QUEUE ALL at the lower left where the debrief's stands (CampaignBoards.CareerCornerInset).</summary>
    public OriginalRow Corner(string key, string label, bool right, bool enabled = true)
    {
        var plaque = Plaque(key, label, 0, enabled);
        float x = right ? BoardFit.AuthoredWidth - CampaignBoards.CareerCornerInset - plaque.Width : CampaignBoards.CareerCornerInset;
        return plaque with { X = x, Y = CampaignBoards.CareerCornerY };
    }

    /// <summary>A row as most pages draw it: the name box, a list row, else the shell's own row.</summary>
    public void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        switch (row.Kind)
        {
            case OriginalRowKind.TextField:
                ComposeBox(row, focused, layers);
                break;
            case OriginalRowKind.ListRow:
                ComposeListRow(row, focused, layers);
                break;
            default:
                Host.ComposeGenericRow(row, focused, index == Host.PressedRow, index, layers);
                break;
        }
    }

    /// <summary>A list row's focus mark, then its label: a table row when it carries tab-separated cells.</summary>
    public void ComposeListRow(OriginalRow row, bool focused, BoardLayers layers)
    {
        Mark(row, focused, layers);
        var ink = row.Enabled ? BoardInk.Row : BoardInk.Detail;
        if (row.Label.Contains('\t', StringComparison.Ordinal))
        {
            TableRow(layers, row.Label, row.X + 2f, row.Y + 2f, row.Width - 4f, ink);
            return;
        }

        layers.Lines.Add(new BoardLine(row.Label, row.X + 2f, row.Y + 2f, row.Width - 4f, BodyFont, ink));
    }

    /// <summary>The shell's focus outline on a focused row.</summary>
    public void Mark(OriginalRow row, bool focused, BoardLayers layers)
    {
        if (focused)
        {
            layers.Fills.Add(Host.FocusMark(row));
        }
    }
}
