using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's screens in the Original shell, driven on the layout fixture. The CAREER
/// door stands only over a career feature. A typed name starts a gang onto the bridge, and the
/// bridge reaches the board, the hangar and the ledger and comes back. Scuttling asks first.</summary>
public class OriginalCareerTests
{
    // The committed weather table, which the game reads through res://.
    private static readonly CareerWeather Weather =
        CareerWeather.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json"));

    [Fact]
    public void TheCareerDoor_StandsOnlyOverACareerFeature()
    {
        Assert.DoesNotContain(Plain().Rows, r => r.Key == OriginalShell.CareerKey);
        Assert.Contains(Shell(out _).Rows, r => r.Key == OriginalShell.CareerKey);
    }

    [Fact]
    public void ATypedName_StartsAGangOntoTheBridge()
    {
        var shell = Shell(out var career);
        Press(shell, OriginalShell.CareerKey);
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.False(Row(shell, OriginalCareerScreen.StartKey).Enabled);

        Press(shell, OriginalCareerScreen.NameKey);
        Assert.True(shell.CapturingText);
        shell.Step(new MenuCommands { Typed = "Rusty Gullz" });
        shell.Step(new MenuCommands { Erase = true });
        shell.Step(new MenuCommands { Typed = "s" });
        Assert.Equal("Rusty Gulls", shell.Career!.Draft);
        Assert.True(Row(shell, OriginalCareerScreen.StartKey).Enabled);

        Press(shell, OriginalCareerScreen.StartKey);

        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal("Rusty Gulls", career.Current!.Name);
        Assert.Equal(new[] { "Rusty Gulls" }, career.Careers);
    }

    [Fact]
    public void TheBridge_ReachesEveryPageAndWaits()
    {
        var shell = Bridge(out var career);

        Press(shell, OriginalCareerScreen.WaitKey);
        Assert.Equal(1, career.Current!.Day);

        foreach (var (door, page) in new[]
        {
            (OriginalCareerScreen.ContractsKey, OriginalScreen.CareerContracts),
            (OriginalCareerScreen.HangarKey, OriginalScreen.CareerHangar),
            (OriginalCareerScreen.CrewKey, OriginalScreen.CareerCrew),
            (OriginalCareerScreen.LedgerKey, OriginalScreen.CareerLedger),
            (OriginalCareerScreen.PortKey, OriginalScreen.CareerPort),
            (OriginalCareerScreen.MapKey, OriginalScreen.CareerMap),
        })
        {
            Press(shell, door);
            Assert.Equal(page, shell.Screen);
            Assert.NotEmpty(shell.Compose().Lines);
            Press(shell, OriginalCareerScreen.PageBackKey);
            Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        }

        Press(shell, OriginalCareerScreen.BridgeBackKey);
        Assert.Equal(OriginalScreen.TopLevel, shell.Screen);
        Assert.Null(career.Current);
    }

    [Fact]
    public void TheBridge_SkipsToTheNextEventNamedOnItsRow()
    {
        var shell = Bridge(out var career);
        Assert.Equal("SKIP TO PAYDAY (7 DAYS)", Row(shell, OriginalCareerScreen.SkipKey).Label);

        // A repair queued moves no day; the skip row then names the plane the queue hands back.
        Press(shell, OriginalCareerScreen.HangarKey);
        Press(shell, OriginalCareerScreen.QueueRowPrefix + "0");
        Press(shell, OriginalCareerScreen.PageBackKey);
        var plane = career.Current!.Planes[0];
        Assert.Equal(0, career.Current.Day);
        Assert.Contains(shell.Compose().Lines, l => l.Text == plane.Build.Name + ", in the shop");
        var next = career.Current.NextEvent();
        Assert.Equal(CareerEventKind.ShopDone, next.Kind);
        string days = next.Days == 1 ? "1 DAY" : next.Days + " DAYS";
        Assert.Equal($"SKIP TO {plane.Build.Name.ToUpperInvariant()} OUT OF SHOP ({days})", Row(shell, OriginalCareerScreen.SkipKey).Label);

        Press(shell, OriginalCareerScreen.SkipKey);
        Assert.True(career.Current.Planes[0].CanFly);
        Assert.True(career.Open(career.Current.Name));
        Assert.Equal(next.Days, career.Current!.Day);
        Assert.True(career.Current.Planes[0].CanFly);
    }

    [Fact]
    public void AHurtCaptain_GreysFlyAndTheBridgeCountsTheDays()
    {
        var shell = Bridge(out var career);
        var captain = career.Current!.Hands.Captain;
        (captain.Injury, captain.InjuryDaysLeft) = (InjuryState.Wounded, 3);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, OriginalCareerScreen.OfferRowPrefix + "0");
        Press(shell, OriginalCareerScreen.AcceptKey);

