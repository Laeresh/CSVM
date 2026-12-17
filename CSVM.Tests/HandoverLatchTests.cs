using System.Collections.Generic;
using CSVM.Bindings;
using CSVM.Flight.Airframe;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The handover latch: a control held through a handover reads released until let go. Its
/// <c>Any</c> lets a reader skip the walk once every held control is up.
/// </summary>
public class HandoverLatchTests
{
    [Fact]
    public void AnArmedHeldActionReadsReleasedUntilLetGo()
    {
        var latch = new HandoverLatch();

        latch.Arm(InputAction.ThrottleUp);

        Assert.True(latch.Any);
        Assert.False(latch.Read(InputAction.ThrottleUp, true));
        Assert.False(latch.Read(InputAction.ThrottleUp, false));
        Assert.False(latch.Any);
        Assert.True(latch.Read(InputAction.ThrottleUp, true));
    }

    [Fact]
    public void ArmingTwiceIsOneArmAndOtherActionsReadThrough()
    {
        var latch = new HandoverLatch();

        latch.Arm(InputAction.Pause);
        latch.Arm(InputAction.Pause);

        Assert.True(latch.Read(InputAction.FireGuns, true));
        Assert.False(latch.Read(InputAction.Pause, false));
        Assert.False(latch.Any);
    }
}

/// <summary>Closes the static load gate, which every reader polls, so nothing runs beside it.</summary>
[CollectionDefinition(nameof(StaticLoadGate), DisableParallelization = true)]
public sealed class StaticLoadGate
{
}

/// <summary>A reader's load-gate latch holds the control, not the action. A mouse button held
/// through the load stays silent until let go, while the pad's B fires guns at once. The reader
/// names the held control.</summary>
[Collection(nameof(StaticLoadGate))]
public class LoadGateHeldThroughTests
{
    private static readonly DeviceId Pad = DeviceId.Joypad("pad");

    private static readonly Binding MouseLeft =
        new(DeviceId.Mouse, BindingControl.Mouse((int)Godot.MouseButton.Left));

    private static readonly Binding Space = new(DeviceId.Keyboard, BindingControl.Key((int)Godot.Key.Space));

    private static readonly Binding Lever = new(Pad, BindingControl.FullAxis(2, false, 0f));

