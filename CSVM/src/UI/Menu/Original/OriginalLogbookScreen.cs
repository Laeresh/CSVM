using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's 16:9 screens, the table with the brass tab rail and the flight log laid over it, which
/// <c>--career-logbook</c> stands ahead of <see cref="OriginalCareerScreen"/>. It takes over the screens
/// whose content its tabs replace (the bridge is the Chart, the port the Market) and adds three. Every door into
/// them then lands here unchanged, a sortie's way back included. The roster is <see cref="CareerRosterShelf"/>; a sortie's
/// briefing is <see cref="CareerSortieBriefing"/>, its flight check <see cref="CareerSortieFlightCheck"/>, its debrief and
/// salvage <see cref="CareerSortieDebrief"/>. The map, the plane picker and the ammo board stay the scrapbook router's. It
/// owns the tab order, the tabs as cursor rows and the steps between them.
/// </summary>
public sealed class OriginalLogbookScreen : IOriginalScreenModule
{
    /// <summary>A tab's row key ahead of its word, as <c>LB_TAB_CHART</c>.</summary>
    public const string TabKeyPrefix = "LB_TAB_";

    /// <summary>The open log's cover row on a spread.</summary>
    public const string LogCoverKey = "LB_LOG";

    /// <summary>The closed log on the chart, which opens the last spread shown.</summary>
    public const string ClosedLogKey = "LB_LOG_CLOSED";

    /// <summary>The ten tabs in rail order: each one's word and the screen it opens.</summary>
    internal static readonly (string Label, OriginalScreen Screen)[] Tabs =
    {
        ("CHART", OriginalScreen.CareerBridge),
        ("CONTRACTS", OriginalScreen.CareerContracts),
        ("HANGAR", OriginalScreen.CareerHangar),
        ("CREW", OriginalScreen.CareerCrew),
        ("MARKET", OriginalScreen.CareerPort),
        ("AIRCRAFT", OriginalScreen.CareerAircraft),
        ("ZEPPELIN", OriginalScreen.CareerZeppelin),
        ("STANDING", OriginalScreen.CareerReputation),
        ("LEDGER", OriginalScreen.CareerLedger),
        ("TIMELINE", OriginalScreen.CareerTimeline),
    };

    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly OriginalCareerScreen _scrapbook;
    private readonly CareerLogbookChrome _chrome;
    private readonly CareerLogbookPage[] _pages;
    private readonly CareerSortiePage[] _sorties;
    private readonly CareerRosterShelf _shelf;

    // The spread the closed log opens: the last one shown, Contracts before any.
    private int _last = 1;

    /// <summary>The logbook over <paramref name="career"/>, calling back into <paramref name="host"/>.
    /// The screens it does not draw yet are <paramref name="scrapbook"/>'s.</summary>
    public OriginalLogbookScreen(CareerFeature career, IOriginalScreenHost host, OriginalCareerScreen scrapbook)
    {
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _scrapbook = scrapbook ?? throw new ArgumentNullException(nameof(scrapbook));
        _chrome = new CareerLogbookChrome(host);
        _pages = Array.ConvertAll(Tabs, t => t.Screen switch
        {
            OriginalScreen.CareerBridge => new CareerChartPage(this, career, _chrome),
            OriginalScreen.CareerContracts => new CareerContractsSpread(this, career, _chrome, scrapbook.Contracts),
            OriginalScreen.CareerHangar => new CareerHangarSpread(this, career, _chrome, scrapbook.Hangar),
            OriginalScreen.CareerCrew => new CareerCrewSpread(this, career, _chrome, scrapbook.Port),
            OriginalScreen.CareerPort => new CareerMarketSpread(this, career, _chrome, scrapbook.Port),
            OriginalScreen.CareerZeppelin => new CareerZeppelinSpread(this, career, _chrome),
            OriginalScreen.CareerAircraft => new CareerAircraftSpread(this, career, _chrome, scrapbook.Port),
            OriginalScreen.CareerReputation => new CareerStandingSpread(this, career, _chrome),
            OriginalScreen.CareerLedger => new CareerLedgerSpread(this, career, _chrome),
            OriginalScreen.CareerTimeline => new CareerTimelineSpread(this, career, _chrome),
            _ => new CareerLogbookPage(this, career, _chrome, t.Screen),
        });
        _sorties = new CareerSortiePage[]
        {
            new CareerSortieBriefing(this, career, _chrome), new CareerSortieFlightCheck(this, career, _chrome), new CareerSortieDebrief(this, career, _chrome),
        };
        _shelf = new CareerRosterShelf(this, career, _chrome, scrapbook);
    }

