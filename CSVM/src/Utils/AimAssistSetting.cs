using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>How much the gun aim assist helps a human seat's rounds (<c>Flight.Weapons.AimAssist.FireDirection</c>).
/// Original is the zero value, so a seat nobody set fires as the original game does.</summary>
public enum AimAssistLevel
{
    /// <summary>No assist: each round leaves along the plane's nose, then the shipped scatter.</summary>
    Off = -1,

    /// <summary>The original's assist: each round leaves along the barrel's lagging smoothed line.</summary>
    Original = 0,

    /// <summary>Each round leaves along this shot's own intercept, a remake-only level.</summary>
    Strong = 1,
}

/// <summary>
/// The aim assist level as a word, <c>off</c>, <c>original</c> or <c>strong</c>, saved as
/// <c>aimAssist</c> in the options file and named by <c>--aim-assist=</c>. The Game Options page's
/// Aim Assist row writes it. docs/org/aim-assist.md "The aim assist level".
/// </summary>
public static class AimAssistSetting
{
    /// <summary>The word a launch with nothing saved runs, the original's assist.</summary>
    public const string Default = "original";

    /// <summary>The words in the order the row offers them, index for index with
    /// <see cref="AimAssistLevel"/> plus one.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { "off", Default, "strong" };

    /// <summary>What the row shows for each of <see cref="Words"/>.</summary>
    public static readonly IReadOnlyList<string> Labels = new[] { "Off", "Original", "Strong" };

    /// <summary>Whether <paramref name="word"/> is one of <see cref="Words"/>.</summary>
    public static bool IsWord(string? word) => IndexOf(word) >= 0;

    /// <summary>The level <paramref name="word"/> spells, Original for a null or unknown word.</summary>
    public static AimAssistLevel LevelOf(string? word) =>
        IndexOf(word) is var at and >= 0 ? (AimAssistLevel)(at - 1) : AimAssistLevel.Original;

    /// <summary>The word for <paramref name="level"/>.</summary>
    public static string WordOf(AimAssistLevel level) => Words[(int)level + 1];

    private static int IndexOf(string? word) => word == null ? -1 : ((IList<string>)Words).IndexOf(word);
}
