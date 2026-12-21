using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Labs;
using CSVM.UI.Overlays;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The inspection side of a session build. It builds the parked-plane view with its
/// damage, livery, mesh and marker labs, the freecam, and the animation lab's stage. It builds the
/// shared world selection with its node and world damage labs, and player 1's flight labs. It
/// builds the debug overlays every observing mode carries. Each is a step the session calls in its
/// build order, reading the <see cref="BuildState"/>; nothing here runs per frame.
/// Module entry: docs/architecture/Launch.md on src/Launch/InspectionLabs.cs.</summary>
internal sealed class InspectionLabs
{
    // The anim lab's timeline strip and transport panel own the bottom of the window; plain
    // freecam has nothing there.
    private const int AnimLabBottomMargin = 252;
    private const int FreecamBottomMargin = 16;

    private readonly Inputs _in;
    // Pickable subtrees that live beside the world content rather than under it, the anim lab's
    // parked --plane= prop. The selection and the node lab walk it beside the world root. It fills
    // during the world build, after those are created.
    private readonly List<Node3D> _selectionExtraRoots = new();

    // The session's shared world selection (--freecam/--anim-lab): the clicked leaf plus its
    // cs_name ancestor ladder, which every inspect tool reads instead of picking for itself.
    private SelectionService? _selection;
    // The node lab (N): tree panel, search, per-node actions and the dependency readout for
    // whatever the selection holds.
    private NodeLab? _nodeLab;
    // The world damage lab (F19): HP slider + kill/reset on the selection's destructible pool,
    // the interactive twin of --damage-test.
    private WorldDamageLab? _worldDamageLab;

    /// <summary>The labs of one session build.</summary>
    public InspectionLabs(Inputs inputs)
    {
        _in = inputs;
    }

    /// <summary>The free-flying camera of <c>--freecam</c> or the animation lab, null in every
    /// other mode.</summary>
    public SpectatorCamera? Spectator { get; private set; }

    /// <summary>The aircraft damage lab (F19): per-part HP sliders on the parked plane's visuals,
    /// or on P1's real damage in flight. Null where the plane has no destroyable parts.</summary>
    public DamageLab? DamageLab { get; private set; }

    /// <summary>The shared selection and its node and world damage labs, in the two modes that
    /// observe a live world with a cursor. They exist before the anim lab, which binds its camera
    /// follow to the selection. Each builds no HUD until something is picked, and joins the tree
    /// in <see cref="AttachLabs"/>.</summary>
    public void BuildWorldLabs(BuildState state, WorldSession world, WorldEffectsFactory effects)
    {
        if (!_in.Spec.Kind.Freecam && !_in.Spec.Kind.AnimLab)
            return;

        var spec = _in.Spec;
        int bottom = spec.Kind.AnimLab ? AnimLabBottomMargin : FreecamBottomMargin;
        _selection = new SelectionService(world.Root, _in.Camera)
        {
            DebugPick = spec.Labs.DebugSelect != null ? SelectionService.ParseDebugPick(spec.Labs.DebugSelect) : null,
            ExtraRoots = _selectionExtraRoots,
        };
        // The node lab reads that selection. Its camera is resolved through a
        // delegate: the freecam is created further down, after this point.
        _nodeLab = new NodeLab(world.Root, _selection, world.Runtime, world.Program,
            world.Builder.Scene, _in.BuildsCollision)
        {
            ExtraRoots = _selectionExtraRoots,
            CameraSource = () => Spectator,
            DebugSpec = spec.Labs.DebugNodeLab,
            BottomMargin = bottom,
        };
        // The world damage lab reads the same selection. Its effects runtime is built
        // on the first damage action, not now, an untouched session pays nothing.
        var damageScene = world.Builder.Scene;
        var damageProgram = world.Program;
        var damageRuntime = world.Runtime;
        _worldDamageLab = new WorldDamageLab(_selection, damageRuntime, _in.BuildsCollision)
        {
            SelectByName = name => _nodeLab?.SelectByName(name) ?? false,
            EffectsSource = () => effects.EnsureWorldEffects(state.Gamez, damageScene, state.Textures,
                damageProgram, damageRuntime),
            DebugSpec = spec.Labs.DebugDamage,
            BottomMargin = bottom,
        };
    }

