using System.IO;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's menu feature over a scratch store. A name must be new, non-empty and
/// short. Starting saves at once, and every action that changes the career saves it again. Deleting
/// the open career closes it.</summary>
public class CareerFeatureTests
{
    [Fact]
    public void Start_SavesANewCareerAndOpensIt()
    {
        var (feature, store) = Feature();

        Assert.True(feature.Start("  Rusty Gulls "));

        Assert.Equal("Rusty Gulls", feature.Current!.Name);
        Assert.Equal(new[] { "Rusty Gulls" }, feature.Careers);
        Assert.Equal(7UL, store.Load("Rusty Gulls")!.Seed);
        Assert.Equal(2, feature.Current.Planes.Count);
        // Without stock loadouts a starter is named for its place and keeps no guns.
        Assert.Equal("Plane 1", feature.Current.Planes[0].Build.Name);
    }

    [Theory]
    [InlineData("", "Name the gang first")]
    [InlineData("   ", "Name the gang first")]
    [InlineData("A name far longer than any gang needs", "That name is too long")]
    [InlineData("rusty gulls", "A gang of that name already flies")]
    public void NameRefusal_GuardsTheSaveFile(string name, string refusal)
    {
        var (feature, _) = Feature();
        feature.Start("Rusty Gulls");

        Assert.Equal(refusal, feature.NameRefusal(name));
        Assert.False(feature.Start(name));
        Assert.Single(feature.Careers);
    }

    [Fact]
    public void AnUnreadableSave_KeepsItsName_AndIsNotOverwritten()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        string newer = File.ReadAllText(store.PathFor("Rusty Gulls")).Replace($"\"version\": {CareerStore.Version}", "\"version\": 99");
        File.WriteAllText(store.PathFor("Rusty Gulls"), newer);
        feature.Close();

