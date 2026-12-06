using CSVM.Bindings;
using CSVM.Flight.Hud;
using Xunit;

namespace CSVM.Tests;

/// <summary>The captain's order d-pad: which labels glow and flash, and when the pad is up.</summary>
public class OrderPadTests
{
    [Fact]
    public void CoverGlows_FromTheStart_WithThePadDown()
    {
        var pad = new OrderPad();

        Assert.False(pad.Visible);
        Assert.True(pad.Glows(FlightOrder.CoverMe));
        Assert.False(pad.Glows(FlightOrder.AttackMyTarget) || pad.Glows(FlightOrder.EngageAtWill) || pad.Glows(FlightOrder.UseRockets));
    }

    [Fact]
    public void TheTargetingOrders_AreExclusive_AndRocketsStandsBesideThem()
    {
        var pad = new OrderPad();

        pad.Give(FlightOrder.AttackMyTarget);
        pad.Give(FlightOrder.UseRockets);
        pad.Give(FlightOrder.EngageAtWill);

        Assert.Equal(FlightOrder.EngageAtWill, pad.Standing);
        Assert.True(pad.Glows(FlightOrder.EngageAtWill) && pad.Glows(FlightOrder.UseRockets));
        Assert.False(pad.Glows(FlightOrder.AttackMyTarget) || pad.Glows(FlightOrder.CoverMe));
        pad.Give(FlightOrder.CoverMe);
        Assert.True(pad.Glows(FlightOrder.CoverMe) && pad.Glows(FlightOrder.UseRockets));
    }

    [Fact]
    public void ASecondUseRockets_WithdrawsIt_FlashingOnBothPresses()
    {
        var pad = new OrderPad();
        pad.Give(FlightOrder.UseRockets);
        Assert.True(pad.Rockets && pad.Flashing(FlightOrder.UseRockets));
        pad.Advance(OrderPad.FlashSeconds, held: false);

        pad.Give(FlightOrder.UseRockets);

        Assert.False(pad.Rockets || pad.Glows(FlightOrder.UseRockets));
        Assert.True(pad.Flashing(FlightOrder.UseRockets) && pad.FlashLit(FlightOrder.UseRockets));
        Assert.True(pad.Glows(FlightOrder.CoverMe));
    }

    [Fact]
    public void AGivenOrder_FlashesLitFirst_ThenSettlesToItsGlow()
    {
        var pad = new OrderPad();
        pad.Give(FlightOrder.AttackMyTarget);

        Assert.True(pad.Flashing(FlightOrder.AttackMyTarget) && pad.FlashLit(FlightOrder.AttackMyTarget));
        pad.Advance(0.5f / OrderPad.FlashRate, held: false);
        Assert.True(pad.Flashing(FlightOrder.AttackMyTarget));
        Assert.False(pad.FlashLit(FlightOrder.AttackMyTarget));
        pad.Advance(OrderPad.FlashSeconds, held: false);
        Assert.False(pad.Flashing(FlightOrder.AttackMyTarget) || pad.FlashLit(FlightOrder.AttackMyTarget));
        Assert.True(pad.Glows(FlightOrder.AttackMyTarget));
    }

    [Fact]
    public void AKeyboardOrder_PutsThePadUpForAWhile()
    {
        var pad = new OrderPad();
        pad.Advance(0.1f, held: false);
        pad.Give(FlightOrder.EngageAtWill);

        Assert.True(pad.Visible);
        pad.Advance(OrderPad.KeyShowSeconds - 0.1f, held: false);
        Assert.True(pad.Visible);
        pad.Advance(0.2f, held: false);
        Assert.False(pad.Visible);
    }

    [Fact]
    public void AnOrderWithTheLayerHeld_ShowsOnlyWhileItIsHeld()
    {
        var pad = new OrderPad();
        pad.Advance(0.1f, held: true);
        Assert.True(pad.Visible);
        pad.Give(FlightOrder.UseRockets);

        pad.Advance(0.1f, held: false);

        Assert.False(pad.Visible);
        Assert.True(pad.Glows(FlightOrder.UseRockets));
    }

    [Fact]
    public void AHeldDirection_IsPressedOnlyWithTheLayer_TheFirstOfTwoWinning()
    {
        var pad = new OrderPad();

        pad.Advance(0.1f, held: true, a => a == InputAction.OrderEngageAtWill);
        Assert.Equal(FlightOrder.EngageAtWill, pad.Pressed);
        Assert.True(pad.Glows(FlightOrder.CoverMe));

        pad.Advance(0.1f, held: true, a => a is InputAction.OrderUseRockets or InputAction.OrderCoverMe);
        Assert.Equal(FlightOrder.CoverMe, pad.Pressed);

        pad.Advance(0.1f, held: false, a => a == InputAction.OrderEngageAtWill);
        Assert.Null(pad.Pressed);
        pad.Advance(0.1f, held: true);
        Assert.Null(pad.Pressed);
    }
}
