using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.InstantAction;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The time-attack stunt race flown on real seats built through the session's own roster
/// over C1/IA1's zones. It covers the shared opening, restarts behind each pilot's own count,
/// best-run ranking, the final run and the board.</summary>
internal static class StuntRaceSuites
{
    private const float Dt = 1f / 60f;

    // A short window, long enough for a run, a restart and a second run on each seat.
    private const float WindowSeconds = 20f;

    // The opening count's READY, the session's own.
    private const float ReadySeconds = 2f;

    // A press well short of the hold, so it resolves as a tap. Kept short: the final run's own
    // clock runs on for P2 while P1's presses are refused.
    private const int TapFrames = 2;

    // P1's crash camera time, short so the final run's clock P2 flies on stays under P1's best.
    private const int WatchFrames = 6;

    // The longest shipped course's sequence entries, C2's Hollywood_Track_1, each a zone on the board.
    private const int LongCourseEntries = 19;

    private static readonly int HoldFrames = Mathf.RoundToInt(TapHoldButton.PadHoldSeconds / Dt) + 2;

    [Suite("stunt-race-time-attack",
        "two seats built through the session's roster over C1/IA1's zones race a 20 s window: both "
        + "open on READY then 3, 2, 1 in lockstep and the window clock starts at that GO with both "
        + "run clocks; P1 completes a run, holds respawn into a new run behind its own 3, 2, 1 "
        + "while P2 flies on, keeps its first time as its best until a faster run replaces it with "
        + "that run's splits; P1's late hold puts it in a run at time up, and P2, holding 1.5 s before "
        + "time up, is on its approach behind its count, counted as in a run, its run starting at its GO "
        + "after time up and counting; P1's hold, its tap in "
        + "flight and its crash's return in the final run are refused, the crash stopping P1's run with "
        + "its zone counted; P1 finished before time up keeps its pane, while after its final-run crash "
        + "and the crash camera's time P1's pane spectates P2 on its approach, the only racer its target key offers, and "
        + "P2's pane flies on, P1's run HUD back over the wreck naming P2; P2 completes its run as the final run, faster than P1's best; the race ends on "
        + "P2's finish and its board ranks P2 then P1 by best run, with each pilot's best-run splits; "
        + "a new window hands P1's pane back")]
    internal static void StuntRaceTimeAttack(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var chapterGamez = ctx.ChapterGamez("C1");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "IA1");
        ctx.RequireData(chapterGamez, $"C1 gamez");
        ctx.RequireData(missionZrdr, $"C1/IA1 zrdr");
        ctx.RequireMessages();
        var zones = StuntMission.Load(chapterGamez!, missionZrdr, ctx.Data.Messages);
        if (zones is not { TotalCount: >= 4 })
        {
            throw new SuiteSkippedException($"C1/IA1 loads fewer than four danger zones");
        }

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var pane = new SubViewport();
        ctx.Host.AddChild(pane);
        var rigs = new[]
        {
            new PlayerRig { Index = 0, Camera = ctx.Camera, HudParent = pane, Viewport = pane },
            new PlayerRig { Index = 1, Camera = ctx.Camera, HudParent = pane, Viewport = pane },
        };
        var race = new StuntRace(WindowSeconds, zones.TotalCount);
        var pause = new PauseState();
        var spec = SessionSpec.Parse(new[] { "--no-pads" });
        var roster = new FlightRoster(FlightRosterPolicy.From(spec),
            new LiveryResolver(spec.Aircraft, ctx.DataRoot),
            new WorldEffectsFactory(spec, ctx.Host, () => Vector3.Zero), ctx.Host,
            SuiteConstants.AircraftResources(ctx, planesGamez, textures, ctx.Data.Messages, _ => new CamParams()),
            new FlightWorldBindings
            {
                Projectiles = pool,
                Gamez = planesGamez,
                ChapterZrdr = ctx.ChapterZrdr("C1"),
            },
            new HumanRosterBindings
            {
                RigCount = rigs.Length,
                Rigs = rigs,
                PauseState = pause,
                StuntZones = zones,
                Race = race,
                RerunCount = StartCount.Rerun,
                FirstStartCount = StartCount.Opening(ReadySeconds),
            }, new ApartStarts());
        var zoneNames = zones.Zones.Select(z => z.Description).ToList();
        var board = StuntRaceBoard.Build(race, zoneNames, "C1   ·   test", exitsToMenu: true, pause, _ => new MenuInput());
        ctx.Host.AddChild(board);
        var cameras = new List<SpectatorCamera>();
        var watch = new RaceSpectate(race, panes: rigs, seats: rigs, ctx.Host, cameras);
        try
        {
            roster.BuildPlayers(rigs);
            if (rigs[0].Controller is not { Modes.Stunt: { } run1 } p1 || rigs[1].Controller is not { Modes.Stunt: { } run2 } p2)
            {
                ctx.Check(false, $"both seats were built with a stunt run");
                return;
            }

            foreach (var seat in new[] { p1, p2 })
            {
                seat.Seat.UseKeyboard = false;
                seat.Seat.PadDevices = Array.Empty<int>();
                seat.HoldActionForTest(InputAction.Respawn, false);
            }

            p1.Rule = p1.Rule with { AutoRespawnAfter = WatchFrames * Dt };
            ctx.Check(p1.Modes.Race == race && p2.Modes.Race == race && race.Racers.Count == 2
                    && p1.StartCount.Figure == "READY" && p2.StartCount.Figure == "READY",
                $"the roster seats both pilots in the race, each opening on READY: {p1.StartCount.Figure}/{p2.StartCount.Figure}, {race.Racers.Count} racers");
            race.BeginOpening(ReadySeconds + 3f);

            void Frame()
            {
                if (pause.Halted)
                {
                    return;
                }

                p1.SimStep(Dt);
                p2.SimStep(Dt);
                race.Advance(Dt);
                watch.Step(Dt);
            }

            void Frames(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    Frame();
                }
            }

            void Press(int frames, params FlightController[] seats)
            {
                foreach (var seat in seats)
                {
                    seat.HoldActionForTest(InputAction.Respawn, true);
                }

                Frames(frames);
                foreach (var seat in seats)
                {
                    seat.HoldActionForTest(InputAction.Respawn, false);
                }

                Frame();
            }

            void Rerun(params FlightController[] seats) => Press(HoldFrames, seats);

            // The opening: lockstep counts, the window opening on their GO step.
            int steps = 0;
            int early = 0;
            while (p1.StartCount.Running && steps < 600)
            {
                Frame();
                steps++;
                if (p1.StartCount.Running != p2.StartCount.Running || (p1.StartCount.Running && race.Phase != StuntRacePhase.Opening))
                {
                    early++;
                }
            }
            ctx.Check(steps == 300 && early == 0 && race.Phase == StuntRacePhase.Open && race.WindowElapsed == 0f
                    && run1.Elapsed == 0f && run2.Elapsed == 0f,
                $"both counts hand over together after {steps} steps and the window opens on that GO step: {early} out of step, window {race.WindowElapsed} s, clocks {run1.Elapsed}/{run2.Elapsed}");
            Frame();
            ctx.Check(race.WindowElapsed == Dt && run1.Elapsed == Dt && run2.Elapsed == Dt
                    && race.Of(0)!.InRun && race.Of(1)!.InRun,
                $"the step after GO the window and both run clocks read one step: window {race.WindowElapsed:0.0000}, clocks {run1.Elapsed:0.0000}/{run2.Elapsed:0.0000}");

            // P1's first run, every zone half a second apart; P2 clears two meanwhile.
            for (int k = 0; k < run1.TotalCount; k++)
            {
                Frames(30);
                ClearZone(run1, run1.Zones[k]);
                if (k < 2)
                {
                    ClearZone(run2, run2.Zones[k]);
                }
            }
            float firstRun = run1.Elapsed;
            var r1 = race.Of(0)!;
            var r2 = race.Of(1)!;
            ctx.Check(run1.AllComplete && r1.BestTime == firstRun && r1.RunsFinished == 1 && !r1.InRun && r2.MostZones == 2,
                $"P1's first run counts as its best, {StuntMission.FormatTime(firstRun)}, and P2 has two zones: best {r1.BestTime}, P2 zones {r2.MostZones}");
            Frames(WatchFrames + 2);
            ctx.Check(!p1.Spectating && !p1.CameraOwned && cameras.Count == 0,
                $"ABLE-TO-FAIL CONTROL: before time up P1, out of a run past its crash camera's time, keeps its pane: spectating={p1.Spectating}, {cameras.Count} spectator(s)");

