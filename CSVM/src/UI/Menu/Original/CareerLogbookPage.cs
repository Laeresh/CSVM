using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// One tab of the logbook, which <see cref="OriginalLogbookScreen"/> routes the shell's calls to while
/// the tab's screen shows. A page owns its
/// rows, what a press on them does and its drawing, over its content class.
/// The router draws the table, the rail and, for a spread, the open log; the page draws on them. As it
/// stands it is a blank spread, which every tab is until its page lands.
/// </summary>
internal class CareerLogbookPage
{
    /// <summary>A blank tab of <paramref name="router"/>'s on <paramref name="screen"/>. A
    /// <paramref name="spread"/> opens the log over the table; the chart leaves it closed.</summary>
    public CareerLogbookPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, OriginalScreen screen, bool spread = true)
    {
        Router = router ?? throw new ArgumentNullException(nameof(router));
        Career = career ?? throw new ArgumentNullException(nameof(career));
        Chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        Screen = screen;
        Spread = spread;
    }

    /// <summary>The screen the page is.</summary>
    public OriginalScreen Screen { get; }

    /// <summary>Whether the page lies in the open log, which the router lays over the table. The Hangar's blueprint
    /// lies on the table instead.</summary>
    public virtual bool Spread { get; }

    /// <summary>The logbook's router, holding the tabs and the doors between screens.</summary>
    protected OriginalLogbookScreen Router { get; }

    /// <summary>The career the page reads and acts through.</summary>
    protected CareerFeature Career { get; }

    /// <summary>The logbook chrome the page draws with.</summary>
    protected CareerLogbookChrome Chrome { get; }

    /// <summary>The pad rule's Back: from a row on the right page, the live picked row among <paramref name="rows"/>, built
    /// after <see cref="PickKey"/> scrolled it into view. Null elsewhere, which leaves Back to the page and the router.</summary>
    public static string? BackTo(string? pick, OriginalRow? focused, IReadOnlyList<OriginalRow> rows) =>
        pick != null && focused is { } at && at.X >= CareerLogbookChrome.RightPageX && at.X < CareerLogbookChrome.RightPageX + CareerLogbookChrome.PageWidth
            && at.Y >= CareerLogbookChrome.PageY && rows.Any(r => r.Key == pick && r.Enabled) ? pick : null;

    /// <summary>The page's rows, after the rail's tabs and, on a spread, the log's cover; none by default.</summary>
    public virtual void BuildRows(List<OriginalRow> rows)
    {
    }

    /// <summary>The page's scrolling lists, none by default.</summary>
    public virtual void Lists(List<OriginalList> lists)
    {
    }

    /// <summary>A press on one of the page's rows.</summary>
    public virtual void Activate(OriginalRow row)
    {
    }

    /// <summary>Steps the page's filter one way, <paramref name="direction"/> -1 or 1 (the pad's triggers); false where the
    /// page has none, the default.</summary>
    public virtual bool StepFilter(int direction) => false;

    /// <summary>An up or down press the page takes before the cursor moves, as text with no rows scrolls. False where the
    /// press moves the cursor, the default.</summary>
    public virtual bool StepVertical(int direction) => false;

    /// <summary>Back on the page; false leaves it to the router, which closes the log onto the chart.</summary>
    public virtual bool Back() => false;

    /// <summary>The key of the left page's picked row, whose actions stand on the right page, scrolled into view. Null where
    /// the page has no such list or a sheet stands over it, the default.</summary>
    public virtual string? PickKey() => null;

    /// <summary>The right page's actions on the pick, best first; none by default.</summary>
    public virtual IEnumerable<string> PickActions() => Array.Empty<string>();

    /// <summary>The pad rule (PLAN-career-logbook F70): where the focus goes after a key's or a pad's press on
    /// <paramref name="row"/> among <paramref name="rows"/>. A press that picked the row goes to the first live action;
    /// null, staying, when it picked nothing or no action is live.</summary>
    public virtual string? ActionAfter(OriginalRow row, IReadOnlyList<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(row);
        return PickKey() != row.Key ? null : PickActions().FirstOrDefault(key => rows.Any(r => r.Key == key && r.Enabled));
    }

    /// <summary>A click that lands on no row, such as the bare paper; true when the page closed something with it.</summary>
    public virtual bool ClickOff() => false;

    /// <summary>What the page lays on the table itself, under its paper: the chart's map. Nothing by default.</summary>
    public virtual void ComposeTable(BoardLayers table)
    {
    }

    /// <summary>The page drawn into its own <paramref name="layers"/>: the open log on a spread, the chart's
    /// paper. The router lays them over the table whole, so no line of the table's shows through.</summary>
    public virtual void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
    }

    /// <summary>One of the page's rows as drawn; the shell's own row by default.</summary>
    public virtual void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) =>
        Chrome.Host.ComposeGenericRow(row, focused, index == Chrome.Host.PressedRow, index, layers);
}
