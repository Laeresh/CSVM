using CSVM.Mech3;
using Godot;

namespace CSVM.Effects;

/// <summary>What a plane or a torpedo throws up from the water under the enhanced presentation. It is spray and mist
/// (<see cref="GeneratedEffects.Splash"/>), and the foam they leave, which spreads and thins. One of <see cref="AirBlasts"/>'
/// pool, which starts and steps it. The foam is a box that paints the surface it finds in the depth picture, so it
/// lies on the waves.
/// ⚠ Never a <see cref="Decal"/>: on the wave ocean it also paints the water behind it, as an upright curtain.</summary>
internal sealed partial class WaterSplash : Node3D
{
    private const string FoamCode = """
        shader_type spatial;
        render_mode blend_mix, unshaded, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_atmosphere.gdshaderinc"

        uniform sampler2D foam : filter_linear_mipmap, repeat_disable;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        instance uniform float strength = 0.0;

        void fragment() {
            vec4 scene = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_texture, SCREEN_UV).r, 1.0);
            vec3 world = (INV_VIEW_MATRIX * vec4(scene.xyz / scene.w, 1.0)).xyz;
            vec3 at = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
            if (any(greaterThan(abs(at), vec3(0.5)))) {
                discard;
            }
            // The ocean's own foam colour, in the light the coasts' spray takes.
            vec3 white = vec3(0.6, 0.65, 0.68) * csky_world_light_at(CAMERA_POSITION_WORLD);
            ALBEDO = mix(white, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_amount(world, CAMERA_POSITION_WORLD));
            ALPHA = textureLod(foam, at.xz + 0.5, 0.0).a * strength * (1.0 - smoothstep(900.0, 1200.0, distance(world, CAMERA_POSITION_WORLD)));
        }
        """;

    // TUNE. The seconds the foam lies on the water, and its width at first and at last. Its box reaches the depth over and
    // under the water, for the waves.
    private const float FoamSeconds = 11f, FoamFirst = 14f, FoamLast = 44f, FoamDepth = 5f;

    private static readonly StringName Strength = "strength";
    private static Shader? _shader;

    private readonly Puffer[] _spray;
    private readonly MeshInstance3D _foam;
    private float _age = FoamSeconds;

    /// <summary>A splash of <paramref name="spray"/>, which its owner holds, and of the <paramref name="foam"/> picture.</summary>
    public WaterSplash(Puffer[] spray, Texture2D? foam)
    {
        Name = "water_splash";
        TopLevel = true;
        _spray = spray;
        var material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = FoamCode } };
        if (foam != null)
            material.SetShaderParameter("foam", foam);
        // Sorted behind the smoke and the spray that stand over it.
        _foam = new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, SortingOffset = -60f, Visible = false };
        AddChild(_foam);
    }

    /// <summary>Starts it on the water at <paramref name="at"/>, its foam turned by <paramref name="turn"/>.</summary>
    public void Start(Vector3 at, float turn)
    {
        foreach (var spray in _spray)
            spray.Burst(at);
        GlobalTransform = new Transform3D(new Basis(Vector3.Up, turn), at);
        _age = 0f;
        Step(0f);
    }

    /// <summary>Spreads the foam. It rushes out, slows, and thins as it goes.</summary>
    public void Step(float dt)
    {
        if (_age >= FoamSeconds)
            return;
        _age += dt;
        float left = Mathf.Max(0f, 1f - (_age / FoamSeconds));
        float wide = Mathf.Lerp(FoamFirst, FoamLast, 1f - (left * left * left));
        _foam.Visible = left > 0f;
        _foam.Scale = new Vector3(wide, FoamDepth * 2f, wide);
        _foam.SetInstanceShaderParameter(Strength, Mathf.Min(1f, _age * 4f) * left * 0.85f);
    }
}