    /// <summary>The animation debugger's quiet stage. It holds the effect/crash anchor stage, the
    /// mission spawn point and the freecam-style camera. An optional parked plane prop and the
    /// AnimLab node itself go in after them.</summary>
    public void BuildAnimLabStage(BuildState state, WorldSession session, SpawnPicker spawns,
        LiveryResolver livery, ulong masterSeed)
    {
        var spec = _in.Spec;
        var worldRoot = _in.WorldRoot;
        // ⚠ Use ManualAdvance, never SetProcess(false). Godot re-enables processing at READY for a
        // node overriding _Process, and the runtime enters the tree after this line. The world
        // would then run at double speed, on fixed steps plus wall dt.
        session.Runtime.ManualAdvance = true;

        // The lab's effect/crash stage under ONE staging node it moves in front of the camera.
        // ⚠ Keep it indexed as its own subtree. A played def then resolves its puffer hosts and
        // anchors here, not onto a generic world node of the same name.
        var labStage = new Node3D { Name = "lab_stage_anchor" };
        // The template roots come from the crash/damage defs against this stage's own anchor set.
        // That set is built first and parented after, so the lab stages what
        // BuildFlightCrashRuntime derives without changing this subtree's child order.
        var labAnchors = WorldEffectsFactory.BuildCrashAnchorSet();
        int effectRoots = WorldEffectsFactory.BuildEffectStage(state.Gamez, session.Builder.Scene,
            labStage, WorldEffectsFactory.CrashStageRootNames(session.Program, state.Gamez, labAnchors));
        labStage.AddChild(labAnchors);
        session.Root.AddChild(labStage);
        session.Runtime.IndexStage(labStage);
        Log.Info("anim", $"anim-lab: stage, {effectRoots} effect template(s) + player anchor set built + indexed");

        // The spawn the mission would place the player at. The camera starts here, with the
        // interesting part of the map in view, and the optional parked plane sits on it.
        // Resolved once so the camera and plane agree.
        var labSpawns = SpawnPoints.LoadIa(state.MissionZrdr, spec.World.Scenario);
        var (spawnPos, spawnLook) = spawns.ChooseSpawn(labSpawns, state.MissionZrdr,
            spawns.ChooseSpawnBase(labSpawns), 0, "");

        // Camera: the freecam SpectatorCamera (RMB look, WASD/QE move), like --freecam,
        // in place of the orbit view, the lab drives it (Frame/FollowNode) on
        // play/pick. Starts at the mission spawn; --pos/--direction override.
        var camPos = spec.Placement.CamPos ?? spawnPos;
        var camLook = spec.Placement.CamDir is { } labDir ? camPos + labDir : spec.Placement.LookAt ?? spawnLook;
        var labCam = new SpectatorCamera(_in.Camera, camPos, camLook)
        {
            ShowReadout = false,
            LockCandidates = _in.LockCandidates,
        };
        // --node=: the mission spawn is meaningless on a single-subtree stage, frame
        // the subject instead, unless the tester placed the eye themselves.
        if (state.NodeAabb is { } nodeBox && spec.Placement.CamPos == null && spec.Placement.LookAt == null && spec.Placement.CamDir == null)
        {
            labCam.Frame(nodeBox);
        }
        worldRoot.AddChild(labCam);
        Spectator = labCam;

        // Optional stage prop: --plane= parks that aircraft at the mission spawn point, in the
        // Fortune Hunters livery and with no FlightController. It carries its docking-hook group
        // and is indexed, or a hook definition resolves nothing and plays placeless.
        if (spec.Aircraft.PlaneNames.Count > 0)
        {
            var (parked, meshes) = ParkedProp(state, livery, spec.Aircraft.PlaneName);
            state.MeshInstances += meshes;
            worldRoot.AddChild(parked);
            parked.Position = spawnPos;
            if ((spawnLook - spawnPos).LengthSquared() > 1e-6f)
            {
                parked.LookAtFromPosition(spawnPos, spawnLook, Vector3.Up);
            }
            // Indexed the way the effect stage is, since the bootstrap indexed the world first.
            // The RESET_STATE tail is what parks its hook arms.
            session.Runtime.IndexStage(parked);
            state.What += $" + parked '{spec.Aircraft.PlaneName}'";
            // The parked prop hangs beside the world content, outside the selection's walk. Without
            // this extra pick root neither a click nor the lab tree reaches it.
            _selectionExtraRoots.Add(parked);
        }

        var animLab = new AnimLab(session.Runtime, session.Program, labCam,
            labStage, state.Textures, state.Sounds, masterSeed, spec.Labs.PlayAnim,
            // On a --node= stage the subject IS the stage and is already framed. A re-aim on
            // every Play swings the camera off the only object there; the tower left the frame
            // on its own destruction.
            autoFrame: spec.Placement.CamPos == null && spec.Placement.LookAt == null && spec.Placement.CamDir == null
                       && state.NodeSubtree == null)
        {
            // Interactive shows the whole lab UI. A scripted --screenshot hides it so the shot
            // stays byte-identical, unless --debug-anim-ui forces it on, as --debug-livery does.
            ShowUi = !_in.CapturePending() || spec.Labs.DebugAnimUi,
            // The lab's camera follows whichever rung of the shared selection is current.
            Selection = _selection,
        };
        worldRoot.AddChild(animLab);
        state.AnimLabNode = animLab;
        Log.Info("anim", $"anim-lab: quiet stage, seed {masterSeed}, fixed dt 1/60{(spec.Labs.PlayAnim != null ? $", playing '{spec.Labs.PlayAnim}'" : "")}, freecam (RMB look, WASD/QE move); transport on the button panel, P pause · . step · R restart · F picker · N node lab; click an object to follow");
        state.What += " + anim lab";
    }

