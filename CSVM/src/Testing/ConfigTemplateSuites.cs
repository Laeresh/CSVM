using System.IO;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Testing;

/// <summary>The tuning template over the registry a real launch leaves behind, which holds the launcher's own
/// keys. A unit test sees only the keys of the modules it touches.</summary>
internal static class ConfigTemplateSuites
{
    [Suite("config-template",
        "The --dump-config template: the registry this launch filled is written as JSON that reads back, with "
        + "one value for every registered key")]
    internal static void ConfigTemplate(TestContext ctx)
    {
        string path = Path.Combine(ctx.ScratchDir, "config-template.json");
        Config.DumpConfig(path);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        int leaves = Leaves(doc.RootElement);
        ctx.Check(leaves == Config.RegisteredCount, $"the template holds every registered key leaves={leaves} registered={Config.RegisteredCount}");
        float scale = doc.RootElement.GetProperty("sound").GetProperty("rangeScale").GetSingle();
        ctx.Check(scale == Mech3.Files.SoundFalloff.DefaultRangeScale, $"a key the launcher reads itself carries its default sound.rangeScale={scale}");
    }

    private static int Leaves(JsonElement node)
    {
        int count = 0;
        foreach (var property in node.EnumerateObject())
        {
            count += property.Value.ValueKind == JsonValueKind.Object ? Leaves(property.Value) : 1;
        }

        return count;
    }
}
