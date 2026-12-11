using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// Whether a network flight paints the custom decals other players chose, one
/// of <see cref="Words"/>. Hidden, every seat flown elsewhere wears its stock decal instead. In
/// <see cref="Lookup"/>, <c>--others-decals=</c> beats the saved <c>othersDecals</c> option, which
/// beats the <see cref="Key"/> config key, then <see cref="Default"/>. Under <c>--det</c> only the
/// flag survives. The GAME OPTIONS page's Hide Others' Decals row writes it, and a launch reads it when it
/// builds each remote seat's plane.
/// </summary>
public static class OthersDecalsSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "net.othersDecals";

    /// <summary>Other players' custom decals painted as they chose them.</summary>
    public const string Show = "show";

    /// <summary>Other players' custom decals replaced by stock ones.</summary>
    public const string Hide = "hide";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = Show;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Show, Hide };

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static readonly IReadOnlyList<string> Labels = new[] { "Off", "On" };

    /// <summary>The setting's registry entry, beaten by <c>--others-decals=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether other players' custom decals are replaced by stock ones.</summary>
    public static bool Hidden => Word == Hide;

    private static WordSetting Register() => new(Key, Words, "--others-decals")
    {
        SavedField = "othersDecals",
        LogName = "others_decals",
        Labels = OthersDecalsSetting.Labels,
        Detail = static _ => "Other players' own decals in multiplayer. They are not checked by anyone.",
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
