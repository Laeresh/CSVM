using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;

namespace CSVM.Session.World;

/// <summary>
/// The shipped zeppelin classes: <c>rules.json</c> and every class file beside it under <c>CSVM/data/zeppelins/</c>, each
/// resolved through <see cref="ZeppelinClass.Resolve"/>. Loading it hands the rules' penetration tiers to the gas bag gate
/// (<see cref="GasbagGate.PenetrationTiers"/>). Format page: docs/formats/zeppelin-classes.md.
/// </summary>
public sealed class ZeppelinCatalogue
{
    /// <summary>The shipped folder, read through Godot so it reaches the pck in an exported build.</summary>
    public const string Folder = "res://data/zeppelins";

    private const string RulesFile = "rules.json";

    private static ZeppelinCatalogue? _shipped;

    private ZeppelinCatalogue(ZeppelinRules rules, IReadOnlyDictionary<string, ZeppelinClass> classes)
    {
        Rules = rules;
        Classes = classes;
    }

    /// <summary>The shipped catalogue, read on first use. A malformed shipped file throws <see cref="InvalidDataException"/>.
    /// The test assembly binds it from the repository's folder, since <c>res://</c> needs the engine.</summary>
    public static ZeppelinCatalogue Shipped
    {
        get => _shipped ??= Load(Folder);
        internal set => _shipped = value;
    }

    public ZeppelinRules Rules { get; }

    /// <summary>Each class by its file's name without <c>.json</c>.</summary>
    public IReadOnlyDictionary<string, ZeppelinClass> Classes { get; }

    /// <summary>A class's or a paint job's name as a player reads it.</summary>
    public static string Title(string name) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('_', ' '));

    /// <summary>The rules and classes in <paramref name="folder"/>, a <c>res://</c> or an OS path.</summary>
    public static ZeppelinCatalogue Load(string folder)
    {
        bool viaGodot = folder.Contains("://", StringComparison.Ordinal);
        byte[] Bytes(string name) => viaGodot ? ResBytes($"{folder}/{name}") : File.ReadAllBytes(Path.Combine(folder, name));
        var rules = ZeppelinRules.Parse(RulesFile, Bytes(RulesFile));
        var names = viaGodot ? ResNames(folder) : Directory.GetFiles(folder).Select(Path.GetFileName).OfType<string>();
        var classes = names.Where(n => n.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && n != RulesFile)
            .Select(n => ZeppelinClass.Resolve(n, Bytes(n), rules)).ToDictionary(c => c.Name, StringComparer.Ordinal);
        GasbagGate.PenetrationTiers = rules.PenetrationTiers;
        return new ZeppelinCatalogue(rules, classes);
    }

    // The Godot calls sit in their own members, so a unit test over an OS path never reaches the engine.
    private static byte[] ResBytes(string path) => Godot.FileAccess.GetFileAsBytes(path);

    private static string[] ResNames(string folder) => Godot.DirAccess.GetFilesAt(folder);
}
