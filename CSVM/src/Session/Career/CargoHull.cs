using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>The career's own cargo airship (#589): the generated model <c>cargo_hull</c> flown as a zeppelin. Its record
/// names the model's own nodes, so <c>ZeppelinRuntime</c> drives it as it drives a chapter hull.</summary>
internal static class CargoHull
{
    /// <summary>The model's file and the world node its record drives.</summary>
    public const string Node = "cargo_hull";

    // A section's canvas and a nacelle take what cargozep2's gas bag takes and a chapter AA gun takes.
    private const float BagHp = 120f;
    private const float EngineHp = 30f;

    private static readonly string[] Engines = { "leng1", "leng2", "leng3", "leng4", "reng1", "reng2", "reng3", "reng4" };

    private static SupplyDump.Kit? _kit;

    /// <summary><paramref name="borrowed"/>'s route, pose, motion and team on our hull: five gas bags of which three
    /// must survive, eight pooled engines, no broadside.</summary>
    public static ZeppelinDef Record(ZeppelinDef borrowed) => borrowed with
    {
        Node = Node,
        Healthy = Enumerable.Range(0, 5).Select(i => new ZeppelinHealthyZone($"envelope{i}", "panels")).ToArray(),
        NumHealthyRequired = 3,
        Gasbags = Enumerable.Range(0, 5).Select(i => new ZeppelinGasbag($"envelope{i}", BagHp, null)).ToArray(),
        Engines = Engines,
        EngineHp = EngineHp,
        LeftCannons = Array.Empty<ZeppelinCannon>(),
        RightCannons = Array.Empty<ZeppelinCannon>(),
        CannonHealth = Array.Empty<ZeppelinCannonHealth>(),
    };

    /// <summary>Builds the hull under <paramref name="parent"/> and indexes its names, so the zeppelin runtime finds it.
    /// It shows the cross tail and the side crane. Null where the model's file is missing.</summary>
    public static Node3D? Build(Node3D parent, AnimRuntime world)
    {
        _kit ??= Own();
        if (_kit?.Template(Node) is not { } template
            || _kit.Scene.BuildSubtree(template, collisionSkip: n => WorldBuilder.NoCollisionNode(_kit.Gamez, n), applyActive: true) is not { } hull)
        {
            Log.Warn("core", $"career: no generated '{Node}' to build, its raid has no prize");
            return null;
        }

        hull.Name = Node;
        GeneratedModels.HideHullsOf(hull);
        parent.AddChild(hull);
        world.IndexNames(hull);
        Log.Info("core", $"career: cargo hull built of {hull.GetChildCount()} named part(s)");
        return hull;
    }

    // What the hull draws: false builds a part switched off for a later swap, null leaves it out.
    private static bool? Shown(string part) => part switch
    {
        "mid" or "far" or "mid_deck" => null,
        "fins_h" or "deck" or "crane_trapeze" or "crane_stern" => false,
        _ when part.StartsWith("logo", StringComparison.Ordinal) || part.StartsWith("debris", StringComparison.Ordinal) => null,
        _ when part.StartsWith("frame", StringComparison.Ordinal) || part.EndsWith("_wreck", StringComparison.Ordinal) => false,
        _ => true,
    };

    // cargo_hull.py's collisions(): hull i is envelope section i, so a hit on the canvas reaches that gas bag's pool.
    private static string? HullOf(string part) =>
        part.StartsWith("envelope", StringComparison.Ordinal) ? "collision" + part["envelope".Length..] : null;

    private static SupplyDump.Kit? Own()
    {
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        if (builder.AddNamed(Node, Node, Shown, HullOf) is not { } root)
            return null;
        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems);
        Log.Info("core", $"career: cargo hull model read, {loaded} of {builder.Stems.Count} textures");
        var node = gamez.Nodes[root];
        return new SupplyDump.Kit(gamez, new SceneBuilder(gamez, textures, fullbright: true, generateCollision: true, cullBackfaces: true), _ => node);
    }
}
