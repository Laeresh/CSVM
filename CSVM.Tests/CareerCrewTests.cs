using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's crew: the starting crew rolled from the seed and wages from the tunes. A
/// version 1 save, written before the crew existed, loads with the starting crew added.</summary>
public class CareerCrewTests
{
    private const ulong Seed = 51234;

    // A version 1 save as phase 1 wrote it: two planes, one painted and damaged, stock in the hold.
    private const string Version1 = """
        {
          "version": 1,
          "name": "Old Gang",
          "seed": 51234,
          "day": 9,
          "ledger": { "cash": 4321, "debt": 24000, "entries": [
            { "day": 7, "category": "Wages", "cash": -900, "debt": 0, "note": "" } ] },
          "planes": [
            { "build": { "version": 2, "name": "Devastator 1", "airframe": 5, "engine": 1,
                "armour": { "nose": 4, "tail": 4, "leftWing": 4, "rightWing": 4 },
                "paint": { "pattern": 7, "colours": [3, 9, 12], "shades": [0, 0, 0], "decals": [4, 5, 6] } },
              "zoneDamage": [5, 6, 7, 8], "damagedParts": 16, "sorties": 1, "kills": 2 },
            { "build": { "version": 2, "name": "Devastator 2", "airframe": 5, "engine": 1 },
              "zoneDamage": [0, 0, 0, 0], "damagedParts": 0, "sorties": 0, "kills": 0 }
          ],
          "hold": { "rounds": [ { "calibre": 2, "kind": "DumDum", "count": 300 } ], "rockets": [] },
          "shelf": { "rounds": [], "rockets": [ { "id": "wep_05", "count": 4 } ] },
          "board": { "nextId": 6, "offers": [] }
        }
        """;

    [Fact]
    public void NewCareer_RollsTheCaptainAPilotPerWingmanPlaneAndAMechanic()
    {
        var state = NewCareer(planes: 3);

        Assert.Equal(new[] { CrewRole.Captain, CrewRole.Pilot, CrewRole.Pilot, CrewRole.Mechanic }, state.Hands.Crew.Select(c => c.Role));
        Assert.Equal(new[] { 0, 1, 2, 3 }, state.Hands.Crew.Select(c => c.Id));
        Assert.Equal(4, state.Hands.NextCrewId);
        Assert.Same(state.Hands.Crew[0], state.Hands.Captain);
        Assert.Equal(0, state.Hands.Captain.Wage);
        Assert.All(state.Hands.Crew.Where(c => c.IsPilot), p =>
        {
            Assert.All(Enum.GetValues<PilotSkill>(), s => Assert.InRange(p[s], 3, 4));
            Assert.InRange(p.Wage, 400, 484);
            Assert.True(p.IsFit);
        });
        Assert.InRange(state.Hands.Crew[3].Skill, 3, 4);
        Assert.Equal(state.Hands.Crew.Sum(c => c.Wage), state.Hands.WageBill);
        Assert.All(state.Hands.Crew, c => Assert.Matches(@"^\w+ \w+$", c.Name));
    }

    [Fact]
    public void StartingCrew_IsPureInTheSeed()
    {
        Assert.Equal(Describe(NewCareer(2)), Describe(NewCareer(2)));
        Assert.NotEqual(Describe(NewCareer(2)), Describe(CareerState.New("Other", Seed + 1, Planes(2))));
    }

