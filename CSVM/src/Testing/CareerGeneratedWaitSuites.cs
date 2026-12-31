using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Mech3.Generated;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Godot;

namespace CSVM.Testing;

/// <summary>A career contract's FLY over a generated world. The menu keeps answering while a worker makes the world. The
/// launch flies the grid the briefing showed.</summary>
internal static class CareerGeneratedWaitSuites
{
    private const string Suite = "career-generated-wait";

    // A desert solve takes about a second; a machine under load gets a minute.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    [Suite(Suite,
        "FLY on a Barstow contract right after ACCEPT, over a scratch career: the press returns with the Loading box "
        + "standing, Cancel leaves the contract page and the finished world opens nothing, FLY on the finished world opens the "
        + "briefing at once, the launch's solve is the briefing's own grid, and of three contracts taken in a row "
        + "the last opens on its own world, none made for one given up before its turn; a map cache that takes no file costs the chart and no second render; a co-op "
        + "guest on the Market waits under the Loading box until the sortie opens on it")]
    internal static void CareerGeneratedWait(TestContext ctx)
    {
        MenuSuiteHost.RequireLayout(ctx);
        var layout = OriginalAvailability.Load(ctx.DataRoot, out var why);
        ctx.Check(layout != null, $"the install's layout passes the availability check ({why ?? "ok"})");
        if (layout == null)
        {
            return;
        }

        string root = Path.Combine(ctx.ScratchDir, Suite);
        try
        {
            using var tiles = new BlankMapTiles(Path.Combine(root, "maps"));
            var store = new CareerStore(root);
            (CareerFeature Career, OriginalShell Shell) Menu()
            {
                var career = new CareerFeature(() => store, () => CSVM.Flight.Weapons.StockLoadouts.Load(), newSeed: () => 7);
                return (career, new OriginalShell(layout, new FreeFlightFeature(), new PlayerSetupFeature(), _ => null, dataRoot: ctx.DataRoot, data: ctx.Data, career: career));
            }

            var (career, shell) = Menu();
            if (Wait(ctx, career, shell, () => tiles.Renders) is { } other)
            {
                Refused(ctx, shell, other, Path.Combine(root, "refuses"), () => tiles.Renders);
                Guest(ctx, shell, Menu().Shell, other);
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    // Leaves the last contract's briefing open and answers another contract over a generated world, null when a check ended it.
    private static Contract? Wait(TestContext ctx, CareerFeature career, OriginalShell shell, Func<int> renders)
    {
        career.Start("Suite Gang");
        var state = career.Current!;
        state.Voyage.MoorAt("barstow");
        var offers = state.Voyage.Board.Offers.Where(o => o.Generated != null).ToList();
        ctx.Check(offers.Count >= 4, $"Barstow's board offers {offers.Count} contracts over a generated desert");
        shell.Logbook!.OpenTab(1);

        Accept(shell, state, offers[0]);
        Press(shell, CareerContractsPage.FlyKey);
        ctx.Check(shell.Screen == OriginalScreen.CareerContracts && Waiting(shell),
            $"FLY right after ACCEPT returns with the Loading box over the contract page ({shell.Screen}, {string.Join(", ", shell.Rows.Select(r => r.Key))})");

        if (!Waiting(shell))
        {
            return null;
        }

        Press(shell, OriginalShell.DialogCancelKey);
        bool made = Until(shell, () => SortieGround.Ready(state.Jobs.ActiveContract, ctx.Data));
        Frame(shell);
        ctx.Check(made && shell.Screen == OriginalScreen.CareerContracts && !Waiting(shell) && shell.Logbook.Draft == null,
            $"after Cancel the finished world opens nothing (made {made}, {shell.Screen})");

        Press(shell, CareerContractsPage.FlyKey);
        var contract = state.Jobs.ActiveContract!;
        ctx.Check(shell.Screen == OriginalScreen.CareerBriefing && shell.Logbook.Draft is { Mission: not null, Chart: not null } && renders() == 1,
            $"FLY on the finished world opens its briefing at once with its chart ({shell.Screen}, mission {shell.Logbook.Draft?.Mission != null}, chart {shell.Logbook.Draft?.Chart != null}, {renders()} renders)");
        var stage = contract.Generated!;
        ctx.Check(stage.Grid != null && ReferenceEquals(SortieGround.WaitFor(contract, ctx.Data).Grid, GeneratedSites.Solve(stage.Biome, stage.Seed, contract, stage.Coast)),
            $"the launch's solve is the grid the briefing showed, not a second one (kept on the contract {stage.Grid != null})");

        shell.Logbook.OpenTab(1);
        int before = SortieGround.Made;
        foreach (var offer in offers.Skip(1).Take(3))
        {
            Press(shell, CareerContractsPage.AbandonKey);
            Accept(shell, state, offer);
        }

        // On a slow disk the first world is made before the third contract is taken, and the second one's is then begun rightly.
        bool overtaken = SortieGround.Made > before;
        Press(shell, CareerContractsPage.FlyKey);
        bool waited = Waiting(shell);
        bool opened = Until(shell, () => shell.Screen == OriginalScreen.CareerBriefing);
        var last = state.Jobs.ActiveContract!;
        ctx.Check(waited && opened && !Waiting(shell) && last.Seed == offers[3].Seed && shell.Logbook.Draft?.Contract?.Seed == last.Seed
            && SortieGround.WaitFor(last, ctx.Data).Grid.Seed == last.Generated!.Seed,
            $"the last contract taken opens on its own world by itself (waited {waited}, opened {opened}, contract {shell.Logbook.Draft?.Contract?.Seed} of {offers[3].Seed})");
        ctx.Check(overtaken || SortieGround.Made - before < 3,
            $"the contract given up before its world was begun makes none ({SortieGround.Made - before} worlds made for three contracts{(overtaken ? ", not told apart: the first was made too soon" : string.Empty)})");
        return offers[0];
    }

    // The last contract flown again after another's world took its place, over a cache folder that is a file.
    private static void Refused(TestContext ctx, OriginalShell shell, Contract other, string cache, Func<int> renders)
    {
        File.WriteAllText(cache, string.Empty);
        string kept = GeneratedMap.CacheRoot;
        GeneratedMap.CacheRoot = cache;
        int before = renders();
        SortieGround.Warm(other, ctx.Data);
        shell.Logbook!.OpenTab(1);
        Press(shell, CareerContractsPage.FlyKey);
        bool opened = Until(shell, () => shell.Screen == OriginalScreen.CareerBriefing);
        ctx.Check(opened && shell.Logbook.Draft is { Mission: not null, Chart: null } && renders() - before == 1,
            $"with a map cache that takes no file the briefing opens without its chart after one render (opened {opened}, chart {shell.Logbook.Draft?.Chart != null}, {renders() - before} renders)");
        GeneratedMap.CacheRoot = kept;
    }

    // A co-op guest's machine makes the sortie's world too, here behind another contract's, so its first frame has to wait.
    private static void Guest(TestContext ctx, OriginalShell shell, OriginalShell guest, Contract other)
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(7));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var door = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guest.StandInNetDoor(door);
        try
        {
            bool Reached(Func<bool> done) => Until(
                shell,
                () =>
                {
                    shell.StepNet(0d);
                    guest.StepNet(0d);
                    return done();
                });

            ulong seed = shell.Logbook!.Draft!.Contract!.Seed;
            shell.Logbook.OpenTab(1);
            host.OpenCoopHost(1);
            door.OpenJoin();
            bool joined = Reached(() => door.FollowsCareer) && guest.Logbook!.OpenGuest() && Reached(() => guest.Screen == OriginalScreen.CareerBridge);
            guest.Logbook!.OpenTab(4);
            Press(shell, CareerContractsPage.FlyKey);
            SortieGround.Warm(other, ctx.Data);
            bool waited = Reached(() => door.CoopCareerDraft != null && Waiting(guest));
            ctx.Check(joined && waited && guest.Screen == OriginalScreen.CareerPort && guest.Rows.Count == 1 && guest.Logbook.Draft == null,
                $"a co-op guest on the Market stands under the Loading box while its machine makes the sortie's world (joined {joined}, waited {waited}, {guest.Screen}, {string.Join(", ", guest.Rows.Select(r => r.Key))}, draft {guest.Logbook.Draft != null})");
            bool opened = Reached(() => guest.Logbook.Draft != null);
            ctx.Check(opened && guest.Screen == OriginalScreen.CareerBriefing && !Waiting(guest) && guest.Logbook.Draft!.Contract?.Seed == seed && guest.Logbook.Draft.Mission != null,
                $"and the host's sortie opens on the guest once it is made (opened {opened}, {guest.Screen}, contract {guest.Logbook.Draft?.Contract?.Seed} of {seed})");
        }
        finally
        {
            door.Discard();
            host.Discard();
        }
    }

    private static bool Waiting(OriginalShell shell) => shell.Rows.Any(r => r.Key == OriginalShell.DialogCancelKey);

    private static void Accept(OriginalShell shell, CareerState state, Contract offer)
    {
        int index = state.Voyage.Board.Offers.ToList().FindIndex(o => o.Id == offer.Id);
        Press(shell, CareerContractsPage.OfferRowPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Press(shell, CareerContractsPage.AcceptKey);
    }

    // Menu frames until `done`, false when it never comes.
    private static bool Until(OriginalShell shell, Func<bool> done)
    {
        for (var watch = Stopwatch.StartNew(); watch.Elapsed < Patience; Thread.Sleep(5))
        {
            Frame(shell);
            if (done())
            {
                return true;
            }
        }

        return false;
    }

    private static void Frame(OriginalShell shell)
    {
        shell.Step(new MenuCommands());
        shell.Logbook!.Advance(1d / 60d);
    }

    private static void Press(OriginalShell shell, string key)
    {
        var row = shell.Rows.Single(r => r.Key == key);
        var (x, y) = (row.X + 2f, row.Y + (row.Height / 2f));
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) });
    }
}

/// <summary>Blank pictures for a generated map's tiles, in a cache of the suite's own. A headless run renders none, and the
/// game's cache holds only what earlier runs on the machine drew. Disposing brings the game's cache back and deletes this one.</summary>
internal sealed class BlankMapTiles : IDisposable
{
    private readonly string _cache;

    public BlankMapTiles(string cache)
    {
        GeneratedMap.CacheRoot = _cache = cache;
        GeneratedMap.RenderStandIn = count =>
        {
            Renders++;
            return Enumerable.Range(0, count)
                .Select(_ => Image.CreateEmpty(GeneratedMap.TilePixels, GeneratedMap.TilePixels, false, Image.Format.Rgb8)).ToList();
        };
    }

    /// <summary>Gets how many times the map asked for pictures.</summary>
    public int Renders { get; private set; }

    public void Dispose()
    {
        (GeneratedMap.CacheRoot, GeneratedMap.RenderStandIn) = (null, null);
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, recursive: true);
        }
    }
}
