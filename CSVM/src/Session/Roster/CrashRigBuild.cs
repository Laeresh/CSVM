using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>One per-plane crash rig, mid-build. The four steps are the build's own natural
/// joints: template stage, wreck subtree, runtime bind and emitter pre-warm. Each ends on a
/// state only a later step here reads, so a caller may run them on four frames or on one.
/// ⚠ A rig is unreachable until <see cref="Finish"/> has returned: nothing here half-binds the
/// controller, and <c>CrashRig.Bind</c> stays one call in the third step. A holder that lets an
/// aircraft be shot at while its rig is open owes it a forcing call on the damage path.</summary>
public sealed class CrashRigBuild
{
    // Emitters per pre-warm step. A rig names about two hundred, which is 55 to 112 ms if they
    // land together. The phase therefore repeats like StageSlots rather than building them all at once.
    // A def is never split, so a step builds this many or the rest of the def it was inside.
    private const int PrewarmBudget = 12;

    private readonly CrashRigFactory _factory;
    private readonly FlightController _controller;
    private readonly PlaneBuilder _planeBuilder;
    private readonly string _planeName;
    private readonly GameZ _gamez;
    private readonly SceneBuilder _worldScene;
    private readonly TextureArchive _textures;
    private readonly AnimProgram _crashProgram;
    private readonly bool _verbose;
    private readonly WorldSounds? _worldSounds;
    private readonly GameZ? _planesGamez;
    private readonly int _crashSeed;
    private readonly List<(Node3D, Node3D?, Transform3D, bool)> _restStates = new();

    private Phase _phase;
    private int _slot;
    private int _depth;
    private Node3D? _crashRoot;
    private SurfaceDefTable? _crashDefs;
    private string? _destroyAnim;
    private IReadOnlyList<string>? _rootNames;
    private List<string>? _bothKindsRoots;
    private int _effectRoots;
    private int _slot0Roots;
    private GameZ? _altGamez;
    private SceneBuilder? _altScene;
    private AnimRuntime? _crashRuntime;
    private int _warmAt;
    private int _warmSteps;
    private double _warmMs;
    private EmitterPrewarm _warmed;

    internal CrashRigBuild(CrashRigFactory factory, FlightController controller,
        PlaneBuilder planeBuilder, string planeName, GameZ gamez, SceneBuilder worldScene,
        TextureArchive textures, AnimProgram crashProgram, bool verbose,
        WorldSounds? worldSounds, GameZ? planesGamez)
    {
        _factory = factory;
        _controller = controller;
        _planeBuilder = planeBuilder;
        _planeName = planeName;
        _gamez = gamez;
        _worldScene = worldScene;
        _textures = textures;
        _crashProgram = crashProgram;
        _verbose = verbose;
        _worldSounds = worldSounds;
        _planesGamez = planesGamez;
        _crashSeed = Rng.NewIntSeed(Rng.Crash);
    }

    // The build's own joints. Staging repeats, one authored pool slot a step, because only that phase
    // has a data-driven size. An airframe with a dozen slots would otherwise put the whole stage on one
    // frame.
    private enum Phase
    {
        Prepare,
        StageSlots,
        Wreck,
        Bind,
        Prewarm,
        Complete,
    }

    /// <summary>Whether the rig is bound and pre-warmed, i.e. nothing is left to step.</summary>
    public bool Done => _phase == Phase.Complete;

    // The original's vehicle named `player`: a person's aeroplane on the machine that flies it.
    // Everyone else's, another person's included, dies by its airframe's own defs and is heard
    // from them (docs/org/vehicleDamage.md "A remote player's aircraft").
    private bool OwnShip => _controller.IsHumanPiloted && !_controller.RemoteOwned;

