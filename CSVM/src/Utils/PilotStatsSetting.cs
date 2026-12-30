using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// Whether a career pilot's stats change the plane a person flies, one of <see cref="Words"/>. In <see cref="Lookup"/>,
/// <c>--pilot-stats=</c> beats the saved <c>pilotStats</c> option, which beats the <see cref="Key"/> config key, then
/// <see cref="Default"/>. Under <c>--det</c> only the flag survives. The GAME OPTIONS page's Pilot Stats row writes it.
/// A career launch reads it once into its sortie, so a co-op host's word holds for every guest.
/// </summary>
public static class PilotStatsSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "career.pilotStats";

    /// <summary>Every person's plane flies as it is.</summary>
    public const string Off = "off";

    /// <summary>The captain's stats, and a guest's wingman's, change the plane they fly.</summary>
    public const string On = "on";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = On;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Off, On };

    /// <summary>The setting's registry entry, beaten by <c>--pilot-stats=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.off", "settings.on");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether pilot stats are felt in flight.</summary>
    public static bool Active => Word == On;

    private static WordSetting Register() => new(Key, Words, "--pilot-stats")
    {
        SavedField = "pilotStats",
        LogName = "pilot_stats",
        LabelSource = static () => PilotStatsSetting.Labels,
        Detail = static _ => Lines.Text("settings.pilot_stats_detail"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
