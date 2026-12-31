using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career core's contract. Draws are pure in the seed, and the weekly bill follows
/// the tunes. A broke payday becomes debt, and damage persists until a paid repair. The shelf and
/// the board roll the same for the same seed, and a career round-trips through its save. Expected
/// figures are computed by hand from <see cref="CareerTunes.Default"/>.</summary>
public class CareerTests
{
    private const ulong Seed = 0xC5_2026;

    [Fact]
    public void Dice_ArePureInSeedStreamAndKeys()
    {
        var a = CareerDice.For(Seed, "board", 3, 1);
        var b = CareerDice.For(Seed, "board", 3, 1);
        var c = CareerDice.For(Seed, "shelf", 3, 1);
        Assert.Equal(a.Next(0), b.Next(0));
        Assert.NotEqual(a.Next(0), c.Next(0));
        Assert.NotEqual(a.Next(0), a.Next(1));
        Assert.All(Enumerable.Range(0, 500), i => Assert.InRange(a.Range(i, 2, 5), 2, 5));
        Assert.All(Enumerable.Range(0, 500), i => Assert.InRange(a.Unit(i), 0.0, 0.9999999));
    }

    [Fact]
    public void NewCareer_StartsWithTheTunedMoneyAndWornPlanes()
    {
        var state = NewCareer();

        Assert.Equal(6000, state.Ledger.Cash);
        Assert.Equal(25000, state.Ledger.Debt);
        Assert.Equal(2, state.Planes.Count);
        // Four presses of nose armour is 20 units; a quarter of it is lost.
        Assert.Equal(5, state.Planes[0].ZoneDamage(ArmourZone.Nose));
        Assert.Equal(15, state.Planes[0].ZoneArmour(ArmourZone.Nose));
        Assert.Equal(5, state.Voyage.Board.Offers.Count);
    }

    [Fact]
    public void Payday_ChargesWagesUpkeepInterestAndInstalment()
    {
        // Flat wage bands pin the crew's wages: the pilot's 500 and the mechanic's 400.
        var tunes = PaidBoard.Tunes with { Crew = PaidBoard.Tunes.Crew with { PilotWages = (500, 500), GroundCrewWages = (400, 400) } };
        var state = CareerState.New("Test Gang", Seed, new[] { Warhawk(), Brigand() }, tunes);
        state.AdvanceDays(6);
        Assert.Equal(6000, state.Ledger.Cash);

        state.AdvanceDays(1);

        // 6000 - 900 wages - 800 upkeep - 132 for the two planes - 98 for the three's food - 1000 instalment. The debt takes 2 % of 25000, less 1000.
        Assert.Equal(900, state.Hands.WageBill);
        Assert.Equal(3070, state.Ledger.Cash);
        Assert.Equal(24500, state.Ledger.Debt);
        Assert.Equal(14, state.NextPayday);
    }