    /// <summary>The tab showing, its index into the rail, or -1 off the logbook.</summary>
    public int Tab => Array.FindIndex(Tabs, t => t.Screen == _host.Screen);

    /// <summary>The sortie FLY opened, which the scrapbook's sortie host holds.</summary>
    internal Campaign.CareerSortieDraft? Draft => _scrapbook.Sortie;

    /// <summary>The flown sortie's debrief, which the scrapbook's sortie host holds; null once it is left.</summary>
    internal Campaign.CareerDebriefPage? Debrief => _scrapbook.Debrief;

    /// <summary>The ammo board's content over the sortie, the scrapbook's sortie host's, which the armourer's chit edits.</summary>
    internal Campaign.CareerAmmoPage? Ammo => _scrapbook.Ammo;

    /// <summary>Whether seat 0's typed characters feed the refit's name box on the Hangar tab.</summary>
    internal bool CapturingText => Tab == 2 && Hangar.CapturingText;

    private CareerHangarSpread Hangar => (CareerHangarSpread)_pages[2];

    private CareerLogbookPage? Page => Tab is >= 0 and var tab ? _pages[tab] : null;

    private CareerSortiePage? SortiePage => Array.Find(_sorties, s => s.Shows(_host.Screen));

    private CareerRosterShelf? Shelf => _host.Screen == _shelf.Screen ? _shelf : null;

    /// <summary>The row key of tab <paramref name="tab"/>.</summary>
    public static string TabKey(int tab) => TabKeyPrefix + Tabs[tab].Label;

    /// <inheritdoc/>
    public bool Owns(OriginalScreen screen) => Array.Exists(Tabs, t => t.Screen == screen) || screen == _shelf.Screen
        || Array.Exists(_sorties, s => s.Shows(screen));

    /// <summary>Poses <c>--menu=career:chart</c>, the map aid's gang on the chart with Hollywood's tag and TRAVEL;
    /// <c>career:contracts-taken</c>, the bridge aid's taken contract on its spread.
    /// Aid <c>career:hangar-picked</c> picks the hangar aid's fourth plane, <c>-stripped</c> strips its second,
    /// <c>-tickets</c> both Devastators; the <c>refit</c> aids open its refit. The aid <c>career:ledger-payday</c> shows a week with a payday, a fee and a sale. The aids <c>career:flight-check</c>, <c>flight-pilots</c>, <c>flight-planes</c> and <c>flight-chit</c> pose the flight check's clipboard; <c>debrief</c>, <c>debrief-fates</c>, <c>last-debrief</c> and <c>salvage</c> the debrief's. The aids <c>career:crew-*</c> and <c>articles</c> pose the Crew spread; <c>market-buy</c> and <c>market-sell</c> the Market; <c>timeline</c> the Timeline; <c>zeppelin</c>, <c>zeppelin-away</c> the Zeppelin. False for any other aid,
    /// which the scrapbook's pose aid takes.</summary>
    public bool Pose(string aid)
    {
        // Hollywood's six offers with a full radio room and the first picked. The last or the second is focused, so the
        // reveals tag hangs above its offer or below it.
        bool last = aid == CareerPoseAid.Aid + ":contracts-tag-last";
        if ((last || aid == CareerPoseAid.Aid + ":contracts-tag-first") && _scrapbook.Pose(CareerPoseAid.Aid + ":contracts-hollywood"))
        {
            var state = _career.Current!;
            state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
            state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });

            // The last: days pass, at most 120, until the board is full at seven and the seventh reveals something. Its
            // tag then hangs above its offer.
            for (int day = 0; last && day < 120 && (state.Voyage.Board.Offers.Count < 7
                || CareerContractsContent.Revealed(state, state.Voyage.Board.Offers[6], _career.Weather).Count == 0); day++)
            {
                state.Jobs.PendingEvent = null;
                state.AdvanceDays(1);
            }

            (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
            var offers = state.Voyage.Board.Offers;
            _scrapbook.Contracts.Pick(offers[0].Id, Negotiation.None);
            _host.FocusKey(CareerContractsPage.OfferRowPrefix + (last ? offers.Count - 1 : 1).ToString(CultureInfo.InvariantCulture));
            return true;
        }

