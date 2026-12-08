using System;
using System.Collections.Generic;
using CSVM.Utils;

namespace CSVM.Bindings;

/// <summary>One player's actions as a polling site sees them: a map, the tick's snapshot, and the
/// keyboard gate. Call <see cref="Poll"/> once per tick and then <see cref="Held"/> as often as the
/// consumer likes, which is the same shape a direct key poll has and keeps the sim a level read.
/// ⚠ <see cref="ReadsKeyboard"/> is the existing player-1-only keyboard rule, kept here rather than
/// in the map: splitscreen players 2 to 4 share the shipped defaults and must still be pad-only, so
/// the gate belongs to the seat and not to the bindings. Turning an identity into live hardware is
/// the device registry's job; this type only reads the state it is handed.
/// Several of these over one <see cref="ActionMap"/> is the supported shape where the keyboard and
/// pad halves of an action are processed apart and then summed rather than ORed. Give each reader
/// the half it owns, through this gate or a pad-muted <see cref="SeatDeviceState"/>.</summary>
public sealed class PlayerActions
{
    private static readonly InputAction[] Actions = Enum.GetValues<InputAction>();

    private readonly ActionSnapshot _snapshot = new();
    private readonly MutedKeyboard _muted = new();

    // The controls down as the load gate opened, each read released until it reads under half
    // travel (ActiveDevice.PressTravel). A trigger held through the load then does nothing on the
    // first flying frame, while another control of the same action acts at once.
    private readonly HashSet<(InputAction Action, Binding Control)> _heldThrough = new();

    // The actions with a control the latch above holds released this tick, so a log can tell a
    // swallowed control from one nobody pressed.
    private readonly bool[] _swallowed = new bool[Actions.Length];

    private readonly BindingFilter _keep;
    private readonly Predicate<(InputAction Action, Binding Control)> _unbound;

    // The held-through controls this tick's resolve met, fewer than the set holds once one is unbound.
    private int _stillHeld;

    // Built or polled while the gate was closed: the first poll after it opens arms the latch.
    private bool _behindGate = LoadGate.Closed;

    public PlayerActions()
        : this(new ActionMap(), true)
    {
    }

    public PlayerActions(ActionMap map, bool readsKeyboard)
    {
        Map = map;
        ReadsKeyboard = readsKeyboard;
        _keep = Keep;
        _unbound = Unbound;
    }

    /// <summary>This player's keymap, editable in place by a rebinding screen.</summary>
    public ActionMap Map { get; }

    /// <summary>Whether this seat reads the keyboard and mouse at all. False for a pad-only
    /// splitscreen player, whose keyboard and mouse bindings then resolve false rather than being
    /// deleted.</summary>
    public bool ReadsKeyboard { get; set; }

    /// <summary>The tick's resolved values. Reused every <see cref="Poll"/>, never a copy.
    /// </summary>
    public ActionSnapshot Current => _snapshot;

    /// <summary>Resolves every bound action out of this tick's hardware. The one place the map
    /// touches device state, so a consumer's reads cost nothing and cannot drift apart. Nothing
    /// reads while <see cref="LoadGate"/> is closed, and a control held through it reads released
    /// until it reads under half travel (<see cref="ActiveDevice.PressTravel"/>).</summary>
    public void Poll(IDeviceState state)
    {
        Array.Clear(_swallowed);
        if (LoadGate.Closed)
        {
            _behindGate = true;
            _snapshot.Reset();
            return;
        }

        if (!ReadsKeyboard)
        {
            _muted.Source = state;
            state = _muted;
        }

        if (_behindGate)
            _heldThrough.Clear();
        _stillHeld = 0;
        Map.ResolveInto(_snapshot, state, _behindGate || _heldThrough.Count > 0 ? _keep : null);
        if (_stillHeld < _heldThrough.Count)
            _heldThrough.RemoveWhere(_unbound);
        _behindGate = false;
        _muted.Source = null;
    }

    public bool Held(InputAction action) => _snapshot.Held(action);

    public float Value(InputAction action) => _snapshot.Value(action);

    /// <summary>Whether this tick reads a control of <paramref name="action"/> released because it has
    /// been down since the load gate opened. The action's other controls still read.</summary>
    public bool HeldThrough(InputAction action) => _swallowed[(int)action];

    /// <summary>The controls of <paramref name="action"/> this tick reads released because each has
    /// been down since the load gate opened. Allocates, for a log line.</summary>
    public List<Binding> HeldThroughControls(InputAction action)
    {
        var held = new List<Binding>();
        if (!_swallowed[(int)action])
            return held;
        foreach (var binding in Map.Bindings(action))
        {
            if (_heldThrough.Contains((action, binding)))
                held.Add(binding);
        }

        return held;
    }

    public float Axis(InputAction positive, InputAction negative) => _snapshot.Axis(positive, negative);

    // ⚠ The resolve calls this once per control per tick, and it is the latch's only read. A second
    // read would release a control early or arm it late. The absolute lever never comes here
    // (ResolveInto): it rests anywhere on its travel, and LeverTakeover already waits for it to move. Down is
    // PressTravel, not any travel: the pad axes bind with no deadzone, so a resting stick's drift
    // would otherwise stay held through until pushed.
    private bool Keep(InputAction action, Binding control, ControlValue read)
    {
        if (read.Value < ActiveDevice.PressTravel)
        {
            _heldThrough.Remove((action, control));
            return true;
        }

        if (!(_behindGate ? _heldThrough.Add((action, control)) : _heldThrough.Contains((action, control))))
            return true;
        _swallowed[(int)action] = true;
        _stillHeld++;
        return false;
    }

    // A held-through control the map no longer binds there would otherwise swallow the next press
    // of a rebind, and keep the filter running.
    private bool Unbound((InputAction Action, Binding Control) held)
    {
        foreach (var binding in Map.Bindings(held.Action))
        {
            if (binding == held.Control)
                return false;
        }

        return true;
    }

    // The pad-only seat's view of the tick: keyboard and mouse read as idle, every other device
    // passes straight through. A filter rather than a second state, so the registry stays the only
    // thing that talks to hardware. Mouse is silenced alongside the keyboard because both name the
    // one desktop player's own hardware, the same reasoning DeviceId gives them a singleton identity.
    private sealed class MutedKeyboard : IDeviceState
    {
        public IDeviceState? Source { get; set; }

        public bool IsKeyDown(DeviceId device, int keyCode) =>
            !Silent(device) && Source!.IsKeyDown(device, keyCode);

        public bool IsButtonDown(DeviceId device, int button) =>
            !Silent(device) && Source!.IsButtonDown(device, button);

        public bool IsMouseButtonDown(DeviceId device, int button) =>
            !Silent(device) && Source!.IsMouseButtonDown(device, button);

        public float AxisValue(DeviceId device, int axis) =>
            Silent(device) ? 0f : Source!.AxisValue(device, axis);

        public HatDirection HatState(DeviceId device, int hat) =>
            Silent(device) ? HatDirection.None : Source!.HatState(device, hat);

        private static bool Silent(DeviceId device) =>
            device.Kind == DeviceKind.Keyboard || device.Kind == DeviceKind.Mouse;
    }
}
