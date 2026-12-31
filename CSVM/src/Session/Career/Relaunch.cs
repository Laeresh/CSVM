using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>The four controls a relaunch offer reads, as one step holds them.</summary>
internal readonly record struct RelaunchKeys(bool Respawn, bool Confirm, bool Up, bool Down);

/// <summary>
/// A career sortie's relaunch (zeppelin-travel decision 15), owned by <see cref="CareerDirector"/>. The captain's down asks
/// <see cref="Offer"/>, which refuses or holds the wreck whole with a <see cref="RelaunchOffer"/> standing.
/// The director steps it and, on a pick, rebuilds the captain on the spare <see cref="Take"/> hands it, through
/// <see cref="SwapCaptain"/>. It also rolls each gang plane's injury at its down (<see cref="InjuryAtDown"/>).
/// </summary>
internal sealed class Relaunch
{
    private readonly ulong _seed;
    private readonly CareerTunes _tunes;
    private readonly Func<FlightController?> _seat;
    private readonly Action<string> _post;

    // The spares another human relaunched in, offered to nobody else, and the spares the standing offer lists.
    private readonly HashSet<int> _claimed = new();
    private List<int> _free = new();

    /// <summary>A relaunch over the launch's <paramref name="seats"/>, its spares those past the captain's and the wingmen's.
    /// The seat answer gives the captain's seat as it stands; the post puts a line on every pane's HUD.
    /// The injury roll is keyed by the seed, on the career's <paramref name="tunes"/>.</summary>
    internal Relaunch(ulong seed, IReadOnlyList<CareerSeatSpec> seats, int wingmanSeats, CareerTunes tunes, Func<FlightController?> seat, Action<string> post)
    {
        _seed = seed;
        _tunes = tunes;
        Flier = seats.Count > 0 ? seats[0] : null;
        _seat = seat;
        _post = post;
        Spares = seats.Skip(1 + wingmanSeats).Where(s => s.Guest == null).ToList();
        PrepareSpares();
    }

    /// <summary>The seat whose flier a relaunch puts in a spare: the captain's, or on a co-op guest's machine its own.</summary>
    internal CareerSeatSpec? Flier { get; set; }

    /// <summary>The relaunch on offer to the downed captain, null while none is. Read by the suites.</summary>
    internal RelaunchOffer? Offered { get; private set; }

    /// <summary>Whether the captain has relaunched this sortie, the one relaunch it allows.</summary>
    internal bool Used { get; private set; }

    /// <summary>The fit spare planes a relaunch picks from: the seats past the captain's and the
    /// wingmen's (<see cref="CareerSorties.SortieOf(SortieOrder, CareerState)"/>), each flown by the captain.</summary>
    internal IReadOnlyList<CareerSeatSpec> Spares { get; }

    /// <summary>Puts the captain into a spare's seat, rebuilt on its build and fit at the wreck, and
    /// answers the new aircraft or null. The session's mid-flight airframe swap; no
    /// relaunch is offered while it is unset.</summary>
    internal Func<CareerSeatSpec, FlightController?>? SwapCaptain { get; set; }

    /// <summary>The captain is down after <paramref name="elapsed"/> seconds. True leaves the offer standing and the
    /// wreck held whole. False logs the refusal and posts it, except on a duel. <paramref name="trapeze"/>
    /// says the gang's hull launched it; <paramref name="injury"/> is the roll at the down.</summary>
    internal bool Offer(bool trapeze, InjuryOutcome injury, bool duel, float elapsed)
    {
        _free = Enumerable.Range(0, Spares.Count).Where(i => !_claimed.Contains(i)).ToList();
        string? refusal = CareerSorties.RelaunchRefusal(trapeze && SwapCaptain != null, Used, _free.Count, injury, duel);
        if (refusal != null || _seat() is not { } wreck)
        {
            Log.Info("core", $"career: the captain is down after {elapsed:0.0} s, no relaunch ({refusal ?? "no seat"})");

            // Said on the HUD, since a refused relaunch otherwise reads as a sortie that simply failed.
            if (refusal != null && !duel)
            {
                _post(Lines.Format("career_flight.no_relaunch", refusal.ToUpperInvariant()));
            }

            return false;
        }

        PrepareSpares();

        // Held whole, so the seat's own respawn stays refused while the offer stands.
        wreck.ControlHold = FlightControlHold.All;
        Offered = new RelaunchOffer(_free.Select(i => Spares[i].Build.Name).ToList(), _tunes.RelaunchWaitSeconds);
        Log.Info("core", $"career: the captain is down after {elapsed:0.0} s, relaunch offered for {Offered.Left:0} s over {Offered.Spares.Count} spare(s): {string.Join(", ", Offered.Spares)}");
        return true;
    }

