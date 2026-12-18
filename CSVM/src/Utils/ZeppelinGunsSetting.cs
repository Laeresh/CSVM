using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>
/// How fast a zeppelin's gun turrets fire, as a word. The word <c>full</c> is a plane gun's rate for its calibre.
/// The word <c>half</c> is half of that, and <c>original</c> the turret's own slower rate. Saved as <c>zeppelinGuns</c> in the
/// options file; the Game Options page's Zeppelin Guns row writes it. A flak turret has no calibre and keeps its own.
/// </summary>
public static class ZeppelinGunsSetting
{
    /// <summary>The word a launch with nothing saved runs.</summary>
    public const string Default = "full";

    /// <summary>The words in the order the row offers them.</summary>
    public static readonly IReadOnlyList<string> Words = new[] { Default, "half", "original" };

    /// <summary>What the row shows for each of <see cref="Words"/>.</summary>
    public static IReadOnlyList<string> Labels => Lines.Texts("options.zeppelin_guns_full", "options.zeppelin_guns_half", "settings.original");

    /// <summary>Whether <paramref name="word"/> is one of <see cref="Words"/>.</summary>
    public static bool IsWord(string? word) => IndexOf(word) >= 0;

    /// <summary>The share of a plane gun's rate <paramref name="word"/> fires at, 0 for the turret's own rate. A null or
    /// unknown word reads as <see cref="Default"/>.</summary>
    public static float ShareOf(string? word) => (IndexOf(word) is var at and >= 0 ? Words[at] : Default) switch
    {
        "half" => 0.5f,
        "original" => 0f,
        _ => 1f,
    };

    private static int IndexOf(string? word) => word == null ? -1 : ((IList<string>)Words).IndexOf(word);
}
