using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's screens, remake-only and drawn on the open scrapbook as the join board is. They are
/// the gang roster, the bridge (the career's hub), the contract board, the hangar's repairs, the
/// crew, the port and the ledger. Every screen reads and acts through
/// <see cref="CareerFeature"/>, which saves after each change. FLY on a taken contract walks the
/// original briefing, flight check and ammo selection boards over a <see cref="CareerSortieDraft"/>.
/// Their last FLY MISSION leaves with the sortie's order. A flown sortie comes back to the debrief
/// on the original scrapbook spread, whose CONTINUE returns to the bridge.
/// </summary>
public sealed class OriginalCareerScreen : IOriginalScreenModule
{
    public const string ReputationKey = "CL_REPUTATION";

    /// <summary>A faction's row on the Reputation page, indexed in <see cref="CareerReputationPage.Met"/>'s order.</summary>
    public const string StandingRowPrefix = "CN_STANDING_";

    /// <summary>A rivals' table row on the Reputation page, indexed in <see cref="CareerReputationPage.RivalRows"/>'s order.</summary>
    public const string RivalRowPrefix = "CN_RIVAL_";

    /// <summary>The Reputation page's rivals' list key; its standing table scrolls under <see cref="ListKey"/>.</summary>
    public const string RivalListKey = "CN_RIVALS";
    public const string SalvageTakePrefix = "CV_TAKE_";
    public const string SalvageSellPrefix = "CV_SELL_";
    public const string SalvageDoneKey = "CV_DONE";
    public const string PickRowPrefix = "CF_PLANE_";
    public const string PickBackKey = "CF_BACK";

    /// <summary>The scrolled table's list key: the market's or the sale's, or the plane picker's.</summary>
    public const string ListKey = "CR_LIST";

    /// <summary>The scrapbook page every career screen is drawn on.</summary>
    public const string Background = "SB_BackGround.jpg";

    /// <summary>The <c>--menu=</c> aid value of the career screens (<see cref="Pose"/>).</summary>
    public const string Aid = "career";

    private const int ListedEntries = 14;

    // The plane picker's window, its rows spanning the spread above the book's foot.
    private const int ListedPicks = 12;

    // Salvage lines a page lists, which stay clear of the DONE plaque; the pool is dearest first.
    private const int ListedSalvage = 10;


    // The Reputation page: the heat lines, then the standing table down the left page and the rivals'
    // table down the right. Each window ends clear of its count line above the paper's foot.
    private const float StandingTop = BodyTop + 82f;
    private const int ListedStanding = 13;
    private const int ListedRivals = 17;

    // The rivals' table's ace columns, at the caption size so the four cells fit the row. The rank, the
    // name and the airframe stand from the row's left, the state against its right edge.
    private const float AceRankColumn = 26f;
    private const float AceNameColumn = 140f;
    private const float AceStateColumn = 58f;

    // The aid's gangs, the first the one its pages open.
    private static readonly string[] AidGangs = { "Sample Gang", "Second Gang" };


    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly CareerChrome _chrome;
    private readonly CampaignLayout _campaignLayout;
    private readonly Func<IReadOnlyList<int>> _captainPads;

    // The pages with a class of their own, each answering for its screen.
    private readonly CareerScrapbookPage[] _pages;
    private readonly CareerRosterPage _roster;
    private readonly CareerBridgePage _bridge;
    private readonly CareerMapPage _map;
    private readonly CareerContractsPage _contracts;
    private readonly CareerHangarPage _hangar;
    private readonly CareerPortPage _port;
    private readonly CareerCrewPage _crew;

    // The sortie FLY opened and its three boards, null outside them.
    private CareerSortieDraft? _sortie;
    private CareerBriefingPage? _briefing;
    private CareerFlightCheckPage? _check;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    // The first row a scrolled list shows: the market's or the sale's, the plane picker's or the standing table's.
    private int _listTop;

    // The first row the Reputation page's rivals' table shows.
    private int _rivalTop;

