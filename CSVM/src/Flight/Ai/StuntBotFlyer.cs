using System.Diagnostics;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>
/// A stunt race bot's hands on the stick through a course entry, a remake-only prototype (#322). They
/// fly the entry's fitted line (<see cref="DangerZoneRibbon.ForEntry"/>) on the flight model where the
/// rail bots ride it: lead-in start, opening, run-out end, as straights. Each step they bank and pull,
/// in proportion, toward a point on the line a few seconds of flight ahead (<see cref="LookAheadS"/>).
/// Past the run-out's end, or past the opening with the entry not cleared, they let go, and
/// <see cref="StuntBotObjective"/> steers the next try. The lever idles while the aim lies inside the
/// plane's turn circle, and while the plane is too fast for the bend after.
/// </summary>
public sealed class StuntBotFlyer
{
    /// <summary>How far ahead along its line the bot aims: seconds of its own speed, and the least, metres.
    /// Its height is read nearer, <see cref="HeightAheadS"/>, so a slope is held to the opening rather
    /// than flattened out early.</summary>
    public const float LookAheadS = 2f;

    public const float LookAheadMinM = 150f;

    public const float HeightAheadS = 0.8f;

    public const float HeightAheadMinM = 60f;

    /// <summary>How far past an opening's plane the bot still counts as short of it, metres: an entry's
    /// clearing reaches its hands a step late.</summary>
    public const float MissedPastM = 20f;

    /// <summary>The deceleration the lever rule counts on from an idle lever, m/s². It sets how far
    /// before an opening the bot brakes for the bend after it. An assumed figure, not a measured one.</summary>
    public const float BrakeMps2 = 4f;

    // The closing law's gain per unit of body-frame error, bank and pull, and the most it pushes.
    private const float BankGain = 3f;
    private const float PullGain = 3f;
    private const float MostPush = 0.7f;

    // The share of the stall speed the lever never idles under. The share of a bend's corner speed braked
    // to. A plane turning at its full figure cannot also descend onto the opening, so it takes less.
    private const float StallMargin = 1.3f;
    private const float CornerShare = 0.75f;

    // How fast the standing height error trims the aim, per second, and the most trim, metres. Holding
    // the line takes a stick off neutral. A proportional pull alone leaves that as a 10 to 20 m offset.
    // ⚠ Trimmed only near the line: wound up on a descent, it put a bot 17 m under the opening.
    private const float TrimPerS = 0.2f;
    private const float MostTrimM = 15f;
    private const float TrimWithinM = 15f;

    // #322 research: a bridge's heights are laid for the rail, packed where its cubic puts them. The
    // hands re-lay them: straight toward the entry line's height at a slope the plane holds, met
    // PlanMeetM short of the opening. Then they ride that line, where the rail's hand-over reads it.
    private const float PlanSlope = 0.3f;
    private const float PlanMeetM = 200f;

    private DangerZoneRibbon? _preparedLine;
    private (float FromS, float FromY, float ToS, float ToY, float Slope)? _plan;
    private DangerZoneRibbon? _preparedNext;
    private float _cornerSpeed = float.PositiveInfinity;
    private float _heightTrim;

    /// <summary>The ribbon being flown, or null when the hands are off the stick: the entry's line, or the
    /// objective's bridge onto it. Its last two vertices are the opening and the run-out end. Set when the
    /// objective starts a run; the hands let go of it themselves (<see cref="Next"/>).</summary>
    public DangerZoneRibbon? Line { get; set; }

    /// <summary>#322 research: the entry a bridge leads onto, whose height the hands' plan meets.</summary>
    public DangerZoneRibbon? Entry { get; set; }

    /// <summary>The entry's line after that, or null: the bend into it sets the corner speed.</summary>
    public DangerZoneRibbon? NextLine { get; set; }

    /// <summary>Whether the flown entry has been cleared. Past the opening uncleared, the hands let go.</summary>
    public bool Cleared { get; set; }

    /// <summary>The turn the plane holds at full lever, m/s² (<see cref="StuntBotObjective.TurnAccelFor"/>),
    /// which sizes the turn circle the lever rule reads. Infinite, the lever is always full.</summary>
    public float TurnMps2 { get; init; } = float.PositiveInfinity;

