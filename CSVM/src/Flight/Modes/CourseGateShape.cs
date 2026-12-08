using Godot;

namespace CSVM.Flight.Modes;

/// <summary>
/// Every dimension a course gate is drawn with, in the gate's own frame (<see cref="CourseMotion.Rest"/>).
/// It covers the course pylons' places and taper, a ring's tube, and a tower gate's towers. The meshes
/// (<see cref="CourseVisuals"/>) read these, and so must anything that tests a touch against them, so the
/// two cannot drift apart. Engine-free. Every value is a remake-only look, tuned at the controls.
/// </summary>
public static class CourseGateShape
{
    /// <summary>A course pylon's base and top radius as fractions of its height.</summary>
    public const float PylonBaseShare = 0.09f;

    public const float PylonTopShare = 0.025f;

    /// <summary>The ripple's amplitude at a course pylon's top, metres; the base stands still.</summary>
    public const float RippleM = 0.25f;

    /// <summary>A ring's tube radius as a fraction of its diameter, at least <see cref="MinTubeM"/>.
    /// The tube lies outside the diameter, which is the clear opening. The share is half the depth of
    /// the zep ring model's flat rim (<c>data/race_gate_models/zep_ring.py</c>), so the tube covers it.</summary>
    public const float TubeShare = 0.0184f;

    public const float MinTubeM = 0.5f;

    /// <summary>A tower's square base: its side and its top as fractions of the gate's height, so a
    /// tower keeps racegate.obj's slender proportions at any width. The sizes are measured and rebuilt closed.</summary>
    public const float TowerBaseSide = 0.2231f;

    public const float TowerBaseTop = 0.4463f;

    /// <summary>The tapered shaft over the base: its side where it leaves the base and at its top. Its
    /// top's height follows, all as the base's fractions are.</summary>
    public const float TowerShaftFootSide = 0.2167f;

    public const float TowerShaftTopSide = 0.1116f;

    public const float TowerShaftTop = 0.9721f;

    /// <summary>The cap's side, a fraction of the height; it runs from the shaft's top to the gate's height.</summary>
    public const float TowerCapSide = 0.1255f;

    /// <summary>The base centre of course pylon <paramref name="side"/> (0 left, 1 right): local x is
    /// minus or plus half the width, on the gate's base.</summary>
    public static Vector3 PylonBase(CourseGate gate, int side) => new((side == 0 ? -0.5f : 0.5f) * gate.Width, 0f, 0f);

    /// <summary>The middle of the gate's opening: a pylon or tower gate's half height over its base, a ring's centre.</summary>
    public static Vector3 OpeningCentre(CourseGate gate) =>
        gate.IsRing ? Vector3.Zero : new Vector3(0f, 0.5f * gate.Height, 0f);

    public static float PylonBaseRadius(CourseGate gate) => PylonBaseShare * gate.Height;

    public static float PylonTopRadius(CourseGate gate) => PylonTopShare * gate.Height;

    public static float TubeRadius(CourseGate gate) => Mathf.Max(TubeShare * gate.Diameter, MinTubeM);

    /// <summary>The radius of the tube's centreline about the ring's centre.</summary>
    public static float TubeCentreline(CourseGate gate) => (0.5f * gate.Diameter) + TubeRadius(gate);

    /// <summary>The middle of tower <paramref name="side"/> (0 left, 1 right) on the gate's base: each
    /// tower's inner face stands at half the width.</summary>
    public static Vector3 TowerBase(CourseGate gate, int side) =>
        new((side == 0 ? -1f : 1f) * ((0.5f * gate.Width) + (0.5f * TowerBaseSide * gate.Height)), 0f, 0f);
}
