using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The sortie's briefing on the sortie chart. The map window shows the draft's map, the chapter's sheet or a generated
/// world's chart. A numbered pin stands on each objective's site and a red pin on each known threat. Beside it lies the
/// typed orders slip, thrown at a slight tilt, over FLIGHT CHECK and BACK TO THE LOG. The content is the
/// <see cref="CareerSortieDraft"/> the scrapbook's sortie host holds.
/// </summary>
internal sealed class CareerSortieBriefing : CareerSortiePage
{
    /// <summary>FLIGHT CHECK under the slip, the briefing board's key.</summary>
    public const string FlightCheckKey = nameof(BoardButton.GoToFlightCheck);

    /// <summary>BACK TO THE LOG under the slip, onto the Contracts spread as the briefing board's BACK TO THE BOARD.</summary>
    public const string LogKey = nameof(BoardButton.ReturnToCabin);

    // The orders slip's frame round its body (slots.json) and its tilt, the prototype's 0.7 degrees.
    private const float SlipMargin = 8f;
    private const float SlipTilt = 0.7f;

    // The typing's inset from the slip's edges, a line's pitch, the room above a section's heading and an objective's
    // pitch, which holds its small pin.
    private const float Inset = 16f;
    private const float Pitch = 15f;
    private const float Gap = 6f;
    private const float ObjectivePitch = 19f;

    // A pin's frame and its head about the frame's middle (slots.json), and the small pin beside an objective's row.
    private const float PinFrame = 38f;
    private const float PinHead = 22f;
    private const float RowPin = 28f;

    // What an empty section reads.
    private const string None = "None.";

    private static readonly BoardTint PinInk = new(255, 255, 255);
    private static readonly BoardTint Unpinned = new(150, 150, 150);

    /// <summary>The briefing step of <paramref name="router"/>'s.</summary>
    public CareerSortieBriefing(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBriefing)
    {
    }

    /// <summary>The orders slip's body in the document column.</summary>
    internal static (float X, float Y, float Width, float Height) Slip { get; } = (Document.X + 5f, Document.Y + 5f, 392f, 467f);

    /// <summary>The draft's map cut to the window's shape.</summary>
    protected override (BoardPicture Picture, EscapeRect World)? Map => Router.Draft?.Window(MapWindow.Width / MapWindow.Height);

    /// <summary>The known threats' red pins, then each objective's numbered pin on its sites that land in the window.</summary>
    protected override void ComposeMap(EscapeMap window, BoardLayers layers)
    {
        if (Router.Draft?.Mission is not { } mission)
        {
            return;
        }

        foreach (var (x, z) in CareerSortieDraft.Threats(mission))
        {
            if (window.TryProject(x, z, out var at))
            {
                Pin(layers, "pin_threat", at.X, at.Y, PinFrame, null);
            }
        }

        for (int i = 0; i < mission.Objectives.Count; i++)
        {
            foreach (var (x, z) in CareerSortieDraft.Sites(mission, mission.Objectives[i]))
            {
                if (window.TryProject(x, z, out var at))
                {
                    Pin(layers, "pin_objective", at.X, at.Y, PinFrame, Number(i));
                }
            }
        }
    }

