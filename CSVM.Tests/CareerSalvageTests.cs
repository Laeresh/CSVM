using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The salvage pool and its picks (C23). Only a won sortie's gang kills over land leave a
/// wreck. Each part or munition may be ruined, and about one wreck in 20 leaves its airframe. Skulls set the picks; a
/// pick goes to the hold or sells at 40 %, and the last one hands the rest to the employer. The save
/// keeps an unpicked pool.</summary>
public class CareerSalvageTests
{
    private const ulong Seed = 0xC23;

    private static readonly Dictionary<string, int> FourRockets = new() { ["wep_07"] = 4 };

    [Fact]
    public void AWonSortie_PoolsAGangKillOverLandPartByPart()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));

        Assert.Equal(6, state.Spoils.Salvage.Count);
        Assert.Equal(2, state.Spoils.Salvage.Count(s => s.Kind == SalvageKind.Gun));
        Assert.Contains(state.Spoils.Salvage, s => s.Kind == SalvageKind.Gun && s.Gun == new GunChoice(2, true) && s.Count == 2);
        Assert.Contains(state.Spoils.Salvage, s => s.Kind == SalvageKind.Engine && s.Engine == 1 && s.Airframe == 5);
        Assert.Contains(state.Spoils.Salvage, s => s.Kind == SalvageKind.Rockets && s.Rocket == "wep_07" && s.Count == 4);
        Assert.Contains(state.Spoils.Salvage, s => s.Kind == SalvageKind.Airframe && s.Airframe == 5);
        var rounds = Assert.Single(state.Spoils.Salvage, s => s.Kind == SalvageKind.Rounds);
        Assert.Equal(2, rounds.Line.Calibre);
        Assert.NotEqual(AmmoKind.Slug, rounds.Ammo);
        Assert.Equal(state.Spoils.Salvage.OrderByDescending(state.Spoils.SalvageSalePrice), state.Spoils.Salvage);
        Assert.True(state.Spoils.SalvagePicks > 0);

        // A bail no longer leaves the airframe: only its own chance does.
        Assert.DoesNotContain(Flown(Tunes(0, airframe: 0), true, Down(bailed: true)).Spoils.Salvage, s => s.Kind == SalvageKind.Airframe);
    }

    [Fact]
    public void OverManySorties_AboutOneKillOverLandIn20LeavesAnAirframe_AndMunitionsAreMostOfThePool()
    {
        var pool = new List<SalvageItem>();
        const int Sorties = 100, Downs = 20;
        for (ulong seed = 1; seed <= Sorties; seed++)
        {
            pool.AddRange(Flown(CareerTunes.Default, true, seed, Enumerable.Repeat(Down(bailed: true), Downs).ToArray()).Spoils.Salvage);
        }

        double airframes = (double)pool.Count(s => s.Kind == SalvageKind.Airframe) / (Sorties * Downs);
        int munitions = pool.Count(s => s.Kind is SalvageKind.Rockets or SalvageKind.Rounds);
        int parts = pool.Count(s => s.Kind is SalvageKind.Gun or SalvageKind.Engine);

        Assert.InRange(airframes, 0.035, 0.065);
        Assert.True(munitions > pool.Count / 2, $"munitions {munitions} of {pool.Count}");
        Assert.True(parts > 0 && parts < munitions, $"parts {parts}, munitions {munitions}");
    }

    [Fact]
    public void AFailedSortie_ADownAtSea_OrSomeoneElsesKill_LeavesNothing()
    {
        foreach (var state in new[]
        {
            Flown(Tunes(0), false, Down(bailed: true)),
            Flown(Tunes(0), true, Down(bailed: true) with { OverLand = false }),
            Flown(Tunes(0), true, Down(bailed: true) with { ByGang = false }),
        })
        {
            Assert.Empty(state.Spoils.Salvage);
            Assert.Equal(0, state.Spoils.SalvagePicks);
        }
    }

    [Fact]
    public void ARocketTheShelfDoesNotStock_IsNoLoot()
    {
        var down = Down(bailed: false) with { Rockets = new Dictionary<string, int> { ["wep_04"] = 6, ["wep_07"] = 4 } };

        var rockets = Flown(Tunes(0), true, down).Spoils.Salvage.Where(s => s.Kind == SalvageKind.Rockets).ToList();

        Assert.False(CareerTunes.Default.Market.RocketPrices.ContainsKey("wep_04"));
        Assert.Equal("wep_07", Assert.Single(rockets).Rocket);
    }

    [Fact]
    public void RuinOdds_AtOneLeaveOnlyTheAirframes()
    {
        var state = Flown(Tunes(1), true, Down(bailed: true), Down(bailed: false));

        Assert.All(state.Spoils.Salvage, s => Assert.Equal(SalvageKind.Airframe, s.Kind));
        Assert.Equal(2, state.Spoils.Salvage.Count);
        Assert.Empty(Flown(Tunes(1, airframe: 0), true, Down(bailed: true)).Spoils.Salvage);
    }

    [Fact]
    public void TheRuinRoll_IsPureInTheSeedTheDayAndTheDown()
    {
        var tunes = Tunes(0.5, airframe: 0.5);
        var downs = Enumerable.Repeat(Down(bailed: false), 6).ToArray();
        var first = Flown(tunes, true, downs).Spoils.Salvage;

        Assert.Equal(first, Flown(tunes, true, downs).Spoils.Salvage);
        Assert.InRange(first.Count, 1, (6 * 6) - 1);
    }

    [Fact]
    public void Picks_AreOnePlusOnePerTwoSkulls()
    {
        Assert.Equal(new[] { 1, 2, 2, 3, 3 }, Enumerable.Range(1, 5).Select(CareerTunes.Default.Market.SalvagePicks));
    }

    [Fact]
    public void APick_TakesIntoTheHoldOrSellsAtOnce_AndTheLastEndsTheSalvage()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        Pick(state, 3);
        int cash = state.Ledger.Cash;

        // Sell the engine at the sell rate; take the twin gun as two barrels.
        var engine = state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Engine);
        Assert.True(state.Spoils.PickSalvage(Index(state, engine), sell: true));
        Assert.Equal(cash + state.Market.SellPrice(EngineStock.Of(5, 1).CataloguePrice), state.Ledger.Cash);
        Assert.Empty(state.Hold.Engines);
        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Gun.Twin)), sell: false));
        Assert.Equal(2, state.Hold.GunsOf(new GunStock(2)));

        // The airframe joins the gang bare, in the enemy's paint; the last pick hands the rest over.
        int planes = state.Planes.Count;
        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Airframe)), sell: false, "Devastator"));
        var plane = state.Planes[planes];
        Assert.Equal("Devastator 1", plane.Build.Name);
        Assert.Equal(CustomPlaneDef.EngineNone, plane.Build.Engine);
        Assert.All(plane.Build.Guns, g => Assert.True(g.IsEmpty));
        Assert.Equal(0, plane.TotalZoneDamage);
        Assert.True(plane.ShippedSkins);
        Assert.Empty(state.Spoils.Salvage);
        Assert.Equal(0, state.Spoils.SalvagePicks);
        Assert.False(state.Spoils.PickSalvage(0, sell: true));
    }

    [Fact]
    public void TakenRounds_JoinTheHoldAsOnePackage()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        var rounds = state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Rounds);

        Assert.True(state.Spoils.PickSalvage(Index(state, rounds), sell: false));

        Assert.Equal(PortShelf.RoundsPerPackage(2), state.Hold.RoundsOf(rounds.Line));
    }

    [Fact]
    public void ASalvagedPlane_FliesShippedSkinsOverStockPaint()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        var plane = TakeAirframe(state);

        // Stock paint underneath for the Paint tab; every wingman seat flies the shipped skins.
        Assert.Equal(CustomPlaneDef.StockPattern, plane.Build.PaintPattern);
        Assert.True(CareerSorties.SeatOf(plane, state.Planes.Count - 1, null).ShippedSkins);
        Assert.False(CareerSorties.SeatOf(state.Planes[0], 0, null).ShippedSkins);

        // The captain's seat flies a copy in a pattern its airframe ships no skins for, decals kept.
        var flown = plane.FlownBuild();
        Assert.NotSame(plane.Build, flown);
        Assert.Equal(CustomPlaneDef.StockPattern, plane.Build.PaintPattern);
        Assert.False(HangarPaintTables.Default.Available(flown.PaintPattern, flown.Airframe));
        Assert.Equal(CustomPlaneDef.KeepDecal, flown.NoseDecal);
        Assert.Same(state.Planes[0].Build, state.Planes[0].FlownBuild());
    }

    [Fact]
    public void ASalvagedPlane_ReloadsInItsShippedSkins()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        TakeAirframe(state);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(new[] { false, false, true }, loaded.Planes.Select(p => p.ShippedSkins));
        Assert.Equal(CustomPlaneDef.StockPattern, loaded.Planes[2].Build.PaintPattern);
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(1, text.Split("\"shippedSkins\"").Length - 1);
    }

    [Fact]
    public void TheGangPaint_EndsEveryPlanesShippedSkins()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        var plane = TakeAirframe(state);

        Assert.True(state.Workshop.PaintGang(0));

        Assert.False(plane.ShippedSkins);
        Assert.All(state.Planes, p => Assert.False(p.ShippedSkins));
    }

    [Fact]
    public void TheStore_RoundTripsAnUnpickedPool_AndASaveWithoutOneHasNone()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        Pick(state, 2);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(state.Spoils.Salvage, loaded.Spoils.Salvage);
        Assert.Equal(2, loaded.Spoils.SalvagePicks);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        state.Spoils.EndSalvage();
        Assert.DoesNotContain("\"salvage\"", CareerStore.Serialize(state), System.StringComparison.Ordinal);
        Assert.Empty(CareerStore.Deserialize(CareerStore.Serialize(state))!.Spoils.Salvage);
    }

    private static CareerTunes Tunes(double ruin, double airframe = 1) =>
        new() { Market = new() { SalvageRuinChance = ruin, SalvageMunitionsRuinChance = ruin, SalvageAirframeChance = airframe } };

    private static EnemyDown Down(bool bailed) =>
        new(5, new[] { new GunChoice(2, true), new GunChoice(1, false), default, default }, 1, FourRockets, OverLand: true, Bailed: bailed, ByGang: true);

    // A two-plane gang in stock paint that flew its first offer with these downs, won or not.
    private static CareerState Flown(CareerTunes tunes, bool won, params EnemyDown[] downs) => Flown(tunes, won, Seed, downs);

    private static CareerState Flown(CareerTunes tunes, bool won, ulong seed, EnemyDown[] downs)
    {
        var starters = new[] { 0, 1 }.Select(i =>
            new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        var state = CareerState.New("Salvage Gang", seed, starters, tunes);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        state.CompleteSortie(new SortieResult { PrimaryMet = won, EnemyDowns = downs.ToList() });
        return state;
    }

    // Sets the pool's picks to n through the store's seam, whatever the contract's skulls gave.
    private static void Pick(CareerState state, int n)
    {
        var pool = state.Spoils.Salvage.ToList();
        state.Spoils.EndSalvage();
        state.Spoils.RestoreSalvage(pool, n);
    }

    private static int Index(CareerState state, SalvageItem item) => state.Spoils.Salvage.ToList().IndexOf(item);

    // Takes the pool's airframe into the gang and returns the plane it became.
    private static PlaneInstance TakeAirframe(CareerState state)
    {
        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Airframe)), sell: false));
        return state.Planes[^1];
    }
}
