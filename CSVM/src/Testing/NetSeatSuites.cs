using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Bindings;
using CSVM.Extraction;
using CSVM.Flight;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Net;
using CSVM.Session;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A seat flown on another machine, built on the production roster seam. It is an
/// aircraft on the field with a spawn slot, a score row and a marker colour. It owns no pane, no
/// HUD in anybody's pane, no camera, no listener and no input device. The wiring is the one
/// <c>GameSession</c> builds for a network match, a <see cref="NetSeat"/> list on
/// <c>HumanRosterBindings</c> over the whole field's rigs.</summary>
internal static class NetSeatSuites
{
    private const string MpMission = "MP1";

    // The airframe the remote seat's roster entry names. Different from the launch's own pick, so
    // the assertion that the roster wins cannot be satisfied by the default.
    private const string RemotePlane = "player_fbrand";

    // The owner's lever in the remote engine leg, off both ends of the curve so it reads the lever.
    private const float CruiseLever = 0.4f;

    // A pad id no machine enumerates, so the check reads the assignment and never a live device.
    private const int FirstPad = 901;

    // Owner steps in one nitro shape comparison, six seconds at the fixed step.
    private const int NitroSteps = 360;

    private static readonly Binding Zed = new(DeviceId.Keyboard, BindingControl.Key((int)Key.Z));

    // What the stub stick source merges in, a control no shipped flight row uses.
    private static readonly Binding StickMarker = new(DeviceId.Keyboard, BindingControl.Key((int)Key.F12));

    [Suite("net-seats",
        "a network match's remote seats are pilots without panes: the roster commits all three "
        + "seats in order, the spawn walk places each on its own table entry, the dogfight board "
        + "keeps a score row for a seat flown elsewhere and the rotation holds its opening entry, "
        + "the roster's own airframe pick beats this machine's launch flags, and every remote seat "
        + "is built with no HUD in a pane, no pad, no keyboard, no pause key, no target selection "
        + "and no camera-anchored cue but one positional engine loop, whose gain follows the "
        + "owner's sent lever and whose nitro loop sounds the owner's sent loop, a bot's copy "
        + "blipping and tailing, a person's copy sounding its owner's cockpit sustain through an "
        + "early engine loss, a late sample keeping it and a starved copy running it down, a respawn stopping the owner's sustain, a crashed owner sending no loop and none "
        + "sounding past the cull, and whose gun loop the owner's gun fire events hold and a rocket's "
        + "leaves silent, while the local "
        + "seat in the same build has all of them and keeps its cockpit audio instead; a "
        + "bot seat this host flies is built paneless the same way, with no menu pick and no pose "
        + "buffer, steered by an armed AI pilot under its own seat index, its ordnance on the "
        + "wingman's 20 s and 1-900 m with a failed roll launching while a world AI from the same "
        + "assembler keeps 30 s, 200-800 m and the roll, and joins the seat list rather than the "
        + "roster's AI")]
    internal static void RemoteSeatsWithoutPanes(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures(ctx.Chapter);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(ctx.Chapter);
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, MpMission);
        ctx.RequireData(texturesPath, $"{ctx.Chapter} textures");
        ctx.RequireData(chapterZrdr, $"{ctx.Chapter} zrdr");

        var spec = SessionSpec.Parse(new[] { "--vs" }.Concat(NetCombatSuites.Arena(ctx, gateChapterGamez: false))
            .Concat(new[] { "--players=1", "--spawn=0" }).ToArray());
        var picker = new SpawnPicker(spec);
        var table = picker.LoadSpawnList(missionZrdr, spec.World.Scenario);
        if (table is not { Count: >= 4 })
        {
            throw new SuiteSkippedException($"{NetCombatSuites.ArenaTable(ctx, spec)} holds no usable spawn table");
        }

