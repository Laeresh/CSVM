using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Hangar;

/// <summary>
/// The hangar's live plane picture under Enhanced: a transparent <see cref="SubViewport"/> with a
/// world of its own, holding the plane <see cref="PlaneBuilder"/> builds for a
/// <see cref="HangarPreviewPose"/>. The HE rockets hang on its opened pylons, built as flight builds
/// them, and the pose's paint goes on through <see cref="PlaneBuilder.Repaint"/>. Two white lights
/// ride the camera, so the plane reads as a lit toy turning in front of the board's own blueprint
/// grid. It wears the flight materials as built. Its <see cref="HangarPreviewCamera"/> turns it,
/// swings to an edit and follows a drag.
/// </summary>
public sealed partial class HangarPreviewStage : SubViewport
{
    /// <summary>TUNE: how long the cursor must rest on an airframe row before the stage builds it.</summary>
    public const float SettleSeconds = 0.25f;

    // The chapter the skins and the rocket prototype are read from. Every chapter's archive
    // carries both (docs/formats/weapon-effects/ordnance.md), and C1 is the one a player meets first.
    private const string Chapter = "C1";
    private const string Mission = "M01";

    // TUNE: the camera's vertical field of view, degrees, and how far inside the bounding sphere's
    // own fit it stands. The sphere is loose round a plane, so a little under 1 fills the rect.
    private const float FieldOfView = 30f;
    private const float Snug = 0.8f;

    // TUNE: the toy-model lights, white so the swatches keep their hue.
    private const float KeyEnergy = 1.1f;
    private const float FillEnergy = 0.7f;
    private const float AmbientEnergy = 0.35f;
    private const float ShadowBlur = 2.5f;

    // The stick's full deflection as orbit speed, radians a second, and a drag's radians per
    // authored pixel. TUNE.
    private const float StickRate = 2.5f;
    private const float DragRate = 0.012f;
    private const float StickDeadzone = 0.2f;

    // TUNE: a warmed airframe's scale. Drawn this small inside the shown plane it covers no pixel.
    // It is still in view and in the shadow map, so Godot compiles its pipelines.
    private const float WarmScale = 1e-5f;

    // The stock airframes built and drawn here in this process. Their shaders stay with ShaderTwins
    // and Godot keeps each shader's pipelines, so a later pick of one compiles none.
    private static readonly HashSet<string> Warmed = new(StringComparer.Ordinal);

    private readonly GameZ _planes;
    private readonly TextureArchive _textures;
    private readonly PatternLibrary _patterns;
    private readonly SceneBuilder? _rocketScene;
    private readonly GameZNode? _rocket;
    private readonly Node3D _stand = new() { Name = "stand" };
    private readonly Camera3D _camera = new() { Name = "camera", Fov = FieldOfView };
    private readonly DirectionalLight3D _key;
    private readonly List<Node3D> _rockets = new();
    private readonly Queue<string> _toWarm = new();
    private PlaneBuilder? _builder;
    private Node3D? _model;
    private Node3D? _warm;
    private HangarPreviewPose? _warmPose;
    private HangarPreviewPose? _pending;
    private (HangarPreviewPose? Pose, PaintJobs? Jobs, Task Skins) _rebuilding = (null, null, Task.CompletedTask);

    // The list the shown paint came from. The paint editor opens another one after each save.
    private PaintJobs? _jobs;
    private float _pendingSeconds;
    private bool _built;
    private double _warmMs;
    private int _warmMade;
    private float _radius = 5f;

    // Every vertex that shows, from the plane's middle, for a still camera to fit.
    private Vector3[] _points = Array.Empty<Vector3>();
    private float _portSide = -1f;

    private HangarPreviewStage(GameZ planes, TextureArchive textures, PatternLibrary patterns, SceneBuilder? rocketScene, GameZNode? rocket)
    {
        Name = "hangar_preview";
        _planes = planes;
        _textures = textures;
        _patterns = patterns;
        _rocket = rocket;
        _rocketScene = rocketScene;

        // Under Original the stage shows a paint job on the chosen plane alone, so it warms no others.
        foreach (string stock in StockAirframes.Nodes)
        {
            if (GraphicsMode.Enhanced && !Warmed.Contains(stock))
            {
                _toWarm.Enqueue(stock);
            }
        }

        OwnWorld3D = true;
        TransparentBg = true;
        Msaa3D = Msaa.Msaa4X;
        RenderTargetUpdateMode = UpdateMode.WhenVisible;
        AddChild(_stand);
        AddChild(_camera);
        _key = Light(this, _camera);
    }

