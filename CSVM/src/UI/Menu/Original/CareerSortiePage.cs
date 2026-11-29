using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// One step of a sortie on the logbook's table, the sortie page base beside <see cref="CareerLogbookPage"/>.
/// A sortie chart lies unrolled at the left over the strategic chart, dimmed. Its title card and the heat and fame
/// stopwatches lie thrown on it, clear of its grid. The rail shows the four steps (Chart, Briefing, Flight check,
/// Launch). A step's page puts its document in <see cref="Document"/> and its map in the sheet's window
/// (<see cref="Map"/>); the base leaves both empty. Placement is the prototype's sortie screens at 1/1.2.
/// </summary>
internal class CareerSortiePage
{
    /// <summary>A step's row key ahead of its word, as <c>LB_STEP_BRIEFING</c>.</summary>
    public const string StepKeyPrefix = "LB_STEP_";

    /// <summary>The step plates: four share the rail's span the ten tabs take.</summary>
    internal const float StepPitch = 183.75f;
    internal const float StepWidth = 181.25f;

    /// <summary>The sortie's steps in rail order: each one's word and its screen. The Chart is the hub; Launch is
    /// an action and opens none.</summary>
    internal static readonly (string Label, OriginalScreen? Screen)[] Steps =
    {
        ("CHART", OriginalScreen.CareerBridge),
        ("BRIEFING", OriginalScreen.CareerBriefing),
        ("FLIGHT CHECK", OriginalScreen.CareerFlightCheck),
        ("LAUNCH", null),
    };

    // The sortie sheet's and the roll's frames round their bodies, and the roll's body on the sheet's (slots.json).
    private const float SheetMargin = 16f;
    private const float RollMargin = 11f;
    private const float RollX = 570f;
    private const float RollY = -6.7f;

    // The title card's frame round its body, its body on the sheet's frame (slots.json), and its tilt in degrees.
    private const float TitleMargin = 6f;
    private const float TitleX = 39.3f;
    private const float TitleY = 369.3f;
    private const float TitleTilt = -1.5f;

    // The veil over the strategic chart, the prototype's soft one, lighter than the open log's.
    private const float Veil = 0.36f;

