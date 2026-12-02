using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The Market tab's own flavour texts, by item key, read from the committed <c>CSVM/data/market_texts.json</c>
/// (PLAN-career-logbook C39). A key is <c>ammo:&lt;kind&gt;</c>, <c>rocket:wep_NN</c>, <c>gun:&lt;calibre id&gt;</c>,
/// <c>engine:&lt;size&gt;-&lt;id&gt;</c> or <c>cargo:&lt;goods&gt;</c>. An entry overrides the original game's prose for
/// that item, and cargo, which the game has none for, takes its text from here. The words are the remake's own.
/// </summary>
public sealed class CareerMarketTexts
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/market_texts.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static CareerMarketTexts? _shipped;

    private readonly IReadOnlyDictionary<string, string> _texts;

    public CareerMarketTexts(IReadOnlyDictionary<string, string> texts) => _texts = texts ?? throw new ArgumentNullException(nameof(texts));

    /// <summary>No texts: every item shows the original's prose, cargo none.</summary>
    public static CareerMarketTexts None { get; } = new(new Dictionary<string, string>());

    /// <summary>The committed texts, read on first use. The test assembly binds them from the repository's file, since
    /// <c>res://</c> needs the engine.</summary>
    public static CareerMarketTexts Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    public static CareerMarketTexts Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc();
        return new CareerMarketTexts(doc.Texts ?? new Dictionary<string, string>());
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CareerMarketTexts Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("ui", $"career: no market texts at {path}");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Warn("ui", $"career: cannot read the market texts at {path} ({e.Message})");
            return None;
        }
    }

    /// <summary>The text for <paramref name="key"/>, or null where the file has none.</summary>
    public string? For(string key) => _texts.TryGetValue(key, out string? text) && text.Length > 0 ? text : null;

    private sealed class Doc
    {
        public Dictionary<string, string>? Texts { get; set; }
    }
}
