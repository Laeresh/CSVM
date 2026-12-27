using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// The pictures a player may give their captain: every PNG and JPG directly in <c>&lt;dataRoot&gt;/Mods/Captains</c>. The folder is
/// listed anew each time, so a picture dropped in while the game runs is there. The one picked is copied into the save.
/// </summary>
public static class CaptainPictures
{
    /// <summary>The run's folder, null until the launcher names it. No <c>--det</c> or test run reads the player's.</summary>
    public static string? Folder { get; set; }

    /// <summary>The captains' folder under the data root, or under the mods folder <paramref name="mods"/> (<c>--mods=</c>).</summary>
    public static string FolderIn(string dataRoot, string mods = ModFolders.Root) => Path.Combine(dataRoot, mods, "Captains");

    /// <summary>The paths of the pictures in <paramref name="folder"/>, by name; none where it does not exist. A file that is no
    /// picture or too large is left out and logged.</summary>
    public static IReadOnlyList<string> In(string? folder)
    {
        if (folder == null || !Directory.Exists(folder))
        {
            return Array.Empty<string>();
        }

        return Directory.EnumerateFiles(folder).Where(ModPeople.NamesPicture).Order(StringComparer.OrdinalIgnoreCase).Where(path =>
        {
            string? wrong = ModPeople.PictureFault(path);
            if (wrong != null)
            {
                Log.Warn("core", $"captain picture {Path.GetFileName(path)} left out: it {wrong}");
            }

            return wrong == null;
        }).ToList();
    }
}
