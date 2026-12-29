using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's bomb: <c>wep_25</c>'s warhead released from a pylon to fall. Its def is the
/// shipped glidebomb's, its path the launcher's velocity under gravity alone, its burst the table's
/// row. The market sells it after every rocket and the hold, the order and the save carry its id as a
/// rocket's. Nothing outside the career offers it.</summary>
public class CareerBombTests
{
    private static string Bomb => WeaponDefs.GlidebombId;

    [ExtractedDataFact]
    public void TheBomb_IsTheShippedGlidebombsWarhead_AndTheOnlyBomb()
    {
        var weapons = WeaponDefs.Load(TestZrdr.Root, null);
        var bomb = weapons.Get(Bomb)!;
        Assert.Equal(("gb", 10f, 10f, 155f, 155f * 155f, 1), (bomb.Name, bomb.ArmorDamage, bomb.HealthDamage, bomb.ImpactProximity, bomb.ImpactProximitySqM, bomb.ClusterSize));
        Assert.True(bomb.IsBomb && !bomb.IsRocket && !bomb.IsGun);
        Assert.Equal(new[] { Bomb }, weapons.All.Where(w => w.IsBomb).Select(w => w.Id));

        // The falloff at half the radius is three quarters, 1 - d²/155².
        Assert.Equal(7.5f, 10f * Blast.Falloff(77.5f * 77.5f, bomb.ImpactProximitySqM!.Value), 4);
        Assert.Equal(0f, Blast.Falloff(155f * 155f, bomb.ImpactProximitySqM.Value));
    }

    [ExtractedDataFact]
    public void TheBombsBurst_IsTheTablesRow_OnGroundBuildingsAndWater()
    {
        var bomb = WeaponDefs.Load(TestZrdr.Root, null).Get(Bomb)!;
        foreach (int surface in new[] { SurfaceRegistry.Default, SurfaceRegistry.Buildings })
        {
            var burst = ImpactOutcome.Resolve(bomb, surface, modelResolved: false, hasEffectsRuntime: true);
            Assert.Equal(("large_fireball", "ground_mixed_exp_sg", 10f, 155f, true), (burst.EffectName, burst.Sound, burst.Damage, burst.BlastRadius, burst.HasBlastDamage));
        }

        var splash = ImpactOutcome.Resolve(bomb, SurfaceRegistry.Water, modelResolved: false, hasEffectsRuntime: true);
        Assert.Equal(("bsplsh.flt", "snd_bsplash"), (splash.EffectName, splash.Sound));
        Assert.Equal("snd_bombwhitle", bomb.Flyout?.Sound);
    }

    // The pool's own step with the bomb's figures: no motor, the scripted drops' gravity.
    [Fact]
    public void AReleasedBomb_KeepsTheLaunchersVelocity_FallsUnderGravityAlone_AndTurnsNoseDown()
    {
        var launcher = new Vector3(60f, 0f, -45f);
        var pos = Vector3.Zero;
        var vel = launcher;
        const float dt = 1f / 60f;
        float lastDip = -1f;
        for (int step = 1; step <= 600; step++)
        {
            Ballistics.Step(ref pos, ref vel, 0f, ProjectilePool.BombGravity, 0f, dt);
            float dip = vel.Normalized().Dot(Vector3.Down);
            Assert.True(dip > lastDip, $"step {step}: the nose dips further ({dip} after {lastDip})");
            lastDip = dip;
        }

        Assert.Equal((launcher.X, launcher.Z), (vel.X, vel.Z));
        Assert.Equal(-ProjectilePool.BombGravity * 10f, vel.Y, 2);
        Assert.Equal(launcher.X * 10f, pos.X, 1);
        Assert.InRange(lastDip, 0.75f, 1f);
    }

    // The ring's point against the pool's own round, flown step by step onto flat ground, for level drops.
    [Theory]
    [InlineData(40f, 100f)]
    [InlineData(60f, 300f)]
    [InlineData(90f, 600f)]
    public void TheRingsPoint_IsWhereALevelDropBursts(float speed, float height)
    {
        const float dt = 1f / 60f;
        Vector3? Ground(Vector3 a, Vector3 b) => a.Y > 0f && b.Y <= 0f ? a.Lerp(b, a.Y / (a.Y - b.Y)) : null;
        var release = new Vector3(10f, height, -20f);
        var launcher = new Vector3(speed * 0.6f, 0f, -speed * 0.8f);

        var pos = release;
        var vel = launcher;
        Vector3? burst = null;
        for (int step = 0; step < 3600 && burst == null; step++)
        {
            var prev = pos;
            Ballistics.Step(ref pos, ref vel, 0f, ProjectilePool.BombGravity, 0f, dt);
            burst = Ground(prev, pos);
        }

        var exact = Ballistics.BombImpact(release, launcher, dt, Ground);
        var ring = Ballistics.BombImpact(release, launcher, dt, Ground, BombRing.Stride, BombRing.MaxSteps);
        Assert.NotNull(burst);
        Assert.Equal(burst!.Value, exact!.Value);
        Assert.InRange(ring!.Value.DistanceTo(burst.Value), 0f, 0.5f);

        // Near the closed form: the step's own lead is under one step's travel.
        float fall = Mathf.Sqrt(2f * height / ProjectilePool.BombGravity);
        Assert.InRange(burst.Value.DistanceTo((release + (launcher * fall)) with { Y = 0f }), 0f, speed * dt * 1.5f);
    }

