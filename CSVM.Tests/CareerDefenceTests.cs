using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The base defence (B15): the pending ambush flown as a contract of no fee at the
/// destination's threat floor, two raider waves on the mooring. Then the win's salvage and cells,
/// the loss's plunder and cells, and the gunner and gun deck reaching the broadside.</summary>
public class CareerDefenceTests
{
    [Fact]
    public void ThePendingDefence_IsAContractOfNoFee_AtTheThreatFloor_OnThePortsWorld()
    {
        var state = Ambushed("manhattan", cash: 10_000);

        var defence = state.Jobs.TakeDefence()!;

        Assert.Equal((JobType.Defence, 0, 3, "C5"), (defence.Job, defence.Fee, defence.Threat, defence.Chapter));
        Assert.Same(defence, state.Jobs.ActiveContract);
        Assert.Same(defence, state.Jobs.TakeDefence());
        Assert.Null(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        Assert.False(CareerSorties.CanFly("C3", JobType.Defence));
        Assert.Null(Gang().Jobs.TakeDefence());
    }

    [Fact]
    public void ATakenDefence_SurvivesTheSave()
    {
        var state = Ambushed("manhattan", cash: 10_000);
        var taken = state.Jobs.TakeDefence();

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;

        Assert.Equal(taken, loaded.Jobs.ActiveContract);
        Assert.Equal("manhattan", loaded.Jobs.PendingDefence?.Id);
        Assert.Equal(taken, loaded.Jobs.DefenceContract);
    }

    [Fact]
    public void TheGenerator_BuysTwoRaiderWaves_OnTheMooring_OutsideTheBudget()
    {
        var pandora = new ZeppelinSite(new Vector3(1000f, 130f, -2000f), 0f, "Net", SiteCatalogue.PandoraNode, "M04");
        var catalogue = SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), new[] { pandora });
        var contract = new Contract(0, JobType.Defence, EmployerKind.Militia, 1, 0, 0, 0, 11, "C3");

        var spec = CareerSorties.Generate("C3", contract, catalogue, 1)!;

