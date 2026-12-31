using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The crew's food. A payday eats a ration for each of them out of the hold's grain and cattle. A port sells
/// what lacks, and a payday under way without it costs morale.</summary>
public class CareerProvisionsTests
{
    private const ulong Seed = 0xA4;

    [Fact]
    public void APaydayInPort_EatsTheHoldFirst_AndBuysTheRest()
    {
        var state = Gang();
        int crew = state.Hands.Crew.Count;
        int price = state.Market.CargoBuyPrice(GoodsKind.Grain);

        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(-state.Market.RationsPrice(crew), Spent(state));
        Assert.InRange(state.Market.RationsPrice(4), price, price);

        // Grain goes before cattle, and an opened crate's rest keeps for the next week.
        state.Spoils.StowCrates(GoodsKind.Grain, 1);
        state.Spoils.StowCrates(GoodsKind.Cattle, 1);
        int aboard = state.Hands.RationsAboard;
        Assert.Equal(14, aboard);
        int spent = Spent(state);
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(spent, Spent(state));
        Assert.False(state.Spoils.Crates.ContainsKey(GoodsKind.Grain));
        Assert.Equal(aboard - crew, state.Hands.RationsAboard);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void APaydayUnderWay_WithoutFood_CostsMorale(int crates)
    {
        var fed = Gang();
        var state = Gang();
        fed.Spoils.StowCrates(GoodsKind.Grain, 4);
        state.Spoils.StowCrates(GoodsKind.Grain, crates);
        state.Ledger.Earn(0, LedgerCategory.Sale, 50_000);
        fed.Ledger.Earn(0, LedgerCategory.Sale, 50_000);
        foreach (var gang in new[] { fed, state })
        {
            gang.AdvanceDays(CareerTunes.DaysPerWeek - 1);
            Assert.Null(gang.Travel("hollywood").Refusal);
            Assert.Equal(1, gang.Week);
            Assert.Equal(0, Spent(gang));
        }

        int lost = fed.Hands.Crew[1].Morale - state.Hands.Crew[1].Morale;
        Assert.Equal(crates * 4 >= state.Hands.Crew.Count ? 0 : state.Tunes.Crew.MoraleShortRations, lost);
    }

    [Fact]
    public void TheOpenedCrate_SurvivesTheStore_AndAnOlderSaveHasNone()
    {
        var state = Gang();
        state.Hands.Rations = 3;
        string json = CareerStore.Serialize(state);
        Assert.Equal(3, CareerStore.Deserialize(json)!.Hands.Rations);
        var old = JsonNode.Parse(json)!.AsObject();
        Assert.True(old.Remove("rations") || old.Any(p => p.Value is JsonObject o && o.Remove("rations")));
        Assert.Equal(0, CareerStore.Deserialize(old.ToJsonString())!.Hands.Rations);
    }

    private static int Spent(CareerState state) => state.Ledger.Entries.Where(e => e.Category == LedgerCategory.Provisions).Sum(e => e.Cash);

    private static CareerState Gang() =>
        CareerState.New("Cook", Seed, Enumerable.Range(0, 2).Select(i => CareerState.Starter(CareerTunes.Default.Sortie.StartingAirframes[i], i, null)));
}
