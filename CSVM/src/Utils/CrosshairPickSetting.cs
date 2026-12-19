using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// How Select Target Nearest Crosshairs ranks what stands in its 15° nose cone.
/// The decoded rule is slant range (<c>FUN_00488ce0</c>, <see cref="Range"/>).
/// The remake departure takes the one nearest the nose (<see cref="Angle"/>). In
/// <see cref="Lookup"/>, <c>--crosshair-pick=</c> beats the saved <c>crosshairPick</c> option, which
/// beats the <see cref="Key"/> config key, then <see cref="Default"/>. Under <c>--det</c> only the flag
/// survives. The GAME OPTIONS page's Target Ahead row writes it, and
/// <c>Flight.Weapons.TargetSelection.NearestCrosshairs</c> reads it at each press.
/// </summary>
public static class CrosshairPickSetting
{
    /// <summary>The config key under the saved option, one of <see cref="Words"/>.</summary>
    public const string Key = "targeting.crosshairPick";

    /// <summary>The nearest by slant range inside the cone, the original's rule.</summary>
    public const string Range = "range";

    /// <summary>The nearest to the nose inside the cone.</summary>
    public const string Angle = "angle";

    /// <summary>The word every machine runs with nothing set.</summary>
    public const string Default = Range;

    /// <summary>Every word, the order the Options row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Range, Angle };

    /// <summary>The setting's registry entry, beaten by <c>--crosshair-pick=</c>.</summary>
    public static readonly WordSetting Lookup = Register();

    /// <summary>What the Options row shows for each of <see cref="Words"/>, index for index.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("settings.crosshair_pick_range", "settings.crosshair_pick_angle");

    /// <summary>The word the run resolved, <see cref="Default"/> until the launch resolves it.</summary>
    public static string Word { get; private set; } = Default;

    /// <summary>Whether the pick ranks by angle off the nose now.</summary>
    public static bool ByAngle => Word == Angle;

    private static WordSetting Register() => new(Key, Words, "--crosshair-pick")
    {
        SavedField = "crosshairPick",
        LogName = "crosshair_pick",
        LabelSource = static () => CrosshairPickSetting.Labels,
        Detail = static _ => Lines.Text("settings.crosshair_pick_detail"),
        Shown = static _ => Word,
        Fallback = static _ => new ResolvedWord(Default, SettingSource.Default, null),
        Take = static resolved =>
        {
            Word = resolved.Word;
            return resolved;
        },
    };
}
