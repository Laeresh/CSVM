using System;
using System.Collections.Generic;
using CSVM.Effects;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>
/// The <c>FLYOUT</c> <c>MODEL_ANIMATION</c> of the rounds of the <see cref="ProjectilePool"/> that owns it. Every
/// ordnance round runs its own instance of the weapon's def (<c>he_rocket</c>, <c>sonic</c>, <c>torpedo_trail</c>, …)
/// on the real sequence interpreter. This is the <see cref="ISequenceHost"/> for the event kinds those defs author, all
/// against the round's own model instance. Those are node visibility, from-to tweens and fades, spins, puffers, sounds
/// and sequence calls. The original starts the def at spawn (<c>FUN_005aef40</c> hands weapon <c>+0x110</c> to
/// <c>FUN_004edda0</c>). Its timeline runs on the anim clock alone and is never gated on distance
/// (docs/org/ordnanceTypes.md, "The launch look is the def's timeline").
/// </summary>
internal sealed class FlyoutAnims : ISequenceHost
{
    private readonly Node _pool;
    private readonly AnimProgram? _program;
    private readonly TextureArchive _textures;
    private readonly EffectAmbience _ambience;
    // The pool's sound at a place, and its world effect at one.
    private readonly Action<string, Vector3> _playSound;
    private readonly Action<string, Vector3> _playEffect;
    private readonly List<TrailEmitter> _trailEmitters = new();          // reusable emitters, all states
    // The def each weapon's MODEL_ANIMATION names, resolved once from the world program (misses
    // cached as null and logged once).
    private readonly Dictionary<string, AnimDefinition?> _defs = new();
    // One PufferState per authored PUFFER_STATE event, so every round built from the same event
    // shares the object and TrailEmitter reuse can match on identity.
    private readonly Dictionary<AnimEvent, PufferState> _pufferStates = new();
    private readonly HashSet<string> _logged = new();
    // The world runtime's per-instance opacity path. A round's fade never edits the prototype's
    // shared material, which the pylon-mounted copies also draw with.
    private readonly OpacityWriter _opacityWriter = new();
    // The round whose instance is being advanced, and its pose for anything the dispatch places:
    // the interpreter's host seam carries no round identity, so the caller pins it around Advance.
    private Rig? _running;
    private Vector3 _pos;
    private Basis _basis = Basis.Identity;

    /// <summary>Runs the defs of <paramref name="program"/>, and builds their emitters under <paramref name="pool"/>.
    /// Without a program no round has a def, and a bomb still has its trail.</summary>
    public FlyoutAnims(Node pool, AnimProgram? program, TextureArchive textures, EffectAmbience ambience,
        Action<string, Vector3> playSound, Action<string, Vector3> playEffect)
    {
        _pool = pool;
        _program = program;
        _textures = textures;
        _ambience = ambience;
        _playSound = playSound;
        _playEffect = playEffect;
    }

    Action<EventDispatch>? ISequenceHost.OnEventDispatched => null;

    Func<bool>? ISequenceHost.PendingWait => null;

    /// <summary>Lets the round's emitters go, live smoke decaying where it was left, and drops its motions.</summary>
    public static void Release(Rig rig)
    {
        foreach (var e in rig.Emitters)
            Release(e);
        rig.Emitters.Clear();
        rig.Motions?.Clear();
    }

    /// <summary>Lets one emitter go, its live smoke decaying where it was left.</summary>
    public static void Release(TrailEmitter emitter)
    {
        emitter.Puffer.Stop();
        emitter.InUse = false;
    }

    /// <summary>Starts the <c>MODEL_ANIMATION</c> def of a round that shows <paramref name="model"/>, the way the
    /// original's spawn does. It poses <c>RESET_STATE</c>, adds the initial sequences and fires their t=0 events in the
    /// same call. Null for a weapon without a def.</summary>
    public Rig? Start(WeaponDef weapon, Node3D? model, Vector3 origin, Basis basis)
    {
        if (DefFor(weapon) is not { } def)
            return null;
        var rig = new Rig { Def = def, Inst = new AnimInstance(def, model), Model = model, Weapon = weapon };
        if (model != null)
            IndexRigNodes(rig, model);
        _running = rig;
        _pos = origin;
        _basis = basis;
        try
        {
            if (def.ResetState != null)
            {
                foreach (var ev in def.ResetState.Events)
                    ((ISequenceHost)this).Dispatch(ev, def, model, instant: true, out _);
            }
            foreach (var seq in def.Sequences)
            {
                if (!seq.OnCallOnly)
                    rig.Inst.AddRunner(seq);
            }
            rig.Inst.Advance(this, 0f);
        }
        finally
        {
            _running = null;
        }
        return rig;
    }

