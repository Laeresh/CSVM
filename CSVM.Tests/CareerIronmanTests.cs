using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>Ironman and second chances (PLAN-career-legends-coop A2). A quit or a crash settles the saved launch as a
/// failure and the captain's death ends the career. Without second chances the restart is refused.</summary>
public class CareerIronmanTests
{
    private const ulong Seed = 0x1A0_3A4;
    private static readonly AmmoLine Ap = new(2, AmmoKind.ArmourPiercing);

    [Fact]
    public void Ironman_ForcesSecondChancesOff_HoweverTheOptionsAreBuilt()
    {
        Assert.False(new CareerOptions(SecondChances: true, Ironman: true).SecondChances);
        Assert.False((CareerOptions.Default with { Ironman = true }).SecondChances);
        Assert.False((new CareerOptions(Ironman: true) with { SecondChances = true }).SecondChances);
        Assert.Equal(new CareerOptions(SecondChances: true, Ironman: true), new CareerOptions(SecondChances: false, Ironman: true));
        Assert.True(CareerOptions.Default.SecondChances);
        Assert.False(new CareerOptions(SecondChances: false).Ironman);
    }

    [Fact]
    public void ASavedLaunch_LoadsAsAFailedSortie_AtItsLaunchDamage_WithItsLoadsSpent()
    {
        var (state, order) = Launched(new CareerOptions(Ironman: true));
        Assert.True(state.Jobs.MarkLaunch(order));
        var damage = state.Planes[0].ZoneDamage(ArmourZone.Nose);
        int cash = state.Ledger.Cash;
        int rounds = state.Hold.RoundsOf(Ap);
        int day = state.Day;
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        store.Save(state);

        // The process died in flight: the next open finds the launch and settles it.
        var feature = new CareerFeature(() => store);
        Assert.True(feature.Open(state.Name));
        var settled = feature.Current!;
        Assert.Null(settled.Jobs.ActiveContract);
        Assert.Null(settled.Jobs.Launch);
        Assert.Equal(rounds - 50, settled.Hold.RoundsOf(Ap));
        Assert.Equal(damage, settled.Planes[0].ZoneDamage(ArmourZone.Nose));
        Assert.DoesNotContain(settled.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee);
        Assert.True(settled.Ledger.Cash <= cash);
        Assert.True(settled.Hands.Captain.IsFit);
        Assert.Equal(day + settled.Tunes.Contracts.SortieDays, settled.Day);

        // Saved settled, so a second open changes nothing.
        Assert.Null(store.Load(state.Name)!.Jobs.Launch);
        Assert.Equal(rounds - 50, store.Load(state.Name)!.Hold.RoundsOf(Ap));
    }

