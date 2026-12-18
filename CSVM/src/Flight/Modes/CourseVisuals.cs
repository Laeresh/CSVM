using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Camera;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Modes;

/// <summary>
/// A course's gates: banded course pylons, a ring under a zeppelin (<c>data/race_gate_models/zep_ring.py</c>)
/// and chequered towers, the towers and zeppelin world colliders. One child node per pool gate, in pool
/// order, stands at <see cref="CourseMotion"/>'s pose each frame, the course pylons' fabric ripple drawn
/// only, on <c>csky_time</c>. A touched course pylon is cut and regrows
/// (<see cref="CoursePylonCut"/>) through its own materials' uniforms, and any racer's touch cuts
/// it everywhere (<see cref="FollowSeats"/>). Each pane's cues
/// (<see cref="ShowCues"/>) cross its run's next gate in red from the wrong side and dimly
/// fill the gate after it. Everything is lit by the zone's
/// per-vertex sun and fogged as the faithful aircraft are, casts no shadow, and is sized and coloured to tune.
/// </summary>
public sealed partial class CourseVisuals : Node3D
{
    /// <summary>The zep ring model file, glTF binary, its clear opening 1 across.</summary>
    public const string ZepRingFile = "res://data/race_gate_models/zep_ring.glb.bin";

    private const float StartLengthM = 6f;

    // A tower's chequer square as a fraction of the gate's height, TUNE: four across a tower's base.
    private const float CheckerShare = CourseGateShape.TowerBaseSide / 4f;

    // The hull's fabric: gores round it, and the spacing of its frames in the model's units (the opening is 1), TUNE.
    private const float HullGores = 16f;

    private const float HullFrame = 0.2f;

    // How much of a propeller disc the dither drops, so it reads as a blur of blades, TUNE.
    private const float PropFade = 0.6f;

    // The run's cues, all TUNE. The cross's bar width is a share of its aperture's lesser side, and
    // its bars are this deep. The fade is how much of the following gate's dim fill the dither drops.
    private const float CrossBarShare = 0.03f;
    private const float CrossDepthM = 0.3f;
    private const float HighlightFade = 0.75f;
    private const float HighlightSlabM = 0.2f;

    // The wrong-side cross's gates, TUNE. It shows this far past the gate's plane and hides as far
    // back before it, so a pass along the plane cannot strobe it. The range gate keeps it near the
    // gate, with the same kind of band.
    private const float WrongSideM = 2f;
    private const float CrossShowRangeM = 800f;
    private const float CrossHideRangeM = 1000f;

    // The floodlit gates' sun term, TUNE: under a day zone's lit face, lower by night, where a bright gate glares on dark ground.
    private const float FloodlitDusk = 0.64f;
    private const float FloodlitNight = 0.43f;

    // A mesh is centred on its own origin, so a column runs from minus half its height to plus half.
    // The ripple function is the one place a vertex moves: wave, a cut stump's sag, a falling top's
    // tip and drop. The bands and the cut's clip window read the undisplaced v_local. Both faces draw,
    // the inside darker, so a cut course pylon reads as a hollow tube.
    private const string ShaderCode = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

        uniform vec3 base_srgb = vec3(1.0);
        uniform vec3 band_srgb = vec3(1.0);
        uniform float band_count = 0.0;
        uniform float band_by_angle = 0.0;
        uniform float height_m = 1.0;
        uniform float ripple_m = 0.0;
        uniform float clip_lo_m = -1.0e6;
        uniform float clip_hi_m = 1.0e6;
        uniform float sag_m = 0.0;
        uniform float drop_m = 0.0;
        uniform float tilt_rad = 0.0;
        uniform vec3 tilt_pivot = vec3(0.0);
        uniform float fade = 0.0;
        uniform float checker_m = 0.0;
        uniform float wood_from_m = 1.0e6;
        uniform float plank_m = 1.0;
        uniform float gores = 0.0;
        uniform float frame_m = 1.0;
        uniform float lit_floor = 0.0;

        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_srgb.gdshaderinc"
        #include "res://shaders/csky_time.gdshaderinc"

        varying vec3 v_local;
        varying vec3 v_normal;
        varying vec3 v_lit;

        vec3 ripple(vec3 v, vec3 n) {
            float up = v.y + 0.5 * height_m;
            float rise = clamp(up / height_m, 0.0, 1.0);
            float wave = sin(up * 0.52 - csky_time * 2.5 + 2.0 * atan(v.z, v.x));
            float w = clamp(up / max(clip_hi_m, 0.01), 0.0, 1.0);
            float slump = sag_m * w * w;
            vec3 p = v - tilt_pivot;
            float c = cos(tilt_rad);
            float s = sin(tilt_rad);
            vec3 tip = vec3(c * p.x - s * p.y, s * p.x + c * p.y, p.z) - p;
            return vec3(n.x, 0.0, n.z) * (ripple_m * rise * wave + 0.3 * slump) + tip - vec3(0.0, slump + drop_m, 0.0);
        }

