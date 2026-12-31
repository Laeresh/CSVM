using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Traitors: a wingman turning in flight and its debrief, a mechanic's sabotage, a ground hand's
/// tip-off, and the radio operator who catches either.</summary>
public class CareerTraitorTests
{
    private const ulong Seed = 41414;

    [Fact]
    public void ATraitorMechanic_DamagesASoundGunOnAccept_AndAnHonestOneNever()
    {
        var honest = NewCareer(new CareerTunes { Crew = new() { SabotageChance = 1 } });
        honest.Hands.Enlist(new CrewMember("Hal Fixit", CrewRole.Mechanic) { Skill = 5 });
        Assert.NotNull(honest.Jobs.Accept(honest.Voyage.Board.Offers[0].Id));
        Assert.All(honest.Planes, p => Assert.Equal(PlaneParts.None, p.DamagedParts));

        var state = NewCareer(new CareerTunes { Crew = new() { SabotageChance = 1 } });
        state.Hands.Enlist(new CrewMember("Sly Wrench", CrewRole.Mechanic) { Skill = 5, Traitor = true });
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));

        var hit = Assert.Single(state.Planes, p => p.DamagedParts != PlaneParts.None);
        Assert.Contains(hit.DamagedParts, new[] { PlaneParts.Gun1, PlaneParts.Gun2 });
        Assert.True(hit.CanFly);
        Assert.Null(state.Jobs.PendingEvent);
    }

    [Fact]
    public void ARadioOperator_CatchesTheSabotage_AndRaisesTheSuspicionEventOverTheMechanic()
    {
        var state = NewCareer(new CareerTunes { Crew = new() { SabotageChance = 1, RadioCatchPerSkill = 1 } });
        var mechanic = state.Hands.Enlist(new CrewMember("Sly Wrench", CrewRole.Mechanic) { Skill = 5, Traitor = true });
        state.Hands.Enlist(new CrewMember("Ears Malone", CrewRole.RadioOperator) { Skill = 1 });

        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));

        Assert.All(state.Planes, p => Assert.Equal(PlaneParts.None, p.DamagedParts));
        Assert.Equal(new PendingEvent(CareerEvents.TraitorSuspected, state.Day, mechanic.Id), state.Jobs.PendingEvent);
    }

    [Fact]
    public void ATraitorRadioOperator_CatchesNobody()
    {
        var state = NewCareer(new CareerTunes { Crew = new() { SabotageChance = 1, RadioCatchPerSkill = 1 } });
        state.Hands.Enlist(new CrewMember("Sly Wrench", CrewRole.Mechanic) { Skill = 5, Traitor = true });
        state.Hands.Enlist(new CrewMember("Ears Malone", CrewRole.RadioOperator) { Skill = 9, Traitor = true });

        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));

        Assert.Single(state.Planes, p => p.DamagedParts != PlaneParts.None);
        Assert.Null(state.Jobs.PendingEvent);
    }

    [Fact]
    public void ATraitorGroundHand_TipsOffAnAmbush_WhichAnHonestCrewNeverDraws()
    {
        var tunes = new CareerTunes { Travel = new() { EventChances = CareerTunes.Quiet.Travel.EventChances, AmbushChance = 0, AmbushChancePerThreatFloor = 0 }, Crew = new() { TipOffChance = 1, TipOffAmbushRise = 1 } };
        var honest = NewCareer(tunes);
        honest.Hands.Enlist(new CrewMember("Pat Quill", CrewRole.Navigator) { Skill = 0 });
        Assert.False(honest.Travel(Away(honest)).Ambush);

        var state = NewCareer(tunes);
        state.Hands.Enlist(new CrewMember("Pat Quill", CrewRole.Navigator) { Skill = 0, Traitor = true });
        var trip = state.Travel(Away(state));

        Assert.Null(trip.Refusal);
        Assert.True(trip.Ambush);
        Assert.Same(state.Voyage.Moored, state.Jobs.PendingDefence);
    }

    [Fact]
    public void ARadioOperator_CatchesTheTipOff_SoTheTripKeepsItsOwnChance()
    {
        var tunes = new CareerTunes { Travel = new() { EventChances = CareerTunes.Quiet.Travel.EventChances, AmbushChance = 0, AmbushChancePerThreatFloor = 0 }, Crew = new() { TipOffChance = 1, TipOffAmbushRise = 1, RadioCatchPerSkill = 1 } };
        var state = NewCareer(tunes);
        var hand = state.Hands.Enlist(new CrewMember("Pat Quill", CrewRole.Navigator) { Skill = 0, Traitor = true });
        state.Hands.Enlist(new CrewMember("Ears Malone", CrewRole.RadioOperator) { Skill = 1 });
        int day = state.Day;

        Assert.False(state.Travel(Away(state)).Ambush);

        Assert.Equal(new PendingEvent(CareerEvents.TraitorSuspected, day, hand.Id), state.Jobs.PendingEvent);
    }

    [Fact]
    public void TheTurncoat_IsATraitorWingmanWhoseRollPasses_NeverTheHonestOrTheCaptain()
    {
        var state = NewCareer(new CareerTunes { Crew = new() { TraitorTurnChance = 1 } });
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        var order = Order(state, pilot);
        Assert.Null(state.Hands.Turncoat(order));

        pilot.Traitor = true;
        Assert.Equal(pilot.Id, state.Hands.Turncoat(order));

        var never = NewCareer(new CareerTunes { Crew = new() { TraitorTurnChance = 0 } });
        never.Hands.Crew.First(c => c.IsPilot).Traitor = true;
        Assert.Null(never.Hands.Turncoat(Order(never, never.Hands.Crew.First(c => c.IsPilot))));
    }

    [Theory]
    [InlineData(false, AceFate.Killed)]
    [InlineData(true, AceFate.Captured)]
    public void ATraitorShotDown_ComesHomeAWreckInTheHangar_DeadOrJailed(bool bailed, AceFate fate)
    {
        var state = NewCareer();
        var traitor = state.Hands.Crew.First(c => c.IsPilot);
        traitor.Traitor = true;
        int planes = state.Planes.Count;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = false,
            Turned = traitor.Id,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id }, new PlaneReport { Plane = 1, Pilot = traitor.Id, Crashed = true, Bailed = bailed } },
        });

        Assert.Equal(new TraitorOutcome(traitor, fate), outcome.Traitor);
        Assert.Equal(planes, state.Planes.Count);
        Assert.False(state.Planes[1].CanFly);
        Assert.Contains(1, outcome.Wrecked);
        Assert.Empty(state.Spoils.Salvage);
        Assert.DoesNotContain(traitor, state.Hands.Crew);
        Assert.DoesNotContain(outcome.Injuries, i => i.Member == traitor);
        Assert.Equal(bailed, state.Spoils.Captives.Any(c => c.AceName == traitor.Name && c.Rank == CaptiveRank.Pilot));
    }

    [Fact]
    public void ATraitorUpAtTheEnd_FliesOffWithThePlane_AndJoinsTheGrudgingRival()
    {
        var state = NewCareer();
        var traitor = state.Hands.Crew.First(c => c.IsPilot);
        traitor.Traitor = true;
        var grudging = state.Rivals.All[^1];
        grudging.Grudge = 40;
        var lost = state.Planes[1];
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = true,
            Turned = traitor.Id,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id }, new PlaneReport { Plane = 1, Pilot = traitor.Id } },
        });

        Assert.Equal(new TraitorOutcome(traitor, AceFate.Escaped, grudging.Faction), outcome.Traitor);
        Assert.DoesNotContain(lost, state.Planes);
        Assert.DoesNotContain(traitor, state.Hands.Crew);
        var ace = Assert.Single(state.Rivals.Aces, a => a.Name == traitor.Name);
        Assert.Equal((grudging.Faction, lost.Build.Airframe, true, AceState.Active), (ace.Gang, ace.Airframe, ace.Grudge, ace.State));
    }

    [Fact]
    public void ASortieWithNoTurncoat_SettlesNoTraitor()
    {
        var state = NewCareer();
        state.Hands.Crew.First(c => c.IsPilot).Traitor = true;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = true,
            Planes = { new PlaneReport { Plane = 1, Pilot = state.Hands.Crew.First(c => c.IsPilot).Id } },
        });

        Assert.Null(outcome.Traitor);
        Assert.Equal(2, state.Planes.Count);
    }

    private static string Away(CareerState state)
    {
        var to = CareerPorts.All.First(p => p != state.Voyage.Moored && state.Voyage.TripQuote(p.Id).Refusal == null);
        return to.Id;
    }

    private static SortieOrder Order(CareerState state, CrewMember wingman) =>
        new(state.Voyage.Board.Offers[0], new List<SeatOrder>
        {
            new(0, new GunLoad?[CustomPlaneDef.GunSlots], new RocketLoad?[0], SortieOrder.PilotOf(state.Hands.Captain)),
            new(1, new GunLoad?[CustomPlaneDef.GunSlots], new RocketLoad?[0], SortieOrder.PilotOf(wingman)),
        });

    // Two planes, each with two guns: the captain, one pilot and an honest mechanic aboard.
    private static CareerState NewCareer(CareerTunes? tunes = null) => CareerState.New("Traitor Gang", Seed, Enumerable.Range(0, 2).Select(i =>
    {
        var def = new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern };
        def.Guns[0] = new GunChoice(1, false);
        def.Guns[1] = new GunChoice(1, false);
        return def;
    }).ToArray(), tunes);
}
