using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Net;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using Godot;

namespace CSVM.Launch;

/// <summary>What the steps of <see cref="GameSession"/>'s <c>BuildFlightRigs</c> hand on to each other,
/// beside the <see cref="BuildState"/> the whole build shares. Each field is written by one step and
/// read by later ones. It lives for that one call, so nothing here may be cached across a rebuild.
/// Module entry: docs/architecture/Launch.md on src/Launch/FlightBuild.cs.</summary>
internal sealed class FlightBuild
{
    // What the aeroplanes are built from.
    public SessionVoices Voices = null!;
    public GameZ PlanesGamez = null!;
    public AirframeStats Airframes = null!;
    public float MixGain;
    public RandomNumberGenerator PaintRng = null!;

    // Who sits where, and where each starts.
    public int[][]? PadAssignment;
    public SessionBoards Boards = null!;
    public InstantActionRuntime? IaRuntime;
    public string? IaPlaneOverride;
    public List<SpawnPoint>? SpawnList;
    public int SpawnBase;
    public IFlightStarts FlightStarts = null!;

    // The arms.
    public Messages Messages = null!;
    public WeaponDefs WeaponDefs = null!;
    public StockLoadouts StockLoadouts = null!;
    public ShakeDefs ShakeDefs = null!;
    public TurretDefs? TurretDefs;
    public ProjectilePool Projectiles = null!;
    public AnimRuntime? WorldEffects;
    public SurfaceVehicleRuntime? SurfaceVehicles;

    // The run or the match, and what its panes draw.
    public StuntMission? StuntZones;
    public StuntRace? Race;
    public NetRaceLink? RaceLink;
    public CourseVisuals? CourseVisuals;
    public IReadOnlyList<StartCountPhase>? RerunCount;
    public IReadOnlyList<StartCountPhase>? FirstCount;
    public VersusMatch? VersusMatch;
    public HudFont? HudFont;
    public Texture2D? ReticleTex;

    // The roster and what it was bound to.
    public AircraftAssemblyResources Aircraft = null!;
    public FlightWorldBindings World = null!;
    public HumanRosterBindings Seats = null!;
    public FlightRoster Roster = null!;

    // The opposition.
    public NetTrailerTargets NetTrailers = null!;
    public OppositionStage Opposition = null!;
    public List<(Node3D Node, bool Objective, string Name)> IaZeppelinSwitch = null!;
    public Messages? ObjectiveMessages;

    /// <summary>Whether an Instant Action zeppelin run is flown, which asks for the zeppelins and their
    /// generators itself.</summary>
    public bool IaZeppelinRun => IaRuntime?.IsZeppelinRun ?? false;
}
