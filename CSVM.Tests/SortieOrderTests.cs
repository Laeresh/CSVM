using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's flight check order: fit planes and pilots only, and slug free. Specialist rounds and
/// rockets load only as full loads the hold covers (career-loop decisions 19, 28 and 36).</summary>
public class SortieOrderTests
{
    [Fact]
    public void SlugIsFreeAndLoadsFullFromAnEmptyHold()
    {
        var career = Career();

        var order = SortieOrder.Create(career, Crewed(career, SeatPick.Slug(0), SeatPick.Slug(1)), Cluster, out string? refusal);

        Assert.Null(refusal);
        Assert.Equal(1, order!.Wingmen);
        var gun = order.Seats[0].Guns[0]!.Value;
        Assert.Equal(new GunLoad(new AmmoLine(2, AmmoKind.Slug), 100), gun);
        Assert.Null(order.Seats[0].Guns[2]);
        Assert.Empty(career.Hold.Rounds);
    }

    [Fact]
    public void ASpecialistRoundLoadsOnlyAsAFullLoadTheHoldCovers()
    {
        var career = Career();
        var ap = new AmmoLine(2, AmmoKind.ArmourPiercing);
        career.Hold.AddRounds(ap, 99);

        Assert.Null(SortieOrder.Create(career, new[] { Pick(0, AmmoKind.ArmourPiercing) }, Cluster, out string? partial));
        Assert.NotNull(partial);

        career.Hold.AddRounds(ap, 1);
        var order = SortieOrder.Create(career, new[] { Pick(0, AmmoKind.ArmourPiercing) }, Cluster, out _);
        Assert.Equal(new GunLoad(ap, 100), order!.Seats[0].Guns[0]);
        Assert.Equal(100, career.Hold.RoundsOf(ap));
    }

    [Fact]
    public void TwoSeatsNeverClaimMoreThanTheHoldHolds()
    {
        var career = Career(Warhawk("A"), Warhawk("B"));
        var ap = new AmmoLine(2, AmmoKind.ArmourPiercing);
        career.Hold.AddRounds(ap, 150);

        Assert.Null(SortieOrder.Create(career, Crewed(career, Pick(0, AmmoKind.ArmourPiercing), Pick(1, AmmoKind.ArmourPiercing)), Cluster, out _));
        var order = SortieOrder.Create(career, Crewed(career, Pick(0, AmmoKind.ArmourPiercing), SeatPick.Slug(1)), Cluster, out _);
        Assert.NotNull(order);
        int claimed = order!.Seats.SelectMany(s => s.Guns).OfType<GunLoad>().Where(g => g.Line == ap).Sum(g => g.Rounds);
        Assert.True(claimed <= career.Hold.RoundsOf(ap));
    }

    [Fact]
    public void ARocketLoadsOnlyAsAFullRackOnAPylonThePlaneHas_ElseThePylonFliesEmpty()
    {
        var career = Career();
        career.Hold.AddRockets("wep_06", 3);
        var rocket = SeatPick.Slug(0) with { Pylons = new string?[] { "wep_06", null, null, null, null, null, null, null } };

        Assert.Null(SortieOrder.Create(career, new[] { rocket }, Cluster, out _)!.Seats[0].Pylons[0]);
        career.Hold.AddRockets("wep_06", 1);
        Assert.Equal(new RocketLoad("wep_06", 4), SortieOrder.Create(career, new[] { rocket }, Cluster, out _)!.Seats[0].Pylons[0]);

        // The Warhawk carries two pylons a wing, so cell 2 is not there.
        career.Hold.AddRockets("wep_06", 4);
        var missing = SeatPick.Slug(0) with { Pylons = new string?[] { null, null, "wep_06", null, null, null, null, null } };
        Assert.All(SortieOrder.Create(career, new[] { missing }, Cluster, out _)!.Seats[0].Pylons, p => Assert.Null(p));
    }

