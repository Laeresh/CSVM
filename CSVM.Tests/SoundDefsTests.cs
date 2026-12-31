using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The sounds.json front-end (<c>docs/formats/sounds.md</c>): the <c>SETS</c> flag/value grammar
/// and the <c>SOUND_GROUPS</c> weighted picker, including its <c>DYNAMIC_WEIGHTS</c> recency
/// memory. Input is <c>fixtures/zrdr/sounds.zrd.json</c>.
/// </summary>
public class SoundDefsTests
{
    private static ZrdrSet FixtureDir => TestZrdr.Fixture("zrdr");

    [Fact]
    public void EverySetsBlockContributesItsEntries()
    {
        var defs = Defs();
        Assert.Equal(5, defs.Count);
        Assert.Contains("snd_probe_second", defs.Keys); // from the second SETS block
    }

    [Fact]
    public void BareFlagsAndValueKeysAreReadFromOneEntry()
    {
        var def = Defs()["snd_probe_loop"];
        Assert.Equal("probe_loop.wav", def.WavName);
        Assert.True(def.Looped);
        Assert.True(def.Is3D);
        Assert.False(def.Frequency);
        Assert.Equal(50f, def.RangeMin);
        Assert.Equal(400f, def.RangeMax);
        Assert.Equal(0.75f, def.Volume);
    }

    // The original's loader sets one positional bit for 3D or RANGE; no shipped entry has RANGE alone.
    [Fact]
    public void RangeWithoutThe3DFlagIsPositional()
    {
        var def = Defs()["snd_probe_rangeonly"];
        Assert.True(def.Is3D);
        Assert.Equal(60f, def.RangeMin);
        Assert.Equal(500f, def.RangeMax);
    }

    [Fact]
    public void AnEntryWithNoFlagsKeepsTheDefaults()
    {
        var def = Defs()["snd_probe_oneshot"];
        Assert.False(def.Looped);
        Assert.False(def.Is3D);
        Assert.Equal(130f, def.RangeMin);
        Assert.Equal(1020f, def.RangeMax);
        Assert.Equal(1f, def.Volume);
    }

    [Fact]
    public void UnmappedFlagsAreIgnoredWithoutDisturbingTheOnesAfterThem()
    {
        // SFX / PURGEABLE carry no behaviour here; FREQUENCY sits before them.
        var def = Defs()["snd_probe_pitched"];
        Assert.True(def.Frequency);
        Assert.False(def.Looped);
    }

    [Fact]
    public void QueueMarksARadioLineAndNeverCoexistsWith3D()
    {
        var defs = Defs();
        Assert.Equal(45f, defs["snd_probe_pitched"].QueueSeconds);
        Assert.True(defs["snd_probe_pitched"].Queued);
        Assert.False(defs["snd_probe_loop"].Queued);
        Assert.False(defs["snd_probe_oneshot"].Queued);
    }

    [Fact]
    public void LookupIsCaseInsensitive()
    {
        Assert.True(Defs().ContainsKey("SND_PROBE_LOOP"));
    }

    [Fact]
    public void GroupMembersDefaultToWeightOneAndExplicitWeightsAreRead()
    {
        var groups = Groups();
        Assert.Equal(new[] { 1f, 1f }, Weights(groups["probe_plain_sg"]));
        Assert.Equal(new[] { 0f, 1f }, Weights(groups["probe_weighted_sg"]));
    }

    [Fact]
    public void ACategoryTokenIsNotMistakenForAMember()
    {
        // "MUSIC" is a marker; its members still follow.
        var group = Groups()["probe_music_sg"];
        Assert.Single(group.Members);
        Assert.Equal("snd_probe_oneshot", group.Members[0].Name);
    }

    [Fact]
    public void ADialogueChainIsKeptAsAnOrderedLineListWithNoWeightedMember()
    {
        var group = Groups()["probe_dialogue_sg"];
        Assert.Empty(group.Members);
        var chain = Assert.Single(group.Chains);
        Assert.Equal(new[] { "snd_probe_oneshot", "snd_probe_second", "snd_probe_loop" }, chain);
    }

    [Fact]
    public void AGroupWithNeitherMembersNorChainsIsNotRegistered()
    {
        Assert.DoesNotContain("probe_empty_sg", Groups().Keys);
    }

    [Fact]
    public void AZeroWeightMemberIsNeverPicked()
    {
        var group = Groups()["probe_weighted_sg"];
        var rng = new Random(1);
        for (int i = 0; i < 50; i++)
        {
            Assert.Equal("snd_probe_second", group.Pick(rng));
        }
    }

    [Fact]
    public void DynamicWeightsScalesDownTheMemberPickedLast()
    {
        // Equal weights, recency 0.5. The same roll (0.6 of the total) picks member 1 first
        //, total 2.0, roll 1.2 falls past member 0, and then member 0, because member 1's
        // weight has halved: total 1.5, roll 0.9 no longer clears member 0's full 1.0.
        var dynamic = Groups()["probe_dynamic_sg"];
        Assert.Equal(0.5f, dynamic.RecencyFactor);
        Assert.Equal("snd_probe_second", dynamic.Pick(new ConstantRandom(0.6)));
        Assert.Equal("snd_probe_oneshot", dynamic.Pick(new ConstantRandom(0.6)));

        // The control: without DYNAMIC_WEIGHTS the identical rolls repeat the same member.
        var plain = Groups()["probe_plain_sg"];
        Assert.Equal(1f, plain.RecencyFactor);
        Assert.Equal("snd_probe_second", plain.Pick(new ConstantRandom(0.6)));
        Assert.Equal("snd_probe_second", plain.Pick(new ConstantRandom(0.6)));
    }

