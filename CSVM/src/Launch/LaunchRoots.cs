namespace CSVM.Launch;

/// <summary>The folders one launch stands on, as the steps of <see cref="Launcher._Ready"/> settle them.
/// Each field is written by one step and read by later ones.
/// Module entry: docs/architecture/Launch.md on src/Launch/LaunchRoots.cs.</summary>
internal sealed class LaunchRoots
{
    /// <summary>The checkout's root, or an exported build's own folder.</summary>
    public string Repo = "";

    /// <summary>The folder the game's files are read under, the repo root unless the launch names one.</summary>
    public string Data = "";

    /// <summary>The <c>CSVM_DATA_ROOT</c> variable as it stands, empty where it is not set.</summary>
    public string DataEnv = "";

    /// <summary>The mods folder, or null for a launch that reads no mods.</summary>
    public string? Mods;

    /// <summary>The checkout SDL2 is looked for in, null in an exported build.</summary>
    public string? SdlRepo;

    /// <summary>The data root SDL2 is looked for in, null where the variable names none.</summary>
    public string? SdlData;
}
