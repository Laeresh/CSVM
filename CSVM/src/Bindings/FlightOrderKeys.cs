using System.Collections.Generic;

namespace CSVM.Bindings;

/// <summary>The captain's four orders to the flight's AI wingmen (docs/career-mode.md, "Wingman
/// orders"), in the order of their actions from <see cref="InputAction.OrderAttackMyTarget"/>.
/// </summary>
public enum FlightOrder
{
    AttackMyTarget,
    CoverMe,
    EngageAtWill,
    UseRockets,
}

/// <summary>One seat's reading of the four order actions. A keyboard or mouse control fires its order
/// alone. A pad control fires it only while the pad half holds <see cref="InputAction.Respawn"/>, the
/// button a flying aircraft never reads. While that layer is up, the flight action sharing the pad
/// control reads released (<see cref="ActionMap.Shares(InputAction, InputAction, Binding)"/>).
/// Engine-free: the seat hands it the tick's snapshots.</summary>
public sealed class FlightOrderKeys
{
    private static readonly InputAction[] Orders =
    {
        InputAction.OrderAttackMyTarget, InputAction.OrderCoverMe,
        InputAction.OrderEngageAtWill, InputAction.OrderUseRockets,
    };

    private readonly bool[] _keyDown = new bool[Orders.Length];

    // Each pad control's raw state, under the layer or not, so a d-pad held before Y never fires.
    private readonly bool[] _padDown = new bool[Orders.Length];

    // The flight actions the layer took a pad control from, held released until that control is up.
    // Letting go of the respawn button first then hands no fresh press back.
    private readonly HashSet<InputAction> _masked = new();

    /// <summary>Whether <paramref name="action"/> is one of the four order actions.</summary>
    public static bool IsOrder(InputAction action) =>
        action >= InputAction.OrderAttackMyTarget && action <= InputAction.OrderUseRockets;

    /// <summary>Takes an order's pad control from the flight actions sharing it, while
    /// <paramref name="layer"/> is up and the pad half holds the respawn button. Each reads released on
    /// <paramref name="pads"/> (the pad half) and <paramref name="seat"/> until its control is let go.
    /// </summary>
    public void Mask(ActionMap map, ActionSnapshot pads, ActionSnapshot seat, bool layer)
    {
        if (layer && pads.Held(InputAction.Respawn))
        {
            foreach (var order in Orders)
            {
                foreach (var binding in map.Bindings(order))
                {
                    if (binding.Device.Kind != DeviceKind.Joypad)
                        continue;
                    foreach (var owner in map.OwnersOf(binding))
                    {
                        if (!IsOrder(owner) && owner != InputAction.Respawn)
                            _masked.Add(owner);
                    }
                }
            }
        }

        _masked.RemoveWhere(action => !pads.Held(action));
        foreach (var action in _masked)
        {
            pads.Store(action, ControlValue.Digital(false));
            seat.Store(action, ControlValue.Digital(false));
        }
    }

    /// <summary>The order pressed on this tick, or null. Every edge is tracked whether or not
    /// <paramref name="live"/>, so a control held through a crash fires nothing when it ends. A pad
    /// control counts only when pressed while the respawn button is already held. Two at once give the
    /// first in order.</summary>
    public FlightOrder? Pressed(ActionSnapshot keys, ActionSnapshot pads, bool live)
    {
        bool layer = pads.Held(InputAction.Respawn);
        FlightOrder? pressed = null;
        for (int i = 0; i < Orders.Length; i++)
        {
            bool key = keys.Held(Orders[i]);
            bool pad = pads.Held(Orders[i]);
            bool edge = (key && !_keyDown[i]) || (layer && pad && !_padDown[i]);
            if (edge && live && pressed == null)
                pressed = (FlightOrder)i;
            _keyDown[i] = key;
            _padDown[i] = pad;
        }

        return pressed;
    }
}
