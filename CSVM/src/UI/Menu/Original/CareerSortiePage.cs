using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// One step of a sortie on the logbook's table, the sortie page base beside <see cref="CareerLogbookPage"/>.
/// A sortie chart lies unrolled at the left over the strategic chart, dimmed. Its title card, naming where the chart is,
/// lies thrown on it, clear of its grid; the heat and fame stopwatches stay on the Chart. The rail shows the steps
/// (Chart, Briefing, Flight check); LAUNCH is the flight check's plaque alone. A step's page puts its document in <see cref="Document"/>
/// and its map in the sheet's window (<see cref="Map"/>); the base leaves both empty. Placement is the prototype's sortie
/// screens at 1/1.2.
/// </summary>
internal class CareerSortiePage
{
    /// <summary>A step's row key ahead of its word, as <c>LB_STEP_BRIEFING</c>.</summary>
    public const string StepKeyPrefix = "LB_STEP_";

    /// <summary>The step plates: four would share the rail's span the ten tabs take.</summary>
    internal const float StepPitch = 183.75f;
    internal const float StepWidth = 181.25f;

    /// <summary>The roll's frame's left on the sheet's frame, where an unrolling blueprint's roll lands too.</summary>
    internal const float RollAt = RollX - RollMargin + SheetMargin;

    /// <summary>The sortie's steps in rail order: each one's key word, the key of its line and its screen. The Chart is the hub.</summary>
    internal static readonly (string Word, string Line, OriginalScreen Screen)[] Steps =
    {
        ("CHART", "career.chart", OriginalScreen.CareerBridge),
        ("BRIEFING", "career_sortie.briefing", OriginalScreen.CareerBriefing),
        ("FLIGHT CHECK", "career_sortie.flight_check", OriginalScreen.CareerFlightCheck),
    };

    // The sortie sheet's and the roll's frames round their bodies, and the roll's body on the sheet's (slots.json).
    private const float SheetMargin = 16f;
    private const float RollMargin = 11f;
    private const float RollX = 570f;
    private const float RollY = -6.7f;
    private const float SheetFrameWidth = 616f;

    // How far past the board's right edge a sliding clipboard starts, its frame and shadow clear of the screen.
    private const float SlideClear = 40f;

    // The title card's frame round its body, its body on the sheet's frame (slots.json), and its tilt in degrees.
    private const float TitleMargin = 6f;
    private const float TitleX = 39.3f;
    private const float TitleY = 369.3f;
    private const float TitleTilt = -1.5f;

    // The title card's body (slots.json) and the name's inset inside its border.
    private const float TitleWidth = 180f;
    private const float TitleHeight = 56.7f;
    private const float TitleInset = 10f;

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

    /// <summary>The roll's frame's top on the board.</summary>
    internal static float RollTop => Sheet.Y + RollY - RollMargin;

    /// <summary>The sheet's map window, where the sortie's map picture shows.</summary>
    internal static (float X, float Y, float Width, float Height) MapWindow { get; } = (Sheet.X + 12f, Sheet.Y + 12f, 560f, 410f);

    /// <summary>The step's document column right of the roll, plaques included: the clipboard's body at the top.</summary>
    internal static (float X, float Y, float Width, float Height) Document { get; } = (637f, 58f, 403f, 534f);

    /// <summary>The logbook's router, holding the doors and the sortie's draft.</summary>
    protected OriginalLogbookScreen Router { get; }

    /// <summary>The career the step reads and acts through.</summary>
    protected CareerFeature Career { get; }

    /// <summary>The logbook chrome the step draws with.</summary>
    protected CareerLogbookChrome Chrome { get; }

    /// <summary>The sortie's map in the window: its picture, stretched to <see cref="MapWindow"/>, and the world
    /// rectangle it shows, which the pins go through (<see cref="ComposeMap"/>). Null leaves the bare paper.</summary>
    protected virtual (BoardPicture Picture, EscapeRect World)? Map => null;

    /// <summary>Whether the document comes in from the right edge rather than dropping as the orders slip does. A clipboard
    /// does, the user's call: "Clipboard can come in from the side for sorties". False by default.</summary>
    protected virtual bool DocumentSlides => false;

    /// <summary>The rail's steps, the sortie's (<see cref="Steps"/>) by default.</summary>
    protected virtual IReadOnlyList<(string Word, string Line, OriginalScreen Screen)> Rail => Steps;

