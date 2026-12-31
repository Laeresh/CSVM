using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A turret gunner's candidate scan over the whole of the engine's <c>VehicleList</c>,
/// the pool that holds AI ground and sea vehicles beside the aircraft (docs/org/targeting.md
/// "The turret gunner runs the same predicate"). Run against C1B/M03's four authored patrol
/// boats, with no aircraft in the scene at all, so an acquisition can only be a hull.</summary>
internal static class TurretVesselSuites
{
    private const string BoatChapter = "C1B";
    private const string BoatMission = "M03";
    private const string BoatDef = "patrolboat";
    private const string SitePattern = "test_vessel_gun";
    private const float StepDt = 1f / 30f;

    // Where the gun stands relative to the hull it should find: close enough that no shipped
    // DETECTION_RANGE can exclude it, far enough that the two are not coincident.
    private static readonly Vector3 GunOffset = new(0f, 25f, 80f);

    [Suite("turret-vessel-targets",
        "a turret gunner acquires a hostile surface hull (BL-626): with C1B/M03's four woken "
        + "patrol boats in the world and no aircraft anywhere in the scene, an emplacement on "
        + "the player's team locks the nearest hull and reports it as its tracked target, and "
        + "the same gun moved onto the hulls' own team acquires nothing, so the widened scan "
        + "still runs the one hostility predicate rather than shooting at everything afloat")]
    internal static void TurretVesselTargets(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures(BoatChapter);
        ctx.RequireData(texturesPath, $"{BoatChapter} textures");

        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var turretDefs = TurretDefs.Load(ctx.Zrdr);

        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        try
        {
            ctx.WithWorld(BoatChapter, collision: false, BoatMission, world =>
            {
                var worldRoot = world.Runtime.WorldRoot ?? world.Stage;
                var vessels = WakeVessels(ctx, world, BoatChapter, BoatMission, out int aircraftAsked);
                var boat = vessels.Vessels.FirstOrDefault();
                ctx.Check(boat != null && !boat.Inert,
                    $"{BoatChapter}/{BoatMission} builds a woken '{BoatDef}' hull to aim at");
                if (boat == null)
                {
                    return;
                }
                ctx.Check(boat.Team is int hullTeam && hullTeam != AimAssist.NeutralTeam,
                    $"the hull carries its block's team, so the predicate can admit it: {boat.Team}");

                var live = new ProjectilePool(textures, null, null) { SurfaceVehicles = vessels };
                pool = live;
                ctx.Host.AddChild(live);

                // The scan's own reading, before any gunner runs: the pool offers the hulls and
                // nothing else, so an acquisition below cannot be an aircraft in disguise.
                var scan = new AimCandidateSet();
                live.CollectVehicleList(scan);
                ctx.Same(vessels.Vessels.Count, scan.Vehicles.Count,
                    $"the pool's VehicleList is the hulls alone ({aircraftAsked} aircraft block(s) left unbuilt)");

                // A hand-placed emplacement beside the hull: an authored standalone entry with its
                // NODES/PARTS chain repointed at nodes built here, since this suite proves the
                // candidate class rather than a chapter's placement census.
                var siteNode = new Node3D { Name = SitePattern, Position = boat.Position + GunOffset };
                worldRoot.AddChild(siteNode);
                var pitchNode = new Node3D();
                pitchNode.SetMeta(BuiltNode.NameMeta, "pitch");
                siteNode.AddChild(pitchNode);
                var muzzleNode = new Node3D();
                muzzleNode.SetMeta(BuiltNode.NameMeta, "muzzle");
                siteNode.AddChild(muzzleNode);

                var gunDef = turretDefs.All.First(d => !d.Carried);
                gunDef.YawNode = null;
                gunDef.PitchNode = "pitch";
                gunDef.Firepoints = new[] { "muzzle" };
                gunDef.HealthyNode = null;
                gunDef.Team = AimAssist.PlayerTeam;
                gunDef.NodePatterns = new List<IReadOnlyList<string>>
                {
                    new List<string> { SitePattern },
                };
                var guns = TurretController.BuildEmplacements(turretDefs, weapons,
                    (name, _) => name == SitePattern
                        ? new[] { siteNode }
                        : Array.Empty<Node3D>(),
                    live);
                ctx.Check(guns.Length == 1, $"the hand-placed gun resolves turrets={guns.Length}");
                if (guns.Length != 1)
                {
                    return;
                }

                var gun = guns[0];
                gun.SetActivated(true);
                float reach = gun.WorldPosition.DistanceTo(boat.Position);
                ctx.Check(reach < gun.Def.DetectionRange,
                    $"the hull is inside the gun's DETECTION_RANGE: {reach:0} m of {gun.Def.DetectionRange:0} m");

                // Which hull it should find: the picker minimises range over the pool, and
                // C1B/M03's four boats patrol within sight of each other, so the answer is the
                // nearest of them rather than the one the gun was placed beside.
                var nearest = vessels.Vessels
                    .OrderBy(hull => gun.WorldPosition.DistanceTo(hull.Position))
                    .First();
                gun.SimStep(StepDt);
                ctx.Check(gun.Gate != TurretGate.NoTarget,
                    $"the gun acquires with only hulls in the world: gate={gun.Gate}");
                float missBy = gun.TargetPosition.DistanceTo(nearest.Centre);
                ctx.Check(missBy < 0.01f && nearest.Centre.Y > nearest.Position.Y + 1f,
                    $"the acquired target is the nearest hull '{nearest.Name}', {missBy:0.###} m from its middle, {nearest.Centre.Y - nearest.Position.Y:0.00} m over its origin");

                // Moved onto the hulls' own team, the same gun in the same place finds nothing:
                // the widening changed which pool is walked, not the predicate that admits an entry.
                gun.SetTeam(boat.Team ?? AimAssist.NeutralTeam);
                gun.SimStep(StepDt);
                ctx.Check(gun.Gate == TurretGate.NoTarget,
                    $"a gun on the hulls' own team acquires nothing: gate={gun.Gate}");

                ctx.Note($"a turret locks a hostile hull at {reach:0} m and drops it on a team change");
            });
        }
        finally
        {
            // The gun's site node hangs off the world root and goes with the world; only the pool
            // outlives it, on the harness host.
            if (pool != null && GodotObject.IsInstanceValid(pool))
            {
                pool.Free();
            }

            textures.Dispose();
        }
    }

