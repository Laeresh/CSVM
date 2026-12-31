using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>The remake's text tables as committed. The code and the English table name the same keys.
/// A translation only fills keys and slots English has. The language
/// itself is process-wide, so no test here switches it.</summary>
[Trait("Tier", "Quick")]
public sealed class LinesTests
{
    private static readonly string Folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "text");

    [Theory]
    [InlineData("de")]
    [InlineData("ja")]
    public void ATranslationFillsOnlyEnglishKeysAndSlots(string language)
    {
        var english = Table("en");
        foreach (var (key, line) in Table(language))
        {
            Assert.True(english.ContainsKey(key), $"{language}: '{key}' has no English line");
            Assert.True(Slots(english[key]).SetEquals(Slots(line)), $"{language}: '{key}' fills other slots than English");
        }
    }

    /// <summary>A key is written whole in the code, so this scan finds a mistyped or a dead one.</summary>
    [Fact]
    public void TheCodeAndTheEnglishTableNameTheSameKeys()
    {
        var english = Table("en");
        string code = string.Concat(Directory.EnumerateFiles(Path.Combine(TestData.RepoRoot, "CSVM", "src"), "*.cs", SearchOption.AllDirectories)
            .Select(File.ReadAllText));
        var asked = Regex.Matches(code, "Lines\\.(?:Text|Texts|Format|Numbered)\\(([^;]*)")
            .SelectMany(call => Regex.Matches(call.Groups[1].Value, "\"([a-z_]+\\.[a-z0-9_]+)\""))
            .Select(m => m.Groups[1].Value);
        var named = Regex.Matches(code, "\"([a-z_]+\\.[a-z0-9_]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        Assert.Empty(asked.Where(k => !english.ContainsKey(k)).Distinct().Order());
        Assert.Empty(english.Keys.Where(k => !named.Contains(k)).Order());
    }

    [Theory]
    [InlineData(0x407, "de")]
    [InlineData(0x807, "de")]
    [InlineData(0x411, "ja")]
    [InlineData(0x409, "en")]
    [InlineData(0, "en")]
    public void AResourceLanguageNamesItsFolder(int id, string language) => Assert.Equal(language, Lines.OfResource(id));

    /// <summary>A caption drawn each frame is written once.</summary>
    [Fact]
    public void ANumberedLineIsTheFormattedOneAndIsKept()
    {
        string line = Lines.Numbered("hud.clock", 7);
        Assert.Equal(Lines.Format("hud.clock", 7), line);
        Assert.Same(line, Lines.Numbered("hud.clock", 7));
        Assert.NotEqual(line, Lines.Numbered("hud.clock", 8));
    }

    [Fact]
    public void AnUnknownKeyReadsAsItself() => Assert.Equal("options.no_such_line", Lines.Text("options.no_such_line"));

    /// <summary>The keys of one language, <c>area.name</c> to line.</summary>
    private static Dictionary<string, string> Table(string language) =>
        Directory.EnumerateFiles(Path.Combine(Folder, language), "*.json")
            .SelectMany(f => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!
                .Select(p => (Key: Path.GetFileNameWithoutExtension(f) + "." + p.Key, p.Value)))
            .ToDictionary(p => p.Key, p => p.Value);

    private static HashSet<string> Slots(string line) => Regex.Matches(line, @"\{\d+[^}]*\}").Select(m => m.Value).ToHashSet();
}

/// <summary>Binds the committed tables for the whole assembly, since <c>res://</c> needs the engine.</summary>
internal static class LinesTables
{
    [ModuleInitializer]
    internal static void Bind() => Lines.Folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "text");
}
