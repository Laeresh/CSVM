using System;
using System.Collections.Generic;
using CSVM.Flight.Modes;
using CSVM.Net;
using CSVM.Utils;

namespace CSVM.Session.World;

/// <summary>
/// A stunt race over the wire, one per network race session. Each machine times its own seats'
/// runs and the host keeps the window, the leaderboard and the ending. A guest reports its seats'
/// run starts, splits, finishes and reruns to the host as <see cref="RaceRunMessage"/>s. The host
/// feeds them to its race beside its own seats' runs, and sends every changed racer's line and its
/// clock to each guest's replica. The window's end crosses as
/// <see cref="RaceCallMessage"/>s: the host's rerun and return to the lobby, a guest's leaving. Each
/// local seat's course pylon touch crosses as a visual-only <see cref="RaceTouchMessage"/>, which only
/// <see cref="TouchShown"/> takes (<c>docs/org/multiplayer-messages.md</c>, "Stunt race").
/// </summary>
internal sealed class NetRaceLink
{
    private readonly NetSession _net;
    private readonly StuntRace _race;
    private readonly Func<double> _clock;
    private readonly NetClockSlew? _slew;
    private readonly NetClockPing? _ping;
    private readonly float _stepSeconds;
    private readonly MatchStateCadence? _cadence;
    // The host's newest run number from each remote seat's owner, under the window it was heard in.
    private readonly Dictionary<int, ushort> _ownerRuns = new();
    private readonly Dictionary<int, int> _sentRevisions = new();
    // A guest's own seats' run numbers in the current window.
    private readonly Dictionary<int, ushort> _ownRuns = new();
    private int _ownerRunsWindow;
    private int _ownRunsWindow;
    private StuntRacePhase? _sentPhase;
    private int _sentWindow = -1;
    private bool _askedClock;
    private bool _windowMismatchLogged;

    private NetRaceLink(NetSession net, StuntRace race, Func<double> clock, NetClockSlew? slew,
        NetClockPing? ping, float stepSeconds)
    {
        _net = net;
        _race = race;
        _clock = clock;
        _slew = slew;
        _ping = ping;
        _stepSeconds = stepSeconds;
        _cadence = net.IsHost ? new MatchStateCadence() : null;
    }

    /// <summary>On the host, a guest machine that left the race, by its peer.</summary>
    internal event Action<int>? GuestLeft;

    /// <summary>On a guest, the host's new window to open here. Every local seat goes back to the
    /// start behind a fresh opening count, as the host's own rerun does.</summary>
    internal Action? Rerun { get; set; }

    /// <summary>On a guest, whether the host took the race back to the lobby. The launcher's upkeep
    /// follows it there.</summary>
    internal bool LobbyCalled { get; private set; }

    /// <summary>Calls taken from the other end: reruns and the lobby on a guest, leaves on the host.</summary>
    internal int CallsTaken { get; private set; }

    /// <summary>On a guest, what each local seat's running count must skip when the opening
    /// catches up to the host's, in seconds. The race has already skipped the same.</summary>
    internal Action<float>? CatchUp { get; set; }

    /// <summary>Whether this end is the race's host.</summary>
    internal bool IsHost => _net.IsHost;

    /// <summary>On the host, reports that passed the owner, window and run checks.</summary>
    internal int ReportsTaken { get; private set; }

    /// <summary>On the host, reports dropped: a spoofed seat, another window, a repeat or a stale run.</summary>
    internal int ReportsRefused { get; private set; }

    /// <summary>On the host, racer lines sent; on a guest, lines taken.</summary>
    internal int Lines { get; private set; }

    /// <summary>On the host, clock readings sent; on a guest, readings taken.</summary>
    internal int States { get; private set; }

    /// <summary>On a guest, the seconds its opening caught up to the host's in all.</summary>
    internal float CaughtUp { get; private set; }

