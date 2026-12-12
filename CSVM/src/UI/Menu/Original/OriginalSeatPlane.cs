using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Hangar;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The remake-only per-seat aircraft screen, nothing on it decoded.
/// Each further seat picks its own aircraft here in player order, after the local lobby's FLY,
/// Instant Action's FLY MISSION or the lobby's Ready. It wears the campaign plane-selection board
/// over the shared roster, the lobby's walk over the stock rows alone unless the host allows custom
/// planes. Accept selects, Accept again confirms and hands on, and WEAPON LOADOUT opens that seat's
/// own fit. Back and CANCEL SELECTIONS drop a selection, then leave the walk with every seat kept.
/// The picking seat's device and seat 0's mouse drive it, and the last confirm is the launch, the
/// Ready or FLY's return.
/// </summary>
public sealed partial class OriginalShell
{
    /// <summary>The per-seat screen's list field, the one field row of its page.</summary>
    public const string SeatPlaneFieldKey = "FIELD:0";

    private SeatPlanePage? _seatPage;
    private PlayerSeat? _pickingSeat;
    private OriginalScreen _seatReturn = OriginalScreen.FreeFlight;

    // The rows a lobby's further seat may fly, taken once as a lobby walk begins. That is the whole
    // shared roster while the host allows custom planes, else the stock rows it leads with.
    private IReadOnlyList<MenuAircraft> _lobbyRoster = Array.Empty<MenuAircraft>();

    /// <summary>The seat picking on the per-seat screen, as its index, or -1 off that screen.</summary>
    public int PickingSeat => _screen == OriginalScreen.SeatPlane && _pickingSeat is { } seat ? SeatIndex(seat) : -1;

    /// <summary>The screen the per-seat walk returns to, meaningful while <see cref="PickingSeat"/> is not -1.</summary>
    public OriginalScreen SeatReturn => _seatReturn;

    // The screens a per-seat walk stands on: the picker itself, and the Weapon Loadout it opens for
    // the picking seat. ⚠ Both, not just the picker. The seat that opened the loadout still owns
    // every frame while it is showing, and the walk has to survive the trip; treating only the
    // picker as the walk's screen made the picking seat's Back unjoin it from the loadout screen.
    private bool OnSeatWalk =>
        _screen == OriginalScreen.SeatPlane
        || (_screen == OriginalScreen.InstantActionLoadout && InstantAction.OnSeatLoadout);

    // The rows the walk offers: the lobby's own over the lobby, else the whole shared roster.
    private IReadOnlyList<MenuAircraft> WalkRoster => _seatReturn == OriginalScreen.Lobby ? _lobbyRoster : _setup.Roster;

    /// <summary>Opens the per-seat aircraft screen over the local lobby showing, as its FLY does with
    /// a joined seat still to pick, the screenshot aid's pose. Nothing happens off the local lobby or
    /// with every seat picked.</summary>
    public void PoseSeatWalk() => BeginLocalSeatWalk();

    // Seat 0's frame as the screen showing takes it: whole, except on a screen standing for another
    // seat, where only the pointer is kept. That is a walk's screens while another seat is picking,
    // and the campaign check's screens while the field names a guest. ⚠ Keep the pointer. The mouse
    // rides seat 0's source, so dropping the whole frame would take the one device a pilot without
    // a pad of their own can pick with; the seat's identity, never the device kind, decides here.
    private MenuCommands SeatZeroFrame(MenuCommands commands) =>
        (OnSeatWalk && _pickingSeat != null && !ReferenceEquals(_pickingSeat, Seat0)) || Campaign.CheckSeat > 0
            ? new MenuCommands { Pointer = commands.Pointer }
            : commands;

    // Whether the walk lets a seat take a row: Instant Action's course refuses a plane by its node.
    private bool WalkAdmits(MenuAircraft row) => _seatReturn != OriginalScreen.InstantAction || _instantAction.Admits(row.Node);

    private int SeatIndex(PlayerSeat seat)
    {
        var seats = _setup.Seats;
        for (int i = 0; i < seats.Count; i++)
        {
            if (ReferenceEquals(seats[i], seat))
            {
                return i;
            }
        }

        return -1;
    }

    // The first joined seat after seat 0 that has not confirmed, or null: the order the walk takes.
    private PlayerSeat? NextUnconfirmed()
    {
        var seats = _setup.Seats;
        for (int i = 1; i < seats.Count; i++)
        {
            if (!seats[i].Confirmed)
            {
                return seats[i];
            }
        }

        return null;
    }

