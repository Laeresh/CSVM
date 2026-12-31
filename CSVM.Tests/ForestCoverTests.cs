using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The forest cover (<see cref="ForestCover"/>) on solved appalachia worlds: its clearances, mask and cut-overs.
/// Also the bands per 3D Scenery word and the Deck's default. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class ForestCoverTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = ParallelRidgesTests.SeedOne;

    private static BiomeProfile.ForestTune Tune => ParallelRidgesTests.Profile.Forest;

    /// <summary>The appalachia profile lays a forest; the other biomes carry the group inert and lay none.</summary>
    [Fact]
    public void OnlyTheRidgeAndValleyProfileLaysAForest()
    {
        Assert.Equal(1f, Tune.SeedShare);
        foreach (var other in BiomeProfile.Known.Where(b => b != "appalachia").Select(BiomeProfile.Named))
        {
            Assert.Equal((0f, string.Empty), (other!.Forest.SeedShare, other.Forest.Models));
        }
        Assert.NotNull(ForestCover.Of(One.Value));
    }

    /// <summary>No tree stands on a bed or in water, on the rail's right-of-way, at a siding, pad or pin, or on rock.</summary>
    [Fact]
    public void NoTreeWhereNoneMayStand() => AssertClear(One.Value, ForestCover.Of(One.Value)!);

    /// <summary>A standing tree only where the mask is above 0, and the stems a hectare follow the mask.</summary>
    [Fact]
    public void TheMaskAgreesWithTheTrees() => AssertMask(One.Value, ForestCover.Of(One.Value)!);

    /// <summary>The cut-overs are recorded, sized and placed by the profile, and every stump and slash pile lies in one.</summary>
    [Fact]
    public void CutOversAreRecordedAndHoldTheirGrowth() => AssertCuts(One.Value, ForestCover.Of(One.Value)!);

    /// <summary>A creek's strip of trees tapers into its gaps: its cover summed out along a bank's normal seldom jumps
    /// between normals 4 m apart. A break cut square across the strip jumped on 2.5 % of them; a taper does on about 1 %.</summary>
    [Fact]
    public void TheCreekStripTapersIntoItsGaps()
    {
        var g = One.Value;
        var cover = ForestCover.Of(g)!;
        int jumps = 0, normals = 0;
        foreach (var line in g.Lines!.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            foreach (float side in new[] { -1f, 1f })
            {
                float prev = -1f;
                for (float a = 100f; a < line.Points[^1].Along - 100f; a += 4f)
                {
                    var p = GeneratedLines.At(line, a);
                    var across = new Vector2(-p.Direction.Y, p.Direction.X) * side;
                    float mass = 0f;
                    for (float o = 0f; o <= 120f; o += 3f)
                    {
                        var q = p.At + (across * ((0.5f * p.Width) + o));
                        mass += 3f * cover.Riparian(q.X, q.Y);
                    }
                    normals++;
                    jumps += prev >= 0f && Math.Abs(mass - prev) > 12f ? 1 : 0;
                    prev = mass;
                }
            }
        }
        Assert.True(normals > 10000 && jumps < 0.015f * normals, $"{jumps} of {normals} normals jump");
    }

    /// <summary>The river reads wet and treeless at every creek's mouth. The creek runs on to the river's middle, so the line
    /// whose middle is nearest there is the creek.</summary>
    [Fact]
    public void NoTreeStandsInTheRiverAtACreeksMouth()
    {
        var g = One.Value;
        var cover = ForestCover.Of(g)!;
        var (lines, river) = (g.Lines!, g.Lines!.River!);
        int points = 0;
        foreach (var mouth in lines.All.Where(l => l.Into == river.Id).Select(l => l.Points[^1].At))
        {
            for (float x = -160f; x <= 160f; x += 8f)
            {
                for (float z = -160f; z <= 160f; z += 8f)
                {
                    var q = mouth + new Vector2(x, z);
                    if (lines.NearestOn(river, q.X, q.Y) is not { } n || n.Distance > (0.5f * n.Point.Width) - 1f)
                        continue;
                    points++;
                    Assert.True(lines.WaterAt(q.X, q.Y) != null && lines.OnLineBed(q.X, q.Y), $"the river at {q} reads dry");
                    Assert.True(lines.BedOrWithin(q.X, q.Y, 0f), $"the river at {q} is no bed");
                    Assert.Equal(0f, cover.DensityAt(q.X, q.Y));
                }
            }
        }
        Assert.True(points > 1000, $"only {points} river points");
    }

    /// <summary>A creek takes no strip of trees out of the forest. On the open floor its banks carry no more than the
    /// meadow 110 to 140 m off does.</summary>
    [Fact]
    public void ACreekRunsBareAcrossTheOpenFloor()
    {
        var g = One.Value;
        var cover = ForestCover.Of(g)!;
        var (lines, river) = (g.Lines!, g.Lines!.River!);
        float bank = 0f, meadow = 0f;
        int points = 0;
        foreach (var line in lines.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            foreach (var p in line.Points.Where((q, k) => k % 4 == 0 && q.Width >= g.Profile.Lines.CreekWidthMin && lines.DistanceTo(river, q.At.X, q.At.Y) > 400f))
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    var across = new Vector2(-p.Direction.Y, p.Direction.X) * side;
                    float Cover(float from) => new[] { 0f, 10f, 20f, 30f }.Average(o => cover.DensityAt(p.At.X + (across.X * (from + o)), p.At.Y + (across.Y * (from + o))));
                    points++;
                    bank += Cover((0.5f * p.Width) + 25f);
                    meadow += Cover((0.5f * p.Width) + 110f);
                }
            }
        }
        Assert.True(points > 500 && bank <= 1.1f * meadow, $"{bank / points:0.000} beside the creeks against {meadow / points:0.000} off them over {points} points");
    }

    /// <summary>Where a narrow creek runs through closed forest, no tree stands in it but the far canopy closes over it.</summary>
    [Fact]
    public void TheFarCanopyClosesOverANarrowForestCreek()
    {
        var g = One.Value;
        var cover = ForestCover.Of(g)!;
        int closed = 0, points = 0;
        foreach (var line in g.Lines!.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            foreach (var p in line.Points.Where((q, k) => k % 4 == 0 && q.Width <= g.Profile.Lines.CreekSlopeWidth))
            {
                var across = new Vector2(-p.Direction.Y, p.Direction.X) * ((0.5f * p.Width) + 40f);
                if (cover.DensityAt(p.At.X + across.X, p.At.Y + across.Y) < 0.95f || cover.DensityAt(p.At.X - across.X, p.At.Y - across.Y) < 0.95f)
                    continue;
                points++;
                Assert.Equal(0f, cover.DensityAt(p.At.X, p.At.Y));
                closed += cover.CanopyAt(p.At.X, p.At.Y) > 0.9f ? 1 : 0;
            }
        }
        Assert.True(points > 20 && closed > 0.9f * points, $"{closed} of {points} narrow forest creek points close");
    }

    /// <summary>A creek keeps a strip of standing trees through a cut-over: beside its water the cut is never full.</summary>
    [Fact]
    public void ACreekKeepsItsTreesThroughACutOver()
    {
        var g = One.Value;
        var cover = ForestCover.Of(g)!;
        int kept = 0, points = 0;
        foreach (var line in g.Lines!.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            foreach (var p in line.Points)
            {
                var at = p.At + (new Vector2(-p.Direction.Y, p.Direction.X) * ((0.5f * p.Width) + 8f));
                if (cover.CutOverAt(at.X, at.Y) is null || cover.Riparian(at.X, at.Y) < 0.5f)
                    continue;
                points++;
                kept += cover.CutAt(at.X, at.Y) < 0.7f ? 1 : 0;
            }
        }
        Assert.True(points > 5 && kept == points, $"{kept} of {points} creek-side points in a cut-over keep trees");
    }

    /// <summary>The canopy surface's mask texture holds the mask, then the canopy's cover, at each texel's centre.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheRasterHoldsTheMaskAtTexelCentres()
    {
        var g = One.Value;
        var cover = ForestCover.Of(g)!;
        var texels = cover.Raster(256f, out int side);
        Assert.Equal((int)MathF.Ceiling(2f * g.HalfExtent / 256f), side);
        Assert.Equal(2 * side * side, texels.Length);
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        for (int k = 0; k < side * side; k += 37)
        {
            float x = x0 + (((k % side) + 0.5f) * 256f), z = z0 + (((k / side) + 0.5f) * 256f);
            Assert.Equal(255f * cover.DensityAt(x, z), texels[2 * k], 0.51f);
            Assert.Equal(255f * cover.CanopyAt(x, z), texels[(2 * k) + 1], 0.51f);
        }
        Assert.Contains(texels, t => t == 0);
        Assert.Contains(texels, t => t > 200);
    }

    /// <summary>The same slots from many threads hold what they hold from one.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheForestIsTheSameOnAnyThread()
    {
        var cover = ForestCover.Of(One.Value)!;
        var c = Crest(One.Value);
        var serial = cover.TreesIn(c.X, c.Y, 256f).ToList();
        var parallel = new List<(int, int, ForestCover.Tree)>[16];
        Parallel.For(0, 16, k => parallel[k] = cover.TreesIn(c.X, c.Y, 256f).ToList());
        Assert.NotEmpty(serial);
        Assert.All(parallel, p => Assert.Equal(serial, p));
    }

    /// <summary>Off draws stand-ins and no middle or hero band, and each word draws at least as far as the one before.
    /// Extreme draws heroes, and Rich off draws Off's bands.</summary>
    [Fact]
    public void EachWordDrawsItsBands()
    {
        var bands = VegetationModelsSetting.Words.Select(w => ForestCover.BandsFor(Tune, w, true)).ToList();
        var off = bands[0];
        Assert.Equal((Vector2.Zero, Vector2.Zero), (off.Hero, off.Mid));
        Assert.True(off.Stand > 0f && off.Sheet > off.Surface.Y);
        Assert.True(bands[1].Mid.Y > 0f && bands[1].Hero == Vector2.Zero);
        Assert.True(bands[^1].Hero.Y > 0f);
        for (int k = 1; k < bands.Count; k++)
        {
            Assert.True(bands[k].Stand >= bands[k - 1].Stand && bands[k].Mid.Y >= bands[k - 1].Mid.Y && bands[k].Sheet >= bands[k - 1].Sheet);
        }
        Assert.Equal(off, ForestCover.BandsFor(Tune, VegetationModelsSetting.Extreme, false));
    }

    /// <summary>Every profile carries a hero and a middle fade per word. Each starts its band at that share of the reach,
    /// and a lab edit of one word's numbers reaches that word's bands alone.</summary>
    [Fact]
    public void FadesAreProfileNumbersAndAnEditReachesTheBands()
    {
        foreach (var p in BiomeProfile.Known.Select(BiomeProfile.Named))
        {
            Assert.Equal((5, 5, 5, 5), (p!.Forest.HeroFade.Count, p.Forest.MidFade.Count, p.Forest.HeroDither.Count, p.Forest.MidDither.Count));
            Assert.All(p.Forest.HeroDither.Concat(p.Forest.MidDither), d => Assert.Equal(0.25f, d));
            Assert.Equal(1f, p.Forest.CardSaturation);
        }
        // A widened stand-in read as a size jump at the thin ring, so Appalachia's keep their own width.
        // The widening: none at 0, the full fill of the thinned ground at 1.
        Assert.Equal(0f, ParallelRidgesTests.Profile.Forest.ThinWiden);
        Assert.Equal(1f, ForestCover.Widen(0.25f, 0f), 5);
        Assert.Equal(2f, ForestCover.Widen(0.25f, 1f), 5);
        var extreme = ForestCover.BandsFor(Tune, VegetationModelsSetting.Extreme, true);
        Assert.Equal(Tune.HeroMetres[4] * Tune.HeroFade[4], extreme.Hero.X, 3);
        Assert.Equal(Tune.MidMetres[4] * Tune.MidFade[4], extreme.Mid.X, 3);
        var profile = ParallelRidgesTests.Profile;
        // Each slider's key names a number of the profile, or Number throws.
        Assert.All(UI.Labs.ForestLab.KeysFor(VegetationModelsSetting.Extreme), key => Assert.True(profile.Number(key) >= 0));
        var edited = profile.With("forest.hero_metres.4", 200).With("forest.hero_fade.4", 0.5).With("forest.mid_dither.4", 0.1);
        var bands = ForestCover.BandsFor(edited.Forest, VegetationModelsSetting.Extreme, true);
        Assert.Equal(new Vector2(100f, 200f), bands.Hero);
        Assert.Equal(new Vector2(0.25f, 0.1f), bands.Dither);
        Assert.Equal(ForestCover.BandsFor(Tune, VegetationModelsSetting.Far, true), ForestCover.BandsFor(edited.Forest, VegetationModelsSetting.Far, true));
    }

    /// <summary>On a SteamOS device the forest draws Off when nothing set the option; a set word, or another machine, keeps it.</summary>
    [Fact]
    public void TheDeckDrawsTheForestOffByDefault()
    {
        var unset = new ResolvedWord(VegetationModelsSetting.Default, SettingSource.Default);
        Assert.Equal(new ResolvedWord(VegetationModelsSetting.Off, SettingSource.Default, VegetationModelsSetting.SteamOsForestRule), VegetationModelsSetting.ForestFor(unset, true));
        Assert.Equal(unset, VegetationModelsSetting.ForestFor(unset, false));
        var saved = new ResolvedWord(VegetationModelsSetting.Near, SettingSource.Saved);
        Assert.Equal(saved, VegetationModelsSetting.ForestFor(saved, true));
        Assert.Equal(VegetationModelsSetting.Near, VegetationModelsSetting.Default);
    }

    // The crest point nearest the middle, under closed forest.
    internal static Vector2 Crest(GeneratedWorld.Grid g) =>
        g.RidgeLines.SelectMany(r => r.Crest).Select(p => new Vector2(p.X, p.Z)).MinBy(p => p.DistanceTo(g.Centre));

    // Squares round every place trees must keep off, and every kept tree in them checked against the rule it must keep.
    internal static void AssertClear(GeneratedWorld.Grid g, ForestCover cover)
    {
        var t = g.Profile.Forest;
        var lines = g.Lines!;
        var rail = lines.Rail!;
        var squares = new List<Vector2>();
        squares.AddRange(rail.Line.Points.Where((_, k) => k % 40 == 0).Select(p => p.At));
        squares.AddRange(rail.Sidings.Select(s => new Vector2(s.Middle.X, s.Middle.Z)));
        squares.AddRange(rail.Viaducts.Concat(rail.Tunnels).SelectMany(s => new[] { new Vector2(s.Start.X, s.Start.Z), new Vector2(s.End.X, s.End.Z) }));
        squares.AddRange(g.Pads.Select(p => new Vector2(p.Position.X, p.Position.Z)));
        squares.AddRange(g.Pinned.Select(r => r.GetCenter()));
        squares.AddRange(lines.All.SelectMany(l => l.Points.Where((_, k) => k % 64 == 0)).Select(p => p.At));
        int trees = 0;
        foreach (var at in squares)
        {
            foreach (var (_, _, tree) in cover.TreesIn(at.X - 64f, at.Y - 64f, 128f))
            {
                trees++;
                float x = tree.At.X, z = tree.At.Z;
                Assert.False(lines.OnBed(x, z) || lines.WaterAt(x, z) != null || g.WaterAt(x, z), $"a tree at {x:0},{z:0} stands on a bed or in water");
                if (rail.Nearest(x, z, rail.HalfWidth + t.RailClear) is { } r)
                {
                    Assert.True(rail.Tunnels.Any(s => r.Point.Along >= s.From && r.Point.Along <= s.To), $"a tree at {x:0},{z:0} stands on the rail's right-of-way");
                }
                var p = new Vector2(x, z);
                foreach (var s in rail.Sidings)
                {
                    Assert.True(new Vector2(s.Middle.X, s.Middle.Z).DistanceTo(p) > t.SidingClear - t.FrayDepth, $"a tree at {x:0},{z:0} stands at a siding");
                }
                foreach (var pad in g.Pads)
                {
                    Assert.True(new Vector2(pad.Position.X, pad.Position.Z).DistanceTo(p) > (1.15f * pad.Radius) + t.PadClear, $"a tree at {x:0},{z:0} stands on a pad's approach");
                }
                Assert.DoesNotContain(g.Pinned, box => box.Grow(t.PinClear).HasPoint(p));
                // A rock face keeps trees off the rock it draws and leaves its benches to them.
                Assert.False(g.Face?.RockAt(x, z) ?? (g.RockAt(x + t.RockWobble, z) && g.RockAt(x - t.RockWobble, z) && g.RockAt(x, z + t.RockWobble) && g.RockAt(x, z - t.RockWobble)),
                    $"a tree at {x:0},{z:0} stands on rock");
            }
        }
        Assert.True(trees > 1000, $"only {trees} trees were checked");
    }

    // On 64 m squares through the middle 4 km: no standing tree where the mask is 0, closed squares stocked, open ones empty.
    // The forest is neither wall to wall nor sparse.
    internal static void AssertMask(GeneratedWorld.Grid g, ForestCover cover)
    {
        const float sq = 64f;
        int closed = 0, open = 0, squares = 0;
        var c = g.Centre;
        for (float z = c.Y - 2000f; z < c.Y + 2000f; z += sq * 5f)
        {
            for (float x = c.X - 2000f; x < c.X + 2000f; x += sq * 3f)
            {
                var standing = cover.TreesIn(x, z, sq).Where(t => t.Tree.Growth == ForestCover.Growth.Standing).ToList();
                Assert.All(standing, t => Assert.True(cover.DensityAt(t.Tree.At.X, t.Tree.At.Z) > 0f, $"a tree at {t.Tree.At.X:0},{t.Tree.At.Z:0} stands where the mask is 0"));
                float mean = 0f;
                for (int k = 0; k < 16; k++)
                    mean += cover.DensityAt(x + ((k % 4) + 0.5f) * sq / 4f, z + ((k / 4) + 0.5f) * sq / 4f) / 16f;
                float perHa = standing.Count / (sq * sq / 10000f);
                squares++;
                if (mean > 0.9f)
                {
                    closed++;
                    Assert.True(perHa > 200f, $"the closed square at {x:0},{z:0} holds {perHa:0} stems/ha");
                }
                else if (mean < 0.05f)
                {
                    open++;
                    Assert.True(perHa < 60f, $"the open square at {x:0},{z:0} holds {perHa:0} stems/ha");
                }
            }
        }
        Assert.InRange(closed / (float)squares, 0.3f, 0.95f);
        // Rock faces open their benches and upper talus, a hideout its strip and departure runs, and fields their ground: seed 7 stands at 0.484.
        Assert.InRange(open / (float)squares, 0.03f, 0.5f);
    }

    internal static void AssertCuts(GeneratedWorld.Grid g, ForestCover cover)
    {
        var t = g.Profile.Forest;
        Assert.InRange(cover.CutOvers.Count, 1, t.CutsMax);
        float inner = g.HalfExtent - g.BorderMetres;
        foreach (var cut in cover.CutOvers)
        {
            Assert.InRange(2f * cut.Radii.X, t.CutMin, t.CutMax);
            Assert.True(cut.Radii.Y <= cut.Radii.X);
            Assert.True(Math.Abs(cut.Centre.X - g.Centre.X) < inner && Math.Abs(cut.Centre.Y - g.Centre.Y) < inner, $"cut-over {cut.Index} lies outside the world");
            var trees = cover.TreesIn(cut.Centre.X - 64f, cut.Centre.Y - 64f, 128f).Select(x => x.Tree).ToList();
            Assert.Contains(trees, x => x.Growth is ForestCover.Growth.Stump or ForestCover.Growth.Slash);
            Assert.All(trees.Where(x => x.Growth is ForestCover.Growth.Stump or ForestCover.Growth.Slash), x => Assert.NotNull(cover.CutOverAt(x.At.X, x.At.Z)));
            Assert.Equal(0f, cover.DensityAt(cut.Centre.X, cut.Centre.Y));
        }
    }
}
