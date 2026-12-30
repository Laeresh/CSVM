using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 B15, engine-free. The board offers the bounty and the duel on every world at
/// their fee factors. The generator places the contract's ace with its escort or alone, its value in
/// the budget, pure in the seed.</summary>
public class CareerBountyDuelTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Fact]
    public void EveryPortsBoard_OffersABountyAndADuel_AtTheirFeeFactors()
    {
        foreach (var port in CareerPorts.All)
        {
            var board = new ContractBoard(port);
            var offers = new List<Contract>();
            for (int day = 1; day <= 200; day++)
            {
                board.Refresh(5, day, Tunes);
                offers.AddRange(board.Offers);
            }

            Assert.Contains(offers, o => o.Job == JobType.Bounty);
            Assert.Contains(offers, o => o.Job == JobType.Duel);
            Assert.All(offers, o =>
            {
                var (min, max) = Tunes.Contracts.FeeBand(o.Threat);
                double factor = Tunes.Contracts.FeeFactor(o.Job);
                Assert.InRange(o.Fee, (min * factor) - 100, (max * factor) + 100);
                Assert.Equal(0, o.Fee % 100);
            });
        }
    }

    [Fact]
    public void TheFeeFactors_PayADuelMostAndLeaveTheOldJobsAlone()
    {
        Assert.Equal((1.0, 1.0, 1.1, 1.2), (Tunes.Contracts.FeeFactor(JobType.Patrol), Tunes.Contracts.FeeFactor(JobType.Strike), Tunes.Contracts.FeeFactor(JobType.Bounty), Tunes.Contracts.FeeFactor(JobType.Duel)));
    }

    /// <summary>The suites' <c>--career-seed=</c> pins on Hawaii, each flying the job its suite needs.</summary>
    [Theory]
    [InlineData(14136UL, JobType.Patrol)]
    [InlineData(10UL, JobType.Patrol)]
    [InlineData(70UL, JobType.Strike)]
    [InlineData(3UL, JobType.Bounty)]
    [InlineData(129UL, JobType.Duel)]
    public void ThePinnedSeeds_FlyTheirSuitesJob(ulong seed, JobType job)
    {
        Assert.Equal(job, ContractBoard.FirstOffer(seed).Job);
    }

    [Fact]
    public void ABounty_PutsTheAceAtTheHeadOfItsEscort_ItsValueInTheBudget()
    {
        for (ulong seed = 1; seed <= 60; seed++)
        {
            for (int threat = 1; threat <= 5; threat++)
            {
                var contract = Contract(JobType.Bounty, threat, seed);
                var spec = MissionGenerator.Generate(contract, Catalogue(), 1)!;
                var ace = RolledAce.Roll(contract, AceNames.None, Tunes);
                var flown = Assert.Single(spec.Enemies, e => e.Ace);

                Assert.Equal((ace.Airframe, ace.Value, SkillTier.Ace, EnemyWave.Initial), (flown.Airframe, flown.Value, flown.Skill, flown.Wave));
                Assert.Equal(spec.Enemies[0], flown);
                Assert.Equal(spec.Route, flown.Route);
                Assert.Equal((ace.Name, ace.Airframe, ace.Militia), (spec.Ace!.Name, spec.Ace.Airframe, spec.Ace.Militia));
                Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);
                Assert.Equal(new MissionObjective(ObjectiveKind.DestroyAce, true), spec.Objectives[0]);
                Assert.Single(spec.Objectives, o => o.Primary);

                // The escort spends only what the ace left.
                int escort = spec.Spent - ace.Value;
                Assert.True(escort <= Math.Max(0, spec.Budget - ace.Value), $"seed {seed} threat {threat}: escort {escort} over {spec.Budget - ace.Value}");
            }
        }
    }

    [Fact]
    public void ADuel_IsTheAceAlone_TwoKilometresAheadHeadOn_WithNoWingmen()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var contract = Contract(JobType.Duel, 3, seed);
            var spec = MissionGenerator.Generate(contract, Catalogue(), 3)!;
            var ace = Assert.Single(spec.Enemies);

            Assert.True(ace.Ace);
            Assert.Equal(0, spec.WingmanSeats);
            Assert.Equal(RolledAce.Roll(contract, AceNames.None, Tunes).Value, spec.Spent);
            Assert.Equal(new[] { new MissionObjective(ObjectiveKind.DestroyAce, true) }, spec.Objectives);
            Assert.Equal(spec.PlayerStart.Y, ace.Position.Y);
            Assert.Equal(Tunes.Contracts.DuelDistance, spec.PlayerStart.DistanceTo(ace.Position), 1);

            var captainFwd = new SpawnPoint(spec.PlayerStart, spec.PlayerHeadingDeg).Forward;
            var aceFwd = new SpawnPoint(ace.Position, ace.HeadingDeg).Forward;
            var toAce = (ace.Position - spec.PlayerStart).Normalized();
            Assert.True(captainFwd.Dot(toAce) > 0.999f, $"seed {seed}: the captain faces the ace");
            Assert.True(aceFwd.Dot(-toAce) > 0.999f, $"seed {seed}: the ace faces the captain");
        }
    }

    [Fact]
    public void ACoopDuel_RollsOneAcePerHuman_EachHeadOnTwoKilometresFromItsOwn()
    {
        var names = new AceNames(new[] { "Red", "Blue", "Grey", "Black", "Gold" }, new[] { "Smith", "Jones", "Brown", "Clark" });
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var contract = Contract(JobType.Duel, 3, seed);
            var solo = MissionGenerator.Generate(contract, Catalogue(), 3, aces: names)!;
            var spec = MissionGenerator.Generate(contract, Catalogue(), 3, aces: names, guests: 2)!;

            Assert.Equal(2, spec.WingmanSeats);
            Assert.Equal(3, spec.Enemies.Count(e => e.Ace));
            Assert.Equal(solo.Enemies[0], spec.Enemies[0]);
            Assert.Equal((solo.PlayerStart, solo.Ace!.Name), (spec.PlayerStart, spec.Ace!.Name));
            Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);
            Assert.Equal(3, spec.GuestAces.Select(a => a.Name).Append(spec.Ace.Name).Distinct().Count());
            Assert.Equal(spec.GuestAces.Select(a => (a.Name, a.Airframe)), MissionGenerator.Generate(contract, Catalogue(), 3, aces: names, guests: 2)!.GuestAces.Select(a => (a.Name, a.Airframe)));

            // Each guest starts in its wingman slot off the captain (CareerDirector.SeatStarts) and its ace waits dead ahead.
            var start = new SpawnPoint(spec.PlayerStart, spec.PlayerHeadingDeg);
            for (int g = 0; g < 2; g++)
            {
                var slot = Session.InstantAction.InstantActionRuntime.WingmanSlotFor(g);
                var human = slot.Off(start.Position, start.Forward);
                var ace = Assert.Single(spec.Enemies, e => e.GuestAce == g);
                Assert.True(ace.Ace);
                Assert.Equal((SkillTier.Ace, spec.GuestAces[g].Airframe, spec.GuestAces[g].Value), (ace.Skill, ace.Airframe, ace.Value));
                Assert.All(spec.GuestAces[g].Skills, s => Assert.InRange(s, Tunes.AceSkill.Min, Tunes.AceSkill.Max));
                Assert.Equal(Tunes.Contracts.DuelDistance, human.DistanceTo(ace.Position), 1);
                Assert.True(start.Forward.Dot((ace.Position - human).Normalized()) > 0.999f, $"seed {seed}: guest {g} faces its ace");
                Assert.True(new SpawnPoint(ace.Position, ace.HeadingDeg).Forward.Dot((human - ace.Position).Normalized()) > 0.999f, $"seed {seed}: ace {g} faces its guest");
            }
        }
    }

    [Fact]
    public void EachCoopGuest_AddsHalfTheBudget_ToAGeneratedContract_NeverToADuelOrTheSalvage()
    {
        foreach (var job in new[] { JobType.Patrol, JobType.Bounty })
        {
            var contract = Contract(job, 4, 42);
            var today = MissionGenerator.Generate(contract, Catalogue(), 3)!;
            var solo = MissionGenerator.Generate(contract, Catalogue(), 3, guests: 0)!;
            Assert.Equal(today.Enemies, solo.Enemies);
            Assert.Equal((today.Budget, today.Spent), (solo.Budget, solo.Spent));
            Assert.Equal(4 * Tunes.Contracts.BudgetPerSkull, solo.Budget);

            var one = MissionGenerator.Generate(contract, Catalogue(), 3, guests: 1)!;
            var two = MissionGenerator.Generate(contract, Catalogue(), 3, guests: 2)!;
            Assert.Equal((6 * Tunes.Contracts.BudgetPerSkull, 8 * Tunes.Contracts.BudgetPerSkull), (one.Budget, two.Budget));
            Assert.True(two.Spent > solo.Spent, $"{job}: two guests meet more opposition");
            Assert.Equal(two.Enemies, MissionGenerator.Generate(contract, Catalogue(), 3, guests: 2)!.Enemies);

            // Salvage picks come from the contract's skulls, which the guests leave alone.
            Assert.All(new[] { one, two }, s => Assert.Equal(Tunes.Market.SalvagePicks(solo.Threat), Tunes.Market.SalvagePicks(s.Threat)));
        }

        var duel = Contract(JobType.Duel, 4, 42);
        Assert.Equal(MissionGenerator.Generate(duel, Catalogue(), 3)!.Budget, MissionGenerator.Generate(duel, Catalogue(), 3, guests: 2)!.Budget);
    }

    [Fact]
    public void ACoopDuelScenario_RollsOneAcePerHuman()
    {
        var read = Scenario.Read("""{ "format": 1, "name": "Duel", "world": { "map": "C3" }, "job": "Duel", "gang": { "captainPlane": "Fury", "wingmanSeats": [] } }""");
        var scenario = read.Scenario ?? throw new InvalidOperationException(string.Join("; ", read.Reasons));
        var names = new AceNames(new[] { "Red", "Blue", "Grey" }, new[] { "Smith", "Jones" });
        var spec = MissionGenerator.Generate(Contract(JobType.Duel, 3, 7), Catalogue(), 0, aces: names, scenario: scenario, guests: 2)!;

        Assert.Equal(2, spec.WingmanSeats);
        Assert.Equal(3, spec.Enemies.Count(e => e.Ace));
        Assert.Equal(2, spec.GuestAces.Count);

        // A flight the scenario names as its ace replaces the contract's ace alone; each guest still meets its own.
        var named = Scenario.Read("""
            { "format": 1, "name": "Duel", "world": { "map": "C3" }, "job": "Duel", "gang": { "captainPlane": "Fury", "wingmanSeats": [] },
              "enemies": { "flights": [ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Ace", "ace": "Baron Grey" } ] } }
            """).Scenario!;
        spec = MissionGenerator.Generate(Contract(JobType.Duel, 3, 7), Catalogue(), 0, aces: names, scenario: named, guests: 2)!;
        Assert.Equal("Baron Grey", spec.Ace!.Name);
        Assert.Equal(new[] { -1, 0, 1 }, spec.Enemies.Where(e => e.Ace).Select(e => e.GuestAce).Order());
    }

    [Fact]
    public void BothJobs_ArePureInTheSeed_AndNamedFromTheList()
    {
        var names = new AceNames(new[] { "Red", "Ghost" }, new[] { "Callahan", "Moreau" });
        foreach (var job in new[] { JobType.Bounty, JobType.Duel })
        {
            var a = MissionGenerator.Generate(Contract(job, 4, 42), Catalogue(), 1, aces: names)!;
            var b = MissionGenerator.Generate(Contract(job, 4, 42), Catalogue(), 1, aces: names)!;
            Assert.Equal(a.Enemies, b.Enemies);
            Assert.Equal(a.PlayerStart, b.PlayerStart);
            Assert.Equal(a.Ace!.Name, b.Ace!.Name);
            Assert.StartsWith("'", a.Ace.Name, StringComparison.Ordinal);
            Assert.Contains(a.Ace.Name, string.Join(" ", CareerBriefing.Lines(a)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ARivalsRosterAce_FliesInTheRolledAcesPlace_WithItsNameAirframeAndLivery()
    {
        var roster = new CSVM.Spec.CareerAceSpec(7, "'Gallows' Brand", 4, "Black Hats", new[] { 9, 8, 7, 6 }, (int)PilotTraits.Gunslinger);
        foreach (var job in new[] { JobType.Bounty, JobType.Duel })
        {
            var contract = Contract(job, 3, 11);
            var rolled = MissionGenerator.Generate(contract, Catalogue(), 1)!;
            var ace = RolledAce.Of(roster, Tunes);
            var spec = CareerSorties.Generate("C3", contract, Catalogue(), 1, ace: roster)!;
            var flown = Assert.Single(spec.Enemies, e => e.Ace);

            Assert.Equal(ace, spec.Ace);
            Assert.Equal((7, "'Gallows' Brand", "Black Hats", PilotTraits.Gunslinger), (spec.Ace!.Roster, spec.Ace.Name, spec.Ace.Militia, spec.Ace.Traits));
            Assert.Equal((4, ace.Value), (flown.Airframe, flown.Value));
            Assert.Equal(rolled.Enemies.First(e => e.Ace).Position, flown.Position);
            Assert.Contains("'Gallows' Brand", string.Join(" ", CareerBriefing.Lines(spec)), StringComparison.Ordinal);
        }
    }

    /// <summary>The bounty and duel pins target Broadway Bomber, a rival in every career. A seed launch hunts the
    /// roster ace a fresh career of that seed would (B12).</summary>
    [Theory]
    [InlineData(598UL)]
    [InlineData(284UL)]
    public void ThePinnedBountyAndDuel_HuntTheirTargetsRosterAce(ulong seed)
    {
        var contract = ContractBoard.FirstOffer(seed);
        var ace = Rivals.Roll(seed, Factions.Shipped, AceNames.Shipped, Tunes).Target(contract, 0);
        Assert.Equal("broadway-bomber", contract.TargetFaction);
        Assert.Equal(contract.TargetFaction, ace?.Gang);
    }

    [Fact]
    public void ADuel_NeverMoorsTheZeppelin_ABountyMaysAsAPatrolDoes()
    {
        var nets = new List<AiNet>
        {
            new()
            {
                Id = 1,
                Name = "Route",
                Nodes = Enumerable.Range(0, 4).Select(i => new AiNetNode(new Vector3(i * 500f, 400f, 0f), new float[0])).ToList(),
                Edges = Enumerable.Range(0, 3).Select(i => (i, i + 1)).ToList(),
            },
        };
        var pandora = new ZeppelinSite(new Vector3(750f, 500f, 0f), 0f, "Net", SiteCatalogue.PandoraNode, "M01");
        var catalogue = SiteCatalogue.Build(nets, new SpawnPoint[0], new[] { pandora });

        Assert.NotNull(CareerSorties.Generate("C3", Contract(JobType.Bounty, 3, 7), catalogue, 1)!.Zeppelin);
        Assert.Null(CareerSorties.Generate("C3", Contract(JobType.Duel, 3, 7), catalogue, 1)!.Zeppelin);
    }

    [Fact]
    public void ADuel_OffersNoRelaunch_AndAsksForTheAce()
    {
        Assert.Equal("a duel allows no relaunch", CareerSorties.RelaunchRefusal(true, false, 2, InjuryOutcome.Unhurt, duel: true));
        Assert.Null(CareerSorties.RelaunchRefusal(true, false, 2, InjuryOutcome.Unhurt));
        Assert.Equal(ObjectiveKind.DestroyAce, CareerBriefing.Primary(JobType.Duel).Kind);
        Assert.Equal(ObjectiveKind.DestroyAce, CareerBriefing.Primary(JobType.Bounty).Kind);
        Assert.Equal(ObjectiveKind.DestroyTargets, CareerBriefing.Primary(JobType.Strike).Kind);
        Assert.Equal("Base defence", CareerBriefing.Title(JobType.Defence));
    }

    [Fact]
    public void AnEmptyCatalogue_HostsNeither()
    {
        var empty = SiteCatalogue.Build(new AiNet[0], new SpawnPoint[0], new ZeppelinSite[0]);
        Assert.Null(MissionGenerator.Generate(Contract(JobType.Bounty, 1, 1), empty, 1));
        Assert.Null(MissionGenerator.Generate(Contract(JobType.Duel, 1, 1), empty, 1));
    }

    private static Contract Contract(JobType job, int threat, ulong seed) =>
        new(1, job, EmployerKind.Militia, threat, 1000, 0, 5, seed, "C3");

    // Three fixed nets on a 500 m grid at 400 m altitude, MissionGeneratorTests' catalogue.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<AiNet>();
        for (int n = 0; n < 3; n++)
        {
            nets.Add(new AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0])).ToList(),
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        return SiteCatalogue.Build(nets, new SpawnPoint[0], new ZeppelinSite[0]);
    }
}
