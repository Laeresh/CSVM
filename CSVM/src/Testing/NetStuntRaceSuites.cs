using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Launch;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Net;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A network stunt race on the wire, on <see cref="NetCombatSuites"/>'s rig. Two sessions
/// launch from the lobby's options over a loopback with latency, clean or lossy. The
/// guest times and reports its own runs. The host keeps the window, the board and the end, which
/// the guest's board replicates.</summary>
internal static class NetStuntRaceSuites
{
    private const ulong HostSeed = 0xC0FFEE95UL;

    private const string RaceChapter = "C1";

    // The race window the host types into the Time box of the lobby launches, in minutes.
    private const int RaceMinutes = 7;

    // One way on the link, six steps at the fixed step. A guest released by the host's start word
    // then opens its window visibly late unless it catches up.
    private const double Latency = 0.1;

    // Generous against the start gate, the opening's five seconds and any retransmission.
    private const int StepLimit = 1200;

    // Steps between two zones of the guest's first run and of the host's run. The guest's first run
    // is the slower, and its final run, flown fast, the fastest of all.
    private const int GuestFirstGap = 40;
    private const int HostGap = 30;
    private const int FinalGap = 2;

    // How much of the window the host holds into: its 3, 2, 1 then ends with a run in progress at time up.
    private const float LateHoldSeconds = 4.5f;

    // How much of the window the guest holds into: its 3, 2, 1 then runs past time up.
    private const float ApproachHoldSeconds = 2f;

    // How far a seat may stand from the spawn on its GO step: one step's flight at race speed.
    private const float SpawnReach = 5f;

    // How long the other machine is given to show a seat's new pose. It covers the link's latency
    // and the remote pose buffer's own delay, with room to spare.
    private const int FollowSteps = 60;

    // How near the other machine's copy must come to where its owner stands once it has followed.
    private const float FollowReach = 25f;

    private static readonly int HoldFrames = Mathf.RoundToInt(TapHoldButton.PadHoldSeconds / GameClock.FixedDt) + 2;

    // A press released short of the hold split, which resolves as a tap.
    private static readonly int TapFrames = Mathf.RoundToInt(TapHoldButton.PadHoldSeconds / GameClock.FixedDt) - 2;

    [Suite("net-stunt-race-wire",
        "a two-machine Stunt Race from the lobby's options over a 100 ms loopback with jitter and loss: "
        + "the guest is released late but its opening count catches up and both "
        + "windows open on the host's step; both boards hold both pilots; the guest's own run reaches the "
        + "host's board and comes back to the guest's with its splits, and the host's run reaches the "
        + "guest's; both boards agree on the order and the best splits before and after a final run; the "
        + "guest, holding 2 s before time up, is on its approach and in a run on both boards at time up, and "
        + "its run, started at its GO after time up and finished there, counts while the guest's hold "
        + "there is refused; the "
        + "guest, out of a run and still flying, then spectates the host's copy with no crash camera's wait, its own "
        + "aeroplane taking no input and gone from the world on both machines, never crashed, and its target "
        + "key offering only the racers still in a run, its run "
        + "HUD up alone and naming the host's pilot while the lock holds; the "
        + "guest's race does not end at its own cap but on the host's, after the host's race has ended, "
        + "and the host's Restart brings the guest's aeroplane back on both machines")]
    internal static void ANetworkRaceKeepsOneBoard(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(RaceChapter, SessionSpec.StuntRaceMission);
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterGamez(RaceChapter), $"{RaceChapter} gamez");
        ctx.RequireData(missionZrdr, $"{RaceChapter}/{SessionSpec.StuntRaceMission} zrdr");

