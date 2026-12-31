using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The drawn track's mesh arrays (<see cref="GeneratedTrack.Build"/>) hold no value a shader turns into a NaN pixel.
/// Every position, normal, UV and colour is finite. No normal is zero, no colour is negative, and no triangle is degenerate.
/// Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedTrackMeshTests
{
    // Square metres under which a triangle counts as degenerate.
    private const float LeastArea = 1e-4f;

    /// <summary>Seeds 1 to 3 of the river route and seed 1 of the Plains' open route. Seed 1 runs dead straight from 7,000 m to 8,750 m along.</summary>
    [Theory]
    [InlineData("appalachia", 1)]
    [InlineData("appalachia", 2)]
    [InlineData("appalachia", 3)]
    [InlineData("plains", 1)]
    public void TheTrackMeshIsClean(string biome, int seed)
    {
        var g = biome == "appalachia" ? ParallelRidgesTests.Solve(seed)
            : GeneratedWorld.Solve(SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", $"{biome}.json")), BiomeProfile.Named(biome)), seed)!;
        var faults = new List<string>();
        foreach (var ((cx, cz), piece) in GeneratedTrack.Build(g))
        {
            var normals = piece.Smoothed();
            for (int k = 0; k < piece.Vertices.Count; k++)
            {
                var v = piece.Vertices[k];
                bool finite = Finite(v.Position.X) && Finite(v.Position.Y) && Finite(v.Position.Z) && Finite(v.Uv.X) && Finite(v.Uv.Y)
                    && Finite(v.Part.X) && Finite(v.Part.Y) && Finite(v.Colour.R) && Finite(v.Colour.G) && Finite(v.Colour.B);
                var n = normals[k];
                if (!finite || !(Finite(n.X) && Finite(n.Y) && Finite(n.Z)) || n.LengthSquared() < 0.25f || v.Colour.R < 0f || v.Colour.G < 0f || v.Colour.B < 0f)
                    faults.Add($"cell {cx},{cz} vertex at {v.Position}: uv {v.Uv} part {v.Part} colour {v.Colour} normal {n}");
            }
            for (int t = 0; t + 2 < piece.Indices.Count; t += 3)
            {
                var (a, b, c) = (piece.Vertices[piece.Indices[t]].Position, piece.Vertices[piece.Indices[t + 1]].Position, piece.Vertices[piece.Indices[t + 2]].Position);
                if (0.5f * (b - a).Cross(c - a).Length() < LeastArea)
                    faults.Add($"cell {cx},{cz} degenerate triangle at {a} {b} {c}");
            }
        }
        Assert.True(faults.Count == 0, $"{biome} seed {seed}: {faults.Count} faults, first: {string.Join("; ", faults.Take(6))}");
    }

    private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
