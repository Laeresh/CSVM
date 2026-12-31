using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Launch;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Net;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Paint jobs in a network Dogfight, from the lobby to the built planes, with made-up jobs on both seats.
/// Also what a transfer costs the game's own messages on a real socket.</summary>
internal static class NetPaintSuites
{
    private const string Jobs = "net-paint-jobs";
    private const string Job = "wire-stripes";
    private const ulong HostSeed = 99UL;
    private const int OpenerSteps = 120;
    private const int MaxSteps = 4000;

    [Suite(Jobs,
        "a Dogfight host and guest over loopback doors, each on a custom plane in a made-up paint job. With Allow Custom Paint off, "
        + "and two split-screen seats on each machine, every seat's own machine flies it in its job. The other machine builds it in "
        + "the Fortune pattern in the job's colours, no paint message crosses, and nobody waits for one at the start. With the rule on each pilot's own plane wears its job from the first round, "
        + "surface copies included, and the host builds the guest's with the same pictures. The guest builds before the "
        + "host's job is there, so that plane wears Fortune in the job's colours, then takes the pictures a plane built in "
        + "the job has before the start, on the same meshes. Hiding others' decals leaves received paint off too, and no "
        + "received job joins the player's own list. The job's pictures cross as lossless WebP, smaller, and come back the "
        + "PNG bytes they left as; a WebP declaring a huge picture is refused before it decodes")]
    internal static void PaintCrosses(TestContext ctx) => WithJobs(ctx, Jobs, (spec, library, folder) =>
    {
        WireRoundTrip(ctx, PaintJobFile.ToZip(PaintJobs.Current.Jobs.Values.First()));
        Flight(ctx, spec, library, new ReceivedPaint(Path.Combine(folder, "host")), new ReceivedPaint(Path.Combine(folder, "guest")));
        BarredFlight(ctx, spec, new ReceivedPaint(Path.Combine(folder, "barred-host")), new ReceivedPaint(Path.Combine(folder, "barred-guest")));
        ctx.Check(PaintJobs.Current.Jobs.Count == 1 && Directory.GetFileSystemEntries(Path.Combine(folder, "jobs")).Length == 1,
            $"no received job joined the player's own ({PaintJobs.Current.Jobs.Count})");
    });

    [Suite("net-paint-start",
        "a Dogfight host and two guests over loopback doors, each plane in a made-up paint job, the second guest's job held back on "
        + "its way. The host and the first guest hold the start for it, their boards writing the waiting line, and all three start "
        + "with the job worn once it is let through. Jobs that stay on the host hold the guests for 30 simulated seconds; they then fly the "
        + "host's plane in Fortune, and the job's arrival in flight changes nothing on it. The second guest's Yes to the leave question "
        + "ends the wait at once. With others' decals hidden nobody waits")]
    internal static void TheStartWaitsForPaint(TestContext ctx) => WithJobs(ctx, "net-paint-start", (spec, _, folder) =>
    {
        Arrives(ctx, spec, Path.Combine(folder, "arrives"));
        NeverArrives(ctx, spec, Path.Combine(folder, "never"));
        SourceLeaves(ctx, spec, Path.Combine(folder, "leaves"));
        var context = new SettingContext(Det: true, Enhanced: false, Panes: 1);
        OthersDecalsSetting.Lookup.ResolveFrom(OthersDecalsSetting.Hide, null, context);
        try
        {
            NobodyWaits(ctx, spec, Path.Combine(folder, "hidden"));
        }
        finally
        {
            OthersDecalsSetting.Lookup.ResolveFrom(null, null, context);
        }
    });

    [Suite("net-paint-pace",
        "two real links on localhost with 40 ms added each way, stepped together: each host in flight sends a reliable event and an "
        + "unreliable state every step, and over one link a paint job of over a megabyte crosses meanwhile. The transfer keeps to its "
        + "rate, every event arrives in order, and a message beside the transfer takes no longer than its twin on the idle link")]
    internal static void GameKeepsItsPace(TestContext ctx)
    {
        const double Seconds = 6.0;
        var clock = Stopwatch.StartNew();
        using var idle = new Link(ctx, clock, 0);
        using var busy = new Link(ctx, clock, 1);
        while (clock.Elapsed.TotalSeconds < 5.0 && !(idle.Open && busy.Open))
        {
            Step();
        }

        if (!idle.Open || !busy.Open)
        {
            ctx.Check(false, $"both guests reach their hosts");
            return;
        }

        idle.Start();
        busy.Start();
        var job = new PaintJob { Name = "Noise", Scale = 4 };
        job.Planes["player_pfighter"] = new PaintJobPlane();
        var rgba = new byte[600 * 600 * 4];
        new System.Random(8).NextBytes(rgba);
        (job.Planes["player_pfighter"].Skins["dev_wing"] = new PaintJobSkin(256, 256)).Layers[PaintLayer.Paint] = PaintImage.Picture(600, 600, rgba);
        string hash = busy.Host.Paint.Store.Own(job, "player_pfighter");
        busy.Host.Paint.Wear(0, hash);
        double wait = clock.Elapsed.TotalSeconds + 20.0;
        while (clock.Elapsed.TotalSeconds < wait && busy.Host.Paint.PartsSent == 0)
        {
            Step();
        }

        int before = busy.Host.Paint.PartsSent;
        double start = clock.Elapsed.TotalSeconds;
        double next = start;
        int sent = 0;
        while (clock.Elapsed.TotalSeconds < start + Seconds)
        {
            if (clock.Elapsed.TotalSeconds >= next)
            {
                next += 1.0 / 60.0;
                idle.Send(sent);
                busy.Send(sent++);
            }

            Step();
        }

        double rate = (busy.Host.Paint.PartsSent - before) * PaintPartMessage.PartBytes / (clock.Elapsed.TotalSeconds - start) / 1024.0;
        ctx.Check(!busy.Guest.Paint.Store.Has(hash) && rate > 16.0 && rate <= (NetPaintShare.FlightRate / 1024.0) + 8.0 && idle.Host.Paint.PartsSent == 0,
            $"the job crosses one link all the while at {N(rate)} KB/s, under the flight's {NetPaintShare.FlightRate / 1024} KB/s, and nothing the other");
        ctx.Check(idle.Game.InOrder && busy.Game.InOrder, $"every event lands in order");
        foreach (var (what, kind) in new[] { ("events", (byte)1), ("states", (byte)2) })
        {
            var (alone, beside) = (idle.Game.Of(kind), busy.Game.Of(kind));
            double[] late = beside.Keys.Intersect(alone.Keys).Select(i => beside[i] - alone[i]).Order().ToArray();

            // A stalled machine holds both links up, and not always evenly. So the tail is read off the messages
            // whose twin on the idle link came on time, which says nothing of the transfer.
            double[] calm = beside.Keys.Intersect(alone.Keys).Where(i => alone[i] < 0.05).Select(i => beside[i] - alone[i]).Order().ToArray();
            string figures = $"{what} beside the transfer land {Ms(At(late, 0.5))} after their twins at the median of {late.Length}, and within {Ms(At(calm, 0.95))} in 95 of 100 of the {calm.Length} whose twin was on time";
            ctx.Note($"paint: {figures}, at {N(rate)} KB/s");
            ctx.Check(late.Length > 100 && At(late, 0.5) < 0.004 && (calm.Length < 40 || At(calm, 0.95) < 0.010), $"{figures}");
        }

        void Step()
        {
            double now = clock.Elapsed.TotalSeconds;
            Thread.Sleep(1);
            double dt = clock.Elapsed.TotalSeconds - now;
            idle.Step(dt);
            busy.Step(dt);
        }
    }

