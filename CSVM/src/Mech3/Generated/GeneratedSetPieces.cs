using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>What a set piece is: a dam with its lake, a harbour, a fort or the biome's own ruin.</summary>
public enum SetPieceKind
{
    Dam,
    Harbour,
    Fort,
    Ruin,
}

/// <summary>One set piece a world holds, with its quarter turns and the world box it covers. Its tile is null for one on the
/// world's own ground.</summary>
public sealed record SetPiece(SetPieceKind Kind, int? Tile, int Rotation, Rect2 Box)
{
    /// <summary>The unturned piece's size, metres.</summary>
    public Vector2 Size => (Rotation & 1) == 0 ? Box.Size : new Vector2(Box.Size.Y, Box.Size.X);

    /// <summary>The world point <paramref name="x"/>, <paramref name="z"/> metres from the unturned piece's low corner.</summary>
    public Vector2 At(float x, float z)
    {
        return Box.Position + (Rotation & 3) switch { 0 => new Vector2(x, z), 1 => new Vector2(Size.Y - z, x), 2 => Size - new Vector2(x, z), _ => new Vector2(z, Size.X - x) };
    }

    /// <summary>A heading on the unturned block, degrees from +x toward +z, as the world has it.</summary>
    public float Heading(float unturned) => Mathf.PosMod(unturned + (90f * Rotation), 360f);
}

/// <summary>Lays a biome's designed blocks by rule (<see cref="BiomeProfile.SetPieceTune"/>), after the fill and the large pads.
/// Each kind draws on a stream of its own, so a world without one keeps its grid. The blocks are cells of the solved grid, so a
/// saved grid keeps them, and <see cref="Read"/> finds them there again. A fort is no tile: <see cref="Stand"/> finds it open
/// ground once the land is shaped. A world with no room for a piece it drew lays none.</summary>
internal static class GeneratedSetPieces
{
    // How far the ridges reach the dam's block: over its lake, its wall and the valley's mouth they fade out.
    private const float DamBeside = 1100f, DamBehind = 1800f, DamBelow = 700f;

    // A dam's site: ground beside the block counts as a ridge from this mean relief, and the mouth is open below this one.
    private const float RidgeRelief = 80f, OpenRelief = 45f;

    // TUNE. How far the ground a piece is levelled on may stand off its mean, and how far off it reads the slope it fronts.
    private const float MostCut = 6f, SlopeNear = 160f, SlopeFar = 320f;

    /// <summary>The kind of block <paramref name="tile"/> is, or null for any other tile.</summary>
    internal static SetPieceKind? KindOf(BiomeProfile.SetPieceTune t, string tile) =>
        tile == t.DamTile ? SetPieceKind.Dam : t.HarbourTiles.Contains(tile) ? SetPieceKind.Harbour : null;

    /// <summary>The blocks among <paramref name="cells"/> of a grid whose low corner is <paramref name="low"/>, each once.</summary>
    internal static List<SetPiece> Read(SeamTiles tiles, IReadOnlyList<TileSolver.Placement> cells, int n, Vector2 low)
    {
        var kinds = tiles.Tiles.Select(t => KindOf(tiles.Profile!.SetPieces, t.Name)).ToArray();
        var found = new List<SetPiece>();
        for (int c = 0; c < cells.Count; c++)
        {
            var p = cells[c];
            if (kinds[p.Tile] is { } kind && p.Dx == 0 && p.Dz == 0)
            {
                var (w, d) = tiles.SizeOf(p.Tile, p.Rotation);
                found.Add(new SetPiece(kind, p.Tile, p.Rotation,
                    new Rect2(low + (new Vector2(c % n, c / n) * tiles.CellMetres), new Vector2(w, d) * tiles.CellMetres)));
            }
        }
        return found;
    }

