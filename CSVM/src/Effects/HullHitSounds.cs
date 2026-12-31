using System;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>
/// The sound of a hit on a zeppelin: a rip on canvas, a clank on a solid part, a dull knock at no
/// cost. A remake-only rule, laid over the original's own thud (<c>snd_grnd_bullet</c>), which plays
/// for every hit and which the hull's engines cover. The clank is the original's
/// <c>snd_metalbang</c>, a crane arm's sound, from its loud half and pitched up. No cloth sound ships
/// and no dull one clears the engines, so the rip and the knock are synthesised here once.
/// ⚠ Do not use the ricochets: they tell a pilot that their own plane is hit.
/// </summary>
public sealed partial class HullHitSounds : Node
{
    /// <summary>The installed sound the clank is made from, which a session prewarms.</summary>
    public const string MetalSource = "snd_metalbang";

    internal const string Rip = "hull_rip";
    internal const string Clank = "hull_clank";
    internal const string Knock = "hull_knock";

    /// <summary>TUNE: the players that take turns, so a hull under fire keeps a longest sound (0.38 s) of each kind going.</summary>
    internal const int Voices = 8;

    // All three carry as the original's thud does.
    private const string Like = "snd_grnd_bullet";

    // TUNE: the least sim seconds between two starts of one sound, so a gun pair's rounds read as one hit.
    private const double Spacing = 0.05;

    // TUNE: metalbang.wav's loud half starts here, seconds in, and plays this much faster.
    private const float ClankFrom = 0.13f;
    private const float ClankPitch = 1.6f;

    private const int Rate = 22050;

    // TUNE: three lengths, so a burst through canvas does not repeat one tear.
    private static readonly float[] RipSeconds = { 0.30f, 0.38f, 0.24f };
    private static readonly AudioStreamWav?[] Rips = new AudioStreamWav?[RipSeconds.Length];
    private static readonly string[] RipNames = { Rip + "1", Rip + "2", Rip + "3" };
    private static AudioStreamWav? _thump;

    private readonly WorldSounds? _sounds;
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[Voices];
    private readonly Random _rng = new(Rng.IntSeedFor(Rng.HullHits));

    private double _lastRip = double.NegativeInfinity;
    private double _lastClank = double.NegativeInfinity;
    private double _lastKnock = double.NegativeInfinity;
    private int _next;

    /// <summary>The hull's voices over the world's <paramref name="sounds"/>, silent without them.</summary>
    public HullHitSounds(WorldSounds? sounds)
    {
        Name = "hull_hit_sounds";
        _sounds = sounds;
        if (sounds == null)
            return;
        for (int i = 0; i < Voices; i++)
            AddChild(_voices[i] = new AudioStreamPlayer3D { AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled });
        for (int i = 0; i < Rips.Length; i++)
            sounds.Add(RipNames[i], Rips[i] ??= Tear(i + 1, RipSeconds[i]), Like);
        sounds.Add(Clank, sounds.StreamFor(MetalSource), Like);
        sounds.Add(Knock, _thump ??= Thump(), Like);
    }

    /// <summary>The sounds asked for so far, and the last one's name, for a suite.</summary>
    internal (int Count, string? Last) Asked { get; private set; }

    /// <summary>Plays <see cref="Rip"/>, <see cref="Clank"/> or <see cref="Knock"/> at a world point at sim time
    /// <paramref name="now"/>, unless one of its kind has just started. One out of everybody's earshot takes no turn.</summary>
    public void Play(string sound, Vector3 at, double now)
    {
        ref double last = ref sound == Rip ? ref _lastRip : ref sound == Clank ? ref _lastClank : ref _lastKnock;
        if (now - last < Spacing)
            return;
        Asked = (Asked.Count + 1, sound);
        if (_sounds == null)
            return;
        var voice = _voices[_next];
        float pitch = 0.9f + (0.2f * _rng.NextSingle());
        if (sound == Rip ? _sounds.PlayOn(voice, RipNames[_rng.Next(RipNames.Length)], at, pitch)
            : sound == Clank ? _sounds.PlayOn(voice, Clank, at, pitch * ClankPitch, ClankFrom)
            : _sounds.PlayOn(voice, Knock, at, pitch))
            (last, _next) = (now, (_next + 1) % Voices);
    }

    // Cloth tearing: threads part one after another, faster as the tear runs. Each is a short burst of noise
    // through a band-pass whose middle rises with them. A fixed seed, so every launch hears the same three.
    private static AudioStreamWav Tear(int seed, float seconds)
    {
        var rng = new Random(seed);
        int count = (int)(Rate * seconds);
        var wave = new float[count];
        float burst = 0f, low = 0f, band = 0f, soft = 0f, next = 0f, peak = 1e-6f;
        float fade = MathF.Exp(-1f / (Rate * 0.0022f));
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            if (i >= next)
            {
                burst = 0.3f + (0.7f * rng.NextSingle());
                next = i + (Rate / (110f + (330f * t)) * (0.4f + (1.2f * rng.NextSingle())));
            }

            burst *= fade;
            float noise = ((rng.NextSingle() * 2f) - 1f) * (burst + 0.06f);
            float f = 2f * MathF.Sin(MathF.PI * (1300f + (2600f * t)) / Rate);
            low += f * band;
            band += f * (noise - low - (0.9f * band));
            soft += 0.7f * (band - soft);
            wave[i] = soft * MathF.Min(1f, i / (Rate * 0.002f)) * MathF.Pow(1f - t, 0.6f);
            peak = MathF.Max(peak, MathF.Abs(wave[i]));
        }

        return Wav(wave, peak);
    }

    // TUNE: a blow on something thick, two low modes that die within a few hundredths of a second. They sit
    // above the bass of a hull's engines, which covers the original's thud, and well below the clank.
    private static AudioStreamWav Thump()
    {
        var wave = new float[(int)(Rate * 0.16f)];
        float peak = 1e-6f;
        for (int i = 0; i < wave.Length; i++)
        {
            float t = i / (float)Rate;
            wave[i] = ((0.65f * MathF.Sin(MathF.Tau * 760f * t) * MathF.Exp(-t / 0.03f))
                + (0.45f * MathF.Sin(MathF.Tau * 430f * t) * MathF.Exp(-t / 0.035f))) * MathF.Min(1f, t / 0.0015f);
            peak = MathF.Max(peak, MathF.Abs(wave[i]));
        }

        return Wav(wave, peak);
    }

    private static AudioStreamWav Wav(float[] wave, float peak)
    {
        var data = new byte[wave.Length * 2];
        for (int i = 0; i < wave.Length; i++)
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(wave[i] / peak * 0.9f * short.MaxValue));
        return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate };
    }
}
