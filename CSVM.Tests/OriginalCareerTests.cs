using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's rules as its screens show them, on the layout fixture. Among them are the CAREER door, a hurt
/// captain, a waiting prize, a pool left on reopening, a finished career and the chart's refusals. The
/// debrief's words are read from its report (<see cref="CareerSortieDebrief.Report"/>), which holds every line of the
/// debrief (<see cref="OriginalLogbookTests"/>). The logbook's drawing is that class's.</summary>
public class OriginalCareerTests
{
    private static readonly AceNames Names =
        AceNames.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));

    [Fact]
    public void TheCareerDoor_StandsOnlyOverACareerFeature()
    {
        Assert.DoesNotContain(Plain().Rows, r => r.Key == OriginalShell.CareerKey);
        Assert.Contains(Shell(out _).Rows, r => r.Key == OriginalShell.CareerKey);
    }

    [Fact]
    public void AHurtCaptain_GreysFly_AndTheChartsSkipCountsTheDays()
    {
        var shell = Bridge(out var career);
        var captain = career.Current!.Hands.Captain;
        (captain.Injury, captain.InjuryDaysLeft) = (InjuryState.Wounded, 3);
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Press(shell, Offer(0));
        Press(shell, CareerContractsPage.AcceptKey);

        Assert.False(Row(shell, CareerContractsPage.FlyKey).Enabled);
        Assert.Contains("The captain is hurt, fit in 3 days.", Lines(shell));
        Press(shell, OriginalLogbookScreen.TabKey(0));
        Assert.Equal("SKIP TO CAPTAIN FIT (3 DAYS)", Row(shell, CareerBridgePage.SkipKey).Label);

        Press(shell, CareerBridgePage.SkipKey);
        Assert.Equal(3, career.Current.Day);
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Assert.True(Row(shell, CareerContractsPage.FlyKey).Enabled);
    }

    [Fact]
    public void Accept_IsRefusedWithItsReason_WhileAPrizeWaits()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(career.Accept(state.Voyage.Board.Offers[0].Id));
        var result = new SortieResult { PrimaryMet = true };
        result.Prizes.Add(new CapturedPrize(PrizeKind.Zeppelin, "multiplayer1zep"));
        career.CompleteSortie(state.Jobs.ActiveContract!, result);
        Assert.True(state.Spoils.PrizePending);

        Press(shell, OriginalLogbookScreen.TabKey(1));
        Press(shell, Offer(0));
        Press(shell, CareerContractsPage.MoreRowPrefix + "0");
        Assert.False(Row(shell, CareerContractsPage.AcceptKey).Enabled);
        Assert.Contains("A captured zeppelin waits on the ZEPPELIN page.", Lines(shell));
        Assert.False(career.Accept(state.Voyage.Board.Offers[0].Id, new Negotiation(1, 0, 0)));
        Assert.Null(state.Jobs.ActiveContract);
    }

    [Fact]
    public void AnUnpickedPool_WaitsOnTheSalvageSheetWhenTheGangReopens_AndDoneHandsItOver()
    {
        var shell = Bridge(out var career);
        Salvaged(career);
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Press(shell, CareerRosterPage.GangRowPrefix + "0");

        Press(shell, CareerRosterShelf.OpenKey);

        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        Assert.NotEmpty(career.Current!.Spoils.Salvage);
        Press(shell, CareerSortieDebrief.SalvageDoneKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Empty(career.Current.Spoils.Salvage);
    }

    [Fact]
    public void AFinishedCareer_RaisesNoEventBox_GreysWaitAndTheSkip_AndTheRosterMarksIt()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Finished = true;
        state.Jobs.PendingEvent = new PendingEvent("stowaway", state.Day, Rival: state.Rivals.All[0].Faction);
        career.Save();

        Press(shell, OriginalLogbookScreen.TabKey(3));
        Press(shell, OriginalLogbookScreen.TabKey(0));
        Assert.Null(shell.Dialog);
        Assert.False(Row(shell, CareerBridgePage.SkipKey).Enabled);
        Assert.False(Row(shell, CareerBridgePage.WaitKey).Enabled);
        Assert.False(career.Wait());
        Assert.False(career.AnswerEvent(0));

        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Equal("Rusty Gulls (finished)", Row(shell, CareerRosterPage.GangRowPrefix + "0").Label);
    }

    [Fact]
    public void TheChart_GreysTravelUnderAContractOrRaiders_AndNamesWhy()
    {
        var shell = Bridge(out var career);
        career.Accept(career.Current!.Voyage.Board.Offers[0].Id);
        Press(shell, CareerChartPage.PortRowPrefix + PortIndex("sky-haven"));

        Assert.False(Row(shell, CareerChartPage.TravelKey).Enabled);
        Assert.Contains("Fly the contract or abandon it first", Lines(shell));
        Assert.Equal("Fly the contract or abandon it first", career.Travel("sky-haven")!.Value.Refusal);
        Assert.Equal(("kapuai", 0), (career.Current.Voyage.Moored.Id, career.Current.Day));

        career.Abandon();
        career.Current.Jobs.PendingDefence = career.Current.Voyage.Moored;
        Assert.False(Row(shell, CareerChartPage.TravelKey).Enabled);
        Assert.Contains("Raiders are closing in!", Lines(shell));
        Assert.DoesNotContain("Fly the contract or abandon it first", Lines(shell));
    }

    [Fact]
    public void TheChartWindow_MatchesTheCommittedGroundsHeader()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_map_ground.json")));
        var window = CareerChartPage.Chart;
        var image = doc.RootElement.GetProperty("images").GetProperty("chart");
        Assert.Equal(
            (image.GetProperty("west").GetDouble(), image.GetProperty("east").GetDouble(), image.GetProperty("south").GetDouble(), image.GetProperty("north").GetDouble()),
            (window.West, window.East, window.South, window.North));

        // The sheet is the map inset by its margin, at one scale to the board's authored pixels.
        double margin = image.GetProperty("margin").GetDouble();
        double scale = (image.GetProperty("width").GetDouble() - (2 * margin)) / window.Width;
        Assert.Equal(image.GetProperty("height").GetDouble() - (2 * margin), window.Height * scale, 1);
        Assert.Equal(CareerChartPage.ChartMargin, margin / scale, 2);
        Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", image.GetProperty("file").GetString()!)));
        Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", image.GetProperty("mask").GetString()!)));
    }

    [Fact]
    public void TheHold_ListsNoKindWhenItHoldsNothing()
    {
        var shell = Bridge(out var career);
        var hold = career.Current!.Hold;
        Assert.Empty(hold.Rounds);
        Assert.Empty(hold.Rockets);
        Assert.Empty(hold.Guns);
        Assert.Empty(hold.Engines);

        Press(shell, OriginalLogbookScreen.TabKey(2));
        Press(shell, CareerHangarSpread.HoldKey);

        var lines = Lines(shell);
        Assert.Contains("THE HOLD", lines);
        Assert.Contains("PARTS", lines);
        Assert.DoesNotContain("ROUNDS", lines);
        Assert.DoesNotContain("ENGINES", lines);
        Assert.DoesNotContain(lines, l => l.Contains("slug", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheMarket_NamesTheMooredPort_AndABrokerInPort()
    {
        var shell = Bridge(out var career);
        career.Current!.Market.RestoreBroker(career.Current.Voyage.Moored);

        Press(shell, OriginalLogbookScreen.TabKey(4));

        Assert.Contains("Kapuai Islands, Hawaii: no shipyard", Lines(shell));
        Assert.Contains("Broker in port: parts sell at 60 %.", Lines(shell));
    }

    [Fact]
    public void TheBoard_NamesEachOffersSides_AndTheEmployersTierWhereItChangesTheTerms()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(1));
        var lines = Lines(shell);
        // An air race has no target, so it names its host alone.
        Assert.All(state.Voyage.Board.Offers, o => Assert.Contains(Name(o.EmployerFaction) + (o.TargetFaction == null ? string.Empty : " vs " + Name(o.TargetFaction)), lines));

        // A neutral employer changes no term, so THE JOB says none.
        var offer = state.Voyage.Board.Offers[0];
        Press(shell, Offer(0));
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Standing terms", StringComparison.Ordinal));

        // Disliked, the tier stands beside the employer and THE JOB says what it does; trusted, the same.
        state.Standing.Change(offer.EmployerFaction, -30);
        lines = Lines(shell);
        Assert.Contains(Name(offer.EmployerFaction) + " (disliked) vs " + Name(offer.TargetFaction), lines);
        Assert.Contains("Standing terms: fee x0.85, -1 point", lines);
        state.Standing.Change(offer.EmployerFaction, 100);
        lines = Lines(shell);
        Assert.Contains(Name(offer.EmployerFaction) + " (trusted) vs " + Name(offer.TargetFaction), lines);
        Assert.Contains("Standing terms: +2 points, richer work", lines);
    }

    [Fact]
    public void TheBriefing_IsTheEmployersStoryAlone_WhichSaysWhereToGo()
    {
        Bridge(out var career);
        var offer = career.Current!.Voyage.Board.Offers[0];
        Assert.True(career.Accept(offer.Id));
        var mission = new MissionSpec
        {
            Job = offer.Job,
            Threat = offer.Threat,
            Seed = offer.Seed,
            Centre = new Vector3(0f, 0f, -4000f),
            PlayerStart = Vector3.Zero,
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            Enemies = Array.Empty<EnemyFlight>(),
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = Array.Empty<MissionObjective>(),
            ReserveTrigger = ReserveTrigger.TimeElapsed,
            ReserveDelaySeconds = 120,
            Budget = 0,
            Spent = 0,
        };

        var briefing = new CareerSortieDraft(career, mission, null, _ => 0).Briefing;

        // The employer's story says the job, its sides and where to go, the area lying north of the start.
        Assert.Contains("north", Assert.Single(briefing), StringComparison.Ordinal);

        // It names the ship the job is about, the client's or the one to take.
        string Told(MissionSpec flown) => Assert.Single(new CareerSortieDraft(career, flown, null, _ => 0).Briefing);
        Assert.Contains(" Our ship is the Winter Lapwing.", Told(mission with { ClientName = "Winter Lapwing" }), StringComparison.Ordinal);
        Assert.Contains(" The ship you want is the Winter Lapwing.", Told(mission with { EnemyZeppelinName = "Winter Lapwing" }), StringComparison.Ordinal);
    }

    [Fact]
    public void ADraftWithALoanSeat_ReadsTheLoansBuild_WhereAGangPlaneWouldBe()
    {
        // C21: the flight check's helpers read a loan seat's build from the loans, not the hangar (a negative plane crashed them).
        Bridge(out var career);
        Assert.True(career.Accept(career.Current!.Voyage.Board.Offers[0].Id));
        var stock = Flight.Weapons.StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));
        var loans = new CustomPlaneDef?[] { null, SortieOrder.Loan("Fury", stock) };
        var draft = new CareerSortieDraft(career, null, null, _ => 0, loans: loans);
        Assert.Equal(2, draft.Seats);
        Assert.Equal(SortieOrder.LoanPlane(1), draft.Picks[1].Plane);
        Assert.Same(loans[1], draft.BuildOf(draft.Picks[1].Plane));
        Assert.NotEmpty(draft.LoadRows(1));
        Assert.False(draft.CanSeatPlane(draft.Picks[1].Plane));
        var order = draft.Order(out string? refusal);
        Assert.True(order != null, refusal);
        Assert.Same(loans[1], order!.Seats[1].Loan);
        _ = draft.RearmLines(_ => true);
    }

    [Fact]
    public void TheDebrief_WordsEachCrashInjury()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var (captain, pilot) = (state.Hands.Captain, state.Hands.Crew.Single(c => c.IsPilot));
        var contract = state.Voyage.Board.Offers[0];
        career.Accept(contract.Id);
        var result = new SortieResult
        {
            PrimaryMet = false,
            Planes =
            {
                new PlaneReport { Plane = 0, Pilot = captain.Id, Crashed = true, Bailed = true },
                new PlaneReport { Plane = 1, Pilot = pilot.Id, Crashed = true },
            },
        };
        var outcome = career.CompleteSortie(contract, result)!;
        var injuries = outcome.Injuries.ToDictionary(i => i.Member.Id);
        var ending = new SortieEnding(false, Array.Empty<MissionObjective>(), true, false, 60f, result);

        // Whatever the seed rolled, the report words it. The calendar moved the sortie's days and no more, and a
        // captain still hurt after them is laid up.
        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome)));
        var report = Report(shell);
        Assert.Contains(report, l => l.StartsWith("    Captain: ", StringComparison.Ordinal));
        Assert.Contains(report, l => l.StartsWith("    " + pilot.Name + ": ", StringComparison.Ordinal));
        Assert.Equal(state.Tunes.SortieDays, state.Day);
        Assert.Equal(Math.Max(0, injuries[captain.Id].Days - state.Tunes.SortieDays), captain.InjuryDaysLeft);
        Assert.Equal(state.Hands.CaptainDaysToFit > 0, report.Any(l => l.Contains("no contract until fit", StringComparison.Ordinal)));

        foreach (var (injury, text) in new[]
        {
            (new CrewInjury(captain, InjuryOutcome.Unhurt, 0, null), "    Captain: unhurt"),
            (new CrewInjury(captain, InjuryOutcome.Wounded, 4, null), "    Captain: wounded, 4 days"),
            (new CrewInjury(captain, InjuryOutcome.BadlyHurt, 21, null), "    Captain: badly hurt, 21 days"),
            (new CrewInjury(pilot, InjuryOutcome.Killed, 0, null), "    " + pilot.Name + ": killed"),
            (new CrewInjury(pilot, InjuryOutcome.BadlyHurt, 28, PilotSkill.SteadyHand), "    SteadyHand down a point"),
        })
        {
            Assert.True(shell.Logbook.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome with { Injuries = new[] { injury } })));
            Assert.Contains(text, Report(shell));
        }
    }

    [Fact]
    public void TheDebrief_ListsTheStandingHeatAndFameTheSortieMoved()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var contract = state.Voyage.Board.Offers[0];
        Assert.True(career.Accept(contract.Id));
        var result = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id } } };

        var outcome = career.CompleteSortie(contract, result)!;

        // The outcome reads back what moved, against a career that started at 0 everywhere.
        Assert.Equal(state.Standing.All.OrderBy(s => s.Key), outcome.Standing.OrderBy(s => s.Key));
        Assert.Equal(state.Tunes.StandingGain, outcome.Standing[contract.EmployerFaction!]);
        Assert.Equal(-state.Tunes.StandingTargetLoss, outcome.Standing[contract.TargetFaction!]);
        Assert.Equal((state.Notoriety.Heat, state.Notoriety.Fame), (outcome.Heat, outcome.Fame));
        Assert.True(outcome.Fame > 0);

        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 200f, result), outcome)));
        var texts = Report(shell);
        int standing = texts.IndexOf("Standing");
        Assert.True(standing >= 0, "a Standing heading");
        Assert.Contains("  " + Name(contract.EmployerFaction), texts);
        Assert.Contains(FormattableString.Invariant($"+{state.Tunes.StandingGain}"), texts);
        Assert.Contains("  " + Name(contract.TargetFaction), texts);
        Assert.Contains(FormattableString.Invariant($"-{state.Tunes.StandingTargetLoss}"), texts);
        Assert.Equal(2, outcome.Standing.Count);
        Assert.Contains("Fame", texts);
        Assert.Contains("+" + outcome.Fame.ToString(CultureInfo.InvariantCulture), texts);
        Assert.Equal(outcome.Heat != 0, texts.Contains("Heat"));
    }

    [Fact]
    public void TheDebrief_NamesTheAcesFatesTheThirdPartiesTheDoubleCross_AndATraitorFlownOffWithItsPlane()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        CareerPoseAid.FillSeats(state);
        state.Zeppelin.SetLevel(ZeppelinModule.Brig, CSVM.Session.Career.Zeppelin.MaxLevel);
        var contract = state.Voyage.Board.Offers.First(o => ContractModifiers.AmbushSuits(o.Job));
        Assert.True(career.Accept(contract.Id));
        var fliers = state.Hands.Crew.Where(c => c.IsPilot).Select(c => c.Id).Prepend(state.Hands.Captain.Id).ToList();
        var names = state.Planes.Select(p => p.Build.Name).ToList();
        var traitor = state.Hands.Crew.Single(c => c.Id == fliers[1]);
        var aces = state.Rivals.Aces.Where(a => a.Available(state.Week)).Take(3).ToList();
        var guns = new GunChoice[4];
        var result = new SortieResult
        {
            PrimaryMet = true,
            Planes = Enumerable.Range(0, 3).Select(i => new PlaneReport { Plane = i, Pilot = fliers[i] }).ToList(),
            Turned = traitor.Id,
            EnemyDowns =
            {
                new EnemyDown(aces[0].Airframe, guns, 0, new Dictionary<string, int>(), true, Bailed: false, ByGang: true, Ace: aces[0].Id),
                new EnemyDown(aces[1].Airframe, guns, 0, new Dictionary<string, int>(), true, Bailed: true, ByGang: true, Ace: aces[1].Id),
            },
            AcesAlive = { aces[2].Id },
            ThirdParties = { (ThirdParty.Hunters, "sacred-trust"), (ThirdParty.PirateHunters, "studio-security"), (ThirdParty.Rival, "medusa"), (ThirdParty.Support, contract.EmployerFaction) },
        };

        var outcome = career.CompleteSortie(contract, result)!;

        // The traitor flew off with the second plane, so the third report's plane now stands second in the hangar.
        Assert.Equal(names.Count - 1, state.Planes.Count);
        var crossed = contract with { DoubleCross = true };
        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(crossed, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, result), outcome)));
        var report = Report(shell);
        foreach (string said in new[]
        {
            "Double-cross: " + Name(contract.EmployerFaction) + "'s own flight turned on the gang.",
            Name(aces[0].Gang) + "'s ace " + aces[0].Name + " was killed.",
            Name(aces[1].Gang) + "'s ace " + aces[1].Name + " bailed out into the brig.",
            Name(aces[2].Gang) + "'s ace " + aces[2].Name + " escaped, and will be back.",
            "Bounty hunters of Sacred Trust came after the gang.",
            "Studio Security's pirate hunters flew on the gang's side.",
            "Medusa joined the fight, hostile to all.",
            Name(contract.EmployerFaction) + " sent a support flight.",
        })
        {
            Assert.Contains(report, l => l.Contains(said, StringComparison.Ordinal));
        }

        Assert.Contains(names[1] + ": gone with the traitor", report);
        Assert.Contains("    " + traitor.Name + " joined " + Name(outcome.Traitor!.Rival), report);
        Assert.Contains(report, l => l.StartsWith(names[2] + ": 0 kill(s)", StringComparison.Ordinal));
        Assert.DoesNotContain(report, l => l.Contains("The collectors took the zeppelin. The career is over.", StringComparison.Ordinal));
    }

    [Fact]
    public void TheDebrief_OfATraitorShotDown_NamesItsFateUnderItsPlane()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var traitor = state.Hands.Crew.Single(c => c.IsPilot);
        var contract = state.Voyage.Board.Offers[0];
        Assert.True(career.Accept(contract.Id));
        var result = new SortieResult
        {
            PrimaryMet = false,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id }, new PlaneReport { Plane = 1, Pilot = traitor.Id, Crashed = true } },
            Turned = traitor.Id,
        };

        var outcome = career.CompleteSortie(contract, result)!;

        Assert.Equal(AceFate.Killed, outcome.Traitor!.Fate);
        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 90f, result), outcome)));
        var report = Report(shell);
        Assert.Contains("    Traitor " + traitor.Name + ": killed", report);
        Assert.DoesNotContain(report, l => l.StartsWith("    " + traitor.Name + ":", StringComparison.Ordinal));
    }

    [Fact]
    public void TheDebrief_OfTheCollectorsWin_SaysTheCareerIsOver_AndQueuesNothing()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, DefenceKind.Collectors);
        Assert.True(career.TakeDefence());
        var contract = state.Jobs.ActiveContract!;
        var result = new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, ZoneDamage = new[] { 3, 0, 0, 0 } } } };

        var outcome = career.CompleteSortie(contract, result)!;

        Assert.True(state.Finished);
        Assert.Empty(outcome.Standing);
        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 90f, result), outcome)));
        var report = Report(shell);
        Assert.Contains(report, l => l.EndsWith("The collectors took the zeppelin. The career is over.", StringComparison.Ordinal));
        Assert.DoesNotContain("Standing", report);

        // The damaged plane cannot be queued on a career that is over.
        Assert.False(Row(shell, CareerSortieDebrief.QueueAllKey).Enabled);
    }

    [Fact]
    public void TheDebrief_NamesTheCratesThePlanesTheZeppelinAndTheCaptives_AndTheTabsThatSettleThem()
    {
        var shell = Shell(out var career, names: true);
        Press(shell, OriginalShell.CareerKey);
        StartGang(shell, "Prize Gang");
        var state = career.Current!;
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        var result = CareerPoseAid.PrizeHaul(state);
        int hull = result.Prizes.FindIndex(p => p.Kind == PrizeKind.Zeppelin);
        result.Prizes[hull] = result.Prizes[hull] with { Name = "Winter Lapwing" };
        var outcome = career.CompleteSortie(contract, result)!;
        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 60f, result), outcome)));
        var report = Report(shell);

        int room = state.Zeppelin.CargoHoldCap - 2;
        Assert.Contains("Stowed in the hold: 2 x Valuables", report);
        Assert.Contains($"Stowed in the hold: {room} x Fuel", report);
        Assert.Contains("Hold full, sold: 2 x Fuel", report);
        Assert.Contains("    at once for " + Money(2 * Cargo.AtOncePrice(GoodsKind.Fuel, state.Tunes)), report);

        var found = outcome.Prizes!.Found;
        Assert.Equal(2, found.Count);
        Assert.Contains("Found " + found[0].Build.Name + ", now on the deck", report);
        Assert.Contains("Found " + found[1].Build.Name + ", the deck full", report);
        Assert.Contains("    sell or keep it on the AIRCRAFT tab", report);
        Assert.Contains("Captured zeppelin Winter Lapwing", report);
        Assert.Contains("    sell or ransom it on the ZEPPELIN tab", report);
        Assert.Equal("Winter Lapwing", Assert.Single(state.Spoils.ZeppelinPrizes).Name);
        Assert.True(career.SettleZeppelinPrize(0, ransom: false));
        Assert.Contains(state.Ledger.Entries, e => e.Note == "zeppelin Winter Lapwing");

        var captives = outcome.Captives!;
        Assert.Equal(state.Zeppelin.BrigCap, captives.Held.Count);
        Assert.NotEqual(Captive.Unnamed, captives.Held[0].Name(Names));
        Assert.Contains("Brig: " + captives.Held[0].Name(Names) + ", pilot", report);
        Assert.Contains("Brig: " + captives.Held[1].Name(Names) + ", crew", report);
        Assert.Contains("1 released, the brig full", report);
    }

    private static OriginalShell Bridge(out CareerFeature career)
    {
        var shell = Shell(out career);
        Press(shell, OriginalShell.CareerKey);
        StartGang(shell, "Rusty Gulls");
        return shell;
    }

    // On the roster: the blank log opened, the name typed into its box and Enter, the roster's START.
    private static void StartGang(OriginalShell shell, string gang)
    {
        Press(shell, CareerRosterShelf.BlankKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = gang });
        shell.Step(new MenuCommands { Accept = true });
    }

    // The first offer won with two bailed enemies the gang downed over land, applied and saved. Each leaves its
    // airframe in the pool.
    private static void Salvaged(CareerFeature career)
    {
        var contract = career.Current!.Voyage.Board.Offers[0];
        career.Accept(contract.Id);
        var guns = new[] { new GunChoice(2, true), new GunChoice(1, false), default, default };
        var result = new SortieResult { PrimaryMet = true };
        for (int i = 0; i < 2; i++)
        {
            result.EnemyDowns.Add(new EnemyDown(5, guns, 1, new Dictionary<string, int> { ["wep_07"] = 2 }, true, true, true));
        }

        career.CompleteSortie(contract, result);
    }

    private static OriginalShell Plain()
    {
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        return new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null);
    }

    private static OriginalShell Shell(out CareerFeature career, bool names = false)
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        career = new CareerFeature(() => store, newSeed: () => 7, names: names ? () => Names : null);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        return new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null, career: career);
    }

    private static string Name(string? faction) => Factions.Shipped.Of(faction)?.Name ?? faction ?? string.Empty;

    private static string Money(int amount) => string.Format(CultureInfo.InvariantCulture, "${0:N0}", amount);

    private static OriginalRow Row(OriginalShell shell, string key) => shell.Rows.Single(r => r.Key == key);

    private static string Offer(int index) => CareerContractsPage.OfferRowPrefix + index.ToString(CultureInfo.InvariantCulture);

    private static string PortIndex(string id) => CareerPorts.All.ToList().FindIndex(p => p.Id == id).ToString(CultureInfo.InvariantCulture);

    // Every line the board writes, its overlays' included, a block's split at its line breaks.
    private static List<string> Lines(OriginalShell shell)
    {
        var board = shell.Compose();
        return board.Lines.Concat(board.Overlays.SelectMany(o => o.Lines)).SelectMany(l => l.Text.Split('\n')).ToList();
    }

    // The debrief report's every text and value, whatever the sheet scrolls to.
    private static List<string> Report(OriginalShell shell) =>
        CareerSortieDebrief.Report(shell.Logbook!.Debrief!).SelectMany(l => new[] { l.Text, l.Value }).ToList();

    // A pointer press and release on the row.
    private static void Press(OriginalShell shell, string key)
    {
        var row = Row(shell, key);
        float x = row.X + 2f;
        float y = row.Y + (row.Height / 2f);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) });
    }
}
