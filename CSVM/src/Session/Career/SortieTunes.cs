using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;

namespace CSVM.Session.Career;

/// <summary>What a flown sortie runs on: its opposition, sites, gang flight, pickups and traffic, in <see cref="CareerTunes"/>,
/// read as <c>tunes.Sortie</c>. What the career's numbers are and where they come from stands on that type.</summary>
public sealed record SortieTunes
{
    /// <summary>The sortie second the turning wingman's radio warning is posted, and the seconds after it
    /// that the wingman breaks formation as an enemy. Provisional, the user to confirm.</summary>
    public float TraitorWarnSeconds { get; init; } = 40f;

    public float TraitorTurnGapSeconds { get; init; } = 5f;

    /// <summary>Seconds a wingman takes to obey a flight order at Talker 0 and at 9, linear between
    /// (wingmen-market decision 22). A quiet pilot takes seconds, a talker all but none.</summary>
    public (float AtZero, float AtNine) OrderDelaySeconds { get; init; } = (4f, 0.25f);

    /// <summary>Metres a Cover wingman strays from the captain to fight an attacker, at Talker 0
    /// and at 9, linear between. The first is the decoded escort's own break-off.</summary>
    public (float AtZero, float AtNine) CoverLeashMetres { get; init; } = (1200f, 400f);

    /// <summary>The share of its rocket wait a Use rockets wingman keeps: the wingman slot's 20 s
    /// between salvos falls to 5 s.</summary>
    public float RocketOrderRefireShare { get; init; } = 0.25f;

    /// <summary>The quiet seconds after a bag's last hit before it seals. At 10 hp a second, a bag a
    /// torpedo left at 10 hp is above 200 again 24 s after the hit. A quicker pair still bursts it.
    /// Provisional, the user to confirm.</summary>
    public double GasCellsSealDelaySeconds { get; init; } = 5.0;

    /// <summary>TUNE. The share of its range a pilot, turret or flak gun of either side notices a target at on a career night
    /// (<see cref="CareerDirector.SightOf"/>). The decoded ranges themselves never change.</summary>
    public float NightSight { get; init; } = 0.6f;

    /// <summary>TUNE. The share of its range an AI notices a target at in a career rain, storm or sandstorm. It applies when
    /// either is inside the weather (<see cref="CareerDirector.WeatherSightOf"/>) and multiplies with <see cref="NightSight"/>.</summary>
    public float RainSight { get; init; } = 0.8f;

    public float StormSight { get; init; } = 0.6f;

    public float SandstormSight { get; init; } = 0.5f;

    /// <summary>TUNE. The least share of its range an AI notices a target at when a night and a bad weather meet.</summary>
    public float MinSight { get; init; } = 0.4f;

    /// <summary>Airframe ids of the planes a new career starts with: two stock Devastators.</summary>
    public IReadOnlyList<int> StartingAirframes { get; init; } = new[] { 5, 5 };

    /// <summary>The seconds after the employer's flight turns on a far sortie that the captain, still flying, is
    /// counted home, the fight left unfinished. Provisional, the user to confirm.</summary>
    public float DoubleCrossEscapeSeconds { get; init; } = 90f;

    /// <summary>TUNE. How near, in metres on the ground plane, a gang plane flies to a waypoint to reach it.</summary>
    public float WaypointRadius { get; init; } = 500f;

    /// <summary>TUNE. Metres on the ground plane from the first dump's middle to its loose crate, outside the dump's pen.</summary>
    public float CrateOffset { get; init; } = 30f;

    /// <summary>TUNE. The crate hook's sensor (<see cref="CrateHook"/>): a sphere of this radius in metres, its middle this
    /// high over the crate. The ladder pickup's sphere is 100 m round a caboose; a crate's asks a low pass.</summary>
    public float CrateSensorRadius { get; init; } = 25f;

    public float CrateSensorHeight { get; init; } = 15f;

    /// <summary>TUNE. Metres from the crate's sensor within which a level plane's hook swings out.</summary>
    public float CrateHookOutRadius { get; init; } = 300f;

    /// <summary>TUNE. How far from its spawn point a waiting recon plane circles, metres. Provisional, retuned after the user's run.</summary>
    public float ReconNetOrbit { get; init; } = 400f;

    /// <summary>TUNE. A recon net wakes with a gang plane this near its middle on the ground plane, metres. The low figure
    /// holds under <see cref="CareerTunes.CheckpointCeiling"/> over the ground. Provisional, retuned after the user's run.</summary>
    public float ReconNetWake { get; init; } = 1000f;

    public float ReconNetWakeLow { get; init; } = 500f;

    /// <summary>TUNE. A woken recon plane past this many metres of its net's middle breaks off and flies back to sleep in it.
    /// It wakes again on <see cref="ReconNetWake"/>. Provisional, retuned after the user's run.</summary>
    public float ReconNetLeash { get; init; } = 3000f;

    /// <summary>TUNE. Seconds after a plane's launch in which a smuggling run's ceiling is not watched, the time to get down under it.</summary>
    public float SmuggleLaunchGrace { get; init; } = 15f;

