using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.UI.Menu.Original;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The pirate gangs' strength and alliances. What lowers a gang's strength and what restores it, and the pacts
/// the payday forms and breaks with their Timeline news. Then an ally's flight in a sortie, and a faction added by a data row.</summary>
public class CareerAlliancesTests
{
    private const ulong Seed = 0xA4;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    // Pacts from the first payday, so a test needs no weeks of waiting.
    private static readonly CareerTunes Early = new() { StartingCash = 1_000_000, Heat = new() { AllyFromWeek = 0 } };

    [Fact]
    public void Kills_JailedAces_AndAWonRaid_LowerAGangsStrength_AndItRecoversOverWeeks()
    {
        var state = Gang();
        var rival = state.Rivals.All[0];
        rival.Strength = 60;
        int before = state.Rivals.StrengthOf(rival, Tunes);
        var contract = new Contract(1, JobType.Patrol, EmployerKind.Nation, 1, 0, 0, 0, 1, "C3", EmployerFaction: "Kingdom of Hawaii", TargetFaction: rival.Faction);
        var down = new EnemyDown(0, Array.Empty<GunChoice>(), 0, new Dictionary<string, int>(), OverLand: true, Bailed: false, ByGang: true);

        state.Rivals.Weigh(contract, new SortieResult { PrimaryMet = true, EnemyDowns = { down, down, down with { ByGang = false } } }, Tunes);
        Assert.Equal(60 - (2 * Tunes.Heat.RivalStrengthPerDown), rival.Strength);

        var ace = state.Rivals.RosterOf(rival.Faction).First(a => !a.Leader);
        Assert.Equal(AceFate.Captured, state.SettleAce(ace.Id, downed: true, bailed: true, threat: 1));
        Assert.Equal(before - (2 * Tunes.Heat.RivalStrengthPerDown) - Tunes.Heat.RivalStrengthPerAce, state.Rivals.StrengthOf(rival, Tunes));

        // The won raid takes its share at the payday; the weeks after it, left alone, give some back.
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(60 - (2 * Tunes.Heat.RivalStrengthPerDown) - Tunes.Heat.RivalShrink, rival.Strength);
        state.AdvanceDays(2 * CareerTunes.DaysPerWeek);
        Assert.Equal(60 - (2 * Tunes.Heat.RivalStrengthPerDown) - Tunes.Heat.RivalShrink + (2 * Tunes.Heat.RivalGrowth), rival.Strength);
    }

    [Fact]
    public void AWeakGang_AlliesWithTheStrongest_AndBreaksOffOnceItIsStrong()
    {
        var state = Gang(Early);
        var (weak, mid, strong, other) = (state.Rivals.All[0], state.Rivals.All[1], state.Rivals.All[2], state.Rivals.All[3]);
        Set(state, weak, Tunes.Heat.AllyWeakBelow - 20);
        Set(state, mid, Tunes.Heat.AllyStrongFrom);
        Set(state, strong, Tunes.Heat.AllyStrongFrom + 10);
        Set(state, other, Tunes.Heat.AllyWeakBelow + 1);

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal((strong.Faction, weak.Faction), (weak.Ally, strong.Ally));
        Assert.Equal(PactKind.Shelter, weak.Pact);
        Assert.Null(mid.Ally);
        Assert.Null(other.Ally);
        Assert.Equal(new AllianceNews(state.Day, weak.Faction, strong.Faction, true, PactKind.Shelter), Assert.Single(state.Rivals.News));
        Assert.Contains((state.Day, Name(weak) + " allies with " + Name(strong)), CareerTimelineContent.Entries(state));

        // The record stays in the save; the Timeline, which starts at today, shows it on its own day only.
        int formed = state.Day;
        state.AdvanceDays(1);
        Assert.DoesNotContain(CareerTimelineContent.Entries(state), e => e.Text.Contains(" allies with ", StringComparison.Ordinal));
        state.AdvanceDays(CareerTunes.DaysPerWeek - 1);
        Assert.Equal(strong.Faction, weak.Ally);
        Assert.Equal(formed, Assert.Single(state.Rivals.News).Day);

        Set(state, weak, Tunes.Heat.AllyStrongFrom);
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Null(weak.Ally);
        Assert.Null(strong.Ally);
        Assert.Equal(
            new[] { new AllianceNews(formed, weak.Faction, strong.Faction, true, PactKind.Shelter), new AllianceNews(state.Day, weak.Faction, strong.Faction, false, PactKind.Shelter) },
            state.Rivals.News);
        Assert.Contains((state.Day, Name(weak) + " breaks with " + Name(strong)), CareerTimelineContent.Entries(state));

        // Past their paydays both records still read on each gang's STANDING block, newest first.
        int broke = state.Day;
        state.AdvanceDays(1);
        Assert.Equal(new[] { $"Day {broke}: broke with {Name(strong)}, Shelter", $"Day {formed}: allied with {Name(strong)}, Shelter" },
            CareerReputationContent.Pacts(state, weak.Faction));
        Assert.Equal($"Day {formed}: allied with {Name(weak)}, Shelter", CareerReputationContent.Pacts(state, strong.Faction)[1]);
    }

