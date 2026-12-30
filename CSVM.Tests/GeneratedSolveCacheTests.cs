using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Generated;
using Xunit;

namespace CSVM.Tests;

/// <summary>Runs alone: <see cref="GeneratedWorld.Solve"/> keeps one grid, which another test's solve replaces.</summary>
[CollectionDefinition(nameof(GeneratedSolveCache), DisableParallelization = true)]
public class GeneratedSolveCache
{
}

/// <summary><see cref="GeneratedWorld.Solve"/> keeps its last grid, so the briefing, the career and the world build of one
/// sortie solve it once. Engine-free.</summary>
[Trait("Tier", "Quick")]
[Collection(nameof(GeneratedSolveCache))]
public class GeneratedSolveCacheTests
{
    /// <summary>Callers that ask for one grid at once share one solve: each gets the same instance.</summary>
    [Fact]
    public void ConcurrentCallersShareOneSolve()
    {
        var tiles = TileSolverTests.Desert;
        var grids = Enumerable.Range(0, 4).Select(_ => Task.Run(() => GeneratedWorld.Solve(tiles, 977))).ToArray();
        Task.WaitAll(grids);
        Assert.NotNull(grids[0].Result);
        Assert.All(grids, g => Assert.Same(grids[0].Result, g.Result));
    }

    /// <summary>The launch asks with the grid the briefing kept on its contract, and gets that solve; the same tiles under
    /// another seed are another world.</summary>
    [Fact]
    public void AGridKeptOnItsContractIsNotSolvedAgain()
    {
        var tiles = TileSolverTests.Desert;
        var briefed = GeneratedWorld.Solve(tiles, 977)!;
        var kept = new SavedGrid(briefed.Saved.Cells.ToArray(), briefed.Saved.Pins.ToArray());
        Assert.Same(briefed, GeneratedWorld.Solve(tiles, 977, saved: kept));
        Assert.NotSame(briefed, GeneratedWorld.Solve(tiles, 978, saved: kept));
    }

    /// <summary>A worker's solve and the main thread's give one world: tiles, heights and objects.</summary>
    [Fact]
    public void AWorkerSolvesTheMainThreadsWorld()
    {
        var tiles = TileSolverTests.Desert;
        var worker = Task.Run(() => GeneratedWorld.Solve(tiles, 977)).GetAwaiter().GetResult()!;
        GeneratedWorld.Solve(tiles, 978);
        var main = GeneratedWorld.Solve(tiles, 977)!;
        Assert.NotSame(worker, main);
        Assert.Equal(worker.Saved, main.Saved);
        Assert.Equal(worker.Objects, main.Objects);
        for (float x = -worker.HalfExtent; x <= worker.HalfExtent; x += 97f)
        {
            for (float z = -worker.HalfExtent; z <= worker.HalfExtent; z += 97f)
            {
                Assert.Equal(worker.HeightAt(worker.Centre.X + x, worker.Centre.Y + z), main.HeightAt(main.Centre.X + x, main.Centre.Y + z));
            }
        }
    }
}