    /// <summary>The parked-plane static view, of the viewer or a bare plane launch. The model is
    /// built unpainted in the viewer and pre-painted otherwise. The damage and livery labs that only
    /// make sense parked follow. Returns the plane, the session's subject.</summary>
    public Node3D BuildParkedPlane(BuildState state, LiveryResolver livery)
    {
        var spec = _in.Spec;
        var worldRoot = _in.WorldRoot;
        // ⚠ Resolve the scheme once here, so the livery lab below opens on exactly what the plane
        // wears rather than a second roll of --paint=random.
        long mark = StartupProfile.Mark();
        var staticPatterns = livery.PatternsForPlane(state.Gamez, spec.Aircraft.PlaneName);
        var staticScheme = livery.SchemeFor(0, state.Zrdr, livery.NewPaintRng(), staticPatterns, plane: spec.Aircraft.PlaneName);
        // In --viewer the LIVERY LAB owns the livery and applies it itself. The model is built
        // bare, so paint has one write path, its Repaint. cockpitInterior rides the same gate as
        // damagePanels, with pcdp4/pcdp6 hidden.
        var builder = new PlaneBuilder(state.Gamez, state.Textures, damagePanels: spec.Kind.Viewer,
            scheme: spec.Kind.Viewer ? null : staticScheme, patterns: livery.Patterns,
            cockpitInterior: spec.Kind.Viewer);
        var plane = builder.Build(spec.Aircraft.PlaneName);
        StartupProfile.Record("plane", mark);
        state.MeshInstances = builder.MeshInstanceCount;
        state.What = $"'{spec.Aircraft.PlaneName}'";

        // Damage lab: per-part HP sliders driving the same DamageVisuals/puffer pipeline as flight.
        // Present in every --viewer session, opened at launch only by --damage.
        if (spec.Kind.Viewer)
        {
            mark = StartupProfile.Mark();
            var stats = Flight.Hangar.ModPlanes.Current.Find(spec.Aircraft.PlaneName) is { } mod
                ? mod.Stats(state.Zrdr) : PlaneStats.Load(state.Zrdr, spec.Aircraft.PlaneName);
            StartupProfile.Record("zrdr", mark);
            if (stats.DestroyableParts.Count == 0)
            {
                Log.Info("flight", $"damage lab: '{spec.Aircraft.PlaneName}' ({stats.DefName}) has no destroyable_parts");
            }
            else
            {
                // Stand-in puffers: the parked plane travels no distance, so the authored
                // distance-interval trail defs the flight lab plays would emit nothing here.
                var smoke = Puffer.MakePuffer(state.Zrdr, state.Textures, worldRoot, "pufftrails.json", "smokepuffer", ambience: _in.Ambience);
                var fire = Puffer.MakePuffer(state.Zrdr, state.Textures, worldRoot, "pufftrails.json", "firepuffer", ambience: _in.Ambience);
                var panelTrails = new List<Puffer>();
                for (int i = 0; i < 8; i++) // pool one per pdp panel, the lab can flip all of them
                    if (Puffer.MakePuffer(state.Zrdr, state.Textures, worldRoot, "pufftrails.json", "firepuffer", ambience: _in.Ambience) is { } pt)
                        panelTrails.Add(pt);
                // The healthy↔torn candidate sets from the authored defs, the viewer
                // has no anim program, so the two reader files are loaded directly.
                var pairingDefs = new List<AnimDefinition>();
                pairingDefs.AddRange(AnimDefs.LoadFileDefs(state.Zrdr, "player_destruct_reset.json"));
                pairingDefs.AddRange(AnimDefs.LoadFileDefs(state.Zrdr, "player-1.json"));
                var visuals = new DamageVisuals(builder.DamagePanels, plane, stats, smoke, fire, panelTrails,
                    DamageVisuals.PanelPairingSets(pairingDefs), cockpitPanels: builder.CockpitDamagePanels);
                // the HUD gauge cluster as a lab toggle (user request): the damage
                // dial mirrors the sliders, blinks on decreases like a flight hit
                var labGauges = GaugeCluster.Build(state.Gamez, spec.Aircraft.PlaneName, state.Textures, stats.DestroyableParts);
                DamageLab = new DamageLab(stats, new ViewerDamageTarget(visuals),
                    spec.Aircraft.DamagePreset, labGauges)
                {
                    StartHidden = !spec.Kind.DamageLab, // --damage opens it; plain --viewer waits for F19
                };
                worldRoot.AddChild(DamageLab);
                Log.Info("flight", $"damage lab: {stats.DestroyableParts.Count} part sliders, {visuals.PanelCount} panels, {panelTrails.Count} panel fire trails{(spec.Kind.DamageLab ? "" : " (hidden, F19)")}");
                state.What += spec.Kind.DamageLab ? " + damage lab" : " + damage lab (F19)";
            }
        }

        // Livery lab (--viewer, L): pattern, RGB sliders and decal slots repainting the parked plane
        // through PlaneBuilder.Repaint. Hidden and unpainted unless --paint named a scheme, so an
        // unadorned --viewer screenshot is unchanged.
        if (spec.Kind.Viewer && builder.SkinPrefix != null)
        {
            var lab = new LiveryLab(builder, livery.PaintCatalog(state.Zrdr), state.Textures, staticScheme,
                livery.Patterns.PatternsFor(builder.SkinPrefix), spec.Aircraft.PlaneName)
            {
                DebugShow = spec.Labs.DebugLivery.HasValue,
                DebugPatternSteps = spec.Labs.DebugLivery ?? 0,
            };
            worldRoot.AddChild(lab);
            state.What += " + livery lab";
        }

        if (spec.Kind.Viewer)
            state.What += " + mesh lab";
        return plane;
    }

    /// <summary>The labs shared by every mode that observes the subject, once it has joined the
    /// tree. They are the world selection with its node and damage labs, the viewer's mesh lab and
    /// the marker overlay.</summary>
    public void AttachLabs(BuildState state, Node3D? plane)
    {
        var spec = _in.Spec;
        var worldRoot = _in.WorldRoot;
        // The shared selection joins after the world does. Its pick walk and highlight box read
        // GlobalTransform, which on a detached subtree is identity + error spam.
        if (_selection != null)
        {
            worldRoot.AddChild(_selection);
        }
        // The node lab joins after the selection, so its first _Process (which carries the
        // scripted dump) runs once the selection's own scripted pick has settled.
        if (_nodeLab != null)
        {
            worldRoot.AddChild(_nodeLab);
        }
        // The damage lab joins after the node lab, so a scripted script can select through the
        // node lab's name index on the frame it runs.
        if (_worldDamageLab != null)
        {
            worldRoot.AddChild(_worldDamageLab);
        }
        // Mesh lab (--viewer, M): normals, wireframe, zone boxes, lighting and the cull/normal
        // overrides. ⚠ Build it after the plane joins the tree. It reads geometry back through
        // GlobalTransform, which on a detached node returns identity and logs per call.
        if (spec.Kind.Viewer && plane != null)
            worldRoot.AddChild(new MeshLab(plane, PlaneCollider.Build(plane),
                _in.Sun, _in.Env, _in.Camera)
            { DebugSpec = spec.Labs.DebugMesh });
        // Marker overlay (--viewer --plane, K): the firepoint, pylon and target gizmos. Only on the
        // parked plane, since a chapter world has no marker rig. It reads each marker's
        // GlobalPosition, so it follows the plane into the tree.
        if (spec.Kind.Viewer && !spec.Kind.WorldMode && plane != null)
        {
            worldRoot.AddChild(new MarkerOverlay(plane) { StartHidden = !spec.Labs.MarkersOverlay });
            state.What += spec.Labs.MarkersOverlay ? " + marker overlay" : " + marker overlay (K)";
        }
    }