    [Fact]
    public void StrongGangsWithAGrudge_AllyAgainstTheGang_UntilAGrudgeFalls()
    {
        var state = Gang(Early);
        var (a, b, c, d) = (state.Rivals.All[0], state.Rivals.All[1], state.Rivals.All[2], state.Rivals.All[3]);
        foreach (var r in state.Rivals.All)
        {
            Set(state, r, Tunes.Heat.AllyStrongFrom + 5);
        }

        (a.Grudge, b.Grudge, c.Grudge, d.Grudge) = (Rival.MaxGrudge, 0, Rival.MaxGrudge, Tunes.RivalGrudgeLine - 1);
        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal((c.Faction, a.Faction), (a.Ally, c.Ally));
        Assert.Equal((PactKind.AgainstGang, PactKind.AgainstGang), (a.Pact, c.Pact));
        Assert.Null(b.Ally);
        Assert.Null(d.Ally);

        // A lost leader resets its gang's grudge, which ends the pact.
        c.Grudge = 0;
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Null(a.Ally);
        Assert.Null(c.Ally);
        Assert.All(state.Rivals.News, n => Assert.Equal(PactKind.AgainstGang, n.Pact));
        Assert.EndsWith(", Against gang", CareerReputationContent.Pacts(state, a.Faction)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void AnAlliance_SurvivesTheSave_AndASaveWithoutOneLoads()
    {
        var state = Gang(Early);
        var (weak, strong) = (state.Rivals.All[0], state.Rivals.All[1]);
        Set(state, weak, 10);
        Set(state, strong, Tunes.Heat.AllyStrongFrom + 30);
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(strong.Faction, weak.Ally);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(strong.Faction, loaded.Rivals.Of(weak.Faction)!.Ally);
        Assert.Equal(weak.Faction, loaded.Rivals.Of(strong.Faction)!.Ally);
        Assert.Equal(PactKind.Shelter, loaded.Rivals.Of(weak.Faction)!.Pact);
        Assert.Equal(state.Rivals.News, loaded.Rivals.News);

        // A record written before its kind was kept, or with a kind this build does not know, loads with none and names none.
        foreach (string? pact in new[] { null, "Treaty" })
        {
            var node = JsonNode.Parse(CareerStore.Serialize(state))!;
            var record = FindRivals(node)!["allianceNews"]![0]!.AsObject();
            record.Remove("pact");
            if (pact != null)
            {
                record["pact"] = pact;
            }

            var kindless = CareerStore.Deserialize(node.ToJsonString())!;
            Assert.Null(Assert.Single(kindless.Rivals.News).Pact);
            Assert.Equal($"Day {state.Day}: allied with {Name(strong)}", Assert.Single(CareerReputationContent.Pacts(kindless, weak.Faction)));
        }

        // STANDING shows a gang's newest few records, so every block stays short.
        var full = JsonNode.Parse(CareerStore.Serialize(state))!;
        FindRivals(full)!["allianceNews"] = new JsonArray(Enumerable.Range(1, 12)
            .Select(d => (JsonNode)new JsonObject { ["day"] = d, ["gang"] = weak.Faction, ["ally"] = strong.Faction, ["formed"] = d % 2 == 1 }).ToArray());
        var crowded = CareerStore.Deserialize(full.ToJsonString())!;
        var shown = CareerReputationContent.Pacts(crowded, weak.Faction);
        Assert.Equal(CareerReputationContent.PactsShown, shown.Count);
        Assert.Equal("Day 12: broke with " + Name(strong), shown[0]);
        Assert.Equal(CareerReputationContent.PactsShown, CareerReputationContent.PactCount(crowded, weak.Faction));

        // A file written before alliances carries no ally and no news.
        var json = JsonNode.Parse(CareerStore.Serialize(state))!;
        var rivals = FindRivals(json)!;
        rivals.Remove("allianceNews");
        foreach (var gang in rivals["gangs"]!.AsArray())
        {
            gang!.AsObject().Remove("ally");
            gang.AsObject().Remove("pact");
        }

        var old = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.All(old.Rivals.All, r => Assert.Null(r.Ally));
        Assert.Empty(old.Rivals.News);
    }

    [Fact]
    public void ASortieAgainstAnAlliedGang_CarriesItsAlly_WhoseFlightJoinsOnTheEnemyTeam()
    {
        var state = Gang();
        foreach (var r in state.Rivals.All)
        {
            r.Grudge = 0;
        }

        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var contract = state.Jobs.ActiveContract = state.Jobs.ActiveContract! with { TargetFaction = state.Rivals.All[0].Faction };
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);
        Assert.Null(CareerSorties.SortieOf(order!, state).Ally);

        var target = state.Rivals.Of(contract.TargetFaction)!;
        var ally = state.Rivals.All.First(r => r != target);
        (target.Ally, ally.Ally) = (ally.Faction, target.Faction);
        Assert.Equal(ally.Faction, CareerSorties.SortieOf(order!, state).Ally);

        // At a certain chance every seed brings the ally's planes, in its paint, on the enemy team, on a key of their own.
        var certain = Tunes with { Contracts = Tunes.Contracts with { AllyJoinChance = 1.0 } };
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var job = contract with { Seed = seed, Job = JobType.Patrol, Event = null };
            var plain = MissionGenerator.WithThirdParties(Spec(job), job, tunes: certain);
            var allied = MissionGenerator.WithThirdParties(Spec(job), job, tunes: certain, ally: ally.Faction);
            Assert.Equal(plain.ThirdParties, allied.ThirdParties.Where(f => f.Faction != ally.Faction));
            var flights = allied.ThirdParties.Where(f => f.Faction == ally.Faction).ToList();
            Assert.NotEmpty(flights);
            Assert.All(flights, f =>
            {
                Assert.Equal(InstantActionRuntime.EnemyTeam, f.Team);
                Assert.Equal(EnemyWave.Third, f.Wave);
                Assert.Equal(Tunes.Contracts.ThirdArrivalSeconds[(int)ThirdParty.Ally], f.Arrives);
                Assert.Contains(f.Airframe, Factions.Shipped.AirframesOf(ally.Faction));
                Assert.Equal(ThirdParty.Ally, f.Party);
            });

            // The region's grudging rival, when it is the ally, comes as the ally and never on team 3.
            var both = MissionGenerator.WithThirdParties(Spec(job), job, rival: ally.Faction, grudge: Rival.MaxGrudge, tunes: certain, ally: ally.Faction);
            Assert.DoesNotContain(both.ThirdParties, f => f.Team == MissionGenerator.ThirdTeam);
        }

        // At the shipped chance some seeds bring it and some do not.
        var patrol = contract with { Job = JobType.Patrol, Event = null };
        int joined = Enumerable.Range(1, 200).Count(s => MissionGenerator.WithThirdParties(Spec(patrol with { Seed = (ulong)s }), patrol with { Seed = (ulong)s }, ally: ally.Faction)
            .ThirdParties.Any(f => f.Faction == ally.Faction));
        Assert.InRange(joined, 60, 140);
    }