    [Fact]
    public void AControlHeldThroughTheLoad_StaysSilent_WhileTheActionsOtherControlsAct()
    {
        var state = new Devices();
        var actions = new PlayerActions(DefaultBindings.MapFor(InputContext.Flight, Pad), true);
        state.Mouse.Add((int)Godot.MouseButton.Left);
        ThroughTheLoad(actions, state);

        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));
        Assert.True(actions.HeldThrough(InputAction.FireGuns));
        Assert.Equal(new[] { MouseLeft }, actions.HeldThroughControls(InputAction.FireGuns));
        Assert.False(actions.HeldThrough(InputAction.FireRockets));

        state.Buttons.Add((Pad, (int)Godot.JoyButton.B));
        actions.Poll(state);
        Assert.True(actions.Held(InputAction.FireGuns));
        Assert.Equal(new[] { MouseLeft }, actions.HeldThroughControls(InputAction.FireGuns));

        state.Buttons.Clear();
        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));

        state.Mouse.Clear();
        actions.Poll(state);
        Assert.False(actions.HeldThrough(InputAction.FireGuns));
        state.Mouse.Add((int)Godot.MouseButton.Left);
        actions.Poll(state);
        Assert.True(actions.Held(InputAction.FireGuns));
        Assert.Empty(actions.HeldThroughControls(InputAction.FireGuns));
    }

    [Fact]
    public void TwoControlsHeldThrough_KeepTheActionSilentUntilBothAreLetGo()
    {
        var map = new ActionMap();
        map.Add(InputAction.FireGuns, MouseLeft);
        map.Add(InputAction.FireGuns, Space);
        var actions = new PlayerActions(map, true);
        var state = new Devices();
        state.Mouse.Add((int)Godot.MouseButton.Left);
        state.Keys.Add((int)Godot.Key.Space);
        ThroughTheLoad(actions, state);

        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));
        Assert.Equal(new[] { MouseLeft, Space }, actions.HeldThroughControls(InputAction.FireGuns));

        state.Mouse.Clear();
        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));
        Assert.Equal(new[] { Space }, actions.HeldThroughControls(InputAction.FireGuns));

        state.Keys.Clear();
        actions.Poll(state);
        state.Keys.Add((int)Godot.Key.Space);
        actions.Poll(state);
        Assert.True(actions.Held(InputAction.FireGuns));
        Assert.False(actions.HeldThrough(InputAction.FireGuns));
    }

    [Fact]
    public void TheAbsoluteLever_IsNeverHeldThrough()
    {
        var map = new ActionMap();
        map.Add(InputAction.ThrottleLever, Lever);
        var actions = new PlayerActions(map, true);
        var state = new Devices();
        state.Axes[(Pad, 2)] = 1f;
        ThroughTheLoad(actions, state);

        actions.Poll(state);
        Assert.Equal(1f, actions.Value(InputAction.ThrottleLever));
        Assert.False(actions.HeldThrough(InputAction.ThrottleLever));
    }

    [Fact]
    public void AHeldThroughControlUnboundAndBoundAgain_ActsOnItsNextPress()
    {
        var map = new ActionMap();
        map.Add(InputAction.FireGuns, MouseLeft);
        var actions = new PlayerActions(map, true);
        var state = new Devices();
        state.Mouse.Add((int)Godot.MouseButton.Left);
        ThroughTheLoad(actions, state);
        actions.Poll(state);
        Assert.True(actions.HeldThrough(InputAction.FireGuns));

        map.Unassign(InputAction.FireGuns, MouseLeft);
        actions.Poll(state);
        state.Mouse.Clear();
        actions.Poll(state);
        map.Add(InputAction.FireGuns, MouseLeft);
        state.Mouse.Add((int)Godot.MouseButton.Left);
        actions.Poll(state);
        Assert.True(actions.Held(InputAction.FireGuns));
    }

    // The press log's two edges. A held-through control logs its line, and a fresh press of another
    // control of the action still logs as a press.
    [Fact]
    public void APressAfterAHeldThroughLine_StillLogsAsAPress()
    {
        var state = new Devices();
        var actions = new PlayerActions(DefaultBindings.MapFor(InputContext.Flight, Pad), true);
        var through = new HashSet<InputAction>();
        var pressed = new HashSet<InputAction>();
        state.Mouse.Add((int)Godot.MouseButton.Left);
        ThroughTheLoad(actions, state);

        actions.Poll(state);
        Assert.True(SeatControls.Rises(through, InputAction.FireGuns, actions.HeldThrough(InputAction.FireGuns)));
        Assert.False(SeatControls.Rises(pressed, InputAction.FireGuns, actions.Held(InputAction.FireGuns)));

        state.Buttons.Add((Pad, (int)Godot.JoyButton.B));
        actions.Poll(state);
        Assert.False(SeatControls.Rises(through, InputAction.FireGuns, actions.HeldThrough(InputAction.FireGuns)));
        Assert.True(SeatControls.Rises(pressed, InputAction.FireGuns, actions.Held(InputAction.FireGuns)));
    }

    private static void ThroughTheLoad(PlayerActions actions, Devices state)
    {
        Utils.LoadGate.Close();
        try
        {
            actions.Poll(state);
        }
        finally
        {
            Utils.LoadGate.Open();
        }
    }

    private sealed class Devices : IDeviceState
    {
        public HashSet<int> Mouse { get; } = new();

        public HashSet<int> Keys { get; } = new();

        public HashSet<(DeviceId Device, int Index)> Buttons { get; } = new();

        public Dictionary<(DeviceId Device, int Index), float> Axes { get; } = new();

        public bool IsKeyDown(DeviceId device, int keyCode) => device == DeviceId.Keyboard && Keys.Contains(keyCode);

        public bool IsButtonDown(DeviceId device, int button) => Buttons.Contains((device, button));

        public bool IsMouseButtonDown(DeviceId device, int button) =>
            device == DeviceId.Mouse && Mouse.Contains(button);

        public float AxisValue(DeviceId device, int axis) => Axes.GetValueOrDefault((device, axis));

        public HatDirection HatState(DeviceId device, int hat) => HatDirection.None;
    }
}
