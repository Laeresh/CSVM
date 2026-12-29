using System;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 A1: the radio room, cargo hold and brig modules and the radio operator. The
/// modules upgrade, cost upkeep and read level 1 from an older save. The best fit operator sets
/// what the board reveals.</summary>
public class CareerRadioCargoBrigTests
{
    private const ulong Seed = 0x4A_01;

    private static readonly ZeppelinModule[] NewModules = { ZeppelinModule.RadioRoom, ZeppelinModule.CargoHold, ZeppelinModule.Brig };

    [Theory]
    [InlineData(1, 4, 2, 2)]
    [InlineData(2, 8, 4, 3)]
    [InlineData(3, 14, 8, 4)]
    public void TheCargoHoldBrigAndRadioRoom_GiveTheirLevelsCapsAndPoints(int level, int crates, int captives, int points)
    {
        var state = Gang();
        foreach (var module in NewModules)
        {
            state.Zeppelin.SetLevel(module, level);
        }

        Assert.Equal((crates, captives, points), (state.Zeppelin.CargoHoldCap, state.Zeppelin.BrigCap, state.Zeppelin.NegotiationPoints));
        Assert.Equal(500 + (3 * 150 * (level - 1)), state.Zeppelin.WeeklyUpkeep);
    }

    [Fact]
    public void TheNewModules_UpgradeAtAShipyard()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        foreach (var module in NewModules)
        {
            Assert.Equal((8000, 5), state.Zeppelin.UpgradeQuote(module));
            Assert.True(state.Zeppelin.Upgrade(module));
            state.AdvanceDays(5);
            Assert.Equal(2, state.Zeppelin.Level(module));
        }

        Assert.Equal((8, 4, 3), (state.Zeppelin.CargoHoldCap, state.Zeppelin.BrigCap, state.Zeppelin.NegotiationPoints));
    }

    [Fact]
    public void ASaveWithoutTheNewModules_LoadsThemAtLevelOne()
    {
        var state = Gang();
        state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 3);
        foreach (var module in NewModules)
        {
            state.Zeppelin.SetLevel(module, 3);
        }

        var json = JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        var levels = json["zeppelin"]!["levels"]!.AsObject();
        foreach (var module in NewModules)
        {
            Assert.True(levels.Remove(module.ToString()));
        }

        var loaded = CareerStore.Deserialize(json.ToJsonString())!;

        Assert.All(NewModules, m => Assert.Equal(1, loaded.Zeppelin.Level(m)));
        Assert.Equal(3, loaded.Zeppelin.Level(ZeppelinModule.GunDeck));
        Assert.Equal(500 + (2 * 150), loaded.Zeppelin.WeeklyUpkeep);
    }

    [Theory]
    [InlineData(1, 0, 0, 0)]
    [InlineData(2, 0, 0, 1)]
    [InlineData(3, 0, 1, 2)]
    public void TheRevealCap_IsNoneWithoutAnOperator_AndTheRoomsRevealWithAFullSkillOne(int level, int noOperator, int skill3, int skill7)
    {
        // Two hidden items, the most a contract carries in the design's bonus count.
        var state = Gang();
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, level);
        Assert.False(state.Hands.RadioOperatorAboard);
        Assert.Equal((0, noOperator), (state.Jobs.RevealCap, state.Jobs.Reveals(2)));

        var weak = state.Hands.Enlist(new CrewMember("Sam Quill", CrewRole.RadioOperator) { Skill = 3 });
        Assert.Equal(skill3, state.Jobs.Reveals(2));
        Assert.Equal(level == 3 ? CareerTunes.RevealAll - 1 : 0, state.Jobs.RevealCap);

        var strong = state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        Assert.Equal(7, state.Hands.RadioOperatorSkill);
        Assert.Equal(skill7, state.Jobs.Reveals(2));
        Assert.Equal(new[] { 0, 1, CareerTunes.RevealAll }[level - 1], state.Jobs.RevealCap);

        // A hurt operator does not count; the weaker one is the best fit again.
        strong.Injury = InjuryState.Wounded;
        Assert.Equal(skill3, state.Jobs.Reveals(2));
        weak.Injury = InjuryState.Wounded;
        Assert.Equal(0, state.Jobs.Reveals(2));
    }

    [Fact]
    public void TheRadioOperator_IsGroundCrewOnTheGroundWageBand_InEveryPortsPool_AndFillsTheQuarters()
    {
        var tunes = CareerTunes.Default;
        Assert.True(new CrewMember("Walt Stroud", CrewRole.RadioOperator).IsGroundCrew);
        Assert.Equal(tunes.Crew.WageFor(CrewRole.Mechanic, 6), tunes.Crew.WageFor(CrewRole.RadioOperator, 6));

        var state = Gang();
        var operators = state.Voyage.Ports.SelectMany(port => Enumerable.Range(0, 30).SelectMany(week =>
        {
            var pool = new RecruitPool();
            pool.Restock(port.Seed, week, tunes);
            return pool.Candidates;
        })).Where(c => c.Role == CrewRole.RadioOperator).ToList();
        Assert.NotEmpty(operators);
        Assert.All(operators, c =>
        {
            Assert.InRange(c.Skill, tunes.RecruitSkill.Min, tunes.RecruitSkill.Max);
            Assert.Equal(tunes.Crew.WageFor(c.Role, c.Skill), c.Wage);
        });

        state.Hands.Enlist(new CrewMember("Ruby Carver", CrewRole.RadioOperator) { Skill = 6, Wage = 300 });
        string text = CareerStore.Serialize(state);
        Assert.Contains("\"role\": \"RadioOperator\"", text, StringComparison.Ordinal);
        Assert.Equal(6, CareerStore.Deserialize(text)!.Hands.RadioOperatorSkill);
        while (!state.Hands.QuartersFull)
        {
            state.Hands.Enlist(new CrewMember("Hand " + state.Hands.Crew.Count, CrewRole.RadioOperator));
        }

        Assert.Null(state.Hands.Hire(state.Voyage.Recruits.Candidates[0]));
    }

    private static CareerState Gang(int cash = 6000)
    {
        var planes = Enumerable.Range(0, 2).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Radio Gang", Seed, planes, new CareerTunes { StartingCash = cash });
    }
}
