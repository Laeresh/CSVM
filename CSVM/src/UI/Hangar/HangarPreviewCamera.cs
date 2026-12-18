using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.UI.Hangar;

/// <summary>A side of the plane a camera can look straight at. The nose points up where it looks from the top or the
/// bottom, so letters across the wings are upright, as on real planes.</summary>
public enum HangarPreviewSide
{
    Left,
    Right,
    Front,
    Back,
    Top,
    Bottom,
}

/// <summary>
/// The hangar's live plane picture's orbit, engine-free. Its <see cref="Yaw"/> turns about the
/// vertical axis, 0 in front of the nose and positive toward +X. Its <see cref="Pitch"/> is the
/// height above the plane's horizontal plane. It turns on its own, swings to a focus and holds it,
/// follows a drag, and after either eases back into the turn. A still one can also come nearer to a point
/// of the plane, and look straight at a <see cref="HangarPreviewSide"/> without perspective. Every number is TUNE.
/// </summary>
public sealed class HangarPreviewCamera
{
    /// <summary>The turntable's rate, radians a second.</summary>
    public const float TurnRate = 0.3f;

    /// <summary>The pitch the turntable settles to, a little above the wings.</summary>
    public const float RestPitch = 0.3f;

    /// <summary>The yaw a fresh camera starts on, a three-quarter view off the nose.</summary>
    public const float StartYaw = 0.75f;

    /// <summary>How long a focus holds before the turntable resumes, seconds.</summary>
    public const float FocusHold = 4f;

    /// <summary>How long a released drag holds before the turntable resumes, seconds.</summary>
    public const float DragIdle = 1.5f;

    /// <summary>How far the pitch may go either way, short of straight up or down. A still camera goes all the way.</summary>
    public const float MaxPitch = 1.3f;

    /// <summary>The nearest a still camera comes to what it turns about, metres.</summary>
    public const float Nearest = 0.6f;

    /// <summary>The <see cref="Lens"/> that looks at a side, some 1.5 degrees: what lies a metre nearer shows under 0.5 %
    /// larger. ⚠ Godot's camera takes no field of view under 1 degree.</summary>
    public const float LongLens = 0.05f;

    /// <summary>The seconds a still camera takes to a side, and back to its normal lens.</summary>
    public const float SwingSeconds = 0.3f;

    // The share of the view a fitted plane takes.
    private const float Fitted = 0.95f;

    // The rate a swing closes on its target, per second. Then how long the turn takes to reach
    // full speed again, so a resume never jerks.
    private const float Ease = 4f;
    private const float SpinUp = 1.5f;

    private float _hold;
    private float _spin = 1f;
    private float? _yawTo;
    private float _pitchTo;

    // Where a still camera was when it was sent to its side, and for how long it has been on its way. Its distance counts
    // in the normal lens's metres, so another lens shows the plane as large.
    private (float Yaw, float Pitch, float YawTo, Vector3 Pivot, float? Distance)? _swing;
    private float _swung;
    private float? _distance;

    /// <summary>The camera's angle about the vertical axis, wrapped to one turn.</summary>
    public float Yaw { get; private set; } = StartYaw;

    /// <summary>The camera's height angle.</summary>
    public float Pitch { get; private set; } = RestPitch;

    /// <summary>Whether the camera stays where it was left, as the paint editor needs, instead of turning on its own.</summary>
    public bool Still { get; set; }

    /// <summary>The point the camera looks at and turns about, seen from the plane's middle. That middle until
    /// <see cref="ZoomAt"/>.</summary>
    public Vector3 Pivot { get; private set; }

    /// <summary>The side a still camera looks at or is on its way to, or null once it has been turned away.</summary>
    public HangarPreviewSide? Side { get; private set; }

    /// <summary>How wide the camera sees against its normal lens, as tangents: 1, or <see cref="LongLens"/> on a side.</summary>
    public float Lens { get; private set; } = 1f;

    /// <summary>The camera's axes, also straight above and below, where the yaw turns the picture.</summary>
    public Basis Axes
    {
        get
        {
            var (across, back) = (new Vector3(-MathF.Cos(Yaw), 0f, -MathF.Sin(Yaw)), Back);
            return new Basis(across, back.Cross(across), back);
        }
    }

    /// <summary>The direction from <see cref="Pivot"/> to the camera.</summary>
    public Vector3 Back => Toward(Yaw, Pitch);

    /// <summary>Whether the turntable is running, rather than a focus or a drag holding.</summary>
    public bool Turning => !Still && _hold <= 0f;

    /// <summary>The angles <paramref name="focus"/> looks from, the side nearest <paramref name="yaw"/>
    /// where either side shows it. <paramref name="portSide"/> is the sign of X the left wing lies on.
    /// Null for <see cref="HangarPreviewFocus.None"/>.</summary>
    public static (float Yaw, float Pitch)? Aim(HangarPreviewFocus focus, float yaw, float portSide)
    {
        float side = MathF.Sign(Wrap(yaw)) is 0 ? 1f : MathF.Sign(Wrap(yaw));
        return focus switch
        {
            HangarPreviewFocus.LeftWing => (0.7f * portSide, -0.45f),
            HangarPreviewFocus.RightWing => (-0.7f * portSide, -0.45f),
            HangarPreviewFocus.Nose => (1.2f * side, 0.15f),
            HangarPreviewFocus.Tail => (2.3f * side, 0.2f),
            HangarPreviewFocus.Wing => (0.9f * side, 1f),
            _ => null,
        };
    }

