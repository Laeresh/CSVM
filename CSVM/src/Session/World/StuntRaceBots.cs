using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Net;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// The stunt race bots this machine flies, each on its own <see cref="StuntBotObjective"/> over its
/// own run of the course. Each step it steers a bot for its next zone or hands the zone to the pilot's
/// ribbon run. A completed run starts again while the window is open, as a person reruns. The run's
/// own gate test counts the zones and the race hears them as any seat's. A guest flies no bot.
/// </summary>
internal sealed class StuntRaceBots
{
    // How far below a zone's entry the fill-time probe looks for the built world, metres.
    private const float WorldProbeM = 3000f;

    // Remake-only: the tube a course line, a join or a bridge is probed as, metres. Its wing rays reach
    // the airframe's own wingtips (AircraftBody.HalfSpan), at least this; its others reach this.
    private const float LineTubeM = 6f;

    // How far past a struck body the route's cast resumes, metres, and how many bodies one chord's
    // cast may pass through. Neither is a game value.
    private const float StruckStepM = 0.5f;
    private const int StruckPerChord = 8;

    // How near a zone's gate an optional target stands, metres. Not a game value.
    private const float OptionalReachM = 50f;

    // #322 research: how far short of an opening the rail takes the bot back, metres. Then the least
    // room a bridge must leave the hands before that.
    private const float HandoverM = 150f;
    private const float HandsLeastM = 150f;

    // Remake-only: a bot holds on a gate's rail behind a slower one there within QueueGapM metres. It
    // slows to no less than QueueFloorMps.
    private const float QueueGapM = 40f;
    private const float QueueFloorMps = 40f;

    // Structures a bot shoots on the run past them though its route clears them. Remake-only: C2's
    // Ramses Tomb wall. The Hollywood sign's letters frame dzpath7's gate as closely, and stand.
    private static readonly string[] OptionalTargets = ["ramses"];

    // Each =0 turns its part off. CSVM_RACE_HANDS leaves every bridge on the rail. CSVM_RACE_MISTAKES
    // draws no hand-flown mistake. CSVM_RACE_QUEUE holds no bot behind another. #322 research:
    // CSVM_RACE_RETURN=1 returns a bot a hand-over refused.
    private static readonly bool HandsOn = System.Environment.GetEnvironmentVariable("CSVM_RACE_HANDS") != "0";
    private static readonly bool MistakesOn = System.Environment.GetEnvironmentVariable("CSVM_RACE_MISTAKES") != "0";
    private static readonly bool QueueOn = System.Environment.GetEnvironmentVariable("CSVM_RACE_QUEUE") != "0";
    private static readonly bool ReturnOn = System.Environment.GetEnvironmentVariable("CSVM_RACE_RETURN") == "1";

