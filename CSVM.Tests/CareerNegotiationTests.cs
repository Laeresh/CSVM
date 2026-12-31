using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>The negotiation: the radio room's points spent on Fee, Salvage and Expenses before
/// accepting. The terms are fixed with the accepted contract and saved. The debrief applies them
/// from the career's own active contract.</summary>
public class CareerNegotiationTests
{
    private const ulong Seed = 0xA2;

    [Fact]
    public void ThePoints_ComeFromTheRadioRoomsLevel()
    {
        var state = Gang();
        var points = new List<int>();
        for (int level = 1; level <= Zeppelin.MaxLevel; level++)
        {
            state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, level);
            points.Add(state.Zeppelin.NegotiationPoints);
        }

        Assert.Equal(new[] { 2, 3, 4 }, points);
    }

    [Fact]
    public void Accept_OnTerms_FixesThemOnTheContract_AndRefusesAnOverspend()
    {
        var state = Gang();
        int id = state.Voyage.Board.Offers[0].Id;
        int offers = state.Voyage.Board.Offers.Count;

        Assert.Null(state.Jobs.Accept(id, new Negotiation(2, 1, 0)));
        Assert.Null(state.Jobs.Accept(id, new Negotiation(3, -1, 0)));
        Assert.Null(state.Jobs.Accept(id, new Negotiation(int.MaxValue, int.MaxValue, 2)));
        Assert.Null(state.Jobs.ActiveContract);
        Assert.Equal(offers, state.Voyage.Board.Offers.Count);

        var terms = new Negotiation(1, 0, 1);
        Assert.Equal(terms, state.Jobs.Accept(id, terms)!.Terms);
        Assert.Equal(terms, state.Jobs.ActiveContract!.Terms);

        // The plain overload spends nothing.
        var other = Gang();
        Assert.Equal(Negotiation.None, other.Jobs.Accept(other.Voyage.Board.Offers[0].Id)!.Terms);
    }

    [Fact]
    public void Fee_AddsATenthOfTheBaseFeePerPoint_AndTheBonusSharesTheBase()
    {
        var state = Gang();
        var offer = state.Voyage.Board.Offers[0];
        state.Jobs.Accept(offer.Id, new Negotiation(2, 0, 0));

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = true, SecondariesMet = 1 });

        Assert.Equal(offer.Fee + (int)Math.Round(offer.Fee * 0.2, MidpointRounding.AwayFromZero), outcome.Fee);
        Assert.Equal((int)Math.Round(offer.Fee * 0.25, MidpointRounding.AwayFromZero), outcome.Bonus);
    }

    [Fact]
    public void Salvage_AddsItsPointsToTheSkulls()
    {
        var plain = Flown(Negotiation.None, Down());
        var bought = Flown(new Negotiation(0, 2, 0), Down());

        Assert.Equal(CareerTunes.Default.SalvagePoints(bought.Threat), plain.State.Spoils.SalvagePoints);
        Assert.Equal(CareerTunes.Default.SalvagePoints(bought.Threat, 2), bought.State.Spoils.SalvagePoints);
    }

    [Fact]
    public void Expenses_CreditsTheEmployersShareOfTheStockFiredAndTheRepairQuote()
    {
        var line = new AmmoLine(2, AmmoKind.ArmourPiercing);
        var state = Gang();
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id, new Negotiation(0, 0, 2));
        int before = state.Workshop.ShopQuote(0).Cost;
        var report = new PlaneReport
        {
            Plane = 0,
            ZoneDamage = new[] { 3, 0, 0, 0 },
            RoundsFired = { [line] = 150, [new AmmoLine(1, AmmoKind.Slug)] = 500 },
            RocketsFired = { ["wep_07"] = 2 },
        };

        // Credited on a failed primary too: the stock was spent all the same.
        state.CompleteSortie(new SortieResult { PrimaryMet = false, Planes = { report } });

        var tunes = CareerTunes.Default;
        double stock = (150.0 * PortShelf.LotPrice(line, tunes) / PortShelf.RoundsPerLot) + (2 * tunes.Market.RocketPrice("wep_07"));
        int repairs = state.Workshop.ShopQuote(0).Cost - before;
        Assert.True(repairs > 0);
        var credit = Assert.Single(state.Ledger.Entries, e => e.Category == LedgerCategory.Expenses);
        Assert.Equal((int)Math.Round((stock + repairs) * 0.5, MidpointRounding.AwayFromZero), credit.Cash);
    }

    [Fact]
    public void Expenses_AreCappedAtAll_AndNoPointsCreditNothing()
    {
        Assert.Equal(1.0, new Negotiation(0, 0, 5).ExpensesShare(CareerTunes.Default));

        var state = Gang();
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        state.CompleteSortie(new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, ZoneDamage = new[] { 3, 0, 0, 0 } } } });

        Assert.DoesNotContain(state.Ledger.Entries, e => e.Category == LedgerCategory.Expenses);
    }

    [Fact]
    public void SortieCosts_KeepTheLatestSorties_WithOrWithoutATerm_AndTheSaveKeepsThem()
    {
        var state = Gang();
        for (int n = 0; n < 6; n++)
        {
            state.Jobs.ActiveContract = state.Voyage.Board.Offers.First(o => o.Job != JobType.AirRace);
            state.CompleteSortie(new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, RocketsFired = { ["wep_07"] = n } } } });
        }

        int rocket = CareerTunes.Default.Market.RocketPrice("wep_07");
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }.Select(n => n * rocket), state.Jobs.SortieCosts);
        Assert.Equal(state.Jobs.SortieCosts, CareerStore.Deserialize(CareerStore.Serialize(state))!.Jobs.SortieCosts);
    }

    [Fact]
    public void TheStore_RoundTripsTheTerms_AndAnOlderSavesContractHasNone()
    {
        var state = Gang();
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 2);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id, new Negotiation(1, 1, 1));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(new Negotiation(1, 1, 1), loaded.Jobs.ActiveContract!.Terms);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // A save written before negotiation: the accepted contract has no terms object.
        string old = Regex.Replace(text, ",\\s*\"terms\"\\s*:\\s*\\{[^}]*\\}", string.Empty);
        Assert.DoesNotContain("\"terms\"", old, StringComparison.Ordinal);
        var older = CareerStore.Deserialize(old)!;
        Assert.Equal(Negotiation.None, older.Jobs.ActiveContract!.Terms);
        Assert.Equal(state.Jobs.ActiveContract!.Id, older.Jobs.ActiveContract.Id);
    }

    [Fact]
    public void AMenuSortie_PaysTheTermsOfTheCareersActiveContract_NotTheFlightsRebuiltOne()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var feature = new CareerFeature(() => store, newSeed: () => 7);
        feature.Start("Rusty Gulls");
        var state = feature.Current!;
        PaidBoard.Convert(state);
        var active = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id, new Negotiation(2, 0, 0))!;
        var spec = SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), CareerSorties.ChapterOf(active),
            CareerSorties.SortieOf(active, 0), new[] { "player_bhawk" });
        var rebuilt = CareerSorties.ContractFor(spec.World)!.Value.Contract;
        Assert.Equal((0, Negotiation.None), (rebuilt.Fee, rebuilt.Terms));

        var outcome = feature.CompleteSortie(active, new SortieResult { PrimaryMet = true })!;

        Assert.Equal(active.Terms.FeeOf(active.Fee, CareerTunes.Default), outcome.Fee);
        Assert.True(outcome.Fee > active.Fee);
    }

    private static CareerState Gang()
    {
        var starters = new[] { 0, 1 }.Select(i =>
            new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Negotiating Gang", Seed, starters, PaidBoard.Tunes with { Market = PaidBoard.Tunes.Market with { SalvageRuinChance = 0 } });
    }

    private static EnemyDown Down() =>
        new(5, new[] { new GunChoice(2, true), default, default, default }, 1, new Dictionary<string, int>(), OverLand: true, Bailed: true, ByGang: true);

    // A gang that won its first offer on these terms with these downs, and the offer's skulls.
    private static (CareerState State, int Threat) Flown(Negotiation terms, params EnemyDown[] downs)
    {
        var state = Gang();
        var offer = state.Voyage.Board.Offers[0];
        state.Jobs.Accept(offer.Id, terms);
        state.CompleteSortie(new SortieResult { PrimaryMet = true, EnemyDowns = downs.ToList() });
        return (state, offer.Threat);
    }
}
