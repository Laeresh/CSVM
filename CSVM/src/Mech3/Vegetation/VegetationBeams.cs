using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Vegetation;

/// <summary>
/// The lit headlights on the unshaded Enhanced vegetation, which no <see cref="SpotLight3D"/> reaches. Each lit
/// beam goes straight off its light into the table <c>csky_beams.gdshaderinc</c> reads, so the foliage takes its colour,
/// reach and falloff. Each vegetation shader adds <see cref="Lines"/>, which are empty under Original.
/// Static, because the globals are one set for the process.
/// </summary>
public static class VegetationBeams
{
    /// <summary>The most beams the table holds, one per seat of the fullest match. A lit beam past it, which no
    /// session has, leaves the vegetation as it is and still lights the ground.</summary>
    public const int MaxBeams = 16;

    private const string DataParam = "csky_beam_data";
    private const string CountParam = "csky_beam_count";

    // Three RGBA float texels per beam (csky_beams.gdshaderinc holds the layout).
    private const int TexelsPerBeam = 3;
    private const int FloatsPerBeam = TexelsPerBeam * 4;

    private static readonly List<SpotLight3D> Lights = new();
    private static readonly byte[] Buffer = new byte[MaxBeams * FloatsPerBeam * sizeof(float)];
    private static ImageTexture? _table;

    /// <summary>Gets how many beams the vegetation reads this frame.</summary>
    public static int Count { get; private set; }

    /// <summary>Gets the include that declares the beams, starting with the line break that ends the line it is put behind.
    /// Empty under Original, whose text stays as it is.</summary>
    internal static string Include => GraphicsMode.Enhanced ? "\n#include \"res://shaders/csky_beams.gdshaderinc\"" : "";

    /// <summary>Registers the table's globals. Called once per process, before any material using them is built.</summary>
    public static void RegisterGlobals()
    {
        RenderingServer.GlobalShaderParameterAdd(DataParam, RenderingServer.GlobalShaderParameterType.Sampler2D, default);
        RenderingServer.GlobalShaderParameterAdd(CountParam, RenderingServer.GlobalShaderParameterType.Int, 0);
    }

    /// <summary>Has the vegetation follow <paramref name="light"/> while it stands, dark while it is hidden.</summary>
    public static void Follow(SpotLight3D light)
    {
        if (Lights.Count == 0)
            RenderingServer.FramePreDraw += Publish;
        Lights.Add(light);
    }

    /// <summary>The fragment lines adding the beams' light on <paramref name="albedo"/>, the surface's linear colour before
    /// any zone light. They go before the shader's fog, which then covers a lit tree as it does an unlit one.</summary>
    internal static string Lines(string albedo) => GraphicsMode.Enhanced
        ? "    if (csky_beam_count > 0) {\n        ALBEDO += (" + albedo + ") * csky_beam_light((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);\n    }\n"
        : "";

    // Before each draw, once every aircraft has moved, so a tree and the ground beside it take the beam of one pose.
    internal static void Publish()
    {
        Lights.RemoveAll(static l => !GodotObject.IsInstanceValid(l));
        if (Lights.Count == 0)
            RenderingServer.FramePreDraw -= Publish;
        int n = 0;
        foreach (var light in Lights)
        {
            if (n < MaxBeams && light.IsInsideTree() && light.IsVisibleInTree())
                Pack(n++, light);
        }
        if (n > 0)
        {
            if (_table == null)
            {
                _table = TextureUpload.Create(TexelsPerBeam, MaxBeams, Image.Format.Rgbaf, Buffer);
                RenderingServer.GlobalShaderParameterSet(DataParam, _table);
            }
            else
            {
                TextureUpload.Replace(_table, TexelsPerBeam, MaxBeams, Image.Format.Rgbaf, Buffer);
            }
        }
        if (n != Count)
            RenderingServer.GlobalShaderParameterSet(CountParam, n);
        Count = n;
    }

    private static void Pack(int row, SpotLight3D light)
    {
        var pose = light.GlobalTransform;
        var aim = -pose.Basis.Z.Normalized();
        var colour = light.LightColor.SrgbToLinear() * light.LightEnergy;
        ReadOnlySpan<float> texels = stackalloc float[FloatsPerBeam]
        {
            pose.Origin.X, pose.Origin.Y, pose.Origin.Z, light.SpotRange,
            aim.X, aim.Y, aim.Z, MathF.Cos(Mathf.DegToRad(light.SpotAngle)),
            colour.R, colour.G, colour.B, 0f,
        };
        MemoryMarshal.AsBytes(texels).CopyTo(Buffer.AsSpan(row * FloatsPerBeam * sizeof(float)));
    }
}
