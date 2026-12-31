using CSVM.Display;
using CSVM.Flight.Hud;
using CSVM.Flight.Weapons;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The marker colour reads the category's message id, never its translated text. A German
/// "Zerstören" draws red, and "Destroy" under a non-destructive id draws blue.
/// </summary>
public class ObjectiveCategoryTests
{
    [Theory]
    [InlineData("MSG_OBJ_DESTROY", CategoryId.Destroy)]
    [InlineData("MSG_OBJ_DISABLE", CategoryId.Disable)]
    [InlineData("MSG_OBJ_DISABLEENG", CategoryId.DisableEngines)]
    [InlineData("MSG_OBJ_DAMAGE", CategoryId.Damage)]
    [InlineData("MSG_OBJ_DEFEND", CategoryId.Other)]
    [InlineData("MSG_OBJ_FOLLOW", CategoryId.Other)]
    [InlineData("MSG_OBJ_FLYTHROUGH", CategoryId.Other)]
    [InlineData(" MSG_OBJ_DESTROY ", CategoryId.Destroy)]
    [InlineData("msg_obj_damage", CategoryId.Damage)]
    [InlineData("", CategoryId.None)]
    [InlineData(null, CategoryId.None)]
    public void EachHelpLabelKeyMapsToItsCategory(string? key, CategoryId expected) =>
        Assert.Equal(expected, TargetRef.CategoryOf(key));

    [Theory]
    [InlineData(CategoryId.Destroy)]
    [InlineData(CategoryId.Disable)]
    [InlineData(CategoryId.DisableEngines)]
    [InlineData(CategoryId.Damage)]
    public void TheFourDestructiveCategoriesDrawRedWhateverTheText(CategoryId id)
    {
        var site = TargetRef.ForStructure(default, TargetClass.Enemy, "depot", category: "Zerstören",
            categoryId: id, objective: true);
        Assert.Equal(TargetHud.HudRed, TargetHud.MarkerColor(site, AimAssist.PlayerTeam));
        Assert.True(TargetHud.Leads(site));
    }

    [Fact]
    public void AnyOtherCategoryDrawsBlueEvenWhenItReadsDestroy()
    {
        var site = TargetRef.ForStructure(default, TargetClass.Enemy, "depot", category: "Destroy",
            objective: true);
        Assert.Equal(CategoryId.Other, site.CategoryId);
        Assert.Equal(MarkerDraw.HudBlue, TargetHud.MarkerColor(site, AimAssist.PlayerTeam));
        Assert.False(TargetHud.Leads(site));
    }

    // The original keys "has a category" on the label itself, so an id with no text colours by team.
    [Fact]
    public void AnIdWithNoCategoryTextColoursByTeam()
    {
        var plane = TargetRef.ForAircraft(new AimCandidate { Team = 2 }, TargetClass.Enemy, "bandit",
            categoryId: CategoryId.Other);
        Assert.Equal(CategoryId.None, plane.CategoryId);
        Assert.Equal(TargetHud.HudRed, TargetHud.MarkerColor(plane, AimAssist.PlayerTeam));
    }
}
