using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Net;
using CSVM.Session.Campaign;
using CSVM.Utils;

namespace CSVM.UI.Menu;

/// <summary>
/// What a co-op host names to its guests about its boards: the board, the mission, the progress,
/// the hangar it offers and the debrief's result. Each hangar plane names its holding seat. It also
/// holds the film it shares. It builds each guest's flow, hangar words and player list of callsigns,
/// and sends one again only when it changed. The round of picks is the door's, so the door advances it on <see cref="Show"/>'s
/// answer and hands it to every send.
/// </summary>
public sealed class CoopHostFlow
{
    /// <summary>The most callsigns a host keeps leave for; giving one more drops the longest given.</summary>
    public const int MaxGuestsActing = 32;

    private readonly Dictionary<int, Told> _told = new();
    private CoopHangarMessage[] _hangar = Array.Empty<CoopHangarMessage>();
    private int[] _seatPlanes = Array.Empty<int>();
    private byte _seq;
    private byte _progress;
    private ushort _airframes;
    private bool _won;
    private int _objectives;
    private int _cash;

    // A career result's kills by player number, which replace the shared objectives per guest; null for a campaign's.
    private Dictionary<int, int>? _bySlot;

    // The last film's ordinal, which the next one counts on from.
    private byte _filmOrdinal;

    // The callsigns with a career host's leave, oldest given first, read from Options on the first ask.
    private List<string>? _acting;

    /// <summary>The board this co-op host last named to its guests.</summary>
    public NetCoopScreen Screen { get; private set; } = NetCoopScreen.Cabin;

    /// <summary>The film this co-op host shares with its guests right now, or null while none plays.
    /// </summary>
    public CoopFilmMessage? FilmShown { get; private set; }

    /// <summary>Where a career host's leave for each guest (<see cref="GuestActs"/>) is kept by callsign
    /// (<see cref="OptionsDef.NetGuestsActing"/>), so a returning player keeps it. Null keeps it for this run alone.</summary>
    public Func<OptionsStore>? Options { get; set; }

    internal byte MissionSeq => _seq;

    internal byte Progress => _progress;

    internal ushort Airframes => _airframes;

    private List<string> Acting => _acting ??= (Options?.Invoke().Load().NetGuestsActing ?? Array.Empty<string>()).TakeLast(MaxGuestsActing).ToList();

    /// <summary>The shared result a co-op host's debrief shows, named to every guest with the
    /// board. It says whether the mission was won, its objectives met as a mask, and its cash.
    /// </summary>
    public void ShowResult(bool won, int objectives, int cash)
    {
        _won = won;
        _objectives = objectives;
        _cash = cash;
        _bySlot = null;
    }

    /// <summary>A career host's sortie result (phase 6 C23): whether the primary was met and the fee, with each guest's kills
    /// by player number in <paramref name="killsBySlot"/>. Each guest's flow carries its own kills where a campaign's
    /// carries the objectives mask. A guest knows this because its host's flow names no mission.</summary>
    public void ShowCareerResult(bool met, int fee, IReadOnlyDictionary<int, int> killsBySlot)
    {
        ShowResult(met, 0, fee);
        _bySlot = new Dictionary<int, int>(killsBySlot);
    }

    /// <summary>The plane seat <paramref name="seat"/> flies as the host last settled every pick
    /// (<see cref="CoopPlanePool.Resolve"/>). An index into the hangar, or
    /// <see cref="CoopPlanePool.Stock"/> for a seat it names nothing for.</summary>
    public int PlaneOf(int seat) =>
        seat >= 0 && seat < _seatPlanes.Length && _seatPlanes[seat] < _hangar.Length ? _seatPlanes[seat] : CoopPlanePool.Stock;