        var seat = pandora.Position with { Y = CareerTunes.Default.MooringMinAltitude };
        Assert.Equal(seat, spec.Zeppelin!.Value.Position);
        Assert.Equal(seat, spec.Centre);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Initial);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
        Assert.Equal(ReserveTrigger.HalfFirstWaveDown, spec.ReserveTrigger);
        Assert.All(spec.Objectives, o => Assert.True(o.Primary && o.Kind == ObjectiveKind.DestroyWave));
        Assert.Equal(new[] { EnemyWave.Initial, EnemyWave.Reserve }, spec.Objectives.Select(o => o.Wave));
        Assert.Empty(spec.Targets);
        Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);
        Assert.Null(CareerSorties.Generate("C3", contract, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()), 1));
    }

    [Fact]
    public void TheSecondWave_ComesWhenHalfTheFirstIsDown()
    {
        var defence = Mission(ReserveTrigger.HalfFirstWaveDown);

        Assert.False(CareerSorties.ReserveDue(defence, 500f, firstWaveDown: false, targetDown: true, firstWaveHalfDown: false));
        Assert.True(CareerSorties.ReserveDue(defence, 0f, firstWaveDown: false, targetDown: false, firstWaveHalfDown: true));
        Assert.True(CareerSorties.ReserveDue(defence, 0f, firstWaveDown: true, targetDown: false));
    }

    [Fact]
    public void EveryPrimary_MustBeMet_SoTheFirstWaveAloneIsNoWin()
    {
        var contract = new Contract(0, JobType.Defence, EmployerKind.Militia, 1, 0, 0, 0, 11, "C3");
        var director = new CareerDirector(SessionSpec.Parse(new[] { "--career-seed=7" }), contract,
            Mission(ReserveTrigger.HalfFirstWaveDown, new(ObjectiveKind.DestroyWave, true), new(ObjectiveKind.DestroyTargets, true)),
            SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));
        director.Step(1f);
        Assert.Null(director.Ending);

        director.Quit();

        Assert.Single(director.Ending!.Met);
        Assert.False(director.Ending.PrimaryMet || director.Ending.Result.PrimaryMet);
    }

    [Fact]
    public void AWin_PaysNoFeeAndNoFerry_PicksSalvageAtTheFloor_AndClearsTheDefence()
    {
        var state = Ambushed("hollywood", cash: 10_000);
        state.Jobs.TakeDefence();
        var raider = new EnemyDown(4, new[] { new GunChoice(2, false), default, default, default }, 1, new Dictionary<string, int>(), OverLand: true, Bailed: true, ByGang: true);

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = true, Ferried = true, Planes = { new PlaneReport { Plane = 0 } }, EnemyDowns = { raider } });

        Assert.Equal((0, 0, 0, false), (outcome.Paid, outcome.Ferry, outcome.Plunder, outcome.CellsWrecked));
        Assert.DoesNotContain(state.Ledger.Entries, e => e.Category is LedgerCategory.ContractFee or LedgerCategory.Ferry or LedgerCategory.Plunder);
        Assert.Null(state.Jobs.PendingDefence);
        Assert.Null(state.Jobs.ActiveContract);
        Assert.False(state.Zeppelin.GasCellsWrecked);
        Assert.NotEmpty(state.Spoils.Salvage);
        Assert.Equal(state.Tunes.SalvagePoints(state.Tunes.ThreatFloorOf(CareerRegion.Hollywood)), state.Spoils.SalvagePoints);
    }

    [Fact]
    public void AWin_WithAGasBagLost_StillWrecksTheCells()
    {
        var state = Ambushed("hollywood", cash: 10_000);
        state.Jobs.TakeDefence();

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = true, GasbagsLost = 1, Planes = { new PlaneReport { Plane = 0 } } });

        Assert.True(outcome.CellsWrecked && state.Zeppelin.GasCellsWrecked);
        Assert.Equal(0, outcome.Plunder);
        Assert.Null(state.Jobs.PendingDefence);
    }

    [Fact]
    public void ALoss_IsPlunderedOfAQuarterOfTheCash_AndWrecksTheCells()
    {
        var state = Ambushed("hollywood", cash: 10_000);
        state.Jobs.TakeDefence();
        int before = state.Ledger.Cash;

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false, Planes = { new PlaneReport { Plane = 0 } } });

        int share = (int)Math.Round(before * state.Tunes.DefencePlunderShare, MidpointRounding.AwayFromZero);
        Assert.Equal(share, outcome.Plunder);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Plunder && e.Cash == -share);
        Assert.True(outcome.CellsWrecked && state.Zeppelin.GasCellsWrecked);
        Assert.Null(state.Jobs.PendingDefence);
        Assert.Empty(state.Spoils.Salvage);
    }

    [Fact]
    public void AbandoningTheDefence_ConcedesIt()
    {
        var state = Ambushed("hollywood", cash: 8_000);
        state.Jobs.TakeDefence();

        state.Jobs.AbandonContract();

        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Plunder && e.Cash == -2_000);
        Assert.True(state.Zeppelin.GasCellsWrecked);
        Assert.Null(state.Jobs.PendingDefence);
        Assert.Null(state.Jobs.ActiveContract);
    }

    [Fact]
    public void TheGunnerAndTheGunDeck_RideTheLaunch_OntoTheBroadside()
    {
        var state = Ambushed("hollywood", cash: 10_000);
        state.Hands.Enlist(new CrewMember("Hal Ober", CrewRole.Gunner) { Skill = 5 });
        state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 3);
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 2);
        state.Jobs.TakeDefence();
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);

        var defence = CareerSorties.SortieOf(order!, state).Defence;

        Assert.Equal(new CareerDefenceSpec(5, 1.7, 1.75, 0.0), defence);
        Assert.Null(CareerSorties.SortieOf(state.Jobs.ActiveContract!, 0).Defence);
        var tunes = CareerTunes.Default;
        Assert.Equal(10f, CareerSorties.BroadsideScatter(0, tunes), 4);
        Assert.Equal(5f, CareerSorties.BroadsideScatter(5, tunes), 4);
        Assert.Equal(1f, CareerSorties.BroadsideScatter(9, tunes), 4);
        Assert.Equal(20f / 1.7f, CareerSorties.BroadsideDelay(20f, 1.7), 4);
        Assert.Equal(20f, CareerSorties.BroadsideDelay(20f, 1.0), 4);
    }

    [Fact]
    public void TheCollectors_FlyASecurityCompanysPlanes_InItsLivery_AndAnAmbushNamesNone()
    {
        var state = Ambushed("hollywood", cash: 10_000);
        state.Jobs.PendingDefenceKind = DefenceKind.Collectors;
        var contract = state.Jobs.TakeDefence()!;

        var sortie = CareerSorties.SortieOf(Order(state), state);

        var firm = Factions.Shipped.Of(sortie.Target);
        Assert.Equal(FactionKind.SecurityCompany, firm?.Kind);
        Assert.Equal(firm!.Livery, sortie.Livery);
        Assert.Equal((int)DefenceKind.Collectors, sortie.Defence?.Kind);
        Assert.Null(contract.TargetFaction);
        Assert.Equal(sortie.Target, CareerSorties.DefenceFaction(DefenceKind.Collectors, state.Voyage.Moored, null, contract.Seed));
        var spec = MissionGenerator.Generate(contract with { TargetFaction = sortie.Target }, Catalogue(), 1, defence: DefenceKind.Collectors)!;
        Assert.All(spec.Enemies, e => Assert.Contains(e.Airframe, Factions.Shipped.AirframesOf(firm.Id)));
        Assert.Null(spec.EnemyZeppelin);
        Assert.Null(CareerSorties.DefenceFaction(DefenceKind.Ambush, state.Voyage.Moored, null, contract.Seed));
    }

    [Fact]
    public void TheHunt_HoldsTheNavyHullOffTheMooring_AndTheLawAceLeadsTheFirstWave_OnTopOfTheRaid()
    {
        var contract = new Contract(0, JobType.Defence, EmployerKind.Militia, 2, 0, 0, 0, 11, "C3");
        var ace = new RolledAce("Sgt. Law", 10, "British", new[] { 7, 7, 7, 7 }, PilotTraits.None, 40_000);
        var raid = MissionGenerator.Generate(contract, Catalogue(), 1)!;

        var hunt = MissionGenerator.Generate(contract, Catalogue(), 1, ace: ace, defence: DefenceKind.Hunt)!;

        Assert.Equal(SiteCatalogue.ClientFallbackNode, hunt.EnemyZeppelin?.Node);
        Assert.Equal(CareerTunes.Default.HuntStandoff, hunt.EnemyZeppelin!.Value.Position.DistanceTo(hunt.Centre), 1);
        Assert.Same(ace, hunt.Ace);
        Assert.True(hunt.Enemies[0] is { Ace: true, Wave: EnemyWave.Initial, Skill: SkillTier.Ace, Airframe: 10 });
        Assert.Equal(raid.Enemies, hunt.Enemies.Skip(1));
        Assert.Equal(raid.Objectives, hunt.Objectives);
        Assert.Equal(raid.Spent + ace.Value + CareerTunes.Default.ZeppelinHullValue, hunt.Spent);
        Assert.Null(raid.EnemyZeppelin);
    }

    [Fact]
    public void TheHunt_IsThePortsLaw_ItsAceMintedOnce_AndALawlessPortAnswersToTheHeatsRegion()
    {
        var state = Ambushed("kapuai", cash: 10_000);
        state.Jobs.PendingDefenceKind = DefenceKind.Hunt;
        state.Jobs.TakeDefence();

        var sortie = CareerSorties.SortieOf(Order(state), state);

        Assert.Equal("Kingdom of Hawaii", sortie.Target);
        Assert.Equal((int)DefenceKind.Hunt, sortie.Defence?.Kind);
        Assert.NotNull(sortie.Ace);
        Assert.Equal("Kingdom of Hawaii", state.Rivals.Ace(sortie.Ace!.Id)?.Gang);
        Assert.Equal(sortie.Ace.Id, CareerSorties.SortieOf(Order(state), state).Ace?.Id);
        var haven = CareerPorts.Of("sky-haven")!;
        Assert.Equal("Kingdom of Hawaii", CareerSorties.DefenceFaction(DefenceKind.Hunt, haven, CareerRegion.Hawaii, 1));
        Assert.Null(CareerSorties.DefenceFaction(DefenceKind.Hunt, haven, null, 1));
    }

    [Fact]
    public void TheHeatHuntOfAHatedNation_FliesItsLawAce_AndADifferentRivalAce_TheLawAceOnNoRivalRoster()
    {
        var state = Ambushed("kapuai", cash: 10_000);
        state.Notoriety.Heat = Heat.Max;
        state.Jobs.PendingDefenceKind = DefenceKind.Hunt;
        state.Jobs.TakeDefence();
        const string nation = "Kingdom of Hawaii";
        var law = state.Rivals.Ace(CareerSorties.SortieOf(Order(state), state).Ace!.Id)!;
        state.Standing.Change(nation, Standing.Min);
        foreach (var other in state.Rivals.All.Where(r => r.Faction != nation))
        {
            other.Grudge = 0;
        }

        var sortie = CareerSorties.SortieOf(Order(state), state);

        Assert.Equal((nation, nation), (sortie.Target, sortie.Rival));
        Assert.Equal(law.Id, sortie.Ace!.Id);
        Assert.NotEqual(law.Id, sortie.RivalAce!.Id);
        Assert.True(law.Law);
        Assert.DoesNotContain(law, state.Rivals.RosterOf(nation));
        Assert.Single(state.Rivals.RosterOf(nation), a => a.Leader);

        // A week on, the rival's staff still leaves the law ace out, and a save keeps it the law's.
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.False(law.Leader);
        Assert.True(CareerStore.Deserialize(CareerStore.Serialize(state))!.Rivals.Ace(law.Id)!.Law);
    }

    // A one-seat flight check of state's taken contract.
    private static SortieOrder Order(CareerState state)
    {
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);
        return order!;
    }

    // A mooring on a world that authors Instant Action's zeppelin elsewhere.
    private static SiteCatalogue Catalogue() => SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), new[]
    {
        new ZeppelinSite(new Vector3(1000f, 130f, -2000f), 0f, "Net", SiteCatalogue.PandoraNode, "M04"),
        new ZeppelinSite(new Vector3(-3000f, 500f, 4000f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
    });

    // A gang moored at portId whose trip there was ambushed.
    private static CareerState Ambushed(string portId, int cash)
    {
        var state = Gang(cash);
        Assert.True(state.Voyage.MoorAt(portId));
        state.Jobs.PendingDefence = CareerPorts.Of(portId);
        return state;
    }

    private static CareerState Gang(int cash = 6000)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Defence Gang", 0xDEF, new[] { warhawk }, new CareerTunes { StartingCash = cash });
    }

    private static MissionSpec Mission(ReserveTrigger trigger, params MissionObjective[] objectives) => new()
    {
        Job = JobType.Defence,
        Threat = 1,
        Seed = 1,
        Centre = Vector3.Zero,
        PlayerStart = Vector3.Zero,
        PlayerHeadingDeg = 0f,
        WingmanSeats = 0,
        Enemies = Array.Empty<EnemyFlight>(),
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = objectives,
        ReserveTrigger = trigger,
        ReserveDelaySeconds = 120,
        Budget = 0,
        Spent = 0,
    };
}
