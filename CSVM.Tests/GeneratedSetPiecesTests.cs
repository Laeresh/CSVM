using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Utils;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The set pieces a world lays by rule, over each biome's shipped tiles with the asked kind's share at 1.</summary>
public class GeneratedSetPiecesTests
{
    private readonly ITestOutputHelper _output;

    public GeneratedSetPiecesTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("appalachia", false, SetPieceKind.Dam, 1)]
    [InlineData("appalachia", false, SetPieceKind.Dam, 2)]
    [InlineData("islands", false, SetPieceKind.Harbour, 1)]
    [InlineData("islands", false, SetPieceKind.Harbour, 2)]
    [InlineData("desert", true, SetPieceKind.Harbour, 1)]
    [InlineData("desert", true, SetPieceKind.Harbour, 7)]
    public void ABlockStandsOnLegalGroundOfItsOwn(string biome, bool coast, SetPieceKind kind, int seed)
    {
        var tiles = Everywhere(biome);
        var g = GeneratedWorld.Solve(tiles, seed, null, coast)!;
        var piece = Assert.Single(g.SetPieces);
        Assert.Equal(kind, piece.Kind);
        Assert.Empty(g.Pinned);
        int border = GeneratedWorld.BorderCells(tiles.Profile!);
        TileSolverTests.AssertLinksMatch(g.Solved.Cells, GeneratedWorld.ChunksPerSide, border, tiles);
        var inner = new Rect2(g.Centre, Vector2.Zero).Grow(g.HalfExtent - (border * tiles.CellMetres));
        Assert.True(inner.Encloses(piece.Box), $"{piece.Box} leaves {inner}");
        Assert.DoesNotContain(g.Pads, p => piece.Box.Grow(p.Radius).HasPoint(new Vector2(p.Position.X, p.Position.Z)));
        MixedBiomes.AssertApart(g, _output, 0);

        // The river, the rail and their earthworks keep off the block. Only the dam's own creek runs in it.
        var creek = g.Lines?.All.SingleOrDefault(l => piece.Box.HasPoint(l.Points[0].At));
        for (int k = 0; g.Lines is { } lines && k < 32 * 32; k++)
        {
            var p = piece.Box.Position + (new Vector2(k % 32, k / 32) / 31f * piece.Box.Size);
            Assert.False(lines.Near(p.X, p.Y, 0f) && (creek == null || lines.DistanceTo(creek, p.X, p.Y) > 140f), $"a line runs through the {kind} at {p}");
        }

        // A saved grid gives the same world with no draw of its own.
        var again = GeneratedWorld.Solve(Everywhere(biome), seed, null, coast, g.Saved)!;
        Assert.Equal((piece.Tile, piece.Rotation, piece.Box), again.SetPieces.Select(p => (p.Tile, p.Rotation, p.Box)).Single());
        Assert.Equal(g.HeightAt(piece.Box.GetCenter().X, piece.Box.GetCenter().Y), again.HeightAt(piece.Box.GetCenter().X, piece.Box.GetCenter().Y));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheDamHoldsItsLakeInsideItsBlock(int seed)
    {
        var tiles = Everywhere("appalachia");
        var (g, t) = (GeneratedWorld.Solve(tiles, seed)!, tiles.Profile!.SetPieces);
        var dam = Assert.Single(g.SetPieces);
        var lake = Assert.Single(g.Lines!.Lakes);
        float low = g.Centre.X - g.HalfExtent, top = g.Centre.Y - g.HalfExtent;
        var box = new Rect2(low + (lake.I0 * g.Spacing), top + (lake.J0 * g.Spacing), (lake.Cols - 1) * g.Spacing, (lake.Rows - 1) * g.Spacing);
        Assert.True(dam.Box.Encloses(box), $"the lake {box} leaves the block {dam.Box}");
        Assert.True(lake.Wet.Count(w => w) * g.Spacing * g.Spacing > 0.7e6f, "the lake is too small");

        // Water stands behind the wall and none before it.
        var (behind, below) = (dam.At(t.DamLineX, t.DamLineZ - 150f), dam.At(t.DamLineX, t.DamLineZ + 150f));
        Assert.NotNull(g.Lines.LakeAt(behind.X, behind.Y));
        Assert.Null(g.Lines.LakeAt(below.X, below.Y));
        Assert.True(g.HeightAt(behind.X, behind.Y) < lake.Level - 20f);

        // The bare rim round it takes no trees and lies on the lake's side of the wall only.
        Assert.True(g.Lines.OnBed(behind.X, behind.Y));
        Assert.Null(g.Lines.ShoreTop(below.X, below.Y));
    }

    // The seeds send the creek into the river, into another creek and off the map. On 5 and 36 the block lies on the river's
    // first choice of valley.
    [Theory]
    [InlineData(6)]
    public void ACreekRunsFromTheDamAndTheRiverKeepsItsValley(int seed)
    {
        var tiles = Everywhere("appalachia");
        var (g, t) = (GeneratedWorld.Solve(tiles, seed)!, tiles.Profile!.SetPieces);
        var (dam, lines) = (Assert.Single(g.SetPieces), g.Lines!);
        var creek = Assert.Single(lines.All, l => dam.Box.HasPoint(l.Points[0].At));
        Assert.True(creek.Points[0].At.DistanceTo(dam.At(t.DamLineX, t.DamLineZ)) < 100f, "the creek starts away from the wall");
        Assert.InRange(lines.Lakes.Single().Level - creek.Points[0].Water, t.DamLevel - 5f, t.DamLevel + 5f);
        Assert.All(creek.Points.Zip(creek.Points.Skip(1)), p => Assert.True(p.Second.Water <= p.First.Water, $"the creek climbs at {p.First.Along:0} m"));

        bool Inside(Vector2 p) => Math.Max(Math.Abs(p.X - g.Centre.X), Math.Abs(p.Y - g.Centre.Y)) < g.HalfExtent - g.BorderMetres;
        Assert.All(creek.Points.Where(p => Inside(p.At)), p => Assert.True(p.Water - g.HeightAt(p.At.X, p.At.Y) < 5f, $"the creek stands over the ground at {p.At}"));
        var end = creek.Points[^1].At;
        Assert.True(creek.Into < 0 ? !Inside(end) : lines.DistanceTo(lines.All[creek.Into], end.X, end.Y) < 20f, $"the creek ends on dry ground at {end}");

        // Metres of the river with ground over 30 m high 250 m from it on both sides, which only a gap should have.
        int walled = lines.River!.Points.Count(p =>
        {
            var side = 250f * new Vector2(-p.Direction.Y, p.Direction.X);
            return Inside(p.At) && !p.Gap && g.HeightAt(p.At.X + side.X, p.At.Y + side.Y) > p.Water + 30f && g.HeightAt(p.At.X - side.X, p.At.Y - side.Y) > p.Water + 30f;
        }) * 16;
        Assert.True(walled < 1500, $"the river runs {walled} m through a cutting");

        // No other creek is pushed up a ridge by the block, where its bed would cut a slot over 100 m deep.
        Assert.All(lines.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek), l =>
        {
            int slot = l.Points.Count(p =>
            {
                var side = 128f * new Vector2(-p.Direction.Y, p.Direction.X);
                return Inside(p.At) && Math.Min(g.HeightAt(p.At.X + side.X, p.At.Y + side.Y), g.HeightAt(p.At.X - side.X, p.At.Y - side.Y)) > p.Water + 100f;
            }) * 16;
            Assert.True(slot < 1000, $"creek {l.Id} runs {slot} m through a slot");
        });
    }

    /// <summary>The same on three more of the slowest biome's worlds.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(36)]
    public void ACreekRunsFromTheDamAndTheRiverKeepsItsValley_OnMoreWorlds(int seed) => ACreekRunsFromTheDamAndTheRiverKeepsItsValley(seed);

    [Theory]
    [InlineData("islands", false, 1)]
    [InlineData("islands", false, 2)]
    [InlineData("desert", true, 1)]
    public void TheHarbourHasLevelGroundBehindOpenWater(string biome, bool coast, int seed)
    {
        var g = GeneratedWorld.Solve(Everywhere(biome), seed, null, coast)!;
        var harbour = Assert.Single(g.SetPieces);
        var deck = Enumerable.Range(0, 60).Select(k => harbour.At(576f + (k % 10 * 100f), 1088f + (k / 10 * 50f))).Select(p => g.HeightAt(p.X, p.Y)).ToList();
        Assert.True(deck.Max() < 5.1f && deck.Min() > 4.9f, $"the apron runs from {deck.Min()} to {deck.Max()}");
        for (int k = 0; k < 60; k++)
        {
            var p = harbour.At(576f + (k % 10 * 100f), 200f + (k / 10 * 130f));
            Assert.True(g.HeightAt(p.X, p.Y) < -4f, $"shallow water at {p}");
            Assert.False(g.LagoonAt(p.X, p.Y), $"a reef closes the harbour at {p}");
        }
    }

    /// <summary>A fort stands on dead level gravel of its own, off every line and landform, with each of its pieces on it.</summary>
    [Theory]
    [InlineData("desert", false, 3)]
    [InlineData("desert", true, 10)]
    [InlineData("islands", false, 7)]
    [InlineData("plains", false, 3)]
    public void AFortStandsOnLevelGroundOfItsOwn(string biome, bool coast, int seed)
    {
        var g = GeneratedWorld.Solve(Forted(biome, 1), seed, null, coast)!;
        var fort = Assert.Single(g.SetPieces);
        Assert.Equal((SetPieceKind.Fort, SetPieceKit.FortSize), (fort.Kind, fort.Size));
        MixedBiomes.AssertApart(g, _output, 0);

        float level = g.HeightAt(fort.Box.GetCenter().X, fort.Box.GetCenter().Y);
        for (int k = 0; k < 33 * 33; k++)
        {
            var p = fort.Box.Position + (new Vector2(k % 33, k / 33) / 32f * fort.Box.Size);
            Assert.Equal(level, g.HeightAt(p.X, p.Y), 0.01f);
            Assert.False(g.RockAt(p.X, p.Y) || g.WaterAt(p.X, p.Y) || (g.Lines?.Near(p.X, p.Y, 0f) ?? false), $"the fort's ground is not its own at {p}");
            Assert.True(g.EdgeField(p.X, p.Y, false) < 0f, $"scrub reaches into the fort at {p}");
        }
        Assert.All(MixedBiomes.Quads(g).Where(q => fort.Box.HasPoint(q.Box.GetCenter())), q => Assert.True(g.GravelAt(q.X, q.Z)));
        var stood = g.Objects.Where(o => fort.Box.HasPoint(new Vector2(o.Position.X, o.Position.Z))).ToList();
        Assert.Equal(SetPieceKit.Fort().Select(p => p.Model).Order(), stood.Select(o => o.Name).Order());
        Assert.All(stood, o => Assert.True(o.Origin && MathF.Abs(o.Position.Y - level) < 0.01f, $"{o.Name} stands off the ground"));

        // The front looks down the slope, and a saved grid stands the same fort again.
        var gate = stood.Single(o => o.Name == "fort_gate").Position;
        Assert.Equal(new Vector2(gate.X, gate.Z), fort.At(0.5f * SetPieceKit.FortSize.X, 0.5f * SetPieceKit.FortSize.Y + 80f));
        Assert.Equal(fort, Assert.Single(GeneratedWorld.Solve(Forted(biome, 1), seed, null, coast, g.Saved)!.SetPieces));
    }

    /// <summary>The same on the slowest biome.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("appalachia", false, 3)]
    public void AFortStandsOnLevelGroundOfItsOwn_OnMoreWorlds(string biome, bool coast, int seed) => AFortStandsOnLevelGroundOfItsOwn(biome, coast, seed);

    /// <summary>A biome's own ruin stands on level ground clear of every line and landform. The ground keeps its scrub.</summary>
    [Theory]
    [InlineData("desert", false, 3)]
    [InlineData("desert", true, 10)]
    [InlineData("islands", false, 2)]
    [InlineData("islands", false, 7)]
    [InlineData("plains", false, 3)]
    [InlineData("plains", false, 10)]
    [InlineData("appalachia", false, 4)]
    public void ARuinStandsOnTheBiomesOwnGround(string biome, bool coast, int seed)
    {
        var g = GeneratedWorld.Solve(Ruined(biome), seed, null, coast)!;
        var ruin = Assert.Single(g.SetPieces);
        var kit = SetPieceKit.Ruins[g.Profile.SetPieces.Ruin];
        Assert.Equal((SetPieceKind.Ruin, kit.Size), (ruin.Kind, ruin.Size));
        MixedBiomes.AssertApart(g, _output, 0);

        float level = g.HeightAt(ruin.Box.GetCenter().X, ruin.Box.GetCenter().Y);
        _output.WriteLine($"{biome}-{seed}{(coast ? "-coast" : string.Empty)}: middle {ruin.Box.GetCenter()} at {level:0.0} m, turned {ruin.Rotation}");
        for (int k = 0; k < 33 * 33; k++)
        {
            var p = ruin.Box.Position + (new Vector2(k % 33, k / 33) / 32f * ruin.Box.Size);
            Assert.Equal(level, g.HeightAt(p.X, p.Y), 0.01f);
            Assert.False(g.RockAt(p.X, p.Y) || g.WaterAt(p.X, p.Y) || (g.Lines?.Near(p.X, p.Y, 0f) ?? false), $"the ruin's ground is not its own at {p}");
        }
        Assert.DoesNotContain(MixedBiomes.Quads(g).Where(q => ruin.Box.HasPoint(q.Box.GetCenter())), q => g.GravelAt(q.X, q.Z));
        var stood = g.Objects.Where(o => ruin.Box.HasPoint(new Vector2(o.Position.X, o.Position.Z))).ToList();
        Assert.Equal(kit.Lay().Select(p => p.Model).Order(), stood.Select(o => o.Name).Order());
        Assert.All(stood, o => Assert.True(o.Origin && MathF.Abs(o.Position.Y - level) < 0.01f, $"{o.Name} stands off the ground"));
    }

    /// <summary>The same on a second world of the slowest biome.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("appalachia", false, 13)]
    public void ARuinStandsOnTheBiomesOwnGround_OnMoreWorlds(string biome, bool coast, int seed) => ARuinStandsOnTheBiomesOwnGround(biome, coast, seed);

    /// <summary>On the survey grid a fort or a ruin takes one field's cell: every track the world has without it stays.</summary>
    [Theory]
    [InlineData(false, 3)]
    [InlineData(false, 10)]
    [InlineData(true, 3)]
    [InlineData(true, 10)]
    public void AFortOrARuinBreaksNoSectionTrack(bool ruined, int seed)
    {
        var (with, without) = (GeneratedWorld.Solve(ruined ? Ruined("plains") : Forted("plains", 1), seed)!, GeneratedWorld.Solve(Forted("plains", 0), seed)!);
        Assert.Single(with.SetPieces);
        Assert.All(MixedBiomes.Quads(without).SelectMany(q => new[] { (q.X, q.Z, Dx: 1, Dz: 0), (q.X, q.Z, Dx: 0, Dz: 1) }).Where(s => without.TrackAt(s.X, s.Z, s.Dx, s.Dz)),
            s => Assert.True(with.TrackAt(s.X, s.Z, s.Dx, s.Dz), $"the track beside quad {s} is gone"));
    }

    /// <summary>A strike about the dam names its works, and no other strike does. Its targets there are the powerhouse, the transformer yard and the pylons,
    /// never the wall.</summary>
    [Fact]
    public void TheDamsWorksAreAStrikesSite()
    {
        var g = GeneratedWorld.Solve(Everywhere("appalachia"), 9)!;
        var dam = Assert.Single(g.SetPieces);
        var sites = GeneratedSites.From(g);
        var works = Assert.Single(sites.Settlements, s => s.Kind == GeneratedSites.KindOf(SetPieceKind.Dam) && dam.Box.HasPoint(new Vector2(s.Position.X, s.Position.Z)));
        var struck = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && !GeneratedModels.Stands(o.Name) && Site.InCamp(works, $"pm_{o.Name}_0", o.Position));
        Assert.Equal(new[] { "hydro_powerhouse", "pylon", "pylon", "transformer_yard" }, struck.Select(o => o.Name).Order());
        Assert.Equal(new[] { "Power Station", "Pylon", "Pylon", "Transformer Yard" }, struck.OrderBy(o => o.Name).Select(o => Lines.Text(Site.TargetLine($"pm_{o.Name}_0"))));
        // The yard is a flat pad, so the ground under it is level and dry.
        var yard = struck.Single(o => o.Name == "transformer_yard").Position;
        Assert.All(from dx in new[] { -17f, 0f, 17f } from dz in new[] { -17f, 0f, 17f } select new Vector2(yard.X + dx, yard.Z + dz), p =>
        {
            Assert.InRange(g.HeightAt(p.X, p.Y) - yard.Y, -0.6f, 0.6f);
            Assert.Null(g.Lines!.WaterAt(p.X, p.Y));
        });
        var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, 1);
        Assert.All(Enumerable.Range(1, 200), s => Assert.NotEqual(works, MissionGenerator.SettlementFor(strike with { Seed = (ulong)s }, sites)));
        var flown = strike with { Generated = new GeneratedStage("appalachia", 9, false, Piece: SetPieceKind.Dam) };
        Assert.Equal(works, MissionGenerator.SettlementFor(flown, sites));
        Assert.All(CareerSorties.Generate(g.Profile.Chapter, flown, sites, 1)!.Targets, t => Assert.Equal(MissionGenerator.FlakPrefab, t.Prefab));
    }

    /// <summary>A shipped course was laid on a world without a block, so its world must draw none.</summary>
    [Fact]
    public void NoShippedCoursesWorldHoldsABlock()
    {
        var worlds = Directory.GetDirectories(Path.Combine(TestData.RepoRoot, "CSVM", "data", "courses"))
            .Select(d => GeneratedWorld.ParseCourseFolder(Path.GetFileName(d))).OfType<GeneratedStage>().ToList();
        Assert.NotEmpty(worlds);
        Assert.All(worlds, w => Assert.Empty(GeneratedWorld.Solve(RailedWorlds.Tiles(w.Biome), w.Seed, null, w.Coast)!.SetPieces));
    }

    // The biome's shipped tiles, with a fort on this share of the seeds and no other piece.
    private static SeamTiles Forted(string biome, double share)
    {
        var p = BiomeProfile.Named(biome)!;
        return MixedBiomes.Tiles(biome, p with { SetPieces = p.SetPieces with { DamShare = 0, HarbourShare = 0, FortShare = share, RuinShare = 0 } });
    }

    // The biome's shipped tiles, with its ruin on every seed and no other piece.
    private static SeamTiles Ruined(string biome)
    {
        var p = BiomeProfile.Named(biome)!;
        return MixedBiomes.Tiles(biome, p with { SetPieces = p.SetPieces with { DamShare = 0, HarbourShare = 0, FortShare = 0, RuinShare = 1 } });
    }

    // The biome's shipped tiles, with each kind of block its profile names a tile for on every seed, no fort and no ruin.
    private static SeamTiles Everywhere(string biome)
    {
        var p = BiomeProfile.Named(biome)!;
        return MixedBiomes.Tiles(biome, p with
        {
            SetPieces = p.SetPieces with { DamShare = p.SetPieces.DamTile.Length > 0 ? 1 : 0, HarbourShare = p.SetPieces.HarbourTiles.Count > 0 ? 1 : 0, FortShare = 0, RuinShare = 0 },
        });
    }
}
