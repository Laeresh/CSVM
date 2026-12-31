using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>The armed fog volumes seen from outside, for the <see cref="WeatherRig"/>. Two globals carry their planes and
/// their zone's fog, and a body draws them under Enhanced.</summary>
public sealed class FogVolumeBody
{
    /// <summary>The global sampler holding the volume zone's fog and the armed volumes' planes
    /// (<see cref="Texels"/>). The count global beside it is 0 when nothing is published.
    /// <c>csky_fog_volume.gdshaderinc</c> reads both. <c>Launcher</c> registers them.</summary>
    public const string DataParam = "csky_fog_volume_data";

    /// <inheritdoc cref="DataParam"/>
    public const string CountParam = "csky_fog_volume_count";

    /// <summary>The D of a padding plane in <see cref="Texels"/>. With a zero normal, every
    /// point lies this deep inside it. So it neither cuts the ray nor thins the fog.</summary>
    public const float UnboundD = 1e9f;

    // The camera state below the deck and outside every volume. It is the only one a C5 camera
    // outside a strip reaches, since C5's deck band sits at 9,950 m (docs/org/weather.md).
    private const int OutsideCameraState = 1;

    // Metres the volume body's boxes stand off the volumes' bounds, so no face lies on a wall.
    private const float Margin = 1f;

    // The face planes csky_fog_volume.gdshaderinc reads per volume (CSKY_FOG_VOLUME_MAX_FACES).
    private const int MaxFaces = 16;

    // The body draws first among the transparent passes, so nothing in front of a volume greys.
    // Everything translucent draws after it ungreyed: the blended ground layer, the fvol cloud
    // cards and the emitters (docs/org/weather.md, the volume approach).
    private const int Priority = (int)RenderingServer.MaterialRenderPriorityMin;

    // The far faces carry each pixel's view ray. The scene depth ends
    // the ray at the opaque surface there; over the sky it runs its whole RAY, past the map.
    private const string ShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;

        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_fog_volume.gdshaderinc"

        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        const float RAY = 32768.0;
        // C5's strip streets, its zone-3 meshes, lie at 0 to 44 m, and an outside view draws none
        // of them. So a ray into a strip ends at street level rather than in the void below.
        const float STREET_Y = 0.0;
        varying flat int v_row;

        void vertex() {
            v_row = int(UV.x + 0.5);
        }