    // The local lobby's FLY with a joined seat still to confirm: that seat's own screen, the walk
    // returning to the lobby showing. False once every seat has confirmed.
    private bool BeginLocalSeatWalk()
    {
        if (!LocalLobby.Owns(_screen) || NextUnconfirmed() is not { } next)
        {
            return false;
        }

        EnterSeatPlane(next, _screen);
        return true;
    }

    // FLY MISSION with a second pilot joined: seat 0's pick is the Pilot Plane row, the setup's
    // roster becomes the Pilot Plane list so every seat's cursor indexes the same rows, and the
    // walk starts; with nobody left to pick it is the launch itself.
    private MenuExit? BeginInstantActionSeatWalk()
    {
        if (Seat0 is not { } seat)
        {
            return null;
        }

        var roster = InstantAction.PilotRoster;
        _setup.SetRoster(roster);
        int last = Math.Max(0, roster.Count - 1);
        foreach (var joined in _setup.Seats)
        {
            joined.Cursor = Math.Clamp(joined.Cursor, 0, last);
            // A pick the course now refuses is taken back, as a lobby's course change clears a Ready.
            if (!ReferenceEquals(joined, seat) && roster.Count > 0 && !_instantAction.Admits(roster[joined.Cursor].Node))
            {
                while (_setup.Back(joined) != SeatBack.Browsing)
                {
                }
            }
        }

        while (_setup.Back(seat) != SeatBack.Browsing)
        {
        }

        _setup.Browse(seat, Math.Clamp(InstantAction.PilotRow, 0, last));
        _setup.Select(seat);
        _seatReturn = OriginalScreen.InstantAction;
        return AdvanceSeatWalk();
    }

    // The lobby's Ready with a further seat in the match. Each such seat picks again from browsing.
    // A seat the host gave no place stands confirmed, so the walk passes it. ⚠ Keep the shared
    // roster's indices; the seat's loadout reads its cursor against that roster.
    private void BeginLobbySeatWalk()
    {
        var seats = _setup.Seats;
        int places = _net?.Dogfight?.SeatsFlown ?? 1;
        _lobbyRoster = _net?.Dogfight?.Rules.AllowCustom == true
            ? _setup.Roster
            : _setup.Roster.TakeWhile(row => !row.IsCustom).ToList();
        for (int i = 1; i < seats.Count; i++)
        {
            // Two steps back reach browsing from any stage: confirmed, then selected.
            _setup.Back(seats[i]);
            _setup.Back(seats[i]);
            if (seats[i].Cursor >= _lobbyRoster.Count)
            {
                _setup.Browse(seats[i], 0);
            }

            if (i >= places)
            {
                _setup.Select(seats[i]);
                _setup.Confirm(seats[i]);
            }
        }

        _seatReturn = OriginalScreen.Lobby;
        _ = AdvanceSeatWalk();
    }

    private void EnterSeatPlane(PlayerSeat seat, OriginalScreen returnTo)
    {
        _pickingSeat = seat;
        _seatReturn = returnTo;
        _seatPage = new SeatPlanePage(this, seat);
        Open(OriginalScreen.SeatPlane);
        _focus[(int)OriginalScreen.SeatPlane] = 0;
    }

    // After a confirm or an unjoin: the next seat still to pick, else the end of the walk.
    private MenuExit? AdvanceSeatWalk()
    {
        if (NextUnconfirmed() is { } next)
        {
            EnterSeatPlane(next, _seatReturn);
            return null;
        }

        return FinishSeatWalk();
    }

    // Every seat confirmed: the launch, whichever screen the walk came from, the last seat's
    // confirm standing in for seat 0's press there. The screen it returns to opens first, so a
    // local launch reads that screen's own mode. ⚠ Leave the gate to FLY's own rule: a Dogfight
    // a seat left mid-walk must return the screen with FLY to press rather than fly.
    private MenuExit? FinishSeatWalk()
    {
        var back = _seatReturn;
        Open(back);
        if (back == OriginalScreen.Lobby)
        {
            Lobby.ReadySeats(_setup.Seats, _lobbyRoster);
            return null;
        }

        if (back != OriginalScreen.InstantAction)
        {
            return LocalLobby.Owns(back) ? LocalLobby.Launch() : null;
        }

        if (Seat0 is not { } seat)
        {
            return null;
        }

        _setup.Confirm(seat);
        return _instantAction.BuildExit(_setup.Choices(_flightDevices), bots: _setup.Bots.LaunchEntries());
    }

