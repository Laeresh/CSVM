using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.Net;

/// <summary>
/// Moves paint jobs between the machines of one <see cref="NetLobby"/>, under the host's
/// <see cref="NetPlaneRules.AllowPaint"/>. Each guest offers its own jobs to the host, and the host offers
/// every job being flown to each guest that wants paint. The receiver asks part by part, so a job
/// crosses each link once, whoever flies it.
/// ⚠ Every peer is a stranger. Nothing is taken that was not asked for, and each limit here bounds what one
/// peer can cost the others.
/// Protocol and limits: docs/org/multiplayer-messages.md.
/// </summary>
public sealed class NetPaintShare(NetLobby lobby)
{
    /// <summary>The parts asked for and not yet here, which bounds what waits in a link ahead of game messages.</summary>
    public const int Window = 8;

    /// <summary>The bytes a second one machine sends of paint, to all its peers together, until the flight starts.</summary>
    public const int LobbyRate = 512 * 1024;

    /// <summary><see cref="LobbyRate"/> while <see cref="InFlight"/>.</summary>
    public const int FlightRate = 64 * 1024;

    /// <summary>The seconds a machine whose world is built waits for the jobs its planes still lack.</summary>
    public const double StartWaitSeconds = 30.0; // TUNE

    /// <summary>The offers a guest keeps unanswered.</summary>
    public const int MaxOffers = 64;

    /// <summary>The bytes a host takes from one guest before it stops asking that guest.</summary>
    public const long MaxFromGuest = 64L << 20;

    /// <summary>The bytes a guest takes from its host before it stops asking.</summary>
    public const long MaxFromHost = 256L << 20;

    /// <summary>The refused jobs after which a peer is asked for no more.</summary>
    public const int MaxBad = 3;

    /// <summary>The seconds without a part after which the open parts are asked for again.</summary>
    public const double StallSeconds = 15.0;

    /// <summary>How many times that happens before the source is given up for that job.</summary>
    public const int MaxStalls = 3;

    // The slowest a guest may feed the host before another guest with the same job gets its turn. A host
    // in flight sends to all its guests at once, so a guest holds its host to no pace.
    private const double SlowestRate = 8 * 1024;

    private readonly Dictionary<(int Peer, byte Seat), string> _named = new();
    private readonly HashSet<int> _wants = new();
    private readonly HashSet<int> _ruled = new();

    // What this machine has or looks for: the packed job of each hash, null once memory and cache lack it.
    private readonly Dictionary<string, Task<byte[]?>> _ready = new(StringComparer.Ordinal);

    private readonly Dictionary<(int Peer, string Hash), long> _offered = new();
    private readonly Dictionary<int, Queue<PaintAskMessage>> _asks = new();

    private readonly Dictionary<(int Peer, string Hash), int> _offers = new();
    private readonly Dictionary<int, Download> _downloads = new();
    private readonly List<(int Peer, string Hash, Task<bool> Check)> _checks = new();
    private readonly HashSet<(int Peer, string Hash)> _refused = new();
    private readonly Dictionary<int, int> _bad = new();
    private readonly Dictionary<int, long> _taken = new();

    // The jobs a start waited for in vain. No later start waits for one again unless it is offered here.
    private readonly HashSet<string> _waitedOut = new(StringComparer.Ordinal);

    private readonly string?[] _own = new string?[CoopPickMessage.MaxLocal + 1];
    private double _tokens;
    private int _turn;
    private bool _told;

    /// <summary>Where jobs are kept, checked and read from.</summary>
    public ReceivedPaint Store { get; set; } = ReceivedPaint.Current;

    /// <summary>The jobs that arrived and passed their check.</summary>
    public int Arrived { get; private set; }

    /// <summary>The parts sent, to every peer together.</summary>
    public int PartsSent { get; private set; }

    /// <summary>Whether the bound session's flight has started, so its own messages need the line.</summary>
    public bool InFlight { get; set; }

    /// <summary>Whether the host's rules let paint cross.</summary>
    public bool Allowed => (lobby.HostRules ?? lobby.PlaneRules)?.Rules.AllowPaint == true;

    /// <summary>Packs a job for a link. Settable because <see cref="PaintWire.Shrink"/> needs a running engine, which a
    /// unit test has not.</summary>
    internal Func<byte[], byte[]> Shrink { get; set; } = PaintWire.Shrink;

    /// <summary>Whether a job is being looked up or checked on another thread, for a test to wait on.</summary>
    internal bool Working => _ready.Values.Any(t => !t.IsCompleted) || _checks.Any(c => !c.Check.IsCompleted);

