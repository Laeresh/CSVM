using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CSVM.Utils;

/// <summary>Where the folders a player drops mods into are read from.</summary>
public static class ModFolders
{
    /// <summary>The mods folder under the data root.</summary>
    public const string Root = "Mods";

    private const string Prefix = Root + "/";

    /// <summary>The folders that exist for <paramref name="folder"/>, relative to the data root unless
    /// rooted, in load order. <c>Mods/HD</c> also reads the older <c>HD</c> beside <c>Mods</c>, first,
    /// so a file in <c>Mods</c> wins. Any other name is that one folder, and an empty one is none.</summary>
    public static IReadOnlyList<string> Existing(string dataRoot, string folder)
    {
        if (folder.Length == 0)
        {
            return Array.Empty<string>();
        }

        var dirs = folder.Replace('\\', '/').StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            ? new[] { Path.Combine(dataRoot, folder[Prefix.Length..]), Path.Combine(dataRoot, Root, folder[Prefix.Length..]) }
            : new[] { Path.Combine(dataRoot, folder) };
        return dirs.Where(Directory.Exists).ToArray();
    }
}