    /// <summary>The name the title card writes, where the chart is (<see cref="CareerSortieDraft.ChartName"/>); none
    /// lays no card.</summary>
    protected virtual string? Title => Router.Draft?.ChartName;

    private int Current => RailStep(Chrome.Host.Screen);

    /// <summary>The row key of step <paramref name="step"/>.</summary>
    public static string StepKey(int step) => Key(Steps[step].Word);

    /// <summary>The row key of the step whose key word is <paramref name="word"/>.</summary>
    public static string Key(string word) => StepKeyPrefix + word.Replace(' ', '_');

    /// <summary>Whether the page draws <paramref name="screen"/>: its own by default.</summary>
    public virtual bool Shows(OriginalScreen screen) => screen == Screen;

    /// <summary>The rail's steps, then the document's rows.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var rail = Rail;
        for (int i = 0; i < rail.Count; i++)
        {
            rows.Add(new OriginalRow(Key(rail[i].Word), Lines.Text(rail[i].Line), OriginalRowKind.TextButton, CareerLogbookChrome.TabX + (i * StepPitch),
                CareerLogbookChrome.TabY, StepWidth, CareerLogbookChrome.TabHeight, StepLive(i), 0, null));
        }

        DocumentRows(rows);
    }

    /// <summary>A press: a step opens its screen, the Chart the hub.</summary>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var rail = Rail;
        int step = -1;
        for (int i = 0; i < rail.Count && step < 0; i++)
        {
            step = Key(rail[i].Word) == row.Key ? i : -1;
        }

        if (step < 0)
        {
            return ActivateDocument(row);
        }

        if (StepLive(step))
        {
            Go(step);
        }

        return null;
    }

    /// <summary>Back: the briefing's onto the Contracts spread, as today's briefing board's; a later step's onto the briefing.
    /// A Legends mission's briefing goes back to the Chart it was flown from.</summary>
    public virtual bool Back()
    {
        if (Current <= 1 && Router.Sortie.Following)
        {
            // A co-op guest has no log to go back to; it is asked whether to leave the session.
            return Router.AskLeave();
        }

        if (Current <= 1)
        {
            Router.OpenTab(Router.Draft?.Story != null ? 0 : 1);
        }
        else
        {
            Go(Current - 1);
        }

        return true;
    }

    /// <summary>The previous-tab and next-tab step, <paramref name="direction"/> -1 or 1: Briefing and Flight check
    /// in turn, the Chart before the briefing, no wrap at either end.</summary>
    public bool Step(int direction)
    {
        int next = Current + Math.Sign(direction);
        if (direction == 0 || next < 0 || next >= Rail.Count || !StepLive(next))
        {
            return false;
        }

        Go(next);
        return true;
    }

    /// <summary>A sideways step on the focused row where it changes a value there; none by default.</summary>
    public virtual bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction) => false;

    /// <summary>An up or down press that scrolls the document under the focused row rather than moving the focus; none by
    /// default.</summary>
    public virtual bool StepVertical(IReadOnlyList<OriginalRow> rows, int focus, int direction) => false;

    /// <summary>The frame: the strategic chart on the table, and one page over it. The page holds the veil, the
    /// sheet with its map window and roll, the stopwatches and the document. The step plates stay on the rail.</summary>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        var state = Career.Current;
        var motion = Chrome.Motion;
        if (state != null)
        {
            CareerChartPage.Sheets.Compose(layers, state.Voyage.Moored, null, motion.Bob);
        }

        var sheet = ComposeSheet(Map, Title, motion.Unroll, ComposeMap);

        // The document and its rows drop as one: after the unroll, or as a step changes it.
        var document = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        ComposeDocument(rows, focus, document);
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
                ComposeRow(rows[i], focused, i, document);
            }
        }

        motion.DropDocument(document, (Document.X + (Document.Width / 2f), Document.Y + (Document.Height / 2f)),
            DocumentSlides ? BoardFit.WideWidth - Document.X + SlideClear : 0f);
        sheet.AddPage(document, 0f);
        layers.AddPage(sheet, 0f);
    }

    /// <summary>The step's scrolled lists for the shell's wheel and walk; none by default.</summary>
    public virtual void Lists(List<OriginalList> lists)
    {
    }

    /// <summary>The sortie sheet as one page over the veil: <paramref name="map"/> in its window, the paper and the roll. On it
    /// lie what <paramref name="pins"/> lays and the title card naming <paramref name="title"/>. It stands
    /// <paramref name="unroll"/> of the way open, the map's pins waiting until it is out. The career sortie's loading and
    /// pause screens lay it too (G91).</summary>
    internal static BoardLayers ComposeSheet((BoardPicture Picture, EscapeRect World)? map, string? title, float unroll, Action<EscapeMap, BoardLayers> pins)
    {
        ArgumentNullException.ThrowIfNull(pins);

        // Laid as one page, so none of the chart's names show through the sheet or the document. The sheet unrolls from its
        // left edge, the roll at the paper's edge; what lies on the paper waits until it is out.
        var sheet = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        float frame = Sheet.X - SheetMargin;
        float edge = frame + (SheetFrameWidth * unroll);
        sheet.Fills.Add(new BoardFill(0f, CareerLogbookChrome.RailHeight, BoardFit.WideWidth, BoardFit.AuthoredHeight - CareerLogbookChrome.RailHeight, 26, 15, 8, Veil));
        if (edge > MapWindow.X)
        {
            sheet.Fills.Add(new BoardFill(MapWindow.X, MapWindow.Y, Math.Min(MapWindow.Width, edge - MapWindow.X), MapWindow.Height, 236, 229, 200));
        }

        if (map != null && LogbookMotion.Unrolled(map.Value.Picture with { X = MapWindow.X, Y = MapWindow.Y, Width = MapWindow.Width, Height = MapWindow.Height }, edge) is { } shown)
        {
            sheet.Pictures.Add(shown);
        }

        if (LogbookMotion.Unrolled(CareerLogbookChrome.Picture("sortie_sheet", frame, Sheet.Y - SheetMargin, SheetFrameWidth, 466f), edge) is { } paper)
        {
            sheet.Pictures.Add(paper);
        }

        // The roll rides over the paper's edge, landing where the slot puts it.
        sheet.Pictures.Add(CareerLogbookChrome.Picture("sortie_roll", frame + (RollAt * unroll), RollTop, 47f, 469f));
        if (map != null && unroll >= 1f)
        {
            pins(Window(map.Value.World), sheet);
        }

        // A chart with no name to give lays no title card.
        if (title is { } name)
        {
            float titleX = Sheet.X - SheetMargin + TitleX, titleY = Sheet.Y - SheetMargin + TitleY;
            var card = CareerLogbookChrome.Card(TitleTilt, titleX + (TitleWidth / 2f), titleY + (TitleHeight / 2f));
            card.Fade = edge >= titleX + TitleWidth ? 1f : 0f;
            card.Pictures.Add(CareerLogbookChrome.Picture("sortie_title", titleX - TitleMargin, titleY - TitleMargin, 192f, 69f));

            // A map's cartouche: the place in capitals, centred on the card. Bold capitals run about half their size wide, so
            // a longer name takes two lines; the renderer shrinks a block that still runs over.
            float size = ChromeType.Size(ChromeSize.Body), width = TitleWidth - (2f * TitleInset);
            int lines = name.Length * 0.5f * size > width ? 2 : 1;
            card.Lines.Add(new BoardLine(name.ToUpperInvariant(), titleX + TitleInset, BoardLine.InkCentredTop(titleY, TitleHeight, size) - ((lines - 1) * size * 0.6f),
                width, size, BoardInk.Row, Justify: BoardJustify.Center, Bold: true, Colour: CareerLogbookChrome.Ink)
            {
                Height = lines * size * 1.25f,
            });
            sheet.AddPage(card, 0f);
        }

        return sheet;
    }

    /// <summary>The rail step that opens <paramref name="screen"/>, -1 for none.</summary>
    internal int RailStep(OriginalScreen screen)
    {
        var rail = Rail;
        for (int i = 0; i < rail.Count; i++)
        {
            if (rail[i].Screen == screen)
            {
                return i;
            }
        }

        return -1;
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

    /// <summary>Whether rail step <paramref name="step"/> is live; every step by default, but the Chart on a co-op guest.</summary>
    protected virtual bool StepLive(int step) => step > 0 || !Router.Sortie.Following;

    /// <summary>Step <paramref name="step"/>: the Chart opens the hub, a page step its screen with the cursor on its plate.</summary>
    protected void Go(int step)
    {
        Leave();
        var screen = Rail[step].Screen;
        if (screen == OriginalScreen.CareerBridge)
        {
            Router.OpenTab(0);
            return;
        }

        Chrome.Host.Open(screen);
        Chrome.Host.FocusKey(Key(Rail[step].Word));
    }
}
