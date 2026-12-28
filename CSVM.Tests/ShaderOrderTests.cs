using System;
using System.IO;
using CSVM.Effects;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>The rule that no shader takes a derivative after it discards (<see cref="ShaderOrder"/>), on small
/// texts and on the ocean's generated one.</summary>
[Trait("Tier", "Quick")]
public sealed class ShaderOrderTests
{
    private const string Head = "shader_type spatial;\nuniform sampler2D art : source_color, filter_linear_mipmap;\n"
        + "uniform sampler2D flat_art : filter_linear, repeat_disable;\nuniform sampler2D plain;\nvarying vec2 at;\n"
        + "vec4 pick(sampler2D tex, vec2 uv) {\n    return texture(tex, uv);\n}\n"
        + "void drop(float a) {\n    if (a < 0.5) {\n        discard;\n    }\n}\n";

    /// <summary>Each of these reads by a derivative once a pixel is gone.</summary>
    [Theory]
    [InlineData("if (at.x < 0.5) { discard; } ALBEDO = texture(art, UV).rgb;", "texture(art) in fragment()")]
    [InlineData("if (at.x < 0.5) { discard; } ALBEDO = texture(plain, UV).rgb;", "texture(plain) in fragment()")]
    [InlineData("if (at.x < 0.5) { discard; } ALBEDO = pick(art, UV).rgb;", "texture(art) in pick()")]
    [InlineData("drop(at.x); ALBEDO = vec3(fwidth(at.x));", "fwidth(at.x) in fragment()")]
    [InlineData("if (at.x < 0.5) { discard; } ALBEDO = vec3(length(dFdx(at * 2.0)));", "dFdx(at * 2.0) in fragment()")]
    [InlineData("if (at.x < 0.5) { discard; } } void light() { DIFFUSE_LIGHT += texture(art, UV).rgb;", "texture(art) in light()")]
    [InlineData("#include \"res://drop_first.gdshaderinc\"\n ALBEDO = texture(art, UV).rgb;", "texture(art) in fragment()")]
    public void ADerivativeAfterADiscardIsNamed(string body, string found) =>
        Assert.Equal(found, ShaderOrder.DerivativeAfterDiscard($"{Head}void fragment() {{\n{body} }}", _ => "drop(at.y);"));

    /// <summary>The engine takes derivatives of its own after the text, for the coverage edge, and its scissor discards first.</summary>
    [Theory]
    [InlineData("ALPHA = texture(art, UV).a; ALPHA_SCISSOR_THRESHOLD = 0.5; ALPHA_ANTIALIASING_EDGE = 0.0;", false)]
    [InlineData("ALPHA = texture(art, UV).a; ALPHA_ANTIALIASING_EDGE = 0.5; if (at.x < 0.5) { discard; }", false)]
    [InlineData("ALPHA = 0.0; ALPHA_ANTIALIASING_EDGE = at.x; ALPHA_TEXTURE_COORDINATE = UV; if (at.x < 0.5) { discard; }", false)]
    [InlineData("ALPHA = texture(art, UV).a; ALPHA_ANTIALIASING_EDGE = 0.5;", true)]
    [InlineData("ALPHA = texture(art, UV).a; ALPHA_SCISSOR_THRESHOLD = 0.5;", true)]
    [InlineData("ALPHA = texture(art, UV).a; ALPHA_ANTIALIASING_EDGE = ALPHA; ALPHA = 0.0; if (at.x < 0.5) { discard; }", true)]
    public void TheEnginesCoverageEdgeCountsAsARead(string body, bool sound) =>
        Assert.Equal(sound ? null : "fwidth(ALPHA) in the engine's coverage edge",
            ShaderOrder.DerivativeAfterDiscard($"{Head}void fragment() {{\n{body} }}", _ => string.Empty));

    /// <summary>None of these does: the read comes first, or it takes no derivative.</summary>
    [Theory]
    [InlineData("vec4 c = texture(art, UV); float w = fwidth(at.x); if (c.a < w) { discard; } ALBEDO = c.rgb;")]
    [InlineData("if (at.x < 0.5) { discard; } ALBEDO = textureLod(art, UV, 0.0).rgb + texelFetch(art, ivec2(0), 0).rgb;")]
    [InlineData("if (at.x < 0.5) { discard; } ALBEDO = texture(flat_art, UV).rgb + pick(flat_art, UV).rgb;")]
    [InlineData("// discard;\n /* discard; */ ALBEDO = texture(art, UV).rgb;")]
    [InlineData("ALBEDO = pick(art, UV).rgb; drop(at.x);")]
    public void AReadBeforeTheDiscardPasses(string body) =>
        Assert.Null(ShaderOrder.DerivativeAfterDiscard($"{Head}void fragment() {{\n{body} }}", _ => string.Empty));

    /// <summary>The ocean writes its text without the engine. The suite shader-discard-order asks the other generators.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOceanReadsBeforeItDiscards(bool zoned)
    {
        string code = OceanShader.Code(SeaState.Default, 0, zoned);
        Assert.Contains("discard;", code, StringComparison.Ordinal);
        Assert.Null(ShaderOrder.DerivativeAfterDiscard(code,
            path => File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", path["res://".Length..]))));
    }
}
