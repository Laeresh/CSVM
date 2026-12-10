using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;

namespace CSVM.Session.Career;

/// <summary>
/// The generated worlds a train job may fly, per biome: every world of seeds 1 to <see cref="Seeds"/> whose solved rail
/// gives a route (<see cref="Train.Route"/>). A board asks it of every offer, so it solves no world.
/// Module entry: docs/architecture/Session.md on src/Session/Career/TrainWorlds.cs.
/// </summary>
public static class TrainWorlds
{
    /// <summary>The world seeds the table covers, from 1.</summary>
    public const int Seeds = 30;

    // The release tier's TrainWorldsSolvedTests solves every (biome, coast) row and prints this table fresh when it drifts.
    private static readonly (string Biome, bool Coast, int[] Routed)[] Table =
    {
        ("appalachia", false, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30 }),
        ("plains", false, new[] { 1, 2, 3, 4, 5, 7, 8, 10, 11, 12, 13, 14, 15, 16, 19, 20, 21, 23, 24, 25, 27, 28, 29, 30 }),
        ("desert", false, new[] { 2, 4, 5, 6, 7, 8, 10, 12, 14, 15, 16, 17, 19, 21, 22, 29 }),
        ("desert", true, new[] { 4, 9, 14, 15, 16, 17, 27, 29 }),
    };

    /// <summary>The rows the table holds: a biome and its coast layout. A biome missing here lays no rail (the islands').</summary>
    public static IEnumerable<(string Biome, bool Coast)> Rows => Table.Select(r => (r.Biome, r.Coast));

    /// <summary>The worlds of <paramref name="biome"/> a train job may fly, in table order, so a board's dice draw the same one on
    /// every machine. Empty for a biome with no rail.</summary>
    public static IReadOnlyList<GeneratedStage> WorldsOf(string biome) =>
        Table.Where(r => r.Biome == biome).SelectMany(r => r.Routed.Select(s => new GeneratedStage(r.Biome, s, r.Coast))).ToList();
}
