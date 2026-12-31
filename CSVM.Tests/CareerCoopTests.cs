using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3.Generated;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>Co-op guests in a career contract. A guest takes an AI wingman's seat and builds the same sortie from its
/// host's word. Its report folds into the gang's result.</summary>
public class CareerCoopTests
{
    // The pinned C3 patrol the co-op suite flies.
    private const ulong PatrolSeed = 14136;

    // The joined guest's callsign, which the host's leave is kept under.
    private const string GuestName = "Sheila";

    [Fact]
    public void SeatGuest_TakesTheWingmanOverAndKeepsThePlaneAndPilot()
    {
        var sortie = Sortie(wingmen: 1);
        var wingman = sortie.Seats![1];

        var seated = CareerSorties.SeatGuest(sortie, 1, guest: 1);

        var seat = seated.Seats![1];
        Assert.Equal((wingman.Plane, wingman.Build, wingman.ZoneDamage, wingman.DamagedParts, wingman.Fit), (seat.Plane, seat.Build, seat.ZoneDamage, seat.DamagedParts, seat.Fit));
        Assert.NotNull(wingman.Pilot);
        Assert.Equal(wingman.Pilot, seat.Pilot);
        Assert.Equal(1, seat.Guest);
        Assert.Same(sortie.Seats[0], seated.Seats[0]);
        Assert.Null(sortie.Seats[1].Guest);
    }

    [Fact]
    public void GuestRefusal_NamesTheCaptainsSeatASpareADuelAndATakenSeat()
    {
        var sortie = Sortie(wingmen: 1, spares: 1);

        Assert.Null(CareerSorties.GuestRefusal(sortie, 1));
        Assert.Equal("the captain's seat", CareerSorties.GuestRefusal(sortie, 0));
        Assert.Equal("no wingman's seat", CareerSorties.GuestRefusal(sortie, 2));
        Assert.Equal("a guest already flies it", CareerSorties.GuestRefusal(CareerSorties.SeatGuest(sortie, 1, 1), 1));
        Assert.Equal("a duel flies no wingman", CareerSorties.GuestRefusal(sortie with { Event = (int)EventSortieKind.PilotDuel }, 1));
        Assert.Null(CareerSorties.GuestRefusal(sortie with { Job = (int)JobType.Duel }, 1));
        Assert.Throws<ArgumentException>(() => CareerSorties.SeatGuest(sortie, 0, 1));
    }

    [Theory]
    [InlineData(JobType.Duel)]
    [InlineData(JobType.Patrol)]
    public void SeatGuests_GuestsWithNoGangSeat_FlyLoanersAmongTheWingmanSeats_APilotDuelsFlyNone(JobType job)
    {
        var sortie = Sortie(wingmen: 0, spares: 1) with { Job = (int)job };
        var spare = sortie.Seats![1];

        var seated = CareerSorties.SeatGuests(sortie, new[] { 1, 2 }, new[] { 0, 0 });

        Assert.Equal(2, seated.Wingmen);
        Assert.Equal(sortie.Seats.Count + 2, seated.Seats!.Count);
        Assert.Same(sortie.Seats[0], seated.Seats[0]);
        Assert.Equal(new int?[] { 1, 2 }, new[] { seated.Seats[1].Guest, seated.Seats[2].Guest });
        Assert.All(seated.Seats.Skip(1).Take(2), s => Assert.True(s.Plane < 0 && s.Pilot == null && s.Build.Airframe == CSVM.Session.Campaign.CoopPlanePool.StockAirframe));
        Assert.NotEqual(seated.Seats[1].Plane, seated.Seats[2].Plane);
        Assert.Same(spare, seated.Seats[3]);
        // A mutiny's wingmen fly with the captain against the deserters, so its guests fly too.
        var mutiny = sortie with { Event = (int)EventSortieKind.Mutiny };
        Assert.Equal(2, CareerSorties.SeatGuests(mutiny, new[] { 1, 2 }, new[] { 0, 0 }).Wingmen);
        var pilotDuel = sortie with { Event = (int)EventSortieKind.PilotDuel };
        Assert.Equal(pilotDuel, CareerSorties.SeatGuests(pilotDuel, new[] { 1, 2 }, new[] { 0, 0 }));
    }