    /// <summary>The direction to a camera at these angles.</summary>
    public static Vector3 Toward(float yaw, float pitch) => new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));

    /// <summary>The angles that look straight at a side.</summary>
    public static (float Yaw, float Pitch) Aim(HangarPreviewSide side) => side switch
    {
        HangarPreviewSide.Left => (-MathF.PI / 2f, 0f),
        HangarPreviewSide.Right => (MathF.PI / 2f, 0f),
        HangarPreviewSide.Front => (0f, 0f),
        HangarPreviewSide.Back => (MathF.PI, 0f),
        HangarPreviewSide.Top => (MathF.PI, MathF.PI / 2f),
        _ => (0f, -MathF.PI / 2f),
    };

    /// <summary>The distance from the plane's middle at which all of <paramref name="points"/> show from here, with half
    /// the view's width and height given as tangents. It changes with the angle, so no angle cuts anything off.</summary>
    public float Fit(IReadOnlyList<Vector3> points, float across, float up)
    {
        var view = Axes;
        float far = 0.1f;
        foreach (var p in points)
        {
            far = MathF.Max(far, p.Dot(view.Z) + (MathF.Max(MathF.Abs(p.Dot(view.X)) / across, MathF.Abs(p.Dot(view.Y)) / up) / Fitted));
        }

        return far;
    }

    /// <summary>The camera's distance from <see cref="Pivot"/>, <paramref name="fit"/> until it has come nearer.</summary>
    public float Distance(float fit) => MathF.Min(_distance / Lens ?? fit, fit);

    /// <summary>Brings the camera nearer by <paramref name="factor"/> under 1, or takes it back. The point
    /// <paramref name="at"/>, seen from the plane's middle, stays where it shows. Back at <paramref name="fit"/> the
    /// whole plane shows again.</summary>
    /// <param name="radius">The plane's. The view never leaves it.</param>
    public void ZoomAt(Vector3 at, float factor, float fit, float radius)
    {
        float was = Distance(fit), now = MathF.Max(was * factor, MathF.Min(Nearest / Lens, fit));
        if (now >= fit)
        {
            ShowAll();
            return;
        }

        _distance = now * Lens;
        Pivot = (at + ((Pivot - at) * (now / was))).LimitLength(radius * (1f - (now / fit)));
    }

    /// <summary>Shows the whole plane again, from the same side.</summary>
    public void ShowAll() => (_distance, Pivot) = (null, Vector3.Zero);

    /// <summary>Sends a still camera straight in front of a side, with the whole plane in view.</summary>
    public void Look(HangarPreviewSide side)
    {
        (Side, _swung) = (side, 0f);
        _swing = (Yaw, Pitch, Yaw + Wrap(Aim(side).Yaw - Yaw), Pivot, _distance);
    }

    /// <summary>Swings to <paramref name="focus"/> and holds there for <see cref="FocusHold"/>.</summary>
    public void Focus(HangarPreviewFocus focus, float portSide)
    {
        if (Aim(focus, Yaw, portSide) is not { } aim)
        {
            return;
        }

        _yawTo = Yaw + Wrap(aim.Yaw - Yaw);
        _pitchTo = aim.Pitch;
        _hold = FocusHold;
        _spin = 0f;
    }

    /// <summary>Turns the camera by a drag's or a stick's angles, holding the turntable off until
    /// <see cref="DragIdle"/> after the last one.</summary>
    public void Orbit(float yaw, float pitch)
    {
        if (yaw == 0f && pitch == 0f)
        {
            return;
        }

        float most = Still ? MathF.PI / 2f : MaxPitch;
        Yaw = Wrap(Yaw + yaw);
        Pitch = Math.Clamp(Pitch + pitch, -most, most);
        (Side, _swing, _yawTo) = (null, null, null);
        _hold = DragIdle;
        _spin = 0f;
    }

    /// <summary>One step of <paramref name="dt"/> seconds.</summary>
    public void Advance(float dt)
    {
        if (Still)
        {
            Swing(dt);
            return;
        }

        float k = 1f - MathF.Exp(-Ease * dt);
        if (_hold > 0f)
        {
            _hold -= dt;
            if (_yawTo is { } yawTo)
            {
                Yaw += (yawTo - Yaw) * k;
                Pitch += (_pitchTo - Pitch) * k;
            }

            return;
        }

        _yawTo = null;
        _spin = MathF.Min(1f, _spin + (dt / SpinUp));
        Yaw = Wrap(Yaw + (TurnRate * _spin * dt));
        Pitch += (RestPitch - Pitch) * k * 0.5f;
    }

    // An angle brought into (-pi, pi], so a swing takes the short way round.
    private static float Wrap(float angle) => MathF.IEEERemainder(angle, MathF.Tau);

    // The lens changes while the camera turns, so the plane keeps its size and only its perspective goes or comes back.
    private void Swing(float dt)
    {
        Lens = Mathf.MoveToward(Lens, Side == null ? 1f : LongLens, (1f - LongLens) * dt / SwingSeconds);
        if (_swing is not { } from || Side is not { } side)
        {
            return;
        }

        _swung += dt;
        var (yaw, pitch) = Aim(side);
        if (_swung >= SwingSeconds)
        {
            (Yaw, Pitch, _swing) = (yaw, pitch, null);
            ShowAll();
            return;
        }

        float k = Mathf.SmoothStep(0f, 1f, _swung / SwingSeconds);
        (Yaw, Pitch, Pivot) = (Mathf.Lerp(from.Yaw, from.YawTo, k), Mathf.Lerp(from.Pitch, pitch, k), from.Pivot * (1f - k));
        _distance = from.Distance / (1f - k);
    }
}
