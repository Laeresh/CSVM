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
