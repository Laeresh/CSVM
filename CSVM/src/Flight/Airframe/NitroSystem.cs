using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>
/// The original's nitro boost lifecycle, engine-free: a 30-unit tank burned at 4/s while boosting
/// and refilled at 1/s always, a one-shot engage from a tank at or above 99 % that no input can
/// stop, the 5 % cutoff, the engine-out refusal and the boost/decay animation edges. The force
/// couplings live in <see cref="FlightModel"/> (<c>BoostLever</c>, <c>BoostDragFactor</c>) and are
/// reached through <see cref="FlightInput.Boost"/>. Decode with addresses: docs/org/flightModel.md,
/// "Nitro". ⚠ Every constant here is executable-resident and censused by
/// FlightConstantInventoryTests; do not balance them by feel.
/// </summary>
public sealed class NitroSystem
{
    // The four tank slots the vehicle constructor writes; no data key reaches them.
    public const float Capacity = 30f;
    public const float BurnRate = 4f;
    public const float RechargeRate = 1f;
    // The human arm engages only from this fraction of the tank, and every arm cuts off below the
    // other. The AI arm has no engage fraction at all.
    public const float EngageFraction = 0.99f;
    public const float CutoffFraction = 0.05f;
    // The boost animation lives at least this long after an engage before the decay replaces it.
    public const float MinBoostAnimSeconds = 1f;
    // How long the keyed loop sound outlives its last refresh.
    public const float LoopKeyedSeconds = 0.1f;

    private Anim _anim;
    private bool _active;
    private float _timer;
    private int _engineCalls;      // engine-out setter calls since the last ReplayEngineCalls
    private bool _engineWasOut;    // the engine the last replay saw, for the restore's call

    private enum Anim { None, Boost, Decay }

    /// <summary>The injector: the hangar engine pick's nitrous bit for a human, the roster
    /// <c>nitro</c> slot for an AI. Nothing engages without it.</summary>
    public bool Installed { get; set; }

    /// <summary>How long a boost lasts against the original's, 1 for as long (<see cref="PilotBonus.NitroSeconds"/>). It eases
    /// the burn alone, so the tank, the refill and both lines stay the original's.</summary>
    public float BoostLength { get; set; } = 1f;

    /// <summary>Tank contents in the original's units, spawning full.</summary>
    public float Charge { get; private set; } = Capacity;

    public float ChargeFraction => Charge / Capacity;

    /// <summary>The boost flag the force path reads.</summary>
    public bool Boosting { get; private set; }

    /// <summary>The boost animation (and its loop sound) is alive.</summary>
    public bool BoostAnimAlive { get; private set; }

    /// <summary>The decay animation is playing; a re-engage is refused until
    /// <see cref="DecayFinished"/>.</summary>
    public bool DecayAnimPlaying => _anim == Anim.Decay;

    /// <summary>Set on the tick the boost engaged (shake, force feedback, boost def start);
    /// cleared by the next <see cref="BeginStep"/>.</summary>
    public bool EngagedThisTick { get; private set; }

    /// <summary>Set on the tick the boost animation stopped and the decay def should start;
    /// cleared by the next <see cref="BeginStep"/>.</summary>
    public bool ReleasedThisTick { get; private set; }

    /// <summary>Set on a tick whose command arm reached the state machine at all while the boost
    /// animation was alive: the original refreshes its keyed <c>snd_nitro</c> loop for
    /// <see cref="LoopKeyedSeconds"/> there, INSIDE the method, so the loop sounds only while
    /// something keeps calling it. That is why an AI's loop is a blip at the engage and a second of
    /// sound after the maneuver rather than a sustain: nothing calls the method during the
    /// maneuver. Cleared by the next <see cref="BeginStep"/>.</summary>
    public bool LoopRefreshedThisTick { get; private set; }

    /// <summary>Seconds the keyed loop has left, as <see cref="KeyLoop"/> runs it: an AI's
    /// positional loop sounds while it is above zero.</summary>
    public float LoopKeyedS { get; private set; }

    /// <summary>The keyed loop's countdown, the one shape every keyed <c>snd_nitro</c> follows: a
    /// refresh gives it <see cref="LoopKeyedSeconds"/>, otherwise it runs down by
    /// <paramref name="dt"/> and stops at zero.</summary>
    public static float LoopKeyAfter(float keyedS, bool refreshed, float dt) =>
        refreshed ? LoopKeyedSeconds : Mathf.Max(0f, keyedS - dt);

    /// <summary>Runs <see cref="LoopKeyedS"/> on by one step, after <see cref="Advance"/>, from
    /// this step's <see cref="LoopRefreshedThisTick"/>.</summary>
    public void KeyLoop(float dt) => LoopKeyedS = LoopKeyAfter(LoopKeyedS, LoopRefreshedThisTick, dt);

    /// <summary>Opens a step: clears both tick edges so this step's own arms can raise them.
    /// ⚠ Never clear them anywhere later in a step. An edge cleared between the arm that raises it
    /// and the consumer that reads it deletes the engage outright, costing the boost its animation,
    /// its shake and its loop sound while the aircraft still accelerates. Why the flags exist at
    /// all, and what the original does instead: docs/org/flightModel.md, "Nitro".</summary>
    public void BeginStep()
    {
        EngagedThisTick = false;
        ReleasedThisTick = false;
        LoopRefreshedThisTick = false;
    }

