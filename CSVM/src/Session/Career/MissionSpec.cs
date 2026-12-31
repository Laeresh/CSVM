using System;
using System.Collections.Generic;
using CSVM.Session.InstantAction;
using Godot;

namespace CSVM.Session.Career;

/// <summary>When an enemy flight joins the sortie: at the start, with the one reserve wave, or with
/// the contract's rolled ambush (phase 4 B17).</summary>
public enum EnemyWave
{
    Initial,
    Reserve,

    /// <summary>Released once half the first wave is down. ⚠ No objective names it: a released ambush
    /// holds the ending until it is down, and one never released holds nothing.</summary>
    Ambush,

    /// <summary>A third party's flight (<see cref="MissionSpec.ThirdParties"/>), joining at its
    /// <see cref="EnemyFlight.Arrives"/>. ⚠ No objective names it and the ending never waits for it.</summary>
    Third,

    /// <summary>The employer's flight of a double-cross (B13), in <see cref="MissionSpec.ThirdParties"/> on the enemy
    /// team, inert until every primary is met. ⚠ No objective names it: once released it holds the ending until it is
    /// down or the captain gets home.</summary>
    DoubleCross,
}

/// <summary>Who a third party is (living-sky decision 6), by whom it hunts. Each draws on its own key of
/// <see cref="MissionGenerator.ThirdStream"/>, so one never moves another.</summary>
public enum ThirdParty
{
    /// <summary>Bounty hunters after the gang, on the enemy team, from heat <see cref="Heat.HuntersLine"/>.</summary>
    Hunters,

    /// <summary>Hunters after the contract's pirate gang, on the gang's team once it is famous.</summary>
    PirateHunters,

    /// <summary>A rival with a grudge working the region, on team 3 against everyone.</summary>
    Rival,

    /// <summary>The employer's friendly flight (<see cref="Contract.Support"/>), on the gang's team.</summary>
    Support,

    /// <summary>The target gang's ally (<see cref="Rival.Ally"/>), on the enemy team.</summary>
    Ally,
}

/// <summary>What releases the reserve wave, and each later stage of it (<see cref="EnemyFlight.Stage"/>) counted from the stage before.</summary>
public enum ReserveTrigger
{
    /// <summary>A delay after the start, <see cref="MissionSpec.ReserveDelaySeconds"/>.</summary>
    TimeElapsed,

    /// <summary>The first placed ground target is destroyed.</summary>
    FirstTargetDestroyed,

    /// <summary>Half the first wave is down, a base defence's second raider wave (zeppelin-travel decision 22).</summary>
    HalfFirstWaveDown,

    /// <summary>A smuggling run's first alert over its ceiling (B12, <see cref="Site.StepCeiling"/>); it never comes on its own.</summary>
    Alert,
}

/// <summary>What releases one later wave of an authored scenario on its own (<see cref="StageJoin"/>), counted from the mission start.</summary>
public enum WaveJoinWhen
{
    /// <summary>At the mission start.</summary>
    MissionStart,

    /// <summary>A delay after the mission start.</summary>
    TimeElapsed,

    /// <summary>Half of another wave is down, once that wave has joined.</summary>
    WaveHalfDown,

    /// <summary>All of another wave is down, once that wave has joined.</summary>
    WaveAllDown,

    /// <summary>The first placed ground target is destroyed.</summary>
    FirstTargetDestroyed,

    /// <summary>A smuggling run's first alert.</summary>
    Alert,
}

/// <summary>What an objective asks.</summary>
public enum ObjectiveKind
{
    /// <summary>Destroy every enemy aircraft of one wave.</summary>
    DestroyWave,

    /// <summary>Destroy every placed ground target, or with <see cref="MissionObjective.Site"/> set every target of that site.</summary>
    DestroyTargets,

    /// <summary>Shoot down the contract's ace, the flight marked <see cref="EnemyFlight.Ace"/>.</summary>
    DestroyAce,