    [Fact]
    public void TheSwapBlockMapsAHostsNamedSoundToItsReplacement()
    {
        var blocks = Blocks("""{ "swap": { "SpruceGoose": { "snd_zepengine": "snd_spruce_loop" } } }""", out var problems);
        Assert.Empty(problems);
        Assert.Equal("snd_spruce_loop", blocks.Swaps["sprucegoose"]["SND_ZEPENGINE"]);
        Assert.Empty(Blocks("""{ "volume": { "snd_x": 2 } }""", out _).Swaps);
    }

    [Fact]
    public void AMalformedSwapEntryIsNamedAndSkipped()
    {
        var blocks = Blocks("""{ "swap": { "goose": { "snd_a": 3, "snd_b": "snd_c" }, "barge": "snd_d" } }""", out var problems);
        Assert.Equal("snd_c", Assert.Single(blocks.Swaps["goose"]).Value);
        Assert.False(blocks.Swaps.ContainsKey("barge"));
        Assert.Equal(2, problems.Count);
    }

    [Fact]
    public void ALaterFileReplacesAnEarlierOnesEntryOfTheSameKey()
    {
        var blocks = new EnhancedSoundBlocks();
        var problems = new List<string>();
        SoundDefs.ReadBlocks(Encoding.UTF8.GetBytes("""{ "volume": { "snd_a": 2, "snd_b": 3 }, "swap": { "h": { "snd_a": "snd_b" } } }"""), blocks, problems);
        SoundDefs.ReadBlocks(Encoding.UTF8.GetBytes("""{ "volume": { "SND_A": 0.5 }, "swap": { "h": { "snd_a": "snd_c" } } }"""), blocks, problems);
        Assert.Empty(problems);
        Assert.Equal(0.5f, blocks.Scales[("volume", "snd_a")]);
        Assert.Equal(3f, blocks.Scales[("volume", "snd_b")]);
        Assert.Equal("snd_c", blocks.Swaps["h"]["snd_a"]);
    }

    // The shipped file carries the Goose's swap and its two sounds' factors at 1. A tuner's save
    // (EnhancedSoundTuning.WithValues) keeps every block it does not edit.
    [Fact]
    public void TheShippedFileCarriesTheGooseSwapAndASaveKeepsIt()
    {
        string shipped = File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "enhanced_sound.json"));
        foreach (string text in new[] { shipped, CSVM.Flight.Audio.EnhancedSoundTuning.WithValues(shipped, CSVM.Flight.Audio.EnhancedSoundTuning.Neutral) })
        {
            var blocks = Blocks(text, out var problems);
            Assert.Empty(problems);
            Assert.Equal("snd_spruce_loop", blocks.Swaps["sprucegoose"]["snd_zepengine"]);
            Assert.Equal("snd_spruce_start", blocks.Swaps["sprucegoose"]["snd_propstart"]);
            foreach (string block in new[] { "volume", "range" })
            {
                Assert.Equal(1f, blocks.Scales[(block, "snd_spruce_loop")]);
                Assert.Equal(1f, blocks.Scales[(block, "snd_spruce_start")]);
            }
        }
    }

    // The original's level callback gives a definition with no VOICE, MUSIC or SFX flag the Voice
    // level. Among the shipped flat, unqueued definitions those are the briefings and the launch
    // cutscenes' lines; every positional definition and every cockpit engine loop carries SFX.
    [ExtractedDataFact]
    public void TheShippedFlagsPickEachDefinitionsBus()
    {
        var defs = SoundDefs.Load(TestZrdr.Root);
        Assert.All(defs.Values.Where(d => d.Is3D), d => Assert.Equal(AudioBuses.Effects, d.Bus));
        Assert.All(defs.Values.Where(d => d.Name.EndsWith("_cp", StringComparison.Ordinal)),
            d => Assert.Equal(AudioBuses.Effects, d.Bus));
        var flatVoice = defs.Values.Where(d => !d.Is3D && !d.Queued && d.Bus == AudioBuses.Voice)
            .Select(d => d.Name).ToList();
        Assert.Equal(29, flatVoice.Count);
        Assert.All(flatVoice, n => Assert.Matches("^(briefing_c\\dm\\d|snd_scene[1-5])$", n));
        Assert.Equal(AudioBuses.Effects, defs["snd_select"].Bus);
        Assert.Equal(AudioBuses.Voice, defs["snd_pickup_missed"].Bus);
        Assert.Equal(AudioBuses.Music, defs["snd_battle1"].Bus);
    }

    private static EnhancedSoundBlocks Blocks(string json, out List<string> problems)
    {
        var blocks = new EnhancedSoundBlocks();
        problems = new List<string>();
        SoundDefs.ReadBlocks(Encoding.UTF8.GetBytes(json), blocks, problems);
        return blocks;
    }

    private static Dictionary<string, SoundDef> Defs() => SoundDefs.Load(FixtureDir);

    private static Dictionary<string, SoundGroup> Groups() => SoundDefs.LoadGroups(FixtureDir);

    private static float[] Weights(SoundGroup group)
    {
        var weights = new float[group.Members.Count];
        for (int i = 0; i < group.Members.Count; i++)
        {
            weights[i] = group.Members[i].Weight;
        }
        return weights;
    }

    // A die that always shows the same face, so a pick is a statement about the
    // weights rather than about the RNG.
    private sealed class ConstantRandom : Random
    {
        private readonly double _value;

        public ConstantRandom(double value) => _value = value;

        public override double NextDouble() => _value;
    }
}
