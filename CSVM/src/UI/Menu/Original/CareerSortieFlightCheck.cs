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
/// The sortie's flight check on the sortie chart, a clipboard (<see cref="CareerClipboard{TSheet}"/>). Its top sheet is
/// the roster: four seats, each with a pilot, a plane and a load cell, and LAUNCH and BRIEFING under the board. A wingman's
/// pilot cell or a plane cell lifts the roster to that seat's pick list. A pick drops it back with the change made, and a
/// pilot or plane another seat holds swaps places. The load cell opens the original ammo board. The content and every rule
/// are the <see cref="CareerSortieDraft"/>'s the scrapbook's sortie host holds, the original flight check's.
/// </summary>
internal sealed class CareerSortieFlightCheck : CareerSortiePage
{
    /// <summary>A seat's pilot cell ahead of its seat, as <c>LB_PILOT_1</c>; the captain's never opens.</summary>
    public const string PilotKeyPrefix = "LB_PILOT_";

    /// <summary>A pick list's entry ahead of its index: a plane's index, or a pilot's place with no pilot first.</summary>
    public const string PickKeyPrefix = "LB_PICK_";

    /// <summary>BACK TO THE ROSTER under a lifted sheet.</summary>
    public const string RosterKey = "LB_ROSTER";

    /// <summary>LAUNCH and BRIEFING under the board, the flight check board's keys.</summary>
    public const string LaunchKey = nameof(BoardButton.FlyMission);

    public const string BriefingKey = nameof(BoardButton.ReturnToBriefing);

    // The roster's seat bands: the first one's top, their pitch, and the columns of the seat's number and three cells.
    private const float SeatTop = 54f;
    private const float SeatPitch = 80f;
    private const float NumberWidth = 18f;
    private const float CellGap = 4f;
    private const float LoadWidth = 99f;

    // A pick list's entry pitch, and its state column's left on the writing.
    private const float Pitch = 40f;
    private const float StateX = 220f;

    private readonly CareerClipboard<FlightSheet> _clip = new("LB_FLIGHT_LIST");

    // The sortie the clipboard was last shown over, so a new one starts on the roster.
    private CareerSortieDraft? _draft;

    /// <summary>The flight check step of <paramref name="router"/>'s.</summary>
    public CareerSortieFlightCheck(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerFlightCheck)
    {
    }

    /// <summary>The clipboard's sheets: the roster on top, then a seat's pilot or plane list. C35's armourer's chit is the
    /// fourth, which the load cell lifts in place of opening the ammo board (<see cref="OpenLoad"/>).</summary>
    internal enum FlightSheet
    {
        Roster,
        Pilots,
        Planes,
    }

    /// <summary>The briefing's map, pinned the same way (<see cref="ComposeMap"/>).</summary>
    protected override (BoardPicture Picture, EscapeRect World)? Map => Router.Draft?.Window(MapWindow.Width / MapWindow.Height);

    // A pilot pick list's entries: no pilot, then the crew's pilots in enlistment order, as the original pilot field's.
    private List<CrewMember?> Pilots => Router.Draft!.State.Hands.Crew.Where(c => c.IsPilot).Prepend(null).ToList();

    // Whether the gang has another fit plane to change to, where the original board stands CHANGE PLANE.
    private bool Spare => Router.Draft!.State.Planes.Count(SortieOrder.Offered) > 1;

    /// <summary>A seat's plane cell key, the original's CHANGE PLANE with its seat.</summary>
    public static string PlaneKey(int seat) => SeatKey(BoardButton.ChangePlane, seat);

    /// <summary>A seat's load cell key, the original's CHANGE AMMO with its seat.</summary>
    public static string LoadKey(int seat) => SeatKey(BoardButton.ChangeAmmo, seat);

