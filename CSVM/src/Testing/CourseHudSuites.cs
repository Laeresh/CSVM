using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Launch;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A course run's HUD and world cues. On a hand-made course the run HUD's words, its
/// flashes, the wrong-side cross and the dim highlight are read across every entry and a touch. In a C1
/// <c>--course=</c> flight the HUD and the cues are photographed into a montage for the user to judge.
/// A suite's single frame never reaches the deferred redraw, so the montage calls the two HUD
/// controls' own <c>_Draw</c> onto their cleared canvas items.</summary>
internal static class CourseHudSuites
{
    private const string Chapter = "C1";
    private const string Sample = "sample_out_and_back";
    private const int PaneWidth = 1280;
    private const int PaneHeight = 720;
    private const float LeadM = 8f;
    private const int CrossSteps = 20;
    private const float WidthM = 40f;
    private const float HeightM = 30f;
    private const float TouchHeightM = 12f;

    [Suite("course-hud",
        "a course run's HUD reads GATE n/N with the clock and penalty time, no intro line, a GATE n flash "
        + "with the split and a +3 s flash only for a touch that added time; its next entry's gate carries "
        + "a red cross across its opening only while the aircraft is on its wrong side and "
        + "in range, with a band against strobing, posed with the bobbing ring, and the gate after it a dim "
        + "fill; in a C1 --course= flight the HUD, marker and cues are photographed into a montage")]
    internal static void CourseHud(TestContext ctx)
    {
        CheckRun(ctx);
        Montage(ctx);
    }