    private bool Hosting => lobby.HostRules != null;

    // Whether this machine takes jobs. A host takes them for its guests even while its own player hides them.
    private bool Taking => Allowed && (Hosting || !OthersDecalsSetting.Hidden);

    /// <summary>Names the job this machine's seat <paramref name="local"/> wears, null for none. A guest's
    /// <see cref="NetLobby.TellBuild"/> does it; a host does it itself.</summary>
    public void Wear(int local, string? hash) => _own[local] = hash;

    /// <summary>Whether <paramref name="peer"/> is told which job a plane wears. A guest is only once it asked.</summary>
    public bool Tells(int peer) => Allowed && (!Hosting || _wants.Contains(peer));

    /// <summary>The job <paramref name="peer"/> named just before a build under <paramref name="seat"/>, taken out.</summary>
    public string? NameOf(int peer, byte seat) => _named.Remove((peer, seat), out string? hash) && Allowed ? hash : null;

    /// <summary>Whether a job not here yet can still arrive, as far as this machine knows. A guest is not told
    /// when its host gives a job up, or never gets it.</summary>
    public bool Coming(string hash)
    {
        if (!Taking || (_waitedOut.Contains(hash) && !_offers.Keys.Any(k => k.Hash == hash)))
        {
            return false;
        }

        var sources = Hosting ? lobby.AllPeers.Where(p => lobby.PaintOf(p).Contains(hash)) : new[] { lobby.RulesFrom };
        return _checks.Any(c => c.Hash == hash) || sources.Any(p => !Barred(p, hash));
    }

    /// <summary>A start has waited for that job long enough.</summary>
    public void WaitedOut(string hash) => _waitedOut.Add(hash);

    /// <summary>Takes a paint message. False only for a message of another type, so a damaged one stops here.</summary>
    public bool Take(int peer, ReadOnlySpan<byte> payload)
    {
        if (!NetMessage.TryReadHeader(payload, out var type, out _)
            || type is < NetMessageType.PlanePaint or > NetMessageType.PaintPart)
        {
            return false;
        }

        // A guest hears paint from its host alone.
        if (!Allowed || (!Hosting && peer != lobby.RulesFrom))
        {
            return true;
        }

        if (PlanePaintMessage.TryRead(payload, out var named))
        {
            if (!Hosting || PlaneBuildMessage.LocalOf(named.Seat) >= 0)
            {
                _named[(peer, named.Seat)] = named.Hash;
            }
        }
        else if (PaintWantedMessage.TryRead(payload, out var wanted) && Hosting)
        {
            if (wanted.Wanted)
            {
                _wants.Add(peer);
            }
            else
            {
                _wants.Remove(peer);
                StopSending(peer);
            }
        }
        else if (PaintOfferMessage.TryRead(payload, out var offer))
        {
            if (Taking && (Hosting ? lobby.PaintOf(peer).Contains(offer.Hash) : _offers.Count < MaxOffers))
            {
                _offers[(peer, offer.Hash)] = offer.Bytes;
            }
        }
        else if (PaintAskMessage.TryRead(payload, out var ask))
        {
            TakeAsk(peer, ask);
        }
        else if (PaintPartMessage.TryRead(payload, out var part))
        {
            TakePart(peer, part);
        }

        return true;
    }

    /// <summary>Forgets <paramref name="peer"/>, which left or was turned away.</summary>
    public void Forget(int peer)
    {
        foreach (var key in _named.Keys.Where(k => k.Peer == peer).ToList())
        {
            _named.Remove(key);
        }

        foreach (var key in _offers.Keys.Where(k => k.Peer == peer).ToList())
        {
            _offers.Remove(key);
        }

        _refused.RemoveWhere(k => k.Peer == peer);
        _wants.Remove(peer);
        _ruled.Remove(peer);
        _downloads.Remove(peer);
        _bad.Remove(peer);
        _taken.Remove(peer);
        StopSending(peer);
    }

    /// <summary>One step: says whether this machine wants paint, asks for what it lacks, and sends what was
    /// asked of it at the limited rate.</summary>
    public void Step(double dt)
    {
        if (Hosting)
        {
            TellLateComers();
        }
        else if (lobby.PlaneRules != null && Taking != _told)
        {
            _told = Taking;
            lobby.Tell(lobby.RulesFrom, new PaintWantedMessage(_told));
        }

        // Most games move no paint, and this runs on every step of a flight.
        if (!Allowed && _ready.Count == 0 && _offers.Count == 0 && _checks.Count == 0)
        {
            return;
        }

        var flown = Flown();
        foreach (string hash in _ready.Keys.Where(h => !flown.Contains(h)).ToList())
        {
            _ready.Remove(hash);
        }

        foreach (string hash in flown)
        {
            if (!_ready.ContainsKey(hash))
            {
                _ready[hash] = Wire(hash);
            }
        }

        FinishChecks();
        Fetch(dt);
        Offer();
        Serve(dt);
    }

