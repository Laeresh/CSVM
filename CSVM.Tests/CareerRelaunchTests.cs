using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 3's B14: the relaunch offer a downed captain reads (zeppelin-travel decision 15) and the sortie the
/// captain's down ends (zeppelin-travel decision 21). The offer and the career's side run with no engine.</summary>
public class CareerRelaunchTests
{
    private const string Rocket = "wep_06";

    private static readonly RelaunchKeys None = new(false, false, false, false);
    private static readonly RelaunchKeys Respawn = new(true, false, false, false);
    private static readonly RelaunchKeys Down = new(false, false, false, true);
    private static readonly RelaunchKeys Up = new(false, false, true, false);
    private static readonly RelaunchKeys Confirm = new(false, true, false, false);

    [Fact]
    public void ARespawnHeldThroughTheDown_OpensNothing_AFreshPressOpens_AndASecondLaunchesThePick()
    {
        var offer = new RelaunchOffer(new[] { "Spare A", "Spare B", "Spare C" }, 10f);

        Assert.Null(offer.Step(0.1f, Respawn));
        Assert.Null(offer.Step(0.1f, Respawn));
        Assert.False(offer.Open);
        Assert.Null(offer.Step(0.1f, None));
        Assert.Null(offer.Step(0.1f, Respawn));
        Assert.True(offer.Open);
        Assert.Equal(0, offer.Pick);

        // Down twice, up once, each a press of its own; holding one moves nothing more.
        offer.Step(0.1f, None);
        offer.Step(0.1f, Down);
        offer.Step(0.1f, Down);
        offer.Step(0.1f, None);
        offer.Step(0.1f, Down);
        Assert.Equal(2, offer.Pick);
        offer.Step(0.1f, None);
        offer.Step(0.1f, Up);
        Assert.Equal(1, offer.Pick);
        offer.Step(0.1f, None);

        Assert.Equal(1, Launch(offer, Respawn));
    }

    [Fact]
    public void UpFromTheFirstSpare_WrapsToTheLast_AndConfirmLaunchesToo()
    {
        var offer = new RelaunchOffer(new[] { "Spare A", "Spare B" }, 10f);
        offer.Step(0.1f, None);
        offer.Step(0.1f, Respawn);
        offer.Step(0.1f, None);
        offer.Step(0.1f, Up);
        offer.Step(0.1f, None);

        Assert.Equal(1, offer.Pick);
        Assert.Equal(1, Launch(offer, Confirm));
    }

    [Fact]
    public void ThreeSpares_AreEachReached_TheListOpenedLateStillGetsItsWholeCountdown_AndConfirmLaunches()
    {
        float wait = CareerTunes.Default.RelaunchWaitSeconds;
        var offer = new RelaunchOffer(new[] { "Spare A", "Spare B", "Spare C" }, wait);
        offer.Step(wait - 0.5f, None);
        offer.Step(0.1f, Respawn);

        // The countdown to open the list is over and the pick's own starts whole.
        offer.Step(wait - 0.5f, None);
        Assert.False(offer.Expired);
        var reached = new System.Collections.Generic.List<int>();
        for (int press = 0; press < 3; press++)
        {
            offer.Step(0.01f, Down);
            reached.Add(offer.Pick);
            offer.Step(0.01f, None);
        }

        Assert.Equal(new[] { 1, 2, 0 }, reached);
        offer.Step(0.01f, Up);
        offer.Step(0.01f, None);
        Assert.Equal(2, Launch(offer, Confirm));
        Assert.False(offer.Expired);
    }

    [Fact]
    public void WaitingPastTheTune_ExpiresTheOffer_OpenOrNot()
    {
        float wait = CareerTunes.Default.RelaunchWaitSeconds;
        var closed = new RelaunchOffer(new[] { "Spare A" }, wait);
        var open = new RelaunchOffer(new[] { "Spare A" }, wait);
        open.Step(0.1f, None);
        open.Step(0.1f, Respawn);

        closed.Step(wait - 0.1f, None);
        Assert.False(closed.Expired);
        closed.Step(0.2f, None);
        open.Step(wait, None);

        Assert.Equal(10f, wait);
        Assert.True(closed.Expired && open.Expired);
        Assert.Null(open.Step(0.1f, Respawn));
    }

    [Theory]
    [InlineData(true, false, 1, InjuryOutcome.Wounded, null)]
    [InlineData(true, false, 1, InjuryOutcome.BadlyHurt, "the captain is badly hurt")]
    [InlineData(false, false, 1, InjuryOutcome.Unhurt, "no zeppelin on the map")]
    [InlineData(true, true, 1, InjuryOutcome.Unhurt, "the relaunch is used")]
    [InlineData(true, false, 0, InjuryOutcome.Unhurt, "no fit spare plane aboard")]
    public void TheRelaunch_IsRefusedFarFromTheZeppelin_OnceUsed_WithNoSpare_AndBadlyHurt(bool zeppelin, bool used, int spares, InjuryOutcome injury, string? refusal)
    {
        Assert.Equal(refusal, CareerSorties.RelaunchRefusal(zeppelin, used, spares, injury));
    }

