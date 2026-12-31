using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>B16, engine-free: each event sortie's contract, who flies against the gang and in which plane, and the flight
/// check's refusals. Then the generator's rebels and camera plane, and the debrief of a duel, a mutiny and a camera plane.</summary>
public class CareerEventSortieTests
{
    private const ulong Seed = 0xB16;

    [Theory]
    [InlineData(EventSortieKind.MerchantDefence, JobType.ClientDefence)]
    [InlineData(EventSortieKind.MerchantRaid, JobType.CargoRaid)]
    [InlineData(EventSortieKind.Hunters, JobType.Defence)]
    public void AnEventSortie_IsItsJobAtTheMooredPortsThreatFloor(EventSortieKind kind, JobType job)
    {
        var state = Gang();
        state.Jobs.PendingEventSortie = kind;

        var contract = state.Jobs.TakeEventSortie();

        Assert.NotNull(contract);
        Assert.Same(contract, state.Jobs.ActiveContract);
        Assert.Equal((job, kind, state.Tunes.ThreatFloorOf(state.Voyage.Moored.Region), state.Voyage.Moored.World), (contract!.Job, contract.Event, contract.Threat, contract.Chapter));
        Assert.Same(contract, state.Jobs.TakeEventSortie());
        switch (kind)
        {
            case EventSortieKind.MerchantDefence:
                Assert.Equal((state.Voyage.Moored.Nation, (string?)null), (contract.EmployerFaction, contract.TargetFaction));
                Assert.Equal(state.Tunes.Contracts.FeeBand(contract.Threat).Min, contract.Fee);
                break;
            case EventSortieKind.MerchantRaid:
                Assert.Equal(((string?)null, state.Voyage.Moored.Nation, 0), (contract.EmployerFaction, contract.TargetFaction, contract.Fee));
                break;
            default:
                Assert.Equal(FactionKind.SecurityCompany, Factions.Shipped.Of(contract.TargetFaction)?.Kind);
                break;
        }
    }

    [Fact]
    public void TheCameraPlane_FliesNoContractOfItsOwn_AndRidesTheNextOneTaken()
    {
        var state = Gang();
        state.Jobs.PendingEventSortie = EventSortieKind.CameraPlane;
        Assert.Null(state.Jobs.EventSortieContract);
        Assert.Null(state.Jobs.TakeEventSortie());

        var taken = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        Assert.Equal(EventSortieKind.CameraPlane, taken?.Event);
        Assert.Null(state.Jobs.PendingEventSortie);
    }

    [Fact]
    public void TheCameraPlane_SkipsAUniqueAndAnAirRace_AndWaitsForTheNextOrdinaryContract()
    {
        var state = Gang();
        state.Jobs.PendingEventSortie = EventSortieKind.CameraPlane;
        var offer = state.Voyage.Board.Offers[0];
        state.Voyage.Board.Post(offer with { Id = 9001, Preset = 1 });
        state.Voyage.Board.Post(offer with { Id = 9002, Job = JobType.AirRace });

        foreach (int id in new[] { 9001, 9002 })
        {
            Assert.Null(state.Jobs.Accept(id)?.Event);
            Assert.Equal(EventSortieKind.CameraPlane, state.Jobs.PendingEventSortie);
            state.Jobs.AbandonContract();
        }

        Assert.Equal(EventSortieKind.CameraPlane, state.Jobs.Accept(offer.Id)?.Event);
    }

    [Fact]
    public void AnEventSortie_WaitsBehindAnEventABaseDefenceOrAnotherContract()
    {
        var state = Gang();
        state.Jobs.PendingEventSortie = EventSortieKind.Hunters;
        state.Jobs.PendingEvent = new PendingEvent("camera-plane", 0);
        Assert.Null(state.Jobs.TakeEventSortie());
        state.Jobs.PendingEvent = null;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        Assert.Null(state.Jobs.TakeEventSortie());
        state.Jobs.AbandonContract();

        Assert.NotNull(state.Jobs.TakeEventSortie());
    }

