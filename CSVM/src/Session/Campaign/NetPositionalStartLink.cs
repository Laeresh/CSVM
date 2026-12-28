using System;
using System.Collections.Generic;
using CSVM.Flight;
using CSVM.Flight.Camera;
using CSVM.Mech3.Anim;
using CSVM.Net;
using CSVM.Session.World;
using CSVM.Utils;

namespace CSVM.Session.Campaign;

/// <summary>
/// The positional starts over the wire. The host's landing trigger, ladder switch and mission-code
/// range gates read every seat, its own panes and each guest's copy. Each row start, holder change
/// and gate verdict goes out as a reliable <see cref="PositionalStartMessage"/>. A guest's trigger,
/// switch and those gates replicate the named seat's row, the host's holder and the host's verdict.
/// A guest still offers the auto-land prompt to its own humans and tells the host when their button
/// is held. A guest derives what a start then plays from its own playback
/// (<c>docs/org/multiplayer-messages.md</c>).
/// </summary>
internal sealed class NetPositionalStartLink
{
    private readonly NetSession _net;
    private readonly Func<IReadOnlyList<PlayerRig>> _seats;
    private readonly LandingApproachRuntime? _landings;
    // A guest's own seats whose held button the host was last told about.
    private readonly HashSet<int> _told = new();
    // A guest's copy of the host's gate verdicts by name hash. Each holds the last verdict sent,
    // whether a pass arrived that this end's gate has not read yet, and the seat that pass named. It
    // also counts the passes that opened the gate.
    private readonly Dictionary<int, (bool Passed, bool Unread, int? Seat, int Opens)> _gates = new();

    private NetPositionalStartLink(NetSession net, Func<IReadOnlyList<PlayerRig>> seats,
        LandingApproachRuntime? landings)
    {
        _net = net;
        _seats = seats;
        _landings = landings;
    }

    /// <summary>Row starts a guest replayed and a host's link sent, for a suite and the log.</summary>
    internal int RowStarts { get; private set; }

    /// <summary>Row starts a guest could not replay because its world never bound the row.</summary>
    internal int RowsRefused { get; private set; }

    /// <summary>Range gate verdicts a host's link sent and a guest's took, for a suite and the
    /// log.</summary>
    internal int GateVerdicts { get; private set; }

    /// <summary>Wires the runtimes to <paramref name="net"/>. <paramref name="seats"/> is the
    /// whole field in seat order, read live because a swap rebuilds a seat's controller. The host
    /// decides the mission-code range gates of <paramref name="world"/>.</summary>
    internal static NetPositionalStartLink Open(NetSession net, Func<IReadOnlyList<PlayerRig>> seats,
        LandingApproachRuntime? landings, LadderSwitchRuntime? ladder, AnimRuntime? world = null)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(seats);
        var link = new NetPositionalStartLink(net, seats, landings);
        if (net.IsHost)
        {
            link.Publish(ladder, world);
        }
        else
        {
            link.Follow(ladder, world);
        }