        Assert.Empty(feature.Careers);
        Assert.False(feature.Start("rusty gulls"));
        Assert.Equal(newer, File.ReadAllText(store.PathFor("Rusty Gulls")));
    }

    [Fact]
    public void ASaveWithAZoneMissing_LeavesTheOtherCareersListed()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        feature.Start("Night Owls");
        var save = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(store.PathFor("Night Owls")))!;
        save["planes"]![0]!["zoneDamage"]!.AsArray().RemoveAt(3);
        File.WriteAllText(store.PathFor("Night Owls"), save.ToJsonString());
        feature.Close();

        Assert.Equal(new[] { "Rusty Gulls" }, feature.Careers);
    }

    [Fact]
    public void Actions_SaveTheCareer()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        int offer = feature.Current!.Voyage.Board.Offers[0].Id;

        feature.Wait();
        Assert.True(feature.Accept(offer));

        var saved = store.Load("Rusty Gulls")!;
        Assert.Equal(1, saved.Day);
        Assert.Equal(offer, saved.Jobs.ActiveContract!.Id);

        feature.Abandon();
        Assert.Null(store.Load("Rusty Gulls")!.Jobs.ActiveContract);
    }

    [Fact]
    public void Wait_IsRefusedWhileRaidersCloseIn()
    {
        var (feature, _) = Feature();
        feature.Start("Rusty Gulls");
        feature.Current!.Jobs.PendingDefence = feature.Current.Voyage.Moored;

        Assert.False(feature.Wait());
        Assert.Equal(0, feature.Current.Day);

        feature.Current.Jobs.PendingDefence = null;
        Assert.True(feature.Wait());
        Assert.Equal(1, feature.Current.Day);
    }

    [Fact]
    public void ASortieResult_IsAppliedOnceAndSaved()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        PaidBoard.Convert(feature.Current!);
        var contract = feature.Current!.Voyage.Board.Offers[0];
        feature.Accept(contract.Id);
        int day = feature.Current.Day;
        var result = new SortieResult
        {
            PrimaryMet = true,
            Planes = { new PlaneReport { Plane = 0, ZoneDamage = new[] { 3, 0, 0, 0 }, Kills = 2 } },
        };

        var outcome = feature.CompleteSortie(contract, result);

        Assert.NotNull(outcome);
        Assert.Equal(contract.Fee, outcome.Fee);
        var saved = store.Load("Rusty Gulls")!;
        Assert.Null(saved.Jobs.ActiveContract);
        Assert.True(saved.Day > day);
        Assert.Equal(2, saved.Planes[0].Kills);
        Assert.Contains(saved.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee && e.Cash == contract.Fee);

        // A second delivery of the same ending, or a contract the career never took, changes nothing.
        int afterCash = feature.Current.Ledger.Cash;
        Assert.Null(feature.CompleteSortie(contract, result));
        Assert.Null(feature.CompleteSortie(contract with { Id = 99 }, result));
        Assert.Equal(afterCash, store.Load("Rusty Gulls")!.Ledger.Cash);
        Assert.Equal(2, store.Load("Rusty Gulls")!.Planes[0].Kills);
    }

    [Fact]
    public void Repair_SavesAndRefusesAPlaneNotThere()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");

        Assert.False(feature.Repair(5));
        Assert.True(feature.Repair(0));
        Assert.True(store.Load("Rusty Gulls")!.Workshop.QueuedForRepair(0));
    }

    [Fact]
    public void BuyingRounds_FillsTheHoldAndCharges()
    {
        var (feature, _) = Feature();
        feature.Start("Rusty Gulls");
        var line = feature.Current!.Voyage.Shelf.SpecialistStock.First().Key;

        Assert.True(feature.BuyRounds(line, 1));
        Assert.Equal(PortShelf.RoundsPerPackage(line.Calibre), feature.Current.Hold.RoundsOf(line));
        Assert.Equal(CareerTunes.Default.StartingCash - PortShelf.PackagePrice(line, CareerTunes.Default), feature.Current.Ledger.Cash);
    }

    [Fact]
    public void BuyingAndSelling_SaveTheGangAndTheHold()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        int airframe = feature.Current!.Voyage.Shelf.Airframes.Select(p => p.Key).MinBy(a => Flight.Hangar.HangarEconomy.Airframes[a].Cost);
        feature.Current.Ledger.Earn(0, LedgerCategory.Sale, feature.Current.Market.PlaneBuyPrice(airframe));

        Assert.True(feature.BuyAirframe(airframe));
        var saved = store.Load("Rusty Gulls")!;
        Assert.Equal(3, saved.Planes.Count);
        Assert.True(saved.Planes[2].CanFly);

        // A starter sells whole: nothing reaches the hold.
        Assert.True(feature.SellPlane(1));
        saved = store.Load("Rusty Gulls")!;
        Assert.Equal(2, saved.Planes.Count);
        Assert.Empty(saved.Hold.Engines);
        Assert.Empty(saved.Hold.Guns);
    }

    [Fact]
    public void HireAndFire_SaveTheCrew()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        var candidate = feature.Current!.Voyage.Recruits.Candidates[0];

        Assert.True(feature.Hire(candidate));
        Assert.False(feature.Hire(candidate));
        var saved = store.Load("Rusty Gulls")!;
        Assert.Contains(saved.Hands.Crew, c => c.Id == candidate.Id && c.Name == candidate.Name);
        Assert.Equal(feature.Current.Voyage.Recruits.Candidates.Count, saved.Voyage.Recruits.Candidates.Count);

        Assert.False(feature.Fire(feature.Current.Hands.Captain.Id));
        Assert.True(feature.Fire(candidate.Id));
        Assert.DoesNotContain(store.Load("Rusty Gulls")!.Hands.Crew, c => c.Id == candidate.Id);
    }

    [Fact]
    public void RaiseSkill_SavesTheSpentPoint()
    {
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        var pilot = feature.Current!.Hands.Crew.First(c => c.IsPilot);
        int rating = pilot[PilotSkill.NaturalTouch];
        pilot.StatPoints = 1;

        Assert.True(feature.RaiseSkill(pilot.Id, PilotSkill.NaturalTouch));
        Assert.False(feature.RaiseSkill(pilot.Id, PilotSkill.NaturalTouch));
        var saved = store.Load("Rusty Gulls")!.Hands.Crew.First(c => c.Id == pilot.Id);
        Assert.Equal(rating + 1, saved[PilotSkill.NaturalTouch]);
        Assert.Equal(0, saved.StatPoints);
    }

    [Fact]
    public void Open_AndDelete_FollowTheStore()
    {
        var (feature, _) = Feature();
        feature.Start("Rusty Gulls");
        feature.Close();
        Assert.Null(feature.Current);

        Assert.True(feature.Open("Rusty Gulls"));
        Assert.False(feature.Open("Nobody"));
        Assert.Null(feature.Current);

        feature.Open("Rusty Gulls");
        feature.Delete("Rusty Gulls");
        Assert.Null(feature.Current);
        Assert.Empty(feature.Careers);
    }

    [Fact]
    public void Careers_AreReadOnce_UntilASaveADeleteOrAClose()
    {
        // The roster asks for the names several times a frame, and listing them reads every save (F61).
        var (feature, store) = Feature();
        feature.Start("Rusty Gulls");
        var names = feature.Careers;
        Assert.True(new CareerFeature(() => store, newSeed: () => 8).Start("Black Kestrels"));
        Assert.Same(names, feature.Careers);

        feature.Close();
        Assert.Equal(new[] { "Black Kestrels", "Rusty Gulls" }, feature.Careers);
        feature.Delete("Black Kestrels");
        Assert.Equal(new[] { "Rusty Gulls" }, feature.Careers);
        Assert.True(feature.Start("Gulf Raiders"));
        Assert.Equal(new[] { "Gulf Raiders", "Rusty Gulls" }, feature.Careers);
    }

    [Fact]
    public void WithNoCareerOpen_ActionsDoNothing()
    {
        var (feature, _) = Feature();
        feature.Wait();
        Assert.False(feature.Accept(1));
        Assert.False(feature.Repair(0));
        Assert.Null(feature.Current);
    }

    private static (CareerFeature Feature, CareerStore Store) Feature()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        return (new CareerFeature(() => store, newSeed: () => 7), store);
    }
}