    [Fact]
    public void Wages_RunLinearlyAcrossTheTunedBands()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(150, tunes.WageFor(CrewRole.Pilot, 0));
        Assert.Equal(900, tunes.WageFor(CrewRole.Pilot, 9));
        Assert.Equal(100, tunes.WageFor(CrewRole.Surgeon, 0));
        Assert.Equal(400, tunes.WageFor(CrewRole.Mechanic, 9));
        Assert.Equal(200, tunes.WageFor(CrewRole.Quartermaster, 3));
        Assert.Equal(0, tunes.WageFor(CrewRole.Captain, 9));
    }

    [Fact]
    public void Enlist_TakesFreshIdsAndDismissSparesTheCaptain()
    {
        var state = NewCareer(2);
        int captain = state.Hands.Captain.Id;
        int pilot = state.Hands.Crew[1].Id;
        Assert.True(state.Hands.Dismiss(pilot));
        Assert.False(state.Hands.Dismiss(captain));

        var hired = state.Hands.Enlist(CrewMember.Roll(CrewRole.Surgeon, CareerDice.For(Seed, "test"), (5, 5), state.Tunes));

        Assert.Equal(3, hired.Id);
        Assert.Equal(5, hired.Skill);
        Assert.Throws<InvalidOperationException>(() => state.Hands.Enlist(hired));
        Assert.Throws<InvalidOperationException>(() => state.Hands.Enlist(new CrewMember("Second", CrewRole.Captain)));
    }

    [Fact]
    public void Skills_ClampToTheirRange()
    {
        var pilot = new CrewMember("Jack Malone", CrewRole.Pilot);
        pilot[PilotSkill.Nerve] = 12;
        pilot[PilotSkill.Teamwork] = -1;
        Assert.Equal(CrewMember.MaxSkill, pilot[PilotSkill.Nerve]);
        Assert.Equal(0, pilot[PilotSkill.Teamwork]);
    }

    [Fact]
    public void Store_UpgradesAVersion1SaveWithTheStartingCrew()
    {
        var loaded = CareerStore.Deserialize(Version1);

        Assert.NotNull(loaded);
        var fresh = CareerState.New("Old Gang", Seed, Planes(2));
        Assert.Equal(Describe(fresh), Describe(loaded!));

        // Everything else reads as phase 1 wrote it.
        Assert.Equal(9, loaded!.Day);
        Assert.Equal(4321, loaded.Ledger.Cash);
        Assert.Equal(24000, loaded.Ledger.Debt);
        Assert.Single(loaded.Ledger.Entries);
        var painted = loaded.Planes[0];
        Assert.Equal(7, painted.Build.PaintPattern);
        Assert.Equal(new[] { 3, 9, 12 }, painted.Build.PaintColours.Take(3));
        Assert.Equal(new[] { 4, 5, 6 }, new[] { painted.Build.NoseDecal, painted.Build.TailDecal, painted.Build.WingDecal });

        // The unpainted plane's pattern 0, which a Devastator cannot wear, reads as stock paint.
        Assert.Equal(CustomPlaneDef.StockPattern, loaded.Planes[1].Build.PaintPattern);
        Assert.Equal(8, painted.ZoneDamage(ArmourZone.RightWing));
        Assert.Equal(PlaneParts.Engine, painted.DamagedParts);
        Assert.Equal(2, painted.Kills);
        Assert.Equal(300, loaded.Hold.RoundsOf(new AmmoLine(2, AmmoKind.DumDum)));
        Assert.Equal(4, loaded.Voyage.Shelf.RocketsOf("wep_05"));
        Assert.Equal(6, loaded.Voyage.Board.NextId);

        // Saving writes version 3, which reads back to the same crew, moored at the start port.
        string v3 = CareerStore.Serialize(loaded);
        Assert.StartsWith("{\n  \"version\": 3,", v3.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(v3, CareerStore.Serialize(CareerStore.Deserialize(v3)!));
        Assert.Equal(CareerPorts.Start, loaded.Voyage.Moored);
    }

    [Fact]
    public void Store_ReadsAMemberWithoutItsOptionalFields()
    {
        string v2 = CareerStore.Serialize(NewCareer(2));
        int at = v2.IndexOf("\"members\": [", StringComparison.Ordinal) + "\"members\": [".Length;
        string bare = v2.Insert(at, "{ \"id\": 9, \"name\": \"Ida Quill\", \"role\": \"Quartermaster\" }, ");

        var loaded = CareerStore.Deserialize(bare);

        Assert.NotNull(loaded);
        var quartermaster = loaded!.Hands.Crew[0];
        Assert.Equal(CrewRole.Quartermaster, quartermaster.Role);
        Assert.Equal(0, quartermaster.Skill);
        Assert.Equal(0, quartermaster.Wage);
    }

    [Fact]
    public void RecruitPool_IsPureInSeedAndWeekWithinTheTunes()
    {
        var tunes = CareerTunes.Default;
        var a = new RecruitPool();
        var b = new RecruitPool();
        a.Restock(Seed, 3, tunes);
        b.Restock(Seed, 3, tunes);
        Assert.Equal(DescribeAll(a.Candidates), DescribeAll(b.Candidates));
        b.Restock(Seed, 4, tunes);
        Assert.NotEqual(DescribeAll(a.Candidates), DescribeAll(b.Candidates));

        // Over many weeks every role turns up, each within the recruit band at its asking wage.
        var all = Enumerable.Range(0, 50).SelectMany(week =>
        {
            var pool = new RecruitPool();
            pool.Restock(Seed, week, tunes);
            Assert.Equal(tunes.RecruitPoolSize, pool.Candidates.Count);
            return pool.Candidates;
        }).ToList();
        Assert.Equal(
            new[] { CrewRole.Pilot, CrewRole.Mechanic, CrewRole.Quartermaster, CrewRole.Surgeon, CrewRole.Gunner, CrewRole.Navigator, CrewRole.RadioOperator },
            all.Select(c => c.Role).Distinct().OrderBy(r => r));
        Assert.All(all, c =>
        {
            Assert.Equal(-1, c.Id);
            if (c.IsPilot)
            {
                Assert.All(Enum.GetValues<PilotSkill>(), s => Assert.InRange(c[s], 1, 7));
                int asking = tunes.WageFor(c.Role, Enum.GetValues<PilotSkill>().Average(s => c[s]));
                Assert.Equal(c.Traits.HasFlag(PilotTraits.Greedy) ? (int)Math.Round(asking * tunes.GreedyWageFactor, MidpointRounding.AwayFromZero) : asking, c.Wage);
                Assert.InRange(Enum.GetValues<PilotTraits>().Count(t => t != PilotTraits.None && c.Traits.HasFlag(t)), 0, 2);
            }
            else
            {
                Assert.InRange(c.Skill, 1, 7);
                Assert.Equal(tunes.WageFor(c.Role, c.Skill), c.Wage);
                Assert.Equal(PilotTraits.None, c.Traits);
            }
        });
        Assert.Contains(all, c => c.Traits != PilotTraits.None);
        Assert.Contains(all, c => c.IsPilot && c.Traits == PilotTraits.None);
    }

    [Fact]
    public void Hire_EnlistsACandidateForItsFeeAndFireSparesTheCaptain()
    {
        var state = NewCareer(2);
        int cash = state.Ledger.Cash;
        int bill = state.Hands.WageBill;
        var candidate = state.Voyage.Recruits.Candidates[1];
        int fee = (int)Math.Round(candidate.Wage * state.Tunes.HireFeeWeeks, MidpointRounding.AwayFromZero);
        Assert.Equal(fee, state.Hands.HireFee(candidate));

        var hired = state.Hands.Hire(candidate);

        Assert.Same(candidate, hired);
        Assert.Equal(3, hired!.Id);
        Assert.DoesNotContain(candidate, state.Voyage.Recruits.Candidates);
        Assert.Equal(state.Tunes.RecruitPoolSize - 1, state.Voyage.Recruits.Candidates.Count);
        Assert.Equal(cash - fee, state.Ledger.Cash);
        Assert.Equal((LedgerCategory.Wages, -fee), (state.Ledger.Entries.Last().Category, state.Ledger.Entries.Last().Cash));
        Assert.Equal(bill + candidate.Wage, state.Hands.WageBill);
        Assert.Null(state.Hands.Hire(candidate));
        Assert.Null(state.Hands.Hire(new CrewMember("Walk In", CrewRole.Pilot)));

        Assert.True(state.Hands.Dismiss(hired.Id));
        Assert.False(state.Hands.Dismiss(state.Hands.Captain.Id));
        Assert.Equal(bill, state.Hands.WageBill);
        Assert.DoesNotContain(candidate, state.Voyage.Recruits.Candidates);
    }

    [Fact]
    public void Payday_ChargesTheWageBillAndRestocksThePool()
    {
        var state = NewCareer(2);
        state.Hands.Hire(state.Voyage.Recruits.Candidates[0]);
        state.Hands.Dismiss(state.Hands.Crew.First(c => c.Role == CrewRole.Mechanic).Id);
        int bill = state.Hands.WageBill;

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Wages && e.Cash == -bill);
        Assert.Equal(state.Tunes.RecruitPoolSize, state.Voyage.Recruits.Candidates.Count);
        Assert.Empty(state.Voyage.Recruits.HiredSlots);
    }

    [Fact]
    public void Store_KeepsAHiredCandidateOutOfTheSameWeeksPool()
    {
        var state = NewCareer(2);
        var candidate = state.Voyage.Recruits.Candidates[2];
        state.Hands.Hire(candidate);
        state.AdvanceDays(3);

        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(DescribeAll(state.Voyage.Recruits.Candidates), DescribeAll(loaded.Voyage.Recruits.Candidates));
        Assert.Equal(state.Tunes.RecruitPoolSize - 1, loaded.Voyage.Recruits.Candidates.Count);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // A save written without the field, as a version 1 file is, offers the whole pool.
        int at = text.IndexOf("\"recruits\"", StringComparison.Ordinal);
        int end = text.IndexOf("\"board\"", StringComparison.Ordinal);
        var bare = CareerStore.Deserialize(text.Remove(at, end - at))!;
        Assert.Equal(state.Tunes.RecruitPoolSize, bare.Voyage.Recruits.Candidates.Count);
    }

    [Fact]
    public void AwardExperience_CreditsTheSeatedPilotPerSortieAndKill()
    {
        var state = NewCareer(3);
        var captain = state.Hands.Captain;
        var (pilot, other) = (state.Hands.Crew[1], state.Hands.Crew[2]);
        var mechanic = state.Hands.Crew[3];
        var result = new SortieResult
        {
            PrimaryMet = true,
            Planes =
            {
                new PlaneReport { Plane = 0, Kills = 2 },
                new PlaneReport { Plane = 1, Kills = 3, Crashed = true },
                new PlaneReport { Plane = 2, Kills = 1 },
            },
        };

        // Plane 2 has no pilot named; the mechanic cannot be credited for a plane.
        state.Hands.AwardExperience(result, new Dictionary<int, int> { [0] = captain.Id, [1] = pilot.Id, [2] = 99 });
        state.Hands.AwardExperience(new SortieResult { PrimaryMet = false, Planes = { new PlaneReport { Plane = 2 } } }, new Dictionary<int, int> { [2] = mechanic.Id });

        // A crashed pilot still banks the sortie and the kills.
        Assert.Equal(state.Tunes.ExperiencePerSortie + (3 * state.Tunes.ExperiencePerKill), pilot.Experience);
        Assert.Equal((1, 3), (pilot.Sorties, pilot.Kills));
        Assert.Equal((0, 1, 2), (captain.Experience, captain.Sorties, captain.Kills));
        Assert.Equal((0, 0, 0), (other.Experience, other.Sorties, other.Kills));
        Assert.Equal((0, 0, 0), (mechanic.Experience, mechanic.Sorties, mechanic.Kills));
    }

    [Fact]
    public void ACrash_CountsOncePerLostPlane_SurvivesTheStore_AndAnOlderSaveReadsNone()
    {
        var state = NewCareer(3);
        var (captain, pilot) = (state.Hands.Captain, state.Hands.Crew[1]);

        // A relaunched captain loses both planes, one of them bailed out of: two crashes in one sortie. The pilot comes
        // home, then is lost on the next sortie.
        state.Hands.AwardExperience(new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Crashed = true, Bailed = true }, new PlaneReport { Plane = 1 }, new PlaneReport { Plane = 2, Crashed = true } } },
            new Dictionary<int, int> { [0] = captain.Id, [1] = pilot.Id, [2] = captain.Id });
        Assert.Equal((1, 2, 1, 0), (captain.Sorties, captain.Crashes, pilot.Sorties, pilot.Crashes));
        state.Hands.AwardExperience(new SortieResult { PrimaryMet = false, Planes = { new PlaneReport { Plane = 1, Crashed = true } } }, new Dictionary<int, int> { [1] = pilot.Id });
        Assert.Equal((2, 1), (pilot.Sorties, pilot.Crashes));

        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal((2, 1), (loaded.Hands.Captain.Crashes, loaded.Hands.Crew[1].Crashes));
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // A file written before crashes were counted reads none for anyone.
        var bare = System.Text.Json.Nodes.JsonNode.Parse(text)!;
        var members = bare["crew"]!["members"]!.AsArray();
        Assert.Equal(2, members.Count(m => m!.AsObject().Remove("crashes")));
        Assert.All(CareerStore.Deserialize(bare.ToJsonString())!.Hands.Crew, c => Assert.Equal(0, c.Crashes));
    }

    [Fact]
    public void CompleteSortie_CreditsEachReportsPilotAndKeepsThePairingThroughTheStore()
    {
        var state = NewCareer(3);
        var (captain, pilot) = (state.Hands.Captain, state.Hands.Crew[1]);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var result = new SortieResult
        {
            PrimaryMet = true,
            Planes =
            {
                new PlaneReport { Plane = 1, Pilot = captain.Id, Kills = 1 },
                new PlaneReport { Plane = 0, Pilot = pilot.Id, Kills = 2 },
                new PlaneReport { Plane = 2 },
            },
        };

        state.CompleteSortie(result);

        Assert.Equal((1, 1, 0), (captain.Sorties, captain.Kills, captain.Experience));
        Assert.Equal(state.Tunes.ExperiencePerSortie + (2 * state.Tunes.ExperiencePerKill), pilot.Experience);
        Assert.Equal(new Dictionary<string, int> { ["Plane 1"] = captain.Id, ["Plane 0"] = pilot.Id }, state.LastPairing);
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(state.LastPairing, loaded.LastPairing);
        Assert.Equal((1, 1), (loaded.Hands.Captain.Sorties, loaded.Hands.Captain.Kills));

        // A plane no longer in the gang drops its pairing from the save.
        state.Planes[1].Build.Name = "Sold";
        Assert.Equal(new Dictionary<string, int> { ["Plane 0"] = pilot.Id }, CareerStore.Deserialize(CareerStore.Serialize(state))!.LastPairing);

        // A file written before the pairing pairs nobody.
        var bare = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(state))!;
        Assert.True(bare["crew"]!.AsObject().Remove("pairing"));
        Assert.Empty(CareerStore.Deserialize(bare.ToJsonString())!.LastPairing);
    }

    [Fact]
    public void RaiseSkill_SpendsTheCurveAndRefusesTheCapAndTheShort()
    {
        var state = NewCareer(2);
        var pilot = state.Hands.Crew[1];
        int rating = pilot[PilotSkill.Gunnery];
        int cost = state.Tunes.SkillPointCosts[rating];
        pilot.Experience = cost - 1;

        Assert.False(state.Hands.RaiseSkill(pilot.Id, PilotSkill.Gunnery));
        pilot.Experience = cost + 5;
        Assert.True(state.Hands.RaiseSkill(pilot.Id, PilotSkill.Gunnery));
        Assert.Equal(rating + 1, pilot[PilotSkill.Gunnery]);
        Assert.Equal(5, pilot.Experience);

        // Each point dearer than the last, and none past the cap.
        Assert.True(state.Tunes.SkillPointCosts.Zip(state.Tunes.SkillPointCosts.Skip(1)).All(p => p.Second > p.First));
        Assert.Equal(CrewMember.MaxSkill, state.Tunes.SkillPointCosts.Count);
        pilot[PilotSkill.Nerve] = CrewMember.MaxSkill;
        pilot.Experience = 10_000;
        Assert.False(state.Hands.RaiseSkill(pilot.Id, PilotSkill.Nerve));
        Assert.Equal(10_000, pilot.Experience);

        // Neither the captain nor ground crew have skills to raise.
        state.Hands.Captain.Experience = 10_000;
        Assert.False(state.Hands.RaiseSkill(state.Hands.Captain.Id, PilotSkill.Gunnery));
        Assert.False(state.Hands.RaiseSkill(state.Hands.Crew[2].Id, PilotSkill.Gunnery));
        Assert.False(state.Hands.RaiseSkill(99, PilotSkill.Gunnery));
    }

    [Fact]
    public void RaiseSkill_RaisesTheWage_ByLessThanARecruitOfTheSameSkillsAsks()
    {
        var state = NewCareer(2);
        var pilot = state.Hands.Crew[1];
        int wage = pilot.Wage;
        pilot.Experience = 100_000;
        foreach (var skill in Enum.GetValues<PilotSkill>())
        {
            while (state.Hands.RaiseSkill(pilot.Id, skill))
            {
            }
        }

        int recruit = state.Tunes.WageFor(CrewRole.Pilot, CrewMember.MaxSkill);
        Assert.InRange(pilot.Wage, wage + 1, recruit - 1);
        // Each raise rounds its share of the step to the dollar.
        double share = wage + ((recruit - wage) * state.Tunes.RaiseWageShare);
        Assert.InRange(pilot.Wage, share - 20, share + 20);
    }

    [Fact]
    public void Hire_IsRefusedWhenCashCannotCoverTheFee()
    {
        var state = NewCareer(2);
        var candidate = state.Voyage.Recruits.Candidates[0];
        state.Ledger.TrySpend(state.Day, LedgerCategory.Upkeep, state.Ledger.Cash - state.Hands.HireFee(candidate) + 1, "spent");

        Assert.Null(state.Hands.Hire(candidate));
        Assert.Contains(candidate, state.Voyage.Recruits.Candidates);
        Assert.Equal(state.Hands.HireFee(candidate) - 1, state.Ledger.Cash);
    }

    private static string[] DescribeAll(IEnumerable<CrewMember> crew) =>
        crew.Select(c => $"{c.Name} {c.Role} {c.Wage} {c.Skill} {c.Traits} {string.Join(',', Enum.GetValues<PilotSkill>().Select(s => c[s]))}").ToArray();

    private static CareerState NewCareer(int planes) => CareerState.New("Crew Gang", Seed, Planes(planes));

    private static CustomPlaneDef[] Planes(int n) =>
        Enumerable.Range(0, n).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern }).ToArray();

    private static string[] Describe(CareerState state) => state.Hands.Crew
        .Select(c => $"{c.Id} {c.Name} {c.Role} {c.Wage} {c.Skill} {string.Join(',', Enum.GetValues<PilotSkill>().Select(s => c[s]))}")
        .ToArray();
}
