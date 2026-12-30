using System;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;

namespace CSVM.UI.Campaign;

/// <summary>
/// The generated world of a career contract as its briefing needs it: the solved grid, the sites on it and its drawn map.
/// A worker makes it, so the menu keeps answering, and the last one made is kept for every later read of its contract.
/// Only one is made at a time. A newer contract's waits for the one being made, and one superseded before its start is
/// never made. Its calls belong to the main thread.
/// </summary>
public sealed class SortieGround
{
    // The last contract's world, which the main thread alone reads and replaces.
    private static SortieGround? _last;

    private static int _made;

    private readonly ulong _seed;
    private readonly GeneratedStage _stage;
    private readonly GameData _data;
    private Task<World> _making;
    private bool _rendered;

    // Set as a newer contract takes over, which a world not started yet reads on its worker.
    private volatile bool _superseded;

    // The contract's stage without its kept grid, which joins after the first briefing and names the same world.
    private SortieGround(Contract contract, GeneratedStage stage, GameData data, Task? before)
    {
        (_seed, _stage, _data) = (contract.Seed, stage with { Grid = null }, data);

        // A thread of its own: on the pool a solve of seconds waits behind any other long work.
        _making = (before ?? Task.CompletedTask).ContinueWith(
            _ => _superseded ? throw new OperationCanceledException() : Make(contract, stage, data),
            CancellationToken.None, TaskContinuationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>How many worlds were made since the process started, which a suite counts.</summary>
    internal static int Made => Volatile.Read(ref _made);

    /// <summary>Starts making <paramref name="contract"/>'s world, unless it is made or being made. Nothing for a contract
    /// over an original world.</summary>
    public static void Warm(Contract? contract, GameData data) => TakeOver(contract, data);

    /// <summary>Whether <see cref="WaitFor"/> answers without a wait, which a waiting page asks once a frame. Tile pictures the
    /// map cache lacks are rendered here, since only the main thread can, and a worker then lays the map.</summary>
    public static bool Ready(Contract? contract, GameData data) =>
        TakeOver(contract, data) is not { } ground || (ground._making.IsCompleted && !ground.StartMap());

    /// <summary><paramref name="contract"/>'s world, blocking until it is made. ⚠ Do not call it from a page before
    /// <see cref="Ready"/> has answered true: the window stops. A pose aid, a suite and a command-line launch may.</summary>
    public static World WaitFor(Contract contract, GameData data)
    {
        var ground = TakeOver(contract, data) ?? throw new ArgumentException("the contract flies an original world", nameof(contract));
        try
        {
            var made = ground._making.GetAwaiter().GetResult();
            return ground.StartMap() ? ground._making.GetAwaiter().GetResult() : made;
        }
        catch
        {
            // The next read makes it again rather than failing for the rest of the process.
            _last = null;
            throw;
        }
    }

    // The contract's world, the one kept from here on: another contract's is superseded. Null over an original world.
    private static SortieGround? TakeOver(Contract? contract, GameData data)
    {
        if (contract?.Generated is not { } stage)
        {
            return null;
        }

        if (_last is { } last)
        {
            if (last._seed == contract.Seed && last._stage == (stage with { Grid = null }) && ReferenceEquals(last._data, data))
            {
                return last;
            }

            last._superseded = true;
        }

        return _last = new SortieGround(contract, stage, data, _last?._making);
    }

    // The same pins and coast as the flight's world build, so a strike's base is where the map shows it. The map stays null
    // where the cache lacks a tile's picture.
    private static World Make(Contract contract, GeneratedStage stage, GameData data)
    {
        // ⚠ Do not read the tile set before this: that read goes through Godot, and a run without an install, a unit test's, ends here.
        var borrowed = CareerSorties.HarvestSites(contract.Chapter, data);
        var tiles = SeamTiles.Load(stage.Biome);
        var grid = GeneratedWorld.Solve(tiles, stage.Seed, GeneratedSites.PinsFor(contract, tiles, stage.Coast), stage.Coast, stage.Grid)
            ?? throw new InvalidOperationException($"no {stage.Biome} tile set fits the generated world");
        Interlocked.Increment(ref _made);
        return new World(tiles!, grid, borrowed, GeneratedSites.From(grid, hulls: borrowed.Zeppelins), GeneratedMap.Ensure(tiles!, grid));
    }

    // Renders the tile pictures a made world's map lacks and sets a worker to lay the map from them. False where the world stays
    // as it is. One attempt: with no renderer or no writable cache the briefing opens without its chart.
    private bool StartMap()
    {
        if (_rendered || !_making.IsCompletedSuccessfully || _making.Result is not { Map: null } made)
        {
            return false;
        }

        _rendered = true;
        if (!GeneratedMap.RenderTiles(made.Tiles, made.Grid))
        {
            return false;
        }

        _making = Task.Run(() => made with { Map = GeneratedMap.Ensure(made.Tiles, made.Grid) });
        return true;
    }

    /// <summary>A made world, its tile set and grid. <paramref name="Borrowed"/> are the borrowed chapter's harvested sites,
    /// <paramref name="Sites"/> those on the grid's own ground. The map's file is null where it is not drawn.</summary>
    public sealed record World(SeamTiles Tiles, GeneratedWorld.Grid Grid, SiteCatalogue Borrowed, SiteCatalogue Sites, string? Map);
}
