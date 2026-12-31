using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Net;
using CSVM.Session.Objectives;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A rocket's fuse on the object its pilot had selected at the launch, for every class of target that is not an
/// aircraft. Decode: docs/org/ordnanceTypes.md "Three independent ways a round ends".</summary>
internal static class SelectedTargetFuseSuites
{
    private const string Chapter = "C1B";
    private const string Mission = "M03";
    private const float Dt = 1f / 60f;

    // The generator hut fills every line past it, and the lighthouse's marker point hangs beside its tower. The
    // lifeboat is small and in the open, so a pass can also splash it.
    private static readonly string[] Structures = { "powerhut", "litehouse", "lifeboat" };
    private static readonly float[] Passes = { 0f, 5f, 10f, 14f };

    [Suite("selected-target-fuse",
        "a rocket bursts within DETONATION_DISTANCE of the object its pilot has selected, over C1B/M03's world: a zeppelin's "
        + "engine and gas bag, a building through its objective site, a patrol boat of the round's own side, which no other fuse "
        + "covers, and a torpedo in flight; the same pass with nothing selected flies on, and so does one whose target dies on "
        + "the way. The notes hold what wep_06 and wep_05 deal to each, aimed straight and passing 5, 10 and 14 m off")]
    internal static void SelectedTargetFuse(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterTextures(Chapter), $"{Chapter} textures");
        var missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        if (OrdnanceSuites.PickWeapon(ctx, weapons, "wep_06", w => w.HighExplosive) is not { } explosive
            || OrdnanceSuites.PickWeapon(ctx, weapons, "wep_05", w => w.IsRocket) is not { } piercing
            || OrdnanceSuites.PickWeapon(ctx, weapons, "wep_14", w => w.Torpedo) is not { } torpedo)
        {
            ctx.Check(false, $"wep_06, wep_05 and wep_14 all resolve");
            return;
        }

