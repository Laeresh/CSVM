using CSVM.Mech3.Files;
using Xunit;
using AlphaClass = CSVM.Mech3.Files.TextureArchive.AlphaClass;

namespace CSVM.Tests;

/// <summary>
/// The parts of the texture archive that are name arithmetic rather than pixels: the decal
/// numbering (<c>docs/formats/paint.md</c>) and the known-absent list. Building an image needs
/// Godot's <c>Image</c>, so alpha classification and the truncated-name resolution stay with the
/// in-engine suites. Only the index is exercised here, over records whose names are the whole input.
/// </summary>
public class TextureArchiveTests
{
    [Fact]
    public void DecalIndexFindsTheZeroPaddedTwoDigitName()
    {
        using var archive = new TextureArchive(DecalSet());
        Assert.Equal("21probe_star", archive.FindByDecalIndex(21));
        Assert.Equal("07probe_mark", archive.FindByDecalIndex(7));
        Assert.Equal("00probe_zero", archive.FindByDecalIndex(0));
    }

    [Fact]
    public void AThirdDigitMeansItIsNotADecalAndTheLodTwinIsSkipped()
    {
        using var archive = new TextureArchive(DecalSet());
        // "213probe_notadecal" begins with "21" but its third character is a digit.
        Assert.NotEqual("213probe_notadecal", archive.FindByDecalIndex(21));
        Assert.NotEqual("21probe_star_1", archive.FindByDecalIndex(21));
    }

    [Fact]
    public void AnIndexWithNoDecalOrOutOfRangeGivesNull()
    {
        using var archive = new TextureArchive(DecalSet());
        Assert.Null(archive.FindByDecalIndex(42));
        Assert.Null(archive.FindByDecalIndex(-1));
        Assert.Null(archive.FindByDecalIndex(100));
    }

    [Fact]
    public void TexturesTheRetailDataItselfLacksAreFlaggedAsKnownAbsent()
    {
        // These render neutral instead of debug magenta; anything else missing stays loud.
        Assert.True(TextureArchive.IsKnownAbsent("pir_spinner"));
        Assert.True(TextureArchive.IsKnownAbsent("pir_spinner.t"));
        Assert.True(TextureArchive.IsKnownAbsent("barngrill.tif"));
        Assert.False(TextureArchive.IsKnownAbsent("probe_plain"));
    }

    [Fact]
    public void TheNamedFamiliesBlendWhateverTheirPixelsMeasure()
    {
        // One member per family, each measured above the binary-ness threshold and so scissored by
        // the pixel rule alone (analysis/alpha-classification/).
        Assert.True(TextureArchive.IsNamedSoftAlpha("firtree1"));      // trees
        Assert.True(TextureArchive.IsNamedSoftAlpha("shouse_rail01")); // rails
        Assert.True(TextureArchive.IsNamedSoftAlpha("eiffel1.tif"));   // lattice
        Assert.True(TextureArchive.IsNamedSoftAlpha("shore1_end"));    // coastline
    }

    [Fact]
    public void ATextureOutsideTheFamiliesIsLeftToThePixelRule()
    {
        // ⚠ A family is a name list, not a prefix: the Spruce Goose skins share four letters with
        // the `spruce` tree card and are not foliage.
        Assert.False(TextureArchive.IsNamedSoftAlpha("sprucegoose6"));
        Assert.False(TextureArchive.IsNamedSoftAlpha("cblock1"));
        // Already soft by its own pixels; naming it would decide nothing.
        Assert.False(TextureArchive.IsNamedSoftAlpha("eiffel2"));
    }

    [Fact]
    public void AnUndrawnTextureIsOnlyUndrawnWhereTheArchiveCannotResolveIt()
    {
        // C3's skydome names cloud1/cloud2 and C3 ships neither, so its two cards draw nothing.
        // ⚠ The name alone must never be enough: the seven chapters that DO ship the pair keep
        // drawing it, and this archive stands in for one that has no copy.
        using var archive = new TextureArchive(TextureSet.Empty);
        Assert.True(archive.IsAbsentAndUndrawn("cloud1.tif"));
        Assert.True(archive.IsAbsentAndUndrawn("cloud2"));
        // Absent, but a name the original draws a neutral card for rather than nothing.
        Assert.False(archive.IsAbsentAndUndrawn("pir_spinner.tif"));
        Assert.False(archive.IsAbsentAndUndrawn("probe_plain"));
    }

    // The blend rule is the texture header's own render-flags word (docs/org/textures.md). Reading it
    // is name-and-record arithmetic, so it belongs here; what the shipped chapters actually carry is the `puffer-blend-flag` suite.

