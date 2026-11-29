using System;
using System.Collections.Generic;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's sortie boards and debrief, drawn by the campaign's shared board component rather than on the
/// scrapbook. FLY opens the briefing, flight check and ammo boards over a <see cref="CareerSortieDraft"/>, whose
/// last FLY MISSION leaves with the sortie's order. A flown sortie's debrief comes back here, its CONTINUE
/// landing on the salvage page or the bridge. <see cref="OriginalCareerScreen"/> routes to it while a board shows.
/// </summary>
internal sealed class CareerSortieHost
{
    private readonly OriginalCareerScreen _router;
    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly CampaignLayout _layout;
    private readonly Func<IReadOnlyList<int>> _captainPads;

    // The sortie FLY opened and its three boards, null outside them.
    private CareerSortieDraft? _sortie;
    private CareerBriefingPage? _briefing;
    private CareerFlightCheckPage? _check;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    /// <summary>The sortie boards of <paramref name="router"/>'s over <paramref name="career"/>, laid out by
    /// <paramref name="layout"/>. A sortie's captain flies on <paramref name="captainPads"/>.</summary>
    public CareerSortieHost(OriginalCareerScreen router, CareerFeature career, IOriginalScreenHost host, CampaignLayout layout, Func<IReadOnlyList<int>> captainPads)
    {
        _router = router ?? throw new ArgumentNullException(nameof(router));
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _captainPads = captainPads ?? throw new ArgumentNullException(nameof(captainPads));
    }

    /// <summary>The sortie being readied, null outside its three boards.</summary>
    public CareerSortieDraft? Sortie => _sortie;

    /// <summary>The ammo board's content over the sortie, which the logbook's armourer's chit edits (C35); null outside it.</summary>
    public CareerAmmoPage? Ammo => _ammo;

    /// <summary>The flown sortie's debrief, null once it is left; the logbook's debrief draws it (C36).</summary>
    public CareerDebriefPage? Debrief => _debrief;

    /// <summary>The sortie board showing, or null on the scrapbook screens.</summary>
    public ICampaignPage? Page => _host.Screen switch
    {
        OriginalScreen.CareerBriefing => _briefing,
        OriginalScreen.CareerFlightCheck => _check,
        OriginalScreen.CareerAmmo => _ammo,
        OriginalScreen.CareerDebrief => _debrief,
        _ => null,
    };

    /// <summary>The open drop-down on the ammo board, or null.</summary>
    public CampaignCombo? OpenCombo =>
        Page is { } page && !_host.DialogOpen && _host.FocusedRow is >= 0 and var focus && focus < page.RowCount
            && page.Combo(focus) is { Open: true } combo ? combo : null;

    /// <summary>The showing board's rows, a row the screen refuses greyed.</summary>
    public void BuildRows(ICampaignPage page, List<OriginalRow> rows) =>
        OriginalWidgets.PageRows(page, OpenCombo, row => page.Focusable(row) && RowLive(page, row), _layout, _host.Measure, rows);

    /// <summary>A sideways step on the showing board's focused drop-down; false when it is not one.</summary>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        if (Page is not { } page || _host.DialogOpen || focus < 0 || focus >= rows.Count || rows[focus].Kind != OriginalRowKind.Dropdown)
        {
            return false;
        }

