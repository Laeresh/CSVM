using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Net;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>What a stunt race bot does this step, in <see cref="StuntBotObjective"/>'s words.</summary>
public enum StuntBotLeg
{
    /// <summary>No zone is left that it can fly, and it holds its course.</summary>
    None,

    /// <summary>It steers freely for the lead-in point short of the next zone's entry.</summary>
    Steer,

    /// <summary>It flies the zone's ribbon, from the approach through the rail to the exit.</summary>
    Run,

    /// <summary>It fluffed the zone: it passes over the entry and comes round to fly it again.</summary>
    Fluff,
}

/// <summary>How a stunt race bot's order starts a run, if it does.</summary>
public enum StuntBotStart
{
    /// <summary>It starts none.</summary>
    None,

    /// <summary>The pilot approaches the ribbon's entry and locks on there (<see cref="AiPilot.FlyDangerZone"/>).</summary>
    Approach,

    /// <summary>The pilot locks onto a course entry's line where it passes nearest, at once
    /// (<see cref="AiPilot.RejoinDangerZone"/>).</summary>
    Join,
}

/// <summary>A stunt race bot's order: its leg, the course index of its zone and the point it steers
/// for. A run also names the ribbon end it enters from.</summary>
public readonly record struct StuntBotOrder(StuntBotLeg Leg, int Zone, Vector3 Point, bool FarEnd, string Why)
{
    /// <summary>How this step starts a run, which the pilot takes as its danger-zone run.</summary>
    public StuntBotStart Start { get; init; }

    /// <summary>The ribbon a started run flies: the zone's route, with a lead-in before its entry where
    /// the zone needs one (<see cref="StuntBotObjective.LeadInFor"/>).</summary>
    public DangerZoneRibbon? Ribbon { get; init; }
}

/// <summary>
/// One stunt race bot's way round the course, a remake-only rule, since the original seats no bots.
/// It takes next the open zone whose lead-in point is nearest, or a course's next entry, and holds it
/// until a try ends. Between zones it steers freely for that point, short of the zone's nearer ribbon
/// end. Inside the approach cone its pilot runs the zone's ribbon at the plane's top speed. Its tier
/// sets the odds of fluffing a zone, passing over its entry and coming round again.
/// Values: docs/org/aiPilot.md "Stunt race bots".
/// </summary>
public sealed class StuntBotObjective
{
    /// <summary>Remake-only rule: how far short of a zone's entry, along its ribbon, the lead-in
    /// point stands, metres.</summary>
    public const float LeadInM = 600f;

    /// <summary>Remake-only rule: how far out from the entry the approach cone reaches, metres.</summary>
    public const float ConeReachM = 900f;

    /// <summary>Remake-only rule: the cone's half angle about the ribbon's line into the entry, degrees.
    /// The bot's track must also point within it of the entry.</summary>
    public const float ConeHalfAngleDeg = 30f;

    /// <summary>Remake-only rule: how far above the entry the bot cruises while far from the lead-in
    /// point, metres. It comes down to the entry's height over the last <see cref="LeadInM"/>.</summary>
    public const float CruiseAboveM = 150f;

    /// <summary>Remake-only rule: how far above a fluffed zone's entry the bot passes, metres.</summary>
    public const float FluffAboveM = 100f;

    /// <summary>Remake-only rule: the step and first length of a bot's lead-in, metres. A lead-in is a
    /// straight before a zone's entry on its first chord's line (<see cref="LeadInFor"/>).</summary>
    public const float LeadInStepM = 50f;

    /// <summary>Remake-only rule: the longest straight a bot's run may add before an entry, metres.
    /// Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float MaxLeadInM = 300f;

    /// <summary>Remake-only rule: the most a bot's own approach line turns off the ribbon's line,
    /// either way, degrees (<see cref="Spread"/>). It stays well inside the cone's half angle.
    /// Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float ApproachSpreadDeg = 15f;

    /// <summary>Remake-only rule: how far a bot's own lead-in may stand either side of
    /// <see cref="LeadInM"/>, metres (<see cref="Spread"/>). Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float LeadInSpreadM = 150f;

    /// <summary>The shortest lead-in <see cref="Spread"/> draws, metres.</summary>
    public const float ShortestLeadInM = LeadInM - LeadInSpreadM;

    /// <summary>The order's reason while a bot steers in along its line, rather than going round.</summary>
    public const string SteersIn = "steers for the zone";