    [Fact]
    public void OnlyBitTwoOfTheRenderFlagsWordMeansAdditive()
    {
        using var archive = new TextureArchive(FlagSet());
        // Every non-additive spelling, including "Both", whose word is non-zero for the stretch
        // bits alone: a reader testing the word for zero would call it additive.
        Assert.False(archive.IsAdditive("probe_none"));
        Assert.False(archive.IsAdditive("probe_horizontal"));
        Assert.False(archive.IsAdditive("probe_vertical"));
        Assert.False(archive.IsAdditive("probe_both"));
        Assert.False(archive.IsAdditive("probe_unk8"));
        // Additive alone, and additive carried alongside both stretch bits (the fire flipbook's 7).
        Assert.True(archive.IsAdditive("probe_unk4"));
        Assert.True(archive.IsAdditive("probe_unk7"));
        Assert.Equal(3, archive.RenderFlags("probe_both"));
        Assert.Equal(7, archive.RenderFlags("probe_unk7"));
    }

    [Fact]
    public void AnUnknownTextureAlphaMixes()
    {
        using var archive = new TextureArchive(FlagSet());
        // The engine's own terminal fallback is a flagless image, so an unresolvable name mixes
        // rather than adding, the answer that cannot make a sprite glow where nothing should.
        Assert.Equal(0, archive.RenderFlags("probe_absent"));
        Assert.False(archive.IsAdditive("probe_absent"));
        // A material name arrives truncated and extensioned; the flags follow the resolved name.
        Assert.True(archive.IsAdditive("probe_unk7.tif"));
    }

    [Fact]
    public void AFrameListCarriesOneVerdictPerFrame()
    {
        using var archive = new TextureArchive(FlagSet());
        // Blend belongs to the texture, so a flipbook crossing from a flagged frame to an unflagged
        // one changes blend under the particle rather than picking one verdict for the emitter.
        var frames = new[] { "probe_unk7", "probe_unk4", "probe_none", "probe_both" };
        Assert.Equal(new[] { true, true, false, false },
            System.Array.ConvertAll(frames, archive.IsAdditive));
    }

    // The original's ARGB4444 upload keeps an alpha byte's top four bits, and a card reads the
    // nibble back by replication (docs/org/textures.md).

    [Fact]
    public void AlphaKeepsItsTopNibbleExpandedByReplication()
    {
        var texels = new byte[] { 25, 247, 0, 7, 25, 247, 0, 29, 9, 9, 9, 128, 9, 9, 9, 255, 1, 2, 3, 15 };
        TextureArchive.TruncateAlphaToNibble(texels, 4);
        // Colour bytes are untouched; below 16 draws nothing, 16 to 31 draws one step.
        Assert.Equal(new byte[] { 25, 247, 0, 0, 25, 247, 0, 17, 9, 9, 9, 136, 9, 9, 9, 255, 1, 2, 3, 0 }, texels);
    }

    [Fact]
    public void TruncationNeverMovesAnAlphaAcrossTheScissorThreshold()
    {
        // A cutout scissors at 0.5, and every byte keeps its side of 127.5 after truncation.
        for (int a = 0; a < 256; a++)
        {
            var texel = new byte[] { 0, (byte)a };
            TextureArchive.TruncateAlphaToNibble(texel, 2);
            Assert.Equal(a > 127, texel[1] > 127);
            Assert.Equal(0, texel[1] % 17);
        }
    }

    [Fact]
    public void OnlyAnAlphaPlaneTextureWithoutBitThreeUploadsFourBitAlpha()
    {
        using var archive = new TextureArchive(UploadSet());
        Assert.True(archive.UploadsFourBitAlpha("probe_full"));
        Assert.True(archive.UploadsFourBitAlpha("probe_full_add.tif"));
        // Bit 3 takes ARGB8888 (cloud1, cloud2, rotorblur); Simple and None take no 4-bit alpha.
        Assert.False(archive.UploadsFourBitAlpha("probe_full_unk8"));
        Assert.False(archive.UploadsFourBitAlpha("probe_simple"));
        Assert.False(archive.UploadsFourBitAlpha("probe_opaque"));
        Assert.False(archive.UploadsFourBitAlpha("probe_absent"));
    }

    // A disposed archive refuses a read of a texture it holds, so a session reading its archive after
    // the build closed it fails loudly.

    [Fact]
    public void AnArchiveRefusesAReadAfterDispose()
    {
        var archive = new TextureArchive(DecalSet());
        Assert.NotNull(archive.Lookup("probe_plain"));
        archive.Dispose();
        Assert.Throws<System.ObjectDisposedException>(() => archive.Lookup("probe_plain"));
    }

    [Fact]
    public void AnEmptyArchiveHasNoMissesYet()
    {
        using var archive = new TextureArchive(TextureSet.Empty);
        Assert.Empty(archive.MissingTextures);
    }

    // The census colour is name arithmetic too, a hash, no engine, and the whole instrument
    // rests on it giving the same answer in every process. These lock that down.

    [Fact]
    public void ACensusColourIsAFunctionOfTheNameAlone()
    {
        // Recorded values, not a recomputation: a self-comparison would pass on any hash and could
        // never catch the map silently changing under a refactor.
        Assert.Equal("a1ffa0", Hex(TextureDropIn.ColorForName("lkzepskin")));
        Assert.Equal("ddffb6", Hex(TextureDropIn.ColorForName("firtree1")));
        Assert.Equal("c9d0ff", Hex(TextureDropIn.ColorForName("grass1")));
        // Case and extension are not part of the identity: the material's stored name is a
        // truncated, arbitrarily-cased version of the PNG's.
        Assert.Equal(TextureDropIn.ColorForName("lkzepskin"), TextureDropIn.ColorForName("LKZepSkin"));
    }

