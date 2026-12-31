using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Weapons;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The stock-loadout config (<c>docs/formats/loadouts.md</c>), committed engine data under
/// <c>CSVM/data/</c>, so these run without an extraction, plus the caliber+ammo weapon-id rule.
/// Binding a loadout to a plane needs live <c>Node3D</c>s and stays with the in-engine suites.
/// </summary>
[Trait("Tier", "Quick")]
public class LoadoutTests
{
    // Every firepoint and pylon the rig can carry, the shape the lab loadout covers.
    private static readonly string[] FullRig = Enumerable.Range(1, 8)
        .SelectMany(i => new[] { $"firepoint{i}", $"pylon{i}" })
        .ToArray();

    private static string ConfigPath =>
        Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json");

    [Theory]
    [InlineData(30, "slug", "wep_30")]
    [InlineData(30, "dumdum", "wep_31")]
    [InlineData(30, "ap", "wep_32")]
    [InlineData(30, "magnesium", "wep_33")]
    [InlineData(70, "slug", "wep_70")]
    public void AGunsWeaponIdIsItsCaliberPlusTheAmmoOffset(int caliber, string ammo, string expected)
    {
        // Each caliber's four ammo types sit at four consecutive wep ids.
        Assert.Equal(expected, StockLoadouts.GunWeaponId(caliber, ammo));
    }

    [Fact]
    public void AnUnknownAmmoNameFallsBackToTheStockSlugRatherThanShiftingCaliber()
    {
        Assert.Equal("wep_50", StockLoadouts.GunWeaponId(50, "not_an_ammo_type"));
        Assert.Equal("wep_50", StockLoadouts.GunWeaponId(50, "SLUG"));
    }

    [Fact]
    public void TheCommittedConfigCarriesTheElevenPlayerAirframes()
    {
        var loadouts = Load();
        Assert.Equal(11, loadouts.All.Count);
        Assert.NotNull(loadouts.For("pbloodhawk"));
        Assert.Null(loadouts.For("not_a_plane"));
    }

    /// <summary>The stock hangar records' twin bits (<c>0x00619f58</c>, <c>+0x84</c>) are clear on
    /// the Hellhound's turret and both of the Balmoral's. Every other stock slot is twin.</summary>
    [Fact]
    public void TheSingleMountedStockSlotsAreTheHellhoundAndBalmoralTurrets()
    {
        var single = Load().All
            .SelectMany(kv => kv.Value.Guns.Where(g => g.Single).Select(g => $"{kv.Key}/{g.Slot}"))
            .OrderBy(s => s, StringComparer.Ordinal);

        Assert.Equal(new[] { "pavenger/4", "pbalmoral/3", "pbalmoral/4" }, single);
    }

    [Fact]
    public void EveryLoadoutNamesAModelAndAtLeastOneGunGroup()
    {
        foreach (var (def, loadout) in Load().All)
        {
            Assert.Equal(def, loadout.Def);
            Assert.NotEqual("", loadout.Model);
            Assert.NotEqual("", loadout.Display);
            Assert.NotEmpty(loadout.Guns);
        }
    }

    [Fact]
    public void EveryGunSlotHasACaliberAndTheMarkersItFiresFrom()
    {
        foreach (var (def, loadout) in Load().All)
        {
            foreach (var gun in loadout.Guns)
            {
                Assert.InRange(gun.Slot, 1, 4);           // the W1-W4 mount slots
                Assert.NotEqual("", gun.Mount);
                Assert.True(gun.Caliber > 0, $"{def} slot {gun.Slot}: no caliber");
                Assert.NotEmpty(gun.Markers);
            }
        }
    }

    [Fact]
    public void PylonsAreDeclaredWithTheirStockOrdnance()
    {
        int withPylons = 0;
        foreach (var (_, loadout) in Load().All)
        {
            if (loadout.Hardpoints is not { } hp)
            {
                continue;
            }
            withPylons++;
            Assert.InRange(hp.Count, 1, 8);              // pylon1..pylonN, max 8 on the rig
            Assert.Equal(hp.Count, hp.Stock.Length);
            Assert.All(hp.Stock, stock => Assert.StartsWith("wep_", stock));
        }
        Assert.Equal(11, withPylons);
    }