    [Fact]
    public void AFreshCareer_OpensWithNoPact_UntilTheFirstPactWeek()
    {
        for (ulong seed = 1; seed <= 300; seed++)
        {
            var quiet = Rivals.Roll(seed * 7919, Factions.Shipped, AceNames.Shipped, Tunes);
            for (int week = 1; week < Tunes.Heat.AllyFromWeek; week++)
            {
                quiet.Tick(week, week * CareerTunes.DaysPerWeek, Array.Empty<PortState>(), Tunes);
                Assert.All(quiet.All, r => Assert.Null(r.Ally));
            }
        }

        // Even a weak gang beside a strong one waits for that week's payday.
        var rivals = Rivals.Roll(Seed, Factions.Shipped, AceNames.Shipped, Tunes);
        var (weak, strong) = (rivals.All[0], rivals.All[1]);
        for (int week = 1; week <= Tunes.Heat.AllyFromWeek; week++)
        {
            Assert.Null(weak.Ally);
            (weak.Strength, strong.Strength) = (Tunes.Heat.RivalMinStrength, Tunes.Heat.RivalMaxStrength);
            rivals.Tick(week, week * CareerTunes.DaysPerWeek, Array.Empty<PortState>(), Tunes);
        }

        Assert.Equal(strong.Faction, weak.Ally);
    }

