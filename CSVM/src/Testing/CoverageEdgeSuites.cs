using System;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The coverage a cutout hands Godot through <see cref="CutoutCoverage.Cut"/>, against the same
/// coverage written straight into <c>ALPHA</c>.</summary>
internal static class CoverageEdgeSuites
{
    private const int PaneEdge = 256;

    private const string Head = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, alpha_to_coverage{0};
        uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
        {1}
        void fragment() {{
            vec4 col = texture(albedo_tex, UV);
            ALBEDO = col.rgb;
            ALPHA = col.a;

        """;

    [Suite("cutout-coverage-edge",
        "Godot's scene shader gives back the coverage a cutout hands it over a constant alpha: the picture is the one the "
        + "same coverage draws from ALPHA itself, with four samples a pixel and with one, and its edge blends")]
    internal static void Edge(TestContext ctx)
    {
        string head(string mode) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Head, mode, CutoutCoverage.Include);
        string ours = head(string.Empty) + CutoutCoverage.Cut(covered: true) + "\n" + CutoutCoverage.Discard + "\n}\n";
        // The same coverage worked out here, through the one rounding the handing-over costs, in the passes a coverage
        // cutout takes.
        string straight = head(", depth_prepass_alpha") + """
                bool cut_out = ALPHA < 0.5;
                vec2 texel = UV * vec2(textureSize(albedo_tex, 0));
                float spread = max(dot(dFdx(texel), dFdx(texel)), dot(dFdy(texel), dFdy(texel)));
                float raised = ALPHA * (1.0 + max(0.0, 0.5 * log2(spread)) * 0.25);
                float coverage = clamp((raised - 0.5) / max(fwidth(raised), 0.0001) + 0.5, 0.0, 1.0);
                ALPHA = clamp((0.0 - (0.5 - coverage) * 0.0001) / 0.0001 + 0.5, 0.0, 1.0);

            """ + CutoutCoverage.Discard + "\n}\n";
        using var art = Leaves();
        foreach (var samples in new[] { Viewport.Msaa.Msaa4X, Viewport.Msaa.Disabled })
        {
            byte[] drawn = Draw(ctx, ours, art, samples), want = Draw(ctx, straight, art, samples);
            int between = Enumerable.Range(0, drawn.Length / 3).Count(i => drawn[i * 3] is > 8 and < 247);
            int full = Enumerable.Range(0, drawn.Length / 3).Count(i => drawn[i * 3] >= 247);
            int apart = Enumerable.Range(0, drawn.Length).Count(i => drawn[i] != want[i]);
            ctx.Note($"{samples}: {full} pixels whole, {between} on an edge, {apart} bytes apart");
            ctx.Check(full > 1000 && between > 100, $"{samples}: the card draws whole pixels and blended edges");
            ctx.Same(0, apart, $"{samples}: bytes in which the handed-over coverage draws another picture than ALPHA");
        }
    }

    // White discs of four sizes on nothing, each with a soft rim, mip-mapped.
    private static ImageTexture Leaves()
    {
        const int Side = 128;
        var image = Image.CreateEmpty(Side, Side, false, Image.Format.Rgba8);
        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                int cell = (x / 32) % 4;
                float away = new Vector2((x % 32) - 15.5f, (y % 32) - 15.5f).Length();
                image.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp(((6f + (2f * cell)) - away) / 4f, 0f, 1f)));
            }
        }

        image.GenerateMipmaps();
        return TextureUpload.Create(image);
    }

    // The card lying away from the eye, so one picture holds magnified and minified edges, over black.
    private static byte[] Draw(TestContext ctx, string code, Texture2D art, Viewport.Msaa samples)
    {
        var pane = new SubViewport
        {
            Size = new Vector2I(PaneEdge, PaneEdge),
            OwnWorld3D = true,
            World3D = new World3D(),
            Msaa3D = samples,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        using var shader = new Shader { Code = code };
        using var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("albedo_tex", art);
        try
        {
            ctx.Host.AddChild(pane);
            pane.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } });
            pane.AddChild(new Camera3D { Current = true, Position = new Vector3(0f, 1f, 2f) });
            pane.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(6f, 24f) },
                MaterialOverride = material,
                Position = new Vector3(0f, 0f, -9f),
                RotationDegrees = new Vector3(-88f, 3f, 0f),
            });
            foreach (var node in pane.FindChildren("*", nameof(Node3D), true, false))
                ((Node3D)node).ForceUpdateTransform();
            RenderingServer.ForceDraw();
            RenderingServer.ForceDraw();
            using var image = pane.GetTexture().GetImage();
            image.Convert(Image.Format.Rgb8);
            return image.GetData();
        }
        finally
        {
            pane.Free();
        }
    }
}
