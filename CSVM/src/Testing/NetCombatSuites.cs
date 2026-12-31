using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3.Files;
using CSVM.Net;
using CSVM.Session;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.UI.Boards;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Combat between whole sessions in one process: what one machine fires, what it
/// claims, what it dies of, where it comes back. The rig is
/// <see cref="NetSessionSuites"/>'s, one session per peer under its own <see cref="SubViewport"/>
/// and <see cref="World3D"/>. A rule asserted here is therefore a rule between machines. Two
/// suites add a third session with the guest-to-guest link cut. That cut is the only way to tell
/// a relayed or granted message from a direct one.</summary>
internal static class NetCombatSuites
{
    private const string MpMission = "MP1";

    private const ulong HostSeed = 0xC0FFEE01UL;

    // Steps both ends are driven through between one event and the assertion on it. A reliable
    // payload crosses this link inside a handful; the rest is the damage and death path settling.
    private const int SettleSteps = 20;

    // How long the gun is held for the fire-event reading, in sim steps. It is also how long the
    // last events are given to land after the trigger is released.
    private const int BurstSteps = 60;

    // The scripted flight the star's three owners fly. Each aeroplane is then somewhere its own,
    // so a reconstruction can be told from the aeroplane beside it.
    private const string TrackedFlight = "--hold=0.6,0.9,0,1";

    private const int StarFlightSteps = 180;

    // The crash-camera wait every seat is cut to for the spawn suite, in seconds. The match's own
    // three seconds are 180 sim steps per death, and nothing here reads the wait itself.
    private const float QuickRespawn = 0.5f;

    // How long a death is given to come back, in sim steps: the wait above, the ask to the host
    // and the grant back. Room to spare, on a link that carries each leg in one step.
    private const int GrantSteps = 120;

    // How close to a table entry a placed aeroplane counts as standing on it, in metres,
    // horizontally. Wider than the opening reading's metre: a granted aeroplane already flies at
    // the multiplayer opening speed by the step its grant is seen to land.
    private const float EntryTolerance = 5f;

    // The host's clock for the match-state suite, the shortest whole minute --vs-time= takes. Its
    // kill target is HostKillTarget, two kills' worth.
    private const int HostTimeMinutes = 1;

    // What the two guests are launched on instead. Neither row is the host's, so a guest showing
    // the host's row is showing something that crossed the wire.
    private const int GuestKillTarget = 9;
    private const int GuestTimeMinutes = 9;

    // The lives suite's limit, and how long a seat with no respawn timer is watched: a second past
    // the match's own three-second crash camera.
    private const int MatchLives = 2;
    private const int WaitSteps = 240;

    // Steps that span a whole match-state tick whatever step the window opens on.
    private const int TickSteps = MatchStateCadence.TickStepInterval + 1;

    // How far a guest's board may rise behind the host's, in sim steps: the steps a perfect
    // loopback takes to carry the host's end message.
    private const int BoardLagSteps = 2;

    // How far one host frame is wound on for the slew reading, in seconds. Past
    // NetClockSlew.SnapSeconds on purpose: a snap is countable and a walk is not.
    private const double SlewLeadSeconds = 6.0;

    // The guest's pick in the host-left suite's lobby, a stock airframe other than the starter.
    private const byte PickedAirframe = UI.Menu.CoopGuestPick.StarterAirframe == 1 ? 2 : 1;

    // The airframe order every peer reads a roster's airframe index against. Two different
    // entries, so a seat's pick crossing the wire cannot be satisfied by both ends sharing a default.
    private static readonly string[] Airframes = { "player_pfighter", "player_fbrand" };

    // How a lobby Dogfight's host goes in HostLeaves.
    private enum HostExit
    {
        LinkDropped,
        WindowClosed,
        PauseSheet,
        PauseSheetOlderGuest,
        PauseSheetRoundlessGuest,
        AfterTheEnd,
    }

    [Suite("net-combat-events",
        "a host session and a guest session in one process: the rounds one owner fires are spawned "
        + "on the other from its fire events and nowhere else, a smoke screen one owner lays is laid "
        + "behind its copy on the other without spending the copy's ammo, a guest's rocket at a structure it has "
        + "selected bursts beside it on the host as on the guest, a hit on an aeroplane flown "
        + "elsewhere spends nothing locally and lands as damage on the machine that owns it, whose "
        + "hull report builds the copy's pending crash rig; the owner's whole ledger, a ram's spend "
        + "included, is mirrored into the other machine's copy, which plays the same damage stages "
        + "off it, takes the whole pair alone from a ledger counting other zones, and shows nothing "
        + "once out of play; a "
        + "guest kills the host and the host kills the guest with the score agreeing on both "
        + "peers, the suicide and turret-kill causes score as the decode says, and a guest's report "
        + "of a seat it does not fly, of its own seat already down, or of a death notice only the "
        + "host sends, scores nothing")]
    internal static void CombatEventsCrossTheWire(TestContext ctx)
    {
        var spec = MatchSpec(ctx, out _);
        // A clean link: every assertion below is about a rule, and a dropped round would read as
        // a broken rule. The lossy link is asserted on in net-aircraft-replication.
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(4211));
        var roster = Roster(2, spec);
        var weapons = WeaponDefs.Load(ctx.Zrdr);
        var gun = weapons.All.FirstOrDefault(w => w.IsCannon && w.HealthDamage is > 0f);
        if (gun == null)
        {
            throw new SuiteSkippedException($"the weapon catalogue holds no cannon with health damage");
        }

