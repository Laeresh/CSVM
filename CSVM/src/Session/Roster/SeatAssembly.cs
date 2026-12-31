using System;
using CSVM.Display;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Net;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>One seat's aeroplane while <see cref="HumanFlightAdapter.Assemble"/> builds it: what was asked
/// for, and what the steps hand on to each other. Each field is written by one step and read by later
/// ones. ⚠ Give no closure this object. It would keep the whole build alive for as long as the aeroplane flies.
/// Module entry: docs/architecture/Session.md on src/Session/Roster/SeatAssembly.cs.</summary>
internal sealed class SeatAssembly
{
    // Who flies here. A seat has no pane when another machine or a bot flies it.
    public bool Verbose;
    public string Tag = "";
    public NetSeat? Seat;
    public bool Paneless;
    public bool FlownElsewhere;
    public bool Bot;
    public AiPilot? BotPilot;

    // What it flies.
    public string PlaneName = "";
    public PlaneStats Stats = null!;
    public PilotBonus Bonus = PilotBonus.None;
    public InstantActionMilitia? Militia;
    public string? MilitiaPattern;
    public string? MilitiaDef;
    public CustomPlaneDef? Custom;
    public string PlaneDisplay = "";

    // The model and its cockpit.
    public PaintScheme? Scheme;
    public bool PaintOwed;
    public bool XrInterior;
    public VrCockpit VrCockpit;
    public PlaneBuilder PlaneBuilder = null!;
    public Node3D PlaneModel = null!;
    public RigCockpit? BodyCockpit;
    public CockpitReseat? Reseat;
    public FlatBodyTwins? FlatBody;

    // The controller, and what the last steps place it with.
    public FlightController Controller = null!;
    public SeatArms Arms;
    public FlightStart Start;
    public CamParams CamParams = null!;

    /// <summary>The seat's index in the roster, which is its player's index.</summary>
    public required int Index { get; init; }

    /// <summary>The rig the aeroplane is built into.</summary>
    public required PlayerRig Rig { get; init; }

    /// <summary>Told of the controller once it is bound, before its weapons.</summary>
    public required Action<FlightController> OnCreated { get; init; }

    /// <summary>A mid-mission change of airframe, or null for the first build.</summary>
    public AirframeSwapRequest? Swap { get; init; }
}
