using System;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hud;
using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Rigs;

// The aircraft as each part of Flight sees it. The members it already carries by a contract's names satisfy it unwritten.
public partial class FlightController : IMarkedAircraft, IHudEditorSeat
{
    Node3D ICombatAircraft.Node => this;

    Node3D IHudEditorSeat.Node => this;

    IAircraftBody? ICombatAircraft.Body => Body;

    bool ICombatAircraft.Racing => Modes.Racing;

    bool ICombatAircraft.IsWingman => Pilot?.Escort != null;

    float ICombatAircraft.TargetBias => Stats?.AiTargetBias ?? 0f;

    float? ICombatAircraft.HealthShare => Damage is { } d ? TargetRef.Fraction(d.WholeHealth, d.WholeHealthMax) : null;

    float? ICombatAircraft.ArmorShare => Damage is { } d ? TargetRef.Fraction(d.WholeArmor, d.WholeArmorMax) : null;

    Func<AircraftHit, bool>? IFlownAircraft.HitRouter => HitRouter;

    AiPilot? IPilotedAircraft.Pilot => Pilot;

    BreakOffTurn IPilotedAircraft.BreakOffTurn => BreakOffTurn;

    FlightHud IHudEditorSeat.PilotHud => PilotHud;

    bool IHudEditorSeat.InHeadset => Headset != null;

    int[]? IHudEditorSeat.PadDevices => Seat.PadDevices;

    /// <inheritdoc/>
    public string? DisplayNameFor(int ownTeam) =>
        MarkerName?.Invoke(ownTeam) ?? PilotName ?? (Stats is { } stats ? PlaneRoster.PlaneDisplayName(stats) : null);
}