    [Fact]
    public void GroundedDuplicatedOrTooManySeatsAndNoContractAreRefused()
    {
        var career = Career(Warhawk("A"), Warhawk("B"), Warhawk("C"), Warhawk("D"), Warhawk("E"));
        career.Planes[1].DamagedParts = PlaneParts.Engine;

        Assert.Null(SortieOrder.Create(career, Crewed(career, SeatPick.Slug(0), SeatPick.Slug(1)), Cluster, out string? grounded));
        Assert.Contains("grounded", grounded);
        Assert.Null(SortieOrder.Create(career, Crewed(career, SeatPick.Slug(0), SeatPick.Slug(0)), Cluster, out _));
        Assert.Null(SortieOrder.Create(career, Crewed(career, Enumerable.Range(0, 5).Select(SeatPick.Slug).ToArray()), Cluster, out _));
        Assert.NotNull(SortieOrder.Create(career, Crewed(career, new[] { 0, 2, 3, 4 }.Select(SeatPick.Slug).ToArray()), Cluster, out _));

        career.Jobs.AbandonContract();
        Assert.Null(SortieOrder.Create(career, new[] { SeatPick.Slug(0) }, Cluster, out _));
    }

    [Fact]
    public void ASeatsLoadsReadAsTheFitALaunchSeatCarries()
    {
        var career = Career();
        career.Hold.AddRounds(new AmmoLine(2, AmmoKind.ArmourPiercing), 100);
        career.Hold.AddRockets("wep_06", 4);
        var pick = Pick(0, AmmoKind.ArmourPiercing) with { Pylons = new string?[] { null, "wep_06", null, null, null, null, null, null } };

        var fit = SortieOrder.Create(career, new[] { pick }, Cluster, out _)!.Seats[0].Fit();

        Assert.Equal("ap", fit.GunAmmoFor(1));
        Assert.Equal("slug", fit.GunAmmoFor(2));
        Assert.Null(fit.GunAmmoFor(3));
        Assert.Equal("wep_06", fit.WingCellFor(1));
        Assert.Equal(CSVM.Flight.Weapons.LoadoutChoice.None, fit.WingCellFor(0));
    }

    [Fact]
    public void AnUnknownWeaponCannotBeShownCovered()
    {
        var career = Career();
        career.Hold.AddRounds(new AmmoLine(2, AmmoKind.Magnesium), 1000);

        Assert.Null(SortieOrder.Create(career, new[] { Pick(0, AmmoKind.Magnesium) }, _ => 0, out _));
        Assert.NotNull(SortieOrder.Create(career, new[] { SeatPick.Slug(0) }, _ => 0, out _));
    }

    [Fact]
    public void EachWingmanSeatNeedsADistinctFitPilotAndTheOrderCarriesTheirSkills()
    {
        var career = Career(Warhawk("A"), Warhawk("B"), Warhawk("C"));
        var (first, second) = (career.Hands.Crew[1], career.Hands.Crew[2]);
        first.Traits = PilotTraits.Hothead;
        var mechanic = career.Hands.Crew.First(c => c.IsGroundCrew);
        SeatPick Flown(int plane, int? pilot) => SeatPick.Slug(plane) with { Pilot = pilot };

        Assert.Equal("A wingman seat has no pilot", Refusal(career, Flown(0, null), Flown(1, null)));
        Assert.Equal("Two seats name one pilot", Refusal(career, Flown(0, null), Flown(1, first.Id), Flown(2, first.Id)));
        Assert.Equal(mechanic.Name + " cannot fly", Refusal(career, Flown(0, null), Flown(1, mechanic.Id)));
        Assert.Equal("A seat names no one on the crew", Refusal(career, Flown(0, null), Flown(1, 99)));
        second.Injury = InjuryState.Wounded;
        Assert.Equal(second.Name + " cannot fly", Refusal(career, Flown(0, null), Flown(1, second.Id)));

        // Seat 0 is the captain's whatever it names, who has 1 in each stat until the first edit.
        var order = SortieOrder.Create(career, new[] { Flown(2, first.Id), Flown(0, first.Id) }, Cluster, out _)!;
        Assert.Equal(career.Hands.Captain.Id, order.Seats[0].Pilot.Id);
        Assert.Equal(new[] { 1, 1, 1, 1, 1, 1 }, order.Seats[0].Pilot.Skills);
        Assert.Equal(first.Id, order.Seats[1].Pilot.Id);
        Assert.Equal(Enum.GetValues<PilotSkill>().Select(s => first[s]), order.Seats[1].Pilot.Skills);
        Assert.Equal((int)PilotTraits.Hothead, order.Seats[1].Pilot.Traits);
        Assert.Same(order.Seats[1].Pilot, CareerSorties.SortieOf(order, career).Seats![1].Pilot);
    }

