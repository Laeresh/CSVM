using System.Collections.Generic;
using CSVM.Bindings;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The handover latch: a control held through a handover reads released until let go. Its
/// <c>Any</c> lets the load gate's readers skip the walk once every held control is up.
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

/// <summary>A reader's load-gate latch holds the whole action, not the control. A mouse button
/// held through the load leaves the pad's B dead for guns until every gun control reads up. The
/// reader says so.</summary>
[Collection(nameof(StaticLoadGate))]
public class LoadGateHeldThroughTests
{
    private static readonly DeviceId Pad = DeviceId.Joypad("pad");

    [Fact]
    public void AControlHeldThroughTheLoad_SwallowsTheActionsOtherControlsAndSaysSo()
    {
        var state = new Devices();
        var actions = new PlayerActions(DefaultBindings.MapFor(InputContext.Flight, Pad), true);
        Utils.LoadGate.Close();
        try
        {
            state.Mouse.Add((int)Godot.MouseButton.Left);
            actions.Poll(state);
        }
        finally
        {
            Utils.LoadGate.Open();
        }

        state.Buttons.Add((Pad, (int)Godot.JoyButton.B));
        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));
        Assert.True(actions.HeldThrough(InputAction.FireGuns));
        Assert.False(actions.HeldThrough(InputAction.FireRockets));

        state.Buttons.Clear();
        actions.Poll(state);
        state.Buttons.Add((Pad, (int)Godot.JoyButton.B));
        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));

        state.Mouse.Clear();
        state.Buttons.Clear();
        actions.Poll(state);
        state.Buttons.Add((Pad, (int)Godot.JoyButton.B));
        actions.Poll(state);
        Assert.True(actions.Held(InputAction.FireGuns));
        Assert.False(actions.HeldThrough(InputAction.FireGuns));
    }

    private sealed class Devices : IDeviceState
    {
        public HashSet<int> Mouse { get; } = new();

        public HashSet<(DeviceId Device, int Index)> Buttons { get; } = new();

        public bool IsKeyDown(DeviceId device, int keyCode) => false;

        public bool IsButtonDown(DeviceId device, int button) => Buttons.Contains((device, button));

        public bool IsMouseButtonDown(DeviceId device, int button) =>
            device == DeviceId.Mouse && Mouse.Contains(button);

        public float AxisValue(DeviceId device, int axis) => 0f;

        public HatDirection HatState(DeviceId device, int hat) => HatDirection.None;
    }
}
