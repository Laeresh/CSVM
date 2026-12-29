using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The sortie's flight check on the sortie chart, a clipboard (<see cref="CareerClipboard{TSheet}"/>). Its top sheet is
/// the roster: four seats, each with a pilot, a plane and a load cell, and LAUNCH and BRIEFING under the board. A wingman's
/// pilot cell or a plane cell lifts the roster to that seat's pick list. A pick drops it back with the change made, and a
/// pilot or plane another seat holds swaps places. The load cell lifts it to the seat's armourer's chit, whose content,
/// keys and greying are the original ammo board's (<see cref="CareerAmmoPage"/>), each pick live. The content and every rule are the
/// <see cref="CareerSortieDraft"/>'s the router's sortie host holds.
/// </summary>
internal sealed class CareerSortieFlightCheck : CareerSortiePage
{
    /// <summary>The chit's action that puts the focused pylon's rocket on every hardpoint that takes it.</summary>
    public const string AllPylonsKey = "LB_ALL_PYLONS";

    /// <summary>A seat's pilot cell ahead of its seat, as <c>LB_PILOT_1</c>; the captain's never opens.</summary>
    public const string PilotKeyPrefix = "LB_PILOT_";

    /// <summary>A pick list's entry ahead of its index: a plane's index, or a pilot's place with no pilot first.</summary>
    public const string PickKeyPrefix = "LB_PICK_";

    /// <summary>The chit's REARM beside BACK TO THE ROSTER, which buys what every flying seat's chosen loads lack (#462).</summary>
    public const string RearmKey = "LB_REARM";

    /// <summary>BACK TO THE ROSTER under a lifted sheet.</summary>
    public const string RosterKey = "LB_ROSTER";

    /// <summary>An air race's stake cell, stepped sideways or by a press (<see cref="CareerSortieDraft.StepStake"/>).</summary>
    public const string StakeKey = "LB_STAKE";

    /// <summary>LAUNCH and BRIEFING under the board, the flight check board's keys.</summary>
    public const string LaunchKey = nameof(BoardButton.FlyMission);

    public const string BriefingKey = nameof(BoardButton.ReturnToBriefing);

    /// <summary>A co-op guest's READY in LAUNCH's place, which marks it Ready for its host's launch (phase 6 C23).</summary>
    public const string ReadyKey = "LB_READY";

    // The roster's seat bands: the first one's top, their pitch, and the columns of the seat's number and three cells.
    private const float SeatTop = 54f;
    private const float SeatPitch = 80f;
    private const float NumberWidth = 18f;
    private const float CellGap = 4f;
    private const float LoadWidth = 99f;
    private const float GunColumn = 40f;

    // A pick list's entry pitch, and its state column's left on the writing.
    private const float Pitch = 40f;
    private const float StateX = 220f;

    // The chit's line pitch, the gap above the hold's list and the room its two headings take, and its foot line's room.
    private const float LinePitch = 15f;
    private const float HoldGap = 8f;
    private const float HoldHeads = 32f;
    private const float FootRoom = 30f;

    // The room the pad's sideways glyph takes at the right of the load it steps, a gap from the load's words included.
    private const float GlyphRoom = 22f;

    // The chit's columns on the writing: each one's left and width, a figure's right-justified.
    private static readonly (float X, float Width)[] MountColumns = { (0f, 140f), (142f, 160f), (304f, 51f) };
    private static readonly (float X, float Width)[] HoldColumns = { (0f, 100f), (102f, 50f), (154f, 50f), (206f, 44f), (252f, 52f), (306f, 49f) };

    private readonly CareerClipboard<FlightSheet> _clip;

    // The chit's list of what the hold has for the focused mount, laid under that plane's mounts on each lift.
    private Scroll _hold;

    // The chit's focused mount, an ammo board row, kept while the cursor is on the list under the mounts.
    private int _mount;

    // The sortie the clipboard was last shown over, so a new one starts on the roster.
    private CareerSortieDraft? _draft;

    /// <summary>The flight check step of <paramref name="router"/>'s.</summary>
    public CareerSortieFlightCheck(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerFlightCheck)
    {
        _clip = new("LB_FLIGHT_LIST", chrome);
        _hold = new(chrome, "LB_HOLD_LIST", CareerClipboard<FlightSheet>.WritingX, CareerClipboard<FlightSheet>.WritingWidth, 0f, 1f);
    }

    /// <summary>The clipboard's sheets: the roster on top, then a seat's pilot or plane list or its armourer's chit.</summary>
    internal enum FlightSheet
    {
        Roster,
        Pilots,
        Planes,
        Chit,
    }

    /// <summary>The briefing's map, pinned the same way (<see cref="ComposeMap"/>).</summary>
    protected override (BoardPicture Picture, EscapeRect World)? Map => Router.Draft?.Window(MapWindow.Width / MapWindow.Height);

    /// <summary>The clipboard comes in from the right edge.</summary>
    protected override bool DocumentSlides => true;

    // The chit's foot line's top, above the sheet's foot.
    private static float FootY => CareerClipboard<FlightSheet>.Sheet.Y + CareerClipboard<FlightSheet>.Sheet.Height - 6f - FootRoom;

    // A pilot pick list's entries: no pilot, then the crew's pilots in enlistment order, as the original pilot field's.
    private List<CrewMember?> Pilots => Router.Draft!.State.Hands.Crew.Where(c => c.IsPilot).Prepend(null).ToList();

    // Whether this machine is a co-op guest on its host's flight check, which READY ends rather than LAUNCH.
    private bool Following => Router.Sortie.Following;

    // A seat band's pitch, closed up where an act's guests make more than the roster's usual seats.
    private float Band => SeatPitch * SortieOrder.MaxSeats / SeatRows;