            // P1 holds into a new run behind its own count while P2's clock runs on.
            float p2Before = run2.Elapsed;
            Rerun(p1);
            ctx.Check(p1.StartCount.Running && run1.CompletedCount == 0 && run1.Elapsed == 0f
                    && r1.BestTime == firstRun && run2.Elapsed > p2Before,
                $"a held respawn restarts P1 behind its count with its best kept ({r1.BestTime}) while P2's clock runs on ({StuntMission.FormatTime(p2Before)} to {StuntMission.FormatTime(run2.Elapsed)})");
            int counting = 0;
            bool clockStill = true;
            while (p1.StartCount.Running && counting < 400)
            {
                Frame();
                counting++;
                clockStill &= run1.Elapsed == 0f;
            }
            Frame();
            ctx.Check(clockStill && run1.Elapsed == Dt && r1.InRun && r1.RunsStarted == 2,
                $"P1's run clock stands at 0 through its {counting}-step count and starts at its own GO: {run1.Elapsed:0.0000} s, runs started {r1.RunsStarted}");

            // P1's second run is faster and becomes its best, with its own splits.
            for (int k = 0; k < run1.TotalCount; k++)
            {
                Frames(20);
                ClearZone(run1, run1.Zones[k]);
            }
            float secondRun = run1.Elapsed;
            var p1Splits = run1.Zones.Select(z => (float?)z.CompletedAt).ToList();
            ctx.Check(secondRun < firstRun && r1.BestTime == secondRun && r1.Splits.SequenceEqual(p1Splits),
                $"P1's faster second run replaces its best, {StuntMission.FormatTime(firstRun)} to {StuntMission.FormatTime(secondRun)}, splits and all");

            // P1 holds late enough that its run is in progress at time up. P2 holds a second and a
            // half before time up, so its count runs past it.
            while (race.TimeLeft > 3.6f && race.Phase == StuntRacePhase.Open)
            {
                Frame();
            }
            Rerun(p1);
            while (race.TimeLeft > 1.5f && race.Phase == StuntRacePhase.Open)
            {
                Frame();
            }
            int p2Started = r2.RunsStarted;
            Rerun(p2);
            while (p1.StartCount.Running)
            {
                Frame();
            }
            Frame();
            ClearZone(run1, run1.Zones[0]);
            while (race.Phase == StuntRacePhase.Open)
            {
                Frame();
            }
            ctx.Check(race.Phase == StuntRacePhase.FinalRun && r1.InRun && r2.InRun && r2.OnApproach && p2.StartCount.Running
                    && r2.RunsStarted == p2Started && run1.CompletedCount == 1,
                $"at time up P1's run is in progress and P2, its hold taken before time up, is in a run on its approach behind its count, the race running on as its final run: {race.Phase}, in a run={r1.InRun}/{r2.InRun}, P2 on its approach={r2.OnApproach}, count running={p2.StartCount.Running}, runs started {r2.RunsStarted - p2Started}");

            // P1 cannot start another run in the final run.
            int respawns = p1.RespawnCount;
            Rerun(p1);
            ctx.Check(p1.RespawnCount == respawns && !p1.StartCount.Running && run1.CompletedCount == 1 && r1.InRun,
                $"P1's hold in the final run is refused: {p1.RespawnCount - respawns} respawn(s), count running={p1.StartCount.Running}, zones kept {run1.CompletedCount}");

            // Nor does it respawn there: not on a tap in flight, and not once its aeroplane is lost.
            Press(TapFrames, p1);
            bool tapRefused = p1.RespawnCount == respawns && r1.InRun;
            p1.DebugForceCrash();
            Press(TapFrames, p1);
            bool onCrashCamera = !p1.Spectating;
            var p1Hud = p1.PilotHud.StuntRun!;
            bool hudOnCrashCamera = p1Hud.IsVisibleInTree();
            Frames(WatchFrames);
            ctx.Check(tapRefused && p1.Crashed && !p1.RespawnOffered && p1.RespawnCount == respawns
                    && race.Phase == StuntRacePhase.FinalRun && r2.InRun,
                $"P1's tap in flight and its crash in the final run are refused: {p1.RespawnCount - respawns} respawn(s), crashed={p1.Crashed}, P2 still in its run={r2.InRun}");
            ctx.Check(run1.Stopped && !r1.InRun && r1.CurrentZones == 1 && r1.BestTime == secondRun,
                $"…and the crash stops P1's run with its zone counted and its best kept: stopped={run1.Stopped}, in a run={r1.InRun}, zones {r1.CurrentZones}, best {r1.BestTime}");

            // P1's pane watches P2 once the crash camera's time has run; P2's own pane flies on.
            var watcher = cameras.Count == 1 ? cameras[0] : null;
            ctx.Check(onCrashCamera && p1.Spectating && p1.CameraOwned && ReferenceEquals(watcher?.Follow, p2)
                    && !p2.Spectating && !p2.CameraOwned,
                $"P1's pane holds the crash camera for its time, then spectates P2, still in its run, while P2's pane flies on: crash camera first={onCrashCamera}, spectating={p1.Spectating}, following P2={ReferenceEquals(watcher?.Follow, p2)}, P2 spectating={p2.Spectating}");
            ctx.Check(!hudOnCrashCamera && p1Hud.IsVisibleInTree() && p1Hud.StatusShown && p1Hud.Race == race
                    && p1Hud.WatchingLine == $"WATCHING {r2.Callsign}" && p1.PilotHud.TargetHud is not { Visible: true }
                    && p1.PilotHud.MessageStack is not { Visible: true },
                $"the crash camera hides P1's run HUD, and spectating brings it back over the wreck alone, the race clock and the racer watched: on the crash camera={hudOnCrashCamera}, spectating={p1Hud.IsVisibleInTree()}, '{p1Hud.WatchingLine}', target HUD={p1.PilotHud.TargetHud?.Visible}, message stack={p1.PilotHud.MessageStack?.Visible}");
            var offered = watcher?.LockCandidates?.Invoke().ToList();
            watcher?.FollowNode(null);
            watcher?.PressLockForTest();
            ctx.Check(offered is { Count: 1 } && ReferenceEquals(offered[0], p2) && ReferenceEquals(watcher!.Follow, p2),
                $"P1's target key cycles over the racers still in a run, P2 alone, and locks back onto it once released: {offered?.Count} offered, following P2={ReferenceEquals(watcher?.Follow, p2)}");

            // P2's run starts at its GO, after time up, and counts.
            while (p2.StartCount.Running)
            {
                Frame();
            }
            Frame();
            ctx.Check(r2.InRun && !r2.OnApproach && r2.RunsStarted == p2Started + 1 && run2.Elapsed == Dt && race.Phase == StuntRacePhase.FinalRun,
                $"P2's run starts at its own GO in the final run and the race counts it: runs started {r2.RunsStarted - p2Started}, on its approach={r2.OnApproach}, clock {run2.Elapsed:0.0000} s, {race.Phase}");

            // P2 completes its final run faster than P1's best; the race ends on it.
            for (int k = 0; k < run2.TotalCount; k++)
            {
                Frames(2);
                ClearZone(run2, run2.Zones[k]);
            }
            var p2Splits = run2.Zones.Select(z => (float?)z.CompletedAt).ToList();
            ctx.Check(race.Ended && r2.BestTime == run2.Elapsed && run2.Elapsed < secondRun && board.Visible && pause.Halted,
                $"P2's final run counts, {StuntMission.FormatTime(run2.Elapsed)}, and its finish ends the race on the board: ended={race.Ended} board={board.Visible} halted={pause.Halted}");
            ctx.Check(board.Rows.Count == 2 && board.Rows[0].StartsWith("1st  P2", StringComparison.Ordinal)
                    && board.Rows[1].StartsWith("2nd  P1", StringComparison.Ordinal),
                $"the board ranks by best run, P2 first though it finished last: {string.Join(" | ", board.Rows)}");
            ctx.Check(r2.Splits.SequenceEqual(p2Splits) && r1.Splits.SequenceEqual(p1Splits),
                $"…and carries each pilot's best-run splits: P2 {string.Join(",", r2.Splits.Select(s => s?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)))}");