    // PaintWire: smaller WebP pictures out, the same PNG bytes back, and a forged huge picture refused unread.
    private static void WireRoundTrip(TestContext ctx, byte[] zip)
    {
        byte[] wire = PaintWire.Shrink(zip);
        var sent = Entries(wire);
        int webps = sent.Keys.Count(n => n.EndsWith(".webp", StringComparison.Ordinal));
        ctx.Check(webps > 0 && wire.Length < zip.Length, $"the job's pictures cross as WebP ({webps} of {sent.Count} files, {zip.Length} -> {wire.Length} bytes)");
        var back = PaintWire.Expand(wire, ReceivedPaint.MaxTexels) is { } expanded ? Entries(expanded) : new Dictionary<string, byte[]>();
        var original = Entries(zip);
        ctx.Check(back.Count == original.Count && original.All(e => back.TryGetValue(e.Key, out var b) && b.AsSpan().SequenceEqual(e.Value)),
            $"each picture comes back the PNG bytes it left as");
        // A lossless header claiming 16384 x 16384, the largest VP8L names, and nothing behind it.
        var forged = new byte[30];
        "RIFF"u8.CopyTo(forged);
        "WEBPVP8L"u8.CopyTo(forged.AsSpan(8));
        forged[20] = 0x2F;
        BitConverter.TryWriteBytes(forged.AsSpan(21), 0x0FFFFFFFu);
        var hostile = sent.ToDictionary(e => e.Key, e => e.Key.EndsWith(".webp", StringComparison.Ordinal) ? forged : e.Value);
        ctx.Check(PaintWire.Expand(Zip(hostile), ReceivedPaint.MaxTexels) == null, $"a WebP declaring a huge picture is refused");

        static Dictionary<string, byte[]> Entries(byte[] bytes)
        {
            using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(bytes, writable: false));
            return archive.Entries.ToDictionary(e => e.FullName, e =>
            {
                using var stream = e.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return copy.ToArray();
            });
        }

