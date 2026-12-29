using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 A6: a bounty's or a duel's rolled ace, pure in the contract's seed on a stream of
/// its own. Its skills sit in the tunes' band. It flies an enemy airframe in a militia's paint.
/// Nothing is saved.</summary>
public class CareerAceTests
{
    private const int Seeds = 3000;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private static readonly AceNames Names = AceNames.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));

    [Fact]
    public void TheNamesFile_Loads_WithAboutThirtyOfEach()
    {
        Assert.InRange(Names.Nicknames.Count, 25, 40);
        Assert.InRange(Names.Surnames.Count, 25, 40);
        Assert.Equal(Names.Nicknames.Count, Names.Nicknames.Distinct().Count());
        Assert.Equal(Names.Surnames.Count, Names.Surnames.Distinct().Count());
        Assert.Equal(RolledAce.Unnamed, RolledAce.Roll(Contract(1, "C3"), AceNames.None, Tunes).Name);
    }

    [Fact]
    public void TheAce_IsPureInTheSeed_AndNoOtherFieldOfTheContract()
    {
        foreach (string world in CareerPorts.All.Select(p => p.World).Distinct())
        {
            var contract = Contract(77, world);
            var moved = contract with { Id = 9, Job = JobType.Strike, Threat = 5, Fee = 9000, OfferedOn = 40, ExpiresOn = 44, Terms = new Negotiation(1, 1, 0) };
            Assert.Equal(Key(RolledAce.Roll(contract, Names, Tunes)), Key(RolledAce.Roll(moved, Names, Tunes)));
        }

        Assert.NotEqual("mission", RolledAce.Stream);
        Assert.NotEqual(ContractModifiers.Stream, RolledAce.Stream);
    }

    [Fact]
    public void ManySeeds_GiveManyAces()
    {
        var aces = Contracts("C3").Select(c => RolledAce.Roll(c, Names, Tunes)).ToList();
        Assert.True(aces.Select(Key).Distinct().Count() > Seeds * 0.95);
        Assert.True(aces.Select(a => a.Name).Distinct().Count() > 300);
        Assert.Equal(Enumerable.Range(0, HangarEconomy.Airframes.Length), aces.Select(a => a.Airframe).Distinct().OrderBy(a => a));
        Assert.All(aces, a => Assert.Matches("^'[A-Za-z]+' [A-Za-z]+$", a.Name));
    }

    [Fact]
    public void SkillsAreInTheBand_AndTheNineStatsGoThroughSkillsOf()
    {
        var aces = Contracts("C4").Select(c => RolledAce.Roll(c, Names, Tunes)).ToList();
        Assert.All(aces, a => Assert.Equal(4, a.Skills.Count));
        Assert.All(aces.SelectMany(a => a.Skills), s => Assert.InRange(s, Tunes.AceSkill.Min, Tunes.AceSkill.Max));
        Assert.Equal(new[] { 7, 8, 9 }, aces.SelectMany(a => a.Skills).Distinct().OrderBy(s => s));

        double traited = aces.Count(a => a.Traits == Tunes.AceTrait) / (double)Seeds;
        Assert.InRange(traited, Tunes.AceTraitChance - 0.04, Tunes.AceTraitChance + 0.04);
        Assert.All(aces, a => Assert.True(a.Traits is PilotTraits.None or PilotTraits.Gunslinger));

        var gunslinger = aces.First(a => a.Traits == PilotTraits.Gunslinger);
        Assert.Equal(CareerSorties.SkillsOf(gunslinger.Pilot, Tunes), gunslinger.Stats(Tunes));
        // An ace keeps its four ratings (gunnery, airmanship, nerve, teamwork) and flies the nine stats they always fed.
        var stats = gunslinger.Stats(Tunes);
        Assert.Equal(Math.Min(9, gunslinger.Skills[0] + Tunes.GunslingerDeadEyeBonus), stats.DeadEye);
        Assert.Equal(Math.Min(9, gunslinger.Skills[0] + Tunes.GunslingerQuickDrawBonus), stats.QuickDraw);
        Assert.Equal(new int?[] { gunslinger.Skills[1], gunslinger.Skills[1], gunslinger.Skills[1] }, new[] { stats.NaturalTouch, stats.SteadyHand, stats.DareDevil });
        Assert.Equal(new int?[] { gunslinger.Skills[2], gunslinger.Skills[2], gunslinger.Skills[2] }, new[] { stats.SixthSense, stats.StunRecovery, stats.Constitution });
        Assert.Equal(Tunes.Crew.PilotTalker, stats.Talker);
    }

    [Fact]
    public void TheAirframeAndPaint_AreFromTheAllowedSets_InEveryWorld()
    {
        foreach (string world in CareerPorts.All.Select(p => p.World).Distinct())
        {
            foreach (var ace in Contracts(world).Take(500).Select(c => RolledAce.Roll(c, Names, Tunes)))
            {
                Assert.InRange(ace.Airframe, 0, HangarEconomy.Airframes.Length - 1);
                Assert.Equal(StockAirframes.Node(ace.Airframe), ace.Node);
                Assert.Contains(ace.Militia, RolledAce.MilitiasFlying(ace.Airframe));
                Assert.NotEqual(CSVM.Mech3.InstantAction.PlayerMilitia, ace.Militia);
                Assert.Equal((int)Math.Round(MissionGenerator.PlaneValue(ace.Airframe) * Tunes.Contracts.SkillFactors[^1]), ace.Value);
            }
        }

        Assert.All(Enumerable.Range(0, HangarEconomy.Airframes.Length), id => Assert.NotEmpty(RolledAce.MilitiasFlying(id)));
    }

    [Fact]
    public void TheAirframe_LeansToTheStrongerOnes()
    {
        var counts = Contracts("C3").Select(c => RolledAce.Roll(c, Names, Tunes).Airframe).GroupBy(a => a).ToDictionary(g => g.Key, g => g.Count());
        int strongest = Enumerable.Range(0, HangarEconomy.Airframes.Length).MaxBy(MissionGenerator.PlaneValue);
        int weakest = Enumerable.Range(0, HangarEconomy.Airframes.Length).MinBy(MissionGenerator.PlaneValue);
        Assert.True(counts[strongest] > counts[weakest]);
    }

    [Fact]
    public void AnAcceptedContract_SavesNoAce_AndRollsTheSameAfterALoad()
    {
        var planes = Enumerable.Range(0, 2).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern });
        var state = CareerState.New("Sky Gang", 0x4A_06, planes, Tunes);
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        var ace = RolledAce.Roll(contract, Names, Tunes);
        string text = CareerStore.Serialize(state);

        // The rivals' roster saves aces of its own, which may share the contract's ace's names.
        var saved = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        saved.Remove("rivals");
        Assert.DoesNotContain(ace.Name.Split(' ')[1], saved.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"ace", saved.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        var loaded = CareerStore.Deserialize(text)!.Jobs.ActiveContract!;
        Assert.Equal(Key(ace), Key(RolledAce.Roll(loaded, Names, Tunes)));
    }

    private static string Key(RolledAce a) => $"{a.Name}|{a.Airframe}|{a.Militia}|{string.Join(",", a.Skills)}|{a.Traits}|{a.Value}";

    private static IEnumerable<Contract> Contracts(string chapter) =>
        Enumerable.Range(1, Seeds).Select(s => Contract((ulong)s, chapter));

    private static Contract Contract(ulong seed, string chapter) =>
        new(1, JobType.Patrol, EmployerKind.Broker, 3, 2000, 1, 5, seed, chapter);
}
