using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The brig: a prize's captives fill it pilots first up to its cap, the rest released.
/// Each is ransomed at a port on the Ransom line. The brig survives the store, an older save loads it
/// empty, and a captive's name is pure in its seed.</summary>
public class CareerBrigTests
{
    private const ulong Seed = 0xA5;

    [Fact]
    public void Captives_FillTheBrigPilotsFirst_AndTheRestAreReleased()
    {
        var state = Gang();
        Assert.Equal(2, state.BrigCap);

        var outcome = Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 3), new CapturedPrize(PrizeKind.Transport, "cargozep2", 2)).Captives!;

        Assert.Equal(2, outcome.Held.Count);
        Assert.All(outcome.Held, c => Assert.Equal(CaptiveRank.Pilot, c.Rank));
        Assert.Equal(outcome.Held, state.Captives);
        Assert.Equal(3, outcome.Released.Count);
        Assert.All(outcome.Released, c => Assert.Equal(CaptiveRank.Crew, c.Rank));

        // A full brig releases every new captive and blocks no contract.
        var next = Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 1)).Captives!;
        Assert.Empty(next.Held);
        Assert.Single(next.Released);
        Assert.Equal(2, state.Captives.Count);
        Assert.NotNull(state.Accept(state.Board.Offers[0].Id));
    }

    [Fact]
    public void ACaptive_IsRansomedAtThePort_OnTheRansomLine()
    {
        var state = Gang();
        int threat = state.Board.Offers[0].Threat;
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 2));
        Assert.Equal(2000 * threat, state.Captives[0].Ransom);
        Assert.Equal(500 * threat, state.Captives[1].Ransom);
        int cash = state.Ledger.Cash;

        Assert.False(state.RansomCaptive(2));
        Assert.True(state.RansomCaptive(1));

        Assert.Equal(cash + (500 * threat), state.Ledger.Cash);
        Assert.Equal(LedgerCategory.Ransom, state.Ledger.Entries[^1].Category);
        Assert.Equal(CaptiveRank.Pilot, Assert.Single(state.Captives).Rank);
    }

    [Fact]
    public void TheStore_KeepsTheBrig()
    {
        var state = Gang();
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 2));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(state.Captives, loaded.Captives);
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    [Fact]
    public void AnOlderSave_LoadsWithAnEmptyBrig()
    {
        string text = CareerStore.Serialize(Gang());
        Assert.DoesNotContain("\"brig\"", text, System.StringComparison.Ordinal);

        Assert.Empty(CareerStore.Deserialize(text)!.Captives);
    }

    [Fact]
    public void ACaptivesName_IsPureInItsSeed()
    {
        var names = AceNames.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));
        Assert.NotEmpty(names.Surnames);
        var tunes = CareerTunes.Default;
        var captives = Enumerable.Range(0, 40).Select(i => Captive.Roll(Seed, 3, 0, i, 1, tunes)).ToList();

        Assert.Equal(captives, Enumerable.Range(0, 40).Select(i => Captive.Roll(Seed, 3, 0, i, 1, tunes)));
        Assert.Equal(captives.Select(c => c.Name(names)), captives.Select(c => new Captive(c.Seed, CaptiveRank.Crew, 0).Name(names)));
        Assert.True(captives.Select(c => c.Name(names)).Distinct().Count() > 10);
        Assert.Equal(Captive.Unnamed, captives[0].Name(AceNames.None));
    }

    private static SortieOutcome Fly(CareerState state, params CapturedPrize[] prizes)
    {
        Assert.NotNull(state.Accept(state.Board.Offers[0].Id));
        return state.CompleteSortie(new SortieResult { PrimaryMet = false, Prizes = prizes.ToList() });
    }

    private static CareerState Gang()
    {
        var builds = Enumerable.Range(0, 2).Select(i =>
            new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Brig Gang", Seed, builds, new CareerTunes { FittedPlaneChance = 0, StartingWear = 0 });
    }
}