    /// <summary>The orbit the camera stands on.</summary>
    public HangarPreviewCamera Orbit { get; } = new();

    /// <summary>The pose last shown, null before the first.</summary>
    public HangarPreviewPose? Shown { get; private set; }

    /// <summary>The built plane, null before the first pose or after a build failed.</summary>
    public Node3D? Model => _model;

    /// <summary>The rocket bodies hanging now, one per opened pylon.</summary>
    public IReadOnlyList<Node3D> Rockets => _rockets;

    /// <summary>True while stock airframes are still being warmed, one per step.</summary>
    public bool Warming => _warm != null || _warmPose != null || _toWarm.Count > 0;

    /// <summary>The livery in place of the pose's own, for a paint job still being painted. Null for the pose's.</summary>
    public Func<PaintScheme>? Livery { get; init; }

    /// <summary>What the camera sees in the shown plane's frame, for painting on it, or null without a plane.</summary>
    public PaintView? View => _model == null ? null
        : PaintView.Of(_model.Transform.AffineInverse() * _camera.Transform, Projection.CreatePerspective(_camera.Fov, Aspect, _camera.Near, _camera.Far, false), Size);

    /// <summary>How many times the paint went on without a rebuild.</summary>
    public int Repaints { get; private set; }

    /// <summary>How many stock airframes a stage has warmed in this process.</summary>
    internal static int WarmedCount => Warmed.Count;

    /// <summary>Gets what the shown plane was built by, null before the first pose or after a build failed.</summary>
    internal PlaneBuilder? Builder => _builder;

    /// <summary>Gets or sets a value indicating whether a still camera fits the meshes' boxes and not their vertices. Straight from a side
    /// that is as good, and the vertices take up to half a second to read back from the graphics card.</summary>
    internal bool FitsBoxes { get; set; }

    /// <summary>Gets the chapter's textures, which hold the stock decals. They go with the stage.</summary>
    internal TextureArchive Textures => _textures;

    private float Aspect => Size.Y > 0 ? Size.X / (float)Size.Y : 1f;

    // Half the view's width and height as tangents.
    private Vector2 Half => new Vector2(Aspect, 1f) * (MathF.Tan(Mathf.DegToRad(FieldOfView / 2f)) * Orbit.Lens);

    /// <summary>The stage over <paramref name="data"/>'s planes and its first chapter's skins and
    /// rocket, or null without planes. The first open decodes that chapter's archives, which is what
    /// the logged time measures.</summary>
    public static HangarPreviewStage? Open(GameData data, string? dataRoot, Func<PaintScheme>? livery = null)
    {
        if (data.Planes is not { } planes)
        {
            Log.Warn("ui", $"hangar preview: the game data holds no planes, so the live picture stays empty");
            return null;
        }

        long start = Stopwatch.GetTimestamp();
        var (textures, rocketScene, rocket, rocketModel) = Parts(data);
        var stage = new HangarPreviewStage(planes, textures, PatternLibrary.Load(RofFiles.For(dataRoot)), rocketScene, rocket) { Livery = livery };
        Log.Info("ui",
            $"hangar preview: opened over {Chapter} in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms (rocket '{rocketModel}' {(rocket != null ? "found" : "absent")})");
        return stage;
    }

