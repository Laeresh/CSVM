using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Net;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Legends calendar (PLAN-career-legends-coop A3): five acts on fixed days, started moored in their region or
/// skipped. Also what an act refuses and holds, a mission's result and its pay (A4), giving up, and the save.</summary>
public class CareerLegendsTests
{
    private const ulong Seed = 0x1E6_E2D5;

    [Fact]
    public void TheShippedActs_AreTheStorysFiveInOrder_EveryMissionOnce()
    {
        var acts = Legends.Shipped;
        Assert.Equal(new[] { CareerRegion.Hawaii, CareerRegion.Northwest, CareerRegion.Hollywood, CareerRegion.Colorado, CareerRegion.Manhattan }, acts.Select(a => a.Region));
        Assert.Equal(Enumerable.Range(0, 24), acts.SelectMany(a => a.Missions).Select(m => m.Seq));
        Assert.Throws<JsonException>(() => Legends.Parse("""{ "acts": [ { "id": "a", "region": "Hawaii", "missions": [0], "fee": 1 } ] }"""));
        Assert.Throws<JsonException>(() => Legends.Parse("""{ "acts": [ { "id": "a", "region": "Hawaii", "missions": [] } ] }"""));
        Assert.Throws<JsonException>(() => Legends.Parse("""{ "acts": [ { "id": "a", "region": "Hawaii", "missions": [ { "seq": 0, "employer": null, "fee": 100 } ] } ] }"""));
        Assert.Throws<JsonException>(() => Legends.Parse("""{ "acts": [ { "id": "a", "region": "Hawaii", "missions": [ { "seq": 0, "employer": null, "target": "british", "fee": -1 } ] } ] }"""));
    }

    // A4: every mission names both sides (the employer null on purpose), a fee and a fame. An act's last pays over the board, the others under.
    [Fact]
    public void EveryShippedMission_CarriesItsSidesFeeAndFame_AndOnlyAnActsLastPaysOverTheBoard()
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_legends.json")))!;
        var rows = file["acts"]!.AsArray().SelectMany(a => a!["missions"]!.AsArray()).Select(m => m!.AsObject()).ToList();
        Assert.Equal(24, rows.Count);
        Assert.All(rows, m => Assert.True(new[] { "employer", "target", "fee", "fame" }.All(m.ContainsKey), m.ToJsonString()));

        var missions = Legends.Shipped.SelectMany(a => a.Missions).ToList();
        Assert.All(missions, m => Assert.NotNull(Factions.Shipped.Of(m.Target)));
        Assert.All(missions.Where(m => m.Employer != null), m => Assert.NotNull(Factions.Shipped.Of(m.Employer)));