    /// <summary>Spectator mode: the live world with no aircraft, seen from a free-flying camera. It
    /// starts where the mission would have spawned the player, or wherever the placement flag put
    /// it.</summary>
    public void BuildFreecam(BuildState state, SpawnPicker spawns)
    {
        var spec = _in.Spec;
        if (!spec.Kind.Freecam)
            return;
        Vector3 camPos, camLookAt;
        if (spec.World.EmptyStage)
        {
            // The empty stage has no mission and therefore no spawn list: look at the grid
            // origin, which is where a --stage=empty subject is put.
            camPos = EmptyStage.CameraPos;
            camLookAt = Vector3.Zero;
        }
        else
        {
            var freecamSpawns = SpawnPoints.LoadIa(state.MissionZrdr, spec.World.Scenario);
            (camPos, camLookAt) = spawns.ChooseSpawn(freecamSpawns, state.MissionZrdr,
                spawns.ChooseSpawnBase(freecamSpawns), 0, "");
        }
        if (spec.Placement.CamPos is { } cp) camPos = cp;
        // The aim: a direction from wherever the eye ended up, or the named point.
        if (spec.Placement.CamDir is { } cd) camLookAt = camPos + cd;
        else if (spec.Placement.LookAt is { } la) camLookAt = la;
        Spectator = new SpectatorCamera(_in.Camera, camPos, camLookAt)
        {
            // A scripted --screenshot run wants the frame clean of the overlay.
            ShowReadout = !_in.CapturePending(),
            LockCandidates = _in.LockCandidates,
        };
        _in.WorldRoot.AddChild(Spectator);
        state.What += " + freecam";
        Log.Info("core", $"freecam: spectator camera at ({camPos.X:0}, {camPos.Y:0}, {camPos.Z:0}), hold RMB to look, WASD/QE to move, Shift boost, wheel sets speed; click an object to select it, PgUp/PgDn walk its ancestor ladder (Home/End jump), N opens the node lab, F19 the damage lab on whatever destructible is selected");
    }

    /// <summary>The ocean lab (Shift+F1), in <c>--freecam</c> alone: a slider per field of the
    /// chapter's sea, applied live through <paramref name="apply"/>, with Save into the shipped file.
    /// Every other mode builds none, so no other session reads Shift+F1.</summary>
    public void BuildOceanLab(SeaState saved, SeaState start, Func<Ocean?> ocean, Action<SeaState> apply)
    {
        var spec = _in.Spec;
        if (!spec.Kind.Freecam)
            return;
        string? savePath = OceanSeas.SourceTreePath();
        _in.WorldRoot.AddChild(new OceanLab(spec.World.Chapter.ToUpperInvariant(), saved, start, ocean, apply, savePath)
        {
            StartOpen = SeaState.OverridesOpen(spec.Labs.DebugOcean),
        });
        Log.Info("ui", $"ocean lab ready (Shift+F1), save {savePath ?? "off in an exported build"}");
    }

    /// <summary>The biome lab (Shift+F6), in <c>--freecam</c> over a generated world alone: the numbers of
    /// <paramref name="live"/>, the profile the world was laid with, on sliders. Apply restarts the session on the edit
    /// through <paramref name="restart"/>; Save writes the source tree's profile file.</summary>
    public void BuildBiomeLab(BiomeProfile live, Action restart)
    {
        if (!_in.Spec.Kind.Freecam)
            return;
        string file = BiomeProfile.FileOf(live.Biome);
        string? savePath = OS.HasFeature("editor") ? ProjectSettings.GlobalizePath(file) : null;
        _in.WorldRoot.AddChild(new BiomeLab(live, BiomeProfile.Load(file), restart, savePath, Spectator)
        {
            Script = _in.Spec.Labs.DebugBiome,
        });
        Log.Info("ui", $"biome lab ready (Shift+F6), save {savePath ?? "refused in an exported build"}");
    }

    /// <summary>The forest distance lab (Ctrl+F9) over a generated world's forest, in any flight or <c>--freecam</c>. It
    /// builds no UI until its key; <paramref name="seat"/> is the flown seat's mouse for the scripted read-back.</summary>
    public void BuildForestLab(GeneratedForest forest, Func<SeatMouse?> seat)
    {
        string file = BiomeProfile.FileOf(forest.Profile.Biome);
        string? savePath = OS.HasFeature("editor") ? ProjectSettings.GlobalizePath(file) : null;
        _in.WorldRoot.AddChild(new ForestLab(forest, savePath, seat, System.Environment.GetEnvironmentVariable(ForestLab.EnvVar)));
        Log.Info("ui", $"forest lab ready (Ctrl+F9), save {savePath ?? "refused in an exported build"}");
    }

