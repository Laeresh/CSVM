using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Hangar;

/// <summary>How a blueprint's picture maps the plane's frame: straight down from above, the nose (-z) up and the right
/// wing (+x) right. The picture's middle is the plane-frame point (<see cref="CentreX"/>, <see cref="CentreZ"/>), and
/// <see cref="PixelsPerMetre"/> scales about it. Engine-free.</summary>
public readonly record struct BlueprintView(float CentreX, float CentreZ, float PixelsPerMetre, int Width, int Height)
{
    /// <summary>The picture pixel <paramref name="point"/> falls on; its height plays no part.</summary>
    public (float X, float Y) Pixel(Vector3 point) =>
        ((Width / 2f) + ((point.X - CentreX) * PixelsPerMetre), (Height / 2f) + ((point.Z - CentreZ) * PixelsPerMetre));
}

/// <summary>A blueprint's pins in its picture's pixels. Each engine gets one. A gun slot's are its two muzzles, W1
/// first, fewer where the model lacks a firepoint. The wings are the model's, not the record's (<see cref="Loadout.WingCounts"/>).
/// Each one's pylons come outboard to inboard with whether the fit hangs them. The four armour zones' label spots lie on the model's bounds: the nose's above, the tail's below, each
/// wing's outside its tip.</summary>
public sealed record BlueprintPins(
    IReadOnlyList<(float X, float Y)> Engines,
    IReadOnlyList<IReadOnlyList<(float X, float Y)>> Guns,
    IReadOnlyList<((float X, float Y) At, bool Fitted)> LeftWing,
    IReadOnlyList<((float X, float Y) At, bool Fitted)> RightWing,
    (float X, float Y) Nose,
    (float X, float Y) Tail,
    (float X, float Y) LeftArmour,
    (float X, float Y) RightArmour);

/// <summary>One plane's top view for the refit's blueprint. It holds the line drawing (null where none was read back) and
/// the view that drew it. It holds the model's markers and visible bounds in its own frame, and its engines' positions
/// (<see cref="PlaneEngines"/>). <see cref="Pins"/> puts them through the view. Engine-free past the picture.</summary>
public sealed record Blueprint(Image? Picture, BlueprintView View, IReadOnlyDictionary<string, Vector3> Markers, Aabb Bounds, IReadOnlyList<Vector3> Engines)
{
    /// <summary>The pins of a fit hanging <paramref name="left"/> and <paramref name="right"/> hardpoints. A gun slot n
    /// owns firepoints 9-2n and 10-2n (docs/formats/markers.md). The wings are the model's, <see cref="Loadout.LeftWingPylons"/>
    /// and <see cref="Loadout.RightWingPylons"/>, while the counts open <see cref="CustomPlaneBuild.OpenPylons"/>'s.</summary>
    public BlueprintPins Pins(int left, int right)
    {
        var open = CustomPlaneBuild.OpenPylons(left, right);
        var guns = Enumerable.Range(1, CustomPlaneDef.GunSlots)
            .Select(slot => (IReadOnlyList<(float X, float Y)>)new[] { 9 - (2 * slot), 10 - (2 * slot) }
                .Where(n => Markers.ContainsKey($"firepoint{n}")).Select(n => View.Pixel(Markers[$"firepoint{n}"])).ToList())
            .ToList();
        List<((float X, float Y) At, bool Fitted)> Wing(int[] pylons) =>
            pylons.Where(p => Markers.ContainsKey($"pylon{p}")).Select(p => (View.Pixel(Markers[$"pylon{p}"]), open.Contains(p))).ToList();
        var mid = Bounds.GetCenter();
        var end = Bounds.End;
        return new BlueprintPins(
            Engines.Select(View.Pixel).ToList(),
            guns,
            Wing(Loadout.LeftWingPylons),
            Wing(Loadout.RightWingPylons),
            View.Pixel(new Vector3(mid.X, 0f, Bounds.Position.Z)),
            View.Pixel(new Vector3(mid.X, 0f, end.Z)),
            View.Pixel(new Vector3(Bounds.Position.X, 0f, mid.Z)),
            View.Pixel(new Vector3(end.X, 0f, mid.Z)));
    }
}

