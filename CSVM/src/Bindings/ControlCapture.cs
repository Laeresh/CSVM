using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Bindings;

/// <summary>The controls a rebinding screen can capture, and the scan that turns a press into a
/// <see cref="Binding"/>. It reads the seat's own <see cref="IDeviceState"/>, so a captured pad
/// control carries the placeholder identity the seat's map is authored on, never a hardware GUID.
/// A GUID beside a placeholder row (<see cref="DefaultBindings.AnyPad"/>) would be two controls to
/// <see cref="ActionMap.SameControl"/> and one to the player.
/// ⚠ A pad's hat is not scanned: a d-pad direction arrives as a button and is captured as that.
/// A pad axis is scanned rest-then-move (<see cref="MoveThreshold"/>), since a resting stick drifts.
/// Sticks, hats included, are scanned by <see cref="StickCapture"/>, a hand trigger as its axis
/// like a pad's, on a pull begun after <see cref="Arm"/>.</summary>
public sealed class ControlCapture
{
    /// <summary>The key that cancels a capture instead of being captured. A screen with no way out
    /// is worse than an unbindable Escape, and Escape keeps its shipped bindings either way.
    /// </summary>
    public const Key CancelKey = Key.Escape;

    /// <summary>The pad button that cancels when held for <see cref="CancelHoldSeconds"/>. It is the
    /// seat's own Back, so the gesture is the one every other screen uses. A pad has too few face
    /// buttons to lose one, so a tap of it is captured like any other button, on its release.
    /// A sticks-only capture never takes a pad button, so there a press cancels at once.</summary>
    public const JoyButton CancelButton = JoyButton.B;

    /// <summary>How long <see cref="CancelButton"/> must be held to cancel rather than be bound.
    /// TUNE, judged with a real pad.</summary>
    public const double CancelHoldSeconds = 1.0;

    /// <summary>How near centre an axis must sit before the capture will accept a move on it. A
    /// stick that never returns to rest can never be latched. TUNE, judged with a real pad.</summary>
    public const float RestBand = 0.25f;

    /// <summary>How far an axis must travel from rest to count as the player's choice. Well past
    /// <see cref="RestBand"/>, so drift and a sloppy centre cannot reach it. TUNE, judged with a
    /// real pad.
    /// </summary>
    public const float MoveThreshold = 0.6f;

    /// <summary>The deadzone stamped on a captured axis, which is also its digital threshold
    /// (<see cref="BindingControl.Deadzone"/>). It is a constant rather than the travel the capture
    /// saw, because the value a stick crosses is not the value it settles at. A row
    /// <see cref="AxisPairs.ReadsDeflection"/> names takes its analog deadzone instead
    /// (<see cref="PadDeadzoneFor"/>). TUNE, judged with a real pad.
    /// </summary>
    public const float CapturedDeadzone = 0.5f;

    // Every key a player may bind: the letters and digits, F1-F12, the numpad, the arrows, the
    // editing and modifier keys, and the punctuation the shipped defaults already use. F13 upward
    // is left out on purpose, because that block is the debug overlays' (docs/controls.md) and a
    // player action landing there would fight a diagnostic.
    private static readonly Key[] Keys = BuildKeys();

    // Godot's SDL button range, which is every button it can report. Guide is included: a pad that
    // exposes it can bind it, and one that does not never reports it.
    private static readonly JoyButton[] Buttons = BuildButtons();

    // The mouse buttons past the pointer's own. Left is left out because it is how a pointer-driven
    // presentation confirms the very row being rebound.
    private static readonly MouseButton[] MouseButtons =
    {
        MouseButton.Right, MouseButton.Middle,
    };

    // Godot's SDL axis range: the two sticks and the two triggers, which is every axis it reports
    // against a stable index. Anything past SdlMax is device-specific and has no name to print.
    private static readonly JoyAxis[] Axes = BuildAxes();

    // The hand controllers' buttons less the two trigger clicks, and every axis. A trigger binds as
    // its axis, the way a pad trigger does (DefaultBindings), so its click is never the answer.
    private static readonly int[] XrButtons = XrScan(ControlKind.Button, XrControls.ButtonCount);
    private static readonly int[] XrAxes = Enumerable.Range(0, XrControls.AxisCount).ToArray();

    // The modifier keys, which are captured differently from every other key: held, they qualify the
    // key pressed after them, so one alone can only be meant once it is let go with nothing else
    // pressed. Without that a player reaching for Shift+E would latch Shift the moment it went down.
    private static readonly Key[] ModifierKeys = { Key.Shift, Key.Ctrl, Key.Alt };

