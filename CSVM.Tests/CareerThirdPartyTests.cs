using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 5 B11: a sortie's third parties (living-sky decision 6). Bounty hunters fly on the enemy team from heat 50.
/// Hunters after a pirate gang target and the employer's support fly on the gang's team, a grudging rival on team 3.
/// Each draws on its own key of the <c>"third"</c> stream, so the contract's sortie is the one generated without them.</summary>
public class CareerThirdPartyTests
{
    // Every pinned --career-seed= suite seed (CareerSuites); career-third-party forces its parties onto seed 656.
    private static readonly ulong[] SuiteSeeds = { 14136, 10, 70, 3, 129, 2963, 1086, 32, 47, 9, 623, 46, 656 };

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    // The hunters certain at the top, so a test reads the party they bring.
    private static readonly CareerTunes Certain = Tunes with { Contracts = Tunes.Contracts with { HunterChanceAtMax = 1.0 } };

    [Fact]
    public void EveryPinnedSuiteSeed_DrawsNoThirdParty_AtHeatZeroStandingZeroAndNoGrudge()
    {
        foreach (ulong seed in SuiteSeeds)
        {
            var contract = ContractBoard.FirstOffer(seed);
            Assert.False(contract.Support, $"seed {seed} rolls no support at standing 0");
            Assert.Empty(MissionGenerator.WithThirdParties(Spec(contract), contract).ThirdParties);
        }
    }

    [Fact]
    public void ThirdParties_LeaveTheContractsSortie_AsGenerated()
    {
        var contract = Patrol(1) with { Support = true };
        var plain = MissionGenerator.Generate(contract, Catalogue(), 1)!;
        var spec = MissionGenerator.WithThirdParties(plain, contract, heat: 100, rival: OtherGang(contract), grudge: Rival.MaxGrudge);

        Assert.NotEmpty(spec.ThirdParties);
        Assert.Equal(plain.Enemies, spec.Enemies);
        Assert.Equal(plain.Objectives, spec.Objectives);
        Assert.Equal(plain.Budget, spec.Budget);
        Assert.Equal(plain.Spent, spec.Spent);
        Assert.All(spec.ThirdParties, f => Assert.Equal(EnemyWave.Third, f.Wave));
        Assert.Equal(spec.ThirdParties, MissionGenerator.WithThirdParties(plain, contract, heat: 100, rival: OtherGang(contract), grudge: Rival.MaxGrudge).ThirdParties);
    }

