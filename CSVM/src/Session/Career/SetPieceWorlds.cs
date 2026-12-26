using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;

namespace CSVM.Session.Career;

/// <summary>
/// The generated worlds a job about a designed block (<see cref="SetPiece"/>) may fly, per kind and biome. It lists every
/// world of seeds 1 to <see cref="Seeds"/> that holds one. A board asks it of every offer, so it solves no world.
/// Module entry: docs/architecture/Session.md on src/Session/Career/SetPieceWorlds.cs.
/// </summary>
public static class SetPieceWorlds
{
    /// <summary>The world seeds the table covers, from 1.</summary>
    public const int Seeds = 30;

    // The release tier's world sweeps solve every biome and coast and print the rows fresh when one drifts. Empty while the
    // profiles' shares are 0.
    private static readonly (SetPieceKind Kind, string Biome, bool Coast, int[] Holding)[] Table =
    {
    };

    /// <summary>The worlds of <paramref name="biome"/> that hold a <paramref name="kind"/>, in table order, so a board's dice draw
    /// the same one on every machine. Empty where none does.</summary>
    public static IReadOnlyList<GeneratedStage> WorldsOf(SetPieceKind kind, string biome) =>
        Table.Where(r => r.Kind == kind && r.Biome == biome).SelectMany(r => r.Holding.Select(s => new GeneratedStage(r.Biome, s, r.Coast))).ToList();
}
