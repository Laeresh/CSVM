using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Scene;

/// <summary>
/// The stereo interior's gunsight, a reflex sight. Every sight glass is one polygon and one texture,
/// which <see cref="Split"/> parts into the glass, kept at its depth, and the reticle. The reticle
/// becomes the mark, drawn at infinity on the guns' line (<see cref="Overlay"/>), so both eyes see it
/// in one direction. It shows while the head's centre sees all of it in the glass, and past that it
/// fades as one (<see cref="Sight"/>). A stock glass is enlarged to widen that eye box
/// (<see cref="FitStock"/>). Measurements: docs/org/cameraViews.md, "The gunsight under a headset".
/// </summary>
public static class GunsightReticle
{
    /// <summary>How far a texel's alpha may stand from the tint's and still be tint. A texel further
    /// off joins the reticle, which takes the ringing beside a line with it (docs/org/cameraViews.md).</summary>
    public const int TintTolerance = 6;

    /// <summary>The add gain on the reticle's colour under Enhanced, whose AgX tonemap compresses the
    /// add that Original's linear one leaves as it is. TUNE: chosen so the ring reads over the sky at
    /// least as strongly as under Original; measured in docs/org/cameraViews.md, "Its light".</summary>
    public const float EnhancedGain = 6.0f;

    /// <summary>The radius of the mark's ring in the headset, in degrees, on every airframe. TUNE: a
    /// smaller mark has a wider eye box and thinner lines (docs/org/cameraViews.md).</summary>
    public const float RingDeg = 1.75f;

    /// <summary>The gain on the reticle texture's coverage, held to 1. The mark draws the authored lines
    /// smaller than they are, and minified they thin out. TUNE: chosen at a headset's 21 pixels a
    /// degree; measured in docs/org/cameraViews.md, "Its light".</summary>
    public const float LineGain = 2.0f;

    /// <summary>How far the seated head may move to either side and up, in metres, with the whole mark
    /// in the glass. A stock glass is enlarged until it does, up to <see cref="MaxGlassScale"/>. TUNE:
    /// about how far a seated pilot leans; the reach per airframe is in docs/org/cameraViews.md.</summary>
    public const float EyeBoxM = 0.05f;

    /// <summary>The same reach downward, in metres. A sight standing on a post slides down it for this.
    /// One standing on the dash keeps its foot there. TUNE: more would take the largest glass's reach
    /// upward, which it gives way to.</summary>
    public const float EyeBoxBelowM = 0.02f;

    /// <summary>The most a stock glass is enlarged about its foot. TUNE: 1.0 keeps every glass at its
    /// authored size, 1.25 and 1.5 stop short of the eye box on the small sights
    /// (docs/org/cameraViews.md).</summary>
    public const float MaxGlassScale = 2.0f;

    /// <summary>The head movement the mark fades over, in metres. It is gone as its edge meets the
    /// frame line and at full strength this far inside. TUNE: long enough to fade, not flicker.</summary>
    public const float FadeM = 0.008f;

    /// <summary>How far, 0-255, a reticle texel's red must stand above its green and blue to be the
    /// red index mark. The mark draws over the scene rather than adding to it.</summary>
    public const int MarkRedMargin = 40;

    /// <summary>The overlay's sorting offset, metres of sort depth over the glass's. The two share
    /// a blend priority, and a lifted interior ties every geometry's sort depth. Without the offset
    /// the renderer picks their order, and any other transparent can swap it. It must exceed the
    /// interior's own depth extent.</summary>
    public const float SortAfterGlassM = 10f;

    // The furthest the mark reaches from its centre, in ring radii: the index mark's tip.
    internal const float MarkReach = 1.1f;

    // The ring's half extents as UVs. The glass is wider than tall, so the ellipse is a circle on it.
    internal static readonly Vector2 RingUv = new(40.5f / 128f, 56f / 128f);

    // How near the gamez glass's box, in the interior's units, a drawn glass still is that one.
    private const float StockPlaceTol = 0.01f;

    // The step a stock glass is enlarged by.
    private const float GlassScaleStep = 0.05f;

    // The glass's clear window as UVs: inside the frame line, above the sight body, its corners cut.
    // The corner's leg is a share of the glass's height. Texels: docs/org/cameraViews.md, "The mark".
    private const float CornerLeg = 12f / 128f;

