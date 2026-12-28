using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>One aircraft's engine and nitro as others hear them, at its position and culled by
/// distance. <c>Ai.AiEngineAudio</c> is the implementation.</summary>
public interface IEngineVoice
{
    /// <summary>Drives the engine loops for one frame. A <paramref name="listener"/>, the film camera of a
    /// cutscene that poses this aircraft, stands in for the people in the session.</summary>
    void Update(float dt, in EngineDrive drive, float speedFrac, float healthFrac, bool engineDead, Vector3? listener);

    /// <summary>Runs the nitro loop's key down by <paramref name="dt"/>, or renews it when the injector
    /// <paramref name="refreshed"/> it this tick.</summary>
    void RefreshNitroLoop(bool refreshed, float dt);

    /// <summary>Follows the nitro loop of an aircraft flown elsewhere.</summary>
    void SoundNitroLoop(bool sounding);

    /// <summary>Silences every loop. The aircraft is down.</summary>
    void Stop();
}
