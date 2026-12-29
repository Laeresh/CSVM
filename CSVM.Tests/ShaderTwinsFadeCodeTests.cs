using CSVM.Mech3;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>The fade copy's ALPHA line lands inside fragment(), before its closing brace, whether or
/// not a light() follows it. In light() the col local is unknown and the shader fails to compile.</summary>
public class ShaderTwinsFadeCodeTests
{
    private static readonly string Head = "shader_type spatial;\n" + SceneBuilder.InstanceUniformsInclude + "\n";

    [Fact]
    public void TheAlphaLineGoesBeforeFragmentsBrace()
    {
        string fragment = "void fragment() {\n    vec4 col = vec4(1.0);\n    ALBEDO = col.rgb;\n}\n";
        string light = "\nvoid light() {\n    DIFFUSE_LIGHT += vec3(1.0);\n}\n";
        string faded = ShaderTwins.FadeCode(Head + fragment + light)!;
        Assert.Contains("    ALBEDO = col.rgb;\n    ALPHA = col.a" + SceneBuilder.OpacityTerm + ";\n}\n\nvoid light()", faded);
        Assert.EndsWith("    DIFFUSE_LIGHT += vec3(1.0);\n}\n", faded);
        Assert.EndsWith("    ALPHA = col.a" + SceneBuilder.OpacityTerm + ";\n}\n", ShaderTwins.FadeCode(Head + fragment)!);
    }

    [Fact]
    public void ABlendedSourcesVeilFollowsTheAlphaLine()
    {
        // The fade's ALPHA line overwrites the source's, so without the veil after it a fading effect shows through cloud.
        string fragment = "void fragment() {\n    vec4 col = vec4(1.0);\n    ALPHA = col.a;\n" + SceneBuilder.SlabVeilLine + "\n}\n";
        string faded = ShaderTwins.FadeCode(Head + SceneBuilder.SlabVeilDecl + "\n" + fragment)!;
        Assert.EndsWith("    ALPHA = col.a" + SceneBuilder.OpacityTerm + ";\n" + SceneBuilder.SlabVeilLine + "\n}\n", faded);
    }

    [Fact]
    public void ACoveredCutoutsAlphaLineGoesBeforeItsCut()
    {
        // Behind the cut it would overwrite the constant the engine's coverage edge needs after a discard.
        string code = Head + "void fragment() {\n    vec4 col = vec4(1.0);\n" + CutoutCoverage.Cut(covered: true) + "\n" + CutoutCoverage.Discard + "\n}\n";
        string faded = ShaderTwins.FadeCode(code)!;
        Assert.Contains("    ALPHA = col.a" + SceneBuilder.OpacityTerm + ";\n" + CutoutCoverage.CutStart, faded);
        Assert.EndsWith(CutoutCoverage.Discard + "\n}\n", faded);
        Assert.Null(ShaderOrder.DerivativeAfterDiscard(faded, _ => "float csky_cutout_edge(float a, float b, vec2 c) { return fwidth(a); }"));
    }
}