    /// <summary>The lighting lab (Shift+F5), in <c>--freecam</c> over a world with weather alone. It puts
    /// the zone's Enhanced tune on sliders, applied live through <paramref name="weather"/>, and saves
    /// into the shipped file. Its parked plane is the anim lab's stage prop (<see cref="ParkedProp"/>), and
    /// its GI box switches the effect for this flight through <paramref name="setGi"/>.</summary>
    public void BuildLightingLab(BuildState state, WeatherRig? weather, LiveryResolver livery, Action<bool> setGi)
    {
        var spec = _in.Spec;
        if (!spec.Kind.Freecam || weather == null || weather.ZoneNames.Count == 0)
            return;
        string? savePath = LightingTable.SourceTreePath(spec.World.SkyFile(BiomeProfile.LightingFile) ?? LightingTable.DefaultPath);
        _in.WorldRoot.AddChild(new LightingLab(spec.World.SkyChapter.ToUpperInvariant(), spec.World.SkyMission.ToUpperInvariant(),
            weather, _in.Camera, savePath, AirframeRegistry.Shared.All.Select(a => a.Node).ToArray(), spec.Aircraft.PlaneName,
            plane => ParkedProp(state, livery, plane).Model)
        {
            Debug = spec.Labs.DebugLighting,
            SetGlobalIllumination = setGi,
        });
        Log.Info("ui", $"lighting lab ready (Shift+F5), save {savePath ?? "off in an exported build"}");
    }

    /// <summary>The cloud lab (Shift+F4), in <c>--freecam</c> alone: the cloud shadows' tunes, drift and
    /// tint on sliders, applied live to <paramref name="clouds"/>. Save writes the shipped file. Its
    /// volumetric button steps their word for this flight through <paramref name="setVolumetric"/>.
    /// Every other mode builds none.</summary>
    public void BuildCloudLab(Func<CloudShadow?> clouds, Action<string> setVolumetric)
    {
        if (!_in.Spec.Kind.Freecam)
            return;
        string? savePath = CloudShadowChapters.SourceTreePath(_in.Spec.World.SkyFile(BiomeProfile.CloudShadowFile) ?? CloudShadowChapters.DefaultPath);
        _in.WorldRoot.AddChild(new CloudLab(clouds, _in.Spec.World.SkyChapter.ToUpperInvariant(), savePath)
        {
            SetVolumetric = setVolumetric,
        });
        Log.Info("ui", $"cloud lab ready (Shift+F4), save {savePath ?? "off in an exported build"}");
    }

    /// <summary>The vegetation lab (Shift+F2), in <c>--freecam</c> on a vegetation chapter alone. It puts
    /// the chapter's sidecar entry on sliders, hands each edit to <paramref name="apply"/>, and saves
    /// into the shipped file. The paint tool finds the ground through <paramref name="groundHit"/>, brushes
    /// <paramref name="mask"/> and picks through <paramref name="layersAt"/>; each is off when null.</summary>
    public void BuildVegetationLab(VegetationEntry saved, Action<VegetationEntry> apply,
        VegetationMask? mask = null, Action<VegetationMask>? applyMask = null,
        Func<Vector3, IReadOnlyList<GroundLayer>>? layersAt = null, Func<Vector3, Vector3, Vector3?>? groundHit = null)
    {
        var spec = _in.Spec;
        string chapter = spec.World.Chapter.ToUpperInvariant();
        if (!spec.Kind.Freecam || !VegetationSidecar.Chapters.Contains(chapter))
            return;
        string? savePath = VegetationSidecar.SourceTreePath();
        _in.WorldRoot.AddChild(new VegetationLab(chapter, saved, apply, savePath, mask, applyMask, layersAt, groundHit));
        Log.Info("ui", $"vegetation lab ready (Shift+F2), save {savePath ?? "off in an exported build"}");
    }

    /// <summary>The course editor lab (Shift+F3), in <c>--freecam</c> over a chapter world alone, open at
    /// launch under <c>--course-edit</c>. The editor build saves into the shipped courses, an exported one
    /// into <paramref name="library"/>'s game folder. <paramref name="groundHit"/> is the world's ground ray.</summary>
    public void BuildCourseLab(CourseLibrary library, Func<Vector3, Vector3, Vector3?> groundHit)
    {
        var spec = _in.Spec;
        if (!spec.Kind.Freecam || spec.World.EmptyStage)
            return;
        var target = CourseDraft.SaveTarget(OS.HasFeature("editor"), library.GameFolder != null);
        _in.WorldRoot.AddChild(new CourseLab((spec.Kind.CourseEdit?.Chapter ?? spec.World.Chapter).ToUpperInvariant(), library, target, groundHit)
        {
            StartOpen = spec.Kind.CourseEdit != null,
            StartCourse = spec.Kind.CourseEdit?.Name,
            Spectator = Spectator,
        });
        Log.Info("ui", $"course lab ready (Shift+F3), save {target?.ToString() ?? "off, no game folder"}");
    }

    /// <summary>The damage lab in flight (F19), the viewer's panel bound to P1's real damage. A
    /// dialled-in state then drives the HUD and can be flown. Splitscreen binds P1 only, since the
    /// panel is one overlay, not one per pane. The quick close's repair also runs
    /// <paramref name="repairParts"/>, for what the session broke beyond the ledger.</summary>
    public void BuildFlightDamageLab(BuildState state, IReadOnlyList<PlayerRig> rigs, Func<PlaneStats> p1Stats, Action? repairParts)
    {
        var spec = _in.Spec;
        if (rigs.Count > 0 && rigs[0].Controller is { Damage: not null } p1)
        {
            var stats = p1Stats();
            DamageLab = new DamageLab(stats,
                new FlightDamageTarget(p1, rigs.Count > 1 ? "P1" : null), spec.Aircraft.DamagePreset)
            {
                StartHidden = !spec.Kind.DamageLab, // --damage opens it; a plain flight waits for F19
                RightAligned = true,            // the top-left corner is the flight HUD's
                QuickRepair = () =>
                {
                    // Read at the press: a career relaunch seats P1 in another aircraft.
                    if (rigs[0].Controller is { Crashed: false } flown)
                    {
                        flown.Repair();
                        repairParts?.Invoke();
                        Log.Info("flight", $"damage lab: quick close repairs {flown.Name}");
                    }
                },
            };
            _in.WorldRoot.AddChild(DamageLab);
            Log.Info("flight", $"damage lab: {stats.DestroyableParts.Count} part sliders on the flown plane's armor+HP{(spec.Kind.DamageLab ? "" : " (hidden, F19)")}");
            state.What += spec.Kind.DamageLab ? " + damage lab" : " + damage lab (F5)";
        }
        else if (spec.Kind.DamageLab)
        {
            Log.Info("flight", $"damage lab: '{spec.Aircraft.PlaneName}' has no destroyable_parts");
        }
    }

