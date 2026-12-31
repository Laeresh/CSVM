using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A train on a generated world's rail: a locomotive and its cars, copies of our rolling stock. Each car is a target
/// with its own pool and wreck. The train stands with its tail at one point along the line and runs toward the other. Each
/// car spans its own stretch of the line, both ends on the track's crest, so it follows curves and grades. A dead car stops
/// where it is with every car behind it, and a dead locomotive stops the train.
/// Module entry: docs/architecture/Session.md on src/Session/Career/Train.cs.
/// </summary>
internal sealed partial class Train : Node
{
    /// <summary>TUNE. The speed a train runs at, metres a second (about 34 mph).</summary>
    internal const float Speed = 15f;

    /// <summary>Metres along the line between one car's end and the next car's: less than none, their couplers' heads meet.</summary>
    internal const float Coupling = -GeneratedModels.CouplerOverlap;

    /// <summary>TUNE. The shortest route a train runs, metres along the line.</summary>
    internal const float ShortestRoute = 3000f;

    /// <summary>The original's running loop, the sound C1's train engine carries (C4's carries <c>snd_train2</c>), and the
    /// sound it names a derailment. Both are LOOPED in its definitions; the derailment plays through once.</summary>
    internal const string RunningSound = "snd_train", DerailSound = "snd_train_derail";

    /// <summary>The rating_biases pattern a train defence raider's gunner gives the train's holder, <c>train</c> and its number, which
    /// every car's pool carries in its owner tree.</summary>
    internal const string BiasPattern = HolderPrefix + "*";

    /// <summary>The locomotive's crank pins' radius on the drivers (coal_town.py's LOCO_CRANK_R).</summary>
    internal const float CrankRadius = 0.32f;

    /// <summary>TUNE. The four-barrel car and its barrels, each firing at the original train gunner's 2.5 s.</summary>
    internal const string QuadCar = "quad_car";
    internal const int QuadBarrels = 4;

    /// <summary>TUNE. The cars a train runs, locomotive first: the coal train the rolling stock's renders stand.</summary>
    internal static readonly IReadOnlyList<string> Consist = new[] { "locomotive", "hopper_loaded", "hopper_loaded", "hopper_empty", "boxcar", "caboose" };

    /// <summary>TUNE. A train attack's enemy train: the coal train with a four-barrel car behind the locomotive. The big flak car
    /// runs ahead of the caboose.</summary>
    internal static readonly IReadOnlyList<string> Armed = new[] { "locomotive", QuadCar, "hopper_loaded", "hopper_loaded", "hopper_empty", "boxcar", "flak_car", "caboose" };

    /// <summary>The guns <see cref="Armed"/> carries, one to each gun car.</summary>
    internal static readonly int ArmedGuns = Armed.Count(m => GeneratedModels.RigOf(m) != null);

    /// <summary>The top of the locomotive's stack in its own frame, its front along +X (coal_town.py, locomotive()).</summary>
    internal static readonly Vector3 StackTop = new(4.3f, 4.58f, 0f);

    private const string HolderPrefix = "train";

    // The driver the main rod turns, whose centre is each side's crank centre (coal_town.py, locomotive()).
    private const string MainDriver = "axle2";

    // Throws are seeded by a model's index; trains take indices past the flak batteries' block, a block each.
    private const int IndexBase = 3_000_000, IndexBlock = 64;

    // Each side's crank angle at rest, the -Z side first, quartered (coal_town.py's LOCO_CRANKS); its main rod drives MainDriver.
    private static readonly float[] Cranks = { MathF.PI / 2f, 0f };

    private readonly AnimRuntime _world;
    private readonly GeneratedRail _rail;
    private readonly List<Car> _cars;
    private readonly float _to, _speed;
    private readonly int _sign;

    // The cars still coupled to the live locomotive, from the front; the rest stand where they stopped.
    private int _moving;

    // The viaduct or tunnel span the head is in, for the log.
    private GeneratedRail.Span? _in;

    // Metres the head has run, which turns the drivers.
    private float _run;

    // The running loop's emitter, null where the world has no sounds; and seconds to the next call of the stack smoke.
    private object? _loop;
    private float _smokeIn;

    private Train(AnimRuntime world, GeneratedRail rail, List<Car> cars, float head, float to, float speed)
    {
        (_world, _rail, _cars, Head, _to, _speed) = (world, rail, cars, head, to, speed);
        _sign = to >= head ? 1 : -1;
        _moving = cars.Count;
    }

    /// <summary>The cars, locomotive first.</summary>
    internal IReadOnlyList<Car> Cars => _cars;

