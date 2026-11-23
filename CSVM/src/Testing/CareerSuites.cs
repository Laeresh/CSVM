using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Suites for the career's sortie seam: what a generated strike stands in an original
/// world.</summary>
internal static class CareerSuites
{
    // A threat 3 strike that keeps its three targets, two of four flak and one reserve on Hawaii.
    // Most C3 strike seeds lose targets to the sea. The patrol is threat 3 with one reserve aircraft.
    private const ulong StrikeSeed = 70;
    private const ulong PatrolSeed = 3;

    // How many strike seeds the land suite stands in the built world.
    private const ulong StrikeSurvey = 50;

    // Hawaii's camp building and AA gun, both placed world content with a chapter-scope def.
    private static readonly string[] Models = { "unit31", "aagun01" };

    // Far from either original, on open ground or sea, which this suite does not care about.
    private static readonly Vector3 CopyAt = new(6000f, 200f, 6000f);

    [Suite("career-target-copy",
        "a strike target copied from a placed Hawaii model (camp building unit31, AA gun aagun01) gets a damage pool "
        + "of its own at the def's health, dies through its own death sequence to its destroyed pose, and leaves the "
        + "original standing at full health; the copied gun is adopted as an emplacement of its own, alive until the copy dies")]
    internal static void CareerTargetCopy(TestContext ctx)
    {
        // The mission-override form, which is never cached: this suite adds nodes to the world.
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        ctx.WithWorld("C3", collision: true, "M01", world =>
        {
            ProjectilePool? live = null;
            TurretEmplacementRuntime? emplacements = null;
            try
            {
                live = new ProjectilePool(world.Textures, null, null);
                ctx.Host.AddChild(live);
                emplacements = new TurretEmplacementRuntime(TurretDefs.Load(ctx.Zrdr), WeaponDefs.Load(ctx.Zrdr, null),
                    (pattern, scope) => world.Runtime.FindNodes(pattern, scope), live, world.Runtime.WorldRoot);
                foreach (string name in Models)
                {
                    CopyAndKill(ctx, world, name, emplacements);
                }
            }
            finally
            {
                emplacements?.Free();
                live?.Free();
            }
        });
    }

    [Suite("career-land-sites",
        "CSVM/data/career_land_sites.json lists exactly the C3 ground candidates the built world's ground probe finds on land, "
        + "so a generated strike, chosen before any world is built, never aims at the sea, and 50 threat 3 strikes drawn over land "
        + "keep every target through the placer's slope and clearance rules; on a mismatch the measured file is written to the scratch folder")]
    internal static void CareerLandSitesMatchTheWorld(TestContext ctx)
    {
        string chapter = CareerDirector.Chapter;
        ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter}'s world");
        var catalogue = CareerDirector.HarvestSites(ctx.Zrdr, ctx.ChapterZrdr(chapter), ctx.Data.LoadMissionZrdr);
        ctx.WithWorld(chapter, collision: true, world =>
        {
            var probe = WorldGroundProbe.ForScene(new GodotWorldQuery(world.Session.Root), world.Session.Builder.Scene);
            var land = catalogue.GroundCandidates.Where(c => probe.Sample(c.X, c.Z) is { Water: false }).ToList();
            ctx.Note($"{chapter}: {land.Count} of {catalogue.GroundCandidates.Count} ground candidates on land");

            // What the list buys: strikes drawn over land only keep their targets in the built world.
            var onLand = catalogue.WithGround(c => land.Contains(c));
            int short_ = 0, empty = 0;
            for (ulong seed = 1; seed <= StrikeSurvey; seed++)
            {
                var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, seed);
                var spec = MissionGenerator.Generate(contract, onLand, 1)!;
                var placed = GroundPlacer.Place(spec, probe);
                int wanted = spec.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab);
                int stood = placed.Placed.Count(t => t.Prefab != MissionGenerator.FlakPrefab);
                short_ += stood < wanted ? 1 : 0;
                empty += stood == 0 ? 1 : 0;
            }

