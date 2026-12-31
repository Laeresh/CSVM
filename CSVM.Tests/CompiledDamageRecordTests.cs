using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using Xunit;

namespace CSVM.Tests;

/// <summary>The compiled loader reads the <c>+0xd4</c> damage record before the sequence array, and
/// the extraction reads the array first. So with an <c>unknown_seq</c>, the first listed sequence is
/// the damage record and <c>unknown_seq</c> is the array's last. Decode: docs/org/sequences.md,
/// "The index is the authored ordinal".</summary>
[Trait("Tier", "Quick")]
public class CompiledDamageRecordTests
{
    [Fact]
    public void UnknownSeqIsTheArraysLastAndTheFirstListedIsTheDamageRecord()
    {
        var def = AnimDefinition.Parse(new AnimData(new Dictionary<string, object?>
        {
            ["name"] = "h2twr",
            ["health"] = 60.0,
            ["sequences"] = new List<object?> { Seq("DAMAGE_SEQUENCE", "Initial"), Seq("destroy_h2twr", "Initial") },
            ["unknown_seq"] = Seq("h2twr_puffer2", "OnCall"),
        }), "test");

        Assert.Equal(new[] { "destroy_h2twr", "h2twr_puffer2", "DAMAGE_SEQUENCE" }, def.Sequences.Select(s => s.Name));
        Assert.True(def.Sequences[1].OnCallOnly);
        Assert.True(def.Sequences[2].OnCallOnly); // no start runs the damage record
    }

    [Fact]
    public void WithoutUnknownSeqTheListIsTheWholeArray()
    {
        var def = AnimDefinition.Parse(new AnimData(new Dictionary<string, object?>
        {
            ["name"] = "door",
            ["sequences"] = new List<object?> { Seq("open", "Initial"), Seq("close", "OnCall") },
        }), "test");

        Assert.Equal(new[] { "open", "close" }, def.Sequences.Select(s => s.Name));
        Assert.False(def.Sequences[0].OnCallOnly);
    }

    private static Dictionary<string, object?> Seq(string name, string state) => new()
    {
        ["name"] = name,
        ["seq_state"] = state,
        ["events"] = new List<object?>(),
    };
}
