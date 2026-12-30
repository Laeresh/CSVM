using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Rigs;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A near career sortie's mooring, which <see cref="CareerDirector"/> composes as <c>director.Mooring</c>. It stows the
/// gang's hull, drops the wingmen from its cargo bay and plays CM01's trapeze launch and its film. It also opens the
/// Pandora's hookup and marks the way home. A class hull has none of the Pandora's film nodes. Its captain hangs on its
/// deployed trapeze with no film, and its hookup is the hook's own approach (<see cref="StepHookup"/>). The director calls
/// <see cref="StepTrapeze"/> in its <c>Step</c>'s order and keeps the hookup's ending (<c>HookUp</c>, <c>HookOpen</c>), since it fixes the result.
/// </summary>
internal sealed class Mooring
{
    /// <summary>The launch's episode on the session's cutscene host (<see cref="BeginLaunchFilm"/>).</summary>
    internal const string LaunchFilm = "career_launch";

    /// <summary>The objective site the way home marks on the hull's docking hook
    /// (<see cref="DockHook"/>), selected for the captain as it opens.</summary>
    internal const string DockSite = "career_hookup";

    /// <summary>The plane's hook, extended by the hookup film for the launch's ride and the crane's docking,
    /// and retracted at the drop and the release (cutscenes.md).</summary>
    internal const string HookExtend = "player_extend_hook";

    /// <summary>The plane's hook retracting, the pair of <see cref="HookExtend"/>.</summary>
    internal const string HookRetract = "player_retract_hook";

    /// <summary>The Pandora's own definition that opens its cargo doors, deploys the hook and arms both hookup
    /// rows. A story mission's WAKE_ANIM, played here once the objectives are met (<see cref="OpenHook"/>).</summary>
    internal const string OpenForHookup = "pzhomebase";

    /// <summary>The plane's hook pair every career sortie admits with its call closure, compiled from the
    /// world's mooring mission. No Instant Action mission compiles the airframes' NAME1 hook definitions,
    /// and no hookup film calls the retract, so a sortie without these swings no hook.</summary>
    internal static readonly IReadOnlyCollection<string> HookAnims = new[] { HookExtend, HookRetract };

    /// <summary>The <c>pzep_hookup.zrd</c> definitions a near sortie admits beside <see cref="HookAnims"/>,
    /// compiled from the mooring's mission. They are the Pandora's hookup, its opening, the launch
    /// doors and the crane. No Instant Action mission lists that file.</summary>
    internal static readonly IReadOnlyCollection<string> HookupAnims = new[]
    {
        "hooked_to_klondike", OpenForHookup, LaunchDoorsOpen, LaunchDoorsClose, CraneDeploy, CraneRetract, HookExtend, HookRetract,
    };

    // CM01's launch is generic_intro (cutscenes.md, "The Pandora's launch and hookup"). gi_scene2
    // opens the launch doors, gi_1stperson rides the plane through the hangar, gi_playerdrop drops
    // it. The crane is the hookup's, never the launch's.
    private const string LaunchDoorsOpen = "open_pzeplaunchdoors";
    private const string LaunchDoorsClose = "close_pzeplaunchdoors";
    private const string CraneDeploy = "pz_deploy_hook";
    private const string CraneRetract = "pz_retract_hook";
    private const string HangarLights = "pzep_interior_light";
    private const string LaunchCarry = "gi_1stperson";
    private const string LaunchDrop = "gi_playerdrop";

    // generic_intro's STOP_ANIMATION offsets on the two, and open_pzeplaunchdoors' run.
    private const float LaunchCarrySeconds = 9.9f;
    private const float LaunchDropSeconds = 1.95f;
    private const float LaunchDoorsSeconds = 5f;

    // The node the launched plane rides, a child of the hull posed by the two scripts.
    private const string LaunchCarriage = "career_trapeze";

    // A class hull's first hangar bay's launch mark (ZeppelinRigger.Bays).
    private const string ClassBayOrigin = "hangar0_origin";