    private static byte[]? Result(Task<byte[]?>? task) => task is { IsCompletedSuccessfully: true } ? task.Result : null;

    // The job as it crosses a link, its pictures lossless WebP (PaintWire), packed off the game's thread.
    private async Task<byte[]?> Wire(string hash) =>
        await Store.Find(hash).ConfigureAwait(false) is { } zip ? await Task.Run(() => Shrink(zip)).ConfigureAwait(false) : null;

    // A received job's pictures back to the PNGs their names hash, then the store's checks.
    private async Task<bool> Take(string hash, byte[] wire) =>
        await Task.Run(() => PaintWire.Expand(wire, ReceivedPaint.MaxTexels)).ConfigureAwait(false) is { } zip
        && await Store.Take(hash, zip).ConfigureAwait(false);

    // A dogfight in flight does not step the host's lobby board. A guest that joins meanwhile hears the
    // rules from here, and fetches the jobs before its first round.
    private void TellLateComers()
    {
        if (!lobby.Bound)
        {
            _ruled.Clear();
            return;
        }

        if (!Allowed)
        {
            return;
        }

        var flying = lobby.Peers;
        foreach (int peer in lobby.AllPeers)
        {
            if (!flying.Contains(peer) && _ruled.Add(peer))
            {
                lobby.Tell(peer, lobby.HostRules!.Value);
            }
        }
    }

    // The jobs this machine deals with now: its own, and the ones its guests wear or its host offered.
    private HashSet<string> Flown()
    {
        var flown = new HashSet<string>(StringComparer.Ordinal);
        if (!Allowed)
        {
            return flown;
        }

        flown.UnionWith(_own.OfType<string>());
        if (Hosting)
        {
            foreach (int peer in lobby.AllPeers)
            {
                flown.UnionWith(lobby.PaintOf(peer));
            }
        }
        else if (Taking)
        {
            flown.UnionWith(_offers.Keys.Select(k => k.Hash));
        }

        return flown;
    }

    private void FinishChecks()
    {
        foreach (var done in _checks.Where(c => c.Check.IsCompleted).ToList())
        {
            _checks.Remove(done);
            if (done.Check is { IsCompletedSuccessfully: true, Result: true })
            {
                Arrived++;
                _ready.Remove(done.Hash);
                Log.Info("core", $"net: paint job {done.Hash[..8]} arrived from peer {done.Peer}");
                continue;
            }

            _refused.Add((done.Peer, done.Hash));
            _bad[done.Peer] = _bad.GetValueOrDefault(done.Peer) + 1;
        }
    }

    private void Fetch(double dt)
    {
        foreach (var key in _offers.Keys.ToList())
        {
            bool dead = Hosting && !lobby.PaintOf(key.Peer).Contains(key.Hash);
            if (dead || !Taking || Result(_ready.GetValueOrDefault(key.Hash)) != null)
            {
                _offers.Remove(key);
            }
        }

        foreach (var (peer, download) in _downloads.ToList())
        {
            download.Quiet += dt;
            download.Age += dt;
            if (!_offers.ContainsKey((peer, download.Hash)))
            {
                _downloads.Remove(peer);
                continue;
            }

            if (download.Quiet >= StallSeconds)
            {
                (download.Quiet, download.Asked) = (0.0, download.Next);
                download.Stalls++;
            }

            if (download.Stalls >= MaxStalls || (Hosting && download.Age > StallSeconds + (download.Bytes / SlowestRate)))
            {
                Log.Warn("core", $"net: paint job {download.Hash[..8]} from peer {peer} is given up: it does not arrive");
                _refused.Add((peer, download.Hash));
                _downloads.Remove(peer);
            }
        }

        foreach (var ((peer, hash), bytes) in _offers)
        {
            if (_ready.GetValueOrDefault(hash) is not { IsCompleted: true } || _downloads.ContainsKey(peer) || Barred(peer, hash)
                || _downloads.Values.Any(d => d.Hash == hash) || _checks.Any(c => c.Hash == hash))
            {
                continue;
            }

            _taken[peer] = _taken.GetValueOrDefault(peer) + bytes;
            _downloads[peer] = new Download(hash, bytes);
        }

        foreach (var (peer, download) in _downloads)
        {
            while (download.Asked < PaintPartMessage.PartsOf(download.Bytes) && download.Asked - download.Next < Window)
            {
                lobby.Tell(peer, new PaintAskMessage(download.Hash, (ushort)download.Asked++), NetChannels.Paint);
            }
        }
    }

