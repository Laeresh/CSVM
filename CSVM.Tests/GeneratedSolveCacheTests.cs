using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3;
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
}
