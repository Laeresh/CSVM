using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The <c>--menu=career[:page]</c> aid on the launcher's scratch store, the state under <see cref="OriginalLogbookScreen.Pose"/>.
/// The roster shows two gangs and a typed name. Every other page opens the first gang, posed as
/// <c>docs/org/menu-inventory.md</c> lists, through the screens' own doors.
/// </summary>
internal sealed class CareerPoseAid
{
    /// <summary>The <c>--menu=</c> aid value of the career screens.</summary>
    public const string Aid = "career";

    /// <summary>The start of <c>--person=</c>'s value, which the person's id ends.</summary>
    public const string Person = Aid + ":person=";

    // The aid pages posing a Barstow briefing over an inland and a coastal generated desert, the rendered map on its chart.
    private const string DesertBriefing = "briefing-desert";
    private const string CoastBriefing = "briefing-desert-coast";

    // The aid pages mooring at a port of career_ports.json by its id and opening its board.
    private const string ContractsAt = "contracts-";

    // The most days an aid waits for the board offer it poses.
    private const int AwaitDays = 120;

    // The --career-seed= whose first offer is a C3 strike naming two sites (CareerSuites' MultiSiteSeed).
    private const ulong SitesSeed = 108;

    // The --career-seed= whose first offer is a C3 patrol along three waypoints (CareerSuites' WaypointSeed).
    private const ulong WaypointsSeed = 179;

    // The --career-seed= whose first offer is a C3 recon over two checkpoints (CareerSuites' ReconSeed).
    private const ulong ReconSeed = 63;

    // A recon's seed on C2 whose checkpoints lie past the Hollywood sheet's chart, which pins them at the window's edge (G90).
    private const ulong HollywoodReconSeed = 2;

    // The --career-seed= whose first offer is a C3 smuggling run over three checkpoints (CareerSuites' SmuggleSeed).
    private const ulong SmuggleSeed = 399;

    // The --career-seed= whose first offer is a Kingdom of Hawaii patrol turned on the British (CareerSuites' RivalNationSeed).
    private const ulong RivalNationSeed = 360;

    // The aid's gangs, the first the one its pages open.
    private static readonly string[] AidGangs = { "Sample Gang", "Second Gang" };

    private readonly OriginalLogbookScreen _router;
    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly CareerRosterPage _roster;
    private readonly CareerContractsPage _contracts;
    private readonly CareerSortieHost _sorties;

    /// <summary>The aid over <paramref name="router"/>'s career, host and pages.</summary>
    public CareerPoseAid(
        OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host, CareerRosterPage roster, CareerContractsPage contracts, CareerSortieHost sorties)
    {
        _router = router;
        _career = career;
        _host = host;
        _roster = roster;
        _contracts = contracts;
        _sorties = sorties;
    }

    /// <summary>Whether <paramref name="aid"/> is a <c>--menu=career[:page]</c> value.</summary>
    public static bool IsAid(string? aid) => aid == Aid || (aid?.StartsWith(Aid + ":", StringComparison.Ordinal) ?? false);

    /// <summary>Poses <paramref name="aid"/>; false when it is not a career aid. Prizes is the Aircraft tab's sale and
    /// prize-debrief the debrief after <see cref="PrizeHaul"/>'s capture.</summary>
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
                _router.OpenBridge();
                break;
            case "treasure-buyer":
                // A broker's buyer for a treasure, its two choices naming the price.
                state.Spoils.StowTreasure(new Treasure(Treasure.Ids[2], 22_000));
                state.Jobs.PendingEvent = new PendingEvent(CareerEvents.TreasureBuyer, state.Day, Treasure: 0, Price: 24_300);
                _router.OpenBridge();
                break;
            case "finished":
                // The collectors' win with the hull down, after a payday's sortie.
                state.AdvanceDays(CareerTunes.DaysPerWeek);
                state.Finished = true;
                _router.OpenBridge();
                break;
            case "contracts":
                // At La Push's night world, a full radio room and a skilled operator reveal every
                // hidden item. The offer with the most, a weathered one first, gets a fee point and two
                // on Expenses, a tip one on each of its terms. A past sortie's cost backs the estimate.
                state.Voyage.MoorAt("la-push");
                state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
                state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
                var shown = state.Voyage.Board.Offers.MaxBy(o => CareerContractsContent.Modifiers(state, o, _career.Weather) is var m ? m.Hidden + (m.Weather != null ? 10 : 0) : 0)!;
                state.Jobs.SortieCosts = new[] { 3_800 };
                _contracts.Pick(shown.Id, shown.Tip ? new Negotiation(0, 1, 0, 1) : new Negotiation(1, 0, 2));

