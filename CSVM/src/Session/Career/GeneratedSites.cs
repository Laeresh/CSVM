using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A <see cref="SiteCatalogue"/> filled from a generated world's solved ground, the generated
/// counterpart of <see cref="CareerDirector.HarvestSites"/>. Its patrol routes are flight lanes, a
/// ring of <see cref="LanePoints"/> points over each <see cref="LaneBlockMetres"/> block of the
/// solved middle. Every lane flies one height over the world's highest ground. Its ground candidates are the
/// lane points that stand on flat, non-rock ground by the placer's own <see cref="GroundPlacer.Fits"/>.
/// It has no mission starts and no zeppelins, so no sortie is near a mooring.
/// </summary>
public static class GeneratedSites
{
    /// <summary>The side of the square block one lane circles, metres: two tile cells.</summary>
    public const float LaneBlockMetres = 2048f;

    /// <summary>A lane ring's radius about its block's middle, metres.</summary>
    public const float LaneRadius = 800f;

    /// <summary>The points on one lane ring.</summary>
    public const int LanePoints = 8;

    /// <summary>Metres the lanes fly over the world's highest ground, so no start meets a mesa.</summary>
    public const float LaneClearance = 150f;

    /// <summary>The tile a strike pins: the flat base <c>desert_tiles.py</c> writes.</summary>
    public const string BaseTile = "base-flat";

    /// <summary>How far from a pinned base's middle its strike candidates stand, metres: inside the
    /// flat pad <c>desert_tiles.py</c> writes, about 650 m in radius.</summary>
    public const float BaseRadius = 600f;

    /// <summary>The generated desert's catalogue for <paramref name="seed"/>, over the same solve
    /// the world build lays, with <paramref name="contract"/>'s <see cref="PinsFor"/> and a sea along
    /// -z when <paramref name="coast"/>. Throws when no desert tile set fits, which the caller reports.</summary>
    public static SiteCatalogue Desert(int seed, Contract? contract = null, bool coast = false)
    {
        var tiles = SeamTiles.LoadDesert();
        return GeneratedWorld.Solve(tiles, seed, PinsFor(contract, tiles, coast), coast) is { } grid
            ? From(grid)
            : throw new InvalidOperationException("no desert tile set fits the generated world");
    }

    /// <summary>The tiles a generated world pins for <paramref name="contract"/>: a strike's flat
    /// base, turned and placed inside the repeated border by draws from the contract's seed. With
    /// <paramref name="coast"/> it stands landward of the coast cells. None for another job or a set without the base.
    /// The world build and the catalogue both solve with these.</summary>
    public static IReadOnlyList<TileSolver.Pin> PinsFor(Contract? contract, SeamTiles? tiles, bool coast = false)
    {
        int tile = tiles?.Tiles.Select(t => t.Name).ToList().IndexOf(BaseTile) ?? -1;
        if (contract?.Job != JobType.Strike || tile < 0)
        {
            return Array.Empty<TileSolver.Pin>();
        }
        var dice = CareerDice.For(contract.Seed, "generated base");
        int rotation = dice.Range(0, 0, 3);
        var (width, depth) = tiles!.SizeOf(tile, rotation);
        int border = GeneratedWorld.BorderCells, n = GeneratedWorld.ChunksPerSide;
        int low = coast ? border + GeneratedWorld.CoastCells : border;
        return new[] { new TileSolver.Pin(tile, rotation, dice.Range(1, border, n - border - width), dice.Range(2, low, n - border - depth)) };
    }

    /// <summary>The catalogue over <paramref name="grid"/>: lanes over its solved middle, inside the
    /// border strip the map edge repeats. A grid with a pinned base offers ground only on the base.</summary>
    public static SiteCatalogue From(GeneratedWorld.Grid grid, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        float inner = grid.HalfExtent - grid.BorderMetres;
        var area = new Rect2(GeneratedWorld.Centre.X - inner, GeneratedWorld.Centre.Y - inner, 2f * inner, 2f * inner);
        return Build(new GridProbe(grid), grid.RockAt, area, grid.Highest + LaneClearance, tunes, grid.Pinned);
    }