        // Seat 0 is this machine's pane; seats 1 and 2 are flown elsewhere. Seat 1 names its own
        // airframe, which is how a peer's pick reaches this build. Seat 3 is a bot this host flies.
        var roster = new NetSeat[]
        {
            new() { PeerId = 1, SeatIndex = 0, FlownHere = true, Callsign = "host" },
            new() { PeerId = 2, SeatIndex = 1, Callsign = "guest1", PlaneNode = RemotePlane },
            new() { PeerId = 3, SeatIndex = 2, Callsign = "guest2" },
            NetSeats.Bot(1, 3, "bot", RemotePlane),
        };
        NetSeats.Validate(roster, hostPeer: 1);

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var pane = new SubViewport();
        ctx.Host.AddChild(pane);
        var rigs = new List<PlayerRig>
        {
            new() { Index = 0, Camera = ctx.Camera, HudParent = pane, Viewport = pane },
            new() { Index = 1, Camera = null!, HudParent = ctx.Host },
            new() { Index = 2, Camera = null!, HudParent = ctx.Host },
            new() { Index = 3, Camera = null!, HudParent = ctx.Host },
        };
        FlightRoster? flightRoster = null;
        using var sounds = new SoundArchive(ctx.Sounds);
        var soundDefs = SoundDefs.Load(ctx.Zrdr);
        var ears = new[] { Vector3.Zero };
        try
        {
            var match = new VersusMatch(roster.Length, killTarget: 0, timeLimit: 0f);
            flightRoster = NewRoster(ctx, spec, new Field(planesGamez, textures, pool, table, picker,
                chapterZrdr, missionZrdr), roster, rigs, match, padAssignment: null, sounds, soundDefs, () => ears);
            flightRoster.BuildPlayers(rigs);

            ctx.Same(rigs.Count, flightRoster.Humans.Count,
                $"the roster commits every seat in the match, panes and guests alike");
            var pilots = rigs.Select(rig => rig.Controller!).ToArray();
            ctx.Check(pilots.All(p => p != null) && pilots.Select((p, i) => p.PlayerIndex == i).All(ok => ok),
                $"each seat's aircraft carries its own seat index: {string.Join(", ", pilots.Select(p => p?.PlayerIndex))}");

            // The spawn walk: SpawnPicker was handed the seat count, and knows nothing about which
            // seats are flown here. A remote seat takes a table entry like any other.
            var entries = pilots.Select(p => EntryAt(table, p.GlobalPosition)).ToArray();
            ctx.Check(entries.All(i => i >= 0),
                $"every seat opens on a net table point (entries {string.Join(", ", entries)})");
            ctx.Check(new HashSet<int>(entries).Count == entries.Length,
                $"and no two seats share one (entries {string.Join(", ", entries)})");

            // The score rows and the respawn rotation are sized by the seat count. A kill by a
            // pilot nobody here watches is scored, and its seat has somewhere to come back to.
            match.RegisterKill(2, 1);
            ctx.Check(match.PlayerCount == roster.Length && match.KillsOf(2) == 1 && match.DeathsOf(1) == 1,
                $"the board keeps a row per seat: {match.PlayerCount} rows, kills(seat 2)={match.KillsOf(2)}, deaths(seat 1)={match.DeathsOf(1)}");
            var rotation = VersusSpawnRotation.For(table, picker.ChooseSpawnBase(table), rigs.Count,
                new Random(Rng.IntSeedFor(Rng.VersusSpawn)))!;
            ctx.Check(rotation.IndexOf(2) == entries[2],
                $"the rotation's opening ledger holds the remote seat's own entry ({rotation.IndexOf(2)} against {entries[2]})");

            ctx.Check(flightRoster.FlyingAirframeOf(1)?.PlaneNode == RemotePlane,
                $"the roster's airframe pick is what a remote seat flies ({flightRoster.FlyingAirframeOf(1)?.PlaneNode})");
            ctx.Check(roster.Select(s => s.Color).Distinct().Count() == roster.Length,
                $"and every seat, remote included, carries its own marker colour");

            var remotes = new[] { pilots[1], pilots[2] };
            ctx.Check(remotes.All(p => p.Seat.HudParent == null),
                $"a remote seat parents no HUD into a pane");
            ctx.Check(remotes.All(p => p.GetChildren().OfType<CanvasLayer>().All(c => c.GetParent() == p)),
                $"and the canvases it does build stay on its own node, out of every pane's tree");
            ctx.Check(remotes.All(p => !p.Seat.UseKeyboard && p.Seat.PadDevices is { Length: 0 } && !p.Seat.AllowPause),
                $"it reads no keyboard, no pad and no pause key on this machine");
            ctx.Check(remotes.All(p => p.Targeting.Selection == null && p.Modes.VersusStatusLine == null
                                       && p.Modes.Photograph == null && p.Presentation.SpeedCue == null),
                $"and nothing that needs a camera or a pane is built for it");
            ctx.Check(remotes.All(p => p.IsHumanPiloted),
                $"while it stays a person's aeroplane, not an AI one (the flight model's own force path)");
            ctx.Check(remotes.All(p => p.RemoteOwned),
                $"and it takes its pose from the samples its owner sends");
            ctx.Check(remotes.All(p => p.Presentation.Audio == null && p.GetChildren().OfType<AiEngineAudio>().Count() == 1
                                       && ReferenceEquals(p.Presentation.EngineAudio, p.GetChildren().OfType<AiEngineAudio>().Single())),
                $"it carries one positional engine voice, the one a roster AI carries, and no cockpit stack");
            ctx.Check(remotes.All(OneWeaponVoice),
                $"and one positional weapon voice beside it, on the engine voice's listeners");
            // The owner's samples drive it: a stream at one lever, then full lever under nitro. Each
            // goes through the copy's own pose buffer, sim step and frame.
            ushort sequence = 0;
            var copy = remotes[0];
            var engineDef = soundDefs[copy.Stats!.EngineSound];
            float Expected(float lever, bool boost) =>
                Flight.Audio.EngineAudioCurves.Engine(copy.Stats!, new Flight.Audio.EngineDrive(lever, 0f, 0f, boost), 1f, true).Volume
                * engineDef.Volume;
            var cruise = FlyStream(copy, ears, CruiseLever, nitro: false, ref sequence);
            ctx.Check(cruise.Sounding && Mathf.Abs(cruise.Gain - Expected(CruiseLever, false)) < 1e-3f && !cruise.Nitro,
                $"the owner's lever drives the loop for a listener 100 m off: gain {cruise.Gain:0.0000} against {Expected(CruiseLever, false):0.0000} at lever {CruiseLever}, nitro loop {cruise.Nitro}");
            var boosted = FlyStream(copy, ears, 1f, nitro: true, ref sequence);
            ctx.Check(boosted.Sounding && Mathf.Abs(boosted.Gain - Expected(1f, true)) < 1e-3f && boosted.Nitro,
                $"and the owner's nitro flag raises it and keys the nitro loop: gain {boosted.Gain:0.0000} against {Expected(1f, true):0.0000}, nitro loop {boosted.Nitro}");
            var released = FlyStream(copy, ears, CruiseLever, nitro: false, ref sequence);
            ctx.Check(!released.Nitro,
                $"and a released flag lets the nitro loop expire ({released.Nitro})");
            // A bot's owner keys its loop by the AI arm's calls: a blip at the engage and a tail
            // after the maneuver. The copy sounds the loop the owner sends.
            var botCopy = remotes[1];
            ushort botSequence = 0;
            var full = NitroKeyShape(botCopy, ears, ref botSequence, ScriptedBotOwner(NitroSystem.Capacity, maneuverSteps: 120), silentStep: 60);
            // A part-filled tank cuts off at 5 % inside a three-second maneuver, and the tail
            // still waits for the maneuver's end.
            var cutoff = NitroKeyShape(botCopy, ears, ref botSequence, ScriptedBotOwner(6f, maneuverSteps: 180), silentStep: 140);
            ctx.Check(full.StartsWith("same", StringComparison.Ordinal),
                $"a bot's copy keys its nitro loop to the owner's shape, {full}");
            ctx.Check(cutoff.StartsWith("same", StringComparison.Ordinal),
                $"and keeps it through a cutoff inside the maneuver, {cutoff}");
            // Past the cull a sim step's refresh must not start the slot the frame stopped.
            ears[0] = botCopy.WorldPosition + (Vector3.Up * (Flight.Audio.EngineAudioCurves.CullDistance + 500f));
            botCopy._Process(1f / 60f);
            botCopy.Presentation.EngineAudio!.RefreshNitroLoop(true, 1f / 60f);
            ctx.Check(!botCopy.Presentation.EngineAudio.NitroSounding,
                $"and a culled copy's refresh leaves its nitro loop stopped ({botCopy.Presentation.EngineAudio.NitroSounding})");

            // A bot this host flies: flown here, so no pose buffer, and paneless, so none of the above.
            var bot = pilots[3];
            ctx.Check(!bot.RemoteOwned && bot.Seat.HudParent == null && bot.LocalPlayer == -1,
                $"the bot seat is simulated here with no pane and no menu pick (remote-owned {bot.RemoteOwned}, local player {bot.LocalPlayer})");
            ctx.Check(!bot.Seat.UseKeyboard && bot.Seat.PadDevices is { Length: 0 } && !bot.Seat.AllowPause
                      && bot.Targeting.Selection == null && bot.Modes.VersusStatusLine == null && bot.Modes.Photograph == null && bot.Presentation.SpeedCue == null,
                $"and reads no keyboard, pad or pause key, with nothing built that needs a camera or a pane");
            ctx.Check(bot.Presentation.Audio == null && bot.GetChildren().OfType<AiEngineAudio>().Count() == 1
                      && ReferenceEquals(bot.Presentation.EngineAudio, bot.GetChildren().OfType<AiEngineAudio>().Single()),
                $"its one engine voice is the positional one ({bot.GetChildren().OfType<AiEngineAudio>().Count()} voices)");
            ctx.Check(OneWeaponVoice(bot),
                $"and its guns are heard from where it is ({bot.GetChildren().OfType<AiWeaponAudio>().Count()} weapon voices)");
            ctx.Check(!bot.IsHumanPiloted && bot.Pilot is { Gunner: not null, Rocketeer: not null, Machine: not null },
                $"an AI pilot flies the bot, armed with a gunner, ordnance and a mode machine (human {bot.IsHumanPiloted}, gunner {bot.Pilot?.Gunner != null}, machine {bot.Pilot?.Machine != null})");
            ctx.Check(bot.PlayerIndex == 3 && bot.Team == AimAssist.TeamOfPilot(3)
                      && bot.Pilot?.Machine?.AttackRange == bot.Stats?.AiAttackRange,
                $"under its seat index and that seat's team, with the airframe's engagement range (shooter {bot.PlayerIndex}, team {bot.Team}, attack {bot.Pilot?.Machine?.AttackRange})");
            ctx.Check(flightRoster.AiAircraft.Count == 0,
                $"and it is a seat, not one of the roster's AI, which the world link would replicate again ({flightRoster.AiAircraft.Count} AI)");
            ctx.Check(bot.Pilot?.Gunner is { PlayersPreferred: false },
                $"and its gunner ranks a person at the weight it gives a bot (players preferred {bot.Pilot?.Gunner?.PlayersPreferred})");
            var botRockets = bot.Pilot?.Rocketeer;
            ctx.Check(botRockets is { WingmanRule: true, FiresOnFailedRoll: true }
                      && botRockets.RefireSeconds == Loadout.WingmanOrdnanceRefireS
                      && botRockets.MinRangeM == Loadout.WingmanMinRangeM && botRockets.MaxRangeM == Loadout.WingmanMaxRangeM,
                $"and its ordnance flies the wingman rule with a failed roll launching anyway ({Rockets(botRockets)})");

            // ABLE-TO-FAIL CONTROL: a world AI from the same assembler never passes the bot arming.
            // It keeps the fallback interval, the band and the roll.
            var worldAt = pilots[0].WorldPosition + (Vector3.Up * 400f);
            var world = flightRoster.SpawnAi(new AiSpawn(RemotePlane, worldAt, worldAt + Vector3.Forward,
                AiPilot.HoldingCourse(worldAt, worldAt + Vector3.Forward), Team: 2, AttackRating: 5));
            var worldRockets = world.Pilot?.Rocketeer;
            ctx.Check(worldRockets is { WingmanRule: false, FiresOnFailedRoll: false, RefireSeconds: 30f, MinRangeM: 200f, MaxRangeM: 800f },
                $"ABLE-TO-FAIL CONTROL: a world AI from the same assembler keeps 30 s over 200-800 m and the roll ({Rockets(worldRockets)})");

            // ABLE-TO-FAIL CONTROL: the local seat in this same build takes every one of those.
            // The assertions above cannot be passing because the roster built nothing at all.
            var local = pilots[0];
            ctx.Check(ReferenceEquals(local.Seat.HudParent, pane) && local.Modes.VersusStatusLine != null
                      && local.Targeting.Selection != null && local.Seat.AllowPause && local.Seat.UseKeyboard
                      && local.IsHumanPiloted && local.Pilot == null,
                $"ABLE-TO-FAIL CONTROL: the pane in the same build has its HUD, board, targeting, pause key and keyboard, and no AI pilot");
            ctx.Check(pane.GetChildren().OfType<CanvasLayer>().Any(),
                $"ABLE-TO-FAIL CONTROL: and its own canvases are in the pane");
            ctx.Check(local.Presentation.Audio != null && local.Presentation.EngineAudio == null,
                $"ABLE-TO-FAIL CONTROL: the pane's own aeroplane keeps the cockpit stack and takes no positional engine voice");
            ctx.Check(local.Presentation.WeaponAudio == null && !local.GetChildren().OfType<AiWeaponAudio>().Any(),
                $"ABLE-TO-FAIL CONTROL: nor a positional weapon voice, so its own guns are not doubled");

            // The local seat, in its last use, flies as a person's owner: a boost, a choke half a
            // second in, a respawn and a wreck. A copy fed its samples sounds the sustain's span.
            bool installed = local.Nitro.Installed;
            try
            {
                var person = FlyPersonOwner(local, chokeAt: 30, chokeSeconds: 1f);
                ctx.Note($"person owner: {person.Note}");
                var personShape = NitroKeyShape(copy, ears, ref sequence, (person.Sent, person.Heard), silentStep: -1);
                ctx.Check(personShape.StartsWith("same", StringComparison.Ordinal),
                    $"a person's copy sounds its owner's cockpit nitro loop through an early engine loss, {personShape}");
                // A respawn clears the boost animation, and the sustain with it.
                bool playingBefore = local.Presentation.Audio!.NitroLoopPlaying;
                local.Respawn();
                ctx.Check(playingBefore && !local.Presentation.Audio.NitroLoopPlaying,
                    $"and a respawn stops the owner's sustain (before {playingBefore}, after {local.Presentation.Audio.NitroLoopPlaying})");
                // A wreck steps no nitro, so it sends no loop whatever its boost animation was doing.
                local.AutoNitro = true;
                for (int step = 0; step < 60 && !local.NitroLoop; step++)
                    local.SimStep(1f / 60f);
                bool loopBefore = local.NitroLoop;
                local.TakeRemoteDeath(null);
                local.SimStep(1f / 60f);
                ctx.Check(loopBefore && !local.NitroLoop,
                    $"and a crashed owner stops sending its loop (before {loopBefore}, after {local.NitroLoop})");
            }
            finally
            {
                local.AutoNitro = false;
                local.Nitro.Installed = installed;
            }

            // A late sample inside the extrapolation cap keeps a boost's loop sounding: 250 ms
            // without samples, 150 ms of it past the newest.
            int gapSpans = FlyStreamWithGap(copy, ears, ref sequence, gapFrom: 30, gapSteps: 15);
            ctx.Check(gapSpans == 1,
                $"a copy keeps its nitro loop through a late sample ({gapSpans} sounding spans)");
            // A starved copy runs its loop down rather than sounding the last sample on.
            FlyStream(copy, ears, 1f, nitro: true, ref sequence);
            bool streamed = copy.Presentation.EngineAudio!.NitroSounding;
            for (int step = 0; step < 60; step++)
            {
                copy.SimStep(1f / 60f);
                copy._Process(1f / 60f);
            }
            ctx.Check(streamed && !copy.Presentation.EngineAudio.NitroSounding,
                $"and a copy whose owner stops sending lets its nitro loop run down (streamed {streamed}, after {copy.Presentation.EngineAudio.NitroSounding})");

            // The owner's trigger reaches a copy only as fire events, one per round. A second of
            // them holds the gun loop as one span, and it falls silent a lease after the last.
            var weapons = WeaponDefs.Load(ctx.Zrdr, null);
            var gun = weapons.All.First(w => w.IsGun && w.FireRate > 0f && w.LoopedSoundName is { } n && soundDefs.ContainsKey(n));
            var rocket = weapons.All.First(w => w.IsRocket);
            var gunVoice = copy.Presentation.WeaponAudio!;
            ears[0] = copy.WorldPosition + (Vector3.Up * 100f);
            int roundSteps = Mathf.Max(1, Mathf.RoundToInt(60f / gun.FireRate));
            var gunHeard = new bool[240];
            for (int step = 0; step < gunHeard.Length; step++)
            {
                if (step < 60 && step % roundSteps == 0)
                    copy.HearRemoteFire(gun);
                copy.SimStep(1f / 60f);
                copy._Process(1f / 60f);
                gunHeard[step] = gunVoice.LoopSounding;
            }
            int lastHeard = Array.LastIndexOf(gunHeard, true);
            ctx.Check(gunHeard[0] && Spans(gunHeard) == 1 && lastHeard >= 59 && lastHeard < gunHeard.Length - 1,
                $"a copy's gun loop sounds through its owner's fire events and stops after them ({gun.Id} at {gun.FireRate:0.#}/s: {Spans(gunHeard)} spans, last heard step {lastHeard})");
            copy.HearRemoteFire(rocket);
            copy.SimStep(1f / 60f);
            copy._Process(1f / 60f);
            ctx.Check(!gunVoice.LoopSounding,
                $"ABLE-TO-FAIL CONTROL: a rocket's fire event keys no gun loop ({rocket.Id}, sounding {gunVoice.LoopSounding})");

            ctx.Note($"{roster.Length} seats ({NetSeats.MaxPlayers} admitted, tables {NetSeats.SeatCapacity} wide), 1 pane, entries {string.Join(", ", entries)}");
        }
        finally
        {
            flightRoster?.ClearMembership();
            foreach (var rig in rigs)
            {
                rig.Controller?.Free();
            }
            pane.Free();
            pool.Free();
            textures.Dispose();
        }
    }

    [Suite("net-guest-keymap",
        "a network guest's own players fly this machine's keymaps: behind a remote host at seat 0, "
        + "the guest's first local player loads player one's saved file and the stick rows while its "
        + "second loads player two's, each reads the pads its local player was given, and the host's "
        + "seat reads no keymap file at all")]
    internal static void GuestKeymapIsLocal(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures(ctx.Chapter);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(ctx.Chapter);
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, MpMission);
        ctx.RequireData(texturesPath, $"{ctx.Chapter} textures");
        ctx.RequireData(chapterZrdr, $"{ctx.Chapter} zrdr");

        var spec = SessionSpec.Parse(new[] { "--vs" }.Concat(NetCombatSuites.Arena(ctx, gateChapterGamez: false))
            .Concat(new[] { "--players=1", "--spawn=0" }).ToArray());
        var picker = new SpawnPicker(spec);
        var table = picker.LoadSpawnList(missionZrdr, spec.World.Scenario);
        if (table is not { Count: >= 3 })
        {
            throw new SuiteSkippedException($"{NetCombatSuites.ArenaTable(ctx, spec)} holds no usable spawn table");
        }

        // The guest's side of a match: the host flies seat 0 elsewhere, and this machine's two
        // players sit behind it at seats 1 and 2.
        var roster = new NetSeat[]
        {
            new() { PeerId = 1, SeatIndex = 0, Callsign = "host" },
            new() { PeerId = 2, SeatIndex = 1, FlownHere = true, Callsign = "P1" },
            new() { PeerId = 2, SeatIndex = 2, FlownHere = true, Callsign = "P2" },
        };
        NetSeats.Validate(roster);

        // ⚠ This opens the keymap gate --run-tests shuts, so the store points at scratch first and
        // both are restored in the finally, as bindings-launch-load does.
        string dir = Path.Combine(ctx.ScratchDir, "net-guest-keymap");
        Directory.CreateDirectory(dir);
        string? previousDir = BindingStore.DirectoryOverride;
        var previousRows = LaunchBindings.StickRows;
        BindingStore.DirectoryOverride = dir;
        WriteKeymap(dir, 1, InputAction.Nitro);
        WriteKeymap(dir, 2, InputAction.FireRockets);
        LaunchBindings.Configure(deterministic: false);
        LaunchBindings.StickRows = new MarkerStickRows();

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var panes = new[] { new SubViewport(), new SubViewport() };
        var rigs = new List<PlayerRig> { new() { Index = 0, Camera = null!, HudParent = ctx.Host } };
        for (int i = 0; i < panes.Length; i++)
        {
            ctx.Host.AddChild(panes[i]);
            var camera = new Camera3D();
            panes[i].AddChild(camera);
            rigs.Add(new() { Index = i + 1, Camera = camera, HudParent = panes[i], Viewport = panes[i] });
        }

        FlightRoster? flightRoster = null;
        try
        {
            var match = new VersusMatch(roster.Length, killTarget: 0, timeLimit: 0f);
            var pads = new[] { new[] { FirstPad }, new[] { FirstPad + 1 } };
            flightRoster = NewRoster(ctx, spec, new Field(planesGamez, textures, pool, table, picker,
                chapterZrdr, missionZrdr), roster, rigs, match, pads);
            flightRoster.BuildPlayers(rigs);
            var host = rigs[0].Controller!;
            var first = rigs[1].Controller!;
            var second = rigs[2].Controller!;

            ctx.Check(host.PlayerIndex == 0 && first.PlayerIndex == 1 && second.PlayerIndex == 2,
                $"every aircraft keeps its roster seat as its identity ({host.PlayerIndex}, {first.PlayerIndex}, {second.PlayerIndex})");
            ctx.Check(host.LocalPlayer == -1 && first.LocalPlayer == 0 && second.LocalPlayer == 1,
                $"and its local player is this machine's own count ({host.LocalPlayer}, {first.LocalPlayer}, {second.LocalPlayer})");

            // The fix itself. Unfixed, seat 1 flies player two's file and seat 2 a file nobody saved.
            ctx.Check(Holds(first, InputAction.Nitro, Zed) && !Holds(first, InputAction.FireRockets, Zed),
                $"the guest's first player flies player one's saved keymap, not player two's ({Names(first, InputAction.Nitro)}, {Names(first, InputAction.FireRockets)})");
            ctx.Check(Holds(first, InputAction.AutoLand, StickMarker),
                $"and takes player one's stick rows ({Names(first, InputAction.AutoLand)})");
            ctx.Check(Holds(second, InputAction.FireRockets, Zed) && !Holds(second, InputAction.Nitro, Zed)
                      && !Holds(second, InputAction.AutoLand, StickMarker),
                $"the guest's second player flies player two's keymap and no stick rows ({Names(second, InputAction.FireRockets)})");
            ctx.Check(first.Seat.PadDevices is [FirstPad] && second.Seat.PadDevices is [FirstPad + 1],
                $"each local player reads the pads it was given ([{string.Join(", ", first.Seat.PadDevices ?? Array.Empty<int>())}], [{string.Join(", ", second.Seat.PadDevices ?? Array.Empty<int>())}])");
            ctx.Check(!Holds(host, InputAction.Nitro, Zed) && !Holds(host, InputAction.AutoLand, StickMarker),
                $"the host's seat, flown elsewhere, reads neither a keymap file nor the sticks");

            // ABLE-TO-FAIL CONTROL: the two files differ, so a seat reading the wrong one shows it.
            ctx.Check(!Holds(first, InputAction.FireRockets, Zed) && Holds(second, InputAction.FireRockets, Zed),
                $"ABLE-TO-FAIL CONTROL: player two's rebound rockets reach only player two's seat");
        }
        finally
        {
            flightRoster?.ClearMembership();
            foreach (var rig in rigs)
            {
                rig.Controller?.Free();
            }

            foreach (var pane in panes)
            {
                pane.Free();
            }

            pool.Free();
            textures.Dispose();
            LaunchBindings.StickRows = previousRows;
            LaunchBindings.Configure(deterministic: true);
            BindingStore.DirectoryOverride = previousDir;
        }
    }

    private static FlightRoster NewRoster(TestContext ctx, SessionSpec spec, Field field,
        IReadOnlyList<NetSeat> roster, List<PlayerRig> rigs, VersusMatch match, int[][]? padAssignment,
        SoundArchive? sounds = null, Dictionary<string, SoundDef>? soundDefs = null,
        Func<IReadOnlyList<Vector3>>? ears = null) =>
        new(FlightRosterPolicy.From(spec),
            new LiveryResolver(spec.Aircraft, ctx.DataRoot),
            new WorldEffectsFactory(spec, ctx.Host, () => Vector3.Zero), ctx.Host,
            new AircraftAssemblyResources
            {
                PlanesGamez = field.PlanesGamez,
                StatsFor = plane => PlaneStats.Load(ctx.Zrdr, plane),
                AiStatsFor = (plane, aiDef) => PlaneStats.LoadForAi(ctx.Zrdr, plane, aiDef),
                CamParamsFor = _ => new CamParams(),
                PaintRng = new RandomNumberGenerator(),
                Zrdr = ctx.Zrdr,
                StockLoadouts = StockLoadouts.Load(),
                WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
                WeaponMessages = ctx.Data.Messages,
                Textures = field.Textures,
                Shakes = ShakeDefs.Load(ctx.Zrdr),
            },
            new FlightWorldBindings
            {
                Projectiles = field.Pool,
                Gamez = field.PlanesGamez,
                ChapterZrdr = field.ChapterZrdr,
                MissionZrdr = field.MissionZrdr,
                Sounds = sounds,
                SoundDefs = soundDefs,
                HumanPositions = ears,
            },
            new HumanRosterBindings
            {
                RigCount = rigs.Count,
                NetSeats = roster,
                Rigs = rigs,
                SpawnList = field.Table,
                SpawnBase = field.Picker.ChooseSpawnBase(field.Table),
                VersusMatch = match,
                PadAssignment = padAssignment,
                PauseState = new PauseState(),
            }, field.Picker);

    // One second of the owner's level samples at one lever and nitro flag, on the send cadence.
    // Each step is a sim step and a frame of the copy, heard from 100 m above it.
    private static (bool Sounding, float Gain, bool Nitro) FlyStream(FlightController copy, Vector3[] ears,
        float lever, bool nitro, ref ushort sequence)
    {
        const float Dt = 1f / 60f;
        var buffer = copy.RemotePoses!;
        var at = copy.WorldPosition;
        ears[0] = at + (Vector3.Up * 100f);
        for (int step = 0; step < 60; step++)
        {
            while (sequence * AircraftStateCadence.SampleSeconds <= buffer.Now + 1e-4)
            {
                sequence++;
                buffer.Add(new AircraftStateMessage((byte)copy.PlayerIndex, sequence, at, Quaternion.Identity,
                    Vector3.Forward * 100f, lever, 0f, 0f, 0f, nitro, NitroLoop: nitro), buffer.Now);
            }
            copy.SimStep(Dt);
            copy._Process(Dt);
        }
        var voice = copy.Presentation.EngineAudio!;
        return (voice.EngineSounding, voice.EngineGain, voice.NitroSounding);
    }

    // A boosting owner's stream, its samples lost for gapSteps steps from gapFrom. Returns how
    // many separate spans the copy's nitro loop sounds over it.
    private static int FlyStreamWithGap(FlightController copy, Vector3[] ears, ref ushort sequence,
        int gapFrom, int gapSteps)
    {
        const float Dt = 1f / 60f;
        var buffer = copy.RemotePoses!;
        var at = copy.WorldPosition;
        ears[0] = at + (Vector3.Up * 100f);
        var heard = new bool[gapFrom + gapSteps + 60];
        for (int step = 0; step < heard.Length; step++)
        {
            bool lost = step >= gapFrom && step < gapFrom + gapSteps;
            while (sequence * AircraftStateCadence.SampleSeconds <= buffer.Now + 1e-4)
            {
                sequence++;
                if (!lost)
                    buffer.Add(new AircraftStateMessage((byte)copy.PlayerIndex, sequence, at, Quaternion.Identity,
                        Vector3.Forward * 100f, 1f, 0f, 0f, 0f, true, NitroLoop: true), buffer.Now);
            }
            copy.SimStep(Dt);
            copy._Process(Dt);
            heard[step] = copy.Presentation.EngineAudio!.NitroSounding;
        }
        return Spans(heard);
    }

    // A bot owner's nitro maneuver on AdvanceNitro's AI arm: one engage, nothing while the
    // maneuver runs, a release every step after it. It sends the loop its arm keys. A real bot
    // controller needs a mode machine flying nitro_evade on a world, as nitro-ai-edges has.
    private static ((bool Nitro, bool Loop)[] Sent, bool[] Heard) ScriptedBotOwner(float charge, int maneuverSteps)
    {
        const float Dt = 1f / 60f;
        var owner = new NitroSystem { Installed = true };
        owner.RestoreCharge(charge);
        var sent = new (bool Nitro, bool Loop)[NitroSteps];
        var heard = new bool[NitroSteps];
        for (int i = 0; i < NitroSteps; i++)
        {
            owner.BeginStep();
            if (i == 0)
                owner.AiSet(true, false, Dt);
            else if (i >= maneuverSteps)
                owner.AiSet(false, false, Dt);
            owner.Advance(Dt, false);
            owner.KeyLoop(Dt);
            heard[i] = owner.LoopKeyedS > 0f;
            sent[i] = (owner.Boosting, heard[i]);
        }
        return (sent, heard);
    }

    // A real person's owner flown through its own step: the command held for the first 20 steps,
    // a choke at chokeAt. What it sends is NitroLoop; what it plays is its cockpit sustain.
    private static ((bool Nitro, bool Loop)[] Sent, bool[] Heard, string Note) FlyPersonOwner(
        FlightController owner, int chokeAt, float chokeSeconds)
    {
        const float Dt = 1f / 60f;
        owner.Nitro.Installed = true;
        owner.Nitro.Reset();
        var sent = new (bool Nitro, bool Loop)[NitroSteps];
        var heard = new bool[NitroSteps];
        bool choked = false;
        for (int i = 0; i < NitroSteps; i++)
        {
            owner.AutoNitro = i < 20;
            if (i == chokeAt)
                choked = owner.TryChokeEngine(chokeSeconds);
            owner.SimStep(Dt);
            sent[i] = (owner.Nitro.Boosting, owner.NitroLoop);
            heard[i] = owner.Presentation.Audio!.NitroLoopPlaying;
        }
        owner.AutoNitro = false;
        return (sent, heard, $"in play {owner.InPlay}, choked {choked}, boosting {owner.Nitro.Boosting}, charge {owner.Nitro.Charge:0.0}");
    }

    // The owner's sent flags fed to the copy through the pose buffer at the sample cadence, and
    // the owner's audible loop compared with the copy's.
    private static string NitroKeyShape(FlightController copy, Vector3[] ears, ref ushort sequence,
        ((bool Nitro, bool Loop)[] Sent, bool[] Heard) owner, int silentStep)
    {
        const float Dt = 1f / 60f;
        const int Steps = NitroSteps, Margin = 60;
        var (sent, heard) = owner;
        var buffer = copy.RemotePoses!;
        var at = copy.WorldPosition;
        ears[0] = at + (Vector3.Up * 100f);
        double start = buffer.Now;
        var copyHeard = new bool[Steps + Margin];
        for (int step = 0; step < copyHeard.Length; step++)
        {
            while (sequence * AircraftStateCadence.SampleSeconds <= buffer.Now + 1e-4)
            {
                sequence++;
                int ownerStep = (int)Math.Round(((sequence * AircraftStateCadence.SampleSeconds) - start) / Dt);
                var flags = ownerStep >= 0 && ownerStep < Steps ? sent[ownerStep] : default;
                buffer.Add(new AircraftStateMessage((byte)copy.PlayerIndex, sequence, at, Quaternion.Identity,
                    Vector3.Forward * 100f, CruiseLever, 0f, 0f, 0f, flags.Nitro, NitroLoop: flags.Loop), buffer.Now);
            }
            copy.SimStep(Dt);
            copy._Process(Dt);
            copyHeard[step] = copy.Presentation.EngineAudio!.NitroSounding;
        }

        // The copy plays through the buffer's delay, read off the first sounding step of each.
        int ownerFirst = Array.IndexOf(heard, true), ownerLast = Array.LastIndexOf(heard, true);
        int copyFirst = Array.IndexOf(copyHeard, true), copyLast = Array.LastIndexOf(copyHeard, true);
        int ownerCount = heard.Count(h => h), copyCount = copyHeard.Count(h => h);
        int delay = copyFirst - ownerFirst;
        bool silent = silentStep < 0 || (!heard[silentStep] && silentStep + delay < copyHeard.Length && !copyHeard[silentStep + delay]);
        // The loop crosses at the 3-step sample cadence, so each edge may land up to two steps off.
        int ownerSpans = Spans(heard), copySpans = Spans(copyHeard);
        bool same = ownerFirst >= 0 && copyFirst >= 0 && silent && ownerSpans == copySpans
                    && Math.Abs(ownerCount - copyCount) <= 4 * ownerSpans
                    && Math.Abs((copyLast - copyFirst) - (ownerLast - ownerFirst)) <= 4;
        return $"{(same ? "same" : "differs")}: owner {ownerCount} steps in {ownerSpans} spans over {ownerFirst}..{ownerLast}, copy {copyCount} in {copySpans} over {copyFirst}..{copyLast}, both silent at owner step {silentStep} {silent}";
    }

    // A pane-less seat's guns: one positional voice, reached through the presentation, measuring
    // against the same listeners as its engine voice.
    private static bool OneWeaponVoice(FlightController pilot) =>
        pilot.GetChildren().OfType<AiWeaponAudio>().Count() == 1
        && ReferenceEquals(pilot.Presentation.WeaponAudio, pilot.GetChildren().OfType<AiWeaponAudio>().Single())
        && pilot.Presentation.WeaponAudio.Listeners != null
        && ReferenceEquals(pilot.Presentation.WeaponAudio.Listeners, pilot.Presentation.EngineAudio?.Listeners);

    // How many separate sounding spans a step record holds.
    private static int Spans(bool[] heard) => heard.Where((h, i) => h && (i == 0 || !heard[i - 1])).Count();

    private static string Rockets(AiRocketeer? r) =>
        r == null
            ? "no launcher"
            : $"every {r.RefireSeconds:0} s over {r.MinRangeM:0}-{r.MaxRangeM:0} m, wingman rule {r.WingmanRule}, failed roll launches {r.FiresOnFailedRoll}";

    // One stored keymap with a single action moved onto Z, through the real serializer.
    private static void WriteKeymap(string dir, int player, InputAction action)
    {
        var profile = BindingProfile.Defaults(default, readsKeyboard: true);
        var map = profile.Map(InputContext.Flight);
        map.Clear(action);
        map.Add(action, Zed);
        File.WriteAllText(Path.Combine(dir, BindingStore.FileNameFor(player)),
            BindingStore.Serialize(1, profile), new UTF8Encoding(false));
    }

    private static bool Holds(FlightController pilot, InputAction action, Binding binding) =>
        pilot.FlightKeymap.Bindings(action).Any(held => ActionMap.SameControl(held, binding));

    private static string Names(FlightController pilot, InputAction action) =>
        $"{action}=[{string.Join(", ", pilot.FlightKeymap.Bindings(action).Select(BindingStore.Encode))}]";

    // Which table entry a placed aircraft is standing on, or -1. The picker raises a start off the
    // ground under it, so the match is on the horizontal position alone.
    private static int EntryAt(IReadOnlyList<SpawnPoint> table, Vector3 pos)
    {
        for (int i = 0; i < table.Count; i++)
        {
            var d = table[i].Position - pos;
            if (Mathf.Abs(d.X) < 1f && Mathf.Abs(d.Z) < 1f)
            {
                return i;
            }
        }
        return -1;
    }

    // The data one field is built from, read once per suite.
    private readonly record struct Field(GameZ PlanesGamez, TextureArchive Textures, ProjectilePool Pool,
        List<SpawnPoint> Table, SpawnPicker Picker, ZrdrSet ChapterZrdr, ZrdrSet MissionZrdr);

    // A stick source standing in for the live profiles: it adds one marker row, so a seat that took
    // player one's stick rows shows it.
    private sealed class MarkerStickRows : IStickRows
    {
        public void MergeInto(BindingProfile keymap) =>
            keymap.Map(InputContext.Flight).Add(InputAction.AutoLand, StickMarker);

        public void ResetInto(ActionMap reset, ActionMap staged, InputContext context)
        {
        }
    }
}
