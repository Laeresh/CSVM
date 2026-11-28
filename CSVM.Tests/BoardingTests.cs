using System.Linq;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 B13's surrender and boarding rule. A prize strikes its colours on its engines or
/// its escort. A level plane inside the cone under a surrendered hull boards it.</summary>
public class BoardingTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;
    private static readonly Vector3 Hull = new(1000f, 500f, -2000f);

    // Halfway down the cone's axis, a little off it.
    private static Vector3 Inside => Hull + new Vector3(5f, -Tunes.BoardingConeLength / 2f, 5f);

    [Fact]
    public void APrize_Surrenders_OnItsEngines_OrItsWholeEscortDown()
    {
        Assert.True(Boarding.Surrenders(enginesDead: true, escorts: 3, escortsDown: 0));
        Assert.True(Boarding.Surrenders(enginesDead: false, escorts: 3, escortsDown: 3));
        Assert.False(Boarding.Surrenders(enginesDead: false, escorts: 3, escortsDown: 2));
        Assert.False(Boarding.Surrenders(enginesDead: false, escorts: 0, escortsDown: 0));
    }

    [Fact]
    public void ALevelPlane_InsideTheCone_BoardsASurrenderedPrize()
    {
        Assert.True(Boarding.Boards(true, Hull, Inside, Basis.Identity, Tunes));
    }

    [Fact]
    public void APrize_ThatHasNotSurrendered_RefusesTheBoarding()
    {
        Assert.False(Boarding.Boards(false, Hull, Inside, Basis.Identity, Tunes));
    }

    [Fact]
    public void ABankOverFortyFiveDegrees_RefusesTheBoarding()
    {
        Assert.True(Boarding.Boards(true, Hull, Inside, new Basis(Vector3.Back, Mathf.DegToRad(44f)), Tunes));
        Assert.False(Boarding.Boards(true, Hull, Inside, new Basis(Vector3.Back, Mathf.DegToRad(46f)), Tunes));
    }

    [Fact]
    public void TheCone_HangsUnderTheHull_AndWidensDownward()
    {
        float length = Tunes.BoardingConeLength;
        float radius = Tunes.BoardingConeRadius;
        Assert.False(Boarding.InCone(Hull, Hull + new Vector3(0f, 10f, 0f), Tunes));
        Assert.False(Boarding.InCone(Hull, Hull + new Vector3(0f, -length - 1f, 0f), Tunes));
        Assert.True(Boarding.InCone(Hull, Hull + new Vector3(radius - 1f, -length, 0f), Tunes));
        Assert.False(Boarding.InCone(Hull, Hull + new Vector3(radius / 2f + 1f, -length / 2f, 0f), Tunes));
        Assert.True(Boarding.InCone(Hull, Hull + new Vector3(0f, 0f, radius / 2f - 1f) + new Vector3(0f, -length / 2f, 0f), Tunes));
    }

    [Fact]
    public void ACapturedZeppelin_CarriesItsCrates_OfOneKind_PureInTheContractSeed()
    {
        var cargo = Boarding.ZeppelinCargo(32, Tunes);
        Assert.Single(cargo);
        Assert.Equal(Tunes.PrizeZeppelinCrates, cargo.Values.Single());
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
            Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "multiplayer1zep", Tunes.PrizeZeppelinCaptives) },
            Crates = Boarding.ZeppelinCargo(contract.Seed, Tunes),
        };
        var outcome = state.CompleteSortie(result);
        Assert.Equal("multiplayer1zep", Assert.Single(state.Spoils.ZeppelinPrizes).Node);
        Assert.Equal(Tunes.PrizeZeppelinCrates, state.Spoils.CrateCount);
        Assert.Equal(Tunes.PrizeZeppelinCaptives, outcome.Captives!.Held.Count + outcome.Captives.Released.Count);
        Assert.Equal(CaptiveRank.Pilot, outcome.Captives.Held[0].Rank);
    }
}
