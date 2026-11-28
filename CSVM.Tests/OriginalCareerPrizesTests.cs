using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>A sortie's capture on the career's pages: the debrief names the crates, the planes found,
/// the zeppelin and the captives. The port's SELL page settles each prize both ways and ransoms the
/// brig. It sells the hold's crates at the moored port's price. ACCEPT is free once nothing waits.</summary>
public class OriginalCareerPrizesTests
{
    private static readonly AceNames Names =
        AceNames.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));

    [Fact]
    public void TheDebrief_NamesTheCratesThePlanesTheZeppelinAndTheCaptives()
    {
        var shell = Captured(out var career, out var outcome, sellPage: false);
        var state = career.Current!;
        var lines = shell.Compose().Lines.Select(l => l.Text).ToList();

        int room = state.Zeppelin.CargoHoldCap - 2;
        Assert.Contains("Stowed in the hold: 2 x Valuables", lines);
        Assert.Contains($"Stowed in the hold: {room} x Fuel", lines);
        Assert.Contains("Hold full, sold: 2 x Fuel", lines);
        Assert.Contains("    at once for " + Money(2 * Cargo.AtOncePrice(GoodsKind.Fuel, state.Tunes)), lines);

        var found = outcome.Prizes!.Found;
        Assert.Equal(2, found.Count);
        Assert.Contains("Found " + found[0].Build.Name + ", now on the deck", lines);
        Assert.Contains("Found " + found[1].Build.Name + ", the deck full", lines);
        Assert.Contains("    sell or keep it at PORT, SELL", lines);
        Assert.Contains("Captured zeppelin multiplayer1zep", lines);
        Assert.Contains("    sell or ransom it at PORT, SELL", lines);

        var captives = outcome.Captives!;
        Assert.Equal(state.Zeppelin.BrigCap, captives.Held.Count);
        Assert.NotEqual(Captive.Unnamed, captives.Held[0].Name(Names));
        Assert.Contains("Brig: " + captives.Held[0].Name(Names) + ", pilot", lines);
        Assert.Contains("Brig: " + captives.Held[1].Name(Names) + ", crew", lines);
        Assert.Contains("1 released, the brig full", lines);
    }

    [Fact]
    public void SellIt_SellsTheFoundPlane_AndSellSellsTheZeppelin()
    {
        var shell = Captured(out var career, out _);
        var state = career.Current!;
        var plane = state.Spoils.FoundPlanes.Single();
        int cash = state.Ledger.Cash;
        int price = state.Spoils.FoundPlaneSalePrice(0);
        Assert.EndsWith(Money(price), Trade(shell, ": SELL IT").Label, StringComparison.Ordinal);

        Press(shell, Trade(shell, ": SELL IT").Key);
        Assert.Empty(state.Spoils.FoundPlanes);
        Assert.DoesNotContain(plane, state.Planes);
        Assert.Equal(cash + price, state.Ledger.Cash);

        int zeppelin = state.Spoils.ZeppelinPrizes.Single().Price;
        Press(shell, Trade(shell, "Zeppelin: SELL").Key);
        Assert.Empty(state.Spoils.ZeppelinPrizes);
        Assert.Equal(cash + price + zeppelin, state.Ledger.Cash);

        // Saved as each was settled.
        Assert.True(career.Open(state.Name));
        Assert.False(career.Current!.Spoils.PrizePending);
    }

    [Fact]
    public void KeepIt_OnAFullDeck_AsksWhichPlaneToSell_AndRansomFreesAccept()
    {
        var shell = Captured(out var career, out _);
        var state = career.Current!;
        var found = state.Spoils.FoundPlanes.Single();
        Assert.True(state.HangarFull);

        // KEEP IT asks: each gang plane to sell with its price, then CANCEL, which changes nothing.
        Press(shell, Trade(shell, ": KEEP IT").Key);
        var asks = TradeRows(shell);
        Assert.Equal(state.Planes.Count + 1, asks.Count);
        Assert.Equal("\tSELL " + state.Planes[0].Build.Name + "\t" + Money(state.Market.PlaneSalePrice(0)), asks[0].Label);
        Press(shell, Trade(shell, "CANCEL").Key);
        Assert.Contains(TradeRows(shell), r => r.Label.Contains(": KEEP IT", StringComparison.Ordinal));
        Assert.Same(found, state.Spoils.FoundPlanes.Single());

        var sold = state.Planes[0];
        int cash = state.Ledger.Cash;
        int price = state.Market.PlaneSalePrice(0);
        Press(shell, Trade(shell, ": KEEP IT").Key);
        Press(shell, Trade(shell, "SELL " + sold.Build.Name).Key);
        Assert.Empty(state.Spoils.FoundPlanes);
        Assert.Contains(found, state.Planes);
        Assert.DoesNotContain(sold, state.Planes);
        Assert.Equal(cash + price, state.Ledger.Cash);

        // The zeppelin still waits: ACCEPT greys and says where it is settled.
        Press(shell, OriginalCareerScreen.PageBackKey);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, OriginalCareerScreen.OfferRowPrefix + "0");
        Assert.False(Row(shell, OriginalCareerScreen.AcceptKey).Enabled);
        Assert.Contains("A captured prize waits: settle it at PORT, SELL.", Lines(shell));

        int ransom = state.Spoils.ZeppelinPrizes.Single().Ransom(state.Tunes);
        cash = state.Ledger.Cash;
        Press(shell, OriginalCareerScreen.PageBackKey);
        SellPage(shell);
        Press(shell, Trade(shell, "Zeppelin: RANSOM").Key);
        Assert.Equal(cash + ransom, state.Ledger.Cash);
        Assert.Equal(LedgerCategory.Ransom, state.Ledger.Entries[^1].Category);

        Press(shell, OriginalCareerScreen.PageBackKey);
        Press(shell, OriginalCareerScreen.ContractsKey);
        Press(shell, OriginalCareerScreen.OfferRowPrefix + "0");
        Assert.True(Row(shell, OriginalCareerScreen.AcceptKey).Enabled);
        Press(shell, OriginalCareerScreen.AcceptKey);
        Assert.NotNull(state.Jobs.ActiveContract);
    }

    [Fact]
    public void TheHoldsCrates_SellAtTheMooredPortsPrice_OneOrAll()
    {
        var shell = Captured(out var career, out _);
        var state = career.Current!;
        Assert.True(state.Voyage.MoorAt("catalina"));
        int dear = state.Market.CargoPrice(GoodsKind.Valuables);
        Assert.True(state.Voyage.MoorAt("sky-haven"));
        Assert.True(dear > state.Market.CargoPrice(GoodsKind.Valuables), "Catalina pays more for valuables than Sky Haven");
        Assert.True(state.Voyage.MoorAt("catalina"));

        var one = Trade(shell, "Valuables crate");
        Assert.Equal("2\tValuables crate\t" + Money(dear), one.Label);
        Assert.Contains("Cargo hold: " + state.Zeppelin.CargoHoldCap.ToString(CultureInfo.InvariantCulture) + " of "
            + state.Zeppelin.CargoHoldCap.ToString(CultureInfo.InvariantCulture) + " crates", Lines(shell));

        int cash = state.Ledger.Cash;
        Press(shell, one.Key);
        Assert.Equal(1, state.Spoils.Crates[GoodsKind.Valuables]);
        Assert.Equal(cash + dear, state.Ledger.Cash);

        int fuel = state.Spoils.Crates[GoodsKind.Fuel];
        int fuelPrice = state.Market.CargoPrice(GoodsKind.Fuel);
        Assert.EndsWith(Money(fuel * fuelPrice), Trade(shell, "Fuel, ALL").Label, StringComparison.Ordinal);
        Press(shell, Trade(shell, "Fuel, ALL").Key);
        Assert.False(state.Spoils.Crates.ContainsKey(GoodsKind.Fuel) && state.Spoils.Crates[GoodsKind.Fuel] > 0);
        Assert.Equal(cash + dear + (fuel * fuelPrice), state.Ledger.Cash);
    }

    [Fact]
    public void TheBrig_RansomsEachCaptiveForItsPrice()
    {
        var shell = Captured(out var career, out _);
        var state = career.Current!;
        var captive = state.Spoils.Captives[0];
        string name = captive.Name(Names);
        Assert.Contains("Brig: 2 of 2 captives", Lines(shell));
        var row = Trade(shell, "RANSOM " + name);
        Assert.EndsWith(Money(captive.Ransom), row.Label, StringComparison.Ordinal);

        int cash = state.Ledger.Cash;
        Press(shell, row.Key);
        Assert.DoesNotContain(captive, state.Spoils.Captives);
        Assert.Equal(cash + captive.Ransom, state.Ledger.Cash);
        Assert.Contains("Brig: 1 of 2 captives", Lines(shell));
    }

    // A gang that took PrizeHaul's capture on its first offer, on the debrief or the port's SELL page.
    private static OriginalShell Captured(out CareerFeature career, out SortieOutcome outcome, bool sellPage = true)
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        career = new CareerFeature(() => store, newSeed: () => 7, names: () => Names);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        var shell = new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null, career: career);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, OriginalCareerScreen.NameKey);
        shell.Step(new MenuCommands { Typed = "Prize Gang" });
        Press(shell, OriginalCareerScreen.StartKey);

        var state = career.Current!;
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        var result = OriginalCareerScreen.PrizeHaul(state);
        outcome = career.CompleteSortie(contract, result)!;
        var ending = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 60f, result);
        Assert.True(shell.Career!.ShowDebrief(new CareerDebriefReturn(contract, ending, outcome)));
        if (sellPage)
        {
            Press(shell, nameof(UI.Boards.BoardButton.Continue));
            SellPage(shell);
        }

        return shell;
    }

    // The bridge's PORT, then the page plaque twice: ammunition, market, sale.
    private static void SellPage(OriginalShell shell)
    {
        Press(shell, OriginalCareerScreen.PortKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Press(shell, OriginalCareerScreen.PortPageKey);
        Assert.Contains(shell.Compose().Lines, l => l.Text == "PRIZES");
    }

    private static string Money(int amount) => string.Format(CultureInfo.InvariantCulture, "${0:N0}", amount);

    private static List<OriginalRow> TradeRows(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(OriginalCareerScreen.TradeRowPrefix, StringComparison.Ordinal)).ToList();

    private static OriginalRow Trade(OriginalShell shell, string text) =>
        TradeRows(shell).Single(r => r.Label.Contains(text, StringComparison.Ordinal));

    private static OriginalRow Row(OriginalShell shell, string key) => shell.Rows.Single(r => r.Key == key);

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
