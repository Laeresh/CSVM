using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.Effects;

/// <summary>A storm's lightning: flashes on a seeded timer, each a short rise in light with one or two flickers and a
/// decay. It damages nothing. <c>WeatherRig</c> steps one per session off
/// <see cref="CSVM.Utils.Rng.Lightning"/> while the flown weather kind names a flash rate.
/// The rig lights the fog, the ground, the clouds and the dome by <see cref="Intensity"/>, and draws
/// <see cref="Bolt"/>'s channels through <see cref="LightningBolt"/>. Engine-free.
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

    /// <summary>The farthest any point of a bolt stands from the vertical under its top, as a share of its drop.</summary>
    public const float BoltSpread = 0.75f;

    // TUNE: a bolt's shape. A piece's middle moves aside by up to a share of the piece's length, and each half's again.
    // Pieces under BoltKinkM take the larger share, so the channel wanders at large and kinks sharply up close.
    private const float BoltSway = 0.14f;
    private const float BoltKink = 0.26f;
    private const float BoltKinkM = 150f;
    private const int MainLevels = 6;
    private const int ForkLevels = 4;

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

    /// <summary>The bolt of <paramref name="flash"/>: its main channel first, from the origin down <paramref name="drop"/>
    /// metres. Two to four forks and their twigs follow, which end in the air. Every point lies within
    /// <see cref="BoltSpread"/> times the drop of the vertical under the origin, and none below the main channel's foot.
    /// The shape is a function of the flash alone, so it takes no draw from the flash's own stream.</summary>
    public static List<Channel> Bolt(Flash flash, float drop)
    {
        var rng = new Random(unchecked((BitConverter.SingleToInt32Bits(flash.Time) * 31)
            ^ (BitConverter.SingleToInt32Bits(flash.Bearing) * 397) ^ BitConverter.SingleToInt32Bits(flash.Distance)));
        float Roll(float from, float to) => from + ((to - from) * (float)rng.NextDouble());
        var foot = new Vector3(Roll(-0.1f, 0.1f) * drop, -drop, Roll(-0.1f, 0.1f) * drop);
        var main = Jagged(rng, Vector3.Zero, foot, MainLevels);
        var channels = new List<Channel> { new(main, 1f) };
        int forks = rng.Next(2, 5);
        for (int i = 0; i < forks; i++)
        {
            // A fork leaves the upper three quarters of the channel and runs down and outward over part of the height left.
            var fork = Fork(main[rng.Next(main.Length / 10, main.Length * 3 / 4)], Roll(0.3f, 0.6f), ForkLevels);
            channels.Add(new Channel(fork, Roll(0.35f, 0.6f)));
            if (rng.Next(2) == 0)
                channels.Add(new Channel(Fork(fork[rng.Next(4, 12)], Roll(0.15f, 0.3f), ForkLevels - 1), Roll(0.2f, 0.35f)));
        }
        // The rare fork that strays past the spread is pulled back onto it.
        foreach (var channel in channels)
        {
            for (int i = 0; i < channel.Points.Length; i++)
            {
                var p = channel.Points[i];
                float over = MathF.Sqrt((p.X * p.X) + (p.Z * p.Z)) / (BoltSpread * drop);
                if (over > 1f)
                    channel.Points[i] = new Vector3(p.X / over, p.Y, p.Z / over);
            }
        }
        return channels;

        Vector3[] Fork(Vector3 from, float share, int levels)
        {
            float length = (drop + from.Y) * share, tilt = Roll(0.35f, 0.75f), turn = Roll(0f, MathF.Tau);
            var along = new Vector3(MathF.Sin(tilt) * MathF.Cos(turn), -MathF.Cos(tilt), MathF.Sin(tilt) * MathF.Sin(turn));
            return Jagged(rng, from, from + (along * length), levels);
        }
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

    // A channel from `from` to `to` in 2^levels pieces, each piece's middle moved level by its share of the piece's length.
    private static Vector3[] Jagged(Random rng, Vector3 from, Vector3 to, int levels)
    {
        var points = new Vector3[(1 << levels) + 1];
        points[0] = from;
        points[^1] = to;
        for (int step = points.Length - 1; step > 1; step /= 2)
        {
            for (int i = step / 2; i < points.Length; i += step)
            {
                var (a, b) = (points[i - (step / 2)], points[i + (step / 2)]);
                float length = (b - a).Length(), turn = MathF.Tau * (float)rng.NextDouble();
                float reach = (length < BoltKinkM ? BoltKink : BoltSway) * length * MathF.Sqrt((float)rng.NextDouble());
                points[i] = ((a + b) * 0.5f) + new Vector3(MathF.Cos(turn) * reach, 0f, MathF.Sin(turn) * reach);
            }
        }
        return points;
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

    /// <summary>One channel of a bolt: its points from the cloud end down, in metres from the bolt's top.
    /// Its light is a share of the main channel's.</summary>
    public readonly record struct Channel(Vector3[] Points, float Light);

    /// <summary>One flash. <see cref="Time"/> is its start on <see cref="Lightning.Time"/>'s clock, <see cref="Strength"/>
    /// its first stroke's peak, at most <see cref="PeakCap"/>. <see cref="Bearing"/> (radians from +Z toward +X) and <see cref="Distance"/>
    /// (metres along the ground) say where it stands from the eye. <see cref="Duration"/> is its length in seconds.</summary>
    public readonly record struct Flash(float Time, float Strength, float Bearing, float Distance, float Duration);
}
