using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace CSVM.Utils;

/// <summary>The folder the player's own files live in: options, bindings, campaign profiles, custom
/// planes, stunt scores, stick profiles and stunt screenshots. It is Godot's user folder unless
/// portable mode is on. A <c>portable.txt</c> beside the executable or <c>--portable</c> turns it on,
/// and the files then go to a <c>userdata/</c> folder there. A game launcher's
/// <c>RECOMPLAUNCHER_DATA</c> folder wins over both. The launcher settles it once at boot,
/// before any store opens. Godot's own log and shader cache stay in Godot's user folder either way,
/// because the engine fixes that path before any script runs.</summary>
public static class UserData
{
    /// <summary>The user argument that turns portable mode on.</summary>
    public const string PortableFlag = "--portable";

    /// <summary>The file whose presence in the run's root turns portable mode on. Its content is ignored.</summary>
    public const string MarkerFile = "portable.txt";

    /// <summary>The portable folder's name, beside the executable.</summary>
    public const string PortableFolderName = "userdata";

    /// <summary>The variable RecompLauncher and Quiver set to the folder they back up, move and keep
    /// through updates.</summary>
    public const string LauncherDataVariable = "RECOMPLAUNCHER_DATA";

    private static string? _root;

    /// <summary>Gets the folder as an OS path: the portable folder once <see cref="Settle"/> turned
    /// portable mode on, else Godot's user folder.</summary>
    public static string Root => _root ?? OS.GetUserDataDir();

    /// <summary>Gets a value indicating whether portable mode is on.</summary>
    public static bool Portable => _root != null;

    /// <summary>Turns portable mode on when <see cref="PortableFolder"/> asks for it and the folder
    /// can be created. A folder that cannot be created keeps Godot's, with a warning.</summary>
    public static void Settle(string runRoot, bool exported, IReadOnlyList<string> userArgs)
    {
        _root = null;
        string? launcherData = System.Environment.GetEnvironmentVariable(LauncherDataVariable);
        if (PortableFolder(runRoot, exported, userArgs, File.Exists, launcherData) is not { } folder)
        {
            return;
        }
        try
        {
            Directory.CreateDirectory(folder);
            _root = folder;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("core", $"portable mode: cannot create {folder}, keeping user data in {Root}: {e.Message}");
        }
    }

    /// <summary>Points every store at <paramref name="folder"/>, emptied first. A test run's suites
    /// see only the files they write themselves, never the player's profiles, which may change mid-run.</summary>
    public static void Isolate(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Directory.CreateDirectory(folder);
        _root = folder;
    }

    /// <summary>The portable folder for a run rooted at <paramref name="runRoot"/>, or null when
    /// neither <see cref="PortableFlag"/> nor <see cref="MarkerFile"/> asks for one. A repo run
    /// puts it under the git-ignored <c>.scratch/</c>, as <see cref="Log.DirectoryFor"/> does. A
    /// non-empty <paramref name="launcherData"/> wins over both.</summary>
    public static string? PortableFolder(string runRoot, bool exported, IReadOnlyList<string> userArgs, Func<string, bool> fileExists, string? launcherData = null)
    {
        ArgumentNullException.ThrowIfNull(userArgs);
        ArgumentNullException.ThrowIfNull(fileExists);
        if (!string.IsNullOrEmpty(launcherData))
        {
            return launcherData;
        }
        if (!userArgs.Contains(PortableFlag) && !fileExists(Path.Combine(runRoot, MarkerFile)))
        {
            return null;
        }
        return exported ? Path.Combine(runRoot, PortableFolderName) : Path.Combine(runRoot, ".scratch", PortableFolderName);
    }
}
