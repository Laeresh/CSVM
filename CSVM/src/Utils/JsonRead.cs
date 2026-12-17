using System.Collections.Generic;
using System.Text.Json;

namespace CSVM.Utils;

/// <summary>Small readers and writers the JSON stores and data files share.</summary>
public static class JsonRead
{
    /// <summary>3 when <paramref name="bytes"/> opens with a UTF-8 byte order mark, else 0. An editor
    /// may save one, and <c>JsonDocument.Parse</c> over bytes refuses it, so a parse starts past it.
    /// </summary>
    public static int BomLength(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;

    /// <summary>The integer under <paramref name="key"/> in <paramref name="obj"/>, or
    /// <paramref name="fallback"/> when it is absent, not a number or out of range.</summary>
    public static int ReadInt(JsonElement obj, string key, int fallback) =>
        obj.TryGetProperty(key, out var v)
        && v.ValueKind == JsonValueKind.Number
        && v.TryGetInt32(out int value)
            ? value
            : fallback;

    /// <summary>Fills <paramref name="into"/> from the array under <paramref name="key"/>. A missing array changes nothing,
    /// extra values are ignored, and a value that is no integer reads as 0.</summary>
    public static void ReadInts(JsonElement obj, string key, int[] into)
    {
        if (!obj.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        int i = 0;
        foreach (var value in arr.EnumerateArray())
        {
            if (i >= into.Length)
            {
                break;
            }

            into[i++] = value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int v) ? v : 0;
        }
    }

    /// <summary>Writes <paramref name="values"/> as the array <paramref name="key"/>.</summary>
    public static void WriteInts(Utf8JsonWriter w, string key, IEnumerable<int> values)
    {
        w.WriteStartArray(key);
        foreach (int value in values)
        {
            w.WriteNumberValue(value);
        }

        w.WriteEndArray();
    }
}
