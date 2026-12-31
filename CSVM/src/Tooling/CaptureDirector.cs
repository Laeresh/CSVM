using System.Collections.Generic;
using System.IO;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Mech3.Files;
using CSVM.Spec;
using CSVM.UI.Overlays;
using CSVM.Utils;
using Godot;

namespace CSVM.Tooling;

/// <summary>The `--screenshot=`/`--shots=`/`--frames=` capture state machine, plus F11's pose
/// print and F12's ad-hoc save. Built once in `_Ready` from the launch spec, then `Tick()`ed from
/// the tail of `_Process`. A --screenshot burst is process-scoped, never re-armed by a menu
/// relaunch. Reads camera/orbit/rigs, passed in per call, no
/// back-reference to the host node. The saved line reports the frame the shot landed on and which
/// counter named it; `docs/tooling.md` holds the contract the golden harness reads it under.</summary>
public sealed class CaptureDirector
{
    /// <summary>The CSV beside the shots that indexes every F12 capture, so a shot is found by
    /// session and place rather than by reading logs.</summary>
    public const string IndexFile = "screenshots.csv";

    public const string IndexHeader = "session,file,world,x,y,z,dx,dy,dz";

    // One id per process: every shot of one game run shares it.
    private static readonly string Session = System.DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly object IndexLock = new();

    // The --poses= rows, null without the flag.
    private readonly List<ShotPose>? _poses;

    // The capture still owed, taken from the spec at launch and cleared once written, a --shots=
    // burst counts down through _shotIndex and this goes null when the last frame lands.
    private string? _pendingShot;
    private int _shotDelay;            // frames still to wait before the first capture
    private int _shotIndex;            // 0-based index of the shot being written
    private Transform3D? _shotBaseXform;  // camera pose captured at the first burst frame
    private Vector3 _shotPivot;           // micro-orbit centre (keeps the subject framed)

    // Godot's own rendered-frame counter at the frame the countdown began on, and whether it has
    // begun. The engine's counter rather than a second count of this class's own: a capture that
    // reports a number it derived from the same field it counts down only ever agrees with itself,
    // and the frame a shot landed on is the one thing about it that has to be independently true.
    private ulong _countdownFrom;
    private bool _counting;

    // The --poses= row being shot. A row with no fov returns to the camera's own angle.
    private int _poseIndex;
    private float? _baseFov;

    // A glide row's start (the row before it) and its frame count, null while the row stands still.
    private (ShotPose From, int Frames)? _glide;

    public CaptureDirector(SessionSpec spec)
    {
        _pendingShot = spec.Probes.ScreenshotPath;
        _shotDelay = spec.Probes.ScreenshotFrames;
        if (spec.Probes.PosesPath is { } posesPath)
        {
            try
            {
                _poses = ParsePoses(File.ReadAllText(posesPath));
            }
            catch (System.Exception e) when (e is IOException or System.UnauthorizedAccessException)
            {
                Log.Error("core", $"--poses: cannot read {posesPath} ({e.Message})");
                _poses = new List<ShotPose>();
            }
            Log.Info("core", $"poses: {_poses.Count} from {posesPath} into {_pendingShot}");
            if (_poses.Count > 0 && _poses[0].Frames is { } first)
                _shotDelay = first;
        }
    }

    /// <summary>A capture is still owed, every other `--screenshot`-conditioned display choice
    /// (HUD/panel visibility, exit-on-build-failure) reads this instead of the raw field. Never
    /// re-derive it from the spec: a burst clears it mid-session.</summary>
    public bool Pending => _pendingShot != null;

    /// <summary>The frame a shot saves while set, standing in for the viewport's, so a headless
    /// suite can run the capture. Null, the default, reads the viewport.</summary>
    internal System.Func<Image?>? FrameForTest { get; set; }

    /// <summary>The quit at the end of the capture while set, standing in for the tree's, so a
    /// suite's own process lives on.</summary>
    internal System.Action<int>? QuitForTest { get; set; }

    /// <summary>Format a vector as the "x,y,z" argument value ParseVec3 reads back (invariant
    /// culture, trimmed to 3 decimals).</summary>
    public static string Vec3Arg(Vector3 v) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0:0.###},{1:0.###},{2:0.###}", v.X, v.Y, v.Z);