        page.Step(focus, direction);
        return true;
    }

    /// <summary>A press on a sortie board: a field's list or a button, by the row's key.</summary>
    public MenuExit? Activate(ICampaignPage page, OriginalRow row)
    {
        int focus = _host.FocusedRow;
        if (OriginalWidgets.Entry(row.Key) != null)
        {
            OriginalWidgets.Highlight(OpenCombo, row.Key);
            page.Accept(focus);
            return null;
        }

        var rows = new List<OriginalRow>();
        BuildRows(page, rows);
        int index = rows.FindIndex(r => r.Key == row.Key);
        if (index < 0 || index >= page.RowCount || !RowLive(page, index))
        {
            return null;
        }

        var reference = page.Button(index);
        switch (reference.Button)
        {
            case BoardButton.None:
                page.Accept(index);
                break;
            case BoardButton.ReturnToCabin:
            case BoardButton.ReturnToBriefing:
                _host.Open(reference.Button == BoardButton.ReturnToCabin ? OriginalScreen.CareerContracts : OriginalScreen.CareerBriefing);
                break;
            case BoardButton.GoToFlightCheck:
            case BoardButton.CancelLoadout:
                _ammo!.Discard();
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case BoardButton.AcceptLoadout:
                _ammo!.Commit();
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case BoardButton.ChangeAmmo:
                OpenAmmo(reference.Slot);
                break;
            case BoardButton.ChangePlane:
                _router.OpenPicker(reference.Slot);
                break;
            case BoardButton.FlyMission:
                return Launch();
            case BoardButton.Continue:
                LeaveDebrief();
                break;
            case BoardButton.QueueAllRepairs:
                _career.QueueAllRepairs();
                break;
        }

        return null;
    }

    /// <summary>Back on the showing board: a step back through the boards, or the debrief's way on.</summary>
    public void Back()
    {
        switch (_host.Screen)
        {
            case OriginalScreen.CareerBriefing:
                _host.Open(OriginalScreen.CareerContracts);
                break;
            case OriginalScreen.CareerFlightCheck:
                if (!_check!.Back())
                {
                    _host.Open(OriginalScreen.CareerBriefing);
                }

                break;
            case OriginalScreen.CareerAmmo:
                if (!_ammo!.Back())
                {
                    _ammo.Discard();
                    _host.Open(OriginalScreen.CareerFlightCheck);
                }

                break;
            case OriginalScreen.CareerDebrief:
                LeaveDebrief();
                break;
        }
    }

    /// <summary>A sortie board as the campaign's shared board component draws it, a row the screen refuses
    /// drawn on its strip's disabled frame.</summary>
    public void Compose(ICampaignPage page, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        int pageFocus = _host.DialogOpen ? _host.FocusBeforeDialog : focus;
        bool pressed = !_host.DialogOpen && _host.PressedRow >= 0 && _host.PressedRow == focus;
        string detail = pageFocus >= 0 && pageFocus < page.RowCount ? page.Detail(pageFocus) : string.Empty;
        var board = CampaignBoards.For(page, pageFocus, pressed, detail, null, _layout);
        layers.Backdrop.AddRange(board.Backdrop);
        layers.Fills.AddRange(board.Fills);
        layers.Pictures.AddRange(board.Pictures);
        layers.Strokes.AddRange(board.Strokes);
        foreach (var plaque in board.Plaques)
        {
            bool live = plaque.Row < rows.Count && rows[plaque.Row].Enabled;
            layers.Plaques.Add(live ? plaque : plaque with { Frame = 0 });
        }

        layers.Notes.AddRange(board.Notes);
        layers.Overlays.AddRange(board.Overlays);
        layers.Lines.AddRange(board.Lines);
    }

    /// <summary>Opens the sortie's three boards over a fresh draft, on the briefing.</summary>
    public void Open(CareerSortieDraft draft)
    {
        _sortie = draft;
        _briefing = new CareerBriefingPage(draft, _layout);
        _check = new CareerFlightCheckPage(draft, _layout);
        _ammo = new CareerAmmoPage(draft, _layout);
        _host.Open(OriginalScreen.CareerBriefing);
    }

    /// <summary>Opens the debrief of a flown sortie whose result the open career already holds.
    /// False, opening nothing, when no career is open.</summary>
    public bool ShowDebrief(CareerDebriefReturn debrief)
    {
        ArgumentNullException.ThrowIfNull(debrief);
        if (_career.Current is not { } state)
        {
            return false;
        }

        _debrief = new CareerDebriefPage(state, debrief.Contract, debrief.Ending, debrief.Outcome, _layout, line => CareerWords.RoundsName(_career, line), _career.RocketLabel)
        {
            Names = _career.Names,
        };
        _host.Open(OriginalScreen.CareerDebrief);
        return true;
    }

    /// <summary>Opens the ammo board for seat <paramref name="seat"/> over a fresh working copy, CHANGE AMMO's door.</summary>
    public void OpenAmmo(int seat)
    {
        _sortie!.AmmoSeat = seat;
        _ammo!.Discard();
        _host.Open(OriginalScreen.CareerAmmo);
    }

    /// <summary>The debrief's way on: the salvage page while a pool waits, else the bridge.</summary>
    public void LeaveDebrief()
    {
        _debrief = null;
        _router.OpenBridgeOrSalvage();
    }

    /// <summary>The sortie's launch, FLY MISSION's and the logbook's LAUNCH: null while the picks make no order. The
    /// captain's seat flies its gang plane's build; the order carries every seat's loads.</summary>
    internal CareerSortieExit? Launch()
    {
        if (_sortie?.Order(out _) is not { } order)
        {
            return null;
        }

        var captain = _sortie.State.Planes[order.Seats[0].Plane].FlownBuild();
        var seat = new MenuSeatChoice(StockAirframes.Node(captain.Airframe), _captainPads(), order.Seats[0].Fit(), captain);
        return new CareerSortieExit(order.Contract, order.Wingmen, new[] { seat }, order);
    }

    // A sortie board's row, live unless it is FLY MISSION and the picks make no order. The debrief's
    // QUEUE ALL is live while a plane can join the mechanic's queue, never once the career is over.
    private bool RowLive(ICampaignPage page, int row) => page.Button(row).Button switch
    {
        BoardButton.FlyMission => _sortie?.Order(out _) != null,
        BoardButton.QueueAllRepairs => _career.Current is { Finished: false } state && CareerHangarContent.CanQueueAll(state),
        _ => true,
    };
}