    [Suite("turret-vessel-sight-line",
        "a CANNON gun's own sight line does not end in the water or the road a surface hull stands on: with C5/M01's world and "
        + "its colliders up, a gun placed on an open line to each parked boat and truck fires and strikes that hull")]
    internal static void TurretVesselSightLine(TestContext ctx)
    {
        const string chapter = "C5", folder = "M01";
        const float dt = 1f / 60f;
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures(chapter);
        ctx.RequireData(texturesPath, $"{chapter} textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var savedClock = GameClock.Current;
        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        try
        {
            ctx.WithWorld(chapter, collision: true, folder, world =>
            {
                var worldRoot = world.Runtime.WorldRoot ?? world.Stage;
                Place(worldRoot);
                var vessels = WakeVessels(ctx, world, chapter, folder, out _);
                Place(vessels);
                foreach (var hull in vessels.Vessels)
                    Place(hull.Body);

                var struck = new List<Node?>();
                var live = new ProjectilePool(textures, null, null)
                {
                    SurfaceVehicles = vessels,
                    DamageSink = (body, _) =>
                    {
                        struck.Add(body);
                        return true;
                    },
                };
                pool = live;
                ctx.Host.AddChild(live);
                GameClock.Current = new GameClock { Mode = GameClock.RunMode.FixedStep };
                var defs = TurretDefs.Load(ctx.Zrdr);
                var gun = TorpedoInterceptSuites.BuildGun(ctx, defs,
                    defs.All.First(d => !d.Carried && weapons.Get(d.WeaponName)?.Id == "wep_23"), weapons, live, Vector3.Zero, out var site);
                try
                {
                    if (gun == null)
                        return;

                    ctx.Check(vessels.Vessels.Select(h => h.Def).Distinct().Count() == 2, $"{chapter}/{folder} parks {vessels.Vessels.Count} hull(s), boats and trucks");
                    var space = ctx.Host.GetWorld3D().DirectSpaceState;
                    foreach (var hull in vessels.Vessels)
                    {
                        // The gunner takes the nearest hostile hull, so the others change sides for this one's turn.
                        foreach (var other in vessels.Vessels)
                            other.Team = other == hull ? InstantActionRuntime.EnemyTeam : AimAssist.PlayerTeam;
                        var own = new Godot.Collections.Array<Rid>(Bodies(hull.Body).Select(b => b.GetRid()));
                        var stand = Enumerable.Range(0, 24).Select(i => hull.Centre + (150f * Direction(i))).FirstOrDefault(from =>
                        {
                            using var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, hull.Centre, CollisionLayers.World, own));
                            return hit.Count == 0;
                        });
                        site.Position = stand;
                        int before = gun.ShotsFired;
                        live.Clear();
                        struck.Clear();
                        for (int i = 0; i < 240; i++)
                        {
                            GameClock.Current!.BeginFrame(dt);
                            gun.SimStep(dt);
                            live.SimStep(dt);
                        }
                        int hits = struck.Count(b => b != null && (b == hull.Body || hull.Body.IsAncestorOf(b)));
                        ctx.Check(stand != Vector3.Zero && gun.ShotsFired > before && hits > 0,
                            $"'{hull.Name}': {gun.ShotsFired - before} shot(s) from {site.Position - hull.Centre}, {hits} of {struck.Count} strike(s) on it ({gun.Gate})");
                    }
                }
                finally
                {
                    site.Free();
                }
            });
        }
        finally
        {
            GameClock.Current = savedClock;
            pool?.Free();
            textures.Dispose();
        }

