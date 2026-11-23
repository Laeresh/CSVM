using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.World;
using Godot;

namespace CSVM.Testing;

/// <summary>Suites for the career's sortie seam: what a generated strike stands in an original
/// world.</summary>
internal static class CareerSuites
{
    // Hawaii's camp building and AA gun, both placed world content with a chapter-scope def.
    private static readonly string[] Models = { "unit31", "aagun01" };

    // Far from either original, on open ground or sea, which this suite does not care about.
    private static readonly Vector3 CopyAt = new(6000f, 200f, 6000f);

    [Suite("career-target-copy",
        "a strike target copied from a placed Hawaii model (camp building unit31, AA gun aagun01) gets a damage pool "
        + "of its own at the def's health, dies through its own death sequence to its destroyed pose, and leaves the "
        + "original standing at full health; the copied gun is adopted as an emplacement of its own, alive until the copy dies")]
    internal static void CareerTargetCopy(TestContext ctx)
    {
        // The mission-override form, which is never cached: this suite adds nodes to the world.
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        ctx.WithWorld("C3", collision: true, "M01", world =>
        {
            ProjectilePool? live = null;
            TurretEmplacementRuntime? emplacements = null;
            try
            {
                live = new ProjectilePool(world.Textures, null, null);
                ctx.Host.AddChild(live);
                emplacements = new TurretEmplacementRuntime(TurretDefs.Load(ctx.Zrdr), WeaponDefs.Load(ctx.Zrdr, null),
                    (pattern, scope) => world.Runtime.FindNodes(pattern, scope), live, world.Runtime.WorldRoot);
                foreach (string name in Models)
                {
                    CopyAndKill(ctx, world, name, emplacements);
                }
            }
            finally
            {
                emplacements?.Free();
                live?.Free();
            }
        });
    }

    private static void CopyAndKill(TestContext ctx, TestWorld world, string name, TurretEmplacementRuntime emplacements)
    {
        var model = world.Gamez.FindByName(name);
        var original = world.Runtime.Destructibles.All.FirstOrDefault(i => AnimRuntime.NameOf(i.Anchor) == name);
        ctx.Check(model != null && world.Gamez.IsPlaced(model) && original != null,
            $"{name} is placed Hawaii content with a damage pool of its own");
        if (model == null || original == null || world.Session.Builder.Scene.BuildSubtree(model) is not { } copy)
        {
            return;
        }

        // The original's pose before, which a mission may already hide; the copy must not move it.
        var before = Pose(original.Anchor);
        copy.Name = name;
        copy.Position = CopyAt;
        world.Session.Root.AddChild(copy);
        var pool = world.Runtime.IndexSpawnedCopy(copy).FirstOrDefault(p => p.Anchor == copy || copy.IsAncestorOf(p.Anchor));
        ctx.Check(pool != null && pool != original && Mathf.IsEqualApprox(pool.MaxHealth, original.MaxHealth),
            $"{name}'s copy registered its own pool at {pool?.MaxHealth ?? 0f:0} HP (the original's is {original.MaxHealth:0})");
        if (pool == null)
        {
            return;
        }

        // Only a gun has an ai.zrd site; a building adopts nothing and leaves the world's count alone.
        int before0 = emplacements.Count;
        var guns = emplacements.Adopt(copy);
        bool gun = name.StartsWith("aagun", System.StringComparison.Ordinal);
        ctx.Check(gun ? guns.Count == 1 && guns[0].Site is { } site && (site == copy || copy.IsAncestorOf(site)) && guns[0].Alive : guns.Count == 0,
            $"{name}'s copy adopted {guns.Count} emplacement(s){(gun ? ", standing on the copy and alive" : "")} ({before0} before, {emplacements.Count} after)");

        int hits = 0;
        while (pool.Status != DestructibleRegistry.State.Destroyed && hits < 100)
        {
            hits++;
            world.Runtime.DamageAt(pool.Anchor, 5f);
        }

        for (int i = 0; i < 60; i++)
        {
            world.Runtime.Advance(1f / 60f);
        }

        ctx.Check(pool.Status == DestructibleRegistry.State.Destroyed, $"{name}'s copy died after {hits} hits of 5");
        ctx.Check(guns.All(g => !g.Alive), $"{name}'s adopted emplacement died with the copy");
        ctx.Check(original.Status == DestructibleRegistry.State.Healthy && Mathf.IsEqualApprox(original.Health, original.MaxHealth),
            $"{name}'s original stands untouched ({original.Status}, {original.Health:0}/{original.MaxHealth:0} HP)");
        var (copyHealthy, copyDestroyed) = Pose(copy);
        var after = Pose(original.Anchor);
        ctx.Check(copyHealthy == 0 && copyDestroyed > 0,
            $"{name}'s copy took its destroyed pose ({copyHealthy} healthy, {copyDestroyed} destroyed nodes shown)");
        ctx.Check(after == before && before.Healthy > 0 && before.Destroyed == 0,
            $"{name}'s original keeps its pose ({after.Healthy} healthy, {after.Destroyed} destroyed nodes shown, {before.Healthy} and {before.Destroyed} before)");
        ctx.Note($"{name}: copy at {CopyAt} died in {hits} hits of 5 HP; the original kept its pose");
    }

    // How many nodes named healthy and destroyed under root have their own visible flag set. The
    // death sequence flips those flags, so the count holds even under an ancestor a mission hides.
    private static (int Healthy, int Destroyed) Pose(Node3D root)
    {
        int healthy = 0, destroyed = 0;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is Node3D { Visible: true } n3)
            {
                string named = AnimRuntime.NameOf(n3);
                healthy += named == "healthy" ? 1 : 0;
                destroyed += named == "destroyed" ? 1 : 0;
            }

            foreach (var child in n.GetChildren())
            {
                stack.Push(child);
            }
        }

        return (healthy, destroyed);
    }
}
