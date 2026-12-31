using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Mech3.Paint;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's screens, remake-only: the 16:9 table with the brass tab rail and the flight log laid over it, the
/// CAREER door's. The roster is <see cref="CareerRosterShelf"/>, and the ten tabs are the spreads (the bridge's screen
/// is the Chart, the port's the Market). A sortie's briefing is <see cref="CareerSortieBriefing"/>, its flight check
/// <see cref="CareerSortieFlightCheck"/>, its debrief and salvage <see cref="CareerSortieDebrief"/>. The pages' keys
/// and presses are the <see cref="CareerActionPage"/>s it holds and hands to the spreads; the sortie's state is
/// <see cref="CareerSortieHost"/>'s. It owns the tab order, the tabs as cursor rows, the steps between them and the
/// doors between screens. The <see cref="CareerFeature"/> saves after each change.
/// </summary>
public sealed class OriginalLogbookScreen : IOriginalScreenModule
{
    /// <summary>A tab's row key ahead of its word, as <c>LB_TAB_CHART</c>.</summary>
    public const string TabKeyPrefix = "LB_TAB_";

    /// <summary>The open log's cover row on a spread.</summary>
    public const string LogCoverKey = "LB_LOG";

    /// <summary>The closed log on the chart, which opens the last spread shown.</summary>
    public const string ClosedLogKey = "LB_LOG_CLOSED";

    /// <summary>The <see cref="BoardArtLibrary.Live"/> name of the capture of <see cref="LeafFaces"/>, which the turning leaf's
    /// writing is cut from.</summary>
    public const string LeafFacesName = "logbook_leaf_faces";

    /// <summary>The capture's texels per authored pixel, the logbook art's own scale.</summary>
    public const float LeafTexels = 2f;

    /// <summary>The art a motion first draws part way through: the three strips and the open log's boards and pages. The presentation
    /// readies them while the career's screens show (<c>ComposedBoardView.Warm</c>). Decoded on its first frame, the
    /// opening's strip stalled it about 80 ms (F61).</summary>
    internal static readonly string[] WarmArt =
        Array.ConvertAll(new[] { "log_open", "leaf_turn", "sheet_flip", "log_board_left", "log_board_right", "page_left", "page_right" },
            CareerLogbookChrome.ArtPath);

    /// <summary>The ten tabs in rail order: each one's key word, the key of its line and the screen it opens.</summary>
    internal static readonly (string Word, string Line, OriginalScreen Screen)[] Tabs =
    {
        ("CHART", "career.chart", OriginalScreen.CareerBridge),
        ("CONTRACTS", "career.contracts", OriginalScreen.CareerContracts),
        ("HANGAR", "career.hangar", OriginalScreen.CareerHangar),
        ("CREW", "career.crew", OriginalScreen.CareerCrew),
        ("MARKET", "career.market", OriginalScreen.CareerPort),
        ("AIRCRAFT", "career.aircraft", OriginalScreen.CareerAircraft),
        ("ZEPPELIN", "career.zeppelin", OriginalScreen.CareerZeppelin),
        ("STANDING", "career.standing", OriginalScreen.CareerReputation),
        ("LEDGER", "career.ledger", OriginalScreen.CareerLedger),
        ("TIMELINE", "career.timeline", OriginalScreen.CareerTimeline),
    };

    // The log_open strip's rig (logbook_scene.py). The plate's middle on the shut cover lies across from the spine and up from the
    // hinge, at that y on the board. Then the hinge's height and the camera's over the table. The cover's words ride the plate while
    // its slant's cosine stays above the last.
    private const float PlateRun = 204.5f;
    private const float PlateRise = 14.7f;
    private const float PlateMiddleY = 326f;
    private const float HingeHeight = 8.5f;
    private const float StripCamera = 3000f;
    private const float PlateWordsSlant = 0.4f;

    // The original's word for a load, the Loading box's.
    private const string LoadingKey = "MSG_LOADING";

    // The leaf_turn rig (build_leaf_turn): the leaf's length, top and height, its spine end's lead and its rest height.
    // Its writing is drawn in this many strips.
    private const float LeafLength = 392f;
    private const float LeafTop = 95f;
    private const float LeafHeight = 462f;
    private const double LeafLag = 0.42;
    private const float LeafRest = 9f;
    private const int LeafSteps = 400;
    private const int LeafStrips = 48;

    // The row keys, or their prefixes, a co-op guest presses to look round its host's career. They are the rail and the
    // log, a list's pick, a filter, a sub-tab and the hangar's bookmarks. Every other row acts.
    private static readonly string[] Browsing =
    {
        TabKeyPrefix, LogCoverKey, ClosedLogKey, CareerChartPage.ComingKey, CareerChartPage.PortRowPrefix, CareerContractsPage.OfferRowPrefix,
        CareerHangarSpread.PlaneRowPrefix, CareerHangarSpread.TicketRowPrefix, CareerHangarSpread.HoldKey, CareerHangarSpread.TreasureKey, CareerHangarSpread.HangarKey,
        CareerCrewSpread.MemberRowPrefix, CareerCrewSpread.CaptiveRowPrefix, CareerCrewSpread.RecruitRowPrefix, CareerCrewSpread.ClippingKey, CareerCrewSpread.CloseKey,
        CareerMarketSpread.FilterPrefix,
        CareerMarketSpread.ItemRowPrefix, CareerAircraftSpread.BuyKey, CareerAircraftSpread.SellKey, CareerAircraftSpread.ItemRowPrefix, CareerZeppelinSpread.ModuleRowPrefix,
        CareerZeppelinSpread.CellsRowPrefix, CareerStandingSpread.StandingRowPrefix,
    };

    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly CareerLogbookChrome _chrome;
    private readonly CareerRosterPage _roster;
    private readonly CareerContractsPage _contracts;
    private readonly CareerSortieHost _sortie;
    private readonly CareerPoseAid _aid;
    private readonly CareerLogbookPage[] _pages;
    private readonly CareerSortiePage[] _sorties;
    private readonly CareerRosterShelf _shelf;
    private readonly CareerCaptainPage _captain;
    private readonly CareerGuestPage _guest;
    private readonly CareerCoopPage _coop;
    private readonly Func<NetPlayFeature?> _net;
    private readonly Action<NetSessionKind?, Action> _ask;

    // The spread the closed log opens: the last one shown, Contracts before any.
    private int _last = 1;

    // A guest's arrival on its CO-OP page, which the host's Chart takes over once the host's career is here (StepGuest).
    private bool _landing;

    // Where the logbook stood when last composed, which the next screen's arrival is read against.
    private (LogbookPlace Place, OriginalScreen Screen) _seen = (LogbookPlace.Off, OriginalScreen.TopLevel);

    // The spread's writing last laid, and the one a leaf turns away from, which keeps showing until the leaf covers it.
    private BoardLayers? _shown;
    private BoardLayers? _leaving;

    // The Legends briefing the presentation's clock last ran, null off the briefing step, so an arrival plays it afresh.
    private CampaignBriefing? _playing;

    // The contract whose briefing FlyContract's Loading box waits to open, and the screen it stands over; null with none.
    private (int Id, ulong Seed, OriginalScreen Screen)? _awaited;

    // The page a co-op guest's Loading box was raised over for the wait StepGuest is in; null with none.
    private OriginalScreen? _guestWaits;

    /// <summary>The career screens over <paramref name="career"/>, calling back into <paramref name="host"/>, a sortie's
    /// pages laid out by <paramref name="layout"/>. A sortie's captain flies on <paramref name="captainPads"/>, none by
    /// default. The Hangar tab's REFIT and STRIP ALL stand only where <paramref name="canRefit"/>. The co-op door is <paramref name="net"/>'s,
    /// opened after <paramref name="ask"/>'s network boxes (phase 6 C23).</summary>
    public OriginalLogbookScreen(
        CareerFeature career, MenuLayout layout, IOriginalScreenHost host, Func<IReadOnlyList<int>>? captainPads = null, bool canRefit = false,
        Func<NetPlayFeature?>? net = null, Action<NetSessionKind?, Action>? ask = null)
    {
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ArgumentNullException.ThrowIfNull(layout);
        _chrome = new CareerLogbookChrome(host);
        _net = net ?? (() => null);
        _ask = ask ?? ((_, then) => then());
        _guest = new CareerGuestPage(host, _chrome, _net);
        _coop = new CareerCoopPage(host, _chrome, _net);
        _roster = new CareerRosterPage(this, career, host);
        Bridge = new CareerBridgePage(this, career, host);
        _contracts = new CareerContractsPage(this, career, host);
        Port = new CareerPortPage(this, career, host);
        var hangar = new CareerHangarPage(this, career, host, canRefit);
        var crew = new CareerCrewPage(this, career, host);
        _sortie = new CareerSortieHost(this, career, host, Campaign.CampaignLayout.Over(layout), captainPads ?? (() => Array.Empty<int>()), _net);
        _aid = new CareerPoseAid(this, career, host, _roster, _contracts, _sortie);
        _pages = Array.ConvertAll(Tabs, t => t.Screen switch
        {
            OriginalScreen.CareerBridge => new CareerChartPage(this, career, _chrome),
            OriginalScreen.CareerContracts => new CareerContractsSpread(this, career, _chrome, _contracts),
            OriginalScreen.CareerHangar => new CareerHangarSpread(this, career, _chrome, hangar),
            OriginalScreen.CareerCrew => new CareerCrewSpread(this, career, _chrome, crew, Port),
            OriginalScreen.CareerPort => new CareerMarketSpread(this, career, _chrome),
            OriginalScreen.CareerZeppelin => new CareerZeppelinSpread(this, career, _chrome),
            OriginalScreen.CareerAircraft => new CareerAircraftSpread(this, career, _chrome, Port),
            OriginalScreen.CareerReputation => new CareerStandingSpread(this, career, _chrome),
            OriginalScreen.CareerLedger => new CareerLedgerSpread(this, career, _chrome),
            OriginalScreen.CareerTimeline => new CareerTimelineSpread(this, career, _chrome),
            _ => new CareerLogbookPage(this, career, _chrome, t.Screen),
        });
        _sorties = new CareerSortiePage[]
        {
            new CareerSortieBriefing(this, career, _chrome), new CareerSortieFlightCheck(this, career, _chrome), new CareerSortieDebrief(this, career, _chrome),
        };
        _shelf = new CareerRosterShelf(this, career, _chrome, _roster);
        _captain = new CareerCaptainPage(this, career, _chrome, _roster);
    }

    /// <summary>Whether the co-op guest's page shows.</summary>
    public bool IsGuest => _host.Screen == OriginalScreen.CareerGuest;

    /// <summary>Whether the career host's co-op page shows.</summary>
    public bool IsCoop => _host.Screen == OriginalScreen.CareerCoop;

    /// <summary>Whether this co-op guest follows a career host: on its page, the host's career's tabs or its sortie screens.</summary>
    public bool FollowsHost => IsGuest || _career.Following || _sortie.HeardDebrief != null;