    /// <summary><paramref name="solved"/> with the blocks <paramref name="seed"/> draws laid over it. <paramref name="ridgesOf"/>
    /// gives the ridges of the world as solved so far, which the dam's site is read from.</summary>
    internal static TileSolver.Solution Lay(SeamTiles tiles, TileSolver.Solution solved, int n, int border, int seed, bool coast,
        Func<int, TileSolver.Placement, bool> allow, Func<TileSolver.Solution, ParallelRidges?> ridgesOf)
    {
        var t = tiles.Profile!.SetPieces;
        if (Drawn(seed, 214, t.DamShare) && Index(t.DamTile) is { } dam)
        {
            Place(SetPieceKind.Dam, ridgesOf(solved) is { } ridges ? DamSites(tiles, ridges, dam, n, border) : new List<(int, int, int)>(), 223);
        }
        if (GeneratedWorld.LayoutOf(tiles.Profile, coast) != BiomeProfile.Landlocked && Drawn(seed, 227, t.HarbourShare))
        {
            var harbours = t.HarbourTiles.Select(Index).OfType<int>().ToList();
            Place(SetPieceKind.Harbour, HarbourSites(tiles, harbours, n, seed, coast), 229);
        }
        return solved;

        int? Index(string name)
        {
            int at = tiles.Tiles.Select(x => x.Name).ToList().IndexOf(name);
            if (at < 0)
            {
                Log.Error("world", $"generated world: the tile set has no set piece {name}, laying none");
            }
            return at < 0 ? null : at;
        }

        void Place(SetPieceKind kind, IEnumerable<(int Tile, int Rotation, int Low)> sites, int stream)
        {
            var laid = TileSolver.LayAt(tiles, solved, n, border, sites, 1, new Random(unchecked((seed * 7919) + stream)), allow);
            if (ReferenceEquals(laid, solved))
            {
                Log.Info("world", $"generated world: seed {seed} has no room for its {kind}");
            }
            solved = laid;
        }
    }

    /// <summary>A <paramref name="kind"/> of <paramref name="size"/> metres on open ground, which it levels, its front down the
    /// slope. On a survey grid it stands in the middle of a field's cell, so its ground touches no track. Null where the seed,
    /// salted by <paramref name="salt"/>, draws none or no ground is level enough. Where the world has a harbour the piece stands
    /// where <paramref name="port"/>'s road reaches its front, or anywhere if no such ground is level enough.</summary>
    internal static SetPiece? Stand(GeneratedWorld.Grid g, SetPieceKind kind, Vector2 size, double share, uint salt, Lazy<GeneratedPortRoad?> port)
    {
        if (!Drawn(g.Seed, salt, share))
        {
            return null;
        }
        var ways = new[] { Vector2.Down, Vector2.Left, Vector2.Up, Vector2.Right };
        // The port's road comes to few places on an island, so each mesh quad there is tried.
        float clear = 0.5f * size.Length();
        foreach (var (site, joined) in g.SeededSites(clear, (int)salt, 2).Where(_ => port.Value != null).Select(s => (s, true)).Concat(g.SeededSites(clear, (int)salt).Select(s => (s, false))))
        {
            // Down the slope, or else the way nearest it that the road comes in by.
            foreach (int turn in Enumerable.Range(0, 4).OrderBy(k => Height(site + (ways[k] * SlopeNear)) + Height(site + (ways[k] * SlopeFar))).Take(joined ? 4 : 1))
            {
                var turned = (turn & 1) == 0 ? size : new Vector2(size.Y, size.X);
                var box = new Rect2(Low(site.X, turned.X, g.Centre.X, g.SurveyX), Low(site.Y, turned.Y, g.Centre.Y, g.SurveyZ), turned);
                var piece = new SetPiece(kind, null, turn, box);
                if ((!joined || port.Value!.Reaches(piece)) && GeneratedCamps.LevelBox(g, box, MostCut))
                {
                    return piece;
                }
            }
        }
        Log.Info("world", $"generated world: seed {g.Seed} has no ground for its {kind}");
        return null;

        float Height(Vector2 p) => g.HeightAt(p.X, p.Y);

        // The low side, on a mesh quad's, of a box `wide` metres across round a point or round the middle of its survey cell.
        float Low(float p, float wide, float middle, IReadOnlyList<(int Edge, int Level)> lines)
        {
            float low = middle - g.HalfExtent, q = (p - low) / GeneratedWorld.MeshMetres;
            q = lines.Count == 0 ? q : 0.5f * (lines.Last(l => l.Edge <= q).Edge + lines.First(l => l.Edge > q).Edge);
            return low + (MathF.Round(q - (0.5f * wide / GeneratedWorld.MeshMetres)) * GeneratedWorld.MeshMetres);
        }
    }

    /// <summary>The world box round a dam's lake, wall and valley mouth, where the ridges fade out.</summary>
    internal static Rect2 DamCore(SetPiece dam, BiomeProfile.SetPieceTune t)
    {
        var (a, b) = (dam.At(t.DamLineX - DamBeside, t.DamLineZ - DamBehind), dam.At(t.DamLineX + DamBeside, t.DamLineZ + DamBelow));
        return new Rect2(a.Min(b), (b - a).Abs());
    }