    /// <summary>The sound lab (Shift+F9) over a flight launched with <c>--sound-lab</c>, and over no
    /// other session. Its edits play on every seat's mix, and its readout follows player 1's
    /// aircraft. Save writes the shipped tuning file, or a sound pack's override while one plays.</summary>
    public void BuildSoundLab(BuildState state, IReadOnlyList<PlayerRig> rigs)
    {
        if (!_in.Spec.Labs.SoundLab)
            return;
        if (rigs.Count == 0)
        {
            Log.Info("ui", $"sound lab: no flight rig to read, so none is built");
            return;
        }
        // ⚠ Do not start from the shipped file alone under a pack's override. The lab would open on
        // unsaved changes, and Save would bake the pack's values into the shipped file.
        var target = EnhancedSoundTuning.SaveTargetFor(Extraction.HdSounds.Current, EnhancedSoundTuning.Load(), EnhancedSoundTuning.SourceTreePath());
        var groups = state.SoundGroups?.Keys.Order(StringComparer.Ordinal).ToList() ?? new List<string>();
        var p1 = rigs[0];
        _in.WorldRoot.AddChild(new SoundLab(target, EnhancedSoundTuning.Current,
            () => p1.Controller is { Presentation.Audio: { } audio } c
                ? new SoundLab.Reading(c.Throttle, audio.EnginePitch, audio.EngineGain, audio.EngineSounding)
                : null,
            groups));
        state.What += " + sound lab (Shift+F9)";
        Log.Info("ui", $"sound lab ready (Shift+F9), save {target.Path ?? $"off, {target.OffReason}"}");
    }

    /// <summary>The zeppelin lab (Shift+F7) over the hull <c>--zeppelin-lab</c> stood on the empty stage, the world's
    /// first of <paramref name="zeppelins"/>, and over no other session. With no hull it still opens, to pick another.</summary>
    public void BuildZeppelinLab(BuildState state, IReadOnlyList<PlayerRig> rigs, ZeppelinRuntime? zeppelins, Action restart)
    {
        if (!_in.Spec.World.ZeppelinLab || state.WorldRuntime is not { } world || rigs.Count == 0 || rigs[0] is not { Controller: { } plane, Camera: { } camera })
            return;
        string? node = zeppelins?.NodeAt(0);
        var hull = node == null ? null : world.FindNodes(node).FirstOrDefault();

        // The stage's ground, so a destroyed hull crashes on it as a career's does on its world.
        if (zeppelins != null)
            Session.Career.KeelClearance.Ground(zeppelins);
        var lab = new ZeppelinLab(world, hull, OppositionStage.LabZeppelin(_in.Spec.World), plane, camera, restart, zeppelins) { Script = _in.Spec.Labs.DebugZeppelinLab };
        _in.WorldRoot.AddChild(lab);
        state.What += " + zeppelin lab (Shift+F7)";
        Log.Info("ui", $"zeppelin lab ready (Shift+F7): {node ?? "no hull"}, hooks [{string.Join(", ", lab.Hooks.Select(h => h.Kind))}], {lab.Animations.Count} animation(s), {lab.Parts.Count} part(s)");
    }

    /// <summary>The weapon lab in flight, bound to player 1's held aircraft inside a real chapter
    /// world. ⚠ Keep it firing through the session's own fully-wired ProjectilePool. A scene-less
    /// pool is the parked-plane probe's, which never reaches here.</summary>
    public void BuildWeaponLab(BuildState state, IReadOnlyList<PlayerRig> rigs, WeaponDefs weaponDefs)
    {
        var spec = _in.Spec;
        if (spec.Labs.WeaponLab && rigs.Count > 0 && rigs[0] is { Controller: { PlaneModel: not null } p1c } labRig)
        {
            // A soak run must never dry up: the lab exists to watch a weapon fire, not to manage
            // ammo. Explicit flags still win, --ammo=N caps the load on purpose.
            p1c.Weapons.InfiniteAmmo = true;
            // --weapon-fire holds the real trigger, the one free flight pulls. Which one follows
            // the panel's bank, so the lab sets it rather than this call site.
            var lab = new WeaponLab(p1c.PlaneModel, weaponDefs, p1c.Weapons.Loadout, spec.Aircraft.PlaneName,
                host: p1c, camera: labRig.Camera)
            {
                DebugShow = true,   // the lab IS the session now, the panel is why you launched it
                InitialWeapon = spec.Labs.WeaponSelect,
                InitialMount = spec.Labs.WeaponMount,
                AutoFireAtStart = spec.Labs.WeaponFire,
                CycleFrames = spec.Labs.WeaponCycle,
                DebugClickRequested = spec.Labs.WeaponClick,
                DebugClick = spec.Labs.WeaponClickAt,
                DebugClickAimOnly = spec.Labs.WeaponClickAimOnly,
                DebugTarget = spec.Labs.WeaponTarget,
                DebugSurface = spec.Labs.WeaponSurface,
                StandoffAtStart = spec.Labs.WeaponStandoff,
                FreeCameraAtStart = spec.Labs.WeaponFreeCamera,
                CameraToggleFrames = spec.Labs.WeaponCameraToggle,
            };
            _in.WorldRoot.AddChild(lab);
            // The lab is one overlay on one aircraft, and its camera hand-off takes that rig's
            // camera. In splitscreen it binds P1 and says so, rather than silently leaving the
            // other panes without a panel.
            if (rigs.Count > 1)
            {
                Log.Info("weapons", $"weapon lab: {rigs.Count} players, the lab binds P1's aircraft and P1's pane only; the other panes fly normally");
            }
            Log.Info("weapons", $"weapon lab: '{spec.Aircraft.PlaneName}' held {(spec.World.EmptyStage ? "on the empty stage" : $"in {spec.World.Chapter}")}, firing through the session pool{(spec.Labs.WeaponFire ? " (--weapon-fire: trigger held)" : "")}{(spec.Labs.WeaponCycle > 0 ? $" (--weapon-cycle: a weapon every {spec.Labs.WeaponCycle} frames)" : "")}");
            // The authored impact/destruction effects need the world-effects runtime, which is only
            // built when there IS a world program, say so rather than silently drawing stand-ins.
            if (state.WorldScene == null)
            {
                Log.Info("weapons", $"weapon lab: no world program on this stage, impacts fall back to the pool's stand-in burst and rockets fly without their FLYOUT body/trail");
            }
            state.What += " + weapon lab";
        }
        else if (spec.Labs.WeaponLab)
        {
            Log.Info("weapons", $"weapon lab: no flight rig to host it (nothing was built to hold)");
        }
    }

