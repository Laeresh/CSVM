using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The brig: a prize's captives fill it pilots first up to its cap, the rest released.
/// Each is ransomed at a port on the Ransom line, recruited into the crew or released for standing. The brig
/// survives the store, an older save loads it empty, and a captive's name and recruit are pure in its seed.</summary>
public class CareerBrigTests
{
    private const ulong Seed = 0xA5;

    [Fact]
    public void Captives_FillTheBrigPilotsFirst_AndTheRestAreReleased()
    {
        var state = Gang();
        Assert.Equal(2, state.Zeppelin.BrigCap);

        var outcome = Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 3), new CapturedPrize(PrizeKind.Transport, "cargozep2", 2)).Captives!;

        Assert.Equal(2, outcome.Held.Count);
        Assert.All(outcome.Held, c => Assert.Equal(CaptiveRank.Pilot, c.Rank));
        Assert.Equal(outcome.Held, state.Spoils.Captives);
        Assert.Equal(3, outcome.Released.Count);
        Assert.All(outcome.Released, c => Assert.Equal(CaptiveRank.Crew, c.Rank));

        // A full brig releases every new captive and blocks no contract.
        var next = Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 1)).Captives!;
        Assert.Empty(next.Held);
        Assert.Single(next.Released);
        Assert.Equal(2, state.Spoils.Captives.Count);
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
    }

    [Fact]
    public void ACaptive_IsRansomedAtThePort_OnTheRansomLine()
    {
        var state = Gang();
        int threat = state.Voyage.Board.Offers[0].Threat;
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 2));
        Assert.Equal(2000 * threat, state.Spoils.Captives[0].Ransom);
        Assert.Equal(500 * threat, state.Spoils.Captives[1].Ransom);
        int cash = state.Ledger.Cash;

        Assert.False(state.Spoils.RansomCaptive(2));
        Assert.True(state.Spoils.RansomCaptive(1));

        Assert.Equal(cash + (500 * threat), state.Ledger.Cash);
        Assert.Equal(LedgerCategory.Ransom, state.Ledger.Entries[^1].Category);
        Assert.Equal(CaptiveRank.Pilot, Assert.Single(state.Spoils.Captives).Rank);
    }

    [Fact]
    public void TheStore_KeepsTheBrig()
    {
        var state = Gang();
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 2));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(state.Spoils.Captives, loaded.Spoils.Captives);
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    [Fact]
    public void AnOlderSave_LoadsWithAnEmptyBrig()
    {
        string text = CareerStore.Serialize(Gang());
        Assert.DoesNotContain("\"brig\"", text, System.StringComparison.Ordinal);

        Assert.Empty(CareerStore.Deserialize(text)!.Spoils.Captives);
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

    [Fact]
    public void ACaptive_FlewForTheContractsTarget_AndAnOlderSavesCaptiveHasNoFaction_ButIsRansomed()
    {
        var state = Gang();
        string target = state.Voyage.Board.Offers[0].TargetFaction!;
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 2));
        Assert.All(state.Spoils.Captives, c => Assert.Equal(target, c.Faction));
        Assert.Equal(state.Spoils.Captives, CareerStore.Deserialize(CareerStore.Serialize(state))!.Spoils.Captives);

        var root = JsonNode.Parse(CareerStore.Serialize(state))!;
        foreach (var captive in root["brig"]!.AsArray())
        {
            captive!.AsObject().Remove("faction");
        }

        var older = CareerStore.Deserialize(root.ToJsonString())!;
        Assert.All(older.Spoils.Captives, c => Assert.Null(c.Faction));
        int cash = older.Ledger.Cash;
        Assert.True(older.Spoils.RansomCaptive(0));
        Assert.Equal(cash + state.Spoils.Captives[0].Ransom, older.Ledger.Cash);
        var standing = older.Standing.All.ToList();
        Assert.True(older.Spoils.ReleaseCaptive(0));
        Assert.Equal(standing, older.Standing.All);
    }

    [Fact]
    public void ARecruit_IsPureInTheCaptivesSeed_PilotsFly_CrewWorkTheGround_AtALowMorale()
    {
        var state = Gang();
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 2));
        var (pilot, crew) = (state.Spoils.Captives[0], state.Spoils.Captives[1]);
        var names = AceNames.Shipped;
        Assert.Equal(Describe(pilot.Recruit(null, names, state.Tunes)), Describe(pilot.Recruit(null, names, state.Tunes)));
        int wages = state.Hands.Crew.Count;

        var flier = state.Spoils.RecruitCaptive(0)!;
        var hand = state.Spoils.RecruitCaptive(0)!;

        Assert.Equal(Describe(pilot.Recruit(null, names, state.Tunes)), Describe(flier));
        Assert.Equal(Describe(crew.Recruit(null, names, state.Tunes)), Describe(hand));
        Assert.Equal((CrewRole.Pilot, pilot.Name(names)), (flier.Role, flier.Name));
        Assert.True(hand.IsGroundCrew);
        Assert.All(new[] { flier, hand }, m => Assert.Equal(state.Tunes.CaptiveRecruitMorale, m.Morale));
        Assert.Equal(wages + 2, state.Hands.Crew.Count);
        Assert.Empty(state.Spoils.Captives);
        Assert.True(Enumerable.Range(0, 40).Select(i => Captive.Roll(Seed, 3, 0, 1 + i, 1, state.Tunes).Recruit(null, names, state.Tunes).Role).Distinct().Count() > 3);
    }

    [Fact]
    public void ARecruit_IsRefused_WithTheQuartersFull_OrTheCareerFinished()
    {
        var state = Gang();
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 1));
        while (!state.Hands.QuartersFull)
        {
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Mechanic, CareerDice.For(Seed, "test", state.Hands.Crew.Count), (1, 1), state.Tunes));
        }

        Assert.Null(state.Spoils.RecruitCaptive(0));
        Assert.Single(state.Spoils.Captives);

        var finished = Gang();
        Fly(finished, new CapturedPrize(PrizeKind.Transport, "cargozep1", 1));
        finished.Finished = true;
        Assert.Null(finished.Spoils.RecruitCaptive(0));
        Assert.False(finished.Spoils.ReleaseCaptive(0));
        Assert.Single(finished.Spoils.Captives);
        Assert.Null(Gang().Spoils.RecruitCaptive(0));
    }

    [Fact]
    public void ARelease_RaisesTheFactionsStanding_AndTheGangsFame()
    {
        var state = Gang();
        Fly(state, new CapturedPrize(PrizeKind.Transport, "cargozep1", 1));
        var captive = state.Spoils.Captives[0];
        var (standing, fame) = (state.Standing.Of(captive.Faction), state.Notoriety.Fame);

        Assert.False(state.Spoils.ReleaseCaptive(1));
        Assert.True(state.Spoils.ReleaseCaptive(0));

        Assert.Equal(standing + state.Tunes.Market.CaptiveReleaseStanding, state.Standing.Of(captive.Faction));
        Assert.Equal(fame + state.Tunes.Market.CaptiveReleaseFame, state.Notoriety.Fame);
        Assert.Empty(state.Spoils.Captives);
    }

    [Fact]
    public void ACapturedAce_Recruited_DefectsAsAnAceOfAnotherGang_AndItsGangsGrudgeRises()
    {
        var state = Gang();
        var ace = state.Rivals.Aces.First(x => !x.Leader);
        var rival = state.Rivals.Of(ace.Gang)!;
        state.SettleAce(ace.Id, downed: true, bailed: true, threat: 1);
        Assert.Equal(ace.Gang, state.Spoils.Captives[0].Faction);
        int grudge = rival.Grudge;

        var member = state.Spoils.RecruitCaptive(0)!;

        Assert.Equal(AceState.Defected, ace.State);
        Assert.Equal((CrewRole.Pilot, ace.Name, ace.Gang), (member.Role, member.Name, member.Rival));
        Assert.True(member.Traits.HasFlag(PilotTraits.RivalAce | ace.Traits));
        Assert.Equal(CrewMember.FromFour(ace.Skills), Enum.GetValues<PilotSkill>().Select(s => member[s]));
        Assert.Equal(grudge + state.Tunes.Market.CaptiveRecruitGrudge, rival.Grudge);
        Assert.Equal(AceState.Defected, CareerStore.Deserialize(CareerStore.Serialize(state))!.Rivals.Ace(ace.Id)!.State);
    }

    [Fact]
    public void ARivalAcesTraits_ReadAsWords_OnItsFile()
    {
        var ace = new CrewMember("Ida Quill", CrewRole.Pilot) { Wage = 500, Traits = PilotTraits.Greedy | PilotTraits.RivalAce };
        Assert.Equal("Pilot, $500 a week", CSVM.UI.Menu.Original.CareerCrewContent.RecruitLines(ace)[0]);
        Assert.Equal(new[] { "Greedy", "Rival ace" }, CSVM.UI.Menu.Original.CareerCrewContent.TraitsOf(ace.Traits).Select(t => CSVM.UI.Menu.Original.CareerWords.Words(t)));
    }

    [Fact]
    public void ACapturedAce_ReleasedOrRansomed_GoesBackToItsGang()
    {
        var state = Gang();
        var aces = state.Rivals.Aces.Where(x => !x.Leader).Take(2).ToList();
        var rival = state.Rivals.Of(aces[0].Gang)!;
        foreach (var ace in aces)
        {
            state.SettleAce(ace.Id, downed: true, bailed: true, threat: 1);
            ace.Grudge = true;
        }

        int grudge = rival.Grudge;
        Assert.True(state.Spoils.ReleaseCaptive(0));
        Assert.Equal((AceState.Active, false), (aces[0].State, aces[0].Grudge));
        Assert.Equal(Math.Max(0, grudge - state.Tunes.Market.CaptiveReleaseGrudgeCut), rival.Grudge);

        Assert.True(state.Spoils.RansomCaptive(0));
        Assert.Equal((AceState.Active, true), (aces[1].State, aces[1].Grudge));
    }

    private static string Describe(CrewMember m) =>
        $"{m.Name} {m.Role} {m.Skill} {string.Join(",", Enum.GetValues<PilotSkill>().Select(s => m[s]))} {m.Wage} {m.Morale} {m.Traits}";

    private static SortieOutcome Fly(CareerState state, params CapturedPrize[] prizes)
    {
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        return state.CompleteSortie(new SortieResult { PrimaryMet = false, Prizes = prizes.ToList() });
    }

    private static CareerState Gang()
    {
        var builds = Enumerable.Range(0, 2).Select(i =>
            new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Brig Gang", Seed, builds, new CareerTunes { Market = new() { FittedPlaneChance = 0 }, StartingWear = 0 });
    }
}