    /// <summary>Same, for a direction, normalized, and finer, since a unit vector's components
    /// are small enough that 3 decimals would quantise the aim to ~0.03°.</summary>
    public static string DirArg(Vector3 v) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0:0.#####},{1:0.#####},{2:0.#####}", v.X, v.Y, v.Z);

    /// <summary>The one folder every ad-hoc capture lands in, whichever screen took it: see
    /// <see cref="ShotDirFor"/>. Menu shots go here too, so a pilot has one place to look and one
    /// place to attach a picture to a report from. Exported is the launcher's own editor test.</summary>
    public static string ShotDir() =>
        ShotDirFor(ProjectSettings.GlobalizePath("res://"),
            Config.ExportRoot(OS.GetExecutablePath()), !OS.HasFeature("editor"));

    /// <summary>The repo's git-ignored Screenshots/ beside <c>CSVM/</c> (rendered frames are
    /// game-derived) for an editor-hosted run, and Screenshots/ inside the executable's own folder
    /// for an exported build. Pure, so both branches are assertable without an engine.
    /// ⚠ Never derive the exported case from <paramref name="resDir"/>: there res:// is the pck,
    /// and climbing out of it writes into the folder above the build.</summary>
    public static string ShotDirFor(string resDir, string exeDir, bool exported) =>
        exported
            ? Path.GetFullPath(Path.Combine(exeDir, "Screenshots"))
            : Path.GetFullPath(Path.Combine(resDir, "..", "Screenshots"));

    /// <summary>Save <paramref name="viewport"/>'s current frame to a timestamped PNG under
    /// <see cref="ShotDir"/>. Bound to F12 in the orbit viewer, in free flight and on the menu
    /// screens; the full viewport is captured, HUD or board included. The key-press camera pose
    /// is indexed in <see cref="IndexFile"/>.</summary>
    public static string? SaveScreenshot(Viewport viewport, string world)
    {
        var cam = viewport.GetCamera3D();
        Vector3? eye = cam?.GlobalPosition;
        Vector3? forward = cam != null ? -cam.GlobalTransform.Basis.Z.Normalized() : null;
        return SaveScreenshot(landed => PaneReadback.Request(viewport, landed),
            file => IndexRow(Session, file, world, eye, forward));
    }