    [Fact]
    public void TheShelfSellsTheBomb_AsARackOfOne_AboveTheDearestRocket_AndNoRocketsRollMoves()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(1, tunes.Market.RocketRack(Bomb));
        Assert.True(tunes.Market.RocketPrice(Bomb) >= tunes.Market.RocketPrices.Where(p => p.Key != Bomb).Max(p => p.Value));
        Assert.Equal(Bomb, tunes.Market.RocketPrices.Keys.Max(StringComparer.Ordinal));

        var without = tunes with
        {
            Market = tunes.Market with
            {
                RocketPrices = tunes.Market.RocketPrices.Where(p => p.Key != Bomb).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
                RocketRacks = tunes.Market.RocketRacks.Where(p => p.Key != Bomb).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
            },
        };
        bool stocked = false;
        for (int week = 0; week < 20; week++)
        {
            var shelf = new PortShelf();
            var before = new PortShelf();
            shelf.Restock(0xB0B, week, tunes);
            before.Restock(0xB0B, week, without);
            Assert.Equal(before.RocketStock, shelf.RocketStock.Where(p => p.Key != Bomb));
            Assert.Equal(before.SpecialistStock, shelf.SpecialistStock);
            Assert.Equal(before.Airframes, shelf.Airframes);
            stocked |= shelf.RocketsOf(Bomb) > 0;
        }

        Assert.True(stocked, "twenty weeks stock a bomb at least once");
    }

    [Fact]
    public void AKeptBomb_LoadsOnTheCaptainsPylon_FliesInTheFit_AndRoundTripsThroughTheSave()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var career = new CareerFeature(() => store, newSeed: () => 7);
        Assert.True(career.Start("Bomb Gang"));
        var state = career.Current!;
        (state.Planes[0].Build.LeftHardpoints, state.Planes[0].Build.RightHardpoints) = (1, 1);
        career.Accept(state.Voyage.Board.Offers.First(o => o.Job != JobType.Duel).Id);
        state.Planes[0].Rockets[0] = Bomb;
        state.Hold.AddRockets(Bomb, 1);
        Assert.Equal("Glidebomb", career.RocketLabel(Bomb));

        var picks = new[] { SeatPick.Slug(0) with { Pylons = state.Planes[0].Rockets.ToArray() } };
        var order = SortieOrder.Create(state, picks, id => id == Bomb ? 1 : 0, out string? refusal);
        Assert.True(order != null, refusal);
        Assert.Equal(new RocketLoad(Bomb, 1), order!.Seats[0].Pylons[0]);
        Assert.Equal(Bomb, order.Seats[0].Fit().WingCellFor(0));

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(Bomb, loaded.Planes[0].Rockets[0]);
        Assert.Equal(1, loaded.Hold.RocketsOf(Bomb));
    }

    // The cell names the bomb against the fit's own wing pylons, as a rocket's: pylon 1 on a stock four-pylon fit.
    [Fact]
    public void ABombCell_TakesItsPylonInTheFit_AndAnEmptyMountStaysEmpty()
    {
        var stock = new LoadoutDef { Def = "p", Hardpoints = new HardpointSpec { Count = 4, Stock = new[] { "wep_06", "wep_06", "wep_06", LoadoutChoice.None } } };
        var choice = new LoadoutChoice();
        choice.SetWingCell(0, Bomb);
        choice.SetWingCell(5, Bomb);
        Assert.Equal(new[] { Bomb, "wep_06", "wep_06", LoadoutChoice.None }, choice.ApplyTo(stock).Hardpoints!.Stock);
    }

    // The Instant Action, campaign and lobby dropdowns are the committed roster, which never names the bomb.
    [Fact]
    public void NoDropdownOutsideTheCareerOffersTheBomb()
    {
        var committed = StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));
        Assert.NotEmpty(committed.Options.PylonOrdnance);
        Assert.DoesNotContain(committed.Options.PylonOrdnance, o => o.Id == Bomb);
        Assert.DoesNotContain(committed.All.Values, d => d.Hardpoints?.Stock.Contains(Bomb) == true);
    }
}
