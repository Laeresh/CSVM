using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Enhanced's gunfire (<see cref="GunfireLook"/>) at the drawn barrels of the built planes. The look itself is
/// judged at the controls.</summary>
internal static class GunfireSuites
{
    private const float Dt = 1f / 60f;

    [Suite("gunfire-look",
        "under Enhanced every stock plane's gun has the end of its drawn barrel within a metre behind its firing point, the flash stands there, the tracer reaches back to it and never behind it, the smoke is drawn out of it as the plane flies on, the bright tracers are longer, and a live switch to Original gives the data's sprites back")]
    internal static void GunfireStandsAtTheBarrel(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var textures = new TextureArchive(ctx.ChapterTextures("C1"));
        var pool = new ProjectilePool(textures, null, null);
        string bright = BrightTracersSetting.Word;
        Node3D? plane = null;
        try
        {
            GraphicsMode.Resolve(GraphicsMode.EnhancedWord);
            BrightTracersSetting.Resolve(BrightTracersSetting.Off, null, null);
            ctx.Host.AddChild(pool);
            pool._Process(Dt);   // it was built under Original, and the switch drops what stood
            GunGroup? wing = null;
            foreach (var stock in StockLoadouts.Load().All.Values.Where(l => l.Model.StartsWith("player_", System.StringComparison.Ordinal)).DistinctBy(l => l.Model))
            {
                var model = new PlaneBuilder(ctx.Planes, textures).Build(stock.Model);
                var guns = Loadout.Bind(stock, model, weapons).Guns.Where(g => !g.IsTurret).ToArray();
                var ends = guns.SelectMany(g => g.Muzzles).Distinct().Select(GunBarrel.EndOf).ToArray();
                ctx.Check(ends.Length > 0 && ends.All(e => e.Z is > 0.01f and < 1f && new Vector2(e.X, e.Y).Length() < 0.14f),
                    $"{stock.Model}: its {ends.Length} barrels end behind the firing points ({string.Join(", ", ends.Select(e => $"{e.Z:0.00}"))} m)");
                if (plane == null && guns.FirstOrDefault() is { } first)
                    (plane, wing) = (model, first);
                else
                    model.Free();
            }

            if (plane == null || wing == null)
                return;
            ctx.Host.AddChild(plane);
            var attitude = new Basis(Vector3.Up, Mathf.DegToRad(132f));
            var start = new Vector3(-7065f, 326f, -5519f);
            var muzzle = wing.Muzzles[0];
            Vector3 Barrel() => muzzle.GlobalTransform * GunBarrel.EndOf(muzzle);
            void Fly(int step) => plane.GlobalTransform = new Transform3D(attitude, start - (attitude.Z * (100f * Dt * step)));

            // One shot, then the longest its streak gets. Every frame its tail is held against the barrel as it stands then.
            float Shoot(string look)
            {
                Fly(0);
                pool.Spawn(wing.Weapon, muzzle.GlobalTransform, -attitude.Z * 100f, shooterId: 0, muzzleAnchor: muzzle);
                float longest = 0f, behind = 0f, gap = 0f, smoke = 0f;
                int flashes = 0;
                for (int step = 1; step <= 12; step++)
                {
                    pool.SimStep(Dt);
                    Fly(step);
                    pool._Process(Dt);
                    foreach (var flash in pool.DrawnMuzzleFlashAnchors())
                        (flashes, gap) = (flashes + 1, Mathf.Max(gap, flash.DistanceTo(Barrel())));
                    var (streaks, puffs) = pool.DrawnGunfire();
                    foreach (var streak in streaks)
                    {
                        longest = Mathf.Max(longest, streak.Basis.Y.Length());
                        behind = Mathf.Max(behind, (Barrel() - (streak.Origin - (streak.Basis.Y * 0.5f))).Dot(-attitude.Z));
                    }

                    if (step == 3)
                    {
                        ctx.Check(puffs.Length > 0 && (puffs[^1].Origin - puffs[^1].Basis.Z).DistanceTo(Barrel()) < 0.01f, $"{look}: the smoke of the shot still hangs on the barrel after 5 m");
                        smoke = puffs[^1].Basis.Z.Length();
                    }
                }

                ctx.Check(flashes > 0 && gap < 0.01f, $"{look}: the flash stands at the barrel's end on every frame of its life ({flashes} frames, {gap:0.000} m off)");
                ctx.Check(smoke is > 3f and < 6f, $"{look}: and is drawn out as far as the plane has flown ({smoke:0.0} m)");
                ctx.Check(longest > 0f && behind < 0.05f, $"{look}: the streak never reaches behind the barrel ({behind:0.000} m)");
                return longest;
            }

            float plain = Shoot("plain");
            ctx.Check(pool.WornMaterials().Tracer is ShaderMaterial, $"the tracers wear Enhanced's own look");
            BrightTracersSetting.Resolve(BrightTracersSetting.On, null, null);
            float far = Shoot("bright");
            ctx.Check(far > plain + 5f, $"bright tracers are longer, and the switch is live ({plain:0.0} m, then {far:0.0} m)");

            // A rear gunner's smoke stays in the air too, though the gun is carried away from where it points.
            var rear = new Node3D { Rotation = new Vector3(0f, Mathf.Pi, 0f), Position = new Vector3(0f, 30f, 0f) };
            plane.AddChild(rear);
            pool.SimStep(3f);
            Fly(0);
            pool.Spawn(wing.Weapon, rear.GlobalTransform, -attitude.Z * 100f, shooterId: 0, muzzleAnchor: rear);
            pool.SimStep(Dt * 3f);
            Fly(3);
            pool._Process(Dt);
            float left = pool.DrawnGunfire().Smoke is { Length: > 0 } hung ? hung[^1].Basis.Z.Length() : 0f;
            ctx.Check(left is > 3f and < 6f, $"a gun that fires astern leaves its smoke in the air as well ({left:0.0} m)");

            GraphicsMode.Resolve(GraphicsMode.Default);
            pool._Process(Dt);
            Fly(0);
            pool.Spawn(wing.Weapon, muzzle.GlobalTransform, Vector3.Zero, shooterId: 0, muzzleAnchor: muzzle);
            pool._Process(Dt);
            int data = pool.DrawnMuzzleFlashAnchors().Count(at => at.DistanceTo(muzzle.GlobalPosition) < 0.01f);
            ctx.Check(pool.WornMaterials() is { Tracer: StandardMaterial3D, Smoke: StandardMaterial3D } && data >= 3,
                $"switched to Original, the data's sprites draw again and its {data} flash quads stand at the firing point");
        }
        finally
        {
            GraphicsMode.Resolve(GraphicsMode.Default);
            BrightTracersSetting.Resolve(bright, null, null);
            pool.Free();
            plane?.Free();
            textures.Dispose();
        }
    }
}
