using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>The options a career starts with (PLAN-career-legends-coop A1): saved with it, its tunes derived from them, its
/// start port, position, economy and pilot death. Default options play as a career before the options did.</summary>
public class CareerOptionsTests
{
    private const ulong Seed = 0x0B7_1095;

    // Each pinned --career-seed= suite's seed, as CareerFactionsTests pins its first offer.
    [Theory]
    [InlineData(14136UL)]
    [InlineData(10UL)]
    [InlineData(70UL)]
    [InlineData(3UL)]
    [InlineData(129UL)]
    [InlineData(662UL)]
    [InlineData(38UL)]
    [InlineData(32UL)]
    [InlineData(47UL)]
    [InlineData(9UL)]
    [InlineData(51UL)]
    [InlineData(46UL)]
    public void DefaultOptions_LeaveEveryPinnedSeedsOffer_AndAFarStartLeavesKapuaisBoard(ulong careerSeed)
    {
        var first = ContractBoard.FirstOffer(careerSeed);
        var plain = Gang(careerSeed, null);
        var offer = Gang(careerSeed, CareerOptions.Default).Voyage.Board.Offers[0];
        Assert.Equal((first.Job, first.Threat, first.Seed, first.Fee), (offer.Job, offer.Threat, offer.Seed, offer.Fee));

        // A career started in Colorado keeps Kapuai's seed: travelling there finds a Kapuai start's board.
        var far = Gang(careerSeed, new CareerOptions(Region: CareerRegion.Colorado));
        Assert.Equal(plain.Voyage.PortAt("kapuai")!.Board.Offers, far.Voyage.PortAt("kapuai")!.Board.Offers);
    }

    [Fact]
    public void DefaultOptions_ChangeNoTune()
    {
        var d = CareerTunes.Default;
        var t = d.For(CareerOptions.Default);
        Assert.Equal((d.StartingCash, d.StartingDebt, d.Heat.HeatDecayPerWeek, 1.0, 1.0), (t.StartingCash, t.StartingDebt, t.Heat.HeatDecayPerWeek, t.FeeScale, t.CostScale));
        Assert.Equal((d.Travel.ZeppelinUpkeepShare, d.Travel.UpkeepPerModuleLevel, d.GasCellsRepairCost, d.Travel.FuelPerDay, d.FerryFeePerThreat, d.Heat.LawFeePerHeat),
            (t.Travel.ZeppelinUpkeepShare, t.Travel.UpkeepPerModuleLevel, t.GasCellsRepairCost, t.Travel.FuelPerDay, t.FerryFeePerThreat, t.Heat.LawFeePerHeat));
        Assert.Equal(d.Travel.UpgradeCosts, t.Travel.UpgradeCosts);
        Assert.Equal((d.Crew.BailedInjuryOdds, d.Crew.BailedHeavyInjuryOdds, d.Crew.RodeDownInjuryOdds, d.Crew.RodeDownHeavyInjuryOdds),
            (t.Crew.BailedInjuryOdds, t.Crew.BailedHeavyInjuryOdds, t.Crew.RodeDownInjuryOdds, t.Crew.RodeDownHeavyInjuryOdds));
    }