    /// <summary>#322 research: this bot's own look-ahead, seconds; a longer one cuts the bends wider.</summary>
    public float LookAhead { get; init; } = LookAheadS;

    /// <summary>#322 research: the fullest lever these hands open, the bot's form for the race.</summary>
    public float MaxLever { get; init; } = 1f;

    /// <summary>#322 research: seconds left of a late turn-in, the wings held level, and of a lift off the lever.</summary>
    public float LateS { get; set; }

    public float LiftS { get; set; }

    /// <summary>#322 research: the racer on this bot's deepest predicted conflict, or null.</summary>
    public (Vector3 Position, Vector3 Velocity)? Intruder { get; set; }

    /// <summary>#322 research: the miss inside which the hands swing wide of it, metres. 0 swings never.</summary>
    public float BubbleM { get; init; }

    /// <summary>#322 research: steps the hands swung their aim wide of a racer, since the count was read.</summary>
    public int Swerves { get; set; }

    /// <summary>Stopwatch ticks spent in <see cref="Next"/> over <see cref="Steps"/> steps, for the cost per bot step.</summary>
    public long StepTicks { get; private set; }

    public int Steps { get; private set; }

    /// <summary>How far the plane stood off its line, flat, metres, and above it, at the last step: a suite's reading.</summary>
    public float Off { get; private set; }

    public float Above { get; private set; }

    /// <summary>#322 research: the plan's rise and slope, and how far above its planned height the plane stood, at the last step.</summary>
    public string PlanNote => _plan is { } p ? $"plan rise {p.ToY - p.FromY:0} m over {p.ToS - p.FromS:0} m at {p.Slope:0.00}, {PlanAbove:0} m above it, {_planEnd:0} m above the plan's end height" : "no plan";

    public float PlanAbove { get; private set; }

    private float _planEnd;

    /// <summary>Why the hands last let go of a line, for the log.</summary>
    public string LetGo { get; private set; } = "";

    /// <summary>Lets go of the line: a crash's return.</summary>
    public void Reset() => Line = null;