    [Fact]
    public void BountyHunters_ComeFromHeatFifty_OnTheEnemyTeam_InASecurityCompanysPlanes()
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var contract = Patrol(seed);
            Assert.Empty(MissionGenerator.WithThirdParties(Spec(contract), contract, heat: Heat.HuntersLine - 1).ThirdParties);
            var hunters = MissionGenerator.WithThirdParties(Spec(contract), contract, heat: Heat.Max, tunes: Certain).ThirdParties;
            Assert.NotEmpty(hunters);
            Assert.All(hunters, f =>
            {
                Assert.Equal(InstantActionRuntime.EnemyTeam, f.Team);
                Assert.Equal(FactionKind.SecurityCompany, Factions.Shipped.Of(f.Faction)!.Kind);
                Assert.Equal(Tunes.Contracts.ThirdArrivalSeconds[(int)ThirdParty.Hunters], f.Arrives);
                Assert.Contains(f.Airframe, Factions.Shipped.AirframesOf(f.Faction));
            });
        }

        // Their chance is CareerBountyHunterTests's.
    }

    [Fact]
    public void HuntersAfterAPirateGang_JoinAFamousGangsTeam_AtTheirChance_AndOnlyAgainstAGang()
    {
        var gang = Patrol(0) with { TargetFaction = "black-hat" };
        var lawful = Patrol(0) with { TargetFaction = "Pacifica" };
        int joined = 0;
        for (ulong seed = 1; seed <= 4000; seed++)
        {
            int fame = Tunes.Contracts.PirateHunterFame;
            Assert.Empty(MissionGenerator.WithThirdParties(Spec(lawful with { Seed = seed }), lawful with { Seed = seed }, fame: fame).ThirdParties);
            Assert.Empty(MissionGenerator.WithThirdParties(Spec(gang with { Seed = seed }), gang with { Seed = seed }, fame: fame - 1).ThirdParties);
            var flights = MissionGenerator.WithThirdParties(Spec(gang with { Seed = seed }), gang with { Seed = seed }, fame: fame).ThirdParties;
            Assert.All(flights, f =>
            {
                Assert.Equal(AimAssist.PlayerTeam, f.Team);
                Assert.NotEqual("black-hat", f.Faction);
            });
            joined += flights.Count > 0 ? 1 : 0;
        }

        Assert.InRange(joined / 4000.0, Tunes.Contracts.PirateHunterChance - 0.03, Tunes.Contracts.PirateHunterChance + 0.03);
    }

    [Fact]
    public void AGrudgingRival_FliesOnTeamThree_InItsOwnPlanes_FromTheLine()
    {
        var contract = Patrol(5);
        string rival = OtherGang(contract);
        Assert.Empty(MissionGenerator.WithThirdParties(Spec(contract), contract, rival: rival, grudge: Tunes.RivalGrudgeLine - 1).ThirdParties);
        Assert.Empty(MissionGenerator.WithThirdParties(Spec(contract), contract, rival: contract.TargetFaction, grudge: Rival.MaxGrudge).ThirdParties);
        var flights = MissionGenerator.WithThirdParties(Spec(contract), contract, rival: rival, grudge: Rival.MaxGrudge).ThirdParties;
        Assert.NotEmpty(flights);
        Assert.All(flights, f =>
        {
            Assert.Equal(MissionGenerator.ThirdTeam, f.Team);
            Assert.Equal(rival, f.Faction);
            Assert.Contains(f.Airframe, Factions.Shipped.AirframesOf(rival));
            Assert.Equal(Tunes.Contracts.ThirdArrivalSeconds[(int)ThirdParty.Rival], f.Arrives);
        });
        Assert.True(AimAssist.Hostile(MissionGenerator.ThirdTeam, AimAssist.PlayerTeam) && AimAssist.Hostile(MissionGenerator.ThirdTeam, InstantActionRuntime.EnemyTeam));
    }

    [Fact]
    public void ARivalsRosterAce_LeadsItsTeamThreeFlight_InThePlaceOfItsFirstPlane()
    {
        var contract = Patrol(5);
        string rival = OtherGang(contract);
        var state = Career(5);
        var roster = state.Rivals.Flying(rival, state.Week, contract.Seed)!;
        var ace = RolledAce.Of(roster.Spec, Tunes);
        var plain = MissionGenerator.WithThirdParties(Spec(contract), contract, rival: rival, grudge: Rival.MaxGrudge);
        var led = MissionGenerator.WithThirdParties(Spec(contract), contract, rival: rival, grudge: Rival.MaxGrudge, rivalAce: ace);

        Assert.Equal(ace, led.RivalAce);
        Assert.Null(plain.RivalAce);
        Assert.Equal(plain.ThirdParties.Count, led.ThirdParties.Count);
        var lead = led.ThirdParties[0];
        Assert.Equal((true, roster.Airframe, SkillTier.Ace, MissionGenerator.ThirdTeam, rival), (lead.Ace, lead.Airframe, lead.Skill, lead.Team, lead.Faction));
        Assert.Equal(plain.ThirdParties.Skip(1), led.ThirdParties.Skip(1));
        Assert.Equal(plain.ThirdParties[0].Position, lead.Position);

        // No rival party, no ace: a contract the rival does not come to leaves it home.
        Assert.Null(MissionGenerator.WithThirdParties(Spec(contract), contract, rival: rival, grudge: 0, rivalAce: ace).RivalAce);
    }

    [Fact]
    public void TheFlightChecksSpec_CarriesTheRosterAces_OfTheBountysTargetAndTheGrudgingRival()
    {
        var state = Enumerable.Range(1, 50).Select(s => Career((ulong)s)).First(c => c.Rivals.All.Any(r => r.Home == c.Voyage.Moored.Region));
        var home = state.Rivals.All.First(r => r.Home == state.Voyage.Moored.Region);
        home.Grudge = Rival.MaxGrudge;
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);
        string target = state.Rivals.All.First(r => r != home).Faction;
        var bounty = order! with { Contract = order!.Contract! with { Job = JobType.Bounty, TargetFaction = target } };

        var sortie = CareerSorties.SortieOf(bounty, state);

        var hunted = state.Rivals.Target(bounty.Contract, state.Week)!;
        Assert.Equal((hunted.Id, hunted.Name, hunted.Airframe, hunted.Militia), (sortie.Ace!.Id, sortie.Ace.Name, sortie.Ace.Airframe, sortie.Ace.Militia));
        Assert.Equal(hunted.Skills, sortie.Ace.Skills);
        Assert.Equal(target, hunted.Gang);
        Assert.Equal(home.Faction, state.Rivals.Ace(sortie.RivalAce!.Id)!.Gang);
        Assert.Null(CareerSorties.SortieOf(bounty with { Contract = bounty.Contract with { Job = JobType.Patrol } }, state).Ace);
    }

    [Fact]
    public void Support_FliesTheEmployersPlanes_OnTheGangsTeam_FromTheStart_BoughtFromItsShare()
    {
        var contract = Patrol(7) with { Support = true };
        var spec = Spec(contract);
        var flights = MissionGenerator.WithThirdParties(spec, contract).ThirdParties;
        Assert.NotEmpty(flights);
        Assert.All(flights, f =>
        {
            Assert.Equal(AimAssist.PlayerTeam, f.Team);
            Assert.Equal(contract.EmployerFaction, f.Faction);
            Assert.Equal(0f, f.Arrives);
            Assert.True(new Vector2(f.Position.X - spec.PlayerStart.X, f.Position.Z - spec.PlayerStart.Z).Length() < 1000f);
        });
        int share = (int)(contract.Threat * Tunes.Contracts.BudgetPerSkull * Tunes.Contracts.ThirdBudgetShares[(int)ThirdParty.Support]);
        Assert.True(flights.Count == 1 || flights.Sum(f => f.Value) <= share);
    }

    [Fact]
    public void EachParty_DrawsOnItsOwnKey_SoOneNeverMovesAnother()
    {
        for (ulong seed = 1; seed <= 100; seed++)
        {
            var contract = Patrol(seed);
            var hunters = MissionGenerator.WithThirdParties(Spec(contract), contract, heat: Heat.Max, tunes: Certain).ThirdParties;
            var all = MissionGenerator.WithThirdParties(Spec(contract with { Support = true }), contract with { Support = true }, heat: Heat.Max,
                rival: OtherGang(contract), grudge: Rival.MaxGrudge, tunes: Certain).ThirdParties;
            Assert.Equal(hunters, all.Where(f => f.Team == InstantActionRuntime.EnemyTeam));
        }
    }

    [Fact]
    public void ADuelAndABaseDefence_TakeNoThirdParty()
    {
        foreach (var job in new[] { JobType.Duel, JobType.Defence })
        {
            var contract = Patrol(3) with { Job = job, Support = true };
            Assert.Empty(MissionGenerator.WithThirdParties(Spec(contract), contract, heat: Heat.Max, rival: OtherGang(contract), grudge: Rival.MaxGrudge).ThirdParties);
        }
    }

    [Fact]
    public void TeamThreeDowns_PayFame_AndRaiseNoGrudgeOnTheTarget()
    {
        static EnemyDown Down(bool third) => new(0, Array.Empty<GunChoice>(), 0, new Dictionary<string, int>(), OverLand: true, Bailed: false, ByGang: true, Third: third);
        var contract = Patrol(1) with { TargetFaction = "black-hat" };
        var plain = new SortieResult { PrimaryMet = false, EnemyDowns = new List<EnemyDown> { Down(false) } };
        var third = new SortieResult { PrimaryMet = false, EnemyDowns = new List<EnemyDown> { Down(false), Down(true), Down(true) } };
        Assert.Equal(Heat.FameOf(contract, plain, Tunes) + (2 * Tunes.Heat.FamePerThirdDown), Heat.FameOf(contract, third, Tunes));

        var rivals = Rivals.Roll(1, Factions.Shipped, AceNames.None, Tunes);
        rivals.Weigh(contract, plain, Tunes);
        int after = rivals.Of("black-hat")!.Grudge;
        rivals.Of("black-hat")!.Grudge = 0;
        rivals.Weigh(contract, third, Tunes);
        Assert.Equal(after, rivals.Of("black-hat")!.Grudge);
    }

    [Fact]
    public void AMenuSortie_CarriesTheEmployerAndSupport_BackIntoItsContract()
    {
        var contract = Patrol(9) with { Support = true };
        var spec = SessionSpec.Parse(Array.Empty<string>()).WithCareerSortie(CareerSorties.SortieOf(contract, 1));
        var (flown, _) = CareerSorties.ContractFor(spec.World)!.Value;
        Assert.Equal(contract.EmployerFaction, flown.EmployerFaction);
        Assert.True(flown.Support);
    }

    [Fact]
    public void TheFlightChecksSpec_CarriesHeatFame_AndTheMooredRegionsDeepestGrudgeFromTheLine()
    {
        var state = Enumerable.Range(1, 50).Select(s => Career((ulong)s)).First(c => c.Rivals.All.Any(r => r.Home == c.Voyage.Moored.Region));
        state.Notoriety.Heat = 60;
        state.Notoriety.Fame = 12;
        var home = state.Rivals.All.First(r => r.Home == state.Voyage.Moored.Region);
        foreach (var rival in state.Rivals.All)
        {
            rival.Grudge = rival == home ? Tunes.RivalGrudgeLine + 10 : Rival.MaxGrudge;
        }

        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);
        var sortie = CareerSorties.SortieOf(order!, state);
        Assert.Equal((60, 12, home.Faction, home.Grudge), (sortie.Heat, sortie.Fame, sortie.Rival, sortie.Grudge));

        home.Grudge = Tunes.RivalGrudgeLine - 1;
        Assert.Null(CareerSorties.SortieOf(order!, state).Rival);
    }

    private static CareerState Career(ulong seed)
    {
        var starters = Enumerable.Range(0, 2).Select(i => new CustomPlaneDef
        {
            Name = "Plane " + i,
            Airframe = 5,
            Engine = 1,
            ArmourNose = 4,
            ArmourTail = 4,
            ArmourLeftWing = 4,
            ArmourRightWing = 4,
        });
        var state = CareerState.New("Third Gang", seed, starters, Tunes);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        return state;
    }

    // A pirate gang other than the contract's target, the grudging rival a test hands in.
    private static string OtherGang(Contract contract) =>
        Factions.Shipped.All.First(f => f.Kind == FactionKind.PirateGang && f.Id != contract.TargetFaction).Id;

    private static Contract Patrol(ulong seed) =>
        Factions.Shipped.Assign(new Contract(1, JobType.Patrol, EmployerKind.Corporation, 3, 1000, 0, 5, seed), Tunes);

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

    // CareerAmbushTests' three nets.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<Mech3.Files.AiNet>();
        for (int n = 0; n < 3; n++)
        {
            var nodes = Enumerable.Range(0, 6)
                .Select(i => new Mech3.Files.AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0]))
                .ToList();
            nets.Add(new Mech3.Files.AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = nodes,
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        return SiteCatalogue.Build(nets, new SpawnPoint[0], new ZeppelinSite[0]);
    }
}