        var ambient = Ambient.Save();
        Ends? host = null;
        Ends? guest = null;
        try
        {
            host = Ends.Open(ctx, spec, mesh[0], isHost: true, HostSeed, roster);
            guest = Ends.Open(ctx, spec, mesh[1], isHost: false, HostSeed + 1, null);
            ctx.Check(host.Built && guest.Built,
                $"both sessions build in one process (host {host.Built}, guest {guest.Built})");
            if (!host.Built || !guest.Built)
            {
                return;
            }

            Lockstep(SettleSteps, host.Session, guest.Session);
            FireEvents(ctx, host.Session, guest.Session);
            SmokeEvents(ctx, host.Session, guest.Session, weapons);
            SelectedTargetEvents(ctx, host.Session, guest.Session, weapons);
            HitRouting(ctx, host.Session, guest.Session, gun);
            LedgerMirror(ctx, host.Session, guest.Session);
            Kills(ctx, host.Session, guest.Session);
            MirrorAfterDeath(ctx, host.Session, guest.Session);
            Causes(ctx, host.Session, guest.Session);
        }
        finally
        {
            guest?.Close();
            host?.Close();
            ambient.Restore();
        }
    }

    [Suite("net-relay-star",
        "three sessions in one process with the two guests unlinked from each other, so the host "
        + "is their only path: each guest's aeroplane moves on the other guest's world and stays "
        + "on its owner's own track rather than the third aeroplane's, a guest's gunfire spawns "
        + "rounds under its own seat on the other guest, and the host forwards every arrival "
        + "exactly once, never back to the peer it came from")]
    internal static void TheHostRelaysBetweenGuests(TestContext ctx)
    {
        var spec = MatchSpec(ctx, out var table, TrackedFlight);
        if (table.Count < 3)
        {
            throw new SuiteSkippedException($"{ctx.Chapter}/{MpMission} authors fewer than three spawns");
        }

        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(8123));
        // The star itself, cut before any session binds. Neither guest ever sees the other as a
        // peer, so anything that reaches it came through the host.
        mesh[1].Disconnect(2);
        var roster = Roster(3, spec);

        var ambient = Ambient.Save();
        Ends? host = null;
        Ends? first = null;
        Ends? second = null;
        try
        {
            host = Ends.Open(ctx, spec, mesh[0], isHost: true, HostSeed, roster);
            first = Ends.Open(ctx, spec, mesh[1], isHost: false, HostSeed + 1, null);
            second = Ends.Open(ctx, spec, mesh[2], isHost: false, HostSeed + 2, null);
            ctx.Check(host.Built && first.Built && second.Built,
                $"three sessions build in one process (host {host.Built}, first {first.Built}, second {second.Built})");
            if (!host.Built || !first.Built || !second.Built)
            {
                return;
            }

            ctx.Check(first.Session.Wire.Link!.Peers.Count == 1 && second.Session.Wire.Link!.Peers.Count == 1
                      && host.Session.Wire.Link!.Peers.Count == 2,
                $"the two guests hold one peer each and the host holds both ({first.Session.Wire.Link!.Peers.Count}, {second.Session.Wire.Link!.Peers.Count}, {host.Session.Wire.Link!.Peers.Count})");

            // Past the start barrier first. A guest's loaded word is the host's own to take, and is
            // never forwarded, so it belongs outside the relay count.
            NetStartSuites.UntilStarted(host.Session, first.Session, second.Session);
            Relay(ctx, host.Session, first.Session, second.Session);
        }
        finally
        {
            second?.Close();
            first?.Close();
            host?.Close();
            ambient.Restore();
        }
    }

    [Suite("net-spawn-rotation",
        "three sessions in one process with the two guests unlinked from each other: every seat "
        + "opens on the same spawn table entry with no spawn event applied anywhere, so the "
        + "opening placement is the shared seed's walk alone; over a sequence of deaths each "
        + "returning seat is put back by exactly one host grant, on one real table entry, the same "
        + "entry on all three peers and never the one it was downed at; and a grant naming an "
        + "entry the host's own rotation refuses is still obeyed to the letter by both guests")]
    internal static void TheHostGrantsEverySpawn(TestContext ctx)
    {
        var spec = MatchSpec(ctx, out var table);
        if (table.Count < 4)
        {
            throw new SuiteSkippedException($"{ctx.Chapter}/{MpMission} authors fewer than four spawns");
        }

        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(3307));
        // The star, cut before any session binds. An ask reaches the host alone and a grant comes
        // back from it alone, so nothing here is two guests agreeing between themselves.
        mesh[1].Disconnect(2);
        var roster = Roster(3, spec);

        var ambient = Ambient.Save();
        Ends? host = null;
        Ends? first = null;
        Ends? second = null;
        try
        {
            host = Ends.Open(ctx, spec, mesh[0], isHost: true, HostSeed, roster);
            first = Ends.Open(ctx, spec, mesh[1], isHost: false, HostSeed + 1, null);
            second = Ends.Open(ctx, spec, mesh[2], isHost: false, HostSeed + 2, null);
            ctx.Check(host.Built && first.Built && second.Built,
                $"three sessions build in one process (host {host.Built}, first {first.Built}, second {second.Built})");
            if (!host.Built || !first.Built || !second.Built)
            {
                return;
            }

            var peers = new[] { host.Session, first.Session, second.Session };
            var placed = Opening(ctx, table, peers);
            Returns(ctx, table, peers, placed);
            ObeyedVerbatim(ctx, table, peers, placed);
        }
        finally
        {
            second?.Close();
            first?.Close();
            host?.Close();
            ambient.Restore();
        }
    }

    [Suite("net-match-state",
        "three sessions in one process with the two guests unlinked from each other and launched "
        + "on limits of their own: both guests take the host's kill target and time limit off the "
        + "wire, neither moves a match clock when stepped without the host, the host's session "
        + "clock reaches both slews through the same tick, a guest that counts the target locally "
        + "neither ends its match nor raises its board, its board leaves Restart off and says the "
        + "host calls the rematch while the host's offers it, its own rematch key does nothing, and a "
        + "match ended on the kill limit and then level on the time limit holds all three machines with "
        + "the same reason and the same scoreboard, every pane posting \"Game Over:\" over the "
        + "winner the host named (the leader's callsign, then Draw), even on a guest whose own copy "
        + "of the scores was skewed before the time limit to rank another seat first; after each end "
        + "every results board waits out the end's hold under those lines, the host's R inside it "
        + "rematching nothing, then rises on all three machines within two steps of one another")]
    internal static void MatchStateIsTheHostsAlone(TestContext ctx)
    {
        // The scripted climb the star suites fly. This suite is the longest of the three, and a
        // seat that flies itself into the ground scores a suicide against the kill limit below.
        var spec = MatchSpec(ctx, out var table, TrackedFlight,
            $"--vs-kills={HostKillTarget(ctx)}", $"--vs-time={HostTimeMinutes}");
        // The guests are launched on limits that are not the host's. A limit one of them shows
        // therefore crossed the wire, rather than being one its own command line held.
        var guestSpec = MatchSpec(ctx, out _, TrackedFlight,
            $"--vs-kills={GuestKillTarget}", $"--vs-time={GuestTimeMinutes}");
        if (table.Count < 3)
        {
            throw new SuiteSkippedException($"{ctx.Chapter}/{MpMission} authors fewer than three spawns");
        }

        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(5507));
        // The star, cut before any session binds. A guest's state came from the host or from
        // nowhere, since the two guests never see each other at all.
        mesh[1].Disconnect(2);
        var roster = Roster(3, spec);

        var ambient = Ambient.Save();
        Ends? host = null;
        Ends? first = null;
        Ends? second = null;
        try
        {
            host = Ends.Open(ctx, spec, mesh[0], isHost: true, HostSeed, roster);
            first = Ends.Open(ctx, guestSpec, mesh[1], isHost: false, HostSeed + 1, null);
            second = Ends.Open(ctx, guestSpec, mesh[2], isHost: false, HostSeed + 2, null);
            ctx.Check(host.Built && first.Built && second.Built,
                $"three sessions build in one process (host {host.Built}, first {first.Built}, second {second.Built})");
            if (!host.Built || !first.Built || !second.Built)
            {
                return;
            }

            var peers = new[] { host.Session, first.Session, second.Session };
            Lockstep(SettleSteps, peers);
            Limits(ctx, peers);
            ClockOwnership(ctx, peers);
            Slew(ctx, peers);
            NoEarlyHold(ctx, peers);
            EndsOnTheKillLimit(ctx, peers);
            Rematch(ctx, peers);
            EndsOnTheTimeLimit(ctx, peers);
        }
        finally
        {
            second?.Close();
            first?.Close();
            host?.Close();
            ambient.Restore();
        }
    }

    [Suite("net-versus-lives",
        "two pairs of sessions in one process on the lobby's lives rules: with two lives a guest's "
        + "seat comes back after its first death and stays down after its second on both machines, "
        + "the host refusing its ask, the spent seat watching the host's aircraft and the match "
        + "ending on reason 4, the guest's pane reading its lives line under the kill lines and the "
        + "ending over them, and with Auto "
        + "Respawn off a downed seat stays down past the crash camera until its pilot presses Fire "
        + "Guns, then comes back through the host's grant")]
    internal static void TheLobbysLivesRule(TestContext ctx)
    {
        var limited = MatchSpec(ctx, out _, $"--vs-lives={MatchLives}");
        var pressed = MatchSpec(ctx, out _, "--vs-no-respawn");
        var ambient = Ambient.Save();
        var ends = new List<Ends>();
        try
        {
            var spent = Pair(ctx, limited, 6101, ends);
            if (spent != null)
            {
                LastLife(ctx, spent);
            }

            var waiting = Pair(ctx, pressed, 6203, ends);
            if (waiting != null)
            {
                WaitsForThePilot(ctx, waiting);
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

    [Suite("net-versus-host-left",
        "a lobby Dogfight flown by a host and a guest through their doors over a perfect loopback: a "
        + "host whose link drops ends the guest's flight with Host left the game and the host "
        + "retires the guest's seat, a host whose window closes sends the guest a close notice that "
        + "ends the guest's flight the same way, and a host leaving through its pause sheet calls the "
        + "game off: both machines land on the lobby itself with their doors kept, every player's "
        + "team and plane as before the flight on both machines, and the host can launch again; a "
        + "guest whose loaded word came from an older build, or named no round of the flight, is "
        + "dropped instead and leaves with Host left the game; a host leaving a match that has "
        + "already ended lands on Game Scores, calls nothing off and keeps its door, the guest's "
        + "link up")]
    internal static void AVersusHostLeaves(TestContext ctx)
    {
        var spec = MatchSpec(ctx, out _);
        var ambient = Ambient.Save();
        try
        {
            HostLeaves(ctx, spec, 7301, HostExit.LinkDropped);
            HostLeaves(ctx, spec, 7302, HostExit.WindowClosed);
            HostLeaves(ctx, spec, 7303, HostExit.PauseSheet);
            HostLeaves(ctx, spec, 7304, HostExit.PauseSheetOlderGuest);
            HostLeaves(ctx, spec, 7305, HostExit.PauseSheetRoundlessGuest);
            HostLeaves(ctx, spec, 7306, HostExit.AfterTheEnd);
        }
        finally
        {
            ambient.Restore();
        }
    }

    [Suite("net-kill-line",
        "a host session and a guest session in one process: each Dogfight death posts the "
        + "original's kill lines once on both machines, the victim above Destroyed by the killer, "
        + "a death with no killer as Self-Destroyed and a turret owner's kill as Killed by its Turret. "
        + "A lobby launch names the host's seat by its callsign rather than its game's name, and the "
        + "guest's seat by the callsign its pick carried, so each kill reads Destroyed by that callsign "
        + "on both machines")]
    internal static void EveryMachinePostsTheKill(TestContext ctx)
    {
        var spec = MatchSpec(ctx, out _);
        var ambient = Ambient.Save();
        var ends = new List<Ends>();
        try
        {
            var peers = Pair(ctx, spec, 6307, ends);
            if (peers == null)
            {
                return;
            }

            foreach (var rig in peers.SelectMany(p => p.SeatRigs))
            {
                if (rig.Controller is { } pilot)
                {
                    pilot.Rule = pilot.Rule with { AutoRespawnAfter = QuickRespawn };
                }
            }

            var host = peers[0];
            var guest = peers[1];
            var words = MatchWording.Read(ctx);
            words.Check(ctx, Array.Empty<string>(),
                new[] { HudMessages.DestroyedByKey, HudMessages.SelfDestroyedKey, HudMessages.KilledByTurretKey });
            KillLines(ctx, peers, "the guest kills the host", ("host", words.DestroyedBy("guest1")), ("host", "Destroyed by guest1"),
                () => host.SeatRigs[0].Controller!.DebugForceCrash(host.SeatRigs[1].Controller!.PlayerIndex));
            KillLines(ctx, peers, "the host kills the guest", ("guest1", words.DestroyedBy("host")), ("guest1", "Destroyed by host"),
                () => guest.SeatRigs[1].Controller!.DebugForceCrash(guest.SeatRigs[0].Controller!.PlayerIndex));
            KillLines(ctx, peers, "the guest crashes with nobody to charge", (words.SelfDestroyed("guest1"), null),
                ("guest1 Self-Destroyed", null), () => guest.SeatRigs[1].Controller!.DebugForceCrash());
            KillLines(ctx, peers, "a turret owner's kill", ("guest1", words.KilledByTurret("host")), ("guest1", "Killed by host Turret"),
                () => guest.Wire.Link!.Send(guest.Wire.Link.HostPeer,
                    new DeathMessage(1, 0, NetDeathCause.TurretOwner, 0u), NetChannels.Events));
            foreach (var end in Enumerable.Reverse(ends))
            {
                end.Close();
            }

            NamedHostKills(ctx, spec, 6308, words);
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

    [Suite("net-remote-aircraft-sounds",
        "a host session and a guest session in one process, both with sound: a choke of either "
        + "player's aeroplane sounds snd_propstop once on the other machine; the guest's crash or "
        + "the host's lethal ram sounds snd_propstop once and one airburst at the kill there, each "
        + "at the aeroplane, also when a choke has already stopped its propellers; the copy there "
        + "dies by its airframe's own destroy def, as the original's does; the dying pilot's own "
        + "machine starts no sound in the world for any of it and plays the stop and the explosion "
        + "once each on that pilot's own mix")]
    internal static void ARemoteAircraftIsHeard(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(ctx.Chapter), $"{ctx.Chapter} gamez");
        ctx.RequireData(ctx.MissionZrdr(ctx.Chapter, MpMission), $"{ctx.Chapter}/{MpMission} zrdr");
        // ⚠ Not MatchSpec, whose --mute loads no sound, so no cue could count.
        var spec = SessionSpec.Parse(new[]
        {
            "--vs", $"--chapter={ctx.Chapter}", $"--mission={MpMission}", "--players=1", "--no-pads",
        });
        var ambient = Ambient.Save();
        var ends = new List<Ends>();
        try
        {
            if (Pair(ctx, spec, 6960, ends) is not { } peers)
            {
                return;
            }

            HeardAbroad(ctx, peers, seat: 1, "crash", own => own.DebugForceCrash(peers[1].SeatRigs[0].Controller!.PlayerIndex));
            HeardAbroad(ctx, peers, seat: 0, "lethal ram", own => own.TakeCollisionHit(1e6f, 1e6f, own.WorldPosition, striker: 1));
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

    // One Dogfight launch, plus the spawn table both ends walk. Every peer is launched with the
    // same arguments unless a suite hands one its own. What otherwise differs between them is the
    // roster and the seed, which the join sets.
    internal static SessionSpec MatchSpec(TestContext ctx, out IReadOnlyList<SpawnPoint> table,
        params string[] extraArgs)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, MpMission);
        ctx.RequireData(ctx.ChapterTextures(ctx.Chapter), $"{ctx.Chapter} textures");
        var args = new List<string> { "--vs" };
        args.AddRange(Arena(ctx));
        args.AddRange(new[] { "--players=1", "--mute", "--no-pads" });
        args.AddRange(extraArgs);
        var spec = SessionSpec.Parse(args.ToArray());
        var loaded = new SpawnPicker(spec).LoadSpawnList(missionZrdr, spec.World.Scenario);
        if (loaded is not { Count: >= 2 })
        {
            throw new SuiteSkippedException($"{ArenaTable(ctx, spec)} holds no usable spawn table");
        }

        table = loaded;
        return spec;
    }

    // A match flies the data root's MP map when the root carries one, so a run on the install keeps
    // walking the shipped table. Otherwise it flies the empty stage, its own spawn table and its
    // arena of flags and rearm nodes. The MP map's gates run only when it is chosen, and the note
    // names the arena in the report. A mode with its own map names it, as Capture the Flag does MP2.
    internal static string[] Arena(TestContext ctx, bool gateChapterGamez = true, string mission = MpMission)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, mission);
        if (!missionZrdr.Exists)
        {
            ctx.Note($"arena: --stage=empty and its spawn ring, the data root carries no {ctx.Chapter}/{mission}");
            return new[] { "--stage=empty" };
        }

        if (gateChapterGamez)
        {
            ctx.RequireData(ctx.ChapterGamez(ctx.Chapter), $"{ctx.Chapter} gamez");
        }

        ctx.Note($"arena: {ctx.Chapter}/{mission} and its net.zrd table");
        return new[] { $"--chapter={ctx.Chapter}", $"--mission={mission}" };
    }

    // What a skip names as the table a match walked, so an empty-stage skip points at the ring.
    internal static string ArenaTable(TestContext ctx, SessionSpec spec) =>
        spec.World.EmptyStage ? "the empty stage's spawn ring" : $"{ctx.Chapter}/{MpMission}'s net.zrd";

    // The airframe order a match's peers read a seat's airframe index against. The empty arena
    // stands on a data root with no MP map, so its seats fly the plane that root defaults to.
    // Two entries either way, so a suite indexing seat 1 reads the same on both. One airframe
    // there cannot show a pick crossing the wire; the run on the install still does.
    internal static string[] AirframesFor(SessionSpec spec) =>
        spec.World.EmptyStage ? new[] { spec.Aircraft.PlaneName, spec.Aircraft.PlaneName } : Airframes;

    // Two different airframes, for a suite whose check is a seat's pick crossing the wire. The
    // empty arena seats the root's own plane beside the lobby's starter. A synthetic tree so flies
    // both of its invented airframes there, and the MP map keeps the shipped pair.
    internal static string[] DistinctAirframesFor(SessionSpec spec) =>
        spec.World.EmptyStage ? new[] { spec.Aircraft.PlaneName, Airframes[0] } : Airframes;

    // The field, seat 0 on the host and one seat per guest after it.
    internal static NetSeat[] Roster(int seats, SessionSpec match)
    {
        var airframes = AirframesFor(match);
        var roster = new NetSeat[seats];
        for (int i = 0; i < seats; i++)
        {
            roster[i] = new NetSeat
            {
                PeerId = i,
                SeatIndex = i,
                FlownHere = i == 0,
                Callsign = i == 0 ? "host" : $"guest{i}",
                PlaneNode = airframes[i % airframes.Length],
            };
        }

        NetSeats.Validate(roster);
        return roster;
    }

    // Every pane on every machine reads the ending the host named: "Game Over:" directly over its
    // winner's line, the same winner everywhere. A null winner is a draw. A pane's own crash notice
    // may land above the pair, as it would over any line.
    internal static void EndLines(TestContext ctx, GameSession[] peers, string? winner)
    {
        string top = MatchWording.Read(ctx).Row(HudMessages.GameOverKey);
        string under = HudMessages.WinnerLine(winner);
        string pair = $"{top} / {under}";
        var shown = peers.Select(p => p.SeatRigs.Where((_, seat) => seat < p.NetSeats.Count && p.NetSeats[seat].HasPane)
            .Select(r => r.Controller is { } pilot ? PaneLines(pilot) : "no pilot")
            .ToArray()).ToArray();
        ctx.Check(shown.All(panes => panes.Length > 0 && panes.All(lines => lines.Contains(pair, StringComparison.Ordinal))),
            $"and every pane on every machine reads \"{top}\" over \"{under}\" ({string.Join(" | ", shown.Select(panes => string.Join(", ", panes)))})");
        if (!ctx.SyntheticData)
        {
            ctx.Check(top == "Game Over:", $"in the message table's row 135 ({top})");
        }
    }

    // The end's hold on every machine, entered at most `since` steps after the host's end. Every
    // board waits under the end lines with its world flying on, and the host's R inside the hold
    // rematches nothing. Every board then rises once the hold is up, a guest's within
    // BoardLagSteps of the host's, since its hold counts from the host's end message.
    internal static void HoldsTheBoard(TestContext ctx, GameSession[] peers, int since)
    {
        ctx.Check(peers.All(p => p.Boards?.DogfightBoard is { Visible: false } && p.Pause is { Ended: false }),
            $"every machine's results board waits under the end lines, its world flying on ({Raised(peers)})");
        peers[0].SeatRigs[0].Controller!.Modes.RestartMatch!();
        Lockstep(1, peers);
        ctx.Check(peers.All(p => p.Dogfight!.Match.Completed && p.Dogfight!.End != NetMatchEnd.Running),
            $"and the host's R inside the hold rematches nothing ({string.Join(", ", peers.Select(p => p.Dogfight!.End))})");

        int hold = (int)Math.Ceiling(CSVM.Session.World.VersusDirector.EndHoldS / GameClock.FixedDt);
        var rose = Enumerable.Repeat(-1, peers.Length).ToArray();
        for (int step = 2; step <= hold + SettleSteps && rose.Contains(-1); step++)
        {
            Lockstep(1, peers);
            for (int i = 0; i < peers.Length; i++)
            {
                if (rose[i] < 0 && peers[i].Pause is { Ended: true })
                {
                    rose[i] = step;
                }
            }
        }

        ctx.Check(rose.Min() >= hold - since - 1 && rose.Max() <= hold + BoardLagSteps && rose.Max() - rose.Min() <= BoardLagSteps
                  && peers.All(p => p.Boards?.DogfightBoard is { Visible: true }),
            $"and every board rises once the end has held {CSVM.Session.World.VersusDirector.EndHoldS:0.#} s, all within {BoardLagSteps} step(s) of one another (risen {string.Join(",", rose)} step(s) in, a hold of {hold} from an end at most {since} back; {Raised(peers)})");
    }

    private static string Raised(GameSession[] peers) =>
        string.Join(", ", peers.Select(p => $"board up {p.Boards?.DogfightBoard?.Visible}, halted {p.Pause?.Ended}"));

    // One death on clean stacks: each machine's own pane then reads exactly the lines the run's
    // table words, top line newest. A relayed copy posted twice, or one machine silent, fails it.
    // A real extraction's panes are also read against the shipped wording, `shipped`.
    private static void KillLines(TestContext ctx, GameSession[] peers, string what,
        (string Top, string? Under) worded, (string Top, string? Under) shipped, Action kill, Action<int>? fly = null)
    {
        fly ??= steps => Lockstep(steps, peers);
        fly(GrantSteps);
        var stacks = peers.Select((p, i) => p.SeatRigs[i].Controller?.MessageStack).ToArray();
        foreach (var stack in stacks)
        {
            stack?.Clear();
        }

        kill();
        fly(SettleSteps);
        string[] Lines((string Top, string? Under) pair) =>
            pair.Under == null ? new[] { pair.Top } : new[] { pair.Top, pair.Under };
        var want = Lines(worded);
        // The victim's own crash notice is the ground impact's line, not the kill's, and is left out.
        string crash = ctx.Data.Messages.Get(HudMessages.CrashKey);
        string[] Read(HudMessages? stack) => stack == null
            ? new[] { "no stack" }
            : Enumerable.Range(0, HudMessages.Slots).Select(stack.LineAt)
                .OfType<string>().Where(l => l.Length > 0 && l != crash).ToArray();
        var reads = stacks.Select(Read).ToArray();
        string reading = string.Join(" | ", reads.Select(r => string.Join(" / ", r)));
        ctx.Check(reads.All(r => r.SequenceEqual(want)),
            $"{what}: both machines post the message table's {string.Join(" / ", want)} once ({reading})");
        if (!ctx.SyntheticData)
        {
            var old = Lines(shipped);
            ctx.Check(reads.All(r => r.SequenceEqual(old)),
                $"{what}: both machines post {string.Join(" / ", old)} once ({reading})");
        }
    }

    // A lobby Dogfight launched through both doors, its host's callsign past the roster's width
    // and its game named apart from it. The host's seat takes the callsign, cut where the wire cuts
    // it, and the guest's seat the callsign its pick carried. Both machines then read those names
    // in a kill line.
    private static void NamedHostKills(TestContext ctx, SessionSpec spec, int seed, MatchWording words)
    {
        // Three-byte characters take it past the roster's 40 bytes while it still fits a kill line.
        const string HostName = "Montgomery Fairweather €€€€€€";
        const string GameName = "Friday Fliers";
        const string GuestName = "Laeresh";
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(seed));
        var hostDoor = new UI.Menu.NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[1]);
        hostDoor.Identity.Take(new UI.Menu.NetPlayerInfo { Callsign = HostName, GameName = GameName }, game: true);
        var guestDoor = new UI.Menu.NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[1]);
        guestDoor.Identity.Take(new UI.Menu.NetPlayerInfo { Callsign = GuestName, Voice = 1 }, game: false);
        Ends? host = null;
        Ends? guest = null;
        try
        {
            hostDoor.OpenDogfightHost(1);
            guestDoor.OpenJoin();
            StepDoors(SettleSteps, hostDoor, guestDoor);
            guestDoor.Dogfight?.Show();
            StepDoors(SettleSteps, hostDoor, guestDoor);
            ctx.Check(hostDoor.Advertising?.Host == GameName && hostDoor.Dogfight?.Players.Count == 2
                      && hostDoor.Dogfight.Players[1].Name == GuestName,
                $"[named host] the advert names the game and the host's list the guest's callsign ({hostDoor.Advertising?.Host}, {string.Join(", ", hostDoor.Dogfight?.Players.Select(p => p.Name) ?? Array.Empty<string>())})");
            var hostLaunch = hostDoor.BuildLaunch();
            if (!guestDoor.IsDogfightGuest || hostLaunch == null)
            {
                ctx.Check(false, $"[named host] the guest joins the host's Dogfight ({guestDoor.Stage})");
                return;
            }

            var planes = new[] { Flight.Hangar.StockAirframes.Node(UI.Menu.CoopGuestPick.StarterAirframe) };
            var (roster, _) = SeatFields.VersusLaunchField(hostLaunch.Transport, planes, new LoadoutChoice?[] { null }, StockLoadouts.Load());
            string named = SeatRosterMessage.Carried(HostName).Trim();
            ctx.Check(roster[0].Callsign == named && named.Length > 0 && named != HostName && HostName.StartsWith(named, StringComparison.Ordinal),
                $"[named host] the host's seat takes its callsign, not the game's name, cut to the roster's width ({roster[0].Callsign})");
            ctx.Check(roster.Length == 2 && roster[1].Callsign == GuestName,
                $"[named host] and the guest's seat the callsign its pick carried ({(roster.Length > 1 ? roster[1].Callsign : "-")})");
            host = Ends.Open(ctx, spec, hostLaunch.Transport, isHost: true, HostSeed, roster,
                null);
            for (int i = 0; i < GrantSteps && !guestDoor.DogfightLaunchDue; i++)
            {
                host.Session._PhysicsProcess(GameClock.FixedDt);
                StepDoors(1, hostDoor, guestDoor);
            }

            var guestLaunch = guestDoor.DogfightLaunchDue ? guestDoor.BuildLaunch() : null;
            if (guestLaunch == null)
            {
                ctx.Check(false, $"[named host] the guest's door hears the host's opener");
                return;
            }

            guest = Ends.Open(ctx, spec, guestLaunch.Transport, isHost: false, HostSeed + 1, null,
                null);
            ctx.Check(host.Built && guest.Built, $"[named host] both sessions build ({host.Built}, {guest.Built})");
            if (!host.Built || !guest.Built)
            {
                return;
            }

            var peers = new[] { host.Session, guest.Session };
            var (h, g) = (host, guest);
            Action<int> fly = steps => FlyTogether(steps, h, g, hostDoor, guestDoor);
            fly(SettleSteps);
            ctx.Check(guest.Session.NetSeats.Count == 2 && guest.Session.NetSeats[0].Callsign == named,
                $"[named host] the guest's copy of the roster names the host's seat the same ({string.Join(", ", guest.Session.NetSeats.Select(s => s.Callsign))})");
            foreach (var rig in peers.SelectMany(p => p.SeatRigs))
            {
                if (rig.Controller is { } pilot)
                {
                    pilot.Rule = pilot.Rule with { AutoRespawnAfter = QuickRespawn };
                }
            }

            string guestName = roster[1].Callsign;
            KillLines(ctx, peers, "[named host] the host kills the guest", (guestName, words.DestroyedBy(named)), (guestName, $"Destroyed by {named}"),
                () => guest.Session.SeatRigs[1].Controller!.DebugForceCrash(guest.Session.SeatRigs[0].Controller!.PlayerIndex), fly);
            KillLines(ctx, peers, "[named host] the guest kills the host", (named, words.DestroyedBy(guestName)), (named, $"Destroyed by {guestName}"),
                () => host.Session.SeatRigs[0].Controller!.DebugForceCrash(host.Session.SeatRigs[1].Controller!.PlayerIndex), fly);
        }
        finally
        {
            guest?.Close();
            host?.Close();
            guestDoor.Discard();
            hostDoor.Discard();
        }
    }

    // One lobby Dogfight, launched through both doors, whose host then goes: its link cut, its
    // window closed, or its pause sheet's exit. Each runs in the launcher's order, and the guest's
    // door is stepped as the launcher steps it in flight.
    private static void HostLeaves(TestContext ctx, SessionSpec spec, int seed, HostExit exit)
    {
        string how = exit switch
        {
            HostExit.LinkDropped => "dropped link",
            HostExit.WindowClosed => "window closed",
            HostExit.AfterTheEnd => "ended match",
            _ => "pause-sheet exit",
        };
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(seed));
        var hostDoor = new UI.Menu.NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[1]);
        var guestDoor = new UI.Menu.NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[1]);
        Ends? host = null;
        Ends? guest = null;
        try
        {
            hostDoor.OpenDogfightHost(1);
            guestDoor.OpenJoin();
            StepDoors(SettleSteps, hostDoor, guestDoor);
            ctx.Check(guestDoor.IsDogfightGuest, $"[{how}] the guest joins the host's Dogfight ({guestDoor.Stage})");
            var stood = exit == HostExit.PauseSheet && guestDoor.IsDogfightGuest ? StandTheLobby(ctx, hostDoor, guestDoor) : ("", "");
            var hostLaunch = hostDoor.BuildLaunch();
            if (!guestDoor.IsDogfightGuest || hostLaunch == null)
            {
                return;
            }

            var planes = new[] { Flight.Hangar.StockAirframes.Node(UI.Menu.CoopGuestPick.StarterAirframe) };
            var (roster, _) = SeatFields.VersusLaunchField(hostLaunch.Transport, planes, new LoadoutChoice?[] { null }, StockLoadouts.Load());
            host = Ends.Open(ctx, spec, hostLaunch.Transport, isHost: true, HostSeed, roster,
                null);
            for (int i = 0; i < GrantSteps && !guestDoor.DogfightLaunchDue; i++)
            {
                host.Session._PhysicsProcess(GameClock.FixedDt);
                StepDoors(1, hostDoor, guestDoor);
            }

            var guestLaunch = guestDoor.DogfightLaunchDue ? guestDoor.BuildLaunch() : null;
            if (guestLaunch == null)
            {
                ctx.Check(false, $"[{how}] the guest's door hears the host's opener");
                return;
            }

            guest = Ends.Open(ctx, spec, guestLaunch.Transport, isHost: false, HostSeed + 1, null,
                null);
            ctx.Check(host.Built && guest.Built, $"[{how}] both sessions build ({host.Built}, {guest.Built})");
            if (!host.Built || !guest.Built)
            {
                return;
            }

            FlyTogether(SettleSteps, host, guest, hostDoor, guestDoor);
            ctx.Check(guestDoor.Stage == UI.Menu.NetDoorStage.Joined && !NetFlight.VersusGuestFlightOver(guestDoor),
                $"ABLE-TO-FAIL CONTROL: [{how}] with the host flying the guest's flight goes on ({guestDoor.Stage})");

            var guestWire = (NetLobby)guestLaunch.Transport;
            if (exit == HostExit.AfterTheEnd)
            {
                LeaveTheEnd(ctx, host, guest, hostDoor, guestDoor, hostLaunch.Transport);
                return;
            }

            if (exit is not (HostExit.LinkDropped or HostExit.WindowClosed))
            {
                QuitToTheLobby(ctx, exit, host, guest, hostDoor, guestDoor, hostLaunch.Transport, guestWire, stood);
                return;
            }

            bool closed = exit == HostExit.WindowClosed;
            int steps = closed
                ? CloseTheHost(host, guest, hostDoor, guestDoor, hostLaunch.Transport)
                : DropTheHost(ctx, mesh, host, guest, hostDoor, guestDoor);
            ctx.Check(NetFlight.VersusGuestFlightOver(guestDoor) && guestDoor.Fault == UI.Menu.CoopDoorText.HostLeft,
                $"[{how}] the guest's flight ends {steps} step(s) later with \"{UI.Menu.CoopDoorText.HostLeft}\" ({guestDoor.Stage}, \"{guestDoor.Fault}\")");
            ctx.Check(closed ? guestWire.Closed is { Reason: NetCloseReason.Closed } : guestWire.Closed == null,
                $"[{how}] {(closed ? "on the host's close notice" : "with no close notice, off the link alone")} ({guestWire.Closed?.Reason.ToString() ?? "none"})");
        }
        finally
        {
            guest?.Close();
            host?.Close();
            guestDoor.Discard();
            hostDoor.Discard();
        }
    }

    // The host's link cut under a running match. The host retires the guest's seat, as a guest's
    // own drop does.
    private static int DropTheHost(TestContext ctx, IReadOnlyList<LoopbackTransport> mesh, Ends host, Ends guest,
        UI.Menu.NetPlayFeature hostDoor, UI.Menu.NetPlayFeature guestDoor)
    {
        mesh[0].Disconnect(mesh[1].LocalPeer);
        int steps = 0;
        while (steps < SettleSteps && !NetFlight.VersusGuestFlightOver(guestDoor))
        {
            FlyTogether(1, host, guest, hostDoor, guestDoor);
            steps++;
        }

        ctx.Check(host.Session.SeatRigs[1].Controller is { Inert: true },
            $"and the host takes the guest's seat out of its match");
        return steps;
    }

    // The launcher's order for a host that quits the game from its window. The session is freed,
    // then the wire goes to the door's end of the flight with no lobby to keep.
    private static int CloseTheHost(Ends host, Ends guest, UI.Menu.NetPlayFeature hostDoor,
        UI.Menu.NetPlayFeature guestDoor, INetTransport hostWire)
    {
        host.Close();
        NetFlight.EndNetWire(hostDoor, hostWire, keepLobby: false);
        int steps = 0;
        while (steps < SettleSteps && !NetFlight.VersusGuestFlightOver(guestDoor))
        {
            guest.Session._PhysicsProcess(GameClock.FixedDt);
            StepDoors(1, hostDoor, guestDoor);
            steps++;
        }

        return steps;
    }

    // The lobby's players as each machine lists them: name, airframe, team and custom plane, with
    // the Ready a landing clears left out.
    private static string LobbyRows(UI.Menu.DogfightLobby? lobby) =>
        lobby == null ? "no lobby" : string.Join("; ", lobby.Players.Select(p => $"{p.Name}/{p.Airframe}/{p.Team}/{p.Plane}"));

    // Before the launch, the host captains a team the guest joins, and the guest picks a plane other
    // than the starter. The rows each machine lists then, which the call-off must keep.
    private static (string Host, string Guest) StandTheLobby(TestContext ctx, UI.Menu.NetPlayFeature hostDoor,
        UI.Menu.NetPlayFeature guestDoor)
    {
        var hostLobby = hostDoor.Dogfight!;
        var guestLobby = guestDoor.Dogfight!;
        guestLobby.Show();
        hostLobby.CreateTeam("Red");
        StepDoors(SettleSteps, hostDoor, guestDoor);
        byte team = guestLobby.Teams.Count > 0 ? guestLobby.Teams[0].Number : (byte)0;
        bool joined = guestLobby.JoinTeam(team);
        bool picked = guestLobby.Pick(PickedAirframe, default);
        StepDoors(SettleSteps, hostDoor, guestDoor);
        var rows = hostLobby.Players;
        ctx.Check(joined && picked && rows.Count == 2 && rows.All(p => p.Team == team && team != 0) && rows[1].Airframe == PickedAirframe,
            $"ABLE-TO-FAIL CONTROL: the lobby stands on a team both pilots joined and the guest's own plane ({LobbyRows(hostLobby)})");
        return (LobbyRows(hostLobby), LobbyRows(guestLobby));
    }

    // The launcher's order for a host's pause-sheet exit: the call-off, the session freed, then the
    // wire kept by the door. The guest follows the call the same way. A guest posed as deaf to the
    // call (an older build's unmarked loaded word, or one under no round) is dropped instead.
    private static void QuitToTheLobby(TestContext ctx, HostExit exit, Ends host, Ends guest, UI.Menu.NetPlayFeature hostDoor,
        UI.Menu.NetPlayFeature guestDoor, INetTransport hostWire, INetTransport guestWire, (string Host, string Guest) stood)
    {
        string how = exit switch
        {
            HostExit.PauseSheetOlderGuest => "pause-sheet exit, older guest",
            HostExit.PauseSheetRoundlessGuest => "pause-sheet exit, roundless guest",
            _ => "pause-sheet exit",
        };
        bool deaf = exit != HostExit.PauseSheet;
        if (deaf && guest.Session.Wire is { Link: { } link, StartGate: { } gate })
        {
            var word = exit == HostExit.PauseSheetOlderGuest
                ? new StartGateMessage(NetStartWord.Loaded, gate.Round)
                : StartGateMessage.LoadedWord(0);
            link.Send(link.HostPeer, word, NetChannels.Events);
            FlyTogether(SettleSteps, host, guest, hostDoor, guestDoor);
        }

        bool calledOff = NetFlight.CallGameOff(true, hostDoor.Dogfight, host.Session.Wire);
        ctx.Check(calledOff, $"[{how}] the host's exit calls the game off");
        host.Close();
        NetFlight.EndNetWire(hostDoor, hostWire, keepLobby: calledOff);
        int steps = 0;
        while (steps < SettleSteps && !NetFlight.VersusGuestFlightOver(guestDoor) && (deaf || !guest.Session.Wire.GameCalledOff))
        {
            guest.Session._PhysicsProcess(GameClock.FixedDt);
            StepDoors(1, hostDoor, guestDoor);
            steps++;
        }

        if (deaf)
        {
            ctx.Check(NetFlight.VersusGuestFlightOver(guestDoor) && guestDoor.Fault == UI.Menu.CoopDoorText.HostLeft,
                $"[{how}] the host drops its link, which ends its flight {steps} step(s) later with \"{UI.Menu.CoopDoorText.HostLeft}\" ({guestDoor.Stage}, \"{guestDoor.Fault}\")");
            ctx.Check(hostDoor.Stage == UI.Menu.NetDoorStage.Hosting && !hostDoor.Released,
                $"[{how}] while the host keeps its door for the lobby ({hostDoor.Stage})");
            return;
        }

        bool follows = NetFlight.CallGameOff(true, guestDoor.Dogfight, guest.Session.Wire);
        ctx.Check(follows && !NetFlight.VersusGuestFlightOver(guestDoor),
            $"[{how}] the guest hears the call {steps} step(s) later and lands on the lobby, its link up ({guestDoor.Stage}, \"{guestDoor.Fault}\")");
        guest.Close();
        NetFlight.EndNetWire(guestDoor, guestWire, keepLobby: follows);
        StepDoors(SettleSteps, hostDoor, guestDoor);
        ctx.Check(hostDoor.Stage == UI.Menu.NetDoorStage.Hosting && !hostDoor.Released && guestDoor.IsDogfightGuest && !guestDoor.Released,
            $"[{how}] both doors keep the wire ({hostDoor.Stage}, {guestDoor.Stage})");
        var after = (Host: LobbyRows(hostDoor.Dogfight), Guest: LobbyRows(guestDoor.Dogfight));
        ctx.Check(after == stood,
            $"[{how}] the lobby keeps its players, their team and their planes on both machines (host {after.Host} was {stood.Host}; guest {after.Guest} was {stood.Guest})");
        var again = hostDoor.BuildLaunch();
        ctx.Check(again != null, $"[{how}] and the host can launch the next game from it");
    }

    // The launcher's order for a host leaving inside an ended match's hold. The landing is read off
    // the live session, then the session is freed and the wire goes to the door.
    private static void LeaveTheEnd(TestContext ctx, Ends host, Ends guest, UI.Menu.NetPlayFeature hostDoor,
        UI.Menu.NetPlayFeature guestDoor, INetTransport hostWire)
    {
        var match = host.Session.Dogfight!.Match;
        for (int i = 0; i <= match.KillTarget && !match.Completed; i++)
        {
            match.RegisterKill(shooter: 0, victim: 1);
        }

        FlyTogether(SettleSteps, host, guest, hostDoor, guestDoor);
        ctx.Check(match.Completed && guest.Session.Dogfight!.Match.Completed,
            $"[ended match] the host's kills end the match on both machines ({match.Completed}, {guest.Session.Dogfight!.Match.Completed})");
        var landing = NetFlight.Landing(true, hostDoor.Dogfight, host.Session);
        ctx.Check(landing is { Cancelled: false, Scores.Count: 2 },
            $"[ended match] the host lands on Game Scores with both pilots' lines, not on a call-off (cancelled {landing?.Cancelled}, {landing?.Scores.Count} line(s))");
        host.Close();
        NetFlight.EndNetWire(hostDoor, hostWire, keepLobby: landing != null);
        for (int i = 0; i < SettleSteps; i++)
        {
            guest.Session._PhysicsProcess(GameClock.FixedDt);
            StepDoors(1, hostDoor, guestDoor);
        }

        ctx.Check(!guest.Session.Wire.GameCalledOff && !NetFlight.VersusGuestFlightOver(guestDoor),
            $"[ended match] no call-off reaches the guest, whose link stays up ({guestDoor.Stage}, \"{guestDoor.Fault}\")");
        ctx.Check(hostDoor.Stage == UI.Menu.NetDoorStage.Hosting && !hostDoor.Released,
            $"[ended match] and the host keeps its door for the lobby ({hostDoor.Stage})");
    }

    // A flight's step on both ends, the way the launcher runs one: each session, then each door.
    private static void FlyTogether(int steps, Ends host, Ends guest, UI.Menu.NetPlayFeature hostDoor,
        UI.Menu.NetPlayFeature guestDoor)
    {
        for (int i = 0; i < steps; i++)
        {
            host.Session._PhysicsProcess(GameClock.FixedDt);
            guest.Session._PhysicsProcess(GameClock.FixedDt);
            StepDoors(1, hostDoor, guestDoor);
        }
    }

    private static void StepDoors(int steps, params UI.Menu.NetPlayFeature[] doors)
    {
        for (int i = 0; i < steps; i++)
        {
            foreach (var door in doors)
            {
                door.Step(GameClock.FixedDt);
            }
        }
    }

    // One host and one guest on the same launch, settled; null when either failed to build.
    private static GameSession[]? Pair(TestContext ctx, SessionSpec spec, int seed, List<Ends> ends)
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(seed));
        var host = Ends.Open(ctx, spec, mesh[0], isHost: true, HostSeed, Roster(2, spec));
        ends.Add(host);
        var guest = Ends.Open(ctx, spec, mesh[1], isHost: false, HostSeed + 1, null);
        ends.Add(guest);
        ctx.Check(host.Built && guest.Built, $"both sessions build ({host.Built}, {guest.Built})");
        if (!host.Built || !guest.Built)
        {
            return null;
        }

        var peers = new[] { host.Session, guest.Session };
        Lockstep(SettleSteps, peers);
        return peers;
    }

    // The guest's seat, downed by the host's twice. The first death returns it, which is the
    // control for the second: the same path, refused only because the lives are spent.
    private static void LastLife(TestContext ctx, GameSession[] peers)
    {
        foreach (var rig in peers.SelectMany(p => p.SeatRigs))
        {
            if (rig.Controller is { } pilot)
            {
                pilot.Rule = pilot.Rule with { AutoRespawnAfter = QuickRespawn };
            }
        }

        ctx.Check(peers.All(p => p.Dogfight!.Match.Lives == MatchLives), $"both machines run {MatchLives} lives ({string.Join(", ", peers.Select(p => p.Dogfight!.Match.Lives))})");
        var guest = peers[1];
        guest.SeatRigs[1].Controller!.DebugForceCrash(guest.SeatRigs[0].Controller!.PlayerIndex);
        Lockstep(GrantSteps, peers);
        ctx.Check(peers.All(p => p.SeatRigs[1].Controller is { Crashed: false, Spectating: false }),
            $"ABLE-TO-FAIL CONTROL: after one death of {MatchLives} the seat comes back on both machines ({Downs(peers)})");
        ctx.Check(peers.All(p => !p.Dogfight!.Match.Completed && p.Dogfight!.End == NetMatchEnd.Running)
                  && guest.SeatRigs[1].Controller!.Watching == null,
            $"ABLE-TO-FAIL CONTROL: with a life left the match runs and the seat watches nobody ({string.Join(", ", peers.Select(p => p.Dogfight!.End))})");
        var words = MatchWording.Read(ctx);
        words.Check(ctx, new[] { HudMessages.OneLifeKey, HudMessages.GameOverKey, HudMessages.AllAloneKey },
            new[] { HudMessages.DestroyedByKey });
        string killed = $"guest1 / {words.DestroyedBy("host")}";
        string first = PaneLines(guest.SeatRigs[1].Controller!);
        ctx.Check(first.StartsWith($"{killed} / {words.Row(HudMessages.OneLifeKey)}", StringComparison.Ordinal),
            $"the guest's pane reads the kill lines over its lives line, the handler's order, in the message table's lines ({first})");
        if (!ctx.SyntheticData)
        {
            ctx.Check(first.StartsWith("guest1 / Destroyed by host / You Have ONE Life Left!", StringComparison.Ordinal),
                $"the guest's pane reads the kill lines over its lives line, the handler's order ({first})");
        }

        int grants = peers[0].Dogfight!.SpawnsTaken;
        guest.SeatRigs[1].Controller!.DebugForceCrash(guest.SeatRigs[0].Controller!.PlayerIndex);
        Lockstep(GrantSteps, peers);
        ctx.Check(peers.All(p => p.Dogfight!.Match.OutOfLives(1)),
            $"the second death spends the last life on both machines ({string.Join(", ", peers.Select(p => p.Dogfight!.Match.DeathsOf(1)))} deaths)");
        ctx.Check(peers.All(p => p.SeatRigs[1].Controller is { Crashed: true, Spectating: true }),
            $"and the seat stays down, watching, on both machines ({Downs(peers)})");
        ctx.Check(peers[0].Dogfight!.SpawnsTaken == grants, $"the host granted it no return ({peers[0].Dogfight!.SpawnsTaken - grants} grant(s))");
        ctx.Check(peers.All(p => p.SeatRigs[0].Controller is { Crashed: false, Spectating: false }),
            $"while the host's own seat flies on ({Downs(peers)})");
        ctx.Check(ReferenceEquals(guest.SeatRigs[1].Controller!.Watching, guest.SeatRigs[0].Controller),
            $"and the spent seat watches the host's aircraft, the one still flying ({guest.SeatRigs[1].Controller!.Watching?.PlayerIndex})");
        ctx.Check(peers.All(p => p.Dogfight!.Match.Completed && p.Dogfight!.End == NetMatchEnd.NobodyLeft),
            $"one pilot with lives left ends the match on reason 4 on both machines ({string.Join(", ", peers.Select(p => p.Dogfight!.End))})");
        // Five lines into four slots: the ending and the kill lines push the lives line out.
        string lines = PaneLines(guest.SeatRigs[1].Controller!);
        ctx.Check(lines.StartsWith($"{words.Row(HudMessages.GameOverKey)} / {words.Row(HudMessages.AllAloneKey)} / {killed}", StringComparison.Ordinal),
            $"and the guest's pane reads the ending over the last kill, in the message table's lines ({lines})");
        if (!ctx.SyntheticData)
        {
            ctx.Check(lines.StartsWith("Game Over: / No Enemies Left / guest1 / Destroyed by host", StringComparison.Ordinal),
                $"and the guest's pane reads the ending over the last kill ({lines})");
        }
    }

    private static string PaneLines(FlightController pilot) =>
        pilot.MessageStack is { } stack
            ? string.Join(" / ", Enumerable.Range(0, HudMessages.Slots).Select(stack.LineAt))
            : "no stack";

    // Auto Respawn off: the crash camera's three seconds pass and the seat stays down. Its pilot's
    // Fire Guns press is what brings it back, through the host like any other return.
    private static void WaitsForThePilot(TestContext ctx, GameSession[] peers)
    {
        var guest = peers[1];
        var pilot = guest.SeatRigs[1].Controller!;
        ctx.Check(pilot.Rule.WaitsOnFire && pilot.Rule.AutoRespawnAfter != null,
            $"the launch arms the crash camera and then the wait for Fire Guns ({pilot.Rule.AutoRespawnAfter}, {pilot.Rule.WaitsOnFire})");
        pilot.DebugForceCrash(guest.SeatRigs[0].Controller!.PlayerIndex);
        Lockstep(WaitSteps, peers);
        ctx.Check(peers.All(p => p.SeatRigs[1].Controller is { Crashed: true }),
            $"the seat is still down {WaitSteps * GameClock.FixedDt:0.0} s later on both machines ({Downs(peers)})");

        // The suites' held trigger stands in for the pilot's own press.
        pilot.Weapons.AutoFire = true;
        Lockstep(2, peers);
        pilot.Weapons.AutoFire = false;
        Lockstep(GrantSteps, peers);
        ctx.Check(peers.All(p => p.SeatRigs[1].Controller is { Crashed: false }),
            $"ABLE-TO-FAIL CONTROL: the pilot's Fire Guns press brings it back on both machines ({Downs(peers)})");
    }

    private static string Downs(GameSession[] peers) =>
        string.Join(" | ", peers.Select(p => string.Join(",", p.SeatRigs.Select(r =>
            r.Controller is { } c ? $"{(c.Crashed ? "down" : "up")}{(c.Spectating ? "/out" : "")}" : "-"))));

    // Both limits are the host's lobby rows on every machine, and only the host holds a match it
    // may write. A guest was launched on other rows, so what it shows came off the wire.
    private static void Limits(TestContext ctx, GameSession[] peers)
    {
        string reading = string.Join(" | ",
            peers.Select(p => $"{p.Dogfight!.Match.KillTarget} kills / {p.Dogfight!.Match.TimeLimit:0} s"));
        ctx.Check(peers.All(p => p.Dogfight!.Match.KillTarget == HostKillTarget(ctx)
                                 && Mathf.IsEqualApprox(p.Dogfight!.Match.TimeLimit, HostTimeMinutes * 60f)),
            $"every machine runs the host's two limits, not the {GuestKillTarget} kills / {GuestTimeMinutes * 60} s the guests were launched on ({reading})");
        ctx.Check(!peers[0].Dogfight!.Match.Replicated && peers[1].Dogfight!.Match.Replicated && peers[2].Dogfight!.Match.Replicated,
            $"and the match is the host's to write on the host alone (replicated: {string.Join(", ", peers.Select(p => p.Dogfight!.Match.Replicated))})");
    }

    // ⚠ A guest may never advance the match clock itself. Stepped without the host it therefore
    // stands still, and the host's clock is what moves it when the two run together again.
    private static void ClockOwnership(TestContext ctx, GameSession[] peers)
    {
        var guests = new[] { peers[1], peers[2] };
        float[] before = guests.Select(g => g.Dogfight!.Match.Elapsed).ToArray();
        Lockstep(TickSteps, guests);
        float[] alone = guests.Select(g => g.Dogfight!.Match.Elapsed).ToArray();
        ctx.Check(alone.SequenceEqual(before),
            $"a guest stepped without the host moves no match clock at all ({string.Join(", ", alone.Select(e => $"{e:0.000} s"))})");

        // ABLE-TO-FAIL CONTROL. The same steps through the same phase on the host, whose clock
        // does move. The stillness above is therefore the replication rule and not a dead path.
        float hostWas = peers[0].Dogfight!.Match.Elapsed;
        Lockstep(TickSteps, peers[0]);
        float hostMoved = peers[0].Dogfight!.Match.Elapsed - hostWas;
        ctx.Check(hostMoved > 0.5f,
            $"ABLE-TO-FAIL CONTROL: the host's own clock moves {hostMoved:0.000} s over those same {TickSteps} steps");

        Lockstep(TickSteps, peers);
        float host = peers[0].Dogfight!.Match.Elapsed;
        float[] now = guests.Select(g => g.Dogfight!.Match.Elapsed).ToArray();
        string reading = $"host {host:0.00} s, guests {string.Join(", ", now.Select(e => $"{e:0.00} s"))}";
        // Behind by at most one tick, which is the whole of the clock's replication error.
        ctx.Check(now.All(e => e > alone[0] && host - e >= 0f
                               && host - e <= MatchStateCadence.TickStepInterval * GameClock.FixedDt + 0.02f),
            $"and the host's clock reaches both guests, no more than one tick behind it ({reading})");
    }

    // Whether the clock the tick carries is read. ⚠ Under this rig only the host's session clock
    // can move. GameClock.Time advances in the frame callback and a suite drives the fixed step
    // alone (docs/verification.md INSTR-93). One host frame is the whole of the difference.
    private static void Slew(TestContext ctx, GameSession[] peers)
    {
        var guests = new[] { peers[1], peers[2] };
        // ABLE-TO-FAIL CONTROL. Every tick so far carried a host clock of zero against a guest
        // clock of zero, and left the offset alone. The reading below is the clock, not the
        // arrival of a message.
        ctx.Check(guests.All(g => g.Wire.Clock!.Snaps == 0 && Math.Abs(g.Wire.Clock!.Target) < 1e-6),
            $"ABLE-TO-FAIL CONTROL: ticks with both clocks at zero leave the offset at zero ({string.Join(", ", guests.Select(g => $"{g.Wire.Clock!.Target:0.000} s over {g.Wire.Clock!.Snaps} snap(s)"))})");

        // One frame of the host alone, which is the only thing in this rig that moves a session
        // clock. Long enough that the reading is past the slew's snap threshold.
        peers[0]._Process(SlewLeadSeconds);
        Lockstep(TickSteps, peers);
        string reading = string.Join(", ",
            guests.Select(g => $"offset {g.Wire.Clock!.Offset:0.000} s, target {g.Wire.Clock!.Target:0.000} s over {g.Wire.Clock!.Snaps} snap(s)"));
        ctx.Check(guests.All(g => g.Wire.Clock!.Snaps == 1
                                  && g.Wire.Clock!.Target > NetClockSlew.SnapSeconds
                                  && Math.Abs(g.Wire.Clock!.Target - SlewLeadSeconds) < 0.05),
            $"the host's session clock reaches both guests' slew through the same tick ({reading})");
        ctx.Note($"slew over a harness match: {reading}");
    }

    // ⚠ A guest that reaches the end locally must not hold early. Counting the target into its
    // own match is the way it would, so the match refuses to complete on anything but the host.
    private static void NoEarlyHold(TestContext ctx, GameSession[] peers)
    {
        var guest = peers[1];
        for (int i = 0; i < HostKillTarget(ctx) + 3; i++)
        {
            guest.Dogfight!.Match.RegisterKill(shooter: 1, victim: 0);
        }

        Lockstep(SettleSteps, peers);
        ctx.Check(!guest.Dogfight!.Match.Completed && guest.Pause is { Ended: false }
                  && !peers[0].Dogfight!.Match.Completed,
            $"a guest that counts {HostKillTarget(ctx) + 3} kills of its own ends nothing and raises no board (completed {guest.Dogfight!.Match.Completed}, held {guest.Pause!.Ended}, host completed {peers[0].Dogfight!.Match.Completed})");

        // ABLE-TO-FAIL CONTROL. The same calls into a match nobody replicates do end it. The
        // refusal above is therefore the rule, not a scorekeeping that counts nothing.
        var alone = new VersusMatch(3, HostKillTarget(ctx), HostTimeMinutes * 60f);
        for (int i = 0; i < HostKillTarget(ctx) + 3; i++)
        {
            alone.RegisterKill(shooter: 1, victim: 0);
        }

        ctx.Check(alone.Completed,
            $"ABLE-TO-FAIL CONTROL: the same kills into a match of its own do end it ({alone.ScoreOf(1)} points against a target of {HostKillTarget(ctx)})");
    }

    // The kill limit, reached by two real deaths reported from two different machines. The host
    // is the only scorer, so the end it broadcasts is the only one any machine acts on.
    private static void EndsOnTheKillLimit(TestContext ctx, GameSession[] peers)
    {
        // The crash camera cut short. The seat that is downed twice is then back in the fight in
        // half a second rather than the match's own three.
        foreach (var rig in peers.SelectMany(p => p.SeatRigs))
        {
            if (rig.Controller is { } pilot)
            {
                pilot.Rule = pilot.Rule with { AutoRespawnAfter = QuickRespawn };
            }
        }

        // Seat 1 downs the host's seat twice, a kill's score each time. The victim is reported by the
        // machine that flies it, which is the only one that may. The host alone turns those
        // reports into a score.
        peers[0].SeatRigs[0].Controller!.DebugForceCrash(peers[0].SeatRigs[1].Controller!.PlayerIndex);
        Lockstep(GrantSteps, peers);
        peers[0].SeatRigs[0].Controller!.DebugForceCrash(peers[0].SeatRigs[1].Controller!.PlayerIndex);
        Lockstep(SettleSteps, peers);

        ctx.Check(peers[0].Dogfight!.Match.ScoreOf(1) >= HostKillTarget(ctx),
            $"seat 1 reaches the host's kill target of {HostKillTarget(ctx)} ({Scoreboard(peers[0])})");
        Held(ctx, peers, "the kill limit", NetMatchEnd.ScoreTarget);
        EndLines(ctx, peers, peers[0].NetSeats[1].Callsign);
        HoldsTheBoard(ctx, peers, SettleSteps);
    }

    // The host's rematch, and the guest's own key before it. Only the host may call one: a guest
    // that restarted here would fly a round nobody else is in.
    private static void Rematch(TestContext ctx, GameSession[] peers)
    {
        // The boards the ending raised. Neither guest's offers a Restart row that would do nothing;
        // each says whose call the rematch is. The host's keeps the row, the able-to-fail control.
        var host = peers[0].Boards?.DogfightBoard?.StandardMenu;
        ctx.Check(host != null && host.Items.Any(i => i.Item == BoardMenuItem.Restart)
                  && peers[0].Boards!.DogfightBoard!.WithheldLine == null,
            $"ABLE-TO-FAIL CONTROL: the host's board offers Restart ({MenuRows(peers[0])})");
        ctx.Check(peers.Skip(1).All(p => p.Boards?.DogfightBoard?.StandardMenu is { } menu
                                        && menu.Items.All(i => i.Item != BoardMenuItem.Restart)
                                        && p.Boards!.DogfightBoard!.WithheldLine == VersusBoard.HostCallsTheRematch),
            $"each guest's board leaves Restart off and reads \"{VersusBoard.HostCallsTheRematch}\" ({string.Join(" | ", peers.Skip(1).Select(MenuRows))})");

        peers[1].SeatRigs[1].Controller!.Modes.RestartMatch!();
        Lockstep(SettleSteps, peers);
        ctx.Check(peers.All(p => p.Dogfight!.Match.Completed),
            $"a guest's own rematch key restarts nothing, on its own machine or any other ({string.Join(", ", peers.Select(p => p.Dogfight!.Match.Completed))})");

        peers[0].SeatRigs[0].Controller!.Modes.RestartMatch!();
        Lockstep(SettleSteps, peers);
        // Each board retires on its own frame, which a suite's fixed steps never run.
        foreach (var peer in peers)
        {
            peer.Boards?.DogfightBoard?._Process(GameClock.FixedDt);
        }

        string scores = string.Join(" | ",
            peers.Select(p => string.Join(",", Enumerable.Range(0, 3).Select(s => p.Dogfight!.Match.ScoreOf(s)))));
        ctx.Check(peers.All(p => !p.Dogfight!.Match.Completed && p.Dogfight!.End == NetMatchEnd.Running),
            $"the host's rematch runs the round again on every machine ({string.Join(", ", peers.Select(p => p.Dogfight!.End))})");
        ctx.Check(peers.All(p => Enumerable.Range(0, 3).All(s => p.Dogfight!.Match.ScoreOf(s) == 0)),
            $"and every score is zero on every machine, the host's rewrite rather than each machine's own ({scores})");
    }

    // The other way a match stops. The host's clock is wound to just short of the limit, then
    // stepped over it through the phase a flown match runs. The end is therefore the real one. The
    // rematch zeroed every score, so it ends level. The first guest's own copy of the scores is
    // skewed first, so a guest ranking that copy would name seat 2 over the host's draw.
    private static void EndsOnTheTimeLimit(TestContext ctx, GameSession[] peers)
    {
        float limit = HostTimeMinutes * 60f;
        peers[0].Dogfight!.Match.Advance(limit - peers[0].Dogfight!.Match.Elapsed - 0.5f);
        ctx.Check(!peers[0].Dogfight!.Match.Completed,
            $"the host's clock stands half a second short of its limit ({peers[0].Dogfight!.Match.TimeRemaining:0.00} s left)");
        ctx.Check(peers[0].Dogfight!.Match.Leader() == 0,
            $"and the host's standings are level, so its end names a draw ({Scoreboard(peers[0])})");

        var skewed = peers[1].Dogfight!.Match;
        skewed.RegisterKill(shooter: 2, victim: 0);
        Lockstep(TickSteps, peers);
        Held(ctx, peers, "the time limit", NetMatchEnd.TimeLimit, skewed: 1);
        ctx.Check(peers.All(p => p.Dogfight!.Match.TimeRemaining <= 0f),
            $"and no machine has time left on it ({string.Join(", ", peers.Select(p => $"{p.Dogfight!.Match.TimeRemaining:0.00} s"))})");
        ctx.Check(skewed.Winner() == 3,
            $"ABLE-TO-FAIL CONTROL: the first guest's own copy of the scores ranks seat 2 alone first ({Scoreboard(peers[1])})");
        EndLines(ctx, peers, null);
        HoldsTheBoard(ctx, peers, TickSteps);

        // The board a guest ranking its own copy would title, which is what it read before it took
        // the host's winner.
        string ownRanking = VersusBoard.Title(skewed, peers[1].NetSeats);
        var headlines = peers.Select(p => (p.Boards?.DogfightBoard as VersusBoard)?.Headline ?? "no board").ToArray();
        ctx.Check(ownRanking != "DRAW" && headlines.All(h => h == "DRAW"),
            $"and every machine's board headline reads the host's draw, the skewed guest's too, whose own ranking would title it '{ownRanking}' ({string.Join(" | ", headlines)})");
    }

    // One ending, read on all three machines. The match over, the host's own reason, and one
    // ranked scoreboard derived from the scores each was sent. A guest whose copy a step skewed on
    // purpose is left out of the last.
    private static void Held(TestContext ctx, GameSession[] peers, string what, NetMatchEnd reason, int skewed = -1)
    {
        ctx.Check(peers.All(p => p.Dogfight!.Match.Completed),
            $"{what}: the match is over on all three machines ({string.Join(", ", peers.Select(p => p.Dogfight!.Match.Completed))})");
        ctx.Check(peers.All(p => p.Dogfight!.End == reason),
            $"and each names the host's own reason, {reason} ({string.Join(", ", peers.Select(p => p.Dogfight!.End))})");

        var boards = peers.Select(Scoreboard).ToArray();
        ctx.Check(boards.Where((_, i) => i != skewed).All(b => b == boards[0]),
            $"and the scoreboard is identical on every machine left unskewed, derived from the scores and never sent ({string.Join(" | ", boards)})");
    }

    // A dogfight board's menu rows and any line standing in for Restart, as one line.
    private static string MenuRows(GameSession session) =>
        session.Boards?.DogfightBoard?.StandardMenu is { } menu
            ? $"{string.Join("/", menu.Items.Select(i => i.Item))} '{session.Boards!.DogfightBoard!.WithheldLine}'"
            : "no menu";

    // The ranked board as one line, which is what a results screen draws from.
    private static string Scoreboard(GameSession session) =>
        string.Join(" ", session.Dogfight!.Match.Standings()
            .Select(s => $"#{s.Rank}P{s.PlayerIndex + 1}:{s.Score}/{s.Kills}K/{s.Deaths}D"));

    // The opening placement, read before any session has stepped. Nothing has crossed the wire
    // but the join, so an agreement here is the shared seed's walk and can be nothing else.
    private static int[] Opening(TestContext ctx, IReadOnlyList<SpawnPoint> table, GameSession[] peers)
    {
        var entries = peers
            .Select(p => p.SeatRigs.Select(r => EntryAt(table, r.Controller)).ToArray()).ToArray();
        string reading = string.Join(" | ", entries.Select(e => string.Join(",", e)));
        ctx.Check(entries[0].All(i => i >= 0) && entries.All(e => e.SequenceEqual(entries[0])),
            $"every seat opens on the same table entry on all three peers ({reading})");
        ctx.Check(new HashSet<int>(entries[0]).Count == entries[0].Length,
            $"and no two seats share one ({string.Join(",", entries[0])})");
        string grants = string.Join(",", peers.Select(p => p.Dogfight!.SpawnsTaken));
        ctx.Check(peers.All(p => p.Dogfight!.SpawnsTaken == 0),
            $"with no spawn grant applied anywhere, so the opening is the seed's walk and not an event ({grants} grant(s))");
        ctx.Check(table.Count >= NetSeats.MaxPlayers,
            $"and the block holds a point for every seat the match admits, so no two of a full field open together ({table.Count} entries against {NetSeats.MaxPlayers} seats)");
        return entries[0];
    }

    // A sequence of deaths, each on a different machine. Every one of them must come back through
    // the host, because a guest that rotated for itself would diverge on the first of them.
    private static void Returns(TestContext ctx, IReadOnlyList<SpawnPoint> table, GameSession[] peers,
        int[] placed)
    {
        foreach (var session in peers)
        {
            foreach (var rig in session.SeatRigs)
            {
                if (rig.Controller is { } pilot)
                {
                    pilot.Rule = pilot.Rule with { AutoRespawnAfter = QuickRespawn };
                }
            }
        }

        Downed(ctx, table, peers, placed, owner: 1, seat: 1, killer: 0);
        Downed(ctx, table, peers, placed, owner: 0, seat: 0, killer: 1);
        Downed(ctx, table, peers, placed, owner: 1, seat: 1, killer: 2);
    }

    // One death and the return that answers it. The owner's machine is the only one told to
    // crash: everything after that is the death report, the ask and the grant doing their work.
    // ⚠ The agreement is read off the granted entry, not off three positions. A seat flown
    // elsewhere stands where its owner's latest pose puts it. A pose sent before the death and
    // delivered after the grant is a replication lag, not a second placement rule.
    private static void Downed(TestContext ctx, IReadOnlyList<SpawnPoint> table, GameSession[] peers,
        int[] placed, int owner, int seat, int killer)
    {
        int was = placed[seat];
        var before = peers.Select(p => (int?)p.Dogfight!.SpawnsTaken).ToArray();
        peers[owner].SeatRigs[seat].Controller!
            .DebugForceCrash(peers[owner].SeatRigs[killer].Controller!.PlayerIndex);

        int steps = StepUntilGranted(peers, before);
        var now = peers.Select(p => p.Dogfight!.SpawnEntries[seat]).ToArray();
        var grants = peers.Select((p, i) => p.Dogfight!.SpawnsTaken - before[i]!.Value).ToArray();
        int flown = EntryAt(table, peers[owner].SeatRigs[seat].Controller);
        string reading = $"seat {seat} downed by seat {killer} at entry {was}, back on {string.Join("/", now)} after {steps} step(s)";
        ctx.Check(now[0] >= 0 && now[0] < table.Count && now.All(e => e == now[0]),
            $"a downed seat is placed on one real table entry, the same one on all three peers ({reading})");
        ctx.Check(now[0] != was, $"and never the entry it was downed at ({reading})");
        ctx.Check(flown == now[0],
            $"and the aeroplane itself stands on that entry on the machine that flies it (entry {flown} against {now[0]})");
        ctx.Check(grants.All(g => g == 1),
            $"placed by exactly one host grant on every peer, the owner's own machine included ({string.Join(",", grants)} grant(s))");
        placed[seat] = now[0];
    }

    // ABLE-TO-FAIL CONTROL. The host hands out an entry its own rotation would refuse, the one a
    // living seat is standing on. Both guests place the aeroplane there anyway, which a guest
    // running a rotation of its own could not do. The agreements above are therefore the host's
    // word being followed, not three machines picking alike.
    private static void ObeyedVerbatim(TestContext ctx, IReadOnlyList<SpawnPoint> table,
        GameSession[] peers, int[] placed)
    {
        int seat = 2;
        int odd = placed[0];
        var before = new int?[] { null, peers[1].Dogfight!.SpawnsTaken, peers[2].Dogfight!.SpawnsTaken };
        peers[0].Wire.Link!.Broadcast(
            new SpawnMessage((byte)seat, NetSpawnKind.Respawn, (ushort)odd), NetChannels.Events);
        StepUntilGranted(peers, before);

        int owner = peers[2].Dogfight!.SpawnEntries[seat];
        int watcher = peers[1].Dogfight!.SpawnEntries[seat];
        int flown = EntryAt(table, peers[2].SeatRigs[seat].Controller);
        ctx.Check(owner == odd && watcher == odd && flown == odd,
            $"ABLE-TO-FAIL CONTROL: a grant naming entry {odd}, which the rotation refuses, is obeyed by the owner and by the other guest ({owner} and {watcher}, aeroplane on {flown})");
        placed[seat] = odd;
    }

    // Steps every peer together until each one being watched has applied one more grant, and
    // answers with how many steps that took. A null is a peer the grant never reaches, which is
    // the host's own broadcast coming back to nobody.
    private static int StepUntilGranted(GameSession[] peers, int?[] before)
    {
        for (int step = 1; step <= GrantSteps; step++)
        {
            Lockstep(1, peers);
            bool all = true;
            for (int i = 0; i < peers.Length; i++)
            {
                all &= before[i] is not { } was || peers[i].Dogfight!.SpawnsTaken > was;
            }

            if (all)
            {
                return step;
            }
        }

        return GrantSteps;
    }

    // Which table entry a placed aircraft is standing on, or -1. A start is raised off the ground
    // under it, so the match is on the horizontal position alone.
    private static int EntryAt(IReadOnlyList<SpawnPoint> table, Node3D? placed)
    {
        if (placed == null)
        {
            return -1;
        }

        var pos = placed.GlobalPosition;
        for (int i = 0; i < table.Count; i++)
        {
            var d = table[i].Position - pos;
            if (Mathf.Abs(d.X) < EntryTolerance && Mathf.Abs(d.Z) < EntryTolerance)
            {
                return i;
            }
        }

        return -1;
    }

    // What one owner's guns put in the world, counted on the far peer. The pool's own scored-shooter
    // filter is the census, told on both ends to count seat 0 alone. The host's number is the
    // rounds it fired and the guest's is the rounds its events built.
    private static void FireEvents(TestContext ctx, GameSession host, GameSession guest)
    {
        var shooter = host.SeatRigs[0].Controller!;
        var here = shooter.Weapons.Projectiles!;
        var there = guest.SeatRigs[0].Controller!.Weapons.Projectiles!;
        here.ScoredShooters.Add(shooter.PlayerIndex);
        there.ScoredShooters.Add(guest.SeatRigs[0].Controller!.PlayerIndex);
        int mineBefore = here.CannonRoundsFired;
        int theirsBefore = there.CannonRoundsFired;

        shooter.Weapons.AutoFire = true;
        Lockstep(BurstSteps, host, guest);
        shooter.Weapons.AutoFire = false;
        Lockstep(SettleSteps, host, guest);

        int mine = here.CannonRoundsFired - mineBefore;
        int theirs = there.CannonRoundsFired - theirsBefore;
        ctx.Check(mine > 0 && theirs == mine,
            $"every round the host's guns fired was built again on the guest from its fire events ({mine} fired, {theirs} rebuilt)");

        // ABLE-TO-FAIL CONTROL. The guest's own aeroplane held no trigger, and its copy on the
        // host runs no fire control at all. The same counter for the other seat stays at zero.
        var idle = host.SeatRigs[1].Controller!;
        here.ScoredShooters.Add(idle.PlayerIndex);
        int quiet = here.CannonRoundsFired;
        Lockstep(SettleSteps, host, guest);
        ctx.Check(here.CannonRoundsFired == quiet,
            $"ABLE-TO-FAIL CONTROL: the seat flown elsewhere fires nothing of its own on this machine ({here.CannonRoundsFired - quiet} round(s))");
    }

    // A smoke launch spawns no round, so only its fire event can lay the screen on another machine.
    // Every pylon of the host's seat carries the smoker for one launch, then its own weapon again.
    private static void SmokeEvents(TestContext ctx, GameSession host, GameSession guest, WeaponDefs weapons)
    {
        var layer = host.SeatRigs[0].Controller!;
        var copy = guest.SeatRigs[0].Controller!;
        if (OrdnanceSuites.PickWeapon(ctx, weapons, "wep_13", w => w.SmokeScreenTime != null) is not { } smoker
            || layer.Weapons.Loadout is not { Hardpoints.Count: > 0 } fit || layer.Weapons.SmokeScreens is not { } here
            || copy.Weapons.SmokeScreens is not { } there)
        {
            ctx.Check(false, $"the smoker resolves and the host's seat carries a pylon and the session's screens");
            return;
        }

        var saved = fit.Hardpoints.Select(h => (h.Weapon, h.Capacity, h.Ammo)).ToArray();
        int copyAmmo = copy.Weapons.Loadout!.Hardpoints.Sum(h => h.Ammo);
        try
        {
            ctx.Check(!there.IsLaying(copy),
                $"ABLE-TO-FAIL CONTROL: no screen runs behind the guest's copy before the launch");
            foreach (var hp in fit.Hardpoints)
            {
                hp.Weapon = smoker;
                hp.Capacity = 1;
                hp.Ammo = 1;
            }

            layer.Weapons.AutoFireRockets = true;
            for (int i = 0; i < BurstSteps && !here.IsLaying(layer); i++)
            {
                Lockstep(1, host, guest);
            }

            layer.Weapons.AutoFireRockets = false;
            Lockstep(2, host, guest);
            ctx.Check(here.IsLaying(layer) && there.IsLaying(copy),
                $"the host's smoke launch lays a screen behind its own seat and behind the guest's copy (host {here.IsLaying(layer)}, guest {there.IsLaying(copy)})");
            ctx.Same(copyAmmo, copy.Weapons.Loadout.Hardpoints.Sum(h => h.Ammo),
                $"the copy's pylons spend nothing, the launch's ammo is the owner's alone");
        }
        finally
        {
            layer.Weapons.AutoFireRockets = false;
            for (int i = 0; i < saved.Length; i++)
            {
                (fit.Hardpoints[i].Weapon, fit.Hardpoints[i].Capacity, fit.Hardpoints[i].Ammo) = saved[i];
            }

            here.Clear();
            there.Clear();
        }
    }

    // The host's copy of a guest's rocket decides what the burst costs the world, so it has to burst at the guest's
    // selection too. The structure stands 80 m out and 8 m off the nose line, where a round at nothing flies on.
    private static void SelectedTargetEvents(TestContext ctx, GameSession host, GameSession guest, WeaponDefs weapons)
    {
        var shooter = guest.SeatRigs[1].Controller!;
        var here = shooter.Weapons.Projectiles!;
        var there = host.SeatRigs[1].Controller!.Weapons.Projectiles!;
        if (OrdnanceSuites.PickWeapon(ctx, weapons, "wep_06", w => w.HighExplosive && ProjectilePool.CarriesLockOn(w)) is not { } rocket
            || shooter.Weapons.Loadout is not { Hardpoints.Count: > 0 } fit)
        {
            ctx.Check(false, $"the HE rocket resolves and the guest's seat carries a pylon");
            return;
        }

        var saved = fit.Hardpoints.Select(h => (h.Weapon, h.Capacity, h.Ammo)).ToArray();
        var selection = shooter.Targeting.Selection;
        try
        {
            here.Clear();
            there.Clear();
            foreach (var hp in fit.Hardpoints)
                (hp.Weapon, hp.Capacity, hp.Ammo) = (rocket, 1, 1);
            var site = new ObjectiveSite { Node = "net-fuse-site", Objective = true, Position = shooter.WorldPosition + (shooter.NoseDirection * 80f) + (shooter.Attitude.Y * 8f) };
            shooter.Targeting.Selection = new TargetSelection();
            shooter.Targeting.Selection.Rebuild(new AimCandidateSet(), null, shooter.Team, shooter, shooter.WorldPosition, shooter.Attitude,
                new[] { new AimCandidate { Position = site.Position, Live = true, Source = site } });
            ctx.Check(ReferenceEquals(shooter.HeldTarget, site), $"the guest's pilot has the structure selected");

            var ends = new[] { (Pool: here, Last: Vector3.Zero, Ended: false), (Pool: there, Last: Vector3.Zero, Ended: false) };
            var rounds = new List<(Vector3 Pos, Vector3 Velocity)>();
            shooter.Weapons.AutoFireRockets = true;
            for (int i = 0; i < BurstSteps * 2 && !ends.All(e => e.Ended); i++)
            {
                Lockstep(1, host, guest);
                for (int e = 0; e < ends.Length; e++)
                {
                    rounds.Clear();
                    ends[e].Pool.CollectLiveRounds(rounds);
                    if (rounds.Count > 0)
                        ends[e].Last = rounds[0].Pos;
                    ends[e].Ended |= rounds.Count == 0 && ends[e].Last != Vector3.Zero;
                }

                shooter.Weapons.AutoFireRockets &= ends[0].Last == Vector3.Zero;
            }

            float fuse = rocket.DetonationDistance ?? 0f;
            ctx.Check(ends.All(e => e.Ended && e.Last.DistanceTo(site.Position) <= fuse),
                $"a guest's rocket passing the structure it has selected bursts within {fuse:0} m of it on both machines (guest {ends[0].Last.DistanceTo(site.Position):0.0} m, host {ends[1].Last.DistanceTo(site.Position):0.0} m)");
        }
        finally
        {
            shooter.Weapons.AutoFireRockets = false;
            shooter.Targeting.Selection = selection;
            for (int i = 0; i < saved.Length; i++)
                (fit.Hardpoints[i].Weapon, fit.Hardpoints[i].Capacity, fit.Hardpoints[i].Ammo) = saved[i];
            here.Clear();
            there.Clear();
        }
    }

    // The hit-authority fork. The shooter's machine decides the hit and spends nothing on its own copy
    // of the victim; the victim's machine is where the ledger moves.
    private static void HitRouting(TestContext ctx, GameSession host, GameSession guest, WeaponDef gun)
    {
        var shown = host.SeatRigs[1].Controller!;
        var owned = guest.SeatRigs[1].Controller!;
        float shownBefore = Ledger(shown);
        float ownedBefore = Ledger(owned);

        // The owner's hull report builds the copy's crash rig before its stages, since a stage crossed
        // with no rig plays nothing and is never retried. A seat's rig is built in place, so the
        // pending build is a stand-in, and stepping alone must not consume it.
        bool built = false;
        shown.CrashRig.Arm(() => built = true);
        Lockstep(SettleSteps, host, guest);
        ctx.Check(shown.CrashRig.Pending && !built,
            $"ABLE-TO-FAIL CONTROL: a pending crash rig on the host's copy stays pending while nothing reports its hull ({(built ? "built" : "pending")})");

        shown.Body!.TakeProjectileHit(gun, shown.WorldPosition, 0, host.SeatRigs[0].Controller!.PlayerIndex);
        ctx.Check(Mathf.IsEqualApprox(Ledger(shown), shownBefore),
            $"the shooter spends nothing on its own copy of the aeroplane it hit (pools {Ledger(shown):0.0} of {shownBefore:0.0})");

        Lockstep(SettleSteps, host, guest);
        ctx.Check(Ledger(owned) < ownedBefore,
            $"and the machine that owns that aeroplane applied the claim ({ownedBefore:0.0} to {Ledger(owned):0.0} armour plus health)");
        ctx.Check(built && !shown.CrashRig.Pending,
            $"and its hull report builds the host copy's pending crash rig ({(built ? "built" : "pending")})");

        // The other side of the same fork. A round fired by a seat flown elsewhere is that
        // machine's to decide. This machine's copy of it spends nothing on its own aeroplane
        // either, and waits for the claim.
        var mine = host.SeatRigs[0].Controller!;
        float waiting = Ledger(mine);
        mine.Body!.TakeProjectileHit(gun, mine.WorldPosition, 0, shown.PlayerIndex);
        ctx.Check(Mathf.IsEqualApprox(Ledger(mine), waiting),
            $"a round fired by a seat flown elsewhere spends nothing here, its owner decides it (pools {Ledger(mine):0.0} of {waiting:0.0})");

        // ABLE-TO-FAIL CONTROL. The same call with a round this machine does own spends at once.
        // The two silences above are the routing and not a call that does nothing.
        mine.Body.TakeProjectileHit(gun, mine.WorldPosition, 0, mine.PlayerIndex);
        ctx.Check(Ledger(mine) < waiting,
            $"ABLE-TO-FAIL CONTROL: a round this machine owns spends at once on the same aeroplane ({waiting:0.0} to {Ledger(mine):0.0})");
    }

    // The owner's ledger on the copy, and the copy's damage stages off it. A ram is the intake,
    // which raises no DamageApplied, so the ledger's own flag is what sends it. The tail is
    // stripped and then taken to a tenth of its health, past every zone stage but the last.
    private static void LedgerMirror(TestContext ctx, GameSession host, GameSession guest)
    {
        var shown = host.SeatRigs[1].Controller!;
        var owned = guest.SeatRigs[1].Controller!;
        // Both aeroplanes lifted clear first, or the steps below glide them into the ground and
        // the kills that follow find one already down. The lift's reset reaches the copy too.
        Lift(host.SeatRigs[0].Controller!);
        Lift(owned);
        Lockstep(SettleSteps, host, guest);
        var ownStages = Stages(owned);
        var shownStages = Stages(shown);
        var tail = owned.Damage!.Parts["tail"].Def;
        int taken = host.Wire.DamageTaken;

        owned.TakeCollisionHit(tail.MaxArmor, 0f, owned.WorldPosition, 0);
        owned.TakeCollisionHit(0f, tail.MaxHp * 0.9f, owned.WorldPosition, 0);
        Lockstep(SettleSteps, host, guest);

        bool mirrors = Mirrors(shown.Damage!, owned.Damage!, out string off);
        ctx.Check(host.Wire.DamageTaken > taken && mirrors,
            $"a ram on the guest's own aeroplane reaches the host's copy as its whole ledger, every pool within a 16-bit step ({host.Wire.DamageTaken - taken} report(s), {off}; {Pools(owned.Damage!)})");
        ctx.Check(ownStages.Count > 0 && shownStages.SequenceEqual(ownStages),
            $"and the copy plays the stages the owner played, in order (owner [{string.Join(", ", ownStages)}], copy [{string.Join(", ", shownStages)}])");

        // The copy's damaged-engine loop gates on the r* def's engine zones, the tail, whatever the
        // owner's own def flags (the Firebrand's are its wings).
        if (shown.Stats?.RemoteEngineZones is { } remoteEngine)
        {
            bool sputters = EngineAudioCurves.EngineDamaged(shown.Damage!.EngineHealthFraction);
            ctx.Check(sputters == remoteEngine.Contains("tail"),
                $"the copy's engine reads its r* engine zones [{string.Join(", ", remoteEngine)}] off the mirrored tail (copy {shown.Damage.EngineHealthFraction:0.000}, owner {owned.Damage!.EngineHealthFraction:0.000}, {shown.Stats.DefName})");
        }

        // A ledger counting other zones, as around an airframe swap: the whole pair is taken and
        // every zone stays as it stood.
        float tailBefore = shown.Damage!.Parts["tail"].Hp;
        var link = guest.Wire.Link!;
        link.Send(link.HostPeer, new DamageMessage(1, new DamagePools(3, DamagePools.Word(0.5f), DamagePools.Word(0.4f), 0UL, 0UL)),
            NetChannels.Events);
        Lockstep(SettleSteps, host, guest);
        var mirrored = shown.Damage;
        ctx.Check(Mathf.IsEqualApprox(mirrored.WholeHealth / mirrored.WholeHealthMax, 0.4f, 1e-4f)
                  && Mathf.IsEqualApprox(mirrored.Parts["tail"].Hp, tailBefore),
            $"a ledger counting 3 zones against the copy's {mirrored.Zones.Count} writes the whole pair alone (hull {mirrored.SummaryHealthFraction:0.000}, tail {mirrored.Parts["tail"].Hp:0.0} of {tailBefore:0.0})");
    }

    // A copy out of play mirrors the numbers and shows nothing: its wreck is already playing.
    private static void MirrorAfterDeath(TestContext ctx, GameSession host, GameSession guest)
    {
        var shown = host.SeatRigs[1].Controller!;
        var owned = guest.SeatRigs[1].Controller!;
        var shownStages = Stages(shown);
        int repairs = host.Wire.RepairsTaken;
        owned.Damage!.ScalePools(0.05f, 0.05f);
        Lockstep(SettleSteps, host, guest);
        bool mirrors = Mirrors(shown.Damage!, owned.Damage, out string off);
        ctx.Check(!shown.InPlay && mirrors && shownStages.Count == 0 && host.Wire.RepairsTaken == repairs,
            $"a ledger reaching a copy out of play is mirrored and plays nothing (in play {shown.InPlay}, {off}, stages [{string.Join(", ", shownStages)}])");
    }

    // Put 500 m above where it flies, with a fresh collision window, by its owner's own respawn.
    private static void Lift(FlightController pilot)
    {
        var at = pilot.WorldPosition + (Vector3.Up * 500f);
        pilot.RespawnAt(at, at + (Vector3.Right * 100f));
        pilot.ArmSpawnTimers();
    }

    // Every damage stage the rig's sink plays from here on, the sink itself still played.
    private static List<string> Stages(FlightController rig)
    {
        var stages = new List<string>();
        var visuals = rig.Presentation.Visuals!;
        var sink = visuals.DamageEffectSink;
        visuals.DamageEffectSink = anim =>
        {
            stages.Add(anim);
            sink?.Invoke(anim);
        };
        return stages;
    }

    // Whether every pool of the copy stands within one 16-bit step of the owner's, as fractions,
    // since the two maxima need not match. The worst gap is named either way.
    private static bool Mirrors(PlaneDamage copy, PlaneDamage owner, out string off)
    {
        const float Step = 1.5f / DamagePools.Full;
        float worst = Mathf.Max(
            Mathf.Abs(Share(copy.WholeArmor, copy.WholeArmorMax) - Share(owner.WholeArmor, owner.WholeArmorMax)),
            Mathf.Abs(Share(copy.WholeHealth, copy.WholeHealthMax) - Share(owner.WholeHealth, owner.WholeHealthMax)));
        bool zones = copy.Zones.Count == owner.Zones.Count;
        for (int i = 0; zones && i < copy.Zones.Count; i++)
        {
            worst = Mathf.Max(worst, Mathf.Abs(copy.Zones[i].ArmorFraction - owner.Zones[i].ArmorFraction));
            worst = Mathf.Max(worst, Mathf.Abs(copy.Zones[i].HealthFraction - owner.Zones[i].HealthFraction));
        }

        off = $"worst gap {worst:0.000000}, zones {copy.Zones.Count}/{owner.Zones.Count}";
        return zones && worst <= Step;
    }

    private static float Share(float current, float max) => max > 0f ? current / max : 1f;

    private static string Pools(PlaneDamage damage) =>
        $"hull a{Share(damage.WholeArmor, damage.WholeArmorMax):0.000} h{damage.SummaryHealthFraction:0.000}, "
        + string.Join(", ", damage.Zones.Select(z => $"{z.Def.Name} a{z.ArmorFraction:0.000} h{z.HealthFraction:0.000}"));

    // Both directions of a kill, each reported by the machine that owns the dying pilot and scored
    // by the host alone. The board is read on both peers after each one.
    private static void Kills(TestContext ctx, GameSession host, GameSession guest)
    {
        // Both machines score with the values player.zrd authors, which the shipped file sets apart
        // from the executable's fallbacks.
        var scores = host.Dogfight!.Match.Scores;
        var authored = MatchScores.Load(ctx.Zrdr);
        ctx.Check(scores == authored && guest.Dogfight!.Match.Scores == authored,
            $"both sessions score with player.zrd's values ({scores})");
        ctx.Check(authored != MatchScores.Fallback,
            $"ABLE-TO-FAIL CONTROL: the shipped player.zrd authors values unlike the executable's fallbacks ({MatchScores.Fallback})");
        int kill = scores.Kill;

        // The guest kills the host: the victim is flown here, so the host reports its own death.
        host.SeatRigs[0].Controller!.DebugForceCrash(host.SeatRigs[1].Controller!.PlayerIndex);
        Lockstep(SettleSteps, host, guest);
        Board(ctx, host, guest, "the guest kills the host", (0, 1, 0), (kill, 0, 1));
        ctx.Check(guest.SeatRigs[0].Controller is { InPlay: false },
            $"and the guest's copy of that aeroplane is out of the fight with it");

        // The host kills the guest: the victim is flown on the guest, whose report crosses the
        // wire to the scorer.
        guest.SeatRigs[1].Controller!.DebugForceCrash(guest.SeatRigs[0].Controller!.PlayerIndex);
        Lockstep(SettleSteps, host, guest);
        Board(ctx, host, guest, "the host kills the guest", (kill, 1, 1), (kill, 1, 1));
        ctx.Check(host.SeatRigs[1].Controller is { InPlay: false },
            $"and the host's copy of that aeroplane is out of the fight with it");
    }

    // The two causes gameplay does not raise here: a death with nobody to charge, and a death
    // charged to a turret's owner. Both are put on the wire as the dying client's own report.
    private static void Causes(TestContext ctx, GameSession host, GameSession guest)
    {
        var scores = host.Dogfight!.Match.Scores;
        var link = guest.Wire.Link!;

        // The guest's seat is still down from its last death, so a second report of it is one
        // death too many and moves nothing.
        link.Send(link.HostPeer, new DeathMessage(1, 0, NetDeathCause.Killer, 0u), NetChannels.Events);
        Lockstep(SettleSteps, host, guest);
        Board(ctx, host, guest, "a second report of a seat already down scores nothing", (scores.Kill, 1, 1), (scores.Kill, 1, 1));

        Revive(host, guest);
        link.Send(link.HostPeer, new DeathMessage(1, NetMessage.NoSeat, NetDeathCause.Suicide, 0u),
            NetChannels.Events);
        Lockstep(SettleSteps, host, guest);
        Board(ctx, host, guest, "a death with nobody to charge", (scores.Kill, 1, 1), (scores.Kill + scores.Suicide, 2, 1));

        Revive(host, guest);
        link.Send(link.HostPeer, new DeathMessage(1, 0, NetDeathCause.TurretOwner, 0u),
            NetChannels.Events);
        Lockstep(SettleSteps, host, guest);
        Board(ctx, host, guest, "a death charged to a turret's owner scores it score_turret_kill",
            (scores.Kill + scores.TurretKill, 1, 2), (scores.Kill + scores.Suicide, 3, 1));

        // A guest speaks for its own seat alone, and never for the host's decisions. A forged death
        // and a forged notice, however often they arrive, move nothing on either board.
        int forged = host.Wire.Link!.Forged;
        int unknown = host.Wire.Link!.DroppedUnknown;
        for (int i = 0; i < 3; i++)
        {
            link.Send(link.HostPeer, new DeathMessage(0, 1, NetDeathCause.Killer, 0u), NetChannels.Events);
            link.Send(link.HostPeer, new DeathNoticeMessage(0, 1, NetDeathCause.ZeppelinPart, 1), NetChannels.Events);
        }

        Lockstep(SettleSteps, host, guest);
        Board(ctx, host, guest, "a guest's three reports of the host's death and three death notices score nothing",
            (scores.Kill + scores.TurretKill, 1, 2), (scores.Kill + scores.Suicide, 3, 1));
        ctx.Check(host.Wire.Link!.Forged == forged + 3 && host.Wire.Link!.DroppedUnknown == unknown + 3,
            $"and the host drops the deaths as forged and the notices as a type it never takes ({host.Wire.Link!.Forged - forged} forged, {host.Wire.Link!.DroppedUnknown - unknown} unknown, of 3 each)");
    }

    // The guest's seat back in the air on both machines, so the next raw report is a new life's.
    private static void Revive(GameSession host, GameSession guest)
    {
        Lift(guest.SeatRigs[1].Controller!);
        Lift(host.SeatRigs[1].Controller!);
        Lockstep(SettleSteps, host, guest);
    }

    // One reading of the board on both peers: the expected (score, deaths, kills) per seat. The
    // guest's copy is written from the host's score messages. An agreement here is the host's
    // count reaching it rather than two machines counting alike.
    private static void Board(TestContext ctx, GameSession host, GameSession guest, string what,
        (int Score, int Deaths, int Kills) seat0, (int Score, int Deaths, int Kills) seat1)
    {
        var mine = host.Dogfight!.Match;
        var theirs = guest.Dogfight!.Match;
        string reading = $"host {Line(mine, 0)} / {Line(mine, 1)}, guest {Line(theirs, 0)} / {Line(theirs, 1)}";
        bool right = Matches(mine, 0, seat0) && Matches(mine, 1, seat1);
        ctx.Check(right, $"{what}: the host scores it as the decode says ({reading})");
        ctx.Check(Matches(theirs, 0, seat0) && Matches(theirs, 1, seat1),
            $"and the guest's board is the host's, seat for seat ({reading})");
    }

    // Both damage pools together. A round spends armour before health, so a single strike on a
    // pristine airframe moves the armour alone. A health-only reading would call it silent.
    private static float Ledger(FlightController rig) =>
        rig.Damage!.WholeArmor + rig.Damage.WholeHealth;

    // Two kills' worth of player.zrd's score_kill, so one seat reaches it off two real deaths.
    private static int HostKillTarget(TestContext ctx) => 2 * MatchScores.Load(ctx.Zrdr).Kill;

    private static bool Matches(VersusMatch match, int seat, (int Score, int Deaths, int Kills) want) =>
        match.ScoreOf(seat) == want.Score && match.DeathsOf(seat) == want.Deaths
        && match.KillsOf(seat) == want.Kills;

    private static string Line(VersusMatch match, int seat) =>
        $"P{seat + 1} {match.ScoreOf(seat)}pts {match.KillsOf(seat)}K/{match.DeathsOf(seat)}D";

    // The star topology. Two guests that cannot reach each other at all, flying and firing, with the
    // host's forwarding the only thing between them.
    private static void Relay(TestContext ctx, GameSession host, GameSession first, GameSession second)
    {
        var link = host.Wire.Link!;
        int receivedBefore = link.Received;
        int relayedBefore = link.Relayed;
        int answeredBefore = host.Wire.Ping?.Answered ?? 0;
        var gun = first.SeatRigs[1].Controller!;
        var pool = second.SeatRigs[1].Controller!.Weapons.Projectiles!;
        pool.ScoredShooters.Add(gun.PlayerIndex);
        int roundsBefore = pool.CannonRoundsFired;

        gun.Weapons.AutoFire = true;
        Lockstep(StarFlightSteps, host, first, second);
        gun.Weapons.AutoFire = false;
        Lockstep(SettleSteps, host, first, second);

        // The aeroplane one guest flies, as the other guest has it. The owner's own sim pose is
        // what it is measured against, allowing for the buffer's deliberate read-behind.
        var own = first.SeatRigs[1].Controller!.WorldPosition;
        var shown = second.SeatRigs[1].Controller!.WorldPosition;
        var third = second.SeatRigs[2].Controller!.WorldPosition;
        float toOwner = shown.DistanceTo(own);
        float toThird = shown.DistanceTo(third);
        ctx.Check(toOwner < 50f,
            $"a guest's aeroplane stands where its owner has it on the other guest's world, {toOwner:0.0} m out, with no link between the two");
        // ABLE-TO-FAIL CONTROL. The same distance to the third aeroplane in that same world. A
        // reading that cannot tell two aircraft apart would pass the line above over nothing.
        ctx.Check(toThird > toOwner * 10f,
            $"ABLE-TO-FAIL CONTROL: the third aeroplane in that world is {toThird:0} m away, against {toOwner:0.0} m for the right one");

        int rounds = pool.CannonRoundsFired - roundsBefore;
        ctx.Check(rounds > 0,
            $"and the rounds one guest fired were built on the other under that guest's own seat ({rounds} round(s))");

        // Every arrival is forwarded to exactly one machine, the other guest. An echo would
        // forward it twice, and a relay that rewrote the sender would land it on the wrong seat.
        // A clock question is the host's own to answer and is the one arrival never forwarded.
        int questions = (host.Wire.Ping?.Answered ?? 0) - answeredBefore;
        int received = link.Received - receivedBefore - questions;
        int relayed = link.Relayed - relayedBefore;
        ctx.Check(received > 0 && relayed == received,
            $"and the host forwarded every one of its {received} arrivals exactly once, never back to the peer it came from ({relayed} forwarded, {questions} clock question(s) answered instead)");
    }

    // One seat choked, downed, and downed after a choke, on the machine that flies it. The choke reaches every machine
    // from its own copy of the tangler cloud, so it is made on both here.
    private static void HeardAbroad(TestContext ctx, GameSession[] peers, int seat, string how, Action<FlightController> down)
    {
        const string Stop = "snd_propstop";
        const float AtTheAeroplaneM = 5f;
        var own = peers[seat].SeatRigs[seat].Controller!;
        var copy = peers[1 - seat].SeatRigs[seat].Controller!;
        var airburst = SoundDefs.LoadGroups(ctx.Zrdr)["air_mixed_exp_sg"].Members.Select(m => m.Name).ToHashSet();
        string who = seat == 0 ? "the host" : "the guest";
        ctx.Check(copy.CrashRig.DestroyDef == EffectCatalogue.DestroyAnimFor(false, copy.PlaneModel!.Name)
                  && own.CrashRig.DestroyDef == EffectCatalogue.PlayerDestroyAnim,
            $"{who}'s copy dies by its airframe's own def and the aeroplane at home by the player's ({copy.CrashRig.DestroyDef}, {own.CrashRig.DestroyDef})");
        void Choke()
        {
            own.TryChokeEngine(0.5f);
            copy.TryChokeEngine(0.5f);
        }

        foreach (string what in new[] { "choke", how, $"{how} after a choke" })
        {
            bool choke = what == "choke";
            Lift(own);
            Lift(copy);
            Lockstep(SettleSteps, peers);
            if (!choke && what != how)
            {
                // Until the copy's wind-down has ended, so the kill finds a still propeller and a free slot.
                int waited = 0;
                Hear(peers, seat, SettleSteps, Choke);
                while (copy.Propellers.WindingDown(copy.CrashRig.Built) && waited++ < 30)
                {
                    Hear(peers, seat, SettleSteps, () => { });
                }

                ctx.Check(copy.InPlay && copy.Propellers.Stopped && !copy.Propellers.WindingDown(copy.CrashRig.Built),
                    $"ABLE-TO-FAIL CONTROL: {who}'s copy stands choked with its wind-down over ({(waited + 1) * SettleSteps} steps)");
            }

            var mix = own.OwnAudio()!;
            int stops = mix.EngineStops;
            int booms = mix.CrashSounds;
            var heard = Hear(peers, seat, choke ? 60 : GrantSteps * 2, () =>
            {
                if (choke)
                {
                    Choke();
                }
                else
                {
                    down(own);
                }
            });
            var abroad = heard[1 - seat];
            string cues = string.Join(", ", abroad.Select(c => Log.Format($"{c.Name} at step {c.Step}, {c.Off:0.0} m off")));
            ctx.Check(abroad.Count(c => c.Name == Stop && c.Off < AtTheAeroplaneM) == 1 && abroad.Count(c => c.Name == Stop) == 1,
                $"{who}'s {what} sounds {Stop} once on the other machine, at the aeroplane ({cues})");
            // The definition authors a second blast at 3.0 s, the step a Dogfight returns the seat on.
            // Which comes first is not this suite's to say, so only the kill's own blast is counted.
            var blasts = abroad.Where(c => airburst.Contains(c.Name) && c.Step < SettleSteps).ToList();
            ctx.Check(blasts.Count == (choke ? 0 : 1) && blasts.All(c => c.Off < AtTheAeroplaneM),
                $"and {(choke ? "no explosion" : "one airburst there at the kill")}");
            ctx.Check(heard[seat].Count == 0,
                $"{who}'s own machine starts no sound in the world for it ({string.Join(", ", heard[seat].Select(c => c.Name))})");
            ctx.Check(mix.EngineStops == stops + 1 && mix.CrashSounds == booms + (choke ? 0 : 1),
                $"and plays each once on that pilot's own mix (stop x{mix.EngineStops - stops}, explosion x{mix.CrashSounds - booms})");
        }
    }

    // Every one-shot each machine starts in the world while an event at `seat` plays out. Off is
    // its distance from that machine's own aeroplane of the seat. A suite pumps no frame, so the
    // crash rigs are stepped here.
    private static List<(string Name, int Step, float Off)>[] Hear(GameSession[] peers, int seat, int steps, Action act)
    {
        var heard = peers.Select(_ => new List<(string Name, int Step, float Off)>()).ToArray();
        var seen = new HashSet<ulong>();
        void Collect(int step)
        {
            for (int i = 0; i < peers.Length; i++)
            {
                foreach (var (name, _, _, player) in peers[i].WorldRuntime!.Sounds!.OneShotSounds())
                {
                    if (seen.Add(player.GetInstanceId()) && step >= 0)
                    {
                        heard[i].Add((name, step, player.GlobalPosition.DistanceTo(peers[i].SeatRigs[seat].Controller!.WorldPosition)));
                    }
                }
            }
        }

        Collect(-1);
        act();
        for (int step = 0; step < steps; step++)
        {
            Collect(step);
            Lockstep(1, peers);
            foreach (var rig in peers.SelectMany(p => p.SeatRigs))
            {
                rig.Controller!.CrashRig.Built?.Advance(GameClock.FixedDt);
            }
        }

        Collect(steps);
        return heard;
    }

    // Both or all three sessions through the same number of fixed steps, host first, the order a
    // listen server runs in.
    private static void Lockstep(int steps, params GameSession[] sessions)
    {
        for (int i = 0; i < steps; i++)
        {
            foreach (var session in sessions)
            {
                session._PhysicsProcess(GameClock.FixedDt);
            }
        }
    }

    // The process-global state a GameSession reseeds or replaces. A suite that builds a session
    // saves it first and restores it after the last session is freed. Later suites in the shard
    // then keep their own streams and clock.
    internal readonly record struct Ambient(ulong Master, bool Pinned, GameClock? Clock, StartupProfile? Profile)
    {
        public static Ambient Save() =>
            new(Rng.Master, Rng.Pinned, GameClock.Current, StartupProfile.Current);

        public void Restore()
        {
            StartupProfile.Current = Profile;
            GameClock.Current = Clock;
            Rng.Reset(Master, Pinned);
        }
    }

    // The Dogfight lines a pane posts, read off the run's own message table, so a check follows
    // whichever table that is. A suite checks the rows first: a missing row reads as its key,
    // which a pane posting the bare key would match.
    internal sealed class MatchWording
    {
        private readonly Messages _rows;

        private MatchWording(Messages rows) => _rows = rows;

        internal static MatchWording Read(TestContext ctx) => new(ctx.Data.Messages);

        internal string Row(string key) => _rows.Get(key);

        internal string DestroyedBy(string killer) => Messages.Fill(Row(HudMessages.DestroyedByKey), killer);

        internal string SelfDestroyed(string victim) => Messages.Fill(Row(HudMessages.SelfDestroyedKey), victim);

        internal string KilledByTurret(string owner) => Messages.Fill(Row(HudMessages.KilledByTurretKey), owner);

        // Every key worded, and every row in `named` taking the name it is filled with.
        internal void Check(TestContext ctx, string[] keys, string[] named)
        {
            var missing = keys.Concat(named).Where(key => Row(key) == key).ToArray();
            var nameless = named.Where(key => !Row(key).Contains("%1", StringComparison.Ordinal)).ToArray();
            ctx.Check(missing.Length == 0 && nameless.Length == 0,
                $"the message table words every line the panes are read against, and each name row takes a name (missing {string.Join(",", missing)}; no %1 in {string.Join(",", nameless)})");
        }
    }

    // One peer's whole rig: its own pane, its own world, its own session node. With no transport
    // it is a local match, whose roster a host's argument carries as the launcher hands one over.
    internal sealed record Ends(SubViewport Pane, GameSession Session, bool Built)
    {
        public static Ends Open(TestContext ctx, SessionSpec spec, INetTransport? transport,
            bool isHost, ulong seed, IReadOnlyList<NetSeat>? roster,
            NetModSet? mods = null, Func<int, LoadoutChoice?>? seatFit = null,
            Func<CoopWingmanMessage?>? coopWingman = null,
            Func<int, Flight.Hangar.CustomPlaneDef?>? seatBuild = null,
            IReadOnlyDictionary<int, string>? teamNames = null, Action? exitSession = null,
            Action? lobbyLanding = null,
            Func<IReadOnlyCollection<CoopPersistMessage>?>? coopPersisted = null,
            Func<LobbyCourseMessage?>? lobbyCourse = null, Flight.Modes.CourseLibrary? courses = null)
        {
            var pane = new SubViewport
            {
                Size = new Vector2I(640, 480),
                OwnWorld3D = true,
                World3D = new World3D(),
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            };
            var camera = new Camera3D { Fov = 60f, Far = 20000f };
            var sun = new DirectionalLight3D { RotationDegrees = new Vector3(-45, 150, 0) };
            pane.AddChild(camera);
            pane.AddChild(sun);
            ctx.Host.AddChild(pane);
            var paths = new BasePaths(
                RepoRoot: ctx.RepoRoot,
                DataRoot: ctx.DataRoot)
            { Game = ctx.Game, Data = ctx.Data };
            var session = new GameSession(spec, new LauncherContext
            {
                Decode = ctx.Decode,
                Paths = paths,
                ProbeRunner = new ProbeRunner(paths),
                CaptureDirector = new CaptureDirector(spec),
                MasterSeed = seed,
                Camera = camera,
                Orbit = new Flight.Camera.OrbitCamera(camera),
                Sun = sun,
                Env = new Godot.Environment(),
                // A suite that hands over its own exit stands in for the launcher's menu, as a lobby
                // flight's is. A landing stands in for a lobby whose host lands on Game Scores.
                MenuDriven = exitSession != null || lobbyLanding != null,
                MenuPads = null,
                ExitSession = exitSession ?? (() => { }),
                VersusLobbyLanding = lobbyLanding,
                RestartSession = () => { },
                CareerOrders = spec.World.Career ? CareerSuites.PlainChart : null,
                NetSeats = isHost ? roster : null,
                NetTransport = transport,
                NetHost = isHost && transport != null,
                NetMods = mods,
                NetSeatFit = seatFit,
                NetCoopWingman = coopWingman,
                NetCoopPersisted = coopPersisted,
                NetLobbyCourse = lobbyCourse,
                Courses = courses,
                NetSeatBuild = seatBuild,
                NetTeamNames = teamNames,
            });
            pane.AddChild(session);
            return new Ends(pane, session, session.StartSession());
        }

        // Safe to call twice, since a suite may end a flight before its own cleanup runs.
        public void Close()
        {
            if (GodotObject.IsInstanceValid(Session))
            {
                Session.Free();
            }

            if (GodotObject.IsInstanceValid(Pane))
            {
                Pane.Free();
            }
        }
    }
}
