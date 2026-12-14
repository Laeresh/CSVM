using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// The artificial horizon of the outside views, one of <see cref="Words"/>. A remake-only aid: the
/// original has a horizon only in the cockpit. In <see cref="Lookup"/>, <c>--horizon-gauge=</c> beats
/// the saved <c>horizonGauge</c> option, which beats the <see cref="Key"/> config key, then
/// <see cref="Default"/>. Under <c>--det</c> only the flag survives. The GAME OPTIONS page's Horizon
/// Gauge row writes it, and the HUD reads it every frame.
/// </summary>
public static class HorizonGaugeSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "hud.horizonGauge";

    /// <summary>No gauge, as the original.</summary>
    public const string Off = "off";

    /// <summary>The horizon alone, under the heading tape.</summary>
    public const string Horizon = "horizon";

    /// <summary>The horizon in a heading ring, which takes the heading tape's place.</summary>
    public const string HorizonCompass = "horizonCompass";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = Horizon;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, Horizon, HorizonCompass };

    /// <summary>The setting's registry entry, beaten by <c>--horizon-gauge=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels =>
        Lines.Texts("settings.off", "settings.horizon", "settings.horizon_compass");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether the gauge draws this frame.</summary>
    public static bool Drawn => Word != Off;

    /// <summary>Whether the gauge carries the heading ring, which hides the tape.</summary>
    public static bool Ring => Word == HorizonCompass;

    private static WordSetting Register() => new(Key, Words, "--horizon-gauge")
    {
        SavedField = "horizonGauge",
        LogName = "horizon_gauge",
        LabelSource = static () => HorizonGaugeSetting.Labels,
        Detail = static _ => Lines.Text("settings.horizon_gauge_detail"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