    // Back's one way out of the walk, whoever pressed it. The screen it came from returns with
    // every seat kept and seat 0 browsing, and a launch pressed again walks them again.
    private void CancelSeatWalk()
    {
        if (Seat0 is { } seat)
        {
            while (_setup.Back(seat) != SeatBack.Browsing)
            {
            }
        }

        Open(_seatReturn);
    }

    private MenuExit? ActivateSeatPlane(OriginalRow row)
    {
        if (_seatPage is not { } page || _pickingSeat is not { } seat)
        {
            return null;
        }

        if (OriginalWidgets.Entry(row.Key) is { } entry)
        {
            page.List.Move(entry - page.List.Highlight);
            TakeSeatPick(page, seat);
            return null;
        }

        switch (row.Key)
        {
            case SeatPlaneFieldKey:
                if (seat.Locked)
                {
                    return ConfirmSeatPick(seat);
                }

                if (page.List.Open)
                {
                    TakeSeatPick(page, seat);
                }
                else
                {
                    page.List.Expand();
                }

                return null;
            case nameof(BoardButton.ChangeAmmo):
                InstantAction.OpenSeatLoadout(seat);
                return null;
            case nameof(BoardButton.AcceptSelections):
                if (seat.Locked)
                {
                    return ConfirmSeatPick(seat);
                }

                TakeSeatPick(page, seat);
                return null;
            case nameof(BoardButton.CancelSelections):
                // The pointer's Back, in the picking seat's own two stages: the selection goes
                // first, then the walk. ⚠ Keep the second stage; a mouse has no other way off this
                // screen, Back being the picking seat's device alone.
                if (seat.Locked)
                {
                    ReopenSeatList(page, seat);
                }
                else
                {
                    CancelSeatWalk();
                }

                return null;
            default:
                return null;
        }
    }

    // The first Accept: the highlighted row becomes the seat's cursor and its selection, and the
    // list closes over it, the silhouette and ratings now standing for the pick.
    private void TakeSeatPick(SeatPlanePage page, PlayerSeat seat)
    {
        int pick = page.List.Confirm() ?? page.List.Highlight;
        if (pick >= 0 && pick < WalkRoster.Count && !WalkAdmits(WalkRoster[pick]))
        {
            // The list reopens on the refused row, the reason over it in a lobby's refused Ready.
            page.List.Expand();
            RaiseDialog(_instantAction.PlaneRefusal(new[] { WalkRoster[pick].Node }) ?? string.Empty, DialogIcon.Warning, Ok());
            return;
        }

        page.List.Select(pick);
        _setup.Browse(seat, pick);
        _setup.Select(seat);
        _focus[(int)OriginalScreen.SeatPlane] = 0;
    }

    private MenuExit? ConfirmSeatPick(PlayerSeat seat)
    {
        _setup.Confirm(seat);
        return AdvanceSeatWalk();
    }

    // The picking seat's undo, taken by Back over a closed list and by CANCEL SELECTIONS: the
    // selection goes and the list reopens over it, the seat keeping its place in the walk.
    private void ReopenSeatList(SeatPlanePage page, PlayerSeat seat)
    {
        _setup.Back(seat);
        page.List.Expand();
        _focus[(int)OriginalScreen.SeatPlane] = 0;
    }

    // Back on the per-seat screen, which only the picking seat's device can press: it takes back a
    // selection first and leaves the walk from the open list, so two presses at most reach the
    // screen the walk came from. Neither unjoins, a pilot leaving the sortie only on the Instant
    // Action screen or with their device.
    private MenuExit? BackSeatPlane()
    {
        if (_seatPage is not { } page || _pickingSeat is not { } seat)
        {
            return AdvanceSeatWalk();
        }

        if (seat.Locked)
        {
            ReopenSeatList(page, seat);
            return null;
        }

        CancelSeatWalk();
        return null;
    }

