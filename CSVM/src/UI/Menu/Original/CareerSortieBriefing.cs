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
/// <see cref="CareerSortieDraft"/> the router's sortie host holds.
/// </summary>
internal sealed class CareerSortieBriefing : CareerSortiePage
{
    /// <summary>FLIGHT CHECK under the slip, the briefing board's key.</summary>
    public const string FlightCheckKey = nameof(BoardButton.GoToFlightCheck);

    /// <summary>BACK TO THE LOG under the slip, onto the Contracts spread as the briefing board's BACK TO THE BOARD.</summary>
    public const string LogKey = nameof(BoardButton.ReturnToCabin);

    /// <summary>The start mark's ring is this many pencil strokes, the map's first.</summary>
    internal const int MarkSegments = 16;

    // The start mark's radius, and the pencil line's dash and gap. A pin keeps Clear round its head and a count's label
    // beside it. A crowded pin tries the Aside steps, each Clear long, until it stands clear.
    private const float MarkRadius = 7f;
    private const float Dash = 6f;
    private const float DashGap = 4f;
    private const float Clear = 30f;
    private const float BadgeWidth = 20f;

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
    private static readonly BoardTint Graphite = new(58, 52, 46);

    private static readonly (int X, int Y)[] Aside =
        { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1), (2, 0), (-2, 0), (0, 2), (0, -2) };

    /// <summary>The briefing step of <paramref name="router"/>'s.</summary>
    public CareerSortieBriefing(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBriefing)
    {
    }

    /// <summary>The orders slip's body in the document column.</summary>
    internal static (float X, float Y, float Width, float Height) Slip { get; } = (Document.X + 5f, Document.Y + 5f, 392f, 467f);

    /// <summary>The draft's map cut to the window's shape.</summary>
    protected override (BoardPicture Picture, EscapeRect World)? Map => Router.Draft?.Window(MapWindow.Width / MapWindow.Height);

    /// <summary>Where the start mark stands in <paramref name="window"/>: the sortie's start. A start past the window's
    /// edge is held inside it, so the line still points its way.</summary>
    internal static (float X, float Y) StartMark(EscapeMap window, MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(mission);
        _ = window.TryProject(mission.PlayerStart.X, mission.PlayerStart.Z, out var at);
        float inset = MarkRadius + 1f;
        return (Math.Clamp(at.X, window.ScreenX0 + inset, window.ScreenX1 - inset), Math.Clamp(at.Y, window.ScreenY0 + inset, window.ScreenY1 - inset));
    }

    /// <summary>The pencilled start mark and its line to the first pinned objective. Then numbered pins on each objective's
    /// sites (their middle, or each base pad they stand on), red pins on threat clumps, each counted. Every pin stands
    /// clear: one that would overlap another moves aside on a pencilled leader. The flight check's and the debrief's
    /// charts show them too, and answers where each pinned objective's head stands for the debrief's stamps. On
    /// <paramref name="motion"/> the pins drop in one by one after the unroll and the line to the first marches.</summary>
    internal static IReadOnlyList<(int Objective, float X, float Y)> ComposePins(EscapeMap window, BoardLayers layers, MissionSpec mission,
        LogbookMotion? motion = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(mission);
        var start = StartMark(window, mission);
        for (int s = 0; s < MarkSegments; s++)
        {
            double a0 = Math.Tau * s / MarkSegments, a1 = Math.Tau * (s + 1) / MarkSegments;
            Pencil(layers, start.X + (MarkRadius * (float)Math.Cos(a0)), start.Y + (MarkRadius * (float)Math.Sin(a0)),
                start.X + (MarkRadius * (float)Math.Cos(a1)), start.Y + (MarkRadius * (float)Math.Sin(a1)));
        }

        Pencil(layers, start.X - 2f, start.Y, start.X + 2f, start.Y);
        var placed = new List<(float X0, float Y0, float X1, float Y1)> { (start.X - Clear / 2f, start.Y - Clear / 2f, start.X + Clear / 2f, start.Y + Clear / 2f) };
        var pins = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var objectives = new List<(int Index, BriefingPoint At, int Count)>();
        for (int i = 0; i < mission.Objectives.Count; i++)
        {
            foreach (var (x, z, count) in CareerSortieDraft.PinGroups(mission, CareerSortieDraft.Sites(mission, mission.Objectives[i])))
            {
                if (window.TryProject(x, z, out var at))
                {
                    objectives.Add((i, at, count));
                }
            }
        }

        // The first pin, then the line to it, which the other pins keep clear of so it never runs under one.
        (float X, float Y)? first = null;
        var spots = new List<(int Objective, float X, float Y)>();
        for (int n = 0; n < objectives.Count; n++)
        {
            var spot = Place(layers, (pins, motion, n), placed, "pin_objective", objectives[n].At, Number(objectives[n].Index), objectives[n].Count);
            spots.Add((objectives[n].Index, spot.X, spot.Y));
            if (n == 0)
            {
                first = spot;
                float dx = spot.X - start.X, dy = spot.Y - start.Y, length = MathF.Sqrt((dx * dx) + (dy * dy));
                for (float d = MarkRadius; d < length - (PinHead / 2f); d += 4f)
                {
                    float px = start.X + (dx * d / length), py = start.Y + (dy * d / length);
                    placed.Add((px - 2f, py - 2f, px + 2f, py + 2f));
                }
            }
        }

        int dropped = objectives.Count;
        foreach (var group in Clumps(window, CareerSortieDraft.Threats(mission)))
        {
            var (x, z) = Mean(group);
            if (window.TryProject(x, z, out var at))
            {
                Place(layers, (pins, motion, dropped++), placed, "pin_threat", at, null, group.Count);
            }
        }

        if (first is { } to)
        {
            Dashes(layers, start, to, MarkRadius + 2f, (PinHead / 2f) + 2f, motion?.March ?? 0f);
        }

        layers.AddPage(pins, 0f);
        return spots;
    }

    /// <summary>A pencil stroke on the chart.</summary>
    internal static void Pencil(BoardLayers layers, float x1, float y1, float x2, float y2) =>
        layers.Strokes.Add(new BoardStroke(x1, y1, x2, y2, Graphite.R, Graphite.G, Graphite.B, 0.85f));

    /// <summary>A dashed pencil line from <paramref name="from"/> to <paramref name="to"/>, kept <paramref name="skipFrom"/> and
    /// <paramref name="skipTo"/> short of its ends. Its dashes stand <paramref name="march"/> further along it, wrapping round a
    /// dash and a gap, so a running march moves them toward <paramref name="to"/>. The Chart's route takes it too.</summary>
    internal static void Dashes(BoardLayers layers, (float X, float Y) from, (float X, float Y) to, float skipFrom, float skipTo, float march = 0f)
    {
        ArgumentNullException.ThrowIfNull(layers);
        float dx = to.X - from.X, dy = to.Y - from.Y, length = MathF.Sqrt((dx * dx) + (dy * dy));
        if (length <= skipFrom + skipTo)
        {
            return;
        }

        float ux = dx / length, uy = dy / length, phase = march % (Dash + DashGap);
        for (float d = phase > 0f ? skipFrom + phase - Dash - DashGap : skipFrom; d < length - skipTo; d += Dash + DashGap)
        {
            float s = Math.Max(d, skipFrom), e = Math.Min(d + Dash, length - skipTo);
            if (e > s)
            {
                Pencil(layers, from.X + (ux * s), from.Y + (uy * s), from.X + (ux * e), from.Y + (uy * e));
            }
        }
    }

    /// <summary>A Legends mission's original briefing on the window (C22): the reveal's pictures and lines at its end. Each
    /// goes through <paramref name="window"/>, whose world is the band of the briefing board shown. One whose anchor
    /// falls off the band is left out, so none hangs over the sheet's frame.</summary>
    internal static void ComposeStory(EscapeMap window, BoardLayers layers, LegendsBriefing story)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(story);
        float scale = (window.ScreenX1 - window.ScreenX0) / window.World.Width;
        foreach (var picture in story.Pictures)
        {
            if (window.TryProject(picture.X, -picture.Y, out var at))
            {
                // A corner-placed picture grows from its corner, so it keeps its place on the scaled map.
                layers.Pictures.Add(picture with { X = at.X, Y = at.Y, Scale = picture.Scale * scale, FromCorner = !picture.Centered });
            }
        }

        foreach (var line in story.Strokes)
        {
            if (window.TryProject(line.X1, -line.Y1, out var from) && window.TryProject(line.X2, -line.Y2, out var to))
            {
                layers.Strokes.Add(line with { X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y });
            }
        }
    }

    /// <summary>A Legends mission's terms (C22): its fee and fame, the act's bonus on its last mission, the story's sides.
    /// Last comes the plane the original awards on it.</summary>
    internal static IReadOnlyList<string> StoryTerms(CareerState state, int seq)
    {
        ArgumentNullException.ThrowIfNull(state);
        var terms = new List<string>();
        if (state.Legends.Running is not { } act || act.Act.Missions.FirstOrDefault(m => m.Seq == seq) is not { } mission)
        {
            return terms;
        }

        string Name(string? id) => id == null ? "the gang itself" : Factions.Shipped.Of(id)?.Name ?? id;
        terms.Add(string.Format(CultureInfo.InvariantCulture, "Fee {0}, fame +{1}", CareerWords.Money(state.Legends.Scaled(mission.Fee)), mission.Fame));
        if (act.Act.Missions[^1] == mission)
        {
            terms.Add("Act bonus " + CareerWords.Money(state.Legends.Scaled(act.Act.Bonus)));
        }

        terms.Add("For " + Name(mission.Employer) + ", against " + Name(mission.Target));
        foreach (var reward in Session.Campaign.CampaignProgression.MissionRewards.Where(r => r.Ordinal == seq + 1 && r.AwardsAircraft))
        {
            terms.Add("Plane: " + reward.Name);
        }

        return terms;
    }

    /// <summary>The sortie's pins (<see cref="ComposePins"/>), or a Legends mission's original briefing.</summary>
    protected override void ComposeMap(EscapeMap window, BoardLayers layers)
    {
        if (Router.Draft?.Story is { } story)
        {
            ComposeStory(window, layers, story);
        }
        else if (Router.Draft?.Mission is { } mission)
        {
            ComposePins(window, layers, mission, Chrome.Motion);
        }
    }

    /// <summary>FLIGHT CHECK and BACK TO THE LOG under the slip.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        float width = (Slip.Width - FootPlaqueGap) / 2f, y = Slip.Y + Slip.Height + 10f;
        rows.Add(new OriginalRow(FlightCheckKey, "FLIGHT CHECK", OriginalRowKind.TextButton, Slip.X, y, width, FootPlaqueHeight, true, 0, null));
        rows.Add(new OriginalRow(LogKey, Router.Sortie.Following ? "LEAVE" : "BACK TO THE LOG", OriginalRowKind.TextButton, Slip.X + width + FootPlaqueGap, y, width, FootPlaqueHeight, true, 0, null));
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
        if (Router.Draft is { Story: { } story } legends)
        {
            ComposeStorySlip(legends, story, layers);
            return;
        }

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
    private static void Pin(BoardLayers layers, string slot, float x, float y, float size, string? number, int count = 1)
    {
        bool blank = number == null && slot == "pin_objective";
        float head = size * PinHead / PinFrame;
        layers.Pictures.Add(Picture(slot, x - (size / 2f), y - (size / 2f), PinFrame, PinFrame, drawnWidth: size, drawnHeight: size) with
        { Tint = blank ? Unpinned : null });
        if (number != null)
        {
            float type = ChromeType.Size(size < PinFrame ? ChromeSize.Readout : ChromeSize.Note);
            layers.Lines.Add(new BoardLine(number, x - (head / 2f), BoardLine.InkCentredTop(y - (head / 2f), head, type), head, type, BoardInk.Row,
                Justify: BoardJustify.Center, Bold: true, Colour: PinInk));
        }

        if (count > 1)
        {
            // The count on a scrap of paper at the head's right, so it reads over any map.
            float type = ChromeType.Size(ChromeSize.Readout), left = x + (head / 2f) + 1f, top = y - 1f;
            layers.Fills.Add(new BoardFill(left, top, BadgeWidth, 11f, 236, 229, 200, 0.9f));
            layers.Lines.Add(new BoardLine("x" + count.ToString(CultureInfo.InvariantCulture), left, BoardLine.InkCentredTop(top, 11f, type), BadgeWidth,
                type, BoardInk.Row, Justify: BoardJustify.Center, Bold: true, Colour: Ink));
        }
    }

    // A pin for `count` sites at `at`, moved to the first Aside step where it overlaps nothing placed and stays in the
    // window. A moved pin hangs on a pencilled leader from `at`. Answers where the pin's head stands. While it drops after the
    // unroll, in its turn `drop.Index`, the pin lies on a page of its own laid into `drop.Pins`.
    private static (float X, float Y) Place(BoardLayers layers, (BoardLayers Pins, LogbookMotion? Motion, int Index) drop,
        List<(float X0, float Y0, float X1, float Y1)> placed, string slot, BriefingPoint at, string? number, int count)
    {
        float badge = count > 1 ? BadgeWidth : 0f, half = Clear / 2f;
        (float X, float Y) spot = (at.X, at.Y);
        foreach (var (dx, dy) in Aside)
        {
            float x = Math.Clamp(at.X + (dx * Clear), MapWindow.X + half, MapWindow.X + MapWindow.Width - half - badge);
            float y = Math.Clamp(at.Y + (dy * Clear), MapWindow.Y + half, MapWindow.Y + MapWindow.Height - half);
            if (!placed.Any(p => x - half < p.X1 && x + half + badge > p.X0 && y - half < p.Y1 && y + half > p.Y0))
            {
                spot = (x, y);
                break;
            }
        }

        placed.Add((spot.X - half, spot.Y - half, spot.X + half + badge, spot.Y + half));
        if (spot != (at.X, at.Y))
        {
            Dashes(layers, (at.X, at.Y), spot, 0f, PinHead / 2f);
        }

        // A pin still dropping lies on a page of its own; one that has landed shares the page, as every pin does without a motion.
        var pins = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        drop.Motion?.Drop(pins, LogbookArrival.Unroll, LogbookMotion.UnrollTime + (drop.Index * LogbookMotion.PinStagger), LogbookMotion.PinTime, spot);
        pins = pins.Fade < 1f || pins.Shift != default ? pins : drop.Pins;
        Pin(pins, slot, spot.X, spot.Y, PinFrame, number, count);
        if (pins != drop.Pins)
        {
            drop.Pins.AddPage(pins, 0f);
        }

        return spot;
    }

    // Threats whose points in the window stand within a pin's room of a clump's first, clumped; those off the window drop.
    private static List<List<(float X, float Z)>> Clumps(EscapeMap window, IReadOnlyList<(float X, float Z)> threats)
    {
        var clumps = new List<(BriefingPoint At, List<(float X, float Z)> Members)>();
        foreach (var threat in threats)
        {
            if (!window.TryProject(threat.X, threat.Z, out var at))
            {
                continue;
            }

            int near = clumps.FindIndex(c => Math.Abs(c.At.X - at.X) < Clear * 1.5f && Math.Abs(c.At.Y - at.Y) < Clear * 1.5f);
            if (near < 0)
            {
                clumps.Add((at, new List<(float X, float Z)> { threat }));
            }
            else
            {
                clumps[near].Members.Add(threat);
            }
        }

        return clumps.ConvertAll(c => c.Members);
    }

    // The mean world position of some sites, an objective's pin.
    private static (float X, float Z) Mean(IReadOnlyList<(float X, float Z)> points) => (points.Average(p => p.X), points.Average(p => p.Z));

    private static string Number(int objective) => (objective + 1).ToString(CultureInfo.InvariantCulture);

    // The briefing's objective lines, which the slip lists under its own heading.
    private static bool Objective(string line) =>
        line.StartsWith("Primary: ", StringComparison.Ordinal) || line.StartsWith("Secondary: ", StringComparison.Ordinal);

    // The story's slip: its head and the mission's long name, then the original's objectives note and the career's terms.
    private void ComposeStorySlip(CareerSortieDraft draft, LegendsBriefing story, BoardLayers layers)
    {
        var slip = Card(SlipTilt, Slip.X + (Slip.Width / 2f), Slip.Y + (Slip.Height / 2f));
        slip.Pictures.Add(Picture("orders_slip", Slip.X - SlipMargin, Slip.Y - SlipMargin, 408f, 483f));
        float x = Slip.X + Inset, width = Slip.Width - (2f * Inset);
        Write(slip, "SORTIE ORDERS", x, Slip.Y + 12f, width, RowSize, bold: true);
        Write(slip, story.Name, x, Slip.Y + 34f, width, DetailSize, bold: true);
        var terms = StoryTerms(draft.State, story.Mission.Seq);
        float foot = Slip.Y + Slip.Height - 12f - Pitch - (Math.Max(1, terms.Count) * Pitch), top = Slip.Y + 54f;
        Write(slip, "OBJECTIVES", x, top, width, DetailSize, bold: true);
        slip.Lines.Add(new BoardLine(story.Objectives.Count > 0 ? string.Join("\n", story.Objectives) : None, x, top + Pitch, width, DetailSize, BoardInk.Row, Colour: Ink)
        {
            Height = foot - Gap - top - Pitch,
        });
        Write(slip, "TERMS", x, foot, width, DetailSize, bold: true);
        for (int i = 0; i < terms.Count; i++)
        {
            Write(slip, terms[i], x, foot + Pitch + (i * Pitch), width, DetailSize, bold: false);
        }

        layers.AddPage(slip, 0f);
    }

    // The slip's sections. An objective carries its pin's number while its pin lands in the window; one without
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
            bool pinned = window != null && CareerSortieDraft.PinGroups(mission, CareerSortieDraft.Sites(mission, o)).Any(g => window.TryProject(g.X, g.Z, out _));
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