            ctx.Note($"{StrikeSurvey} threat 3 strikes over land: {short_} lose a target to placement, {empty} lose every one");
            ctx.Check(short_ == 0, $"no strike drawn over land loses a target to placement ({short_} of {StrikeSurvey} did, {empty} lost all)");
            string measured = CareerLandSites.Write(new Dictionary<string, IEnumerable<GroundCandidate>> { [chapter] = land });
            string committedPath = System.IO.Path.Combine(ctx.RepoRoot, "CSVM", "data", "career_land_sites.json");
            string committed = System.IO.File.Exists(committedPath) ? System.IO.File.ReadAllText(committedPath).Replace("\r\n", "\n") : "";
            if (committed != measured)
            {
                System.IO.Directory.CreateDirectory(ctx.ScratchDir);
                string fresh = System.IO.Path.Combine(ctx.ScratchDir, "career_land_sites.json");
                System.IO.File.WriteAllText(fresh, measured);
                ctx.Check(false, $"the committed land sites differ from the world; the measured file is at {fresh}");
            }
        });
    }

    [Suite("career-sortie",
        "a --career-seed= session builds the generated sortie on C3/IA1 for a strike seed (70) and a patrol seed (3): "
        + "the captain at the spec's start and heading, every specced enemy spawned with the reserve inert until its trigger, "
        + "strike targets copied into the world with their flak adopted, awake and on the enemy team; the strike's every enemy "
        + "and target downed ends it with the primary met, and the patrol's captain down ends it with the primary not met")]
    internal static void CareerSortie(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(CareerDirector.Chapter), $"{CareerDirector.Chapter}'s world");
        FlySortie(ctx, StrikeSeed, Win);
        FlySortie(ctx, PatrolSeed, CaptainDown);
    }

    private static void FlySortie(TestContext ctx, ulong seed, Action<TestContext, GameSession, CareerDirector, FlightController> ending)
    {
        var savedClock = GameClock.Current;
        var spec = SessionSpec.Parse(new[] { $"--career-seed={seed}", "--det", "--mute", "--no-pads" });
        var pane = new SubViewport { Size = new Vector2I(320, 180), OwnWorld3D = true, World3D = new World3D(), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        var camera = new Camera3D();
        var sun = new DirectionalLight3D();
        pane.AddChild(camera);
        pane.AddChild(sun);
        ctx.Host.AddChild(pane);
        var paths = new BasePaths(RepoRoot: ctx.RepoRoot, DataRoot: ctx.DataRoot) { Game = ctx.Game, Data = ctx.Data };
        var session = new GameSession(spec, new LauncherContext
        {
            Decode = ctx.Decode,
            Paths = paths,
            ProbeRunner = new ProbeRunner(paths),
            CaptureDirector = new CaptureDirector(spec),
            MasterSeed = 1,
            Camera = camera,
            Orbit = new Flight.Camera.OrbitCamera(camera),
            Sun = sun,
            Env = new Godot.Environment(),
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
        });
        pane.AddChild(session);
        try
        {
            bool built = session.StartSession();
            if (!built || session.Career is not { } career || session.SeatRigs.FirstOrDefault()?.Controller is not { } captain)
            {
                ctx.Check(false, $"--career-seed={seed} builds a career sortie with a captain (built={built}, director={session.Career != null})");
                return;
            }

            var mission = career.Mission;
            ctx.Note($"--career-seed={seed}: {career.Contract.Job} threat {career.Contract.Threat}, {mission.Enemies.Count} enemies, {mission.Targets.Count} targets");
            ctx.Check(session.Spec.Chapter == CareerDirector.Chapter && session.Spec.Mission == "IA1" && session.InstantAction == null,
                $"the sortie flies {session.Spec.Chapter}/{session.Spec.Mission} with no Instant Action mission");
            ctx.Check(captain.WorldPosition.DistanceTo(mission.PlayerStart) < 1f && captain.NoseDirection.Dot(career.Start.Forward) > 0.999f,
                $"the captain starts {captain.WorldPosition.DistanceTo(mission.PlayerStart):0.00} m from the spec's start, nose on its heading");
            ctx.Same(mission.Enemies.Count, career.Enemies.Count, $"every specced enemy spawned");
            ctx.Check(career.Enemies.All(e => e.Flight.Wave == EnemyWave.Reserve ? e.Aircraft.Inert : e.Aircraft.InPlay),
                $"the first wave flies and the reserve stands inert ({career.Enemies.Count(e => e.Aircraft.Inert)} inert)");
            ending(ctx, session, career, captain);
        }
        finally
        {
            session.Free();
            pane.Free();
            GameClock.Current = savedClock;
        }
    }

    // A strike: the reserve waits for the first target, then every target and enemy down wins it.
    private static void Win(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        var targets = career.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        var flak = career.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
        ctx.Check(targets.Count > 0 && targets.All(t => t.Pool != null && t.Copy.IsInsideTree()),
            $"{targets.Count} target copies stand in the world, each with its own damage pool");
        ctx.Check(flak.All(f => f.Guns.Count > 0 && f.Guns.All(g => g.Activated && g.Team == InstantActionRuntime.EnemyTeam)),
            $"{flak.Count} flak copies, every adopted gun awake and on the enemy team");
        if (targets.Count == 0 || session.WorldRuntime is not { } world)
        {
            return;
        }

        var clutter = world.WorldRoot?.GetNodeOrNull<Node3D>("clutter");
        int standing = career.Targets.Sum(t => ClutterCull.Within(clutter, CraterShape.At(t.Copy.GlobalPosition,
            radius: GroundPlacer.Footprint(t.Prefab, CareerTunes.Default) + CareerDirector.VegetationClearance)));
        ctx.Check(standing == 0, $"no plant stands within {CareerDirector.VegetationClearance:0} m of any target's footprint ({standing} do)");

        bool reserve = career.Enemies.Any(e => e.Flight.Wave == EnemyWave.Reserve);
        career.Step(1f);
        ctx.Check(!career.ReserveReleased, $"the reserve holds before any target is destroyed");
        int offered = OfferedTargets(captain);
        ctx.Check(offered == targets.Count, $"the captain's target cycle offers every target as a live enemy objective ({offered} of {targets.Count})");
        Destroy(world, targets[0]);
        ctx.Check(OfferedTargets(captain) == targets.Count - 1, $"a destroyed target leaves the cycle ({OfferedTargets(captain)} offered)");
        career.Step(1f / 60f);
        ctx.Check(career.ReserveReleased && career.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve).All(e => e.Aircraft.InPlay),
            $"the first target destroyed releases the reserve ({(reserve ? "some" : "none")} specced)");
        foreach (var target in targets)
        {
            Destroy(world, target);
        }

        foreach (var (_, aircraft) in career.Enemies)
        {
            aircraft.DebugForceCrash();
        }

        career.Step(1f / 60f);
        ctx.Check(career.Ending is { PrimaryMet: true, CaptainDown: false } end && end.Met.Count == career.Mission.Objectives.Count,
            $"every target and enemy down ends the sortie won: primary {career.Ending?.PrimaryMet}, {career.Ending?.Met.Count} of {career.Mission.Objectives.Count} objectives");
    }

    // A patrol: the reserve waits for its delay, and the captain's loss ends the sortie unpaid.
    private static void CaptainDown(TestContext ctx, GameSession session, CareerDirector career, FlightController captain)
    {
        career.Step(1f);
        ctx.Check(!career.ReserveReleased && career.Ending == null, $"one second in, the reserve holds and the sortie flies");
        career.Step(career.Mission.ReserveDelaySeconds);
        ctx.Check(career.ReserveReleased && career.Enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve).All(e => e.Aircraft.InPlay),
            $"after {career.Mission.ReserveDelaySeconds} s the reserve is released");
        captain.DebugForceCrash();
        ctx.Check(career.Ending is { PrimaryMet: false, CaptainDown: true },
            $"the captain down ends the sortie with the primary not met: {career.Ending}");
    }

    // The live enemy objective sites the captain's own objective feed offers this frame.
    private static int OfferedTargets(FlightController captain)
    {
        var offered = new List<AimCandidate>();
        captain.TargetObjectives?.Invoke(offered);
        return offered.Count(c => c.Live && c.Team == InstantActionRuntime.EnemyTeam && c.Source is ObjectiveSite { Objective: true });
    }

    private static void Destroy(AnimRuntime world, CareerTarget target)
    {
        for (int hits = 0; !target.Destroyed && hits < 1000; hits++)
        {
            world.DamageAt(target.Pool!.Anchor, 5f);
        }
    }

    private static void CopyAndKill(TestContext ctx, TestWorld world, string name, TurretEmplacementRuntime emplacements)
    {
        var model = world.Gamez.FindByName(name);
        var original = world.Runtime.Destructibles.All.FirstOrDefault(i => AnimRuntime.NameOf(i.Anchor) == name);
        ctx.Check(model != null && world.Gamez.IsPlaced(model) && original != null,
            $"{name} is placed Hawaii content with a damage pool of its own");
        if (model == null || original == null || world.Session.Builder.Scene.BuildSubtree(model) is not { } copy)
        {
            return;
        }

        // The original's pose before, which a mission may already hide; the copy must not move it.
        var before = Pose(original.Anchor);
        copy.Name = name;
        copy.Position = CopyAt;
        world.Session.Root.AddChild(copy);
        var pool = world.Runtime.IndexSpawnedCopy(copy).FirstOrDefault(p => p.Anchor == copy || copy.IsAncestorOf(p.Anchor));
        ctx.Check(pool != null && pool != original && Mathf.IsEqualApprox(pool.MaxHealth, original.MaxHealth),
            $"{name}'s copy registered its own pool at {pool?.MaxHealth ?? 0f:0} HP (the original's is {original.MaxHealth:0})");
        if (pool == null)
        {
            return;
        }

        // Only a gun has an ai.zrd site; a building adopts nothing and leaves the world's count alone.
        int before0 = emplacements.Count;
        var guns = emplacements.Adopt(copy);
        bool gun = name.StartsWith("aagun", System.StringComparison.Ordinal);
        ctx.Check(gun ? guns.Count == 1 && guns[0].Site is { } site && (site == copy || copy.IsAncestorOf(site)) && guns[0].Alive : guns.Count == 0,
            $"{name}'s copy adopted {guns.Count} emplacement(s){(gun ? ", standing on the copy and alive" : "")} ({before0} before, {emplacements.Count} after)");

        int hits = 0;
        while (pool.Status != DestructibleRegistry.State.Destroyed && hits < 100)
        {
            hits++;
            world.Runtime.DamageAt(pool.Anchor, 5f);
        }

        for (int i = 0; i < 60; i++)
        {
            world.Runtime.Advance(1f / 60f);
        }

        ctx.Check(pool.Status == DestructibleRegistry.State.Destroyed, $"{name}'s copy died after {hits} hits of 5");
        ctx.Check(guns.All(g => !g.Alive), $"{name}'s adopted emplacement died with the copy");
        ctx.Check(original.Status == DestructibleRegistry.State.Healthy && Mathf.IsEqualApprox(original.Health, original.MaxHealth),
            $"{name}'s original stands untouched ({original.Status}, {original.Health:0}/{original.MaxHealth:0} HP)");
        var (copyHealthy, copyDestroyed) = Pose(copy);
        var after = Pose(original.Anchor);
        ctx.Check(copyHealthy == 0 && copyDestroyed > 0,
            $"{name}'s copy took its destroyed pose ({copyHealthy} healthy, {copyDestroyed} destroyed nodes shown)");
        ctx.Check(after == before && before.Healthy > 0 && before.Destroyed == 0,
            $"{name}'s original keeps its pose ({after.Healthy} healthy, {after.Destroyed} destroyed nodes shown, {before.Healthy} and {before.Destroyed} before)");
        ctx.Note($"{name}: copy at {CopyAt} died in {hits} hits of 5 HP; the original kept its pose");
    }

    // How many nodes named healthy and destroyed under root have their own visible flag set. The
    // death sequence flips those flags, so the count holds even under an ancestor a mission hides.
    private static (int Healthy, int Destroyed) Pose(Node3D root)
    {
        int healthy = 0, destroyed = 0;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is Node3D { Visible: true } n3)
            {
                string named = AnimRuntime.NameOf(n3);
                healthy += named == "healthy" ? 1 : 0;
                destroyed += named == "destroyed" ? 1 : 0;
            }

            foreach (var child in n.GetChildren())
            {
                stack.Push(child);
            }
        }

        return (healthy, destroyed);
    }
}