    /// <summary>Whether a career host lets the guest who goes by <paramref name="name"/> press its Hangar, Market and Crew
    /// tabs, the refit included, as it does. That guest's flow carries it, and the host applies its requests only while it
    /// holds. A name never given leave, and a blank one, has none.</summary>
    public bool GuestActs(string name) => !string.IsNullOrWhiteSpace(name) && Acting.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Gives the guest who goes by <paramref name="name"/> leave, or takes it back, and saves the change to
    /// <see cref="Options"/>. A blank name is refused. Only the <see cref="MaxGuestsActing"/> latest given are kept.</summary>
    public void SetGuestActs(string name, bool acts)
    {
        if (string.IsNullOrWhiteSpace(name) || GuestActs(name) == acts)
        {
            return;
        }

        Acting.RemoveAll(n => string.Equals(n, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (acts)
        {
            Acting.Add(name.Trim());
            Acting.RemoveRange(0, Math.Max(0, Acting.Count - MaxGuestsActing));
        }

        if (Options?.Invoke() is { } store)
        {
            var saved = store.Load();
            saved.NetGuestsActing = Acting.ToArray();
            store.Save(saved);
        }
    }

    /// <summary>Hangar plane <paramref name="index"/> as the guests hear it, or null past the hangar.
    /// </summary>
    public CoopHangarMessage? HangarAt(int index) => index >= 0 && index < _hangar.Length ? _hangar[index] : null;

    // True when the change starts a new round of picks. A new mission does, as does a move onto a
    // board other than the briefing and flight check.
    internal bool Show(NetCoopScreen screen, int missionSeq, int progress, ushort airframes)
    {
        byte seq = (byte)Math.Clamp(missionSeq, 0, byte.MaxValue);
        bool picking = screen is NetCoopScreen.Briefing or NetCoopScreen.FlightCheck;
        bool wasPicking = Screen is NetCoopScreen.Briefing or NetCoopScreen.FlightCheck;
        bool newRound = seq != _seq || (screen != Screen && !(picking && wasPicking));
        Screen = screen;
        _seq = seq;
        _progress = (byte)Math.Clamp(progress, 0, byte.MaxValue);
        _airframes = airframes;
        return newRound;
    }

    // Takes the hangar in order with each plane's holder, and the plane each seat flies. Each word
    // is stamped with its own place and the hangar's size.
    internal void ShowHangar(IReadOnlyList<CoopHangarMessage> hangar, IReadOnlyList<int> seatPlanes)
    {
        int count = Math.Min(hangar.Count, byte.MaxValue);
        if (_hangar.Length != count)
        {
            _hangar = new CoopHangarMessage[count];
        }

        for (int at = 0; at < count; at++)
        {
            _hangar[at] = hangar[at] with { Index = (byte)at, Count = (byte)count };
        }

        _seatPlanes = new int[seatPlanes.Count];
        for (int seat = 0; seat < _seatPlanes.Length; seat++)
        {
            _seatPlanes[seat] = seatPlanes[seat];
        }
    }

    // Each guest's flow differs only in its own player number and its seat count; one goes out
    // whenever it changed. A guest's seats follow one another from its number. The hangar words and
    // the player list go first, so a guest opening its campaign on the flow already holds them. A guest's leave goes by the
    // callsign its door names for the peer, the one its requests are filtered by.
    internal void Send(NetLobby wire, IReadOnlyList<(int Peer, int Seats)> seated, int localPlayers, byte round,
        Func<int, int, bool> readyNow, IReadOnlyList<string> names, Func<int, string> callsign)
    {
        foreach (var (peer, _) in seated)
        {
            SendHangar(wire, peer);
        }

        SendNames(wire, seated, localPlayers, names);

        byte mask = 0;
        int slot = localPlayers;
        foreach (var (peer, seats) in seated)
        {
            for (int local = 0; local < seats; local++, slot++)
            {
                if (slot < CoopFlowMessage.ReadySlots && readyNow(peer, local))
                {
                    mask |= (byte)(1 << slot);
                }
            }
        }

        byte humans = (byte)Math.Min(slot, byte.MaxValue);
        slot = localPlayers;
        foreach (var (peer, seats) in seated)
        {
            var flow = new CoopFlowMessage(Screen, _seq, round, (byte)Math.Min(slot, byte.MaxValue), mask, humans,
                _progress, _won, _airframes, _bySlot is { } kills ? kills.GetValueOrDefault(slot) : _objectives, _cash, (byte)Math.Min(localPlayers, byte.MaxValue),
                (byte)Math.Clamp(seats - 1, 0, byte.MaxValue), GuestActs(callsign(peer)));
            slot += seats;
            var told = TellingTo(peer);
            if (told.Flow == flow)
            {
                continue;
            }

            wire.Tell(peer, flow);
            told.Flow = flow;
        }

        ForgetUnseated(seated);
    }

    // A wire handed back from a flight has lost what it was told, so every flow goes out again.
    internal void ClearSent() => _told.Clear();

    internal CoopFilmMessage StartFilm(NetCoopFilm film, int chapter)
    {
        _filmOrdinal = unchecked((byte)(_filmOrdinal + 1));
        var started = new CoopFilmMessage(_filmOrdinal, true, film, (byte)Math.Clamp(chapter, 0, byte.MaxValue));
        FilmShown = started;
        return started;
    }

    // The end of the film shown, or null while none is.
    internal CoopFilmMessage? EndFilm()
    {
        if (FilmShown is not { } film)
        {
            return null;
        }

        FilmShown = null;
        return film with { Playing = false };
    }

    // The film ordinal is kept, so the next film still counts on from the last.
    internal void Forget()
    {
        ClearSent();
        _hangar = Array.Empty<CoopHangarMessage>();
        _seatPlanes = Array.Empty<int>();
        Screen = NetCoopScreen.Cabin;
        _seq = 0;
        _progress = 0;
        _airframes = 0;
        _won = false;
        _objectives = 0;
        _cash = 0;
        _bySlot = null;
        FilmShown = null;
    }

    private static bool Seated(IReadOnlyList<(int Peer, int Seats)> seated, int peer)
    {
        foreach (var (each, _) in seated)
        {
            if (each == peer)
            {
                return true;
            }
        }

        return false;
    }

    private Told TellingTo(int peer)
    {
        if (!_told.TryGetValue(peer, out var told))
        {
            told = new Told();
            _told[peer] = told;
        }

        return told;
    }

    // A peer that left loses what it was told, so on a return it hears everything again.
    private void ForgetUnseated(IReadOnlyList<(int Peer, int Seats)> seated)
    {
        foreach (int peer in new List<int>(_told.Keys))
        {
            if (!Seated(seated, peer))
            {
                _told.Remove(peer);
            }
        }
    }

    // Every player's callsign rides the Dogfight lobby's player list, names alone: no Ready, no
    // airframe, round 0, the host's row marked. A build a patch older keeps it unread, since its
    // co-op guest stands no Dogfight lobby. Each guest's list marks its own first seat.
    private void SendNames(NetLobby wire, IReadOnlyList<(int Peer, int Seats)> seated, int localPlayers, IReadOnlyList<string> names)
    {
        var rows = new DogfightLobbySeat[Math.Min(names.Count, DogfightRosterMessage.MaxRows)];
        for (int slot = 0; slot < rows.Length; slot++)
        {
            rows[slot] = new DogfightLobbySeat(names[slot] ?? "", 0, false, slot == 0);
        }

        int first = localPlayers;
        foreach (var (peer, seats) in seated)
        {
            var list = new DogfightRosterMessage(0, (byte)Math.Min(first, byte.MaxValue), rows);
            first += seats;
            var told = TellingTo(peer);
            if (told.Names == list)
            {
                continue;
            }

            wire.Tell(peer, list);
            told.Names = list;
        }
    }

    // Every word this peer has not heard as it stands now.
    private void SendHangar(NetLobby wire, int peer)
    {
        var told = TellingTo(peer);
        if (told.Hangar is not { } hangar || hangar.Length != _hangar.Length)
        {
            hangar = new CoopHangarMessage[_hangar.Length];
            for (int at = 0; at < hangar.Length; at++)
            {
                hangar[at] = _hangar[at] with { Count = 0 };
            }

            told.Hangar = hangar;
        }

        for (int at = 0; at < _hangar.Length; at++)
        {
            if (hangar[at] != _hangar[at])
            {
                wire.Tell(peer, _hangar[at]);
                hangar[at] = _hangar[at];
            }
        }
    }

    // What one guest was last sent of each kind, so each goes out again only when it changed.
    private sealed class Told
    {
        public CoopFlowMessage? Flow { get; set; }

        public CoopHangarMessage[]? Hangar { get; set; }

        public DogfightRosterMessage? Names { get; set; }
    }
}
