using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>A storm's lightning (<see cref="Lightning"/>): its seeded flash times, its rate, the shape of a flash's light
/// and the limits that keep it soft. The bolt's shape is here too.</summary>
[Trait("Tier", "Quick")]
public class LightningTests
{
    private const float Frame = 1f / 60f;

    /// <summary>One seed gives one run of flashes, light for light, and another seed gives another.</summary>
    [Fact]
    public void ASeedRepeatsItsFlashes()
    {
        var (first, light, _) = Run(4f, 1, 600f, calm: false);
        var (again, lightAgain, _) = Run(4f, 1, 600f, calm: false);
        Assert.NotEmpty(first);
        Assert.Equal(first, again);
        Assert.Equal(light, lightAgain);
        Assert.NotEqual(first, Run(4f, 2, 600f, calm: false).Flashes);
    }

    /// <summary>Over two hours the strikes come at the record's rate, a calm lightning's at half of it. The gaps are
    /// uneven, and the first strike comes within the first mean gap.</summary>
    [Theory]
    [InlineData(8f, false)]
    [InlineData(1.5f, false)]
    [InlineData(8f, true)]
    public void TheMeanRateIsTheRecords(float perMinute, bool calm)
    {
        var flashes = Run(perMinute, 7, 7200f, calm).Flashes.Where(f => !f.Follows).ToList();
        float rate = calm ? perMinute / 2f : perMinute;
        Assert.InRange(flashes.Count / 120f, rate * 0.9f, rate * 1.1f);
        var gaps = flashes.Zip(flashes.Skip(1), (a, b) => b.Time - a.Time).ToList();
        Assert.True(gaps.Max() > gaps.Min() * 2f);
        Assert.InRange(flashes[0].Time, 0f, 60f / perMinute);
    }

    /// <summary>A step returns the flash that began in it, timed on the lightning's own clock, and holds it as the last.</summary>
    [Fact]
    public void AStepPublishesItsFlash()
    {
        var lightning = new Lightning(4f, new Random(3));
        Assert.Null(lightning.Last);
        Lightning.Flash? begun = null;
        while (begun == null)
        {
            Assert.Equal(0f, lightning.Intensity);
            begun = lightning.Step(Frame, calm: false);
        }

        var flash = begun.Value;
        Assert.Equal(flash, lightning.Last);
        Assert.InRange(flash.Time, lightning.Time - Frame, lightning.Time);
        Assert.InRange(flash.Strength, 0.5f, Lightning.PeakCap);
        Assert.InRange(flash.Distance, Lightning.NearM, Lightning.FarM);
        Assert.InRange(flash.Duration, 0.1f, 1.5f);
        Assert.Null(lightning.Step(Frame, calm: false));
    }

    /// <summary>A strike holds up to three flashes, each beginning close after the one before and beside it, and some
    /// overlap. Each has its own light, and the brightest is the lightning's.</summary>
    [Fact]
    public void AStrikesFlashesOverlap()
    {
        var lightning = new Lightning(8f, new Random(9));
        var flashes = new List<Lightning.Flash>();
        int together = 0;
        float before = 0f;
        for (int i = 0; i < 3600f / Frame; i++)
        {
            if (lightning.Step(Frame, calm: false) is { } flash)
                flashes.Add(flash);
            var lit = flashes.TakeLast(Lightning.MaxFlashes).Select(lightning.LightOf).OfType<float>().ToList();
            Assert.Equal(lit.DefaultIfEmpty(0f).Max(), lightning.Intensity);
            Assert.True(lightning.Intensity <= Lightning.PeakCap && lightning.Intensity - before <= Lightning.PeakCap * 0.5f);
            together += lit.Count(l => l > 0f) > 1 ? 1 : 0;
            before = lightning.Intensity;
        }

        Assert.True(together > 100);
        int run = 1, longest = 1;
        foreach (var (a, b) in flashes.Zip(flashes.Skip(1)))
        {
            run = b.Follows ? run + 1 : 1;
            longest = Math.Max(longest, run);
            if (!b.Follows)
                continue;
            Assert.InRange(b.Time - a.Time, Frame, Lightning.FollowSeconds + 0.001f);
            Assert.InRange(MathF.Abs(b.Bearing - a.Bearing), 0f, 0.5f);
            Assert.InRange(b.Distance, Lightning.NearM, Lightning.FarM);
        }

        Assert.Equal(Lightning.MaxFlashes, longest);
    }

