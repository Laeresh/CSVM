using CSVM.Effects;
using CSVM.Flight.Ai;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Mech3;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>What one aircraft shows and sounds like beyond its model. That is the audio, the
/// wobble, the animated parts, the smoke and speed cues, the livery and the damage
/// visuals. An assembler sets each part once at the build, and any part a model lacks stays null.
/// The aircraft advances them and resets them on a respawn; none of them decides flight.</summary>
public sealed class AircraftPresentation
{
    /// <summary>Own-plane sound, if the sound archive was found (add as a child too).</summary>
    public FlightAudio? Audio { get; set; }

    /// <summary>The positional twin of <see cref="Audio"/>: engine loops on 3D emitters, culled by
    /// distance. An AI-flown aircraft or a seat with no pane on this machine carries it instead of
    /// <see cref="Audio"/>. Never both, own-ship audio is non-positional by design, and a rig with a person
    /// in it on this machine takes <see cref="Audio"/>.</summary>
    public AiEngineAudio? EngineAudio { get; set; }

    /// <summary>The weapon half of that positional pair: the gun loop and the dry cue on 3D
    /// emitters, culled by each cue's own authored audible distance. Separate from
    /// <see cref="EngineAudio"/>, whose contract is the engine slots alone.</summary>
    public AiWeaponAudio? WeaponAudio { get; set; }

    /// <summary>The wobble oscillators. Null when no rig assembly ran (parked lab planes).</summary>
    public PlaneShake? Shake { get; set; }

    /// <summary>The pivot <see cref="Shake"/> turns, the node the assembler hung the model under.</summary>
    public Node3D? ShakePivot { get; set; }

    /// <summary>Spins the plane's propeller/rotor blur discs; advanced each frame,
    /// throttle-scaled. Null if the model has no propeller nodes.</summary>
    public PropAnimator? Props { get; set; }

    /// <summary>Flashes the plane's wingtip flares on the original's 1.5 s cycle; advanced
    /// each frame. Null if the model has no wing-flare nodes.</summary>
    public WingLightBlinker? WingLights { get; set; }

    /// <summary>The exhaust smoke a commanded lever ahead of the live one streams; advanced on
    /// each sim step, the clock the lever slews on. Null if the model has no exhaust nodes.</summary>
    public ExhaustSmoke? ExhaustSmoke { get; set; }

    /// <summary>The chapter-authored pale speed wisps spawned ahead of this aircraft; one private
    /// instance per rendered player view.</summary>
    public SpeedCue? SpeedCue { get; set; }

    /// <summary>The enhanced presentation's wind streaks around this pane's camera, drawn over the
    /// authored wisps; null on the faithful path. One instance per rendered player view.</summary>
    public WindStreaks? WindStreaks { get; set; }

    /// <summary>Deflects the plane's ailerons/elevators/rudders with stick input;
    /// advanced each frame. Null if the model has no control-surface nodes.</summary>
    public ControlSurfaceAnimator? Surfaces { get; set; }

    /// <summary>Moves the stick, pedals and levers a model pack puts in the cockpit; advanced each
    /// frame beside <see cref="Surfaces"/>. Null where the interior has none.</summary>
    public CockpitControlAnimator? CockpitControls { get; set; }

    /// <summary>Visible damage: torn-skin pdpanel flips and the authored damage-stage anims,
    /// driven from the data's injure_anims thresholds through the rig runtime. Optional.</summary>
    public DamageVisuals? Visuals { get; set; }

    /// <summary>The livery this aircraft's model was painted with, set once by whichever assembler
    /// built it. An airframe swap reads it back to carry a captured rig's own scheme onto the rig
    /// it rebuilds (docs/formats/anim-definitions/cutscenes.md).</summary>
    public PaintScheme? Scheme { get; set; }

    /// <summary>Whether this aircraft was built under the ShippedSkins reading. That is a roster spawn
    /// on another team than the player's, with no default pattern of its own. A swap carries it
    /// beside <see cref="Scheme"/>, and must not fall back to this pilot's default livery.</summary>
    public bool ShippedSkins { get; set; }

    /// <summary>The painter that composited <see cref="Scheme"/> onto this aircraft's skins, null
    /// when it flies the bare shipped textures. A swap suite reads its painted output.</summary>
    public PlanePainter? Painter { get; set; }
}
