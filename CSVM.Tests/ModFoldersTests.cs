using System;
using System.IO;
using CSVM.Extraction;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

public sealed class ModFoldersTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("csvm-modfolders-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void TheOlderFolderIsReadAndModsWins()
    {
        Write("HD/z_old/shared.png", "old");
        Write("HD/z_old/only_old.png", "old");
        Write("Mods/HD/a_new/shared.png", "new");

        using var hd = HdTextures.Open(_root, "Mods/HD");

        Assert.Equal("new", Text(hd.ForWorld(string.Empty, "shared")));
        Assert.Equal("old", Text(hd.ForWorld(string.Empty, "only_old")));
    }

    [Fact]
    public void SubtitlesReadBothFoldersAndModsWins()
    {
        Write("Subtitles/z.json", """{ "a.wav": { "text": "old" }, "b.wav": { "text": "old" } }""");
        Write("Mods/Subtitles/a.json", """{ "a.wav": { "text": "new" } }""");

        var table = Subtitles.Open(_root, Subtitles.DefaultFolder);

        Assert.Equal(2, table.Count);
        Assert.Equal("new", table.At("a.wav", 0)?.Text);
    }

    [Fact]
    public void AnyOtherNameIsThatFolderAlone()
    {
        Write("HD/pack/a.png", "old");
        Write("Mods/HD/pack/a.png", "new");

        Assert.Equal(new[] { Path.Combine(_root, "HD") }, ModFolders.Existing(_root, "HD"));
        Assert.Empty(ModFolders.Existing(_root, string.Empty));
        Assert.Empty(ModFolders.Existing(_root, "Mods/HDSounds"));
    }

    private static string Text(byte[]? bytes) => System.Text.Encoding.UTF8.GetString(bytes!);

    private void Write(string path, string text)
    {
        string file = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
