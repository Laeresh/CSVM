using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>
/// The marks rounds leave on a zeppelin's hull: a tear in canvas, a hole in a solid part. A
/// remake-only rule, its sizes and brightness TUNE. Each struck part carries one capped
/// <see cref="MultiMesh"/> under its own node, so its marks fly, burn, fall and hide with it. A mark
/// is a box whose shader lays the shape on what the depth buffer holds there, along the drawn
/// curve and in no gap. It multiplies the lit picture, which lights and fogs it as the hull. ⚠ A
/// <see cref="Decal"/> cannot serve here: it reaches lit materials alone, which Original's hulls are not.
/// </summary>
public sealed partial class HullMarks : Node
{
    /// <summary>The most marks one part carries. The next one takes the place of its oldest.</summary>
    public const int MarksPerPart = 64;

    /// <summary>TUNE: the most parts that carry marks, over every hull, room for the gas bags and engines of two of the largest (27 on
    /// Imperial). The next one takes the marks of a hidden part, else of the part struck longest ago.</summary>
    public const int MaxParts = 64;

    // A gun round's half length on canvas and half width on a solid part, metres, and the factor of an explosive or a cannonball.
    private const float TearHalf = 1.3f;
    private const float HoleHalf = 0.45f;
    private const float ShellScale = 3f;
    private const float TearWidth = 0.5f; // of its length

    // How far off the contact a mark still finds its surface, metres outward and inward (docs/org/weaponImpact.md
    // "A zeppelin's hull in CSVM"). An eye nearer the skin than the outward reach sees no mark.
    private const float CanvasOut = 6f;
    private const float CanvasIn = 2f;
    private const float SolidOut = 2f;
    private const float SolidIn = 1.5f;
    private const float BendIn = 0.7f; // of the mark's half length

    // A hit this far inside a standing mark, in its half lengths, widens that mark instead, at most this often.
    private const float MergeReach = 0.45f;
    private const float MergeGrowth = 1.15f;
    private const int MergeMost = 4;

    // Nearer than a logo laid over the same canvas and further than any smoke before it (Godot sorts blends by box centre).
    private const float SortNearer = 0.5f;

    // The box stands clear of a mark's own reach at the part's edge, so the sort centre stays the part's.
    private const float BoxGrowth = 12f;

