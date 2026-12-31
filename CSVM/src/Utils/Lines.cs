using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace CSVM.Utils;

/// <summary>
/// The remake's own player-facing lines, read by key from <c>CSVM/data/text/&lt;language&gt;/&lt;area&gt;.json</c>.
/// A key is <c>area.name</c>, and each file is one flat object of names and lines. A line the running
/// language lacks reads in English. The original's rows are not here: they come from the install
/// through <c>Mech3.UiStrings</c> and <c>Mech3.Messages</c>.
/// ⚠ Never keep a line in a static field, a save or a network message. The language is bound after
/// the statics run, and another machine may read another one.
/// </summary>
public static class Lines
{
    /// <summary>The language every key has a line in.</summary>
    public const string English = "en";

    private const string German = "de";
    private const string Japanese = "ja";

    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> Areas = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, bool> Missing = new(StringComparer.Ordinal);

    // Lines already looked up. Captions are asked for each frame, and splitting a key makes strings.
    private static readonly ConcurrentDictionary<(string Language, string Key), string?> Found = new();
    private static readonly ConcurrentDictionary<(string Language, string Key, int Number), string> Filled = new();

    private static volatile string _language = English;

    /// <summary>The folder the languages sit in. The test assembly points it at the repository's
    /// folder, since <c>res://</c> needs the engine.</summary>
    public static string Folder { get; internal set; } = "res://data/text";

    /// <summary>The running language's folder name.</summary>
    public static string Language => _language;

    /// <summary>Runs the lines in <paramref name="language"/>, a two-letter name. One with no folder
    /// here reads as English.</summary>
    public static void Use(string? language) =>
        _language = language is German or Japanese ? language : English;

    /// <summary>The language of a Windows resource language ID, whose low 10 bits name the primary
    /// language.</summary>
    public static string OfResource(int id) => (id & 0x3FF) switch
    {
        0x07 => German,
        0x11 => Japanese,
        _ => English,
    };

    /// <summary>The line under <paramref name="key"/>, or the key itself where no file has it.</summary>
    public static string Text(string key) => Text(_language, key);

    /// <summary>The line under <paramref name="key"/> with its <c>{0}</c> slots filled.</summary>
    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, Text(key), args);

    /// <summary>The line under <paramref name="key"/> with <paramref name="number"/> in its
    /// <c>{0}</c> slot, written once per language and kept, for a caption drawn each frame.
    /// ⚠ Only for a number out of a small range, such as a clock hour.</summary>
    public static string Numbered(string key, int number) =>
        Filled.GetOrAdd((_language, key, number), static at =>
            string.Format(CultureInfo.InvariantCulture, Text(at.Language, at.Key), at.Number));

    /// <summary>The lines under <paramref name="keys"/>, in order.</summary>
    public static IReadOnlyList<string> Texts(params string[] keys) => Array.ConvertAll(keys, Text);

    /// <summary>The line <paramref name="language"/> itself has under <paramref name="key"/>, or null.</summary>
    internal static string? Find(string language, string key) =>
        Found.GetOrAdd((language, key), static at =>
        {
            int dot = at.Key.IndexOf('.');
            return dot > 0
                && Areas.GetOrAdd($"{at.Language}/{at.Key[..dot]}", Load).TryGetValue(at.Key[(dot + 1)..], out string? line)
                    ? line
                    : null;
        });

    private static string Text(string language, string key)
    {
        if ((Find(language, key) ?? Find(English, key)) is { } line)
        {
            return line;
        }

        if (Missing.TryAdd(key, true))
        {
            Log.Warn("ui", $"lines: no line '{key}'");
        }

        return key;
    }

    private static IReadOnlyDictionary<string, string> Load(string area)
    {
        string path = $"{Folder}/{area}.json";
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? Godot.FileAccess.FileExists(path) : File.Exists(path))
            {
                string json = viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path);
                return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
            }
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Error("ui", $"lines: cannot read {path} ({e.Message})");
        }

        return new Dictionary<string, string>();
    }
}
