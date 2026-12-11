using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Camera;

/// <summary>Opentrack's "UDP over network" output, read on a loopback port. One datagram is six
/// <c>double</c> values in the sender's byte order, with no header. They are x, y, z in centimetres,
/// then yaw, pitch and roll in degrees (opentrack <c>proto-udp/ftnoir_protocol_ftn.cpp</c>). Only yaw and
/// pitch are read, since the head is two angles. A poll drains the socket and keeps the newest
/// pose; a pose older than <see cref="StaleSeconds"/> reads as no tracker.</summary>
public sealed class OpentrackReceiver : IDisposable
{
    /// <summary>The one datagram length opentrack sends: six doubles.</summary>
    public const int DatagramBytes = 48;

    /// <summary>How long the last pose stands once packets stop, in wall seconds. Opentrack sends
    /// every frame of its own, so a quarter second is many missed packets.</summary>
    public const double StaleSeconds = 0.25;

    private static OpentrackReceiver? _shared;
    private static bool _bindFailed;

    private readonly UdpClient _client;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private (float Elevation, float Azimuth)? _last;
    private double _lastAt = double.NegativeInfinity;

    /// <summary>Binds 127.0.0.1 on <paramref name="port"/>; 0 takes any free port, which
    /// <see cref="Port"/> then names.</summary>
    public OpentrackReceiver(int port) =>
        _client = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));

    /// <summary>The port this receiver is bound to.</summary>
    public int Port => ((IPEndPoint)_client.Client.LocalEndPoint!).Port;

    /// <summary>One datagram as the head's (elevation, azimuth) in radians: pitch up is elevation
    /// up. Azimuth is positive left and opentrack's yaw positive right, so yaw is negated. Null
    /// for any length but <see cref="DatagramBytes"/>
    /// or a non-finite angle.</summary>
    public static (float Elevation, float Azimuth)? Parse(ReadOnlySpan<byte> datagram)
    {
        if (datagram.Length != DatagramBytes)
        {
            return null;
        }

        double yaw = BitConverter.ToDouble(datagram[24..]);
        double pitch = BitConverter.ToDouble(datagram[32..]);
        if (!double.IsFinite(yaw) || !double.IsFinite(pitch))
        {
            return null;
        }

        return (Mathf.DegToRad((float)pitch), -Mathf.DegToRad((float)yaw));
    }

    /// <summary>The cockpit head's tracked aim this frame. It is null while the option is off, the
    /// port could not be bound, or no pose is fresh. The socket opens on the first call with the
    /// option on and stays open for the run.</summary>
    // shortcut: one receiver per process, so every splitscreen seat reads one tracker; give it a
    // seat when a second tracker is asked for.
    public static (float Elevation, float Azimuth)? SharedAim()
    {
        if (!HeadTrackingSetting.Active || _bindFailed)
        {
            return null;
        }

        if (_shared == null)
        {
            int port = Config.GetInt(HeadTrackingSetting.PortKey, HeadTrackingSetting.DefaultPort);
            try
            {
                _shared = new OpentrackReceiver(port);
                Log.Info("flight", $"head tracking listening on 127.0.0.1:{port}");
            }
            catch (SocketException e)
            {
                _bindFailed = true;
                Log.Warn("flight", $"head tracking cannot bind 127.0.0.1:{port}: {e.Message}");
                return null;
            }
        }

        return _shared.Poll();
    }

    /// <summary>Drain every waiting datagram and answer the newest fresh pose, or null.</summary>
    public (float Elevation, float Azimuth)? Poll()
    {
        while (_client.Available > 0)
        {
            IPEndPoint? from = null;
            if (Parse(_client.Receive(ref from)) is { } pose)
            {
                _last = pose;
                _lastAt = _clock.Elapsed.TotalSeconds;
            }
        }

        return _clock.Elapsed.TotalSeconds - _lastAt <= StaleSeconds ? _last : null;
    }

    /// <inheritdoc/>
    public void Dispose() => _client.Dispose();
}