        // The best board offer at threat t: the band's top under the richest job factor, at a neutral or better employer.
        var tunes = CareerTunes.Default;
        double richest = Enum.GetValues<JobType>().Max(tunes.Contracts.FeeFactor);
        for (int i = 0; i < Legends.Shipped.Count; i++)
        {
            // CM10 (seq 9) is unpaid: its briefing says "No shares. No pay."
            var act = Legends.Shipped[i];
            var early = act.Missions.SkipLast(1).ToList();
            double best = tunes.Contracts.FeeBand(i + 1).Max * richest;
            Assert.All(act.Missions.Where(m => m.Seq == 9), m => Assert.Equal(0, m.Fee));
            Assert.All(early, m => Assert.True(m.Fee > 0 && m.Fee < best, $"{act.Id} seq {m.Seq}"));
            Assert.True(act.Missions[^1].Fee + act.Bonus > best, act.Id);
        }
    }

    [Fact]
    public void AMetMission_PaysItsFeeAndFame_AndMovesOnlyItsTarget_WithNoEmployer()
    {
        var gang = Running(CareerTunes.Quiet);
        int fame = gang.Notoriety.Fame;
        var result = gang.CompleteLegendsMission(met: true)!;
        var cm01 = Legends.Shipped[0].Missions[0];
        Assert.Null(cm01.Employer);
        Assert.Equal((cm01.Fee, 0, cm01.Fame), (result.Fee, result.Bonus, result.Fame));
        Assert.Contains(gang.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee && e.Cash == cm01.Fee && e.Note == "Legends CM01");
        Assert.Equal(fame + cm01.Fame, gang.Notoriety.Fame);
        Assert.Equal(new Dictionary<string, int> { [cm01.Target] = -CareerTunes.Default.Heat.StandingTargetLoss }, gang.Standing.All);
        Assert.Equal(gang.Standing.All, result.Standing);
        Assert.Null(result.Plane);

        // The economy scales it as it does a board fee, to the hundred.
        var generous = Gang(CareerTunes.Quiet, new CareerOptions(Economy: CareerEconomy.Generous));
        generous.AdvanceDays(21);
        Assert.Equal(1300, generous.CompleteLegendsMission(met: true)!.Fee);
    }

    [Fact]
    public void AFailedMission_PaysNothing_MovesNothing_GivesNoPlane()
    {
        var gang = Running(CareerTunes.Quiet);
        gang.CompleteLegendsMission(met: true);
        var (planes, fame, entries) =(gang.Planes.Count, gang.Notoriety.Fame, gang.Ledger.Entries.Count(e => e.Category == LedgerCategory.ContractFee));
        var standing = gang.Standing.All.ToDictionary(s => s.Key, s => s.Value);

        // CM02 failed, its objective set: no fee, fame, standing or Jumping Jane.
        var result = gang.CompleteLegendsMission(met: false, objectives: 0b11)!;
        Assert.Equal((0, 0, 0, (PlaneInstance?)null), (result.Fee, result.Bonus, result.Fame, result.Plane));
        Assert.Equal((planes, fame), (gang.Planes.Count, gang.Notoriety.Fame));
        Assert.Equal(entries, gang.Ledger.Entries.Count(e => e.Category == LedgerCategory.ContractFee));
        Assert.Equal(standing, gang.Standing.All);
        Assert.Equal(1, result.Act.NextMission);
    }

    // Colorado's act: an employer moves too, the last mission pays the bonus, and Accipiter Annie waits on objective bit 1.
    [Fact]
    public void TheColoradoAct_MovesAnEmployer_PaysItsBonusLast_AndGatesAPlaneOnItsObjective()
    {
        var tunes = CareerTunes.Default;
        foreach (int objectives in new[] { 0, 0b10 })
        {
            var gang = ActGang(3);
            var results = Enumerable.Range(0, 5).Select(_ => gang.CompleteLegendsMission(met: true, objectives)!).ToList();
            var act = Legends.Shipped[3];
            Assert.Equal(new[] { 0, 0, 0, 0, act.Bonus }, results.Select(r => r.Bonus));
            Assert.Equal(ActOutcome.Done, results[^1].Act.Outcome);

            var cm20 = act.Missions[4];
            Assert.Equal(new Dictionary<string, int> { [cm20.Employer!] = tunes.Heat.StandingGain, [cm20.Target] = -tunes.Heat.StandingTargetLoss }, results[4].Standing);
            Assert.Equal("Minx", results[1].Plane?.Build.Name);
            Assert.Equal(objectives == 0 ? null : "Accipiter Annie", results[3].Plane?.Build.Name);
        }
    }

    // A4: the five planes, each once and on its own mission, built as the campaign's award; no swap mission gives two.
    [Fact]
    public void EachStoryPlane_JoinsTheHangarOnce_OnItsMission_WithItsNamedBuild()
    {
        var expected = new Dictionary<int, (string Name, int Airframe)>
        {
            [1] = ("Jumping Jane", 2), [6] = ("Blue Streak", 3), [12] = ("Red Hot Spender", 7), [16] = ("Minx", 0), [18] = ("Accipiter Annie", 10),
        };
        var granted = new List<(int Seq, PlaneInstance Plane)>();
        for (int i = 0; i < Legends.Shipped.Count; i++)
        {
            var gang = ActGang(i);
            foreach (var mission in Legends.Shipped[i].Missions)
            {
                int before = gang.Planes.Count;
                if (gang.CompleteLegendsMission(met: true, objectives: ~0)!.Plane is { } plane)
                {
                    granted.Add((mission.Seq, plane));
                    Assert.Contains(plane, gang.Planes);
                }

                Assert.Equal(before + (expected.ContainsKey(mission.Seq) ? 1 : 0), gang.Planes.Count);
            }
        }

        Assert.Equal(expected.Keys, granted.Select(g => g.Seq));
        foreach (var (seq, plane) in granted)
        {
            var award = AwardPlanes.Build(expected[seq].Airframe)!;
            award.Name = expected[seq].Name;
            Assert.Equal(CustomPlaneStore.Serialize(award), CustomPlaneStore.Serialize(plane.Build));
        }

        // The Blue Streak keeps its nitrous engine, the one a stock Bloodhawk never has.
        Assert.Equal(4, granted.Single(g => g.Seq == 6).Plane.Build.Engine);
    }

    [Fact]
    public void Defaults_LayTheActsOnWeeks4To28_TheirStopsOnPaydays()
    {
        var gang = Gang(CareerTunes.Default);
        Assert.Equal(new[] { 21, 63, 105, 147, 189 }, gang.Legends.Acts.Select(a => a.Day));
        Assert.All(gang.Legends.Acts, a => Assert.Equal(ActOutcome.Ahead, a.Outcome));

        // Every warning and act day falls on a payday, so a default career's skip stops where it did before the acts.
        Assert.All(gang.Legends.Acts, a => Assert.Equal(0, a.Day % CareerTunes.DaysPerWeek));
        Assert.Equal(0, CareerTunes.Default.Heat.LegendsWarningDays % CareerTunes.DaysPerWeek);
        Assert.Equal(new CareerEvent(CareerEventKind.Payday, 7), gang.NextEvent());
        Assert.Null(gang.Legends.Warned);
    }

    // On by default since C22; the tune off keeps every act shut, a career passing every act day unchanged.
    [Fact]
    public void WithTheTuneOff_TheActsStayShut_PastDay21ContractsStayOpen()
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        var gang = CareerState.New("Default Gang", Seed, new[] { warhawk }, CareerTunes.Quiet with { Heat = CareerTunes.Quiet.Heat with { LegendsOn = false } });
        Assert.True(CareerTunes.Default.Heat.LegendsOn);
        gang.AdvanceDays(22);
        Assert.Null(gang.Legends.Running);
        Assert.All(gang.Legends.Acts, a => Assert.Equal(ActOutcome.Ahead, a.Outcome));
        Assert.Equal(CareerEventKind.Payday, gang.NextEvent().Kind);
        Assert.NotNull(gang.Jobs.Accept(gang.Voyage.Board.Offers[0].Id));
        Assert.Contains("\"legends\"", CareerStore.Serialize(gang), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSkip_StopsAtTheWarning_ThenTheActStartsOnItsDay()
    {
        var gang = Gang(CareerTunes.Quiet with { Heat = CareerTunes.Quiet.Heat with { LegendsWarningDays = 10 } });
        gang.AdvanceDays(10);
        Assert.Equal(new CareerEvent(CareerEventKind.LegendsWarning, 1), gang.NextEvent());
        gang.SkipToNextEvent();
        Assert.Same(gang.Legends.Acts[0], gang.Legends.Warned);

        while (gang.Day < 21)
        {
            gang.SkipToNextEvent();
        }

        Assert.Same(gang.Legends.Acts[0], gang.Legends.Running);
        Assert.Equal(0, gang.Legends.Running!.NextMission);
        Assert.Same(gang.Legends.Acts[1], gang.Legends.Next);
    }

    [Fact]
    public void AwayFromTheRegion_TheActIsSkipped_AndAFarStartTravelsEarly()
    {
        var away = Gang(CareerTunes.Quiet, new CareerOptions(Region: CareerRegion.Colorado));
        away.AdvanceDays(21);
        Assert.Equal(ActOutcome.Skipped, away.Legends.Acts[0].Outcome);
        Assert.Null(away.Legends.Running);
        Assert.Equal(ActOutcome.Ahead, away.Legends.Acts[1].Outcome);

        var early = Gang(CareerTunes.Quiet, new CareerOptions(Region: CareerRegion.Colorado));
        var trip = early.Travel("kapuai");
        Assert.Null(trip.Refusal);
        Assert.True(early.Day < 21, "the trip arrives before the act's day");
        early.AdvanceDays(21 - early.Day);
        Assert.Same(early.Legends.Acts[0], early.Legends.Running);
    }

    [Fact]
    public void DuringAnAct_ContractsAndTripsOutOfItsRegionAreRefused()
    {
        // Enough cash that three weeks' bills leave the fuel for Waimea.
        var gang = Running(CareerTunes.Quiet with { StartingCash = 20_000 });
        Assert.Null(gang.Jobs.Accept(gang.Voyage.Board.Offers[0].Id));
        Assert.Equal("The act keeps the zeppelin in Hawaii", gang.Voyage.TripQuote("neah-bay").Refusal);
        Assert.Null(gang.Voyage.TripQuote("waimea").Refusal);

        Assert.True(gang.Legends.GiveUp());
        Assert.NotNull(gang.Jobs.Accept(gang.Voyage.Board.Offers[0].Id));
    }

    [Fact]
    public void AFailure_KeepsTheActOnItsMission_AMetOneMovesItOn()
    {
        var gang = Running(CareerTunes.Quiet);
        int day = gang.Day;
        var act = gang.CompleteLegendsMission(met: false)!.Act;
        Assert.Equal((ActOutcome.Running, 0, day + CareerTunes.Default.Contracts.SortieDays), (act.Outcome, act.NextMission, gang.Day));

        gang.CompleteLegendsMission(met: true);
        Assert.Equal(1, act.NextMission);
        for (int i = 1; i < act.Act.Missions.Count; i++)
        {
            gang.CompleteLegendsMission(met: true);
        }

        Assert.Equal(ActOutcome.Done, act.Outcome);
        Assert.Null(gang.CompleteLegendsMission(met: true));
    }

    [Fact]
    public void GivingUp_EndsTheAct_AndTheLaterActsStay()
    {
        var gang = Running(CareerTunes.Quiet);
        gang.CompleteLegendsMission(met: true);
        Assert.True(gang.Legends.GiveUp());
        Assert.Equal(ActOutcome.GivenUp, gang.Legends.Acts[0].Outcome);
        Assert.Null(gang.Legends.Running);
        Assert.False(gang.Legends.GiveUp());
        Assert.All(gang.Legends.Acts.Skip(1), a => Assert.Equal(ActOutcome.Ahead, a.Outcome));
        Assert.Same(gang.Legends.Acts[1], gang.Legends.Next);
    }

    // The settled order: an act and a payday's event on one day open the act first, so the act holds the event.
    [Fact]
    public void AnActAndAnEventOnOneDay_TheActFirst_TheEventDueAtItsEnd()
    {
        var gang = Gang(CareerTunes.Quiet with { Travel = CareerTunes.Quiet.Travel with { EventChances = new Dictionary<EventTrigger, double> { [EventTrigger.Payday] = 1.0 } }, Heat = CareerTunes.Quiet.Heat with { LegendsFirstWeek = 2 } });

        // A grievance holds on a sullen crew, so the payday's event fires.
        foreach (var member in gang.Hands.Crew.Skip(1))
        {
            member.Morale = 0;
        }

        gang.AdvanceDays(7);
        Assert.Same(gang.Legends.Acts[0], gang.Legends.Running);
        var held = gang.Legends.HeldEvent;
        Assert.NotNull(held);
        Assert.Null(gang.Jobs.PendingEvent);
        Assert.NotEqual(CareerEventKind.Event, gang.NextEvent().Kind);

        foreach (var _ in gang.Legends.Running!.Act.Missions)
        {
            gang.CompleteLegendsMission(met: true);
        }

        Assert.Equal(ActOutcome.Done, gang.Legends.Acts[0].Outcome);
        Assert.Equal(held, gang.Jobs.PendingEvent);
        Assert.Null(gang.Legends.HeldEvent);
    }

    [Fact]
    public void TheCollectors_HeldThroughAnAct_StillComeDueAtItsEnd()
    {
        var gang = Gang(CareerTunes.Quiet with { Contracts = CareerTunes.Quiet.Contracts with { Collectors = true }, Heat = CareerTunes.Quiet.Heat with { LegendsFirstWeek = 2 } });
        gang.Ledger.TrySpend(gang.Day, LedgerCategory.Event, gang.Ledger.Cash, "broke");
        gang.AdvanceDays(14);
        Assert.Same(gang.Legends.Acts[0], gang.Legends.Running);
        Assert.Equal(CareerEvents.DebtWarning, gang.Legends.HeldEvent?.Id);
        Assert.Equal(DefenceKind.Collectors, gang.Legends.HeldDefence);
        Assert.Null(gang.Jobs.PendingDefence);

        // The hunt raised after them does not displace them.
        gang.Jobs.RaiseDefence(DefenceKind.Hunt);
        Assert.Equal(DefenceKind.Collectors, gang.Legends.HeldDefence);

        Assert.True(gang.Legends.GiveUp());
        Assert.Equal((gang.Voyage.Moored, DefenceKind.Collectors), (gang.Jobs.PendingDefence, gang.Jobs.PendingDefenceKind));
        Assert.Equal(CareerEvents.DebtWarning, gang.Jobs.PendingEvent?.Id);
        Assert.Null(gang.Legends.HeldDefence);
    }

    [Fact]
    public void TheCalendar_RoundTripsTheStore_AndAnOlderSaveLoadsTheDefaultOne()
    {
        var gang = Running(CareerTunes.Quiet);
        gang.CompleteLegendsMission(met: true);
        gang.CompleteLegendsMission(met: true);
        gang.Legends.HeldEvent = new PendingEvent(CareerEvents.DebtWarning, gang.Day);
        gang.Jobs.RaiseDefence(DefenceKind.Hunt);
        string text = CareerStore.Serialize(gang);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal((2, gang.Legends.HeldEvent, DefenceKind.Hunt), (loaded.Legends.Running!.Next, loaded.Legends.HeldEvent, loaded.Legends.HeldDefence));

        // A save from before the calendar loads the default one, the acts whose day it is past skipped.
        var json = JsonNode.Parse(text)!.AsObject();
        json.Remove("legends");
        json["day"] = 30;
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(new[] { ActOutcome.Skipped, ActOutcome.Ahead, ActOutcome.Ahead, ActOutcome.Ahead, ActOutcome.Ahead }, older.Legends.Acts.Select(a => a.Outcome));
        Assert.Equal(63, older.Legends.Next!.Day);
    }

    // B11: a flown mission's planes land as a contract's do, a failed one's too: damage, the wreck, the stock and the flier's credit.
    [Fact]
    public void AFlownMission_LandsItsPlanes_EvenFailed()
    {
        var gang = Running(CareerTunes.Quiet);
        var line = new AmmoLine(2, AmmoKind.ArmourPiercing);
        gang.Hold.AddRounds(line, 100);
        var captain = gang.Hands.Captain;
        var flown = new SortieResult
        {
            PrimaryMet = false,
            Planes = { new PlaneReport { Plane = 0, Pilot = captain.Id, ZoneDamage = new[] { 2, 0, 1, 0 }, Crashed = true, RoundsFired = { [line] = 30 } } },
        };

        var result = gang.CompleteLegendsMission(met: false, flown: flown)!;
        Assert.Equal(new[] { 0 }, result.Flown!.Wrecked);
        Assert.Equal(30, result.Flown.RoundsUsed);
        Assert.Equal(70, gang.Hold.RoundsOf(line));
        Assert.False(gang.Planes[0].CanFly);
        Assert.Equal((1, 1), (gang.Planes[0].Sorties, captain.Sorties));
        Assert.All(result.Flown.Injuries, i => Assert.Same(captain, i.Member));
        Assert.Equal(0, result.Act.Next);

        // No result flown, as A4's callers pass, leaves the planes alone.
        Assert.Null(Running(CareerTunes.Quiet).CompleteLegendsMission(met: true)!.Flown);
    }

    // A wingman killed in a mission costs the survivors as a contract's death does, though no contract weighs the sortie.
    [Fact]
    public void AWingmanKilledInAMission_CostsTheSurvivorsMorale()
    {
        var gang = Gang(CareerTunes.Quiet, planes: 2);
        gang.AdvanceDays(21);
        var dead = gang.Hands.Crew.First(c => c.IsPilot && c.Role != CrewRole.Captain);
        var survivors = gang.Hands.Crew.Where(c => c != dead && c.Role != CrewRole.Captain).ToList();
        Assert.NotEmpty(survivors);
        Assert.True(gang.Tunes.Crew.MoraleDeath > 0);
        var before = survivors.Select(c => c.Morale).ToList();
        var flown = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 1, Pilot = dead.Id, Crashed = true, Injury = InjuryOutcome.Killed } } };

        gang.CompleteLegendsMission(met: true, flown: flown);

        Assert.DoesNotContain(dead, gang.Hands.Crew);
        Assert.Equal(before.Select(m => Math.Max(0, m - gang.Tunes.Crew.MoraleDeath)), survivors.Select(c => c.Morale));
        Assert.All(survivors, c => Assert.Equal(MoraleCause.Killed, c.MoraleCause));
    }

    // B11: the seats a mission flies, the captain's and the gang wingman's with their pilots, slug loaded and the options carried.
    [Fact]
    public void LegendsSeats_TheCaptainAndAWingman_RefusedWithNoActOrAnUnfitSeat()
    {
        var gang = Gang(CareerTunes.Quiet, new CareerOptions(Ironman: true), planes: 2);
        Assert.Null(CareerSorties.LegendsOf(gang, 0, null, null, out string? refusal));
        Assert.Equal("No act running", refusal);

        gang.AdvanceDays(21);
        int pilot = gang.Hands.Crew.First(c => c.IsPilot && c.IsFit && c != gang.Hands.Captain).Id;
        var seats = CareerSorties.LegendsOf(gang, 0, 1, pilot, out refusal);
        Assert.Null(refusal);
        Assert.Equal((2, 1, true, false), (seats!.Value.Seats!.Count, seats.Value.Wingmen, seats.Value.Ironman, seats.Value.SecondChances));
        Assert.Equal((0, gang.Hands.Captain.Id, 1, pilot), (seats.Value.Seats[0].Plane, seats.Value.Seats[0].Pilot!.Id, seats.Value.Seats[1].Plane, seats.Value.Seats[1].Pilot!.Id));
        Assert.All(seats.Value.Seats, s => Assert.NotNull(s.Fit));

        Assert.Single(CareerSorties.LegendsOf(gang, 1, null, null, out _)!.Value.Seats!);
        Assert.Null(CareerSorties.LegendsOf(gang, 0, 0, pilot, out refusal));
        Assert.Equal("The wingman's plane cannot fly", refusal);
        Assert.Null(CareerSorties.LegendsOf(gang, 0, 1, gang.Hands.Captain.Id + 999, out refusal));
        Assert.Equal("No fit pilot for the wingman's plane", refusal);

        // The launch spec: a campaign mission on no profile, the seats riding it, no contract generated.
        var spec = Spec.SessionSpec.FromLegends(Spec.SessionSpec.Parse(new[] { "--det" }), 1, seats.Value, new[] { StockAirframes.Node(10) });
        Assert.Equal(("", (int?)1, false), (spec.World.CampaignProfile, spec.World.CampaignMissionSeq, spec.World.Career));
        Assert.Equal(seats, spec.World.Legends);
        Assert.Null(Spec.SessionSpec.FromCampaign(spec, "Pilot", 1, new[] { StockAirframes.Node(10) }, 1).World.Legends);
    }

    // B14: each co-op guest's spare, the host's pick settled among the gang's free planes as the campaign's co-op settles its hangar.
    [Fact]
    public void GuestSpares_SettleTheHostsPicksAmongTheFreePlanes_RefusingANonSpare()
    {
        var gang = Gang(CareerTunes.Quiet, planes: 4);
        gang.AdvanceDays(21);
        int pilot = gang.Hands.Crew.First(c => c.IsPilot && c.IsFit && c != gang.Hands.Captain).Id;
        var seats = CareerSorties.LegendsOf(gang, 0, 1, pilot, out _)!.Value;
        gang.Planes[3].Damage(ArmourZone.Tail, 2);
        const int none = CoopPlanePool.Unpicked;

        var spares = CareerSorties.GuestSpares(gang, seats, new[] { 3, none }, null, out string? refusal);

        Assert.Null(refusal);
        Assert.Equal(new[] { 3, 2 }, spares!.Select(s => s.Plane));
        Assert.Equal(gang.Planes[3].ZoneDamage(ArmourZone.Tail), spares![0].ZoneDamage[(int)ArmourZone.Tail]);
        Assert.All(spares, s => Assert.True(s.Pilot == null && s.Guest == null && s.Fit!.PylonFor(1) == LoadoutChoice.None));
        Assert.Equal(new[] { 2, 3 }, CareerSorties.GuestSpares(gang, seats, new[] { 2, 2 }, null, out _)!.Select(s => s.Plane));
        Assert.Null(CareerSorties.GuestSpares(gang, seats, new[] { 1 }, null, out refusal));
        Assert.Equal("A guest's plane is no spare", refusal);
    }

    // A Legends guest left without a spare flies the campaign co-op's stock plane on loan, and the loan never reaches the hangar.
    [Fact]
    public void ALegendsGuestWithNoSpare_FliesALoaner_AndTheHangarKeepsNoTraceOfIt()
    {
        var gang = Gang(CareerTunes.Quiet, planes: 3);
        gang.AdvanceDays(21);
        int pilot = gang.Hands.Crew.First(c => c.IsPilot && c.IsFit && c != gang.Hands.Captain).Id;
        var sortie = CareerSorties.LegendsOf(gang, 0, 1, pilot, out _)!.Value;
        var spares = CareerSorties.GuestSpares(gang, sortie, new[] { CoopPlanePool.Unpicked, CoopPlanePool.Unpicked }, null, out string? refusal);
        var roster = Enumerable.Range(0, 3).Select(s => new NetSeat { SeatIndex = s, PeerId = s + 1, FlownHere = s == 0, PlaneNode = "player_warhawk" }).ToArray();

        var (field, seated) = Launch.SeatFields.CareerGuestField(roster, sortie, null, spares);

        Assert.Null(refusal);
        Assert.Equal(new[] { 0, 1, 2, SortieOrder.LoanPlane(3) }, seated.Seats!.Select(s => s.Plane));
        Assert.Equal(new int?[] { null, null, 1, 2 }, seated.Seats!.Select(s => s.Guest));
        var loaner = seated.Seats![3];
        Assert.Equal((CoopPlanePool.StockAirframe, 0, (int?)null), (loaner.Build.Airframe, loaner.ZoneDamage.Sum(), loaner.Pilot?.Id));
        Assert.Equal(StockAirframes.Node(CoopPlanePool.StockAirframe), field[2].PlaneNode);

        var before = gang.Planes.Select(p => (p.Build.Name, p.Sorties)).ToList();
        var flown = new SortieResult
        {
            PrimaryMet = true,
            Planes =
            {
                new PlaneReport { Plane = 0, Pilot = gang.Hands.Captain.Id, ZoneDamage = new[] { 0, 0, 0, 0 } },
                new PlaneReport { Plane = 1, Pilot = pilot, ZoneDamage = new[] { 0, 0, 0, 0 } },
                new PlaneReport { Plane = 2, Guest = 1, ZoneDamage = new[] { 0, 0, 0, 0 } },
                new PlaneReport { Plane = loaner.Plane, Guest = 2, ZoneDamage = new[] { 9, 9, 9, 9 }, Crashed = true },
            },
        };

        var result = gang.CompleteLegendsMission(met: true, flown: flown)!;

        Assert.Empty(result.Flown!.Wrecked);
        Assert.Equal(before.Select(b => b.Name), gang.Planes.Select(p => p.Build.Name));
        Assert.Equal(before.Select(b => b.Sorties + 1), gang.Planes.Select(p => p.Sorties));
        Assert.All(gang.Planes, p => Assert.True(p.CanFly));
    }

    // A rebel flies its gang plane against the gang, so no guest takes that plane as a spare.
    [Fact]
    public void GuestSpares_LeaveARebelsPlaneOut()
    {
        var gang = Gang(CareerTunes.Quiet, planes: 3);
        gang.AdvanceDays(21);
        int pilot = gang.Hands.Crew.First(c => c.IsPilot && c.IsFit && c != gang.Hands.Captain).Id;
        var sortie = CareerSorties.LegendsOf(gang, 0, 1, pilot, out _)!.Value;
        var picks = new[] { CoopPlanePool.Unpicked };

        var free = CareerSorties.GuestSpares(gang, sortie, picks, null, out _)!;
        var rebelled = CareerSorties.GuestSpares(gang, sortie with { Rebels = new[] { sortie.Seats![1] with { Plane = 2 } } }, picks, null, out _)!;

        Assert.Equal(2, free.Single().Plane);
        Assert.True(rebelled.Single().Plane < 0);
    }

    // B14: the guests' spares ride after the gang's seats, and the authored wingman's seat stays the gang's. The guest's word
    // launches the campaign's co-op over no profile in its spare.
    [Fact]
    public void LegendsGuests_FlyTheirSparesBesideTheGang_AndTheWordLaunchesEachInItsOwn()
    {
        var gang = Gang(CareerTunes.Quiet, planes: 3);
        gang.AdvanceDays(21);
        var solo = CareerSorties.LegendsOf(gang, 0, null, null, out _)!.Value;
        var spares = CareerSorties.GuestSpares(gang, solo, new[] { 2, 1 }, null, out _)!;
        var roster = new[]
        {
            new NetSeat { SeatIndex = 0, PeerId = 1, FlownHere = true, PlaneNode = "player_warhawk" },
            new NetSeat { SeatIndex = 1, PeerId = 2, FlownHere = false, PlaneNode = "player_devastator" },
            new NetSeat { SeatIndex = 2, PeerId = 3, FlownHere = false, PlaneNode = "player_devastator" },
        };

        var (field, seated) = Launch.SeatFields.CareerGuestField(roster, solo, null, spares);

        Assert.Equal(solo.Wingmen, seated.Wingmen);
        Assert.Equal(new int?[] { null, 1, 2 }, seated.Seats!.Select(s => s.Guest));
        Assert.Equal(new[] { 0, 2, 1 }, seated.Seats!.Select(s => s.Plane));
        Assert.Equal(StockAirframes.Node(10), field[1].PlaneNode);

        var cli = Spec.SessionSpec.Parse(new[] { "--mute" });
        var host = Spec.SessionSpec.FromLegends(cli, 1, seated, new[] { StockAirframes.Node(10) });
        var word = CareerCoop.Read(CareerCoop.Write(CareerCoop.Of(host.World)!))!;
        Assert.Equal((int?)1, word.Legends);
        var guest = CareerCoop.GuestSpec(cli, word, 2)!;
        Assert.Equal(("", (int?)1, false, (CareerSortieSpec?)null), (guest.World.CampaignProfile, guest.World.CampaignMissionSeq, guest.World.Career, guest.World.CareerSortie));
        Assert.Equal(seated.Seats!.Select(s => (s.Plane, s.Guest)), guest.World.Legends!.Value.Seats!.Select(s => (s.Plane, s.Guest)));
        Assert.Equal(gang.Planes[1].Build.Name, guest.Aircraft.MenuCustomPlanes[0]!.Name);
        Assert.Null(CareerCoop.GuestSpec(cli, word, 3));
    }

    // B11 under Ironman: the launch is saved, and a process dying in flight settles on the next open as the failed mission.
    [Fact]
    public void AnIronmanLegendsLaunch_SettlesOnTheNextOpen_AsTheFailedMission()
    {
        var gang = Gang(CareerTunes.Quiet, new CareerOptions(Ironman: true));
        gang.AdvanceDays(21);
        var seats = CareerSorties.LegendsOf(gang, 0, null, null, out _)!.Value;
        Assert.False(Running(CareerTunes.Quiet).Jobs.MarkLaunch(0, seats));
        Assert.True(gang.Jobs.MarkLaunch(0, seats));
        int day = gang.Day;
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        store.Save(gang);
        Assert.Equal(0, store.Load(gang.Name)!.Jobs.LaunchLegends);

        var feature = new UI.Menu.CareerFeature(() => store);
        Assert.True(feature.Open(gang.Name));
        var settled = feature.Current!;
        Assert.Equal((null, (int?)null), (settled.Jobs.Launch, settled.Jobs.LaunchLegends));
        Assert.Equal((1, day + settled.Tunes.Contracts.SortieDays, 0), (settled.Planes[0].Sorties, settled.Day, settled.Legends.Running!.Next));
        Assert.DoesNotContain(settled.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee);
        Assert.Null(store.Load(gang.Name)!.Jobs.Launch);

        // A quit counts as that failure; a landed result clears the launch.
        var quit = new SortieEnding(true, Array.Empty<MissionObjective>(), false, true, 1f, new SortieResult { PrimaryMet = true });
        Assert.True(gang.Jobs.MarkLaunch(0, seats));
        Assert.False(gang.Jobs.Counted(quit).Result.PrimaryMet);
        gang.CompleteLegendsMission(met: false);
        Assert.Null(gang.Jobs.Launch);
    }

    // C22: the Chart names the act only with the calendar on. The warning shows in the coming events and on its region's
    // ports. Once it runs, the telegram and FLY THE ACT name it, and the event sortie's row stands down.
    [Fact]
    public void TheHub_NamesTheAct_OnlyWithTheCalendarOn()
    {
        var gang = Gang(CareerTunes.Quiet);
        var off = CareerState.New("Off Gang", Seed, new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1 } }, CareerTunes.Quiet with { Heat = CareerTunes.Quiet.Heat with { LegendsOn = false } });
        var kapuai = CareerPorts.All.First(p => p.Region == CareerRegion.Hawaii);
        int warned = 21 - CareerTunes.Quiet.Heat.LegendsWarningDays;
        gang.AdvanceDays(warned);
        off.AdvanceDays(warned);
        Assert.Contains("Legends: Hawaii act, day 21", CareerChartContent.Coming(gang));
        Assert.Contains("Legends: Hawaii act, day 21", CareerMapContent.PortTag(gang, kapuai));
        Assert.Null(CareerBridgeContent.FlyAct(gang));

        gang.AdvanceDays(21 - gang.Day);
        off.AdvanceDays(21 - off.Day);
        int count = Legends.Shipped[0].Missions.Count;
        Assert.Equal(new[] { $"Legends: Hawaii act, mission 1 of {count}", "seq 0" }, CareerChartContent.Orders(gang, seq => "seq " + seq).Take(2));
        Assert.Equal("FLY THE ACT", CareerBridgeContent.FlyAct(gang)?.Label);
        Assert.Null(CareerBridgeContent.EventSortie(gang));

        Assert.Null(CareerBridgeContent.FlyAct(off));
        Assert.DoesNotContain(CareerChartContent.Orders(off).Concat(CareerChartContent.Coming(off)).Concat(CareerMapContent.PortTag(off, kapuai)),
            line => line.StartsWith("Legends", StringComparison.Ordinal));
    }

    // C22: the act's mission page orders no contract, its seats' loads reach the launch, and Ironman saves them.
    [Fact]
    public void ALegendsOrder_FliesNoContract_AndCarriesItsLoads()
    {
        Assert.Null(SortieOrder.Create(Gang(CareerTunes.Quiet), new[] { SeatPick.Slug(0) }, _ => 0, out string? refusal, legends: true));
        Assert.Equal("No act running", refusal);

        var gang = Gang(CareerTunes.Quiet, new CareerOptions(Ironman: true), planes: 2);
        gang.AdvanceDays(21);
        var order = SortieOrder.Create(gang, new[] { SeatPick.Slug(0) }, _ => 0, out refusal, legends: true);
        Assert.True(order != null, refusal);
        Assert.Null(order!.Contract);
        var spec = CareerSorties.LegendsOf(gang, order, out refusal);
        Assert.True(spec != null, refusal);
        Assert.Equivalent(order.Seats[0].Fit(), spec!.Value.Seats![0].Fit);

        Assert.True(gang.Jobs.MarkLaunch(order, 0));
        Assert.Equal(0, gang.Jobs.LaunchLegends);

        // Its co-op guests draw on the hold after the gang, in their spare and a loaner, and Ironman saves their loads too.
        const string rocket = "wep_06";
        const int rack = 4;
        gang.Hold.AddRockets(rocket, 2 * rack);
        var loaner = CareerSorties.LoanerBuild(null);
        (loaner.LeftHardpoints, gang.Planes[1].Build.LeftHardpoints) = (1, 2);
        SeatPick Loaded(int plane, params string?[] pylons) => SeatPick.Slug(plane) with { Pylons = pylons };
        order = SortieOrder.Create(gang, new[] { SeatPick.Slug(0) }, _ => rack, out refusal, legends: true,
            guests: new[] { (Loaded(1, rocket, rocket), (CustomPlaneDef?)null), (Loaded(SortieOrder.LoanPlane(2), rocket), loaner) });
        Assert.True(order != null, refusal);
        var guests = CareerSorties.GuestSeatsOf(gang, order!);
        Assert.Equal(new[] { 1, SortieOrder.LoanPlane(2) }, guests.Select(g => g.Plane));
        Assert.All(guests, g => Assert.Null(g.Pilot));
        Assert.Equal(new[] { rocket, rocket, LoadoutChoice.None }, new[] { guests[0].Fit!.WingCellFor(0), guests[0].Fit!.WingCellFor(1), guests[1].Fit!.WingCellFor(0) });
        Assert.True(gang.Jobs.MarkLaunch(order!, 0));
        Assert.Equal(new int?[] { gang.Hands.Captain.Id, null, null }, gang.Jobs.Launch!.Select(p => p.Pilot));
        Assert.Equal(2 * rack, gang.Jobs.Launch![1].RocketsFired[rocket]);
    }

    // C22: the act's debrief bills the Legends fee and the plane kept in the contract's place, and names the mission.
    [Fact]
    public void TheActsDebrief_BillsItsFeeAndPlane_InTheContractsPlace()
    {
        var gang = Running(CareerTunes.Quiet);
        gang.CompleteLegendsMission(met: true);
        var flown = new SortieResult { PrimaryMet = true, Objectives = 0b11, Planes = { new PlaneReport { Plane = 0, Pilot = gang.Hands.Captain.Id, ZoneDamage = new[] { 0, 0, 0, 0 } } } };
        var legends = gang.CompleteLegendsMission(true, 0b11, flown)!;
        var ending = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, flown);
        var page = new CareerDebriefPage(gang, null, ending, legends.Flown!, CampaignLayout.Fallback, _ => "rounds", id => id) { Legends = legends, MissionName = "Hawaii Mission" };

        Assert.Equal(new[] { "Legends, Hawaii act:", "Hawaii Mission.", "Mission met." }, page.ObjectiveLines.Take(3));
        Assert.Contains(("Legends fee", string.Create(CultureInfo.InvariantCulture, $"${Legends.Shipped[0].Missions[1].Fee:N0}")), page.BillRows);
        Assert.Contains(("Plane kept", "Jumping Jane"), page.BillRows);
        Assert.DoesNotContain(page.BillRows, row => row.Title == "Contract fee");
    }

    /// <summary>Binds <see cref="Legends.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        Legends.Shipped = Legends.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_legends.json"));

    // A Kapuai gang on its first act's day, the act running.
    private static CareerState Running(CareerTunes tunes)
    {
        var gang = Gang(tunes);
        gang.AdvanceDays(21);
        Assert.NotNull(gang.Legends.Running);
        return gang;
    }

    // A gang started in act <paramref name="index"/>'s region, the acts a week apart from week 2, so that act runs and every earlier one is skipped.
    private static CareerState ActGang(int index)
    {
        var gang = Gang(CareerTunes.Quiet with { Heat = CareerTunes.Quiet.Heat with { LegendsFirstWeek = 2, LegendsWeeksApart = 1 } }, new CareerOptions(Region: Legends.Shipped[index].Region));
        gang.AdvanceDays((index + 1) * CareerTunes.DaysPerWeek);
        Assert.Same(gang.Legends.Acts[index], gang.Legends.Running);
        return gang;
    }

    private static CareerState Gang(CareerTunes tunes, CareerOptions? options = null, int planes = 1)
    {
        var warhawks = Enumerable.Range(0, planes).Select(i =>
        {
            var warhawk = new CustomPlaneDef { Name = i == 0 ? "Rusty" : $"Rusty {i + 1}", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
            warhawk.Guns[0] = new GunChoice(2, false);
            return warhawk;
        }).ToArray();
        return CareerState.New("Legends Gang", Seed, warhawks, tunes with { Heat = tunes.Heat with { LegendsOn = true } }, options);
    }
}
