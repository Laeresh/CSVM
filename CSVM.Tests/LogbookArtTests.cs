using System.IO;
using System.Text.Json;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The career logbook's committed art in <c>CSVM/data/logbook</c>. Every slot <c>slots.json</c> lists is loose art: a
/// PNG with its own alpha at twice its authored size per frame.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class LogbookArtTests
{
    /// <summary>Each listed file exists, decodes, carries an alpha channel and is scale times its authored frame, its
    /// frames side by side.</summary>
    [Fact]
    public void EverySlot_IsAnAlphaPngAtTwiceItsAuthoredSize()
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "logbook");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "slots.json")));
        int scale = doc.RootElement.GetProperty("scale").GetInt32();
        Assert.Equal(2, scale);
        var slots = doc.RootElement.GetProperty("slots");
        Assert.NotEqual(0, slots.GetArrayLength());
        foreach (var slot in slots.EnumerateArray())
        {
            string file = slot.GetProperty("file").GetString()!;
            Assert.EndsWith(".png.bin", file);
            byte[] bytes = File.ReadAllBytes(Path.Combine(folder, file));

            // IHDR's colour type 6 is truecolour with alpha: no sibling mask is needed.
            Assert.True(bytes.Length > 25 && bytes[25] == 6, $"{file} is not an RGBA PNG");
            var image = PngImage.Decode(bytes);
            Assert.True(image != null, $"{file} does not decode");
            Assert.Equal(4, slot.GetProperty("body").GetArrayLength());
            int frames = slot.GetProperty("frames").GetInt32();
            Assert.Equal((scale * slot.GetProperty("width").GetInt32() * frames, scale * slot.GetProperty("height").GetInt32()), (image!.Width, image.Height));
        }
    }
}