    [Fact]
    public void SeatGuests_AScenariosGuests_FlyASpareOrALoanerBesideItsAuthoredSeats()
    {
        var scenario = Sortie(wingmen: 1, spares: 2) with { Scenario = "solo-recon" };
        var (authored, spare, kept) = (scenario.Seats![1], scenario.Seats[2], scenario.Seats[3]);
        Assert.Equal("a scenario guest flies a spare", CareerSorties.GuestRefusal(scenario, 1));

        var seated = CareerSorties.SeatGuests(scenario, new[] { 1, 2 }, null, new[] { spare, CareerSorties.LoanerSeat(2, null) });

        // The authored seats stand as authored; the guests' seats follow them, and the spare a guest flies leaves the captain's.
        Assert.Equal(3, seated.Wingmen);
        Assert.Equal((scenario.Seats[0], authored), (seated.Seats![0], seated.Seats[1]));
        Assert.Equal((spare.Plane, 1, (CareerPilotSpec?)null), (seated.Seats[2].Plane, seated.Seats[2].Guest, seated.Seats[2].Pilot));
        Assert.True(seated.Seats[3] is { Guest: 2, Plane: < 0, Pilot: null });
        Assert.Equal(new[] { kept }, seated.Seats.Skip(4));
    }

    // A duel's slots count its guests alone, so a duel scenario's guests take the seats after the captain's. Its authored
    // wingman stays aboard, past the wingman seats the mission spawns.
    [Fact]
    public void SeatGuests_ADuelScenariosGuests_FlyBeforeItsAuthoredWingman()
    {
        var duel = Sortie(wingmen: 1) with { Job = (int)JobType.Duel, Scenario = "duel" };
        var authored = duel.Seats![1];

        var seats = CareerSorties.SeatGuests(duel, new[] { 1, 2 }).Seats!;

        Assert.Equal(new int?[] { null, 1, 2, null }, seats.Select(s => s.Guest));
        Assert.Same(authored, seats[3]);
        Assert.All(seats.Skip(1).Take(2), s => Assert.True(s.Plane < 0 && s.Plane != SortieOrder.LoanPlane(1)));
        Assert.Equal(seats[1].Plane - 1, seats[2].Plane);
    }

    [Fact]
    public void SeatGuest_ATraitorInTheSeatTurnsNoMore()
    {
        var sortie = Sortie(wingmen: 1);
        int traitor = sortie.Seats![1].Pilot!.Id;

        Assert.Null(CareerSorties.SeatGuest(sortie with { Traitor = traitor }, 1, 1).Traitor);
        Assert.Equal(77, CareerSorties.SeatGuest(sortie with { Traitor = 77 }, 1, 1).Traitor);
    }

    [Fact]
    public void SeatGuests_FillTheWingmenSeatsInOrderOrAsPicked_AndAGuestPastThemFliesAnAddedSeat()
    {
        var sortie = Sortie(wingmen: 2);

        var inOrder = CareerSorties.SeatGuests(sortie, new[] { 1, 2, 3 });
        var picked = CareerSorties.SeatGuests(sortie, new[] { 1, 2 }, new[] { 2, 1 });

        Assert.Equal(new int?[] { null, 1, 2, 3 }, inOrder.Seats!.Select(s => s.Guest));
        Assert.Equal(3, inOrder.Wingmen);
        Assert.Equal(new int?[] { null, 2, 1 }, picked.Seats!.Select(s => s.Guest));
    }

