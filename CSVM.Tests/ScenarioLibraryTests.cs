using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Scenario discovery over a temp shipped root and a temp data root's Mods/Scenarios: what loads, what is skipped and why, and the hash.</summary>
[Trait("Tier", "Quick")]
public class ScenarioLibraryTests
{
    private const string Patrol = """{ "format": 1, "name": "Patrol", "world": { "map": "C1" }, "job": "Patrol" }""";

    // A Black Swan flight of a plane mod, which loads only where the mod is installed; Black Swan flies only the Fury.
    private const string Modded = """
        { "format": 1, "name": "Modded", "world": { "map": "C1" }, "job": "Patrol",
          "enemies": { "flights": [ { "plane": "avenger", "militia": "Black Swan", "count": 1, "wave": 1, "skill": "Ace" } ] } }
        """;

    [Fact]
    public void EveryShippedScenario_LoadsWithNoReason()
    {
        string shipped = Path.Combine(TestData.RepoRoot, "CSVM", "data", "scenarios");

        var library = ScenarioLibrary.Open(shipped, null, ModPlanes.Open(TestData.TempDir()));

        Assert.Empty(library.Skipped.Select(s => $"{s.Id}: {s.Reason}"));
        Assert.Equal(Directory.GetFiles(shipped, "*.json").Length, library.Scenarios.Count);
        Assert.NotEmpty(library.Scenarios);
    }

