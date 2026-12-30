using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>What <see cref="AssistedFlight.Steer"/> carries from one step to the next. The default
/// value is a seat the assist has not flown yet, and the first step primes it from the plane's own
/// state. Hand a fresh default to an aircraft that has just spawned, respawned or switched scheme.
/// </summary>
public struct AssistedState
{
    /// <summary>The climb angle a centred stick holds, radians, climb positive: the nose's when
    /// the stick was released, the path's at priming.</summary>
    public float HeldClimb;

    /// <summary>The nose climb rate the hold has integrated to carry its bias, rad/s.</summary>
    public float ClimbTrim;

    /// <summary>The turn rate full sideways stick asks for, rad/s: the vertical-speed loop's output.</summary>
    public float TurnCap;

    /// <summary>The flight-path angle one step ago, for the climb rate.</summary>
    public float PreviousClimb;

    /// <summary>Whether the plane counts as on its back. It changes only well past knife edge
    /// either way, so a hard turn sitting at 90 degrees of bank never flips it.</summary>
    public bool Inverted;

    /// <summary>False until the first step has read the plane.</summary>
    public bool Primed;
}

/// <summary>The Assisted control scheme's law: the stick read as a turn and a climb, and the
/// aileron, elevator and rudder that fly them. Its only output is deflections into the decoded
/// plant, and it is pure over its arguments. Design and tuning: <c>docs/assisted-flight.md</c>.</summary>
public static class AssistedFlight
{
    /// <summary>TUNE. The share of sideways travel that turns on rudder alone, wings level.</summary>
    public const float RudderBand = 0.2f;

    /// <summary>TUNE. The rudder deflection the flat turn reaches at the band's edge.</summary>
    public const float FlatRudder = 0.5f;

    /// <summary>TUNE. Roll rate asked per radian of bank error, 1/s.</summary>
    public const float BankGain = 4f;

    /// <summary>TUNE. The roll rate the bank loop asks for at most, rad/s.</summary>
    public const float MaxRollRate = 3f;

    /// <summary>TUNE. The climb rate full stick back asks for, rad/s. It is past what any elevator
    /// reaches, so full stick is full pull.</summary>
    public const float MaxClimbRate = 1.5f;

    /// <summary>TUNE. Nose climb rate asked per radian the nose sits off its target, 1/s.</summary>
    public const float HoldGain = 2f;

    /// <summary>TUNE. How far the nose target leans past the held climb per radian the path sits off it.</summary>
    public const float PathGain = 1f;

    /// <summary>TUNE. How many 1/lift_accel_rate seconds of the path's own climb rate count as
    /// already closing its error. The lean leaves a converging path alone.</summary>
    public const float PathLead = 2f;

    /// <summary>TUNE. Nose climb rate integrated per radian-second the nose sits off its target, 1/s².</summary>
    public const float TrimGain = 2f;

    /// <summary>TUNE. How hard the roll and pitch loops correct the measured body rate onto the target.</summary>
    public const float RateGain = 1f;

    /// <summary>TUNE. Turn rate cut per second for each m/s of sink below the held climb at full
    /// stick, (rad/s)/(m/s)/s.</summary>
    public const float CapGain = 0.05f;

    /// <summary>TUNE. Seconds of the vertical speed's own rate the full-stick loop adds to the sink,
    /// so it stops cutting once the path is already coming back.</summary>
    public const float CapLead = 1.5f;

    /// <summary>TUNE. How fast the turn cap rises at full stick while no surface is saturated, rad/s².
    /// Off full stick it returns to its estimate at the same rate.</summary>
    public const float CapRecover = 0.2f;

    /// <summary>TUNE. The share of its estimate the turn cap keeps however far the path sinks. A
    /// plane that cannot hold its climb wings level sinks whatever the turn, and still has to turn.</summary>
    public const float CapFloor = 0.5f;

    /// <summary>TUNE. The share of the ailerons' steady roll rate a banked turn may spend leading
    /// its own bank drift. The rest stays for closing the bank's error.</summary>
    public const float RollLead = 0.7f;

    /// <summary>20 deg: the bank beyond 90 degrees from the held level at which the plane changes sides.
    /// The level chase rolls its frame over at the same bank, so the stick and the screen change sides
    /// together. A knife-edge held within it keeps the level. TUNE.</summary>
    public const float FlipPastRad = 0.3491f;

    // Nose verticality past which bank is too ill-defined to mix a turn through or hold a climb on.
    private const float NearVerticalNoseY = 0.985f;

