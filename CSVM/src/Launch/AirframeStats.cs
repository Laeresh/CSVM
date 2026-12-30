using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Mech3.Files;
using CSVM.Utils;

namespace CSVM.Launch;

/// <summary>One flight's numbers per airframe: a player's flight stats, an AI pilot's, and the camera's
/// tuning. They are per plane, not per seat, since the seats of one flight can pick different aircraft.
/// Each distinct one is read once, at its first use, and logged as it appears.
/// Module entry: docs/architecture/Launch.md on src/Launch/AirframeStats.cs.</summary>
internal sealed class AirframeStats
{
    private readonly ZrdrSet _zrdr;
    private readonly Dictionary<string, PlaneStats> _stats = new();
    // The AI flavour of the same airframe is a different object off the same key, so it needs its own
    // dictionary. A session with no AI spawns parses nothing twice.
    private readonly Dictionary<string, PlaneStats> _aiStats = new();
    private readonly Dictionary<string, CamParams> _cameras = new();

    /// <summary>The numbers of <paramref name="zrdr"/>'s airframes, and of the added planes.</summary>
    public AirframeStats(ZrdrSet zrdr) => _zrdr = zrdr;

    /// <summary>The stats a player flies <paramref name="plane"/> with.</summary>
    public PlaneStats StatsFor(string plane)
    {
        if (_stats.TryGetValue(plane, out var cached))
            return cached;
        var loaded = Flight.Hangar.ModPlanes.Current.Find(plane) is { } mod ? mod.Stats(_zrdr) : PlaneStats.Load(_zrdr, plane);
        _stats[plane] = loaded;
        Log.Info("flight", $"flight stats [{loaded.DefName}]: fd_speed={loaded.FdSpeed} m/s weight={loaded.VehWeight} engine={loaded.EnginePower:0.00} torques=({loaded.PitchTorque},{loaded.RollTorque},{loaded.RudderTorque})");
        return loaded;
    }

    /// <summary>The stats an AI pilot flies <paramref name="plane"/> with, under the militia's own
    /// <paramref name="aiDef"/> where it has one.</summary>
    public PlaneStats AiStatsFor(string plane, string? aiDef)
    {
        // Keyed by both: one airframe flown by two militias is two different sets of weapons,
        // paint and skills off the same node name.
        string key = aiDef == null ? plane : $"{plane}/{aiDef}";
        if (_aiStats.TryGetValue(key, out var cached))
            return cached;
        var loaded = Flight.Hangar.ModPlanes.Current.Find(plane) is { } mod
            ? mod.Stats(_zrdr, forAi: true, aiDef) : PlaneStats.LoadForAi(_zrdr, plane, aiDef);
        _aiStats[key] = loaded;
        Log.Info("flight", $"ai flight stats [{loaded.DefName} damage:{loaded.AiDefName}]: armor={loaded.VehicleArmor:0.#} health={loaded.VehicleHealth:0.#} zones={loaded.DestroyableParts.Count} injure_anims={loaded.VehicleInjureAnims.Count}");
        return loaded;
    }

    /// <summary>The camera's tuning for <paramref name="plane"/>. Only the chase distance is applied. The
    /// line names it, so a capture's evidence is in its own log.</summary>
    public CamParams CamParamsFor(string plane)
    {
        if (_cameras.TryGetValue(plane, out var cached))
            return cached;
        var loaded = CamParams.Load(_zrdr, plane);
        _cameras[plane] = loaded;
        Log.Info("flight", $"camera [{loaded.DisplayName ?? plane}]: dist={loaded.Dist:0.##} m{(loaded.FromData ? loaded.DisplayName == null ? " (camparam default, no block of its own)" : "" : " (no camparam.json, built-in defaults)")}");
        return loaded;
    }
}
