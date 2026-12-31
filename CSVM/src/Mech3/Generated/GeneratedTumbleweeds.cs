using System;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Tumbleweeds rolling downwind over a generated world's ground: <see cref="BiomeProfile.Tumbleweeds"/> of them in a square
/// about the camera, one MultiMesh of the model the profile names. They draw where a generated forest draws its models:
/// Rich vegetation on and a 3D Scenery word other than Off. Each rolls and hops along the ground cover's breeze.
/// It wraps to the square's far side, shrunk to nothing near the edge, so no wrap is seen. Render-side: moved
/// by the frame's time, with no body and no collider, outside the deterministic world.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedTumbleweeds.cs.
/// </summary>
public sealed partial class GeneratedTumbleweeds : Node3D
{
    /// <summary>The node's name under the world root.</summary>
    public const string NodeName = "generated_tumbleweeds";

    /// <summary>Metres from the camera to the square's edge, along x and z. TUNE.</summary>
    internal const float HalfBox = 120f;

    // Metres inside the square's edge over which a tumbleweed shrinks to nothing.
    private const float EdgeFade = 30f;

    // The ground cover's breeze (VegetationShaderText.LeanLines), x and z: the grass leans this way, so the tumbleweeds roll it.
    private static readonly Vector2 Downwind = new(0.9397f, 0.3420f);

    private static ModeShader? _shader;

    private readonly GeneratedWorld.Grid _grid;
    private readonly Weed[] _weeds;
    private readonly float _radius;
    private double _time;

