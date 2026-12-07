using System;
using CSVM.Bindings;

namespace CSVM.Flight.Hud;

/// <summary>What the captain's order d-pad shows (docs/career-mode.md, "Wingman orders"): whether it
/// is up, which order labels glow and which flash. Attack my target, Cover and Engage at will are
/// exclusive standing orders, Cover from the start, since the wingmen start on it. Use rockets
/// glows beside the standing one while it stands; a second one withdraws it. The pad is up while the order layer is held, and for
/// <see cref="KeyShowSeconds"/> after an order given without it. Engine-free;
/// <see cref="OrderPadHud"/> draws it.</summary>
public sealed class OrderPad
{
    /// <summary>Seconds an order's label flashes once given, before it settles to its glow.</summary>
    public const float FlashSeconds = 1f;

    /// <summary>How many times a second a flashing label turns on.</summary>
    public const float FlashRate = 4f;

    /// <summary>Seconds the pad stays up after an order given with the layer not held, a keyboard's.</summary>
    public const float KeyShowSeconds = 2f;

    private readonly float[] _flash = new float[Enum.GetValues<FlightOrder>().Length];
    private float _shown;

    /// <summary>The targeting order the wingmen were last given, never <see cref="FlightOrder.UseRockets"/>.</summary>
    public FlightOrder Standing { get; private set; } = FlightOrder.CoverMe;

    /// <summary>Whether Use rockets stands; each Use rockets order turns it on or off.</summary>
    public bool Rockets { get; private set; }

    /// <summary>Whether the order layer was held on the last <see cref="Advance"/>.</summary>
    public bool Held { get; private set; }

    /// <summary>The order whose pad direction was held with the layer on the last <see cref="Advance"/>,
    /// or null. Its arm lights brighter than the standing glow ("Light the press").</summary>
    public FlightOrder? Pressed { get; private set; }

    /// <summary>Whether a <c>--debug-order-pad</c> launch keeps the pad up for a screenshot.</summary>
    public bool Pinned { get; set; }

    /// <summary>Whether the pad is drawn this frame.</summary>
    public bool Visible => Held || Pinned || _shown > 0f;

    /// <summary>An order given: it flashes, and takes the standing slot unless it is Use rockets, which toggles. Given
    /// with the layer not held, it puts the pad up for <see cref="KeyShowSeconds"/>.</summary>
    public void Give(FlightOrder order)
    {
        if (order == FlightOrder.UseRockets)
        {
            Rockets = !Rockets;
        }
        else
        {
            Standing = order;
        }

        _flash[(int)order] = FlashSeconds;
        if (!Held)
        {
            _shown = KeyShowSeconds;
        }
    }

    /// <summary>One frame of <paramref name="dt"/> seconds, with whether the order layer is held and
    /// <paramref name="padHeld"/>, the pad half's held actions. Two directions at once press the first order.</summary>
    public void Advance(float dt, bool held, Func<InputAction, bool>? padHeld = null)
    {
        Held = held;
        Pressed = null;
        foreach (var order in Enum.GetValues<FlightOrder>())
        {
            if (held && padHeld != null && Pressed == null && padHeld(InputAction.OrderAttackMyTarget + (int)order))
            {
                Pressed = order;
            }
        }

        _shown = Math.Max(0f, _shown - dt);
        for (int i = 0; i < _flash.Length; i++)
        {
            _flash[i] = Math.Max(0f, _flash[i] - dt);
        }
    }

    /// <summary>Whether <paramref name="order"/>'s label glows: the standing order, and Use rockets while it stands.</summary>
    public bool Glows(FlightOrder order) => order == FlightOrder.UseRockets ? Rockets : order == Standing;

    /// <summary>Whether <paramref name="order"/>'s label is still flashing since it was given.</summary>
    public bool Flashing(FlightOrder order) => _flash[(int)order] > 0f;

    /// <summary>Whether a flashing label is in its lit half this frame. It starts lit.</summary>
    public bool FlashLit(FlightOrder order) =>
        Flashing(order) && (int)((FlashSeconds - _flash[(int)order]) * FlashRate * 2f) % 2 == 0;
}