        void fragment() {
            float raw = texture(depth_texture, SCREEN_UV).r;
            vec4 scene = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
            float scene_m = raw > 0.0 ? length(scene.xyz / scene.w) : RAY;
            vec3 eye = CAMERA_POSITION_WORLD;
            vec3 ray = normalize((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - eye) * RAY;
            float street = ray.y < 0.0 ? (STREET_Y - eye.y) / ray.y : 1.0;
            float over = csky_fog_volume_over(v_row, eye, ray, clamp(min(scene_m / RAY, street), 0.0, 1.0));
            if (over <= 0.0) {
                discard;
            }
            ALBEDO = csky_fog_volume_color();
            ALPHA = over;
        }
        """;

    private readonly Node3D _worldRoot;

    // The texture behind DataParam, held so the global keeps a live reference.
    private ImageTexture? _data;

    // Built with the first publish.
    private MeshInstance3D? _body;

    /// <summary>Nothing is drawn until <see cref="Publish"/>. The body goes under <paramref name="worldRoot"/>.</summary>
    public FogVolumeBody(Node3D worldRoot) => _worldRoot = worldRoot;

    /// <summary>Registers <see cref="DataParam"/> and <see cref="CountParam"/>, once per process before any material reads
    /// them. The defaults, no texture and count 0, draw nothing.</summary>
    public static void RegisterGlobals()
    {
        RenderingServer.GlobalShaderParameterAdd(DataParam,
            RenderingServer.GlobalShaderParameterType.Sampler2D, default);
        RenderingServer.GlobalShaderParameterAdd(CountParam,
            RenderingServer.GlobalShaderParameterType.Int, 0);
    }

    /// <summary>The RGBA float texels of <see cref="DataParam"/>, <paramref name="width"/>
    /// to a row. Row 0 is the volume zone's linear fog colour, then its range and altitude. Row
    /// v + 1 is volume v's outward face planes as (normal, D), padded with (0, 0, 0,
    /// <see cref="UnboundD"/>). Pure.</summary>
    public static float[] Texels(WeatherRig.FogWritten zone, IReadOnlyList<FogVolumeBox> volumes, out int width)
    {
        // Row 0's two texels set the floor.
        width = 2;
        foreach (var volume in volumes)
            width = Math.Max(width, volume.Faces.Count);
        var data = new float[width * (volumes.Count + 1) * 4];
        for (int at = (width * 4) + 3; at < data.Length; at += 4)
            data[at] = UnboundD;
        data[0] = zone.ColorLinear.X;
        data[1] = zone.ColorLinear.Y;
        data[2] = zone.ColorLinear.Z;
        data[4] = zone.Range.X;
        data[5] = zone.Range.Y;
        data[6] = zone.Altitude.X;
        data[7] = zone.Altitude.Y;
        for (int v = 0; v < volumes.Count; v++)
        {
            for (int i = 0; i < volumes[v].Faces.Count; i++)
            {
                var face = volumes[v].Faces[i];
                int at = (((v + 1) * width) + i) * 4;
                data[at] = face.Normal.X;
                data[at + 1] = face.Normal.Y;
                data[at + 2] = face.Normal.Z;
                data[at + 3] = face.D;
            }
        }
        return data;
    }

    /// <summary>Publishes the volumes' planes with <paramref name="fog"/>, the volume zone's own, and builds their body. No
    /// fog leaves count 0 and draws nothing new. The body shows under Enhanced alone.</summary>
    public void Publish(IReadOnlyList<FogVolumeBox> volumes, WeatherRig.FogWritten? fog)
    {
        RenderingServer.GlobalShaderParameterSet(CountParam, fog != null ? volumes.Count : 0);
        if (fog is not { } zone)
            return;
        float[] data = Texels(zone, volumes, out int width);
        if (width > MaxFaces)
            Log.Error("world", $"fog volume body: a volume carries {width} face planes, the shader reads {MaxFaces}");
        _data = TextureUpload.Create(width, volumes.Count + 1, Image.Format.Rgbaf,
            MemoryMarshal.AsBytes(data.AsSpan()).ToArray());
        RenderingServer.GlobalShaderParameterSet(DataParam, _data);
        if (_body == null)
        {
            _body = Build(volumes);
            _worldRoot.AddChild(_body);
        }
        _body.Visible = GraphicsMode.Enhanced;
    }

    // One box per volume around its bounds, carrying its texture row in UV.x. The shader fogs each
    // pixel over the view ray's stretch inside the volume's own shape, up to the scene depth. So the
    // blocks, the undrawn street and the ground and sky behind grey together. On the outside state's
    // zone layer, so a camera inside a volume, which wears the zone's own fog, never draws it. A
    // spyglass picture takes its pane's layers, so an eye across a wall from its pane disagrees.
    private static MeshInstance3D Build(IReadOnlyList<FogVolumeBox> volumes)
    {
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        (Vector3 N, Vector3 U, Vector3 V)[] faces =
        {
            (Vector3.Right, Vector3.Up, Vector3.Back), (Vector3.Left, Vector3.Back, Vector3.Up),
            (Vector3.Up, Vector3.Back, Vector3.Right), (Vector3.Down, Vector3.Right, Vector3.Back),
            (Vector3.Back, Vector3.Right, Vector3.Up), (Vector3.Forward, Vector3.Up, Vector3.Right),
        };
        for (int v = 0; v < volumes.Count; v++)
        {
            var box = volumes[v].Box.Grow(Margin);
            var centre = box.GetCenter();
            var half = box.Size / 2f;
            foreach (var (n, u, w) in faces)
            {
                // Clockwise seen from outside, Godot's front face, so cull_front keeps the far side.
                Vector3 Corner(float a, float b) => centre + (n * half) + (u * half * a) + (w * half * b);
                foreach (var (a, b) in new[] { (-1f, -1f), (1f, 1f), (1f, -1f), (-1f, -1f), (-1f, 1f), (1f, 1f) })
                {
                    vertices.Add(Corner(a, b));
                    uvs.Add(new Vector2(v + 1, 0f));
                }
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        ShaderCensus.Note(ShaderCode);
        mesh.SurfaceSetMaterial(0, new ShaderMaterial
        {
            Shader = new Shader { Code = ShaderCode },
            RenderPriority = Priority,
        });
        return new MeshInstance3D
        {
            Name = "FogVolumeBody",
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = ZoneGate.LayerFor(OutsideCameraState),
        };
    }
}