    [Fact]
    public void BrokePayday_TurnsTheShortfallIntoDebt()
    {
        // One plane: the captain, who draws nothing, and a mechanic pinned at 900.
        var tunes = PaidBoard.Tunes with { StartingCash = 1000, StartingDebt = 0, Crew = PaidBoard.Tunes.Crew with { GroundCrewWages = (900, 900) } };
        var state = CareerState.New("Broke", Seed, new[] { Warhawk() }, tunes);

        state.AdvanceDays(7);

        // 900 wages paid, 100 of the 800 upkeep paid, 700 and the plane's 76 owed with 2 % interest on it, then the two's food.
        Assert.Equal(0, state.Ledger.Cash);
        Assert.Equal(792 + state.Market.RationsPrice(2), state.Ledger.Debt);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Arrears && e.Debt == 700);
    }

    [Fact]
    public void Repair_QueuesThePlaneAndBillsEachFixWhenDone()
    {
        var state = NewCareer();
        var plane = state.Planes[0];
        plane.DamagedParts = PlaneInstance.GunPart(0);

        // The yard prices $5 per unit lost plus half of a .50 wing gun's $410.
        Assert.Equal((plane.TotalZoneDamage * 5) + 205, plane.Fixes(state.Tunes).Sum(f => f.Cost));
        int cost = state.Workshop.ShopQuote(0).Cost;

        Assert.True(state.Workshop.Repair(0));
        Assert.False(state.Workshop.Repair(0));

        // Nothing is paid up front; the plane is grounded in the queue until its last fix is done.
        Assert.Equal(6000, state.Ledger.Cash);
        Assert.False(plane.CanFly);
        Assert.Equal(CareerEventKind.ShopDone, state.SkipToNextEvent().Kind);
        Assert.False(plane.NeedsRepair);
        Assert.True(plane.CanFly);
        Assert.Equal(6000 - cost, state.Ledger.Cash);
    }

    [Fact]
    public void AGroundedGang_RepairsOnCredit()
    {
        var state = CareerState.New("Grounded", Seed, new[] { Warhawk() }, PaidBoard.Tunes with { StartingCash = 100, StartingDebt = 0 });
        state.Planes[0].Wreck();
        Assert.False(state.AnyPlaneCanFly);
        int cost = state.Workshop.ShopQuote(0).Cost;

        Assert.True(state.Workshop.Repair(0));
        while (state.Planes[0].InShop)
        {
            state.AdvanceDays(1);
        }

        Assert.False(state.Planes[0].NeedsRepair);
        Assert.Equal(0, state.Ledger.Cash);
        Assert.True(state.Ledger.Debt >= cost - 100);
    }

    [Fact]
    public void AGangThatCanFly_GetsNoCredit()
    {
        var state = CareerState.New("Flying", Seed, new[] { Warhawk(), Brigand() }, PaidBoard.Tunes with { StartingCash = 100 });
        state.Planes[0].Wreck();
        Assert.True(state.AnyPlaneCanFly);

        Assert.False(state.Workshop.Repair(0));
        Assert.Equal(100, state.Ledger.Cash);
    }

    [Fact]
    public void ADamagedGun_DoesNotGroundAPlane()
    {
        var plane = new PlaneInstance(Warhawk()) { DamagedParts = PlaneParts.Gun1 };
        Assert.True(plane.CanFly);
        plane.DamagedParts |= PlaneParts.Engine;
        Assert.False(plane.CanFly);
    }

    [Fact]
    public void Damage_IsClampedToWhatTheZoneHolds()
    {
        var plane = new PlaneInstance(Warhawk());
        plane.Damage(ArmourZone.LeftWing, 1000);
        Assert.Equal(plane.ZoneCapacity(ArmourZone.LeftWing), plane.ZoneDamage(ArmourZone.LeftWing));
        Assert.Equal(0, plane.ZoneDamage(ArmourZone.RightWing));
    }

    [Fact]
    public void Shelf_SellsNoSlugAndSpecialistsFromStock()
    {
        var state = NewCareer();
        var slug = new AmmoLine(2, AmmoKind.Slug);

        // Every gun carries slug without limit, so the port neither stocks nor sells it.
        Assert.Equal(0, state.Voyage.Shelf.PackagesOf(slug));
        Assert.False(state.Market.BuyRounds(slug, 1));
        Assert.Equal(0, state.Hold.RoundsOf(slug));
        Assert.Equal(6000, state.Ledger.Cash);

        var (line, rounds) = state.Voyage.Shelf.SpecialistStock.First();
        int lots = rounds / PortShelf.RoundsPerPackage(line.Calibre);
        Assert.False(state.Market.BuyRounds(line, lots + 1));
        Assert.True(state.Market.BuyRounds(line, lots));
        Assert.Equal(0, state.Voyage.Shelf.PackagesOf(line));
    }

    [Fact]
    public void Shelf_RefusesAPurchaseCashCannotCover()
    {
        var state = CareerState.New("Poor", Seed, new[] { Warhawk() }, PaidBoard.Tunes with { StartingCash = 10 });
        var line = state.Voyage.Shelf.SpecialistStock.First().Key;
        Assert.False(state.Market.BuyRounds(line, 1));
        Assert.Equal(10, state.Ledger.Cash);
        Assert.Equal(0, state.Hold.RoundsOf(line));
    }

    [Fact]
    public void Shelf_RestockIsPureInSeedAndWeek()
    {
        var a = new PortShelf();
        var b = new PortShelf();
        a.Restock(Seed, 3, CareerTunes.Default);
        b.Restock(Seed, 3, CareerTunes.Default);
        Assert.Equal(a.SpecialistStock, b.SpecialistStock);
        Assert.Equal(a.RocketStock, b.RocketStock);
    }

    [Fact]
    public void Board_OffersAreDeterministicWithinTheTunes()
    {
        var a = NewCareer();
        var b = NewCareer();
        a.AdvanceDays(20);
        b.AdvanceDays(20);

        Assert.Equal(a.Voyage.Board.Offers, b.Voyage.Board.Offers);
        Assert.All(a.Voyage.Board.Offers, c =>
        {
            var (min, max) = CareerTunes.Default.Contracts.FeeBand(c.Threat);
            // Over the band by the job's fee factor, rounded to the hundred.
            double factor = CareerTunes.Default.Contracts.FeeFactor(c.Job);
            Assert.InRange(c.Fee, (min * factor) - 100, (max * factor) + 100);
            Assert.InRange(c.Threat, CareerTunes.Default.ThreatFloorOf(CareerRegion.Hawaii), 5);
            Assert.True(c.ExpiresOn >= a.Day);
        });
    }

    [Fact]
    public void Board_ThreatFloorHolds()
    {
        var floors = new System.Collections.Generic.Dictionary<CareerRegion, int> { [CareerRegion.Hawaii] = 4 };
        var state = CareerState.New("Hard", Seed, new[] { Warhawk() }, PaidBoard.Tunes with { ThreatFloors = floors });
        state.AdvanceDays(30);
        Assert.All(state.Voyage.Board.Offers, c => Assert.InRange(c.Threat, 4, 5));
    }

    [Fact]
    public void Accept_TakesOneContractAtATime()
    {
        var state = NewCareer();
        int first = state.Voyage.Board.Offers[0].Id;
        int second = state.Voyage.Board.Offers[1].Id;

        Assert.Equal(first, state.Jobs.Accept(first)?.Id);
        Assert.Null(state.Jobs.Accept(second));
        Assert.DoesNotContain(state.Voyage.Board.Offers, c => c.Id == first);

        state.Jobs.AbandonContract();
        Assert.Equal(second, state.Jobs.Accept(second)?.Id);
    }

    [Fact]
    public void Store_RoundTripsACareerExactly()
    {
        var state = NewCareer();
        state.Hold.AddRounds(new AmmoLine(1, AmmoKind.DumDum), 300);
        state.Planes[1].DamagedParts = PlaneParts.Engine;
        state.Planes[1].Kills = 2;
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        pilot.Traits = PilotTraits.Gunslinger | PilotTraits.Hothead;
        pilot.Experience = 7;
        pilot.Injury = InjuryState.BadlyHurt;
        pilot.InjuryDaysLeft = 12;
        pilot.Kills = 3;
        state.Jobs.Accept(state.Voyage.Board.Offers[2].Id);
        state.AdvanceDays(9);
        string text = CareerStore.Serialize(state);

        var dir = TestData.TempDir();
        new CareerStore(dir).Save(state);
        var loaded = new CareerStore(dir).Load("Test Gang");

        Assert.NotNull(loaded);
        Assert.Equal(text, CareerStore.Serialize(loaded!));
        Assert.Equal(PilotTraits.Gunslinger | PilotTraits.Hothead, loaded!.Hands.Crew.First(c => c.IsPilot).Traits);
        Assert.Equal(new[] { "Test Gang" }, new CareerStore(dir).List());
    }

    [Fact]
    public void Store_FallsBackToTheBackupWhenTheFileIsDamaged()
    {
        var dir = TestData.TempDir();
        var store = new CareerStore(dir);
        var state = NewCareer();
        store.Save(state);
        state.AdvanceDays(3);
        store.Save(state);
        File.WriteAllText(store.PathFor("Test Gang"), "{ not json");

        var loaded = store.Load("Test Gang");

        Assert.NotNull(loaded);
        Assert.Equal(0, loaded!.Day);
    }

    [Fact]
    public void Store_AWriteTheDiskRefusesDoesNotThrow()
    {
        var dir = TestData.TempDir();
        var store = new CareerStore(dir);
        Directory.CreateDirectory(store.PathFor("Test Gang"));

        store.Save(NewCareer());

        Assert.True(Directory.Exists(store.PathFor("Test Gang")));
    }

    [Fact]
    public void Store_RefusesAnotherVersionAndMalformedText()
    {
        // Only the career's own version: each plane build nests a version of its own.
        string text = CareerStore.Serialize(NewCareer());
        int at = text.IndexOf("\"version\": 3", System.StringComparison.Ordinal);
        Assert.NotNull(CareerStore.Deserialize(text));
        Assert.Null(CareerStore.Deserialize(text.Remove(at, 12).Insert(at, "\"version\": 99")));
        Assert.Null(CareerStore.Deserialize("[]"));
        Assert.Null(CareerStore.Deserialize("{\"version\": 1}"));
        Assert.Null(CareerStore.Deserialize("{\"version\": 2}"));
        Assert.Null(CareerStore.Deserialize("{\"version\": 3}"));
    }

    [Fact]
    public void Store_DeleteRemovesTheCareerAndItsBackup()
    {
        var dir = TestData.TempDir();
        var store = new CareerStore(dir);
        var state = NewCareer();
        store.Save(state);
        store.Save(state);

        store.Delete("Test Gang");

        Assert.Empty(Directory.GetFiles(dir));
        Assert.Null(store.Load("Test Gang"));
    }

    private static CareerState NewCareer() =>
        CareerState.New("Test Gang", Seed, new[] { Warhawk(), Brigand() }, PaidBoard.Tunes);

    private static CustomPlaneDef Warhawk()
    {
        var def = new CustomPlaneDef
        {
            Name = "Rusty",
            Airframe = 10,
            Engine = 1,
            ArmourNose = 4,
            ArmourTail = 3,
            ArmourLeftWing = 4,
            ArmourRightWing = 4,
            LeftHardpoints = 2,
            RightHardpoints = 2,
        };
        def.Guns[0] = new GunChoice(2, false);
        def.Guns[1] = new GunChoice(1, false);
        return def;
    }

    private static CustomPlaneDef Brigand()
    {
        var def = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        def.Guns[0] = new GunChoice(3, false);
        return def;
    }
}
