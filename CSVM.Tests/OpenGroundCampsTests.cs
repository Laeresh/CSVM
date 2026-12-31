using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Lumber camps and hideouts on open ground (<see cref="GeneratedCamps.OpenGround"/>), in biomes with no valley and no
/// forest. No shipped biome lays any. The rules are read off the world's own records, not asked of the placer. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class OpenGroundCampsTests
{
    private readonly ITestOutputHelper _out;

    public OpenGroundCampsTests(ITestOutputHelper output) => _out = output;

    /// <summary>A career's sites name each camp, a hideout as a pirate base with its strip. Stones, trees and the biome's own plants
    /// keep off them, under the desert's forest and on the islands with none.</summary>
    [Theory]
    [InlineData("desert")]
    [InlineData("islands")]
    public void SitesAndPlantsKnowThem(string biome)
    {
        var g = (biome == "desert" ? MixedBiomes.Desert : MixedBiomes.Islands).Value;
        var (mask, trees) = biome == "desert" ? MixedBiomes.DesertPlants.Value : MixedBiomes.Plants(g);
        Assert.Equal(biome == "desert", g.Camps.Any(c => c.Strip == null));
        var sites = GeneratedSites.From(g).Settlements;
        Assert.Equal(g.Camps.Count(c => c.Strip != null), sites.Count(s => s.Strip != null && s.Kind == GeneratedSettlements.Base));
        Assert.All(g.Camps, c => Assert.Contains(sites, s => new Vector2(s.Position.X, s.Position.Z).DistanceTo(c.Bounds.GetCenter()) < 1f));
        // What is placed later keeps off them.
        Assert.All(GeneratedStones.Place(g), s => Assert.DoesNotContain(g.Camps, c => c.Plots[0].Holds(s.At.X, s.At.Z)));
        Assert.All(trees, t => Assert.DoesNotContain(g.Camps, c => c.Plots.Concat(c.Keeps).Any(k => k.Holds(t.At.X, t.At.Z))));
        Assert.All(g.Camps.SelectMany(Ground), p => Assert.Equal(0, mask.TexelAt(p.X, p.Y)));
    }

    /// <summary>Seeds 1 to 20 of the Plains, the desert and the islands hold the rules, and the count of worlds with each
    /// kind is printed. The Plains have no river here (<see cref="Dry"/>). No pad moves and the ground on it stays as it was. No yard is cut
    /// deeper than the profile's cut, and a camp by no rail faces downhill.</summary>
    [Theory]
    [InlineData("plains", 10)]
    [InlineData("desert", 20)]
    [InlineData("islands", 16)]
    [Trait("Tier", "Release")]
    public void ManySeedsHoldTheRules(string biome, int least)
    {
        var (tiles, bare) = (MixedBiomes.Tiles(biome, Profile(biome)), MixedBiomes.Tiles(biome, Dry(biome)));
        var worlds = new (int Hideouts, int Camps, int Tracks)[21];
        Parallel.For(1, 21, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var g = GeneratedWorld.Solve(tiles, seed)!;
            var was = GeneratedWorld.Solve(bare, seed)!;
            Check(g, _out, 8f);
            Assert.Equal(was.Pads, g.Pads);
            foreach (var pad in g.Pads)
            {
                foreach (var p in Disc(new Vector2(pad.Position.X, pad.Position.Z), pad.Radius))
                    Assert.Equal(was.HeightAt(p.X, p.Y), g.HeightAt(p.X, p.Y));
            }
            // A large pad's outpost stands in its tile's whole box.
            var (w, d) = tiles.SizeOf(tiles.Tiles.Select(p => p.Name).ToList().IndexOf(GeneratedWorld.PadTile), 0);
            var half = 0.5f * tiles.CellMetres * new Vector2(Math.Min(w, d), Math.Min(w, d));
            foreach (var pad in g.Pads.Where(p => p.Size == GeneratedWorld.PadSize.Large))
                Assert.DoesNotContain(g.Camps.SelectMany(Ground), p => new Rect2(new Vector2(pad.Position.X, pad.Position.Z) - half, 2f * half).Grow(80f).HasPoint(p));
            var t = g.Profile.Camps;
            foreach (var c in g.Camps)
            {
                float cut = Ground(c).Max(p => MathF.Abs(g.HeightAt(p.X, p.Y) - was.HeightAt(p.X, p.Y)));
                Assert.True(cut <= (c.Strip != null ? t.StripCut : t.CampCut) + 3f, $"{biome} {seed}: the {c.Kind} at {c.Origin} is cut {cut:0.0} m");
                float fall = was.HeightAt(c.Origin.X - (c.Front.X * 128f), c.Origin.Y - (c.Front.Y * 128f)) - was.HeightAt(c.Origin.X + (c.Front.X * 128f), c.Origin.Y + (c.Front.Y * 128f));
                Assert.True(c.Strip != null || fall > -0.5f || g.Lines?.Rail?.Nearest(c.Origin.X, c.Origin.Y, t.TrackReach) != null, $"{biome} {seed}: the camp at {c.Origin} faces {-fall:0.0} m uphill");
            }
            worlds[seed] = (g.Camps.Count(c => c.Strip != null), g.Camps.Count(c => c.Strip == null), g.Camps.Count(c => c.Strip == null && c.Plots.Count > 1));
        });
        var all = worlds.Skip(1).ToList();
        _out.WriteLine($"{biome}: of 20 worlds {all.Count(w => w.Hideouts > 0)} hold a hideout and {all.Count(w => w.Camps > 0)} a camp; "
            + $"{all.Sum(w => w.Hideouts)} hideouts ({string.Join(" ", all.Select(w => w.Hideouts))}), {all.Sum(w => w.Camps)} camps, {all.Sum(w => w.Tracks)} with a track");
        Assert.True(all.Count(w => w.Hideouts > 0) >= least, $"{all.Count(w => w.Hideouts > 0)} worlds hold a hideout");
        Assert.All(all, w => Assert.True(w.Camps > 0));
        Assert.True(biome == "islands" || all.Sum(w => w.Tracks) > 0, "no camp has a track");
    }

    /// <summary>Farms along the Plains' rail and section lines are laid round the camps and leave the hideouts' quiet ground. The
    /// roads are linked with no valley in the world. Release tier: it solves a world of its own.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void FarmsWithNoValleyKeepOffThem()
    {
        var g = MixedBiomes.Solve("plains", MixedBiomes.Farmed("rails", "section_lines") with { Camps = MixedBiomes.OpenCamps }, 13);
        Assert.Contains(g.Farms, f => f.Fields.Any());
        Assert.Contains(g.Camps, c => c.Quiet != null);
        Assert.Contains(g.Camps, c => c.Strip == null && c.Plots.Count > 1);
        Check(g, _out, 8f);
        MixedBiomes.AssertApart(g, _out, 100);
    }

    /// <summary>The desert lays a strip of its scrub's picture over the sand beside it. A camp's dirt takes none of it, on scrub
    /// either. Release tier: it solves and draws a world of its own.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheirDirtTakesNoScrubEdge()
    {
        var gz = GeneratedWorldTests.HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 2, MixedBiomes.Tiles("desert", Profile("desert")));
        var p = gz.Generated()!.Profile;
        int Material(string texture) => gz.Materials.FindIndex(m => m.TextureName == texture + ".tif");
        int dirt = Material(p.Camps.DirtTexture), edge = Material(p.Grounds.Scrub.Edge!);
        bool Edged(GameZPolygon q) => q.OverlayPasses?.Any(o => o.MaterialIndex == edge) ?? false;
        var all = gz.Meshes.SelectMany(m => m.Polygons).ToList();
        Assert.Contains(all, Edged);
        Assert.Contains(all, q => q.MaterialIndex == dirt);
        Assert.DoesNotContain(all, q => q.MaterialIndex == dirt && Edged(q));
    }

    internal static void Check(GeneratedWorld.Grid g, ITestOutputHelper output, float step)
    {
        var t = g.Profile.Camps;
        var rail = g.Lines?.Rail;
        bool farmed = g.Profile.Farms.FarmsMax > 0;
        var feet = MixedBiomes.Feet(g);
        foreach (var c in g.Camps)
        {
            string at = $"{g.Profile.Biome} {g.Seed} {c.Kind} at ({c.Origin.X:0},{c.Origin.Y:0})";
            foreach (var p in Ground(c))
            {
                string where = $"{at}: ({p.X:0},{p.Y:0})";
                int qx = (int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / GeneratedWorld.MeshMetres), qz = (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / GeneratedWorld.MeshMetres);
                Assert.True(g.GroundAt(qx, qz) is GeneratedWorld.Ground.Sand or GeneratedWorld.Ground.Scrub, $"{where} lies on {g.GroundAt(qx, qz)}");
                Assert.True(g.HeightAt(p.X, p.Y) > g.Profile.BeachTop, $"{where} lies at {g.HeightAt(p.X, p.Y):0.0} m");
                Assert.True(g.Bed(p.X, p.Y) <= 0f, $"{where} lies in a wash");
                Assert.True(g.FieldAt(qx, qz) == GeneratedWorld.Field.None, $"{where} lies in a field");
                Assert.DoesNotContain(g.Pads, pad => new Vector2(pad.Position.X, pad.Position.Z).DistanceTo(p) < 1.3f * pad.Radius);
                Assert.DoesNotContain(feet, f => f.At.DistanceTo(p) < f.Foot);
                Assert.DoesNotContain(g.Settlements, s => s.Area.HasPoint(p));
                Assert.False(rail?.Within(p.X, p.Y, rail.HalfWidth + GeneratedRail.Shoulder) ?? false, $"{where} lies on the rail");
            }
            var others = g.Objects.Except(c.Models).Select(o => (At: new Vector2(o.Position.X, o.Position.Z), o.Radius, o.Name)).ToList();
            Assert.DoesNotContain(others, o => !farmed && Ground(c).Any(p => o.At.DistanceTo(p) < o.Radius + 80f));
            foreach (var m in c.Models)
            {
                Assert.Equal(g.HeightAt(m.Position.X, m.Position.Z), m.Position.Y);
                Assert.DoesNotContain(others, o => o.At.DistanceTo(new Vector2(m.Position.X, m.Position.Z)) < o.Radius + m.Radius);
            }
            if (c.Strip is not { } strip)
            {
                // A track Link joined to a farm's lane is drawn anew, in more than one piece.
                if (c.Plots.Count == 2)
                    CheckTrack(g, c, at);
                Assert.True(c.Plots.Count > 1 || rail?.Nearest(c.Origin.X, c.Origin.Y, t.TrackReach) == null, $"{at} lies by the rail and has no track");
                Assert.DoesNotContain(g.Camps, o => o != c && o.Strip == null && o.Origin.DistanceTo(c.Origin) < t.TrackReach);
                output.WriteLine($"{at} facing ({c.Front.X:0.00},{c.Front.Y:0.00}), {(c.Plots.Count > 1 ? "a track" : "no track")}");
                continue;
            }

            // Remote: a town, the rail and a lumber camp far off, and nothing else built, no track either, in the quiet ground.
            var mid = new Vector2(strip.Middle.X, strip.Middle.Z);
            Assert.DoesNotContain(g.Settlements, s => s.Kind == GeneratedSettlements.Town && s.Area.Grow(t.HideoutKeep * 0.7f).HasPoint(c.Origin));
            Assert.DoesNotContain(others, o => c.Quiet!.Holds(o.At.X, o.At.Y));
            Assert.DoesNotContain(g.Camps, o => o.Plots.Skip(1).Any(p => c.Quiet!.Holds(p.Middle.X, p.Middle.Y)));
            Assert.DoesNotContain(g.Camps, o => o != c && o.Origin.DistanceTo(c.Origin) < (o.Strip == null ? t.HideoutKeep : t.HideoutSpacing - 500f));
            Assert.False(rail?.Within(mid.X, mid.Y, t.HideoutKeep - 200f) ?? false, $"{at}: the rail runs by it");
            Assert.DoesNotContain(others, o => strip.Outside(o.At, c.Overrun) < o.Radius);
            var (worst, rise) = GeneratedCampsTests.AssertStrip(g, strip, c.Overrun, at, step);
            output.WriteLine($"{at}: strip heading {strip.Heading:0}, grade {(strip.B.Y - strip.A.Y) / strip.Length:P2}, flat to {worst * 100f:0.0} cm, approach margin {-rise:0.0} m");
        }
    }

    // The shipped biome with Appalachia's camps on open ground.
    // The biome with no river. Down the Plains' breaks it takes the floor, the open ground most of their hideouts stand on.
    private static BiomeProfile Dry(string biome)
    {
        var p = BiomeProfile.Named(biome)!;
        return p with { Lines = p.Lines with { RiverSource = BiomeProfile.LineTune.RidgesRiver } };
    }

    private static BiomeProfile Profile(string biome)
    {
        var a = ParallelRidgesTests.Profile;
        var p = Dry(biome);
        return BiomeProfile.Parse((p with
        {
            Camps = biome == "islands" ? MixedBiomes.IslandCamps : MixedBiomes.OpenCamps,
            Farms = p.Farms with { Fringe = a.Farms.Fringe, FringeTexture = a.Farms.FringeTexture },
            Roads = a.Roads,
        }).ToJson());
    }

    private static IEnumerable<Vector2> Disc(Vector2 at, float radius)
    {
        for (float z = -radius; z <= radius; z += 16f)
        {
            for (float x = -radius; x <= radius; x += 16f)
            {
                if (new Vector2(x, z).Length() <= radius)
                    yield return at + new Vector2(x, z);
            }
        }
    }

    // Points 8 m apart on a camp's dirt, its track aside, then each building's middle and edge.
    private static IEnumerable<Vector2> Ground(GeneratedCamps.Camp c)
    {
        var b = c.Plots[0].Bounds;
        for (float z = b.Position.Y; z <= b.End.Y; z += 8f)
        {
            for (float x = b.Position.X; x <= b.End.X; x += 8f)
            {
                if (c.Plots[0].Holds(x, z))
                    yield return new Vector2(x, z);
            }
        }
        foreach (var m in c.Models)
        {
            for (int k = 0; k < 9; k++)
                yield return new Vector2(m.Position.X, m.Position.Z) + (k == 8 ? Vector2.Zero : Vector2.Right.Rotated(k * MathF.PI / 4f) * m.Radius);
        }
    }

    // A track leaves by the front and ends beside the rail, on no viaduct or tunnel, over no field, water or building.
    private static void CheckTrack(GeneratedWorld.Grid g, GeneratedCamps.Camp c, string at)
    {
        foreach (var track in c.Plots.Skip(1).Select(p => p.Road!))
        {
            var rail = g.Lines!.Rail!;
            var end = rail.Nearest(track.B.X, track.B.Y, 60f);
            Assert.True(end is { } e && e.Distance < rail.HalfWidth + GeneratedRail.Shoulder + 4f, $"{at}: its track ends at {track.B}, off the rail");
            Assert.DoesNotContain(rail.Viaducts.Concat(rail.Tunnels), s => end!.Value.Point.Along >= s.From && end.Value.Point.Along <= s.To);
            Assert.True((track.B - track.A).Normalized().Dot(c.Front) > 0.7f, $"{at}: its track leaves by a side");
            float length = track.A.DistanceTo(track.B);
            for (float d = 0f; d <= length; d += 4f)
            {
                var p = track.A.Lerp(track.B, d / length);
                Assert.True(g.LaidAt(p.X, p.Y) is GeneratedFarms.Crop.Lane or GeneratedFarms.Crop.Dirt, $"{at}: its track at {p} is {g.LaidAt(p.X, p.Y)}");
                Assert.False(g.WaterAt(p.X, p.Y) && g.Lines.Nearest(p.X, p.Y, 12f) == null, $"{at}: its track at {p} lies on water");
                Assert.DoesNotContain(g.Objects, o => new Vector2(o.Position.X, o.Position.Z).DistanceTo(p) < o.Radius);
            }
        }
    }
}