    /// <summary>Remake-only rule: how far ahead along its approach line a bot aims, metres. It is longer
    /// than any plane's turn radius, so the bot settles onto the line rather than circling a point on it.
    /// A bot farther off the line than this aims as far ahead as it is off, meeting the line at 45 degrees.
    /// Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float LookAheadM = 400f;

    /// <summary>Remake-only rule: the fastest lock state <see cref="RailClears"/> flies from, m/s. A bot
    /// must lock no faster, or it outruns the check. Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float TopLockSpeedMps = 135f;

    /// <summary>Remake-only rule: a U-turn's width, metres, twice the widest turn radius a bot flies under
    /// the 90 degree order. A bot going round turns in no nearer the entry than the shortest lead-in plus
    /// this width. Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float UTurnWidthM = 375f;

    /// <summary>Remake-only rule: the least of a course entry's line a bot joins short of its gate,
    /// metres. The rail closes a lock-range offset within it, so the bot meets the gate on the line.</summary>
    public const float JoinRailM = 150f;

    /// <summary>Remake-only rule: the tightest turn a bridge to a course entry may take, metres (#281).
    /// A 4 g turn at the decoded rail's 69.3 m/s cruise is 126 m. A faster bot's rail slows for it
    /// (<see cref="DangerZoneRail.CornerSpeed"/>).</summary>
    public const float BridgeRadiusM = 125f;

    /// <summary>Remake-only rule: the farthest a course entry's opening may stand for a bridge, metres.
    /// A course's gates stand 250 to 500 m apart.</summary>
    public const float BridgeReachM = 700f;

    /// <summary>Remake-only rule: the share of its tier's <see cref="FluffChance"/> a bot fluffs a course
    /// entry with. A course has some twenty entries to a Danger Zone run's five.</summary>
    public const float CourseFluffShare = 0.25f;

    /// <summary>Remake-only rule: every bot's lever between zones is full, whatever its tier.</summary>
    public const float CruiseThrottle = 1f;

    /// <summary>Remake-only rule: the rate a bot's rail walks its speed toward its cruise, 10 mph per
    /// second. The decoded rail's, five times this, reads as braking at a lock. Rule:
    /// docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float RailRampMps2 = 4.4704f;

    /// <summary>Remake-only rule: the rate a bot's rail sheds speed for a bend ahead or above its cruise,
    /// about 1 g, under half the decoded rail's. Rule: docs/org/aiPilot.md "Stunt race bots".</summary>
    public const float RailBrakeMps2 = 10f;

    // How finely a join looks for the line's nearest point, metres.
    private const float JoinSearchStepM = 5f;

    // How finely a bridge is laid and checked, metres, and how many steps its world cast waits after a block.
    private const float BridgeStepM = 20f;
    private const int BridgeRecastSteps = 15;

    // Remake-only rule: the sine of the bearing off the track's reverse inside which an aim counts as
    // dead astern, 30 degrees. Rule: docs/org/aiPilot.md "Stunt race bots".
    private const float AsternSin = 0.5f;

    // Remake-only rule: how far below level the diving lock state RailClears flies points, degrees.
    private const float LockPitchDeg = 20f;

    // How long one checked rail run may last before it counts as a miss, sim steps.
    private const int RailCheckSteps = 3600;

    // Remake-only rule: the lock states RailClears flies from. The bearings off the ribbon's line stay in
    // the cone's half angle.
    private static readonly float[] LockBearingsDeg = { -30f, -15f, 0f, 15f, 30f };
    private static readonly float[] LockSpeedsMps = { 60f, 90f, TopLockSpeedMps };

    // The handle lengths a bridge's cubic tries, as shares of the bot's reach to the opening.
    private static readonly float[] BridgeHandleShares = { 0.4f, 0.3f, 0.5f };

    // Remake-only: how far off a gate's axis, degrees, a bridge may cross it, least first. A 40 m gate
    // cut at 30 degrees is still 35 m wide across the bot's track.
    private static readonly float[] BridgeCutsDeg = { 0f, 15f, 30f };

    private readonly Random _rng;
    private int _zone = -1;
    private bool _farEnd;
    private DangerZoneRibbon? _route;
    private bool _fluffing;
    private bool _running;
    private HashSet<(DangerZoneRibbon, bool)>? _unlisted;

    // Whether the bot flies in along its approach line or out along it. A try's first steer decides it.
    // Then the side a turn past 90 degrees is held to, or 0, and the try's last such side.
    private bool? _inbound;
    private int _turnSide;
    private int _lastSide;

    // Steps until a bridge's world cast may run again (Bridge).
    private int _bridgeWait;

