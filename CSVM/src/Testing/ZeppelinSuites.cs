using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Suites asserting the zeppelins: motion along their nets, fighter launch, multi-zone
/// damage, and the broadside cannons.</summary>
internal static class ZeppelinSuites
{
    // How far a hull's corner may lie off what is drawn, metres.
    private const float HullSlackM = 2.5f;

    // The rigged hulls' parts before turrets and nacelles were placed parts (MatchesBaseline).
    private const string BaselineFile = "res://data/generated_models/zeppelin_baseline.json";

    // A wire post's side at the Pandora's scale (zeppelin_kit.WIRE_SIZE), the widest a ring's hulls run along the hull.
    private const float WirePostM = 0.5f;

    // The farthest any class's wire travels along its hull between two contact sweeps (1/30 s), at top speed and full turn.
    private const float WireTravelM = 1.52f;

    // The owner --zeppelin= paints a hull for when it names none.
    private const string FlagOwner = "black-hat";

    private const string ClassLiveWhat =
        "--zeppelin=<the class> in C1's free flight builds its hull, and every subsystem its class file lists is live: each gas bag, engine, "
        + "turret, battery gun and hangar bay is a pool at the class's hit points on the hull's team; every animation in its model reaches "
        + "its end pose and returns; each hook's crane swings out, carrying its hook point to the hook-on "
        + "frame; its first gun turret and first flak turret fire their mount's weapon at a hostile in arc; a side or boom turret fires outboard and holds at a hostile across the hull; a battery deploys on the sim "
        + "clock and volleys; a hangar bay with its reserve spent down to one opens, launches it and launches no more; and a copy of "
        + "its model with its first mount dropped is refused by the rigger, naming the part";

    [Suite("zeppelin-motion",
        "zeppelin motion (F17): C1/M04's piratezep record loads, its world node is placed at " +
        "the authored pose, which is PirateZep1's node 0 and an ARMED stop point, so it sits " +
        "docked until SetStopPoint releases stop-point id 1, then flown between manual sim " +
        "steps (every hop an EDGE, displacement never over max_speed·dt) until the route's " +
        "far end, armed under the unaddressable id 0, docks it for good; total engine loss " +
        "decelerates it to a stop through the decoded sqrt curve, and a deactivated record " +
        "is placed but held")]
    internal static void ZeppelinMotionSuite(TestContext ctx)
    {
        ZrdrSet chapterZrdr = ctx.ChapterZrdr("C1");
        ctx.RequireData(chapterZrdr, $"C1 zrdr");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "M04");
        ctx.RequireData(missionZrdr, $"C1/M04 zrdr");

        var defs = Zeppelins.Load(missionZrdr);
        ctx.Check(defs.Count == 1 && defs[0].Node == "piratezep",
            $"C1/M04 authors one zeppelin, piratezep count={defs.Count}");
        if (defs.Count != 1)
            return;
        var def = defs[0];

        var nets = AiNets.Load(chapterZrdr);
        var net = AiNets.ByName(nets, def.Net);
        ctx.Check(net != null, $"its net '{def.Net}' resolves in C1's neindex");
        if (net == null)
            return;
        int tagged = 0, armed = 0;
        foreach (var n in net.Nodes)
        {
            if (n.StopPointId > 0)
                tagged++;
            if (n.StopsHere)
                armed++;
        }
        ctx.Check(tagged > 0 && armed > 0,
            $"the route carries stop points, armed in the file ids={tagged} armed={armed} of {net.Nodes.Count} nodes");
        ctx.Check(net.Nodes[0].StopPointId == 1 && net.Nodes[0].StopsHere
            && def.Position.DistanceTo(net.Nodes[0].Position) < 5f,
            $"…and the record spawns ON node 0, which is stop point 1 and armed, so C1/M04's PANDORA starts docked, not flying");

        Node3D? host = null;
        Node3D? heldHost = null;
        ZeppelinRuntime? runtime = null;
        ZeppelinRuntime? heldRuntime = null;
        try
        {
            // A mission zeppelin is a world/anim node; the runtime moves the NODE, no flight
            // model, so a bare Node3D is the exact contract (resolver stands in for the world
            // runtime's FindNodes).
            host = new Node3D { Name = "piratezep" };
            ctx.Host.AddChild(host);
            var resolvedHost = host;
            runtime = new ZeppelinRuntime(defs, name =>
                name.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase) ? resolvedHost : null, nets);
            ctx.Same(1, runtime.LiveCount, $"the zeppelin is live");
            ctx.Check(host.GlobalPosition.DistanceTo(def.Position) < 0.1f,
                $"placed at the authored position at load pos={host.GlobalPosition}");

            var motion = runtime.MotionFor("piratezep");
            ctx.Check(motion != null, $"MotionFor finds the live motion by node name");
            if (motion == null)
                return;

            const float dt = 1f / 60f;

            // Docked: the armed stop point under the spawn holds the hull where it was placed,
            // which is the state OBJECTIVE-side COMPLETED_STOPPOINT releases.
            var docked = host.GlobalPosition;
            for (int i = 0; i < 60 * 60; i++)
                runtime.SimStep(dt);
            ctx.Check(motion.Follower.Holding && motion.Speed == 0f
                && docked.DistanceTo(host.GlobalPosition) < 1f,
                $"a minute on an armed stop point moves it {docked.DistanceTo(host.GlobalPosition):0.##} m, speed={motion.Speed:0.##}");
            ctx.Same(0, motion.Follower.Advances, $"…and the walk never left node 0");

            // COMPLETED_STOPPOINT ["PirateZep1", 1, 0]: the mission's own release.
            ctx.Same(1, runtime.SetStopPoint(def.Net, 1, false),
                $"SetStopPoint('{def.Net}', 1, false) writes the one follower flying it");
            ctx.Same(-1, runtime.MotionFor("piratezep")!.Follower.StopPointNode(9),
                $"…and an id no node carries addresses nothing");

            // Fly until three node captures, checking per-step displacement against the
            // record's own speed limit and every hop against the edge list.
            var hops = new List<(int From, int To)>();
            int last = motion.Follower.CurrentIndex;
            int speedViolations = 0;
            var start = host.GlobalPosition;
            int steps = 0, budget = 60 * 900;
            while (motion.Follower.Advances < 3 && steps < budget)
            {
                steps++;
                var before = host.GlobalPosition;
                runtime.SimStep(dt);
                if (before.DistanceTo(host.GlobalPosition) > (def.MaxSpeed * dt) + 0.01f)
                    speedViolations++;
                if (motion.Follower.CurrentIndex != last)
                {
                    if (last >= 0)
                        hops.Add((last, motion.Follower.CurrentIndex));
                    last = motion.Follower.CurrentIndex;
                }
            }
            ctx.Check(motion.Follower.Advances >= 3,
                $"the node captures 3 net nodes advances={motion.Follower.Advances} in {steps / 60f:0} s of sim");
            ctx.Check(start.DistanceTo(host.GlobalPosition) > 100f,
                $"…moving the world node dist={start.DistanceTo(host.GlobalPosition):0} m");
            bool allEdges = hops.Count > 0;
            foreach (var (from, to) in hops)
            {
                if (!net.Edges.Contains((from, to)) && !net.Edges.Contains((to, from)))
                    allEdges = false;
            }
            ctx.Check(allEdges,
                $"every hop is an EDGE of the graph hops={string.Join(" ", hops.ConvertAll(h => $"{h.From}→{h.To}"))}");
            ctx.Same(0, speedViolations, $"no step ever moved farther than max_speed·dt");

            // Total engine loss: the decoded sqrt curve takes max_speed to 0 (accel keeps its
            // 20 % floor), so the zeppelin decelerates to a stop. This is the seam F18 drives.
            motion.AliveEngines = 0;
            for (int i = 0; i < 60 * 60 && motion.Speed > 0f; i++)
                runtime.SimStep(dt);
            ctx.Check(motion.Speed == 0f,
                $"total engine loss decelerates to a stop speed={motion.Speed:0.##}");
            var stopped = host.GlobalPosition;
            runtime.SimStep(dt);
            ctx.Check(stopped.DistanceTo(host.GlobalPosition) < 1e-3f,
                $"…and the node no longer moves");

            // Engines back, and the route's far end holds it for good: node 4 is armed but carries
            // stop-point id 0, the "no stop point" id the script side refuses, so nothing can
            // release it. An open path therefore ENDS at its dock instead of shuttling back.
            motion.AliveEngines = motion.TotalEngines;
            for (int i = 0; i < 60 * 600 && !motion.Follower.Holding; i++)
                runtime.SimStep(dt);
            // The hold engages while the last of the way bleeds off at max_accel; give it that.
            for (int i = 0; i < 60 * 5; i++)
                runtime.SimStep(dt);
            ctx.Check(motion.Follower.Holding && motion.Follower.CurrentIndex == net.Nodes.Count - 1
                && motion.Speed == 0f,
                $"the far end holds it for good node={motion.Follower.CurrentIndex} id={net.Nodes[^1].StopPointId} speed={motion.Speed:0.##}");
            ctx.Same(-1, motion.Follower.SetStopPoint(0, false),
                $"…and stop-point id 0 addresses no node, so no script can release that dock");