    /// <summary>The post-build overlays: the freecam/anim-lab mesh lab on the selection, the
    /// collider and class overlays, the map edge's tile grid and the node-name labels.</summary>
    public void BuildOverlays(BuildState state, Node3D? plane, IReadOnlyList<PlayerRig> rigs,
        MapEdgeExtender? edgeExtender)
    {
        var spec = _in.Spec;
        var worldRoot = _in.WorldRoot;
        // Mesh lab on the selection (M), the freecam/anim-lab twin of the viewer's lab. It owns no
        // subtree until M attaches it to the selection, and restores that subtree when M lets go.
        // Until then it builds and changes nothing.
        if (_selection != null)
        {
            worldRoot.AddChild(new MeshLab(_selection, _in.Sun, _in.Env, _in.Camera)
            {
                DebugSpec = spec.Labs.DebugMesh,
                // A scripted capture is about the geometry, not the panel over it.
                ShowPanel = !_in.CapturePending(),
            });
        }

        // Collider wireframes (F20), built in the modes that observe a live world. It draws what the
        // collision build produced, and says so loudly when the mode built none rather than
        // rendering an empty overlay.
        if ((spec.Kind.Freecam || spec.Kind.AnimLab || spec.Kind.Fly) && plane != null)
        {
            var planeColliders = new List<(Node3D, PlaneCollider)>();
            foreach (var rig in rigs)
            {
                // ⚠ Collider.Parts.Local is in the plane MODEL's parent frame, not the model's own.
                // The model root carries its own GameZ transform, so boxes drawn as its children
                // would apply it twice.
                if (rig.Controller is { Collider: { } airframe, PlaneModel: { } } controller)
                {
                    planeColliders.Add((controller, airframe));
                }
            }
            worldRoot.AddChild(new ColliderOverlay(plane, _in.BuildsCollision)
            {
                DebugShow = spec.Labs.ShowColliders,
                Planes = planeColliders,
                // What each surface id resolves to on contact, asked of this session's own program.
                // The overlay colours by the id a touch will select, and the bound program decides
                // which ids have a def of their own.
                ResolvedSurfaceIds = state.CrashProgram != null
                    ? EffectCatalogue.ResolvedSurfaceIds(state.CrashProgram)
                    : null,
            });
            Log.Info("world", $"collider overlay ready (F20){(_in.BuildsCollision ? "" : ", but this mode built NO collision; relaunch with --collision")}");

            // Colour-by-class overlay (F21): same mode set as the collider overlay, since it reads
            // the same live world, a findable-targets view, not a collision one.
            worldRoot.AddChild(new ClassOverlay(plane, state.Gamez, state.WorldRuntime)
            {
                DebugShow = spec.Labs.ShowClassOverlay,
            });
            Log.Info("world", $"class overlay ready (F21)");
        }
        else if (spec.Labs.ForceCollision && spec.Kind.WorldMode)
        {
            // The static viewer builds the bodies but no overlay, so it says so rather than leaving
            // F20 to do nothing.
            Log.Info("world", $"--collision built the world's colliders, but the F20 collider overlay is not built in this mode, use --freecam to see them");
        }

        // Map-edge tile grid (--debug-tilegrid, flag-only). Gated on the extender rather than a
        // mode list, because "there is a continuation to colour" is exactly the precondition.
        if (edgeExtender != null && plane != null)
        {
            worldRoot.AddChild(new TileGridOverlay(plane, edgeExtender)
            {
                DebugShow = spec.Labs.ShowTileGrid,
            });
            Log.Info("world", $"tile-grid overlay ready (--debug-tilegrid)");
        }
        else if (spec.Labs.ShowTileGrid)
        {
            Log.Warn("world", $"--debug-tilegrid: this mode builds no map-edge continuation, so there is no tile grid to colour (it exists in --fly, --freecam, and a --sky-zone viewer)");
        }

        // Node-name labels (T), in both the viewer and flight, over the whole session subtree, so
        // the world and the aircraft are labelled alike. Off until pressed, and it builds nothing
        // until then. In splitscreen the selection follows P1 but the labels render in every pane.
        var flownPlanes = new List<Node3D>();
        foreach (var rig in rigs)
            if (rig.Controller?.PlaneModel is { } flown)
                flownPlanes.Add(flown);
        worldRoot.AddChild(new NodeLabels(worldRoot, rigs.Count > 0 ? rigs[0].Camera : _in.Camera)
        {
            InitialMode = spec.Labs.DebugNames == null ? NodeLabels.Mode.Off : NodeLabels.ParseMode(spec.Labs.DebugNames),
            // The flown aircraft sits metres from the camera while the world is hundreds of
            // metres away, so without this it wins every label slot. Empty in --viewer, where
            // the parked aircraft IS the subject.
            Deprioritise = flownPlanes,
        });
    }

