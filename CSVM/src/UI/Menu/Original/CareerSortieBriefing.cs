using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Screens;
using CSVM.Utils;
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

    /// <summary>REPLAY between them on a playing Legends briefing, the campaign briefing's REPLAY BRIEFING.</summary>
    public const string ReplayKey = nameof(BoardButton.ReplayBriefing);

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

    // The typing's inset from the slip's edges, a line's pitch and the room above a section's heading.
    private const float Inset = 16f;
    private const float Pitch = 15f;
    private const float Gap = 6f;

    // A pin's frame and its head about the frame's middle (slots.json).
    private const float PinFrame = 38f;
    private const float PinHead = 22f;

    // Half a plane icon, the room one held at the window's edge keeps.
    private const float PlaneHalf = 16f;

    private static readonly BoardTint PinInk = new(255, 255, 255);
    private static readonly BoardTint Graphite = new(58, 52, 46);

    private static readonly (int X, int Y)[] Aside =
        { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1), (2, 0), (-2, 0), (0, 2), (0, -2) };

    /// <summary>The briefing step of <paramref name="router"/>'s.</summary>
    public CareerSortieBriefing(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBriefing)
    {
    }

    /// <summary>Where a career sortie's loading screen stands its propeller, the lamp bar beside it, under the slip (G91).
    /// TUNE: the pair centred in the document column at the blackboard's own height.</summary>
    internal static (float X, float Y) LoadPropellerAt => (Document.X + 74f, 549f);

    /// <summary>The orders slip's body in the document column.</summary>
    internal static (float X, float Y, float Width, float Height) Slip { get; } = (Document.X + 5f, Document.Y + 5f, 392f, 467f);

    /// <summary>The draft's map cut to the window's shape.</summary>
    protected override (BoardPicture Picture, EscapeRect World)? Map => Router.Draft?.Window(MapWindow.Width / MapWindow.Height);

    // What an empty section reads.
    private static string None => Lines.Text("career_sortie.none");

    /// <summary>Where the start mark stands in <paramref name="window"/>: the sortie's start. A start past the window's
    /// edge is held inside it, so the line still points its way.</summary>
    internal static (float X, float Y) StartMark(EscapeMap window, MissionSpec mission)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(mission);
        return Held(window, mission.PlayerStart.X, mission.PlayerStart.Z, MarkRadius + 1f);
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
                // Many sites lie past the chapter sheet's chart (G90), so a pin off the window is held at its edge, as the start is.
                _ = window.TryProject(x, z, out var at);
                objectives.Add((i, new BriefingPoint(Math.Clamp(at.X, window.ScreenX0 + (Clear / 2f), window.ScreenX1 - (Clear / 2f)),
                    Math.Clamp(at.Y, window.ScreenY0 + (Clear / 2f), window.ScreenY1 - (Clear / 2f))), count));
            }
        }

        // An exhibition's danger zones are one objective flown in any order, so their pins carry no number and no line leads to one.
        bool anyOrder = mission.Job == JobType.Exhibition;

        // The first pin, then the line to it, which the other pins keep clear of so it never runs under one.
        (float X, float Y)? first = null;
        var spots = new List<(int Objective, float X, float Y)>();
        for (int n = 0; n < objectives.Count; n++)
        {
            var spot = Place(layers, (pins, motion, n), placed, "pin_objective", objectives[n].At, anyOrder ? null : Number(objectives[n].Index), objectives[n].Count);
            spots.Add((objectives[n].Index, spot.X, spot.Y));
            if (n == 0 && !anyOrder)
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

        // A multi-site strike's route runs on from each site's pin to the next site's, a waypoint patrol's from waypoint to waypoint.
        var legs = spots.Where(s => mission.Objectives[s.Objective] is { Kind: ObjectiveKind.DestroyTargets or ObjectiveKind.ReachWaypoint, Site: >= 0 })
            .DistinctBy(s => s.Objective).ToList();
        void Route(BoardLayers on)
        {
            float march = motion?.March ?? 0f;
            if (first is { } to)
            {
                Dashes(on, start, to, MarkRadius + 2f, (PinHead / 2f) + 2f, march);
            }

            for (int k = 1; k < legs.Count; k++)
            {
                Dashes(on, (legs[k - 1].X, legs[k - 1].Y), (legs[k].X, legs[k].Y), (PinHead / 2f) + 2f, (PinHead / 2f) + 2f, march);
            }
        }

        if (motion == null)
        {
            Route(layers);
        }
        else if (first != null || legs.Count > 1)
        {
            // The route marches on a panel of its own, over the sheet's strokes. What is written on the sheet goes over it.
            layers.AddMoving(Route);
            if (layers.Lines.Count > 0)
            {
                var written = new BoardLayers { AuthoredWidth = layers.AuthoredWidth };
                written.Lines.AddRange(layers.Lines);
                layers.Lines.Clear();
                layers.AddPage(written, 0f);
            }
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
    /// falls off the band is left out, so none hangs over the sheet's frame. A <paramref name="playing"/> reveal is
    /// drawn as it stands instead (#474).</summary>
    internal static void ComposeStory(EscapeMap window, BoardLayers layers, LegendsBriefing story, BriefingReveal? playing = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(story);
        var (pictures, strokes) = playing != null ? LegendsBriefing.Frame(playing) : (story.Pictures, story.Strokes);
        float scale = (window.ScreenX1 - window.ScreenX0) / window.World.Width;
        foreach (var picture in pictures)
        {
            if (window.TryProject(picture.X, -picture.Y, out var at))
            {
                // A corner-placed picture grows from its corner, so it keeps its place on the scaled map.
                layers.Pictures.Add(picture with { X = at.X, Y = at.Y, Scale = picture.Scale * scale, FromCorner = !picture.Centered });
            }
        }

        foreach (var line in strokes)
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

        string Name(string? id) => id == null ? Lines.Text("career_sortie.the_gang_itself") : Factions.Shipped.Of(id)?.Name ?? id;
        terms.Add(Lines.Format("career_sortie.fee_fame", CareerWords.Money(state.Legends.Scaled(mission.Fee)), mission.Fame));
        if (act.Act.Missions[^1] == mission)
        {
            terms.Add(Lines.Format("career_sortie.act_bonus_of", CareerWords.Money(state.Legends.Scaled(act.Act.Bonus))));
        }

        terms.Add(Lines.Format("career_sortie.for_against", Name(mission.Employer), Name(mission.Target)));
        foreach (var reward in Session.Campaign.CampaignProgression.MissionRewards.Where(r => r.Ordinal == seq + 1 && r.AwardsAircraft))
        {
            terms.Add(Lines.Format("career_sortie.plane", reward.Name));
        }

        return terms;
    }

    /// <summary>The briefing's chart and orders slip over the strategic chart, with no rail and no plaques. A career sortie's
    /// loading and pause screens show it (G91), the pause's strips under the slip (<see cref="PauseStrips"/>).</summary>
    internal static ComposedBoard Orders(CareerSortieDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var layers = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        if (draft.Career.Current is { } state)
        {
            CareerChartPage.Sheets.Compose(layers, state.Voyage.Moored, null);
        }

        EscapeMap? chart = null;
        var sheet = ComposeSheet(draft.Window(MapWindow.Width / MapWindow.Height), draft.ChartName, 1f, (window, on) =>
        {
            // A story's window is measured in board pixels, so no world point stands in it.
            chart = draft.Story == null ? window : null;
            if (draft.Story is { } story)
            {
                ComposeStory(window, on, story);
            }
            else if (draft.Mission is { } mission)
            {
                ComposePins(window, on, mission);
            }
        });
        var slip = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        ComposeSlip(draft, slip);
        sheet.AddPage(slip, 0f);
        layers.AddPage(sheet, 0f);
        return new ComposedBoard(layers.Pictures, layers.Strokes, layers.Lines, layers.Plaques, layers.Notes,
            backdrop: layers.Backdrop, fills: layers.Fills, overlays: layers.Overlays)
        {
            AuthoredWidth = layers.AuthoredWidth,
            ChartAt = chart is { } shown ? (x, z) => Held(shown, x, z, PlaneHalf) : null,
        };
    }

    /// <summary><paramref name="strips"/> moved under the orders slip, where the briefing's plaques stand. RESUME, RESTART and
    /// PREFERENCES run across, PHOTO MODE and QUIT under the last two, as the pause dialog stands them.</summary>
    internal static IReadOnlyList<EscapeButton?> PauseStrips(IReadOnlyList<EscapeButton?> strips)
    {
        ArgumentNullException.ThrowIfNull(strips);
        // Walk order is the sheet's: RESUME, PHOTO MODE, RESTART, PREFERENCES, QUIT (PauseScreens' rows).
        var cells = new[] { (0, 0), (1, 1), (1, 0), (2, 0), (2, 1) };
        float left = Document.X + ((Document.Width - (3f * PauseScreens.StripWidth)) / 2f), top = Slip.Y + Slip.Height + 8f;
        return strips.Select((s, i) => s is { } strip && i < cells.Length
            ? strip with { At = new BriefingPoint(left + (cells[i].Item1 * PauseScreens.StripWidth), top + (cells[i].Item2 * (PauseScreens.StripHeight + 2f))) }
            : s).ToList();
    }

    /// <summary><paramref name="draft"/>'s orders slip: its head, the job and the briefing's text. The revealed bonuses, the
    /// known threats and the bought terms stack up from its foot. The text takes the room left and shrinks to fit it.</summary>
    internal static void ComposeSlip(CareerSortieDraft draft, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Story is { } story)
        {
            ComposeStorySlip(draft, story, layers);
            return;
        }

        if ((draft.Contract ?? draft.State.Jobs.ActiveContract) is not { } job)
        {
            return;
        }

        var slip = Card(SlipTilt, Slip.X + (Slip.Width / 2f), Slip.Y + (Slip.Height / 2f));
        slip.Pictures.Add(Picture("orders_slip", Slip.X - SlipMargin, Slip.Y - SlipMargin, 408f, 483f));
        float x = Slip.X + Inset, width = Slip.Width - (2f * Inset);
        Write(slip, Lines.Text("career_sortie.sortie_orders"), x, Slip.Y + 12f, width, RowSize, bold: true);
        // THE JOB's head, so a raid met on the way heads AMBUSH here as on CONTRACTS.
        CareerContractsSpread.ComposeHead(slip, CareerContractsContent.JobHead(draft.State, job, draft.Career.Weather), x, Slip.Y + 34f, width, DetailSize, Ink);

        float text = Slip.Y + 54f;
        // Raiders that fly no faction's flag still name the defence's target, as CONTRACTS' raid lines do.
        var (employer, target) = draft.Sides;
        target ??= job.Job == JobType.Defence ? Lines.Text("career.raiders_under_no_flag") : null;
        foreach (string side in new[] { employer is null ? null : Lines.Format(job.Tip ? "career_sortie.tip_from" : "career_sortie.employer", employer), target is null ? null : Lines.Format("career_sortie.target", target) }.OfType<string>())
        {
            Write(slip, side, x, text, width, DetailSize, bold: false);
            text += Pitch;
        }

        text += employer is null && target is null ? 0f : Gap;

        var sections = Sections(draft, job);
        float top = Slip.Y + Slip.Height - 12f - sections.Sum(s => Gap + Pitch + (s.Lines.Count * Pitch));
        // ponytail: a briefing longer than the room shrinks; phase 6's original briefings may want the slip's further sheets.
        slip.Lines.Add(new BoardLine(string.Join("\n", draft.Briefing), x, text, width, DetailSize, BoardInk.Row, Colour: Ink)
        {
            Height = top - Gap - text,
        });
        foreach (var (heading, lines) in sections)
        {
            top += Gap;
            Write(slip, heading, x, top, width, DetailSize, bold: true);
            top += Pitch;
            foreach (string line in lines)
            {
                Write(slip, line, x, top, width, DetailSize, bold: false);
                top += Pitch;
            }
        }

        layers.AddPage(slip, 0f);
    }

    /// <summary>A pin in the <paramref name="slot"/> art whose head stands on (<paramref name="x"/>, <paramref name="y"/>), drawn
    /// <paramref name="size"/> square, with <paramref name="number"/> on the head and a count over 1 beside it.</summary>
    internal static void Pin(BoardLayers layers, string slot, float x, float y, float size, string? number, int count = 1)
    {
        float head = size * PinHead / PinFrame;
        layers.Pictures.Add(Picture(slot, x - (size / 2f), y - (size / 2f), PinFrame, PinFrame, drawnWidth: size, drawnHeight: size));
        if (number != null)
        {
            float type = ChromeType.Size(ChromeSize.Note);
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

    /// <summary>The sortie's pins (<see cref="ComposePins"/>), or a Legends mission's original briefing as its reveal stands.</summary>
    protected override void ComposeMap(EscapeMap window, BoardLayers layers)
    {
        if (Router.Draft?.Story is { } story)
        {
            ComposeStory(window, layers, story, story.Playing?.Reveal);
        }
        else if (Router.Draft?.Mission is { } mission)
        {
            ComposePins(window, layers, mission, Chrome.Motion);
        }
    }

    /// <summary>FLIGHT CHECK and BACK TO THE LOG under the slip, REPLAY between them while a Legends briefing plays.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        var keys = new List<(string Key, string Label)> { (FlightCheckKey, Lines.Text("career_sortie.flight_check")) };
        if (Router.Draft?.Story?.Playing != null)
        {
            keys.Add((ReplayKey, Lines.Text("career_sortie.replay")));
        }

        keys.Add((LogKey, Router.Sortie.Following ? Lines.Text("career.leave") : Lines.Text("career_sortie.back_to_the_log")));
        float width = (Slip.Width - ((keys.Count - 1) * FootPlaqueGap)) / keys.Count, y = Slip.Y + Slip.Height + 10f;
        for (int i = 0; i < keys.Count; i++)
        {
            rows.Add(new OriginalRow(keys[i].Key, keys[i].Label, OriginalRowKind.TextButton, Slip.X + (i * (width + FootPlaqueGap)), y, width, FootPlaqueHeight, true, 0, null));
        }
    }

    /// <summary>FLIGHT CHECK steps on; REPLAY plays the briefing again; BACK TO THE LOG goes back.</summary>
    protected override MenuExit? ActivateDocument(OriginalRow row)
    {
        if (row.Key == FlightCheckKey)
        {
            Go(2);
        }
        else if (row.Key == ReplayKey)
        {
            Router.ReplayBriefing();
        }
        else if (row.Key == LogKey)
        {
            Back();
        }

        return null;
    }

    /// <summary>The orders slip (<see cref="ComposeSlip"/>).</summary>
    protected override void ComposeDocument(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        if (Router.Draft is { } draft)
        {
            ComposeSlip(draft, layers);
        }
    }

    /// <summary>The two plaques.</summary>
    protected override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) => Chrome.ComposePlaque(row, focused, layers);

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

    // A world point in the window, one past it held `inset` inside its edge.
    private static (float X, float Y) Held(EscapeMap window, float x, float z, float inset)
    {
        _ = window.TryProject(x, z, out var at);
        return (Math.Clamp(at.X, window.ScreenX0 + inset, window.ScreenX1 - inset), Math.Clamp(at.Y, window.ScreenY0 + inset, window.ScreenY1 - inset));
    }

    // The mean world position of some sites, an objective's pin.
    private static (float X, float Z) Mean(IReadOnlyList<(float X, float Z)> points) => (points.Average(p => p.X), points.Average(p => p.Z));

    private static string Number(int objective) => (objective + 1).ToString(CultureInfo.InvariantCulture);

    // The story's slip: its head and the mission's long name, then the original's objectives note and the career's terms.
    private static void ComposeStorySlip(CareerSortieDraft draft, LegendsBriefing story, BoardLayers layers)
    {
        var slip = Card(SlipTilt, Slip.X + (Slip.Width / 2f), Slip.Y + (Slip.Height / 2f));
        slip.Pictures.Add(Picture("orders_slip", Slip.X - SlipMargin, Slip.Y - SlipMargin, 408f, 483f));
        float x = Slip.X + Inset, width = Slip.Width - (2f * Inset);
        Write(slip, Lines.Text("career_sortie.sortie_orders"), x, Slip.Y + 12f, width, RowSize, bold: true);
        Write(slip, story.Name, x, Slip.Y + 34f, width, DetailSize, bold: true);
        var terms = StoryTerms(draft.State, story.Mission.Seq);
        float foot = Slip.Y + Slip.Height - 12f - Pitch - (Math.Max(1, terms.Count) * Pitch), top = Slip.Y + 54f;
        Write(slip, Lines.Text("career_sortie.objectives"), x, top, width, DetailSize, bold: true);
        // A playing briefing writes each line as its reveal reaches it, as the campaign briefing's note fills in.
        string objectives = story.Playing?.Reveal is { } reveal
            ? string.Join("\n", reveal.RevealedObjectives.Where(i => i >= 0 && i < story.Objectives.Count).Select(i => story.Objectives[i]))
            : story.Objectives.Count > 0 ? string.Join("\n", story.Objectives) : None;
        slip.Lines.Add(new BoardLine(objectives, x, top + Pitch, width, DetailSize, BoardInk.Row, Colour: Ink)
        {
            Height = foot - Gap - top - Pitch,
        });
        Write(slip, Lines.Text("career_sortie.terms"), x, foot, width, DetailSize, bold: true);
        for (int i = 0; i < terms.Count; i++)
        {
            Write(slip, terms[i], x, foot + Pitch + (i * Pitch), width, DetailSize, bold: false);
        }

        layers.AddPage(slip, 0f);
    }

    // The slip's sections. The objectives are the sortie's, numbered as their pins, then the bonuses the radio revealed. The
    // threats are the revealed ambush or double-cross, a bad weather and the night or rolled time. The terms are those bought with points.
    // An empty objectives or terms section is left out, the threats read None.
    private static List<(string Heading, List<string> Lines)> Sections(CareerSortieDraft draft, Contract job)
    {
        var state = draft.State;
        var weather = draft.Career.Weather;
        var objectives = (draft.Mission?.Objectives ?? Array.Empty<MissionObjective>())
            .Select((o, i) => string.Concat(Number(i), "  ", o.Primary ? Lines.Format("career_sortie.primary_order", CareerBriefing.Objective(o)) : Lines.Format("career_sortie.secondary_order", CareerBriefing.Objective(o))))
            .Concat(CareerContractsContent.RevealedBonuses(state, job, weather).Select(l => char.ToUpperInvariant(l[0]) + l[1..])).ToList();
        var m = CareerContractsContent.Modifiers(state, job, weather);
        var threats = CareerContractsContent.RevealedThreats(state, job, weather);
        if (CareerContractsContent.WeatherThreat(m) is { } w)
        {
            threats.Add(Lines.Format("career_sortie.weather", w));
        }

        if (m.Night || m.Time is Mech3.Generated.BiomeProfile.SkyTime.Night)
        {
            threats.Add(Lines.Text("career_sortie.night"));
        }
        else if (m.Time is Mech3.Generated.BiomeProfile.SkyTime.Dawn or Mech3.Generated.BiomeProfile.SkyTime.Dusk)
        {
            threats.Add(Lines.Text(m.Time == Mech3.Generated.BiomeProfile.SkyTime.Dawn ? "career_sortie.dawn" : "career_sortie.dusk"));
        }

        var terms = Enumerable.Range(0, CareerContractsContent.TermWords.Length)
            .Where(t => CareerContractsContent.Term(job.Terms, t) > 0)
            .Select(t => CareerContractsContent.TermText(state, job, job.Terms, t)).ToList();
        var sections = new List<(string, List<string>)>();
        if (objectives.Count > 0)
        {
            sections.Add((Lines.Text("career_sortie.objectives"), objectives));
        }

        sections.Add((Lines.Text("career_sortie.known_threats"), threats.Count > 0 ? threats : new List<string> { None }));
        if (terms.Count > 0)
        {
            sections.Add((Lines.Text("career_sortie.terms"), terms));
        }

        return sections;
    }
}