    [Fact]
    public void EachPosition_StartsWithItsCashDebtHeatAndStanding()
    {
        var debt = Gang(Seed, new CareerOptions(Position: StartingPosition.DebtRidden));
        Assert.Equal((6000, 25000, 0), (debt.Ledger.Cash, debt.Ledger.Debt, debt.Notoriety.Heat));
        Assert.Empty(debt.Standing.All);

        var privateer = Gang(Seed, new CareerOptions(Region: CareerRegion.Colorado, Position: StartingPosition.Privateer));
        Assert.Equal((3000, 0, 0), (privateer.Ledger.Cash, privateer.Ledger.Debt, privateer.Notoriety.Heat));
        Assert.Equal(40, privateer.Standing.Of("Colorado Free State"));
        Assert.Single(privateer.Standing.All);
        Assert.Equal(2 * CareerTunes.Default.Heat.HeatDecayPerWeek, privateer.Tunes.Heat.HeatDecayPerWeek);

        var notorious = Gang(Seed, new CareerOptions(Position: StartingPosition.Notorious));
        Assert.Equal((40000, 0, 60), (notorious.Ledger.Cash, notorious.Ledger.Debt, notorious.Notoriety.Heat));
        Assert.Equal(CareerRegion.Hawaii, notorious.Notoriety.HeatRegion);
        var nations = CareerPorts.All.Select(p => p.Nation).Distinct().ToList();
        Assert.Equal(nations.Count, notorious.Standing.All.Count);
        Assert.All(nations, n => Assert.Equal(-30, notorious.Standing.Of(n)));
        Assert.Equal(CareerTunes.Default.Heat.HeatDecayPerWeek, notorious.Tunes.Heat.HeatDecayPerWeek);
    }

    [Theory]
    [InlineData(CareerRegion.Hawaii, "kapuai")]
    [InlineData(CareerRegion.Northwest, "neah-bay")]
    [InlineData(CareerRegion.Hollywood, "hollywood")]
    [InlineData(CareerRegion.Colorado, "sky-haven")]
    [InlineData(CareerRegion.Manhattan, "manhattan")]
    public void EachRegion_StartsAtItsPort_OnABoardAboveItsFloor(CareerRegion region, string port)
    {
        Assert.Single(CareerPorts.All, p => p.Region == region && p.RegionStart);
        Assert.Equal(port, CareerPorts.StartOf(region).Id);

        var state = Gang(Seed, new CareerOptions(Region: region));
        Assert.Equal(port, state.Voyage.Moored.Id);
        int floor = state.Tunes.ThreatFloorOf(region);
        Assert.NotEmpty(state.Voyage.Board.Offers);
        Assert.All(state.Voyage.Board.Offers, c => Assert.InRange(c.Threat, floor, 5));
    }