    // Whether a capture that can take a trigger has armed or polled since the last TakeListening.
    private static bool _listening;

    private readonly HashSet<int> _maskedKeys = new();
    private readonly HashSet<int> _maskedButtons = new();
    private readonly HashSet<int> _maskedMouse = new();
    private readonly HashSet<int> _maskedXrButtons = new();
    private readonly HashSet<int> _maskedXrAxes = new();

    // An axis stays here until it has been seen inside the rest band, which is the release-first
    // mask of a button written for a control that has no release. An axis already deflected when
    // the capture armed is masked, and drift never leaves the band, so neither can be captured.
    private readonly HashSet<int> _maskedAxes = new();

    private readonly DeviceId _pad;
    private readonly InputAction? _row;
    private readonly bool _readsKeyboard;
    private readonly bool _sticksOnly;
    private readonly StickCapture _sticks;
    private readonly Func<double> _clock;
    private int _pendingModifier = -1;

    // When a fresh press of CancelButton went down, while it is still undecided between a tap
    // (bound on release) and a hold (cancel).
    private double? _cancelButtonSince;

    /// <summary>A capture for one seat, whose pad bindings sit on <paramref name="pad"/>. A pad-only
    /// splitscreen seat passes <paramref name="readsKeyboard"/> false, so it never binds the shared
    /// keyboard. The action being bound, <paramref name="row"/>, decides whether a stick axis becomes
    /// a full axis. With <paramref name="sticksOnly"/> it captures nothing but stick controls, and
    /// Escape and the pad's Back still cancel. <paramref name="clock"/> (seconds) times a held Back,
    /// and defaults to the engine's.</summary>
    public ControlCapture(
        DeviceId pad, bool readsKeyboard, InputAction? row = null, bool sticksOnly = false, Func<double>? clock = null)
    {
        _pad = pad;
        _row = row;
        _readsKeyboard = readsKeyboard;
        _sticksOnly = sticksOnly;
        _sticks = new StickCapture(row);
        _clock = clock ?? (() => Time.GetTicksMsec() / 1000.0);
    }

    /// <summary>Whether a capture that takes the hand triggers has armed or polled since the last call,
    /// which clears it. The theater pointer reads it once a frame and swallows a trigger pull while one
    /// listens, so the binding pull clicks nothing. A capture dropped unannounced
    /// stops answering on its own.</summary>
    public static bool TakeListening()
    {
        bool listening = _listening;
        _listening = false;
        return listening;
    }

    /// <summary>The deadzone a half axis captured on that row is stamped with, the one its shipped
    /// stick binding uses. A row <see cref="AxisPairs.ReadsDeflection"/> names wants its travel from
    /// near zero. A free camera stick row keeps <see cref="DefaultBindings.CameraStickDeadzone"/>, since
    /// nothing curves its drift away. Every other row is a switch at <see cref="CapturedDeadzone"/>.
    /// </summary>
    public static float PadDeadzoneFor(InputAction? row) => row switch
    {
        { } r when !AxisPairs.ReadsDeflection(r) => CapturedDeadzone,
        InputAction.CameraLookUp or InputAction.CameraLookDown or InputAction.CameraLookLeft
            or InputAction.CameraLookRight or InputAction.CameraForward or InputAction.CameraBack
            or InputAction.CameraLeft or InputAction.CameraRight or InputAction.CameraUp
            or InputAction.CameraDown or InputAction.CameraDollyIn or InputAction.CameraDollyOut
            => DefaultBindings.CameraStickDeadzone,
        { } r => StickCapture.DeadzoneFor(r),
        null => CapturedDeadzone,
    };

    /// <summary>Masks everything currently held, so a control still down from the press that opened
    /// the capture is not read as the player's choice. A masked control has to be released before
    /// it can be captured, and a masked axis has to be seen at rest.</summary>
    public void Arm(IDeviceState state)
    {
        _maskedKeys.Clear();
        _maskedButtons.Clear();
        _maskedMouse.Clear();
        _maskedAxes.Clear();
        _maskedXrButtons.Clear();
        _maskedXrAxes.Clear();
        _pendingModifier = -1;
        _cancelButtonSince = null;
        _listening |= !_sticksOnly;
        _sticks.Arm(state);
        foreach (var axis in Axes)
        {
            if (!AtRest(state, axis))
                _maskedAxes.Add((int)axis);
        }

        foreach (int button in XrButtons)
        {
            if (state.IsButtonDown(DeviceId.Xr, button))
                _maskedXrButtons.Add(button);
        }

        foreach (int axis in XrAxes)
        {
            if (!InBand(state.AxisValue(DeviceId.Xr, axis)) || TriggerClicked(state, axis))
                _maskedXrAxes.Add(axis);
        }

        foreach (var key in Keys)
        {
            if (KeyDown(state, key))
                _maskedKeys.Add((int)key);
        }

        foreach (var button in Buttons)
        {
            if (state.IsButtonDown(_pad, (int)button))
                _maskedButtons.Add((int)button);
        }

        foreach (var button in MouseButtons)
        {
            if (MouseDown(state, button))
                _maskedMouse.Add((int)button);
        }
    }

