using System;
using System.Collections.Generic;
using CSVM.Mech3.Files;

namespace CSVM.Mech3.Paint;

/// <summary>
/// A militia's paint pattern, which is all a militia decides on the Instant Action path: the
/// original builds every wingman, ace and wave member from the plain AI def of its aircraft and
/// writes the setup screen's pattern, decals and colours over it, so no militia ever selects a
/// vehicle def there (docs/formats/instant-action.md). The pattern is read off whichever def of that
/// militia names one, since every def of a militia wears the same pattern.
/// </summary>
public static class MilitiaPaint
{
    private static readonly char[] Space = { ' ' };

    // The one militia no def names a pattern for. The original's setup screen writes these values (docs/formats/instant-action.md).
    private static readonly PaintScheme Broadway = new()
    {
        Pattern = "broadway",
        Color1 = PaintScheme.FromBytes(74, 40, 132),
        Color2 = PaintScheme.FromBytes(0, 0, 0),
        Color3 = PaintScheme.FromBytes(237, 221, 0),
        NoseDecal = 21,
        TailDecal = 1,
        WingDecal = 0,
    };

    /// <summary>Each militia's pattern, keyed by the militia half of a vehicle's display name
    /// ("Sacred Trust Hellhound" keys "Sacred Trust" to <c>sactrust</c>). A militia/aircraft pair the
    /// install ships no def for is reached all the same, which is what paints a Sacred Trust
    /// Warhawk.</summary>
    public static Dictionary<string, string> PatternByMilitia(ZrdrSet zrdr, Messages messages) =>
        PatternByMilitia(zrdr.LoadFile("vehicle.json")[0] as List<object?>
            ?? throw new InvalidOperationException("vehicle.json: unexpected root shape"), messages);

    /// <summary><see cref="PatternByMilitia(string, Messages)"/> over an already-parsed
    /// <c>vehicle.json</c> root, the alternating name/properties list.</summary>
    public static Dictionary<string, string> PatternByMilitia(List<object?> root, Messages messages)
    {
        var byMilitia = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i + 1 < root.Count; i += 2)
        {
            if (root[i] is not string || root[i + 1] is not List<object?> props)
                continue;
            var d = ZrdrDict.FromAlternating(props);
            if (d.Str("title") is not { } title || d.Str("paint_pattern") is not { } pattern)
                continue;
            string display = messages.Get(title);
            int cut = display.LastIndexOfAny(Space);
            if (cut <= 0)
                continue; // a bare aircraft name: a base or player def, no militia to key on
            byMilitia.TryAdd(Key(display[..cut]), pattern);
        }

        byMilitia.TryAdd(Key("Broadway Bomber"), Broadway.Pattern);
        return byMilitia;
    }

    /// <summary>The pattern a wave's <c>enemy_name</c> is painted in, or null when its militia names
    /// none, as for a shipped <c>ia.json</c>'s <c>MSG_*</c> key.</summary>
    public static string? PatternForWave(IReadOnlyDictionary<string, string> patternByMilitia,
        string enemyName)
    {
        int cut = enemyName.LastIndexOfAny(Space);
        return cut > 0 ? PatternFor(patternByMilitia, enemyName[..cut]) : null;
    }

    /// <summary>The colours and decals a militia's pattern is worn in, or null for a pattern without any.</summary>
    /// <param name="catalog">The install's own, <see cref="PaintScheme.LoadCatalog(ZrdrSet)"/>.</param>
    public static PaintScheme? SchemeOf(List<PaintScheme> catalog, string pattern) =>
        catalog.Find(s => string.Equals(s.Pattern, pattern, StringComparison.OrdinalIgnoreCase))
        ?? (string.Equals(pattern, Broadway.Pattern, StringComparison.OrdinalIgnoreCase) ? Broadway.Copy() : null);

    /// <summary>The pattern a militia of the militia table is painted in. Null for Fortune Hunter, the player's own.</summary>
    public static string? PatternFor(IReadOnlyDictionary<string, string> patternByMilitia, string militia) =>
        patternByMilitia.TryGetValue(Key(militia), out var pattern) ? pattern : null;

    // The militia half, normalised: the menu says "Hollywood Knight" and the message table
    // "Hollywood Knights", so the trailing plural comes off both before either is compared.
    private static string Key(string militia) => militia.TrimEnd('s', 'S');
}
