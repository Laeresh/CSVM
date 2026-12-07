using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>One detected contact, as the airframe sweep and its centre-ray backstop both fill it.
/// It says where the aircraft touched, along what normal, which part reached it first and how far
/// along the motion it stopped. It holds no <c>Node</c>: the decision side asks only what kind of
/// aircraft was struck, and the caller keeps the collider for the applying.</summary>
public readonly record struct ContactReport
{
    /// <summary>The impact, in world space: the point the airframe touched.</summary>
    public Vector3 Impact { get; init; }

    /// <summary>The struck surface's normal. The centre-ray backstop has no surface normal of its
    /// own and reports the reversed motion instead, which is what makes it head-on.</summary>
    public Vector3 Normal { get; init; }

    /// <summary>Which of the swept airframe boxes reached the impact first, by its part name;
    /// <c>center</c> for the centre-ray backstop, which sweeps no boxes.</summary>
    public string Part { get; init; }

    /// <summary>The struck collider's parent/body name, for the death and graze log lines and for
    /// the crash def selection. Empty off world geometry carrying no live node.</summary>
    public string ColliderName { get; init; }

    /// <summary>How far along this frame's motion the airframe got before the contact, 0 to 1. The
    /// centre-ray backstop reports 1: it finds the hit but not where the boxes would have stopped.</summary>
    public float StopFraction { get; init; }

    /// <summary>Whether the struck object is another aircraft rig, which takes its share of the
    /// pair instead of being offered a shatter.</summary>
    public bool StruckIsAircraft { get; init; }

    /// <summary>Whether the struck aircraft's dispatch class <c>+0x67c</c> is 0 (<c>jet</c>) or 4
    /// (<c>wingman</c>), entity detection's test at <c>0x0048d360</c>. It
    /// decides the entity cut, the doom rule and both grace windows; a <c>heli</c> rig is an
    /// aircraft but not an aeroplane.</summary>
    public bool StruckIsAeroplane { get; init; }
}