    /// <summary>Whether the player is asking to abandon the capture rather than to bind something.
    /// Checked once a frame before <see cref="Poll"/>. Both cancel controls are masked by
    /// <see cref="Arm"/> like any other; <see cref="CancelButton"/> cancels only once held for
    /// <see cref="CancelHoldSeconds"/>, and a shorter tap is left for <see cref="Poll"/> to bind.</summary>
    public bool Cancelled(IDeviceState state)
    {
        bool key = Fresh(_maskedKeys, (int)CancelKey, KeyDown(state, CancelKey));
        bool button = Fresh(_maskedButtons, (int)CancelButton, state.IsButtonDown(_pad, (int)CancelButton));
        if (key || (button && _sticksOnly))
            return true;
        if (!button)
            return false;

        double now = _clock();
        _cancelButtonSince ??= now;
        return now - _cancelButtonSince.Value >= CancelHoldSeconds;
    }

    /// <summary>The control the player pressed since <see cref="Arm"/>, or null while none has
    /// been. The order is keys, pad, stick and hand controller buttons, the mouse, then the axes.
    /// A frame holding several answers the same way twice, and a button beats an axis a hand rests on.
    /// A key pressed under Shift, Ctrl or Alt carries them; a modifier alone is captured on release.
    /// </summary>
    public Binding? Poll(IDeviceState state)
    {
        if (_sticksOnly)
            return _sticks.PollPresses(state) ?? _sticks.PollAxes(state);

        _listening = true;
        var modifiers = HeldModifiers(state);
        foreach (var key in Keys)
        {
            if (key != CancelKey && BindingControl.ModifierOf((int)key) == KeyModifiers.None
                && Fresh(_maskedKeys, (int)key, KeyDown(state, key)))
                return new Binding(DeviceId.Keyboard, BindingControl.Key((int)key, modifiers));
        }

        if (ModifierAlone(state) is { } alone)
            return alone;

        foreach (var button in Buttons)
        {
            if (button != CancelButton
                && Fresh(_maskedButtons, (int)button, state.IsButtonDown(_pad, (int)button)))
                return new Binding(_pad, BindingControl.Button((int)button));
        }

        // CancelButton is a tap or a hold, which only its release decides, so it binds once let go
        // before Cancelled saw the hold run out. Timed here too, so a Poll without Cancelled still binds.
        if (Fresh(_maskedButtons, (int)CancelButton, state.IsButtonDown(_pad, (int)CancelButton)))
        {
            _cancelButtonSince ??= _clock();
        }
        else if (_cancelButtonSince is not null && !state.IsButtonDown(_pad, (int)CancelButton))
        {
            _cancelButtonSince = null;
            return new Binding(_pad, BindingControl.Button((int)CancelButton));
        }

        if (_sticks.PollPresses(state) is { } press)
            return press;

        foreach (int button in XrButtons)
        {
            if (Fresh(_maskedXrButtons, button, state.IsButtonDown(DeviceId.Xr, button)))
                return new Binding(DeviceId.Xr, BindingControl.Button(button));
        }

        foreach (var button in MouseButtons)
        {
            if (Fresh(_maskedMouse, (int)button, MouseDown(state, button)))
                return new Binding(DeviceId.Mouse, BindingControl.Mouse((int)button));
        }

        foreach (var axis in Axes)
        {
            if (Moved(state, axis) is not { } sign)
                continue;
            return new Binding(_pad, BindingControl.Axis((int)axis, sign, PadDeadzoneFor(_row)));
        }

        foreach (int axis in XrAxes)
        {
            if (_maskedXrAxes.Contains(axis) && TriggerClicked(state, axis))
                continue;
            if (Moved(_maskedXrAxes, axis, state.AxisValue(DeviceId.Xr, axis)) is { } sign)
                return new Binding(DeviceId.Xr, BindingControl.Axis(axis, sign, PadDeadzoneFor(_row)));
        }

        return _sticks.PollAxes(state);
    }

    private static bool Fresh(HashSet<int> masked, int index, bool down)
    {
        if (!down)
        {
            masked.Remove(index);
            return false;
        }

        return !masked.Contains(index);
    }