    /// <summary>The pickup plane's stock airframe id, as a gang plane's build names it. Provisional, the user to confirm.</summary>
    public int RescuePickupAirframe { get; init; } = 5;

    /// <summary>Seconds after the site is reached before the pickup comes in. Provisional, the user to confirm.</summary>
    public float RescuePickupDelay { get; init; } = 5f;

    /// <summary>Metres from touchdown, on the ground plane, where the pickup's approach starts. Provisional, the user to confirm.</summary>
    public float RescueApproach { get; init; } = 600f;

    /// <summary>The least height of the approach's start over touchdown, metres. Provisional, the user to confirm.</summary>
    public float RescueApproachHeight { get; init; } = 120f;

    /// <summary>The most height of the approach's start over touchdown, metres: a site needing more to clear its ground holds no run on that heading. Provisional, the user to confirm.</summary>
    public float RescueApproachCeiling { get; init; } = 400f;

    /// <summary>The approach leg's least clearance over its ground, metres, tapering to none at the flare. Provisional, the user to confirm.</summary>
    public float RescueClearance { get; init; } = 30f;

    /// <summary>The pickup's speed down its approach and flare, m/s; it rolls out at the follower's taxi speed. Provisional, the user to confirm.</summary>
    public float RescueApproachSpeed { get; init; } = 35f;

    /// <summary>Metres before touchdown where the pickup flares. Provisional, the user to confirm.</summary>
    public float RescueFlare { get; init; } = 150f;

    /// <summary>The flare's height over touchdown, metres. Provisional, the user to confirm.</summary>
    public float RescueFlareHeight { get; init; } = 8f;

    /// <summary>Metres from touchdown to the stop, centred on the site. Provisional, the user to confirm.</summary>
    public float RescueRollout { get; init; } = 60f;

    /// <summary>The most rise the rollout's ground may have, metres. Provisional, the user to confirm.</summary>
    public float RescueRunRise { get; init; } = 2f;

    /// <summary>The radius around each flare and rollout sample no original node may stand in, metres. Provisional, the user to confirm.</summary>
    public float RescueRunClear { get; init; } = 10f;

    /// <summary>The take-off run's ground may rise this many metres per metre past the stop. Provisional, the user to confirm.</summary>
    public float RescueClimbOut { get; init; } = 0.1f;

    /// <summary>How far, in metres on the ground plane, the pickup flies from the site once airborne to have left the area. Provisional, the user to confirm.</summary>
    public float RescueLeave { get; init; } = 1200f;

    /// <summary>The steepest ground, in degrees, a target's footprint may stand on.</summary>
    public float MaxPlacementSlopeDeg { get; init; } = 8f;

    /// <summary>How far, in metres, the placer may move a target from its requested point. Hawaii's
    /// land candidates sit on hillsides, and flat ground lies within this of every strike's.</summary>
    public float MaxPlacementShift { get; init; } = 1000f;

    /// <summary>The spacing, in metres, of the placer's search rings.</summary>
    public float PlacementSearchStep { get; init; } = 50f;

    /// <summary>Each prefab's footprint radius in metres, the half-diagonal of the model it copies
    /// (<c>unit31</c> 23 by 30 m, <c>aagun01</c> 18 by 18 m). A prefab not listed takes the default.</summary>
    public IReadOnlyDictionary<string, float> PrefabFootprints { get; init; } = new Dictionary<string, float>(StringComparer.Ordinal)
    {
        ["supply_dump"] = 19f,
        ["flak_battery"] = 13f,
    };

    public float DefaultFootprint { get; init; } = 30f;

    /// <summary>The share of its thrust a damaged engine still delivers (career-loop decision 14). Thrust is
    /// the scalar the hangar's engine pick sets, so top speed falls by less than the share lost.</summary>
    public float DamagedEngineThrust { get; init; } = 0.85f;

    /// <summary>Metres from the centreline a gun muzzle still sits in the nose zone; one further
    /// out sits in its wing's zone. A hit on either zone may break that zone's muzzle. The innermost stock wing
    /// pair sits at 0.998 m (Devastator, Upper Inner Wing Guns). The outermost fuselage pair sits at 0.85 m (Kestrel, group 3).</summary>
    public float FuselageHalfWidth { get; init; } = 0.9f;

    /// <summary>Metres on the ground plane within which every objective of a near sortie lies from
    /// the mooring (zeppelin-travel decision 13). Provisional, the user to confirm.</summary>
    public float MooringRadius { get; init; } = 6000f;

    /// <summary>TUNE: the crawl, in m/s, of a surrendered prize and of the gang's zeppelin on its racetrack. A
    /// plane docks or boards at 22 m/s or more, so it still catches the hull up. Provisional, the user to confirm.</summary>
    public float HullDriftSpeed { get; init; } = 5f;

    /// <summary>TUNE: the fastest a career's hull turns, in degrees a second. Every shipped record but IA1's says 5. IA1's 15
    /// swings a bow into a plane alongside faster than it can fly clear. Provisional, the user to confirm.</summary>
    public float HullTurnRate { get; init; } = 5f;

