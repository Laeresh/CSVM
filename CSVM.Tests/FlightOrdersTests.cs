using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Ai;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>B13's flight orders. Covered: the Talker delay, the Hothead rule, the Talker curves,
/// the order controls with their pad layer under held Y, and the escort's release.</summary>
public class FlightOrdersTests
{
    private static readonly DeviceId Pad = DeviceId.Joypad("030000005e040000e002000000007801");
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Fact]
    public void TheDelay_ShrinksWithTalkerFromSecondsToNearlyNone()
    {
        Assert.Equal(Tunes.Sortie.OrderDelaySeconds.AtZero, Tunes.Sortie.OrderDelay(0));
        Assert.Equal(Tunes.Sortie.OrderDelaySeconds.AtNine, Tunes.Sortie.OrderDelay(9));
        Assert.True(Tunes.Sortie.OrderDelay(0) >= 3f && Tunes.Sortie.OrderDelay(9) <= 0.5f);
        Assert.True(Tunes.Sortie.OrderDelay(4) < Tunes.Sortie.OrderDelay(3));
        Assert.Equal(Tunes.Sortie.OrderDelay(9), Tunes.Sortie.OrderDelay(12));
        Assert.True(Tunes.Sortie.CoverLeash(9) < Tunes.Sortie.CoverLeash(0));
        Assert.Equal(AiEscort.BreakOffPlayerM, Tunes.Sortie.CoverLeash(0));
    }

    [Fact]
    public void AWingman_ObeysAfterItsOwnDelay_InTheOrderGiven()
    {
        var orders = new FlightOrders(Tunes);
        int loner = orders.Add(talker: 0, hothead: false);
        int team = orders.Add(talker: 9, hothead: false);
        Assert.Equal(FlightOrder.CoverMe, orders.Order(loner));

        Assert.Equal(2, orders.Give(FlightOrder.EngageAtWill, 10f));
        Assert.Equal(2, orders.Give(FlightOrder.AttackMyTarget, 10f, "target"));
        var fast = orders.Due(10f + Tunes.Sortie.OrderDelay(9));
        Assert.Equal(new[] { new ObeyedOrder(team, FlightOrder.EngageAtWill, null), new ObeyedOrder(team, FlightOrder.AttackMyTarget, "target") }, fast);
        Assert.Equal(FlightOrder.AttackMyTarget, orders.Order(team));
        Assert.Equal(FlightOrder.CoverMe, orders.Order(loner));

        Assert.Empty(orders.Due(10f + Tunes.Sortie.OrderDelay(0) - 0.01f));
        Assert.Equal(new[] { loner, loner }, orders.Due(10f + Tunes.Sortie.OrderDelay(0)).Select(o => o.Wingman));
        Assert.Equal(FlightOrder.AttackMyTarget, orders.Order(loner));
        Assert.Empty(orders.Due(100f));
    }

    [Fact]
    public void UseRockets_StandsBesideTheTargetingOrder()
    {
        var orders = new FlightOrders(Tunes);
        int wingman = orders.Add(talker: 9, hothead: false);
        orders.Give(FlightOrder.EngageAtWill, 0f);
        orders.Give(FlightOrder.UseRockets, 0f);
        Assert.False(orders.Rockets(wingman));
        orders.Due(1f);
        Assert.True(orders.Rockets(wingman));
        Assert.Equal(FlightOrder.EngageAtWill, orders.Order(wingman));
    }

    [Fact]
    public void ASecondUseRockets_WithdrawsIt_AfterTheWingmansDelay()
    {
        var orders = new FlightOrders(Tunes);
        int wingman = orders.Add(talker: 9, hothead: false);
        orders.Give(FlightOrder.UseRockets, 0f);
        orders.Due(1f);
        orders.Give(FlightOrder.UseRockets, 2f);
        Assert.True(orders.Rockets(wingman));
        orders.Due(3f);
        Assert.False(orders.Rockets(wingman));
        orders.Give(FlightOrder.UseRockets, 4f);
        orders.Due(5f);
        Assert.True(orders.Rockets(wingman));
    }

    // Two presses before the first comes due: the pad's label and every wingman, slow or quick, end withdrawn together.
    [Fact]
    public void TwoUseRockets_BeforeTheFirstComesDue_LeaveThePadAndTheWingmenWithdrawn()
    {
        var orders = new FlightOrders(Tunes);
        var pad = new CSVM.Flight.Hud.OrderPad();
        int slow = orders.Add(talker: 0, hothead: false);
        int quick = orders.Add(talker: 9, hothead: false);
        foreach (float at in new[] { 0f, 0.05f })
        {
            pad.Give(FlightOrder.UseRockets);
            orders.Give(FlightOrder.UseRockets, at);
        }

        orders.Due(60f);
        Assert.False(pad.Glows(FlightOrder.UseRockets));
        Assert.Equal((false, false), (orders.Rockets(slow), orders.Rockets(quick)));
    }

    [Fact]
    public void AHothead_IgnoresCoverMe_AndObeysTheOthers()
    {
        var orders = new FlightOrders(Tunes);
        int steady = orders.Add(talker: 9, hothead: false);
        int hothead = orders.Add(talker: 9, hothead: true);
        Assert.Equal(FlightOrder.EngageAtWill, orders.Order(hothead));

        orders.Give(FlightOrder.AttackMyTarget, 0f);
        orders.Due(1f);
        Assert.Equal(1, orders.Give(FlightOrder.CoverMe, 1f));
        Assert.Equal(new[] { steady }, orders.Due(2f).Select(o => o.Wingman));
        Assert.Equal(FlightOrder.CoverMe, orders.Order(steady));
        Assert.Equal(FlightOrder.AttackMyTarget, orders.Order(hothead));
    }

    [Fact]
    public void AKey_FiresItsOrderAlone_AndAPadButtonOnlyUnderHeldY()
    {
        var map = DefaultBindings.MapFor(InputContext.Flight, Pad);
        var keys = new FakeDevices();
        var pads = new FakeDevices();
        var reader = new FlightOrderKeys();

        keys.Keys.Add((int)Key.U);
        Assert.Equal(FlightOrder.AttackMyTarget, reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));
        Assert.Null(reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));
        keys.Keys.Clear();

        // A d-pad pressed before Y is no order, and Y joining it gives none; a fresh press under Y does.
        pads.Buttons.Add((Pad, (int)JoyButton.DpadLeft));
        Assert.Null(reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));
        pads.Buttons.Add((Pad, (int)JoyButton.Y));
        Assert.Null(reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));
        pads.Buttons.Remove((Pad, (int)JoyButton.DpadLeft));
        Assert.Null(reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));
        pads.Buttons.Add((Pad, (int)JoyButton.DpadLeft));
        Assert.Equal(FlightOrder.UseRockets, reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));

        // Not live (crashed, halted): the edge is spent, so ending it fires nothing.
        pads.Buttons.Clear();
        reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true);
        pads.Buttons.Add((Pad, (int)JoyButton.Y));
        pads.Buttons.Add((Pad, (int)JoyButton.DpadDown));
        Assert.Null(reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: false));
        Assert.Null(reader.Pressed(map.Resolve(keys), map.Resolve(pads), live: true));
    }

    [Fact]
    public void HeldY_TakesTheDpadFromItsFlightAction_UntilTheDpadIsUp()
    {
        var map = DefaultBindings.MapFor(InputContext.Flight, Pad);
        var pads = new FakeDevices();
        var reader = new FlightOrderKeys();
        pads.Buttons.Add((Pad, (int)JoyButton.Y));
        pads.Buttons.Add((Pad, (int)JoyButton.DpadUp));

        // No layer outside a career sortie: the d-pad keeps its flight action.
        var pad = map.Resolve(pads);
        var seat = map.Resolve(pads);
        reader.Mask(map, pad, seat, layer: false);
        Assert.True(pad.Held(InputAction.TargetNextEnemy));

        reader.Mask(map, pad, seat, layer: true);
        Assert.False(pad.Held(InputAction.TargetNextEnemy) || seat.Held(InputAction.TargetNextEnemy));
        Assert.True(pad.Held(InputAction.OrderAttackMyTarget) && pad.Held(InputAction.Respawn));

        // Y let go first: the still-held d-pad stays released, then reads again once pressed afresh.
        pads.Buttons.Remove((Pad, (int)JoyButton.Y));
        pad = map.Resolve(pads);
        reader.Mask(map, pad, map.Resolve(pads), layer: true);
        Assert.False(pad.Held(InputAction.TargetNextEnemy));
        pads.Buttons.Clear();
        reader.Mask(map, map.Resolve(pads), map.Resolve(pads), layer: true);
        pads.Buttons.Add((Pad, (int)JoyButton.DpadUp));
        pad = map.Resolve(pads);
        reader.Mask(map, pad, map.Resolve(pads), layer: true);
        Assert.True(pad.Held(InputAction.TargetNextEnemy));
    }

    [Fact]
    public void TheEscort_ReleasesAChaseOnlyWhenFreedAndInsideItsLeash()
    {
        var leader = new EscortLeader { Position = Vector3.Zero, Attitude = Basis.Identity, IsPlayer = true };
        var near = new Vector3(500f, 0f, 0f);
        var far = new Vector3(1000f, 0f, 0f);
        var escort = new AiEscort();
        Assert.False(escort.Releases(near, leader));

        escort.FreeToEngage = true;
        Assert.True(escort.Releases(far, leader));
        Assert.False(escort.Releases(new Vector3(AiEscort.BreakOffPlayerM + 1f, 0f, 0f), leader));
        escort.LeashM = Tunes.Sortie.CoverLeash(9);
        Assert.True(escort.Releases(near.Normalized() * (Tunes.Sortie.CoverLeash(9) - 1f), leader));
        Assert.False(escort.Releases(far, leader));

        // A dive 600 m under the leader strays on the weighted altitude, unless the quarry is on the ground.
        escort.LeashM = null;
        var underneath = new Vector3(300f, -600f, 0f);
        Assert.False(escort.Releases(underneath, leader));
        Assert.True(escort.Releases(underneath, leader, aircraftQuarry: false));
        Assert.False(escort.Releases(new Vector3(AiEscort.BreakOffPlayerM + 1f, -600f, 0f), leader, aircraftQuarry: false));
    }

    // F52: a ground defence's own dump stands on the Enemy/Objective cycle on the gang's team.
    [Fact]
    public void AttackMyTarget_HandsOnOnlyATargetHostileToTheGang()
    {
        static TargetRef Objective(int team, TargetClass cls = TargetClass.Enemy) => TargetRef.ForStructure(
            new AimCandidate { Team = team, Live = true, Source = new object() }, cls, "dump", "Supply Dump", "Destroy", objective: true);

        Assert.True(GangFlight.Orderable(Objective(InstantActionRuntime.EnemyTeam), AimAssist.PlayerTeam));
        Assert.True(GangFlight.Orderable(Objective(MissionGenerator.ThirdTeam), AimAssist.PlayerTeam));
        Assert.False(GangFlight.Orderable(Objective(AimAssist.PlayerTeam), AimAssist.PlayerTeam));
        Assert.False(GangFlight.Orderable(Objective(AimAssist.NeutralTeam), AimAssist.PlayerTeam));
        Assert.False(GangFlight.Orderable(Objective(InstantActionRuntime.EnemyTeam, TargetClass.Ally), AimAssist.PlayerTeam));
    }

    private sealed class FakeDevices : IDeviceState
    {
        public HashSet<int> Keys { get; } = new();

        public HashSet<(DeviceId Device, int Index)> Buttons { get; } = new();

        public bool IsKeyDown(DeviceId device, int keyCode) =>
            device == DeviceId.Keyboard && Keys.Contains(keyCode);

        public bool IsButtonDown(DeviceId device, int button) => Buttons.Contains((device, button));

        public bool IsMouseButtonDown(DeviceId device, int button) => false;

        public float AxisValue(DeviceId device, int axis) => 0f;

        public HatDirection HatState(DeviceId device, int hat) => HatDirection.None;
    }
}
