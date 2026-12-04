using System;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// Seat 0 with a pointer: wraps the seat that already polls the keyboard and the unclaimed pads.
/// It adds the mouse as this frame's <see cref="MenuPointer"/>, in window pixels. The click is a press edge, the wheel
/// gives its steps since the last poll and the secondary button is a held state. A click soon after the last and near it
/// is a double-click, and the Shift key is read as a click goes down. The device reads are
/// injected, so the seat itself is engine-free and a test can move the pointer by hand. A
/// presentation that reads no pointer ignores the field; the Original presentation maps it into
/// its authored space.
/// </summary>
public sealed class PointerSeat : IMenuInputSource
{
    private readonly IMenuInputSource _inner;
    private readonly Func<(float X, float Y)?> _position;
    private readonly Func<bool> _pressed;
    private readonly Func<int> _wheel;
    private readonly Func<bool> _rightPressed;
    private readonly Func<bool> _shift;
    private bool _wasPressed;

    // The time since the last click and where it landed, which a double-click comes within. A double-click spends the
    // last click, so a third click starts a new pair.
    private float _sinceClick = float.MaxValue;
    private (float X, float Y) _lastClick;

    /// <summary>A seat over <paramref name="inner"/>. The pointer's window position is <paramref name="position"/>, null
    /// for none this frame. Its primary button is <paramref name="pressed"/>. The wheel's steps since the last read,
    /// positive toward a list's foot, come from <paramref name="wheel"/>. The secondary button and the Shift key are
    /// <paramref name="rightPressed"/> and <paramref name="shift"/>. Each of the last three may be omitted.</summary>
    public PointerSeat(
        IMenuInputSource inner, Func<(float X, float Y)?> position, Func<bool> pressed, Func<int>? wheel = null,
        Func<bool>? rightPressed = null, Func<bool>? shift = null)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _position = position ?? throw new ArgumentNullException(nameof(position));
        _pressed = pressed ?? throw new ArgumentNullException(nameof(pressed));
        _wheel = wheel ?? (() => 0);
        _rightPressed = rightPressed ?? (() => false);
        _shift = shift ?? (() => false);
    }

    /// <summary>The longest gap between the two clicks of a double-click, in seconds.</summary>
    public static float DoubleClickSeconds { get; } = 0.4f;

    /// <summary>The farthest the second click of a double-click lands from the first, in window pixels.</summary>
    public static float DoubleClickReach { get; } = 6f;

    /// <summary>The wrapped seat, for the owner that still binds its devices.</summary>
    public IMenuInputSource Inner => _inner;

    public string DeviceLabel => _inner.DeviceLabel;

    public bool CapturingText
    {
        get => _inner.CapturingText;
        set => _inner.CapturingText = value;
    }

    public MenuCommands Poll(float dt)
    {
        var frame = _inner.Poll(dt);
        // The wheel is drained every frame, so steps turned with no pointer on screen do not
        // arrive as one jump when it comes back.
        int wheel = _wheel();
        if (_position() is not { } at)
        {
            _wasPressed = _pressed();
            return frame;
        }

        bool pressed = _pressed();
        bool clicked = pressed && !_wasPressed;
        _wasPressed = pressed;
        _sinceClick = _sinceClick == float.MaxValue ? float.MaxValue : _sinceClick + dt;
        bool doubled = false;
        if (clicked)
        {
            doubled = _sinceClick <= DoubleClickSeconds
                && MathF.Abs(at.X - _lastClick.X) <= DoubleClickReach && MathF.Abs(at.Y - _lastClick.Y) <= DoubleClickReach;
            (_sinceClick, _lastClick) = (doubled ? float.MaxValue : 0f, at);
        }

        return frame with { Pointer = new MenuPointer(at.X, at.Y, pressed, clicked, wheel, _rightPressed(), doubled, clicked && _shift()) };
    }

    /// <summary>Primes the wrapped seat, reads the button and drains the wheel, so a click still
    /// held or steps turned before the menu showed are not fresh input on the next frame.</summary>
    public void Prime()
    {
        _inner.Prime();
        _wasPressed = _pressed();
        _wheel();
    }
}