    /// <summary>The human command arm, once per tick before <see cref="Advance"/>: the injector
    /// and the cutoff drop the boost, a tank under the engage line keeps whatever state it is in,
    /// and a tank at or above it engages on a held command.</summary>
    public void HumanCommand(bool commandHeld, bool engineOut, float dt)
    {
        if (!Installed || Charge < CutoffFraction * Capacity)
            Set(false, engineOut, dt);
        else if (Charge < EngageFraction * Capacity)
        {
            if (Boosting)
                Set(true, engineOut, dt);
        }
        else if (commandHeld)
            Set(true, engineOut, dt);
    }

    /// <summary>The AI arm: a nitro-flagged maneuver starting (true) or the per-frame release
    /// outside one (false). Needs the injector like the human arm; has no engage line.</summary>
    public void AiSet(bool want, bool engineOut, float dt)
    {
        if (want && !Installed)
            return;
        Set(want, engineOut, dt);
    }

    /// <summary>The per-vehicle tank update: burn while boosting, refill always, clamp, and the
    /// cutoff that ends a burn. Runs after the command arm, as the original's per-vehicle update
    /// runs after its input handler. It leaves both tick edges alone: its own cutoff raises the
    /// release edge, and the arm's engage edge is still unread.</summary>
    public void Advance(float dt, bool engineOut)
    {
        if (Boosting)
            Charge -= dt * (((BurnRate - RechargeRate) / BoostLength) + RechargeRate);
        Charge = Mathf.Clamp(Charge + dt * RechargeRate, 0f, Capacity);
        if (Charge < CutoffFraction * Capacity)
            Set(false, engineOut, dt);
    }

    /// <summary>The engine-out setter's release call, made on every choke and on the restore. A
    /// running boost drops, and the call ages and keys the boost animation like any other.
    /// </summary>
    public void EngineLost(float dt) => Set(false, true, dt);

    /// <summary>Counts one engine-out setter call made outside the step (a choke). The step's
    /// <see cref="ReplayEngineCalls"/> makes its release, which clears any edge raised outside it
    /// unread.</summary>
    public void CountEngineCall() => _engineCalls++;

    /// <summary>The step's engine calls, after <see cref="BeginStep"/>: the choke's expiry counts as
    /// one more, through the same setter, and each counted call releases.</summary>
    public void ReplayEngineCalls(bool engineOut, float dt)
    {
        if (_engineWasOut && !engineOut)
            _engineCalls++;
        _engineWasOut = engineOut;
        for (; _engineCalls > 0; _engineCalls--)
            EngineLost(dt);
    }

    /// <summary>Drops the counted calls unmade; the engine state the restore is read against
    /// stays.</summary>
    public void DropEngineCalls() => _engineCalls = 0;

    /// <summary>Drops the counted calls and the engine state, so the next step starts clean.</summary>
    public void ForgetEngine()
    {
        _engineCalls = 0;
        _engineWasOut = false;
    }

    /// <summary>The decay def completed (or there is none to play).</summary>
    public void DecayFinished()
    {
        if (_anim == Anim.Decay)
            _anim = Anim.None;
    }

    /// <summary>Spawn/respawn: both flags and the animation state clear, the tank refills. The
    /// injector is the build's and is not touched.</summary>
    public void Reset()
    {
        _anim = Anim.None;
        _active = false;
        _timer = 0f;
        Charge = Capacity;
        Boosting = false;
        BoostAnimAlive = false;
        EngagedThisTick = false;
        ReleasedThisTick = false;
        LoopRefreshedThisTick = false;
        LoopKeyedS = 0f;
    }

    /// <summary>A tap's return to a cleared zone, after <see cref="Reset"/>: the tank holds
    /// <paramref name="charge"/> and refills from there. The flags and the animation stay cleared,
    /// so a charge under the engage line cannot boost until it refills.</summary>
    public void RestoreCharge(float charge) => Charge = Mathf.Clamp(charge, 0f, Capacity);

    // The original's SetNitro, in its order: refuse on engine out, refuse while the decay plays,
    // then the flag, the engage arm, the release arm.
    private void Set(bool want, bool engineOut, float dt)
    {
        if (want && engineOut)
            return;
        if (want && _anim != Anim.None && !_active)
            want = false;
        _timer += dt;
        Boosting = want;
        if (!want)
            _active = false;
        else if (_anim == Anim.None)
        {
            _active = true;
            _timer = 0f;
            _anim = Anim.Boost;
            BoostAnimAlive = true;
            EngagedThisTick = true;
        }

        if (_anim != Anim.None && !_active && BoostAnimAlive && _timer > MinBoostAnimSeconds)
        {
            BoostAnimAlive = false;
            _anim = Anim.Decay;
            ReleasedThisTick = true;
        }

        // The loop refresh is the last thing the original's method does, after the release arm has
        // had its say, so the tick that stops the boost animation refreshes nothing.
        if (BoostAnimAlive)
            LoopRefreshedThisTick = true;
    }
}
