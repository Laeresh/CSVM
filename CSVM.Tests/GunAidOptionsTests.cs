using CSVM.Flight.Hud;
using CSVM.Flight.Weapons;
using CSVM.Spec;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The two remake-only gun aids, engine-free. Both resolve from a flag, the saved file and
/// <c>--det</c>, and the file carries them. <see cref="TargetHud.LeadPoint"/> places the marker.
/// </summary>
public class GunAidOptionsTests
{
    private const float Tol = 1e-3f;

    [Fact]
    public void TheAssistIsOriginalAndTheMarkerOffWithNoFlagAndNothingSaved()
    {
        var spec = SessionSpec.Parse(new[] { "--fly" }).WithSavedAimAssist(null).WithSavedLeadMarker(null);
        Assert.Equal(AimAssistLevel.Original, spec.Aircraft.AimAssistLevel);
        Assert.False(spec.Aircraft.LeadMarker);
    }

    [Fact]
    public void ASavedValueSetsTheAid()
    {
        var on = SessionSpec.Parse(new[] { "--fly" }).WithSavedAimAssist("strong").WithSavedLeadMarker(true);
        Assert.Equal(AimAssistLevel.Strong, on.Aircraft.AimAssistLevel);
        Assert.True(on.Aircraft.LeadMarker);
        var off = SessionSpec.Parse(new[] { "--fly" }).WithSavedAimAssist("off").WithSavedLeadMarker(false);
        Assert.Equal(AimAssistLevel.Off, off.Aircraft.AimAssistLevel);
        Assert.False(off.Aircraft.LeadMarker);
    }

    [Fact]
    public void TheFlagBeatsASavedOff()
    {
        var spec = SessionSpec.Parse(new[] { "--fly", "--aim-assist=strong", "--lead-marker" })
            .WithSavedAimAssist("off").WithSavedLeadMarker(false);
        Assert.Equal(AimAssistLevel.Strong, spec.Aircraft.AimAssistLevel);
        Assert.True(spec.Aircraft.LeadMarker);
    }

    [Fact]
    public void ADetRunReadsNoSavedSwitchButKeepsItsFlag()
    {
        var saved = SessionSpec.Parse(new[] { "--fly", "--det" }).WithSavedAimAssist("off").WithSavedLeadMarker(true);
        Assert.Equal(AimAssistLevel.Original, saved.Aircraft.AimAssistLevel);
        Assert.False(saved.Aircraft.LeadMarker);
        var flagged = SessionSpec.Parse(new[] { "--fly", "--det", "--lead-marker" }).WithSavedLeadMarker(false);
        Assert.True(flagged.Aircraft.LeadMarker);
    }

    [Fact]
    public void TheOptionsFileCarriesBothAidsAndAnAbsentKeyReadsNeverSet()
    {
        var back = OptionsStore.Deserialize(OptionsStore.Serialize(new OptionsDef { AimAssist = "off", LeadMarker = false }));
        Assert.NotNull(back);
        Assert.Equal("off", back!.AimAssist);
        Assert.False(back.LeadMarker);
        var empty = OptionsStore.Deserialize(OptionsStore.Serialize(new OptionsDef()));
        Assert.Null(empty!.AimAssist);
        Assert.Null(empty.LeadMarker);
    }

    // An old leadingAimAssist box reads checked as strong, unchecked as original.
    [Theory]
    [InlineData("true", "strong")]
    [InlineData("false", "original")]
    public void AnOldLeadingAimBoxReadsAsItsLevel(string box, string level)
    {
        Assert.Equal(level, OptionsStore.Deserialize(Json("\"leadingAimAssist\":" + box))!.AimAssist);
    }

    [Fact]
    public void TheSavedLevelBeatsAnOldBoxBesideIt() =>
        Assert.Equal("off", OptionsStore.Deserialize(Json("\"aimAssist\":\"off\",\"leadingAimAssist\":true"))!.AimAssist);