    /// <summary>Metres along the line of the locomotive's front.</summary>
    internal float Head { get; private set; }

    /// <summary>Whether the head has reached the route's end with its locomotive alive. The train then stands.</summary>
    internal bool Arrived { get; private set; }

    /// <summary>Whether the locomotive is destroyed, which stops the whole train where it is.</summary>
    internal bool Stopped => _moving == 0 && !Arrived;

    /// <summary>Steps with the world runtime off the session clock: per frame on a fixed or held clock.</summary>
    public override void _Process(double delta)
    {
        if (GameClock.Current is not { } clock || clock.AuthoredAnimationHeld
            || (clock.Mode == GameClock.RunMode.Realtime && !clock.Halted && !clock.SimHeld))
            return;
        for (int i = 0; i < clock.Steps; i++)
            Step(clock.Dt);
    }

    /// <summary>Steps with the world runtime on a realtime session's physics tick.</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (GameClock.Current is { Mode: GameClock.RunMode.Realtime } clock && clock.PhysicsDt(delta) is > 0f and var dt)
            Step(dt);
    }

    /// <summary>Stands <paramref name="consist"/> on <paramref name="rail"/> in <paramref name="world"/>, its tail at metres
    /// <paramref name="from"/> along the line, to run toward <paramref name="to"/> at <paramref name="speed"/>. Both are clamped
    /// to the line. Train <paramref name="number"/> names its holder and seeds its cars' throws. Null where the route is
    /// shorter than the train, a model did not build or no world is built.</summary>
    internal static Train? Spawn(AnimRuntime world, GameZ gamez, SceneBuilder scene, GeneratedRail rail, float from, float to, float speed,
        IReadOnlyList<string> consist, int number)
    {
        float end = rail.Line.Points[^1].Along;
        (from, to) = (Math.Clamp(from, 0f, end), Math.Clamp(to, 0f, end));
        var boxes = consist.Select(m => GeneratedModels.Footprint(m)).ToList();
        float length = boxes.Sum(b => b?.Size.X ?? 0f) + (Coupling * (consist.Count - 1));
        if (consist.Count == 0 || boxes.Any(b => b == null) || MathF.Abs(to - from) < length)
        {
            Log.Warn("core", $"train {number}: no train of {consist.Count} car(s), {length:0} m, on the route {from:0} to {to:0} m");
            return null;
        }
        if (world.WorldRoot is not { } parent || SupplyDump.KitFor(gamez, scene, consist.Distinct().ToArray()) is not { } kit)
        {
            Log.Warn("core", $"train {number}: no built world or rolling stock to copy, not built");
            return null;
        }

        var holder = new Node3D { Name = $"{HolderPrefix}{number}" };
        parent.AddChild(holder);
        var placed = new List<GeneratedModels.Placed>();
        var roots = new List<Node3D>();
        for (int k = 0; k < consist.Count; k++)
        {
            if (kit.Template(consist[k]) is not { } template
                || kit.Scene.BuildSubtree(template, collisionSkip: n => WorldParts.NoCollisionNode(kit.Gamez, n), applyActive: true) is not { } copy)
            {
                Log.Warn("core", $"train {number}: no '{consist[k]}' to copy, not built");
                parent.RemoveChild(holder);
                holder.QueueFree();
                return null;
            }
            copy.Name = $"pm_{consist[k]}_train{number}_{k}";
            copy.SetMeta(BuiltNode.NameMeta, copy.Name);
            holder.AddChild(copy);
            roots.Add(copy);
            placed.Add(new GeneratedModels.Placed(consist[k], copy.Name, IndexBase + (number * IndexBlock) + k));
        }

        world.IndexNames(holder);
        // The name query claims each root, which keeps the moving cars out of the world merge.
        var models = GeneratedModels.Wire(world, holder, placed, gamez.Generated()?.Seed ?? 0);
        var cars = new List<Car>();
        float offset = 0f;
        for (int k = 0; k < consist.Count; k++)
        {
            if (models?.Models.FirstOrDefault(m => m.Placed.Root == placed[k].Root)?.Pool is not { } pool)
            {
                Log.Warn("core", $"train {number}: '{placed[k].Root}' took no pool, not built");
                parent.RemoveChild(holder);
                holder.QueueFree();
                return null;
            }
            cars.Add(new Car(consist[k], roots[k], pool, boxes[k]!.Value.Position.X, boxes[k]!.Value.Size.X, offset, Gear.Of(roots[k], consist[k])));
            offset += boxes[k]!.Value.Size.X + Coupling;
        }

        int sign = to >= from ? 1 : -1;
        var train = new Train(world, rail, cars, from + (sign * length), to, speed) { Name = "mover" };
        holder.AddChild(train);
        foreach (var car in cars)
            train.Place(car, 0f);
        if (world.Sounds is { } sounds && sounds.Create(RunningSound) is { } loop)
        {
            sounds.Attach(loop, cars[0].Root, StackTop);
            sounds.SetActive(loop, true);
            train._loop = loop;
        }
        Log.Info("core", $"train {number}: {cars.Count} car(s), {length:0} m, from {from:0} to {to:0} m of {end:0} at {speed:0.#} m/s");
        return train;
    }

    /// <summary>A route for a train on <paramref name="grid"/>'s rail, drawn on <paramref name="seed"/>: its start and end, metres
    /// along the line. Each is a line end at the map's inner square, where a player flies, or a siding's middle. There the train
    /// stands on the main track beside the parked cars. The two lie at least <see cref="ShortestRoute"/> apart with no unbuilt
    /// viaduct or tunnel between them. Null where the world has no rail or no such pair.</summary>
    internal static (float From, float To)? Route(GeneratedWorld.Grid grid, ulong seed)
    {
        if (grid.Lines?.Rail is not { } rail)
            return null;
        float inner = grid.HalfExtent - grid.BorderMetres;
        var inside = rail.Line.Points.Where(p => Math.Max(MathF.Abs(p.At.X - grid.Centre.X), MathF.Abs(p.At.Y - grid.Centre.Y)) <= inner).ToList();
        if (inside.Count == 0)
            return null;
        var stops = rail.Sidings.Select(s => 0.5f * (s.From + s.To)).Append(inside[0].Along).Append(inside[^1].Along).Order().ToList();
        var gaps = rail.Viaducts.Concat(rail.Tunnels).Where(s => s.Pieces == null).ToList();
        var routes = (from a in stops
                      from b in stops
                      where b - a >= ShortestRoute && !gaps.Any(s => s.To >= a && s.From <= b)
                      select (a, b)).ToList();
        if (routes.Count == 0)
            return null;
        var dice = CareerDice.For(seed, "train-route");
        var (from, to) = routes[dice.Range(0, 0, routes.Count - 1)];
        return dice.Range(1, 0, 1) == 0 ? (from, to) : (to, from);
    }

    /// <summary><see cref="Route"/> as a contract's run: the pair and where each end lies on the track, the start moved to at most
    /// <paramref name="longest"/> metres before the end. The train is then already under way. Null as <see cref="Route"/> is.</summary>
    internal static TrainRun? Run(GeneratedWorld.Grid grid, ulong seed, float longest)
    {
        if (Route(grid, seed) is not { } route || grid.Lines?.Rail is not { } rail)
            return null;
        Vector3 On(float along) => GeneratedLines.At(rail.Line, along) is var p ? new Vector3(p.At.X, p.Water, p.At.Y) : default;
        float from = Math.Abs(route.To - route.From) > longest ? route.To - (MathF.Sign(route.To - route.From) * longest) : route.From;
        return new TrainRun(from, route.To, On(from), On(route.To));
    }

    /// <summary>The transform standing a car on <paramref name="line"/>, its front along its own +X. Its rear end, <paramref name="x0"/>
    /// in its frame, stands on the crest at metres <paramref name="back"/>, its nose toward <paramref name="front"/>.</summary>
    internal static Transform3D PoseOf(GeneratedLines.Line line, float front, float back, float x0)
    {
        Vector3 On(float along) => GeneratedLines.At(line, along) is var p ? new Vector3(p.At.X, p.Water + GeneratedTrack.CrestHeight, p.At.Y) : default;
        var (b, d) = (On(back), On(front) - On(back));
        d = d.LengthSquared() > 1e-6f ? d.Normalized() : new Vector3(1f, 0f, 0f);
        return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, string.Empty, b - (d * x0), Mathf.RadToDeg(MathF.Atan2(d.Z, d.X)), 0f,
            Origin: true, Pitch: Mathf.RadToDeg(MathF.Asin(Math.Clamp(d.Y, -1f, 1f)))).OriginTransform;
    }

    /// <summary>How many of the first <paramref name="moving"/> cars still run: those ahead of the first dead one.</summary>
    internal static int Coupled(IReadOnlyList<bool> dead, int moving)
    {
        for (int k = 0; k < moving; k++)
        {
            if (dead[k])
                return k;
        }
        return moving;
    }

    /// <summary>Metres <paramref name="head"/> runs <paramref name="metres"/> toward <paramref name="to"/>, never past it.</summary>
    internal static float Advance(float head, float to, float metres) =>
        to >= head ? Math.Min(head + metres, to) : Math.Max(head - metres, to);

    /// <summary>The yaw in a car's frame (<paramref name="pose"/>) that turns a truck at metres <paramref name="along"/> to the track's
    /// tangent there, the car running toward <paramref name="sign"/>.</summary>
    internal static float Swivel(GeneratedLines.Line line, Transform3D pose, float along, int sign)
    {
        var t = GeneratedLines.At(line, along + (0.5f * sign)).At - GeneratedLines.At(line, along - (0.5f * sign)).At;
        var local = pose.Basis.Inverse() * new Vector3(t.X, 0f, t.Y);
        return MathF.Atan2(-local.Z, local.X);
    }

    /// <summary>One side's rods with the drivers turned <paramref name="turn"/> radians from rest, in the locomotive's (x, y). It returns
    /// the coupling rod's move, the crosshead's slide from <paramref name="head"/> and the main rod's turn about the crosshead. The main
    /// driver's centre is <paramref name="centre"/>, its crank at <paramref name="crank"/> at rest.</summary>
    internal static (Vector2 Rod, float Head, float Main) Crank(Vector2 centre, Vector2 head, float crank, float turn)
    {
        Vector2 Pin(float a) => centre + (CrankRadius * new Vector2(MathF.Cos(a), MathF.Sin(a)));
        var (pin0, pin) = (Pin(crank), Pin(crank + turn));
        float length = pin0.DistanceTo(head), dy = head.Y - pin.Y;
        float x = pin.X + MathF.Sqrt(Math.Max((length * length) - (dy * dy), 0f));
        return (pin - pin0, x - head.X, (pin - new Vector2(x, head.Y)).Angle() - (pin0 - head).Angle());
    }

    /// <summary>Runs the train <paramref name="dt"/> seconds. A car dead since the last step stops, with every car behind it.</summary>
    internal void Step(float dt)
    {
        int coupled = Coupled(_cars.Select(c => c.Pool.Status == DestructibleRegistry.State.Destroyed).ToList(), _moving);
        for (int k = coupled; k < _moving; k++)
            _cars[k].Pool.Velocity = Vector3.Zero;
        if (coupled < _moving)
            Log.Info("core", $"train: {_moving - coupled} car(s) stopped behind dead '{_cars[coupled].Root.Name}' at {Head:0} m{(coupled == 0 ? ", the locomotive is dead" : "")}");
        if (coupled == 0 && _moving > 0)
        {
            Silence();
            _world.Sounds?.PlayOneShot(DerailSound, _cars[0].Root.GlobalTransform * StackTop, Random.Shared, once: true);
        }
        _moving = coupled;
        if (_moving == 0 || Arrived || dt <= 0f)
            return;

        float was = Head;
        Head = Advance(Head, _to, _speed * dt);
        _run += MathF.Abs(Head - was);
        for (int k = 0; k < _moving; k++)
            Place(_cars[k], dt);
        LogSpans();
        _smokeIn -= dt;
        if (_smokeIn <= 0f)
        {
            // The smoke rides the engine and leaves its puffs where they were thrown.
            _smokeIn += GeneratedEffects.TrainSmokeEvery;
            var engine = _cars[0].Root;
            _world.ExternalEffect?.Invoke(GeneratedEffects.TrainSmoke, engine.GlobalTransform * StackTop, engine, true);
        }
        if (Head != _to)
            return;
        Arrived = true;
        Silence();
        foreach (var car in _cars.Take(_moving))
            car.Pool.Velocity = Vector3.Zero;
        Log.Info("core", $"train: arrived at {Head:0} m with {_moving} of {_cars.Count} car(s)");
    }

    // Stops the running loop; the stack smoke ends with its last call.
    private void Silence()
    {
        if (_loop != null)
            _world.Sounds?.SetActive(_loop, false);
    }

    // Stands a car at its place behind the head and sets its pool's velocity, which the guns lead, from its move.
    private void Place(Car car, float dt)
    {
        float front = Head - (_sign * car.Offset);
        var was = car.Root.Position;
        car.Root.Transform = PoseOf(_rail.Line, front, front - (_sign * car.Length), car.X0);
        car.Gear.Pose(_rail.Line, car.Root.Transform, front - (_sign * car.Length), car.X0, _sign, _run);
        RenderPoses.Record(car.Root);
        car.Pool.Velocity = dt > 0f ? (car.Root.Position - was) / dt : Vector3.Zero;
    }

    // Logs the head entering and leaving each viaduct and tunnel, the verify's record of the train crossing them.
    private void LogSpans()
    {
        var now = _rail.Viaducts.Concat(_rail.Tunnels).Cast<GeneratedRail.Span?>().FirstOrDefault(s => Head >= s!.Value.From && Head <= s.Value.To);
        if (now == _in)
            return;
        if (_in is { } left)
            Log.Info("core", $"train: head leaves the {Kind(left)} at {Head:0} m");
        if (now is { } entered)
            Log.Info("core", $"train: head enters the {Kind(entered)} ({entered.From:0} to {entered.To:0} m, {(entered.Pieces != null ? "built" : "unbuilt")}) at {Head:0} m");
        _in = now;
    }

    private string Kind(GeneratedRail.Span s) => _rail.Tunnels.Contains(s) ? "tunnel" : "viaduct";

    /// <summary>One car: its model, root and pool, its rear end and length along its own +X, the metres from the head to its front.
    /// Its moving parts are its gear.</summary>
    internal sealed record Car(string Model, Node3D Root, DestructibleRegistry.Instance Pool, float X0, float Length, float Offset, Gear Gear);

    /// <summary>A car's moving parts (<see cref="GeneratedModels.MovingOf"/>), each at its rest pose. The trucks swivel to the track under
    /// them. The locomotive's drivers turn with the metres run and drive each side's rods. A car's wheels turn with its truck only.</summary>
    internal sealed class Gear
    {
        private readonly List<(Node3D Node, Transform3D Home)> _trucks = new(), _axles = new();
        private readonly List<(Node3D Rods, Node3D Main, Node3D Head, Transform3D RodsRest, Transform3D MainRest, Transform3D HeadRest, float Crank)> _sides = new();
        private Vector2 _centre;

        /// <summary>The moving parts standing under <paramref name="root"/>, a copy of <paramref name="model"/>.</summary>
        internal static Gear Of(Node3D root, string model)
        {
            var gear = new Gear();
            Node3D? Find(string name) => root.FindChild(name, recursive: true, owned: false) as Node3D;
            foreach (string name in GeneratedModels.MovingOf(model))
            {
                if (Find(name) is not { } node)
                    continue;
                if (name.StartsWith("truck", StringComparison.Ordinal))
                    gear._trucks.Add((node, node.Transform));
                else if (name.StartsWith("axle", StringComparison.Ordinal))
                    gear._axles.Add((node, node.Transform));
            }
            if (Find(MainDriver) is { } main)
                gear._centre = new Vector2(main.Position.X, main.Position.Y);
            for (int side = 0; side < Cranks.Length; side++)
            {
                if (Find($"rods{side}") is { } rods && Find($"main{side}") is { } rod && Find($"head{side}") is { } head)
                    gear._sides.Add((rods, rod, head, rods.Transform, rod.Transform, head.Transform, Cranks[side]));
            }
            return gear;
        }

        /// <summary>Poses the parts of a car standing at <paramref name="pose"/>, its rear end <paramref name="x0"/> at metres
        /// <paramref name="back"/>, running toward <paramref name="sign"/>, its train <paramref name="run"/> metres on.</summary>
        internal void Pose(GeneratedLines.Line line, Transform3D pose, float back, float x0, int sign, float run)
        {
            foreach (var (node, rest) in _trucks)
                node.Transform = new Transform3D(new Basis(Vector3.Up, Swivel(line, pose, back + (sign * (rest.Origin.X - x0)), sign)), rest.Origin);
            foreach (var (node, rest) in _axles)
                node.Transform = new Transform3D(new Basis(Vector3.Back, -run / rest.Origin.Y), rest.Origin);
            if (_axles.Count == 0)
                return;
            float turn = -run / _axles[0].Home.Origin.Y;
            foreach (var s in _sides)
            {
                var head = new Vector2(s.HeadRest.Origin.X, s.HeadRest.Origin.Y);
                var (rod, dx, main) = Crank(_centre, head, s.Crank, turn);
                s.Rods.Transform = s.RodsRest.Translated(new Vector3(rod.X, rod.Y, 0f));
                s.Head.Transform = s.HeadRest.Translated(new Vector3(dx, 0f, 0f));
                var spin = new Basis(Vector3.Back, main);
                var about = new Vector3(head.X, head.Y, s.MainRest.Origin.Z);
                s.Main.Transform = new Transform3D(spin, about + new Vector3(dx, 0f, 0f) + (spin * (s.MainRest.Origin - about)));
            }
        }
    }
}