    [Fact]
    public void TheHawaiiStart_IsTheFirstPort_AndTheFileRefusesTwoStartsInARegion()
    {
        Assert.Equal(CareerPorts.Start, CareerPorts.StartOf(CareerRegion.Hawaii));
        const string Row = "\"name\": \"X\", \"world\": \"C3\", \"region\": \"Hawaii\", \"lat\": 0, \"lon\": 0, \"shipyard\": false, \"nation\": \"N\", \"regionStart\": true";
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { \"id\": \"a\", " + Row + " }, { \"id\": \"b\", " + Row + " } ] }"));
    }

    [Fact]
    public void GenerousAndHarsh_ScaleTheFeeTheRepairBillAndTheUpkeep()
    {
        var standard = Gang(Seed, CareerOptions.Default);
        var generous = Gang(Seed, new CareerOptions(Economy: CareerEconomy.Generous));
        var harsh = Gang(Seed, new CareerOptions(Economy: CareerEconomy.Harsh));

        // The same offer, its fee scaled inside the board's rounding to the hundred.
        int fee = standard.Voyage.Board.Offers[0].Fee;
        Assert.Equal(standard.Voyage.Board.Offers[0].Seed, harsh.Voyage.Board.Offers[0].Seed);
        Assert.InRange(generous.Voyage.Board.Offers[0].Fee, (fee * 1.25) - 100, (fee * 1.25) + 100);
        Assert.InRange(harsh.Voyage.Board.Offers[0].Fee, (fee * 0.8) - 100, (fee * 0.8) + 100);

        // The starting wear's repair bill, each fix rounded once.
        int bill = standard.Workshop.ShopQuote(0).Cost;
        int fixes = standard.Planes[0].Fixes(standard.Tunes).Count;
        Assert.True(bill > 0 && fixes > 0);
        Assert.InRange(generous.Workshop.ShopQuote(0).Cost, (bill * 0.8) - fixes, (bill * 0.8) + fixes);
        Assert.InRange(harsh.Workshop.ShopQuote(0).Cost, (bill * 1.25) - fixes, (bill * 1.25) + fixes);

        Assert.Equal((800, 640, 1000), (standard.Zeppelin.WeeklyUpkeep, generous.Zeppelin.WeeklyUpkeep, harsh.Zeppelin.WeeklyUpkeep));
        Assert.Equal((6000, 25000), (harsh.Ledger.Cash, harsh.Ledger.Debt));
    }

    [Fact]
    public void PilotDeathOff_NeverRollsKilled_TheKilledRollsLandingBadlyHurt()
    {
        var on = CareerTunes.Default;
        var off = on.For(new CareerOptions(PilotDeath: false));
        foreach (bool bailed in new[] { false, true })
        {
            foreach (bool heavy in new[] { false, true })
            {
                for (int i = 0; i < 1000; i++)
                {
                    double roll = i / 1000.0;
                    var was = Hands.InjuryOf(roll, bailed, heavy, captain: false, on);
                    var now = Hands.InjuryOf(roll, bailed, heavy, captain: false, off);
                    Assert.NotEqual(InjuryOutcome.Killed, now);
                    Assert.Equal(was == InjuryOutcome.Killed ? InjuryOutcome.BadlyHurt : was, now);
                }
            }
        }

        Assert.Equal(InjuryOutcome.Killed, Hands.InjuryOf(0.0, false, true, captain: false, on));
    }

    [Fact]
    public void PilotDeathOff_RidesTheSortie_IntoTheFlightsTunes()
    {
        var state = Gang(Seed, new CareerOptions(PilotDeath: false));
        Assert.Equal(0.0, state.Tunes.Crew.RodeDownHeavyInjuryOdds.Killed);
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);

        var sortie = CareerSorties.SortieOf(order!, state);
        Assert.False(sortie.PilotDeath);
        var menu = SessionSpec.Parse(Array.Empty<string>());
        Assert.Equal(0.0, CareerDirector.TunesOf(menu.WithCareerSortie(sortie).World).Crew.RodeDownHeavyInjuryOdds.Killed);
        Assert.Equal(CareerTunes.Default.Crew.RodeDownHeavyInjuryOdds, CareerDirector.TunesOf(menu.WithCareerSortie(sortie with { PilotDeath = true }).World).Crew.RodeDownHeavyInjuryOdds);
    }

    [Fact]
    public void TheOptions_RoundTripTheStore_AndAnOlderSaveLoadsTheDefaults()
    {
        var options = new CareerOptions(CareerRegion.Manhattan, StartingPosition.Privateer, CareerEconomy.Harsh, PilotDeath: false, SecondChances: false, Ironman: true);
        var state = Gang(Seed, options);
        state.AdvanceDays(3);
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(options, loaded.Options);
        Assert.Equal((0.8, 1.25, 2 * CareerTunes.Default.Heat.HeatDecayPerWeek), (loaded.Tunes.FeeScale, loaded.Tunes.CostScale, loaded.Tunes.Heat.HeatDecayPerWeek));
        Assert.Equal("manhattan", loaded.Voyage.Moored.Id);

        // A save without options, as every save before them, loads on the defaults' tunes.
        var json = JsonNode.Parse(text)!.AsObject();
        json.Remove("options");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(CareerOptions.Default, older.Options);
        Assert.Equal((1.0, 1.0, CareerTunes.Default.Heat.HeatDecayPerWeek), (older.Tunes.FeeScale, older.Tunes.CostScale, older.Tunes.Heat.HeatDecayPerWeek));

        // A default career writes no options, so its file reads as before.
        Assert.DoesNotContain("\"options\"", CareerStore.Serialize(Gang(Seed, null)), StringComparison.Ordinal);
    }

    private static CareerState Gang(ulong seed, CareerOptions? options)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Option Gang", seed, new[] { warhawk }, PaidBoard.Tunes, options);
    }
}