    private static Key[] BuildKeys()
    {
        var keys = new List<Key>();
        for (var k = Key.A; k <= Key.Z; k++)
            keys.Add(k);
        for (var k = Key.Key0; k <= Key.Key9; k++)
            keys.Add(k);
        for (var k = Key.F1; k <= Key.F12; k++)
            keys.Add(k);
        for (var k = Key.Kp0; k <= Key.Kp9; k++)
            keys.Add(k);
        keys.AddRange(new[]
        {
            Key.KpAdd, Key.KpSubtract, Key.KpMultiply, Key.KpDivide, Key.KpPeriod, Key.KpEnter,
            Key.Up, Key.Down, Key.Left, Key.Right,
            Key.Space, Key.Enter, Key.Tab, Key.Backspace,
            Key.Shift, Key.Ctrl, Key.Alt, Key.Escape,
            Key.Comma, Key.Period, Key.Slash, Key.Backslash, Key.Semicolon, Key.Apostrophe,
            Key.Bracketleft, Key.Bracketright, Key.Minus, Key.Equal, Key.Quoteleft,
        });
        return keys.ToArray();
    }

    private static JoyButton[] BuildButtons()
    {
        var buttons = new List<JoyButton>();
        for (int i = 0; i < (int)JoyButton.SdlMax; i++)
            buttons.Add((JoyButton)i);
        return buttons.ToArray();
    }

    private static JoyAxis[] BuildAxes()
    {
        var axes = new List<JoyAxis>();
        for (int i = 0; i < (int)JoyAxis.SdlMax; i++)
            axes.Add((JoyAxis)i);
        return axes.ToArray();
    }

    private static bool InBand(float travel) => travel > -RestBand && travel < RestBand;

    // The sign of a decisive move on an axis that has been seen at rest since the capture armed, or
    // null. An axis inside the rest band is unmasked here, which is the only place a mask is
    // dropped, so an axis that never rests is never a candidate.
    private static int? Moved(HashSet<int> masked, int axis, float travel)
    {
        if (InBand(travel))
        {
            masked.Remove(axis);
            return null;
        }

        if (masked.Contains(axis))
            return null;
        if (travel >= MoveThreshold)
            return 1;
        return travel <= -MoveThreshold ? -1 : null;
    }

    // A trigger is at rest only with its click let go too, since a runtime may click inside the rest
    // band. The pull that opened the capture must not finish as its answer.
    private static bool TriggerClicked(IDeviceState state, int axis) =>
        XrControls.IsTrigger(ControlKind.Axis, axis)
        && state.IsButtonDown(DeviceId.Xr, (int)XrControls.TriggerOf(XrControls.Axis(axis)!.Value.Hand));

    private static int[] XrScan(ControlKind kind, int count)
    {
        var indices = new List<int>();
        for (int i = 0; i < count; i++)
        {
            if (!XrControls.IsTrigger(kind, i))
                indices.Add(i);
        }

        return indices.ToArray();
    }

    private int? Moved(IDeviceState state, JoyAxis axis) =>
        Moved(_maskedAxes, (int)axis, state.AxisValue(_pad, (int)axis));

    private bool AtRest(IDeviceState state, JoyAxis axis) => InBand(state.AxisValue(_pad, (int)axis));

    private KeyModifiers HeldModifiers(IDeviceState state)
    {
        var held = KeyModifiers.None;
        foreach (var key in ModifierKeys)
        {
            if (KeyDown(state, key))
                held |= BindingControl.ModifierOf((int)key);
        }

        return held;
    }

    // A modifier bound on its own, which only resolves on release: while one is down it may still be
    // qualifying a key to come. Pressing a second modifier hands the pending one over, so the last
    // one released is never the answer to a chord the player abandoned.
    private Binding? ModifierAlone(IDeviceState state)
    {
        foreach (var key in ModifierKeys)
        {
            bool down = KeyDown(state, key);
            if (Fresh(_maskedKeys, (int)key, down))
            {
                _pendingModifier = (int)key;
            }
            else if (!down && _pendingModifier == (int)key)
            {
                _pendingModifier = -1;
                return new Binding(DeviceId.Keyboard, BindingControl.Key((int)key));
            }
        }

        return null;
    }

    private bool KeyDown(IDeviceState state, Key key) =>
        _readsKeyboard && state.IsKeyDown(DeviceId.Keyboard, (int)key);

    private bool MouseDown(IDeviceState state, MouseButton button) =>
        _readsKeyboard && state.IsMouseButtonDown(DeviceId.Mouse, (int)button);
}
