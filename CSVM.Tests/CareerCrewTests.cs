using System;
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

        Assert.Equal(new[] { CrewRole.Captain, CrewRole.Pilot, CrewRole.Pilot, CrewRole.Mechanic }, state.Crew.Select(c => c.Role));
        Assert.Equal(new[] { 0, 1, 2, 3 }, state.Crew.Select(c => c.Id));
        Assert.Equal(4, state.NextCrewId);
        Assert.Same(state.Crew[0], state.Captain);
        Assert.Equal(0, state.Captain.Wage);
        Assert.All(state.Crew.Where(c => c.IsPilot), p =>
        {
            Assert.All(Enum.GetValues<PilotSkill>(), s => Assert.InRange(p[s], 3, 4));
            Assert.InRange(p.Wage, 400, 484);
            Assert.True(p.IsFit);
        });
        Assert.InRange(state.Crew[3].Skill, 3, 4);
        Assert.Equal(state.Crew.Sum(c => c.Wage), state.WageBill);
        Assert.All(state.Crew, c => Assert.Matches(@"^\w+ \w+$", c.Name));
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
        int captain = state.Captain.Id;
        int pilot = state.Crew[1].Id;
        Assert.True(state.Dismiss(pilot));
        Assert.False(state.Dismiss(captain));

        var hired = state.Enlist(CrewMember.Roll(CrewRole.Surgeon, CareerDice.For(Seed, "test"), (5, 5), state.Tunes));

        Assert.Equal(3, hired.Id);
        Assert.Equal(5, hired.Skill);
        Assert.Throws<InvalidOperationException>(() => state.Enlist(hired));
        Assert.Throws<InvalidOperationException>(() => state.Enlist(new CrewMember("Second", CrewRole.Captain)));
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
        Assert.Equal(8, painted.ZoneDamage(ArmourZone.RightWing));
        Assert.Equal(PlaneParts.Engine, painted.DamagedParts);
        Assert.Equal(2, painted.Kills);
        Assert.Equal(300, loaded.Hold.RoundsOf(new AmmoLine(2, AmmoKind.DumDum)));
        Assert.Equal(4, loaded.Shelf.RocketsOf("wep_05"));
        Assert.Equal(6, loaded.Board.NextId);

        // Saving writes version 2, which reads back to the same crew.
        string v2 = CareerStore.Serialize(loaded);
        Assert.StartsWith("{\n  \"version\": 2,", v2.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(v2, CareerStore.Serialize(CareerStore.Deserialize(v2)!));
    }

    [Fact]
    public void Store_ReadsAMemberWithoutItsOptionalFields()
    {
        string v2 = CareerStore.Serialize(NewCareer(2));
        int at = v2.IndexOf("\"members\": [", StringComparison.Ordinal) + "\"members\": [".Length;
        string bare = v2.Insert(at, "{ \"id\": 9, \"name\": \"Ida Quill\", \"role\": \"Quartermaster\" }, ");

        var loaded = CareerStore.Deserialize(bare);

        Assert.NotNull(loaded);
        var quartermaster = loaded!.Crew[0];
        Assert.Equal(CrewRole.Quartermaster, quartermaster.Role);
        Assert.Equal(0, quartermaster.Skill);
        Assert.Equal(0, quartermaster.Wage);
    }

    private static CareerState NewCareer(int planes) => CareerState.New("Crew Gang", Seed, Planes(planes));

    private static CustomPlaneDef[] Planes(int n) =>
        Enumerable.Range(0, n).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1 }).ToArray();

    private static string[] Describe(CareerState state) => state.Crew
        .Select(c => $"{c.Id} {c.Name} {c.Role} {c.Wage} {c.Skill} {string.Join(',', Enum.GetValues<PilotSkill>().Select(s => c[s]))}")
        .ToArray();
}