    [Suite("course-pane-cues",
        "split screen course cues are one set per pane, keyed on the pane and never on the seat: with a bot "
        + "on seat 0, P1 on seat 1, a bot between the panes on seat 2 and P2 on seat 3, each racing "
        + "their own copy of a three-gate course, each pane's "
        + "cross and dim fill follow its own pilot's run on that pane's own visual layer, which only its "
        + "own pane, spyglass disc and photograph draw; each cross holds its own wrong-side band, a "
        + "spectating pane's cues hide and come back, a rebuilt pilot's new run is picked up, every cue "
        + "draws on the gates' pooled course shader, and a single pane keeps the one default-layer set")]
    internal static void CoursePaneCues(TestContext ctx)
    {
        var gates = new[]
        {
            new CourseGate("a", CourseGateKind.PylonGate, new Vector3(0f, 100f, -500f), 0f, WidthM, HeightM, 0f),
            new CourseGate("b", CourseGateKind.PylonGate, new Vector3(0f, 100f, -1500f), 0f, WidthM, HeightM, 0f),
            new CourseGate("c", CourseGateKind.PylonGate, new Vector3(0f, 100f, -2500f), 0f, WidthM, HeightM, 0f),
        };
        var course = new Course(Chapter, "panes", new SpawnPoint(new Vector3(0f, 100f, 0f), 0f), gates,
            gates.Select(g => new SequenceEntry(g.Id, GateDirection.Forward)).ToArray());
        const double now = 1.0;
        StuntMission Run()
        {
            var run = StuntMission.ForCourse(course)!;
            run.SimSeconds = () => now;
            return run;
        }

        // Seat 0 is a bot flying the loaded run, as GameSession's own copy is seat 0's. Another bot
        // sits between the panes, so neither pane's seat is its pane index.
        var bot = Run();
        var between = new FlightController { Modes = { Stunt = Run() }, PlayerIndex = 2 };
        var pilots = new[] { new FlightController { Modes = { Stunt = Run() }, PlayerIndex = 1 }, new FlightController { Modes = { Stunt = Run() }, PlayerIndex = 3 } };
        var panes = new[]
        {
            new PlayerRig { Index = 0, VisualLayer = SplitScreen.PlayerVisualLayer(0), Controller = pilots[0] },
            new PlayerRig { Index = 1, VisualLayer = SplitScreen.PlayerVisualLayer(1), Controller = pilots[1] },
        };
        var visuals = CourseVisuals.Build(course).Follow(bot);
        visuals.ShowPaneCues(panes);
        var solo = CourseVisuals.Build(course).Follow(bot);
        solo.ShowPaneCues(new[] { new PlayerRig { Index = 0, VisualLayer = 0, Controller = pilots[0] } });
        var rebuilt = new FlightController { Modes = { Stunt = Run() } };
        ctx.Host.AddChild(visuals);
        ctx.Host.AddChild(solo);
        try
        {
            ctx.Check(visuals.Cues.Count == 2 && solo.Cues.Count == 1, $"one cue set per pane: {visuals.Cues.Count} for two panes, {solo.Cues.Count} for one");
            if (visuals.Cues.Count != 2 || solo.Cues.Count != 1)
            {
                return;
            }

            PaneLayers(ctx, visuals);
            var pooled = ((ShaderMaterial)visuals.GateNodes[0].GetNode<MeshInstance3D>("pylon_left").MaterialOverride).Shader;
            ctx.Check(visuals.Cues.Concat(solo.Cues).All(c => ReferenceEquals(((ShaderMaterial)c.Cross.MaterialOverride).Shader, pooled)
                    && ReferenceEquals(((ShaderMaterial)c.Highlight.MaterialOverride).Shader, pooled)),
                $"every cue draws on the gates' own pooled course shader");
            var single = solo.Cues[0];
            ctx.Check(single.Cross.Layers == CullLayers.EveryCameraLayer && single.Highlight.Layers == CullLayers.EveryCameraLayer
                    && single.Cross.Name == "wrong_side_cross" && single.Highlight.Name == "after_highlight",
                $"a single pane's set keeps the default layer and names: {single.Cross.Name} on {single.Cross.Layers}, {single.Highlight.Name} on {single.Highlight.Layers}");

            // Both bots are two entries in, P1 one, P2 none. A set keyed on a seat would show seat
            // 1's or seat 2's state, never P2's.
            foreach (var botRun in new[] { bot, between.Modes.Stunt! })
            {
                Cross(botRun, gates[0], GateDirection.Forward, now);
                Cross(botRun, gates[1], GateDirection.Forward, now);
            }

            Cross(pilots[0].Modes.Stunt!, gates[0], GateDirection.Forward, now);
            Place(pilots[1].Modes.Stunt!, visuals, gates[0], new Vector3(0f, 0f, -60f), now);
            Pane(ctx, visuals, 0, gates[2], cross: null, now, "P1 on seat 1, one entry in and short of b");
            Pane(ctx, visuals, 1, gates[1], cross: gates[0], now, "P2 on seat 3, past the seat-2 bot, none in and 60 m past a");

            // Each cross holds its own band.
            Place(pilots[0].Modes.Stunt!, visuals, gates[1], new Vector3(0f, 0f, -60f), now);
            Place(pilots[1].Modes.Stunt!, visuals, gates[0], new Vector3(0f, 0f, 1f), now);
            Pane(ctx, visuals, 0, gates[2], cross: gates[1], now, "P1 60 m past b");
            Pane(ctx, visuals, 1, gates[1], cross: gates[0], now, "P2 1 m back from a, inside its band");
            Place(pilots[1].Modes.Stunt!, visuals, gates[0], new Vector3(0f, 0f, 3f), now);
            Pane(ctx, visuals, 0, gates[2], cross: gates[1], now, "P1 still past b");
            Pane(ctx, visuals, 1, gates[1], cross: null, now, "P2 3 m back from a");

            // A spectating pane hides its own set only.
            pilots[1].Spectating = true;
            visuals.Pose(now);
            ctx.Check(!visuals.Cues[1].Cross.Visible && !visuals.Cues[1].Highlight.Visible, $"P2 spectating: no cross, no fill");
            Pane(ctx, visuals, 0, gates[2], cross: gates[1], now, "P1 while P2 spectates");
            pilots[1].Spectating = false;
            visuals.Pose(now);
            Pane(ctx, visuals, 1, gates[1], cross: null, now, "P2 handed back");

            // A rebuilt pilot flies a new run, which the pane's set picks up with its cross unheld.
            Place(pilots[1].Modes.Stunt!, visuals, gates[0], new Vector3(0f, 0f, -60f), now);
            Pane(ctx, visuals, 1, gates[1], cross: gates[0], now, "P2 60 m past a again");
            Place(rebuilt.Modes.Stunt!, visuals, gates[0], new Vector3(0f, 0f, -1f), now);
            panes[1].Controller = rebuilt;
            visuals.Pose(now);
            Pane(ctx, visuals, 1, gates[1], cross: null, now, "P2's rebuilt pilot 1 m past a, inside a band a fresh cross does not show in");
        }
        finally
        {
            visuals.Free();
            solo.Free();
            rebuilt.Free();
            between.Free();
            foreach (var pilot in pilots)
            {
                pilot.Free();
            }
        }
    }