    /// <summary>A bot of tier <paramref name="tier"/> whose fluffs draw on <paramref name="rng"/>.</summary>
    public StuntBotObjective(NetBotSkill tier, Random rng)
    {
        Tier = tier;
        _rng = rng ?? throw new ArgumentNullException(nameof(rng));
    }

    public NetBotSkill Tier { get; }

    /// <summary>The run from each zone end, <see cref="RunsFrom"/>'s table, shared by every bot of a
    /// session. Without one every end runs its own route.</summary>
    public RunTable? Runs { get; init; }

    /// <summary>This bot's own approach to every zone: its line's turn off the ribbon's line, degrees,
    /// and its lead-in, metres. A field is given one each (<see cref="Spread"/>), so its bots do not fly
    /// one path. The default is the ribbon's own line and <see cref="LeadInM"/>.</summary>
    public (float BearingDeg, float LeadInM) Approach { get; init; } = (0f, LeadInM);

    /// <summary>The U-turn width a bot going round allows for, metres: <see cref="UTurnWidthM"/>. At 0 it
    /// turns in at its own lead-in, which a test's control flies to show it goes round again.</summary>
    public float UTurnWidth { get; init; } = UTurnWidthM;

    /// <summary>Whether a run may not enter a route from the end named, for now, as it may not from a
    /// refused one. Null shuts none. StuntRaceBots shuts an end that cannot see a structure to shoot.</summary>
    public Func<DangerZoneRibbon, bool, bool>? Shut { get; set; }

    /// <summary>Whether the world blocks the bot flown down the straight between two points at the
    /// attitude, the third. A bot joins a course entry's line, or bridges to it, only where that is
    /// clear, since the rail it joins has no crash check. Null blocks nothing.</summary>
    public Func<Vector3, Vector3, Basis, bool>? Blocked { get; set; }

    /// <summary>The odds of fluffing each try at a zone: a remake-only rule, 0.05 for an ace, 0.2 for a
    /// veteran and 0.35 for a novice.</summary>
    public float FluffChance => Tier switch
    {
        NetBotSkill.Ace => 0.05f,
        NetBotSkill.Veteran => 0.2f,
        _ => 0.35f,
    };

    /// <summary>The rail pace of a bot flying <paramref name="stats"/>, walked to at
    /// <see cref="RailRampMps2"/> and <see cref="RailBrakeMps2"/>. Its cruise is the plane's level top
    /// speed at full lever on the AI force path (<see cref="FlightModel.LevelTopSpeed"/>). It takes a bend
    /// at the plane's own turn (<see cref="TurnAccelFor"/>).</summary>
    public static DangerZoneRail.Pace RailPaceFor(PlaneStats stats)
    {
        float top = FlightModel.LevelTopSpeed(stats, aiForcePath: true);
        return new(top, RailRampMps2, RailBrakeMps2, TurnAccelFor(stats, top));
    }

    /// <summary>The turn a bot's plane holds at full lever under an order held 90 degrees off its track,
    /// m/s². It is the mean v² over the radius flown after the turn's first quarter. Flown on the AI force
    /// path from level flight at <paramref name="topSpeedMps"/>, for at most two minutes.</summary>
    public static float TurnAccelFor(PlaneStats stats, float topSpeedMps)
    {
        var model = new FlightModel(stats, aiForcePath: true);
        model.Reset(new Vector3(0f, 500f, 0f), Basis.Identity, topSpeedMps, CruiseThrottle);
        var pilot = new AiPilot
        {
            TargetAltitude = 500f,
            CruiseThrottle = CruiseThrottle,
            Machine = new AiModeMachine(new Random(1)),
        };
        float Track() => Mathf.Atan2(model.VelocityDir.X, model.VelocityDir.Z);
        float dt = GameClock.FixedDt;
        float turned = 0f;
        float path = 0f;
        float speedSq = 0f;
        int samples = 0;
        float last = Track();
        for (int i = 0; i < Mathf.RoundToInt(120f / dt) && Mathf.Abs(turned) < 2f * Mathf.Tau; i++)
        {
            pilot.TargetHeadingDeg = AiPilot.HeadingDegOf(new Basis(Vector3.Up, -Mathf.Pi / 2f) * model.VelocityDir);
            model.Step(pilot.Next(model, dt), dt);
            turned += Mathf.Wrap(Track() - last, -Mathf.Pi, Mathf.Pi);
            last = Track();
            if (Mathf.Abs(turned) > Mathf.Pi / 2f)
            {
                path += model.Speed * dt;
                speedSq += model.Speed * model.Speed;
                samples++;
            }
        }

        float radius = path / Mathf.Max(Mathf.Abs(turned) - (Mathf.Pi / 2f), 1e-3f);
        return samples > 0 && radius > 1f ? speedSq / samples / radius : float.PositiveInfinity;
    }