    // The seconds between two wingmen's drops, ind_period + wave_period on five of the original's nine campaign zeppelins
    // (docs/formats/mission-entities/enemy-generators.md, "The generator cycle").
    private const float CargoBayPeriod = 4f;

    // How near the bay a person's plane holds the next drop, a remake-only rule (docs/career-mode.md, "Launch and recovery").
    private const float CargoBayClearM = 150f;

    // The bars the launch's film raises.
    private const string LaunchBars = "letterbox";

    // generic_intro's check_balmoral/check_warhawk: these two skip the hangar ride and only drop.
    private static readonly string[] DropOnlyAirframes = { "player_balmoral", "player_warhawk" };

    // The drop attitude every shipped zeppelin generator authors for its cargo bay.
    private static readonly Vector3 CargoBayDrop = new(-90f, 0f, 0f);

    private readonly Vector3 _start;
    private readonly Func<float> _elapsed;

    // The planes on the trapeze: where each hangs, its ride and drop scripts, its time into the
    // launch, the launch's length and its leaving velocity. A world without the scripts has null ones.
    private readonly List<(FlightController Plane, Vector3 At, Mech3.Anim.ScriptPlayback? Carry, Mech3.Anim.ScriptPlayback? Drop, float T, float Hang, Vector3 Leave)> _hanging = new();

    // The wingmen still in the cargo bay, the seconds until the next may drop, and where the bay stood a step ago.
    private readonly Queue<FlightController> _inBay = new();
    private float _bayWait;
    private Vector3 _bayWas;

    // The launch's camera1 on gi_cam3 and gi_cam4b, and whether its episode was begun.
    private Mech3.Anim.ScriptPlayback? _carryCamera;
    private Mech3.Anim.ScriptPlayback? _dropCamera;
    private bool _filmed;

    // Whether the filmed launch has extended the plane's hook. It waits for the first step: the
    // flown airframe enters the node table its arms read as the rigs bind, after the launch begins.
    private bool _hookOut;

    // Whether the way home has selected its hookup marker for the captain, and whether the hookup definition has played.
    private bool _dockMarked;
    private bool _hookOpened;
    private AnimRuntime? _world;

    // The gang's hull node on a near sortie, the scope its door and crane calls play within.
    private Node3D? _hull;

    // A class hull's hooks and the one its launch and hookup use, its trapeze where it has one; null on the Pandora.
    private ZeppelinHooks? _hooks;
    private HullHook? _hook;

    /// <summary>The mooring of a sortie flown towards <paramref name="start"/>, the flight's start the
    /// launch hands back towards; <paramref name="elapsed"/> is the sortie's clock.</summary>
    internal Mooring(Vector3 start, Func<float> elapsed)
    {
        _start = start;
        _elapsed = elapsed;
    }

    /// <summary>Whether the gang's zeppelin can take the captain back: a near sortie whose world
    /// armed the Pandora's hookup rows. The session sets it as the approach trigger binds. Only then
    /// does a win wait for the hookup, and a sortie ended any other way pay the ferry fee.</summary>
    internal bool HookArmed { get; set; }

    /// <summary>The gang zeppelin's trapeze hook the captain launched from, null on a far sortie.
    /// Read by the suites.</summary>
    internal Node3D? Trapeze { get; private set; }

    /// <summary>The plane a class hull's hookup took (<see cref="StepHookup"/>), null before one hooks on. Read by the suites.</summary>
    internal FlightController? HookedOn { get; private set; }

    /// <summary>The class hull's hooks, null on the Pandora. Read by the suites.</summary>
    internal ZeppelinHooks? Hooks => _hooks;

    /// <summary>Whether a plane still hangs on the trapeze, until its drop.</summary>
    internal bool Hanging => _hanging.Count > 0;

    /// <summary>The last hang's length in seconds until the plane flies, its fall clear included, 0 before any. Read by the suites.</summary>
    internal float TrapezeHang { get; private set; }

    /// <summary>The first drop's speed, which a relaunch reuses: the swap builds the plane at the still wreck.</summary>
    internal float LaunchSpeed { get; private set; }