    // A pylon gate flown forward, a ring forward, then the pylon gate back the other way.
    private static void CheckRun(TestContext ctx)
    {
        var p = new CourseGate("p", CourseGateKind.PylonGate, new Vector3(10f, 5f, -20f), 30f, WidthM, HeightM, 0f);
        var r = new CourseGate("r", CourseGateKind.BalloonRing, new Vector3(-150f, 60f, -300f), 30f, 0f, 0f, 40f);
        var course = new Course(Chapter, "hud", new SpawnPoint(new Vector3(0f, 100f, 200f), 30f), new[] { p, r },
            new[] { new SequenceEntry("p", GateDirection.Forward), new SequenceEntry("r", GateDirection.Forward), new SequenceEntry("p", GateDirection.Reverse) });
        double now = 1.0;
        var run = StuntMission.ForCourse(course)!;
        run.SimSeconds = () => now;
        run.GateMotion = (g, t) => CourseMotion.Offset(course.Gates[g], t);
        var hud = StuntRunHud.Build(run);
        var visuals = CourseVisuals.Build(course).Follow(run);
        visuals.ShowCues(() => run);
        ctx.Host.AddChild(hud);
        ctx.Host.AddChild(visuals);
        try
        {
            visuals.Pose(now);
            ctx.Check(StuntRunHud.StatusLine(run) == "0:00.0    GATE 1/3" && run.IntroLine.Length == 0 && hud.FlashLine == null,
                $"before the first entry: '{StuntRunHud.StatusLine(run)}', no intro line");
            Cues(ctx, visuals, course, 0, now, "before the aircraft has a place", shown: false);
            Place(run, visuals, p, new Vector3(0f, 0f, 60f), now);
            Cues(ctx, visuals, course, 0, now, "60 m short of the first gate", shown: false);
            Place(run, visuals, p, new Vector3(0f, 0f, -60f), now);
            Cues(ctx, visuals, course, 0, now, "60 m past the first gate, its wrong side", shown: true);
            Place(run, visuals, p, new Vector3(0f, 0f, 1f), now);
            Cues(ctx, visuals, course, 0, now, "1 m back on the right side, inside the band", shown: true);
            Place(run, visuals, p, new Vector3(0f, 0f, 3f), now);
            Cues(ctx, visuals, course, 0, now, "3 m back on the right side", shown: false);
            Place(run, visuals, p, new Vector3(0f, 0f, -900f), now);
            Cues(ctx, visuals, course, 0, now, "900 m past the first gate, out of range", shown: false);

            Brush(run, p, now);
            ctx.Check(run.PenaltyCount == 0 && hud.PenaltyLine == null, $"a touch before the first entry adds no time and flashes nothing");

            Cross(run, p, GateDirection.Forward, now);
            visuals.Pose(now);
            ctx.Check(hud.FlashLine == "GATE 1  0:00.0" && StuntRunHud.StatusLine(run) == "0:00.0    GATE 2/3",
                $"entry 1 flashes '{hud.FlashLine}' and the line reads '{StuntRunHud.StatusLine(run)}'");
            Cues(ctx, visuals, course, 1, now, "after entry 1, short of the ring", shown: false);

            now += 2.0;
            run.Tick(2f);
            Brush(run, p, now);
            ctx.Check(hud.PenaltyLine == "+3 s" && StuntRunHud.StatusLine(run) == "0:05.0    GATE 2/3    +3 s",
                $"a touch on the clock flashes '{hud.PenaltyLine}' and the line reads '{StuntRunHud.StatusLine(run)}'");
            ctx.Check(hud.StatusLines == 2, $"a High subtitle stays below the penalty flash's line: {hud.StatusLines} status lines");
            hud._Process(1.0);
            string? held = hud.PenaltyLine;
            hud._Process(0.7);
            ctx.Check(held == "+3 s" && hud.PenaltyLine == null && hud.FlashLine == null, $"both flashes stand 1.6 s: at 1 s '{held}', at 1.7 s '{hud.PenaltyLine}'");

            // From the ring's wrong side. The ring bobs between the two times; the cross rides with it.
            Place(run, visuals, r, new Vector3(0f, 0f, -60f), now = 10.0);
            var a = CrossAt(visuals, now);
            var b = CrossAt(visuals, now = 12.0);
            var expected = CourseMotion.Pose(r, 12.0).Origin;
            ctx.Check(visuals.Cues[0].Cross.Visible && a.DistanceTo(b) > 0.05f && b.DistanceTo(expected) < 1e-3f,
                $"the cross rides the bobbing ring: moved {a.DistanceTo(b):0.000} m, {b.DistanceTo(expected):0.0000} m off the ring's pose");

            Cross(run, r, GateDirection.Forward, now);
            visuals.Pose(now);
            Cues(ctx, visuals, course, 2, now, "past the ring, the reverse entry's right side", shown: false);
            Place(run, visuals, p, new Vector3(0f, 0f, 60f), now);
            Cues(ctx, visuals, course, 2, now, "behind the pylon gate, the reverse entry's wrong side", shown: true);
            Cross(run, p, GateDirection.Reverse, now);
            visuals.Pose(now);
            ctx.Check(run.AllComplete && !visuals.Cues[0].Cross.Visible && !visuals.Cues[0].Highlight.Visible && StuntRunHud.StatusLine(run).Contains("GATE 3/3"),
                $"the finished run shows no cue and reads '{StuntRunHud.StatusLine(run)}'");
            run.Reset();
            visuals.Pose(now);
            Cues(ctx, visuals, course, 0, now, "after a rerun", shown: false);
        }
        finally
        {
            hud.Free();
            visuals.Free();
        }
    }

