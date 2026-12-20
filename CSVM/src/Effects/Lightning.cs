using System;
using System.Collections.Generic;

namespace CSVM.Effects;

/// <summary>A storm's lightning: flashes on a seeded timer, each a short rise in light with one or two flickers and a
/// decay. It draws no bolt and damages nothing. <c>WeatherRig</c> steps one per session off
/// <see cref="CSVM.Utils.Rng.Lightning"/> while the flown weather kind names a flash rate.
/// The rig lights the fog, the ground, the clouds and the dome by <see cref="Intensity"/>. Engine-free.
/// ⚠ Photosensitivity: a stroke rises over <see cref="RiseSeconds"/>, never in one frame, a flash holds at most
/// <see cref="MaxStrokes"/> strokes, and two flashes stand at least <see cref="MinGapSeconds"/> apart.</summary>
public sealed class Lightning
{
    /// <summary>The strongest a flash gets: <see cref="Intensity"/> never passes it.</summary>
    public const float PeakCap = 1f;

    /// <summary>A stroke's rise from dark to its peak, seconds: three frames at 60 a second.</summary>
    public const float RiseSeconds = 0.05f;

    /// <summary>The most strokes in one flash: the first and up to two flickers.</summary>
    public const int MaxStrokes = 3;

    /// <summary>The least time from one flash's start to the next, seconds, whatever the rate.</summary>
    public const float MinGapSeconds = 2f;

    /// <summary>The nearest and farthest a flash stands from the eye, metres along the ground.</summary>
    public const float NearM = 800f, FarM = 6000f;

    // A stroke is dark again once its light falls under this.
    private const float Dark = 0.01f;

    private readonly Random _rng;
    private readonly float _meanGap;
    private readonly List<(double At, float Peak, float Decay)> _strokes = new();
    // The clock and the next flash's start in doubles, so an hours-long sortie still steps whole frames.
    private double _clock;
    private double _next;

    /// <param name="perMinute">Flashes a minute, the weather record's <c>lightning</c>.</param>
    /// <param name="rng">The draw stream, so a pinned run repeats its flashes.</param>
    public Lightning(float perMinute, Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perMinute);
        _rng = rng;
        _meanGap = 60f / perMinute;
        // The first flash comes early, so a short sortie sees one.
        _next = _meanGap * Draw(0.1f, 0.6f);
    }

    /// <summary>Seconds stepped since the sky was loaded, the clock <see cref="Flash.Time"/> reads.</summary>
    public float Time => (float)_clock;

    /// <summary>The flash's light now, 0 between flashes and at most <see cref="PeakCap"/>.</summary>
    public float Intensity { get; private set; }

    /// <summary>The flash last begun, null before the first.</summary>
    public Flash? Last { get; private set; }

    /// <summary>One stroke's light <paramref name="since"/> seconds after it began: a smooth rise to
    /// <paramref name="peak"/>, then a decay of time constant <paramref name="decay"/>.</summary>
    public static float Stroke(float since, float peak, float decay)
    {
        if (since <= 0f)
            return 0f;
        if (since < RiseSeconds)
        {
            float t = since / RiseSeconds;
            return peak * t * t * (3f - (2f * t));
        }
        return peak * MathF.Exp(-(since - RiseSeconds) / decay);
    }

    /// <summary>Advances the clock by <paramref name="dt"/> seconds and returns the flash that began in the step, else null.</summary>
    public Flash? Step(float dt)
    {
        _clock += dt;
        Flash? begun = null;
        if (_clock >= _next)
        {
            begun = Last = Strike(_next);
            _next += MathF.Max(_meanGap * Draw(0.3f, 1.7f), MinGapSeconds);
        }
        float light = 0f;
        foreach (var (at, peak, decay) in _strokes)
            light = MathF.Max(light, Stroke((float)(_clock - at), peak, decay));
        Intensity = light < Dark ? 0f : MathF.Min(light, PeakCap);
        return begun;
    }

    // One flash at `time`: its strength, where it stands, and its strokes. Every draw of a flash is made here, in this order.
    private Flash Strike(double time)
    {
        _strokes.Clear();
        float strength = Draw(0.55f, PeakCap);
        float bearing = Draw(0f, MathF.Tau);
        float distance = Draw(NearM, FarM);
        int flickers = _rng.Next(1, MaxStrokes);
        double at = time;
        float end = 0f;
        for (int i = 0; i <= flickers; i++)
        {
            // A flicker follows the stroke before it by 70 to 160 ms, weaker, on a decay of its own.
            float peak = i == 0 ? strength : strength * Draw(0.35f, 0.8f);
            float decay = Draw(0.04f, 0.09f);
            at += i == 0 ? 0f : Draw(0.07f, 0.16f);
            _strokes.Add((at, peak, decay));
            end = MathF.Max(end, (float)(at - time) + RiseSeconds + (decay * MathF.Log(peak / Dark)));
        }
        return new Flash((float)time, strength, bearing, distance, end);
    }

    private float Draw(float from, float to) => from + ((to - from) * (float)_rng.NextDouble());

    /// <summary>One flash. <see cref="Time"/> is its start on <see cref="Lightning.Time"/>'s clock, <see cref="Strength"/>
    /// its first stroke's peak, at most <see cref="PeakCap"/>. <see cref="Bearing"/> (radians from +Z toward +X) and <see cref="Distance"/>
    /// (metres along the ground) say where it stands from the eye. <see cref="Duration"/> is its length in seconds.</summary>
    public readonly record struct Flash(float Time, float Strength, float Bearing, float Distance, float Duration);
}