    /// <summary>How many times the Legends briefing on the sortie's briefing step has asked for its narration, 0 elsewhere.
    /// The presentation starts playback whenever this rises, as on the campaign's briefing (#474).</summary>
    public int NarrationStarts => _playing?.NarrationStarts ?? 0;

    /// <summary>The playing Legends briefing's narration wav, "" elsewhere.</summary>
    public string NarrationWav => _playing?.NarrationWav ?? string.Empty;

    /// <summary>The tab showing, its index into the rail, or -1 off the logbook.</summary>
    public int Tab => Array.FindIndex(Tabs, t => t.Screen == _host.Screen);

    /// <summary>The sortie FLY opened, null before one.</summary>
    internal Campaign.CareerSortieDraft? Draft => _sortie.Sortie;

    /// <summary>The flown sortie's debrief, null once it is left.</summary>
    internal Campaign.CareerDebriefPage? Debrief => _sortie.Debrief;

    /// <summary>Whether the debrief offers a failed sortie's FLY AGAIN.</summary>
    internal bool FlyAgain => _sortie.FlyAgain;

    /// <summary>The ammo board's content over the sortie, which the armourer's chit edits.</summary>
    internal Campaign.CareerAmmoPage? Ammo => _sortie.Ammo;

    /// <summary>The bridge's presses, which the Chart and the Timeline keep.</summary>
    internal CareerBridgePage Bridge { get; }

    /// <summary>The port's presses, which the Market, Aircraft, Zeppelin and Crew tabs keep.</summary>
    internal CareerPortPage Port { get; }

    /// <summary>The co-op door, null without one.</summary>
    internal NetPlayFeature? Door => _net();

    /// <summary>The sortie state, which the flight check reads for its guests.</summary>
    internal CareerSortieHost Sortie => _sortie;

    /// <summary>The motion's clock and the arrival it plays, which every page reads.</summary>
    internal LogbookMotion Motion => _chrome.Motion;

    /// <summary>The writing on the turning leaf's two faces, laid as one spread, each face over the page it lies on. Each turn
    /// makes a new one, so the presentation captures it once a turn.</summary>
    internal BoardLayers? LeafFaces { get; private set; }

    /// <summary>Whether seat 0's typed characters feed a name box: the roster's new gang's, the captain page's, the Hangar tab's
    /// refit or the Zeppelin tab's ship.</summary>
    internal bool CapturingText => (_host.Screen == OriginalScreen.CareerRoster && !_host.DialogOpen && _host.FocusedKey == CareerRosterPage.NameKey)
        || (_host.Screen == _captain.Screen && !_host.DialogOpen && _captain.CapturingText)
        || (Tab == 2 && Hangar.CapturingText) || (Tab == 6 && ZeppelinTab.CapturingText);

    private CareerHangarSpread Hangar => (CareerHangarSpread)_pages[2];

    private CareerZeppelinSpread ZeppelinTab => (CareerZeppelinSpread)_pages[6];

    // The Chart, whose voyage the rail's day follows.
    private CareerChartPage Chart => (CareerChartPage)_pages[0];

    private CareerLogbookPage? Page => Tab is >= 0 and var tab ? _pages[tab] : null;

    private CareerSortiePage? SortiePage => Array.Find(_sorties, s => s.Shows(_host.Screen));

    // The pages before a career is open, which stand without the rail: the roster's shelf and the captain.
    private CareerLogbookPage? Shelf => _host.Screen == _shelf.Screen ? _shelf : _host.Screen == _captain.Screen ? _captain : null;

    // Whether the Loading box stands, neither answered nor replaced by another.
    private bool LoadingStands => _host.DialogOpen && _host.FocusedKey == OriginalShell.DialogCancelKey;

    private LogbookPlace Place => SortiePage != null ? LogbookPlace.Sortie
        : Page is not { } page ? LogbookPlace.Off
        : Tab == 0 ? LogbookPlace.Chart
        : page.Spread ? LogbookPlace.Spread : LogbookPlace.Refit;

    /// <summary>The row key of tab <paramref name="tab"/>.</summary>
    public static string TabKey(int tab) => TabKeyPrefix + Tabs[tab].Word;

    /// <summary>Whether <paramref name="aid"/> is a <c>--menu=career[:page]</c> value, whose career store must be a scratch one.</summary>
    public static bool IsAid(string? aid) => CareerPoseAid.IsAid(aid);

    /// <inheritdoc/>
    public bool Owns(OriginalScreen screen) => Array.Exists(Tabs, t => t.Screen == screen) || screen == _shelf.Screen || screen == _captain.Screen
        || Array.Exists(_sorties, s => s.Shows(screen))
        || screen is OriginalScreen.CareerGuest or OriginalScreen.CareerCoop;

    /// <summary>Poses a <c>--menu=career[:page]</c> aid over <see cref="CareerPoseAid"/>'s state; false when it is not one.
    /// The aids each screen takes are listed in <c>docs/cli.md</c>'s <c>--menu</c> entry. An aid this screen does not pick,
    /// focus or lift anything for is the pose aid's alone.</summary>
    public bool Pose(string aid)
    {
        ArgumentNullException.ThrowIfNull(aid);
        // Hollywood's six offers with a full radio room and the first picked. The last or the second is focused, so the
        // reveals tag hangs above its offer or below it.
        bool last = aid == CareerPoseAid.Aid + ":contracts-tag-last";
        if ((last || aid == CareerPoseAid.Aid + ":contracts-tag-first") && _aid.Pose(CareerPoseAid.Aid + ":contracts-hollywood"))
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
            _contracts.Pick(offers[0].Id, Negotiation.None);
            _host.FocusKey(CareerContractsPage.OfferRowPrefix + (last ? offers.Count - 1 : 1).ToString(CultureInfo.InvariantCulture));
            return true;
        }