    [Fact]
    public void TheWord_CarriesTheWholeLaunchSpecSoAGuestRebuildsTheSameContract()
    {
        var sortie = CareerSorties.SeatGuest(Sortie(wingmen: 1, spares: 1), 1, 1) with
        {
            Heat = 55,
            Fame = 12,
            Rival = "blackhats",
            Grudge = 140,
            Shown = 2,
            Defence = new CareerDefenceSpec(6, 1.25, 1.5, 0.5, 2),
            Ace = new CareerAceSpec(9, "Ace Name", 3, "medusa", new[] { 7, 8, 6, 5 }, 1),
            Generated = new GeneratedStage("desert", 41, true, new SavedGrid(new[] { "dune 1 0 0", "mesa 0 1 1" }, new[] { "base 2 3 4" }), SetPieceKind.Harbour),
            Ironman = true,
            SecondChances = false,
            ZeppelinName = "Night Heron",
            ZeppelinClass = "stonewall",
            ZeppelinLivery = "british",
            ZeppelinWires = true,
        };
        sortie = sortie with { Seats = sortie.Seats!.Select((s, i) => i == 1 ? s with { Pilot = s.Pilot! with { Name = "'Preacher' Quarles" } } : s).ToList() };
        var fit = sortie.Seats![1].Fit!;
        fit.SetGunAmmo(2, "magnesium");
        fit.SetPylon(3, "wep_06");

        var read = CareerCoop.Read(CareerCoop.Write(new CareerCoopWord("C3", PatrolSeed, sortie)));

        Assert.NotNull(read);
        Assert.Equal(("C3", (ulong?)PatrolSeed), (read!.Chapter, read.CareerSeed));
        var got = read.Sortie;
        Assert.Equal((sortie.Job, sortie.Threat, sortie.Seed, sortie.Wingmen, sortie.Heat, sortie.Fame, sortie.Rival, sortie.Grudge, sortie.Shown, sortie.Defence, sortie.Ironman, sortie.SecondChances),
            (got.Job, got.Threat, got.Seed, got.Wingmen, got.Heat, got.Fame, got.Rival, got.Grudge, got.Shown, got.Defence, got.Ironman, got.SecondChances));
        Assert.Equal((sortie.Ace!.Name, sortie.Ace.Airframe), (got.Ace!.Name, got.Ace.Airframe));
        Assert.Equal(sortie.Ace.Skills, got.Ace.Skills);
        Assert.Equal(sortie.Generated, got.Generated);
        Assert.Equal("Night Heron", CareerCoop.GuestSpec(SessionSpec.Parse(new[] { "--mute" }), read, 1)!.World.CareerSortie!.Value.ZeppelinName);
        Assert.Equal("stonewall", got.ZeppelinClass);
        Assert.Equal("stonewall", CareerCoop.GuestSpec(SessionSpec.Parse(new[] { "--mute" }), read, 1)!.World.CareerSortie!.Value.ZeppelinClass);
        Assert.Equal("british", got.ZeppelinLivery);
        Assert.Equal("british", CareerCoop.GuestSpec(SessionSpec.Parse(new[] { "--mute" }), read, 1)!.World.CareerSortie!.Value.ZeppelinLivery);
        Assert.True(got.ZeppelinWires);
        Assert.True(CareerCoop.GuestSpec(SessionSpec.Parse(new[] { "--mute" }), read, 1)!.World.CareerSortie!.Value.ZeppelinWires);
        Assert.Equal(sortie.Seats.Select(s => (s.Plane, s.Build.Name, s.Build.Airframe, s.Guest, s.Pilot?.Id, s.Pilot?.Name)), got.Seats!.Select(s => (s.Plane, s.Build.Name, s.Build.Airframe, s.Guest, s.Pilot?.Id, s.Pilot?.Name)));
        Assert.Equal(sortie.Seats[1].ZoneDamage, got.Seats![1].ZoneDamage);
        Assert.Equal(("magnesium", "wep_06"), (got.Seats[1].Fit!.GunAmmoFor(2), got.Seats[1].Fit!.PylonFor(3)));
        Assert.Equal(sortie.Seats[0].Pilot!.Skills, got.Seats[0].Pilot!.Skills);
        Assert.Null(CareerCoop.Read("not a word"));

        // The guest's launch resolves the very contract the host's does, the generator's whole input.
        var cli = SessionSpec.Parse(new[] { "--mute" });
        var hostContract = CareerSorties.ContractFor(SessionSpec.FromCareer(cli, "C3", sortie, new[] { "player_devastator" }).World)!.Value;
        var guestContract = CareerSorties.ContractFor(CareerCoop.GuestSpec(cli, read with { CareerSeed = null }, 1)!.World)!.Value;
        Assert.Equal(hostContract, guestContract);
    }

    [Fact]
    public void GuestSpec_FliesTheSeatItsHostGaveIt_KeepingTheHostsSeed()
    {
        var sortie = CareerSorties.SeatGuest(Sortie(wingmen: 1), 1, guest: 1);
        var cli = SessionSpec.Parse(new[] { "--mute" });

        var spec = CareerCoop.GuestSpec(cli, new CareerCoopWord("C3", PatrolSeed, sortie), 1);

        Assert.NotNull(spec);
        Assert.Equal(StockAirframes.Node(sortie.Seats![1].Build.Airframe), spec!.Aircraft.PlaneName);
        Assert.Equal((ulong?)PatrolSeed, spec.World.CareerSeed);
        Assert.Equal(sortie.Seats, spec.World.CareerSortie!.Value.Seats);
        Assert.Null(CareerCoop.GuestSpec(cli, new CareerCoopWord("C3", PatrolSeed, sortie), 2));
    }