    [Fact]
    public void TheRollAtTheDown_NeverKillsTheCaptain_SoAKilledRollRefusesTheRelaunch()
    {
        var certain = new CareerTunes { Crew = new() { RodeDownInjuryOdds = (0, 0, 1) } };

        var captain = Hands.InjuryOf(0.5, bailed: false, heavy: false, captain: true, certain);
        var pilot = Hands.InjuryOf(0.5, bailed: false, heavy: false, captain: false, certain);

        Assert.Equal(InjuryOutcome.BadlyHurt, captain);
        Assert.Equal(InjuryOutcome.Killed, pilot);
        Assert.NotNull(CareerSorties.RelaunchRefusal(true, false, 1, captain));
    }

    [Fact]
    public void ACaptainDownResult_PaysTheObjectivesMetSoFar_AndAWithdrawnWingmanRollsNoInjury()
    {
        var state = Gang(2);
        var contract = state.Jobs.ActiveContract!;
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        var result = new SortieResult
        {
            PrimaryMet = true,
            SecondariesMet = 1,
            Planes =
            {
                new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Crashed = true, Injury = InjuryOutcome.Wounded },
                new PlaneReport { Plane = 1, Pilot = pilot.Id, Withdrawn = true },
            },
        };

        var outcome = state.CompleteSortie(result);

