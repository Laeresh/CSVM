using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using CSVM.Flight.Hangar;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>A scenario that loaded. <see cref="Shipped"/> ones are game data and read-only. <see cref="Source"/> is its
/// file, folder or zip. <see cref="Hash"/> is the SHA-256 of its file's bytes, lower-case hex.</summary>
public sealed record LoadedScenario(string Id, Scenario Scenario, bool Shipped, string Source, string Hash);

/// <summary>
/// The scenarios a launch offers. Shipped ones are <c>&lt;id&gt;.json</c> files under <see cref="ShippedRoot"/>,
/// read through Godot since an export keeps them in the pck. Player ones sit under <c>&lt;dataRoot&gt;/Mods/Scenarios</c>,
/// each a folder or zip holding <see cref="DefinitionFile"/>, found as <see cref="ModPlanes"/> finds plane mods. A file that
/// fails is left out, logged and listed in <see cref="Skipped"/> with its reason. A root without <c>://</c> is an OS path,
/// which is how a test hands in its scratch folders. Format: docs/formats/scenarios.md.
/// </summary>
public sealed class ScenarioLibrary
{
    /// <summary>The shipped scenarios, committed under <c>CSVM/data/scenarios/</c> and exported through the preset's
    /// <c>data/*.json</c> include filter.</summary>
    public const string ShippedRoot = "res://data/scenarios";

    /// <summary>A player scenario's file, at the top of its folder or zip (or under the zip's one top folder).</summary>
    public const string DefinitionFile = "scenario.json";

    /// <summary>The largest scenario file read, in bytes. A file at every cap of the format is far smaller.</summary>
    public const int MaxFileBytes = 256 * 1024;

    private const string Extension = ".json";

    private ScenarioLibrary(IReadOnlyList<LoadedScenario> scenarios, IReadOnlyList<SkippedMod> skipped)
    {
        Scenarios = scenarios;
        Skipped = skipped;
    }

    /// <summary>The scenarios the session offers, empty until the launcher opens them.</summary>
    public static ScenarioLibrary Current { get; set; } = new(Array.Empty<LoadedScenario>(), Array.Empty<SkippedMod>());

    /// <summary>The scenarios that loaded: the shipped ones, then the player's, each in id order.</summary>
    public IReadOnlyList<LoadedScenario> Scenarios { get; }

    /// <summary>The files left out, in the order met, each with its reason.</summary>
    public IReadOnlyList<SkippedMod> Skipped { get; }

    /// <summary>The player scenarios' folder under the data root, or under the mods folder <paramref name="mods"/> (<c>--mods=</c>).</summary>
    public static string FolderIn(string dataRoot, string mods = ModPlanes.DefaultFolder) => Path.Combine(dataRoot, mods, "Scenarios");

    /// <summary>The scenarios under <paramref name="shippedRoot"/> and <paramref name="playerFolder"/>, null where the launch
    /// reads none. A plane is checked against <paramref name="mods"/> as well as the stock planes. A player id a shipped
    /// scenario or an earlier player one already holds, matched without case, is skipped.</summary>
    public static ScenarioLibrary Open(string shippedRoot, string? playerFolder, ModPlanes mods)
    {
        var loaded = new List<LoadedScenario>();
        var skipped = new List<SkippedMod>();
        foreach (string name in ShippedNames(shippedRoot).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            string path = $"{shippedRoot}/{name}{Extension}";
            Try(name, path, () => Load(name, path, true, ReadShipped(path), mods));
        }

        if (playerFolder != null && Directory.Exists(playerFolder))
        {
            var sources = Directory.EnumerateFileSystemEntries(playerFolder)
                .Where(s => Directory.Exists(s) || s.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
            foreach (string source in sources)
            {
                bool zip = !Directory.Exists(source);
                string id = zip ? Path.GetFileNameWithoutExtension(source) : Path.GetFileName(source);
                Try(id, source, () => Load(id, source, false, ReadPlayer(source, zip), mods));
            }
        }

        Log.Info("core", $"scenarios: {loaded.Count} loaded, {skipped.Count} skipped from {shippedRoot} and {playerFolder ?? "no player folder"}");
        return new(loaded, skipped);

        void Try(string id, string source, Func<LoadedScenario> load)
        {
            try
            {
                var scenario = load();
                if (loaded.Any(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException($"id {id} is taken by an earlier scenario");
                }

                loaded.Add(scenario);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                skipped.Add(new SkippedMod(id, source, e.Message));
                Log.Warn("core", $"scenario {id} skipped: {e.Message} ({source})");
            }
        }
    }

    /// <summary>The scenario whose id is <paramref name="id"/>, matched without case, or null.</summary>
    public LoadedScenario? Find(string id) =>
        Scenarios.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    private static LoadedScenario Load(string id, string source, bool shipped, byte[] bytes, ModPlanes mods)
    {
        // Through a stream reader, which drops a UTF-8 byte order mark.
        string text = new StreamReader(new MemoryStream(bytes)).ReadToEnd();
        var read = Scenario.Read(text, mods);
        return read.Scenario is { } scenario
            ? new LoadedScenario(id, scenario, shipped, source, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant())
            : throw new InvalidDataException(string.Join("; ", read.Reasons));
    }

    private static byte[] ReadPlayer(string source, bool zip)
    {
        var files = zip ? ModPlanes.ZipFiles(source, DefinitionFile) : ModPlanes.FolderFiles(source);
        if (!files.TryGetValue(DefinitionFile, out string? at))
        {
            throw new InvalidDataException($"no {DefinitionFile} at its top");
        }

        if (!zip)
        {
            using var file = File.OpenRead(at);
            return Capped(file);
        }

        using var archive = ZipFile.OpenRead(source);
        using var entry = archive.GetEntry(at)!.Open();
        return Capped(entry);
    }

    // Reads at most one byte past the cap, so a zip entry that lies about its size still stops there.
    private static byte[] Capped(Stream stream)
    {
        var buffer = new byte[MaxFileBytes + 1];
        int length = 0;
        for (int n; length < buffer.Length && (n = stream.Read(buffer, length, buffer.Length - length)) > 0;)
        {
            length += n;
        }

        return length <= MaxFileBytes ? buffer[..length] : throw TooLarge();
    }

    private static InvalidDataException TooLarge() => new($"the scenario file is over {MaxFileBytes} bytes");

    private static IEnumerable<string> ShippedNames(string root)
    {
        if (root.Contains("://"))
        {
            return ResNames(root);
        }

        return Directory.Exists(root)
            ? Directory.GetFiles(root, "*" + Extension).Select(f => Path.GetFileNameWithoutExtension(f)!)
            : Array.Empty<string>();
    }

    private static byte[] ReadShipped(string path)
    {
        if (!path.Contains("://"))
        {
            using var file = File.OpenRead(path);
            return Capped(file);
        }

        byte[] bytes = ResBytes(path);
        return bytes.Length <= MaxFileBytes ? bytes : throw TooLarge();
    }

    // The Godot calls sit in their own members, so a unit test over OS paths never reaches the engine.
    private static IEnumerable<string> ResNames(string folder) =>
        Godot.DirAccess.DirExistsAbsolute(folder)
            ? Godot.DirAccess.GetFilesAt(folder).Where(f => f.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)).Select(f => f[..^Extension.Length])
            : Array.Empty<string>();

    private static byte[] ResBytes(string path) => Godot.FileAccess.GetFileAsBytes(path);
}