    /// <summary>Carries out the next step and answers <see cref="Done"/>. Idempotent once
    /// complete, so a forcing caller racing a pump cannot build the rig twice.</summary>
    public bool Step()
    {
        // Every phase advances BEFORE its work runs: a step that re-entered this build would
        // otherwise repeat itself rather than carry on from the next one.
        switch (_phase)
        {
            case Phase.Prepare:
                _phase = Phase.StageSlots;
                Prepare();
                break;
            case Phase.StageSlots:
                if (_slot >= _depth)
                {
                    _phase = Phase.Wreck;
                    break;
                }
                int slot = _slot++;
                if (_slot >= _depth)
                    _phase = Phase.Wreck;
                StageOneSlot(slot);
                break;
            case Phase.Wreck:
                _phase = Phase.Bind;
                BuildWreck();
                break;
            case Phase.Bind:
                _phase = Phase.Prewarm;
                BindRuntime();
                break;
            case Phase.Prewarm:
                if (PrewarmSome())
                {
                    _phase = Phase.Complete;
                    ReportPrewarm();
                }

                break;
            default:
                break;
        }
        return Done;
    }

    /// <summary>Runs every remaining step in place. The whole build for a caller with no frame
    /// budget, and the forcing call for a holder whose aircraft needs its rig now.</summary>
    public void Finish()
    {
        while (!Done)
        {
            Step();
        }
    }

    // Every template root either rig kind stages, for the pool-config drift check alone. Derived
    // the same way the live one is, so a root this rig does not stage still counts as known.
    private static List<string> BothRigKindsStageRoots(AnimProgram program, GameZ gamez,
        FlightController controller, string planeName, GameZ? altGamez)
    {
        var both = new List<string>();
        foreach (bool ownShip in new[] { true, false })
        {
            var defs = EffectCatalogue.CrashDefTableFor(program, ownShip, planeName);
            var destroy = EffectCatalogue.DestroyAnimFor(ownShip, planeName);
            if (destroy != null && program.ByAnimName(destroy).Count == 0)
                destroy = null;
            foreach (var r in CrashRigFactory.CrashStageRootNames(program, gamez, controller, defs, destroy, altGamez,
                         ownShip: ownShip))
                if (!both.Contains(r))
                    both.Add(r);
        }
        return both;
    }

    // The crash runtime also carries the damage-stage menu, so a part crossing an injure_anims
    // threshold plays its authored def. This is phase 2 of a setup split across two files. Phase 1,
    // HumanFlightAdapter.BuildDamageVisuals, runs for every rig, and this half only where a crash
    // runtime exists.
    // ⚠ The runtime comes in rather than off the controller. A deferred rig is still armed while this
    // runs, and the property that answers for it forces the build it is part of.
    private static void WireDamageStages(FlightController controller, AnimRuntime rigRuntime,
        AnimProgram crashProgram)
    {
        if (controller.Presentation.Visuals is not { } visuals)
            return;
        var planeModel = controller.PlaneModel;
        // This closure also arbitrates node ownership against other per-frame systems:
        // add a future contested case here by name, not as a generic scan.
        visuals.DamageEffectSink = anim =>
        {
            // applyReset:false as the crash trigger does, a reset would re-pose nodes
            // the damage state owns, not just the effect's.
            int started = rigRuntime.Play(anim, planeModel, applyReset: false).Count;
            // ⚠ started is instances, not emitters, PufferState events dispatch on the
            // runtime's next tick, so sample the puffer count later, not off this delta.
            // Keep it at Debug: it runs inside the contact tick (docs/verification.md PERF-35).
            Log.Debug("anim", $"damage stage anim={anim} started={started} rig_puffers_total={rigRuntime.PuffersBuilt}");
            // player_fuelleak's ELSE branch deactivates wing_flare2 for the rest of the leak, and the def
            // never re-activates it. Hand that lamp to the leak, so WingLightBlinker's 1.5 s cycle stops
            // re-asserting the blink over it.
            if (anim.Equals("player_fuelleak", StringComparison.OrdinalIgnoreCase))
                controller.Presentation.WingLights?.Suspend("wing_flare2");
        };
        // ⚠ The stop must cover the CALL closure, not the played roots alone, or a
        // called-onto instance never gets its NODE_ACTIVE exit. Derived from the program
        // so no hand list can rot.
        var stageClosure = new List<string>();
        foreach (var d in crashProgram.Subset(EffectCatalogue.DamageStageAnims).Defs)
        {
            var n = d.AnimName ?? d.Name;
            if (!string.IsNullOrEmpty(n) && !stageClosure.Contains(n))
                stageClosure.Add(n);
        }
        visuals.DamageEffectStop = () =>
        {
            foreach (var n in stageClosure)
                rigRuntime.Stop(n);
        };
        // The retraction a repair makes stops one stage's own closure, leaving the rest
        // live. Same derivation as above, per stage, since the whole-menu stop cannot
        // express it.
        visuals.DamageEffectStopOne = stage =>
        {
            foreach (var d in crashProgram.Subset(stage).Defs)
                if ((d.AnimName ?? d.Name) is { Length: > 0 } n)
                    rigRuntime.Stop(n);
        };
    }

