using System.Collections.Generic;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Reduce Flashing word and the distance a gun round's light waits for. Engine-free; the
/// lights it keeps dark are pinned by the <c>in-flight-round-lights</c> engine suite.</summary>
[Trait("Tier", "Quick")]
public class ReduceFlashingSettingTests
{
    /// <summary>The flag beats the saved word, which beats the config key, then Off, under
    /// <c>--det</c> too. It is registered, so the options file, the page and the apply carry it.</summary>
    [Fact]
    public void TheFlagBeatsTheSavedWordAndOffIsTheFallback()
    {
        var lookup = ReduceFlashingSetting.Lookup;
        Assert.Equal(new[] { ReduceFlashingSetting.Off, ReduceFlashingSetting.On }, lookup.Words);
        Assert.Equal(new ResolvedWord(ReduceFlashingSetting.On, SettingSource.Flag),
            lookup.Resolve(ReduceFlashingSetting.On, ReduceFlashingSetting.Off, null, ReduceFlashingSetting.Default));
        Assert.Equal(new ResolvedWord(ReduceFlashingSetting.On, SettingSource.Saved),
            lookup.Resolve(null, ReduceFlashingSetting.On, ReduceFlashingSetting.Off, ReduceFlashingSetting.Default));
        Assert.Equal(ReduceFlashingSetting.Off, lookup.Fallback(new SettingContext(true, true, 1)).Word);
        Assert.Equal(ReduceFlashingSetting.Off, lookup.Fallback(new SettingContext(false, false, 1)).Word);
        Assert.False(lookup.EnhancedOnly);
        Assert.Equal("reduceFlashing", lookup.SavedField);
        Assert.Equal(ReduceFlashingSetting.On, SessionSpec.Parse(new[] { "--reduce-flashing=on" }).WordFlags[lookup]);
        Assert.Null(SessionSpec.Parse(new[] { "--reduce-flashing=dim" }).WordFlags[lookup]);
        Assert.Contains(lookup, WordSettings.All);
    }

    /// <summary>The word the resolve stores is what the lights read.</summary>
    [Fact]
    public void TheResolvedWordIsWhatTheLightsRead()
    {
        var lookup = ReduceFlashingSetting.Lookup;
        string before = ReduceFlashingSetting.Word;
        var context = new SettingContext(true, true, 1);
        try
        {
            lookup.ResolveFrom(ReduceFlashingSetting.On, null, context);
            Assert.True(ReduceFlashingSetting.Active);
            lookup.ResolveFrom(null, null, context);
            Assert.False(ReduceFlashingSetting.Active);
        }
        finally
        {
            lookup.ResolveFrom(before, null, context);
        }
    }

    /// <summary>A softened flash is dark at both ends of its own length, holds a third at the middle and
    /// is never brighter. One under 0.3 s peaks lower, so it rises no faster.</summary>
    [Fact]
    public void ASoftenedFlashSwellsOnceOverItsOwnLength()
    {
        Assert.Equal(0f, ReduceFlashingSetting.Swell(0f, 0.4f));
        Assert.Equal(0f, ReduceFlashingSetting.Swell(0.4f, 0.4f));
        Assert.Equal(1f / 3f, ReduceFlashingSetting.Swell(0.2f, 0.4f), 4);
        Assert.Equal(1f / 6f, ReduceFlashingSetting.Swell(0.1f, 0.4f), 4);
        Assert.Equal(ReduceFlashingSetting.Swell(0.1f, 0.4f), ReduceFlashingSetting.Swell(0.3f, 0.4f), 4);
        Assert.Equal(1f / 9f, ReduceFlashingSetting.Swell(0.05f, 0.1f), 4);
    }

    /// <summary>A screen flash's colour keeps its hue and opacity at a third of the brightness, and the
    /// smoke wash, darker already, is left alone.</summary>
    [Fact]
    public void AScreenFlashColourIsHeldToAThird()
    {
        var pink = ReduceFlashingSetting.Dim(new Color(1f, 0.5f, 0.5f, 0.9f));
        Assert.Equal(1f / 3f, pink.R, 4);
        Assert.Equal(1f / 6f, pink.G, 4);
        Assert.Equal(0.9f, pink.A, 4);
        var smoke = new Color(0.2f, 0.29f, 0.145f);
        Assert.Equal(smoke, ReduceFlashingSetting.Dim(smoke));
    }