/// <summary>
/// The refit's blueprint pictures. A plane is built as <see cref="HangarPreviewStage"/> builds it (the HD model pack, a
/// plane mod, the fitted HE rockets). It is drawn from straight above in an offscreen viewport, in either graphics mode.
/// A data pass writes each surface's facing and depth, and <see cref="Edges"/> turns it into white lines on a clear
/// ground. A page asks <see cref="For"/> while it composes; the presentation renders what was asked on its next frame
/// (<see cref="RenderWanted"/>) and recomposes once <see cref="TakeLanded"/> says one landed. With no renderer, or a
/// render that reads back nothing, the pose gets no picture and the page draws the bare paper.
/// </summary>
public static class HangarBlueprint
{
    /// <summary>The picture's size in pixels, twice the page's drawing.</summary>
    public const int Width = 800;
    public const int Height = 640;

    /// <summary>The data pass's size against the picture's, so <see cref="Edges"/> can smooth the lines it shrinks.</summary>
    public const int PassScale = 2;

    // The step between neighbours that draws a line: in facing, the two channels' sum; in depth, 255ths of the model's
    // height. TUNE: about 20 degrees of crease, and a fifteenth of the model's height.
    internal const int FacingStep = 40;
    internal const int DepthStep = 16;

    // TUNE: how much of the picture the plane's larger side fills, and the camera's height over the model. A pose's
    // render is given up after Tries.
    internal const float Clearance = 10f;
    private const float Fill = 0.92f;
    private const int Tries = 3;