    /// <summary>Destroy every broadside cannon of <see cref="MissionSpec.EnemyZeppelin"/>.</summary>
    DestroyCannons,

    /// <summary>Bring <see cref="MissionSpec.EnemyZeppelin"/> down on its gas bags, or board it once it
    /// has surrendered (phase 4 B13, <see cref="Boarding"/>).</summary>
    DestroyZeppelin,

    /// <summary>Board <see cref="MissionSpec.EnemyZeppelin"/> once it has surrendered, a cargo raid's
    /// primary (phase 4 B11). The hull falling fails it.</summary>
    CaptureCargo,

    /// <summary>Keep <see cref="MissionSpec.Client"/> flying for <see cref="CareerTunes.EscortSeconds"/>, or
    /// until every raider is down, an escort's primary (phase 4 B14). The hull falling fails it.</summary>
    EscortHull,

    /// <summary>Fly within <see cref="SortieTunes.WaypointRadius"/> of the <see cref="MissionSpec.Waypoints"/> entry its
    /// <see cref="MissionObjective.Site"/> names, every earlier one reached first. A recon's checkpoint is also flown under
    /// <see cref="CareerTunes.CheckpointCeiling"/> and within <see cref="CareerTunes.CheckpointRadius"/>, a smuggling run's under <see cref="CareerTunes.SmuggleCeiling"/>.</summary>
    ReachWaypoint,

    /// <summary>Hook the loose crate a strike leaves by its first site's dump and carry it to the sortie's end, a secondary
    /// (D31, <see cref="CrateHook"/>). It pays no bonus: the crate goes into the hold. It never holds the ending.</summary>
    HookCrate,

    /// <summary>Fly <see cref="CareerTunes.ReconLeave"/> clear of the last of <see cref="MissionSpec.Waypoints"/> once every
    /// one is reached, a recon's last primary.</summary>
    LeaveArea,

    /// <summary>Finish an air race in a paying place (<see cref="ContractTunes.AirRacePurses"/>), its one primary. No mission spec carries it.</summary>
    FinishRace,

    /// <summary>A rescue's primary: the pickup plane lands at the first of <see cref="MissionSpec.Waypoints"/>, waits and flies
    /// <see cref="SortieTunes.RescueLeave"/> clear of it.</summary>
    PickUp,

    /// <summary>A train defence's primary: <see cref="MissionSpec.Train"/> reaches the end of its run, or every raider is down, with its
    /// locomotive running. Its own kind, since <see cref="EscortHull"/>'s clock does not apply to a train.</summary>
    TrainSafe,

    /// <summary>A train attack's primary: the locomotive of <see cref="MissionSpec.Train"/> destroyed before the train reaches the end
    /// of its run.</summary>
    StopTrain,

    /// <summary>Fly through both gates of every danger zone of the world, in any order, an exhibition's primary (<see cref="ExhibitionShow"/>).</summary>
    FlyZones,
}

/// <summary>Pilot skill of an enemy flight, lowest first. The AI's parameters map from it on the
/// flight side; the generator uses it only to value the plane.</summary>
public enum SkillTier
{
    Rookie,
    Regular,
    Veteran,
    Ace,
}

