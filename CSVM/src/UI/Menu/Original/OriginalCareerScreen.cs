using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's screens, remake-only and drawn on the open scrapbook as the join board is. This is their
/// router: each scrapbook screen is a <see cref="CareerScrapbookPage"/>, and the sortie boards and the
/// debrief are <see cref="CareerSortieHost"/>'s. The router keeps only what they share: the career, the
/// chrome, the cash and day tag, and the doors between pages. The <see cref="CareerFeature"/> saves after
/// each change.
/// </summary>
public sealed class OriginalCareerScreen : IOriginalScreenModule
{
    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly CareerChrome _chrome;
    private readonly CareerSortieHost _sorties;
    private readonly CareerPoseAid _aid;

    // The pages, each answering for its screen, and those the router opens by name.
    private readonly CareerScrapbookPage[] _pages;
    private readonly CareerRosterPage _roster;
    private readonly CareerBridgePage _bridge;
    private readonly CareerMapPage _map;
    private readonly CareerPortPage _port;
    private readonly CareerCrewPage _crew;
    private readonly CareerPlanePickPage _pick;

    /// <summary>The career screens over <paramref name="career"/>, drawn with
    /// <paramref name="layout"/>'s paper plaque strip, calling back into <paramref name="host"/>.
    /// A sortie's captain flies on <paramref name="captainPads"/>, none by default. The hangar page's
    /// REFIT opens the plane's hangar through <paramref name="refit"/>; null builds no REFIT.</summary>
    public OriginalCareerScreen(
        CareerFeature career, MenuLayout layout, IOriginalScreenHost host, Func<IReadOnlyList<int>>? captainPads = null, Action<int>? refit = null)
    {
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ArgumentNullException.ThrowIfNull(layout);
        var plaqueRow = layout.Screen("FlightCheck")?.Widget("FC_B_CHANGEPLANE");
        _chrome = new CareerChrome(host, plaqueRow is { Art.Count: > 0 }
            ? new BoardArt(BoardArtLibrary.Ui, plaqueRow.Art[0], plaqueRow.Frames)
            : null);
        _sorties = new CareerSortieHost(this, career, host, CampaignLayout.Over(layout), captainPads ?? (() => Array.Empty<int>()));
        var contracts = Contracts = new CareerContractsPage(this, career, _chrome);
        var hangar = Hangar = new CareerHangarPage(this, career, _chrome, refit);
        var reputation = new CareerReputationPage(this, career, _chrome);
        _pages = new CareerScrapbookPage[]
        {
            _roster = new CareerRosterPage(this, career, _chrome),
            _bridge = new CareerBridgePage(this, career, _chrome),
            _map = new CareerMapPage(this, career, _chrome),
            contracts,
            hangar,
            _port = new CareerPortPage(this, career, _chrome),
            _crew = new CareerCrewPage(this, career, _chrome),
            reputation,
            new CareerLedgerPage(this, career, _chrome, reputation),
            new CareerSalvagePage(this, career, _chrome),
            _pick = new CareerPlanePickPage(this, career, _chrome),
        };
        _aid = new CareerPoseAid(this, career, host, _roster, contracts, hangar, _port, _crew, reputation, _map, _sorties);
    }

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft => _roster.Draft;

    /// <summary>The campaign board a sortie screen wears, which picks its palette; null elsewhere.</summary>
    public CampaignScreen? Board => _sorties.Page?.Screen;

    /// <summary>The sortie being readied, null outside its three boards.</summary>
    public CareerSortieDraft? Sortie => _sorties.Sortie;

    /// <summary>The flown sortie's debrief, null once it is left.</summary>
    internal CareerDebriefPage? Debrief => _sorties.Debrief;

    /// <summary>The contract board page, whose pick the logbook's Contracts spread draws.</summary>
    internal CareerContractsPage Contracts { get; }

    /// <summary>The hangar page, whose rows the logbook's Hangar spread keeps.</summary>
    internal CareerHangarPage Hangar { get; }

    /// <summary>The bridge page, whose WAIT A DAY and skip the logbook's Timeline presses.</summary>
    internal CareerBridgePage Bridge => _bridge;

    /// <summary>The port page, whose shelf and trade rows the logbook's Market spread keeps and whose zeppelin rows its Zeppelin tab presses.</summary>
    internal CareerPortPage Port => _port;

    /// <summary>Whether seat 0's typed characters feed the name box.</summary>
    internal bool CapturingText =>
        _host.Screen == OriginalScreen.CareerRoster && !_host.DialogOpen && _host.FocusedKey == CareerRosterPage.NameKey;

    /// <summary>The open drop-down on the ammo board, or null.</summary>
    internal CampaignCombo? OpenCombo => _sorties.OpenCombo;

    // The scrapbook page showing, or null on a sortie board.
    private CareerScrapbookPage? Scrapbook => Array.Find(_pages, p => p.Screen == _host.Screen);

    /// <summary>Whether <paramref name="aid"/> is a <c>--menu=career[:page]</c> value, whose career
    /// store must be a scratch one.</summary>
    public static bool IsAid(string? aid) => CareerPoseAid.IsAid(aid);

    /// <summary>Opens the gang roster, the career's door from the main menu.</summary>
    public void Open()
    {
        _career.Close();
        _roster.Draft = string.Empty;
        _host.Open(OriginalScreen.CareerRoster);
    }

    /// <summary>Opens the debrief of a flown sortie whose result the open career already holds.
    /// False, opening nothing, when no career is open.</summary>
    public bool ShowDebrief(CareerDebriefReturn debrief) => _sorties.ShowDebrief(debrief);

