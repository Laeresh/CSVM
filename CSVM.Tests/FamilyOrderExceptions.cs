using System.Collections.Generic;

namespace CSVM.Tests;

/// <summary>
/// The type pairs that break the order inside a family, which <see cref="FamilyOrderTests"/> holds.
/// ⚠ This list only shrinks. A new pair does not belong here: move the type to the lower namespace,
/// or give that namespace an interface or a callback. A pair the code no longer has must go.
/// Ordinal order, as the test prints them.
/// </summary>
internal static class FamilyOrderExceptions
{
    internal static readonly IReadOnlyList<string> Pairs = new[]
    {
        "CSVM.Flight.Airframe.AircraftBody -> CSVM.Flight.Audio.FlightAudio",
        "CSVM.Flight.Airframe.AircraftBody -> CSVM.Flight.Audio.HitConfirmCue",
        "CSVM.Flight.Airframe.AircraftContactSweep -> CSVM.Flight.Hud.HudMessages",
        "CSVM.Flight.Airframe.AircraftPresentation -> CSVM.Flight.Ai.AiEngineAudio",
        "CSVM.Flight.Airframe.AircraftPresentation -> CSVM.Flight.Ai.AiWeaponAudio",
        "CSVM.Flight.Airframe.AircraftPresentation -> CSVM.Flight.Audio.FlightAudio",
        "CSVM.Flight.Airframe.AircraftPresentation -> CSVM.Flight.Camera.PlaneShake",
        "CSVM.Flight.Airframe.AircraftPresentation -> CSVM.Flight.Hud.SpeedCue",
        "CSVM.Flight.Airframe.AssistedFlight -> CSVM.Flight.Camera.LevelChase",
        "CSVM.Flight.Airframe.DamageLab -> CSVM.Flight.Camera.MouseCapture",
        "CSVM.Flight.Airframe.DamageLab -> CSVM.Flight.Hud.GaugeCluster",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AcquiringShooter",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiEngineAudio",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiGunner",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiModeMachine",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiNetFollower",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiPilot",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiRocketeer",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiWeaponAudio",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiWeaponsDrive",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiWeaponsShooter",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.BreakOffTurn",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.GunnerAcquisition",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.ManeuverExecutor",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Audio.EngineAudioCurves",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Audio.EngineDrive",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Audio.FlightAudio",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.CamParams",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.CameraController",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.CameraView",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.HeadLook",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.HeadLookInput",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.MouseCapture",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.PilotView",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.PilotViewMode",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.PlaneShake",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.SeatLook",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.SeatMouse",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.XrChase",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.CanopyHoleCue",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.CompassTape",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.FirstPersonDressing",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.FlightHud",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.FlightHudState",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.HudLayoutEditor",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.HudMessages",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.OrderPad",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.OrderPadHud",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.SpeedCue",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.TargetHud",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.WarningShotCue",
        "CSVM.Flight.Airframe.FlightControllerBuild -> CSVM.Flight.Ai.AiPilot",
        "CSVM.Flight.Airframe.FlightControllerBuild -> CSVM.Flight.Camera.PlaneShake",
        "CSVM.Flight.Airframe.GroundShadowPass -> CSVM.Flight.Camera.PlayerRig",
        "CSVM.Flight.Airframe.SeatControls -> CSVM.Flight.Camera.MouseCapture",
        "CSVM.Flight.Airframe.SeatWiring -> CSVM.Flight.Camera.PilotViewMode",
        "CSVM.Flight.Airframe.ZeppelinMotion -> CSVM.Flight.Ai.AiNetFollower",
        "CSVM.Flight.Audio.FlightAudio -> CSVM.Flight.Hud.CanopyHoleCue",
        "CSVM.Flight.Modes.CourseVisuals -> CSVM.Flight.Airframe.FlightController",
        "CSVM.Flight.Modes.CourseVisuals -> CSVM.Flight.Camera.PlayerRig",
        "CSVM.Flight.Modes.DangerZonePhotograph -> CSVM.Flight.Camera.CameraController",
    };
}
