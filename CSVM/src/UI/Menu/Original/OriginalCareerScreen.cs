using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;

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
    public const string GangRowPrefix = "CR_GANG_";
    public const string NameKey = "CR_E_NAME";
    public const string StartKey = "CR_START";
    public const string RosterBackKey = "CR_BACK";
    public const string ContractsKey = "CB_CONTRACTS";
    public const string HangarKey = "CB_HANGAR";
    public const string LedgerKey = "CB_LEDGER";
    public const string ReputationKey = "CL_REPUTATION";

    /// <summary>A faction's row on the Reputation page, indexed in <see cref="CareerReputationPage.Met"/>'s order.</summary>
    public const string StandingRowPrefix = "CN_STANDING_";

    /// <summary>A rivals' table row on the Reputation page, indexed in <see cref="CareerReputationPage.RivalRows"/>'s order.</summary>
    public const string RivalRowPrefix = "CN_RIVAL_";

    /// <summary>The Reputation page's rivals' list key; its standing table scrolls under <see cref="ListKey"/>.</summary>
    public const string RivalListKey = "CN_RIVALS";
    public const string PortKey = "CB_PORT";
    public const string WaitKey = "CB_WAIT";
    public const string SkipKey = "CB_SKIP";

    /// <summary>The bridge's row that flies the pending event sortie (B16), under the skip row.</summary>
    public const string EventSortieKey = "CB_EVENT_SORTIE";
    public const string ScuttleKey = "CB_SCUTTLE";
    public const string BridgeBackKey = "CB_BACK";
    public const string OfferRowPrefix = "CC_OFFER_";
    public const string FlyKey = "CC_FLY";
    public const string AbandonKey = "CC_ABANDON";
    public const string AcceptKey = "CC_ACCEPT";

    /// <summary>A negotiation term's minus row on the contract page, indexed Fee, Salvage, Expenses, No questions.</summary>
    public const string LessRowPrefix = "CC_LESS_";

    /// <summary>A negotiation term's plus row, indexed as <see cref="LessRowPrefix"/>.</summary>
    public const string MoreRowPrefix = "CC_MORE_";
    public const string RefitRowPrefix = "CH_REFIT_";
    public const string QueueRowPrefix = "CH_QUEUE_";
    public const string UpRowPrefix = "CH_UP_";
    public const string FirstRowPrefix = "CH_FIRST_";
    public const string QueueAllKey = "CH_ALL";
    public const string ShelfRowPrefix = "CS_SHELF_";
    public const string TradeRowPrefix = "CS_TRADE_";
    public const string PortPageKey = "CS_PAGE";
    public const string PageBackKey = "CP_BACK";
    public const string SalvageTakePrefix = "CV_TAKE_";
    public const string SalvageSellPrefix = "CV_SELL_";
    public const string SalvageDoneKey = "CV_DONE";
    public const string CrewKey = "CB_CREW";
    public const string FireRowPrefix = "CW_FIRE_";

    /// <summary>A pilot's raise row, indexed by crew index times four plus the <see cref="PilotSkill"/>.</summary>
    public const string RaiseRowPrefix = "CW_RAISE_";
    public const string HireRowPrefix = "CW_HIRE_";
    public const string CrewPageKey = "CW_PAGE";

    /// <summary>An Articles choice on the crew page, indexed by <see cref="ArticlesMode"/>.</summary>
    public const string ArticlesRowPrefix = "CW_ARTICLES_";
    public const string PickRowPrefix = "CF_PLANE_";
    public const string PickBackKey = "CF_BACK";
    public const string MapKey = "CB_MAP";

    /// <summary>A port's pin on the map page, indexed in <see cref="CareerPorts.All"/>'s order.</summary>
    public const string PortRowPrefix = "CM_PORT_";
    public const string TravelKey = "CM_TRAVEL";

    /// <summary>A module's upgrade row on the port's zeppelin page, indexed by <see cref="ZeppelinModule"/>.</summary>
    public const string ModuleRowPrefix = "CZ_MODULE_";
    public const string CellsYardKey = "CZ_CELLS_YARD";
    public const string CellsQueueKey = "CZ_CELLS_QUEUE";

    /// <summary>The scrolled table's list key: the market's or the sale's, or the plane picker's.</summary>
    public const string ListKey = "CR_LIST";

    /// <summary>The scrapbook page every career screen is drawn on.</summary>
    public const string Background = "SB_BackGround.jpg";

    /// <summary>The <c>--menu=</c> aid value of the career screens (<see cref="Pose"/>).</summary>
    public const string Aid = "career";

    private const int ListedGangs = 8;
    private const int ListedEntries = 14;
    private const int ListedShelf = 16;
    private const int ListedRockets = 9;

    // The plane picker's window, its rows spanning the spread above the book's foot.
    private const int ListedPicks = 12;
    private const float PickWidth = 660f;

    // A table row's leading count column and its right-aligned last column, the market's price.
    // The picker's rows lead with the plane's name and end on its state, so both run wider.
    private const float CountColumn = 34f;
    private const float PriceColumn = 84f;
    private const float PickNameColumn = 200f;
    private const float PickStateColumn = 260f;

    // Salvage lines a page lists, which stay clear of the DONE plaque; the pool is dearest first.
    private const int ListedSalvage = 10;
    private const float FallbackPlaqueWidth = 162f;
    private const float FallbackPlaqueHeight = 28f;

    // The left page: a heading, then lines or list rows at one pitch. The right page: a heading,
    // its lines, and a plaque column down its lower half.
    private const float LeftX = 80f;
    private const float RightX = 440f;
    private const float HeadingY = 82f;
    private const float BodyTop = 130f;
    private const float LinePitch = 24f;
    private const float ListTop = BodyTop + LinePitch;
    private const float RowWidth = 300f;
    private const float RowHeight = 22f;

    // The zeppelin page's tighter pitch: nine modules and the two cell rows end above the plaques.
    private const float ZeppelinRowHeight = 20f;
    private const float PlaqueX = 520f;
    private const float PlaqueTop = 260f;
    private const float PlaquePitch = 40f;
    private const float BoxWidth = 220f;
    private const float BoxHeight = 22f;

    // The hangar page's REFIT column, right of each plane's name row on the left page.
    private const float RefitX = 300f;
    private const float RefitWidth = 80f;

    // Each hangar plane's block: the name, two lines, then the queue row, UP, FIRST and the queue's word.
    // Packed so five planes fit the page.
    private const float PlanePitch = 74f;
    private const float StateLineDrop = 20f;
    private const float YardLineDrop = 36f;
    private const float QueueRowDrop = 51f;
    private const float QueueWidth = 70f;
    private const float UpWidth = 40f;
    private const float FirstWidth = 56f;

    // The crew page. Each member's block runs down the left page: the name with FIRE at its right,
    // a pilot's four raise rows, then caption lines. The blocks scroll above the foot.
    // The right page lists the recruits, a HIRE row and two caption lines each, clear of the plaques.
    private const float FireX = 320f;
    private const float FireWidth = 60f;
    private const float RaiseWidth = 75f;
    private const float CaptionPitch = 16f;
    private const float BlockGap = 6f;
    private const float CrewFoot = 520f;
    private const float HireWidth = 60f;
    private const float RecruitTop = BodyTop + LinePitch;
    private const float RecruitPitch = 54f;
    private const int ListedRecruits = 4;

    // The Articles under the recruits, below MORE: a caption, the three choices in a row, then what is signed.
    private const float ArticlesTop = 424f;
    private const float ArticlesWidth = 90f;
    private const float ArticlesPitch = 96f;

    // The morale cell on a member's name row, right-aligned against FIRE.
    private const float MoraleWidth = 120f;

    // The Reputation page: the heat lines, then the standing table down the left page and the rivals'
    // table down the right. Each window ends clear of its count line above the paper's foot.
    private const float StandingTop = BodyTop + 82f;
    private const int ListedStanding = 13;
    private const int ListedRivals = 17;

    // The map page's TRAVEL and BACK, right-aligned in the Atlantic, and its status lines above them.
    private const float AtlanticRight = 776f;
    private const float TravelY = 432f;
    private const float AtlanticWidth = 216f;
    private const float PinFocus = 9f;

    // The zeppelin's run on the map after TRAVEL: seconds per day of the trip, within a floor and a
    // ceiling. Provisional, the user to confirm.
    private const double VoyageSecondsPerDay = 0.4;
    private const double VoyageMinSeconds = 1.0;
    private const double VoyageMaxSeconds = 3.0;

    // The contract page's right page: the picked offer and its revealed items at the caption pitch.
    // Under them the points left and each term's minus and plus rows, above the ACCEPT plaque and
    // ACCEPT's refusal under ABANDON. Room for seven detail lines.
    private const float DetailPitch = 16f;
    private const float PointsY = 270f;
    private const float TermsTop = 288f;
    private const float TermButton = 24f;
    private const int AcceptSlot = 3;
    private const float AcceptRefusalY = 498f;

    // The board's offers: the head row, then the sides and the terms at the caption pitch.
    private const float OfferPitch = 60f;

    // The board's tag hangs under the offers from the left page's paper edge to the gutter. A long
    // reveal runs wider than a row.
    private const float TagLeft = 56f;
    private const float TagRight = 396f;

    // The cash and day tag over the top edge, above the scrapbook's cover and the map's sheet.
    private const float StatusX = 280f;
    private const float StatusY = 2f;
    private const float StatusWidth = 240f;
    private const float StatusHeight = 20f;

    // The port's sale page, which also settles the prizes, and its zeppelin page, indices into
    // PortPages, and the port's lines under the page plaque.
    private const int SellPage = 2;
    private const int ZeppelinPage = 3;
    private const float PortFootTop = 466f;

    // The refusals a page names for its greyed rows, under the port's lines on the port's pages.
    private const string DeckFull = "The hangar deck is full";
    private const string NoFlier = "No other plane could fly";
    private const string NoCash = "Not enough cash";
    private const string QueuedCells = "In the mechanic's queue";
    private const string NoMechanic = "No mechanic aboard";
    private const string QuartersFull = "The crew quarters are full";
    private const float RefusalTop = PortFootTop + (2f * LinePitch);

    // The zeppelin table's columns from the row's left: the level, the system, the days, and the
    // price against the row's right edge.
    private const float ZeppelinLevelColumn = 40f;
    private const float ZeppelinSystemColumn = 120f;
    private const float ZeppelinDaysColumn = 50f;
    private const float ZeppelinPriceColumn = 76f;

    // The rivals' table's ace columns, at the caption size so the four cells fit the row. The rank, the
    // name and the airframe stand from the row's left, the state against its right edge.
    private const float AceRankColumn = 26f;
    private const float AceNameColumn = 140f;
    private const float AceStateColumn = 58f;

    private static readonly float HeadingFont = ChromeType.Size(ChromeSize.Heading);
    private static readonly float BodyFont = ChromeType.Size(ChromeSize.Body);
    private static readonly float SmallFont = ChromeType.Size(ChromeSize.Caption);
    private static readonly BoardTint Black = new(0, 0, 0);

    // The aid's gangs, the first the one its pages open.
    private static readonly string[] AidGangs = { "Sample Gang", "Second Gang" };

    // The port's four pages, which its page plaque steps through, and the engine sizes' words. The
    // zeppelin's page is the port's last: the bridge's plaque column has no slot left on the paper.
    private static readonly string[] PortPages = { "AMMUNITION", "MARKET", "SELL", "ZEPPELIN" };
    private static readonly string[] EngineSizes = { "light", "medium", "heavy" };

    // The pilot skills in raise-row order, and their words on the crew page.
    private static readonly PilotSkill[] Skills = Enum.GetValues<PilotSkill>();
    private static readonly string[] SkillWords = { "Gun", "Air", "Nerve", "Team" };

    // The negotiation terms in row order.
    private static readonly string[] TermWords = { "Fee", "Salvage", "Expenses", "No questions" };

    // The Articles in row order, and an event's message box buttons for its three choices; two take the outer pair.
    private static readonly ArticlesMode[] ArticlesModes = Enum.GetValues<ArticlesMode>();
    private static readonly (string Key, string Layout)[] EventSlots =
    {
        (OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey),
        (OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey),
        (OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey),
    };

    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly BoardArt? _plaque;
    private readonly CampaignLayout _campaignLayout;
    private readonly Func<IReadOnlyList<int>> _captainPads;
    private readonly Action<int>? _refit;

    // The sortie FLY opened and its three boards, null outside them.
    private CareerSortieDraft? _sortie;
    private CareerBriefingPage? _briefing;
    private CareerFlightCheckPage? _check;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    // The new gang's name as typed so far.
    private string _draft = string.Empty;

    // The port page showing, an index into PortPages.
    private int _portPage;

    // The first crew member the crew page's scrolled list shows.
    private int _crewTop;

    // The first row a scrolled list shows: the market's or the sale's, the plane picker's or the standing table's.
    private int _listTop;

    // The first row the Reputation page's rivals' table shows.
    private int _rivalTop;

    // The flight check seat the plane picker seats a plane on.
    private int _pickSeat;

    // The map page's picked port, an index into CareerPorts.All, and the trip TRAVEL last made.
    private int? _mapPick;
    private Trip? _trip;

    // The trip being shown, already made: the zeppelin's run across the map while its days pass.
    // Null once it ends or a press skips it; a held one stands still for a screenshot aid.
    private Voyage? _voyage;

    // The contract page's picked offer, by id so a board change drops it, and the points spent on it.
    private int? _offerPick;
    private Negotiation _terms;

    // The found plane whose KEEP IT, the deck full, has the sale page ask which gang plane to sell.
    private int? _keeping;

    /// <summary>The career screens over <paramref name="career"/>, drawn with
    /// <paramref name="layout"/>'s paper plaque strip, calling back into <paramref name="host"/>.
    /// A sortie's captain flies on <paramref name="captainPads"/>, none by default. The hangar page's
    /// REFIT opens the plane's hangar through <paramref name="refit"/>; null builds no REFIT.</summary>
    public OriginalCareerScreen(
        CareerFeature career, MenuLayout layout, IOriginalScreenHost host, Func<IReadOnlyList<int>>? captainPads = null, Action<int>? refit = null)
    {
        _refit = refit;
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ArgumentNullException.ThrowIfNull(layout);
        var plaqueRow = layout.Screen("FlightCheck")?.Widget("FC_B_CHANGEPLANE");
        _plaque = plaqueRow is { Art.Count: > 0 }
            ? new BoardArt(BoardArtLibrary.Ui, plaqueRow.Art[0], plaqueRow.Frames)
            : null;
        _campaignLayout = CampaignLayout.Over(layout);
        _captainPads = captainPads ?? (() => Array.Empty<int>());
    }

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft => _draft;

    /// <summary>The campaign board a sortie screen wears, which picks its palette; null elsewhere.</summary>
    public CampaignScreen? Board => Page?.Screen;

    /// <summary>The sortie being readied, null outside its three boards.</summary>
    public CareerSortieDraft? Sortie => _sortie;

    /// <summary>Whether seat 0's typed characters feed the name box.</summary>
    internal bool CapturingText =>
        _host.Screen == OriginalScreen.CareerRoster && !_host.DialogOpen && _host.FocusedKey == NameKey;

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

    /// <summary>Whether <paramref name="aid"/> is a <c>--menu=career[:page]</c> value, whose career
    /// store must be a scratch one.</summary>
    public static bool IsAid(string? aid) => aid == Aid || (aid?.StartsWith(Aid + ":", StringComparison.Ordinal) ?? false);

    /// <summary>Opens the gang roster, the career's door from the main menu.</summary>
    public void Open()
    {
        _career.Close();
        _draft = string.Empty;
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
                var shown = state.Voyage.Board.Offers.MaxBy(o => Modifiers(state, o) is var m ? m.Hidden + (m.Weather != null ? 10 : 0) : 0)!;
                (_offerPick, _terms) = (shown.Id, new Negotiation(1, 0, 0));

                // C23: its employer disliked, so the board and THE JOB show the tier and what it does to the terms.
                state.Standing.Change(shown.EmployerFaction, -30);
                _host.Open(OriginalScreen.CareerContracts);

                // The other offer with the most hidden focused, so its tag hangs on its pin under the board.
                var other = state.Voyage.Board.Offers.Where(o => o != shown).MaxBy(o => Modifiers(state, o).Hidden)!;
                _host.FocusKey(OfferRowPrefix + state.Voyage.Board.Offers.ToList().IndexOf(other).ToString(CultureInfo.InvariantCulture));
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
                _refit?.Invoke(0);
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
                (_portPage, _listTop) = (page == "market" ? 1 : 0, 0);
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
                _mapPick = CareerPorts.All.ToList().FindIndex(p => p.Id == "hollywood");
                _host.FocusKey(PortRowPrefix + _mapPick.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case "voyage":
                // TRAVEL to Hollywood, its run held halfway across the map.
                OpenMap();
                _mapPick = CareerPorts.All.ToList().FindIndex(p => p.Id == "hollywood");
                _host.FocusKey(TravelKey);
                Activate(new OriginalRow(TravelKey, "TRAVEL", OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
                _voyage = _voyage is { } run ? run with { Held = true, Elapsed = run.Seconds / 2 } : null;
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
                (_portPage, _listTop) = (ZeppelinPage, 0);

                // The radio room focused, so its tag shows what it does and what an upgrade costs.
                _host.FocusKey(ModuleRowPrefix + ((int)ZeppelinModule.RadioRoom).ToString(CultureInfo.InvariantCulture));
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
                    (_portPage, _listTop, _keeping) = (SellPage, 0, null);
                    _host.FocusKey(TradeRowPrefix + "1");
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
                (_portPage, _listTop, _keeping) = (SellPage, 0, null);
                _host.FocusKey(TradeRowPrefix + ((3 * state.Spoils.Captives.Count) - 2).ToString(CultureInfo.InvariantCulture));
                break;
            case "crew":
            case "crew-scrolled":
                // Every kind of line. The starting pilot has a trait and just the experience to raise
                // its lowest skill. A badly hurt pilot has two traits. The week's pool is whole.
                var pilot = state.Hands.Crew.First(c => c.IsPilot);
                int lowest = Skills.Min(s => pilot[s]);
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

                _ = CrewWindow(state, out int end);
                _crewTop = page == "crew-scrolled" ? end : 0;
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
                _host.FocusKey(ArticlesRowPrefix + ((int)ArticlesMode.Shares).ToString(CultureInfo.InvariantCulture));
                break;
            default:
                Open();
                _draft = "New Gang";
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

        var state = _career.Current;
        switch (_host.Screen)
        {
            case OriginalScreen.CareerRoster:
                var gangs = _career.Careers.Take(ListedGangs).ToList();
                for (int i = 0; i < gangs.Count; i++)
                {
                    rows.Add(ListRow(GangRowPrefix, i, gangs[i] + (_career.IsFinished(gangs[i]) ? " (finished)" : string.Empty), LeftX, BodyTop + (i * LinePitch)));
                }

                rows.Add(new OriginalRow(NameKey, _draft, OriginalRowKind.TextField, RightX, BodyTop + LinePitch,
                    BoxWidth, BoxHeight, true, 0, null));
                rows.Add(Plaque(StartKey, "START", 0, _career.NameRefusal(_draft) == null));
                rows.Add(Corner(RosterBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerBridge when state != null:
                // The skip to the next event heads the right page, above the plaques and WAIT A DAY.
                rows.Add(new OriginalRow(SkipKey, state.Finished ? CareerFeature.Over.ToUpperInvariant() : SkipLabel(state.NextEvent()),
                    OriginalRowKind.ListRow, RightX, BodyTop, RowWidth, RowHeight, !state.Finished, 0, null));

                // B16: a pending event sortie flies from its own row, live while nothing else waits; the camera plane rides a contract.
                if (state.Jobs.PendingEventSortie is { } sortie and not EventSortieKind.CameraPlane)
                {
                    bool free = state is { Jobs.PendingDefence: null, Jobs.PendingEvent: null, Finished: false } && (state.Jobs.ActiveContract == null || state.Jobs.ActiveContract.Event == sortie);
                    rows.Add(new OriginalRow(EventSortieKey, "FLY THE EVENT: " + Words(sortie).ToUpperInvariant(), OriginalRowKind.ListRow,
                        RightX, BodyTop + LinePitch, RowWidth, RowHeight, free, 0, null));
                }

                rows.Add(Plaque(MapKey, "MAP", -2));
                rows.Add(Plaque(ContractsKey, "CONTRACTS", -1));
                rows.Add(Plaque(HangarKey, "HANGAR", 0));
                rows.Add(Plaque(CrewKey, "CREW", 1));
                rows.Add(Plaque(PortKey, "PORT", 2));
                rows.Add(Plaque(LedgerKey, "LEDGER", 3));
                rows.Add(Plaque(WaitKey, "WAIT A DAY", 4, state is { Jobs.PendingDefence: null, Jobs.PendingEvent: null, Finished: false }));
                rows.Add(Plaque(ScuttleKey, "SCUTTLE", 5));
                rows.Add(Corner(BridgeBackKey, "MAIN MENU", right: true));
                break;
            case OriginalScreen.CareerMap when state != null:
                // Each port's pin is its row, so the pointer hits it and keys walk the pins by place.
                for (int i = 0; i < CareerPorts.All.Count; i++)
                {
                    var (x, y, width, height) = CareerMapPage.PinBox(CareerPorts.All[i]);
                    rows.Add(new OriginalRow(PortRowPrefix + i.ToString(CultureInfo.InvariantCulture), CareerPorts.All[i].Name,
                        OriginalRowKind.ListRow, x, y, width, height, true, 0, null));
                }

                var travel = Plaque(TravelKey, "TRAVEL", 0, _mapPick is { } pick && state.Voyage.TripQuote(CareerPorts.All[pick].Id).Refusal == null);
                rows.Add(travel with { X = AtlanticRight - travel.Width, Y = TravelY });
                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerContracts when state != null:
                for (int i = 0; i < state.Voyage.Board.Offers.Count; i++)
                {
                    rows.Add(ListRow(OfferRowPrefix, i, BoardHead(state, state.Voyage.Board.Offers[i]), LeftX, BodyTop + (i * OfferPitch),
                        state.Jobs.ActiveContract == null));
                }

                // The picked offer's four terms on the right page, each a minus and a plus row.
                for (int t = 0; Picked(state) is { } bargain && t < TermWords.Length; t++)
                {
                    float y = TermsTop + (t * RowHeight);
                    rows.Add(ListRow(LessRowPrefix, t, "-", RightX, y, Term(_terms, t) > 0) with { Width = TermButton });
                    rows.Add(ListRow(MoreRowPrefix, t, "+", RightX + TermButton + 4f, y, _terms.Points < state.Jobs.NegotiationPointsFor(bargain)) with { Width = TermButton });
                }

                rows.Add(Plaque(AcceptKey, "ACCEPT", AcceptSlot, Picked(state) != null && AcceptRefusal(state) == null));
                rows.Add(Plaque(FlyKey, "FLY", AcceptSlot + 1, state.Jobs.CanFlyContract));
                rows.Add(Plaque(AbandonKey, "ABANDON", AcceptSlot + 2, state.Jobs.ActiveContract != null));
                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerHangar when state != null:
                // REFIT opens the plane's hangar; QUEUE (DROP), UP and FIRST work the mechanic's queue.
                // Down off the last plane's lowest live row reaches QUEUE ALL in the lower left corner, else
                // BACK, since a press across a pair wraps.
                bool all = Enumerable.Range(0, state.Planes.Count).Any(state.Workshop.CanQueueRepair);
                string foot = all ? QueueAllKey : PageBackKey;
                for (int i = 0; i < state.Planes.Count; i++)
                {
                    var plane = state.Planes[i];
                    float y = BodyTop + (i * PlanePitch);
                    bool last = i == state.Planes.Count - 1;
                    bool queued = state.Workshop.QueuedForRepair(i);
                    bool queueLive = queued || state.Workshop.CanQueueRepair(i);
                    if (_refit != null)
                    {
                        rows.Add(ListRow(RefitRowPrefix, i, "REFIT", RefitX, y) with { Width = RefitWidth, DownTo = last && !queueLive ? foot : null });
                    }

                    string? queueDown = last ? foot : null;
                    var queue = ListRow(QueueRowPrefix, i, queued ? "DROP" : "QUEUE", LeftX, y + QueueRowDrop, queueLive);
                    rows.Add(queue with { Width = QueueWidth, DownTo = queueDown });
                    bool up = state.Workshop.Shop.Count > 0 && plane.InShop && state.Workshop.Shop[0].Plane != plane.Build.Name;
                    rows.Add(ListRow(UpRowPrefix, i, "UP", LeftX + QueueWidth, y + QueueRowDrop, up) with { Width = UpWidth, DownTo = queueDown });
                    rows.Add(ListRow(FirstRowPrefix, i, "FIRST", LeftX + QueueWidth + UpWidth, y + QueueRowDrop, up) with { Width = FirstWidth, DownTo = queueDown });
                }

                rows.Add(Corner(QueueAllKey, "QUEUE ALL", right: false, all));
                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerLedger when state != null:
                rows.Add(Plaque(ReputationKey, "REPUTATION", 0));
                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerReputation when state != null:
                // Every standing and rival line is a row, so keys walk them and a walk off a window's end scrolls it.
                var met = CareerReputationPage.Met(state);
                foreach (int i in Shown(ref _listTop, met.Count, ListedStanding))
                {
                    rows.Add(ListRow(StandingRowPrefix, i, CareerReputationPage.Cells(state, met[i]), LeftX, StandingTop + ((i - _listTop) * RowHeight)));
                }

                var rivals = CareerReputationPage.RivalRows(state, _career.AirframeLabel);
                foreach (int i in Shown(ref _rivalTop, rivals.Count, ListedRivals))
                {
                    rows.Add(ListRow(RivalRowPrefix, i, rivals[i], RightX, BodyTop + ((i - _rivalTop) * RowHeight)));
                }

                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerPort when state != null && _portPage == ZeppelinPage:
                // The modules' upgrades and the wrecked cells' repairs, each a table row on the left page.
                var yard = ZeppelinRows(state);
                for (int i = 0; i < yard.Count; i++)
                {
                    rows.Add(new OriginalRow(yard[i].Key, yard[i].Text, OriginalRowKind.ListRow, LeftX, ListTop + (i * ZeppelinRowHeight),
                        RowWidth, ZeppelinRowHeight, yard[i].Why == null, 0, null));
                }

                rows.Add(Plaque(PortPageKey, PortPages[0], 3));
                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerPort when state != null && _portPage > 0:
                // The market's or the sale's table down the left page, the window of it that shows.
                var trade = TradeLines(state);
                foreach (int i in Shown(trade.Count, ListedShelf))
                {
                    rows.Add(ListRow(TradeRowPrefix, i, trade[i].Text, LeftX, ListTop + ((i - _listTop) * RowHeight), trade[i].Why == null));
                }

                rows.Add(Plaque(PortPageKey, PortPages[(_portPage + 1) % PortPages.Length], 3));
                rows.Add(Corner(PageBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerPlanePick when state != null && _sortie != null:
                // Every gang plane across the spread, a fit one pickable; BACK keeps the seat's plane.
                foreach (int i in Shown(state.Planes.Count, ListedPicks))
                {
                    rows.Add(ListRow(PickRowPrefix, i, PickText(state, i), LeftX, ListTop + ((i - _listTop) * RowHeight),
                        _sortie.CanSeatPlane(i)) with
                    { Width = PickWidth });
                }

                rows.Add(Corner(PickBackKey, "BACK", right: true));
                break;
            case OriginalScreen.CareerPort when state != null:
                // Rounds down the left page, rockets down the right, packed at the row height so four
                // calibres' sixteen lines fit.
                var shelf = ShelfLines(state);
                int rounds = shelf.Count(s => s.Rounds != null);
                for (int i = 0; i < shelf.Count; i++)
                {
                    bool left = i < rounds;
                    rows.Add(ListRow(ShelfRowPrefix, i, ShelfText(state, shelf[i]), left ? LeftX : RightX,
                        ListTop + ((left ? i : i - rounds) * RowHeight), Price(state, shelf[i]) <= state.Ledger.Cash));
                }

                rows.Add(Plaque(PortPageKey, PortPages[1], 3));
                rows.Add(Corner(PageBackKey, "BACK", right: true));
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

                rows.Add(Plaque(SalvageDoneKey, "DONE", 4));
                break;
            case OriginalScreen.CareerCrew when state != null:
                // FIRE right of each name but the captain's, a pilot's raise rows under it, live when
                // the banked experience covers the point. The recruits' HIRE rows on the right page.
                var crew = CrewWindow(state, out int crewLast);
                foreach (var (i, y) in crew)
                {
                    var member = state.Hands.Crew[i];
                    if (member.Role != CrewRole.Captain)
                    {
                        rows.Add(ListRow(FireRowPrefix, i, "FIRE", FireX, y) with { Width = FireWidth });
                    }

                    for (int s = 0; member.IsPilot && s < Skills.Length; s++)
                    {
                        string label = string.Format(CultureInfo.InvariantCulture, "{0} {1}", SkillWords[s], member[Skills[s]]);
                        rows.Add(ListRow(RaiseRowPrefix, (i * Skills.Length) + s, label, LeftX + (s * RaiseWidth), y + RowHeight,
                            RaiseCost(state, member, Skills[s]) is { } cost && cost <= member.Experience) with
                        { Width = RaiseWidth });
                    }
                }

                var candidates = state.Voyage.Recruits.Candidates;
                for (int i = 0; i < Math.Min(candidates.Count, ListedRecruits); i++)
                {
                    rows.Add(ListRow(HireRowPrefix, i, "HIRE", RightX, RecruitTop + (i * RecruitPitch), HireRefusal(state, candidates[i]) == null)
                        with
                    { Width = HireWidth });
                }

                foreach (var mode in ArticlesModes)
                {
                    rows.Add(ListRow(ArticlesRowPrefix, (int)mode, mode.ToString().ToUpperInvariant(), RightX + ((int)mode * ArticlesPitch), ArticlesTop + CaptionPitch)
                        with
                    { Width = ArticlesWidth });
                }

                // MORE scrolls the list on for keys and pads, as the wheel does for the pointer.
                if (crewLast > 0)
                {
                    rows.Add(Plaque(CrewPageKey, "MORE", 3));
                }

                rows.Add(Corner(PageBackKey, "BACK", right: true));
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
        else if (Page == null && _host.Screen == OriginalScreen.CareerCrew && _career.Current is { } state)
        {
            // The crew scrolls a member at a time; its last top is where the last member just fits.
            _ = CrewWindow(state, out int last);
            float height = CrewFoot - BodyTop;
            var window = new ListWindow(LeftX, BodyTop, RightX - LeftX - 20f, height, RightX - 20f, BodyTop, 0f, 0f, BodyTop, height,
                state.Hands.Crew.Count, state.Hands.Crew.Count - last, Math.Min(_crewTop, last));
            lists.Add(new OriginalList(ListKey, window, top => _crewTop = top));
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
        EndVoyage();
        if (OriginalWidgets.Indexed(row.Key, GangRowPrefix) is { } gang)
        {
            if (gang < _career.Careers.Count && _career.Open(_career.Careers[gang]))
            {
                // A pool left unpicked at a quit waits for its picks.
                OpenBridgeOrSalvage();
            }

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

        if (OriginalWidgets.Indexed(row.Key, FireRowPrefix) is { } fire)
        {
            AskFire(fire);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, RaiseRowPrefix) is { } raise && _career.Current is { } training
            && raise / Skills.Length < training.Hands.Crew.Count)
        {
            _career.RaiseSkill(training.Hands.Crew[raise / Skills.Length].Id, Skills[raise % Skills.Length]);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, ArticlesRowPrefix) is { } articles && articles < ArticlesModes.Length)
        {
            _career.SetArticles(ArticlesModes[articles]);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, HireRowPrefix) is { } hire && _career.Current is { } hiring)
        {
            // Read afresh: a save or load rerolls the pool's candidates as new objects.
            if (hiring.Voyage.Recruits.Candidates.ElementAtOrDefault(hire) is { } candidate)
            {
                _career.Hire(candidate);
            }

            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, OfferRowPrefix) is { } offer && _career.Current is { } withBoard)
        {
            // Picking another offer starts its negotiation afresh; ACCEPT takes it.
            if (offer < withBoard.Voyage.Board.Offers.Count && withBoard.Voyage.Board.Offers[offer].Id != _offerPick)
            {
                (_offerPick, _terms) = (withBoard.Voyage.Board.Offers[offer].Id, Negotiation.None);
            }

            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, LessRowPrefix) is { } less && less < TermWords.Length && Term(_terms, less) > 0)
        {
            _terms = Spend(_terms, less, -1);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, MoreRowPrefix) is { } more && more < TermWords.Length && _career.Current is { } bargaining
            && Picked(bargaining) is { } haggled && _terms.Points < bargaining.Jobs.NegotiationPointsFor(haggled))
        {
            _terms = Spend(_terms, more, 1);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, ShelfRowPrefix) is { } item && _career.Current is { } withShelf)
        {
            var lines = ShelfLines(withShelf);
            if (item < lines.Count)
            {
                _ = lines[item].Rounds is { } line ? _career.BuyRounds(line, 1) : _career.BuyRockets(lines[item].Rocket!, 1);
            }

            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, TradeRowPrefix) is { } deal && _career.Current is { } trading)
        {
            var lines = TradeLines(trading);
            if (deal < lines.Count)
            {
                lines[deal].Act();
            }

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

        if (OriginalWidgets.Indexed(row.Key, RefitRowPrefix) is { } refit)
        {
            _refit?.Invoke(refit);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, QueueRowPrefix) is { } queued && _career.Current is { } shop && queued < shop.Planes.Count)
        {
            _ = shop.Workshop.QueuedForRepair(queued) ? _career.UnqueueRepair(queued) : _career.QueueRepair(queued);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, UpRowPrefix) is { } up)
        {
            _career.MoveRepairUp(up);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, FirstRowPrefix) is { } first)
        {
            _career.MoveRepairFirst(first);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, PortRowPrefix) is { } port && port < CareerPorts.All.Count)
        {
            (_mapPick, _trip) = (port, null);
            return null;
        }

        if (row.Key.StartsWith("CZ_", StringComparison.Ordinal) && _career.Current is { } moored)
        {
            ZeppelinRows(moored).Find(z => z.Key == row.Key).Act?.Invoke();
            return null;
        }

        switch (row.Key)
        {
            case StartKey:
                if (_career.Start(_draft))
                {
                    _draft = string.Empty;
                    OpenBridge();
                }

                break;
            case RosterBackKey:
            case BridgeBackKey:
                _career.Close();
                _host.Open(OriginalScreen.TopLevel);
                break;
            case ContractsKey:
                _host.Open(OriginalScreen.CareerContracts);
                break;
            case HangarKey:
                _host.Open(OriginalScreen.CareerHangar);
                break;
            case QueueAllKey:
                _career.QueueAllRepairs();
                break;
            case CrewKey:
                OpenCrew();
                break;
            case CrewPageKey when _career.Current is { } paged:
                int shown = CrewWindow(paged, out int last).Count;
                _crewTop = _crewTop >= last ? 0 : Math.Min(last, _crewTop + shown);
                break;
            case LedgerKey:
                _host.Open(OriginalScreen.CareerLedger);
                break;
            case ReputationKey:
                (_listTop, _rivalTop) = (0, 0);
                _host.Open(OriginalScreen.CareerReputation);
                break;
            case MapKey:
                OpenMap();
                break;
            case TravelKey when _mapPick is { } destination && _career.Current is { } travelling:
                // A trip made drops the pick, so the lines show the trip in its place once the
                // zeppelin's run ends. A refusal changes nothing, and the pick's lines already name it.
                var (from, day) = (travelling.Voyage.Moored, travelling.Day);
                if (_career.Travel(CareerPorts.All[destination].Id) is { Refusal: null } trip)
                {
                    (_trip, _mapPick) = (trip, null);
                    double seconds = Math.Clamp(trip.Days * VoyageSecondsPerDay, VoyageMinSeconds, VoyageMaxSeconds);
                    _voyage = new Voyage(from, travelling.Voyage.Moored, day, trip.Days, seconds);
                }

                break;
            case PortKey:
                (_portPage, _listTop, _keeping) = (0, 0, null);
                _host.Open(OriginalScreen.CareerPort);
                break;
            case PortPageKey:
                (_portPage, _listTop, _keeping) = ((_portPage + 1) % PortPages.Length, 0, null);
                break;
            case PickBackKey:
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case WaitKey:
                _career.Wait();
                AskEvent();
                break;
            case SkipKey when _career.TakeDefence():
                // A gang that cannot fly it lands on CONTRACTS, where ABANDON concedes the defence.
                if (_career.Current!.Jobs.CanFlyContract)
                {
                    OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                }
                else
                {
                    _host.Open(OriginalScreen.CareerContracts);
                }

                break;
            case SkipKey:
                _career.SkipToNextEvent();
                AskEvent();
                break;
            case EventSortieKey when _career.TakeEventSortie():
                // As the base defence: a gang that cannot fly it lands on CONTRACTS, where ABANDON declines it.
                if (_career.Current!.Jobs.CanFlyContract)
                {
                    OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                }
                else
                {
                    _host.Open(OriginalScreen.CareerContracts);
                }

                break;
            case ScuttleKey:
                AskScuttle();
                break;
            case AcceptKey when _career.Current is { } taking && Picked(taking) is { } picked:
                if (_career.Accept(picked.Id, _terms))
                {
                    (_offerPick, _terms) = (null, Negotiation.None);
                }

                break;
            case AbandonKey:
                _career.Abandon();
                break;
            case FlyKey:
                OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                break;
            case PageBackKey when _host.Screen == OriginalScreen.CareerReputation:
                _host.Open(OriginalScreen.CareerLedger);
                break;
            case PageBackKey:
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
        if (_voyage != null)
        {
            EndVoyage();
            return true;
        }

        switch (_host.Screen)
        {
            case OriginalScreen.CareerRoster:
            case OriginalScreen.CareerBridge:
                _career.Close();
                _host.Open(OriginalScreen.TopLevel);
                break;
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
            ComposeStatus(state, _voyage is { } run ? run.Day + (int)(run.Days * run.Share) : state.Day, layers);
        }

        if (Page is { } page)
        {
            ComposeSortie(page, rows, focus, layers);
            return;
        }

        layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, Background), 0f, 0f));
        switch (_host.Screen)
        {
            case OriginalScreen.CareerRoster:
                ComposeRoster(layers);
                break;
            case OriginalScreen.CareerBridge when state != null:
                ComposeBridge(state, layers);
                break;
            case OriginalScreen.CareerContracts when state != null:
                ComposeContracts(state, rows, focus, layers);
                break;
            case OriginalScreen.CareerHangar when state != null:
                ComposeHangar(state, layers);
                break;
            case OriginalScreen.CareerLedger when state != null:
                ComposeLedger(state, layers);
                break;
            case OriginalScreen.CareerReputation when state != null:
                ComposeReputation(state, rows, focus, layers);
                break;
            case OriginalScreen.CareerPort when state != null:
                ComposePort(state, rows, focus, layers);
                break;
            case OriginalScreen.CareerSalvage when state != null:
                ComposeSalvage(state, layers);
                break;
            case OriginalScreen.CareerCrew when state != null:
                ComposeCrew(state, rows, focus, layers);
                break;
            case OriginalScreen.CareerMap when state != null:
                ComposeMap(state, rows, focus, layers);
                break;
            case OriginalScreen.CareerPlanePick:
                Line(layers, _pickSeat == 0 ? "CAPTAIN'S PLANE" : string.Format(CultureInfo.InvariantCulture, "WINGMAN {0}'S PLANE", _pickSeat),
                    LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
                TableRow(layers, "Plane\tAirframe\tState", PickRowPrefix, LeftX + 2f, BodyTop, PickWidth - 4f, BoardInk.Detail);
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
                    ComposeBox(row, on, layers);
                    break;
                case OriginalRowKind.ListRow when OriginalWidgets.Indexed(row.Key, PortRowPrefix) is { } port:
                    // The map draws the pin; the focus rings it rather than marking the hit box.
                    if (on)
                    {
                        var (x, y) = CareerMapPage.PinAt(CareerPorts.All[port]);
                        layers.Fills.Add(_host.FocusMark(row) with { X = x - PinFocus, Y = y - PinFocus, Width = 2f * PinFocus, Height = 2f * PinFocus });
                    }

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
    public bool AdvanceVoyage(double seconds)
    {
        if (_voyage is not { Held: false } voyage || _host.Screen != OriginalScreen.CareerMap)
        {
            return false;
        }

        voyage.Elapsed += seconds;
        if (voyage.Elapsed >= voyage.Seconds)
        {
            EndVoyage();
        }

        return true;
    }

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

    /// <summary>An enum value as words: DebtPayment reads "Debt payment".</summary>
    internal static string Words(Enum category) => string.Concat((category ?? throw new ArgumentNullException(nameof(category))).ToString()
        .Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>Typed characters and Backspace into the name box.</summary>
    internal bool TypeText(MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (!CapturingText || (commands.Typed.Length == 0 && !commands.Erase))
        {
            return false;
        }

        foreach (char c in commands.Typed)
        {
            if (c is >= ' ' and < (char)127 && _draft.Length < CareerFeature.NameLimit)
            {
                _draft += c;
            }
        }

        if (commands.Erase && _draft.Length > 0)
        {
            _draft = _draft[..^1];
        }

        return true;
    }

    private static string Money(int amount) =>
        string.Format(CultureInfo.InvariantCulture, amount < 0 ? "-${0:N0}" : "${0:N0}", Math.Abs((long)amount));

    // A buy's refusal when cash does not cover price.
    private static string? Short(CareerState state, int price) => state.Ledger.CanAfford(price) ? null : NoCash;

    // Each refusal of a page's greyed rows once, on one red line at (x, y).
    private static void Refusals(BoardLayers layers, IEnumerable<string?> reasons, float x, float y)
    {
        var refused = reasons.OfType<string>().Distinct().ToList();
        if (refused.Count > 0)
        {
            Line(layers, string.Join(". ", refused), x, y, SmallFont, BoardInk.Alarm);
        }
    }

    // An offer in two lines, the job and fee then its terms, so neither crosses the book's gutter.
    private static string OfferHead(Contract c) => OfferHead(c, c.Threat, c.Fee);

    private static string OfferHead(Contract c, int threat, int fee) => string.Format(
        CultureInfo.InvariantCulture, "{0} {1}  {2}", CareerBriefing.Title(c.Job).ToUpperInvariant(), new string('*', threat), Money(fee));

    private static string OfferTerms(Contract c) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, until day {1}", c.Employer, c.ExpiresOn);

    // C23: the employer and the target by name, the employer's tier beside it where the tier changes the terms.
    private static string OfferSides(CareerState state, Contract c)
    {
        int tier = state.Standing.TierOf(c.EmployerFaction, state.Tunes);
        string employer = c.EmployerFaction == null ? string.Empty
            : FactionName(c.EmployerFaction) + (tier == Standing.Neutral ? string.Empty : " (" + CareerReputationPage.TierWords[tier] + ")");
        return c.TargetFaction == null ? employer : employer.Length == 0 ? "Against " + FactionName(c.TargetFaction) : employer + " vs " + FactionName(c.TargetFaction);
    }

    // C23: what the employer's tier did to the offer, the fee shown and the points counted already, and a trusted one's support.
    private static IEnumerable<string> StandingTerms(CareerState state, Contract c)
    {
        var t = state.Tunes;
        int tier = state.Standing.TierOf(c.EmployerFaction, t);
        var terms = new List<string>();
        if (t.StandingFeeFactors[tier] != 1.0)
        {
            terms.Add(string.Format(CultureInfo.InvariantCulture, "fee x{0:0.##}", t.StandingFeeFactors[tier]));
        }

        if (t.StandingNegotiationPoints[tier] is var points and not 0)
        {
            terms.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0} point{1}", points, Math.Abs(points) == 1 ? string.Empty : "s"));
        }

        if (tier == Standing.Trusted)
        {
            terms.Add("richer work");
        }

        if (terms.Count > 0)
        {
            yield return "Standing terms: " + string.Join(", ", terms);
        }

        if (c.Support)
        {
            yield return "A support flight joins the sortie";
        }
    }

    private static string FactionName(string id) => Factions.Shipped.Of(id)?.Name ?? id;

    // Why ACCEPT is refused, as CareerState.Accept refuses: the career over, a waiting prize, raiders or an event.
    private static string? AcceptRefusal(CareerState state) =>
        state.Finished ? CareerFeature.Over
        : state.Spoils.PrizePending ? "A captured prize waits: settle it at PORT, SELL."
        : state.Jobs.PendingDefence != null ? "Raiders are closing in!"
        : state.Jobs.PendingEvent != null ? "An event waits on the bridge."
        : null;

    private static int Term(Negotiation terms, int term) => term switch
    {
        0 => terms.Fee,
        1 => terms.Salvage,
        2 => terms.Expenses,
        _ => terms.NoQuestions,
    };

    private static Negotiation Spend(Negotiation terms, int term, int by) => term switch
    {
        0 => terms with { Fee = terms.Fee + by },
        1 => terms with { Salvage = terms.Salvage + by },
        2 => terms with { Expenses = terms.Expenses + by },
        _ => terms with { NoQuestions = terms.NoQuestions + by },
    };

    // What a term's points buy: the fee's rise, the extra picks, the share of the costs paid, the heat spared.
    private static string TermText(CareerState state, Contract c, Negotiation terms, int term) => string.Format(
        CultureInfo.InvariantCulture,
        "{0} {1}: {2}",
        TermWords[term],
        Term(terms, term),
        term switch
        {
            0 => "+" + Money(terms.FeeOf(c.Fee, state.Tunes) - c.Fee),
            1 => string.Format(CultureInfo.InvariantCulture, "+{0} pick(s)", terms.ExtraPicks(state.Tunes)),
            2 => string.Format(CultureInfo.InvariantCulture, "{0:0} % of the costs paid", terms.ExpensesShare(state.Tunes) * 100),
            _ => string.Format(CultureInfo.InvariantCulture, "{0:0} % less heat", (1 - terms.HeatShare(state.Tunes)) * 100),
        });

    // Plane index's state in two lines, its armour and parts then the queue's quote. Beside its queue
    // row stands its place in the queue, or why a plane needing repair cannot join it.
    private static (string State, string Repair, string Shop) PlaneText(CareerState state, int index)
    {
        var plane = state.Planes[index];
        int armour = Enum.GetValues<ArmourZone>().Sum(plane.ZoneArmour);
        int capacity = Enum.GetValues<ArmourZone>().Sum(plane.ZoneCapacity);
        var (cost, hours) = state.Workshop.ShopQuote(index);
        string parts = plane.DamagedParts == PlaneParts.None
            ? "guns and engine sound"
            : "damaged: " + plane.DamagedParts.ToString().Replace("Gun", "gun ", StringComparison.Ordinal).Replace("Engine", "engine", StringComparison.Ordinal);
        string repair = plane.NeedsRepair
            ? string.Format(CultureInfo.InvariantCulture, "repair {0}, {1} h", Money(cost), hours)
            : "nothing to repair";
        int place = state.Workshop.Shop.Select(j => j.Plane).ToList().IndexOf(plane.Build.Name);
        string shop = place >= 0
            ? string.Format(CultureInfo.InvariantCulture, "no. {0}, {1} h, {2}", place + 1, state.Workshop.ShopHoursLeft(index), state.Workshop.Shop[place].Repair ? Money(cost) : "refit")
            : plane.NeedsRepair ? state.Workshop.QueueRepairRefusal(index) ?? string.Empty
            : string.Empty;
        return (string.Format(CultureInfo.InvariantCulture, "armour {0}/{1}, {2}", armour, capacity, parts), repair, shop);
    }

    // The bridge's skip row, naming the event it skips to and the days: "SKIP TO PAYDAY (3 DAYS)".
    // Raiders closing in turn it into the base defence's flight check, a waiting event into its box.
    private static string SkipLabel(CareerEvent next)
    {
        if (next.Kind == CareerEventKind.BaseDefence)
        {
            return "FIGHT THE RAIDERS";
        }

        if (next.Kind == CareerEventKind.Event)
        {
            return "ANSWER THE EVENT";
        }

        string what = next.Kind switch
        {
            CareerEventKind.ShopDone => next.Plane.ToUpperInvariant() + " OUT OF SHOP",
            CareerEventKind.CaptainFit => "CAPTAIN FIT",
            CareerEventKind.UpgradeDone => "SHIPYARD DONE",
            CareerEventKind.BaseDefence => "RAIDERS",
            _ => "PAYDAY",
        };
        return string.Format(CultureInfo.InvariantCulture, "SKIP TO {0} ({1} DAY{2})", what, next.Days, next.Days == 1 ? string.Empty : "S");
    }

    // A plane's bridge line: ready or damaged when it can fly, else why it cannot.
    private static string PlaneStatus(PlaneInstance p) => p.Build.Name + (
        p.CanFly ? (p.NeedsRepair ? ", damaged" : ", ready")
        : p.InShop ? ", in the shop"
        : ", grounded");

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

    private static void Line(BoardLayers layers, string text, float x, float y, float size, BoardInk ink, bool bold = false) =>
        layers.Lines.Add(new BoardLine(text, x, y, 0f, size, ink, Bold: bold));

    // A table row from its three tab-separated cells, each kept on one line in its column. The
    // market leads with a narrow count and ends on the price; the picker leads with the plane's
    // name and ends on its state. The last cell stands against the row's right edge.
    private static void TableRow(BoardLayers layers, string label, string key, float x, float y, float width, BoardInk ink)
    {
        var cells = label.Split('\t');
        bool pick = key.StartsWith(PickRowPrefix, StringComparison.Ordinal);
        float lead = pick ? PickNameColumn : CountColumn;
        float last = pick ? PickStateColumn : PriceColumn;
        layers.Lines.Add(new BoardLine(cells[0], x, y, lead - 6f, BodyFont, ink, Justify: pick ? BoardJustify.Left : BoardJustify.Right) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[1], x + lead, y, width - lead - last - 6f, BodyFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[2], x + width - last, y, last, BodyFont, ink, Justify: BoardJustify.Right) { Marquee = true });
    }

    // A market or sale row's cells: the count (none for a plane), the name and the price.
    private static string Cells(int? count, string name, int price) =>
        string.Join('\t', count?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, name, Money(price));

    // Why a plane cannot fly, in the order its grounding is undone: the shop, the engine, then an
    // armoured zone shot through.
    private static string GroundedWhy(PlaneInstance p) =>
        p.InShop ? "in the shop"
        : p.Build.Engine == CustomPlaneDef.EngineNone ? "no engine"
        : p.DamagedParts.HasFlag(PlaneParts.Engine) ? "engine damaged"
        : "armour shot through";

    // What the port offers this gang: the week's specialist rounds in the calibres its planes
    // mount, then the week's rockets. Each list is capped to its page.
    private static List<(AmmoLine? Rounds, string? Rocket)> ShelfLines(CareerState state)
    {
        var calibres = state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().ToHashSet();
        var rounds = state.Voyage.Shelf.SpecialistStock.Where(p => p.Value >= PortShelf.RoundsPerLot && calibres.Contains(p.Key.Calibre)).Select(p => p.Key)
            .OrderBy(l => l.Calibre).ThenBy(l => l.Kind)
            .Select(l => ((AmmoLine?)l, (string?)null));
        var rockets = state.Voyage.Shelf.RocketStock.Where(p => p.Value > 0).Select(p => ((AmmoLine?)null, (string?)p.Key));
        return rounds.Take(ListedShelf).Concat(rockets.Take(ListedRockets)).ToList();
    }

    private static int Price(CareerState state, (AmmoLine? Rounds, string? Rocket) item) =>
        state.Market.BuyPrice(item.Rounds is { } line ? PortShelf.LotPrice(line, state.Tunes) : state.Tunes.RocketPrice(item.Rocket!));

    private static string GunName(GunStock guns) =>
        string.Format(CultureInfo.InvariantCulture, ".{0} gun{1}", HangarEconomy.Calibre(guns.Calibre), guns.Damaged ? ", damaged" : string.Empty);

    // An engine by its size, its tier among the three and the nitrous the upper three ids add.
    private static string EngineName(EngineStock engine) => string.Format(
        CultureInfo.InvariantCulture, "{0} engine {1}{2}{3}", EngineSizes.ElementAtOrDefault(engine.Size) ?? "?", (engine.Id % 3) + 1,
        engine.Id >= 3 ? " nitrous" : string.Empty, engine.Damaged ? ", damaged" : string.Empty);

    // What a point of skill costs a pilot, null at the top rating.
    private static int? RaiseCost(CareerState state, CrewMember pilot, PilotSkill skill) =>
        pilot[skill] < CrewMember.MaxSkill ? state.Tunes.SkillPointCosts[pilot[skill]] : null;

    private static string Record(CrewMember member) =>
        string.Format(CultureInfo.InvariantCulture, "sorties {0}, kills {1}", member.Sorties, member.Kills);

    private static string GroundLine(CrewMember member, int wage) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, skill {1}, {2} a week", member.Role, member.Skill, Money(wage));

    // A member's morale cell on the name row, none for the captain. A5's lines mark it when it costs the gang.
    // The marks are leaving at the next port, angry enough for a mutiny, or low and flying a step lower.
    private static (string Text, bool Marked)? MoraleCell(CareerState state, CrewMember member)
    {
        if (member.Role == CrewRole.Captain)
        {
            return null;
        }

        var t = state.Tunes;
        string mark = Articles.Leaves(member, t) ? ", leaving" : Articles.Angry(member, t) ? ", angry" : Articles.SkillPenalty(member, t) > 0 ? ", low" : string.Empty;
        return (string.Format(CultureInfo.InvariantCulture, "morale {0}{1}", member.Morale, mark), mark.Length > 0);
    }

    // The Articles line under the choices: those in force, and those signed with the day they take effect.
    private static string ArticlesLine(CareerState state) => state.Hands.ArticlesSigned is { } signed
        ? string.Format(CultureInfo.InvariantCulture, "{0} in force; {1} from payday, day {2}.", state.Hands.ArticlesMode, signed, state.NextPayday)
        : state.Hands.ArticlesMode + " in force." + (state.Day == 0 ? " A choice takes effect now." : string.Empty);

    // An Articles choice's tag: what it pays a hand and the wage bill it would make, none of which the page shows.
    private static string[] ArticlesTip(CareerState state, ArticlesMode mode)
    {
        var t = state.Tunes;
        string pay = mode switch
        {
            ArticlesMode.Shares => string.Format(CultureInfo.InvariantCulture, "No wage; {0:0.#} % of each fee and sale a hand", t.SharesShare * 100),
            ArticlesMode.Mixed => string.Format(CultureInfo.InvariantCulture, "{0:0} % of the wage and {1:0.#} % a hand", t.MixedWageShare * 100, t.MixedShare * 100),
            _ => "The full asking wage, no share",
        };
        return new[]
        {
            mode.ToString(),
            pay,
            string.Format(CultureInfo.InvariantCulture, "Greedy hands take x{0:0.##} of a share", t.GreedyShareFactor),
            string.Format(CultureInfo.InvariantCulture, "Wage bill {0} a week", Money(state.Hands.Crew.Sum(c => Articles.WageOf(c, mode, t)))),
        };
    }

    // A captive's tag: what it was, and what recruiting and releasing it do, which its rows do not say.
    private static string[] CaptiveTip(CareerState state, Captive captive, string name, string? flew)
    {
        var t = state.Tunes;
        bool ace = captive.Ace != null;
        var lines = new List<string>
        {
            name,
            ace ? "A rival's named ace" : captive.Rank == CaptiveRank.Pilot ? "A prize's captain" : "One of a prize's crew",
            string.Format(CultureInfo.InvariantCulture, "Recruit: a {0} at morale {1}", captive.Rank == CaptiveRank.Pilot ? "pilot" : "ground hand", t.CaptiveRecruitMorale),
            flew == null
                ? string.Format(CultureInfo.InvariantCulture, "Release: +{0} fame", t.CaptiveReleaseFame)
                : string.Format(CultureInfo.InvariantCulture, "Release: +{0} standing, +{1} fame", t.CaptiveReleaseStanding, t.CaptiveReleaseFame),
        };
        if (ace)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Grudge +{0} on a recruit, -{1} on a release", t.CaptiveRecruitGrudge, t.CaptiveReleaseGrudgeCut));
        }

        return lines.ToArray();
    }

    // A crew member's caption lines under the name, a pilot's under its raise rows. Each stays within
    // 42 characters, which the left page's 320 px holds at the caption size. The wage is the Articles' in force.
    private static List<string> CrewLines(CareerState state, CrewMember member)
    {
        var lines = new List<string>();
        int wage = Articles.WageOf(member, state.Hands.ArticlesMode, state.Tunes);
        switch (member.Role)
        {
            case CrewRole.Captain:
                lines.Add("Captain; " + Record(member));
                break;
            case CrewRole.Pilot:
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Pilot, {0} a week; {1}", Money(wage), Record(member)));
                var costs = Skills.Select(s => RaiseCost(state, member, s)?.ToString(CultureInfo.InvariantCulture) ?? "-");
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Exp {0}; a point costs {1}", member.Experience, string.Join(", ", costs)));
                lines.Add(member.Traits == PilotTraits.None ? "No traits" : member.Traits.ToString());
                break;
            default:
                lines.Add(GroundLine(member, wage));
                break;
        }

        if (!member.IsFit)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}, {1} day(s) left",
                member.Injury == InjuryState.Wounded ? "Wounded" : "Badly hurt", member.InjuryDaysLeft));
        }

        return lines;
    }

    // A recruit's two caption lines under the name: role, wage and a pilot's traits, then the skills.
    private static List<string> RecruitLines(CrewMember recruit)
    {
        if (!recruit.IsPilot)
        {
            return new List<string> { GroundLine(recruit, recruit.Wage) };
        }

        string traits = recruit.Traits == PilotTraits.None ? string.Empty : ", " + recruit.Traits;
        return new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Pilot, {0} a week{1}", Money(recruit.Wage), traits),
            string.Join(", ", Skills.Select((s, i) => string.Format(CultureInfo.InvariantCulture, "{0} {1}", SkillWords[i], recruit[s]))),
        };
    }

    // A crew member's block height: the name row, a pilot's raise row, the caption lines and the gap.
    private static float CrewBlock(CareerState state, CrewMember member) =>
        (member.IsPilot ? 2 * RowHeight : RowHeight) + (CrewLines(state, member).Count * CaptionPitch) + BlockGap;

    // A port's tag lines. The trip's refusal is left out while the raiders' line stands for it.
    private static List<string> PortTag(CareerState state, Port port)
    {
        var quote = state.Voyage.TripQuote(port.Id);
        var lines = new List<string> { port.Name, "Region: " + Words(port.Region) };
        if (quote.Days > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} day(s), fuel {1}", quote.Days, Money(quote.Fuel)));
        }

        lines.Add(string.Format(CultureInfo.InvariantCulture, "Threat floor {0}, shipyard {1}",
            state.Tunes.ThreatFloorOf(port.Region), port.Shipyard ? "yes" : "no"));
        if (quote.Refusal != null && state.Jobs.PendingDefence == null)
        {
            lines.Add(quote.Refusal);
        }

        return lines;
    }

    // The cash and the day on one paper tag over the top edge, alike on every career screen. The
    // day is the one a trip's run on the map has reached.
    private static void ComposeStatus(CareerState state, int day, BoardLayers layers)
    {
        // A finished career's every page says so in place of the cash, which nothing spends any more.
        string text = string.Format(CultureInfo.InvariantCulture, "Day {0}, week {1}    {2}", day, (day / CareerTunes.DaysPerWeek) + 1,
            state.Finished ? CareerFeature.Over : "Cash " + Money(state.Ledger.Cash));
        layers.Overlays.Add(new BoardPanel(
            new[]
            {
                new BoardFill(StatusX + 2f, StatusY + 2f, StatusWidth, StatusHeight, 0, 0, 0, 0.35f),
                new BoardFill(StatusX, StatusY, StatusWidth, StatusHeight, 236, 224, 192),
                new BoardFill(StatusX, StatusY, StatusWidth, StatusHeight, 84, 58, 38, Border: true),
            },
            Array.Empty<BoardPicture>(),
            new[]
            {
                new BoardLine(text, StatusX, BoardLine.InkCentredTop(StatusY, StatusHeight, SmallFont), StatusWidth, SmallFont, BoardInk.Row,
                    Justify: BoardJustify.Center, Bold: true, Colour: new BoardTint(40, 28, 20)),
            }));
    }

    // Why HIRE is refused for a recruit, or null: full quarters, then the fee past the cash.
    private static string? HireRefusal(CareerState state, CrewMember recruit) =>
        state.Hands.QuartersFull ? QuartersFull : state.Ledger.CanAfford(state.Hands.HireFee(recruit)) ? null : NoCash;

    // A zeppelin module's tag: its name, what it does with what it needs, and what the next level
    // changes in numbers. The row beside it already shows the level, days, price and refusal.
    private static string[] ModuleTip(CareerState state, ZeppelinModule module)
    {
        var t = state.Tunes;
        int now = state.Zeppelin.Level(module), next = now + 1;
        string Factor(IReadOnlyList<double> row) =>
            string.Format(CultureInfo.InvariantCulture, "x{0:0.##} to x{1:0.##}", CareerTunes.AtLevel(row, now), CareerTunes.AtLevel(row, next));
        string Count(IReadOnlyList<int> row, string what)
        {
            int a = CareerTunes.AtLevel(row, now), b = CareerTunes.AtLevel(row, next);
            return string.Format(CultureInfo.InvariantCulture, "+{0} {1}{2} ({3} to {4})", b - a, what, b - a == 1 ? string.Empty : "s", a, b);
        }

        string Reveal(int n) => n >= CareerTunes.RevealAll ? "every hidden item" : string.Format(CultureInfo.InvariantCulture, "{0} hidden item{1}", n, n == 1 ? string.Empty : "s");
        var (about, change) = module switch
        {
            ZeppelinModule.HangarDeck => (new[] { "Berths the gang's planes. A full deck", "refuses a bought or salvaged airframe." },
                Count(t.HangarDeckCaps, "plane")),
            ZeppelinModule.MachineShop => (new[] { "Multiplies the mechanics' work hours", "a day. It needs a mechanic aboard." },
                "Mechanics' hours " + Factor(t.MachineShopFactors)),
            ZeppelinModule.CrewQuarters => (new[] { "Crew bunks, the captain's included.", "Each level past 1 lifts payday morale." },
                Count(t.CrewQuartersCaps, "bunk") + string.Format(CultureInfo.InvariantCulture, "|+{0} morale a payday", t.MoralePerQuartersLevel)),
            ZeppelinModule.GunDeck => (new[] { "The broadside in a base defence.", "A gunner aims it; skill cuts scatter." },
                "Broadside fire " + Factor(t.GunDeckFactors)),
            ZeppelinModule.GasCells => (new[] { "Gas bag strength in a base defence.", "Wrecked cells halve the travel speed." },
                CareerTunes.AtLevel(t.GasCellsSealRates, next) > CareerTunes.AtLevel(t.GasCellsSealRates, now)
                    ? string.Format(CultureInfo.InvariantCulture, "Gas bags self-seal {0:0} hp a second", CareerTunes.AtLevel(t.GasCellsSealRates, next))
                    : "Gas bags' hp " + Factor(t.GasCellsHullFactors)),
            ZeppelinModule.Engines => (new[] { "Shorter trips, more fuel burnt a day.", "A navigator aboard cuts the days more." },
                "Trip days " + Factor(t.EngineDaysFactors) + "|Fuel a day " + Factor(t.EngineFuelFactors)),
            ZeppelinModule.RadioRoom => (new[]
            {
                "Negotiation points on every contract.",
                string.Format(CultureInfo.InvariantCulture, "Hidden items need a skill {0}+ operator.", t.RadioOperatorFullSkill),
            }, Count(t.RadioRoomNegotiationPoints, "negotiation point") + "|Reveals "
                + Reveal(CareerTunes.AtLevel(t.RadioRoomReveals, next))),
            ZeppelinModule.CargoHold => (new[] { "Holds captured crates; crates past it", "sell at once, for less." },
                Count(t.CargoHoldCaps, "crate")),
            _ => (new[] { "Holds captives for ransom; the rest", "are released." }, Count(t.BrigCaps, "captive")),
        };
        var lines = new List<string> { Words(module) };
        lines.AddRange(about);
        if (now < Zeppelin.MaxLevel)
        {
            lines.Add("Next level:");
            lines.AddRange(change.Split('|'));
            lines.Add(string.Format(CultureInfo.InvariantCulture, "+{0} upkeep a week", Money(t.UpkeepPerModuleLevel)));
        }

        return lines.ToArray();
    }

    // A zeppelin table row from its four tab-separated cells: the level, the system, the days and the
    // price. The numbers stand right-aligned in their columns.
    private static void ZeppelinCells(BoardLayers layers, string label, float x, float y, BoardInk ink, bool bold = false)
    {
        var cells = label.Split('\t');
        float size = bold ? SmallFont : BodyFont;
        layers.Lines.Add(new BoardLine(cells[0], x, y, ZeppelinLevelColumn, size, ink, Justify: BoardJustify.Right, Bold: bold));
        layers.Lines.Add(new BoardLine(cells[1], x + ZeppelinLevelColumn + 10f, y, ZeppelinSystemColumn, size, ink, Bold: bold) { Marquee = true });
        float days = ZeppelinLevelColumn + 10f + ZeppelinSystemColumn;
        layers.Lines.Add(new BoardLine(cells[2], x + days, y, ZeppelinDaysColumn, size, ink, Justify: BoardJustify.Right, Bold: bold));
        float price = RowWidth - 4f - ZeppelinPriceColumn;
        layers.Lines.Add(new BoardLine(cells[3], x + price, y, ZeppelinPriceColumn, size, ink, Justify: BoardJustify.Right, Bold: bold));
    }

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

    // The window of a scrolled table, its first row clamped to the list: the row indices it shows.
    private static IEnumerable<int> Shown(ref int top, int count, int window)
    {
        top = Math.Clamp(top, 0, Math.Max(0, count - window));
        return Enumerable.Range(top, Math.Min(window, count - top));
    }

    // A scrolled table's window of rows at (x, y), with no bar: the wheel and a walk off its end scroll it.
    private static ListWindow TableWindow(float x, float y, int count, int shown, int top) =>
        new(x, y, RowWidth, shown * RowHeight, x + RowWidth, y, 0f, 0f, y, shown * RowHeight, count, shown, Math.Clamp(top, 0, Math.Max(0, count - shown)));

    // The count line under a scrolled table at (x, y) while rows lie past its window.
    private static void Counted(BoardLayers layers, int top, int count, int shown, float x, float y)
    {
        if (count > shown)
        {
            top = Math.Clamp(top, 0, count - shown);
            Line(layers, string.Format(CultureInfo.InvariantCulture, "{0} to {1} of {2}; scroll for more.", top + 1, top + shown, count), x, y, SmallFont, BoardInk.Detail);
        }
    }

    private void ComposeRoster(BoardLayers layers)
    {
        Line(layers, "THE GANGS", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (_career.Careers.Count == 0)
        {
            Line(layers, "No gang flies yet.", LeftX, BodyTop, BodyFont, BoardInk.Detail);
        }

        Line(layers, "A NEW GANG", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "Name the gang:", RightX, BodyTop, SmallFont, BoardInk.Detail);
        if (_draft.Length > 0 && _career.NameRefusal(_draft) is { } refusal)
        {
            Line(layers, refusal, RightX, BodyTop + (LinePitch * 2.5f), SmallFont, BoardInk.Detail);
        }
    }

    private void ComposeBridge(CareerState state, BoardLayers layers)
    {
        Line(layers, state.Name.ToUpperInvariant(), LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var lines = new List<string>
        {
            "Debt " + Money(state.Ledger.Debt),
            state.Finished ? "No payday comes any more" : string.Format(CultureInfo.InvariantCulture, "Next payday: day {0}", state.NextPayday),
            state.Jobs.ActiveContract is { } active ? "Contract: " + OfferHead(active) : "No contract taken",
        };
        if (state.Jobs.ActiveContract is { } terms)
        {
            lines.Add(OfferTerms(terms));
        }

        if (state.Hands.CaptainDaysToFit > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Captain hurt: fit to fly in {0} day(s)", state.Hands.CaptainDaysToFit));
        }

        // B16: the camera plane has no row of its own, so it is named until a contract takes it.
        if (state.Jobs.PendingEventSortie == EventSortieKind.CameraPlane)
        {
            lines.Add("The studio's camera plane flies with the next contract");
        }

        lines.Add(string.Empty);
        lines.AddRange(state.Planes.Select(PlaneStatus));
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], LeftX, BodyTop + (i * LinePitch), BodyFont, BoardInk.Row);
        }

        // The career's end: the collectors' win with the hull down (CareerState.Finished).
        if (state.Finished)
        {
            Line(layers, "The collectors took the zeppelin.", LeftX, BodyTop + ((lines.Count + 1) * LinePitch), BodyFont, BoardInk.Alarm, bold: true);
            Line(layers, "The career is over; its pages stay to be read.", LeftX, BodyTop + ((lines.Count + 2) * LinePitch), SmallFont, BoardInk.Alarm);
        }

        Line(layers, "THE BRIDGE", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
    }

    // The board's head of an offer: the fee with the weather's share, the threat with what is revealed.
    private string BoardHead(CareerState state, Contract c)
    {
        var m = Modifiers(state, c);
        return OfferHead(c, m.Threat(c.Threat, state.Jobs.Reveals(m.Hidden), state.Tunes), m.Fee(c.Fee, state.Tunes));
    }

    // The offer's terms line, with its weather and night when it has them. The sides line names the
    // employer, so only a broker's kind is said.
    private string BoardTerms(CareerState state, Contract c)
    {
        var m = Modifiers(state, c);
        string expiry = (c.Employer == EmployerKind.Broker ? "Broker, until day " : "Until day ") + c.ExpiresOn.ToString(CultureInfo.InvariantCulture);
        return expiry + (m.Weather is { } w ? "; " + w.Label : string.Empty) + (m.Night ? "; Night" : string.Empty);
    }


    // Pure in the contract's seed, so rolled where shown and never saved.
    private ContractModifiers Modifiers(CareerState state, Contract c) => ContractModifiers.Roll(c, _career.Weather, state.Tunes);

    // The hidden items the radio reveals, the ambush or double-cross first, never more than Reveals allows.
    private List<string> Revealed(CareerState state, Contract c)
    {
        var m = Modifiers(state, c);
        int shown = state.Jobs.Reveals(m.Hidden);
        var lines = new List<string>();
        if (m.AmbushShown(shown))
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Ambush expected, +{0} threat", state.Tunes.AmbushThreatShift));
        }

        if (m.DoubleCrossShown(shown))
        {
            lines.Add("Double-cross expected");
        }

        lines.AddRange(m.BonusesShown(shown).Select(b => "Bonus: " + CareerBriefing.Bonus(b) + ", " + Money(b.Pay)));
        return lines;
    }

    // The offer the contract page negotiates, while none is taken and it is still on the board.
    private Contract? Picked(CareerState state) =>
        state.Jobs.ActiveContract == null && _offerPick is { } id ? state.Voyage.Board.Offers.FirstOrDefault(o => o.Id == id) : null;

    // The offers down the left page, the focused one wearing a tag with what the radio reveals. The
    // right page shows the taken job, else the picked offer with its negotiation rows' lines.
    private void ComposeContracts(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        Line(layers, "CONTRACT BOARD", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        for (int i = 0; i < state.Voyage.Board.Offers.Count; i++)
        {
            float y = BodyTop + (i * OfferPitch) + LinePitch;
            Line(layers, OfferSides(state, state.Voyage.Board.Offers[i]), LeftX, y, SmallFont, BoardInk.Detail);
            Line(layers, BoardTerms(state, state.Voyage.Board.Offers[i]), LeftX, y + DetailPitch, SmallFont, BoardInk.Detail);
        }

        Line(layers, "THE JOB", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var job = state.Jobs.ActiveContract ?? Picked(state);
        if (job == null)
        {
            Line(layers, "Pick a job from the board, then ACCEPT it.", RightX, BodyTop, SmallFont, BoardInk.Row);
        }
        else
        {
            Line(layers, BoardHead(state, job), RightX, BodyTop, BodyFont, BoardInk.Row);
            var lines = new List<string> { OfferSides(state, job), BoardTerms(state, job) };
            lines.AddRange(StandingTerms(state, job));
            lines.AddRange(Revealed(state, job));
            if (state.Jobs.ActiveContract != null && job.Terms.Points > 0)
            {
                lines.Add("Negotiated: " + string.Join(", ", TermWords.Select((w, t) => w + " " + Term(job.Terms, t))));
            }

            if (state.Jobs.ActiveContract != null && !state.AnyPlaneCanFly)
            {
                lines.Add("No plane is fit to fly. Repair one in the hangar.");
            }
            else if (state.Jobs.ActiveContract != null && state.Hands.CaptainDaysToFit > 0)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "The captain is hurt, fit in {0} day(s).", state.Hands.CaptainDaysToFit));
            }

            for (int i = 0; i < lines.Count; i++)
            {
                Line(layers, lines[i], RightX, BodyTop + 20f + (i * DetailPitch), SmallFont, BoardInk.Detail);
            }
        }

        if (Picked(state) is { } picked)
        {
            Line(layers, string.Format(CultureInfo.InvariantCulture, "{0} of {1} negotiation points left",
                state.Jobs.NegotiationPointsFor(picked) - _terms.Points, state.Jobs.NegotiationPointsFor(picked)), RightX, PointsY, SmallFont, BoardInk.Row);
            for (int t = 0; t < TermWords.Length; t++)
            {
                Line(layers, TermText(state, picked, _terms, t), RightX + (2f * TermButton) + 12f, TermsTop + (t * RowHeight) + 3f, SmallFont, BoardInk.Row);
            }

            if (AcceptRefusal(state) is { } refusal)
            {
                Line(layers, refusal, RightX, AcceptRefusalY, SmallFont, BoardInk.Detail);
            }
        }

        if (focus >= 0 && focus < rows.Count && !_host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, OfferRowPrefix) is { } at
            && at < state.Voyage.Board.Offers.Count && state.Voyage.Board.Offers[at] != job && Revealed(state, state.Voyage.Board.Offers[at]) is { Count: > 0 } revealed)
        {
            // The tag shows only what the row and THE JOB do not: what the radio reveals of another
            // offer. It hangs on a pin under the board's last row, its thread tied to the row's end.
            var tag = new List<string> { BoardHead(state, state.Voyage.Board.Offers[at]) };
            tag.AddRange(revealed);
            var row = rows[focus];
            float top = BodyTop + (state.Voyage.Board.Offers.Count * OfferPitch);
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), tag, SmallFont,
                (TagLeft, top, TagRight - TagLeft, CrewFoot - top), pinned: true);
        }
    }

    private void ComposeHangar(CareerState state, BoardLayers layers)
    {
        Line(layers, "THE HANGAR", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            var (planeState, repair, shop) = PlaneText(state, i);
            float y = BodyTop + (i * PlanePitch);
            Line(layers, state.Planes[i].Build.Name, LeftX + 2f, y + 2f, BodyFont, BoardInk.Row);
            Line(layers, planeState, LeftX, y + StateLineDrop, SmallFont, BoardInk.Detail);
            Line(layers, repair, LeftX, y + YardLineDrop, SmallFont, BoardInk.Detail);
            Line(layers, shop, LeftX + QueueWidth + UpWidth + FirstWidth + 4f, y + QueueRowDrop + 2f, SmallFont, BoardInk.Detail);
        }

        string mechanic = string.Format(
            CultureInfo.InvariantCulture,
            state.Hands.MechanicAboard ? "The mechanics work {0} h a day here." : "No mechanic: the yard works {0} h a day.",
            state.Workshop.ShopHoursPerDay);
        Line(layers, mechanic, RightX, BodyTop, SmallFont, BoardInk.Detail);
        ComposeHold(state, layers, BodyTop + LinePitch);
    }

    private void ComposePort(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        // Every page names the port under the page plaque, and the broker while one is there.
        var moored = state.Voyage.Moored;
        Line(layers, string.Format(CultureInfo.InvariantCulture, "{0}, {1}: {2}", moored.Name, Words(moored.Region), moored.Shipyard ? "a shipyard" : "no shipyard"),
            RightX, PortFootTop, SmallFont, BoardInk.Detail);
        if (state.Market.BrokerInPort)
        {
            Line(layers, string.Format(CultureInfo.InvariantCulture, "Broker in port: {0:P0} for salvaged parts.", state.Tunes.BrokerSellRate),
                RightX, PortFootTop + LinePitch, SmallFont, BoardInk.Detail);
        }

        if (_portPage == ZeppelinPage)
        {
            ComposeZeppelin(state, rows, focus, layers);
            return;
        }

        Refusals(layers, _portPage > 0 ? TradeLines(state).Select(t => t.Why) : ShelfLines(state).Select(s => Short(state, Price(state, s))), RightX, RefusalTop);

        if (_portPage > 0)
        {
            Line(layers, _portPage == 1 ? "THE MARKET" : "SELL", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
            string pays = string.Format(CultureInfo.InvariantCulture, "The port pays {0:P0} of the price, less when damaged.", state.Tunes.SellRate)
                + (state.Market.BrokerInPort ? string.Format(CultureInfo.InvariantCulture, " Broker in port: {0:P0} for salvaged parts.", state.Tunes.BrokerSellRate) : string.Empty);
            Line(layers, _portPage == 1 ? "Bare airframes, guns by the barrel, engines." : pays,
                LeftX, BodyTop, SmallFont, BoardInk.Detail);
            if (_portPage == SellPage)
            {
                ComposePrizes(state, rows, focus, layers);
            }

            return;
        }

        Line(layers, "THE PORT", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "Gun rounds, by the hundred.", LeftX, BodyTop, SmallFont, BoardInk.Detail);
        Line(layers, "ROCKETS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (!ShelfLines(state).Any(s => s.Rocket != null))
        {
            Line(layers, "None in stock until payday.", RightX, BodyTop, SmallFont, BoardInk.Detail);
        }
    }

    // The zeppelin page's heading, the table's column heads and rules, and its lines under the rows.
    // Those are the cells, the yard's work, the caps and the upkeep. The focused row's tag says what it does.
    private void ComposeZeppelin(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        var zeppelin = state.Zeppelin;
        var yard = ZeppelinRows(state);
        Line(layers, "THE ZEPPELIN", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        ZeppelinCells(layers, "Level\tSystem\tDays\tPrice", LeftX + 2f, BodyTop + 6f, BoardInk.Detail, bold: true);
        layers.Fills.Add(new BoardFill(LeftX, ListTop - 2f, RowWidth, 1f, 84, 58, 38, 0.8f));
        for (int i = 1; i <= yard.Count; i++)
        {
            layers.Fills.Add(new BoardFill(LeftX, ListTop + (i * ZeppelinRowHeight) - 1f, RowWidth, 1f, 84, 58, 38, 0.25f));
        }

        // The yard's work and the port's lines already say why every row is greyed, so only the rest is named.
        Refusals(layers, yard.Select(z => z.Why).Where(w => w is NoCash or QueuedCells or NoMechanic), RightX, RefusalTop);

        // The pointer's row takes the tag before the focus, since a greyed row never holds the focus.
        int tip = _host.HoveredRow is >= 0 and var over && over < rows.Count && rows[over].Key.StartsWith("CZ_", StringComparison.Ordinal) ? over : focus;
        if (tip >= 0 && tip < rows.Count && !_host.DialogOpen && yard.FindIndex(z => z.Key == rows[tip].Key) is >= 0 and var at)
        {
            var row = rows[tip];
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), yard[at].Tip, SmallFont,
                (RightX, BodyTop, LeftX + PickWidth - RightX, PlaqueTop + (ZeppelinPage * PlaquePitch) - 8f - BodyTop));
        }

        var lines = new List<string> { zeppelin.GasCellsWrecked ? "Gas cells wrecked, travel at half speed" : "Gas cells sound" };
        if (zeppelin.Work is { } work)
        {
            lines.Add(work.Repair
                ? string.Format(CultureInfo.InvariantCulture, "Yard: gas cells mended in {0} day(s)", work.DaysLeft)
                : string.Format(CultureInfo.InvariantCulture, "Yard: {0} to level {1} in {2} day(s)", Words(work.Module), zeppelin.Level(work.Module) + 1, work.DaysLeft));
        }

        lines.Add(string.Format(CultureInfo.InvariantCulture, "Planes {0} of {1} on the hangar deck", state.Planes.Count, state.Zeppelin.HangarDeckCap));
        lines.Add(string.Format(CultureInfo.InvariantCulture, "Crew {0} of {1} in the quarters", state.Hands.Crew.Count, state.Zeppelin.CrewQuartersCap));
        lines.Add("Weekly upkeep " + Money(state.Zeppelin.WeeklyUpkeep));
        float top = ListTop + (yard.Count * ZeppelinRowHeight) + 12f;
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], LeftX, top + (i * LinePitch), SmallFont, BoardInk.Row);
        }
    }

    // The zeppelin page's rows, each with its refusal (null when live), what a press does and its tag.
    // A module's row reads its level, its name, the shipyard's days and the price, a dash at the top
    // level. Wrecked cells add their two repairs.
    private List<(string Key, string Text, string? Why, Func<bool> Act, string[] Tip)> ZeppelinRows(CareerState state)
    {
        var rows = new List<(string Key, string Text, string? Why, Func<bool> Act, string[] Tip)>();
        foreach (var module in Enum.GetValues<ZeppelinModule>())
        {
            int level = state.Zeppelin.Level(module);
            var (cost, days) = state.Zeppelin.UpgradeQuote(module);
            string? refusal = state.Zeppelin.UpgradeRefusal(module);
            bool top = level >= Zeppelin.MaxLevel;
            string text = string.Join('\t', level.ToString(CultureInfo.InvariantCulture), Words(module),
                top ? "-" : days.ToString(CultureInfo.InvariantCulture), top ? "-" : Money(cost));
            rows.Add((ModuleRowPrefix + ((int)module).ToString(CultureInfo.InvariantCulture), text, refusal, () => _career.Upgrade(module), ModuleTip(state, module)));
        }

        if (!state.Zeppelin.GasCellsWrecked)
        {
            return rows;
        }

        var tunes = state.Tunes;
        string? yard = state.Zeppelin.GasCellsRepairRefusal();
        rows.Add((CellsYardKey, string.Join('\t', string.Empty, "Repair at yard", tunes.GasCellsRepairDays.ToString(CultureInfo.InvariantCulture),
            Money(tunes.GasCellsRepairCost)), yard, _career.RepairGasCells,
            new[] { "Repair at yard", "The shipyard mends the wrecked cells.", "The yard takes no other work meanwhile." }));

        // QueueGasCells names no refusal, so the row reads its three here.
        string? queue = state.Workshop.Shop.Any(j => j.Plane == Workshop.GasCellsJob) ? QueuedCells
            : state.Zeppelin.Work is { Repair: true } ? "The shipyard is mending them"
            : !state.Hands.MechanicAboard ? NoMechanic
            : null;
        int shopCost = (int)Math.Round(tunes.GasCellsRepairCost * tunes.InHouseRepairShare, MidpointRounding.AwayFromZero);
        rows.Add((CellsQueueKey, string.Join('\t', string.Empty, "Repair in shop",
            string.Format(CultureInfo.InvariantCulture, "{0} h", tunes.GasCellsShopHours), Money(shopCost)), queue, _career.QueueGasCells,
            new[] { "Repair in shop", "A mechanic mends the wrecked cells in", "the work queue, at in-house prices.", "It needs a mechanic aboard." }));
        return rows;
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

    private void ComposeCrew(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        var crew = CrewWindow(state, out int last);
        Line(layers, "THE CREW", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (last > 0)
        {
            Line(layers, string.Format(CultureInfo.InvariantCulture, "{0} to {1} of {2}; scroll for more.", crew[0].Member + 1, crew[^1].Member + 1, state.Hands.Crew.Count),
                LeftX, BodyTop - 18f, SmallFont, BoardInk.Detail);
        }

        foreach (var (i, y) in crew)
        {
            var member = state.Hands.Crew[i];
            layers.Lines.Add(new BoardLine(member.Name, LeftX + 2f, y + 2f, FireX - LeftX - MoraleWidth - 8f, BodyFont, BoardInk.Row) { Marquee = true });
            if (MoraleCell(state, member) is { } morale)
            {
                layers.Lines.Add(new BoardLine(morale.Text, FireX - MoraleWidth - 6f, y + 4f, MoraleWidth, SmallFont, morale.Marked ? BoardInk.Alarm : BoardInk.Detail,
                    Justify: BoardJustify.Right)
                { Marquee = true });
            }

            var lines = CrewLines(state, member);
            float top = y + (member.IsPilot ? 2 * RowHeight : RowHeight) + 2f;
            for (int k = 0; k < lines.Count; k++)
            {
                Line(layers, lines[k], LeftX + 2f, top + (k * CaptionPitch), SmallFont, BoardInk.Detail);
            }
        }

        Line(layers, "RECRUITS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, string.Format(CultureInfo.InvariantCulture, "Wage bill {0} a week.", Money(state.Hands.WageBill)),
            RightX, BodyTop, SmallFont, BoardInk.Detail);

        // HIRE's refusals stand under the Articles, clear of the recruits.
        var recruits = state.Voyage.Recruits.Candidates.Take(ListedRecruits).ToList();
        Refusals(layers, recruits.Select(r => HireRefusal(state, r)), RightX, ArticlesTop + RowHeight + (3 * CaptionPitch) + 8f);
        if (recruits.Count == 0)
        {
            Line(layers, "No one left to hire until payday.", RightX, RecruitTop, SmallFont, BoardInk.Detail);
        }

        for (int i = 0; i < recruits.Count; i++)
        {
            float y = RecruitTop + (i * RecruitPitch);
            Line(layers, recruits[i].Name, RightX + HireWidth + 4f, y + 2f, BodyFont, BoardInk.Row);
            layers.Lines.Add(new BoardLine("fee " + Money(state.Hands.HireFee(recruits[i])), RightX + HireWidth + 4f, y + 4f, RowWidth - HireWidth - 4f,
                SmallFont, BoardInk.Detail, Justify: BoardJustify.Right));
            var lines = RecruitLines(recruits[i]);
            for (int k = 0; k < lines.Count; k++)
            {
                Line(layers, lines[k], RightX + 2f, y + RowHeight + (k * CaptionPitch), SmallFont, BoardInk.Detail);
            }
        }

        Line(layers, "THE ARTICLES", RightX, ArticlesTop, SmallFont, BoardInk.Row, bold: true);
        Line(layers, ArticlesLine(state), RightX, ArticlesTop + CaptionPitch + RowHeight + 4f, SmallFont, BoardInk.Detail);
        if (focus >= 0 && focus < rows.Count && !_host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, ArticlesRowPrefix) is { } at && at < ArticlesModes.Length)
        {
            var row = rows[focus];
            OriginalTooltip.Compose(layers, row.X + (row.Width / 2f), row.Y, ArticlesTip(state, ArticlesModes[at]), SmallFont,
                (RightX, BodyTop, LeftX + PickWidth - RightX, row.Y - BodyTop));
        }
    }

    // The crew window from its top member, each block and its y, down to the block that would pass
    // the foot; at least one. The last top is where the last member's block just fits.
    private List<(int Member, float Y)> CrewWindow(CareerState state, out int last)
    {
        var heights = state.Hands.Crew.Select(m => CrewBlock(state, m)).ToList();
        last = heights.Count - 1;
        for (float room = CrewFoot - BodyTop - heights[^1]; last > 0 && heights[last - 1] <= room; last--)
        {
            room -= heights[last - 1];
        }

        var shown = new List<(int Member, float Y)>();
        float y = BodyTop;
        for (int i = Math.Min(_crewTop, last); i < heights.Count && (shown.Count == 0 || y + heights[i] <= CrewFoot); i++)
        {
            shown.Add((i, y));
            y += heights[i];
        }

        return shown;
    }

    private void OpenCrew()
    {
        _crewTop = 0;
        _host.Open(OriginalScreen.CareerCrew);
    }

    // FIRE asks first, as SCUTTLE does: a fired member is gone for good.
    private void AskFire(int index)
    {
        if (_career.Current?.Hands.Crew.ElementAtOrDefault(index) is not { } member)
        {
            return;
        }

        _host.RaiseDialog(
            "Fire " + member.Name + "? They leave the gang for good.",
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, "Fire", () => _career.Fire(member.Id)),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, "Keep", null));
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

    // The salvage page while a pool waits, else the bridge.
    private void OpenBridgeOrSalvage()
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

    // The zeppelin's run over: the event the trip or the arrival raised stands now, once the zeppelin is in.
    private void EndVoyage()
    {
        if (_voyage != null)
        {
            _voyage = null;
            AskEvent();
        }
    }

    // The bridge, raising a pending event's box on arrival.
    private void OpenBridge()
    {
        _host.Open(OriginalScreen.CareerBridge);
        AskEvent();
    }

    // A pending event stands as the message box: its text and its choices numbered, one button a choice.
    // The answer saves through CareerFeature.AnswerEvent. Back takes the last choice, as the box's Escape does.
    private void AskEvent()
    {
        if (_host.DialogOpen || _career.Current is not { Finished: false, Jobs.PendingEvent: { } pending, Jobs.PendingEventDef: { } ev } state)
        {
            return;
        }

        var choices = ev.Choices.Take(EventSlots.Length).ToList();
        var slots = choices.Count == EventSlots.Length ? EventSlots : new[] { EventSlots[0], EventSlots[^1] };
        // The debt warning's payment names its sum, which the table's text cannot know.
        var lines = choices.Select((c, i) => string.Format(CultureInfo.InvariantCulture, "{0}. {1}{2}", i + 1, CareerEvents.Fill(c.Text, state, pending),
            c.PayArrears && state.Jobs.ArrearsDue > 0 ? " (" + Money(state.Jobs.ArrearsDue) + ")" : string.Empty));
        var answers = choices.Select((_, i) => new OriginalDialogAnswer(slots[i].Key, slots[i].Layout,
            (i + 1).ToString(CultureInfo.InvariantCulture), () => _career.AnswerEvent(i))).ToArray();
        _host.RaiseDialog(CareerEvents.Fill(ev.Text, state, pending) + "\n\n" + string.Join("\n", lines), DialogIcon.Query, answers);
    }

    // The hold's contents on the right page from y, a heading and one line a stock.
    private void ComposeHold(CareerState state, BoardLayers layers, float y)
    {
        Line(layers, "THE HOLD", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var stock = state.Hold.Rounds
            .Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, RoundsName(p.Key)))
            .Concat(state.Hold.Rockets.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, _career.RocketLabel(p.Key))))
            .Concat(state.Hold.Guns.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, GunName(p.Key))))
            .Concat(state.Hold.Engines.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, EngineName(p.Key))))
            .DefaultIfEmpty("Empty")
            .Take(ListedEntries - 1)
            .ToList();
        for (int i = 0; i < stock.Count; i++)
        {
            Line(layers, stock[i], RightX, y + (i * LinePitch * 0.8f), SmallFont, BoardInk.Row);
        }
    }

    private string ShelfText(CareerState state, (AmmoLine? Rounds, string? Rocket) item) => item.Rounds is { } line
        ? Cells(state.Voyage.Shelf.LotsOf(line), RoundsName(line), Price(state, item))
        : Cells(state.Voyage.Shelf.RocketsOf(item.Rocket!), _career.RocketLabel(item.Rocket!), Price(state, item));

    // The market page's or the sale page's table rows, each with why it is refused (null when live) and
    // what a press does. A buy is refused when cash does not cover it, and an airframe with the deck
    // full; a plane's sale while no other could fly. A row leads with what is left or held.
    private List<(string Text, string? Why, Func<bool> Act)> TradeLines(CareerState state)
    {
        var lines = new List<(string Text, string? Why, Func<bool> Act)>();
        if (_portPage == 1)
        {
            foreach (var (airframe, n) in state.Voyage.Shelf.Airframes)
            {
                int price = state.Market.BuyPrice(HangarEconomy.Airframes[airframe].Cost);
                lines.Add((Cells(n, _career.AirframeLabel(airframe) + " airframe", price), state.HangarFull ? DeckFull : Short(state, price),
                    () => _career.BuyAirframe(airframe)));
            }

            foreach (var (calibre, n) in state.Voyage.Shelf.Guns)
            {
                int price = state.Market.BuyPrice(new GunStock(calibre).CataloguePrice);
                lines.Add((Cells(n, GunName(new GunStock(calibre)), price), Short(state, price), () => _career.BuyGuns(calibre, 1)));
            }

            foreach (var (engine, n) in state.Voyage.Shelf.Engines)
            {
                int price = state.Market.BuyPrice(engine.CataloguePrice);
                lines.Add((Cells(n, EngineName(engine), price), Short(state, price), () => _career.BuyEngine(engine)));
            }
        }
        else
        {
            lines.AddRange(PrizeLines(state).Select(p => (p.Text, p.Why, p.Act)));
            if (Keeping(state) != null)
            {
                return lines;
            }

            for (int i = 0; i < state.Planes.Count; i++)
            {
                int index = i;
                lines.Add((Cells(null, state.Planes[i].Build.Name, state.Market.PlaneSalePrice(i)), state.Market.CanSellPlane(i) ? null : NoFlier, () => _career.SellPlane(index)));
            }

            foreach (var (guns, n) in state.Hold.Guns)
            {
                Sale(n, state.Hold.SalvagedGunsOf(guns), GunName(guns), guns.CataloguePrice, guns.Damaged, () => _career.SellGuns(guns, 1));
            }

            foreach (var (engine, n) in state.Hold.Engines)
            {
                Sale(n, state.Hold.SalvagedEnginesOf(engine), EngineName(engine), engine.CataloguePrice, engine.Damaged, () => _career.SellEngine(engine));
            }

            foreach (var (line, n) in state.Hold.Rounds.Where(p => p.Key.Kind != AmmoKind.Slug && p.Value >= PortShelf.RoundsPerLot))
            {
                lines.Add((Cells(n / PortShelf.RoundsPerLot, RoundsName(line) + " lot", state.Market.SellPrice(PortShelf.LotPrice(line, state.Tunes))), null, () => _career.SellRounds(line, 1)));
            }

            foreach (var (rocket, n) in state.Hold.Rockets)
            {
                Sale(n, state.Hold.SalvagedRocketsOf(rocket), _career.RocketLabel(rocket), state.Tunes.RocketPrice(rocket), false, () => _career.SellRockets(rocket, 1));
            }
        }

        return lines;

        // A hold stock as a bought line and a salvaged line. A sale takes the salvaged first with a
        // broker in port and the bought first otherwise, so only the line it takes from is live.
        void Sale(int held, int marked, string name, int catalogue, bool damaged, Func<bool> act)
        {
            bool broker = state.Market.BrokerInPort;
            if (held > marked)
            {
                lines.Add((Cells(held - marked, name, state.Market.SellPrice(catalogue, damaged)), broker && marked > 0 ? "Broker: salvaged first" : null, act));
            }

            if (marked > 0)
            {
                lines.Add((Cells(marked, name + " salvaged", state.Market.SellPrice(catalogue, damaged, salvaged: true)), broker || held == marked ? null : "Bought ones sell first", act));
            }
        }
    }

    // The sale page's rows above the sales, each with what a press does and its tag. They are the found
    // planes, the captured zeppelins, the hold's crates by kind and the brig. While a KEEP IT asks,
    // the rows are instead the gang planes to sell for room, then CANCEL.
    private List<(string Text, string? Why, Func<bool> Act, string[] Tag)> PrizeLines(CareerState state)
    {
        var lines = new List<(string Text, string? Why, Func<bool> Act, string[] Tag)>();
        if (Keeping(state) is { } keep)
        {
            var kept = state.Spoils.FoundPlanes[keep];
            for (int i = 0; i < state.Planes.Count; i++)
            {
                int index = i;
                string name = state.Planes[i].Build.Name;
                lines.Add((Cells(null, "SELL " + name, state.Market.PlaneSalePrice(i)), state.Market.CanSellPlane(i) || kept.CanFly ? null : NoFlier, () => KeepFound(keep, index),
                    new[] { "Sell " + name + " to keep " + kept.Build.Name, "Its engine and guns go to the hold." }));
            }

            lines.Add((Blank("CANCEL"), null, () =>
            {
                _keeping = null;
                return true;
            }, new[] { "Keep no plane yet", "The found plane waits." }));
            return lines;
        }

        for (int i = 0; i < state.Spoils.FoundPlanes.Count; i++)
        {
            int index = i;
            var plane = state.Spoils.FoundPlanes[i];
            var tag = new[]
            {
                plane.Build.Name + ", found aboard a prize",
                _career.AirframeLabel(plane.Build.Airframe) + " in its stock fit",
                state.HangarFull ? "The deck is full: KEEP IT sells a plane." : "There is room for it on the deck.",
            };
            lines.Add((Cells(null, plane.Build.Name + ": SELL IT", state.Spoils.FoundPlaneSalePrice(i)), null, () => _career.SellFoundPlane(index), tag));
            lines.Add((Blank(plane.Build.Name + ": KEEP IT"), null, () => AskKeep(state, index), tag));
        }

        for (int i = 0; i < state.Spoils.ZeppelinPrizes.Count; i++)
        {
            int index = i;
            var prize = state.Spoils.ZeppelinPrizes[i];
            int ransom = prize.Ransom(state.Tunes);
            var tag = new[] { "Captured zeppelin " + prize.Node, "Sold for " + Money(prize.Price) + " or ransomed for " + Money(ransom) };
            lines.Add((Cells(null, "Zeppelin: SELL", prize.Price), null, () => _career.SettleZeppelinPrize(index, ransom: false), tag));
            lines.Add((Cells(null, "Zeppelin: RANSOM", ransom), null, () => _career.SettleZeppelinPrize(index, ransom: true), tag));
        }

        foreach (var (kind, n) in state.Spoils.Crates.Where(c => c.Value > 0).OrderBy(c => c.Key))
        {
            int price = state.Market.CargoPrice(kind);
            var tag = new[]
            {
                string.Format(CultureInfo.InvariantCulture, "{0}, {1} crate(s) in the hold", Words(kind), n),
                string.Format(CultureInfo.InvariantCulture, "{0} a crate here, base {1}", Money(price), Money(Cargo.BasePrice(kind, state.Tunes))),
            };
            lines.Add((Cells(n, Words(kind) + " crate", price), null, () => _career.SellCargo(kind, 1), tag));
            lines.Add((Cells(n, Words(kind) + ", ALL", n * price), null, () => _career.SellCargo(kind, n), tag));
        }

        // Each captive's RANSOM with its name, RECRUIT naming what joins (a rival's named ace) and RELEASE
        // naming whom it flew for. The action leads, so a long name scrolls in its cell. Refusals: the career over, full quarters.
        string? over = state.Finished ? CareerFeature.Over : null;
        for (int i = 0; i < state.Spoils.Captives.Count; i++)
        {
            int index = i;
            var captive = state.Spoils.Captives[i];
            string name = captive.Name(_career.Names);
            string? flew = Factions.Shipped.Of(captive.Faction)?.Name ?? captive.Faction;
            string joins = captive.Ace != null ? "the rival ace" : captive.Rank == CaptiveRank.Pilot ? "the pilot" : "the hand";
            var tag = CaptiveTip(state, captive, name, flew);
            lines.Add((Cells(null, "RANSOM " + name, captive.Ransom), over, () => _career.RansomCaptive(index), tag));
            lines.Add((Blank("RECRUIT " + joins), over ?? (state.Hands.QuartersFull ? QuartersFull : null), () => _career.RecruitCaptive(index), tag));
            lines.Add((Blank(flew == null ? "RELEASE" : "RELEASE to " + flew), over, () => _career.ReleaseCaptive(index), tag));
        }

        return lines;

        static string Blank(string name) => string.Join('\t', string.Empty, name, string.Empty);
    }

    // The found plane a KEEP IT asks about, while it still waits.
    private int? Keeping(CareerState state) => _keeping is { } found && found < state.Spoils.FoundPlanes.Count ? found : null;

    // KEEP IT: kept at once with room on the deck, else the page asks which gang plane to sell.
    private bool AskKeep(CareerState state, int found)
    {
        if (!state.HangarFull)
        {
            return _career.KeepFoundPlane(found);
        }

        (_keeping, _listTop) = (found, 0);
        return true;
    }

    // Keeps found plane found for gang plane sell's room; the page's sales come back once it is kept.
    private bool KeepFound(int found, int sell)
    {
        bool kept = _career.KeepFoundPlane(found, sell);
        _keeping = kept ? null : _keeping;
        return kept;
    }

    // The sale page's right page: the hold's and the brig's counts, then the focused prize row's tag
    // under them, above the page plaque.
    private void ComposePrizes(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        Line(layers, "PRIZES", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var lines = new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Cargo hold: {0} of {1} crates", state.Spoils.CrateCount, state.Zeppelin.CargoHoldCap),
            string.Format(CultureInfo.InvariantCulture, "Brig: {0} of {1} captives", state.Spoils.Captives.Count, state.Zeppelin.BrigCap),
        };
        if (Keeping(state) is { } keep)
        {
            lines.Add("Sell a plane to keep " + state.Spoils.FoundPlanes[keep].Build.Name + ".");
        }
        else if (state.Spoils.PrizePending)
        {
            lines.Add("Settle each prize to take a contract.");
        }

        // Under the sale page's own line, which the broker's words run across the gutter.
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], RightX, ListTop + (i * CaptionPitch), SmallFont, BoardInk.Row);
        }

        var prizes = PrizeLines(state);
        if (focus >= 0 && focus < rows.Count && !_host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, TradeRowPrefix) is { } at && at < prizes.Count)
        {
            var row = rows[focus];
            float top = ListTop + (lines.Count * CaptionPitch) + 8f;
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), prizes[at].Tag, SmallFont,
                (LeftX, top, PickWidth, PlaqueTop + (ZeppelinPage * PlaquePitch) - top));
        }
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

    private IEnumerable<int> Shown(int count, int window) => Shown(ref _listTop, count, window);

    // The scrolled table showing (its rows, the window's rows and its width), null elsewhere.
    private (int Count, int Shown, float Width)? Scrolled() => _career.Current is not { } state ? null : _host.Screen switch
    {
        OriginalScreen.CareerPort when _portPage is > 0 and < ZeppelinPage => (TradeLines(state).Count, ListedShelf, RowWidth),
        OriginalScreen.CareerPlanePick => (state.Planes.Count, ListedPicks, PickWidth),
        _ => null,
    };

    private void OpenPicker(int seat)
    {
        (_pickSeat, _listTop) = (seat, 0);
        _host.Open(OriginalScreen.CareerPlanePick);
    }

    private string RoundsName(AmmoLine line) =>
        string.Format(CultureInfo.InvariantCulture, ".{0} {1}", (line.Calibre + 3) * 10, _career.AmmoLabel(line.Kind));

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

    // The map page with no port picked and no trip to tell of.
    private void OpenMap()
    {
        (_mapPick, _trip) = (null, null);
        _host.Open(OriginalScreen.CareerMap);
    }

    // The map's sheets and pins, and the tag on the focused pin, else the picked one. The status
    // lines stand in the Atlantic above TRAVEL. The raiders' line stands for their refusal.
    private void ComposeMap(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        var picked = _mapPick is { } pick ? CareerPorts.All[pick] : null;
        CareerMapPage.Compose(layers, _career.Nations, _voyage?.From ?? state.Voyage.Moored, picked,
            _voyage is { } run ? CareerMapPage.Voyage(run.From, run.To, run.Share) : null);
        int? focused = focus >= 0 && focus < rows.Count && !_host.DialogOpen ? OriginalWidgets.Indexed(rows[focus].Key, PortRowPrefix) : null;
        if (_voyage == null && (focused is { } at ? CareerPorts.All[at] : picked) is { } port)
        {
            CareerMapPage.Tooltip(layers, port, PortTag(state, port), SmallFont);
        }

        var lines = new List<string> { "Moored at " + state.Voyage.Moored.Name };
        if (_voyage is { } under)
        {
            lines = new List<string>
            {
                "Under way to " + under.To.Name,
                string.Format(CultureInfo.InvariantCulture, "Day {0} of {1} on the way", Math.Max(1, (int)Math.Ceiling(under.Days * under.Share)), under.Days),
                "Press to skip",
            };
        }
        else if (_trip is { } trip)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} day(s) passed on the way", trip.Days));
            lines.Add("Fuel paid " + Money(trip.Fuel));
        }
        else if (picked == null)
        {
            lines.Add("Pick a port to see the trip");
        }

        if (state.Jobs.PendingDefence != null && _voyage == null)
        {
            lines.Add("Raiders are closing in!");
        }

        float top = TravelY - 8f - (lines.Count * CaptionPitch);
        for (int i = 0; i < lines.Count; i++)
        {
            layers.Lines.Add(new BoardLine(lines[i], AtlanticRight - AtlanticWidth, top + (i * CaptionPitch), AtlanticWidth, SmallFont,
                BoardInk.Row, Justify: BoardJustify.Right, Bold: i == 0));
        }
    }

    // A sortie board's row, live unless it is FLY MISSION and the picks make no order. The debrief's
    // QUEUE ALL is live while a plane can join the mechanic's queue, never once the career is over.
    private bool RowLive(ICampaignPage page, int row) => page.Button(row).Button switch
    {
        BoardButton.FlyMission => _sortie?.Order(out _) != null,
        BoardButton.QueueAllRepairs => _career.Current is { Finished: false } state && Enumerable.Range(0, state.Planes.Count).Any(state.Workshop.CanQueueRepair),
        _ => true,
    };

    // The three boards over a fresh draft, opening on the briefing.
    private void OpenSortie(CareerSortieDraft draft)
    {
        _sortie = draft;
        _briefing = new CareerBriefingPage(draft, _campaignLayout);
        _check = new CareerFlightCheckPage(draft, _campaignLayout);
        _ammo = new CareerAmmoPage(draft, _campaignLayout);
        _host.Open(OriginalScreen.CareerBriefing);
    }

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

    private void AskScuttle()
    {
        if (_career.Current is not { } state)
        {
            return;
        }

        string name = state.Name;
        _host.RaiseDialog(
            "Scuttle " + name + "? The gang and its save are gone for good.",
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, "Scuttle", () =>
            {
                _career.Delete(name);
                _host.Open(OriginalScreen.CareerRoster);
            }),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, "Keep", null));
    }

    private OriginalRow Plaque(string key, string label, int slot, bool enabled = true)
    {
        var size = OriginalWidgets.StripSize(_plaque, _host.Measure, FallbackPlaqueWidth, FallbackPlaqueHeight);
        return new OriginalRow(key, label, OriginalRowKind.TextButton, PlaqueX, PlaqueTop + (slot * PlaquePitch),
            size.Width, size.Height, enabled, 0, _plaque);
    }

    // A plaque in a corner under the book, the same spot on every career page. BACK stands at the lower
    // right, QUEUE ALL at the lower left where the debrief's stands (CampaignBoards.CareerCornerInset).
    private OriginalRow Corner(string key, string label, bool right, bool enabled = true)
    {
        var plaque = Plaque(key, label, 0, enabled);
        float x = right ? BoardFit.AuthoredWidth - CampaignBoards.CareerCornerInset - plaque.Width : CampaignBoards.CareerCornerInset;
        return plaque with { X = x, Y = CampaignBoards.CareerCornerY };
    }

    private OriginalRow ListRow(string prefix, int index, string label, float x, float y, bool enabled = true) =>
        new(prefix + index.ToString(CultureInfo.InvariantCulture), label, OriginalRowKind.ListRow, x, y, RowWidth, RowHeight, enabled, 0, null);

    private void ComposeListRow(OriginalRow row, bool focused, BoardLayers layers)
    {
        if (focused)
        {
            layers.Fills.Add(_host.FocusMark(row));
        }

        var ink = row.Enabled ? BoardInk.Row : BoardInk.Detail;
        if (row.Key.StartsWith("CZ_", StringComparison.Ordinal))
        {
            ZeppelinCells(layers, row.Label, row.X + 2f, row.Y + 1f, ink);
            return;
        }

        if (row.Label.Contains('\t', StringComparison.Ordinal) && row.Key.StartsWith(RivalRowPrefix, StringComparison.Ordinal))
        {
            AceCells(layers, row.Label, row.X + 2f, row.Y + 4f, row.Width - 4f, ink);
            return;
        }

        if (row.Label.Contains('\t', StringComparison.Ordinal))
        {
            TableRow(layers, row.Label, row.Key, row.X + 2f, row.Y + 2f, row.Width - 4f, ink);
            return;
        }

        layers.Lines.Add(new BoardLine(row.Label, row.X + 2f, row.Y + 2f, row.Width - 4f, BodyFont, ink));
    }

    private void ComposeBox(OriginalRow row, bool focused, BoardLayers layers)
    {
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 209, 180, 120));
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, Border: true));
        var caret = focused ? new BoardCaret(0, 0, 0, 1f, row.Height - 4f) : (BoardCaret?)null;
        layers.Lines.Add(new BoardLine(row.Label, row.X + 4f, row.Y + 3f, row.Width - 8f, BodyFont, BoardInk.Row, -1,
            Caret: caret, Colour: Black));
    }

    // A made trip as the map plays it: the ports, its first day and length, and the run's seconds.
    private sealed record Voyage(Port From, Port To, int Day, int Days, double Seconds)
    {
        public double Elapsed { get; set; }

        public bool Held { get; init; }

        public double Share => Math.Clamp(Elapsed / Seconds, 0.0, 1.0);
    }
}
