using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The flat base pads a generated world lays and the sorties that ask for them (PLAN-generated-biomes C15). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedPadsTests
{
    private static readonly ZeppelinSite[] Borrowed =
    {
        new(new Vector3(1e5f, 0f, 1e5f), 0f, "M2Pandora", SiteCatalogue.PandoraNode, "M02"),
        new(new Vector3(-1e5f, 0f, -1e5f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
    };

    /// <summary>The desert's tiles with its pad counts all 0: the world it laid before pads.</summary>
    private static readonly SeamTiles Padless = SeamTiles.Parse(
        File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "desert.json")),
        TileSolverTests.DesertProfile with
        {
            Pads = TileSolverTests.DesertProfile.Pads with { SmallMin = 0, SmallMax = 0, MediumMin = 0, MediumMax = 0, LargeMin = 0, LargeMax = 0 },
        });

    /// <summary>A desert world with pads differs from the one its zero counts lay only round its pads. A large pad moves its box,
    /// its ring of cells and the hills' look past them. A field pad moves the ground within its fade. Elsewhere only the box
    /// sums' rounding moves it, under a millimetre. Links all match.</summary>
    [Fact]
    public void APadMovesOnlyItsOwnGround() => PadsMoveOwnGround(4);

    /// <summary><see cref="APadMovesOnlyItsOwnGround"/> on worlds 1 to 4. Release tier. World 4 alone lays a large pad and
    /// moves cells, inland and coastal. Inland it sets the worst rounding of the eight worlds.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void APadMovesOnlyItsOwnGroundOverManySeeds() => PadsMoveOwnGround(1, 2, 3, 4);

    /// <summary>Over island and desert worlds 1 to 10, every pad is level within 2 m on the 64 m mesh. It holds a strike
    /// building by the placer's rule, stands on dry ground and keeps its spacing. Counts stay in the profile's ranges.
    /// A large pad is the flat base, its four cells all land.</summary>
    [Fact]
    public void EveryPadIsLevelDryAndSpaced() => PadsHold(1, 4);

    /// <summary><see cref="EveryPadIsLevelDryAndSpaced"/> on worlds 1 to 10. Release tier: the default tier's worlds 1 and 4
    /// lay all three sizes on both biomes, world 1 without a large pad.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void EveryPadIsLevelDryAndSpacedOverManySeeds() => PadsHold(Enumerable.Range(1, 10).ToArray());

    /// <summary>A strike asks one or two pads of different sizes, a ground defence one small or medium, every other job none.
    /// Over island and desert worlds, a strike asking two sizes stands its buildings on pads, on two where both lie in its reach.
    /// The placer drops none. A patrol draws as it did without pads.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AStrikeAsksForPadsAndBuildsOnThem()
    {
        var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, 1);
        var asks = Enumerable.Range(1, 200).Select(s => MissionGenerator.PadsFor(strike with { Seed = (ulong)s })).ToList();
        Assert.All(asks, a => Assert.InRange(a.Count, 1, 2));
        Assert.All(asks, a => Assert.Equal(a.Count, a.Distinct().Count()));
        Assert.Contains(asks, a => a.Count == 2);
        Assert.Empty(MissionGenerator.PadsFor(strike with { Job = JobType.Patrol }));
        Assert.All(Enumerable.Range(1, 50), s => Assert.NotEqual(GeneratedWorld.PadSize.Large,
            MissionGenerator.PadsFor(strike with { Job = JobType.GroundDefence, Seed = (ulong)s }).Single()));

        var two = strike with { Seed = (ulong)(asks.FindIndex(a => a.Count == 2) + 1) };
        foreach (var tiles in new[] { TileSolverTests.Desert, TileSolverTests.Islands })
        {
            int both = 0;
            for (int world = 1; world <= 4; world++)
            {
                var grid = GeneratedWorld.Solve(tiles, world, GeneratedSites.PinsFor(two, tiles, false, world))!;
                var sites = GeneratedSites.From(grid, hulls: Borrowed);
                var spec = CareerSorties.Generate(tiles.Profile!.Chapter, two, sites, 1)!;
                var on = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
                    .Select(t => sites.Pads.Single(p => new Vector2(t.X - p.Position.X, t.Z - p.Position.Z).Length() <= p.Radius)).Distinct().ToList();
                both += on.Count == 2 ? 1 : 0;
                var placed = GroundPlacer.Place(spec, new Probe(grid));
                Assert.True(placed.Dropped.Count == 0, $"{tiles.Profile.Biome} {world}: {placed.Dropped.Count} targets dropped");

                var patrol = two with { Job = JobType.Patrol };
                Assert.Equal(CareerSorties.Generate(tiles.Profile.Chapter, patrol, sites.WithPads(Array.Empty<PadSite>()), 1)!.Enemies,
                    CareerSorties.Generate(tiles.Profile.Chapter, patrol, sites, 1)!.Enemies);
            }
            Assert.True(both >= 1, $"{tiles.Profile!.Biome}: a strike stood on two pads on {both} of 4 worlds");
        }
    }

    /// <summary>An island world's dormant cones are offered as small pads at their level tops, a caldera's floor among them though
    /// it is crater rock. A strike sent there stands its buildings on the floor, within the pad's radius, none dropped.</summary>
    [Fact]
    public void ACalderaFloorHoldsABase() => CalderasHold(1, 2);

    /// <summary><see cref="ACalderaFloorHoldsABase"/> on island worlds 1 to 8. Release tier: the default tier's world 1 has a
    /// plain cone and world 2 a caldera beside two cones.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void ACalderaFloorHoldsABaseOverManySeeds() => CalderasHold(Enumerable.Range(1, 8).ToArray());

    private static void PadsMoveOwnGround(params int[] seeds)
    {
        int large = 0, field = 0;
        float worst = 0f;
        foreach (bool coast in new[] { false, true })
        {
            foreach (int seed in seeds)
            {
                var with = GeneratedWorld.Solve(TileSolverTests.Desert, seed, null, coast)!;
                var without = GeneratedWorld.Solve(Padless, seed, null, coast)!;
                Assert.Empty(without.Pads);
                var boxes = with.Pads.Where(p => p.Size == GeneratedWorld.PadSize.Large)
                    .Select(p => new Rect2(p.Position.X - GeneratedWorld.ChunkMetres, p.Position.Z - GeneratedWorld.ChunkMetres, 2f * GeneratedWorld.ChunkMetres, 2f * GeneratedWorld.ChunkMetres))
                    .ToList();
                var fields = with.Pads.Where(p => p.Size != GeneratedWorld.PadSize.Large).ToList();
                (large, field) = (large + boxes.Count, field + fields.Count);
                float fade = with.Profile.Pads.FadeMetres, reach = GeneratedWorld.ChunkMetres + with.Profile.Hills.ClearMetres;
                // The border strip mirrors the ground inside it, so a pad near it also moves its folded twin.
                float Fold(float v, float centre) => centre + GeneratedWorld.FoldBorder(v - centre, with.HalfExtent, with.BorderMetres);
                // A rail routes round the pads, so its earthwork may move with them.
                bool Railed(float x, float z) => with.Lines?.Rail?.Nearest(x, z, 200f) != null || without.Lines?.Rail?.Nearest(x, z, 200f) != null;
                bool Near(float x, float z) => Close(x, z) || Close(Fold(x, with.Centre.X), Fold(z, with.Centre.Y)) || Railed(x, z);
                bool Close(float x, float z) =>
                    boxes.Any(b => new Vector2(Math.Clamp(x, b.Position.X, b.End.X), Math.Clamp(z, b.Position.Y, b.End.Y)).DistanceTo(new Vector2(x, z)) <= reach)
                    || fields.Any(p => new Vector2(p.Position.X - x, p.Position.Z - z).Length() <= (1.3f * p.Radius) + fade + with.Spacing);
                TileSolverTests.AssertLinksMatch(with.Placements.ToArray(), GeneratedWorld.ChunksPerSide, GeneratedWorld.BorderCells(with.Profile), TileSolverTests.Desert);
                for (int cell = 0; cell < with.Placements.Count; cell++)
                {
                    float x = with.Centre.X - with.HalfExtent + ((cell % GeneratedWorld.ChunksPerSide) + 0.5f) * GeneratedWorld.ChunkMetres;
                    float z = with.Centre.Y - with.HalfExtent + ((cell / GeneratedWorld.ChunksPerSide) + 0.5f) * GeneratedWorld.ChunkMetres;
                    Assert.True(with.Placements[cell] == without.Placements[cell] || Near(x, z), $"seed {seed}: cell {cell} moved off every pad");
                }
                for (int j = 0; j < with.Samples; j++)
                {
                    for (int i = 0; i < with.Samples; i++)
                    {
                        float x = with.Centre.X - with.HalfExtent + (i * with.Spacing), z = with.Centre.Y - with.HalfExtent + (j * with.Spacing);
                        float moved = MathF.Abs(with.At(i, j) - without.At(i, j));
                        worst = Near(x, z) ? worst : Math.Max(worst, moved);
                    }
                }
            }
        }
        Assert.True(large > 0 && field > 0, $"{large} large and {field} field pads over worlds {string.Join(", ", seeds)}, inland and coastal");
        Assert.True(worst < 1e-3f, $"the ground off every pad moved {worst} m");
    }

    private static void PadsHold(params int[] seeds)
    {
        foreach (var tiles in new[] { TileSolverTests.Desert, TileSolverTests.Islands })
        {
            var t = tiles.Profile!.Pads;
            var sizes = new HashSet<GeneratedWorld.PadSize>();
            foreach (int seed in seeds)
            {
                var g = GeneratedWorld.Solve(tiles, seed)!;
                var probe = new Probe(g);
                Assert.InRange(g.Pads.Count(p => p.Size == GeneratedWorld.PadSize.Small), 0, t.SmallMax);
                Assert.InRange(g.Pads.Count(p => p.Size == GeneratedWorld.PadSize.Medium), 0, t.MediumMax);
                Assert.InRange(g.Pads.Count(p => p.Size == GeneratedWorld.PadSize.Large), 0, t.LargeMax);
                foreach (var p in g.Pads)
                {
                    sizes.Add(p.Size);
                    string at = $"{tiles.Profile.Biome} {seed}: {p.Size} pad at ({p.Position.X:0},{p.Position.Z:0})";
                    var heights = Enumerable.Range(0, 49).Select(k => p.Radius * MathF.Sqrt((k % 7) / 6f) * new Vector2(MathF.Cos(k * 0.9f), MathF.Sin(k * 0.9f)))
                        .Select(d => g.HeightAt(p.Position.X + d.X, p.Position.Z + d.Y)).ToList();
                    Assert.True(heights.Max() - heights.Min() < 2f, $"{at}: {heights.Max() - heights.Min():0.0} m across");
                    Assert.True(p.Position.Y > tiles.Profile.BeachTop && !g.WaterAt(p.Position.X, p.Position.Z), $"{at} on the beach or the sea");
                    Assert.NotNull(GroundPlacer.Fits(p.Position.X, p.Position.Z, GroundPlacer.Footprint("supply_dump", CareerTunes.Default), probe, CareerTunes.Default) ?? (p.Size == GeneratedWorld.PadSize.Large ? Vector3.Zero : null));
                    Assert.All(g.Pads.Where(o => o != p), o => Assert.True(new Vector2(o.Position.X - p.Position.X, o.Position.Z - p.Position.Z).Length() >= t.Spacing, at));
                    if (p.Size == GeneratedWorld.PadSize.Large)
                    {
                        var (col, row) = ((int)((p.Position.X - g.Centre.X + g.HalfExtent) / GeneratedWorld.ChunkMetres) - 1, (int)((p.Position.Z - g.Centre.Y + g.HalfExtent) / GeneratedWorld.ChunkMetres) - 1);
                        Assert.Equal(GeneratedWorld.PadTile, tiles.Tiles[g.Placements[(row * GeneratedWorld.ChunksPerSide) + col].Tile].Name);
                    }
                }
            }
            Assert.Equal(3, sizes.Count);
        }
    }

    private static void CalderasHold(params int[] worlds)
    {
        var tiles = TileSolverTests.Islands;
        var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, 1);
        int calderas = 0;
        foreach (int world in worlds)
        {
            var grid = GeneratedWorld.Solve(tiles, world)!;
            var sites = GeneratedSites.From(grid, hulls: Borrowed);
            foreach (var cone in grid.Landmarks.Where(l => l.PadRadius > 0f))
            {
                var pad = Assert.Single(sites.Pads, p => MathF.Abs(p.Position.X - cone.Position.X) < 1f && MathF.Abs(p.Position.Z - cone.Position.Z) < 1f);
                Assert.Equal((GeneratedWorld.PadSize.Small, cone.PadRadius), (pad.Size, pad.Radius));
                bool caldera = grid.RockAt(cone.Position.X, cone.Position.Z);
                calderas += caldera ? 1 : 0;
                var ask = strike with { Seed = (ulong)Enumerable.Range(1, 200).First(s => MissionGenerator.PadsFor(strike with { Seed = (ulong)s }) is [GeneratedWorld.PadSize.Small]) };
                var spec = CareerSorties.Generate(tiles.Profile!.Chapter, ask, sites.WithPads(new[] { pad }), 1)!;
                var placed = GroundPlacer.Place(spec, new Probe(grid));
                Assert.Empty(placed.Dropped);
                Assert.All(placed.Placed.Where(t => t.Prefab != MissionGenerator.FlakPrefab), t =>
                    Assert.True(new Vector2(t.Position.X - pad.Position.X, t.Position.Z - pad.Position.Z).Length() <= pad.Radius
                        && MathF.Abs(t.Position.Y - pad.Position.Y) < 2f, $"world {world}: a building at {t.Position} off the {(caldera ? "caldera" : "cone")}'s pad"));
            }
        }
        Assert.True(calderas > 0, $"no caldera over island worlds {string.Join(", ", worlds)}");
    }

    // The grid as the placer reads the built world: its height, its sea quads as water, its paving and objects as occupied.
    private sealed class Probe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public Probe(GeneratedWorld.Grid grid) => _grid = grid;

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) =>
            _grid.PavedNear(x, z, radius) || _grid.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