    [Fact]
    public void CareerGuestField_SeatsEachGuestOnItsCareerPlane()
    {
        var sortie = Sortie(wingmen: 1);
        var roster = new[]
        {
            new NetSeat { SeatIndex = 0, PeerId = 1, FlownHere = true, PlaneNode = "player_devastator" },
            new NetSeat { SeatIndex = 1, PeerId = 2, FlownHere = false, PlaneNode = "player_bhawk" },
        };

        var (seats, seated) = SeatFields.CareerGuestField(roster, sortie, null);

        Assert.Equal(1, seated.Seats![1].Guest);
        Assert.Equal(StockAirframes.Node(sortie.Seats![1].Build.Airframe), seats[1].PlaneNode);
        Assert.Equal("player_devastator", seats[0].PlaneNode);
        Assert.Same(seated.Seats[1], SeatFields.CareerSeatFor(seated, 1));
        Assert.Same(seated.Seats[0], SeatFields.CareerSeatFor(seated, 0));
    }

    [Fact]
    public void GuestReport_FoldsTheGuestsWordsAsAPlaneFlownForItsPilotWithNoInjury()
    {
        var seat = CareerSorties.SeatGuest(Sortie(wingmen: 1), 1, 1).Seats![1];
        var words = new Dictionary<int, float>
        {
            [0] = 12,
            [2] = 3,
            [GangFlight.PartsKey] = (int)PlaneParts.Engine,
            [GangFlight.GunKey] = 40,
            [GangFlight.GunKey + 1] = 25,
            [GangFlight.PylonKey + 2] = 2,
        };

        var report = GangFlight.GuestReport(seat, words, kills: 2, downed: true, new[] { "wep_51", "wep_50" }, new[] { "none", "none", "wep_06" });

        Assert.Equal((seat.Plane, seat.Pilot!.Id, (InjuryOutcome?)null, true, 2), (report.Plane, report.Pilot, report.Injury, report.Crashed, report.Kills));
        Assert.Equal(new[] { 12, 0, 3, 0 }, report.ZoneDamage);
        Assert.Equal(PlaneParts.Engine, report.PartsHit);
        Assert.Equal(40, report.RoundsFired[new AmmoLine(2, AmmoKind.DumDum)]);
        Assert.Equal(25, report.RoundsFired[new AmmoLine(2, AmmoKind.Slug)]);
        Assert.Equal(new KeyValuePair<string, int>("wep_06", 2), Assert.Single(report.RocketsFired));
    }

    [Fact]
    public void TheCareer_CreditsAGuestsRowToThePilotItTookOver_WithNoInjury()
    {
        var state = CareerState.New("Guest Gang", 7711, Enumerable.Range(0, 2).Select(i => new CustomPlaneDef
        {
            Name = $"Plane {i}",
            Airframe = 5,
            Engine = 1,
            ArmourNose = 4,
            ArmourTail = 4,
            ArmourLeftWing = 4,
            ArmourRightWing = 4,
        }), new CareerTunes { Crew = new() { RodeDownInjuryOdds = (0, 0, 1), BailedInjuryOdds = (0, 0, 1) } });
        var line = new AmmoLine(2, AmmoKind.DumDum);
        state.Hold.AddRounds(line, 100);
        var wingman = state.Hands.Crew[1];
        var (sorties, kills) = (wingman.Sorties, wingman.Kills);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var result = new SortieResult { PrimaryMet = true };
        result.Planes.Add(new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id });
        result.Planes.Add(new PlaneReport { Plane = 1, Pilot = wingman.Id, Guest = 1, Kills = 1, ZoneDamage = new[] { 9, 0, 0, 0 }, Crashed = true, RoundsFired = new() { [line] = 30 } });

        var outcome = state.CompleteSortie(result);

