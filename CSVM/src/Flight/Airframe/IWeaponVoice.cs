namespace CSVM.Flight.Airframe;

/// <summary>One aircraft's guns as others hear them, at its position and culled by distance.
/// <c>Ai.AiWeaponAudio</c> is the implementation.</summary>
public interface IWeaponVoice
{
    /// <summary>Starts, or keeps playing, the firing loop of the guns' <c>LOOPED_SOUND_NAME</c>.</summary>
    void StartGunLoop(string? sndName);

    /// <summary>Stops the firing loop and drops its lease.</summary>
    void StopGunLoop();

    /// <summary>Holds the firing loop for <paramref name="lease"/> seconds from now. An aircraft flown
    /// elsewhere fires by events, one per round.</summary>
    void RenewGunLoop(string? sndName, float lease);

    /// <summary>Runs the lease down by one sim step.</summary>
    void StepLease(float dt);

    /// <summary>The dry trigger's one shot.</summary>
    void PlayEmptyClip();

    /// <summary>Silences the guns. The aircraft is down.</summary>
    void Stop();
}