        // Twelve bearings at 40 degrees over the hull, then twelve at 70.
        static Vector3 Direction(int i)
        {
            float elevation = Mathf.DegToRad(i < 12 ? 40f : 70f);
            return (Vector3.Back.Rotated(Vector3.Up, i * Mathf.Tau / 12f) * Mathf.Cos(elevation)) + (Vector3.Up * Mathf.Sin(elevation));
        }

        // A suite runs in one frame, so the space takes each body where its node stands by hand.
        static void Place(Node under)
        {
            foreach (var body in Bodies(under))
                PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
        }
        static IEnumerable<PhysicsBody3D> Bodies(Node under) => under.FindChildren("*", "PhysicsBody3D", true, false).OfType<PhysicsBody3D>();
    }

    // The mission's own surface blocks, built and awake. The aircraft half of the roster stays unbuilt on purpose.
    internal static SurfaceVehicleRuntime WakeVessels(TestContext ctx, TestWorld world, string chapter, string folder, out int aircraftAsked)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(chapter, folder);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(chapter);
        ctx.RequireData(missionZrdr, $"{chapter}/{folder} zrdr");
        ctx.RequireData(chapterZrdr, $"{chapter} zrdr");
        var director = CampaignDirector.Create(ObjectiveScript.Load(missionZrdr), MissionOf(ctx, chapter, folder), CampaignProfileDef.NewProfile("Guns"), null);
        var worldRoot = world.Runtime.WorldRoot ?? world.Stage;
        var vessels = new SurfaceVehicleRuntime(world.Gamez, world.Session.Builder.Scene, world.Runtime, VehicleDefs.Load(ctx.Zrdr), worldRoot);
        worldRoot.AddChild(vessels);
        int asked = 0;
        director.BuildRoster(new CampaignDirector.RosterInputs
        {
            ChapterZrdr = chapterZrdr,
            MissionZrdr = missionZrdr,
            Zrdr = ctx.Zrdr,
            MinAiActiveDist = AiSkills.Load(ctx.Zrdr).MinAiActiveDist,
            FindNodes = name => world.Runtime.FindNodes(name),
            Spawn = (_, _, _, _) =>
            {
                asked++;
                return null;
            },
            SpawnSurface = (plan, pos, forward) => vessels.Spawn(plan, pos, forward),
            Rng = new Random(1),
        });
        foreach (var hull in vessels.Vessels)
            hull.Wake();
        aircraftAsked = asked;
        return vessels;
    }

    private static CampaignMission MissionOf(TestContext ctx, string chapter, string folder)
    {
        foreach (var m in CampaignSequence.Load(ctx.Zrdr))
        {
            if (m.ChapterFolder.Equals(chapter, StringComparison.OrdinalIgnoreCase)
                && m.MissionFolder.Equals(folder, StringComparison.OrdinalIgnoreCase))
            {
                return m;
            }
        }

        throw new SuiteSkippedException($"{chapter}/{folder} is not in cm_sequence");
    }
}