    [Fact]
    public void DefaultPilotsKeepTheLastPairingThenTakeTheBestRemaining()
    {
        var career = Career(Warhawk("A"), Warhawk("B"), Warhawk("C"), Warhawk("D"));
        var pilots = career.Hands.Crew.Where(c => c.IsPilot).ToList();
        (pilots[0][PilotSkill.DeadEye], pilots[0][PilotSkill.QuickDraw]) = (9, 9);
        (pilots[2][PilotSkill.SixthSense], pilots[2][PilotSkill.Constitution], pilots[2][PilotSkill.SteadyHand]) = (0, 0, 0);

        // A first sortie: best skill sum first, the weakest last.
        Assert.Equal(new int?[] { pilots[0].Id, pilots[1].Id, pilots[2].Id }, SortieOrder.DefaultPilots(career, new[] { 1, 2, 3 }));

        // Plane 3 keeps its last pilot; plane 1's is hurt, so the best remaining fit pilot takes it.
        career.CompleteSortie(new SortieResult
        {
            PrimaryMet = true,
            Planes = { new PlaneReport { Plane = 1, Pilot = pilots[0].Id }, new PlaneReport { Plane = 3, Pilot = pilots[2].Id } },
        });
        pilots[0].Injury = InjuryState.Wounded;
        Assert.Equal(new int?[] { pilots[1].Id, null, pilots[2].Id }, SortieOrder.DefaultPilots(career, new[] { 1, 2, 3 }));
    }

    [Fact]
    public void DefaultPlanesKeepTheLastSortiesSeatsWhileTheirPlanesCanFly()
    {
        var career = Career(Warhawk("A"), Warhawk("B"), Warhawk("C"), Warhawk("D"), Warhawk("E"));
        var pilots = career.Hands.Crew.Where(c => c.IsPilot).ToList();

        // A first sortie seats the gang in order.
        Assert.Equal(new[] { 0, 1, 2, 3 }, SortieOrder.DefaultPlanes(career, SortieOrder.MaxSeats));

        // The captain took E, a wingman D: both keep their seats, and the pilots stay paired.
        career.CompleteSortie(new SortieResult
        {
            PrimaryMet = true,
            Planes = { new PlaneReport { Plane = 4, Pilot = career.Hands.Captain.Id }, new PlaneReport { Plane = 3, Pilot = pilots[1].Id } },
        });
        var planes = SortieOrder.DefaultPlanes(career, SortieOrder.MaxSeats);
        Assert.Equal(new[] { 4, 3, 0, 1 }, planes);
        Assert.Equal(pilots[1].Id, SortieOrder.DefaultPilots(career, planes.Skip(1).ToList())[0]);
        Assert.Equal(new[] { 4 }, SortieOrder.DefaultPlanes(career, 1));

        // A plane that cannot fly gives its seat up.
        career.Planes[4].Wreck();
        Assert.Equal(new[] { 3, 0, 1, 2 }, SortieOrder.DefaultPlanes(career, SortieOrder.MaxSeats));
    }

    [Fact]
    public void AScenarioFliesExactlyItsSeats_AFixedPlaneOnLoan()
    {
        var career = Career(Warhawk("A"), Warhawk("B"), Warhawk("C"));
        var scenario = Seated("Fury", new string?[] { null });
        var loans = SortieOrder.Loans(scenario, null)!;
        Assert.Equal(new[] { "Fury", null }, loans.Select(l => l?.Name));
        Assert.Null(SortieOrder.Loans(Seated("Spitfire"), null));

        Assert.Equal("This sortie flies 2 seats", Refusal(career, loans, SeatPick.Slug(0)));
        Assert.Equal("This sortie flies 2 seats", Refusal(career, loans, Crewed(career, SeatPick.Slug(0), SeatPick.Slug(1), SeatPick.Slug(2))));

        // The loan seat's pick names no plane, and the gang plane the captain does not fly stays a spare.
        var order = SortieOrder.Create(career, Crewed(career, SeatPick.Slug(-1), SeatPick.Slug(1)), Cluster, out string? refusal, loans: loans)!;
        Assert.Null(refusal);
        Assert.Equal(new[] { SortieOrder.LoanPlane(0), 1 }, order.Seats.Select(s => s.Plane));
        Assert.Same(loans[0], order.Seats[0].Loan);
        Assert.Equal(new[] { 0, 2 }, order.Spares.Select(s => s.Plane));
        var seat = CareerSorties.SortieOf(order, career).Seats![0];
        Assert.Equal((SortieOrder.LoanPlane(0), "Fury", 0), (seat.Plane, seat.Build.Name, seat.ZoneDamage.Sum()));

        // The open seat's plane is still checked; a preset passes no loans and seats as before.
        career.Planes[1].Wreck();
        Assert.Contains("grounded", Refusal(career, loans, Crewed(career, SeatPick.Slug(-1), SeatPick.Slug(1))));
        Assert.NotNull(SortieOrder.Create(career, Crewed(career, SeatPick.Slug(0), SeatPick.Slug(2)), Cluster, out _));
    }