            // A deactivated record is placed at its pose but held (mission script would wake
            // it; out of M4 scope).
            var held = new ZeppelinDef
            {
                Node = "heldzep",
                Position = new Vector3(500f, 640f, -500f),
                YawDeg = 90f,
                MaxSpeed = def.MaxSpeed,
                MaxAccel = def.MaxAccel,
                AccelPitchDeg = def.AccelPitchDeg,
                AccelYawDeg = def.AccelYawDeg,
                MaxRateYawDeg = def.MaxRateYawDeg,
                MaxRatePitchDeg = def.MaxRatePitchDeg,
                MinPitchDeg = def.MinPitchDeg,
                MaxPitchDeg = def.MaxPitchDeg,
                Net = def.Net,
                Targets = System.Array.Empty<string>(),
                Healthy = System.Array.Empty<ZeppelinHealthyZone>(),
                NumHealthyRequired = 1,
                Engines = System.Array.Empty<string>(),
                Gasbags = System.Array.Empty<ZeppelinGasbag>(),
                LeftCannons = System.Array.Empty<ZeppelinCannon>(),
                RightCannons = System.Array.Empty<ZeppelinCannon>(),
                CannonHealth = System.Array.Empty<ZeppelinCannonHealth>(),
                Deactivated = true,
            };
            heldHost = new Node3D { Name = "heldzep" };
            ctx.Host.AddChild(heldHost);
            var resolvedHeld = heldHost;
            heldRuntime = new ZeppelinRuntime(new[] { held }, _ => resolvedHeld, nets);
            for (int i = 0; i < 60; i++)
                heldRuntime.SimStep(dt);
            ctx.Check(heldHost.GlobalPosition.DistanceTo(held.Position) < 1e-3f,
                $"a deactivated record is placed but held pos={heldHost.GlobalPosition}");
        }
        finally
        {
            runtime?.Free();
            heldRuntime?.Free();
            host?.Free();
            heldHost?.Free();
        }
    }

    // CM08 (C1B/M03, "the Pandora"): Klondike1 is an open 13-node chain with two armed stops.
    // They are id 7 (node 5) and id 8 (node 7, the CARGO POINT over the freighter). Its far end,
    // node 0, authors no stop point, where C1/M04's PirateZep1 above is armed under id 0.
    // So one walk proves three rules. An armed stop settles the hull ON its node, and the cargo
    // sequence starts from that stop. A bare end turns the airship about, back down its descent
    // from 400 m to the cargo point's 93 m.
    [Suite("zeppelin-pandora-dead-end",
        "CM08's piratezep on its own Klondike1 chain: the file's stop 7 (node 5) settles the " +
        "hull ON the node rather than a hold distance short of it, releasing it (what " +
        "OBJECTIVE11 does) carries the Pandora to the cargo point over the freighter (stop 8, " +
        "node 7), where the mission's own zepgetcargo (the freighter's hold doors, the " +
        "Pandora's cargo doors, the crane on its chain) starts; releasing that too runs the " +
        "chain to node 0, an open end with NO stop point authored at all, where the hull turns " +
        "about under full power and flies the same edges back past the cargo point; the dock " +
        "glide leaves the hull level at both stops, and the pitch never rings up out or back")]
    internal static void ZeppelinPandoraDeadEndSuite(TestContext ctx)
    {
        ZrdrSet chapterZrdr = ctx.ChapterZrdr("C1B");
        ctx.RequireData(chapterZrdr, $"C1B zrdr");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1B", "M03");
        ctx.RequireData(missionZrdr, $"C1B/M03 zrdr");

        var defs = Zeppelins.Load(missionZrdr);
        ZeppelinDef? def = null;
        foreach (var d in defs)
        {
            if (d.Node.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase))
                def = d;
        }
        ctx.Check(def != null && def.Net == "Klondike1",
            $"C1B/M03 authors piratezep on Klondike1 net={def?.Net}");
        if (def == null)
            return;

        var nets = AiNets.Load(chapterZrdr);
        var net = AiNets.ByName(nets, def.Net);
        ctx.Check(net != null, $"'{def.Net}' resolves in C1B's neindex");
        if (net == null)
            return;
        ctx.Check(net.Nodes.Count == 13 && net.Nodes[0].StopPointId == 0,
            $"the far end (node 0) authors no stop point at all count={net.Nodes.Count} id={net.Nodes[0].StopPointId}");
        // The chain is 3-4-5-6-7-8-9-10-11-12-2-1-0: piratezep's own authored position seats it
        // on node 3 (the NEAR end, 50 m off in altitude only), so node 0, not the last-indexed
        // node 12, which is a degree-2 waypoint mid-chain, is the far end it walks the whole
        // route to reach.
        const int farEnd = 0;
        const int cargoNode = 7;
        ctx.Check(net.Nodes[5].StopPointId == 7 && net.Nodes[5].StopsHere
            && net.Nodes[cargoNode].StopPointId == 8 && net.Nodes[cargoNode].StopsHere,
            $"the file arms exactly stops 7 (node 5) and 8 (node {cargoNode}, the cargo point)");

        Node3D? host = null;
        ZeppelinRuntime? runtime = null;
        try
        {
            host = new Node3D { Name = "piratezep" };
            ctx.Host.AddChild(host);
            var resolvedHost = host;
            runtime = new ZeppelinRuntime(new[] { def }, name =>
                name.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase) ? resolvedHost : null, nets);
            var motion = runtime.MotionFor("piratezep");
            ctx.Check(motion != null, $"MotionFor finds the live motion");
            if (motion == null)
                return;

            // The steepest leg of the chain. The law pitches at the slope from the HULL to the
            // node, over the edge's own while a levelled hull lags below a climbing leg. The
            // margin below is that transient, not slack; a ring-up would sit at the ±30° band.
            float steepest = 0f;
            foreach (var (a, b) in net.Edges)
            {
                var d = net.Nodes[b].Position - net.Nodes[a].Position;
                steepest = Mathf.Max(steepest, Mathf.Abs(Mathf.Atan2(d.Y, new Vector2(d.X, d.Z).Length())));
            }
            const float dt = 1f / 60f;
            float worstPitch = 0f;

            // Leg one, under the file's own arming: the first armed stop the walk meets. The
            // hold latches on the hold sphere and the dock glide then settles the hull onto the
            // node, so the resting pose is read after it, not at the moment the walk stops.
            int steps = FlyUntilHold(runtime, motion, 5, ref worstPitch, 60 * 300);
            Settle(runtime, dt);
            float shortOf = motion.Position.DistanceTo(net.Nodes[5].Position);
            ctx.Check(motion.Follower.Holding && motion.Follower.CurrentIndex == 5 && shortOf < 1f,
                $"stop 7 settles the hull ON node 5 in {steps / 60f:0} s, {shortOf:0.##} m off it, not a hold distance short");
            ctx.Check(Mathf.Abs(Mathf.RadToDeg(motion.PitchRad)) < 0.5f,
                $"…and level, which the dock glide does and the speed-scaled steer law cannot: pitch={Mathf.RadToDeg(motion.PitchRad):0.00}°");

            // OBJECTIVE11's own COMPLETED_STOPPOINT ["Klondike1", 7, 0] releases it onward.
            ctx.Same(1, runtime.SetStopPoint(def.Net, 7, false), $"stop 7 (node 5) releases");
            steps = FlyUntilHold(runtime, motion, cargoNode, ref worstPitch, 60 * 300);
            Settle(runtime, dt);
            float offCargo = motion.Position.DistanceTo(net.Nodes[cargoNode].Position);
            ctx.Check(motion.Follower.Holding && motion.Follower.CurrentIndex == cargoNode && offCargo < 1f,
                $"…and stop 8 settles it ON the cargo point, node {cargoNode}, in {steps / 60f:0} s, {offCargo:0.##} m off it");
            ctx.Check(Mathf.Abs(motion.Position.Y - net.Nodes[cargoNode].Position.Y) < 1f,
                $"…at the node's own altitude, which a crane lowering 54 m of chain needs: y={motion.Position.Y:0.#} against {net.Nodes[cargoNode].Position.Y:0.#}");
            ctx.Check(Mathf.Abs(Mathf.RadToDeg(motion.PitchRad)) < 0.5f,
                $"…and level over it, so the chain hangs off a level hull: pitch={Mathf.RadToDeg(motion.PitchRad):0.00}°");

            // OBJECTIVE21/22/23's ["Klondike1", 8, 0]: the rest of the chain to the bare end and back.
            ctx.Same(1, runtime.SetStopPoint(def.Net, 8, false), $"stop 8 (node {cargoNode}) releases");
            var outAndBack = new[] { cargoNode, 8, 9, 10, 11, 12, 2, 1, farEnd, 1, 2, 12, 11, 10, 9, 8, cargoNode };
            var departed = new List<int>();
            float slowest = float.MaxValue;
            for (steps = 0; departed.Count < outAndBack.Length && steps < 60 * 900; steps++)
            {
                runtime.SimStep(dt);
                worstPitch = Mathf.Max(worstPitch, Mathf.Abs(motion.PitchRad));
                if (departed.Count == 0 || departed[^1] != motion.Follower.LegStartIndex)
                    departed.Add(motion.Follower.LegStartIndex);
                if (motion.Follower.LegStartIndex == farEnd)
                    slowest = Mathf.Min(slowest, motion.Speed);
            }

            ctx.Check(departed.SequenceEqual(outAndBack),
                $"the bare far end (node {farEnd}) turns it about, back past the cargo point in {steps / 60f:0} s nodes departed={string.Join(" ", departed)}");
            ctx.Check(Mathf.IsEqualApprox(slowest, def.MaxSpeed),
                $"…under full power all the way round, slowest {slowest:0.##} m/s of {def.MaxSpeed:0.##}");
            ctx.Check(worstPitch <= steepest + Mathf.DegToRad(4f),
                $"pitch stayed inside the steepest leg's {Mathf.RadToDeg(steepest):0.#}° and the departure lag, worst {Mathf.RadToDeg(worstPitch):0.#}°, nowhere near a ring-up");
        }
        finally
        {
            runtime?.Free();
            host?.Free();
        }

        ctx.WithWorld("C1B", collision: false, "M03", world => CheckCargoSequence(ctx, world, net, cargoNode));
    }

    // CM04 (C3/M03): NEW_GAME_START runs pzep_todrydock, one ObjectMotionSiScript on piratezep
    // whose 185-frame script flies the Pandora from (-11314,554,-13697) to the record's own seat,
    // node 0 of M3PirateZep. The record is where the script ENDS: the script owns the pose from
    // its first frame, the follower parks under it and resumes from its last frame.
    [Suite("zeppelin-scripted-pose",
        "a zeppelin under an ObjectMotionSiScript: CM04's pzep_todrydock owns piratezep's " +
        "pose from its frame 0 over C3/M03's built world, the zeppelin runtime places " +
        "nothing over it and its follower parks (never stepped, no frame jumps, never at the " +
        "record seat) until the script ends 61.65 s later ON the record seat, where the " +
        "follower resumes from the script's last frame and holds node 0's armed stop point")]
    internal static void ZeppelinScriptedPoseSuite(TestContext ctx)
    {
        ZrdrSet chapterZrdr = ctx.ChapterZrdr("C3");
        ctx.RequireData(chapterZrdr, $"C3 zrdr");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C3", "M03");
        ctx.RequireData(missionZrdr, $"C3/M03 zrdr");
        ctx.RequireData(ctx.ChapterTextures("C3"), $"C3 textures");

        ZeppelinDef? def = null;
        foreach (var d in Zeppelins.Load(missionZrdr))
        {
            if (d.Node.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase))
                def = d;
        }
        ctx.Check(def != null && def.Net == "M3PirateZep",
            $"C3/M03 authors piratezep on M3PirateZep net={def?.Net}");
        if (def == null)
            return;
        var nets = AiNets.Load(chapterZrdr);
        var net = AiNets.ByName(nets, def.Net);
        ctx.Check(net != null && net.Nodes[0].Position.DistanceTo(def.Position) < 1f && net.Nodes[0].StopsHere,
            $"the record seats on node 0, an armed stop point: the dock the script ends at");
        if (net == null)
            return;

        ctx.WithWorld("C3", collision: false, "M03", world => DriveScriptedPose(ctx, world, def, nets));
        ctx.Note($"C3/M03: pzep_todrydock owns piratezep's pose for 61.65 s from its frame 0, the follower parks under it and resumes at the record seat");
    }

    [Suite("zeppelin-launch",
        "zeppelin fighter launch (F20): C1/IA1's zeppelin-launch generator authors the " +
        "decoded shape (cargobay origin, −90° drop, mp1 door anims, both shipped as " +
        "compiled OnCall defs over door_left/door_right), holds below the 100 m gate with " +
        "the door shut, and on F17's flown zeppelin opens the door, holds the overdue drop " +
        "for the decoded door lead, then drops fighters at " +
        "the origin node's LIVE position on the composed 7 s schedule, the fast cycle " +
        "leaving the hangar open (close early only past an 8 s gap), while a max_active 1 " +
        "clone stops after one live spawn")]
    internal static void ZeppelinLaunch(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        ZrdrSet chapterZrdr = ctx.ChapterZrdr("C1");
        ctx.RequireData(chapterZrdr, $"C1 zrdr");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "IA1");
        ctx.RequireData(missionZrdr, $"C1/IA1 zrdr");

        // The authored generator: the decoded zeppelin-launch shape, doors named explicitly.
        var egen = EnemyGenerators.Load(missionZrdr);
        ctx.Check(egen.Count == 1 && egen[0].IsZeppelin,
            $"C1/IA1 authors one zeppelin-launch generator count={egen.Count}");
        if (egen.Count != 1)
            return;
        var def = egen[0];
        ctx.Check(def.Node == "multiplayer1zep" && def.Origin == "cargobay"
            && def.OpenAnim == "mp1_open_doors" && def.CloseAnim == "mp1_close_doors"
            && def.MinAltitude is 100f,
            $"…on multiplayer1zep: cargobay origin, mp1 door anims, 100 m gate");
        ctx.Check(def.RotationDeg is { } rot && Mathf.Abs(rot.X + 90f) < 0.01f,
            $"the authored drop attitude is pitch −90° rot={def.RotationDeg}");
        ctx.Check(Mathf.Abs(def.IndPeriod + def.WavePeriod - 7f) < 0.01f,
            $"the composed spawn gap is ind 5 + wave 2 = 7 s");

        // What the model ships for doors: the compiled mis_anim carries both OnCall defs,
        // each moving the hull's door_left/door_right nodes (this is the visual F20 wires).
        var archive = ctx.Data.LoadChapter("C1", "IA1").MissionAnim;
        ctx.Check(archive != null, $"C1/IA1's compiled mis_anim archive loads");
        if (archive == null)
            return;
        foreach (var animName in new[] { def.OpenAnim!, def.CloseAnim! })
        {
            AnimDefinition? doorDef = null;
            foreach (var d in archive.Defs)
            {
                if (string.Equals(d.AnimName, animName, System.StringComparison.OrdinalIgnoreCase))
                    doorDef = d;
            }
            var movedNodes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (doorDef != null)
                foreach (var seq in doorDef.Sequences)
                    foreach (var ev in seq.Events)
                        if (ev.Data.Str("name") is { Length: > 0 } target)
                            movedNodes.Add(target);
            ctx.Check(doorDef != null && movedNodes.Contains("door_left") && movedNodes.Contains("door_right"),
                $"'{animName}' ships as a compiled OnCall def over the hull's door nodes nodes=[{string.Join(",", movedNodes)}]");
        }

        var nets = AiNets.Load(chapterZrdr);
        var zepDefs = new List<ZeppelinDef>();
        foreach (var z in Zeppelins.Load(missionZrdr))
        {
            if (z.Node.Equals(def.Node, System.StringComparison.OrdinalIgnoreCase))
                zepDefs.Add(z);
        }
        ctx.Check(zepDefs.Count == 1 && zepDefs[0].Position.Y >= 100f,
            $"the host zeppelin record exists and its authored altitude clears the gate y={(zepDefs.Count > 0 ? zepDefs[0].Position.Y : 0):0}");
        if (zepDefs.Count != 1)
            return;

        var planesGamez = ctx.Planes;
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var textures = new TextureArchive(texturesPath);
        var spawned = new List<FlightController>();
        var spawnPositions = new List<Vector3>();
        var spawnLooks = new List<Vector3>();
        var animPlays = new List<string>();
        Node3D? host = null;
        Node3D? host2 = null;
        AiGeneratorRuntime? gens = null;
        AiGeneratorRuntime? capped = null;
        ZeppelinRuntime? zeps = null;
        try
        {
            // The world stand-in: the host node with the cargobay drop point riding under the
            // hull, exactly the parent/child shape the chapter gamez builds.
            host = new Node3D { Name = "multiplayer1zep" };
            var cargobay = new Node3D { Name = "cargobay", Position = new Vector3(0f, -20f, 0f) };
            host.AddChild(cargobay);
            ctx.Host.AddChild(host);
            var resolvedHost = host;
            var resolvedBay = cargobay;

            FlightController? SpawnPlane(EnemyGeneratorDef generator, Vector3 pos, Vector3 look,
                AiPilot pilot)
            {
                var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
                var c = new FlightController
                {
                    PlaneModel = model,
                    Collider = PlaneCollider.Build(model),
                    PlayerIndex = FlightRoster.ShooterIdBase + spawned.Count,
                    IsHumanPiloted = false,
                    Pilot = pilot,
                    Seat = { UseKeyboard = false, PadDevices = System.Array.Empty<int>(), AllowPause = false },
                };
                c.AddChild(model);
                c.Setup(new FlightModel(stats), null, new CamParams(), pos, look);
                ctx.Host.AddChild(c);
                spawned.Add(c);
                spawnPositions.Add(pos);
                spawnLooks.Add(look);
                return c;
            }

            gens = new AiGeneratorRuntime(new[] { def },
                (name, scope) => name.Equals("multiplayer1zep", System.StringComparison.OrdinalIgnoreCase)
                    ? resolvedHost
                    : name.Equals("cargobay", System.StringComparison.OrdinalIgnoreCase) ? resolvedBay : null,
                nets, ctx.PlaneName, (d, p, l, pi) => SpawnPlane(d, p, l, pi),
                (name, _, _) => { animPlays.Add(name); return 1; }, (_, _) => { });
            ctx.Same(1, gens.LiveCount, $"the generator is live (host + IAZep net resolve)");
            ctx.Same(1, gens.GrantWaveCapacity("multiplayer1zep", 99),
                $"credited, so the budget never enters the timing below");

            // Held below the gate: the unplaced host sits at y −20/0. Ten seconds of sim spawn
            // nothing and never open the door (the blocked branch only ever CLOSES it).
            const float dt = 1f / 60f;
            for (int i = 0; i < 600; i++)
                gens.SimStep(dt);
            ctx.Check(spawned.Count == 0 && animPlays.Count == 0,
                $"held below the 100 m gate: no spawn, door shut spawns={spawned.Count} plays={animPlays.Count}");

            // F17 places and flies the zeppelin; the gate releases. The held spawn is overdue
            // (timer 10 s > the 7 s threshold), so the first unblocked step opens the door and
            // the drop follows the lead behind it rather than passing through shut panels.
            zeps = new ZeppelinRuntime(zepDefs, name =>
                name.Equals("multiplayer1zep", System.StringComparison.OrdinalIgnoreCase) ? resolvedHost : null, nets);
            ctx.Same(1, zeps.LiveCount, $"the zeppelin is placed and flying (F17)");
            for (int i = 0; i < 120; i++)
                zeps.SimStep(dt);   // two seconds aloft: the hull is moving before any drop
            ctx.Check(host.GlobalPosition.DistanceTo(zepDefs[0].Position) > 1f,
                $"…and has left its authored pose dist={host.GlobalPosition.DistanceTo(zepDefs[0].Position):0.#} m");

            gens.SimStep(dt);
            ctx.Check(spawned.Count == 0, $"the first step at altitude drops nobody spawns={spawned.Count}");
            ctx.Check(animPlays.Count == 1 && animPlays[0] == "mp1_open_doors",
                $"…it opens the door with the authored anim plays=[{string.Join(",", animPlays)}]");
            int leadSteps = 0;
            while (spawned.Count < 1 && leadSteps < 60 * 8)
            {
                leadSteps++;
                zeps.SimStep(dt);
                gens.SimStep(dt);
            }
            float heldFor = leadSteps / 60f;
            ctx.Check(spawned.Count == 1 && heldFor > GeneratorCycle.DoorLeadSeconds - 0.1f
                && heldFor < GeneratorCycle.DoorLeadSeconds + 0.1f,
                $"…and the held fighter drops {heldFor:0.00} s behind it, the decoded {GeneratorCycle.DoorLeadSeconds:0} s lead");
            ctx.Check(spawnPositions.Count == 1
                && spawnPositions[0].DistanceTo(cargobay.GlobalPosition) < 0.1f,
                $"the fighter dropped at the origin node's LIVE position (riding the moving hull) pos={spawnPositions[0]} bay={cargobay.GlobalPosition}");
            ctx.Check(spawnLooks.Count == 1 && (spawnLooks[0] - spawnPositions[0]).Normalized().Y < -0.9f,
                $"…in the authored drop attitude (pitch −90°, clamped shy of vertical) dropY={(spawnLooks[0] - spawnPositions[0]).Normalized().Y:0.##}");

            // The fast cycle: the next spawn is 7 s away, never more than 8, so the door stays
            // open through the second drop (no close anim, no second open).
            var firstPos = spawnPositions[0];
            int steps = 0;
            while (spawned.Count < 2 && steps < 60 * 12)
            {
                steps++;
                zeps.SimStep(dt);
                gens.SimStep(dt);
            }
            ctx.Check(spawned.Count == 2, $"the second fighter drops on the 7 s composed schedule t=+{steps / 60f:0.#} s");
            ctx.Check(animPlays.Count == 1,
                $"the hangar stayed open across it (close early only past an 8 s gap) plays=[{string.Join(",", animPlays)}]");
            ctx.Check(spawnPositions.Count == 2 && spawnPositions[1].DistanceTo(firstPos) > 5f,
                $"…again at the live drop point, which has flown on dist={spawnPositions[1].DistanceTo(firstPos):0.#} m");

            // max_active: a well-credited clone capped at 1 live spawn blocks after its first
            // drop (wave_size − spawned + active > max_active) for as long as it lives.
            var cappedDef = new EnemyGeneratorDef
            {
                Node = def.Node,
                VehicleParams = def.VehicleParams,
                Nets = def.Nets,
                Capacity = def.Capacity,
                MaxActive = 1,
                WaveSize = def.WaveSize,
                WavePeriod = def.WavePeriod,
                IndPeriod = def.IndPeriod,
                IsZeppelin = def.IsZeppelin,
                OpenAnim = def.OpenAnim,
                CloseAnim = def.CloseAnim,
                Origin = def.Origin,
                RotationDeg = def.RotationDeg,
                MinAltitude = def.MinAltitude,
            };
            host2 = new Node3D { Name = "multiplayer1zep", Position = new Vector3(0f, 500f, 0f) };
            ctx.Host.AddChild(host2);
            var resolvedHost2 = host2;
            int before = spawned.Count;
            capped = new AiGeneratorRuntime(new[] { cappedDef },
                (name, scope) => name.Equals("multiplayer1zep", System.StringComparison.OrdinalIgnoreCase)
                    ? resolvedHost2 : null,
                nets, ctx.PlaneName, (d, p, l, pi) => SpawnPlane(d, p, l, pi), (_, _, _) => 1, (_, _) => { });
            capped.GrantWaveCapacity("multiplayer1zep", 99);
            for (int i = 0; i < 60 * 30; i++)
                capped.SimStep(dt);
            ctx.Same(1, spawned.Count - before,
                $"max_active 1 allows exactly one live spawn in 30 s");
        }
        finally
        {
            gens?.Free();
            capped?.Free();
            zeps?.Free();
            foreach (var c in spawned)
                c.Free();
            host?.Free();
            host2?.Free();
            textures.Dispose();
        }
    }

    // The multi-zone damage chain on a real mission zeppelin, in the mission's own world (C1/M04, where
    // piratezep is live; the run's default IA1 switches it off). Real rounds prove the pipeline, then
    // the bulk gasbag kills go through runtime.DamageAt directly, the same sink minus the flight time.
    // ⚠ Aim rounds at the gasbag collider's BUILT pose, captured before ZeppelinRuntime places the
    // node: a moved physics body never re-enters the space queries inside one frame (INSTR-13).
    [Suite("zeppelin-damage",
        "multi-zone zeppelin damage (F18) on C1/M04's piratezep in its own mission world: " +
        "gasbag pools seeded from the record (120 over the def-less 0), engines from their " +
        "compiled defs (40), a no-DAMAGES_ZEPPELIN gun round strikes a gasbag and is refused, " +
        "as is a DAMAGES_ZEPPELIN round of a side blocked from its own hull (a career's gang), " +
        "while a DAMAGES_ZEPPELIN round spends real hp, an engine kill slows the zeppelin " +
        "through the F17 sqrt seam, and the survivor threshold kills with the decoded " +
        "polarity (dead at survivors 3 < required 4, NOT at the design's destroy count), " +
        "playing the authored all_pzep_gasbags death and stopping the motion")]
    internal static void ZeppelinDamageSuite(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "M04");
        ctx.RequireData(missionZrdr, $"C1/M04 zrdr");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        // Data-driven picks: the first flagged weapon (wep_14/wep_28 ship the flag), a
        // blast-less one preferred so its damage lands on exactly the struck pool, and the
        // first unflagged gun.
        WeaponDef? zepWeapon = weapons.All.FirstOrDefault(w =>
                w.DamagesZeppelin && w.HealthDamage is > 0f && w.ImpactProximity is not > 0f)
            ?? weapons.All.FirstOrDefault(w => w.DamagesZeppelin && w.HealthDamage is > 0f);
        WeaponDef? gun = weapons.All.FirstOrDefault(w =>
            w.IsGun && !w.DamagesZeppelin && w.HealthDamage is > 0f);
        ctx.Check(zepWeapon != null, $"a DAMAGES_ZEPPELIN weapon with HEALTH_DAMAGE ships");
        ctx.Check(gun != null, $"a gun without DAMAGES_ZEPPELIN ships");
        if (zepWeapon == null || gun == null)
            return;

        ctx.WithWorld("C1", collision: true, mission: "M04", world =>
        {
            var runtime = world.Session.Runtime;
            var defs = Zeppelins.Load(missionZrdr);
            ctx.Check(defs.Count == 1 && defs[0].Node == "piratezep",
                $"C1/M04 authors one zeppelin, piratezep count={defs.Count}");
            if (defs.Count != 1)
                return;
            var def = defs[0];
            var host = runtime.FindNodes("piratezep").FirstOrDefault();
            ctx.Check(host != null, $"the piratezep world node resolves in the M04 world");
            if (host == null)
                return;

            // The built pose, BEFORE ZeppelinRuntime moves the node (INSTR-13, see summary).
            var bagNode = runtime.FindNodes("gasbag1", host).FirstOrDefault();
            var engNode = runtime.FindNodes(def.Engines[0], host).FirstOrDefault();
            ctx.Check(bagNode != null && engNode != null,
                $"gasbag1 and {def.Engines[0]} resolve under the piratezep subtree");
            if (bagNode == null || engNode == null)
                return;
            var builtBagPos = bagNode.GlobalPosition;

            var nets = AiNets.Load(ctx.ChapterZrdr("C1"));
            ZeppelinRuntime? zeps = null;
            ProjectilePool? pool = null;
            TextureArchive? textures = null;
            var started = new List<string>();
            try
            {
                zeps = new ZeppelinRuntime(defs,
                    name => runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null, nets);
                zeps.WireDamage(runtime);
                var motion = zeps.MotionFor("piratezep")!;

                // Seeding: the gasbag pool carries the RECORD's 120 hp (its def has HEALTH 0),
                // the engine pool its compiled def's 40, record where authored, def where not.
                var bagPool = runtime.Destructibles.PoolsOn(bagNode).FirstOrDefault();
                var engPool = runtime.Destructibles.PoolsOn(engNode).FirstOrDefault();
                ctx.Check(bagPool != null && Mathf.IsEqualApprox(bagPool.MaxHealth, 120f),
                    $"gasbag1's pool is seeded from the record hp={bagPool?.MaxHealth ?? -1f} (authored 120)");
                ctx.Check(engPool != null && Mathf.IsEqualApprox(engPool.MaxHealth, 40f),
                    $"{def.Engines[0]}'s pool keeps its compiled def HEALTH hp={engPool?.MaxHealth ?? -1f} (authored 40)");
                ctx.Same(def.Healthy.Count, zeps.SurvivorsOf("piratezep"),
                    $"all {def.Healthy.Count} healthy entries start alive");
                if (bagPool == null || engPool == null)
                    return;

                // A live pool with the gate wired, damage routed exactly as flight wires it.
                int gateRefusals = 0;
                textures = new TextureArchive(ctx.ChapterTextures("C1"));
                pool = new ProjectilePool(textures, null, null)
                {
                    DamageSink = runtime.DamageAt,
                };
                pool.WorldDamageGate = (struckNode, weapon, team) =>
                {
                    bool allowed = zeps.GateWeaponDamage(struckNode, weapon, team);
                    if (!allowed)
                        gateRefusals++;
                    return allowed;
                };
                ctx.Host.AddChild(pool);

                // The muzzle 80 m from the gasbag's BUILT pose, aimed straight at it.
                var muzzlePos = builtBagPos + new Vector3(0f, 80f, 0f);
                var aim = (builtBagPos - muzzlePos).Normalized();
                var muzzle = new Transform3D(Basis.LookingAt(aim, Vector3.Right), muzzlePos);

                // 1. The unflagged gun: the round strikes the gasbag, the gate refuses the
                // damage, the pool is untouched.
                float before = bagPool.Health;
                pool.Spawn(gun, muzzle, Vector3.Zero);
                for (int i = 0; i < 180 && gateRefusals == 0; i++)
                    pool.SimStep(1f / 60f);
                ctx.Check(gateRefusals > 0,
                    $"the {gun.Id} round STRUCK the gasbag and was refused by the gate refusals={gateRefusals}");
                ctx.Check(Mathf.IsEqualApprox(bagPool.Health, before),
                    $"…and gasbag hp is untouched hp={bagPool.Health:0.##}");

                // A career gang hull's own side (zeppelin-travel decision 26): the flagged weapon on its team's
                // round strikes and is refused too. The block covers only a hull on that team.
                zeps.SetTeam("piratezep", AimAssist.PlayerTeam);
                zeps.OwnTeamRefused = true;
                gateRefusals = 0;
                pool.Spawn(zepWeapon, muzzle, Vector3.Zero, team: AimAssist.PlayerTeam);
                for (int i = 0; i < 180 && gateRefusals == 0; i++)
                    pool.SimStep(1f / 60f);
                ctx.Check(gateRefusals > 0 && Mathf.IsEqualApprox(bagPool.Health, before),
                    $"with friendly fire blocked for team {AimAssist.PlayerTeam}, its {zepWeapon.Id} round strikes and is refused refusals={gateRefusals} hp={bagPool.Health:0.##}");
                zeps.OwnTeamRefused = false;

                // 2. The DAMAGES_ZEPPELIN weapon: the same geometry spends real hp.
                pool.Spawn(zepWeapon, muzzle, Vector3.Zero);
                for (int i = 0; i < 180 && Mathf.IsEqualApprox(bagPool.Health, before); i++)
                    pool.SimStep(1f / 60f);
                ctx.Check(bagPool.Health <= before - zepWeapon.HealthDamage!.Value + 0.01f,
                    $"the {zepWeapon.Id} round spends its HEALTH_DAMAGE hp {before:0.##}→{bagPool.Health:0.##}");

                // 3. An engine kill drives the F17 sqrt seam: fewer alive engines, lower cap.
                runtime.OnInstanceStarted = (d, _) => { if (d.AnimName != null) started.Add(d.AnimName); };
                float capBefore = motion.EffectiveMaxSpeed;
                runtime.DamageAt(engNode, engPool.MaxHealth + 1f);
                zeps.SimStep(1f / 60f);
                ctx.Same(motion.TotalEngines - 1, motion.AliveEngines,
                    $"the destroyed engine leaves the alive count");
                ctx.Check(motion.EffectiveMaxSpeed < capBefore,
                    $"…and the sqrt curve lowers the speed cap {capBefore:0.##}→{motion.EffectiveMaxSpeed:0.##} m/s");

                // 4. The survivor threshold, in the engine: required 4 of 6. Two gasbags dead
                // (survivors 4) lives; the third (survivors 3 < 4) kills, the decoded
                // polarity. The design's destroy-count reading would still be alive here.
                runtime.DamageAt(bagNode, 10_000f); // finishes gasbag1
                runtime.DamageAt(runtime.FindNodes("gasbag2", host).FirstOrDefault(), 10_000f);
                zeps.SimStep(1f / 60f);
                ctx.Same(4, zeps.SurvivorsOf("piratezep"), $"two gasbags down leaves 4 survivors");
                ctx.Check(!zeps.IsDead("piratezep"),
                    $"survivors 4 >= required {def.NumHealthyRequired}: alive");
                runtime.DamageAt(runtime.FindNodes("gasbag3", host).FirstOrDefault(), 10_000f);
                zeps.SimStep(1f / 60f);
                ctx.Same(3, zeps.SurvivorsOf("piratezep"), $"the third leaves 3 survivors");
                ctx.Check(zeps.IsDead("piratezep"),
                    $"survivors 3 < required {def.NumHealthyRequired}: the zeppelin DIES (the decoded polarity)");
                ctx.Check(started.Contains("all_pzep_gasbags"),
                    $"the kill plays the authored hull death started=[{string.Join(", ", started)}]");

                // The dead hull stops flying: the node no longer moves.
                var restingPos = host.GlobalPosition;
                zeps.SimStep(1f);
                ctx.Check(restingPos.DistanceTo(host.GlobalPosition) < 1e-3f,
                    $"the dead zeppelin's motion is stopped");
            }
            finally
            {
                runtime.OnInstanceStarted = null;
                pool?.Free();
                zeps?.Free();
                textures?.Dispose();
            }
        });
    }

    [Suite("zeppelin-gasbag-below-zero",
        "C2B/M04's Pandora (piratezep, 80 hp gas bags, dead at 3 of 6 bags down) under the Gemini's " +
        "broadside round wep_28: a bag spent to exactly 0 hp still stands and the fifth round bursts " +
        "it (the original's FUN_004c0640 kills below zero), so twelve rounds, two full six-cannon " +
        "volleys, leave the hull alive and its kill takes fifteen")]
    internal static void ZeppelinGasbagBelowZeroSuite(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr("C2B", "M04");
        ctx.RequireData(missionZrdr, $"C2B/M04 zrdr");
        var cannonball = WeaponDefs.Load(ctx.Zrdr, null).Get(ZeppelinRuntime.BroadsideWeaponId);
        ctx.Check(cannonball?.HealthDamage is > 0f, $"{ZeppelinRuntime.BroadsideWeaponId} ships a HEALTH_DAMAGE");
        if (cannonball?.HealthDamage is not float round)
            return;

        ctx.WithWorld("C2B", collision: true, mission: "M04", world =>
        {
            var runtime = world.Session.Runtime;
            var defs = Zeppelins.Load(missionZrdr);
            var pandora = defs.FirstOrDefault(d => d.Node == "piratezep");
            var host = runtime.FindNodes("piratezep").FirstOrDefault();
            ctx.Check(pandora != null && host != null, $"C2B/M04 authors piratezep and its world node resolves");
            if (pandora == null || host == null)
                return;

            ZeppelinRuntime? zeps = null;
            try
            {
                zeps = new ZeppelinRuntime(defs,
                    name => runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null,
                    AiNets.Load(ctx.ChapterZrdr("C2B")));
                zeps.WireDamage(runtime);
                int bags = pandora.Healthy.Count;
                int toKill = bags - pandora.NumHealthyRequired + 1;
                ctx.Check(Mathf.IsEqualApprox(pandora.Gasbags[0].Hp, 80f), $"the Pandora's gas bags carry 80 hp hp={pandora.Gasbags[0].Hp}");
                int hitsToZero = Mathf.RoundToInt(pandora.Gasbags[0].Hp / round);

                // Two full volleys' worth, spread as evenly as the kill allows: every bag the kill
                // needs is taken to exactly zero, and nothing bursts.
                for (int bag = 1; bag <= toKill; bag++)
                {
                    var node = runtime.FindNodes($"gasbag{bag}", host).FirstOrDefault();
                    for (int hit = 0; hit < hitsToZero; hit++)
                        runtime.DamageAt(node, round);
                }

                zeps.SimStep(1f / 60f);
                ctx.Same(bags, zeps.SurvivorsOf("piratezep"),
                    $"{toKill * hitsToZero} rounds of {round:0} take {toKill} bags to 0 hp and every bag still stands");
                ctx.Check(!zeps.IsDead("piratezep"), $"…so the Pandora outlives two full volleys");

                for (int bag = 1; bag <= toKill; bag++)
                {
                    runtime.DamageAt(runtime.FindNodes($"gasbag{bag}", host).FirstOrDefault(), round);
                    zeps.SimStep(1f / 60f);
                    ctx.Same(bags - bag, zeps.SurvivorsOf("piratezep"), $"one more round bursts gasbag{bag}");
                }

                ctx.Check(zeps.IsDead("piratezep"),
                    $"the kill takes {toKill * (hitsToZero + 1)} rounds, survivors {zeps.SurvivorsOf("piratezep")} < {pandora.NumHealthyRequired}");
            }
            finally
            {
                zeps?.Free();
            }
        });
    }

    [Suite("zeppelin-part-velocity",
        "every part of the chapter's two Zeppelin vs Zeppelin hulls reports its own centre's "
        + "velocity (#217, the decoded FUN_004a2730 refresh): zero before the hulls' first step, "
        + "then, once they fly their nets, each part's reported velocity carries its centre to "
        + "where the next step puts it, and the target pool and the gun assist read that value")]
    internal static void ZeppelinPartVelocitySuite(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, Spec.SessionSpec.ZvzMission);
        ctx.RequireData(missionZrdr, $"{ctx.Chapter}/{Spec.SessionSpec.ZvzMission} zrdr");
        ctx.WithWorld(ctx.Chapter, collision: false, Spec.SessionSpec.ZvzMission, world =>
        {
            var runtime = world.Session.Runtime;
            var nets = AiNets.Load(ctx.ChapterZrdr(ctx.Chapter));
            var zeps = new ZeppelinRuntime(Zeppelins.Load(missionZrdr),
                name => runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null, nets);
            try
            {
                const float dt = 1f / 60f;
                zeps.WireDamage(runtime);
                var parts = new List<AimCandidate>();
                zeps.CollectTargetParts(parts);
                var pools = parts.Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
                ctx.Check(pools.Count > 0 && pools.All(p => p.Velocity == Vector3.Zero),
                    $"CONTROL: before the first step all {pools.Count} part(s) stand still");
                for (int i = 0; i < 600; i++)
                    zeps.SimStep(dt);

                var before = pools.ToDictionary(p => p, p => (p.Centre, p.Velocity));
                zeps.SimStep(dt);
                float worst = 0f, fastest = 0f;
                foreach (var (pool, (centre, vel)) in before)
                {
                    worst = Mathf.Max(worst, pool.Centre.DistanceTo(centre + (vel * dt)));
                    fastest = Mathf.Max(fastest, vel.Length());
                }

                parts.Clear();
                zeps.CollectTargetParts(parts);
                bool agree = parts.Count == pools.Count && parts.All(part =>
                    TargetPool.TryTargetGeometry(part.Source, out _, out var read, out _, out _)
                    && read != Vector3.Zero && part.Velocity == read);

                ctx.Check(fastest > 1f, $"the hull is flying, its fastest part at {fastest:0.0} m/s");
                ctx.Check(worst < 0.05f,
                    $"each part's velocity carries its centre to where the next step puts it, worst {worst:0.000} m off");
                ctx.Check(agree, $"the AI's read and the gun assist's candidate carry that same velocity");
            }
            finally
            {
                zeps.Free();
            }
        });
    }

    // The broadside chain: C3/M03's Pandora as shipped (never engaged, so nothing opens or fires
    // on a player abeam), then C1/M04's piratezep engaged as COMPLETED_ZEPCANNONS would: deploy,
    // a volley at a player stand-in (repositioned through its flight model each step to hold the
    // bearing), hold-and-retract out of arc, thinning, scatter, and the gasbag pick.
    // ⚠ Assert rounds at the spawn seam, count and direction, never as hits: a moved body never
    // re-enters the one-frame space queries (INSTR-13).
    [Suite("zeppelin-broadside",
        "broadside cannons (F19): C3/M03's Pandora as shipped (no COMPLETED_ZEPCANNONS) " +
        "neither deploys nor fires on a player abeam inside range for 30 s and does both " +
        "once engaged; then on C1/M04's engaged, flying piratezep a player inside the port " +
        "arc triggers the authored deploy anims (durations read from the defs, 4 s), the " +
        "readied side volleys real unowned wep_28 rounds lead-solved at the player while " +
        "the far side stays stowed, out-of-arc holds fire and retracts after the invented " +
        "idle window, an F18-destroyed cannon thins the next volley to 5, a " +
        "cannon_inaccuracy clone shows real scatter, and the zeppelin-vs-zeppelin arm " +
        "rand()-picks only the target's IN-ARC gasbags on constructed geometry, and a targets " +
        "name that is neither player nor a zeppelin resolves through the world node table and " +
        "is volleyed at by that node's own position while a roster name still aims at gasbags; " +
        "then C5/M04's " +
        "Dante, sharing its twelve cannon node names with two other zeppelins on the same " +
        "mission, wires its own F18 pool per cannon, volleys a held target zeppelin's gasbags, " +
        "and thins the same way once one cannon is destroyed")]
    internal static void ZeppelinBroadsideSuite(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "M04");
        ctx.RequireData(missionZrdr, $"C1/M04 zrdr");
        ctx.RequireData(ctx.MissionZrdr("C3", "M03"), $"C3/M03 zrdr");
        ctx.RequireData(ctx.MissionZrdr("C5", "M04"), $"C5/M04 zrdr");
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var wep28 = weapons.Get(ZeppelinRuntime.BroadsideWeaponId);
        ctx.Check(wep28 is { Velocity: not null },
            $"the hardcoded {ZeppelinRuntime.BroadsideWeaponId} resolves in weapons.zrd v={wep28?.Velocity ?? 0f:0}");
        if (wep28 == null)
            return;

        ctx.WithWorld("C3", collision: false, mission: "M03", world =>
            DisengagedPandora(ctx, world, weapons));

        ctx.WithWorld("C1", collision: true, mission: "M04", world =>
        {
            var runtime = world.Session.Runtime;
            var defs = Zeppelins.Load(missionZrdr);
            var def = defs[0];
            var host = runtime.FindNodes("piratezep").FirstOrDefault();
            ctx.Check(defs.Count == 1 && host != null && def.CannonInaccuracyDeg == null,
                $"C1/M04 authors piratezep (no cannon_inaccuracy), and its node resolves");
            if (host == null)
                return;

            var nets = AiNets.Load(ctx.ChapterZrdr("C1"));
            var planesGamez = ctx.Planes;
            var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
            TextureArchive? textures = null;
            ProjectilePool? pool = null;
            ZeppelinRuntime? zeps = null;
            ZeppelinRuntime? scatterZeps = null;
            ZeppelinRuntime? zvz = null;
            FlightController? player = null;
            Node3D? attackerHost = null;
            Node3D? targetHost = null;
            var started = new List<string>();
            try
            {
                textures = new TextureArchive(ctx.ChapterTextures("C1"));
                var live = new ProjectilePool(textures, null, null);
                pool = live;
                ctx.Host.AddChild(live);
                runtime.OnInstanceStarted = (d, _) => { if (d.AnimName != null) started.Add(d.AnimName); };

                zeps = new ZeppelinRuntime(defs,
                    name => runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null, nets);
                zeps.WireDamage(runtime);
                zeps.WireCannons(live, weapons);
                var bs = zeps.BroadsideOf("piratezep");
                ctx.Check(bs != null && bs.Cannons.Count == 12,
                    $"the broadside wires 6+6 cannons count={bs?.Cannons.Count ?? 0}");
                if (bs == null)
                    return;
                // C1/M04's script never runs COMPLETED_ZEPCANNONS either; the suite stands in
                // for it so the arm past the gate is exercised on shipped geometry.
                ctx.Check(!bs.CannonsEngaged && zeps.SetCannonsEngaged("piratezep", true),
                    $"the broadside wires disengaged and the script's flag engages it");
                ctx.Check(bs.Cannons.All(c => Mathf.IsEqualApprox(c.DeploySeconds, 4f)),
                    $"deploy durations are read from the authored anim defs (4 s run_time) first={bs.Cannons[0].DeploySeconds:0.##}");

                // The player stand-in: a real registered aircraft whose flight-model position
                // the suite steers to hold each phase's bearing on the FLYING hull.
                var fm = new FlightModel(stats);
                var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
                player = new FlightController
                {
                    PlaneModel = model,
                    Collider = PlaneCollider.Build(model),
                    PlayerIndex = 0,
                    Weapons = { Projectiles = live },
                    Seat = { UseKeyboard = false, PadDevices = System.Array.Empty<int>(), AllowPause = false },
                };
                player.AddChild(model);
                player.Setup(fm, null, new CamParams(), host.GlobalPosition + Vector3.Right * 300f,
                    host.GlobalPosition);
                ctx.Host.AddChild(player);

                var motion = zeps.MotionFor("piratezep")!;
                const float dt = 1f / 60f;
                Vector3 PortAbeam() => host.GlobalPosition + ZeppelinBroadside.SideNormal(
                    motion.YawRad, motion.PitchRad, BroadsideSide.Left, bs.RightSign) * 300f;
                void StepAt(System.Func<Vector3> where, int steps, ZeppelinRuntime target)
                {
                    for (int i = 0; i < steps; i++)
                    {
                        fm.Position = where();
                        target.SimStep(dt);
                        live.SimStep(dt);
                    }
                }

                // 1. In the port arc: the port cannons deploy (authored anims), starboard
                // stays stowed, and at 4 s the readied side volleys 6 real rounds.
                StepAt(PortAbeam, 30, zeps);
                ctx.Check(started.Count(a => a.StartsWith("deploy_pzep_lbroad")) == 6
                          && !started.Any(a => a.StartsWith("deploy_pzep_rbroad")),
                    $"the port six deploy, starboard stays stowed anims=[{string.Join(",", started)}]");
                ctx.Same(0, zeps.BroadsideShotsOf("piratezep"),
                    $"mid-deploy nothing fires (stowed cannons deploy INSTEAD of firing)");
                StepAt(PortAbeam, (int)(4.5f / dt), zeps);
                ctx.Same(6, zeps.BroadsideShotsOf("piratezep"),
                    $"the readied port side volleys one round per live cannon");
                // A 30 degree bound: the hull flies on between volley and check and the muzzles sit ~100 m along
                // it. The solve's exactness is pinned engine-free (ZeppelinBroadsideTests); the in-engine claim is
                // only "at the player, out of the port side".
                var volley = zeps.LastVolleyOf("piratezep");
                var portNow = ZeppelinBroadside.SideNormal(
                    motion.YawRad, motion.PitchRad, BroadsideSide.Left, bs.RightSign);
                float worstOff = 0f;
                float worstSide = 1f;
                foreach (var dir in volley)
                {
                    worstOff = Mathf.Max(worstOff, dir.AngleTo(fm.Position - host.GlobalPosition));
                    worstSide = Mathf.Min(worstSide, dir.Normalized().Dot(portNow));
                }
                ctx.Check(volley.Count == 6 && worstOff < 0.52f && worstSide > 0.5f,
                    $"every round leaves lead-solved toward the player, out of the port side dirs={volley.Count} worstOff={Mathf.RadToDeg(worstOff):0.#}° minPortDot={worstSide:0.##}");

                // 2. Out of arc: dead ahead. Fire holds through the 20 s re-fire horizon and
                // the idle window retracts the port cannons.
                started.Clear();
                int shotsBefore = zeps.BroadsideShotsOf("piratezep");
                Vector3 Ahead() => host.GlobalPosition + motion.Forward * 300f;
                StepAt(Ahead, (int)(25f / dt), zeps);
                ctx.Same(shotsBefore, zeps.BroadsideShotsOf("piratezep"),
                    $"out of both arcs the broadside holds fire for 25 s");
                ctx.Check(started.Count(a => a.StartsWith("retract_pzep_lbroad")) == 6,
                    $"the idle port cannons retract (invented {ZeppelinBroadside.StowAfterIdleSeconds:0} s window) anims=[{string.Join(",", started.Where(a => a.Contains("retract")))}]");

                // 3. F18 thinning: destroy one port cannon (its compiled def pool, HEALTH 60),
                // return to the port arc, the redeployed volley is 5, not 6.
                var lbroadNode = runtime.FindNodes(def.LeftCannons[0].Node, host).FirstOrDefault();
                var lbroadPool = lbroadNode == null ? null : runtime.Destructibles.PoolsOn(lbroadNode).FirstOrDefault();
                ctx.Check(lbroadPool != null,
                    $"'{def.LeftCannons[0].Node}' carries its compiled def pool hp={lbroadPool?.MaxHealth ?? 0f:0}");
                if (lbroadPool == null)
                    return;
                runtime.DamageAt(lbroadNode, lbroadPool.MaxHealth + 1f);
                shotsBefore = zeps.BroadsideShotsOf("piratezep");
                int guard = 0;
                while (zeps.BroadsideShotsOf("piratezep") == shotsBefore && guard++ < (int)(30f / dt))
                {
                    fm.Position = PortAbeam();
                    zeps.SimStep(dt);
                    live.SimStep(dt);
                }
                ctx.Same(5, zeps.BroadsideShotsOf("piratezep") - shotsBefore,
                    $"the destroyed cannon drops out, the volley thins to 5 after {guard * dt:0.#} s");

                // 4. Scatter: a clone authoring cannon_inaccuracy 10° (the C2B/M04 value) on
                // the same hull spreads a volley the exact solve would collapse to a point.
                var scatterDef = CloneWithInaccuracy(def, 10f);
                scatterZeps = new ZeppelinRuntime(new[] { scatterDef },
                    name => runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null, nets);
                scatterZeps.WireCannons(live, weapons);
                scatterZeps.SetCannonsEngaged("piratezep", true);
                var sMotion = scatterZeps.MotionFor("piratezep")!;
                var sBs = scatterZeps.BroadsideOf("piratezep")!;
                Vector3 SPort() => host.GlobalPosition + ZeppelinBroadside.SideNormal(
                    sMotion.YawRad, sMotion.PitchRad, BroadsideSide.Left, sBs.RightSign) * 300f;
                StepAt(SPort, (int)(5f / dt), scatterZeps);
                var scattered = scatterZeps.LastVolleyOf("piratezep");
                float maxPair = 0f;
                for (int i = 0; i < scattered.Count; i++)
                    for (int j = i + 1; j < scattered.Count; j++)
                        maxPair = Mathf.Max(maxPair, scattered[i].AngleTo(scattered[j]));
                ctx.Check(scattered.Count == 6 && maxPair > Mathf.DegToRad(1f),
                    $"cannon_inaccuracy 10° spreads the volley max pair angle {Mathf.RadToDeg(maxPair):0.##}° over {scattered.Count} rounds");

                // 5. The zeppelin-vs-zeppelin arm, constructed geometry (see summary): a near-
                // static attacker whose target zeppelin is deactivated abeam, one gasbag
                // placed outside the 0.707 arc, every pick lands on an IN-ARC bag.
                attackerHost = new Node3D { Name = "attackzep" };
                var cb1 = new Node3D { Name = "cb1", Position = new Vector3(20f, 0f, -30f) };
                var cb2 = new Node3D { Name = "cb2", Position = new Vector3(20f, 0f, 30f) };
                attackerHost.AddChild(cb1);
                attackerHost.AddChild(cb2);
                targetHost = new Node3D { Name = "targetzep" };
                var g1 = new Node3D { Name = "g1", Position = new Vector3(0f, 0f, -40f) };
                var g2 = new Node3D { Name = "g2", Position = new Vector3(0f, 0f, 40f) };
                var g3 = new Node3D { Name = "g3", Position = new Vector3(-290f, 0f, -290f) };
                targetHost.AddChild(g1);
                targetHost.AddChild(g2);
                targetHost.AddChild(g3);
                ctx.Host.AddChild(attackerHost);
                ctx.Host.AddChild(targetHost);
                var attacker = SyntheticZep("attackzep", new Vector3(0f, 4000f, 0f), nets[0].Name,
                    targets: new[] { "targetzep" });
                var target = SyntheticZep("targetzep", new Vector3(300f, 4000f, 0f), nets[0].Name,
                    deactivated: true,
                    healthy: new[] { "g1", "g2", "g3" });
                var resolvedAtt = attackerHost;
                var resolvedTgt = targetHost;
                zvz = new ZeppelinRuntime(new[] { attacker, target }, name =>
                    name == "attackzep" ? resolvedAtt : name == "targetzep" ? resolvedTgt : null, nets);
                zvz.WireCannons(live, weapons);
                zvz.SetCannonsEngaged("attackzep", true);
                for (int i = 0; i < (int)(6f / dt) && zvz.BroadsideShotsOf("attackzep") == 0; i++)
                {
                    zvz.SimStep(dt);
                    live.SimStep(dt);
                }
                var picks = zvz.LastVolleyOf("attackzep");
                ctx.Same(2, picks.Count, $"both starboard cannons fire at the target zeppelin");
                bool onlyInArc = picks.Count > 0 && picks.All(dir =>
                {
                    var fromCb = dir.Normalized();
                    float toG1 = fromCb.AngleTo(g1.GlobalPosition - attackerHost.GlobalPosition);
                    float toG2 = fromCb.AngleTo(g2.GlobalPosition - attackerHost.GlobalPosition);
                    float toG3 = fromCb.AngleTo(g3.GlobalPosition - attackerHost.GlobalPosition);
                    return Mathf.Min(toG1, toG2) < toG3;
                });
                ctx.Check(onlyInArc,
                    $"every rand()-picked aim point is an IN-ARC gasbag, never the out-of-arc g3");

                // 6. Name resolution past the roster: a targets name that is neither `player`
                // nor a zeppelin is a world node, engaged at that node's own position.
                WorldNodeTargets(ctx, nets, live, weapons);
            }
            finally
            {
                runtime.OnInstanceStarted = null;
                pool?.Free();
                zeps?.Free();
                scatterZeps?.Free();
                zvz?.Free();
                player?.Free();
                attackerHost?.Free();
                targetHost?.Free();
                textures?.Dispose();
            }
        });

        // CM24 (C5/M04)'s Dante: three zeppelins share the twelve `lbroadNN`/`rbroadNN` node
        // names on one mission, unlike C1/M04's lone piratezep above; proves its own record
        // still wires an F18 pool per cannon and thins the volley the same way.
        ctx.WithWorld("C5", collision: true, mission: "M04", world =>
            DestroyedDanteCannon(ctx, world, weapons));
    }

    // CM24 (C5/M04)'s Dante broadside: real record data for both the shooter and its
    // zeppelin-vs-zeppelin target (piratezep, held static so its own net motion never fights the
    // test's placement), engaged and volleyed at short range, then one port cannon destroyed
    // through its own F18 pool to prove the thinning F19 promises.
    internal static void DestroyedDanteCannon(TestContext ctx, TestWorld world, WeaponDefs weapons)
    {
        var runtime = world.Session.Runtime;
        var defs = Zeppelins.Load(ctx.MissionZrdr("C5", "M04"));
        var dante = defs.FirstOrDefault(d => d.Node.Equals("dantezep", System.StringComparison.OrdinalIgnoreCase));
        var pirate = defs.FirstOrDefault(d => d.Node.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase));
        var danteHost = runtime.FindNodes("dantezep").FirstOrDefault();
        var pirateHost = runtime.FindNodes("piratezep").FirstOrDefault();
        ctx.Check(dante is { LeftCannons.Count: 6, RightCannons.Count: 6 } && pirate != null
                  && danteHost != null && pirateHost != null,
            $"C5/M04 authors dantezep with 6+6 broadside cannons targeting [{string.Join(",", dante?.Targets ?? new List<string>())}], and both hulls resolve");
        if (dante == null || pirate == null || danteHost == null || pirateHost == null)
            return;

        var nets = AiNets.Load(ctx.ChapterZrdr("C5"));
        TextureArchive? textures = null;
        ProjectilePool? pool = null;
        ZeppelinRuntime? zeps = null;
        try
        {
            textures = new TextureArchive(ctx.ChapterTextures("C5"));
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            var started = new List<string>();
            runtime.OnInstanceStarted = (d, _) => { if (d.AnimName != null) started.Add(d.AnimName); };

            var resolvedDante = danteHost;
            var resolvedPirate = pirateHost;
            zeps = new ZeppelinRuntime(new[] { dante, pirate },
                name => name.Equals("dantezep", System.StringComparison.OrdinalIgnoreCase) ? resolvedDante
                    : name.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase) ? resolvedPirate
                    : null,
                nets);
            ctx.Host.AddChild(zeps);
            zeps.WireDamage(runtime);
            zeps.WireCannons(live, weapons);
            // Held static the instant it is wired (Speed is still 0 from construction): the
            // zeppelin-vs-zeppelin target must sit still for the test's own placement, never fly
            // its own net or carry a phantom velocity into the lead solve.
            zeps.Hold("piratezep");
            var bs = zeps.BroadsideOf("dantezep");
            ctx.Check(bs != null && bs.Cannons.Count == 12,
                $"the Dante wires 6+6 cannons count={bs?.Cannons.Count ?? 0}");
            if (bs == null)
                return;

            // The fire gate this item's evidence questioned: every one of the twelve authored
            // cannon nodes carries its own F18 destructible pool, despite three zeppelins sharing
            // the same twelve node names on this one mission.
            int pooled = 0;
            foreach (var cannon in dante.LeftCannons.Concat(dante.RightCannons))
            {
                var node = runtime.FindNodes(cannon.Node, danteHost).FirstOrDefault();
                if (node != null && runtime.Destructibles.PoolsOn(node).Count > 0)
                {
                    pooled++;
                }
            }
            ctx.Same(12, pooled, $"all twelve Dante cannon nodes carry an F18 destructible pool");

            ctx.Check(!bs.CannonsEngaged && zeps.SetCannonsEngaged("dantezep", true),
                $"the broadside wires disengaged and the script's flag engages it");

            var motion = zeps.MotionFor("dantezep")!;
            const float dt = 1f / 60f;
            Vector3 PortAbeam() => danteHost.GlobalPosition + ZeppelinBroadside.SideNormal(
                motion.YawRad, motion.PitchRad, BroadsideSide.Left, bs.RightSign) * 300f;
            void Step(int steps)
            {
                for (int i = 0; i < steps; i++)
                {
                    pirateHost.GlobalPosition = PortAbeam();
                    zeps.SimStep(dt);
                    live.SimStep(dt);
                    runtime.Advance(dt);
                }
            }

            Step((int)(4.5f / dt));
            ctx.Same(6, zeps.BroadsideShotsOf("dantezep"),
                $"the port six volley wep_28 at the target zeppelin's in-arc gasbags shots={zeps.BroadsideShotsOf("dantezep")}");

            var lbroadNode = runtime.FindNodes(dante.LeftCannons[0].Node, danteHost).FirstOrDefault();
            var lbroadPool = lbroadNode == null ? null : runtime.Destructibles.PoolsOn(lbroadNode).FirstOrDefault();
            ctx.Check(lbroadPool != null,
                $"'{dante.LeftCannons[0].Node}' carries its own compiled def pool hp={lbroadPool?.MaxHealth ?? 0f:0}");
            if (lbroadPool == null)
                return;
            started.Clear();
            runtime.DamageAt(lbroadNode, lbroadPool.MaxHealth + 1f);
            // The destroy def's own death sequence calls its paired panel's burn anim
            // (dtzepleft_gasbag1 at +1 s, dtzepright_gasbag1 at +8 s), an authored link from a
            // cannon's death to a gasbag skin fire; the +8 s delay needs real sim time to fire.
            Step((int)(8.5f / dt));
            // The gasbag half: already reachable through ordinary CallAnimation dispatch, with
            // no bespoke code, once the sequence has had time to run.
            ctx.Check(started.Any(a => a.StartsWith("dtzepleft_gasbag") || a.StartsWith("dtzepright_gasbag")),
                $"the destroyed cannon's own death sequence calls its paired gasbag panel's burn anim started=[{string.Join(",", started)}]");
            int shotsBefore = zeps.BroadsideShotsOf("dantezep");
            int guard = 0;
            while (zeps.BroadsideShotsOf("dantezep") == shotsBefore && guard++ < (int)(30f / dt))
            {
                pirateHost.GlobalPosition = PortAbeam();
                zeps.SimStep(dt);
                live.SimStep(dt);
            }
            // The burn the death called destroys the cannon's side-mate on the same gasbag
            // (destroy_dtzep_lbroad12, a call the runtime routes through that cannon's pool), so
            // the port volley loses two of its six, not one.
            ctx.Same(4, zeps.BroadsideShotsOf("dantezep") - shotsBefore,
                $"the destroyed Dante cannon and its burnt side-mate drop out, the volley thins to 4 after {guard * dt:0.#} s");
        }
        finally
        {
            runtime.OnInstanceStarted = null;
            pool?.Free();
            zeps?.Free();
            textures?.Dispose();
        }
    }

    // CM04 (C3/M03) as shipped: the Pandora authors targets [player] and 500 m of range, and its
    // objectives never run COMPLETED_ZEPCANNONS, so with the player abeam inside range through a
    // full deploy plus the 20 s fire delay no hatch opens and no round leaves. The same hull
    // engaged is the positive control: the gate, not the geometry, is what holds fire.
    internal static void DisengagedPandora(TestContext ctx, TestWorld world, WeaponDefs weapons)
    {
        var runtime = world.Session.Runtime;
        var defs = Zeppelins.Load(ctx.MissionZrdr("C3", "M03"));
        var def = defs.FirstOrDefault(d => d.Node.Equals("piratezep", System.StringComparison.OrdinalIgnoreCase));
        var host = runtime.FindNodes("piratezep").FirstOrDefault();
        ctx.Check(def != null && host != null && def.Targets.Count == 1
                  && ZeppelinBroadside.IsPlayerTarget(def.Targets[0]) && def.CannonFireRange == 500f,
            $"C3/M03 authors piratezep with targets [player], range 500 m, and its node resolves");
        var objectives = ObjectiveScript.Load(ctx.MissionZrdr("C3", "M03")).Objectives;
        ctx.Check(objectives.Count > 0 && objectives.All(o => o.CompletedZepcannons.Count == 0),
            $"no C3/M03 objective runs COMPLETED_ZEPCANNONS over {objectives.Count} objectives");
        if (def == null || host == null)
            return;

        var nets = AiNets.Load(ctx.ChapterZrdr("C3"));
        var planesGamez = ctx.Planes;
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        TextureArchive? textures = null;
        ProjectilePool? pool = null;
        ZeppelinRuntime? zeps = null;
        FlightController? player = null;
        var started = new List<string>();
        try
        {
            textures = new TextureArchive(ctx.ChapterTextures("C3"));
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            runtime.OnInstanceStarted = (d, _) => { if (d.AnimName != null) started.Add(d.AnimName); };

            var resolvedHost = host;
            zeps = new ZeppelinRuntime(new[] { def }, _ => resolvedHost, nets, null,
                runtime.Motions.DrivesTransform);
            ctx.Host.AddChild(zeps);
            zeps.WireDamage(runtime);
            zeps.WireCannons(live, weapons);
            var bs = zeps.BroadsideOf("piratezep");
            ctx.Check(bs is { Cannons.Count: 12, CannonsEngaged: false },
                $"the Pandora's 12 cannons wire disengaged count={bs?.Cannons.Count ?? 0}");
            if (bs == null)
                return;

            var fm = new FlightModel(stats);
            var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
            player = new FlightController
            {
                PlaneModel = model,
                Collider = PlaneCollider.Build(model),
                PlayerIndex = 0,
                Weapons = { Projectiles = live },
                Seat = { UseKeyboard = false, PadDevices = System.Array.Empty<int>(), AllowPause = false },
            };
            player.AddChild(model);
            player.Setup(fm, null, new CamParams(), host.GlobalPosition + Vector3.Right * 300f,
                host.GlobalPosition);
            ctx.Host.AddChild(player);

            var motion = zeps.MotionFor("piratezep")!;
            const float dt = 1f / 60f;
            Vector3 PortAbeam() => host.GlobalPosition + ZeppelinBroadside.SideNormal(
                motion.YawRad, motion.PitchRad, BroadsideSide.Left, bs.RightSign) * 300f;
            void Hold(float seconds)
            {
                for (int i = 0; i < (int)(seconds / dt); i++)
                {
                    fm.Position = PortAbeam();
                    zeps.SimStep(dt);
                    live.SimStep(dt);
                }
            }

            // Abeam at 300 m of 500, through the 4 s deploy, the 20 s fire delay and a margin.
            Hold(30f);
            ctx.Check(!started.Any(a => a.Contains("broad")),
                $"30 s abeam the shipped Pandora opens no hatch anims=[{string.Join(",", started.Where(a => a.Contains("broad")))}]");
            ctx.Same(0, zeps.BroadsideShotsOf("piratezep"),
                $"...and fires no {ZeppelinRuntime.BroadsideWeaponId} at the player");
            ctx.Check(bs.Cannons.All(c => c.State == ZeppelinCannonState.Stowed),
                $"every cannon is still stowed");

            // Positive control: the same hull with the script's flag set opens up on the player.
            zeps.SetCannonsEngaged("piratezep", true);
            Hold(5f);
            ctx.Check(started.Count(a => a.StartsWith("deploy_pzep_lbroad")) == 6,
                $"engaged, the port six deploy anims=[{string.Join(",", started)}]");
            ctx.Check(zeps.BroadsideShotsOf("piratezep") > 0,
                $"...and the readied side fires shots={zeps.BroadsideShotsOf("piratezep")}");
        }
        finally
        {
            runtime.OnInstanceStarted = null;
            pool?.Free();
            zeps?.Free();
            player?.Free();
            textures?.Dispose();
        }
    }

    // A copy of a shipped record with `cannon_inaccuracy` authored, the scatter
    // phase's instrument (no C1 record authors one; C2B/M04's 10° is the shipped value).
    // The name-resolution arm the original reaches through its general node table: a `targets`
    // name that is neither `player` nor a zeppelin resolves to a world node and is fired on by
    // that node's position, while a roster name still takes the gasbag branch. Constructed
    // geometry throughout, since no shipped record authors the first case at all.
    internal static void WorldNodeTargets(TestContext ctx, IReadOnlyList<AiNet> nets,
        ProjectilePool live, WeaponDefs weapons)
    {
        const float dt = 1f / 60f;

        // A constructed hull carrying the two starboard cannon nodes SyntheticZep authors.
        static Node3D Attacker(string name)
        {
            var built = new Node3D { Name = name };
            built.AddChild(new Node3D { Name = "cb1", Position = new Vector3(20f, 0f, -30f) });
            built.AddChild(new Node3D { Name = "cb2", Position = new Vector3(20f, 0f, 30f) });
            return built;
        }

        var nodeHost = Attacker("nodeattackzep");
        var surface = new Node3D { Name = "surfacehull" };
        var bagHost = Attacker("bagattackzep");
        var bagTarget = new Node3D { Name = "bagtargetzep" };
        var bag = new Node3D { Name = "bg1", Position = new Vector3(0f, 0f, -300f) };
        bagTarget.AddChild(bag);
        ZeppelinRuntime? zeps = null;
        try
        {
            ctx.Host.AddChild(nodeHost);
            ctx.Host.AddChild(surface);
            ctx.Host.AddChild(bagHost);
            ctx.Host.AddChild(bagTarget);
            var nodes = new Dictionary<string, Node3D>(System.StringComparer.OrdinalIgnoreCase)
            {
                ["nodeattackzep"] = nodeHost,
                ["surfacehull"] = surface,
                ["bagattackzep"] = bagHost,
                ["bagtargetzep"] = bagTarget,
            };
            var defs = new[]
            {
                SyntheticZep("nodeattackzep", new Vector3(0f, 5000f, 0f), nets[0].Name,
                    targets: new[] { "surfacehull" }),
                SyntheticZep("bagattackzep", new Vector3(0f, 6000f, 0f), nets[0].Name,
                    targets: new[] { "bagtargetzep" }),
                SyntheticZep("bagtargetzep", new Vector3(400f, 6000f, 0f), nets[0].Name,
                    healthy: new[] { "bg1" }, deactivated: true),
            };
            zeps = new ZeppelinRuntime(defs,
                name => nodes.TryGetValue(name, out var hit) ? hit : null, nets);
            zeps.WireCannons(live, weapons);
            ctx.Check(zeps.SetCannonsEngaged("nodeattackzep", true)
                      && zeps.SetCannonsEngaged("bagattackzep", true),
                $"both constructed attackers wire a broadside and the script's flag engages it");
            // Off the attacker's beam, so aiming at the node is distinguishable from aiming at
            // nothing; inside the record's 500 m fire range and the 0.707 starboard arc.
            surface.GlobalPosition = nodeHost.GlobalPosition + new Vector3(400f, 0f, 60f);

            for (int i = 0; i < (int)(8f / dt)
                            && (zeps.BroadsideShotsOf("nodeattackzep") == 0
                                || zeps.BroadsideShotsOf("bagattackzep") == 0); i++)
            {
                zeps.SimStep(dt);
                live.SimStep(dt);
            }

            var atNode = zeps.LastVolleyOf("nodeattackzep");
            var toSurface = surface.GlobalPosition - nodeHost.GlobalPosition;
            float worstNode = 0f;
            foreach (var dir in atNode)
                worstNode = Mathf.Max(worstNode, dir.AngleTo(toSurface));
            ctx.Same(2, atNode.Count,
                $"a targets name that is no zeppelin resolves through the world node table, and both starboard cannons fire on it");
            ctx.Check(atNode.Count == 2 && worstNode < Mathf.DegToRad(15f),
                $"every round leaves lead-solved at the world node's own position worstOff={Mathf.RadToDeg(worstNode):0.#}°");

            // The other half of the same gate: a roster name resolves as a zeppelin as it always
            // did, so its rounds go to the gasbag 300 m off the hull axis, not to the hull origin.
            var atBags = zeps.LastVolleyOf("bagattackzep");
            var toBag = bag.GlobalPosition - bagHost.GlobalPosition;
            var toHull = bagTarget.GlobalPosition - bagHost.GlobalPosition;
            float worstBag = 0f;
            float nearestHull = Mathf.Pi;
            foreach (var dir in atBags)
            {
                worstBag = Mathf.Max(worstBag, dir.AngleTo(toBag));
                nearestHull = Mathf.Min(nearestHull, dir.AngleTo(toHull));
            }
            ctx.Check(atBags.Count == 2 && worstBag < Mathf.DegToRad(15f)
                      && nearestHull > Mathf.DegToRad(25f),
                $"a zeppelin name still takes the gasbag branch: worst off the gasbag {Mathf.RadToDeg(worstBag):0.#}°, nearest the hull origin {Mathf.RadToDeg(nearestHull):0.#}°");
        }
        finally
        {
            zeps?.Free();
            nodeHost.Free();
            surface.Free();
            bagHost.Free();
            bagTarget.Free();
        }
    }

    internal static ZeppelinDef CloneWithInaccuracy(ZeppelinDef def, float inaccuracyDeg) => new()
    {
        Node = def.Node,
        Position = def.Position,
        YawDeg = def.YawDeg,
        PitchDeg = def.PitchDeg,
        MaxSpeed = def.MaxSpeed,
        MaxAccel = def.MaxAccel,
        AccelPitchDeg = def.AccelPitchDeg,
        AccelYawDeg = def.AccelYawDeg,
        MaxRateYawDeg = def.MaxRateYawDeg,
        MaxRatePitchDeg = def.MaxRatePitchDeg,
        MinPitchDeg = def.MinPitchDeg,
        MaxPitchDeg = def.MaxPitchDeg,
        Net = def.Net,
        Targets = def.Targets,
        Healthy = def.Healthy,
        NumHealthyRequired = def.NumHealthyRequired,
        Engines = def.Engines,
        Gasbags = def.Gasbags,
        CannonFireDelay = def.CannonFireDelay,
        CannonFireRange = def.CannonFireRange,
        LeftCannons = def.LeftCannons,
        RightCannons = def.RightCannons,
        CannonHealth = def.CannonHealth,
        CannonInaccuracyDeg = inaccuracyDeg,
    };

    // A minimal constructed zeppelin record for the zeppelin-vs-zeppelin phase:
    // near-static (rates/speed floored) so the constructed bearings hold while cannons
    // deploy on the fallback timing.
    internal static ZeppelinDef SyntheticZep(string node, Vector3 pos, string net,
        string[]? targets = null, string[]? healthy = null, bool deactivated = false)
    {
        var zones = new List<ZeppelinHealthyZone>();
        foreach (var h in healthy ?? System.Array.Empty<string>())
            zones.Add(new ZeppelinHealthyZone(h, "panels"));
        return new ZeppelinDef
        {
            Node = node,
            Position = pos,
            YawDeg = 0f,
            MaxSpeed = 0.1f,
            MaxAccel = 4.47f,
            AccelYawDeg = 0.1f,
            AccelPitchDeg = 0.1f,
            MaxRateYawDeg = 0.1f,
            MaxRatePitchDeg = 0.1f,
            MinPitchDeg = -30f,
            MaxPitchDeg = 30f,
            Net = net,
            Targets = targets ?? System.Array.Empty<string>(),
            Healthy = zones,
            NumHealthyRequired = 1,
            Engines = System.Array.Empty<string>(),
            Gasbags = System.Array.Empty<ZeppelinGasbag>(),
            CannonHealth = System.Array.Empty<ZeppelinCannonHealth>(),
            LeftCannons = System.Array.Empty<ZeppelinCannon>(),
            RightCannons = targets == null
                ? (IReadOnlyList<ZeppelinCannon>)System.Array.Empty<ZeppelinCannon>()
                : new[]
                {
                    new ZeppelinCannon("cb1", "deploy_cb1", "retract_cb1"),
                    new ZeppelinCannon("cb2", "deploy_cb2", "retract_cb2"),
                },
            CannonFireDelay = 20f,
            CannonFireRange = 500f,
            Deactivated = deactivated,
        };
    }

    [Suite("zeppelin-lab",
        "--zeppelin-lab=chicago stands Chicago alone on the empty stage, neutral, with the lab's panel open over it: a hook's crane swings "
        + "out for a plane put on its approach, takes it in the hook-on volume and reels it in, and lets it fall clear before it flies on "
        + "without taking it straight back, the crane then stowing, an animation plays to its end and back, a destroyed part's pool is spent, a gas bag sags under damage, the free camera holds the plane and hands it back its speed, and what a "
        + "respawn asked for outranks the flag's class in the next session. Paladin holds its fire until the lab sets it fighting, its turrets "
        + "then firing at the plane and its broadside running out, which the free camera keeps unhurt, an engine's turret holding its fire at it under the nacelle and across the hull, and holds it again once the lab ends the fight. "
        + "In a Ridgerunner duel a .30 turret, which cannot pierce the other hull's gas bags, fires at its engines")]
    internal static void ZeppelinLabFlag(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        UI.Labs.ZeppelinLab? LabOf(Launch.GameSession session) => session.FindChild("zeppelin_lab", recursive: true, owned: false) as UI.Labs.ZeppelinLab;
        var asked = new UI.Labs.ZeppelinLab.Choice("imperial", "black-hat", Wires: true);
        try
        {
            FlyFlag(ctx, "--zeppelin-lab=paladin", session =>
            {
                var zeps = session.ZeppelinHulls;
                var hull = session.WorldRuntime?.FindNodes("paladin").FirstOrDefault();
                ctx.Check(LabOf(session) != null && hull != null && zeps?.BroadsideOf("paladin") != null, $"the lab stands over Paladin with its broadside");
                ctx.Check(session.Weather == null, $"no chapter weather dims the lab's hull");
                if (LabOf(session) is not { } lab || hull == null || zeps == null)
                    return;
                var turrets = Turrets(zeps);
                int Shots() => turrets.Sum(t => t.ShotsFired);
                bool RunOut() => zeps.BroadsideOf("paladin")!.Cannons.Any(c => c.State == ZeppelinCannonState.Ready);
                Vector3 Abeam() => hull.GlobalPosition + (hull.GlobalBasis.X.Normalized() * 450f);
                Hold(session, hull, Abeam, 15f);
                ctx.Check(!lab.Fighting && turrets.Count > 0 && Shots() == 0 && !RunOut(), $"neutral, its {turrets.Count} turret(s) fire {Shots()} round(s) at a plane abeam, its broadside run out {RunOut()}");
                lab.Fight(true);
                Hold(session, hull, Abeam, 30f, () => Shots() > 0 && RunOut());
                ctx.Check(lab.Fighting && Shots() > 0 && RunOut(), $"fighting, its turrets fire {Shots()} round(s) and its broadside runs out ({RunOut()})");
                var plane = session.Rigs[0].Controller!;
                plane.Respawn();
                lab.Look(true);
                int seen = Shots();
                Hold(session, hull, Abeam, 25f);
                ctx.Check(plane.InPlay && Shots() > seen && zeps.BroadsideShotsOf("paladin") == 0,
                    $"under the free camera the held plane takes {Shots() - seen} more round(s)' fire and stays in play ({plane.InPlay}), the broadside firing {zeps.BroadsideShotsOf("paladin")} at it");
                HoldsOutsideArc(ctx, session, hull, turrets[0]);
                lab.Look(false);
                ctx.Check(plane.Damage != null, $"the view given back, the plane can be hurt again");
                // The plane's .70 gun fires every 0.166 s, and half that rate is every 0.332 s.
                float start = turrets[0].RefireWindow.Max;
                lab.PaceGuns(0f);
                float own = turrets[0].RefireWindow.Max;
                lab.PaceGuns(0.5f);
                float half = turrets[0].RefireWindow.Max;
                lab.PaceGuns(1f);
                float full = turrets[0].RefireWindow.Max;
                lab.PaceGuns(0f);
                ctx.Check(turrets[0].Weapon.Id == "wep_170" && Mathf.IsEqualApprox(full, 0.166f, 1e-3f) && Mathf.IsEqualApprox(half, 2f * full) && start == full && own == turrets[0].RefireWindow.Max && own == turrets[0].Def.FireRateMax,
                    $"its .70 turrets start at a plane's rate ({start:0.###} s), fire every {own:0.###} s at their own, {half:0.###} s at half a plane's rate and {full:0.###} s at a plane's, and go back ({turrets[0].RefireWindow.Max:0.###} s)");
                lab.Fight(false);
                Hold(session, hull, Abeam, 2f);
                int spent = Shots();
                Hold(session, hull, Abeam, 15f);
                ctx.Check(!lab.Fighting && Shots() == spent && zeps.BroadsideOf("paladin")!.CannonsEngaged == false, $"the fight ended, it fires {Shots() - spent} more round(s)");
            });
            FlyFlag(ctx, "--zeppelin-lab=chicago", session =>
            {
                var world = session.WorldRuntime;
                var hull = world?.FindNodes("chicago").FirstOrDefault();
                ctx.Check(LabOf(session) != null && hull != null && session.ZeppelinHulls?.LiveCount == 1, $"the lab stands over one hull, Chicago");
                if (LabOf(session) is not { } lab || hull == null || session.Rigs[0].Controller is not { } plane)
                    return;
                var hook = lab.Hooks[0];
                var hooks = ZeppelinHooks.Of(hull, world!)!;
                var animations = ModelAnimations.Of(hull)!;
                lab.PutOnApproach(hook);
                lab.Step();
                ctx.Check(!animations.Finished(hook.Animation!) && lab.HookedOn == null, $"a plane put on the {hook.Kind}'s approach swings its crane out and is not taken yet");
                Steps(animations, hooks.LengthOf(hook) + 0.1f);
                var dock = hooks.Frame(hook);
                plane.Activate(dock.Origin + (dock.Basis.Z * 10f), dock.Origin, -dock.Basis.Z * 45f);
                lab.Step();
                float taken = plane.WorldPosition.DistanceTo(hook.Point.GlobalPosition);
                for (int i = 0; i < 120; i++)
                    lab.Step();
                float under = hook.Point.GlobalPosition.Y - plane.WorldPosition.Y;
                ctx.Check(lab.HookedOn == hook && plane.Held && taken > 3f && under is > 1f and < 2f && plane.WorldPosition.DistanceTo(hook.Point.GlobalPosition) < 2f,
                    $"in the hook-on volume the hook takes the plane {taken:0.0} m off and reels it in to hang {under:0.0} m under its point");
                var hung = plane.WorldPosition;
                lab.Release();
                lab.Step();
                bool falling = plane.Held && lab.HookedOn == null;
                int steps = 1;
                for (; plane.Held && steps < 120; steps++)
                    lab.Step();
                float fell = hung.Y - plane.WorldPosition.Y;
                ctx.Check(falling && !plane.Held && fell > 4f && plane.WorldVelocity.Y < -5f && plane.WorldVelocity.Length() > 40f && Mathf.Abs((steps * GameClock.FixedDt) - ZeppelinHooks.DropSeconds) < 0.05f,
                    $"released, it falls {fell:0.0} m clear over {steps * GameClock.FixedDt:0.00} s, then flies off at {plane.WorldVelocity.Length():0} m/s, sinking {-plane.WorldVelocity.Y:0} m/s, and is not taken straight back");
                lab.Step();
                Steps(animations, hooks.LengthOf(hook) + 0.1f);
                ctx.Check(lab.HookedOn == null && animations.Off(hook.Animation!) < 0.01f,
                    $"the plane flying off just under it, the {hook.Kind} crane stows ({animations.Off(hook.Animation!):0.000} off its stowed pose)");

                float speed = plane.WorldVelocity.Length();
                lab.Look(true);
                bool held = plane.Held && plane.CameraOwned;
                lab.Look(false);
                ctx.Check(held && !plane.Held && !plane.CameraOwned && Mathf.Abs(plane.WorldVelocity.Length() - speed) < 1f, $"the free camera holds the plane and gives it back at its speed");

                string played = lab.Animations[0];
                lab.Play(played);
                Steps(animations, animations.LengthOf(played)!.Value + 0.1f);
                float atEnd = animations.Off(played);
                lab.Play(played);
                Steps(animations, animations.LengthOf(played)!.Value + 0.1f);
                ctx.Check(atEnd < 0.01f && animations.Off(played, backward: true) < 0.01f, $"{played} plays to its end and back");

                int before = lab.Parts.Count(p => p.Status == DestructibleRegistry.State.Destroyed);
                var part = lab.Parts.First(p => p.DamageNode.Name.ToString().Contains("eng", System.StringComparison.OrdinalIgnoreCase));
                lab.Destroy(part);
                ctx.Check(before == 0 && part.Status == DestructibleRegistry.State.Destroyed, $"{part.DamageNode.Name} of {lab.Parts.Count} part(s) is destroyed");

                // A gas bag hit past 60 % of its hit points dips between its girders and darkens, and fills again once it seals back.
                var bag = lab.Parts.First(p => p.DamageNode.FindChild("body", recursive: false, owned: false) != null);
                var canvas = (Node3D)bag.DamageNode.FindChild("body", recursive: false, owned: false);
                var sags = new Dictionary<DestructibleRegistry.Instance, (int Stage, List<ShaderMaterial> Canvas)>();
                ZeppelinRigger.Sag(bag, sags);
                var pose = canvas.Transform;
                world!.DamageAt(bag.DamageNode, bag.MaxHealth * 0.5f, plane.PlayerIndex);
                ZeppelinRigger.Sag(bag, sags);
                float Dip() => sags[bag].Canvas.Count == 0 ? -1f : sags[bag].Canvas.Max(m => m.GetShaderParameter("csky_sag").AsSingle());
                float dipped = Dip();
                var axis = sags[bag].Canvas.FirstOrDefault()?.GetShaderParameter("csky_sag_axis").AsVector4() ?? default;
                var dark = canvas.FindChildren("*", nameof(MeshInstance3D), true, false).Append(canvas).OfType<MeshInstance3D>().First(m => m.Mesh != null)
                    .GetInstanceShaderParameter(SceneBuilder.TintParam).AsColor().A;
                bag.Health = bag.MaxHealth;
                ZeppelinRigger.Sag(bag, sags);
                ctx.Check(dipped > 0f && axis.W - axis.Z > 10f && dark > 0.1f && Dip() == 0f && canvas.Transform.IsEqualApprox(pose),
                    $"{bag.DamageNode.Name} at half its hit points dips {dipped:0.000} of its radius between its girders over {axis.W - axis.Z:0} m under a {dark:0.00} shade, its outline kept, and fills again sealed ({Dip():0.000})");

                var effects = session.FindChild("world_effects", recursive: true, owned: false);
                int Staged(string effect) => effects?.FindChildren($"*{effect}*", owned: false).Count ?? 0;
                ctx.Check(Staged(GeneratedEffects.SmallBlast) > 0 && Staged(GeneratedEffects.LargeBlast) > 0,
                    $"a shipped chapter's effects hold the blasts a hull's parts die in ({Staged(GeneratedEffects.SmallBlast)} small, {Staged(GeneratedEffects.LargeBlast)} large)");

                bool restarted = false;
                var other = new UI.Labs.ZeppelinLab(world!, hull, asked, plane, session.Rigs[0].Camera, () => restarted = true);
                ctx.Check(other.Respawn(asked) && restarted && UI.Labs.ZeppelinLab.Asked == asked, $"a respawn restarts the session on its pick");
                other.Free();
            });
            FlyFlag(ctx, "--zeppelin-lab=chicago", session =>
                ctx.Check(session.ZeppelinHulls?.NodeAt(0) == "imperial" && LabOf(session)?.Hooks.Count > 0, $"the next session stands the hull asked for ({session.ZeppelinHulls?.NodeAt(0) ?? "none"})"));
        }
        finally
        {
            UI.Labs.ZeppelinLab.Asked = null;
        }

        // Ridgerunner's .30 guns cannot pierce an armored hull's gas bags, so they fire at its engines instead.
        FlyFlag(ctx, "--zeppelin-duel=ridgerunner,ridgerunner,400,900", session =>
        {
            var zeps = session.ZeppelinHulls;
            var hull = zeps?.NodeAt(0) is { } node ? session.WorldRuntime?.FindNodes(node).FirstOrDefault() : null;
            ctx.Check(zeps?.LiveCount == 2 && hull != null && session.FindChild("zeppelin_duel", recursive: true, owned: false) is Launch.ZeppelinDuel,
                $"the duel flies two Ridgerunners ({zeps?.LiveCount ?? 0})");
            if (zeps == null || hull == null || session.FindChild("zeppelin_duel", recursive: true, owned: false) is not Launch.ZeppelinDuel duel)
                return;
            var guns = Turrets(zeps);
            bool AtEngine() => guns.Any(t => t.ShotsFired > 0 && t.TargetSource is DestructibleRegistry.Instance { HullEngine: true });
            // The duel runs under --det, whose session steps from its frame rather than its physics tick.
            for (int i = 0; i < (int)(240f / Utils.GameClock.FixedDt) && !AtEngine(); i++)
            {
                if (i % 30 == 0)
                    session.Rigs[0].Controller!.PlaceHeld(hull.GlobalPosition + new Vector3(2000f, 2000f, 0f), hull.GlobalPosition);
                session._Process(Utils.GameClock.FixedDt);
                duel._Process(Utils.GameClock.FixedDt);
            }
            ctx.Check(AtEngine() && guns.All(t => t.HullArmor != null && t.TargetSource is not DestructibleRegistry.Instance { Gasbag: true }),
                $"an armored hull's .30 turret fires at the other hull's engine ({guns.Count(t => t.TargetSource is DestructibleRegistry.Instance { HullEngine: true })} of {guns.Count} on one)");
        });
    }

    [Suite("zeppelin-lab-fittings",
        "--zeppelin-lab=cargo_hull on each fitting the lab picks: the side, stern and trapeze cranes each stand alone as the hull's one hook, "
        + "swing out for a plane put on their approach, take and reel it in, let it go at the raid's depth, the stern crane's under the tail's lower fin, and stow once it flies. "
        + "The decked hull takes a plane on the deck's approach and sets it down on its touchdown, and lets it go over the deck. "
        + "Destroyed, the hull sinks onto the stage's ground and plays the crash once there")]
    internal static void ZeppelinLabFittings(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        const string flag = "--zeppelin-lab=" + Session.Career.CargoHull.Node;
        UI.Labs.ZeppelinLab.Choice Pick(string fitting) => new(Session.Career.CargoHull.Node, Session.Career.CargoHull.Gang.Id, Fitting: fitting);
        try
        {
            foreach (string fitting in new[] { "side", "stern", "trapeze" })
            {
                UI.Labs.ZeppelinLab.Asked = Pick(fitting);
                FlyFlag(ctx, flag, session => LabCrane(ctx, session, fitting));
            }

            UI.Labs.ZeppelinLab.Asked = Pick("deck");
            FlyFlag(ctx, flag, session => LabDeckAndCrash(ctx, session), audible: true);
        }
        finally
        {
            UI.Labs.ZeppelinLab.Asked = null;
        }
    }

    [Suite("zeppelin-class-flag",
        "--zeppelin=cargo_hull in C1's free flight builds the cargo zeppelin 1200 m ahead of the player on the enemy team, "
        + "flying IA1's multiplayer1zep route, with its five gas bags, eight engines and four turrets pooled and live, firing the chapter's AA gun; "
        + "--zeppelin=echo builds Echo with six double .50 turrets that fire wep_150 at a hostile in arc and go quiet when their pool is spent; "
        + "Echo's trapeze and Chicago's side crane stand stowed, swing out to where their approach's hook-on volume hangs, "
        + "their hook points carried with them, and stow again, and Chicago's bay doors open while a plane hangs and shut after; "
        + "--zeppelin=stonewall builds Stonewall with its broadside engaged at the player: the facing flank's battery runs its own deploy action to its end pose on the sim clock and volleys wep_28 at the class's calibre factor while the far flank stays stowed, a gun shot dead leaves the next volley a round short, the battery retracts once the player is out of range, and its nose flak turret fires wep_27 at the player ahead of it; "
        + "an unknown class builds no hull and the session flies on")]
    internal static void ZeppelinClassFlag(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        void Fly(string flag, System.Action<Launch.GameSession> check) => FlyFlag(ctx, flag, check);

        Fly("--zeppelin=cargo_hull", session =>
        {
            var zeps = session.ZeppelinHulls;
            var host = session.WorldRuntime?.FindNodes("cargo_hull").FirstOrDefault();
            ctx.Check(zeps?.LiveCount == 1 && zeps.NodeAt(0) == "cargo_hull" && host != null,
                $"the one flown hull is the cargo zeppelin ({zeps?.LiveCount ?? 0} hull(s), node {zeps?.NodeAt(0) ?? "none"}, built {host != null})");
            if (zeps == null || host == null || session.Rigs[0].Controller is not { } player)
                return;
            float range = host.GlobalPosition.DistanceTo(player.WorldPosition);
            ctx.Check(range is > 1000f and < 1400f, $"it starts {range:0} m from the player");
            var parts = new List<HullPart>();
            zeps.CollectHullParts(0, parts);
            int Live(HullPartKind kind) => parts.Count(p => p.Kind == kind && p.Live);
            var turrets = parts.Where(p => p.Kind == HullPartKind.Turret).Select(p => p.Source).OfType<TurretController>().ToList();
            ctx.Check(Live(HullPartKind.Gasbag) == 5 && Live(HullPartKind.Engine) == 8 && Live(HullPartKind.Turret) == 4,
                $"every pool is live: {Live(HullPartKind.Gasbag)} gas bag(s), {Live(HullPartKind.Engine)} engine(s), {Live(HullPartKind.Turret)} turret(s)");
            var aimed = new List<AimCandidate>();
            zeps.CollectTargetParts(aimed);
            int enemy = Session.InstantAction.InstantActionRuntime.EnemyTeam;
            ctx.Check(aimed.Count == 13 && aimed.All(a => a.Team == enemy) && turrets.All(t => t.Activated && t.Team == enemy),
                $"its gas bags and engines ({aimed.Count} part(s), teams {string.Join(",", aimed.Select(a => a.Team).Distinct())}) and its turrets (teams {string.Join(",", turrets.Select(t => t.Team).Distinct())}, awake {turrets.Count(t => t.Activated)}) are on the enemy team {enemy}");
            ctx.Check(turrets.All(t => t.Weapon.Id == t.Def.WeaponName && t.RefireWindow == (t.Def.FireRateMin, t.Def.FireRateMax)),
                $"its turrets fire the chapter's AA gun at its rate: {string.Join(", ", turrets.Select(t => Utils.Log.Format($"{t.Weapon.Id} {t.RefireWindow.Min:0.##}-{t.RefireWindow.Max:0.##} s")))}");
        });
        Fly("--zeppelin=echo", session =>
        {
            var zeps = session.ZeppelinHulls;
            var host = session.WorldRuntime?.FindNodes("echo").FirstOrDefault();
            ctx.Check(zeps?.LiveCount == 1 && zeps.NodeAt(0) == "echo" && host != null, $"the one flown hull is Echo ({zeps?.LiveCount ?? 0} hull(s), built {host != null})");
            if (zeps == null || host == null || session.Rigs[0].Controller is not { } player)
                return;
            var parts = new List<HullPart>();
            zeps.CollectHullParts(0, parts);
            int Live(HullPartKind kind) => parts.Count(p => p.Kind == kind && p.Live);
            var turrets = parts.Where(p => p.Kind == HullPartKind.Turret).Select(p => p.Source).OfType<TurretController>().ToList();
            int enemy = Session.InstantAction.InstantActionRuntime.EnemyTeam;
            int pooled = turrets.Count(t => session.WorldRuntime!.Destructibles.All.Any(d => d.Anchor == t.Site));
            ctx.Check(Live(HullPartKind.Gasbag) == 2 && Live(HullPartKind.Engine) == 4 && Live(HullPartKind.Turret) == 6 && pooled == 6 && turrets.All(t => t.Activated && t.Team == enemy),
                $"2 gas bags, 4 engines and 6 turrets live ({Live(HullPartKind.Gasbag)}, {Live(HullPartKind.Engine)}, {Live(HullPartKind.Turret)}), the turrets pooled ({pooled}) and awake on the enemy team {enemy} (awake {turrets.Count(t => t.Activated)}, teams {string.Join(",", turrets.Select(t => t.Team).Distinct())})");
            // The saved default fires a zeppelin's gun at a plane's .50 rate, every 0.125 s, split between its two barrels.
            ctx.Check(turrets.All(t => t.Weapon.Id == "wep_150" && Mathf.IsEqualApprox(t.RefireWindow.Min, 0.0625f, 1e-3f) && t.RefireWindow.Min == t.RefireWindow.Max),
                $"each double .50 turret fires wep_150 at a plane's rate over its two barrels: {string.Join(", ", turrets.Select(t => Utils.Log.Format($"{t.Weapon.Id} {t.RefireWindow.Min:0.##}-{t.RefireWindow.Max:0.##} s")))}");

            // The nose turret, turret4 after the four engine mounts, takes the player held ahead of the bow and above it.
            var nose = turrets.FirstOrDefault(t => t.Site?.GetMeta("part").AsString() == "turret4");
            ctx.Check(nose != null, $"the nose turret is turret4");
            if (nose == null)
                return;
            TurretFires(ctx, session, host, nose, "wep_150");
            session.WorldRuntime!.DamageAt(nose.Site!, 1000f, player.PlayerIndex);
            Hold(session, host, () => InArc(nose), 10f * Utils.GameClock.FixedDt);
            int fired = nose.ShotsFired;
            Hold(session, host, () => InArc(nose), 300f * Utils.GameClock.FixedDt);
            ctx.Check(!nose.Alive && nose.ShotsFired == fired && turrets.Count(t => t.Alive) == 5,
                $"its pool spent, it goes quiet ({nose.ShotsFired - fired} round(s) after) and 5 turrets fly on ({turrets.Count(t => t.Alive)})");
            HooksSwing(ctx, session, host, "trapeze");
        });
        Fly("--zeppelin=chicago", session =>
        {
            if (session.WorldRuntime?.FindNodes("chicago").FirstOrDefault() is not { } host)
            {
                ctx.Check(false, $"--zeppelin=chicago builds Chicago");
                return;
            }

            HooksSwing(ctx, session, host, "side");
            var animations = ModelAnimations.Of(host);
            var hooks = ZeppelinHooks.Of(host, session.WorldRuntime);
            var leaves = new[] { "bay_door0_l", "bay_door0_r" }.Select(n => host.FindChild(n, recursive: true, owned: false) as Node3D).OfType<Node3D>().ToList();
            float Angle() => leaves.Count == 0 ? 0f : leaves.Min(l => Mathf.RadToDeg(l.Quaternion.GetAngle()));
            float shut = Angle();
            hooks?.Hang(true);
            Steps(animations, (animations?.LengthOf(ZeppelinHooks.Doors) ?? 0f) + 0.1f);
            float open = Angle();
            hooks?.Hang(false);
            Steps(animations, (animations?.LengthOf(ZeppelinHooks.Doors) ?? 0f) + 0.1f);
            ctx.Check(leaves.Count == 2 && shut < 0.1f && Mathf.Abs(open - 80f) < 0.5f && Angle() < 0.1f,
                $"Chicago's two bay door leaves ({leaves.Count}) stand shut ({shut:0.0} deg), open {open:0.0} deg while a plane hangs and shut again after ({Angle():0.0} deg)");
        });
        Fly("--zeppelin=stonewall", session => StonewallBroadsideAndFlak(ctx, session));
        Fly("--zeppelin=no_such_class", session =>
            ctx.Check(session.ZeppelinHulls == null && session.WorldRuntime?.FindNodes("no_such_class").Count == 0,
                $"an unknown class builds no hull ({session.ZeppelinHulls?.LiveCount ?? 0} flown)"));
    }

    [Suite("zeppelin-hangar-bay",
        "--zeppelin=stonewall in C1's free flight gives Stonewall's hangar bay a plane generator on the hull credited with the class's reserve of 48; "
        + "with the reserve spent down to 3, the bay's doors open on the sim clock and its owner's planes drop from the bay's origin on the enemy team, "
        + "never more than max_active 2 aloft, a third only once one is down, and none past the reserve; "
        + "on a fresh hull, wrecking the bay after its first launch shows its burnt casing and stops its launches with 47 of the reserve left")]
    internal static void ZeppelinHangarBay(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        void Fly(System.Action<Launch.GameSession, Node3D, AiGeneratorRuntime, LaunchReserve> check) => FlyFlag(ctx, "--zeppelin=stonewall", session =>
        {
            var host = session.WorldRuntime?.FindNodes("stonewall").FirstOrDefault();
            var generators = session.Generators;
            var reserve = generators?.ReserveOf("stonewall");
            ctx.Check(host != null && generators?.LiveCount == 1 && reserve?.Remaining == 48,
                $"Stonewall is built ({host != null}) with {generators?.LiveCount ?? 0} bay generator(s) sharing a reserve of {reserve?.Remaining}");
            if (host != null && generators != null && reserve != null)
                check(session, host, generators, reserve);
        });

        Fly((session, host, generators, reserve) =>
        {
            // The hull starts at the player's height, too low over C1's airstrip plateau for a dropped plane to pull out.
            session.ZeppelinHulls!.Raise("stonewall", 300f);
            BayLaunches(ctx, session, host, generators, reserve, keep: 3);
        });
        Fly((session, host, generators, reserve) =>
        {
            int launches = 0;
            generators.AircraftLaunched += (_, _) => launches++;
            var bay = host.FindChild("hangar0", recursive: false, owned: false) as Node3D;
            var wreck = bay?.FindChild("hangar0_wreck", recursive: false, owned: false) as Node3D;
            var healthy = bay?.FindChild("hangar0_healthy", recursive: false, owned: false) as Node3D;
            if (session.Rigs[0].Controller is not { } player || bay == null || wreck == null || healthy == null)
            {
                ctx.Check(false, $"the bay ({bay != null}), its healthy casing ({healthy != null}) and its wreck ({wreck != null}) are built");
                return;
            }

            Hold(session, host, () => OffBroadside(host), 40f, () => launches >= 1);
            bool shownBefore = healthy.Visible && !wreck.Visible;
            session.WorldRuntime!.DamageAt(bay, 1e6f, player.PlayerIndex);
            Hold(session, host, () => OffBroadside(host), 30f);
            ctx.Check(launches == 1 && reserve.Remaining == 47 && shownBefore && !healthy.Visible && wreck.Visible,
                $"wrecked after its first launch, the bay shows its burnt casing ({shownBefore} -> healthy {healthy.Visible}, wreck {wreck.Visible}) and launches no more ({launches} launched, {reserve.Remaining} of the reserve left)");
        });
    }

    [Suite("zeppelin-strafe-wires",
        "The flown Echo and its cranes are followed for every plane's contact test, their bodies on the hulls' layer. "
        + "Echo's model with its own wire ring at its gas bag seam, built twice in C1's free flight: asked for wires, the node "
        + "shows, its hulls are solid and span no more than a post's side along the hull, the player's hulls strike a drawn cable of "
        + "the ring moving head-on and across at the fleet's longest wire travel a sweep and turning in every phase and never 0.3 m clear over the post, the AI's "
        + "contact test strikes it in every phase as well, which its own ray alone does not, and a still ring's with no ray more, a hull put down elsewhere is not swept over the jump, "
        + "the player's own hulls swept along the spine through the ring's top post strike it and "
        + "swept 12 m over the post's top pass clear; not asked, the node is hidden, its hulls disabled, and neither sweep strikes. "
        + "Imperial, whose seams all foul an engine pod, is built for the Russian nation with its wires asked for: its rings, slid off "
        + "the seams, show with their hulls solid, and it wears the Worker paint job that owner always wears, its mask read")]
    internal static void ZeppelinStrafeWires(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        FlyFlag(ctx, "--zeppelin=echo --ai=player_pfighter", session =>
        {
            var cls = ZeppelinCatalogue.Shipped.Classes["echo"];
            if (session.Rigs[0].Controller is not { } player || session.WorldRuntime is not { } world)
            {
                ctx.Check(false, $"the free flight has a player and a world");
                return;
            }

            HullsAreFollowed(ctx, session);

            float span = cls.LengthM * 0.3f;
            Session.Career.CargoHull.Forget();
            try
            {
                foreach (bool asked in new[] { true, false })
                {
                    var stand = new Node3D { Name = asked ? "wires_on" : "wires_off", Position = player.WorldPosition + new Vector3(asked ? 3000f : -3000f, 2000f, 0f) };
                    (world.WorldRoot ?? session).AddChild(stand);
                    var hull = Session.Career.CargoHull.Build(cls, stand, world, null, wires: asked);
                    var wires = hull?.FindChild(ZeppelinRigger.WiresPart, recursive: false, owned: false) as Node3D;
                    var shapes = wires?.FindChildren("*", nameof(CollisionShape3D), recursive: true, owned: false).OfType<CollisionShape3D>().ToList() ?? new();
                    if (hull == null || wires == null || shapes.Count == 0)
                    {
                        ctx.Check(false, $"echo's hull is built ({hull != null}) with its wires ({wires != null}) and their {shapes.Count} hull shape(s)");
                        stand.QueueFree();
                        continue;
                    }

                    var bodies = hull.FindChildren("*", nameof(StaticBody3D), recursive: true, owned: false).OfType<StaticBody3D>().ToList();
                    void Sync()
                    {
                        foreach (var body in bodies)
                            PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
                    }
                    Sync();

                    // The ring's highest point is its top post's tip over the spine, read off the hulls in the hull's frame.
                    var local = hull.GlobalTransform.AffineInverse();
                    var corners = shapes.Where(s => s.Shape is ConcavePolygonShape3D).SelectMany(s => ((ConcavePolygonShape3D)s.Shape).GetFaces().Select(v => local * s.GlobalTransform * v)).ToList();
                    float top = corners.Count > 0 ? corners.Max(v => v.Y) : 0f;

                    // A ring square across the hull spans along it only its widest bar, a post, plus float slack.
                    float along = corners.Count > 0 ? corners.Max(v => v.Z) - corners.Min(v => v.Z) : 0f;
                    ctx.Check(along < WirePostM + 0.05f, $"echo's ring stands square across the hull, its hulls {along:0.00} m along it");
                    bool Sweep(float y) => player.WorldBlocksHulls(hull.GlobalTransform * new Vector3(0f, y, -span), hull.GlobalTransform * new Vector3(0f, y, span), hull.GlobalBasis);
                    bool into = Sweep(top - 3f), over = Sweep(top + 12f);
                    ctx.Check(wires.IsVisibleInTree() == asked && shapes.All(s => s.Disabled != asked) && top > 0f && into == asked && !over,
                        $"{(asked ? "asked for" : "not asked for")} wires, the node is shown {wires.IsVisibleInTree()}, its {shapes.Count} hull shape(s) disabled [{string.Join(",", shapes.Select(s => s.Disabled))}], the post's top at y {top:0.0}; swept through the post the plane {(into ? "strikes" : "passes")}, swept over it {(over ? "strikes" : "passes")}");
                    if (asked)
                        MovingWireStrikes(ctx, player, hull, wires, top, Sync);
                    stand.QueueFree();
                }

                var imperialStand = new Node3D { Name = "imperial_wires", Position = player.WorldPosition + new Vector3(0f, 2000f, 4000f) };
                (world.WorldRoot ?? session).AddChild(imperialStand);
                var imperial = Session.Career.CargoHull.Build(ZeppelinCatalogue.Shipped.Classes["imperial"], imperialStand, world, Session.Career.Factions.Shipped.Of("russian"), wires: true);
                var rings = imperial?.FindChild(ZeppelinRigger.WiresPart, recursive: false, owned: false) as Node3D;
                var solid = rings?.FindChildren("*", nameof(CollisionShape3D), recursive: true, owned: false).OfType<CollisionShape3D>().Where(s => !s.Disabled).ToList() ?? new();
                string mask = imperial?.GetMeta(Session.Career.CargoHull.PaintMeta, string.Empty).AsString() ?? string.Empty;
                ctx.Check(rings?.IsVisibleInTree() == true && solid.Count > 0 && mask == "imperial_mask_nation_worker" && GeneratedModels.Picture(mask) != null,
                    $"Imperial for the Russian nation is built ({imperial != null}) with its wires shown ({rings?.IsVisibleInTree()}) on {solid.Count} solid hull shape(s), painted with mask '{mask}'");
                imperialStand.QueueFree();
            }
            finally
            {
                Session.Career.CargoHull.Forget();
            }
        });
    }

    [Suite("zeppelin-class-live-echo", ClassLiveWhat)]
    internal static void ZeppelinClassLiveEcho(TestContext ctx) => ClassLive(ctx, "echo");

    [Suite("zeppelin-class-live-cargo-hull", ClassLiveWhat)]
    internal static void ZeppelinClassLiveCargoHull(TestContext ctx) => ClassLive(ctx, "cargo_hull");

    [Suite("zeppelin-class-live-chicago", ClassLiveWhat)]
    internal static void ZeppelinClassLiveChicago(TestContext ctx) => ClassLive(ctx, "chicago");

    [Suite("zeppelin-class-live-imperial", ClassLiveWhat)]
    internal static void ZeppelinClassLiveImperial(TestContext ctx) => ClassLive(ctx, "imperial");

    [Suite("zeppelin-class-live-kyritz", ClassLiveWhat)]
    internal static void ZeppelinClassLiveKyritz(TestContext ctx) => ClassLive(ctx, "kyritz");

    [Suite("zeppelin-class-live-legacy", ClassLiveWhat)]
    internal static void ZeppelinClassLiveLegacy(TestContext ctx) => ClassLive(ctx, "legacy");

    [Suite("zeppelin-class-live-liberty", ClassLiveWhat)]
    internal static void ZeppelinClassLiveLiberty(TestContext ctx) => ClassLive(ctx, "liberty");

    [Suite("zeppelin-class-live-san-jacinto", ClassLiveWhat)]
    internal static void ZeppelinClassLiveSanJacinto(TestContext ctx) => ClassLive(ctx, "san_jacinto");

    [Suite("zeppelin-class-live-sealth", ClassLiveWhat)]
    internal static void ZeppelinClassLiveSealth(TestContext ctx) => ClassLive(ctx, "sealth");

    [Suite("zeppelin-class-live-altsoba", ClassLiveWhat)]
    internal static void ZeppelinClassLiveAltsoba(TestContext ctx) => ClassLive(ctx, "altsoba");

    [Suite("zeppelin-class-live-lorain", ClassLiveWhat)]
    internal static void ZeppelinClassLiveLorain(TestContext ctx) => ClassLive(ctx, "lorain");

    [Suite("zeppelin-class-live-paladin", ClassLiveWhat)]
    internal static void ZeppelinClassLivePaladin(TestContext ctx) => ClassLive(ctx, "paladin");

    [Suite("zeppelin-class-live-ridgerunner", ClassLiveWhat)]
    internal static void ZeppelinClassLiveRidgerunner(TestContext ctx) => ClassLive(ctx, "ridgerunner");

    [Suite("zeppelin-class-live-stratoliner", ClassLiveWhat)]
    internal static void ZeppelinClassLiveStratoliner(TestContext ctx) => ClassLive(ctx, "stratoliner");

    [Suite("zeppelin-class-live-cleveland", ClassLiveWhat)]
    internal static void ZeppelinClassLiveCleveland(TestContext ctx) => ClassLive(ctx, "cleveland");

    [Suite("zeppelin-class-live-hercules", ClassLiveWhat)]
    internal static void ZeppelinClassLiveHercules(TestContext ctx) => ClassLive(ctx, "hercules");

    [Suite("zeppelin-class-live-machiavellie", ClassLiveWhat)]
    internal static void ZeppelinClassLiveMachiavellie(TestContext ctx) => ClassLive(ctx, "machiavellie");

    [Suite("zeppelin-class-live-scimitar", ClassLiveWhat)]
    internal static void ZeppelinClassLiveScimitar(TestContext ctx) => ClassLive(ctx, "scimitar");

    [Suite("zeppelin-class-live-sentinel", ClassLiveWhat)]
    internal static void ZeppelinClassLiveSentinel(TestContext ctx) => ClassLive(ctx, "sentinel");

    [Suite("zeppelin-class-live-river", ClassLiveWhat)]
    internal static void ZeppelinClassLiveRiver(TestContext ctx) => ClassLive(ctx, "river");

    [Suite("zeppelin-class-live-zephir", ClassLiveWhat)]
    internal static void ZeppelinClassLiveZephir(TestContext ctx) => ClassLive(ctx, "zephir");

    [Suite("zeppelin-class-live-zodiac", ClassLiveWhat)]
    internal static void ZeppelinClassLiveZodiac(TestContext ctx) => ClassLive(ctx, "zodiac");

    [Suite("zeppelin-class-live-stonewall", ClassLiveWhat)]
    internal static void ZeppelinClassLiveStonewall(TestContext ctx) => ClassLive(ctx, "stonewall");

    [Suite("zeppelin-class-sounds",
        "--zeppelin=echo in C1's free flight at volume 0 plays the original's zeppelin sounds by their ids: each engine's propeller carries a running "
        + "snd_zepengine loop, and an engine shot dead fires zep_engine_boom's sounds at the engine twice (two air_mixed_exp_sg members and one "
        + "snd_metalbend each) while its loop goes silent with its propeller, its propeller and torn plates fly off and its wreck drops its nose after the second; a turret's death fires two air_mixed_exp_sg members at the turret; a gas bag's death fires one "
        + "of snd_gasbagexp1-4 at the bag and starts a snd_fire1 loop there that stops once its burn ends; and the hull it kills sinks under a looping "
        + "snd_zepfall1 that stops when the hull meets the ground")]
    internal static void ZeppelinClassSounds(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        var cls = ZeppelinCatalogue.Shipped.Classes["echo"];
        FlyFlag(ctx, "--zeppelin=echo", session =>
        {
            var host = session.WorldRuntime?.FindNodes("echo").FirstOrDefault();
            var sounds = session.WorldRuntime?.Sounds;
            var zeps = session.ZeppelinHulls;
            if (host == null || sounds == null || zeps == null || session.Rigs[0].Controller is not { } player)
            {
                ctx.Check(false, $"Echo is built ({host != null}) in a session with sounds ({sounds != null})");
                return;
            }

            // Every one-shot started while the session and its world's animations run for seconds, each once, with the node it
            // was fired at. The world's runtime advances in its own frame, which the harness pumps here.
            var seen = new HashSet<AudioStreamPlayer3D>();
            List<(string Name, Node3D? Host)> Heard(float seconds, System.Func<bool>? until = null)
            {
                var heard = new List<(string Name, Node3D? Host)>();
                void Take() => heard.AddRange(sounds.OneShotSounds().Where(s => seen.Add(s.Player)).Select(s => (s.Name, s.Host)));
                Take();
                Hold(session, host, () => OffBroadside(host), seconds, () =>
                {
                    session.WorldRuntime!.Advance(Utils.GameClock.FixedDt);
                    Take();
                    return until?.Invoke() == true;
                });
                return heard;
            }

            string Shots(IEnumerable<(string Name, Node3D? Host)> shots) => string.Join(", ", shots.Select(s => $"{s.Name} at {(s.Host != null ? BuiltNode.NameOf(s.Host) : "none")}"));

            // air_mixed_exp_sg is a sound group: a one-shot plays one of its snd_exp_hit members.
            static bool Explosion(string name) => name.StartsWith("snd_exp_hit", System.StringComparison.Ordinal);
            List<(string Name, Node3D? Host, float RangeMax, bool Playing, float VolumeDb)> Loops(string name) => sounds.EmitterSounds().Where(s => s.Name == name && s.Host != null && (s.Host == host || host.IsAncestorOf(s.Host))).ToList();
            _ = Heard(0.2f);

            var drones = Loops("snd_zepengine");
            ctx.Check(drones.Count == cls.Engines && drones.All(d => System.Text.RegularExpressions.Regex.IsMatch(BuiltNode.NameOf(d.Host!), @"^[lr]eng\d+_prop$") && d.Playing),
                $"each of Echo's {cls.Engines} engines plays snd_zepengine on its propeller: {string.Join(", ", drones.Select(d => $"{BuiltNode.NameOf(d.Host!)} {(d.Playing ? "playing" : "silent")}"))}");

            var discs = drones.Select(d =>
            {
                var blur = d.Host!.GetNode<MeshInstance3D>("blur");
                var blades = d.Host.GetChildren().OfType<MeshInstance3D>().First(m => m.Name != "blur");
                float reach = blades.Mesh.GetFaces().Max(v => ((blades.Transform * v) - blur.Position) is var off ? new Vector2(off.X, off.Y).Length() : 0f);
                return (Disc: ((QuadMesh)blur.Mesh).Size.X, Reach: reach);
            }).ToList();
            ctx.Check(discs.All(d => Mathf.Abs(d.Disc - (2f * d.Reach)) < 0.05f * d.Disc), $"each propeller's blur disc is as wide as its blades reach: {string.Join(", ", discs.Select(d => $"{d.Disc:0.0} m over blades {d.Reach:0.0} m from the hub"))}");

            var nacelle = (Node3D)host.FindChild("leng1", recursive: false, owned: false);
            var wreck = (Node3D)nacelle.FindChild("leng1_pod_wreck", recursive: false, owned: false);
            var loose = nacelle.GetChildren().OfType<Node3D>().Where(n => BuiltNode.NameOf(n).StartsWith("leng1_loose", System.StringComparison.Ordinal)).ToList();
            var stood = wreck.Transform;
            bool stowed = loose.Count >= 3 && loose.All(n => !n.Visible);
            session.WorldRuntime!.DamageAt(nacelle, 1e6f, player.PlayerIndex);
            var boom = Heard(1.5f);
            ctx.Check(stowed && loose.All(n => n.IsVisibleInTree() && !host.IsAncestorOf(n) && n.GlobalPosition.DistanceTo(nacelle.GlobalPosition) > 3f) && wreck.Transform.IsEqualApprox(stood),
                $"leng1's propeller and torn plates, {loose.Count} pieces hidden until then ({stowed}), have flown off it and its wreck stands");
            boom.AddRange(Heard(7f));
            ctx.Check((wreck.Basis * Vector3.Forward).Y < (stood.Basis * Vector3.Forward).Y - 0.1f, $"after its second explosion the wreck hangs nose down ({(wreck.Basis * Vector3.Forward).Y:0.00})");
            var atEngine = boom.Where(s => s.Host != null && nacelle.IsAncestorOf(s.Host)).ToList();
            ctx.Check(atEngine.Count(s => Explosion(s.Name)) == 4 && atEngine.Count(s => s.Name.StartsWith("snd_metalbend", System.StringComparison.Ordinal)) == 2 && atEngine.Count == 6,
                $"leng1 shot dead plays zep_engine_boom's two explosions and one metal bend twice at the engine: [{Shots(boom)}]");
            var dead = Loops("snd_zepengine").Where(d => nacelle.IsAncestorOf(d.Host!)).ToList();
            ctx.Check(dead.Count == 1 && !dead[0].Playing && Loops("snd_zepengine").Count(d => d.Playing) == cls.Engines - 1,
                $"its loop falls silent with its propeller ({string.Join(", ", dead.Select(d => d.Playing ? "playing" : "silent"))}) and {Loops("snd_zepengine").Count(d => d.Playing)} engine(s) drone on");

            // leng1 took the turret on it.
            var turret = Turrets(zeps).First(t => t.Site!.GetMeta(ZeppelinRuntime.EngineMeta, string.Empty).AsString() != "leng1");
            session.WorldRuntime.DamageAt(turret.Site!, 1e6f, player.PlayerIndex);
            var blast = Heard(0.6f);
            ctx.Check(blast.Count(s => Explosion(s.Name) && s.Host != null && turret.Site!.IsAncestorOf(s.Host)) == 2,
                $"{turret.Site!.GetMeta("part")} shot dead plays two explosions at the turret: [{Shots(blast)}]");

            var bag = (Node3D)host.FindChild("envelope0", recursive: false, owned: false);
            session.WorldRuntime.DamageAt(bag, 1e6f, player.PlayerIndex);
            var ignition = Heard(0.5f);
            ctx.Check(ignition.Count(s => s.Name.StartsWith("snd_gasbagexp", System.StringComparison.Ordinal) && s.Host != null && bag.IsAncestorOf(s.Host)) == 1,
                $"envelope0 shot dead plays one of snd_gasbagexp1-4 at the bag: [{Shots(ignition)}]");
            var fire = Loops("snd_fire1");
            var fall = Loops(ZeppelinRuntime.FallSound);
            ctx.Check(fire.Count == 1 && bag.IsAncestorOf(fire[0].Host!) && fire[0].Playing && sounds.AnyActive("snd_fire1"),
                $"its fire plays snd_fire1 at the bag: {string.Join(", ", fire.Select(f => $"{BuiltNode.NameOf(f.Host!)} {(f.Playing ? "playing" : "silent")}"))}");
            ctx.Check(zeps.IsDead("echo") && fall.Count == 1 && fall[0].Host == host && fall[0].Playing,
                $"the hull it kills ({zeps.IsDead("echo")}) falls under snd_zepfall1 on the hull: {string.Join(", ", fall.Select(f => $"{BuiltNode.NameOf(f.Host!)} {(f.Playing ? "playing" : "silent")}"))}");

            Heard(10f, () => !sounds.AnyActive("snd_fire1"));
            ctx.Check(!sounds.AnyActive("snd_fire1") && Loops("snd_fire1").All(f => !f.Playing),
                $"the fire's loop stops once its burn ends (switched on {sounds.AnyActive("snd_fire1")})");

            // The fall ends where the hull first meets C1's ground or sea.
            var sink = Heard(120f, () => !sounds.AnyActive(ZeppelinRuntime.FallSound));
            int struck = sink.Count(s => s.Host == host && s.Name is ZeppelinRuntime.CrashSound or ZeppelinRuntime.SplashSound);
            ctx.Check(!sounds.AnyActive(ZeppelinRuntime.FallSound) && Loops(ZeppelinRuntime.FallSound).All(f => !f.Playing) && struck == 1 && host.IsVisibleInTree(),
                $"the fall's loop stops as the hull strikes, heard {struck} time(s) (switched on {sounds.AnyActive(ZeppelinRuntime.FallSound)}; hull shown {host.IsVisibleInTree()}): [{Shots(sink)}]");
        }, audible: true);
    }

    [Suite("zeppelin-class-crash",
        "--zeppelin=echo in C1's free flight at volume 0, given a flat floor under it and killed through a gas bag, falls under snd_zepfall1. At the "
        + "frame it first meets the floor the shipped crash plays once at the hull and the fall's loop stops, and seconds more of settling "
        + "play it no second time. Over a floor that answers water the hull plays snd_exp_water_a in the crash's place")]
    internal static void ZeppelinClassCrash(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        Grounding(ctx, sea: false);
        Grounding(ctx, sea: true);
    }

    // Opens a free flight on C1/IA1 with one more flag, as a player starts it, and hands the built session to check.
    // It is muted, or with audible at volume 0, which builds the world's sounds.
    internal static void FlyFlag(TestContext ctx, string flag, System.Action<Launch.GameSession> check, bool audible = false)
    {
        Fly(ctx, Spec.SessionSpec.Parse(new[] { "--fly", "--chapter=C1", "--mission=IA1", audible ? "--volume=0" : "--mute", "--no-pads" }.Concat(flag.Split(' ')).ToArray()), $"{flag}: the free flight", check);
    }

    // Builds one session of its own from the spec, hands it over and closes it.
    internal static void Fly(TestContext ctx, Spec.SessionSpec spec, string what, System.Action<Launch.GameSession> check)
    {
        var ambient = NetCombatSuites.Ambient.Save();
        var end = NetCombatSuites.Ends.Open(ctx, spec, transport: null, isHost: true, seed: 1, roster: null);
        try
        {
            ctx.Check(end.Built, $"{what} builds");
            if (end.Built)
                check(end.Session);
        }
        finally
        {
            end.Close();
            ambient.Restore();
        }
    }

    private static void Grounding(TestContext ctx, bool sea)
    {
        var cls = ZeppelinCatalogue.Shipped.Classes["echo"];
        string played = sea ? ZeppelinRuntime.SplashSound : ZeppelinRuntime.CrashSound, other = sea ? ZeppelinRuntime.CrashSound : ZeppelinRuntime.SplashSound;
        FlyFlag(ctx, "--zeppelin=echo", session =>
        {
            var host = session.WorldRuntime?.FindNodes("echo").FirstOrDefault();
            var sounds = session.WorldRuntime?.Sounds;
            var zeps = session.ZeppelinHulls;
            if (host == null || sounds == null || zeps == null || session.Rigs[0].Controller is not { } player)
            {
                ctx.Check(false, $"Echo is built ({host != null}) in a session with sounds ({sounds != null})");
                return;
            }

            // A flat floor under the keel, so the hull grounds some seconds into its fall wherever free flight holds it.
            float floor = host.GlobalPosition.Y - 150f;
            zeps.GroundUnder = _ => floor;
            zeps.WaterUnder = _ => sea;
            var seen = new HashSet<AudioStreamPlayer3D>();
            var crashes = new List<Vector3>();
            int others = 0;
            void Pump(float seconds, System.Func<bool>? until) => Hold(session, host, () => OffBroadside(host), seconds, () =>
            {
                session.WorldRuntime!.Advance(Utils.GameClock.FixedDt);
                var fresh = sounds.OneShotSounds().Where(s => s.Host == host && seen.Add(s.Player)).ToList();
                crashes.AddRange(fresh.Where(s => s.Name == played).Select(s => s.Player.GlobalPosition));
                others += fresh.Count(s => s.Name == other);
                return until?.Invoke() == true;
            });

            session.WorldRuntime!.DamageAt((Node3D)host.FindChild("envelope0", recursive: false, owned: false), 1e6f, player.PlayerIndex);
            Pump(0.5f, null);
            ctx.Check(zeps.IsDead("echo") && sounds.AnyActive(ZeppelinRuntime.FallSound), $"the hull is killed ({zeps.IsDead("echo")}) and falls under snd_zepfall1 ({sounds.AnyActive(ZeppelinRuntime.FallSound)})");

            Pump(60f, () => crashes.Count > 0);
            bool falling = sounds.AnyActive(ZeppelinRuntime.FallSound);
            float off = crashes.Count > 0 ? crashes[0].DistanceTo(host.GlobalPosition) : float.NaN;
            ctx.Check(crashes.Count == 1 && off < 1f && !falling,
                $"the keel meeting the {(sea ? "sea" : "floor")} plays {played} once ({crashes.Count}) {off:0.0} m from the hull, and the fall's loop stops (switched on {falling})");

            Pump(3f, null);
            ctx.Check(crashes.Count == 1 && others == 0, $"the settling wreck plays no second {played} ({crashes.Count} in all) and no {other} ({others})");
        }, audible: true);
    }

    // The class's subsystems on its --zeppelin= hull, each driven by what its class file lists.
    private static void ClassLive(TestContext ctx, string name)
    {
        ctx.RequireData(ctx.ChapterGamez("C1"), $"C1's world");
        ctx.RequireData(ctx.MissionZrdr("C1", "IA1"), $"C1/IA1 zrdr");
        var cls = ZeppelinCatalogue.Shipped.Classes[name];
        FlyFlag(ctx, $"--zeppelin={name}", session =>
        {
            var zeps = session.ZeppelinHulls;
            var host = session.WorldRuntime?.FindNodes(name).FirstOrDefault();
            ctx.Check(zeps?.LiveCount == 1 && host != null,
                $"the one flown hull is {name} ({zeps?.LiveCount ?? 0} hull(s), built {host != null}){(host == null ? $": {Refusal(session, cls, null) ?? "its model fits its class"}" : string.Empty)}");
            if (zeps == null || host == null || session.Rigs[0].Controller == null)
                return;

            // A bay launches from the start, so the planes it sends while the earlier legs fly are downed before its own leg.
            var early = new List<FlightController>();
            if (session.Generators is { } launching)
                launching.AircraftLaunched += (_, plane) => early.Add(plane);
            MatchesBaseline(ctx, session, host, cls);
            AnimationsPlay(ctx, host);
            PoolsLive(ctx, session, zeps, host, cls);
            var built = ZeppelinRigger.Hooks(host);
            ctx.Check(built.Select(h => h.Kind).Order().SequenceEqual(cls.Hooks.Select(h => h.Kind).Order()),
                $"{name} builds the hooks [{string.Join(", ", built.Select(h => h.Kind))}], its class lists [{string.Join(", ", cls.Hooks.Select(h => h.Kind))}]");
            if (built.Count > 0)
                HooksSwing(ctx, session, host, built.Where(h => h.Crane!.Visible).Select(h => h.Kind).ToArray());
            if (cls.BatteriesPerFlank > 0)
                BatteryVolleys(ctx, session, host, cls);
            var turrets = Turrets(zeps);
            foreach (string kind in new[] { "gun", "flak" })
            {
                if (turrets.FirstOrDefault(t => Mount(cls, t).Kind == kind) is { } first)
                    TurretFires(ctx, session, host, first, first.Site!.HasMeta(TurretController.WeaponMeta) ? Mount(cls, first).Weapon : first.Def.WeaponName);
            }

            if (turrets.FirstOrDefault(t => t.Alive && Mount(cls, t).Place is "side" or "boom") is { } flank)
            {
                TurretFires(ctx, session, host, flank, Mount(cls, flank).Weapon);
                HoldsAt(ctx, session, host, flank, "across the hull", Across(flank));
            }

            EngineTakesTurret(ctx, session, zeps, host, cls, turrets);

            if (cls.Hangars > 0 && session.Generators is { } generators && generators.ReserveOf(name) is { } reserve)
            {
                foreach (var plane in early.ToList())
                    plane.TakeRemoteDeath(null);
                BayLaunches(ctx, session, host, generators, reserve, keep: 1);
            }
            else
                ctx.Check(cls.Hangars == 0, $"{name}'s {cls.Hangars} hangar bay(s) have a generator and a reserve");

            string drop = cls.Turrets.Count > 0 ? $"{(cls.Turrets[0].Kind == "flak" ? "flak_" : string.Empty)}turret0" : cls.Hooks.Count > 0 ? $"crane_{cls.Hooks[0].Kind}" : "leng1";
            string? why = Refusal(session, cls, drop);
            ctx.Check(why != null && why.Contains(cls.Turrets.Count > 0 ? "turret" : cls.Hooks.Count > 0 ? "hook" : "engine", System.StringComparison.Ordinal),
                $"{name}'s model with {drop} dropped is refused: {why ?? "it rigs"}");
        });
    }

    // The rigged hull as the baseline file records it from the models baked before turrets and nacelles became placed parts.
    // It lists each pool's part, hit points, solid shapes and child nodes, and the hull's part nodes. The line is logged on every run, so
    // a baseline is recorded by running the class suites; a class the file lacks is not compared.
    private static void MatchesBaseline(TestContext ctx, Launch.GameSession session, Node3D host, ZeppelinClass cls)
    {
        var parts = new System.Text.RegularExpressions.Regex(@"^(aagun\d*|(flak_)?(turret|gun|firepoint)\d+(_at|_wreck)?|[lr]eng\d+|envelope\d+|crane_\w+|hangar\d+|[lr]battery\d+|[lr]broad\d+)$");
        var pools = session.WorldRuntime!.Destructibles.All.Where(d => host.IsAncestorOf(d.Anchor))
            .Select(d => $"{(d.Anchor.HasMeta("part") ? d.Anchor.GetMeta("part").AsString() : d.Anchor.Name.ToString())} {d.MaxHealth} {d.Anchor.FindChildren("*", nameof(CollisionShape3D), true, false).Count} "
                + string.Join(",", d.Anchor.GetChildren().Select(c => c.Name.ToString()).Order(System.StringComparer.Ordinal)));
        var nodes = host.GetChildren().Select(c => c.Name.ToString()).Where(n => parts.IsMatch(n)).Select(n => "node " + n);
        var seen = pools.Concat(nodes).Order(System.StringComparer.Ordinal).ToList();
        Log.Info("test", $"zeppelin baseline {cls.Name} {System.Text.Json.JsonSerializer.Serialize(seen)}");
        if (!FileAccess.FileExists(BaselineFile))
            return;
        using var file = System.Text.Json.JsonDocument.Parse(FileAccess.GetFileAsString(BaselineFile));
        if (!file.RootElement.TryGetProperty(cls.Name, out var kept))
            return;
        var want = kept.EnumerateArray().Select(e => e.GetString()!).ToList();
        ctx.Check(want.SequenceEqual(seen), $"{cls.Name}'s rigged parts match the baseline: missing [{string.Join("; ", want.Except(seen))}], new [{string.Join("; ", seen.Except(want))}]");
    }

    // A plane flies through Echo's ring at 160 m/s, sweep by sweep, from 24 phases over one sweep. The player's hulls meet
    // the ring moving toward them by the fleet's longest wire travel a sweep. They strike the drawn cable in every phase,
    // and 0.3 m clear over the post's top in none. The AI's contact test strikes a cable in every phase too, whether the
    // hull stands still, comes on, moves across the plane's path or turns. Clear of the ring it strikes no more than its own ray.
    private static void MovingWireStrikes(TestContext ctx, FlightController player, Node3D hull, Node3D wires, float top, System.Action sync)
    {
        const int Phases = 24, Lead = 8;
        const float PlaneStep = 160f / 30f, Clear = 0.3f;
        var home = hull.GlobalTransform;
        var local = home.AffineInverse();
        var drawn = wires.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).Append(wires).OfType<MeshInstance3D>()
            .SelectMany(m => m.Mesh.GetFaces().Select(v => local * m.GlobalTransform * v)).ToArray();

        // Where a ray in the hull's frame first meets the drawn wire, or null.
        Vector3? Drawn(Vector3 from, Vector3 dir)
        {
            Vector3? best = null;
            for (int i = 0; i + 2 < drawn.Length; i += 3)
            {
                var hit = Geometry3D.RayIntersectsTriangle(from, dir, drawn[i], drawn[i + 1], drawn[i + 2]);
                if (hit.VariantType == Variant.Type.Vector3 && (best == null || from.DistanceTo(hit.AsVector3()) < from.DistanceTo(best.Value)))
                    best = hit.AsVector3();
            }
            return best;
        }

        var moving = new MovingHull(hull, ZeppelinRigger.HullBox(hull));
        var mark = hull.GetNode<StaticBody3D>("hull_motion");
        void Stand(Transform3D pose)
        {
            hull.GlobalTransform = pose;
            sync();
            PhysicsServer3D.BodySetState(mark.GetRid(), PhysicsServer3D.BodyState.Transform, mark.GlobalTransform);
            moving.Note();
        }

        // World AI's contact conditions: its def's single origin probe, and hulls it does not sweep.
        var query = new RayCount(new GodotWorldQuery(player));
        var ai = new ContactConditions { Stats = new PlaneStats { CollisionProbes = new() { Vector3.Zero } }, Parts = player.Collider?.Parts };
        var plain = new AircraftContactSweep(() => query);
        var swept = new AircraftContactSweep(() => query, () => new[] { moving });

        // How many phases strike the wire first, flying straight along `heading` past `at` on the hull. The hull stands at
        // `motion` of the sweeps flown, in its own frame at home. The plane is over `at` at the phase's share of a sweep.
        int Strikes(Vector3 at, Vector3 heading, System.Func<float, Transform3D> motion, System.Func<Vector3, Vector3, bool?> strike)
        {
            var step = home.Basis.Orthonormalized() * heading * PlaneStep;
            int struck = 0;
            for (int phase = 0; phase < Phases; phase++)
            {
                float over = Lead + ((float)phase / Phases);
                var start = (home * motion(over) * at) - (step * over);
                Stand(home * motion(-0.5f));
                Stand(home * motion(0f));
                for (int i = 0; i < 2 * Lead; i++)
                {
                    Stand(home * motion(i + 0.5f));
                    Stand(home * motion(i + 1f));
                    if (strike(start + (step * i), start + (step * (i + 1))) is { } wire)
                    {
                        struck += wire ? 1 : 0;
                        break;
                    }
                }
            }
            Stand(home);
            return struck;
        }

        // What a sweep struck first: true a wire, false anything else, null nothing.
        bool? Hulls(Vector3 from, Vector3 to) =>
            query.Sweep(player.Collider!.Parts, new Transform3D(home.Basis.Orthonormalized(), from), to - from, CollisionLayers.World, null, out var hit) ? wires.IsAncestorOf(hit.Collider!) : null;
        System.Func<Vector3, Vector3, bool?> By(AircraftContactSweep sweep) => (from, to) =>
            sweep.Detect(from, to, home.Basis.Orthonormalized(), in ai, 2, out _, out var body) ? wires.IsAncestorOf(body!) : null;

        // The outer cable 3 m off the spine, met from above, and the starboard cable at mid-height, met from outboard.
        var spine = Drawn(new Vector3(3f, top + 5f, 0f), Vector3.Down);
        var flank = Drawn(new Vector3(200f, 0f, 0f), Vector3.Left);
        if (spine is not { } s || flank is not { } f)
        {
            ctx.Check(false, $"echo's drawn ring has a cable 3 m off the spine ({spine != null}) and one on the starboard flank ({flank != null})");
            return;
        }

        float lowest = player.Collider?.Parts.SelectMany(p => p.Hull.Points.Select(v => (p.Local * v).Y)).Min() ?? 0f;
        float edge = drawn.Max(v => v.Z);
        var onSpine = s + (Vector3.Down * 0.03f);
        var onFlank = f + (Vector3.Left * 0.03f);
        var overSpine = s + (Vector3.Up * Clear);
        var besideFlank = new Vector3(onFlank.X, onFlank.Y, edge + Clear);

        // The fastest yaw and pitch of any class (rules.json), a sweep, the bow rising into the plane's path.
        var rules = ZeppelinCatalogue.Shipped.Rules;
        float yaw = Mathf.DegToRad(rules.SizeClasses.Values.Max(c => c.MaxRateYawDeg)) / 30f;
        float pitch = Mathf.DegToRad(rules.LiftBandPitchRate.Values.Max()) / 30f * (onSpine.Z < 0f ? 1f : -1f);
        Transform3D Still(float t) => Transform3D.Identity;
        Transform3D HeadOn(float t) => new(Basis.Identity, Vector3.Forward * WireTravelM * t);
        Transform3D Across(float t) => new(Basis.Identity, Vector3.Up * WireTravelM * t);
        Transform3D Turning(float t) => new(new Basis(Vector3.Up, yaw * t) * new Basis(Vector3.Right, pitch * t), Vector3.Zero);

        int hullsIn = Strikes(onSpine, Vector3.Back, HeadOn, Hulls), hullsAcross = Strikes(onSpine, Vector3.Back, Across, Hulls), hullsTurning = Strikes(onSpine, Vector3.Back, Turning, Hulls);
        int hullsOut = Strikes(new Vector3(onSpine.X, top - lowest + Clear, 0f), Vector3.Back, HeadOn, Hulls);
        ctx.Check(hullsIn == Phases && hullsAcross == Phases && hullsTurning == Phases && hullsOut == 0,
            $"echo's ring struck by the player's hulls in {hullsIn} of {Phases} phases moving head-on at the fleet's top wire speed, {hullsAcross} moving across and {hullsTurning} turning, and in {hullsOut} clear over the post");

        foreach (var (name, at, clear, heading, motion) in new (string, Vector3, Vector3, Vector3, System.Func<float, Transform3D>)[]
        {
            ("standing still, at the spine", onSpine, overSpine, Vector3.Back, Still),
            ("standing still, at the flank", onFlank, besideFlank, Vector3.Left, Still),
            ("moving head-on, at the spine", onSpine, overSpine, Vector3.Back, HeadOn),
            ("moving across, at the spine", onSpine, overSpine, Vector3.Back, Across),
            ("turning, at the spine", onSpine, overSpine, Vector3.Back, Turning),
        })
        {
            int own = Strikes(at, heading, motion, By(plain));
            int plainRays = query.Rays;
            int relative = Strikes(at, heading, motion, By(swept));
            int relativeRays = query.Rays - plainRays;
            query.Rays = 0;
            int outside = Strikes(clear, heading, motion, By(swept)), ownOutside = Strikes(clear, heading, motion, By(plain));
            query.Rays = 0;
            bool still = motion(1f) == Transform3D.Identity;

            // The plane's own motion alone misses a moving cable in some phase, or the row would prove nothing. Its ray meets
            // the wire where it stands at the sweep's end, so one moving across is struck a little early either way.
            ctx.Check(relative == Phases && outside == ownOutside && (still ? own == Phases && outside == 0 && relativeRays == plainRays : own < Phases),
                $"echo's ring {name}, struck by the AI's probe in {relative} of {Phases} phases ({own} by its own motion alone) and in {outside} ({ownOutside}) {Clear} m clear of it, {relativeRays} ray(s) against {plainRays}");
        }

        // A hull put down somewhere else is not swept over the jump, and is swept again as it flies on from there.
        Stand(home.Translated(Vector3.Forward * 20f));
        bool jumped = moving.Carry(home * onSpine, home * onSpine, 1, out _);
        Stand(home.Translated(Vector3.Forward * 20.5f));
        bool flown = moving.Carry(home * onSpine, home * onSpine, 1, out _), overJump = moving.Carry(home * onSpine, home * onSpine, 2, out _);
        bool far = moving.Carry(home * new Vector3(3000f, 0f, 0f), home * new Vector3(3000f, 0f, 0f), 1, out _);
        ctx.Check(!jumped && flown && !overJump && !far,
            $"a hull that jumped 20 m is swept over the jump {jumped} and {overJump}, over the half metre it flew next {flown}, and for a plane 3 km off {far}");
        Stand(home);
    }

    // The session's own hull, flown and handed to the server step by step. Every body on it is on the hulls' layer. The
    // player's plane and an AI plane read the runtime's list, whose hull is known to have moved.
    private static void HullsAreFollowed(TestContext ctx, Launch.GameSession session)
    {
        var hosts = new List<Node3D>();
        session.ZeppelinHulls?.CollectHosts(hosts);
        var planes = session.FindChildren("*", nameof(Node3D), recursive: true, owned: false).OfType<FlightController>().ToList();
        int cranes = hosts.Sum(h => ZeppelinRigger.Hooks(h).Count(hook => hook.Crane!.Visible));
        if (session.ZeppelinHulls?.Hulls is not { } hulls || hosts.Count != 1 || hulls.Count != 1 + cranes)
        {
            ctx.Check(false, $"the flown echo and its {cranes} crane(s) are followed ({session.ZeppelinHulls?.Hulls.Count} moving hull(s) of {hosts.Count} host(s))");
            return;
        }

        var bodies = hosts[0].FindChildren("*", nameof(StaticBody3D), recursive: true, owned: false).OfType<StaticBody3D>().ToList();
        for (int i = 0; i < 4; i++)
        {
            foreach (var body in bodies)
                PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
            session._PhysicsProcess(GameClock.FixedDt);
        }

        var at = hosts[0].GlobalPosition;
        bool followed = hulls[0].Carry(at, at, 2, out var then);
        int off = bodies.Count(body => body.CollisionLayer != 0 && (body.CollisionLayer & CollisionLayers.MovingHull) == 0);
        ctx.Check(followed && planes.Count > 1 && planes.All(p => p.MovingHulls?.Invoke() == hulls) && off == 0,
            $"the flown echo and its {cranes} crane(s) are followed ({followed}, {then.DistanceTo(at):0.00} m in two steps) for {planes.Count(p => p.MovingHulls?.Invoke() == hulls)} of {planes.Count} plane(s), {off} of its {bodies.Count} bodies off the hulls' layer");
    }

    // The cell of HullSlackM a point lies in.
    private static Vector3I Cell(Vector3 at) => (Vector3I)(at / HullSlackM).Floor();

    // How far a point lies from a triangle list: to its nearest corner, or to its faces where no corner is within HullSlackM.
    // The corners come by cell.
    private static float OffSurface(Vector3 at, Vector3[] faces, ILookup<Vector3I, Vector3> near)
    {
        float off = float.MaxValue;
        for (int i = 0; i < 27; i++)
        {
            foreach (var corner in near[Cell(at) + new Vector3I((i % 3) - 1, ((i / 3) % 3) - 1, (i / 9) - 1)])
                off = Mathf.Min(off, corner.DistanceTo(at));
        }
        if (off < HullSlackM)
            return off;
        for (int i = 0; i + 2 < faces.Length; i += 3)
        {
            var (a, b, c) = (faces[i], faces[i + 1], faces[i + 2]);
            var normal = (b - a).Cross(c - a);
            if (normal.LengthSquared() < 1e-6f)
                continue;
            var share = Geometry3D.GetTriangleBarycentricCoords(at, a, b, c);
            off = Mathf.Min(off, share.X >= 0f && share.Y >= 0f && share.Z >= 0f ? Mathf.Abs(normal.Normalized().Dot(at - a))
                : new[] { (a, b), (b, c), (c, a) }.Min(e => Geometry3D.GetClosestPointToSegment(at, e.Item1, e.Item2).DistanceTo(at)));
        }
        return off;
    }

    // A dead engine takes the turret in its nacelle's deck, and no other. One on an outrigger beside it, on the flank or on a boom stays.
    private static void EngineTakesTurret(TestContext ctx, Launch.GameSession session, ZeppelinRuntime zeps, Node3D host, ZeppelinClass cls, List<TurretController> turrets)
    {
        if (!cls.Turrets.Any(t => t.Place is "engine" or "outrigger" or "side" or "boom"))
            return;

        var seated = turrets.Last(t => t.Alive && Mount(cls, t).Place is ("engine" or "outrigger" or "side" or "boom"));

        var parts = new List<HullPart>();
        zeps.CollectHullParts(0, parts);
        var engine = parts.Where(p => p.Kind == HullPartKind.Engine).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().MinBy(e => e.Centre.DistanceTo(seated.Site!.GlobalPosition))!;
        var alive = turrets.Where(t => t.Alive).ToList();
        session.WorldRuntime!.DamageAt(engine.DamageNode, engine.MaxHealth + 1f, 0);
        Hold(session, host, () => host.GlobalPosition + new Vector3(0f, 0f, 3000f), 1f);
        var fell = alive.Where(t => !t.Alive).ToList();
        ctx.Check(fell.SequenceEqual(Mount(cls, seated).Place == "engine" ? new[] { seated } : System.Array.Empty<TurretController>()),
            $"{cls.Name}'s {engine.Anchor.Name} dead takes [{string.Join(", ", fell.Select(t => t.Site!.GetMeta("part")))}] with it, the turret by it {seated.Site!.GetMeta("part")} on its {Mount(cls, seated).Place}");
    }

    // Why the rigger refuses cls's model built as the flag builds it, with the top-level node drop removed first. Null
    // where it rigs, and the rigged copy is freed.
    private static string? Refusal(Launch.GameSession session, ZeppelinClass cls, string? drop)
    {
        string? why = null;
        var scratch = new Node3D();
        var built = Session.Career.CargoHull.Build(cls, scratch, session.WorldRuntime!, Session.Career.Factions.Shipped.Of(FlagOwner), fit: hull =>
        {
            if (drop != null && hull.FindChild(drop, recursive: false, owned: false) is { } part)
            {
                hull.RemoveChild(part);
                part.Free();
            }

            why = ZeppelinRigger.Mismatch(cls, hull.GetChildren().Select(n => n.Name.ToString()));
        });
        scratch.Free();
        return built == null ? why ?? "the hull is not built" : null;
    }

    // Every animation of the hull reaches its far end and comes back, each in its own length of sim time. One that stands
    // at its end, as a stowed crane does, runs backward first, so the hull is left as it stood.
    private static void AnimationsPlay(TestContext ctx, Node3D host)
    {
        var anims = ModelAnimations.Of(host);
        var names = anims?.Names.Order(System.StringComparer.Ordinal).ToList() ?? new List<string>();
        foreach (string name in names)
        {
            bool atEnd = anims!.Off(name) < anims.Off(name, backward: true);
            float length = anims.LengthOf(name) ?? 0f;
            anims.Play(name, backward: atEnd);
            Steps(anims, length + 0.1f);
            bool there = anims.Finished(name);
            float far = anims.Off(name, backward: atEnd);
            anims.Play(name, backward: !atEnd);
            Steps(anims, length + 0.1f);
            float back = anims.Off(name, backward: !atEnd);
            ctx.Check(there && far < 0.01f && anims.Finished(name) && back < 0.01f,
                $"{host.Name}'s {name} runs {length:0.#} s to its {(atEnd ? "start" : "end")} pose ({far:0.000} off) and back ({back:0.000} off)");
        }

        ctx.Check(names.Count == (GeneratedModels.AnimationLibraryOf(host.Name)?.GetAnimationList().Count ?? 0),
            $"{host.Name} plays {names.Count} animation(s), its model's library holds {GeneratedModels.AnimationLibraryOf(host.Name)?.GetAnimationList().Count ?? 0}");
    }

    // Each pool the class lists stands live at the class's hit points on the hull's team: gas bags, engines, turrets, battery
    // guns and hangar bays. Each turret fires its mount's weapon, or the chapter's gun on a hull rigged with it.
    private static void PoolsLive(TestContext ctx, Launch.GameSession session, ZeppelinRuntime zeps, Node3D host, ZeppelinClass cls)
    {
        var parts = new List<HullPart>();
        zeps.CollectHullParts(0, parts);
        int enemy = Session.InstantAction.InstantActionRuntime.EnemyTeam;
        var pools = session.WorldRuntime!.Destructibles.All.Where(d => host.IsAncestorOf(d.Anchor)).ToList();
        void Pools(string kind, IReadOnlyList<DestructibleRegistry.Instance> found, int count, float hp, bool teamed = true) =>
            ctx.Check(found.Count == count && found.All(p => p.MaxHealth == hp && p.Health == hp && (!teamed || p.Team == enemy)),
                $"{cls.Name}: {found.Count} {kind} pool(s) of {count}, hit points {string.Join(",", found.Select(p => p.MaxHealth).Distinct())} (the class's {hp}), teams {string.Join(",", found.Select(p => p.Team?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none").Distinct())}{(teamed ? $" (the hull's {enemy})" : string.Empty)}");
        IReadOnlyList<DestructibleRegistry.Instance> Of(HullPartKind kind) => parts.Where(p => p.Kind == kind).Select(p => p.Source).OfType<DestructibleRegistry.Instance>().ToList();
        Pools("gas bag", Of(HullPartKind.Gasbag), cls.GasBags, cls.BagHp);
        Pools("engine", Of(HullPartKind.Engine), cls.Engines, cls.EngineHp);

        // No hull has a corner far out in the air a plane flies through. A gas bag's lies inside the canvas, and a wire's is left out.
        Vector3[] Corners(Node part, bool seen) => part.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
            .Where(m => m.Mesh != null && (!seen || (m.IsVisibleInTree() && m.VisibilityRangeBegin == 0f))).SelectMany(m => m.Mesh.GetFaces().Select(v => host.GlobalTransform.AffineInverse() * m.GlobalTransform * v)).ToArray();
        var drawn = Corners(host, seen: true);
        var near = drawn.Distinct().ToLookup(Cell);
        bool Fixed(string name) => name.StartsWith("pm_collision_", System.StringComparison.Ordinal) && !name.Contains("col_wire", System.StringComparison.Ordinal)
            && !Enumerable.Range(0, cls.GasBags).Any(i => name == $"pm_collision_collision{i}");
        var strays = host.FindChildren("pm_collision_*", nameof(Node3D), true, false).OfType<Node3D>().Where(n => Fixed(n.Name) && n.GetParent<Node3D>().IsVisibleInTree())
            .Select(n => (n.Name, M: Corners(n, seen: false).Distinct().Select(v => OffSurface(v, drawn, near)).DefaultIfEmpty().Max())).OrderByDescending(s => s.M).ToList();
        ctx.Check(drawn.Length > 0 && strays.Count > cls.Engines && strays[0].M < HullSlackM, $"{cls.Name}'s {strays.Count} hull(s) keep within {HullSlackM} m of what is drawn, the farthest corners off it in metres: {string.Join(", ", strays.Take(5).Select(s => $"{s.Name} {s.M:0.0}"))}");

        // An engine is solid as drawn: its own shape, which takes in its struts, reaches further in than its nacelle's box.
        float Beam(Node engine, string hull) => engine.FindChild(hull, recursive: true, owned: false) is { } solid && solid.FindChildren("*", nameof(CollisionShape3D), true, false).Count > 0
            ? solid.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Max(m => m.Mesh.GetAabb().Size.X) : 0f;
        var struts = Of(HullPartKind.Engine).Select(p => (p.Anchor.Name, Own: Beam(p.Anchor, $"pm_collision_{p.Anchor.Name}"), Box: Beam(p.Anchor, $"pm_collision_col_{p.Anchor.Name}"))).ToList();
        ctx.Check(struts.All(s => s.Box > 0f && s.Own > s.Box + 3f), $"{cls.Name}'s engines are solid with their struts, metres across against the nacelle's: {string.Join(", ", struts.Select(s => $"{s.Name} {s.Own:0.0}/{s.Box:0.0}"))}");
        Pools("battery gun", Of(HullPartKind.Cannon), 2 * cls.BatteriesPerFlank * cls.BatteryGuns, ZeppelinRigger.CannonHp);

        // A bay's pool is no zone of the hull's record, so the record's team never reaches it; its planes fly for the hull.
        Pools("hangar bay", pools.Where(p => System.Text.RegularExpressions.Regex.IsMatch(p.Anchor.Name, @"^hangar\d+$")).ToList(), cls.Hangars, cls.EngineHp, teamed: false);
        var turrets = Turrets(zeps);
        Pools("turret", turrets.Select(t => pools.FirstOrDefault(p => p.Anchor == t.Site)).OfType<DestructibleRegistry.Instance>().ToList(), cls.Turrets.Count, cls.TurretHp, teamed: false);
        ctx.Check(turrets.Count == cls.Turrets.Count && turrets.All(t => t.Alive && t.Activated && t.Team == enemy
                && (!t.Site!.HasMeta(TurretController.WeaponMeta) || (t.Weapon.Id == Mount(cls, t).Weapon && t.Site.GetMeta(TurretController.BarrelsMeta).AsInt32() == Mount(cls, t).Barrels))),
            $"{cls.Name}'s {turrets.Count} turret(s) of {cls.Turrets.Count} stand awake on the hull's team {enemy}, each with its mount's weapon: {string.Join(", ", turrets.Select(t => $"{t.Site?.GetMeta("part")} {t.Weapon.Id} team {t.Team}"))}");

        // A part drawn off its mount swings through the air as the turret turns.
        var off = turrets.SelectMany(t => t.Site!.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null)
            .Select(m => (Part: $"{t.Site.GetMeta("part")}/{m.GetParent().Name}", M: (m.GlobalTransform * m.Mesh.GetAabb().GetCenter()).DistanceTo(t.Site.GlobalPosition)))).Where(p => p.M > 6f).ToList();
        ctx.Check(off.Count == 0, $"{cls.Name}'s turrets draw their balls and guns on their own mounts; off them: [{string.Join(", ", off.Select(p => $"{p.Part} {p.M:0} m"))}]");
    }

    private static List<TurretController> Turrets(ZeppelinRuntime zeps)
    {
        var parts = new List<HullPart>();
        zeps.CollectHullParts(0, parts);
        return parts.Where(p => p.Kind == HullPartKind.Turret).Select(p => p.Source).OfType<TurretController>().ToList();
    }

    // The class file's mount a rigged turret stands for: turret<i> is its i-th gun turret, flak_turret<i> its i-th flak turret.
    private static ZeppelinTurret Mount(ZeppelinClass cls, TurretController turret)
    {
        string part = turret.Site!.GetMeta("part").AsString();
        bool flak = part.StartsWith("flak_", System.StringComparison.Ordinal);
        return cls.Turrets.Where(t => t.Kind == (flak ? "flak" : "gun")).ElementAt(int.Parse(part[(flak ? "flak_turret" : "turret").Length..], System.Globalization.CultureInfo.InvariantCulture));
    }

    private static void LabCrane(TestContext ctx, Launch.GameSession session, string fitting)
    {
        var world = session.WorldRuntime;
        var hull = world?.FindNodes(Session.Career.CargoHull.Node).FirstOrDefault();
        if (session.FindChild("zeppelin_lab", recursive: true, owned: false) is not UI.Labs.ZeppelinLab lab || hull == null || session.Rigs[0].Controller is not { } plane)
        {
            ctx.Check(false, $"{fitting}: the lab stands over the cargo hull");
            return;
        }

        ctx.Check(lab.Hooks.Count == 1 && lab.Hooks[0].Kind == fitting && !lab.Decked && !lab.Animations.Any(a => a.StartsWith("crane_", System.StringComparison.Ordinal)),
            $"{fitting}: the hull's one hook is its {fitting} crane ([{string.Join(", ", lab.Hooks.Select(h => h.Kind))}], decked {lab.Decked}), no crane among its animations [{string.Join(", ", lab.Animations)}]");
        if (lab.Hooks.Count != 1)
            return;
        var hook = lab.Hooks[0];
        var hooks = ZeppelinHooks.Of(hull, world!)!;
        var animations = ModelAnimations.Of(hull)!;
        var stowed = hook.Point.GlobalPosition;
        lab.PutOnApproach(hook);
        lab.Step();
        Steps(animations, hooks.LengthOf(hook) + 0.1f);
        float swung = stowed.DistanceTo(hook.Point.GlobalPosition);
        var dock = hooks.Frame(hook);
        plane.Activate(dock.Origin + (dock.Basis.Z * 10f), dock.Origin, -dock.Basis.Z * 45f);
        for (int i = 0; i < 120; i++)
            lab.Step();
        ctx.Check(swung > 1f && lab.HookedOn == hook && plane.Held, $"{fitting}: the crane swings its hook {swung:0.0} m out and takes the plane ({lab.HookedOn?.Kind ?? "none"})");

        float depth = Session.Career.CargoHull.LetGoDepth(hull, hook, plane);
        lab.Release();
        lab.Step();
        float under = hook.Point.GlobalPosition.Y - plane.WorldPosition.Y;
        for (int i = 0; plane.Held && i < 120; i++)
            lab.Step();
        ctx.Check(!plane.Held && lab.HookedOn == null && under >= depth && (fitting != "stern" || depth > 3f),
            $"{fitting}: released {under:0.0} m under the hook, the raid's let-go {depth:0.0} m, it falls clear and flies");
        lab.Step();
        Steps(animations, hooks.LengthOf(hook) + 0.1f);
        ctx.Check(stowed.DistanceTo(hook.Point.GlobalPosition) < 0.05f, $"{fitting}: the plane gone, the crane stows its hook back {stowed.DistanceTo(hook.Point.GlobalPosition):0.00} m off where it stood");
    }

    private static void LabDeckAndCrash(TestContext ctx, Launch.GameSession session)
    {
        var world = session.WorldRuntime;
        var hull = world?.FindNodes(Session.Career.CargoHull.Node).FirstOrDefault();
        var deck = hull == null ? null : Session.Career.CargoHull.DeckPointOf(hull, world!);
        var zeps = session.ZeppelinHulls;
        var sounds = world?.Sounds;
        if (session.FindChild("zeppelin_lab", recursive: true, owned: false) is not UI.Labs.ZeppelinLab lab || hull == null || deck == null || zeps == null || sounds == null
            || session.Rigs[0].Controller is not { } plane)
        {
            ctx.Check(false, $"the lab stands over a decked cargo hull ({deck != null}) in a session with sounds ({sounds != null})");
            return;
        }

        ctx.Check(lab.Decked && lab.Hooks.Count == 0, $"the decked hull is boarded on its deck alone, no crane offered ([{string.Join(", ", lab.Hooks.Select(h => h.Kind))}])");
        lab.PutOnDeck();
        lab.Step();
        bool farOut = !lab.OnDeck && plane.InPlay;
        var touch = Session.Career.Boarding.Touchdown(deck.GlobalTransform);
        var from = touch * new Vector3(0f, 6f, 40f);
        plane.Activate(from, touch.Origin, (touch.Origin - from).Normalized() * 45f);
        lab.Step();
        bool taken = lab.OnDeck && plane.Held;
        for (float t = 0f; t < Session.Career.Boarding.TouchdownSeconds + 0.2f; t += Utils.GameClock.FixedDt)
            lab.Step();
        float off = plane.WorldPosition.DistanceTo(Session.Career.Boarding.Touchdown(deck.GlobalTransform).Origin);
        ctx.Check(farOut && taken && off < 0.1f, $"put astern the deck does not take the plane ({farOut}); on its approach it does ({taken}) and sets it down {off:0.00} m from the touchdown");

        lab.Release();
        for (int i = 0; i < 10; i++)
            lab.Step();
        float over = plane.WorldPosition.Y - touch.Origin.Y;
        ctx.Check(!plane.Held && !lab.OnDeck && Mathf.Abs(over - Session.Career.Boarding.DeckLiftM) < 1f, $"released, it flies on {over:0.0} m over the deck and is not taken back");

        // The stage's ground under the hull, which the sinking hull meets.
        float? ground = zeps.GroundUnder?.Invoke(hull.GlobalPosition);
        var seen = new HashSet<AudioStreamPlayer3D>();
        var crashes = new List<Vector3>();
        foreach (var bag in lab.Parts.Where(p => p.DamageNode.FindChild("body", recursive: false, owned: false) != null).ToList())
            lab.Destroy(bag);
        void Pump(float seconds, bool untilCrash) => Hold(session, hull, () => OffBroadside(hull), seconds, () =>
        {
            world!.Advance(Utils.GameClock.FixedDt);
            crashes.AddRange(sounds.OneShotSounds().Where(s => s.Host == hull && seen.Add(s.Player) && s.Name == ZeppelinRuntime.CrashSound).Select(s => s.Player.GlobalPosition));
            return untilCrash && crashes.Count > 0;
        });
        Pump(120f, true);
        Pump(3f, false);
        ctx.Check(ground is { } y && Mathf.Abs(y) < 1f && zeps.IsDead(Session.Career.CargoHull.Node) && crashes.Count == 1 && hull.IsVisibleInTree(),
            $"destroyed ({zeps.IsDead(Session.Career.CargoHull.Node)}), the hull sinks onto the stage's ground at {ground?.ToString("0.0") ?? "none"} m, plays {ZeppelinRuntime.CrashSound} {crashes.Count} time(s) and lies there shown ({hull.IsVisibleInTree()}, node at {hull.GlobalPosition.Y:0} m)");
    }

    // Holds the player at `at`, looking at the hull, and steps the session and the hull's animations, for up to seconds.
    private static void Hold(Launch.GameSession session, Node3D host, System.Func<Vector3> at, float seconds, System.Func<bool>? until = null)
    {
        var anims = ModelAnimations.Of(host);
        float dt = Utils.GameClock.FixedDt;
        for (int i = 0; i < (int)(seconds / dt) && until?.Invoke() != true; i++)
        {
            if (i % 30 == 0)
                session.Rigs[0].Controller!.PlaceHeld(at(), host.GlobalPosition);
            session._PhysicsProcess(dt);
            anims?.Step(dt);
        }
    }

    // 220 m out along where the turret's barrels point at rest, a little above them, which every mount's arc takes in.
    private static Vector3 InArc(TurretController turret) => turret.Site!.GlobalTransform * (new Vector3(0f, 0.18f, -1f).Normalized() * 220f);

    // Well off the hull's flank, past its guns' and its broadside's reach.
    private static Vector3 OffBroadside(Node3D host) => host.GlobalPosition + new Vector3(3000f, 1500f, 0f);

    // The turret fires weapon at the player held in its arc.
    private static void TurretFires(TestContext ctx, Launch.GameSession session, Node3D host, TurretController turret, string weapon)
    {
        Hold(session, host, () => InArc(turret), 20f, () => turret.ShotsFired > 0);
        ctx.Check(turret.ShotsFired > 0 && turret.Weapon.Id == weapon,
            $"{host.Name}'s {turret.Site?.GetMeta("part")} fires {turret.ShotsFired} round(s) of {turret.Weapon.Id} ({weapon} wanted) at the player in its arc (gate {turret.Gate})");
    }

    // A flank turret holds its fire at a plane under its nacelle and at one across the hull.
    private static void HoldsOutsideArc(TestContext ctx, Launch.GameSession session, Node3D host, TurretController turret)
    {
        HoldsAt(ctx, session, host, turret, "under it", Vector3.Down);
        HoldsAt(ctx, session, host, turret, "across the hull", Across(turret));
    }

    private static Vector3 Across(TurretController turret) => new Vector3(-Mathf.Sign(turret.Site!.Position.X), 0.2f, 0f).Normalized();

    private static void HoldsAt(TestContext ctx, Launch.GameSession session, Node3D host, TurretController turret, string where, Vector3 to)
    {
        Vector3 Plane() => turret.Site!.GlobalPosition + (host.GlobalBasis * to * 200f);
        Hold(session, host, Plane, 2f);
        int spent = turret.ShotsFired;
        Hold(session, host, Plane, 15f);
        ctx.Check(turret.Alive && ReferenceEquals(turret.TargetSource, session.Rigs[0].Controller) && turret.ShotsFired == spent,
            $"{host.Name}'s {turret.Site!.GetMeta("part")} fires {turret.ShotsFired - spent} round(s) at the player {where} (gate {turret.Gate})");
    }

    // The hull's shared reserve is spent down to keep. Its bays' doors then open on the sim clock, and its owner's
    // planes drop from a bay's origin on the enemy team. Never more than max_active fly at once, and none past the reserve.
    private static void BayLaunches(TestContext ctx, Launch.GameSession session, Node3D host, AiGeneratorRuntime generators, LaunchReserve reserve, int keep)
    {
        const int MaxActive = 2;
        var anims = ModelAnimations.Of(host);
        var origins = Enumerable.Range(0, 4).Select(i => host.FindChild($"hangar{i}_origin", recursive: true, owned: false) as Node3D).OfType<Node3D>().ToList();
        var leaves = new[] { "hangar0_door_l", "hangar0_door_r" }.Select(n => host.FindChild(n, recursive: true, owned: false) as Node3D).OfType<Node3D>().ToList();
        if (anims == null || origins.Count == 0 || leaves.Count != 2)
        {
            ctx.Check(false, $"the bays' origins ({origins.Count}), leaves ({leaves.Count}) and animations ({anims != null}) are built");
            return;
        }

        // The check's small reserve: all but keep spent as if launched.
        while (reserve.Remaining > keep)
            reserve.Spend();
        var planes = Session.Career.Factions.Shipped.AirframesOf(FlagOwner).Select(Flight.Hangar.StockAirframes.Node).ToList();
        var launched = new List<FlightController>();
        var down = new HashSet<FlightController>();
        float offOrigin = 0f;
        generators.AircraftLaunched += (launch, plane) =>
        {
            launched.Add(plane);
            plane.Downed += (_, _) => down.Add(plane);
            offOrigin = Mathf.Max(offOrigin, origins.Min(o => launch.Position.DistanceTo(o.GlobalPosition)));
        };
        float opened = 0f;
        int aloft = 0;
        void Run(float seconds, System.Func<bool>? until = null) => Hold(session, host, () => OffBroadside(host), seconds, () =>
        {
            opened = Mathf.Max(opened, leaves.Min(l => Mathf.RadToDeg(l.Quaternion.GetAngle())));
            aloft = Mathf.Max(aloft, launched.Count(p => !down.Contains(p)));
            return until?.Invoke() == true;
        });

        int first = System.Math.Min(keep, MaxActive);
        Run(40f, () => launched.Count >= first);
        Run(15f);
        int held = launched.Count;
        int enemy = Session.InstantAction.InstantActionRuntime.EnemyTeam;
        ctx.Check(held == first && opened > 85f && offOrigin < 1f && launched.All(p => p.Team == enemy && planes.Any(n => p.Name.ToString().StartsWith(n, System.StringComparison.Ordinal))),
            $"the doors open {opened:0} deg and {first} plane(s) drop from a bay's origin ({offOrigin:0.00} m off) on the enemy team as {FlagOwner}'s planes: {string.Join(", ", launched.Select(p => $"{p.Name} team {p.Team}"))}; the bay then holds ({held} launched after 15 s more, {reserve.Remaining} of the reserve left)");
        if (keep <= MaxActive || launched.Count == 0)
        {
            ctx.Check(reserve.Remaining == 0, $"with the reserve spent ({reserve.Remaining} left) and {MaxActive - held} more allowed aloft, none follows");
            return;
        }

        launched[0].TakeRemoteDeath(null);
        Run(20f, () => launched.Count >= keep);
        ctx.Check(launched.Count == keep && reserve.Remaining == 0, $"one shot down, the bay launches another ({launched.Count}), the reserve spent ({reserve.Remaining} left)");
        foreach (var plane in launched.ToList())
            plane.TakeRemoteDeath(null);
        Run(25f);
        ctx.Check(launched.Count == keep && aloft <= MaxActive, $"with every plane down and the reserve spent none follows ({launched.Count} launched), and never more than max_active {MaxActive} flew at once ({aloft})");
    }

    private static void Steps(ModelAnimations? animations, float seconds)
    {
        for (float t = 0f; t < seconds; t += Utils.GameClock.FixedDt)
            animations?.Step(Utils.GameClock.FixedDt);
    }

    // A built class's hooks of the kinds it lists stand stowed. Each swings out as a boarding swings it, carrying its hook point to where the hook-on volume hangs. Then each stows back to where it stood.
    private static void HooksSwing(TestContext ctx, Launch.GameSession session, Node3D host, params string[] kinds)
    {
        var hooks = ZeppelinHooks.Of(host, session.WorldRuntime!);
        var animations = ModelAnimations.Of(host);
        ctx.Check(hooks != null && animations != null && hooks.All.Select(h => h.Kind).SequenceEqual(kinds),
            $"{host.Name} shows the hooks [{string.Join(", ", hooks?.All.Select(h => h.Kind) ?? System.Array.Empty<string>())}], its class's [{string.Join(", ", kinds)}]");
        if (hooks == null)
            return;
        foreach (var hook in hooks.All)
        {
            var stowed = host.ToLocal(hook.Point.GlobalPosition);
            bool shut = !hooks.Ready(hook);
            hooks.Swing(hook, deploy: true);
            float swing = 0f;
            for (; swing < 10f && !hooks.Ready(hook); swing += Utils.GameClock.FixedDt)
                animations?.Step(Utils.GameClock.FixedDt);
            float moved = host.ToLocal(hook.Point.GlobalPosition).DistanceTo(stowed);
            float standing = hook.Approach.Frame(hook.Point.GlobalTransform).Origin.DistanceTo(hooks.Frame(hook).Origin);
            hooks.Swing(hook, false);
            Steps(animations, hooks.LengthOf(hook) + 0.1f);
            float back = host.ToLocal(hook.Point.GlobalPosition).DistanceTo(stowed);
            ctx.Check(shut && moved > 5f && standing < 0.1f && back < 0.05f && !hooks.Ready(hook),
                $"{host.Name}'s {hook.Kind} crane stands stowed, swings out in {swing:0.0} s carrying its hook point {moved:0.0} m to {standing:0.00} m off its hook-on frame, and stows back to {back:0.00} m off where it stood");
        }
    }

    // Stonewall's turrets fire its class's weapons, its batteries volley (BatteryVolleys), and then its nose flak turret
    // fires wep_27.
    private static void StonewallBroadsideAndFlak(TestContext ctx, Launch.GameSession session)
    {
        var zeps = session.ZeppelinHulls;
        var host = session.WorldRuntime?.FindNodes("stonewall").FirstOrDefault();
        ctx.Check(zeps?.LiveCount == 1 && host != null, $"the one flown hull is Stonewall");
        if (zeps == null || host == null)
            return;
        var turrets = Turrets(zeps);
        ctx.Check(turrets.Count(t => t.Weapon.Id == "wep_150") == 8 && turrets.Count(t => t.Weapon.Id == "wep_130") == 8 && turrets.Count(t => t.Weapon.Id == "wep_27") == 2,
            $"its turrets fire eight wep_150, eight wep_130 and two wep_27: {string.Join(",", turrets.GroupBy(t => t.Weapon.Id).Select(g => $"{g.Key} x{g.Count()}"))}");
        BatteryVolleys(ctx, session, host, ZeppelinCatalogue.Shipped.Classes["stonewall"]);
        var nose = turrets.FirstOrDefault(t => t.Site?.GetMeta("part").AsString() == "flak_turret0");
        ctx.Check(nose != null, $"the nose flak turret is flak_turret0");
        if (nose != null)
            TurretFires(ctx, session, host, nose, "wep_27");
    }

    // A class's batteries on its flagged hull, engaged from the start. The facing flank deploys through its model's own
    // action on the sim clock while the other stays stowed, and spares the player. Let to fire, it volleys wep_28 at the class's factor. A gun shot
    // dead drops out, and the battery retracts once the player is out of range.
    private static void BatteryVolleys(TestContext ctx, Launch.GameSession session, Node3D host, ZeppelinClass cls)
    {
        var zeps = session.ZeppelinHulls;
        string node = cls.Name;
        int flank = cls.BatteriesPerFlank * cls.BatteryGuns;
        var anims = ModelAnimations.Of(host);
        var bs = zeps?.BroadsideOf(node);
        var motion = zeps?.MotionFor(node);
        ctx.Check(anims != null && bs != null && bs.CannonsEngaged && bs.Cannons.Count == 2 * flank,
            $"{node}'s broadside of {bs?.Cannons.Count ?? 0} cannon(s), its class's {2 * flank}, is engaged ({bs?.CannonsEngaged}) and its model animated ({anims != null})");
        if (zeps == null || anims == null || bs == null || motion == null || session.Rigs[0].Controller is not { } player)
            return;
        var world = session.WorldRuntime!;
        var cannonball = WeaponDefs.Load(ctx.Zrdr, null).Get(ZeppelinRuntime.BroadsideWeaponId);
        var weapon = zeps.BroadsideWeaponOf(node);
        ctx.Check(weapon is { Id: ZeppelinRuntime.BroadsideWeaponId } && cannonball != null && weapon.HealthDamage == cannonball.HealthDamage * cls.BatteryDamageFactor,
            $"its rounds carry {weapon?.Id} at {weapon?.HealthDamage} health damage, the cannonball's {cannonball?.HealthDamage} times the class's factor {cls.BatteryDamageFactor}");

        var facing = ZeppelinBroadside.TargetSide(motion.YawRad, motion.PitchRad, bs.RightSign, host.GlobalPosition, player.WorldPosition);
        ctx.Check(facing != BroadsideSide.None, $"the player starts in one flank's arc ({facing})");
        if (facing == BroadsideSide.None)
            return;
        string s = facing == BroadsideSide.Left ? "l" : "r", other = s == "l" ? "r" : "l";
        Node3D? Part(string name) => host.FindChild(name, recursive: false, owned: false) as Node3D;

        // The first battery's last gun is watched; its first gun is shot dead.
        int watched = cls.BatteryGuns;
        var gun = Part($"{s}broad{watched}");
        var stowedGun = Part($"{other}broad{watched}");
        var door = Part($"{s}broad{watched}_door");
        ctx.Check(gun != null && stowedGun != null && door != null, $"the battery's guns and doors are built");
        if (gun == null || stowedGun == null || door == null)
            return;
        var rest = gun.Position;
        var otherRest = stowedGun.Position;
        var cannons = bs.Cannons.Where(c => c.Record.Node.StartsWith(s, System.StringComparison.Ordinal)).ToList();
        var others = bs.Cannons.Where(c => !c.Record.Node.StartsWith(s, System.StringComparison.Ordinal)).ToList();

        // The player is held abeam of the facing flank, inside the borrowed route's 3000 m reach.
        Vector3 Abeam(float metres) => host.GlobalPosition + (ZeppelinBroadside.SideNormal(motion.YawRad, motion.PitchRad, facing, bs.RightSign) * metres);
        Hold(session, host, () => Abeam(1500f), 1f);
        ctx.Check(cannons.All(c => c.State == ZeppelinCannonState.Deploying) && others.All(c => c.State == ZeppelinCannonState.Stowed) && zeps.BroadsideShotsOf(node) == 0,
            $"the facing flank deploys and fires nothing yet, the other stays stowed: {string.Join(",", bs.Cannons.Select(c => $"{c.Record.Node} {c.State}"))}");
        Hold(session, host, () => Abeam(1500f), cannons[0].DeploySeconds + 0.5f);
        string action = $"deploy_{s}battery1";
        float run = (gun.Position - rest).Length();
        float swung = Mathf.RadToDeg(Mathf.Abs(door.Rotation.Z));
        ctx.Check(anims.Finished(action) && Mathf.IsEqualApprox(cannons[0].DeploySeconds, anims.LengthOf(action) ?? 0f) && run is > 3.4f and < 3.8f && swung is > 95f and < 105f
                && stowedGun.Position.IsEqualApprox(otherRest),
            $"{action} reaches its end pose in {cannons[0].DeploySeconds:0.#} sim s: the gun ran out {run:0.##} m, the door swung {swung:0} deg, the far flank's gun moved {(stowedGun.Position - otherRest).Length():0.##} m");
        Hold(session, host, () => Abeam(1500f), 3f);
        ctx.Check(zeps.BroadsideSparesAircraft && cannons.All(c => c.State == ZeppelinCannonState.Ready) && zeps.BroadsideShotsOf(node) == 0,
            $"run out at a plane, the flank holds its fire ({zeps.BroadsideShotsOf(node)} round(s))");

        // The volley itself is the original's routine, which any target in the arc drives.
        zeps.BroadsideSparesAircraft = false;
        Hold(session, host, () => Abeam(1500f), 0.5f);
        var side = ZeppelinBroadside.SideNormal(motion.YawRad, motion.PitchRad, facing, bs.RightSign);
        var volley = zeps.LastVolleyOf(node);
        ctx.Check(zeps.BroadsideShotsOf(node) == flank && volley.Count == flank && volley.All(d => d.Normalized().Dot(side) > 0.5f),
            $"the readied flank volleys {flank} rounds out of its own side ({zeps.BroadsideShotsOf(node)} fired, side dots {string.Join(",", volley.Select(d => Utils.Log.Format($"{d.Normalized().Dot(side):0.##}")))})");

        var lead = Part($"{s}broad1")!;
        world.DamageAt(lead, 1000f, player.PlayerIndex);
        int before = zeps.BroadsideShotsOf(node);
        Hold(session, host, () => Abeam(1500f), 15f, () => zeps.BroadsideShotsOf(node) > before);
        var skin = lead.FindChild("skin", recursive: false, owned: false) as Node3D;
        ctx.Check(zeps.BroadsideShotsOf(node) - before == flank - 1 && skin is { Visible: false },
            $"the gun shot dead stops firing and leaves its port: the next volley is {zeps.BroadsideShotsOf(node) - before} round(s), its mesh {(skin?.Visible == false ? "hidden" : "shown")}");

        before = zeps.BroadsideShotsOf(node);
        var live = cannons.Where(c => c.Record.Node != lead.Name.ToString()).ToList();
        Hold(session, host, () => Abeam(5000f), ZeppelinBroadside.StowAfterIdleSeconds + cannons[0].RetractSeconds + 1f);
        // A battery of one gun has none left to retract once that gun is dead.
        ctx.Check((live.Count == 0 || (live.All(c => c.State == ZeppelinCannonState.Stowed) && anims.Finished(action) && gun.Position.DistanceTo(rest) < 0.05f && Mathf.Abs(door.Rotation.Z) < 0.02f))
                && zeps.BroadsideShotsOf(node) == before,
            $"with the player out of range the battery holds fire and retracts: {string.Join(",", live.Select(c => $"{c.Record.Node} {c.State}"))}, the gun {gun.Position.DistanceTo(rest):0.##} m off its rest");

        // The gas bag under the watched gun dies and takes the gun standing on it, casemate and door, and no other bag's.
        var bags = world.Destructibles.All.Where(d => d.Gasbag && host.IsAncestorOf(d.DamageNode)).ToList();
        int BagOf(Node3D part) => bags.Select((b, i) => (Off: Mathf.Abs(host.ToLocal(b.Centre).Z - part.Position.Z), i)).Min().i;
        bool Stands(string name) => new[] { name + "_case", name + "_door" }.All(n => Part(n) is { Visible: true }) && Part(name)!.FindChild("skin", recursive: false, owned: false) is Node3D { Visible: true };
        bool Gone(string name) => new[] { name + "_case", name + "_door" }.All(n => Part(n) is { Visible: false }) && Part(name)!.FindChild("skin", recursive: false, owned: false) is Node3D { Visible: false };
        int bag = BagOf(gun);
        var names = bs.Cannons.Select(c => c.Record.Node).Where(n => n != lead.Name.ToString()).ToList();
        bool stood = names.All(Stands);
        world.DamageAt(bags[bag].DamageNode, 1e6f, player.PlayerIndex);
        Hold(session, host, () => Abeam(5000f), 1.5f);
        ctx.Check(stood && names.All(n => BagOf(Part(n)!) == bag ? Gone(n) : Stands(n)),
            $"gas bag {bag} dead takes its guns with their casemates and doors, the rest stand: {string.Join(", ", names.Select(n => $"{n} on bag {BagOf(Part(n)!)} {(Gone(n) ? "gone" : "stands")}"))}");
    }

    // Long enough for the dock glide's exponential to close whatever the hold latched at: 40 s
    // takes a 30 m gap under a centimetre.
    private static void Settle(ZeppelinRuntime runtime, float dt)
    {
        for (int i = 0; i < 60 * 40; i++)
            runtime.SimStep(dt);
    }

    // Steps until the walk holds on `node`, carrying the route's worst pitch along. Returns the
    // steps taken, which is the budget when it never got there and the caller's check then fails.
    private static int FlyUntilHold(ZeppelinRuntime runtime, ZeppelinMotion motion, int node,
        ref float worstPitch, int budget)
    {
        const float dt = 1f / 60f;
        int steps = 0;
        while (!(motion.Follower.Holding && motion.Follower.CurrentIndex == node) && steps < budget)
        {
            runtime.SimStep(dt);
            worstPitch = Mathf.Max(worstPitch, Mathf.Abs(motion.PitchRad));
            steps++;
        }
        return steps;
    }

    // The rendezvous the mission authors at Klondike1's cargo point: freighteraground beaches the
    // freighter under it and calls its twelve tankerfreight crates up, and OBJECTIVE17's
    // WAKE_ANIM ["zepgetcargo"] opens the freighter's hold doors, the Pandora's cargo doors 8 s
    // later, and 5 s after that rides the crane down its chain and back up.
    private static void CheckCargoSequence(TestContext ctx, TestWorld world, AiNet net, int cargoNode)
    {
        var calls = new List<string>();
        foreach (var d in world.Runtime.DefsFor("zepgetcargo"))
        {
            foreach (var seq in d.Sequences)
            {
                foreach (var ev in seq.Events)
                {
                    if (ev.Kind == "CallAnimation" && ev.Data.Str("name") is { } name)
                        calls.Add(name);
                }
            }
        }
        ctx.Check(calls.Contains("freighterdoors") && calls.Contains("open_pzepcargodoors")
            && calls.Contains("activate_pzep_crane"),
            $"zepgetcargo is the door-and-crane sequence, calls=[{string.Join(" ", calls)}]");

        var door = First(world, "holddoora");
        var crane = First(world, "crane");
        ctx.Check(door != null && crane != null,
            $"the built world carries the freighter's hold door and the Pandora's crane");
        if (door == null || crane == null)
            return;

        // The ship sails: its build pose is kilometres from the route, and it is its own
        // shipaground script, the branch a destroyed powerhut takes, that beaches it where the
        // Pandora is authored to hover, so that script's LAST pose is what node 7 answers to.
        var cargoPoint = net.Nodes[cargoNode].Position;
        var beached = LastPoseOf(world, "freighteraground");
        ctx.Check(beached != null, $"freighteraground carries the freighter's own shipaground script");
        if (beached is { } rest)
        {
            ctx.Check(Horizontal(rest, cargoPoint) < 100f,
                $"the beached freighter comes to rest under node {cargoNode}: {Horizontal(rest, cargoPoint):0} m from it in plan, ship at {rest}");
            ctx.Check(cargoPoint.Y - rest.Y is > 80f and < 110f,
                $"…with the cargo point {cargoPoint.Y - rest.Y:0} m above its deck, the drop a 54 m chain off a hatch 33 m under the hull needs");
        }

        float doorBefore = door.Rotation.X;
        float craneBefore = crane.Position.Y;
        int started = world.Runtime.PlayMissionTrigger("zepgetcargo").Count;
        ctx.Check(started > 0, $"WAKE_ANIM 'zepgetcargo' starts {started} definition(s)");
        Advance(world, 25f);
        ctx.Check(Mathf.Abs(Mathf.AngleDifference(doorBefore, door.Rotation.X)) > Mathf.DegToRad(80f),
            $"…the freighter's hold door has swung open, {Mathf.RadToDeg(Mathf.Abs(Mathf.AngleDifference(doorBefore, door.Rotation.X))):0}°");
        ctx.Check(Mathf.Abs(crane.Position.Y - craneBefore) > 10f,
            $"…and the crane has ridden its chain, {Mathf.Abs(crane.Position.Y - craneBefore):0} m of travel");
    }

    private static void Advance(TestWorld world, float seconds)
    {
        const float dt = 1f / 60f;
        for (int i = 0; i < (int)(seconds * 60f); i++)
            world.Runtime.Advance(dt);
    }

    // Where the named definition's first SI script leaves its object: the last frame's translate
    // channel at that frame's own end. Null when the def carries no script.
    private static Vector3? LastPoseOf(TestWorld world, string animName)
    {
        foreach (var def in world.Runtime.DefsFor(animName))
        {
            if (def.Archive == null || def.SiScriptIds.Length == 0)
                continue;
            var script = def.Archive.Script(def.SiScriptIds[0]);
            if (script is not { Frames.Count: > 0 })
                continue;
            var last = script.Frames[^1];
            if (last.Translate is { } translate)
                return translate.At(last.EndTime - last.StartTime);
        }
        return null;
    }

    private static Node3D? First(TestWorld world, string name) =>
        world.Runtime.FindNodes(name, null) is { Count: > 0 } hits ? hits[0] : null;

    private static float Horizontal(Vector3 a, Vector3 b) =>
        new Vector2(a.X - b.X, a.Z - b.Z).Length();

    private static void DriveScriptedPose(TestContext ctx, TestWorld world, ZeppelinDef def,
        IReadOnlyList<AiNet> nets)
    {
        var host = world.Runtime.FindNodes("piratezep", null) is { Count: > 0 } hits ? hits[0] : null;
        ctx.Check(host != null, $"the built world carries the piratezep node");
        if (host == null)
            return;
        ctx.Check(world.Runtime.Motions.DrivesTransform(host),
            $"the bootstrap's pzep_todrydock owns piratezep's transform channel before any zeppelin runtime exists");
        var frame0 = new Vector3(-11313.7f, 553.7f, -13696.8f);
        var scriptStart = host.GlobalPosition;
        ctx.Check(scriptStart.DistanceTo(frame0) < 2f,
            $"…and has posed it at the script's frame 0 base, off by {scriptStart.DistanceTo(frame0):0.##} m");

        ZeppelinRuntime? zeps = null;
        try
        {
            var resolvedHost = host;
            zeps = new ZeppelinRuntime(new[] { def }, _ => resolvedHost, nets, null,
                world.Runtime.Motions.DrivesTransform);
            ctx.Host.AddChild(zeps);
            zeps.WireDamage(world.Runtime);
            ctx.Check(host.GlobalPosition.DistanceTo(scriptStart) < 0.01f,
                $"placement writes nothing over the script's frame 0 pos={host.GlobalPosition}");
            var motion = zeps.MotionFor("piratezep");
            ctx.Check(motion != null, $"MotionFor finds the parked motion");
            if (motion == null)
                return;

            const float dt = 1f / 60f;
            const float scriptEnd = 61.65f;
            float t = 0f, nearestSeat = float.MaxValue, longestStep = 0f;
            // The approach: the script's last ten seconds settle onto the seat, so the flight
            // proper is judged before them. A frame moves the hull about a metre at its cruise.
            while (t < scriptEnd - 10f)
            {
                var before = host.GlobalPosition;
                world.Runtime.Advance(dt);
                zeps.SimStep(dt);
                t += dt;
                nearestSeat = Mathf.Min(nearestSeat, host.GlobalPosition.DistanceTo(def.Position));
                longestStep = Mathf.Max(longestStep, before.DistanceTo(host.GlobalPosition));
            }
            ctx.Check(nearestSeat > 50f,
                $"the first {scriptEnd - 10f:0} s never put the hull at the record seat, closest {nearestSeat:0} m");
            ctx.Check(longestStep < 5f,
                $"…and no frame of them jumped, longest step {longestStep:0.##} m");
            ctx.Check(ReferenceEquals(zeps.MotionFor("piratezep"), motion)
                && motion.Position.DistanceTo(def.Position) < 0.01f && motion.Speed == 0f,
                $"the follower's motion never stepped under the script: still seated on the record, speed {motion.Speed:0.##}");

            while (t < scriptEnd + (2f * dt))
            {
                world.Runtime.Advance(dt);
                zeps.SimStep(dt);
                t += dt;
            }
            var handback = host.GlobalPosition;
            ctx.Check(!world.Runtime.Motions.DrivesTransform(host),
                $"the script has ended at {t:0.00} s and released the channel");
            ctx.Check(handback.DistanceTo(def.Position) < 2f,
                $"the script's last frame IS the record seat, off by {handback.DistanceTo(def.Position):0.##} m");
            var resumed = zeps.MotionFor("piratezep");
            ctx.Check(resumed != null && ReferenceEquals(resumed, motion)
                && resumed.Position.DistanceTo(handback) < 0.5f,
                $"the same motion resumed in place from the script's last frame, not from the record pos={resumed?.Position}");
            if (resumed == null)
                return;
            float yawErr = Mathf.Abs(Mathf.AngleDifference(resumed.YawRad, Mathf.DegToRad(def.YawDeg)));
            ctx.Check(yawErr < Mathf.DegToRad(3f) && Mathf.Abs(resumed.PitchRad) < Mathf.DegToRad(3f),
                $"…carrying the script's end attitude, which is the record's yaw {def.YawDeg:0} pitch 0: yaw off {Mathf.RadToDeg(yawErr):0.#}° pitch {Mathf.RadToDeg(resumed.PitchRad):0.#}°");

            for (int i = 0; i < 60 * 5; i++)
            {
                world.Runtime.Advance(dt);
                zeps.SimStep(dt);
            }
            ctx.Check(resumed.Follower.Holding && resumed.Follower.KeepsStation && resumed.Follower.LegStartIndex == 0
                && host.GlobalPosition.DistanceTo(handback) < 1f,
                $"…and holds the dock, node 0's armed stop point, moved {host.GlobalPosition.DistanceTo(handback):0.##} m in 5 s idx={resumed.Follower.LegStartIndex} holding={resumed.Follower.Holding}");
        }
        finally
        {
            zeps?.Free();
        }
    }

    // The world query, its rays counted.
    private sealed class RayCount : IWorldQuery
    {
        private readonly IWorldQuery _query;

        public RayCount(IWorldQuery query) => _query = query;

        public int Rays { get; set; }

        public bool Ray(Vector3 from, Vector3 to, uint mask, Godot.Collections.Array<Rid>? exclude, out RayReport report)
        {
            Rays++;
            return _query.Ray(from, to, mask, exclude, out report);
        }

        public bool Sweep(IReadOnlyList<PlaneCollider.Part> parts, Transform3D baseTransform, Vector3 motion,
            uint mask, Godot.Collections.Array<Rid>? exclude, out SweepReport report) =>
            _query.Sweep(parts, baseTransform, motion, mask, exclude, out report);

        public bool Overlaps(IReadOnlyList<PlaneCollider.Part> parts, Transform3D pose, uint mask, Godot.Collections.Array<Rid>? exclude) =>
            _query.Overlaps(parts, pose, mask, exclude);
    }
}
