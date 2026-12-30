using System.Linq;
using CSVM.Mech3.City;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// A building's seed and its near variant (<see cref="CityModels"/>). The seed is a pure function of the stamped
/// point, an integer a float holds exactly, and the variant reads it.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class CityModelsTests
{
    /// <summary>One point gives one seed every time, below 2^24 and integral; another point gives another.</summary>
    [Fact]
    public void TheSeedIsAnExactFunctionOfThePoint()
    {
        var p = new Vector3(-7124.25f, 12f, -11732.5f);
        float seed = CityModels.Seed(p);
        Assert.Equal(seed, CityModels.Seed(new Vector3(p.X, 99f, p.Z)));
        Assert.Equal(seed, (float)(uint)seed);
        Assert.InRange(seed, 0f, 16777215f);
        Assert.NotEqual(seed, CityModels.Seed(new Vector3(p.X + 256f, p.Y, p.Z)));
        Assert.NotEqual(seed, CityModels.Seed(new Vector3(p.X, p.Y, p.Z + 256f)));
    }

    /// <summary>The variant stays in range, is 0 for one variant or none, and both of two variants occur on a lattice
    /// of stamps about evenly.</summary>
    [Fact]
    public void TheVariantStaysInRangeAndBothOccur()
    {
        var seeds = Enumerable.Range(0, 400).Select(i => CityModels.Seed(new Vector3(-12288f + (i % 20 * 256f), 0f, -(i / 20 * 256f)))).ToList();
        Assert.All(seeds, s => Assert.InRange(CityModels.VariantOf(s, 2), 0, 1));
        Assert.All(seeds, s => Assert.InRange(CityModels.VariantOf(s, 3), 0, 2));
        Assert.All(seeds, s => Assert.Equal(0, CityModels.VariantOf(s, 1)));
        Assert.All(seeds, s => Assert.Equal(0, CityModels.VariantOf(s, 0)));
        int ones = seeds.Count(s => CityModels.VariantOf(s, 2) == 1);
        Assert.InRange(ones, 150, 250);
    }

    /// <summary>The look rolls single windows and whole floors on the shader clock, never Godot's TIME, so a fixed
    /// step pins its frame. Its text is the same at every call.</summary>
    [Fact]
    public void TheLookRollsWindowsAndFloorsOnTheShaderClock()
    {
        string look = CityModels.LookCode();
        Assert.Contains("csky_city_look(uint seed", look, System.StringComparison.Ordinal);
        Assert.Contains("csky_time", look, System.StringComparison.Ordinal);
        Assert.DoesNotContain("TIME", look, System.StringComparison.Ordinal);
        Assert.Contains("LIT_FLOORS)", look, System.StringComparison.Ordinal);
        Assert.Contains("albedo *= csky_city_roof(csky_city_rand(s + 6u))", look, System.StringComparison.Ordinal);
        // Class 3, the cornice line, takes the ungraded metal cell (every class over 1.5) and its own gain.
        Assert.Contains("bool metal = uv2.y > 1.5;", look, System.StringComparison.Ordinal);
        Assert.Contains("if (uv2.y > 2.5) {", look, System.StringComparison.Ordinal);
        // Class 4, a board, returns before the cornice and the windows: its poster is the seed's own roll.
        Assert.True(look.IndexOf("if (uv2.y > 3.5) {", System.StringComparison.Ordinal)
            < look.IndexOf("if (uv2.y > 2.5) {", System.StringComparison.Ordinal));
        Assert.Contains("floor(csky_city_rand(s + 7u) * (family < 0.5 ?", look, System.StringComparison.Ordinal);
        // The poster counts are the facade's: ours alone, or ours and the chapter's own where the game lent them.
        // The portrait original takes its own cell after the lattice.
        Assert.Contains("(family < 0.5 ? poster_counts.x : poster_counts.y)", look, System.StringComparison.Ordinal);
        Assert.Contains("design > 4.0 - 0.5 ? 7.0 : design", look, System.StringComparison.Ordinal);
        Assert.Equal(look, CityModels.LookCode());
    }

    /// <summary>The look of a facade without glass lights no single window and no far point. The rest of its text
    /// is the lit look's. Glass is the ids' blue byte alone.</summary>
    [Fact]
    public void AFacadeWithoutGlassLightsNoWindow()
    {
        string lit = CityModels.LookCode(), dark = CityModels.LookCode(lit: false);
        foreach (string call in new[] { "near += csky_city_window(", "csky_city_points(uv, base, salt, share)", "if (!roof) {" })
        {
            Assert.Contains(call, lit, System.StringComparison.Ordinal);
            Assert.DoesNotContain(call, dark, System.StringComparison.Ordinal);
        }
        Assert.Contains("glow = vec3(0.0);\n", dark.Replace("\r\n", "\n", System.StringComparison.Ordinal), System.StringComparison.Ordinal);
        Assert.EndsWith(lit[lit.IndexOf("return (metal ?", System.StringComparison.Ordinal)..], dark, System.StringComparison.Ordinal);
        Assert.False(CityModels.HasGlass(new byte[] { 9, 1, 0, 255, 3, 0, 0, 255 }));
        Assert.True(CityModels.HasGlass(new byte[] { 0, 0, 0, 255, 0, 0, 140, 255 }));
    }

    /// <summary>A rolled look picks its roof from the palette strip by the seed's roof roll, one row per roof family,
    /// and draws it ungraded. Only the roof's line differs from the unrolled look, whose text names no strip.</summary>
    [Fact]
    public void ARolledLookTakesItsRoofFromThePaletteStrip()
    {
        const string Fixed = "albedo *= csky_city_roof(csky_city_rand(s + 6u));";
        string plain = CityModels.LookCode(), rolled = CityModels.LookCode(rolled: true);
        Assert.DoesNotContain("roof_palette", plain, System.StringComparison.Ordinal);
        Assert.DoesNotContain(Fixed, rolled, System.StringComparison.Ordinal);
        int at = plain.IndexOf(Fixed, System.StringComparison.Ordinal);
        Assert.Equal(plain[..at], rolled[..at]);
        Assert.EndsWith(plain[(at + Fixed.Length)..], rolled, System.StringComparison.Ordinal);
        string swapped = rolled[at..^(plain.Length - at - Fixed.Length)];
        Assert.Contains("texelFetch(roof_palette, ivec2(int(csky_city_rand(s + 6u) * float(slots.x)), min(int(family) - 4, slots.y - 1)), 0)", swapped, System.StringComparison.Ordinal);
        Assert.Contains("metal = true;", swapped, System.StringComparison.Ordinal);
    }

    /// <summary>The cut-out shader adds one discard and nothing else. Only a board of the lattice format drops its
    /// dark texels, so a building's frame cannot move with it.</summary>
    [Fact]
    public void OnlyTheLatticeOfACutOutHullIsDiscarded()
    {
        string cut = CityModels.CutCode();
        Assert.StartsWith("if (UV2.y > 3.5 && UV2.x > 3.5 && dot(ALBEDO,", cut, System.StringComparison.Ordinal);
        Assert.EndsWith("{ discard; }", cut, System.StringComparison.Ordinal);
        Assert.DoesNotContain("discard", CityModels.LookCode(), System.StringComparison.Ordinal);
    }
}
