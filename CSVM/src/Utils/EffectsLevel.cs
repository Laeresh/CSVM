using System;
using Godot;

namespace CSVM.Utils;

/// <summary>
/// The original's graphics EffectsLevel option, the detail setting that scales every clutter
/// fade. Its <c>detail.zrd</c> default is HIGH on any CPU over 600 MHz, so HIGH is the default
/// here too, overridable through the <c>graphics.effectsLevel</c> config key.
/// Decode: docs/formats/templates.md.
/// ⚠ HIGH is level 0 and the scale GROWS as the level drops: the engine multiplies it into the
/// squared camera distance, so MEDIUM fades clutter at half the authored metres and LOW at a
/// third. HIGH leaves the authored metres literal.
/// </summary>
public static class EffectsLevel
{
    /// <summary>The config key: <c>"high"</c>, <c>"medium"</c> or <c>"low"</c>.</summary>
    public const string Key = "graphics.effectsLevel";

    /// <summary>The shipped default on every machine this remake runs on.</summary>
    public const string Default = "high";

    /// <summary>Whether the authored short-range clutter fade applies at all. The original's fade
    /// is a performance measure, so this is the opt-out for a machine that would rather draw
    /// clutter out to the fog; default on, which is the decoded behaviour.</summary>
    public const string FadeKey = "graphics.clutterFarFade";

    /// <summary>The default for <see cref="FadeKey"/>: the fade the data authors.</summary>
    public const bool FadeDefault = true;

    /// <summary>The global shader uniform the level drives; declared in
    /// <c>csky_clutter_fade.gdshaderinc</c>, registered once by the launcher.</summary>
    public const string ShaderParam = "csky_clutter_fade_scale_sq";

    /// <summary>The scale the launcher registered as <see cref="ShaderParam"/>, 0 (never fades)
    /// until it does. Godot reads a global back only in the editor, so this is the one copy the
    /// runtime can ask.</summary>
    public static float RegisteredScaleSq { get; set; }

    /// <summary>The squared distance scale a level word sets, exactly the engine's own constants
    /// (1.0, 4.0, 9.0). False for a word the original does not know.</summary>
    public static bool TryClutterFadeScaleSq(string level, out float scaleSq)
    {
        switch (level.Trim().ToLowerInvariant())
        {
            case "high":
                scaleSq = 1f;
                return true;
            case "medium":
                scaleSq = 4f;
                return true;
            case "low":
                scaleSq = 9f;
                return true;
            default:
                scaleSq = 1f;
                return false;
        }
    }

    /// <summary>Whether the authored fade applies, per <see cref="FadeKey"/>.</summary>
    public static bool ClutterFarFadeEnabled() => Config.GetBool(FadeKey, FadeDefault);

    /// <summary>The scale a switch state and a level word run at, the whole resolution off Config.
    /// ⚠ Off is 0, a NEVER-fades scale rather than a fade-everything one: the shader multiplies it
    /// into the squared camera distance, so nothing ever reaches its near² and every stamp keeps
    /// full alpha and its full card, the same arm the engine's own far² of 0 takes.</summary>
    public static float ClutterFadeScaleSq(bool farFade, string level) => ClutterFadeScaleSq(farFade, level, 1f);

    /// <summary>As the two-argument overload, additionally pushed by <paramref name="fogScale"/>
    /// (<c>WeatherRig.EnhancedFogScale()</c>, identity in original mode). ⚠ DIVIDED, and squared:
    /// the shader multiplies this scale into the squared camera distance, so a larger scale fades
    /// SOONER; pushing the fade out by the fog factor means shrinking the scale by its square. The
    /// clutter then reaches as far out as the pushed fog instead of standing at its authored
    /// distance underneath it.</summary>
    public static float ClutterFadeScaleSq(bool farFade, string level, float fogScale)
    {
        if (!farFade)
        {
            return 0f;
        }
        TryClutterFadeScaleSq(level, out float scaleSq);
        return scaleSq / (fogScale * fogScale);
    }

    /// <summary>The visibility range of a node whose stamps lie within <paramref name="radius"/> of its
    /// bounds' centre. Past it every stamp has faded, the farthest at squared fade
    /// <paramref name="far2"/>. It is 0, no range, on the faithful path or where a stamp never
    /// fades.</summary>
    public static float RangeEnd(bool enhanced, bool neverFades, float far2, float radius, float fadeScaleSq) =>
        enhanced && !neverFades && fadeScaleSq > 0f ? Mathf.Sqrt(far2 / fadeScaleSq) + radius : 0f;

    /// <summary>The configured scale, saying so when the level word is one the original does not
    /// know, pushed by <paramref name="fogScale"/> as <see cref="ClutterFadeScaleSq(bool, string, float)"/>
    /// describes.</summary>
    public static float ResolveClutterFadeScaleSq(float fogScale = 1f)
    {
        bool farFade = ClutterFarFadeEnabled();
        string level = Config.GetString(Key, Default);
        if (farFade && !TryClutterFadeScaleSq(level, out _))
        {
            Log.Warn("world", $"config {Key}={level} is not high/medium/low; using {Default}");
        }
        return ClutterFadeScaleSq(farFade, level, fogScale);
    }
}