    /// <summary>A step of <paramref name="router"/>'s shown on <paramref name="screen"/>.</summary>
    public CareerSortiePage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, OriginalScreen screen)
    {
        Router = router ?? throw new ArgumentNullException(nameof(router));
        Career = career ?? throw new ArgumentNullException(nameof(career));
        Chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        Screen = screen;
    }

    /// <summary>The screen the step is.</summary>
    public OriginalScreen Screen { get; }

    /// <summary>The sortie sheet's body, left of the document.</summary>
    internal static (float X, float Y, float Width, float Height) Sheet { get; } = (30f, 50f, 584f, 434f);

    /// <summary>The sheet's map window, where the sortie's map picture shows.</summary>
    internal static (float X, float Y, float Width, float Height) MapWindow { get; } = (Sheet.X + 12f, Sheet.Y + 12f, 560f, 410f);

    /// <summary>The step's document column right of the roll, plaques included: the clipboard's body at the top.</summary>
    internal static (float X, float Y, float Width, float Height) Document { get; } = (637f, 58f, 403f, 534f);

    /// <summary>The stopwatches' cases, heat then fame, side by side under the sheet's lower left. Their faces lie
    /// on the table and their bows on the sheet's foot margin, clear of its grid and its letters. The sheet stands
    /// just under the rail to make the room.</summary>
    internal static IReadOnlyList<(float X, float Y)> Watches { get; } = new[] { (19f, 472f), (119f, 472f) };

    /// <summary>The logbook's router, holding the doors and the sortie's draft.</summary>
    protected OriginalLogbookScreen Router { get; }

    /// <summary>The career the step reads and acts through.</summary>
    protected CareerFeature Career { get; }

    /// <summary>The logbook chrome the step draws with.</summary>
    protected CareerLogbookChrome Chrome { get; }

    /// <summary>The sortie's map in the window: its picture, stretched to <see cref="MapWindow"/>, and the world
    /// rectangle it shows, which the pins go through (<see cref="ComposeMap"/>). Null leaves the bare paper.</summary>
    protected virtual (BoardPicture Picture, EscapeRect World)? Map => null;

    /// <summary>The rail's steps, the sortie's four (<see cref="Steps"/>) by default.</summary>
    protected virtual IReadOnlyList<(string Label, OriginalScreen? Screen)> Rail => Steps;

    private int Current
    {
        get
        {
            var rail = Rail;
            for (int i = 0; i < rail.Count; i++)
            {
                if (rail[i].Screen == Chrome.Host.Screen)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>The row key of step <paramref name="step"/>.</summary>
    public static string StepKey(int step) => Key(Steps[step].Label);

    /// <summary>The row key of a step worded <paramref name="label"/>.</summary>
    public static string Key(string label) => StepKeyPrefix + label.Replace(' ', '_');

    /// <summary>Whether the page draws <paramref name="screen"/>: its own by default.</summary>
    public virtual bool Shows(OriginalScreen screen) => screen == Screen;

    /// <summary>The rail's steps, then the document's rows.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var rail = Rail;
        for (int i = 0; i < rail.Count; i++)
        {
            rows.Add(new OriginalRow(Key(rail[i].Label), rail[i].Label, OriginalRowKind.TextButton, CareerLogbookChrome.TabX + (i * StepPitch),
                CareerLogbookChrome.TabY, StepWidth, CareerLogbookChrome.TabHeight, StepLive(i), 0, null));
        }

        DocumentRows(rows);
    }

    /// <summary>A press: a step opens its screen, the Chart the hub, LAUNCH leaves with the sortie's order.</summary>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var rail = Rail;
        int step = -1;
        for (int i = 0; i < rail.Count && step < 0; i++)
        {
            step = Key(rail[i].Label) == row.Key ? i : -1;
        }

        if (step < 0)
        {
            return ActivateDocument(row);
        }

        if (rail[step].Screen == null)
        {
            return Router.Launch();
        }

        if (!StepLive(step))
        {
            return null;
        }

        Go(step);
        return null;
    }

    /// <summary>Back: the briefing's onto the Contracts spread, as today's briefing board's; a later step's onto
    /// the briefing.</summary>
    public virtual bool Back()
    {
        if (Current <= 1)
        {
            Router.OpenTab(1);
        }
        else
        {
            Go(Current - 1);
        }

        return true;
    }

    /// <summary>The previous-tab and next-tab step, <paramref name="direction"/> -1 or 1: Briefing and Flight check
    /// in turn, the Chart before the briefing. It never steps onto LAUNCH, which only a press takes.</summary>
    public bool Step(int direction)
    {
        int next = Current + Math.Sign(direction);
        if (direction == 0 || next < 0 || next >= Rail.Count || Rail[next].Screen == null || !StepLive(next))
        {
            return false;
        }

        Go(next);
        return true;
    }

    /// <summary>The frame: the strategic chart on the table, and one page over it. The page holds the veil, the
    /// sheet with its map window and roll, the stopwatches and the document. The step plates stay on the rail.</summary>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        var state = Career.Current;
        if (state != null)
        {
            CareerMapPage.ChartSheets.Compose(layers, Career.Nations, state.Voyage.Moored, null);
        }

        // Laid as one page, so none of the chart's names show through the sheet or the document.
        var sheet = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        sheet.Fills.Add(new BoardFill(0f, CareerLogbookChrome.RailHeight, BoardFit.WideWidth, BoardFit.AuthoredHeight - CareerLogbookChrome.RailHeight, 26, 15, 8, Veil));
        sheet.Fills.Add(new BoardFill(MapWindow.X, MapWindow.Y, MapWindow.Width, MapWindow.Height, 236, 229, 200));
        var map = Map;
        if (map != null)
        {
            sheet.Pictures.Add(map.Value.Picture with { X = MapWindow.X, Y = MapWindow.Y, Width = MapWindow.Width, Height = MapWindow.Height });
        }

        sheet.Pictures.Add(CareerLogbookChrome.Picture("sortie_sheet", Sheet.X - SheetMargin, Sheet.Y - SheetMargin, 616f, 466f));
        sheet.Pictures.Add(CareerLogbookChrome.Picture("sortie_roll", Sheet.X + RollX - RollMargin, Sheet.Y + RollY - RollMargin, 47f, 469f));
        if (map != null)
        {
            ComposeMap(Window(map.Value.World), sheet);
        }

        float titleX = Sheet.X - SheetMargin + TitleX, titleY = Sheet.Y - SheetMargin + TitleY;
        var title = CareerLogbookChrome.Card(TitleTilt, titleX + 90f, titleY + 28.35f);
        title.Pictures.Add(CareerLogbookChrome.Picture("sortie_title", titleX - TitleMargin, titleY - TitleMargin, 192f, 69f));
        sheet.AddPage(title, 0f);
        if (state != null)
        {
            CareerChartPage.ComposeWatches(sheet, state, Watches);
        }

        ComposeDocument(rows, focus, sheet);
        int current = Current;
        for (int i = 0; i < rows.Count; i++)
        {
            bool focused = i == focus && !Chrome.Host.DialogOpen;
            if (i < Rail.Count)
            {
                Chrome.ComposeTab(rows[i], i == current, focused, layers);
            }
            else if (!rows[i].Covers)
            {
                ComposeRow(rows[i], focused, i, sheet);
            }
        }

        layers.AddPage(sheet, 0f);
    }

    /// <summary>The step's scrolled lists for the shell's wheel and walk; none by default.</summary>
    public virtual void Lists(List<OriginalList> lists)
    {
    }

    /// <summary><see cref="MapWindow"/> as a chart over <paramref name="world"/>, which places a world point in it.</summary>
    protected static EscapeMap Window(EscapeRect world) =>
        new(string.Empty, new BriefingPoint(MapWindow.X, MapWindow.Y), new EscapeRect(0, 0, (int)MapWindow.Width, (int)MapWindow.Height), world);

    /// <summary>What the step pins on its map through <paramref name="window"/>, over the sheet's frame; nothing by
    /// default.</summary>
    protected virtual void ComposeMap(EscapeMap window, BoardLayers layers)
    {
    }

    /// <summary>The document's rows after the steps; none by default.</summary>
    protected virtual void DocumentRows(List<OriginalRow> rows)
    {
    }

    /// <summary>A press on one of the document's rows.</summary>
    protected virtual MenuExit? ActivateDocument(OriginalRow row) => null;

    /// <summary>The step's document in <see cref="Document"/>, on the sheet's layers; nothing by default.</summary>
    protected virtual void ComposeDocument(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
    }

    /// <summary>One of the document's rows as drawn; the shell's own row by default.</summary>
    protected virtual void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) =>
        Chrome.Host.ComposeGenericRow(row, focused, index == Chrome.Host.PressedRow, index, layers);

    /// <summary>What the step puts back as it goes to another (<see cref="Go"/>); nothing by default.</summary>
    protected virtual void Leave()
    {
    }

    /// <summary>Whether rail step <paramref name="step"/> is live: a screen always, LAUNCH while the picks make an order.</summary>
    protected virtual bool StepLive(int step) => Rail[step].Screen != null || Router.Draft?.Order(out _) != null;

    /// <summary>Step <paramref name="step"/>: the Chart opens the hub, a page step its screen with the cursor on its plate.</summary>
    protected void Go(int step)
    {
        Leave();
        var screen = Rail[step].Screen!.Value;
        if (screen == OriginalScreen.CareerBridge)
        {
            Router.OpenTab(0);
            return;
        }

        Chrome.Host.Open(screen);
        Chrome.Host.FocusKey(Key(Rail[step].Label));
    }
}
