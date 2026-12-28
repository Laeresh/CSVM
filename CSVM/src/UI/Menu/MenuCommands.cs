namespace CSVM.UI.Menu;

/// <summary>
/// One seat's menu input source: whatever devices feed that seat, polled once per frame into
/// semantic commands. Not synonymous with a pad. A source may read the keyboard plus every
/// unclaimed pad, one claimed pad, a mouse, or later a HOTAS/HOSAS binding, and a presentation
/// cannot tell which; device knowledge stays on this side of the seam.
/// </summary>
public interface IMenuInputSource
{
    /// <summary>What drives this seat, for join strips and device labels.</summary>
    string DeviceLabel { get; }

    /// <summary>Whether the seat's typed characters currently feed a text field. While true the
    /// source itself silences its letter aliases, so typing a name cannot walk the cursor.</summary>
    bool CapturingText { get; set; }

    /// <summary>Reads the seat's devices and returns this frame's commands.</summary>
    MenuCommands Poll(float dt);

    /// <summary>Seeds edge detection from the current device state, so a button still held from
    /// whatever showed the menu is not read as a fresh press on the next frame.</summary>
    void Prime();
}

/// <summary>The pointer half of one seat's commands, in window pixels; the active presentation
/// maps it into its own canvas (the Original presentation through <see cref="Boards.BoardFit"/>). A
/// source with no pointer reports null, not a zeroed position. The <paramref name="Wheel"/> is the
/// wheel's steps this frame, positive toward a list's foot, which a presentation turns into steps of the list under it.
/// The secondary button, <paramref name="RightPressed"/>, is a held state driving no command, all the one screen
/// reading it needs. A <paramref name="DoubleClicked"/> click came soon after the last and near it, a
/// <paramref name="Shift"/> one with the Shift key held.</summary>
public readonly record struct MenuPointer(
    float X, float Y, bool Pressed, bool Clicked, int Wheel = 0, bool RightPressed = false, bool DoubleClicked = false, bool Shift = false)
{
    /// <summary>Whether no button is down and the wheel stands, wherever the pointer is.</summary>
    public bool AtRest => !Pressed && !Clicked && Wheel == 0 && !RightPressed;
}

/// <summary>
/// One frame of one seat's semantic menu commands, already device-neutral: cursor steps arrive
/// with auto-repeat applied, presses are edges, text arrives as typed characters. A presentation
/// reads meaning (accept, back, join) and never a key, button or axis, which is what lets
/// keyboard, mouse, pad and a future flight-control setup share one contract.
/// </summary>
public sealed record MenuCommands
{
    /// <summary>The idle frame: no movement, no presses, nothing typed, no pointer.</summary>
    public static readonly MenuCommands None = new();

    /// <summary>Vertical cursor step: −1 up, +1 down, 0 none.</summary>
    public int MoveY { get; init; }

    /// <summary>Horizontal cursor or stepper step: −1 left, +1 right, 0 none.</summary>
    public int MoveX { get; init; }

    /// <summary>Confirm the focused thing (edge).</summary>
    public bool Accept { get; init; }

    /// <summary>Whether <see cref="Accept"/> came from no keyboard key: a pad, a stick or a pointer.
    /// A text field answers such a press with the on-screen keyboard where one exists
    /// (<see cref="Utils.ScreenKeyboard"/>). A key's press stays the field's own Enter.</summary>
    public bool KeylessAccept { get; init; }

    /// <summary>Leave the current screen or modal (edge).</summary>
    public bool Back { get; init; }

    /// <summary>The join gesture from a device this seat could claim (edge).</summary>
    public bool Join { get; init; }

    /// <summary>Open the loadout for whatever the screen is about (edge).</summary>
    public bool Loadout { get; init; }

    /// <summary>Open the screen's contents list, the Instant Action presets (edge). A career Legends briefing replays on it.</summary>
    public bool Contents { get; init; }

    /// <summary>Step to the previous tab of a tabbed screen (edge). Never raised while the seat
    /// captures text.</summary>
    public bool PreviousTab { get; init; }

    /// <summary>Step to the next tab of a tabbed screen (edge), under <see cref="PreviousTab"/>'s rule.</summary>
    public bool NextTab { get; init; }

    /// <summary>Step a page's filter back (edge), such as the Market tab's, under <see cref="PreviousTab"/>'s rule.</summary>
    public bool PreviousFilter { get; init; }

    /// <summary>Step a page's filter on (edge), under <see cref="PreviousTab"/>'s rule.</summary>
    public bool NextFilter { get; init; }

    /// <summary>Scroll the screen's list without moving the cursor: −1 toward its head, +1 toward its
    /// foot, 0 none (auto-repeat already applied). The pad's right stick.</summary>
    public int ScrollY { get; init; }

    /// <summary>Characters typed this frame while the seat is capturing text, else "".</summary>
    public string Typed { get; init; } = string.Empty;

    /// <summary>Delete one character of captured text (edge).</summary>
    public bool Erase { get; init; }

    /// <summary>Insert the clipboard into captured text (edge): Ctrl+V or Shift+Insert.</summary>
    public bool Paste { get; init; }

    /// <summary>Clear the highlighted control on a rebinding page (edge).</summary>
    public bool Unbind { get; init; }

    /// <summary>This seat's pointer, or null when its devices have none.</summary>
    public MenuPointer? Pointer { get; init; }

    /// <summary>Whether this seat's hints name its pad rather than its keyboard: the side its last
    /// real press came from (<see cref="Bindings.ActiveDevice"/>). It commands nothing; a screen
    /// reads it only to word a hint.</summary>
    public bool OnPad { get; init; }

    /// <summary>Whether the frame commands nothing, the pointer and the hint side left out. ⚠ A presentation may skip
    /// work on such a frame, so a command added to this record is read here too.</summary>
    public bool Silent =>
        MoveY == 0 && MoveX == 0 && ScrollY == 0 && Typed.Length == 0
        && !(Accept || KeylessAccept || Back || Join || Loadout || Contents || Erase || Paste || Unbind)
        && !(PreviousTab || NextTab || PreviousFilter || NextFilter);
}
