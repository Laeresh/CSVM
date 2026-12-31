using System;
using System.Collections.Generic;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>
/// The Enhanced cloud shadows' one owner: a node under the world root that writes the
/// <c>csky_cloud_shadow*</c> globals <c>csky_cloud_shadow.gdshaderinc</c> declares. Every arm that
/// scales its sun by <c>csky_terrain_sun</c> reads them: ground, water, buildings, vegetation. One
/// global moves every pane at once, and an aircraft too, up to the mission's cloud band. The pattern drifts on the shader clock
/// (<see cref="CloudShadowPattern"/>). It draws only under Enhanced, with the Cloud Shadows word on,
/// in a cloudy mission, outside a night zone. Leaving the tree puts the off state back.
/// </summary>
internal sealed partial class CloudShadow : Node
{
    /// <summary>The volumetric clouds' bubbles (csky_volumetric_clouds.gdshaderinc), one global
    /// each, since a global takes no array.</summary>
    public static readonly StringName[] BubbleParams =
        { "csky_pc_bubble0", "csky_pc_bubble1", "csky_pc_bubble2", "csky_pc_bubble3" };

    // The volumetric clouds' globals, written by VolumetricClouds.PublishGround. RegisterGlobals declares
    // them, except FogParam, which the launcher declares beside the distance fog.
    public static readonly StringName GroundParam = "csky_pc_ground";
    public static readonly StringName GroundSunParam = "csky_pc_ground_sun";
    public static readonly StringName HeadsShapeParam = "csky_pc_heads_shape";
    public static readonly StringName HeadsLayerParam = "csky_pc_heads_layer";
    public static readonly StringName HeadsDensityParam = "csky_pc_heads_density";
    public static readonly StringName VeilParam = "csky_pc_veil";
    public static readonly StringName PwParam = "csky_pc_pw";
    public static readonly StringName PwDeckParam = "csky_pc_pw_deck";
    public static readonly StringName ShapeTexParam = "csky_pc_shape_tex";
    public static readonly StringName WarpLatticeParam = "csky_pc_warp_lat";
    public static readonly StringName TopsLatticeParam = "csky_pc_tops_lat";
    public static readonly StringName FogParam = "csky_pc_fog";

    // The march's per-pixel trace for the sprites over the slab (MultiMeshEmitterRenderer.SlabTraceDecl).
    // Two fixed targets hold it: the temporal resolve's pair, or the reduced march twice. No frame re-points them.
    // Then the traced eye with the trace's U scale, the back axis with the target read, and the lens.
    public static readonly StringName TraceAParam = "csky_pc_trace_a";
    public static readonly StringName TraceBParam = "csky_pc_trace_b";
    public static readonly StringName TraceEyeParam = "csky_pc_trace_eye";
    public static readonly StringName TraceBackParam = "csky_pc_trace_back";
    public static readonly StringName TraceLensParam = "csky_pc_trace_lens";

    // The reduced march's target, whose right half holds the light shafts' quarters, and the shafts' gain,
    // reach and the share of the target they fill.
    public static readonly StringName MarchParam = "csky_pc_march";
    public static readonly StringName TraceShaftParam = "csky_pc_trace_shaft";

    // The slab's light and fog as its uniforms stand. First the ambient's top colour and fog share, then the
    // sun's colour and gain, then the ambient gain, haze_near_m, far_m and cloud_fog.
    public static readonly StringName TraceAmbParam = "csky_pc_trace_amb";
    public static readonly StringName TraceSunParam = "csky_pc_trace_sun";
    public static readonly StringName TraceLookParam = "csky_pc_trace_look";

    // The globals the include declares: offset X/Z, one over the cell, darkness; the edge band; the
    // lab's tint; and the ambient share.
    private static readonly StringName Param = "csky_cloud_shadow";
    private static readonly StringName EdgeParam = "csky_cloud_shadow_edge";
    private static readonly StringName TintParam = "csky_cloud_shadow_tint";
    private static readonly StringName AmbientParam = "csky_cloud_shadow_ambient";
    private static readonly StringName BandParam = "csky_cloud_shadow_band";

    private static bool _registered;
    private static ImageTexture? _noTrace;
    private static Vector2 _publishedEdge;
    private static Vector3 _publishedTint;
    private static float _publishedAmbient;
    private static Vector2 _publishedBand;

    private readonly bool _cloudy;
    private readonly Vector2 _band;
    private readonly string _chapter;
    private CloudShadowChapters _chapters;
    private bool _night;
    private Vector2 _drift;

    // Added to the drift's own offset, so a drift change mid-session moves on from where the pattern stands.
    private double _shiftX, _shiftZ;