    // The screen as the shared board component composes it over the seat's page, with the seat
    // strip naming who is picking.
    private void ComposeSeatPlane(int focus, BoardLayers layers)
    {
        if (_seatPage is not { } page)
        {
            return;
        }

        bool pressed = _pressed >= 0 && _pressed == focus;
        var board = CampaignBoards.For(page, focus, pressed, string.Empty, null, _campaignLayout);
        layers.Backdrop.AddRange(board.Backdrop);
        layers.Fills.AddRange(board.Fills);
        layers.Pictures.AddRange(board.Pictures);
        layers.Lines.AddRange(board.Lines);
        layers.Plaques.AddRange(board.Plaques);
        layers.Overlays.AddRange(board.Overlays);
        if (CampaignSeatPanel() is { } strip)
        {
            layers.Overlays.Add(strip);
        }
    }

    /// <summary>
    /// One seat's picker as a campaign page, so <c>CampaignBoards.For</c> draws it in the
    /// plane-selection board's shape. That is the list field over the shared roster, the silhouette
    /// of the row under the cursor and its ratings and weapon column. WEAPON LOADOUT stands over a
    /// selection, then ACCEPT and CANCEL SELECTIONS. The page composes only; the shell applies every press itself,
    /// since the picks are the shared setup's stages and not a profile's slots.
    /// </summary>
    private sealed class SeatPlanePage : ICampaignPage
    {
        // The pilot block's authored geometry, the fallback under each row read.
        private const string Section = CampaignLayout.PlaneSelectionSection;
        private const float ComboX = 138f;
        private const float ComboY = 132f;
        private const float ComboWidth = 271f;
        private const int ItemHeight = 15;
        private const int ItemsDisplayed = 13;
        private const float HeadingY = 102f;

        // The board's second crew block, which one seat's picker leaves empty: the campaign page's
        // own drop onto the wingman heading, where the other seats' standing goes instead.
        private const float SlotDrop = 218f;
        private const float PlaneNameX = 236f;
        private const float PlaneNameY = 106f;
        private const float SilhouetteX = 444f;
        private const float SilhouetteY = 138f;
        private const float RatingX = 430f;
        private const float RatingY = 228f;
        private const float RatingPitch = 17f;
        private const float RatingWidth = 140f;
        private const float WeaponsX = 578f;
        private const float WeaponsWidth = 160f;
        private const float TitleX = 132f;
        private const float TitleY = 36f;
        private const float TitleWidth = 190f;
        private const float LineX = 136f;
        private const float LineY = 70f;
        private const float LineWidth = 500f;
        private const float TitleFont = 20f;
        private const float BodyFont = 12f;
        private const int SilhouetteFrames = 12;

        // One frame of fc_planeicons.png, 80 by 960 over its 12 frames.
        private const float SilhouetteSize = 80f;

        // The plaques after the list field, in the order the campaign board's own page puts them:
        // the crew block's paper button, then the two commit strips. WEAPON LOADOUT stands only over
        // a selection, because a fit needs an aeroplane to hang on and the seat has picked none
        // while its list is open. Every lock and unlock parks the focus back on the list, so the row
        // moving with the stage costs no cursor.
        private static readonly BoardButton[] SelectedPlaques =
            { BoardButton.ChangeAmmo, BoardButton.AcceptSelections, BoardButton.CancelSelections };

        private static readonly BoardButton[] BrowsingPlaques =
            { BoardButton.AcceptSelections, BoardButton.CancelSelections };

        private static readonly string[] RatingKeys = { "PS_T_TOPSPEEDP", "PS_T_ARMORP", "PS_T_AGILITYP", "PS_T_OFFENSEP" };
        private static readonly string[] RatingWords = { "Poor", "Fair", "Average", "Good", "Excellent" };
        private static readonly int[] Calibres = { 70, 60, 50, 40, 30 };

        private readonly OriginalShell _shell;
        private readonly PlayerSeat _seat;

        public SeatPlanePage(OriginalShell shell, PlayerSeat seat)
        {
            _shell = shell;
            _seat = seat;
            var layout = shell._campaignLayout;
            var (x, y, width) = layout.Box(Section, "PS_D_PILOTPLANE", ComboX, ComboY, ComboWidth);
            List = new CampaignCombo(x, y, width,
                layout.Int(Section, "PS_D_PILOTPLANE", "ItemHeight", ItemHeight),
                layout.Int(Section, "PS_D_PILOTPLANE", "TotalDisplayed", ItemsDisplayed));
            var roster = shell.WalkRoster;
            var entries = new List<string>(roster.Count);
            foreach (var row in roster)
            {
                entries.Add(row.Name);
            }

            List.Load(entries, seat.Cursor);
            List.Allowed = i => shell.WalkAdmits(roster[i]);
            if (!seat.Locked)
            {
                List.Expand();
            }
        }