    [Fact]
    public void TheCardDebtsDuel_FliesTheQuarrellingPilotInTheirOwnPlane_AndTheCaptainKeepsAnother()
    {
        var state = Gang();
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        state.Jobs.PendingEvent = new PendingEvent("card-debt", 0, pilot.Id);
        Assert.Equal("Let them settle it in the air", state.Jobs.AnswerEvent(2)!.Text);
        Assert.Equal(EventSortieKind.PilotDuel, state.Jobs.PendingEventSortie);
        Assert.Equal(new[] { pilot.Id }, state.Jobs.EventSortieCrew);

        var duel = state.Jobs.TakeEventSortie()!;

        Assert.Equal((JobType.Duel, EventSortieKind.PilotDuel), (duel.Job, duel.Event));
        var (member, plane) = Assert.Single(state.Jobs.EventRebels);
        Assert.Same(pilot, member);
        Assert.Equal(state.Planes.Count - 1, plane);
        Assert.DoesNotContain(plane, SortieOrder.DefaultPlanes(state, SortieOrder.MaxSeats));
        Assert.Equal("Plane 2 flies against the gang", Refusal(state, new SeatPick(plane, Array.Empty<AmmoKind>(), Array.Empty<string?>())));
        Assert.Null(Refusal(state, SeatPick.Slug(0)));
        Assert.Equal(pilot.Name + " flies against the gang", Refusal(state, SeatPick.Slug(0), SeatPick.Slug(1) with { Pilot = pilot.Id }));
    }

    [Fact]
    public void TheMutiny_FliesTheAngryMembers_NeverTheCaptainsLastPlane()
    {
        var state = Gang(planes: 4);
        var pilots = state.Hands.Crew.Where(c => c.IsPilot).ToList();
        foreach (var member in state.Hands.Crew.Skip(1))
        {
            member.Morale = 5;
        }

        Assert.True(state.Hands.MutinyBrewing);
        state.Jobs.PendingEvent = new PendingEvent("mutiny", 0);
        state.Jobs.AnswerEvent(2);
        Assert.Equal(pilots.Take(2).Select(m => m.Id), state.Jobs.EventSortieCrew);

        var mutiny = state.Jobs.TakeEventSortie()!;

        Assert.Equal((JobType.Patrol, EventSortieKind.Mutiny), (mutiny.Job, mutiny.Event));
        Assert.Equal(new[] { (pilots[0], 3), (pilots[1], 2) }, state.Jobs.EventRebels);
        Assert.Equal(new[] { 0, 1 }, SortieOrder.DefaultPlanes(state, SortieOrder.MaxSeats));
        Assert.Equal(new int?[] { pilots[2].Id }, SortieOrder.DefaultPilots(state, new[] { 1 }));
    }

    [Fact]
    public void ADuelOrMutinyWithNobodyLeftToFly_IsDropped()
    {
        var state = Gang();
        state.Jobs.PendingEventSortie = EventSortieKind.Mutiny;
        state.Jobs.EventSortieCrew = new[] { 99 };

        Assert.Null(state.Jobs.TakeEventSortie());
        Assert.Null(state.Jobs.PendingEventSortie);
        Assert.Empty(state.Jobs.EventSortieCrew);
    }