    private static readonly string ShaderCode = """
        shader_type spatial;
        render_mode blend_mul, unshaded, cull_back, depth_draw_never, shadows_disabled, fog_disabled;
        INSTANCE_UNIFORMS
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        VEIL_DECL
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        varying flat vec3 v_at;
        varying flat vec3 v_x;
        varying flat vec3 v_y;
        varying flat vec3 v_z;
        varying flat vec3 v_half;
        varying flat vec2 v_look; // x = 1 on a solid part, y = the mark's own seed

        void vertex() {
            v_half = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
            v_at = (MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
            v_x = normalize(MODELVIEW_MATRIX[0].xyz);
            v_y = normalize(MODELVIEW_MATRIX[1].xyz);
            v_z = normalize(MODELVIEW_MATRIX[2].xyz);
            v_look = INSTANCE_CUSTOM.xy;
            // Room for the filter below, which spreads a far mark over its whole pixel.
            float pixel = 2.0 * max(-v_at.z, 0.0) / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
            VERTEX.xy *= 1.0 + 1.5 * pixel / v_half.xy;
            VEIL_SET
        }

        // Whole numbers: a sine hash of i + 1.0 is not the next cell's own to the last bit, and the noise would step there.
        float hash1(int n) {
            uint h = uint(n) * 1664525u + 1013904223u;
            h = (h ^ (h >> 16u)) * 2246822519u;
            h = (h ^ (h >> 13u)) * 3266489917u;
            return float(h >> 8u) / 16777215.0;
        }

        float wob(float x) {
            int i = int(floor(x));
            float f = fract(x);
            return mix(hash1(i), hash1(i + 1), f * f * (3.0 - 2.0 * f));
        }

        // The share of a pixel `wide` metres across that a band of half width `reach` covers, `off` metres from its middle.
        float band(float off, float reach, float wide) {
            return clamp((reach + 0.5 * wide - abs(off)) / wide, 0.0, 1.0) * min(1.0, 2.0 * reach / wide);
        }

        // A slit with a wandering middle and a frayed edge, one lip turned out to the light and one in shade.
        float tear(vec2 at, vec2 wide, float seed) {
            float run = at.x / v_half.x;
            float taper = sqrt(max(1.0 - run * run, 0.0));
            float off = at.y - (wob(run * 2.5 + seed * 57.0) - 0.5) * 0.5 * v_half.y;
            float fray = (wob(at.x * 9.0 + sign(off) * 31.0 + seed * 13.0) - 0.5) * 0.16 * v_half.y;
            float reach = max(0.42 * v_half.y * taper * (0.5 + 0.5 * wob(run * 5.0 + seed * 91.0)) + fray * taper, 0.0);
            float lip = 0.34 * v_half.y * taper * (0.3 + 0.7 * wob(run * 4.0 + sign(off) * 17.0 + seed * 33.0));
            float opened = band(off, reach, wide.y);
            float lips = max(band(off, reach + lip, wide.y) - opened, 0.0);
            float inside = mix(0.04, 0.20, smoothstep(-reach, max(reach, 1e-3), off));
            return 1.0 + lips * (off > 0.0 ? 0.35 : -0.40) + opened * (inside - 1.0);
        }

        // A ragged hole in a ring of bare metal, with scorched paint round it.
        float hole(vec2 at, vec2 wide, float seed) {
            float r = length(at);
            vec2 away = at / max(r, 1e-4);
            float ragged = 0.35 * (wob(20.0 + 2.5 * away.x + seed * 40.0) + wob(50.0 + 2.5 * away.y + seed * 70.0) - 1.0)
                + 0.16 * (wob(90.0 + 8.0 * away.x + seed * 11.0) + wob(130.0 + 8.0 * away.y + seed * 23.0) - 1.0);
            float reach = 0.42 * v_half.x * (1.0 + ragged);
            float pixel = max(wide.x, wide.y);
            float opened = band(r, reach, pixel);
            float ring = max(band(r, reach * 1.4, pixel) - opened, 0.0);
            float scorch = 0.40 * smoothstep(v_half.x, reach, r);
            return (1.0 - scorch * (1.0 - ring)) * (1.0 + 0.55 * ring) * (1.0 - 0.94 * opened);
        }

        void fragment() {
            float raw = texture(depth_texture, SCREEN_UV).r;
            vec4 unprojected = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
            vec3 p = unprojected.xyz / unprojected.w;
            vec3 from = p - v_at;
            vec3 at = vec3(dot(from, v_x), dot(from, v_y), dot(from, v_z));
            vec3 across = cross(dFdx(p), dFdy(p));
            across *= (dot(across, p) > 0.0 ? -1.0 : 1.0) / max(length(across), 1e-20);
            float pixel = 2.0 * abs(p.z) / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
            vec2 wide = clamp(abs(dFdx(at.xy)) + abs(dFdy(at.xy)), vec2(0.5 * pixel), vec2(6.0 * pixel));
            // A surface past the box or turned away from the hit is another part's, or this one's far side.
            float shown = step(abs(at.z), v_half.z) * smoothstep(0.1, 0.3, dot(across, v_z)) * csky_opacity * v_veil;
            vec3 world = (INV_VIEW_MATRIX * vec4(p, 1.0)).xyz;
            shown *= 1.0 - csky_fog_amount(world, CAMERA_POSITION_WORLD);
            float mark = v_look.x > 0.5 ? hole(at.xy, wide, v_look.y) : tear(at.xy, wide, v_look.y);
            ALBEDO = vec3(mix(1.0, mark, shown));
            // Last: a discard leaves the derivatives above undefined (Utils.ShaderOrder).
            if (raw <= 0.0) {
                discard;
            }
        }
        """.Replace("INSTANCE_UNIFORMS", ShaderText.InstanceUniformsInclude)
        .Replace("VEIL_DECL", MultiMeshEmitterRenderer.VeilDecl)
        .Replace("VEIL_SET", MultiMeshEmitterRenderer.VeilSet);

    private readonly List<Patch> _patches = new();
    private readonly ShaderMaterial _material;
    private readonly BoxMesh _box = new() { Size = Vector3.One * 2f };

    private int _strikes;

    /// <summary>A field with no marks. It builds the first part's draw list at once, so the engine
    /// compiles the shader with the world and not at the first hit.</summary>
    public HullMarks()
    {
        Name = "hull_marks";
        _material = new ShaderMaterial { Shader = ShaderTwins.Pooled(ShaderCode, "hull-marks"), RenderPriority = MultiMeshEmitterRenderer.DrawPriority };
        AddChild(NewPatch().Draw);
        SetProcess(false);
    }

    /// <summary>Each part that carries marks, how many, and whether they show, for a suite.</summary>
    internal IEnumerable<(Node3D Part, int Count, bool Shown)> Marked => _patches.Where(p => p.Part != null && IsInstanceValid(p.Draw))
        .Select(p => (p.Part!, p.Count, p.Draw.IsVisibleInTree()));

