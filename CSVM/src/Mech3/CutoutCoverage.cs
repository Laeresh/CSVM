namespace CSVM.Mech3;

/// <summary>How a shader generator ends an alpha cutout: Godot's scissor, or under Enhanced Graphics an edge that
/// resolves through the MSAA samples. A covered text takes <see cref="Mode"/>, <see cref="Include"/>,
/// <see cref="Cut"/> and <see cref="Discard"/> together (<c>docs/org/textures.md</c>).
/// ⚠ Cut only what the archive calls hard alpha. A cut erases soft ink under the threshold and makes the rest solid, and
/// the original cuts nothing at all.</summary>
internal static class CutoutCoverage
{
    /// <summary>Enhanced Graphics only: the render-mode token that hands a cutout's alpha to the MSAA coverage mask.
    /// The edge then resolves through the project's 4x samples instead of stepping 1 bit per pixel. Appended to the
    /// CUTOUT arm alone, never to a blended one, whose alpha already resolves in the transparent pass and would come out
    /// dithered instead. The <c>_and_one</c> spelling hardens the resolved alpha back toward the scissor's own hard
    /// step, so the plain mode ships (<c>docs/org/textures.md</c>).</summary>
    internal const string Mode = ", alpha_to_coverage";

    /// <summary>The include a covered <see cref="Cut"/> calls into.</summary>
    internal const string Include = "#include \"res://shaders/csky_cutout_edge.gdshaderinc\"";

    /// <summary>A covered shader's last step: the scissor itself, behind every texture read and derivative.</summary>
    internal const string Discard = "    if (cut_out) {\n        discard;\n    }";

    /// <summary>How a covered <see cref="Cut"/> starts. An <c>ALPHA</c> line put into a finished text goes before it.</summary>
    internal const string CutStart = "    bool cut_out = ALPHA < ";

    /// <summary>The lines after the last write to <c>ALPHA</c>. <paramref name="covered"/> puts the edge's half
    /// coverage on <paramref name="cut"/>, the scissor's own value, which keeps the faithful silhouette. Without these
    /// lines <see cref="Mode"/> changes no pixel.
    /// ⚠ Never write <c>ALPHA_SCISSOR_THRESHOLD</c> beside the edge: Godot then discards before it takes the edge's
    /// derivatives (<c>csky_cutout_edge.gdshaderinc</c>).</summary>
    internal static string Cut(bool covered, string cut = "0.5", string uv = "UV", string texture = "albedo_tex") => covered
        ? $"{CutStart}{cut};\n"
            + $"    ALPHA_ANTIALIASING_EDGE = csky_cutout_edge(ALPHA, {cut}, {uv} * vec2(textureSize({texture}, 0)));\n"
            + "    ALPHA = 0.0;"
        : $"    ALPHA_SCISSOR_THRESHOLD = {cut};";
}
