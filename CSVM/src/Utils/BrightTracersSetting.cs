using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// Whether Enhanced draws its long, bright tracers (<c>Effects.GunfireLook</c>), one of
/// <see cref="Words"/>. In <see cref="Lookup"/>, <c>--bright-tracers=</c> beats the saved
/// <c>brightTracers</c> option, which beats the <see cref="Key"/> config key, then <see cref="Default"/>.
/// Under <c>--det</c> only the flag survives. The VIDEO page's Bright Tracers row writes it. The rounds
/// read it every frame, so it applies at once. Original Graphics keeps the original's tracers.
/// </summary>
public static class BrightTracersSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "graphics.brightTracers";

    /// <summary>The plain tracers, a little easier to see than the original's.</summary>
    public const string Off = "off";

    /// <summary>Longer, wider and brighter ones.</summary>
    public const string On = "on";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = Off;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, On };

    /// <summary>The setting's registry entry, beaten by <c>--bright-tracers=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.off", "settings.on");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether Enhanced draws the bright tracers this frame.</summary>
    public static bool Drawn => Word == On;

    /// <summary>The word the sources resolve to, stored as <see cref="Word"/>.</summary>
    public static ResolvedWord Resolve(string? flagWord, string? savedWord, string? configWord)
    {
        var resolved = Lookup.Resolve(flagWord, savedWord, configWord, Default, null);
        Word = resolved.Word;
        return resolved;
    }

    // Built in a method rather than inline, as VegetationQualitySetting's is.
    private static WordSetting Register() => new(Key, Words, "--bright-tracers")
    {
        SavedField = "brightTracers",
        LogName = "bright_tracers",
        LabelSource = static () => BrightTracersSetting.Labels,
        EnhancedOnly = true,
        Detail = static enhanced => enhanced
            ? Lines.Text("settings.bright_tracers_detail")
            : Lines.Text("settings.bright_tracers_original"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
