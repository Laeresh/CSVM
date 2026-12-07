using System.Text.Json;

namespace CSVM.Utils;

/// <summary>Small readers the JSON stores and data files share.</summary>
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
}