/// <summary>One enemy aircraft: its airframe, skill, start, heading, patrol route if any,
/// wave (a reserve's <see cref="Stage"/>, B12) and cost. The <see cref="Ace"/> flag
/// marks the one flown by <see cref="MissionSpec.Ace"/>, or in a third party by <see cref="MissionSpec.RivalAce"/>, or by
/// <see cref="MissionSpec.GuestAces"/> at <see cref="GuestAce"/>, -1 for none. It flies on engine team <see cref="Team"/>
/// in <see cref="Faction"/>'s livery and planes, null for the contract's target. A third
/// party's flight, its <see cref="Party"/> named, joins <see cref="Arrives"/> seconds in, 0 at the start; a <see cref="TakeOff"/> flight rolls
/// those from the ground <see cref="TakeOffDelay"/> seconds after its release. <see cref="Rebel"/> (B16) is the index
/// of the gang seat in <c>CareerSortieSpec.Rebels</c> it flies against the gang, -1 for none; <see cref="Camera"/> marks the studio's camera plane.
/// A waypoint patrol's flight meets the flight on its <see cref="Leg"/> (<see cref="MissionGenerator.WithWaypoints"/>), a recon's
/// sleeps in the <see cref="Net"/> off that checkpoint, -1 for none.</summary>
public readonly record struct EnemyFlight(int Airframe, SkillTier Skill, Vector3 Position, float HeadingDeg, string? Route, EnemyWave Wave, int Value, bool Ace = false,
    int Team = InstantActionRuntime.EnemyTeam, string? Faction = null, float Arrives = 0f, int Rebel = -1, bool Camera = false, int Leg = -1,
    string? Livery = null, // A unique contract's wave paints in its own militia's livery, over the sortie's.
    ThirdParty? Party = null, int Net = -1, int Stage = 0,
    Mech3.Files.AiSkillVector? Stats = null, // B13: a scenario flight's own ratings, flown over Skill's; Skill is then the nearest tier, for value.
    int GuestAce = -1, IReadOnlyList<Vector3>? TakeOff = null, float TakeOffDelay = 0f,
    float Ring = 0f, // A scenario plane circles at this radius where its Route finds no net, 0 for no patrol (Opposition.StepRings).
    float Engage = 0f, float Leash = 0f, // A patrolling scenario plane's ranges off its patrol, Engage 0 the default, Leash 0 for none (Opposition.StepLeashes).
    bool AtEntry = false); // Placed at a scenario's entry marker: a reserve plane then rings its spawn, not the centre.

/// <summary>One ground target to place: a prefab id and the ground point under it. The placer
/// finds the height and refuses a point the built world rejects. <see cref="Site"/> is the strike site it stands at, 0 for the first.</summary>
public readonly record struct TargetPlacement(string Prefab, float X, float Z, int Value, int Site = 0);

/// <summary>One objective. A primary one must be met for the contract to pay; a secondary one
/// pays extra. A multi-site strike's <see cref="ObjectiveKind.DestroyTargets"/> names its <see cref="Site"/>; -1 is every site.
/// A <see cref="ObjectiveKind.ReachWaypoint"/> names its waypoint's index there.</summary>
public readonly record struct MissionObjective(ObjectiveKind Kind, bool Primary, EnemyWave Wave = EnemyWave.Initial, int Site = -1);

/// <summary>A reserve stage's own trigger. <see cref="AfterStage"/> is the stage a half- or all-down counts, -1 for the first wave.</summary>
public sealed record StageJoin(WaveJoinWhen When, int DelaySeconds = 0, int AfterStage = -1);

/// <summary>
/// A generated sortie, engine-free: the one input the session needs to build it. It names the
/// player's start, the wingman seats, every enemy aircraft, every ground target, the objectives
/// and the reserve wave's trigger. The same contract seed always yields the same spec.
/// </summary>
public sealed record MissionSpec
{
    public required JobType Job { get; init; }

    public required int Threat { get; init; }

    public required ulong Seed { get; init; }

    /// <summary>The chapter world the sortie flies, whose hulls the briefing's engine goal reads. Null on a generated stage,
    /// whose borrowed hulls pool their engines, and on a hand-built spec. The generator sets it from the contract.</summary>
    public string? ChapterWorld { get; init; }

    /// <summary>The set piece the job is about (<see cref="SetPieceWorlds.PlaceOf"/>), which the briefing names. Null for a job about none.</summary>
    public string? Place { get; init; }

    /// <summary>The area's centre: the route's centre on a patrol and a bounty, the target cluster's on
    /// a strike. On a duel it is midway between the captain and the ace. On a client defence, an escort,
    /// an assault and a cargo raid it is the hull's record position.</summary>
    public required Vector3 Centre { get; init; }