        Assert.Equal(contract.Fee, outcome.Fee);
        Assert.True(outcome.Bonus > 0);
        var injury = Assert.Single(outcome.Injuries);
        Assert.Same(state.Hands.Captain, injury.Member);
        Assert.Equal(InjuryOutcome.Wounded, injury.Outcome);
        Assert.True(pilot.IsFit);
        Assert.Equal(new[] { 0 }, outcome.Wrecked);
    }

    [Fact]
    public void ACaptainDownBeforeThePrimary_PaysNothing()
    {
        var state = Gang(2);
        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = false,
            SecondariesMet = 1,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Crashed = true, Injury = InjuryOutcome.Unhurt } },
        });

        Assert.Equal(0, outcome.Paid);
    }

    [Fact]
    public void TheRelaunchedPlane_TakesItsOwnReport_IsFerriedAsAPlaneFlown_AndTheCaptainKeepsTheWorseRoll()
    {
        var state = Gang(3);
        var threat = state.Jobs.ActiveContract!.Threat;
        var result = new SortieResult
        {
            PrimaryMet = false,
            Ferried = true,
            Planes =
            {
                new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Crashed = true, Injury = InjuryOutcome.Unhurt, Kills = 1 },
                new PlaneReport { Plane = 1, Pilot = state.Hands.Crew.First(c => c.IsPilot).Id, Withdrawn = true },
                new PlaneReport { Plane = 2, Pilot = state.Hands.Captain.Id, Crashed = true, Injury = InjuryOutcome.Wounded, Kills = 2, ZoneDamage = new[] { 5, 0, 0, 0 } },
            },
        };

        var outcome = state.CompleteSortie(result);

        Assert.Equal((1, 2), (state.Planes[0].Kills, state.Planes[2].Kills));
        Assert.Equal(new[] { 0, 2 }, outcome.Wrecked);
        Assert.Equal(3 * threat * CareerTunes.Default.FerryFeePerThreat, outcome.Ferry);
        var injury = Assert.Single(outcome.Injuries);
        Assert.Equal((InjuryOutcome.Wounded, InjuryState.Wounded), (injury.Outcome, state.Hands.Captain.Injury));
    }

    [Fact]
    public void TheLaunchSpec_SeatsEveryFitPlaneLeftAboard_AsTheCaptainsSpare()
    {
        var state = Gang(4, unfit: 3);
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0), SeatPick.Slug(1) with { Pilot = pilot.Id } }, _ => 100, out string? refusal);
        Assert.Null(refusal);

        var sortie = CareerSorties.SortieOf(order!, state);
        var spec = SessionSpec.Parse(new[] { "--career-seed=7" }).WithCareerSortie(sortie);
        var director = new CareerDirector(spec.World, spec.Probes, state.Jobs.ActiveContract!, Mission(wingmen: 1),
            SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));

        Assert.Equal(new[] { 0, 1, 2 }, sortie.Seats!.Select(s => s.Plane));
        var spare = Assert.Single(director.Relaunch.Spares);
        Assert.Equal((2, state.Hands.Captain.Id), (spare.Plane, spare.Pilot!.Id));
    }

    // The worst co-op case: a scenario's three authored wingmen and three guests, six wingman seats. The director starts each
    // guest's network seat in its own wingman seat's slot, seats 4 to 6, none on the captain or another plane's slot.
    [Fact]
    public void AScenariosThreeGuestsPastItsThreeWingmen_StartInWingmanSlotsFourToSix()
    {
        var state = Gang(4);
        var authored = new CareerSortieSpec((int)JobType.Patrol, 3, 1, 3, Enumerable.Range(0, 4).Select(i => CareerSorties.SeatOf(state.Planes[i], i, null)).ToList(),
            Scenario: "full");
        var sortie = CareerSorties.SeatGuests(authored, new[] { 1, 2, 3 });
        Assert.Equal(6, sortie.Wingmen);
        var spec = SessionSpec.Parse(new[] { "--career-seed=7" }).WithCareerSortie(sortie);
        var director = new CareerDirector(spec.World, spec.Probes, state.Jobs.ActiveContract!, Mission(wingmen: sortie.Wingmen),
            SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));

        var starts = director.SeatStarts(4).Select(s => s.Position).ToList();
        var slots = Enumerable.Range(0, 6).Select(i => CSVM.Session.InstantAction.InstantActionRuntime.WingmanSlotFor(i).Off(Vector3.Zero, director.Start.Forward)).ToList();
        Assert.Equal(Vector3.Zero, starts[0]);
        Assert.Equal(slots.Skip(3), starts.Skip(1));
        Assert.Equal(6, slots.Distinct().Count());
        Assert.DoesNotContain(Vector3.Zero, slots);
    }

    [Theory]
    [InlineData(16, true)]
    [InlineData(12, false)]
    public void ASpare_FliesItsKeptRack_OnlyWhereTheHoldCoversItAfterTheFlownSeats(int held, bool racked)
    {
        var state = Gang(3);
        state.Hold.AddRockets(Rocket, held);
        state.Planes[0].Rockets[0] = Rocket;
        state.Planes[2].Rockets[0] = Rocket;
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        var picks = new[] { SeatPick.Slug(0) with { Pylons = state.Planes[0].Rockets.ToArray() }, SeatPick.Slug(1) with { Pilot = pilot.Id } };

        var order = SortieOrder.Create(state, picks, _ => 8, out _)!;

        Assert.Equal(new RocketLoad(Rocket, 8), order.Seats[0].Pylons[0]);
        var spare = Assert.Single(order.Spares);
        Assert.Equal((2, state.Hands.Captain.Id), (spare.Plane, spare.Pilot.Id));
        Assert.Equal(racked ? new RocketLoad(Rocket, 8) : null, spare.Pylons[0]);
        Assert.Equal(racked ? Rocket : LoadoutChoice.None, CareerSorties.SortieOf(order, state).Seats![2].Fit!.WingCellFor(0));
    }

    [Fact]
    public void ACaptainWhoRelaunches_IsCreditedOneSortie_AndAPilotOnTwoPlanesOneSortiesExperience()
    {
        var state = Gang(3);
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        var tunes = CareerTunes.Default;
        int experience = pilot.Experience;

        state.CompleteSortie(new SortieResult
        {
            PrimaryMet = true,
            Planes =
            {
                new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Crashed = true, Injury = InjuryOutcome.Unhurt, Kills = 1 },
                new PlaneReport { Plane = 2, Pilot = state.Hands.Captain.Id, Kills = 2 },
            },
        });
        state.Hands.AwardExperience(new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Kills = 1 }, new PlaneReport { Plane = 2, Kills = 2 } } },
            new System.Collections.Generic.Dictionary<int, int> { [0] = pilot.Id, [2] = pilot.Id });

        Assert.Equal((1, 3), (state.Hands.Captain.Sorties, state.Hands.Captain.Kills));
        Assert.Equal(1, pilot.Sorties);
        // The 40 earned crosses the first level, which keeps the rest banked.
        Assert.Equal(experience + tunes.Crew.ExperiencePerSortie + (3 * tunes.Crew.ExperiencePerKill), pilot.Experience + (pilot.Level * tunes.Crew.LevelExperience[0]));
        Assert.Equal(1, pilot.Level);
    }

    // A press that picks: nothing launches until the picked plane's line has shown.
    private static int? Launch(RelaunchOffer offer, RelaunchKeys press)
    {
        Assert.Null(offer.Step(0.01f, press));
        Assert.True(offer.Launching);
        Assert.Null(offer.Step(RelaunchOffer.LaunchingSeconds - 0.02f, None));
        return offer.Step(0.03f, None);
    }

    // A gang of planes on its first offer; plane `unfit` has no engine, so it cannot fly.
    private static CareerState Gang(int planes, int unfit = -1)
    {
        var starters = Enumerable.Range(0, planes).Select(i => new CustomPlaneDef
        {
            Name = "Plane " + i,
            Airframe = 5,
            Engine = i == unfit ? CustomPlaneDef.EngineNone : 1,
            ArmourNose = 4,
            ArmourTail = 4,
            ArmourLeftWing = 4,
            ArmourRightWing = 4,
            LeftHardpoints = 1,
        });
        var state = CareerState.New("Relaunch Gang", 7, starters, CareerTunes.Default);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        return state;
    }

    private static MissionSpec Mission(int wingmen) => new()
    {
        Job = JobType.Patrol,
        Threat = 3,
        Seed = 1,
        Centre = Vector3.Zero,
        PlayerStart = Vector3.Zero,
        PlayerHeadingDeg = 0f,
        WingmanSeats = wingmen,
        Enemies = Array.Empty<EnemyFlight>(),
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = Array.Empty<MissionObjective>(),
        ReserveTrigger = ReserveTrigger.TimeElapsed,
        ReserveDelaySeconds = 120,
        Budget = 0,
        Spent = 0,
    };
}
