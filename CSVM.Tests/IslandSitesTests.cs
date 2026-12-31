using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's jobs over a generated island world (PLAN-generated-biomes C13). They cover the strike's airfield, the
/// lanes, the volcano a patrol circles and the briefing's place. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class IslandSitesTests
{
    // The borrowed chapter's zeppelin records, their poses far off the world, so only the grid can place them.
    private static readonly ZeppelinSite[] Borrowed =
    {
        new(new Vector3(1e5f, 0f, 1e5f), 0f, "M2Pandora", SiteCatalogue.PandoraNode, "M02"),
        new(new Vector3(1e5f, 0f, -1e5f), 0f, "M5Cargozep", "cargozep2", "M05", "enemy"),
        new(new Vector3(-1e5f, 0f, -1e5f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
    };

    private static SeamTiles Tiles => TileSolverTests.Islands;

    private static string Chapter => Tiles.Profile!.Chapter;

    private static float LaneClearance => Tiles.Profile!.LaneClearance;

    /// <summary>A strike over an archipelago pins the airfield on its world seed's block of land on the largest island. No sea
    /// lies in its box and its paving is level. Its targets stand on the pads it asks for (C15), the airfield offered as a large one. The median land within 800 m of the box stands
    /// within 60 m of the pad. Held flat, it stood up to 180 m over it. Without a world seed nothing is pinned.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AnIslandStrikePinsItsAirfieldOnTheLargestIsland()
    {
        var contract = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, 8);
        Assert.Empty(GeneratedSites.PinsFor(contract, Tiles));
        Assert.Equal(GeneratedSites.PinsFor(contract, Tiles, world: 3), GeneratedSites.PinsFor(contract with { Generated = new GeneratedStage("islands", 3, false) }, Tiles));
        for (int world = 1; world <= 6; world++)
        {
            var pin = Assert.Single(GeneratedSites.PinsFor(contract, Tiles, world: world));
            var block = GeneratedWorld.StrikeBlock(world, Tiles.Profile!);
            Assert.Equal((block.Col, block.Row), (pin.Col, pin.Row));
            Assert.Equal((block.Cols, block.Rows), Tiles.SizeOf(pin.Tile, pin.Rotation));
            Assert.Equal(GeneratedSites.BaseTile, Tiles.Tiles[pin.Tile].Name);

            var grid = GeneratedWorld.Solve(Tiles, world, new[] { pin })!;
            var site = Assert.Single(grid.Pinned);
            for (float z = site.Position.Y + 32f; z < site.End.Y; z += 64f)
            {
                for (float x = site.Position.X + 32f; x < site.End.X; x += 64f)
                {
                    Assert.False(grid.WaterAt(x, z), $"world {world}: sea at ({x:0},{z:0}) in the airfield");
                }
            }

            var paved = new List<float>();
            for (float z = site.Position.Y + 32f; z < site.End.Y; z += 64f)
            {
                for (float x = site.Position.X + 32f; x < site.End.X; x += 64f)
                {
                    if (grid.PavedNear(x, z, 1f))
                    {
                        paved.Add(grid.HeightAt(x, z));
                    }
                }
            }

            Assert.True(paved.Count >= 20 && paved.Max() - paved.Min() < 0.5f, $"world {world}: {paved.Count} paved quads, {paved.DefaultIfEmpty().Min():0.0}..{paved.DefaultIfEmpty().Max():0.0} m");

            var mid = site.GetCenter();
            float pad = grid.HeightAt(mid.X, mid.Y);
            var ring = new List<float>();
            for (float z = site.Position.Y - 800f; z <= site.End.Y + 800f; z += 64f)
            {
                for (float x = site.Position.X - 800f; x <= site.End.X + 800f; x += 64f)
                {
                    float d = new Vector2(Math.Clamp(x, site.Position.X, site.End.X), Math.Clamp(z, site.Position.Y, site.End.Y)).DistanceTo(new Vector2(x, z));
                    if (d > 0f && d <= 800f && !grid.WaterAt(x, z))
                    {
                        ring.Add(grid.HeightAt(x, z) - pad);
                    }
                }
            }

            ring.Sort();
            Assert.True(MathF.Abs(ring[ring.Count / 2]) <= 60f, $"world {world}: the land round the airfield stands {ring[ring.Count / 2]:0} m from its pad");

            var catalogue = GeneratedSites.From(grid, hulls: Borrowed);
            Assert.True(catalogue.GroundCandidates.Count >= 3, $"world {world}: {catalogue.GroundCandidates.Count} candidates on the base");
            Assert.All(catalogue.GroundCandidates, c => Assert.False(grid.RockAt(c.X, c.Z) || grid.WaterAt(c.X, c.Z)));
            var placed = Placed(CareerSorties.Generate(Chapter, contract, catalogue, 1)!, grid, $"world {world}");
            Assert.All(placed.Where(t => t.Prefab != MissionGenerator.FlakPrefab), t => Assert.True(
                catalogue.Pads.Any(p => new Vector2(t.Position.X - p.Position.X, t.Position.Z - p.Position.Z).Length() <= p.Radius + 100f),
                $"world {world}: {t.Prefab} at ({t.Position.X:0},{t.Position.Z:0}) off every pad"));
        }
    }

    /// <summary>The nine jobs the career seeds' first offers draw each generate over island worlds 1 and 2. The placer stands
    /// every ground target off the sea, lagoons and slopes past its 8 degrees. Every route lies over the grid's own middle.
    /// The start and every aircraft clear their ground by the lane clearance.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheCareersJobsFlyOverIslands()
    {
        var seeds = new ulong[] { 1, 2, 3, 4, 5, 7, 8, 10, 30 };
        var aces = AceNames.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ace_names.json"));
        int flown = 0;
        for (int world = 1; world <= 2; world++)
        {
            var open = GeneratedWorld.Solve(Tiles, world)!;
            var openSites = GeneratedSites.From(open, hulls: Borrowed);
            float inner = open.HalfExtent - open.BorderMetres;
            Assert.All(openSites.Routes.SelectMany(r => r.Points), p =>
                Assert.True(MathF.Abs(p.X - open.Centre.X) <= inner && MathF.Abs(p.Z - open.Centre.Y) <= inner, $"world {world}: a lane point at {p}"));
            foreach (ulong seed in seeds)
            {
                var contract = ContractBoard.FirstOffer(seed);
                var grid = contract.Job == JobType.Strike ? GeneratedWorld.Solve(Tiles, world, GeneratedSites.PinsFor(contract, Tiles, world: world))! : open;
                var sites = grid == open ? openSites : GeneratedSites.From(grid, hulls: Borrowed);
                var mission = CareerSorties.Generate(Chapter, contract, sites, 1, aces);
                Assert.True(mission != null, $"world {world} seed {seed}: no {contract.Job}");
                flown++;
                mission = CareerSorties.Lifted(mission!, grid, ambush: true, contract.TargetFaction);
                float Over(Vector3 p) => p.Y - grid.HeightAt(p.X, p.Z);
                Assert.True(Over(mission.PlayerStart) >= LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: start {Over(mission.PlayerStart):0} m up");
                Assert.All(mission.Enemies, e => Assert.True(Over(e.Position) >= LaneClearance - 0.01f, $"world {world} seed {seed} {contract.Job}: an enemy {Over(e.Position):0} m up"));
                if (mission.Targets.Count > 0)
                {
                    Placed(mission, grid, $"world {world} seed {seed} {contract.Job}");
                }
            }
        }

        Assert.Equal(2 * seeds.Length, flown);
    }

    /// <summary>A volcano world's catalogue names its landmarks, the volcano first with a route circling its foot. Each point
    /// clears its ground and no leg passes <see cref="GeneratedSites.MaxLeg"/>. A patrol there flies that route. A
    /// world without a volcano names no route, and the desert no landmark. The islands' place is the C3 port's.</summary>
    [Fact]
    public void APatrolOverAVolcanoWorldCirclesIt()
    {
        var patrol = ContractBoard.FirstOffer(10);
        Assert.Equal(JobType.Patrol, patrol.Job);

        var grid = GeneratedWorld.Solve(Tiles, 1)!;
        var volcano = grid.Volcano!.Value;
        var catalogue = GeneratedSites.From(grid, hulls: Borrowed);
        Assert.Equal(grid.Landmarks.Select(l => l.Kind), catalogue.Landmarks.Select(l => l.Kind).Where(k => GeneratedSites.PieceOf(k) == null));
        var mark = catalogue.Landmarks[0];
        Assert.Equal(GeneratedWorld.VolcanoKind, mark.Kind);
        Assert.All(catalogue.Landmarks.Skip(1), l => Assert.Equal(GeneratedSites.PieceOf(l.Kind) == null, l.Route == null));
        var route = Assert.Single(catalogue.Routes, r => r.Net == mark.Route);
        var vent = new Vector2(volcano.Position.X, volcano.Position.Z);
        var ring = route.Points.Where(p => MathF.Abs(new Vector2(p.X, p.Z).DistanceTo(vent) - volcano.Radius) < 1f).ToList();
        Assert.True(ring.Count >= 8, $"{ring.Count} points on the ring");
        Assert.All(route.Points, p => Assert.True(p.Y >= grid.HeightAt(p.X, p.Z) + LaneClearance - 0.01f, $"{p} under the lane clearance"));
        Assert.All(route.Edges, e => Assert.True(route.Points[e.A].DistanceTo(route.Points[e.B] with { Y = route.Points[e.A].Y }) <= GeneratedSites.MaxLeg + 1f));

        var spec = CareerSorties.Generate(Chapter, patrol, catalogue, 1)!;
        Assert.All(spec.Enemies.Where(e => e.Wave == EnemyWave.Initial), e => Assert.Equal(mark.Route, e.Route));

        var quiet = GeneratedSites.From(GeneratedWorld.Solve(Tiles, 2)!, hulls: Borrowed);
        Assert.All(quiet.Landmarks, l => Assert.Equal(GeneratedSites.PieceOf(l.Kind) == null, l.Route == null));
        Assert.All(CareerSorties.Generate(Chapter, patrol, quiet, 1)!.Enemies.Where(e => e.Wave == EnemyWave.Initial), e => Assert.Equal(MissionGenerator.LoopNet, e.Route));
        Assert.Empty(GeneratedSites.From(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!).Landmarks);
        Assert.Equal("the Garden Isles", CareerPorts.PlaceOf(new GeneratedStage("islands", 1, false)));
    }

    // The mission's targets as the placer stands them on the grid, as the flight's does on the built world. None is dropped,
    // and each stands on dry land off a lagoon, level within the placer's slope across its footprint.
    private static IReadOnlyList<PlacedTarget> Placed(MissionSpec mission, GeneratedWorld.Grid grid, string what)
    {
        var tunes = CareerTunes.Default;
        var result = GroundPlacer.Place(mission, new Probe(grid), tunes);
        Assert.True(result.Dropped.Count == 0, $"{what}: {result.Dropped.Count} of {mission.Targets.Count} targets dropped");
        float slope = MathF.Tan(Mathf.DegToRad(tunes.Sortie.MaxPlacementSlopeDeg));
        Assert.All(result.Placed, t =>
        {
            float r = GroundPlacer.Footprint(t.Prefab, tunes);
            var round = Enumerable.Range(0, 8).Select(k => grid.HeightAt(t.Position.X + (r * MathF.Sin(k * MathF.PI / 4f)), t.Position.Z + (r * MathF.Cos(k * MathF.PI / 4f)))).ToList();
            string at = $"{what}: {t.Prefab} at ({t.Position.X:0},{t.Position.Z:0})";
            Assert.False(grid.WaterAt(t.Position.X, t.Position.Z) || grid.LagoonAt(t.Position.X, t.Position.Z), at + " on the sea");
            Assert.True(round.Max() - round.Min() <= (2f * r * slope) + 0.5f, at + $" on a slope, {round.Max() - round.Min():0.0} m across");
        });
        return result.Placed;
    }

    // The grid as the placer reads the built world: its height, and its sea quads as water.
    private sealed class Probe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public Probe(GeneratedWorld.Grid grid) => _grid = grid;

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) => _grid.PavedNear(x, z, radius);
    }
}