    [Fact]
    public void ALoanLostOrDamaged_CostsTheGangNothing_ItsPilotStillCredited()
    {
        CareerState Flown(bool loan)
        {
            var career = Career(Warhawk("A"), Warhawk("B"));
            var pilot = career.Hands.Crew.First(c => c.IsPilot);
            var result = new SortieResult { PrimaryMet = true, Ferried = true, Planes = { new PlaneReport { Plane = 0, Pilot = career.Hands.Captain.Id } } };
            if (loan)
            {
                result.Planes.Add(new PlaneReport
                {
                    Plane = SortieOrder.LoanPlane(1), Pilot = pilot.Id, Crashed = true, Injury = InjuryOutcome.Unhurt, Kills = 2,
                    ZoneDamage = new[] { 3, 3, 3, 3 }, PartsHit = PlaneParts.Engine,
                });
            }

            Assert.Empty(career.CompleteSortie(result).Wrecked);
            return career;
        }

        var (without, with) = (Flown(false), Flown(true));
        Assert.Equal(without.Ledger.Cash, with.Ledger.Cash);
        Assert.Equal(without.Planes.Select(p => (p.Sorties, p.Kills, p.NeedsRepair, p.CanFly)), with.Planes.Select(p => (p.Sorties, p.Kills, p.NeedsRepair, p.CanFly)));
        Assert.Equal(without.LastPairing, with.LastPairing);
        Assert.Equal(2, with.Hands.Crew.First(c => c.IsPilot).Kills);
    }

    private static Scenario Seated(string? captain, params string?[] wingmen) => new(
        "Seats", "C1", null, JobType.Patrol, string.Empty, ScenarioPlacement.Generated, captain, wingmen, Array.Empty<ScenarioMarker>(),
        Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);

    private static string? Refusal(CareerState career, System.Collections.Generic.IReadOnlyList<CustomPlaneDef?> loans, params SeatPick[] picks)
    {
        Assert.Null(SortieOrder.Create(career, picks, Cluster, out string? refusal, loans: loans));
        return refusal;
    }

    private static string? Refusal(CareerState career, params SeatPick[] picks)
    {
        Assert.Null(SortieOrder.Create(career, picks, Cluster, out string? refusal));
        return refusal;
    }

    // Every gun weapon a cluster of 200, every rocket a rack of 4: a single mount carries 100.
    private static int Cluster(string weapon) => weapon == "wep_06" || weapon == "wep_09" ? 4 : weapon.StartsWith("wep_") ? 200 : 0;

    // The picks with each wingman seat flown by the crew's pilots in turn.
    private static SeatPick[] Crewed(CareerState career, params SeatPick[] picks)
    {
        var pilots = career.Hands.Crew.Where(c => c.IsPilot).Select(c => c.Id).ToList();
        return picks.Select((p, seat) => seat == 0 ? p : p with { Pilot = pilots[seat - 1] }).ToArray();
    }

    private static SeatPick Pick(int plane, AmmoKind first) =>
        SeatPick.Slug(plane) with { Guns = new[] { first, AmmoKind.Slug, AmmoKind.Slug, AmmoKind.Slug } };

    private static CareerState Career(params CustomPlaneDef[] planes)
    {
        var career = CareerState.New("Order Gang", 7, planes.Length > 0 ? planes : new[] { Warhawk("A"), Warhawk("B") });
        career.Jobs.Accept(career.Voyage.Board.Offers[0].Id);
        return career;
    }

    // Two single .50s in groups 1 and 2, two pylons a wing.
    private static CustomPlaneDef Warhawk(string name)
    {
        var def = new CustomPlaneDef { Name = name, Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 4, ArmourLeftWing = 4, ArmourRightWing = 4, LeftHardpoints = 2, RightHardpoints = 2 };
        def.Guns[0] = new GunChoice(2, false);
        def.Guns[1] = new GunChoice(2, false);
        return def;
    }
}