        // Certain death for any flier who rode a plane down, so a roll for the guest's pilot would show.
        Assert.Empty(outcome.Injuries);
        Assert.Contains(wingman, state.Hands.Crew);
        Assert.Equal((sorties + 1, kills + 1), (wingman.Sorties, wingman.Kills));
        Assert.Equal(70, state.Hold.RoundsOf(line));
        Assert.Contains(1, outcome.Wrecked);
        Assert.Equal(state.Planes[1].ZoneCapacity(ArmourZone.Nose), state.Planes[1].ZoneDamage(ArmourZone.Nose));
    }

    [Fact]
    public void AnAllowedGuestsBuy_CrossesAsARequestAndChangesTheHostsCareerAlone()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        hostDoor.HostFlow.SetGuestActs(GuestPeer(hostDoor), true);
        Settle(hostDoor, guestDoor);
        Assert.True(guestDoor.CoopGuestActionsAllowed);
        guest.Relay = guestDoor.TellCareerRequest;
        var (calibre, shelf) = host.Current!.Voyage.Shelf.Guns.First();
        int cash = host.Current.Ledger.Cash;

        Assert.True(guest.BuyGuns(calibre, 1));
        Settle(hostDoor, guestDoor);
        var heard = hostDoor.TakeCareerRequests().ToList();

        Assert.Equal(nameof(CareerFeature.BuyGuns), CareerCoop.ReadRequest(Assert.Single(heard))!.Verb);
        Assert.Equal(new[] { calibre, 1 }, CareerCoop.ReadRequest(heard[0])!.Args);
        Assert.Equal(1, host.ApplyGuests(heard));
        Assert.True(host.Current.Ledger.Cash < cash);
        Assert.Equal(shelf - 1, host.Current.Voyage.Shelf.GunsOf(calibre));
        Assert.Equal(1, host.Current.Hold.GunsOf(new GunStock(calibre)));

        // The guest's copy waits for the host's next save; nothing on it changed.
        Assert.Equal(cash, guest.Current!.Ledger.Cash);
        Assert.Equal(shelf, guest.Current.Voyage.Shelf.GunsOf(calibre));
    }

    [Fact]
    public void AnAllowedGuestsRaise_OnATabletopStat_CrossesAsARequestAndSpendsTheHostsPoint()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        hostDoor.HostFlow.SetGuestActs(GuestPeer(hostDoor), true);
        Settle(hostDoor, guestDoor);
        guest.Relay = guestDoor.TellCareerRequest;
        var pilot = host.Current!.Hands.Crew.First(c => c.IsPilot);
        pilot.StatPoints = 1;
        int rating = pilot[PilotSkill.SixthSense];

        // The guest follows the host's career as it now stands, so the request's stamp names it.
        Assert.True(guest.Follow(host.Snapshot()!));

        Assert.True(guest.RaiseSkill(pilot.Id, PilotSkill.SixthSense));
        Settle(hostDoor, guestDoor);
        var heard = hostDoor.TakeCareerRequests().ToList();

        Assert.Equal(nameof(CareerFeature.RaiseSkill), CareerCoop.ReadRequest(Assert.Single(heard))!.Verb);
        Assert.Equal(new[] { pilot.Id, (int)PilotSkill.SixthSense }, CareerCoop.ReadRequest(heard[0])!.Args);
        Assert.Equal(1, host.ApplyGuests(heard));
        Assert.Equal((rating + 1, 0), (pilot[PilotSkill.SixthSense], pilot.StatPoints));

        // A stat off the six is refused without throwing.
        pilot.StatPoints = 1;
        ulong stamp = CareerCoop.Stamp(host.Snapshot()!);
        Assert.Equal(0, host.ApplyGuests(new[] { CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.RaiseSkill), new[] { pilot.Id, 6 }, Stamp: stamp)) }));
        Assert.Equal(1, pilot.StatPoints);

        // The captain is the host's own: their point stays theirs, however the request came about.
        var captain = host.Current.Hands.Captain;
        captain.SetSkills(new[] { 3, 3, 3, 3, 3, 3 });
        captain.StatPoints = 1;
        stamp = CareerCoop.Stamp(host.Snapshot()!);
        Assert.Equal(0, host.ApplyGuests(new[] { CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.RaiseSkill), new[] { captain.Id, 0 }, Stamp: stamp)) }));
        Assert.Equal((3, 1), (captain[PilotSkill.Constitution], captain.StatPoints));
    }

    [Fact]
    public void WithoutTheHostsLeave_AGuestReadsOnlyAndTheHostRefusesARequest()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        Assert.False(guestDoor.CoopGuestActionsAllowed);
        int calibre = host.Current!.Voyage.Shelf.Guns.First().Key;
        int cash = host.Current.Ledger.Cash;

        // No relay: the followed copy refuses the press and sends nothing.
        Assert.False(guest.BuyGuns(calibre, 1));
        Settle(hostDoor, guestDoor);
        Assert.Empty(hostDoor.TakeCareerRequests());

        // A request that arrives anyway, as from a guest whose leave the host has since taken back, is dropped at the door.
        ulong stamp = CareerCoop.Stamp(host.Snapshot()!);
        string request = CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.BuyGuns), new[] { calibre, 1 }, Stamp: stamp));
        guestDoor.TellCareerRequest(request);
        Settle(hostDoor, guestDoor);
        Assert.Empty(hostDoor.TakeCareerRequests());

        // Another guest's leave is not this one's.
        hostDoor.HostFlow.SetGuestActs(GuestPeer(hostDoor) + 1, true);
        guestDoor.TellCareerRequest(request);
        Settle(hostDoor, guestDoor);
        Assert.False(guestDoor.CoopGuestActionsAllowed);
        Assert.Empty(hostDoor.TakeCareerRequests());
        Assert.Equal(cash, host.Current.Ledger.Cash);

        // Garbled requests are refused, an enum or a calibre off every table among them, without throwing.
        string[] garbled =
        {
            "not a request",
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.BuyGuns), new[] { 999, 1 }, Stamp: stamp)),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.BuyRounds), new[] { calibre, 99, 1 }, Stamp: stamp)),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.BuyCargo), new[] { -5, 1 }, Stamp: stamp)),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.BuyEngine), new[] { 99, 0, 0, 1 }, Stamp: stamp)),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.Search), new[] { 77, 1, 0, 0, 0, 0 }, Stamp: stamp)),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.Search), new[] { (int)BrokerGoods.Guns, 1_000_000, 0, 0, 0, 0 }, Stamp: stamp)),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.Search), new[] { (int)BrokerGoods.Rockets, 1, 0, 0, 0, 0 }, Stamp: stamp) with { Text = "made-up" }),
        };
        Assert.Equal(0, host.ApplyGuests(garbled));
        Assert.Equal(cash, host.Current.Ledger.Cash);

        // ABLE-TO-FAIL CONTROL: the same request with leave buys once. Its stamp then names a career the buy moved on from,
        // so the repeat, whose indices could name other targets, is refused.
        hostDoor.HostFlow.SetGuestActs(GuestPeer(hostDoor), true);
        guestDoor.TellCareerRequest(request);
        guestDoor.TellCareerRequest(request);
        Settle(hostDoor, guestDoor);
        Assert.Equal(1, host.ApplyGuests(hostDoor.TakeCareerRequests()));
        Assert.True(host.Current.Ledger.Cash < cash);
        Assert.Equal(1, host.Current.Hold.GunsOf(new GunStock(calibre)));
    }

    [Fact]
    public void AnAllowedGuestsRefit_FitsItsCopyAndCrossesAsOneRequestAtBook_WhichTheHostBooks()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        hostDoor.HostFlow.SetGuestActs(GuestPeer(hostDoor), true);
        Settle(hostDoor, guestDoor);
        guest.Relay = guestDoor.TellCareerRequest;
        string followed = guest.Snapshot()!;
        int nose = host.Current!.Planes[0].ZoneCapacity(ArmourZone.Nose), cash = host.Current.Ledger.Cash;

        string entry = guest.OpenRefit()!;
        Assert.True(guest.FitArmour(0, ArmourZone.Nose, (nose / HangarEconomy.ArmourUnitsPerStep) + 1));
        Assert.True(guest.RenamePlane(0, "Gul"));
        Assert.True(guest.RenamePlane(0, "Gull"));
        Assert.True(guest.Repaint(0, b => HangarPaint.SetDecal(b, 0, 7)));

        // The picks fit the guest's copy alone and nothing crosses before BOOK THE WORK.
        Assert.True(guest.Current!.Planes[0].ZoneCapacity(ArmourZone.Nose) > nose);
        Settle(hostDoor, guestDoor);
        Assert.Empty(hostDoor.TakeCareerRequests());

        Assert.True(guest.CommitRefit(0, entry));
        Assert.Equal(followed, guest.Snapshot());
        Settle(hostDoor, guestDoor);
        var heard = hostDoor.TakeCareerRequests().ToList();
        var request = CareerCoop.ReadRequest(Assert.Single(heard))!;
        Assert.Equal(nameof(CareerFeature.CommitRefit), request.Verb);
        Assert.Equal(3, request.Text!.Split('\n').Length);

        Assert.Equal(1, host.ApplyGuests(heard));
        var plane = host.Current.Planes[0];
        Assert.True(plane.ZoneCapacity(ArmourZone.Nose) > nose);
        Assert.Equal(("Gull", 7, false), (plane.Build.Name, plane.Build.NoseDecal, plane.ShippedSkins));
        Assert.True(host.Current.Ledger.Cash < cash);
        Assert.True(plane.InShop);
    }

    [Fact]
    public void AGuestsRefit_IsRefusedWhenStaleOrWithoutLeave_AndARefusedPickPutsTheHostBack()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        int nose = host.Current!.Planes[0].ZoneCapacity(ArmourZone.Nose);
        int press = (nose / HangarEconomy.ArmourUnitsPerStep) + 1;

        // Without leave there is no relay: the visit fits nothing.
        string entry = guest.OpenRefit()!;
        Assert.False(guest.FitArmour(0, ArmourZone.Nose, press));
        Assert.False(guest.CommitRefit(0, entry));

        // With leave, a host's save during the visit leaves the guest's copy still until the visit ends. The visit's request
        // carries the stamp of the copy it opened on, so it is refused.
        hostDoor.HostFlow.SetGuestActs(GuestPeer(hostDoor), true);
        Settle(hostDoor, guestDoor);
        guest.Relay = guestDoor.TellCareerRequest;
        entry = guest.OpenRefit()!;
        Assert.True(guest.FitArmour(0, ArmourZone.Nose, press));
        Assert.True(host.Wait());
        Assert.True(guest.Follow(host.Snapshot()!));
        Assert.True(guest.Current!.Planes[0].ZoneCapacity(ArmourZone.Nose) > nose);
        Assert.True(guest.CommitRefit(0, entry));
        Assert.Equal(host.Snapshot(), guest.Snapshot());
        Settle(hostDoor, guestDoor);
        string saved = host.Snapshot()!;
        Assert.Equal(0, host.ApplyGuests(hostDoor.TakeCareerRequests()));
        Assert.Equal(saved, host.Snapshot());

        // A visit whose later pick is refused (an armour zone off the plane) changes nothing on the host.
        ulong stamp = CareerCoop.Stamp(saved);
        string picks = string.Join('\n',
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.FitArmour), new[] { 0, (int)ArmourZone.Nose, press })),
            CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.FitArmour), new[] { 0, 99, 1 })));
        var refused = CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.CommitRefit), new[] { 0 }, picks, stamp));
        Assert.Equal(0, host.ApplyGuests(new[] { refused }));
        Assert.Equal(saved, host.Snapshot());

        // So does a name the name box could not type, and a wing past the two.
        foreach (var bad in new[]
        {
            new CareerRequest(nameof(CareerFeature.RenamePlane), new[] { 0 }, "Gull\nX"),
            new CareerRequest(nameof(CareerFeature.RenamePlane), new[] { 0 }, "Güll"),
            new CareerRequest(nameof(CareerFeature.FitHardpoints), new[] { 0, 2, 1 }),
        })
        {
            Assert.Equal(0, host.ApplyGuests(new[] { CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.CommitRefit), new[] { 0 }, CareerCoop.WriteRequest(bad), stamp)) }));
            Assert.Equal(saved, host.Snapshot());
        }

        // A pick on another plane than the visit's is refused too. ABLE-TO-FAIL CONTROL: the armour pick alone books.
        string other = CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.FitArmour), new[] { 1, (int)ArmourZone.Nose, press }));
        Assert.Equal(0, host.ApplyGuests(new[] { CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.CommitRefit), new[] { 0 }, other, stamp)) }));
        string armour = picks.Split('\n')[0];
        Assert.Equal(1, host.ApplyGuests(new[] { CareerCoop.WriteRequest(new CareerRequest(nameof(CareerFeature.CommitRefit), new[] { 0 }, armour, stamp)) }));
        Assert.True(host.Current.Planes[0].ZoneCapacity(ArmourZone.Nose) > nose);
    }

    [Fact]
    public void AHostsLeave_GoesByTheConnection_SoAGuestOfTheSameCallsignHasNone()
    {
        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(5));
        var router = new RouterAccess(port => new UpnpPortMapResult(UpnpPortMapOutcome.NoGateway, port, "", "none"), _ => { });
        var doors = mesh.Select(m => new NetPlayFeature((_, _, _) => m, (_, _) => m, router)).ToArray();
        var (host, friend, stranger) = (doors[0], doors[1], doors[2]);
        friend.Identity.PlayerName = stranger.Identity.PlayerName = GuestName;
        host.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
        host.Offer(SessionAdvertMessage.NoMission, "Host Gang", 1);
        friend.OpenJoin();
        stranger.OpenJoin();
        Settle(doors);
        host.ShowCoop(NetCoopScreen.Cabin, SessionAdvertMessage.NoMission, 0, 0);
        Settle(doors);
        var peers = host.CoopGuests.Select(g => g.Peer).ToList();
        Assert.Equal(2, peers.Count);
        Assert.All(host.CoopGuests, g => Assert.Equal(GuestName, g.Name));

        host.HostFlow.SetGuestActs(peers[0], true);
        Settle(doors);
        Assert.Single(new[] { friend, stranger }, d => d.CoopGuestActionsAllowed);
        var allowed = friend.CoopGuestActionsAllowed ? friend : stranger;
        var other = allowed == friend ? stranger : friend;
        other.TellCareerRequest("other");
        allowed.TellCareerRequest("allowed");
        Settle(doors);
        Assert.Equal(new[] { "allowed" }, host.TakeCareerRequests());

        // The leave ends with the guest's connection, and with the door.
        mesh[0].Disconnect(peers[0]);
        Settle(host, other);
        Assert.False(host.HostFlow.GuestActs(peers[0]));
        host.HostFlow.SetGuestActs(peers[1], true);
        host.Close();
        Assert.False(host.HostFlow.GuestActs(peers[1]));
    }

    [Theory]
    [InlineData("{\"flight\":[[]]}")]
    [InlineData("{\"bill\":[[\"a\"]]}")]
    public void AGarbledDebrief_ReadsAsNone(string fields)
    {
        // The whole debrief reads, and the same one with a row cut short does not.
        string whole = CareerCoop.WriteDebrief(new CareerDebriefWord("Won", new[] { "Patrol" }, new (string, int?)[] { ("Two down", 1) },
            new[] { ("Fee", "$100") }, new[] { ("Kills", "2") }));
        Assert.NotNull(CareerCoop.ReadDebrief(whole));
        var node = System.Text.Json.Nodes.JsonNode.Parse(whole)!.AsObject();
        foreach (var (key, value) in System.Text.Json.Nodes.JsonNode.Parse(fields)!.AsObject())
        {
            Assert.True(node.ContainsKey(key));
            node[key] = value!.DeepClone();
        }

        Assert.Null(CareerCoop.ReadDebrief(node.ToJsonString()));
    }

    [Fact]
    public void Unpack_StopsAtItsCap()
    {
        string most = new('a', CareerCoop.MaxUnpacked);
        Assert.Equal(most, CareerCoop.Unpack(CareerCoop.Pack(most)));
        Assert.Null(CareerCoop.Unpack(CareerCoop.Pack(most + "a")));
    }

    private static int GuestPeer(NetPlayFeature hostDoor) => hostDoor.CoopGuests[0].Peer;

    // A host's started career and a guest following its save, their doors joined over a clean loopback.
    private static (CareerFeature Host, CareerFeature Guest, NetPlayFeature HostDoor, NetPlayFeature GuestDoor) Joined()
    {
        var host = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(TestData.TempDir(), "Careers")), newSeed: () => 7);
        Assert.True(host.Start("Host Gang"));
        var guest = new CareerFeature(() => new CareerStore(System.IO.Path.Combine(TestData.TempDir(), "Careers")));
        Assert.True(guest.Follow(host.Snapshot()!));

        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(5));
        var router = new RouterAccess(port => new UpnpPortMapResult(UpnpPortMapOutcome.NoGateway, port, "", "none"), _ => { });
        var hostDoor = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0], router);
        var guestDoor = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1], router);
        guestDoor.Identity.PlayerName = GuestName;
        hostDoor.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
        hostDoor.Offer(SessionAdvertMessage.NoMission, "Host Gang", 1);
        guestDoor.OpenJoin();
        Settle(hostDoor, guestDoor);
        hostDoor.ShowCoop(NetCoopScreen.Cabin, SessionAdvertMessage.NoMission, 0, 0);
        Settle(hostDoor, guestDoor);
        Assert.True(guestDoor.IsCoopGuest && guestDoor.FollowsCareer);
        return (host, guest, hostDoor, guestDoor);
    }

    private static void Settle(params NetPlayFeature[] doors)
    {
        for (int i = 0; i < 10; i++)
        {
            foreach (var door in doors)
            {
                door.Step(0.016);
            }
        }
    }

    // A fresh gang's patrol of the pinned seed, with this many wingmen and spare planes, each seated with its pilot.
    private static CareerSortieSpec Sortie(int wingmen, int spares = 0)
    {
        var seats = CareerSorties.FreshGangSeats(null).ToList();
        while (seats.Count < 1 + wingmen + spares)
        {
            seats.Add(seats[^1] with { Plane = seats.Count, Pilot = new CareerPilotSpec(100 + seats.Count, new[] { 3, 3, 3, 3, 3, 3 }, 0) });
        }

        return CareerSorties.SortieOf(ContractBoard.FirstOffer(PatrolSeed), wingmen) with { Seats = seats };
    }
}