    /// <summary>One bot's own approach, drawn on <paramref name="rng"/>: a line within
    /// <see cref="ApproachSpreadDeg"/> of the ribbon's and a lead-in within <see cref="LeadInSpreadM"/>
    /// of <see cref="LeadInM"/>.</summary>
    public static (float BearingDeg, float LeadInM) Spread(Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        float Either() => (float)((rng.NextDouble() * 2.0) - 1.0);
        float bearing = Either() * ApproachSpreadDeg;
        return (bearing, LeadInM + (Either() * LeadInSpreadM));
    }

    /// <summary>The straight a bot's run on <paramref name="zone"/> adds before the entry, its last
    /// vertex when <paramref name="far"/> and else its first, metres. It is 0 when <see cref="RailClears"/> passes without
    /// one, else the shortest step that passes and <paramref name="blocked"/> leaves clear. It is null
    /// when none up to <see cref="MaxLeadInM"/> does, so that end is refused. The rail flies each of
    /// <paramref name="paces"/>, the decoded one when null.</summary>
    public static float? LeadInFor(StuntZone zone, bool far, Func<Vector3, Vector3, bool>? blocked, params DangerZoneRail.Pace[]? paces)
    {
        var ribbon = zone.Route ?? throw new ArgumentException($"'{zone.PathName}' has no ribbon", nameof(zone));
        DangerZoneRail.Pace[] flown = paces is { Length: > 0 } ? paces : [DangerZoneRail.Pace.Decoded];
        if (Array.TrueForAll(flown, p => RailClears(zone, ribbon, far, p)))
        {
            return 0f;
        }

        for (float metres = LeadInStepM; metres <= MaxLeadInM; metres += LeadInStepM)
        {
            var led = ribbon.WithLeadIn(far, metres);
            if (Array.TrueForAll(flown, p => RailClears(zone, led, far, p)))
            {
                // A longer straight holds this one, so a blocked straight ends the search.
                return blocked?.Invoke(led.End(far), ribbon.End(far)) == true ? null : metres;
            }
        }

        return null;
    }

    /// <summary>The ribbon a run flies from each end of each routed zone in <paramref name="zones"/>.
    /// It is the route with <see cref="LeadInFor"/>'s lead-in, or null where that end is refused. The
    /// decision does not depend on the bot, so a session makes it once for every bot. A course entry's
    /// line takes no row: it is its own run, from its first vertex only. The rail check flies each of
    /// <paramref name="paces"/>, the decoded one when none.</summary>
    public static RunTable RunsFrom(IEnumerable<StuntZone> zones, Func<Vector3, Vector3, bool>? blocked, params DangerZoneRail.Pace[]? paces)
    {
        var ends = new RunTable();
        foreach (var zone in zones)
        {
            if (zone.Route is not { } ribbon || ribbon.IsCourseEntry)
            {
                continue;
            }

            foreach (bool far in new[] { false, true })
            {
                ends[(ribbon, far)] = LeadInFor(zone, far, blocked, paces) switch
                {
                    null => null,
                    > 0f and var metres => ribbon.WithLeadIn(far, metres),
                    _ => ribbon,
                };
            }
        }

        return ends;
    }

