using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Scene;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Fills an n x n grid of cells with turned tiles from a <see cref="SeamTiles"/> so every two edges
/// that meet carry matching seams. Collapse and propagate: the cell with the fewest options left
/// takes a weighted pick, and its neighbours drop every option that no longer fits. The border's
/// outer <c>repeat</c> cells must also meet copies of themselves, since the map-edge continuation
/// repeats them (<see cref="MapEdgeExtender.FoldAxis"/>), and a dead end starts again.
/// A pinned multi-cell tile is one option per cell, joined by inner edges only its own cells match.
/// No multi-cell tile stands in the repeated border; one with weight is laid after the fill (<see cref="Overlay"/>).
/// Pins go down first, failing ones move (<see cref="Move"/>), and
/// <c>allow</c> bars tiles from cells: a world without sea bars every coast tile.
/// </summary>
public static class TileSolver
{
    private const int MaxAttempts = 50;

    // Attempts at the pins as asked before they move.
    private const int PinTries = 3;

    /// <summary>The tile placed at grid cell (<paramref name="col"/> along x, <paramref name="row"/>
    /// along z) is <c>Cells[(row * n) + col]</c>. Throws when no attempt solves. With
    /// <paramref name="allow"/>, cell (row * n) + col picks freely only the placements it allows; a pin stands regardless.</summary>
    public static Solution Solve(SeamTiles set, int n, int seed, int repeat, IReadOnlyList<Pin>? pins = null, Func<int, Placement, bool>? allow = null)
    {
        pins ??= Array.Empty<Pin>();
        repeat = Math.Clamp(repeat, 1, n);
        var options = new List<Placement>();
        for (int t = 0; t < set.Tiles.Count; t++)
        {
            for (int r = 0; r < 4; r++)
            {
                foreach (var (dx, dz) in set.CellsOf(t, r))
                {
                    options.Add(new Placement(t, r, dx, dz));
                }
            }
        }
        // Seam names as small ints, with each option's edges and their reverses worked out once.
        // Building reversed names in the inner loop was most of a solve over a few hundred tiles.
        var ids = new Dictionary<string, int>();
        var edge = new int[options.Count, 4];
        var back = new int[options.Count, 4];
        for (int o = 0; o < options.Count; o++)
        {
            var p = options[o];
            for (int side = 0; side < 4; side++)
            {
                if (set.EdgeOf(p.Tile, p.Rotation, side, p.Dx, p.Dz) is { } e)
                {
                    edge[o, side] = Id(e);
                    back[o, side] = Id(SeamTiles.Reverse(e));
                    continue;
                }
                // An inner edge, named so only the same turned tile's next cell matches it.
                var (sx, sz) = SeamTiles.Step(side);
                edge[o, side] = Id($"#{p.Tile}/{p.Rotation}/{p.Dx},{p.Dz}/{side}");
                back[o, side] = Id($"#{p.Tile}/{p.Rotation}/{p.Dx + sx},{p.Dz + sz}/{(side + 2) % 4}");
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

        var model = new Model(set, n, repeat, options, edge, back, ids.Count, allow);
        var links = Links(n, repeat);
        var layout = pins;
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var rng = new Random(unchecked((seed * 7919) + attempt));
            if (attempt >= PinTries && pins.Count > 0)
            {
                layout = Move(set, pins, n, repeat, attempt, rng);
            }
            if (TrySolve(model, layout, links, rng) is { } placed)
            {
                Overlay(model, placed, layout, rng);
                return new Solution(placed, layout);
            }
        }
        throw new InvalidOperationException($"tile solver: no fill of {n}x{n} after {MaxAttempts} attempts (seed {seed}, {pins.Count} pins)");
    }

    /// <summary><paramref name="solved"/> with up to <paramref name="count"/> of the multi-cell <paramref name="tile"/> laid over
    /// its fill, in a seeded order (PLAN-generated-biomes C15). Each covers cells off the border, pins and other multi-cell
    /// tiles that <paramref name="allow"/> lets it hold, with a ring of such cells round it. Each neighbour across an outer
    /// edge takes the one-cell tile that meets it there and keeps its other seams. So every link still matches and only
    /// the box and its ring change. A neighbour no tile fits leaves the box unlaid.</summary>
    public static Solution Lay(SeamTiles set, Solution solved, int n, int repeat, int tile, int count, int seed, Func<int, Placement, bool>? allow = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(solved);
        if (count <= 0 || tile < 0)
        {
            return solved;
        }
        var rng = new Random(unchecked((seed * 7919) + 101));
        var order = Enumerable.Range(0, n * n).ToArray();
        rng.Shuffle(order);
        // Drawn one at a time, since the turns and the ring's tiles share the stream.
        return LayAt(set, solved, n, repeat, order.Select(low => (tile, rng.Next(4), low)), count, rng, allow);
    }

    /// <summary><see cref="Lay"/> over <paramref name="sites"/>, each a tile, its turn and the box's low cell, tried in their order
    /// until <paramref name="count"/> lie. Returns <paramref name="solved"/> itself where none fits.</summary>
    internal static Solution LayAt(SeamTiles set, Solution solved, int n, int repeat, IEnumerable<(int Tile, int Rotation, int Low)> sites, int count, Random rng,
        Func<int, Placement, bool>? allow = null)
    {
        var placed = (Placement[])solved.Cells.Clone();
        var held = new bool[n * n];
        foreach (var pin in solved.Pins)
        {
            foreach (var (dx, dz) in set.CellsOf(pin.Tile, pin.Rotation))
            {
                held[((pin.Row + dz) * n) + pin.Col + dx] = true;
            }
        }

        // The one-cell tiles with weight by their four seams, as the fill picks them.
        var bySeams = new Dictionary<string, List<Placement>>();
        for (int t = 0; t < set.Tiles.Count; t++)
        {
            for (int r = 0; r < 4 && set.Tiles[t].Cells.Count == 1 && set.Tiles[t].Weight > 0f; r++)
            {
                string key = Seams(t, r, -1, null);
                (bySeams.TryGetValue(key, out var list) ? list : bySeams[key] = new List<Placement>()).Add(new Placement(t, r));
            }
        }

        string Seams(int t, int r, int side, string? seam) =>
            string.Join("|", Enumerable.Range(0, 4).Select(s => s == side ? seam : set.EdgeOf(t, r, s)));
        bool Free(int col, int row) => col >= repeat && row >= repeat && col < n - repeat && row < n - repeat
            && !held[(row * n) + col] && set.Tiles[placed[(row * n) + col].Tile].Cells.Count == 1;

        int laid = 0;
        foreach (var (tile, rotation, low) in sites)
        {
            var (width, depth) = set.SizeOf(tile, rotation);
            int col = low % n, row = low / n;
            var cells = set.CellsOf(tile, rotation).Select(c => (Col: col + c.Dx, Row: row + c.Dz, c.Dx, c.Dz)).ToList();
            bool fits = Enumerable.Range(col - 1, width + 2).All(c => Enumerable.Range(row - 1, depth + 2).All(r => Free(c, r)))
                && cells.All(c => allow?.Invoke((c.Row * n) + c.Col, new Placement(tile, rotation, c.Dx, c.Dz)) != false);
            var swaps = new List<(int Cell, List<Placement> Options)>();
            foreach (var c in fits ? cells : Enumerable.Empty<(int Col, int Row, int Dx, int Dz)>())
            {
                for (int side = 0; side < 4 && fits; side++)
                {
                    if (set.EdgeOf(tile, rotation, side, c.Dx, c.Dz) is not { } seam)
                    {
                        continue;
                    }
                    var (sx, sz) = SeamTiles.Step(side);
                    int cell = ((c.Row + sz) * n) + c.Col + sx;
                    var was = placed[cell];
                    var options = bySeams.GetValueOrDefault(Seams(was.Tile, was.Rotation, (side + 2) % 4, SeamTiles.Reverse(seam)))?
                        .Where(o => allow?.Invoke(cell, o) != false).ToList();
                    fits = options is { Count: > 0 };
                    swaps.Add((cell, options!));
                }
            }
            if (!fits)
            {
                continue;
            }

            foreach (var c in cells)
            {
                placed[(c.Row * n) + c.Col] = new Placement(tile, rotation, c.Dx, c.Dz);
            }
            foreach (var (cell, options) in swaps)
            {
                // The tile it has where it already meets the box, else one drawn by weight.
                if (!options.Contains(placed[cell]))
                {
                    float roll = (float)rng.NextDouble() * options.Sum(o => set.Tiles[o.Tile].Weight);
                    placed[cell] = options.FirstOrDefault(o => (roll -= set.Tiles[o.Tile].Weight) < 0f, options[^1]);
                }
            }
            if (++laid == count)
            {
                break;
            }
        }
        return laid == 0 ? solved : new Solution(placed, solved.Pins);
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

    /// <summary>The pins moved for a later attempt. Each steps from where it was asked, further as
    /// attempts fail, and stays where its footprint may stand.</summary>
    internal static Pin[] Move(SeamTiles set, IReadOnlyList<Pin> pins, int n, int repeat, int attempt, Random rng)
    {
        int reach = 1 + ((attempt - PinTries) / PinTries);
        return pins.Select(p =>
        {
            var (width, depth) = set.SizeOf(p.Tile, p.Rotation);
            int low = set.Tiles[p.Tile].Cells.Count > 1 ? repeat : 0;
            int col = Math.Clamp(p.Col + rng.Next(-reach, reach + 1), low, Math.Max(low, n - low - width));
            int row = Math.Clamp(p.Row + rng.Next(-reach, reach + 1), low, Math.Max(low, n - low - depth));
            return p with { Col = col, Row = row };
        }).ToArray();
    }

    /// <summary>Lays the multi-cell tiles with weight over a solved grid. Each covers one-cell tiles
    /// whose outer seams it repeats, so every link still matches and the fill's plateaus keep their extent.
    /// Picked during the fill, one in open ground forced its seams on its neighbours and grew a plateau
    /// round it. Each cell, in a seeded order, is a box's low corner. Its fitting turned tiles' weights
    /// stand against the one-cell tiles that fit its seams.</summary>
    private static void Overlay(Model m, Placement[] placed, IReadOnlyList<Pin> pins, Random rng)
    {
        if (m.Overlays.Length == 0)
        {
            return;
        }
        int n = m.N;
        var pinned = new bool[n * n];
        foreach (var pin in pins)
        {
            foreach (var (dx, dz) in m.Set.CellsOf(pin.Tile, pin.Rotation))
            {
                pinned[((pin.Row + dz) * n) + pin.Col + dx] = true;
            }
        }
        var order = Enumerable.Range(0, n * n).ToArray();
        rng.Shuffle(order);
        var fitting = new List<(int Tile, int Rotation)>();
        foreach (int c in order)
        {
            fitting.Clear();
            float total = 0f;
            foreach (var (tile, rotation) in m.Overlays)
            {
                if (Fits(tile, rotation, c))
                {
                    fitting.Add((tile, rotation));
                    total += m.Set.Tiles[tile].Weight;
                }
            }
            if (fitting.Count == 0)
            {
                continue;
            }
            // Against every one-cell tile the fill could have laid here, as a pick in the fill weighs them.
            int was = m.Index[placed[c]];
            float keep = m.Free.Where(o => Enumerable.Range(0, 4).All(s => m.Edge[o, s] == m.Edge[was, s])).Sum(o => m.Set.Tiles[m.Options[o].Tile].Weight);
            float roll = (float)rng.NextDouble() * (total + keep);
            foreach (var (tile, rotation) in fitting)
            {
                roll -= m.Set.Tiles[tile].Weight;
                if (roll < 0f)
                {
                    foreach (var (dx, dz) in m.Set.CellsOf(tile, rotation))
                    {
                        placed[c + (dz * n) + dx] = new Placement(tile, rotation, dx, dz);
                    }
                    break;
                }
            }
        }

        bool Fits(int tile, int rotation, int low)
        {
            var (width, depth) = m.Set.SizeOf(tile, rotation);
            if ((low % n) + width > n || (low / n) + depth > n)
            {
                return false;
            }
            foreach (var (dx, dz) in m.Set.CellsOf(tile, rotation))
            {
                int c = low + (dz * n) + dx;
                var option = new Placement(tile, rotation, dx, dz);
                if (pinned[c] || m.Border(c) || m.Big(placed[c].Tile) || m.Allow?.Invoke(c, option) == false)
                {
                    return false;
                }
                int o = m.Index[option], was = m.Index[placed[c]];
                for (int side = 0; side < 4; side++)
                {
                    if (m.Set.EdgeOf(tile, rotation, side, dx, dz) != null && m.Edge[o, side] != m.Edge[was, side])
                    {
                        return false;
                    }
                }
            }
            return true;
        }
    }

    private static Placement[]? TrySolve(Model m, IReadOnlyList<Pin> pins, List<(int A, int SideA, int B, int SideB)> links, Random rng)
    {
        var (set, n, options, edge, back) = (m.Set, m.N, m.Options, m.Edge, m.Back);
        var fits = new bool[m.SeamCount];
        var domain = new List<int>[n * n];
        for (int c = 0; c < domain.Length; c++)
        {
            domain[c] = new List<int>(m.Start[c]);
        }
        // Pins first. One that leaves the grid, overlaps another or stands a big tile in the border fails the layout.
        var pinned = new bool[n * n];
        foreach (var pin in pins)
        {
            foreach (var (dx, dz) in set.CellsOf(pin.Tile, pin.Rotation))
            {
                int col = pin.Col + dx, row = pin.Row + dz, c = (row * n) + col;
                if (col < 0 || row < 0 || col >= n || row >= n || pinned[c] || (m.Big(pin.Tile) && m.Border(c)))
                {
                    return null;
                }
                pinned[c] = true;
                domain[c].Clear();
                domain[c].Add(m.Index[new Placement(pin.Tile, pin.Rotation, dx, dz)]);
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
            if (domain[c].Count == 0)
            {
                return null;
            }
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

    /// <summary>A cell of a turned tile: the tile, its quarter turns toward +z, and the cell's place
    /// in the turned footprint's box.</summary>
    public readonly record struct Placement(int Tile, int Rotation, int Dx = 0, int Dz = 0);

    /// <summary>A tile a mission places before the solve: turned <see cref="Rotation"/> quarter
    /// turns, its turned box's low corner at grid cell (<see cref="Col"/>, <see cref="Row"/>).</summary>
    public readonly record struct Pin(int Tile, int Rotation, int Col, int Row);

    /// <summary>A solved grid, and the pins where the solve finally laid them.</summary>
    public sealed record Solution(Placement[] Cells, IReadOnlyList<Pin> Pins);

    // A solve's fixed inputs. The fill picks Free options (one-cell, weight above 0); Start holds
    // each cell's, less what allow bars. Overlays are the multi-cell tiles with weight, each turn.
    private sealed class Model
    {
        public Model(SeamTiles set, int n, int repeat, List<Placement> options, int[,] edge, int[,] back, int seamCount, Func<int, Placement, bool>? allow)
        {
            (Set, N, Repeat, Options, Edge, Back, SeamCount, Allow) = (set, n, repeat, options, edge, back, seamCount, allow);
            Free = Enumerable.Range(0, options.Count).Where(o => set.Tiles[options[o].Tile].Weight > 0f && !Big(options[o].Tile)).ToArray();
            Overlays = Enumerable.Range(0, set.Tiles.Count).Where(t => set.Tiles[t].Weight > 0f && Big(t))
                .SelectMany(t => Enumerable.Range(0, 4).Select(r => (t, r))).ToArray();
            Index = new Dictionary<Placement, int>();
            for (int o = 0; o < options.Count; o++)
            {
                Index[options[o]] = o;
            }
            Start = new int[n * n][];
            for (int c = 0; c < Start.Length; c++)
            {
                Start[c] = allow == null ? Free : Free.Where(o => allow(c, options[o])).ToArray();
            }
        }

        public SeamTiles Set { get; }

        public int N { get; }

        public int Repeat { get; }

        public List<Placement> Options { get; }

        public int[,] Edge { get; }

        public int[,] Back { get; }

        public int SeamCount { get; }

        public Func<int, Placement, bool>? Allow { get; }

        public int[] Free { get; }

        public (int Tile, int Rotation)[] Overlays { get; }

        public int[][] Start { get; }

        public Dictionary<Placement, int> Index { get; }

        public bool Big(int tile) => Set.Tiles[tile].Cells.Count > 1;

        public bool Border(int cell)
        {
            int col = cell % N, row = cell / N;
            return Math.Min(Math.Min(col, row), Math.Min(N - 1 - col, N - 1 - row)) < Repeat;
        }
    }
}

/// <summary>
/// A solved grid as a save keeps it (PLAN-generated-worlds decision 21). Each cell is "tile turn dx dz", row by row, and each pin "tile turn
/// col row". Tiles go by name, so a reshaped tile draws its new form and a removed one is noticed. Compared by value,
/// since a career compares a restored contract with the flown one.
/// </summary>
public sealed record SavedGrid(IReadOnlyList<string> Cells, IReadOnlyList<string> Pins)
{
    /// <summary><paramref name="solution"/> over <paramref name="tiles"/> as names.</summary>
    public static SavedGrid Of(SeamTiles tiles, TileSolver.Solution solution)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(solution);
        string Name(int tile) => tiles.Tiles[tile].Name;
        return new SavedGrid(
            solution.Cells.Select(p => FormattableString.Invariant($"{Name(p.Tile)} {p.Rotation} {p.Dx} {p.Dz}")).ToArray(),
            solution.Pins.Select(p => FormattableString.Invariant($"{Name(p.Tile)} {p.Rotation} {p.Col} {p.Row}")).ToArray());
    }

    /// <summary>The solution these names make over <paramref name="tiles"/> on an <paramref name="n"/> x <paramref name="n"/> grid.
    /// Null for a wrong count, or an entry naming a missing tile, a turn past 3 or a cell outside its turned box.</summary>
    public TileSolver.Solution? In(SeamTiles tiles, int n)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var index = new Dictionary<string, int>();
        for (int t = tiles.Tiles.Count - 1; t >= 0; t--)
        {
            index[tiles.Tiles[t].Name] = t;
        }

        // Parsed from the right, so a name holding a space still reads.
        (int Tile, int Turn, int A, int B)? Read(string entry)
        {
            var parts = entry.Split(' ');
            if (parts.Length < 4 || !index.TryGetValue(string.Join(' ', parts[..^3]), out int tile)
                || !int.TryParse(parts[^3], System.Globalization.CultureInfo.InvariantCulture, out int turn) || turn is < 0 or > 3
                || !int.TryParse(parts[^2], System.Globalization.CultureInfo.InvariantCulture, out int a)
                || !int.TryParse(parts[^1], System.Globalization.CultureInfo.InvariantCulture, out int b))
            {
                return null;
            }

            return (tile, turn, a, b);
        }

        if (Cells.Count != n * n)
        {
            return null;
        }

        var cells = new TileSolver.Placement[Cells.Count];
        for (int c = 0; c < cells.Length; c++)
        {
            if (Read(Cells[c]) is not { } p || !tiles.CellsOf(p.Tile, p.Turn).Contains((p.A, p.B)))
            {
                return null;
            }

            cells[c] = new TileSolver.Placement(p.Tile, p.Turn, p.A, p.B);
        }

        var pins = new List<TileSolver.Pin>();
        foreach (string entry in Pins)
        {
            if (Read(entry) is not { } p || p.A < 0 || p.B < 0 || p.A >= n || p.B >= n)
            {
                return null;
            }

            pins.Add(new TileSolver.Pin(p.Tile, p.Turn, p.A, p.B));
        }

        return new TileSolver.Solution(cells, pins);
    }

    /// <inheritdoc/>
    public bool Equals(SavedGrid? other) => other is not null && Cells.SequenceEqual(other.Cells) && Pins.SequenceEqual(other.Pins);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Cells.Count, Pins.Count, Cells.FirstOrDefault());
}
