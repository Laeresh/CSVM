using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The gravel road between the Plains' towns (<see cref="GeneratedTownRoads"/>). It runs only where a track or a road over
/// the rail does, as a tree that joins every town a track reaches. All that keeps off a track keeps off its ditches too.
/// Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedTownRoadsTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    private static readonly Lazy<GeneratedWorld.Grid[]> Worlds = new(() =>
        Enumerable.Range(1, 24).AsParallel().AsOrdered().Select(s => GeneratedWorld.Solve(Plains(), s)!).ToArray());

    /// <summary>Towns joined by tracks and by roads over the rail are joined by the town road, so on a world with no breaks all
    /// are. It holds no loop, and each of its ends stands at a town.</summary>
    [Fact]
    public void TheRoadJoinsEveryTownATrackReaches()
    {
        int whole = 0;
        foreach (var g in Worlds.Value)
        {
            int w = g.Quads + 1;
            var tracks = new HashSet<(int A, int B)>();
            for (int z = 0; z < w; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int c = (z * w) + x;
                    if (g.TrackAt(x, z - 1, 0, 1))
                        tracks.Add((c, c + 1));
                    if (g.TrackAt(x - 1, z, 1, 0))
                        tracks.Add((c, c + w));
                }
            }
            int Corner(Vector2 p) => ((int)MathF.Round((p.Y - Low(g).Y) / Q) * w) + (int)MathF.Round((p.X - Low(g).X) / Q);
            (int, int) Ends(GeneratedRoads.Road r) => (Corner(r.Line[0]), Corner(r.Line[^1]));
            var road = g.TownRoad.Select(s => (A: (s.Ez * w) + s.Ex, B: (s.Ez * w) + s.Ex + (s.AlongZ ? w : 1))).ToList();
            Assert.All(road, s => Assert.Contains(s, tracks));
            road.AddRange(g.Roads.Except(g.Streets).Where(Wide).Select(Ends));
            var (all, joined) = (Joined(tracks.Concat(g.Roads.Except(g.Streets).Select(Ends))), Joined(road));
            var towns = g.Settlements.Where(s => s.IsTown).Select(s => Corner(s.Centre)).ToList();
            foreach (int a in towns)
            {
                foreach (int b in towns.Where(b => b != a && all(a) == all(b)))
                    Assert.True(joined(a) == joined(b), $"seed {g.Seed}: no town road from corner {a} to {b}, though tracks join them");
            }
            if (g.BreaksDepth <= 0f)
            {
                Assert.True(towns.Select(joined).Distinct().Count() == 1, $"seed {g.Seed} has no breaks, and towns stand off the road");
                whole++;
            }

            var arms = road.SelectMany(s => new[] { s.A, s.B }).GroupBy(c => c).ToDictionary(c => c.Key, c => c.Count());
            Assert.All(arms.Where(a => a.Value == 1), a => Assert.Contains(a.Key, towns));
            Assert.Equal(arms.Count, road.Count + arms.Keys.Select(joined).Distinct().Count());
        }
        Assert.True(whole >= 8, $"{whole} worlds with no breaks");
    }

    /// <summary>Its ditches end at a town's lot, where the stores stand at the gravel's edge. The map, the trees and fences,
    /// and the cover read it out to its paint's edge.</summary>
    [Fact]
    public void WhatKeepsOffATrackKeepsOffTheDitches()
    {
        var g = Worlds.Value[15];
        var bare = new VegetationGround.Overlays(g.Bare(VegetationGround.OverlayReachM, 0.6f));
        var ways = new HangarFootprints(g.Ways());
        int streets = 0;
        foreach (var (ex, ez, alongZ) in g.TownRoad)
        {
            var side = alongZ ? (Qx: ex - 1, Qz: ez, Dx: 1, Dz: 0) : (Qx: ex, Qz: ez - 1, Dx: 0, Dz: 1);
            var middle = Low(g) + (new Vector2(ex + (alongZ ? 0f : 0.5f), ez + (alongZ ? 0.5f : 0f)) * Q);
            bool street = g.Settlements.Any(s => s.IsTown && s.Area.HasPoint(middle));
            streets += street ? 1 : 0;
            float half = street ? GeneratedWorld.TownStreetHalf : GeneratedWorld.TownRoadHalf;
            Assert.Equal(street ? GeneratedWorld.TownWay.Street : GeneratedWorld.TownWay.Road, g.TownRoadAt(side.Qx, side.Qz, side.Dx, side.Dz));
            var across = alongZ ? Vector2.Right : Vector2.Down;
            foreach (float d in new[] { -1f, 1f })
            {
                var (inside, outside) = (middle + (across * d * (half - 1f)), middle + (across * d * (half + 1f)));
                Assert.True(GeneratedMap.RoadDistance(g, inside.X, inside.Y) <= GeneratedWorld.TrackHalf - 0.9f, $"the map ends the road short of {inside}");
                Assert.True(GeneratedMap.RoadDistance(g, outside.X, outside.Y) >= GeneratedWorld.TrackHalf + 0.9f, $"the map's road reaches {outside}");
                Assert.True(GeneratedSettlements.TrackNear(g, inside, GeneratedWorld.TrackHalf), $"a fence may stand on the road at {inside}");
                Assert.False(GeneratedSettlements.TrackNear(g, outside, GeneratedWorld.TrackHalf), $"nothing may stand by the road at {outside}");
                Assert.True(ways.Covers(inside.X, inside.Y) && !ways.Covers(outside.X, outside.Y), $"the bushes' keep-off ends wrong by {middle}");
                Assert.True(bare.Covers(new Vector3(inside.X, g.HeightAt(inside.X, inside.Y), inside.Y)), $"cover on the road at {inside}");
            }
        }
        Assert.InRange(streets, 4, g.TownRoad.Count / 2);
    }

    /// <summary>Every building in a town has a track, the town road or a side street at its door. Each side street keeps off every
    /// wall and reaches a track, by itself or over another one. No lamp, tree or other thing stands in one.</summary>
    [Fact]
    public void EveryDoorInATownOpensOnAStreet()
    {
        int towns = 0, streets = 0;
        foreach (var g in Worlds.Value)
        {
            streets += g.Streets.Count;
            var standing = g.Objects.Concat(GeneratedSettlements.Lamps(g)).Select(o => (o.Name, At: new Vector2(o.Position.X, o.Position.Z)))
                .Concat(GeneratedTrees.Place(g).Select(t => (Name: "tree", At: new Vector2(t.At.X, t.At.Z)))).ToList();
            Assert.All(g.Streets, s => Assert.All(standing.Where(o => o.At.DistanceTo(s.Line[0]) < 200f), o =>
                Assert.True(GeneratedRoads.Distance(s.Line, o.At) > s.Half.Max(), $"seed {g.Seed}: a {o.Name} at {o.At} stands in a street")));
            foreach (var town in g.Settlements.Where(s => s.IsTown))
            {
                towns++;
                var buildings = g.Objects.Where(o => GeneratedSettlements.Lays(o.Name) && town.Area.HasPoint(new Vector2(o.Position.X, o.Position.Z))).ToList();
                Assert.All(buildings, b => Assert.True(GeneratedSettlements.TrackNear(g, GeneratedTownRoads.Door(b), GeneratedTownRoads.DoorReach),
                    $"seed {g.Seed}: no street at the door of {b.Name} at {b.Position}"));
                var walls = buildings.ConvertAll(b => GeneratedFences.Footprint(b).Grow(3f));
                var here = g.Streets.Where(s => town.Area.HasPoint(s.Line[0])).ToList();
                Assert.All(here.SelectMany(s => s.Line.Zip(s.Line.Skip(1))), s => Assert.DoesNotContain(walls, w => Enumerable.Range(0, 21).Any(k => w.HasPoint(s.First.Lerp(s.Second, k / 20f)))));
                bool OnTrack(GeneratedRoads.Road s) => s.Line.Any(p => Tracks(g, p) < 5f);
                bool Meets(GeneratedRoads.Road s, GeneratedRoads.Road o) => new[] { s.Line[0], s.Line[^1] }.Any(p => GeneratedRoads.Distance(o.Line, p) < 5f)
                    || new[] { o.Line[0], o.Line[^1] }.Any(p => GeneratedRoads.Distance(s.Line, p) < 5f);
                Assert.All(here, s => Assert.True(OnTrack(s) || here.Any(o => o != s && OnTrack(o) && Meets(s, o)), $"seed {g.Seed}: the side street at {s.Line[0]} joins nothing"));
            }
        }
        Assert.True(streets >= towns, $"{streets} side streets in {towns} towns");
    }

    // Metres from a point to the nearest survey track's middle, within its quad.
    private static float Tracks(GeneratedWorld.Grid g, Vector2 p)
    {
        var (qx, qz) = GeneratedMap.QuadOf(g, p.X, p.Y);
        var at = p - Low(g) - (new Vector2(qx, qz) * Q);
        return new (int Dx, int Dz, float D)[] { (1, 0, Q - at.X), (-1, 0, at.X), (0, 1, Q - at.Y), (0, -1, at.Y) }.Where(s => g.TrackAt(qx, qz, s.Dx, s.Dz)).Select(s => s.D).DefaultIfEmpty(float.MaxValue).Min();
    }

    // The half width a road over the rail takes as the town road.
    private static bool Wide(GeneratedRoads.Road r) => r.Half[0] == GeneratedWorld.TownRoadHalf;

    private static Vector2 Low(GeneratedWorld.Grid g) => new(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);

    // Each corner's part of the network the links make, by one of its corners.
    private static Func<int, int> Joined(IEnumerable<(int A, int B)> links)
    {
        var up = new Dictionary<int, int>();
        int Root(int c)
        {
            while (up.TryGetValue(c, out int next))
                c = next;
            return c;
        }
        foreach (var (a, b) in links)
        {
            var (ra, rb) = (Root(a), Root(b));
            if (ra != rb)
                up[Math.Max(ra, rb)] = Math.Min(ra, rb);
        }
        return Root;
    }

    private static SeamTiles Plains() => SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "plains.json")), BiomeProfile.Named("plains"));
}
