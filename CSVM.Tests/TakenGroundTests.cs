using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The record of taken ground (<see cref="TakenGround"/>), on features no shipped biome lays in one world. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class TakenGroundTests
{
    private readonly ITestOutputHelper _out;

    public TakenGroundTests(ITestOutputHelper output) => _out = output;

    /// <summary>Camps and valley farms laid again, with settlements standing where their own stood, take none of that ground.
    /// No farmstead lies in a hideout's quiet ground, and a town stays hideout_keep from each hideout.
    /// Nor do camps and roads take a survey's fields. Release tier: it lays a world's camps twice.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void CampsAndValleyFarmsKeepOffSettlements()
    {
        var g = ParallelRidgesTests.Solve(1);
        GeneratedSettlements.Settlement Stand(string kind, Vector2 at, float half) => new(kind, at, new Rect2(at, Vector2.Zero).Grow(half), Vector2.Right);
        var block = g.Farms.First(f => f.Fields.Count() > 4);
        var stands = g.Camps.Select(c => Stand(GeneratedSettlements.Farm, c.Origin, 64f))
            .Append(Stand(GeneratedSettlements.Town, g.Camps.Last(c => c.Strip != null).Origin, 128f))
            .Append(Stand(GeneratedSettlements.Farm, block.Fields.First().Middle, 64f)).ToList();
        g.Taken.Places.Clear();
        g.Taken.Kept.Clear();
        g.Taken.Crossed.Clear();
        g.Taken.Places.AddRange(stands.Cast<TakenGround.IPlace>());

        var camps = GeneratedCamps.Lay(g, new List<GeneratedWorld.PlacedObject>());
        var farms = GeneratedFarms.Lay(g, new List<GeneratedWorld.PlacedObject>());
        _out.WriteLine($"{string.Join("/", camps.Select(c => c.Kind))}, {farms.Count} farm blocks");
        Assert.Contains(camps, c => c.Strip == null);
        Assert.Contains(camps, c => c.Strip != null);
        Assert.NotEmpty(farms);
        var found = new List<string>();
        foreach (var s in stands)
        {
            string at = $"the {s.Kind} at {s.Centre}";
            var ground = MixedBiomes.Lattice(s.Area, 8f).ToList();
            foreach (var c in camps)
            {
                if (c.Bounds.Intersects(s.Area) || ground.Any(p => c.Plots.Any(k => k.Holds(p.X, p.Y))))
                    found.Add($"a {c.Kind} on {at}");
                if (c.Quiet is { } quiet && (s.IsTown ? s.Distance(c.Origin) < g.Profile.Camps.HideoutKeep : ground.Any(p => quiet.Holds(p.X, p.Y))))
                    found.Add($"a {c.Kind} near {at}");
            }
            // The fields' ground is read every 16 m, so a drawn corner may stand a little nearer than the clearance.
            if (farms.Any(f => f.Plots.Any(p => p.Corners.Any(c => s.Distance(c) < g.Profile.Farms.TownKeep - 16f))))
                found.Add($"a farm by {at}");
        }
        Assert.True(found.Count == 0, string.Join("; ", found));
        CampsAndRoadsKeepOffSurveyFields(g);
    }

    /// <summary>A section-line belt keeps off a kept plot, a lane and a place that is no settlement of its grid.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void BeltsKeepOffPlotsAndPlaces()
    {
        var g = MixedBiomes.Solve("plains", BiomeProfile.Named("plains")!, 1);
        List<Vector2> Trees() => GeneratedTrees.Place(g).Select(t => new Vector2(t.At.X, t.At.Z)).ToList();
        // A farmstead's own trees stand by its yard, and keep to it.
        var before = Trees().Where(p => g.Farmsteads.All(f => !f.Area.Grow(160f).HasPoint(p * f.Frame))).ToList();
        var boxes = new[] { 0, 400, 800 }.Select(k => new Rect2(before[k], Vector2.Zero).Grow(60f)).ToArray();
        g.Taken.Kept.Add(MixedBiomes.Plot(boxes[0], GeneratedFarms.Crop.Corn));
        g.Taken.Crossed.Add(MixedBiomes.Plot(boxes[1], GeneratedFarms.Crop.Lane));
        g.Taken.Places.Add(new GeneratedSettlements.Settlement(GeneratedSettlements.Works, boxes[2].GetCenter(), boxes[2], Vector2.Right));
        var after = Trees();
        Assert.NotEmpty(after);
        Assert.All(boxes, b => Assert.True(!after.Any(b.HasPoint), $"a belt stands on {b}"));
    }

    /// <summary>A place is near by its built ground, and a point inside it at any clearance. The place left out is not asked.</summary>
    [Fact]
    public void APlaceIsNearWithinTheAskersClearance()
    {
        var taken = new TakenGround();
        TakenGround.IPlace farm = new GeneratedSettlements.Settlement(GeneratedSettlements.Farm, Vector2.Zero, new Rect2(-64f, -64f, 128f, 128f), Vector2.Right);
        taken.Places.Add(farm);
        Assert.True(taken.Near(Vector2.Zero, 0f));
        Assert.False(taken.Near(new Vector2(70f, 0f), 6f));
        Assert.True(taken.Near(new Vector2(70f, 0f), 7f));
        Assert.False(taken.Near(new Vector2(67f, 68f), 5f));
        Assert.False(taken.Near(Vector2.Zero, 10f, farm));
    }

    // Camps and roads laid again, with survey fields standing where their own stood, take none of those fields.
    private void CampsAndRoadsKeepOffSurveyFields(GeneratedWorld.Grid g)
    {
        g.Taken.Places.Clear();
        var (camps, farms) = (g.Camps.ToList(), g.Farms.Where(f => f.Fields.Any()).ToList());
        var road = GeneratedCamps.Link(g, camps, farms).Towns.First(t => t.Plots.Count > 4);
        var fields = camps.Select(c => c.Origin).Append(road.Plots[road.Plots.Count / 2].Middle)
            .Select(at => MixedBiomes.Plot(new Rect2(at, Vector2.Zero).Grow(64f), GeneratedFarms.Crop.Corn)).ToList();
        fields.ForEach(g.Taken.Survey.Add);

        var again = GeneratedCamps.Lay(g, new List<GeneratedWorld.PlacedObject>());
        Assert.NotEmpty(again);
        var plots = again.SelectMany(c => c.Plots).Concat(GeneratedCamps.Link(g, camps, farms).Towns.SelectMany(t => t.Plots)).ToList();
        _out.WriteLine($"{again.Count} camps, {plots.Count} plots");
        Assert.DoesNotContain(plots, p => fields.Any(f => GeneratedFarms.Overlap(p, f)));
    }
}