    [Fact]
    public void EveryCensusColourIsFullBrightnessAndFarFromGrey()
    {
        for (int i = 0; i < 1000; i++)
        {
            var c = TextureDropIn.ColorForName($"probe_texture_{i}");
            Assert.True(c.R8 == 255 || c.G8 == 255 || c.B8 == 255, $"probe_texture_{i} is not full brightness: {Hex(c)}");
            // Greyness is a LINEAR-space property, because that is where the classifier measures:
            // one channel must sit at most 0.9 of the brightest, which is 0.1 of chromaticity,
            // twice the whole match tolerance away from white.
            var lin = c.SrgbToLinear();
            float max = System.Math.Max(lin.R, System.Math.Max(lin.G, lin.B));
            float min = System.Math.Min(lin.R, System.Math.Min(lin.G, lin.B));
            Assert.True(min / max <= 0.91f, $"probe_texture_{i} is nearly grey in linear space: {Hex(c)}");
        }
    }

    [Fact]
    public void CollisionsAreRareEnoughToBeReportableRatherThanRoutine()
    {
        // Locks the low measured collision rate; a palette shrink would blow straight through it.
        var seen = new System.Collections.Generic.HashSet<string>();
        for (int i = 0; i < 1000; i++)
        {
            seen.Add(Hex(TextureDropIn.ColorForName($"probe_texture_{i}")));
        }
        Assert.True(seen.Count >= 985, $"only {seen.Count} distinct colours for 1000 names");
    }

    /// <summary>A borrowed texture comes in with its authored levels where the archive lacks it, and a name both
    /// hold keeps the archive's own record.</summary>
    [Fact]
    public void ABorrowedTextureFillsOnlyWhatTheArchiveLacks()
    {
        using var archive = new TextureArchive(DecalSet());
        var donor = new TextureSet("c1/rtexture15", System.Array.ConvertAll(new[] { "probe_plain", "tarmac01", "tarmac01_1" },
            n => new TextureImage(n, null, 1, 1, AlphaClass.Full, 4, false, new byte[3])));
        var own = archive.Lookup("probe_plain");

        Assert.Equal(1, archive.AddBorrowed(donor, new[] { "probe_plain.tif", "tarmac01.tif", "absent.tif" }));
        Assert.Same(own, archive.Lookup("probe_plain"));
        Assert.Same(donor.Find("tarmac01"), archive.Lookup("tarmac01.tif"));
        Assert.Same(donor.Find("tarmac01_1"), archive.Lookup("tarmac01_1"));
        Assert.True(archive.IsAdditive("tarmac01"));
        Assert.Null(archive.Lookup("absent"));

        // A paint's texture takes the name over.
        Assert.Equal(1, archive.AddBorrowed(donor, new[] { "probe_plain" }, takeOver: true));
        Assert.Same(donor.Find("probe_plain"), archive.Lookup("probe_plain"));
    }

    private static TextureSet DecalSet() => Set(
        ("00probe_zero", AlphaClass.None, 0),
        ("07probe_mark", AlphaClass.None, 0),
        ("21probe_star", AlphaClass.None, 0),
        ("21probe_star_1", AlphaClass.None, 0),   // the half-size LOD twin, not the decal
        ("213probe_notadecal", AlphaClass.None, 0),
        ("probe_plain", AlphaClass.None, 0));

    // One texture per render-flags word the extraction spelled: None, Vertical (1), Horizontal (2),
    // Both, and the raw 4, 7 and 8.
    private static TextureSet FlagSet() => Set(
        ("probe_none", AlphaClass.None, 0),
        ("probe_vertical", AlphaClass.None, 1),
        ("probe_horizontal", AlphaClass.None, 2),
        ("probe_both", AlphaClass.None, 3),
        ("probe_unk4", AlphaClass.None, 4),
        ("probe_unk7", AlphaClass.None, 7),
        ("probe_unk8", AlphaClass.None, 8));

    // One texture per alpha class and render-flags pairing the upload branches on.
    private static TextureSet UploadSet() => Set(
        ("probe_full", AlphaClass.Full, 0),
        ("probe_full_add", AlphaClass.Full, 4),
        ("probe_full_unk8", AlphaClass.Full, 8),
        ("probe_simple", AlphaClass.Simple, 0),
        ("probe_opaque", AlphaClass.None, 0));

    // One-texel records: nothing here builds an image.
    private static TextureSet Set(params (string Name, AlphaClass Alpha, int Flags)[] textures) =>
        new("probe", System.Array.ConvertAll(textures, t => new TextureImage(t.Name, null, 1, 1, t.Alpha, t.Flags, false, new byte[3])));

    private static string Hex(Godot.Color c) => $"{c.R8:x2}{c.G8:x2}{c.B8:x2}";
}