        // career:roster-shelf fills the roster aid's shelf to eight gangs, and roster-blank opens its blank log on the typed
        // name. On roster-picked Hollywood Hellcats' log lies open with the cursor on OPEN, and on roster-scuttle its
        // SCUTTLE asks. On roster-contract Rusty Gulls take the board's first offer and their log lies open.
        string? roster = aid.StartsWith(CareerPoseAid.Aid + ":roster-", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 8)..] : null;
        if (roster is "shelf" or "blank" or "ironman" or "picked" or "options" or "scuttle" or "contract" && _aid.Pose(CareerPoseAid.Aid))
        {
            // Roster-ironman is the blank log with Ironman on; on roster-options Hollywood Hellcats lie open, started on these.
            var options = new CareerOptions(CareerRegion.Colorado, StartingPosition.Notorious, CareerEconomy.Harsh, PilotDeath: false, Ironman: true);
            foreach (string gang in new[] { "Rusty Gulls", "Black Kestrels", "Gulf Raiders", "Hollywood Hellcats", "Salton Sea Dogs", "Red Mesa Flyers" })
            {
                _career.Start(gang, roster == "options" && gang == "Hollywood Hellcats" ? options : null);
            }

            if (roster == "contract" && _career.Open("Rusty Gulls"))
            {
                _career.Accept(_career.Current!.Voyage.Board.Offers[0].Id);
            }

            _career.Close();
            static OriginalRow Press(string key) => new(key, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null);
            int picked = _career.Careers.ToList().IndexOf(roster == "contract" ? "Rusty Gulls" : "Hollywood Hellcats");
            bool blank = roster is "blank" or "ironman";
            if (roster is not "shelf")
            {
                _shelf.Activate(Press(blank ? CareerRosterShelf.BlankKey : CareerRosterPage.GangRowPrefix + picked.ToString(CultureInfo.InvariantCulture)));
            }

            if (roster == "ironman")
            {
                _shelf.Activate(Press(CareerRosterPage.MorePrefix + (CareerRosterContent.OptionRows - 1).ToString(CultureInfo.InvariantCulture)));
            }

            if (roster == "scuttle")
            {
                _shelf.Activate(Press(CareerRosterShelf.ScuttleKey));
            }

            return true;
        }

        // career:captain is the captain page back at its third question, the cursor on another answer than the picked one. On
        // captain-done every question is answered. On captain-stats a point is still to be placed.
        if (aid is CareerPoseAid.Aid + ":captain" or CareerPoseAid.Aid + ":captain-done" or CareerPoseAid.Aid + ":captain-stats")
        {
            bool stats = aid.EndsWith("stats", StringComparison.Ordinal), done = stats || aid.EndsWith("done", StringComparison.Ordinal);
            (_roster.Draft, _roster.Options) = ("The Night Herons", CareerOptions.Default);
            _captain.Pose(PosedCaptain(done), done ? CaptainQuestion.Words : CaptainQuestion.Left, stats ? new[] { 0, 0, 2, 0, 1, 0 } : null);
            OpenCaptain();
            _host.FocusKey(stats ? CareerCaptainPage.StatUpPrefix + "4" : done ? CareerCaptainPage.StartKey : CareerCaptainPage.AnswerPrefix + "1");
            return true;
        }

        // legends-briefing:<seconds> holds the playing briefing's reveal that far in, as campaign-briefing:<seconds> does.
        const string Reveal = CareerPoseAid.Aid + ":legends-briefing:";
        if (aid.StartsWith(Reveal, StringComparison.Ordinal) && double.TryParse(aid[Reveal.Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
            && _aid.Pose(CareerPoseAid.Aid + ":legends-briefing"))
        {
            AdvanceBriefing(0d);
            for (double t = 0d; t < seconds; t += 0.05)
            {
                AdvanceBriefing(0.05);
            }

            return true;
        }

        if (PoseFlightCheck(aid) || PoseDebrief(aid))
        {
            return true;
        }

        // The reputation aid with two pilots defected to the last rival, so the rivals run past their page, scrolled to it.
        if (aid == CareerPoseAid.Aid + ":standing-rivals" && _aid.Pose(CareerPoseAid.Aid + ":reputation"))
        {
            var state = _career.Current!;
            string gang = CareerReputationContent.Gauged(state).Last(f => state.Rivals.Of(f) != null);
            for (int n = 0; n < 2; n++)
            {
                state.Rivals.Join(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.Crew.StartingSkill, state.Tunes), gang, state.Planes[0].Build.Airframe, state.Tunes);
            }

            RevealStanding(gang);
            _host.FocusKey(CareerStandingSpread.StandingRowPrefix + CareerReputationContent.Gauged(state).IndexOf(gang).ToString(CultureInfo.InvariantCulture));
            return true;
        }

        // The ledger aid with a fee that pays three more paydays in full, then two sales the ledger sums into one line. The week
        // has money in and out, and the entries scroll. One advance: a payday's pending event would stop a second.
        if (aid == CareerPoseAid.Aid + ":ledger-payday" && _aid.Pose(CareerPoseAid.Aid + ":ledger"))
        {
            var state = _career.Current!;
            state.Ledger.Earn(state.Day, LedgerCategory.ContractFee, 6700, "aid");
            state.AdvanceDays(3 * CareerTunes.DaysPerWeek);
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, 840, "aid");
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, 400, "aid");
            return true;
        }

        // The hangar aid's two queued repairs, a contract taken and raiders closing in. The captain and two pilots are hurt
        // and the radio room is in the yard, so facts fall across both weeks and one later.
        if (aid == CareerPoseAid.Aid + ":timeline" && _aid.Pose(CareerPoseAid.Aid + ":hangar"))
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

        if (aid == CareerPoseAid.Aid + ":contracts-taken" && _aid.Pose(CareerPoseAid.Aid + ":bridge"))
        {
            OpenTab(1);
            return true;
        }

        // Hollywood's board with a full radio room, its longest story taken with every point on the fee. THE JOB then
        // carries the story, the bonuses and the negotiated line together (G94).
        if (aid == CareerPoseAid.Aid + ":contracts-story" && _aid.Pose(CareerPoseAid.Aid + ":contracts-hollywood"))
        {
            var state = _career.Current!;
            state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
            state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
            (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
            var longest = state.Voyage.Board.Offers.MaxBy(o => CareerContractsContent.Story(state, o, _career.Weather)?.Length ?? 0)!;
            int points = state.Jobs.NegotiationPointsFor(longest);
            _career.Accept(longest.Id, longest.Tip ? new Negotiation(0, points, 0) : new Negotiation(points, 0, 0));
            return true;
        }

        // The map aid's gang with raiders met on the crossing, their raid on the Contracts spread.
        if (aid == CareerPoseAid.Aid + ":contracts-raid" && _aid.Pose(CareerPoseAid.Aid + ":map"))
        {
            (_career.Current!.Jobs.PendingDefence, _career.Current.Jobs.PendingDefenceKind) = (_career.Current.Voyage.Moored, DefenceKind.Crossing);
            OpenTab(1);
            return true;
        }

        // The bridge aid's Chart under the box B raises before closing the log.
        if (aid == CareerPoseAid.Aid + ":chart-leave" && _aid.Pose(CareerPoseAid.Aid + ":bridge"))
        {
            Back();
            return true;
        }

        // The bridge aid's Chart come back to from the Contracts spread, seen open first, so the log flies home.
        if (aid == CareerPoseAid.Aid + ":chart-close" && _aid.Pose(CareerPoseAid.Aid + ":bridge"))
        {
            OpenTab(1);
            See();
            OpenTab(0);
            return true;
        }

        // The bridge aid's Contracts spread seen open, then the Crew tab, so under --menu-time a leaf turns forward. Turn-back turns
        // from the Crew tab back to Contracts.
        bool back = aid == CareerPoseAid.Aid + ":turn-back";
        if ((back || aid == CareerPoseAid.Aid + ":turn") && _aid.Pose(CareerPoseAid.Aid + ":bridge"))
        {
            OpenTab(back ? 3 : 1);
            ComposeOnce();
            OpenTab(back ? 1 : 3);
            return true;
        }

        // The flight check seen with the roster on top, then wingman 1's pilot list lifted, so the roster turns up over the clip.
        // Sheet-flip-back turns the roster back down over that lifted list.
        bool flipBack = aid == CareerPoseAid.Aid + ":sheet-flip-back";
        if ((flipBack || aid == CareerPoseAid.Aid + ":sheet-flip") && PoseFlightCheck(CareerPoseAid.Aid + (flipBack ? ":flight-pilots" : ":flight-check")))
        {
            ComposeOnce();
            if (flipBack)
            {
                _sorties[1].Back();
            }
            else
            {
                _sorties[1].Activate(new OriginalRow(CareerSortieFlightCheck.PilotKeyPrefix + "1", string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            }

            return true;
        }

        // The hangar aid turned to the hold. It holds every ammunition kind and a spare gun for each calibre the gang
        // flies, rockets and an engine.
        if (aid == CareerPoseAid.Aid + ":hold" && _aid.Pose(CareerPoseAid.Aid + ":hangar"))
        {
            var hold = _career.Current!.Hold;
            foreach (var calibre in _career.Current.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().Distinct())
            {
                foreach (var kind in Enum.GetValues<AmmoKind>())
                {
                    hold.AddRounds(new AmmoLine(calibre, kind), 500 * ((int)kind + 1));
                }

                hold.AddGuns(new GunStock(calibre), 1);
            }

            hold.AddRockets(CSVM.Flight.Weapons.Loadout.StockOrdnance, 16);
            hold.AddEngines(EngineStock.Of(_career.Current.Planes[0].Build.Airframe, _career.Current.Planes[0].Build.Engine), 1);
            Hangar.TurnTo(HangarLeaf.Hold);
            return true;
        }

        // The hangar turned to the treasures, the last two of them refused a buyer.
        if (aid == CareerPoseAid.Aid + ":treasure" && _aid.Pose(CareerPoseAid.Aid + ":hangar"))
        {
            foreach (int i in Enumerable.Range(0, 6))
            {
                _career.Current!.Spoils.StowTreasure(new Treasure(Treasure.Ids[i], 15_000 + (i * 2_500), i > 3 ? 0 : null));
            }

            Hangar.TurnTo(HangarLeaf.Treasure);
            return true;
        }

        // The hangar aid's fourth plane picked (its engine damaged, its repair past the cash), or its second stripped.
        // The tickets aid strips the first too, so its repair and refit share a ticket, and picks it.
        bool stripped = aid == CareerPoseAid.Aid + ":hangar-stripped", tickets = aid == CareerPoseAid.Aid + ":hangar-tickets";
        if ((stripped || tickets || aid == CareerPoseAid.Aid + ":hangar-picked") && _aid.Pose(CareerPoseAid.Aid + ":hangar"))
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

        // The zeppelin aid on the Zeppelin tab, the cells picked: a shipyard, the deck at its top, the gun deck
        // too dear. Away is the start port, no shipyard, the cells wrecked and a prize waiting. Hull picks the hull's row instead, livery the livery's. Logo
        // picks the logo's, and the last picture of the decals folder where it has any.
        bool away = aid == CareerPoseAid.Aid + ":zeppelin-away", hull = aid == CareerPoseAid.Aid + ":zeppelin-hull", livery = aid == CareerPoseAid.Aid + ":zeppelin-livery", logo = aid == CareerPoseAid.Aid + ":zeppelin-logo";
        if ((away || hull || livery || logo || aid == CareerPoseAid.Aid + ":zeppelin") && _aid.Pose(CareerPoseAid.Aid + (away ? ":bridge" : ":zeppelin")))
        {
            var state = _career.Current!;
            if (away)
            {
                state.Zeppelin.WreckGasCells();
                state.Spoils.RestorePrizes(Array.Empty<KeyValuePair<GoodsKind, int>>(), Array.Empty<PlaneInstance>(),
                    new[] { new ZeppelinPrize("kyritz", 3 * state.Tunes.Market.ZeppelinPrizePerThreat, ShipNames.Shipped.PoolOf("german")[1]) });
            }

            OpenTab(6);
            string cells = hull ? CareerZeppelinSpread.HullKey : livery ? CareerZeppelinSpread.LiveryKey : logo ? CareerZeppelinSpread.LogoKey : CareerZeppelinSpread.ModuleRowPrefix + ((int)ZeppelinModule.GasCells).ToString(CultureInfo.InvariantCulture);
            _pages[6].Activate(new OriginalRow(cells, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            if (logo && UI.Hangar.DecalFolder.Current.Pictures.Count > 0)
            {
                cells = CareerZeppelinSpread.DecalPrefix + (UI.Hangar.DecalFolder.Current.Count - 1).ToString(CultureInfo.InvariantCulture);
                _pages[6].Activate(new OriginalRow(cells, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            }

            _host.FocusKey(cells);
            return true;
        }

        // Hollywood picked on the chart, TRAVEL focused; voyage presses it. The hunted chart has heat past the closed line
        // over the Northwest, so COMING EVENTS names the hunted region. On chart-cursor B has closed the pin, the cursor on its port.
        bool hunted = aid == CareerPoseAid.Aid + ":chart-hunted", voyage = aid == CareerPoseAid.Aid + ":voyage", cursor = aid == CareerPoseAid.Aid + ":chart-cursor";
        bool continued = aid == CareerPoseAid.Aid + ":voyage-continued", held = continued || aid == CareerPoseAid.Aid + ":voyage-held";

        // chart-<port id> picks that port in Hollywood's place.
        string chartAt = CareerPoseAid.Aid + ":chart-";
        var chartPort = aid.StartsWith(chartAt, StringComparison.Ordinal) ? CareerPorts.Of(aid[chartAt.Length..]) : null;
        if (held && _aid.Pose(CareerPoseAid.Aid + ":map"))
        {
            PoseHeld(continued);
            return true;
        }

        if ((aid is not (CareerPoseAid.Aid + ":chart" or CareerPoseAid.Aid + ":map") && !hunted && !voyage && !cursor && chartPort == null) || !_aid.Pose(CareerPoseAid.Aid + ":map"))
        {
            return _aid.Pose(aid);
        }

        if (hunted)
        {
            (_career.Current!.Notoriety.Heat, _career.Current.Notoriety.HeatRegion) = (80, CareerRegion.Northwest);
        }

        OpenTab(0);
        string pin = CareerChartPage.PortRowPrefix + CareerPorts.All.ToList().FindIndex(p => p.Id == (chartPort?.Id ?? "hollywood")).ToString(CultureInfo.InvariantCulture);
        _pages[0].Activate(new OriginalRow(pin, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
        _host.FocusKey(CareerChartPage.TravelKey);
        if (cursor)
        {
            _pages[0].Back();
        }

        if (voyage)
        {
            // Seen first, so under --menu-time the zeppelin glides rather than the hub's notes dropping.
            ComposeOnce();
            _pages[0].Activate(new OriginalRow(CareerChartPage.TravelKey, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
        }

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

        if (tab == 0 && Chart.Skip())
        {
            return true;
        }

        do
        {
            tab = (tab + Math.Sign(direction) + Tabs.Length) % Tabs.Length;
        }
        while (Closed(tab));

        OpenTab(tab);
        return true;
    }

    /// <summary>Steps the showing page's filter, <paramref name="direction"/> -1 or 1 (<see cref="CareerLogbookPage.StepFilter"/>);
    /// false where the page has none.</summary>
    public bool StepFilter(int direction) => SortiePage == null && direction != 0 && (Page?.StepFilter(Math.Sign(direction)) ?? false);

    /// <inheritdoc/>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        // Every screen shown counts, so one left and come back to opens its lists at their tops.
        _ = _chrome.Visit();
        if (IsGuest)
        {
            _guest.BuildRows(rows, _career.Following);
            return;
        }

        if (IsCoop)
        {
            _coop.BuildRows(rows);
            return;
        }

        SortiePage?.BuildRows(rows);
        Shelf?.BuildRows(rows);
        if (Page is not { } page)
        {
            return;
        }

        _last = Tab > 0 ? Tab : _last;
        for (int i = 0; i < Tabs.Length; i++)
        {
            rows.Add(CareerLogbookChrome.TabRow(TabKey(i), Lines.Text(Tabs[i].Line), i) with { Enabled = !Closed(i) });
        }

        if (page.Spread)
        {
            rows.Add(CareerLogbookChrome.LogCover(LogCoverKey));
        }

        page.BuildRows(rows);

        // A co-op guest's copy of its host's career only browses: every row that acts greys, as a refused one does. A host's
        // leave keeps the Hangar's, the Crew's and the Market's rows live, each a request. A refit visit's go as one at BOOK THE WORK.
        bool allowed = _career.Relay != null && Tabs[Tab].Screen is OriginalScreen.CareerHangar or OriginalScreen.CareerCrew or OriginalScreen.CareerPort;
        for (int i = 0; _career.Following && i < rows.Count; i++)
        {
            if (!allowed && !Array.Exists(Browsing, key => rows[i].Key.StartsWith(key, StringComparison.Ordinal)))
            {
                rows[i] = rows[i] with { Enabled = false };
            }
        }
    }

    /// <inheritdoc/>
    public void Lists(List<OriginalList> lists)
    {
        Page?.Lists(lists);
        SortiePage?.Lists(lists);
    }

    /// <summary>A sideways step on a sortie step's focused row, such as the armourer's chit stepping a mount's load, or on a
    /// refit's paint box.</summary>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction) =>
        SortiePage?.StepSideways(rows, focus, direction) ?? (Tab == 2 && (Hangar.Refit?.StepSideways(rows, focus, direction) ?? false));

    /// <summary>An up or down press that scrolls text. It is a sortie step's document under its focused row (the debrief's
    /// report), or a tab's with no rows (the Ledger's). False where the press moves the focus.</summary>
    public bool StepVertical(IReadOnlyList<OriginalRow> rows, int focus, int direction) =>
        SortiePage?.StepVertical(rows, focus, direction) ?? Page?.StepVertical(direction) ?? false;

    /// <summary>A click on no row puts the roster's open log back, or goes to the page showing, whose sheet it may close
    /// (<see cref="CareerLogbookPage.ClickOff"/>). When that closed nothing, a click off a spread's paper closes it onto the
    /// Chart, as Back does. A click on the paper does nothing.</summary>
    public bool CloseDropdown()
    {
        if ((Tab == 0 && Chart.Skip()) || ((Shelf ?? Page)?.ClickOff() ?? false))
        {
            return true;
        }

        if (Tab <= 0 || !Page!.Spread || _host.Pointer is not { } at || CareerLogbookChrome.LogCover(LogCoverKey).Contains(at.X, at.Y))
        {
            return false;
        }

        OpenTab(0);
        return true;
    }

    /// <inheritdoc/>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (IsGuest && row.Key == CareerGuestPage.LogKey)
        {
            OpenTab(0);
            return null;
        }

        if (IsGuest)
        {
            _guest.Activate(row);
            return null;
        }

        if (IsCoop)
        {
            if (row.Key == CareerCoopPage.ChartKey)
            {
                LeaveCoop();
            }
            else if (row.Key == CareerCoopPage.NetworkKey)
            {
                ToggleCoop();
            }
            else
            {
                _coop.Activate(row);
            }

            return null;
        }

        if (SortiePage is { } sortie)
        {
            return sortie.Activate(row);
        }

        // A press while the zeppelin glides only lands it.
        if (Tab == 0 && Chart.Skip())
        {
            return null;
        }

        int tab = Array.FindIndex(Tabs, t => TabKeyPrefix + t.Word == row.Key);
        if (tab >= 0)
        {
            OpenTab(tab);
        }
        else
        {
            (Page ?? Shelf)?.Activate(row);
        }

        // A key's or a pad's pick goes on to the right page's action; a click only picks.
        if (!_host.Press.Pointer && Page is { } page && page.ActionAfter(row, ShownRows()) is { } action)
        {
            _host.FocusKey(action);
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Back()
    {
        if (IsGuest)
        {
            return _guest.Back();
        }

        if (IsCoop)
        {
            LeaveCoop();
            return true;
        }

        if ((Tab == 0 && Chart.Skip()) || BackToPick() || (Page?.Back() ?? false) || (SortiePage?.Back() ?? false) || (Shelf?.Back() ?? false))
        {
            return true;
        }

        // A spread closes onto the chart; the chart asks before putting the log back on the shelf, which leaves the career.
        if (Tab > 0)
        {
            OpenTab(0);
        }
        else if (_career.Following)
        {
            // A guest's Chart closes onto its CO-OP page, where LEAVE leaves the session.
            _host.Open(OriginalScreen.CareerGuest);
            _host.FocusKey(CareerGuestPage.LogKey);
        }
        else if (Tab == 0 && _career.Current is { } state)
        {
            _host.RaiseDialog(Lines.Format("career.close_the_log_of", state.Name), Campaign.DialogIcon.Query,
                new OriginalDialogAnswer(OriginalShell.DialogYesKey, Campaign.CampaignBoards.DialogLeftKey, Lines.Text("career.ok"), () => Leave(state.Name)),
                new OriginalDialogAnswer(OriginalShell.DialogNoKey, Campaign.CampaignBoards.DialogRightKey, Lines.Text("career.cancel"), null));
        }
        else
        {
            Leave(null);
        }

        return true;
    }

    /// <inheritdoc/>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        layers.AuthoredWidth = BoardFit.WideWidth;
        See();
        if (IsGuest)
        {
            _guest.Compose(rows, focus, layers);
            return;
        }

        if (IsCoop)
        {
            _coop.Compose(rows, focus, layers);
            return;
        }

        if (Shelf is { } shelf)
        {
            shelf.ComposeTable(layers);
            shelf.Compose(rows, focus, layers);
            return;
        }

        CareerLogbookChrome.ComposeTable(_career.Current, layers, (Tab == 0 ? Chart.Day : null) ?? CareerChartPage.HeldDay(_career.Current));
        CareerLogbookChrome.ComposeRailHints(layers, _host.Hint(Bindings.InputAction.MenuPreviousTab), _host.Hint(Bindings.InputAction.MenuNextTab));
        SortiePage?.Compose(rows, focus, layers);
        if (Page is not { } page)
        {
            return;
        }

        int tab = Tab;
        var log = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        page.ComposeTable(layers);
        // While the log flies in, the spread waits unseen. Its rows still take a press, which acts on the page arriving.
        float? flying = page.Spread ? Motion.Flying(LogbookArrival.Open) : null;
        if (flying == null)
        {
            page.Compose(rows, focus, log);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            bool focused = i == focus && !_host.DialogOpen;
            if (i < Tabs.Length)
            {
                _chrome.ComposeTab(rows[i], i == tab, focused, layers);
            }
            else if (!rows[i].Covers && flying == null)
            {
                page.ComposeRow(rows[i], focused, i, log);
            }
        }

        if (page.Spread)
        {
            // The log opens over the chart, whose paper its veil dims and its pages cover (PLAN-career-logbook A3).
            ((CareerChartPage)_pages[0]).ComposeUnder(layers);
            ComposeSpread(layers, log, flying);
            _shown = flying == null ? log : _shown;
        }
        else
        {
            layers.AddPage(log, 0f);
        }
        if (tab == 0 && Motion.Flying(LogbookArrival.Close) is { } back)
        {
            // The log flies back to its corner over the chart's paper, and the veil goes.
            ComposeFlight(layers, 1f - back, 1f - LogbookMotion.Ease(Motion.Progress(LogbookArrival.Close, 0d, LogbookMotion.VeilOutTime)));
        }
    }

    /// <summary>Runs the motion's clock on <paramref name="seconds"/>, then lets a landed voyage raise its event. True while the
    /// logbook's table shows and an arrival plays, so the screen is composed again. At rest only the panels that follow the
    /// clock move (<see cref="ComposedBoardView.PoseMoving"/>).</summary>
    public bool Advance(double seconds)
    {
        bool moved = Owns(_host.Screen) && Motion.Advance(seconds) && Place != LogbookPlace.Off;
        Chart.Settle();
        return StepAwaited() || moved;
    }

    /// <summary>The Legends briefing's clock, run once a frame by the presentation: arriving on the briefing step plays
    /// the reveal and the narration from the start. True while the reveal runs.</summary>
    public bool AdvanceBriefing(double seconds)
    {
        var showing = _host.Screen == OriginalScreen.CareerBriefing ? Draft?.Story?.Playing : null;
        if (showing != _playing)
        {
            _playing = showing;
            showing?.Restart();
        }
        else
        {
            showing?.Advance(seconds);
        }

        return showing is { Complete: false };
    }

    /// <summary>Opens the gang roster, the career's door from the main menu.</summary>
    public void Open()
    {
        _career.Close();
        ClearDraft();
        _host.Open(OriginalScreen.CareerRoster);
    }

    /// <summary>Opens the debrief of a flown sortie whose result the open career already holds.
    /// False, opening nothing, when no career is open.</summary>
    public bool ShowDebrief(CareerDebriefReturn debrief)
    {
        // A new debrief may land on the one showing, FLY AGAIN's, so it counts as a visit of its own.
        _chrome.Turn();
        return _sortie.ShowDebrief(debrief);
    }

    /// <summary>Opens the guest's page on a door joined to a career host (<see cref="NetPlayFeature.FollowsCareer"/>). The
    /// host's Chart opens over it once the host's career has arrived. False, opening nothing, off such a door.</summary>
    public bool OpenGuest()
    {
        if (_net() is not { IsCoopGuest: true, FollowsCareer: true })
        {
            return false;
        }

        Hangar.LeaveRefit();
        _career.Close();
        _host.CloseDialog();
        _host.Open(OriginalScreen.CareerGuest);
        _host.FocusKey(CareerGuestPage.LeaveKey);
        _landing = true;
        return true;
    }

    /// <summary>A co-op guest's launch once its career host has launched (<see cref="NetPlayFeature.CareerGuestExit"/>),
    /// or null, whatever page shows. It carries the host's chart and orders, as the host's own launch does.</summary>
    public MenuExit? GuestLaunch() =>
        _net() is { IsCoopGuest: true } door && door.CareerGuestExit() is { } exit ? exit with { Orders = _sortie.GuestOrders(exit.Word) } : null;

    /// <summary>One frame of a career's co-op. A host names the gang in its advert, no mission, and the board it shows. On the
    /// flight check it settles the guests' picks and sends its draft; after a sortie it names the result. A guest moves
    /// between its page and its host's sortie screens as the host does. Returns whether the picture changed.</summary>
    public bool StepCoop()
    {
        if (_net() is { IsCoopGuest: true, FollowsCareer: true } guest)
        {
            _sortie.HearOrders(guest);
            return FollowsHost && StepGuest(guest);
        }

        if (_net() is not { IsCoopHost: true, Released: false } door || _career.Current is not { } state)
        {
            // A door that closes under an act's draft takes its guests' seats along.
            _sortie.Sortie?.SeatSpareGuests(0);
            return false;
        }

        door.Offer(SessionAdvertMessage.NoMission, state.Name, 1);
        if (_sortie.GuestResult is { } result)
        {
            door.HostFlow.ShowCareerResult(result.Met, result.Fee, result.Kills);
        }

        var board = _host.Screen switch
        {
            OriginalScreen.CareerBriefing => NetCoopScreen.Briefing,
            OriginalScreen.CareerFlightCheck => NetCoopScreen.FlightCheck,
            _ => _sortie.GuestResult != null ? NetCoopScreen.Debrief : NetCoopScreen.Cabin,
        };
        door.ShowCoop(board, SessionAdvertMessage.NoMission, 0, 0);

        // A guest's action changes the career as the host's own press would, and the save below carries it to every guest.
        // It waits while a refit lies on the table, whose scrap would put the career back without it.
        int applied = Hangar.Refit == null ? _career.ApplyGuests(door.TakeCareerRequests(), door.HostFlow.DecalText()) : 0;

        // Every guest browses the career as it was last saved (G68); a guest that joins later hears it on its first step.
        if (_sortie.Packed(door.HostFlow) is { } saved)
        {
            door.TellCareer(saved.Text, CoopCareerKind.Saved, saved.Pictures);
        }

        // The debrief goes under the debrief board's round, which each guest's flow checks it against (G69).
        if (board == NetCoopScreen.Debrief && _sortie.DebriefWord is { } debrief)
        {
            door.TellCareer(debrief, CoopCareerKind.Debrief);
        }

        if (board is NetCoopScreen.Briefing or NetCoopScreen.FlightCheck)
        {
            _sortie.StepHost(door);
        }

        return applied > 0;
    }

    /// <summary>A co-op guest's career leaves with its link: the host's career it followed closes unsaved.</summary>
    public void DropGuest()
    {
        if (_career.Following)
        {
            // Scrapped while still followed, so the visit ends and the host's career is never put back.
            Hangar.LeaveRefit();
            _career.Close();
        }

        // ⚠ A debrief left standing keeps FollowsHost true, and the shell then reopens the games list every frame.
        _sortie.DropGuest();
        _career.Relay = null;
    }

    /// <summary>A co-op guest on its host's sortie screens asks before leaving the session, as its page's LEAVE does.</summary>
    internal bool AskLeave() => _guest.Back();

    /// <summary>Opens the host's co-op page, the Chart's CO-OP, with the cursor on its network plaque.</summary>
    internal void OpenCoop()
    {
        _host.Open(OriginalScreen.CareerCoop);
        _host.FocusKey(CareerCoopPage.NetworkKey);
    }

    /// <summary>The co-op page's HOST CO-OP: asks Game and Player Information, then opens the career's co-op door for
    /// up to three guests. CLOSE NETWORK shuts it. A door the games list opened is left alone.</summary>
    internal void ToggleCoop()
    {
        if (_net() is not { } door)
        {
            return;
        }

        if (door.IsCoopHost)
        {
            door.Close();
            return;
        }

        if (door.Stage is not (NetDoorStage.Shut or NetDoorStage.Failed))
        {
            return;
        }

        _ask(NetSessionKind.CampaignCoop, () =>
        {
            door.Close();
            door.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
            StepCoop();
            if (door.Fault.Length > 0)
            {
                _host.RaiseDialog(Lines.Format("career.the_network_did_not", door.Fault), Campaign.DialogIcon.Warning,
                    new OriginalDialogAnswer(OriginalShell.DialogYesKey, Campaign.CampaignBoards.DialogLeftKey, Lines.Text("career.ok"), null));
            }
        });
    }

    /// <summary>C22's seam for a Legends debrief: tells the guests the mission's result and its fee.</summary>
    internal void TellGuests(SortieEnding ending, int fee) => _sortie.TellGuests(ending, fee);

    /// <summary>REPLAY on the briefing step, or its key or pad binding: the reveal and the narration start over. False
    /// where no briefing plays.</summary>
    internal bool ReplayBriefing()
    {
        _playing?.Restart();
        return _playing != null;
    }

    /// <summary>The FLY of the taken contract, a base defence and an event sortie among them: opens its briefing. While its
    /// generated world is still being made, a Loading box stands over the page. Its Cancel leaves the page as it was.</summary>
    internal void FlyContract()
    {
        if (_career.Following || _career.Current?.Jobs.ActiveContract is not { } contract)
        {
            return;
        }

        if (Campaign.SortieGround.Ready(contract, _host.Data))
        {
            OpenSortie(Campaign.CareerSortieDraft.Open(_career, _host.Data));
            return;
        }

        RaiseLoading(Lines.Text("career.cancel"), () => _awaited = null);
        _awaited = (contract.Id, contract.Seed, _host.Screen);
    }

    /// <summary>Opens the sortie's briefing over a fresh draft; a co-op guest opens none of its own.</summary>
    internal void OpenSortie(Campaign.CareerSortieDraft draft)
    {
        if (!_career.Following)
        {
            _sortie.Open(draft);
        }
    }

    /// <summary>Scrolls <paramref name="faction"/>'s row into view on the Standing spread, for a pose that focuses it.</summary>
    internal void RevealStanding(string faction) => ((CareerStandingSpread)_pages[7]).Reveal(faction);

    /// <summary>Leaves with the sortie's order, the flight check's LAUNCH; null while the picks make none.</summary>
    internal MenuExit? Launch() => _sortie.Launch();

    /// <summary>The debrief's way on: the salvage while a pool waits, else the Chart.</summary>
    internal void LeaveDebrief() => _sortie.LeaveDebrief();

    /// <summary>Raises a pending event's box, as arriving at the Chart does.</summary>
    internal void AskEvent() => Bridge.AskEvent();

    /// <summary>Opens the Chart, raising a pending event's box on arrival.</summary>
    internal void OpenBridge() => OpenTab(0);

    /// <summary>Opens the debrief's salvage sheet while a pool waits, else the Chart.</summary>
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

    /// <summary>Opens the Hangar tab with a refit of plane <paramref name="plane"/> on the table.</summary>
    internal void ShowBlueprint(int plane)
    {
        OpenTab(2);
        Hangar.ShowBlueprint(plane);
    }

    /// <summary>Opens the captain page for the gang named on the roster, on the first answer.</summary>
    internal void OpenCaptain()
    {
        _captain.Ready();
        _host.Open(OriginalScreen.CareerCaptain);
        _host.FocusKey(_captain.AnswerKey);
    }

    /// <summary>Opens the captain page on the open career's captain, EDIT in the captain's file.</summary>
    internal void EditCaptain()
    {
        if (_career.Current is { } state)
        {
            _captain.Edit(state);
            OpenCaptain();
        }
    }

    /// <summary>Back from there to the captain's file, the cursor on EDIT.</summary>
    internal void LeaveCaptain()
    {
        _captain.Clear();
        OpenTab(3);
        _host.FocusKey(CareerCrewSpread.EditKey);
    }

    /// <summary>Starts the gang named on the roster under <paramref name="captain"/> with <paramref name="stats"/> and opens its Chart.</summary>
    internal void StartGang(OwnCaptain captain, IReadOnlyList<int> stats)
    {
        if (_career.Start(_roster.Draft, _roster.Options, captain, stats))
        {
            ClearDraft();
            OpenBridge();
        }
    }

    /// <summary>Typed characters and Backspace into the name box: the roster's new gang's, the captain's, the refit's or the ship's.</summary>
    internal bool TypeText(MenuCommands commands, List<string> cues) =>
        CapturingText && (_host.Screen == OriginalScreen.CareerRoster ? _roster.Type(commands) : _host.Screen == _captain.Screen ? _captain.Type(commands, cues) : Tab == 6 ? ZeppelinTab.Type(commands, cues) : Hangar.Refit!.Type(commands, cues));

    /// <summary>Opens the last spread shown, the closed log's door.</summary>
    internal void OpenLast() => OpenTab(Closed(_last) ? 1 : _last);

    /// <summary>Opens tab <paramref name="tab"/> with the cursor on its plate. The chart raises a pending
    /// event's box, as arriving at the bridge does.</summary>
    internal void OpenTab(int tab)
    {
        if (Closed(tab))
        {
            return;
        }

        // Leaving the Hangar tab takes a refit off the table, unbooked, as its Back would, asking first when it changed. Its
        // plate on the hold or the treasures turns back.
        if (Tab == 2 && tab != 2)
        {
            if (Hangar.AskLeave(() => OpenTab(tab)))
            {
                return;
            }

            Hangar.LeaveRefit();
        }
        else if (Tab == 2)
        {
            Hangar.TurnTo(HangarLeaf.Deck);
        }

        _host.Open(Tabs[tab].Screen);
        _host.FocusKey(TabKey(tab));
        if (tab == 0)
        {
            AskEvent();
        }
    }

    /// <summary>Turns a leaf over the spread showing, as moving between tabs does: a page turning inside its tab, such as
    /// the hangar deck's hold.</summary>
    internal void TurnLeaf(bool backward)
    {
        Motion.Arrive(LogbookArrival.Turn, backward);
        _chrome.Turn();
        (_leaving, LeafFaces) = (_shown, null);
    }

    // The aids' captain. Done, every question is answered, with parting words of the player's own at their longest.
    private static OwnCaptain PosedCaptain(bool done) => new("Ida", "Comet", "Marlowe", CaptainPronoun.She)
    {
        Photo = "pilot_woman_05",
        Answers = new Dictionary<CaptainQuestion, string>
        {
            [CaptainQuestion.From] = "harbour",
            [CaptainQuestion.Before] = "freight",
            [CaptainQuestion.Left] = done ? "bank" : "crash",
            [CaptainQuestion.Seen] = done ? "menace" : string.Empty,
        },
        Words = done ? "I never miss a payday, a tailwind or a chance to be rude to a man with a badge." : null,
    };

    // The leaf's writing over strip frame `frame`, the leaf posed as build_leaf_turn poses it. Each strip of its length is cut
    // from the capture and drawn where the strip camera sees it. A strip facing up shows the right page's face, one turned past
    // upright the left's. The leaf rises along its length, so later strips draw over earlier.
    private static void ComposeLeafWriting(BoardLayers layers, int frame)
    {
        double theta = Math.PI * LogbookMotion.Posed(frame, LogbookMotion.TurnFrames, LogbookMotion.EaseInOut), lag = LeafLag * Math.Sin(theta);
        var line = new (double X, double Z)[LeafSteps + 1];
        var angle = new double[LeafSteps];
        for (int k = 0; k < LeafSteps; k++)
        {
            angle[k] = Math.Clamp(theta + (lag * (1d - (2d * (k + 0.5d) / LeafSteps))), 0d, Math.PI);
            line[k + 1] = (line[k].X + (Math.Cos(angle[k]) * LeafLength / LeafSteps), line[k].Z + (Math.Sin(angle[k]) * LeafLength / LeafSteps));
        }

        float spine = CareerLogbookChrome.RightPageX, middle = PlateMiddleY;
        float Near(double z) => StripCamera / (StripCamera - LeafRest - (float)z);
        var art = new BoardArt(BoardArtLibrary.Live, LeafFacesName);
        for (int s = 0; s < LeafStrips; s++)
        {
            int k0 = s * LeafSteps / LeafStrips, k1 = (s + 1) * LeafSteps / LeafStrips;
            float x0 = spine + ((float)line[k0].X * Near(line[k0].Z)), x1 = spine + ((float)line[k1].X * Near(line[k1].Z));
            float near = (Near(line[k0].Z) + Near(line[k1].Z)) / 2f, width = Math.Abs(x1 - x0);
            if (width < 0.05f)
            {
                continue;
            }

            float d0 = k0 * LeafLength / LeafSteps, d1 = k1 * LeafLength / LeafSteps;
            float source = Math.Cos(angle[(k0 + k1) / 2]) >= 0d ? spine + d0 : spine - d1;
            // A hair wider than its run, so neighbours meet without a seam.
            layers.Pictures.Add(new BoardPicture(art, Math.Min(x0, x1), middle + ((LeafTop - middle) * near), Width: width + 0.5f, Height: LeafHeight * near,
                Crop: new BoardCrop(source * LeafTexels, LeafTop * LeafTexels, (d1 - d0) * LeafTexels, LeafHeight * LeafTexels)));
        }
    }

    // The rail index of tab `screen`, -1 off the tabs.
    private static int TabOf(OriginalScreen screen) => Array.FindIndex(Tabs, t => t.Screen == screen);

    // Whether tab `tab` is closed: the market's and the trader's while raiders hold the trip between ports (#501). CONTRACTS, CREW
    // and ZEPPELIN stay open for the gang's own business, the port's board, recruits and shipyard offering nothing then.
    private bool Closed(int tab) => _career.Current?.Voyage.Held != null && Tabs[tab].Screen is OriginalScreen.CareerPort or OriginalScreen.CareerAircraft;

    // Composes the screen showing once, settled as at rest, so a pose's next motion leaves from what it showed.
    private void ComposeOnce()
    {
        var (pin, rows) = (Motion.Pin, new List<OriginalRow>());
        Motion.Pin = LogbookMotion.Settled;
        BuildRows(rows);
        Compose(rows, -1, new BoardLayers());
        Motion.Pin = pin;
    }

    // The rows as the shell sees them, the guest's greying included.
    private List<OriginalRow> ShownRows()
    {
        var rows = new List<OriginalRow>();
        BuildRows(rows);
        return rows;
    }

    // Back from the right page to the picked row (CareerLogbookPage.BackTo).
    private bool BackToPick()
    {
        // The focused key is read before the pick scrolls into view, which may shift the list's rows under the focus.
        string focused = _host.FocusedKey;
        if (Page?.PickKey() is not { } pick)
        {
            return false;
        }

        var rows = ShownRows();
        if (CareerLogbookPage.BackTo(pick, rows.Find(r => r.Key == focused), rows) is not { } to)
        {
            return false;
        }

        _host.FocusKey(to);
        return true;
    }

    // The co-op page's CHART and Back: the Chart, the cursor on its CO-OP.
    private void LeaveCoop()
    {
        OpenTab(0);
        _host.FocusKey(CareerChartPage.CoopKey);
    }

    // The next new gang starts from an empty name, the default options and a fresh captain, its log on the shelf.
    private void ClearDraft()
    {
        (_roster.Draft, _roster.Options) = (string.Empty, CareerOptions.Default);
        _captain.Clear();
        _shelf.Close();
    }

    // Leaves the career: onto the roster with the cursor on `gang`'s spine, else to the main menu. Leaving shuts the
    // career's co-op door, as leaving the campaign shuts the cabin's.
    private void Leave(string? gang)
    {
        if (_net() is { IsCoopHost: true } door)
        {
            door.Close();
        }

        if (gang == null)
        {
            _career.Close();
            _host.Open(OriginalScreen.TopLevel);
            return;
        }

        Open();
        if (_career.Careers.ToList().IndexOf(gang) is >= 0 and var spine)
        {
            _host.FocusKey(CareerRosterPage.GangRowPrefix + spine.ToString(CultureInfo.InvariantCulture));
        }
    }

    // Reads the arrival at the screen showing against the one last composed, and starts its motion. A leaf turns back to a tab
    // left of the last. A step between one sortie page's two screens, the debrief's report and salvage, rolls its clipboard's sheet.
    private void See()
    {
        var now = (Place, _host.Screen);
        if (now != _seen)
        {
            var arrival = LogbookMotion.ArrivalFor(_seen.Place, _seen.Screen, now.Place, now.Screen);
            bool backward = arrival == LogbookArrival.Turn && TabOf(now.Screen) < TabOf(_seen.Screen);
            if (arrival == LogbookArrival.Step && SortiePage is { } sortie && sortie.Shows(_seen.Screen))
            {
                (arrival, backward) = (LogbookArrival.Flip, sortie.RailStep(now.Screen) < sortie.RailStep(_seen.Screen));
            }

            Motion.Arrive(arrival, backward);
            (_leaving, _seen, LeafFaces) = (_shown, now, null);
        }
    }

    // The open log and the spread's writing `log`, laid as the flight, the opening or a leaf's turn has them. While the log
    // opens, the right page's writing shows as the cover swings off it and the left page's once the cover lands there. While a
    // leaf turns, the page it lands on keeps the last spread's writing and the page it uncovers shows the arriving one's. The
    // leaf and the cover are drawn over the writing, so none rides them (slots.json's frames).
    private void ComposeSpread(BoardLayers layers, BoardLayers log, float? flying)
    {
        int? swing = Motion.Strip(LogbookArrival.Open, LogbookMotion.FlightTime, LogbookMotion.SwingTime, LogbookMotion.OpenFrames);
        int? leaf = Motion.Strip(LogbookArrival.Turn, 0d, LogbookMotion.TurnTime, LogbookMotion.TurnFrames);
        if (flying is { } flown)
        {
            ComposeFlight(layers, flown, LogbookMotion.Ease(Motion.Progress(LogbookArrival.Open, 0d, LogbookMotion.VeilInTime)));
            return;
        }

        if (swing < 0)
        {
            // Landed and not yet opening: the flight's last pose.
            ComposeFlight(layers, 1f, 1f);
            return;
        }

        bool opening = swing < LogbookMotion.OpenFrames;
        var paper = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        CareerLogbookChrome.ComposeLog(paper, left: !opening);
        layers.AddPage(paper, 0f);
        var left = (0f, 0f, CareerLogbookChrome.RightPageX, (float)BoardFit.AuthoredHeight);
        var right = (CareerLogbookChrome.RightPageX, 0f, BoardFit.WideWidth - CareerLogbookChrome.RightPageX, (float)BoardFit.AuthoredHeight);
        var moving = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var writing = new BoardLayers { AuthoredWidth = BoardFit.WideWidth, Linear = true };
        if (opening && swing is { } s)
        {
            layers.AddPage(CareerLogbookChrome.Part(log, right), 0f);
            moving.Pictures.Add(CareerLogbookChrome.Picture("log_open", 80f, 24f, 910f, 576f, s, scale: 1f));
            ComposePlateWords(moving, s);
        }
        else if (leaf is { } l && (Motion.Backward ? l >= 0 : l < LogbookMotion.TurnFrames))
        {
            // A turn's poses run in the forward strip's order, so a backward turn starts past its last frame and lands before its first.
            bool back = Motion.Backward, lifting = back ? l >= LogbookMotion.TurnFrames : l < 0;
            var leaving = _leaving ?? new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            layers.AddPage(lifting ? leaving : CareerLogbookChrome.Part(leaving, back ? right : left), 0f);
            // Made while the leaf still lies, so its capture is ready before the first frame shows it.
            if (LeafFaces == null)
            {
                LeafFaces = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
                LeafFaces.AddPage(CareerLogbookChrome.Part(back ? leaving : log, left), 0f);
                LeafFaces.AddPage(CareerLogbookChrome.Part(back ? log : leaving, right), 0f);
            }

            if (!lifting)
            {
                layers.AddPage(CareerLogbookChrome.Part(log, back ? left : right), 0f);
                moving.Pictures.Add(CareerLogbookChrome.Picture("leaf_turn", 128f, 56f, 812f, 540f, l, scale: 1f));
                ComposeLeafWriting(writing, l);
            }
        }
        else
        {
            layers.AddPage(log, 0f);
        }

        layers.AddPage(moving, 0f);
        layers.AddPage(writing, 0f);
    }

    // The cover's words over the opening log's rendered plate while it faces up. The flat board turns no picture out of its
    // plane, so the words keep their shape. They move with the plate's middle, grow with its nearness and narrow by its slant.
    private void ComposePlateWords(BoardLayers layers, int frame)
    {
        double open = Math.PI * LogbookMotion.Posed(frame, LogbookMotion.OpenFrames, LogbookMotion.EaseSwing);
        float slant = (float)Math.Cos(open);
        if (slant < PlateWordsSlant)
        {
            return;
        }

        // The plate's middle turned about the spine's hinge (x across, z up), then seen from the strip's camera over the spine.
        float x = (PlateRun * slant) - (PlateRise * (float)Math.Sin(open));
        float z = HingeHeight + (PlateRun * (float)Math.Sin(open)) + (PlateRise * slant);
        float near = StripCamera / (StripCamera - z);
        var words = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var half = (CareerLogbookChrome.RightPageX, CareerLogbookChrome.LogY, CareerLogbookChrome.LogHalf, CareerLogbookChrome.LogHeight);
        CareerLogbookChrome.ComposeCoverWords(words, half, Lines.Text("career.flight_log"), _career.Current?.Name ?? string.Empty);
        words.Pivot = (CareerLogbookChrome.RightPageX + PlateRun, PlateMiddleY);
        words.Scale = near * slant;
        words.Shift = ((x * near) - PlateRun, 0f);
        layers.AddPage(words, 0f);
    }

    // The closed log's cover `p` of the way from its corner on the chart to the open log's right half, which the folded log
    // covers. Under it the log's veil stands at `veil` of its own opacity. The cover stays opaque, unlike the prototype's.
    private void ComposeFlight(BoardLayers layers, float p, float veil)
    {
        var shade = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        CareerLogbookChrome.ComposeVeil(shade, CareerLogbookChrome.LogVeil * veil);
        layers.AddPage(shade, 0f);
        var cover = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var half = (CareerLogbookChrome.RightPageX, CareerLogbookChrome.LogY, CareerLogbookChrome.LogHalf, CareerLogbookChrome.LogHeight);
        CareerLogbookChrome.ComposeCover(cover, LogbookMotion.Lerp(CareerChartPage.ClosedLog, half, p), Lines.Text("career.flight_log"), _career.Current?.Name ?? string.Empty);
        layers.AddPage(cover, 0f);
    }

    // Voyage-held: the map aid's trip to Hollywood held halfway by raiders, FIGHT THE RAIDERS offered (#501). The hold is laid on
    // the trip rather than rolled, so the pose holds on any seed. Voyage-continued: the fight over, CONTINUE TRAVEL pressed.
    private void PoseHeld(bool continued)
    {
        var state = _career.Current!;
        var from = state.Voyage.Moored;
        var trip = state.Travel("hollywood");
        state.Jobs.PendingEvent = null;
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, CareerTravel.Crossing(from, state.Voyage.Moored) ? DefenceKind.Crossing : DefenceKind.Ambush);
        state.Voyage.Held = (from, trip with { Ambush = true });
        OpenTab(0);
        if (continued)
        {
            state.Jobs.PendingDefence = null;
            _pages[0].Activate(new OriginalRow(CareerBridgePage.SkipKey, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
        }
    }

    // The refit's poses over the hangar aid. Refit-blueprint and -N open its first or Nth plane's work order. Refit takes the
    // first plane's third gun off and arms its nose a press more, so the work order shows changes. Refit-parts lifts its
    // first gun slot's parts, refit-armour the presses and refit-paint the paint. Refit-leave is refit after RB, under its
    // leave box. Refit-paint-colour and -decal open the paint's first colour list or nose decal grid, and
    // refit-paint-job the pattern list on the last paint job.
    private bool PoseRefit(string aid)
    {
        const string blueprint = CareerPoseAid.Aid + ":refit-blueprint";
        int plane = 0;
        string name = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        string? sheet = aid.StartsWith(blueprint, StringComparison.Ordinal)
            && int.TryParse(aid.Length > blueprint.Length ? aid[(blueprint.Length + 1)..] : "0", NumberStyles.None, CultureInfo.InvariantCulture, out plane) ? string.Empty
            : name is "refit" or "refit-parts" or "refit-armour" or "refit-paint" or "refit-leave" or "refit-paint-colour" or "refit-paint-decal" or "refit-paint-job" ? name : null;
        if (sheet == null || !_aid.Pose(CareerPoseAid.Aid + ":hangar"))
        {
            return false;
        }

        ShowBlueprint(plane);
        static OriginalRow Press(string key) => new(key, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null);
        if (sheet is "refit" or "refit-leave")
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
            "refit-paint" or "refit-paint-colour" or "refit-paint-decal" or "refit-paint-job" => CareerRefitPage.SlotKey(CareerRefitBlueprint.PaintSlot),
            _ => null,
        };
        if (lift != null)
        {
            Hangar.Activate(Press(lift));
        }

        if (sheet is "refit-paint-colour" or "refit-paint-decal")
        {
            Hangar.Activate(Press(CareerRefitPage.PaintKey(sheet == "refit-paint-colour" ? 1 : 7)));
        }

        // The last paint job on the list, then the list open on it.
        if (sheet == "refit-paint-job")
        {
            int last = HangarPaint.PaintPicks(_career.Current!.Planes[plane].Build, PaintJobs.Current).Count - 1;
            Hangar.Activate(Press(CareerRefitPage.PaintKey(0)));
            Hangar.Activate(Press(CareerRefitPage.ItemKeyPrefix + last.ToString(CultureInfo.InvariantCulture)));
            Hangar.Activate(Press(CareerRefitPage.PaintKey(0)));
        }

        if (sheet == "refit-leave")
        {
            StepTab(1);
        }

        return true;
    }

    // The Crew spread's poses over the crew aids. Crew-picked picks the starting pilot and crew-scrolled the last
    // member. Crew-trait is crew-picked with the cursor on its Gunslinger, wearing its tag. Crew-hire spends the cash
    // below the dearest fee and focuses the first live HIRE. Articles opens CHANGE.
    // Crew-brig and brig pick the brig aid's last captive, the rival ace, and crew-recruit opens the first recruit's file.
    private bool PoseCrew(string aid)
    {
        if (aid.StartsWith(CareerPoseAid.Person, StringComparison.Ordinal))
        {
            // The player's own person of that id, put first among the crew aid's recruits, their file open.
            string id = aid[CareerPoseAid.Person.Length..];
            _aid.Pose(CareerPoseAid.Aid + ":crew");
            if (ModPeople.Current.Find(id) is not { } person)
            {
                Log.Error("ui", $"--person={id} is none of the people that loaded: {string.Join(", ", ModPeople.Current.People.Select(p => p.Id))}");
                return true;
            }

            _career.Current!.People.Offer(person);
            _career.Current.FileHands();
            _pages[3].Activate(new OriginalRow(CareerCrewSpread.RecruitRowPrefix + "0", string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            return true;
        }

        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("crew-picked" or "crew-stat" or "crew-trait" or "crew-hire" or "crew-recruit" or "crew-captain" or "crew-captain-stat" or "crew-article" or "crew-rolled" or "crew-scrolled" or "articles" or "crew-brig" or "brig")
            || !_aid.Pose(CareerPoseAid.Aid + (page is "crew-scrolled" or "articles" or "brig" ? ":" + page : page == "crew-brig" ? ":brig" : ":crew")))
        {
            return false;
        }

        var state = _career.Current!;
        var crew = (CareerCrewSpread)_pages[3];

        // Seven fill the list's window, so two more pilots in quarters raised to hold them make it scroll.
        for (int n = 4; page == "crew-scrolled" && n <= 5; n++)
        {
            state.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, Zeppelin.MaxLevel);
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.Crew.StartingSkill, state.Tunes));
        }

        if (page is "crew-captain" or "crew-captain-stat" or "crew-article")
        {
            (state.Hands.Captain.Sorties, state.Hands.Captain.Kills) = (4, 1);
            state.MakeCaptain(PosedCaptain(done: true), new[] { 2, 3, 6, 3, 3, 1 });
        }

        // The aids add hands without the save that files them.
        state.FileHands();
        if (page is "crew-brig" or "brig")
        {
            OpenTab(3);
            string captive = CareerCrewSpread.CaptiveRowPrefix + (state.Spoils.Captives.Count - 1).ToString(CultureInfo.InvariantCulture);
            crew.Activate(new OriginalRow(captive, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
            _host.FocusKey(captive);
            return true;
        }

        int? pick = page switch
        {
            "crew-picked" or "crew-stat" or "crew-trait" => state.Hands.Crew.ToList().FindIndex(c => c.IsPilot),
            "crew-scrolled" => state.Hands.Crew.Count - 1,
            "crew-captain" or "crew-captain-stat" or "crew-article" or "crew-rolled" => 0,
            _ => null,
        };
        string key = pick is { } at ? CareerCrewSpread.MemberRowPrefix + at.ToString(CultureInfo.InvariantCulture)
            : page switch { "articles" => CareerCrewSpread.ChangeKey, "crew-recruit" => CareerCrewSpread.RecruitRowPrefix + "0", _ => string.Empty };
        if (key.Length > 0)
        {
            crew.Activate(new OriginalRow(key, string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
        }

        if (page is "crew-captain" or "crew-article")
        {
            _host.FocusKey(CareerCrewSpread.ClippingKey);
        }

        if (page is "crew-captain-stat" or "crew-stat")
        {
            _host.FocusKey(CareerCrewSpread.FileSkillKey(PilotSkill.DeadEye));
        }

        if (page == "crew-article")
        {
            crew.Activate(new OriginalRow(CareerCrewSpread.ClippingKey, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
        }

        if (page == "crew-trait")
        {
            _host.FocusKey(CareerCrewSpread.TraitRowPrefix + (CareerCrewSpread.FileOwner * 8).ToString(CultureInfo.InvariantCulture));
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

    // The flight check's poses over the pose aid's flight check, every seat filled. Flight-pilots enlists pilots past
    // a sheet, one of them hurt, and lifts wingman 1's pilot list. Flight-planes sends the last plane to the shop before the
    // sortie opens again, and lifts wingman 1's plane list. Flight-chit lifts the captain's armourer's chit, the hold
    // holding one full load of magnesium for its first gun and a rocket short of a rack. Ammo and planepick lift the captain's chit
    // and plane list over their own aids. Flight-chit-pad steps its pad a mount down; flight-rearm's planes keep
    // armour-piercing past the hold, the captain's a rocket the shelf lacks.
    private bool PoseFlightCheck(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("flight-check" or "flight-pilots" or "flight-planes" or "flight-chit" or "flight-chit-pad" or "flight-rearm" or "ammo" or "planepick")
            || !_aid.Pose(CareerPoseAid.Aid + ":" + (page is "ammo" or "planepick" ? page : "flightcheck")))
        {
            return false;
        }

        var state = _career.Current!;
        if (page == "flight-pilots")
        {
            state.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, Zeppelin.MaxLevel);
            var hurt = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", 10), state.Tunes.Crew.StartingSkill, state.Tunes));
            (hurt.Injury, hurt.InjuryDaysLeft) = (InjuryState.Wounded, 6);
            for (int n = 11; n < 18; n++)
            {
                state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.Crew.StartingSkill, state.Tunes));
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

        if (page is "flight-chit" or "flight-chit-pad" && Draft is { } draft)
        {
            var build = state.Planes[draft.Picks[0].Plane].Build;
            if (Enumerable.Range(0, CSVM.Flight.Hangar.CustomPlaneDef.GunSlots).FirstOrDefault(g => build.Guns[g].Calibre != null) is var gun && build.Guns[gun].Calibre is { } calibre)
            {
                state.Hold.AddRounds(new AmmoLine(calibre, AmmoKind.Magnesium), draft.FullLoad(0, gun, AmmoKind.Magnesium));
            }

            state.Hold.AddRockets(state.Tunes.Market.RocketPrices.Keys.First(k => k != CSVM.Flight.Weapons.Loadout.StockOrdnance), 1);
        }

        if (page == "flight-rearm")
        {
            foreach (var plane in state.Planes)
            {
                Array.Fill(plane.GunAmmo, AmmoKind.ArmourPiercing);
            }

            if (state.Tunes.Market.RocketPrices.Keys.FirstOrDefault(k => state.Voyage.Shelf.RacksOf(k, state.Tunes) == 0) is { } unstocked)
            {
                state.Planes[0].Rockets[1] = unstocked;
            }

            OpenSortie(Campaign.CareerSortieDraft.Open(_career, _host.Data));
        }

        _host.Open(OriginalScreen.CareerFlightCheck);
        string? lift = page switch
        {
            "flight-pilots" => CareerSortieFlightCheck.PilotKeyPrefix + "1",
            "flight-planes" => CareerSortieFlightCheck.PlaneKey(1),
            "flight-chit" or "flight-chit-pad" or "flight-rearm" or "ammo" => CareerSortieFlightCheck.LoadKey(0),
            "planepick" => CareerSortieFlightCheck.PlaneKey(0),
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

        if (page == "flight-chit-pad")
        {
            _host.Frame(new MenuCommands { MoveY = 1, OnPad = true });
        }

        return true;
    }

    // The debrief's poses over the debrief, debrief-fates and last-debrief aids, on the flown contract's chart.
    // Salvage is the debrief aid on its salvage sheet. The aid's wrecks fell round the sortie's pins, and an ambush came in
    // beyond the first, away from the start.
    private bool PoseDebrief(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        if (page is not ("debrief" or "debrief-chain" or "debrief-fates" or "last-debrief" or "salvage")
            || !_aid.Pose(CareerPoseAid.Aid + ":" + (page == "salvage" ? "debrief" : page)))
        {
            return false;
        }

        if (Debrief is not { Contract: not null } debrief)
        {
            return true;
        }

        var draft = Campaign.CareerSortieDraft.Open(_career, _host.Data, flown: debrief.Contract);
        OpenSortie(draft);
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

    // The Market spread's poses over the port aid. Market-buy picks the first part and leaves the cash a dollar short of
    // it, so its BUY greys over the refusal. Market-sell stocks the hold with a package and a part of rounds, guns,
    // an engine, rockets and crates, the rounds picked. Market-goods is CARGO with a captured crate in the hold and the port's
    // first cheap good picked (#465). Market-goods-bought has bought up to two of it; market-goods-<port id> moors there first. Market-broker is
    // BROKER where a traveller the gang trusts stops, its first tip picked.
    private bool PoseMarket(string aid)
    {
        bool sell = aid == CareerPoseAid.Aid + ":market-sell";
        bool bought = aid == CareerPoseAid.Aid + ":market-goods-bought";
        string goodsAt = CareerPoseAid.Aid + ":market-goods-";
        var at = aid.StartsWith(goodsAt, StringComparison.Ordinal) ? CareerPorts.Of(aid[goodsAt.Length..]) : null;
        bool broker = aid == CareerPoseAid.Aid + ":market-broker";
        bool goods = bought || at != null || aid == CareerPoseAid.Aid + ":market-goods";
        if ((!sell && !goods && !broker && aid != CareerPoseAid.Aid + ":market-buy") || !_aid.Pose(CareerPoseAid.Aid + ":port"))
        {
            return false;
        }

        var state = _career.Current!;
        if (broker)
        {
            var port = CareerPorts.All.First(p => state.Broker.At(p).Count > 1);
            state.Voyage.MoorAt(port.Id);
            var here = state.Broker.At(port);
            state.Standing.Change(here[0].Id, 30);
            state.Standing.Change(here[1].Id, 70);
            var trade = CareerMarketContent.Items(_career, state, MarketFilter.Broker);
            ((CareerMarketSpread)_pages[4]).Show(MarketFilter.Broker, Math.Max(0, trade.FindIndex(i => i.Tip is { } t && state.Broker.Of(t.Index) == here[1])));
            return true;
        }

        if (goods)
        {
            if (at != null)
            {
                state.Voyage.MoorAt(at.Id);
            }

            var cheap = state.Voyage.Moored.Cheap![0];
            state.Spoils.StowCrates(GoodsKind.Valuables, 1);
            _ = bought && _career.BuyCargo(cheap, Math.Min(2, state.Voyage.Shelf.CratesOf(cheap)));
            var cargo = CareerMarketContent.Items(_career, state, MarketFilter.Cargo);
            ((CareerMarketSpread)_pages[4]).Show(MarketFilter.Cargo, Math.Max(0, cargo.FindIndex(i => i.Crate == cheap)));
            return true;
        }

        var line = state.Voyage.Shelf.SpecialistStock.FirstOrDefault().Key;
        if (sell)
        {
            state.Hold.AddRounds(line, PortShelf.RoundsPerPackage(line.Calibre) * 7 / 5);
            state.Hold.AddGuns(new GunStock(2), 3);
            state.Hold.AddEngines(EngineStock.Of(state.Planes[0].Build.Airframe, 3), 1);
            state.Hold.AddRockets(state.Tunes.Market.RocketPrices.Keys.Min(StringComparer.Ordinal)!, 4);
            state.Spoils.StowCrates(GoodsKind.Valuables, 2);
        }

        var items = CareerMarketContent.Items(_career, state, MarketFilter.Everything);
        if (!sell && items.FirstOrDefault(i => i.Kind == MarketFilter.Parts) is { } part && CareerMarketContent.BuyPrice(state, part) is { } price)
        {
            state.Ledger.TrySpend(state.Day, LedgerCategory.Market, Math.Max(0, state.Ledger.Cash - (price - 1)), "aid");
        }

        int pick = sell ? items.FindIndex(i => i.Rounds == line) : items.FindIndex(i => i.Kind == MarketFilter.Parts);
        ((CareerMarketSpread)_pages[4]).Show(MarketFilter.Everything, Math.Max(0, pick));
        return true;
    }

    // The Aircraft spread's poses. Aircraft-buy is the port aid's shelf with the cash for its first plane, aircraft-used for its
    // first used offer, picked. Aircraft-pad is aircraft-buy after a pad's A on the first line, the cursor on BUY.
    // Aircraft-sell is the
    // prizes aid's capture on SELL, its waiting prize picked, as is prizes; aircraft-full presses that prize's KEEP on the full deck.
    private bool PoseAircraft(string aid)
    {
        string page = aid.StartsWith(CareerPoseAid.Aid + ":", StringComparison.Ordinal) ? aid[(CareerPoseAid.Aid.Length + 1)..] : string.Empty;
        bool buy = page is "aircraft-buy" or "aircraft-used" or "aircraft-pad";
        if (page is not ("aircraft-buy" or "aircraft-used" or "aircraft-pad" or "aircraft-sell" or "aircraft-full" or "prizes") || !_aid.Pose(CareerPoseAid.Aid + (buy ? ":port" : ":prizes")))
        {
            return false;
        }

        var state = _career.Current!;
        var spread = (CareerAircraftSpread)_pages[5];
        OpenTab(5);
        var lines = buy ? CareerPortContent.AircraftLines(_career, state, sell: false) : new();
        int pick = page == "aircraft-used" ? Math.Max(0, lines.FindIndex(l => l.Used)) : 0;
        spread.Show(!buy, pick);
        if (pick < lines.Count)
        {
            var (plane, fit) = (lines[pick].Plane, _career.StockFit(lines[pick].Plane.Build.Airframe));
            int price = lines[pick].Used ? state.Market.UsedPlaneBuyPrice(plane, fit) : state.Market.PlaneBuyPrice(plane.Build.Airframe, fit);
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, Math.Max(0, price - state.Ledger.Cash), "aid");
        }

        if (page == "aircraft-full" && CareerPortContent.AircraftLines(_career, state, sell: true).FirstOrDefault().KeepKey is { } keep)
        {
            spread.Activate(new OriginalRow(keep, string.Empty, OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
        }

        if (page == "aircraft-pad")
        {
            _ = Activate(new OriginalRow(CareerAircraftSpread.ItemRowPrefix + "0", string.Empty, OriginalRowKind.ListRow, 0f, 0f, 0f, 0f, true, 0, null));
        }

        return true;
    }

    // One frame of FlyContract's wait: the briefing opens once the world is made. The wait ends with nothing opened when its
    // box was answered or replaced, or when the screen or the contract changed under it. True when the box came down.
    private bool StepAwaited()
    {
        if (_awaited is not { } awaited)
        {
            return false;
        }

        if (!LoadingStands)
        {
            _awaited = null;
            return false;
        }

        var contract = _career.Current?.Jobs.ActiveContract;
        bool stands = contract != null && (contract.Id, contract.Seed, _host.Screen) == awaited;
        if (stands && !Campaign.SortieGround.Ready(contract, _host.Data))
        {
            return false;
        }

        _awaited = null;
        CloseLoading(awaited.Screen);
        if (stands)
        {
            OpenSortie(Campaign.CareerSortieDraft.Open(_career, _host.Data));
        }

        return true;
    }

    // Stands the Loading box over the page, with one answer.
    private void RaiseLoading(string answer, Action run)
    {
        string loading = _host.Data.Messages.Get(LoadingKey);
        _host.RaiseDialog(loading == LoadingKey ? "Loading" : loading, Campaign.DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogCancelKey, Campaign.CampaignBoards.DialogCenterKey, answer, run));
    }

    // Takes the Loading box down, on the page it rose over with the cursor back on its row there.
    private void CloseLoading(OriginalScreen over)
    {
        _host.CloseDialog();
        if (_host.Screen == over)
        {
            _host.FocusedRow = _host.FocusBeforeDialog;
        }
    }

    // One frame of a co-op guest's wait for its host's sortie, true when the Loading box rose or fell. The box covers the page, so
    // no row there asks the host for a change. Its LEAVE asks first, as Back does on the briefing, and a No stands the box again.
    private bool StepGuestWait()
    {
        if (_sortie.AwaitsWorld)
        {
            if (_host.DialogOpen)
            {
                return false;
            }

            RaiseLoading(Lines.Text("career.leave"), LeaveUnderTheBox);
            _guestWaits = _host.Screen;
            return true;
        }

        bool fell = _guestWaits != null && LoadingStands;
        if (fell)
        {
            CloseLoading(_guestWaits!.Value);
        }

        _guestWaits = null;
        return fell;
    }

    // The box can rise under a press meant for the page. The question therefore opens on No, so a second press leaves nothing.
    private void LeaveUnderTheBox()
    {
        _guest.Back();
        _host.FocusKey(OriginalShell.DialogNoKey);
    }

    // The guest's page or the host's career's tabs while its host shows no sortie, the host's briefing once it shows one.
    // The host's debrief of a sortie just flown opens over either (G69).
    private bool StepGuest(NetPlayFeature door)
    {
        var (heard, career, relay) = (_sortie.Heard, _career.Current, _career.Relay);
        if (door.CoopGuestActionsAllowed != (relay != null))
        {
            // Only on a change, so a guest's frame allocates no delegate. DropGuest clears it with the door.
            _career.Relay = door.CoopGuestActionsAllowed ? door.TellCareerRequest : null;
        }

        bool debrief = _host.Screen == OriginalScreen.CareerDebrief;
        bool sortie = _sortie.StepGuest(door);
        bool waited = StepGuestWait();
        if (_sortie.AwaitsWorld)
        {
            return waited || (relay == null) != (_career.Relay == null);
        }

        // Not under a standing question, whose cursor the page would move. It opens once that is answered.
        if (sortie && !_host.DialogOpen && (SortiePage == null || debrief))
        {
            // Each move off the tabs ends an open refit visit unbooked, so the guest's copy follows its host again.
            Hangar.LeaveRefit();
            _host.Open(OriginalScreen.CareerBriefing);
            _host.FocusKey(CareerSortiePage.StepKey(1));
            return true;
        }

        if (!sortie && _sortie.HearDebrief(door))
        {
            Hangar.LeaveRefit();
            _host.Open(OriginalScreen.CareerDebrief);
            _host.FocusKey(CareerSortieDebrief.ContinueKey);
            return true;
        }

        if (!sortie && SortiePage != null && _sortie.HeardDebrief == null)
        {
            Hangar.LeaveRefit();
            _host.Open(OriginalScreen.CareerGuest);
            _host.FocusKey(CareerGuestPage.LeaveKey);
            _landing = true;
            return true;
        }

        if (_landing && _host is { Screen: OriginalScreen.CareerGuest, DialogOpen: false } && !sortie && _career.Current != null)
        {
            _landing = false;
            OpenTab(0);
            return true;
        }

        // Only on the Chart: a guest elsewhere would turn to it with the glide half run.
        if (Place == LogbookPlace.Chart && career != null && !ReferenceEquals(career, _career.Current))
        {
            Chart.FollowVoyage(career);
        }

        return waited || !ReferenceEquals(heard, _sortie.Heard) || !ReferenceEquals(career, _career.Current) || (relay == null) != (_career.Relay == null);
    }
}