    /// <summary>Shows <paramref name="pose"/>. A new airframe rebuilds the plane, once the pose has
    /// stood <see cref="SettleSeconds"/> while <paramref name="browsing"/> a list. A new hardpoint
    /// count rehangs the rockets. A new paint repaints in place, and so does a paint job read again from its file.
    /// An edit swings the camera to what it changed (<see cref="HangarPreviewPose.FocusFor"/>).
    /// Call it once the stage is in the tree.</summary>
    public void Show(HangarPreviewPose pose, bool browsing = false)
    {
        var before = Shown;
        bool reread = pose.Job != null && _jobs != PaintJobs.Current;
        if (pose == before && !reread)
        {
            _pending = null;
            return;
        }

        // A cursor run down the airframe list moves the pose every row, and a build costs up to a
        // few hundred ms with HD skins. Only the row it rests on is built.
        if (browsing && before != null && before.Node != pose.Node && _builder != null)
        {
            if (pose != _pending)
            {
                _pending = pose;
                _pendingSeconds = 0f;
            }

            return;
        }

        // The picture stands until the job's skins are rebuilt, and the caller asks again each frame. ⚠ The task is
        // held: asking for a new one would start over a plane whose skins exceed what the list keeps.
        _pending = null;
        if (_rebuilding.Pose != pose || _rebuilding.Jobs != PaintJobs.Current)
        {
            var model = PaintJobs.Current.Covering(pose.Job, pose.Node) == null ? null : PaintModels.For(_planes, _textures, pose.Node);
            _rebuilding = (pose, PaintJobs.Current, PaintJobs.Current.Prepare(pose.Job, pose.Node, model));
        }

        if (!_rebuilding.Skins.IsCompleted)
        {
            return;
        }

        Shown = pose;
        if (before == null || before.Node != pose.Node || _builder == null)
        {
            Build(pose);
            return;
        }

        if (reread || !before.SamePaint(pose))
        {
            Repaint();
        }

        if (before.LeftHardpoints != pose.LeftHardpoints || before.RightHardpoints != pose.RightHardpoints)
        {
            Hang(pose);
        }

        Orbit.Focus(HangarPreviewPose.FocusFor(before, pose), _portSide);
    }

    /// <summary>Paints the shown plane again, after <see cref="Livery"/>'s answer changed. Nothing without a plane.</summary>
    public void Repaint()
    {
        if (_builder != null && Shown is { } pose)
        {
            _builder.Repaint(PaintOf(pose));
            Repaints++;
        }
    }

    /// <summary>Takes an area of a skin, or of a surface's copy, from <see cref="Livery"/>'s paint again. The livery must
    /// have <see cref="PaintScheme.DividesSurfaces"/>.</summary>
    public void Follow(string skin, string? surface, PaintArea area) => _builder?.Follow(skin, surface, area);

    /// <summary>Draws the shown plane as <paramref name="plane"/>, one of <see cref="Painted"/>'s, has its parts hidden, or whole for
    /// null. Its place and the camera's fit stay those of the whole plane.</summary>
    public void Hide(PaintedPlane? plane) => _builder?.Hide(plane?.HiddenTriangles());

    /// <summary>Brings a still camera nearer by <paramref name="factor"/> under 1, or takes it back. What lies under
    /// <paramref name="point"/> stays there: <paramref name="on"/> in the plane's frame, or where the view passes the pivot.</summary>
    public void Zoom(Vector2 point, Vector3? on, float factor)
    {
        if (View is not { } view || _model is not { } model)
        {
            return;
        }

        var ray = model.Basis * view.Ray(point);
        var at = on is { } hit ? model.Transform * hit : _camera.Position + (ray * ((Orbit.Pivot - _camera.Position).Dot(Orbit.Back) / ray.Dot(Orbit.Back)));
        Orbit.ZoomAt(at, factor, Orbit.Fit(_points, Half.X, Half.Y), _radius);
        Frame();
    }

    /// <summary>The textures the plane at <paramref name="node"/> wears outside, by the names and sizes a paint job gives
    /// them. Empty for a node the game data lacks.</summary>
    public IReadOnlyList<PaintSkinSize> Skins(string node)
    {
        if (PaintModels.For(_planes, _textures, node) is { } model)
        {
            return model.Skins();
        }

        var skins = new List<PaintSkinSize>();
        var surfaces = _planes.FindByName(node) is { } root ? PlaneSurfaces.For(_planes, root) : null;
        foreach (string texture in surfaces?.Textures ?? Array.Empty<string>())
        {
            if (_textures.Lookup(texture) is { } image)
            {
                skins.Add(new PaintSkinSize(PlanePainter.SkinNameFor(texture), image.Width, image.Height, surfaces!.Of(texture)?.Names));
            }
        }

        return skins;
    }

