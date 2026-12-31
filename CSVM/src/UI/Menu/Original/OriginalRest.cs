namespace CSVM.UI.Menu.Original;

/// <summary>What the shell shows and where its cursor stands: the screen, the messagebox over it, whether a network box
/// asks, and the focused row.</summary>
internal readonly record struct OriginalStand(OriginalScreen Screen, OriginalDialog? Box, bool Asking, int Focus);

/// <summary>
/// Whether the Original shell is at rest, so that a frame need not build the screen's rows. The last whole frame asked
/// for nothing and changed nothing, and what stood on it still stands. A frame with any input ends the rest and builds
/// its own rows, so a press never acts on a row of an earlier frame.
/// </summary>
internal sealed class OriginalRest
{
    private (OriginalStand Stand, MenuPointer? Pointer, string Key)? _at;
    private bool _silent;

    /// <summary>Opens a frame. It ends the rest unless <paramref name="commands"/> ask for nothing and the pointer lies
    /// where the rest began, no button down. A seat without a pointer says nothing about it.</summary>
    public void Open(MenuCommands commands)
    {
        _silent = commands.Silent && commands.Pointer is not { AtRest: false };
        if (!_silent || (commands.Pointer != null && commands.Pointer != _at?.Pointer))
        {
            End();
        }
    }

    /// <summary>The focused row's key while the rest holds at <paramref name="stand"/>, else null.</summary>
    public string? Key(OriginalStand stand) => _at is { } at && at.Stand == stand ? at.Key : null;

    /// <summary>Ends the rest: something may have moved the rows.</summary>
    public void End() => _at = null;

    /// <summary>Closes a whole frame. The rest begins here if <paramref name="commands"/> asked for nothing and the
    /// frame changed nothing; a frame that did change something hands in no <paramref name="key"/>.</summary>
    public void Close(MenuCommands commands, OriginalStand stand, string? key) =>
        _at = _silent && key != null ? (stand, commands.Pointer, key) : null;
}
