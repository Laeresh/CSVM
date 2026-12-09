using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Lumber camps and pirate hideouts with their landing strips (<see cref="GeneratedCamps"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedCampsTests
{
    private static readonly Lazy<GeneratedWorld.Grid> One = ParallelRidgesTests.SeedOne;

    private readonly ITestOutputHelper _out;

    public GeneratedCampsTests(ITestOutputHelper output) => _out = output;

    /// <summary>Seed 1 lays its hideouts and camps by the rules. Each strip is flat, clear and open at both ends. Every camp
    /// keeps off the other settlements, the fields and the water. Each hideout is a pirate base a valley lane reaches.</summary>
    [Fact]
    public void SeedOneHoldsTheRules() => Check(One.Value, _out, 4f);

    /// <summary>A strike on a hideout launches its reserve from the strip. Each reserve plane starts on the centre line nosed
    /// toward the take-off end, and its scripted run leaves the ground over the strip. The rest of the sortie is as with a
    /// strip-less site, and a strike on a town is unchanged.</summary>
    [Fact]
    public void HideoutStrikeReserveTakesOffFromItsStrip()
    {
        var g = One.Value;
        var sites = GeneratedSites.From(g);
        Assert.Equal(g.Camps.Count(c => c.Strip != null), sites.Settlements.Count(s => s.Strip != null));
        Assert.All(sites.Settlements.Where(s => s.Strip != null), s => Assert.Equal(GeneratedSettlements.Base, s.Kind));
        var bare = sites.WithSettlements(sites.Settlements.Select(s => s with { Strip = null }));
        var strike = new Contract(0, JobType.Strike, EmployerKind.Broker, 5, 0, 0, 0, 1);
        int hideouts = 0, towns = 0;
        foreach (var c in Enumerable.Range(1, 80).Select(s => strike with { Seed = (ulong)s }))
        {
            if (MissionGenerator.SettlementFor(c, sites) is not { } site)
                continue;
            var spec = CareerSorties.Generate(g.Profile.Chapter, c, sites, 1)!;
            var plain = CareerSorties.Generate(g.Profile.Chapter, c, bare, 1)!;
            Assert.Equal(plain.Targets, spec.Targets);
            Assert.Equal(plain.Enemies.Where(e => e.Wave != EnemyWave.Reserve), spec.Enemies.Where(e => e.Wave != EnemyWave.Reserve));
            if (site.Strip is not { } strip)
            {
                Assert.Equal(plain.Enemies, spec.Enemies);
                towns++;
                continue;
            }

            hideouts++;
            var across = new Vector2(-strip.Along.Y, strip.Along.X);
            var reserve = spec.Enemies.Where(e => e.Wave == EnemyWave.Reserve).ToList();
            Assert.NotEmpty(reserve);
            Assert.Equal(reserve, GeneratedSites.Lift(spec, g).Enemies.Where(e => e.Wave == EnemyWave.Reserve));
            foreach (var e in reserve)
            {
                string at = $"contract {c.Seed}: a reserve plane at ({e.Position.X:0},{e.Position.Z:0})";
                var p = new Vector2(e.Position.X, e.Position.Z);
                Assert.True(strip.Outside(p, 0f) < 0f && MathF.Abs((p - new Vector2(strip.A.X, strip.A.Z)).Dot(across)) < 0.01f, $"{at} is off the strip's centre line");
                Assert.Equal(strip.PlaneAt(p), e.Position.Y, 0.01f);
                float yaw = Mathf.DegToRad(e.HeadingDeg);
                Assert.True(new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw)).Dot(strip.Along) > 0.999f, $"{at} is not nosed along the strip");

                // The scripted run: on the ground only over the strip, handed over climbing.
                var run = new PathFollower(e.TakeOff!.Prepend(e.Position).ToList(), e.Position, yaw) { Frozen = false };
                for (int k = 0; k < 60 * 120 && run.Following; k++)
                {
                    run.Step(1f / 60f);
                    var q = new Vector2(run.Position.X, run.Position.Z);
                    if (run.Position.Y - strip.PlaneAt(q) < 1f)
                        Assert.True(strip.Outside(q, 0f) < 0f, $"{at}: rolls off the strip at ({q.X:0},{q.Y:0})");
                }
                Assert.False(run.Following, $"{at}: the run never ends");
                Assert.True(run.Position.Y - strip.B.Y > 20f && run.Speed > 2f * PathFollower.TaxiSpeed, $"{at}: handed over {run.Position.Y - strip.B.Y:0} m up at {run.Speed:0} m/s");
            }
            _out.WriteLine($"contract {c.Seed}: {reserve.Count} reserve plane(s) on the strip, delays {string.Join("/", reserve.Select(e => e.TakeOffDelay))} s");
        }
        Assert.True(hideouts > 0 && towns > 0, $"{hideouts} hideout and {towns} town strikes");
    }

    /// <summary>Every coal town on seed 1 has a road joining the lane network in a flared T. One runs on as its main street
    /// between its house rows. One crosses the rail at a level crossing. Every lumber camp's track joins it, the one whose
    /// track ended just short of a lane included.</summary>
    [Fact]
    public void SeedOneLinksEveryTownAndCamp()
    {
        var g = One.Value;
        Assert.True(TownRoads(g, _out) > 0, "seed 1 lays no level crossing");
        Assert.All(g.Camps.Where(c => c.Strip == null), c => Assert.True(c.Plots.Count > 2, $"the lumber camp at ({c.Origin.X:0},{c.Origin.Y:0}) keeps its unjoined track"));
    }

    /// <summary>Every coal town on seed 12 has a road joining the lane network in a flared T, one running on between its
    /// house rows.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void SeedTwelveLinksEveryTown() => TownRoads(ParallelRidgesTests.Solve(12), _out);

    /// <summary>The desert, the islands and the Plains lay none.</summary>
    [Fact]
    public void OtherBiomesLayNone()
    {
        foreach (string biome in new[] { "desert", "islands", "plains" })
            Assert.Equal(0, BiomeProfile.Named(biome)!.Camps.CampsMax + BiomeProfile.Named(biome)!.Camps.HideoutsMax);
        Assert.Empty(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.Camps);
    }

    /// <summary>Seeds 1 to 40 hold the rules, sampled more coarsely, each with its hideouts in the profile's range. A second
    /// solve of two of them lays the same camps.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void CampsHoldOverSeeds()
    {
        var counts = new List<string>();
        foreach (int seed in Enumerable.Range(1, 40))
        {
            var g = ParallelRidgesTests.Solve(seed);
            Check(g, _out, 8f);
            counts.Add($"{g.Camps.Count(c => c.Kind == GeneratedCamps.Hideout)}/{g.Camps.Count(c => c.Kind == GeneratedCamps.Lumber)} of {g.CutOvers?.Count ?? 0}");
            if (seed <= 2)
            {
                var again = ParallelRidgesTests.Solve(seed);
                Assert.Equal(g.Camps.SelectMany(c => c.Models), again.Camps.SelectMany(c => c.Models));
                Assert.Equal(g.Camps.SelectMany(c => c.Plots).SelectMany(p => p.Corners), again.Camps.SelectMany(c => c.Plots).SelectMany(p => p.Corners));
            }
        }
        _out.WriteLine($"hideouts/camps per seed: {string.Join(", ", counts)}");
    }

    // Each coal town's road: its mouth widens onto another block's lane or a camp's road, and none stands on a building. At
    // least one runs in a street. Each road piece over the rail's bed runs square to the rail, off a siding, on ground at
    // the formation's level. Returns the crossings.
    private static int TownRoads(GeneratedWorld.Grid g, ITestOutputHelper output)
    {
        var rail = g.Lines!.Rail!;
        float w = 0.5f * g.Profile.Roads.Width;
        Assert.NotEmpty(g.CoalTowns);
        int streets = 0;
        foreach (var town in g.CoalTowns)
        {
            string at = $"seed {g.Seed} coal town at ({town.Origin.X:0},{town.Origin.Y:0})";
            var road = g.Farms.FirstOrDefault(f => f.Origin == town.Origin && f.Yard == null && f.Plots.Count > 0);
            Assert.True(road != null, $"{at} has no road");
            var others = g.Farms.Where(f => f != road).SelectMany(f => f.Plots).Concat(g.Camps.SelectMany(c => c.Plots))
                .Where(p => p.Crop == GeneratedFarms.Crop.Lane).ToList();
            Assert.Contains(road.Plots, q => MathF.Max(q.Road!.HalfA, q.Road.HalfB) > w + 1f);
            var mouth = road.Plots.MaxBy(q => MathF.Max(q.Road!.HalfA, q.Road.HalfB))!.Road!;
            Assert.True(others.Any(o => o.Holds(mouth.A.X, mouth.A.Y) || o.Holds(mouth.B.X, mouth.B.Y)), $"{at}: its road's flared mouth meets no lane");
            output.WriteLine($"{at}: road of {road.Plots.Count} pieces, {road.Plots.Sum(q => q.Road!.A.DistanceTo(q.Road.B)):0} m");

            // No road's middle or edge, read every 2 m, stands on a building. A piece whose middle has a house above it and
            // one below it, or the first row above and none below, runs in a street.
            Vector2 Frame(Vector2 p) => new((p - town.Origin).Dot(town.Along), (p - town.Origin).Dot(town.Up));
            foreach (var q in road.Plots.Select(q => q.Road!))
            {
                for (float s = 0f; s <= 1f; s += 2f / MathF.Max(q.A.DistanceTo(q.B), 2f))
                {
                    var c = q.A.Lerp(q.B, s);
                    var side = q.SideA.Lerp(q.SideB, s);
                    foreach (var p in new[] { c, c + side, c - side })
                        Assert.DoesNotContain(g.CoalTowns, t => t.Footprints.Any(f => f.HasPoint(new Vector2((p - t.Origin).Dot(t.Along), (p - t.Origin).Dot(t.Up)))));
                }
            }
            bool Beside(IReadOnlyList<Rect2> row, Vector2 m, bool above) => row.Any(f => f.Position.X <= m.X && f.End.X >= m.X && (above ? f.Position.Y > m.Y : f.End.Y < m.Y));
            int street = road.Plots.Select(q => Frame(q.Middle))
                .Count(m => Enumerable.Range(0, town.Rows.Count).Any(r => Beside(town.Rows[r], m, true) && (r == 0 ? !town.Rows.Any(row => Beside(row, m, false)) : Beside(town.Rows[r - 1], m, false))));
            if (street > 0)
                streets++;
            output.WriteLine($"{at}: {street} of its road's pieces run in a street between its buildings");
        }
        Assert.True(streets > 0, $"seed {g.Seed}: no town's road runs in a street");
        int crossings = 0;
        // The roads Link lays: each town's, and each joined camp's.
        var pieces = g.Farms.Where(f => f.Yard == null && g.CoalTowns.Any(t => t.Origin == f.Origin)).SelectMany(f => f.Plots)
            .Concat(g.Camps.Where(c => c.Plots.Count > 2).SelectMany(c => c.Plots)).Where(q => q.Road != null);
        foreach (var q in pieces.Where(q => q.Corners.Append(q.Middle).Any(c => rail.OnBed(c.X, c.Y))))
        {
            string at = $"seed {g.Seed}: a road piece at ({q.Middle.X:0},{q.Middle.Y:0}) touching the rail's bed";
            var found = rail.Nearest(q.Middle.X, q.Middle.Y, 30f);
            Assert.True(found != null, $"{at} lies off the rail's line");
            var near = found.Value;
            Assert.True(MathF.Abs(q.Road!.Dir.Dot(near.Point.Direction)) < 0.1f, $"{at} meets it at a slant");
            Assert.True(rail.SidingAt(near.Point.Along, 1f) == null && rail.SidingAt(near.Point.Along, -1f) == null, $"{at} crosses a siding");
            if (!rail.OnBed(q.Middle.X, q.Middle.Y))
                continue;
            Assert.True(MathF.Abs(g.HeightAt(q.Middle.X, q.Middle.Y) - near.Point.Water) <= 1f, $"{at} lies off the formation's level");
            output.WriteLine($"seed {g.Seed}: level crossing piece at ({q.Middle.X:0},{q.Middle.Y:0})");
            crossings++;
        }
        return crossings;
    }

    private static void Check(GeneratedWorld.Grid g, ITestOutputHelper output, float step)
    {
        var t = g.Profile.Camps;
        var lines = g.Lines!;
        var forest = ForestCover.Of(g)!;
        var hideouts = g.Camps.Where(c => c.Kind == GeneratedCamps.Hideout).ToList();
        var camps = g.Camps.Where(c => c.Kind == GeneratedCamps.Lumber).ToList();
        Assert.InRange(hideouts.Count, t.HideoutsMin, t.HideoutsMax);
        Assert.InRange(camps.Count, 0, t.CampsMax);
        var sites = GeneratedSites.From(g);
        var floors = GeneratedSites.ValleyPaths(g).Floors;
        bool Rock(Vector2 p) => g.RockAt(p.X, p.Y) || (g.Face?.RockAt(p.X, p.Y) ?? false);
        foreach (var camp in g.Camps)
        {
            string at = $"seed {g.Seed} {camp.Kind} at ({camp.Origin.X:0},{camp.Origin.Y:0})";
            Assert.Equal(GeneratedModels.Complexes[camp.Kind].Length, camp.Models.Count);
            foreach (var m in camp.Models)
            {
                var p = new Vector2(m.Position.X, m.Position.Z);
                Assert.Equal(g.HeightAt(p.X, p.Y), m.Position.Y);
                Assert.False(g.WaterAt(p.X, p.Y) || lines.OnBed(p.X, p.Y) || Rock(p), $"{at}: {m.Name} stands on water, a bed or rock");
                Assert.False(g.PlotAt(p.X, p.Y) is { Field: true }, $"{at}: {m.Name} stands in a field");
                Assert.Equal(0f, forest.DensityAt(p.X, p.Y));
            }
            // No camp overlaps a coal town or another camp.
            Assert.DoesNotContain(g.CoalTowns, town => town.Bounds.Intersects(camp.Bounds));
            Assert.DoesNotContain(g.Camps, other => other != camp && other.Bounds.Intersects(camp.Bounds));
            Assert.Contains(sites.Settlements, s => new Vector2(s.Position.X - camp.Bounds.GetCenter().X, s.Position.Z - camp.Bounds.GetCenter().Y).Length() < 1f
                && s.Kind == (camp.Kind == GeneratedCamps.Hideout ? GeneratedSettlements.Base : GeneratedSettlements.Town));
            if (camp.Strip is not { } strip)
                continue;

            // A hideout lies remote: no farm plot or camp track in its quiet ground, no coal town or lumber camp in sight.
            var quiet = camp.Quiet!;
            Assert.True(quiet.Holds(strip.Middle.X, strip.Middle.Z) && camp.Models.All(m => quiet.Holds(m.Position.X, m.Position.Z)), $"{at}: its quiet ground misses it");
            foreach (var plot in g.Farms.SelectMany(f => f.Plots).Where(p => !camp.Plots.Contains(p)))
                Assert.False(plot.Corners.Append(plot.Middle).Any(q => quiet.Holds(q.X, q.Y)), $"{at}: a {plot.Crop} plot at ({plot.Middle.X:0},{plot.Middle.Y:0}) lies in its quiet ground");
            Assert.DoesNotContain(g.CoalTowns, town => town.Distance(camp.Origin) < t.HideoutKeep);
            Assert.DoesNotContain(camps, c => c.Origin.DistanceTo(camp.Origin) < t.HideoutKeep);

            // The strip: its size, its grade, and flat to a few centimetres on the drawn ground between the samples.
            Assert.Equal(t.StripLength, strip.Length, 0.1f);
            Assert.Equal(t.StripWidth, strip.Width);
            Assert.True(MathF.Abs(strip.B.Y - strip.A.Y) / strip.Length <= t.StripGrade + 1e-4f, $"{at}: the strip's grade");
            var along = strip.Along;
            var across = new Vector2(-along.Y, along.X);
            var a = new Vector2(strip.A.X, strip.A.Z);
            float worst = 0f;
            for (float u = 0f; u <= strip.Length; u += step * 0.37f)
            {
                for (float v = -0.5f * strip.Width; v <= 0.5f * strip.Width; v += step * 0.41f)
                {
                    var p = a + (along * u) + (across * v);
                    worst = Math.Max(worst, MathF.Abs(g.HeightAt(p.X, p.Y) - strip.PlaneAt(p)));
                    string where = $"{at}: the strip at ({p.X:0},{p.Y:0})";
                    Assert.False(g.WaterAt(p.X, p.Y) || lines.OnBed(p.X, p.Y) || lines.Near(p.X, p.Y, 0f), $"{where} lies on water or a line");
                    Assert.False(Rock(p) || g.PadAt(p.X, p.Y), $"{where} lies on rock or a pad");
                    Assert.True(g.PlotAt(p.X, p.Y) is { Crop: GeneratedFarms.Crop.Dirt }, $"{where} is not dirt");
                    Assert.DoesNotContain(g.CoalTowns, town => town.Distance(p) < 1f);
                }
            }
            Assert.True(worst <= 0.03f, $"{at}: the strip stands {worst:0.000} m off its plane");

            // Planes park on flat open ground off the strip and its buildings.
            var park = new Vector2(strip.Parking.X, strip.Parking.Z);
            Assert.Equal(strip.PlaneAt(park), strip.Parking.Y, 0.05f);
            Assert.InRange(strip.Outside(park, 0f), 5f, 60f);
            // A reach is a half diagonal, so the wide shelter's own reaches past its front, where the planes stand.
            Assert.DoesNotContain(g.Objects, o => o.Name != "plane_shelter" && new Vector2(o.Position.X - park.X, o.Position.Z - park.Y).Length() < o.Radius + 5f);
            Assert.Contains(camp.Models, o => o.Name == "plane_shelter" && new Vector2(o.Position.X - park.X, o.Position.Z - park.Y).Length() < 30f);

            // No tree stands between the parking and the strip, the way a plane taxis out.
            var onto = a + (along * Math.Clamp((park - a).Dot(along), 0f, strip.Length));
            for (float s = 0f; s <= 1f; s += 0.05f)
            {
                var p = park.Lerp(onto, s);
                Assert.True(forest.DensityAt(p.X, p.Y) == 0f, $"{at}: a tree at ({p.X:0},{p.Y:0}) on the taxi way");
            }

            // Clear of forest and every model past both ends' departure runs, and open to a shallow approach out to its reach.
            Assert.True(camp.Overrun >= t.DepartureMetres && camp.Overrun >= t.StripOverrun);
            for (float u = -camp.Overrun; u <= strip.Length + camp.Overrun; u += step)
            {
                for (float v = -0.5f * strip.Width; v <= 0.5f * strip.Width; v += step)
                {
                    var p = a + (along * u) + (across * v);
                    Assert.True(forest.DensityAt(p.X, p.Y) == 0f, $"{at}: a tree at ({p.X:0},{p.Y:0}) on the strip or its overrun");
                    Assert.DoesNotContain(g.Objects, o => new Vector2(o.Position.X - p.X, o.Position.Z - p.Y).Length() < o.Radius);
                }
            }
            float rise = 0f;
            foreach (var (end, dir, top) in new[] { (a, -along, strip.A.Y), (new Vector2(strip.B.X, strip.B.Z), along, strip.B.Y) })
            {
                for (float s = 0f; s <= camp.Overrun + t.ApproachMetres; s += step)
                {
                    foreach (float v in new[] { -0.5f * strip.Width, 0f, 0.5f * strip.Width })
                    {
                        var p = end + (dir * s) + (across * v);
                        float over = g.HeightAt(p.X, p.Y) - top - (s * t.ApproachSlope);
                        rise = Math.Max(rise, over);
                        Assert.True(over <= 0.1f, $"{at}: ground at ({p.X:0},{p.Y:0}) stands {over:0.0} m over the approach");
                    }
                }
            }
            // A valley lane runs up the hideout's valley. A patrol route takes only a window's longest joined lanes, so it is
            // reported, not held.
            var mid = new Vector2(strip.Middle.X, strip.Middle.Z);
            float lane = floors.SelectMany(f => f).Min(q => q.DistanceTo(mid));
            Assert.True(lane < 400f, $"{at}: the nearest valley lane point lies {lane:0} m off");
            float route = sites.Routes.SelectMany(r => r.Points).Min(q => new Vector2(q.X - mid.X, q.Z - mid.Y).Length());
            output.WriteLine($"{at}: strip ({strip.A.X:0},{strip.A.Y:0.0},{strip.A.Z:0}) to ({strip.B.X:0},{strip.B.Y:0.0},{strip.B.Z:0}), "
                + $"heading {strip.Heading:0}, grade {(strip.B.Y - strip.A.Y) / strip.Length:P2}, flat to {worst * 100f:0.0} cm, approach margin {-rise:0.0} m, lane {lane:0} m, patrol route {route:0} m");
        }
        foreach (var camp in camps)
        {
            var track = camp.Plots.Skip(1).FirstOrDefault();
            Assert.True(track != null, $"seed {g.Seed} lumber camp at ({camp.Origin.X:0},{camp.Origin.Y:0}) has no track");
            // No field lies on the track: the farms kept off it.
            var (t0, t1) = ((track.Corners[0] + track.Corners[3]) / 2f, (track.Corners[1] + track.Corners[2]) / 2f);
            for (float s = 0f; s <= 1f; s += 0.02f)
                Assert.False(g.PlotAt(t0.Lerp(t1, s).X, t0.Lerp(t1, s).Y) is { Field: true }, $"seed {g.Seed}: a field on the track at ({t0.Lerp(t1, s).X:0},{t0.Lerp(t1, s).Y:0})");
            output.WriteLine($"seed {g.Seed} {camp.Kind} at ({camp.Origin.X:0},{camp.Models[0].Position.Y:0},{camp.Origin.Y:0}) facing ({camp.Front.X:0.00},{camp.Front.Y:0.00}) below cut-over ({camp.Cut?.Centre.X:0},{camp.Cut?.Centre.Y:0}), "
                + (track != null ? $"track {(track.Corners[0] - track.Corners[1]).Length():0} m" : "no track"));
        }
    }
}