        ctx.WithWorld(Chapter, collision: true, Mission, world =>
        {
            var runtime = world.Runtime;
            ZeppelinRuntime? zeps = null;
            ProjectilePool? pool = null;
            try
            {
                var vessels = TurretVesselSuites.WakeVessels(ctx, world, Chapter, Mission, out _);
                zeps = new ZeppelinRuntime(Zeppelins.Load(missionZrdr),
                    name => runtime.FindNodes(name).FirstOrDefault(), AiNets.Load(ctx.ChapterZrdr(Chapter)));
                zeps.WireDamage(runtime);
                pool = new ProjectilePool(world.Textures, null, null, flyoutGamez: world.Gamez, flyoutScene: world.Session.Builder.Scene)
                {
                    WorldDamageGate = zeps.GateWeaponDamage,
                };
                ctx.Host.AddChild(pool);
                ctx.SyncPhysics();
                var range = new FiringRange(ctx, pool, new[] { explosive, piercing });

                var hull = Zeppelins.Load(missionZrdr)[0];
                var host = runtime.FindNodes(hull.Node).FirstOrDefault();
                Structure(range, runtime, Part(runtime, hull.Engines[0], host));
                Structure(range, runtime, Part(runtime, "gasbag3", host), passes: false);
                var sites = new List<AimCandidate>();
                new ObjectiveSites(ctx.Data.Messages, MissionTargets.Objectives(Structures), runtime).Collect(sites);
                ctx.Same(Structures.Length, sites.Count, $"every flagged structure is offered as an objective site");
                foreach (var site in sites.Select(s => s.Source).OfType<ObjectiveSite>())
                    Structure(range, runtime, Part(runtime, site.Node, null), site, passes: site.Node != Structures[0]);
                // One boat of the four, out on open water: at the dock a round for one bursts on the sweep over another.
                var boat = vessels.Vessels[0];
                pool.SurfaceVehicles = new OneBoat(new[] { boat });
                boat.Body.GlobalPosition = new Vector3(-4600f, boat.Position.Y, -10100f);
                ctx.SyncPhysics();
                Boat(range, runtime, boat);
                range.FusesOnSentPoint();
                Torpedo(range, torpedo);
            }
            finally
            {
                pool?.Free();
                zeps?.Free();
            }
        });
    }

    private static DestructibleRegistry.Instance? Part(AnimRuntime runtime, string node, Node3D? under) =>
        runtime.FindNodes(node, under).SelectMany(n => runtime.Destructibles.PoolsOn(n)).FirstOrDefault();

    // `site` is what the player's selection holds for a flagged structure; a zeppelin's part is held as its pool.
    private static void Structure(FiringRange range, AnimRuntime runtime, DestructibleRegistry.Instance? pool, ObjectiveSite? site = null, bool passes = true)
    {
        range.Ctx.Check(pool != null, $"{Chapter}/{Mission} holds the structure on a pool");
        if (pool == null)
            return;
        range.Owns = body => ReferenceEquals(runtime.Destructibles.Resolve(body), pool);
        object held = site ?? (object)pool;
        range.Aim(TargetPool.TargetLabel(held), site?.Position ?? pool.Centre);
        range.Table(() => held, AimAssist.PlayerTeam);
        if (passes)
            range.Fuses(() => held, AimAssist.PlayerTeam, () => pool.Status = DestructibleRegistry.State.Destroyed);
        pool.Status = DestructibleRegistry.State.Healthy;
    }

    private static void Boat(FiringRange range, AnimRuntime runtime, SurfaceVehicle boat)
    {
        range.Owns = body => body != null && boat.Body.IsAncestorOf(body) && runtime.Destructibles.Resolve(body) != null;
        range.Aim("boat", boat.Centre);
        range.Table(() => boat, AimAssist.PlayerTeam);
        // On the boat's own side the sweep over hostile hulls is out of it, so the burst is the selection's.
        range.Fuses(() => boat, boat.Team ?? AimAssist.NeutralTeam, () =>
        {
            runtime.Destructibles.Resolve(boat.Body)!.Status = DestructibleRegistry.State.Destroyed;
            boat.Step(0f);
        });
    }

    private static void Torpedo(FiringRange range, WeaponDef torpedo)
    {
        // Struck from its launch on, so each shot need not wait out the 300 m before the intersect bit is set.
        torpedo.RangeMinimum = null;
        range.Owns = _ => false;
        range.Quarry = torpedo;
        range.Aim("torpedo in flight", new Vector3(0f, 3000f, 0f));
        range.Table(() => range.Flying, AimAssist.PlayerTeam);
        range.Fuses(() => range.Flying, AimAssist.PlayerTeam, () => range.Flying!.Spend(1000f, 1000f));
    }

    private sealed record OneBoat(IReadOnlyList<ISurfaceHull> Vessels) : ISurfaceVehicles
    {
        public void CollectVehicles(AimCandidateSet into)
        {
        }
    }

    // One target and the lines past it. Every shot is recorded and none is spent, so each meets the target as the mission built it.
    private sealed class FiringRange
    {
        private const float RunIn = 200f;     // m a round starts short of the target
        private const float RunOut = 80f;     // m it is followed past it
        private const float Stagger = 2f;     // m between two starts, ten of them over one 20 m step
        private const int Starts = 10;

        private readonly ProjectilePool _pool;
        private readonly WeaponDef[] _rockets;
        private readonly List<(Vector3 Pos, Vector3 Velocity)> _rounds = new();
        private readonly (Vector3 From, Vector3 Dir)?[] _lines = new (Vector3, Vector3)?[Passes.Length];
        private string _name = "";
        private Vector3 _at;
        private float _dealt;

        public FiringRange(TestContext ctx, ProjectilePool pool, WeaponDef[] rockets)
        {
            Ctx = ctx;
            _pool = pool;
            _rockets = rockets;
            pool.DamageSink = (body, damage) =>
            {
                _dealt += Owns(body) ? damage : 0f;
                return true;
            };
        }

        public TestContext Ctx { get; }

        public Func<Node?, bool> Owns { get; set; } = _ => false;

        // The torpedo flown past the point instead of a target standing on it, and the one now in flight.
        public WeaponDef? Quarry { get; set; }

        public ProjectilePool.Flyout? Flying { get; private set; }

        // A line straight at the point that meets the target first, then the open parallel ones. A target wider than the pass
        // distance has no open one, and a line that strikes it stands in.
        public void Aim(string name, Vector3 at)
        {
            _name = name;
            _at = at;
            for (int i = 0; i < Passes.Length; i++)
                _lines[i] = Quarry != null ? (at + (Vector3.Up * Passes[i]) + (Vector3.Back * RunIn), Vector3.Forward)
                    : (i > 0 ? Line(Passes[i], strikes: false) : null) ?? Line(Passes[i], strikes: true);
        }

        public void Table(Func<object?> held, int team)
        {
            foreach (var rocket in _rockets)
            {
                var row = Enumerable.Range(0, Passes.Length).Where(i => _lines[i] != null).Select(i => string.Create(CultureInfo.InvariantCulture,
                    $"{(i == 0 ? "straight" : $"{Passes[i]:0} m")}{(Quarry == null && !Open(_lines[i]!.Value) ? " (struck)" : "")} {Cell(rocket, i, null, team)} -> {Cell(rocket, i, held, team)}"));
                Ctx.Note($"{_name}, {rocket.Id}, damage mean (min-max), rounds ended, not selected -> selected: {string.Join("; ", row)}");
            }
        }

        public void Fuses(Func<object?> held, int team, Action kill)
        {
            // Inside 10 m the 15 m sphere is wider than a 20 m step, so every start puts a round in it.
            for (int i = 1; i <= 2; i++)
            {
                bool open = _lines[i] is { } line && (Quarry != null || Open(line));
                Ctx.Check(open, $"{_name}: a line {Passes[i]:0} m off it is open");
                if (!open)
                    continue;
                int selected = Shots(_rockets[0], i, held, team).Count(s => s.Ended);
                int unselected = Shots(_rockets[0], i, null, team).Count(s => s.Ended);
                Ctx.Check(selected == Starts && unselected == 0,
                    $"{_name}: {_rockets[0].Id} passing {Passes[i]:0} m off bursts on a selected target and flies past an unselected one, selected={selected}/{Starts} unselected={unselected}/{Starts}");
            }
            if (_lines[2] != null)
                Ctx.Check(!Fire(_rockets[0], 2, 0, held, team, kill).Ended, $"{_name}: a target that dies in flight bursts nothing");
        }

        // A copy of another machine's round holds the point that was sent, which moves on at the velocity sent with it.
        // The point is 50 m off as the round leaves and at its pass as the round comes abeam.
        public void FusesOnSentPoint()
        {
            float flight = RunIn / (_rockets[0].Velocity ?? 1f);
            var drift = Vector3.Up * (50f / flight);
            var from = _at - (drift * flight);
            bool moving = Fire(_rockets[0], 2, 0, () => new FireTarget(from, drift), AimAssist.PlayerTeam).Ended;
            bool still = Fire(_rockets[0], 2, 0, () => new FireTarget(from, Vector3.Zero), AimAssist.PlayerTeam).Ended;
            Ctx.Check(moving && !still, $"{_name}: a copy's round bursts at a sent point that moves in beside it, and flies past the same point standing 50 m off, moving={moving} still={still}");
        }

        private string Cell(WeaponDef rocket, int pass, Func<object?>? held, int team)
        {
            var shots = Shots(rocket, pass, held, team);
            return string.Create(CultureInfo.InvariantCulture,
                $"{shots.Average(s => s.Dealt):0.0} ({shots.Min(s => s.Dealt):0}-{shots.Max(s => s.Dealt):0}) {shots.Count(s => s.Ended)}/{Starts}");
        }

        private List<(float Dealt, bool Ended)> Shots(WeaponDef rocket, int pass, Func<object?>? held, int team) =>
            Enumerable.Range(0, Starts).Select(s => Fire(rocket, pass, s, held, team)).ToList();

        private (float Dealt, bool Ended) Fire(WeaponDef rocket, int pass, int start, Func<object?>? held, int team, Action? kill = null)
        {
            var (from, dir) = _lines[pass]!.Value;
            _pool.Clear();
            _dealt = 0f;
            Flying = null;
            if (Quarry != null)
            {
                // Chased from astern: it is at the point when the rocket's flight time brings it abeam.
                float lead = (RunIn + (start * Stagger)) / (rocket.Velocity ?? 1f) * (Quarry.Velocity ?? 0f);
                _pool.Spawn(Quarry, new Transform3D(Basis.LookingAt(dir, Vector3.Up), _at - (dir * lead)),
                    Vector3.Zero, shooterId: 7, team: AimAssist.PlayerTeam + 1);
                var flying = new List<ProjectilePool.Flyout>();
                _pool.CollectFlyouts(flying);
                Flying = flying.FirstOrDefault();
            }
            _pool.Spawn(rocket, new Transform3D(Basis.LookingAt(dir, Mathf.Abs(dir.Y) > 0.9f ? Vector3.Right : Vector3.Up), from - (dir * start * Stagger)),
                Vector3.Zero, shooterId: 0, team: team, target: held?.Invoke());
            int steps = Mathf.CeilToInt((RunIn + RunOut + (start * Stagger)) / (rocket.Velocity ?? 1f) / Dt);
            bool ended = false;
            for (int i = 0; i < steps && !ended; i++)
            {
                if (i == 5)
                    kill?.Invoke();
                _pool.SimStep(Dt);
                _rounds.Clear();
                _pool.CollectLiveRounds(_rounds);
                ended = !_rounds.Any(r => r.Velocity.Length() > 600f);
            }
            float dealt = Flying is { } hit ? hit.HealthMax - hit.Health : _dealt;
            _pool.Clear();
            return (dealt, ended);
        }

        private (Vector3 From, Vector3 Dir)? Line(float miss, bool strikes)
        {
            foreach (float elevation in new[] { 5f, 0f, -5f, 15f, 30f, 45f, 60f, -15f, -40f })
            {
                for (int azimuth = 0; azimuth < 360; azimuth += 15)
                {
                    var dir = -Vector3.Back.Rotated(Vector3.Right, -Mathf.DegToRad(elevation)).Rotated(Vector3.Up, Mathf.DegToRad(azimuth));
                    var side = dir.Cross(Vector3.Up).Normalized();
                    for (int roll = 0; roll < (miss == 0f ? 1 : 12); roll++)
                    {
                        var line = (From: _at + (side.Rotated(dir, roll * Mathf.Pi / 6f) * miss) - (dir * RunIn), Dir: dir);
                        if (strikes ? Strikes(line) : Open(line))
                            return line;
                    }
                }
            }
            return null;
        }

        // Met by nothing from either end and with open sky over the start: a ray inside a hull leaves it without meeting a face.
        private bool Open((Vector3 From, Vector3 Dir) line)
        {
            var (from, to) = Ends(line);
            return First(from, to) == null && First(to, from) == null && First(from + (Vector3.Up * 1000f), from) == null;
        }

        private bool Strikes((Vector3 From, Vector3 Dir) line)
        {
            var (from, to) = Ends(line);
            return First(from, to) is { } hit && Owns(hit.Body) && First(hit.At - line.Dir, from) == null;
        }

        private (Vector3 From, Vector3 To) Ends((Vector3 From, Vector3 Dir) line) =>
            (line.From - (line.Dir * Starts * Stagger), line.From + (line.Dir * (RunIn + RunOut)));

        private (Node? Body, Vector3 At)? First(Vector3 from, Vector3 to)
        {
            using var ray = PhysicsRayQueryParameters3D.Create(from, to, CollisionLayers.WorldAndAircraft);
            using var hit = _pool.GetWorld3D().DirectSpaceState.IntersectRay(ray);
            return hit.Count == 0 ? null : (hit["collider"].Obj as Node, (Vector3)hit["position"]);
        }
    }
}