    [Fact]
    public void MarkerNamesAreOnesTheRigCanClassify()
    {
        // A loadout naming a marker the model does not carry throws at bind time; the names
        // must at least be shaped like firepoints.
        foreach (var (def, loadout) in Load().All)
        {
            foreach (var gun in loadout.Guns)
            {
                foreach (var marker in gun.Markers)
                {
                    Assert.True(CSVM.Mech3.Scene.MarkerRig.Classify(marker, out var kind, out _),
                        $"{def} slot {gun.Slot}: '{marker}' is not a marker name");
                    Assert.Equal(CSVM.Mech3.Scene.MarkerRig.MarkerKind.Firepoint, kind);
                }
            }
        }
    }

    [Fact]
    public void PylonFillOrderAlternatesWings()
    {
        // The original fills hardpoints 1,5,2,6,3,7,4,8, both wings alternately,
        // not sequential 1..N. A partial stock fit (hp.Count < 8) takes this sequence's prefix.
        Assert.Equal(new[] { 1, 5, 2, 6, 3, 7, 4, 8 }, Loadout.PylonFillOrder);
    }

    [Theory]
    [InlineData(1, 1, 0)]   // pylon 1
    [InlineData(2, 1, 1)]   // 1 | 5
    [InlineData(3, 2, 1)]   // 1, 2 | 5
    [InlineData(4, 2, 2)]   // 1, 2 | 5, 6
    [InlineData(5, 3, 2)]   // 1, 2, 3 | 5, 6
    [InlineData(6, 3, 3)]   // 1, 2, 3 | 5, 6, 7
    [InlineData(7, 4, 3)]   // 1, 2, 3, 4 | 5, 6, 7
    [InlineData(8, 4, 4)]
    public void WingCountsSplitAFitAtTheRecordsFourthCell(int count, int left, int right)
    {
        var fit = new HardpointSpec { Count = count, Stock = Filled(count) };
        Assert.Equal((left, right), Loadout.WingCounts(fit));
    }

    [Fact]
    public void ACellNamesThePylonOneAboveIt_WhereTheFitHangsIt()
    {
        for (int count = 0; count <= Loadout.PylonFillOrder.Length; count++)
        {
            var fit = new HardpointSpec { Count = count, Stock = Filled(count) };
            for (int cell = -1; cell <= LoadoutChoice.OrdnanceCells; cell++)
            {
                int pylon = Loadout.PylonFillOrder.Take(count).Contains(cell + 1) ? cell + 1 : 0;
                Assert.Equal(pylon, Loadout.PylonForCell(cell, fit));
            }
        }
    }