    private static readonly Vector2 CrossUv = new(65.5f / 128f, 62.5f / 128f);

    private static readonly Vector2 WindowCentre = new(64f / 128f, 61.25f / 128f);
    private static readonly Vector2 WindowHalf = new(62.5f / 128f, 59.75f / 128f);

    // The mark's furthest reach as a tangent.
    private static readonly float MarkTan = Mathf.Tan(Mathf.DegToRad(RingDeg)) * MarkReach;

    // The two names the one sight-glass texture ships under, the Warhawk's being crosshair.
    private static readonly string[] GlassTextures = { "cockpit6", "crosshair" };

    private static ModeShader? _shader;

    /// <summary>Whether <paramref name="textureName"/> is the sight glass's texture, extension or not.</summary>
    public static bool IsGlass(string textureName)
    {
        string stem = System.IO.Path.GetFileNameWithoutExtension(textureName);
        return Array.Exists(GlassTextures, g => g.Equals(stem, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether <paramref name="node"/>'s gamez subtree, every LOD level included, has a polygon
    /// wearing the sight glass's texture (<see cref="IsGlass"/>).</summary>
    public static bool HoldsGlass(GameZ gamez, GameZNode node) =>
        (node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count && gamez.Meshes[node.MeshIndex] is { } mesh
            && mesh.Polygons.Exists(p => p.MaterialIndex >= 0 && p.MaterialIndex < gamez.Materials.Count
                && gamez.Materials[p.MaterialIndex].TextureName is { } texture && IsGlass(texture)))
        || gamez.ChildrenOf(node).Exists(c => HoldsGlass(gamez, c));

    /// <summary>The sight glass's materials among a builder's textured <paramref name="materials"/>, each
    /// instance id with the texture it resolved from. Keyed by id: Godot can hand back a fresh wrapper
    /// for the same material.</summary>
    public static Dictionary<ulong, string> GlassMaterials(IReadOnlyList<(ShaderMaterial Material, string TextureName)> materials)
    {
        var glass = new Dictionary<ulong, string>();
        foreach (var (material, texture) in materials)
        {
            if (IsGlass(texture))
            {
                glass[material.GetInstanceId()] = texture;
            }
        }

        return glass;
    }

    /// <summary>Splits an RGBA8 glass texture into its two layers. Returns the reticle's texel count,
    /// zero (and both layers null) when the texture holds none. The glass layer has each reticle
    /// texel repainted with the nearest tint's colour at the tint's alpha. The reticle layer keeps
    /// the reticle texels and clears the rest, carrying the nearest reticle colour so filtering
    /// grows no dark fringe. Engine-free, so it unit-tests.</summary>
    public static int Split(byte[] rgba, int width, int height, out byte[]? glass, out byte[]? reticle, out byte tint)
    {
        var mask = ReticleMask(rgba, width, height, out tint);
        int count = 0;
        foreach (bool m in mask)
        {
            count += m ? 1 : 0;
        }

        glass = reticle = null;
        if (count == 0)
        {
            return 0;
        }

        glass = (byte[])rgba.Clone();
        reticle = (byte[])rgba.Clone();
        var fromTint = Nearest(mask, width, height, fromMarked: false);
        var fromReticle = Nearest(mask, width, height, fromMarked: true);
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i])
            {
                CopyColour(rgba, fromTint[i], glass, i);
                glass[(4 * i) + 3] = tint;
            }
            else
            {
                CopyColour(rgba, fromReticle[i], reticle, i);
                reticle[(4 * i) + 3] = 0;
            }
        }

        return count;
    }

    /// <summary>Which texels are the reticle. The tint is the commonest alpha, and a texel off it by
    /// more than <see cref="TintTolerance"/> is marked, except on the outermost ring, the frame line.
    /// Marked texels group 8-connected; the reticle is the group nearest the centre and every group
    /// clear of the second ring. The frame corners and the sight body reach that ring.</summary>
    public static bool[] ReticleMask(byte[] rgba, int width, int height, out byte tint)
    {
        int n = width * height;
        var histogram = new int[256];
        for (int i = 0; i < n; i++)
        {
            histogram[rgba[(4 * i) + 3]]++;
        }

        tint = (byte)Array.IndexOf(histogram, Max(histogram));
        var marked = new bool[n];
        for (int y = 1; y < height - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                int i = (y * width) + x;
                marked[i] = Math.Abs(rgba[(4 * i) + 3] - tint) > TintTolerance;
            }
        }