    // Pane `pane`'s fill on `after` and its cross on `cross`, or no cross.
    private static void Pane(TestContext ctx, CourseVisuals visuals, int pane, CourseGate after, CourseGate? cross, double now, string when)
    {
        var cues = visuals.Cues[pane];
        var fill = CourseMotion.Pose(after, now) * Centre(after);
        ctx.Check(cues.Highlight.Visible && cues.Highlight.Transform.Origin.DistanceTo(fill) < 1e-3f,
            $"{when}: its fill stands on {after.Id}, {cues.Highlight.Transform.Origin.DistanceTo(fill):0.0} m off");
        if (cross == null)
        {
            ctx.Check(!cues.Cross.Visible, $"{when}: no cross");
            return;
        }

        var at = CourseMotion.Pose(cross, now) * Centre(cross);
        ctx.Check(cues.Cross.Visible && cues.Cross.Transform.Origin.DistanceTo(at) < 1e-3f,
            $"{when}: its cross stands on {cross.Id}, shown {cues.Cross.Visible}");
    }

    // Each pane's set is drawn by that pane's camera, spyglass disc and photograph, and by no other pane's.
    private static void PaneLayers(TestContext ctx, CourseVisuals visuals)
    {
        for (int i = 0; i < 2; i++)
        {
            uint own = SplitScreen.OwnViewCullMask(SplitScreen.PlayerCullMask(i), i);
            uint other = SplitScreen.OwnViewCullMask(SplitScreen.PlayerCullMask(1 - i), 1 - i);
            uint disc = SpyglassView.DiscMask(own, SplitScreen.OwnAirframeLayer(i), enhanced: true);
            uint photo = DangerZonePhotograph.PhotoMask(own);
            foreach (var cue in new[] { visuals.Cues[i].Cross, visuals.Cues[i].Highlight })
            {
                ctx.Check(cue.Layers == SplitScreen.PlayerVisualLayer(i) && (cue.Layers & own) != 0
                        && (cue.Layers & disc) != 0 && (cue.Layers & photo) != 0 && (cue.Layers & other) == 0,
                    $"P{i + 1}'s {cue.Name} is on its pane's own layer {cue.Layers}, drawn by its pane, disc and photograph and not by P{2 - i}'s pane");
            }
        }
    }

