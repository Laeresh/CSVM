using System.Collections.Generic;
using CSVM.Mech3.Files;
using Xunit;

namespace CSVM.Tests;

/// <summary>A compiled call's callee ends with its caller only when its slot names a
/// <c>LOCAL_NAME</c> connector. Decode: docs/org/sequences.md, "Stopping a caller".</summary>
[Trait("Tier", "Quick")]
public class CallTableStopTests
{
    [Fact]
    public void OnlyALocalNameEntryStopsItsCallee()
    {
        var def = AnimDefinition.Parse(new AnimData(new Dictionary<string, object?>
        {
            ["name"] = "camera1",
            ["anim_name"] = "intro",
            ["anim_refs"] = new List<object?>
            {
                Ref("CallObjectConnector", "letterbox"),
                Ref("CallAnimation", "splash"),
            },
            ["sequences"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["events"] = new List<object?>
                    {
                        Call("letterbox", ("wait_for_raw", 0.0)),
                        Call("splash", ("wait_for_completion", 1.0)),
                        Call("props", ("wait_for_raw", null)),
                    },
                },
            },
        }), "test");
        var events = def.Sequences[0].Events;
        Assert.Equal(new[] { true, false, false }, events.ConvertAll(e => e.StopsWithCaller));
        Assert.True(events[1].WaitsForCompletion);
    }

    private static Dictionary<string, object?> Ref(string kind, string name) => new()
    {
        [kind] = new Dictionary<string, object?> { ["name"] = name },
    };

    private static Dictionary<string, object?> Call(string name, (string Key, object? Value) slot) => new()
    {
        ["data"] = new Dictionary<string, object?>
        {
            ["CallAnimation"] = new Dictionary<string, object?> { ["name"] = name, [slot.Key] = slot.Value },
        },
    };
}