        /// <summary>The list field: open while the seat browses, closed over its selection.</summary>
        public CampaignCombo List { get; }

        public CampaignScreen Screen => CampaignScreen.PlaneSelection;

        public string Title => Lines.Text("lobby.plane_selection");

        public int RowCount => Plaques.Length + 1;

        public int OpeningRow => 0;

        public string Footer => List.Open
            ? Lines.Text("lobby.seat_footer_list")
            : Lines.Text("lobby.seat_footer");

        public HangarArt? Art => null;

        public CampaignTextEntry? TextEntry => null;

        public IReadOnlyList<BoardStroke> Strokes => Array.Empty<BoardStroke>();

        public IReadOnlyList<BoardFill> Fills => Array.Empty<BoardFill>();

        public IReadOnlyList<BoardNote> Notes => Array.Empty<BoardNote>();

        /// <summary>The silhouette of the aircraft under the cursor, the airframe's frame of the
        /// icon sheet at <c>PS_P_PILOTPLANE</c>.</summary>
        public IReadOnlyList<BoardPicture> Pictures
        {
            get
            {
                if (Current is not { } row)
                {
                    return Array.Empty<BoardPicture>();
                }

                var layout = _shell._campaignLayout;
                var (x, y) = layout.At(Section, "PS_P_PILOTPLANE", SilhouetteX, SilhouetteY);
                if (ModPlaneArt.Picture(row.Node, ModArtView.Plan, x, y, SilhouetteSize, SilhouetteSize) is { } own)
                {
                    return new[] { own };
                }

                if (StockAirframes.IdOf(row.Node) is not { } airframe)
                {
                    return Array.Empty<BoardPicture>();
                }

                var fallback = new BoardArt(BoardArtLibrary.Ui, "FC_PlaneIcons.Png", SilhouetteFrames);
                return new[] { new BoardPicture(layout.Art(Section, "PS_P_PILOTPLANE", fallback), x, y, airframe) };
            }
        }

        /// <summary>The title, the line naming whose pick this is and what the screen waits for,
        /// the seat's tag in the pilot heading's slot, the aircraft under the cursor and its
        /// ratings and weapons.</summary>
        public IReadOnlyList<BoardLine> Captions
        {
            get
            {
                var layout = _shell._campaignLayout;
                int player = _shell.SeatIndex(_seat) + 1;
                var (titleX, titleY, titleWidth) = layout.Box(Section, "PS_T_TITLE", TitleX, TitleY, TitleWidth);
                var (lineX, lineY, lineWidth) = layout.Box(Section, "PS_T_MISSIONINFO", LineX, LineY, LineWidth);
                var (headX, headY, headWidth) = layout.Box(Section, "PS_T_PILOT", ComboX, HeadingY, 94f);
                var (otherX, otherY, otherWidth) = layout.Box(Section, "PS_T_WINGMAN", ComboX, HeadingY + SlotDrop, 94f);
                var lines = new List<BoardLine>
                {
                    new(Title, titleX, titleY, titleWidth, TitleFont, BoardInk.Heading),
                    new(Status(player), lineX, lineY, lineWidth, 15, BoardInk.Detail, Italic: true),
                    new($"P{player}", headX, headY, headWidth, 15, BoardInk.Heading),
                    new(Others(), otherX, otherY, TitleWidth * 3f, 15, BoardInk.Detail),
                };
                if (Current is not { } row)
                {
                    return lines;
                }

                var (nameX, nameY, nameWidth) = layout.Box(Section, "PS_T_PILOTPLANE", PlaneNameX, PlaneNameY, 400f);
                lines.Add(new BoardLine(row.Name, nameX, nameY, nameWidth, BodyFont, BoardInk.Row));
                // A mod rates on its parent's stat row and its own stock fit.
                if (StockAirframes.IdOf(AirframeRegistry.Shared.StockNodeOf(row.Node)) is not { } airframe)
                {
                    return lines;
                }

                var stock = _shell._stock?.Invoke();
                var fit = PlaneFit.For(
                    airframe, row.Custom, stock != null ? ModPlanes.Current.StockFitFor(stock, row.Node) : null);
                var ratings = PlaneRatings.For(fit);
                var labels = MultiplayerBoardText.RatingLabels;
                for (int i = 0; i < labels.Count; i++)
                {
                    var (x, y, width) = layout.Box(Section, RatingKeys[i], RatingX, RatingY + (i * RatingPitch), RatingWidth);
                    lines.Add(new BoardLine($"{labels[i]}   {RatingWord(ratings[i])}", x, y, width, BodyFont, BoardInk.Row));
                }

                var (weaponsX, weaponsY, weaponsWidth) = layout.Box(Section, "PS_A_PLANEWEAPONSP", WeaponsX, RatingY, WeaponsWidth);
                lines.Add(new BoardLine(WeaponList(fit), weaponsX, weaponsY, weaponsWidth, BodyFont, BoardInk.Row));
                return lines;
            }
        }