    // The red cross across entry `next`'s clear opening when `shown`, and the dim fill on the entry after's.
    private static void Cues(TestContext ctx, CourseVisuals visuals, Course course, int next, double now, string when, bool shown)
    {
        var cross = visuals.Cues[0].Cross;
        var highlight = visuals.Cues[0].Highlight;
        var entry = course.Sequence[next];
        var gate = course.Gates.First(g => g.Id == entry.GateId);
        if (shown)
        {
            var pose = CourseMotion.Pose(gate, now);
            var size = cross.Mesh?.GetAabb().Size ?? Vector3.Zero;
            bool inside = gate.Kind == CourseGateKind.PylonGate
                ? size.X <= gate.Width + 1e-3f && size.Y <= gate.Height + 1e-3f
                : new Vector2(size.X, size.Y).Length() <= gate.Diameter + 0.01f;
            ctx.Check(cross.Visible && inside && cross.Transform.Origin.DistanceTo(pose * Centre(gate)) < 1e-3f
                    && cross.Transform.Basis.IsEqualApprox(pose.Basis),
                $"{when}: the red cross stands across {gate.Id}'s opening in its plane: shown {cross.Visible}, {size.X:0.0} x {size.Y:0.0} m");
        }
        else
        {
            ctx.Check(!cross.Visible, $"{when}: no cross on {gate.Id}");
        }

        if (next + 1 < course.Sequence.Count)
        {
            var after = course.Gates.First(g => g.Id == course.Sequence[next + 1].GateId);
            ctx.Check(highlight.Visible && highlight.Transform.Origin.DistanceTo(CourseMotion.Pose(after, now) * Centre(after)) < 1e-3f,
                $"{when}: the gate after it, {after.Id}, is dimly filled");
        }
        else
        {
            ctx.Check(!highlight.Visible, $"{when}: no entry after the next, no fill");
        }
    }

    // The aircraft's place, in the gate's frame from its aperture's middle, as the run's next step sees it.
    private static void Place(StuntMission run, CourseVisuals visuals, CourseGate gate, Vector3 offset, double now)
    {
        run.Relocated();
        run.Update(CourseMotion.Pose(gate, now) * (Centre(gate) + offset));
        visuals.Pose(now);
    }

    private static Vector3 CrossAt(CourseVisuals visuals, double now)
    {
        visuals.Pose(now);
        return visuals.Cues[0].Cross.Transform.Origin;
    }

    private static Vector3 Centre(CourseGate gate) => CourseGateShape.OpeningCentre(gate);

    private static void Cross(StuntMission run, CourseGate gate, GateDirection direction, double now)
    {
        var pose = CourseMotion.Pose(gate, now);
        float lead = direction == GateDirection.Forward ? 5f : -5f;
        run.Relocated();
        run.Update(pose * (Centre(gate) + (Vector3.Back * lead)));
        run.Update(pose * (Centre(gate) + (Vector3.Forward * lead)));
    }