                // C23: its employer disliked, so the board and THE JOB show the tier and what it does to the terms.
                state.Standing.Change(shown.EmployerFaction, -30);
                _host.Open(OriginalScreen.CareerContracts);

                // The other offer with the most hidden focused, so its tag hangs on its pin under the board.
                var other = state.Voyage.Board.Offers.Where(o => o != shown).MaxBy(o => CareerContractsContent.Modifiers(state, o, _career.Weather).Hidden)!;
                _host.FocusKey(CareerContractsPage.OfferRowPrefix + state.Voyage.Board.Offers.ToList().IndexOf(other).ToString(CultureInfo.InvariantCulture));
                break;
            case "contracts-tip":
                // The start port's board once it holds a tip on a treasure, which is picked, its target warned.
                if (AwaitOffer(state, o => o.Treasure != null) is { } rich)
                {
                    state.Jobs.RestoreWarning(rich.TargetFaction!, state.Day + state.Tunes.Contracts.WarnedDays);
                    _contracts.Pick(rich.Id, Negotiation.None);
                }

                _host.Open(OriginalScreen.CareerContracts);
                break;
            case "service":
            case "service-board":
            case "service-debrief":
                // A company offers its militia service. The other two have it signed, its first order picked on the board or flown home.
                state.Standing.Change("blake-aviation", 40);
                state.Marque.Ask("blake-aviation");
                if (page == "service")
                {
                    _router.OpenBridge();
                    break;
                }