    [Fact]
    public void AFactionAddedByADataRow_IsAGangThatRollsAndAllies()
    {
        var json = System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_factions.json"));
        var doc = JsonNode.Parse(json)!;
        doc["factions"]!.AsArray().Add(JsonNode.Parse("""{ "id": "red-skull", "name": "Red Skull", "kind": "PirateGang", "livery": "Medusa", "enemies": ["black-hat"], "jobs": ["Patrol"] }"""));
        var table = Factions.Parse(doc.ToJsonString());
        var tunes = Tunes with { Heat = Tunes.Heat with { RivalCount = 9, AllyFromWeek = 0 } };
        var rivals = Rivals.Roll(Seed, table, AceNames.Shipped, tunes);

        var added = rivals.Of("red-skull")!;
        Assert.Contains(added, rivals.Gangs);
        Assert.NotEmpty(rivals.RosterOf("red-skull"));
        added.Strength = tunes.Heat.RivalMinStrength;
        added.Grudge = 0;
        foreach (var r in rivals.All.Where(r => r != added))
        {
            r.Strength = tunes.Heat.RivalMaxStrength;
            r.Grudge = 0;
        }

        for (int week = 1; week <= 3; week++)
        {
            rivals.Tick(week, week * CareerTunes.DaysPerWeek, Array.Empty<PortState>(), tunes);
            added.Strength = tunes.Heat.RivalMinStrength;
        }

        Assert.NotNull(added.Ally);
        Assert.Equal("red-skull", rivals.Of(added.Ally)!.Ally);
    }

    // Sets a rival's whole strength, its aces' share included.
    private static void Set(CareerState state, Rival rival, int strength) =>
        rival.Strength = strength - (state.Rivals.StrengthOf(rival, Tunes) - rival.Strength);

    private static string Name(Rival rival) => Factions.Shipped.Of(rival.Faction)!.Name;

    private static JsonObject? FindRivals(JsonNode node) => node switch
    {
        JsonObject o when o["rivals"] is JsonObject r && r["gangs"] != null => r,
        JsonObject o => o.Select(p => p.Value == null ? null : FindRivals(p.Value)).FirstOrDefault(r => r != null),
        _ => null,
    };