    // Into the left course pylon's outside from clear of it, beside the gate's plane.
    private static void Brush(StuntMission run, CourseGate gate, double now)
    {
        var pose = CourseMotion.Pose(gate, now);
        float radius = Mathf.Lerp(CourseGateShape.PylonBaseRadius(gate), CourseGateShape.PylonTopRadius(gate), TouchHeightM / gate.Height);
        run.Relocated();
        run.Update(pose * new Vector3((-0.5f * gate.Width) - radius - 10f, TouchHeightM, 0.3f), 1f);
        run.Update(pose * new Vector3((-0.5f * gate.Width) - radius - 0.5f, TouchHeightM, 0.3f), 1f);
    }

    // The shipped sample flown in a C1 --det session. Its pane is photographed with the run HUD and
    // the target HUD drawn, and the wrong-side cross from the side.
    private static void Montage(TestContext ctx)
    {
        var ambient = NetCombatSuites.Ambient.Save();
        string? savedShots = StuntCapture.DirectoryOverride;
        StuntCapture.DirectoryOverride = Path.Combine(ctx.ScratchDir, "course-hud");
        var spec = SessionSpec.Parse(new[] { $"--course={Chapter}/{Sample}", "--det", "--view=chase", "--mute", "--no-pads" });
        var pane = new SubViewport
        {
            Size = new Vector2I(PaneWidth, PaneHeight),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        var camera = new Camera3D { Fov = 60f, Far = 20000f };
        var sun = new DirectionalLight3D { RotationDegrees = new Vector3(-45, 150, 0), LightEnergy = WeatherRig.DefaultEnergies.Sun, ShadowEnabled = false };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = Colors.White,
            AmbientLightEnergy = WeatherRig.DefaultEnergies.Ambient,
        };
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
            Env = env,
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
        });
        pane.AddChild(session);
        var views = new List<SubViewport>();
        try
        {
            bool built = session.StartSession();
            if (!built || session.SeatRigs.FirstOrDefault()?.Controller is not { } plane
                || plane.Modes.Stunt is not { Course: { } course } run
                || plane.PilotHud.StuntRun is not { } hud || plane.PilotHud.TargetHud is not { } targets
                || session.FindChild("course_visuals", true, false) is not CourseVisuals visuals)
            {
                ctx.Check(false, $"a --course={Chapter}/{Sample} flight builds with its run HUD, target HUD and course visuals");
                return;
            }

            // The spyglass disc draws through calls this frame cannot make outside the deferred redraw.
            targets.SpyglassOn = false;
            string dir = Path.Combine(ctx.ScratchDir, "course-hud");
            Directory.CreateDirectory(dir);
            var shots = new List<(string Name, Image Image)>();
            var gates = course.Gates.ToList();
            CourseGate Gate(int entry) => gates.First(g => g.Id == course.Sequence[entry].GateId);
            bool Shoot(string name, SubViewport view, bool withHud, (Vector3 Eye, Vector3 At)? seat = null)
            {
                visuals.Pose(run.SimSeconds());
                if (seat is { } placed)
                {
                    camera.LookAtFromPosition(placed.Eye, placed.At, Vector3.Up);
                }

                if (withHud)
                {
                    DrawHud(hud, targets);
                }

                Settle(view);
                if (Render(view) is not { } image)
                {
                    ctx.Note($"{name}: no image, the process draws nothing");
                    return false;
                }

                image.SavePng(Path.Combine(dir, name + ".png"));
                shots.Add((name, image));
                return true;
            }

            SubViewport Side(CourseGate gate)
            {
                var pose = CourseMotion.Pose(gate, run.SimSeconds());
                var eye = pose * (Centre(gate) + new Vector3(70f, 12f, -10f));
                var view = Eye(ctx, pane, camera, eye, pose * Centre(gate));
                views.Add(view);
                return view;
            }

            Step(plane, hud, 5);
            ctx.Check(Through(plane, hud, run, course, 0), $"the sample's first entry counts");

            // (1) On the approach to the ring, entry 2, the clock running.
            var ring = Gate(1);
            Approach(plane, hud, run, ring, GateDirection.Forward, 220f);
            visuals.Pose(run.SimSeconds());
            ctx.Check(run.CompletedCount == 1 && targets.Selected?.DisplayName == "Gate 2" && !visuals.Cues[0].Cross.Visible,
                $"approaching entry 2 the right way, no cross: selected '{targets.Selected?.DisplayName}', status '{StuntRunHud.StatusLine(run)}'");
            if (!Shoot("hud-next-gate", pane, withHud: true))
            {
                return;
            }

            var after = Gate(2);
            var afterPose = CourseMotion.Pose(after, run.SimSeconds());
            var fillView = Eye(ctx, pane, camera, afterPose * (Centre(after) + new Vector3(30f, 8f, 140f)), afterPose * Centre(after));
            views.Add(fillView);
            Shoot("dim-fill-next-after", fillView, withHud: false);

            // (2) Through the ring, then outside the next pylon gate's left course pylon: time added.
            ctx.Check(Through(plane, hud, run, course, 1), $"the sample's second entry counts");
            int touched = 0;
            run.ElementTouched += t => touched += t.TimeAdded ? 1 : 0;
            var pylons = Gate(2);
            var pylonPose = CourseMotion.Pose(pylons, run.SimSeconds());
            // High on the course pylon: the ground rises short of this gate, and a low pass meets it.
            var outside = new Vector3((-0.5f * pylons.Width) - 1.5f, 0.8f * pylons.Height, 0f);
            plane.RespawnAt(pylonPose * (outside + (Vector3.Back * 40f)), pylonPose * (outside + (Vector3.Forward * 40f)));
            for (int i = 0; i < 120 && touched == 0; i++)
            {
                Step(plane, hud, 1);
            }

            Step(plane, hud, 20);
            ctx.Check(touched > 0 && run.CompletedCount == 2 && hud.PenaltyLine == "+3 s",
                $"a brush of {pylons.Id}'s left course pylon adds time: flash '{hud.PenaltyLine}', status '{StuntRunHud.StatusLine(run)}'");
            // The chase camera stands in the course pylon here, so the pane's camera watches the gate.
            Shoot("hud-penalty", pane, withHud: true,
                (pylonPose * new Vector3((-0.5f * pylons.Width) - 30f, 0.7f * pylons.Height, 70f), pylonPose * Centre(pylons)));

            // (3) The last entry flies the ring back the other way: first met from its wrong side, then
            // from its right one.
            ctx.Check(Through(plane, hud, run, course, 2) && Through(plane, hud, run, course, 3), $"the sample's third and fourth entries count");
            Approach(plane, hud, run, ring, GateDirection.Forward, 220f);
            visuals.Pose(run.SimSeconds());
            ctx.Check(run.CompletedCount == 4 && course.Sequence[4].Direction == GateDirection.Reverse && visuals.Cues[0].Cross.Visible,
                $"approaching the reverse entry from its wrong side, the cross shows: status '{StuntRunHud.StatusLine(run)}'");
            Shoot("hud-wrong-side", pane, withHud: true);
            Shoot("side-wrong-side", Side(ring), withHud: false);
            Approach(plane, hud, run, ring, GateDirection.Reverse, 220f);
            visuals.Pose(run.SimSeconds());
            ctx.Check(run.CompletedCount == 4 && !visuals.Cues[0].Cross.Visible,
                $"approaching the reverse entry from its right side, no cross");
            Shoot("hud-reverse", pane, withHud: true);

            if (shots.Count > 0)
            {
                string montage = Path.Combine(dir, "montage.png");
                Grid(shots.Select(s => s.Image).ToList(), 2).SavePng(montage);
                ctx.Note($"montage {montage}: {string.Join(", ", shots.Select(s => s.Name))}");
            }
        }
        finally
        {
            foreach (var view in views)
            {
                view.Free();
            }

            session.Free();
            pane.Free();
            ambient.Restore();
            StuntCapture.DirectoryOverride = savedShots;
        }
    }

    // The aircraft placed on the entry's way in, `distance` short of the gate, and flown a second.
    private static void Approach(FlightController plane, StuntRunHud hud, StuntMission run, CourseGate gate, GateDirection direction, float distance)
    {
        var pose = CourseMotion.Pose(gate, run.SimSeconds());
        float side = direction == GateDirection.Forward ? 1f : -1f;
        plane.RespawnAt(pose * (Centre(gate) + (Vector3.Back * distance * side)), pose * Centre(gate));
        Step(plane, hud, 60);
    }

    // The aircraft placed short of the entry's gate and flown through it, as course-launch does.
    private static bool Through(FlightController plane, StuntRunHud hud, StuntMission run, Course course, int entry)
    {
        var e = course.Sequence[entry];
        var gate = course.Gates.First(g => g.Id == e.GateId);
        float lead = e.Direction == GateDirection.Forward ? LeadM : -LeadM;
        var pose = CourseMotion.Pose(gate, run.SimSeconds());
        plane.RespawnAt(pose * (Centre(gate) + (Vector3.Back * lead)), pose * (Centre(gate) + (Vector3.Forward * lead)));
        int before = run.CompletedCount;
        for (int i = 0; i < CrossSteps && run.CompletedCount == before; i++)
        {
            Step(plane, hud, 1);
        }

        return run.CompletedCount > before;
    }

    // A --det session's clock advances only in its frame callback, which a suite must not reach. The
    // step is thus the clock's, the pilot's and its frame's, which moves the chase camera and the HUD.
    private static void Step(FlightController plane, StuntRunHud hud, int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            GameClock.Current!.BeginFrame(GameClock.FixedDt);
            plane.SimStep(GameClock.FixedDt);
            plane._Process(GameClock.FixedDt);
            hud._Process(GameClock.FixedDt);
        }
    }

    private static void DrawHud(StuntRunHud hud, TargetHud targets)
    {
        hud._Process(0.0);
        RenderingServer.CanvasItemClear(hud.GetCanvasItem());
        hud._Draw();
        targets._Process(0.0);
        RenderingServer.CanvasItemClear(targets.GetCanvasItem());
        targets._Draw();
    }

    // A viewport of its own on the flight's world, with the session's environment and cull mask.
    private static SubViewport Eye(TestContext ctx, SubViewport pane, Camera3D seat, Vector3 eye, Vector3 at)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(PaneWidth, PaneHeight),
            World3D = pane.FindWorld3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        var camera = new Camera3D { Fov = 60f, Far = 20000f, Current = true, Environment = seat.Environment, CullMask = seat.CullMask };
        view.AddChild(camera);
        ctx.Host.AddChild(view);
        camera.MakeCurrent();
        camera.LookAtFromPosition(eye, at, Vector3.Up);
        return view;
    }

    private static Image? Render(SubViewport view)
    {
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        RenderingServer.ForceDraw();
        RenderingServer.ForceDraw();
        var image = view.GetTexture()?.GetImage();
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        return image == null || image.IsEmpty() ? null : image;
    }

    // A suite never reaches the frame's transform flush, so every pose a render reads is pushed first.
    private static void Settle(Node node)
    {
        (node as Node3D)?.ForceUpdateTransform();
        foreach (var child in node.GetChildren())
        {
            Settle(child);
        }
    }

    private static Image Grid(IReadOnlyList<Image> tiles, int columns)
    {
        int rows = (tiles.Count + columns - 1) / columns;
        var grid = Image.CreateEmpty(PaneWidth * columns, PaneHeight * rows, false, Image.Format.Rgb8);
        for (int i = 0; i < tiles.Count; i++)
        {
            var tile = (Image)tiles[i].Duplicate();
            tile.Convert(Image.Format.Rgb8);
            grid.BlitRect(tile, new Rect2I(0, 0, PaneWidth, PaneHeight), new Vector2I(i % columns * PaneWidth, i / columns * PaneHeight));
        }

        return grid;
    }
}