    /// <summary>Metres from a world point to the dam's wall or the works below it.</summary>
    internal static float DamDistance(SetPiece dam, BiomeProfile.SetPieceTune t, Vector2 p)
    {
        float half = 0.4f * t.DamLength;
        return Math.Min(To(dam.At(t.DamLineX - half, t.DamLineZ), dam.At(t.DamLineX + half, t.DamLineZ)),
            To(dam.At(t.DamLineX, t.DamLineZ), dam.At(t.DamLineX, t.DamLineZ + 220f)));

        // By hand, since Geometry2D needs the engine.
        float To(Vector2 a, Vector2 b) => p.DistanceTo(a + ((b - a) * Math.Clamp((p - a).Dot(b - a) / a.DistanceSquaredTo(b), 0f, 1f)));
    }

    // Hashed: a seeded Random's first draw moves in even steps with its seed, so neighbouring seeds and the kinds would
    // hold their pieces together.
    private static bool Drawn(int seed, uint salt, double share) => share > 0.0 && ForestCover.U(ForestCover.Hash(0, 0, (uint)seed, salt)) < share;

    // Every site with a ridge on two sides of the block and an open valley mouth, the most enclosed first.
    private static List<(int Tile, int Rotation, int Low)> DamSites(SeamTiles tiles, ParallelRidges ridges, int tile, int n, int border)
    {
        var sites = new List<(float Score, (int, int, int) Site)>();
        var centre = GeneratedWorld.CentreOf(tiles.Profile!);
        var origin = new Vector2(centre.X, centre.Y) - (new Vector2(n, n) * 0.5f * tiles.CellMetres);
        var (line, side) = (tiles.Profile!.SetPieces.DamLineX, tiles.Tiles[tile].Width * tiles.CellMetres);
        for (int rotation = 0; rotation < 4; rotation++)
        {
            var (w, d) = tiles.SizeOf(tile, rotation);
            for (int row = border + 1; row + d < n - border; row++)
            {
                for (int col = border + 1; col + w < n - border; col++)
                {
                    var block = new SetPiece(SetPieceKind.Dam, tile, rotation,
                        new Rect2(origin + (new Vector2(col, row) * tiles.CellMetres), new Vector2(w, d) * tiles.CellMetres));
                    var round = new[]
                    {
                        Mean(block, -500f, 300f, 200f, side - 900f), Mean(block, side - 200f, 300f, side + 500f, side - 900f), Mean(block, 500f, -500f, side - 500f, 200f),
                    };
                    float mouth = Mean(block, line - 500f, side - 300f, line + 500f, side + 900f);
                    if (mouth < OpenRelief && round.Count(r => r >= RidgeRelief) >= 2)
                    {
                        sites.Add((round.Sum() - (2f * mouth), (tile, rotation, (row * n) + col)));
                    }
                }
            }
        }
        return sites.OrderByDescending(s => s.Score).Select(s => s.Site).ToList();

        float Mean(SetPiece block, float x0, float z0, float x1, float z1)
        {
            float sum = 0f;
            for (int k = 0; k < 25; k++)
            {
                var p = block.At(Mathf.Lerp(x0, x1, k % 5 / 4f), Mathf.Lerp(z0, z1, k / 5 / 4f));
                sum += Math.Min(ridges.At(p.X, p.Y).Relief, 250f);
            }
            return sum / 25f;
        }
    }

    // Every tile, turn and place in a seeded order. The solver's own check keeps the shore each side of it.
    // An archipelago keeps its strike block, which an airfield pins on some sorties and not on others.
    private static List<(int Tile, int Rotation, int Low)> HarbourSites(SeamTiles tiles, List<int> harbours, int n, int seed, bool coast)
    {
        var strike = GeneratedWorld.LayoutOf(tiles.Profile!, coast) == BiomeProfile.Archipelago ? GeneratedWorld.StrikeBlock(seed, tiles.Profile!) : default;
        var kept = new Rect2I(strike.Col, strike.Row, strike.Cols, strike.Rows);
        var sites = (from tile in harbours
                     from rotation in Enumerable.Range(0, 4)
                     from low in Enumerable.Range(0, n * n)
                     let size = tiles.SizeOf(tile, rotation)
                     where !kept.Intersects(new Rect2I(low % n, low / n, size.Width, size.Depth))
                     select (tile, rotation, low)).ToArray();
        new Random(unchecked((seed * 7919) + 233)).Shuffle(sites);
        return sites.ToList();
    }
}