    // Opaque and unlit, so every surface shows. Red and green are its view-space facing, blue its depth below the model's
    // top. Each goes through the sRGB decode, so the bytes read back are the values written.
    private const string DataPass = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;
        uniform float top;
        uniform float span;
        void fragment() {
            vec3 n = normalize(NORMAL);
            vec3 v = clamp(vec3(n.x * 0.5 + 0.5, n.y * 0.5 + 0.5, (-VERTEX.z - top) / span), 0.0, 1.0);
            ALBEDO = mix(v / 12.92, pow((v + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), v));
        }
        """;

    private static readonly Dictionary<HangarPreviewPose, Blueprint> Drawn = new();
    private static readonly Dictionary<HangarPreviewPose, int> Tried = new();
    private static HangarPreviewPose? _wanted;
    private static bool _landed;
    private static (TextureArchive Textures, SceneBuilder? RocketScene, GameZNode? Rocket)? _parts;

    /// <summary><paramref name="pose"/>'s blueprint whatever its paint, or null until it is rendered; a miss asks for it.</summary>
    public static Blueprint? For(HangarPreviewPose pose)
    {
        pose = Unpainted(pose);
        lock (Drawn)
        {
            if (Drawn.TryGetValue(pose, out var shot))
            {
                return shot;
            }

            if (Tried.GetValueOrDefault(pose) < Tries)
            {
                _wanted = pose;
            }

            return null;
        }
    }

    /// <summary>True once after a render landed, so a page composed before it composes again.</summary>
    public static bool TakeLanded()
    {
        lock (Drawn)
        {
            bool landed = _landed;
            _landed = false;
            return landed;
        }
    }

    /// <summary>Renders the pose last asked for over <paramref name="data"/>'s planes, in a viewport under
    /// <paramref name="host"/>. Call it from a frame, never inside the launch's own setup, where a render reads back nothing.</summary>
    public static void RenderWanted(Node host, GameData data)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(data);
        HangarPreviewPose? pose;
        lock (Drawn)
        {
            (pose, _wanted) = (_wanted, null);
        }

        if (pose == null)
        {
            return;
        }

        var shot = Render(host, data, pose);
        lock (Drawn)
        {
            if (shot == null)
            {
                Tried[pose] = Tried.GetValueOrDefault(pose) + 1;
                return;
            }

            // ponytail: keeps a few planes' pictures, about 2 MB each; enough for one refit visit at a time.
            if (Drawn.Count >= 8)
            {
                Drawn.Clear();
            }

            Drawn[pose] = shot;
            _landed = true;
        }
    }

    /// <summary>The line drawing of a data pass of <paramref name="width"/> by <paramref name="height"/> RGBA pixels, drawn
    /// <paramref name="scale"/> times the picture's size. A pixel is an edge where the cover, the facing or the depth steps
    /// to a neighbour on its right or below. Each edge is drawn two picture pixels wide in white on a clear ground. Then the
    /// pass shrinks by its scale, each picture pixel's alpha the share of it covered, which smooths the lines.
    /// Engine-free.</summary>
    internal static byte[] Edges(byte[] rgba, int width, int height, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        var edge = new bool[width * height];
        bool Covered(int i) => rgba[(i * 4) + 3] >= 128;
        void Mark(int a, int b)
        {
            bool ca = Covered(a), cb = Covered(b);
            if (ca != cb)
            {
                edge[ca ? a : b] = true;
                return;
            }

            int pa = a * 4, pb = b * 4;
            if (ca && (Math.Abs(rgba[pa] - rgba[pb]) + Math.Abs(rgba[pa + 1] - rgba[pb + 1]) > FacingStep || Math.Abs(rgba[pa + 2] - rgba[pb + 2]) > DepthStep))
            {
                edge[a] = true;
            }
        }

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width) + x;
                if (x + 1 < width)
                {
                    Mark(i, i + 1);
                }

                if (y + 1 < height)
                {
                    Mark(i, i + width);
                }
            }
        }

        // An edge drawn over the pass pixels left of it and above it, two picture pixels' reach, each counted into its
        // picture pixel.
        int reach = 2 * scale, across = width / scale, down = height / scale;
        var covered = new int[across * down];
        for (int y = 0; y < down * scale; y++)
        {
            for (int x = 0; x < across * scale; x++)
            {
                int i = (y * width) + x;
                bool drawn = false;
                for (int d = 0; d < reach && !drawn; d++)
                {
                    drawn = (x >= d && edge[i - d]) || (y >= d && edge[i - (d * width)]);
                }

                covered[((y / scale) * across) + (x / scale)] += drawn ? 1 : 0;
            }
        }

        var lines = new byte[across * down * 4];
        for (int i = 0; i < covered.Length; i++)
        {
            if (covered[i] > 0)
            {
                lines[i * 4] = lines[(i * 4) + 1] = lines[(i * 4) + 2] = 255;
                lines[(i * 4) + 3] = (byte)(255 * covered[i] / (scale * scale));
            }
        }

        return lines;
    }
    /// <summary>Holds <paramref name="blueprint"/> as <paramref name="pose"/>'s, as a render landing would.</summary>
    internal static void Hold(HangarPreviewPose pose, Blueprint blueprint)
    {
        lock (Drawn)
        {
            Drawn[Unpainted(pose)] = blueprint;
        }
    }

    /// <summary><paramref name="model"/>'s line drawing, <paramref name="width"/> by <paramref name="height"/>, and the data
    /// pass under it, from a camera <paramref name="aim"/> places once the model stands in its viewport. Aim answers the
    /// model's depth from the camera's near face, which stands <see cref="Clearance"/> from the camera. The model is freed
    /// with the viewport. Null, with a warning naming <paramref name="what"/>, where the render reads back nothing.</summary>
    internal static (Image Picture, byte[] Pass)? Draw(Node host, Node3D model, int width, int height, string what, Func<Camera3D, float> aim)
    {
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Current = true,
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor },
        };
        var view = new SubViewport
        {
            Size = new Vector2I(width * PassScale, height * PassScale),
            TransparentBg = true,
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Disabled,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        view.AddChild(camera);
        view.AddChild(model);
        host.AddChild(view);
        try
        {
            float span = aim(camera);
            var material = new ShaderMaterial { Shader = new Shader { Code = DataPass } };
            material.SetShaderParameter("top", Clearance);
            material.SetShaderParameter("span", Math.Max(span, 0.1f));
            foreach (var mesh in Meshes(model, visibleOnly: false))
            {
                mesh.MaterialOverride = material;
            }

            // A render outside the frame loop reaches no transform flush, so every pose is pushed first.
            Settle(view);
            view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            RenderingServer.ForceDraw();
            RenderingServer.ForceDraw();
            var image = view.GetTexture()?.GetImage();
            image?.Convert(Image.Format.Rgba8);
            byte[]? pass = image is { } read && !read.IsEmpty() ? read.GetData() : null;
            if (pass == null || !pass.Where((_, i) => i % 4 == 3).Any(a => a != 0))
            {
                Log.Warn("ui", $"blueprint: {what} read back nothing, so it draws no picture");
                return null;
            }

            return (Image.CreateFromData(width, height, false, Image.Format.Rgba8, Edges(pass, width * PassScale, height * PassScale, PassScale)), pass);
        }
        finally
        {
            host.RemoveChild(view);
            view.Free();
        }
    }

    /// <summary>The visible meshes' box in the model's frame, which stands at the viewport's origin; with
    /// <paramref name="under"/>, only those of the parts it picks.</summary>
    internal static Aabb Bounds(Node3D model, Func<MeshInstance3D, bool>? under = null)
    {
        Aabb? box = null;
        foreach (var mesh in Meshes(model, visibleOnly: true).Where(m => under?.Invoke(m) ?? true))
        {
            var local = mesh.GlobalTransform * mesh.GetAabb();
            box = box is { } b ? b.Merge(local) : local;
        }

        return box ?? new Aabb(-Vector3.One, Vector3.One * 2f);
    }

    /// <summary>The meshes under <paramref name="node"/>, all or those shown.</summary>
    internal static IEnumerable<MeshInstance3D> Meshes(Node node, bool visibleOnly)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && (!visibleOnly || mesh.IsVisibleInTree()))
            {
                yield return mesh;
            }

            foreach (var inner in Meshes(child, visibleOnly))
            {
                yield return inner;
            }
        }
    }

    // The drawing reads no paint, so a repaint keeps its picture rather than the page's stand-in until a render lands.
    private static HangarPreviewPose Unpainted(HangarPreviewPose pose) =>
        pose with { Pattern = 0, Colour1 = default, Colour2 = default, Colour3 = default, NoseDecal = 0, TailDecal = 0, WingDecal = 0, NoseOwn = null, TailOwn = null, WingOwn = null, Job = null };

    // The plane built and drawn once in a viewport of its own, as ModPlaneArt renders a mod's pictures.
    private static Blueprint? Render(Node host, GameData data, HangarPreviewPose pose)
    {
        if (DisplayServer.GetName() == "headless" || data.Planes is not { } planes)
        {
            Log.Warn("ui", $"hangar blueprint: no renderer or no planes, so {pose.Node} draws no top view");
            return null;
        }

        // ponytail: the chapter's skins stay open for the process, as the first refit's load is the slow part.
        var parts = _parts ??= Parts(data);
        Node3D model;
        try
        {
            // No paint: the data pass replaces every surface.
            model = new PlaneBuilder(planes, parts.Textures).Build(pose.Node);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.IO.InvalidDataException)
        {
            Log.Warn("ui", $"hangar blueprint: {pose.Node} does not build, so it draws no top view: {e.Message}");
            return null;
        }

        Dictionary<string, Vector3> markers = new();
        var (bounds, mid, perMetre) = (default(Aabb), Vector3.Zero, 1f);
        var drawn = Draw(host, model, Width, Height, $"the top view of {pose.Node}", camera =>
        {
            HangarPreviewStage.HangRockets(model, parts.RocketScene, parts.Rocket, pose.LeftHardpoints, pose.RightHardpoints);
            markers = Loadout.CollectMarkers(model).ToDictionary(m => m.Key, m => m.Value.GlobalTransform.Origin, StringComparer.OrdinalIgnoreCase);
            bounds = Bounds(model);

            // Framed round the markers too: a nose gun's muzzle can stand ahead of the nose.
            var frame = markers.Values.Aggregate(bounds, (box, at) => box.Expand(at));
            mid = frame.GetCenter();
            perMetre = Fill * Math.Min(Width / Math.Max(frame.Size.X, 0.1f), Height / Math.Max(frame.Size.Z, 0.1f));
            camera.Size = Height / perMetre;
            camera.Near = Clearance / 2f;
            camera.Far = Clearance + bounds.Size.Y + 1f;
            camera.LookAtFromPosition(new Vector3(mid.X, bounds.End.Y + Clearance, mid.Z), new Vector3(mid.X, bounds.Position.Y, mid.Z), Vector3.Forward);
            return bounds.Size.Y;
        });
        if (drawn is not { } lines)
        {
            return null;
        }

        Log.Info("ui", $"hangar blueprint: drew {pose.Node}'s top view, {bounds.Size.X:0.0} by {bounds.Size.Z:0.0} m at {perMetre:0.0} px/m");
        return new Blueprint(lines.Picture, new BlueprintView(mid.X, mid.Z, perMetre, Width, Height), markers, bounds, PlaneEngines.Shipped.For(pose.Node, ModPlanes.Current));
    }

    private static (TextureArchive Textures, SceneBuilder? RocketScene, GameZNode? Rocket) Parts(GameData data)
    {
        var (textures, scene, rocket, _) = HangarPreviewStage.Parts(data);
        return (textures, scene, rocket);
    }

    private static void Settle(Node node)
    {
        (node as Node3D)?.ForceUpdateTransform();
        foreach (var child in node.GetChildren())
        {
            Settle(child);
        }
    }
}
