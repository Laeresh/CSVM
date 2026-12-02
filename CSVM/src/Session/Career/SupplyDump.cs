using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A supply dump built from our own generated models instead of a chapter's hut: two crate stacks, loose crates and a
/// wall tent. Each is copied from a model the world built and wired as its own destructible. The first stack is the
/// counted target; its neighbours die in its blast and it in theirs, so the cluster falls together.
/// Module entry: docs/architecture/Session.md on src/Session/Career/SupplyDump.cs.
/// </summary>
internal static class SupplyDump
{
    // Throws are seeded by a model's index; dumps take indices past any world's objects, so no two share a throw.
    private const int IndexBase = 1_000_000;

    // Each part's model, its middle (x, z) in the dump's frame in metres, and its heading. The first is counted.
    private static readonly (string Model, float X, float Z, float Heading)[] Parts =
    {
        ("crate_stack", 0f, 0f, 0f),
        ("crate_stack", 5.5f, 1.5f, 90f),
        ("crate", -3.5f, 1f, 20f),
        ("crate", -3f, -2.2f, 65f),
        ("crate", 3.5f, -3f, 10f),
        ("tent_wall", -1f, -8f, 0f),
    };

    /// <summary>Whether the world built every model a dump copies, which only a generated world with them does.</summary>
    internal static bool Buildable(GameZ gamez) => Parts.All(p => GeneratedModels.TemplateOf(gamez, p.Model) != null);

    /// <summary>Builds dump <paramref name="number"/> under <paramref name="holder"/>, already in the world, each part on
    /// <paramref name="ground"/> where it answers. Returns the counted stack's pool, or null where a part did not build.</summary>
    internal static DestructibleRegistry.Instance? Build(Node3D holder, AnimRuntime world, SceneBuilder scene, GameZ gamez, IGroundProbe? ground, int number)
    {
        var parts = new List<(GeneratedModels.Placed, Node3D)>();
        for (int k = 0; k < Parts.Length; k++)
        {
            var (model, x, z, heading) = Parts[k];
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
            parts.Add((new GeneratedModels.Placed(model, copy.Name, IndexBase + (number * Parts.Length) + k), copy));
        }

        int chapter = world.IndexSpawnedCopy(holder).Count;
        var models = GeneratedModels.Wire(world, holder, parts, gamez.Generated?.Seed ?? 0);
        Log.Info("core", $"career: supply dump {number} of {parts.Count} generated model(s), {models?.Models.Count ?? 0} wired{(chapter > 0 ? Log.Format($", {chapter} chapter pool(s) on them") : "")}");
        return models?.Models.FirstOrDefault(m => m.Pool.Anchor == parts[0].Item2)?.Pool;
    }
}
