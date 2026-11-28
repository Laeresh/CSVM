using System;
using System.Collections.Generic;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// One career page on the scrapbook, which <see cref="OriginalCareerScreen"/> routes the shell's calls
/// to while the page's screen shows. A page owns its keys, its rows, what a press on them does, its Back
/// and its drawing. What it shows comes from its content class, pure over the career, so a later career
/// design can keep the content and replace the drawing. The router keeps what pages share: the career,
/// the chrome and the doors between pages, such as the bridge and the sortie boards.
/// </summary>
internal abstract class CareerScrapbookPage
{
    /// <summary>BACK in the lower right corner of every page that returns to the bridge, or from the
    /// Reputation page to the ledger.</summary>
    public const string PageBackKey = "CP_BACK";

    /// <summary>A page's scrolled table's list key: the market's or the sale's, the plane picker's, the crew's or
    /// the standing table's.</summary>
    public const string ListKey = "CR_LIST";

    /// <summary>A page of <paramref name="router"/>'s over <paramref name="career"/>, drawn with <paramref name="chrome"/>.</summary>
    protected CareerScrapbookPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
    {
        Router = router ?? throw new ArgumentNullException(nameof(router));
        Career = career ?? throw new ArgumentNullException(nameof(career));
        Chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
    }

    /// <summary>The screen the page is.</summary>
    public abstract OriginalScreen Screen { get; }

    /// <summary>The career screens' router, holding the doors between pages.</summary>
    protected OriginalCareerScreen Router { get; }

    /// <summary>The career the page reads and acts through.</summary>
    protected CareerFeature Career { get; }

    /// <summary>The scrapbook chrome the page draws with.</summary>
    protected CareerChrome Chrome { get; }

    /// <summary>The shell the page draws over.</summary>
    protected IOriginalScreenHost Host => Chrome.Host;

    /// <summary>The page's rows.</summary>
    public abstract void BuildRows(List<OriginalRow> rows);

    /// <summary>The page's scrolling lists, none by default.</summary>
    public virtual void Lists(List<OriginalList> lists)
    {
    }

    /// <summary>A press on one of the page's rows.</summary>
    public abstract void Activate(OriginalRow row);

    /// <summary>Back on the page, the bridge by default.</summary>
    public virtual void Back() => Router.OpenBridge();

    /// <summary>The page drawn under its rows, after the scrapbook and the status tag.</summary>
    public abstract void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers);

    /// <summary>One of the page's rows as drawn, the chrome's way by default.</summary>
    public virtual void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) => Chrome.ComposeRow(row, focused, index, layers);
}
