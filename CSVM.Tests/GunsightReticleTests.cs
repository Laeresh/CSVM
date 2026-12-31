using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The stereo interior's reflex sight (<see cref="GunsightReticle"/>). Each player airframe carries one
/// sight glass polygon with affine UVs. Its texture splits into the glass, kept at its depth, and the
/// reticle, drawn at infinity on the guns' line.
/// </summary>
public class GunsightReticleTests
{
    private static readonly Lazy<GameZ> Planes = new(() =>
        GameZ.Load(SessionPaths.PreferUnzipped(Path.Combine(TestData.ExtractedRoot!, "planes.zip"))));

    /// <summary>The eleven player airframes, all of which carry the one glass.</summary>
    public static TheoryData<string> Airframes => new()
    {
        "player_bhawk", "player_pfighter", "player_fury", "player_warhawk", "player_autogyro", "player_avenger",
        "player_balmoral", "player_brigand", "player_fbrand", "player_kestrel", "player_peacemaker",
    };

    [ExtractedDataTheory]
    [MemberData(nameof(Airframes))]
    public void EachInteriorCarriesOneGlassWhoseUvsTheLookReproduces(string plane)
    {
        var gamez = Planes.Value;
        var root = gamez.FindByName(plane) ?? throw new InvalidOperationException($"{plane} not in planes.zbd");
        GameZNode? interior = null;
        foreach (int child in root.Children)
        {
            if (gamez.Nodes[child].Name.Equals("cockpit1", StringComparison.OrdinalIgnoreCase))
            {
                interior = gamez.Nodes[child];
            }
        }

        var glasses = GunsightReticle.Find(gamez, interior!);
        var glass = Assert.Single(glasses);
        var look = GunsightReticle.Look.For(glass.Corners, glass.Uvs);
        Assert.NotNull(look);
        // Within a tenth of a 128-texel step: the Hoplite's strip authors its middle pair 0.0006 off.
        for (int k = 0; k < glass.Corners.Count; k++)
        {
            Assert.True(look!.Value.At(glass.Corners[k]).DistanceTo(glass.Uvs[k]) < 1e-3f, $"{plane} corner {k} off its UV");
            Assert.True(Mathf.Abs(look.Value.N.Dot(glass.Corners[k]) - look.Value.H) < 1e-3f, $"{plane} corner {k} off the plane");
            Assert.True(glass.Corners[k].Z < 0f, $"{plane} corner {k} is not ahead of the eye");
        }
    }

    [ExtractedDataFact]
    public void TheShippedGlassTextureSplitsIntoTheReticleAlone()
    {
        var png = ReadTexture("cockpit6.png");
        var image = PngImage.Decode(png) ?? throw new InvalidOperationException("cockpit6.png did not decode");
        int count = GunsightReticle.Split(image.Rgba, image.Width, image.Height, out var glass, out var reticle, out byte tint);
        var mask = GunsightReticle.ReticleMask(image.Rgba, image.Width, image.Height, out _);

        Assert.Equal(38, tint);
        Assert.Equal(902, count);
        int w = image.Width;
        Assert.True(mask[(62 * w) + 65], "the centre cross is reticle");
        Assert.False(mask[(125 * w) + 64], "the sight body stays on the glass");
        Assert.False(mask[(2 * w) + 2], "a frame corner stays on the glass");
        for (int i = 0; i < mask.Length; i++)
        {
            Assert.Equal(mask[i] ? tint : image.Rgba[(4 * i) + 3], glass![(4 * i) + 3]);
            Assert.Equal(mask[i] ? image.Rgba[(4 * i) + 3] : (byte)0, reticle![(4 * i) + 3]);
        }

        // The red index mark atop the ring, which the headset draws over the scene, and the scale's centre.
        var mark = GunsightReticle.IndexMark(image.Rgba, mask);
        int marked = 0;
        for (int i = 0; i < mark.Length; i++)
        {
            if (mark[i])
            {
                marked++;
                Assert.InRange(i % w, 62, 68);
                Assert.InRange(i / w, 1, 4);
            }
        }

        // The ring's extents, and a window holding tint and reticle alone: the glass's fixed measurements.
        var lit = Enumerable.Range(0, mask.Length).Where(i => mask[i]).ToList();
        Assert.Equal(GunsightReticle.RingUv.X * w, (lit.Max(i => i % w) + 1 - lit.Min(i => i % w)) / 2f, 1.5f);
        Assert.Equal(GunsightReticle.RingUv.Y * w, lit.Max(i => i / w) + 1 - 62.5f, 1.5f);
        for (int i = 0; i < mask.Length; i++)
        {
            // The sight body's two horns stand in the window's lower corners, from row 115.
            var uv = new Vector2(((i % w) + 0.5f) / w, ((i / w) + 0.5f) / w);
            if (i / w < 115 && GunsightReticle.Sight.Clearance(uv, new Vector2(1.34f, 1f)) > 0f)
            {
                Assert.True(mask[i] || Math.Abs(image.Rgba[(4 * i) + 3] - tint) <= GunsightReticle.TintTolerance, $"texel {i % w}, {i / w} is frame or sight body");
            }
        }

        Assert.Equal(20, marked);
        Assert.Equal(new Vector2(65.5f / 128f, 62.5f / 128f), GunsightReticle.Centre(mask, w, image.Height));
    }

