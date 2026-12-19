using System;
using System.Net;
using System.Net.Sockets;
using CSVM.Flight.Camera;
using CSVM.Spec;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Opentrack's UDP datagram, the loopback receiver and the head's tracked aim.</summary>
[Trait("Tier", "Quick")]
public class OpentrackReceiverTests
{
    /// <summary>Yaw (negated) and pitch, the fourth and fifth doubles, become azimuth and elevation in
    /// radians; any other length, or a NaN, is no pose.</summary>
    [Fact]
    public void ADatagramBecomesTheHeadsTwoAngles()
    {
        var aim = OpentrackReceiver.Parse(Datagram(30d, 10d, 45d));
        Assert.NotNull(aim);
        Assert.Equal(Mathf.DegToRad(10f), aim!.Value.Elevation, 5);
        Assert.Equal(Mathf.DegToRad(-30f), aim.Value.Azimuth, 5);
        Assert.Null(OpentrackReceiver.Parse(new byte[47]));
        Assert.Null(OpentrackReceiver.Parse(new byte[49]));
        Assert.Null(OpentrackReceiver.Parse(Datagram(double.NaN, 0d)));
    }

    /// <summary>A datagram sent to the bound loopback port is the newest pose the poll answers,
    /// and a quiet socket that never heard one answers null.</summary>
    [Trait("Tier", "Release")]
    [Fact]
    public void ThePollAnswersTheNewestDatagramOnTheLoopbackPort()
    {
        using var receiver = new OpentrackReceiver(0);
        Assert.Null(receiver.Poll());
        using var sender = new UdpClient();
        var to = new IPEndPoint(IPAddress.Loopback, receiver.Port);
        sender.Send(Datagram(5d, 0d), OpentrackReceiver.DatagramBytes, to);
        sender.Send(Datagram(20d, 15d), OpentrackReceiver.DatagramBytes, to);
        (float Elevation, float Azimuth)? aim = null;
        for (int i = 0; i < 200 && (aim == null || aim.Value.Azimuth > Mathf.DegToRad(-19f)); i++)
        {
            System.Threading.Thread.Sleep(5);
            aim = receiver.Poll();
        }

        Assert.NotNull(aim);
        Assert.Equal(Mathf.DegToRad(-20f), aim!.Value.Azimuth, 5);
        Assert.Equal(Mathf.DegToRad(15f), aim.Value.Elevation, 5);
    }

    /// <summary>The tracked aim beats the look stick in snap and free-look, below level too. A held
    /// snap direction and padlock still win.</summary>
    [Fact]
    public void TheTrackedAimSetsTheTargetsUnderTheEnvelope()
    {
        var head = new HeadLook();
        var tracked = (Mathf.DegToRad(20f), Mathf.DegToRad(-40f));
        head.Step(1f / 60f, new HeadLookInput(0f, 0f, 0f, 0f, false, PadRight: 1f, Tracked: tracked));
        Assert.Equal(Mathf.DegToRad(20f), head.TargetElevation, 5);
        Assert.Equal(Mathf.DegToRad(-40f), head.TargetAzimuth, 5);

        head.Step(1f / 60f, new HeadLookInput(0f, 0f, 0f, 0f, false, Tracked: (Mathf.DegToRad(-30f), 0f)));
        Assert.Equal(Mathf.DegToRad(-30f), head.TargetElevation, 5);

        head.Step(1f / 60f, new HeadLookInput(1f, 0f, 0f, 0f, false, Tracked: tracked));
        Assert.Equal(-Mathf.Pi / 2f, head.TargetAzimuth, 5);

        head.Step(1f / 60f, new HeadLookInput(0f, 0f, 0f, 0f, false, SelectFreeLookMode: true, Tracked: tracked));
        Assert.Equal(LookMode.FreeLook, head.Mode);
        Assert.Equal(Mathf.DegToRad(-40f), head.TargetAzimuth, 5);

        head.TargetOffset = () => new Vector3(0f, 0f, 1f);
        head.Step(1f / 60f, new HeadLookInput(0f, 0f, 0f, 0f, false, TogglePadlock: true, Tracked: tracked));
        Assert.Equal(LookMode.Padlock, head.Mode);
        Assert.Equal(Mathf.Pi, Mathf.Abs(head.TargetAzimuth), 5);
    }

    /// <summary>The option is a registered word setting, off unless set, and its flag parses.</summary>
    [Fact]
    public void TheOptionIsARegisteredWordOffByDefault()
    {
        var lookup = HeadTrackingSetting.Lookup;
        Assert.Contains(lookup, WordSettings.All);
        Assert.Equal("headTracking", lookup.SavedField);
        Assert.Equal(HeadTrackingSetting.Off, lookup.Fallback(new SettingContext(false, false, 1)).Word);
        Assert.Equal(HeadTrackingSetting.On, SessionSpec.Parse(new[] { "--head-tracking=on" }).WordFlags[lookup]);
        Assert.Null(OpentrackReceiver.SharedAim());
    }

    private static byte[] Datagram(double yaw, double pitch, double roll = 0d)
    {
        var bytes = new byte[OpentrackReceiver.DatagramBytes];
        double[] pose = { 1d, 2d, 3d, yaw, pitch, roll };
        Buffer.BlockCopy(pose, 0, bytes, 0, bytes.Length);
        return bytes;
    }
}