    /// <summary>One <see cref="IndexFile"/> row; the pose columns stay empty with no camera.</summary>
    public static string IndexRow(string session, string file, string world, Vector3? eye, Vector3? forward)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string pose = eye is { } e && forward is { } f
            ? string.Format(inv, "{0:0.###},{1:0.###},{2:0.###},{3:0.#####},{4:0.#####},{5:0.#####}", e.X, e.Y, e.Z, f.X, f.Y, f.Z)
            : ",,,,,";
        // A generated world's --stage= value carries a comma.
        string w = world.Contains(',') ? $"\"{world}\"" : world;
        return $"{session},{file},{w},{pose}";
    }

    /// <summary>Appends <paramref name="row"/> to <see cref="IndexFile"/> in
    /// <paramref name="dir"/>, writing the header first into a new file.</summary>
    public static void AppendIndex(string dir, string row)
    {
        var csv = Path.Combine(dir, IndexFile);
        try
        {
            // Writers land on readback workers, so two quick shots could interleave.
            lock (IndexLock)
            {
                File.AppendAllText(csv, (File.Exists(csv) ? "" : IndexHeader + "\n") + row + "\n");
            }
        }
        catch (IOException e)
        {
            // A spreadsheet holding the file open must not cost the shot itself.
            Log.Error("core", $"screenshot index not written ({e.Message}): {csv}");
        }
    }

    /// <summary>Reads a <c>--poses=</c> file: a CSV whose header names the columns, so
    /// <see cref="IndexFile"/> replays as it stands. A row needs x,y,z and either dx,dy,dz or the
    /// point lx,ly,lz; name (else file, less its extension) names the PNG, and fov is optional. A
    /// row without a pose, such as a menu shot's, is skipped.</summary>
    public static List<ShotPose> ParsePoses(string text)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var poses = new List<ShotPose>();
        string[]? head = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }
            var cells = SplitCsv(line);
            if (head == null)
            {
                head = cells.ConvertAll(c => c.Trim().ToLowerInvariant()).ToArray();
                continue;
            }
            string Cell(string col)
            {
                int i = System.Array.IndexOf(head, col);
                return i >= 0 && i < cells.Count ? cells[i].Trim() : "";
            }
            float? Num(string col) => float.TryParse(Cell(col), System.Globalization.NumberStyles.Float, inv, out float v) ? v : null;
            if (Num("x") is not { } x || Num("y") is not { } y || Num("z") is not { } z)
            {
                continue;
            }
            var eye = new Vector3(x, y, z);
            Vector3 dir;
            if (Num("dx") is { } dx && Num("dy") is { } dy && Num("dz") is { } dz)
            {
                dir = new Vector3(dx, dy, dz);
            }
            else if (Num("lx") is { } lx && Num("ly") is { } ly && Num("lz") is { } lz)
            {
                dir = new Vector3(lx, ly, lz) - eye;
            }
            else
            {
                continue;
            }
            string name = Cell("name");
            if (name.Length == 0)
            {
                name = Path.GetFileNameWithoutExtension(Cell("file"));
            }
            if (name.Length == 0)
            {
                name = $"pose_{poses.Count:D2}";
            }
            foreach (char bad in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(bad, '_');
            }
            int? frames = Num("frames") is { } f && f >= 1f ? (int)f : null;
            string glide = Cell("glide").ToLowerInvariant();
            poses.Add(new ShotPose(name, eye, dir, Num("fov"), frames, glide is "1" or "true" or "yes"));
        }

        return poses;
    }

    /// <summary>Asks <paramref name="pane"/> for the frame and writes it when it lands, logging
    /// "screenshot saved" then, so the key-press frame pays for neither the readback nor the encode.
    /// Returns the path the file will be written to, or null when there was no frame to ask for.
    /// ⚠ The file does not exist on return: a caller that reads it waits for it.</summary>
    public static string? SaveScreenshot(PaneRequest pane, System.Func<string, string>? indexRow = null)
    {
        var dir = ShotDir();
        var path = Path.Combine(dir, $"crimsonskies_{System.DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.png");
        if (!pane(frame => WriteShot(frame, dir, path, indexRow)))
        {
            Log.Error("core", $"screenshot failed: no frame to read for {path}");
            return null;
        }

        return path;
    }

    /// <summary>The F11 lines for <paramref name="panes"/>. Each pane gets a camera line in
    /// <paramref name="cameraMode"/>'s form, then its aircraft's --fly line where it flies one.
    /// Several panes are labelled by player. The fov option is appended only when the camera drew
    /// at an angle other than <paramref name="baseFovDeg"/>, the one the free camera takes.</summary>
    public static List<string> PlacementLines(string cameraMode, string world, IReadOnlyList<PanePose> panes,
        float baseFovDeg)
    {
        var lines = new List<string>();
        for (int i = 0; i < panes.Count; i++)
        {
            var pane = panes[i];
            string who = panes.Count > 1 ? $"P{i + 1} " : string.Empty;
            string fov = Mathf.Abs(pane.FovDeg - baseFovDeg) > 0.005f
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, " --fov={0:0.###}", pane.FovDeg)
                : string.Empty;
            lines.Add($"placement {who}camera: {cameraMode} {world} --pos=\"{Vec3Arg(pane.Eye)}\" --direction=\"{DirArg(pane.Forward.Normalized())}\"{fov}");
            if (pane.Aircraft is { } plane)
            {
                lines.Add($"placement {who}aircraft: --fly {world} --pos=\"{Vec3Arg(plane.Origin)}\" --direction=\"{DirArg(-plane.Basis.Z.Normalized())}\"");
            }
        }

        return lines;
    }

    /// <summary>The capture block at the tail of `_Process`. Nothing built yet: only shoot once a
    /// session's plane exists, unless the launchscreen is up (--menu --screenshot captures the
    /// menu itself for layout verification).</summary>
    public void Tick(Viewport viewport, SceneTree tree, SessionSpec spec, GameClock? clock,
        OrbitCamera orbit, Camera3D camera, Node3D? plane, bool menuVisible, SpectatorCamera? freecam = null)
    {
        if (_pendingShot == null)
        {
            return;
        }
        if (plane == null && !menuVisible)
        {
            return;
        }
        if (!_counting)
        {
            _counting = true;
            _countdownFrom = Engine.GetProcessFrames();
            if (_poses is { Count: 0 })
            {
                Log.Error("core", $"--poses: the file holds no pose row (a header naming x,y,z and dx,dy,dz or lx,ly,lz, then rows)");
                _pendingShot = null;
                Quit(tree, 1);
                return;
            }
            if (_poses != null)
            {
                PlacePose(camera, freecam);
            }
        }
        if (_glide is { } glide)
        {
            // The frame before the save stands on the row's own pose: the saved image is the previous render.
            int elapsed = glide.Frames - _shotDelay + 1;
            float t = glide.Frames > 2 ? Mathf.Min(1f, elapsed / (float)(glide.Frames - 1)) : 1f;
            var to = _poses![_poseIndex];
            Stand(camera, freecam, glide.From.Eye.Lerp(to.Eye, t), glide.From.Direction.Normalized().Lerp(to.Direction.Normalized(), t));
        }
        // --frames=N is a SIM coordinate, not a wall-clock delay: this decrement must run exactly
        // once per _Process call, here and nowhere else, or a golden lands on a different sim frame.
        if (--_shotDelay > 0)
        {
            return;
        }
        // A burst (z-fight debugging) writes indexed files; a single shot keeps the plain path.
        // The image is the PREVIOUS frame's render, so _00 is un-jittered and _01+ carries the dither.
        var img = FrameForTest != null ? FrameForTest() : ReadFrame(viewport, spec.Placement.XrSim);
        if (img == null)
        {
            // Backstop for any renderer-less path the arg-parse guard in Launcher._Ready doesn't
            // catch: quit loudly instead of NRE-looping forever on a null image every frame.
            Log.Error("core", $"screenshot capture failed: no image from the viewport (no GPU context?)");
            Quit(tree, 1);
            return;
        }
        var path = spec.Probes.ScreenshotShots > 1 ? IndexedShotPath(_pendingShot, _shotIndex) : _pendingShot;
        if (_poses != null)
        {
            Directory.CreateDirectory(_pendingShot);
            path = Path.Combine(_pendingShot, _poses[_poseIndex].Name + ".png");
        }
        var saveErr = img.SavePng(path);
        // The frame the capture landed on, and what counted it: a session's sim clock, or the
        // rendered frames a screen with no session waited. docs/tooling.md holds why those are one
        // question, and why the render count is read off the engine rather than off the countdown.
        long simFrame = clock?.Frame ?? 0;
        double simTime = clock?.Time ?? 0.0;
        long frame = clock != null ? simFrame : (long)(Engine.GetProcessFrames() - _countdownFrom) + 1;
        string counter = clock != null ? "sim" : "render";
        if (saveErr == Error.Ok)
        {
            Log.Info("core", $"screenshot saved: {path} frame={frame} clock={counter} sim_frame={simFrame} sim_time={simTime:0.###}");
        }
        else
        {
            // A missing parent directory fails SavePng silently, say so instead of "saved".
            Log.Error("core", $"screenshot save FAILED ({saveErr}): {path} frame={frame} clock={counter} sim_frame={simFrame}");
        }
        // The golden-image tripwire's whole input: a hash of the RAW pixels (never the PNG, whose
        // encoded bytes differ between identical images), the size that hash is only valid at, and
        // the adapter that drew it. Emitted on every capture so any shot can become a golden.
        Log.Info("core", $"shot pixmd5={GoldenShot.PixelHash(img)} size={img.GetWidth()}x{img.GetHeight()} gpu={GoldenShot.Adapter()}");
        // No-op unless --tex-census: reads the frame just saved back as per-texture pixel counts.
        TextureDropIn.CountShot(img, path);
        if (_poses != null && ++_poseIndex < _poses.Count)
        {
            // Each pose waits its row's frames or --frames, so a pose's frame is fixed under --det.
            _shotDelay = _poses[_poseIndex].Frames ?? spec.Probes.ScreenshotFrames;
            PlacePose(camera, freecam);
            return;
        }
        if (_poses != null || ++_shotIndex >= spec.Probes.ScreenshotShots)
        {
            _pendingShot = null;
            Quit(tree, 0);
            return;
        }
        if (spec.Placement.JitterDeg > 0f && !spec.Kind.Fly)
        {
            ApplyShotJitter(orbit, camera, spec);
        }
    }

    /// <summary>Print ready-to-paste arguments that reproduce what is on screen (F11, any mode),
    /// so a pose found by hand reproduces in a deterministic --screenshot run. Every world mode
    /// prints the pose of the camera that drew each pane, and flight adds each aircraft's
    /// placement for --fly. The orbit view prints --lookat instead: its framed point is a pivot,
    /// and only a point reproduces the orbit radius too.</summary>
    public void PrintPlacement(SessionSpec spec, List<PlayerRig> rigs, Camera3D camera, OrbitCamera orbit)
    {
        if (!(spec.Kind.Fly || spec.Kind.Freecam || spec.Kind.AnimLab))
        {
            Log.Info("core", $"placement: --pos=\"{Vec3Arg(camera.GlobalPosition)}\" --lookat=\"{Vec3Arg(orbit.OrbitCenter)}\"");
            return;
        }
        var panes = new List<PanePose>();
        if (spec.Kind.Fly && rigs.Count > 0)
        {
            foreach (var rig in rigs)
            {
                panes.Add(PoseOf(rig.Camera, rig.Controller?.GlobalTransform));
            }
        }
        else
        {
            panes.Add(PoseOf(camera, null));
        }
        string world = spec.World.EmptyStage ? "--stage=empty" : $"--chapter={spec.World.Chapter}";
        foreach (var line in PlacementLines(spec.Kind.AnimLab ? "--anim-lab" : "--freecam", world, panes,
                     CameraController.ExternalFovDeg))
        {
            Log.Info("core", $"{line}");
        }
    }

    private static PanePose PoseOf(Camera3D camera, Transform3D? aircraft)
    {
        var xform = camera.GlobalTransform;
        return new PanePose(xform.Origin, -xform.Basis.Z, camera.Fov, aircraft);
    }

    // Commas inside double quotes stay in the cell: a generated world's name carries one.
    private static List<string> SplitCsv(string line)
    {
        var cells = new List<string>();
        var cell = new System.Text.StringBuilder();
        bool quoted = false;
        foreach (char c in line)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == ',' && !quoted)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }
        cells.Add(cell.ToString());
        return cells;
    }

    // Under the stand-in headset the main viewport renders into one layer per eye, and the plain
    // texture read returns only layer 0. Each eye is read by its layer and laid out as the flag asks.
    private static Image? ReadFrame(Viewport viewport, XrSimSpec? sim)
    {
        if (sim == null || !viewport.UseXR)
        {
            return viewport.GetTexture().GetImage();
        }

        Rid texture = RenderingServer.ViewportGetTexture(viewport.GetViewportRid());
        if (sim.Shot != XrSimShot.Both)
        {
            return RenderingServer.Texture2DLayerGet(texture, sim.Shot == XrSimShot.Left ? 0 : 1);
        }

        var left = RenderingServer.Texture2DLayerGet(texture, 0);
        var right = RenderingServer.Texture2DLayerGet(texture, 1);
        if (left == null || right == null)
        {
            return null;
        }

        int w = left.GetWidth();
        var pair = Image.CreateEmpty(w * 2, left.GetHeight(), false, left.GetFormat());
        pair.BlitRect(left, new Rect2I(Vector2I.Zero, left.GetSize()), Vector2I.Zero);
        pair.BlitRect(right, new Rect2I(Vector2I.Zero, right.GetSize()), new Vector2I(w, 0));
        return pair;
    }

    // Runs wherever the pane hands its frame over, a worker for a live readback.
    private static void WriteShot(Image? frame, string dir, string path, System.Func<string, string>? indexRow)
    {
        if (frame == null || frame.GetWidth() <= 0 || frame.GetHeight() <= 0)
        {
            Log.Error("core", $"screenshot failed: the frame never arrived for {path}");
            return;
        }

        Directory.CreateDirectory(dir);
        var err = frame.SavePng(path);
        if (err == Error.Ok)
        {
            Log.Info("core", $"screenshot saved: {path}");
            if (indexRow != null)
            {
                AppendIndex(dir, indexRow(Path.GetFileName(path)));
            }
        }
        else
        {
            Log.Error("core", $"screenshot failed ({err}): {path}");
        }
    }

    // Insert a zero-padded frame index before the extension:
    // foo.png -> foo_00.png. Used for --shots=N burst capture.
    private static string IndexedShotPath(string path, int index)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        return Path.Combine(dir, $"{stem}_{index:D2}{ext}");
    }

    private static void Stand(Camera3D camera, SpectatorCamera? freecam, Vector3 eye, Vector3 direction)
    {
        if (freecam != null)
        {
            freecam.LookFrom(eye, eye + direction);
        }
        else
        {
            camera.LookAtFromPosition(eye, eye + direction);
        }
    }

    // Rotate the burst camera a hair around the framed point each --shots frame so
    // coplanar surfaces re-decide the depth test and z-fighting flicker surfaces across the
    // sequence (a dead-still camera can render bit-identical frames). The eye micro-orbits
    // the pivot, depths change, but the camera keeps looking at the pivot so the subject
    // stays centred. Static mode only: in --fly the FlightController owns the camera each
    // frame (and the plane's own motion already surfaces the fight).
    private void ApplyShotJitter(OrbitCamera orbit, Camera3D camera, SessionSpec spec)
    {
        if (_shotBaseXform is not { } baseX)
        {
            baseX = camera.GlobalTransform;
            _shotBaseXform = baseX;
            _shotPivot = orbit.OrbitCenter;   // the point the orbit camera aims at
        }
        // Golden-angle spread so consecutive frames differ maximally.
        float mag = Mathf.DegToRad(spec.Placement.JitterDeg);
        float phase = _shotIndex * 2.399963f;
        var rot = new Basis(Vector3.Up, mag * Mathf.Cos(phase))
                * new Basis(baseX.Basis.X.Normalized(), mag * Mathf.Sin(phase));
        // Rigidly rotate the whole camera about the pivot: rotating both the eye offset and
        // the basis by the same rotation preserves the aim exactly, so framing is kept.
        var origin = _shotPivot + rot * (baseX.Origin - _shotPivot);
        camera.GlobalTransform = new Transform3D(rot * baseX.Basis, origin);
    }

    private void Quit(SceneTree tree, int code)
    {
        if (QuitForTest != null)
        {
            QuitForTest(code);
        }
        else
        {
            tree.Quit(code);
        }
    }

    // Stands the camera at the current pose. The freecam takes it through its own look, so its
    // yaw and pitch stay in step; any other camera is placed directly.
    private void PlacePose(Camera3D camera, SpectatorCamera? freecam)
    {
        var pose = _poses![_poseIndex];
        _baseFov ??= camera.Fov;
        camera.Fov = pose.Fov ?? _baseFov.Value;
        // A glide flies from the row before over its frames, so the camera moves as in flight (#384).
        _glide = pose.Glide && _poseIndex > 0 ? (_poses[_poseIndex - 1], _shotDelay) : null;
        if (_glide == null)
            Stand(camera, freecam, pose.Eye, pose.Direction);
        Log.Info("core", $"pose {_poseIndex + 1}/{_poses.Count} {pose.Name}: --pos=\"{Vec3Arg(pose.Eye)}\" --direction=\"{DirArg(pose.Direction.Normalized())}\"{(_glide != null ? $" glide={_shotDelay}" : "")}");
    }

    /// <summary>One <c>--poses=</c> row: the PNG's name, the eye, the view direction and the
    /// vertical angle (null for the camera's own). Frames is its wait (null for <c>--frames</c>), and
    /// Glide moves the camera there from the row before.</summary>
    public readonly record struct ShotPose(string Name, Vector3 Eye, Vector3 Direction, float? Fov, int? Frames = null, bool Glide = false);

    /// <summary>One pane at the F11 press: its camera's eye, forward and vertical angle, and the
    /// aircraft it flies (null for none).</summary>
    public readonly record struct PanePose(Vector3 Eye, Vector3 Forward, float FovDeg, Transform3D? Aircraft);
}