    /// <summary>One sim step of the round's def: the interpreter, then the live motions, then every emitter it has
    /// running follows the round's new pose.</summary>
    public void Advance(Rig rig, float dt, Vector3 pos, Basis basis)
    {
        _running = rig;
        _pos = pos;
        _basis = basis;
        try
        {
            rig.Inst.Advance(this, dt);
        }
        finally
        {
            _running = null;
        }
        if (rig.Motions != null)
        {
            for (int i = rig.Motions.Count - 1; i >= 0; i--)
            {
                rig.Motions[i].Tick(dt);
                if (rig.Motions[i].Finished)
                    rig.Motions.RemoveAt(i);
            }
        }
        foreach (var e in rig.Emitters)
            e.Puffer.Emit(pos, basis, dt);
    }

    /// <summary>Poses a fresh body at its def's <c>RESET_STATE</c>, the pose before any spawn starts the def. A mounted
    /// round then hides the nodes only the flight turns on (the flare's star, the torpedo's wings). The caller owns the
    /// root's visibility. Other event kinds are skipped.</summary>
    public void PoseAtResetState(Node3D body, WeaponDef weapon)
    {
        if (DefFor(weapon) is not { ResetState: { } reset } def)
            return;
        var rig = new Rig { Def = def };
        IndexRigNodes(rig, body);
        foreach (var ev in reset.Events)
        {
            if (!ApplyNodeState(rig, def, ev))
                Unsupported(def, ev.Kind);
        }
    }

    /// <summary>A bomb's trail emitter, lent as a def's is and homed at the release point. Null where this chapter has
    /// no texture for it.</summary>
    public TrailEmitter? BombTrail(Vector3 origin, Basis basis)
    {
        var emitter = _trailEmitters.Find(e => !e.InUse && e.State == GlidebombModel.Trail && e.Puffer.LiveCount == 0);
        if (emitter == null)
        {
            if (Puffer.Create(GlidebombModel.Trail, _textures, sustained: true, ambience: _ambience) is not { } puffer)
                return null;
            _pool.AddChild(puffer);
            emitter = new TrailEmitter { Puffer = puffer, State = GlidebombModel.Trail };
            _trailEmitters.Add(emitter);
        }
        emitter.InUse = true;
        emitter.Puffer.Emit(origin, basis, 0f);
        return emitter;
    }

    bool ISequenceHost.EvaluateCondition(AnimData? condition, AnimDefinition def, Node3D? anchor) => false;