    /// <summary>Reduce Flashing switched on in the middle of a strike ends it: the next flash keeps the calm gap.</summary>
    [Fact]
    public void CalmEndsARunningStrike()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var lightning = new Lightning(8f, new Random(seed));
            Lightning.Flash? first = null, next = null;
            while (first == null)
                first = lightning.Step(Frame, calm: false);
            while (next == null)
                next = lightning.Step(Frame, calm: true);
            Assert.False(next.Value.Follows);
            Assert.True(next.Value.Time - first.Value.Time >= Lightning.MinGapSeconds - 0.001f);
        }
    }

    /// <summary>In a calm lightning the light never passes the cap and climbs at most half the cap in a frame. A flash peaks
    /// at most three times and is dark again within its length. Two flashes stand two seconds apart at any rate.</summary>
    [Theory]
    [InlineData(4f)]
    [InlineData(240f)]
    public void AFlashStaysSoft(float perMinute)
    {
        var (flashes, light, times) = Run(perMinute, 11, 1200f, calm: true);
        Assert.InRange(light.Max(), 0.5f, Lightning.PeakCap);
        Assert.True(light.Zip(light.Skip(1), (a, b) => b - a).Max() <= Lightning.PeakCap * 0.5f);
        Assert.All(flashes.Zip(flashes.Skip(1), (a, b) => b.Time - a.Time), gap => Assert.True(gap >= Lightning.MinGapSeconds - 0.001f));
        foreach (var flash in flashes.Take(200))
        {
            // The samples from the flash's start to two frames past its length.
            int from = times.FindIndex(t => t >= flash.Time);
            int until = times.FindIndex(from, t => t > flash.Time + flash.Duration + (2f * Frame));
            int peaks = 0;
            for (int i = from; i < until; i++)
                peaks += light[i] > light[i - 1] && light[i] >= light[i + 1] ? 1 : 0;
            Assert.InRange(peaks, 1, Lightning.MaxStrokes);
            Assert.Equal(0f, light[until]);
        }
    }

    /// <summary>A stroke is dark before it begins, at its peak once risen, and under a tenth of it a quarter second on.</summary>
    [Fact]
    public void AStrokeRisesThenDecays()
    {
        Assert.Equal(0f, Lightning.Stroke(0f, 1f, 0.06f));
        Assert.InRange(Lightning.Stroke(Lightning.RiseSeconds * 0.5f, 1f, 0.06f), 0.45f, 0.55f);
        Assert.Equal(0.8f, Lightning.Stroke(Lightning.RiseSeconds, 0.8f, 0.06f), 3);
        Assert.True(Lightning.Stroke(0.25f, 1f, 0.09f) < 0.12f);
    }

    /// <summary>A bolt is its flash's shape: the same flash gives the same channels and another flash gives others.
    /// The main channel runs from the origin down the drop handed in. Each fork leaves an earlier channel, descends
    /// and ends in the air. No point strays past the spread or below the foot.</summary>
    [Fact]
    public void ABoltIsItsFlashesShape()
    {
        var flashes = Run(4f, 5, 3600f, calm: false).Flashes;
        Assert.True(flashes.Count > 100);
        foreach (var flash in flashes)
        {
            float drop = 300f + (flash.Distance % 1700f);
            var bolt = Lightning.Bolt(flash, drop);
            var again = Lightning.Bolt(flash, drop);
            Assert.Equal(bolt.Select(c => c.Light), again.Select(c => c.Light));
            Assert.Equal(bolt.SelectMany(c => c.Points), again.SelectMany(c => c.Points));

            var main = bolt[0].Points;
            Assert.Equal(Vector3.Zero, main[0]);
            Assert.Equal(-drop, main[^1].Y, 3);
            Assert.Equal(1f, bolt[0].Light);
            Assert.InRange(bolt.Count, 3, 9);
            for (int i = 1; i < bolt.Count; i++)
            {
                var fork = bolt[i];
                Assert.Contains(fork.Points[0], bolt.Take(i).SelectMany(c => c.Points));
                Assert.InRange(fork.Light, 0.2f, 0.6f);
                Assert.True(fork.Points[^1].Y > -drop + 1f);
            }

            foreach (var channel in bolt)
            {
                Assert.All(channel.Points.Zip(channel.Points.Skip(1), (a, b) => b.Y - a.Y), fall => Assert.True(fall < 0f));
                Assert.All(channel.Points, p => Assert.InRange(MathF.Sqrt((p.X * p.X) + (p.Z * p.Z)), 0f, Lightning.BoltSpread * drop * 1.0001f));
            }
        }

        Assert.NotEqual(Lightning.Bolt(flashes[0], 1000f)[0].Points, Lightning.Bolt(flashes[1], 1000f)[0].Points);
    }

    // A run of frames: its flashes, and each frame's light beside the lightning's clock.
    private static (List<Lightning.Flash> Flashes, List<float> Light, List<float> Times) Run(float perMinute, int seed, float seconds, bool calm)
    {
        var lightning = new Lightning(perMinute, new Random(seed));
        var flashes = new List<Lightning.Flash>();
        var (light, times) = (new List<float> { 0f }, new List<float> { 0f });
        for (int i = 0; i < seconds / Frame; i++)
        {
            if (lightning.Step(Frame, calm) is { } flash)
                flashes.Add(flash);
            light.Add(lightning.Intensity);
            times.Add(lightning.Time);
        }

        return (flashes, light, times);
    }
}