    /// <summary>TUNE: the straights, in metres, of the racetrack the gang's zeppelin flies on a generated world.</summary>
    public float MooringTrackStraight { get; init; } = 1500f;

    /// <summary>TUNE: the radius, in metres, of that racetrack's half circles.</summary>
    public float MooringTrackRadius { get; init; } = 400f;

    /// <summary>The least air, in metres, a flown hull's keel keeps over the tallest ground, water or building under its
    /// route, on every world (<see cref="KeelClearance.Rise"/>). A route is raised to it, never lowered. It leaves room
    /// under a transport's crane for the boarding approach. Provisional, the user to confirm.</summary>
    public float HullClearance { get; init; } = 100f;

    /// <summary>Seconds the captain hangs on the gang zeppelin's trapeze before the drop (zeppelin-travel
    /// decision 14). Provisional, the user to confirm.</summary>
    public float TrapezeHangSeconds { get; init; } = 2f;

    /// <summary>Seconds a near sortie's fly-out after MISSION COMPLETED lasts: the time to fly home
    /// and hook up before it ends on the ferry fee. Provisional, the user to confirm.</summary>
    public float HomewardSeconds { get; init; } = 120f;

    /// <summary>The ordnance on every pylon of a base defence's raider: the torpedo, a round the gas
    /// bags take (<c>DAMAGES_ZEPPELIN</c>). Provisional, the user to confirm.</summary>
    public string DefenceRaiderOrdnance { get; init; } = "wep_14";

    /// <summary>The nearest a raider launches a torpedo from, metres. A torpedo flies 1200 (its <c>RANGE</c>).
    /// It cannot be shot for its first 300, so the gang gets part of its flight to shoot it down. Provisional.</summary>
    public float RaiderTorpedoMinRangeM { get; init; } = 600f;

    /// <summary>The share of the gang's turrets' scatter each point of the best gunner's skill takes off on a base defence
    /// (decision 20). Skill 9 fires at a tenth. Provisional, the user to confirm.</summary>
    public double GunnerScatterCutPerSkill { get; init; } = 0.1;

    /// <summary>The factor on a ground defence building's health, so it outlasts a raider's first pass. TUNE.</summary>
    public float GroundDefenceHealthScale { get; init; } = 3f;

    /// <summary>The share of a ground defence's buildings, flak not counted, whose loss loses the contract
    /// once strictly passed (phase 4 B19). That is 2 of 2, 2 of 3, 3 of 4, 3 of 5. Provisional, the user to confirm.</summary>
    public double GroundDefenceLossShare { get; init; } = 0.5;

    /// <summary>A ground defence raider's <c>rating_biases</c> weight toward the site's buildings (phase 4 B19), 562 m
    /// of rank. The player's weight is worth 360 m, so a building wins at an equal distance. Provisional, the user to confirm.</summary>
    public float GroundDefenceSiteBias { get; init; } = 0.75f;

    /// <summary>TUNE (#433): the share of a prize's engines dead before its escort down strikes its colours. The hull
    /// itself must be hurt; every engine dead strikes it alone. Provisional, the user to confirm.</summary>
    public double SurrenderEngineShare { get; init; } = 0.5;

    /// <summary>The prisoners a captured zeppelin yields, its captain first (A5's ranks), and the
    /// crates it carries, all of one goods kind (B13). Provisional, the user to confirm.</summary>
    public int PrizeZeppelinCaptives { get; init; } = 3;

    public int PrizeZeppelinCrates { get; init; } = 2;

    /// <summary>What a person's plane gains from a pilot rated 9 in every stat (<see cref="CareerSorties.BonusOf"/>). TUNE, felt
    /// at the controls.</summary>
    public PilotBonus FullPilotBonus { get; init; } = new()
    {
        Scatter = 0.5f,
        AimCatchup = 1.5f,
        FireRate = 1.15f,
        Turn = 1.10f,
        TopSpeed = 1.05f,
        HitShake = 0.5f,
        FlashSeconds = 0.5f,
        SonicSeconds = 0.5f,
        NitroSeconds = 1.3f,
        Injury = 0.7f,
        Dodge = 0.2f,
        StatusStep = 1,
    };

    /// <summary>The <see cref="PilotBonus.StatusStep"/> of each Sixth Sense rating from 0 to 9. TUNE.</summary>
    public IReadOnlyList<int> SixthSenseStatusSteps { get; init; } = new[] { 0, 0, 0, 0, 0, 50, 25, 10, 5, 1 };

    /// <summary>The seconds a wingman of <paramref name="talker"/> (clamped to 0 to 9) takes to obey.</summary>
    public float OrderDelay(int talker) => ByTalker(OrderDelaySeconds, talker);

    /// <summary>The Cover break-off distance of a wingman of <paramref name="talker"/>.</summary>
    public float CoverLeash(int talker) => ByTalker(CoverLeashMetres, talker);

    private static float ByTalker((float AtZero, float AtNine) ends, int talker) =>
        ends.AtZero + ((ends.AtNine - ends.AtZero) * Math.Clamp(talker, 0, CrewMember.MaxSkill) / CrewMember.MaxSkill);
}