        return link;
    }

    /// <summary>A guest's half of the auto-land: each own seat's held button, sent when it changes.
    /// Run after the trigger's tick. Nothing on the host.</summary>
    internal void Step()
    {
        if (_net.IsHost || _landings is not { Replicated: true } landings)
        {
            return;
        }

        foreach (var rig in _seats())
        {
            if (rig.Controller is not { RemoteOwned: false })
            {
                continue;
            }

            bool held = landings.Pressing(rig.Index);
            if (held != _told.Contains(rig.Index))
            {
                _ = held ? _told.Add(rig.Index) : _told.Remove(rig.Index);
                _net.Send(_net.HostPeer, new PositionalStartMessage(
                    NetPositionalStart.AutoLandHeld, (byte)rig.Index, 0, held));
            }
        }
    }

    private void Publish(LadderSwitchRuntime? ladder, AnimRuntime? world)
    {
        if (world != null)
        {
            world.RangeGates.Decided = (gate, passed, seat) =>
            {
                GateVerdicts++;
                _net.Broadcast(new PositionalStartMessage(NetPositionalStart.RangeGate,
                    seat is { } owner ? (byte)owner : NetMessage.NoSeat, NetWorldLink.NameKey(gate), passed));
            };
        }

        if (_landings != null)
        {
            _landings.Started += (row, by) =>
            {
                RowStarts++;
                _net.Broadcast(new PositionalStartMessage(
                    NetPositionalStart.LandingRow, (byte)by.Index, row, false));
            };
        }

        if (ladder != null)
        {
            ladder.HolderChanged += holder => _net.Broadcast(new PositionalStartMessage(
                NetPositionalStart.LadderHolder, holder != null ? (byte)holder.Index : NetMessage.NoSeat, 0, false));
        }

        // ⚠ Only the seat's own machine speaks for its button. A relayed or forged seat would
        // otherwise start a row for a human who never pressed.
        _net.RequireSeatOwner<PositionalStartMessage>(message => message.Seat);
        _net.On<PositionalStartMessage>((_, message) =>
        {
            if (message.Kind == NetPositionalStart.AutoLandHeld && SeatRig(message.Seat)?.Controller is { RemoteOwned: true } copy)
            {
                copy.RemoteAutoLand = message.Held;
            }
        });
    }

    private void Follow(LadderSwitchRuntime? ladder, AnimRuntime? world)
    {
        _landings?.Replicate();
        ladder?.Replicate();
        if (world != null)
        {
            world.RangeGates.HostVerdict = HostVerdict;
            world.RangeGates.HostSeat = gate =>
                _gates.TryGetValue(NetWorldLink.NameKey(gate), out var verdict) ? verdict.Seat : null;
            world.RangeGates.HostOpenings = gate =>
                _gates.TryGetValue(NetWorldLink.NameKey(gate), out var verdict) ? verdict.Opens : 0;
        }

        _net.On<PositionalStartMessage>((_, message) =>
        {
            switch (message.Kind)
            {
                case NetPositionalStart.RangeGate:
                    _gates.TryGetValue(message.Row, out var was);
                    // A withdrawal keeps the seat its pass named, which an unread pass still needs.
                    int? seat = message.Held ? (message.Seat == NetMessage.NoSeat ? null : message.Seat) : was.Seat;
                    bool opens = message.Held && !was.Passed;
                    _gates[message.Row] = (message.Held, was.Unread || opens, seat, was.Opens + (opens ? 1 : 0));
                    GateVerdicts++;
                    break;
                case NetPositionalStart.LandingRow when _landings != null && SeatRig(message.Seat) is { } by:
                    if (_landings.StartRow(message.Row, by))
                    {
                        RowStarts++;
                    }
                    else
                    {
                        RowsRefused++;
                        Log.Warn("world", $"net landings: the host started row {message.Row} for seat {message.Seat}, which this world never bound");
                    }

                    break;
                case NetPositionalStart.LadderHolder when ladder != null:
                    ladder.TakeHolder(message.Seat == NetMessage.NoSeat ? null : SeatRig(message.Seat));
                    break;
            }
        });
    }

    // A guest's gate reads the host's last verdict. ⚠ Do not drop the unread pass: a gate polled less
    // often than the host passed and left it would otherwise never open here.
    private bool HostVerdict(string gate)
    {
        int key = NetWorldLink.NameKey(gate);
        if (!_gates.TryGetValue(key, out var verdict))
        {
            return false;
        }

        if (verdict.Unread)
        {
            _gates[key] = verdict with { Unread = false };
        }

        return verdict.Passed || verdict.Unread;
    }

    private PlayerRig? SeatRig(int seat)
    {
        foreach (var rig in _seats())
        {
            if (rig.Index == seat)
            {
                return rig;
            }
        }

        return null;
    }
}
