using System;
using Godot;

namespace CSVM.Effects;

/// <summary>What a weather kind sounds like: the rain and wind loops' levels at an eye's height, and each flash's
/// thunder clap, when and how loud. Levels are linear gains. A record whose rain, wind and lightning all
/// map to nothing is silent. Engine-free; <c>WeatherAudio</c> plays it.</summary>
public static class WeatherSound
{
    /// <summary>Metres a second a clap travels from its flash.</summary>
    public const float SpeedOfSound = 343f;

    /// <summary>TUNE: the rain amount at which the rain loop is at <see cref="RainGain"/>, a storm's.</summary>
    public const float RainFull = 2f;

    /// <summary>TUNE: the rain loop's level at <see cref="RainFull"/>. Far over 1 because the shipped loop is a quiet recording.
    /// Set with the wind and the clap to be heard beside a cockpit's engine.</summary>
    public const float RainGain = 32f;

    /// <summary>TUNE: the record's wind factor at and under which no wind loop plays (rain's), and the one at which it is
    /// at <see cref="WindGain"/> (a sandstorm's).</summary>
    public const float WindQuiet = 2f, WindFull = 5f;

    /// <summary>TUNE: the wind loop's level at <see cref="WindFull"/>.</summary>
    public const float WindGain = 3f;

    /// <summary>TUNE: the share of a sandstorm's wind left to an eye over its dust layer's top.</summary>
    public const float DustFloor = 0.2f;

    /// <summary>TUNE: a clap's level at full strength from a flash at <see cref="Lightning.NearM"/>.</summary>
    public const float ThunderGain = 3f;

    /// <summary>TUNE: the least and most seconds from a flash to its clap.</summary>
    public const float ClapLeastS = 1f, ClapMostS = 18f;

    /// <summary>The rain loop's level under the eye's band: 0 without falling rain. It grows as the root of the amount,
    /// as the sum of many unrelated drops does.</summary>
    public static float RainLevel(float amount) => amount > 0f ? MathF.Sqrt(MathF.Min(amount / RainFull, 1f)) * RainGain : 0f;

    /// <summary><paramref name="level"/> for an eye at <paramref name="eyeY"/>: it fades out through the band the rain
    /// field fades through. An empty band leaves it whole.</summary>
    public static float RainAt(float level, (float Bottom, float Top) band, float eyeY) =>
        band.Top > band.Bottom ? level * (1f - Mathf.SmoothStep(band.Bottom, band.Top, eyeY)) : level;

    /// <summary>The wind loop's level for the record's wind factor: 0 at and under <see cref="WindQuiet"/>.</summary>
    public static float WindLevel(float wind) => Math.Clamp((wind - WindQuiet) / (WindFull - WindQuiet), 0f, 1f) * WindGain;

    /// <summary><paramref name="level"/> for an eye at <paramref name="eyeY"/>. The world's wind is the same at every
    /// height. Only a dust layer moves it, down to <see cref="DustFloor"/> by the share the dust's light climbs by.</summary>
    public static float WindAt(float level, (float Bottom, float Top, float Sight)? dust, float eyeY) =>
        dust is var (bottom, top, _) ? level * Mathf.Lerp(1f, DustFloor, Mathf.SmoothStep(bottom, top, eyeY)) : level;

    /// <summary>When <paramref name="flash"/>'s clap plays, on its own clock: its distance over the speed of sound.</summary>
    public static float ClapAt(Lightning.Flash flash) => flash.Time + Math.Clamp(flash.Distance / SpeedOfSound, ClapLeastS, ClapMostS);

    /// <summary>The clap's level: the flash's strength, falling as the root of its distance, as a line source's does.</summary>
    public static float ClapLevel(Lightning.Flash flash) =>
        ThunderGain * flash.Strength * MathF.Sqrt(Lightning.NearM / MathF.Max(flash.Distance, Lightning.NearM));

    /// <summary>Which of <paramref name="count"/> claps plays, from the flash's own bits, so no stream is drawn.</summary>
    public static int ClapPick(Lightning.Flash flash, int count) =>
        (int)((uint)(BitConverter.SingleToInt32Bits(flash.Time) ^ BitConverter.SingleToInt32Bits(flash.Distance)) % (uint)count);
}