        static byte[] Zip(Dictionary<string, byte[]> files)
        {
            using var bytes = new MemoryStream();
            using (var archive = new System.IO.Compression.ZipArchive(bytes, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (name, content) in files)
                {
                    using var entry = archive.CreateEntry(name).Open();
                    entry.Write(content);
                }
            }
            return bytes.ToArray();
        }
    }

    private static void WithJobs(TestContext ctx, string suite, Action<SessionSpec, PatternLibrary, string> body)
    {
        var spec = NetCombatSuites.MatchSpec(ctx, out _);
        var ambient = NetCombatSuites.Ambient.Save();
        var (jobs, received) = (PaintJobs.Current, ReceivedPaint.Current);
        string folder = Path.Combine(ctx.ScratchDir, suite);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        var library = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        try
        {
            WriteJob(ctx.Planes, library, Path.Combine(folder, "jobs"));
            PaintJobs.Current = PaintJobs.Open(Path.Combine(folder, "jobs"), library.Skin);
            ctx.Check(PaintJobs.Current.Jobs.Count == 1, $"the made-up job loads ({PaintJobs.Current.Jobs.Count})");
            body(spec, library, folder);
        }
        finally
        {
            (PaintJobs.Current, ReceivedPaint.Current) = (jobs, received);
            ambient.Restore();
        }
    }

    private static void Arrives(TestContext ctx, SessionSpec spec, string folder)
    {
        if (Field.Launch(ctx, spec, folder, 3, shut: 2) is not { } field)
        {
            return;
        }

        try
        {
            string hash = field.Hashes[2];
            var (host, first) = (field.Ends[0].Session, field.Ends[1].Session);
            field.Step(120);
            ctx.Check(field.Ends.All(e => e.Session.StartHeld) && host.Wire.StartTally == (1, 3) && !field.Has(0, hash) && !field.Has(1, hash),
                $"[arrives] every machine is built and holds, the host counting in only the guest that has every job ({host.Wire.StartTally})");
            ctx.Check(WornJob(field, 0) == null && WornJob(field, 1) == null, $"[arrives] the second guest's plane stands in its stand-in on the other two");

            var messages = ctx.Data.Messages;
            string line = LoadScreens.WaitingText(messages, (1, 3));
            for (int m = 0; m < 3; m++)
            {
                Launcher.HoldLoadBoard(field.Boards[m], field.Ends[m].Session, messages, offerLeave: true);
                field.Boards[m].Chalk(10.0);
            }

            ctx.Check(field.Boards.All(b => b.Written == line), $"[arrives] each board writes the waiting line ('{string.Join("', '", field.Boards.Select(b => b.Written))}')");
            bool asked = NetStartSuites.Ask(field.Boards[0], host, messages) == LoadScreens.HostLeaveQuestion;
            field.Boards[0].Press(LoadKey.Back);
            ctx.Check(asked && Launcher.HoldLoadBoard(field.Boards[0], host, messages, offerLeave: true) == StartHoldFrame.Held,
                $"[arrives] Esc asks the host to call the start off, and a second one keeps the hold");

            field.Kept.Open();
            int steps = field.Step(600, field.Started);
            ctx.Check(field.Started() && host.Wire.StartGate?.Release == NetStartRelease.Everyone && WornJob(field, 0) == hash && WornJob(field, 1) == hash,
                $"[arrives] let through, the job is on that plane on both machines at the start, {N(steps * GameClock.FixedDt)} s later ({host.Wire.StartGate?.Release})");
            ctx.Check(Plane(field.Ends[0], 1).Presentation.Scheme?.PaintJob == field.Hashes[1] && Plane(field.Ends[1], 0).Presentation.Scheme?.PaintJob == field.Hashes[0],
                $"[arrives] and the two wear each other's");
        }
        finally
        {
            field.Close(ctx);
        }
    }

    private static void NeverArrives(TestContext ctx, SessionSpec spec, string folder)
    {
        if (Field.Launch(ctx, spec, folder, 3, shut: 0) is not { } field)
        {
            return;
        }

        try
        {
            string hash = field.Hashes[0];
            double seconds = field.Step(3000, field.Started) * GameClock.FixedDt;
            ctx.Check(field.Started() && seconds > NetPaintShare.StartWaitSeconds - 1.0 && seconds < NetPaintShare.StartWaitSeconds + 1.0,
                $"[never] all three start after the {NetPaintShare.StartWaitSeconds:0} s a machine waits ({N(seconds)} s)");
            var planes = new[] { Plane(field.Ends[1], 0), Plane(field.Ends[2], 0) };
            ctx.Check(planes.All(p => p.Presentation.Scheme is { PaintJob: null } s && string.Equals(s.Pattern, "FORTUNE", StringComparison.OrdinalIgnoreCase)),
                $"[never] the plane without its job flies in Fortune on both guests");

            var worn = planes.Select(p => (p.Presentation.Painter, Pictures: Worn(p.PlaneModel!))).ToArray();
            field.Kept.Open();
            field.Step(MaxSteps, () => field.Has(1, hash) && field.Has(2, hash));
            field.Step(60);
            Frames(field.Ends[2], 10, () => false);
            Frames(field.Ends[1], 10, () => false);
            ctx.Check(field.Has(1, hash) && field.Has(2, hash) && planes.Zip(worn).All(p => p.First.Presentation.Painter == p.Second.Painter && Worn(p.First.PlaneModel!).SetEquals(p.Second.Pictures)),
                $"[never] the job arrives in flight on both ({field.Has(1, hash)}, {field.Has(2, hash)}), and the flying plane keeps its paint");
            var next = field.SeatBuild(1, 0)!;
            ctx.Check(CustomPlaneBuild.PaintOn(next, StockAirframes.Node(next.Airframe)).PaintJob == hash, $"[never] a plane built now wears it");
        }
        finally
        {
            field.Close(ctx);
        }
    }

    private static void SourceLeaves(TestContext ctx, SessionSpec spec, string folder)
    {
        if (Field.Launch(ctx, spec, folder, 3, shut: 2) is not { } field)
        {
            return;
        }

        try
        {
            field.Step(60);
            bool held = field.Ends.All(e => e.Session.StartHeld);
            bool asked = NetStartSuites.Ask(field.Boards[2], field.Ends[2].Session, ctx.Data.Messages) == LoadScreens.GuestLeaveQuestion;
            field.Boards[2].Press(LoadKey.Accept);
            var left = Launcher.HoldLoadBoard(field.Boards[2], field.Ends[2].Session, ctx.Data.Messages, offerLeave: true);
            field.DropLast();
            int steps = field.Step(600, field.Started);
            ctx.Check(held && asked && left == StartHoldFrame.Left && steps < 30,
                $"[leaves] the guest whose job is missing leaves on Esc, and the other two start at once ({held}, {left}, {steps} steps)");
        }
        finally
        {
            field.Close(ctx);
        }
    }

    private static void NobodyWaits(TestContext ctx, SessionSpec spec, string folder)
    {
        if (Field.Launch(ctx, spec, folder, 2, shut: 1) is not { } field)
        {
            return;
        }

        try
        {
            int steps = field.Step(600, field.Started);
            ctx.Check(steps < 30 && !field.Has(0, field.Hashes[1]) && Plane(field.Ends[0], 1).Presentation.Scheme is { PaintJob: null },
                $"[hidden] with others' decals hidden a missing job holds nobody ({steps} steps)");
        }
        finally
        {
            field.Close(ctx);
        }
    }

    // The job the last of three planes wears on one machine.
    private static string? WornJob(Field field, int machine) => Plane(field.Ends[machine], 2).Presentation.Scheme?.PaintJob;

    private static void Flight(TestContext ctx, SessionSpec spec, PatternLibrary library, ReceivedPaint hostStore, ReceivedPaint guestStore)
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new System.Random(4216));
        var hostDoor = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[1]);
        var guestDoor = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[1]);
        NetCombatSuites.Ends? hostEnd = null;
        NetCombatSuites.Ends? guestEnd = null;
        try
        {
            // Two machines in one process: each door takes the store that stands when it opens.
            ReceivedPaint.Current = hostStore;
            hostDoor.OpenDogfightHost(1);
            ReceivedPaint.Current = guestStore;
            guestDoor.OpenJoin();
            StepDoors(12, hostDoor, guestDoor);
            if (hostDoor.Dogfight is not { } host || guestDoor.Dogfight is not { } guest)
            {
                ctx.Check(false, $"the guest joins the host's Dogfight ({guestDoor.Stage})");
                return;
            }

            host.Show();
            guest.Show();
            var hostPlane = Painted(NetCustomPlaneSuites.HostPlane());
            var guestPlane = Painted(NetCustomPlaneSuites.GuestPlane());
            var guestBuild = CustomPlaneWire.Build(guestPlane)!;
            ReceivedPaint.Current = hostStore;
            string hostHash = CustomPlaneWire.Build(hostPlane)!.PaintJob!;
            host.PickCustom(CustomPlaneWire.Build(hostPlane)!, default);
            guest.PickCustom(guestBuild, default);
            StepDoors(30, hostDoor, guestDoor);
            ctx.Check(!host.Rules.AllowPaint && guestBuild.PaintJob != null && guestBuild.PaintJob != hostHash && !hostStore.Has(guestBuild.PaintJob),
                $"a new lobby bars custom paint, and the guest's job stays with it");

            host.SetAllowCustomPaint(true);
            bool there = Until(() => hostStore.Has(guestBuild.PaintJob!) && guestStore.Has(hostHash));
            ctx.Check(there, $"with Allow Custom Paint checked each machine gets the other's job in the lobby");
            ctx.Check(guest.SetReady(true) && host.SetReady(true), $"both ends mark Ready ({guest.Refusal})");
            StepDoors(12, hostDoor, guestDoor);
            if (!there || hostDoor.BuildLaunch() is not { } hostLaunch)
            {
                ctx.Check(false, $"the host's door hands its wire out ({hostDoor.Stage})");
                return;
            }

            var planes = new[] { StockAirframes.Node(hostPlane.Airframe) };
            var own = host.SeatPlane(0)!;
            var (roster, fits) = SeatFields.VersusLaunchField(hostLaunch.Transport, planes, new LoadoutChoice?[] { null }, StockLoadouts.Load(), host.Rules);
            var builds = SeatFields.SeatBuildsFor(roster, new CustomPlaneDef?[] { own }, hostLaunch.Transport, host.Rules);
            var barred = SeatFields.SeatBuildsFor(roster, new CustomPlaneDef?[] { own }, hostLaunch.Transport, host.Rules with { AllowPaint = false });
            ctx.Check(builds[0]?.PaintJob == hostHash && builds[1]?.PaintJob == guestBuild.PaintJob && barred.All(b => b is { PaintJob: null, PaintPattern: CustomPlaneDef.StockPattern }),
                $"the launch names both jobs, and neither under rules that bar them");
            hostDoor.TellSeatFits(fits);
            hostDoor.TellSeatBuilds(builds);
            hostEnd = NetCombatSuites.Ends.Open(ctx, spec.WithSeatedAircraft(planes[0], own, null), hostLaunch.Transport, isHost: true, HostSeed, roster,
                seatBuild: s => SeatFields.SeatBuildFor(s, builds, null));
            for (int i = 0; i < OpenerSteps && !guestDoor.DogfightLaunchDue; i++)
            {
                hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
                StepDoors(1, hostDoor, guestDoor);
            }

            if (!guestDoor.DogfightLaunchDue || guestDoor.BuildLaunch() is not { } guestLaunch)
            {
                ctx.Check(false, $"the guest's door hears the host's opener");
                return;
            }

            // The host's job is kept from the guest's build, as if it were still on its way.
            var waiting = new ReceivedPaint(Path.Combine(ctx.ScratchDir, Jobs, "waiting"));
            ReceivedPaint.Current = waiting;
            CustomPlaneWire.Build(guestPlane);
            guestEnd = NetCombatSuites.Ends.Open(ctx, spec.WithSeatedAircraft(StockAirframes.Node(guest.Airframe), guest.SeatPlane(0), null),
                guestLaunch.Transport, isHost: false, HostSeed + 1, null, seatBuild: s => SeatFields.SeatBuildFor(s, null, guestDoor));
            if (!hostEnd.Built || !guestEnd.Built)
            {
                ctx.Check(false, $"both sessions build ({hostEnd.Built}, {guestEnd.Built})");
                return;
            }

            var guestOwn = Plane(guestEnd, 1);
            var guestOnHost = Plane(hostEnd, 1);
            var hostOwn = Plane(hostEnd, 0);
            var hostOnGuest = Plane(guestEnd, 0);
            ctx.Check(guestOwn.Presentation.Painter is { HasCopies: true } && hostOwn.Presentation.Painter is { HasCopies: true },
                $"each pilot's own plane wears its job from the first round, its surface copies too");
            string? hung = Hung(Worn(guestOnHost.PlaneModel!), BuiltIn(guestOwn.Presentation.Scheme!, guestPlane.Airframe));
            ctx.Check(hung is { Length: < 60 } && Worn(guestOwn.PlaneModel!).IsSubsetOf(Worn(guestOnHost.PlaneModel!)),
                $"the host builds the guest's plane in the same pictures");
            hung ??= "none";
            var colours = hostOwn.Presentation.Scheme!;
            ctx.Check(hostOnGuest.Presentation.Scheme is { PaintJob: null, } standIn && string.Equals(standIn.Pattern, "FORTUNE", StringComparison.OrdinalIgnoreCase) && standIn.Color1 == colours.Color1 && standIn.Color2 == colours.Color2
                      && standIn.Color3 == colours.Color3 && Hung(Worn(hostOnGuest.PlaneModel!), BuiltIn(standIn, hostPlane.Airframe)) == hung,
                $"without the host's job the guest sees that plane in the Fortune pattern, in the job's three colours");

            var meshes = Meshes(hostOnGuest.PlaneModel!).Select(m => m.Mesh).ToList();
            hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
            ReceivedPaint.Current = guestStore;
            long mark = Stopwatch.GetTimestamp();
            guestEnd.Session._PhysicsProcess(GameClock.FixedDt);
            ctx.Note($"paint: the guest puts the job on behind the load screen in a step of {N(Stopwatch.GetElapsedTime(mark).TotalMilliseconds)} ms");
            ctx.Check(guestEnd.Session.StartHeld && hostOnGuest.Presentation.Scheme?.PaintJob == hostHash && Hung(Worn(hostOnGuest.PlaneModel!), BuiltIn(hostOwn.Presentation.Scheme!, hostPlane.Airframe)) == hung,
                $"once it is there the plane takes the pictures a plane built in the job has, with the start still held");
            ctx.Check(Meshes(hostOnGuest.PlaneModel!).Select(m => m.Mesh).SequenceEqual(meshes), $"and no mesh of the built plane changed ({meshes.Count})");

            NetStartSuites.UntilStarted(hostEnd.Session, guestEnd.Session);
            ctx.Check(!hostEnd.Session.StartHeld && !guestEnd.Session.StartHeld, $"and both machines start");
            var context = new SettingContext(Det: true, Enhanced: false, Panes: 1);
            OthersDecalsSetting.Lookup.ResolveFrom(OthersDecalsSetting.Hide, null, context);
            try
            {
                var hidden = SeatFields.SeatBuildFor(0, null, guestDoor);
                ctx.Check(hidden is { PaintHash: null, PaintPattern: CustomPlaneDef.StockPattern } && SeatFields.SeatBuildFor(1, builds, null) is { PaintHash: null },
                    $"with others' decals hidden each machine builds the other's plane without its job");
            }
            finally
            {
                OthersDecalsSetting.Lookup.ResolveFrom(null, null, context);
            }
        }
        finally
        {
            guestEnd?.Close();
            hostEnd?.Close();
            guestDoor.Discard();
            hostDoor.Discard();
        }

        // The pictures of the same plane built in that paint from the start, with nothing held back for a late job.
        SortedSet<string> BuiltIn(PaintScheme scheme, int airframe)
        {
            using var textures = new TextureArchive(ctx.ChapterTextures(ctx.Chapter)!);
            var model = new PlaneBuilder(ctx.Planes, textures, spinningProps: true, scheme: scheme, patterns: library, cockpitInterior: true, dockingHook: true)
                .Build(StockAirframes.Node(airframe));
            var worn = Worn(model);
            model.Free();
            return worn;
        }

        bool Until(Func<bool> done)
        {
            for (int i = 0; i < MaxSteps && !done(); i++)
            {
                StepDoors(1, hostDoor, guestDoor);
                Thread.Sleep(1);
            }

            return done();
        }
    }

    // Both machines fly two painted seats under a host that bars custom paint. The launch goes through the same
    // calls as the launcher's, and a tap on each wire counts the paint messages that machine sends.
    private static void BarredFlight(TestContext ctx, SessionSpec spec, ReceivedPaint hostStore, ReceivedPaint guestStore)
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new System.Random(4217));
        var taps = mesh.Select(end => new PaintTap(end)).ToArray();
        var hostDoor = new NetPlayFeature((_, _, _) => taps[0], (_, _) => taps[1]) { LocalSeats = 2 };
        var guestDoor = new NetPlayFeature((_, _, _) => taps[0], (_, _) => taps[1]) { LocalSeats = 2 };
        NetCombatSuites.Ends? hostEnd = null;
        NetCombatSuites.Ends? guestEnd = null;
        try
        {
            ReceivedPaint.Current = hostStore;
            hostDoor.OpenDogfightHost(3);
            ReceivedPaint.Current = guestStore;
            guestDoor.OpenJoin();
            StepDoors(30, hostDoor, guestDoor);
            if (hostDoor.Dogfight is not { } host || guestDoor.Dogfight is not { } guest)
            {
                ctx.Check(false, $"[barred] the guest joins the host's Dogfight ({guestDoor.Stage})");
                return;
            }

            host.Show();
            guest.Show();
            StepDoors(30, hostDoor, guestDoor);
            guest.PickCustom(CustomPlaneWire.Build(Painted(NetCustomPlaneSuites.GuestPlane()))!, default);
            guest.PickCustom(CustomPlaneWire.Build(Painted(NetCustomPlaneSuites.SecondSeatPlane()))!, default, local: 1);
            ReceivedPaint.Current = hostStore;
            host.PickCustom(CustomPlaneWire.Build(Painted(NetCustomPlaneSuites.HostPlane()))!, default);
            host.PickCustom(CustomPlaneWire.Build(Painted(NetCustomPlaneSuites.HostSecondPlane()))!, default, local: 1);
            string?[] hashes = { host.SeatPick(0).Build?.PaintJob, host.SeatPick(1).Build?.PaintJob, guest.SeatPick(0).Build?.PaintJob, guest.SeatPick(1).Build?.PaintJob };
            StepDoors(30, hostDoor, guestDoor);
            bool ready = guest.SetReady(true) && host.SetReady(true);
            StepDoors(30, hostDoor, guestDoor);
            ctx.Check(!host.Rules.AllowPaint && ready && host.CanLaunch && hashes.OfType<string>().Distinct().Count() == 4,
                $"[barred] two seats on each machine pick planes in a job of their own and stand Ready under rules that bar paint");
            if (hostDoor.BuildLaunch() is not { } hostLaunch)
            {
                ctx.Check(false, $"[barred] the host's door hands its wire out ({hostDoor.Stage})");
                return;
            }

            var hostOwn = new[] { host.SeatPlane(0), host.SeatPlane(1) };
            var (roster, fits) = SeatFields.VersusLaunchField(hostLaunch.Transport, Nodes(hostOwn), new LoadoutChoice?[] { null, null },
                StockLoadouts.Load(), host.Rules, owners: host.SeatOwners);
            var builds = SeatFields.SeatBuildsFor(roster, hostOwn, hostLaunch.Transport, host.Rules);
            ctx.Check(builds.Length == 4 && builds.All(b => b is { PaintJob: null, PaintPattern: CustomPlaneDef.StockPattern }),
                $"[barred] the builds the host sends name no job for any of the four seats");
            hostDoor.TellSeatFits(fits);
            hostDoor.TellSeatBuilds(builds);
            hostEnd = NetCombatSuites.Ends.Open(ctx, TwoSeats(hostOwn), hostLaunch.Transport, isHost: true, HostSeed, roster,
                seatBuild: s => SeatFields.SeatBuildFor(s, builds, null));
            for (int i = 0; i < OpenerSteps && !guestDoor.DogfightLaunchDue; i++)
            {
                hostEnd.Session._PhysicsProcess(GameClock.FixedDt);
                StepDoors(1, hostDoor, guestDoor);
            }

            if (!guestDoor.DogfightLaunchDue || guestDoor.BuildLaunch() is not { } guestLaunch)
            {
                ctx.Check(false, $"[barred] the guest's door hears the host's opener");
                return;
            }

            ReceivedPaint.Current = guestStore;
            guestEnd = NetCombatSuites.Ends.Open(ctx, TwoSeats(new[] { guest.SeatPlane(0), guest.SeatPlane(1) }), guestLaunch.Transport, isHost: false,
                HostSeed + 1, null, seatBuild: s => SeatFields.SeatBuildFor(s, null, guestDoor));
            if (!hostEnd.Built || !guestEnd.Built)
            {
                ctx.Check(false, $"[barred] both sessions build ({hostEnd.Built}, {guestEnd.Built})");
                return;
            }

            int steps = NetStartSuites.UntilStarted(hostEnd.Session, guestEnd.Session);
            ctx.Check(steps < 30, $"[barred] both machines start without waiting for paint ({steps} steps)");
            Frames(hostEnd, 60, () => false);
            Frames(guestEnd, 60, () => false);
            for (int seat = 0; seat < 4; seat++)
            {
                var (here, there) = seat < 2 ? (hostEnd, guestEnd) : (guestEnd, hostEnd);
                var own = Plane(here, seat).Presentation;
                var other = Plane(there, seat).Presentation;
                ctx.Check(hashes[seat] != null && own.Scheme?.PaintJob == hashes[seat] && own.Painter is { HasCopies: true },
                    $"[barred] seat {seat} flies its own job on its own machine, surface copies too");
                ctx.Check(other.Scheme is { PaintJob: null } standIn && own.Scheme is { } worn && string.Equals(standIn.Pattern, "FORTUNE", StringComparison.OrdinalIgnoreCase)
                          && (standIn.Color1, standIn.Color2, standIn.Color3) == (worn.Color1, worn.Color2, worn.Color3) && other.Painter is not { HasCopies: true },
                    $"[barred] and the other machine builds seat {seat} in the Fortune pattern, in the job's three colours");
            }

            ctx.Check(taps.All(t => t.Paint == 0) && taps.All(t => t.All > 0) && !hashes[..2].Any(h => guestStore.Has(h!)) && !hashes[2..].Any(h => hostStore.Has(h!)),
                $"[barred] no paint message leaves either machine ({taps[0].Paint} of {taps[0].All}, {taps[1].Paint} of {taps[1].All})");
        }
        finally
        {
            guestEnd?.Close();
            hostEnd?.Close();
            guestDoor.Discard();
            hostDoor.Discard();
        }

        string[] Nodes(CustomPlaneDef?[] planes) => planes.Select(def => StockAirframes.Node(def!.Airframe)).ToArray();

        SessionSpec TwoSeats(CustomPlaneDef?[] planes) => SessionSpec.FromMenu(spec, spec.World.Chapter, Nodes(planes), MenuMode.Versus,
            loadouts: new LoadoutChoice?[] { null, null }, customPlanes: planes);
    }

    // What a flying plane draws beside the bare model in the same paint: what hangs on it. Null when a picture
    // of the bare model is missing. A skin left in the wrong paint shows as one more, so every plane must agree.
    private static string? Hung(SortedSet<string> flying, SortedSet<string> bare) =>
        bare.Count > 0 && bare.IsSubsetOf(flying) ? string.Join(",", flying.Except(bare)) : null;

    private static Flight.Rigs.FlightController Plane(NetCombatSuites.Ends end, int seat) => end.Session.SeatRigs[seat].Controller!;

    // How long each frame of one machine takes, sorted, until something holds.
    private static List<double> Frames(NetCombatSuites.Ends end, int most, Func<bool> done)
    {
        var took = new List<double>();
        while (took.Count < most && !done())
        {
            long mark = Stopwatch.GetTimestamp();
            end.Session._Process(GameClock.FixedDt);
            took.Add(Stopwatch.GetElapsedTime(mark).TotalMilliseconds);
            Thread.Sleep(1);
        }

        took.Sort();
        return took;
    }

    private static CustomPlaneDef Painted(CustomPlaneDef def)
    {
        (def.PaintPattern, def.PaintJob) = (CustomPlaneDef.StockPattern, Job);
        for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
        {
            def.SetPaintColour(slot, slot + 2);
        }

        return def;
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node model) => model.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>();

    // Every picture the model draws, by what it holds. A plane divided for a late job and one divided for the
    // job alone differ in surfaces, never in this set.
    private static SortedSet<string> Worn(Node model)
    {
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        var hashed = new Dictionary<ulong, string>();
        foreach (var mesh in Meshes(model).Select(m => m.Mesh).OfType<ArrayMesh>().Distinct())
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (mesh.SurfaceGetMaterial(s) is not ShaderMaterial material || material.GetShaderParameter("albedo_tex").As<Texture2D>() is not { } texture)
                {
                    continue;
                }

                if (!hashed.TryGetValue(texture.GetInstanceId(), out string? hash))
                {
                    hashed[texture.GetInstanceId()] = hash = Convert.ToHexString(SHA256.HashData(TextureUpload.ReadBack(texture).GetData()))[..12];
                }

                seen.Add(hash);
            }
        }

        return seen;
    }

    // Stripes over every skin of the four planes, and chequers on the first surface of each skin's own copy.
    private static void WriteJob(GameZ planes, PatternLibrary library, string folder)
    {
        var job = new PaintJob { Name = "Wire Stripes", Scale = 2 };
        foreach (int airframe in new[] { NetCustomPlaneSuites.HostPlane(), NetCustomPlaneSuites.GuestPlane(), NetCustomPlaneSuites.HostSecondPlane(), NetCustomPlaneSuites.SecondSeatPlane() }.Select(p => p.Airframe))
        {
            string node = StockAirframes.Node(airframe);
            var plane = job.Planes[node] = new PaintJobPlane();
            var surfaces = PlaneSurfaces.For(planes, planes.FindByName(node)!);
            foreach (string texture in surfaces.Textures)
            {
                string skin = PlanePainter.SkinNameFor(texture);
                if (library.Skin("FORTUNE", skin) is not { } bm || plane.Skins.ContainsKey(skin))
                {
                    continue;
                }

                var into = plane.Skins[skin] = new PaintJobSkin(bm.Width, bm.Height);
                into.Layers[PaintLayer.Paint] = Drawn(bm, (x, y) => (x + y + airframe) / 16 % 4 == 0 ? Colors.Gold : null);
                into.Surfaces[surfaces.Of(texture)!.Names[0]] = new SortedDictionary<PaintLayer, PaintImage>
                {
                    [PaintLayer.Paint] = Drawn(bm, (x, y) => ((x / 32) + (y / 32)) % 2 == 0 ? Colors.Red : Colors.White),
                };
            }
        }

        PaintJobFile.Save(job, Path.Combine(folder, Job));
    }

    private static PaintImage Drawn(PaintBitmap skin, Func<int, int, Color?> paint)
    {
        int width = skin.Width * 2, height = skin.Height * 2;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            if (paint(i % width, i / width) is { } colour)
            {
                (rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]) = ((byte)colour.R8, (byte)colour.G8, (byte)colour.B8, 255);
            }
        }

        return PaintImage.Edited(width, height, rgba)!;
    }

    private static void StepDoors(int steps, params NetPlayFeature[] doors)
    {
        for (int i = 0; i < steps; i++)
        {
            foreach (var door in doors)
            {
                door.Step(GameClock.FixedDt);
            }
        }
    }

    private static double At(double[] sorted, double share) => sorted.Length == 0 ? double.NaN : sorted[(int)((sorted.Length - 1) * share)];

    private static string N(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string Ms(double seconds) => N(seconds * 1000.0) + " ms";

    // One machine's end of the wire, counting the messages it sends and the ones of the five paint types. Shut,
    // it keeps back the parts of every job it sends.
    private sealed class PaintTap(INetTransport inner) : INetTransport
    {
        public int All { get; private set; }

        public int Paint { get; private set; }

        public List<(int Peer, byte[] Part, NetReliability Reliability, int Channel)>? Shut { get; set; }

        public int LocalPeer => inner.LocalPeer;

        public IReadOnlyList<int> Peers => inner.Peers;

        public void Bind(INetTransportListener listener) => inner.Bind(listener);

        public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0)
        {
            All++;
            if (NetMessage.TryReadHeader(payload, out var type, out _) && type is >= NetMessageType.PlanePaint and <= NetMessageType.PaintPart)
            {
                Paint++;
                if (type == NetMessageType.PaintPart && Shut is { } kept)
                {
                    kept.Add((peer, payload.ToArray(), reliability, channel));
                    return;
                }
            }

            inner.Send(peer, payload, reliability, channel);
        }

        public void Open()
        {
            foreach (var (peer, part, reliability, channel) in Shut!)
            {
                inner.Send(peer, part, reliability, channel);
            }

            Shut = null;
        }

        public void Disconnect(int peer) => inner.Disconnect(peer);

        public void Step(double dt) => inner.Step(dt);
    }

    // A lobby's machines from its doors to their built sessions, each with a paint store of its own. No part of
    // a job leaves one of them until its wire is opened.
    private sealed class Field
    {
        private readonly List<NetPlayFeature> _doors = new();
        private readonly List<ReceivedPaint> _stores = new();
        private readonly List<NetLobby> _wires = new();

        public List<NetCombatSuites.Ends> Ends { get; } = new();

        public List<LoadBoard> Boards { get; } = new();

        public List<string> Hashes { get; } = new();

        public PaintTap Kept { get; private set; } = null!;

        // Null when a machine does not get as far as its built session.
        public static Field? Launch(TestContext ctx, SessionSpec spec, string folder, int machines, int shut)
        {
            var mesh = LoopbackTransport.Mesh(machines, LoopbackConditions.Perfect, new System.Random(4218));
            for (int a = 1; a < machines; a++)
            {
                for (int b = a + 1; b < machines; b++)
                {
                    mesh[a].Disconnect(b);
                }
            }

            var field = new Field { Kept = new PaintTap(mesh[shut]) { Shut = new() } };
            var planes = new[] { NetCustomPlaneSuites.HostPlane(), NetCustomPlaneSuites.GuestPlane(), NetCustomPlaneSuites.SecondSeatPlane() }.Select(Painted).ToArray();
            for (int m = 0; m < machines; m++)
            {
                INetTransport end = m == shut ? field.Kept : mesh[m];
                field._stores.Add(new ReceivedPaint(Path.Combine(folder, $"machine{m}")));
                field._doors.Add(new NetPlayFeature((_, _, _) => end, (_, _) => end));
                ReceivedPaint.Current = field._stores[m];
                if (m == 0)
                {
                    field._doors[m].OpenDogfightHost(machines - 1);
                }
                else
                {
                    field._doors[m].OpenJoin();
                }
            }

            var doors = field._doors.ToArray();
            StepDoors(30, doors);
            if (doors.Any(d => d.Dogfight == null))
            {
                ctx.Check(false, $"every guest joins the host's Dogfight ({string.Join(", ", doors.Select(d => d.Stage))})");
                return field.Close(ctx);
            }

            var lobbies = doors.Select(d => d.Dogfight!).ToArray();
            foreach (var lobby in lobbies)
            {
                lobby.Show();
            }

            lobbies[0].SetAllowCustomPaint(true);
            StepDoors(30, doors);
            for (int m = machines - 1; m >= 0; m--)
            {
                ReceivedPaint.Current = field._stores[m];
                lobbies[m].PickCustom(CustomPlaneWire.Build(planes[m])!, default);
                field.Hashes.Insert(0, lobbies[m].SeatPick(0).Build!.PaintJob!);
            }

            // Until every job is where it can get to. A shut host passes none on, and a player who hides paint takes none.
            bool Spread() => field.Kept.Shut!.Count > 0 && (OthersDecalsSetting.Hidden || field._stores.Take(shut == 0 ? 1 : machines)
                .All(store => field.Hashes.Where((_, owner) => shut == 0 || owner != shut).All(store.Has)));
            for (int i = 0; i < MaxSteps && !Spread(); i++)
            {
                StepDoors(1, doors);
                Thread.Sleep(1);
            }

            bool ready = lobbies.Reverse().All(l => l.SetReady(true));
            StepDoors(30, doors);
            if (!ready || doors[0].BuildLaunch() is not { } hostLaunch)
            {
                ctx.Check(false, $"every machine stands Ready and the host launches with a job still on its way ({ready})");
                return field.Close(ctx);
            }

            var own = lobbies[0].SeatPlane(0)!;
            string node = StockAirframes.Node(planes[0].Airframe);
            var (roster, fits) = SeatFields.VersusLaunchField(hostLaunch.Transport, new[] { node }, new LoadoutChoice?[] { null }, StockLoadouts.Load(), lobbies[0].Rules);
            var builds = SeatFields.SeatBuildsFor(roster, new CustomPlaneDef?[] { own }, hostLaunch.Transport, lobbies[0].Rules);
            doors[0].TellSeatFits(fits);
            doors[0].TellSeatBuilds(builds);
            ReceivedPaint.Current = field._stores[0];
            field._wires.Add((NetLobby)hostLaunch.Transport);
            field.Ends.Add(NetCombatSuites.Ends.Open(ctx, spec.WithSeatedAircraft(node, own, null), hostLaunch.Transport, isHost: true, HostSeed, roster,
                seatBuild: s => SeatFields.SeatBuildFor(s, builds, null)));
            for (int m = 1; m < machines; m++)
            {
                for (int i = 0; i < OpenerSteps && !doors[m].DogfightLaunchDue; i++)
                {
                    field.Step(1);
                    StepDoors(1, doors[m..]);
                }

                if (!doors[m].DogfightLaunchDue || doors[m].BuildLaunch() is not { } launch)
                {
                    ctx.Check(false, $"guest {m}'s door hears the host's opener");
                    return field.Close(ctx);
                }

                var door = doors[m];
                ReceivedPaint.Current = field._stores[m];
                field._wires.Add((NetLobby)launch.Transport);
                field.Ends.Add(NetCombatSuites.Ends.Open(ctx, spec.WithSeatedAircraft(StockAirframes.Node(lobbies[m].Airframe), lobbies[m].SeatPlane(0), null),
                    launch.Transport, isHost: false, HostSeed + (ulong)m, null, seatBuild: s => SeatFields.SeatBuildFor(s, null, door)));
            }

            if (!field.Ends.All(e => e.Built))
            {
                ctx.Check(false, $"every session builds");
                return field.Close(ctx);
            }

            NetStartSuites.Stand(ctx, field.Boards, machines);
            return field;
        }

        public bool Has(int machine, string hash) => _stores[machine].Has(hash);

        public CustomPlaneDef? SeatBuild(int machine, int seat) => SeatFields.SeatBuildFor(seat, null, _doors[machine]);

        // Steps every built machine over its own store until something holds, and says how many steps that took.
        public int Step(int most, Func<bool>? until = null)
        {
            int steps = 0;
            for (; steps < most && until?.Invoke() != true; steps++)
            {
                for (int m = 0; m < Ends.Count; m++)
                {
                    ReceivedPaint.Current = _stores[m];
                    Ends[m].Session._PhysicsProcess(GameClock.FixedDt);
                }

                SpinWait.SpinUntil(() => !_wires.Any(w => w.Paint.Working), 10000);
            }

            return steps;
        }

        public bool Started() => Ends.All(e => !e.Session.StartHeld);

        // The last guest's link drops, as its launcher does on a Yes.
        public void DropLast()
        {
            int last = Ends.Count - 1;
            _wires[last].Disconnect(0);
            Ends[last].Close();
            Ends.RemoveAt(last);
        }

        public Field? Close(TestContext ctx)
        {
            foreach (var board in Boards)
            {
                ctx.Host.RemoveChild(board);
                board.QueueFree();
            }

            for (int m = Ends.Count - 1; m >= 0; m--)
            {
                Ends[m].Close();
            }

            foreach (var door in Enumerable.Reverse(_doors))
            {
                door.Discard();
            }

            return null;
        }
    }

    // A host in flight and its guest over one real socket, each with a paint store of its own.
    private sealed class Link : IDisposable
    {
        private readonly Stopwatch _clock;
        private readonly EnetTransport _host;
        private readonly ShapedTransport _guest;
        private readonly byte[] _bytes = new byte[24];

        public Link(TestContext ctx, Stopwatch clock, int index)
        {
            _clock = clock;
            int port = SuitePorts.At(SuitePorts.PaintPace) + index;
            _host = EnetTransport.Host(port, maxPeers: 4, bindAddress: "127.0.0.1");
            _guest = ShapedTransport.OnWallClock(EnetTransport.Join("127.0.0.1", port), new LoopbackConditions(0.04, 0.0, 0.0));
            Host = new NetLobby(_host) { HostRules = new LobbyPlaneRulesMessage(1, new NetPlaneRules(true, false, 0) { AllowPaint = true }) };
            Guest = new NetLobby(_guest);
            Host.Paint.Store = new ReceivedPaint(Path.Combine(ctx.ScratchDir, "net-paint-pace", $"host{index}"));
            Guest.Paint.Store = new ReceivedPaint(Path.Combine(ctx.ScratchDir, "net-paint-pace", $"guest{index}"));
            Game = new Arrivals(clock);
        }

        public NetLobby Host { get; }

        public NetLobby Guest { get; }

        public Arrivals Game { get; }

        public bool Open => Host.AllPeers.Count > 0 && Guest.AllPeers.Count > 0;

        public void Start()
        {
            Host.Tell(Host.AllPeers[0], Host.HostRules!.Value);
            Host.Bind(new Arrivals(_clock));
            Host.Paint.InFlight = true;
            Guest.Bind(Game);
        }

        public void Step(double dt)
        {
            Host.Step(dt);
            Guest.Step(dt);
        }

        public void Send(int index)
        {
            _bytes[0] = 0xFF;
            _bytes[1] = 0xFF;
            BitConverter.TryWriteBytes(_bytes.AsSpan(8), _clock.Elapsed.TotalSeconds);
            BitConverter.TryWriteBytes(_bytes.AsSpan(16), index);
            _bytes[4] = 1;
            Host.Send(Host.AllPeers[0], _bytes, NetReliability.Reliable, NetChannels.Events);
            _bytes[4] = 2;
            Host.Send(Host.AllPeers[0], _bytes, NetReliability.UnreliableSequenced, NetChannels.ForSeat(0));
        }

        public void Dispose()
        {
            _guest.Dispose();
            _host.Dispose();
        }
    }

    // The game's end of a flight: how long each payload took, by kind and number, and whether the events kept their order.
    private sealed class Arrivals(Stopwatch clock) : INetTransportListener
    {
        private readonly Dictionary<(byte Kind, int Index), double> _took = new();
        private int _last = -1;

        public bool InOrder { get; private set; } = true;

        public Dictionary<int, double> Of(byte kind) => _took.Where(t => t.Key.Kind == kind).ToDictionary(t => t.Key.Index, t => t.Value);

        public void OnPeerConnected(int peer)
        {
        }

        public void OnPeerDisconnected(int peer)
        {
        }

        public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload)
        {
            if (payload.Length != 24)
            {
                return;
            }

            int at = BitConverter.ToInt32(payload[16..]);
            _took[(payload[4], at)] = clock.Elapsed.TotalSeconds - BitConverter.ToDouble(payload[8..]);
            if (payload[4] == 1)
            {
                InOrder &= at > _last;
                _last = at;
            }
        }
    }
}