    /// <summary>One sim step's stick and lever for the live plane <paramref name="live"/>, or null with the
    /// hands off the stick. Pure over the plane's state and the lines, so a fixed-dt run is deterministic.</summary>
    public FlightInput? Next(FlightModel live, float dt)
    {
        long start = Stopwatch.GetTimestamp();
        Steps++;
        if (Line is not { } line || line.Segments.Count < 2)
        {
            return null;
        }

        // #322 research: a mistake drawn for this leg. A late turn-in holds the wings level, a lift
        // idles the lever, each for its seconds.
        if (LateS > 0f)
        {
            LateS -= dt;
            return new FlightInput { Throttle = MaxLever };
        }

        if (!ReferenceEquals(line, _preparedLine) || !ReferenceEquals(NextLine, _preparedNext))
        {
            _preparedLine = line;
            _preparedNext = NextLine;
            _cornerSpeed = CornerSpeed();
            _plan = null;
            if (!line.IsCourseEntry)
            {
                var laid = new Track(line);
                float from = laid.Along(live.Position);
                float to = laid.InM - PlanMeetM;
                if (to > from + 1f)
                {
                    float toY = EntryHeight(laid, to);
                    float slope = Mathf.Max(PlanSlope, Mathf.Abs(toY - live.Position.Y) / (to - from));
                    _plan = (from, live.Position.Y, to, toY, slope);
                }
            }
        }

        var track = new Track(line);
        float s = track.Along(live.Position);
        if (s >= track.TotalM || (!Cleared && s > track.InM + MissedPastM))
        {
            LetGo = s >= track.TotalM ? "past the run-out" : $"past the opening uncleared, {Off:0} m off the line, {Above:0} m above it";
            Line = null;
            return null;
        }

        var aim = Aim(track, s, live, dt);
        if (BubbleM > 0f && Intruder is { } other)
        {
            var wide = AiPilot.AvoidAim(aim, live.Position, live.VelocityDir * live.Speed, other.Position, other.Velocity, BubbleM);
            Swerves += wide != aim ? 1 : 0;
            aim = wide;
        }

        var input = Closing(live, aim);
        input.Throttle = LiftS > 0f ? 0f : Lever(live, track, aim);
        LiftS -= dt;
        StepTicks += Stopwatch.GetTimestamp() - start;
        return input;
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    // The closing law: bank toward the aim's lateral error and pull toward its vertical one, in proportion,
    // the error read off the nose. ⚠ Not off the velocity: that loop lags the stick and porpoises.
    private static FlightInput Closing(FlightModel model, Vector3 aim)
    {
        var att = model.Attitude;
        var to = aim - model.Position;
        var dir = to.LengthSquared() > 1f ? to.Normalized() : -att.Z;
        return new FlightInput
        {
            Roll = Mathf.Clamp(-dir.Dot(att.X) * BankGain, -1f, 1f),
            Pitch = Mathf.Clamp(dir.Dot(att.Y) * PullGain, -MostPush, 1f),
        };
    }

    // Where the bot aims: the point on the track a look-ahead past its own place at `s`. Standing farther
    // off than that, it aims as far ahead as it is off, so it meets the line at 45 degrees at most.
    private Vector3 Aim(in Track track, float s, FlightModel live, float dt)
    {
        var on = track.PointAt(s);
        Off = Flat(live.Position - on).Length();
        Above = live.Position.Y - on.Y;
        float ahead = Mathf.Max(LookAhead * live.Speed, LookAheadMinM);
        float heightAhead = Mathf.Max(HeightAheadS * live.Speed, HeightAheadMinM);

        // ⚠ Short of the opening the aim goes no farther than it. On the turned run-out it drew the plane
        // off the lead-in over the last 150 m, to pass 20 m beside the gate.
        float cap = s < track.InM ? track.InM : track.TotalM;
        var aim = track.PointAt(Mathf.Min(s + Mathf.Max(ahead, Off), cap));

        // The standing height error, under the line positive, trims the aim's height while the plane is near it.
        if (Mathf.Abs(Above) < TrimWithinM)
        {
            _heightTrim = Mathf.Clamp(_heightTrim - (Above * TrimPerS * dt), -MostTrimM, MostTrimM);
        }

        PlanAbove = live.Position.Y - Height(track, s);
        _planEnd = _plan is { } p ? live.Position.Y - p.ToY : 0f;
        aim.Y = Height(track, Mathf.Min(s + heightAhead, cap)) + _heightTrim;
        return aim;
    }

    // The track's height at `s`, or the hands' re-laid bridge height short of where it meets the line.
    private float Height(in Track track, float s)
    {
        if (_plan is not { } p)
        {
            return track.PointAt(s).Y;
        }

        if (s >= p.ToS)
        {
            return EntryHeight(track, s);
        }

        float rise = p.ToY - p.FromY;
        return p.FromY + (Mathf.Sign(rise) * Mathf.Min(Mathf.Abs(rise), p.Slope * Mathf.Max(0f, s - p.FromS)));
    }

    // The entry line's height nearest the track's point at `s`, or the track's own without an entry.
    private float EntryHeight(in Track track, float s)
    {
        var point = track.PointAt(s);
        if (Entry is not { } entry)
        {
            return point.Y;
        }

        var (segment, t) = entry.NearestTo(point, 5f);
        return entry.PointAt(segment, t).Y;
    }

    // The speed the plane can take the bend from this line's opening into the next at, on a circle through
    // both openings. Infinite with no next line or no bend. A drop into the next opening sets no speed:
    // a push-over rule on gravity's arc measured no better (#322 research, run 11).
    private float CornerSpeed()
    {
        if (float.IsPositiveInfinity(TurnMps2) || Line is not { } line || NextLine is not { Opening: { } next } after)
        {
            return float.PositiveInfinity;
        }

        var here = new Track(line).Opening;
        var leg = Flat(next - here);
        float length = leg.Length();
        if (length < 1f)
        {
            return float.PositiveInfinity;
        }

        leg /= length;
        var outWay = Flat(line.End(true) - here).Normalized();
        var inWay = Flat(next - after.End(false)).Normalized();
        float turn = Mathf.Min(outWay.AngleTo(leg) + leg.AngleTo(inWay), Mathf.Pi);
        return turn < 0.05f ? float.PositiveInfinity : CornerShare * Mathf.Sqrt(TurnMps2 * length / (2f * Mathf.Sin(turn / 2f)));
    }

    // Idle while the aim lies inside the turn circle flown at this speed on its side, where a full lever
    // would circle it. Idle too when faster than the bend after the opening allows, within braking
    // distance of it. Else full, and always full under the stall margin. A bend on the ribbon in hand sets
    // no speed: braking for the bridge's tightest bend measured no better (#322 research, run 11).
    private float Lever(FlightModel model, in Track track, Vector3 aim)
    {
        if (float.IsPositiveInfinity(TurnMps2) || model.Speed < model.StallSpeed * StallMargin)
        {
            return 1f;
        }

        if (model.Speed > _cornerSpeed)
        {
            float braking = ((model.Speed * model.Speed) - (_cornerSpeed * _cornerSpeed)) / (2f * BrakeMps2);
            if (Flat(track.Opening - model.Position).Length() < braking)
            {
                return 0f;
            }
        }

        if (MaxLever < 1f)
        {
            return MaxLever * Full(model, aim);
        }

        return Full(model, aim);
    }

    // The lever rule's turn-circle half: full unless the aim lies inside the turn circle.
    private float Full(FlightModel model, Vector3 aim)
    {

        var heading = new Vector2(model.VelocityDir.X, model.VelocityDir.Z);
        var to = new Vector2(aim.X - model.Position.X, aim.Z - model.Position.Z);
        if (heading.LengthSquared() < 1e-6f || to.LengthSquared() < 1f)
        {
            return 1f;
        }

        float radius = model.Speed * model.Speed / TurnMps2;
        return to.LengthSquared() >= 2f * radius * Mathf.Abs(heading.Normalized().Cross(to)) ? 1f : 0f;
    }

    // A ribbon's vertices as flat straights, parameterised in flat metres from the first. The opening is the
    // last vertex but one, the run-out end the last. Beyond either end it runs on level along that end's
    // way. It is built afresh each step, a few vertices, so a moving gate's drift is read.
    private readonly struct Track
    {
        private readonly Vector3[] _v;
        private readonly float[] _cum;

        public Track(DangerZoneRibbon line)
        {
            _v = new Vector3[line.Segments.Count + 1];
            for (int i = 0; i < line.Segments.Count; i++)
            {
                _v[i] = line.PointAt(i, 0f);
            }

            _v[^1] = line.End(true);
            _cum = new float[_v.Length];
            for (int i = 1; i < _v.Length; i++)
            {
                _cum[i] = _cum[i - 1] + Mathf.Max(Flat(_v[i] - _v[i - 1]).Length(), 1f);
            }
        }

        public Vector3 Opening => _v[^2];

        public float InM => _cum[^2];

        public float TotalM => _cum[^1];


        // The flat metres along the track of `pos`'s nearest point, past either end along the end's straight.
        public float Along(Vector3 pos)
        {
            float best = float.MaxValue;
            float along = 0f;
            for (int i = 1; i < _v.Length; i++)
            {
                var d = Flat(_v[i] - _v[i - 1]);
                float length = _cum[i] - _cum[i - 1];
                float t = Flat(pos - _v[i - 1]).Dot(d) / length;
                t = Mathf.Clamp(t, i == 1 ? float.NegativeInfinity : 0f, i == _v.Length - 1 ? float.PositiveInfinity : length);
                float distance = Flat(pos - _v[i - 1] - (d * (t / length))).LengthSquared();
                if (distance < best)
                {
                    best = distance;
                    along = _cum[i - 1] + t;
                }
            }

            return along;
        }

        public Vector3 PointAt(float s)
        {
            if (s <= 0f)
            {
                return _v[0] + (Flat(_v[1] - _v[0]).Normalized() * s);
            }

            for (int i = 1; i < _v.Length; i++)
            {
                if (s <= _cum[i])
                {
                    return _v[i - 1].Lerp(_v[i], (s - _cum[i - 1]) / (_cum[i] - _cum[i - 1]));
                }
            }

            return _v[^1] + (Flat(_v[^1] - _v[^2]).Normalized() * (s - TotalM));
        }
    }
}
