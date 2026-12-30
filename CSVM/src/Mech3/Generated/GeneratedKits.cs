using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The kits a profile's feature groups are built from: models of the catalogue (<see cref="GeneratedModels"/>) with their
/// layout, whichever biome names them. Each table holds the kits one kind of feature can lay. A fixed layout is
/// its parts and their places. A town laid by rules names the models that fill each role, and the rule stays with its placer.
/// A profile's group names its kits with a share each, which <see cref="Pick{T}"/> chooses by.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedKits.cs.
/// </summary>
public static class GeneratedKits
{
    /// <summary>The valley farms' farmsteads (<see cref="GeneratedFarms"/>), the front toward the valley floor. Each fits
    /// the placer's yard. The same offsets are in <c>farms.py</c>'s FARMSTEAD.</summary>
    public static IReadOnlyDictionary<string, (string Model, Vector2 Offset)[]> Farmsteads { get; } =
        new Dictionary<string, (string Model, Vector2 Offset)[]>(StringComparer.Ordinal)
        {
            ["farmstead"] = new[]
            {
                ("farmhouse", Vector2.Zero), ("bank_barn", new Vector2(-4f, -46f)), ("springhouse", new Vector2(15f, 7f)),
                ("pump_trough", new Vector2(9f, -11f)), ("silo", new Vector2(17f, -42f)), ("corn_crib", new Vector2(24f, -22f)),
                ("wagon_shed", new Vector2(-28f, -22f)), ("chicken_house", new Vector2(-22f, 4f)),
                ("fence_split", new Vector2(-14f, 22f)), ("fence_wire", new Vector2(14f, 22f)),
            },
        };

    /// <summary>The lumber camps (<see cref="GeneratedCamps"/>), the log side toward the cut. The same offsets are in
    /// <c>farms.py</c>'s CAMP.</summary>
    public static IReadOnlyDictionary<string, (string Model, Vector2 Offset)[]> LumberCamps { get; } =
        new Dictionary<string, (string Model, Vector2 Offset)[]>(StringComparer.Ordinal)
        {
            ["lumber_camp"] = new[]
            {
                ("sawmill", Vector2.Zero), ("log_deck", new Vector2(-34f, 2f)), ("log_loader", new Vector2(-34f, -14f)),
                ("log_car", new Vector2(-30f, -26f)), ("lumber_stacks", new Vector2(8f, 30f)), ("bunkhouse", new Vector2(-14f, 50f)),
                ("cookhouse", new Vector2(10f, 52f)), ("camp_stable", new Vector2(34f, 46f)),
            },
        };

    /// <summary>The hideouts (<see cref="GeneratedCamps"/>), the front toward the strip. Each holds a <c>plane_shelter</c>,
    /// before which planes park. The same offsets are in <c>farms.py</c>'s HIDEOUT and HIDEOUT_TENTS.</summary>
    public static IReadOnlyDictionary<string, (string Model, Vector2 Offset)[]> Hideouts { get; } =
        new Dictionary<string, (string Model, Vector2 Offset)[]>(StringComparer.Ordinal)
        {
            ["hideout"] = new[]
            {
                ("tipple_ruin", Vector2.Zero), ("mine_portal", new Vector2(-6f, -42f)), ("still", new Vector2(-32f, 18f)),
                ("plane_shelter", new Vector2(46f, 38f)), ("fuel_dump", new Vector2(72f, 16f)), ("lookout", new Vector2(-26f, -16f)),
                ("radio_mast", new Vector2(16f, -24f)), ("tent_wall", new Vector2(-6f, 26f)), ("tent_bell", new Vector2(8f, 30f)),
                ("crate_stack", new Vector2(24f, 24f)), ("crate", new Vector2(28f, 20f)),
            },
        };

    /// <summary>The mines a <see cref="CoalTown"/> names, the tipple first. The same offsets are in <c>coal_town.py</c>'s MINE.</summary>
    public static IReadOnlyDictionary<string, (string Model, Vector2 Offset)[]> Mines { get; } =
        new Dictionary<string, (string Model, Vector2 Offset)[]>(StringComparer.Ordinal)
        {
            ["mine"] = new[] { ("tipple", Vector2.Zero), ("headframe", new Vector2(-8f, -84f)), ("powerhouse", new Vector2(26f, -112f)) },
        };

