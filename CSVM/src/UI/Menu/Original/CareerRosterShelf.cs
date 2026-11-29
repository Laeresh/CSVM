using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's gang roster, the CAREER door: the saved gangs' logs stand spine out across the bare table,
/// the blank one last. A press on a spine picks its log, which comes off the shelf and lies open in front of it.
/// The log shows the gang's figures and what's next, with OPEN and SCUTTLE. The blank log's label is the name box, with
/// START under it. The rows keep <see cref="CareerRosterPage"/>'s keys, and OPEN, the box and START are that page's presses.
/// Its words and rules (<see cref="CareerRosterContent"/>) hold here unchanged.
/// </summary>
internal sealed class CareerRosterShelf : CareerLogbookPage
{
    /// <summary>The picked log's OPEN and SCUTTLE, and the open log's cover.</summary>
    public const string OpenKey = "LB_OPEN";
    public const string ScuttleKey = "LB_SCUTTLE";
    public const string OpenLogKey = "LB_OPEN_LOG";

    /// <summary>A standing log's body, the gap between two and the row's top; the plaque under the blank log and its gap.</summary>
    internal const float SpineWidth = 84f;
    internal const float SpineHeight = 400f;
    internal const float SpineGap = 16f;
    internal const float SpineY = 70f;
    internal const float PlaqueHeight = 26f;
    internal const float PlaqueGap = 14f;

    /// <summary>The picked log lying open below the spines' labels: one half's width and its height.</summary>
    internal const float OpenHalf = 230f;
    internal const float OpenHeight = 176f;
    internal const float OpenY = 414f;

    // The scrapbook roster lists eight gangs; nine logs fill the shelf.
    private const int ListedGangs = 8;

    // The writing's inset on the open log's small pages and its pitch.
    private const float Inset = 12f;
    private const float Pitch = 15f;

    private static readonly BoardCaret Caret = new(35, 26, 10, 1f, 18f);

    private readonly OriginalCareerScreen _scrapbook;

    // The picked gang and its save as read, never the open career.
    private string? _pick;
    private (CareerState State, DateTime Saved)? _peek;

    /// <summary>The roster of <paramref name="router"/>'s; <paramref name="scrapbook"/> holds the typed name and the actions.</summary>
    public CareerRosterShelf(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, OriginalCareerScreen scrapbook)
        : base(router, career, chrome, OriginalScreen.CareerRoster, spread: false) =>
        _scrapbook = scrapbook ?? throw new ArgumentNullException(nameof(scrapbook));

    /// <summary>The picked gang's name, or null.</summary>
    public string? Picked => _pick;

    /// <summary>Where the log <paramref name="index"/> of <paramref name="count"/> stands: the row is centred on the board.</summary>
    public static float SpineX(int index, int count) =>
        ((BoardFit.WideWidth - (count * SpineWidth) - ((count - 1) * SpineGap)) / 2f) + (index * (SpineWidth + SpineGap));

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var gangs = Career.Careers.Take(ListedGangs).ToList();
        if (_pick != null && !gangs.Contains(_pick))
        {
            (_pick, _peek) = (null, null);
        }

        for (int i = 0; i < gangs.Count; i++)
        {
            rows.Add(new OriginalRow(CareerRosterPage.GangRowPrefix + i.ToString(CultureInfo.InvariantCulture), CareerRosterContent.GangLabel(Career, gangs[i]),
                OriginalRowKind.TextButton, SpineX(i, gangs.Count + 1), SpineY, SpineWidth, SpineHeight, true, 0, null));
        }

        float blank = SpineX(gangs.Count, gangs.Count + 1);
        var (lx, ly, lw, lh) = CareerLogbookChrome.SpineLabel(blank, SpineY);
        rows.Add(new OriginalRow(CareerRosterPage.NameKey, _scrapbook.Draft, OriginalRowKind.TextField, lx, ly, lw, lh, true, 0, null));
        rows.Add(new OriginalRow(CareerRosterPage.StartKey, "START", OriginalRowKind.TextButton, blank, SpineY + SpineHeight + PlaqueGap, SpineWidth, PlaqueHeight,
            Career.NameRefusal(_scrapbook.Draft) == null, 0, null));
        if (_pick == null)
        {
            return;
        }

