using System;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The gunner and the navigator (plan A5). Both are ground crew in every port's pool, and
/// the best fit one of each counts. Saves from before them load unchanged.</summary>
public class CareerGunnerNavigatorTests
{
    private const ulong Seed = 51234;

    // The crew members of a save written before A5: every role it knew, by name.
    private const string OldMembers = """
        [
          { "id": 0, "name": "Jack Malone", "role": "Captain", "wage": 0, "injury": "None", "injuryDays": 0, "sorties": 2, "kills": 1 },
          { "id": 1, "name": "Rosa Reyes", "role": "Pilot", "wage": 400, "injury": "None", "injuryDays": 0, "sorties": 2, "kills": 3,
            "skills": [3, 4, 3, 4], "experience": 15, "traits": "Careful" },
          { "id": 2, "name": "Hank Doyle", "role": "Mechanic", "wage": 233, "skill": 4 },
          { "id": 3, "name": "Ida Quill", "role": "Quartermaster", "wage": 333, "skill": 7 },
          { "id": 4, "name": "Gus Vance", "role": "Surgeon", "wage": 167, "skill": 2 }
        ]
        """;

    [Fact]
    public void EveryPortsPool_RollsGunnersAndNavigatorsAtEvenOddsWithTheGroundRoles()
    {
        var state = CareerState.New("Pool Gang", Seed, Planes(2));
        var tunes = state.Tunes;
        var ground = state.Voyage.Ports.SelectMany(port => Enumerable.Range(0, 60).SelectMany(week =>
        {
            var pool = new RecruitPool();
            pool.Restock(port.Seed, week, tunes);
            return pool.Candidates;
        })).Where(c => c.IsGroundCrew).ToList();

        // Eight ports, 60 weeks, four slots, about half ground crew: near 160 draws a role.
        var counts = ground.GroupBy(c => c.Role).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(6, counts.Count);
        Assert.All(counts.Values, n => Assert.InRange(n, ground.Count / 8, ground.Count * 3 / 10));
        Assert.All(ground.Where(c => c.Role is CrewRole.Gunner or CrewRole.Navigator), c =>
        {
            Assert.InRange(c.Skill, tunes.RecruitSkill.Min, tunes.RecruitSkill.Max);
            Assert.Equal(tunes.Crew.WageFor(c.Role, c.Skill), c.Wage);
            Assert.Equal(PilotTraits.None, c.Traits);
        });

        // Each port draws on its own seed, so two ports' pools differ in a week.
        var a = state.Voyage.Ports[0].Recruits.Candidates.Select(c => c.Name + c.Role);
        var b = state.Voyage.Ports[1].Recruits.Candidates.Select(c => c.Name + c.Role);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void GunnersAndNavigators_AreGroundCrewOnTheGroundCrewWageBand()
    {
        var tunes = CareerTunes.Default;
        foreach (var role in new[] { CrewRole.Gunner, CrewRole.Navigator })
        {
            Assert.True(new CrewMember("Walt Stroud", role).IsGroundCrew);
            Assert.Equal(tunes.Crew.GroundCrewWages.Min, tunes.Crew.WageFor(role, 0));
            Assert.Equal(tunes.Crew.GroundCrewWages.Max, tunes.Crew.WageFor(role, 9));
            Assert.Equal(tunes.Crew.WageFor(CrewRole.Mechanic, 5), tunes.Crew.WageFor(role, 5));
        }
    }

    [Fact]
    public void TheBestFitGunnerAndNavigatorCount_AndNoneReadsZero()
    {
        var state = CareerState.New("Best Gang", Seed, Planes(2));
        Assert.Equal((0, 0), (state.Hands.GunnerSkill, state.Hands.NavigatorSkill));
        Assert.Equal(1.0, state.Hands.NavigatorDaysFactor);
        Assert.Equal(0.0, state.Hands.NavigatorAmbushCut);

        var gunner = state.Hands.Enlist(new CrewMember("Buck Carver", CrewRole.Gunner) { Skill = 8 });
        state.Hands.Enlist(new CrewMember("June Moreau", CrewRole.Gunner) { Skill = 3 });
        var navigator = state.Hands.Enlist(new CrewMember("Vera Tanaka", CrewRole.Navigator) { Skill = 6 });
        state.Hands.Enlist(new CrewMember("Lou Hartley", CrewRole.Navigator) { Skill = 2 });

        Assert.Equal((8, 6), (state.Hands.GunnerSkill, state.Hands.NavigatorSkill));

        // A hurt one does not count; the next best does.
        gunner.Injury = InjuryState.Wounded;
        navigator.Injury = InjuryState.BadlyHurt;
        Assert.Equal((3, 2), (state.Hands.GunnerSkill, state.Hands.NavigatorSkill));

        // Neither haggles as a quartermaster would.
        Assert.Equal(1000, state.Market.BuyPrice(1000));
    }

    [Theory]
    [InlineData(0, 1.0, 0.0)]
    [InlineData(5, 0.75, 0.05)]
    [InlineData(9, 0.55, 0.09)]
    public void TheNavigator_CutsTripDaysAndTheAmbushChanceBySkill(int skill, double days, double ambush)
    {
        var state = CareerState.New("Nav Gang", Seed, Planes(2));
        state.Hands.Enlist(new CrewMember("Ruby Okafor", CrewRole.Navigator) { Skill = skill });

        Assert.Equal(days, state.Hands.NavigatorDaysFactor, 9);
        Assert.Equal(ambush, state.Hands.NavigatorAmbushCut, 9);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ASaveFromBeforeTheNewRoles_LoadsEveryRoleUnchanged(int version)
    {
        var json = JsonNode.Parse(CareerStore.Serialize(CareerState.New("Old Gang", Seed, Planes(2))))!.AsObject();
        json["crew"]!["members"] = JsonNode.Parse(OldMembers);
        json["crew"]!["nextId"] = 5;
        if (version == 2)
        {
            // The version 2 shape: the one port's stock at the root.
            var start = json["ports"]![CareerPorts.Start.Id]!.AsObject();
            foreach (string key in new[] { "shelf", "recruits", "board" })
            {
                json[key] = start[key]!.DeepClone();
            }

            json.Remove("ports");
            json.Remove("port");
            json["version"] = 2;
        }

        var loaded = CareerStore.Deserialize(json.ToJsonString())!;

        Assert.Equal(
            new[] { CrewRole.Captain, CrewRole.Pilot, CrewRole.Mechanic, CrewRole.Quartermaster, CrewRole.Surgeon },
            loaded.Hands.Crew.Select(c => c.Role));
        Assert.Equal(new[] { 0, 0, 4, 7, 2 }, loaded.Hands.Crew.Select(c => c.Skill));
        Assert.Equal((0, 0), (loaded.Hands.GunnerSkill, loaded.Hands.NavigatorSkill));
        Assert.Equal(860, loaded.Market.BuyPrice(1000));

        // Roles are written by name, so every member but the pilot writes back as it was read. The pilot's four skills
        // convert to the six stats, with its hidden stats, level and points added.
        var written = JsonNode.Parse(CareerStore.Serialize(loaded))!["crew"]!["members"]!.AsArray();
        var old = JsonNode.Parse(OldMembers)!.AsArray();
        Assert.All(new[] { 0, 2, 3, 4 }, i => Assert.True(JsonNode.DeepEquals(old[i], written[i])));
        Assert.Equal(new[] { 3, 3, 3, 4, 4, 3 }, written[1]!["skills"]!.AsArray().Select(s => (int)s!));
        Assert.Equal(3, written[1]!["hidden"]!.AsArray().Count);
    }

    [Fact]
    public void AGunnerAndANavigator_RoundTripByNameAndFillTheQuarters()
    {
        var state = CareerState.New("Store Gang", Seed, Planes(2));
        state.Hands.Enlist(new CrewMember("Eddie Lindqvist", CrewRole.Gunner) { Skill = 5, Wage = 267 });
        state.Hands.Enlist(new CrewMember("Mabel Haskins", CrewRole.Navigator) { Skill = 9, Wage = 400 });
        string text = CareerStore.Serialize(state);

        Assert.Contains("\"role\": \"Gunner\"", text, StringComparison.Ordinal);
        Assert.Contains("\"role\": \"Navigator\"", text, StringComparison.Ordinal);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal((5, 9), (loaded.Hands.GunnerSkill, loaded.Hands.NavigatorSkill));

        // They count toward the crew quarters' cap like every other member.
        while (!state.Hands.QuartersFull)
        {
            state.Hands.Enlist(new CrewMember("Hand " + state.Hands.Crew.Count, CrewRole.Navigator));
        }

        Assert.Equal(state.Zeppelin.CrewQuartersCap, state.Hands.Crew.Count);
        Assert.Null(state.Hands.Hire(state.Voyage.Recruits.Candidates[0]));
    }

    private static CustomPlaneDef[] Planes(int n) =>
        Enumerable.Range(0, n).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern }).ToArray();
}