    // The original's eleven stock records (docs/org/hangar.md): the two hardpoint counts, and the
    // pylons the live cells name, which are the ones the stock fit flies.
    [Theory]
    [InlineData("pautogyro", 1, 1, new[] { 1, 5 })]
    [InlineData("pavenger", 2, 1, new[] { 1, 2, 5 })]
    [InlineData("pbalmoral", 4, 4, new[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    [InlineData("pbloodhawk", 2, 1, new[] { 1, 2, 5 })]
    [InlineData("pbrigand", 2, 2, new[] { 1, 2, 5, 6 })]
    [InlineData("pdevastator", 2, 2, new[] { 1, 2, 5, 6 })]
    [InlineData("pfirebrand", 3, 3, new[] { 1, 2, 3, 5, 6, 7 })]
    [InlineData("pfury", 2, 1, new[] { 1, 2, 5 })]
    [InlineData("pkestrel", 3, 2, new[] { 1, 2, 3, 5, 6 })]
    [InlineData("ppeacemaker", 2, 1, new[] { 1, 2, 5 })]
    [InlineData("pwarhawk", 4, 4, new[] { 1, 2, 3, 4, 5, 6, 7, 8 })]
    public void EveryStockFitCountsAndHangsWhatTheOriginalsRecordDoes(string def, int left, int right, int[] pylons)
    {
        var fit = Load().For(def)!.Hardpoints!;

        Assert.Equal((left, right), Loadout.WingCounts(fit));
        Assert.Equal(pylons, Enumerable.Range(1, LoadoutChoice.MaxPylon).Where(p => Loadout.Hangs(fit, p)));
        Assert.Equal(pylons, Enumerable.Range(0, LoadoutChoice.OrdnanceCells).Select(c => Loadout.PylonForCell(c, fit)).Where(p => p != 0));
    }

    [Fact]
    public void EveryStockFitsWingCountsAddUpToWhatItAuthors()
    {
        foreach (var (def, loadout) in Load().All)
        {
            var (left, right) = Loadout.WingCounts(loadout.Hardpoints);
            Assert.True(left + right == loadout.Hardpoints!.Count,
                $"{def}: {left}+{right} against {loadout.Hardpoints.Count} authored pylons");
            Assert.InRange(left, 0, 4);
            Assert.InRange(right, 0, 4);
        }
    }

    [Fact]
    public void ArmedIsTheOneSpellingAndHonoursInfiniteAmmo()
    {
        // Both slot faces answer through AmmoSlots.Armed: drained means not armed, unless
        // --infinite-ammo makes every slot count as armed; a loaded slot is armed either way.
        var gun = new GunGroup { Ammo = 0 };
        var pylon = new Hardpoint { Ammo = 0 };

        Assert.False(gun.Armed(infinite: false));
        Assert.False(pylon.Armed(infinite: false));
        Assert.True(gun.Armed(infinite: true));
        Assert.True(pylon.Armed(infinite: true));

        gun.Ammo = 1;
        pylon.Ammo = 1;
        Assert.True(gun.Armed(infinite: false));
        Assert.True(pylon.Armed(infinite: false));
    }

    [Fact]
    public void TheRigLoadoutKeepsAWeaponTheStockFitNames()
    {
        // A named weapon sits outside the caliber matrix; rebuilding the slot from Caliber and Ammo
        // alone binds a matrix weapon in its place. A slot stock leaves out takes the first gun's.
        var stock = new LoadoutDef { Def = "rig_probe" };
        stock.Guns.Add(new GunSpec { Slot = 1, Caliber = 30, Ammo = "slug", WeaponId = "wep_named" });
        stock.Guns.Add(new GunSpec { Slot = 2, Caliber = 50, Ammo = "ap" });

        var rig = Loadout.RigDef(FullRig, stock);

        Assert.Equal(new[] { 1, 2, 3, 4 }, rig.Guns.Select(g => g.Slot));
        Assert.Equal("wep_named", rig.Guns[0].WeaponId);
        Assert.Null(rig.Guns[1].WeaponId);
        Assert.Equal((50, "ap"), (rig.Guns[1].Caliber, rig.Guns[1].Ammo));
        Assert.Equal("wep_named", rig.Guns[2].WeaponId);
        Assert.Equal(new[] { "firepoint7", "firepoint8" }, rig.Guns[0].Markers);
    }

    [Fact]
    public void EveryShippedFitsRigLoadoutStillComposesItsWeaponFromCaliberAndAmmo()
    {
        // No shipped fit names a weapon. Every rig slot therefore carries none, and Bind composes
        // the matrix id from Caliber and Ammo.
        foreach (var (def, loadout) in Load().All)
        {
            var rig = Loadout.RigDef(FullRig, loadout);
            Assert.Equal(4, rig.Guns.Count);
            foreach (var gun in rig.Guns)
            {
                var stockGun = loadout.Guns.FirstOrDefault(g => g.Slot == gun.Slot) ?? loadout.Guns[0];
                Assert.True(gun.WeaponId == null, $"{def} slot {gun.Slot}: {gun.WeaponId}");
                Assert.Equal((stockGun.Caliber, stockGun.Ammo), (gun.Caliber, gun.Ammo));
            }
        }
    }

    private static StockLoadouts Load() => StockLoadouts.Load(ConfigPath);

    // A fit of N pylons, every one carrying the stock high explosive the hangar writes.
    private static string[] Filled(int count)
    {
        var stock = new string[count];
        Array.Fill(stock, Loadout.StockOrdnance);
        return stock;
    }
}
