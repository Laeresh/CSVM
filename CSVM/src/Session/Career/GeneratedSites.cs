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

    /// <summary>The generated desert's catalogue for <paramref name="seed"/>, over the same solve
    /// the world build lays. Throws when no desert tile set fits, which the caller reports.</summary>
    public static SiteCatalogue Desert(int seed) =>
        GeneratedWorld.Solve(SeamTiles.LoadDesert(), seed) is { } grid
            ? From(grid)
            : throw new InvalidOperationException("no desert tile set fits the generated world");

    /// <summary>The catalogue over <paramref name="grid"/>: lanes over its solved middle, inside the
    /// border strip the map edge repeats.</summary>
    public static SiteCatalogue From(GeneratedWorld.Grid grid, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        float inner = grid.HalfExtent - grid.BorderMetres;
        var area = new Rect2(GeneratedWorld.Centre.X - inner, GeneratedWorld.Centre.Y - inner, 2f * inner, 2f * inner);
        return Build(new GridProbe(grid), grid.RockAt, area, grid.Highest + LaneClearance, tunes);
    }

    /// <summary>The lanes over <paramref name="area"/> (x, z) at <paramref name="altitude"/>, and the
    /// lane points <paramref name="ground"/> finds flat enough for the largest strike target and
    /// <paramref name="rock"/> calls no rock.</summary>
    public static SiteCatalogue Build(IGroundProbe ground, Func<float, float, bool> rock, Rect2 area, float altitude, CareerTunes? tunes = null)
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

        float footprint = MissionGenerator.TargetPrefabs.Max(p => GroundPlacer.Footprint(p, tunes));
        return SiteCatalogue.Build(nets, Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>())
            .WithGround(c => !rock(c.X, c.Z) && GroundPlacer.Fits(c.X, c.Z, footprint, ground, tunes) != null);
    }

    // The solved grid as the placer reads ground: no water (the desert has no sea yet) and nothing
    // standing on it.
    private sealed class GridProbe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public GridProbe(GeneratedWorld.Grid grid)
        {
            _grid = grid;
        }

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), false);

        public bool Occupied(float x, float z, float radius) => false;
    }
}