        var group = new int[n];
        Array.Fill(group, -1);
        var reachesEdge = new List<bool>();
        int seed = -1;
        float seedDistance = float.MaxValue;
        var queue = new Queue<int>();
        for (int start = 0; start < n; start++)
        {
            if (!marked[start] || group[start] >= 0)
            {
                continue;
            }

            int id = reachesEdge.Count;
            bool edge = false;
            group[start] = id;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int x = i % width;
                int y = i / width;
                edge |= x <= 1 || y <= 1 || x >= width - 2 || y >= height - 2;
                float d = Sq(x - ((width - 1) / 2f)) + Sq(y - ((height - 1) / 2f));
                if (d < seedDistance)
                {
                    (seedDistance, seed) = (d, id);
                }

                foreach (int j in Neighbours(x, y, width, height))
                {
                    if (marked[j] && group[j] < 0)
                    {
                        group[j] = id;
                        queue.Enqueue(j);
                    }
                }
            }

            reachesEdge.Add(edge);
        }

        var mask = new bool[n];
        for (int i = 0; i < n; i++)
        {
            mask[i] = group[i] >= 0 && (group[i] == seed || !reachesEdge[group[i]]);
        }

        return mask;
    }

    /// <summary>The red index mark: the <paramref name="reticle"/> texels whose red stands
    /// <see cref="MarkRedMargin"/> above both green and blue.</summary>
    public static bool[] IndexMark(byte[] rgba, bool[] reticle)
    {
        var mark = new bool[reticle.Length];
        for (int i = 0; i < mark.Length; i++)
        {
            int r = rgba[4 * i];
            mark[i] = reticle[i] && r - Math.Max(rgba[(4 * i) + 1], rgba[(4 * i) + 2]) > MarkRedMargin;
        }

        return mark;
    }

    /// <summary>The reticle's centre as a UV: the column and the row holding the most reticle texels.
    /// Those are the cross's two lines, which meet at the centre cross.</summary>
    public static Vector2 Centre(bool[] reticle, int width, int height)
    {
        var columns = new int[width];
        var rows = new int[height];
        for (int i = 0; i < reticle.Length; i++)
        {
            if (reticle[i])
            {
                columns[i % width]++;
                rows[i / width]++;
            }
        }

        return new Vector2((Array.IndexOf(columns, Max(columns)) + 0.5f) / width, (Array.IndexOf(rows, Max(rows)) + 0.5f) / height);
    }

    /// <summary>The overlay that draws the mark <paramref name="glass"/> shows, in the interior's own
    /// frame, to add as a direct child of the interior's root. Null when the glass polygon is
    /// degenerate. Its vertices are directions from the eye, which the shader takes from either eye.
    /// ⚠ Do not depth test it. An eye beside the head's centre looks past the glass, where a canopy
    /// frame would cut the mark for that eye alone.</summary>
    public static MeshInstance3D? Overlay(Glass glass, Layers layers, Vector3 eye = default)
    {
        if (Sight.For(glass, eye) is not { } sight)
        {
            return null;
        }

        var look = sight.Glass;
        var right = sight.Aim.Cross(Vector3.Up).Normalized();
        var up = right.Cross(sight.Aim);
        float tan = Mathf.Tan(Mathf.DegToRad(RingDeg));
        float distance = sight.Distance(eye);
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var uv in new Vector2[] { new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 0f), new(1f, 1f), new(0f, 1f) })
        {
            var at = (uv - layers.Centre) / RingUv * tan;
            st.SetUV(uv);
            st.AddVertex((sight.Aim + (right * at.X) - (up * at.Y)) * distance);
        }

        _shader ??= ShaderTwins.Make(ShaderCode, "gunsight-reticle", "gunsight-reticle");
        var material = ShaderTwins.Follow(new ShaderMaterial(), _shader);
        material.RenderPriority = SceneBuilder.XrInteriorBlendPriority;
        material.SetShaderParameter("reticle_tex", layers.Reticle);
        material.SetShaderParameter("mark_tex", layers.Mark);
        material.SetShaderParameter("grad_u", look.GradU);
        material.SetShaderParameter("grad_v", look.GradV);
        material.SetShaderParameter("uv_origin", look.Origin);
        material.SetShaderParameter("plane_n", look.N);
        material.SetShaderParameter("plane_h", look.H);
        material.SetShaderParameter("aim", sight.Aim);
        return new MeshInstance3D
        {
            Name = "gunsight_reticle",
            Mesh = st.Commit(),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            SortingOffset = SortAfterGlassM,
        };
    }

    /// <summary>Enlarges each drawn glass of <paramref name="interior"/> that stands where the gamez put
    /// it (<paramref name="original"/>), by <see cref="Fit"/>. A glass a rig's table moved or a pack
    /// placed keeps its author's size. The seated eye stands <paramref name="seat"/> off the authored
    /// <paramref name="eye"/>, in the interior's units of <paramref name="metresPerUnit"/>.</summary>
    public static void FitStock(Node3D interior, IReadOnlyList<(ShaderMaterial Material, string TextureName)> materials,
        IReadOnlyList<Glass> original, Vector3 eye, Vector3 seat, float metresPerUnit)
    {
        foreach (var (instance, surface, glass) in DrawnSurfaces(interior, materials))
        {
            var box = Bounds(glass.Corners);
            if (!original.Any(g => Bounds(g.Corners) is var b && b.Position.DistanceTo(box.Position) < StockPlaceTol
                && b.End.DistanceTo(box.End) < StockPlaceTol))
            {
                continue;
            }

            var mesh = (ArrayMesh)instance.Mesh;
            var frame = NodeFrame.Under(instance, interior);
            float post = PostUnder(mesh, surface, frame, box);
            var (scale, drop) = Fit(glass, eye, seat, metresPerUnit, post);
            if (scale == 1f && drop == 0f)
            {
                continue;
            }

            var into = new ArrayMesh();
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (s != surface && post == 0f)
                {
                    CockpitTransplant.CopySurface(mesh, s, into);
                    continue;
                }

                // The post, the rest of a sight's own mesh, shortens under its glass. Its foot stays on the dash.
                bool own = s == surface;
                var arrays = mesh.SurfaceGetArrays(s);
                arrays[(int)Mesh.ArrayType.Vertex] = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Select(v => frame * v)
                    .Select(v => own ? Placed(v, box, scale, drop) : v with { Y = Mathf.Max(box.Position.Y - post, v.Y - drop) })
                    .Select(v => frame.AffineInverse() * v).ToArray();
                CockpitTransplant.CopySurface(mesh, s, into, arrays);
            }

            instance.Mesh = into;
        }
    }

    /// <summary>The scale about its foot and the drop, in the interior's units, that
    /// <paramref name="glass"/> needs. With them it holds the whole mark over the seated eye's box. The
    /// sight goes down its <paramref name="post"/> while the box below the eye is short, unless that
    /// costs the largest glass the box above. It goes past the post only as far as a low seat needs to
    /// see the mark whole, with the fade's own length to spare. Engine-free, so it unit-tests.</summary>
    public static (float Scale, float Drop) Fit(Glass glass, Vector3 eye, Vector3 seat, float metresPerUnit, float post)
    {
        var box = Bounds(glass.Corners);
        // What the mark's clearance leaves over full strength, in units, for a head moved from the seat.
        float Spare(float scale, float drop, Vector3 moved) =>
            Sight.For(glass with { Corners = glass.Corners.Select(c => Placed(c, box, scale, drop)).ToList() }, eye) is { } sight
                ? (sight.Margin(eye + seat + (moved / metresPerUnit), metresPerUnit) - FadeM) / metresPerUnit
                : 0f;

        for (int k = 0; ; k++)
        {
            float scale = Mathf.Min(1f + (k * GlassScaleStep), MaxGlassScale);
            float seen = Mathf.Max(0f, -Spare(scale, 0f, Vector3.Down * FadeM));
            float drop = Mathf.Max(seen, Mathf.Min(post, -Spare(scale, 0f, Vector3.Down * EyeBoxBelowM)));
            float above = Spare(scale, drop, Vector3.Up * EyeBoxM);
            float beside = Mathf.Min(Spare(scale, drop, Vector3.Left * EyeBoxM), Spare(scale, drop, Vector3.Right * EyeBoxM));
            if (scale >= MaxGlassScale || Mathf.Min(above, beside) >= 0f)
            {
                return (scale, Mathf.Max(seen, drop + Mathf.Min(above, 0f)));
            }
        }
    }

    /// <summary>Where <see cref="Fit"/> puts a point of a glass that filled <paramref name="glass"/>:
    /// scaled about the middle of its foot, then dropped.</summary>
    public static Vector3 Placed(Vector3 point, Aabb glass, float scale, float drop)
    {
        var foot = glass.Position + new Vector3(glass.Size.X * 0.5f, 0f, glass.Size.Z * 0.5f);
        return foot + ((point - foot) * scale) + (Vector3.Down * drop);
    }

    /// <summary>The smallest box holding <paramref name="points"/>.</summary>
    public static Aabb Bounds(IReadOnlyList<Vector3> points)
    {
        var box = new Aabb(points[0], Vector3.Zero);
        foreach (var point in points)
        {
            box = box.Expand(point);
        }

        return box;
    }

    /// <summary>The sight glass polygons of the interior rooted at <paramref name="interior"/>, read
    /// in that node's own frame (view down -Z). LOD levels the build skips are
    /// skipped here too.</summary>
    public static List<Glass> Find(GameZ gamez, GameZNode interior)
    {
        var found = new List<Glass>();
        foreach (int child in interior.Children)
        {
            Walk(gamez, child, Transform3D.Identity, found);
        }

        return found;
    }

    /// <summary>The sight glass as the build drew it under <paramref name="interior"/>, in its own frame.
    /// Each surface wearing a glass texture's material from <paramref name="materials"/> is one glass,
    /// its vertices the corners. So the glass is found where a rig's table moved it, riding a moved
    /// assembly, or as a model pack's texture-named surface. Only a flat surface with affine UVs reads
    /// right.</summary>
    public static List<Glass> Drawn(Node3D interior, IReadOnlyList<(ShaderMaterial Material, string TextureName)> materials) =>
        DrawnSurfaces(interior, materials).Select(d => d.Glass).ToList();

    /// <summary>Godot's straight-alpha <see cref="Image"/> of <paramref name="source"/> split into its
    /// glass and reticle layers, each with a box-filtered mip chain. Null when it holds no reticle,
    /// or no pixels.</summary>
    public static Layers? SplitTexture(ImageTexture source)
    {
        // A renderer that keeps no pixels (headless) hands back no picture to split.
        if (source.GetImage() is not { } image || image.IsEmpty())
        {
            return null;
        }

        if (image.IsCompressed())
        {
            image.Decompress();
        }

        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        int w = image.GetWidth();
        int h = image.GetHeight();
        var rgba = image.GetData();
        if (Split(rgba, w, h, out var glass, out var reticle, out _) == 0)
        {
            return null;
        }

        var mask = ReticleMask(rgba, w, h, out _);
        var mark = IndexMark(rgba, mask);
        var markRgba = new byte[rgba.Length];
        for (int i = 0; i < mark.Length; i++)
        {
            markRgba[(4 * i) + 0] = markRgba[(4 * i) + 3] = mark[i] ? (byte)255 : (byte)0;
        }

        return new Layers(Texture(glass!, w, h), Texture(reticle!, w, h), Texture(markRgba, w, h), Centre(mask, w, h));
    }

    // Each surface wearing a glass texture's material, listed first: FitStock replaces their meshes.
    private static List<(MeshInstance3D Instance, int Surface, Glass Glass)> DrawnSurfaces(Node3D interior,
        IReadOnlyList<(ShaderMaterial Material, string TextureName)> materials)
    {
        var names = GlassMaterials(materials);
        var found = new List<(MeshInstance3D, int, Glass)>();
        foreach (var instance in interior.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>())
        {
            if (instance.Mesh is not ArrayMesh mesh)
            {
                continue;
            }

            var frame = NodeFrame.Under(instance, interior);
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (instance.GetActiveMaterial(s) is not { } material || !names.TryGetValue(material.GetInstanceId(), out var name))
                {
                    continue;
                }

                var arrays = mesh.SurfaceGetArrays(s);
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                if (uvs.Length == vertices.Length)
                {
                    found.Add((instance, s, new Glass(vertices.Select(v => frame * v).ToList(), uvs, name)));
                }
            }
        }

        return found;
    }

    // How far a sight's own mesh reaches below its glass: the post it stands on. A mesh that reaches
    // past the glass's sides is the dash, and has none.
    private static float PostUnder(ArrayMesh mesh, int glassSurface, Transform3D frame, Aabb glass)
    {
        float post = 0f;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            if (s == glassSurface)
            {
                continue;
            }

            var box = Bounds(mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array().Select(v => frame * v).ToList());
            if (box.Position.X < glass.Position.X || box.End.X > glass.End.X)
            {
                return 0f;
            }

            post = Mathf.Max(post, glass.Position.Y - box.Position.Y);
        }

        return post;
    }

    // The overlay's shader. Its vertices are directions, so an eye's own place never enters and both
    // eyes see the mark on one line. The fade is Sight.Margin for the head's centre, one value for
    // the whole mark in both eyes. Premultiplied, the lines add with alpha 0 and the index mark
    // covers the scene, so it reads red.
    private static string ShaderCode() => $$"""
        shader_type spatial;
        render_mode skip_vertex_transform, blend_premul_alpha, unshaded, cull_disabled, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;
        {{ShaderText.XrInteriorGlobals}}
        uniform sampler2D reticle_tex : source_color, filter_linear_mipmap, repeat_disable;
        uniform sampler2D mark_tex : filter_linear_mipmap, repeat_disable;
        uniform vec3 grad_u;
        uniform vec3 grad_v;
        uniform vec2 uv_origin;
        uniform vec3 plane_n;
        uniform float plane_h;
        uniform vec3 aim = vec3(0.0, 0.0, -1.0);
        varying flat float v_fade;

        void vertex() {
            vec3 head = (inverse(MODEL_MATRIX) * vec4(0.5 * ({{ShaderText.XrEyeLeftGlobal}} + {{ShaderText.XrEyeRightGlobal}}), 1.0)).xyz;
            float ahead = (plane_h - dot(plane_n, head)) / dot(plane_n, aim);
            vec3 at = head + aim * ahead;
            vec2 pane = 1.0 / vec2(length(grad_u), length(grad_v));
            vec2 off = abs(vec2(dot(grad_u, at), dot(grad_v, at)) + uv_origin - vec2({{F(WindowCentre.X)}}, {{F(WindowCentre.Y)}})) * pane;
            vec2 left = vec2({{F(WindowHalf.X)}}, {{F(WindowHalf.Y)}}) * pane - off;
            float margin = min(min(left.x, left.y), (left.x + left.y - {{F(CornerLeg)}} * pane.y) * 0.70710678) - ahead * {{F(MarkTan)}};
            v_fade = ahead > 0.0 ? smoothstep(0.0, {{F(FadeM)}}, margin * length(MODEL_MATRIX[0].xyz)) : 0.0;
            VERTEX = mat3(VIEW_MATRIX) * (mat3(MODEL_MATRIX) * VERTEX) + EYE_OFFSET;
        }

        void fragment() {
            vec4 t = texture(reticle_tex, UV);
            float mark = min(1.0, texture(mark_tex, UV).r * {{F(LineGain)}});
            float cover = min(1.0, t.a * {{F(LineGain)}}) * v_fade;
            ALBEDO = cover * t.rgb * mix({{F(GraphicsMode.Enhanced ? EnhancedGain : 1f)}}, 1.0, mark);
            ALPHA = cover * mark;
        }
        """;

    private static string F(float value) => value.ToString("0.0#######", System.Globalization.CultureInfo.InvariantCulture);

    private static ImageTexture Texture(byte[] rgba, int width, int height)
    {
        var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba);
        image.GenerateMipmaps();
        return TextureUpload.Create(image);
    }

    private static void Walk(GameZ gamez, int index, Transform3D parent, List<Glass> found)
    {
        if (index < 0 || index >= gamez.Nodes.Count)
        {
            return;
        }

        var node = gamez.Nodes[index];
        if (node.Kind == "Lod" && node.LodRangeMin != 0f)
        {
            return;
        }

        var at = parent * (node.Local ?? Transform3D.Identity);
        if (node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count)
        {
            var mesh = gamez.Meshes[node.MeshIndex];
            foreach (var polygon in mesh.Polygons)
            {
                if (polygon.MaterialIndex < 0 || polygon.MaterialIndex >= gamez.Materials.Count
                    || gamez.Materials[polygon.MaterialIndex].TextureName is not { } name || !IsGlass(name)
                    || polygon.UvCoords is not { } uvs || uvs.Count != polygon.VertexIndices.Count)
                {
                    continue;
                }

                var corners = new List<Vector3>(polygon.VertexIndices.Count);
                foreach (int v in polygon.VertexIndices)
                {
                    corners.Add(at * mesh.Vertices[v]);
                }

                found.Add(new Glass(corners, uvs, name));
            }
        }

        foreach (int child in node.Children)
        {
            Walk(gamez, child, at, found);
        }
    }

    // For every texel, the nearest texel on one side of the mask, marked when fromMarked.
    // A breadth-first walk spreads out of that side, and a texel on that side names itself.
    private static int[] Nearest(bool[] mask, int width, int height, bool fromMarked)
    {
        var source = new int[mask.Length];
        Array.Fill(source, -1);
        var queue = new Queue<int>();
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i] == fromMarked)
            {
                source[i] = i;
                queue.Enqueue(i);
            }
        }

        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            foreach (int j in Neighbours(i % width, i / width, width, height))
            {
                if (source[j] < 0)
                {
                    source[j] = source[i];
                    queue.Enqueue(j);
                }
            }
        }

        return source;
    }

    private static IEnumerable<int> Neighbours(int x, int y, int width, int height)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int xx = x + dx;
                int yy = y + dy;
                if ((dx != 0 || dy != 0) && xx >= 0 && yy >= 0 && xx < width && yy < height)
                {
                    yield return (yy * width) + xx;
                }
            }
        }
    }

    private static void CopyColour(byte[] from, int source, byte[] to, int target)
    {
        if (source < 0)
        {
            return;
        }

        to[4 * target] = from[4 * source];
        to[(4 * target) + 1] = from[(4 * source) + 1];
        to[(4 * target) + 2] = from[(4 * source) + 2];
    }

    private static int Max(int[] values)
    {
        int max = 0;
        foreach (int v in values)
        {
            max = Math.Max(max, v);
        }

        return max;
    }

    private static float Sq(float v) => v * v;

    /// <summary>A glass polygon's plane, <c>N·p = H</c>, and its UVs over that plane,
    /// <c>uv = (GradU·p, GradV·p) + Origin</c>. Both are in the interior's own frame. Engine-free,
    /// so it unit-tests.</summary>
    public readonly record struct Look(Vector3 GradU, Vector3 GradV, Vector2 Origin, Vector3 N, float H)
    {
        /// <summary>The look of a flat polygon whose UVs are affine over it. It is fitted to the three
        /// corners spanning the largest triangle, so a strip's inner corners cannot skew it. Null
        /// when every corner is collinear or the plane passes through the eye.</summary>
        public static Look? For(IReadOnlyList<Vector3> corners, IReadOnlyList<Vector2> uvs)
        {
            int count = Math.Min(corners.Count, uvs.Count);
            if (count < 3)
            {
                return null;
            }

            (int A, int B, int C) best = (0, 1, 2);
            float area = -1f;
            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    for (int k = j + 1; k < count; k++)
                    {
                        float here = (corners[j] - corners[i]).Cross(corners[k] - corners[i]).LengthSquared();
                        (best, area) = here > area ? ((i, j, k), here) : (best, area);
                    }
                }
            }

            var e1 = corners[best.B] - corners[best.A];
            var e2 = corners[best.C] - corners[best.A];
            var n = e1.Cross(e2).Normalized();
            // The sign is fixed by the plane, not the corner order a welded or flipped mesh reads in.
            // The shader and the two-sided pane draw the same under either sign.
            n = n.Dot(corners[best.A]) < 0f ? -n : n;
            float det = e1.Dot(e2.Cross(n));
            float h = n.Dot(corners[best.A]);
            if (Mathf.Abs(det) < 1e-9f || Mathf.Abs(h) < 1e-6f)
            {
                return null;
            }

            // The UV gradient along the plane: matches both edges' UV steps, nothing along n.
            var step1 = uvs[best.B] - uvs[best.A];
            var step2 = uvs[best.C] - uvs[best.A];
            var gradU = ((step1.X * e2.Cross(n)) + (step2.X * n.Cross(e1))) / det;
            var gradV = ((step1.Y * e2.Cross(n)) + (step2.Y * n.Cross(e1))) / det;
            var origin = uvs[best.A] - new Vector2(gradU.Dot(corners[best.A]), gradV.Dot(corners[best.A]));
            return new Look(gradU, gradV, origin, n, h);
        }

        /// <summary>The UV at <paramref name="point"/>, a point on the plane.</summary>
        public Vector2 At(Vector3 point) => new Vector2(GradU.Dot(point), GradV.Dot(point)) + Origin;

        /// <summary>The point of the plane wearing <paramref name="uv"/>, <see cref="At"/>'s inverse.</summary>
        public Vector3 Point(Vector2 uv) =>
            new Basis(GradU, GradV, N).Inverse().Transposed() * new Vector3(uv.X - Origin.X, uv.Y - Origin.Y, H);
    }

    /// <summary>The mark as one glass shows it: the glass's <see cref="Look"/> and the direction the mark
    /// stands in, both in the interior's own frame. Engine-free, so it unit-tests.</summary>
    public readonly record struct Sight(Look Glass, Vector3 Aim)
    {
        /// <summary>The sight of <paramref name="glass"/>, whose authored eye is <paramref name="eye"/>.
        /// The mark stands on the guns' line, straight ahead. A pack's glass standing off that line
        /// keeps the direction its own cross shows the authored eye. Null for a degenerate glass.</summary>
        public static Sight? For(Glass glass, Vector3 eye)
        {
            if (Look.For(glass.Corners, glass.Uvs) is not { } look)
            {
                return null;
            }

            var guns = new Sight(look, Vector3.Forward);
            var uv = look.At(eye + (Vector3.Forward * guns.Distance(eye)));
            return guns.Distance(eye) > 0f && uv.X is >= 0f and <= 1f && uv.Y is >= 0f and <= 1f
                ? guns
                : new Sight(look, (look.Point(CrossUv) - eye).Normalized());
        }

        /// <summary>How far ahead along the aim the glass's plane stands from <paramref name="head"/>.</summary>
        public float Distance(Vector3 head) => (Glass.H - Glass.N.Dot(head)) / Glass.N.Dot(Aim);

        /// <summary>How far, in metres, the whole mark clears the glass's window for a head's centre at
        /// <paramref name="head"/>. Negative with a part of it outside. The mark shows from 0 and is
        /// at full strength from <see cref="FadeM"/>. The shader's own arithmetic.</summary>
        public float Margin(Vector3 head, float metresPerUnit)
        {
            float ahead = Distance(head);
            if (!(ahead > 0f))
            {
                return float.NegativeInfinity;
            }

            var pane = new Vector2(1f / Glass.GradU.Length(), 1f / Glass.GradV.Length());
            return (Clearance(Glass.At(head + (Aim * ahead)), pane) - (ahead * MarkTan)) * metresPerUnit;
        }

        /// <summary>How far <paramref name="uv"/> stands inside the clear window of a glass measuring
        /// <paramref name="pane"/>, in its units. Negative on the frame line and the sight body.</summary>
        internal static float Clearance(Vector2 uv, Vector2 pane)
        {
            var left = (WindowHalf - (uv - WindowCentre).Abs()) * pane;
            return Mathf.Min(Mathf.Min(left.X, left.Y), (left.X + left.Y - (CornerLeg * pane.Y)) * 0.70710678f);
        }
    }

    /// <summary>One sight glass polygon: its corners in the interior's frame, its UVs and the texture
    /// name it wears.</summary>
    public sealed record Glass(IReadOnlyList<Vector3> Corners, IReadOnlyList<Vector2> Uvs, string TextureName);

    /// <summary>A sight glass texture's two layers (<see cref="Split"/>), the index mark's texels in red
    /// (<see cref="IndexMark"/>) and the reticle's centre UV.</summary>
    public sealed record Layers(ImageTexture Glass, ImageTexture Reticle, ImageTexture Mark, Vector2 Centre);
}
