using System;
using System.IO;
using CSVM.Utils;

namespace CSVM.UI.Campaign;

/// <summary>
/// EXPORT TO DESKTOP, the scrap detail view's second button (<c>uiData</c> 2412,
/// <c>FUN_00406870</c>): the open scrap's own file copied byte for byte to the desktop under its
/// own base name, overwriting whatever stood there, then the outcome reported in words. Engine-free
/// so the copy and both messages test off engine, and so a test can write somewhere other than a
/// real desktop.
/// </summary>
public static class ScrapbookExport
{
    /// <summary>Copies <paramref name="source"/> into <paramref name="folder"/>, the user's desktop
    /// when none is given, as <paramref name="name"/> or else the source's own base name. Returns
    /// whether it landed and either the name it landed as or the reason it did not, which are
    /// langui 705's and 706's own arguments.</summary>
    public static (bool Saved, string Detail) ToDesktop(string source, string? folder = null, string? name = null) =>
        Write(() => File.ReadAllBytes(source), name ?? Path.GetFileName(source), folder);

    /// <summary>The same for a file already in memory, a shipped scrap out of the game files,
    /// written as <paramref name="name"/>.</summary>
    public static (bool Saved, string Detail) ToDesktop(Func<byte[]> bytes, string name, string? folder = null) =>
        Write(bytes, name, folder);

    private static (bool Saved, string Detail) Write(Func<byte[]> bytes, string name, string? folder)
    {
        string target = folder ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (target.Length == 0 || name.Length == 0)
        {
            return (false, Lines.Text("campaign.no_desktop"));
        }

        try
        {
            File.WriteAllBytes(Path.Combine(target, name), bytes());
            return (true, name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or NotSupportedException or ArgumentException or InvalidDataException)
        {
            return (false, e.Message);
        }
    }
}