    /// <summary>The sun's wash is where the sun puts it with the option off. On, it takes two seconds to
    /// its full opacity and as long back, whatever the sun does.</summary>
    [Fact]
    public void TheSunsWashCreepsWithTheOptionOn()
    {
        var lookup = ReduceFlashingSetting.Lookup;
        string before = ReduceFlashingSetting.Word;
        var context = new SettingContext(true, true, 1);
        try
        {
            lookup.ResolveFrom(ReduceFlashingSetting.Off, null, context);
            Assert.Equal(0.66f, LensFlareRig.WashStep(0f, 0.66f, 1f / 60f, shown: true));
            Assert.Equal(0.66f, LensFlareRig.WashStep(0f, 0.66f, 1f / 60f, shown: false));
            lookup.ResolveFrom(ReduceFlashingSetting.On, null, context);
            Assert.Equal(0.33f, LensFlareRig.WashStep(0f, 0.66f, 1f, shown: true), 4);
            Assert.Equal(0.66f, LensFlareRig.WashStep(0.5f, 0.66f, 1f, shown: true), 4);
            Assert.Equal(0.33f, LensFlareRig.WashStep(0.66f, 0f, 1f, shown: true), 4);
            Assert.Equal(0f, LensFlareRig.WashStep(0.66f, 0.66f, 1f / 60f, shown: false));
        }
        finally
        {
            lookup.ResolveFrom(before, null, context);
        }
    }

    /// <summary>An authored light's length runs from the event that switches it on to the one that
    /// switches it off, waits and run times included. An offset from the sequence's or the animation's
    /// start cuts into the ramp before it. One that loops or is never switched off is no flash.</summary>
    [Fact]
    public void AnAuthoredFlashIsALightItsOwnSequenceSwitchesOff()
    {
        Assert.Equal(0.6f, Length(Light(true), Ramp(0.1f), Ramp(0.1f, "Event", 0.2f), Light(false, "Sequence", 0.6f)), 4);
        Assert.Equal(0.5f, Length(Light(true), Ramp(0.3f), Ramp(0.4f), Light(false, "Sequence", 0.5f)), 4);
        Assert.Equal(0.6f, Length(Light(true), Ramp(0.3f), Ramp(0.4f), Ramp(0.3f, "Animation", 0.25f), Light(false)), 4);
        Assert.Equal(0f, Length(Light(true), Ramp(0.1f), new AnimEvent { Kind = "Loop" }, Light(false)));
        Assert.Equal(0f, Length(Light(true), Ramp(0.1f)));
        Assert.Equal(0f, LightChannel.FlashLength(new AnimDefinition(), Light(true), "he_light"));
    }

    /// <summary>A gun round's light switches on a few tens of metres out. That is past the sphere its
    /// glow lights in a cloud, its far range times the clouds' point_reach of 3. The engine suite
    /// reads that factor from the shader's own default.</summary>
    [Fact]
    public void ARoundLightsOutsideItsOwnCloudGlow()
    {
        Assert.InRange(ProjectilePool.TracerGlowStart, ProjectilePool.TracerGlowFar * 3f, 100f);
    }

    private static float Length(params AnimEvent[] events)
    {
        var sequence = new AnimSequence();
        sequence.Events.AddRange(events);
        var def = new AnimDefinition();
        def.Sequences.Add(new AnimSequence());
        def.Sequences.Add(sequence);
        return LightChannel.FlashLength(def, events[0], "he_light");
    }

    private static AnimEvent Light(bool on, string? offset = null, float time = 0f) =>
        Event("LightState", offset, time, new() { ["name"] = "he_light", ["active_state"] = on });

    private static AnimEvent Ramp(float runTime, string? offset = null, float time = 0f) =>
        Event("LightAnimation", offset, time, new() { ["name"] = "he_light", ["run_time"] = runTime });

    private static AnimEvent Event(string kind, string? offset, float time, Dictionary<string, object?> data) =>
        new() { Kind = kind, StartOffset = offset, StartTime = time, Data = new AnimData(data) };
}
