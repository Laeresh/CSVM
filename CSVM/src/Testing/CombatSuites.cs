using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Effects;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

using static CSVM.Testing.SuiteConstants;
namespace CSVM.Testing;

internal static class CombatSuites
{
    [Suite("loadout-bind", "every stock loadout binds to its model with every marker resolved")]
    internal static void LoadoutBind(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequirePlane(MarkerRig.PlayerAirframes.Select(a => a.Model).ToArray());
        var r = Probes.Loadouts(ctx.Zrdr, ctx.Data.Messages, ctx.Data.Planes, ctx.ChapterTextures("C1"),
            "", ctx.LoadoutOverride);
        ctx.Check(r.Error == null, $"loadout inputs load error={r.Error ?? "-"}");
        if (r.Error != null)
        {
            return;
        }
        if (ctx.LoadoutOverride != null)
        {
            ctx.Note($"cross-binding every plane to loadout={ctx.LoadoutOverride}, not the stock check");
        }
        ctx.Same(MarkerRig.PlayerAirframes.Count, r.Bound, $"stock loadouts bound");
        ctx.Same(0, r.Failed, $"loadout binding failures");
        foreach (string f in r.Failures)
        {
            ctx.Check(false, $"loadout binding {f}");
        }

        // A partial stock fit takes the FILL ORDER's prefix (1,5,2,6,3,7,4,8), not
        // pylon1..pylonN, Hardpoint.Index must be the true pylon number so the weapon gauge's
        // belt lights land at the original's physical positions, gaps included.
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var planesGamez = ctx.Planes;
        var weapons = WeaponDefs.Load(ctx.Zrdr, ctx.Data.Messages);
        var stock = StockLoadouts.Load();
        var textures = new TextureArchive(texturesPath);
        try
        {
            foreach (var def in stock.All.Values)
            {
                if (def.Hardpoints is not { Count: > 0 } hp)
                {
                    continue;
                }
                Node3D? plane = null;
                try
                {
                    plane = new PlaneBuilder(planesGamez, textures).Build(def.Model);
                    var loadout = Loadout.Bind(def, plane, weapons);
                    var wantIndices = new int[hp.Count];
                    System.Array.Copy(Loadout.PylonFillOrder, wantIndices, hp.Count);
                    var gotIndices = new int[loadout.Hardpoints.Count];
                    for (int i = 0; i < loadout.Hardpoints.Count; i++)
                    {
                        gotIndices[i] = loadout.Hardpoints[i].Index;
                    }
                    string want = string.Join(",", wantIndices), got = string.Join(",", gotIndices);
                    ctx.Check(want == got,
                        $"{def.Display}: hardpoints bind to the fill-order's pylon numbers (want {want}, got {got})");
                }
                finally
                {
                    plane?.Free();
                }
            }

            CustomBuildBind(ctx, planesGamez, textures, weapons, stock);
            CampaignFitBind(ctx, planesGamez, textures, weapons, stock);
            AiLoadoutBind(ctx, planesGamez, textures, weapons);
        }
        finally
        {
            textures.Dispose();
        }
    }

    // A custom build's own half of the bind, against real geometry. A wing's hardpoint count hangs
    // that wing's first cells, and the model's odd pylons sit to port (nose -Z, right +X).
    internal static void CustomBuildBind(TestContext ctx, GameZ planesGamez, TextureArchive textures,
        WeaponDefs weapons, StockLoadouts stock)
    {
        var def = new CustomPlaneDef { Name = "Pylon Census", LeftHardpoints = 2, RightHardpoints = 2 };
        var built = CustomPlaneBuild.LoadoutFor(def, stock.For("pdevastator")!);
        Node3D? plane = null;
        try
        {
            plane = new PlaneBuilder(planesGamez, textures).Build(built.Model);
            var bound = Loadout.Bind(built, plane, weapons);
            var sides = bound.Hardpoints
                .Select(h => (h.Index, X: h.Pylon.Position.X))
                .OrderBy(p => p.Index)
                .ToList();
            string census = string.Join(" ", sides.Select(p => $"pylon{p.Index}@{p.X:+0.00;-0.00}"));
            ctx.Note($"2/2 custom Devastator binds {census}");
            ctx.Check(sides.Select(p => p.Index).SequenceEqual(new[] { 1, 2, 5, 6 }),
                $"a 2/2 Devastator hangs the left wing's cells 0 and 1 and the right wing's cells 4 and 5, {census}");
            ctx.Check(sides.All(p => (p.Index % 2 == 1) == (p.X < 0f)),
                $"odd pylons sit to port and even to starboard, {census}");
        }
        finally
        {
            plane?.Free();
        }
    }

    // A campaign record's ordnance cells reaching the pylons, against real geometry. Four cells set
    // to flak fly on the airframe's own four-pylon fit and on the same airframe built two a wing.
    // Then the Hoplite's one field a wing, whose right-hand pick is cell 4 on pylon 5.
    internal static void CampaignFitBind(TestContext ctx, GameZ planesGamez, TextureArchive textures,
        WeaponDefs weapons, StockLoadouts stock)
    {
        var record = new OwnedPlane
        {
            Name = "Gypsy Magic",
            Airframe = 5,
            Ordnance = new[] { 3, 3, 0, 0, 3, 3, 0, 0 },
        };
        var fit = CampaignLoadout.For(record, stock);
        var stockFit = stock.For("pdevastator")!;
        var build = new CustomPlaneDef { Name = "Gypsy Magic", LeftHardpoints = 2, RightHardpoints = 2 };
        Census(fit.ApplyTo(stockFit), "the Devastator's own four-pylon fit");
        Census(fit.ApplyTo(CustomPlaneBuild.LoadoutFor(build, stockFit)), "a two-a-wing Devastator build");

        record.Ordnance = new[] { 3, 0, 0, 0, 5, 0, 0, 0 };
        string wanted = $"1:{stock.Options.PylonOrdnance[2].Id} 5:{stock.Options.PylonOrdnance[4].Id}";
        var hoplite = CampaignLoadout.For(record, stock).ApplyTo(stock.For("pautogyro")!);
        Node3D? gyro = null;
        try
        {
            gyro = new PlaneBuilder(planesGamez, textures).Build(hoplite.Model);
            string carried = string.Join(" ", Loadout.Bind(hoplite, gyro, weapons).Hardpoints
                .OrderBy(h => h.Index).Select(h => $"{h.Index}:{h.Weapon.Id}"));
            ctx.Check(carried == wanted, $"the Hoplite carries its left and its right field's own picks (want {wanted}, got {carried})");
        }
        finally
        {
            gyro?.Free();
        }

        void Census(LoadoutDef def, string what)
        {
            Node3D? plane = null;
            try
            {
                plane = new PlaneBuilder(planesGamez, textures).Build(def.Model);
                var bound = Loadout.Bind(def, plane, weapons).Hardpoints.OrderBy(h => h.Index).ToList();
                string census = string.Join(" ", bound.Select(h =>
                    $"pylon{h.Index}@{h.Pylon.Position.X:+0.00;-0.00}={h.Weapon.Id}"));
                ctx.Note($"{what} carries {census}");
                ctx.Same(4, bound.Count, $"{what} hangs the record's four pylons");
                ctx.Check(bound.All(h => h.Weapon.Id == "wep_07"),
                    $"{what}: every pylon carries the flak its own cell names ({census})");
                ctx.Same(2, bound.Count(h => h.Pylon.Position.X < 0f), $"{what} hangs two to port");
            }
            finally
            {
                plane?.Free();
            }
        }
    }

    // The AI half of the same bind: a militia def's authored weapons tuples onto its airframe's rig,
    // through the same Loadout.Bind. Black Hat's Warhawk is the case worth pinning, eight torpedoes
    // and a gun off one authored list, told apart by the weapon def's own CANNON flag.
    internal static void AiLoadoutBind(TestContext ctx, GameZ planesGamez, TextureArchive textures,
        WeaponDefs weapons)
    {
        var stats = PlaneStats.LoadForAi(ctx.Zrdr, "player_warhawk", "bhatwarhawk");
        ctx.Same(2, stats.AiWeapons.Count, $"bhatwarhawk authors two weapon entries");
        Node3D? plane = null;
        try
        {
            plane = new PlaneBuilder(planesGamez, textures).Build(stats.NodeName);
            var loadout = Loadout.BindAi(stats.AiWeapons, "bhatwarhawk", plane, weapons);
            ctx.Same(1, loadout.Hardpoints.Count, $"the torpedo entry takes one pylon");
            ctx.Check(loadout.Hardpoints[0].Weapon.Id == "wep_14",
                $"the pylon carries the authored torpedo (got {loadout.Hardpoints[0].Weapon.Id})");
            ctx.Same(8, loadout.Hardpoints[0].Ammo, $"it carries the authored eight rounds");
            ctx.Check(loadout.Hardpoints[0].Weapon.DamagesZeppelin,
                $"the torpedo is the DAMAGES_ZEPPELIN weapon the ordnance match keeps off aircraft");
            ctx.Same(1, loadout.Guns.Count, $"the gun entry binds one group");
            ctx.Check(loadout.Guns[0].Ammo == 8000,
                $"the gun carries its authored rounds (got {loadout.Guns[0].Ammo})");
            ctx.Check(loadout.Guns[0].Muzzles.Count > 0, $"the gun group resolved its firepoints");
        }
        finally
        {
            plane?.Free();
        }
    }

    // ---- needs a built plane in the tree --------------------------------------------------------

    [Suite("weapons-fire", "all 48 weapons mount and fire from a built plane")]
    internal static void WeaponsFire(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var weapons = WeaponDefs.Load(ctx.Zrdr, ctx.Data.Messages);
        // The pool holds the archive past construction (it bakes the tracer and impact stand-ins),
        // so it is disposed only after the self-test has run.
        var textures = new TextureArchive(texturesPath);
        Node3D? plane = null;
        ProjectilePool? pool = null;
        try
        {
            plane = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
            ctx.Host.AddChild(plane);
            LoadoutDef? stock = null;
            foreach (var def in StockLoadouts.Load().All.Values)
            {
                if (def.Model == ctx.PlaneName)
                {
                    stock = def;
                    break;
                }
            }
            ctx.Check(stock != null, $"stock loadout found for plane={ctx.PlaneName}");
            // The whole rig, not just what stock names, so every weapon has a mount of its
            // own class and a skip means a real gap, not a fallback that did not fire.
            var loadout = Loadout.ForRig(plane, weapons, stock);
            pool = new ProjectilePool(textures, null, null);
            ctx.Host.AddChild(pool);
            var result = WeaponBench.Run(plane, loadout, weapons, pool);
            // Every weapon the loaded table defines mounts and fires. The bench is offered the whole
            // table, so only the install's census can pin how many that is.
            ctx.Check(result.Total > 0 && result.Ok == result.Total,
                $"weapons that mounted and fired, every one of the {result.Total} the table defines ok={result.Ok}");
            if (!ctx.SyntheticData)
            {
                ctx.Same(WeaponDefCount, result.Total, $"weapons offered to the bench");
                ctx.Same(WeaponDefCount, result.Ok, $"weapons that mounted and fired");
            }
            ctx.Same(0, result.Errors, $"weapons that threw");
            // ForRig seats 4 gun-group slots on every airframe (loadout-forrig proves that across
            // all 11); the pylon count is per-rig, so only its presence is pinned here, 0 pylons
            // would turn every hardpoint weapon into a skip.
            ctx.Same(RigGunGroups, result.GunMounts, $"gun groups the bench fired from");
            ctx.Check(result.PylonMounts > 0, $"pylons the bench fired from ({result.PylonMounts})");
            // A skip is a success-looking outcome in the report, a weapon with no mount of its
            // class on this plane never fires, and nothing else would notice.
            ctx.Same(0, result.Skipped, $"weapons with no mount");
        }
        finally
        {
            pool?.Free();
            plane?.Free();
            textures.Dispose();
        }
    }

    // B2's per-muzzle slot state (the forget + catch-up pass), B3's intercept solver and
    // B4's candidate scan, the first three in isolation, no plane, no pool,
    // AimAssist is engine-free by design, plus a golden check that the player.json
    // and weapons.json values the assist consumes parse at their documented shipped figures
    // at their shipped figures. The ordnance list is the one
    // case that needs a live pool, since the list IS a filter over the rounds in flight.
    [Suite("aim-assist",
        "the gun aim assist's per-muzzle slot (B2): a ~0.2 s catch-up time constant that snaps "
        + "outright past 1/catchup_rate, and a forget timer keyed to the last SHOT, not to losing "
        + "a lock; plus the shipped sticky_bullet_* values player.json actually carries, B3's "
        + "constant-velocity intercept solver (dead-ahead, crossing, and outrun-with-no-solution) "
        + "and B4's candidate scan, every rejection gate proved able to fail, the most-aligned "
        + "selection the shipped dist_factor 0.0 produces, and a real fused round in a live pool "
        + "outranking the aircraft behind it; plus B5's 1° launch scatter (flat in the polar "
        + "angle, not over the solid angle) and the fire call's asymmetric step order, which "
        + "fires the SMOOTHED line while the scan updates the target; Strong fires the scan winner and Off the plane's nose")]
    internal static void AimAssistSuite(TestContext ctx)
    {
        AimAssistCatchup(ctx);
        AimAssistForgetTimer(ctx);
        AimAssistShippedData(ctx);
        AimAssistIntercept(ctx);
        AimAssistScanGates(ctx);
        AimAssistSelection(ctx);
        AimAssistOrdnancePriority(ctx);
        AimAssistScatter(ctx);
        AimAssistFireDirection(ctx);
    }

    // The catch-up slerp: a ~0.2 s time constant at the shipped catchup_rate (5.0), full
    // convergence given enough time, and an outright snap on a single frame at or past
    // 1/catchup_rate, the real hitch-behaviour difference docs/org/aim-assist.md flags, not a
    // rounding detail to smooth away.
    internal static void AimAssistCatchup(TestContext ctx)
    {
        const float catchupRate = 5f;       // shipped sticky_bullet_catchup_rate
        const float forgetInterval = 100f;  // isolate this test from the forget pass
        const float dt = 1f / 60f;
        var target = new Vector3(0.5f, 0f, -0.8660254f); // 30° off local forward

        var slot = new GunAimSlot
        {
            Active = true,
            Smoothed = AimAssist.LocalForward,
            Target = target,
            LastUpdate = 0.0,
        };
        var slots = new[] { slot };
        float initialAngle = AimAssist.LocalForward.AngleTo(target);
        double now = 0.0;
        int tauSteps = Mathf.RoundToInt(1f / catchupRate / dt); // 12 steps at 60 Hz
        for (int i = 0; i < tauSteps; i++)
        {
            now += dt;
            AimAssist.Tick(slots, now, dt, forgetInterval, catchupRate);
        }
        float remainingFrac = slots[0].Smoothed.AngleTo(target) / initialAngle;
        ctx.Check(remainingFrac is > 0.25f and < 0.5f,
            $"aim-assist catch-up: one time constant (~{1f / catchupRate:0.0}s) leaves {remainingFrac:0.000} of the initial angle (e^-1 approx 0.368)");

        for (int i = 0; i < tauSteps * 8; i++)
        {
            now += dt;
            AimAssist.Tick(slots, now, dt, forgetInterval, catchupRate);
        }
        ctx.Check(slots[0].Smoothed.Dot(target) > 1f - 1e-4f,
            $"aim-assist catch-up: converges onto the target given enough time");

        var snapSlot = new GunAimSlot
        {
            Active = true,
            Smoothed = AimAssist.LocalForward,
            Target = target,
            LastUpdate = 0.0,
        };
        var snapSlots = new[] { snapSlot };
        AimAssist.Tick(snapSlots, 1f / catchupRate, 1f / catchupRate, forgetInterval, catchupRate);
        ctx.Check(snapSlots[0].Smoothed.IsEqualApprox(target),
            $"aim-assist catch-up: a frame ≥ 1/catchup_rate snaps the gun line in one step");
    }

    // The forget timer measures time since the barrel last FIRED, not time since a lock
    // was lost: stop restamping and the target unwinds to local forward exactly
    // forget_interval seconds later; keep restamping (as B5's fire call will) and it never does.
    internal static void AimAssistForgetTimer(TestContext ctx)
    {
        const float forgetInterval = 1.5f; // shipped sticky_bullet_forget_interval
        const float dt = 1f / 60f;
        var marker = new Vector3(0.5f, 0f, -0.8660254f); // 30° off forward, distinct from "forgotten"

        var slot = new GunAimSlot
        {
            Active = true,
            Smoothed = marker,
            Target = marker,
            LastUpdate = 0.0,
        };
        var slots = new[] { slot };
        double now = 0.0;
        int steps = Mathf.CeilToInt(forgetInterval / dt) + 2; // a couple past the threshold
        bool unwoundEarly = false;
        for (int i = 0; i < steps; i++)
        {
            now += dt;
            AimAssist.Tick(slots, now, dt, forgetInterval, 0f); // catchupRate 0 isolates the forget check
            if (now < forgetInterval && !slots[0].Target.IsEqualApprox(marker))
            {
                unwoundEarly = true;
            }
        }
        ctx.Check(!unwoundEarly, $"aim-assist forget: target holds until forget_interval elapses");
        ctx.Check(slots[0].Target.IsEqualApprox(AimAssist.LocalForward),
            $"aim-assist forget: target unwinds to local forward {forgetInterval}s after the last shot");

        var held = new GunAimSlot
        {
            Active = true,
            Smoothed = marker,
            Target = marker,
            LastUpdate = 0.0,
        };
        var heldSlots = new[] { held };
        now = 0.0;
        float sinceShot = 0f;
        float shotInterval = forgetInterval * 0.5f; // fires well inside the forget window
        for (int i = 0; i < steps * 2; i++)
        {
            now += dt;
            sinceShot += dt;
            if (sinceShot >= shotInterval)
            {
                heldSlots[0].LastUpdate = now; // a round goes out this frame (B5's restamp, simulated)
                sinceShot = 0f;
            }
            AimAssist.Tick(heldSlots, now, dt, forgetInterval, 0f);
        }
        ctx.Check(heldSlots[0].Target.IsEqualApprox(marker),
            $"aim-assist forget: continuous fire never lets the target unwind");
    }

