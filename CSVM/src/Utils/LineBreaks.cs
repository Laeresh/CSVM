using System.Collections.Generic;

namespace CSVM.Utils;

/// <summary>Where a line of text may break: at a space, and between Japanese or Chinese characters,
/// which the localized game data writes without spaces.</summary>
public static class LineBreaks
{
    // Kinsoku: marks that may not open a line, and brackets that may not close one.
    private const string NoStart = "、。，．・：；？！ー…）」』】〉》ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ)],.!?:;";
    private const string NoEnd = "（「『【〈《([";

    /// <summary>The unbreakable pieces of one paragraph in order, each with whether a space stood
    /// before it. Splitting at every space keeps empty pieces, so runs of spaces survive a rejoin.</summary>
    public static IEnumerable<(string Text, bool Spaced)> Pieces(string paragraph)
    {
        bool spaced = false;
        foreach (string word in paragraph.Split(' '))
        {
            int start = 0;
            for (int i = 1; i < word.Length; i++)
            {
                if ((Wide(word[i - 1]) || Wide(word[i])) && !NoStart.Contains(word[i]) && !NoEnd.Contains(word[i - 1]))
                {
                    yield return (word[start..i], spaced);
                    start = i;
                    spaced = false;
                }
            }

            yield return (word[start..], spaced);
            spaced = true;
        }
    }

    /// <summary>Whether any character is Japanese or Chinese, which a text measure sizes and breaks
    /// differently from Latin text.</summary>
    public static bool HasWide(string text)
    {
        foreach (char c in text)
        {
            if (Wide(c))
            {
                return true;
            }
        }

        return false;
    }

    // CJK ideographs, kana and fullwidth forms all sit at or above the CJK radicals block.
    private static bool Wide(char c) => c >= '⺀';
}