    /// <summary>The gang zeppelin's cargo bay the wingmen launched from, null on a far sortie.
    /// Read by the suites.</summary>
    internal Node3D? CargoBay { get; private set; }

    /// <summary>Whether a cutscene plays, the session's answer. The way home's window stands still
    /// under the hookup film, so a film begun late is not cut off and ferried.</summary>
    internal Func<bool>? FilmPlaying { get; set; }

    /// <summary>Opens the launch's episode on the session's cutscene host, true when it did. It
    /// takes the view and the captain out of flight and arms the skip. Unset, the launch flies
    /// without one.</summary>
    internal Func<bool>? BeginLaunchFilm { get; set; }

    /// <summary>Ends the launch's episode at the drop, the session's answer to <see cref="BeginLaunchFilm"/>.</summary>
    internal Action? EndLaunchFilm { get; set; }

    /// <summary>The hull's own docking hook, where the way home's marker stands as C3/M01's does, null on a far
    /// sortie. Unlike <see cref="Trapeze"/> it stays the hook once a launch rides its carriage.</summary>
    internal Node3D? DockHook { get; private set; }

    /// <summary><see cref="HookupAnims"/> and <paramref name="hull"/>'s broadside deploys and retracts, which a base
    /// defence plays as it engages the broadside.</summary>
    internal static IReadOnlyCollection<string> HookupAnimsOf(ZeppelinDef hull) =>
        HookupAnims.Concat(hull.LeftCannons.Concat(hull.RightCannons).SelectMany(c => new[] { c.DeployAnim, c.RetractAnim })).ToList();

    /// <summary>The racetrack the gang's zeppelin flies from <paramref name="start"/>, the middle of its first straight. It leads ahead on
    /// <paramref name="heading"/>, then round a half circle to the <paramref name="side"/> it lies on. Level, its first point the start.</summary>
    internal static RouteSite Track(string name, Vector3 start, Vector3 heading, Vector3 side, CareerTunes tunes)
    {
        const int arc = 6;
        float radius = tunes.Sortie.MooringTrackRadius;
        var half = heading * (tunes.Sortie.MooringTrackStraight / 2f);
        var points = new List<Vector3> { start };
        for (int end = 1; end >= -1; end -= 2)
        {
            for (int i = 0; i <= arc; i++)
            {
                float turned = MathF.PI * i / arc;
                points.Add(start + (side * radius) + (half * end) + (((side * -MathF.Cos(turned)) + (heading * MathF.Sin(turned))) * (radius * end)));
            }
        }

        var edges = Enumerable.Range(0, points.Count).Select(i => (A: i, B: (i + 1) % points.Count)).ToList();
        return new RouteSite(name, 0, points, edges, edges.Sum(e => points[e.A].DistanceTo(points[e.B])));
    }

    /// <summary>Swings the plane's hook out (<see cref="HookExtend"/>) or in (<see cref="HookRetract"/>). Both closures
    /// stop first: a retract still playing collapses the arms, and an extend still playing does not restart. Answers the definitions started.</summary>
    internal static int SwingHook(AnimRuntime world, bool extend)
    {
        foreach (var def in world.CallClosureOf(HookRetract).Concat(world.CallClosureOf(HookExtend)))
        {
            if (def.AnimName is { Length: > 0 } name)
            {
                world.Stop(name);
            }
        }

        return world.Play(extend ? HookExtend : HookRetract).Count;
    }