    [Fact]
    public void OnlyARedReticleTexelIsTheIndexMark()
    {
        // Red, a white line, red off the reticle, and a dull red just under the margin.
        byte[] rgba = { 247, 36, 0, 255, 255, 255, 255, 255, 247, 36, 0, 255, 120, 80, 80, 255 };
        var mark = GunsightReticle.IndexMark(rgba, new[] { true, true, false, true });
        Assert.Equal(new[] { true, false, false, false }, mark);
    }

    [Fact]
    public void TheCentreIsWhereTheCrossesLinesMeet()
    {
        const int size = 9;
        var mask = new bool[size * size];
        for (int k = 1; k < size - 1; k++)
        {
            mask[(3 * size) + k] = true; // the horizontal line on row 3
            mask[(k * size) + 5] = true; // the vertical line on column 5
        }

        mask[(7 * size) + 1] = true; // a stray texel
        Assert.Equal(new Vector2(5.5f / size, 3.5f / size), GunsightReticle.Centre(mask, size, size));
    }

    [Fact]
    public void TheReticleIsTheCentreGroupAndEveryGroupClearOfTheEdge()
    {
        const int size = 16;
        var rgba = new byte[size * size * 4];
        void Alpha(int x, int y, byte a) => rgba[(4 * ((y * size) + x)) + 3] = a;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool ring = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                Alpha(x, y, ring ? (byte)128 : (byte)40);
            }
        }

        for (int k = 4; k <= 11; k++)
        {
            Alpha(k, 7, 200); // the cross
            Alpha(7, k, 200);
        }

        Alpha(10, 3, 200); // a mark clear of the edge
        for (int x = 3; x <= 12; x++)
        {
            Alpha(x, 14, 255); // the sight body, on the second ring
        }

        Assert.Equal(15 + 1, GunsightReticle.Split(rgba, size, size, out _, out _, out byte tint));
        Assert.Equal(40, tint);
    }

    [Fact]
    public void AHeadMovedInsideTheGlassLosesTheMarksClearanceByThatMuch()
    {
        // Units are millimetres, a 200 mm pane 450 mm ahead with the eye level with its middle.
        var sight = GunsightReticle.Sight.For(Pane(200f, 200f, -100f, 450f), Vector3.Zero)!.Value;
        Assert.Equal(Vector3.Forward, sight.Aim);
        Assert.Equal(450f, sight.Distance(Vector3.Zero), 3);

        float seated = sight.Margin(new Vector3(20f, 0f, 0f), 0.001f);
        Assert.Equal(0.030f, seated - sight.Margin(new Vector3(50f, 0f, 0f), 0.001f), 5);
        Assert.Equal(sight.Margin(new Vector3(50f, 0f, 0f), 0.001f), sight.Margin(new Vector3(-50f, 0f, 0f), 0.001f), 5);
        // A head back from the glass sees the mark cover more of it.
        Assert.True(sight.Margin(new Vector3(20f, 0f, 60f), 0.001f) < seated);
        // The mark's edge has left the window, and a head past the glass sees none.
        Assert.True(sight.Margin(new Vector3(95f, 0f, 0f), 0.001f) < 0f);
        Assert.Equal(float.NegativeInfinity, sight.Margin(new Vector3(0f, 0f, -460f), 0.001f));
        // The window's cut corner ends the box before either edge does.
        Assert.True(sight.Margin(new Vector3(70f, 70f, 0f), 0.001f) < sight.Margin(new Vector3(70f, 0f, 0f), 0.001f));
    }

    [Theory]
    [InlineData(85f, 64f, -33f, 0f)]
    [InlineData(200f, 170f, -85f, 0f)]
    [InlineData(89f, 64f, -32f, -50f)]
    public void AStockGlassIsEnlargedJustUntilTheEyeBoxHolds(float width, float height, float foot, float seatY)
    {
        var glass = Pane(width, height, foot, 440f);
        var seat = new Vector3(0f, seatY, 0f);
        var (scale, drop) = GunsightReticle.Fit(glass, Vector3.Zero, seat, 0.001f, 60f);
        Assert.InRange(scale, 1f, GunsightReticle.MaxGlassScale);
        Assert.InRange(drop, 0f, 90f);

        float Worst(float by)
        {
            var box = GunsightReticle.Bounds(glass.Corners);
            var corners = new List<Vector3>();
            foreach (var corner in glass.Corners)
            {
                corners.Add(GunsightReticle.Placed(corner, box, by, drop));
            }

            var sight = GunsightReticle.Sight.For(glass with { Corners = corners }, Vector3.Zero)!.Value;
            float reach = GunsightReticle.EyeBoxM * 1000f;
            return Math.Min(sight.Margin(seat, 0.001f),
                Math.Min(sight.Margin(seat + new Vector3(reach, 0f, 0f), 0.001f), sight.Margin(seat + new Vector3(0f, reach, 0f), 0.001f)));
        }

        Assert.True(Worst(scale) >= GunsightReticle.FadeM - 1e-5f, $"{scale}: {Worst(scale)}");
        Assert.True(scale == 1f || Worst(scale - 0.05f) < GunsightReticle.FadeM);
    }

    [Fact]
    public void AGlassOffTheGunsLineKeepsTheDirectionOfItsOwnCross()
    {
        var sight = GunsightReticle.Sight.For(Pane(100f, 100f, 50f, 400f), Vector3.Zero)!.Value;
        Assert.True(sight.Aim.Y > 0.2f);
        var at = sight.Glass.At(sight.Aim * sight.Distance(Vector3.Zero));
        Assert.True(at.DistanceTo(new Vector2(65.5f / 128f, 62.5f / 128f)) < 1e-4f);
    }

    [Fact]
    public void OnlyTheSightGlassTexturesAreGlass()
    {
        Assert.True(GunsightReticle.IsGlass("cockpit6.tif"));
        Assert.True(GunsightReticle.IsGlass("CROSSHAIR.tif"));
        Assert.True(GunsightReticle.IsGlass("cockpit6"));
        Assert.False(GunsightReticle.IsGlass("cockpit60.tif"));
        Assert.False(GunsightReticle.IsGlass("cockpit7.tif"));
    }

    // The sight glass texture from C1's archive as the game reads it (SessionPaths.ChapterTextures).
    private static byte[] ReadTexture(string name)
    {
        string archive = SessionPaths.ChapterTextures(TestData.ExtractedRoot!, "C1");
        if (Directory.Exists(archive))
        {
            return File.ReadAllBytes(Path.Combine(archive, name));
        }

        using var zip = ZipFile.OpenRead(archive);
        var entry = zip.GetEntry(name) ?? throw new FileNotFoundException(name, archive);
        using var stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // A width by height pane ahead units down -Z, its foot at foot, u left to right and v down it.
    private static GunsightReticle.Glass Pane(float width, float height, float foot, float ahead)
    {
        float x = width / 2f;
        return new GunsightReticle.Glass(
            new List<Vector3> { new(-x, foot, -ahead), new(x, foot, -ahead), new(x, foot + height, -ahead), new(-x, foot + height, -ahead) },
            new List<Vector2> { new(0f, 1f), new(1f, 1f), new(1f, 0f), new(0f, 0f) }, "cockpit6.tif");
    }
}
