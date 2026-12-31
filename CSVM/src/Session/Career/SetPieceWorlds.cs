using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Generated;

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

    // The release tier's world sweeps solve every biome and coast and print the rows fresh when one drifts. A kind has no
    // row while its share is 0.
    private static readonly (SetPieceKind Kind, string Biome, bool Coast, int[] Holding)[] Table =
    {
        (SetPieceKind.Dam, "appalachia", false, new[] { 3, 4, 8, 9, 10, 11, 15, 16, 17, 19, 20, 21, 24, 25, 27, 28, 30 }),
        (SetPieceKind.Harbour, "desert", true, new[] { 1, 2, 10, 11, 18, 19, 21, 22, 23, 26, 28, 30 }),
        (SetPieceKind.Harbour, "islands", false, new[] { 1, 2, 8, 10, 11, 18, 19, 20, 21, 22, 23, 26, 27, 28, 30 }),
        (SetPieceKind.Fort, "desert", false, new[] { 3, 11, 13, 14, 15, 18, 19, 20, 21, 27, 30 }),
        (SetPieceKind.Fort, "desert", true, new[] { 3, 11, 13, 14, 15, 18, 19, 20, 21, 27, 30 }),
        (SetPieceKind.Fort, "islands", false, new[] { 11, 13, 14, 15, 20, 21, 27 }),
        (SetPieceKind.Fort, "plains", false, new[] { 3, 11, 13, 14, 15, 18, 19, 20, 21, 27, 30 }),
        (SetPieceKind.Fort, "appalachia", false, new[] { 3, 11, 13, 14, 15, 18, 19, 20, 21, 27, 30 }),
        (SetPieceKind.Ruin, "desert", false, new[] { 2, 5, 6, 8, 10, 11, 12, 13, 14, 15, 20, 21, 22, 24, 29, 30 }),
        (SetPieceKind.Ruin, "desert", true, new[] { 2, 5, 6, 8, 10, 11, 12, 13, 14, 15, 20, 21, 22, 24, 29, 30 }),
        (SetPieceKind.Ruin, "islands", false, new[] { 2, 5, 6, 8, 10, 11, 12, 13, 14, 15, 20, 21, 22, 24, 29, 30 }),
        (SetPieceKind.Ruin, "plains", false, new[] { 2, 5, 6, 8, 10, 11, 12, 13, 14, 15, 20, 21, 22, 24, 29, 30 }),
        (SetPieceKind.Ruin, "appalachia", false, new[] { 2, 5, 6, 8, 10, 11, 12, 13, 14, 15, 20, 21, 22, 24, 29, 30 }),
    };

    /// <summary>The worlds of <paramref name="biome"/> a job about a <paramref name="kind"/> may fly, each naming it. They come in
    /// table order, so a board's dice draw the same one on every machine. Empty where none holds one.</summary>
    public static IReadOnlyList<GeneratedStage> WorldsOf(SetPieceKind kind, string biome) =>
        Table.Where(r => r.Kind == kind && r.Biome == biome).SelectMany(r => r.Holding.Select(s => new GeneratedStage(r.Biome, s, r.Coast, Piece: kind))).ToList();

    /// <summary>The name in the text tables of the set piece a contract over <paramref name="stage"/> is about: its kind, or the
    /// biome's own ruin. Null for a contract about none.</summary>
    public static string? PlaceOf(GeneratedStage? stage) => stage?.Piece switch
    {
        null => null,
        SetPieceKind.Ruin => BiomeProfile.Named(stage.Biome)?.SetPieces.Ruin,
        { } kind => GeneratedSites.KindOf(kind),
    };

    /// <summary>The kinds a <paramref name="job"/> may be about. A strike and a ground defence need works to fight over
    /// (<see cref="SetPieceKit.WorksOf"/>), a recon and a patrol pass any. No other job names one.</summary>
    public static IReadOnlyList<SetPieceKind> KindsOf(JobType job) => job switch
    {
        JobType.Strike or JobType.GroundDefence => Enum.GetValues<SetPieceKind>().Where(k => SetPieceKit.WorksOf(k).Count > 0).ToList(),
        JobType.Recon or JobType.Patrol => Enum.GetValues<SetPieceKind>(),
        _ => new List<SetPieceKind>(),
    };
}