    [Fact]
    public void AnIronmanQuit_IsTheSavedFailure_AndAnyOtherEndingStands()
    {
        var (state, order) = Launched(new CareerOptions(Ironman: true));
        var flown = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Kills = 2 } } };
        var quit = new SortieEnding(true, Array.Empty<MissionObjective>(), false, Quit: true, 30f, flown);
        Assert.Same(quit, state.Jobs.Counted(quit));

        state.Jobs.MarkLaunch(order);
        var counted = state.Jobs.Counted(quit);
        Assert.False(counted.PrimaryMet);
        Assert.False(counted.Result.PrimaryMet);
        Assert.Equal(0, counted.Result.Planes.Single().Kills);
        Assert.Equal(50, counted.Result.Planes.Single().RoundsFired[Ap]);
        var won = quit with { Quit = false };
        Assert.Same(won, state.Jobs.Counted(won));
    }

    [Fact]
    public void TheLaunch_IsSavedOnlyUnderIronman_AndADroppedOneSettlesNothing()
    {
        var (plain, order) = Launched(CareerOptions.Default);
        Assert.False(plain.Jobs.MarkLaunch(order));
        Assert.Null(plain.Jobs.Launch);

        var (iron, ironOrder) = Launched(new CareerOptions(Ironman: true));
        iron.Jobs.MarkLaunch(ironOrder);
        iron.Jobs.DropLaunch();
        Assert.Null(iron.Jobs.SettleLaunch());
        Assert.NotNull(iron.Jobs.ActiveContract);
    }

    [Fact]
    public void TheLaunchAndTheCaptainsDeath_RoundTripTheStore_AndAnOlderSaveHasNeither()
    {
        var (state, order) = Launched(new CareerOptions(Ironman: true));
        state.Jobs.MarkLaunch(order);
        state.CaptainKilled = true;
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        var seat = loaded.Jobs.Launch!.Single();
        Assert.Equal((0, state.Hands.Captain.Id, 50), (seat.Plane, seat.Pilot, seat.RoundsFired[Ap]));
        Assert.True(loaded.CaptainKilled);

        var json = JsonNode.Parse(text)!.AsObject();
        json.Remove("launch");
        json.Remove("captainKilled");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Null(older.Jobs.Launch);
        Assert.False(older.CaptainKilled);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void ACaptainKilled_EndsTheCareer_OnlyUnderIronmanWithPilotDeath(bool ironman, bool pilotDeath, bool ends)
    {
        var (state, _) = Launched(new CareerOptions(PilotDeath: pilotDeath, Ironman: ironman));
        var captain = state.Hands.Captain;
        var outcome = state.CompleteSortie(new SortieResult
        {
            PrimaryMet = false,
            Planes = { new PlaneReport { Plane = 0, Pilot = captain.Id, Crashed = true, Injury = InjuryOutcome.Killed } },
        });

        Assert.Equal(ends, state.Finished);
        Assert.Equal(ends, state.CaptainKilled);
        Assert.Equal(ends ? InjuryOutcome.Killed : InjuryOutcome.BadlyHurt, outcome.Injuries.Single().Outcome);
        Assert.Same(captain, state.Hands.Captain);
        Assert.Equal(ends, Hands.InjuryOf(0.0, false, true, captain: true, state.Tunes) == InjuryOutcome.Killed);
    }

    [Fact]
    public void Ironman_RidesTheSortie_IntoTheFlightsTunes_AndTakesTheRestartAway()
    {
        var (state, order) = Launched(new CareerOptions(Ironman: true));
        var sortie = CareerSorties.SortieOf(order, state);
        Assert.True(sortie.Ironman);
        Assert.False(sortie.SecondChances);
        var menu = SessionSpec.Parse(Array.Empty<string>());
        Assert.True(CareerDirector.TunesOf(menu.WithCareerSortie(sortie).World).Crew.CaptainMortal);
        Assert.False(CareerDirector.TunesOf(menu.WithCareerSortie(sortie with { PilotDeath = false }).World).Crew.CaptainMortal);
        Assert.False(CareerDirector.TunesOf(menu.WithCareerSortie(sortie with { Ironman = false }).World).Crew.CaptainMortal);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void TheRestartSnapshot_IsRefusedUnderIronman_AndWithSecondChancesOff(bool ironman, bool secondChances, bool offered)
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var feature = new CareerFeature(() => store, newSeed: () => 7);
        Assert.True(feature.Start("Restart Gang", new CareerOptions(SecondChances: secondChances, Ironman: ironman)));
        Assert.Equal(offered, feature.RestartSnapshot() != null);
        Assert.NotNull(feature.Snapshot());
    }

    [Fact]
    public void FlyAgain_PutsTheCareerBackAsItsLaunchSnapshot_EvenAfterTheCollectorsEndedIt()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var feature = new CareerFeature(() => store, newSeed: () => 7);
        Assert.True(feature.Start("Second Gang"));
        var state = feature.Current!;
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, DefenceKind.Collectors);
        var defence = state.Jobs.TakeDefence()!;
        feature.Save();
        string launch = feature.RestartSnapshot()!;

        var sunk = new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, ZoneDamage = new[] { 3, 2, 0, 1 } } } };
        Assert.NotNull(feature.CompleteSortie(defence, sunk));
        Assert.True(feature.Current!.Finished);

        feature.Restore(launch);
        Assert.Equal(launch, CareerStore.Serialize(feature.Current!));
        Assert.False(feature.Current!.Finished);
        Assert.Equal(defence.Id, feature.Current!.Jobs.ActiveContract!.Id);
        Assert.False(store.Load("Second Gang")!.Finished);
    }

    // An accepted offer and its order: the captain's Warhawk flies armour-piercing on its one single gun, a 50-round load.
    private static (CareerState State, SortieOrder Order) Launched(CareerOptions options)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var state = CareerState.New("Iron Gang", Seed, new[] { warhawk }, options: options);
        state.Hold.AddRounds(Ap, 120);
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        var pick = SeatPick.Slug(0) with { Guns = new[] { AmmoKind.ArmourPiercing, AmmoKind.Slug, AmmoKind.Slug, AmmoKind.Slug } };
        var order = SortieOrder.Create(state, new[] { pick }, _ => 100, out string? refusal);
        Assert.True(order != null, refusal);
        return (state, order!);
    }
}