    /// <summary>Whether <paramref name="plane"/> is the one hanging on the trapeze, a guest's copy included.</summary>
    internal bool Hangs(FlightController plane)
    {
        foreach (var hanging in _hanging)
        {
            if (hanging.Plane == plane)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The world the launch's and the hookup's definitions play in, null with none. The director's <c>Begin</c> hands it over.</summary>
    internal void Begin(AnimRuntime? world) => _world = world;

    /// <summary>Takes the gang's <paramref name="hull"/> built from <paramref name="def"/>: stows it whole and finds its
    /// trapeze and cargo bay. A class hull (<paramref name="classed"/>) deploys its trapeze at once with its carriage where a
    /// plane hangs. Its wingmen drop from its first hangar bay, and its hook arms the hookup. Called before the carried
    /// damage goes on, since a launch respawns the plane.</summary>
    internal void Moor(Node3D hull, ZeppelinDef def, bool classed = false)
    {
        _hull = hull;
        if (!classed)
        {
            StowHull(_world!, hull, def);
            Trapeze = DockHook = _world!.FindNodes(SiteCatalogue.TrapezeNode, hull).FirstOrDefault();
            CargoBay = _world.FindNodes(SiteCatalogue.CargoBayNode, hull).FirstOrDefault();
            return;
        }

        _hooks = ZeppelinHooks.Of(hull, _world!);
        _hook = _hooks?.All.FirstOrDefault(h => h.Kind == ZeppelinRules.TrapezeCrane) ?? _hooks?.All.FirstOrDefault();
        CargoBay = _world!.FindNodes(ClassBayOrigin, hull).FirstOrDefault();
        if (_hook == null)
        {
            Log.Warn("core", $"career: the gang's {hull.Name} shows no hook, so it launches nobody and takes nobody home");
            return;
        }

        _hooks!.Swing(_hook, deploy: true, atOnce: true);
        var carriage = new Node3D { Name = LaunchCarriage };
        hull.AddChild(carriage);
        carriage.GlobalPosition = _hooks.Hung(_hook).Origin;
        Trapeze = carriage;
        DockHook = _hook.Point;
        HookArmed = true;
        Log.Info("core", $"career: the gang's {hull.Name} moors with its {_hook.Kind} deployed, {(CargoBay != null ? "its wingmen dropping from its hangar bay" : "no hangar bay for its wingmen")}, its hookup on the hook's approach");
    }

    /// <summary>One step of a class hull's hookup on the host while the hookup is open. The hook's crane, stowed since the launch,
    /// swings out and stands out for the whole hookup. A plane of <paramref name="planes"/> on the boarding approach under the deployed hook hangs there.
    /// True the step one hooks on, which ends the sortie; the Pandora's hookup is its rows' and never answers here.</summary>
    internal bool StepHookup(IReadOnlyList<FlightController> planes)
    {
        if (_hooks == null || _hook == null || Hanging || HookedOn != null)
        {
            return false;
        }

        _hooks.Swing(_hook, deploy: true);
        if (!_hooks.Ready(_hook))
        {
            return false;
        }

        var frame = _hooks.Frame(_hook);
        FlightController? plane = null;
        for (int i = 0; i < planes.Count && plane == null; i++)
        {
            var p = planes[i];
            plane = p.InPlay && Boarding.InApproach(frame, p.WorldPosition, p.Attitude, p.WorldVelocity.Length()) ? p : null;
        }

        if (plane == null)
        {
            return false;
        }

        HookedOn = plane;
        _hooks.Hang(true);
        if (!plane.RemoteOwned)
        {
            plane.Held = true;
            var hung = _hooks.Hung(_hook);
            plane.PlaceHeld(hung.Origin, hung.Origin - hung.Basis.Z);
            SwingHook(_world!, true);
        }

        Log.Info("core", $"career: {plane.Name} hooks on the gang's {_hull!.Name} at {_elapsed():0.0} s, on its {_hook.Kind}");
        return true;
    }

    /// <summary>Launches <paramref name="plane"/> from the gang zeppelin the way CM01's opening does.
    /// The launch doors open and the trapeze (<see cref="Trapeze"/>) rides it through the hangar on
    /// <c>gi_player1</c> and drops it on <c>gi_player2</c>. It then flies level towards the start at
    /// its spawn speed, or <paramref name="dropSpeed"/>, as CM01 hands back. A world without the
    /// scripts only hangs it <see cref="SortieTunes.TrapezeHangSeconds"/>. Each call replays the
    /// launch from its first frame. False with no trapeze; a plane moved off it is not dropped.</summary>
    internal bool HangOnTrapeze(FlightController plane, float? dropSpeed = null)
    {
        if (Trapeze == null || _hull == null)
        {
            return false;
        }

        if (Trapeze.Name != LaunchCarriage)
        {
            var carriage = new Node3D { Name = LaunchCarriage };
            _hull.AddChild(carriage);
            carriage.GlobalPosition = Trapeze.GlobalPosition;
            Trapeze = carriage;
        }

        // The definition's script for one of its objects (its root's by default), played on target.
        // The drop's camera is the last of its two, gi_cam4b, the branch it takes 70 % of the time.
        Mech3.Anim.ScriptPlayback? Script(string anim, Node3D target, string? objectName = null, bool last = false)
        {
            var def = _world?.DefsFor(anim).FirstOrDefault(d => d.Archive != null);
            var scripts = def?.SiScriptIds.Select(id => def.Archive!.Script(id)).Where(s => s?.ObjectName == (objectName ?? def.Name)).ToList();
            var script = last ? scripts?.LastOrDefault() : scripts?.FirstOrDefault();
            return script == null ? null : new Mech3.Anim.ScriptPlayback(_world!, target, script);
        }

        // One carriage: a plane still riding it is let go where it hangs, its episode handed back.
        EndFilm();
        foreach (var earlier in _hanging.Where(h => h.Plane != plane && h.Plane.Held))
        {
            earlier.Plane.ReleaseHeld(Vector3.Zero);
        }

        _hanging.Clear();
        bool dropOnly = plane.Stats?.NodeName is { } airframe && DropOnlyAirframes.Contains(airframe, StringComparer.OrdinalIgnoreCase);
        // The drop first: each playback poses the carriage at its first frame as it is made.
        // A class hull has none of the Pandora's hangar the scripts ride through, so it hangs and drops with no film.
        var drop = _hooks != null ? null : Script(LaunchDrop, Trapeze);
        var carry = drop == null || dropOnly ? null : Script(LaunchCarry, Trapeze);
        // A drop-only plane waits under the doors for their run, the hold CM01's earlier scene gives it.
        float hang = drop == null ? CareerTunes.Default.Sortie.TrapezeHangSeconds : (carry == null ? LaunchDoorsSeconds : LaunchCarrySeconds) + LaunchDropSeconds;
        var at = Trapeze.GlobalPosition;
        // The Pandora's hand-back flies level towards the flight's own start: C3's hull heading points at a hillside.
        // A class hull's plane hangs and leaves along its hook, the heading it docks on.
        var toStart = new Vector3(_start.X - at.X, 0f, _start.Z - at.Z);
        float speed = dropSpeed ?? plane.WorldVelocity.Length();
        LaunchSpeed = LaunchSpeed > 0f ? LaunchSpeed : speed;
        var leave = (_hook != null ? EnemyGenerators.DropDirection(_hooks!.Hung(_hook).Basis, null)
            : toStart.LengthSquared() > 1f ? toStart.Normalized()
            : EnemyGenerators.DropDirection(Trapeze.GlobalTransform.Basis, null)) * speed;
        if (_world != null && _hooks == null)
        {
            // A relaunch can come while the last drop's doors still close, which would fight the opening.
            _world.StopWithin(_hull, LaunchDoorsClose);
            int doors = _world.PlayWithin(_hull, LaunchDoorsOpen).Count;
            // gi_1stperson shows the hangar's interior and hides the hookup crane.
            foreach (var (node, active) in new[] { ("interior", true), ("pzhookup_crane", false) })
            {
                foreach (var part in _world.FindNodes(node, _hull))
                {
                    _world.SetTargetActive(part, active);
                }
            }

            // The hangar's four lamps, which the hookup film lights with the interior it shows. A replay
            // restarts the looping definition rather than stacking a second run.
            _world.StopWithin(_hull, HangarLights);
            int lamps = _world.PlayWithin(_hull, HangarLights).Count;
            Log.Info("core", $"career: the gang's hull opens its launch doors ({doors} definition(s)), lights its hangar ({lamps}), launch scripts {(carry != null ? "ride and drop" : drop != null ? "drop only" : "missing")}");
        }

        // A class hull's crane stands out for the launch; a relaunch finds it stowed since the last drop.
        if (_hook != null)
            _hooks!.Swing(_hook, deploy: true, atOnce: true);

        // G64: another machine's plane is a copy flown by its owner's samples, which ride that machine's trapeze.
        if (!plane.RemoteOwned)
        {
            plane.Held = true;
            plane.PlaceHeld(at, drop == null ? at + leave : at - Trapeze.GlobalBasis.Z);
            if (_hooks != null)
                SwingHook(_world!, true);
        }

        // A plane hangs until it flies: with no drop film, that is after its fall too.
        TrapezeHang = hang + (drop == null ? ZeppelinHooks.DropSeconds : 0f);
        _hanging.Add((plane, at, carry, drop, 0f, hang, leave));
        if (drop != null && _world != null && BeginLaunchFilm?.Invoke() == true)
        {
            // CM01's film around the ride. generic_intro parents camera1 under the hull and calls the
            // letterbox; gi_1stperson and gi_playerdrop fly camera1 on gi_cam3 and gi_cam4b. The
            // host's restore takes camera1 home.
            _filmed = true;
            if (_world.FindNodes(CutsceneController.CameraNode).FirstOrDefault() is { } camera)
            {
                AnimRuntime.Reparent(camera, _hull);
                _dropCamera = Script(LaunchDrop, camera, CutsceneController.CameraNode, last: true);
                _carryCamera = carry == null ? null : Script(LaunchCarry, camera, CutsceneController.CameraNode);
            }

            int bars = _world.Play(LaunchBars).Count;
            _hookOut = false;
            Log.Info("core", $"career: the launch plays as a film, camera {(_carryCamera != null ? "gi_cam3 then gi_cam4b" : _dropCamera != null ? "gi_cam4b" : "missing")}, {bars} letterbox definition(s)");
        }

        Log.Info("core", $"career: {plane.Name} hangs on the trapeze at ({at.X:0},{at.Y:0},{at.Z:0}), dropping in {hang:0.##} s");
        return true;
    }

    /// <summary>The fighters' hangar launch, the generator's: the first of <paramref name="wingmen"/> drops out of the bay at
    /// the drop attitude with the launch's downward speed. The hull has no way on yet, so it adds no velocity. The others wait
    /// in the bay out of play for <see cref="StepCargoBay"/>, a guest's copies for their host's word.</summary>
    internal void LaunchFromCargoBay(IReadOnlyList<FlightController> wingmen)
    {
        if (CargoBay == null || wingmen.Count == 0)
        {
            return;
        }

        var at = _bayWas = CargoBay.GlobalPosition;
        var drop = EnemyGenerators.DropDirection(CargoBay.GlobalTransform.Basis, CargoBayDrop);
        foreach (var wingman in wingmen)
        {
            wingman.Activate(at, at + drop, Vector3.Down * EnemyGenerators.CarrierLaunchDownwardSpeed, carrierDrop: true);
            // ⚠ Never take the first out of play here: the wire stands up later, so no guest would hear that it came back.
            if (wingman != wingmen[0])
            {
                wingman.Inert = true;
                _inBay.Enqueue(wingman);
            }
        }

        _bayWait = CargoBayPeriod;
        Log.Info("core", $"career: the first of {wingmen.Count} wingmen launched from the cargo bay at ({at.X:0},{at.Y:0},{at.Z:0})");
    }

    /// <summary>One step of the bay, whose waiting wingmen ride with the hull. The host drops the next a period after the last,
    /// with the hull's own way on. A plane on the trapeze, or one of <paramref name="people"/> near the bay, holds the drop. The
    /// wingman is not respawned, since its carried damage and its load are on. A guest passes no people: its copies leave by
    /// their host's word.</summary>
    internal void StepCargoBay(float dt, IReadOnlyList<FlightController>? people)
    {
        while (_inBay.TryPeek(out var next) && !next.Inert)
        {
            _inBay.Dequeue();
        }

        if (CargoBay == null || _inBay.Count == 0)
        {
            return;
        }

        var at = CargoBay.GlobalPosition;
        var way = dt > 0f ? (at - _bayWas) / dt : Vector3.Zero;
        _bayWas = at;
        _bayWait -= dt;
        foreach (var waiting in _inBay)
        {
            waiting.PlaceHeld(at, at + EnemyGenerators.DropDirection(CargoBay.GlobalTransform.Basis, CargoBayDrop));
        }

        if (people == null || _bayWait > 0f || _hanging.Count > 0 || AnyNear(people, at, CargoBayClearM))
        {
            return;
        }

        _bayWait = CargoBayPeriod;
        var wingman = _inBay.Dequeue();
        wingman.Inert = false;
        wingman.ArmSpawnTimers(carrierDrop: true);
        wingman.ReleaseHeld(way + (Vector3.Down * EnemyGenerators.CarrierLaunchDownwardSpeed), FlightController.CarrierDropThrottle, reseatWalk: false);
        Log.Info("core", $"career: {wingman.Name} launched from the cargo bay at ({at.X:0},{at.Y:0},{at.Z:0}) after {_elapsed():0.0} s, {_inBay.Count} left in it");
    }

    /// <summary>The wingmen still in the bay stay out of play for the whole flight, for <c>--debug-spectate=enemies</c>. Answers how many.</summary>
    internal int KeepAboard()
    {
        int kept = _inBay.Count;
        _inBay.Clear();
        return kept;
    }

    /// <summary>The hanging plane rides the trapeze as its scripts pose it. When its launch is up it flies off
    /// level, CM01's hand-back with the cut left out. A class hull's falls clear first (<see cref="ZeppelinHooks.Drop"/>).
    /// One moved off it is let go. The drop closes the doors.</summary>
    internal void StepTrapeze(float dt)
    {
        if (_hanging.Count == 0 || Trapeze == null)
        {
            return;
        }

        var (plane, at, carry, drop, t, hang, leave) = _hanging[0];
        // A skip ends the episode under the ride, as a mission intro's skip does. The plane then
        // drops at once from the drop's last pose at the launch's speed.
        bool skipped = _filmed && FilmPlaying?.Invoke() != true;
        bool own = !plane.RemoteOwned;
        if (!skipped && own && (!plane.Held || plane.WorldPosition.DistanceTo(at) >= 1f))
        {
            _hanging.Clear();
            EndFilm();
            StowAfterLaunch();
            return;
        }

        if (_filmed && !_hookOut && !skipped)
        {
            _hookOut = true;
            Log.Info("core", $"career: {plane.Name}'s hook comes out for the ride ({(_world == null ? 0 : SwingHook(_world, true))} definition(s))");
        }

        t = skipped ? hang : t + dt;
        float ride = hang - LaunchDropSeconds;
        if (t < ride)
        {
            carry?.Seek(t);
            _carryCamera?.Seek(t);
        }
        else
        {
            float into = Math.Min(t - ride, LaunchDropSeconds);
            drop?.Seek(into);
            _dropCamera?.Seek(into);
        }

        var hook = Trapeze.GlobalPosition;
        if (own)
        {
            // Without the scripts too: the hull can drift on under the hang.
            plane.PlaceHeld(hook, drop == null ? hook + leave : hook - Trapeze.GlobalBasis.Z);
        }

        // A class hull's trapeze has no drop film, so its plane falls clear of the hull before it flies on.
        float fall = drop == null ? ZeppelinHooks.DropSeconds : 0f;
        var (fallen, velocity) = ZeppelinHooks.Drop(hook, leave, t - hang);
        if (t < hang + fall)
        {
            if (t >= hang && own)
                plane.PlaceHeld(fallen, fallen + leave);
            _hanging[0] = (plane, t >= hang ? fallen : hook, carry, drop, t, hang, leave);
            return;
        }

        _hanging.Clear();
        // Before the placing: the host's restore hands the plane back the pose it held as the film began.
        EndFilm();
        StowAfterLaunch();
        // ponytail: the 71 degree dive snaps level here, where CM01 cuts to its spawn; blend it if the user's eye asks.
        if (own)
        {
            var from = drop == null ? fallen : hook;
            velocity = drop == null ? velocity : leave;
            plane.PlaceHeld(from, from + leave);
            // A person's spawn opens no collision-free window, and an early skip drops the plane beside the first wingman.
            plane.ArmSpawnTimers();
            plane.ReleaseHeld(velocity);
            if (_hooks != null)
                SwingHook(_world!, false);
        }

        Log.Info("core", $"career: {plane.Name} drops from the trapeze at {_elapsed():0.0} s, {(skipped ? "the launch skipped" : Log.Format($"the trapeze falling at {(hook - at).Length() / dt:0} m/s"))}");
        if (_hull != null && _world != null && _hooks == null)
        {
            // A skip can drop the plane while the doors still open, which would fight the close.
            _world.StopWithin(_hull, LaunchDoorsOpen);
            _world.PlayWithin(_hull, LaunchDoorsClose);
            foreach (var part in _world.FindNodes("interior", _hull))
            {
                _world.SetTargetActive(part, false);
            }
        }
    }

    /// <summary>The Pandora's hookup definition, played once: a double-cross plays it at its release, before the
    /// ending. Answers the definitions it started, 0 once played.</summary>
    internal int OpenHook()
    {
        if (_hookOpened)
        {
            return 0;
        }

        _hookOpened = true;
        return _hooks != null ? 0 : _world?.PlayMissionTrigger(OpenForHookup).Count ?? 0;
    }

    /// <summary>The marker on the docking hook, selected for <paramref name="captain"/> once its target pool offers it.
    /// The director asks it on the way home.</summary>
    internal void MarkDock(FlightController? captain)
    {
        if (!_dockMarked && captain?.Targeting.Selection?.Select(DockSite) == true)
        {
            _dockMarked = true;
            Log.Info("core", $"career: the way home marks the docking hook for the captain");
        }
    }

    // Whether a plane of people in play is within metres of at.
    private static bool AnyNear(IReadOnlyList<FlightController> people, Vector3 at, float metres)
    {
        for (int i = 0; i < people.Count; i++)
        {
            if (people[i].InPlay && people[i].WorldPosition.DistanceTo(at) < metres)
            {
                return true;
            }
        }

        return false;
    }

    // The hull whole and stowed, as the mooring mission's own bootstrap leaves it. IA1 loads none of
    // the Pandora's definitions, so its burnt panels, still props and cargo crane otherwise show
    // (cutscenes.md). The broadside's deploy resets shut its hatches. The deploys are admitted
    // (HookupAnimsOf), so a base defence shows the guns coming out as it engages.
    private static void StowHull(AnimRuntime world, Node3D hull, ZeppelinDef def)
    {
        int stowed = world.ApplyAdmittedResetsWithin(hull, def.LeftCannons.Concat(def.RightCannons).Select(c => c.DeployAnim).ToList());
        Log.Info("core", $"career: the gang's {hull.Name} stowed whole, {stowed} of its mooring mission's reset(s) applied");
    }

    // The launch's episode handed back, its camera scripts dropped and the hook retracted.
    private void EndFilm()
    {
        if (!_filmed)
        {
            return;
        }

        _filmed = false;
        _carryCamera = _dropCamera = null;
        EndLaunchFilm?.Invoke();
        if (_world != null)
        {
            SwingHook(_world, false);
        }
    }

    // The launch's plane has left a class hull's crane, so it stows until the hookup opens or a relaunch hangs another.
    private void StowAfterLaunch()
    {
        if (_hook != null)
            _hooks!.Swing(_hook, deploy: false);
    }
}