    // Golden check: the keys B2/B4 consume parse off the real player.json and
    // weapons.json at their documented shipped values, not just their compiled-in defaults. The
    // dist_factor one matters most, it ships at 0.0 where the executable's compiled fallback is
    // 2.5e-4, so a reader that quietly failed to find the key would restore a distance term the
    // shipped data deliberately turns off.
    internal static void AimAssistShippedData(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        // Each field against its own record. A reader that missed the key would hold the compiled
        // fallback, which shows wherever the record authors anything else.
        var fields = new (string Key, float Field)[]
        {
            ("sticky_bullet_catchup_rate", stats.StickyBulletCatchupRate),
            ("sticky_bullet_forget_interval", stats.StickyBulletForgetInterval),
            ("sticky_bullet_dist_factor", stats.StickyBulletDistFactor),
            ("sticky_bullet_inaccuracy", Mathf.RadToDeg(stats.StickyBulletInaccuracy)),
        };
        foreach (var (key, field) in fields)
        {
            float? authored = SuiteConstants.PlayerGlobal(ctx.Zrdr, key);
            ctx.Check(authored is { } a && Mathf.IsEqualApprox(field, a, 1e-6f),
                $"{key} parses as player.json authors it ({authored?.ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture) ?? "absent"}): got {field:0.#####}");
        }
        if (!ctx.SyntheticData)
        {
            ctx.Check(Mathf.IsEqualApprox(5.0f, stats.StickyBulletCatchupRate),
                $"sticky_bullet_catchup_rate parses as the shipped 5.0");
            ctx.Check(Mathf.IsEqualApprox(1.5f, stats.StickyBulletForgetInterval),
                $"sticky_bullet_forget_interval parses as the shipped 1.5");
            ctx.Check(stats.StickyBulletDistFactor == 0f,
                $"sticky_bullet_dist_factor parses as the shipped 0.0 (compiled default 2.5e-4), so selection is purely most-aligned");
            ctx.Check(Mathf.IsEqualApprox(1.0f, Mathf.RadToDeg(stats.StickyBulletInaccuracy), 1e-4f),
                $"sticky_bullet_inaccuracy parses as the shipped 1.0 DEGREE, stored in radians as the original stores it");
        }

        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun && w.CannonSpread is > 0f);
        ctx.Check(gun != null, $"a gun ships CANNON_SPREAD, the assist's acceptance cone (BL-342 A1)");
        if (gun != null)
        {
            float spread = gun.CannonSpread!.Value;
            ctx.Check(Mathf.IsEqualApprox(AimAssist.WeaponConeCos(gun), Mathf.Cos(Mathf.DegToRad(spread))),
                $"{gun.Id}'s CANNON_SPREAD {spread:0.#} is the assist's cone half-angle in degrees: cos={AimAssist.WeaponConeCos(gun):0.000000}");
            if (!ctx.SyntheticData)
            {
                ctx.Check(Mathf.IsEqualApprox(6.0f, spread),
                    $"{gun.Id} ships CANNON_SPREAD 6.0, a 6° cone half-angle: cos={AimAssist.WeaponConeCos(gun):0.000000}");
            }
        }
    }

    // B3's constant-velocity intercept solver (AimAssist.TryIntercept): a
    // stationary target dead ahead solves to the plain displacement direction with t =
    // distance/speed; a crossing target's solved direction and t place the round at exactly the
    // target's projected position (self-consistency, not an independent re-derivation of the
    // quadratic); a target receding faster than the round returns no solution rather than a
    // bogus direction.
    internal static void AimAssistIntercept(TestContext ctx)
    {
        var muzzle = Vector3.Zero;
        const float speed = 300f;

        var deadAhead = new Vector3(0f, 0f, -100f);
        bool hit = AimAssist.TryIntercept(muzzle, speed, deadAhead, Vector3.Zero, out var aimDir, out float t);
        ctx.Check(hit, $"aim-assist intercept: a stationary target dead ahead solves");
        if (hit)
        {
            ctx.Check(aimDir.IsEqualApprox(deadAhead.Normalized()),
                $"aim-assist intercept: dead-ahead aim direction equals the displacement direction");
            ctx.Check(Mathf.IsEqualApprox(t, deadAhead.Length() / speed, 1e-4f),
                $"aim-assist intercept: dead-ahead t equals distance/speed");
        }

        var crossingPos = new Vector3(0f, 0f, -200f);
        var crossingRelVel = new Vector3(50f, 0f, 0f); // crosses left-to-right at 50 m/s
        hit = AimAssist.TryIntercept(muzzle, speed, crossingPos, crossingRelVel, out aimDir, out t);
        ctx.Check(hit, $"aim-assist intercept: a crossing target solves");
        if (hit)
        {
            var roundAt = muzzle + aimDir * speed * t;
            var targetAt = crossingPos + crossingRelVel * t;
            ctx.Check((roundAt - targetAt).Length() < 1e-2f,
                $"aim-assist intercept: the crossing target's solved direction and t meet at the same point");
            ctx.Check(!aimDir.IsEqualApprox(crossingPos.Normalized()),
                $"aim-assist intercept: a crossing target's aim leads it, not fired at its current position");
        }

        var recedingPos = new Vector3(0f, 0f, -100f);
        var recedingRelVel = new Vector3(0f, 0f, -500f); // outruns the 300 m/s round in a straight line
        hit = AimAssist.TryIntercept(muzzle, speed, recedingPos, recedingRelVel, out _, out _);
        ctx.Check(!hit, $"aim-assist intercept: a target outrunning the round has no solution");
    }

    // The B4 scan fixture's baseline context, see the ScanSpeed/ScanRange/ScanConeDeg constants.
    internal static AimScan MakeScan(float distFactor = 0f, object? self = null) => new()
    {
        MuzzlePosition = Vector3.Zero,
        ShooterVelocity = Vector3.Zero,
        Forward = Vector3.Forward,
        Team = AimAssist.TeamOfPilot(0),
        Speed = ScanSpeed,
        RangeSquared = ScanRange * ScanRange,
        ConeCos = Mathf.Cos(Mathf.DegToRad(ScanConeDeg)),
        DistFactor = distFactor,
        Self = self,
    };

    // A point `range` metres out, `offAxisDeg` off the shooter's nose in the XZ plane.
    internal static Vector3 ScanPoint(float range, float offAxisDeg)
    {
        float a = Mathf.DegToRad(offAxisDeg);
        return new Vector3(Mathf.Sin(a), 0f, -Mathf.Cos(a)) * range;
    }

    // B4's rejection gates, each proved able to fail: the same candidate that is accepted
    // on the baseline is rejected when exactly one thing changes. Covers the engine's order,
    // self, not live, same team (and either side unaffiliated), out of RANGE, outside the cone,
    // plus the per-target `+0x50` cone override, which nothing ships but which is ported
    // deliberately (Decision 2), and the turret pass, which exists and iterates nothing until M4
    // puts a list in it.
    internal static void AimAssistScanGates(TestContext ctx)
    {
        int enemy = AimAssist.TeamOfPilot(1);
        var deadAhead = ScanPoint(300f, 0f);
        var set = new AimCandidateSet();

        void Only(int team, bool live, Vector3 at, object? source = null,
            float cone = AimAssist.NoConeOverride)
        {
            set.Clear();
            set.AddVehicle(at, Vector3.Zero, team, live, source, cone);
        }

        Only(enemy, live: true, deadAhead);
        var scan = MakeScan();
        ctx.Check(AimAssist.Scan(scan, set, out var best) && best.Kind == AimTargetKind.Vehicle,
            $"aim-assist scan: baseline, a live enemy 300 m dead ahead is accepted");
        ctx.Check(best.Direction.IsEqualApprox(Vector3.Forward),
            $"aim-assist scan: a stationary target dead ahead scores on the plain nose direction");

        Only(AimAssist.TeamOfPilot(0), live: true, deadAhead);
        ctx.Check(!AimAssist.Scan(scan, set, out _), $"aim-assist scan: a SAME-team target is rejected");

        Only(AimAssist.NeutralTeam, live: true, deadAhead);
        ctx.Check(!AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: an unaffiliated (team 0) target is rejected, 0 is not a wildcard");

        Only(enemy, live: true, deadAhead);
        var neutralShooter = MakeScan();
        neutralShooter.Team = AimAssist.NeutralTeam;
        ctx.Check(!AimAssist.Scan(neutralShooter, set, out _),
            $"aim-assist scan: an unaffiliated SHOOTER snaps onto nothing, either side being 0 rejects the pair");

        Only(enemy, live: false, deadAhead);
        ctx.Check(!AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: a dead / not-yet-live target is rejected (the vtable +0x14 predicate)");

        var self = new object();
        Only(enemy, live: true, deadAhead, source: self);
        ctx.Check(!AimAssist.Scan(MakeScan(self: self), set, out _),
            $"aim-assist scan: the shooter never snaps onto itself");

        Only(enemy, live: true, ScanPoint(ScanRange - 100f, 0f));
        ctx.Check(AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: a target just inside RANGE ({ScanRange - 100f:0} m of {ScanRange:0} m) is accepted");
        Only(enemy, live: true, ScanPoint(ScanRange + 100f, 0f));
        ctx.Check(!AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: a target beyond RANGE ({ScanRange + 100f:0} m) is rejected");

        Only(enemy, live: true, ScanPoint(300f, ScanConeDeg - 0.5f));
        ctx.Check(AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: {ScanConeDeg - 0.5f:0.0}° off-axis, just INSIDE the {ScanConeDeg:0}° cone, is accepted");
        Only(enemy, live: true, ScanPoint(300f, ScanConeDeg + 0.5f));
        ctx.Check(!AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: {ScanConeDeg + 0.5f:0.0}° off-axis, just OUTSIDE it, is rejected");

        // The per-target override: the same off-cone geometry, accepted because the candidate
        // advertises a wider cone of its own (a half-angle in RADIANS, unlike the weapon's degrees).
        Only(enemy, live: true, ScanPoint(300f, ScanConeDeg + 0.5f), cone: Mathf.DegToRad(20f));
        ctx.Check(AimAssist.Scan(scan, set, out _),
            $"aim-assist scan: a target advertising a 20° cone (+0x50) is accepted where the weapon's {ScanConeDeg:0}° rejected it");

        // The turret pass: nothing in CSVM fills this list until M4, so the check that matters is
        // that the pass is wired, a turret put in it can win, and no code change is owed.
        set.Clear();
        set.AddTurret(deadAhead, Vector3.Zero, enemy, live: true, source: null);
        ctx.Check(AimAssist.Scan(scan, set, out best) && best.Kind == AimTargetKind.Turret,
            $"aim-assist scan: the turret pass exists and scores, M4 wires a list in, it does not re-derive this");
    }

    // Selection among survivors, on the shipped `dist_factor 0.0`: a distant
    // on-axis target outranks a near off-axis one at any range inside RANGE, because the distance
    // term is deleted outright. The contrast case runs the identical geometry at the executable's
    // compiled 2.5e-4 default and shows the winner FLIPS, so this is a measurement of the shipped
    // value, not of the arithmetic being insensitive to it.
    internal static void AimAssistSelection(TestContext ctx)
    {
        int enemy = AimAssist.TeamOfPilot(1);
        var far = new object();
        var near = new object();
        var set = new AimCandidateSet();
        set.AddVehicle(ScanPoint(900f, 0f), Vector3.Zero, enemy, live: true, far);
        set.AddVehicle(ScanPoint(100f, 5f), Vector3.Zero, enemy, live: true, near);

        ctx.Check(AimAssist.Scan(MakeScan(), set, out var best) && ReferenceEquals(best.Source, far),
            $"aim-assist selection: at the shipped dist_factor 0.0 a 900 m on-axis target beats a 100 m 5°-off one");
        ctx.Check(AimAssist.Scan(MakeScan(distFactor: 2.5e-4f), set, out best) && ReferenceEquals(best.Source, near),
            $"aim-assist selection: at the executable's 2.5e-4 default the same pair flips to the near one, the term is live, the shipped data turns it off");
    }

    // The rocket snap, on a live pool: a real proximity-fused round in flight is a
    // candidate, and it outranks the aircraft behind it. The ordnance list is a FILTER over the
    // rounds in flight, so this is the one B4 case that cannot be proved off-engine, and the gun
    // round fired alongside is the able-to-fail half: it is in the same pool, alive, and must NOT
    // be collected, since it carries no proximity fuse.
    internal static void AimAssistOrdnancePriority(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"weapon definitions");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        // Data-driven, not hardcoded ids: the fuse test IS the list membership rule, so the fixture
        // asserts its two halves off the data before relying on them.
        var fused = weapons.All.FirstOrDefault(w => w.DetonationDistance is > AimAssist.MinFuseDistance);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun && w.DetonationDistance is not > AimAssist.MinFuseDistance);
        ctx.Check(fused != null, $"a weapon ships DETONATION_DISTANCE > {AimAssist.MinFuseDistance:0.0} m, the assist's ordnance-list test");
        ctx.Check(gun != null, $"a gun ships no proximity fuse, so it is NOT ordnance the assist can snap onto");
        if (fused == null || gun == null)
            return;

        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);

            // The incoming round: on the shooter's nose axis 400 m out, flying straight back at it,
            // fired by player 1. The aircraft sits 800 m out and 3° off-axis, inside the cone, so
            // it is a genuine survivor the round has to outrank, not a candidate the gates drop.
            var incoming = ScanPoint(400f, 0f);
            live.Spawn(fused, new Transform3D(Basis.LookingAt(Vector3.Back, Vector3.Up), incoming),
                Vector3.Zero, shooterId: 1);
            live.Spawn(gun, new Transform3D(Basis.LookingAt(Vector3.Back, Vector3.Up), ScanPoint(380f, 0f)),
                Vector3.Zero, shooterId: 1);
            live.SimStep(1f / 60f);

            var set = new AimCandidateSet();
            live.CollectFusedOrdnance(set);
            ctx.Same(1, set.Ordnance.Count,
                $"the fused round is a candidate and the gun round in the same pool is not");

            var plane = new object();
            set.AddVehicle(ScanPoint(800f, 3f), Vector3.Zero, AimAssist.TeamOfPilot(1), live: true, plane);
            var scan = MakeScan();
            ctx.Check(AimAssist.Scan(scan, set, out var best), $"aim-assist ordnance: the scan finds a target");
            ctx.Check(best.Kind == AimTargetKind.Ordnance,
                $"aim-assist ordnance: the guns snap onto the incoming fused round, not the aircraft behind it (won={best.Kind} score={best.Score:0.0000})");

            // Able to fail the other way: drop the round out of the pool and the aircraft wins.
            live.Clear();
            set.Clear();
            live.CollectFusedOrdnance(set);
            set.AddVehicle(ScanPoint(800f, 3f), Vector3.Zero, AimAssist.TeamOfPilot(1), live: true, plane);
            ctx.Check(AimAssist.Scan(scan, set, out best) && best.Kind == AimTargetKind.Vehicle,
                $"aim-assist ordnance: with no round in flight the same aircraft wins, the snap was the round, not the ranking");
        }
        finally
        {
            pool?.Free();
            textures.Dispose();
        }
    }

    // B5's launch scatter (AimAssist.Scatter): every round lands inside the
    // cone, the polar angle is UNIFORM IN THE ANGLE rather than over the cone's solid angle (the
    // reflex port, and what `sqrt(rand)` cap sampling does, which would
    // pile shots at the rim), and the roll about the aim axis covers the full circle. The
    // able-to-fail control is the solid-angle sampling itself, computed alongside from the same
    // draws: it fails the flatness test this one passes.
    internal static void AimAssistScatter(TestContext ctx)
    {
        const int shots = 20000;
        const int bins = 5;
        float cone = Mathf.DegToRad(1f); // the shipped sticky_bullet_inaccuracy
        var rng = new RandomNumberGenerator { Seed = 20260813 };
        var aim = new Vector3(0.3f, -0.2f, -0.9f).Normalized(); // deliberately off every world axis
        var flat = new int[bins];
        var cap = new int[bins];
        var rollQuadrants = new int[4];
        float maxAngle = 0f;
        // A frame to measure the roll in: any two axes perpendicular to the aim direction.
        var right = aim.Cross(Vector3.Up).Normalized();
        var up = right.Cross(aim).Normalized();
        for (int i = 0; i < shots; i++)
        {
            var dir = AimAssist.Scatter(aim, cone, rng);
            float angle = aim.AngleTo(dir);
            maxAngle = Mathf.Max(maxAngle, angle);
            flat[Mathf.Min(bins - 1, (int)(angle / cone * bins))]++;
            // The same draw scored as a solid-angle sample would be: equal-AREA bands, which is
            // what "uniform over the cap" means. A flat-in-angle sample fills these unevenly.
            float band = 1f - Mathf.Cos(angle);
            float bandMax = 1f - Mathf.Cos(cone);
            cap[Mathf.Min(bins - 1, (int)(band / bandMax * bins))]++;
            var off = dir - aim * dir.Dot(aim);
            if (off.LengthSquared() > 0f)
            {
                float roll = Mathf.Atan2(off.Dot(up), off.Dot(right)) + Mathf.Pi;
                rollQuadrants[Mathf.Min(3, (int)(roll / Mathf.Tau * 4f))]++;
            }
        }
        ctx.Check(maxAngle <= cone + 1e-5f,
            $"aim-assist scatter: every round is inside the {Mathf.RadToDeg(cone):0.0}° cone (worst {Mathf.RadToDeg(maxAngle):0.000}°)");
        float lo = (float)flat[0] / shots * bins;
        float hi = (float)flat[bins - 1] / shots * bins;
        ctx.Check(lo is > 0.85f and < 1.15f && hi is > 0.85f and < 1.15f,
            $"aim-assist scatter: the polar angle is flat across [0,θ], innermost band {lo:0.00}× of even, outermost {hi:0.00}× (1.00 = flat)");
        float capLo = (float)cap[0] / shots * bins;
        ctx.Check(capLo > 1.5f,
            $"able to fail: scored as equal-AREA bands the same draws are anything but flat ({capLo:0.00}× in the innermost), a solid-angle port would have passed the check above and failed this one");
        int rollMin = Mathf.Min(Mathf.Min(rollQuadrants[0], rollQuadrants[1]), Mathf.Min(rollQuadrants[2], rollQuadrants[3]));
        ctx.Check(rollMin > shots / 4 * 9 / 10,
            $"aim-assist scatter: the roll about the aim axis covers the whole circle (thinnest quadrant {rollMin} of {shots / 4} even)");
    }

    // B5's fire-call step order (`FUN_004b6530`), which is asymmetric on purpose: the
    // scan updates the slot's TARGET, and what leaves the muzzle is the SMOOTHED direction from
    // previous frames. Run on a rolled plane basis, so a world/local mix-up cannot pass: the fired
    // direction must be the smoothed LOCAL vector rotated out to world (inside the scatter cone),
    // and the stored target must be the scan winner rotated INTO local. Firing this frame's scan
    // result instead would remove the lag entirely and read as an aimbot.
    internal static void AimAssistFireDirection(TestContext ctx)
    {
        var rng = new RandomNumberGenerator { Seed = 4242 };
        float cone = Mathf.DegToRad(1f);
        // A plane rolled 30° and yawed 40°, nothing lines up with the world axes.
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(40f)) * new Basis(Vector3.Forward, Mathf.DegToRad(30f));
        var nose = -basis.Z;
        var smoothedLocal = new Vector3(0.25f, 0.1f, -0.96f).Normalized(); // a gun line lagging off-centre
        var slots = new[]
        {
            new GunAimSlot { Active = true, Smoothed = smoothedLocal, Target = AimAssist.LocalForward, LastUpdate = 0.0 },
        };

        // A target 8° off the nose, well inside a 20° cone, stationary, its intercept direction is
        // just the displacement direction, so the expected local target is computable by hand.
        var muzzle = new Vector3(0f, 500f, 0f);
        var offAxis = (nose + basis.X * 0.14f).Normalized();
        var targetPos = muzzle + offAxis * 400f;
        var set = new AimCandidateSet();
        set.AddVehicle(targetPos, Vector3.Zero, AimAssist.TeamOfPilot(1), live: true, source: null);
        var scan = new AimScan
        {
            MuzzlePosition = muzzle,
            ShooterVelocity = Vector3.Zero,
            Forward = nose,
            Team = AimAssist.TeamOfPilot(0),
            Speed = ScanSpeed,
            RangeSquared = ScanRange * ScanRange,
            ConeCos = Mathf.Cos(Mathf.DegToRad(20f)),
            DistFactor = 0f,
            Self = null,
        };

        var fired = AimAssist.FireDirection(ref slots[0], scan, set, basis, now: 12.5, cone, rng, out var found, AimAssistLevel.Original);
        ctx.Check(found.Found, $"aim-assist fire: the scan found the off-axis target");
        var expectedFired = (basis * smoothedLocal).Normalized();
        ctx.Check(fired.AngleTo(expectedFired) <= cone + 1e-5f,
            $"aim-assist fire: the round leaves along the SMOOTHED line (off by {Mathf.RadToDeg(fired.AngleTo(expectedFired)):0.000}°, inside the {Mathf.RadToDeg(cone):0.0}° scatter), not this frame's scan result");
        ctx.Check(fired.AngleTo(offAxis) > cone,
            $"able to fail: the scan winner is {Mathf.RadToDeg(fired.AngleTo(offAxis)):0.0}° away from what was fired, so firing it instead would have been visible here");
        var expectedTarget = (basis.Transposed() * offAxis).Normalized();
        ctx.Check(slots[0].Target.Dot(expectedTarget) > 1f - 1e-3f,
            $"aim-assist fire: the winner is stored as the slot's plane-LOCAL target, ready for the next frame's catch-up");
        ctx.Check(slots[0].LastUpdate == 12.5,
            $"aim-assist fire: the shot restamps the slot, which is what makes the forget timer run from the last SHOT");

        // The two remake-only levels on the same geometry and the same lagging slot. Strong fires this
        // shot's own scan winner. Off fires the plane's nose and runs no scan, so the slot stands as it was.
        var strongSlot = new GunAimSlot { Active = true, Smoothed = smoothedLocal, Target = AimAssist.LocalForward, LastUpdate = 0.0 };
        var strong = AimAssist.FireDirection(ref strongSlot, scan, set, basis, now: 12.5, cone, rng, out found, AimAssistLevel.Strong);
        ctx.Check(found.Found && strong.AngleTo(offAxis) <= cone + 1e-5f && strong.AngleTo(expectedFired) > cone,
            $"aim-assist fire: Strong fires this shot's scan winner ({Mathf.RadToDeg(strong.AngleTo(offAxis)):0.000}° off it), not the smoothed line");
        var offSlot = new GunAimSlot { Active = true, Smoothed = smoothedLocal, Target = AimAssist.LocalForward, LastUpdate = 0.0 };
        var off = AimAssist.FireDirection(ref offSlot, scan, set, basis, now: 12.5, cone, rng, out found, AimAssistLevel.Off);
        ctx.Check(!found.Found && off.AngleTo(nose) <= cone + 1e-5f && off.AngleTo(offAxis) > cone && off.AngleTo(expectedFired) > cone,
            $"aim-assist fire: Off fires the plane's nose ({Mathf.RadToDeg(off.AngleTo(nose)):0.000}° off it, inside the scatter), neither the target nor the smoothed line");
        ctx.Check(offSlot.Target == AimAssist.LocalForward && offSlot.LastUpdate == 0.0,
            $"aim-assist fire: Off scans nothing, so the slot keeps its target and stamp");

        // No candidate at all: the target unwinds to the plane's own forward (local forward), which
        // is the engine's "no target found" seed, and the fired direction is unchanged.
        set.Clear();
        AimAssist.FireDirection(ref slots[0], scan, set, basis, now: 13.0, cone, rng, out found);
        ctx.Check(!found.Found && slots[0].Target.Dot(AimAssist.LocalForward) > 1f - 1e-4f,
            $"aim-assist fire: with nothing to snap onto the slot's target is seeded with the plane's own forward axis");
    }

    // Loadout.ForRig against all 11 player airframes, 4 gun groups
    // covering every `firepointN` the rig actually carries (the Kestrel's odd 7th), one
    // hardpoint per `pylonN`, no marker bound to two groups, and every synthesized group
    // fireable even where stock marks the slot a turret.
    [Suite("loadout-forrig", "Loadout.ForRig covers every firepoint/pylon on all 11 airframes, seeded from stock")]
    internal static void LoadoutForRig(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        ctx.RequirePlane(MarkerRig.PlayerAirframes.Select(a => a.Model).ToArray());

        var planesGamez = ctx.Planes;
        var weapons = WeaponDefs.Load(ctx.Zrdr, ctx.Data.Messages);
        var stock = StockLoadouts.Load();
        var textures = new TextureArchive(texturesPath);
        try
        {
            foreach (var (model, display) in MarkerRig.PlayerAirframes)
            {
                var rig = MarkerRig.Extract(planesGamez, model);
                ctx.Check(rig != null, $"{display}: marker rig extracted");
                if (rig == null)
                {
                    continue;
                }
                LoadoutDef? stockDef = null;
                foreach (var d in stock.All.Values)
                {
                    if (d.Model == model)
                    {
                        stockDef = d;
                        break;
                    }
                }

                Node3D? plane = null;
                try
                {
                    plane = new PlaneBuilder(planesGamez, textures).Build(model);
                    ctx.Host.AddChild(plane);
                    var loadout = Loadout.ForRig(plane, weapons, stockDef);
                    ctx.Same(4, loadout.Guns.Count, $"{display}: gun groups synthesized");

                    var bound = new HashSet<string>();
                    bool boundTwice = false;
                    foreach (var g in loadout.Guns)
                    {
                        ctx.Check(!g.IsTurret, $"{display}: slot {g.Slot} fireable in the lab (never inert)");
                        foreach (var m in g.Muzzles)
                        {
                            string name = m.HasMeta(AnimRuntime.NameMeta)
                                ? m.GetMeta(AnimRuntime.NameMeta).AsString() : m.Name;
                            if (!bound.Add(name))
                            {
                                boundTwice = true;
                            }
                        }
                    }
                    ctx.Check(!boundTwice, $"{display}: no firepoint bound to two groups");

                    int rigFirepoints = 0, rigPylons = 0;
                    foreach (var m in rig.Markers)
                    {
                        if (m.Kind == MarkerRig.MarkerKind.Firepoint)
                        {
                            rigFirepoints++;
                        }
                        else if (m.Kind == MarkerRig.MarkerKind.Pylon)
                        {
                            rigPylons++;
                        }
                    }
                    ctx.Same(rigFirepoints, bound.Count, $"{display}: every rig firepoint covered");
                    ctx.Same(rigPylons, loadout.Hardpoints.Count, $"{display}: one hardpoint per pylon");
                }
                finally
                {
                    plane?.Free();
                }
            }
        }
        finally
        {
            textures.Dispose();
        }
    }

    // The fly-mode damage-trail regression: Godot's TopLevel toggle PRESERVES the node's global
    // transform, so a trail emitter parented under a flying plane kept the plane's attitude as its
    // basis and every world-space puff was yawed around the world origin. Invisible at the identity
    // -Z heading, which is why the parked viewer and every scripted dive looked fine. The suite feeds
    // a trail under a carrier at the C1 spawn pose and asserts the emitter re-anchored to identity.
    [Suite("trail-world-anchor",
        "a trail emitter under a rotated carrier anchors at world identity and drops puffs where it is fed")]
    internal static void TrailWorldAnchor(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        ctx.RequireZrdrEntry(ctx.Zrdr, "pufftrails.json");
        var textures = new TextureArchive(texturesPath);
        Node3D? carrier = null;
        try
        {
            // A flying plane stand-in: the C1 default spawn's pose (heading well off -Z, 9 km
            // from the world origin), the exact conditions that made the bug invisible to every
            // earlier -Z-heading check.
            var pose = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(132f)),
                new Vector3(-7065f, 326f, -5519f));
            carrier = new Node3D();
            ctx.Host.AddChild(carrier);
            carrier.GlobalTransform = pose;

            var trail = Effects.Puffer.MakePuffer(ctx.Zrdr, textures, carrier, "pufftrails.json", "firepuffer");
            ctx.Check(trail != null, $"dense_firetrail firepuffer builds from pufftrails.json");
            if (trail == null)
                return;

            var a = pose.Origin;
            var b = a + new Vector3(3f, 0f, -2f); // several DISTANCE_INTERVALs of motion
            trail.Emit(a, pose.Basis, 0f);
            trail.Emit(b, pose.Basis, 0f);
            ctx.Check(trail.LiveCount > 0, $"puffs spawned over {a.DistanceTo(b):0.0} m of motion live={trail.LiveCount}");
            ctx.Check(trail.GlobalTransform.Basis.IsEqualApprox(Basis.Identity),
                $"emitter basis is world identity under the rotated carrier basis={trail.GlobalTransform.Basis}");
            ctx.Check(trail.GlobalTransform.Origin.IsEqualApprox(Vector3.Zero),
                $"emitter origin is the world origin origin={trail.GlobalTransform.Origin}");

            // One manual tick lands the CPU particles in the MultiMesh buffer; the rendered
            // instance must sit on the fed segment (walk-back spawning plus deviation jitter
            // keeps every puff within an interval of it), not rotated kilometres away.
            trail._Process(1.0 / 60.0);
            var mmi = trail.GetChildren().OfType<MultiMeshInstance3D>().FirstOrDefault();
            ctx.Check(mmi != null, $"trail emitter carries a MultiMeshInstance3D");
            if (mmi != null)
            {
                var inst = (mmi.GlobalTransform * mmi.Multimesh.GetInstanceTransform(0)).Origin;
                float offSegment = inst.DistanceTo(a) + inst.DistanceTo(b) - a.DistanceTo(b);
                ctx.Check(offSegment < 1f,
                    $"first rendered puff sits on the fed segment inst=({inst.X:0.0},{inst.Y:0.0},{inst.Z:0.0}) off={offSegment:0.00} m");
            }
        }
        finally
        {
            carrier?.Free();
            textures.Dispose();
        }
    }

    // The muzzle flash's own anchoring, in the two halves that decide it. The placement half is
    // measured here: the quad's pinned corner against the muzzle node's live pose. It is measured
    // over the frames the flash is drawn while the aeroplane flies on. The ORDER half cannot be
    // measured by a hand-stepped harness, which poses the carrier before it draws. The pool's draw
    // priority is asserted instead. At the default priority the pool draws before the flight rigs
    // write this frame's interpolated pose, leaving every effect a frame astern of the gun.
    [Suite("muzzle-flash-rides-muzzle",
        "the flash quads and the shot light sit on the firing muzzle on every drawn frame of their life while the aeroplane flies on, and the pool draws after the flight rigs rather than before them")]
    internal static void MuzzleFlashRidesMuzzle(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun);
        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        Node3D? carrier = null;
        try
        {
            ctx.Check(gun != null, $"a gun weapon loaded from the catalogue");
            if (gun == null)
            {
                return;
            }
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            ctx.Check(live.ProcessPriority > 0,
                $"the pool draws after the default-priority flight rigs priority={live.ProcessPriority}");

            // The C1 spawn's pose: heading well off -Z and 9 km from the world origin. A basis
            // dropped anywhere in the chain then shows up as metres rather than as rounding.
            var attitude = new Basis(Vector3.Up, Mathf.DegToRad(132f));
            var start = new Vector3(-7065f, 326f, -5519f);
            carrier = new Node3D();
            ctx.Host.AddChild(carrier);
            carrier.GlobalTransform = new Transform3D(attitude, start);
            var muzzle = new Node3D();
            muzzle.SetMeta(AnimRuntime.NameMeta, "muzzle");
            carrier.AddChild(muzzle);
            muzzle.Position = new Vector3(2.4f, -0.3f, -3.1f);   // a wing gun, off all three axes

            // One frame of level flight at 100 m/s, the speed the gap was reported at.
            const float Dt = 1f / 60f;
            var step = -attitude.Z * (100f * Dt);
            live.Spawn(gun, muzzle.GlobalTransform, Vector3.Zero, shooterId: 0, muzzleAnchor: muzzle);

            for (int frame = 1; frame <= 2; frame++)
            {
                carrier.GlobalTransform = new Transform3D(attitude, start + (step * frame));
                live._Process(Dt);
                var at = muzzle.GlobalPosition;
                int drawn = 0;
                float worst = 0f;
                foreach (var pinned in live.DrawnMuzzleFlashAnchors())
                {
                    drawn++;
                    worst = Mathf.Max(worst, pinned.DistanceTo(at));
                }
                float flown = step.Length() * frame;
                ctx.Same(3, drawn, $"drawn frame {frame}: the flash triad is on screen");
                ctx.Check(worst < 0.01f,
                    $"drawn frame {frame}: flash-to-muzzle gap {worst:0.00} m after {flown:0.0} m of flight");
                float lightGap = 0f;
                int lights = 0;
                foreach (var (position, _, _, _) in live.ActiveMuzzleLights())
                {
                    lights++;
                    lightGap = Mathf.Max(lightGap,
                        position.DistanceTo(at + (attitude * new Vector3(0f, -0.2f, -1.0f))));
                }
                ctx.Check(lights > 0, $"drawn frame {frame}: the shot light is lit count={lights}");
                ctx.Check(lightGap < 0.01f,
                    $"drawn frame {frame}: shot light to its effects-root offset {lightGap:0.00} m");
                live.SimStep(Dt);
            }
        }
        finally
        {
            pool?.Free();
            carrier?.Free();
            textures.Dispose();
        }
    }

    // The Cockpit view's rule is per shooter, not per session. The pilot in the canopy
    // draws no flash on their own guns, and an aeroplane ahead of them still does. The shot light
    // that lights the interior fires either way.
    [Suite("muzzle-flash-cockpit-hidden",
        "a pilot flying the Cockpit view draws no muzzle flash quads from their own guns while the shot light still fires, and another shooter's flash is untouched")]
    internal static void MuzzleFlashCockpitHidden(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var gun = weapons.All.FirstOrDefault(w => w.IsGun);
        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        try
        {
            ctx.Check(gun != null, $"a gun weapon loaded from the catalogue");
            if (gun == null)
            {
                return;
            }
            // Player 1 sits in the cockpit, player 2 does not. Nose is deliberately not covered,
            // so a nose-view pilot reads false here exactly as an external one does.
            var live = new ProjectilePool(textures, null, null) { CockpitViewOfPilot = id => id == 0 };
            pool = live;
            ctx.Host.AddChild(live);
            var muzzle = new Transform3D(Basis.Identity, new Vector3(-7065f, 326f, -5519f));

            live.Spawn(gun, muzzle, Vector3.Zero, shooterId: 0);
            live._Process(1f / 60f);
            ctx.Same(0, live.DrawnMuzzleFlashAnchors().Count(),
                $"the cockpit pilot's own shot draws no flash quad");
            ctx.Check(live.ActiveMuzzleLights().Any(), $"…and its shot light still fires");

            live.Spawn(gun, muzzle, Vector3.Zero, shooterId: 1);
            live._Process(1f / 60f);
            ctx.Same(3, live.DrawnMuzzleFlashAnchors().Count(),
                $"the other pilot's shot keeps its triad");
        }
        finally
        {
            pool?.Free();
            textures.Dispose();
        }
    }

    [Suite("muzzle-light-first-person-point-term",
        "in original mode a first-person shot's bigmuzzle_lt/muzzle_lt pair reaches the bound WorldLights set with its authored near/far and colour and lights no omni, while an unbound pool keeps the omni pair, each at its pair's half-weight range with no inverse-distance term")]
    internal static void MuzzleLightFirstPersonPointTerm(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var gun = WeaponDefs.Load(ctx.Zrdr, null).All.FirstOrDefault(w => w.IsGun);
        var textures = new TextureArchive(texturesPath);
        var pools = new List<ProjectilePool>();
        try
        {
            ctx.Check(gun != null, $"a gun weapon loaded from the catalogue");
            if (gun == null)
                return;
            var muzzle = new Transform3D(Basis.Identity, new Vector3(-7065f, 326f, -5519f));
            ProjectilePool Fire(WorldLights? lights)
            {
                var p = new ProjectilePool(textures, null, null) { FirstPersonView = () => true };
                pools.Add(p);
                ctx.Host.AddChild(p);
                if (lights != null)
                    p.BindPointLights(lights);
                p.Spawn(gun, muzzle, Vector3.Zero, shooterId: 0);
                p._Process(1f / 60f);
                return p;
            }

            var set = new WorldLights();
            var bound = Fire(set);
            ctx.Same(0, bound.ActiveMuzzleLights().Count(), $"the bound pool lights no omni");
            var pending = bound.PendingPointFlashes().OrderByDescending(f => f.Far).ToList();
            ctx.Same(2, pending.Count, $"the shot holds the first-person pair for the point term");
            if (pending.Count == 2)
            {
                ctx.Check(pending[0].Near == 13.5f && pending[0].Far == 21.25f
                          && pending[0].Color == new Color(0.88f, 0.78f, 0.36f),
                    $"bigmuzzle_lt keeps its authored 13.5/21.25 and colour: {pending[0]}");
                ctx.Check(pending[1].Near == 12.9f && pending[1].Far == 18.25f
                          && pending[1].Color == new Color(0.93f, 0.78f, 0.36f),
                    $"muzzle_lt keeps its authored 12.9/18.25 and colour: {pending[1]}");
            }
            set.Begin();
            set.Commit(new[] { muzzle.Origin });
            ctx.Same(2, set.CommittedPositions.Count, $"the commit carries the pair");
            ctx.Check(pending.All(f => set.CommittedPositions.Contains(f.Position)),
                $"…at the positions the shot queued");

            var unbound = Fire(null);
            ctx.Same(2, unbound.ActiveMuzzleLights().Count(),
                $"ABLE-TO-FAIL CONTROL: with no point set bound the pair falls back to two omnis");
            ctx.Same(0, unbound.PendingPointFlashes().Count(), $"…and queues nothing");
            var omniRanges = unbound.GetChildren().OfType<OmniLight3D>().Where(o => o.Visible)
                .Select(o => (o.OmniRange, o.OmniAttenuation)).OrderByDescending(o => o.OmniRange).ToList();
            ctx.Check(omniRanges.Count == 2
                      && Mathf.IsEqualApprox(omniRanges[0].OmniRange, WorldLights.OmniRange(13.5f, 21.25f))
                      && Mathf.IsEqualApprox(omniRanges[1].OmniRange, WorldLights.OmniRange(12.9f, 18.25f))
                      && omniRanges.All(o => o.OmniAttenuation == WorldLights.OmniAttenuation),
                $"each omni takes its pair's half-weight range and no inverse-distance term: {string.Join(", ", omniRanges)}");
        }
        finally
        {
            foreach (var p in pools)
                p.Free();
            textures.Dispose();
        }
    }

    // Under Enhanced a round in flight lights the world set, a tracer in its streak's colour and a rocket
    // motor in red. A tracer waits until it is TracerGlowStart ahead of its shooter, past its glow's reach
    // in a cloud. A burst then never lights the cloud the shooter sits in. Original lights no round at all.
    [Suite("in-flight-round-lights",
        "under Enhanced a rocket lights the bound world set in red once it leaves the launcher, none at launch, and a gun round only once it flies TracerGlowStart ahead of its moving shooter, which is past its glow's reach in a cloud; the drifting rear flash lights none, and in Original no round does")]
    internal static void InFlightRoundLights(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null).All;
        var gun = weapons.FirstOrDefault(w => w.IsGun);
        var rocket = weapons.FirstOrDefault(w => w.Id == "wep_06");
        var flare = weapons.FirstOrDefault(w => w.Id == "wep_15");
        var textures = new TextureArchive(texturesPath);
        bool wasEnhanced = GraphicsMode.Enhanced;
        var pools = new List<ProjectilePool>();
        try
        {
            ctx.Check(gun != null && rocket != null && flare != null, $"a gun, wep_06 and wep_15 loaded from the catalogue");
            if (gun == null || rocket == null || flare == null)
                return;
            var muzzle = new Transform3D(Basis.Identity, new Vector3(-7065f, 326f, -5519f));
            List<Color> Committed(bool enhanced, int steps, params WeaponDef[] fired)
            {
                GraphicsMode.Set(enhanced);
                var set = new WorldLights();
                var p = new ProjectilePool(textures, null, null) { FirstPersonView = () => false };
                pools.Add(p);
                ctx.Host.AddChild(p);
                p.BindPointLights(set);
                foreach (var w in fired)
                    p.Spawn(w, muzzle, Vector3.Zero, shooterId: 0);
                for (int s = 0; s < steps; s++)
                    p.SimStep(1f / 60f);
                set.Begin();
                set.Commit(new[] { muzzle.Origin });
                var factors = set.CommittedFactors.ToList();
                set.Dispose();
                return factors;
            }

            // A rocket's light fades in over its first RocketGlowFar metres, so a flak gun is not flooded red.
            ctx.Same(0, Committed(true, 0, gun, rocket, flare).Count, $"Enhanced at launch: the rocket, the gun round and the rear flash light nothing yet");
            var lit = Committed(true, 10, rocket);
            ctx.Same(1, lit.Count, $"Enhanced, a sixth of a second out: the rocket lights the set: {string.Join(", ", lit)}");
            ctx.Same(1, lit.Count(c => c.G < 0.5f * c.R && c.B < 0.5f * c.R), $"Enhanced: that light is the rocket motor's red");
            ctx.Same(0, Committed(true, 10, flare).Count, $"Enhanced: the rear flash alone submits nothing");
            ctx.Same(0, Committed(false, 10, rocket).Count, $"Original: a rocket in flight submits no light");

            float reach = VolumetricClouds.UniformDefaults["point_reach"];
            ctx.Check(ProjectilePool.TracerGlowStart >= ProjectilePool.TracerGlowFar * reach,
                $"the start distance {ProjectilePool.TracerGlowStart} m is past a round's glow in a cloud, {ProjectilePool.TracerGlowFar} m far times point_reach {reach}");
            var burst = BurstLights(ctx, textures, pools, gun, muzzle, enhanced: true);
            ctx.Note($"Enhanced burst: {burst.Lit} round light(s) over its frames, the nearest {burst.Nearest:0.#} m from the shooter");
            ctx.Check(burst.Lit > 0, $"Enhanced: the burst's rounds light the set once they are out ({burst.Lit})");
            ctx.Check(burst.Nearest >= ProjectilePool.TracerGlowStart - 0.5f,
                $"Enhanced: no round light stands nearer the moving shooter than the start distance ({burst.Nearest:0.##} m)");
        }
        finally
        {
            GraphicsMode.Set(wasEnhanced);
            foreach (var p in pools)
                p.Free();
            textures.Dispose();
        }
    }

    // Reduce Flashing keeps every light that flashes with gunfire dark, in both presentations. That is
    // the muzzle flash (omni or point term), every round in flight and a gun hit's authored light. A light
    // that is not a gun's, the burst's authored he_light, stays lit beside it.
    [Suite("reduce-flashing",
        "with Reduce Flashing on, a shot lights no muzzle omni and holds no point flash in either presentation, a burst's rounds light nothing under Enhanced, and a gun hit's gunhit_lt is not submitted while another effect light is; with it off each of them lights")]
    internal static void ReduceFlashing(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null).All;
        var gun = weapons.FirstOrDefault(w => w.IsGun);
        var textures = new TextureArchive(texturesPath);
        bool wasEnhanced = GraphicsMode.Enhanced;
        var context = new SettingContext(true, wasEnhanced, 1);
        var pools = new List<ProjectilePool>();
        var host = new Node3D { Name = "gun_hit_host" };
        ctx.Host.AddChild(host);
        try
        {
            ctx.Check(gun != null, $"a gun loaded from the catalogue");
            if (gun == null)
                return;
            var muzzle = new Transform3D(Basis.Identity, new Vector3(-7065f, 326f, -5519f));
            foreach (bool reduced in new[] { false, true })
            {
                ReduceFlashingSetting.Lookup.ResolveFrom(reduced ? ReduceFlashingSetting.On : null, null, context);
                string state = reduced ? "on" : "off (ABLE-TO-FAIL CONTROL)";
                int lights = reduced ? 0 : 1;
                foreach (bool enhanced in new[] { false, true })
                {
                    GraphicsMode.Set(enhanced);
                    string mode = enhanced ? "Enhanced" : "Original";
                    var set = new WorldLights();
                    foreach (bool firstPerson in new[] { false, true })
                    {
                        var p = new ProjectilePool(textures, null, null) { FirstPersonView = () => firstPerson };
                        pools.Add(p);
                        ctx.Host.AddChild(p);
                        p.BindPointLights(set);
                        p.Spawn(gun, muzzle, Vector3.Zero, shooterId: 0);
                        int held = p.ActiveMuzzleLights().Count() + p.PendingPointFlashes().Count() + p.PendingAircraftFlashes().Count();
                        int authored = firstPerson ? 2 : 1;
                        ctx.Same(lights * authored, held, $"Reduce Flashing {state}, {mode}, {(firstPerson ? "first" : "third")} person: the shot's muzzle lights");
                    }
                    set.Dispose();
                }

                var burst = BurstLights(ctx, textures, pools, gun, muzzle, enhanced: true);
                ctx.Check(reduced ? burst.Lit == 0 : burst.Lit > 0, $"Reduce Flashing {state}, Enhanced: the burst's round lights ({burst.Lit})");
                ctx.Same(1 + lights, GunHitLightsCommitted(host), $"Reduce Flashing {state}: the effect lights committed beside a gun hit's gunhit_lt");
            }
        }
        finally
        {
            ReduceFlashingSetting.Lookup.ResolveFrom(null, null, context);
            GraphicsMode.Set(wasEnhanced);
            foreach (var p in pools)
                p.Free();
            host.Free();
            textures.Dispose();
        }
    }

    // A third-person shot light reaches a plane the original's way in both modes. Original takes the
    // world set's point term, Enhanced the aircraft's own set. Neither lights an omni, whose N.L leaves
    // the Warhawk's hull unlit. Every shot keeps one authored pair whole.
    [Suite("muzzle-light-third-person-point-term",
        "a third-person shot light joins the world point set in Original and the aircraft set in Enhanced with no omni, always at one of the three authored near/far pairs, the Enhanced aircraft shader reads the aircraft set as emission, and an unbound pool keeps the omni")]
    internal static void MuzzleLightThirdPersonPointTerm(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var gun = WeaponDefs.Load(ctx.Zrdr, null).All.FirstOrDefault(w => w.IsGun);
        var textures = new TextureArchive(texturesPath);
        bool wasEnhanced = GraphicsMode.Enhanced;
        var pools = new List<ProjectilePool>();
        var set = new WorldLights();
        try
        {
            ctx.Check(gun != null, $"a gun weapon loaded from the catalogue");
            if (gun == null)
                return;
            var muzzle = new Transform3D(Basis.Identity, new Vector3(-7065f, 326f, -5519f));
            ProjectilePool Pool(bool bind)
            {
                var p = new ProjectilePool(textures, null, null) { FirstPersonView = () => false };
                pools.Add(p);
                ctx.Host.AddChild(p);
                if (bind)
                    p.BindPointLights(set);
                return p;
            }

            var authored = new[] { (1.0f, 2.0f), (1.25f, 3.25f), (2.0f, 3.75f) };
            foreach (bool enhanced in new[] { false, true })
            {
                GraphicsMode.Set(enhanced);
                string mode = enhanced ? "Enhanced" : "Original";
                var bound = Pool(bind: true);
                var seen = new HashSet<(float, float)>();
                bool allAuthored = true;
                for (int shot = 0; shot < 60; shot++)
                {
                    bound.Spawn(gun, muzzle, Vector3.Zero, shooterId: 0);
                    var held = (enhanced ? bound.PendingAircraftFlashes() : bound.PendingPointFlashes()).ToList();
                    foreach (var f in held)
                    {
                        seen.Add((f.Near, f.Far));
                        allAuthored &= authored.Contains((f.Near, f.Far));
                    }
                    if (shot == 0)
                    {
                        ctx.Same(1, held.Count, $"{mode}: the shot holds one light for its set");
                        ctx.Same(0, (enhanced ? bound.PendingPointFlashes() : bound.PendingAircraftFlashes()).Count(),
                            $"{mode}: and nothing for the other set");
                        ctx.Same(0, bound.ActiveMuzzleLights().Count(), $"{mode}: and lights no omni");
                        bound._Process(1f / 60f);
                        if (enhanced)
                        {
                            var committed = bound.AircraftLights?.CommittedPositions ?? new List<Vector3>();
                            ctx.Check(committed.Count == 1 && held.Count == 1 && committed[0] == held[0].Position,
                                $"{mode}: the pool commits it to the aircraft set at the queued position ({committed.Count})");
                        }
                        else
                        {
                            set.Begin();
                            set.Commit(new[] { muzzle.Origin });
                            ctx.Check(set.CommittedPositions.Count == 1 && held.Count == 1 && set.CommittedPositions[0] == held[0].Position,
                                $"{mode}: the world set carries it at the queued position ({set.CommittedPositions.Count})");
                        }
                    }
                    bound.Clear();
                }
                ctx.Check(allAuthored && seen.Count == 3,
                    $"{mode}: 60 shots keep the authored pairs whole and reach all three: {string.Join(", ", seen)}");
            }

            GraphicsMode.Set(true);
            string enhancedCode = SceneBuilder.AircraftShaderCode();
            ctx.Check(enhancedCode.Contains("csky_aircraft_point_light(", System.StringComparison.Ordinal)
                      && enhancedCode.Contains("EMISSION += csky_srgb_to_linear(v_aircraft_point)", System.StringComparison.Ordinal)
                      && !enhancedCode.Contains("csky_point_light(", System.StringComparison.Ordinal),
                $"the Enhanced aircraft shader reads the aircraft set as emission and not the world set");
            ctx.Check(enhancedCode.Contains($"EMISSION = ALBEDO * {WeatherRig.GiAmbientFillParam};", System.StringComparison.Ordinal),
                $"the Enhanced aircraft shader takes SDFGI's ambient floor as the world does, or a plane draws black beside CM08's zeppelin under GI");
            GraphicsMode.Set(false);
            string originalCode = SceneBuilder.AircraftShaderCode();
            ctx.Check(originalCode.Contains("csky_point_light(", System.StringComparison.Ordinal)
                      && !originalCode.Contains("csky_aircraft_point_light(", System.StringComparison.Ordinal),
                $"the Original aircraft shader keeps the world set's point term alone");

            var unbound = Pool(bind: false);
            unbound.Spawn(gun, muzzle, Vector3.Zero, shooterId: 0);
            ctx.Same(1, unbound.ActiveMuzzleLights().Count(),
                $"ABLE-TO-FAIL CONTROL: with no point set bound the flash falls back to one omni");
        }
        finally
        {
            foreach (var p in pools)
                p.Free();
            set.Dispose();
            textures.Dispose();
            GraphicsMode.Set(wasEnhanced);
        }
    }

    // Trail-world-anchor's own shape, for a death fire: PUFFER_STATE anchored on
    // TurretController.Site, the node a real destroy sequence targets. Site sits under a carrier
    // posed off-axis and translated between two ticks, the ZeppelinRuntime.Place shape (a plain
    // GlobalTransform write on the hull root, propagated by the scene tree), and the emitter must
    // follow rather than hold the pose it started at. The no-GPU CountingEmitterFactory lets the
    // assertion read EmitterDirector.Tick's own fed position instead of a MultiMesh buffer.
    [Suite("turret-death-effect-world-anchor",
        "a carried turret's death fire, anchored on TurretController.Site under a moving/rotating hull, follows the hull between ticks rather than freezing at the pose it started at (BL-514)")]
    internal static void TurretDeathEffectWorldAnchor(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var turretDefs = TurretDefs.Load(ctx.Zrdr);
        ProjectilePool? pool = null;
        Node3D? carrier = null;
        AnimRuntime? runtime = null;
        try
        {
            var live = new ProjectilePool(null!, null, null);
            pool = live;

            // The carrier: a moving hull section, posed off-axis first (the exact pose that hid
            // the original trail-world-anchor bug) and translated on the second tick, the
            // zeppelin's own Motion.Step / ZeppelinRuntime.Place shape, minus the AI-net plumbing.
            var poseA = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(132f)),
                new Vector3(-7065f, 326f, -5519f));
            carrier = new Node3D();
            ctx.Host.AddChild(carrier);
            carrier.GlobalTransform = poseA;

            var siteNode = new Node3D { Name = "test_turret_site" };
            carrier.AddChild(siteNode);
            var pitchNode = new Node3D();
            pitchNode.SetMeta(AnimRuntime.NameMeta, "pitch");
            siteNode.AddChild(pitchNode);
            var muzzleNode = new Node3D();
            muzzleNode.SetMeta(AnimRuntime.NameMeta, "muzzle");
            siteNode.AddChild(muzzleNode);

            var emplacementDef = turretDefs.All.First(d => !d.Carried);
            emplacementDef.YawNode = null;
            emplacementDef.PitchNode = "pitch";
            emplacementDef.Firepoints = new[] { "muzzle" };
            emplacementDef.HealthyNode = null;
            emplacementDef.NodePatterns = new List<IReadOnlyList<string>>
            {
                new List<string> { "test_turret_site" },
            };
            var emplacements = TurretController.BuildEmplacements(turretDefs, weapons,
                (name, _) => name == "test_turret_site"
                    ? new[] { siteNode }
                    : System.Array.Empty<Node3D>(),
                live);
            ctx.Check(emplacements.Length == 1 && ReferenceEquals(emplacements[0].Site, siteNode),
                $"the carried-on-a-hull turret resolves its own Site node count={emplacements.Length}");
            if (emplacements.Length != 1)
            {
                return;
            }

            var factory = new CountingEmitterFactory();
            runtime = new AnimRuntime(AnimRuntime.NewTemplateStage(placesCalled: false))
            {
                EmitterFactory = factory,
            };
            var deathDef = new AnimDefinition { Name = "test_turret_death" };
            var site = emplacements[0].Site!;
            runtime.Emitters.Assert("deathfire", site, deathDef, site, new AnimData(new()));
            ctx.Check(factory.Built.Count == 1, $"the death fire asserts one emitter built={factory.Built.Count}");
            if (factory.Built.Count != 1)
            {
                return;
            }
            var emitter = factory.Built[0];

            runtime.Emitters.Tick(0.1f);
            var atSite = site.GlobalPosition;
            ctx.Check(emitter.LastPos.IsEqualApprox(atSite),
                $"first tick lands on the site's pose fed=({emitter.LastPos.X:0},{emitter.LastPos.Y:0},{emitter.LastPos.Z:0}) site=({atSite.X:0},{atSite.Y:0},{atSite.Z:0})");

            // The zeppelin moves on: a fresh translate+yaw on the SAME hull root, exactly what
            // ZeppelinRuntime.Place writes every sim step while the turret it carries burns.
            var poseB = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(150f)),
                poseA.Origin + new Vector3(400f, 0f, -300f));
            carrier.GlobalTransform = poseB;
            runtime.Emitters.Tick(0.1f);
            var atSiteMoved = site.GlobalPosition;
            ctx.Check(!atSiteMoved.IsEqualApprox(atSite),
                $"the carrier actually moved between ticks (test sanity) moved=({atSiteMoved.X:0},{atSiteMoved.Y:0},{atSiteMoved.Z:0})");
            ctx.Check(emitter.LastPos.IsEqualApprox(atSiteMoved),
                $"the death fire rides the hull, not the position it started at, fed=({emitter.LastPos.X:0},{emitter.LastPos.Y:0},{emitter.LastPos.Z:0}) site now=({atSiteMoved.X:0},{atSiteMoved.Y:0},{atSiteMoved.Z:0})");
        }
        finally
        {
            runtime?.Free();
            pool?.Free();
            carrier?.Free();
        }
    }

    // The ROUTED half of a carried turret's death, which turret-death-effect-world-anchor does not
    // reach: the ring's destroy def calls large_30sec_fire WITH_NODE doublecannon4, and in play that
    // call leaves the world runtime through ExternalEffect for a staged fire_here copy the effects
    // runtime TopLevel-places. A real C1/M04 piratezep ring is killed with the hand-off wired to a
    // real effects stage, the hull is moved as ZeppelinRuntime.Place moves it, and the emitter's fed
    // position is read against the ring's live pose: the fire must move by the ring's displacement.
    [Suite("turret-death-fire-follows-hull",
        "a zeppelin gun ring's death fire, routed WITH_NODE to the world-effects stage, moves with the ring as the hull flies on instead of holding the point it was placed at")]
    internal static void TurretDeathFireFollowsHull(TestContext ctx)
    {
        ctx.WithWorld("C1", collision: false, mission: "M04", world =>
        {
            var runtime = world.Runtime;
            var host = runtime.FindNodes("piratezep").FirstOrDefault();
            var ring = host == null ? null : runtime.FindNodes("doublecannon4", host).FirstOrDefault();
            ctx.Check(host != null && ring != null, $"piratezep and its doublecannon4 ring resolve in the M04 world");
            if (host == null || ring == null)
            {
                return;
            }
            // The def anchors on the ring's own subtree; take whichever node the registry knows.
            var registry = runtime.Destructibles;
            var inst = registry.Resolve(ring)
                       ?? registry.Resolve(runtime.FindNodes("healthy", ring).FirstOrDefault());
            ctx.Check(inst != null, $"the ring carries its compiled destroy def pool hp={inst?.MaxHealth ?? 0f:0}");
            if (inst == null)
            {
                return;
            }
            var factory = new CountingEmitterFactory();
            EffectStageSuiteHelper.WithEffectStage(ctx, world, "large_30sec_fire", new[] { "fire_here" },
                (stage, effects, _) =>
                {
                    var previous = runtime.ExternalEffect;
                    runtime.ExternalEffect = (name, pt, node, follow) =>
                        effects.Handles(name) && effects.PlayEffectAt(name, pt, node, follow: follow);
                    try
                    {
                        Vector3 SiteNow() => AnimRuntime.VisualOriginOf(ring) + ring.GlobalTransform.Basis * new Vector3(0f, 2f, 0f);
                        runtime.DamageAt(inst.Anchor, inst.MaxHealth + 1f);
                        ctx.Check(inst.Status == DestructibleRegistry.State.Destroyed, $"the ring dies status={inst.Status}");
                        effects.Advance(1f / 60f);
                        var fire = factory.Built.FirstOrDefault(e => e.Key == "fire_n_smoke");
                        ctx.Check(fire is { Sustaining: true },
                            $"the death routed large_30sec_fire to the effects stage and its fire_n_smoke puffer emits built=[{string.Join(",", factory.Built.Select(e => e.Key))}]");
                        if (fire == null)
                        {
                            return;
                        }
                        var fedA = fire.LastPos;
                        var siteA = SiteNow();
                        ctx.Check(fedA.DistanceTo(siteA) < 5f,
                            $"the fire starts at the ring plus the authored (0,2,0) fed=({fedA.X:0},{fedA.Y:0},{fedA.Z:0}) site=({siteA.X:0},{siteA.Y:0},{siteA.Z:0})");

                        // The zeppelin flies on and yaws: one GlobalTransform write on the hull
                        // root, exactly ZeppelinRuntime.Place's shape.
                        var xf = host.GlobalTransform;
                        xf.Basis = new Basis(Vector3.Up, Mathf.DegToRad(35f)) * xf.Basis;
                        xf.Origin += new Vector3(400f, 0f, -300f);
                        host.GlobalTransform = xf;
                        effects.Advance(1f / 60f);
                        var fedB = fire.LastPos;
                        var siteB = SiteNow();
                        ctx.Check(siteB.DistanceTo(siteA) > 100f,
                            $"the ring actually moved with the hull (test sanity) by {siteB.DistanceTo(siteA):0} m");
                        ctx.Check((fedB - siteB).DistanceTo(fedA - siteA) < 0.5f,
                            $"the fire rides the hull: fed moved ({(fedB - fedA).X:0},{(fedB - fedA).Y:0},{(fedB - fedA).Z:0}) against the ring's ({(siteB - siteA).X:0},{(siteB - siteA).Y:0},{(siteB - siteA).Z:0})");
                        ctx.Check(stage.GetChildren().OfType<Node3D>().Any(),
                            $"the placed copy is still the stage's own pooled root (nothing was reparented)");
                    }
                    finally
                    {
                        runtime.ExternalEffect = previous;
                    }
                }, factory);
        });
    }

    // The whole of a carried ring's death on the moving hull, as the controls report it against the
    // original: the AT_NODE fireballs (routed to the effects stage) and the flying-parts debris (the
    // world runtime's own library copy) must move with the hull over the next frames, not stand in
    // the air where the ring died. C1C/M01's piratezep doublecannon4 carries both calls.
    [Suite("ring-death-effects-follow-hull",
        "a C1C/M01 gun ring killed on the moving hull: its AT_NODE fireball and its flying-parts debris move with the hull over the next frames instead of standing where the ring died")]
    internal static void RingDeathEffectsFollowHull(TestContext ctx)
    {
        ctx.WithWorld("C1C", collision: false, mission: "M01", world =>
        {
            var runtime = world.Runtime;
            var host = runtime.FindNodes("piratezep").FirstOrDefault();
            var ring = host == null ? null : runtime.FindNodes("doublecannon4", host).FirstOrDefault();
            ctx.Check(host != null && ring != null, $"piratezep and its doublecannon4 ring resolve in the C1C/M01 world");
            if (host == null || ring == null)
            {
                return;
            }
            var registry = runtime.Destructibles;
            var inst = registry.Resolve(ring)
                       ?? registry.Resolve(runtime.FindNodes("healthy", ring).FirstOrDefault());
            ctx.Check(inst != null, $"the ring carries its compiled destroy def pool hp={inst?.MaxHealth ?? 0f:0}");
            if (inst == null)
            {
                return;
            }
            var factory = new CountingEmitterFactory();
            EffectStageSuiteHelper.WithEffectStage(ctx, world, "large_fireball", new[] { "flame_ball_01" },
                (stage, effects, _) =>
                {
                    var previous = runtime.ExternalEffect;
                    var routed = new List<string>();
                    runtime.ExternalEffect = (name, pt, node, follow) =>
                    {
                        routed.Add($"{name}{(follow ? "+follow" : "")}");
                        return effects.Handles(name) && effects.PlayEffectAt(name, pt, node, follow: follow);
                    };
                    try
                    {
                        Vector3 SiteNow() => AnimRuntime.VisualOriginOf(ring);
                        runtime.DamageAt(inst.Anchor, inst.MaxHealth + 1f);
                        ctx.Check(inst.Status == DestructibleRegistry.State.Destroyed, $"the ring dies status={inst.Status}");
                        // The first large_fireball call sits 0.1 s into destroy_dbl_cannon, so
                        // the death runs a few frames before the fireball is routed.
                        for (int i = 0; i < 30 && !routed.Contains("large_fireball+follow"); i++)
                        {
                            runtime.Advance(1f / 60f);
                            effects.Advance(1f / 60f);
                        }
                        runtime.Advance(1f / 60f);
                        effects.Advance(1f / 60f);
                        var fireball = factory.Built.FirstOrDefault(e => e.Key == "fierypuffer");
                        ctx.Check(fireball is { Sustaining: true },
                            $"the death routed large_fireball AT_NODE to the effects stage and its fierypuffer emits built=[{string.Join(",", factory.Built.Select(e => e.Key))}] routed=[{string.Join(",", routed)}]");
                        var siteA = SiteNow();
                        // The debris: the library copy of zep_can_dstry1.flt placed on the ring.
                        var debris = runtime.FindNodes("zep_can_dstry1.flt")
                            .Where(n => n.GlobalTransform.Origin.DistanceTo(siteA) < 5f)
                            .OrderBy(n => n.GlobalTransform.Origin.DistanceTo(siteA))
                            .FirstOrDefault();
                        ctx.Check(debris != null,
                            $"dblcannon_flying_parts placed its copy on the ring copies=[{string.Join(",", runtime.FindNodes("zep_can_dstry1.flt").Select(n => n.GlobalTransform.Origin.DistanceTo(siteA).ToString("0")))}] m away");
                        var part = debris == null ? null : runtime.FindNodes("part1", debris).FirstOrDefault();
                        ctx.Check(part != null, $"the copy carries its part1 debris piece");
                        if (fireball == null || debris == null || part == null)
                        {
                            return;
                        }
                        var fedA = fireball.LastPos;
                        var debrisA = debris.GlobalTransform.Origin;
                        var partA = part.GlobalTransform.Origin;
                        ctx.Check(fedA.DistanceTo(siteA) < 5f,
                            $"the fireball starts on the ring fed=({fedA.X:0},{fedA.Y:0},{fedA.Z:0}) site=({siteA.X:0},{siteA.Y:0},{siteA.Z:0})");

                        // The zeppelin flies on and yaws: one GlobalTransform write on the hull
                        // root, exactly ZeppelinRuntime.Place's shape, then a few more frames.
                        var xf = host.GlobalTransform;
                        xf.Basis = new Basis(Vector3.Up, Mathf.DegToRad(35f)) * xf.Basis;
                        xf.Origin += new Vector3(400f, 0f, -300f);
                        host.GlobalTransform = xf;
                        for (int i = 0; i < 3; i++)
                        {
                            runtime.Advance(1f / 60f);
                            effects.Advance(1f / 60f);
                        }
                        var siteB = SiteNow();
                        var moved = siteB - siteA;
                        ctx.Check(moved.Length() > 100f,
                            $"the ring actually moved with the hull (test sanity) by {moved.Length():0} m");
                        var fedB = fireball.LastPos;
                        ctx.Check((fedB - siteB).DistanceTo(fedA - siteA) < 0.5f,
                            $"the fireball rides the hull: fed moved ({(fedB - fedA).X:0},{(fedB - fedA).Y:0},{(fedB - fedA).Z:0}) against the ring's ({moved.X:0},{moved.Y:0},{moved.Z:0})");
                        var debrisB = debris.GlobalTransform.Origin;
                        ctx.Check((debrisB - debrisA).DistanceTo(moved) < 0.5f,
                            $"the debris root rides the hull: moved ({(debrisB - debrisA).X:0},{(debrisB - debrisA).Y:0},{(debrisB - debrisA).Z:0}) against the ring's ({moved.X:0},{moved.Y:0},{moved.Z:0})");
                        // The piece flies its own ballistic step on top of the hull's move: a few
                        // metres of launch over three frames, never the 500 m the hull made.
                        var partB = part.GlobalTransform.Origin;
                        float ownFlight = (partB - partA - moved).Length();
                        ctx.Check(ownFlight < 10f,
                            $"part1 carries the hull's move plus its own {ownFlight:0.0} m of flight (moved ({(partB - partA).X:0},{(partB - partA).Y:0},{(partB - partA).Z:0}))");
                        ctx.Check(stage.GetChildren().OfType<Node3D>().Any(),
                            $"the placed copy is still the stage's own pooled root (nothing was reparented)");
                    }
                    finally
                    {
                        runtime.ExternalEffect = previous;
                    }
                }, factory);
        });
    }

    // The three incoming-fire cues on real AI fire, staged as ai-gunnery stages a shooter: a skill-9
    // gunner from the high rear quarter, the target parked. The cues are counted off the `weapons`
    // log, which carries the variant the group drew, so a count proves an archive read, and the
    // ledger is read either side of saturation so the discard is measured. Running it twice is about
    // the view: the bullethole defs gate their VISUAL on PLAYER_1ST_PERSON and not their SOUND. The
    // last phase is the splitscreen rule, which needs a second human pane rather than a flag read.
    [Suite("incoming-fire-cues",
        "the incoming-fire shield and its two cues on real AI gunnery: while the shipped "
        + "warning_shot_* accumulator is armed a gun round landing on the player's own aeroplane "
        + "is DISCARDED and rings bullet_warning_sg from snd_bulletpass1-3, and once sustained "
        + "fire saturates it the same rounds spend their damage and ring bullet_hit_sg from "
        + "snd_ricochet1-4; the canopy cue window_hit_sg follows the decoded hole cadence (an "
        + "interval that closed with a hit, below the closed-hole health share, on the shipped 0.3 "
        + "draw), all of it sounds in Chase and in Cockpit since the defs gate only the decal on "
        + "PLAYER_1ST_PERSON, and neither a non-CANNON round nor a collision hit rings anything; "
        + "the shield is the SESSION's, so over two human panes a co-op pair both absorb their "
        + "first round while a Dogfight pair both spend it and ring the ricochet")]
    internal static void IncomingFireCues(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Sounds, $"sound archive (soundsh)");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var soundDefs = SoundDefs.Load(ctx.Zrdr);
        var soundGroups = SoundDefs.LoadGroups(ctx.Zrdr);
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var skills = AiSkills.Load(ctx.Zrdr);
        var stock = StockLoadouts.Load().All.Values.FirstOrDefault(d => d.Model == ctx.PlaneName);
        ctx.Check(stock != null, $"stock loadout found for plane={ctx.PlaneName}");
        // Each cue is judged by the members of its own group as the loaded records name them. Two
        // groups are the ones player.json binds, the third the canopy group the code names. The
        // install pins the shipped names too.
        string[] Members(string group) => soundGroups.TryGetValue(group, out var g)
            ? g.Members.Select(m => m.Name).ToArray() : System.Array.Empty<string>();
        bool DrewFrom(string line, string[] members) => members.Any(m => line.Contains($"snd={m}"));
        string[] passMembers = Members(stats.WarningShotSound);
        string[] ricochetMembers = Members(stats.BulletHitSound);
        string[] windowMembers = Members(Flight.Hud.CanopyHoleCue.WindowHitSound);
        ctx.Check(passMembers.Length > 0 && ricochetMembers.Length > 0 && windowMembers.Length > 0,
            $"player.json binds warning_shot_sound={stats.WarningShotSound} and bullet_hit_sound={stats.BulletHitSound}, groups with members as {Flight.Hud.CanopyHoleCue.WindowHitSound} has ({passMembers.Length}/{ricochetMembers.Length}/{windowMembers.Length})");
        if (!ctx.SyntheticData)
        {
            ctx.Check(stats.BulletHitSound == "bullet_hit_sg",
                $"player.json binds bullet_hit_sound={stats.BulletHitSound}, the group the ricochet draws from");
        }
        if (stock == null)
            return;

        var textures = new TextureArchive(texturesPath);
        using var archive = new SoundArchive(ctx.Sounds);
        ProjectilePool? pool = null;
        FlightController? target = null;
        FlightController? wing = null;
        FlightController? ai = null;
        try
        {
            var live = new ProjectilePool(textures, archive, soundDefs, soundGroups: soundGroups);
            pool = live;
            ctx.Host.AddChild(live);

            var targetPos = new Vector3(0f, 500f, 0f);
            var aiPos = targetPos + new Vector3(0f, 150f, 150f); // the high rear quarter
            var gunner = new AiGunner(new RandomNumberGenerator { Seed = 20260911 })
            {
                DeadEyeAngleDeg = skills.DeadEyeAngleDeg(9),
                QuickDrawAngleDeg = skills.QuickDrawAngleDeg(9),
            };
            var pilot = AiPilot.HoldingCourse(aiPos, targetPos);
            pilot.Gunner = gunner;
            ai = BuildParkedRig(ctx, planesGamez, textures, stats, FlightRoster.ShooterIdBase,
                aiPos, targetPos, live, stock, weapons, pilot);
            ai.Weapons.InfiniteAmmo = true;

            target = BuildParkedRig(ctx, planesGamez, textures, stats, 0,
                targetPos, targetPos + Vector3.Forward, live, stock, weapons, null);
            var audio = new FlightAudio();
            audio.Setup(archive, soundDefs, stats, weapons, soundGroups);
            target.Presentation.Audio = audio;
            target.AddChild(audio);
            gunner.AutoTarget = true;
            gunner.Target = target;

            var gun = ai.Weapons.Loadout!.FirableGuns.First();
            float armorDmg = gun.Weapon.ArmorDamage ?? 0f;
            ctx.Check(armorDmg > 0f && Mathf.IsEqualApprox(armorDmg, gun.Weapon.HealthDamage ?? -1f),
                $"the stock gun's two damage magnitudes are equal ({gun.Weapon.Id}, {armorDmg:0.#}), the landed-round count's precondition");
            float Combined() => target!.Damage!.Parts.Values.Sum(p => p.Hp + p.Armor);

            var hits = new List<string>();
            bool wasDebug = Log.ConsoleShows("weapons", Log.Level.Debug);
            var report = new List<string>();
            try
            {
                Log.Configure("weapons:debug");
                using var sink = Log.PushConsoleSink(line =>
                {
                    if (line.Contains("warning shot P") || line.Contains("bullet hit P")
                        || line.Contains("canopy hole P"))
                        hits.Add(line);
                });

                foreach (var view in new[] { PilotViewMode.Chase, PilotViewMode.Cockpit })
                {
                    target.Seat.PinnedViewMode = view;
                    target.Respawn();
                    target.PlaceHeld(targetPos, targetPos + Vector3.Forward);
                    live.Clear();
                    hits.Clear();

                    // The volley runs until the shield has saturated, a dozen rounds are through it
                    // and the hull pool is dented, which is the canopy phase's precondition (its
                    // gate reads HEALTH, and the first rounds spend armour). 36 landed would kill.
                    float before = Combined();
                    float shielded = before;   // the ledger on the last frame before the first ricochet
                    bool rangRicochet = false;
                    int Rung() => hits.Count(l => l.Contains("bullet hit P1"));
                    bool Dented() => target!.Damage!.SummaryHealthFraction < 1f;
                    for (int i = 0; i < 3600 && !target.Crashed && Rung() < 24
                         && (Rung() < 12 || !Dented()); i++)
                    {
                        if (!rangRicochet)
                            shielded = Combined();
                        ai.SimStep(1f / 60f);
                        live.SimStep(1f / 60f);
                        target.SimStep(1f / 60f);
                        rangRicochet |= Rung() > 0;
                    }

                    live.Clear(); // no straggler lands on the phase below

                    int landed = (int)Mathf.Round((before - Combined()) / armorDmg);
                    var passed = hits.Where(l => l.Contains("warning shot P1")).ToList();
                    var rung = hits.Where(l => l.Contains("bullet hit P1")).ToList();
                    string name = PilotView.Name(view);
                    ctx.Check(passed.Count > 0,
                        $"{name}: the AI gunner's first rounds reached the shield passes={passed.Count}");
                    ctx.Check(passed.All(l => DrewFrom(l, passMembers)),
                        $"{name}: every absorbed round drew from {stats.WarningShotSound}'s own members first={passed.FirstOrDefault() ?? "-"}");
                    if (!ctx.SyntheticData)
                    {
                        ctx.Check(passed.All(l => l.Contains("snd=snd_bulletpass")),
                            $"{name}: every absorbed round drew from bullet_warning_sg's own members first={passed.FirstOrDefault() ?? "-"}");
                    }
                    ctx.Check(Mathf.IsEqualApprox(shielded, before),
                        $"{name}: not one point of gun damage stuck while the shield stood ({before:0.0} → {shielded:0.0})");
                    ctx.Check(hits.FindIndex(l => l.Contains("warning shot P1"))
                        < hits.FindIndex(l => l.Contains("bullet hit P1")),
                        $"{name}: the pass cue comes first and the ricochet only after the accumulator filled");
                    ctx.Check(landed > 0, $"{name}: past saturation the same gunner's rounds tell rounds={landed}");
                    ctx.Same(landed, rung.Count, $"{name}: every landed gun round rang the ricochet");
                    ctx.Check(rung.Count > 0 && rung.All(l => DrewFrom(l, ricochetMembers)),
                        $"{name}: every draw came from {stats.BulletHitSound}'s own members first={rung.FirstOrDefault() ?? "-"}");
                    if (!ctx.SyntheticData)
                    {
                        ctx.Check(rung.Count > 0 && rung.All(l => l.Contains("snd=snd_ricochet")),
                            $"{name}: every draw came from bullet_hit_sg's own members first={rung.FirstOrDefault() ?? "-"}");
                    }
                    ctx.Check(Dented(),
                        $"{name}: and the rounds that got through reached the hull pool health={target.Damage!.SummaryHealthFraction:0.000}");

                    // The canopy cadence needs INTERVALS, which a volley that kills the aeroplane
                    // does not supply. So the projectile-hit call is fed one round per interval with
                    // the damage share zeroed, which also lets the shield re-arm between them.
                    hits.Clear();
                    for (int i = 0; i < 40 && !hits.Any(l => l.Contains("canopy hole")); i++)
                    {
                        target.TakeProjectileHit(gun.Weapon, target.GlobalPosition, "fuselage",
                            ai.PlayerIndex, damageScale: 0f);
                        for (int f = 0; f < 60; f++)
                            target.SimStep(1f / 60f);
                    }

                    var glass = hits.Where(l => l.Contains("canopy hole P1")).ToList();
                    ctx.Check(glass.Count == 1 && DrewFrom(glass[0], windowMembers),
                        $"{name}: the canopy cue opened a hole and drew from {Flight.Hud.CanopyHoleCue.WindowHitSound}'s own members line={glass.FirstOrDefault() ?? "-"}");
                    if (!ctx.SyntheticData)
                    {
                        ctx.Check(glass.Count == 1 && glass[0].Contains("snd=snd_windowhit"),
                            $"{name}: the canopy cue opened a hole and drew from window_hit_sg line={glass.FirstOrDefault() ?? "-"}");
                    }
                    report.Add($"{name}: {passed.Count} rounds absorbed, {landed} landed, {rung.Count} ricochets, {glass.Count} canopy hole(s)");
                }

                // The two negatives, on the same rig: an ordnance round through the same
                // projectile-hit call rings nothing, and neither does a contact.
                hits.Clear();
                var rocket = weapons.All.First(w => w.IsRocket && !w.IsCannon);
                target.TakeProjectileHit(rocket, target.GlobalPosition, "fuselage", ai.PlayerIndex);
                ctx.Same(0, hits.Count,
                    $"a {rocket.Id} round rings no cue and the shield never sees it: the original's gate is the CANNON flag");
                hits.Clear();
                target.TakeCollisionHit(5f, 5f, target.GlobalPosition, ai.PlayerIndex);
                ctx.Same(0, hits.Count,
                    $"a contact rings nothing either, a scrape is not being shot at");

                // Who the shield covers is the SESSION's rule, not the airframe's. It is measured
                // on TWO human panes in both modes: a co-op pair both absorb, a Dogfight pair
                // neither do. One round goes to each pane, the mode gate being all that is tested.
                var wingPos = targetPos + new Vector3(60f, 0f, 0f);
                wing = BuildParkedRig(ctx, planesGamez, textures, stats, 1,
                    wingPos, wingPos + Vector3.Forward, live, stock, weapons, null);
                var wingAudio = new FlightAudio();
                wingAudio.Setup(archive, soundDefs, stats, weapons, soundGroups);
                wing.Presentation.Audio = wingAudio;
                wing.AddChild(wingAudio);
                float Pool(FlightController r) => r.Damage!.Parts.Values.Sum(p => p.Hp + p.Armor);
                foreach (bool dogfight in new[] { false, true })
                {
                    // The session's own notion of the mode is the one GameSession hands every rig.
                    // A live match outside --vs does not exist, and a Dogfight rig always has one.
                    var match = dogfight ? new VersusMatch(2, killTarget: 0, timeLimit: 0f) : null;
                    string mode = dogfight ? "dogfight" : "co-op";
                    foreach (var pane in new[] { target, wing })
                    {
                        pane.Modes.Match = match;
                        pane.Respawn();
                        pane.PlaceHeld(pane.GlobalPosition, pane.GlobalPosition + Vector3.Forward);
                        hits.Clear();
                        float was = Pool(pane);
                        pane.TakeProjectileHit(gun.Weapon, pane.GlobalPosition, "fuselage",
                            ai.PlayerIndex);
                        float now = Pool(pane);
                        string tag = $"P{pane.PlayerIndex + 1}";
                        bool shielded = hits.Any(l => l.Contains($"warning shot {tag}"));
                        bool rang = hits.Any(l => l.Contains($"bullet hit {tag}"));
                        ctx.Check(shielded == !dogfight && rang == dogfight,
                            $"{mode}: {tag}'s first gun round answers with {(dogfight ? "the ricochet" : "the pass cue")} line={hits.FirstOrDefault() ?? "-"}");
                        ctx.Check(dogfight ? now < was : Mathf.IsEqualApprox(now, was),
                            $"{mode}: {tag}'s ledger {(dogfight ? "spends" : "holds")} on that round ({was:0.0} → {now:0.0})");
                    }
                }
                target.Modes.Match = null;
            }
            finally
            {
                Log.Configure(wasDebug ? "weapons:debug" : "weapons:info");
            }
            foreach (string line in report)
            {
                ctx.Note($"{line}");
            }
        }
        finally
        {
            ai?.Free();
            target?.Free();
            wing?.Free();
            pool?.Free();
            textures.Dispose();
        }
    }

    [Suite("pilot-stats-felt",
        "what a career pilot's stats do on a person's plane under fire, at ratings 0, 5 and 9 on a fixed seed: a thousand gun rounds "
        + "land in the shares the sixth sense leaves, a hundred rockets cost half for each one dodged, one round's kick on the "
        + "camera scales with the steady hand, and a hundred rounds of the gun's own scatter lie inside the dead eye's cone. "
        + "A rating of 0 draws nothing for the dodge. The pane's selected enemy carries its damage at 5 and 9 and none at 0, and a "
        + "round that lands moves the exact reading")]
    internal static void PilotStatsFelt(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var plain = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var stock = StockLoadouts.Load().All.Values.First(d => d.Model == ctx.PlaneName);
        var rocket = weapons.All.First(w => w.IsRocket && !w.IsCannon && w.ArmorDamage > 0f);
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        var rigs = new List<FlightController>();
        var seen = new List<(float Guns, float Rockets, float Kick, float Cone)>();
        var (master, wasPinned) = (Rng.Master, Rng.Pinned);
        var hud = TargetHud.Build(0, ctx.Camera, null!);
        var marks = new List<WorldMark>();
        var said = new List<string>();
        try
        {
            foreach (int rating in new[] { 0, 5, 9 })
            {
                Rng.Reset(41UL, pinned: true);
                var bonus = CareerSorties.BonusOf(Enumerable.Repeat(rating, 6).ToArray(), CareerTunes.Default);
                var stats = plain.WithPilot(bonus);
                var pos = new Vector3(rating * 100f, 3000f, 0f);
                var rig = BuildParkedRig(ctx, ctx.Planes, textures, stats, 0, pos, pos + Vector3.Forward, pool, stock, weapons, null, bonus);
                rigs.Add(rig);
                rig.Presentation.Shake = new PlaneShake(ShakeDefs.Load(ctx.Zrdr), new System.Random(7));

                // A match takes the shield of the first seconds away, so the dodge alone answers. The share keeps the plane up.
                rig.Modes.Match = new VersusMatch(2, killTarget: 0, timeLimit: 0f);
                var gun = rig.Weapons.Loadout!.FirableGuns.First().Weapon;
                float Took(WeaponDef weapon, int times)
                {
                    const float share = 0.001f;
                    float was = rig.Damage!.WholeArmor;
                    for (int i = 0; i < times; i++)
                    {
                        rig.TakeProjectileHit(weapon, rig.WorldPosition, "fuselage", 1, share);
                    }

                    return (was - rig.Damage.WholeArmor) / (times * share * weapon.ArmorDamage!.Value);
                }

                float guns = Took(gun, 1000), rockets = Took(rocket, 100);
                rig.Presentation.Shake.Reset();
                rig.TakeProjectileHit(gun, rig.WorldPosition, "fuselage", 1, 0f);
                rig.Presentation.Shake.Advance(1f / 60f);

                var rng = new RandomNumberGenerator { Seed = 5 };
                float cone = 0f;
                for (int i = 0; i < 100; i++)
                {
                    GunAimSlot slot = default;
                    var dir = AimAssist.FireDirection(ref slot, new AimScan { Forward = Vector3.Forward }, new AimCandidateSet(), Basis.Identity,
                        0.0, stats.StickyBulletInaccuracy, rng, out _, AimAssistLevel.Off);
                    cone = Mathf.Max(cone, dir.AngleTo(Vector3.Forward));
                }

                // The pane's own marker of an enemy hit once more between two looks.
                var targeting = new TargetSelection();
                rig.Targeting.Selection = targeting;
                hud.Own = rig;
                var bogey = new AimCandidate { Team = AimAssist.TeamOfPilot(100), Live = true, Source = new object(), Position = new Vector3(0f, 3000f, -300f) };
                foreach (float armor in new[] { 0.62f, 0.58f })
                {
                    targeting.Pool.Clear();
                    targeting.Pool.Add(TargetRef.ForAircraft(bogey, TargetClass.Enemy, "bogey", "Bogey", health: 1f, armor: armor));
                    targeting.Resolve(Vector3.Zero, Basis.Identity);
                    marks.Clear();
                    hud.WorldMarks(marks);
                    said.Add(marks.Find(m => m.Style == WorldMarkStyle.Selected).Tag);
                }

                seen.Add((guns, rockets, rig.Presentation.Shake.Sum.Length(), Mathf.RadToDeg(cone)));
                ctx.Note($"rating {rating}: {guns:0.000} of the rounds and {rockets:0.000} of the rockets' damage land, kick {seen[^1].Kick:0.0000}, cone {seen[^1].Cone:0.000} deg");
            }

            string read = string.Join(" | ", said);
            ctx.Check(said is ["", "", var rough, var still, var first, var second] && rough.Length > 0 && rough == still && first.Length > 0 && first != second,
                $"the marker says nothing at 0, one rough reading at 5 and each hit at 9 ({read})");
            var (none, some, full) = (seen[0], seen[1], seen[2]);
            ctx.Check(Mathf.Abs(none.Guns - 1f) < 0.01f && Mathf.Abs(none.Rockets - 1f) < 0.01f, $"at 0 every round and rocket costs what it did ({none.Guns:0.000}, {none.Rockets:0.000})");
            ctx.Check(Mathf.Abs(some.Guns - (1f - (0.2f * 5f / 9f))) < 0.04f && Mathf.Abs(full.Guns - 0.8f) < 0.04f, $"at 5 and 9 one round in nine and one in five is dodged ({some.Guns:0.000}, {full.Guns:0.000})");
            ctx.Check(full.Rockets is > 0.84f and < 0.96f && some.Rockets < 1f, $"a dodged rocket costs half ({some.Rockets:0.000}, {full.Rockets:0.000})");
            ctx.Check(none.Kick > 0f && Mathf.Abs((full.Kick / none.Kick) - 0.5f) < 0.01f && some.Kick < none.Kick, $"one round's kick halves at 9 ({none.Kick:0.0000}, {some.Kick:0.0000}, {full.Kick:0.0000})");
            ctx.Check(none.Cone > 0f && Mathf.Abs((full.Cone / none.Cone) - 0.5f) < 0.02f && some.Cone < none.Cone, $"the cone of a hundred rounds halves at 9 ({none.Cone:0.000}, {some.Cone:0.000}, {full.Cone:0.000} deg)");
        }
        finally
        {
            Rng.Reset(master, wasPinned);
            hud.Free();
            foreach (var rig in rigs)
            {
                rig.Free();
            }

            pool.Free();
            textures.Dispose();
        }
    }

    // What an opened hole DRAWS comes from the real derivation, not a hand-played def, once per
    // branch of the def's PLAYER_1ST_PERSON test. The parts are the crash-rig name set, the staged
    // template closure and the runtime's ON_CALL path. The sound half is incoming-fire-cues'
    // above. ⚠ A crash runtime resolves a name in its bind scope alone, so the rig needs its own
    // `camera1`. The world's copy is outside it, so without the rig's own the overlay poses at the
    // origin. FlightController's EnsureViewCameraProxy builds it in production.
    [Suite("canopy-hole-draws",
        "an opened canopy hole draws: the human crash-rig name set carries bullet1..bullet5, its "
        + "stage closure pulls the two_/three_/four_bulletholes overlay roots out of the chapter "
        + "gamez, and playing one def leaves a live instance anchored on the aircraft that lights "
        + "the bulNx glass quads inside the cockpit1 interior in BOTH views (sequence two, which "
        + "the branch does not gate), while sequence one's PLAYER_1ST_PERSON test calls the "
        + "exterior overlay only outside first person, where it poses at the rig's own camera1")]
    internal static void CanopyHoleDraws(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.WithWorld(ctx.Chapter, collision: false, world =>
        {
            var planesGamez = ctx.Planes;
            var textures = new TextureArchive(ctx.ChapterTextures(world.Chapter));
            try
            {
                // An AI rig must NOT take these names. Its airframe carries no cockpit1 interior, so
                // a bound hole def would light nothing and stage three roots for nobody.
                var humanNames = EffectCatalogue.CrashRigAnimNames(
                    EffectCatalogue.CrashDefTable(world.Session.Program), null, ownShip: true);
                var aiNames = EffectCatalogue.CrashRigAnimNames(
                    EffectCatalogue.CrashDefTable(world.Session.Program), null, ownShip: false);
                ctx.Check(EffectCatalogue.CanopyHoleAnims.All(humanNames.Contains)
                          && !EffectCatalogue.CanopyHoleAnims.Any(aiNames.Contains),
                    $"the human crash rig binds all {EffectCatalogue.CanopyHoleAnims.Length} canopy hole defs and an AI rig binds none");

                foreach (var view in new[] { PilotViewMode.Cockpit, PilotViewMode.Chase })
                {
                    string name = PilotView.Name(view);
                    bool firstPerson = PilotView.IsFirstPerson(view);
                    var controller = new Node3D { Name = "controller_replica" };
                    var runtime = AnimRuntime.ForCrashRig(
                        WorldEffectsFactory.NewCrashTemplateStage(), 1, new CountingEmitterFactory(), false);
                    runtime.ManualAdvance = true;
                    runtime.FirstPersonView = () => firstPerson;
                    try
                    {
                        var builder = new PlaneBuilder(planesGamez, textures, cockpitInterior: true);
                        var planeModel = builder.Build(ctx.PlaneName);
                        controller.AddChild(planeModel);
                        var eye = new Node3D { Name = CutsceneController.CameraNode };
                        eye.SetMeta(AnimRuntime.NameMeta, CutsceneController.CameraNode);
                        controller.AddChild(eye);
                        var crashRoot = new Node3D { Name = "player" };
                        crashRoot.SetMeta(AnimRuntime.NameMeta, "player");
                        crashRoot.Transform = planeModel.Transform;
                        controller.AddChild(crashRoot);
                        ctx.Host.AddChild(controller);
                        ctx.Host.AddChild(runtime);

                        var rootNames = WorldEffectsFactory.CrashStageRootNames(world.Session.Program,
                            world.Gamez, controller, ownShip: true);
                        var overlays = new[] { "two_bulletholes", "three_bulletholes", "four_bulletholes" };
                        ctx.Check(overlays.All(o => rootNames.Contains(o, System.StringComparer.OrdinalIgnoreCase)),
                            $"{name}: the stage closure asks for all three overlay roots [{string.Join(", ", overlays.Where(o => rootNames.Contains(o, System.StringComparer.OrdinalIgnoreCase)))}]");
                        var staged = WorldEffectsFactory.StageCrashTemplates(world.Gamez,
                            world.Session.Builder.Scene, crashRoot, rootNames, EffectPools.Load());
                        ctx.Check(staged.Slot0 == rootNames.Count,
                            $"{name}: every root the closure asked for built from this chapter's gamez ({staged.Slot0}/{rootNames.Count})");

                        var started = new List<(string Anim, Node3D? Anchor)>();
                        runtime.OnInstanceStarted += (def, anchor) =>
                            started.Add((def.AnimName ?? def.Name ?? "", anchor));
                        runtime.Bind(controller, world.Session.Program.Subset(humanNames));
                        // The glass is pristine before the call, which is the build's own parking
                        // (PlaneBuilder.IsInteriorDrivenState) and not something the rig did.
                        var quads = runtime.FindNodes("bul1a").Concat(runtime.FindNodes("bul1b"))
                            .Concat(runtime.FindNodes("bul1c")).ToList();
                        ctx.Check(quads.Count == 3 && quads.All(q => !q.Visible),
                            $"{name}: bullet1's {quads.Count} glass quads start parked dark");
                        var group = runtime.FindNodes("bullet1").FirstOrDefault();
                        ctx.Check(group is { Visible: true },
                            $"{name}: …under a bullet1 group the build leaves drawn, or the quads could never show");

                        started.Clear();
                        var played = runtime.Play("bullet1", planeModel, applyReset: false);
                        // Past the def's whole 1.62 s timeline (bul1a at 0, bul1b at 0.71, bul1c at 1.62).
                        for (int i = 0; i < 120; i++)
                        {
                            runtime.Advance(1f / 60f);
                        }

                        int offPlane = played.Count(p => p.Anchor == null
                                                         || (p.Anchor != controller && !controller.IsAncestorOf(p.Anchor)));
                        ctx.Check(played.Count == 1 && offPlane == 0,
                            $"{name}: the call left {played.Count} live bullet1 instance(s), {offPlane} of them off this aircraft");
                        ctx.Check(quads.All(q => q.Visible),
                            $"{name}: sequence two lit all three glass quads, which the branch does not gate ({quads.Count(q => q.Visible)}/3)");

                        // Sequence one's branch CALLS the exterior overlay outside first person and
                        // nowhere else. The empty arm is why the cockpit sees only the glass.
                        bool calledOverlay = started.Any(s => s.Anim.StartsWith("two_bulletholes",
                            System.StringComparison.OrdinalIgnoreCase));
                        ctx.Check(calledOverlay == !firstPerson,
                            $"{name}: PLAYER_1ST_PERSON={firstPerson} and the exterior overlay {(calledOverlay ? "was" : "was not")} called");
                        var copy = runtime.FindNodes("two_bulletholes").FirstOrDefault();
                        ctx.Check(copy != null && copy.Visible == !firstPerson,
                            $"{name}: …and its staged copy is {(copy is { Visible: true } ? "lit" : "dark")}");
                        if (!firstPerson && copy != null)
                        {
                            ctx.Check(copy.GlobalPosition.DistanceTo(eye.GlobalPosition) < 1f,
                                $"{name}: the overlay poses AT_NODE camera1, {copy.GlobalPosition.DistanceTo(eye.GlobalPosition):0.00} m off the eye");
                        }

                        ctx.Note($"{name}: {played.Count} hole instance(s), {quads.Count(q => q.Visible)}/3 quads lit, overlay called={calledOverlay}");
                    }
                    finally
                    {
                        runtime.Free();
                        controller.Free();
                    }
                }
            }
            finally
            {
                textures.Dispose();
            }
        });
    }

    // The decoded graze restitution on real contacts: a shallow dive onto a floor and a shallow scrape
    // along a vertical wall, flown by a real rig through the real collision sweep. Two things need a
    // live contact and cannot be read off FlightModel (whose arithmetic BounceRestitutionTests pins):
    // the player-only gate, where an AI rig on the same trajectory gets only the position correction,
    // and both orientations. ⚠ The wall assertion is about the rebound AXIS, not a
    // per-surface coefficient; the impulse has no surface dependence, only the contact normal differs.
    [Suite("graze-bounce",
        "the decoded graze restitution (C25) on real contacts: a player rig flown into a floor " +
        "rebounds along the contact normal off the shipped bounce_factor, an AI rig on the " +
        "identical trajectory never gains normal speed (the original's player-only impulse " +
        "gate) and is destroyed outright by that same contact (the decoded local_11 rule), " +
        "and the same impulse on a vertical face is entirely horizontal, one coefficient, " +
        "no surface test anywhere in it")]
    internal static void GrazeBounce(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        float? authoredBounce = SuiteConstants.PlayerGlobal(ctx.Zrdr, "bounce_factor", "crash");
        ctx.Check(authoredBounce is { } bounce && Mathf.IsEqualApprox(stats.BounceFactor, bounce),
            $"the airframe carries player.json's crash bounce_factor={authoredBounce?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "absent"} got={stats.BounceFactor:0.###}");
        if (!ctx.SyntheticData)
        {
            ctx.Check(Mathf.IsEqualApprox(stats.BounceFactor, 0.6f),
                $"the airframe carries this install's authored bounce_factor={stats.BounceFactor:0.###}");
        }

        var textures = new TextureArchive(texturesPath);
        StaticBody3D? surface = null;
        FlightController? rig = null;
        try
        {
            // One contact run: a rig placed startPos out, flying dir at speed, stepped until the resolver
            // answers. Returns the normal-direction speed entering and leaving (positive = away from the
            // surface) with the vertical pair alongside, so the wall run reads on the axis the altimeter sees.
            (float NormalIn, float NormalOut, float VerticalIn, float VerticalOut, bool Contacted,
             bool Crashed) Run(bool human, Vector3 startPos, Vector3 dir, Vector3 normal, float speed)
            {
                var plane = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
                var model = new FlightModel(stats, aiForcePath: !human);
                rig = new FlightController
                {
                    PlaneModel = plane,
                    Collider = PlaneCollider.Build(plane),
                    Damage = new PlaneDamage(stats.DestroyableParts),
                    PlayerIndex = 0,
                    IsHumanPiloted = human,
                    // ⚠ Keep both runs pilot-less. An AiPilot would fly its own course off a ground probe, so the
                    // two trajectories would stop being the same one and the gate would no longer be the only
                    // difference reaching the contact.
                    Seat = { UseKeyboard = false, PadDevices = System.Array.Empty<int>(), AllowPause = false },
                };
                rig.AddChild(plane);
                rig.Setup(model, human ? ctx.Camera : null, new CamParams(), startPos, startPos + dir);
                ctx.Host.AddChild(rig);
                // Straight onto the approach, past whatever Setup's respawn left: the model is ours,
                // so the state entering the sweep is stated rather than flown into.
                model.Reset(startPos, Basis.LookingAt(dir, Vector3.Up), speed, 0f);
                model.VelocityDir = dir;
                // This suite isolates collision response. The strengthened decoded AI ground-blow
                // impulse would otherwise turn its unpiloted AI control case before the sweep.
                model.Stats.GroundBlowElev = 0f;

                float nIn = 0f, nOut = 0f, yIn = 0f, yOut = 0f;
                bool contacted = false;
                for (int i = 0; i < 900 && !contacted && !rig.Crashed; i++)
                {
                    var before = model.VelocityDir * model.Speed;
                    rig.SimStep(1f / 60f);
                    var after = model.VelocityDir * model.Speed;
                    // The resolver is the only thing in the frame that can turn the normal
                    // component around; nothing else moves it by metres per second in one step.
                    if (after.Dot(normal) - before.Dot(normal) > 0.5f)
                    {
                        contacted = true;
                        nIn = before.Dot(normal);
                        nOut = after.Dot(normal);
                        yIn = before.Y;
                        yOut = after.Y;
                    }
                }
                bool crashed = rig.Crashed;
                var freed = rig;
                rig = null;
                freed.Free();
                return (nIn, nOut, yIn, yOut, contacted, crashed);
            }

            // Flat ground: a 15 degree descent at 60 m/s puts 15.5 m/s on the normal, one pair off a full
            // ledger, so this is the survivable graze the impulse belongs to. Started a few metres out
            // because the AI plant's ground blow flies the AI rig off this trajectory over a long approach.
            surface = Plate("graze-floor", new Vector3(600f, 4f, 600f), new Vector3(0f, -2f, 0f));
            ctx.Host.AddChild(surface);
            var descent = new Vector3(0f, -Mathf.Sin(Mathf.DegToRad(15f)),
                                      -Mathf.Cos(Mathf.DegToRad(15f))).Normalized();
            var start = new Vector3(0f, 6f, 30f);

            var player = Run(true, start, descent, Vector3.Up, 60f);
            var ai = Run(false, start, descent, Vector3.Up, 60f);
            surface.Free();
            surface = null;

            ctx.Check(player.Contacted && !player.Crashed,
                $"the player rig grazed the floor and survived it vn={-player.NormalIn:0.0} m/s");
            // ⚠ The AI does NOT survive this, and that is the decoded local_11 rule (0x0048d79e),
            // not a regression: a non-player striker that resolved anything other than an
            // aeroplane is destroyed whatever health it has left.
            ctx.Check(ai.Crashed,
                $"an AI aircraft is destroyed outright by the same terrain contact the player grazes (crashed={ai.Crashed})");
            if (player.Contacted)
            {
                ctx.Check(player.NormalOut > 0.3f * -player.NormalIn,
                    $"the player rebounds along the contact normal in={player.NormalIn:0.00} out={player.NormalOut:0.00} m/s (bounce_factor {stats.BounceFactor:0.##} × the lever partition)");
                ctx.Check(player.VerticalOut > 0f,
                    $"…and on flat ground that rebound is what the altimeter reads vy {player.VerticalIn:0.00} → {player.VerticalOut:0.00} m/s");
                ctx.Check(!ai.Contacted || Mathf.Abs(ai.NormalOut) < 0.05f * -ai.NormalIn,
                    $"an AI aircraft never gains normal speed from a contact, no impulse (0x0048d7f0's player gate) in={ai.NormalIn:0.00} out={ai.NormalOut:0.00} m/s");
                ctx.Note($"floor graze: player {player.NormalIn:0.00} → {player.NormalOut:0.00} m/s on the normal (e={player.NormalOut / -player.NormalIn:0.00}), AI crashed={ai.Crashed}");
            }

            // --- a vertical face, same approach angle, so the only thing that changes is which way
            // the normal points. The rebound must follow the normal and leave the altimeter alone.
            surface = Plate("graze-wall", new Vector3(4f, 600f, 600f), new Vector3(-100f, 0f, 0f));
            ctx.Host.AddChild(surface);
            var scrape = new Vector3(-Mathf.Sin(Mathf.DegToRad(10f)), 0f,
                                     -Mathf.Cos(Mathf.DegToRad(10f))).Normalized();
            var wallNormal = Vector3.Right;
            var wallStart = new Vector3(-30f, 200f, 300f);

            var alongWall = Run(true, wallStart, scrape, wallNormal, 60f);
            surface.Free();
            surface = null;

            ctx.Check(alongWall.Contacted && !alongWall.Crashed,
                $"the player rig scraped the vertical face and survived it vn={-alongWall.NormalIn:0.0} m/s");
            if (alongWall.Contacted)
            {
                ctx.Check(alongWall.NormalOut > 0.3f * -alongWall.NormalIn,
                    $"the same impulse fires on a wall, no surface test anywhere in it in={alongWall.NormalIn:0.00} out={alongWall.NormalOut:0.00} m/s");
                ctx.Check(Mathf.Abs(alongWall.VerticalOut - alongWall.VerticalIn) < 1f,
                    $"…and it is entirely horizontal: an altimeter reads nothing across the contact vy {alongWall.VerticalIn:0.00} → {alongWall.VerticalOut:0.00} m/s (CAP-14's vertical-face runs)");
                ctx.Note($"wall scrape: {alongWall.NormalIn:0.00} → {alongWall.NormalOut:0.00} m/s on the normal (e={alongWall.NormalOut / -alongWall.NormalIn:0.00}), vy {alongWall.VerticalIn:0.00} → {alongWall.VerticalOut:0.00}");
            }
        }
        finally
        {
            rig?.Free();
            surface?.Free();
            textures.Dispose();
        }
    }

    // The AI flavour of an airframe. The original spawns its AI aircraft from the AI def chain, never
    // the player one, and no such chain authors destroyable_parts, so an AI plane is ZONE-LESS: an
    // authored whole armor/health pair and no per-part ledger. Two halves, because the regressions
    // live in different places. The data half pins the resolver over all eleven airframes; the spawn
    // half pins the glue, since a null PlaneDamage is invulnerable and a drifted DefName misses the
    // stock-loadout table and flies unarmed. Both would ship green without this.
    [Suite("ai-plane-defs",
        "an AI aircraft resolves its OWN vehicle def for the damage model (BL-386): all eleven " +
        "airframes seed the authored whole armor/health pair with no destroyable_parts at all " +
        "and the AI seven-entry injure ladder, while the player def still supplies the loadout " +
        "key and the rig, and a real spawn comes out damageable, zone-less and armed")]
    internal static void AiPlaneDefs(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequirePlane(MarkerRig.PlayerAirframes.Select(a => a.Model).ToArray());

        // node name, AI def, authored pair, def-level injure entries. The pools are vehicle.json's
        // own (docs/formats/vehicle.md); the ladder is seven everywhere but the balmoral's eight.
        var airframes = new (string Node, string AiDef, float Pool, int Injure)[]
        {
            ("player_autogyro", "autogyro", 60f, 7),
            ("player_bhawk", "bloodhawk", 64f, 7),
            ("player_peacemaker", "peacemaker", 68f, 7),
            ("player_fury", "fury", 72f, 7),
            ("player_avenger", "avenger", 76f, 7),
            ("player_pfighter", "devastator", 80f, 7),
            ("player_brigand", "brigand", 84f, 7),
            ("player_kestrel", "kestrel", 84f, 7),
            ("player_fbrand", "firebrand", 88f, 7),
            ("player_warhawk", "warhawk", 96f, 7),
            ("player_balmoral", "balmoral", 100f, 8),
        };

        foreach (var (node, aiDef, pool, injure) in airframes)
        {
            var ai = PlaneStats.LoadForAi(ctx.Zrdr, node);
            ctx.Check(ai.AiDefName == aiDef, $"{node} resolves the AI def '{ai.AiDefName}' (want '{aiDef}')");
            ctx.Check(ai.VehicleHealth is { } h && Mathf.IsEqualApprox(h, pool)
                      && ai.VehicleArmor is { } a && Mathf.IsEqualApprox(a, pool),
                $"{aiDef} seeds its authored pair armor={ai.VehicleArmor:0.#} health={ai.VehicleHealth:0.#} (want {pool:0.#}/{pool:0.#})");
            ctx.Check(ai.DestroyableParts.Count == 0,
                $"{aiDef} is zone-less, destroyable_parts={ai.DestroyableParts.Count}");
            ctx.Check(ai.VehicleInjureAnims.Count == injure,
                $"{aiDef} carries the AI injure ladder: {ai.VehicleInjureAnims.Count} entries (want {injure})");

            // The identity split: the damage model moved, nothing else did. DefName still keys the
            // stock-loadout table (eleven player defs) and still feeds PlaneRoster's display name.
            var player = PlaneStats.Load(ctx.Zrdr, node);
            ctx.Check(ai.DefName == player.DefName && ai.AiDefName != ai.DefName,
                $"{node} keeps the player def '{ai.DefName}' as its identity while damage reads '{ai.AiDefName}'");
            // The turrets move with the damage model: an AI def carries the thirdp mounts alone,
            // under its own MSG_TUR_*_G3 titles, where the player def adds the firstp cockpit rig
            // and names MSG_TUR_P*_G3 entries that are a different, shorter-sighted gun.
            int aiThird = ai.TurretMounts.Count(m => !m.FirstPerson);
            int playerThird = player.TurretMounts.Count(m => !m.FirstPerson);
            ctx.Check(Mathf.IsEqualApprox(ai.FdSpeed, player.FdSpeed)
                      && Mathf.IsEqualApprox(ai.EnginePower, player.EnginePower)
                      && aiThird == playerThird,
                $"{node} flies the same plant and carries as many thirdp mounts on both loads (ai {aiThird}, player {playerThird})");
            ctx.Check(ai.TurretMounts.All(m => !m.FirstPerson)
                      && ai.TurretMounts.All(m => !m.Title.StartsWith("MSG_TUR_P", System.StringComparison.Ordinal)),
                $"…and the AI load names '{aiDef}'s own entries, not the player rig's: [{string.Join(", ", ai.TurretMounts.Select(m => m.Title))}]");
            ctx.Check(player.DestroyableParts.Count == 4 && player.VehicleHealth == null,
                $"…and the player load is untouched: {player.DestroyableParts.Count} zones, no authored pair");
        }

        // The Fury worked through: 90/90 summed over the player's four zones against the AI def's
        // authored 72/72, the ~20 % the original's enemies were missing.
        var furyAi = PlaneStats.LoadForAi(ctx.Zrdr, "player_fury");
        var furyPlayer = PlaneStats.Load(ctx.Zrdr, "player_fury");
        float summed = 0f;
        foreach (var p in furyPlayer.DestroyableParts)
            summed += p.MaxHp;
        ctx.Note($"fury hull: AI {furyAi.VehicleHealth:0.#} authored against {summed:0.#} summed over the player zones");

        // --- the spawn half: through the real spawner, the glue that can silently drop either the
        // damage ledger or the loadout.
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        FlightController? spawned = null;
        ProjectilePool? projectiles = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            projectiles = live;
            ctx.Host.AddChild(live);

            var spec = SessionSpec.Parse(System.Array.Empty<string>());
            var liveries = new LiveryResolver(spec.Aircraft, ctx.DataRoot);
            var inputs = new AircraftAssemblyResources
            {
                PlanesGamez = planesGamez,
                StatsFor = plane => PlaneStats.Load(ctx.Zrdr, plane),
                AiStatsFor = (plane, aiDef) => PlaneStats.LoadForAi(ctx.Zrdr, plane, aiDef),
                PaintRng = new RandomNumberGenerator(),
                Zrdr = ctx.Zrdr,
                StockLoadouts = StockLoadouts.Load(),
                WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
                Textures = textures,
                Shakes = ShakeDefs.Load(ctx.Zrdr),
            };

            var start = new Vector3(0f, 500f, 0f);
            var spawner = new FlightRoster(FlightRosterPolicy.From(spec), liveries, null!, ctx.Host, inputs, new FlightWorldBindings { Projectiles = live, Gamez = planesGamez }, new HumanRosterBindings());
            spawned = spawner.SpawnAi(new AiSpawn("player_fury", start, start + Vector3.Forward,
                AiPilot.HoldingCourse(start, start + Vector3.Forward)));

            // The regression that would otherwise arrive as "enemies are invulnerable": a zone-less
            // airframe passing a parts-only guard leaves Damage null and nothing can hurt it.
            ctx.Check(spawned.Damage != null,
                $"a zone-less AI Fury still carries a damage ledger");
            if (spawned.Damage is { } dmg)
            {
                ctx.Check(dmg.Parts.Count == 0, $"…with no zones: parts={dmg.Parts.Count}");
                // Two spawn-time modifiers stand between the authored 72 and this number, in the
                // engine's order: the difficulty scale on a spawn carrying no team (so not the
                // player's), then the per-spawn ±5 % around the scaled hull. Hence a band.
                float scaled = 72f * Difficulty.EnemyDurabilityFactor(spec.Aircraft.Difficulty);
                float lo = scaled * (1f - PlaneStats.AiSpawnJitterSpread);
                float hi = scaled * (1f + PlaneStats.AiSpawnJitterSpread);
                ctx.Check(dmg.WholeHealthMax >= lo && dmg.WholeHealthMax <= hi,
                    $"…seeded off the authored 72 scaled to {scaled:0.##} at difficulty {Difficulty.Label(spec.Aircraft.Difficulty)}, inside the jitter band: {dmg.WholeHealthMax:0.##} in [{lo:0.##}, {hi:0.##}]");
                ctx.Check(dmg.WholeHealthMax < summed * (1f - PlaneStats.AiSpawnJitterSpread),
                    $"…and strictly below the old summed-over-player-zones {summed:0.#}");
            }

            // The other silent one: DefName keys stock_loadouts.json, which holds the eleven player
            // defs alone. An AI def name there binds nothing and the plane flies with no guns.
            ctx.Check(spawned.Weapons.Loadout != null,
                $"the AI Fury is armed, its stock loadout still binds off the player def name");
        }
        finally
        {
            spawned?.Free();
            projectiles?.Free();
            textures.Dispose();
        }
    }

    // The per-spawn jitter where only a real spawn can show it: through FlightRoster, over the
    // session's shared per-airframe stats cache, read out as flown trajectory rather than as a field.
    // Two aircraft off one airframe, given the same pose and the same orders, must fly apart; the same
    // ordinal drawn again must fly the same line; and the cache must come out untouched, since every
    // later spawn and every human rig reads it.
    [Suite("ai-spawn-jitter",
        "the decoded per-spawn dynamics spread (C26) through the real spawner: two AI aircraft " +
        "off ONE airframe cache, given the same pose and the same orders, fly measurably apart " +
        "but by a few percent rather than as different aeroplanes; the same spawn ordinal drawn " +
        "again replays the same line (the --det property); and the shared per-airframe stats " +
        "every later spawn and every human rig reads come out unperturbed")]
    internal static void AiSpawnJitter(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        FlightController? flying = null;
        ProjectilePool? pool = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);

            var spec = SessionSpec.Parse(System.Array.Empty<string>());
            var liveries = new LiveryResolver(spec.Aircraft, ctx.DataRoot);
            // The one cache the real session holds: every aircraft below is built from THIS object.
            var shared = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
            var inputs = new AircraftAssemblyResources
            {
                PlanesGamez = planesGamez,
                StatsFor = _ => shared,
                // The same one object on both seams: this suite measures the jitter's spread over
                // a SHARED cache entry, so the AI flavour must not quietly become a second object.
                AiStatsFor = (_, _) => shared,
                PaintRng = new RandomNumberGenerator(),
                Zrdr = ctx.Zrdr,
                StockLoadouts = StockLoadouts.Load(),
                WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
                Textures = textures,
                Shakes = ShakeDefs.Load(ctx.Zrdr),
            };

            // One aircraft's flown displacement over a fixed window, straight and level on orders it never
            // has to correct, so what separates two runs is the plant, not the pilot. Freed at the end of its
            // own run: every run flies the same pose, and two aircraft there would be measuring a collision.
            var start = new Vector3(0f, 500f, 0f);
            Vector3 Fly(FlightRoster spawner)
            {
                var pilot = AiPilot.HoldingCourse(start, start + Vector3.Forward);
                var ai = spawner.SpawnAi(new AiSpawn(ctx.PlaneName, start, start + Vector3.Forward, pilot));
                flying = ai;
                for (int i = 0; i < 240; i++)
                    ai.SimStep(1f / 60f);
                var flown = ai.WorldPosition - start;
                flying = null;
                // Off the pool's roster first: a freed aircraft left on it is still traffic to the next.
                if (ai.Body is { } body)
                    live.UnregisterAircraft(body);
                ai.Free();
                return flown;
            }

            // Two ordinals off one spawner: two aeroplanes, same pose, same orders.
            var spawner1 = new FlightRoster(FlightRosterPolicy.From(spec), liveries, null!, ctx.Host, inputs, new FlightWorldBindings { Projectiles = live, Gamez = planesGamez }, new HumanRosterBindings());
            var first = Fly(spawner1);
            var second = Fly(spawner1);

            // A fresh spawner restarts at ordinal 0, and the draw is keyed by ordinal, so this is
            // the same aircraft as `first`, which is what a --det replay reproduces.
            var spawner2 = new FlightRoster(FlightRosterPolicy.From(spec), liveries, null!, ctx.Host, inputs, new FlightWorldBindings { Projectiles = live, Gamez = planesGamez }, new HumanRosterBindings());
            var replay = Fly(spawner2);

            float spread = (first - second).Length();
            ctx.Check(spread > 1f,
                $"two aircraft off one airframe fly apart on identical orders: {spread:0.00} m over 4 s ({first.Length():0.0} m against {second.Length():0.0} m)");
            ctx.Check(spread < 0.25f * first.Length(),
                $"…by a 5 % spread, not a different aeroplane: {spread / first.Length() * 100f:0.0} % of the distance flown");
            ctx.Check(first.IsEqualApprox(replay),
                $"the same spawn ordinal replays the same line: {(first - replay).Length():0.000} m apart");
            ctx.Check(Mathf.IsEqualApprox(shared.FdSpeed, PlaneStats.Load(ctx.Zrdr, ctx.PlaneName).FdSpeed)
                && Mathf.IsEqualApprox(shared.EnginePower, PlaneStats.Load(ctx.Zrdr, ctx.PlaneName).EnginePower),
                $"the session's shared airframe stats came out unperturbed fd_speed={shared.FdSpeed:0.###} thrust={shared.EnginePower:0.###}");
            ctx.Note($"jitter spread: {first.Length():0.0} / {second.Length():0.0} m flown in 4 s, {spread:0.00} m apart");
        }
        finally
        {
            flying?.Free();
            pool?.Free();
            textures.Dispose();
        }
    }

    // A static world plate for the graze runs, layer 1 (the world), placed once at its
    // final pose because a body MOVED after creation is invisible to space queries this frame.
    internal static StaticBody3D Plate(string name, Vector3 size, Vector3 at)
    {
        var body = new StaticBody3D { Name = name };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.GlobalTransform = new Transform3D(Basis.Identity, at);
        return body;
    }

    // The neighbour-splash repro pair on controlled geometry: a torpedo detonates against a thin wall
    // beside one end of a long neighbour whose transform origin sits outside the blast radius while
    // its near face sits well inside it. Origin-scored falloff reads zero splash, so a real fix scores
    // measurable splash, and the struck wall's own direct-hit damage stays unscaled either way.
    [Suite("blast-neighbor-shape",
        "splash falloff on a neighbour scores to its nearest collision-shape surface, not its " +
        "transform origin (BL-239)")]
    internal static void BlastNeighborShape(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"weapon definitions");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        if (OrdnanceSuites.PickWeapon(ctx, weapons, "wep_14", w => w.Torpedo) is not { } torpedo
            || torpedo.HealthDamage is not > 0f || torpedo.ImpactProximity is not > 0f)
        {
            ctx.Check(false, $"torpedo (wep_14) carries HEALTH_DAMAGE + IMPACT_PROXIMITY");
            return;
        }
        float fullDamage = torpedo.HealthDamage!.Value;
        float radius = torpedo.ImpactProximity!.Value;
        var detonation = new Vector3(0f, 0f, -10f);

        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        StaticBody3D? wall = null;
        StaticBody3D? neighbor = null;
        try
        {
            // The struck wall: a thin plate the round's raycast hits almost immediately.
            wall = new StaticBody3D { Name = "blast-test-wall" };
            wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(10f, 10f, 0.2f) } });
            wall.GlobalTransform = new Transform3D(Basis.Identity, detonation);
            ctx.Host.AddChild(wall);

            // The neighbour: a long body (a zeppelin gasbag/long building mesh, the shape the
            // original bug showed) whose CENTRE (transform origin) sits well past `radius`, while its near
            // face sits `nearFaceDistance` from the detonation, well inside `radius`.
            float nearFaceDistance = 2f;
            float halfLen = radius + 20f;
            neighbor = new StaticBody3D { Name = "blast-test-neighbor" };
            neighbor.AddChild(new CollisionShape3D
            { Shape = new BoxShape3D { Size = new Vector3(halfLen * 2f, 4f, 4f) } });
            neighbor.GlobalTransform = new Transform3D(Basis.Identity,
                detonation + new Vector3(nearFaceDistance + halfLen, 0f, 0f));
            ctx.Host.AddChild(neighbor);

            float originDistance = neighbor.GlobalPosition.DistanceTo(detonation);
            ctx.Check(originDistance > radius,
                $"repro precondition: the neighbour's transform origin sits outside the blast radius distance={originDistance:0.#} radius={radius:0.#}");

            var recorded = new List<(Node? Body, float Damage)>();
            pool = new ProjectilePool(textures, null, null)
            {
                DamageSink = (body, damage) => { recorded.Add((body, damage)); return true; },
            };
            ctx.Host.AddChild(pool);
            pool.Spawn(torpedo, new Transform3D(Basis.Identity, Vector3.Zero), Vector3.Zero);
            for (int i = 0; i < 120 && recorded.Count == 0; i++)
                pool.SimStep(1f / 60f);

            ctx.Check(recorded.Count > 0, $"the round reached and detonated on the wall");

            var wallHit = recorded.FirstOrDefault(r => r.Body == wall);
            ctx.Check(wallHit.Body == wall, $"the directly struck wall is in the damage report");
            if (wallHit.Body == wall)
            {
                ctx.Check(Mathf.IsEqualApprox(wallHit.Damage, fullDamage),
                    $"direct-hit damage stays full and unscaled by the blast falloff damage={wallHit.Damage:0.#} full={fullDamage:0.#}");
            }

            var neighborHit = recorded.FirstOrDefault(r => r.Body == neighbor);
            ctx.Check(neighborHit.Body == neighbor,
                $"a neighbour whose ORIGIN sits outside the blast radius still takes splash damage, scored to its nearest surface (BL-239), origin-scoring would have read zero here");
            if (neighborHit.Body == neighbor)
            {
                float expected = ProjectilePool.BlastDamage(fullDamage, radius, nearFaceDistance);
                ctx.Check(neighborHit.Damage > 0f && Mathf.Abs(neighborHit.Damage - expected) < 1f,
                    $"neighbour damage matches the shape-scored falloff from its near face expected={expected:0.#} actual={neighborHit.Damage:0.#}");
            }
        }
        finally
        {
            pool?.Free();
            wall?.Free();
            neighbor?.Free();
            textures.Dispose();
        }
    }

    // The engine note's two non-throttle terms, against the shipped curves and against the figures
    // CAP-10 measured off the original BEFORE the expression was read (BL-109). Decode:
    // docs/formats/vehicle.md, "The engine slot's pitch and gain are not throttle alone".
    // ⚠ The measured numbers are a CHECK on the decode, never its source. If one disagrees, the
    // coefficients still stand: they are read from the image and a recording may not contest them.
    [Suite("engine-note",
        "the engine slot's two non-throttle terms (BL-423): a sustained vertical dive drops the " +
        "note to 0.94 against the 0.9370 CAP-10 measured off the original, ±0.3 rad/s both RAISE " +
        "it by the +3.0 % that item measured because the term is a MAGNITUDE, a 4 rad/s roll " +
        "moves it not at all because the nose-axis component is dropped, a climb reads the " +
        "opposite sign to a dive off a real attitude, neither term is audible on the shipped " +
        "flat volume curve, the authored 1.5 parameter clamp holds a tumble, and the airframe " +
        "rattle beside the slot is a GATE at the shipped 1.0x fd_speed rather than a ramp: " +
        "silent a hair under it, full level at it and no louder a fifth of the way past")]
    internal static void EngineNote(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequirePlane("player_bhawk");
        var stats = PlaneStats.Load(ctx.Zrdr, "player_bhawk");

        // Everything below is quoted in PERCENT OF THE LEVEL BASELINE, so the shipped curve has to
        // be the one the decode assumes before any of it means anything.
        ctx.Check(Mathf.IsEqualApprox(stats.EnginePitch.MinY, 0.6f)
                  && Mathf.IsEqualApprox(stats.EnginePitch.MaxY, 1f),
            $"the shipped engine pitch curve spans {stats.EnginePitch.MinY:0.##}→{stats.EnginePitch.MaxY:0.##} (want 0.6→1)");
        ctx.Check(Mathf.IsEqualApprox(stats.EngineVolume.MinY, stats.EngineVolume.MaxY),
            $"…and its volume curve is FLAT at {stats.EngineVolume.MinY:0.##}, which is what makes the 0.26 term inert");

        // pitchable: the plain engine_sound definitions all carry FREQUENCY, which is what lets the
        // curve below reach the voice at all; the damaged and cockpit loops that do not are pinned
        // in the unit tier (EngineAudioModelTests).
        float Pitch(EngineDrive d) => EngineAudioCurves.Engine(stats, d, 1f, true).Pitch;
        float Volume(EngineDrive d) => EngineAudioCurves.Engine(stats, d, 1f, true).Volume;
        var level = new EngineDrive(1f, 0f, 0f);
        float baseline = Pitch(level);
        ctx.Check(Mathf.IsEqualApprox(baseline, 1f),
            $"full throttle, wings level, no rotation reads the curve's own top: {baseline:0.0000}");

        // Term (b). A vertical dive puts the nose at −1 in Y, and the original's `a` is −nose.Y, so
        // it reaches +1 and subtracts 0.15 of the parameter: 0.6 + 0.4·0.85 = 0.94.
        float dive = Pitch(new EngineDrive(1f, 0f, 1f));
        ctx.Note($"vertical dive reads {dive:0.0000} ({(dive - 1f) * 100f:+0.0;-0.0} %), against CAP-10's measured 0.9370 (−6.3 %)");
        ctx.Check(Mathf.IsEqualApprox(dive, 0.94f),
            $"a sustained vertical dive drops the note to {dive:0.0000} (want 0.94)");
        ctx.Check(Mathf.Abs(dive - 0.9370f) < 0.01f,
            $"…which lands within a point of the figure CAP-10 measured off the original, 0.9370");

        // Term (a). ⚠ Taken from OPPOSITE body rates, not from one drive quoted twice: the property
        // CAP-10 needed three takes to establish is that the transient is UNSIGNED, up for push and
        // pull alike, and only a magnitude of the rate can do that.
        var pullModel = new FlightModel(stats) { Throttle = 1f, BodyRates = new Vector3(0.3f, 0f, 0f) };
        var pushModel = new FlightModel(stats) { Throttle = 1f, BodyRates = new Vector3(-0.3f, 0f, 0f) };
        float pull = Pitch(EngineAudioCurves.DriveFrom(pullModel));
        float push = Pitch(EngineAudioCurves.DriveFrom(pushModel));
        ctx.Check(pull > baseline && Mathf.IsEqualApprox(pull, push),
            $"±0.3 rad/s both RAISE the note, to {pull:0.0000} pulling and {push:0.0000} pushing");
        ctx.Check(Mathf.Abs((pull - 1f) - 0.030f) < 0.005f,
            $"…by {(pull - 1f) * 100f:0.0} %, against CAP-10's measured +3.0 % transient");

        // ⚠ Roll is the arm that separates this from a plain rate magnitude: the original drops the
        // nose-axis component, so a fast roll must not move the note at all.
        var rolling = new FlightModel(stats) { BodyRates = new Vector3(0f, 0f, 4f) };
        var rollDrive = EngineAudioCurves.DriveFrom(rolling);
        ctx.Check(Mathf.IsEqualApprox(rollDrive.TurnRate, 0f),
            $"a 4 rad/s ROLL reads turn rate {rollDrive.TurnRate:0.000}, the nose-axis component is dropped");
        var pitching = new FlightModel(stats) { BodyRates = new Vector3(0.3f, 0f, 4f) };
        ctx.Check(Mathf.IsEqualApprox(EngineAudioCurves.DriveFrom(pitching).TurnRate, 0.3f),
            $"…while the same roll with 0.3 rad/s of pitch on top reads exactly the pitch rate");

        // The sign trap, taken off a real attitude rather than asserted: our nose is −Z, so a climb
        // has to come out NEGATIVE to match the original's own reading of its row 2.
        var climbing = new FlightModel(stats);
        climbing.Reset(Vector3.Zero, new Basis(Vector3.Right, Mathf.Pi / 4f), 100f, 1f);
        float climbA = EngineAudioCurves.DriveFrom(climbing).ClimbAttitude;
        ctx.Check(climbA < -0.5f,
            $"a 45° climb reads a={climbA:0.000}, negative as the original's row-2 decode says");
        ctx.Check(Pitch(new EngineDrive(1f, 0f, climbA)) > baseline,
            $"…so a climb RAISES the note where the dive above lowered it");

        // Both terms move the parameter; only pitch has a span to show it.
        ctx.Check(Mathf.IsEqualApprox(Volume(level), Volume(new EngineDrive(1f, 0.3f, 1f))),
            $"neither term is audible on volume against the flat curve: {Volume(level):0.0000} either way");

        // Boost REPLACES the parameters (the nitro flag, FlightModel.Boosting, sets it in flight).
        float boosted = Pitch(new EngineDrive(0f, 0f, 0f, Boosting: true));
        ctx.Check(Mathf.IsEqualApprox(boosted, stats.EnginePitch.Remap(1.25f)),
            $"boost pins the pitch parameter at 1.25 regardless of a closed throttle: {boosted:0.0000}");

        // The clamp is what stops a spin from running the note away.
        float spun = Pitch(new EngineDrive(1f, 50f, 0f));
        ctx.Check(Mathf.IsEqualApprox(spun, stats.EnginePitch.Remap(1.5f)),
            $"an absurd 50 rad/s tumble clamps at the authored 1.5 parameter: {spun:0.0000}");

        CheckRattleGate(ctx, stats);
    }

    // The own-ship engine slot walked through the damage phases on a real FlightAudio. Decode:
    // docs/formats/vehicle.md, "The damaged engine's phases". The phase lengths come from the
    // re-arm timer's constants, never from a listen, so a failure here is the port drifting.
    [Suite("engine-damage-phases",
        "the own-ship engine slot across heavy damage: the damage edge cuts the healthy loop on " +
        "that frame, the slot stays silent below the re-arm timer's 3 s floor, the damaged loop " +
        "starts by the 5 s ceiling at full level with no start ramp and then holds while it " +
        "sounds, snd_propstop on its own leaving it alone, a heal restores the healthy loop on the " +
        "same frame with no wait, and the spawn " +
        "and a respawn both start the healthy loop at the curve's full level on their first frame")]
    internal static void EngineDamagePhases(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Sounds, $"sound archive (soundsh)");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var soundDefs = SoundDefs.Load(ctx.Zrdr);
        var soundGroups = SoundDefs.LoadGroups(ctx.Zrdr);
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        ctx.Check(stats.DamagedEngineSound != null,
            $"{ctx.PlaneName} binds damaged_engine_sound={stats.DamagedEngineSound}");
        if (stats.DamagedEngineSound == null)
            return;

        using var archive = new SoundArchive(ctx.Sounds);
        var audio = new FlightAudio();
        audio.Setup(archive, soundDefs, stats, weapons, soundGroups);
        ctx.Host.AddChild(audio);
        try
        {
            const float dt = 1f / 60f;
            var drive = new EngineDrive(1f, 0f, 0f);
            // The level each start must reach on its own first frame: the throttle curve times the
            // definition's VOLUME, MixGain being 1. A start ramp would scale it by dt over its length.
            float curve = EngineAudioCurves.Engine(stats, drive, 1f, false).Volume;
            float healthyFull = curve * soundDefs[stats.EngineSound].Volume;
            float damagedFull = curve * soundDefs[stats.DamagedEngineSound].Volume;

            audio.Update(dt, drive, 1f, 1f);
            ctx.Check(audio.EngineSounding && Mathf.IsEqualApprox(audio.EngineGain, healthyFull),
                $"the spawn's first frame sounds the healthy loop at full level (gain={audio.EngineGain:0.0000}, full={healthyFull:0.0000})");
            for (int i = 1; i < 180; i++)
                audio.Update(dt, drive, 1f, 1f);
            ctx.Check(audio.EnginePhase == EngineSlotPhase.Healthy && audio.EngineSounding
                      && !audio.EngineHoldsDamagedStream,
                $"healthy flight sounds the healthy loop (phase={audio.EnginePhase}, sounding={audio.EngineSounding})");

            audio.Update(dt, drive, 1f, 0.1f);
            ctx.Check(audio.EnginePhase == EngineSlotPhase.Out && !audio.EngineSounding,
                $"the damage edge puts the engine out on that frame (phase={audio.EnginePhase}, sounding={audio.EngineSounding})");

            // Frame 1 was the edge; 3 s of frames at the 3.0 s floor never fire whatever the draw.
            int frame = 1;
            bool silent = true;
            for (; frame < 180; frame++)
            {
                audio.Update(dt, drive, 1f, 0.1f);
                silent &= audio.EnginePhase == EngineSlotPhase.Out && !audio.EngineSounding;
            }
            ctx.Check(silent, $"the slot stays silent for the timer's 3 s floor ({frame} frames)");

            int startFrame = -1;
            for (; frame < 320 && startFrame < 0; frame++)
            {
                audio.Update(dt, drive, 1f, 0.1f);
                if (audio.EnginePhase == EngineSlotPhase.Damaged)
                    startFrame = frame;
            }
            ctx.Check(startFrame >= 180 && startFrame <= 302,
                $"the damaged loop starts {startFrame * dt:0.00} s after the edge, inside the drawn 3 to 5 s threshold");
            ctx.Check(audio.EngineSounding && audio.EngineHoldsDamagedStream,
                $"…on the damaged_engine_sound stream, sounding");
            ctx.Check(Mathf.IsEqualApprox(audio.EngineGain, damagedFull),
                $"…at full level with no start ramp (gain={audio.EngineGain:0.0000}, full={damagedFull:0.0000})");

            bool held = true;
            for (int i = 0; i < 600; i++)
            {
                audio.Update(dt, drive, 1f, 0.1f);
                held &= audio.EnginePhase == EngineSlotPhase.Damaged && audio.EngineHoldsDamagedStream;
            }
            ctx.Check(held, $"a sounding damaged loop holds for 10 s, the stutter runs without a second restart");

            // The hookup film's stopprops, which carries the cue and reaches no engine slot.
            audio.OnEngineStop();
            ctx.Check(audio.EnginePhase == EngineSlotPhase.Damaged && audio.EngineSounding,
                $"snd_propstop alone leaves the engine loop as it is (phase={audio.EnginePhase}, sounding={audio.EngineSounding})");

            audio.Update(dt, drive, 1f, 1f);
            ctx.Check(audio.EnginePhase == EngineSlotPhase.Healthy && audio.EngineSounding
                      && !audio.EngineHoldsDamagedStream,
                $"a heal restores the healthy loop on the same frame (phase={audio.EnginePhase})");

            // The crash stops the loops and Update is not called while crashed, so the next Update
            // is the respawn's first frame.
            audio.OnCrash();
            audio.OnEngineStop();
            ctx.Check(!audio.EngineSounding, $"the crash stops the engine loop");
            audio.Update(dt, drive, 1f, 1f);
            ctx.Check(audio.EngineSounding && Mathf.IsEqualApprox(audio.EngineGain, healthyFull),
                $"the respawn's first frame sounds the healthy loop at full level (gain={audio.EngineGain:0.0000}, full={healthyFull:0.0000})");
        }
        finally
        {
            audio.QueueFree();
        }
    }

    // The cockpit loop's pitch option on a real FlightAudio, both states in one process. It is a
    // remake-only rule (docs/formats/vehicle.md, "The cockpit loop's pitch is a remake-only
    // rule"). Off must be the original's flat loop, and on must be the exterior curve rather than a
    // new one.
    [Suite("engine-cockpit-pitch",
        "the cockpit engine loop's pitch option: off, the cockpit loop plays at its own rate at idle " +
        "and at full throttle, as the original's refused frequency write leaves it; on, it takes " +
        "the exterior views' throttle curve, reading the plain loop's own idle and full-throttle " +
        "pitch; the plain loop is pitched either way, and the damaged loop stays at its own rate " +
        "with the option on, since the option reaches the cockpit swap alone")]
    internal static void EngineCockpitPitch(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Sounds, $"sound archive (soundsh)");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var soundDefs = SoundDefs.Load(ctx.Zrdr);
        var soundGroups = SoundDefs.LoadGroups(ctx.Zrdr);
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        ctx.Check(stats.CockpitEngineSound != null
                  && !EngineAudioCurves.SlotIsPitched(soundDefs, stats.CockpitEngineSound),
            $"{ctx.PlaneName} binds cockpit_engine_sound={stats.CockpitEngineSound}, which carries no FREQUENCY flag");
        if (stats.CockpitEngineSound == null)
            return;

        bool previous = FlightAudio.CockpitLoopPitched;
        using var archive = new SoundArchive(ctx.Sounds);
        var audio = new FlightAudio();
        audio.Setup(archive, soundDefs, stats, weapons, soundGroups);
        ctx.Host.AddChild(audio);
        try
        {
            const float dt = 1f / 60f;
            var idle = new EngineDrive(0f, 0f, 0f);
            var full = new EngineDrive(1f, 0f, 0f);
            float exteriorIdle = EngineAudioCurves.Engine(stats, idle, 1f, true).Pitch;
            float exteriorFull = EngineAudioCurves.Engine(stats, full, 1f, true).Pitch;
            ctx.Check(exteriorIdle < exteriorFull - 0.1f,
                $"the exterior curve spans {exteriorIdle:0.000} at idle to {exteriorFull:0.000} at full throttle");

            // Off: the original's flat loop. The first frame in the Cockpit view makes the swap.
            FlightAudio.CockpitLoopPitched = false;
            audio.Update(dt, idle, 0.5f, 1f, firstPersonView: true);
            float offIdle = audio.EnginePitch;
            audio.Update(dt, full, 0.5f, 1f, firstPersonView: true);
            float offFull = audio.EnginePitch;
            ctx.Check(audio.EngineHoldsCockpitStream && offIdle == 1f && offFull == 1f,
                $"off, the cockpit loop plays at its own rate (idle {offIdle:0.000}, full {offFull:0.000}, cockpit={audio.EngineHoldsCockpitStream})");

            // The Chase view is the control: the plain loop is pitched whatever the option says.
            audio.Update(dt, idle, 0.5f, 1f, firstPersonView: false);
            float chaseIdle = audio.EnginePitch;
            ctx.Check(!audio.EngineHoldsCockpitStream && Mathf.IsEqualApprox(chaseIdle, exteriorIdle),
                $"the Chase view's plain loop reads the exterior idle pitch with the option off ({chaseIdle:0.000})");

            // On: the next swap into the Cockpit view reads the option.
            FlightAudio.CockpitLoopPitched = true;
            audio.Update(dt, idle, 0.5f, 1f, firstPersonView: true);
            float onIdle = audio.EnginePitch;
            audio.Update(dt, full, 0.5f, 1f, firstPersonView: true);
            float onFull = audio.EnginePitch;
            ctx.Check(audio.EngineHoldsCockpitStream && Mathf.IsEqualApprox(onIdle, exteriorIdle)
                      && Mathf.IsEqualApprox(onFull, exteriorFull),
                $"on, the cockpit loop takes the exterior curve (idle {onIdle:0.000}, full {onFull:0.000})");

            // The damaged loop answers by its own flag even with the option on.
            int frame = 0;
            for (; frame < 400 && audio.EnginePhase != EngineSlotPhase.Damaged; frame++)
                audio.Update(dt, idle, 0.5f, 0.1f, firstPersonView: true);
            audio.Update(dt, idle, 0.5f, 0.1f, firstPersonView: true);
            ctx.Check(audio.EngineHoldsDamagedStream && audio.EnginePitch == 1f,
                $"with the option on, the damaged loop still plays at its own rate ({audio.EnginePitch:0.000} after {frame} frames)");
        }
        finally
        {
            FlightAudio.CockpitLoopPitched = previous;
            audio.QueueFree();
        }
    }

    // The engine duck under a voice line on a real MissionRadio, own-ship and AI engine voices.
    // Decode: docs/formats/vehicle.md, "A voice line ducks every engine". Every rate comes from
    // the decode's constants, so a failure here is the port drifting.
    [Suite("engine-voice-duck",
        "a queued voice line on air pulls every engine slot down at (1 - L)/s until its level meets " +
        "the authored limit L = 0.4, an objective cue going on air at the next radio step, a " +
        "combat line counting like a mission line, a respawn under the line starting at the ducked " +
        "level, the gain climbing back at (1 - L) x 0.1667/s once the queue is quiet, an in-range AI " +
        "engine stepping the same gain again and a culled one not, while an unducked control voice " +
        "holds full level throughout")]
    internal static void EngineVoiceDuckSuite(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Sounds, $"sound archive (soundsh)");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var soundDefs = SoundDefs.Load(ctx.Zrdr);
        var soundGroups = SoundDefs.LoadGroups(ctx.Zrdr);
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        float limit = stats.VoiceoverVolumeLimiter;
        // The limit is the record's own, and one unlike the compiled 0.5, so a reader that missed
        // the key cannot pass. The install pins the shipped 0.4 too.
        float? authoredLimit = SuiteConstants.PlayerGlobal(ctx.Zrdr, "voiceover_volume_limiter");
        ctx.Check(authoredLimit is { } authored && !Mathf.IsEqualApprox(authored, 0.5f) && Mathf.IsEqualApprox(limit, authored),
            $"player.zrd authors voiceover_volume_limiter={authoredLimit?.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) ?? "absent"}, over the compiled 0.5, read as {limit:0.000}");
        if (!ctx.SyntheticData)
        {
            ctx.Check(Mathf.IsEqualApprox(limit, 0.4f),
                $"player.zrd authors voiceover_volume_limiter={limit:0.000}, over the compiled 0.5");
        }

        using var archive = new SoundArchive(ctx.Sounds);
        AudioStream? Stream(string name) =>
            soundDefs.TryGetValue(name, out var d) ? archive.Find(d.WavName, d.Looped) : null;
        // A mission's own VO waits 45 s for the channel and a combat bark 0.5 s (docs/formats/sounds.md).
        // A combat line is a bark by its QUEUE wait. The install's own are the snd_id lines, taken
        // first there and pinned, so the battery keeps the line it always ducked under.
        string? missionLine = DuckLine(soundDefs, Stream, d => d.QueueSeconds >= 40f, 3.0);
        string? idLine = DuckLine(soundDefs, Stream,
            d => d.QueueSeconds < 1f && d.Name.StartsWith("snd_id", System.StringComparison.OrdinalIgnoreCase), 0.8);
        string? combatLine = idLine ?? DuckLine(soundDefs, Stream, d => d.QueueSeconds < 1f, 0.8);
        ctx.Check(missionLine != null && combatLine != null,
            $"a mission line of 3 s or more ({missionLine}) and a bark of 0.8 s or more ({combatLine})");
        if (!ctx.SyntheticData)
        {
            ctx.Check(missionLine != null && idLine != null,
                $"a mission line of 3 s or more ({missionLine}) and a combat line of 0.8 s or more ({idLine})");
        }
        if (missionLine == null || combatLine == null)
            return;
        ctx.Note($"lines: mission {missionLine} {Stream(missionLine)!.GetLength():0.00} s, combat {combatLine} {Stream(combatLine)!.GetLength():0.00} s");

        var radio = new MissionRadio(soundDefs, soundGroups, Stream);
        ctx.Host.AddChild(radio);
        float sfx = 1f;
        var duck = new EngineVoiceDuck(() => radio.OnAir != null, () => sfx);
        var ducked = new FlightAudio { VoiceDuck = duck };
        ducked.Setup(archive, soundDefs, stats, weapons, soundGroups);
        ctx.Host.AddChild(ducked);
        // The control: the same airframe's voice with no duck, under the same line.
        var control = new FlightAudio();
        control.Setup(archive, soundDefs, stats, weapons, soundGroups);
        ctx.Host.AddChild(control);
        AiEngineAudio? ai = null;
        try
        {
            const float dt = 1f / 60f;
            var drive = new EngineDrive(1f, 0f, 0f);
            float full = EngineAudioCurves.Engine(stats, drive, 1f, false).Volume
                * soundDefs[stats.EngineSound].Volume;
            float fall = 1f - limit;
            float rise = fall * EngineVoiceDuck.RecoveryFraction;
            const float eps = 1e-4f;

            // Radio first, as the session's step runs before the engines' frame.
            void Frame()
            {
                radio.Tick(dt);
                ducked.Update(dt, drive, 1f, 1f);
                control.Update(dt, drive, 1f, 1f);
                ai?.Update(dt, drive, 1f, 1f);
            }
            float Run(float seconds)
            {
                int n = Mathf.RoundToInt(seconds / dt);
                for (int i = 0; i < n; i++)
                    Frame();
                return n * dt;
            }
            void UntilOnAir()
            {
                for (int i = 0; i < 180 && radio.OnAir == null; i++)
                    Frame();
            }
            void UntilQuiet()
            {
                for (int i = 0; i < 60 * 120 && (radio.OnAir != null || radio.Pending > 0); i++)
                    Frame();
            }

            Run(0.5f);
            ctx.Check(duck.Gain == 1f && Mathf.IsEqualApprox(ducked.EngineGain, full),
                $"with the channel quiet the gain holds 1 and the engine sounds at full level (gain={duck.Gain:0.000})");

            ctx.Check(radio.Cue(missionLine, new System.Random(1)) == 1, $"the mission line {missionLine} queues");
            Frame();
            ctx.Check(radio.OnAir == missionLine, $"an objective cue goes on air at the next radio step, with no start delay (on-air={radio.OnAir})");
            float g0 = duck.Gain;
            float t = Run(0.5f);
            float expected = g0 - (fall * t);
            ctx.Check(Mathf.Abs(duck.Gain - expected) < eps,
                $"on air the gain falls at (1 - L)/s = {fall:0.00}/s: {duck.Gain:0.0000} after {t:0.00} s, expected {expected:0.0000}");
            ctx.Check(ducked.EngineGain < control.EngineGain * 0.8f && Mathf.IsEqualApprox(control.EngineGain, full),
                $"the ducked engine stands below the unducked control (ducked={ducked.EngineGain:0.0000}, control={control.EngineGain:0.0000})");

            Run(0.7f);
            ctx.Check(duck.Gain == limit && Mathf.IsEqualApprox(ducked.EngineGain, full * limit),
                $"at the effects level 1.0 the fall stops at L (gain={duck.Gain:0.0000}, engine={ducked.EngineGain:0.0000} of {full:0.0000})");

            // A spawn does not touch the gain, so the respawn's first frame starts ducked.
            ducked.OnCrash();
            ducked.OnEngineStop();
            Frame();
            ctx.Check(ducked.EngineSounding && Mathf.IsEqualApprox(ducked.EngineGain, full * limit),
                $"a respawn under the line starts at the ducked level (engine={ducked.EngineGain:0.0000})");

            UntilQuiet();
            ctx.Check(radio.OnAir == null, $"the mission line ends");
            float gq = duck.Gain;
            t = Run(3f);
            expected = gq + (rise * t);
            ctx.Check(Mathf.Abs(duck.Gain - expected) < eps,
                $"once quiet the gain climbs at (1 - L) x 0.1667/s = {rise:0.0000}/s: {duck.Gain:0.0000} after {t:0.00} s, expected {expected:0.0000}");
            Run(4f);
            ctx.Check(duck.Gain == 1f && Mathf.IsEqualApprox(ducked.EngineGain, full),
                $"…and is back at 1 inside the decoded 6 s (gain={duck.Gain:0.0000})");

            // The shipped effects level. The fall runs only while 0.5 x gain stands above L, so it
            // stops near L / 0.5 = 0.8.
            sfx = 0.5f;
            ctx.Check(radio.Speak(combatLine, new System.Random(2)) != null, $"the combat line {combatLine} queues");
            UntilOnAir();
            Run(0.5f);
            float floor = limit / sfx;
            ctx.Check(radio.OnAir == combatLine && duck.Gain <= floor && duck.Gain > floor - (fall * dt) - eps,
                $"a combat line ducks too, and at the effects level 0.5 the gain stops at {duck.Gain:0.0000}, where 0.5 x gain meets L (floor {floor:0.0000})");
            UntilQuiet();
            Run(3f);
            ctx.Check(duck.Gain == 1f, $"…and recovers to 1 (gain={duck.Gain:0.0000})");

            // A second aircraft in range steps the same global on the same frame, as the original's
            // per-vehicle routine does.
            sfx = 1f;
            ai = new AiEngineAudio { Name = "DuckAiEngine", VoiceDuck = duck };
            ctx.Host.AddChild(ai);
            ai.Setup(archive, soundDefs, stats);
            var aiAt = ai.GlobalPosition;
            var listener = aiAt;
            ai.Listeners = () => new[] { listener };
            radio.Cue(missionLine, new System.Random(3));
            UntilOnAir();
            g0 = duck.Gain;
            t = Run(0.25f);
            expected = g0 - (2f * fall * t);
            ctx.Check(Mathf.Abs(duck.Gain - expected) < eps,
                $"with an AI engine in range the gain falls twice as fast: {duck.Gain:0.0000} after {t:0.00} s, expected {expected:0.0000}");
            float aiFull = full;
            ctx.Check(ai.EngineSounding && ai.EngineGain < aiFull * 0.9f,
                $"…and the AI engine carries it (ai={ai.EngineGain:0.0000} of {aiFull:0.0000})");

            listener = aiAt + new Vector3(EngineAudioCurves.CullDistance * 2f, 0f, 0f);
            g0 = duck.Gain;
            t = Run(0.25f);
            expected = g0 - (fall * t);
            ctx.Check(Mathf.Abs(duck.Gain - expected) < eps && !ai.EngineSounding,
                $"past the cull the AI engine no longer steps it: {duck.Gain:0.0000} after {t:0.00} s, expected {expected:0.0000}");
        }
        finally
        {
            radio.Stop();
            ai?.QueueFree();
            control.QueueFree();
            ducked.QueueFree();
            radio.QueueFree();
        }
    }

    // The air-to-air hit chain on two real flight rigs driven by manual sim steps: body strike,
    // struck-shape to part mapping, armor-first damage, the decoded whole-vehicle kill rule, a
    // crashed plane's immunity, Downed attribution into a real VersusMatch, the VS respawn loop, and
    // the rocket proximity fuse and blast falloff. Full inventory: this module's architecture entry.
    // ⚠ The zero-self-hits negative case stays non-optional; without it a broken owner exclusion
    // arrives silently as "guns too strong".
    [Suite("air-to-air",
        "a round strikes the target plane's body, maps to the data part, moves armor/HP by the " +
        "weapon's own values, downs it when whole-vehicle health exhausts (a lone dead critical " +
        "part no longer kills: the decoded rule, D14) with the kill attributed through the " +
        "Downed event (never hits the shooter's own geometry), a rocket fuses on a passing " +
        "plane, blasting with falloff and attributing the kill, flies on past planes on its own " +
        "side while another Dogfight pilot's rocket still fuses, a burst beside the plane that " +
        "fired the round costs it nothing while a plane the same distance out takes the " +
        "falloff share, concentrated fire on ONE " +
        "bearing kills through the decoded redirect + whole-pool overflow (the 2026-08-14 " +
        "correction), and a Fury dies to a few HE rockets")]
    internal static void AirToAir(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        // The first gun carrying both damage magnitudes, data-driven, not a hardcoded id.
        WeaponDef? gun = weapons.All.FirstOrDefault(w =>
            w.IsGun && w.ArmorDamage is > 0f && w.HealthDamage is > 0f);
        ctx.Check(gun != null, $"a gun with ARMOR_DAMAGE and HEALTH_DAMAGE exists in the data");
        if (gun == null)
            return;
        float armorDmg = gun.ArmorDamage!.Value;
        float healthDmg = gun.HealthDamage!.Value;

        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var nose = stats.DestroyableParts.FirstOrDefault(p =>
            p.Name.Equals("nose", System.StringComparison.OrdinalIgnoreCase));
        ctx.Check(nose is { Critical: true }, $"{ctx.PlaneName} carries a critical nose part");
        if (nose == null)
            return;
        ctx.Check(nose.MaxArmor > 2f * armorDmg,
            $"precondition: nose armor {nose.MaxArmor:0} absorbs the two measured shots (2×{armorDmg:0.#})");

        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        FlightController? target = null;
        FlightController? shooter = null;
        FlightController? bystander = null;
        FlightController? witness = null;
        FlightController? fury = null;
        StaticBody3D? selfBlastPlate = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);

            FlightController BuildRig(int playerIndex, Vector3 pos)
            {
                var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
                var rig = new FlightController
                {
                    PlaneModel = model,
                    Collider = PlaneCollider.Build(model),
                    Damage = new PlaneDamage(stats.DestroyableParts),
                    PlayerIndex = playerIndex,
                    Weapons = { Projectiles = live },
                    Seat = { UseKeyboard = false, AllowPause = false },
                    // AI rigs on purpose: every check here reads a ledger, and the incoming-fire
                    // shield would discard the first seconds of gun damage on a HUMAN one. That
                    // rule is incoming-fire-cues' subject; this suite is about what a round does.
                    IsHumanPiloted = false,
                };
                rig.AddChild(model);
                // Nose on world -Z (identity attitude): plane-local == world - pos.
                rig.Setup(new FlightModel(stats), ctx.Camera, new CamParams(), pos, pos + Vector3.Forward);
                ctx.Host.AddChild(rig);
                return rig;
            }

            // Two rigs on a known bearing: the target on the origin column, the shooter well
            // abeam so its own test bursts cross nothing but its own airframe.
            var targetPos = new Vector3(0f, 500f, 0f);
            var shooterPos = new Vector3(500f, 500f, 0f);
            target = BuildRig(1, targetPos);
            shooter = BuildRig(0, shooterPos);
            ctx.Check(target.Body != null && shooter.Body != null,
                $"both rigs derived collider boxes and built an AircraftBody");
            if (target.Body == null || shooter.Body == null)
                return;
            ctx.Check(ProjectilePool.SurfaceIdOf(target.Body) == SurfaceRegistry.Default,
                $"an aircraft body reads as surface id {SurfaceRegistry.Default} (default), as every plane material's soil does in the original");

            // The kill-attribution seam, scored exactly the way GameSession does in --vs:
            // each rig's Downed report forwarded into a real (unlimited, untimed) VersusMatch,
            // a killer inside the roster is a kill, anything else a plain death.
            var match = new VersusMatch(2, killTarget: 0, timeLimit: 0f);
            void ScoreDowned(FlightController rig) => rig.Downed += (victim, killer) =>
            {
                if (killer is int k && k >= 0 && k < match.PlayerCount)
                    match.RegisterKill(k, victim);
                else
                    match.RegisterDeath(victim);
            };
            ScoreDowned(target);
            ScoreDowned(shooter);

            // The core claim, straight off the space state: a ray at the fuselage returns the
            // body, and the struck shape index maps back to a Parts entry.
            var space = live.GetWorld3D().DirectSpaceState;
            var probe = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
                targetPos + new Vector3(0f, 0f, -30f), targetPos, CollisionLayers.WorldAndAircraft));
            bool probeHitBody = probe.Count > 0 && ReferenceEquals(probe["collider"].Obj, target.Body);
            ctx.Check(probeHitBody, $"a ray at the fuselage returns the aircraft body");
            if (probeHitBody)
            {
                string probePart = target.Body.PartName(probe["shape"].AsInt32());
                ctx.Check(probePart == "fuselage",
                    $"the struck shape maps to the expected Parts entry part={probePart}");
            }

            bool Pristine(FlightController rig) => rig.Damage!.Parts.Values.All(
                p => p.Hp >= p.Def.MaxHp && p.Armor >= p.Def.MaxArmor);
            float Combined(FlightController rig) => rig.Damage!.Parts.Values.Sum(p => p.Hp + p.Armor);

            // One shot per call from `muzzlePos` along world +Z / -Z per the basis, then enough
            // manual sim steps to land it; leftovers (misses fly a full RANGE) are cleared so no
            // phase leaks rounds into the next.
            void FireOne(Transform3D muzzle, int shooterId, int steps)
            {
                live.Spawn(gun, muzzle, Vector3.Zero, shooterId);
                for (int i = 0; i < steps; i++)
                    live.SimStep(1f / 60f);
                live.Clear();
            }

            // ⚠ Run the negative case first, while both airframes are pristine: a burst fired forward through
            // the shooter's own airframe from 14 m behind its tail, owned by that same pilot. Broken owner
            // exclusion turns several of these into self-hits; correct exclusion registers none.
            var selfMuzzle = new Transform3D(Basis.Identity, shooterPos + new Vector3(0f, 0f, 14f));
            for (int i = 0; i < 25; i++)
                live.Spawn(gun, selfMuzzle, Vector3.Zero, shooter.PlayerIndex);
            for (int i = 0; i < 60; i++)
                live.SimStep(1f / 60f);
            live.Clear();
            ctx.Check(Pristine(shooter) && !shooter.Crashed,
                $"a burst through the shooter's own geometry registers zero self-hits");
            ctx.Check(Pristine(target), $"the abeam burst touched nothing else");

            // The measured hits: single rounds from 10 m ahead of the target's nose on the centerline, fired
            // by the opposing identity. Each registering round spends exactly one ARMOR_DAMAGE from the nose
            // pool and moves no other part, which is MapStruckPart naming the right one.
            var noseMuzzle = new Transform3D(
                Basis.LookingAt(Vector3.Back, Vector3.Up), targetPos + new Vector3(0f, 0f, -10f));
            var noseState = target.Damage!.Parts["nose"];
            for (int shot = 1; shot <= 2; shot++)
            {
                // One round per attempt; a round leaves dead straight, so this registers on the first try and the
                // retry is only a defensive margin against a near-miss. A registering round must move the pool by
                // exactly one ARMOR_DAMAGE quantum, which is the assertion.
                float before = noseState.Armor;
                int tries = 0;
                while (noseState.Armor >= before && tries < 5)
                {
                    tries++;
                    FireOne(noseMuzzle, shooter.PlayerIndex, 10);
                }
                if (tries > 1)
                    ctx.Note($"shot {shot} needed {tries} rounds");
                ctx.Check(Mathf.IsEqualApprox(noseState.Armor, nose.MaxArmor - shot * armorDmg),
                    $"shot {shot}: nose armor moved by the weapon's ARMOR_DAMAGE armor={noseState.Armor:0.##} expected={nose.MaxArmor - shot * armorDmg:0.##}");
                ctx.Check(Mathf.IsEqualApprox(noseState.Hp, nose.MaxHp),
                    $"shot {shot}: health untouched while armor absorbs hp={noseState.Hp:0.##}");
            }
            ctx.Check(target.Damage.Parts.Values.All(
                    p => p.Def == nose || (p.Hp >= p.Def.MaxHp && p.Armor >= p.Def.MaxArmor)),
                $"no part but the nose moved");

            // The kill under the decoded rule: whole-vehicle health exhausted, not one dead critical part.
            // Each zone is fired on its own bearing because a dead part keeps its collider and shields the far
            // side; per-zone budgets are derived from that zone's own pools, tripled for misses.
            int fired = 0;
            void ExhaustPart(string partName, Transform3D muzzle)
            {
                var st = target!.Damage!.Parts[partName];
                int partBudget = (int)(st.Def.MaxArmor / armorDmg + st.Def.MaxHp / healthDmg) * 3 + 20;
                int spent = 0;
                while (st.Hp > 0f && spent < partBudget)
                {
                    spent++;
                    FireOne(muzzle, shooter!.PlayerIndex, 8);
                }
                fired += spent;
                ctx.Check(st.Hp <= 0f, $"sustained fire empties the {partName} pools rounds={spent}/{partBudget}");
            }

            // A bearing straight through a named collider box's own centre (identity attitude:
            // plane-local == world − pos), from 30 m outside it along the firing axis, so the
            // wing rounds cross the wing at its real height/chord rather than the fuselage line.
            Transform3D BoxMuzzle(string boxName, bool leftSide, Vector3 fireDir)
            {
                Vector3 centre = Vector3.Zero;
                float best = -1f;
                foreach (var p in target!.Collider!.Parts)
                {
                    if (p.Name != boxName || (boxName == "wing" && (p.Local.Origin.X < 0f) != leftSide))
                        continue;
                    float span = Mathf.Abs(p.Local.Origin.X);
                    if (span > best)
                    {
                        best = span;
                        centre = targetPos + p.Local.Origin;
                    }
                }
                return new Transform3D(Basis.LookingAt(fireDir, Vector3.Up), centre - fireDir * 30f);
            }

            ExhaustPart("nose", noseMuzzle);
            // The retirement's own pin: the nose is a `critical` part and it is DEAD, under the
            // old any-critical-part rule this plane would be down. The decoded rule keeps it
            // flying until the whole vehicle's health is gone.
            ctx.Check(!target.Crashed,
                $"a lone dead critical part does not down the plane");
            ExhaustPart("tail", BoxMuzzle("tail", leftSide: false, Vector3.Forward));
            ExhaustPart("leftwing", BoxMuzzle("wing", leftSide: true, Vector3.Right));
            ctx.Check(!target.Crashed, $"three of four zones dead still flies");
            ExhaustPart("rightwing", BoxMuzzle("wing", leftSide: false, Vector3.Left));
            ctx.Check(target.Crashed,
                $"exhausting the last zone's health downs the plane (whole-vehicle health ≤ 0) rounds={fired}");
            ctx.Check(noseState.Hp <= 0f, $"the nose health pool is empty hp={noseState.Hp:0.##}");
            ctx.Note($"kill took {fired} rounds of {gun.Id} across all four zones (nose armor {nose.MaxArmor:0}/{armorDmg:0.#}, hp {nose.MaxHp:0}/{healthDmg:0.#})");
            ctx.Check(match.KillsOf(0) == 1 && match.DeathsOf(1) == 1,
                $"the weapon kill scored the shooter through the real Downed path kills(P1)={match.KillsOf(0)} deaths(P2)={match.DeathsOf(1)}");
            ctx.Check(match.KillsOf(1) == 0 && match.DeathsOf(0) == 0,
                $"nobody else's tally moved kills(P2)={match.KillsOf(1)} deaths(P1)={match.DeathsOf(0)}");

            // --- a crashed plane is out of the fight: its body is unhittable and further rounds
            // change nothing.
            float afterCrash = Combined(target);
            FireOne(noseMuzzle, shooter.PlayerIndex, 10);
            ctx.Check(Mathf.IsEqualApprox(Combined(target), afterCrash),
                $"a crashed plane soaks no further rounds");
            ctx.Check(match.KillsOf(0) == 1 && match.DeathsOf(1) == 1,
                $"rounds into a wreck report no second death kills(P1)={match.KillsOf(0)}");

            // A crash with no round behind it, the terrain/mid-air shape, is a death with a
            // null killer: a tally for the victim, a kill for nobody.
            target.Respawn();
            target.DebugForceCrash();
            ctx.Check(match.DeathsOf(1) == 2 && match.KillsOf(0) == 1 && match.KillsOf(1) == 0,
                $"a killer-less crash registers a death and no kill anywhere deaths(P2)={match.DeathsOf(1)}");

            // An unowned round that downs the plane is likewise a death with no killer. ⚠ Pre-empty the other
            // three zones with exact spends so no leftover reaches the whole pool; an overkill spend would
            // down the plane through the overflow before the burst.
            target.Respawn();
            void ExhaustAllButNose()
            {
                foreach (var p in target!.Damage!.Parts.Values)
                {
                    if (p.Def != nose)
                    {
                        target.Damage.Apply(p.Def.Name, 0f, p.Armor);
                        target.Damage.Apply(p.Def.Name, p.Hp, 0f);
                    }
                }
            }

            ExhaustAllButNose();
            int noseBudget = (int)(nose.MaxArmor / armorDmg + nose.MaxHp / healthDmg) * 3 + 20;
            fired = 0;
            while (!target.Crashed && fired < noseBudget)
            {
                fired++;
                FireOne(noseMuzzle, ProjectilePool.NoShooter, 8);
            }
            ctx.Check(target.Crashed, $"the unowned burst downed the plane rounds={fired}/{noseBudget}");
            ctx.Check(match.DeathsOf(1) == 3 && match.KillsOf(0) == 1 && match.KillsOf(1) == 0,
                $"an unowned round's kill is a death with no killer deaths(P2)={match.DeathsOf(1)} kills={match.KillsOf(0)}/{match.KillsOf(1)}");

            // The VS respawn loop, in sim frames. Default (AutoRespawnAfter null): a crash
            // waits for R, 4 s of crash-cam sim steps respawn nothing.
            for (int i = 0; i < 240; i++)
                target.SimStep(1f / 60f);
            ctx.Check(target.Crashed, $"without AutoRespawnAfter a crash waits for R (still down after 4 s)");

            // Armed at 3 s, what the session sets per rig in --vs: the timer runs from Crash in sim frames, so
            // the aircraft is still down just short of the mark and flying again within a frame or two of it,
            // and the respawn itself reports no death.
            target.Respawn();
            target.Rule = target.Rule with { AutoRespawnAfter = 3f };
            target.DebugForceCrash();
            int deathsAtCrash = match.DeathsOf(1);
            for (int i = 0; i < 175; i++)
                target.SimStep(1f / 60f);
            ctx.Check(target.Crashed, $"just short of the 3 s mark the plane is still on the crash cam");
            int extra = 0;
            while (target.Crashed && extra < 10)
            {
                extra++;
                target.SimStep(1f / 60f);
            }
            ctx.Check(!target.Crashed,
                $"the armed crash auto-respawns at the 3 s mark (step {175 + extra} of 180±5)");
            ctx.Check(match.DeathsOf(1) == deathsAtCrash && match.KillsOf(0) == 1,
                $"respawn emitted nothing, the death was reported at Crash deaths(P2)={match.DeathsOf(1)}");

            // Data-driven pick for the proximity fuse: a dumbfire, spread-free rocket whose blast radius
            // exceeds both its fuse distance and the suite's fixed pass gap. Equal ARMOR/HEALTH magnitudes
            // make the combined delta equal the scaled magnitude regardless of armor left (the carry-over rule).
            WeaponDef? rocket = weapons.All.FirstOrDefault(w =>
                w.IsRocket && w.DetonationDotProduct is null && w.CannonSpread is not > 0f
                && w.ArmorDamage is > 0f && w.HealthDamage is > 0f
                && w.DetonationDistance is > 8f
                && w.ImpactProximity is { } prox && prox >= 2f * w.DetonationDistance!.Value);
            ctx.Check(rocket != null,
                $"a fused rocket with a blast radius beyond its trigger distance exists in the data");
            if (rocket == null)
                return;
            float fuseRange = rocket.DetonationDistance!.Value;
            float blastRadius = rocket.ImpactProximity!.Value;
            float rocketDmg = rocket.ArmorDamage!.Value;
            ctx.Check(Mathf.IsEqualApprox(rocketDmg, rocket.HealthDamage!.Value),
                $"precondition: the rocket's two damage magnitudes are equal ({rocket.Id})");
            ctx.Note($"rocket phases use {rocket.Id} (fuse {fuseRange:0} m, blast {blastRadius:0} m, dmg {rocketDmg:0})");

            // The crossing line: level with the target nose's own nearest hull point, a fixed gap
            // ahead of its front face, the nearest box to any point on it is that front face, so
            // the detonation distance IS the gap and the struck part maps forward (the nose).
            const float FuseGap = 5f;
            ctx.Check(FuseGap < fuseRange && blastRadius >= 60f,
                $"precondition: the pass gap sits inside the fuse range and the radius leaves falloff room");
            target.Respawn();
            target.Body.NearestShape(targetPos + new Vector3(0f, 0f, -60f), out _, out var noseTip);
            var passPoint = new Vector3(noseTip.X, noseTip.Y, noseTip.Z - FuseGap);
            var crossMuzzle = new Transform3D(
                Basis.LookingAt(Vector3.Right, Vector3.Up), passPoint + new Vector3(-150f, 0f, 0f));

            // A third airframe straight below the pass: inside the blast radius but farther from
            // the detonation than the fused-on target, the nearer > farther falloff witness.
            bystander = BuildRig(2, passPoint + new Vector3(0f, -0.4f * blastRadius, 0f));

            void FireRocket(Transform3D muzzle, int shooterId, int steps = 30)
            {
                live.Spawn(rocket, muzzle, Vector3.Zero, shooterId);
                for (int i = 0; i < steps; i++)
                    live.SimStep(1f / 60f);
                live.Clear();
            }

            // --- a respawn restocks its own aeroplane and nothing else. The pool is the session's
            // one shared pool, so another pilot's round in it flies on.
            live.Spawn(rocket, crossMuzzle, Vector3.Zero, shooter.PlayerIndex);
            target.Respawn();
            var afterRespawn = new List<(Vector3 Pos, Vector3 Velocity)>();
            live.CollectLiveRounds(afterRespawn);
            live.Clear();
            ctx.Check(ReferenceEquals(target.Weapons.Projectiles, live) && afterRespawn.Count == 1,
                $"respawning P{target.PlayerIndex + 1} leaves P{shooter.PlayerIndex + 1}'s live round in the shared pool ({afterRespawn.Count} live)");

            // --- the fused pass: one rocket across the nose gap. The fuse must hold while the
            // round is still closing and pop at the closest approach, blasting the nose by the
            // weapon's own magnitudes under the linear falloff at exactly the gap distance.
            float beforeNear = Combined(target);
            float beforeFar = Combined(bystander);
            FireRocket(crossMuzzle, shooter.PlayerIndex);
            float movedNear = beforeNear - Combined(target);
            float expectedBlast = ProjectilePool.BlastDamage(rocketDmg, blastRadius, FuseGap);
            ctx.Check(Mathf.Abs(movedNear - expectedBlast) < 1f,
                $"the fused pass blasts by the falloff at the {FuseGap:0} m gap moved={movedNear:0.##} expected={expectedBlast:0.##}");
            ctx.Check(target.Damage.Parts.Values.All(
                    p => p.Def == nose || (p.Hp >= p.Def.MaxHp && p.Armor >= p.Def.MaxArmor)),
                $"the blast lands on the nearest box only, it maps to the nose");
            float movedFar = beforeFar - Combined(bystander);
            ctx.Check(movedFar > 0f && movedFar < movedNear,
                $"a farther plane inside the radius takes less nearer={movedNear:0.##} farther={movedFar:0.##}");
            ctx.Check(Pristine(shooter), $"the shooter's own plane took nothing from its own blast");

            // --- the same pass fired by nobody: an unowned round excludes no plane, so the
            // shooter's airframe, 500 m out, far beyond IMPACT_PROXIMITY, is a legal blast
            // candidate and still records nothing: zero outside the radius.
            target.Respawn();
            bystander.Respawn();
            FireRocket(crossMuzzle, ProjectilePool.NoShooter);
            ctx.Check(Combined(target) < beforeNear,
                $"an unowned rocket fuses like any other moved={beforeNear - Combined(target):0.##}");
            ctx.Check(Pristine(shooter), $"zero blast outside the radius (the shooter's plane, 500 m out)");

            // --- the fuse skips the round's whole side. Every rig keeps its per-pilot default team,
            // the Dogfight shape. The pass flies on only once the target and bystander join the
            // shooter's side, and a pilot-2 round still fuses on pilot 1.
            ctx.Check(shooter.Team == AimAssist.TeamOfPilot(0) && target.Team == AimAssist.TeamOfPilot(1)
                      && bystander.Team == AimAssist.TeamOfPilot(2)
                      && shooter.Team != target.Team && target.Team != bystander.Team,
                $"precondition: the three rigs are on three sides, as Dogfight pilots are (teams {shooter.Team}, {target.Team}, {bystander.Team})");
            int targetTeam = target.Team, bystanderTeam = bystander.Team;
            target.Respawn();
            bystander.Respawn();
            target.Team = shooter.Team;
            bystander.Team = shooter.Team;
            live.Spawn(rocket, crossMuzzle, Vector3.Zero, shooter.PlayerIndex);
            var wingPass = new List<(Vector3 Pos, Vector3 Velocity)>();
            bool passedWing = false;
            for (int i = 0; i < 60 && !passedWing; i++)
            {
                live.SimStep(1f / 60f);
                wingPass.Clear();
                live.CollectLiveRounds(wingPass);
                passedWing = wingPass.Count == 1 && wingPass[0].Pos.X > passPoint.X + fuseRange;
            }
            live.Clear();
            target.Team = targetTeam;
            bystander.Team = bystanderTeam;
            ctx.Check(passedWing && Pristine(target) && Pristine(bystander),
                $"a round passing two planes on its own side inside the fuse flies on past them (past={passedWing}), and neither takes a blast");

            target.Respawn();
            bystander.Respawn();
            float beforeVersus = Combined(target);
            FireRocket(crossMuzzle, bystander.PlayerIndex);
            ctx.Check(Combined(target) < beforeVersus,
                $"a pilot-{bystander.PlayerIndex} rocket (team {bystander.Team}) still fuses on pilot {target.PlayerIndex} (team {target.Team}) moved={beforeVersus - Combined(target):0.##}");

            // The attributed blast kill: fused passes across the critical nose until it zeroes, with the Downed
            // report carrying the shooter through the same seam the gun kill used. Counters entering this
            // phase: kills(P1)=1, deaths(P2)=4.
            target.Respawn();
            ExhaustAllButNose(); // attribution scaffolding again: the blast lands on the nose only
            int rockets = 0;
            int rocketBudget = (int)((nose.MaxArmor + nose.MaxHp) / expectedBlast) + 6;
            while (!target.Crashed && rockets < rocketBudget)
            {
                rockets++;
                FireRocket(crossMuzzle, shooter.PlayerIndex);
            }
            ctx.Check(target.Crashed,
                $"sustained fused passes exhaust the last zone rockets={rockets}/{rocketBudget}");
            ctx.Check(match.KillsOf(0) == 2 && match.DeathsOf(1) == 5,
                $"the blast kill scored the shooter through Downed kills(P1)={match.KillsOf(0)} deaths(P2)={match.DeathsOf(1)}");

            // --- a wreck is out of the fight for rockets too: it neither fuses a round nor
            // soaks its blast, and no second death is reported.
            float wreck = Combined(target);
            FireRocket(crossMuzzle, shooter.PlayerIndex);
            ctx.Check(Mathf.IsEqualApprox(Combined(target), wreck) && match.DeathsOf(1) == 5,
                $"a wreck neither fuses a rocket nor soaks its blast");

            // --- the launch trap: a rocket spawns INSIDE its shooter's own collision boxes.
            // Owner exclusion must keep it from fusing on or blasting its own plane at launch,
            // and the round must fly on and still fuse on the opponent downrange.
            target.Respawn();
            var aim = (passPoint - shooterPos).Normalized();
            var ownMuzzle = new Transform3D(Basis.LookingAt(aim, Vector3.Up), shooterPos);
            float tBefore = Combined(target);
            FireRocket(ownMuzzle, shooter.PlayerIndex, steps: 60);
            ctx.Check(Pristine(shooter) && !shooter.Crashed,
                $"a rocket fired from inside its own airframe never self-fuses or self-damages");
            ctx.Check(Combined(target) < tBefore,
                $"…and the same round flew on to fuse on the opponent moved={tBefore - Combined(target):0.##}");

            // --- the self-blast exemption carries the guns invariant onto the blast pass. A burst
            // the shooter cannot dodge, on a plate abeam and below it, costs it nothing. A second
            // plane the same distance out takes the falloff share.
            float abeam = fuseRange + 15f;
            var burstSite = shooterPos + new Vector3(-abeam, -6f, 0f);
            selfBlastPlate = Plate("self-blast-plate", new Vector3(4f, 0.2f, 4f), burstSite);
            ctx.Host.AddChild(selfBlastPlate);
            witness = BuildRig(4, burstSite + new Vector3(-abeam, 6f, 0f));
            var burstPoint = burstSite + new Vector3(0f, 0.1f, 0f);
            shooter.Body.NearestShape(burstPoint, out float selfRange, out _);
            witness.Body!.NearestShape(burstPoint, out float witnessRange, out _);
            ctx.Check(Mathf.Abs(selfRange - witnessRange) < 0.5f && witnessRange < blastRadius
                      && selfRange > fuseRange && witnessRange > fuseRange,
                $"precondition: both planes stand the same distance off the burst (shooter {selfRange:0.##} m, witness {witnessRange:0.##} m), inside the {blastRadius:0} m radius and outside the {fuseRange:0} m fuse");
            float beforeSelf = Combined(shooter);
            float beforeWitness = Combined(witness);
            int selfKills = match.KillsOf(0), selfDeaths = match.DeathsOf(0);
            var downMuzzle = new Transform3D(
                Basis.LookingAt(Vector3.Down, Vector3.Forward), burstSite + new Vector3(0f, 30f, 0f));
            FireRocket(downMuzzle, shooter.PlayerIndex, steps: 60);
            float movedWitness = beforeWitness - Combined(witness);
            float expectedWitness = ProjectilePool.BlastDamage(rocketDmg, blastRadius, witnessRange);
            ctx.Check(Mathf.Abs(movedWitness - expectedWitness) < 1f,
                $"a plane {witnessRange:0.##} m off the burst takes the falloff share moved={movedWitness:0.##} expected={expectedWitness:0.##}");
            ctx.Check(Mathf.IsEqualApprox(Combined(shooter), beforeSelf) && !shooter.Crashed,
                $"…while the plane that FIRED the round, the same distance out, takes nothing from its own blast");
            ctx.Check(match.KillsOf(0) == selfKills && match.DeathsOf(0) == selfDeaths,
                $"…and the exempt plane scores neither a death nor a kill of its own kills={match.KillsOf(0)} deaths={match.DeathsOf(0)}");
            ctx.Note($"self-blast: {rocket.Id} burst {selfRange:0.#} m off the plane that fired it and {witnessRange:0.#} m off the witness, which took {movedWitness:0.##} of {rocketDmg:0}");

            // The D14 correction (docs/org/vehicleDamage.md): concentrated fire on ONE bearing kills. Once the
            // nose dies the resolver redirects its hits to surviving zones and every unabsorbed leftover drains
            // the whole-vehicle pool, so a plane immortal to one-zone fire is the regression.
            target.Respawn();
            int oneZoneBudget = (int)(stats.DestroyableParts.Sum(p => p.MaxArmor + p.MaxHp)
                / Mathf.Min(armorDmg, healthDmg)) * 3 + 40;
            int oneZone = 0;
            while (!target.Crashed && oneZone < oneZoneBudget)
            {
                oneZone++;
                FireOne(noseMuzzle, shooter.PlayerIndex, 8);
            }

            ctx.Check(target.Crashed,
                $"concentrated fire on the nose bearing alone downs the plane rounds={oneZone}/{oneZoneBudget}");
            ctx.Note($"one-bearing kill took {oneZone} rounds of {gun.Id} (redirect + whole-pool overflow)");

            // The sponge below is one shipped airframe against one shipped rocket, so only the
            // install runs it.
            if (ctx.SyntheticData)
                return;

            // --- the user-reported sponge, decode-confirmed fix: a Fury dies to a few HE
            // rockets (wep_06 BOOM, 40 armor / 60 health), fired head-on from one bearing.
            // Each detonation reaches the plane through the blast pass at its nearest box.
            var he = weapons.Get("wep_06");
            ctx.Check(he is { ArmorDamage: 40f, HealthDamage: 60f },
                $"wep_06 carries the authored 40/60 damage pair");
            if (he == null)
                return;
            var furyStats = PlaneStats.Load(ctx.Zrdr, "player_fury");
            var furyPos = new Vector3(-900f, 500f, 0f);
            var furyModel = new PlaneBuilder(planesGamez, textures).Build("player_fury");
            fury = new FlightController
            {
                PlaneModel = furyModel,
                Collider = PlaneCollider.Build(furyModel),
                Damage = PlaneDamage.For(furyStats),
                PlayerIndex = 3,
                Weapons = { Projectiles = live },
                Seat = { UseKeyboard = false, AllowPause = false },
            };
            fury.AddChild(furyModel);
            fury.Setup(new FlightModel(furyStats), ctx.Camera, new CamParams(), furyPos,
                furyPos + Vector3.Forward);
            ctx.Host.AddChild(fury);
            ctx.Check(Mathf.IsEqualApprox(fury.Damage!.WholeHealthMax, 90f),
                $"the Fury's whole pool seeds as the sum over parts (25+25+20+20) max={fury.Damage.WholeHealthMax:0.#}");

            var heMuzzle = new Transform3D(
                Basis.LookingAt(Vector3.Back, Vector3.Up), furyPos + new Vector3(0f, 0f, -120f));
            int heRockets = 0;
            while (!fury.Crashed && heRockets < 12)
            {
                heRockets++;
                live.Spawn(he, heMuzzle, Vector3.Zero, shooter.PlayerIndex);
                for (int i = 0; i < 40; i++)
                    live.SimStep(1f / 60f);
                live.Clear();
            }

            ctx.Check(fury.Crashed && heRockets <= 8,
                $"a few HE rockets down a Fury rockets={heRockets} (the reported 9-rocket sponge is the regression)");
            ctx.Check(heRockets >= 2, $"…but not a single one rockets={heRockets}");
            ctx.Note($"the Fury fell to {heRockets} head-on wep_06 rockets on one bearing");
        }
        finally
        {
            pool?.Free();
            target?.Free();
            shooter?.Free();
            bystander?.Free();
            witness?.Free();
            fury?.Free();
            selfBlastPlate?.Free();
            textures.Dispose();
        }
    }

    // The team model: two distinct pilot indices can share one explicit FlightController.Team, which
    // the old AimAssist.TeamOfPilot stand-in made impossible by deriving a team from the pilot index.
    // Proves the plumbing end to end (ProjectilePool.CollectAircraft into AimAssist.Scan): a shooter's
    // scan snaps onto a same-index-range aircraft on a different team and never onto one sharing its
    // own. A round that reaches a teammate still costs it HP; there is no damage gate, only targeting.
    [Suite("team-model",
        "the B7 team model: two distinct pilot indices (real PlayerIndex values, not synthetic " +
        "ints) share one explicit FlightController.Team and a third sits on another, " +
        "impossible under the retired pilot-index-derived stand-in, the plumbed aim-assist " +
        "scan reads Team and snaps onto the enemy while refusing the teammate, and a real " +
        "fired round that reaches the teammate still costs it HP (Decision 3/A2: targeting is " +
        "gated, damage never is)")]
    internal static void TeamModel(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        WeaponDef? gun = weapons.All.FirstOrDefault(w => w.IsGun && w.ArmorDamage is > 0f);
        ctx.Check(gun != null, $"a gun with ARMOR_DAMAGE exists in the data");
        if (gun == null)
            return;

        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        FlightController? human = null;
        FlightController? wingman = null;
        FlightController? enemy = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);

            FlightController BuildRig(int playerIndex, Vector3 pos, int? team)
            {
                var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
                var rig = new FlightController
                {
                    PlaneModel = model,
                    Collider = PlaneCollider.Build(model),
                    Damage = new PlaneDamage(stats.DestroyableParts),
                    PlayerIndex = playerIndex,
                    Weapons = { Projectiles = live },
                    Seat = { UseKeyboard = false, AllowPause = false },
                    // The index says which: a shooter id at or past ShooterIdBase is an AI's. It
                    // matters to the friendly-fire round below, since the incoming-fire shield
                    // discards the first seconds of gun damage on a HUMAN rig.
                    IsHumanPiloted = playerIndex < FlightRoster.ShooterIdBase,
                };
                if (team is { } t)
                    rig.Team = t;
                rig.AddChild(model);
                rig.Setup(new FlightModel(stats), ctx.Camera, new CamParams(), pos, pos + Vector3.Forward);
                ctx.Host.AddChild(rig);
                live.RegisterAircraft(rig.Body!);
                return rig;
            }

            // Two DIFFERENT pilot indices (a human's and an AI's, well outside each other's range)
            // pinned to the SAME explicit team; a third index lands on a different one. Under the
            // retired stand-in every one of the three would have been its own team.
            var humanPos = new Vector3(0f, 500f, 0f);
            var wingPos = humanPos + new Vector3(200f, 0f, 0f);
            var enemyPos = humanPos + new Vector3(0f, 0f, -300f);
            human = BuildRig(0, humanPos, team: null); // the untouched default: TeamOfPilot(0)
            wingman = BuildRig(FlightRoster.ShooterIdBase, wingPos, team: AimAssist.PlayerTeam);
            enemy = BuildRig(FlightRoster.ShooterIdBase + 1, enemyPos, team: AimAssist.PlayerTeam + 1);
            ctx.Check(human.Team == wingman.Team && human.Team != enemy.Team,
                $"two distinct pilot indices share one explicit team, a third sits on another: human={human.Team} wingman={wingman.Team} enemy={enemy.Team}");

            // --- targeting: the plumbed scan (CollectAircraft -> AimAssist.Scan) reads Team, not
            // PlayerIndex, it snaps onto the team-2 enemy and refuses the team-1 wingman.
            var candidates = new AimCandidateSet();
            live.CollectAircraft(candidates);
            var scan = new AimScan
            {
                MuzzlePosition = humanPos,
                Forward = Vector3.Forward,
                Team = human.Team,
                Speed = 500f,
                RangeSquared = 1000f * 1000f,
                ConeCos = -1f, // whole forward hemisphere: only the team gate decides this scan
                Self = human,
            };
            bool found = AimAssist.Scan(scan, candidates, out var result);
            ctx.Check(found && ReferenceEquals(result.Source, enemy),
                $"the scan snaps onto the team-2 enemy and never the team-1 wingman found={found}");

            // --- A2's corroboration, fired for real: a team-1 round that reaches the team-1
            // wingman still costs it HP, because Decision 3/A2 gates targeting only, never damage.
            bool Pristine(FlightController rig) => rig.Damage!.Parts.Values.All(
                p => p.Hp >= p.Def.MaxHp && p.Armor >= p.Def.MaxArmor);
            var muzzle = new Transform3D(
                Basis.LookingAt((wingPos - humanPos).Normalized(), Vector3.Up), humanPos);
            for (int tries = 0; tries < 5 && Pristine(wingman); tries++)
            {
                live.Spawn(gun, muzzle, Vector3.Zero, human.PlayerIndex);
                for (int i = 0; i < 30; i++)
                    live.SimStep(1f / 60f);
                live.Clear();
            }
            ctx.Check(!Pristine(wingman),
                $"a team-1 round that reaches a team-1 wingman still costs it HP, no damage gate");
        }
        finally
        {
            pool?.Free();
            human?.Free();
            wingman?.Free();
            enemy?.Free();
            textures.Dispose();
        }
    }

    // The first radio line in name order whose definition the filter takes and whose clip lasts
    // at least the given length. Name order keeps the pick the same on every run.
    private static string? DuckLine(IReadOnlyDictionary<string, SoundDef> defs,
        System.Func<string, AudioStream?> stream, System.Func<SoundDef, bool> which, double minSeconds)
    {
        foreach (var def in defs.Values.Where(d => d.Queued && which(d))
                     .OrderBy(d => d.Name, System.StringComparer.Ordinal))
        {
            if (stream(def.Name) is { } s && s.GetLength() >= minSeconds)
                return def.Name;
        }
        return null;
    }

    // The rattle loop sits beside the engine slot, on the same speed fraction the whine's curves
    // read. ⚠ A ramp here is the regression. The block's volume_range is parsed into a global no
    // instruction reads. A 0→1 lift over 1.0→1.2x fd_speed then leaves the loop inaudible through
    // the speeds anyone actually flies. Decode: docs/org/shakes.md.
    private static void CheckRattleGate(TestContext ctx, PlaneStats stats)
    {
        float gate = stats.RattleSpeedGate;
        float? authored = SuiteConstants.PlayerGlobal(ctx.Zrdr, "speed_range", "rattle");
        ctx.Check(authored is { } a && Mathf.IsEqualApprox(gate, a),
            $"the rattle gate is the rattle block's own speed_range floor, {gate:0.###}x fd_speed (authored {authored?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "absent"})");
        ctx.Check(stats.RattleSound is { } rattle && SoundDefs.Load(ctx.Zrdr).ContainsKey(rattle),
            $"…on a definition the sound library holds, {stats.RattleSound}");
        if (!ctx.SyntheticData)
        {
            ctx.Check(Mathf.IsEqualApprox(gate, 1f),
                $"the shipped rattle gate is {gate:0.###}x fd_speed (want 1)");
            ctx.Check(stats.RattleSound == "snd_planeshake",
                $"…on the definition the rattle block names, {stats.RattleSound}");
        }

        float below = EngineAudioCurves.Rattle(stats, gate * 0.999f);
        float at = EngineAudioCurves.Rattle(stats, gate);
        float over = EngineAudioCurves.Rattle(stats, gate * 1.2f);
        ctx.Check(below == 0f, $"a hair under the gate the rattle is silent: {below:0.0000}");
        ctx.Check(Mathf.IsEqualApprox(at, EngineAudioCurves.RattleLevel()),
            $"…and reaches its full level the moment speed meets it: {at:0.0000}");
        ctx.Check(Mathf.IsEqualApprox(over, at),
            $"…with no ramp above it, {over:0.0000} a fifth of the way past against {at:0.0000}");

        // The original hands both loops the same 1.0. The port plays the rattle 1.3x the engine
        // slot's gain, a remake-only rule, so nothing about the rattle is quieter than the engine.
        float engine = EngineAudioCurves.Engine(stats, new EngineDrive(1f, 0f, 0f), 1f, true).Volume;
        ctx.Check(Mathf.IsEqualApprox(at, engine * 1.3f),
            $"…and sits 1.3x the engine slot's own gain, {at:0.0000} against {engine:0.0000}");
    }

    // A parked, stock-armed rig with its own airframe, collider and damage ledger. ⚠ The loadout
    // and the pilot go on BEFORE Setup: Setup respawns, and a respawn is what fills the magazines,
    // so a loadout bound afterwards leaves the guns dry. The camera is deliberately null, so
    // ViewMode reads PinnedViewMode and a suite can choose the view outright.
    private static FlightController BuildParkedRig(TestContext ctx, GameZ planesGamez,
        TextureArchive textures, PlaneStats stats, int playerIndex, Vector3 pos, Vector3 lookAt,
        ProjectilePool pool, LoadoutDef stock, WeaponDefs weapons, AiPilot? pilot, PilotBonus? bonus = null)
    {
        var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
        var rig = new FlightController
        {
            Bonus = bonus ?? PilotBonus.None,
            PlaneModel = model,
            Collider = PlaneCollider.Build(model),
            Damage = new PlaneDamage(stats.DestroyableParts),
            PlayerIndex = playerIndex,
            IsHumanPiloted = pilot == null,
            Pilot = pilot,
            Weapons = { Projectiles = pool },
            Seat = { UseKeyboard = false, PadDevices = System.Array.Empty<int>(), AllowPause = false },
        };
        rig.AddChild(model);
        rig.Weapons.Loadout = Loadout.Bind(stock, model, weapons);
        rig.Setup(new FlightModel(stats), null, new CamParams(), pos, lookAt);
        ctx.Host.AddChild(rig);
        rig.Held = true;
        rig.PlaceHeld(pos, lookAt);
        return rig;
    }

    // A gun burst from a shooter flying on at 100 m/s: a round a sim step for twenty steps, the set
    // committed after each. It returns how many round lights the set held over the burst, and the
    // nearest any of them stood to the shooter.
    private static (int Lit, float Nearest) BurstLights(TestContext ctx, TextureArchive textures,
        List<ProjectilePool> pools, WeaponDef gun, Transform3D muzzle, bool enhanced)
    {
        const float Dt = 1f / 60f;
        GraphicsMode.Set(enhanced);
        var flying = new Vector3(0f, 0f, -100f);
        var set = new WorldLights();
        var pool = new ProjectilePool(textures, null, null) { FirstPersonView = () => false };
        pools.Add(pool);
        ctx.Host.AddChild(pool);
        pool.BindPointLights(set);
        int lit = 0;
        float nearest = float.MaxValue;
        try
        {
            for (int step = 0; step < 20; step++)
            {
                var shooter = muzzle.Origin + (flying * (step * Dt));
                pool.Spawn(gun, new Transform3D(muzzle.Basis, shooter), flying, shooterId: 0);
                set.Begin();
                set.Commit(new[] { shooter });
                lit += set.CommittedPositions.Count;
                foreach (var at in set.CommittedPositions)
                    nearest = Mathf.Min(nearest, at.DistanceTo(shooter));
                pool.SimStep(Dt);
            }
        }
        finally
        {
            set.Dispose();
        }
        return (lit, nearest);
    }

    // A light channel holding a lit gunhit_lt and a lit he_light on one host, committed once: how many
    // of the two the set takes.
    private static int GunHitLightsCommitted(Node3D host)
    {
        var set = new WorldLights();
        var channel = new LightChannel(() => set, (_, _, _) => host, () => new[] { host.GlobalPosition },
            () => false, () => false, _ => false);
        var def = new AnimDefinition { Name = "3040slug_gunhit" };
        foreach (string name in new[] { "gunhit_lt", "he_light" })
        {
            channel.HandleLightState(new AnimEvent
            {
                Kind = "LightState",
                Data = new AnimData(new Dictionary<string, object?>
                {
                    ["name"] = name,
                    ["active_state"] = true,
                    ["range"] = new Dictionary<string, object?> { ["min"] = 0.5f, ["max"] = 21.25f },
                }),
            }, def, host);
        }
        channel.Tick(1f / 60f);
        int committed = set.CommittedPositions.Count;
        set.Dispose();
        return committed;
    }
}