    private CloudShadow(Vector2 authored, CloudShadowPattern.DriftSource source, bool cloudy, bool night,
        CloudShadowChapters chapters, string chapter, Vector2 band)
    {
        Name = "CloudShadow";
        _band = band;
        Authored = authored;
        Source = source;
        _cloudy = cloudy;
        _night = night;
        _chapters = chapters;
        _chapter = chapter;
        CloudsLayer = VolumetricCloudsSetting.Enabled;
        Tune = Saved;
        _drift = Tune.Drift(authored);
    }

    /// <summary>Gets what <see cref="TraceAParam"/>, <see cref="TraceBParam"/> and <see cref="MarchParam"/> hold with no trace published: one texel, never read
    /// while the eye global's U scale is zero.</summary>
    public static ImageTexture NoTrace => _noTrace ??= TextureUpload.Create(1, 1, Image.Format.Rgba8, new byte[] { 0, 0, 255, 255 });

    /// <summary>The node whose state the globals carry, null while the off state stands.</summary>
    public static CloudShadow? Live { get; private set; }

    /// <summary>The value the main global holds with nothing drawn: a darkness of 0 at the default cell.</summary>
    public static Vector4 OffValue => new(0f, 0f, 1f / CloudShadowPattern.PatternSize, 0f);

    /// <summary>The main global's last written value. A mirror, since the renderer refuses to read a
    /// global back outside the editor; it is what a suite asserts by.</summary>
    public static Vector4 Published { get; private set; } = OffValue;

    /// <summary>The pattern's drift in metres per second along X and Z. Setting it keeps the pattern
    /// where it stands and moves it on at the new rate.</summary>
    public Vector2 Drift
    {
        get => _drift;
        set
        {
            double t = ShaderTime.Unwrapped;
            _shiftX += (value.X - _drift.X) * t;
            _shiftZ += (value.Y - _drift.Y) * t;
            _drift = value;
        }
    }

    /// <summary>The tunes this session draws: the chapter's in the standing layer, until the cloud lab edits them.</summary>
    public CloudShadowPattern.Tune Tune { get; set; } = CloudShadowPattern.Tune.Default;

    /// <summary>The flown weather kind's cloud cover (<c>WeatherState.Overlay.Cover</c>), laid over the tune's coverage as it
    /// is published. The cloud lab still edits and saves the sky's own, which 1 keeps.</summary>
    public float Cover { get; set; } = 1f;

    /// <summary>The share of the sun reaching the first eye through a sandstorm's dust. The shadows' darkness is published
    /// times it, since inside the murk little sun is left to shade. 1 everywhere else.</summary>
    public float SunShare { get; set; } = 1f;

    /// <summary>The cloud lab's tint, the light added under a shadow's core. Black adds nothing.</summary>
    public Vector3 Tint { get; set; }

    /// <summary>Where <see cref="Drift"/> came from.</summary>
    public CloudShadowPattern.DriftSource Source { get; }

    /// <summary>The mission's own drift, before a saved speed or heading turns it.</summary>
    public Vector2 Authored { get; }

    /// <summary>Whether the chapter's tune stands in its clouds layer (<see cref="CloudShadowChapters.CloudsLayer"/>),
    /// as it does while the volumetric clouds stand on.</summary>
    public bool CloudsLayer { get; private set; }

    /// <summary>The chapter's saved tune in the standing layer.</summary>
    public CloudShadowPattern.Tune Saved => _chapters.For(_chapter, CloudsLayer);

    /// <summary>The chapter's saved volumetric look options, empty with none.</summary>
    public IReadOnlyDictionary<string, float> SavedLook => _chapters.Look(_chapter);

    /// <summary>The chapter's world structures the volumetric clouds leave a bubble round, empty with none.</summary>
    public IReadOnlyList<string> SavedBubbles => _chapters.Bubbles(_chapter);

    /// <summary>Whether the tuned pattern stays written, at no darkness, while no shadow draws. The volumetric clouds
    /// read their coverage from it. Set over a sky naming its own cloud layer, which must stay scattered.</summary>
    public bool PatternStands { get; set; }

    /// <summary>Whether the shadows draw now: Enhanced, the word on, a cloudy mission, a day zone.</summary>
    public bool Draws => GraphicsMode.Enhanced && CloudShadowSetting.Enabled && _cloudy && !_night;