    private GeneratedTumbleweeds(GeneratedWorld.Grid grid, VegetationModels.Model model)
    {
        _grid = grid;
        Name = NodeName;
        _radius = model.Mesh.GetAabb().Size.Y / 2f;
        _weeds = Weeds(grid.Seed, grid.Profile.Tumbleweeds.Count);
        var material = ShaderTwins.Follow(new ShaderMaterial(), _shader ??= ShaderTwins.Make(ShaderCode, "tumbleweed", "tumbleweed"));
        material.SetShaderParameter("albedo_tex", model.Albedo);
        material.SetShaderParameter("grade", model.Grade);
        Poses = new Transform3D[_weeds.Length];
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = model.Mesh, InstanceCount = _weeds.Length };
        AddChild(new MultiMeshInstance3D { Multimesh = Multimesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>The tumbleweeds' instances, one per <see cref="BiomeProfile.TumbleweedTune.Count"/>.</summary>
    public MultiMesh Multimesh { get; }

    /// <summary>Each instance's last transform, kept here since a headless renderer keeps none.</summary>
    internal Transform3D[] Poses { get; }

    /// <summary>The tumbleweeds over a generated world whose profile rolls any, else null. A missing model rolls none.</summary>
    public static GeneratedTumbleweeds? Create(GameZ gamez)
    {
        if (gamez.Generated() is not { Profile.Tumbleweeds: { Count: > 0 } t } grid)
            return null;
        if (VegetationModels.ForMean(t.Folder, t.Model, null) is { } model)
            return new GeneratedTumbleweeds(grid, model);
        Log.Warn("world", $"generated tumbleweeds: {t.Folder}/{t.Model} is missing, so none roll");
        return null;
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        // shortcut: follows the main viewport's camera alone. Split screen clears it for the panes' SubViewports, so none roll there; follow the panes if players ask.
        var camera = GetViewport().GetCamera3D();
        Visible = camera != null && VegetationQualitySetting.RichOn && VegetationModelsSetting.Forest.Word != VegetationModelsSetting.Off;
        if (Visible)
            Roll(GameClock.Current?.FrameDt ?? delta, new Vector2(camera!.GlobalPosition.X, camera.GlobalPosition.Z));
    }

    /// <summary>Where <paramref name="w"/> stands <paramref name="t"/> seconds in, seen from <paramref name="eye"/> (x, z).
    /// That is its ground point in the square about the eye, metres rolled, its hop and its size share. The share is 1
    /// inside and falls to 0 at the edge. A moving eye moves no tumbleweed except across the edge.</summary>
    internal static (Vector2 At, float Rolled, float Hop, float Shown) Place(Weed w, float t, Vector2 eye)
    {
        float rolled = w.Speed * t;
        var cross = new Vector2(-Downwind.Y, Downwind.X);
        var at = w.Start + (Downwind * rolled) + (cross * (w.Wander * MathF.Sin((rolled / w.WanderM) + w.Phase)));
        var rel = new Vector2(Wrap(at.X - eye.X), Wrap(at.Y - eye.Y));
        float inside = MathF.Min(HalfBox - MathF.Abs(rel.X), HalfBox - MathF.Abs(rel.Y));
        float hop = w.HopM * MathF.Abs(MathF.Sin((rolled / w.HopLength * MathF.PI) + w.Phase));
        return (eye + rel, rolled, hop, Mathf.SmoothStep(0f, EdgeFade, inside));
    }

    /// <summary><paramref name="count"/> tumbleweeds off <paramref name="seed"/>, each at its own start, pace and hop.</summary>
    internal static Weed[] Weeds(int seed, int count)
    {
        var rng = new Random(unchecked((seed * 7919) + 457));
        float Lerp(float a, float b) => a + ((b - a) * (float)rng.NextDouble());
        var weeds = new Weed[count];
        for (int i = 0; i < count; i++)
        {
            // TUNE. Pace in m/s, size on the model, hop length and height in metres, the sideways wander and its wavelength.
            weeds[i] = new Weed(new Vector2(Lerp(0f, 2f * HalfBox), Lerp(0f, 2f * HalfBox)), Lerp(2.5f, 6f), Lerp(0.7f, 1.4f),
                Lerp(3f, 7f), Lerp(0.2f, 0.8f), Lerp(1f, 4f), Lerp(15f, 40f), Lerp(0f, Mathf.Tau));
        }
        return weeds;
    }

    /// <summary>Moves every tumbleweed on by <paramref name="delta"/> seconds in the square about <paramref name="eye"/> (x, z).</summary>
    internal void Roll(double delta, Vector2 eye)
    {
        _time += delta;
        var axis = Vector3.Up.Cross(new Vector3(Downwind.X, 0f, Downwind.Y)).Normalized();
        for (int i = 0; i < _weeds.Length; i++)
        {
            var w = _weeds[i];
            var (at, rolled, hop, shown) = Place(w, (float)_time, eye);
            float ground = _grid.HeightAt(at.X, at.Y), size = w.Size * (ground < GeneratedWorld.DryAbove ? 0f : shown);
            var basis = new Basis(axis, rolled / (_radius * w.Size)) * new Basis(Vector3.Up, w.Phase);
            Poses[i] = new Transform3D(basis.Scaled(new Vector3(size, size, size)), new Vector3(at.X, ground + (_radius * size) + hop, at.Y));
            Multimesh.SetInstanceTransform(i, Poses[i]);
        }
    }

    // The vegetation models' sun and fog on a model turned and scaled by its instance. Blended, so the twig fringe and its
    // averaged mips read as a soft, see-through edge. The prepass keeps the solid twigs' depth, as Clutter's blended cards do.
    private static string ShaderCode() => $$"""
            shader_type spatial;
            render_mode unshaded, cull_disabled, shadows_disabled, blend_mix, depth_prepass_alpha;

            uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
            uniform vec3 grade = vec3(1.0);
            varying vec3 v_normal;

            #include "res://shaders/csky_atmosphere.gdshaderinc"{{VegetationBeams.Include}}
            const float csky_fog_on = 1.0;

            void vertex() {
                v_normal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
            }

            void fragment() {
                vec4 col = texture(albedo_tex, UV);
                ALBEDO = col.rgb * grade * csky_vegetation_light * csky_world_light_at(CAMERA_POSITION_WORLD);
            """ + VegetationModels.SunLitLines + VegetationBeams.Lines("col.rgb * grade") + VegetationShaderText.FogLines + """
                ALPHA = col.a;
            }
            """;

    // x into [-HalfBox, HalfBox).
    private static float Wrap(float x) => x - (2f * HalfBox * MathF.Floor((x + HalfBox) / (2f * HalfBox)));

    /// <summary>One tumbleweed: its start in the square's tiling, pace (m/s), size on the model and hop length and height (m).
    /// Then its sideways wander and wavelength (m), and the phase of its hop, wander and turn.</summary>
    internal readonly record struct Weed(Vector2 Start, float Speed, float Size, float HopLength, float HopM, float Wander, float WanderM, float Phase);
}