    [Fact]
    public void ShippedFilesAndPlayerFoldersAndZipsLoad_FolderAndZipHashAlike()
    {
        string shipped = TestData.TempDir();
        File.WriteAllText(Path.Combine(shipped, "first.json"), Patrol);
        string root = TestData.TempDir();
        Folder(root, "mine", Patrol);
        Zip(root, "shared", ("top/scenario.json", Patrol), ("top/readme.txt", "x"));

        var library = ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), ModPlanes.Open(root));

        Assert.Empty(library.Skipped);
        Assert.Equal(new[] { ("first", true), ("mine", false), ("shared", false) }, library.Scenarios.Select(s => (s.Id, s.Shipped)));
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Patrol))).ToLowerInvariant();
        Assert.All(library.Scenarios, s => Assert.Equal(hash, s.Hash));
        Assert.Equal("Patrol", library.Find("MINE")!.Scenario.Name);
    }

    [Fact]
    public void EveryBadScenarioIsSkippedWithItsReason()
    {
        string shipped = TestData.TempDir();
        File.WriteAllText(Path.Combine(shipped, "taken.json"), Patrol);
        string root = TestData.TempDir();
        Folder(root, "Taken", Patrol);
        Directory.CreateDirectory(Path.Combine(ScenarioLibrary.FolderIn(root), "empty"));
        Folder(root, "newer", """{ "format": 2 }""");
        Folder(root, "huge", Patrol.Replace("\"job\"", $"\"_pad\": \"{new string('x', ScenarioLibrary.MaxFileBytes)}\", \"job\""));
        Folder(root, "modded", Modded);
        Zip(root, "split", ("a/scenario.json", Patrol), ("b/scenario.json", Patrol));

        var library = ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), ModPlanes.Open(root));
        var reasons = library.Skipped.ToDictionary(s => s.Id, s => s.Reason);

        Assert.Equal("taken", Assert.Single(library.Scenarios).Id);
        Assert.Equal("id Taken is taken by an earlier scenario", reasons["Taken"]);
        Assert.Equal("no scenario.json at its top", reasons["empty"]);
        Assert.Equal("format 2 is newer than this build", reasons["newer"]);
        Assert.Equal($"the scenario file is over {ScenarioLibrary.MaxFileBytes} bytes", reasons["huge"]);
        Assert.Equal("enemies.flights[0].plane: unknown plane \"avenger\", no stock plane or installed plane mod", reasons["modded"]);
        Assert.StartsWith("scenario.json under several top folders", reasons["split"], StringComparison.Ordinal);
    }

    [Fact]
    public void APlaneModThePlayerHasLoads_ItsMilitiaCheckedAgainstItsParent()
    {
        string root = TestData.TempDir();
        string mod = Path.Combine(ModPlanes.FolderIn(root), "avenger");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(mod, "plane.json"), """{ "kind_of": "player_fury" }""");
        File.WriteAllText(Path.Combine(mod, "plane.glb"), "glb");
        Folder(root, "modded", Modded);
        Folder(root, "brigand", Modded.Replace("Black Swan", "Black Hat"));

        var library = ScenarioLibrary.Open(TestData.TempDir(), ScenarioLibrary.FolderIn(root), ModPlanes.Open(root));

        Assert.Equal("avenger", Assert.Single(library.Scenarios).Scenario.Enemies[0].Plane);
        Assert.Equal("enemies.flights[0].plane: Black Hat flies no \"avenger\"", Assert.Single(library.Skipped).Reason);
    }

    [Fact]
    public void AbsentFoldersListNothing()
    {
        string root = TestData.TempDir();
        var library = ScenarioLibrary.Open(Path.Combine(root, "none"), ScenarioLibrary.FolderIn(root), ModPlanes.Open(root));

        Assert.Empty(library.Scenarios);
        Assert.Empty(library.Skipped);
    }

    [Fact]
    public void SaveMintsAnIdFromTheNameAndRewritesItsOwn_RefusingWhatWouldNotLoad()
    {
        string root = TestData.TempDir(), shipped = TestData.TempDir();
        File.WriteAllText(Path.Combine(shipped, "first.json"), Patrol);
        var mods = ModPlanes.Open(root);
        var library = ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), mods);
        var patrol = Scenario.Read(Patrol).Scenario! with { Name = "My Patrol!" };

        Assert.Equal("my-patrol", library.Save(null, patrol, mods));
        library = ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), mods);
        Assert.Equal("my-patrol-2", library.Save(null, patrol, mods));
        Assert.Equal("my-patrol", library.Save("my-patrol", patrol with { Name = "Renamed" }, mods));
        library = ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), mods);

        Assert.Equal("Renamed", library.Find("my-patrol")!.Scenario.Name);
        Assert.Equal(patrol.Write(), File.ReadAllText(Path.Combine(ScenarioLibrary.FolderIn(root), "my-patrol-2", ScenarioLibrary.DefinitionFile)));
        Assert.Contains("name: blank", Assert.Throws<InvalidDataException>(() => library.Save(null, patrol with { Name = " " }, mods)).Message, StringComparison.Ordinal);
        Assert.Equal("scenario first is read-only", Assert.Throws<InvalidDataException>(() => library.Save("first", patrol, mods)).Message);
        Assert.Throws<InvalidDataException>(() => ScenarioLibrary.Open(shipped, null, mods).Save(null, patrol, mods));
    }

    [Fact]
    public void ImportCopiesAJsonOrZipUnchanged_AndRefusesOneThatWouldNotLoad()
    {
        string root = TestData.TempDir(), outside = TestData.TempDir();
        var mods = ModPlanes.Open(root);
        var library = ScenarioLibrary.Open(TestData.TempDir(), ScenarioLibrary.FolderIn(root), mods);
        string json = Path.Combine(outside, "Shared Run.json");
        File.WriteAllText(json, Patrol);
        string zip = Path.Combine(outside, "pack.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry("pack/scenario.json").Open()))
        {
            writer.Write(Patrol);
        }

        string bad = Path.Combine(outside, "bad.json");
        File.WriteAllText(bad, """{ "format": 2 }""");
        File.WriteAllText(Path.Combine(outside, "notes.txt"), Patrol);

        Assert.Equal("shared-run", library.Import(json, mods));
        Assert.Equal("pack", library.Import(zip, mods));
        Assert.Equal("format 2 is newer than this build", Assert.Throws<InvalidDataException>(() => library.Import(bad, mods)).Message);
        Assert.Equal("not a .json or .zip file", Assert.Throws<InvalidDataException>(() => library.Import(Path.Combine(outside, "notes.txt"), mods)).Message);
        library = ScenarioLibrary.Open(TestData.TempDir(), ScenarioLibrary.FolderIn(root), mods);

        Assert.Equal(new[] { "pack", "shared-run" }, library.Scenarios.Select(s => s.Id));
        Assert.Equal(Patrol, File.ReadAllText(Path.Combine(ScenarioLibrary.FolderIn(root), "pack", ScenarioLibrary.DefinitionFile)));
        Assert.Equal("shared-run-2", library.Import(json, mods));
    }

    [Fact]
    public void RemoveDeletesAPlayerFolderOrZip_NeverAShippedOne()
    {
        string root = TestData.TempDir(), shipped = TestData.TempDir();
        File.WriteAllText(Path.Combine(shipped, "first.json"), Patrol);
        Folder(root, "mine", Patrol);
        Zip(root, "shared", ("scenario.json", Patrol));
        var mods = ModPlanes.Open(root);
        var library = ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), mods);

        library.Remove(library.Find("mine")!);
        library.Remove(library.Find("shared")!);

        Assert.Throws<InvalidDataException>(() => library.Remove(library.Find("first")!));
        Assert.Equal("first", Assert.Single(ScenarioLibrary.Open(shipped, ScenarioLibrary.FolderIn(root), mods).Scenarios).Id);
        Assert.True(File.Exists(Path.Combine(shipped, "first.json")));
    }

    private static void Folder(string root, string id, string json)
    {
        string dir = Path.Combine(ScenarioLibrary.FolderIn(root), id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ScenarioLibrary.DefinitionFile), json);
    }

    private static void Zip(string root, string id, params (string Name, string Text)[] entries)
    {
        Directory.CreateDirectory(ScenarioLibrary.FolderIn(root));
        using var zip = ZipFile.Open(Path.Combine(ScenarioLibrary.FolderIn(root), id + ".zip"), ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
    }
}