        void vertex() {
            v_local = VERTEX;
            v_normal = NORMAL;
            VERTEX += ripple(VERTEX, NORMAL);
            vec3 sun_dir;
            vec3 ambient;
            vec3 diffuse;
            vec3 fill;
            csky_sun_rgb_at(CAMERA_POSITION_WORLD, sun_dir, ambient, diffuse, fill);
            v_lit = ambient + diffuse * max(dot(normalize(MODEL_NORMAL_MATRIX * NORMAL), sun_dir), 0.0);
            if (lit_floor > 0.0) {
                v_lit = max(v_lit, vec3(lit_floor));
            }
        }

        void fragment() {
            float up = v_local.y + 0.5 * height_m;
            float dither = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
            if (up < clip_lo_m || up > clip_hi_m || dither < fade) {
                discard;
            }
            float s = band_by_angle > 0.5 ? atan(v_local.z, v_local.x) / TAU + 0.5 : v_local.y / height_m + 0.5;
            bool band = band_count > 0.0 && fract(s * band_count) >= 0.5;
            if (checker_m > 0.0) {
                // Squares on each face's own plane, in the mesh's metres.
                vec3 a = abs(v_normal);
                vec2 q = a.y > max(a.x, a.z) ? v_local.xz : (a.x > a.z ? v_local.zy : v_local.xy);
                band = mod(floor(q.x / checker_m) + floor(q.y / checker_m), 2.0) > 0.5;
            }
            vec3 colour = band ? band_srgb : base_srgb;
            if (v_local.y >= wood_from_m) {
                // Boards on each face's own plane, grain along them, each a shade off its neighbours, a dark joint between.
                vec3 a = abs(v_normal);
                vec2 q = a.y > max(a.x, a.z) ? v_local.xz : (a.x > a.z ? v_local.zy : v_local.xy);
                float board = floor(q.y / plank_m);
                float tone = fract(sin(board * 12.9898 + 4.1) * 43758.5453);
                float grain = sin(q.x * 9.0 / plank_m + 3.0 * sin(q.y * 2.3 / plank_m + board * 1.7));
                float joint = abs(fract(q.y / plank_m) - 0.5) * 2.0;
                colour = vec3(0.52, 0.34, 0.19) * (0.88 + 0.16 * tone) * (0.93 + 0.07 * grain) * (1.0 - 0.35 * smoothstep(0.88, 0.97, joint));
            }
            if (gores > 0.0) {
                // Doped fabric as the game's zeppelin skins draw it: gores round the hull's x axis, frames across it.
                // Each panel puffs between its seams and sits a shade off its neighbours.
                float g = (atan(v_normal.z, v_normal.y) / TAU + 0.5) * gores;
                float f = v_local.x / frame_m;
                float across = abs(fract(g) - 0.5) * 2.0;
                float along = abs(fract(f) - 0.5) * 2.0;
                float panel = fract(sin(dot(vec2(floor(g), floor(f)), vec2(12.9898, 78.233))) * 43758.5453);
                float shade = (1.0 - 0.12 * across * across) * (1.0 - 0.08 * along * along) * (0.95 + 0.07 * panel);
                shade *= 1.0 - 0.12 * smoothstep(0.92, 0.99, max(across, along));
                colour *= shade;
            }
            vec3 lit = clamp(colour * v_lit * (FRONT_FACING ? 1.0 : 0.5), 0.0, 1.0);
            vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
            ALBEDO = mix(csky_srgb_to_linear(lit), csky_fog_color_at(CAMERA_POSITION_WORLD),
                csky_fog_amount(fog_world, CAMERA_POSITION_WORLD));
        }
        """;

    // sRGB triples, handed over as vectors: a Color reaches a spatial uniform already linearised.
    private static readonly Vector3 Red = new(0.82f, 0.1f, 0.12f);
    private static readonly Vector3 White = new(0.95f, 0.95f, 0.92f);
    private static readonly Vector3 Silver = new(0.86f, 0.86f, 0.84f);
    private static readonly Vector3 Rope = new(0.2f, 0.19f, 0.17f);
    private static readonly Vector3 Yellow = new(0.95f, 0.78f, 0.1f);
    private static readonly Vector3 Black = new(0.08f, 0.08f, 0.08f);
    private static readonly Vector3 CrossRed = new(1f, 0.08f, 0.06f); // the wrong-side cross, TUNE
    private static readonly Vector3 Prop = new(0.35f, 0.35f, 0.34f);

    private static Dictionary<string, ArrayMesh>? _zepParts;

    private readonly List<(CourseGate Gate, Node3D Node, CutPylon[]? Pylons)> _gates = new();
    private readonly List<RunCues> _cues = new();
    private Course _course = null!;
    private int[] _entryGates = System.Array.Empty<int>();
    private (Mesh Mesh, Transform3D Local)[] _fills = System.Array.Empty<(Mesh, Transform3D)>();
    private Mesh[] _crosses = System.Array.Empty<Mesh>();
    private double _unclocked;
    private float _litFloor;

    private CourseVisuals()
    {
        Name = "course_visuals";
    }

    /// <summary>One node per pool gate, in pool order, each at its gate's current pose.</summary>
    public IReadOnlyList<Node3D> GateNodes => _gates.ConvertAll(g => g.Node);

    /// <summary>Every cue set <see cref="ShowCues"/> added, in the order added.</summary>
    public IReadOnlyList<RunCues> Cues => _cues;

    /// <summary>Seconds from a cut until the stump is whole, <see cref="CoursePylonCut.RegrowFor"/>
    /// the field's racer count. Visual only: nothing timed or scored reads it.</summary>
    public double RegrowSeconds { get; private set; } = CoursePylonCut.RegrowSeconds;

    /// <summary>Whether the cross shows, given whether it showed. <paramref name="beyond"/> is how far
    /// the aircraft is past the gate's plane along the entry's flown way. It is negative on the side
    /// the entry is flown from. <paramref name="range"/> is the aircraft's distance from the aperture's
    /// middle. Each test has a band, so neither strobes at its edge.</summary>
    public static bool WrongSide(bool shown, float beyond, float range) =>
        range <= (shown ? CrossHideRangeM : CrossShowRangeM) && beyond > (shown ? -WrongSideM : WrongSideM);

    /// <summary>The floor <see cref="Build"/> holds the gates' sun term at, under a generated world's dusk or night sky, else 0.
    /// Floodlit gates read from one gate away. An original chapter's night keeps its own gates.</summary>
    public static float LitFloor(Mech3.BiomeProfile.SkyTime? time) =>
        time switch
        {
            Mech3.BiomeProfile.SkyTime.Dusk => FloodlitDusk,
            Mech3.BiomeProfile.SkyTime.Night => FloodlitNight,
            _ => 0f,
        };

    /// <summary>The course's gates, posed at sim time 0, plus a cone at the start point along its
    /// heading when <paramref name="withStart"/>. With <paramref name="solid"/> the towers and
    /// zeppelins collide. ⚠ The course lab builds without: its ground picks would land on them. A
    /// <paramref name="litFloor"/> over 0 holds every gate and cue's sun term at least that bright (<see cref="LitFloor"/>).
    /// The caller adds it to the world.</summary>
    public static CourseVisuals Build(Course course, bool withStart = false, bool solid = true, float litFloor = 0f)
    {
        var visuals = new CourseVisuals { _course = course, _entryGates = new int[course.Sequence.Count], _litFloor = litFloor };
        for (int i = 0; i < course.Sequence.Count; i++)
        {
            while (course.Gates[visuals._entryGates[i]].Id != course.Sequence[i].GateId)
                visuals._entryGates[i]++; // Course.Parse refuses an entry naming no gate
        }

        var zep = new Dictionary<string, ShaderMaterial>
        {
            ["rim"] = Material(Red, White, 8f, byAngle: true, 1f, 0f),
            ["hull"] = Material(Silver, Silver, 0f, byAngle: false, 1f, 0f),
            ["struts"] = Material(Rope, Rope, 0f, byAngle: false, 1f, 0f),
            ["pods"] = Material(Rope, Rope, 0f, byAngle: false, 1f, 0f),
            ["props"] = Material(Prop, Prop, 0f, byAngle: false, 1f, 0f),
        };
        zep["props"].SetShaderParameter("fade", PropFade);
        zep["hull"].SetShaderParameter("gores", HullGores);
        zep["hull"].SetShaderParameter("frame_m", HullFrame);
        foreach (var gate in course.Gates)
        {
            var node = new Node3D { Name = $"gate_{gate.Id}" };
            CutPylon[]? pylons = null;
            if (gate.Kind == CourseGateKind.PylonGate)
            {
                pylons = AddPylons(node, gate);
            }
            else if (gate.IsRing)
            {
                AddRing(node, gate, zep, solid);
            }
            else
            {
                AddTowers(node, gate, solid);
            }

            visuals.AddChild(node);
            visuals._gates.Add((gate, node, pylons));
        }

        if (withStart)
        {
            var cone = Part("start", new CylinderMesh { TopRadius = 0f, BottomRadius = StartLengthM / 3f, Height = StartLengthM },
                Material(Yellow, Black, 3f, byAngle: false, StartLengthM, 0f));
            cone.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(course.Start.HeadingDeg)), course.Start.Position)
                * new Transform3D(new Basis(Vector3.Right, -Mathf.Pi / 2f), Vector3.Zero);
            visuals.AddChild(cone);
        }

        visuals.Floodlight(visuals);
        visuals.Pose(0.0);
        return visuals;
    }

    /// <summary>Both towers of <paramref name="gate"/>, closed and flat shaded, in the gate's frame.
    /// Each is a square base, a shaft tapering from a ledge on it and a wider cap (<see cref="CourseGateShape"/>).</summary>
    public static ArrayMesh TowerMesh(CourseGate gate)
    {
        float h = gate.Height;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int side = 0; side < 2; side++)
        {
            var at = CourseGateShape.TowerBase(gate, side);
            float baseHalf = 0.5f * CourseGateShape.TowerBaseSide * h, footHalf = 0.5f * CourseGateShape.TowerShaftFootSide * h;
            float topHalf = 0.5f * CourseGateShape.TowerShaftTopSide * h, capHalf = 0.5f * CourseGateShape.TowerCapSide * h;
            float baseTop = CourseGateShape.TowerBaseTop * h, shaftTop = CourseGateShape.TowerShaftTop * h;
            Cap(st, at, 0f, baseHalf, 0f, down: true);
            Walls(st, at, 0f, baseHalf, baseTop, baseHalf);
            Cap(st, at, baseTop, baseHalf, footHalf, down: false);
            Walls(st, at, baseTop, footHalf, shaftTop, topHalf);
            Cap(st, at, shaftTop, capHalf, topHalf, down: true);
            Walls(st, at, shaftTop, capHalf, h, capHalf);
            Cap(st, at, h, capHalf, 0f, down: false);
        }

        return st.Commit();
    }

    /// <summary>Every gate node to <see cref="CourseMotion.Pose"/>, and every course pylon to its
    /// <see cref="CoursePylonCut"/> look, at <paramref name="seconds"/> of sim time.</summary>
    public void Pose(double seconds)
    {
        foreach (var (gate, node, pylons) in _gates)
        {
            node.Transform = CourseMotion.Pose(gate, seconds);
            foreach (var pylon in pylons ?? System.Array.Empty<CutPylon>())
            {
                pylon.Show(seconds, RegrowSeconds);
            }
        }

        foreach (var cues in _cues)
        {
            var run = cues.Track(cues.Hidden?.Invoke() == true ? null : cues.Run());
            int next = run is null || run.AllComplete ? -1 : run.CompletedCount;
            PoseCross(cues, next, seconds);
            PoseHighlight(cues.Highlight, next >= 0 && next + 1 < _entryGates.Length ? next + 1 : -1, seconds);
        }
    }

    /// <summary>Cuts a course pylon on each of <paramref name="run"/>'s touches of one, at the run's sim
    /// time, and stands every course pylon whole on its reset. Both only record, and <see cref="Pose"/> draws,
    /// so a run outliving this node does no harm. Answers this node.</summary>
    public CourseVisuals Follow(StuntMission run)
    {
        run.ElementTouched += touch => Cut(touch.Gate, touch.Element, touch.PylonHeight, run.SimSeconds());
        run.RunReset += Restore;
        return this;
    }

    /// <summary>Follows every run flown on this machine among <paramref name="seats"/>, each local
    /// pane's and each local bot's, once the roster is built. With more than one of
    /// <paramref name="racers"/> the stump regrows sooner. A remote seat flies no run here; the race
    /// link hands its touches to <see cref="Cut"/>. Any local run's reset stands every course pylon
    /// whole here only; other machines see it regrow. ⚠ Do not restore only a run's own cuts.</summary>
    public CourseVisuals FollowSeats(IReadOnlyList<PlayerRig> seats, int racers)
    {
        var runs = new List<StuntMission>();
        foreach (var seat in seats)
        {
            if (seat.Controller?.Modes.Stunt is { } run && !runs.Contains(run))
            {
                runs.Add(run);
            }
        }

        RegrowSeconds = CoursePylonCut.RegrowFor(Math.Max(racers, runs.Count));
        foreach (var run in runs)
        {
            Follow(run);
        }

        return this;
    }

    /// <summary>One <see cref="ShowCues"/> set per pane of <paramref name="panes"/>, on that pane's
    /// own <see cref="PlayerRig.VisualLayer"/>, following the run of the pilot the pane flies. ⚠ Do not
    /// key a cue set on a seat: a bot or a remote seat can sit before the pane. A spectating pane's cues
    /// hide, since it flies no run and the racer it watches may be timed on another machine.</summary>
    public void ShowPaneCues(IReadOnlyList<PlayerRig> panes)
    {
        foreach (var pane in panes)
        {
            ShowCues(() => pane.Controller?.Modes.Stunt, pane.VisualLayer, () => pane.Controller is { Spectating: true });
        }
    }

    /// <summary>Adds one pane's cues, which <see cref="Pose"/> moves with the next entry of the run
    /// <paramref name="run"/> answers. It is read every pose, so a rebuilt pilot's run is picked up. The
    /// <paramref name="layer"/> parameter is that pane's own visual layer, so no other pane draws them; 0 keeps
    /// the default layer, as a single pane does. Both hide while <paramref name="hidden"/> holds or
    /// the run is null or done.</summary>
    public RunCues ShowCues(Func<StuntMission?> run, uint layer = 0, Func<bool>? hidden = null)
    {
        if (_crosses.Length == 0)
        {
            _fills = _course.Gates.Select(Fill).ToArray();
            _crosses = _course.Gates.Select(CrossMesh).ToArray();
        }

        string suffix = _cues.Count == 0 ? string.Empty : $"_{_cues.Count + 1}";
        var cues = new RunCues(run, hidden, Cue("wrong_side_cross" + suffix, null, CrossRed, 0f, layer),
            Cue("after_highlight" + suffix, null, Yellow, HighlightFade, layer));
        AddChild(cues.Cross);
        AddChild(cues.Highlight);
        Floodlight(cues.Cross);
        Floodlight(cues.Highlight);
        _cues.Add(cues);
        return cues;
    }

    /// <summary>Cuts pool gate <paramref name="gate"/>'s course pylon <paramref name="element"/> at
    /// <paramref name="heightM"/> above its base, at <paramref name="seconds"/> of sim time. Any other
    /// element, a rim, and a gate the course does not hold cut nothing. Visual only.</summary>
    public void Cut(int gate, CourseElement element, float heightM, double seconds)
    {
        if (element is CourseElement.LeftCoursePylon or CourseElement.RightCoursePylon
            && gate >= 0 && gate < _gates.Count && _gates[gate].Pylons is { } pylons)
        {
            pylons[element == CourseElement.LeftCoursePylon ? 0 : 1].Cut(heightM, seconds, RegrowSeconds);
        }
    }

    /// <summary>Every course pylon whole from the next <see cref="Pose"/> on, mid-regrow or not.</summary>
    public void Restore()
    {
        foreach (var (_, _, pylons) in _gates)
        {
            foreach (var pylon in pylons ?? System.Array.Empty<CutPylon>())
            {
                pylon.Restore();
            }
        }
    }

    public override void _Process(double delta) =>
        Pose(GameClock.Current?.Time ?? (_unclocked += delta));

    // A thin slab across the aperture, its clear opening only: a pylon gate's rectangle, a ring's disc.
    private static (Mesh Mesh, Transform3D Local) Fill(CourseGate gate) =>
        !gate.IsRing
            ? (new BoxMesh { Size = new Vector3(gate.Width, gate.Height, HighlightSlabM) }, new Transform3D(Basis.Identity, CourseGateShape.OpeningCentre(gate)))
            : (new CylinderMesh { TopRadius = 0.5f * gate.Diameter, BottomRadius = 0.5f * gate.Diameter, Height = HighlightSlabM, RadialSegments = 48, Rings = 1 },
                new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), Vector3.Zero));

    // A cue on the course shader, so no new shader compiles mid-flight.
    private static MeshInstance3D Cue(string name, Mesh? mesh, Vector3 srgb, float fade, uint layer)
    {
        var material = Material(srgb, srgb, 0f, byAngle: false, 1f, 0f);
        material.SetShaderParameter("fade", fade);
        var cue = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        if (layer != 0)
        {
            cue.Layers = layer;
        }

        return cue;
    }

    // Two bars corner to corner across the clear opening, about its middle. A pylon gate's span its
    // rectangle between the course pylons' centrelines, a ring's cross its disc at 45 degrees. Closed
    // boxes, so either side draws front faces.
    private static Mesh CrossMesh(CourseGate gate)
    {
        bool rectangle = !gate.IsRing;
        float bar = CrossBarShare * (rectangle ? Mathf.Min(gate.Width, gate.Height) : gate.Diameter);
        float tilt = rectangle ? Mathf.Atan2(gate.Height, gate.Width) : Mathf.Pi / 4f;
        var (sin, cos) = Mathf.SinCos(tilt);
        // The longest tilted bar whose corners stay inside the rectangle, or the ring's diameter less its width.
        float length = rectangle
            ? Mathf.Min((gate.Width - (bar * sin)) / cos, (gate.Height - (bar * cos)) / sin)
            : gate.Diameter - bar;
        var box = new BoxMesh { Size = new Vector3(length, bar, CrossDepthM) };
        var st = new SurfaceTool();
        foreach (float turn in new[] { tilt, -tilt })
        {
            st.AppendFrom(box, 0, new Transform3D(new Basis(Vector3.Back, turn), Vector3.Zero));
        }

        return st.Commit();
    }

    private static ShaderMaterial Material(Vector3 baseSrgb, Vector3 bandSrgb, float bands, bool byAngle, float height, float ripple)
    {
        var material = new ShaderMaterial { Shader = ShaderTwins.Pooled(ShaderCode, "course-visuals") };
        material.SetShaderParameter("base_srgb", baseSrgb);
        material.SetShaderParameter("band_srgb", bandSrgb);
        material.SetShaderParameter("band_count", bands);
        material.SetShaderParameter("band_by_angle", byAngle ? 1f : 0f);
        material.SetShaderParameter("height_m", height);
        material.SetShaderParameter("ripple_m", ripple);
        return material;
    }

    private static MeshInstance3D Part(string name, PrimitiveMesh mesh, ShaderMaterial material)
    {
        mesh.Material = material;
        return new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = CourseGateShape.RippleM,
        };
    }

    // Every dimension is CourseGateShape's, which a touch test reads too. Each course pylon has its own
    // stump material and a hidden child on the same mesh for the falling top. So one cut moves one
    // course pylon. The top's margin covers it tipped flat.
    private static CutPylon[] AddPylons(Node3D node, CourseGate gate)
    {
        var mesh = new CylinderMesh
        {
            BottomRadius = CourseGateShape.PylonBaseRadius(gate),
            TopRadius = CourseGateShape.PylonTopRadius(gate),
            Height = gate.Height,
            RadialSegments = 24,
            Rings = 24,
        };
        var pylons = new CutPylon[2];
        for (int side = 0; side < 2; side++)
        {
            var stump = Material(Red, White, 3f, byAngle: false, gate.Height, CourseGateShape.RippleM);
            var falling = Material(Red, White, 3f, byAngle: false, gate.Height, CourseGateShape.RippleM);
            var pylon = Part(side == 0 ? "pylon_left" : "pylon_right", mesh, stump);
            pylon.MaterialOverride = stump;
            pylon.ExtraCullMargin = CourseGateShape.RippleM + (CoursePylonCut.SagShare * gate.Height);
            pylon.Position = CourseGateShape.PylonBase(gate, side) + (Vector3.Up * (0.5f * gate.Height));
            var top = Part("top", mesh, falling);
            top.MaterialOverride = falling;
            top.ExtraCullMargin = gate.Height;
            top.Visible = false;
            pylon.AddChild(top);
            node.AddChild(pylon);
            pylons[side] = new CutPylon(gate, side, stump, falling, top);
        }

        return pylons;
    }

    // The zep ring model's parts at the gate's diameter, the rim turned up from its flat XZ frame into
    // the gate's plane. Every part but the rim is the zeppelin's collider.
    private static void AddRing(Node3D node, CourseGate gate, Dictionary<string, ShaderMaterial> materials, bool solid)
    {
        var faces = new List<Vector3>();
        foreach (var (name, mesh) in ZepParts())
        {
            var turn = name == "rim" ? new Basis(Vector3.Right, Mathf.Pi / 2f) : Basis.Identity;
            node.AddChild(new MeshInstance3D
            {
                Name = name,
                Mesh = mesh,
                MaterialOverride = materials[name],
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Transform = new Transform3D(turn.Scaled(Vector3.One * gate.Diameter), Vector3.Zero),
            });
            if (name != "rim")
            {
                faces.AddRange(mesh.GetFaces().Select(v => v * gate.Diameter));
            }
        }

        if (solid && faces.Count > 0)
        {
            node.AddChild(Collider(faces.ToArray()));
        }
    }

    // Both towers as one closed mesh in the gate's frame and metres, chequered below a wooden cap, and its collider.
    private static void AddTowers(Node3D node, CourseGate gate, bool solid)
    {
        var mesh = TowerMesh(gate);
        var material = Material(Red, White, 0f, byAngle: false, 1f, 0f);
        material.SetShaderParameter("checker_m", CheckerShare * gate.Height);
        material.SetShaderParameter("wood_from_m", CourseGateShape.TowerShaftTop * gate.Height);
        material.SetShaderParameter("plank_m", (1f - CourseGateShape.TowerShaftTop) * gate.Height / 3f);
        node.AddChild(new MeshInstance3D
        {
            Name = "towers",
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        if (solid)
        {
            node.AddChild(Collider(mesh.GetFaces()));
        }
    }

    // The four sides of a square frustum about at's vertical axis, from half side a at y0 to b at y1.
    private static void Walls(SurfaceTool st, Vector3 at, float y0, float a, float y1, float b)
    {
        for (int k = 0; k < 4; k++)
        {
            var (u, v) = Corners(k);
            Quad(st, at + new Vector3(u.X * a, y0, u.Y * a), at + new Vector3(v.X * a, y0, v.Y * a),
                at + new Vector3(v.X * b, y1, v.Y * b), at + new Vector3(u.X * b, y1, u.Y * b));
        }
    }

    // A flat square ring at height y between half sides outer and inner (0 fills it), facing up or down.
    private static void Cap(SurfaceTool st, Vector3 at, float y, float outer, float inner, bool down)
    {
        for (int k = 0; k < 4; k++)
        {
            var (u, v) = Corners(k);
            var o0 = at + new Vector3(u.X * outer, y, u.Y * outer);
            var o1 = at + new Vector3(v.X * outer, y, v.Y * outer);
            var i0 = at + new Vector3(u.X * inner, y, u.Y * inner);
            var i1 = at + new Vector3(v.X * inner, y, v.Y * inner);
            if (down)
            {
                Quad(st, o1, o0, i0, i1);
            }
            else
            {
                Quad(st, o0, o1, i1, i0);
            }
        }
    }

    // Corner k of the unit square and the next one, counter-clockwise seen from above.
    private static (Vector2, Vector2) Corners(int k)
    {
        Vector2[] c = { new(-1f, -1f), new(-1f, 1f), new(1f, 1f), new(1f, -1f) };
        return (c[k], c[(k + 1) % 4]);
    }

    // A planar quad wound a, b, c, d counter-clockwise seen from its front, flat shaded. A degenerate
    // half, a corner of a filled cap, is dropped. Godot's front face is clockwise, so each is laid reversed.
    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        foreach (var (p, q, r) in new[] { (a, b, c), (a, c, d) })
        {
            var n = (q - p).Cross(r - p);
            if (n.LengthSquared() < 1e-8f)
            {
                continue;
            }

            st.SetNormal(n.Normalized());
            st.AddVertex(p);
            st.SetNormal(n.Normalized());
            st.AddVertex(r);
            st.SetNormal(n.Normalized());
            st.AddVertex(q);
        }
    }

    private static StaticBody3D Collider(Vector3[] faces)
    {
        var body = new StaticBody3D { Name = "collider" };
        body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true } });
        return body;
    }

    // The zep ring model's nodes by name, read once; empty, with a warning, where the file is missing.
    private static Dictionary<string, ArrayMesh> ZepParts()
    {
        if (_zepParts != null)
        {
            return _zepParts;
        }

        _zepParts = new Dictionary<string, ArrayMesh>();
        var state = new GltfState();
        if (!FileAccess.FileExists(ZepRingFile)
            || new GltfDocument().AppendFromBuffer(FileAccess.GetFileAsBytes(ZepRingFile), string.Empty, state) != Error.Ok)
        {
            Log.Warn("flight", $"course: {ZepRingFile} is missing or not a glTF binary, rings draw nothing");
            return _zepParts;
        }

        var meshes = state.GetMeshes();
        foreach (var gltfNode in state.GetNodes())
        {
            if (gltfNode.Mesh >= 0 && meshes[gltfNode.Mesh].Mesh is { } importer)
            {
                var mesh = new ArrayMesh();
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, importer.GetSurfaceArrays(0));
                _zepParts[HdModelMeshes.NameOf(gltfNode)] = mesh;
            }
        }

        return _zepParts;
    }

    // Sets the floor on every course material under node. By day nothing is set, so no material changes.
    private void Floodlight(Node node)
    {
        if (_litFloor <= 0f)
        {
            return;
        }

        if (node is MeshInstance3D part && (part.MaterialOverride ?? (part.Mesh as PrimitiveMesh)?.Material) is ShaderMaterial material)
        {
            material.SetShaderParameter("lit_floor", _litFloor);
        }

        foreach (var child in node.GetChildren())
        {
            Floodlight(child);
        }
    }

    // A new entry starts hidden. Forward entries are flown along the gate's -Z.
    private void PoseCross(RunCues cues, int entry, double seconds)
    {
        var cross = cues.Cross;
        cues.Aim(entry);
        if (entry < 0 || cues.Followed?.PlanePosition is not { } plane)
        {
            cross.Visible = cues.CrossShown = false;
            return;
        }

        int g = _entryGates[entry];
        var gate = _course.Gates[g];
        var pose = CourseMotion.Pose(gate, seconds);
        var from = (pose.AffineInverse() * plane) - CourseGateShape.OpeningCentre(gate);
        bool reverse = _course.Sequence[entry].Direction == GateDirection.Reverse;
        cues.CrossShown = WrongSide(cues.CrossShown, reverse ? from.Z : -from.Z, from.Length());
        cross.Visible = cues.CrossShown;
        cross.Mesh = _crosses[g];
        cross.Transform = pose * new Transform3D(Basis.Identity, CourseGateShape.OpeningCentre(gate));
    }

    private void PoseHighlight(MeshInstance3D highlight, int entry, double seconds)
    {
        highlight.Visible = entry >= 0;
        if (entry < 0)
        {
            return;
        }

        int g = _entryGates[entry];
        highlight.Mesh = _fills[g].Mesh;
        highlight.Transform = CourseMotion.Pose(_course.Gates[g], seconds) * _fills[g].Local;
    }

    /// <summary>One pane's two run cues and the cross's held state, its own so one pane's band never
    /// shows or hides another's cross.</summary>
    public sealed class RunCues
    {
        internal RunCues(Func<StuntMission?> run, Func<bool>? hidden, MeshInstance3D cross, MeshInstance3D highlight)
        {
            Run = run;
            Hidden = hidden;
            Cross = cross;
            Highlight = highlight;
        }

        /// <summary>The red cross across the run's next sequence entry's clear opening, shown only
        /// while the aircraft is on that entry's wrong side (<see cref="WrongSide"/>). Its node's
        /// origin is the aperture's middle.</summary>
        public MeshInstance3D Cross { get; }

        /// <summary>The dim fill across the aperture of the gate after the next entry's. Hidden with
        /// no entry after the next.</summary>
        public MeshInstance3D Highlight { get; }

        internal Func<StuntMission?> Run { get; }

        internal Func<bool>? Hidden { get; }

        internal StuntMission? Followed { get; private set; }

        internal int CrossEntry { get; private set; } = -1;

        internal bool CrossShown { get; set; }

        // A run other than the one followed starts the cross unheld, as a rebuilt pilot's does.
        internal StuntMission? Track(StuntMission? run)
        {
            if (!ReferenceEquals(run, Followed))
            {
                (Followed, CrossEntry, CrossShown) = (run, -1, false);
            }

            return run;
        }

        // A new entry starts the cross unheld.
        internal void Aim(int entry)
        {
            if (entry != CrossEntry)
            {
                (CrossEntry, CrossShown) = (entry, false);
            }
        }
    }

    // One course pylon's cut: what was cut and when, written to its two materials only on a change.
    // The top tips outward from the gate, away from the aperture the plane flies through.
    private sealed class CutPylon(CourseGate gate, int side, ShaderMaterial stump, ShaderMaterial falling, MeshInstance3D top)
    {
        private double _at = double.NaN;
        private float _cut;
        private float _top;
        private PylonCutLook? _drawn;

        public void Cut(float heightM, double seconds, double regrow)
        {
            (_cut, _top) = CoursePylonCut.Recut(gate.Height, heightM, Look(seconds, regrow));
            _at = seconds;
        }

        public void Restore() => _at = double.NaN;

        public void Show(double seconds, double regrow)
        {
            var look = Look(seconds, regrow);
            if (look == _drawn)
            {
                return;
            }

            _drawn = look;
            float outward = side == 0 ? -1f : 1f;
            float cutRadius = Mathf.Lerp(CourseGateShape.PylonBaseRadius(gate), CourseGateShape.PylonTopRadius(gate), look.CutM / gate.Height);
            stump.SetShaderParameter("clip_hi_m", look.StumpTopM);
            stump.SetShaderParameter("sag_m", look.SagM);
            falling.SetShaderParameter("clip_lo_m", look.CutM);
            falling.SetShaderParameter("clip_hi_m", look.TopM);
            falling.SetShaderParameter("drop_m", look.DropM);
            falling.SetShaderParameter("tilt_rad", -outward * look.TiltRad);
            falling.SetShaderParameter("tilt_pivot", new Vector3(outward * cutRadius, look.CutM - (0.5f * gate.Height), 0f));
            top.Visible = look.TopShown;
        }

        private PylonCutLook Look(double seconds, double regrow) =>
            double.IsNaN(_at) ? CoursePylonCut.Whole : CoursePylonCut.At(gate.Height, _cut, _top, seconds - _at, regrow);
    }
}
