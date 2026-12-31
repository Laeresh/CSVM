using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary><see cref="SetPieceWorlds"/>' table against the worlds. The islands have no rail, so no railed sweep solves them,
/// and they are solved here. The other biomes' sweeps call <see cref="AssertRows"/>. Engine-free.</summary>
[Trait("Tier", "Release")]
public class SetPieceWorldsTests
{
    private readonly ITestOutputHelper _out;

    public SetPieceWorldsTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void TheIslandsRowsListEveryWorldWithABlockAndTheirRoadsHold()
    {
        var tiles = RailedWorlds.Tiles("islands");
        var held = Enumerable.Range(1, SetPieceWorlds.Seeds).AsParallel().WithDegreeOfParallelism(4)
            .Select(seed => (Seed: seed, World: GeneratedWorld.Solve(tiles, seed)!))
            .Select(w => (w.Seed, w.World.SetPieces, Road: GeneratedPortRoadTests.AssertRoad(w.World, $"islands {w.Seed}"))).ToList();
        AssertRows("islands", false, held.SelectMany(w => w.SetPieces.Select(p => (p.Kind, w.Seed))), _out);
        _out.WriteLine($"islands: {held.Count(w => w.Road)} worlds have a road from the port");
        Assert.True(held.Count(w => w.Road) >= 4);
    }

    /// <summary>The table lists exactly the seeds of <paramref name="held"/> for each kind, to its
    /// <see cref="SetPieceWorlds.Seeds"/>. Fresh rows print as code, to paste over the table on drift.</summary>
    internal static void AssertRows(string biome, bool coast, IEnumerable<(SetPieceKind Kind, int Seed)> held, ITestOutputHelper output)
    {
        var drifted = new List<SetPieceKind>();
        foreach (var kind in Enum.GetValues<SetPieceKind>())
        {
            var fresh = held.Where(h => h.Kind == kind && h.Seed <= SetPieceWorlds.Seeds).Select(h => h.Seed).Order().ToList();
            if (fresh.Count > 0)
            {
                output.WriteLine($"        (SetPieceKind.{kind}, \"{biome}\", {(coast ? "true" : "false")}, new[] {{ {string.Join(", ", fresh)} }}),");
            }
            if (!fresh.SequenceEqual(SetPieceWorlds.WorldsOf(kind, biome).Where(w => w.Coast == coast).Select(w => w.Seed)))
            {
                drifted.Add(kind);
            }
        }
        Assert.True(drifted.Count == 0, $"SetPieceWorlds' {biome}{(coast ? " coast" : string.Empty)} rows for {string.Join(", ", drifted)} differ from the solved worlds; paste the printed rows over them");
    }
}
