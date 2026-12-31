using System;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The tumbleweeds' motion and counts (<see cref="GeneratedTumbleweeds"/>) on the shipped profiles. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedTumbleweedsTests
{
    /// <summary>The Plains and the desert roll some, on a model file that exists; every other biome rolls none.</summary>
    [Fact]
    public void OnlyThePlainsAndTheDesertRollAny()
    {
        foreach (string biome in BiomeProfile.Known)
        {
            var t = BiomeProfile.Named(biome)!.Tumbleweeds;
            Assert.True(biome is "plains" or "desert" ? t.Count > 0 : t.Count == 0, $"{biome} rolls {t.Count}");
            if (t.Count > 0)
                Assert.True(File.Exists(Path.Combine(TestData.RepoRoot, "CSVM", "data", "vegetation_models", t.Folder, t.Model + ".glb.bin")), $"{biome} names {t.Folder}/{t.Model}");
        }
    }

    /// <summary>Each stays inside the square about the eye, rolls downwind with time, and shows whole inside and none at
    /// the edge.</summary>
    [Fact]
    public void ATumbleweedRollsDownwindInsideTheSquare()
    {
        var eye = new Vector2(1234f, -5678f);
        foreach (var w in GeneratedTumbleweeds.Weeds(7, 32))
        {
            for (float t = 0f; t < 300f; t += 7.3f)
            {
                var (at, rolled, hop, shown) = GeneratedTumbleweeds.Place(w, t, eye);
                Assert.InRange(at.X - eye.X, -GeneratedTumbleweeds.HalfBox, GeneratedTumbleweeds.HalfBox);
                Assert.InRange(at.Y - eye.Y, -GeneratedTumbleweeds.HalfBox, GeneratedTumbleweeds.HalfBox);
                Assert.InRange(shown, 0f, 1f);
                Assert.InRange(hop, 0f, w.HopM);
                Assert.Equal(w.Speed * t, rolled, 3);
                // A short step moves it along the breeze (x and z both grow), unless it wrapped across the edge.
                var (next, _, _, _) = GeneratedTumbleweeds.Place(w, t + 0.1f, eye);
                if (next.DistanceTo(at) < 10f)
                    Assert.True(next.X > at.X && next.Y > at.Y - (0.1f * w.Wander), $"{at} -> {next}");
            }
        }
        var edge = GeneratedTumbleweeds.Place(GeneratedTumbleweeds.Weeds(7, 1)[0] with { Start = new Vector2(GeneratedTumbleweeds.HalfBox - 0.01f, 0f), Wander = 0f, Speed = 0f }, 0f, Vector2.Zero);
        Assert.Equal(0f, edge.Shown, 3);
        var middle = GeneratedTumbleweeds.Place(GeneratedTumbleweeds.Weeds(7, 1)[0] with { Start = Vector2.Zero, Wander = 0f, Speed = 0f }, 0f, Vector2.Zero);
        Assert.Equal(1f, middle.Shown);
    }

    /// <summary>A world's seed alone picks its tumbleweeds.</summary>
    [Fact]
    public void TheSeedPicksTheTumbleweeds()
    {
        Assert.Equal(GeneratedTumbleweeds.Weeds(3, 12), GeneratedTumbleweeds.Weeds(3, 12));
        Assert.NotEqual(GeneratedTumbleweeds.Weeds(3, 12).First(), GeneratedTumbleweeds.Weeds(4, 12).First());
    }
}
