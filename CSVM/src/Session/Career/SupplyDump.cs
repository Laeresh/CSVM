using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A supply dump built from our own generated models instead of a chapter's hut. Each dump draws its own layout
/// (<see cref="Layout"/>): two or three crate stacks, loose crates and up to two tents. Each is copied from a model the world built and wired
/// as its own destructible. The first stack is the counted target; its neighbours die in its blast and it in theirs, so
/// the cluster falls together.
/// Module entry: docs/architecture/Session.md on src/Session/Career/SupplyDump.cs.
/// </summary>
internal static class SupplyDump
{
    // Throws are seeded by a model's index; dumps take indices past any world's objects, so no two share a throw.
    private const int IndexBase = 1_000_000;

    // Each dump's parts take indices in a block this wide, more than a layout's most parts.
    private const int IndexBlock = 16;

    // Every part's middle stays this close to every stack's, inside half a stack's 20 m blast radius. So one stack's
    // death passes full damage to every part, and two stacks' blasts outweigh a tent's hit points.
    private const float ChainMetres = 9f;

    // Clear ground kept between two parts' footprint circles.
    private const float Gap = 0.6f;

    private const int Tries = 40;

    private static readonly string[] Models = { "crate_stack", "crate", "tent_wall", "tent_bell" };

    /// <summary>Whether the world built every model a dump copies, which only a generated world with them does.</summary>
    internal static bool Buildable(GameZ gamez) => Models.All(m => GeneratedModels.TemplateOf(gamez, m) != null);

    /// <summary>A dump's parts drawn from <paramref name="seed"/>: each model, its middle (x, z) in the dump's frame in
    /// metres and its heading. The first is the counted stack at the middle.</summary>
    internal static List<(string Model, float X, float Z, float Heading)> Layout(int seed)
    {
        var rng = new Random(seed);
        var parts = new List<(string Model, float X, float Z, float Heading)> { ("crate_stack", 0f, 0f, Square()) };
        float Square() => (rng.Next(4) * 90f) + ((float)rng.NextDouble() * 16f) - 8f;
        float Radius(string model) => MathF.Max(GeneratedSettlements.HalfOf(model).X, GeneratedSettlements.HalfOf(model).Y);
        void Add(string model, bool squared)
        {
            for (int t = 0; t < Tries; t++)
            {
                float a = (float)rng.NextDouble() * MathF.Tau, r = ChainMetres * MathF.Sqrt((float)rng.NextDouble());
                float x = r * MathF.Cos(a), z = r * MathF.Sin(a);
                if (parts.Any(p => Near(p, x, z) < Radius(p.Model) + Radius(model) + Gap
                    || (p.Model == "crate_stack" && Near(p, x, z) > ChainMetres)))
                    continue;
                parts.Add((model, x, z, squared ? Square() : (float)rng.NextDouble() * 360f));
                return;
            }
        }

        // Stacks first, so every later part is held to each of them; a part with no room left is dropped.
        for (int k = rng.Next(1, 3); k > 0; k--)
            Add("crate_stack", true);
        for (int k = rng.Next(3); k > 0; k--)
            Add(rng.Next(2) == 0 ? "tent_wall" : "tent_bell", true);
        for (int k = rng.Next(2, 6); k > 0; k--)
            Add("crate", false);
        return parts;
    }

    /// <summary>Builds dump <paramref name="number"/> under <paramref name="holder"/>, already in the world, each part on
    /// <paramref name="ground"/> where it answers. Its layout is drawn from the number and the holder's position, so a
    /// sortie lays it the same each time. Returns the counted stack's pool, or null where a part did not build.</summary>
    internal static DestructibleRegistry.Instance? Build(Node3D holder, AnimRuntime world, SceneBuilder scene, GameZ gamez, IGroundProbe? ground, int number)
    {
        var at0 = holder.Position;
        var layout = Layout(unchecked((number * 7919) + ((int)MathF.Round(at0.X) * 104729) + ((int)MathF.Round(at0.Z) * 1299709)));
        var parts = new List<(GeneratedModels.Placed, Node3D)>();
        for (int k = 0; k < layout.Count; k++)
        {
            var (model, x, z, heading) = layout[k];
            if (GeneratedModels.TemplateOf(gamez, model) is not { } template
                || scene.BuildSubtree(template, collisionSkip: n => WorldBuilder.NoCollisionNode(gamez, n), applyActive: true) is not { } copy)
            {
                Log.Warn("core", $"career: no generated '{model}' to copy, the supply dump is not built");
                return null;
            }

            var at = holder.Transform * new Vector3(x, 0f, z);
            float y = ground?.Sample(at.X, at.Z) is { } sample ? sample.Height - holder.Position.Y : 0f;
            // Siblings need their own names, and Godot would rename a clash to an anonymous one.
            copy.Name = $"pm_{model}_dump{k}";
            copy.Transform = GeneratedModels.StandAt(model, new Vector3(x, y, z), heading);
            holder.AddChild(copy);
            parts.Add((new GeneratedModels.Placed(model, copy.Name, IndexBase + (number * IndexBlock) + k), copy));
        }

        int chapter = world.IndexSpawnedCopy(holder).Count;
        var models = GeneratedModels.Wire(world, holder, parts, gamez.Generated?.Seed ?? 0);
        Log.Info("core", $"career: supply dump {number} of {parts.Count} generated model(s), {models?.Models.Count ?? 0} wired{(chapter > 0 ? Log.Format($", {chapter} chapter pool(s) on them") : "")}");
        return models?.Models.FirstOrDefault(m => m.Pool.Anchor == parts[0].Item2)?.Pool;
    }

    private static float Near((string Model, float X, float Z, float Heading) p, float x, float z) => MathF.Sqrt(((p.X - x) * (p.X - x)) + ((p.Z - z) * (p.Z - z)));
}