                state.Jobs.AnswerEvent(0);
                var order = AwaitOffer(state, o => o.Order);
                if (page == "service-board" || order == null || state.Jobs.Accept(order.Id) is not { } duty)
                {
                    _contracts.Pick(order?.Id ?? 0, Negotiation.None);
                    _host.Open(OriginalScreen.CareerContracts);
                }
                else
                {
                    var served = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = 2, ZoneDamage = new[] { 1, 0, 2, 0 } } } };
                    _router.ShowDebrief(new CareerDebriefReturn(duty, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, served), _career.CompleteSortie(duty, served)!));
                }

                break;
            case "letter":
            case "letter-board":
            case "letter-standing":
            case "letter-debrief":
                // The start port's nation offers its letter of marque. The other three have it signed. They show a tip on
                // one of its enemies picked on the board, its row on STANDING, or that tip flown home.
                string lord = state.Voyage.Moored.Nation;
                state.Standing.Change(lord, 40);
                state.Marque.Ask(lord);
                if (page == "letter")
                {
                    _router.OpenBridge();
                    break;
                }

                state.Jobs.AnswerEvent(0);
                var prey = AwaitOffer(state, o => o is { Tip: true, Treasure: null } && state.Marque.Hunts(o.TargetFaction));
                if (page == "letter-standing")
                {
                    _host.Open(OriginalScreen.CareerReputation);
                    _router.RevealStanding(lord);
                }
                else if (page == "letter-board" || prey == null || state.Jobs.Accept(prey.Id) is not { } hunt)
                {
                    _contracts.Pick(prey?.Id ?? 0, Negotiation.None);
                    _host.Open(OriginalScreen.CareerContracts);
                }
                else
                {
                    var down = new EnemyDown(0, Array.Empty<GunChoice>(), 0, new Dictionary<string, int>(), OverLand: false, Bailed: false, ByGang: true);
                    var home = new SortieResult { PrimaryMet = true, EnemyDowns = { down, down, down }, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = 3, ZoneDamage = new[] { 1, 0, 2, 0 } } } };
                    _router.ShowDebrief(new CareerDebriefReturn(hunt, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, home), _career.CompleteSortie(hunt, home)!));
                }

                break;
            case "debrief-chain":
                // The first of a chain's two steps flown and met, so the debrief names the marked target.
                state.Standing.Change(state.Broker.At(state.Voyage.Moored)[0].Id, 30);
                if (AwaitOffer(state, o => o.ChainSteps > 0) is { } step && state.Jobs.Accept(step.Id) is { } job)
                {
                    var done = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = 1, ZoneDamage = new[] { 1, 0, 2, 0 } } } };
                    _router.ShowDebrief(new CareerDebriefReturn(job, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, done), _career.CompleteSortie(job, done)!));
                }

                break;
            case "contracts-chain" or "contracts-honoured":
                // The start port's board once its broker, who trusts the gang, has started a chain; the chain's job is picked.
                // Or its nation, which honours the gang, has.
                bool byNation = page == "contracts-honoured";
                state.Standing.Change(byNation ? state.Voyage.Moored.Nation : state.Broker.At(state.Voyage.Moored)[0].Id, byNation ? 90 : 70);
                if (AwaitOffer(state, o => o.ChainSteps > 0) is { } chain)
                {
                    _contracts.Pick(chain.Id, Negotiation.None);
                }

                _host.Open(OriginalScreen.CareerContracts);
                break;
            case "contracts-dusk":
            case "contracts-night":
            case "briefing-dusk":
            case "briefing-night":
                // At Bluefield, the first Appalachia offer rolling that time, picked on the board or taken to its briefing.
                state.Voyage.MoorAt("bluefield");
                var time = page.EndsWith("night", StringComparison.Ordinal) ? Mech3.Generated.BiomeProfile.SkyTime.Night : Mech3.Generated.BiomeProfile.SkyTime.Dusk;
                if (AwaitOffer(state, o => CareerContractsContent.Modifiers(state, o, _career.Weather).Time == time) is { } timed)
                {
                    if (page.StartsWith("contracts", StringComparison.Ordinal))
                    {
                        _contracts.Pick(timed.Id, Negotiation.None);
                    }
                    else
                    {
                        state.Jobs.Accept(timed.Id);
                    }
                }

                if (page.StartsWith("contracts", StringComparison.Ordinal) || state.Jobs.ActiveContract == null)
                {
                    _host.Open(OriginalScreen.CareerContracts);
                }
                else
                {
                    _router.OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                }

                break;
            case var moor when moor.StartsWith(ContractsAt, StringComparison.Ordinal) && CareerPorts.Of(moor[ContractsAt.Length..]) is { } port:
                // Any port's board. A port flying a biome, or beside one in its region, waits for a generated offer
                // and picks it, so THE JOB names its place.
                state.Voyage.MoorAt(port.Id);
                if (CareerPorts.All.Any(p => p.Biome != null && p.Region == port.Region)
                    && AwaitOffer(state, o => o.Generated != null) is { } generated)
                {
                    _contracts.Pick(generated.Id, Negotiation.None);
                }

                _host.Open(OriginalScreen.CareerContracts);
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
            case "port":
            case "market":
                // A package of the first specialist round on the shelf already in the hold, so BUY and SELL both show stock.
                if (state.Voyage.Shelf.SpecialistStock.FirstOrDefault() is { Value: > 0 } lot)
                {
                    _career.BuyRounds(lot.Key, 1);
                }

                _host.Open(OriginalScreen.CareerPort);
                break;
            case "ledger":
                state.AdvanceDays(CareerTunes.DaysPerWeek + 1);

                _host.Open(OriginalScreen.CareerLedger);
                break;
            case "reputation":
                // Heat past 75 with its hunted region, factions across the tiers and a rival ace in every state.
                // The hated nation's row is scrolled into view and focused.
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
                _router.RevealStanding(nation);
                _host.FocusKey(CareerStandingSpread.StandingRowPrefix + CareerReputationContent.Gauged(state).IndexOf(nation).ToString(CultureInfo.InvariantCulture));
                break;
            case "briefing-prose":
                // At La Push a full radio room reveals the bonuses. The offer with a revealed bonus and the longest story is
                // taken with a fee and a salvage point.
                state.Voyage.MoorAt("la-push");
                state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
                state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
                var told = state.Voyage.Board.Offers.Where(o => o.Job != JobType.Duel)
                    .OrderByDescending(o => CareerContractsContent.RevealedBonuses(state, o, _career.Weather).Count > 0)
                    .ThenByDescending(o => CareerContractsContent.Story(state, o, _career.Weather)?.Length ?? 0).First();
                state.Jobs.Accept(told.Id, new Negotiation(1, 1, 0));
                _router.OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                break;
            case "briefing-raid":
            case "briefing-crossing":
            case "briefing-overland":
                // #468/#508: raiders at the mooring, met on the crossing to Hollywood, or over the plains on the trip to Sky Haven.
                var (raided, raid) = page switch
                {
                    "briefing-crossing" => (CareerPorts.Of("hollywood")!, DefenceKind.Crossing),
                    "briefing-overland" => (CareerPorts.Of("sky-haven")!, DefenceKind.Overland),
                    _ => (state.Voyage.Moored, DefenceKind.Ambush),
                };
                state.Voyage.MoorAt(raided.Id);
                (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (raided, raid);
                state.Jobs.TakeDefence();
                Godot.Callable.From(() => _router.OpenSortie(CareerSortieDraft.Open(_career, _host.Data))).CallDeferred();
                break;
            case "briefing":
            case DesertBriefing:
            case CoastBriefing:
            case "flightcheck":
            case "planepick":
            case "ammo":
                // A strike, so the map carries pins; at Barstow an inland or a coastal one, else its first coastal offer.
                // AP rounds and rockets in the hold, so the armourer's chit offers a specialist pick beside slug. The plane
                // list's gang has every seat and a grounded plane.
                if (page is DesertBriefing or CoastBriefing)
                {
                    state.Voyage.MoorAt("barstow");
                    bool coast = page == CoastBriefing;
                    AwaitOffer(state, o => o.Job == JobType.Strike && o.Generated?.Coast == coast);
                    state.Jobs.Accept((state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike && o.Generated?.Coast == coast)
                        ?? state.Voyage.Board.Offers.FirstOrDefault(o => o.Generated?.Coast == coast) ?? state.Voyage.Board.Offers[0]).Id);
                }
                else
                {
                    state.Jobs.Accept((state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike) ?? state.Voyage.Board.Offers[0]).Id);
                }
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

                if (page is DesertBriefing or CoastBriefing)
                {
                    // Deferred: the map's off-screen render reads back black while the launch is still posing.
                    Godot.Callable.From(() => _router.OpenSortie(CareerSortieDraft.Open(_career, _host.Data))).CallDeferred();
                    break;
                }

                if (page == "flightcheck")
                {
                    // The captain's plane keeps rockets on its first pylon, so the roster's load cell shows both columns.
                    state.Planes[0].Rockets[0] = CSVM.Flight.Weapons.Loadout.StockOrdnance;
                }

                _router.OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                if (page != "briefing")
                {
                    _host.Open(OriginalScreen.CareerFlightCheck);
                }

                break;
            case "map":
            case "voyage":
                // The Chart; OriginalLogbookScreen.Pose picks Hollywood on it, and on voyage presses TRAVEL. The day before
                // payday with no food aboard, so every tag shows the short rations.
                if (page == "map")
                {
                    state.AdvanceDays(CareerTunes.DaysPerWeek - 1);
                }

                _host.Open(OriginalScreen.CareerBridge);
                break;
            case "zeppelin":
                // Every kind of row: $10,000 at a shipyard, the hangar deck at its top and the gun
                // deck's next level dearer than the cash. The gas cells are wrecked.
                state.Voyage.MoorAt("hollywood");
                state.Ledger.Earn(state.Day, LedgerCategory.Sale, 10_000 - state.Ledger.Cash, "aid");
                state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, Zeppelin.MaxLevel);
                state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 2);
                state.Zeppelin.WreckGasCells();
                _host.Open(OriginalScreen.CareerZeppelin);
                break;
            case "legends-warning":
            case "legends-act":
            case "legends-briefing":
            case "legends-flight-check":
            case "legends-debrief":
            case "legends-failed":
                PoseLegends(state, page["legends-".Length..]);
                break;
            case "debrief":
                PoseDebrief(state);
                break;
            case "briefing-sites":
            case "debrief-sites":
                PoseSites(state, SitesSeed, debrief: page == "debrief-sites");
                break;
            case "briefing-waypoints":
            case "debrief-waypoints":
                PoseSites(state, WaypointsSeed, debrief: page == "debrief-waypoints");
                break;
            case "briefing-recon":
            case "debrief-recon":
                PoseSites(state, ReconSeed, debrief: page == "debrief-recon");
                break;
            case "briefing-recon-hollywood":
                PoseSites(state, ReconSeed, debrief: false, (HollywoodReconSeed, "C2"));
                break;
            case "briefing-smuggling":
            case "debrief-smuggling":
                PoseSites(state, SmuggleSeed, debrief: page == "debrief-smuggling");
                break;
            case "briefing-rival-nation":
            case "debrief-rival-nation":
                PoseSites(state, RivalNationSeed, debrief: page == "debrief-rival-nation");
                break;
            case "debrief-fates":
                PoseFates(state);
                break;
            case "last-debrief":
                // The collectors' win with the hull down, which ends the career on its debrief, FLY AGAIN offered.
                (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, DefenceKind.Collectors);
                var lost = state.Jobs.TakeDefence()!;
                var sunk = new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = 2, ZoneDamage = new[] { 3, 2, 0, 1 } } } };
                if (_career.CompleteSortie(lost, sunk) is { } last)
                {
                    _router.ShowDebrief(new CareerDebriefReturn(lost, new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 212f, sunk), last, FlyAgain: true));
                }

                break;
            case "salvage":
            case "salvage-long":
                // The long pool's wrecks fall ten times over, so the list runs past its page at the seldom salvage (G84).
                PoseDebrief(state, page == "salvage-long" ? 10 : 1);
                _sorties.LeaveDebrief();
                break;
            case "prizes":
            case "prize-debrief":
                // Focused on the waiting plane's KEEP IT, so its tag shows the full deck.
                var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
                var haul = PrizeHaul(state);
                if (_career.CompleteSortie(contract, haul) is { } outcome)
                {
                    _router.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, haul), outcome));
                }

                // OriginalLogbookScreen.Pose shows the Aircraft tab's SELL over prizes.
                if (page == "prizes")
                {
                    _sorties.LeaveDebrief();
                }

                break;
            case "brig":
                // A corporation's pilot, a pirate gang's hand and a rival's captured ace in the brig; OriginalLogbookScreen.Pose
                // picks the ace on the Crew tab.
                state.Zeppelin.SetLevel(ZeppelinModule.Brig, Zeppelin.MaxLevel);
                var takers = new[] { FactionKind.Corporation, FactionKind.PirateGang }
                    .Select(k => Factions.Shipped.All.FirstOrDefault(f => f.Kind == k)?.Id).ToList();
                state.Spoils.RestoreCaptives(takers.Select((f, i) => Captive.Roll(state.Seed, state.Day, 1, i, 2, state.Tunes, f)));
                if (state.Rivals.Aces.FirstOrDefault(a => a.State == AceState.Active) is { } caught)
                {
                    state.SettleAce(caught.Id, downed: true, bailed: true, threat: 3);
                }

                _host.Open(OriginalScreen.CareerCrew);
                break;
            case "crew":
            case "crew-scrolled":
                // Every kind of line. The starting pilot has a trait, a crash and one stat point to spend. A badly
                // hurt pilot has two traits and two crashes. The week's pool is whole.
                var pilot = state.Hands.Crew.First(c => c.IsPilot);
                (pilot.Experience, pilot.Level, pilot.StatPoints, pilot.Sorties, pilot.Kills, pilot.Crashes, pilot.Traits) = (20, 1, 1, 6, 4, 1, PilotTraits.Gunslinger);
                var hurt = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", 0), state.Tunes.Crew.StartingSkill, state.Tunes));
                (hurt.Experience, hurt.Sorties, hurt.Kills, hurt.Crashes, hurt.Traits) = (15, 3, 1, 2, PilotTraits.Careful | PilotTraits.Hothead);
                (hurt.Injury, hurt.InjuryDaysLeft) = (InjuryState.BadlyHurt, 21);
                _host.Open(OriginalScreen.CareerCrew);

                // Three more pilots run the list long.
                for (int n = 1; page == "crew-scrolled" && n <= 3; n++)
                {
                    state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.Crew.StartingSkill, state.Tunes));
                }

                break;
            case "articles":
                // Day 3 with shares signed for the next payday. Each member past the captain wears a morale mark and a
                // cause: the pilot angry, a hurt recruit low, the mechanic leaving.
                state.AdvanceDays(3);
                state.Hands.SetArticles(ArticlesMode.Shares);
                var low = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", 0), state.Tunes.Crew.StartingSkill, state.Tunes));
                (low.Morale, low.MoraleCause, low.Injury, low.InjuryDaysLeft) = (25, MoraleCause.WingmanDown, InjuryState.Wounded, 4);
                (state.Hands.Crew.First(c => c.IsPilot).Morale, state.Hands.Crew.First(c => c.IsPilot).MoraleCause) = (18, MoraleCause.Unpaid);
                if (state.Hands.Crew.FirstOrDefault(c => c.Role == CrewRole.Mechanic) is { } mechanic)
                {
                    (mechanic.Morale, mechanic.MoraleCause) = (8, MoraleCause.Failed);
                }

                _host.Open(OriginalScreen.CareerCrew);
                break;
            default:
                _router.Open();
                _roster.Draft = "New Gang";
                break;
        }

        return true;
    }

    /// <summary>The flight check aid's gang grown to every seat. Shelf airframes, new and then used (mended), are
    /// bought on the aid's own credit, on a hangar deck raised to fit them. Each plane
    /// past the captain's gets a rolled pilot.</summary>
    internal static void FillSeats(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, Zeppelin.MaxLevel);
        while (state.Planes.Count < SortieOrder.MaxSeats && state.Voyage.Shelf.Airframes.FirstOrDefault() is { Value: > 0 } offer)
        {
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, state.Market.PlaneBuyPrice(offer.Key), "aid");
            if (state.Market.BuyAirframe(offer.Key, "Spare") == null)
            {
                break;
            }
        }

        // Then used offers, mended, so every seat still fills with a plane that flies.
        while (state.Planes.Count < SortieOrder.MaxSeats && state.Voyage.Shelf.Used.Count > 0)
        {
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, state.Market.UsedPlaneBuyPrice(state.Market.UsedPlane(0, "Spare")), "aid");
            if (state.Market.BuyUsedPlane(0, "Spare") is not { } plane)
            {
                break;
            }

            plane.Repair();
        }

        for (int n = 0; state.Hands.Crew.Count(c => c.IsPilot) < state.Planes.Count - 1; n++)
        {
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "aid-crew", n), state.Tunes.Crew.StartingSkill, state.Tunes));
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

    // The debrief and salvage aids show an airframe row and its full-deck refusal, so the pool keeps one whatever the rolls gave.
    private static void PoseAirframe(CareerState state)
    {
        if (state.Spoils.Salvage.Any(s => s.Kind == SalvageKind.Airframe))
        {
            return;
        }

        var airframe = new SalvageItem(SalvageKind.Airframe, PoseDowns()[0].Airframe);
        var pool = state.Spoils.Salvage.Append(airframe).OrderByDescending(state.Spoils.SalvageSalePrice).ToList();
        int points = state.Spoils.SalvagePoints;
        state.Spoils.EndSalvage();
        state.Spoils.RestoreSalvage(pool, points);
    }

    // Days pass, at most AwaitDays, until the moored board offers one that is wanted: the first such, else null. The
    // aid poses the board, so an event or a defence the days raise is dropped, as it would block the days and ACCEPT.
    private static Contract? AwaitOffer(CareerState state, Func<Contract, bool> wanted)
    {
        for (int day = 0; day < AwaitDays && !state.Voyage.Board.Offers.Any(wanted); day++)
        {
            state.Jobs.PendingEvent = null;
            state.AdvanceDays(1);
        }

        (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
        return state.Voyage.Board.Offers.FirstOrDefault(wanted);
    }

    // The Legends aids (phase 6 C22), the calendar turned on. The Chart shows the Hawaii act's warning, then the act running
    // with FLY THE ACT focused. Its CM01 briefing and flight check fill every seat. The debrief has CM02 met with Jumping
    // Jane kept, and CM01 failed with FLY AGAIN.
    private void PoseLegends(CareerState state, string page)
    {
        // Days pass one at a time, each event or defence they raise dropped, as the aid poses the calendar alone.
        void Quietly(int days)
        {
            for (int day = 0; day < days; day++)
            {
                state.AdvanceDays(1);
                (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
            }
        }

        var first = state.Legends.Acts[0];
        Quietly(first.Day - state.Tunes.Heat.LegendsWarningDays - state.Day);
        if (page == "warning")
        {
            _host.Open(OriginalScreen.CareerBridge);
            return;
        }

        Quietly(first.Day - state.Day);
        if (page == "act")
        {
            _host.Open(OriginalScreen.CareerBridge);
            _host.FocusKey(CareerBridgePage.ActKey);
            return;
        }

        FillSeats(state);
        if (page == "debrief")
        {
            state.CompleteLegendsMission(met: true);
            (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
        }

        _router.OpenSortie(CareerSortieDraft.OpenLegends(_career, _host.Data, _host.MenuStrings));
        if (page == "flight-check")
        {
            _host.Open(OriginalScreen.CareerFlightCheck);
        }

        if (page is not ("debrief" or "failed"))
        {
            return;
        }

        // Every objective bit set, so CM02's reward gate passes and the debrief names the plane kept.
        bool met = page == "debrief";
        var result = new SortieResult
        {
            PrimaryMet = met,
            Objectives = met ? int.MaxValue : 0,
            GunShots = 310,
            GunHits = 64,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = met ? 3 : 1, ZoneDamage = new[] { 2, 0, 3, 1 } } },
        };
        if (_career.CompleteLegends(result) is { Flown: { } flown } legends)
        {
            _router.ShowDebrief(new CareerDebriefReturn(null, new SortieEnding(met, Array.Empty<MissionObjective>(), false, false, met ? 512f : 287f, result),
                flown, FlyAgain: !met, Legends: legends));
        }
    }


    // The debrief aid: a strike won with one secondary by a gang grown to every seat. The first plane
    // is hit in a gun and the rest are wrecks, the longest plane lines. Each plane is flown by the crew
    // in seating order. It is applied to the gang as a flown sortie's result is. The wrecks fall `downs` times over.
    private void PoseDebrief(CareerState state, int downs = 1)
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
        var result = new SortieResult
        {
            PrimaryMet = true,
            SecondariesMet = 1,
            Planes = planes,
            GunShots = 240,
            GunHits = 57,
            EnemyDowns = Enumerable.Repeat(0, downs).SelectMany(_ => PoseDowns()).ToList(),
        };
        var met = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false) };
        var ending = new SortieEnding(true, met, false, false, 431.5f, result);
        if (_career.CompleteSortie(contract, result) is { } outcome)
        {
            PoseAirframe(state);
            _router.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome));
        }
    }

    // The sites, waypoints, recon, smuggling and rival nation aids: the board's first offer taken as seed's C3 sortie, the one its career- suite
    // flies. Its debrief has the first site, waypoint or checkpoint met and the rest missed, so each pin takes its own stamp.
    private void PoseSites(CareerState state, ulong seed, bool debrief, (ulong Seed, string Chapter)? moved = null)
    {
        FillSeats(state);
        var taken = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        var contract = ContractBoard.FirstOffer(seed) with { Id = taken.Id };
        contract = moved is { } m ? contract with { Seed = m.Seed, Chapter = m.Chapter } : contract;
        state.Jobs.ActiveContract = contract;
        var draft = CareerSortieDraft.Open(_career, _host.Data);
        _router.OpenSortie(draft);
        if (!debrief || draft.Mission is not { } mission)
        {
            return;
        }

        // A smuggling run's is won with one alert raised, so its cut fee and its alerts line show.
        bool run = contract.Job == JobType.Smuggling;
        var result = new SortieResult { PrimaryMet = run, Alerts = run ? 1 : 0, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Kills = 1, ZoneDamage = new[] { 1, 0, 2, 0 } } } };
        var ending = new SortieEnding(run, mission.Objectives.Where(o => run || o.Site == 0).ToList(), false, !run, 402f, result);
        if (_career.CompleteSortie(contract, result) is { } outcome)
        {
            _router.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome));
        }
    }

    // The debrief-fates aid (C23): a won job whose employer double-crossed the gang, the first offer hiding one on
    // any port's board. The wingman in seat 2 turned traitor and flew off with his plane. A rival's three aces met
    // their three fates, and bounty hunters, the rival's gang and the employer's support flight joined.
    private void PoseFates(CareerState state)
    {
        FillSeats(state);
        state.Zeppelin.SetLevel(ZeppelinModule.Brig, Zeppelin.MaxLevel);
        state.Hands.Captain.Sorties = state.Tunes.Contracts.DoubleCrossGraceSorties;
        state.Voyage.Board.Post(Enumerable.Range(1, 5000).Select(s => ContractBoard.FirstOffer((ulong)s)).First(o => o.DoubleCross) with { Id = 900 });
        var contract = state.Jobs.Accept(900)!;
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
            _router.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome));
        }
    }
}
