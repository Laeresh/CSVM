using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The shell casings a gun ejects, for the <see cref="ProjectilePool"/> that owns them. Each shot throws the
/// chapter gamez's <c>gunshell</c>, whose child <c>g1</c> carries the shell's mesh. It flies its def's own
/// <c>OBJECT_MOTION</c>: LOCAL gravity, a ranged ballistic launch and a forward tumble over <c>RUN_TIME</c>.</summary>
internal sealed class GunCasings
{
    // One pooled instance per shot, so sustained fire never drops an ejection. A shared anchor under
    // AnimRuntime's already-live gate would swallow all but one per RUN_TIME.
    private const int MaxCasings = 128;

    // TUNE: Enhanced's casings, with a little light of their own so that they still glint at night.
    private static readonly StandardMaterial3D Brass = new()
    {
        AlbedoColor = new Color(0.86f, 0.6f, 0.24f),
        Metallic = 0.75f,
        Roughness = 0.32f,
        EmissionEnabled = true,
        Emission = new Color(0.86f, 0.6f, 0.24f),
        EmissionEnergyMultiplier = 0.12f,
    };

    private readonly GameZ? _gamez;
    private readonly SceneBuilder? _scene;
    private readonly AnimProgram? _program;
    private readonly RandomNumberGenerator _rng;

    // Pooled and reused once a casing expires.
    private readonly List<Slot> _casings = new();
    private Node3D _models = null!;  // container for the pooled instances
    private Spec? _spec;             // the gunshell OBJECT_MOTION, resolved once
    private bool _specResolved;
    private GameZNode? _proto;       // the gunshell gamez prototype, resolved once
    private bool _protoResolved;
    private bool _logged;

    public GunCasings(GameZ? gamez, SceneBuilder? scene, AnimProgram? program, RandomNumberGenerator rng)
    {
        _gamez = gamez;
        _scene = scene;
        _program = program;
        _rng = rng;
    }

    /// <summary>The container of the pooled instances, made here for the pool to add as a child.</summary>
    public Node3D Build() => _models = new Node3D { Name = "casings" };

    /// <summary>Ejects one shell casing at <paramref name="root"/> in the muzzle's frame: a pooled instance of the
    /// <c>gunshell</c> prototype, launched with its def's own <c>OBJECT_MOTION</c>. Each casing rides its own transient
    /// node, so sustained fire ejects at gun rate. No-op without a world scene or anim program.</summary>
    public void Eject(Transform3D muzzle, Vector3 root)
    {
        var spec = ResolveSpec();
        if (spec == null)
            return;
        var slot = Acquire();
        if (slot != null)
        {
            // Direction is drawn in the MUZZLE's frame, not the world's, so a rolling plane throws
            // its brass out sideways rather than at the ground.
            slot.Basis = muzzle.Basis.Orthonormalized();
            slot.Start = muzzle.Origin + (slot.Basis * root);
            var dir = MotionRuntime.RangeLaunchDirection(
                RandRange(spec.XzMin, spec.XzMax), RandRange(spec.YMin, spec.YMax));
            // The tumble turns about THIS draw's horizontal perpendicular, in the same muzzle frame
            // the direction was drawn in, MotionRuntime.TumbleAxis, so the two cannot drift.
            slot.TumbleAxis = MotionRuntime.TumbleAxis(dir);
            slot.V0 = slot.Basis * (dir * RandRange(spec.SpeedMin, spec.SpeedMax));
            slot.Age = 0f;
            slot.InUse = true;
            slot.Node.Visible = true;
            slot.Node.GlobalTransform = new Transform3D(slot.Basis, slot.Start);
            Polish(slot);
        }
    }

    /// <summary>One sim step of every live casing, which is hidden once its run is over.</summary>
    public void Age(float dt)
    {
        var spec = _spec;
        if (spec == null)
            return;
        foreach (var c in _casings)
        {
            if (!c.InUse)
                continue;
            c.Age += dt;
            if (c.Age >= spec.RunTime)
            {
                c.InUse = false;
                c.Node.Visible = false;
                continue;
            }
            // Closed-form ballistic + tumble, exactly MotionRuntime's Seek: origin = start + v0·t
            // + ½·g·t². The euler tumble turns about the draw's own horizontal perpendicular, composed
            // onto the muzzle frame it was launched in.
            float t = c.Age;
            var origin = c.Start + c.V0 * t + new Vector3(0f, 0.5f * spec.Gravity * t * t, 0f);
            var basis = c.Basis * Basis.FromEuler(
                c.TumbleAxis * MotionRuntime.TumbleAngle(spec.TumbleRate, spec.TumbleAccel, t),
                EulerOrder.Yxz);
            c.Node.GlobalTransform = new Transform3D(basis, origin);
        }
    }

    /// <summary>Hides every casing and frees its slot.</summary>
    public void Clear()
    {
        foreach (var c in _casings)
        {
            c.InUse = false;
            c.Node.Visible = false;
        }
    }

