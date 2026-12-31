using System;
using System.Collections.Generic;
using CSVM.Effects;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>One pooled sprite list drawn as two MultiMeshes, one each side of the cloud band's midpoint. A round or a
/// flash draws only for cameras on its own side (<see cref="ZoneGate.PointZone"/>). Without a band every instance takes
/// the lower list, on the world's layer. The upper list is built on its first instance, so a session with nothing above a
/// band adds no node.
/// Under the volumetric slab both sides wear a veiled twin and draw after it with the puffers
/// (<see cref="MultiMeshEmitterRenderer.DrawPriority"/>), else the list's own <see cref="StandardMaterial3D"/>. Enhanced's
/// own meshes for a gun's lists (<see cref="GunfireLook"/>) carry the veil in their shaders.</summary>
internal sealed class BandedPool
{
    // The text Godot generates for Draw's StandardMaterial3D. Its alpha takes the slab's
    // transmittance from the eye to the instance, as a puffer's does.
    private const string VeiledCode = """
        shader_type spatial;
        render_mode BLEND_MODE, depth_draw_never, cull_disabled, unshaded;
        uniform sampler2D texture_albedo : source_color, filter_linear_mipmap, repeat_disable;
        VEIL_DECL

        void vertex() {
            VEIL_SET
        }

        void fragment() {
            vec4 albedo_tex = texture(texture_albedo, UV) * COLOR;
            ALBEDO = albedo_tex.rgb;
            ALPHA = albedo_tex.a * v_veil;
        }
        """;

    // One veiled shader per blend, keyed by additive, shared by every pool in the process.
    private static readonly Dictionary<bool, Shader> VeiledShaders = new();

    private readonly MultiMesh _below;
    private readonly MultiMeshInstance3D _belowMmi;
    private readonly Func<(MultiMesh, MultiMeshInstance3D)> _makeAbove;
    private readonly Mesh _authored;
    private readonly Func<Mesh>? _redraw;
    private MultiMesh? _above;
    private MultiMeshInstance3D? _aboveMmi;
    private int _belowCount;
    private int _aboveCount;

    // The twin, built the first time a slab stands, and the priority both sides last took.
    private ShaderMaterial? _veiled;
    private int _priority;

    // Enhanced's own mesh, null while the authored one draws, and the GunfireLook.Standing it was made for.
    private Mesh? _redrawn;
    private int _look;

    private BandedPool(MultiMesh below, MultiMeshInstance3D belowMmi, Func<(MultiMesh, MultiMeshInstance3D)> makeAbove,
        Func<Mesh>? redraw)
    {
        _authored = below.Mesh;
        _redraw = redraw;
        _below = below;
        _belowMmi = belowMmi;
        _makeAbove = makeAbove;
    }

    public IEnumerable<MultiMesh> Meshes
    {
        get
        {
            yield return _below;
            if (_above != null)
                yield return _above;
        }
    }

    /// <summary>This frame's counts on each side, and the layers each side carries.</summary>
    public (int Below, uint BelowLayers, int Above, uint AboveLayers) Sides =>
        (_below.VisibleInstanceCount, _belowMmi.Layers, _above?.VisibleInstanceCount ?? 0, _aboveMmi?.Layers ?? 0u);

    /// <summary>The material the lower side draws with now.</summary>
    public Material Worn => _belowMmi.MaterialOverride ?? _below.Mesh.SurfaceGetMaterial(0);

    /// <summary>A list of <paramref name="cap"/> instances a side, under <paramref name="parent"/>.
    /// <paramref name="crossed"/> takes the authored tracer streak's mesh in place of the unit quad. Enhanced's own mesh for
    /// ammunition <paramref name="ammo"/> comes from <paramref name="redrawn"/>.</summary>
    public static BandedPool Build(Node parent, TextureArchive textures, string texture, int cap, bool additive, bool crossed = false,
        Func<int, Mesh>? redrawn = null, int ammo = 0)
    {
        var below = Draw(parent, textures.Find(texture), cap, additive, out var belowMmi, crossed ? CrossedStreakMesh() : null);
        return new BandedPool(below, belowMmi, () =>
        {
            var above = Draw(parent, textures.Find(texture), cap, additive, out var aboveMmi, crossed ? CrossedStreakMesh() : null);
            return (above, aboveMmi);
        }, redrawn == null ? null : () => redrawn(ammo));
    }

    public void Begin()
    {
        _belowCount = 0;
        _aboveCount = 0;
    }

    public void Add(Transform3D xf, Color color, int zone)
    {
        bool above = zone == 2;
        if (above && _above == null)
        {
            (_above, _aboveMmi) = _makeAbove();
            Dress(_aboveMmi);
        }
        var mm = above ? _above! : _below;
        int n = above ? _aboveCount++ : _belowCount++;
        if (n >= mm.InstanceCount)
            return;
        mm.SetInstanceTransform(n, xf);
        mm.SetInstanceColor(n, color);
    }

