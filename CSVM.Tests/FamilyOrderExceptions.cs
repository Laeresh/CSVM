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
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AcquiringShooter",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiGunner",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiModeMachine",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiPilot",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiRocketeer",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiWeaponsDrive",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.AiWeaponsShooter",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.BreakOffTurn",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.GunnerAcquisition",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Ai.ManeuverExecutor",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.CamParams",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.CameraController",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.CameraView",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.HeadLook",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.HeadLookInput",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.SeatLook",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Camera.XrChase",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.CompassTape",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.FirstPersonDressing",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.FlightHud",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.FlightHudState",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.HudLayoutEditor",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.HudMessages",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.OrderPad",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.OrderPadHud",
        "CSVM.Flight.Airframe.FlightController -> CSVM.Flight.Hud.TargetHud",
    };
}