    /// <summary>Where a remote seat's course pylon touch is drawn: the pool gate, the course pylon,
    /// its height and the sim time on this machine's clock. ⚠ Do not hand it to a run, the race or a
    /// hit test; a touch shown is never scored here.</summary>
    internal Action<int, CourseElement, float, double>? TouchShown { get; set; }

    /// <summary>Remote touches handed to <see cref="TouchShown"/>.</summary>
    internal int TouchesShown { get; private set; }

    /// <summary>Remote touches dropped for another window or an unknown course pylon. The reader
    /// already refuses a non-finite height or time.</summary>
    internal int TouchesDropped { get; private set; }

    // The host's clock less this machine's: zero on the host, a guest's slew offset otherwise.
    private double ClockOffset => _slew?.Offset ?? 0.0;

    /// <summary>Wires <paramref name="race"/> to <paramref name="net"/>. A guest's race becomes a
    /// replica. <paramref name="slew"/> and <paramref name="ping"/> are a guest's shared clock and
    /// its round trip; <paramref name="stepSeconds"/> is the fixed sim step a catch-up moves in.</summary>
    internal static NetRaceLink Open(NetSession net, StuntRace race, Func<double> clock, NetClockSlew? slew,
        NetClockPing? ping, float stepSeconds)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(race);
        ArgumentNullException.ThrowIfNull(clock);
        var link = new NetRaceLink(net, race, clock, slew, ping, stepSeconds);
        if (net.IsHost)
        {
            net.RequireSeatOwner<RaceRunMessage>(report => report.Seat);
            net.On<RaceRunMessage>(link.TakeReport);
            // A guest's touch reaches the other guests as sent, its seat checked first.
            net.RequireSeatOwner<RaceTouchMessage>(touch => touch.Seat);
            net.RelayToOthers<RaceTouchMessage>();
        }
        else
        {
            race.Replicate();
            net.On<RaceStandingMessage>((_, line) => link.TakeLine(line));
            net.On<RaceStateMessage>((_, state) => link.TakeState(state));
        }