    [Fact]
    public void TheAimAssistFlagNamesEveryLevelAndIgnoresAnUnknownWord()
    {
        Assert.Equal(AimAssistLevel.Off, SessionSpec.Parse(new[] { "--fly", "--aim-assist=off" }).Aircraft.AimAssistLevel);
        Assert.Equal(AimAssistLevel.Original, SessionSpec.Parse(new[] { "--fly", "--aim-assist=original" }).Aircraft.AimAssistLevel);
        var unknown = SessionSpec.Parse(new[] { "--fly", "--aim-assist=max" });
        Assert.False(unknown.Aircraft.AimAssistExplicit);
        Assert.Equal(AimAssistLevel.Original, unknown.Aircraft.AimAssistLevel);
    }

    // The marker is the world point where the target and a round fired along the intercept meet.
    [Fact]
    public void TheLeadPointLiesOnTheInterceptARoundMeetsTheTargetAlong()
    {
        var muzzle = new Vector3(0f, 500f, 0f);
        var vs = new Vector3(0f, 0f, -60f);
        var target = new Vector3(120f, 500f, -280f);
        var vt = new Vector3(-50f, 0f, -20f);
        const float speed = 850f;
        var lead = TargetHud.LeadPoint(muzzle, vs, speed, 1000f, target, vt);
        Assert.NotNull(lead);
        Assert.True(AimAssist.TryIntercept(muzzle, speed, target, vt - vs, out var dir, out float t));
        var round = muzzle + ((dir * speed) + vs) * t;
        Assert.True(lead!.Value.DistanceTo(target + (vt * t)) < Tol * 100f);
        Assert.True(round.DistanceTo(lead.Value) < Tol * 100f);
        // On the pipper's ray: the round's world velocity, the shooter's carried, not the solved
        // direction alone.
        Assert.True((lead.Value - muzzle).Normalized().IsEqualApprox(((dir * speed) + vs).Normalized()));
        Assert.False((lead.Value - muzzle).Normalized().IsEqualApprox(dir));
    }

    [Fact]
    public void TheLeadPointIsNullPastTheRangeAndForATargetOutrunningTheRound()
    {
        var muzzle = Vector3.Zero;
        Assert.Null(TargetHud.LeadPoint(muzzle, Vector3.Zero, 850f, 1000f, new Vector3(0f, 0f, -1500f), Vector3.Zero));
        Assert.Null(TargetHud.LeadPoint(muzzle, Vector3.Zero, 100f, 5000f, new Vector3(0f, 0f, -300f), new Vector3(0f, 0f, -400f)));
        Assert.NotNull(TargetHud.LeadPoint(muzzle, Vector3.Zero, 850f, 1000f, new Vector3(0f, 0f, -900f), Vector3.Zero));
    }

    // A blue objective (fly through, protect) is nothing to shoot; a red one and every plain target are.
    [Fact]
    public void TheLeadMarksOnlyWhatTheGunsAreThereToHit()
    {
        Assert.False(TargetHud.Leads(TargetRef.ForStructure(default, TargetClass.Enemy, "dz1",
            "Danger Zone", "Fly Through", objective: true)));
        Assert.False(TargetHud.Leads(TargetRef.ForStructure(default, TargetClass.Enemy, "depot",
            category: "Protect", objective: true)));
        Assert.True(TargetHud.Leads(TargetRef.ForStructure(default, TargetClass.Enemy, "depot",
            category: "Destroy", objective: true, categoryId: CategoryId.Destroy)));
        Assert.True(TargetHud.Leads(TargetRef.ForStructure(default, TargetClass.NonAircraft, "tank")));
        Assert.True(TargetHud.Leads(TargetRef.ForStructure(default, TargetClass.Enemy, "gasbag1")));
        Assert.True(TargetHud.Leads(TargetRef.ForTurret(default, TargetClass.NonAircraft, "AA Emplacement")));
        Assert.True(TargetHud.Leads(TargetRef.ForAircraft(default, TargetClass.Enemy, "ai1_player_fury")));
    }

    private static string Json(string fields) => "{\"version\":" + OptionsStore.Version + "," + fields + "}";
}