    // ⚠ The cockpit interior's root is left out. The cockpit pass moves it into a world of its own
    // after this snapshot. Re-homed to the airframe by a respawn, it draws at the aircraft's
    // origin. Its descendants keep their entries.
    private static void CollectRestStates(Node3D node, List<(Node3D, Node3D?, Transform3D, bool)> into,
        Node3D? interior = null)
    {
        if (!ReferenceEquals(node, interior))
            into.Add((node, node.GetParent() as Node3D, node.Transform, node.Visible));
        foreach (var child in node.GetChildren())
            if (child is Node3D c)
            {
                CollectRestStates(c, into, interior);
            }
    }

    // The child of every OBJECT_ADD_CHILD a bound def authors. That is the eject's `cpilot`, stood
    // up on the seat's `pilot_pos` and taken down only once its SI script completes.
    private static HashSet<string> AdoptedChildNames(AnimProgram bound)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in bound.Defs)
            foreach (var seq in def.Sequences)
                foreach (var ev in seq.Events)
                    if (ev.Kind == "ObjectAddChild" && ev.Data.Str("child") is { } child)
                        names.Add(child);
        return names;
    }

    // Every staged copy under the rig carrying one of those names. A copy's own subtree is not
    // searched further, since its joints are collected with it.
    private static List<Node3D> AdoptedTemplates(Node3D root, HashSet<string> names)
    {
        var found = new List<Node3D>();
        if (names.Count == 0)
            return found;
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            foreach (var child in queue.Dequeue().GetChildren())
            {
                string name = child.HasMeta(BuiltNode.NameMeta)
                    ? child.GetMeta(BuiltNode.NameMeta).AsString()
                    : child.Name.ToString();
                if (child is Node3D n3d && names.Contains(name))
                    found.Add(n3d);
                else
                    queue.Enqueue(child);
            }
        }
        return found;
    }

    private void Prepare()
    {
        // The crash root: the def's `player` anim-root anchor, in the plane model's frame. The wreck is
        // built relative to the plane root, so it lands at the plane. Effect templates position by AT_NODE
        // global, so this transform doesn't affect them.
        var crashRoot = new Node3D { Name = "player" };
        crashRoot.SetMeta(BuiltNode.NameMeta, "player");
        if (_controller.PlaneModel != null)
            crashRoot.Transform = _controller.PlaneModel.Transform;
        _crashRoot = crashRoot;

        // The family this plane's crash indexes: player_crash_* for an own ship, ai_crash_* for
        // every other plane, the original's own vehicle split (EffectCatalogue.CrashDefTableFor).
        // Built before the stage derivation, because the root closure is over THIS family's defs.
        _crashDefs = EffectCatalogue.CrashDefTableFor(_crashProgram, OwnShip, _planeName);

        // The other slot on the death path (org/vehicleDamage.md): the self-named destroy def,
        // played when health reaches zero while the *_crash_* family waits for ground contact.
        _destroyAnim = EffectCatalogue.DestroyAnimFor(OwnShip, _planeName);
        if (_destroyAnim != null && _crashProgram.ByAnimName(_destroyAnim).Count == 0)
        {
            Log.Warn("anim", $"crash rig '{_planeName}': no destroy def '{_destroyAnim}' in this chapter's program, a kill will leave no wreck");
            _destroyAnim = null;
        }

        // Effect-template roots, one instance per player; an unresolved anchor throws, naming
        // the def instead of silently playing nothing.
        // ⚠ Parent the crash root first: `player` is the defs' own anchor, and an unparented scope reports the whole rig unanchorable.
        _controller.AddChild(crashRoot);
        // The second source, asked only for a root this chapter's gamez has none of: the destroy
        // def's `chuteman` lives in planes.zbd. Same reference on the empty stage, where the
        // session gamez IS the plane source, so the alt arm never fires there.
        var altGamez = _planesGamez != null && !ReferenceEquals(_planesGamez, _gamez) ? _planesGamez : null;
        var altScene = altGamez != null ? _factory.PlanesScene(altGamez, _textures) : null;
        // ⚠ Before the derivation, not after. The canopy-hole overlay poses AT_NODE `camera1`, a name a rig
        // resolves only inside its own bind scope, and the bind indexes this subtree once. A proxy added
        // later would leave the overlay at the world origin.
        _controller.EnsureViewCameraProxy();
        _rootNames = CrashRigFactory.CrashStageRootNames(_crashProgram, _gamez, _controller, _crashDefs,
            _destroyAnim, altGamez, OwnShip);
        // ⚠ Both kinds' roots, resolved HERE and not at the check below. Once the templates are staged, a
        // staged root answers InScope instead of Stage and drops out of the derivation.
        _bothKindsRoots = BothRigKindsStageRoots(_crashProgram, _gamez, _controller, _planeName,
            altGamez);
        // Staged in pool slots: a single shared copy would be relocated onto every new tear,
        // discarding the previous panel's burst mid-flight. Sizes come from effect_pools.json's
        // crash section; AnimRuntime.AssignCallerSlot pins each call anchor to its own slot.
        _altGamez = altGamez;
        _altScene = altScene;
        _depth = _factory.Pools.CrashDepthFor(_rootNames);
    }

    private void StageOneSlot(int slot)
    {
        int built = CrashRigFactory.StageCrashSlot(_gamez, _worldScene, _crashRoot!, _rootNames!,
            _factory.Pools, slot, _altGamez, _altScene);
        if (slot == 0)
            _slot0Roots = built;
        _effectRoots += built;
    }

    private void BuildWreck()
    {
        // The plane's destroyed wreck (pieceN meshes), built hidden; the crash def shows + flings it.
        // ⚠ Keep the whole rig one name scope. A crash def spans this subtree and the plane model's
        // (`healthy`), and only the bind's rig-wide fallback resolves both off one context node.
        var destroyed = _planeBuilder.BuildDestroyed(_planeName);
        // A plane mod without the stock wreck or panel nodes takes both from its own mesh, cut by
        // the collider's zones. Before the bind, which indexes the rig's names once.
        if (ModAirframes.MeshesFor(_planeName) != null && _controller.PlaneModel is { } model
            && _controller.Collider is { } collider)
        {
            var cut = AutoWreck.Cut(model, collider.Parts);
            destroyed ??= cut.Build();
            int anchors = cut.AddAnchors(_controller.Damage?.Zones.Select(z => z.Def) ?? Enumerable.Empty<DestroyablePart>());
            Log.Info("anim", $"crash rig '{_planeName}': zones cut from the mesh {string.Join(", ", AutoWreck.Zones.Zip(cut.TriangleCounts, (z, n) => $"{z} {n}"))} triangle(s), {anchors} effect anchor(s) added");
        }

        if (destroyed != null)
        {
            destroyed.Visible = false;
            _crashRoot!.AddChild(destroyed);
            // Every wreck node's rest state, so respawn can re-home the flung pieces. A
            // RESET_STATE re-poses only what it names, and the pieces have no reset event.
            CollectRestStates(destroyed, _restStates);
        }
    }

    private void BindRuntime()
    {
        // Scoped crash runtime: no ambient start, puffers via the session textures, non-portable
        // crash-def node ptrs resolved by name.
        // ⚠ The emitter factory parents at the world root, not the crash root, see its own doc.
        IEmitterFactory emitters = new PufferEmitterFactory(_textures, _factory.WorldRoot, _factory.Ambience);
        var death = new AirDeath(emitters, _destroyAnim, OwnShip, _factory.AirBlasts, OwnShip ? null : _worldSounds);
        var crashRuntime = AnimRuntime.ForCrashRig(
            CrashRigFactory.NewCrashTemplateStage(_factory.Spec.Labs.DebugAnim),
            _crashSeed,
            death,
            _factory.Spec.Labs.DebugAnim);
        _crashRuntime = crashRuntime;
        // The own crash calls its splash 10 m over a wreck that lies at any attitude, so as far beside it.
        crashRuntime.TakesCall = (caller, name, at) => death.Take(caller.AnimName, name,
            caller.AnimName == EffectCatalogue.CrashDefPrefix + "water" && name == AirDeath.Splash ? _controller.GlobalPosition : at, crashRuntime.WreckVelocity?.Invoke() ?? Vector3.Zero);
        // ⚠ Deliberately asymmetric, do not "fix" into one branch. Every other plane's boom is its
        // def's own authored Sound events, played positionally. Own-ship crash audio has one owner
        // in FlightAudio.OnCrash, and letting that rig play here would double it.
        crashRuntime.SoundHandledElsewhere = OwnShip;
        crashRuntime.Sounds = OwnShip ? null : _worldSounds;
        // Surface-hugging sub-effects (water-splash rings/spray, dirt-burst dust) level to world
        // axes instead of inheriting impact attitude. Set once; these defs only ever play from a
        // crash sequence, so no per-crash toggle is needed.
        crashRuntime.LevelPlacedTemplateNames =
            new HashSet<string>(EffectCatalogue.CrashSurfaceLevelAnimNames, StringComparer.OrdinalIgnoreCase);
        // The parachute levels for a different reason. Its template is authored at identity in the planes
        // gamez, and only OUR staging hangs the copy under the crash root. The placing call would freeze
        // the tumbling wreck's attitude into a man under a canopy.
        crashRuntime.LevelPlacedTemplateNames.UnionWith(EffectCatalogue.BailoutAnimNames);
        // A stage anchor this airframe lacks is a SOFT failure. The call lands on the airframe root and
        // still draws, so nothing else reports it (docs/org/vehicleDamage.md's anchor census).
        crashRuntime.AnchorWarnAnimNames =
            new HashSet<string>(EffectCatalogue.DamageStageAnims, StringComparer.OrdinalIgnoreCase);
        crashRuntime.AnchorWarnLabel = _planeName;
        // This rig's own pilot answers PLAYER_1ST_PERSON, never a session-wide view: with
        // splitscreen each pane's canopy takes its own branch. Unwired the condition reads
        // false, which would run every canopy hole's exterior arm inside the cockpit.
        crashRuntime.FirstPersonView = () => _controller.FirstPersonView;
        // Wreck pieces with `do_intersections: true` stay in the world; handing the mask over arms
        // their collider sweep. Only Fly-mode goldens exercise it, and none captures a completed
        // landing, analysis/object-motion-goldens/FINDINGS.md.
        if (_factory.Spec.BuildsCollision)
        {
            crashRuntime.ContactMask = CollisionLayers.World;
            // Ground-def pieces author no `water` branch of their own; bound anyway so a piece's
            // BOUNCE reads a real struck surface rather than a guess.
            crashRuntime.SurfaceIsWater = body => ProjectilePool.SurfaceIsWater(body as Node);
        }
        // The def's own propeller pair. Its anchors are airframe names, so the stage closure above
        // needs no template for it.
        var propAnims = _controller.PropellerAnims;
        // Bind only the closure of names that play ON this aircraft (CrashRigAnimNames), never the full
        // ~800-def world program. Its ~150 generic-named defs would mis-anchor onto this plane's parts and
        // run their reset states on it.
        var bound = _crashProgram.Subset(EffectCatalogue.CrashRigAnimNames(_crashDefs!, _destroyAnim,
            OwnShip, propAnims));
        crashRuntime.Bind(_controller, bound);
        _controller.AddChild(crashRuntime);
        _controller.CrashRig.DestroyDef = _destroyAnim;
        // Which of the two families owns the landing, asked of the data rather than of who is flying. A def
        // that takes the hull over also authors its own bounce sequences.
        _controller.CrashRig.DestroyDefFliesWreck = EffectCatalogue.FliesOwnHull(_crashProgram, _destroyAnim);
        // The built state of every node the death defs play on, captured after the bind and
        // before any crash. That is the airframe, the wreck and the templates a def adopts.
        // ⚠ A snapshot taken at respawn would record the death's end pose.
        if (_controller.PlaneModel != null)
            CollectRestStates(_controller.PlaneModel, _restStates, _controller.Dressing.Interior);
        foreach (var adopted in AdoptedTemplates(_crashRoot!, AdoptedChildNames(bound)))
            CollectRestStates(adopted, _restStates);
        // One call for the whole rig, so it cannot be half-bound. Both families play against the anchor as
        // context node. The ai_crash_* NAME `kestrel` resolves nowhere in a rig, so Play falls back to it,
        // the node the original's own caller supplies (org/vehicleDamage.md).
        _controller.CrashRig.Bind(crashRuntime, _crashDefs, _crashRoot, _restStates);
        // Phase 2 of the damage-visuals setup: the sink and the stops. They need a live rig runtime and so
        // cannot be wired where the object is built.
        WireDamageStages(_controller, crashRuntime, _crashProgram);
    }

    // Builds the next slice of the rig's emitters and answers whether the last def is behind it.
    // Every emitter the rig's defs name is built off the frame that plays it. A crash or a
    // damage stage then finds its puffers and materials already made.
    private bool PrewarmSome()
    {
        var crashRuntime = _crashRuntime!;
        var warmMark = StartupProfile.Mark();
        int at = _controller.PlaneModel is { } model
            ? crashRuntime.PrewarmSlice(_warmAt, PrewarmBudget, out var slice, model, _crashRoot!)
            : crashRuntime.PrewarmSlice(_warmAt, PrewarmBudget, out slice, _crashRoot!);
        StartupProfile.Record("emitters", warmMark);
        _warmMs += Stopwatch.GetElapsedTime(warmMark).TotalMilliseconds;
        _warmSteps++;
        _warmed = new EmitterPrewarm(
            _warmed.Built + slice.Built,
            _warmed.Unhosted + slice.Unhosted,
            _warmed.SelfHosted + slice.SelfHosted);
        bool done = at == _warmAt;
        _warmAt = at;
        return done;
    }

    private void ReportPrewarm()
    {
        var warmed = _warmed;
        Log.Info("anim", $"crash rig '{_planeName}': pre-warmed {warmed.Built} emitter(s) in {_warmMs:0} ms over {_warmSteps} step(s) ({warmed.SelfHosted} call-site hosted, {warmed.Unhosted} unhosted here)");
        if (_slot0Roots != _rootNames!.Count)
            Log.Warn("anim", $"crash rig '{_planeName}': staged {_slot0Roots} of {_rootNames.Count} template root(s) the bound defs anchor on, the rest built nothing from this chapter's gamez, so their defs play nothing");
        // ⚠ Both kinds' roots, never this rig's alone. One crash section sizes two families that stage
        // different roots, so a per-rig test warns on every correct entry the other owns. What survives is
        // the real drift, a key naming a root neither kind stages.
        foreach (var unknown in _factory.Pools.UnknownCrashRoots(_bothKindsRoots!))
        {
            Log.Warn("anim", $"effect pools: crash root '{unknown}' is staged by no rig kind, it sizes nothing");
        }
        if (_verbose)
            Log.Info("anim", $"data-crash: {_effectRoots} effect template cop(ies) over {_factory.Pools.CrashDepthFor(_rootNames)} pool slot(s) + {_restStates.Count} rest-state node(s), crash runtime bound (scoped, no auto-start)");
    }
}