    private int SeatRows => Math.Max(SortieOrder.MaxSeats, Router.Draft?.Picks.Count ?? 0);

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
        if (Chit() is { } ammo)
        {
            lists.Add(_hold.List(ammo.Combo(_mount)?.Entries.Count ?? 0, LinePitch));
        }
        else if (_clip.Lifted && Router.Draft != null)
        {
            lists.Add(_clip.List.List(Count(), Pitch));
        }
    }

    /// <summary>Back from the chit's list puts the cursor back on its mount. Otherwise it drops a lifted sheet onto the roster, the
    /// chit's loads kept as each pick set them, or steps back to the briefing.</summary>
    public override bool Back()
    {
        if (!_clip.Lifted)
        {
            return base.Back();
        }

        string focused = Chrome.Host.FocusedKey;
        if (Chit() != null && (OriginalWidgets.Entry(focused) != null || focused == AllPylonsKey))
        {
            Chrome.Host.FocusKey(FieldKey(_mount));
            return true;
        }

        Drop();
        return true;
    }

    /// <summary>Left and right on a chit's mount step its load to the next type the field allows, skipping a greyed one.</summary>
    public override bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (focus >= 0 && focus < rows.Count && rows[focus].Key == StakeKey && Current() is { } draft && !Following)
        {
            draft.StepStake(direction);
            return true;
        }

        if (Chit() is not { } ammo || focus < 0 || focus >= rows.Count
            || OriginalWidgets.Indexed(rows[focus].Key, OriginalWidgets.FieldKeyPrefix) is not { } row || ammo.Combo(row) is not { } field)
        {
            return false;
        }

        _mount = row;
        int count = field.Entries.Count;
        for (int n = 1; n < count; n++)
        {
            int entry = (((field.Selected + (n * Math.Sign(direction))) % count) + count) % count;
            if (field.IsAllowed(entry))
            {
                Live(ammo, ammo.Take(row, entry));
                break;
            }
        }

        return true;
    }

    /// <summary>The roster's cells, seat by seat, or the lifted list's entries that show; then the plaques.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        if (Current() is not { } draft)
        {
            return;
        }

        if (Chit() is { } ammo)
        {
            ChitRows(ammo, rows);
            return;
        }

        if (_clip.Lifted)
        {
            foreach (int i in _clip.List.Shown(Count(), Pitch))
            {
                rows.Add(new OriginalRow(PickKeyPrefix + i.ToString(CultureInfo.InvariantCulture), EntryName(draft, i), OriginalRowKind.ListRow,
                    CareerClipboard<FlightSheet>.WritingX - 4f, _clip.List.Y(i, Pitch) - 2f, CareerClipboard<FlightSheet>.WritingWidth + 8f, Pitch - 2f, EntryLive(draft, i), 0, null));
            }

            rows.Add(CareerClipboard<FlightSheet>.Plaque(RosterKey, Lines.Text("career_sortie.back_to_the_roster"), 0, 2, true));
            rows.Add(Following ? ReadyPlaque(1) : CareerClipboard<FlightSheet>.Plaque(LaunchKey, Launch(draft).Label, 1, 2, Launch(draft).Live));
            return;
        }

        for (int seat = 0; seat < draft.Picks.Count; seat++)
        {
            float y = SeatY(seat);
            var (pilot, plane, load) = Cells();
            rows.Add(new OriginalRow(PilotKeyPrefix + seat.ToString(CultureInfo.InvariantCulture), Flier(seat) ?? PilotName(draft, seat), OriginalRowKind.ListRow,
                pilot.X, y, pilot.Width, Band - 6f, PilotLive(draft, seat), 0, null));
            // A loan seat flies the scenario's plane, so its plane cell lifts no list.
            rows.Add(new OriginalRow(PlaneKey(seat), draft.BuildOf(draft.Picks[seat].Plane).Name, OriginalRowKind.ListRow, plane.X, y, plane.Width,
                Band - 6f, Spare && Router.Sortie.Edits(seat) && draft.Picks[seat].Plane >= 0, 0, null));
            rows.Add(new OriginalRow(LoadKey(seat), draft.LoadLine(seat), OriginalRowKind.ListRow, load.X, y, load.Width, Band - 6f, Router.Sortie.Edits(seat), 0, null));
        }

        if (Racing(draft))
        {
            var stake = Cells().Pilot;
            float y = SeatY(SortieOrder.MaxSeats);
            rows.Add(new OriginalRow(StakeKey, StakeWords(draft), OriginalRowKind.ListRow, stake.X, y, stake.Width, FootY - y, draft.Stake > 0 && !Following, 0, null));
        }

        if (Following)
        {
            rows.Add(ReadyPlaque(0));
            rows.Add(CareerClipboard<FlightSheet>.Plaque(BriefingKey, Lines.Text("career_sortie.briefing"), 1, 2, true));
            return;
        }

        rows.Add(CareerClipboard<FlightSheet>.Plaque(LaunchKey, Launch(draft).Label, 0, 2, Launch(draft).Live));
        rows.Add(CareerClipboard<FlightSheet>.Plaque(BriefingKey, Lines.Text("career_sortie.briefing"), 1, 2, true));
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
            return Following ? null : Router.Launch();
        }

        if (row.Key == ReadyKey)
        {
            Router.Sortie.ToggleReady();
            return null;
        }

        if (Chit() is { } ammo)
        {
            ActivateChit(ammo, row);
        }
        else if (row.Key == StakeKey)
        {
            draft.StepStake(1, wrap: true);
        }
        else if (row.Key == BriefingKey)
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
            if (_clip.Showing == FlightSheet.Pilots && GuestEntry(entry) is { } guest)
            {
                if (Router.Sortie.SeatGuest(seat, guest.Slot))
                {
                    Drop();
                }
            }
            else if (EntryLive(draft, entry) && (_clip.Showing == FlightSheet.Pilots ? PickPilot(draft, seat, Pilots[entry]?.Id) : draft.SeatPlane(seat, entry)))
            {
                Router.Sortie.Picked();
                Drop();
            }
        }
        else if (OriginalWidgets.Indexed(row.Key, PilotKeyPrefix) is { } pilotSeat && pilotSeat < draft.Picks.Count && PilotLive(draft, pilotSeat))
        {
            // A co-op guest's press on another wingman's seat asks its host for that seat (#482).
            if (Router.Sortie.TakesSeat(pilotSeat))
            {
                Router.Sortie.AskSeat(pilotSeat);
            }
            else
            {
                Lift(FlightSheet.Pilots, pilotSeat, Math.Max(0, Pilots.FindIndex(p => p?.Id == draft.Picks[pilotSeat].Pilot)));
            }
        }
        else if (Seat(row.Key, BoardButton.ChangePlane) is { } planeSeat && Spare && Router.Sortie.Edits(planeSeat))
        {
            Lift(FlightSheet.Planes, planeSeat, draft.Picks[planeSeat].Plane);
        }
        else if (Seat(row.Key, BoardButton.ChangeAmmo) is { } loadSeat && Router.Sortie.Edits(loadSeat))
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

        var writing = _clip.Compose(layers, _clip.Showing == FlightSheet.Chit ? "sheet_chit" : "sheet_blank");
        if (Chit() is { } ammo)
        {
            bool pad = Chrome.Host.CopyWay == CopyWay.Pad && focus >= 0 && focus < rows.Count && rows[focus].Key == FieldKey(_mount);
            ComposeChit(draft, ammo, writing, pad);
        }
        else if (_clip.Lifted)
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

        _clip.Lay(layers, writing);
        // A focused cell or entry that writes a pilot's skills wears their tag, over the map beside the clipboard.
        if (focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen && ShowsSkills(draft, rows[focus]))
        {
            var row = rows[focus];
            var tip = CareerCrewContent.SkillsTip();
            float height = TagHeightFor(tip), middle = row.Y + (row.Height / 2f);
            var tag = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            ComposeTag(tag, CareerClipboard<FlightSheet>.Sheet.X - TagGap - TagWidth, Math.Clamp(middle - (height / 2f), PageY, PageFoot - height), tip, (row.X, middle), height);
            layers.AddPage(tag, 0f);
        }

        if (Router.Door is { IsCoopHost: true } door)
        {
            OriginalCampaignScreen.ComposeBand(CoopDoorText.HostBand(door), layers, BoardFit.AuthoredHeight - 8f);
        }
    }

    /// <summary>Every row is drawn with the clipboard's writing (<see cref="ComposeDocument"/>).</summary>
    protected override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
    }

    /// <summary>The briefing's pins on the same chart.</summary>
    protected override void ComposeMap(EscapeMap window, BoardLayers layers)
    {
        if (Router.Draft?.Story is { } story)
        {
            CareerSortieBriefing.ComposeStory(window, layers, story);
        }
        else if (Router.Draft?.Mission is { } mission)
        {
            CareerSortieBriefing.ComposePins(window, layers, mission, Chrome.Motion);
        }
    }

    /// <summary>A lifted sheet drops back as the step goes.</summary>
    protected override void Leave() => _clip.Drop();

    // The cell's seat for the original button's key: its bare word for the captain's seat, its word and seat after.
    private static int? Seat(string key, BoardButton button) =>
        key == button.ToString() ? 0 : OriginalWidgets.Indexed(key, button + ":");

    private static string SeatKey(BoardButton button, int seat) =>
        seat > 0 ? button + ":" + seat.ToString(CultureInfo.InvariantCulture) : button.ToString();

    // The plane's mounts, the ammo board's rows that own a field: each gun group with a gun, then each pylon it has.
    private static List<int> Mounts(CareerAmmoPage ammo) =>
        Enumerable.Range(0, CustomPlaneDef.GunSlots + (CustomPlaneDef.MaxHardpointsPerWing * 2)).Where(r => ammo.Combo(r) != null).ToList();

    private static string FieldKey(int row) => OriginalWidgets.FieldKeyPrefix + row.ToString(CultureInfo.InvariantCulture);

    private static string EntryKey(int entry) => OriginalWidgets.EntryKeyPrefix + entry.ToString(CultureInfo.InvariantCulture);

    // A chit line's top: mount n's, or with n the mount count, the line under the last.
    private static float MountY(int n) => CareerClipboard<FlightSheet>.Sheet.Y + SeatTop + (n * LinePitch);

    // A figure as the chit writes it, two places at most; blank for one the data lacks.
    private static string Figure(float? value, string unit = "") =>
        value is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) + unit : string.Empty;

    // One line of the chit's table: each cell in its column, the first `words` cells left, the figures after them right.
    private static void TableLine(BoardLayers layers, (float X, float Width)[] columns, int words, float y, IReadOnlyList<string> cells, BoardTint colour, bool bold = false,
        float? size = null)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            float x = CareerClipboard<FlightSheet>.WritingX + columns[i].X;
            if (i < words)
            {
                Write(layers, cells[i], x, y, columns[i].Width, size ?? DetailSize, bold, colour);
            }
            else
            {
                layers.Lines.Add(new BoardLine(cells[i], x, y, columns[i].Width, size ?? DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: colour));
            }
        }
    }

    // The pad's mount's load on the line at `y`, and the d-pad's left and right that step it at the field's right edge.
    private static void PadButtons(BoardLayers layers, string load, float y)
    {
        float x = CareerClipboard<FlightSheet>.WritingX + MountColumns[1].X, width = MountColumns[1].Width;
        Write(layers, load, x, y, width - GlyphRoom, DetailSize, bold: true, Ink);
        layers.Lines.Add(new BoardLine(BoardLine.GlyphSlot, x + width - GlyphRoom + 4f, y, 0f, DetailSize, BoardInk.Row, Colour: Ink) { Glyph = ControlGlyphs.PadSideways });
    }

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
        + (pilot.Traits == PilotTraits.None ? string.Empty : ". " + CareerWords.TraitWords(pilot.Traits));


    private static string PilotName(CareerSortieDraft draft, int seat) =>
        seat == 0 ? draft.State.Hands.Captain.Name : draft.State.Hands.Crew.FirstOrDefault(c => c.Id == draft.Picks[seat].Pilot)?.Name ?? Lines.Text("career_sortie.no_pilot");

    // Whether the draft flies an air race, whose stake cell stands under the seats.
    private static bool Racing(CareerSortieDraft draft) => draft.Contract?.Job == JobType.AirRace;

    // The stake cell's figures: the stake and the most it may be.
    private static string StakeWords(CareerSortieDraft draft) =>
        Lines.Format("career_sortie.cash_of", draft.Stake, draft.State.Jobs.MaxStake);

    // A seat as the plane picker names it.
    private static string SeatName(int seat) =>
        seat == 0 ? Lines.Text("career_sortie.the_captains") : Lines.Format("career_sortie.wingman_s", seat);

    // A cell's or entry's bold first line, then lines wrapped under it that shrink to the room left.
    private static void Cell(BoardLayers layers, string head, string body, float x, float y, float width, float height, bool live, BoardTint? state = null)
    {
        Write(layers, head, x + 2f, y + 2f, width - 4f, RowSize, bold: true, live ? Ink : Faded);
        layers.Lines.Add(new BoardLine(body, x + 2f, y + 19f, width - 4f, DetailSize, BoardInk.Row, Colour: state ?? (live ? Ink : Faded))
        {
            Height = height - 21f,
        });
    }

    // Whether a row writes a pilot's skills: a wingman's cell no co-op guest flies, or a pilot in the pick list.
    private bool ShowsSkills(CareerSortieDraft draft, OriginalRow row) => _clip.Lifted
        ? _clip.Showing == FlightSheet.Pilots && OriginalWidgets.Indexed(row.Key, PickKeyPrefix) is { } entry && GuestEntry(entry) == null && Pilots[entry] != null
        : OriginalWidgets.Indexed(row.Key, PilotKeyPrefix) is > 0 and { } seat && draft.Picks[seat].Pilot != null && Router.Sortie.GuestState(seat) == null;

    // A chit pick is written into the seat at once through the ammo board's ACCEPT, so its rules and refusals stay the board's.
    // A co-op guest's goes to its host at once.
    private void Live(CareerAmmoPage ammo, bool taken)
    {
        if (taken)
        {
            ammo.Commit();
            Router.Sortie.Picked();
        }
    }

    // The roster: the heading, the cells' headings, each seat's band and the refusal of a launch the picks do not make.
    private void ComposeRoster(CareerSortieDraft draft, BoardLayers layers)
    {
        int flying = draft.Picks.Where((p, seat) => seat == 0 || p.Pilot != null || draft.IsSpare(seat)).Count();
        CareerClipboard<FlightSheet>.Heading(layers, Lines.Text("career_sortie.flight_roster"), Lines.Format("career_sortie.of_seats_fly", flying, SeatRows));
        var (pilot, plane, load) = Cells();
        float headY = CareerClipboard<FlightSheet>.Sheet.Y + 36f;
        foreach (var (word, x, width) in new[] { (Lines.Text("career_sortie.pilot"), pilot.X, pilot.Width), (Lines.Text("career_sortie.plane_caps"), plane.X, plane.Width), (Lines.Text("career_sortie.load"), load.X, load.Width) })
        {
            Write(layers, word, x + 2f, headY, width - 4f, DetailSize, bold: true, Faded);
        }

        float left = CareerClipboard<FlightSheet>.WritingX, right = left + CareerClipboard<FlightSheet>.WritingWidth;
        for (int seat = 0; seat < SeatRows; seat++)
        {
            float y = SeatY(seat);
            layers.Strokes.Add(new BoardStroke(left, y - 3f, right, y - 3f, Faded.R, Faded.G, Faded.B, 0.5f) { Width = 1f });
            Write(layers, (seat + 1).ToString(CultureInfo.InvariantCulture), left, y + 2f, NumberWidth, RowSize, bold: true);
            if (seat >= draft.Picks.Count)
            {
                Write(layers, Lines.Text("career_sortie.no_seat"), pilot.X + 2f, y + 2f, right - pilot.X, DetailSize, bold: false, Faded);
                continue;
            }

            var pick = draft.Picks[seat];
            var member = seat == 0 ? draft.State.Hands.Captain : draft.State.Hands.Crew.FirstOrDefault(c => c.Id == pick.Pilot);
            // The player flies the captain, so the cell states the seat's rule rather than skills. A co-op guest takes the
            // seat's pilot over: the cell names the guest, then the pilot and the guest's Ready mark.
            var human = seat > 0 ? Router.Sortie.GuestState(seat) : null;
            bool spare = draft.IsSpare(seat);
            string who = seat == 0 ? Lines.Text("career_sortie.captain") : member == null && !spare ? Lines.Text("career_sortie.no_pilot")
                : human is { } g ? string.Concat(spare ? Lines.Text("career_sortie.spare_plane") : member!.Name, "\n", g.Ready ? Lines.Text("career_sortie.ready") : Lines.Text("career_sortie.not_ready")) : member == null ? Lines.Text("career_sortie.spare_plane") : Skills(member) + ".";
            Cell(layers, Flier(seat) ?? PilotName(draft, seat), who, pilot.X, y, pilot.Width, Band - 6f, member != null || spare);
            if (human is { Refusal: { } refused })
            {
                Write(layers, refused, pilot.X + 2f, y + Band - 6f - DetailSize - 4f, pilot.Width - 4f, DetailSize, bold: false, Faded);
            }

            var build = draft.BuildOf(pick.Plane);
            string state = pick.Plane < 0 ? Lines.Text("career_sortie.loaned_plane") : CareerPlanePickContent.State(draft.State, pick.Plane);
            Cell(layers, build.Name, Career.AirframeLabel(build.Airframe) + "\n" + state, plane.X, y, plane.Width, Band - 6f, true,
                pick.Plane < 0 || draft.CanSeatPlane(pick.Plane) ? null : Alarm);
            // Each gun's round beside a hardpoint's rocket, a row each. A plane with more than four rows writes them smaller
            // to keep inside its band.
            var loads = draft.LoadRows(seat);
            float pitch = Math.Min(LinePitch, (Band - 10f) / Math.Max(1, loads.Count)), size = Math.Min(DetailSize, pitch);
            for (int n = 0; n < loads.Count; n++)
            {
                Write(layers, loads[n].Gun, load.X + 2f, y + 2f + (n * pitch), GunColumn, size, bold: false);
                Write(layers, loads[n].Rocket, load.X + 2f + GunColumn, y + 2f + (n * pitch), load.Width - 4f - GunColumn, size, bold: false);
            }
        }

        // An air race's stake takes the pilots' column under the seats, its refusal moved beside it.
        float under = SeatY(SeatRows);
        if (Racing(draft))
        {
            layers.Strokes.Add(new BoardStroke(left, under - 3f, right, under - 3f, Faded.R, Faded.G, Faded.B, 0.5f) { Width = 1f });
            Cell(layers, Lines.Text("career_sortie.stake_caps"), StakeWords(draft), pilot.X, under, pilot.Width, FootY - under, draft.Stake > 0);
        }

        if (draft.Order(out string? refusal) == null)
        {
            float y = under + 2f, x = Racing(draft) ? plane.X : left;
            layers.Lines.Add(new BoardLine(refusal ?? string.Empty, x, y, right - x, DetailSize, BoardInk.Row, Colour: Alarm)
            {
                Height = CareerClipboard<FlightSheet>.Sheet.Y + CareerClipboard<FlightSheet>.Sheet.Height - 6f - y,
            });
        }
    }

    // A lifted sheet: its heading and count, each entry that shows and the bar while it scrolls.
    // The seat's own entry is washed, and one that cannot be picked is faded with why.
    private void ComposeList(CareerSortieDraft draft, BoardLayers layers)
    {
        int seat = _clip.Subject, count = Count();
        bool pilots = _clip.Showing == FlightSheet.Pilots;
        CareerClipboard<FlightSheet>.Heading(layers, pilots ? Lines.Format("career_sortie.wingman_s_pilot", seat) : CareerPlanePickContent.Heading(draft, seat),
            pilots ? Lines.Format("career_sortie.pilots_aboard", Pilots.Count - 1) : Lines.Format("career_sortie.planes_on_the_deck", count));
        float x = CareerClipboard<FlightSheet>.WritingX, width = CareerClipboard<FlightSheet>.WritingWidth;
        foreach (int i in _clip.List.Shown(count, Pitch))
        {
            float y = _clip.List.Y(i, Pitch);
            bool live = EntryLive(draft, i);
            bool own = GuestEntry(i) is { } guest ? Router.Sortie.GuestAt(seat)?.Slot == guest.Slot
                : pilots ? draft.Picks[seat].Pilot == Pilots[i]?.Id && Router.Sortie.GuestAt(seat) == null : draft.Picks[seat].Plane == i;
            if (own)
            {
                layers.Fills.Add(new BoardFill(x - 4f, y - 2f, width + 8f, Pitch - 2f, 255, 255, 255, 0.35f));
            }

            var (facts, state) = pilots ? PilotEntry(draft, seat, i) : PlaneEntry(draft, seat, i);
            state = Held(draft, seat, i) ?? state;
            Cell(layers, EntryName(draft, i), facts, x, y, StateX - 4f, Pitch, live);
            Write(layers, state, x + StateX, y + 2f, width - StateX, DetailSize, bold: false, live ? Ink : Alarm);
        }

        _clip.List.ComposeBar(layers, count, Pitch);
    }

    // A pilot entry's skills and state: why they cannot fly, or the seat they hold.
    private (string Facts, string State) PilotEntry(CareerSortieDraft draft, int seat, int entry)
    {
        if (GuestEntry(entry) is { } guest)
        {
            // A guest's state is the seat it flies, else why this seat takes none, as GuestRefusal greys a contract seat.
            int flies = Enumerable.Range(1, draft.Picks.Count - 1).FirstOrDefault(s => Router.Sortie.GuestAt(s)?.Slot == guest.Slot);
            string why = Router.Sortie.GuestRefusal(seat) ?? (flies == seat ? Lines.Text("career_sortie.this_seat") : flies > 0 ? SeatName(flies) : Lines.Text("career_sortie.no_seat_mark"));
            return (Lines.Text("career_sortie.co_op_guest"), why);
        }

        if (Pilots[entry] is not { } pilot)
        {
            return (Lines.Text("career_sortie.this_plane_stays_home"), string.Empty);
        }

        int seated = draft.Picks.FindIndex(p => p.Pilot == pilot.Id);
        string state = !pilot.IsFit ? CareerCrewContent.ListLine(draft.State, pilot) : seated == seat ? Lines.Text("career_sortie.this_seat") : seated > 0 ? SeatName(seated) : Lines.Text("career_sortie.pilot_free");
        return (Skills(pilot), state);
    }

    // A plane entry's airframe and state, the plane picker's cells.
    private (string Facts, string State) PlaneEntry(CareerSortieDraft draft, int seat, int plane)
    {
        var cells = CareerPlanePickContent.Row(Career, draft.State, draft, seat, plane).Split('\t');
        return (cells[1], cells[2]);
    }

    private string EntryName(CareerSortieDraft draft, int entry) => GuestEntry(entry) is { } guest ? CareerSortieHost.GuestName(guest)
        : _clip.Showing == FlightSheet.Pilots
        ? Pilots[entry]?.Name ?? Lines.Text("career_sortie.no_pilot")
        : draft.State.Planes[entry].Build.Name;

    private bool EntryLive(CareerSortieDraft draft, int entry) => GuestEntry(entry) != null ? Router.Sortie.GuestRefusal(_clip.Subject) == null
        : Held(draft, _clip.Subject, entry) == null && (_clip.Showing == FlightSheet.Pilots
            ? draft.CanSwapPilot(_clip.Subject, Pilots[entry]?.Id) && (Pilots[entry] != null || !Following)
            : draft.CanSeatPlane(entry));

    // Who else holds a list entry for `seat`: the player flying the other seat that has the plane or names the pilot. Null
    // when nobody does, so the pick may take or swap it. A guest's pick swaps an AI wingman's plane, as its host settles it.
    private string? Held(CareerSortieDraft draft, int seat, int entry)
    {
        int holder = _clip.Showing == FlightSheet.Pilots
            ? (GuestEntry(entry) != null || Pilots[entry] is not { } pilot ? -1 : draft.PilotHolder(seat, pilot.Id))
            : Following ? draft.PlayerPlaneHolder(seat, entry, Router.Sortie.GuestFlies) : draft.PlaneHolder(seat, entry);
        return holder >= 0 ? Router.Sortie.Holder(holder) : null;
    }

    private float SeatY(int seat) => CareerClipboard<FlightSheet>.Sheet.Y + SeatTop + (seat * Band);

    // The human flying `seat`, by name: a co-op guest. Null for the gang's own fliers.
    private string? Flier(int seat) => seat == 0 ? null
        : Router.Sortie.HostDraft is { } word ? word.Guests.FirstOrDefault(g => g.Seat == seat)?.Name
        : Router.Sortie.GuestAt(seat) is { } guest ? CareerSortieHost.GuestName(guest) : null;

    // A wingman's pilot cell lifts its list on a host, and on a guest only its own seat's. A guest's press on a seat it
    // may take asks for that seat.
    private bool PilotLive(CareerSortieDraft draft, int seat) => seat > 0 && !draft.IsSpare(seat) && (!Following || seat == Router.Sortie.OwnSeat || Router.Sortie.TakesSeat(seat));

    // A co-op guest's READY in place of LAUNCH, CANCEL READY once it is Ready; live while the guest has a seat.
    private OriginalRow ReadyPlaque(int index) => CareerClipboard<FlightSheet>.Plaque(ReadyKey,
        Router.Door?.CoopReady == true ? Lines.Text("career_sortie.cancel_ready") : Lines.Text("career_sortie.ready_caps"), index, 2, Router.Sortie.OwnSeat != null);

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
    private int Count() => _clip.Showing == FlightSheet.Pilots ? Pilots.Count + Router.Sortie.Guests.Count : Router.Draft!.State.Planes.Count;

    // A pilot list's guest entry, after the crew's pilots: a joined co-op guest (phase 6 C23). Null for a pilot's entry.
    private CoopGuest? GuestEntry(int entry) =>
        _clip.Showing == FlightSheet.Pilots && entry >= Pilots.Count && entry - Pilots.Count < Router.Sortie.Guests.Count
            ? Router.Sortie.Guests[entry - Pilots.Count]
            : null;

    // A pilot picked for a seat takes it back from a guest placed there.
    private bool PickPilot(CareerSortieDraft draft, int seat, int? pilot)
    {
        bool taken = draft.SwapPilot(seat, pilot);
        if (taken)
        {
            Router.Sortie.UnpinGuest(seat);
        }

        return taken;
    }

    // Lifts the roster to a seat's list with the cursor on `entry`, the seat's own.
    private void Lift(FlightSheet sheet, int seat, int entry)
    {
        _clip.Lift(sheet, seat);
        _clip.List.Reveal(entry, Count(), Pitch);
        Chrome.Host.FocusKey(PickKeyPrefix + entry.ToString(CultureInfo.InvariantCulture));
    }

    // Drops the sheet onto the roster, the cursor back on the cell it was lifted from.
    private void Drop()
    {
        var (sheet, seat) = (_clip.Showing, _clip.Subject);
        _clip.Drop();
        Chrome.Host.FocusKey(sheet switch
        {
            FlightSheet.Pilots => PilotKeyPrefix + seat.ToString(CultureInfo.InvariantCulture),
            FlightSheet.Planes => PlaneKey(seat),
            _ => LoadKey(seat),
        });
    }

    // The load cell's press: the seat's chit over a fresh working copy of the ammo board's, as CHANGE AMMO opens it. The
    // hold's list starts under the plane's mounts, the first mount focused.
    private void OpenLoad(int seat)
    {
        if (Router.Ammo is not { } ammo)
        {
            return;
        }

        Router.Draft!.AmmoSeat = seat;
        ammo.Discard();
        _clip.Lift(FlightSheet.Chit, seat);
        var mounts = Mounts(ammo);
        _mount = mounts.FirstOrDefault();
        float top = MountY(mounts.Count) + HoldGap + HoldHeads;
        _hold = new Scroll(Chrome, "LB_HOLD_LIST", CareerClipboard<FlightSheet>.WritingX, CareerClipboard<FlightSheet>.WritingWidth, top, FootY - 4f);
        Chrome.Host.FocusKey(FieldKey(_mount));
    }

    // The ammo board's content while the chit shows, else null.
    private CareerAmmoPage? Chit() => _clip.Showing == FlightSheet.Chit && Router.Draft != null ? Router.Ammo : null;

    // The chit's rows: one per mount, then the focused mount's list of what the hold has and, on a pylon, the action for all
    // hardpoints. BACK TO THE ROSTER comes last. The focused mount follows the cursor while it is on a mount.
    private void ChitRows(CareerAmmoPage ammo, List<OriginalRow> rows)
    {
        // The keys and the pad edit the mount they walk onto. The pointer's hover moves the focus too, over mounts on its way
        // down to the list, so only its press picks one.
        var mounts = Mounts(ammo);
        int onMount = Chrome.Host.FocusedRow - Rail.Count;
        if (Chrome.Host.CopyWay != CopyWay.Pointer && onMount >= 0 && onMount < mounts.Count)
        {
            _mount = mounts[onMount];
        }

        float x = CareerClipboard<FlightSheet>.WritingX - 4f, width = CareerClipboard<FlightSheet>.WritingWidth + 8f;
        for (int i = 0; i < mounts.Count; i++)
        {
            rows.Add(new OriginalRow(FieldKey(mounts[i]), ammo.Mount(mounts[i]), OriginalRowKind.ListRow, x, MountY(i) - 1f, width, LinePitch, true, 0, null));
        }

        // A plane with no gun and no pylon has no mount, so no list.
        var field = ammo.Combo(_mount);
        foreach (int e in field == null ? Enumerable.Empty<int>() : _hold.Shown(field.Entries.Count, LinePitch))
        {
            rows.Add(new OriginalRow(EntryKey(e), field!.Entries[e], OriginalRowKind.ListRow, x, _hold.Y(e, LinePitch) - 1f, width, LinePitch, field.IsAllowed(e), 0, null));
        }

        if (_mount >= CustomPlaneDef.GunSlots)
        {
            const float actionWidth = 150f;
            rows.Add(new OriginalRow(AllPylonsKey, Lines.Text("career_sortie.same_on_every_hardpoint"), OriginalRowKind.ListRow, x + width - actionWidth, MountY(mounts.Count) + HoldGap - 1f,
                actionWidth, LinePitch, ammo.Loadout.Pylons[_mount - CustomPlaneDef.GunSlots] != null, 0, null));
        }

        if (!Following)
        {
            // REARM with the cost of what it buys, greyed while it buys nothing.
            var buys = Router.Draft!.RearmLines(Router.Sortie.Edits).Where(l => l.Short == null).ToList();
            rows.Add(CareerClipboard<FlightSheet>.Plaque(RearmKey, buys.Count > 0 ? Lines.Format("career_sortie.rearm", CareerWords.Money(buys.Sum(l => l.Cost))) : Lines.Text("career_sortie.rearm_caps"), 0, 2, buys.Count > 0));
        }

        rows.Add(CareerClipboard<FlightSheet>.Plaque(RosterKey, Lines.Text("career_sortie.back_to_the_roster"), 1, 2, true));
    }

    // A chit press: a mount focuses it, a line of the hold sets the focused mount's load live, and the action fills every
    // hardpoint. BACK TO THE ROSTER drops the chit with the loads kept.
    private void ActivateChit(CareerAmmoPage ammo, OriginalRow row)
    {
        if (row.Key == RosterKey)
        {
            Drop();
        }
        else if (row.Key == RearmKey && !Following)
        {
            Router.Draft!.Rearm(Router.Sortie.Edits);
            ammo.Discard();
        }
        else if (row.Key == AllPylonsKey && _mount >= CustomPlaneDef.GunSlots)
        {
            ammo.RocketOnEveryPylon(_mount);
            Live(ammo, true);
        }
        else if (OriginalWidgets.Indexed(row.Key, OriginalWidgets.FieldKeyPrefix) is { } mount && ammo.Combo(mount) is { } field)
        {
            // A press on a key or the pad opens the mount's list: the cursor goes to its load there.
            _mount = mount;
            if (!Chrome.Host.Press.Pointer)
            {
                _hold.Reveal(field.Selected, field.Entries.Count, LinePitch);
                Chrome.Host.FocusKey(EntryKey(field.Selected));
            }
        }
        else if (OriginalWidgets.Entry(row.Key) is { } entry)
        {
            // A pick, the load already taken among them, closes the list for the keys and the pad: the cursor goes back to its mount.
            bool taken = ammo.Take(_mount, entry);
            Live(ammo, taken);
            if (!Chrome.Host.Press.Pointer && (taken || entry == ammo.Combo(_mount)?.Selected))
            {
                Chrome.Host.FocusKey(FieldKey(_mount));
            }
        }
    }

    // The chit: its heading, each mount's load and count, then the focused mount's list of what the hold has. A line
    // gives the type's figures from the game's weapon data, the stock left once every flying plane is loaded, and the
    // catalogue price. A type the field greys stays listed, faded. With the `pad` on the edited mount, its load shows the step glyph.
    private void ComposeChit(CareerSortieDraft draft, CareerAmmoPage ammo, BoardLayers layers, bool pad)
    {
        int seat = _clip.Subject;
        var pick = ammo.Loadout;
        CareerClipboard<FlightSheet>.Heading(layers, Lines.Text("career_sortie.armourers_chit"),
            Lines.Format("career_sortie.seat", seat + 1, draft.BuildOf(pick.Plane).Name));
        TableLine(layers, MountColumns, 2, CareerClipboard<FlightSheet>.Sheet.Y + 36f, new[] { Lines.Text("career_sortie.mount"), Lines.Text("career_sortie.load"), Lines.Text("career_sortie.count") }, Faded, bold: true);
        var mounts = Mounts(ammo);
        float x = CareerClipboard<FlightSheet>.WritingX - 4f, width = CareerClipboard<FlightSheet>.WritingWidth + 8f;
        for (int i = 0; i < mounts.Count; i++)
        {
            if (mounts[i] == _mount)
            {
                layers.Fills.Add(new BoardFill(x, MountY(i) - 1f, width, LinePitch, 255, 255, 255, 0.35f));
            }

            // A load the hold cannot fill, a kept rack flying empty, greys as its line in the list does.
            var (count, _) = draft.Mount(seat, pick, mounts[i]);
            bool buttons = pad && mounts[i] == _mount;
            var load = ammo.Combo(mounts[i])!;
            TableLine(layers, MountColumns, 2, MountY(i), new[] { ammo.Mount(mounts[i]), buttons ? string.Empty : load.Text,
                count.ToString(CultureInfo.InvariantCulture) }, load.IsAllowed(load.Selected) ? Ink : Spent, bold: mounts[i] == _mount);
            if (buttons)
            {
                PadButtons(layers, load.Text, MountY(i));
            }
        }

        if (ammo.Combo(_mount) is { } field)
        {
            ComposeHold(draft, ammo, field, MountY(mounts.Count) + HoldGap, layers);
        }

        if (!Following)
        {
            // REARM's refusal, else each line it cannot buy and why, on the foot line.
            string foot = draft.State.Market.RearmRefusal ?? string.Join(". ", draft.RearmLines(Router.Sortie.Edits).Where(l => l.Short != null)
                .Select(l => (l.Rounds is { } line ? CareerWords.RoundsName(Career, line) : Career.RocketLabel(l.Rocket!)) + ": " + l.Short));
            layers.Lines.Add(new BoardLine(foot, CareerClipboard<FlightSheet>.WritingX, FootY, CareerClipboard<FlightSheet>.WritingWidth, DetailSize, BoardInk.Row, Colour: Alarm)
            {
                Height = FootRoom,
            });
        }
    }

    // The focused mount's list of what the hold has under its heading `head`, each type's line and the bar while it scrolls.
    private void ComposeHold(CareerSortieDraft draft, CareerAmmoPage ammo, CampaignCombo field, float head, BoardLayers layers)
    {
        int seat = _clip.Subject;
        var pick = ammo.Loadout;
        var tunes = draft.State.Tunes;
        float x = CareerClipboard<FlightSheet>.WritingX - 4f, width = CareerClipboard<FlightSheet>.WritingWidth + 8f;
        bool guns = _mount < CustomPlaneDef.GunSlots;
        Write(layers, Lines.Format("career_sortie.in_the_hold_for", ammo.Mount(_mount).ToUpperInvariant()), CareerClipboard<FlightSheet>.WritingX, head,
            guns ? CareerClipboard<FlightSheet>.WritingWidth : CareerClipboard<FlightSheet>.WritingWidth - 156f, DetailSize, bold: true);
        // The smaller type keeps ARMOUR and HEALTH inside their figures' columns.
        TableLine(layers, HoldColumns, 1, head + 18f, new[] { Lines.Text("career_sortie.load"), Lines.Text("career_sortie.armour"), Lines.Text("career_sortie.health"), guns ? Lines.Text("career_sortie.fire_rate") : Lines.Text("career_sortie.blast"), Lines.Text("career_sortie.left"), Lines.Text("career_sortie.price") }, Faded, bold: true,
            size: ChromeType.Size(ChromeSize.Note));
        foreach (int e in _hold.Shown(field.Entries.Count, LinePitch))
        {
            float y = _hold.Y(e, LinePitch);
            if (e == field.Selected)
            {
                layers.Fills.Add(new BoardFill(x, y - 1f, width, LinePitch, 255, 255, 255, 0.35f));
            }

            var (line, rocket) = ammo.EntryLoad(_mount, e);
            string? id = line is { } l ? SortieOrder.GunWeapon(l.Calibre, l.Kind) : rocket;
            var data = id == null ? null : draft.Weapon(id);
            string left = line is { } held ? draft.Left(seat, pick, held)?.ToString(CultureInfo.InvariantCulture) ?? Lines.Text("career_sortie.no_limit")
                : rocket != null ? draft.Left(seat, pick, rocket).ToString(CultureInfo.InvariantCulture) : string.Empty;
            string price = line is { } bought ? (bought.Kind == AmmoKind.Slug ? Lines.Text("career_sortie.no_charge") : CareerWords.Money(PortShelf.LotPrice(bought, tunes)) + "/100")
                : rocket != null ? CareerWords.Money(tunes.Market.RocketPrice(rocket)) : string.Empty;
            TableLine(layers, HoldColumns, 1, y, new[] { field.Entries[e], Figure(data?.ArmorDamage), Figure(data?.HealthDamage),
                guns ? Figure(data?.FireRate, "/s") : Figure(data?.ImpactProximity, " m"), left, price }, field.IsAllowed(e) ? Ink : Spent, bold: e == field.Selected);
        }

        _hold.ComposeBar(layers, field.Entries.Count, LinePitch);
    }

    // LAUNCH, greyed while the picks make no order or a co-op guest is not Ready (as the campaign's FLY MISSION). A Legends launch greys too while a co-op guest's
    // pick is no spare. The refusal is the label.
    private (string Label, bool Live) Launch(CareerSortieDraft draft) =>
        draft.Order(out _) == null ? (Lines.Text("career_sortie.launch"), false) : Router.Sortie.LaunchRefusal() is { } refusal ? (refusal, false)
            : Racing(draft) && draft.Stake < 1 ? (Lines.Text("career_sortie.no_cash_to_stake"), false) : (Lines.Text("career_sortie.launch"), Router.Sortie.GuestsReady);
}