    // Whether that job is asked of that peer no more. One on its way is counted in what was taken already.
    private bool Barred(int peer, string hash) =>
        _refused.Contains((peer, hash)) || _bad.GetValueOrDefault(peer) >= MaxBad
        || (_downloads.GetValueOrDefault(peer)?.Hash != hash
            && _taken.GetValueOrDefault(peer) + _offers.GetValueOrDefault((peer, hash)) > (Hosting ? MaxFromGuest : MaxFromHost));

    private void TakePart(int peer, PaintPartMessage part)
    {
        if (!_downloads.TryGetValue(peer, out var download) || part.Hash != download.Hash || part.Part != download.Next
            || part.Data.Length != Math.Min(PaintPartMessage.PartBytes, download.Bytes - (int)download.Data.Length))
        {
            return;
        }

        download.Data.Write(part.Data);
        download.Next++;
        download.Quiet = 0.0;
        if (download.Data.Length == download.Bytes)
        {
            _downloads.Remove(peer);
            _checks.Add((peer, download.Hash, Take(download.Hash, download.Data.ToArray())));
        }
    }

    private void Offer()
    {
        foreach (var key in _offered.Keys.Where(k => !_ready.ContainsKey(k.Hash)).ToList())
        {
            _offered.Remove(key);
        }

        IEnumerable<int> to = Hosting ? _wants : new[] { lobby.RulesFrom };
        foreach (var (hash, task) in _ready)
        {
            if (Result(task) is not { } zip || (!Hosting && !_own.Contains(hash)))
            {
                continue;
            }

            foreach (int peer in to)
            {
                if (!_offered.ContainsKey((peer, hash)) && !(Hosting && lobby.PaintOf(peer).Contains(hash)))
                {
                    _offered[(peer, hash)] = 0;
                    lobby.Tell(peer, new PaintOfferMessage(hash, zip.Length));
                }
            }
        }
    }

    private void TakeAsk(int peer, PaintAskMessage ask)
    {
        if (!_offered.ContainsKey((peer, ask.Hash)))
        {
            return;
        }

        if (!_asks.TryGetValue(peer, out var asks))
        {
            _asks[peer] = asks = new Queue<PaintAskMessage>();
        }

        if (asks.Count < Window * 2)
        {
            asks.Enqueue(ask);
        }
    }

    // One part to each peer in turn, so a guest that asks for much delays no other.
    private void Serve(double dt)
    {
        double rate = InFlight ? FlightRate : LobbyRate;
        _tokens = Math.Min(_tokens + (rate * dt), rate / 8);
        var asking = _asks.Where(a => a.Value.Count > 0).Select(a => a.Key).Order().ToList();
        while (_tokens > 0 && asking.Count > 0)
        {
            _turn = (_turn + 1) % asking.Count;
            int peer = asking[_turn];
            var ask = _asks[peer].Dequeue();
            if (_asks[peer].Count == 0)
            {
                asking.RemoveAt(_turn);
            }

            // Three times over covers every stall the asker may have; past that it is only load.
            int from = ask.Part * PaintPartMessage.PartBytes;
            if (Result(_ready.GetValueOrDefault(ask.Hash)) is not { } zip || from >= zip.Length
                || !_offered.TryGetValue((peer, ask.Hash), out long sent) || sent > zip.LongLength * MaxStalls)
            {
                continue;
            }

            byte[] data = zip[from..Math.Min(zip.Length, from + PaintPartMessage.PartBytes)];
            _offered[(peer, ask.Hash)] = sent + data.Length;
            lobby.Tell(peer, new PaintPartMessage(ask.Hash, ask.Part, data), NetChannels.Paint);
            _tokens -= PaintPartMessage.PrefixSize + data.Length;
            PartsSent++;
        }
    }

    private void StopSending(int peer)
    {
        _asks.Remove(peer);
        foreach (var key in _offered.Keys.Where(k => k.Peer == peer).ToList())
        {
            _offered.Remove(key);
        }
    }

    private sealed class Download(string hash, int bytes)
    {
        public string Hash { get; } = hash;

        public int Bytes { get; } = bytes;

        public MemoryStream Data { get; } = new();

        // The next part due, and the next to ask for.
        public int Next { get; set; }

        public int Asked { get; set; }

        public double Quiet { get; set; }

        public double Age { get; set; }

        public int Stalls { get; set; }
    }
}
