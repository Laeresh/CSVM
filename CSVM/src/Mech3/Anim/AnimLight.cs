using CSVM.Mech3;
using Godot;

namespace CSVM.Mech3.Anim;

// ---- LIGHT_STATE / LIGHT_ANIMATION ----

/// <summary>
/// One of the world's animated point lights. What the original did with these was modulate
/// the vertex lighting of nearby geometry; the visible flare at the light's own position is
/// separate gamez Facade geometry that already renders (C1's <c>docklight_flare</c> →
/// <c>dock_liteflare.tif</c>, <c>flame01</c> → <c>fire101.tif</c>). See
/// <see cref="WorldLights"/> for how the point term reaches the world and aircraft shaders.
/// </summary>
internal sealed class AnimLight
{
    public Node3D? Host;          // AT_NODE target, the light rides its world pose

    public string? HostName;      // the AT_NODE name Host was resolved from (see HandleLightState)

    public Vector3 Offset;        // AT_NODE's trailing offset, in the host's own frame

    public Color Color = new(1f, 1f, 1f);

    public float RangeMin, RangeMax;

    // The light's own scalars, at the defaults a fresh light node carries until an event authors
    // them; the point term scales by their sum (docs/org/vertexLighting.md, "Point lights").
    public float Ambient = 1f, Diffuse;

    public bool Active;

    // Declared by a def whose light the enhanced burst light stands in for
    // (AnimRuntime.LightReplacedAnimNames). Tracked and tweened as authored, never submitted.
    public bool Replaced;

    // A gun hit's flash, lit on a share of the rounds that strike. Reduce Flashing keeps it dark.
    public bool GunHit;

    // Reduce Flashing: the authored seconds between the events that switch this light on and off, and
    // the seconds it has stood. Zero length is a light that is no flash.
    public float FlashLength, FlashAge;

    // Whether that flash has been drawn since it was switched on, after which nothing cuts it.
    public bool FlashLit;

    // The widest range the flash has reached. Reduce Flashing draws that one, so a ramp that pulses
    // the range swells once with the rest.
    public float WidestMin, WidestMax;

    // LIGHT_ANIMATION: signed deltas applied over run_time (see HandleLightAnimation).
    public float TweenLeft;

    public Color ColorRate;

    public float MinRate, MaxRate;
}