    // The bank's cosine past which the plane changes sides.
    private static readonly float InvertedEdge = Mathf.Sin(FlipPastRad);

    /// <summary>One step's deflections from the pilot's summed stick. Its signs are the plant's own:
    /// Roll + turns left, Pitch + climbs, Yaw + noses left. Every field other than the three
    /// deflections passes through. <paramref name="state"/> belongs to this seat.</summary>
    public static FlightInput Steer(FlightInput stick, FlightModel model, ref AssistedState state, float dt)
    {
        var stats = model.Stats;
        var att = model.Attitude;
        var path = model.VelocityDir;
        float speed = Mathf.Max(model.Speed, 1f);

        float climb = Mathf.Asin(Mathf.Clamp(path.Y, -1f, 1f));
        float bank = Mathf.Atan2(att.X.Y, att.Y.Y); // + left wing low, ±π inverted
        bool nearVertical = Mathf.Abs(att.Z.Y) > NearVerticalNoseY;

        // Steady body rate per full deflection: the plant damps torque exponentially, so a held
        // deflection settles at torque over damping.
        float damp = Mathf.Max(stats.AngMomentumDamp, 1e-3f);
        float unitRoll = 2f * stats.RollTorque * stats.RecInertia.Z * model.RollAuthorityAt(speed) / damp;
        float unitPitch = 2f * stats.PitchTorque * stats.RecInertia.X * model.PitchAuthorityAt(speed) / damp;
        float unitYaw = 2f * stats.RudderTorque * stats.RecInertia.Y * model.YawAuthorityAt(speed) / damp;
        float ceiling = Mathf.Sqrt((unitPitch * unitPitch) + (unitYaw * unitYaw));

        // Part stick scales from this until full stick has measured the real turn. The path chases
        // the nose at lift_accel_rate, and maxAOA bounds how far the nose may lead it.
        float estimate = Mathf.Min(ceiling, stats.LiftAccelRate * Mathf.Sqrt(2f * (1f - stats.MaxAoaCos)));
        if (!state.Primed)
            state = new AssistedState { HeldClimb = climb, TurnCap = estimate, PreviousClimb = climb, Primed = true };
        float climbRate = dt > 0f ? (climb - state.PreviousClimb) / dt : 0f;
        state.PreviousClimb = climb;
        // Read off the bank, not the up axis. A loop pitching through vertical flips the bank at
        // once, where the up axis only creeps through zero.
        float cos = Mathf.Cos(bank), sin = Mathf.Sin(bank);
        if (Mathf.Abs(cos) > InvertedEdge)
            state.Inverted = cos < 0f;
        bool inverted = state.Inverted;
        var rates = model.PhysicalBodyRates;

        float sx = Mathf.Clamp(stick.Roll, -1f, 1f);
        float sy = Mathf.Clamp(stick.Pitch, -1f, 1f);
        float travel = Mathf.Abs(sx);
        float bankShare = travel > RudderBand ? (travel - RudderBand) / (1f - RudderBand) : 0f;
        float flatShare = Mathf.Min(travel / RudderBand, 1f) * (1f - bankShare);
        bool pulling = sy != 0f;
        bool holding = !pulling && !nearVertical;

        // With the nose off level a turn drifts the bank at tan(pitch) times its rate. The banked
        // turn stops at the drift the ailerons can lead.
        float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - (att.Z.Y * att.Z.Y)));
        float led = RollLead * unitRoll * flat / Mathf.Max(Mathf.Abs(att.Z.Y), 1e-3f);

        // The turn asked for, in world terms: the flat rudder turn at the band's edge, blending into
        // the cap at full stick. The bank tilts as a real wing would carry that turn.
        float bankTurn = Mathf.Min(bankShare * state.TurnCap, led);
        float turn = Mathf.Sign(sx) * ((flatShare * FlatRudder * unitYaw) + bankTurn);
        float bankTarget = Mathf.Sign(sx) * Mathf.Atan(speed * bankTurn / stats.Gravity);

        // On its back with the stick held, the plane stays over and the stick is the screen's. The
        // level chase shows the world upside down there, so stick left is a world turn to the right.
        // Only a centred stick rolls it upright.
        if (inverted && (pulling || sx != 0f))
        {
            turn = -turn;
            bankTarget = Wrap(Mathf.Pi + bankTarget);
        }
        // A yawed nose reads as bank by tan(pitch), so the bank loop fades with the nose's cosine.
        float rollRate = flat * Mathf.Clamp(BankGain * Wrap(bankTarget - bank), -MaxRollRate, MaxRollRate);

        // The roll leads the drift, or a steep climbing turn tips past knife edge and changes sides.
        if (!nearVertical)
        {
            float drift = ((rates.X * sin) + (rates.Y * cos)) * -att.Z.Y / flat;
            rollRate = Mathf.Clamp(rollRate - drift, -MaxRollRate, MaxRollRate);
        }
        float roll = Deflect(rollRate + (RateGain * (rollRate - rates.Z)), unitRoll);

        // The climb asked for: a held stick's rate, or a centred stick's hold on the angle it was left at.
        float climbAsk;
        float noseClimb = Mathf.Asin(Mathf.Clamp(-att.Z.Y, -1f, 1f));
        if (holding)
        {
            // The loop closes on the nose. The path ignores a nose inside liftAOAs' low edge, so a
            // loop on the path alone cycles across that dead band. The lean takes only the error
            // the path is not already closing, or a release would pull the nose past the held angle.
            float error = state.HeldClimb - climb;
            float unclosed = error - (PathLead * climbRate / Mathf.Max(stats.LiftAccelRate, 0.1f));
            float lean = Mathf.Clamp(unclosed, Mathf.Min(error, 0f), Mathf.Max(error, 0f));
            float noseTarget = state.HeldClimb + (PathGain * lean);
            climbAsk = (HoldGain * (noseTarget - noseClimb)) + state.ClimbTrim;
            state.ClimbTrim = Mathf.Clamp(state.ClimbTrim + (TrimGain * (noseTarget - noseClimb) * dt), -MaxClimbRate, MaxClimbRate);
        }
        else
        {
            climbAsk = sy * MaxClimbRate;
            // The nose's climb, not the path's: the path lags a pull, and a hold on it swings the nose back.
            state.HeldClimb = noseClimb;
        }

        // World turn and climb onto body pitch and yaw through the bank, which holds on its back
        // too. Near vertical the rudder alone turns, so sideways stick is never dead. A pull held
        // on its back is the plane's own, so a loop flies on, and the turn mixes in beside it.
        float pitchRate, yawRate;
        if (nearVertical)
        {
            pitchRate = climbAsk;
            yawRate = inverted ? 0f : turn;
        }
        else if (inverted && pulling)
        {
            pitchRate = climbAsk + (turn * sin);
            yawRate = turn * cos;
        }
        else
        {
            pitchRate = (climbAsk * cos) + (turn * sin);
            yawRate = (turn * cos) - (climbAsk * sin);
        }

        float pitchRaw = (pitchRate + (RateGain * (pitchRate - rates.X))) / Mathf.Max(unitPitch, 1e-4f);
        float yawRaw = yawRate / Mathf.Max(unitYaw, 1e-4f);
        bool saturated = Mathf.Abs(pitchRaw) > 1f || Mathf.Abs(yawRaw) > 1f;

        // Full stick is the hardest turn that holds height, so the vertical-speed loop moves its
        // turn rate both ways. A surface saturating at part stick may only cut it.
        float excess = speed * (Mathf.Sin(climb) - Mathf.Sin(state.HeldClimb)); // m/s above the held climb
        excess += CapLead * speed * Mathf.Cos(climb) * climbRate;
        float floor = CapFloor * estimate;
        if (holding && bankShare >= 1f)
        {
            float rise = saturated ? 0f : CapRecover;
            state.TurnCap = Mathf.Clamp(state.TurnCap + (((CapGain * excess) + rise) * dt), floor, ceiling);
        }
        else if (holding && bankShare > 0f && saturated)
        {
            state.TurnCap = Mathf.Clamp(state.TurnCap + (CapGain * Mathf.Min(excess, 0f) * dt), floor, ceiling);
        }
        else
        {
            state.TurnCap = Mathf.MoveToward(state.TurnCap, estimate, CapRecover * dt);
        }

        var output = stick;
        output.Roll = roll;
        output.Pitch = Mathf.Clamp(pitchRaw, -1f, 1f);
        // The separate yaw input lands after the loops, and no loop reads yaw back to fight it.
        output.Yaw = Mathf.Clamp(Mathf.Clamp(yawRaw, -1f, 1f) + stick.Yaw, -1f, 1f);
        return output;
    }

    // A rate as a deflection on an axis whose full travel buys `unit`. With no authority at this
    // speed the axis takes full travel toward the rate.
    private static float Deflect(float rate, float unit) =>
        unit > 1e-4f ? Mathf.Clamp(rate / unit, -1f, 1f) : Mathf.Sign(rate);

    private static float Wrap(float angle) => Mathf.Wrap(angle, -Mathf.Pi, Mathf.Pi);
}
