using System;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Launch;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The shipped sample course read through both library sources in the engine. Then it is
/// flown in a <c>--stunt --course=</c> C1 session, the aircraft placed just short of each gate.</summary>
internal static class CourseLaunchSuites
{
    private const string Chapter = "C1";
    private const string Sample = "sample_out_and_back";

    // The shipped course that refuses a plane, the Balmoral, and that plane's node.
    private const string RefusingChapter = "C2";
    private const string Refusing = "Hollywood_Track_1";
    private const string Refused = "player_balmoral";

    [Suite("course-launch",
        "the shipped sample course lists and loads from res:// and a game-folder file of its name wins "
        + "it; a --det --stunt --course= C1 session spawns on the start point, draws the gates and flies "
        + "them in sequence order only, the clock standing until the first entry and stopping on the "
        + "last, every drawn gate standing at the pose its crossing is scored against; the finished run "
        + "records its best, penalty count, splits and segments under the course key in the launch's --scores= "
        + "file, an old-format Danger Zone entry there loading and surviving untouched, and takes no photograph; "
        + "a slower rerun's gate flashes carry the signed deltas to the best segments and the stored splits, "
        + "leave the splits stored and record its faster second segment")]
    internal static void CourseLaunch(TestContext ctx)
    {
        Sources(ctx);
        FlyCourse(ctx);
    }

