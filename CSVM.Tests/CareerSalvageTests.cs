using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The salvage pool and its points (C23). Only a won sortie's gang kills over land leave a
/// wreck. Each part or munition may be ruined, and about one wreck in four leaves its airframe. Skulls and the negotiated
/// terms set the points, and an item costs its catalogue value. It goes to the hold or sells at 40 %, and points that buy
/// nothing more hand the rest to the employer. The save keeps an unpicked pool.</summary>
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
        Assert.True(state.Spoils.SalvagePoints > 0);

        // A bail no longer leaves the airframe: only its own chance does.
        Assert.DoesNotContain(Flown(Tunes(0, airframe: 0), true, Down(bailed: true)).Spoils.Salvage, s => s.Kind == SalvageKind.Airframe);
    }

    [Fact]
    public void OverManySorties_AboutOneKillOverLandInFourLeavesAnAirframe_AndMunitionsAreMostOfThePool()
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

        Assert.InRange(airframes, 0.22, 0.28);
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
            Assert.Equal(0, state.Spoils.SalvagePoints);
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
    public void Points_RiseWithTheSkullsAndTheNegotiatedTerms()
    {
        Assert.Equal(new[] { 5, 10, 15, 25, 35 }, Enumerable.Range(1, 5).Select(t => CareerTunes.Default.SalvagePoints(t)));
        Assert.Equal(new[] { 21, 30, 39, 61, 83 }, Enumerable.Range(1, 5).Select(t => CareerTunes.Default.SalvagePoints(t, 2)));
    }

    [Fact]
    public void AnEasyContract_AffordsNoAirframe_UntilPointsAreNegotiatedOnSalvage()
    {
        int cheapest = Enumerable.Range(0, HangarEconomy.Airframes.Length).Min(a => new SalvageItem(SalvageKind.Airframe, a).Points(CareerTunes.Default));

        Assert.All(new[] { 1, 2, 3 }, t => Assert.InRange(cheapest, CareerTunes.Default.SalvagePoints(t) + 1, CareerTunes.Default.SalvagePoints(t, 2)));
    }

    [Fact]
    public void AnItem_CostsItsCatalogueValue_RoundedUp()
    {
        var tunes = CareerTunes.Default;

        Assert.Equal(43, new SalvageItem(SalvageKind.Airframe, 5).Points(tunes)); // 4,250
        Assert.Equal(9, new SalvageItem(SalvageKind.Gun, 5, Gun: new GunChoice(2, true)).Points(tunes)); // two at 410
        Assert.Equal(3, new SalvageItem(SalvageKind.Rockets, 5, Rocket: "wep_07", Rockets: 4).Points(tunes)); // four at 70
    }

    [Fact]
    public void AnItemPastThePoints_IsRefused_AndTheRestStaysOpen()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        Points(state, 12);
        var airframe = state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Airframe);
        int items = state.Spoils.Salvage.Count;

        Assert.False(state.Spoils.PickSalvage(Index(state, airframe), sell: true));
        Assert.False(state.Spoils.PickSalvage(Index(state, airframe), sell: false));
        Assert.Equal((12, items), (state.Spoils.SalvagePoints, state.Spoils.Salvage.Count));

        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Gun.Twin)), sell: true));
        Assert.Equal((3, items - 1), (state.Spoils.SalvagePoints, state.Spoils.Salvage.Count));
    }

    [Fact]
    public void APoolThePointsCannotTouch_StillWaits()
    {
        var state = Flown(Tunes(1) with { Market = Tunes(1).Market with { SalvageBasePoints = new[] { 0, 0, 0, 0, 0 } } }, true, Down(bailed: true));

        Assert.Single(state.Spoils.Salvage);
        Assert.False(state.Spoils.CanAfford(state.Spoils.Salvage[0]));
    }

    [Fact]
    public void APick_TakesIntoTheHoldOrSellsAtOnce_AndPointsThatBuyNothingMoreEndTheSalvage()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        var tunes = state.Tunes;
        Points(state, state.Spoils.Salvage.Where(s => s.Kind is SalvageKind.Engine or SalvageKind.Airframe || s.Gun.Twin && s.Kind == SalvageKind.Gun).Sum(s => s.Points(tunes)));
        int cash = state.Ledger.Cash;

        // Sell the engine at the sell rate; take the twin gun as two barrels.
        var engine = state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Engine);
        Assert.True(state.Spoils.PickSalvage(Index(state, engine), sell: true));
        Assert.Equal(cash + state.Market.SellPrice(EngineStock.Of(5, 1).CataloguePrice), state.Ledger.Cash);
        Assert.Empty(state.Hold.Engines);
        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Gun.Twin)), sell: false));
        Assert.Equal(2, state.Hold.GunsOf(new GunStock(2)));

        // The airframe joins the gang bare, in the enemy's paint; no points left hand the rest over.
        int planes = state.Planes.Count;
        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Airframe)), sell: false, "Devastator"));
        var plane = state.Planes[planes];
        Assert.Equal("Devastator 1", plane.Build.Name);
        Assert.Equal(CustomPlaneDef.EngineNone, plane.Build.Engine);
        Assert.All(plane.Build.Guns, g => Assert.True(g.IsEmpty));
        Assert.Equal(0, plane.TotalZoneDamage);
        Assert.True(plane.ShippedSkins);
        Assert.Empty(state.Spoils.Salvage);
        Assert.Equal(0, state.Spoils.SalvagePoints);
        Assert.False(state.Spoils.PickSalvage(0, sell: true));
    }

    [Fact]
    public void TakenRounds_JoinTheHoldAsOnePackage()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        Points(state, 100);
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
        Points(state, 2);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(state.Spoils.Salvage, loaded.Spoils.Salvage);
        Assert.Equal(2, loaded.Spoils.SalvagePoints);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        state.Spoils.EndSalvage();
        Assert.DoesNotContain("\"salvage\"", CareerStore.Serialize(state), System.StringComparison.Ordinal);
        Assert.Empty(CareerStore.Deserialize(CareerStore.Serialize(state))!.Spoils.Salvage);
    }

    [Fact]
    public void AnOlderSavesPicks_LoadAsThePointsOfAsManyOfItsDearestItems()
    {
        var state = Flown(Tunes(0), true, Down(bailed: true));
        string text = CareerStore.Serialize(state);
        string points = $"\"points\": {state.Spoils.SalvagePoints}";
        Assert.Contains(points, text);

        var loaded = CareerStore.Deserialize(text.Replace(points, "\"picks\": 2", System.StringComparison.Ordinal))!;

        Assert.Equal(state.Spoils.Salvage.Select(s => s.Points(state.Tunes)).OrderDescending().Take(2).Sum(), loaded.Spoils.SalvagePoints);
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

    // Sets the pool's points to n through the store's seam, whatever the contract's skulls gave.
    private static void Points(CareerState state, int n)
    {
        var pool = state.Spoils.Salvage.ToList();
        state.Spoils.EndSalvage();
        state.Spoils.RestoreSalvage(pool, n);
    }

    private static int Index(CareerState state, SalvageItem item) => state.Spoils.Salvage.ToList().IndexOf(item);

    // Takes the pool's airframe into the gang and returns the plane it became.
    private static PlaneInstance TakeAirframe(CareerState state)
    {
        Points(state, 100);
        Assert.True(state.Spoils.PickSalvage(Index(state, state.Spoils.Salvage.Single(s => s.Kind == SalvageKind.Airframe)), sell: false));
        return state.Planes[^1];
    }
}