        net.On<RaceCallMessage>(link.TakeCall);
        net.On<RaceTouchMessage>(link.TakeTouch);
        return link;
    }

    /// <summary>The host's new window, told to every guest. Sent at the rerun itself, ahead of the
    /// new window's lines and clock on the same channel.</summary>
    internal void CallRerun()
    {
        if (_net.IsHost)
        {
            _net.Broadcast(new RaceCallMessage(NetRaceCall.Rerun, (byte)_race.Window), NetChannels.Events);
        }
    }

    /// <summary>This machine leaves the race. A guest tells the host, which marks its seats left. The
    /// host tells its guests only when it takes an ended race to the lobby (<paramref name="toLobby"/>).
    /// A host leaving a running race calls it off through the start gate instead (<c>NetFlight</c>).
    /// </summary>
    internal void Leave(bool toLobby)
    {
        if (!_net.IsHost)
        {
            _net.Send(_net.HostPeer, new RaceCallMessage(NetRaceCall.Leave, (byte)_race.Window), NetChannels.Events);
        }
        else if (toLobby && _race.Ended)
        {
            _net.Broadcast(new RaceCallMessage(NetRaceCall.Lobby, (byte)_race.Window), NetChannels.Events);
        }
    }

    /// <summary>A seat whose pilot left the mission, on every machine. Its record stays, marked; the
    /// host sends the marked line at once, since a halted race takes no step to send it.</summary>
    internal void SeatLeft(int seat)
    {
        if (_race.MarkLeft(seat) && _cadence != null)
        {
            Flush(false);
        }
    }

    /// <summary>The owner's feed off seat <paramref name="seat"/>'s own run, flown here. The host's
    /// race follows it directly; a guest reports each event to the host.</summary>
    internal void Feed(int seat, StuntMission run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.ElementTouched += touch => Touched(seat, touch, run.SimSeconds());
        if (_net.IsHost)
        {
            _race.Follow(seat, run);
            return;
        }

        run.RunStarted += () => Report(seat, NetRaceRun.Started);
        // ⚠ Do not drop the abandon ahead of the approach. A host that knows no approach takes
        // it and refuses the approach's newer number as superseded, so the hold is a plain abandon there.
        run.RunReset += () =>
        {
            Report(seat, NetRaceRun.Abandoned);
            Report(seat, NetRaceRun.Approach);
        };
        run.RunStopped += () => Report(seat, NetRaceRun.Abandoned);
        run.ZoneCompleted += zone =>
        {
            for (int i = 0; i < run.Zones.Count; i++)
            {
                if (run.Zones[i] == zone)
                {
                    Report(seat, NetRaceRun.Zone, i, zone.CompletedAt);
                }
            }
        };
        run.RunCompleted += () => Report(seat, NetRaceRun.Finished, runTime: run.Elapsed);
    }

    /// <summary>A guest's report of one event of its own seat's run. A start or an approach numbers
    /// a new run; every other event names the run in progress.</summary>
    internal void Report(int seat, NetRaceRun kind, int zone = RaceRunMessage.NoZone, float runTime = 0f)
    {
        if (_net.IsHost)
        {
            return;
        }

        if (_ownRunsWindow != _race.Window)
        {
            _ownRuns.Clear();
            _ownRunsWindow = _race.Window;
        }

        ushort run = _ownRuns.GetValueOrDefault(seat);
        if (kind is NetRaceRun.Started or NetRaceRun.Approach)
        {
            _ownRuns[seat] = ++run;
        }
        else if (run == 0)
        {
            // No run of this window to name, as when a new window resets the seat's run.
            return;
        }

        _net.Send(_net.HostPeer,
            new RaceRunMessage((byte)seat, kind, (byte)Math.Clamp(zone, 0, RaceRunMessage.NoZone), (byte)_race.Window, run, runTime),
            NetChannels.Events);
    }

    /// <summary>Tells every other machine that local seat <paramref name="seat"/> touched a course
    /// pylon at <paramref name="seconds"/> of this machine's sim time. Any other element sends nothing.</summary>
    internal void Touched(int seat, CourseTouch touch, double seconds)
    {
        if (touch.Element is not (CourseElement.LeftCoursePylon or CourseElement.RightCoursePylon)
            || touch.Gate < 0 || touch.Gate > ushort.MaxValue)
        {
            return;
        }

        byte pylon = touch.Element == CourseElement.LeftCoursePylon ? RaceTouchMessage.LeftPylon : RaceTouchMessage.RightPylon;
        var message = new RaceTouchMessage((byte)seat, (byte)_race.Window, (ushort)touch.Gate, pylon, touch.PylonHeight,
            (float)(seconds + ClockOffset));
        if (_net.IsHost)
        {
            _net.Broadcast(message, NetChannels.Events);
        }
        else
        {
            _net.Send(_net.HostPeer, message, NetChannels.Events);
        }
    }

    /// <summary>Once per sim step, after the race has advanced. The host sends each changed racer's
    /// line, then its clock once a second and on every change of phase. A guest's first step asks
    /// the host's clock again, now that both clocks run.</summary>
    internal void Step()
    {
        if (_cadence is { } cadence)
        {
            Flush(cadence.StepSends());
        }
        else if (!_askedClock)
        {
            _askedClock = true;
            _ping?.AskSoon();
        }
    }

    // The lines go first: a guest's board wakes on the ending, so every line the host decided
    // before it must already stand there. One ordered channel carries both.
    private void Flush(bool tick)
    {
        foreach (var racer in _race.Racers)
        {
            if (_sentRevisions.GetValueOrDefault(racer.Index) != racer.Revision)
            {
                _sentRevisions[racer.Index] = racer.Revision;
                _net.Broadcast(LineOf(racer), NetChannels.Events);
                Lines++;
            }
        }

        if (tick || _sentPhase != _race.Phase || _sentWindow != _race.Window)
        {
            _sentPhase = _race.Phase;
            _sentWindow = _race.Window;
            float elapsed = _race.Phase == StuntRacePhase.Opening ? _race.OpeningElapsed : _race.WindowElapsed;
            _net.Broadcast(new RaceStateMessage((NetRacePhase)_race.Phase, (byte)_race.Window, elapsed,
                _race.WindowSeconds, (float)_clock()), NetChannels.Events);
            States++;
        }
    }

    private RaceStandingMessage LineOf(Racer racer)
    {
        var line = racer.Line();
        var splits = new float[line.Splits.Count];
        for (int i = 0; i < splits.Length; i++)
        {
            splits[i] = line.Splits[i] ?? RaceStandingMessage.NoSplit;
        }

        return new RaceStandingMessage((byte)racer.Index, (byte)_race.Window, line.InRun, line.BestTime != null,
            (ushort)Math.Min(line.RunsStarted, ushort.MaxValue), (ushort)Math.Min(line.RunsFinished, ushort.MaxValue),
            line.BestTime ?? 0f, line.TimeToMostZones, (byte)Math.Min(line.MostZones, byte.MaxValue),
            (byte)Math.Min(line.CurrentZones, byte.MaxValue), splits, line.Left, (ushort)Math.Min(line.LapsDone, ushort.MaxValue));
    }

    // A call is taken only from the end that may make it: a rerun or the lobby from the host, a
    // leave from a guest. A rerun must name the window after this guest's own, which it opens.
    private void TakeCall(int peer, RaceCallMessage call)
    {
        if (_net.IsHost)
        {
            if (call.Call == NetRaceCall.Leave && peer != _net.LocalPeer)
            {
                CallsTaken++;
                Log.Info("flight", $"net race: peer {peer} left the race");
                GuestLeft?.Invoke(peer);
            }

            return;
        }

        if (peer != _net.HostPeer)
        {
            return;
        }

        if (call.Call == NetRaceCall.Rerun && call.Window == (byte)(_race.Window + 1))
        {
            CallsTaken++;
            Log.Info("flight", $"net race: the host opened window {call.Window}");
            Rerun?.Invoke();
        }
        else if (call.Call == NetRaceCall.Lobby && call.Window == (byte)_race.Window)
        {
            CallsTaken++;
            LobbyCalled = true;
            Log.Info("flight", $"net race: the host took the race back to the lobby");
        }
        else
        {
            Log.Info("flight", $"net race: dropped the host's {call.Call} call for window {call.Window} in window {_race.Window}");
        }
    }

    // The host's intake, under the current window; the session's seat-owner check has already
    // dropped a report for a seat its sender does not fly. A repeated start or approach and an event
    // of a run already superseded are dropped. The race then applies its own rules on the host's
    // clock: an approach only in the open window, nothing after the end.
    private void TakeReport(int _, RaceRunMessage report)
    {
        if (report.Window != (byte)_race.Window)
        {
            Refuse(report, "of another window");
            return;
        }

        if (report.Kind is NetRaceRun.Zone or NetRaceRun.Finished && !(float.IsFinite(report.RunTime) && report.RunTime >= 0f))
        {
            Refuse(report, "with no run time");
            return;
        }

        if (_ownerRunsWindow != _race.Window)
        {
            _ownerRuns.Clear();
            _ownerRunsWindow = _race.Window;
        }

        ushort newest = _ownerRuns.GetValueOrDefault(report.Seat);
        bool numbers = report.Kind is NetRaceRun.Started or NetRaceRun.Approach;
        bool fresh = numbers ? report.Run > newest : newest != 0 && report.Run == newest;
        if (!fresh)
        {
            Refuse(report, numbers ? "a repeated run number" : "of a run already superseded");
            return;
        }

        ReportsTaken++;
        switch (report.Kind)
        {
            case NetRaceRun.Started:
                _ownerRuns[report.Seat] = report.Run;
                if (!_race.RunStarted(report.Seat))
                {
                    Log.Info("flight", $"net race: seat {report.Seat}'s run {report.Run} started outside the open window or after its pilot left, not counted");
                }

                break;
            case NetRaceRun.Approach:
                _ownerRuns[report.Seat] = report.Run;
                if (!_race.RunReset(report.Seat))
                {
                    Log.Info("flight", $"net race: seat {report.Seat}'s held approach {report.Run} reached the host outside the open window, an abandon");
                }

                break;
            case NetRaceRun.Zone:
                _race.ZoneCleared(report.Seat, report.Zone, report.RunTime);
                break;
            case NetRaceRun.Finished:
                _race.RunFinished(report.Seat, report.RunTime);
                break;
            case NetRaceRun.Abandoned:
                _race.RunAbandoned(report.Seat);
                break;
            default:
                ReportsTaken--;
                Refuse(report, "of an unknown kind");
                return;
        }

        // At once, not on the next step: a finish that ends the race halts the host's simulation.
        Flush(false);
    }

    // A remote seat's touch, drawn and nothing more. A guest hears only its host, and the host's
    // seat-owner check has already dropped a touch for a seat its sender does not fly. A touch
    // stamped ahead of this clock is drawn now, so a skewed clock never hides a standing cut.
    private void TakeTouch(int peer, RaceTouchMessage touch)
    {
        if (peer == _net.LocalPeer || (!_net.IsHost && peer != _net.HostPeer))
        {
            return;
        }

        if (touch.Window != (byte)_race.Window || touch.Pylon > RaceTouchMessage.RightPylon)
        {
            TouchesDropped++;
            return;
        }

        TouchesShown++;
        var element = touch.Pylon == RaceTouchMessage.LeftPylon ? CourseElement.LeftCoursePylon : CourseElement.RightCoursePylon;
        TouchShown?.Invoke(touch.Gate, element, touch.Height, Math.Min(touch.Time - ClockOffset, _clock()));
    }

    private void Refuse(in RaceRunMessage report, string why)
    {
        ReportsRefused++;
        Log.Info("flight", $"net race: dropped seat {report.Seat}'s {report.Kind} report (run {report.Run}, window {report.Window}), {why}");
    }

    // A guest takes a line only under its own window. The host's rerun call reaches it ahead of
    // the next window's lines, so a line under another window number is an old window's.
    private void TakeLine(in RaceStandingMessage line)
    {
        if (line.Window != (byte)_race.Window)
        {
            return;
        }

        var splits = new float?[line.Splits.Count];
        for (int i = 0; i < splits.Length; i++)
        {
            splits[i] = line.Splits[i] >= 0f ? line.Splits[i] : null;
        }

        _race.TakeLine(line.Seat, new RacerLine(line.InRun, line.RunsStarted, line.RunsFinished,
            line.Completed ? line.BestTime : null, line.MostZones, line.TimeToMostZones, line.CurrentZones, splits, line.Left, line.LapsDone));
        Lines++;
    }

    // The host's clock, read forward by how long it spent on the link. The lateness takes the
    // newest clock reading, not the offset still walking to it: a catch-up is applied once.
    private void TakeState(in RaceStateMessage state)
    {
        if (state.Window != (byte)_race.Window || state.Phase > NetRacePhase.Ended
            || !float.IsFinite(state.Elapsed) || !float.IsFinite(state.HostClock))
        {
            return;
        }

        States++;
        if (!_windowMismatchLogged && state.WindowSeconds != _race.WindowSeconds)
        {
            _windowMismatchLogged = true;
            Log.Warn("flight", $"net race: the host's window is {state.WindowSeconds:0} s and this machine's {_race.WindowSeconds:0} s; the host's clock decides");
        }

        double lateness = _slew is { } slew ? Math.Max(0.0, _clock() + slew.Target - state.HostClock) : 0.0;
        float caught = _race.TakeHostClock((StuntRacePhase)state.Phase, state.Elapsed + lateness, _stepSeconds);
        if (caught > 0f)
        {
            CaughtUp += caught;
            CatchUp?.Invoke(caught);
            Log.Info("flight", $"net race: the opening count caught up {caught:0.000} s to the host's ({lateness:0.000} s on the link)");
        }
    }
}