    // Remake-only: the hands' racer bubble, metres, CSVM_RACE_BUBBLE to change it; 0 swings never.
    private static readonly float BubbleM = float.TryParse(System.Environment.GetEnvironmentVariable("CSVM_RACE_BUBBLE"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float bubble) ? bubble : 40f;

    private readonly StuntRace _race;
    private readonly IReadOnlyList<PlayerRig> _seats;
    private readonly List<(int Seat, StuntBotObjective Objective)> _bots;
    private readonly BotOrderLog _log = new();
    private readonly Dictionary<int, int> _respawns = new();

    // #322 research: each bot's pace for the race (its form) and the stream its entry wobble draws on.
    private readonly Dictionary<int, (DangerZoneRail.Pace Form, float Wobble, Random Rng)> _form = new();

    // #322 research: each bot's hands, which fly a bridge between entries on the flight model, and the
    // entry each is flying toward.
    private readonly Dictionary<int, (StuntBotFlyer Flyer, int Zone)> _hands = new();

    // #322 research: per seat, the entry it was last returned short of: its next try there is on the rail.
    private readonly Dictionary<int, int> _returnedBefore = new();

    // Each bot's runs started and entries cleared at its last crash return (Rejoin), and the bots down
    // since their last return.
    private readonly Dictionary<int, (int Runs, int Cleared)> _returnedAt = new();
    private readonly HashSet<int> _crashed = new();

    // Each zone's targets, found when a bot first takes it. The blocking structure each route end
    // cannot see, found when a pick first reads that end.
    private readonly Dictionary<StuntZone, List<DestructibleRegistry.Instance>> _targets = new();
    private readonly Dictionary<(DangerZoneRibbon, bool), DestructibleRegistry.Instance?> _unseen = new();

    // The bot whose world queries decide the ends, every bot's world being the same.
    private readonly FlightController _lead;

    // Whether every bot run's course lines have been fitted to the world (FitLines), and how many
    // lines have been so far, bot by bot.
    private int _mistakes;
    private int _queuedSteps;
    private bool _linesFit;
    private int _linesFitted;

    private StuntRaceBots(StuntRace race, IReadOnlyList<PlayerRig> seats, List<(int, StuntBotObjective)> bots, bool runsSawWorld, FlightController lead)
    {
        _race = race;
        _seats = seats;
        _bots = bots;
        _lead = lead;
        RunsSawWorld = runsSawWorld;
        foreach (var (seat, objective) in bots)
        {
            objective.Shut = Shut;
            objective.Blocked = PlaneBlocked(seat);
        }
    }

    /// <summary>Whether the bots take their objectives. Off, each holds its course and flies no zone;
    /// a suite's control turns it off.</summary>
    public bool BotObjective { get; set; } = true;

    /// <summary>Whether an end no round reaches a standing structure from is shut to the bots. Off,
    /// they take either end; a suite's control turns it off.</summary>
    public bool EndsShut { get; set; } = true;

    /// <summary>Whether the world ray the run table was decided with struck the built world below the
    /// first zone's entry when the table was filled. A ray that strikes nothing refuses no end.</summary>
    public bool RunsSawWorld { get; }

    /// <summary>One objective per bot seat flown here with a run of the course and its tier read off
    /// <paramref name="roster"/>. Every fluff is drawn on one seeded stream, and each bot's own approach
    /// on its seat's. Each bot's rail flies its plane's top speed. Null with none. Every zone end's run
    /// is decided here, once for every bot, against the built world.</summary>
    public static StuntRaceBots? For(StuntRace race, IReadOnlyList<PlayerRig> seats, IReadOnlyList<NetSeat> roster)
    {
        // A session's seats share one stats object per airframe, so each plane's top speed is flown once.
        long paced = StartupProfile.Mark();
        var byStats = new Dictionary<PlaneStats, DangerZoneRail.Pace>(ReferenceEqualityComparer.Instance);
        var seated = new List<(int Seat, FlightController Bot, AiPilot Pilot, StuntMission Run, DangerZoneRail.Pace Pace)>();
        var forms = new Dictionary<int, (DangerZoneRail.Pace Form, float Wobble, Random Rng)>();
        var byStatsTop = new Dictionary<int, float>();
        for (int seat = 0; seat < seats.Count && seat < roster.Count; seat++)
        {
            if (seats[seat].Controller is { IsBotSeat: true, Pilot: { } pilot, Modes.Stunt: { } run } bot)
            {
                var pace = DangerZoneRail.Pace.Decoded;
                if (bot.Stats is { } stats && !byStats.TryGetValue(stats, out pace))
                {
                    byStats[stats] = pace = StuntBotObjective.RailPaceFor(stats);
                }

                var formRng = new Random(Rng.IntSeedFor($"{Rng.StuntBotForm}{seat}"));
                float form = System.Environment.GetEnvironmentVariable("CSVM_RACE_FORM") == "0" ? 1f : FormFor(roster[seat].Skill, formRng);
                byStatsTop[seat] = pace.CruiseMps;
                pace = Scaled(pace, form);
                forms[seat] = (pace, WobbleFor(roster[seat].Skill), formRng);
                seated.Add((seat, bot, pilot, run, pace));
                Log.Info("flight", $"stunt race: bot seat {seat} rails at {pace.CruiseMps / PhysicsConstants.MphToMs:0} mph, turning at {pace.TurnMps2 / 9.81f:0.0} g (form {form:0.00})");
            }
        }

        StartupProfile.Record("rail_paces", paced);
        if (seated.Count == 0)
        {
            return null;
        }

        // Every run's zones share the course's routes, so one bot's run keys the table for all. A course
        // entry's line is its own run and takes no row. The rail check flies the slowest and the fastest
        // bot's pace, the two ends of the field's.
        var lead = seated[0].Bot;
        var zones = seated[0].Run.Zones;
        Func<Vector3, Vector3, bool> blocked = lead.WorldBlocksLine;
        long mark = StartupProfile.Mark();
        var runs = StuntBotObjective.RunsFrom(zones, blocked,
            new[] { seated.MinBy(s => s.Pace.CruiseMps).Pace, seated.MaxBy(s => s.Pace.CruiseMps).Pace }.Distinct().ToArray());
        StartupProfile.Record("lead_ins", mark);
        bool sawWorld = SeesWorld(zones, blocked);

        var rng = new Random(Rng.IntSeedFor(Rng.StuntBots));
        var bots = new List<(int, StuntBotObjective)>();
        foreach (var (seat, _, pilot, _, pace) in seated)
        {
            var objective = new StuntBotObjective(roster[seat].Skill, rng)
            {
                Runs = runs,
                Approach = StuntBotObjective.Spread(new Random(Rng.IntSeedFor($"{Rng.StuntBotApproaches}{seat}"))),
            };
            pilot.CruiseThrottle = StuntBotObjective.CruiseThrottle;
            pilot.RailPace = pace;
            bots.Add((seat, objective));
        }

        var made = new StuntRaceBots(race, seats, bots, sawWorld, lead);
        foreach (var (seat, f) in forms)
        {
            made._form[seat] = f;
            var (lo, hi) = roster[seat].Skill switch
            {
                NetBotSkill.Ace => (1.6f, 2.0f),
                NetBotSkill.Veteran => (1.6f, 2.6f),
                _ => (1.8f, 3.2f),
            };
            float share = f.Form.CruiseMps / byStatsTop[seat];
            var flyer = new StuntBotFlyer
            {
                TurnMps2 = f.Form.TurnMps2,
                LookAhead = lo + ((hi - lo) * (float)f.Rng.NextDouble()),
                MaxLever = share * share * share,
                BubbleM = BubbleM,
            };
            made._hands[seat] = (flyer, -1);
            Log.Info("flight", $"stunt race: bot seat {seat} hands look {flyer.LookAhead:0.0} s ahead");
        }

        return made;
    }

    /// <summary>One step of every bot, before the seats step. A bot behind its count, down, or in a
    /// race that ended takes no order.</summary>
    public void Step()
    {
        if (_race.Ended)
        {
            return;
        }

        FitLineAhead();
        if (QueueOn)
        {
            Queue();
        }

        foreach (var (seat, objective) in _bots)
        {
            if (_seats[seat].Controller is { Crashed: true })
            {
                _crashed.Add(seat);
            }

            if (_seats[seat].Controller is not { Pilot: { } pilot, Modes.Stunt: { } run } bot
                || !GodotObject.IsInstanceValid(bot) || bot.Crashed || bot.StartCount.Running)
            {
                continue;
            }

            FitLines();
            var at = bot.WorldPosition;
            if (_respawns.GetValueOrDefault(seat) != bot.RespawnCount)
            {
                _respawns[seat] = bot.RespawnCount;
                if (_hands.TryGetValue(seat, out var reset))
                {
                    reset.Flyer.Reset();
                    pilot.Hands = null;
                }

                objective.Returned();
                Rejoin(seat, bot, run, at, _crashed.Remove(seat));
                at = bot.WorldPosition;
            }

            if (run.AllComplete && _race.MayStartRun && BotObjective)
            {
                Log.Info("flight", $"stunt race: bot seat {seat} completed a run in {StuntMission.FormatTime(run.Elapsed)}, running again");
                bot.Rerun();
                continue;
            }

            if (FlyHands(seat, pilot, run, bot, at))
            {
                continue;
            }

            var order = BotObjective ? objective.Decide(run.Zones, at, bot.WorldVelocity, pilot.ZoneRun != null)
                : new StuntBotOrder(StuntBotLeg.None, -1, at, false, BotOrderLog.ObjectiveOff);
            if (order.Start != StuntBotStart.None && order.Ribbon is { IsCourseEntry: true } && _form.TryGetValue(seat, out var form)
                && System.Environment.GetEnvironmentVariable("CSVM_RACE_FORM") != "0")
            {
                float share = 1f + (form.Wobble * (float)((form.Rng.NextDouble() * 2.0) - 1.0));
                pilot.RailPace = Scaled(form.Form, share);
            }

            if (HandsOn && order.Start == StuntBotStart.Join && order.Ribbon is { IsCourseEntry: false } bridge
                && run.Zones[order.Zone].Route is { Opening: { } bridged } && at.DistanceTo(bridged) > HandoverM + HandsLeastM
                && _returnedBefore.GetValueOrDefault(seat, -1) != order.Zone
                && _hands.TryGetValue(seat, out var hands))
            {
                pilot.LeaveDangerZone("race bot flies the bridge by hand");
                hands.Flyer.Entry = run.Zones[order.Zone].Route;
                hands.Flyer.Line = bridge;
                hands.Flyer.Cleared = true;
                hands.Flyer.NextLine = order.Zone + 1 < run.Zones.Count ? run.Zones[order.Zone + 1].Route : null;
                _hands[seat] = (hands.Flyer, order.Zone);
                pilot.Hands = hands.Flyer.Next;
                if (MistakesOn && _form.TryGetValue(seat, out var erring))
                {
                    Mistake(seat, objective.Tier, hands.Flyer, erring.Rng);
                }
            }
            else if (order.Start == StuntBotStart.Join)
            {
                pilot.RejoinDangerZone(order.Ribbon!, at, bot.GlobalTransform.Basis.Orthonormalized(), bot.WorldVelocity, "race bot joins the entry's line");
            }
            else if (order.Start == StuntBotStart.Approach)
            {
                pilot.FlyDangerZone(order.Ribbon!, order.FarEnd, at, "race bot");
            }
            else if (order.Leg is StuntBotLeg.Steer or StuntBotLeg.Fluff)
            {
                pilot.TargetHeadingDeg = AiPilot.HeadingDegOf(order.Point - at);
                pilot.TargetAltitude = order.Point.Y;
            }

            // The gunner takes the nearest target of the zone the bot steers for or runs. With no
            // zone it holds no target and never fires, since a race's rounds have nothing else to strike.
            // It holds fire too while the rail slides the bot onto its line, its nose off the line (#322).
            if (pilot.Gunner is { } gunner)
            {
                gunner.Target = order.Zone >= 0 && !pilot.RailSliding && bot.Destructibles is { } structures
                    ? Nearest(bot, run.Zones[order.Zone], structures) : null;
            }

            if (_log.Admit(seat, order.Why))
            {
                string zone = order.Zone >= 0 ? $" {run.Zones[order.Zone].PathName}" : "";
                Log.Info("flight", $"stunt race: bot seat {seat} {order.Why}{zone}");
            }
        }
    }

    // #322 research: a bot's form for the race, a share of its plane's pace. Its tier sets the mean
    // and the spread, so a sharp veteran in a slower plane can beat a dull one in a faster plane.
    internal static float FormFor(NetBotSkill tier, Random rng)
    {
        var (mean, spread) = tier switch
        {
            NetBotSkill.Ace => (0.97f, 0.03f),
            NetBotSkill.Veteran => (0.92f, 0.05f),
            _ => (0.85f, 0.07f),
        };
        return mean + (spread * (float)((rng.NextDouble() * 2.0) - 1.0));
    }

    // #322 research: how far one entry's pace strays from the race's form, either way, as a share.
    internal static float WobbleFor(NetBotSkill tier) => tier switch
    {
        NetBotSkill.Ace => 0.02f,
        NetBotSkill.Veteran => 0.04f,
        _ => 0.06f,
    };

    // A pace at a share of another: its cruise and corner speeds scale by the share, its ramp by its cube.
    internal static DangerZoneRail.Pace Scaled(DangerZoneRail.Pace pace, float share) =>
        pace with { CruiseMps = pace.CruiseMps * share, TurnMps2 = pace.TurnMps2 * share * share, RateMps2 = pace.RateMps2 * share * share * share };

    /// <summary>The live weapon-hit structures <paramref name="zone"/>'s bots shoot: any optional
    /// target beside its gates, then those its route runs into (<see cref="Blocking"/>).</summary>
    internal static List<DestructibleRegistry.Instance> Targets(StuntZone zone, DestructibleRegistry structures,
        Func<Vector3, Vector3, (Node Body, Vector3 At)?> struck)
    {
        var targets = new List<DestructibleRegistry.Instance>();
        if (zone.Route is not { } route)
        {
            return targets;
        }

        foreach (var s in structures.All)
        {
            if (Array.IndexOf(OptionalTargets, s.Def.Name) >= 0 && Live(s, out var at)
                && Mathf.Min(at.DistanceTo(zone.GreenGate.Center), at.DistanceTo(zone.RedGate.Center)) < OptionalReachM)
            {
                targets.Add(s);
            }
        }

        foreach (var s in Blocking(route, structures, struck))
        {
            if (!targets.Contains(s))
            {
                targets.Add(s);
            }
        }

        return targets;
    }

    /// <summary>The live weapon-hit structures <paramref name="route"/> runs into, cast chord by chord
    /// through <paramref name="struck"/>. A struck body belongs to the nearest group up its chain
    /// that anchors one. A collide-hit structure (a facade panel) breaks as a plane flies through,
    /// so it never blocks.</summary>
    internal static List<DestructibleRegistry.Instance> Blocking(DangerZoneRibbon route, DestructibleRegistry structures,
        Func<Vector3, Vector3, (Node Body, Vector3 At)?> struck)
    {
        var across = new List<DestructibleRegistry.Instance>();
        foreach (var body in Struck(route, false, struck))
        {
            if (Owner(body, structures) is { } s && !across.Contains(s))
            {
                across.Add(s);
            }
        }

        return across;
    }

    /// <summary>The first structure <paramref name="route"/> runs into, entered from the end
    /// <paramref name="far"/> names, whose damage node it does not strike first, or null. A hit
    /// counts only on that node, so C2's closed hangar gate shields its propane tank from one side.</summary>
    internal static DestructibleRegistry.Instance? Unseen(DangerZoneRibbon route, bool far, DestructibleRegistry structures,
        Func<Vector3, Vector3, (Node Body, Vector3 At)?> struck)
    {
        var met = new List<DestructibleRegistry.Instance>();
        foreach (var body in Struck(route, far, struck))
        {
            if (Owner(body, structures) is { } s && !met.Contains(s))
            {
                if (structures.Resolve(body) != s)
                {
                    return s;
                }

                met.Add(s);
            }
        }

        return null;
    }

    // Every body a cast along `route` strikes, resuming past each strike. It runs chord by chord as
    // a run from the end `far` names flies them.
    private static IEnumerable<Node> Struck(DangerZoneRibbon route, bool far, Func<Vector3, Vector3, (Node Body, Vector3 At)?> struck)
    {
        for (int c = 0; c < route.Segments.Count; c++)
        {
            int i = far ? route.Segments.Count - 1 - c : c;
            var from = route.PointAt(i, far ? route.Segments[i].Length : 0f);
            var to = route.PointAt(i, far ? 0f : route.Segments[i].Length);
            var step = (to - from).Normalized() * StruckStepM;
            for (int hits = 0; hits < StruckPerChord && struck(from, to) is { } hit; hits++)
            {
                yield return hit.Body;
                from = hit.At + step;
            }
        }
    }

    // The live weapon-hit pool a struck body belongs to: the nearest node up its chain that anchors one.
    private static DestructibleRegistry.Instance? Owner(Node body, DestructibleRegistry structures)
    {
        for (Node? n = body; n != null; n = n.GetParent())
        {
            foreach (var s in structures.PoolsOn(n))
            {
                if (s.Def.Activation.Equals("WeaponHit", StringComparison.OrdinalIgnoreCase) && Live(s, out _))
                {
                    return s;
                }
            }
        }

        return null;
    }

    private static bool Live(DestructibleRegistry.Instance s, out Vector3 at) =>
        TargetPool.TryTargetGeometry(s, out at, out _, out _, out bool live) && live;

    // The table's own ray, cast down from the first zone's entry. A world missing from the physics
    // space refuses no lead-in, and the table would still look sound.
    private static bool SeesWorld(IReadOnlyList<StuntZone> zones, Func<Vector3, Vector3, bool> blocked)
    {
        foreach (var zone in zones)
        {
            if (zone.Route is { } route)
            {
                var entry = route.End(false);
                if (blocked(entry, entry + (Vector3.Down * WorldProbeM)))
                {
                    return true;
                }

                Log.Warn("flight", $"stunt race: the run table's world ray strikes nothing {WorldProbeM:0} m below {zone.PathName}'s entry, so it refused no lead-in");
                return false;
            }
        }

        return false;
    }

    // #322 research: while the seat's hands fly a bridge, the objective takes no order. Within HandoverM
    // of the opening the rail takes the entry's own line where it passes nearest. Hands that let go
    // early hand the bot back to the objective. True while the hands still fly.
    private bool FlyHands(int seat, AiPilot pilot, StuntMission run, FlightController bot, Vector3 at)
    {
        if (!_hands.TryGetValue(seat, out var hands) || pilot.Hands == null)
        {
            return false;
        }

        if (hands.Flyer.Line == null || hands.Zone < 0 || run.Zones[hands.Zone].Route is not { Opening: { } opening } line)
        {
            Log.Info("flight", $"stunt race: bot seat {seat} hands let go ({hands.Flyer.LetGo})");
            pilot.Hands = null;
            return false;
        }

        if (at.DistanceTo(opening) > HandoverM)
        {
            hands.Flyer.Intruder = BubbleM > 0f ? Deepest(seat, at, bot.WorldVelocity) : null;
            return true;
        }

        hands.Flyer.Line = null;
        pilot.Hands = null;
        var (segment, t) = line.NearestTo(at);
        var on = line.PointAt(segment, t);
        if (at.DistanceTo(on) > DangerZoneRibbon.LockRangeM)
        {
            // #322 research: CSVM_RACE_RETURN=1 puts it back at the gate it cleared last instead.
            if (ReturnOn && _race.MayRespawn)
            {
                Log.Info("flight", $"stunt race: bot seat {seat} is {at.DistanceTo(on):0} m off {line.Name}'s line at the hand-over, so it returns to its last gate");
                _returnedBefore[seat] = hands.Zone;
                bot.ReturnToLastZone();
                return true;
            }

            Log.Info("flight", $"stunt race: bot seat {seat} is {at.DistanceTo(on):0} m off {line.Name}'s line at the hand-over, so it goes round");
            return false;
        }

        Log.Info("flight", $"stunt race: bot seat {seat} takes the rail at {line.Name}, {new Vector3(at.X - on.X, 0f, at.Z - on.Z).Length():0} m beside the line, {at.Y - on.Y:0} m above it, swerved {hands.Flyer.Swerves} steps; {hands.Flyer.PlanNote}, {bot.WorldVelocity.Length():0} m/s");
        hands.Flyer.Swerves = 0;
        pilot.RejoinDangerZone(line, at, bot.GlobalTransform.Basis.Orthonormalized(), bot.WorldVelocity, "race bot hands over to the rail");
        return false;
    }

    // #322 research: a leg's mistake, by tier: a late turn-in or a lift off the lever.
    private void Mistake(int seat, NetBotSkill tier, StuntBotFlyer flyer, Random rng)
    {
        double odds = tier switch { NetBotSkill.Ace => 0.08, NetBotSkill.Veteran => 0.2, _ => 0.35 };
        if (rng.NextDouble() >= odds)
        {
            return;
        }

        bool late = rng.NextDouble() < 0.5;
        float seconds = late ? 0.5f + (0.7f * (float)rng.NextDouble()) : 1f + (float)rng.NextDouble();
        (flyer.LateS, flyer.LiftS) = late ? (seconds, 0f) : (0f, seconds);
        _mistakes++;
        Log.Info("flight", $"stunt race: bot seat {seat} {(late ? "turns in late" : "lifts off the lever")} for {seconds:0.0} s (mistake {_mistakes})");
    }

    // #322 research: a bot on a gate's rail flies no faster than the slowest bot ahead of it on that
    // gate. Ahead means nearer the opening and inside QueueGapM.
    private void Queue()
    {
        foreach (var (seat, _) in _bots)
        {
            if (_seats[seat].Controller is not { Pilot: { ZoneRun: { } } pilot, Modes.Stunt: { } run } bot || run.AllComplete
                || run.Zones[run.CompletedCount].Route is not { Opening: { } opening })
            {
                continue;
            }

            float cap = float.MaxValue;
            float mine = bot.WorldPosition.DistanceTo(opening);
            foreach (var (other, _) in _bots)
            {
                if (other != seat && _seats[other].Controller is { Crashed: false, Pilot: { ZoneRun: { } } ahead, Modes.Stunt: { } theirs } them
                    && !theirs.AllComplete && theirs.CompletedCount == run.CompletedCount
                    && them.WorldPosition.DistanceTo(opening) < mine && them.WorldPosition.DistanceTo(bot.WorldPosition) < QueueGapM)
                {
                    cap = Mathf.Min(cap, Mathf.Max(ahead.RailSpeed, QueueFloorMps));
                }
            }

            if (cap < pilot.RailSpeed)
            {
                _queuedSteps++;
                if (_queuedSteps % 300 == 1)
                {
                    Log.Info("flight", $"stunt race: queued {_queuedSteps} bot steps behind a slower bot (seat {seat} at {cap:0} m/s)");
                }
            }

            pilot.CapRail(cap);
        }
    }

    // #322 research: the racer on the seat's deepest predicted conflict inside BubbleM, bots and people alike.
    private (Vector3, Vector3)? Deepest(int seat, Vector3 at, Vector3 velocity)
    {
        (Vector3, Vector3)? deepest = null;
        float worst = 0f;
        for (int i = 0; i < _seats.Count; i++)
        {
            if (i == seat || _seats[i].Controller is not { Crashed: false } other || !GodotObject.IsInstanceValid(other))
            {
                continue;
            }

            float depth = AiPilot.ConflictDepth(other.WorldPosition - at, other.WorldVelocity - velocity, out _, BubbleM);
            if (depth > worst)
            {
                worst = depth;
                deepest = (other.WorldPosition, other.WorldVelocity);
            }
        }

        return deepest;
    }

    // The live target of `zone` nearest the bot, or null.
    private DestructibleRegistry.Instance? Nearest(FlightController bot, StuntZone zone, DestructibleRegistry structures)
    {
        var at = bot.WorldPosition;
        if (!_targets.TryGetValue(zone, out var near))
        {
            _targets[zone] = near = Targets(zone, structures, bot.WorldStruckAlong);
            foreach (var s in near)
            {
                Log.Info("flight", $"stunt race: bots on {zone.PathName} shoot '{s.Def.Name}' ({s.Def.AnimName})");
            }
        }

        DestructibleRegistry.Instance? best = null;
        float bestSq = float.MaxValue;
        foreach (var s in near)
        {
            if (Live(s, out var pos) && pos.DistanceSquaredTo(at) < bestSq)
            {
                best = s;
                bestSq = pos.DistanceSquaredTo(at);
            }
        }

        return best;
    }

    // An end is shut while a structure its route runs into stands where no round from its entry
    // reaches it. The bot then comes round to the other end, shoots it from there and flies through.
    private bool Shut(DangerZoneRibbon route, bool far)
    {
        if (!EndsShut || !GodotObject.IsInstanceValid(_lead) || _lead.Destructibles is not { } structures)
        {
            return false;
        }

        if (!_unseen.TryGetValue((route, far), out var unseen))
        {
            _unseen[(route, far)] = unseen = Unseen(route, far, structures, _lead.WorldStruckAlong);
            if (unseen != null)
            {
                Log.Info("flight", $"stunt race: no round from {route.Name}'s {(far ? "far" : "near")} end reaches '{unseen.Def.Name}', so bots enter from the other while it stands");
            }
        }

        return unseen != null && Live(unseen, out _);
    }

    // A bot runs a course entry's line with no crash check, so every bot run's lines are fitted clear of
    // the world, once. ⚠ Not at For: the build's frame has not yet placed the world's moved colliders
    // in the physics space, and rays pass through them.
    private void FitLines()
    {
        while (!_linesFit && FitNextLine())
        {
        }
    }

    // One line a step while the field counts down. Fifteen bots' lines fitted at once cost about a
    // second, which froze GO's frame. The opening count has the steps to spare. A bot stepping live
    // before its own are laid fits the rest then (FitLines).
    private void FitLineAhead()
    {
        if (!_linesFit && _bots.Exists(b => _seats[b.Seat].Controller is { StartCount.Running: true }))
        {
            FitNextLine();
        }
    }

    // The next unfitted line, bot by bot: each run lays its own lines, so each is fitted to its own
    // airframe. False, with nothing fitted, while the lead is gone.
    private bool FitNextLine()
    {
        if (!GodotObject.IsInstanceValid(_lead))
        {
            return false;
        }

        int entries = _lead.Modes.Stunt?.Zones.Count ?? 0;
        int total = _bots.Count * entries;
        if (_linesFitted < total)
        {
            int seat = _bots[_linesFitted / entries].Seat;
            _seats[seat].Controller?.Modes.Stunt?.FitLine(PlaneBlocked(seat), _linesFitted % entries);
            _linesFitted++;
        }

        _linesFit = _linesFitted >= total;
        return true;
    }

    // Whether the world blocks the seat's plane down a straight at the attitude it is flown there. The
    // tube's rays, cheap, go first both ways. The plane's own hulls are swept only along a straight they pass.
    private Func<Vector3, Vector3, Basis, bool> PlaneBlocked(int seat)
    {
        var bot = _seats[seat].Controller;
        float reach = Mathf.Max(LineTubeM, bot?.Body?.HalfSpan ?? 0f);
        return (a, b, attitude) => TubeBlocked(a, b, attitude, reach) || TubeBlocked(b, a, attitude, reach)
            || (bot != null && GodotObject.IsInstanceValid(bot) && bot.WorldBlocksHulls(a, b, attitude));
    }

    // Whether the world blocks a tube about the straight, cast as seven rays. They are the middle, each
    // wing at half and full `reach`, and LineTubeM to either side of the wings. One ray down the middle
    // passes the C1 face past p1 that bots on the rail strike a few metres off their line.
    private bool TubeBlocked(Vector3 from, Vector3 to, Basis attitude, float reach)
    {
        var side = attitude.X.Normalized() * reach;
        var up = attitude.Y.Normalized() * LineTubeM;
        foreach (var offset in new[] { Vector3.Zero, side, -side, side * 0.5f, side * -0.5f, up, -up })
        {
            if (_lead.WorldBlocksLine(from + offset, to + offset))
            {
                return true;
            }
        }

        return false;
    }

    // A crash's return puts the bot on the route of the zone it cleared last, often low between
    // walls. It rides that ribbon on out as the route goes, rather than flying free from there.
    private void Rejoin(int seat, FlightController bot, StuntMission run, Vector3 at, bool crashed)
    {
        if (!BotObjective || run.AllComplete)
        {
            return;
        }

        // ⚠ A second crash in a run with no entry cleared since must not replay the first. The return
        // repeats exactly, so the bot strikes one spot until the window shuts. It goes to the next
        // entry's line start, which FitLines cleared, and joins there.
        if (crashed && run.Course != null)
        {
            var progress = (_race.Of(seat)?.RunsStarted ?? 0, run.CompletedCount);
            bool again = _returnedAt.TryGetValue(seat, out var was) && was == progress;
            _returnedAt[seat] = progress;
            if (again && run.Zones[run.CompletedCount].Route is { Opening: { } opening } next)
            {
                bot.RespawnAt(next.End(false), opening);
                _respawns[seat] = bot.RespawnCount;
                Log.Info("flight", $"stunt race: bot seat {seat} crashed again before {next.Name}, so it returns to that entry's line");
                return;
            }
        }

        if (run.ReturnPose() is not { } pose || at.DistanceTo(pose.Position) > 1f)
        {
            return;
        }

        StuntZone? last = null;
        foreach (var zone in run.Zones)
        {
            if (zone.Completed && (last == null || zone.CompletionOrder > last.CompletionOrder))
            {
                last = zone;
            }
        }

        if (last?.Route is { } route && bot.Pilot!.RejoinDangerZone(route, at, bot.GlobalTransform.Basis.Orthonormalized(), bot.WorldVelocity, "returned onto the route"))
        {
            Log.Info("flight", $"stunt race: bot seat {seat} returned onto {route.Name} and rides it out");
        }
    }
}
