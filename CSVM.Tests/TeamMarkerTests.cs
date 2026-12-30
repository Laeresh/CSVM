using System.IO;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The team modes' target labels off-engine, all read through <see cref="AimAssist.Friendly"/>.
/// A Capture the Flag flag's three markers and its carrier's tag read "Your" to its side and
/// "Enemy" to the other. A Zeppelin vs Zeppelin hull reads "Defend" and "Destroy" the same way.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class TeamMarkerTests
{
    private static readonly int Red = AimAssist.LobbyTeam(1)!.Value;
    private static readonly int Blue = AimAssist.LobbyTeam(2)!.Value;

    [Fact]
    public void AFriendIsTheSameTeamOrAnUnaffiliatedOneAndEveryOtherTeamIsAFoe()
    {
        Assert.True(AimAssist.Friendly(Red, Red));
        Assert.True(AimAssist.Friendly(Red, AimAssist.NeutralTeam));
        Assert.True(AimAssist.Friendly(AimAssist.NeutralTeam, Blue));

        // ABLE-TO-FAIL CONTROL: two lobby teams are foes both ways.
        Assert.False(AimAssist.Friendly(Red, Blue));
        Assert.False(AimAssist.Friendly(Blue, Red));
    }

    [Fact]
    public void TheMarkerKeysAreTheThreeNamesTheFlagBuilderFormats()
    {
        Assert.Equal((FlagMarker.Base, 1), FlagMarkers.MarkerOf("ctf_1"));
        Assert.Equal((FlagMarker.AtBase, 2), FlagMarkers.MarkerOf("cs_flag_2"));
        Assert.Equal((FlagMarker.Away, 1), FlagMarkers.MarkerOf("CS_FLG_LIGHT1"));
        Assert.Null(FlagMarkers.MarkerOf("racmplx"));
        Assert.Null(FlagMarkers.MarkerOf("ctf_"));
        Assert.Null(FlagMarkers.MarkerOf("multiplayer1zep"));
    }

    [Fact]
    public void TheAtBaseMarkerStandsWhileTheFlagIsHomeAndTheAwayMarkerWhileItIsNot()
    {
        var home = new FlagRow(1, FlagState.Home, FlagMatch.NoHolder);
        var held = new FlagRow(1, FlagState.Held, 2);
        var floating = new FlagRow(1, FlagState.Floating, FlagMatch.NoHolder);

        Assert.True(Side(FlagMarker.AtBase, home).Shown);
        Assert.False(Side(FlagMarker.Away, home).Shown);
        Assert.False(Side(FlagMarker.AtBase, held).Shown);
        Assert.True(Side(FlagMarker.Away, held).Shown);
        Assert.False(Side(FlagMarker.AtBase, floating).Shown);
        Assert.True(Side(FlagMarker.Away, floating).Shown);

        // The base itself never leaves the cycle.
        Assert.True(Side(FlagMarker.Base, held).Shown);
    }

    [Fact]
    public void APaneKeepsTheEnemyFlagItsOwnFlagAwayAndItsBaseWhileCarrying()
    {
        // The enemy flag, at its base or away, unless this pane carries it.
        Assert.True(FlagMarkers.Passive(FlagMarker.AtBase, friendly: false, carrying: false, carriesThisFlag: false));
        Assert.True(FlagMarkers.Passive(FlagMarker.Away, friendly: false, carrying: false, carriesThisFlag: false));
        Assert.False(FlagMarkers.Passive(FlagMarker.Away, friendly: false, carrying: true, carriesThisFlag: true));

        // The own flag only away from its base.
        Assert.False(FlagMarkers.Passive(FlagMarker.AtBase, friendly: true, carrying: false, carriesThisFlag: false));
        Assert.True(FlagMarkers.Passive(FlagMarker.Away, friendly: true, carrying: false, carriesThisFlag: false));

        // The own base only while carrying, and never the enemy base.
        Assert.True(FlagMarkers.Passive(FlagMarker.Base, friendly: true, carrying: true, carriesThisFlag: false));
        Assert.False(FlagMarkers.Passive(FlagMarker.Base, friendly: true, carrying: false, carriesThisFlag: false));
        Assert.False(FlagMarkers.Passive(FlagMarker.Base, friendly: false, carrying: true, carriesThisFlag: false));
    }

    [Fact]
    public void AHeldFlagsAwayMarkerNamesItsCarrier()
    {
        var carrier = new object();
        var held = FlagMarkers.Side(FlagMarker.Away, new FlagRow(1, FlagState.Held, 2), Red, "Red Squadron", "Ace", null,
            Vector3.Zero, carrier);
        var floating = FlagMarkers.Side(FlagMarker.Away, new FlagRow(1, FlagState.Floating, FlagMatch.NoHolder), Red,
            "Red Squadron", "Ace", null, Vector3.Zero, carrier);

        Assert.Same(carrier, held.Carrier);
        Assert.Null(floating.Carrier);
    }

    [ExtractedDataFact]
    public void EveryMarkerReadsYourToItsTeamAndEnemyToTheOther()
    {
        var strings = Messages.FromExtracted(Path.Combine(TestData.ExtractedRoot!, "messages.json"));
        var held = new FlagRow(1, FlagState.Held, 2);
        var site = new ObjectiveSite { Side = FlagMarkers.Side(FlagMarker.Away, held, Red, "Red Squadron", "Ace", strings) };

        Assert.Equal("Your Flag Captured by Ace", site.CategoryFor(Red));
        Assert.Equal("Enemy Flag Captured by Ace", site.CategoryFor(Blue));

        var home = new FlagRow(1, FlagState.Home, FlagMatch.NoHolder);
        Assert.Equal("Your Base", Category(FlagMarker.Base, home, Red, strings));
        Assert.Equal("Enemy Base", Category(FlagMarker.Base, home, Blue, strings));
        Assert.Equal("Your Flag At Base", Category(FlagMarker.AtBase, home, Red, strings));
        Assert.Equal("Enemy Flag At Base", Category(FlagMarker.AtBase, home, Blue, strings));
        var floating = new FlagRow(1, FlagState.Floating, FlagMatch.NoHolder);
        Assert.Equal("Your Flag Floating", Category(FlagMarker.Away, floating, Red, strings));
        Assert.Equal("Enemy Flag Floating", Category(FlagMarker.Away, floating, Blue, strings));

        // The carrier's tag is row 198 with its data's double space.
        Assert.Equal("Ace  Holds Your flag", FlagMarkers.HolderTag(strings, "Ace", Red, Red));
        Assert.Equal("Ace  Holds Enemy flag", FlagMarkers.HolderTag(strings, "Ace", Blue, Red));
    }

    [ExtractedDataFact]
    public void AHullIsDefendToItsSideAndDestroyToTheOtherUnderItsTeamName()
    {
        var strings = Messages.FromExtracted(Path.Combine(TestData.ExtractedRoot!, "messages.json"));
        var site = new ObjectiveSite
        {
            Category = "Destroy",
            Side = ZeppelinVersus.HullSide(Blue, "Blue Angels", strings),
        };

        Assert.Equal("Defend", site.CategoryFor(Blue));
        Assert.Equal("Destroy", site.CategoryFor(Red));
        Assert.Equal(CategoryId.Destroy, site.CategoryIdFor(Red));
        Assert.NotEqual(CategoryId.Destroy, site.CategoryIdFor(Blue));
        Assert.Equal("Blue Angels", site.Side!.Value.Name);

        // ABLE-TO-FAIL CONTROL: with no side the record's own line stands for every pane.
        site.Side = null;
        Assert.Equal("Destroy", site.CategoryFor(Blue));
    }

    private static SiteSide Side(FlagMarker marker, FlagRow row) =>
        FlagMarkers.Side(marker, row, Red, "Red Squadron", "Ace", null, Vector3.Zero);

    private static string? Category(FlagMarker marker, FlagRow row, int ownTeam, Messages strings) =>
        new ObjectiveSite { Side = FlagMarkers.Side(marker, row, Red, "Red Squadron", "Ace", strings) }
            .CategoryFor(ownTeam);
}
