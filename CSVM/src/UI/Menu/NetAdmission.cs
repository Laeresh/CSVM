using System;
using System.Collections.Generic;
using CSVM.Net;

namespace CSVM.UI.Menu;

/// <summary>
/// Who a host seats. It refuses a guest of another version, and one the lobby turned away for a
/// wrong password, a boot or the player cap. Each is told why and hung up on after a grace.
/// It seats guests in arrival order and grants each further seats from the room the first seats
/// leave. The door hands it the wire, its own seat count and the cap on every call.
/// </summary>
public sealed class NetAdmission
{
    /// <summary>How long a refused guest has to hang up on its own after the full notice, before
    /// the host hangs up on it.</summary>
    public const double RefuseGraceSeconds = 1.0;

    private readonly List<int> _admitted = new();
    private readonly Dictionary<int, int> _granted = new();
    private readonly List<(int Peer, double Waited)> _refused = new();

    // The guests a host seated, in arrival order.
    internal IReadOnlyList<int> Admitted => _admitted;

    // How many of its joined seats the host flies, as the last admission granted them. A host
    // always flies its first, since it is the game.
    internal int HostSeats { get; private set; } = 1;

    internal bool Seated(int peer) => _admitted.Contains(peer);

    internal bool Refused(int peer)
    {
        foreach (var (refused, _) in _refused)
        {
            if (refused == peer)
            {
                return true;
            }
        }

        return false;
    }

    // How many seats this host gave a seated guest, 1 until its picks ask for more.
    internal int GrantedTo(int peer) => _granted.TryGetValue(peer, out int seats) ? seats : 1;

    // Removes a seated guest as the original's Boot does, its address banned by the lobby. False
    // for a peer that is not a seated guest.
    internal bool Boot(NetLobby lobby, int peer)
    {
        if (Refused(peer) || !Contains(lobby.AllPeers, peer))
        {
            return false;
        }

        lobby.Boot(peer);
        _admitted.Remove(peer);
        _granted.Remove(peer);
        RefuseTurnedAway(lobby);
        return true;
    }

    // Either kind of host seats guests in arrival order while the cap has a seat free, every seat a
    // guest was given counting. ⚠ Turn one past it away off every peer list at once, not at its
    // hang-up. A bind or a launch's field inside its grace reads the lists, and ENet's hang-up lands
    // a step later.
    internal void Admit(NetLobby lobby, int hostJoined, int cap)
    {
        var peers = lobby.AllPeers;
        _admitted.RemoveAll(peer => !Contains(peers, peer));
        // A pad a guest let go since the last grant frees its place now, for the host's waiting one.
        int guestSeats = 0;
        foreach (int peer in _admitted)
        {
            guestSeats += Math.Min(GrantedTo(peer), lobby.SeatsWanted(peer));
        }

        // ⚠ Never give a host seat out of a seat a guest was granted, first or further. A seat
        // already in the lobby is never taken back, so a full lobby's launch stays at the cap.
        HostSeats = Math.Min(hostJoined, Math.Max(Math.Max(1, HostSeats), cap - guestSeats));
        int seats = Math.Max(0, cap - HostSeats);
        Grant(lobby, seats);
        int used = 0;
        foreach (int peer in _admitted)
        {
            used += GrantedTo(peer);
        }

        for (int i = 0; i < peers.Count; i++)
        {
            int peer = peers[i];
            if (_admitted.Contains(peer) || Refused(peer))
            {
                continue;
            }

            if (used < seats)
            {
                _admitted.Add(peer);
                _granted[peer] = 1;
                used++;
                continue;
            }

            lobby.TurnAway(peer, NetCloseReason.Full);
        }

        RefuseTurnedAway(lobby);
        Grant(lobby, seats);
    }

    // Either kind of door tells a guest of another version so. It is hung up on after the grace a
    // guest refused as full gets. The lobby has already left it off every peer list.
    internal void RefuseClashing(NetLobby lobby)
    {
        foreach (int peer in lobby.Clashing)
        {
            if (!Refused(peer))
            {
                lobby.Farewell(peer, NetCloseReason.VersionMismatch);
                _refused.Add((peer, 0.0));
            }
        }
    }

    // A peer the lobby turned away (booted, a wrong password, past the cap) is told why and hung up
    // on after the same grace.
    internal void RefuseTurnedAway(NetLobby lobby)
    {
        foreach (var (peer, why) in lobby.TurnedAway)
        {
            if (!Refused(peer))
            {
                lobby.Farewell(peer, why);
                _refused.Add((peer, 0.0));
            }
        }
    }

    // The clashing peers are off AllPeers, so what is still connected is asked of the carrier.
    internal void HangUpRefused(NetLobby lobby, double dt)
    {
        var connected = lobby.Inner.Peers;
        _refused.RemoveAll(refused => !Contains(connected, refused.Peer));
        for (int i = 0; i < _refused.Count; i++)
        {
            var (peer, waited) = _refused[i];
            if (double.IsPositiveInfinity(waited))
            {
                continue;
            }

            waited += dt;
            if (waited >= RefuseGraceSeconds)
            {
                // Kept on the list until the carrier reports it gone, so it is not seated meanwhile.
                waited = double.PositiveInfinity;
                lobby.Disconnect(peer);
            }

            _refused[i] = (peer, waited);
        }
    }

    // A guest refused as full has no seat in the match the session builds off the roster.
    internal void DisconnectRefused(NetLobby lobby)
    {
        foreach (var (peer, _) in _refused)
        {
            lobby.Disconnect(peer);
        }
    }

    internal void Clear()
    {
        HostSeats = 1;
        _admitted.Clear();
        _granted.Clear();
        _refused.Clear();
    }

    private static bool Contains(IReadOnlyList<int> peers, int peer)
    {
        for (int i = 0; i < peers.Count; i++)
        {
            if (peers[i] == peer)
            {
                return true;
            }
        }

        return false;
    }

    // Each seated guest keeps its first seat and the further ones it was granted and still asks for.
    // What is left goes to the picks still waiting, in arrival order. ⚠ Never take a guest's
    // seat, first or further, for another's added pad; a machine's later pad must not unseat a
    // player already flying. A guest cut short is told so.
    private void Grant(NetLobby lobby, int seats)
    {
        int free = seats - _admitted.Count;
        var kept = new Dictionary<int, int>();
        foreach (int peer in _admitted)
        {
            int extra = Math.Clamp(Math.Min(GrantedTo(peer), lobby.SeatsWanted(peer)) - 1, 0, Math.Max(0, free));
            kept[peer] = extra;
            free -= extra;
        }

        foreach (int peer in _admitted)
        {
            int extra = Math.Clamp(lobby.SeatsWanted(peer) - 1 - kept[peer], 0, Math.Max(0, free));
            _granted[peer] = 1 + kept[peer] + extra;
            free -= extra;
        }

        foreach (int peer in new List<int>(_granted.Keys))
        {
            if (!_admitted.Contains(peer))
            {
                _granted.Remove(peer);
            }
        }
    }
}
