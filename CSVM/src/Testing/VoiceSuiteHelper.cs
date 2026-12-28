using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;

namespace CSVM.Testing;

/// <summary>The voices an aircraft carries as the types that sound them, for a suite that reads what
/// plays. The aircraft itself drives them through their interfaces.</summary>
internal static class VoiceSuiteHelper
{
    /// <summary>What the pilot at this machine hears, or null.</summary>
    internal static FlightAudio? OwnAudio(this FlightController aircraft) => aircraft.Presentation.Audio as FlightAudio;

    /// <summary>The engine as others hear it, or null.</summary>
    internal static AiEngineAudio? EngineVoice(this FlightController aircraft) => aircraft.Presentation.EngineAudio as AiEngineAudio;

    /// <summary>The guns as others hear them, or null.</summary>
    internal static AiWeaponAudio? WeaponVoice(this FlightController aircraft) => aircraft.Presentation.WeaponAudio as AiWeaponAudio;
}
