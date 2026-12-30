using System.Linq;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 B13's surrender and boarding rule. A prize strikes its colours on its engines, or on its
/// escort once half its engines are dead (#433). A plane on C4's crane docking approach under a surrendered
/// hull's dock, caught up from astern, boards it (#431).</summary>
public class BoardingTests
{
    // Inside the row's 50 to 220 mph band.
    private const float Speed = 60f;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    // A dock on a hull heading 30 degrees off -Z, its approach hung in its frame.
    private static readonly Transform3D Dock = new(new Basis(Vector3.Up, Mathf.DegToRad(30f)), new Vector3(1000f, 500f, -2000f));

    // 20 m astern of the dock and 8 m under it, at 60 m/s: inside the half cone and its band.
    private static Vector3 Astern => Dock * new Vector3(0f, -8f, 20f);

    [Fact]
    public void APrize_Surrenders_OnItsEngines_OrItsWholeEscortDown_WithHalfItsEngines()
    {
        Assert.True(Boarding.Surrenders(enginesDead: true, enginesDown: 14, engines: 14, escorts: 3, escortsDown: 0, Tunes));
        Assert.True(Boarding.Surrenders(enginesDead: false, enginesDown: 7, engines: 14, escorts: 3, escortsDown: 3, Tunes));
        Assert.False(Boarding.Surrenders(enginesDead: false, enginesDown: 6, engines: 14, escorts: 3, escortsDown: 3, Tunes));
        Assert.False(Boarding.Surrenders(enginesDead: false, enginesDown: 14, engines: 14, escorts: 3, escortsDown: 2, Tunes));
        Assert.False(Boarding.Surrenders(enginesDead: false, enginesDown: 7, engines: 14, escorts: 0, escortsDown: 0, Tunes));
    }

    [Fact]
    public void APlane_CatchingTheHullUpFromAstern_BoardsASurrenderedPrize()
    {
        Assert.True(Boarding.Boards(true, Dock, Astern, Dock.Basis, Speed));
    }

    [Fact]
    public void APrize_ThatHasNotSurrendered_RefusesTheBoarding()
    {
        Assert.False(Boarding.Boards(false, Dock, Astern, Dock.Basis, Speed));
    }

    // #431: the original's angle[60] is the plane's whole attitude against the dock's, so a head-on pass never boards.
    [Fact]
    public void APlane_ComingHeadOn_OrBankedPastSixtyDegrees_RefusesTheBoarding()
    {
        var headOn = Dock.Basis * new Basis(Vector3.Up, Mathf.Pi);
        Assert.False(Boarding.Boards(true, Dock, Astern, headOn, Speed));
        Assert.True(Boarding.Boards(true, Dock, Astern, Dock.Basis * new Basis(Vector3.Back, Mathf.DegToRad(59f)), Speed));
        Assert.False(Boarding.Boards(true, Dock, Astern, Dock.Basis * new Basis(Vector3.Back, Mathf.DegToRad(61f)), Speed));
    }

    [Fact]
    public void TheApproach_KeepsTheRowsSpeedBand()
    {
        Assert.False(Boarding.Boards(true, Dock, Astern, Dock.Basis, 20f));
        Assert.True(Boarding.Boards(true, Dock, Astern, Dock.Basis, 98f));
        Assert.False(Boarding.Boards(true, Dock, Astern, Dock.Basis, 99f));
    }

    // The band's top shows only as a refusal: on the approach over it is too fast, under it or off the approach is not.
    [Fact]
    public void APlane_OnTheApproachOverTheBandsTop_IsTooFast()
    {
        Assert.True(Boarding.TooFast(Dock, Astern, Dock.Basis, 99f));
        Assert.False(Boarding.TooFast(Dock, Astern, Dock.Basis, 98f));
        Assert.False(Boarding.TooFast(Dock, Dock * new Vector3(0f, 8f, 20f), Dock.Basis, 99f));
    }

    // The half cone: under the dock only, its mouth 64 m astern, closing to nothing 32 m ahead.
    [Fact]
    public void TheApproach_IsTheLowerHalfOfACone_OpeningAstern()
    {
        bool In(float x, float y, float z) => Boarding.InApproach(Dock, Dock * new Vector3(x, y, z), Dock.Basis, Speed);
        Assert.False(In(0f, 8f, 20f));
        Assert.True(In(0f, -30f, 63f));
        Assert.False(In(0f, -8f, 66f));
        Assert.True(In(0f, -1f, -28f));
        Assert.False(In(0f, -1f, -33f));
        Assert.False(In(25f, -8f, 0f));
    }

