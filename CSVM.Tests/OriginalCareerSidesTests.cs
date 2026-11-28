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

/// <summary>C23: the career's pages name the sides. The board names each offer's employer and target, with the
/// employer's tier where it changes the terms; the briefing names both. The debrief lists the standing, heat and
/// fame moved and each rival ace's fate. It names the third parties met, the double-cross, a traitor's fate and
/// the career's end.</summary>
public class OriginalCareerSidesTests
{
    [Fact]
    public void TheBoard_NamesEachOffersSides_AndTheEmployersTierWhereItChangesTheTerms()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.ContractsKey);
        var lines = Lines(shell);
        Assert.All(state.Board.Offers, o => Assert.Contains(Name(o.EmployerFaction) + " vs " + Name(o.TargetFaction), lines));

        // A neutral employer changes no term, so THE JOB says none.
        var offer = state.Board.Offers[0];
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

        // The term rows keep clear of THE JOB's lines above them and of ACCEPT below them.
        var terms = shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.MoreRowPrefix, StringComparison.Ordinal)).ToList();
        var detail = shell.Compose().Lines.Where(l => l.X >= 440f && l.Y > 130f && l.Y < terms.Min(r => r.Y)).ToList();
        Assert.Contains(detail, l => l.Text.StartsWith("Standing terms", StringComparison.Ordinal));
        Assert.True(Row(shell, OriginalCareerScreen.AcceptKey).Y >= terms.Max(r => r.Y + r.Height), "ACCEPT clear of the term rows");
    }

    [Fact]
    public void TheBriefing_NamesTheEmployerAndTheTargetUnderItsFirstLine()
    {
        Bridge(out var career);
        var offer = career.Current!.Board.Offers[0];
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

        Assert.Equal(CareerBriefing.Lines(mission)[0], briefing[0]);
        Assert.Equal("For " + Name(offer.EmployerFaction) + ", against " + Name(offer.TargetFaction) + ".", briefing[1]);
    }

    [Fact]
    public void TheDebrief_ListsTheStandingHeatAndFameTheSortieMoved()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var contract = state.Board.Offers[0];
        Assert.True(career.Accept(contract.Id));
        var result = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Captain.Id } } };

        var outcome = career.CompleteSortie(contract, result)!;

        // The outcome reads back what moved, against a career that started at 0 everywhere.
        Assert.Equal(state.Standing.All.OrderBy(s => s.Key), outcome.Standing.OrderBy(s => s.Key));
        Assert.Equal(state.Tunes.StandingGain, outcome.Standing[contract.EmployerFaction!]);
        Assert.Equal(-state.Tunes.StandingTargetLoss, outcome.Standing[contract.TargetFaction!]);
        Assert.Equal((state.Heat, state.Fame), (outcome.Heat, outcome.Fame));
        Assert.True(outcome.Fame > 0);

        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 200f, result), outcome)));
        var right = shell.Compose().Lines.Where(l => l.X > 400f && l.Y < 283f).ToList();
        var texts = right.Select(l => l.Text).ToList();
        int standing = texts.IndexOf("Standing");
        Assert.True(standing >= 0, "a Standing heading");
        Assert.Equal("  " + Name(contract.EmployerFaction), texts[standing + 1]);
        Assert.Contains(FormattableString.Invariant($"+{state.Tunes.StandingGain}"), texts);
        Assert.Equal("  " + Name(contract.TargetFaction), texts[standing + 3]);
        Assert.Contains(FormattableString.Invariant($"-{state.Tunes.StandingTargetLoss}"), texts);
        int others = outcome.Standing.Count - 2;
        if (others > 1)
        {
            Assert.Contains(FormattableString.Invariant($"  {others} others"), texts);
        }

        Assert.Contains("Fame", texts);
        Assert.Contains("+" + outcome.Fame.ToString(CultureInfo.InvariantCulture), texts);
        Assert.Equal(outcome.Heat != 0, texts.Contains("Heat"));
        Assert.All(right, l => Assert.True(l.Y + l.Size <= 283f, l.Text));
    }

    [Fact]
    public void TheDebrief_NamesTheAcesFatesTheThirdPartiesTheDoubleCross_AndATraitorFlownOffWithItsPlane()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        OriginalCareerScreen.FillSeats(state);
        state.Zeppelin.SetLevel(ZeppelinModule.Brig, CSVM.Session.Career.Zeppelin.MaxLevel);
        var contract = state.Board.Offers.First(o => ContractModifiers.AmbushSuits(o.Job));
        Assert.True(career.Accept(contract.Id));
        var fliers = state.Crew.Where(c => c.IsPilot).Select(c => c.Id).Prepend(state.Captain.Id).ToList();
        var names = state.Planes.Select(p => p.Build.Name).ToList();
        var traitor = state.Crew.Single(c => c.Id == fliers[1]);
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
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(crossed, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, result), outcome)));
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        string objectives = lines.Single(l => l.StartsWith(CareerBriefing.Title(contract.Job) + " contract", StringComparison.Ordinal));
        Assert.Contains("Double-cross: " + Name(contract.EmployerFaction) + "'s own flight turned on the gang.", objectives, StringComparison.Ordinal);
        Assert.Contains(Name(aces[0].Gang) + "'s ace " + aces[0].Name + " was killed.", objectives, StringComparison.Ordinal);
        Assert.Contains(Name(aces[1].Gang) + "'s ace " + aces[1].Name + " bailed out into the brig.", objectives, StringComparison.Ordinal);
        Assert.Contains(Name(aces[2].Gang) + "'s ace " + aces[2].Name + " escaped, and will be back.", objectives, StringComparison.Ordinal);
        Assert.Contains("Bounty hunters of Sacred Trust came after the gang.", objectives, StringComparison.Ordinal);
        Assert.Contains("Studio Security's pirate hunters flew on the gang's side.", objectives, StringComparison.Ordinal);
        Assert.Contains("Medusa joined the fight, hostile to all.", objectives, StringComparison.Ordinal);
        Assert.Contains(Name(contract.EmployerFaction) + " sent a support flight.", objectives, StringComparison.Ordinal);

        Assert.Contains(names[1] + ": gone with the traitor", lines);
        Assert.Contains("    " + traitor.Name + " joined " + Name(outcome.Traitor!.Rival), lines);
        Assert.Contains(lines, l => l.StartsWith(names[2] + ": 0 kill(s)", StringComparison.Ordinal));
        Assert.DoesNotContain("The collectors took the zeppelin. The career is over.", objectives, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDebrief_OfATraitorShotDown_NamesItsFateUnderItsPlane()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var traitor = state.Crew.Single(c => c.IsPilot);
        var contract = state.Board.Offers[0];
        Assert.True(career.Accept(contract.Id));
        var result = new SortieResult
        {
            PrimaryMet = false,
            Planes = { new PlaneReport { Plane = 0, Pilot = state.Captain.Id }, new PlaneReport { Plane = 1, Pilot = traitor.Id, Crashed = true } },
            Turned = traitor.Id,
        };

        var outcome = career.CompleteSortie(contract, result)!;

        Assert.Equal(AceFate.Killed, outcome.Traitor!.Fate);
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 90f, result), outcome)));
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Contains("    Traitor " + traitor.Name + ": killed", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("    " + traitor.Name + ":", StringComparison.Ordinal));
    }

    [Fact]
    public void TheDebrief_OfTheCollectorsWin_SaysTheCareerIsOver()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        (state.PendingDefence, state.PendingDefenceKind) = (state.Moored, DefenceKind.Collectors);
        Assert.True(career.TakeDefence());
        var contract = state.ActiveContract!;
        var result = new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Captain.Id, ZoneDamage = new[] { 3, 0, 0, 0 } } } };

        var outcome = career.CompleteSortie(contract, result)!;

        Assert.True(state.Finished);
        Assert.Empty(outcome.Standing);
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 90f, result), outcome)));
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Contains(lines, l => l.EndsWith("The collectors took the zeppelin. The career is over.", StringComparison.Ordinal));
        Assert.DoesNotContain("Standing", lines);

        // The damaged plane cannot be queued on a career that is over.
        Assert.False(Row(shell, nameof(UI.Boards.BoardButton.QueueAllRepairs)).Enabled);
    }

    private static string Name(string? faction) => Factions.Shipped.Of(faction)?.Name ?? faction ?? string.Empty;

    private static OriginalShell Bridge(out CareerFeature career)
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        career = new CareerFeature(() => store, newSeed: () => 7);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        var shell = new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null, career: career);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, OriginalCareerScreen.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        Press(shell, OriginalCareerScreen.StartKey);
        return shell;
    }

    private static OriginalRow Row(OriginalShell shell, string key) => shell.Rows.Single(r => r.Key == key);

    private static string Offer(int index) => OriginalCareerScreen.OfferRowPrefix + index.ToString(CultureInfo.InvariantCulture);

    private static List<string> Lines(OriginalShell shell)
    {
        var board = shell.Compose();
        return board.Lines.Concat(board.Overlays.SelectMany(o => o.Lines)).Select(l => l.Text).ToList();
    }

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