    // The flight check seat the plane picker seats a plane on.
    private int _pickSeat;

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
        _campaignLayout = CampaignLayout.Over(layout);
        _captainPads = captainPads ?? (() => Array.Empty<int>());
        _pages = new CareerScrapbookPage[]
        {
            _roster = new CareerRosterPage(this, career, _chrome),
            _bridge = new CareerBridgePage(this, career, _chrome),
            _map = new CareerMapPage(this, career, _chrome),
            _contracts = new CareerContractsPage(this, career, _chrome),
            _hangar = new CareerHangarPage(this, career, _chrome, refit),
            _port = new CareerPortPage(this, career, _chrome),
            _crew = new CareerCrewPage(this, career, _chrome),
        };
    }

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft => _roster.Draft;

    /// <summary>The campaign board a sortie screen wears, which picks its palette; null elsewhere.</summary>
    public CampaignScreen? Board => Page?.Screen;

    /// <summary>The sortie being readied, null outside its three boards.</summary>
    public CareerSortieDraft? Sortie => _sortie;

    /// <summary>Whether seat 0's typed characters feed the name box.</summary>
    internal bool CapturingText =>
        _host.Screen == OriginalScreen.CareerRoster && !_host.DialogOpen && _host.FocusedKey == CareerRosterPage.NameKey;

    /// <summary>The open drop-down on the ammo board, or null.</summary>
    internal CampaignCombo? OpenCombo =>
        Page is { } page && !_host.DialogOpen && _host.FocusedRow is >= 0 and var focus && focus < page.RowCount
            && page.Combo(focus) is { Open: true } combo ? combo : null;

    // The sortie board showing, or null on the scrapbook screens.
    private ICampaignPage? Page => _host.Screen switch
    {
        OriginalScreen.CareerBriefing => _briefing,
        OriginalScreen.CareerFlightCheck => _check,
        OriginalScreen.CareerAmmo => _ammo,
        OriginalScreen.CareerDebrief => _debrief,
        _ => null,
    };

    // The moved scrapbook page showing, or null on a sortie board or a page still drawn here.
    private CareerScrapbookPage? Scrapbook => Array.Find(_pages, p => p.Screen == _host.Screen);

    /// <summary>Whether <paramref name="aid"/> is a <c>--menu=career[:page]</c> value, whose career
    /// store must be a scratch one.</summary>
    public static bool IsAid(string? aid) => aid == Aid || (aid?.StartsWith(Aid + ":", StringComparison.Ordinal) ?? false);

    /// <summary>Opens the gang roster, the career's door from the main menu.</summary>
    public void Open()
    {
        _career.Close();
        _roster.Draft = string.Empty;
        _host.Open(OriginalScreen.CareerRoster);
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

        _debrief = new CareerDebriefPage(state, debrief.Contract, debrief.Ending, debrief.Outcome, _campaignLayout, RoundsName, _career.RocketLabel)
        {
            Names = _career.Names,
        };
        _host.Open(OriginalScreen.CareerDebrief);
        return true;
    }

    /// <summary>Poses the <c>--menu=career[:page]</c> aid on the launcher's scratch store. The roster shows two gangs and a
    /// typed name. Every other page opens the first gang, posed as <c>docs/org/menu-inventory.md</c> lists. Prizes is the
    /// port's sale page and prize-debrief the debrief after <see cref="PrizeHaul"/>'s capture.</summary>
    public bool Pose(string aid)
    {
        if (!IsAid(aid))
        {
            return false;
        }

        string page = aid.Length > Aid.Length ? aid[(Aid.Length + 1)..] : "roster";
        if (_career.Careers.Count == 0)
        {
            _career.Start(AidGangs[1]);
            _career.Start(AidGangs[0]);
        }

        _career.Open(AidGangs[0]);
        var state = _career.Current!;
        switch (page)
        {
            case "bridge":
                state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
                _host.Open(OriginalScreen.CareerBridge);
                break;
            case "event":
            case "debt-warning":
                // A stowaway's three choices naming a rival and the port, or the debt warning's two over a short instalment.
                state.Jobs.MissedInstalment = page == "event" ? 0 : 400;
                state.Jobs.PendingEvent = page == "event"
                    ? new PendingEvent("stowaway", state.Day, Rival: state.Rivals.All.FirstOrDefault()?.Faction)
                    : new PendingEvent(CareerEvents.DebtWarning, state.Day);
                OpenBridge();
                break;
            case "finished":
                // The collectors' win with the hull down, after a payday's sortie.
                state.AdvanceDays(CareerTunes.DaysPerWeek);
                state.Finished = true;
                OpenBridge();
                break;
            case "contracts":
                // At La Push's night world, a full radio room and a skilled operator reveal every
                // hidden item. The offer with the most, a weathered one first, is picked with a fee point.
                state.Voyage.MoorAt("la-push");
                state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
                state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
                var shown = state.Voyage.Board.Offers.MaxBy(o => CareerContractsContent.Modifiers(state, o, _career.Weather) is var m ? m.Hidden + (m.Weather != null ? 10 : 0) : 0)!;
                _contracts.Pick(shown.Id, new Negotiation(1, 0, 0));

                // C23: its employer disliked, so the board and THE JOB show the tier and what it does to the terms.
                state.Standing.Change(shown.EmployerFaction, -30);
                _host.Open(OriginalScreen.CareerContracts);

                // The other offer with the most hidden focused, so its tag hangs on its pin under the board.
                var other = state.Voyage.Board.Offers.Where(o => o != shown).MaxBy(o => CareerContractsContent.Modifiers(state, o, _career.Weather).Hidden)!;
                _host.FocusKey(CareerContractsPage.OfferRowPrefix + state.Voyage.Board.Offers.ToList().IndexOf(other).ToString(CultureInfo.InvariantCulture));
                break;
            case "hangar":
                // Four planes: the third, a wreck, and the first queued in that order, so UP and FIRST
                // are live. QUEUE ALL takes the worn second; the cash left cannot cover the fourth's engine.
                FillSeats(state);
                state.Planes[0].Damage(ArmourZone.Nose, 3);
                state.Planes[0].DamagedParts = PlaneInstance.GunPart(0);
                if (state.Planes.Count > 3)
                {
                    state.Planes[2].Wreck();
                    state.Planes[3].DamagedParts = PlaneParts.Engine;
                    state.Workshop.QueueRepair(2);
                }

                state.Workshop.QueueRepair(0);
                state.Ledger.TrySpend(state.Day, LedgerCategory.Upkeep, state.Ledger.Cash - 300, "aid");
                _host.Open(OriginalScreen.CareerHangar);
                break;
            case "refit":
            case "refit-paint":
                // A spare engine and three .50 barrels in the hold, so the lists offer the hold's parts.
                // Engine 3 weighs what the stock engine does, and a starter stands at its capacity.
                var bare = state.Planes[0].Build;
                state.Hold.AddEngines(EngineStock.Of(bare.Airframe, 3), 1);
                state.Hold.AddGuns(new GunStock(2), 3);
                _host.Open(OriginalScreen.CareerHangar);
                _hangar.Refit(0);
                _host.FocusKey(page == "refit" ? OriginalHangarScreen.EngineDropKey : "PX_B_PAINT");
                _host.Frame(new MenuCommands { Accept = true });
                break;
            case "port":
            case "market":
                // A lot of the first specialist round on the shelf already in the hold, so both pages show stock.
                if (state.Voyage.Shelf.SpecialistStock.FirstOrDefault() is { Value: > 0 } lot)
                {
                    _career.BuyRounds(lot.Key, 1);
                }

                _host.Open(OriginalScreen.CareerPort);
                _port.TurnTo(page == "market" ? CareerPortPage.MarketPage : 0);
                break;
            case "ledger":
                state.AdvanceDays(CareerTunes.DaysPerWeek + 1);

                _host.Open(OriginalScreen.CareerLedger);
                break;
            case "reputation":
                // Heat past 75 with its hunted region, factions across the tiers and a rival ace in every state.
                // The hated nation's row is focused, so its tag shows its ports refuse a mooring.
                (state.Notoriety.Heat, state.Notoriety.Fame, state.Notoriety.HeatRegion) = (80, 14, CareerRegion.Northwest);
                string nation = CareerPorts.All[1].Nation;
                state.Standing.Change(nation, -70);
                foreach (var (kind, standing) in new[] { (FactionKind.Militia, 65), (FactionKind.Corporation, 30), (FactionKind.PirateGang, -30) })
                {
                    state.Standing.Change(Factions.Shipped.All.FirstOrDefault(f => f.Kind == kind)?.Id, standing);
                }

                var aces = state.Rivals.Aces;
                if (aces.Count > 5)
                {
                    (aces[1].State, aces[2].State, aces[4].State, aces[^1].ReturnsOnWeek) = (AceState.Captive, AceState.Dead, AceState.Defected, state.Week + 3);
                }

                _host.Open(OriginalScreen.CareerReputation);
                (_listTop, _rivalTop) = (0, 0);
                _host.FocusKey(StandingRowPrefix + CareerReputationPage.Met(state).IndexOf(nation).ToString(CultureInfo.InvariantCulture));
                break;
            case "briefing":
            case "flightcheck":
            case "planepick":
            case "ammo":
                // A strike, so the map carries pins. AP rounds and rockets in the hold, so the ammo
                // board offers a specialist pick beside slug. The picker's gang has every seat and a
                // grounded plane.
                state.Jobs.Accept((state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike) ?? state.Voyage.Board.Offers[0]).Id);
                foreach (var gun in state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().Distinct())
                {
                    state.Hold.AddRounds(new AmmoLine(gun, AmmoKind.ArmourPiercing), 1000);
                }

                state.Hold.AddRockets(CSVM.Flight.Weapons.Loadout.StockOrdnance, 40);
                if (page is "flightcheck" or "planepick")
                {
                    FillSeats(state);
                }

                if (page == "planepick")
                {
                    state.Planes[^1].DamagedParts = PlaneParts.Engine;
                }

                OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                if (page != "briefing")
                {
                    _host.Open(OriginalScreen.CareerFlightCheck);
                }

                if (page == "ammo")
                {
                    _host.Open(OriginalScreen.CareerAmmo);
                }

                if (page == "planepick")
                {
                    OpenPicker(0);
                }

                break;
            case "map":
                // Hollywood picked and focused, so its tag shows a trip's days, fuel and threat floor.
                OpenMap();
                _map.Pick = CareerPorts.All.ToList().FindIndex(p => p.Id == "hollywood");
                _host.FocusKey(CareerMapPage.PortRowPrefix + _map.Pick.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case "voyage":
                // TRAVEL to Hollywood, its run held halfway across the map.
                OpenMap();
                _map.Pick = CareerPorts.All.ToList().FindIndex(p => p.Id == "hollywood");
                _host.FocusKey(CareerMapPage.TravelKey);
                Activate(new OriginalRow(CareerMapPage.TravelKey, "TRAVEL", OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
                _map.HoldHalfway();
                break;
            case "zeppelin":
                // Every kind of row: $10,000 at a shipyard, the hangar deck at its top and the gun
                // deck's next level dearer than the cash. The gas cells are wrecked.
                state.Voyage.MoorAt("hollywood");
                state.Ledger.Earn(state.Day, LedgerCategory.Sale, 10_000 - state.Ledger.Cash, "aid");
                state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, Zeppelin.MaxLevel);
                state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 2);
                state.Zeppelin.WreckGasCells();
                _host.Open(OriginalScreen.CareerPort);
                _port.TurnTo(CareerPortPage.ZeppelinPage);

                // The radio room focused, so its tag shows what it does and what an upgrade costs.
                _host.FocusKey(CareerPortPage.ModuleRowPrefix + ((int)ZeppelinModule.RadioRoom).ToString(CultureInfo.InvariantCulture));
                break;
            case "debrief":
                PoseDebrief(state);
                break;
            case "debrief-fates":
                PoseFates(state);
                break;
            case "last-debrief":
                // The collectors' win with the hull down, which ends the career on its debrief.
                (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, DefenceKind.Collectors);
                var lost = state.Jobs.TakeDefence()!;
                var sunk = new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = 2, ZoneDamage = new[] { 3, 2, 0, 1 } } } };
                if (_career.CompleteSortie(lost, sunk) is { } last)
                {
                    ShowDebrief(new CareerDebriefReturn(lost, new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 212f, sunk), last));
                }

                break;
            case "salvage":
                PoseDebrief(state);
                LeaveDebrief();
                break;
            case "prizes":
            case "prize-debrief":
                // Focused on the waiting plane's KEEP IT, so its tag shows the full deck.
                var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
                var haul = PrizeHaul(state);
                if (_career.CompleteSortie(contract, haul) is { } outcome)
                {
                    ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, haul), outcome));
                }

                if (page == "prizes")
                {
                    LeaveDebrief();
                    _host.Open(OriginalScreen.CareerPort);
                    _port.TurnTo(CareerPortPage.SellPage);
                    _host.FocusKey(CareerPortPage.TradeRowPrefix + "1");
                }

                break;
            case "brig":
                // A corporation's pilot, a pirate gang's hand and a rival's captured ace on the sale page,
                // the ace's RECRUIT focused so its tag shows.
                state.Zeppelin.SetLevel(ZeppelinModule.Brig, Zeppelin.MaxLevel);
                var takers = new[] { FactionKind.Corporation, FactionKind.PirateGang }
                    .Select(k => Factions.Shipped.All.FirstOrDefault(f => f.Kind == k)?.Id).ToList();
                state.Spoils.RestoreCaptives(takers.Select((f, i) => Captive.Roll(state.Seed, state.Day, 1, i, 2, state.Tunes, f)));
                if (state.Rivals.Aces.FirstOrDefault(a => a.State == AceState.Active) is { } caught)
                {
                    state.SettleAce(caught.Id, downed: true, bailed: true, threat: 3);
                }

                _host.Open(OriginalScreen.CareerPort);
                _port.TurnTo(CareerPortPage.SellPage);
                _host.FocusKey(CareerPortPage.TradeRowPrefix + ((3 * state.Spoils.Captives.Count) - 2).ToString(CultureInfo.InvariantCulture));
                break;
            case "crew":
            case "crew-scrolled":
                // Every kind of line. The starting pilot has a trait and just the experience to raise
                // its lowest skill. A badly hurt pilot has two traits. The week's pool is whole.
                var pilot = state.Hands.Crew.First(c => c.IsPilot);
                int lowest = CareerCrewContent.Skills.Min(s => pilot[s]);
                (pilot.Experience, pilot.Sorties, pilot.Kills, pilot.Traits) = (state.Tunes.SkillPointCosts[lowest], 6, 4, PilotTraits.Gunslinger);
                var hurt = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", 0), state.Tunes.StartingSkill, state.Tunes));
                (hurt.Experience, hurt.Sorties, hurt.Kills, hurt.Traits) = (15, 3, 1, PilotTraits.Careful | PilotTraits.Hothead);
                (hurt.Injury, hurt.InjuryDaysLeft) = (InjuryState.BadlyHurt, 21);
                OpenCrew();

                // Three more pilots run the list past the page's foot, scrolled to its end.
                for (int n = 1; page == "crew-scrolled" && n <= 3; n++)
                {
                    state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.StartingSkill, state.Tunes));
                }

                if (page == "crew-scrolled")
                {
                    _crew.ScrollToEnd();
                }

                break;
            case "articles":
                // Day 3 with shares signed for the next payday, SHARES focused so its tag shows. Each member past
                // the captain wears a morale mark: the pilot angry, a hurt recruit low, the mechanic leaving.
                state.AdvanceDays(3);
                state.Hands.SetArticles(ArticlesMode.Shares);
                var low = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", 0), state.Tunes.StartingSkill, state.Tunes));
                (low.Morale, low.Injury, low.InjuryDaysLeft) = (25, InjuryState.Wounded, 4);
                state.Hands.Crew.First(c => c.IsPilot).Morale = 18;
                if (state.Hands.Crew.FirstOrDefault(c => c.Role == CrewRole.Mechanic) is { } mechanic)
                {
                    mechanic.Morale = 8;
                }

                OpenCrew();
                _host.FocusKey(CareerCrewPage.ArticlesRowPrefix + ((int)ArticlesMode.Shares).ToString(CultureInfo.InvariantCulture));
                break;
            default:
                Open();
                _roster.Draft = "New Gang";
                break;
        }

        return true;
    }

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
        if (Page is { } page)
        {
            OriginalWidgets.PageRows(page, OpenCombo, row => page.Focusable(row) && RowLive(page, row), _campaignLayout, _host.Measure, rows);
            return;
        }

        if (Scrapbook is { } scrapbook)
        {
            scrapbook.BuildRows(rows);
            return;
        }

        var state = _career.Current;
        switch (_host.Screen)
        {
            case OriginalScreen.CareerLedger when state != null:
                rows.Add(_chrome.Plaque(ReputationKey, "REPUTATION", 0));
                rows.Add(_chrome.Corner(CareerScrapbookPage.PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerReputation when state != null:
                // Every standing and rival line is a row, so keys walk them and a walk off a window's end scrolls it.
                var met = CareerReputationPage.Met(state);
                foreach (int i in CareerChrome.Shown(ref _listTop, met.Count, ListedStanding))
                {
                    rows.Add(ListRow(StandingRowPrefix, i, CareerReputationPage.Cells(state, met[i]), LeftX, StandingTop + ((i - _listTop) * RowHeight)));
                }

                var rivals = CareerReputationPage.RivalRows(state, _career.AirframeLabel);
                foreach (int i in CareerChrome.Shown(ref _rivalTop, rivals.Count, ListedRivals))
                {
                    rows.Add(ListRow(RivalRowPrefix, i, rivals[i], RightX, BodyTop + ((i - _rivalTop) * RowHeight)));
                }

                rows.Add(_chrome.Corner(CareerScrapbookPage.PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerPlanePick when state != null && _sortie != null:
                // Every gang plane across the spread, a fit one pickable; BACK keeps the seat's plane.
                foreach (int i in Shown(state.Planes.Count, ListedPicks))
                {
                    rows.Add(ListRow(PickRowPrefix, i, PickText(state, i), LeftX, ListTop + ((i - _listTop) * RowHeight),
                        _sortie.CanSeatPlane(i)) with
                    { Width = PickWidth });
                }

                rows.Add(_chrome.Corner(PickBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerSalvage when state != null:
                // Each item's take row on the left page, its sell row level with it on the right.
                for (int i = 0; i < Math.Min(state.Spoils.Salvage.Count, ListedSalvage); i++)
                {
                    float y = BodyTop + LinePitch + (i * RowHeight);
                    rows.Add(ListRow(SalvageTakePrefix, i, SalvageName(state.Spoils.Salvage[i]), LeftX, y,
                        state.Spoils.Salvage[i].Kind != SalvageKind.Airframe || !state.HangarFull));
                    rows.Add(ListRow(SalvageSellPrefix, i, Money(state.Spoils.SalvageSalePrice(state.Spoils.Salvage[i])), RightX, y));
                }

                rows.Add(_chrome.Plaque(SalvageDoneKey, "DONE", 4));
                break;
        }
    }

    /// <inheritdoc/>
    public void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (OpenCombo is { } combo && CampaignBoards.ComboWindow(combo) is { } open)
        {
            lists.Add(new OriginalList(OriginalWidgets.EntryKeyPrefix + "LIST", open, top => combo.ScrollTo(top)));
        }
        else if (Scrapbook is { } scrapbook)
        {
            scrapbook.Lists(lists);
        }
        else if (Page == null && Scrolled() is (int count, int shown, float width))
        {
            // No bar: the wheel and a walk off the window's end scroll it.
            float height = shown * RowHeight;
            var window = new ListWindow(LeftX, ListTop, width, height, LeftX + width, ListTop, 0f, 0f, ListTop, height,
                count, shown, Math.Clamp(_listTop, 0, Math.Max(0, count - shown)));
            lists.Add(new OriginalList(ListKey, window, top => _listTop = top));
        }
        else if (Page == null && _host.Screen == OriginalScreen.CareerReputation && _career.Current is { } known)
        {
            // The standing table and the rivals' table each scroll a row at a time, as the market does.
            int met = CareerReputationPage.Met(known).Count, rivals = CareerReputationPage.RivalRows(known, _career.AirframeLabel).Count;
            lists.Add(new OriginalList(ListKey, TableWindow(LeftX, StandingTop, met, ListedStanding, _listTop), top => _listTop = top));
            lists.Add(new OriginalList(RivalListKey, TableWindow(RightX, BodyTop, rivals, ListedRivals, _rivalTop), top => _rivalTop = top));
        }
    }

    /// <inheritdoc/>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Page is not { } page || _host.DialogOpen || focus < 0 || focus >= rows.Count || rows[focus].Kind != OriginalRowKind.Dropdown)
        {
            return false;
        }

        page.Step(focus, direction);
        return true;
    }

    /// <inheritdoc/>
    public bool CloseDropdown() => OpenCombo is { } combo && combo.Collapse();

    /// <inheritdoc/>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Page is { } page)
        {
            return ActivateSortie(page, row);
        }

        // A press skips the zeppelin's run on the map, raising the trip's event, then does what it does.
        _map.EndVoyage();
        if (Scrapbook is { } scrapbook)
        {
            scrapbook.Activate(row);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, SalvageTakePrefix) is { } take)
        {
            PickSalvage(take, sell: false);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, SalvageSellPrefix) is { } sale)
        {
            PickSalvage(sale, sell: true);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, PickRowPrefix) is { } pick)
        {
            if (_sortie?.SeatPlane(_pickSeat, pick) == true)
            {
                _host.Open(OriginalScreen.CareerFlightCheck);
            }

            return null;
        }

        switch (row.Key)
        {
            case ReputationKey:
                (_listTop, _rivalTop) = (0, 0);
                _host.Open(OriginalScreen.CareerReputation);
                break;
            case PickBackKey:
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case CareerScrapbookPage.PageBackKey when _host.Screen == OriginalScreen.CareerReputation:
                _host.Open(OriginalScreen.CareerLedger);
                break;
            case CareerScrapbookPage.PageBackKey:
                OpenBridge();
                break;
            case SalvageDoneKey:
                EndSalvage();
                break;
        }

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
            return true;
        }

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
            case OriginalScreen.CareerSalvage:
                EndSalvage();
                break;
            case OriginalScreen.CareerPlanePick:
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case OriginalScreen.CareerReputation:
                _host.Open(OriginalScreen.CareerLedger);
                break;
            default:
                OpenBridge();
                break;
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

        if (Page is { } page)
        {
            ComposeSortie(page, rows, focus, layers);
            return;
        }

        layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, Background), 0f, 0f));
        if (Scrapbook is { } scrapbook)
        {
            scrapbook.Compose(rows, focus, layers);
            for (int i = 0; i < rows.Count; i++)
            {
                scrapbook.ComposeRow(rows[i], i == focus && !_host.DialogOpen, i, layers);
            }

            return;
        }

        switch (_host.Screen)
        {
            case OriginalScreen.CareerLedger when state != null:
                ComposeLedger(state, layers);
                break;
            case OriginalScreen.CareerReputation when state != null:
                ComposeReputation(state, rows, focus, layers);
                break;
            case OriginalScreen.CareerSalvage when state != null:
                ComposeSalvage(state, layers);
                break;
            case OriginalScreen.CareerPlanePick:
                Line(layers, _pickSeat == 0 ? "CAPTAIN'S PLANE" : string.Format(CultureInfo.InvariantCulture, "WINGMAN {0}'S PLANE", _pickSeat),
                    LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
                TableRow(layers, "Plane\tAirframe\tState", LeftX + 2f, BodyTop, PickWidth - 4f, BoardInk.Detail, wide: true);
                break;
        }

        if (Page == null && Scrolled() is (int count, int shown, _))
        {
            Counted(layers, _listTop, count, shown, LeftX, ListTop + (shown * RowHeight) + 4f);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            bool on = i == focus && !_host.DialogOpen;
            switch (row.Kind)
            {
                case OriginalRowKind.TextField:
                    CareerChrome.ComposeBox(row, on, layers);
                    break;
                case OriginalRowKind.ListRow:
                    ComposeListRow(row, on, layers);
                    break;
                default:
                    _host.ComposeGenericRow(row, on, i == _host.PressedRow, i, layers);
                    break;
            }
        }
    }

    /// <summary>Moves the zeppelin's run on the map on by a frame's <paramref name="seconds"/>, the
    /// presentation's clock. Whether the map repaints: while the run plays, and on the frame it ends.</summary>
    public bool AdvanceVoyage(double seconds) => _map.Advance(seconds);

    /// <summary>The flight check aid's gang grown to every seat. Shelf airframes are bought on the
    /// aid's own credit and fitted with a hold engine, on a hangar deck raised to fit them. Each plane
    /// past the captain's gets a rolled pilot.</summary>
    internal static void FillSeats(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, Zeppelin.MaxLevel);
        while (state.Planes.Count < SortieOrder.MaxSeats && state.Voyage.Shelf.Airframes.FirstOrDefault() is { Value: > 0 } offer)
        {
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, HangarEconomy.Airframes[offer.Key].Cost, "aid");
            var engine = EngineStock.Of(offer.Key, 1);
            state.Hold.AddEngines(engine, 1);
            if (state.Market.BuyAirframe(offer.Key, "Spare") == null)
            {
                break;
            }

            state.Workshop.FitEngine(state.Planes.Count - 1, engine);
        }

        for (int n = 0; state.Hands.Crew.Count(c => c.IsPilot) < state.Planes.Count - 1; n++)
        {
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.StartingSkill, state.Tunes));
        }
    }

    /// <summary>A won sortie's capture for the prize aids. It holds crates two past the hold's room and a
    /// zeppelin with one captive past the brig's. Transports follow until a fitted plane finds the deck
    /// full. Pure in the career's seed and day, as <see cref="Cargo.FoundAirframe"/> is.</summary>
    internal static SortieResult PrizeHaul(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var result = new SortieResult { PrimaryMet = true };
        result.Crates[GoodsKind.Valuables] = 2;
        result.Crates[GoodsKind.Fuel] = state.Zeppelin.CargoHoldCap;
        result.Prizes.Add(new CapturedPrize(PrizeKind.Zeppelin, "multiplayer1zep", state.Zeppelin.BrigCap + 1));
        int room = Math.Max(0, state.Zeppelin.HangarDeckCap - state.Planes.Count);

        // ponytail: a 5 % find lands within a few hundred transports; capped so a zero chance ends.
        for (int prize = 1, found = 0; found <= room && prize < 10_000; prize++)
        {
            result.Prizes.Add(new CapturedPrize(PrizeKind.Transport, "transport"));
            found += Cargo.FoundAirframe(state.Seed, state.Day, prize, state.Tunes) != null ? 1 : 0;
        }

        return result;
    }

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

    /// <summary>Opens the sortie's three boards over a fresh draft, on the briefing.</summary>
    internal void OpenSortie(CareerSortieDraft draft)
    {
        _sortie = draft;
        _briefing = new CareerBriefingPage(draft, _campaignLayout);
        _check = new CareerFlightCheckPage(draft, _campaignLayout);
        _ammo = new CareerAmmoPage(draft, _campaignLayout);
        _host.Open(OriginalScreen.CareerBriefing);
    }

    // The debrief aid's wrecks, which fill the salvage aid's pool: two bailed gang kills over land
    // and one lost at sea.
    private static List<EnemyDown> PoseDowns()
    {
        var guns = new[] { new GunChoice(2, true), new GunChoice(1, false), new GunChoice(3, false), default };
        var rockets = new Dictionary<string, int> { ["wep_07"] = 4 };
        return new List<EnemyDown>
        {
            new(5, guns, 1, rockets, OverLand: true, Bailed: true, ByGang: true),
            new(0, guns, 1, new Dictionary<string, int>(), OverLand: true, Bailed: true, ByGang: true),
            new(10, guns, 1, rockets, OverLand: false, Bailed: true, ByGang: true),
        };
    }

    // Why a plane cannot fly, in the order its grounding is undone: the shop, the engine, then an
    // armoured zone shot through.
    private static string GroundedWhy(PlaneInstance p) =>
        p.InShop ? "in the shop"
        : p.Build.Engine == CustomPlaneDef.EngineNone ? "no engine"
        : p.DamagedParts.HasFlag(PlaneParts.Engine) ? "engine damaged"
        : "armour shot through";


    // A rivals' table ace row from its four tab-separated cells, each kept on one line in its column.
    private static void AceCells(BoardLayers layers, string label, float x, float y, float width, BoardInk ink)
    {
        var cells = label.Split('\t');
        float airframe = AceRankColumn + AceNameColumn;
        layers.Lines.Add(new BoardLine(cells[0], x, y, AceRankColumn - 4f, SmallFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[1], x + AceRankColumn, y, AceNameColumn - 6f, SmallFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[2], x + airframe, y, width - airframe - AceStateColumn - 6f, SmallFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[3], x + width - AceStateColumn, y, AceStateColumn, SmallFont, ink, Justify: BoardJustify.Right) { Marquee = true });
    }

    private void ComposeSalvage(CareerState state, BoardLayers layers)
    {
        Line(layers, "SALVAGE", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, string.Format(CultureInfo.InvariantCulture, "Take into the hold: {0} pick(s) left.", state.Spoils.SalvagePicks),
            LeftX, BodyTop, SmallFont, BoardInk.Detail);
        Line(layers, "SELL AT ONCE", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "The employer takes the rest.", RightX, BodyTop, SmallFont, BoardInk.Detail);
        Refusals(layers, state.Spoils.Salvage.Take(ListedSalvage).Select(s => s.Kind == SalvageKind.Airframe && state.HangarFull ? DeckFull : null),
            LeftX, BodyTop + LinePitch + (ListedSalvage * RowHeight) + 8f);
    }

    // A salvage item in the port's words for its part.
    private string SalvageName(SalvageItem item) => item.Kind switch
    {
        SalvageKind.Gun => GunName(new GunStock(item.Gun.Calibre ?? 0)) + (item.Gun.Twin ? ", twin" : string.Empty),
        SalvageKind.Engine => EngineName(EngineStock.Of(item.Airframe, item.Engine)),
        SalvageKind.Rockets => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", item.Rockets, _career.RocketLabel(item.Rocket)),
        _ => _career.AirframeLabel(item.Airframe) + " airframe",
    };

    // The debrief's way on: the salvage page while a pool waits, else the bridge.
    private void LeaveDebrief()
    {
        _debrief = null;
        OpenBridgeOrSalvage();
    }

    // A pick; the bridge once it ends the salvage.
    private void PickSalvage(int index, bool sell)
    {
        _career.PickSalvage(index, sell);
        if (_career.Current is not { Spoils.Salvage.Count: > 0 })
        {
            OpenBridge();
        }
    }

    private void EndSalvage()
    {
        _career.EndSalvage();
        OpenBridge();
    }

    // A picker row: the plane's name, its airframe, and whether it can take the seat.
    private string PickText(CareerState state, int plane)
    {
        var p = state.Planes[plane];
        int seated = _sortie!.Picks.FindIndex(s => s.Plane == plane);
        string where = seated == _pickSeat ? "fit, this seat"
            : seated == 0 ? "fit, the captain's"
            : seated > 0 ? string.Format(CultureInfo.InvariantCulture, "fit, wingman {0}'s", seated)
            : "fit";
        return string.Join('\t', p.Build.Name, _career.AirframeLabel(p.Build.Airframe), p.CanFly ? where : "grounded: " + GroundedWhy(p));
    }

    private IEnumerable<int> Shown(int count, int window) => CareerChrome.Shown(ref _listTop, count, window);

    // The scrolled table showing (its rows, the window's rows and its width), null elsewhere.
    private (int Count, int Shown, float Width)? Scrolled() => _career.Current is not { } state ? null : _host.Screen switch
    {
        OriginalScreen.CareerPlanePick => (state.Planes.Count, ListedPicks, PickWidth),
        _ => null,
    };

    private void OpenPicker(int seat)
    {
        (_pickSeat, _listTop) = (seat, 0);
        _host.Open(OriginalScreen.CareerPlanePick);
    }

    private string RoundsName(AmmoLine line) => CareerWords.RoundsName(_career, line);

    private void ComposeLedger(CareerState state, BoardLayers layers)
    {
        Line(layers, "THE LEDGER", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var recent = state.Ledger.Entries.Reverse().Take(ListedEntries).ToList();
        for (int i = 0; i < recent.Count; i++)
        {
            var e = recent[i];
            string amount = e.Cash != 0 ? Money(e.Cash) : "debt " + Money(e.Debt);
            Line(layers, string.Format(CultureInfo.InvariantCulture, "day {0}  {1}  {2}", e.Day, Words(e.Category), amount),
                LeftX, BodyTop + (i * LinePitch * 0.8f), SmallFont, BoardInk.Row);
        }

        Line(layers, "THIS WEEK", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        int weekStart = state.Week * CareerTunes.DaysPerWeek;
        var week = state.Ledger.Entries.Where(e => e.Day >= weekStart).ToList();
        Line(layers, "In " + Money(week.Where(e => e.Cash > 0).Sum(e => e.Cash)), RightX, BodyTop, BodyFont, BoardInk.Row);
        Line(layers, "Out " + Money(-week.Where(e => e.Cash < 0).Sum(e => e.Cash)), RightX, BodyTop + LinePitch, BodyFont, BoardInk.Row);
    }

    // The heat lines over the standing table, the rivals' table on the right page, each table's count
    // line under it. The focused faction's tag on the right page says what its tier gives.
    private void ComposeReputation(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        Line(layers, "REPUTATION", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var heat = CareerReputationPage.HeatLines(state);
        Line(layers, heat[0], LeftX, BodyTop, BodyFont, BoardInk.Row);
        for (int i = 1; i < heat.Count; i++)
        {
            Line(layers, heat[i], LeftX, BodyTop + 6f + (i * CaptionPitch), SmallFont, BoardInk.Detail);
        }

        var met = CareerReputationPage.Met(state);
        Line(layers, "STANDING", LeftX, StandingTop - 22f, BodyFont, BoardInk.Heading, bold: true);
        if (met.Count == 0)
        {
            Line(layers, "No faction has dealt with the gang yet.", LeftX, StandingTop, SmallFont, BoardInk.Detail);
        }

        Counted(layers, _listTop, met.Count, ListedStanding, LeftX, StandingTop + (ListedStanding * RowHeight) + 4f);
        Line(layers, "RIVALS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        int rivals = CareerReputationPage.RivalRows(state, _career.AirframeLabel).Count;
        Counted(layers, _rivalTop, rivals, ListedRivals, RightX, BodyTop + (ListedRivals * RowHeight) + 4f);

        if (focus >= 0 && focus < rows.Count && !_host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, StandingRowPrefix) is { } at && at < met.Count)
        {
            var row = rows[focus];
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), CareerReputationPage.Tip(state, met[at]), SmallFont,
                (RightX, BodyTop, LeftX + PickWidth - RightX, CrewFoot - BodyTop));
        }
    }

    // A sortie board's row, live unless it is FLY MISSION and the picks make no order. The debrief's
    // QUEUE ALL is live while a plane can join the mechanic's queue, never once the career is over.
    private bool RowLive(ICampaignPage page, int row) => page.Button(row).Button switch
    {
        BoardButton.FlyMission => _sortie?.Order(out _) != null,
        BoardButton.QueueAllRepairs => _career.Current is { Finished: false } state && CareerHangarContent.CanQueueAll(state),
        _ => true,
    };

    // A press on a sortie board: a field's list or a button, by the row's key.
    private MenuExit? ActivateSortie(ICampaignPage page, OriginalRow row)
    {
        int focus = _host.FocusedRow;
        if (OriginalWidgets.Entry(row.Key) != null)
        {
            OriginalWidgets.Highlight(OpenCombo, row.Key);
            page.Accept(focus);
            return null;
        }

        var rows = new List<OriginalRow>();
        BuildRows(rows);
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
                _sortie!.AmmoSeat = reference.Slot;
                _ammo!.Discard();
                _host.Open(OriginalScreen.CareerAmmo);
                break;
            case BoardButton.ChangePlane:
                OpenPicker(reference.Slot);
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

    // The captain's seat flies its gang plane's build; the order carries every seat's loads.
    private CareerSortieExit? Launch()
    {
        if (_sortie?.Order(out _) is not { } order)
        {
            return null;
        }

        var captain = _sortie.State.Planes[order.Seats[0].Plane].FlownBuild();
        var seat = new MenuSeatChoice(StockAirframes.Node(captain.Airframe), _captainPads(), order.Seats[0].Fit(), captain);
        return new CareerSortieExit(order.Contract, order.Wingmen, new[] { seat }, order);
    }

    // A sortie board as the campaign's shared board component draws it, a row the screen refuses
    // drawn on its strip's disabled frame.
    private void ComposeSortie(ICampaignPage page, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        int pageFocus = _host.DialogOpen ? _host.FocusBeforeDialog : focus;
        bool pressed = !_host.DialogOpen && _host.PressedRow >= 0 && _host.PressedRow == focus;
        string detail = pageFocus >= 0 && pageFocus < page.RowCount ? page.Detail(pageFocus) : string.Empty;
        var board = CampaignBoards.For(page, pageFocus, pressed, detail, null, _campaignLayout);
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

    // The debrief aid: a strike won with one secondary by a gang grown to every seat. The first plane
    // is hit in a gun and the rest are wrecks, the longest plane lines. Each plane is flown by the crew
    // in seating order. It is applied to the gang as a flown sortie's result is.
    private void PoseDebrief(CareerState state)
    {
        FillSeats(state);
        var contract = state.Jobs.Accept((state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike) ?? state.Voyage.Board.Offers[0]).Id)!;
        var fliers = state.Hands.Crew.Where(c => c.IsPilot).Select(c => (int?)c.Id).Prepend(state.Hands.Captain.Id).ToList();
        var planes = state.Planes.Select((plane, i) => new PlaneReport
        {
            Plane = i,

            // Seated, so the wreck's flier rolls and the debrief shows the injury lines.
            Pilot = fliers.ElementAtOrDefault(i),
            ZoneDamage = i == 0 ? new[] { 6, 0, 4, 2 } : new[] { 0, 3, 0, 0 },
            PartsHit = i == 0 ? PlaneInstance.GunPart(0) : PlaneInstance.GunPart(0) | PlaneInstance.GunPart(1) | PlaneParts.Engine,
            Crashed = i > 0,
            Kills = Math.Max(0, 2 - i),
            // Two kinds and a rocket on the first plane, so the debrief shows its lines per kind.
            RoundsFired = plane.Build.Guns.Select(g => g.Calibre).OfType<int>().Take(1)
                .SelectMany(c => i == 0 ? new[] { (new AmmoLine(c, AmmoKind.Slug), 240), (new AmmoLine(c, (AmmoKind)1), 80) }
                    : new[] { (new AmmoLine(c, AmmoKind.Slug), 140) })
                .ToDictionary(r => r.Item1, r => r.Item2),
            RocketsFired = i == 0 ? new Dictionary<string, int> { ["wep_07"] = 2 } : new Dictionary<string, int>(),
        }).ToList();
        var result = new SortieResult { PrimaryMet = true, SecondariesMet = 1, Planes = planes, GunShots = 240, GunHits = 57, EnemyDowns = PoseDowns() };
        var met = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false) };
        var ending = new SortieEnding(true, met, false, false, 431.5f, result);
        if (_career.CompleteSortie(contract, result) is { } outcome)
        {
            ShowDebrief(new CareerDebriefReturn(contract, ending, outcome));
        }
    }

    // The debrief-fates aid (C23): a won job whose employer double-crossed the gang, the first offer hiding one on
    // any port's board. The wingman in seat 2 turned traitor and flew off with his plane. A rival's three aces met
    // their three fates, and bounty hunters, the rival's gang and the employer's support flight joined.
    private void PoseFates(CareerState state)
    {
        FillSeats(state);
        state.Zeppelin.SetLevel(ZeppelinModule.Brig, Zeppelin.MaxLevel);
        foreach (var port in CareerPorts.All.TakeWhile(_ => !state.Voyage.Board.Offers.Any(o => o.DoubleCross)))
        {
            state.Voyage.MoorAt(port.Id);
        }

        var contract = state.Jobs.Accept((state.Voyage.Board.Offers.FirstOrDefault(o => o.DoubleCross) ?? state.Voyage.Board.Offers[0]).Id)!;
        var fliers = state.Hands.Crew.Where(c => c.IsPilot).Select(c => (int?)c.Id).Prepend(state.Hands.Captain.Id).ToList();
        var planes = state.Planes.Take(3).Select((_, i) => new PlaneReport
        {
            Plane = i,
            Pilot = fliers.ElementAtOrDefault(i),
            Kills = 2 - i,
            ZoneDamage = new[] { 2, 0, 1, 0 },
        }).ToList();
        var aces = state.Rivals.Aces.Where(a => a.Available(state.Week)).Take(3).ToList();
        var result = new SortieResult
        {
            PrimaryMet = true,
            Planes = planes,
            GunShots = 180,
            GunHits = 41,
            Turned = fliers.ElementAtOrDefault(1),
            EnemyDowns = aces.Take(2).Select((a, i) => new EnemyDown(a.Airframe, new GunChoice[4], 0, new Dictionary<string, int>(), true, Bailed: i == 1, ByGang: true, Ace: a.Id)).ToList(),
            AcesAlive = aces.Skip(2).Select(a => a.Id).ToList(),
            ThirdParties =
            {
                (ThirdParty.Hunters, Factions.Shipped.All.FirstOrDefault(f => f.Kind == FactionKind.SecurityCompany)?.Id),
                (ThirdParty.Rival, aces.FirstOrDefault()?.Gang),
                (ThirdParty.Support, contract.EmployerFaction),
            },
        };
        var ending = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 388f, result);
        if (_career.CompleteSortie(contract, result) is { } outcome)
        {
            ShowDebrief(new CareerDebriefReturn(contract, ending, outcome));
        }
    }

    // A list row of a page still drawn here: the rivals' cells, the picker's wide table row, else the chrome's own.
    private void ComposeListRow(OriginalRow row, bool focused, BoardLayers layers)
    {
        var ink = row.Enabled ? BoardInk.Row : BoardInk.Detail;
        if (row.Label.Contains('\t', StringComparison.Ordinal) && row.Key.StartsWith(RivalRowPrefix, StringComparison.Ordinal))
        {
            _chrome.Mark(row, focused, layers);
            AceCells(layers, row.Label, row.X + 2f, row.Y + 4f, row.Width - 4f, ink);
            return;
        }

        if (row.Label.Contains('\t', StringComparison.Ordinal) && row.Key.StartsWith(PickRowPrefix, StringComparison.Ordinal))
        {
            _chrome.Mark(row, focused, layers);
            TableRow(layers, row.Label, row.X + 2f, row.Y + 2f, row.Width - 4f, ink, wide: true);
            return;
        }

        _chrome.ComposeListRow(row, focused, layers);
    }
}