        Assert.False(Row(shell, OriginalCareerScreen.FlyKey).Enabled);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "The captain is hurt, fit in 3 day(s).");
        Press(shell, OriginalCareerScreen.PageBackKey);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "Captain hurt: fit to fly in 3 day(s)");
        Assert.Equal("SKIP TO CAPTAIN FIT (3 DAYS)", Row(shell, OriginalCareerScreen.SkipKey).Label);

        Press(shell, OriginalCareerScreen.SkipKey);
        Assert.Equal(3, career.Current.Day);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Assert.True(Row(shell, OriginalCareerScreen.FlyKey).Enabled);
    }

    [Fact]
    public void TheBoard_TakesOneContractAndFlyNeedsOne()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Assert.False(Row(shell, OriginalCareerScreen.FlyKey).Enabled);
        Assert.False(Row(shell, OriginalCareerScreen.AbandonKey).Enabled);
        int first = career.Current!.Voyage.Board.Offers[0].Id;

        Press(shell, OriginalCareerScreen.OfferRowPrefix + "0");
        Press(shell, OriginalCareerScreen.AcceptKey);

        Assert.Equal(first, career.Current.Jobs.ActiveContract!.Id);
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.OfferRowPrefix, StringComparison.Ordinal)),
            r => Assert.False(r.Enabled));
        Press(shell, OriginalCareerScreen.AbandonKey);
        Assert.Null(career.Current.Jobs.ActiveContract);
    }

    [Fact]
    public void TheBoard_ShowsEachOffersWeatherAndNight_WithTheFeeAndThreatTheModifiersGive()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(state.Voyage.MoorAt("la-push"));
        for (int day = 0; day < 60 && state.Voyage.Board.Offers.All(o => ContractModifiers.Roll(o, Weather, state.Tunes).Weather == null); day++)
        {
            career.Wait();
        }

        Press(shell, OriginalCareerScreen.ContractsKey);
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        int weathered = 0;
        for (int i = 0; i < state.Voyage.Board.Offers.Count; i++)
        {
            var offer = state.Voyage.Board.Offers[i];
            var m = ContractModifiers.Roll(offer, Weather, state.Tunes);
            string threat = new('*', m.Threat(offer.Threat, state.Jobs.Reveals(m.Hidden), state.Tunes));
            Assert.EndsWith(FormattableString.Invariant($"{threat}  ${m.Fee(offer.Fee, state.Tunes):N0}"), Row(shell, Offer(i)).Label, StringComparison.Ordinal);
            string weather = m.Weather is { } w ? "; " + w.Label : string.Empty;
            string expiry = offer.Employer == EmployerKind.Broker ? "Broker, until day " : "Until day ";
            Assert.Contains(FormattableString.Invariant($"{expiry}{offer.ExpiresOn}{weather}; Night"), lines);
            weathered += m.Weather != null ? 1 : 0;
        }

        // ABLE-TO-FAIL: La Push's board carries an offer with a weather, whose fee rises with it.
        Assert.True(weathered > 0, "a weathered offer on La Push's board");
    }

    [Fact]
    public void TheBoard_RevealsTheHiddenItemsOnlyUpToTheRadio()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        int at = -1;
        for (int day = 0; day < 60 && at < 0; day++, career.Wait())
        {
            at = state.Voyage.Board.Offers.ToList().FindIndex(o => ContractModifiers.Roll(o, Weather, state.Tunes) is { Ambush: true, Bonuses.Count: > 0 });
        }

        Assert.True(at >= 0, "an offer with an ambush and a bonus");
        var offer = state.Voyage.Board.Offers[at];
        var m = ContractModifiers.Roll(offer, Weather, state.Tunes);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, Offer(at));

        // No operator aboard: nothing hidden shows and the focused row hangs no tag to repeat it. The
        // threat is the base one with the weather's.
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Ambush", StringComparison.Ordinal) || l.StartsWith("Bonus:", StringComparison.Ordinal));
        Assert.Empty(shell.Compose().Overlays.SelectMany(o => o.Lines).Where(l => l.Text == Row(shell, Offer(at)).Label));
        Assert.StartsWith(Head(offer, m.Threat(offer.Threat, 0, state.Tunes)), Row(shell, Offer(at)).Label, StringComparison.Ordinal);

        // Level 2 with a skilled operator reveals one item, the ambush first, and its threat.
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 2);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        var page = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Contains($"Ambush expected, +{state.Tunes.AmbushThreatShift} threat", page);
        Assert.DoesNotContain(page, l => l.StartsWith("Bonus:", StringComparison.Ordinal));
        Assert.StartsWith(Head(offer, m.Threat(offer.Threat, 1, state.Tunes)), Row(shell, Offer(at)).Label, StringComparison.Ordinal);

        // Level 3 reveals every bonus with its pay.
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 3);
        page = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Equal(m.Bonuses.Count, page.Count(l => l.StartsWith("Bonus:", StringComparison.Ordinal)));
        Assert.All(m.Bonuses, b => Assert.Contains(page, l => l.StartsWith("Bonus:", StringComparison.Ordinal)
            && l.EndsWith(FormattableString.Invariant($", ${b.Pay:N0}"), StringComparison.Ordinal)));
    }

    [Fact]
    public void TheContractTag_ShowsOnlyWhatTheRadioReveals_OnAPinUnderTheBoardByASaggingThread()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, CSVM.Session.Career.Zeppelin.MaxLevel);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        System.Collections.Generic.List<int> Hiding(bool any) => Enumerable.Range(0, state.Voyage.Board.Offers.Count)
            .Where(i => ContractModifiers.Roll(state.Voyage.Board.Offers[i], Weather, state.Tunes).Hidden > 0 == any).ToList();
        for (int day = 0; day < 60 && (Hiding(true).Count < 3 || Hiding(false).Count < 1); day++)
        {
            career.Wait();
        }

        // ABLE-TO-FAIL: a board with three offers hiding something and one hiding nothing.
        Assert.True(Hiding(true).Count >= 3 && Hiding(false).Count >= 1, "a board with three hiding offers and a plain one");
        Press(shell, OriginalCareerScreen.ContractsKey);
        var lastRow = Row(shell, Offer(state.Voyage.Board.Offers.Count - 1));

        // The picked offer is THE JOB's, and a plain offer's tag would repeat its row: neither hangs one.
        Press(shell, Offer(Hiding(true)[0]));
        Assert.Empty(TagLines(shell));
        Hover(shell, Offer(Hiding(false)[0]));
        Assert.Empty(TagLines(shell));

        var threads = new System.Collections.Generic.List<float>();
        foreach (int i in Hiding(true).Skip(1).Take(2))
        {
            var row = Row(shell, Offer(i));
            Hover(shell, Offer(i));
            var board = shell.Compose();

            // The tag heads with the row and lists the reveals. It hangs under the board's last row on
            // the left page, over no row and inside the paper.
            var head = TagLines(shell).First();
            Assert.Equal(row.Label, head.Text);
            Assert.True(head.Bold);
            Assert.DoesNotContain(TagLines(shell), l => l.Text == "The radio reveals nothing");
            var card = board.Overlays.SelectMany(o => o.Fills).Single(f => f.Border && (f.R, f.G, f.B) == (84, 58, 38)
                && f.X < head.X && head.X < f.X + f.Width && f.Y < head.Y && head.Y < f.Y + f.Height);
            Assert.True(card.X >= 56f && card.X + card.Width <= 396f && card.Y > lastRow.Y + lastRow.Height && card.Y + card.Height <= 533f,
                $"tag at {card.X},{card.Y} {card.Width}x{card.Height}");
            Assert.DoesNotContain(shell.Rows, r => r.X < card.X + card.Width && card.X < r.X + r.Width && r.Y < card.Y + card.Height && card.Y < r.Y + r.Height);

            // The thread runs from the row's end to the pin through the eyelet, its middle sagging
            // below the straight line between them.
            var thread = board.Strokes.Where(s => (s.R, s.G, s.B) == (150, 118, 72)).ToList();
            float x0 = row.X + row.Width, y0 = row.Y + (row.Height / 2f);
            Assert.Equal((x0, y0), (thread[0].X1, thread[0].Y1));
            var (ex, ey) = (thread[^1].X2, thread[^1].Y2);
            var middle = thread[(thread.Count / 2) - 1];
            Assert.True(middle.Y2 > ((y0 + ey) / 2f) + 1f, $"sag {middle.Y2} against the chord's {(y0 + ey) / 2f}");
            Assert.Contains(board.Overlays.SelectMany(o => o.Fills), f => (f.R, f.G, f.B) == (170, 28, 24)
                && Math.Abs(f.X + (f.Width / 2f) - ex) < 0.5f && Math.Abs(f.Y + (f.Height / 2f) - ey) < 0.5f);
            threads.Add(thread[0].Y1);
        }

        // The thread follows the focus.
        Assert.True(threads[1] > threads[0]);
    }
    [Fact]
    public void TheNegotiation_SpendsTheRadioRoomsPoints_AndAcceptTakesTheTerms()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.ContractsKey);
        Assert.False(Row(shell, OriginalCareerScreen.AcceptKey).Enabled);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(OriginalCareerScreen.MoreRowPrefix, StringComparison.Ordinal));

        // Picking an offer takes nothing; its terms start unspent, each minus greyed.
        var offer = state.Voyage.Board.Offers[0];
        Press(shell, Offer(0));
        Assert.Null(state.Jobs.ActiveContract);
        Assert.True(Row(shell, OriginalCareerScreen.AcceptKey).Enabled);
        Assert.Equal(2, state.Zeppelin.NegotiationPoints);
        Assert.All(Terms(shell, OriginalCareerScreen.LessRowPrefix), r => Assert.False(r.Enabled));

        // Two points on the fee spend them all: every plus greys.
        Press(shell, OriginalCareerScreen.MoreRowPrefix + "0");
        Press(shell, OriginalCareerScreen.MoreRowPrefix + "0");
        Assert.All(Terms(shell, OriginalCareerScreen.MoreRowPrefix), r => Assert.False(r.Enabled));
        var lines = Lines(shell);
        Assert.Contains("0 of 2 negotiation points left", lines);
        int rise = new Negotiation(2, 0, 0).FeeOf(offer.Fee, state.Tunes) - offer.Fee;
        Assert.Contains(FormattableString.Invariant($"Fee 2: +${rise:N0}"), lines);

        // A point moved to expenses.
        Press(shell, OriginalCareerScreen.LessRowPrefix + "0");
        Press(shell, OriginalCareerScreen.MoreRowPrefix + "2");
        lines = Lines(shell);
        Assert.Contains("Salvage 0: +0 pick(s)", lines);
        Assert.Contains(FormattableString.Invariant($"Expenses 1: {state.Tunes.NegotiatedExpensesShare * 100:0} % of the costs paid"), lines);
        Assert.Contains("No questions 0: 0 % less heat", lines);

        // Another offer starts afresh; back on the first, a bigger radio room gives four points.
        Press(shell, Offer(1));
        Assert.Contains("2 of 2 negotiation points left", Lines(shell));
        Press(shell, OriginalCareerScreen.MoreRowPrefix + "3");
        Assert.Contains(FormattableString.Invariant($"No questions 1: {state.Tunes.NoQuestionsHeatCut * 100:0} % less heat"), Lines(shell));
        Press(shell, Offer(0));
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 3);
        for (int i = 0; i < 3; i++)
        {
            Press(shell, OriginalCareerScreen.MoreRowPrefix + "1");
        }

        Press(shell, OriginalCareerScreen.MoreRowPrefix + "2");
        Assert.All(Terms(shell, OriginalCareerScreen.MoreRowPrefix), r => Assert.False(r.Enabled));
        Assert.Contains($"Salvage 3: +{new Negotiation(0, 3, 0).ExtraPicks(state.Tunes)} pick(s)", Lines(shell));

        // ACCEPT takes the offer on its terms, saved; a taken contract negotiates no more.
        Press(shell, OriginalCareerScreen.AcceptKey);
        var terms = new Negotiation(0, 3, 1);
        Assert.Equal(offer.Id, state.Jobs.ActiveContract!.Id);
        Assert.Equal(terms, state.Jobs.ActiveContract.Terms);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(OriginalCareerScreen.MoreRowPrefix, StringComparison.Ordinal));
        Assert.False(Row(shell, OriginalCareerScreen.AcceptKey).Enabled);
        Assert.Contains("Negotiated: Fee 0, Salvage 3, Expenses 1, No questions 0", Lines(shell));
        Assert.True(career.Open(state.Name));
        Assert.Equal(terms, career.Current!.Jobs.ActiveContract!.Terms);
    }

    [Fact]
    public void Accept_IsRefusedWithItsReason_WhileAPrizeWaits()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var flown = state.Voyage.Board.Offers[0];
        Assert.True(career.Accept(flown.Id));
        var result = new SortieResult { PrimaryMet = true };
        result.Prizes.Add(new CapturedPrize(PrizeKind.Zeppelin, "multiplayer1zep"));
        career.CompleteSortie(state.Jobs.ActiveContract!, result);
        Assert.True(state.Spoils.PrizePending);

        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, Offer(0));
        Press(shell, OriginalCareerScreen.MoreRowPrefix + "0");
        Assert.False(Row(shell, OriginalCareerScreen.AcceptKey).Enabled);
        Assert.Contains("A captured prize waits: settle it at PORT, SELL.", Lines(shell));
        Assert.False(career.Accept(state.Voyage.Board.Offers[0].Id, new Negotiation(1, 0, 0)));
        Assert.Null(state.Jobs.ActiveContract);
    }

    [Fact]
    public void FlyingAContract_WalksTheBriefingCheckAndAmmoOntoAnOrder()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, WingedOffer(career));
        Press(shell, OriginalCareerScreen.AcceptKey);
        Assert.True(Row(shell, OriginalCareerScreen.FlyKey).Enabled);

        Press(shell, OriginalCareerScreen.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.NotEmpty(shell.Compose().Notes);
        Press(shell, nameof(UI.Boards.BoardButton.GoToFlightCheck));
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);

        // Both starting planes fly; CHANGE PLANE on the captain opens the picker, whose second plane swaps them.
        var picks = career.Current!.Planes.Select((p, i) => i).ToList();
        Press(shell, nameof(UI.Boards.BoardButton.ChangePlane));
        Assert.Equal(OriginalScreen.CareerPlanePick, shell.Screen);
        Press(shell, OriginalCareerScreen.PickRowPrefix + "1");
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.Equal(new[] { 1, 0 }, shell.Career!.Sortie!.Picks.Select(p => p.Plane));

        // No weapon catalogue here, so no specialist round can be shown covered: slug alone is live.
        // The test's planes carry no stock fit, so the captain gets a gun, and AP the hold holds.
        career.Current.Planes[1].Build.Guns[0] = new GunChoice(2, false);
        career.Current.Hold.AddRounds(new AmmoLine(2, AmmoKind.ArmourPiercing), 10_000);
        Press(shell, nameof(UI.Boards.BoardButton.ChangeAmmo));
        Assert.Equal(OriginalScreen.CareerAmmo, shell.Screen);
        var field = shell.Rows.First(r => r.Kind == OriginalRowKind.Dropdown);
        Press(shell, field.Key);
        var entries = shell.Rows.Where(r => r.Key.StartsWith("ENTRY:", StringComparison.Ordinal)).ToList();
        Assert.True(entries[0].Enabled);
        Assert.All(entries.Skip(1), e => Assert.False(e.Enabled));
        shell.Step(new MenuCommands { Back = true });
        Press(shell, nameof(UI.Boards.BoardButton.AcceptLoadout));
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);

        var row = Row(shell, nameof(UI.Boards.BoardButton.FlyMission));
        var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, row.Key));
        Assert.Equal(career.Current.Jobs.ActiveContract, exit.Contract);
        Assert.Equal(1, exit.Wingmen);
        Assert.Equal(new[] { 1, 0 }, exit.Order!.Seats.Select(s => s.Plane));
        Assert.All(exit.Order.Seats.SelectMany(s => s.Guns).OfType<GunLoad>(), g => Assert.Equal(AmmoKind.Slug, g.Line.Kind));
        Assert.Equal(picks.Count, exit.Order.Seats.Count);

        // The launch seats the gang's own planes, damage and loads, the captain flying the order's fit.
        var state = career.Current;
        var seats = CareerSorties.SortieOf(exit.Order, state).Seats!;
        Assert.Equal(exit.Order.Seats.Select(s => s.Plane), seats.Select(s => s.Plane));
        Assert.All(seats, s => Assert.Same(state.Planes[s.Plane].Build, s.Build));
        Assert.All(seats, s => Assert.Equal(Enum.GetValues<ArmourZone>().Select(state.Planes[s.Plane].ZoneDamage), s.ZoneDamage));
        Assert.Equal(new[] { state.Hands.Captain.Id, state.Hands.Crew.Single(c => c.IsPilot).Id }, seats.Select(s => s.Pilot!.Id));
        Assert.Equal(1, CareerSorties.SortieOf(exit.Order, state).Wingmen);
        Assert.Same(state.Planes[1].Build, exit.Seats[0].Custom);
        Assert.NotNull(exit.Seats[0].Fit!.GunAmmoFor(1));
        Assert.Equal(exit.Order.Seats[0].Fit().GunAmmoFor(1), exit.Seats[0].Fit!.GunAmmoFor(1));
    }

    [Fact]
    public void TheFlightCheck_SeatsAFitPilotPerWingmanAndAnEmptySeatStaysHome()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.Single(c => c.IsPilot);
        var hurt = state.Hands.Enlist(new CrewMember("Hurt Hank", CrewRole.Pilot) { Injury = InjuryState.Wounded, InjuryDaysLeft = 3 });
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, WingedOffer(career));
        Press(shell, OriginalCareerScreen.AcceptKey);
        Press(shell, OriginalCareerScreen.FlyKey);
        Press(shell, nameof(UI.Boards.BoardButton.GoToFlightCheck));

        // The starting pilot sits the wingman seat; the hurt one is offered greyed.
        Assert.Equal(new int?[] { state.Hands.Captain.Id, pilot.Id }, shell.Career!.Sortie!.Picks.Select(p => p.Pilot));
        var field = shell.Rows.Single(r => r.Kind == OriginalRowKind.Dropdown);
        Assert.StartsWith(pilot.Name, field.Label, StringComparison.Ordinal);
        Press(shell, field.Key);
        var entries = shell.Rows.Where(r => r.Key.StartsWith("ENTRY:", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { true, true, false }, entries.Select(e => e.Enabled));
        Assert.StartsWith(hurt.Name, entries[2].Label, StringComparison.Ordinal);

        // No pilot: the wingman's plane stays home and the captain flies alone.
        Press(shell, entries[0].Key);
        Assert.Null(shell.Career.Sortie.Picks[1].Pilot);
        var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, nameof(UI.Boards.BoardButton.FlyMission)));
        Assert.Equal(0, exit.Wingmen);
        Assert.Equal(state.Hands.Captain.Id, Assert.Single(exit.Order!.Seats).Pilot.Id);
    }

    [Fact]
    public void TheFlightCheck_OffersEverySeatItsPlaneAndPilotWithNothingOverlapping()
    {
        // The install's own paper plaque, 117 wide and four 28-pixel frames; the fixture names its own strip.
        var shell = Bridge(out var career, measure: art => art.Contains("Paper", StringComparison.OrdinalIgnoreCase) ? (117, 112) : null);
        var state = career.Current!;
        OriginalCareerScreen.FillSeats(state);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, WingedOffer(career));
        Press(shell, OriginalCareerScreen.AcceptKey);
        Press(shell, OriginalCareerScreen.FlyKey);
        Press(shell, nameof(UI.Boards.BoardButton.GoToFlightCheck));

        // Four seats, a different flier on each, and every wingman its own pilot field and plaques.
        var picks = shell.Career!.Sortie!.Picks;
        Assert.Equal(SortieOrder.MaxSeats, picks.Count);
        Assert.Equal(picks.Count, picks.Select(p => p.Pilot).OfType<int>().Distinct().Count());
        var fields = shell.Rows.Where(r => r.Kind == OriginalRowKind.Dropdown).ToList();
        Assert.Equal(SortieOrder.MaxSeats - 1, fields.Count);
        for (int seat = 0; seat < SortieOrder.MaxSeats; seat++)
        {
            string suffix = seat == 0 ? string.Empty : ":" + seat.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(Row(shell, nameof(UI.Boards.BoardButton.ChangePlane) + suffix).Enabled);
            Assert.True(Row(shell, nameof(UI.Boards.BoardButton.ChangeAmmo) + suffix).Enabled);
        }

        var drawn = shell.Rows.Where(r => r.Width > 0 && r.Height > 0).ToList();
        foreach (var (a, b) in drawn.SelectMany((a, i) => drawn.Skip(i + 1).Select(b => (a, b))))
        {
            Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
        }

        // Each compact wingman's loads line sits under its plaques and over the next seat's heading.
        var lines = shell.Compose().Lines;
        var loads = lines.Where(l => l.Text.StartsWith("Guns ", StringComparison.Ordinal)).OrderBy(l => l.Y).ToList();
        var headings = lines.Where(l => l.Text.StartsWith("WINGMAN", StringComparison.Ordinal)).OrderBy(l => l.Y).ToList();
        Assert.Equal(SortieOrder.MaxSeats - 1, loads.Count);
        for (int i = 0; i < loads.Count; i++)
        {
            var plaque = Row(shell, nameof(UI.Boards.BoardButton.ChangeAmmo) + ":" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(loads[i].Y >= plaque.Y + plaque.Height, loads[i].Text);
            Assert.True(i + 1 >= headings.Count || loads[i].Y + loads[i].Size <= headings[i + 1].Y, loads[i].Text);
        }

        // The last seat's CHANGE AMMO edits its own plane; with its pilot taken out it stays home.
        Press(shell, nameof(UI.Boards.BoardButton.ChangeAmmo) + ":3");
        Assert.Equal(3, shell.Career.Sortie.AmmoSeat);
        Press(shell, nameof(UI.Boards.BoardButton.CancelLoadout));
        Press(shell, fields[^1].Key);
        Press(shell, "ENTRY:0");
        Assert.Null(shell.Career.Sortie.Picks[3].Pilot);
        var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, nameof(UI.Boards.BoardButton.FlyMission)));
        Assert.Equal(2, exit.Wingmen);
    }

    [Fact]
    public void TheDebrief_ShowsTheAppliedResultAndContinuesOntoTheBridge()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var contract = state.Voyage.Board.Offers[0];
        career.Accept(contract.Id);
        var result = new SortieResult
        {
            PrimaryMet = true,
            SecondariesMet = 1,
            GunShots = 200,
            GunHits = 51,
            Planes =
            {
                new PlaneReport { Plane = 0, ZoneDamage = new[] { 4, 0, 0, 0 }, Kills = 2, PartsHit = PlaneParts.Gun1 },
                new PlaneReport { Plane = 1, Kills = 1, Crashed = true },
            },
        };
        var met = new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve) };
        var outcome = career.CompleteSortie(contract, result)!;

        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, met, false, false, 125.4f, result), outcome)));

        Assert.Equal(OriginalScreen.CareerDebrief, shell.Screen);
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Contains("Rusty Gulls - " + CareerBriefing.Title(contract.Job), lines);
        Assert.Contains("Mission Completed", lines);
        Assert.Contains("25%", lines);
        Assert.Contains("02:05", lines);
        Assert.Contains("3", lines);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", outcome.Fee), lines);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", outcome.Bonus), lines);
        Assert.Contains(state.Planes[0].Build.Name + ": 2 kill(s), armour lost 4", lines);
        Assert.Contains("    gun 1 hit", lines);
        Assert.Contains(lines, l => l.TrimStart().StartsWith("a wreck, repair $", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("Secondary met: shoot down the reserve fighters.", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.TrimStart().StartsWith("repair $", StringComparison.Ordinal));

        // QUEUE ALL queues both damaged planes as the hangar's does, the plane lines saying so, and
        // greys with nothing left to queue.
        string queueAll = nameof(UI.Boards.BoardButton.QueueAllRepairs);
        Assert.True(Row(shell, queueAll).Enabled);
        Assert.Contains(shell.Compose().Plaques, p => p.Label == "QUEUE ALL");
        Press(shell, queueAll);
        Assert.True(state.Workshop.QueuedForRepair(0) && state.Workshop.QueuedForRepair(1));
        Assert.Equal(2, shell.Compose().Lines.Count(l => l.Text.EndsWith(" h, queued", StringComparison.Ordinal)));
        Assert.False(Row(shell, queueAll).Enabled);
        Assert.True(career.Open(state.Name));
        Assert.Equal(2, career.Current!.Workshop.Shop.Count);

        Press(shell, nameof(UI.Boards.BoardButton.Continue));

        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
    }

    [Fact]
    public void TheDebrief_ShowsEachCrashInjuryOnALineThatDoesNotWrap()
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

        // Whatever the seed rolled, the page words it. The calendar moved the sortie's days and no
        // more, and a captain still hurt after them is laid up.
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, Array.Empty<MissionObjective>(), true, false, 60f, result), outcome)));
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Contains(lines, l => l.StartsWith("    Captain: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("    " + pilot.Name + ": ", StringComparison.Ordinal));
        Assert.Equal(state.Tunes.SortieDays, state.Day);
        Assert.Equal(Math.Max(0, injuries[captain.Id].Days - state.Tunes.SortieDays), captain.InjuryDaysLeft);
        Assert.Equal(state.Hands.CaptainDaysToFit > 0, lines.Any(l => l.Contains("no contract until fit", StringComparison.Ordinal)));

        // Each outcome's wording. The longest name and outcome stay within 40 characters, which the
        // left page's 320 px at 14 pt holds on one line.
        foreach (var (injury, text) in new[]
        {
            (new CrewInjury(captain, InjuryOutcome.Unhurt, 0, null), "    Captain: unhurt"),
            (new CrewInjury(captain, InjuryOutcome.Wounded, 4, null), "    Captain: wounded, 4 day(s)"),
            (new CrewInjury(captain, InjuryOutcome.BadlyHurt, 21, null), "    Captain: badly hurt, 21 days"),
            (new CrewInjury(pilot, InjuryOutcome.Killed, 0, null), "    " + pilot.Name + ": killed"),
            (new CrewInjury(pilot, InjuryOutcome.BadlyHurt, 28, PilotSkill.Airmanship), "    Airmanship down a point"),
        })
        {
            var shown = outcome with { Injuries = new[] { injury } };
            Assert.True(shell.Career.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, Array.Empty<MissionObjective>(), true, false, 60f, result), shown)));
            lines = shell.Compose().Lines.Select(l => l.Text).ToList();
            Assert.Contains(text, lines);
            Assert.All(lines.Where(l => l.StartsWith("    ", StringComparison.Ordinal)), l => Assert.True(l.Length <= 40, l));
        }
    }

    [Fact]
    public void TheDebrief_SetsFourInjuredPlanesOnTheLeftPageAboveItsFoot()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        OriginalCareerScreen.FillSeats(state);
        var fliers = state.Hands.Crew.Where(c => c.IsPilot).Prepend(state.Hands.Captain).Take(SortieOrder.MaxSeats).ToList();
        var contract = state.Voyage.Board.Offers[0];
        career.Accept(contract.Id);
        var result = new SortieResult { PrimaryMet = false };
        for (int i = 0; i < SortieOrder.MaxSeats; i++)
        {
            result.Planes.Add(new PlaneReport { Plane = i, Pilot = fliers[i].Id, Crashed = true, Kills = 12, ZoneDamage = new[] { 40, 40, 20, 20 } });
        }

        var outcome = career.CompleteSortie(contract, result)!;

        // Every flier badly hurt a skill down, with every objective line a sortie can earn: the most the page holds.
        var worst = outcome with { Injuries = fliers.Select(f => new CrewInjury(f, InjuryOutcome.BadlyHurt, 28, PilotSkill.Airmanship)).ToList() };
        var met = new[] { new MissionObjective(ObjectiveKind.DestroyWave, false), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve) };
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(false, met, true, false, 60f, result), worst)));

        // Sixteen plane lines on the left page, none past its paper or longer than a row holds unwrapped.
        var lines = shell.Compose().Lines;
        var names = state.Planes.Select(p => p.Build.Name + ": ").ToList();
        var planeLines = lines.Where(l => l.Text.StartsWith("    ", StringComparison.Ordinal) || names.Any(n => l.Text.StartsWith(n, StringComparison.Ordinal))).ToList();
        Assert.Equal(SortieOrder.MaxSeats * 4, planeLines.Count);
        Assert.All(planeLines, l => Assert.True(l.X < 100f && l.Y + l.Size <= 533f && l.Text.Length * l.Size <= 42 * 14, l.Text));
        var objectives = lines.Single(l => l.Text.StartsWith(CareerBriefing.Title(contract.Job) + " contract", StringComparison.Ordinal));
        Assert.True(objectives.Y + (objectives.Text.Split('\n').Length * objectives.Leading) < planeLines.Min(l => l.Y));

        // The right page keeps the money and the standing moved alone above the card.
        Assert.All(lines.Where(l => l.X > 400f && l.Y < 283f), l => Assert.True(l.Text.StartsWith('$') || l.Text is "Contract fee" or "Secondary bonus" or "Standing" or "Heat" or "Fame"
            || l.Text.StartsWith("  ", StringComparison.Ordinal) || l.Text[0] is '+' or '-', l.Text));
    }

    [Fact]
    public void AWonDebrief_ContinuesOntoTheSalvagePage_WhosePicksSellTakeAndEndOnTheBridge()
    {
        var shell = Bridge(out var career);
        var (contract, ending, outcome) = Salvaged(career);
        var state = career.Current!;
        var pool = state.Spoils.Salvage.ToList();
        state.Spoils.EndSalvage();
        state.Spoils.RestoreSalvage(pool, 2);
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome)));

        Press(shell, nameof(UI.Boards.BoardButton.Continue));

        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "SALVAGE");
        Assert.Contains(shell.Compose().Lines, l => l.Text == "Take into the hold: 2 pick(s) left.");
        var rows = shell.Rows.ToList();
        Assert.Equal((pool.Count * 2) + 1, rows.Count);
        Assert.Contains(rows, r => r.Label.EndsWith(" airframe", StringComparison.Ordinal));
        for (int i = 0; i < rows.Count; i++)
        {
            for (int j = i + 1; j < rows.Count; j++)
            {
                var (a, b) = (rows[i], rows[j]);
                Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
            }
        }

        // A sale pays the sell rate and spends a pick; the page stays while a pick is left.
        int cash = state.Ledger.Cash;
        int price = state.Spoils.SalvageSalePrice(pool[0]);
        Press(shell, OriginalCareerScreen.SalvageSellPrefix + "0");
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);

        // The last pick takes an airframe into the gang and lands on the bridge, the rest lost.
        int planes = state.Planes.Count;
        int airframe = state.Spoils.Salvage.ToList().FindIndex(s => s.Kind == SalvageKind.Airframe);
        Press(shell, OriginalCareerScreen.SalvageTakePrefix + airframe.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(planes + 1, state.Planes.Count);
        Assert.True(career.Open(state.Name));
        Assert.Empty(career.Current!.Spoils.Salvage);
    }

    [Fact]
    public void AnUnpickedPool_WaitsOnTheSalvagePageWhenTheGangReopens_AndDoneHandsItOver()
    {
        var shell = Bridge(out var career);
        Salvaged(career);
        Press(shell, OriginalCareerScreen.BridgeBackKey);
        Press(shell, OriginalShell.CareerKey);

        Press(shell, OriginalCareerScreen.GangRowPrefix + "0");

        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        Assert.NotEmpty(career.Current!.Spoils.Salvage);
        Press(shell, OriginalCareerScreen.SalvageDoneKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Empty(career.Current.Spoils.Salvage);
    }

    [Fact]
    public void TheHangar_NamesEachPlaneAsALine_OnlyQueueQueues()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.HangarKey);
        var state = career.Current!;
        Assert.True(state.Planes[0].NeedsRepair);

        // The name is no row: a press on it reaches nothing and queues nothing.
        string name = state.Planes[0].Build.Name;
        Assert.DoesNotContain(shell.Rows, r => r.Label == name);
        var line = shell.Compose().Lines.Single(l => l.Text == name);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(line.X + 4f, line.Y + 6f, true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(line.X + 4f, line.Y + 6f, false, false) });
        Assert.Empty(state.Workshop.Shop);

        Press(shell, OriginalCareerScreen.QueueRowPrefix + "0");

        Assert.True(state.Workshop.QueuedForRepair(0));
        Assert.Equal("DROP", Row(shell, OriginalCareerScreen.QueueRowPrefix + "0").Label);
    }

    [Fact]
    public void TheHangar_QueueAllQueuesEveryWornPlane_FirstJumpsTheQueue_AndACashRefusalShows()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.HangarKey);
        Assert.All(state.Planes, p => Assert.True(p.NeedsRepair));

        // QUEUE ALL foots the left page and queues both planes in order, then greys.
        var all = Row(shell, OriginalCareerScreen.QueueAllKey);
        Assert.True(all.X < 400f && all.Y > Row(shell, OriginalCareerScreen.QueueRowPrefix + "1").Y);
        Press(shell, OriginalCareerScreen.QueueAllKey);
        Assert.Equal(state.Planes.Select(p => p.Build.Name), state.Workshop.Shop.Select(j => j.Plane));
        Assert.False(Row(shell, OriginalCareerScreen.QueueAllKey).Enabled);

        // FIRST takes the second plane to the front; the first's FIRST and UP grey there after.
        Assert.False(Row(shell, OriginalCareerScreen.FirstRowPrefix + "0").Enabled);
        Press(shell, OriginalCareerScreen.FirstRowPrefix + "1");
        Assert.Equal(state.Planes[1].Build.Name, state.Workshop.Shop[0].Plane);
        Assert.False(Row(shell, OriginalCareerScreen.FirstRowPrefix + "1").Enabled);
        Assert.True(career.Open(state.Name));
        Assert.Equal(state.Planes[1].Build.Name, career.Current!.Workshop.Shop[0].Plane);

        // Dropped and broke, the first plane's line names why its QUEUE is grey.
        state = career.Current;
        Press(shell, OriginalCareerScreen.QueueRowPrefix + "0");
        state.Ledger.TrySpend(state.Day, LedgerCategory.Upkeep, state.Ledger.Cash, "spent");
        Assert.False(Row(shell, OriginalCareerScreen.QueueRowPrefix + "0").Enabled);
        Assert.Contains("Not enough cash", Lines(shell));
    }

    [Fact]
    public void TheHangar_QueuesPlanesForTheMechanicMovesThemUpAndDropsThem()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.HangarKey);
        Assert.False(Row(shell, OriginalCareerScreen.UpRowPrefix + "0").Enabled);

        Press(shell, OriginalCareerScreen.QueueRowPrefix + "0");
        Press(shell, OriginalCareerScreen.QueueRowPrefix + "1");

        Assert.Equal(state.Planes.Select(p => p.Build.Name), state.Workshop.Shop.Select(j => j.Plane));
        Assert.Equal("DROP", Row(shell, OriginalCareerScreen.QueueRowPrefix + "0").Label);
        Assert.False(Row(shell, OriginalCareerScreen.UpRowPrefix + "0").Enabled);
        Press(shell, OriginalCareerScreen.UpRowPrefix + "1");
        Assert.Equal(state.Planes[1].Build.Name, state.Workshop.Shop[0].Plane);
        Assert.Contains(shell.Compose().Lines, l => l.Text.StartsWith("no. 1, ", StringComparison.Ordinal));

        // DROP takes a plane out, and the queue is saved.
        Press(shell, OriginalCareerScreen.QueueRowPrefix + "0");
        Assert.False(state.Planes[0].InShop);
        Assert.True(career.Open(state.Name));
        Assert.Equal(new[] { state.Planes[1].Build.Name }, career.Current!.Workshop.Shop.Select(j => j.Plane));

        // The page's rows stand clear of each other, REFIT's column included.
        var rows = shell.Rows.Where(r => r.Visible).ToList();
        foreach (var a in rows)
        {
            Assert.DoesNotContain(rows, b => !ReferenceEquals(a, b)
                && a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height);
        }
    }

    [Fact]
    public void Refit_OpensTheOriginalHangarOnAGangPlaneAndFitsFromTheHold()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        var plane = state.Planes[0];
        var spare = EngineStock.Of(plane.Build.Airframe, 4);
        state.Hold.AddEngines(spare, 1);
        int engine = plane.Build.Engine;
        Press(shell, OriginalCareerScreen.HangarKey);

        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");

        Assert.Equal(OriginalScreen.HangarEngine, shell.Screen);
        Assert.True(shell.Hangar!.CareerMode);
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalHangarScreen.SellPlanesKey);

        // The engine list holds the plane's own, none and the hold's spare; the spare goes in.
        Press(shell, OriginalHangarScreen.EngineDropKey);
        Assert.Equal(3, shell.Rows.Count(r => r.Key.StartsWith(OriginalHangarScreen.EngineDropKey + ":", StringComparison.Ordinal)));
        Press(shell, OriginalHangarScreen.EngineDropKey + ":2");
        Assert.Equal(4, plane.Build.Engine);
        Assert.Equal(1, state.Hold.EnginesOf(EngineStock.Of(plane.Build.Airframe, engine)));

        // CANCEL leaves for the hangar page with the visit undone, saved too, and no work queued.
        Press(shell, OriginalHangarScreen.CancelBuildKey);
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Assert.Equal(engine, career.Current!.Planes[0].Build.Engine);
        Assert.Equal(1, career.Current.Hold.EnginesOf(spare));
        Assert.Empty(career.Current.Workshop.Shop);
        Assert.True(career.Open(state.Name));
        Assert.Equal(engine, career.Current!.Planes[0].Build.Engine);

        // READY leaves with the fit kept and saved, and the engine swap's twelve hours in the
        // mechanic's queue ground the plane. The airframe stands locked.
        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");
        Press(shell, OriginalHangarScreen.EngineDropKey);
        Press(shell, OriginalHangarScreen.EngineDropKey + ":2");
        Press(shell, OriginalHangarScreen.ReadyKey);
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Assert.True(career.Open(state.Name));
        Assert.Equal(4, career.Current!.Planes[0].Build.Engine);
        Assert.Equal(new[] { new ShopJob(state.Planes[0].Build.Name, 0, 12, Repair: false) }, career.Current.Workshop.Shop);
        Assert.False(career.Current.Planes[0].CanFly);
        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");
        Press(shell, "PX_B_AIRFRAME");
        Assert.False(Row(shell, OriginalHangarScreen.AirframeDropKey).Enabled);

        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Assert.False(shell.Hangar.CareerMode);
    }

    [Fact]
    public void Refit_ChargesArmourRefusesWhatCashCannotCoverAndPaintsTheGang()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.HangarKey);
        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");
        Press(shell, "PX_B_ARMOR");
        int presses = state.Planes[0].Build.ArmourTail;
        int cash = state.Ledger.Cash;

        Press(shell, "AR_D_POINT1");
        Press(shell, "AR_D_POINT1:" + (presses + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(presses + 1, state.Planes[0].Build.ArmourTail);
        Assert.Equal(cash - HangarEconomy.ArmourStepCost, state.Ledger.Cash);

        // A press that would sink the plane is refused without a dialog. Nothing is bought, the tail's
        // press stays, the list stays open and the hub names the reason.
        cash = state.Ledger.Cash;
        int nose = state.Planes[0].Build.ArmourNose;
        var build = state.Planes[0].Build;
        (build.ArmourLeftWing, build.ArmourRightWing, build.LeftHardpoints, build.RightHardpoints) =
            (CustomPlaneDef.MaxArmourUnits, CustomPlaneDef.MaxArmourUnits, CustomPlaneDef.MaxHardpointsPerWing, CustomPlaneDef.MaxHardpointsPerWing);
        Press(shell, "AR_D_POINT0");
        Press(shell, "AR_D_POINT0:" + CustomPlaneDef.MaxArmourUnits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(shell.Dialog);
        Assert.Equal((nose, presses + 1, cash), (state.Planes[0].Build.ArmourNose, state.Planes[0].Build.ArmourTail, state.Ledger.Cash));
        Assert.Equal("AR_D_POINT0", shell.Hangar!.OpenHangarDropdown);
        Assert.Contains("The plane would be overweight", Lines(shell));

        // With the cash spent, a light press is refused for the cash. The standing row closes the
        // list and clears the reason.
        state.Ledger.TrySpend(state.Day, LedgerCategory.Upkeep, state.Ledger.Cash, "spent");
        Press(shell, "AR_D_POINT0:" + (nose + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(nose, state.Planes[0].Build.ArmourNose);
        Assert.Contains("Not enough cash", Lines(shell));
        Assert.DoesNotContain("The plane would be overweight", Lines(shell));
        Press(shell, "AR_D_POINT0:" + nose.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(shell.Hangar.OpenHangarDropdown);
        Assert.DoesNotContain("Not enough cash", Lines(shell));

        Press(shell, "PX_B_PAINT");
        Press(shell, OriginalHangarScreen.PatternDropKey);
        Press(shell, OriginalHangarScreen.PatternDropKey + ":1");
        Press(shell, OriginalHangarScreen.PaintGangKey);
        Assert.Equal(state.Planes[0].Build.PaintColours, state.Planes[1].Build.PaintColours);
        Press(shell, OriginalShell.DialogOkKey);
        Assert.Equal(OriginalScreen.HangarPaint, shell.Screen);
    }

    [Fact]
    public void Refit_APaintPickEndsThatPlanesShippedSkinsAndSaves()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Planes[0].ShippedSkins = true;
        state.Planes[1].ShippedSkins = true;
        Press(shell, OriginalCareerScreen.HangarKey);
        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");

        Press(shell, "PX_B_PAINT");
        Press(shell, OriginalHangarScreen.PatternDropKey);
        Press(shell, OriginalHangarScreen.PatternDropKey + ":1");

        Assert.False(state.Planes[0].ShippedSkins);
        Assert.True(state.Planes[1].ShippedSkins);
        Assert.True(career.Open(state.Name));
        Assert.Equal(new[] { false, true }, career.Current!.Planes.Select(p => p.ShippedSkins));
    }

    [Fact]
    public void Refit_TheNameBoxRenamesThePlane_ItsQueuedJobFollowing_AndRefusesAnotherPlanesName()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Planes[0].Damage(ArmourZone.Nose, 3);
        Assert.True(state.Workshop.QueueRepair(0));
        string name = state.Planes[0].Build.Name, other = state.Planes[1].Build.Name;
        Press(shell, OriginalCareerScreen.HangarKey);
        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");
        Press(shell, OriginalHangarScreen.HubNameFieldKey);
        Assert.True(shell.CapturingText);

        shell.Step(new MenuCommands { Typed = "X" });

        Assert.Equal(name + "X", state.Planes[0].Build.Name);
        Assert.Equal(name + "X", Row(shell, OriginalHangarScreen.HubNameFieldKey).Label);
        Assert.Equal(name + "X", Assert.Single(state.Workshop.Shop).Plane);

        // Erased to nothing, then typed as the other plane's name, the box keeps the draft and its
        // reason. The plane keeps the last name the career took.
        for (int i = 0; i <= name.Length; i++)
        {
            shell.Step(new MenuCommands { Erase = true });
        }

        Assert.Contains("Name the plane", Lines(shell));
        shell.Step(new MenuCommands { Typed = other });
        Assert.Equal(other, Row(shell, OriginalHangarScreen.HubNameFieldKey).Label);
        Assert.Contains("Another plane carries that name", Lines(shell));
        Assert.NotEqual(other, state.Planes[0].Build.Name);
        Assert.Equal(other, state.Planes[1].Build.Name);

        // CANCEL undoes the visit's name with its parts; READY keeps it, saved.
        Press(shell, OriginalHangarScreen.CancelBuildKey);
        Assert.Equal((name, name), (career.Current!.Planes[0].Build.Name, career.Current.Workshop.Shop.Single().Plane));
        Press(shell, OriginalCareerScreen.RefitRowPrefix + "0");
        Press(shell, OriginalHangarScreen.HubNameFieldKey);
        shell.Step(new MenuCommands { Typed = "X" });
        Press(shell, OriginalHangarScreen.ReadyKey);
        Assert.True(career.Open(state.Name));
        Assert.Equal((name + "X", name + "X"), (career.Current!.Planes[0].Build.Name, career.Current.Workshop.Shop.Single().Plane));
    }

    [Fact]
    public void ThePort_SellsSpecialistRoundsAndARocketForCash()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var line = state.Voyage.Shelf.SpecialistStock.First().Key;
        foreach (var plane in state.Planes)
        {
            Array.Fill(plane.Build.Guns, default);
        }

        state.Planes[0].Build.Guns[0] = new GunChoice(line.Calibre, false);
        Press(shell, OriginalCareerScreen.PortKey);
        var rows = shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.ShelfRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(rows, r => r.Label.Contains("Slug", StringComparison.Ordinal));

        int before = state.Ledger.Cash;
        Press(shell, rows[0].Key);

        Assert.Equal(PortShelf.RoundsPerLot, state.Hold.RoundsOf(line));
        Assert.Equal(before - PortShelf.LotPrice(line, state.Tunes), state.Ledger.Cash);
        var (rocket, stock) = state.Voyage.Shelf.RocketStock.First();
        int cash = state.Ledger.Cash;
        Press(shell, shell.Rows.Single(r => r.Label.Contains('\t', StringComparison.Ordinal) && r.Label.Split('\t')[1] == rocket).Key);

        Assert.Equal(1, state.Hold.RocketsOf(rocket));
        Assert.Equal(stock - 1, state.Voyage.Shelf.RocketsOf(rocket));
        Assert.Equal(cash - state.Tunes.RocketPrice(rocket), state.Ledger.Cash);
    }

    [Fact]
    public void ThePortsMarket_SellsAnAirframeAndItsSalePageSellsAPlane()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.PortKey);
        Assert.Equal("MARKET", Row(shell, OriginalCareerScreen.PortPageKey).Label);

        Press(shell, OriginalCareerScreen.PortPageKey);
        var trade = shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.TradeRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(trade);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "THE MARKET");
        var buy = trade.First(r => r.Label.Contains(" airframe\t", StringComparison.Ordinal) && r.Enabled);
        Press(shell, buy.Key);
        Assert.Equal(3, state.Planes.Count);
        Assert.False(state.Planes[2].CanFly);

        // The sale page: a starter sells, the last plane that flies does not.
        Press(shell, OriginalCareerScreen.PortPageKey);
        Assert.Equal("ZEPPELIN", Row(shell, OriginalCareerScreen.PortPageKey).Label);
        int cash = state.Ledger.Cash;
        int price = state.Market.PlaneSalePrice(1);
        Press(shell, OriginalCareerScreen.TradeRowPrefix + "1");
        Assert.Equal(2, state.Planes.Count);
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.False(Row(shell, OriginalCareerScreen.TradeRowPrefix + "0").Enabled);

        Press(shell, OriginalCareerScreen.PortPageKey);
        Assert.Equal("AMMUNITION", Row(shell, OriginalCareerScreen.PortPageKey).Label);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(OriginalCareerScreen.ShelfRowPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void TheZeppelinPage_UpgradesAtAShipyardAndNamesEachRefusal()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Zeppelin(shell);
        Assert.Contains(Lines(shell), l => l == "THE ZEPPELIN");
        Assert.Contains(Lines(shell), l => l == "Kapuai Islands, Hawaii: no shipyard");
        var modules = ModuleRows(shell);
        Assert.Equal(9, modules.Count);
        Assert.All(modules, r => Assert.False(r.Enabled));

        // Each row is the table's level, system, days and price under the column heads. Its refusal
        // stands in its tag alone, since the port's line already says there is no shipyard.
        Assert.Equal("1\tHangar deck\t5\t$8,000", modules[0].Label);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "System" && l.Bold);
        Assert.DoesNotContain(shell.Compose().Lines, l => l.Ink == CSVM.UI.Boards.BoardInk.Alarm);
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalCareerScreen.CellsYardKey);

        // At Hollywood's shipyard the cash refuses until there is enough, named once on a red line.
        state.Voyage.MoorAt("hollywood");
        Assert.Contains(Lines(shell), l => l == "Hollywood, Hollywood: a shipyard");
        Assert.Single(shell.Compose().Lines, l => l.Text == "Not enough cash" && l.Ink == CSVM.UI.Boards.BoardInk.Alarm);
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 10_000);
        Assert.All(ModuleRows(shell), r => Assert.True(r.Enabled));
        Assert.Equal(
            new[] { "1\tEngines\t5\t$8,000", "1\tRadio room\t5\t$8,000", "1\tCargo hold\t5\t$8,000", "1\tBrig\t5\t$8,000" },
            ModuleRows(shell).Skip(5).Select(r => r.Label));

        // The focused row's tag names the system, says what it does and what the next level changes.
        string engines = OriginalCareerScreen.ModuleRowPrefix + ((int)ZeppelinModule.Engines).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Hover(shell, engines);
        Assert.Equal(
            new[] { "Engines", "Shorter trips, more fuel burnt a day.", "A navigator aboard cuts the days more.", "Next level:", "Trip days x1 to x0.85", "Fuel a day x1 to x1.15", "+$150 upkeep a week" },
            TagLines(shell).Select(l => l.Text));

        int cash = state.Ledger.Cash;
        Press(shell, engines);

        // The yard's line says it is at work; neither a row nor the tag repeats it.
        Assert.Equal(new YardWork(ZeppelinModule.Engines, 5), state.Zeppelin.Work);
        Assert.Equal(cash - 8000, state.Ledger.Cash);
        Assert.All(ModuleRows(shell), r => Assert.False(r.Enabled));
        Assert.DoesNotContain(Lines(shell), l => l == "The shipyard is already at work");
        Assert.Contains(Lines(shell), l => l == "Yard: Engines to level 2 in 5 day(s)");
        Assert.True(career.Open(state.Name));
        Assert.Equal(new YardWork(ZeppelinModule.Engines, 5), career.Current!.Zeppelin.Work);

        // A module at its top level reads dashes; the caps and the upkeep read under the rows.
        career.Current.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, CSVM.Session.Career.Zeppelin.MaxLevel);
        Assert.Equal("3\tHangar deck\t-\t-", ModuleRows(shell)[0].Label);
        Assert.Contains(Lines(shell), l => l == "Planes 2 of 8 on the hangar deck");
        Assert.Contains(Lines(shell), l => l == "Crew " + career.Current.Hands.Crew.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of 6 in the quarters");
        Assert.Contains(Lines(shell), l => l == "Weekly upkeep $800");
    }

    [Fact]
    public void TheZeppelinPage_RepairsWreckedCellsAtTheYardOrQueuesThemForTheMechanic()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.WreckGasCells();
        Zeppelin(shell);
        Assert.Contains(Lines(shell), l => l == "Gas cells wrecked, travel at half speed");
        Assert.Equal("\tRepair at yard\t3\t$3,000", Row(shell, OriginalCareerScreen.CellsYardKey).Label);
        Assert.False(Row(shell, OriginalCareerScreen.CellsYardKey).Enabled);
        Assert.Equal("\tRepair in shop\t24 h\t$2,250", Row(shell, OriginalCareerScreen.CellsQueueKey).Label);

        Press(shell, OriginalCareerScreen.CellsQueueKey);
        Assert.Contains(state.Workshop.Shop, j => j.Plane == Workshop.GasCellsJob);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "In the mechanic's queue" && l.Ink == CSVM.UI.Boards.BoardInk.Alarm);
        Assert.False(Row(shell, OriginalCareerScreen.CellsQueueKey).Enabled);

        // The shipyard takes the cells out of the mechanic's queue, and saves.
        state.Voyage.MoorAt("hollywood");
        int cash = state.Ledger.Cash;
        Press(shell, OriginalCareerScreen.CellsYardKey);
        Assert.Equal(new YardWork(ZeppelinModule.GasCells, 3, Repair: true), state.Zeppelin.Work);
        Assert.Equal(cash - 3000, state.Ledger.Cash);
        Assert.DoesNotContain(state.Workshop.Shop, j => j.Plane == Workshop.GasCellsJob);
        Assert.False(Row(shell, OriginalCareerScreen.CellsQueueKey).Enabled);
        Hover(shell, OriginalCareerScreen.CellsQueueKey);
        Assert.Equal("Repair in shop", TagLines(shell).First().Text);
        Assert.Contains(Lines(shell), l => l == "Yard: gas cells mended in 3 day(s)");
        Assert.True(career.Open(state.Name));
        Assert.True(career.Current!.Zeppelin.Work is { Repair: true });
    }

    [Fact]
    public void ThePort_NamesABrokerOnEveryPage_AndTheCapsGreyTheMarketsAirframesAndTheCrewsHire()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Market.RestoreBroker(state.Voyage.Moored);
        Press(shell, OriginalCareerScreen.PortKey);
        for (int page = 0; page < 4; page++)
        {
            Assert.Contains(Lines(shell), l => l == "Broker in port: 60 % for salvaged parts.");
            Assert.Contains(Lines(shell), l => l == "Kapuai Islands, Hawaii: no shipyard");
            Press(shell, OriginalCareerScreen.PortPageKey);
        }

        // A full hangar deck greys the market's airframes, full quarters the crew page's HIRE.
        Press(shell, OriginalCareerScreen.PortPageKey);
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000);
        Assert.NotNull(state.Market.BuyAirframe(state.Voyage.Shelf.Airframes.First().Key, "Spare"));
        Assert.True(state.HangarFull);
        Assert.All(TradeRows(shell).Where(r => r.Label.Contains(" airframe\t", StringComparison.Ordinal)), r => Assert.False(r.Enabled));

        // The page names why on one red line, each reason once; spent out, every buy is refused for
        // the cash too.
        Assert.Single(shell.Compose().Lines, l => l.Text == "The hangar deck is full" && l.Ink == CSVM.UI.Boards.BoardInk.Alarm);
        state.Ledger.TrySpend(state.Day, LedgerCategory.Upkeep, state.Ledger.Cash, "spent");
        Assert.All(TradeRows(shell), r => Assert.False(r.Enabled));
        Assert.Contains("The hangar deck is full. Not enough cash", Lines(shell));
        Press(shell, OriginalCareerScreen.PageBackKey);
        while (!state.Hands.QuartersFull)
        {
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Mechanic, CareerDice.For(state.Seed, "test-caps", state.Hands.Crew.Count), (5, 5), state.Tunes));
        }

        Press(shell, OriginalCareerScreen.CrewKey);
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.HireRowPrefix, StringComparison.Ordinal)), r => Assert.False(r.Enabled));
        Assert.Contains("The crew quarters are full", Lines(shell));
    }

    [Fact]
    public void TheSalePage_IsATableOfCountNameAndRightAlignedPrice_ThatScrollsByWheelAndKeys()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        for (int i = 0; i < 20; i++)
        {
            state.Hold.AddRockets("wep_" + (100 + i).ToString(System.Globalization.CultureInfo.InvariantCulture), i + 1);
        }

        Press(shell, OriginalCareerScreen.PortKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Press(shell, OriginalCareerScreen.PortPageKey);

        // Sixteen rows show of the planes and the twenty rockets, one window down the left page.
        var rows = TradeRows(shell);
        Assert.Equal(16, rows.Count);
        Assert.Equal(OriginalCareerScreen.TradeRowPrefix + "0", rows[0].Key);
        Assert.All(rows, r => Assert.Equal(rows[0].X, r.X));

        // A row: the bare count, the name, and the price against the row's right edge, each on one line.
        var row = rows.Single(r => r.Label.Split('\t')[1] == "wep_100");
        Assert.Equal(new[] { "1", "wep_100" }, row.Label.Split('\t')[..2]);
        var cells = shell.Compose().Lines.Where(l => l.Y == row.Y + 2f).OrderBy(l => l.X).ToList();
        Assert.Equal(3, cells.Count);
        Assert.Equal("1", cells[0].Text);
        Assert.Equal("wep_100", cells[1].Text);
        Assert.StartsWith("$", cells[2].Text, StringComparison.Ordinal);
        Assert.Equal(UI.Boards.BoardJustify.Right, cells[2].Justify);
        Assert.Equal(row.X + row.Width - 2f, cells[2].X + cells[2].Width, 3);
        Assert.All(cells, c => Assert.True(c.Marquee, c.Text));
        Assert.Contains(shell.Compose().Lines, l => l.Text == "1 to 16 of 22; scroll for more.");

        // The wheel over the table moves it a row.
        var top = rows[0];
        shell.Step(new MenuCommands { Pointer = new MenuPointer(top.X + 4f, top.Y + 4f, false, false, Wheel: 1) });
        Assert.Equal(OriginalCareerScreen.TradeRowPrefix + "1", TradeRows(shell)[0].Key);

        // Down off the window's last row scrolls it on, the focus staying on the last row shown.
        var last = TradeRows(shell)[^1];
        shell.Step(new MenuCommands { Pointer = new MenuPointer(last.X + 4f, last.Y + 4f, false, false) });
        Assert.Equal(last.Key, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(OriginalCareerScreen.TradeRowPrefix + "2", TradeRows(shell)[0].Key);
        Assert.Equal(OriginalCareerScreen.TradeRowPrefix + "17", shell.FocusedKey);

        // A press on a scrolled row sells that row's stock.
        string id = Row(shell, OriginalCareerScreen.TradeRowPrefix + "17").Label.Split('\t')[1];
        int held = state.Hold.RocketsOf(id);
        Press(shell, OriginalCareerScreen.TradeRowPrefix + "17");
        Assert.Equal(held - 1, state.Hold.RocketsOf(id));
    }

    [Fact]
    public void TheHold_ReadsEmptyWhenItHoldsNothing()
    {
        var shell = Bridge(out var career);
        var hold = career.Current!.Hold;
        Assert.Empty(hold.Rounds);
        Assert.Empty(hold.Rockets);
        Assert.Empty(hold.Guns);
        Assert.Empty(hold.Engines);

        Press(shell, OriginalCareerScreen.HangarKey);

        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();
        Assert.Contains("Empty", lines);
        Assert.DoesNotContain(lines, l => l.Contains("slug", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ThePlanePicker_ListsEveryPlane_SeatsAFitOneAndRefusesAGroundedOne()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        OriginalCareerScreen.FillSeats(state);
        state.Planes[3].DamagedParts = PlaneParts.Engine;
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, WingedOffer(career));
        Press(shell, OriginalCareerScreen.AcceptKey);
        Press(shell, OriginalCareerScreen.FlyKey);
        Press(shell, nameof(UI.Boards.BoardButton.GoToFlightCheck));
        var sortie = shell.Career!.Sortie!;
        Assert.Equal(new[] { 0, 1, 2 }, sortie.Picks.Select(p => p.Plane));

        Press(shell, nameof(UI.Boards.BoardButton.ChangePlane));

        // Each plane's name, airframe and state; the grounded one greyed and refused.
        Assert.Equal(OriginalScreen.CareerPlanePick, shell.Screen);
        var rows = shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.PickRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(state.Planes.Count, rows.Count);
        Assert.Equal(new[] { "fit, this seat", "fit, wingman 1's", "fit, wingman 2's", "grounded: engine damaged" }, rows.Select(r => r.Label.Split('\t')[2]));
        Assert.Equal(new[] { true, true, true, false }, rows.Select(r => r.Enabled));
        Assert.All(rows.Select((r, i) => (r, i)), p => Assert.Equal(state.Planes[p.i].Build.Name, p.r.Label.Split('\t')[0]));
        Assert.False(sortie.SeatPlane(0, 3));
        var drawn = shell.Rows.ToList();
        foreach (var (a, b) in drawn.SelectMany((a, i) => drawn.Skip(i + 1).Select(b => (a, b))))
        {
            Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
        }

        // BACK keeps the seat's plane; a seated plane swaps seats; a mended spare takes the seat.
        Press(shell, OriginalCareerScreen.PickBackKey);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Press(shell, nameof(UI.Boards.BoardButton.ChangePlane));
        Press(shell, OriginalCareerScreen.PickRowPrefix + "2");
        Assert.Equal(new[] { 2, 1, 0 }, sortie.Picks.Select(p => p.Plane));
        state.Planes[3].DamagedParts = PlaneParts.None;
        Press(shell, nameof(UI.Boards.BoardButton.ChangePlane));
        Assert.Equal("fit", Row(shell, OriginalCareerScreen.PickRowPrefix + "3").Label.Split('\t')[2]);
        Press(shell, OriginalCareerScreen.PickRowPrefix + "3");
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.Equal(new[] { 3, 1, 0 }, sortie.Picks.Select(p => p.Plane));
    }

    [Fact]
    public void Refit_ShowsASalvagedPlanesShippedSkinsUntilItIsPainted()
    {
        Assert.Null(new UI.Hangar.HangarPreviewPose(0, 0, 0, 0, default, default, default, 0, 0, 0, Shipped: true).Paint());
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Planes[1].ShippedSkins = true;
        Press(shell, OriginalCareerScreen.HangarKey);

        Press(shell, OriginalCareerScreen.RefitRowPrefix + "1");
        Assert.True(shell.Hangar!.CareerShipped);
        Press(shell, "PX_B_PAINT");
        Assert.True(shell.Hangar.CareerShipped);
        Press(shell, OriginalHangarScreen.PatternDropKey);
        Press(shell, OriginalHangarScreen.PatternDropKey + ":1");
        Assert.False(shell.Hangar.CareerShipped);
    }

    [Fact]
    public void TheCrewPage_RaisesASkillWhenTheExperienceCoversIt_AndGreysTheRest()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.Single(c => c.IsPilot);
        int index = state.Hands.Crew.ToList().IndexOf(pilot);
        pilot[PilotSkill.Airmanship] = CrewMember.MaxSkill;
        int rating = pilot[PilotSkill.Gunnery];
        pilot.Experience = state.Tunes.SkillPointCosts[rating];
        Press(shell, OriginalCareerScreen.CrewKey);
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);

        // No FIRE for the captain, no raise rows for the mechanic; a skill at 9 is greyed and costs "-".
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalCareerScreen.FireRowPrefix + "0");
        var mechanic = state.Hands.Crew.ToList().IndexOf(state.Hands.Crew.Single(c => c.Role == CrewRole.Mechanic));
        Assert.DoesNotContain(shell.Rows, r => r.Key == Raise(mechanic, PilotSkill.Gunnery));
        Assert.False(Row(shell, Raise(index, PilotSkill.Airmanship)).Enabled);
        Assert.True(Row(shell, Raise(index, PilotSkill.Gunnery)).Enabled);
        Assert.Contains(shell.Compose().Lines, l => l.Text.StartsWith("Exp " + pilot.Experience.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            && l.Text.Contains(", -,", StringComparison.Ordinal));

        Press(shell, Raise(index, PilotSkill.Gunnery));

        Assert.Equal(rating + 1, pilot[PilotSkill.Gunnery]);
        Assert.Equal(0, pilot.Experience);
        Assert.Equal($"Gun {rating + 1}", Row(shell, Raise(index, PilotSkill.Gunnery)).Label);

        // With nothing banked every raise is greyed and a press changes nothing.
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.RaiseRowPrefix, StringComparison.Ordinal)), r => Assert.False(r.Enabled));
        Press(shell, Raise(index, PilotSkill.Nerve));
        Assert.Equal(0, pilot.Experience);
        Assert.True(career.Open(state.Name));
        Assert.Equal(rating + 1, career.Current!.Hands.Crew.Single(c => c.IsPilot)[PilotSkill.Gunnery]);
    }

    [Fact]
    public void TheCrewPage_HiresARecruitAndFiresAMemberAfterAsking()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalCareerScreen.CrewKey);
        var pool = state.Voyage.Recruits.Candidates.ToList();
        Assert.Equal(pool.Count, shell.Rows.Count(r => r.Key.StartsWith(OriginalCareerScreen.HireRowPrefix, StringComparison.Ordinal)));
        Assert.Contains(shell.Compose().Lines, l => l.Text == pool[0].Name);
        string fee = string.Format(System.Globalization.CultureInfo.InvariantCulture, "fee ${0:N0}", state.Hands.HireFee(pool[0]));
        Assert.Contains(shell.Compose().Lines, l => l.Text == fee);
        int bill = state.Hands.WageBill;
        int cash = state.Ledger.Cash;

        Press(shell, OriginalCareerScreen.HireRowPrefix + "0");

        Assert.Contains(pool[0], state.Hands.Crew);
        Assert.Equal(cash - state.Hands.HireFee(pool[0]), state.Ledger.Cash);
        Assert.Equal(bill + pool[0].Wage, state.Hands.WageBill);
        Assert.Equal(pool.Count - 1, state.Voyage.Recruits.Candidates.Count);
        Assert.Contains(shell.Compose().Lines, l => l.Text.StartsWith("Wage bill " + string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", state.Hands.WageBill), StringComparison.Ordinal));

        // FIRE asks; Keep leaves the member, Fire takes them off the crew and the save.
        int hired = state.Hands.Crew.ToList().IndexOf(pool[0]);
        string fire = OriginalCareerScreen.FireRowPrefix + hired.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Press(shell, fire);
        Press(shell, OriginalShell.DialogNoKey);
        Assert.Contains(pool[0], state.Hands.Crew);
        Press(shell, fire);
        Press(shell, OriginalShell.DialogYesKey);
        Assert.DoesNotContain(pool[0], state.Hands.Crew);
        Assert.Equal(bill, state.Hands.WageBill);
        Assert.True(career.Open(state.Name));
        Assert.DoesNotContain(career.Current!.Hands.Crew, c => c.Id == pool[0].Id);

        // The captain is never fired, whatever the page offers.
        Assert.False(career.Fire(career.Current.Hands.Captain.Id));
    }

    [Fact]
    public void TheCrewPage_ScrollsALargeCrewWithNothingOverlappingOrRunningOffThePaper()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        OriginalCareerScreen.FillSeats(state);
        for (int n = 0; n < 4; n++)
        {
            var pilot = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "test-crew", n), (9, 9), state.Tunes));
            (pilot.Traits, pilot.Experience, pilot.Sorties, pilot.Kills) = (PilotTraits.Gunslinger | PilotTraits.Careful | PilotTraits.Hothead, 9999, 999, 999);
            (pilot.Injury, pilot.InjuryDaysLeft) = (InjuryState.BadlyHurt, 28);
        }

        state.Hands.Enlist(CrewMember.Roll(CrewRole.Quartermaster, CareerDice.For(state.Seed, "test-crew", 9), (9, 9), state.Tunes));
        Press(shell, OriginalCareerScreen.CrewKey);

        // In every window no row lies over another and no caption under a row. No line runs past the
        // paper or past what 320 px holds unwrapped (42 characters at 14 pt). MORE scrolls on and wraps.
        Assert.Contains(shell.Compose().Lines, l => l.Text.StartsWith("1 to ", StringComparison.Ordinal) && l.Text.EndsWith("; scroll for more.", StringComparison.Ordinal));
        var names = new System.Collections.Generic.HashSet<string>();
        for (int window = 0; window < 20 && (window == 0 || !shell.Rows.Any(r => r.Key == OriginalCareerScreen.FireRowPrefix + "1")); window++)
        {
            var rows = shell.Rows.ToList();
            foreach (var (a, b) in rows.SelectMany((a, i) => rows.Skip(i + 1).Select(b => (a, b))))
            {
                Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
            }

            var lines = shell.Compose().Lines.Where(l => l.Y > 100f && l.Row < 0).ToList();
            Assert.All(lines, l => Assert.True(l.Y + l.Size <= 533f && l.Text.Length * l.Size <= 42 * 14, l.Text));
            // A caption runs 320 px unless it carries its own width, as the morale cell beside FIRE does.
            Assert.All(lines.Where(l => l.Size < 17f), l => Assert.DoesNotContain(rows, r => l.Y < r.Y + r.Height && r.Y < l.Y + l.Size && l.X < r.X + r.Width
                && r.X < l.X + (l.Width > 0f ? l.Width : 320f)));
            names.UnionWith(lines.Where(l => l.X < 400f).Select(l => l.Text).Where(t => state.Hands.Crew.Any(c => c.Name == t)));
            Press(shell, OriginalCareerScreen.CrewPageKey);
        }

        Assert.Equal(state.Hands.Crew.Select(c => c.Name).ToHashSet(), names);

        // The wheel over the list scrolls it a member at a time, and stops at its end.
        var list = shell.Lists.Single(l => l.Key == OriginalCareerScreen.ListKey).Window;
        Assert.Equal(0, list.Top);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(list.X + 10f, list.Y + 10f, false, false, 1) });
        Assert.Equal(1, shell.Lists.Single(l => l.Key == OriginalCareerScreen.ListKey).Window.Top);
        Assert.DoesNotContain(shell.Compose().Lines, l => l.Text == state.Hands.Captain.Name);
        Assert.Contains(shell.Rows, r => r.Key == OriginalCareerScreen.FireRowPrefix + "1");
        shell.Step(new MenuCommands { Pointer = new MenuPointer(list.X + 10f, list.Y + 10f, false, false, 50) });
        Assert.Equal(list.LastTop, shell.Lists.Single(l => l.Key == OriginalCareerScreen.ListKey).Window.Top);
    }

    [Fact]
    public void TheReputationPage_ShowsHeatStandingAndRivals_TagsWhatATierGives_AndScrollsTheRivals()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        (state.Notoriety.Heat, state.Notoriety.Fame) = (60, 7);
        string nation = CareerPorts.All[1].Nation;
        state.Standing.Change(nation, -70);
        var captive = state.Rivals.Aces[1];
        captive.State = AceState.Captive;
        var away = state.Rivals.Aces[^1];
        away.ReturnsOnWeek = state.Week + 2;
        Press(shell, OriginalCareerScreen.LedgerKey);
        Press(shell, OriginalCareerScreen.ReputationKey);
        Assert.Equal(OriginalScreen.CareerReputation, shell.Screen);

        // Heat and fame with the next threshold's meaning.
        Assert.Contains("Heat 60 of 100, fame 7", Lines(shell));
        Assert.Contains("At 75: lawful ports closed, a region hunted", Lines(shell));

        // Every faction met is a row of its standing, name and tier: the moved one and each offer's two.
        var standing = Terms(shell, OriginalCareerScreen.StandingRowPrefix);
        string hated = "-70\t" + Factions.Shipped.Of(nation)!.Name + "\thated";
        Assert.Equal(hated, standing[^1].Label);
        Assert.All(state.Voyage.Board.Offers.SelectMany(o => new[] { o.EmployerFaction, o.TargetFaction }),
            id => Assert.Contains(standing, r => r.Label == "0\t" + Factions.Shipped.Of(id)!.Name + "\tneutral" || r.Label == hated));

        // The focused row's tag holds what the tier gives and nothing the row says.
        Hover(shell, standing[^1].Key);
        var tag = TagLines(shell).Select(l => l.Text).ToList();
        Assert.Contains("Its offers pay x0.7", tag);
        Assert.Contains("-2 negotiation points", tag);
        Assert.Contains("Prices x1.2 at its ports", tag);
        Assert.Contains("Its ports refuse a mooring", tag);
        Assert.DoesNotContain(tag, l => l.Contains("hated", StringComparison.Ordinal) || l.Contains("-70", StringComparison.Ordinal));
        Hover(shell, standing[0].Key);
        Assert.Contains("Its terms and prices as offered", TagLines(shell).Select(l => l.Text));

        // The rivals: each gang's name and home, its strength and grudge, then its aces with their states.
        var rivals = Terms(shell, OriginalCareerScreen.RivalRowPrefix);
        var first = state.Rivals.All[0];
        Assert.Equal(Factions.Shipped.Of(first.Faction)!.Name.ToUpperInvariant() + ", " + first.Home, rivals[0].Label);
        Assert.Equal("Strength " + first.Strength.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", grudge 0", rivals[1].Label);
        var captiveRow = rivals.Single(r => r.Label == "Lt\t" + captive.Name + "\t" + career.AirframeLabel(captive.Airframe) + "\tcaptive");

        // An ace row's four cells each keep to one line at the caption size, the state against the row's right edge.
        var cells = shell.Compose().Lines.Where(l => l.Y == captiveRow.Y + 4f && l.X >= captiveRow.X).OrderBy(l => l.X).ToList();
        Assert.Equal(new[] { "Lt", captive.Name, career.AirframeLabel(captive.Airframe), "captive" }, cells.Select(c => c.Text));
        Assert.All(cells, c => Assert.True(c.Marquee, c.Text));
        Assert.Equal(captiveRow.X + captiveRow.Width - 2f, cells[3].X + cells[3].Width, 3);

        // Nothing overlaps or runs off the paper.
        var rows = shell.Rows.ToList();
        foreach (var (a, b) in rows.SelectMany((a, i) => rows.Skip(i + 1).Select(b => (a, b))))
        {
            Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
        }

        Assert.All(shell.Compose().Lines.Where(l => l.Y > 100f && l.Row < 0), l => Assert.True(l.Y + l.Size <= 533f, l.Text));

        // The rivals run past their window: a walk off its last row scrolls it a row, the wheel to its end.
        Assert.True(Terms(shell, OriginalCareerScreen.RivalRowPrefix).Count < CareerReputationPage.RivalRows(state, career.AirframeLabel).Count);
        Assert.Contains(Lines(shell), l => l.StartsWith("1 to 17 of ", StringComparison.Ordinal));
        Hover(shell, rivals[^1].Key);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(1, shell.Lists.Single(l => l.Key == OriginalCareerScreen.RivalListKey).Window.Top);
        var window = shell.Lists.Single(l => l.Key == OriginalCareerScreen.RivalListKey).Window;
        shell.Step(new MenuCommands { Pointer = new MenuPointer(window.X + 10f, window.Y + 10f, false, false, 50) });
        Assert.EndsWith("\taway wk " + (state.Week + 3).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Terms(shell, OriginalCareerScreen.RivalRowPrefix)[^1].Label, StringComparison.Ordinal);

        // BACK and the seat's Back return to the ledger.
        Press(shell, OriginalCareerScreen.PageBackKey);
        Assert.Equal(OriginalScreen.CareerLedger, shell.Screen);
        Press(shell, OriginalCareerScreen.ReputationKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerLedger, shell.Screen);
    }

    [Fact]
    public void TheMap_PicksAPortToQuoteItsTrip_AndTravelSavesTheArrival()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.MapKey);
        Assert.Equal(OriginalScreen.CareerMap, shell.Screen);
        // Each pin is its port's row, standing on the pin; no two hit boxes overlap.
        var ports = shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.PortRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(CareerPorts.All.Select(p => p.Name), ports.Select(r => r.Label));
        foreach (var (row, port) in ports.Zip(CareerPorts.All))
        {
            var (x, y) = CareerMapPage.PinAt(port);
            Assert.True(row.Contains(x, y), port.Name);
            Assert.DoesNotContain(ports, o => o != row && row.X < o.X + o.Width && o.X < row.X + row.Width && row.Y < o.Y + o.Height && o.Y < row.Y + row.Height);
        }

        Assert.False(Row(shell, OriginalCareerScreen.TravelKey).Enabled);
        Assert.Contains(MapLines(shell), l => l == "Pick a port to see the trip");

        // TRAVEL and BACK stand in the Atlantic, east of 75 W and south of 37 N.
        foreach (var key in new[] { OriginalCareerScreen.TravelKey, OriginalCareerScreen.PageBackKey })
        {
            var plaque = Row(shell, key);
            Assert.True(plaque.X > CareerMapPage.Mainland.ToX(-75) && plaque.Y > CareerMapPage.Mainland.ToY(37), key);
            Assert.True(plaque.X + plaque.Width <= CareerMapPage.Mainland.X + CareerMapPage.Mainland.Width, key);
        }

        Press(shell, OriginalCareerScreen.PortRowPrefix + "0");
        Assert.False(Row(shell, OriginalCareerScreen.TravelKey).Enabled);
        Assert.Contains(MapLines(shell), l => l == "Already moored here");

        string hollywood = OriginalCareerScreen.PortRowPrefix + PortIndex("hollywood");
        Press(shell, hollywood);
        var quote = career.Current!.Voyage.TripQuote("hollywood");
        Assert.Equal((6, 1200), (quote.Days, quote.Fuel));
        Assert.True(Row(shell, OriginalCareerScreen.TravelKey).Enabled);
        Assert.Contains(MapLines(shell), l => l == "6 day(s), fuel $1,200");
        Assert.Contains(MapLines(shell), l => l == "Threat floor 2, shipyard yes");

        var zeppelin = MapZeppelin(shell.Compose());
        Assert.Equal((CareerMapPage.PinAt(CareerPorts.All[0]).X, 0.25f), (zeppelin.X, zeppelin.Revs));
        Press(shell, OriginalCareerScreen.TravelKey);

        // The trip is made at once. The map then plays the zeppelin's run from the old port toward the
        // new one, the tag's day counting the trip's days. A Back skips it.
        Assert.Equal(OriginalScreen.CareerMap, shell.Screen);
        Assert.Equal("hollywood", career.Current.Voyage.Moored.Id);
        Assert.Equal(6, career.Current.Day);
        Assert.Contains(MapLines(shell), l => l == "Under way to Hollywood");
        Assert.Contains(MapLines(shell), l => l.StartsWith("Day 0, week 1", StringComparison.Ordinal));
        Assert.Equal(CareerMapPage.PinAt(CareerPorts.All[0]), (MapZeppelin(shell.Compose()).X, MapZeppelin(shell.Compose()).Y));
        Assert.True(shell.Career!.AdvanceVoyage(1.3));
        var (from, to, run) = (CareerMapPage.PinAt(CareerPorts.All[0]), CareerMapPage.PinAt(CareerPorts.Of("hollywood")!), MapZeppelin(shell.Compose()));
        Assert.True(run.X > Math.Min(from.X, to.X) && run.X < Math.Max(from.X, to.X), $"{run.X} between {from.X} and {to.X}");
        Assert.Contains(MapLines(shell), l => l.StartsWith("Day 3, week 1", StringComparison.Ordinal));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerMap, shell.Screen);
        Assert.False(shell.Career.AdvanceVoyage(1.0));
        Assert.Equal(CareerMapPage.PinAt(CareerPorts.Of("hollywood")!).X, MapZeppelin(shell.Compose()).X);
        Assert.Contains(MapLines(shell), l => l == "6 day(s) passed on the way");
        Assert.Contains(MapLines(shell), l => l == "Fuel paid $1,200");
        Assert.Contains(MapLines(shell), l => l == "Moored at Hollywood");
        Assert.Equal(career.Current.Jobs.PendingDefence != null, MapLines(shell).Contains("Raiders are closing in!"));

        // Saved: the store's copy has arrived too.
        bool raided = career.Current.Jobs.PendingDefence != null;
        Assert.True(career.Open(career.Current.Name));
        Assert.Equal(("hollywood", 6, raided), (career.Current!.Voyage.Moored.Id, career.Current.Day, career.Current.Jobs.PendingDefence != null));
    }

    [Fact]
    public void TheMap_GreysTravelUnderAContractOrRaiders_AndNamesWhy()
    {
        var shell = Bridge(out var career);
        career.Accept(career.Current!.Voyage.Board.Offers[0].Id);
        Press(shell, OriginalCareerScreen.MapKey);
        Press(shell, OriginalCareerScreen.PortRowPrefix + PortIndex("sky-haven"));

        Assert.False(Row(shell, OriginalCareerScreen.TravelKey).Enabled);
        Assert.Contains(MapLines(shell), l => l == "Fly the contract or abandon it first");
        Assert.Equal("Fly the contract or abandon it first", career.Travel("sky-haven")!.Value.Refusal);
        Assert.Equal(("kapuai", 0), (career.Current.Voyage.Moored.Id, career.Current.Day));

        career.Abandon();
        career.Current.Jobs.PendingDefence = career.Current.Voyage.Moored;
        Assert.False(Row(shell, OriginalCareerScreen.TravelKey).Enabled);
        Assert.Contains(MapLines(shell), l => l == "Raiders are closing in!");
        Assert.DoesNotContain(MapLines(shell), l => l == "Fly the contract or abandon it first");
    }

    [Fact]
    public void TheMap_DrawsTheGroundTheNationsInsideTheirWindowsAndAPinPerPort()
    {
        var shell = Bridge(out _, nations: true);
        Press(shell, OriginalCareerScreen.MapKey);
        Press(shell, OriginalCareerScreen.PortRowPrefix + PortIndex("manhattan"));
        var board = shell.Compose();

        // Each sheet is its map and the paper round it; the mainland's covers the scrapbook's book.
        Assert.Contains(board.Backdrop, p => p.Art.Name == CareerMapPage.MainlandArt
            && p.Width == CareerMapPage.Mainland.Width + (2f * CareerMapPage.MainlandMargin) && p.X < 18f && p.Y < 31f && p.X + p.Width > 783f && p.Y + p.Height > 557f);
        Assert.Contains(board.Backdrop, p => p.Art.Name == CareerMapPage.HawaiiArt && p.Height == CareerMapPage.Hawaii.Height + (2f * CareerMapPage.HawaiiMargin));
        var rows = board.Fills.Where(f => f.Height == 1f && !f.Border).ToList();
        Assert.True(rows.Count > 1000, $"{rows.Count} nation rows");
        Assert.NotEmpty(board.Strokes);
        Assert.All(rows, f => Assert.True(Inside(CareerMapPage.Mainland, f.X, f.Y) || Inside(CareerMapPage.Hawaii, f.X, f.Y)));
        Assert.All(board.Strokes, s => Assert.True(
            (Inside(CareerMapPage.Mainland, s.X1, s.Y1) && Inside(CareerMapPage.Mainland, s.X2, s.Y2))
            || (Inside(CareerMapPage.Hawaii, s.X1, s.Y1) && Inside(CareerMapPage.Hawaii, s.X2, s.Y2))));

        // Each port's pin stands in its own window; Kapuai's is the only one in the inset.
        foreach (var port in CareerPorts.All)
        {
            var window = CareerMapPage.WindowOf(port);
            Assert.Equal(port.Id == "kapuai", window == CareerMapPage.Hawaii);
            float x = window.ToX(port.Lon), y = window.ToY(port.Lat);
            Assert.Contains(board.Fills, f => !f.Border && f.Height >= 6f && f.X <= x && x <= f.X + f.Width && f.Y <= y && y <= f.Y + f.Height);
        }

        // The focused pin's tag heads with its name, tied to the pin by a string, on the sheet.
        var tag = board.Overlays.SelectMany(o => o.Lines).Single(l => l.Text == "Manhattan");
        Assert.True(tag.Bold);
        Assert.InRange(tag.X, CareerMapPage.Mainland.X, CareerMapPage.Mainland.X + CareerMapPage.Mainland.Width);
        var (px, py) = CareerMapPage.PinAt(CareerPorts.All.Single(p => p.Id == "manhattan"));
        Assert.Contains(board.Strokes, s => s.X1 == px && s.Y1 == py);
    }

    [Fact]
    public void EveryCareerPage_ShowsCashAndDayOnOneTagAtTheTop()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.WaitKey);
        string status = "Day 1, week 1    Cash " + string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", career.Current!.Ledger.Cash);
        foreach (var door in new[]
        {
            null, OriginalCareerScreen.ContractsKey, OriginalCareerScreen.HangarKey, OriginalCareerScreen.CrewKey,
            OriginalCareerScreen.LedgerKey, OriginalCareerScreen.PortKey, OriginalCareerScreen.MapKey,
        })
        {
            if (door != null)
            {
                Press(shell, door);
            }

            var board = shell.Compose();
            var tag = board.Overlays.SelectMany(o => o.Lines).Single(l => l.Text.Contains("Cash", StringComparison.Ordinal));
            Assert.Equal((status, 280f), (tag.Text, tag.X));
            Assert.True(tag.Y < 20f, door);
            Assert.DoesNotContain(board.Lines, l => l.Text.Contains("Cash", StringComparison.Ordinal) || l.Text.StartsWith("Day ", StringComparison.Ordinal));
            if (door != null)
            {
                Press(shell, OriginalCareerScreen.PageBackKey);
            }
        }
    }

    [Fact]
    public void TheMapWindows_MatchTheCommittedGroundsHeader()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_map_ground.json")));
        foreach (var (name, window) in new[] { ("mainland", CareerMapPage.Mainland), ("hawaii", CareerMapPage.Hawaii) })
        {
            var image = doc.RootElement.GetProperty("images").GetProperty(name);
            Assert.Equal(
                (image.GetProperty("west").GetDouble(), image.GetProperty("east").GetDouble(), image.GetProperty("south").GetDouble(), image.GetProperty("north").GetDouble()),
                (window.West, window.East, window.South, window.North));

            // The sheet is the map inset by its margin, at one scale to the page's authored pixels.
            double margin = image.GetProperty("margin").GetDouble();
            double scale = (image.GetProperty("width").GetDouble() - (2 * margin)) / window.Width;
            Assert.Equal(image.GetProperty("height").GetDouble() - (2 * margin), window.Height * scale, 1);
            Assert.Equal(name == "mainland" ? CareerMapPage.MainlandMargin : CareerMapPage.HawaiiMargin, margin / scale, 2);
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", image.GetProperty("file").GetString()!)));
            Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", image.GetProperty("mask").GetString()!)));
        }

        // An edge crossing the mainland's west edge is cut at it; one wholly outside draws nothing.
        var cut = CareerMapPage.Mainland.Clip(-140, 40, -130, 40)!.Value;
        Assert.Equal(CareerMapPage.Mainland.X, cut.X1, 3);
        Assert.Equal(CareerMapPage.Mainland.ToX(-130), cut.X2, 3);
        Assert.Null(CareerMapPage.Mainland.Clip(-150, 40, -140, 40));
    }

    [Fact]
    public void Scuttling_AsksFirstAndDeletesTheGang()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.ScuttleKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.NotNull(career.Current);

        Press(shell, OriginalShell.DialogYesKey);

        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.Empty(career.Careers);
    }

    [Fact]
    public void AGangOnTheRoster_ContinuesOntoTheBridge()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalCareerScreen.BridgeBackKey);
        Press(shell, OriginalShell.CareerKey);

        Press(shell, OriginalCareerScreen.GangRowPrefix + "0");

        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal("Rusty Gulls", career.Current!.Name);
    }

    [Fact]
    public void APendingEvent_StandsAsTheMessageBoxOnTheBridge_OneNumberedButtonAChoice_AndTheAnswerSaves()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        string rival = state.Rivals.All[0].Faction;
        state.Jobs.PendingEvent = new PendingEvent("stowaway", state.Day, Rival: rival);
        Assert.Null(shell.Dialog);

        // The box stands on arriving at the bridge, the skip row names it and no day passes under it.
        Press(shell, OriginalCareerScreen.CrewKey);
        Press(shell, OriginalCareerScreen.PageBackKey);
        var box = shell.Dialog!;
        Assert.Equal(new[] { "1", "2", "3" }, box.Answers.Select(a => a.Label));
        string name = Factions.Shipped.Of(rival)?.Name ?? rival;
        Assert.Contains("ran from " + name, box.Message, StringComparison.Ordinal);
        Assert.Contains("2. Sell the codebook back to " + name, box.Message, StringComparison.Ordinal);
        Assert.Contains("3. Put them ashore at " + state.Voyage.Moored.Name, box.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("{", box.Message, StringComparison.Ordinal);
        Assert.False(career.Wait());

        // The middle button is the second choice: the codebook sold for $600, saved.
        int cash = state.Ledger.Cash;
        Press(shell, OriginalShell.DialogOkKey);
        Assert.Null(shell.Dialog);
        Assert.Null(state.Jobs.PendingEvent);
        Assert.True(career.Open(state.Name));
        Assert.Null(career.Current!.Jobs.PendingEvent);
        Assert.Equal(cash + 600, career.Current.Ledger.Cash);
    }

    [Fact]
    public void TheEventBox_StandsAfterTheSkipThatRaisedIt_AndTheDebtWarningNamesItsSum()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Jobs.PendingEvent = new PendingEvent(CareerEvents.DebtWarning, state.Day);
        state.Jobs.MissedInstalment = 400;
        Assert.Equal("ANSWER THE EVENT", Row(shell, OriginalCareerScreen.SkipKey).Label);
        Assert.False(Row(shell, OriginalCareerScreen.WaitKey).Enabled);

        Press(shell, OriginalCareerScreen.SkipKey);

        var box = shell.Dialog!;
        Assert.Equal(new[] { CSVM.UI.Campaign.CampaignBoards.DialogLeftKey, CSVM.UI.Campaign.CampaignBoards.DialogRightKey }, box.Answers.Select(a => a.LayoutKey));
        Assert.Contains("(" + string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", state.Jobs.ArrearsDue) + ")", box.Message, StringComparison.Ordinal);
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Equal(0, state.Jobs.MissedInstalment);
        Assert.True(career.Open(state.Name));
        Assert.Equal(0, career.Current!.Jobs.MissedInstalment);
    }

    [Fact]
    public void ThePendingEventSortie_FliesFromItsBridgeRow_AndTheCameraPlaneIsNamedInstead()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalCareerScreen.EventSortieKey);
        state.Jobs.PendingEventSortie = EventSortieKind.CameraPlane;
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalCareerScreen.EventSortieKey);
        Assert.Contains("The studio's camera plane flies with the next contract", Lines(shell));

        state.Jobs.PendingEventSortie = EventSortieKind.MerchantDefence;
        state.Jobs.PendingEvent = new PendingEvent("camera-plane", state.Day);
        Assert.False(Row(shell, OriginalCareerScreen.EventSortieKey).Enabled);
        state.Jobs.PendingEvent = null;
        Assert.Equal("FLY THE EVENT: MERCHANT DEFENCE", Row(shell, OriginalCareerScreen.EventSortieKey).Label);

        Press(shell, OriginalCareerScreen.EventSortieKey);

        Assert.Equal((JobType.ClientDefence, EventSortieKind.MerchantDefence), (state.Jobs.ActiveContract?.Job, state.Jobs.ActiveContract?.Event));
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.True(career.Open(state.Name));
        Assert.Equal(EventSortieKind.MerchantDefence, career.Current!.Jobs.ActiveContract?.Event);
    }

    [Fact]
    public void TheCrewPage_SignsTheArticles_AtOnceOnDayZeroThenFromPayday_AndMarksEachMembersMorale()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.Single(c => c.IsPilot);
        var mechanic = state.Hands.Crew.Single(c => c.Role == CrewRole.Mechanic);
        (pilot.Morale, mechanic.Morale) = (25, 8);
        Press(shell, OriginalCareerScreen.CrewKey);
        Assert.Equal(new[] { "WAGES", "SHARES", "MIXED" }, Terms(shell, OriginalCareerScreen.ArticlesRowPrefix).Select(r => r.Label));
        var lines = Lines(shell);
        Assert.Contains("morale 25, low", lines);
        Assert.Contains("morale 8, leaving", lines);
        Assert.Equal(2, lines.Count(l => l.StartsWith("morale ", StringComparison.Ordinal)));

        // Day 0: in force at once, the wages of the crew lines following.
        Press(shell, OriginalCareerScreen.ArticlesRowPrefix + "1");
        Assert.Equal(ArticlesMode.Shares, state.Hands.ArticlesMode);
        Assert.Contains("Shares in force. A choice takes effect now.", Lines(shell));
        Assert.Contains("Pilot, $0 a week; sorties 0, kills 0", Lines(shell));

        // A day on: signed for the next payday, the Shares still in force; both saved.
        Assert.True(career.Wait());
        Press(shell, OriginalCareerScreen.ArticlesRowPrefix + "2");
        Assert.Equal((ArticlesMode.Shares, ArticlesMode.Mixed), (state.Hands.ArticlesMode, state.Hands.ArticlesSigned));
        Assert.Contains($"Shares in force; Mixed from payday, day {state.NextPayday}.", Lines(shell));
        Assert.True(career.Open(state.Name));
        Assert.Equal((ArticlesMode.Shares, ArticlesMode.Mixed), (career.Current!.Hands.ArticlesMode, career.Current.Hands.ArticlesSigned));
    }

    [Fact]
    public void TheBrigRows_RecruitAndReleaseBesideRansom_NamingTheFaction_AndFullQuartersRefuseTheRecruit()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var corp = Factions.Shipped.All.First(f => f.Kind == FactionKind.Corporation);
        state.Spoils.RestoreCaptives(new[] { Captive.Roll(state.Seed, 0, 1, 0, 1, state.Tunes, corp.Id), Captive.Roll(state.Seed, 0, 1, 1, 1, state.Tunes, corp.Id) });
        Press(shell, OriginalCareerScreen.PortKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        var brig = TradeRows(shell).Take(6).Select(r => r.Label.Split('\t')[1]).ToList();
        Assert.StartsWith("RANSOM ", brig[0], StringComparison.Ordinal);
        Assert.Equal(new[] { "RECRUIT the pilot", "RELEASE to " + corp.Name, "RECRUIT the hand", "RELEASE to " + corp.Name }, new[] { brig[1], brig[2], brig[4], brig[5] });
        int crew = state.Hands.Crew.Count;

        Press(shell, OriginalCareerScreen.TradeRowPrefix + "1");
        Assert.Equal(crew + 1, state.Hands.Crew.Count);
        Press(shell, OriginalCareerScreen.TradeRowPrefix + "2");
        Assert.Empty(state.Spoils.Captives);
        Assert.Equal(state.Tunes.CaptiveReleaseStanding, state.Standing.Of(corp.Id));
        Assert.True(career.Open(state.Name));
        Assert.Empty(career.Current!.Spoils.Captives);
        Assert.Equal(crew + 1, career.Current.Hands.Crew.Count);

        // With the quarters full the recruit is greyed and its reason named; ransom and release stay.
        state = career.Current;
        for (int n = 0; !state.Hands.QuartersFull; n++)
        {
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Mechanic, CareerDice.For(state.Seed, "test-crew", n), state.Tunes.StartingSkill, state.Tunes));
        }

        state.Spoils.RestoreCaptives(new[] { Captive.Roll(state.Seed, 0, 2, 0, 1, state.Tunes, corp.Id) });
        Assert.Equal(new[] { true, false, true }, TradeRows(shell).Take(3).Select(r => r.Enabled));
        Assert.Contains(Lines(shell), l => l.Contains("The crew quarters are full", StringComparison.Ordinal));
        Assert.False(career.RecruitCaptive(0));
    }

    [Fact]
    public void AFinishedCareer_RefusesEveryPageAction_SaysSoOnEveryPage_AndTheRosterMarksIt()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Spoils.RestoreCaptives(new[] { Captive.Roll(state.Seed, 0, 1, 0, 1, state.Tunes) });
        state.Finished = true;
        state.Jobs.PendingEvent = new PendingEvent("stowaway", state.Day, Rival: state.Rivals.All[0].Faction);
        career.Save();

        // No box for the event, the skip and WAIT greyed, the career's end on the bridge.
        Press(shell, OriginalCareerScreen.CrewKey);
        Press(shell, OriginalCareerScreen.PageBackKey);
        Assert.Null(shell.Dialog);
        Assert.False(Row(shell, OriginalCareerScreen.SkipKey).Enabled);
        Assert.False(Row(shell, OriginalCareerScreen.WaitKey).Enabled);
        Assert.Contains("The collectors took the zeppelin.", Lines(shell));
        Assert.Contains(Lines(shell), l => l.EndsWith(CareerFeature.Over, StringComparison.Ordinal));

        // Every action goes through the feature, which refuses it.
        Press(shell, OriginalCareerScreen.CrewKey);
        Press(shell, OriginalCareerScreen.ArticlesRowPrefix + "1");
        Assert.Equal(ArticlesMode.Wages, state.Hands.ArticlesMode);
        Assert.Contains(Lines(shell), l => l.EndsWith(CareerFeature.Over, StringComparison.Ordinal));
        Assert.False(career.Wait());
        Assert.False(career.AnswerEvent(0));
        Assert.False(career.RansomCaptive(0));
        Assert.False(career.ReleaseCaptive(0));
        Press(shell, OriginalCareerScreen.PageBackKey);
        Press(shell, OriginalCareerScreen.PortKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Assert.All(TradeRows(shell).Take(3), r => Assert.False(r.Enabled));
        Assert.Single(state.Spoils.Captives);

        // The roster marks the save finished.
        Press(shell, OriginalCareerScreen.PageBackKey);
        Press(shell, OriginalCareerScreen.BridgeBackKey);
        Press(shell, OriginalShell.CareerKey);
        Assert.Equal("Rusty Gulls (finished)", Row(shell, OriginalCareerScreen.GangRowPrefix + "0").Label);
    }

    private static OriginalShell Bridge(
        out CareerFeature career, bool hangar = false, Func<string, (int Width, int Height)?>? measure = null, bool nations = false)
    {
        var shell = Shell(out career, hangar, measure, nations);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, OriginalCareerScreen.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        Press(shell, OriginalCareerScreen.StartKey);
        return shell;
    }

    // The first offer won with two bailed enemies the gang downed over land, applied and saved. Each
    // leaves its airframe in the pool, and the pool fits one page.
    private static (Contract Contract, SortieEnding Ending, SortieOutcome Outcome) Salvaged(CareerFeature career)
    {
        var contract = career.Current!.Voyage.Board.Offers[0];
        career.Accept(contract.Id);
        var guns = new[] { new GunChoice(2, true), new GunChoice(1, false), default, default };
        var result = new SortieResult { PrimaryMet = true };
        for (int i = 0; i < 2; i++)
        {
            result.EnemyDowns.Add(new EnemyDown(5, guns, 1, new System.Collections.Generic.Dictionary<string, int> { ["wep_07"] = 2 }, true, true, true));
        }

        var outcome = career.CompleteSortie(contract, result)!;
        return (contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 60f, result), outcome);
    }

    private static OriginalShell Plain()
    {
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        return new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null);
    }

    private static OriginalShell Shell(
        out CareerFeature career, bool hangar = false, Func<string, (int Width, int Height)?>? measure = null, bool nations = false)
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        career = new CareerFeature(() => store, newSeed: () => 7,
            nations: nations ? () => CareerNations.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_nations.json")) : null,
            weather: () => Weather);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        return new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, measure ?? (_ => null),
            hangar: hangar ? new HangarFeature(CSVM.Mech3.UiStrings.Empty, StockAirframes.Node) : null, career: career);
    }

    private static OriginalRow Row(OriginalShell shell, string key) => shell.Rows.Single(r => r.Key == key);

    private static string Offer(int index) => OriginalCareerScreen.OfferRowPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static System.Collections.Generic.List<OriginalRow> Terms(OriginalShell shell, string prefix) =>
        shell.Rows.Where(r => r.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();

    // An offer row's job and threat, the start of its label.
    private static string Head(Contract offer, int threat) =>
        (CareerBriefing.Title(offer.Job).ToUpperInvariant() + " ") + new string('*', threat) + "  ";

    // The board row of the first offer that seats wingmen: a duel flies the captain alone.
    private static string WingedOffer(CareerFeature career) => OriginalCareerScreen.OfferRowPrefix
        + career.Current!.Voyage.Board.Offers.ToList().FindIndex(o => o.Job != JobType.Duel).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string PortIndex(string id) =>
        CareerPorts.All.ToList().FindIndex(p => p.Id == id).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The page's lines and the tags over it.
    private static System.Collections.Generic.List<string> MapLines(OriginalShell shell)
    {
        var board = shell.Compose();
        return board.Lines.Concat(board.Overlays.SelectMany(o => o.Lines)).Select(l => l.Text).ToList();
    }

    private static System.Collections.Generic.List<string> Lines(OriginalShell shell) => MapLines(shell);

    // The gang's zeppelin on the map.
    private static CSVM.UI.Boards.BoardPicture MapZeppelin(CSVM.UI.Boards.ComposedBoard board) =>
        board.Pictures.Single(p => p.Art.Name == "NW-m1wv_icon");

    // The bridge's PORT, then its page plaque on to the zeppelin page, the port's last.
    private static void Zeppelin(OriginalShell shell)
    {
        Press(shell, OriginalCareerScreen.PortKey);
        for (int i = 0; i < 3; i++)
        {
            Press(shell, OriginalCareerScreen.PortPageKey);
        }

        Assert.Equal("AMMUNITION", Row(shell, OriginalCareerScreen.PortPageKey).Label);
    }

    private static System.Collections.Generic.List<OriginalRow> ModuleRows(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.ModuleRowPrefix, StringComparison.Ordinal)).ToList();

    private static bool Inside(MapWindow w, float x, float y) =>
        x >= w.X - 0.01f && x <= w.X + w.Width + 0.01f && y >= w.Y - 0.01f && y <= w.Y + w.Height + 0.01f;

    private static System.Collections.Generic.List<OriginalRow> TradeRows(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.TradeRowPrefix, StringComparison.Ordinal)).ToList();

    private static string Raise(int member, PilotSkill skill) =>
        OriginalCareerScreen.RaiseRowPrefix + ((member * 4) + (int)skill).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The overlay lines of the tags over the page, the cash tag's left out.
    private static System.Collections.Generic.List<CSVM.UI.Boards.BoardLine> TagLines(OriginalShell shell) =>
        shell.Compose().Overlays.SelectMany(o => o.Lines).Where(l => !l.Text.Contains("Cash", StringComparison.Ordinal)).ToList();

    // A pointer moved onto the row with no press, which focuses it.
    private static void Hover(OriginalShell shell, string key)
    {
        var row = Row(shell, key);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(row.X + 2f, row.Y + (row.Height / 2f), false, false) });
    }

    private static void Press(OriginalShell shell, string key) => PressFor(shell, key);
    // A pointer press and release on the row, answering the exit either frame raised.
    private static MenuExit? PressFor(OriginalShell shell, string key)
    {
        var row = Row(shell, key);
        float x = row.X + 2f;
        float y = row.Y + (row.Height / 2f);
        var down = shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true) }).Exit;
        return shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) }).Exit ?? down;
    }
}