    /// <summary>F13 / <c>--debug-ainets</c>: the chapter's AI patrol nets under the world subject,
    /// with each patrolling AI's live leash. The original never renders this route data
    /// (docs/formats/ai-nets.md). It is built before any AI exists, so the aircraft and the
    /// trailer offsets come through suppliers. Chapter-scoped data, so the caller skips it on a
    /// <c>--node=</c> stage.</summary>
    public void BuildAiNetsOverlay(BuildState state, Node3D plane,
        Func<IReadOnlyList<FlightController>> aiPlanes, Func<NetTrailerTargets?> trailers, Func<IReadOnlyList<AiNet>>? netsInstead = null)
    {
        var spec = _in.Spec;
        plane.AddChild(new AiNetsOverlay(state.ChapterZrdr, spec.World.Chapter)
        {
            NetsInstead = netsInstead,
            DebugShow = spec.Labs.DebugAiNets != null,
            Filter = spec.Labs.DebugAiNets ?? "",
            CollectLeashes = into =>
            {
                foreach (var ai in aiPlanes())
                {
                    if (ai is { InPlay: true } && ai.Pilot is { Patrol: { CurrentIndex: >= 0 } patrol } pilot)
                    {
                        into.Add(new AiNetLeash(ai.WorldPosition, patrol.CurrentTarget,
                            patrol.Net.Id, pilot.SteeringPatrol));
                    }
                }
            },
            CollectRides = into =>
            {
                foreach (var ai in aiPlanes())
                {
                    if (ai is { InPlay: true } && ai.Pilot?.Patrol is { } patrol)
                    {
                        into.Add(new AiNetRide(patrol.Net, patrol.Carry(Vector3.Zero)));
                    }
                }
            },
            // An anchored net is drawn where it actually is, not where the file says. Zero until
            // the rigs are built, which is before anything flies it.
            TrailerOffsetOf = net => trailers()?.OffsetOf(net) ?? Vector3.Zero,
        });
    }

    /// <summary>The flight's debug keys over the live field. F15 shows who is aiming at whom, F17
    /// kills player 1's target, and F16 marks every live aircraft on every pane's targeting HUD.
    /// Each reads through a supplier: waves, spawns and deaths change the field after the build,
    /// and a pane's HUD is built after this call.</summary>
    public void BuildFlightDebugOverlays(IReadOnlyList<PlayerRig> rigs,
        Func<IReadOnlyList<TurretController>> turrets, Func<IReadOnlyList<FlightController>> aircraft,
        Func<AnimRuntime?> world)
    {
        var worldRoot = _in.WorldRoot;
        worldRoot.AddChild(new TargetingOverlay(turrets, aircraft)
        {
            DebugShow = _in.Spec.Labs.DebugTargets,
        });

        // P1-only, the same precedent F19/F51 set for a single-pane debug tool: the playtester's
        // escape hatch when a stray enemy blocks an objective chain.
        worldRoot.AddChild(new DebugKillTarget(() => rigs.Count > 0 ? rigs[0].Controller : null, world));

        worldRoot.AddChild(new DebugMarkerToggle(() =>
        {
            var huds = new List<Flight.Hud.TargetHud>();
            foreach (var rig in rigs)
            {
                if (rig.Controller?.PilotHud.TargetHud is { } hud)
                {
                    huds.Add(hud);
                }
            }

            return huds;
        }));
    }

    // A parked stage prop: the named aircraft in the Fortune Hunters livery with no FlightController.
    // It carries its docking-hook group so a hook definition resolves on it. Unparented.
    private static (Node3D Model, int MeshInstances) ParkedProp(BuildState state, LiveryResolver livery, string plane)
    {
        long mark = StartupProfile.Mark();
        var planesGamez = state.Data.Planes ?? throw new System.IO.FileNotFoundException("the game data holds no planes.zbd");
        StartupProfile.Record("gamez", mark);
        mark = StartupProfile.Mark();
        var builder = new PlaneBuilder(planesGamez, state.Textures,
            scheme: livery.SchemeFor(0, state.Zrdr, livery.NewPaintRng(), livery.PatternsForPlane(planesGamez, plane), plane: plane),
            patterns: livery.Patterns, dockingHook: true);
        var model = builder.Build(plane);
        StartupProfile.Record("plane", mark);
        return (model, builder.MeshInstanceCount);
    }

    /// <summary>What one session's labs are built over.</summary>
    internal sealed class Inputs
    {
        public SessionSpec Spec = null!;
        public Node3D WorldRoot = null!;
        // The persistent main camera, sun and Environment the Launcher owns.
        public Camera3D Camera = null!;
        public DirectionalLight3D Sun = null!;
        public Godot.Environment? Env;
        public EffectAmbience Ambience = null!;
        // Whether a scripted capture is pending, which hides the labs' panels from the shot.
        public Func<bool> CapturePending = null!;
        public Func<IReadOnlyList<Node3D>> LockCandidates = null!;
        // Whether this session builds colliders, the one definition every lab reads.
        public bool BuildsCollision;
    }
}
