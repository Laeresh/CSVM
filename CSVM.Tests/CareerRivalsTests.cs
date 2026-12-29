using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The rival gangs and their aces' roster: the roll at a career's start and the weekly tick at payday.
/// Also an ace's fate after a sortie, a defector, and the save.</summary>
public class CareerRivalsTests
{
    private const ulong Seed = 0xA4;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Fact]
    public void TheSameSeed_RollsTheSameRivalsAndAces_FromThePirateGangs()
    {
        var a = Rivals.Roll(Seed, Factions.Shipped, AceNames.Shipped, Tunes);
        var b = Rivals.Roll(Seed, Factions.Shipped, AceNames.Shipped, Tunes);

        Assert.Equal(Describe(a), Describe(b));
        Assert.NotEqual(Describe(a), Describe(Rivals.Roll(Seed + 1, Factions.Shipped, AceNames.Shipped, Tunes)));
        Assert.Equal(Tunes.Heat.RivalCount, a.All.Count);
        Assert.All(a.All, r => Assert.Equal(FactionKind.PirateGang, Factions.Shipped.Of(r.Faction)!.Kind));
        Assert.Equal(a.All.Count, a.All.Select(r => r.Home).Distinct().Count());
        foreach (var rival in a.All)
        {
            var aces = a.Aces.Where(x => x.Gang == rival.Faction).ToList();
            Assert.Single(aces, x => x.Leader);
            Assert.InRange(aces.Count - 1, Tunes.Heat.RivalLieutenants.Min, Tunes.Heat.RivalLieutenants.Max);
            Assert.Equal(0, rival.Grudge);
            Assert.InRange(rival.Strength, Tunes.Heat.RivalStrength.Min, Tunes.Heat.RivalStrength.Max);
            Assert.All(aces, x =>
            {
                Assert.Contains(x.Airframe, Factions.Shipped.AirframesOf(rival.Faction));
                Assert.Equal(Factions.Shipped.Of(rival.Faction)!.Livery, x.Militia);
                Assert.All(x.Skills, s => Assert.InRange(s, Tunes.AceSkill.Min, Tunes.AceSkill.Max));
                Assert.NotEqual(RolledAce.Unnamed, x.Name);
                Assert.True(x.Available(0));
            });
        }

        Assert.Equal(a.Aces.Select(x => x.Id), Enumerable.Range(0, a.NextAceId));
    }

    [Fact]
    public void TheCount_IsATune_AndAnAppendedGangWithNoLiveryStillRolls()
    {
        Assert.Equal(3, Rivals.Roll(Seed, Factions.Shipped, AceNames.None, new CareerTunes { Heat = new() { RivalCount = 3 } }).All.Count);

        var more = new Factions(Factions.Shipped.All.Append(new Faction("new-gang", "New Gang", FactionKind.PirateGang, null, Array.Empty<string>(), Array.Empty<JobType>())));
        var rivals = Rivals.Roll(Seed, more, AceNames.None, new CareerTunes { Heat = new() { RivalCount = 9 } });
        Assert.Equal(5, rivals.All.Count);
        var aces = rivals.Aces.Where(x => x.Gang == "new-gang").ToList();
        Assert.NotEmpty(aces);
        Assert.All(aces, x => Assert.Contains(x.Militia, RolledAce.MilitiasFlying(x.Airframe)));
        Assert.All(rivals.Aces, x => Assert.Equal(RolledAce.Unnamed, x.Name));
    }

    [Fact]
    public void AWeek_GrowsAnUntouchedRival_AndShrinksABeatenOne()
    {
        var state = Gang();
        var (alone, beaten) = (state.Rivals.All[0], state.Rivals.All[1]);
        var (a, b) = (alone.Strength, beaten.Strength);
        beaten.Beaten = true;

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal(a + Tunes.Heat.RivalGrowth, alone.Strength);
        Assert.Equal(Math.Max(Tunes.Heat.RivalMinStrength, b - Tunes.Heat.RivalShrink), beaten.Strength);
        Assert.False(beaten.Beaten);
    }

    [Fact]
    public void ALostLeader_IsSucceededByALieutenant_TheGrudgeResets_AndTheGangGoesOn()
    {
        var state = Gang();
        var rival = state.Rivals.All[0];
        var leader = state.Rivals.Aces.Single(x => x.Gang == rival.Faction && x.Leader);
        var heir = state.Rivals.Aces.Where(x => x.Gang == rival.Faction && !x.Leader).OrderByDescending(x => x.Skills.Sum()).ThenBy(x => x.Id).First();
        int lieutenants = rival.Lieutenants;

        Assert.Equal(AceFate.Killed, state.SettleAce(leader.Id, downed: true, bailed: false, threat: 2));
        Assert.Equal(AceState.Dead, leader.State);
        Assert.Equal(Tunes.Heat.RivalGrudgePerAce, rival.Grudge);
        Assert.Null(state.SettleAce(leader.Id, downed: true, bailed: false, threat: 2));

        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Same(rival, state.Rivals.Of(rival.Faction));
        Assert.True(heir.Leader);
        Assert.False(leader.Leader);
        Assert.Equal(0, rival.Grudge);
        Assert.Equal(new[] { state.Week + Tunes.Heat.RivalReplaceWeeks }, rival.Openings);

        // The heir's place is filled once the weeks have passed.
        state.AdvanceDays(CareerTunes.DaysPerWeek * Tunes.Heat.RivalReplaceWeeks);
        Assert.Empty(rival.Openings);
        Assert.Equal(lieutenants, state.Rivals.Aces.Count(x => x.Gang == rival.Faction && x.State == AceState.Active && !x.Leader));
    }

    [Fact]
    public void ABailedOutAce_IsCaptured_KeepingItsRosterId_AndTheSaveKeepsIt()
    {
        var state = Gang();
        var ace = state.Rivals.Aces.First(x => !x.Leader);

        Assert.Equal(AceFate.Captured, state.SettleAce(ace.Id, downed: true, bailed: true, threat: 2));
        Assert.Equal(AceState.Captive, ace.State);
        var captive = Assert.Single(state.Spoils.Captives);
        Assert.Equal((ace.Id, ace.Name, CaptiveRank.Pilot), (captive.Ace, captive.Name(AceNames.None), captive.Rank));
        Assert.Equal(Tunes.CaptivePilotRansom * Tunes.AceRansomFactor * 2, captive.Ransom);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(captive, Assert.Single(loaded.Spoils.Captives));
        Assert.Equal(AceState.Captive, loaded.Rivals.Ace(ace.Id)!.State);
    }

    [Fact]
    public void AnAceAliveAtTheEnd_ComesBackLater_Better_AndWithAGrudge()
    {
        var state = Gang();
        foreach (var ace in state.Rivals.Aces.ToList())
        {
            int skills = ace.Skills.Sum();
            int value = MissionGenerator.PlaneValue(ace.Airframe);
            Assert.Equal(AceFate.Escaped, state.SettleAce(ace.Id, downed: false, bailed: false, threat: 1));

            Assert.True(ace.Grudge);
            Assert.Equal(AceState.Active, ace.State);
            Assert.False(ace.Available(state.Week));
            Assert.True(ace.Available(state.Week + Tunes.Heat.AceReturnWeeks));
            Assert.True(ace.Skills.Sum() == skills + 1 || MissionGenerator.PlaneValue(ace.Airframe) > value || skills == 4 * CrewMember.MaxSkill,
                $"{ace.Name}: skills {skills} to {ace.Skills.Sum()}, plane value {value} to {MissionGenerator.PlaneValue(ace.Airframe)}");
            Assert.Contains(ace.Airframe, Factions.Shipped.AirframesOf(ace.Gang));
        }

        Assert.Equal(0, state.Rivals.All.Sum(r => r.Grudge));
    }

    [Fact]
    public void ARivalsTake_EmptiesItsOffersSlot_AndLeavesEveryOtherOfferAsItWas()
    {
        var takes = Gang(new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalTakeChancePerStrength = 1 } });
        var none = Gang(new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalTakeChancePerStrength = 0 } });
        var taken = new HashSet<(string, int)>();
        for (int day = 0; day < 8 * CareerTunes.DaysPerWeek; day++)
        {
            takes.AdvanceDays(1);
            none.AdvanceDays(1);
            foreach (var t in takes.Rivals.Taken)
            {
                taken.Add((t.Port, t.Id));
                var rival = takes.Rivals.Of(t.Rival)!;
                Assert.Equal(rival.Home, CareerPorts.Of(t.Port)!.Region);
            }

            Assert.Empty(none.Rivals.Taken);
            foreach (var (w, wo) in takes.Voyage.Ports.Zip(none.Voyage.Ports))
            {
                Assert.Equal(wo.Board.Offers.Where(o => !taken.Contains((wo.Port.Id, o.Id))), w.Board.Offers);
            }
        }

        Assert.True(taken.Count >= 8, $"{taken.Count} offers taken");
    }

    [Fact]
    public void ARival_NeverTakesAnAirRace()
    {
        var tunes = new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalTakeChancePerStrength = 1 } };
        var (state, kept) = (Gang(tunes), Gang(tunes));
        foreach (var port in state.Voyage.Ports)
        {
            port.Board.Restore(port.Board.NextId, port.Board.Offers.Select(o => o with { Job = JobType.AirRace }).ToList());
        }

        state.Rivals.Tick(1, state.Day, state.Voyage.Ports, tunes);
        kept.Rivals.Tick(1, kept.Day, kept.Voyage.Ports, tunes);

        Assert.Empty(state.Rivals.Taken);
        Assert.NotEmpty(kept.Rivals.Taken);
    }

    [Fact]
    public void AContractAgainstARival_RaisesItsGrudge_ByTheDownsAndPrizes()
    {
        var state = Gang();
        var rival = state.Rivals.All[0];
        var contract = new Contract(1, JobType.Patrol, EmployerKind.Nation, 1, 0, 0, 0, 1, "C3", EmployerFaction: "Kingdom of Hawaii", TargetFaction: rival.Faction);
        var down = new EnemyDown(0, Array.Empty<GunChoice>(), 0, new Dictionary<string, int>(), OverLand: true, Bailed: false, ByGang: true);
        var result = new SortieResult
        {
            PrimaryMet = true,
            EnemyDowns = { down, down, down with { ByGang = false } },
            Prizes = { new CapturedPrize(PrizeKind.Transport, "cargozep1") },
        };

        state.Rivals.Weigh(contract, result, Tunes);

        Assert.Equal(Tunes.Heat.RivalGrudgeFlown + (2 * Tunes.Heat.RivalGrudgePerDown) + Tunes.Heat.RivalGrudgePerPrize, rival.Grudge);
        Assert.True(rival.Beaten);
        Assert.All(state.Rivals.All.Skip(1), r => Assert.Equal(0, r.Grudge));

        state.Rivals.Weigh(contract with { TargetFaction = "Pacifica" }, result, Tunes);
        Assert.All(state.Rivals.All.Skip(1), r => Assert.Equal(0, r.Grudge));
    }

    [Fact]
    public void ADefector_JoinsTheRivalsRoster_WithTheirNameSkillsAndPlane()
    {
        var state = Gang();
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        pilot.Traits = PilotTraits.Hothead;
        string gang = state.Rivals.All[1].Faction;

        var ace = state.Rivals.Join(pilot, gang, 10, state.Tunes)!;

        Assert.Equal((pilot.Name, gang, 10, PilotTraits.Hothead, true, false), (ace.Name, ace.Gang, ace.Airframe, ace.Traits, ace.Grudge, ace.Leader));
        // An ace keeps four ratings: each pair of the pilot's stats gives its mean, and the hidden Talker the teamwork.
        Assert.Equal(new[]
        {
            (pilot[PilotSkill.QuickDraw] + pilot[PilotSkill.DeadEye]) / 2, (pilot[PilotSkill.SteadyHand] + pilot[PilotSkill.NaturalTouch]) / 2,
            (pilot[PilotSkill.Constitution] + pilot[PilotSkill.SixthSense]) / 2, pilot.Hidden!.Value.Talker,
        }, ace.Skills);
        Assert.Equal(Factions.Shipped.Of(gang)!.Livery, ace.Militia);
        Assert.Same(ace, state.Rivals.Ace(ace.Id));
        Assert.Null(state.Rivals.Join(pilot, "Pacifica", 10, state.Tunes));

        // The same person keeps his six stats and hidden three on the roster, through a save, and back as a recruit.
        var stats = Enum.GetValues<PilotSkill>().Select(s => pilot[s]).ToArray();
        var saved = CareerStore.Deserialize(CareerStore.Serialize(state))!.Rivals.Ace(ace.Id)!;
        Assert.Equal(stats, saved.Stats);
        Assert.Equal(pilot.Hidden, saved.Hidden);
        var recruit = new Captive(1, CaptiveRank.Pilot, 0, ace.Id).Recruit(saved, AceNames.Shipped, state.Tunes);
        recruit.RollHidden(state.Seed + 1, state.Tunes);
        Assert.Equal(stats, Enum.GetValues<PilotSkill>().Select(s => recruit[s]));
        Assert.Equal(pilot.Hidden, recruit.Hidden);
    }

    [Fact]
    public void ARivalAceRecruit_IsGivenAnActiveRival()
    {
        var state = Gang();
        var recruit = state.Hands.Enlist(new CrewMember("Ida Quill", CrewRole.Pilot) { Traits = PilotTraits.RivalAce });
        var plain = state.Hands.Enlist(new CrewMember("Sam Vance", CrewRole.Pilot));

        state.Rivals.Attach(recruit);
        state.Rivals.Attach(plain);

        Assert.Contains(state.Rivals.All, r => r.Faction == recruit.Rival);
        Assert.Null(plain.Rival);
    }

    [Fact]
    public void TheStore_RoundTripsTheRivals_AndAnOlderSaveRollsThemFromItsSeed()
    {
        var state = Gang(new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalTakeChancePerStrength = 1 } });
        state.SettleAce(state.Rivals.Aces[0].Id, downed: true, bailed: false, threat: 1);
        state.SettleAce(state.Rivals.Aces[^1].Id, downed: false, bailed: false, threat: 1);
        state.AdvanceDays(CareerTunes.DaysPerWeek * 2);
        Assert.NotEmpty(state.Rivals.Taken);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(Describe(state.Rivals), Describe(loaded.Rivals));
        Assert.Equal(state.Rivals.Taken, loaded.Rivals.Taken);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // The held slots survive the load: the next day's boards match the career that never saved.
        state.AdvanceDays(1);
        loaded.AdvanceDays(1);
        Assert.All(state.Voyage.Ports.Zip(loaded.Voyage.Ports), p => Assert.Equal(p.First.Board.Offers, p.Second.Board.Offers));

        var json = JsonNode.Parse(text)!.AsObject();
        Assert.Equal(3, (int)json["version"]!);
        json.Remove("rivals");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(Describe(Rivals.Roll(Seed, Factions.Shipped, AceNames.Shipped, Tunes)), Describe(older.Rivals));
    }

    [Fact]
    public void NoTwoAcesOnTheRosters_ShareAName()
    {
        for (ulong seed = 0; seed < 200; seed++)
        {
            var names = Rivals.Roll(seed, Factions.Shipped, AceNames.Shipped, Tunes).Aces.Select(a => a.Name).ToList();
            Assert.True(names.Count == names.Distinct().Count(), $"seed {seed}: {string.Join(", ", names)}");
        }

        // A fresh name never moves the contract's rolled ace.
        var contract = new Contract(1, JobType.Bounty, EmployerKind.Broker, 1, 0, 0, 0, 77);
        var rolled = RolledAce.Roll(contract, AceNames.Shipped, Tunes);
        var minted = RolledAce.Mint(77, Array.Empty<int>(), null, AceNames.Shipped, Tunes, new HashSet<string> { rolled.Name });
        Assert.NotEqual(rolled.Name, minted.Name);
        Assert.Equal((rolled.Airframe, rolled.Militia, rolled.Traits, rolled.Value), (minted.Airframe, minted.Militia, minted.Traits, minted.Value));
        Assert.Equal(rolled.Skills, minted.Skills);
    }

    [Fact]
    public void ABountyOrDuelOnARival_HuntsAnAvailableRosterAce_EveryOtherContractNone()
    {
        var state = Gang();
        var rival = state.Rivals.All[0];
        var bounty = new Contract(1, JobType.Bounty, EmployerKind.Nation, 2, 0, 0, 0, 5, "C3", TargetFaction: rival.Faction);
        var ace = state.Rivals.Target(bounty, state.Week)!;

        Assert.Equal(rival.Faction, ace.Gang);
        Assert.Same(ace, state.Rivals.Target(bounty, state.Week));
        Assert.Same(ace, state.Rivals.Target(bounty with { Job = JobType.Duel }, state.Week));
        Assert.Null(state.Rivals.Target(bounty with { Job = JobType.Patrol }, state.Week));
        Assert.Null(state.Rivals.Target(bounty with { TargetFaction = "Pacifica" }, state.Week));
        Assert.Equal((ace.Id, ace.Name, ace.Airframe, ace.Militia), (ace.Spec.Id, ace.Spec.Name, ace.Spec.Airframe, ace.Spec.Militia));

        // Away or out, it is not hunted; with none of the gang left the contract keeps its rolled ace.
        state.SettleAce(ace.Id, downed: false, bailed: false, threat: 2);
        Assert.NotSame(ace, state.Rivals.Target(bounty, state.Week));
        foreach (var other in state.Rivals.Aces.Where(a => a.Gang == rival.Faction))
        {
            other.State = AceState.Dead;
        }

        Assert.Null(state.Rivals.Target(bounty, state.Week));
    }

    [Fact]
    public void TheDebrief_SettlesEachRosterAceFlown_KilledCapturedOrEscaped()
    {
        var state = Gang();
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var (killed, captured, escaped) = (state.Rivals.Aces[0], state.Rivals.Aces[1], state.Rivals.Aces[2]);
        static EnemyDown Down(int ace, bool bailed) => new(0, Array.Empty<GunChoice>(), 0, new Dictionary<string, int>(), OverLand: true, bailed, ByGang: true, Ace: ace);
        var result = new SortieResult
        {
            PrimaryMet = false,
            EnemyDowns = { Down(killed.Id, bailed: false), Down(captured.Id, bailed: true) },
            AcesAlive = { escaped.Id },
        };

        var outcome = state.CompleteSortie(result);

        Assert.Equal(new Dictionary<int, AceFate> { [killed.Id] = AceFate.Killed, [captured.Id] = AceFate.Captured, [escaped.Id] = AceFate.Escaped }, outcome.Aces);
        Assert.Equal((AceState.Dead, AceState.Captive, AceState.Active), (killed.State, captured.State, escaped.State));
        Assert.Contains(state.Spoils.Captives, c => c.Ace == captured.Id);
        Assert.True(escaped.Grudge);
    }

    [Fact]
    public void TheLawAce_IsARosterAceInNoGang_KeptUntilItIsOut()
    {
        var state = Gang();
        int rivals = state.Rivals.All.Count;
        var law = state.Rivals.LawAce("Pacifica", state.Week, Tunes)!;

        Assert.Equal("Pacifica", law.Gang);
        Assert.Same(law, state.Rivals.LawAce("Pacifica", state.Week, Tunes));
        Assert.DoesNotContain(state.Rivals.Aces.Where(a => a != law), a => a.Name == law.Name);
        Assert.Equal(rivals, state.Rivals.All.Count);

        Assert.Equal(AceFate.Escaped, state.SettleAce(law.Id, downed: false, bailed: false, threat: 5));
        Assert.Null(state.Rivals.LawAce("Pacifica", state.Week, Tunes));
        Assert.Equal(AceFate.Killed, state.SettleAce(law.Id, downed: true, bailed: false, threat: 5));
        Assert.Equal(0, state.Rivals.All.Sum(r => r.Grudge));
        var next = state.Rivals.LawAce("Pacifica", state.Week, Tunes)!;
        Assert.NotEqual(law.Id, next.Id);
    }

    [Fact]
    public void AHatedSecurityCompanyOrNation_BecomesARival_UntilItsStandingClimbsAboveHated()
    {
        var state = Gang();
        string before = Describe(state.Rivals);
        int hated = Tunes.Heat.StandingTierFloors[0] - 1;

        // Disliked is not enough, a corporation is never one, and a pirate gang stays one whatever its standing.
        state.Standing.Change("sacred-trust", hated + 1);
        state.Standing.Change("blake-aviation", Standing.Min);
        state.Standing.Change(state.Rivals.All[0].Faction, Standing.Max);
        Assert.Equal(before, Describe(state.Rivals));

        state.Standing.Change("sacred-trust", -1);
        var rival = state.Rivals.Of("sacred-trust")!;
        Assert.Equal(Tunes.Heat.RivalCount + 1, state.Rivals.All.Count);
        Assert.Same(rival, state.Rivals.All[^1]);
        Assert.Equal(Tunes.RivalGrudgeLine, rival.Grudge);
        Assert.InRange(rival.Strength, Tunes.Heat.RivalStrength.Min, Tunes.Heat.RivalStrength.Max);
        var aces = state.Rivals.Aces.Where(a => a.Gang == "sacred-trust").ToList();
        Assert.Single(aces, a => a.Leader);
        Assert.Equal(rival.Lieutenants + 1, aces.Count);
        Assert.All(aces, a =>
        {
            Assert.Equal("Sacred Trust", a.Militia);
            Assert.Contains(a.Airframe, Factions.Shipped.AirframesOf("sacred-trust"));
        });

        // The same career hating it the same way rolls the same rival; a save keeps it.
        var twin = Gang();
        twin.Standing.Change("sacred-trust", hated);
        Assert.Equal(Describe(state.Rivals).Split('\n').Last(l => l.StartsWith("sacred-trust", StringComparison.Ordinal)),
            Describe(twin.Rivals).Split('\n').Last(l => l.StartsWith("sacred-trust", StringComparison.Ordinal)));
        Assert.Equal(Describe(state.Rivals), Describe(CareerStore.Deserialize(CareerStore.Serialize(state))!.Rivals));

        // Above hated it is no rival; hated again, its aces return and none is minted.
        state.Standing.Change("sacred-trust", 1);
        Assert.Null(state.Rivals.Of("sacred-trust"));
        Assert.Equal(Tunes.Heat.RivalCount, state.Rivals.All.Count);
        int next = state.Rivals.NextAceId;
        state.Standing.Change("sacred-trust", -1);
        Assert.NotNull(state.Rivals.Of("sacred-trust"));
        Assert.Equal(next, state.Rivals.NextAceId);

        // A map nation's home is its first port's region.
        state.Standing.Change("Pacifica", Standing.Min);
        Assert.Equal(CareerPorts.All.First(p => p.Nation == "Pacifica").Region, state.Rivals.Of("Pacifica")!.Home);
    }

    [Fact]
    public void AHatedMapNationsAces_WearOneMilitiaOfTheirOwn_NeverAPirateGangs()
    {
        var pirate = Factions.Shipped.All.Where(f => f.Kind == FactionKind.PirateGang).Select(f => f.Livery).ToHashSet();
        foreach (ulong seed in new ulong[] { 1, 2, 3, 4, 5, 6, 7, 8 })
        {
            var state = Gang(seed: seed);
            state.Standing.Change("Republic of Texas", Standing.Min);
            var aces = state.Rivals.RosterOf("Republic of Texas").ToList();
            Assert.NotEmpty(aces);
            string militia = aces[0].Militia;
            Assert.DoesNotContain(militia, pirate);
            Assert.NotEqual(Mech3.InstantAction.PlayerMilitia, militia);
            Assert.All(aces, a =>
            {
                Assert.Equal(militia, a.Militia);
                Assert.Contains(a.Airframe, Factions.AirframesOfLivery(militia));
            });
        }
    }

    [Fact]
    public void AHatedNation_NeverTakesAnOfferItPosted()
    {
        var tunes = new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalTakeChancePerStrength = 1 } };
        var takes = Gang(tunes);
        var kept = Gang(new CareerTunes { StartingCash = 1_000_000, Heat = new() { RivalTakeChancePerStrength = 0 } });
        string nation = takes.Voyage.Moored.Nation;
        takes.Standing.Change(nation, Standing.Min);
        kept.Standing.Change(nation, Standing.Min);
        int byNation = 0;
        for (int day = 0; day < 12 * CareerTunes.DaysPerWeek; day++)
        {
            takes.AdvanceDays(1);
            kept.AdvanceDays(1);
            foreach (var t in takes.Rivals.Taken.Where(t => t.Rival == nation))
            {
                byNation++;
                var offer = kept.Voyage.Ports.First(p => p.Port.Id == t.Port).Board.Offers.FirstOrDefault(o => o.Id == t.Id);
                Assert.NotEqual(nation, offer?.EmployerFaction);
            }
        }

        Assert.True(byNation > 0, "the nation took nothing");
    }

    [Fact]
    public void AHatedNation_SendsItsAcesAfterTheGang_WhereItIsHome()
    {
        var state = Gang();
        foreach (var gang in state.Rivals.All)
        {
            gang.Grudge = 0;
        }

        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var order = SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal);
        Assert.True(order != null, refusal);
        Assert.Null(CareerSorties.SortieOf(order!, state).Rival);

        string nation = state.Voyage.Moored.Nation;
        state.Standing.Change(nation, Standing.Min);
        var sortie = CareerSorties.SortieOf(order!, state);

        Assert.Equal((nation, Tunes.RivalGrudgeLine), (sortie.Rival, sortie.Grudge));
        Assert.Equal(nation, state.Rivals.Ace(sortie.RivalAce!.Id)!.Gang);
    }

    /// <summary>Binds <see cref="AceNames.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        AceNames.Shipped = AceNames.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));

    private static string Describe(Rivals rivals) => string.Join(
        "\n",
        rivals.All.Select(r => $"{r.Faction} {r.Home} {r.Strength} {r.Grudge} {r.Lieutenants} {r.Beaten} [{string.Join(",", r.Openings)}]")
            .Concat(rivals.Aces.Select(a => $"{a.Id} {a.Gang} {a.Name} {a.Militia} {a.Airframe} [{string.Join(",", a.Skills)}] {a.Traits} {a.State} {a.Grudge} {a.ReturnsOnWeek} {a.Leader}"))
            .Append(rivals.NextAceId.ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static CareerState Gang(CareerTunes? tunes = null, ulong seed = Seed)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var wingman = new CustomPlaneDef { Name = "Dusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        return CareerState.New("Rival Gang", seed, new[] { warhawk, wingman }, tunes ?? new CareerTunes { StartingCash = 1_000_000 });
    }
}
