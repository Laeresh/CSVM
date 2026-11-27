using System;
using System.Collections.Generic;

namespace CSVM.Mech3;

/// <summary>
/// Fills an n x n grid of cells with turned tiles from a <see cref="SeamTiles"/> so every two edges
/// that meet carry matching seams. Collapse and propagate: the cell with the fewest options left
/// takes a weighted pick, and its neighbours drop every option that no longer fits. The border's
/// outer <c>repeat</c> cells must also meet copies of themselves, since the map-edge continuation
/// repeats them outward (<see cref="MapEdgeExtender.FoldAxis"/>). A dead end starts again.
/// </summary>
public static class TileSolver
{
    private const int MaxAttempts = 50;

    /// <summary>The tile placed at grid cell (<paramref name="col"/> along x, <paramref name="row"/>
    /// along z) is <c>result[(row * n) + col]</c>. Throws when no attempt solves.</summary>
    public static Placement[] Solve(SeamTiles set, int n, int seed, int repeat)
    {
        var options = new List<Placement>();
        for (int t = 0; t < set.Tiles.Count; t++)
        {
            for (int r = 0; r < 4; r++)
            {
                options.Add(new Placement(t, r));
            }
        }
        // Seam names as small ints, with each option's edges and their reverses worked out once.
        // Building reversed names in the inner loop was most of a solve over a few hundred tiles.
        var ids = new Dictionary<string, int>();
        var edge = new int[options.Count, 4];
        var back = new int[options.Count, 4];
        for (int o = 0; o < options.Count; o++)
        {
            for (int side = 0; side < 4; side++)
            {
                string e = set.EdgeOf(options[o].Tile, options[o].Rotation, side);
                edge[o, side] = Id(e);
                back[o, side] = Id(SeamTiles.Reverse(e));
            }
        }
        int Id(string name)
        {
            if (!ids.TryGetValue(name, out int id))
            {
                id = ids.Count;
                ids[name] = id;
            }
            return id;
        }

        var links = Links(n, Math.Clamp(repeat, 1, n));
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var rng = new Random(unchecked((seed * 7919) + attempt));
            if (TrySolve(set, n, options, (edge, back, ids.Count), links, rng) is { } placed)
            {
                return placed;
            }
        }
        throw new InvalidOperationException($"tile solver: no fill of {n}x{n} after {MaxAttempts} attempts (seed {seed})");
    }

    /// <summary>Every pair of edges that must match: (cell, side, other cell, other side). Grid
    /// neighbours, then each border cell against the copy the continuation lays beside it.</summary>
    internal static List<(int A, int SideA, int B, int SideB)> Links(int n, int repeat)
    {
        var links = new List<(int, int, int, int)>();
        for (int k = 0; k < n; k++)
        {
            for (int c = 0; c < n; c++)
            {
                if (c + 1 < n)
                {
                    links.Add(((k * n) + c, 0, (k * n) + c + 1, 2));
                }
                if (k + 1 < n)
                {
                    links.Add(((k * n) + c, 1, ((k + 1) * n) + c, 3));
                }
            }
            // Past the low edge sits a copy of cell repeat - 1, past the high edge one of n - repeat.
            links.Add(((k * n) + repeat - 1, 0, k * n, 2));
            links.Add(((k * n) + n - 1, 0, (k * n) + n - repeat, 2));
            links.Add((((repeat - 1) * n) + k, 1, k, 3));
            links.Add((((n - 1) * n) + k, 1, ((n - repeat) * n) + k, 3));
        }
        return links;
    }

    private static Placement[]? TrySolve(SeamTiles set, int n, List<Placement> options, (int[,] Edge, int[,] Back, int Count) seams,
        List<(int A, int SideA, int B, int SideB)> links, Random rng)
    {
        var (edge, back) = (seams.Edge, seams.Back);
        var fits = new bool[seams.Count];
        var domain = new List<int>[n * n];
        for (int c = 0; c < domain.Length; c++)
        {
            domain[c] = new List<int>(options.Count);
            for (int o = 0; o < options.Count; o++)
            {
                domain[c].Add(o);
            }
        }
        var byCell = new List<(int Side, int Other, int OtherSide)>[n * n];
        for (int c = 0; c < byCell.Length; c++)
        {
            byCell[c] = new List<(int, int, int)>();
        }
        foreach (var (a, sa, b, sb) in links)
        {
            byCell[a].Add((sa, b, sb));
            byCell[b].Add((sb, a, sa));
        }

        // A cell whose edge meets its own other edge (a one-cell repeat) keeps only options that fit.
        for (int c = 0; c < domain.Length; c++)
        {
            foreach (var (side, other, otherSide) in byCell[c])
            {
                if (other == c)
                {
                    domain[c].RemoveAll(o => edge[o, otherSide] != back[o, side]);
                }
            }
        }

        var queue = new Queue<int>();
        bool Propagate()
        {
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                foreach (var (side, other, otherSide) in byCell[c])
                {
                    if (other == c)
                    {
                        continue;
                    }
                    Array.Clear(fits);
                    foreach (int o in domain[c])
                    {
                        fits[back[o, side]] = true;
                    }
                    if (domain[other].RemoveAll(o => !fits[edge[o, otherSide]]) > 0)
                    {
                        if (domain[other].Count == 0)
                        {
                            return false;
                        }
                        queue.Enqueue(other);
                    }
                }
            }
            return true;
        }

        for (int c = 0; c < domain.Length; c++)
        {
            queue.Enqueue(c);
        }
        if (!Propagate())
        {
            return null;
        }

        while (true)
        {
            int pick = -1, fewest = int.MaxValue, ties = 0;
            for (int c = 0; c < domain.Length; c++)
            {
                int count = domain[c].Count;
                if (count == 0)
                {
                    return null;
                }
                if (count == 1 || count > fewest)
                {
                    continue;
                }
                // Reservoir pick among the tied cells, so the order cells are scanned in never shows.
                ties = count < fewest ? 1 : ties + 1;
                fewest = count;
                if (rng.Next(ties) == 0)
                {
                    pick = c;
                }
            }
            if (pick < 0)
            {
                break;
            }

            float total = 0f;
            foreach (int o in domain[pick])
            {
                total += set.Tiles[options[o].Tile].Weight;
            }
            float roll = (float)rng.NextDouble() * total;
            int chosen = domain[pick][^1];
            foreach (int o in domain[pick])
            {
                roll -= set.Tiles[options[o].Tile].Weight;
                if (roll < 0f)
                {
                    chosen = o;
                    break;
                }
            }
            domain[pick].Clear();
            domain[pick].Add(chosen);
            queue.Enqueue(pick);
            if (!Propagate())
            {
                return null;
            }
        }

        var placed = new Placement[n * n];
        for (int c = 0; c < placed.Length; c++)
        {
            placed[c] = options[domain[c][0]];
        }
        return placed;
    }

    /// <summary>A tile of the set and how many quarter turns toward +z it is placed with.</summary>
    public readonly record struct Placement(int Tile, int Rotation);
}
