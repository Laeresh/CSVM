using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Mech3.Files;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The career logbook's committed art in <c>CSVM/data/logbook</c>. Every slot <c>slots.json</c> lists is loose art: a
/// PNG with its own alpha at twice its authored size per frame. A frame strip is at its own scale.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class LogbookArtTests
{
    /// <summary>Each listed file exists, decodes, carries an alpha channel and is scale times its authored frame, its
    /// frames side by side. A strip's scale, 1, is its own. Outside the object its ground is clear.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void EverySlot_IsAnAlphaPngAtItsScale()
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "logbook");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "slots.json")));
        int fileScale = doc.RootElement.GetProperty("scale").GetInt32();
        Assert.Equal(2, fileScale);
        var slots = doc.RootElement.GetProperty("slots");
        Assert.NotEqual(0, slots.GetArrayLength());
        foreach (var slot in slots.EnumerateArray())
        {
            string file = slot.GetProperty("file").GetString()!;
            Assert.EndsWith(".png.bin", file);
            byte[] bytes = File.ReadAllBytes(Path.Combine(folder, file));

            // IHDR's colour type 6 is truecolour with alpha, so no sibling mask is needed. The browser writes a wholly
            // opaque picture (the table) as type 2.
            Assert.True(bytes.Length > 25 && bytes[25] is 2 or 6, $"{file} is not an RGB or RGBA PNG");
            var image = PngImage.Decode(bytes);
            Assert.True(image != null, $"{file} does not decode");
            Assert.Equal(4, slot.GetProperty("body").GetArrayLength());
            int frames = slot.GetProperty("frames").GetInt32();
            int scale = slot.TryGetProperty("scale", out var own) ? own.GetInt32() : fileScale;
            Assert.True(scale == fileScale || slot.GetProperty("file").GetString() is "log_open.png.bin" or "leaf_turn.png.bin" or "sheet_flip.png.bin", $"{file} has a scale of its own");
            int width = slot.GetProperty("width").GetInt32();
            Assert.Equal((scale * width * frames, scale * slot.GetProperty("height").GetInt32()), (image!.Width, image.Height));

            // Outside the object the ground is clear: a frame's top-left pixel, when the body leaves it, has alpha 0.
            var body = slot.GetProperty("body");
            if (body[0].GetDouble() >= 1 && body[1].GetDouble() >= 1)
            {
                for (int f = 0; f < frames; f++)
                {
                    Assert.True(image.Rgba[(f * scale * width * 4) + 3] == 0, $"{file} frame {f}: the corner outside the body is not transparent");
                }
            }
        }
    }

    /// <summary>Each strip holds the frames its motion plays, the flip one more for its held end. Its row stays within the
    /// 16,384 px a GPU's texture takes.</summary>
    [Theory]
    [InlineData("log_open", LogbookMotion.OpenFrames)]
    [InlineData("leaf_turn", LogbookMotion.TurnFrames)]
    [InlineData("sheet_flip", LogbookMotion.FlipFrames + 1)]
    public void AStrip_HoldsTheFramesItsMotionPlays_InOneTextureRow(string name, int frames)
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "logbook");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "slots.json")));
        var strip = doc.RootElement.GetProperty("slots").EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);
        Assert.Equal(frames, strip.GetProperty("frames").GetInt32());
        Assert.InRange(strip.GetProperty("scale").GetInt32() * strip.GetProperty("width").GetInt32() * frames, 1, 16384);
    }

    /// <summary>The cutaway's highlight frames stand in the game's module order, so the Zeppelin tab draws module n's frame n.</summary>
    [Fact]
    public void TheZeppelinHighlights_FollowTheModulesOrder()
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "logbook");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "slots.json")));
        var highlight = doc.RootElement.GetProperty("slots").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "zeppelin_highlight");
        Assert.Equal(System.Enum.GetValues<CSVM.Session.Career.ZeppelinModule>().Select(m => CSVM.UI.Menu.Original.CareerWords.Words(m)),
            highlight.GetProperty("frameNames").EnumerateArray().Select(n => n.GetString()));
    }
}