    /// <summary>The shown plane made ready for painting on it, worked out on another thread from the triangles read here.
    /// <paramref name="sizes"/> is <see cref="PaintedPlane"/>'s. Null without a plane.</summary>
    public Task<PaintedPlane>? Painted(IReadOnlyDictionary<string, (int Width, int Height)> sizes)
    {
        if (_builder == null || Shown is not { } pose || _planes.FindByName(pose.Node) is not { } root)
        {
            return null;
        }

        var drawn = _builder.DrawnTriangles();
        var surfaces = PaintModels.SurfacesOf(_planes, _textures, root);
        return Task.Run(() =>
        {
            var plane = new PaintedPlane(drawn, surfaces.Of, sizes, surfaces.Stock);
            _ = Task.Run(plane.Ready);
            return plane;
        });
    }

    /// <summary>One step: <paramref name="dragX"/> and <paramref name="dragY"/> are this frame's drag
    /// in authored pixels, and every pad's right stick orbits too. The camera then takes its pose.</summary>
    public void Step(float dt, float dragX, float dragY)
    {
        // Last step's warmed airframe has drawn once by now.
        if (_warm != null)
        {
            _stand.RemoveChild(_warm);
            _warm.QueueFree();
            _warm = null;
        }

        if (_pending is { } pending && (_pendingSeconds += dt) >= SettleSeconds)
        {
            _pending = null;
            Shown = pending;
            Build(pending);
        }

        // A step whose frame already built the shown plane warms nothing, so the two never add up.
        if (_built)
        {
            _built = false;
        }
        else
        {
            WarmNext();
        }

        // A board covering the hub draws no live picture, which would hold a WhenVisible stage's
        // frames and with them the warm-up's draws.
        RenderTargetUpdateMode = Warming ? UpdateMode.Always : UpdateMode.WhenVisible;

        float stickX = 0f, stickY = 0f;
        foreach (int pad in Bindings.Pads.For(null))
        {
            stickX += Deadzoned(Input.GetJoyAxis(pad, JoyAxis.RightX));
            stickY += Deadzoned(Input.GetJoyAxis(pad, JoyAxis.RightY));
        }

        Orbit.Orbit((dragX * DragRate) + (stickX * StickRate * dt), (dragY * DragRate) + (stickY * StickRate * dt));
        Orbit.Advance(dt);
        Frame();
    }

    /// <summary>Warms <paramref name="pose"/>'s airframe in its paint, with an HE rocket, before the
    /// unpainted rest. It is the first picture's own build, made under the cover.</summary>
    public void WarmPainted(HangarPreviewPose pose) => _warmPose = pose;

    public override void _ExitTree() => _textures.Dispose();

    /// <summary>Forgets the warmed airframes, for a check that opens a stage as a first visit does.</summary>
    internal static void ForgetWarmed() => Warmed.Clear();