        private UiStrings Strings => _shell.MenuStrings;

        private BoardButton[] Plaques => _seat.Locked ? SelectedPlaques : BrowsingPlaques;

        // The roster row the screen stands for: the highlighted one while the list is open, the
        // selected one once it is closed.
        private MenuAircraft? Current
        {
            get
            {
                var roster = _shell.WalkRoster;
                int at = List.Open ? List.Highlight : List.Selected;
                return at >= 0 && at < roster.Count ? roster[at] : null;
            }
        }

        public BoardButtonRef Button(int row)
        {
            var plaques = Plaques;
            return row >= 1 && row <= plaques.Length ? new BoardButtonRef(plaques[row - 1]) : BoardButtonRef.None;
        }

        public CampaignCombo? Combo(int row) => row == 0 ? List : null;

        public HangarArt? RowArt(int row) => null;

        public bool Focusable(int row) => true;

        public string RowText(int row) => Button(row).Button switch
        {
            BoardButton.ChangeAmmo => Lines.Text("lobby.weapon_loadout"),
            BoardButton.AcceptSelections => Lines.Text("lobby.accept_selections"),
            BoardButton.CancelSelections => Lines.Text("lobby.cancel_selections"),
            _ => List.Text,
        };

        public string Detail(int row) => string.Empty;

        public int DetailRow(BoardDetailPane pane, int row) => pane == BoardDetailPane.Upper ? row : -1;

        public bool Step(int row, int dir) => false;

        public bool Accept(int row) => false;

        public bool Secondary(int row) => false;

        public bool Back() => false;

        private string Status(int player)
        {
            string device = _seat.Source.DeviceLabel;
            return _seat.Locked
                ? Lines.Format("lobby.seat_confirm", player, device)
                : Lines.Format("lobby.seat_choose", player, device);
        }

        // Every seat but the one picking, with what it stands at: the aircraft it has taken, READY
        // once confirmed, waiting until its own turn comes. The walk's order, on the screen.
        private string Others()
        {
            var seats = _shell._setup.Seats;
            var roster = _shell.WalkRoster;
            var parts = new List<string>();
            for (int i = 0; i < seats.Count; i++)
            {
                if (ReferenceEquals(seats[i], _seat))
                {
                    continue;
                }

                string name = seats[i].Cursor < roster.Count ? roster[seats[i].Cursor].Name : string.Empty;
                string standing = seats[i].Confirmed ? Lines.Format("lobby.seat_ready", name) : seats[i].Locked ? name : Lines.Text("lobby.seat_waiting");
                parts.Add($"P{i + 1}  {standing}");
            }

            return string.Join("     ", parts);
        }

        private string RatingWord(int stars)
        {
            int at = Math.Clamp(stars, 0, RatingWords.Length - 1);
            return Strings.Text(501 + at, RatingWords[at]);
        }

        // The gun and hardpoint column in the plane-selection screen's own form, "(2) .50-cal."
        // rows then the hardpoint count.
        private string WeaponList(PlaneFit fit)
        {
            var lines = new List<string>();
            foreach (int calibre in Calibres)
            {
                if (fit.Barrels.TryGetValue(calibre, out int barrels))
                {
                    int idx = Math.Clamp((calibre - 30) / 10, 0, 4);
                    lines.Add($"({barrels}) {Strings.Text(3320 + idx, $" .{30 + (idx * 10)}-cal.").Trim()}");
                }
            }

            if (fit.Hardpoints > 0)
            {
                lines.Add($"({fit.Hardpoints}) {Strings.Text(1008, "Hardpoints")}");
            }

            return string.Join("\n", lines);
        }
    }
}