        // career:roster-shelf fills the roster aid's shelf to eight gangs, and roster-blank opens its blank log on the typed
        // name. On roster-picked Hollywood Hellcats' log lies open with the cursor on OPEN, and on roster-scuttle its
        // SCUTTLE asks. On roster-contract Rusty Gulls take the board's first offer and their log lies open.
        string? roster = aid.StartsWith(CareerPoseAid.Aid + ":roster-", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 8)..] : null;
        if (roster is "shelf" or "blank" or "picked" or "scuttle" or "contract" && _scrapbook.Pose(CareerPoseAid.Aid))
        {
            foreach (string gang in new[] { "Rusty Gulls", "Black Kestrels", "Gulf Raiders", "Hollywood Hellcats", "Salton Sea Dogs", "Red Mesa Flyers" })
            {
                _career.Start(gang);
            }

            if (roster == "contract" && _career.Open("Rusty Gulls"))
            {
                _career.Accept(_career.Current!.Voyage.Board.Offers[0].Id);
            }

            _career.Close();
            static OriginalRow Press(string key) => new(key, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null);
            int picked = _career.Careers.ToList().IndexOf(roster == "contract" ? "Rusty Gulls" : "Hollywood Hellcats");
            if (roster is not "shelf")
            {
                _shelf.Activate(Press(roster == "blank" ? CareerRosterShelf.BlankKey : CareerRosterPage.GangRowPrefix + picked.ToString(CultureInfo.InvariantCulture)));
            }

            if (roster == "scuttle")
            {
                _shelf.Activate(Press(CareerRosterShelf.ScuttleKey));
            }

            return true;
        }

        if (PoseFlightCheck(aid) || PoseDebrief(aid))
        {
            return true;
        }

        // The reputation aid with two pilots defected to the last rival, so the rivals run past their page, scrolled to it.
        if (aid == CareerPoseAid.Aid + ":standing-rivals" && _scrapbook.Pose(CareerPoseAid.Aid + ":reputation"))
        {
            var state = _career.Current!;
            string gang = CareerReputationContent.Gauged(state).Last(f => state.Rivals.Of(f) != null);
            for (int n = 0; n < 2; n++)
            {
                state.Rivals.Join(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.StartingSkill, state.Tunes), gang, state.Planes[0].Build.Airframe);
            }

            ((CareerStandingSpread)_pages[7]).Reveal(gang);
            _host.FocusKey(CareerReputationPage.StandingRowPrefix + CareerReputationContent.Gauged(state).IndexOf(gang).ToString(CultureInfo.InvariantCulture));
            return true;
        }

        // The ledger aid with a fee that pays three more paydays in full, then a sale. The week has money in and out, and the
        // entries scroll. One advance: a payday's pending event would stop a second.
        if (aid == CareerPoseAid.Aid + ":ledger-payday" && _scrapbook.Pose(CareerPoseAid.Aid + ":ledger"))
        {
            var state = _career.Current!;
            state.Ledger.Earn(state.Day, LedgerCategory.ContractFee, 6700, "aid");
            state.AdvanceDays(3 * CareerTunes.DaysPerWeek);
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, 1240, "aid");
            return true;
        }

        // The hangar aid's two queued repairs, a contract taken and raiders closing in. The captain and two pilots are hurt
        // and the radio room is in the yard, so facts fall across both weeks and one later.
        if (aid == CareerPoseAid.Aid + ":timeline" && _scrapbook.Pose(CareerPoseAid.Aid + ":hangar"))
        {
            var state = _career.Current!;
            state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
            state.Jobs.PendingDefence = state.Voyage.Moored;
            (state.Hands.Captain.Injury, state.Hands.Captain.InjuryDaysLeft) = (InjuryState.Wounded, 4);
            foreach (var (pilot, days) in state.Hands.Crew.Where(c => c.IsPilot).Zip(new[] { 9, 20 }))
            {
                (pilot.Injury, pilot.InjuryDaysLeft) = (InjuryState.BadlyHurt, days);
            }

            state.Zeppelin.Work = new YardWork(ZeppelinModule.RadioRoom, 11);
            OpenTab(Tabs.Length - 1);
            return true;
        }

        if (aid == CareerPoseAid.Aid + ":contracts-taken" && _scrapbook.Pose(CareerPoseAid.Aid + ":bridge"))
        {
            OpenTab(1);
            return true;
        }

        // The hangar aid's fourth plane picked (its engine damaged, its repair past the cash), or its second stripped.
        // The tickets aid strips the first too, so its repair and refit share a ticket, and picks it.
        bool stripped = aid == CareerPoseAid.Aid + ":hangar-stripped", tickets = aid == CareerPoseAid.Aid + ":hangar-tickets";
        if ((stripped || tickets || aid == CareerPoseAid.Aid + ":hangar-picked") && _scrapbook.Pose(CareerPoseAid.Aid + ":hangar"))
        {
            _pages[2].Activate(new OriginalRow(CareerHangarSpread.PlaneRowPrefix + (stripped ? "1" : tickets ? "0" : "3"), string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            if (stripped || tickets)
            {
                _career.StripPlane(1);
            }

            if (tickets)
            {
                _career.StripPlane(0);
            }

            return true;
        }

        if (PoseCrew(aid) || PoseMarket(aid) || PoseAircraft(aid))
        {
            return true;
        }

        if (PoseRefit(aid))
        {
            return true;
        }

        // The scrapbook's zeppelin aid on the Zeppelin tab, the cells picked: a shipyard, the deck at its top, the gun deck
        // too dear. Away is the start port, no shipyard, the cells wrecked and a prize waiting.
        bool away = aid == CareerPoseAid.Aid + ":zeppelin-away";
        if ((away || aid == CareerPoseAid.Aid + ":zeppelin") && _scrapbook.Pose(CareerPoseAid.Aid + (away ? ":bridge" : ":zeppelin")))
        {
            var state = _career.Current!;
            if (away)
            {
                state.Zeppelin.WreckGasCells();
                state.Spoils.RestorePrizes(Array.Empty<KeyValuePair<GoodsKind, int>>(), Array.Empty<PlaneInstance>(),
                    new[] { new ZeppelinPrize("multiplayer1zep", 3 * state.Tunes.ZeppelinPrizePerThreat) });
            }

            OpenTab(6);
            string cells = CareerZeppelinSpread.ModuleRowPrefix + ((int)ZeppelinModule.GasCells).ToString(CultureInfo.InvariantCulture);
            _pages[6].Activate(new OriginalRow(cells, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            _host.FocusKey(cells);
            return true;
        }

        bool hunted = aid == CareerPoseAid.Aid + ":chart-hunted";
        if ((aid != CareerPoseAid.Aid + ":chart" && !hunted) || !_scrapbook.Pose(CareerPoseAid.Aid + ":map"))
        {
            return false;
        }

        // The hunt on: heat past the closed line over the Northwest, so COMING EVENTS names the hunted region.
        if (hunted)
        {
            (_career.Current!.Notoriety.Heat, _career.Current.Notoriety.HeatRegion) = (80, CareerRegion.Northwest);
        }

        OpenTab(0);
        string pin = CareerMapPage.PortRowPrefix + CareerPorts.All.ToList().FindIndex(p => p.Id == "hollywood").ToString(CultureInfo.InvariantCulture);
        _pages[0].Activate(new OriginalRow(pin, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
        _host.FocusKey(CareerMapPage.TravelKey);
        return true;
    }

    /// <summary>Steps one tab along the rail, <paramref name="direction"/> -1 or 1, wrapping round at
    /// either end; on a sortie, one of its steps (<see cref="CareerSortiePage.Step"/>). False off the logbook or for
    /// no direction.</summary>
    public bool StepTab(int direction)
    {
        if (SortiePage is { } sortie)
        {
            return sortie.Step(direction);
        }

        int tab = Tab;
        if (tab < 0 || direction == 0)
        {
            return false;
        }

        OpenTab((tab + Math.Sign(direction) + Tabs.Length) % Tabs.Length);
        return true;
    }

    /// <inheritdoc/>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        SortiePage?.BuildRows(rows);
        Shelf?.BuildRows(rows);
        if (Page is not { } page)
        {
            return;
        }

        _last = Tab > 0 ? Tab : _last;
        for (int i = 0; i < Tabs.Length; i++)
        {
            rows.Add(CareerLogbookChrome.TabRow(TabKey(i), Tabs[i].Label, i));
        }

        if (page.Spread)
        {
            rows.Add(CareerLogbookChrome.LogCover(LogCoverKey));
        }

        page.BuildRows(rows);
    }

    /// <inheritdoc/>
    public void Lists(List<OriginalList> lists)
    {
        Page?.Lists(lists);
        SortiePage?.Lists(lists);
    }

    /// <summary>A sideways step on a sortie step's focused row, such as the armourer's chit stepping a mount's load.</summary>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction) => SortiePage?.StepSideways(rows, focus, direction) ?? false;

    /// <summary>A click on no row puts the roster's open log back, or goes to the page showing, whose sheet it may close (<see cref="CareerLogbookPage.ClickOff"/>).</summary>
    public bool CloseDropdown() => Shelf?.Back() ?? Page?.ClickOff() ?? false;

    /// <inheritdoc/>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (SortiePage is { } sortie)
        {
            return sortie.Activate(row);
        }

        int tab = Array.FindIndex(Tabs, t => TabKeyPrefix + t.Label == row.Key);
        if (tab >= 0)
        {
            OpenTab(tab);
        }
        else
        {
            (Page ?? Shelf)?.Activate(row);
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Back()
    {
        if ((Page?.Back() ?? false) || (SortiePage?.Back() ?? false) || (Shelf?.Back() ?? false))
        {
            return true;
        }

        // A spread closes onto the chart; the chart leaves the career, as the bridge's Back does.
        if (Tab > 0)
        {
            OpenTab(0);
        }
        else
        {
            _career.Close();
            _host.Open(OriginalScreen.TopLevel);
        }

        return true;
    }

    /// <inheritdoc/>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        layers.AuthoredWidth = BoardFit.WideWidth;
        if (Shelf is { } shelf)
        {
            // The roster stands on the bare table, no rail over it.
            layers.Backdrop.Add(CareerLogbookChrome.Picture("table", 0f, 0f, BoardFit.WideWidth, BoardFit.AuthoredHeight));
            shelf.Compose(rows, focus, layers);
            return;
        }

        CareerLogbookChrome.ComposeTable(_career.Current, layers);
        SortiePage?.Compose(rows, focus, layers);
        if (Page is not { } page)
        {
            return;
        }

        int tab = Tab;
        var log = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        page.ComposeTable(layers);
        if (page.Spread)
        {
            // The open log is laid on its own, so a page's fills (a picked row's wash) draw over its paper.
            var paper = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            CareerLogbookChrome.ComposeLog(paper);
            layers.AddPage(paper, 0f);
        }

        page.Compose(rows, focus, log);
        for (int i = 0; i < rows.Count; i++)
        {
            bool focused = i == focus && !_host.DialogOpen;
            if (i < Tabs.Length)
            {
                _chrome.ComposeTab(rows[i], i == tab, focused, layers);
            }
            else if (!rows[i].Covers)
            {
                page.ComposeRow(rows[i], focused, i, log);
            }
        }

        layers.AddPage(log, 0f);
    }

    /// <summary>Opens the sortie's briefing over a fresh draft, which the scrapbook's sortie host keeps. Its other boards
    /// stay the scrapbook router's 4:3 boards, and their way back reaches the logbook through the screens it owns.</summary>
    internal void OpenSortie(Campaign.CareerSortieDraft draft) => _scrapbook.OpenSortie(draft);

    /// <summary>Leaves with the sortie's order, as the flight check's FLY MISSION does; null while the picks make none.</summary>
    internal MenuExit? Launch() => _scrapbook.LaunchSortie();

    /// <summary>The debrief's way on, as its board's CONTINUE: the salvage while a pool waits, else the Chart.</summary>
    internal void LeaveDebrief() => _scrapbook.LeaveDebrief();

    /// <summary>Raises a pending event's box, as the bridge does on arrival.</summary>
    internal void AskEvent() => _scrapbook.AskEvent();

    /// <summary>A press on a row a page keeps from its scrapbook twin with its key, such as WAIT A DAY or ACCEPT.
    /// The scrapbook page of the screen showing does it: the bridge for the Timeline, the port for the Zeppelin and
    /// Aircraft, which have no twin. The Crew tab's brig rows are the sale page's, so the port does those. One set of
    /// actions serves both drawings until D41 moves them.</summary>
    internal void ScrapbookAction(OriginalRow row)
    {
        if (_host.Screen == OriginalScreen.CareerTimeline)
        {
            _scrapbook.Bridge.Activate(row);
        }
        else if (_host.Screen is OriginalScreen.CareerZeppelin or OriginalScreen.CareerAircraft
            || OriginalWidgets.Indexed(row.Key, CareerPortPage.TradeRowPrefix) is not null)
        {
            _scrapbook.Port.Activate(row);
        }
        else
        {
            _scrapbook.Activate(row);
        }
    }

    /// <summary>Opens the Hangar tab with a refit of plane <paramref name="plane"/> on the table.</summary>
    internal void ShowBlueprint(int plane)
    {
        OpenTab(2);
        Hangar.ShowBlueprint(plane);
    }

    /// <summary>Typed characters and Backspace into the refit's name box.</summary>
    internal bool TypeText(MenuCommands commands, List<string> cues) => CapturingText && Hangar.Refit!.Type(commands, cues);

    /// <summary>Opens the last spread shown, the closed log's door.</summary>
    internal void OpenLast() => OpenTab(_last);

    /// <summary>Opens tab <paramref name="tab"/> with the cursor on its plate. The chart raises a pending
    /// event's box, as arriving at the bridge does.</summary>
    internal void OpenTab(int tab)
    {
        // Leaving the Hangar tab takes a refit off the table, unbooked, as its Back would.
        if (Tab == 2 && tab != 2)
        {
            Hangar.LeaveRefit();
        }

        _host.Open(Tabs[tab].Screen);
        _host.FocusKey(TabKey(tab));
        if (tab == 0)
        {
            AskEvent();
        }
    }

    // The refit's poses over the hangar aid. Refit-blueprint and -N open its first or Nth plane's work order. Refit takes the
    // first plane's third gun off and arms its nose a press more, so the work order shows changes. Refit-parts lifts its
    // first gun slot's parts, refit-armour the presses and refit-paint the paint.
    private bool PoseRefit(string aid)
    {
        const string blueprint = CareerPoseAid.Aid + ":refit-blueprint";
        int plane = 0;
        string? sheet = aid.StartsWith(blueprint, StringComparison.Ordinal)
            && int.TryParse(aid.Length > blueprint.Length ? aid[(blueprint.Length + 1)..] : "0", NumberStyles.None, CultureInfo.InvariantCulture, out plane) ? string.Empty
            : aid is CareerPoseAid.Aid + ":refit" or CareerPoseAid.Aid + ":refit-parts" or CareerPoseAid.Aid + ":refit-armour" or CareerPoseAid.Aid + ":refit-paint"
                ? aid[(CareerPoseAid.Aid.Length + 1)..] : null;
        if (sheet == null || !_scrapbook.Pose(CareerPoseAid.Aid + ":hangar"))
        {
            return false;
        }

        ShowBlueprint(plane);
        static OriginalRow Press(string key) => new(key, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null);
        if (sheet == "refit")
        {
            Hangar.Activate(Press(CareerRefitPage.SlotKey(3)));
            Hangar.Activate(Press(CareerRefitPage.PickKeyPrefix + "1"));
            Hangar.Activate(Press(CareerRefitPage.SlotKey(CareerRefitBlueprint.ArmourSlot)));
            Hangar.Activate(Press(CareerRefitPage.StepKey(0, more: true)));
            Hangar.Activate(Press(CareerRefitPage.BackKey));
        }

        string? lift = sheet switch
        {
            "refit-parts" => CareerRefitPage.SlotKey(1),
            "refit-armour" => CareerRefitPage.SlotKey(CareerRefitBlueprint.ArmourSlot),
            "refit-paint" => CareerRefitPage.SlotKey(CareerRefitBlueprint.PaintSlot),
            _ => null,
        };
        if (lift != null)
        {
            Hangar.Activate(Press(lift));
        }

        return true;
    }

    // The Crew spread's poses over the scrapbook's crew aids. Crew-picked picks the starting pilot and crew-scrolled the last
    // member. Crew-hire spends the cash below the dearest fee and focuses the first live HIRE. Articles opens CHANGE.
    // Crew-brig picks the scrapbook brig aid's last captive, the rival ace.
    private bool PoseCrew(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("crew-picked" or "crew-hire" or "crew-scrolled" or "articles" or "crew-brig")
            || !_scrapbook.Pose(CareerPoseAid.Aid + (page == "crew-hire" || page == "crew-picked" ? ":crew" : page == "crew-brig" ? ":brig" : ":" + page)))
        {
            return false;
        }

        var state = _career.Current!;
        var crew = (CareerCrewSpread)_pages[3];
        if (page == "crew-brig")
        {
            OpenTab(3);
            string captive = CareerCrewSpread.CaptiveRowPrefix + (state.Spoils.Captives.Count - 1).ToString(CultureInfo.InvariantCulture);
            crew.Activate(new OriginalRow(captive, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            _host.FocusKey(captive);
            return true;
        }

        // Seven fill the list's window, so two more pilots in quarters raised to hold them make it scroll.
        for (int n = 4; page == "crew-scrolled" && n <= 5; n++)
        {
            state.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, Zeppelin.MaxLevel);
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.StartingSkill, state.Tunes));
        }

        int? pick = page switch
        {
            "crew-picked" => state.Hands.Crew.ToList().FindIndex(c => c.IsPilot),
            "crew-scrolled" => state.Hands.Crew.Count - 1,
            _ => null,
        };
        string key = pick is { } at ? CareerCrewSpread.MemberRowPrefix + at.ToString(CultureInfo.InvariantCulture) : page == "articles" ? CareerCrewSpread.ChangeKey : string.Empty;
        if (key.Length > 0)
        {
            crew.Activate(new OriginalRow(key, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
        }

        if (page == "crew-hire")
        {
            var fees = state.Voyage.Recruits.Candidates.Select(state.Hands.HireFee).ToList();
            state.Ledger.TrySpend(state.Day, LedgerCategory.Market, Math.Max(0, state.Ledger.Cash - fees.DefaultIfEmpty(0).Max() + 1));
            int live = fees.FindIndex(state.Ledger.CanAfford);
            _host.FocusKey(CareerCrewPage.HireRowPrefix + Math.Max(0, live).ToString(CultureInfo.InvariantCulture));
        }

        return true;
    }

    // The flight check's poses over the scrapbook's flight check aid, every seat filled. Flight-pilots enlists pilots past
    // a sheet, one of them hurt, and lifts wingman 1's pilot list. Flight-planes sends the last plane to the shop before the
    // sortie opens again, and lifts wingman 1's plane list. Flight-chit lifts the captain's armourer's chit, the hold
    // holding one full load of magnesium for its first gun and a rocket short of a rack.
    private bool PoseFlightCheck(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("flight-check" or "flight-pilots" or "flight-planes" or "flight-chit") || !_scrapbook.Pose(CareerPoseAid.Aid + ":flightcheck"))
        {
            return false;
        }

        var state = _career.Current!;
        if (page == "flight-pilots")
        {
            state.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, Zeppelin.MaxLevel);
            var hurt = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", 10), state.Tunes.StartingSkill, state.Tunes));
            (hurt.Injury, hurt.InjuryDaysLeft) = (InjuryState.Wounded, 6);
            for (int n = 11; n < 18; n++)
            {
                state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.StartingSkill, state.Tunes));
            }
        }

        if (page == "flight-planes")
        {
            int last = state.Planes.Count - 1;
            state.Planes[last].DamagedParts = PlaneParts.Engine;
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, state.Workshop.ShopQuote(last).Cost, "aid");
            _career.QueueRepair(last);
            OpenSortie(Campaign.CareerSortieDraft.Open(_career, _host.Data));
        }

        if (page == "flight-chit" && Draft is { } draft)
        {
            var build = state.Planes[draft.Picks[0].Plane].Build;
            if (Enumerable.Range(0, CSVM.Flight.Hangar.CustomPlaneDef.GunSlots).FirstOrDefault(g => build.Guns[g].Calibre != null) is var gun && build.Guns[gun].Calibre is { } calibre)
            {
                state.Hold.AddRounds(new AmmoLine(calibre, AmmoKind.Magnesium), draft.FullLoad(0, gun, AmmoKind.Magnesium));
            }

            state.Hold.AddRockets(state.Tunes.RocketPrices.Keys.First(k => k != CSVM.Flight.Weapons.Loadout.StockOrdnance), 1);
        }

        _host.Open(OriginalScreen.CareerFlightCheck);
        string? lift = page switch
        {
            "flight-pilots" => CareerSortieFlightCheck.PilotKeyPrefix + "1",
            "flight-planes" => CareerSortieFlightCheck.PlaneKey(1),
            "flight-chit" => CareerSortieFlightCheck.LoadKey(0),
            _ => null,
        };
        if (lift != null)
        {
            _sorties[1].Activate(new OriginalRow(lift, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
        }
        else
        {
            _host.FocusKey(CareerSortiePage.StepKey(2));
        }

        return true;
    }

    // The debrief's poses over the scrapbook's debrief, debrief-fates and last-debrief aids, on the flown contract's chart.
    // Salvage is the debrief aid on its salvage sheet. The aid's wrecks fell round the sortie's pins, and an ambush came in
    // beyond the first, away from the start.
    private bool PoseDebrief(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("debrief" or "debrief-fates" or "last-debrief" or "salvage")
            || !_scrapbook.Pose(CareerPoseAid.Aid + ":" + (page == "salvage" ? "debrief" : page)))
        {
            return false;
        }

        if (Debrief is not { } debrief)
        {
            return true;
        }

        var draft = Campaign.CareerSortieDraft.Open(_career, _host.Data, flown: debrief.Contract);
        _scrapbook.OpenSortie(draft);
        if (draft.Mission is { } mission)
        {
            var pins = mission.Objectives.SelectMany(o => Campaign.CareerSortieDraft.Sites(mission, o)).Concat(Campaign.CareerSortieDraft.Threats(mission)).ToList();
            // Spread at a share of the start's distance to the first pin, so they stand apart at any chart's scale.
            var result = debrief.Ending.Result;
            var start = (X: mission.PlayerStart.X, Z: mission.PlayerStart.Z);
            float away = pins.Count > 0 ? MathF.Sqrt(MathF.Pow(pins[0].X - start.X, 2) + MathF.Pow(pins[0].Z - start.Z, 2)) : 0f, reach = MathF.Max(1500f, away);
            for (int i = 0; pins.Count > 0 && i < result.EnemyDowns.Count; i++)
            {
                var (x, z) = pins[i % pins.Count];
                result.EnemyDowns[i] = result.EnemyDowns[i] with { At = (x + (0.4f * reach * MathF.Cos(0.8f + (2.4f * i))), z + (0.4f * reach * MathF.Sin(0.8f + (2.4f * i)))) };
            }

            if (pins.Count > 0)
            {
                var (ux, uz) = away > 1f ? ((pins[0].X - start.X) / away, (pins[0].Z - start.Z) / away) : (1f, 0f);
                result.Ambush = (pins[0].X + (0.6f * reach * ux), pins[0].Z + (0.6f * reach * uz));
            }
        }

        _host.Open(page == "salvage" ? OriginalScreen.CareerSalvage : OriginalScreen.CareerDebrief);
        return true;
    }

    // The Market spread's poses over the scrapbook's port aid. Market-buy leaves the cash at the first lot's price and picks
    // the first part, so its BUY greys. Market-sell stocks the hold with guns, an engine, rockets and crates, on SELL.
    private bool PoseMarket(string aid)
    {
        bool sell = aid == CareerPoseAid.Aid + ":market-sell";
        if ((!sell && aid != CareerPoseAid.Aid + ":market-buy") || !_scrapbook.Pose(CareerPoseAid.Aid + ":port"))
        {
            return false;
        }

        var state = _career.Current!;
        if (sell)
        {
            state.Hold.AddGuns(new GunStock(2), 3);
            state.Hold.AddEngines(EngineStock.Of(state.Planes[0].Build.Airframe, 3), 1);
            state.Hold.AddRockets(state.Tunes.RocketPrices.Keys.Min(StringComparer.Ordinal)!, 4);
            state.Spoils.StowCrates(GoodsKind.Valuables, 2);
        }
        else if (CareerPortContent.ShelfLines(state).FirstOrDefault() is { Rounds: not null } lot)
        {
            state.Ledger.TrySpend(state.Day, LedgerCategory.Market, state.Ledger.Cash - CareerPortContent.Price(state, lot));
        }

        var lines = CareerPortContent.MarketLines(_career, state, sell);
        ((CareerMarketSpread)_pages[4]).Show(sell, sell ? 0 : Math.Max(0, lines.FindIndex(l => l.Key.StartsWith(CareerPortPage.TradeRowPrefix, StringComparison.Ordinal))));
        return true;
    }

    // The Aircraft spread's poses. Aircraft-buy is the port aid's shelf with the cash for its first plane. Aircraft-sell is the
    // prizes aid's capture on SELL, its waiting prize picked; aircraft-full presses that prize's KEEP on the full deck.
    private bool PoseAircraft(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("aircraft-buy" or "aircraft-sell" or "aircraft-full") || !_scrapbook.Pose(CareerPoseAid.Aid + (page == "aircraft-buy" ? ":port" : ":prizes")))
        {
            return false;
        }

        var state = _career.Current!;
        var spread = (CareerAircraftSpread)_pages[5];
        OpenTab(5);
        spread.Show(page != "aircraft-buy", 0);
        if (page == "aircraft-buy" && state.Voyage.Shelf.Airframes.FirstOrDefault() is { Value: > 0 } offer)
        {
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, Math.Max(0, state.Market.PlaneBuyPrice(offer.Key, _career.StockFit(offer.Key)) - state.Ledger.Cash), "aid");
        }

        if (page == "aircraft-full" && CareerPortContent.AircraftLines(_career, state, sell: true).FirstOrDefault().KeepKey is { } keep)
        {
            spread.Activate(new OriginalRow(keep, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
        }

        return true;
    }
}
