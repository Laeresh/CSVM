using CSVM.Utils;

namespace CSVM.UI.Menu;

/// <summary>
/// The words a folder button's screen shows: the version stamp's logs and user folder icons and the
/// Controls screen's stick profiles button. CSVM's own, since the original game has no such button.
/// </summary>
public static class FolderButtonText
{
    /// <summary>What a folder button's screen says when Steam's Game Mode refused the open. Game
    /// Mode shows no window but the game's, so no file browser either.</summary>
    public static string DesktopModeOnly => Lines.Text("shell.desktop_mode_only");
}
