using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Net;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// A player's own decal picture. Its pixels inflate only as an exact 256x256 RGBA8 decal. They cross
/// the wire in parts ahead of the build that wears them, and survive the plane's save. A host takes
/// them only under a guest's own seat bytes, and relays none unless its rules allow.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class CustomDecalTests
{
    private static readonly LoopbackConditions Clean = new(0.0, 0.0, 0.0);

    [Fact]
    public void PixelsInflateOnlyAsAnExactDecal()
    {
        var pixels = Picture(1);
        Assert.True(DecalPixels.TryInflate(DecalPixels.Deflate(pixels), out var back));
        Assert.Equal(pixels, back);

        // Short, long, cut off, garbage, empty and oversized inputs all refuse.
        Assert.False(DecalPixels.TryInflate(Deflated(new byte[DecalPixels.Bytes - 1]), out _));
        Assert.False(DecalPixels.TryInflate(Deflated(new byte[DecalPixels.Bytes + 1]), out _));
        var whole = DecalPixels.Deflate(pixels);
        Assert.False(DecalPixels.TryInflate(whole.AsSpan(0, whole.Length / 2), out _));
        Assert.False(DecalPixels.TryInflate(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, out _));
        Assert.False(DecalPixels.TryInflate(ReadOnlySpan<byte>.Empty, out _));
        Assert.False(DecalPixels.TryInflate(new byte[DecalPixels.MaxDeflated + 1], out _));

        // A bomb: a deflated run far past a decal's size stops at the cap and refuses.
        Assert.False(DecalPixels.TryInflate(Deflated(new byte[DecalPixels.Bytes * 64]), out _));

        // Noise does not compress, and still fits the cap and the wire's parts.
        var noise = new byte[DecalPixels.Bytes];
        new Random(5).NextBytes(noise);
        Assert.InRange(DecalPixels.Deflate(noise).Length, DecalPixels.Bytes, DecalPixels.MaxDeflated);
        Assert.True(PlaneDecalMessage.MaxParts * PlaneDecalMessage.ChunkBytes >= DecalPixels.MaxDeflated);
        Assert.Throws<ArgumentException>(() => DecalPixels.Deflate(new byte[16]));
    }

    [Fact]
    public void APictureCrossesInPartsThatRoundTripAndRefuseOutOfRange()
    {
        Assert.True(PlaneDecalMessage.MaxSize <= ushort.MaxValue);
        Assert.Equal(0x70, (int)NetMessageType.PlaneDecal);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.PlaneDecal));

        var noise = new byte[DecalPixels.Bytes];
        new Random(6).NextBytes(noise);
        var parts = PlaneDecalMessage.For(PlaneBuildMessage.Mine, 2, noise);
        Assert.Equal(5, parts.Count);
        var buffer = new byte[PlaneDecalMessage.MaxSize];
        foreach (var part in parts)
        {
            int written = part.Write(buffer);
            Assert.True(PlaneDecalMessage.TryRead(buffer.AsSpan(0, written), out var got));
            Assert.Equal((part.Seat, part.Slot, part.Part, part.Parts), (got.Seat, got.Slot, got.Part, got.Parts));
            Assert.Equal(part.Data, got.Data);
        }

        // ABLE-TO-FAIL CONTROL: a fourth slot, no parts and a part past the count are refused.
        foreach (var bad in new[]
        {
            new PlaneDecalMessage(1, 3, 0, 1, new byte[4]),
            new PlaneDecalMessage(1, 0, 1, 1, new byte[4]),
            new PlaneDecalMessage(1, 0, 0, PlaneDecalMessage.MaxParts + 1, new byte[4]),
        })
        {
            int written = bad.Write(buffer);
            Assert.False(PlaneDecalMessage.TryRead(buffer.AsSpan(0, written), out _));
        }
    }

    [Fact]
    public void TheInboxDressesABuildOnlyWithAWholePictureInOrder()
    {
        var pixels = Picture(2);
        var inbox = new NetDecalInbox();
        foreach (var part in PlaneDecalMessage.For(7, 1, pixels))
        {
            inbox.Take(3, part);
        }

        var build = new NetPlaneBuild();
        inbox.Dress(3, 7, build);
        Assert.Equal(pixels, build.CustomDecals[1]);
        Assert.Null(build.CustomDecals[0]);

        // Taken once: the next build under the seat wears none.
        var next = new NetPlaneBuild();
        inbox.Dress(3, 7, next);
        Assert.Null(next.CustomDecals[1]);

        // ABLE-TO-FAIL CONTROL: a part out of order drops the slot.
        var noise = new byte[DecalPixels.Bytes];
        new Random(8).NextBytes(noise);
        var parts = PlaneDecalMessage.For(7, 0, noise);
        inbox.Take(3, parts[0]);
        inbox.Take(3, parts[2]);
        inbox.Take(3, parts[1]);
        var dropped = new NetPlaneBuild();
        inbox.Dress(3, 7, dropped);
        Assert.Null(dropped.CustomDecals[0]);
    }

    [Fact]
    public void AHostTakesAGuestsPictureUnderItsOwnSeatByteAlone()
    {
        var mesh = LoopbackTransport.Mesh(2, Clean, new Random(11));
        var host = new NetLobby(mesh[0], mods: NetModSet.None);
        var guest = new NetLobby(mesh[1]);
        var pixels = Picture(3);
        var build = new NetPlaneBuild { Name = "Bee", Airframe = 2, Engine = 1 };
        build.CustomDecals[0] = pixels;
        guest.TellBuild(mesh[0].LocalPeer, PlaneBuildMessage.MineAt(0), build);
        Settle(host, guest);
        Assert.Equal(pixels, host.BuildAt(mesh[1].LocalPeer, 0)!.CustomDecals[0]);

        // ABLE-TO-FAIL CONTROL: parts under a launch seat's byte are a host's word, which no guest speaks.
        foreach (var part in PlaneDecalMessage.For(1, 0, pixels))
        {
            guest.Tell(mesh[0].LocalPeer, part);
        }

        guest.Tell(mesh[0].LocalPeer, new PlaneBuildMessage(PlaneBuildMessage.MineAt(1), build));
        Settle(host, guest);
        Assert.Null(host.BuildAt(mesh[1].LocalPeer, 1)!.CustomDecals[0]);
    }

    [Fact]
    public void ASavedPlaneKeepsItsPicturesAndAPlaneWithoutWritesNone()
    {
        var plane = new CustomPlaneDef { Name = "Bee", Airframe = 2, Engine = 1, NoseDecal = 30 };
        Assert.DoesNotContain("customDecals", CustomPlaneStore.Serialize(plane), StringComparison.Ordinal);

        var pixels = Picture(4);
        plane.CustomDecals[2] = pixels;
        string json = CustomPlaneStore.Serialize(plane);
        var back = CustomPlaneStore.Deserialize(json)!;
        Assert.Equal(pixels, back.CustomDecals[2]);
        Assert.Null(back.CustomDecals[0]);
        Assert.Equal(30, back.NoseDecal);
        Assert.Equal(json, CustomPlaneStore.Serialize(back));

        // The wire carries them both ways, and a changed picture is another build.
        var wired = CustomPlaneWire.Build(back)!;
        Assert.Same(back.CustomDecals[2], wired.CustomDecals[2]);
        Assert.Same(back.CustomDecals[2], CustomPlaneWire.Def(wired)!.CustomDecals[2]);
        Assert.NotEqual(wired, wired.Copy(decals: false));
        Assert.Equal(wired, wired.Copy());
    }

    [Fact]
    public void ThePlaneRulesCarryAllowCustomDecals()
    {
        var buffer = new byte[LobbyPlaneRulesMessage.Size];
        foreach (bool allow in new[] { true, false })
        {
            var sent = new LobbyPlaneRulesMessage(3, new NetPlaneRules(true, false, 0) { AllowDecals = allow });
            sent.Write(buffer);
            Assert.True(LobbyPlaneRulesMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        Assert.False(default(NetPlaneRules).AllowDecals);
    }

    [Fact]
    public void ALaunchRelaysPicturesOnlyUnderRulesThatAllowThem()
    {
        var mesh = LoopbackTransport.Mesh(1, Clean, new Random(12));
        var roster = new[] { new NetSeat { SeatIndex = 0, PeerId = mesh[0].LocalPeer, FlownHere = true } };
        var plane = new CustomPlaneDef { Name = "Bee", Airframe = 2, Engine = 1 };
        plane.CustomDecals[0] = Picture(5);
        var customs = new CustomPlaneDef?[] { plane };
        var allowed = CSVM.Launch.SeatFields.SeatBuildsFor(roster, customs, mesh[0], new NetPlaneRules(true, false, 0) { AllowDecals = true });
        Assert.NotNull(allowed[0]!.CustomDecals[0]);

        // ABLE-TO-FAIL CONTROL: the same seat under rules that leave decals off, and with no rules at all.
        Assert.Null(CSVM.Launch.SeatFields.SeatBuildsFor(roster, customs, mesh[0], new NetPlaneRules(true, false, 0))[0]!.CustomDecals[0]);
        Assert.Null(CSVM.Launch.SeatFields.SeatBuildsFor(roster, customs, mesh[0], null)[0]!.CustomDecals[0]);
    }

    private static byte[] Picture(int seed)
    {
        var pixels = new byte[DecalPixels.Bytes];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)((i / 1024) + seed);
        }

        return pixels;
    }

    private static byte[] Deflated(byte[] raw)
    {
        using var into = new MemoryStream();
        using (var deflate = new DeflateStream(into, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(raw);
        }

        return into.ToArray();
    }

    private static void Settle(NetLobby a, NetLobby b)
    {
        for (int i = 0; i < 8; i++)
        {
            a.Step(0.016);
            b.Step(0.016);
        }
    }
}