            // A new window's hand-back: P1's pane is its own again and the spectator goes.
            watch.HandBack();
            ctx.Check(!p1.Spectating && !p1.CameraOwned && cameras.Count == 0 && watcher?.IsQueuedForDeletion() == true,
                $"a new window hands P1's pane back: spectating={p1.Spectating}, camera owned={p1.CameraOwned}, {cameras.Count} spectator(s)");
        }
        finally
        {
            foreach (var camera in cameras)
            {
                camera.Free();
            }

            board.Free();
            var built = rigs.Select(rig => rig.Controller).Where(c => c != null).ToArray();
            roster.ClearMembership();
            foreach (var controller in built)
            {
                controller!.Free();
            }

            pane.Free();
            pool.Free();
            textures.Dispose();
        }

        ctx.Note($"a two-seat window ranked by best run, with a restart each and a final run");
    }

    [Suite("stunt-race-spectate",
        "three seats built through the session's roster over C1/IA1's zones, each in its own pane: P3 "
        + "completes a run before time up and, past its crash camera's time, keeps its pane (the control); "
        + "at time up P3 is between runs and P1 and P2 fly on in theirs, so past its crash camera's time "
        + "P3's pane spectates one of them with its own aeroplane taking no input, and its target key "
        + "offers P1 and P2 alone and cycles between them; P3's run HUD stays up alone and names the racer "
        + "watched, following the key; when P1 crashes P3's spectator and its name move on to "
        + "P2 and P1's pane spectates P2; P2's finish ends the race, which gives P3 its controls back "
        + "on the ending itself, and the hand-back returns every pane")]
    internal static void ARaceWatcherFollowsTheRacersStillInARun(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var chapterGamez = ctx.ChapterGamez("C1");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "IA1");
        ctx.RequireData(chapterGamez, $"C1 gamez");
        ctx.RequireData(missionZrdr, $"C1/IA1 zrdr");
        ctx.RequireMessages();
        var zones = StuntMission.Load(chapterGamez!, missionZrdr, ctx.Data.Messages);
        if (zones is not { TotalCount: >= 2 })
        {
            throw new SuiteSkippedException($"C1/IA1 loads fewer than two danger zones");
        }

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var pane = new SubViewport();
        ctx.Host.AddChild(pane);
        var rigs = Enumerable.Range(0, 3).Select(i =>
        {
            var camera = new Camera3D();
            pane.AddChild(camera);
            return new PlayerRig { Index = i, Camera = camera, HudParent = pane, Viewport = pane };
        }).ToArray();
        var race = new StuntRace(WindowSeconds, zones.TotalCount);
        var spec = SessionSpec.Parse(new[] { "--no-pads" });
        var roster = new FlightRoster(FlightRosterPolicy.From(spec),
            new LiveryResolver(spec.Aircraft, ctx.DataRoot),
            new WorldEffectsFactory(spec, ctx.Host, () => Vector3.Zero), ctx.Host,
            SuiteConstants.AircraftResources(ctx, planesGamez, textures, ctx.Data.Messages, _ => new CamParams()),
            new FlightWorldBindings
            {
                Projectiles = pool,
                Gamez = planesGamez,
                ChapterZrdr = ctx.ChapterZrdr("C1"),
            },
            new HumanRosterBindings { RigCount = rigs.Length, Rigs = rigs, PauseState = new PauseState(), StuntZones = zones, Race = race },
            new ApartStarts());
        var cameras = new List<SpectatorCamera>();
        var watch = new RaceSpectate(race, panes: rigs, seats: rigs, ctx.Host, cameras);
        try
        {
            roster.BuildPlayers(rigs);
            var seats = rigs.Select(r => r.Controller).ToArray();
            if (seats.Any(s => s?.Modes.Stunt == null))
            {
                ctx.Check(false, $"all three seats were built with a stunt run");
                return;
            }

            var (p1, p2, p3) = (seats[0]!, seats[1]!, seats[2]!);
            foreach (var seat in new[] { p1, p2, p3 })
            {
                seat.Seat.UseKeyboard = false;
                seat.Seat.PadDevices = Array.Empty<int>();
                seat.Rule = seat.Rule with { AutoRespawnAfter = WatchFrames * Dt };
            }

            void Frames(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    foreach (var seat in new[] { p1, p2, p3 })
                    {
                        seat.SimStep(Dt);
                    }

                    race.Advance(Dt);
                    watch.Step(Dt);
                }
            }

            // No count: each run's clock starts on the first step, inside the open window.
            race.BeginOpening(0f);
            Frames(2);
            foreach (var zone in p3.Modes.Stunt!.Zones)
            {
                ClearZone(p3.Modes.Stunt, zone);
            }

            Frames(WatchFrames + 2);
            ctx.Check(race.Phase == StuntRacePhase.Open && p3.Modes.Stunt.AllComplete && !race.Of(2)!.InRun && !p3.Spectating && cameras.Count == 0,
                $"ABLE-TO-FAIL CONTROL: before time up P3, its run complete and past its crash camera's time, keeps its pane: {race.Phase}, spectating={p3.Spectating}");

            race.Advance(race.TimeLeft);
            Frames(WatchFrames + 2);
            var watcher = cameras.Count == 1 ? cameras[0] : null;
            var offered = watcher?.LockCandidates?.Invoke().ToList();
            ctx.Check(race.Phase == StuntRacePhase.FinalRun && race.Of(0)!.InRun && race.Of(1)!.InRun && p3.Spectating
                      && !p3.Crashed && p3.ControlHold == FlightControlHold.All && !p1.Spectating && !p2.Spectating
                      && (ReferenceEquals(watcher?.Follow, p1) || ReferenceEquals(watcher?.Follow, p2)),
                $"P3, between runs at time up, spectates a racer still in a run once its crash camera's time has run, its own aeroplane flying on held: {race.Phase}, spectating={p3.Spectating}, hold {p3.ControlHold}, following P{(watcher?.Follow as FlightController)?.PlayerIndex + 1}");

            var first = watcher?.Follow;
            var p3Hud = p3.PilotHud.StuntRun!;
            string? firstName = p3Hud.WatchingLine;
            watcher?.PressLockForTest();
            var second = watcher?.Follow;
            string? secondName = p3Hud.WatchingLine;
            watcher?.PressLockForTest();
            ctx.Check(offered is { Count: 2 } && offered.Contains(p1) && offered.Contains(p2)
                      && second != null && !ReferenceEquals(second, first) && (ReferenceEquals(second, p1) || ReferenceEquals(second, p2))
                      && ReferenceEquals(watcher!.Follow, first),
                $"P3's target key offers P1 and P2 alone, not its own aeroplane still flying, and cycles between them and back: {offered?.Count} offered, P{(first as FlightController)?.PlayerIndex + 1} to P{(second as FlightController)?.PlayerIndex + 1}");
            string Named(Node3D? racer) => $"WATCHING {race.Of((racer as FlightController)?.PlayerIndex ?? -1)?.Callsign}";
            ctx.Check(p3Hud.IsVisibleInTree() && p3Hud.StatusShown && p3Hud.Race == race && p3.PilotHud.TargetHud is not { Visible: true }
                      && p3.PilotHud.MessageStack is not { Visible: true }
                      && firstName == Named(first) && secondName == Named(second) && p3Hud.WatchingLine == firstName,
                $"P3's spectating pane keeps its run HUD alone, the race clock, and names the racer watched, the name following the target key: drawn={p3Hud.IsVisibleInTree()}, '{firstName}' then '{secondName}' then '{p3Hud.WatchingLine}', target HUD={p3.PilotHud.TargetHud?.Visible}, message stack={p3.PilotHud.MessageStack?.Visible}");

            // A quarter pane of a 2560x1440 window, the tightest: its HUD scale is the pane factor, sqrt(1/2).
            float quarter = Mathf.Sqrt(0.5f);
            float lineHeight = ChromeType.Face(p3Hud).GetHeight(StuntRunHud.StatusFontSize(quarter));
            float watchingBottom = StuntRunHud.LineTop(2, quarter, lineHeight) + lineHeight;
            float firstSlot = HudMessages.SlotAnchor(new Vector2(1280f, 720f), 0, quarter).Y;
            ctx.Check(watchingBottom < firstSlot,
                $"on a quarter pane the WATCHING line ends above the first message slot: bottom {watchingBottom:0.0} px, slot {firstSlot:0.0} px, line {lineHeight:0.0} px");
            ctx.Note($"quarter pane: WATCHING line bottom {watchingBottom:0.0} px, first message slot {firstSlot:0.0} px");

            // Full screen the race's own lines are the whole top block; in the quarter pane the message
            // stack reaches lower. Drawn or not, the lines count alike, so P1's flying pane agrees.
            var window = new Vector2(2560f, 1440f);
            var face = ChromeType.Face(p3Hud);
            float fullLine = face.GetHeight(StuntRunHud.StatusFontSize(1f));
            float fullBlock = SubtitleLine.TopBlockEnd(window, window, p3Hud.StatusLines, 1f, fullLine, face.GetHeight(HudMessages.FontSize(1f)));
            float paneBlock = SubtitleLine.TopBlockEnd(new Vector2(1280f, 720f), window, p3Hud.StatusLines, quarter, lineHeight, face.GetHeight(HudMessages.FontSize(quarter)));
            float lastSlot = HudMessages.SlotAnchor(new Vector2(1280f, 720f), HudMessages.Slots - 1, quarter).Y;
            ctx.Check(p3Hud.StatusLines == 3 && p1.PilotHud.StuntRun!.StatusLines == 3
                      && fullBlock >= StuntRunHud.LineTop(2, 1f, fullLine) + fullLine && paneBlock > lastSlot && paneBlock > watchingBottom,
                $"a High subtitle hangs below the WATCHING line full screen and below the last message slot on a quarter pane: {p3Hud.StatusLines} lines watching, {p1.PilotHud.StuntRun!.StatusLines} flying, blocks end {fullBlock:0.0} px and {paneBlock:0.0} px");

            watcher?.FollowNode(p1);
            p1.DebugForceCrash();
            Frames(WatchFrames + 2);
            var p1Watcher = cameras.Count == 2 ? cameras[1] : null;
            ctx.Check(!race.Of(0)!.InRun && ReferenceEquals(watcher?.Follow, p2) && p1.Spectating && ReferenceEquals(p1Watcher?.Follow, p2)
                      && p3Hud.WatchingLine == Named(p2) && p1.PilotHud.StuntRun!.WatchingLine == Named(p2),
                $"P1's crash stops its run, P3's spectator moves on to P2 and its name with it, and P1's pane spectates P2: P3 following P{(watcher?.Follow as FlightController)?.PlayerIndex + 1} '{p3Hud.WatchingLine}', P1 spectating={p1.Spectating}");

            // The finish ends the race inside the zone's own test, outside any step.
            foreach (var zone in p2.Modes.Stunt!.Zones)
            {
                ClearZone(p2.Modes.Stunt, zone);
            }

            ctx.Check(race.Ended && p3.ControlHold == FlightControlHold.None && p3.Spectating,
                $"P2's finish ends the race, and the ending itself gives P3 its controls back while it still watches: ended={race.Ended}, hold {p3.ControlHold}");

            watch.HandBack();
            ctx.Check(seats.All(s => !s!.Spectating && !s.CameraOwned && s.ControlHold == FlightControlHold.None) && cameras.Count == 0
                      && seats.All(s => !s!.PilotHud.SpectatorView && s.PilotHud.StuntRun!.WatchingLine == null),
                $"a new window hands every pane back, its run HUD naming nobody: spectating {string.Join("/", seats.Select(s => s!.Spectating))}, {cameras.Count} spectator(s), '{p3Hud.WatchingLine}'");
        }
        finally
        {
            foreach (var camera in cameras)
            {
                camera.Free();
            }

            var built = rigs.Select(rig => rig.Controller).Where(c => c != null).ToArray();
            roster.ClearMembership();
            foreach (var controller in built)
            {
                controller!.Free();
            }

            pane.Free();
            pool.Free();
            textures.Dispose();
        }

        ctx.Note($"three seats: a pilot between runs at time up watches the two still racing, cycling and moving on");
    }

    // Every stock airframe name, measured in the race table's row face at the authored page size,
    // fits the aircraft's box. Only a custom plane's name then scrolls there.
    internal static void WidestStockAirframeFits(TestContext ctx, BoardLine? line)
    {
        if (line == null)
        {
            return;
        }

        var fit = BoardFit.For(BoardFit.AuthoredWidth, BoardFit.AuthoredHeight);
        var view = new ComposedBoardView();
        try
        {
            var installed = line.Face is { } face ? view.Installed(face) : null;
            if (line.Face is { } missing && installed == null)
            {
                // Without the family the board sets its own wider face, and a long name scrolls.
                ctx.Note($"the row face {missing.Family} is not installed here, so the widest-name fit is not measured");
                return;
            }

            var font = installed ?? view.GetThemeDefaultFont();
            var measure = ComposedBoardView.MeasureBox(fit, font, line.Size);
            var (name, wide) = OriginalRosters.Airframes.Select(a => (a.Name, measure(a.Name, 100000f).X)).MaxBy(p => p.X);
            ctx.Note($"the widest stock airframe name, {name}, measures {wide:0.0} px");
            ctx.Check(wide > 0f && wide <= OriginalRaceTable.AircraftWidth,
                $"the widest stock airframe name, {name}, measures {wide:0.0} px in the row face, inside the aircraft's {OriginalRaceTable.AircraftWidth:0} px box");
        }
        finally
        {
            view.Free();
        }
    }

    [Suite("stunt-race-boards",
        "the session's race board: Original builds the lobby-scores board over "
        + "the install's art and strings, which wakes on the race's end with the sim halted, ranks "
        + "the field on the scores page with each pilot's splits, the pilot's box stopping short of the "
        + "aircraft's, both scrolling when wider and every stock airframe name fitting its box, rests on Photo Mode and offers "
        + "Restart and Back; Restart retires it and releases the clock, the pointer fires Back and "
        + "Photo Mode, and a sixteen-pilot field scrolls the scores page and the splits to the sixteenth "
        + "pilot by their arrows under the pointer and the pad, and by the wheel and a thumb drag; a nineteen-entry course "
        + "stands ten zones across in columns every time fits, the names fixed and the heading over its column, and its "
        + "zone bar's arrows, the wheel and the thumb reach every pilot's split at every zone; an install missing the art keeps the chrome board, its gap column headed GAP and its exit row reading Back from the menu and "
        + "Quit Game from the command line, which the Original board follows too")]
    internal static void StuntRaceBoards(TestContext ctx)
    {
        MenuSuiteHost.RequireRof(ctx, "ASSETS/GRAPHICS/" + OriginalRaceTable.PageArt, $"the lobby's scores page art");
        MenuSuiteHost.RequireRof(ctx, RofFiles.UiStringsFile, $"ui_strings.json");
        string[] zoneNames = { "Pier", "Bridge", "Tower" };
        var built = new List<Node>();

        // One race board built the way a session builds it, over a data root and a launch kind.
        (Control Board, StuntRace Race, PauseState Pause) Build(string dataRoot, bool menuDriven, Action exit, int pilots = 3,
            string[]? zones = null)
        {
            zones ??= zoneNames;
            var race = new StuntRace(60f, zones.Length);
            race.Add(0, "Bloodhawk");
            race.Add(1, "Kestrel");
            race.Add(2, "Hoplite");
            for (int seat = 3; seat < pilots; seat++)
            {
                race.Add(seat, "Fury");
            }

            race.BeginOpening(0f);
            var pause = new PauseState();
            var boards = new Launch.SessionBoards(new Launch.SessionBoards.Inputs
            {
                Spec = SessionSpec.Parse(new[] { "--no-pads" }),
                MenuDriven = menuDriven,
                Exit = exit,
                Restart = () => { },
                WorldRoot = ctx.Host,
                Rigs = Array.Empty<PlayerRig>(),
                NetSeats = Array.Empty<Net.NetSeat>(),
                PauseState = pause,
                LockCandidates = () => Array.Empty<Node3D>(),
                DataRoot = dataRoot,
            });
            var board = boards.BuildRaceBoard(race, zones, "C1   ·   Stunt Flying", () =>
            {
                race.Rerun();
                race.BeginOpening(0f);
            });
            built.Add(board.GetParent());
            return (board, race, pause);
        }

        void Fly(StuntRace race, int index, float[] at)
        {
            race.RunStarted(index);
            for (int zone = 0; zone < at.Length; zone++)
            {
                race.ZoneCleared(index, zone, at[zone]);
            }

            race.RunFinished(index, at[^1]);
        }

        // P2 fastest, P1 second, P3 one zone and no completed run; the window then runs out.
        void End(StuntRace race)
        {
            Fly(race, 0, new[] { 3f, 6f, 9.5f });
            Fly(race, 1, new[] { 2f, 5f, 8f });
            race.RunStarted(2);
            race.ZoneCleared(2, 2, 4f);
            race.RunAbandoned(2);
            race.Advance(61f);
        }

        try
        {
            int exits = 0, photos = 0;
            var (control, race, pause) = Build(ctx.DataRoot, menuDriven: true, () => exits++);
            if (control is not OriginalRaceBoard board)
            {
                ctx.Check(false, $"the Original presentation builds the lobby-scores board, not {control.GetType().Name}");
                return;
            }

            board.PhotoMode = () => photos++;
            End(race);
            var shown = board.Shown;
            ctx.Check(board.Visible && pause.Halted && race.Ended && shown != null,
                $"the race's end wakes the Original board with the sim halted: visible={board.Visible} halted={pause.Halted} composed={shown != null}");
            ctx.Check(board.Rows.Count == 3 && board.Rows[0].StartsWith("1st  P2  Kestrel  0:08.0", StringComparison.Ordinal)
                    && board.Rows[1].StartsWith("2nd  P1  Bloodhawk  0:09.5  +1.5  1/1", StringComparison.Ordinal)
                    && board.Rows[2].StartsWith("3rd  P3  Hoplite  1/3  at 0:04.0  0/1", StringComparison.Ordinal),
                $"the board ranks the field by best run: {string.Join(" | ", board.Rows)}");
            if (shown == null)
            {
                return;
            }

            var pilot = shown.Lines.FirstOrDefault(l => l.Text == "Pilot");
            var leader = shown.Lines.FirstOrDefault(l => l.Text == "1st  P2");
            ctx.Check(shown.Backdrop.Any(p => p.Art.Name == OriginalRaceTable.PageArt && p.X == 314f && p.Y == 26f)
                    && pilot is { X: 335f, Y: 69f, Face: not null } && leader is { X: 338f, Y: 95f, Face: not null },
                $"the standings stand on the scores page at its tab corner in the install's faces: header at ({pilot?.X}, {pilot?.Y}) face {pilot?.Face}, leader at ({leader?.X}, {leader?.Y}) face {leader?.Face}");
            var plane = shown.Lines.FirstOrDefault(l => l.Text == "Kestrel" && l.Y == leader?.Y);
            ctx.Check(leader is { Marquee: true } && plane is { Marquee: true, Justify: BoardJustify.Right, Width: OriginalRaceTable.AircraftWidth }
                    && leader.X + leader.Width + OriginalRaceTable.PilotGap <= plane.X,
                $"the pilot's box stops short of the aircraft's and both scroll when wider: pilot {leader?.X}+{leader?.Width}, aircraft {plane?.X}+{plane?.Width}");
            WidestStockAirframeFits(ctx, plane);
            var p1Splits = shown.Lines.Where(l => l.Y == 413f && l.X >= 134f).Select(l => l.Text).ToList();
            ctx.Check(p1Splits.SequenceEqual(new[] { "0:03.0", "0:06.0", "0:09.5" }),
                $"P1's best-run splits fill its line of the chat pane: {string.Join(", ", p1Splits)}");
            var menu = board.Menu;
            ctx.Check(menu != null && menu.Index == 0
                    && menu.Items.Select(i => i.Label).SequenceEqual(new[] { "Photo Mode", "Restart", "Back" })
                    && shown.Lines.Any(l => l.Text == "Back" && l.X == 655f),
                $"the board rests on Photo Mode and offers Restart and Back, Back on Leave Game's plaque: {string.Join(", ", menu?.Items.Select(i => i.Label) ?? Array.Empty<string>())}");
            if (menu == null)
            {
                return;
            }

            // Restart from the menu: a new window clears the end, which retires the board.
            menu.Handle(1, accept: false, back: false);
            menu.Handle(0, accept: true, back: false);
            board._Process(Dt);
            ctx.Check(!race.Ended && !board.Visible && !pause.Halted,
                $"Restart opens a new window and the board retires, releasing the clock: ended={race.Ended} visible={board.Visible} halted={pause.Halted}");

            // The next end raises a fresh menu on Photo Mode; player 1's pointer fires Back, then Photo Mode.
            End(race);
            var (bx, by, bw, bh) = OriginalRaceResults.SlotRect(OriginalRaceResults.ExitRow);
            var (px, py, pw, ph) = OriginalRaceResults.SlotRect(OriginalRaceResults.PhotoRow);
            void Point(float x, float y, bool pressed)
            {
                board.PointerSource = () => (x, y, pressed);
                board._Process(Dt);
            }

            int indexAfterEnd = board.Menu?.Index ?? -1;
            Point(bx + (bw / 2f), by + (bh / 2f), false);
            Point(bx + (bw / 2f), by + (bh / 2f), true);
            Point(bx + (bw / 2f), by + (bh / 2f), false);
            Point(px + (pw / 2f), py + (ph / 2f), false);
            Point(px + (pw / 2f), py + (ph / 2f), true);
            Point(px + (pw / 2f), py + (ph / 2f), false);
            ctx.Check(board.Visible && indexAfterEnd == 0 && exits == 1 && photos == 1,
                $"the pointer fires Back and Photo Mode on their plaques: rested on {indexAfterEnd}, {exits} exit(s), {photos} photo(s)");
            ScrollTheWideField(ctx, Build(ctx.DataRoot, menuDriven: true, () => { }, pilots: 16), Fly);
            var longCourse = Enumerable.Range(1, LongCourseEntries).Select(entry => $"Entry {entry}").ToArray();
            ScrollTheLongCourse(ctx, Build(ctx.DataRoot, menuDriven: true, () => { }, pilots: 16, zones: longCourse), Fly);

            // A root without the art keeps the chrome board; its exit row reads Back from the menu, Quit
            // Game otherwise.
            string noArt = Path.Combine(ctx.ScratchDir, "stunt-race-boards-no-art");
            Directory.CreateDirectory(noArt);
            string chromeHeaders = "";
            string ChromeExit(bool menuDriven)
            {
                var (chrome, chromeRace, _) = Build(noArt, menuDriven, () => { });
                End(chromeRace);
                if (chrome.FindChildren("*", nameof(GridContainer), true, false).FirstOrDefault() is { } grid)
                {
                    chromeHeaders = string.Join("|", grid.GetChildren().Take(6).Select(c => (c as Label)?.Text));
                }

                return chrome is StuntRaceBoard { StandardMenu: { } standard } ? standard.Items[^1].Label : $"no chrome board ({chrome.GetType().Name})";
            }

            string chromeMenu = ChromeExit(true), chromeCli = ChromeExit(false);
            ctx.Check(chromeHeaders == "|PILOT|AIRCRAFT|BEST|GAP|RUNS",
                $"the chrome board heads every column but the place, the gap's included: {chromeHeaders}");
            var (cli, cliRace, _) = Build(ctx.DataRoot, menuDriven: false, () => { });
            End(cliRace);
            string originalCli = (cli as OriginalRaceBoard)?.Menu?.Items[^1].Label ?? "none";
            ctx.Check(chromeMenu == "Back" && chromeCli == "Quit Game" && originalCli == "Quit Game",
                $"the chrome board offers Back from the menu ({chromeMenu}) and Quit Game from the command line ({chromeCli}); the Original board's command-line exit reads {originalCli}");
        }
        finally
        {
            foreach (var node in built)
            {
                node.Free();
            }
        }

        ctx.Note($"the Original race board's rows, splits and actions, and both boards' exit rows");
    }

    [Suite("stunt-race-no-lives",
        "an Instant Action stunt race on two seats built through the session's roster over C1/IA1, "
        + "its end wired by the director over a two-life def: P1 crashes three times and both crash "
        + "together, and every crash returns its pilot after the crash camera with no life spent, "
        + "nobody spectating, the mission never lost and no wrap-up due; the control, the same "
        + "director wiring with no race over P1 alone on one life, loses on its first crash into "
        + "spectate and hands the wrap-up to the menu once after the hold")]
    internal static void StuntRaceSpendsNoLives(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var chapterGamez = ctx.ChapterGamez("C1");
        ZrdrSet missionZrdr = ctx.MissionZrdr("C1", "IA1");
        ctx.RequireData(chapterGamez, $"C1 gamez");
        ctx.RequireData(missionZrdr, $"C1/IA1 zrdr");
        ctx.RequireMessages();
        var zones = StuntMission.Load(chapterGamez!, missionZrdr, ctx.Data.Messages);
        if (zones is not { TotalCount: >= 1 })
        {
            throw new SuiteSkippedException($"C1/IA1 loads no danger zone");
        }

        const float RespawnDelay = 0.5f;
        int respawnFrames = Mathf.CeilToInt(RespawnDelay / Dt) + 30;
        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var world = new Node3D();
        ctx.Host.AddChild(world);
        var pane = new SubViewport();
        ctx.Host.AddChild(pane);
        var rigs = new List<PlayerRig>
        {
            new PlayerRig { Index = 0, Camera = ctx.Camera, HudParent = pane, Viewport = pane },
            new PlayerRig { Index = 1, Camera = ctx.Camera, HudParent = pane, Viewport = pane },
        };
        var race = new StuntRace(600f, zones.TotalCount);
        var pause = new PauseState();
        var spec = SessionSpec.Parse(new[] { "--no-pads" });
        var roster = new FlightRoster(FlightRosterPolicy.From(spec),
            new LiveryResolver(spec.Aircraft, ctx.DataRoot),
            new WorldEffectsFactory(spec, ctx.Host, () => Vector3.Zero), ctx.Host,
            SuiteConstants.AircraftResources(ctx, planesGamez, textures, ctx.Data.Messages, _ => new CamParams()),
            new FlightWorldBindings
            {
                Projectiles = pool,
                Gamez = planesGamez,
                ChapterZrdr = ctx.ChapterZrdr("C1"),
            },
            new HumanRosterBindings
            {
                RigCount = rigs.Count,
                Rigs = rigs,
                PauseState = pause,
                StuntZones = zones,
                Race = race,
            }, new ApartStarts());

        // The director as the session builds it over an --ia= def, its end wired as GameSession
        // wires it. The Original ending's menu hand-off stands in for the board.
        InstantActionDirector? Director(string tag, int? lives, List<PlayerRig> seats, StuntRace? withRace, List<IaWrapupSnapshot> wrapups)
        {
            InstantActionSuites.EndDef(ctx, tag, "stunt_flying", lives);
            var iaSpec = SessionSpec.Parse(new[] { "--no-pads", $"--ia={Path.Combine(ctx.ScratchDir, $"ia-end-{tag}.json")}" });
            var director = InstantActionDirector.TryCreate(iaSpec);
            if (director == null)
            {
                return null;
            }

            director.SeatRigsForTest(seats);
            director.WireEndConditions(new InstantActionDirector.EndConditionInputs
            {
                StuntZones = zones,
                Race = withRace,
                Projectiles = pool,
                WorldRoot = world,
                SpectatorCameras = new List<SpectatorCamera>(),
                LockCandidates = () => Array.Empty<Node3D>(),
                RespawnDelay = RespawnDelay,
                WrapupToMenu = wrapups.Add,
            });
            return director;
        }

        try
        {
            roster.BuildPlayers(rigs);
            if (rigs[0].Controller is not { Modes.Stunt: not null } p1 || rigs[1].Controller is not { Modes.Stunt: not null } p2)
            {
                ctx.Check(false, $"both seats were built with a stunt run");
                return;
            }

            foreach (var seat in new[] { p1, p2 })
            {
                seat.Seat.UseKeyboard = false;
                seat.Seat.PadDevices = Array.Empty<int>();
                seat.HoldActionForTest(InputAction.Respawn, false);
            }

            var raceWrapups = new List<IaWrapupSnapshot>();
            var raceDirector = Director("race-lives", 2, rigs, race, raceWrapups);
            ctx.Check(raceDirector != null, $"the director builds over the race's two-life def");
            if (raceDirector == null)
            {
                return;
            }

            var raceRule = RespawnRule.InstantAction(RespawnDelay, race: true);
            ctx.Check(p1.Rule == raceRule && p2.Rule == raceRule,
                $"both seats carry Instant Action's race rule, in-flight respawn live (P1 {p1.Rule}, P2 {p2.Rule})");

            var mission = raceDirector.Runtime;
            race.BeginOpening(0f);

            void Frames(int n, InstantActionDirector director)
            {
                for (int i = 0; i < n; i++)
                {
                    p1.SimStep(Dt);
                    p2.SimStep(Dt);
                    race.Advance(Dt);
                    director.Step(Dt);
                }
            }

            ctx.Check(mission.Def.Lives == 2 && mission.LivesWaived && mission.PilotCount == 2,
                $"the race waives the def's {mission.Def.Lives} lives over both seats: waived={mission.LivesWaived}, {mission.PilotCount} seat(s)");

            // P1 crashes more times than it has lives, each time back after the crash camera.
            bool allBack = true;
            for (int crash = 1; crash <= 3; crash++)
            {
                p1.DebugForceCrash();
                bool down = p1.Crashed;
                Frames(respawnFrames, raceDirector);
                allBack &= down && !p1.Crashed && !p1.Spectating;
            }

            ctx.Check(allBack && mission.LivesLeft(0) == 2 && !mission.IsSpectating(0) && !mission.Ended,
                $"three crashes on two lives each return P1 with none spent: back={allBack}, lives {mission.LivesLeft(0)}, spectating={mission.IsSpectating(0)}, {mission.Outcome}");

            // Both down at once, the case that loses a mission spending lives.
            p1.DebugForceCrash();
            p2.DebugForceCrash();
            bool bothDown = p1.Crashed && p2.Crashed;
            Frames(respawnFrames, raceDirector);
            Frames(Mathf.CeilToInt(InstantActionRuntime.WrapupHoldS / Dt) + 10, raceDirector);
            ctx.Check(bothDown && !p1.Crashed && !p2.Crashed && !p1.Spectating && !p2.Spectating
                    && mission.Outcome == InstantActionOutcome.Running && raceWrapups.Count == 0,
                $"both crashing together lose nothing and end nothing: back={!p1.Crashed}/{!p2.Crashed}, {mission.Outcome}, {raceWrapups.Count} wrap-up(s), lives {mission.LivesLeft(0)}/{mission.LivesLeft(1)}");

            // The control: the same wiring with no race, P1 alone on the default one life.
            p1.Modes.Race = null;
            var soloWrapups = new List<IaWrapupSnapshot>();
            var soloDirector = Director("solo-lives", null, new List<PlayerRig> { rigs[0] }, null, soloWrapups);
            ctx.Check(soloDirector != null, $"the director builds over the solo run's one-life def");
            if (soloDirector == null)
            {
                return;
            }

            ctx.Check(p1.Rule == RespawnRule.InstantAction(RespawnDelay, race: false),
                $"with no race the seat carries Instant Action's lives rule, in-flight respawn refused ({p1.Rule})");

            var solo = soloDirector.Runtime;
            p1.DebugForceCrash();
            Frames(respawnFrames, soloDirector);
            ctx.Check(!solo.LivesWaived && solo.Outcome == InstantActionOutcome.Lost && p1.Spectating && p1.Crashed,
                $"the control's solo run on one life loses on its first crash into spectate: waived={solo.LivesWaived}, {solo.Outcome}, spectating={p1.Spectating}");
            Frames(Mathf.CeilToInt(InstantActionRuntime.WrapupHoldS / Dt) + 10, soloDirector);
            ctx.Check(soloWrapups.Count == 1 && soloWrapups[0] is { Won: false },
                $"and hands its wrap-up to the menu once after the hold: {soloWrapups.Count} wrap-up(s)");
        }
        finally
        {
            var built = rigs.Select(rig => rig.Controller).Where(c => c != null).ToArray();
            roster.ClearMembership();
            foreach (var controller in built)
            {
                controller!.Free();
            }

            world.Free();
            pane.Free();
            pool.Free();
            textures.Dispose();
        }

        ctx.Note($"a race's crashes cost time alone; the solo control still loses on its last life");
    }

    // Both gates of a zone crossed green to red on the run itself, each along its own axis, the
    // respawn suites' own crossing. A fresh segment follows, so the next step is not tested from it.
    internal static void ClearZone(StuntMission run, StuntZone zone)
    {
        var travel = (zone.RedGate.Center - zone.GreenGate.Center).Normalized();
        foreach (var gate in new[] { zone.GreenGate, zone.RedGate })
        {
            var along = gate.Normal * (gate.Normal.Dot(travel) < 0f ? -20f : 20f);
            run.Relocated();
            run.Update(gate.Center - along);
            run.Update(gate.Center + along);
        }

        run.Relocated();
    }

    // Sixteen pilots finishing in seat order, P1 fastest. The scroll arrows join the menu after the
    // plaques. The pointer on the scores page's down arrow reaches the sixteenth pilot, and so does
    // the pad's Accept on the splits' one.
    private static void ScrollTheWideField(TestContext ctx, (Control Board, StuntRace Race, PauseState Pause) built,
        Action<StuntRace, int, float[]> fly)
    {
        if (built.Board is not OriginalRaceBoard board)
        {
            ctx.Check(false, $"the wide field builds the Original board, not {built.Board.GetType().Name}");
            return;
        }

        for (int seat = 0; seat < 16; seat++)
        {
            fly(built.Race, seat, new[] { 1f + seat, 2f + seat, 3f + seat });
        }

        built.Race.Advance(61f);
        var menu = board.Menu;
        ctx.Check(menu?.Items.Count == 7 && menu.Items.Skip(3).All(i => i.Item == BoardMenuItem.Scroll)
                  && board.Shown?.Lines.Any(l => l.Text == "16th  P16") == false,
            $"sixteen pilots add both lists' arrows after the plaques and cut the page at ten ({menu?.Items.Count} rows)");
        if (menu == null)
        {
            return;
        }

        var (x, y, w, h) = OriginalRaceResults.SlotRect(OriginalRaceResults.ScoresDownRow);
        foreach (bool pressed in new[] { false }.Concat(Enumerable.Repeat(new[] { true, false }, 8).SelectMany(p => p)))
        {
            board.PointerSource = () => (x + (w / 2f), y + (h / 2f), pressed);
            board._Process(Dt);
        }

        ctx.Check(board.Shown?.Lines.Any(l => l.Text == "16th  P16" && l.Y == 26f + 69f + (9 * 20f)) == true,
            $"eight clicks on the scores page's down arrow bring the sixteenth pilot onto its last row");

        board.PointerSource = () => null;
        menu.MoveTo(OriginalRaceResults.Slots(board.Sheet!).ToList().IndexOf(OriginalRaceResults.SplitsDownRow));
        for (int press = 0; press < 12; press++)
        {
            menu.Handle(0, accept: true, back: false);
        }

        ctx.Check(board.Shown?.Lines.Any(l => l.Text == "P16" && l.X == 38f && l.Y == 373f + (7 * 20f)) == true,
            $"and Accept on the chat pane's down arrow brings P16's splits onto its last line");
        WheelAndDragTheWideField(ctx, board, menu);
    }

    // Both lists at their foot. A wheel notch over each moves that list one row up and a notch over
    // the zone key moves neither. One on the pane's foot, where no zone bar stands, moves the splits.
    // A thumb dragged a third of its free run moves a third of the rows.
    // An arrow still moves a list one row after the drags.
    private static void WheelAndDragTheWideField(TestContext ctx, OriginalRaceBoard board, BoardMenu menu)
    {
        var sheet = board.Sheet!;
        var start = board.Tops;
        var tops = new List<(int Scores, int Splits, int Zones)>();
        foreach (var (x, y) in new[] { (400f, 150f), (200f, 450f), (100f, 150f), (400f, 535f) })
        {
            board.PointerSource = () => (x, y, false);
            board.WheelSource = () => -1;
            board._Process(Dt);
            board.WheelSource = () => 0;
            tops.Add(board.Tops);
        }

        ctx.Check(start == (6, 9, 0) && tops.SequenceEqual(new[] { (5, 9, 0), (5, 8, 0), (5, 8, 0), (5, 7, 0) }),
            $"a wheel notch moves the scores page, then the splits, one row each, one over the zone key neither, and one on the pane's foot, where no zone bar stands, moves the splits: from {start} to {string.Join(", ", tops)}");

        var dragged = new List<int>();
        foreach (bool splits in new[] { false, true })
        {
            foreach (float share in new[] { -1f, 1f / 3f })
            {
                var w = OriginalRaceResults.Window(sheet, splits ? RaceResultsList.Splits : RaceResultsList.Scores, splits ? board.Tops.Splits : board.Tops.Scores);
                float x = w.ThumbX + (w.ThumbWidth / 2f), y = w.ThumbY + (w.ThumbHeight / 2f);
                float dy = share * (w.TrackHeight - w.ThumbHeight);
                foreach (var (at, pressed) in new[] { (y, false), (y, true), (y + dy, true), (y + dy, false) })
                {
                    board.PointerSource = () => (x, at, pressed);
                    board._Process(Dt);
                }

                dragged.Add(splits ? board.Tops.Splits : board.Tops.Scores);
            }
        }

        ctx.Check(dragged.SequenceEqual(new[] { 0, 2, 0, 3 }) && board.Visible,
            $"each thumb dragged to the track's head shows the first row, and a third of its run down a third of the rows (6 and 9): {string.Join(", ", dragged)}");

        board.PointerSource = () => null;
        menu.MoveTo(OriginalRaceResults.Slots(sheet).ToList().IndexOf(OriginalRaceResults.SplitsDownRow));
        menu.Handle(0, accept: true, back: false);
        ctx.Check(board.Tops == (2, 4, 0), $"the splits' down arrow still moves its list one row after the drags: {board.Tops}");
    }

    // The longest course under sixteen pilots. Its zones stand ten across in columns every time fits,
    // under a zone bar whose arrows join the menu last. The bar's arrows, the keyboard and pad's
    // Accept, the wheel and the thumb move the zones and the heading over them; the names stay fixed.
    // Walking both bars shows every pilot's split at every zone.
    private static void ScrollTheLongCourse(TestContext ctx, (Control Board, StuntRace Race, PauseState Pause) built,
        Action<StuntRace, int, float[]> fly)
    {
        if (built.Board is not OriginalRaceBoard board)
        {
            ctx.Check(false, $"the long course builds the Original board, not {built.Board.GetType().Name}");
            return;
        }

        for (int seat = 0; seat < 16; seat++)
        {
            fly(built.Race, seat, Enumerable.Range(1, LongCourseEntries).Select(zone => (zone * 3.1f) + (seat * 0.1f)).ToArray());
        }

        built.Race.Advance(61f);
        if (board.Menu is not { } menu || board.Sheet is not { } sheet)
        {
            ctx.Check(false, $"the long course's end raises the board");
            return;
        }

        var slots = OriginalRaceResults.Slots(sheet);
        ctx.Check(menu.Items.Count == 9 && slots.Skip(7).SequenceEqual(new[] { OriginalRaceResults.ZonesLeftRow, OriginalRaceResults.ZonesRightRow }),
            $"nineteen zones add the zone bar's two arrows after the other lists': {string.Join(",", slots)}");
        var walked = new List<int> { menu.Index };
        for (int step = 0; step < 8; step++)
        {
            menu.Handle(1, accept: false, back: false);
            walked.Add(menu.Index);
        }

        ctx.Check(walked.SequenceEqual(Enumerable.Range(0, 9)), $"the cursor walks every slot to the zone bar's right arrow: {string.Join(",", walked)}");

        var widest = board.Shown!.Lines.First(l => l.Text == "0:58.9") with { Text = "59:59.9" };
        ctx.Check(TextWidth(widest) <= OriginalRaceResults.SplitColumn,
            $"an hour's widest time measures {TextWidth(widest):0.0} px, inside the {OriginalRaceResults.SplitColumn} px column");

        // Every pilot's split at every zone, read off the board as both bars walk it.
        var seen = new HashSet<(string Pilot, int zone)>();
        var faults = new List<string>();
        var widths = new Dictionary<string, float>();
        float Width(BoardLine line) => widths.TryGetValue(line.Text, out float w) ? w : widths[line.Text] = TextWidth(line);
        void Read()
        {
            var shown = board.Shown!;
            var heading = shown.Lines.Where(l => l.Y == 373f && l.X >= 134f).OrderBy(l => l.X).ToList();
            var zones = heading.Select(l => int.Parse(l.Text, System.Globalization.CultureInfo.InvariantCulture)).ToList();
            foreach (var name in shown.Lines.Where(l => l.X == 38f && l.Y > 373f && l.Text.StartsWith('P')))
            {
                var cells = shown.Lines.Where(l => l.Y == name.Y && l.X >= 134f).OrderBy(l => l.X).ToList();
                for (int i = 0; i < cells.Count; i++)
                {
                    float right = i + 1 < cells.Count ? cells[i + 1].X : 759f;
                    bool fits = cells[i].X + cells[i].Width <= right && cells[i].Width >= Width(cells[i])
                                && i < heading.Count && heading[i].X == cells[i].X && heading[i].Width == cells[i].Width;
                    if (!fits)
                    {
                        faults.Add($"{name.Text} cell {i} at {cells[i].X}+{cells[i].Width}");
                    }

                    int seat = int.Parse(name.Text[1..], System.Globalization.CultureInfo.InvariantCulture) - 1;
                    if (i < zones.Count && cells[i].Text == StuntMission.FormatTime((zones[i] * 3.1f) + (seat * 0.1f)))
                    {
                        seen.Add((name.Text, zones[i]));
                    }
                }
            }
        }

        var (rx, ry, rw, rh) = OriginalRaceResults.SlotRect(OriginalRaceResults.ZonesRightRow);
        var tops = new List<int>();
        for (int splits = 0; splits <= 9; splits += 3)
        {
            board.PointerSource = () => null;
            menu.MoveTo(slots.ToList().IndexOf(OriginalRaceResults.ZonesLeftRow));
            for (int press = 0; press < 12; press++)
            {
                menu.Handle(0, accept: true, back: false);
            }

            ScrollPilots(board, menu, slots, splits);
            Read();
            foreach (bool pressed in new[] { false }.Concat(Enumerable.Repeat(new[] { true, false }, 10).SelectMany(p => p)))
            {
                board.PointerSource = () => (rx + (rw / 2f), ry + (rh / 2f), pressed);
                board._Process(Dt);
                Read();
            }

            tops.Add(board.Tops.Zones);
        }

        ctx.Check(seen.Count == 16 * LongCourseEntries && faults.Count == 0,
            $"walking both bars shows {seen.Count} of {16 * LongCourseEntries} splits, each in a column its time fits under its zone's number: {string.Join("; ", faults.Take(4))}");
        ctx.Check(tops.All(t => t == LongCourseEntries - OriginalRaceResults.ZoneColumns) && board.Shown!.Lines.Any(l => l.Text == "P16" && l.X == 38f),
            $"the right arrow stops at zone {LongCourseEntries} with the names in place: tops {string.Join(",", tops)}");
        ZonesByWheelAndThumb(ctx, board, sheet);
    }

    // The splits' pilots moved to a first row by the pad's Accept on the chat pane's arrows.
    private static void ScrollPilots(OriginalRaceBoard board, BoardMenu menu, IReadOnlyList<int> slots, int top)
    {
        while (board.Tops.Splits != Math.Min(top, 9))
        {
            menu.MoveTo(slots.ToList().IndexOf(board.Tops.Splits < top ? OriginalRaceResults.SplitsDownRow : OriginalRaceResults.SplitsUpRow));
            menu.Handle(0, accept: true, back: false);
        }
    }

    // The zone bar at its foot. A wheel notch over it moves the zones one left and leaves the pilots.
    // Its thumb dragged to the track's head shows the first zone. Its arrows turn a quarter.
    private static void ZonesByWheelAndThumb(TestContext ctx, OriginalRaceBoard board, RaceResultsSheet sheet)
    {
        var before = board.Tops;
        board.PointerSource = () => (400f, 535f, false);
        board.WheelSource = () => -1;
        board._Process(Dt);
        board.WheelSource = () => 0;
        ctx.Check(board.Tops == before with { Zones = before.Zones - 1 },
            $"a wheel notch over the zone bar moves the zones and not the pilots: {before} to {board.Tops}");

        // The zones' window is transposed, so its thumb box's x is the authored y.
        var w = OriginalRaceResults.Window(sheet, RaceResultsList.Zones, board.Tops.Zones);
        float x = w.ThumbY + (w.ThumbHeight / 2f), y = w.ThumbX + (w.ThumbWidth / 2f);
        foreach (var (at, pressed) in new[] { (x, false), (x, true), (x - 600f, true), (x - 600f, false) })
        {
            board.PointerSource = () => (at, y, pressed);
            board._Process(Dt);
        }

        var arrows = board.Shown!.Pictures.Where(p => p.Revs == -0.25f && p.Art.Name != OriginalScrollBar.ThumbArt).ToList();
        ctx.Check(board.Tops.Zones == 0 && board.Shown.Lines.Any(l => l.Text == "1" && l.X == 134f && l.Y == 373f) && arrows.Count == 2,
            $"the thumb dragged to the head shows zone 1 again ({board.Tops}), the bar's two arrows a quarter turn ({arrows.Count})");
    }

    // A line's drawn width in authored pixels, in its own face at its own size.
    private static float TextWidth(BoardLine line)
    {
        var view = new ComposedBoardView();
        try
        {
            var font = (line.Face is { } face ? view.Installed(face) : null) ?? view.GetThemeDefaultFont();
            return font.GetStringSize(line.Text, HorizontalAlignment.Left, -1f, Math.Max(1, (int)Math.Round(line.Size))).X;
        }
        finally
        {
            view.Free();
        }
    }

    // Two starts well above C1's terrain, clear of every zone and of each other.
    internal sealed class ApartStarts : IFlightStarts
    {
        public IReadOnlyList<FlightStart> ChooseStarts(IReadOnlyList<SpawnPoint>? spawns,
            ZrdrSet missionZrdr, int spawnBase, int playerCount)
        {
            var starts = new FlightStart[playerCount];
            for (int i = 0; i < playerCount; i++)
            {
                var position = new Vector3(i * 200f, 3000f, 0f);
                starts[i] = new FlightStart(position, position + Vector3.Forward, 1f, 90f);
            }

            return starts;
        }
    }
}
