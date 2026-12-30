using CSVM.Flight.Modes;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>What the pilot at this machine hears of the aircraft under them, flat, as the aircraft
/// drives it. <c>Audio.FlightAudio</c> is the implementation. A cue method answers with the variant
/// that played, or null when none did.</summary>
public interface IOwnShipAudio
{
    /// <summary>Drives the engine, whine and rattle loops for one frame. <paramref name="firstPersonView"/>
    /// comes from the selected view, so a held look key never swaps the engine loop. Not called while
    /// the aircraft is crashed.</summary>
    void Update(float dt, in EngineDrive drive, float speedFrac, float healthFrac, bool engineDead, bool firstPersonView);

    /// <summary>One film frame of an aircraft out of flight: its engine at <paramref name="at"/>, or
    /// silent when that is null, heard from <paramref name="listener"/>.</summary>
    void StepFilmEngine(Vector3? at, in EngineDrive drive, float dt, Vector3? listener);

    /// <summary>Starts, or keeps playing, the firing loop of the guns' <c>LOOPED_SOUND_NAME</c>.</summary>
    void StartGunLoop(string? sndName);

    /// <summary>Stops the firing loop.</summary>
    void StopGunLoop();

    /// <summary>The dry trigger's one shot.</summary>
    void PlayEmptyClip();

    /// <summary>Starts, or keeps playing, the nitro sustain.</summary>
    void StartNitroLoop();

    /// <summary>Stops the nitro sustain.</summary>
    void StopNitroLoop();

    /// <summary>Holds the loops where they are while the simulation clock is halted.</summary>
    void SetPaused(bool paused);

    /// <summary>A cutscene takes the pilot out of flight, or brings them back.</summary>
    void SetOutOfFlight(bool on);

    /// <summary>Ends the flight loops and plays one plane explosion.</summary>
    void OnCrash();

    /// <summary>The earth impact over the plane explosion.</summary>
    void OnGroundExplosion();

    /// <summary>The sea impact over the plane explosion.</summary>
    void OnWaterExplosion();

    /// <summary>The propeller winding down.</summary>
    void OnEngineStop();

    /// <summary>A scrape the aircraft survives, off water or off anything else. The caller limits the rate.</summary>
    void OnGraze(bool water);

    /// <summary>A gun round the incoming-fire shield absorbed.</summary>
    string? OnWarningShot();

    /// <summary>A gun round that struck this aircraft past the shield.</summary>
    string? OnBulletHit();

    /// <summary>A canopy hole opened.</summary>
    string? OnWindowHit();

    /// <summary>One of this pilot's gun rounds struck a hostile aircraft at sim time <paramref name="now"/>.</summary>
    string? OnHitConfirm(double now);

    /// <summary>One step of a start count.</summary>
    void OnStartCount(StartCountCue cue);

    /// <summary>The danger zone camera's shutter.</summary>
    void OnDangerZoneCamera();
}