    /// <summary>FLIGHT CHECK and BACK TO THE LOG under the slip.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        float width = (Slip.Width - FootPlaqueGap) / 2f, y = Slip.Y + Slip.Height + 10f;
        rows.Add(new OriginalRow(FlightCheckKey, "FLIGHT CHECK", OriginalRowKind.TextButton, Slip.X, y, width, FootPlaqueHeight, true, 0, null));
        rows.Add(new OriginalRow(LogKey, "BACK TO THE LOG", OriginalRowKind.TextButton, Slip.X + width + FootPlaqueGap, y, width, FootPlaqueHeight, true, 0, null));
    }

    /// <summary>FLIGHT CHECK steps on; BACK TO THE LOG goes back.</summary>
    protected override MenuExit? ActivateDocument(OriginalRow row)
    {
        if (row.Key == FlightCheckKey)
        {
            Go(2);
        }
        else if (row.Key == LogKey)
        {
            Back();
        }

        return null;
    }

    /// <summary>The orders slip: its head, the job and the briefing's text. The objectives, the bonus, the known threats
    /// and the terms stack up from its foot. The text takes the room left and shrinks to fit it.</summary>
    protected override void ComposeDocument(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        if (Router.Draft is not { } draft || draft.State.Jobs.ActiveContract is not { } job)
        {
            return;
        }

        var slip = Card(SlipTilt, Slip.X + (Slip.Width / 2f), Slip.Y + (Slip.Height / 2f));
        slip.Pictures.Add(Picture("orders_slip", Slip.X - SlipMargin, Slip.Y - SlipMargin, 408f, 483f));
        float x = Slip.X + Inset, width = Slip.Width - (2f * Inset);
        Write(slip, "SORTIE ORDERS", x, Slip.Y + 12f, width, RowSize, bold: true);
        Write(slip, CareerContractsContent.BoardHead(draft.State, job, Career.Weather), x, Slip.Y + 34f, width, DetailSize, bold: true);

        var sections = Sections(draft, job);
        float top = Slip.Y + Slip.Height - 12f - sections.Sum(s => Gap + Pitch + (s.Lines.Count * (s.Heading == "OBJECTIVES" ? ObjectivePitch : Pitch)));
        float text = Slip.Y + 54f;
        // ponytail: a briefing longer than the room shrinks; phase 6's original briefings may want the slip's further sheets.
        slip.Lines.Add(new BoardLine(string.Join("\n", draft.Briefing.Where(l => !Objective(l))), x, text, width, DetailSize, BoardInk.Row, Colour: Ink)
        {
            Height = top - Gap - text,
        });
        foreach (var (heading, lines) in sections)
        {
            top += Gap;
            Write(slip, heading, x, top, width, DetailSize, bold: true);
            top += Pitch;
            bool objectives = heading == "OBJECTIVES";
            foreach (var (line, pin) in lines)
            {
                float indent = objectives ? 20f : 0f;
                if (objectives && line != None)
                {
                    Pin(slip, "pin_objective", x + 8f, top + 8f, RowPin, pin);
                }

                Write(slip, line, x + indent, top, width - indent, DetailSize, bold: false);
                top += objectives ? ObjectivePitch : Pitch;
            }
        }

        layers.AddPage(slip, 0f);
    }

    /// <summary>The two plaques.</summary>
    protected override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) => Chrome.ComposePlaque(row, focused, layers);

    // A pin whose head stands on (x, y), drawn `size` square, with its number on the head. An objective's row pin with
    // no number is greyed: the objective has no pin on the chart.
    private static void Pin(BoardLayers layers, string slot, float x, float y, float size, string? number)
    {
        bool blank = number == null && slot == "pin_objective";
        layers.Pictures.Add(Picture(slot, x - (size / 2f), y - (size / 2f), PinFrame, PinFrame, drawnWidth: size, drawnHeight: size) with
        { Tint = blank ? Unpinned : null });
        if (number != null)
        {
            float head = size * PinHead / PinFrame, type = ChromeType.Size(size < PinFrame ? ChromeSize.Readout : ChromeSize.Note);
            layers.Lines.Add(new BoardLine(number, x - (head / 2f), BoardLine.InkCentredTop(y - (head / 2f), head, type), head, type, BoardInk.Row,
                Justify: BoardJustify.Center, Bold: true, Colour: PinInk));
        }
    }

    private static string Number(int objective) => (objective + 1).ToString(CultureInfo.InvariantCulture);

    // The briefing's objective lines, which the slip lists under its own heading.
    private static bool Objective(string line) =>
        line.StartsWith("Primary: ", StringComparison.Ordinal) || line.StartsWith("Secondary: ", StringComparison.Ordinal);

    // The slip's sections. An objective carries its pin's number while a site of it lands in the window; one without
    // gets a grey pin with none. The bonus names what the radio revealed and counts what it cannot read. The threats are the revealed
    // ambush or double-cross, the weather and the night.
    private List<(string Heading, List<(string Line, string? Pin)> Lines)> Sections(CareerSortieDraft draft, Contract job)
    {
        var state = draft.State;
        var weather = Career.Weather;
        var objectives = new List<(string, string?)>();
        var window = Map is { } map ? Window(map.World) : null;
        for (int i = 0; draft.Mission is { } mission && i < mission.Objectives.Count; i++)
        {
            var o = mission.Objectives[i];
            bool pinned = window != null && CareerSortieDraft.Sites(mission, o).Any(s => window.TryProject(s.X, s.Z, out _));
            string line = (o.Primary ? "Primary: " : "Secondary: ") + CareerBriefing.Objective(o);
            objectives.Add((line + ".", pinned ? Number(i) : null));
        }

        var revealed = CareerContractsContent.Revealed(state, job, weather);
        var bonus = revealed.Where(l => l.StartsWith("Bonus: ", StringComparison.Ordinal)).Select(l => (l["Bonus: ".Length..], (string?)null)).ToList();
        var m = CareerContractsContent.Modifiers(state, job, weather);
        int unread = m.Hidden - state.Jobs.Reveals(m.Hidden);
        if (unread > 0)
        {
            bonus.Add((string.Format(CultureInfo.InvariantCulture, "{0} more item{1} the radio room cannot read yet.", unread, unread == 1 ? string.Empty : "s"), null));
        }

        var threats = revealed.Where(l => !l.StartsWith("Bonus: ", StringComparison.Ordinal)).Select(l => (l, (string?)null)).ToList();
        if (m.Weather is { } w)
        {
            threats.Add(("Weather: " + w.Label, null));
        }

        if (m.Night)
        {
            threats.Add(("Night", null));
        }

        var terms = Enumerable.Range(0, CareerContractsContent.TermWords.Length)
            .Select(t => (CareerContractsContent.TermText(state, job, job.Terms, t), (string?)null)).ToList();
        return new[] { ("OBJECTIVES", objectives), ("BONUS", bonus), ("KNOWN THREATS", threats), ("TERMS", terms) }
            .Select(s => (s.Item1, s.Item2.Count > 0 ? s.Item2 : new List<(string, string?)> { (None, null) })).ToList();
    }
}