    public void End(bool banded)
    {
        int look = _redraw == null ? 0 : GunfireLook.Standing;
        if (_look != look)
            _redrawn = look == 0 ? null : _redraw!();
        if (_priority != MultiMeshEmitterRenderer.DrawPriority || _look != look)
        {
            (_priority, _look) = (MultiMeshEmitterRenderer.DrawPriority, look);
            Dress(_belowMmi);
            if (_aboveMmi != null)
                Dress(_aboveMmi);
        }
        _below.VisibleInstanceCount = Mathf.Min(_belowCount, _below.InstanceCount);
        uint below = ZoneGate.PointLayers(banded ? 1 : -1);
        if (_belowMmi.Layers != below)
            _belowMmi.Layers = below;
        if (_above == null || _aboveMmi == null)
            return;
        _above.VisibleInstanceCount = Mathf.Min(_aboveCount, _above.InstanceCount);
        uint above = ZoneGate.PointLayers(2);
        if (_aboveMmi.Layers != above)
            _aboveMmi.Layers = above;
    }

    // One MultiMesh of `cap` instances over a single shared material. `crossed` supplies the tracer
    // streak's mesh; everything else takes the unit quad.
    private static MultiMesh Draw(Node parent, Texture2D? texture, int cap, bool additive, out MultiMeshInstance3D mmi, ArrayMesh? crossed)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoTexture = texture,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
            BillboardKeepScale = true,
            VertexColorUseAsAlbedo = true,
            // ⚠ Do not add a `Uv1Scale.x=-1` mirror here. Without a matching `Uv1Offset` it clamps
            // every sample to one texture column, flattening every sprite this pool draws.
            TextureRepeat = false,
        };
        Mesh drawn;
        if (crossed != null)
        {
            crossed.SurfaceSetMaterial(0, mat);
            drawn = crossed;
        }
        else
        {
            drawn = new QuadMesh { Size = Vector2.One, Material = mat };
        }
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = drawn,
            InstanceCount = cap,
            VisibleInstanceCount = 0,
        };
        mmi = new MultiMeshInstance3D
        {
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(mmi);
        return mm;
    }

    // The authored tracer streak's shape: two perpendicular quads sharing the length axis, in one mesh.
    // The original's `rabbit_blur` is one model with two polys, so one instance draws both. It is
    // unit-sized: local +Y is the FRONT and spans [-0.5, +0.5], and X and Z are the two width axes.
    // TracerStreaks scales X and Z by the width and Y by the length. U runs along the length, 0 at the
    // front to 1 at the tail, the authored convention measured off the model (v tracks width).
    private static ArrayMesh CrossedStreakMesh()
    {
        var verts = new Vector3[]
        {
            // quad A, the XY plane
            new(-0.5f, 0.5f, 0f), new(0.5f, 0.5f, 0f), new(0.5f, -0.5f, 0f), new(-0.5f, -0.5f, 0f),
            // quad B, the ZY plane, perpendicular to A
            new(0f, 0.5f, -0.5f), new(0f, 0.5f, 0.5f), new(0f, -0.5f, 0.5f), new(0f, -0.5f, -0.5f),
        };
        var uvs = new Vector2[]
        {
            new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f),
            new(0f, 0f), new(0f, 1f), new(1f, 1f), new(1f, 0f),
        };
        // Winding is irrelevant here and deliberately not fussed over: the shared material runs
        // CullMode.Disabled, which is the authored `show_backface` on both polys.
        var indices = new int[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 };
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        // No normals: the material is Unshaded, so nothing consumes them.
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static ShaderMaterial Veiled(StandardMaterial3D source)
    {
        bool additive = source.BlendMode == BaseMaterial3D.BlendModeEnum.Add;
        string code = VeiledCode.Replace("BLEND_MODE", additive ? "blend_add" : "blend_mix")
            .Replace("VEIL_DECL", MultiMeshEmitterRenderer.VeilDecl)
            .Replace("VEIL_SET", MultiMeshEmitterRenderer.VeilSet);
        ShaderCensus.Note(code);
        if (!VeiledShaders.TryGetValue(additive, out var shader))
            VeiledShaders[additive] = shader = new Shader { Code = code };
        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("texture_albedo", source.AlbedoTexture);
        return mat;
    }

    // ⚠ Keep the StandardMaterial3D with no slab: the faithful path and Enhanced with the clouds off
    // must draw exactly what they drew before.
    private void Dress(MultiMeshInstance3D mmi)
    {
        mmi.Multimesh.Mesh = _redrawn ?? _authored;
        mmi.ExtraCullMargin = _redrawn == null ? 0f : GunfireLook.CullMargin;
        if (_redrawn != null)
        {
            _redrawn.SurfaceGetMaterial(0).RenderPriority = _priority;
            mmi.MaterialOverride = null;
            return;
        }

        if (_priority != 0)
        {
            _veiled ??= Veiled((StandardMaterial3D)_authored.SurfaceGetMaterial(0));
            _veiled.RenderPriority = _priority;
        }
        mmi.MaterialOverride = _priority == 0 ? null : _veiled;
    }
}
