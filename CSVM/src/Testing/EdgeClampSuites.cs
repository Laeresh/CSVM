using CSVM.Mech3.Scene;
using Godot;

namespace CSVM.Testing;

/// <summary>Whether Enhanced's mip-scaled edge clamp (SceneShaders.MipInsetLines) holds on an HD
/// replacement. An HD texture reports the original's size (TextureArchive's SetSizeOverride). The
/// material's uv_edge_inset is then half an original texel; the shader measures in the replacement's texels.</summary>
internal static class EdgeClampSuites
{
    private const int PaneEdge = 128;

    // The original's edge and the replacement's factor over it, as an HD pack's 4x art. The plate draws
    // narrower than the original, so both minify and the clamp band is set by the footprint.
    private const int SmallEdge = 128;
    private const int HdFactor = 4;

    // A channel further than this from the unclamped frame is a clamped sample.
    private const int Tolerance = 2;

    [Suite("edge-clamp-hd-size",
        "under Enhanced an edge-clamped world surface clamps an HD replacement that reports the original's "
        + "size no wider than it clamps the original: on a grazing plate, the pixels the clamp moves against "
        + "the same plate unclamped stay within twice the original's, where an inset scaled from the reported "
        + "size and measured in the replacement's texels moves three times as many: the stripes over a far roof")]
    internal static void HdReplacementClampsAsTheOriginal(TestContext ctx)
    {
        Utils.GraphicsMode.Resolve(Utils.GraphicsMode.EnhancedWord);
        SubViewport? pane = null;
        try
        {
            var shader = new Shader
            {
                Code = SceneShaders.WorldShaderCode(shaded: false, blend: false, scissor: false, scroll: false,
                    clampUv: true, lit: true, fogged: false),
            };
            var small = Noise();
            var original = Utils.TextureUpload.Create(Mipped(small));
            var big = (Image)small.Duplicate();
            big.Resize(SmallEdge * HdFactor, SmallEdge * HdFactor, Image.Interpolation.Nearest);
            var hd = Utils.TextureUpload.Create(Mipped(big));
            hd.SetSizeOverride(new Vector2I(SmallEdge, SmallEdge));
            ctx.Check(hd.GetWidth() == SmallEdge, $"the replacement reports the original's width={hd.GetWidth()}");

            pane = new SubViewport
            {
                Size = new Vector2I(PaneEdge, PaneEdge),
                OwnWorld3D = true,
                World3D = new World3D(),
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                RenderTargetClearMode = SubViewport.ClearMode.Always,
            };
            pane.AddChild(new Camera3D { Fov = 40f, Current = true, Near = 0.1f, Far = 100f });
            // Grazing, so the footprint's major axis spans several texels, as a far roof's does.
            var plate = new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(8f, 8f) },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Transform = new Transform3D(Basis.FromEuler(new Vector3(Mathf.DegToRad(-78f), 0f, 0f)),
                    new Vector3(0f, -0.4f, -9f)),
            };
            pane.AddChild(plate);
            ctx.Host.AddChild(pane);

            plate.Visible = false;
            byte[] empty = ClutterCardDepthSuites.Shot(pane);
            plate.Visible = true;
            plate.MaterialOverride = Material(shader, original, clamped: true);
            byte[] origClamped = ClutterCardDepthSuites.Shot(pane);
            // The world texts cull the authored front (SceneBuilder's cull_front), so the quad may show its back.
            if (ClutterCardDepthSuites.Differing(empty, origClamped) == 0)
            {
                plate.RotateObjectLocal(Vector3.Up, Mathf.Pi);
                origClamped = ClutterCardDepthSuites.Shot(pane);
            }
            plate.MaterialOverride = Material(shader, original, clamped: false);
            byte[] origFree = ClutterCardDepthSuites.Shot(pane);
            plate.MaterialOverride = Material(shader, hd, clamped: true);
            byte[] hdClamped = ClutterCardDepthSuites.Shot(pane);
            plate.MaterialOverride = Material(shader, hd, clamped: false);
            byte[] hdFree = ClutterCardDepthSuites.Shot(pane);

            int drawn = ClutterCardDepthSuites.Differing(empty, origClamped);
            int origBand = Differing(origClamped, origFree);
            int hdBand = Differing(hdClamped, hdFree);
            ctx.Check(drawn > 2000, $"the plate fills the pane pixels={drawn}");
            ctx.Check(origBand > 0, $"the clamp moves the original's edge pixels={origBand}");
            ctx.Check(hdBand >= 0 && hdBand <= 2 * origBand,
                $"the replacement's clamp is no wider than the original's pixels={hdBand} against {origBand}");
            ctx.Note($"edge clamp hd size: drawn={drawn} original band={origBand} hd band={hdBand}");
        }
        finally
        {
            pane?.Free();
            Utils.GraphicsMode.Resolve(Utils.GraphicsMode.Default);
        }
    }

    // The material SceneBuilder writes for a clamped surface: the inset from the texture's reported size.
    // Unclamped, the repeating sampler wraps, which differs from the clamp only along the edges.
    private static ShaderMaterial Material(Shader shader, Texture2D tex, bool clamped)
    {
        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("albedo_tex", tex);
        if (clamped)
        {
            mat.SetShaderParameter("uv_edge_inset", new Vector2(0.5f / tex.GetWidth(), 0.5f / tex.GetHeight()));
        }
        return mat;
    }

    private static Image Noise()
    {
        var rng = new System.Random(7);
        var data = new byte[SmallEdge * SmallEdge * 4];
        for (int i = 0; i < data.Length; i += 4)
        {
            data[i] = (byte)rng.Next(256);
            data[i + 1] = (byte)rng.Next(256);
            data[i + 2] = (byte)rng.Next(256);
            data[i + 3] = 255;
        }
        return Image.CreateFromData(SmallEdge, SmallEdge, false, Image.Format.Rgba8, data);
    }

    private static Image Mipped(Image img)
    {
        var copy = (Image)img.Duplicate();
        copy.GenerateMipmaps();
        return copy;
    }

    // The pane reads back as RGB8.
    private static int Differing(byte[] a, byte[] b)
    {
        if (a.Length == 0 || a.Length != b.Length)
        {
            return -1;
        }
        int changed = 0;
        for (int i = 0; i + 3 <= a.Length; i += 3)
        {
            if (Mathf.Abs(a[i] - b[i]) > Tolerance || Mathf.Abs(a[i + 1] - b[i + 1]) > Tolerance
                || Mathf.Abs(a[i + 2] - b[i + 2]) > Tolerance)
            {
                changed++;
            }
        }
        return changed;
    }
}