    [Suite("course-race-local",
        "a --stunt --course=C1/sample_out_and_back race of two split screen panes, and a menu-built one of a "
        + "pane and an ace race bot: every seat flies its own run of the course, the drawn course carries one cue set "
        + "per pane, and each pane flown through every entry records its best and splits under the course key in the launch's "
        + "--scores= file; the bot's touch cuts a course pylon and the bot's rerun stands every course pylon whole; "
        + "both split screen panes, holding 1.5 s before time up, are on their approach and in a run at time up, "
        + "seat 0's crash short of the first entry ends its part at once, and seat 1's run, started at its first "
        + "entry after time up, counts and its finish ends the race long before the cap. On C2/Hollywood_Track_1, "
        + "which refuses the Balmoral, a launch seating one as a pane or a named bot is refused with the reason, "
        + "and seven Random bots draw none")]
    internal static void CourseRaceLocal(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterGamez(Chapter), $"{Chapter} gamez");
        ctx.RequireData(ctx.ChapterGamez(RefusingChapter), $"{RefusingChapter} gamez");
        var ambient = NetCombatSuites.Ambient.Save();
        try
        {
            RefusedPlanes(ctx);

            string split = Scores(ctx, "split");
            var panes = SessionSpec.Parse(new[] { "--stunt", $"--course={Chapter}/{Sample}", "--plane=player_pfighter,player_fury", "--mute", "--no-pads", $"--scores={split}" });
            LocalRace(ctx, "split screen", panes, roster: null, split, flown: new[] { 0, 1 });

            string botted = Scores(ctx, "bot");
            var bot = SessionSpec.FromMenu(SessionSpec.Parse(new[] { "--mute", "--no-pads", $"--scores={botted}" }), Chapter, new[] { "player_pfighter" },
                MenuMode.Stunt, vsTimeMinutes: 5, missionType: DogfightMissionType.StuntRace,
                bots: new[] { new VsBotEntry("player_fury", Net.NetBotSkill.Ace, 0, "Bot 1") }, course: Sample);
            LocalRace(ctx, "race bot", bot, SeatFields.LocalVersusField(bot.Aircraft, bot.Match, ctx.Data.Messages), botted, flown: new[] { 0 });
        }
        finally
        {
            ambient.Restore();
        }
    }

    // A local race on the course that refuses the Balmoral, built as Instant Action's join board builds
    // it. A Balmoral pane or named bot refuses the launch, and Random bots draw around it.
    private static void RefusedPlanes(TestContext ctx)
    {
        var cli = SessionSpec.Parse(new[] { "--mute", "--no-pads" });
        SessionSpec Race(string pane, params string?[] bots) => SessionSpec.FromMenu(cli, RefusingChapter, new[] { pane }, MenuMode.Stunt,
            vsTimeMinutes: 5, missionType: DogfightMissionType.StuntRace, course: Refusing,
            bots: bots.Select((plane, i) => new VsBotEntry(plane, Net.NetBotSkill.Veteran, 0, $"Bot {i + 1}")).ToArray());
        foreach (var (cell, spec) in new[] { ("pane", Race(Refused, "player_fury")), ("bot", Race("player_fury", Refused)), ("control", Race("player_fury", "player_fury")) })
        {
            var end = NetCombatSuites.Ends.Open(ctx, spec, transport: null, isHost: true, 1, SeatFields.LocalVersusField(spec.Aircraft, spec.Match, ctx.Data.Messages), exitSession: () => { });
            try
            {
                string refusal = end.Session.MenuRefusal ?? "";
                ctx.Check(cell == "control" ? end.Built && refusal.Length == 0 : !end.Built && refusal.Contains($"not {Refused}", StringComparison.Ordinal),
                    $"[{cell}] {RefusingChapter}/{Refusing} {(cell == "control" ? "ABLE-TO-FAIL CONTROL: builds with no Balmoral on it" : "refuses a Balmoral launch")}: '{refusal}'");
            }
            finally
            {
                end.Close();
            }
        }

        var random = Race("player_fury", null, null, null, null, null, null, null);
        var rules = SeatFields.CourseRules(random.Kind, new CourseLibrary(CourseLibrary.ShippedRoot, null));
        var bots = SeatFields.LocalVersusField(random.Aircraft, random.Match, ctx.Data.Messages, rules)?.Where(seat => seat.IsBot).Select(seat => seat.PlaneNode).ToArray() ?? Array.Empty<string>();
        ctx.Check(rules is { } barred && !barred.AirframeAllowed(2) && bots.Length == 7 && !bots.Contains(Refused),
            $"seven Random bots draw under the course's bar on the Balmoral and none flies one: {string.Join(", ", bots)}");
    }

    // The library's two reads in the engine: res:// for the shipped file, an OS folder for the game's.
    private static void Sources(TestContext ctx)
    {
        var shipped = new CourseLibrary(CourseLibrary.ShippedRoot, null);
        var listed = shipped.List(Chapter).FirstOrDefault(f => f.Name == Sample);
        ctx.Check(listed.Source == CourseSource.Shipped && listed.Path == $"{CourseLibrary.ShippedRoot}/{Chapter}/{Sample}.json",
            $"res:// lists the shipped sample: {listed.Path}");
        var course = shipped.Load(Chapter, Sample, out string error);
        ctx.Check(course is { Gates.Count: > 0, Sequence.Count: > 0 }, $"…and loads it: {error}");
        if (course == null)
        {
            return;
        }

        string folder = Path.Combine(ctx.ScratchDir, "course-launch", CourseLibrary.GameFolderName);
        var both = new CourseLibrary(CourseLibrary.ShippedRoot, folder);
        var moved = course with { Start = new SpawnPoint(course.Start.Position + (Vector3.Up * 10f), course.Start.HeadingDeg) };
        both.Save(moved, CourseSource.GameFolder);
        var winner = both.List(Chapter).FirstOrDefault(f => f.Name == Sample);
        var read = both.Load(Chapter, Sample, out error);
        ctx.Check(winner.Source == CourseSource.GameFolder && read?.Hash == moved.Hash && moved.Hash != course.Hash,
            $"a game-folder file of the same name wins it: {winner.Source}, hash {read?.Hash} for {moved.Hash} {error}");
    }

    private static void FlyCourse(TestContext ctx)
    {
        var ambient = NetCombatSuites.Ambient.Save();
        string? savedShots = StuntCapture.DirectoryOverride;
        StuntCapture.DirectoryOverride = Path.Combine(ctx.ScratchDir, "course-launch");
        if (Directory.Exists(StuntCapture.ShotDir()))
        {
            Directory.Delete(StuntCapture.ShotDir(), recursive: true);
        }

        string scores = Path.Combine(ctx.ScratchDir, "course-launch", "stunt_scores.json");
        var spec = SessionSpec.Parse(new[] { $"--course={Chapter}/{Sample}", "--det", "--mute", "--no-pads", $"--scores={scores}" });
        // An old-format file holding this plane's own Danger Zone best, which the course run must leave be.
        string dzKey = $"{Chapter}/IA1/{spec.Aircraft.PlaneName}";
        Directory.CreateDirectory(Path.GetDirectoryName(scores)!);
        File.WriteAllText(scores, $"{{\n  \"{dzKey}\": {{ \"best\": 300.0, \"date\": \"2000-01-01\" }}\n}}");
        var pane = new SubViewport
        {
            Size = new Vector2I(320, 180),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        var camera = new Camera3D();
        var sun = new DirectionalLight3D();
        pane.AddChild(camera);
        pane.AddChild(sun);
        ctx.Host.AddChild(pane);
        var paths = new BasePaths(RepoRoot: ctx.RepoRoot, DataRoot: ctx.DataRoot) { Game = ctx.Game, Data = ctx.Data };
        var session = new GameSession(spec, new LauncherContext
        {
            Decode = ctx.Decode,
            Paths = paths,
            ProbeRunner = new ProbeRunner(paths),
            CaptureDirector = new CaptureDirector(spec),
            MasterSeed = 1,
            Camera = camera,
            Orbit = new Flight.Camera.OrbitCamera(camera),
            Sun = sun,
            Env = new Godot.Environment(),
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
        });
        pane.AddChild(session);
        try
        {
            bool built = session.StartSession();
            ctx.Check(built && spec.Kind.Stunt && spec.World.Mission == "IA1", $"a --course={Chapter}/{Sample} stunt flight builds over {spec.World.Chapter}/{spec.World.Mission}");
            if (!built || session.SeatRigs.FirstOrDefault()?.Controller is not { } plane
                || plane.Modes.Stunt is not { Course: { } course } run)
            {
                ctx.Check(false, $"the session's pilot flies a course run");
                return;
            }

            // What a repeatable fight stands on: neither may wait for a physics tick, which the wall clock sets.
            ctx.Check(!PhysicsServer3D.SpaceIsActive(session.GetWorld3D().Space)
                && plane.Body is { } airframe && PhysicsServer3D.BodyGetMode(airframe.GetRid()) == PhysicsServer3D.BodyMode.Static,
                $"the --det session's physics space takes no step of its own, and the aircraft's body follows its node without one");
            ctx.Check(course.Name == Sample && run.TotalCount == course.Sequence.Count,
                $"the pilot's run is the course, {run.TotalCount} entries in place of the Danger Zones");
            ctx.Check(plane.WorldPosition.DistanceTo(course.Start.Position) < 1e-3f && plane.NoseDirection.Dot(course.Start.Forward) > 0.999f,
                $"the aircraft spawns on the start point heading its way: {plane.WorldPosition.DistanceTo(course.Start.Position):0.000} m off");
            var visuals = session.FindChild("course_visuals", true, false) as CourseVisuals;
            ctx.Check(visuals?.GateNodes.Count == course.Gates.Count, $"the course's gates are drawn in the world: {visuals?.GateNodes.Count} of {course.Gates.Count}");
            if (visuals == null)
            {
                return;
            }

            // A camera whose pane accepts every request, so only the course rule can keep it shut.
            // Each pass below starts inside a Danger Zone marker's radius of the gate centre.
            int photographs = 0;
            plane.Modes.StuntShots = new StuntCapture(run, Chapter, _ => ++photographs > 0);
            ctx.Check(CourseFlight.LeadM < StuntMission.DzRadius, $"each pass starts {CourseFlight.LeadM} m from the gate centre, inside the {StuntMission.DzRadius} m camera radius");

            Step(plane, 5);
            Ground(ctx, pane, course);
            plane.Rerun();
            ctx.Check(plane.WorldPosition.DistanceTo(course.Start.Position) < 1e-3f && run.CompletedCount == 0,
                $"a rerun lands on the start point: {plane.WorldPosition.DistanceTo(course.Start.Position):0.000} m off");

            // Out of order and the wrong way: the second entry's gate, then the first gate backwards.
            var first = course.Sequence[0];
            CourseFlight.Through(() => Step(plane, 1), plane, run, course, course.Sequence[1]);
            CourseFlight.Through(() => Step(plane, 1), plane, run, course, first with { Direction = Flip(first.Direction) });
            ctx.Check(run.CompletedCount == 0 && run.Elapsed == 0f,
                $"ABLE-TO-FAIL CONTROL: the second entry's gate and the first gate flown backwards count nothing, and the clock stands at {run.Elapsed}");

            const float dt = GameClock.FixedDt;
            float atLast = 0f;
            for (int i = 0; i < course.Sequence.Count; i++)
            {
                var entry = course.Sequence[i];
                bool crossed = CourseFlight.Through(() => Step(plane, 1), plane, run, course, entry);
                ctx.Check(crossed && run.CompletedCount == i + 1,
                    $"entry {i + 1}, {entry.GateId} {entry.Direction}, counts in order: {run.CompletedCount}/{run.TotalCount}, crashed={plane.Crashed}");
                if (i == 0)
                {
                    ctx.Check(run.Elapsed <= 2f * dt, $"…and the clock starts on it: {run.Elapsed:0.0000} s");
                    ctx.Check(plane.PilotHud.StuntRun?.FlashLine == StuntRunHud.ClearedFlash(run, run.Zones[0]),
                        $"…and with no best stored its flash carries no delta: '{plane.PilotHud.StuntRun?.FlashLine}'");
                    run.AddPenalty(CourseElements.TouchPenaltySeconds); // a touch, for the stored count
                }

                int g = course.Gates.ToList().FindIndex(x => x.Id == entry.GateId);
                visuals._Process(0.0);
                var scored = CourseMotion.Rest(course.Gates[g]) * run.GateMotion(g, run.SimSeconds());
                ctx.Check(visuals.GateNodes[g].GlobalTransform.IsEqualApprox(scored),
                    $"…its gate drawn at the pose it is scored against at {run.SimSeconds():0.000} s");
                if (course.Gates[g].Kind == CourseGateKind.BalloonRing)
                {
                    ctx.Check(!scored.IsEqualApprox(CourseMotion.Rest(course.Gates[g])), $"…a ring away from rest, so the motion is bound");
                }

                atLast = run.Elapsed;
            }

            Step(plane, 30);
            ctx.Check(run.AllComplete && run.Elapsed == atLast && atLast > 0f,
                $"the last entry completes the run and stops the clock at {StuntMission.FormatTime(atLast)}");
            string courseKey = $"course/{Chapter}/{Sample}/{course.Hash}/{spec.Aircraft.PlaneName}";
            Recorded(ctx, scores, dzKey, courseKey, run);
            ctx.Check(photographs == 0 && plane.Modes.StuntShots?.Count == 0 && !Directory.Exists(StuntCapture.ShotDir()),
                $"the course run takes no Danger Zone photograph: {photographs} request(s), {plane.Modes.StuntShots?.Count} latched");
            AgainstTheBest(ctx, plane, run, course, scores, courseKey);
            QueuedShape(ctx, session);
        }
        finally
        {
            session.Free();
            pane.Free();
            ambient.Restore();
            StuntCapture.DirectoryOverride = savedShots;
        }
    }

    // The solo board's record, read back from the file. The course key holds the run's total and
    // penalty count; the seeded Danger Zone entry is the only other key.
    private static void Recorded(TestContext ctx, string scores, string dzKey, string courseKey, StuntMission run)
    {
        var store = ScoreStore.Load(scores);
        ctx.Check(run.PenaltyCount >= 1 && store.GetBest(courseKey) == run.Elapsed && store.GetPenalties(courseKey) == run.PenaltyCount,
            $"the run's best is stored under '{courseKey}' with its penalties: {store.GetBest(courseKey)} s for {run.Elapsed}, {store.GetPenalties(courseKey)} penalties for {run.PenaltyCount}");
        var splits = store.GetSplits(courseKey);
        ctx.Check(splits != null && splits.SequenceEqual(ScoreStore.SplitsOf(run)!) && splits.Length == run.TotalCount,
            $"…and its split at each entry: [{string.Join(", ", splits ?? System.Array.Empty<float>())}]");
        ctx.Check(store.GetBest(dzKey) == 300f && store.GetPenalties(dzKey) == null && store.GetSplits(dzKey) == null,
            $"the old-format Danger Zone entry '{dzKey}' loads unchanged: {store.GetBest(dzKey)} s, penalties {store.GetPenalties(dzKey)?.ToString() ?? "none"}, no splits");
        var file = Godot.Json.ParseString(File.ReadAllText(scores)).AsGodotDictionary();
        var keys = file.Keys.Select(k => k.AsString()).OrderBy(k => k).ToArray();
        ctx.Check(keys.SequenceEqual(new[] { dzKey, courseKey }.OrderBy(k => k)),
            $"…and the file holds those two keys only: {string.Join(", ", keys)}");
        var segments = file[courseKey].AsGodotDictionary().TryGetValue("segments", out var s) ? s.AsFloat32Array() : null;
        ctx.Check(splits != null && segments?.SequenceEqual(ScoreStore.SegmentsOf(splits)) == true,
            $"…and its segments, which the run HUD wrote and the board's record kept: [{string.Join(", ", segments ?? System.Array.Empty<float>())}]");
    }

    // A shape switched on between two steps counts in the next one, which waits for no physics tick to see it.
    private static void QueuedShape(TestContext ctx, GameSession session)
    {
        const float up = 20000f;
        var body = new StaticBody3D { CollisionLayer = CollisionLayers.World, CollisionMask = 0, Position = Vector3.Up * up };
        var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * 10f } };
        body.AddChild(shape);
        session.AddChild(body);
        shape.Disabled = true;
        shape.Disabled = false;
        bool Seen() => new GodotWorldQuery(session).Ray(Vector3.Up * (up + 50f), Vector3.Up * (up - 50f), CollisionLayers.World, null, out _);
        bool before = Seen();
        session._Process(GameClock.FixedDt);
        bool after = Seen();
        ctx.Check(!before && after, $"a shape switched on between two steps of the session is there for the next one (before={before} after={after})");
    }

    // A rerun against the first run's stored splits. The first took a touch after entry 1, this one
    // two after entry 2: ahead at entry 2, behind from entry 3. Slower overall, it leaves the stored
    // best and its splits as they were, but its faster second segment becomes the best one.
    private static void AgainstTheBest(TestContext ctx, FlightController plane, StuntMission run, Course course, string scores, string courseKey)
    {
        var stored = ScoreStore.Load(scores);
        var best = stored.GetSplits(courseKey);
        var bestSegments = stored.GetSegments(courseKey);
        float? bestTotal = stored.GetBest(courseKey);
        if (plane.PilotHud.StuntRun is not { } hud || best == null || run.TotalCount < 3)
        {
            ctx.Check(false, $"a second run needs the pilot's run HUD and the first run's splits: hud={plane.PilotHud.StuntRun != null}, splits={best != null}");
            return;
        }

        plane.Rerun();
        var flashes = new string?[run.TotalCount];
        for (int i = 0; i < run.TotalCount; i++)
        {
            CourseFlight.Through(() => Step(plane, 1), plane, run, course, course.Sequence[i]);
            flashes[i] = hud.FlashLine;
            if (i == 1)
            {
                run.AddPenalty(CourseElements.TouchPenaltySeconds);
                run.AddPenalty(CourseElements.TouchPenaltySeconds);
            }
        }

        Step(plane, 30);
        var deltas = run.Zones.Select(z => StuntRunHud.SplitDelta(run, z, best)).ToArray();
        var segmentDeltas = run.Zones.Select(z => StuntRunHud.SegmentDelta(run, z, bestSegments)).ToArray();
        ctx.Check(run.AllComplete && flashes.Select((f, i) => f == StuntRunHud.ClearedFlash(run, run.Zones[i], best, bestSegments)).All(x => x),
            $"the second run's every flash carries its deltas to the best segment and the stored split: {string.Join(" | ", flashes)}");
        ctx.Check(segmentDeltas[1] is > -3.5f and < -2.5f && segmentDeltas[2] is > 5.5f and < 6.5f
                && flashes[2]!.Contains($"  {StuntRunHud.DeltaText(segmentDeltas[2]!.Value)} / ", System.StringComparison.Ordinal),
            $"…segment 2 about 3 s faster, and segment 3, holding both touches, about 6 s slower: {string.Join(", ", segmentDeltas)}");
        ctx.Check(deltas[0] is > -0.5f and < 0.5f && deltas[1] is > -3.5f and < -2.5f && deltas[2] is > 2.5f and < 3.5f
                && flashes[1]!.EndsWith($" / {StuntRunHud.DeltaText(deltas[1]!.Value)}", System.StringComparison.Ordinal),
            $"…level at entry 1, ahead at entry 2 and behind at entry 3: {string.Join(", ", deltas)}");
        ctx.Check(!StuntRunHud.Behind(deltas[1]!.Value) && StuntRunHud.Behind(deltas[2]!.Value),
            $"…entry 2's flash draws green and entry 3's red");
        var after = ScoreStore.Load(scores);
        ctx.Check(run.Elapsed > bestTotal && after.GetBest(courseKey) == bestTotal && after.GetSplits(courseKey)?.SequenceEqual(best) == true,
            $"the slower run ({run.Elapsed} s against {bestTotal} s) leaves the stored best and its splits");
        var segmentsAfter = after.GetSegments(courseKey);
        var flown = ScoreStore.SegmentsOf(ScoreStore.SplitsOf(run)!);
        ctx.Check(bestSegments != null && segmentsAfter != null && segmentsAfter[1] == flown[1] && segmentsAfter[2] == bestSegments[2],
            $"…and its faster segment 2 is the best now, the first run's segment 3 kept: [{string.Join(", ", segmentsAfter ?? System.Array.Empty<float>())}]");
    }

    private static string Scores(TestContext ctx, string cell)
    {
        string path = Path.Combine(ctx.ScratchDir, "course-race-local", cell + "_scores.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Delete(path);
        return path;
    }

    // The race built from `spec`, each seat on its own course run. Once the window opens the `flown`
    // panes are placed through every entry, and their bests are read back from the file.
    private static void LocalRace(TestContext ctx, string cell, SessionSpec spec, Net.NetSeat[]? roster, string scores, int[] flown)
    {
        ctx.Check(spec is { Kind.Course: not null, Kind.CourseRefusal: null, Kind.Stunt: true } && spec.Aircraft.Players + spec.Match.VsBots.Count == 2,
            $"[{cell}] the spec flies {spec.Kind.Course} with {spec.Aircraft.Players} pane(s) and {spec.Match.VsBots.Count} bot(s), refusal {spec.Kind.CourseRefusal ?? "none"}");
        var end = NetCombatSuites.Ends.Open(ctx, spec, transport: null, isHost: true, 1, roster);
        try
        {
            var session = end.Session;
            var seats = end.Built ? session.SeatRigs.Select(r => r.Controller).ToArray() : Array.Empty<FlightController?>();
            var runs = seats.Select(s => s?.Modes.Stunt).ToArray();
            if (session.RaceDirector?.Race is not { } race || runs.Length != 2 || runs[0]?.Course is not { } course
                || runs[1]?.Course != course || ReferenceEquals(runs[0], runs[1]))
            {
                ctx.Check(false, $"[{cell}] the session builds a race of two seats, each on its own run of the course ({runs.Length} seat(s))");
                return;
            }

            if (session.FindChild("course_visuals", true, false) is not CourseVisuals visuals || visuals.Cues.Count != spec.Aircraft.Players)
            {
                ctx.Check(false, $"[{cell}] the course is drawn, with one cue set per pane");
                return;
            }

            var peers = new[] { session };
            bool opened = CourseFlight.Until(peers, () => race.MayStartRun);
            foreach (int i in flown)
            {
                var plane = seats[i]!;
                plane.Seat.UseKeyboard = false;
                plane.Seat.PadDevices = Array.Empty<int>();
                int crossed = course.Sequence.Count(entry => CourseFlight.Through(peers, plane, runs[i]!, course, entry));
                CourseFlight.Until(peers, () => race.Of(i)?.BestTime != null);
                string key = race.Of(i)?.ScoreKey ?? "";
                float? board = race.Of(i)?.BestTime;
                float? best = ScoreStore.Load(scores).GetBest(key);
                ctx.Check(opened && crossed == course.Sequence.Count && key.StartsWith($"course/{Chapter}/{Sample}/{course.Hash}/", StringComparison.Ordinal)
                        && best is > 0f && best == board,
                    $"[{cell}] seat {i} crosses {crossed} of {course.Sequence.Count} entries and records its best under '{key}' ({CourseFlight.Seconds(best)}, board {CourseFlight.Seconds(board)})");
                var splits = ScoreStore.Load(scores).GetSplits(key);
                ctx.Check(splits?.Length == course.Sequence.Count && splits.SequenceEqual(race.Of(i)!.Splits.Select(t => t ?? -1f)),
                    $"[{cell}] …with that run's splits, so a solo run after it shows the run delta: [{string.Join(", ", splits ?? Array.Empty<float>())}]");
            }

            if (seats[1] is { IsBotSeat: true })
            {
                BotCuts(ctx, cell, visuals, runs[1]!, course);
            }
            else
            {
                HeldAcrossTimeUp(ctx, cell, peers, race, new[] { seats[0]!, seats[1]! }, new[] { runs[0]!, runs[1]! }, course);
            }
        }
        finally
        {
            end.Close();
        }
    }

    // Both panes hold 1.5 s before time up, so each is on its approach to the first entry at time up.
    // Seat 0 crashes there, which ends its part at once. Seat 1 flies every entry after time up, and
    // its finish, the last run, ends the race long before the final run's cap.
    private static void HeldAcrossTimeUp(TestContext ctx, string cell, GameSession[] peers, StuntRace race,
        FlightController[] panes, StuntMission[] runs, Course course)
    {
        var racers = panes.Select(p => race.Of(p.PlayerIndex)!).ToArray();
        var started = racers.Select(r => r.RunsStarted).ToArray();
        var finished = racers.Select(r => r.RunsFinished).ToArray();
        race.Advance(race.TimeLeft - 1.5f);
        int holdSteps = Mathf.RoundToInt(TapHoldButton.PadHoldSeconds / GameClock.FixedDt) + 2;
        foreach (var pane in panes)
        {
            pane.HoldActionForTest(InputAction.Respawn, true);
        }

        int held = 0;
        CourseFlight.Until(peers, () => ++held > holdSteps);
        foreach (var pane in panes)
        {
            pane.HoldActionForTest(InputAction.Respawn, false);
        }

        bool up = CourseFlight.Until(peers, () => race.Phase != StuntRacePhase.Open);
        ctx.Check(up && race.Phase == StuntRacePhase.FinalRun && racers.All(r => r.InRun && r.OnApproach)
                  && racers.Select(r => r.RunsStarted).SequenceEqual(started) && runs.All(r => r.CompletedCount == 0),
            $"[{cell}] both panes, holding before time up, are on their approach at time up and counted as in a run ({race.Phase}, in a run {string.Join("/", racers.Select(r => r.InRun))}, on the approach {string.Join("/", racers.Select(r => r.OnApproach))})");

        CourseFlight.Until(peers, () => panes.All(p => !p.StartCount.Running));
        bool short0 = runs[0].Elapsed == 0f && runs[0].CompletedCount == 0;
        panes[0].DebugForceCrash();
        bool out0 = CourseFlight.Until(peers, () => !racers[0].InRun);
        ctx.Check(short0 && out0 && runs[0].Stopped && racers[0].RunsStarted == started[0] && race.Phase == StuntRacePhase.FinalRun && racers[1].OnApproach,
            $"[{cell}] seat 0's crash short of the first entry ends its part at once, its run stopped and never started, while seat 1 is still on its approach (short of it {short0}, stopped {runs[0].Stopped}, runs started {racers[0].RunsStarted - started[0]}, {race.Phase})");

        int crossed = course.Sequence.Count(entry => CourseFlight.Through(peers, panes[1], runs[1], course, entry));
        ctx.Check(crossed == course.Sequence.Count && racers[1].RunsStarted == started[1] + 1 && racers[1].RunsFinished == finished[1] + 1
                  && race.Ended && race.WindowElapsed - race.WindowSeconds < 30f,
            $"[{cell}] seat 1's run starts at its first entry after time up and its finish counts on the board, ending the race with nobody left in a run ({crossed} of {course.Sequence.Count} entries, runs {racers[1].RunsStarted - started[1]} started and {racers[1].RunsFinished - finished[1]} finished, ended {race.Ended} {race.WindowElapsed - race.WindowSeconds:0.0} s after time up)");
    }

    // The bot's run brushes a pylon gate's left course pylon and another racer's cut takes the right.
    // The drawing follows the bot's run, so the left is cut. The run's reset, the path every rerun
    // takes, stands both whole: one shared restore.
    private static void BotCuts(TestContext ctx, string cell, CourseVisuals visuals, StuntMission run, Course course)
    {
        int g = course.Gates.ToList().FindIndex(x => x.Kind == CourseGateKind.PylonGate);
        if (g < 0)
        {
            ctx.Check(false, $"[{cell}] the course has a pylon gate to brush");
            return;
        }

        var gate = course.Gates[g];
        var stump = (ShaderMaterial)visuals.GateNodes[g].GetNode<MeshInstance3D>("pylon_left").MaterialOverride;
        var right = (ShaderMaterial)visuals.GateNodes[g].GetNode<MeshInstance3D>("pylon_right").MaterialOverride;
        float Top() => stump.GetShaderParameter("clip_hi_m").AsSingle();
        float RightTop() => right.GetShaderParameter("clip_hi_m").AsSingle();
        float height = 0.4f * gate.Height;
        float radius = Mathf.Lerp(CourseGateShape.PylonBaseRadius(gate), CourseGateShape.PylonTopRadius(gate), height / gate.Height);
        var pose = CourseMotion.Pose(gate, run.SimSeconds());
        run.Relocated();
        run.Update(pose * new Vector3((-0.5f * gate.Width) - radius - 10f, height, 0.3f), 1f);
        run.Update(pose * new Vector3((-0.5f * gate.Width) - radius - 0.5f, height, 0.3f), 1f);
        double now = run.SimSeconds();
        visuals.Cut(g, CourseElement.RightCoursePylon, height, now);
        visuals.Pose(now + 0.1);
        ctx.Check(Top() < gate.Height && RightTop() < gate.Height,
            $"[{cell}] the bot's touch cuts {gate.Id}'s left course pylon at {Top().ToString("0.00", CultureInfo.InvariantCulture)} m, beside another racer's cut");
        run.Reset();
        visuals.Pose(now + 0.2);
        ctx.Check(Top() == CoursePylonCut.NoClipM && RightTop() == CoursePylonCut.NoClipM,
            $"[{cell}] the bot's rerun stands every course pylon whole, the other racer's cut included");
    }

    private static GateDirection Flip(GateDirection d) => d == GateDirection.Forward ? GateDirection.Reverse : GateDirection.Forward;

    // A --det session's clock advances only in its frame callback, which a suite must not reach.
    // The step is thus the clock's and the pilot's own.
    private static void Step(FlightController plane, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            GameClock.Current!.BeginFrame(GameClock.FixedDt);
            plane.SimStep(GameClock.FixedDt);
        }
    }
    // The sample's heights against the C1 ground: a pylon gate stands on it, a ring clears it.
    private static void Ground(TestContext ctx, SubViewport pane, Course course)
    {
        var space = pane.FindWorld3D().DirectSpaceState;
        foreach (var gate in course.Gates)
        {
            // From a ring's centre, under its zeppelin's collider.
            float top = gate.IsRing ? gate.Position.Y : 4000f;
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
                new Vector3(gate.Position.X, top, gate.Position.Z), new Vector3(gate.Position.X, -500f, gate.Position.Z), CollisionLayers.World));
            if (hit.Count == 0)
            {
                ctx.Note($"{gate.Id}: no ground hit under ({gate.Position.X:0}, {gate.Position.Z:0})");
                continue;
            }

            float ground = hit["position"].AsVector3().Y;
            ctx.Note($"{gate.Id}: ground {ground:0.0} m under ({gate.Position.X:0}, {gate.Position.Z:0}), gate at {gate.Position.Y:0.0}");
            ctx.Check(gate.Kind == CourseGateKind.PylonGate ? Mathf.Abs(gate.Position.Y - ground) < 3f : gate.Position.Y - (gate.Diameter / 2f) > ground + 10f,
                $"{gate.Id} {(gate.Kind == CourseGateKind.PylonGate ? "stands on" : "clears")} the C1 ground at {ground:0.0} m");
        }
    }
}
