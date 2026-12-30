using System.Linq;
using System.Text.Json;
using CSVM.Mech3;
using Xunit;

namespace CSVM.Tests;

/// <summary>The shader warm list keeps what a load wore first and ages the rest by one load. An entry
/// past the idle limit drops, so a stale generator's texts leave the launch compile.</summary>
public class ShaderWarmListTests
{
    [Fact]
    public void WornTextsLeadAndTheRestAgeOut()
    {
        var list = new[]
        {
            new ShaderTwins.WarmEntry("bias", "a", ShaderTwins.WarmListIdleLimit - 1),
            new ShaderTwins.WarmEntry("bias", "b", 0),
            new ShaderTwins.WarmEntry("fade-twin", "c", ShaderTwins.WarmListIdleLimit),
        };

        var aged = ShaderTwins.Aged(list, new[] { "b" });

        Assert.Equal(new[] { "b", "a" }, aged.Select(e => e.Text));
        Assert.Equal(new[] { 0, ShaderTwins.WarmListIdleLimit }, aged.Select(e => e.Idle));
        Assert.Equal("bias", aged[0].Family);
    }

    [Fact]
    public void TextsHandedOutAfterTheLoadAreListedAtIdleZeroWithoutAgingTheRest()
    {
        var list = new[]
        {
            new ShaderTwins.WarmEntry("bias", "a", 3),
            new ShaderTwins.WarmEntry("world", "b", 5),
        };
        var late = new System.Collections.Generic.Dictionary<string, string> { ["b"] = "other", ["fade"] = "fade-twin" };

        var touched = ShaderTwins.Touched(list, late);

        Assert.Equal(new[] { "b", "fade", "a" }, touched.Select(e => e.Text));
        Assert.Equal(new[] { 0, 0, 3 }, touched.Select(e => e.Idle));
        Assert.Equal(new[] { "world", "fade-twin", "bias" }, touched.Select(e => e.Family));
    }

    [Fact]
    public void TheFileKeepsOneListPerModeAndAListOfNoModeIsNotRead()
    {
        var original = new[] { new ShaderTwins.WarmEntry("world", "a", 1) };
        var enhanced = new[] { new ShaderTwins.WarmEntry("world", "b", 0) };
        string file = JsonSerializer.Serialize(new ShaderTwins.WarmLists().With(false, original).With(true, enhanced));

        var read = JsonSerializer.Deserialize<ShaderTwins.WarmLists>(file)!;

        Assert.Equal(original, read.For(enhanced: false));
        Assert.Equal(enhanced, read.For(enhanced: true));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ShaderTwins.WarmLists>(JsonSerializer.Serialize(original)));
    }
}