    /// <summary>The lanes over <paramref name="area"/> (x, z) at <paramref name="altitude"/>, and the
    /// lane points <paramref name="ground"/> finds flat enough for the largest strike target and
    /// <paramref name="rock"/> calls no rock. With <paramref name="bases"/>, the ground candidates
    /// are instead points within <see cref="BaseRadius"/> of a base's middle.</summary>
    public static SiteCatalogue Build(IGroundProbe ground, Func<float, float, bool> rock, Rect2 area, float altitude, CareerTunes? tunes = null,
        IReadOnlyList<Rect2>? bases = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(rock);
        tunes ??= CareerTunes.Default;
        var nets = new List<AiNet>();
        int across = (int)(area.Size.X / LaneBlockMetres), down = (int)(area.Size.Y / LaneBlockMetres);
        var edges = Enumerable.Range(0, LanePoints).Select(i => (i, (i + 1) % LanePoints)).ToList();
        for (int bz = 0; bz < down; bz++)
        {
            for (int bx = 0; bx < across; bx++)
            {
                float cx = area.Position.X + ((bx + 0.5f) * LaneBlockMetres), cz = area.Position.Y + ((bz + 0.5f) * LaneBlockMetres);
                var nodes = Enumerable.Range(0, LanePoints).Select(i =>
                {
                    double a = Math.Tau * i / LanePoints;
                    return new AiNetNode(new Vector3(cx + (LaneRadius * (float)Math.Sin(a)), altitude, cz + (LaneRadius * (float)Math.Cos(a))), Array.Empty<float>());
                }).ToList();
                nets.Add(new AiNet { Id = nets.Count, Name = $"gen_lane_{bx}_{bz}", Nodes = nodes, Edges = edges });
            }
        }

        // A base's candidates ride a net of their own, one point per catalogue spacing cell, so none collapses.
        bases ??= Array.Empty<Rect2>();
        const float spacing = SiteCatalogue.CandidateSpacing;
        foreach (var site in bases)
        {
            var middle = site.GetCenter();
            var points = new List<AiNetNode>();
            for (float z = (MathF.Floor((middle.Y - BaseRadius) / spacing) + 0.5f) * spacing; z <= middle.Y + BaseRadius; z += spacing)
            {
                for (float x = (MathF.Floor((middle.X - BaseRadius) / spacing) + 0.5f) * spacing; x <= middle.X + BaseRadius; x += spacing)
                {
                    if (new Vector2(x, z).DistanceTo(middle) <= BaseRadius)
                    {
                        points.Add(new AiNetNode(new Vector3(x, altitude, z), Array.Empty<float>()));
                    }
                }
            }
            nets.Add(new AiNet { Id = nets.Count, Name = $"gen_base_{nets.Count - (across * down)}", Nodes = points, Edges = new List<(int, int)>() });
        }

        float footprint = MissionGenerator.TargetPrefabs.Max(p => GroundPlacer.Footprint(p, tunes));
        bool OnBase(GroundCandidate c) => bases.Count == 0 || bases.Any(b => new Vector2(c.X, c.Z).DistanceTo(b.GetCenter()) <= BaseRadius);
        return SiteCatalogue.Build(nets, Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>())
            .WithGround(c => OnBase(c) && !rock(c.X, c.Z) && GroundPlacer.Fits(c.X, c.Z, footprint, ground, tunes) != null);
    }

    // The solved grid as the placer reads ground: its sea quads are water, and a footprint meeting the
    // ground a tile object covers is occupied.
    private sealed class GridProbe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public GridProbe(GeneratedWorld.Grid grid)
        {
            _grid = grid;
        }

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) =>
            _grid.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