    /// <summary>One step of the standing offer, read off the crashed seat: the spare picked, else null. An
    /// expired offer logs its end for the director to close; one still standing shows on the seat's HUD.</summary>
    internal int? Step(float dt)
    {
        // The d-pad moves the pick as the order arms bind it (ATTACK up, COVER down), the keys and sticks by pitch.
        // Either fire button confirms, so the pad's A (rockets) does as well as B (guns).
        var offer = Offered!;
        var seat = _seat();
        var held = seat == null ? new RelaunchKeys(false, false, false, false) : new RelaunchKeys(
            seat.HoldsThroughHold(InputAction.Respawn),
            seat.HoldsThroughHold(InputAction.FireGuns) || seat.HoldsThroughHold(InputAction.FireRockets),
            seat.HoldsThroughHold(InputAction.PitchDown) || seat.HoldsThroughHold(InputAction.OrderAttackMyTarget),
            seat.HoldsThroughHold(InputAction.PitchUp) || seat.HoldsThroughHold(InputAction.OrderCoverMe));
        if (offer.Step(dt, held) is { } pick)
        {
            return pick;
        }

        if (offer.Expired)
        {
            Log.Info("core", $"career: no spare picked in {_tunes.RelaunchWaitSeconds:0} s, the sortie ends");
            return null;
        }

        seat?.PilotHud.AttachRelaunch()?.Show(
            offer.Launching ? RelaunchHud.Launching(offer.Spares[offer.Pick]) : RelaunchHud.Offer(seat.PilotHud.RespawnPrompt, offer.Open, offer.Left),
            offer.Open && !offer.Launching ? offer.Spares : Array.Empty<string>(), offer.Open ? offer.Pick : -1);
        return null;
    }

    /// <summary>Withdraws the offer and clears it from the captain's HUD.</summary>
    internal void Close()
    {
        Offered = null;
        if (_seat()?.PilotHud.RelaunchHud is { } hud)
        {
            hud.Clear();
        }
    }

    /// <summary>The place among <see cref="Spares"/> of the standing offer's row <paramref name="pick"/>.</summary>
    internal int SpareOf(int pick) => _free[pick];

    /// <summary>Spare <paramref name="spare"/>, a place among <see cref="Spares"/>, as the flier's seat: the offer closes,
    /// the spare is claimed and the relaunch is used.</summary>
    internal CareerSeatSpec Take(int spare)
    {
        var seat = Spares[spare] with { Pilot = Flier?.Pilot, Guest = Flier?.Guest };
        Claim(spare);
        Close();
        Used = true;
        return seat;
    }

    /// <summary>Spare <paramref name="spare"/> is flying, so no later offer lists it. True when it was still free.</summary>
    internal bool Claim(int spare) => spare >= 0 && spare < Spares.Count && _claimed.Add(spare);

    /// <summary>Whether spare <paramref name="spare"/> is free for a relaunch.</summary>
    internal bool IsFree(int spare) => spare >= 0 && spare < Spares.Count && !_claimed.Contains(spare);

    /// <summary>The standing offer again over the spares still free, after another human claimed one, its time left
    /// kept. False, the offer withdrawn, when none is left.</summary>
    internal bool Refresh()
    {
        if (Offered is not { } offer)
        {
            return false;
        }

        _free = Enumerable.Range(0, Spares.Count).Where(i => !_claimed.Contains(i)).ToList();
        if (_free.Count == 0)
        {
            Close();
            return false;
        }

        Offered = new RelaunchOffer(_free.Select(i => Spares[i].Build.Name).ToList(), offer.Left, _tunes.RelaunchWaitSeconds);
        return true;
    }

