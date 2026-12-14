using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// Which compass and horizon the HUD tape and the cockpit draw, one of <see cref="Words"/>: CSVM's own
/// or the original's. A remake-only presentation. In <see cref="Lookup"/>, <c>--instruments=</c> beats
/// the saved <c>instruments</c> option, which beats the <see cref="Key"/> config key, then
/// <see cref="Default"/>. Under <c>--det</c> only the flag survives. The GAME OPTIONS page's
/// Instruments row writes it, and the HUD and the cockpit read it every frame.
/// </summary>
public static class InstrumentsSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "hud.instruments";

    /// <summary>CSVM's own heading tape, cockpit compass and cockpit horizon.</summary>
    public const string New = "new";

    /// <summary>The three as the original draws them.</summary>
    public const string Original = "original";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = New;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { New, Original };

    /// <summary>The setting's registry entry, beaten by <c>--instruments=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.new", "settings.original");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether CSVM's own instruments draw this frame.</summary>
    public static bool OwnDrawn => Word == New;

    private static WordSetting Register() => new(Key, Words, "--instruments")
    {
        SavedField = "instruments",
        LogName = "instruments",
        LabelSource = static () => InstrumentsSetting.Labels,
        Detail = static _ => Lines.Text("settings.instruments_detail"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