    // A landing deck takes the crane's place: the same cone and bands, its upper half, so the plane comes down from astern.
    [Fact]
    public void ADeckedHull_IsBoardedOnTheUpperHalfOfTheSameCone()
    {
        Assert.Same(Boarding.DeckApproach, Boarding.For(deck: true));
        Assert.Same(Boarding.Approach, Boarding.For(deck: false));
        bool Deck(float x, float y, float z) => Boarding.InApproach(Dock, Dock * new Vector3(x, y, z), Dock.Basis, Speed, Boarding.DeckApproach);
        Assert.True(Deck(0f, 8f, 20f));
        Assert.True(Deck(0f, 30f, 63f));
        Assert.False(Deck(0f, -8f, 20f));
        Assert.False(Deck(0f, 8f, 66f));
        Assert.False(Deck(25f, 8f, 0f));
        Assert.False(Boarding.InApproach(Dock, Dock * new Vector3(0f, 8f, 20f), Dock.Basis, Speed));
    }

    // The raid is won as at a crane: only a struck prize, within the row's angle and speed band.
    [Fact]
    public void ADeckBoarding_KeepsTheSurrenderAngleAndSpeedRules()
    {
        var over = Dock * new Vector3(0f, 8f, 20f);
        Assert.True(Boarding.Boards(true, Dock, over, Dock.Basis, Speed, Boarding.DeckApproach));
        Assert.False(Boarding.Boards(false, Dock, over, Dock.Basis, Speed, Boarding.DeckApproach));
        Assert.False(Boarding.Boards(true, Dock, over, Dock.Basis * new Basis(Vector3.Up, Mathf.Pi), Speed, Boarding.DeckApproach));
        Assert.False(Boarding.Boards(true, Dock, over, Dock.Basis, 20f, Boarding.DeckApproach));
        Assert.True(Boarding.TooFast(Dock, over, Dock.Basis, 99f, Boarding.DeckApproach));
    }

    // The plane stands on the deck over its mark, level, its nose along the hull's.
    [Fact]
    public void ATouchdown_StandsOverTheDeckpoint_NoseAlongTheHull()
    {
        var down = Boarding.Touchdown(Dock);
        var over = Dock.AffineInverse() * down.Origin;
        Assert.True(Mathf.Abs(over.X) < 1e-3f && Mathf.Abs(over.Z) < 1e-3f && over.Y > 0.5f && over.Y < 3f, $"{over}");
        Assert.True(CSVM.Mech3.Anim.LandingApproaches.AngleBetween(Dock.Basis, down.Basis) < 1e-3f);
    }

    [Fact]
    public void ACapturedZeppelin_CarriesItsCrates_OfOneKind_PureInTheContractSeed()
    {
        var cargo = Boarding.ZeppelinCargo(32, Tunes);
        Assert.Single(cargo);
        Assert.Equal(Tunes.Sortie.PrizeZeppelinCrates, cargo.Values.Single());
        Assert.Equal(cargo, Boarding.ZeppelinCargo(32, Tunes));
        Assert.True(Enumerable.Range(0, 200).Select(s => Boarding.ZeppelinCargo((ulong)s, Tunes).Keys.Single()).Distinct().Count() > 1);
    }

    [Fact]
    public void ABoardedZeppelin_GoesToTheCareer_AsAPrize_WithItsCaptives()
    {
        var state = CareerState.New("Prize Gang", 7, new[] { new Flight.Hangar.CustomPlaneDef { Name = "Prize Plane", Airframe = 5, Engine = 1 } }, Tunes);
        var contract = state.Voyage.Board.Offers[0];
        state.Jobs.Accept(contract.Id);
        var result = new SortieResult
        {
            PrimaryMet = true,
            Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "multiplayer1zep", Tunes.Sortie.PrizeZeppelinCaptives) },
            Crates = Boarding.ZeppelinCargo(contract.Seed, Tunes),
        };
        var outcome = state.CompleteSortie(result);
        Assert.Equal("multiplayer1zep", Assert.Single(state.Spoils.ZeppelinPrizes).Node);
        Assert.Equal(Tunes.Sortie.PrizeZeppelinCrates, state.Spoils.CrateCount);
        Assert.Equal(Tunes.Sortie.PrizeZeppelinCaptives, outcome.Captives!.Held.Count + outcome.Captives.Released.Count);
        Assert.Equal(CaptiveRank.Pilot, outcome.Captives.Held[0].Rank);
    }
}