        // The open log covers the spines' feet, and OPEN and SCUTTLE stand at its right page's foot.
        float x = OpenX(SpineX(gangs.IndexOf(_pick), gangs.Count + 1), blank);
        rows.Add(OriginalRow.Cover(OpenLogKey, x, OpenY, 2f * OpenHalf, OpenHeight));
        var page = CareerLogbookChrome.OpenPages(x, OpenY, OpenHalf, OpenHeight).Right;
        float width = (page.Width - (2f * Inset) - 8f) / 2f, y = page.Y + page.Height - Inset - PlaqueHeight;
        rows.Add(new OriginalRow(OpenKey, "OPEN", OriginalRowKind.TextButton, page.X + Inset, y, width, PlaqueHeight, _peek != null, 0, null));
        rows.Add(new OriginalRow(ScuttleKey, "SCUTTLE", OriginalRowKind.TextButton, page.X + Inset + width + 8f, y, width, PlaqueHeight, true, 0, null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var gangs = Career.Careers;
        if (OriginalWidgets.Indexed(row.Key, CareerRosterPage.GangRowPrefix) is { } gang)
        {
            if (gang < gangs.Count)
            {
                _pick = gangs[gang];
                _peek = Career.Peek(_pick);
            }

            return;
        }

        switch (row.Key)
        {
            case OpenKey when _pick != null && gangs.ToList().IndexOf(_pick) is >= 0 and var index:
                // The roster's own open, so a pool left unpicked still waits for its picks.
                (_pick, _peek) = (null, null);
                Router.ScrapbookAction(row with { Key = CareerRosterPage.GangRowPrefix + index.ToString(CultureInfo.InvariantCulture) });
                break;
            case CareerRosterPage.StartKey:
                // A started gang leaves the roster; it comes back with no log open.
                (_pick, _peek) = (null, null);
                Router.ScrapbookAction(row);
                break;
            case ScuttleKey when _pick != null:
                _scrapbook.AskScuttle(_pick);
                break;
            case OpenKey or ScuttleKey:
                break;
            default:
                Router.ScrapbookAction(row);
                break;
        }
    }

    /// <summary>Back puts a picked log back on the shelf; with none picked it leaves to the router.</summary>
    public override bool Back()
    {
        if (_pick == null)
        {
            return false;
        }

        (_pick, _peek) = (null, null);
        return true;
    }

    /// <summary>The logs on the bare table, the picked one's place empty and its log open in front, and the name box's
    /// refusal under START.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        bool dialog = Chrome.Host.DialogOpen;
        int picked = _pick == null ? -1 : Career.Careers.ToList().IndexOf(_pick);

        // The open log is laid over the shelf as a page, so the spines' feet stay under it.
        var log = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var cover = rows.FirstOrDefault(r => r.Key == OpenLogKey);
        if (cover != null)
        {
            ComposeOpenLog(log, cover.X);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            bool focused = i == focus && !dialog;
            if (OriginalWidgets.Indexed(row.Key, CareerRosterPage.GangRowPrefix) is { } gang)
            {
                if (gang == picked)
                {
                    // The picked log is off the shelf; its place stays a row, marked while focused.
                    if (focused)
                    {
                        Chrome.ComposeFocus(row, layers);
                    }
                }
                else
                {
                    Chrome.ComposeSpine(layers, row.X, row.Y, blank: false, row.Label, focused ? row : null);
                }
            }
            else if (row.Key == CareerRosterPage.NameKey)
            {
                // An empty box shows what it asks for until the cursor stands in it.
                bool prompt = row.Label.Length == 0 && !focused;
                Chrome.ComposeSpine(layers, row.X - 20f, SpineY, blank: true, prompt ? "Name the gang" : row.Label, focused ? row : null,
                    focused ? Caret : null, prompt ? CareerLogbookChrome.Faded : null);
            }
            else if (row.Key is OpenKey or ScuttleKey)
            {
                Chrome.ComposePlaque(row, focused, log);
            }
            else if (!row.Covers)
            {
                Chrome.ComposePlaque(row, focused, layers);
            }
        }

        if (CareerRosterContent.Refusal(Career, _scrapbook.Draft) is { } refusal && rows.FirstOrDefault(r => r.Key == CareerRosterPage.StartKey) is { } start)
        {
            float width = 2f * (SpineWidth + SpineGap);
            float x = Math.Clamp(start.X + (SpineWidth / 2f) - (width / 2f), 0f, BoardFit.WideWidth - width);
            layers.Lines.Add(new BoardLine(refusal, x, start.Y + PlaqueHeight + 6f, width, CareerLogbookChrome.DetailSize, BoardInk.Row,
                Justify: BoardJustify.Center, Bold: true, Colour: CareerLogbookChrome.Alarm));
        }

        if (cover != null)
        {
            layers.AddPage(log, 0f);
        }
    }

    // The open log's left edge, under its empty place on the shelf. It stays on the board and clear of the blank log and
    // START, right of every gang.
    private static float OpenX(float spine, float blank) =>
        Math.Max(12f, Math.Min(spine + (SpineWidth / 2f) - OpenHalf, blank - 12f - (2f * OpenHalf)));

    // The picked gang's name over its figures on the left page, what's next on the right.
    private void ComposeOpenLog(BoardLayers log, float x)
    {
        CareerLogbookChrome.ComposeOpenLog(log, x, OpenY, OpenHalf, OpenHeight);
        var (left, right) = CareerLogbookChrome.OpenPages(x, OpenY, OpenHalf, OpenHeight);
        float width = left.Width - (2f * Inset);
        CareerLogbookChrome.Write(log, _pick!.ToUpperInvariant(), left.X + Inset, left.Y + Inset, width, CareerLogbookChrome.RowSize, bold: true);
        CareerLogbookChrome.Write(log, "WHAT'S NEXT", right.X + Inset, right.Y + Inset, width, CareerLogbookChrome.RowSize, bold: true);
        if (_peek is not { } peek)
        {
            CareerLogbookChrome.Write(log, "The save does not read", left.X + Inset, left.Y + Inset + 22f, width, CareerLogbookChrome.DetailSize, bold: false);
            return;
        }

        CareerLogbookChrome.Block(log, CareerRosterContent.Summary(peek.State, peek.Saved), left.X + Inset, left.Y + Inset + 22f, width, Pitch);
        CareerLogbookChrome.Block(log, CareerRosterContent.Next(peek.State), right.X + Inset, right.Y + Inset + 22f, width, Pitch);
    }
}