    public required Vector3 PlayerStart { get; init; }

    public required float PlayerHeadingDeg { get; init; }

    /// <summary>Wingman seats the sortie flies: the flight check's, up to <see cref="MissionGenerator.MaxWingmen"/>, then
    /// those added for a scenario's guests (<see cref="CareerSorties.SeatGuests"/>).</summary>
    public required int WingmanSeats { get; init; }

    /// <summary>The patrol route the flight is sent along, or null on a strike.</summary>
    public string? Route { get; init; }

    /// <summary>The sortie's own loop round its target or area, joined to the nearest route (<see cref="MissionGenerator.WithLoop"/>).
    /// Its first wave flies it. Null where the catalogue's routes alone are flown.</summary>
    public RouteSite? Loop { get; init; }

    /// <summary>The waypoints the flight flies in order from its start, each at its flying height; empty on a sortie with
    /// none (<see cref="MissionGenerator.WithWaypoints"/>). A recon's are its checkpoints.</summary>
    public IReadOnlyList<Vector3> Waypoints { get; init; } = Array.Empty<Vector3>();

    public required IReadOnlyList<EnemyFlight> Enemies { get; init; }

    public required IReadOnlyList<TargetPlacement> Targets { get; init; }

    /// <summary>The base pads a strike's or a ground defence's buildings stand on, none where the catalogue offers no pad.</summary>
    public IReadOnlyList<PadSite> Pads { get; init; } = Array.Empty<PadSite>();

    /// <summary>The site a strike or a ground defence names (<see cref="MissionGenerator.SettlementFor"/>), null elsewhere. Its
    /// buildings stand in a town; a pirate base's or a set piece's own models are the targets.</summary>
    public SettlementSite? Settlement { get; init; }

    /// <summary>A rescue's pickup site and the heading of its run, its one waypoint; null elsewhere.</summary>
    public PickupSite? Pickup { get; init; }

    /// <summary>A train job's run on its world's rail, the train spawned at its start. A defence's train is the player's team's, an
    /// attack's the enemy's. Null elsewhere.</summary>
    public TrainRun? Train { get; init; }

    public required IReadOnlyList<MissionObjective> Objectives { get; init; }

    public required ReserveTrigger ReserveTrigger { get; init; }

    public required int ReserveDelaySeconds { get; init; }

    /// <summary>Each reserve stage's own trigger by stage, a null or missing one joining on <see cref="ReserveTrigger"/> counted from the stage before.</summary>
    public IReadOnlyList<StageJoin?> StageJoins { get; init; } = Array.Empty<StageJoin?>();

    /// <summary>The opposition budget the threat rating gave, and how much of it was spent.</summary>
    public required int Budget { get; init; }

    public required int Spent { get; init; }

    /// <summary>The gang's zeppelin at its world's mooring on a sortie near it and on every base
    /// defence, null on a far one (zeppelin-travel decision 13). It flies on the player's team and costs the opposition budget nothing.</summary>
    public ZeppelinSite? Zeppelin { get; init; }

    /// <summary>A client defence's or an escort's hull at its record's position, null on every other job. It
    /// flies on the player's team and costs the opposition budget nothing. An escort's flies its record's route.</summary>
    public ZeppelinSite? Client { get; init; }

    /// <summary>A zeppelin assault's target or a cargo raid's transport at its record's position, null on
    /// every other job. It flies its record's route on the enemy team, its <see cref="ContractTunes.ZeppelinHullValue"/>
    /// in <see cref="Spent"/>.</summary>
    public ZeppelinSite? EnemyZeppelin { get; init; }

    /// <summary>The name of <see cref="Client"/>'s ship, its scenario's or one of its owner's (<see cref="ShipNames.Of"/>). Null
    /// with no client's hull.</summary>
    public string? ClientName { get; init; }

    /// <summary>The name of <see cref="EnemyZeppelin"/>'s ship, as <see cref="ClientName"/> is had. Null with no enemy hull.</summary>
    public string? EnemyZeppelinName { get; init; }