    bool ISequenceHost.Dispatch(AnimEvent ev, AnimDefinition def, Node3D? anchor, bool instant, out float duration)
    {
        duration = 0f;
        if (_running is not { } rig)
            return true;
        switch (ev.Kind)
        {
            case "ObjectActiveState":
            case "ObjectScaleState":
                ApplyNodeState(rig, def, ev);
                return true;

            case "ObjectMotionFromTo":
                {
                    float runTime = ev.Data.Num("run_time") ?? 0f;
                    if (TargetOf(rig, def, ev) is { } tweened && FlyoutTween.Create(tweened, ev.Data, runTime) is { } tween)
                    {
                        if (instant || runTime <= 0f)
                            tween.Seek(runTime);
                        else
                            AddMotion(rig, tween);
                    }
                    duration = instant ? 0f : runTime;
                    return true;
                }

            case "ObjectOpacityFromTo":
                {
                    // A literal lerp of the two opacity numbers, the endpoint state flags unread,
                    // as the world runtime's own dispatch does.
                    float runTime = ev.Data.Num("run_time") ?? 0f;
                    if (ev.Data.Obj("opacity_from")?.Num("opacity") is not { } from
                        || ev.Data.Obj("opacity_to")?.Num("opacity") is not { } to)
                    {
                        Unsupported(def, ev.Kind);
                        return true;
                    }
                    if (TargetOf(rig, def, ev) is { } faded)
                    {
                        var fade = new FlyoutFade(_opacityWriter, faded, from, to, runTime);
                        if (instant || runTime <= 0f)
                            fade.Seek(runTime);
                        else
                            AddMotion(rig, fade);
                    }
                    duration = instant ? 0f : runTime;
                    return true;
                }

            case "ObjectMotion":
                {
                    // Only the steady spin is a flyout's business; the ballistic forms belong to
                    // debris and would need the full motion runtime.
                    if (ev.Data.Obj("xyz_rotation") is not { } spin || ev.Data.Has("translation")
                        || ev.Data.Has("translation_range") || ev.Data.Has("scale"))
                    {
                        Unsupported(def, ev.Kind);
                        return true;
                    }
                    var rate = spin.Vec3("initial");
                    float runTime = ev.Data.Num("run_time") ?? 0f;
                    if (rate.IsZeroApprox() || TargetOf(rig, def, ev) is not { } spun)
                        return true;
                    if (spun == rig.Model)
                    {
                        // The root's roll rides the flight pose, which is rewritten every frame.
                        rig.RollRate = rate.Z;
                    }
                    else if (!HasSpinOn(rig, spun, rate, runTime))
                    {
                        var motion = new SpinMotion(spun, rate, runTime);
                        if (instant)
                            motion.Seek(0f);
                        else
                            AddMotion(rig, motion);
                    }
                    duration = instant ? 0f : runTime;
                    return true;
                }

            case "PufferState":
                if ((ev.Data.Num("active_state") ?? 0f) > 0f)
                    AcquireEmitter(rig, PufferStateFor(rig.Def, ev));
                else if (ev.Data.Str("name") is { } stopped)
                    StopEmitter(rig, stopped);
                return true;

            case "Sound":
                if (!instant && ev.Data.Str("name") is { } sound)
                    _playSound(sound, _pos);
                return true;

            case "CallSequence":
                if (ev.Data.Str("name") is { } called)
                    rig.Inst.CallSequence(called);
                return true;

            case "StopSequence":
                if (ev.Data.Str("name") is { } halted)
                    rig.Inst.StopSequence(halted);
                return true;

            case "CallAnimation":
                // A world effect the def calls at the round; placed where the round is now.
                if (!instant && ev.Data.Str("name") is { } effect)
                    _playEffect(effect, _pos);
                return true;

            case "Loop":
            case "If":
            case "Elseif":
            case "Else":
            case "Endif":
                return false;

            default:
                Unsupported(def, ev.Kind);
                return true;
        }
    }

    // The two node-state kinds every shipped FLYOUT def's RESET_STATE is made of. False for any
    // other kind, which the caller decides what to do with.
    private static bool ApplyNodeState(Rig rig, AnimDefinition def, AnimEvent ev)
    {
        switch (ev.Kind)
        {
            case "ObjectActiveState":
                if (TargetOf(rig, def, ev) is { } shown)
                    shown.Visible = ev.Data.Bool("state");
                return true;

            case "ObjectScaleState":
                if (TargetOf(rig, def, ev) is { } scaled)
                {
                    var held = scaled.Transform;
                    scaled.Transform = new Transform3D(
                        held.Basis.Orthonormalized().Scaled(AnimRuntime.NonSingularScale(ev.Data.Vec3("state"))),
                        held.Origin);
                }
                return true;

            default:
                return false;
        }
    }

    private static void IndexRigNodes(Rig rig, Node3D node)
    {
        if (node.HasMeta(BuiltNode.IndexMeta))
            rig.ByIndex.TryAdd(node.GetMeta(BuiltNode.IndexMeta).AsInt32(), node);
        if (node.HasMeta(BuiltNode.NameMeta))
            rig.ByName.TryAdd(node.GetMeta(BuiltNode.NameMeta).AsString(), node);
        for (int i = 0, count = node.GetChildCount(); i < count; i++)
        {
            if (node.GetChild(i) is Node3D child3d)
                IndexRigNodes(rig, child3d);
        }
    }

    // The event's target inside this round's model: the def's symbol table binds the name to a
    // gamez index first, the original name second. Null when the model lacks it (or is absent).
    private static Node3D? TargetOf(Rig rig, AnimDefinition def, AnimEvent ev)
    {
        if ((ev.Data.Str("node") ?? ev.Data.Str("name")) is not { } name)
            return null;
        if (def.NodeRefs.TryGetValue(name, out int index) && rig.ByIndex.TryGetValue(index, out var bound))
            return bound;
        return rig.ByName.TryGetValue(name, out var named) ? named : null;
    }