    /// <summary>zeppelin-travel decision 15: the roll is made at the down, so a badly hurt captain is refused the relaunch. Its
    /// effect is the career's, after the sortie. Keyed by the contract's seed and the plane. <paramref name="share"/> is the captain's <see cref="PilotBonus.Injury"/>.</summary>
    internal InjuryOutcome InjuryAtDown(CareerSeatSpec seat, IEnumerable<int> zoneDamage, bool bailed, bool captain, float share)
    {
        var tunes = _tunes;
        int capacity = Enum.GetValues<ArmourZone>().Sum(new PlaneInstance(seat.Build).ZoneCapacity);
        bool heavy = Hands.HeavyDamage(zoneDamage.Sum(), capacity, tunes);
        double roll = CareerDice.For(_seed, "injury", seat.Plane).Unit(0);
        var outcome = Hands.InjuryOf(roll, bailed, heavy, captain, tunes, share);
        Log.Info("core", $"career: plane {seat.Plane}'s flier rolls {outcome} at the down ({(bailed ? "bailed" : "rode it down")}{(heavy ? ", shot to pieces" : "")})");
        return outcome;
    }

    // A spare is built in flight, so its paint job's skins are made ahead at the launch. The offer asks again,
    // since the kept ones may have been dropped between.
    private void PrepareSpares()
    {
        foreach (var spare in Spares)
        {
            _ = PaintJobs.Current.Prepare(spare.Build.PaintJob, StockAirframes.Node(spare.Build.Airframe));
        }
    }
}

/// <summary>The relaunch offered to a downed captain (zeppelin-travel decision 15), engine-free: the spares' names,
/// the seconds left and the list's pick. It reads each step's controls by their edges, so one held
/// through the down fires nothing until let go. A fresh respawn press opens the list, its countdown
/// starting afresh. Up and down move the pick, wrapping, and respawn or confirm picks it, which
/// launches <see cref="LaunchingSeconds"/> later.</summary>
internal sealed class RelaunchOffer
{
    /// <summary>Seconds the picked plane's line shows before it launches. That is longer than the eight
    /// physics steps one frame may run, so the line is drawn before the build stalls a frame.</summary>
    public const float LaunchingSeconds = 0.2f;

    private readonly float _pickSeconds;

    // Every control as held at the down, so none reads as a press before it is let go.
    private RelaunchKeys _was = new(true, true, true, true);
    private float _launching = -1f;

    /// <summary>An offer of <paramref name="seconds"/> to open the list, which then gives
    /// <paramref name="pickSeconds"/> (the same when null) to pick.</summary>
    public RelaunchOffer(IReadOnlyList<string> spares, float seconds, float? pickSeconds = null)
    {
        Spares = spares;
        Left = seconds;
        _pickSeconds = pickSeconds ?? seconds;
    }

    public IReadOnlyList<string> Spares { get; }

    /// <summary>The seconds left before the sortie ends: to open the list while it is closed, then to pick.</summary>
    public float Left { get; private set; }

    public bool Open { get; private set; }

    public int Pick { get; private set; }

    /// <summary>Whether the pick is made and its launch waits out <see cref="LaunchingSeconds"/>.</summary>
    public bool Launching => _launching >= 0f;

    public bool Expired => Left <= 0f && !Launching;

    /// <summary>One step of <paramref name="dt"/> with <paramref name="held"/>: the spare to launch,
    /// or null.</summary>
    public int? Step(float dt, RelaunchKeys held)
    {
        var was = _was;
        _was = held;
        if (Launching)
        {
            _launching -= dt;
            return _launching < 0f ? Pick : null;
        }

        Left -= dt;
        if (Expired || Spares.Count == 0)
        {
            return null;
        }

        if (!Open)
        {
            Open = held.Respawn && !was.Respawn;
            if (Open)
            {
                Left = _pickSeconds;
            }

            return null;
        }

        if ((held.Respawn && !was.Respawn) || (held.Confirm && !was.Confirm))
        {
            _launching = LaunchingSeconds;
            return null;
        }

        if (held.Up && !was.Up)
        {
            Pick = (Pick + Spares.Count - 1) % Spares.Count;
        }

        if (held.Down && !was.Down)
        {
            Pick = (Pick + 1) % Spares.Count;
        }

        return null;
    }
}