    /// <summary>A lifted sheet's list for the shell's wheel and walk.</summary>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_clip.Lifted && Router.Draft != null)
        {
            lists.Add(_clip.List.List(Count(), Pitch));
        }
    }

    /// <summary>Back drops a lifted sheet onto the roster, else steps back to the briefing.</summary>
    public override bool Back()
    {
        if (!_clip.Lifted)
        {
            return base.Back();
        }

        Drop();
        return true;
    }

    /// <summary>The roster's cells, seat by seat, or the lifted list's entries that show; then the plaques.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        if (Current() is not { } draft)
        {
            return;
        }

        if (_clip.Lifted)
        {
            foreach (int i in _clip.List.Shown(Count(), Pitch))
            {
                rows.Add(new OriginalRow(PickKeyPrefix + i.ToString(CultureInfo.InvariantCulture), EntryName(draft, i), OriginalRowKind.ListRow,
                    CareerClipboard<FlightSheet>.WritingX - 4f, _clip.List.Y(i, Pitch) - 2f, CareerClipboard<FlightSheet>.WritingWidth + 8f, Pitch - 2f, EntryLive(draft, i), 0, null));
            }

            rows.Add(CareerClipboard<FlightSheet>.Plaque(RosterKey, "BACK TO THE ROSTER", 0, 2, true));
            rows.Add(CareerClipboard<FlightSheet>.Plaque(LaunchKey, "LAUNCH", 1, 2, draft.Order(out _) != null));
            return;
        }

        for (int seat = 0; seat < draft.Picks.Count; seat++)
        {
            float y = SeatY(seat);
            var (pilot, plane, load) = Cells();
            rows.Add(new OriginalRow(PilotKeyPrefix + seat.ToString(CultureInfo.InvariantCulture), PilotName(draft, seat), OriginalRowKind.ListRow,
                pilot.X, y, pilot.Width, SeatPitch - 6f, seat > 0, 0, null));
            rows.Add(new OriginalRow(PlaneKey(seat), draft.State.Planes[draft.Picks[seat].Plane].Build.Name, OriginalRowKind.ListRow, plane.X, y, plane.Width,
                SeatPitch - 6f, Spare, 0, null));
            rows.Add(new OriginalRow(LoadKey(seat), CareerFlightCheckPage.LoadLine(draft, seat), OriginalRowKind.ListRow, load.X, y, load.Width, SeatPitch - 6f, true, 0, null));
        }

        rows.Add(CareerClipboard<FlightSheet>.Plaque(LaunchKey, "LAUNCH", 0, 2, draft.Order(out _) != null));
        rows.Add(CareerClipboard<FlightSheet>.Plaque(BriefingKey, "BRIEFING", 1, 2, true));
    }

    /// <summary>A cell lifts the roster to its seat's list, or opens the load. A pick seats its entry and drops the list.
    /// The plaques launch, go back to the briefing or drop the list.</summary>
    protected override MenuExit? ActivateDocument(OriginalRow row)
    {
        if (Current() is not { } draft)
        {
            return null;
        }

        if (row.Key == LaunchKey)
        {
            return Router.Launch();
        }

        if (row.Key == BriefingKey)
        {
            Go(1);
        }
        else if (row.Key == RosterKey)
        {
            Drop();
        }
        else if (OriginalWidgets.Indexed(row.Key, PickKeyPrefix) is { } entry && _clip.Lifted)
        {
            int seat = _clip.Subject;
            if (_clip.Showing == FlightSheet.Pilots ? draft.SwapPilot(seat, Pilots[entry]?.Id) : draft.SeatPlane(seat, entry))
            {
                Drop();
            }
        }
        else if (OriginalWidgets.Indexed(row.Key, PilotKeyPrefix) is { } pilotSeat && pilotSeat > 0 && pilotSeat < draft.Picks.Count)
        {
            Lift(FlightSheet.Pilots, pilotSeat, Math.Max(0, Pilots.FindIndex(p => p?.Id == draft.Picks[pilotSeat].Pilot)));
        }
        else if (Seat(row.Key, BoardButton.ChangePlane) is { } planeSeat && Spare)
        {
            Lift(FlightSheet.Planes, planeSeat, draft.Picks[planeSeat].Plane);
        }
        else if (Seat(row.Key, BoardButton.ChangeAmmo) is { } loadSeat)
        {
            OpenLoad(loadSeat);
        }

        return null;
    }

    /// <summary>The clipboard and its showing sheet's writing; the focus mark round the focused cell, entry or plaque.</summary>
    protected override void ComposeDocument(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        if (Router.Draft is not { } draft)
        {
            return;
        }

        var writing = _clip.Compose(layers);
        if (_clip.Lifted)
        {
            ComposeList(draft, writing);
        }
        else
        {
            ComposeRoster(draft, writing);
        }

        for (int i = Steps.Length; i < rows.Count; i++)
        {
            bool focused = i == focus && !Chrome.Host.DialogOpen;
            if (rows[i].Kind == OriginalRowKind.TextButton)
            {
                Chrome.ComposePlaque(rows[i], focused, writing);
            }
            else if (focused)
            {
                Chrome.ComposeFocus(rows[i], writing);
            }
        }

        layers.AddPage(writing, 0f);
    }

    /// <summary>Every row is drawn with the clipboard's writing (<see cref="ComposeDocument"/>).</summary>
    protected override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
    }

    /// <summary>The briefing's pins on the same chart.</summary>
    protected override void ComposeMap(EscapeMap window, BoardLayers layers)
    {
        if (Router.Draft?.Mission is { } mission)
        {
            CareerSortieBriefing.ComposePins(window, layers, mission);
        }
    }

    /// <summary>A lifted sheet drops back as the step goes.</summary>
    protected override void Leave() => _clip.Drop();

    // The cell's seat for the original button's key: its bare word for the captain's seat, its word and seat after.
    private static int? Seat(string key, BoardButton button) =>
        key == button.ToString() ? 0 : OriginalWidgets.Indexed(key, button + ":");

    private static string SeatKey(BoardButton button, int seat) =>
        seat > 0 ? button + ":" + seat.ToString(CultureInfo.InvariantCulture) : button.ToString();

    private static float SeatY(int seat) => CareerClipboard<FlightSheet>.Sheet.Y + SeatTop + (seat * SeatPitch);

    // The three cells' columns across the writing, right of the seat's number.
    private static ((float X, float Width) Pilot, (float X, float Width) Plane, (float X, float Width) Load) Cells()
    {
        float x = CareerClipboard<FlightSheet>.WritingX + NumberWidth;
        float wide = (CareerClipboard<FlightSheet>.WritingWidth - NumberWidth - LoadWidth - (2f * CellGap)) / 2f;
        return ((x, wide), (x + wide + CellGap, wide), (x + (2f * (wide + CellGap)), LoadWidth));
    }

    // A pilot's skills in the crew page's words, then their traits.
    private static string Skills(CrewMember pilot) =>
        string.Join(", ", CareerCrewContent.Skills.Select((s, i) => CareerCrewContent.SkillWord(i) + " " + pilot[s].ToString(CultureInfo.InvariantCulture)))
        + (pilot.Traits == PilotTraits.None ? string.Empty : ". " + pilot.Traits);

    private static string PilotName(CareerSortieDraft draft, int seat) =>
        seat == 0 ? draft.State.Hands.Captain.Name : draft.State.Hands.Crew.FirstOrDefault(c => c.Id == draft.Picks[seat].Pilot)?.Name ?? "No pilot";

    // A seat as the plane picker names it.
    private static string SeatName(int seat) =>
        seat == 0 ? "the captain's" : string.Format(CultureInfo.InvariantCulture, "wingman {0}'s", seat);

    // A cell's or entry's bold first line, then lines wrapped under it that shrink to the room left.
    private static void Cell(BoardLayers layers, string head, string body, float x, float y, float width, float height, bool live, BoardTint? state = null)
    {
        Write(layers, head, x + 2f, y + 2f, width - 4f, RowSize, bold: true, live ? Ink : Faded);
        layers.Lines.Add(new BoardLine(body, x + 2f, y + 19f, width - 4f, DetailSize, BoardInk.Row, Colour: state ?? (live ? Ink : Faded))
        {
            Height = height - 21f,
        });
    }

    // A heading across the sheet's top with its count against the right.
    private static void Heading(BoardLayers layers, string heading, string count)
    {
        float x = CareerClipboard<FlightSheet>.WritingX, width = CareerClipboard<FlightSheet>.WritingWidth, y = CareerClipboard<FlightSheet>.Sheet.Y + 12f;
        Write(layers, heading, x, y, width - 110f, RowSize, bold: true);
        layers.Lines.Add(new BoardLine(count, x, y + 2f, width, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
    }

    // The roster: the heading, the cells' headings, each seat's band and the refusal of a launch the picks do not make.
    private void ComposeRoster(CareerSortieDraft draft, BoardLayers layers)
    {
        int flying = draft.Picks.Where((p, seat) => seat == 0 || p.Pilot != null).Count();
        Heading(layers, "FLIGHT ROSTER", string.Format(CultureInfo.InvariantCulture, "{0} of {1} seats fly", flying, SortieOrder.MaxSeats));
        var (pilot, plane, load) = Cells();
        float headY = CareerClipboard<FlightSheet>.Sheet.Y + 36f;
        foreach (var (word, x, width) in new[] { ("PILOT", pilot.X, pilot.Width), ("PLANE", plane.X, plane.Width), ("LOAD", load.X, load.Width) })
        {
            Write(layers, word, x + 2f, headY, width - 4f, DetailSize, bold: true, Faded);
        }

        float left = CareerClipboard<FlightSheet>.WritingX, right = left + CareerClipboard<FlightSheet>.WritingWidth;
        for (int seat = 0; seat < SortieOrder.MaxSeats; seat++)
        {
            float y = SeatY(seat);
            layers.Strokes.Add(new BoardStroke(left, y - 3f, right, y - 3f, Faded.R, Faded.G, Faded.B, 0.5f) { Width = 1f });
            Write(layers, (seat + 1).ToString(CultureInfo.InvariantCulture), left, y + 2f, NumberWidth, RowSize, bold: true);
            if (seat >= draft.Picks.Count)
            {
                // The draft seats no more: a duel flies the captain alone, else no other plane can fly.
                bool duel = draft.State.Jobs.ActiveContract?.Job == JobType.Duel;
                Write(layers, duel ? "Empty: a duel flies the captain alone." : "Empty: no other plane can fly.", pilot.X + 2f, y + 2f, right - pilot.X, DetailSize, bold: false, Faded);
                continue;
            }

            var pick = draft.Picks[seat];
            var member = seat == 0 ? draft.State.Hands.Captain : draft.State.Hands.Crew.FirstOrDefault(c => c.Id == pick.Pilot);
            // The player flies the captain, so the cell states the seat's rule rather than skills.
            string who = seat == 0 ? "The captain flies seat 1." : member == null ? "No pilot: this plane stays home." : Skills(member) + ".";
            Cell(layers, PilotName(draft, seat), who, pilot.X, y, pilot.Width, SeatPitch - 6f, member != null);
            var p = draft.State.Planes[pick.Plane];
            string state = CareerPlanePickContent.State(draft.State, pick.Plane);
            Cell(layers, p.Build.Name, Career.AirframeLabel(p.Build.Airframe) + "\n" + state, plane.X, y, plane.Width, SeatPitch - 6f, true,
                draft.CanSeatPlane(pick.Plane) ? null : Alarm);
            layers.Lines.Add(new BoardLine(CareerFlightCheckPage.LoadLine(draft, seat), load.X + 2f, y + 2f, load.Width - 4f, DetailSize, BoardInk.Row, Colour: Ink)
            {
                Height = SeatPitch - 10f,
            });
        }

        if (draft.Order(out string? refusal) == null)
        {
            float y = SeatY(SortieOrder.MaxSeats) + 2f;
            layers.Lines.Add(new BoardLine(refusal ?? string.Empty, left, y, right - left, DetailSize, BoardInk.Row, Colour: Alarm)
            {
                Height = CareerClipboard<FlightSheet>.Sheet.Y + CareerClipboard<FlightSheet>.Sheet.Height - 6f - y,
            });
        }
    }

    // A lifted sheet: its heading and count, each entry that shows, the bar while it scrolls and the swap rule at its foot.
    // The seat's own entry is washed, and one that cannot be picked is faded with why.
    private void ComposeList(CareerSortieDraft draft, BoardLayers layers)
    {
        int seat = _clip.Subject, count = Count();
        bool pilots = _clip.Showing == FlightSheet.Pilots;
        Heading(layers, pilots ? string.Format(CultureInfo.InvariantCulture, "WINGMAN {0}'S PILOT", seat) : CareerPlanePickContent.Heading(seat),
            string.Format(CultureInfo.InvariantCulture, pilots ? "{0} pilots aboard" : "{0} planes on the deck", pilots ? count - 1 : count));
        float x = CareerClipboard<FlightSheet>.WritingX, width = CareerClipboard<FlightSheet>.WritingWidth;
        foreach (int i in _clip.List.Shown(count, Pitch))
        {
            float y = _clip.List.Y(i, Pitch);
            bool live = EntryLive(draft, i);
            if (pilots ? draft.Picks[seat].Pilot == Pilots[i]?.Id : draft.Picks[seat].Plane == i)
            {
                layers.Fills.Add(new BoardFill(x - 4f, y - 2f, width + 8f, Pitch - 2f, 255, 255, 255, 0.35f));
            }

            var (facts, state) = pilots ? PilotEntry(draft, seat, i) : PlaneEntry(draft, seat, i);
            Cell(layers, EntryName(draft, i), facts, x, y, StateX - 4f, Pitch, live);
            Write(layers, state, x + StateX, y + 2f, width - StateX, DetailSize, bold: false, live ? Ink : Alarm);
        }

        _clip.List.ComposeBar(layers, count, Pitch);
        Write(layers, pilots ? "A pilot who has a seat swaps places." : "A plane in a seat swaps places.", x, CareerClipboard<FlightSheet>.ListFoot + 6f, width,
            DetailSize, bold: false, Faded);
    }

    // A pilot entry's skills and state: why they cannot fly, or the seat they hold.
    private (string Facts, string State) PilotEntry(CareerSortieDraft draft, int seat, int entry)
    {
        if (Pilots[entry] is not { } pilot)
        {
            return ("This plane stays home.", string.Empty);
        }

        int seated = draft.Picks.FindIndex(p => p.Pilot == pilot.Id);
        string state = !pilot.IsFit ? CareerCrewContent.ListLine(draft.State, pilot) : seated == seat ? "this seat" : seated > 0 ? SeatName(seated) : "free";
        return (Skills(pilot), state);
    }

    // A plane entry's airframe and state, the plane picker's cells.
    private (string Facts, string State) PlaneEntry(CareerSortieDraft draft, int seat, int plane)
    {
        var cells = CareerPlanePickContent.Row(Career, draft.State, draft, seat, plane).Split('\t');
        return (cells[1], cells[2]);
    }

    private string EntryName(CareerSortieDraft draft, int entry) => _clip.Showing == FlightSheet.Pilots
        ? Pilots[entry]?.Name ?? "No pilot"
        : draft.State.Planes[entry].Build.Name;

    private bool EntryLive(CareerSortieDraft draft, int entry) => _clip.Showing == FlightSheet.Pilots
        ? draft.CanSwapPilot(_clip.Subject, Pilots[entry]?.Id)
        : draft.CanSeatPlane(entry);

    // The sortie being readied; a new one starts on the roster.
    private CareerSortieDraft? Current()
    {
        if (!ReferenceEquals(Router.Draft, _draft))
        {
            _draft = Router.Draft;
            _clip.Drop();
        }

        return _draft;
    }

    // The lifted list's length.
    private int Count() => _clip.Showing == FlightSheet.Pilots ? Pilots.Count : Router.Draft!.State.Planes.Count;

    // Lifts the roster to a seat's list with the cursor on `entry`, the seat's own.
    private void Lift(FlightSheet sheet, int seat, int entry)
    {
        _clip.Lift(sheet, seat);
        _clip.List.Reveal(entry, Count(), Pitch);
        Chrome.Host.FocusKey(PickKeyPrefix + entry.ToString(CultureInfo.InvariantCulture));
    }

    // Drops the list onto the roster, the cursor back on the cell it was lifted from.
    private void Drop()
    {
        var (sheet, seat) = (_clip.Showing, _clip.Subject);
        _clip.Drop();
        Chrome.Host.FocusKey(sheet == FlightSheet.Pilots ? PilotKeyPrefix + seat.ToString(CultureInfo.InvariantCulture) : PlaneKey(seat));
    }

    // The load cell's press: today's ammo board for the seat. C35 lifts its chit here instead.
    private void OpenLoad(int seat) => Router.OpenAmmo(seat);
}