    // Brass under Enhanced, where the data's casing is a dull textured stick. A model pack's keeps its own look.
    private static void Polish(Slot slot)
    {
        if (slot.Modelled || slot.Polished == GraphicsMode.Enhanced)
            return;
        slot.Polished = GraphicsMode.Enhanced;
        foreach (var part in slot.Node.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            part.MaterialOverride = slot.Polished ? Brass : null;
    }

    private float RandRange(float a, float b) => a + _rng.Randf() * (b - a);

    // A free (or freshly built) pooled casing instance, or null when the pool is at cap
    // or the chapter gamez lacks the `gunshell` prototype.
    private Slot? Acquire()
    {
        foreach (var c in _casings)
        {
            if (!c.InUse)
                return c;
        }
        if (_casings.Count >= MaxCasings)
            return null;
        if (!_protoResolved)
        {
            _protoResolved = true;
            _proto = _gamez!.FindByName("gunshell");
            if (_proto == null)
                Log.Info("weapons", $"gun casing 'gunshell' absent from this chapter gamez, no ejection");
        }
        if (_proto == null)
            return null;
        int replacedBefore = _scene!.ReplacedMeshCount;
        var inst = _scene.BuildSubtree(_proto, skip: null, collisionSkip: _ => true);
        if (inst == null)
            return null;
        _models.AddChild(inst);
        inst.Visible = false;
        // Verification breadcrumb (once): confirms the prototype's child mesh actually instanced,
        // the root itself is meshless (model_index -1); the shell rides one level below.
        if (!_logged)
        {
            _logged = true;
            Log.Info("weapons", $"gun casing 'gunshell' instanced: {ProjectilePool.CountMeshes(inst)} mesh(es), {_scene.ReplacedMeshCount - replacedBefore} from the model pack");
        }
        var slot = new Slot { Node = inst, Modelled = _scene.ReplacedMeshCount > replacedBefore };
        _casings.Add(slot);
        // Verification breadcrumb (once): sustained fire keeps this many casings alive at once,
        // per-shot pooled anchors, so nothing is dropped by a shared-anchor already-live gate.
        if (_casings.Count == 12)
            Log.Info("weapons", $"gun casings: 12 live simultaneously (gun-rate ejection, no shared-anchor gate)");
        return slot;
    }

    // Resolves the gunshell def's OBJECT_MOTION out of the anim program, once: gravity, the ranged
    // launch, the tumble and the run time. The tumble's `Time` is a RATE (the MotionRuntime decode),
    // 20.94 rad/s about the launch's own perpendicular. That is 0.06–0.17 long at gunshell's −75…−85°
    // of elevation, so the casing turns at 1.3–3.6 rad/s. Null without a program or the def; the miss
    // is cached and logged once.
    private Spec? ResolveSpec()
    {
        if (_specResolved)
            return _spec;
        _specResolved = true;
        if (_program == null || _gamez == null || _scene == null)
            return null;
        foreach (var def in _program.ByAnimName("gunshell"))
        {
            foreach (var seq in def.Sequences)
            {
                foreach (var ev in seq.Events)
                {
                    if (ev.Kind != "ObjectMotion" || ev.Data.Obj("translation_range") is not { } range)
                        continue;
                    float runTime = ev.Data.Num("run_time") ?? 2f;
                    var fwd = ev.Data.Obj("forward_rotation")?.Obj("Time");
                    _spec = new Spec
                    {
                        Gravity = ev.Data.Obj("gravity")?.Num("value") ?? 0f,
                        XzMin = range.Obj("xz")?.Num("min") ?? 0f,
                        XzMax = range.Obj("xz")?.Num("max") ?? 0f,
                        YMin = range.Obj("y")?.Num("min") ?? 0f,
                        YMax = range.Obj("y")?.Num("max") ?? 0f,
                        SpeedMin = range.Obj("initial")?.Num("min") ?? 0f,
                        SpeedMax = range.Obj("initial")?.Num("max") ?? 0f,
                        RunTime = runTime,
                        TumbleRate = fwd?.Num("initial") ?? 0f,
                        TumbleAccel = fwd?.Num("delta") ?? 0f,
                    };
                    Log.Info("weapons", $"gun casing spec: gravity {_spec.Gravity}, azimuth [{_spec.XzMin},{_spec.XzMax}]deg, elevation [{_spec.YMin},{_spec.YMax}]deg, speed [{_spec.SpeedMin},{_spec.SpeedMax}] m/s, tumble {_spec.TumbleRate:0.##} rad/s (+{_spec.TumbleAccel:0.##} rad/s²) over {runTime} s");
                    return _spec;
                }
            }
        }
        Log.Info("weapons", $"gun casing 'gunshell' def not in the anim program, no ejection");
        return null;
    }

    // The gunshell def's OBJECT_MOTION, read once from the anim program: the authored
    // ranged ballistic launch + tumble every ejected casing flies.
    private sealed class Spec
    {
        public float Gravity;     // m/s², negative (LOCAL -3.0)
        public float XzMin, XzMax; // launch AZIMUTH range, degrees (translation_range)
        public float YMin, YMax;   // launch ELEVATION range, degrees (negative = downward)
        public float SpeedMin, SpeedMax; // launch speed range, m/s (translation_range.initial)
        public float RunTime;     // s the casing lives
        public float TumbleRate, TumbleAccel;  // forward_rotation.Time, rad/s and rad/s²
    }

    // One pooled casing: a gunshell subtree instance lent to one ejection at a time.
    private sealed class Slot
    {
        public Node3D Node = null!;
        public Vector3 Start;   // launch position (world)
        public Vector3 V0;      // launch velocity (world), m/s
        public Basis Basis;     // launch orientation (the muzzle frame the direction was drawn in)
        public Vector3 TumbleAxis;  // this draw's own perpendicular, MotionRuntime.TumbleAxis
        public float Age;
        public bool InUse;
        public bool Modelled;   // a model pack drew it, so it keeps that look under Enhanced
        public bool Polished;   // it wears Enhanced's brass now
    }
}