        var ambient = NetCombatSuites.Ambient.Save();
        try
        {
            // Lossy only: every other suite here opens its window on a clean link within one step.
            Race(ctx, "lossy", new LoopbackConditions(Latency, 0.02, 0.25), 9502, opensWithin: 2);
        }
        finally
        {
            ambient.Restore();
        }
    }

    [Suite("net-stunt-race-end",
        "a two-machine Stunt Race's end over a 100 ms loopback: at the window's end the host's board offers "
        + "Restart and Lobby, the guest's says it waits for the host and offers Leave, and the guest's own "
        + "restart is refused; the host's Restart opens the next window on both machines, both "
        + "openings on one step with each local seat on its own start circle place, an old window's line dropped; a guest "
        + "leaving mid-window keeps its best, ranked and marked left on the host's board, and its aeroplane "
        + "goes from the host's world, while the host's race runs on alone to the window's end")]
    internal static void ANetworkRaceEndsOnTheHostsWord(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(RaceChapter, SessionSpec.StuntRaceMission);
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterGamez(RaceChapter), $"{RaceChapter} gamez");
        ctx.RequireData(missionZrdr, $"{RaceChapter}/{SessionSpec.StuntRaceMission} zrdr");

        var ambient = NetCombatSuites.Ambient.Save();
        try
        {
            EndWindow(ctx);
        }
        finally
        {
            ambient.Restore();
        }
    }

    [Suite("net-stunt-race-respawn",
        "a two-machine Stunt Race launched through the lobby's own options on the Airfield with a 7 minute "
        + "Time box and Limited Lives left ticked, over a 100 ms loopback: both machines fly C1's IA1 with no "
        + "lives limit, no Instant Action mission, no AI and no Dogfight match, load the same Danger Zone "
        + "course, put each remote seat on the one spawn and start each local seat's opening count round the "
        + "start circle, both machines giving each seat the same place, the two apart, "
        + "and build a race holding both pilots with a 420 s window under the seats' callsigns, the guest's a "
        + "replica of the host's; every aircraft on either machine races with its loadout, out of every "
        + "round's reach; each machine stamps its own seat's ghost with that seat's first-person layer and "
        + "the remote seat's with the layer every camera draws; at its window's opening each local seat "
        + "stands on its own place; a race still running lands no table. Then "
        + "the respawn control pressed in flight on the "
        + "host's and the guest's own seats: the wire leaves a race's control live and the seat asks "
        + "nobody for its return; a tap puts each seat abeam the exit of the Danger Zone it cleared "
        + "last, zones and clock kept and no count run, and the other machine's copy follows it there; "
        + "a hold restarts each seat's run once behind the count, zones cleared, its release taps "
        + "nothing, and GO stands each seat on the shared spawn; a crash before time up, held, reruns "
        + "behind the count, and one down past the crash camera's time spectates nothing and returns on "
        + "a tap with the run kept, and after either return the other machine's copy, a wreck until then, "
        + "flies again near its owner; in the final run the tap in flight is refused and a crash stays "
        + "down, stopping its run on the host, and past the crash camera's time the host's pane "
        + "spectates the guest's copy, in play there, its run HUD naming the guest's pilot; the last one "
        + "ends the race on both machines, and the host's Lobby then takes the guest to the lobby with the "
        + "same race table on both machines")]
    internal static void ANetworkRaceRespawnsInFlight(TestContext ctx)
    {
        const string cell = "respawn";
        ZrdrSet missionZrdr = ctx.MissionZrdr(RaceChapter, SessionSpec.StuntRaceMission);
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterGamez(RaceChapter), $"{RaceChapter} gamez");
        ctx.RequireData(missionZrdr, $"{RaceChapter}/{SessionSpec.StuntRaceMission} zrdr");

        var ambient = NetCombatSuites.Ambient.Save();
        var exited = new int[2];
        var ends = OpenEnds(ctx, 9505, exited);
        try
        {
            if (Seats(ctx, cell, ends) is not { } s)
            {
                return;
            }

            Launched(ctx, s.Peers);
            var spawn = s.Peers[0].SeatRigs[1].Controller!.WorldPosition;
            var seats = new[] { s.Host, s.Guest };
            var runs = new[] { s.HostRun, s.GuestRun };
            // Each seat's copy on the other machine.
            var copies = new[] { s.Peers[1].SeatRigs[0].Controller!, s.Peers[0].SeatRigs[1].Controller! };
            var names = new[] { "host", "guest" };
            ctx.Check(seats.All(p => p.Rule == RespawnRule.FreeFlight),
                $"[{cell}] the wire leaves both race seats on the free-flight rule, in-flight respawn live and asked of nobody ({string.Join(", ", seats.Select(p => p.Rule.ToString()))})");

            var go = new Vector3[2];
            Opening(ctx, cell, s.Peers, s.HostRace, s.GuestRace, 1, go);
            AtPlaces(ctx, cell, s.Peers, go);
            ctx.Check(NetFlight.RaceLanding(s.HostRace) == null, $"ABLE-TO-FAIL CONTROL: [{cell}] a race still running lands no table");
            Steps(s.Peers, 30);
            if (runs.Any(r => r.TotalCount < 2))
            {
                ctx.Check(false, $"[{cell}] the course has two zones to clear");
                return;
            }

            // Two zones each, so the tap's zone is the one cleared last and not the first.
            foreach (var run in runs)
            {
                StuntRaceSuites.ClearZone(run, run.Zones[0]);
                StuntRaceSuites.ClearZone(run, run.Zones[1]);
            }

            Steps(s.Peers, 10);
            var exits = runs.Select(r => r.ReturnPose()!.Value).ToArray();
            var respawns = seats.Select(p => p.RespawnCount).ToArray();
            var clocks = runs.Select(r => r.Elapsed).ToArray();
            var away = seats.Select((p, i) => p.WorldPosition.DistanceTo(exits[i].Position)).ToArray();
            Press(s.Peers, seats, TapFrames);
            for (int i = 0; i < seats.Length; i++)
            {
                float drift = seats[i].WorldPosition.DistanceTo(exits[i].Position);
                ctx.Check(seats[i].RespawnCount == respawns[i] + 1 && drift < SpawnReach && !seats[i].StartCount.Running
                          && runs[i].CompletedCount == 2 && runs[i].Elapsed > clocks[i],
                    $"[{cell}] the {names[i]}'s tap returns it once abeam {runs[i].Zones[1].PathName}'s exit, {away[i]:0} m from where it flew ({drift:0.0} m off after a step, {seats[i].RespawnCount - respawns[i]} respawn(s), zones {runs[i].CompletedCount}, clock {StuntMission.FormatTime(clocks[i])} on to {StuntMission.FormatTime(runs[i].Elapsed)}, count running={seats[i].StartCount.Running})");
            }

            Steps(s.Peers, FollowSteps);
            for (int i = 0; i < seats.Length; i++)
            {
                float gap = copies[i].WorldPosition.DistanceTo(seats[i].WorldPosition);
                ctx.Check(gap < FollowReach,
                    $"[{cell}] the other machine's copy of the {names[i]} follows it there ({gap:0.0} m from its owner {FollowSteps} steps on)");
                ctx.Note($"[{cell}] the {names[i]}'s tap moved it {away[i]:0} m; its copy stood {gap:0.0} m from it {FollowSteps} steps on");
            }

            // The hold: the run restarts behind the count, and GO stands the seat on the spawn.
            respawns = seats.Select(p => p.RespawnCount).ToArray();
            Hold(s.Peers, seats, HoldFrames);
            for (int i = 0; i < seats.Length; i++)
            {
                ctx.Check(seats[i].RespawnCount == respawns[i] + 1 && runs[i].CompletedCount == 0 && seats[i].StartCount.Running,
                    $"[{cell}] the {names[i]}'s hold restarts its run once behind the count ({seats[i].RespawnCount - respawns[i]} respawn(s), zones {runs[i].CompletedCount}, count running={seats[i].StartCount.Running})");
            }

            Release(seats);
            var at = new Vector3?[seats.Length];
            for (int step = 0; step < StepLimit && at.Any(p => p == null); step++)
            {
                Step(s.Peers);
                for (int i = 0; i < seats.Length; i++)
                {
                    if (at[i] == null && !seats[i].StartCount.Running)
                    {
                        at[i] = seats[i].WorldPosition;
                    }
                }
            }

            for (int i = 0; i < seats.Length; i++)
            {
                float off = at[i]?.DistanceTo(spawn) ?? float.PositiveInfinity;
                ctx.Check(seats[i].RespawnCount == respawns[i] + 1 && off < SpawnReach,
                    $"[{cell}] the {names[i]}'s release taps nothing and GO stands it on the shared spawn ({seats[i].RespawnCount - respawns[i]} respawn(s), {off:0.0} m off)");
            }

            FinalRunCrashes(ctx, cell, s, seats, runs, names);
            Lobby(ctx, s, exited);
        }
        finally
        {
            foreach (var end in Enumerable.Reverse(ends))
            {
                end.Close();
            }

            ambient.Restore();
        }
    }

    [Suite("net-stunt-race-bot",
        "a two-machine Stunt Race over a 100 ms loopback, the host's roster carrying a bot after the guest: "
        + "the host flies the bot on its own run of the course and the guest flies none and times no run "
        + "for it, both boards holding it under its callsign; while the host's pilot, then the guest's, "
        + "stands in photo mode from the pause sheet, the bot flies on in both worlds and both race windows "
        + "keep counting down")]
    internal static void ANetworkRaceBotFliesOnUnderPhotoMode(TestContext ctx)
    {
        const string cell = "bot";
        const int botSeat = 2;
        const string botCallsign = "bot";
        ZrdrSet missionZrdr = ctx.MissionZrdr(RaceChapter, SessionSpec.StuntRaceMission);
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterGamez(RaceChapter), $"{RaceChapter} gamez");
        ctx.RequireData(missionZrdr, $"{RaceChapter}/{SessionSpec.StuntRaceMission} zrdr");

        var ambient = NetCombatSuites.Ambient.Save();
        var ends = OpenEnds(ctx, 9506, new int[2], roster => roster.Append(NetSeats.Bot(0, botSeat, botCallsign, roster[0].PlaneNode)).ToArray());
        try
        {
            if (Seats(ctx, cell, ends) is not { } s)
            {
                return;
            }

            var bots = new[] { s.Peers[0].SeatRigs[botSeat].Controller!, s.Peers[1].SeatRigs[botSeat].Controller! };
            ctx.Check(bots[0] is { IsBotSeat: true, Pilot: not null, Modes.Stunt: not null } && s.Peers[0].RaceDirector?.Bots != null,
                $"[{cell}] the host flies the bot in seat {botSeat} on its own run of the course");
            ctx.Check(s.Peers[1].RaceDirector?.Bots == null && bots[1] is { Pilot: null, Modes.Stunt: null, RemoteOwned: true },
                $"ABLE-TO-FAIL CONTROL: [{cell}] the guest flies no bot and times no run for it");
            ctx.Check(new[] { s.HostRace, s.GuestRace }.All(r => r.Of(botSeat)?.Callsign == botCallsign),
                $"[{cell}] both boards hold the bot under its callsign ({s.HostRace.Of(botSeat)?.Callsign} | {s.GuestRace.Of(botSeat)?.Callsign})");

            Opening(ctx, cell, s.Peers, s.HostRace, s.GuestRace, 1);
            Frames(s.Peers, 120);
            for (int machine = 0; machine < 2; machine++)
            {
                FliesOn(ctx, cell, s, bots, machine, photo: false);
                var session = s.Peers[machine];
                int owner = (machine == 0 ? s.Host : s.Guest).PlayerIndex;
                session.Pause!.TryToggle(owner);
                session.Boards!.EnterPhotoModeForTest(owner);
                FliesOn(ctx, cell, s, bots, machine, photo: true);
                session.Boards.ExitPhotoMode();
                session.Pause.TryToggle(owner);
            }
        }
        finally
        {
            foreach (var end in Enumerable.Reverse(ends))
            {
                end.Close();
            }

            ambient.Restore();
        }
    }

    /// <summary>A lobby race's launch arguments. A race spec is not <c>--det</c>, so without a named
    /// store a guest's best would land in the player's own stunt scores.</summary>
    internal static string[] RaceArgs(TestContext ctx) =>
        new[] { "--mute", "--no-pads", $"--scores={System.IO.Path.Combine(ctx.ScratchDir, "net_race_scores.json")}" };

    // Before time up a crash returns each seat on a hold or a tap, and its copy elsewhere flies
    // again. In the final run the tap is refused in flight, and a crash keeps the seat down and
    // stops its run on the host. The host's pane then watches the guest's copy. The second stop ends the race.
    private static void FinalRunCrashes(TestContext ctx, string cell, RaceSeats s, FlightController[] seats,
        StuntMission[] runs, string[] names)
    {
        var races = new[] { s.HostRace, s.GuestRace };
        // Each seat's copy on the other machine.
        var copies = new[] { s.Peers[1].SeatRigs[0].Controller!, s.Peers[0].SeatRigs[1].Controller! };

        // A crash before time up returned by a hold: the run reruns behind the count.
        Steps(s.Peers, 10);
        var downed = CrashDown(s, seats, copies);
        var respawns = seats.Select(p => p.RespawnCount).ToArray();
        Hold(s.Peers, seats, HoldFrames);
        for (int i = 0; i < seats.Length; i++)
        {
            ctx.Check(seats[i].RespawnCount == respawns[i] + 1 && runs[i].CompletedCount == 0 && seats[i].StartCount.Running,
                $"[{cell}] before time up the {names[i]}'s crash, held, reruns its run once behind the count ({seats[i].RespawnCount - respawns[i]} respawn(s), zones {runs[i].CompletedCount}, count running={seats[i].StartCount.Running})");
        }

        Release(seats);
        CourseFlight.Until(s.Peers, () => seats.All(p => !p.StartCount.Running));
        CopiesFly(ctx, cell, "hold", s, seats, copies, names, downed);

        // Past GO's step, so each run's clock has started and the race counts its zone.
        Steps(s.Peers, 10);
        foreach (var run in runs)
        {
            StuntRaceSuites.ClearZone(run, run.Zones[0]);
        }

        Steps(s.Peers, 10);
        respawns = seats.Select(p => p.RespawnCount).ToArray();
        // Down past the crash camera's time, so a pane handed to a spectator before time up shows.
        downed = CrashDown(s, seats, copies);
        var watchedEarly = seats.Select(p => p.Spectating).ToArray();
        Press(s.Peers, seats, TapFrames);
        Steps(s.Peers, 10);
        for (int i = 0; i < seats.Length; i++)
        {
            ctx.Check(seats[i].RespawnCount == respawns[i] + 1 && !seats[i].Crashed && runs[i].CompletedCount == 1
                      && s.HostRace.Of(seats[i].PlayerIndex)!.InRun && !watchedEarly[i] && !seats[i].Spectating,
                $"ABLE-TO-FAIL CONTROL: [{cell}] before time up the {names[i]}'s crash, down past the crash camera's time, spectates nothing and returns on a tap with its run kept ({seats[i].RespawnCount - respawns[i]} respawn(s), zones {runs[i].CompletedCount}, spectating {watchedEarly[i]}/{seats[i].Spectating})");
        }

        CopiesFly(ctx, cell, "tap", s, seats, copies, names, downed);

        foreach (var race in races)
        {
            race.Advance(race.TimeLeft);
        }

        bool up = CourseFlight.Until(s.Peers, () => races.All(r => r.Phase == StuntRacePhase.FinalRun));
        respawns = seats.Select(p => p.RespawnCount).ToArray();
        Press(s.Peers, seats, TapFrames);
        ctx.Check(up && seats.Select(p => p.RespawnCount).SequenceEqual(respawns) && races.All(r => r.Racers.All(x => x.InRun)),
            $"[{cell}] in the final run a tap in flight is refused on both seats ({string.Join("/", seats.Select((p, i) => p.RespawnCount - respawns[i]))} respawn(s), {s.HostRace.Phase}/{s.GuestRace.Phase})");

        // The host's seat first: the race waits on the guest's run.
        s.Host.DebugForceCrash();
        Press(s.Peers, new[] { s.Host }, TapFrames);
        bool hostStopped = CourseFlight.Until(s.Peers, () => !s.GuestRace.Of(0)!.InRun);
        bool onCrashCamera = !s.Host.Spectating;
        ctx.Check(hostStopped && s.Host.Crashed && !s.Host.RespawnOffered && !s.HostRace.Ended && s.HostRace.Of(1)!.InRun,
            $"[{cell}] the host's crash in the final run stays down after a tap and stops its run on both boards while the guest's runs on ({s.Host.RespawnCount - respawns[0]} respawn(s), ended={s.HostRace.Ended})");

        // Past the crash camera's time the host's pane watches the guest's copy, back in play here
        // since the guest's returns before time up.
        var guestCopy = copies[1];
        Steps(s.Peers, CrashCameraSteps(s.Host) + 5);
        bool copyFlies = guestCopy.InPlay;
        var watcher = s.Peers[0].SpectatorCameras.FirstOrDefault();
        bool handed = copyFlies && s.Host.Spectating && ReferenceEquals(watcher?.Follow, guestCopy)
            && watcher?.LockCandidates?.Invoke() is { Count: 1 } offered && ReferenceEquals(offered[0], guestCopy);
        ctx.Check(onCrashCamera && handed && !s.Guest.Spectating && s.HostRace.Of(1)!.InRun,
            $"[{cell}] the host's pane holds the crash camera for its time, then spectates the guest's copy, in play here after the guest's earlier crashes, the guest's own pane flying on (crash camera first={onCrashCamera}, copy in play={copyFlies}, spectating={s.Host.Spectating}, following the copy={ReferenceEquals(watcher?.Follow, guestCopy)}, guest spectating={s.Guest.Spectating})");
        var hostHud = s.Host.PilotHud.StuntRun;
        string guestName = s.HostRace.Of(1)!.Callsign;
        ctx.Check(hostHud is { StatusShown: true } && hostHud.IsVisibleInTree() && hostHud.WatchingLine == $"WATCHING {guestName}",
            $"[{cell}] the host's spectating pane keeps its run HUD over its wreck and names the guest's pilot it watches ({hostHud?.IsVisibleInTree()}, '{hostHud?.WatchingLine}', guest '{guestName}')");

        s.Guest.DebugForceCrash();
        Press(s.Peers, new[] { s.Guest }, TapFrames);
        bool over = CourseFlight.Until(s.Peers, () => s.HostRace.Ended && s.GuestRace.Ended);
        ctx.Check(over && seats.All(p => p.Crashed) && seats.Select(p => p.RespawnCount).SequenceEqual(respawns)
                  && races.All(r => r.Racers.All(x => !x.InRun) && r.Racers.All(x => x.CurrentZones == 1)),
            $"[{cell}] the guest's crash stops the last run on the host, and the race ends on both machines with nobody respawned and each run's zone kept (ended {s.HostRace.Ended}/{s.GuestRace.Ended}, crashed {string.Join("/", seats.Select(p => p.Crashed))}, respawns {string.Join("/", seats.Select((p, i) => p.RespawnCount - respawns[i]))}, in a run and zones {string.Join(" ", races.SelectMany(r => r.Racers).Select(x => $"{x.InRun}:{x.CurrentZones}"))})");
    }

    private static void Race(TestContext ctx, string cell, LoopbackConditions link, int seed, int opensWithin)
    {
        var options = new DogfightOptionsMessage(1, (byte)DogfightLobby.EnvironmentOf(RaceChapter), (byte)DogfightMissionType.StuntRace,
            DogfightVictory.Time, 5, DogfightLobby.DefaultScore, false, DogfightLobby.DefaultLives, false);
        var rules = DogfightLobby.RulesOf(options);
        var spec = SessionSpec.FromMenu(SessionSpec.Parse(RaceArgs(ctx)), DogfightLobby.ChapterOf(options.Environment),
            new[] { "player_pfighter" }, DogfightLobby.LaunchMode(options), vsTimeMinutes: rules.TimeLimitMinutes,
            vsLives: rules.Lives, vsAutoRespawn: rules.AutoRespawn, missionType: rules.MissionType);

        var mesh = LoopbackTransport.Mesh(2, link, new Random(seed));
        var roster = NetCombatSuites.Roster(2, spec);
        var ends = new List<NetCombatSuites.Ends>();
        try
        {
            for (int i = 0; i < 2; i++)
            {
                ends.Add(NetCombatSuites.Ends.Open(ctx, spec, mesh[i], isHost: i == 0, HostSeed + (ulong)i, i == 0 ? roster : null));
            }

            ctx.Check(ends.All(e => e.Built), $"[{cell}] two sessions build C1's IA1 race ({string.Join(", ", ends.Select(e => e.Built))})");
            if (!ends.All(e => e.Built))
            {
                return;
            }

            var peers = ends.Select(e => e.Session).ToArray();
            var host = peers[0].SeatRigs[0].Controller!;
            var guest = peers[1].SeatRigs[1].Controller!;
            if (host.Modes.Race is not { } hostRace || guest.Modes.Race is not { } guestRace || host.Modes.Stunt is not { } hostRun || guest.Modes.Stunt is not { } guestRun)
            {
                ctx.Check(false, $"[{cell}] each machine's own seat races with a course");
                return;
            }

            foreach (var seat in new[] { host, guest })
            {
                seat.Seat.UseKeyboard = false;
                seat.Seat.PadDevices = Array.Empty<int>();
                seat.HoldActionForTest(InputAction.Respawn, false);
            }

            ctx.Check(!hostRace.Replicated && guestRace.Replicated
                      && new[] { hostRace, guestRace }.All(r => r.Racers.Select(x => (x.Index, x.Callsign)).SequenceEqual(roster.Select(s => (s.SeatIndex, s.Callsign)))),
                $"[{cell}] both boards hold both pilots in seat order under their callsigns, the guest's a replica ({Names(hostRace)} | {Names(guestRace)})");

            Opening(ctx, cell, peers, hostRace, guestRace, opensWithin);

            // Both pilots' first runs, flown together from GO: the host's the faster.
            for (int step = 1; step < StepLimit && (hostRun.CompletedCount < hostRun.TotalCount || guestRun.CompletedCount < guestRun.TotalCount); step++)
            {
                Step(peers);
                if (step % HostGap == 0 && hostRun.CompletedCount < hostRun.TotalCount)
                {
                    StuntRaceSuites.ClearZone(hostRun, hostRun.Zones[hostRun.CompletedCount]);
                }

                if (step % GuestFirstGap == 0 && guestRun.CompletedCount < guestRun.TotalCount)
                {
                    StuntRaceSuites.ClearZone(guestRun, guestRun.Zones[guestRun.CompletedCount]);
                }
            }

            float guestFirst = guestRun.Elapsed;
            float hostFirst = hostRun.Elapsed;
            var guestFirstSplits = Splits(guestRun);
            bool reached = CourseFlight.Until(peers, () => hostRace.Of(1)!.RunsFinished == 1 && guestRace.Of(1)!.RunsFinished == 1
                                              && guestRace.Of(0)!.RunsFinished == 1);
            ctx.Check(reached && hostRace.Of(1)!.BestTime == guestFirst && hostRace.Of(1)!.Splits.SequenceEqual(guestFirstSplits)
                      && guestRace.Of(1)!.BestTime == guestFirst && guestRace.Of(1)!.Splits.SequenceEqual(guestFirstSplits),
                $"[{cell}] the guest's own run, {StuntMission.FormatTime(guestFirst)}, reaches the host's board and comes back to the guest's with its splits (host {hostRace.Of(1)!.BestTime}, guest {guestRace.Of(1)!.BestTime})");
            ctx.Check(reached && guestRace.Of(0)!.BestTime == hostFirst && guestRace.Of(0)!.Splits.SequenceEqual(Splits(hostRun)),
                $"[{cell}] and the host's own run, {StuntMission.FormatTime(hostFirst)}, reaches the guest's board with its splits ({guestRace.Of(0)!.BestTime})");
            Agree(ctx, cell, "after a run each", hostRace, guestRace, firstIndex: 0);

            FinalRun(ctx, cell, peers, host, guest, hostRace, guestRace, hostRun, guestRun);
            Cap(ctx, cell, peers, hostRace, guestRace);

            // The host's Restart brings the guest's aeroplane back into the world on both machines.
            var guestCopy = peers[0].SeatRigs[1].Controller!;
            host.Modes.RerunRace!();
            bool back = CourseFlight.Until(peers, () => guestRace.Window == 1 && !guest.Inert && !guestCopy.Inert);
            ctx.Check(back && guest.InPlay && guestCopy.InPlay && !guest.Spectating,
                $"[{cell}] the host's Restart brings the guest's aeroplane back into the world on both machines (window {guestRace.Window}, inert {guest.Inert}/{guestCopy.Inert}, spectating {guest.Spectating})");
        }
        finally
        {
            foreach (var end in Enumerable.Reverse(ends))
            {
                end.Close();
            }
        }
    }

    // The window's end, the host's Restart and a guest leaving mid-window, on one pair.
    private static void EndWindow(TestContext ctx)
    {
        const string cell = "window";
        var exits = new int[2];
        var ends = OpenEnds(ctx, 9503, exits);
        try
        {
            if (Seats(ctx, cell, ends) is not { } s)
            {
                return;
            }

            Opening(ctx, cell, s.Peers, s.HostRace, s.GuestRace, 1);
            FlyBoth(s, hostGap: HostGap, guestGap: GuestFirstGap);
            CourseFlight.Until(s.Peers, () => s.GuestRace.Of(0)!.RunsFinished == 1 && s.GuestRace.Of(1)!.RunsFinished == 1);
            CloseWindow(s);
            bool ended = CourseFlight.Until(s.Peers, () => s.HostRace.Ended && s.GuestRace.Ended);
            ctx.Check(ended, $"[{cell}] the window's end ends both races ({s.HostRace.Phase}/{s.GuestRace.Phase})");

            var hostBoard = s.Peers[0].Boards?.RaceBoard as UI.Menu.Original.OriginalRaceBoard;
            var guestBoard = s.Peers[1].Boards?.RaceBoard as UI.Menu.Original.OriginalRaceBoard;
            ctx.Check(MenuRows(hostBoard) == "Photo Mode|Restart|Lobby" && hostBoard!.Sheet?.Withheld == null,
                $"[{cell}] the host's board offers Restart and Lobby ({MenuRows(hostBoard)})");
            ctx.Check(MenuRows(guestBoard) == "Photo Mode|Leave" && guestBoard!.Sheet?.Withheld == UI.Screens.StuntRaceBoard.WaitingForHost,
                $"[{cell}] the guest's board says it waits for the host and offers Leave ({MenuRows(guestBoard)}, \"{guestBoard?.Sheet?.Withheld}\")");

            s.Guest.Modes.RerunRace!();
            Steps(s.Peers, 10);
            ctx.Check(s.GuestRace.Ended && s.HostRace.Ended && s.GuestRace.Window == 0 && s.HostRace.Window == 0,
                $"[{cell}] the guest's own restart opens no window anywhere ({s.HostRace.Phase} {s.HostRace.Window}/{s.GuestRace.Phase} {s.GuestRace.Window})");

            Reopen(ctx, cell, s, hostBoard, guestBoard);
            Leaving(ctx, cell, s, exits, hostBoard);
        }
        finally
        {
            foreach (var end in Enumerable.Reverse(ends))
            {
                end.Close();
            }
        }
    }

    // The host's Restart reaches the guest as a call ahead of the new window's lines. Both races go
    // to window 1 and both boards retire. Both openings end on one step, each local seat on its place.
    private static void Reopen(TestContext ctx, string cell, RaceSeats s,
        UI.Menu.Original.OriginalRaceBoard? hostBoard, UI.Menu.Original.OriginalRaceBoard? guestBoard)
    {
        s.Host.Modes.RerunRace!();
        var opened = new[] { -1, -1 };
        var at = new Vector3[2];
        var races = new[] { s.HostRace, s.GuestRace };
        var seats = new[] { s.Host, s.Guest };
        int staleAt = -1;
        string stale = "never read";
        for (int step = 0; step < StepLimit && opened.Any(o => o < 0); step++)
        {
            Step(s.Peers);

            // A finished run of the old window, sent once the guest is in the new one. No line of the
            // new window follows it until a run starts, so a taken one would still stand a link later.
            if (staleAt < 0 && s.GuestRace.Window == 1)
            {
                staleAt = step;
                s.Peers[0].Wire.Link!.Broadcast(new RaceStandingMessage(1, 0, false, true, 1, 1, 1f, 1f, 5, 0, new float[5]), NetChannels.Events);
            }
            else if (staleAt >= 0 && step == staleAt + 12)
            {
                var read = s.GuestRace.Of(1)!;
                stale = read.BestTime == null && read.RunsFinished == 0 ? "dropped" : $"taken (best {read.BestTime}, {read.RunsFinished} finished)";
            }

            for (int machine = 0; machine < 2; machine++)
            {
                if (opened[machine] < 0 && races[machine].Window == 1 && races[machine].MayStartRun)
                {
                    opened[machine] = step;
                    at[machine] = seats[machine].WorldPosition;
                }
            }
        }

        ctx.Check(s.HostRace.Window == 1 && s.GuestRace.Window == 1 && s.Peers[1].Wire.Race?.CallsTaken == 1,
            $"[{cell}] the host's Restart opens window 1 on both machines, the guest's on the host's call ({s.HostRace.Window}/{s.GuestRace.Window})");
        ctx.Check(opened.All(o => o >= 0) && opened[1] >= opened[0] && opened[1] - opened[0] <= 1,
            $"[{cell}] both new openings end on the host's step or the guest's one after, never before ({opened[0]}, {opened[1]})");
        AtPlaces(ctx, cell, s.Peers, at);
        ctx.Check(s.HostRace.Racers.All(r => r.RunsStarted == 0 && r.BestTime == null) && s.GuestRace.Racers.All(r => r.RunsStarted == 0 && r.BestTime == null),
            $"[{cell}] and both boards start the new window empty");

        hostBoard?._Process(GameClock.FixedDt);
        guestBoard?._Process(GameClock.FixedDt);
        ctx.Check(hostBoard is { Visible: false } && guestBoard is { Visible: false },
            $"[{cell}] both boards retire on the new window ({hostBoard?.Visible}/{guestBoard?.Visible})");

        ctx.Note($"[{cell}] the new openings ended on steps {opened[0]} and {opened[1]} after the host's Restart");
        ctx.Check(stale == "dropped", $"[{cell}] a line of the old window arriving in the new one is dropped ({stale})");
    }

    // The guest flies a fast run in the new window and walks out of it. Its row stays, ranked and
    // marked left, its aeroplane goes from the host's world, and the host's race runs on alone.
    private static void Leaving(TestContext ctx, string cell, RaceSeats s, int[] exits, UI.Menu.Original.OriginalRaceBoard? hostBoard)
    {
        FlyBoth(s, hostGap: HostGap, guestGap: FinalGap * 5);
        float guestBest = s.GuestRun.Elapsed;
        CourseFlight.Until(s.Peers, () => s.HostRace.Of(0)!.RunsFinished == 1 && s.HostRace.Of(1)!.RunsFinished == 1);

        s.Peers[1].LeaveFlight();
        bool marked = CourseFlight.Until(s.Peers, () => s.HostRace.Of(1)!.Left);
        var copy = s.Peers[0].SeatRigs[1].Controller!;
        var left = s.HostRace.Of(1)!;
        ctx.Check(exits[1] == 1 && marked && left.BestTime == guestBest && s.HostRace.Standings()[0] == left,
            $"[{cell}] the guest's Leave keeps its best, {StuntMission.FormatTime(guestBest)}, first and marked left on the host's board (left={left.Left}, best {left.BestTime})");
        ctx.Check(copy.Inert && !copy.InPlay && copy.Presentation.ShakePivot is { Visible: false },
            $"[{cell}] and its aeroplane, ghost and label go from the host's world (inert={copy.Inert}, drawn={copy.Presentation.ShakePivot?.Visible})");

        var host = new[] { s.Peers[0] };
        Steps(host, 120);
        ctx.Check(s.HostRace.Phase == StuntRacePhase.Open && s.HostRace.TimeLeft > 1f,
            $"[{cell}] the host's race runs on with one pilot left ({s.HostRace.Phase}, {s.HostRace.TimeLeft:0} s left)");
        s.HostRace.Advance(s.HostRace.TimeLeft - (3f * GameClock.FixedDt));
        bool over = CourseFlight.Until(host, () => s.HostRace.Ended);
        ctx.Check(over && s.HostRace.WindowElapsed - s.HostRace.WindowSeconds < 2f * GameClock.FixedDt,
            $"[{cell}] and ends at the window's end ({s.HostRace.WindowElapsed:0.000} of {s.HostRace.WindowSeconds:0} s)");
        var first = hostBoard?.Sheet?.Standings.FirstOrDefault();
        ctx.Check(first is { Left: true } && first.Pilot == $"1st  {left.Callsign}",
            $"[{cell}] the host's board ranks the guest first, marked left (\"{first?.Pilot}\", left={first?.Left})");
    }

    // The host's Lobby from an ended race: the guest's link hears the call, and both machines land
    // the same race table.
    private static void Lobby(TestContext ctx, RaceSeats s, int[] exits)
    {
        const string cell = "lobby";
        var guestLink = s.Peers[1].Wire.Race!;
        ctx.Check(s.HostRace.Ended && s.GuestRace.Ended && !guestLink.LobbyCalled && exits.All(e => e == 0),
            $"ABLE-TO-FAIL CONTROL: [{cell}] with both races ended nobody is called to the lobby before the host leaves the board (ended {s.HostRace.Ended}/{s.GuestRace.Ended})");

        s.Peers[0].LeaveFlight();
        bool called = CourseFlight.Until(s.Peers, () => guestLink.LobbyCalled);
        var here = NetFlight.RaceLanding(s.HostRace);
        var there = NetFlight.RaceLanding(s.GuestRace);
        ctx.Check(exits[0] == 1 && called && s.Peers[0].Wire.Race!.CallsTaken == 0,
            $"[{cell}] the host's Lobby leaves its flight and calls the guest to the lobby ({exits[0]} exit, called={called})");
        ctx.Check(here is { Count: 2 } && there != null && here.SequenceEqual(there),
            $"[{cell}] and both machines land the same table ({Table(here)} | {Table(there)})");
    }

    // The launch as the lobby makes it, read off both machines before any step. It covers the spec,
    // the course, the spawn, the race, every aircraft's race presence and the ghost stamps.
    private static void Launched(TestContext ctx, GameSession[] peers)
    {
        const string cell = "launch";
        ctx.Check(peers.All(p => p.Spec is
        {
            World.Chapter: RaceChapter, World.Mission: SessionSpec.StuntRaceMission, Kind.Stunt: true, Kind.Versus: false,
            Match.MissionType: DogfightMissionType.StuntRace, Match.StuntRaceMinutes: RaceMinutes, World.IaDef: null, Match.VsLives: 0
        }),
            $"[{cell}] the lobby's options launch C1's IA1 as a {RaceMinutes} minute race with no lives limit on both machines ({peers[0].Spec.World.Chapter}/{peers[0].Spec.World.Mission}, {peers[0].Spec.Match.MissionType}, {peers[0].Spec.Match.StuntRaceMinutes} min, {peers[0].Spec.Match.VsLives} lives)");
        ctx.Check(peers.All(p => p.InstantAction == null && p.AiAircraftCount == 0 && p.Dogfight == null && p.Generators == null),
            $"[{cell}] neither machine flies an Instant Action mission, an AI aircraft or a Dogfight match ({string.Join(" | ", peers.Select(p => $"{p.InstantAction != null} {p.AiAircraftCount} {p.Dogfight != null}"))})");

        var courses = new List<string>();
        for (int machine = 0; machine < 2; machine++)
        {
            var own = peers[machine].SeatRigs[machine].Controller;
            courses.Add(own?.Modes.Stunt is { } run ? string.Join("/", run.Zones.Select(z => z.Description)) : "none");
        }

        int zones = peers[0].SeatRigs[0].Controller?.Modes.Stunt?.TotalCount ?? 0;
        ctx.Check(zones > 0 && courses[0] == courses[1] && peers[1].SeatRigs[1].Controller?.Modes.Stunt?.TotalCount == zones,
            $"[{cell}] both machines load the same {zones}-zone course ({courses[0]} | {courses[1]})");
        ctx.Check(peers.All(p => p.SeatRigs.Count == 2) && peers[0].SeatRigs[1].Controller?.Modes.Stunt == null && peers[1].SeatRigs[0].Controller?.Modes.Stunt == null,
            $"[{cell}] and neither runs the course for the seat its other machine flies");

        // A seat flown elsewhere stands on the one spawn. This machine's own seat starts the opening
        // count's walk round the start circle, at its radius, to its own place (StartCircle).
        var spawn = peers[0].SeatRigs[1].Controller!.WorldPosition;
        var walks = new List<string>();
        bool walking = peers[1].SeatRigs[0].Controller!.WorldPosition.DistanceTo(spawn) < 0.01f;
        for (int seat = 0; seat < 2; seat++)
        {
            var own = peers[seat].SeatRigs[seat].Controller!;
            var place = own.OpeningCircle;
            float offRadius = place is { } p ? Mathf.Abs(own.WorldPosition.DistanceTo(p.Centre) - StartCircle.RadiusM) : float.PositiveInfinity;
            float behind = place is { } q ? own.WorldPosition.DistanceTo(q.Pos) : 0f;
            walking &= offRadius < 0.05f && behind > 1f;
            walks.Add($"seat {seat} {offRadius:0.000} m off the radius, {behind:0} m short of its place");
        }

        ctx.Check(walking,
            $"[{cell}] both machines put each remote seat on the one spawn and start each local seat's count on the start circle ({string.Join(", ", walks)})");
        Places(ctx, cell, peers);

        Raced(ctx, cell, peers, NetCombatSuites.Roster(2, peers[0].Spec));
        Armed(ctx, cell, peers);
        Ghosts(ctx, cell, peers);
    }

    // Both machines give each seat the same place on the start circle, so a copy and its owner agree,
    // and the two places stand apart.
    private static void Places(TestContext ctx, string cell, GameSession[] peers)
    {
        var places = new StartCirclePlace?[2];
        bool agree = true;
        for (int seat = 0; seat < 2; seat++)
        {
            places[seat] = peers[seat].SeatRigs[seat].Controller!.OpeningCircle;
            agree &= places[seat] != null && places[seat] == peers[1 - seat].SeatRigs[seat].Controller!.OpeningCircle;
        }

        float apart = places[0] is { } a && places[1] is { } b ? a.Pos.DistanceTo(b.Pos) : 0f;
        ctx.Check(agree && apart > StartCircle.RadiusM,
            $"[{cell}] both machines give each seat the same start circle place, the two {apart:0} m apart");
    }

    // Each machine's own seat at its window's opening stands on its own start circle place.
    private static void AtPlaces(TestContext ctx, string cell, GameSession[] peers, Vector3[] at)
    {
        var off = Enumerable.Range(0, 2)
            .Select(seat => peers[seat].SeatRigs[seat].Controller!.OpeningCircle is { } p ? at[seat].DistanceTo(p.Pos) : float.PositiveInfinity).ToArray();
        ctx.Check(off.All(d => d < SpawnReach),
            $"[{cell}] each local seat stands on its own start circle place at its GO ({string.Join(", ", off.Select(d => $"{d:0.0} m"))})");
    }

    // Each machine's race holds both seats under their callsigns with the lobby's window. Only its own
    // seat records a best here and is timed here; the guest's race is the host's replica.
    private static void Raced(TestContext ctx, string cell, GameSession[] peers, IReadOnlyList<NetSeat> roster)
    {
        var read = new List<string>();
        bool both = true;
        for (int machine = 0; machine < peers.Length; machine++)
        {
            var race = peers[machine].SeatRigs[machine].Controller?.Modes.Race;
            var other = peers[machine].SeatRigs[1 - machine].Controller;
            both &= race is { Racers.Count: 2 } && race.WindowSeconds == RaceMinutes * 60f && race.Replicated == (machine == 1)
                && race.Racers.Select(r => (r.Index, r.Callsign)).SequenceEqual(roster.Select(s => (s.SeatIndex, s.Callsign)))
                && race.Of(machine)!.ScoreKey.Length > 0 && race.Of(1 - machine)!.ScoreKey.Length == 0 && other?.Modes.Race == null;
            read.Add(race == null ? "none" : $"{race.WindowSeconds:0}s {string.Join("+", race.Racers.Select(r => $"{r.Index}:{r.Callsign}"))}{(race.Replicated ? " replica" : "")}");
        }

        ctx.Check(both, $"[{cell}] each machine's race holds both seats with a {RaceMinutes * 60} s window under their callsigns, the guest's a replica ({string.Join(" | ", read)})");
    }

    // Every aircraft on both machines races out of every round's reach, with its loadout and no
    // carried gunner.
    private static void Armed(TestContext ctx, string cell, GameSession[] peers)
    {
        var all = peers.SelectMany(p => p.SeatRigs.Select(r => r.Controller!)).ToArray();
        ctx.Check(all.All(c => c.Modes.Racing && !c.Shootable && c.Weapons.Loadout != null && (c.Weapons.Turrets == null || c.Weapons.Turrets.Length == 0)),
            $"[{cell}] every aircraft on either machine races unshootable with its loadout and no carried gunner ({string.Join(", ", all.Select(c => $"{c.Modes.Racing}/{c.Shootable}/{c.Weapons.Loadout != null}"))})");
    }

    // The ghost stamp on each machine. Its own seat names that seat's first-person layer. The seat
    // flown elsewhere names the layer every camera draws, so no camera there takes it for its own.
    private static void Ghosts(TestContext ctx, string cell, GameSession[] peers)
    {
        var read = new List<string>();
        bool stamped = true;
        for (int machine = 0; machine < peers.Length; machine++)
        {
            for (int seat = 0; seat < 2; seat++)
            {
                uint want = seat == machine ? SplitScreen.FirstPersonLayer(seat) : CullLayers.EveryCameraLayer;
                var (right, wrong) = Stamps(peers[machine].SeatRigs[seat].Controller!.PlaneModel!, want);
                stamped &= right > 0 && wrong == 0;
                read.Add($"m{machine}s{seat} {right}/{wrong}");
            }
        }

        ctx.Check(stamped, $"[{cell}] each machine stamps its own seat with that seat's layer and the remote seat with the every-camera layer (right/wrong: {string.Join(", ", read)})");
    }

    // How many mesh instances under a model carry an armed ghost naming the layer, and how many another.
    private static (int Right, int Wrong) Stamps(Node model, uint layer)
    {
        int right = 0, wrong = 0;
        var pending = new Stack<Node>();
        pending.Push(model);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.GetChildren())
            {
                pending.Push(child);
            }

            if (node is MeshInstance3D mi && mi.GetInstanceShaderParameter(RaceGhost.Param) is { VariantType: Variant.Type.Vector4 } stamp
                && stamp.AsVector4() is { W: 1f } armed)
            {
                if ((uint)armed.X == layer)
                {
                    right++;
                }
                else
                {
                    wrong++;
                }
            }
        }

        return (right, wrong);
    }

    // 120 frames on both machines, one machine's pilot in photo mode or flying. The bot flies on in
    // both worlds, and both windows count down by the frames' time.
    private static void FliesOn(TestContext ctx, string cell, RaceSeats s, FlightController[] bots, int machine, bool photo)
    {
        const int frames = 120;
        var at = bots.Select(b => b.WorldPosition).ToArray();
        var left = new[] { s.HostRace.TimeLeft, s.GuestRace.TimeLeft };
        Frames(s.Peers, frames);
        var moved = bots.Select((b, i) => b.WorldPosition.DistanceTo(at[i])).ToArray();
        var counted = new[] { left[0] - s.HostRace.TimeLeft, left[1] - s.GuestRace.TimeLeft };
        float due = frames * GameClock.FixedDt;
        string who = machine == 0 ? "host" : "guest";
        // A bot under the sheet's hold reads no pilot: on its rail it stands still, off it it flies on blind.
        bool held = bots.Any(b => b.Pause.SheetOverFlight);
        ctx.Check(!held && moved.All(m => m > 20f) && counted.All(c => Mathf.Abs(c - due) < 0.1f),
            $"{(photo ? "" : "ABLE-TO-FAIL CONTROL: ")}[{cell}] with the {who}'s pilot {(photo ? "in photo mode" : "flying")}, the bot's pilot flies it on in both worlds and both windows count down (held by the sheet={held}, bot moved {moved[0]:0} m on the host, {moved[1]:0} m on the guest, on its rail={bots[0].Pilot?.ZoneRun != null}; windows counted {counted[0]:0.00}/{counted[1]:0.00} s of {due:0.00}; host clock halted={s.Peers[0].SimClock?.Halted}, guest's={s.Peers[1].SimClock?.Halted})");
    }

    // Steps as a rendered frame does. Every seat polls its pause, a bot's included, as each
    // controller's _Process does. The clock then frames and the session steps.
    private static void Frames(GameSession[] peers, int frames)
    {
        for (int f = 0; f < frames; f++)
        {
            foreach (var session in peers)
            {
                foreach (var rig in session.SeatRigs)
                {
                    if (rig.Controller is { Inert: false } seat)
                    {
                        seat.PollPauseForTest(session.SimClock);
                    }
                }
            }

            Step(peers);
        }
    }

    // Two sessions from the lobby's options over a clean 100 ms loopback, each exit counted. The Time
    // box differs from the type's default and Limited Lives is ticked, which a race must ignore.
    // `seated` reshapes the host's roster.
    private static List<NetCombatSuites.Ends> OpenEnds(TestContext ctx, int seed, int[] exits, Func<NetSeat[], NetSeat[]>? seated = null)
    {
        var options = new DogfightOptionsMessage(1, (byte)DogfightLobby.EnvironmentOf(RaceChapter), (byte)DogfightMissionType.StuntRace,
            DogfightVictory.Time, RaceMinutes, DogfightLobby.DefaultScore, true, DogfightLobby.DefaultLives, false);
        var rules = DogfightLobby.RulesOf(options);
        var spec = SessionSpec.FromMenu(SessionSpec.Parse(RaceArgs(ctx)), DogfightLobby.ChapterOf(options.Environment),
            new[] { "player_pfighter" }, DogfightLobby.LaunchMode(options), vsTimeMinutes: rules.TimeLimitMinutes,
            vsLives: rules.Lives, vsAutoRespawn: rules.AutoRespawn, missionType: rules.MissionType);
        var mesh = LoopbackTransport.Mesh(2, new LoopbackConditions(Latency, 0.0, 0.0), new Random(seed));
        var roster = NetCombatSuites.Roster(2, spec);
        roster = seated?.Invoke(roster) ?? roster;
        var ends = new List<NetCombatSuites.Ends>();
        for (int i = 0; i < 2; i++)
        {
            int machine = i;
            ends.Add(NetCombatSuites.Ends.Open(ctx, spec, mesh[i], isHost: i == 0, HostSeed + (ulong)i, i == 0 ? roster : null,
                exitSession: () => exits[machine]++));
        }

        return ends;
    }

    // Each machine's own seat, its race and its course, with the seats off every device.
    private static RaceSeats? Seats(TestContext ctx, string cell, List<NetCombatSuites.Ends> ends)
    {
        ctx.Check(ends.All(e => e.Built), $"[{cell}] two sessions build C1's IA1 race ({string.Join(", ", ends.Select(e => e.Built))})");
        if (!ends.All(e => e.Built))
        {
            return null;
        }

        var peers = ends.Select(e => e.Session).ToArray();
        var host = peers[0].SeatRigs[0].Controller!;
        var guest = peers[1].SeatRigs[1].Controller!;
        if (host.Modes.Race is not { } hostRace || guest.Modes.Race is not { } guestRace || host.Modes.Stunt is not { } hostRun || guest.Modes.Stunt is not { } guestRun)
        {
            ctx.Check(false, $"[{cell}] each machine's own seat races with a course");
            return null;
        }

        foreach (var seat in new[] { host, guest })
        {
            seat.Seat.UseKeyboard = false;
            seat.Seat.PadDevices = Array.Empty<int>();
            seat.HoldActionForTest(InputAction.Respawn, false);
        }

        return new RaceSeats(peers, host, guest, hostRace, guestRace, hostRun, guestRun);
    }

    // A run each, flown together from the window's opening, every zone in course order.
    private static void FlyBoth(RaceSeats s, int hostGap, int guestGap)
    {
        for (int step = 1; step < StepLimit && (s.HostRun.CompletedCount < s.HostRun.TotalCount || s.GuestRun.CompletedCount < s.GuestRun.TotalCount); step++)
        {
            Step(s.Peers);
            if (step % hostGap == 0 && s.HostRun.CompletedCount < s.HostRun.TotalCount)
            {
                StuntRaceSuites.ClearZone(s.HostRun, s.HostRun.Zones[s.HostRun.CompletedCount]);
            }

            if (step % guestGap == 0 && s.GuestRun.CompletedCount < s.GuestRun.TotalCount)
            {
                StuntRaceSuites.ClearZone(s.GuestRun, s.GuestRun.Zones[s.GuestRun.CompletedCount]);
            }
        }
    }

    // Both machines' clocks to time up with nobody in a run, so the host's next step ends its race.
    private static void CloseWindow(RaceSeats s)
    {
        s.GuestRace.Advance(s.GuestRace.TimeLeft);
        s.HostRace.Advance(s.HostRace.TimeLeft);
    }

    private static string MenuRows(UI.Menu.Original.OriginalRaceBoard? board) =>
        board?.Menu is { } menu ? string.Join("|", menu.Items.Select(i => i.Label)) : "(no menu)";

    private static string Table(IReadOnlyList<RaceTableRow>? rows) =>
        rows == null ? "(none)" : string.Join(" ", rows.Select(r => $"{r.Pilot}/{r.Best}{(r.Left ? "/left" : "")}"));

    // Steps both machines until each has released its start and opened its window. The guest hears
    // the host's start word a link later, so only its catch-up puts its window on the host's step.
    // Each own seat's position as its window opens goes into `at`.
    private static void Opening(TestContext ctx, string cell, GameSession[] peers, StuntRace hostRace, StuntRace guestRace, int within,
        Vector3[]? at = null)
    {
        var released = new[] { -1, -1 };
        var opened = new[] { -1, -1 };
        var races = new[] { hostRace, guestRace };
        for (int step = 0; step < StepLimit && opened.Any(s => s < 0); step++)
        {
            Step(peers);
            for (int machine = 0; machine < 2; machine++)
            {
                if (released[machine] < 0 && !peers[machine].StartHeld)
                {
                    released[machine] = step;
                }

                if (opened[machine] < 0 && races[machine].MayStartRun)
                {
                    opened[machine] = step;
                    if (at != null)
                    {
                        at[machine] = peers[machine].SeatRigs[machine].Controller!.WorldPosition;
                    }
                }
            }
        }

        int lag = released[1] - released[0];
        float caught = peers[1].Wire.Race?.CaughtUp ?? 0f;
        int caughtSteps = Mathf.RoundToInt(caught / GameClock.FixedDt);
        ctx.Check(lag >= 3, $"[{cell}] the guest is released {lag} steps after the host, the link's latency (released at {released[0]}, {released[1]})");
        ctx.Check(opened.All(s => s >= 0) && opened[1] >= opened[0] && opened[1] - opened[0] <= within,
            $"[{cell}] yet the guest's window opens on the host's step or at most {within} after, never before ({opened[0]}, {opened[1]}), its opening having caught up {caughtSteps} steps ({caught:0.000} s)");
        ctx.Check(caughtSteps > 0 && Math.Abs(caughtSteps - lag) <= within,
            $"[{cell}] and the catch-up matches the lag the start word took ({caughtSteps} against {lag})");
    }

    // The host's late hold puts it in a run at time up. The guest holds later, so it is on its
    // approach at time up and its run starts after it. That run counts, finished in the final run,
    // the guest's hold there is refused, and the host's pilot is still in a run.
    private static void FinalRun(TestContext ctx, string cell, GameSession[] peers, FlightController host, FlightController guest,
        StuntRace hostRace, StuntRace guestRace, StuntMission hostRun, StuntMission guestRun)
    {
        float jump = hostRace.TimeLeft - LateHoldSeconds;
        hostRace.Advance(jump);
        guestRace.Advance(jump);
        host.HoldActionForTest(InputAction.Respawn, true);
        Steps(peers, HoldFrames);
        host.HoldActionForTest(InputAction.Respawn, false);
        CourseFlight.Until(peers, () => hostRace.TimeLeft <= ApproachHoldSeconds);
        int guestStarted = hostRace.Of(1)!.RunsStarted;
        guest.HoldActionForTest(InputAction.Respawn, true);
        Steps(peers, HoldFrames);
        guest.HoldActionForTest(InputAction.Respawn, false);

        bool counted = CourseFlight.Until(peers, () => !host.StartCount.Running);
        Steps(peers, 6);
        StuntRaceSuites.ClearZone(hostRun, hostRun.Zones[0]);
        bool up = CourseFlight.Until(peers, () => hostRace.Phase == StuntRacePhase.FinalRun && guestRace.Phase == StuntRacePhase.FinalRun
                                     && guestRace.Of(0)!.CurrentZones == 1);
        var approach = hostRace.Of(1)!;
        ctx.Check(counted && up && guest.StartCount.Running && approach.OnApproach && approach.RunsStarted == guestStarted
                  && hostRace.Racers.All(r => r.InRun) && guestRace.Racers.All(r => r.InRun),
            $"[{cell}] the host's late hold puts it in a run at time up, and the guest, holding {ApproachHoldSeconds:0} s before time up, is on its approach behind its count, in a run on both boards ({hostRace.Phase}/{guestRace.Phase}, in a run {string.Join("", hostRace.Racers.Select(r => r.InRun ? 1 : 0))}/{string.Join("", guestRace.Racers.Select(r => r.InRun ? 1 : 0))}, count running={guest.StartCount.Running}, on its approach={approach.OnApproach})");

        bool go = CourseFlight.Until(peers, () => !guest.StartCount.Running);
        Steps(peers, 6);
        StuntRaceSuites.ClearZone(guestRun, guestRun.Zones[0]);
        bool begun = CourseFlight.Until(peers, () => hostRace.Of(1)!.CurrentZones == 1 && guestRace.Of(1)!.CurrentZones == 1);
        ctx.Check(go && begun && hostRace.Phase == StuntRacePhase.FinalRun && !approach.OnApproach && approach.RunsStarted == guestStarted + 1,
            $"[{cell}] the guest's run starts at its GO after time up, and the host counts it and its zone ({hostRace.Phase}, runs started {approach.RunsStarted - guestStarted}, zones {approach.CurrentZones})");

        int respawns = guest.RespawnCount;
        guest.HoldActionForTest(InputAction.Respawn, true);
        Steps(peers, HoldFrames);
        guest.HoldActionForTest(InputAction.Respawn, false);
        Step(peers);
        ctx.Check(guest.RespawnCount == respawns && !guest.StartCount.Running,
            $"[{cell}] the guest's hold in the final run is refused by the host's window ({guest.RespawnCount - respawns} respawn(s))");

        for (int k = 1; k < guestRun.TotalCount; k++)
        {
            Steps(peers, FinalGap);
            StuntRaceSuites.ClearZone(guestRun, guestRun.Zones[k]);
        }

        float guestFinal = guestRun.Elapsed;
        var finalSplits = Splits(guestRun);
        bool early = guest.Spectating;
        int waited = 0;
        for (; waited < StepLimit && !(guest.Spectating && hostRace.Of(1)!.RunsFinished == 2 && guestRace.Of(1)!.RunsFinished == 2); waited++)
        {
            Step(peers);
        }

        bool reached = hostRace.Of(1)!.RunsFinished == 2 && guestRace.Of(1)!.RunsFinished == 2;
        ctx.Check(reached && hostRace.Phase == StuntRacePhase.FinalRun && hostRace.Of(1)!.BestTime == guestFinal
                  && guestRace.Of(1)!.BestTime == guestFinal && guestRace.Of(1)!.Splits.SequenceEqual(finalSplits),
            $"[{cell}] the guest's run finished after time up, {StuntMission.FormatTime(guestFinal)}, counts as its best on both boards while the host's pilot flies on ({hostRace.Phase})");
        Agree(ctx, cell, "after the final run", hostRace, guestRace, firstIndex: 1);

        // The guest, its run finished and still flying, watches the host's copy as soon as its board says
        // so, with no crash camera's wait.
        var hostCopy = peers[1].SeatRigs[0].Controller!;
        var watcher = peers[1].SpectatorCameras.FirstOrDefault();
        var offered = watcher?.LockCandidates?.Invoke().ToList();
        int due = CrashCameraSteps(guest);
        ctx.Check(!early && guest.Spectating && waited < due && ReferenceEquals(watcher?.Follow, hostCopy)
                  && guest.ControlHold == FlightControlHold.All && !host.Spectating,
            $"[{cell}] the guest, its run finished while the host's pilot flies on, spectates the host's copy within the link's round trip, short of the crash camera's time, its own aeroplane taking no input, and the host's pane flies on ({waited} steps, crash camera {due}, following the copy={ReferenceEquals(watcher?.Follow, hostCopy)}, hold {guest.ControlHold}, host spectating={host.Spectating})");
        var runHud = guest.PilotHud.StuntRun;
        string hostName = guestRace.Of(0)!.Callsign;
        string? named = runHud?.WatchingLine;
        watcher?.FollowNode(null);
        string? released = runHud?.WatchingLine;
        watcher?.PressLockForTest();
        ctx.Check(offered is { Count: 1 } && ReferenceEquals(offered[0], hostCopy) && ReferenceEquals(watcher!.Follow, hostCopy),
            $"[{cell}] its target key offers the racers still in a run, the host's copy and not its own aeroplane, and locks back onto it ({offered?.Count} offered)");
        ctx.Check(runHud is { StatusShown: true } && runHud.IsVisibleInTree() && runHud.Race == guestRace
                  && guest.PilotHud.MessageStack is not { Visible: true }
                  && named == $"WATCHING {hostName}" && released == null && runHud.WatchingLine == named,
            $"[{cell}] the guest's spectating pane keeps its run HUD alone, the race clock, and names the host's pilot it watches, the name following the lock off and back ({runHud?.IsVisibleInTree()}, '{named}' then '{released}' then '{runHud?.WatchingLine}', host '{hostName}')");

        // The finished aeroplane left the world at the handoff, here and, once the word crosses, on the host.
        var guestCopy = peers[0].SeatRigs[1].Controller!;
        bool gone = CourseFlight.Until(peers, () => guestCopy.Inert);
        ctx.Check(gone && guest.Inert && !guest.InPlay && !guest.Crashed && !guestCopy.InPlay && !guestCopy.Crashed && host.InPlay && hostCopy.InPlay,
            $"[{cell}] the guest's finished aeroplane leaves the world at the handoff on both machines, neither copy crashed, while the host's flies on on both (guest inert {guest.Inert}/{guestCopy.Inert}, crashed {guest.Crashed}/{guestCopy.Crashed}, host in play {host.InPlay}/{hostCopy.InPlay})");

        // The race-presence rule keeps every race body still in the world off the aircraft layer, so no ram can happen.
        var pair = new[] { hostCopy, host };
        ctx.Check(pair.All(c => c.Modes.Racing && !c.Shootable),
            $"[{cell}] the host's aeroplane, still in a run, is off the aircraft layer on both machines ({string.Join(", ", pair.Select(c => $"{c.Modes.Racing}/{c.Shootable}"))})");
    }

    // The guest's clock passes its cap and its race waits; the host's reaching the cap ends both.
    private static void Cap(TestContext ctx, string cell, GameSession[] peers, StuntRace hostRace, StuntRace guestRace)
    {
        guestRace.Advance(StuntRace.FinalRunCap + 10f);
        Steps(peers, 10);
        bool waited = guestRace.Phase == StuntRacePhase.FinalRun;

        // Three steps short of the host's cap, so its own step ends it and says so in the same step.
        hostRace.Advance(hostRace.FinalRunLeft - (3f * GameClock.FixedDt));
        int hostEnded = -1;
        int guestEnded = -1;
        for (int step = 0; step < StepLimit && guestEnded < 0; step++)
        {
            Step(peers);
            hostEnded = hostEnded < 0 && hostRace.Ended ? step : hostEnded;
            guestEnded = guestEnded < 0 && guestRace.Ended ? step : guestEnded;
        }

        var cut = hostRace.Of(0)!;
        ctx.Check(waited && hostEnded >= 0 && guestEnded >= hostEnded && !cut.InRun && cut.RunsFinished == 1,
            $"[{cell}] the guest's race runs past its own cap and ends on the host's, which cut the host pilot's run at the cap (guest waited {waited}, ended at steps {hostEnded}/{guestEnded}, host pilot finished {cut.RunsFinished})");
        Agree(ctx, cell, "at the end", hostRace, guestRace, firstIndex: 1);
    }

    // Both boards list the same order and every pilot's same best and splits.
    private static void Agree(TestContext ctx, string cell, string when, StuntRace hostRace, StuntRace guestRace, int firstIndex)
    {
        var a = hostRace.Standings();
        var b = guestRace.Standings();
        bool same = a.Select(r => r.Index).SequenceEqual(b.Select(r => r.Index)) && a[0].Index == firstIndex
            && a.Zip(b).All(p => p.First.BestTime == p.Second.BestTime && p.First.Splits.SequenceEqual(p.Second.Splits)
                                 && p.First.RunsFinished == p.Second.RunsFinished && p.First.RunsStarted == p.Second.RunsStarted);
        ctx.Check(same, $"[{cell}] {when}, both boards rank {string.Join(" ", a.Select(r => r.Callsign))} | {string.Join(" ", b.Select(r => r.Callsign))} with the same bests and splits");
    }

    private static List<float?> Splits(StuntMission run) => run.Zones.Select(z => (float?)z.CompletedAt).ToList();

    // A seat's crash camera time in whole steps, which a pane out of a run waits before it spectates.
    private static int CrashCameraSteps(FlightController seat) => Mathf.CeilToInt(seat.CrashCameraSeconds / GameClock.FixedDt);

    // Every seat crashed and held down past its crash camera's time. Answers whether each copy on
    // the other machine then reads the wreck, the control for its return.
    private static bool[] CrashDown(RaceSeats s, FlightController[] seats, FlightController[] copies)
    {
        foreach (var seat in seats)
        {
            seat.DebugForceCrash();
        }

        Steps(s.Peers, CrashCameraSteps(s.Host) + 5);
        return copies.Select(c => c.Crashed && !c.InPlay).ToArray();
    }

    // Each owner's return from a crash reaches the other machine: its copy leaves the wreck and
    // flies on near its owner.
    private static void CopiesFly(TestContext ctx, string cell, string how, RaceSeats s, FlightController[] seats,
        FlightController[] copies, string[] names, bool[] downed)
    {
        Steps(s.Peers, FollowSteps);
        for (int i = 0; i < seats.Length; i++)
        {
            var copy = copies[i];
            float gap = copy.WorldPosition.DistanceTo(seats[i].WorldPosition);
            ctx.Check(downed[i] && !copy.Crashed && copy.InPlay && !seats[i].Crashed && seats[i].InPlay && gap < FollowReach,
                $"[{cell}] the other machine's copy of the {names[i]}, a wreck before its {how} (control: {downed[i]}), flies again once the {names[i]} returns from its crash, near its owner (copy crashed={copy.Crashed} in play={copy.InPlay}, owner crashed={seats[i].Crashed} in play={seats[i].InPlay}, {gap:0.0} m apart {FollowSteps} steps on)");
        }
    }

    private static string Names(StuntRace race) => string.Join(" ", race.Racers.Select(r => $"{r.Index}:{r.Callsign}"));

    // The respawn control down on every listed seat for `frames` steps, then up for the one step its
    // release resolves on.
    private static void Press(GameSession[] peers, FlightController[] seats, int frames)
    {
        Hold(peers, seats, frames);
        Release(seats);
        Step(peers);
    }

    private static void Hold(GameSession[] peers, FlightController[] seats, int frames)
    {
        foreach (var seat in seats)
        {
            seat.HoldActionForTest(InputAction.Respawn, true);
        }

        Steps(peers, frames);
    }

    private static void Release(FlightController[] seats)
    {
        foreach (var seat in seats)
        {
            seat.HoldActionForTest(InputAction.Respawn, false);
        }
    }

    private static void Steps(GameSession[] peers, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            Step(peers);
        }
    }

    // Each session's own clock is framed first, as its rendered frame does. A held start frames no
    // time, and the clock readings the guest's catch-up takes stay as real as in play.
    private static void Step(GameSession[] peers)
    {
        foreach (var session in peers)
        {
            session.SimClock?.BeginFrame(GameClock.FixedDt);
            session._PhysicsProcess(GameClock.FixedDt);
        }
    }

    // One pair's own seats, races and courses.
    private sealed record RaceSeats(GameSession[] Peers, FlightController Host, FlightController Guest, StuntRace HostRace,
        StuntRace GuestRace, StuntMission HostRun, StuntMission GuestRun);
}
