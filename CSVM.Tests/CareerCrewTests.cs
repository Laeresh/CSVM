using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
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
        Assert.All(state.Hands.Crew, c => Assert.Matches(c.IsGroundCrew ? @"^\w+ \w+$" : @"^\w+ '\w+' \w+$", c.Name));
    }

    [Fact]
    public void RolledNames_NeverRepeatAGivenNameOrCallsign()
    {
        var tunes = CareerTunes.Default;
        var names = new List<string>();
        for (int n = 0; n < 40; n++)
        {
            names.Add(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(Seed, "test", n), (3, 3), tunes, taken: names).Name);
        }

        Assert.Equal(names.Count, names.Select(s => s.Split(' ')[0]).Distinct().Count());
        Assert.Equal(names.Count, names.Select(s => s.Split(' ')[1]).Distinct().Count());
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
        Assert.Equal(150, tunes.Crew.WageFor(CrewRole.Pilot, 0));
        Assert.Equal(900, tunes.Crew.WageFor(CrewRole.Pilot, 9));
        Assert.Equal(100, tunes.Crew.WageFor(CrewRole.Surgeon, 0));
        Assert.Equal(400, tunes.Crew.WageFor(CrewRole.Mechanic, 9));
        Assert.Equal(200, tunes.Crew.WageFor(CrewRole.Quartermaster, 3));
        Assert.Equal(0, tunes.Crew.WageFor(CrewRole.Captain, 9));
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
        pilot[PilotSkill.SixthSense] = 12;
        pilot[PilotSkill.Constitution] = -1;
        Assert.Equal(CrewMember.MaxSkill, pilot[PilotSkill.SixthSense]);
        Assert.Equal(0, pilot[PilotSkill.Constitution]);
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
            Assert.Equal(tunes.Crew.RecruitPoolSize, pool.Candidates.Count);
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
                int asking = tunes.Crew.WageFor(c.Role, Enum.GetValues<PilotSkill>().Average(s => c[s]));
                Assert.Equal(c.Traits.HasFlag(PilotTraits.Greedy) ? (int)Math.Round(asking * tunes.Crew.GreedyWageFactor, MidpointRounding.AwayFromZero) : asking, c.Wage);
                Assert.InRange(Enum.GetValues<PilotTraits>().Count(t => t != PilotTraits.None && c.Traits.HasFlag(t)), 0, 2);
            }
            else
            {
                Assert.InRange(c.Skill, 1, 7);
                Assert.Equal(tunes.Crew.WageFor(c.Role, c.Skill), c.Wage);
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
        int fee = (int)Math.Round(candidate.Wage * state.Tunes.Crew.HireFeeWeeks, MidpointRounding.AwayFromZero);
        Assert.Equal(fee, state.Hands.HireFee(candidate));

        var hired = state.Hands.Hire(candidate);

        Assert.Same(candidate, hired);
        Assert.Equal(3, hired!.Id);
        Assert.DoesNotContain(candidate, state.Voyage.Recruits.Candidates);
        Assert.Equal(state.Tunes.Crew.RecruitPoolSize - 1, state.Voyage.Recruits.Candidates.Count);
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
        Assert.Equal(state.Tunes.Crew.RecruitPoolSize, state.Voyage.Recruits.Candidates.Count);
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
        Assert.Equal(state.Tunes.Crew.RecruitPoolSize - 1, loaded.Voyage.Recruits.Candidates.Count);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // A save written without the field, as a version 1 file is, offers the whole pool.
        int at = text.IndexOf("\"recruits\"", StringComparison.Ordinal);
        int end = text.IndexOf("\"board\"", StringComparison.Ordinal);
        var bare = CareerStore.Deserialize(text.Remove(at, end - at))!;
        Assert.Equal(state.Tunes.Crew.RecruitPoolSize, bare.Voyage.Recruits.Candidates.Count);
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
        Assert.Equal(state.Tunes.Crew.ExperiencePerSortie + (3 * state.Tunes.Crew.ExperiencePerKill), Earned(pilot, state.Tunes));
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
        Assert.Equal(state.Tunes.Crew.ExperiencePerSortie + (2 * state.Tunes.Crew.ExperiencePerKill), Earned(pilot, state.Tunes));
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
    public void RaiseSkill_SpendsAStatPointAndRefusesTheCapAndNoPoints()
    {
        var state = NewCareer(2);
        var pilot = state.Hands.Crew[1];
        int rating = pilot[PilotSkill.DeadEye];

        Assert.Equal(0, pilot.StatPoints);
        Assert.False(state.Hands.RaiseSkill(pilot.Id, PilotSkill.DeadEye));
        pilot.StatPoints = 2;
        Assert.True(state.Hands.RaiseSkill(pilot.Id, PilotSkill.DeadEye));
        Assert.Equal(rating + 1, pilot[PilotSkill.DeadEye]);
        Assert.Equal(1, pilot.StatPoints);

        // None past the cap, and the point is kept.
        pilot[PilotSkill.SixthSense] = CrewMember.MaxSkill;
        Assert.False(state.Hands.RaiseSkill(pilot.Id, PilotSkill.SixthSense));
        Assert.Equal(1, pilot.StatPoints);

        // Neither the captain nor ground crew have stats to raise.
        state.Hands.Captain.StatPoints = 10;
        state.Hands.Crew[2].StatPoints = 10;
        Assert.False(state.Hands.RaiseSkill(state.Hands.Captain.Id, PilotSkill.DeadEye));
        Assert.False(state.Hands.RaiseSkill(state.Hands.Crew[2].Id, PilotSkill.DeadEye));
        Assert.False(state.Hands.RaiseSkill(99, PilotSkill.DeadEye));
    }

    [Fact]
    public void RaiseSkill_RaisesTheWage_ByLessThanARecruitOfTheSameSkillsAsks()
    {
        var state = NewCareer(2);
        var pilot = state.Hands.Crew[1];
        int wage = pilot.Wage;
        pilot.StatPoints = 1000;
        foreach (var skill in Enum.GetValues<PilotSkill>())
        {
            while (state.Hands.RaiseSkill(pilot.Id, skill))
            {
            }
        }

        int recruit = state.Tunes.Crew.WageFor(CrewRole.Pilot, CrewMember.MaxSkill);
        Assert.InRange(pilot.Wage, wage + 1, recruit - 1);
        // Each raise rounds its share of the step to the dollar.
        double share = wage + ((recruit - wage) * state.Tunes.Crew.RaiseWageShare);
        Assert.InRange(pilot.Wage, share - 20, share + 20);
    }

    [Fact]
    public void Experience_LevelsAPilot_EachLevelGivingItsPoints()
    {
        var tunes = CareerTunes.Default;
        var state = NewCareer(2);
        var pilot = state.Hands.Crew[1];
        int first = tunes.Crew.LevelExperience[0], second = tunes.Crew.LevelExperience[1];

        pilot.Experience = first - 1;
        pilot.LevelUp(tunes);
        Assert.Equal((0, first - 1, 0), (pilot.Level, pilot.Experience, pilot.StatPoints));

        // Two levels' worth at once makes two levels, the rest banked toward the third.
        pilot.Experience = first + second + 3;
        pilot.LevelUp(tunes);
        Assert.Equal((2, 3, 2 * tunes.Crew.StatPointsPerLevel), (pilot.Level, pilot.Experience, pilot.StatPoints));
        Assert.Equal(tunes.Crew.LevelExperience[2], pilot.NextLevelCost(tunes));

        // Past the list every level costs its last entry.
        pilot.Level = 50;
        Assert.Equal(tunes.Crew.LevelExperience[^1], pilot.NextLevelCost(tunes));
        Assert.True(tunes.Crew.LevelExperience.Zip(tunes.Crew.LevelExperience.Skip(1)).All(p => p.Second > p.First));

        // A sortie's experience levels the pilot it credits, and ground crew never level.
        var fresh = NewCareer(2);
        var flier = fresh.Hands.Crew[1];
        flier.Experience = first - tunes.Crew.ExperiencePerSortie;
        fresh.Hands.AwardExperience(new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 1 } } }, new Dictionary<int, int> { [1] = flier.Id });
        Assert.Equal((1, 0, tunes.Crew.StatPointsPerLevel), (flier.Level, flier.Experience, flier.StatPoints));
        var mechanic = fresh.Hands.Crew[2];
        mechanic.Experience = 10_000;
        mechanic.LevelUp(tunes);
        Assert.Equal(0, mechanic.Level);
    }

    [Fact]
    public void HiddenStats_AreRolledOnceAtEnlistment_Saved_AndNeverChanged()
    {
        var tunes = CareerTunes.Default;
        var state = NewCareer(3);
        var pilot = state.Hands.Crew[1];
        var hidden = pilot.Hidden!.Value;
        Assert.All(new[] { hidden.DareDevil, hidden.StunRecovery, hidden.Talker }, h => Assert.InRange(h, tunes.Crew.HiddenStat.Min, tunes.Crew.HiddenStat.Max));
        Assert.Null(state.Hands.Captain.Hidden);
        Assert.Null(state.Hands.Crew[3].Hidden);

        // Pure in the career's seed and the crew id, on their own stream.
        var dice = CareerDice.For(Seed, CrewMember.HiddenStream, pilot.Id);
        Assert.Equal(new HiddenStats(dice.Range(0, 3, 7), dice.Range(1, 3, 7), dice.Range(2, 3, 7)), hidden);
        Assert.Equal(hidden, NewCareer(3).Hands.Crew[1].Hidden);

        // Growth and a second roll leave them be.
        pilot.Experience = 10_000;
        pilot.LevelUp(tunes);
        while (state.Hands.RaiseSkill(pilot.Id, PilotSkill.Constitution) || state.Hands.RaiseSkill(pilot.Id, PilotSkill.NaturalTouch))
        {
        }

        pilot.RollHidden(Seed + 1, tunes);
        Assert.Equal(hidden, pilot.Hidden);

        // The store keeps them, the level and the points.
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!.Hands.Crew[1];
        Assert.Equal((hidden, pilot.Level, pilot.StatPoints, pilot.Experience), (loaded.Hidden!.Value, loaded.Level, loaded.StatPoints, loaded.Experience));
        Assert.Equal(Enum.GetValues<PilotSkill>().Select(s => pilot[s]), Enum.GetValues<PilotSkill>().Select(s => loaded[s]));
    }

    [Fact]
    public void SkillsOf_SetsEachTabletopStatsAiStat_AndTheHiddenThree()
    {
        var tunes = CareerTunes.Default;
        var pilot = new CareerPilotSpec(4, new[] { 1, 2, 3, 4, 5, 6 }, 0, Hidden: new HiddenStats(7, 8, 9));
        var stats = CareerSorties.SkillsOf(pilot, tunes);
        Assert.Equal(
            new int?[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 },
            new[] { stats.Constitution, stats.QuickDraw, stats.DeadEye, stats.SteadyHand, stats.NaturalTouch, stats.SixthSense, stats.DareDevil, stats.StunRecovery, stats.Talker });

        // A Gunslinger's bonus lands on DeadEye and QuickDraw only, capped at 9.
        var gunslinger = CareerSorties.SkillsOf(pilot with { Skills = new[] { 1, 8, 3, 4, 5, 6 }, Traits = (int)PilotTraits.Gunslinger }, tunes);
        Assert.Equal((9, 3 + tunes.GunslingerDeadEyeBonus, 1), (gunslinger.QuickDraw!.Value, gunslinger.DeadEye!.Value, gunslinger.Constitution!.Value));

        // A pilot without hidden stats, a rolled ace, flies them from its SteadyHand, Constitution and the tunes' Talker.
        var ace = CareerSorties.SkillsOf(pilot with { Hidden = null }, tunes);
        Assert.Equal((4, 1, tunes.Crew.PilotTalker), (ace.DareDevil!.Value, ace.StunRecovery!.Value, ace.Talker!.Value));

        // A crew pilot's seat carries its six stats and its hidden three.
        var crew = NewCareer(2).Hands.Crew[1];
        var seat = SortieOrder.PilotOf(crew);
        Assert.Equal(crew.Hidden, seat.Hidden);
        Assert.Equal(crew.Hidden!.Value.Talker, CareerSorties.SkillsOf(seat, tunes).Talker);
    }

    [Fact]
    public void Store_ConvertsAPilotSavedWithTheFourSkills()
    {
        var tunes = CareerTunes.Default;
        var state = NewCareer(2);
        var node = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(state))!;
        var member = node["crew"]!["members"]!.AsArray().First(m => (string?)m!["role"] == "Pilot")!.AsObject();
        int id = (int)member["id"]!;
        member["skills"] = new System.Text.Json.Nodes.JsonArray(7, 3, 5, 9);
        member["experience"] = tunes.Crew.LevelExperience[0] + 40;
        member.Remove("hidden");
        member.Remove("level");
        member.Remove("points");
        string old = node.ToJsonString();

        var loaded = CareerStore.Deserialize(old)!.Hands.Crew.First(c => c.Id == id);

        // Gunnery to QuickDraw and DeadEye, airmanship to SteadyHand and NaturalTouch, nerve to Constitution and
        // SixthSense. Airmanship, nerve and teamwork stay the hidden DareDevil, StunRecovery and Talker they were.
        Assert.Equal(new[] { 5, 7, 7, 3, 3, 5 }, Enum.GetValues<PilotSkill>().Select(s => loaded[s]));
        Assert.Equal(new HiddenStats(3, 5, 9), loaded.Hidden);

        // The AI flies the nine stats the four gave, and orders keep their delay.
        var ai = CareerSorties.SkillsOf(SortieOrder.PilotOf(loaded, tunes), tunes);
        Assert.Equal(
            new int?[] { 7, 7, 3, 3, 3, 5, 5, 5 },
            new[] { ai.DeadEye, ai.QuickDraw, ai.NaturalTouch, ai.SteadyHand, ai.DareDevil, ai.SixthSense, ai.StunRecovery, ai.Constitution });
        Assert.Equal(9, ai.Talker);

        // Banked experience counts toward the first level and buys no level or point.
        Assert.Equal((0, tunes.Crew.LevelExperience[0] - 1, 0), (loaded.Level, loaded.Experience, loaded.StatPoints));

        // Every load of the old file agrees, and the converted pilot saves in the new shape.
        Assert.Equal(CareerStore.Serialize(CareerStore.Deserialize(old)!), CareerStore.Serialize(CareerStore.Deserialize(old)!));
        var resaved = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(CareerStore.Deserialize(old)!))!["crew"]!["members"]!.AsArray().First(m => (int)m!["id"]! == id)!;
        Assert.Equal(6, resaved["skills"]!.AsArray().Count);
        Assert.Equal(3, resaved["hidden"]!.AsArray().Count);
    }

    [Fact]
    public void Store_KeepsALevelledPilotsExperience_PastHisNextLevelsCost()
    {
        // As a load after the level costs were lowered: only a save from before levels is clamped.
        var tunes = CareerTunes.Default;
        var node = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(NewCareer(2)))!;
        var member = node["crew"]!["members"]!.AsArray().First(m => (string?)m!["role"] == "Pilot")!.AsObject();
        int id = (int)member["id"]!;
        int banked = tunes.Crew.LevelExperience[2] + 40;
        member["level"] = 2;
        member["experience"] = banked;

        var loaded = CareerStore.Deserialize(node.ToJsonString())!.Hands.Crew.First(c => c.Id == id);
        Assert.Equal((2, banked), (loaded.Level, loaded.Experience));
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

    // The experience a pilot has earned: what its levels cost, plus what it banks toward the next.
    private static int Earned(CrewMember pilot, CareerTunes tunes) => pilot.Experience + Enumerable.Range(0, pilot.Level).Sum(l => tunes.Crew.LevelExperience[Math.Min(l, tunes.Crew.LevelExperience.Count - 1)]);

    private static CareerState NewCareer(int planes) => CareerState.New("Crew Gang", Seed, Planes(planes));

    private static CustomPlaneDef[] Planes(int n) =>
        Enumerable.Range(0, n).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern }).ToArray();

    private static string[] Describe(CareerState state) => state.Hands.Crew
        .Select(c => $"{c.Id} {c.Name} {c.Role} {c.Wage} {c.Skill} {string.Join(',', Enum.GetValues<PilotSkill>().Select(s => c[s]))}")
        .ToArray();
}
