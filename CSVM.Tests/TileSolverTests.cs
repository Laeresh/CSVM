using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The shipped desert tile set and the solver that lays it out
/// (<see cref="SeamTiles"/>, <see cref="TileSolver"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class TileSolverTests
{
    /// <summary>The shipped desert tiles, read from the repo.</summary>
    internal static readonly SeamTiles Desert =
        SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "desert.json")));

    /// <summary>Every seam name the set uses, from either side.</summary>
    private static readonly string[] Seams = Desert.Tiles.SelectMany(t => t.Edges)
        .SelectMany(e => new[] { e, SeamTiles.Reverse(e) }).Distinct().ToArray();

    /// <summary>A crossing's position flips with the walk, and reversing twice gives the name back.</summary>
    [Fact]
    public void ReverseSwapsCornersAndMirrorsTheCrossing()
    {
        Assert.Equal("HL7", SeamTiles.Reverse("LH3"));
        Assert.Equal("LLw3", SeamTiles.Reverse("LLw7"));
        Assert.Equal("HH", SeamTiles.Reverse("HH"));
        Assert.All(Seams, s => Assert.Equal(s, SeamTiles.Reverse(SeamTiles.Reverse(s))));
    }

    /// <summary>Any two turned tiles whose seams match have the same heights along that edge, so
    /// the solver's match is a join without a step.</summary>
    [Fact]
    public void MatchingSeamsMeetAtOneHeight()
    {
        int last = Desert.Samples - 1;
        for (int a = 0; a < Desert.Tiles.Count; a++)
        {
            for (int ra = 0; ra < 4; ra++)
            {
                for (int b = 0; b < Desert.Tiles.Count; b++)
                {
                    for (int rb = 0; rb < 4; rb++)
                    {
                        if (Desert.EdgeOf(b, rb, 2) != SeamTiles.Reverse(Desert.EdgeOf(a, ra, 0)))
                        {
                            continue;
                        }
                        // a's +x edge against b's -x edge.
                        for (int j = 0; j <= last; j++)
                        {
                            Assert.Equal(Desert.HeightOf(a, ra, last, j), Desert.HeightOf(b, rb, 0, j));
                        }
                    }
                }
            }
        }
    }

    /// <summary>Every four seams that agree at their corners name some turned tile. A cell whose
    /// neighbours are placed then always has a fit, so the solver never runs into a dead end.</summary>
    [Fact]
    public void EveryCornerPatternHasATile()
    {
        var have = new HashSet<string>();
        for (int t = 0; t < Desert.Tiles.Count; t++)
        {
            for (int r = 0; r < 4; r++)
            {
                have.Add(string.Join(",", Enumerable.Range(0, 4).Select(s => Desert.EdgeOf(t, r, s))));
            }
        }
        foreach (var e0 in Seams)
        {
            foreach (var e1 in Seams.Where(s => s[0] == e0[1]))
            {
                foreach (var e2 in Seams.Where(s => s[0] == e1[1]))
                {
                    foreach (var e3 in Seams.Where(s => s[0] == e2[1] && s[1] == e0[0]))
                    {
                        Assert.Contains($"{e0},{e1},{e2},{e3}", have);
                    }
                }
            }
        }
    }

    /// <summary>A solved grid matches every pair of neighbours and, at the border, the copies the
    /// map-edge continuation repeats beside it. A seed gives the same grid every time.</summary>
    [Fact]
    public void ASolveMatchesNeighboursAndTheRepeatedBorder()
    {
        const int n = 8;
        const int repeat = 2;
        var placed = TileSolver.Solve(Desert, n, 4, repeat);
        foreach (var (a, sa, b, sb) in TileSolver.Links(n, repeat))
        {
            Assert.Equal(SeamTiles.Reverse(Edge(placed[a], sa)), Edge(placed[b], sb));
        }
        Assert.Equal(placed, TileSolver.Solve(Desert, n, 4, repeat));
        Assert.NotEqual(placed, TileSolver.Solve(Desert, n, 5, repeat));
        Assert.True(placed.Select(p => p.Tile).Distinct().Count() > 3, "the solve used almost one tile");

        // The links cover the border: cell 0's -x edge meets the copy of cell 1 the repeat lays past it.
        Assert.Contains((1, 0, 0, 2), TileSolver.Links(n, repeat));
    }

    private static string Edge(TileSolver.Placement p, int side) => Desert.EdgeOf(p.Tile, p.Rotation, side);
}
