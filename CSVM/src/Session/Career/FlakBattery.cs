using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A flak battery of our own generated model, stood where the world ships no AA gun to copy (<see cref="CareerSorties.ModelFor"/>).
/// Its root takes an AA gun's name, so ai.zrd's <c>MSG_TUR_AAA</c> entry (<c>NODES</c> <c>aagun**</c>) adopts its gun as a
/// chapter gun's copy. It is wired as a generated destructible, whose death shows its wreck and silences the gun.
/// Module entry: docs/architecture/Session.md on src/Session/Career/FlakBattery.cs.
/// </summary>
internal static class FlakBattery
{
    /// <summary>The generated model a battery stands.</summary>
    internal const string Model = "flak_battery";

    /// <summary>The prefix of a battery's root name, which <c>aagun**</c> matches with two digits after it.</summary>
    internal const string RootPrefix = "aagun";

    // Throws are seeded by a model's index; batteries take indices past the supply dumps' block.
    private const int IndexBase = 2_000_000;

    // Built once off any world, as the supply dump's own set is.
    private static SupplyDump.Kit? _own;

    /// <summary>The root name of battery <paramref name="number"/> (0 to 99), which <c>aagun**</c> matches.</summary>
    internal static string RootName(int number) => $"{RootPrefix}{number:00}";

    /// <summary>Builds battery <paramref name="number"/> under <paramref name="holder"/>, already in the world, and indexes it
    /// there. Returns its root and pool, or null where the model did not build. <paramref name="seed"/> draws its debris throws.</summary>
    internal static (Node3D Root, DestructibleRegistry.Instance Pool)? Build(Node3D holder, AnimRuntime world, int seed, int number)
    {
        // Adoption keys on the root name, so a number past two digits would share another battery's name.
        if (number is < 0 or > 99)
        {
            Log.Warn("core", $"career: flak battery {number} has no free two-digit name, not built");
            return null;
        }

        if ((_own ??= SupplyDump.Own(new[] { Model }, "the flak battery's")) is not { } kit || kit.Template(Model) is not { } template
            || kit.Scene.BuildSubtree(template, collisionSkip: n => WorldParts.NoCollisionNode(kit.Gamez, n), applyActive: true) is not { } copy)
        {
            Log.Warn("core", $"career: no generated '{Model}' to copy, the flak battery is not built");
            return null;
        }

        string name = RootName(number);
        copy.Name = name;
        copy.SetMeta(BuiltNode.NameMeta, name);
        copy.Transform = GeneratedModels.StandAt(Model, Vector3.Zero, 0f);
        holder.AddChild(copy);
        int stray = world.IndexSpawnedCopy(holder).Count;
        var models = GeneratedModels.Wire(world, holder, new[] { (new GeneratedModels.Placed(Model, name, IndexBase + number), copy) }, seed);
        if (stray > 0)
        {
            Log.Warn("core", $"career: {stray} chapter pool(s) anchored on the flak battery '{name}'");
        }

        return models?.Models.FirstOrDefault()?.Pool is { } pool ? (copy, pool) : null;
    }
}