    // The fields the third parties read: the job, threat, seed, centre and the flight's start.
    private static MissionSpec Spec(Contract contract) => new()
    {
        Job = contract.Job,
        Threat = contract.Threat,
        Seed = contract.Seed,
        Centre = new Vector3(0f, 400f, 0f),
        PlayerStart = new Vector3(0f, 400f, Tunes.Contracts.StartDistance),
        PlayerHeadingDeg = 0f,
        WingmanSeats = 1,
        Enemies = Array.Empty<EnemyFlight>(),
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = Array.Empty<MissionObjective>(),
        ReserveTrigger = ReserveTrigger.TimeElapsed,
        ReserveDelaySeconds = 0,
        Budget = 0,
        Spent = 0,
    };

    private static CareerState Gang(CareerTunes? tunes = null)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Allied Gang", Seed, new[] { warhawk }, tunes ?? new CareerTunes { StartingCash = 1_000_000 });
    }
}

/// <summary>Runs alone: it swaps a shipped table every other test reads, the factions' for one with an added row or the ships' names for none.</summary>
[CollectionDefinition(nameof(SharedFactionTable), DisableParallelization = true)]
public class SharedFactionTable
{
}

/// <summary>A pirate gang added by a data row alone, in a career: it rolls, has a story, and stands on STANDING.</summary>
[Collection(nameof(SharedFactionTable))]
public class CareerDataRowFactionTests
{
    [Fact]
    public void AGangAddedByARowAlone_FliesInTheCareer_WithAStoryAndAStandingLine()
    {
        var shipped = Factions.Shipped;
        var doc = JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_factions.json")))!;
        doc["factions"]!.AsArray().Add(JsonNode.Parse("""{ "id": "red-skull", "name": "Red Skull", "kind": "PirateGang", "livery": "Medusa", "enemies": ["blake-aviation"], "jobs": ["Patrol"] }"""));
        try
        {
            Factions.Shipped = Factions.Parse(doc.ToJsonString());
            var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
            warhawk.Guns[0] = new GunChoice(2, false);
            var state = CareerState.New("Row Gang", 0xA4, new[] { warhawk }, new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalCount = 9 } });
            state.AdvanceDays(3 * CareerTunes.DaysPerWeek);
            var rival = state.Rivals.Of("red-skull")!;
            Assert.Contains(rival, state.Rivals.Gangs);

            // The prose pool has no entry for it: a story names it by its table name, with no slot left unfilled.
            var stories = Enumerable.Range(1, 40).Select(s =>
            {
                var c = new Contract(1, JobType.Patrol, EmployerKind.Corporation, 2, 1000, 0, 5, (ulong)s, "C3", EmployerFaction: "blake-aviation", TargetFaction: "red-skull");
                Assert.NotNull(CareerProse.Shipped.Tail(c, new Vector3(0f, 0f, -1000f), null));
                return CareerProse.Shipped.Story(state, c, c.Fee);
            }).ToList();
            Assert.All(stories, s => Assert.False(string.IsNullOrWhiteSpace(s) || s.Contains('{', StringComparison.Ordinal), s));
            Assert.Contains(stories, s => s!.Contains("Red Skull", StringComparison.Ordinal));

            var lines = CareerReputationContent.Gang(state, rival, _ => "plane");
            Assert.StartsWith("RED SKULL, ", lines[0], StringComparison.Ordinal);
            Assert.StartsWith("Strength ", lines[1], StringComparison.Ordinal);
            Assert.Contains("Red Skull", CareerReputationContent.Cells(state, "red-skull"), StringComparison.Ordinal);
            Assert.NotEqual("Unknown", CareerReputationContent.Kind("red-skull"));
        }
        finally
        {
            Factions.Shipped = shipped;
        }
    }
}