    /// <summary>Poses the <c>--menu=career[:page]</c> aid on the launcher's scratch store (<see cref="CareerPoseAid"/>);
    /// false when <paramref name="aid"/> is not a career aid.</summary>
    public bool Pose(string aid) => _aid.Pose(aid);

    /// <inheritdoc/>
    public bool Owns(OriginalScreen screen) => screen is OriginalScreen.CareerRoster or OriginalScreen.CareerBridge
        or OriginalScreen.CareerContracts or OriginalScreen.CareerHangar or OriginalScreen.CareerLedger or OriginalScreen.CareerPort
        or OriginalScreen.CareerBriefing or OriginalScreen.CareerFlightCheck or OriginalScreen.CareerAmmo
        or OriginalScreen.CareerDebrief or OriginalScreen.CareerSalvage or OriginalScreen.CareerCrew or OriginalScreen.CareerPlanePick
        or OriginalScreen.CareerMap or OriginalScreen.CareerReputation;

    /// <inheritdoc/>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_sorties.Page is { } page)
        {
            _sorties.BuildRows(page, rows);
            return;
        }

        Scrapbook?.BuildRows(rows);
    }

    /// <inheritdoc/>
    public void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (OpenCombo is { } combo && CampaignBoards.ComboWindow(combo) is { } open)
        {
            lists.Add(new OriginalList(OriginalWidgets.EntryKeyPrefix + "LIST", open, top => combo.ScrollTo(top)));
        }
        else
        {
            Scrapbook?.Lists(lists);
        }
    }

    /// <inheritdoc/>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return _sorties.StepSideways(rows, focus, direction);
    }

    /// <inheritdoc/>
    public bool CloseDropdown() => OpenCombo is { } combo && combo.Collapse();

    /// <inheritdoc/>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_sorties.Page is { } page)
        {
            return _sorties.Activate(page, row);
        }

        // A press skips the zeppelin's run on the map, raising the trip's event, then does what it does.
        _map.EndVoyage();
        Scrapbook?.Activate(row);
        return null;
    }

    /// <inheritdoc/>
    public bool Back()
    {
        // Back over the zeppelin's run on the map only skips it.
        if (_map.EndVoyage())
        {
            return true;
        }

        if (Scrapbook is { } scrapbook)
        {
            scrapbook.Back();
        }
        else
        {
            _sorties.Back();
        }

        return true;
    }

    /// <inheritdoc/>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        var state = _career.Current;
        if (state != null)
        {
            ComposeStatus(state, _map.StatusDay(state), layers);
        }

        if (_sorties.Page is { } page)
        {
            _sorties.Compose(page, rows, focus, layers);
            return;
        }

        layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, Background), 0f, 0f));
        if (Scrapbook is not { } scrapbook)
        {
            return;
        }

        scrapbook.Compose(rows, focus, layers);
        for (int i = 0; i < rows.Count; i++)
        {
            scrapbook.ComposeRow(rows[i], i == focus && !_host.DialogOpen, i, layers);
        }
    }

    /// <summary>Moves the zeppelin's run on the map on by a frame's <paramref name="seconds"/>, the
    /// presentation's clock. Whether the map repaints: while the run plays, and on the frame it ends.</summary>
    public bool AdvanceVoyage(double seconds) => _map.Advance(seconds);

    /// <summary>Typed characters and Backspace into the name box.</summary>
    internal bool TypeText(MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        return CapturingText && _roster.Type(commands);
    }

    /// <summary>Opens the bridge, raising a pending event's box on arrival.</summary>
    internal void OpenBridge()
    {
        _host.Open(OriginalScreen.CareerBridge);
        _bridge.AskEvent();
    }

    /// <summary>Opens the salvage page while a pool waits, else the bridge.</summary>
    internal void OpenBridgeOrSalvage()
    {
        if (_career.Current is { Spoils.Salvage.Count: > 0 })
        {
            _host.Open(OriginalScreen.CareerSalvage);
        }
        else
        {
            OpenBridge();
        }
    }

    /// <summary>Opens the crew page at the top of its list.</summary>
    internal void OpenCrew() => _crew.Open();

    /// <summary>Opens the port on its first page, no prize asking.</summary>
    internal void OpenPort() => _port.Open();

    /// <summary>Opens the map page with no port picked and no trip to tell of.</summary>
    internal void OpenMap() => _map.Open();

    /// <summary>Raises a pending event's box over the showing page, as the bridge does on arrival.</summary>
    internal void AskEvent() => _bridge.AskEvent();

    /// <summary>Asks before scuttling the saved gang <paramref name="name"/>, as the bridge's SCUTTLE does.</summary>
    internal void AskScuttle(string name) => _bridge.AskScuttle(name);

    /// <summary>Opens the sortie's three boards over a fresh draft, on the briefing.</summary>
    internal void OpenSortie(CareerSortieDraft draft) => _sorties.Open(draft);

    /// <summary>The debrief's way on, its CONTINUE: the salvage while a pool waits, else the bridge.</summary>
    internal void LeaveDebrief() => _sorties.LeaveDebrief();

    /// <summary>Leaves with the open sortie's order, null while its picks make none.</summary>
    internal CareerSortieExit? LaunchSortie() => _sorties.Launch();

    /// <summary>Opens the ammo board for flight check seat <paramref name="seat"/>, CHANGE AMMO's door.</summary>
    internal void OpenAmmo(int seat) => _sorties.OpenAmmo(seat);

    /// <summary>Opens the plane picker for flight check seat <paramref name="seat"/>, CHANGE PLANE's door.</summary>
    internal void OpenPicker(int seat) => _pick.Open(seat);
}
