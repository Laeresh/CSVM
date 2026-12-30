using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Mech3.Paint;
using CSVM.Net;
using Xunit;

namespace CSVM.Tests;

/// <summary>Paint jobs between the machines of one lobby, over the loopback mesh with made-up jobs and scratch
/// caches. What crosses, how often and how fast, and that a hostile peer lands nothing.</summary>
[Trait("Tier", "Quick")]
[Collection("PaintJobs.Current")]
public class NetPaintShareTests
{
    private const string Plane = "player_test";
    private const string Wing = "tst_wing";
    private const double Dt = 1.0 / 60.0;

    [Fact]
    [Trait("Tier", "Release")]
    public void AJobCrossesOnceAndComesFromTheCacheTheNextTime()
    {
        string cache = TestData.TempDir();
        var first = new Field(2, cacheOfLast: cache);
        string hash = first.HostWears(Job(1));
        Assert.True(first.Until(() => first.Lobbies[1].Paint.Arrived == 1));
        Assert.Equal((1, PartsOf(first, 0, hash)), (first.Lobbies[1].Paint.Arrived, first.Lobbies[0].Paint.PartsSent));
        Assert.Equal(new[] { $"{hash}.zip" }, Directory.GetFiles(cache).Select(Path.GetFileName));

        var second = new Field(2, cacheOfLast: cache);
        Assert.Equal(hash, second.HostWears(Job(1)));
        Assert.True(second.Until(() => second.Stores[1].Has(hash)));
        second.Run(60);
        Assert.Equal((0, 0), (second.Lobbies[1].Paint.Arrived, second.Lobbies[0].Paint.PartsSent));
        Assert.Empty(PaintJobs.Current.Jobs);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void TwoPlayersWithOneJobCauseOneTransferToTheHostAndOneToEachOther()
    {
        var field = new Field(4);
        string hash = field.GuestWears(1, Job(2));
        Assert.Equal(hash, field.GuestWears(2, Job(2)));

        Assert.True(field.Until(() => field.Stores[0].Has(hash) && field.Stores[3].Has(hash)));
        field.Run(60);

        int parts = PartsOf(field, 1, hash);
        Assert.Equal(parts, field.Lobbies[1].Paint.PartsSent + field.Lobbies[2].Paint.PartsSent);
        Assert.Equal(parts, field.Lobbies[0].Paint.PartsSent);
        Assert.Equal((1, 0, 0, 1), (field.Lobbies[0].Paint.Arrived, field.Lobbies[1].Paint.Arrived, field.Lobbies[2].Paint.Arrived, field.Lobbies[3].Paint.Arrived));
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void WithTheRuleOffNothingCrossesAndTheBuildNamesNoJob()
    {
        var field = new Field(2, allow: false);
        string hash = field.GuestWears(1, Job(1));
        field.HostWears(Job(2));
        field.Run(240);
        Assert.Null(field.Lobbies[0].BuildAt(1, 0)!.PaintJob);
        Assert.False(field.Stores[0].Has(hash));
        Assert.Equal((0, 0), (field.Lobbies[0].Paint.PartsSent, field.Lobbies[1].Paint.PartsSent));

        // Able to fail: the same field under the rule carries both.
        field.Rule(true);
        field.GuestWears(1, Job(1));
        Assert.True(field.Until(() => field.Stores[0].Has(hash) && field.Lobbies[1].Paint.Arrived == 1));
    }

    // A build that knows no paint never says it wants any, so it must hear no message it would hold.
    [Fact]
    [Trait("Tier", "Release")]
    public void APeerThatNeverAskedHearsNothingOfPaint()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(5));
        var host = new NetLobby(mesh[0]) { HostRules = Rules(true) };
        Keep(host, new ReceivedPaint(TestData.TempDir()));
        var old = new Script(mesh[1]);
        string hash = host.Paint.Store.Own(Job(1), Plane);
        host.Paint.Wear(0, hash);
        host.TellBuild(1, 3, new NetPlaneBuild { PaintJob = hash });
        for (int i = 0; i < 120; i++)
        {
            host.Step(Dt);
            mesh[1].Step(Dt);
            Settle(host);
        }

        Assert.Contains(NetMessageType.PlaneBuild, old.Heard);
        Assert.DoesNotContain(old.Heard, t => t >= NetMessageType.PlanePaint);
    }

    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("damaged")]
    [InlineData("cut")]
    [InlineData("other")]
    [InlineData("rubbish")]
    [InlineData("heavy")]
    [InlineData("names")]
    public void AJobThatIsNotWhatItsHashNamesNeverLands(string how)
    {
        var good = Job(3);
        string hash = PaintJobFile.HashOf(PaintJobFile.Flown(good, Plane), Plane);
        byte[] zip = PaintJobFile.ToZip(PaintJobFile.Flown(good, Plane));
        switch (how)
        {
            case "damaged":
                zip[zip.Length / 2] ^= 0xFF;
                break;
            case "cut":
                zip = zip[..^40];
                break;
            case "other":
                zip = PaintJobFile.ToZip(PaintJobFile.Flown(Job(4), Plane));
                break;
            case "rubbish":
                new Random(1).NextBytes(zip);
                break;
            case "heavy":
                var heavy = new PaintJob { Name = "Heavy", Scale = 4 };
                heavy.Planes[Plane] = new PaintJobPlane();
                for (int i = 0; i < 3; i++)
                {
                    heavy.Planes[Plane].Skins[$"tst_{i}"] = new PaintJobSkin(1024, 1024);
                }

                (zip, hash) = (PaintJobFile.ToZip(heavy), PaintJobFile.HashOf(heavy, Plane));
                break;
            default:
                var escape = new PaintJob { Name = "Escape", Scale = 1 };
                escape.Planes[Plane] = new PaintJobPlane { Base = "../../other" };
                (zip, hash) = (PaintJobFile.ToZip(escape), PaintJobFile.HashOf(escape, Plane));
                break;
        }

        var (host, sender, step) = Hostile();
        sender.Names(hash);
        sender.Offers(hash, zip);
        step(() => sender.Asked >= PaintPartMessage.PartsOf(zip.Length));
        for (int i = 0; i < 200; i++)
        {
            step(null);
        }

        Assert.False(host.Paint.Store.Has(hash));
        Assert.Equal(0, host.Paint.Arrived);
        Assert.False(Directory.Exists(host.Paint.Store.Folder) && Directory.GetFiles(host.Paint.Store.Folder).Length > 0);

        // Not asked again, and the plane's stand-in paint is untouched.
        int asked = sender.Asked;
        sender.Offers(hash, zip);
        step(null);
        step(null);
        Assert.Equal(asked, sender.Asked);
        var scheme = host.Paint.Store.Wear(new PaintScheme { Pattern = "FORTUNE" }, hash, Plane);
        Assert.Null(scheme.SurfacePaint);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void AnOversizedOfferIsRefusedUnread_AndAPeerIsDroppedAfterThreeBadJobs()
    {
        var (host, sender, step) = Hostile();
        var offer = new byte[PaintOfferMessage.Size];
        string[] hashes = Enumerable.Range(0, 5).Select(i => new string((char)('a' + i), 64)).ToArray();
        sender.Names(hashes[0]);
        new PaintOfferMessage(hashes[0], ReceivedPaint.MaxBytes + 1).Write(offer);
        Assert.False(PaintOfferMessage.TryRead(offer, out _));
        sender.Send(offer);
        step(null);
        step(null);
        Assert.Equal(0, sender.Asked);

        foreach (string hash in hashes)
        {
            sender.Names(hash);
            sender.Offers(hash, new byte[100]);
            for (int i = 0; i < 60; i++)
            {
                step(null);
            }
        }

        Assert.Equal(NetPaintShare.MaxBad, sender.Asked);
        Assert.Equal(0, host.Paint.Arrived);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void WhatNobodyAskedForIsDropped()
    {
        var (host, sender, step) = Hostile();
        byte[] zip = PaintJobFile.ToZip(PaintJobFile.Flown(Job(3), Plane));
        string hash = PaintJobFile.HashOf(PaintJobFile.Flown(Job(3), Plane), Plane);

        // An offer for a job its seats do not wear, parts of it, and a request for a job never offered.
        sender.Offers(hash, zip);
        for (int part = 0; part < PaintPartMessage.PartsOf(zip.Length); part++)
        {
            sender.Part(hash, part);
        }

        sender.Tell(new PaintAskMessage(hash, 0));
        for (int i = 0; i < 60; i++)
        {
            step(null);
        }

        Assert.Equal((0, 0, 0), (sender.Asked, host.Paint.Arrived, host.Paint.PartsSent));
        Assert.False(host.Paint.Store.Has(hash));

        // Parts of the wrong length or out of turn are dropped in a transfer too, and it still ends well.
        sender.Names(hash);
        sender.Before = () =>
        {
            sender.Tell(new PaintPartMessage(hash, 0, new byte[7]));
            sender.Tell(new PaintPartMessage(hash, 900, new byte[PaintPartMessage.PartBytes]));
            sender.Tell(new PaintPartMessage(new string('b', 64), 0, new byte[PaintPartMessage.PartBytes]));
        };
        sender.Offers(hash, zip);
        step(() => host.Paint.Store.Has(hash));
        Assert.True(host.Paint.Store.Has(hash));
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void ASourceThatStallsIsLeftForAnotherWithTheSameJob()
    {
        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(6));
        var host = new NetLobby(mesh[0]) { HostRules = Rules(true) };
        Keep(host, new ReceivedPaint(TestData.TempDir()));
        var deaf = new Script(mesh[1]) { Silent = true };
        var good = new Script(mesh[2]);
        byte[] zip = PaintJobFile.ToZip(PaintJobFile.Flown(Job(3), Plane));
        string hash = PaintJobFile.HashOf(PaintJobFile.Flown(Job(3), Plane), Plane);
        deaf.Names(hash);
        deaf.Offers(hash, zip);
        Pump(() => deaf.Asked > 0, 600);
        good.Names(hash);
        good.Offers(hash, zip);
        for (int i = 0; i < 400 && !host.Paint.Store.Has(hash); i++)
        {
            Pump(null, 1, 0.25);
        }

        Pump(null, 2);
        Assert.True(host.Paint.Store.Has(hash));
        Assert.Equal(1, host.Paint.Arrived);

        void Pump(Func<bool>? until, int steps, double dt = Dt)
        {
            for (int i = 0; i < steps && until?.Invoke() != true; i++)
            {
                host.Step(dt);
                mesh[1].Step(dt);
                mesh[2].Step(dt);
                Settle(host);
            }
        }
    }

    // A dogfight in flight does not step the host's board, so the wire itself tells a newcomer the rules.
    [Fact]
    [Trait("Tier", "Release")]
    public void APlayerWhoJoinsInFlightGetsTheJobsBeingFlown_AtTheFlightRate()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(7));
        var late = new LateCarrier(mesh[0]);
        var host = new NetLobby(late) { HostRules = Rules(true) };
        Keep(host, new ReceivedPaint(TestData.TempDir()));
        string hash = host.Paint.Store.Own(Job(1, side: 256), Plane);
        host.Paint.Wear(0, hash);
        host.Bind(new Deaf());
        host.Paint.InFlight = true;
        var guest = new NetLobby(mesh[1]);
        Keep(guest, new ReceivedPaint(TestData.TempDir()));
        late.Arrive(1);
        Assert.Empty(host.Peers);

        int steps = 0;
        for (; steps < 6000 && !guest.Paint.Store.Has(hash); steps++)
        {
            host.Step(Dt);
            guest.Step(Dt);
            Settle(host, guest);
        }

        Assert.True(guest.Paint.Store.Has(hash));
        double bytes = host.Paint.Store.Find(hash).Result!.Length;
        double seconds = steps * Dt;
        Assert.True(bytes > 4 * NetPaintShare.FlightRate, $"only {bytes} bytes cross, too few to see a rate");
        Assert.True(bytes / seconds <= NetPaintShare.FlightRate, $"{bytes} bytes in {seconds} s");
        Assert.True(guest.Held == 0, "a paint message was held for the session");
    }

    // A lobby hands its carrier to the session long before the flight starts.
    [Fact]
    [Trait("Tier", "Release")]
    public void ABoundLobbySendsAtTheLobbyRateUntilTheFlightStarts()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(7));
        var host = new NetLobby(mesh[0]) { HostRules = Rules(true) };
        var guest = new NetLobby(mesh[1]);
        Keep(host, new ReceivedPaint(TestData.TempDir()));
        Keep(guest, new ReceivedPaint(TestData.TempDir()));
        host.Tell(1, Rules(true));
        string hash = host.Paint.Store.Own(Job(1, side: 256), Plane);
        host.Paint.Wear(0, hash);
        host.Bind(new Deaf());
        int steps = 0;
        for (; steps < 6000 && !guest.Paint.Store.Has(hash); steps++)
        {
            host.Step(Dt);
            guest.Step(Dt);
            Settle(host, guest);
        }

        double rate = host.Paint.Store.Find(hash).Result!.Length / (steps * Dt);
        Assert.True(guest.Paint.Store.Has(hash) && rate > 2 * NetPaintShare.FlightRate, $"{rate} bytes a second");
        host.Paint.InFlight = true;
        host.Unbind();
        Assert.False(host.Paint.InFlight);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void AStartWaitsOnlyForAJobThatCanStillCome()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(6));
        var host = new NetLobby(mesh[0]) { HostRules = Rules(true) };
        Keep(host, new ReceivedPaint(TestData.TempDir()));
        var sender = new Script(mesh[1]) { Silent = true };
        byte[] zip = PaintJobFile.ToZip(PaintJobFile.Flown(Job(3), Plane));
        string hash = PaintJobFile.HashOf(PaintJobFile.Flown(Job(3), Plane), Plane);
        Assert.False(host.Paint.Coming(hash));

        // Named by a guest's plane, then waited for in vain, then offered, then given up.
        sender.Names(hash);
        Run(5);
        Assert.True(host.Paint.Coming(hash));
        host.Paint.WaitedOut(hash);
        Assert.False(host.Paint.Coming(hash));
        sender.Offers(hash, zip);
        Run(5);
        Assert.True(host.Paint.Coming(hash) && sender.Asked > 0);
        Run(400, 0.25);
        Assert.False(host.Paint.Coming(hash));

        // A job that fails its check is none either, nor one under a rule that is off, nor one whose guest left.
        string bad = new('c', 64);
        sender.Silent = false;
        sender.Names(bad);
        Run(5);
        Assert.True(host.Paint.Coming(bad));
        host.HostRules = Rules(false);
        Assert.False(host.Paint.Coming(bad));
        host.HostRules = Rules(true);
        sender.Offers(bad, zip);
        Run(600);
        Assert.False(host.Paint.Store.Has(bad) || host.Paint.Coming(bad));
        string gone = new('d', 64);
        sender.Names(gone);
        Run(5);
        Assert.True(host.Paint.Coming(gone));
        mesh[1].Disconnect(0);
        Run(5);
        Assert.False(host.Paint.Coming(gone));

        void Run(int steps, double dt = Dt)
        {
            for (int i = 0; i < steps; i++)
            {
                host.Step(dt);
                mesh[1].Step(dt);
                Settle(host);
            }
        }
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void AGuestWaitsForItsHostsJobsOnlyWhileItTakesPaint()
    {
        var context = new Utils.SettingContext(Det: true, Enhanced: false, Panes: 1);
        var field = new Field(2);
        string hash = new('a', 64);
        Assert.True(field.Lobbies[1].Paint.Coming(hash));
        Utils.OthersDecalsSetting.Lookup.ResolveFrom(Utils.OthersDecalsSetting.Hide, null, context);
        try
        {
            Assert.False(field.Lobbies[1].Paint.Coming(hash));
        }
        finally
        {
            Utils.OthersDecalsSetting.Lookup.ResolveFrom(null, null, context);
        }

        field.Rule(false);
        Assert.False(field.Lobbies[1].Paint.Coming(hash));
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void AGuestTakesNoPaintWhileItsPlayerHidesIt()
    {
        var context = new Utils.SettingContext(Det: true, Enhanced: false, Panes: 1);
        var field = new Field(2);
        field.Run(4);
        Utils.OthersDecalsSetting.Lookup.ResolveFrom(Utils.OthersDecalsSetting.Hide, null, context);
        string hash;
        try
        {
            hash = field.HostWears(Job(1));
            field.Run(120);
            Assert.False(field.Stores[1].Has(hash));
            Assert.Equal(0, field.Lobbies[0].Paint.PartsSent);
        }
        finally
        {
            Utils.OthersDecalsSetting.Lookup.ResolveFrom(null, null, context);
        }

        Assert.True(field.Until(() => field.Stores[1].Has(hash)));
    }

    [Fact]
    public void TheCacheKeepsItsSizeAndDropsADamagedFile()
    {
        string folder = TestData.TempDir();
        var zips = Enumerable.Range(1, 4).Select(i =>
        {
            var flown = PaintJobFile.Flown(Job(i), Plane);
            return (Hash: PaintJobFile.HashOf(flown, Plane), Zip: PaintJobFile.ToZip(flown));
        }).ToList();
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "the player's");
        var store = new ReceivedPaint(folder) { Keep = zips[2].Zip.Length + zips[3].Zip.Length + 10 };
        for (int i = 0; i < zips.Count; i++)
        {
            Assert.True(store.Take(zips[i].Hash, zips[i].Zip).Result);
            File.SetLastWriteTimeUtc(Path.Combine(folder, zips[i].Hash + ".zip"), DateTime.UtcNow.AddMinutes(i - 10));
        }

        Assert.Equal(zips.Skip(2).Select(z => z.Hash + ".zip").Append("notes.txt").Order(), Directory.GetFiles(folder).Select(Path.GetFileName).Order());

        string damaged = Path.Combine(folder, zips[3].Hash + ".zip");
        File.WriteAllBytes(damaged, new byte[500]);
        var again = new ReceivedPaint(folder);
        Assert.Null(again.Find(zips[3].Hash).Result);
        Assert.False(File.Exists(damaged));
        Assert.NotNull(again.Find(zips[2].Hash).Result);
        Assert.True(again.Has(zips[2].Hash));

        // Memory keeps its size too, and the oldest goes.
        var small = new ReceivedPaint(folder) { KeepHeld = 10 };
        Assert.True(small.Take(zips[0].Hash, zips[0].Zip).Result && small.Take(zips[1].Hash, zips[1].Zip).Result);
        Assert.Equal((false, true), (small.Has(zips[0].Hash), small.Has(zips[1].Hash)));
    }

    [Fact]
    public void WhatLeavesTheMachineIsTheOnePlaneWithoutItsNamesAndSources()
    {
        var job = Job(1);
        job.Name = "Secret";
        job.Planes["player_other"] = new PaintJobPlane();
        var item = new PaintItem { Kind = "text", Image = PaintImage.Picture(3, 2, new byte[24]) };
        using var data = System.Text.Json.JsonDocument.Parse("""{ "text": "Secret" }""");
        item.Data = data.RootElement.Clone();
        item.Drawn.Add(new PaintPiece(Wing, null, Noise(9, 8)));
        job.Planes[Plane].Items.Add(item);

        var store = new ReceivedPaint(TestData.TempDir());
        string hash = store.Own(job, Plane);
        var sent = PaintJobFile.FromZip(store.Find(hash).Result!);

        Assert.Equal(new[] { Plane }, sent.Planes.Keys);
        Assert.NotEqual("Secret", sent.Name);
        var flown = Assert.Single(sent.Planes[Plane].Items);
        Assert.Equal((null, null, 1), (flown.Image, flown.Data, flown.Drawn.Count));
        Assert.Equal(hash, PaintJobFile.HashOf(sent, Plane));
        Assert.NotEqual(hash, PaintJobFile.HashOf(job, Plane));
    }

    [Fact]
    public void ABuildComparesItsPaintJob()
    {
        var plain = new NetPlaneBuild { Name = "One" };
        var painted = new NetPlaneBuild { Name = "One", PaintJob = new string('a', 64) };
        Assert.NotEqual(plain, painted);
        Assert.NotEqual(plain.GetHashCode(), painted.GetHashCode());
        Assert.Equal(painted, painted.Copy());
        Assert.Equal(plain, painted.Copy(paint: false));

        var into = new byte[LobbyPlaneRulesMessage.Size];
        foreach (bool allow in new[] { true, false })
        {
            var sent = new LobbyPlaneRulesMessage(3, new NetPlaneRules(true, false, 0) { AllowPaint = allow });
            sent.Write(into);
            Assert.True(LobbyPlaneRulesMessage.TryRead(into, out var read));
            Assert.Equal(sent, read);
        }

        Assert.False(default(NetPlaneRules).AllowPaint);
    }

    [Fact]
    public void EachMessageComesBackAndRefusesACutOrHostileOne()
    {
        string hash = string.Concat(Enumerable.Range(0, 32).Select(i => (i * 7).ToString("x2", System.Globalization.CultureInfo.InvariantCulture)[^2..]));
        Back(new PlanePaintMessage(253, hash));
        Back(new PaintWantedMessage(true));
        Back(new PaintOfferMessage(hash, ReceivedPaint.MaxBytes));
        Back(new PaintAskMessage(hash, PaintPartMessage.MaxParts - 1));
        var part = new PaintPartMessage(hash, 5, new byte[PaintPartMessage.PartBytes]);
        var into = new byte[PaintPartMessage.MaxSize + 1];
        int size = part.Write(into);
        Assert.True(PaintPartMessage.TryRead(into.AsSpan(0, size), out var read));
        Assert.Equal((hash, (ushort)5, PaintPartMessage.PartBytes), (read.Hash, read.Part, read.Data.Length));
        for (int cut = 0; cut < size; cut += 61)
        {
            Assert.False(PaintPartMessage.TryRead(into.AsSpan(0, cut), out _));
        }

        Assert.False(Reads<PaintAskMessage>(new PaintAskMessage(hash, PaintPartMessage.MaxParts)));
        Assert.False(Reads<PaintPartMessage>(new PaintPartMessage(hash, PaintPartMessage.MaxParts, new byte[4])));
        Assert.False(Reads<PaintPartMessage>(new PaintPartMessage(hash, 0, new byte[PaintPartMessage.PartBytes + 1])));
        Assert.False(Reads<PaintOfferMessage>(new PaintOfferMessage(hash, ReceivedPaint.MaxBytes + 1)));

        static bool Reads<T>(T message)
            where T : struct, INetMessage<T>
        {
            var bytes = new byte[PaintPartMessage.MaxSize + 1];
            return T.TryRead(bytes.AsSpan(0, message.Write(bytes)), out _);
        }

        static void Back<T>(T message)
            where T : struct, INetMessage<T>
        {
            var bytes = new byte[128];
            int written = message.Write(bytes);
            Assert.True(T.TryRead(bytes.AsSpan(0, written), out var same));
            Assert.Equal(message, same);
            for (int cut = 0; cut < written; cut++)
            {
                Assert.False(T.TryRead(bytes.AsSpan(0, cut), out _));
            }

            bytes[2]++;
            Assert.False(T.TryRead(bytes.AsSpan(0, written + 1), out _));
        }
    }

    // Waits for what the machines read, pack or check on other threads, so a step count means the same anywhere.
    private static void Settle(params NetLobby[] lobbies) => SpinWait.SpinUntil(() => !lobbies.Any(l => l.Paint.Working), 10000);

    // A lobby over its own cache. Its jobs cross unshrunk, since PaintWire.Shrink needs an engine; the net-paint-jobs suite covers that step.
    private static void Keep(NetLobby lobby, ReceivedPaint store) => (lobby.Paint.Store, lobby.Paint.Shrink) = (store, zip => zip);

    private static LobbyPlaneRulesMessage Rules(bool allow) => new(1, new NetPlaneRules(true, false, 0) { AllowPaint = allow });

    private static int PartsOf(Field field, int machine, string hash) =>
        PaintPartMessage.PartsOf(field.Stores[machine].Find(hash).Result!.Length);

    private static PaintJob Job(int seed, int side = 64)
    {
        var job = new PaintJob { Name = "Made up", Scale = 4 };
        job.Planes[Plane] = new PaintJobPlane();
        var skin = job.Planes[Plane].Skins[Wing] = new PaintJobSkin(side, side);
        skin.Layers[PaintLayer.Paint] = Noise(seed, side * 4);
        return job;
    }

    private static PaintImage Noise(int seed, int side)
    {
        var rgba = new byte[side * side * 4];
        new Random(seed).NextBytes(rgba);
        return PaintImage.Picture(side, side, rgba);
    }

    // A host over a guest that speaks raw messages, and one step of both, or steps until something holds.
    private static (NetLobby Host, Script Sender, Action<Func<bool>?> Step) Hostile()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(9));
        var host = new NetLobby(mesh[0]) { HostRules = Rules(true) };
        Keep(host, new ReceivedPaint(Path.Combine(TestData.TempDir(), "cache")));
        var sender = new Script(mesh[1]);
        return (host, sender, until =>
        {
            for (int i = 0; i < (until == null ? 1 : 2000) && until?.Invoke() != true; i++)
            {
                host.Step(Dt);
                mesh[1].Step(Dt);
                Settle(host);
            }
        });
    }

    // A host and its guests, each with a cache of its own.
    private sealed class Field
    {
        public Field(int machines, bool allow = true, string? cacheOfLast = null)
        {
            Lobbies = LoopbackTransport.Mesh(machines, LoopbackConditions.Perfect, new Random(3)).Select(end => new NetLobby(end)).ToList();
            Stores = Lobbies.Select((_, i) => new ReceivedPaint(i == machines - 1 && cacheOfLast != null ? cacheOfLast : TestData.TempDir())).ToList();
            for (int i = 0; i < machines; i++)
            {
                Keep(Lobbies[i], Stores[i]);
            }

            Rule(allow);
            Run(3);
        }

        public List<NetLobby> Lobbies { get; }

        public List<ReceivedPaint> Stores { get; }

        public void Rule(bool allow)
        {
            Lobbies[0].HostRules = Rules(allow);
            foreach (int peer in Lobbies[0].AllPeers)
            {
                Lobbies[0].Tell(peer, Rules(allow));
            }

            Run(3);
        }

        public string HostWears(PaintJob job)
        {
            string hash = Stores[0].Own(job, Plane);
            Lobbies[0].Paint.Wear(0, hash);
            return hash;
        }

        public string GuestWears(int guest, PaintJob job)
        {
            string hash = Stores[guest].Own(job, Plane);
            Lobbies[guest].TellBuild(0, PlaneBuildMessage.MineAt(0), new NetPlaneBuild { PaintJob = hash });
            Run(3);
            return hash;
        }

        public void Run(int steps) => Until(() => false, steps);

        public bool Until(Func<bool> done, int steps = 3000)
        {
            for (int i = 0; i < steps && !done(); i++)
            {
                Lobbies.ForEach(l => l.Step(Dt));
                Settle(Lobbies.ToArray());
            }

            return done();
        }
    }

    // A guest's raw end: it names, offers and answers with whatever bytes a test gives it.
    private sealed class Script : INetTransportListener
    {
        private readonly LoopbackTransport _end;
        private readonly Dictionary<string, byte[]> _zips = new();

        public Script(LoopbackTransport end)
        {
            _end = end;
            end.Bind(this);
        }

        public List<NetMessageType> Heard { get; } = new();

        public int Asked { get; private set; }

        public bool Silent { get; set; }

        public Action? Before { get; set; }

        public void Names(string hash)
        {
            Tell(new PlanePaintMessage(PlaneBuildMessage.MineAt(0), hash));
            Tell(new PlaneBuildMessage(PlaneBuildMessage.MineAt(0), new NetPlaneBuild()));
        }

        public void Offers(string hash, byte[] zip)
        {
            _zips[hash] = zip;
            Tell(new PaintOfferMessage(hash, zip.Length));
        }

        public void Part(string hash, int part)
        {
            int from = part * PaintPartMessage.PartBytes;
            Tell(new PaintPartMessage(hash, (ushort)part, _zips[hash][from..Math.Min(_zips[hash].Length, from + PaintPartMessage.PartBytes)]));
        }

        public void Tell<T>(T message)
            where T : struct, INetMessage<T>
        {
            var bytes = new byte[PaintPartMessage.MaxSize];
            Send(bytes[..message.Write(bytes)]);
        }

        public void Send(byte[] bytes) => _end.Send(0, bytes, NetReliability.Reliable);

        public void OnPeerConnected(int peer)
        {
        }

        public void OnPeerDisconnected(int peer)
        {
        }

        public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload)
        {
            NetMessage.TryReadHeader(payload, out var type, out _);
            Heard.Add(type);
            if (PaintAskMessage.TryRead(payload, out var ask))
            {
                Asked++;
                if (!Silent)
                {
                    Before?.Invoke();
                    Part(ask.Hash, ask.Part);
                }
            }
        }
    }

    // A host's carrier whose peers connect when the test says so.
    private sealed class LateCarrier : INetTransport, INetTransportListener
    {
        private readonly INetTransport _inner;
        private readonly List<int> _peers = new();
        private INetTransportListener? _listener;

        public LateCarrier(INetTransport inner)
        {
            _inner = inner;
            inner.Bind(this);
        }

        public int LocalPeer => _inner.LocalPeer;

        public IReadOnlyList<int> Peers => _peers;

        public void Arrive(int peer)
        {
            _peers.Add(peer);
            _listener!.OnPeerConnected(peer);
        }

        public void Bind(INetTransportListener listener) => _listener = listener;

        public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0) =>
            _inner.Send(peer, payload, reliability, channel);

        public void Disconnect(int peer) => _peers.Remove(peer);

        public void Step(double dt) => _inner.Step(dt);

        public void OnPeerConnected(int peer)
        {
        }

        public void OnPeerDisconnected(int peer)
        {
        }

        public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload) => _listener?.OnPayload(peer, channel, payload);
    }

    private sealed class Deaf : INetTransportListener
    {
        public void OnPeerConnected(int peer)
        {
        }

        public void OnPeerDisconnected(int peer)
        {
        }

        public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload)
        {
        }
    }
}