    /// <summary>Declares the globals with the off state. Must run before the first shader that reads
    /// them is built, beside <see cref="TerrainShadow.RegisterGlobals"/>.</summary>
    public static void RegisterGlobals()
    {
        RenderingServer.GlobalShaderParameterAdd(Param, RenderingServer.GlobalShaderParameterType.Vec4, OffValue);
        RenderingServer.GlobalShaderParameterAdd(EdgeParam, RenderingServer.GlobalShaderParameterType.Vec2, CloudShadowPattern.Edge);
        RenderingServer.GlobalShaderParameterAdd(TintParam, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd(AmbientParam, RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd(BandParam, RenderingServer.GlobalShaderParameterType.Vec2, Vector2.Zero);
        // The volumetric clouds' ground shadow (VolumetricClouds.PublishGround); a zero deck share leaves it off.
        RenderingServer.GlobalShaderParameterAdd(GroundParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(GroundSunParam, RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 1f, 0f, 0f));
        RenderingServer.GlobalShaderParameterAdd(HeadsShapeParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(HeadsLayerParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(HeadsDensityParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(VeilParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        // The slab's baked-noise density for its ground shadow and veil, and the noise it reads.
        RenderingServer.GlobalShaderParameterAdd(PwParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(PwDeckParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(ShapeTexParam, RenderingServer.GlobalShaderParameterType.Sampler3D, default);
        RenderingServer.GlobalShaderParameterAdd(WarpLatticeParam, RenderingServer.GlobalShaderParameterType.Sampler3D, default);
        RenderingServer.GlobalShaderParameterAdd(TopsLatticeParam, RenderingServer.GlobalShaderParameterType.Sampler2D, default);
        foreach (var bubble in BubbleParams)
            RenderingServer.GlobalShaderParameterAdd(bubble, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(TraceAParam, RenderingServer.GlobalShaderParameterType.Sampler2D, NoTrace);
        RenderingServer.GlobalShaderParameterAdd(TraceBParam, RenderingServer.GlobalShaderParameterType.Sampler2D, NoTrace);
        RenderingServer.GlobalShaderParameterAdd(TraceEyeParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(TraceBackParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(TraceLensParam, RenderingServer.GlobalShaderParameterType.Vec2, Vector2.One);
        RenderingServer.GlobalShaderParameterAdd(TraceAmbParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(TraceSunParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(TraceLookParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(MarchParam, RenderingServer.GlobalShaderParameterType.Sampler2D, NoTrace);
        RenderingServer.GlobalShaderParameterAdd(TraceShaftParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        _registered = true;
        Published = OffValue;
        _publishedEdge = CloudShadowPattern.Edge;
        _publishedTint = Vector3.Zero;
        _publishedAmbient = 0f;
        _publishedBand = Vector2.Zero;
    }

    /// <summary>Puts the off state back, so every sun term reads exactly 1 for the clouds.</summary>
    public static void Withdraw()
    {
        Live = null;
        Write(OffValue, CloudShadowPattern.Edge, Vector3.Zero, 0f, Vector2.Zero);
    }

    /// <summary>The shadows for a mission drifting at <paramref name="authored"/>, drawn while
    /// <paramref name="cloudy"/> and the zone is not <paramref name="night"/>. The tune is
    /// <paramref name="chapters"/>' entry for <paramref name="chapter"/> in the standing layer, else the constants.
    /// <paramref name="band"/> is the mission's cloud band (bottom, top), zero with none.</summary>
    public static CloudShadow Create(Vector2 authored, CloudShadowPattern.DriftSource source, bool cloudy, bool night,
        CloudShadowChapters? chapters = null, string chapter = "", Vector2 band = default) =>
        new(authored, source, cloudy, night, chapters ?? new CloudShadowChapters(), chapter, band);

    /// <summary>The drift of <paramref name="dome"/>'s scrolling surfaces (<see cref="CloudShadowPattern.CeilingDrift"/>),
    /// their ceiling put at <paramref name="altitude"/>, or null where none scrolls. The arrays come
    /// through <paramref name="scene"/>, the builder that drew the dome.</summary>
    public static Vector2? CeilingDriftOf(Node3D dome, SceneBuilder scene, float altitude)
    {
        var corners = new List<Vector3>();
        var uvs = new List<Vector2>();
        var scroll = Vector2.Zero;
        Collect(dome, dome, scene, corners, uvs, ref scroll);
        return corners.Count == 0 ? null : CloudShadowPattern.CeilingDrift(corners, uvs, scroll, altitude);
    }

    /// <summary>The offset the pattern is read at now, in metres along X and Z. It wraps at the tuned
    /// lattice's period, so the repeat is seamless at any size.</summary>
    public Vector2 Offset() =>
        CloudShadowPattern.Offset(_drift, ShaderTime.Unwrapped, Tune.Clamped().PatternSize, _shiftX, _shiftZ);

    /// <summary>Takes a zone apply's day or night, written at once.</summary>
    public void FollowZone(bool night)
    {
        _night = night;
        if (Live == this)
            Publish();
    }

    /// <summary>Takes the layer the Volumetric Clouds word names: the chapter's saved tune and drift in
    /// it, any live edit dropped. Returns whether the layer moved; a standing one moves nothing.</summary>
    public bool FollowLayer()
    {
        if (CloudsLayer == VolumetricCloudsSetting.Enabled)
            return false;
        CloudsLayer = VolumetricCloudsSetting.Enabled;
        Tune = Saved;
        Drift = Tune.Drift(Authored);
        Log.Info("world", $"cloud shadows: the {(CloudsLayer ? "clouds layer" : "base tune")} stands, {Tune.Describe()}");
        return true;
    }

    /// <summary>Reads the tunes from <paramref name="chapters"/> from now on, as after a lab's Save.</summary>
    public void Reload(CloudShadowChapters chapters) => _chapters = chapters;

    public override void _EnterTree()
    {
        Live = this;
        Publish();
    }

    public override void _ExitTree()
    {
        if (Live == this)
            Withdraw();
    }

    // The words, the graphics mode and the clock are read every frame. An Options apply, a lab toggle or
    // a mode switch reaches the globals with no hook, and a halted clock holds the pattern still.
    public override void _Process(double delta)
    {
        FollowLayer();
        Publish();
    }

    // The dome-frame triangles and UVs of every surface under `node` whose material scrolls. The
    // scroll is one model's rate, so the last surface's stands for all.
    private static void Collect(Node node, Node3D dome, SceneBuilder scene, List<Vector3> corners, List<Vector2> uvs,
        ref Vector2 scroll)
    {
        if (node is MeshInstance3D { Mesh: ArrayMesh mesh } mi)
        {
            var xf = DomeLocal(mi, dome);
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (mi.GetActiveMaterial(s) is not ShaderMaterial material
                    || material.GetShaderParameter("scroll_rate") is not { VariantType: Variant.Type.Vector2 } rate
                    || rate.AsVector2() == Vector2.Zero)
                {
                    continue;
                }
                var arrays = scene.SurfaceArrays(mesh, s);
                if (arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil)
                    continue;
                scroll = rate.AsVector2();
                var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var ix = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                    ? Array.Empty<int>() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                int count = ix.Length > 0 ? ix.Length : v.Length;
                for (int i = 0; i < count; i++)
                {
                    int at = ix.Length > 0 ? ix[i] : i;
                    corners.Add(xf * v[at]);
                    uvs.Add(uv[at]);
                }
            }
        }
        foreach (var child in node.GetChildren())
            Collect(child, dome, scene, corners, uvs, ref scroll);
    }

    // The node's transform in the dome's own frame, the dome's scale left out (it cancels).
    private static Transform3D DomeLocal(Node3D node, Node3D dome)
    {
        var xf = Transform3D.Identity;
        for (Node? n = node; n != null && n != dome; n = n.GetParent())
        {
            if (n is Node3D n3)
                xf = n3.Transform * xf;
        }
        return xf;
    }

    private static void Write(Vector4 value, Vector2 edge, Vector3 tint, float ambient, Vector2 band)
    {
        if (!_registered)
            return;
        if (band != _publishedBand)
        {
            _publishedBand = band;
            RenderingServer.GlobalShaderParameterSet(BandParam, band);
        }
        if (edge != _publishedEdge)
        {
            _publishedEdge = edge;
            RenderingServer.GlobalShaderParameterSet(EdgeParam, edge);
        }
        if (tint != _publishedTint)
        {
            _publishedTint = tint;
            RenderingServer.GlobalShaderParameterSet(TintParam, tint);
        }
        if (ambient != _publishedAmbient)
        {
            _publishedAmbient = ambient;
            RenderingServer.GlobalShaderParameterSet(AmbientParam, ambient);
        }
        if (value == Published)
            return;
        Published = value;
        RenderingServer.GlobalShaderParameterSet(Param, value);
    }

    private void Publish()
    {
        var tunes = Tune.Clamped().Covered(Cover);
        var offset = Offset();
        if (!Draws)
        {
            // The band still stands: the volumetric deck still shades an aircraft with the noise shadows off.
            if (PatternStands)
                Write(new Vector4(offset.X, offset.Y, 1f / tunes.PatternSize, 0f), tunes.Edge, Vector3.Zero, 0f, _band);
            else
                Write(OffValue, CloudShadowPattern.Edge, Vector3.Zero, 0f, _band);
            return;
        }
        Write(new Vector4(offset.X, offset.Y, 1f / tunes.PatternSize, tunes.Darkness * SunShare), tunes.Edge, Tint, tunes.Ambient * SunShare, _band);
    }
}
