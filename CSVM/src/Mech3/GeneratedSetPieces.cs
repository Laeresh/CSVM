using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>What a designed block is: a dam with its lake, or a harbour.</summary>
public enum SetPieceKind
{
    Dam,
    Harbour,
}

/// <summary>One designed block a world holds: its tile, turned, and the world box it covers.</summary>
public sealed record SetPiece(SetPieceKind Kind, SeamTiles Tiles, int Tile, int Rotation, Rect2 Box)
{
    /// <summary>The world point <paramref name="x"/>, <paramref name="z"/> metres from the unturned block's low corner.</summary>
    public Vector2 At(float x, float z)
    {
        var (tx, tz) = Tiles.Turned(Tile, Rotation, x, z);
        return Box.Position + new Vector2(tx, tz);
    }

    /// <summary>A heading on the unturned block, degrees from +x toward +z, as the world has it.</summary>
    public float Heading(float unturned) => Mathf.PosMod(unturned + (90f * Rotation), 360f);
}

/// <summary>Lays a biome's designed blocks by rule (<see cref="BiomeProfile.SetPieceTune"/>), after the fill and the large pads.
/// Each kind draws on a stream of its own, so a world without one keeps its grid. The blocks are cells of the solved grid, so a
/// saved grid keeps them, and <see cref="Read"/> finds them there again. A world with no room for a block it drew lays none.</summary>
internal static class GeneratedSetPieces
{
    // How far the ridges reach the dam's block: over its lake, its wall and the valley's mouth they fade out.
    private const float DamBeside = 1100f, DamBehind = 1800f, DamBelow = 700f;

    // A dam's site: ground beside the block counts as a ridge from this mean relief, and the mouth is open below this one.
    private const float RidgeRelief = 80f, OpenRelief = 45f;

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
                found.Add(new SetPiece(kind, tiles, p.Tile, p.Rotation,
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
        if (Drawn(214, t.DamShare) && Index(t.DamTile) is { } dam)
        {
            Place(SetPieceKind.Dam, ridgesOf(solved) is { } ridges ? DamSites(tiles, ridges, dam, n, border) : new List<(int, int, int)>(), 223);
        }
        if (GeneratedWorld.LayoutOf(tiles.Profile, coast) != BiomeProfile.Landlocked && Drawn(227, t.HarbourShare))
        {
            var harbours = t.HarbourTiles.Select(Index).OfType<int>().ToList();
            Place(SetPieceKind.Harbour, HarbourSites(tiles, harbours, n, seed, coast), 229);
        }
        return solved;

        // Hashed: a seeded Random's first draw moves in even steps with its seed, so neighbouring seeds and the kinds would
        // hold their blocks together.
        bool Drawn(uint salt, double share) => share > 0.0 && ForestCover.U(ForestCover.Hash(0, 0, (uint)seed, salt)) < share;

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
                    var block = new SetPiece(SetPieceKind.Dam, tiles, tile, rotation,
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