    /// <summary>Every kit placed as several files about one point, by name: each part and its (x, z) offset in metres. The
    /// parts share one frame, so each stands, burns and falls alone. <c>--debug-models</c> stands one by its name.</summary>
    public static IReadOnlyDictionary<string, (string Model, Vector2 Offset)[]> Groups { get; } =
        new[] { Mines, Farmsteads, LumberCamps, Hideouts }.SelectMany(t => t).ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);

    /// <summary>The survey grid's farmsteads (<see cref="GeneratedSettlements"/>). Each keeps the lane at u = 64 clear out to
    /// v = 64, and the back of the yard clear for a <see cref="YardCamps"/> kit.</summary>
    public static IReadOnlyDictionary<string, YardFarm> YardFarms { get; } = new Dictionary<string, YardFarm>(StringComparer.Ordinal)
    {
        // The house by the track, the barn across the lane, the windmill behind the house, the bins in a row.
        ["timber_farm_row"] = new(new[] { ("house", 36f, 22f, false), ("barn", 96f, 42f, false), ("windmill", 44f, 54f, false) },
            "grain_bin", new[] { (70f, 80f), (77.5f, 80f), (85f, 80f), (92.5f, 80f) }),

        // The barn across the back at the lane's head, the windmill across the lane from the house, the bins in an L.
        ["timber_farm_ell"] = new(new[] { ("house", 36f, 24f, false), ("barn", 64f, 100f, false), ("windmill", 96f, 30f, false) },
            "grain_bin", new[] { (92f, 60f), (99.5f, 60f), (107f, 60f), (107f, 67.5f) }),

        // The house across the lane, the barn side-on at the left facing the yard, the bins in a square behind.
        ["timber_farm_square"] = new(new[] { ("house", 92f, 24f, false), ("barn", 30f, 80f, true), ("windmill", 104f, 54f, false) },
            "grain_bin", new[] { (72f, 96f), (79.5f, 96f), (72f, 103.5f), (79.5f, 103.5f) }),
    };

    /// <summary>What turns a derelict <see cref="YardFarms"/> farmstead into a pirate base, in its yard's frame (u, v).</summary>
    public static IReadOnlyDictionary<string, (string Model, float U, float V)[]> YardCamps { get; } =
        new Dictionary<string, (string Model, float U, float V)[]>(StringComparer.Ordinal)
        {
            ["tent_camp"] = new[]
            {
                ("tent_wall", 20f, 104f), ("tent_wall", 32f, 104f), ("tent_bell", 48f, 112f), ("crate_stack", 96f, 108f),
                ("crate_stack", 104f, 116f), ("crate", 88f, 116f), ("crate", 112f, 104f), ("crate", 90f, 100f),
            },
        };

    /// <summary>The fly-through barns, one model each.</summary>
    public static IReadOnlyDictionary<string, string> Barns { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["fly_through_barn"] = "big_barn",
    };

    /// <summary>The towns <see cref="GeneratedSettlements"/> lays along a main street.</summary>
    public static IReadOnlyDictionary<string, StreetTown> StreetTowns { get; } = new Dictionary<string, StreetTown>(StringComparer.Ordinal)
    {
        ["grain_town"] = new(new[] { "store_a", "store_b", "store_c" }, new[] { "town_house_a", "town_house_b" }, "elevator_timber",
            new[] { "elevator_concrete", "elevator_concrete_2", "elevator_concrete_3", "elevator_concrete_4" }),
    };

    /// <summary>The towns <see cref="GeneratedCoalTowns"/> lays at a siding.</summary>
    public static IReadOnlyDictionary<string, CoalTown> CoalTowns { get; } = new Dictionary<string, CoalTown>(StringComparer.Ordinal)
    {
        ["coal_town"] = new(Mine: "mine", Vent: "vent_house", Portal: "mine_portal", Loaded: "hopper_loaded", Empty: "hopper_empty",
            Engine: "locomotive", Depot: "depot", WaterTower: "water_tower", Store: "company_store", Church: "church",
            Houses: new[] { "company_house", "company_house_2", "company_house_3" }),
    };

    /// <summary>One of the kits a profile's group names, each as likely as its share. A group naming one draws nothing. One
    /// naming more draws once, and equal shares pick as <see cref="Random.Next(int)"/> over their count does.</summary>
    public static T Pick<T>(IReadOnlyDictionary<string, T> kits, IReadOnlyDictionary<string, double> shares, Random rng)
    {
        if (shares.Count == 1)
            return kits[shares.Keys.First()];
        double at = rng.NextDouble() * shares.Values.Sum(), up = 0.0;
        foreach (var (name, share) in shares)
        {
            up += share;
            if (at < up)
                return kits[name];
        }
        return kits[shares.Keys.Last()];
    }

    /// <summary>A farmstead in its yard's frame, u along the section line and v in from it, metres. A side-on
    /// building faces +u. A farm fills the first few of the bins' places, in order.</summary>
    public sealed record YardFarm((string Model, float U, float V, bool Side)[] Buildings, string Bin, (float U, float V)[] Bins)
    {
        /// <summary>Every model it lays, intact.</summary>
        public IEnumerable<string> Models => Buildings.Select(b => b.Model).Append(Bin);
    }

    /// <summary>A main-street town's roles. Its rows draw from the stores and houses. Every town has the elevator, and some
    /// add one of the painted ones.</summary>
    public sealed record StreetTown(string[] Stores, string[] Houses, string Elevator, string[] Painted)
    {
        /// <summary>Every model it lays.</summary>
        public IEnumerable<string> Models => Stores.Concat(Houses).Append(Elevator).Concat(Painted);
    }

    /// <summary>A coal town's roles. The vent house and portal stand above its mine (<see cref="Mines"/>), the cars on the
    /// siding. Each house row draws one of the houses, its paints.</summary>
    public sealed record CoalTown(string Mine, string Vent, string Portal, string Loaded, string Empty, string Engine, string Depot, string WaterTower,
        string Store, string Church, string[] Houses)
    {
        /// <summary>Every model it lays.</summary>
        public IEnumerable<string> Models =>
            Mines[Mine].Select(p => p.Model).Concat(new[] { Vent, Portal, Loaded, Empty, Engine, Depot, WaterTower, Store, Church }).Concat(Houses);
    }
}