    /// <summary>Whether the rail alone carries a pilot through both of <paramref name="zone"/>'s gates
    /// on <paramref name="ribbon"/> from the end <paramref name="far"/> names. It must from every lock
    /// state just inside the lock range: each bearing, level and diving, at each speed. The rail flies
    /// <paramref name="pace"/>, the decoded one when null.</summary>
    public static bool RailClears(StuntZone zone, DangerZoneRibbon ribbon, bool far, DangerZoneRail.Pace? pace = null)
    {
        var entry = ribbon.End(far);
        var line = ribbon.EndTangentInto(far).Normalized();
        var level = Flat(line).LengthSquared() > 1e-6f ? Flat(line).Normalized() : line;
        float cos = Mathf.Cos(Mathf.DegToRad(LockPitchDeg));
        float sin = Mathf.Sin(Mathf.DegToRad(LockPitchDeg));
        var dive = (level * cos) + (Vector3.Down * sin);
        foreach (float bearing in LockBearingsDeg)
        {
            var turn = new Basis(Vector3.Up, Mathf.DegToRad(bearing));
            foreach (var pitch in new[] { dive, level })
            {
                var heading = (turn * pitch).Normalized();
                foreach (float speed in LockSpeedsMps)
                {
                    if (!RailCarries(zone, ribbon, far, entry - (heading * (DangerZoneRibbon.LockRangeM - 1f)), heading, speed, pace))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    /// <summary>The order for a bot at <paramref name="at"/> flying <paramref name="velocity"/> over
    /// <paramref name="zones"/>, its own run's. While <paramref name="zoneRun"/> says its pilot flies
    /// a ribbon, the order holds. A zone with no ribbon is passed over, so a bot
    /// never finishes a course that has one.</summary>
    public StuntBotOrder Decide(IReadOnlyList<StuntZone> zones, Vector3 at, Vector3 velocity, bool zoneRun)
    {
        ArgumentNullException.ThrowIfNull(zones);

        // ⚠ Do not pick again while the held zone is open and no try at it ended. Two zones about as
        // near would flip the pick each step, and a fluff would hand its zone over.
        bool pick = _running || _zone < 0 || _zone >= zones.Count || zones[_zone].Completed;
        int next = pick ? Nearest(zones, at) : _zone;
        if (next < 0)
        {
            _zone = -1;
            return new StuntBotOrder(StuntBotLeg.None, -1, at, false, "has no zone left to fly");
        }

        if (zoneRun)
        {
            // On a flown course entry's exit, the next entry may be bridged already. A climbing exit runs on
            // for up to 250 m, past where a course's next gate still leaves room for a bridge (#281).
            if (_zone >= 0 && _zone < zones.Count && zones[_zone].Completed && next >= 0 && next != _zone
                && zones[next].Route is { IsCourseEntry: true } onward && Bridge(onward, at, velocity) is { } early)
            {
                _zone = next;
                PickEnd(zones[next], at);
                _running = true;
                return new StuntBotOrder(StuntBotLeg.Run, next, early.End(false), false, "bridges to the entry")
                {
                    Start = StuntBotStart.Join,
                    Ribbon = early,
                };
            }

            _running = true;
            return new StuntBotOrder(StuntBotLeg.Run, _zone, at, _farEnd, "flies the zone");
        }

        // Each pick, including one after a try ends, takes its entry afresh: the ribbon end nearer the bot.
        if (pick)
        {
            _zone = next;
            _running = false;
            _fluffing = false;
            PickEnd(zones[next], at);
        }

        var entry = _route!.End(_farEnd);
        var into = Into(_route, _farEnd);
        float along = Flat(entry - at).Dot(into);

        // A course entry's fluff passes over its gate, since a bot may join its line past the line's start.
        var over = _route.Opening ?? entry;
        if (_fluffing)
        {
            if (Flat(over - at).Dot(into) > 0f)
            {
                return new StuntBotOrder(StuntBotLeg.Fluff, next, over + (Vector3.Up * FluffAboveM), _farEnd, "fluffs the zone");
            }

            // Past the entry: the next try, from whichever end is nearer now.
            _fluffing = false;
            PickEnd(zones[next], at);
            entry = _route.End(_farEnd);
            into = Into(_route, _farEnd);
            along = Flat(entry - at).Dot(into);
        }

        var start = InCone(entry, into, along, at, velocity) ? StuntBotStart.Approach
            : CanJoin(_route, at, velocity, Blocked) ? StuntBotStart.Join
            : StuntBotStart.None;
        var ribbon = _route;
        if (start == StuntBotStart.None && Bridge(_route, at, velocity) is { } bridge)
        {
            start = StuntBotStart.Join;
            ribbon = bridge;
        }

        if (start != StuntBotStart.None)
        {
            if (_rng.NextDouble() < (_route.IsCourseEntry ? FluffChance * CourseFluffShare : FluffChance))
            {
                _fluffing = true;
                return new StuntBotOrder(StuntBotLeg.Fluff, next, over + (Vector3.Up * FluffAboveM), _farEnd, "fluffs the zone");
            }

            _running = true;
            string why = ribbon != _route ? "bridges to the entry" : start == StuntBotStart.Join ? "joins the entry's line" : "flies the zone";
            return new StuntBotOrder(StuntBotLeg.Run, next, entry, _farEnd, why)
            {
                Start = start,
                Ribbon = ribbon,
            };
        }

        var leadIn = LeadInPoint(entry, into);
        float above = CruiseAboveM * Mathf.Clamp(Flat(leadIn - at).Length() / Approach.LeadInM, 0f, 1f);
        var aim = AimOnLine(entry, Line(into), at);
        var heading = Heading(aim - at, velocity, entry - at);
        return new StuntBotOrder(StuntBotLeg.Steer, next, at + (heading * LookAheadM) + (Vector3.Up * (entry.Y + above - at.Y)), _farEnd,
            _inbound == true ? SteersIn : "goes round for the zone");
    }

    /// <summary>A crash's return, or a rerun's: the next order picks its zone afresh, after any ride
    /// the return starts.</summary>
    public void Returned() => _zone = -1;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    private static bool NearerEnd(DangerZoneRibbon ribbon, Vector3 at)
        => at.DistanceSquaredTo(ribbon.End(true)) < at.DistanceSquaredTo(ribbon.End(false));

    private static Vector3 Into(DangerZoneRibbon ribbon, bool farEnd)
    {
        var into = Flat(ribbon.EndTangentInto(farEnd));
        return into.LengthSquared() > 1e-6f ? into.Normalized() : Vector3.Zero;
    }

    // A course entry's line, the bot within lock range of it and JoinRailM or more short of its opening.
    // It must track along the line inside the cone's angle, its straight to the opening clear. The rail
    // can then take it at once.
    private static bool CanJoin(DangerZoneRibbon line, Vector3 at, Vector3 velocity, Func<Vector3, Vector3, Basis, bool>? blocked)
    {
        var into = Into(line, false);
        var track = Flat(velocity);
        if (line.Opening is not { } opening || into.LengthSquared() < 1e-6f || Flat(opening - at).Dot(into) < JoinRailM
            || track.Dot(into) < Mathf.Cos(Mathf.DegToRad(ConeHalfAngleDeg)) * track.Length())
        {
            return false;
        }

        var (segment, t) = line.NearestTo(at, JoinSearchStepM);
        return at.DistanceTo(line.PointAt(segment, t)) <= DangerZoneRibbon.LockRangeM && blocked?.Invoke(at, opening, Attitude(line, (opening - at).Normalized(), Vector3.Zero)) != true;
    }

    // The rail's attitude flying `direction` on `line` or a bridge onto it, bending toward `bend`.
    private static Basis Attitude(DangerZoneRibbon line, Vector3 direction, Vector3 bend) =>
        line.KnifeEdge ? DangerZoneRail.KnifeFrame(direction, bend) : DangerZoneRail.RailFrame(direction, bend);

    // The cubic from `a` to `d` with handles `b` and `c`, as n + 1 points.
    private static List<Vector3> Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int n)
    {
        var points = new List<Vector3>(n + 2);
        for (int i = 0; i <= n; i++)
        {
            float t = (float)i / n;
            float u = 1f - t;
            points.Add((a * (u * u * u)) + (b * (3f * u * u * t)) + (c * (3f * u * t * t)) + (d * (t * t * t)));
        }

        return points;
    }

    // Whether a bridge's points turn no tighter than BridgeRadiusM and climb or dive no steeper than
    // the line fit's slope.
    private static bool Flyable(List<Vector3> points)
    {
        for (int i = 1; i < points.Count; i++)
        {
            var chord = points[i] - points[i - 1];
            if (Mathf.Abs(chord.Y) > Flat(chord).Length() * StuntMission.MaxEntrySlope)
            {
                return false;
            }

            if (i + 1 < points.Count)
            {
                var onward = points[i + 1] - points[i];
                float turn = chord.AngleTo(onward);
                if (turn > 1e-4f && Mathf.Min(chord.Length(), onward.Length()) / turn < BridgeRadiusM)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Short of the entry inside the cone's reach and angle, and tracking toward it.
    private static bool InCone(Vector3 entry, Vector3 into, float along, Vector3 at, Vector3 velocity)
    {
        if (into.LengthSquared() < 1e-6f || along <= DangerZoneRibbon.LockRangeM || along > ConeReachM)
        {
            return false;
        }

        var toEntry = Flat(entry - at);
        float off = (toEntry - (into * along)).Length();
        float tan = Mathf.Tan(Mathf.DegToRad(ConeHalfAngleDeg));
        var track = Flat(velocity);
        return off <= along * tan
            && track.Dot(toEntry) >= Mathf.Cos(Mathf.DegToRad(ConeHalfAngleDeg)) * track.Length() * toEntry.Length();
    }

    // One rail run from a lock at `at`, flying `heading`: true once both gates have been crossed.
    private static bool RailCarries(StuntZone zone, DangerZoneRibbon ribbon, bool far, Vector3 at, Vector3 heading, float speed, DangerZoneRail.Pace? pace)
    {
        var run = new DangerZoneRun(ribbon, far);
        var rail = new DangerZoneRail(run, at, Basis.LookingAt(heading, Vector3.Up), heading * speed, speed, pace);
        bool green = false;
        bool red = false;
        var last = at;
        for (int step = 0; step < RailCheckSteps && !(green && red) && rail.Step(GameClock.FixedDt); step++)
        {
            green |= zone.GreenGate.CrossedBy(last, rail.Position, out _);
            red |= zone.RedGate.CrossedBy(last, rail.Position, out _);
            last = rail.Position;
        }

        run.Release();
        return green && red;
    }

    // A course entry's bridge, flown on the rail at once. It curves from the bot along its track into the
    // opening along the line, then takes the line's exit. Null where it turns tighter than BridgeRadiusM or
    // passes the fit's slope. Null nearer than JoinRailM, past BridgeReachM, or where Blocked strikes it.
    // ⚠ The world cast waits BridgeRecastSteps after a block: it costs a tube per chord.
    private DangerZoneRibbon? Bridge(DangerZoneRibbon line, Vector3 at, Vector3 velocity)
    {
        _bridgeWait = Math.Max(0, _bridgeWait - 1);
        if (line.Opening is not { } opening || velocity.LengthSquared() < 1f)
        {
            return null;
        }

        var arrive = (opening - line.End(false)).Normalized();
        float reach = at.DistanceTo(opening);
        if (reach < JoinRailM || reach > BridgeReachM || (opening - at).Dot(arrive) < JoinRailM)
        {
            return null;
        }

        // Square to the gate first, then cutting it at an angle toward the bot, as a pilot takes a tight course.
        List<Vector3>? points = null;
        var toward = Flat(opening - at).Normalized();
        foreach (float cut in BridgeCutsDeg)
        {
            var a = arrive.Rotated(Vector3.Up, Mathf.DegToRad(cut));
            var b = arrive.Rotated(Vector3.Up, -Mathf.DegToRad(cut));
            var cutArrive = a.Dot(toward) >= b.Dot(toward) ? a : b;
            foreach (float share in BridgeHandleShares)
            {
                points = Curve(at, at + (velocity.Normalized() * (reach * share)), opening - (cutArrive * (reach * share)), opening, Mathf.CeilToInt(reach / BridgeStepM));
                if (Flyable(points))
                {
                    break;
                }

                points = null;
            }

            if (points != null)
            {
                break;
            }
        }

        if (points == null)
        {
            return null;
        }

        points.Add(line.End(true));
        if (Blocked != null)
        {
            if (_bridgeWait > 0)
            {
                return null;
            }

            // Each chord's wings are banked as the rail's frame asks there: toward the bend, or upright on a
            // knife-edge line.
            for (int i = 1; i < points.Count; i++)
            {
                var bend = i + 1 < points.Count ? points[i + 1] - (points[i] * 2f) + points[i - 1] : Vector3.Zero;
                if (Blocked(points[i - 1], points[i], Attitude(line, (points[i] - points[i - 1]).Normalized(), bend)))
                {
                    _bridgeWait = BridgeRecastSteps;
                    return null;
                }
            }
        }

        return DangerZoneRibbon.FromPolyline(line.Name, line.Index, points, knifeEdge: line.KnifeEdge);
    }

    // Where the bot aims on its own approach line into `entry`: a point that moves with it, never a
    // fixed one. In, it is LookAheadM (or the bot's offset, if more) short of the bot's place along the
    // line; out, LookAheadM beyond it. ⚠ Do not aim at a fixed point: a bot meeting it from the side circles it.
    private Vector3 AimOnLine(Vector3 entry, Vector3 line, Vector3 at)
    {
        var to = Flat(entry - at);
        float along = to.Dot(line);
        float ahead = Mathf.Max(LookAheadM, (to - (line * along)).Length());

        // Out once it would meet the line past the entry. In past its lead-in and a U-turn past the shortest
        // lead-in, plus its offset beyond LookAheadM. A course entry drops the U-turn: a bridge takes it mid-turn.
        // ⚠ Do not drop it elsewhere: it ends that far off the line, raising `ahead`, and the bot flies out again.
        float turnIn = _route?.IsCourseEntry == true ? Approach.LeadInM : Mathf.Max(Approach.LeadInM, ShortestLeadInM + UTurnWidth);
        _inbound = _inbound switch
        {
            null or true => along - ahead >= 0f,
            false => along >= turnIn + ahead - LookAheadM,
        };
        return entry - (line * (_inbound.Value ? along - ahead : along + LookAheadM));
    }

    // The flat heading toward `aim`, at most 90 degrees off the track. ⚠ Do not order a heading astern:
    // the law barely rolls for it, and the bot flies on. A turn that wide holds its side. With the aim
    // dead astern it turns against the try's last such turn, toward `toEntry` for the first.
    private Vector3 Heading(Vector3 aim, Vector3 velocity, Vector3 toEntry)
    {
        var want = Flat(aim).Normalized();
        var track = Flat(velocity);
        if (track.LengthSquared() < 1e-6f || want.Dot(track) >= 0f)
        {
            _turnSide = 0;
            return want;
        }

        track = track.Normalized();
        if (_turnSide == 0)
        {
            float side = track.Cross(want).Y;
            int first = track.Cross(Flat(toEntry)).Y >= 0f ? 1 : -1;
            _turnSide = Mathf.Abs(side) > AsternSin ? Math.Sign(side) : (_lastSide != 0 ? -_lastSide : first);
            _lastSide = _turnSide;
        }

        return new Basis(Vector3.Up, _turnSide * Mathf.Pi / 2f) * track;
    }

    // This bot's own approach line into an entry whose ribbon runs along `into`.
    private Vector3 Line(Vector3 into) => new Basis(Vector3.Up, Mathf.DegToRad(Approach.BearingDeg)) * into;

    // The lead-in point the bot measures from, on its own line.
    private Vector3 LeadInPoint(Vector3 entry, Vector3 into) => entry - (Line(into) * Approach.LeadInM);
    // The open zone whose lead-in point is nearest, on the end and run a pick of it would take.
    private int Nearest(IReadOnlyList<StuntZone> zones, Vector3 at)
    {
        int best = -1;
        float bestSq = float.PositiveInfinity;
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i].Completed || zones[i].Route is not { } ribbon)
            {
                continue;
            }

            // A course scores its next entry alone, the first open one.
            if (ribbon.IsCourseEntry)
            {
                return i;
            }

            var (far, route) = EndFrom(ribbon, at);
            float sq = at.DistanceSquaredTo(LeadInPoint(route.End(far), Into(route, far)));
            if (sq < bestSq)
            {
                best = i;
                bestSq = sq;
            }
        }

        return best;
    }

    private void PickEnd(StuntZone zone, Vector3 at)
    {
        (_farEnd, _route) = EndFrom(zone.Route!, at);
        _inbound = null;
        _turnSide = 0;
        _lastSide = 0;
    }

    // The ribbon end nearer `at`, or the other when only that one is open, and the route its run
    // flies from there. A refused or shut end is closed. With both closed it is the nearer end's own route.
    // ⚠ Never offer a course entry's far end, whatever is nearer or shut; it is flown one way.
    private (bool Far, DangerZoneRibbon Route) EndFrom(DangerZoneRibbon ribbon, Vector3 at)
    {
        if (ribbon.IsCourseEntry)
        {
            return (false, ribbon);
        }

        bool far = NearerEnd(ribbon, at);
        if (!Open(ribbon, far) && Open(ribbon, !far))
        {
            far = !far;
        }

        return (far, RunFrom(ribbon, far) ?? ribbon);
    }

    private bool Open(DangerZoneRibbon ribbon, bool far) => RunFrom(ribbon, far) != null && Shut?.Invoke(ribbon, far) != true;

    // The run from one end, null where it is refused.
    private DangerZoneRibbon? RunFrom(DangerZoneRibbon ribbon, bool far)
    {
        if (Runs == null)
        {
            return ribbon;
        }

        if (Runs.TryGetValue((ribbon, far), out var run))
        {
            return run;
        }

        // ⚠ Do not let an unlisted end pass quietly. It is a wiring fault that drops the lead-in.
        _unlisted ??= new();
        if (_unlisted.Add((ribbon, far)))
        {
            Log.Warn("flight", $"stunt race bot: '{ribbon.Name}' {(far ? "far" : "near")} end is not in the session's run table, so it runs its own route");
        }

        return ribbon;
    }

    /// <summary>The run from each zone end, keyed by the zone's route and the end:
    /// <see cref="RunsFrom"/>'s table.</summary>
    public sealed class RunTable : Dictionary<(DangerZoneRibbon Route, bool Far), DangerZoneRibbon?>
    {
    }
}
