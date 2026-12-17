using System.Collections.Generic;
using CSVM.Bindings;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// What a rebinding screen may capture and how: nothing that was already held when the capture
/// armed, nothing on an axis until it has been seen at rest and then moved decisively, nothing on a
/// hat ever (a d-pad direction arrives as its button), and every pad control stamped with the seat's
/// own identity rather than a hardware GUID the seat would never resolve. Engine-free, over the same
/// kind of fake device state <see cref="ActionMapTests"/> uses.
/// </summary>
public class ControlCaptureTests
{
    private static readonly DeviceId Seat = DeviceId.Joypad("menu-seat");

    [Fact]
    public void AFreshKeyPressIsCapturedAsAKeyboardBinding()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Keys.Add((int)Key.J);
        var captured = capture.Poll(state);

        Assert.NotNull(captured);
        var binding = captured!.Value;
        Assert.Equal(DeviceId.Keyboard, binding.Device);
        Assert.Equal(ControlKind.Key, binding.Control.Kind);
        Assert.Equal((int)Key.J, binding.Control.Index);
    }

    /// <summary>A key pressed under a modifier is captured as that one control, so a player binding
    /// the original's Shift+E gets one row rather than a bare E under a qualifier the map forgets.
    /// </summary>
    [Fact]
    public void AKeyPressedUnderAModifierIsCapturedWithIt()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Keys.Add((int)Key.Shift);
        state.Keys.Add((int)Key.Ctrl);
        state.Keys.Add((int)Key.E);
        var binding = capture.Poll(state)!.Value;

        Assert.Equal((int)Key.E, binding.Control.Index);
        Assert.Equal(KeyModifiers.Shift | KeyModifiers.Ctrl, binding.Control.Modifiers);
    }

    /// <summary>A modifier on its own resolves on its release rather than on its press. Latching it
    /// the moment it went down would make every chord uncapturable, since the player reaches for the
    /// modifier first.</summary>
    [Fact]
    public void AModifierAloneIsCapturedOnItsReleaseAndNotWhileItIsHeld()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Keys.Add((int)Key.Shift);
        Assert.Null(capture.Poll(state));

        state.Keys.Remove((int)Key.Shift);
        var binding = capture.Poll(state)!.Value;
        Assert.Equal((int)Key.Shift, binding.Control.Index);
        Assert.Equal(KeyModifiers.None, binding.Control.Modifiers);
    }

    /// <summary>And a modifier let go as part of a chord is not captured on its own afterwards: the
    /// chord already answered the capture, which the screen ends.</summary>
    [Fact]
    public void AModifierReleasedAfterItsChordIsNotASecondAnswer()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Keys.Add((int)Key.Shift);
        Assert.Null(capture.Poll(state));
        state.Keys.Add((int)Key.S);
        Assert.Equal(KeyModifiers.Shift, capture.Poll(state)!.Value.Control.Modifiers);

        // A screen disarms here; a capture left armed must not then hand back the modifier too.
        capture.Arm(state);
        state.Keys.Clear();
        Assert.Null(capture.Poll(state));
    }

    [Fact]
    public void AControlAlreadyHeldWhenTheCaptureArmsIsNotTheAnswerToIt()
    {
        var state = new FakeDevices(Seat);
        state.Keys.Add((int)Key.Enter);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        Assert.Null(capture.Poll(state));

        state.Keys.Remove((int)Key.Enter);
        Assert.Null(capture.Poll(state));

        state.Keys.Add((int)Key.Enter);
        Assert.Equal((int)Key.Enter, capture.Poll(state)!.Value.Control.Index);
    }

    [Fact]
    public void APadButtonIsCapturedOnTheSeatsOwnIdentityAndNotOnAHardwareGuid()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Buttons.Add((Seat, (int)JoyButton.X));
        state.Buttons.Add((DeviceId.Joypad("030000005e040000e002000000007801"), (int)JoyButton.Y));
        var binding = capture.Poll(state)!.Value;

        Assert.Equal(Seat, binding.Device);
        Assert.Equal((int)JoyButton.X, binding.Control.Index);
    }

    /// <summary>The rule the defect broke, stated as a rule rather than as a story about one
    /// screen: a capture reads pads through <see cref="IDeviceState.IsButtonDown"/> and
    /// <see cref="IDeviceState.AxisValue"/> addressed by identity, and a seat's state answers for
    /// one identity, so a capture stamping a different one sees an entirely idle pad. Nothing
    /// throws and the keyboard is untouched, which is why this cannot be noticed except at the
    /// controls.</summary>
    [Fact]
    public void ACaptureReadingAStateThatAnswersForAnotherIdentitySeesNoPadAtAll()
    {
        var other = DeviceId.Joypad("*");
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(other, readsKeyboard: true);
        capture.Arm(state);

        state.Buttons.Add((Seat, (int)JoyButton.X));
        state.Axes[(Seat, (int)JoyAxis.LeftY)] = -1f;
        Assert.Null(capture.Poll(state));
        Assert.False(capture.Cancelled(state));

        // The keyboard is addressed by kind rather than by seat identity, so it keeps working and
        // the screen still looks alive.
        state.Keys.Add((int)Key.J);
        Assert.Equal((int)Key.J, capture.Poll(state)!.Value.Control.Index);
    }

    [Fact]
    public void AnAxisIdlingInsideItsDriftIsNeverCaptured()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        foreach (float drift in new[] { 0.05f, -0.09f, ControlCapture.RestBand - 0.01f })
        {
            state.Axes[(Seat, (int)JoyAxis.LeftY)] = drift;
            Assert.Null(capture.Poll(state));
        }
    }

    [Fact]
    public void AnAxisPastTheRestBandButShortOfTheMoveThresholdIsNotCapturedEither()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Axes[(Seat, (int)JoyAxis.LeftY)] = ControlCapture.MoveThreshold - 0.01f;

        Assert.Null(capture.Poll(state));
    }

    [Fact]
    public void AnAxisMovedDecisivelyIsCapturedWithTheSignItMoved()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Axes[(Seat, (int)JoyAxis.LeftY)] = -0.85f;
        var binding = capture.Poll(state)!.Value;

        Assert.Equal(Seat, binding.Device);
        Assert.Equal(ControlKind.Axis, binding.Control.Kind);
        Assert.Equal((int)JoyAxis.LeftY, binding.Control.Index);
        Assert.Equal(-1, binding.Control.Sign);
        Assert.Equal(ControlCapture.CapturedDeadzone, binding.Control.Deadzone);
    }

    [Theory]
    [InlineData(InputAction.YawRight, StickCapture.FlightDeadzone)]
    [InlineData(InputAction.ThrottleDown, StickCapture.RateThrottleDeadzone)]
    [InlineData(InputAction.LookAimLeft, StickCapture.FlightDeadzone)]
    [InlineData(InputAction.CameraLookUp, DefaultBindings.CameraStickDeadzone)]
    [InlineData(InputAction.CameraDollyIn, DefaultBindings.CameraStickDeadzone)]
    [InlineData(InputAction.FireGuns, ControlCapture.CapturedDeadzone)]
    public void ATriggerCapturedOnAnAnalogRowTakesTheSticksDeadzoneAndAnyOtherRowTheSwitchOne(
        InputAction row, float deadzone)
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true, row);
        capture.Arm(state);

        state.Axes[(Seat, (int)JoyAxis.TriggerLeft)] = 0.9f;

        Assert.Equal(deadzone, capture.Poll(state)!.Value.Control.Deadzone);
    }

    /// <summary>A shipped half axis below the switch threshold is read as a deflection, so its row must
    /// be one a capture stamps as analog too.</summary>
    [Fact]
    public void EveryShippedAnalogHalfAxisRowReadsDeflection()
    {
        foreach (var context in System.Enum.GetValues<InputContext>())
        {
            var map = DefaultBindings.MapFor(context, Seat);
            foreach (var action in map.BoundActions)
            {
                foreach (var binding in map.Bindings(action))
                {
                    if (binding.Control.Kind == ControlKind.Axis && binding.Control.Deadzone < ControlCapture.CapturedDeadzone)
                        Assert.True(AxisPairs.ReadsDeflection(action), $"{context}.{action}");
                }
            }
        }
    }

    [Fact]
    public void AnAxisDeflectedWhenTheCaptureArmedMustCentreBeforeItCanBeCaptured()
    {
        var state = new FakeDevices(Seat);
        state.Axes[(Seat, (int)JoyAxis.LeftX)] = 0.9f;
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        Assert.Null(capture.Poll(state));

        state.Axes[(Seat, (int)JoyAxis.LeftX)] = 1f;
        Assert.Null(capture.Poll(state));

        state.Axes[(Seat, (int)JoyAxis.LeftX)] = 0.02f;
        Assert.Null(capture.Poll(state));

        state.Axes[(Seat, (int)JoyAxis.LeftX)] = 0.9f;
        Assert.Equal(1, capture.Poll(state)!.Value.Control.Sign);
    }

    [Fact]
    public void APressedButtonBeatsAStickAThumbIsRestingOn()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Axes[(Seat, (int)JoyAxis.LeftY)] = 1f;
        state.Buttons.Add((Seat, (int)JoyButton.A));

        Assert.Equal(ControlKind.Button, capture.Poll(state)!.Value.Control.Kind);
    }

    [Fact]
    public void ADpadDirectionIsCapturedAsItsButtonAndAHatIsNotCapturedAtAll()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        // Godot reports a d-pad as four buttons, so the reported hat is a second encoding of the
        // same control and binding it would put one direction on two actions (DefaultBindings).
        state.Hats[(Seat, 0)] = HatDirection.Up;
        Assert.Null(capture.Poll(state));

        state.Buttons.Add((Seat, (int)JoyButton.DpadUp));
        var binding = capture.Poll(state)!.Value;
        Assert.Equal(ControlKind.Button, binding.Control.Kind);
        Assert.Equal((int)JoyButton.DpadUp, binding.Control.Index);
    }

    [Fact]
    public void ACapturedAxisResolvesTheBooleanAnActionDesignedAsAButtonExpects()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);
        state.Axes[(Seat, (int)JoyAxis.TriggerRight)] = 1f;
        var captured = capture.Poll(state)!.Value;

        var map = new ActionMap();
        map.Assign(InputAction.FireGuns, captured);
        var actions = new PlayerActions(map, readsKeyboard: true);

        actions.Poll(state);
        Assert.True(actions.Held(InputAction.FireGuns));

        state.Axes[(Seat, (int)JoyAxis.TriggerRight)] = 0f;
        actions.Poll(state);
        Assert.False(actions.Held(InputAction.FireGuns));
    }

    [Fact]
    public void EscapeCancelsRatherThanBinding()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Keys.Add((int)Key.Escape);
        Assert.True(capture.Cancelled(state));
        Assert.Null(capture.Poll(state));
    }

    /// <summary>A tap of B binds B on its release, so Fire Guns' shipped face button can be moved and
    /// bound again (#336).</summary>
    [Fact]
    public void APadBTappedIsCapturedOnItsRelease()
    {
        double now = 0;
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true, clock: () => now);
        capture.Arm(state);

        state.Buttons.Add((Seat, (int)JoyButton.B));
        Assert.False(capture.Cancelled(state));
        Assert.Null(capture.Poll(state));

        now = ControlCapture.CancelHoldSeconds / 2;
        state.Buttons.Clear();
        Assert.False(capture.Cancelled(state));
        Assert.Equal(new Binding(Seat, BindingControl.Button((int)JoyButton.B)), capture.Poll(state));
    }

    /// <summary>Held past <see cref="ControlCapture.CancelHoldSeconds"/>, B cancels instead, which
    /// is a pad's way out of an armed capture.</summary>
    [Fact]
    public void APadBHeldCancelsTheCapture()
    {
        double now = 0;
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true, clock: () => now);
        capture.Arm(state);

        state.Buttons.Add((Seat, (int)JoyButton.B));
        Assert.False(capture.Cancelled(state));
        Assert.Null(capture.Poll(state));

        now = ControlCapture.CancelHoldSeconds;
        Assert.True(capture.Cancelled(state));
    }

    [Fact]
    public void APadBTapIsCapturedByPollAlone()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true, clock: () => 0);
        capture.Arm(state);

        state.Buttons.Add((Seat, (int)JoyButton.B));
        Assert.Null(capture.Poll(state));
        state.Buttons.Clear();
        Assert.Equal(new Binding(Seat, BindingControl.Button((int)JoyButton.B)), capture.Poll(state));
    }

    /// <summary>The B that opened the capture is masked until released, like any held control.</summary>
    [Fact]
    public void APadBStillHeldFromOpeningTheCaptureNeitherBindsNorCancels()
    {
        double now = 0;
        var state = new FakeDevices(Seat);
        state.Buttons.Add((Seat, (int)JoyButton.B));
        var capture = new ControlCapture(Seat, readsKeyboard: true, clock: () => now);
        capture.Arm(state);

        now = ControlCapture.CancelHoldSeconds * 2;
        Assert.False(capture.Cancelled(state));
        Assert.Null(capture.Poll(state));

        state.Buttons.Clear();
        Assert.False(capture.Cancelled(state));
        Assert.Null(capture.Poll(state));
    }

    [Fact]
    public void AnEscapeStillHeldFromOpeningTheCaptureDoesNotCancelIt()
    {
        var state = new FakeDevices(Seat);
        state.Keys.Add((int)Key.Escape);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        Assert.False(capture.Cancelled(state));

        state.Keys.Clear();
        Assert.False(capture.Cancelled(state));

        state.Keys.Add((int)Key.Escape);
        Assert.True(capture.Cancelled(state));
    }

    [Fact]
    public void APadOnlySeatCapturesNoKeyAndNoMouseButtonButStillCapturesItsPad()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: false);
        capture.Arm(state);

        state.Keys.Add((int)Key.J);
        state.Mouse.Add((int)MouseButton.Right);
        Assert.Null(capture.Poll(state));

        state.Buttons.Add((Seat, (int)JoyButton.A));
        Assert.Equal(Seat, capture.Poll(state)!.Value.Device);
    }

    [Fact]
    public void AMouseButtonPastThePointersOwnIsCapturedOnTheOneMouse()
    {
        var state = new FakeDevices(Seat);
        var capture = new ControlCapture(Seat, readsKeyboard: true);
        capture.Arm(state);

        state.Mouse.Add((int)MouseButton.Left);
        Assert.Null(capture.Poll(state));

        state.Mouse.Add((int)MouseButton.Right);
        var binding = capture.Poll(state)!.Value;
        Assert.Equal(DeviceId.Mouse, binding.Device);
        Assert.Equal(ControlKind.Mouse, binding.Control.Kind);
    }

    /// <summary>A seat's hardware under the contract the shipping <see cref="SeatDeviceState"/>
    /// enforces: it answers for one joypad identity and returns false or zero for every other,
    /// whatever that other device is doing. A fake answering for whichever pad it was asked about
    /// would be more permissive than the production type, and a screen capturing through a state
    /// that does not answer for its own identity would then pass here and read nothing at the
    /// controls.</summary>
    private sealed class FakeDevices : IDeviceState
    {
        private readonly DeviceId _seatPad;

        public FakeDevices(DeviceId seatPad) => _seatPad = seatPad;

        public HashSet<int> Keys { get; } = new();

        public HashSet<int> Mouse { get; } = new();

        public HashSet<(DeviceId Device, int Index)> Buttons { get; } = new();

        public Dictionary<(DeviceId Device, int Index), float> Axes { get; } = new();

        public Dictionary<(DeviceId Device, int Index), HatDirection> Hats { get; } = new();

        public bool IsKeyDown(DeviceId device, int keyCode) =>
            device == DeviceId.Keyboard && Keys.Contains(keyCode);

        public bool IsButtonDown(DeviceId device, int button) =>
            device == _seatPad && Buttons.Contains((device, button));

        public bool IsMouseButtonDown(DeviceId device, int button) =>
            device == DeviceId.Mouse && Mouse.Contains(button);

        public float AxisValue(DeviceId device, int axis) =>
            device == _seatPad && Axes.TryGetValue((device, axis), out float value) ? value : 0f;

        public HatDirection HatState(DeviceId device, int hat) =>
            device == _seatPad && Hats.TryGetValue((device, hat), out var state)
                ? state
                : HatDirection.None;
    }
}