    /// <summary>The contract's ace on a bounty or a duel, null on every other job: a rival's roster ace (B12) or one rolled
    /// from the seed. Its <see cref="RolledAce.Value"/> is in <see cref="Spent"/>.</summary>
    public RolledAce? Ace { get; init; }

    /// <summary>A co-op duel's aces past <see cref="Ace"/>, one for each guest in seat order, each met head-on by that guest.
    /// Empty on every other sortie. Their values are in <see cref="Spent"/>.</summary>
    public IReadOnlyList<RolledAce> GuestAces { get; init; } = Array.Empty<RolledAce>();

    /// <summary>The rival's roster ace leading its team 3 flight (B12), the flight in <see cref="ThirdParties"/> marked
    /// <see cref="EnemyFlight.Ace"/>; null when no rival or no ace of it flies.</summary>
    public RolledAce? RivalAce { get; init; }

    /// <summary>The mission folder of the same world whose <c>weather.json</c> the sortie flies, the
    /// contract's rolled <see cref="ContractModifiers.Weather"/>; null flies the world's own <c>IA1</c> weather.</summary>
    public string? WeatherMission { get; init; }

    /// <summary>Whether the sortie flies the night its contract rolled (<see cref="ContractModifiers.RolledNight"/>), which pays
    /// as a weather does.</summary>
    public bool RolledNight { get; init; }

    /// <summary>Whether the sortie flies the weather kind its contract rolled (<see cref="ContractModifiers.Overlay"/>), not one a
    /// flag named, which pays the kind's share.</summary>
    public bool OverlayFlown { get; init; }

    /// <summary>The contract's rolled bonus objectives (<see cref="ContractModifiers.Bonuses"/>), in roll
    /// order. ⚠ Never in <see cref="Objectives"/>: the ending waits for every objective, and a bonus is
    /// settled at the ending.</summary>
    public IReadOnlyList<BonusObjective> Bonuses { get; init; } = System.Array.Empty<BonusObjective>();

    /// <summary>How many of <see cref="Bonuses"/>, from the first, the board revealed; the HUD names only these.</summary>
    public int RevealedBonuses { get; init; }

    /// <summary>Whether the board revealed the contract's ambush; the radio then calls it at the start.</summary>
    public bool AmbushRevealed { get; init; }

    /// <summary>The flights of third parties (<see cref="MissionGenerator.WithThirdParties"/>), each on its own
    /// team and in <see cref="EnemyWave.Third"/>, the employer's double-cross in <see cref="EnemyWave.DoubleCross"/>. ⚠ Never in <see cref="Enemies"/>: no objective counts one, and
    /// neither <see cref="Budget"/> nor <see cref="Spent"/> holds them.</summary>
    public IReadOnlyList<EnemyFlight> ThirdParties { get; init; } = System.Array.Empty<EnemyFlight>();

    /// <summary>Whether the board revealed the contract's double-cross (B13); the radio then calls it at the start.</summary>
    public bool DoubleCrossRevealed { get; init; }

    /// <summary>The event sortie the contract flies (B16, <see cref="Contract.Event"/>), null for a board contract.</summary>
    public EventSortieKind? Event { get; init; }

    /// <summary>A unique contract's Instant Action preset (<see cref="Contract.Preset"/>), which the briefing names; null otherwise.</summary>
    public int? Preset { get; init; }

    /// <summary>The authored scenario the sortie flies (<see cref="ScenarioMission"/>), whose name and briefing the briefing shows; null for a preset and a generated contract.</summary>
    public Scenario? Scenario { get; init; }

    /// <summary>A base defence met on the way with no zeppelin, <see cref="DefenceKind.Crossing"/> (C21) or
    /// <see cref="DefenceKind.Overland"/> (C22); null on every other sortie. The briefing reads it.</summary>
    public DefenceKind? OnTheWay { get; init; }
}