    [Theory]
    [InlineData(true, false, AceFate.Killed)]
    [InlineData(true, true, AceFate.Captured)]
    [InlineData(false, false, AceFate.Escaped)]
    public void AMutinysDeserter_DownedIsAWreckDeadOrJailed_StillUpGetsAwayWithThePlane(bool downed, bool bailed, AceFate fate)
    {
        var state = Gang();
        var deserter = state.Hands.Crew.First(c => c.IsPilot);
        state.Jobs.PendingEventSortie = EventSortieKind.Mutiny;
        state.Jobs.EventSortieCrew = new[] { deserter.Id };
        var (_, plane) = Assert.Single(RebelsAfterTaking(state));
        var stolen = state.Planes[plane];
        int planes = state.Planes.Count;

        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = downed,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id } },
            Rebels = { new RebelReport(deserter.Id, plane, downed, bailed) },
        });

        Assert.Equal(new TraitorOutcome(deserter, fate), Assert.Single(outcome.Deserters));
        Assert.DoesNotContain(deserter, state.Hands.Crew);
        Assert.Equal(downed, state.Planes.Contains(stolen));
        Assert.Equal(downed ? planes : planes - 1, state.Planes.Count);
        Assert.Equal(downed, outcome.Wrecked.Contains(plane) && !stolen.CanFly);
        Assert.Equal(bailed, state.Spoils.Captives.Any(c => c.AceName == deserter.Name));
        Assert.Empty(state.Spoils.Salvage);
        Assert.Equal((0, 0), (state.Notoriety.Heat, state.Notoriety.Fame));
        Assert.Null(state.Jobs.PendingEventSortie);
        Assert.Empty(state.Jobs.EventSortieCrew);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APilotDuel_MovesTheOpponentsMorale_AndADownedOpponentsPlaneComesHomeAWreck(bool won)
    {
        var state = Gang();
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        int morale = pilot.Morale;
        state.Jobs.PendingEventSortie = EventSortieKind.PilotDuel;
        state.Jobs.EventSortieCrew = new[] { pilot.Id };
        var (_, plane) = Assert.Single(RebelsAfterTaking(state));

        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = won,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id } },
            Rebels = { new RebelReport(pilot.Id, plane, won, false) },
        });

        Assert.Contains(pilot, state.Hands.Crew);
        Assert.Empty(outcome.Deserters);
        Assert.Equal(won, !state.Planes[plane].CanFly);
        Assert.Equal(morale + (won ? state.Tunes.Contracts.DuelBeatenMorale : state.Tunes.Contracts.DuelWonMorale) + (won ? state.Tunes.Crew.MoraleWin : -state.Tunes.Crew.MoraleFailed), pilot.Morale);
        Assert.Equal(won ? MoraleCause.DuelLost : MoraleCause.DuelWon, pilot.MoraleCause);
        Assert.Equal((0, 0, 0), (outcome.Fee, state.Notoriety.Heat, state.Notoriety.Fame));
        Assert.Null(state.Jobs.PendingEventSortie);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void TheStudio_PaysForItsCameraPlane_OnlyBroughtThroughAMetPrimary(bool won, bool filmed)
    {
        var state = Gang();
        state.Jobs.PendingEventSortie = EventSortieKind.CameraPlane;
        // An air race pays no fee for the studio to share.
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers.First(o => o.Job != JobType.AirRace).Id)!;
        int pay = (int)Math.Round(contract.Fee * state.Tunes.CameraPlaneFeeShare, MidpointRounding.AwayFromZero);

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = won, CameraFilmed = filmed && won });

        Assert.Equal(won && filmed ? pay : 0, outcome.StudioPay);
        Assert.Equal(won && filmed, state.Ledger.Entries.Any(e => e.Note == "the studio's camera plane"));
    }

    [Fact]
    public void AnEventSortie_SurvivesASaveAndLoad_WithoutFactionsRolledOnIt()
    {
        var state = Gang();
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        state.Jobs.PendingEventSortie = EventSortieKind.PilotDuel;
        state.Jobs.EventSortieCrew = new[] { pilot.Id };
        state.Jobs.TakeEventSortie();
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(state.Jobs.ActiveContract, loaded.Jobs.ActiveContract);
        Assert.Equal((EventSortieKind.PilotDuel, (string?)null, (string?)null), (loaded.Jobs.ActiveContract!.Event!.Value, loaded.Jobs.ActiveContract.EmployerFaction, loaded.Jobs.ActiveContract.TargetFaction));
        Assert.Equal(new[] { pilot.Id }, loaded.Jobs.EventSortieCrew);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        var older = JsonNode.Parse(text)!.AsObject();
        older.Remove("eventSortieCrew");
        Assert.Empty(CareerStore.Deserialize(older.ToJsonString())!.Jobs.EventSortieCrew);
    }

    [Fact]
    public void TheGenerator_PlacesTheRebelsAsADuel_OneForAPilotDuelAndTheTunesDesertersForAMutiny()
    {
        var duel = MissionGenerator.Generate(Event(EventSortieKind.PilotDuel, JobType.Duel), Catalogue(), 3)!;
        var mutiny = MissionGenerator.Generate(Event(EventSortieKind.Mutiny, JobType.Patrol), Catalogue(), 3)!;

        Assert.Equal((EventSortieKind.PilotDuel, 0, 0), (duel.Event!.Value, duel.WingmanSeats, duel.Budget));
        Assert.Equal(new[] { 0 }, duel.Enemies.Select(e => e.Rebel));
        Assert.Equal((EventSortieKind.Mutiny, 3), (mutiny.Event!.Value, mutiny.WingmanSeats));
        Assert.Equal(Enumerable.Range(0, CareerTunes.Default.Contracts.MutinyDeserters), mutiny.Enemies.Select(e => e.Rebel));
        Assert.All(new[] { duel, mutiny }, spec =>
        {
            Assert.Equal(new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Initial), Assert.Single(spec.Objectives));
            Assert.All(spec.Enemies, e => Assert.Equal(EnemyWave.Initial, e.Wave));
            Assert.Null(spec.Ace);
            Assert.InRange(spec.PlayerStart.DistanceTo(spec.Enemies[0].Position), CareerTunes.Default.Contracts.DuelDistance - 1f, CareerTunes.Default.Contracts.DuelDistance + 1f);
        });
        Assert.Equal(200f, mutiny.Enemies[0].Position.DistanceTo(mutiny.Enemies[1].Position), 1f);
    }

    [Fact]
    public void AMutiny_CarriesNoAmbushBonusOrThirdParty_AndTheCameraPlaneFliesOnTheGangsTeam()
    {
        var mutiny = Event(EventSortieKind.Mutiny, JobType.Patrol);
        var tunes = new CareerTunes { Contracts = new() { ContractAmbushChance = 1, BonusChance = 1 } };
        var modifiers = ContractModifiers.Roll(mutiny, CareerWeather.None, tunes);
        Assert.False(modifiers.Ambush);
        Assert.Empty(modifiers.Bonuses);
        var spec = MissionGenerator.Generate(mutiny, Catalogue(), 1)!;
        Assert.Same(spec, MissionGenerator.WithThirdParties(spec, mutiny, heat: Heat.Max));

        var patrol = MissionGenerator.Generate(Event(EventSortieKind.CameraPlane, JobType.Patrol), Catalogue(), 1)!;
        var filmed = MissionGenerator.WithCameraPlane(patrol);
        var camera = Assert.Single(filmed.ThirdParties);
        Assert.Equal((true, AimAssist.PlayerTeam, CareerTunes.Default.Contracts.CameraPlaneAirframe, 0f), (camera.Camera, camera.Team, camera.Airframe, camera.Arrives));
        Assert.Equal(patrol.Enemies, filmed.Enemies);
        Assert.Contains(CareerBriefing.Lines(patrol), l => l.Contains("camera plane", StringComparison.Ordinal));
        Assert.Contains(CareerBriefing.Lines(spec), l => l.StartsWith("The deserters are making off with 2", StringComparison.Ordinal));
    }

    private static List<(CrewMember Member, int Plane)> RebelsAfterTaking(CareerState state)
    {
        Assert.NotNull(state.Jobs.TakeEventSortie());
        return state.Jobs.EventRebels.ToList();
    }

    private static string? Refusal(CareerState state, params SeatPick[] seats)
    {
        SortieOrder.Create(state, seats, _ => 0, out string? refusal);
        return refusal;
    }

    private static Contract Event(EventSortieKind kind, JobType job) => new(0, job, EmployerKind.Militia, 3, 1000, 0, 0, 7, "C3", Event: kind);

    // Three fixed nets on a 500 m grid at 400 m altitude, MissionGeneratorTests' catalogue.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<AiNet>();
        for (int n = 0; n < 3; n++)
        {
            nets.Add(new AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0])).ToList(),
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        return SiteCatalogue.Build(nets, new SpawnPoint[0], new ZeppelinSite[0]);
    }

    // Planes able to fly, each with two guns, events and the collectors quiet. No member has a trait, so no Loyal hand moves a morale.
    private static CareerState Gang(int planes = 3)
    {
        var state = CareerState.New("Event Sortie Gang", Seed, Enumerable.Range(0, planes).Select(i =>
        {
            var def = new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern };
            def.Guns[0] = new GunChoice(1, false);
            def.Guns[1] = new GunChoice(1, false);
            return def;
        }).ToArray(), CareerTunes.Quiet);
        foreach (var member in state.Hands.Crew)
        {
            member.Traits = PilotTraits.None;
        }

        return state;
    }
}