    /// <summary>Lights a picture of <paramref name="view"/>'s own world, and answers the light that throws the shadows. The lights
    /// ride <paramref name="camera"/>, so a model is lit the same from wherever it is seen. The key comes from above its left, the
    /// fill from below its right.</summary>
    internal static DirectionalLight3D Light(SubViewport view, Camera3D camera)
    {
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.White,
                AmbientLightEnergy = AmbientEnergy,
            },
        });
        var key = new DirectionalLight3D
        {
            Name = "key",
            LightEnergy = KeyEnergy,
            ShadowEnabled = true,
            ShadowBlur = ShadowBlur,
            // ⚠ One map, no fade. The default four splits put a split edge and the fade band across
            // the plane. Its shadows then popped as parts crossed them on the turntable.
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowFadeStart = 1f,
            RotationDegrees = new Vector3(-40f, -25f, 0f),
        };
        camera.AddChild(key);
        camera.AddChild(new DirectionalLight3D
        {
            Name = "fill",
            LightEnergy = FillEnergy,
            RotationDegrees = new Vector3(10f, 35f, 0f),
        });
        return key;
    }

    /// <summary>What a plane is built with here: the chapter's skins, and the HE rocket's pylon scene and model, null where
    /// the chapter lacks it. The refit's blueprint (<see cref="HangarBlueprint"/>) builds over the same.</summary>
    internal static (TextureArchive Textures, SceneBuilder? RocketScene, GameZNode? Rocket, string? RocketModel) Parts(GameData data)
    {
        var chapter = data.LoadChapter(Chapter, Mission);
        var textures = new TextureArchive(chapter.Textures);
        string? rocketModel = WeaponDefs.Load(data.Zrdr).Get(Loadout.StockOrdnance)?.Flyout?.Model;
        if (chapter.Gamez == null || rocketModel == null || chapter.Gamez.FindByName(rocketModel) is not { } rocket)
        {
            return (textures, null, null, rocketModel);
        }

        return (textures, ProjectilePool.PylonScene(chapter.Gamez, textures, Chapter), rocket, rocketModel);
    }

    /// <summary>One HE body on each pylon of <paramref name="model"/> the two wings' counts open, hung at identity under
    /// its marker as PylonOrdnance hangs it. None without a rocket. Flight also poses it at its def's RESET_STATE. HE's
    /// reset hides only its root, which the mount shows again (docs/org/ordnanceTypes.md), so the menu needs no anim program.</summary>
    internal static List<Node3D> HangRockets(Node3D model, SceneBuilder? scene, GameZNode? rocket, int left, int right)
    {
        var hung = new List<Node3D>();
        if (scene == null || rocket == null)
        {
            return hung;
        }

        var markers = Loadout.CollectMarkers(model);
        foreach (int pylon in CustomPlaneBuild.OpenPylons(left, right))
        {
            if (!markers.TryGetValue($"pylon{pylon}", out var marker) || ProjectilePool.InstanceBody(scene, rocket) is not { } body)
            {
                continue;
            }

            body.Name = $"ordnance{pylon}";
            marker.AddChild(body);
            body.Transform = Transform3D.Identity;
            body.Visible = true;
            hung.Add(body);
        }

        return hung;
    }

    private static float Deadzoned(float axis) => MathF.Abs(axis) < StickDeadzone ? 0f : axis;

    private static IEnumerable<MeshInstance3D> Meshes(Node root)
    {
        if (root is MeshInstance3D mesh)
        {
            yield return mesh;
        }

        foreach (var child in root.GetChildren())
        {
            foreach (var inner in Meshes(child))
            {
                yield return inner;
            }
        }
    }

    private void Build(HangarPreviewPose pose)
    {
        _rockets.Clear();
        if (_model != null)
        {
            _stand.RemoveChild(_model);
            _model.QueueFree();
            _model = null;
        }

        long start = Stopwatch.GetTimestamp();
        int made = ShaderTwins.Made;
        string node = pose.Node;
        try
        {
            // No spinningProps: the static flight pose, still disc and neutral surfaces.
            _builder = new PlaneBuilder(_planes, _textures, scheme: PaintOf(pose), patterns: _patterns);
            _model = _builder.Build(node);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.IO.InvalidDataException)
        {
            Log.Warn("ui", $"hangar preview: {node} does not build, the picture stays empty: {e.Message}");
            _builder = null;
            return;
        }

        _stand.AddChild(_model);
        Center(_model);
        Hang(pose);
        Frame();
        Log.Info("ui",
            $"hangar preview: built {node} in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms, {ShaderTwins.Made - made} shader(s) made, radius {_radius:0.0} m");
        _built = true;
        Warmed.Add(node);
    }

    private PaintScheme? PaintOf(HangarPreviewPose pose)
    {
        _jobs = PaintJobs.Current;
        return Livery?.Invoke() ?? pose.Paint();
    }

    // Builds the painted pose asked for, else the next unwarmed stock airframe unpainted, inside the
    // shown plane at WarmScale. Step frees it once it has drawn. One per step keeps each stall to
    // one airframe's build, so the menu keeps moving (#407).
    private void WarmNext()
    {
        var painted = _warmPose;
        _warmPose = null;
        string? node = painted?.Node;
        while (node == null && _toWarm.TryDequeue(out var next))
        {
            node = Warmed.Contains(next) ? null : next;
        }

        if (node == null)
        {
            return;
        }

        Warmed.Add(node);
        long start = Stopwatch.GetTimestamp();
        int made = ShaderTwins.Made;
        try
        {
            var builder = painted != null
                ? new PlaneBuilder(_planes, _textures, scheme: painted.Paint(), patterns: _patterns)
                : new PlaneBuilder(_planes, _textures);
            _warm = builder.Build(node);
            _warm.Scale = Vector3.One * WarmScale;
            // The first picture hangs HE rockets too, whose shaders no airframe build makes.
            if (painted != null && _rocketScene != null && _rocket != null
                && ProjectilePool.InstanceBody(_rocketScene, _rocket) is { } rocket)
            {
                rocket.Visible = true;
                _warm.AddChild(rocket);
            }

            _stand.AddChild(_warm);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.IO.InvalidDataException)
        {
            Log.Warn("ui", $"hangar preview: {node} does not build, so its first view compiles its shaders: {e.Message}");
        }

        _warmMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        _warmMade += ShaderTwins.Made - made;
        if (_toWarm.Count == 0)
        {
            Log.Info("ui", $"hangar preview: warmed the stock airframes, {_warmMs:0} ms over the steps, {_warmMade} shader(s) made");
        }
    }

    // Moves the model so its bounds' middle is the stand's origin. Then reads the radius the camera
    // fits and the side the left wing's first pylon lies on.
    private void Center(Node3D model)
    {
        Aabb? bounds = null;
        var points = new HashSet<Vector3>();
        var toStand = _stand.GlobalTransform.AffineInverse();
        foreach (var mesh in Meshes(model))
        {
            if (mesh.IsVisibleInTree())
            {
                var box = toStand * mesh.GlobalTransform * mesh.GetAabb();
                bounds = bounds is { } b ? b.Merge(box) : box;
                if (Orbit.Still)
                {
                    var pose = toStand * mesh.GlobalTransform;
                    points.UnionWith(FitsBoxes ? Enumerable.Range(0, 8).Select(box.GetEndpoint) : mesh.Mesh.GetFaces().Select(p => pose * p));
                }
            }
        }

        var whole = bounds ?? new Aabb(Vector3.Zero, Vector3.One);
        model.Position -= whole.GetCenter();
        _points = points.Select(p => p - whole.GetCenter()).ToArray();
        Orbit.ShowAll();
        _radius = MathF.Max(0.5f * whole.Size.Length(), 0.1f);
        string port = $"pylon{Loadout.LeftWingPylons[0]}";
        if (Loadout.CollectMarkers(model).TryGetValue(port, out var pylon))
        {
            float x = (_stand.GlobalTransform.AffineInverse() * pylon.GlobalTransform).Origin.X;
            _portSide = x >= 0f ? 1f : -1f;
        }
    }

    // The opened pylons' HE bodies (HangRockets), the last pose's taken down first.
    private void Hang(HangarPreviewPose pose)
    {
        foreach (var body in _rockets)
        {
            body.GetParent()?.RemoveChild(body);
            body.QueueFree();
        }

        _rockets.Clear();
        if (_model != null)
        {
            _rockets.AddRange(HangRockets(_model, _rocketScene, _rocket, pose.LeftHardpoints, pose.RightHardpoints));
        }
    }

    // The camera on the orbit, at the distance that fits the plane's sphere in the narrower of the
    // rect's two angles. A camera held still fits what the plane shows from there, or stands where the wheel left it.
    // The key light's shadow reaches just past the plane.
    private void Frame()
    {
        float half = Mathf.DegToRad(FieldOfView / 2f);
        float narrow = MathF.Min(half, MathF.Atan(MathF.Tan(half) * Aspect));
        float distance = Orbit.Still ? Orbit.Distance(Orbit.Fit(_points, Half.X, Half.Y)) : _radius / MathF.Sin(narrow) * Snug;
        var at = Orbit.Back * distance;
        _camera.Transform = new Transform3D(Orbit.Axes, Orbit.Pivot + at);
        _camera.Fov = Orbit.Lens == 1f ? FieldOfView : Mathf.RadToDeg(2f * MathF.Atan(Half.Y));

        _camera.Near = MathF.Max(0.05f, distance - (_radius * 2f));
        _camera.Far = distance + (_radius * 2f);
        _key.DirectionalShadowMaxDistance = distance + (_radius * 2f);
    }
}
