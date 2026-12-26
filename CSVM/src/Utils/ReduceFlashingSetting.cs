using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.Utils;

/// <summary>
/// Whether flashing is reduced, one of <see cref="Words"/>, an aid for photosensitive players. On, no
/// gun lights anything (<c>Flight.Weapons.ProjectilePool</c>, <c>Mech3.Anim.LightChannel</c>) and
/// lightning is calm (<c>Effects.Lightning</c>). Explosion lights and full-screen colour flashes keep
/// their length and are softened by <see cref="Swell"/> and <see cref="Dim"/>. In <see cref="Lookup"/>,
/// <c>--reduce-flashing=</c> beats the saved <c>reduceFlashing</c> option, which beats the
/// <see cref="Key"/> config key, then <see cref="Default"/>. Under <c>--det</c> only the flag survives.
/// The GAME OPTIONS row and the first start's warning write it.
/// </summary>
public static class ReduceFlashingSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "accessibility.reduceFlashing";

    /// <summary>Everything flashes as it is drawn, and lightning strikes in overlapping flashes.</summary>
    public const string Off = "off";

    /// <summary>No gun light flashes, lightning is calm, and explosions and screen flashes are soft.</summary>
    public const string On = "on";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = Off;

    /// <summary>The brightest a softened flash gets, as a share of the drawn one. The reason for a third,
    /// and what the option covers: <c>docs/reduce-flashing.md</c>.</summary>
    public const float SoftPeak = 1f / 3f;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, On };

    /// <summary>The setting's registry entry, beaten by <c>--reduce-flashing=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.off", "settings.on");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether flashing is reduced now.</summary>
    public static bool Active => Word == On;

    /// <summary>The factor a flash of <paramref name="length"/> seconds is drawn at <paramref name="age"/>
    /// seconds in while <see cref="Active"/>. It rises once from zero to <see cref="SoftPeak"/> at the middle
    /// and falls back to zero at the end. A very short flash peaks lower. The flash keeps its length and has
    /// no edge.</summary>
    public static float Swell(float age, float length)
    {
        if (age <= 0f || age >= length)
            return 0f;
        // A shorter flash peaks lower, so none rises faster than one of 0.3 s: 0.058 of the light in a step at 60 a
        // second. Two that overlap, as an AP burst's lights do, then stay under the twelfth the suites allow.
        const float shortFlash = 0.3f;
        float sine = MathF.Sin(MathF.PI * age / length);
        return SoftPeak * MathF.Min(1f, length / shortFlash) * sine * sine;
    }

    /// <summary>A screen flash's colour with its brightest channel held to <see cref="SoftPeak"/>, the
    /// hue kept. A darker colour is returned as it is. The opacity is the caller's and stays, so the
    /// picture is hidden as long and as fully.</summary>
    public static Color Dim(Color colour)
    {
        float brightest = MathF.Max(colour.R, MathF.Max(colour.G, colour.B));
        if (brightest <= SoftPeak)
            return colour;
        float scale = SoftPeak / brightest;
        return new Color(colour.R * scale, colour.G * scale, colour.B * scale, colour.A);
    }

    private static WordSetting Register() => new(Key, Words, "--reduce-flashing")
    {
        SavedField = "reduceFlashing",
        LogName = "reduce_flashing",
        LabelSource = static () => ReduceFlashingSetting.Labels,
        Detail = static _ => Lines.Text("settings.reduce_flashing_detail"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