    /// <summary>Marks a hit on <paramref name="part"/> at a world point of it with the struck surface's
    /// <paramref name="normal"/>: a tear on <paramref name="canvas"/>, else a hole. A <paramref name="shell"/> (every
    /// round that is no gun's) leaves a larger one. A hit inside a standing mark widens it.</summary>
    public void Strike(Node3D part, Vector3 at, Vector3 normal, bool canvas, bool shell)
    {
        var patch = _patches.Find(p => p.Part == part) ?? Take(part);
        patch.Struck = ++_strikes;
        var marks = patch.Draw.Multimesh;
        var toPart = part.GlobalTransform.AffineInverse();
        var here = toPart * at;
        float half = (canvas ? TearHalf : HoleHalf) * (shell ? ShellScale : 1f);
        float reach = half * MergeReach * toPart.Basis.X.Length();
        for (int i = 0; i < patch.Count; i++)
        {
            ref var old = ref patch.Marks[i];
            if (old.Merged >= MergeMost || old.Canvas != canvas || old.At.DistanceSquaredTo(here) > reach * reach)
                continue;
            old.Merged++;
            old.Pose.Basis = new Basis(old.Pose.Basis.X * MergeGrowth, old.Pose.Basis.Y * MergeGrowth, old.Pose.Basis.Z);
            marks.SetInstanceTransform(i, old.Pose);
            return;
        }

        // The seed is the place on the part, so every machine that draws the hit draws one shape.
        float seed = Mathf.PosMod((here.X * 0.37f) + (here.Y * 0.71f) + (here.Z * 0.53f), 1f);
        half *= 0.8f + (0.4f * seed);

        // Canvas tears along its weave, fore and aft or round the girth, and never quite straight.
        var z = normal.Normalized();
        var level = Vector3.Up.Cross(z);
        level = level.LengthSquared() > 1e-4f ? level.Normalized() : part.GlobalBasis.Z.Normalized();
        var x = level.Rotated(z, (seed < 0.6f ? 0f : Mathf.Pi / 2f) + ((Mathf.PosMod(seed * 7f, 1f) - 0.5f) * 0.9f));
        var (above, below) = canvas ? (CanvasOut, CanvasIn + (BendIn * half)) : (SolidOut, SolidIn);
        var pose = new Transform3D(new Basis(x * half, z.Cross(x) * (half * (canvas ? TearWidth : 1f)), z * ((above + below) / 2f)), at + (z * ((above - below) / 2f)));
        int slot = patch.Next;
        patch.Next = (slot + 1) % MarksPerPart;
        patch.Marks[slot] = new Mark { Pose = toPart * pose, At = here, Canvas = canvas };
        marks.SetInstanceTransform(slot, patch.Marks[slot].Pose);
        marks.SetInstanceCustomData(slot, new Color(canvas ? 0f : 1f, seed, 0f));
        if (slot == patch.Count)
            marks.VisibleInstanceCount = ++patch.Count;
        SetProcess(true);
    }

    /// <summary>Keeps the marks' place among the blended draws, which the volumetric slab moves.</summary>
    public override void _Process(double delta)
    {
        if (_material.RenderPriority != MultiMeshEmitterRenderer.DrawPriority)
            _material.RenderPriority = MultiMeshEmitterRenderer.DrawPriority;
    }

    /// <summary>Takes the marks off every part that still stands.</summary>
    public override void _ExitTree()
    {
        foreach (var patch in _patches)
        {
            if (IsInstanceValid(patch.Draw))
                patch.Draw.QueueFree();
        }

        _patches.Clear();
    }

    // The box the part's own mesh sorts and culls by, in the part's frame.
    private static Aabb BoxOf(Node3D part)
    {
        for (int i = 0; i < part.GetChildCount(); i++)
        {
            if (part.GetChild(i) is MeshInstance3D { Mesh: { } mesh } drawn)
                return drawn.Transform * (drawn.CustomAabb.HasVolume() ? drawn.CustomAabb : mesh.GetAabb());
        }

        return new Aabb(Vector3.Zero, Vector3.Zero);
    }

    // A draw list for a part that has none: an unused or a new one. At the cap, a hidden part's or the one struck longest ago.
    // A freed part took its own list with it.
    private Patch Take(Node3D part)
    {
        _patches.RemoveAll(p => !IsInstanceValid(p.Draw));
        Patch? taken = null;
        foreach (var patch in _patches)
        {
            if (patch.Part == null || (_patches.Count >= MaxParts && (taken == null || Rank(patch) < Rank(taken))))
                taken = patch;
            if (patch.Part == null)
                break;
        }

        taken ??= NewPatch();
        var draw = taken.Draw;
        draw.GetParent()?.RemoveChild(draw);
        draw.Multimesh.VisibleInstanceCount = 0;
        (taken.Part, taken.Count, taken.Next) = (part, 0, 0);
        draw.SetInstanceShaderParameter(SceneBuilder.OpacityParam, 1f);
        draw.CustomAabb = BoxOf(part).Grow(BoxGrowth);
        part.AddChild(draw);
        return taken;

        static int Rank(Patch patch) => patch.Draw.IsVisibleInTree() ? patch.Struck : 0;
    }

    private Patch NewPatch()
    {
        var patch = new Patch(new MultiMeshInstance3D
        {
            Name = "hull_marks",
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = _box, InstanceCount = MarksPerPart, VisibleInstanceCount = 0 },
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            SortingOffset = SortNearer,
        });
        _patches.Add(patch);
        return patch;
    }

    private struct Mark
    {
        public Transform3D Pose; // in the part's frame, its columns the box's half extents
        public Vector3 At;       // the contact, in the part's frame
        public bool Canvas;
        public int Merged;
    }

    // One part's draw list.
    private sealed class Patch
    {
        public readonly Mark[] Marks = new Mark[MarksPerPart];
        public readonly MultiMeshInstance3D Draw;
        public Node3D? Part; // null before any hit
        public int Count;
        public int Next;
        public int Struck; // the strike count at its last hit

        public Patch(MultiMeshInstance3D draw) => Draw = draw;
    }
}