    private static void StopEmitter(Rig rig, string name)
    {
        for (int i = rig.Emitters.Count - 1; i >= 0; i--)
        {
            var e = rig.Emitters[i];
            if (!string.Equals(e.State.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            e.Puffer.Stop();
            e.InUse = false;
            rig.Emitters.RemoveAt(i);
        }
    }

    // A later motion on the same node and channel replaces the earlier one, the runtime's own
    // eviction rule. ⚠ Keep the channel in the test: the flare's star scales and fades at once.
    private static void AddMotion(Rig rig, IAnimMotion motion)
    {
        rig.Motions ??= new List<IAnimMotion>();
        for (int i = rig.Motions.Count - 1; i >= 0; i--)
        {
            if (rig.Motions[i].Target == motion.Target && rig.Motions[i].Channel == motion.Channel)
                rig.Motions.RemoveAt(i);
        }
        rig.Motions.Add(motion);
    }

    private static bool HasSpinOn(Rig rig, Node3D target, Vector3 rate, float runTime)
    {
        if (rig.Motions == null)
            return false;
        foreach (var m in rig.Motions)
        {
            if (m is SpinMotion spin && spin.Target == target && spin.Matches(rate, runTime))
                return true;
        }
        return false;
    }

    private AnimDefinition? DefFor(WeaponDef weapon)
    {
        if (_program == null || weapon.Flyout?.ModelAnimation is not { } animName)
            return null;
        if (_defs.TryGetValue(animName, out var def))
            return def;
        foreach (var candidate in _program.ByAnimName(animName))
        {
            def = candidate;
            break;
        }
        _defs[animName] = def;
        if (def != null)
            Log.Info("weapons", $"flyout anim '{animName}' ({weapon.Id}): {def.Sequences.Count} sequence(s), reset {(def.ResetState?.Events.Count ?? 0)} event(s)");
        else
            Log.Info("weapons", $"flyout anim '{animName}' ({weapon.Id}): not in the anim program, no trail");
        return def;
    }

    private PufferState PufferStateFor(AnimDefinition def, AnimEvent ev)
    {
        if (!_pufferStates.TryGetValue(ev, out var state))
        {
            state = PufferState.FromAnimEvent(ev.Data, def.AnimName ?? def.Name);
            _pufferStates[ev] = state;
        }
        return state;
    }

    // Lends the round an emitter for one authored PUFFER_STATE, reused from an earlier round's
    // once its smoke has decayed, else freshly built; homed at the round's current pose.
    private void AcquireEmitter(Rig rig, PufferState state)
    {
        TrailEmitter? emitter = null;
        foreach (var e in _trailEmitters)
        {
            if (!e.InUse && e.State == state && e.Puffer.LiveCount == 0)
            {
                emitter = e;
                break;
            }
        }
        if (emitter == null)
        {
            var puffer = Puffer.Create(state, _textures, sustained: true, ambience: _ambience);
            if (puffer == null)
            {
                if (_logged.Add("trail:" + state.Name))
                    Log.Info("weapons", $"flyout puffer '{state.Name}' ({rig.Weapon.Id}) has no textures in this chapter, skipped");
                return;
            }
            _pool.AddChild(puffer);
            emitter = new TrailEmitter { Puffer = puffer, State = state };
            _trailEmitters.Add(emitter);
        }
        emitter.InUse = true;
        emitter.Puffer.Emit(_pos, _basis, 0f);
        rig.Emitters.Add(emitter);
    }

    private void Unsupported(AnimDefinition def, string kind)
    {
        if (_logged.Add(def.AnimName + ":" + kind))
            Log.Info("weapons", $"flyout anim '{def.AnimName}': {kind} is not run on a round, event skipped");
    }

    /// <summary>One round's running def: the instance and the model's nodes, by gamez index and by name. It also holds
    /// the emitters that are on, the tweens and the spins.</summary>
    internal sealed class Rig
    {
        public readonly Dictionary<int, Node3D> ByIndex = new();
        public readonly Dictionary<string, Node3D> ByName = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<TrailEmitter> Emitters = new();
        public AnimDefinition Def = null!;
        public AnimInstance Inst = null!;
        public WeaponDef Weapon = null!;
        public Node3D? Model;   // the round's body; null for a def that runs without one
        public float RollRate;   // rad/s about the nose axis (the sonic spinner); 0 = no roll
        public List<IAnimMotion>? Motions;
    }

    /// <summary>One reusable trail emitter: a puffer built for one authored <c>PUFFER_STATE</c>, lent to one live round
    /// at a time.</summary>
    internal sealed class TrailEmitter
    {
        public Puffer Puffer = null!;
        public PufferState State = null!;
        public bool InUse;
    }

    // An OBJECT_OPACITY_FROM_TO on a flyout node: OpacityFade's rule without the world runtime. It
    // drives the opacity channel, so it runs beside a transform tween on the same node.
    private sealed class FlyoutFade : IAnimMotion
    {
        private readonly OpacityWriter _writer;
        private readonly float _from, _to, _runTime;
        private float _t;

        public FlyoutFade(OpacityWriter writer, Node3D target, float from, float to, float runTime)
        {
            _writer = writer;
            Target = target;
            _from = from;
            _to = to;
            _runTime = Mathf.Max(runTime, 0f);
            Seek(0f);
        }

        public Node3D Target { get; }

        public (AnimDefinition Def, Node3D? Anchor) Owner { get; set; }

        public MotionChannel Channel => MotionChannel.Opacity;

        public bool Finished => _t >= _runTime;

        public void Tick(float dt) => Seek(_t + dt);

        public void Seek(float t)
        {
            _t = t;
            float u = _runTime <= 0f ? 1f : Mathf.Clamp(t / _runTime, 0f, 1f);
            _writer.Apply(Target, Mathf.Lerp(_from, _to, u));
        }
    }

    // An OBJECT_MOTION_FROM_TO on a flyout node: FromToMotion's rule without the world runtime.
    // Channels are absolute poses in the parent frame; an absent channel holds the live value.
    private sealed class FlyoutTween : IAnimMotion
    {
        private Basis _heldRot;
        private Vector3 _heldEuler, _heldScale, _heldOrigin;
        private Vector3? _tFrom, _tTo, _rFrom, _rTo, _sFrom, _sTo;
        private float _t, _runTime;

        public Node3D Target { get; private init; } = null!;

        public (AnimDefinition Def, Node3D? Anchor) Owner { get; set; }

        public bool Finished => _t >= _runTime;

        public static FlyoutTween? Create(Node3D target, AnimData data, float runTime)
        {
            var held = target.Transform;
            var rot = held.Basis.Orthonormalized();
            var m = new FlyoutTween
            {
                Target = target,
                _heldRot = rot,
                _heldEuler = rot.GetEuler(EulerOrder.Yxz),
                _heldScale = held.Basis.Scale,
                _heldOrigin = held.Origin,
                _runTime = Mathf.Max(runTime, 0f),
            };
            (m._tFrom, m._tTo) = Channel(data, "translate");
            (m._rFrom, m._rTo) = Channel(data, "rotate");
            (m._sFrom, m._sTo) = Channel(data, "scale");
            return m._tTo != null || m._rTo != null || m._sTo != null ? m : null;
        }

        public void Tick(float dt) => Seek(_t + dt);

        public void Seek(float t)
        {
            _t = t;
            float u = _runTime <= 0f ? 1f : Mathf.Clamp(t / _runTime, 0f, 1f);
            var origin = _tTo is { } tTo ? (_tFrom ?? _heldOrigin).Lerp(tTo, u) : _heldOrigin;
            var rot = _rTo is { } rTo
                ? Basis.FromEuler((_rFrom ?? _heldEuler).Lerp(rTo, u), EulerOrder.Yxz) : _heldRot;
            var scale = _sTo is { } sTo ? (_sFrom ?? _heldScale).Lerp(sTo, u) : _heldScale;
            Target.Transform = new Transform3D(rot.Scaled(AnimRuntime.NonSingularScale(scale)), origin);
        }

        private static (Vector3?, Vector3?) Channel(AnimData data, string name)
        {
            var ch = data.Obj(name);
            if (ch == null)
                return (null, null);
            return (ch.Has("from") ? ch.Vec3("from") : null, ch.Has("to") ? ch.Vec3("to") : null);
        }
    }
}
