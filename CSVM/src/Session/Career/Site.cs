using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.City;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A career sortie's site, which <see cref="CareerDirector"/> composes as <c>director.Site</c>: the placed ground targets,
/// the zeppelin runtime holding the sortie's hulls, and the prize. It places the targets as world-model copies and arms
/// each hull at the launch. It steps an assault's broadside, the prize's surrender and boarding and the crane's docking
/// film, and answers whether an objective is met. The director calls each step in its <c>Step</c>'s order.
/// </summary>
internal sealed class Site
{
    /// <summary>The objective site an assault or a cargo raid marks on its surrendered prize's dock.</summary>
    internal const string BoardingSite = "career_boarding";

    /// <summary>The objective site a train job marks on its locomotive, the attack's target or the defence's charge, on the moving
    /// engine until the train stops or arrives.</summary>
    internal const string TrainSite = "career_locomotive";

    /// <summary>The docking film's episode on the session's cutscene host (<see cref="BeginDockingFilm"/>).</summary>
    internal const string DockingFilm = "career_docking";

    /// <summary>Metres past a target's footprint cleared of plants, so none grows through it.</summary>
    internal const float VegetationClearance = 5f;

    /// <summary>The rating_biases pattern a ground defence raider's gunner gives the placed targets' holders (B19).</summary>
    internal const string SiteBiasPattern = TargetHolder + "*";

    // Each placed target's holder is this plus its index. A pool's owner tree carries the holder's name,
    // so a ground defence raider's rating_biases pattern reaches the site's buildings through it (B19).
    private const string TargetHolder = "career_target_";

    // Every generated model's root is named pm_<model>_<index> (GeneratedModels.Builder).
    private const string GeneratedModelPrefix = "pm_";

    // A cargo zeppelin's side crane and its hook, boarded on a raid. Every world's cargo hulls carry the same rig.
    private const string Crane = "zcrane";
    private const string CraneHook = "zcrane_hook";
    private const string StoryPods = "brokenzep";

    // C4/M03's docking on that crane (docs/career-mode.md): cg_hookup_player hooks the plane and runs
    // cg_hook_motion's crane scripts, then cg_unhook_player lets it go. Their scripts fit any world's crane.
    private const string DockingWorld = "C4";
    private const string DockingMission = "M03";
    private const string DockingHookup = "cg_hookup_player";
    private const string DockingCrane = "cg_hook_motion";
    private const string DockingUnhook = "cg_unhook_player";
    private const string DockingCarriage = "career_dock";

    // The bars cg_hookup_player raises, and the help label both hooks carry in the campaign's targets.zrd.
    private const string DockingBars = "letterbox";
    private const string DockLabel = "MSG_OBJ_DOCK";

    // #433: the campaign's labels for a cargo bay docked in and for the prize before it strikes, IA1's own on its zeppelin.
    private const string BayLabel = "MSG_OBJ_ZEPHANGER";
    private const string PrizeLabel = "MSG_TRGT_ZEP_ENEMY";
    private const string TransportLabel = "MSG_TRGT_CARGO_ZEP";
    private const string DisableLabel = "MSG_OBJ_DISABLEENG";

    // The way out's category, the campaign's own fly-over label.
    private const string FlyOverLabel = "MSG_OBJ_FLYOVER";

    // A waypoint patrol's next waypoint, one key whose marker moves on as each is reached.
    private const string WaypointSite = "career_waypoint";

    // An exhibition's open danger zones are this plus their index, each its own marker.
    private const string ZoneSite = "career_zone_";
    private const string FlyThroughLabel = "MSG_OBJ_FLYTHROUGH";

    private readonly CareerDirector _director;
    private readonly WorldSpec _worldSpec;
    private readonly Func<float> _elapsed;
    private readonly Action<string> _post;
    private readonly List<CareerTarget> _targets = new();

    // B12: each gang plane's watch over a smuggling run's ceiling.
    private readonly Dictionary<FlightController, CeilingWatch> _watches = new();

    // The approach frames a struck prize can be boarded on, refilled each step.
    private readonly List<(HullHook? Hook, Transform3D Frame)> _boardFrames = new();
    private AnimRuntime? _world;

    // An assault's target hull node, and whether its broadside has been engaged on the flight.
    private Node3D? _target;
    private bool _broadsideOpen;

    // B13: whether the prize has struck its colours, and the capture once a plane boards it.
    private bool _surrendered;
    private CapturedPrize? _capture;

    // Whether a plane was on the boarding approach too fast last step, so its refusal posts once a pass.
    private bool _tooFast;

    // B11: the transport's crane hook a raid boards on, null where the hull has none, and the docking
    // film the boarding plays, null outside it. The capture counts only once the film lets the plane go.
    // #433: a hull without the crane is boarded at its cargo bay.
    // The hook in use is the one boarded, else the first.
    private ZeppelinHooks? _hooks;
    private HullHook? _hook;
    private Node3D? _hookpoint;
    private Node3D? _bay;

    // The deckpoint of a cargo hull built to land on its deck, boarded by a touchdown there in place of its crane.
    private Node3D? _deck;
    private DockingRun? _docking;
    private bool _boardingMarked;

    // A co-op guest's word that its host's captain boarded the prize, whose capture the guest never builds.
    private bool _boarded;

    // The waypoint the first pane's plane last had selected, so each next one is selected once.
    private int _waypointMarked = -1;

    // Whether the first pane's plane has had the train's locomotive selected once.
    private bool _trainMarked;

    // A recon checkpoint's ground height under its middle, sampled once the world stands.
    private float[]? _floors;

    // The biome's model for each flak place the placer stood, in order (FlakModels), and how many have been placed.
    private IReadOnlyList<string> _flakModels = Array.Empty<string>();
    private int _flakSlot;

    /// <summary>The site of <paramref name="director"/>'s sortie. It reads the director's contract, mission, hulls and
    /// enemies; <paramref name="elapsed"/> is the sortie's clock and <paramref name="post"/> a line on every pane's HUD.</summary>
    internal Site(CareerDirector director, WorldSpec worldSpec, Func<float> elapsed, Action<string> post)
    {
        _director = director;
        _worldSpec = worldSpec;
        _elapsed = elapsed;
        _post = post;
    }

    /// <summary>Every target standing in the world. Read by the suites.</summary>
    internal IReadOnlyList<CareerTarget> Targets => _targets;

    /// <summary>Each target where the placer stood it and where it stands, after a dump moved to clear ground (D31). Read
    /// by the suites.</summary>
    internal IReadOnlyList<(PlacedTarget Drawn, PlacedTarget Standing)> Moves { get; private set; } = Array.Empty<(PlacedTarget, PlacedTarget)>();

    /// <summary>The session's zeppelin runtime holding the sortie's hulls, found as each hull is armed; null before or without one.</summary>
    internal ZeppelinRuntime? Zeppelins { get; private set; }

    /// <summary>The ray down a down's land-or-water answer reads; null with no built world, where every down is lost.</summary>
    internal IGroundProbe? Ground { get; set; }

    /// <summary>The prize once a plane boards it, null before.</summary>
    internal CapturedPrize? Capture => _capture;

    /// <summary>A strike's loose crate on its hook (D31), null on a sortie with none.</summary>
    internal CrateHook? Crate { get; private set; }

    /// <summary>A train defence's client train, spawned by <see cref="PlaceTargets"/>; null elsewhere and where it did not build.</summary>
    internal Train? ClientTrain { get; private set; }

    /// <summary>A train attack's enemy train, spawned by <see cref="PlaceTargets"/> with its flak gun aboard; null elsewhere and where it
    /// did not build.</summary>
    internal Train? EnemyTrain { get; private set; }

    /// <summary>Whether the sortie's train has arrived and whether its locomotive is dead, as the director reads them each step; null
    /// with no train. The placer reads the train it spawned; a test with no engine sets its own.</summary>
    internal Func<(bool Arrived, bool Stopped)>? TrainState { get; set; }

    /// <summary>Whether the prize has struck its colours (B13).</summary>
    internal bool Surrendered => _surrendered;

    /// <summary>The prize's engines that can die, null until <see cref="ArmAssault"/> finds its hull. A record engine with no
    /// pool cannot, and a prize of none is marked with no engine goal.</summary>
    internal int? PrizeEngines { get; private set; }

    /// <summary>How many of the mission's waypoints the gang has reached, in order; a guest's is its host's word.</summary>
    internal int Reached { get; private set; }

    /// <summary>An exhibition's danger zones, null on every other sortie.</summary>
    internal ExhibitionShow? Show { get; set; }

    /// <summary>How many alerts a smuggling run's gang has raised over its ceiling (<see cref="StepCeiling"/>); the host's alone.</summary>
    internal int Alerts { get; private set; }

    /// <summary>Whether a boarding plane rides the transport's crane on the docking film, or touches down on its deck. Read by the suites.</summary>
    internal bool OnTheDock => _docking != null;

    /// <summary>The transport's crane hook a cargo raid boards on, null where it has none. Read by the suites.</summary>
    internal Node3D? HookPointNode => _hookpoint;

    /// <summary>The landing deck's mark a cargo raid boards on in place of a crane, null where the hull docks on its crane. Read by the suites.</summary>
    internal Node3D? DeckPointNode => _deck;

    /// <summary>Where the prize docks and its frame <see cref="Boarding.Approach"/> hangs in, null with no prize. Read by the suites.</summary>
    internal Node3D? DockNode => Dock;

    /// <summary>The frame <see cref="Boarding.Approach"/> hangs in: <c>cg_manual_hook</c>'s place on the crane, else the dock's own.</summary>
    internal Transform3D? ApproachFrame => _hooks != null && _hook != null ? _hooks.Frame(_hook) : Dock?.GlobalTransform;

    /// <summary>The prize's hooks and their motion, null where it has none. Read by the suites.</summary>
    internal ZeppelinHooks? Hooks => _hooks;

    /// <summary>The hook the prize is boarded on, else its first. Read by the suites.</summary>
    internal HullHook? Hook => _hook;

    /// <summary>Opens the docking film's episode on the session's cutscene host, true when it did. It takes the
    /// view and the plane out of flight with no skip, since cg_hookup_player raises no code 20. Unset, the docking plays unfilmed.</summary>
    internal Func<bool>? BeginDockingFilm { get; set; }

    /// <summary>Ends the docking film's episode, the session's answer to <see cref="BeginDockingFilm"/>.</summary>
    internal Action? EndDockingFilm { get; set; }

    // The team the placed targets stand on: a ground defence's site is the client's, a strike's the enemy's.
    private int SiteTeam => _director.GroundDefence ? AimAssist.PlayerTeam : InstantActionRuntime.EnemyTeam;

    // Whether the sortie's prize strikes and is boarded: an assault's target or a raid's transport.
    private bool Boardable => _director.Assault || _director.CargoRaid;

    // Where a surrendered prize docks: its crane hook, else its cargo bay, else the hull; null with no target.
    private Node3D? Dock => _deck ?? _hookpoint ?? _bay ?? _target;

    // The strike's HUD line for where the prize is boarded, and the log's words for it.
    private (string Line, string Where) BoardedAt =>
        _deck != null ? ("career_flight.land_on_its_deck", "onto its landing deck")
        : _hookpoint != null ? ("career_flight.board_under_its_crane", "under its crane hook")
        : _bay != null ? ("career_flight.board_under_its_cargo", "under its cargo bay")
        : ("career_flight.board_under_it", "under it");

    // Whether the prize has struck and no plane has boarded it yet, on this machine or its host's.
    private bool OpenToBoard => _surrendered && _capture == null && !_boarded;

    // A recon's and a smuggling run's checkpoints are zones under a ceiling, a patrol's waypoints a radius alone.
    private bool Zoned => _director.Mission.Job is JobType.Recon or JobType.Smuggling;

    // The sortie's train still under way: built, its locomotive alive, short of its run's end and the sortie not over.
    private bool TrainRunning => (ClientTrain ?? EnemyTrain) != null && TrainState?.Invoke() is { Arrived: false, Stopped: false } && _director.Ending == null;

    /// <summary>Whether flak place <paramref name="slot"/> of <paramref name="slots"/> on a sortie of <paramref name="threat"/>
    /// skulls stands the biome's battery rather than its light gun. Guns are the common defence. Batteries take a share
    /// that grows with the threat, from none at one skull, spread evenly from the first place. It draws nothing.</summary>
    internal static bool Heavy(int slot, int slots, int threat)
    {
        slots = Math.Max(1, slots);
        int heavy = Math.Clamp(((slots * (threat - 1)) + 1) / 5, 0, slots);
        return slot * heavy % slots < heavy;
    }

    /// <summary>The model each of <paramref name="spec"/>'s flak places stands as under <paramref name="sortie"/>, in the
    /// spec's order: the biome's battery or, where <see cref="Heavy"/> says not, its light gun. Null where no light gun is
    /// named, so every flak place is a battery.</summary>
    internal static IReadOnlyList<string>? FlakModels(MissionSpec spec, BiomeProfile.SortieTune? sortie)
    {
        if (sortie is not { Battery: { } battery, Gun: { } gun })
        {
            return null;
        }

        int slots = spec.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab);
        return Enumerable.Range(0, slots).Select(k => Heavy(k, slots, spec.Threat) ? battery : gun).ToList();
    }

    /// <summary>Whether a destructible rooted at <paramref name="root"/>, standing at <paramref name="at"/>, is one of
    /// <paramref name="camp"/>'s own targets: a generated root within the camp's radius. Of a set piece's models only its works are
    /// (<see cref="SetPieceKit.WorksOf"/>). A town's street lamp standing near a works is never one.</summary>
    internal static bool InCamp(SettlementSite camp, string root, Vector3 at) =>
        ModelOf(root) is { } model && Within(camp, at)
        && (GeneratedSites.PieceOf(camp.Kind) is { } piece ? SetPieceKit.WorksOf(piece).Contains(model) : !root.Contains("_lamp_", StringComparison.Ordinal));

    /// <summary>Whether that destructible is one of the guns a fort named by the job defends itself with.</summary>
    internal static bool IsFortGun(SettlementSite camp, string root, Vector3 at) =>
        GeneratedSites.PieceOf(camp.Kind) == SetPieceKind.Fort && ModelOf(root) is { } model && Within(camp, at) && GeneratedModels.RigOf(model) != null;

    /// <summary>The names a ground defence's raiders rank first: the placed buildings' holders, or the works of the set piece
    /// <paramref name="site"/> is.</summary>
    internal static IReadOnlyList<string> BiasPatterns(SettlementSite? site) =>
        GeneratedSites.PieceOf(site?.Kind) is { } piece ? SetPieceKit.WorksOf(piece).Select(m => $"{GeneratedModelPrefix}{m}_*").ToArray() : new[] { SiteBiasPattern };

    /// <summary>The text key of a strike target's name in flight, by its prefab or its generated model's root.</summary>
    internal static string TargetLine(string prefab) =>
        MissionGenerator.TargetPrefabs.Contains(prefab) ? "career_flight.supply_dump"
        : prefab.Contains("trestle", StringComparison.Ordinal) ? "career_flight.bridge"
        : ModelOf(prefab) switch
        {
            // Each of a set piece's works by its own name: the marker takes the nearest, which may stand far from the others.
            "hydro_powerhouse" => "career_flight.power_station",
            "transformer_yard" => "career_flight.transformer_yard",
            "pylon" => "career_flight.pylon",
            "freighter" => "career_flight.steamer",
            "oil_tank" => "career_flight.oil_tank",
            "fort_magazine" => "career_flight.magazine",
            "fort_barracks" => "career_flight.barracks",
            _ => "career_flight.pirate_base",
        };

    /// <summary>The zeppelin runtime holding <paramref name="hull"/>: the one OppositionStage adds beside the world under its own name.</summary>
    internal static ZeppelinRuntime? RuntimeOf(Node3D hull)
    {
        ZeppelinRuntime? found = null;
        for (Node? at = hull.GetParent(); at != null && found == null; at = at.GetParent())
        {
            found = at.GetNodeOrNull<ZeppelinRuntime>("zeppelins");
        }

        return found;
    }

    /// <summary>The objective key of a target: a placed copy's holder, or an adopted model's own root, which is unique in the world.</summary>
    internal static string KeyOf(CareerTarget t) =>
        t.Copy.GetParent()?.Name.ToString() is { } holder && holder.StartsWith(TargetHolder, StringComparison.Ordinal) ? holder : t.Copy.Name.ToString();

    /// <summary>The destroyed-state parts <paramref name="defs"/> author, each with its healthy twin. Such a part is a node a
    /// definition's sequences switch on where they switch the twin off. No RESET_STATE among them holds it on.</summary>
    internal static IEnumerable<(string Part, string Twin)> DestroyedStates(IReadOnlyList<AnimDefinition> defs)
    {
        static string Name(AnimEvent e) => e.Data.Str("node") ?? e.Data.Str("name") ?? "";
        static IEnumerable<AnimEvent> States(IEnumerable<AnimEvent> events) => events.Where(e => e.Kind == "ObjectActiveState");
        var held = States(defs.SelectMany(d => d.ResetState?.Events ?? Enumerable.Empty<AnimEvent>())).Where(e => e.Data.Bool("state"))
            .Select(Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var def in defs)
        {
            var events = States(def.Sequences.SelectMany(s => s.Events)).ToList();
            var on = events.Where(e => e.Data.Bool("state")).Select(Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var off = events.Where(e => !e.Data.Bool("state")).Select(Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string part in on.Except(off, StringComparer.OrdinalIgnoreCase).Where(n => n.Length > 0 && !held.Contains(n)))
            {
                foreach (string twin in off.Except(on, StringComparer.OrdinalIgnoreCase))
                {
                    yield return (part, twin);
                }
            }
        }
    }

    /// <summary>Stands the spec's targets in the built world as copies of world models, placed over
    /// the world's ground. The flak on them is adopted and woken. Called once the world emplacements
    /// stand. It also keeps the ground probe each enemy down reads. Returns the build-summary suffix.</summary>
    internal string PlaceTargets(AnimRuntime? world, SceneBuilder? scene, GameZ gamez, TurretEmplacementRuntime? guns, IWorldQuery query, Node3D? canopy = null)
    {
        Ground = scene != null ? WorldGroundProbe.ForScene(query, scene) : null;
        AdoptCamp(world, guns);
        PlaceTrain(world, scene, gamez, guns);
        if (_director.Mission.Targets.Count == 0)
        {
            return _targets.Count > 0 ? $" + {_targets.Count} career targets" : "";
        }

        if (world?.WorldRoot is not { } parent || scene == null)
        {
            Log.Warn("core", $"career: no built world to place {_director.Mission.Targets.Count} targets in");
            return "";
        }

        var placement = GroundPlacer.Place(_director.Mission, Ground!, fallback: _director.Opposition.Catalogue.GroundCandidates);
        foreach (var dropped in placement.Dropped)
        {
            Log.Info("core", $"career: {dropped.Prefab} at ({dropped.X:0},{dropped.Z:0}) dropped, no ground fit for it nearby");
        }

        // The placer keeps the spec's flak order, so a dropped place drops its model too.
        var unplaced = placement.Dropped.ToList();
        _flakModels = FlakModels(_director.Mission, gamez.Generated()?.Profile.Sortie) is { } models
            ? _director.Mission.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).Zip(models).Where(p => !unplaced.Remove(p.First)).Select(p => p.Second).ToList()
            : Array.Empty<string>();

        // Our own dumps stand on one ground each, never across a yard's or a field's edge. On a chapter world they stand
        // clear of its painted rails, roads and water, and of the city's streets.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var chapter = gamez.Generated() == null
            ? ClearGround.Of(gamez, scene.Ground is { } city ? CityTraffic.Streets(gamez, city) : Array.Empty<CityTraffic.Run>()) : null;
        double indexed = clock.Elapsed.TotalMilliseconds;
        var standing = gamez.Generated() is { } grid && SupplyDump.Buildable(gamez)
            ? SupplyDump.Follow(placement.Placed, SupplyDump.Settle(placement.Placed, grid, Ground!, CareerTunes.Default), Ground!, CareerTunes.Default)
            : chapter != null ? SupplyDump.Follow(placement.Placed, SupplyDump.Settle(placement.Placed, (x, z) => chapter.Clear(x, z, SupplyDump.PenReach), Ground!, CareerTunes.Default, ClearGround.DumpReach, spaced: true), Ground!, CareerTunes.Default)
            : placement.Placed;
        Moves = placement.Placed.Zip(standing).ToList();
        if (chapter != null)
        {
            // The search runs once in the world build, under the loading screen, never in a flown frame.
            Log.Info("core", $"career: clear ground indexed in {indexed:0} ms, dumps searched in {clock.Elapsed.TotalMilliseconds - indexed:0} ms");
        }
        for (int k = 0; k < standing.Count && chapter != null; k++)
        {
            var (from, to) = (placement.Placed[k].Position, standing[k].Position);
            if (from != to)
            {
                Log.Info("core", $"career: {standing[k].Prefab} moved {new Vector2(to.X - from.X, to.Z - from.Z).Length():0} m from ({from.X:0},{from.Z:0}) {(standing[k].Prefab == MissionGenerator.FlakPrefab ? "with its dump" : "to clear ground")}");
            }
            else if (standing[k].Prefab != MissionGenerator.FlakPrefab && !chapter.Clear(to.X, to.Z, SupplyDump.PenReach))
            {
                Log.Info("core", $"career: {standing[k].Prefab} at ({to.X:0},{to.Z:0}) kept, no clear ground within {ClearGround.DumpReach:0} m");
            }
        }

        var clutter = parent.GetNodeOrNull<Node3D>("clutter");
        foreach (var placed in standing)
        {
            if (PlaceCopy(placed, SiteTeam, world, parent, scene, gamez, guns) is { } target)
            {
                _targets.Add(target);
                if (_director.GroundDefence && target.Prefab != MissionGenerator.FlakPrefab && target.Pool is { } pool)
                {
                    // A defended building outlasts a raider's first pass.
                    pool.Reseed(pool.MaxHealth * CareerTunes.Default.Sortie.GroundDefenceHealthScale);
                    Log.Info("core", $"career: the defended {placed.Prefab} stands {pool.MaxHealth:0} HP");
                }

                // Plants growing through a placed building read as a mistake. The crater cull clears them.
                // ponytail: a live vegetation rebake mid-sortie rebuilds the canopy and its crowns return.
                float clear = GroundPlacer.Footprint(placed.Prefab, CareerTunes.Default) + VegetationClearance;
                var circle = CraterShape.At(placed.Position, radius: clear);
                int cleared = ClutterCull.Destroy(clutter, circle) + ClutterCull.Destroy(canopy, circle);
                Log.Info("core", $"career: cleared {cleared} plant(s) within {clear:0} m of {placed.Prefab}");
            }
        }

        if (_director.Mission.Targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab) && !_targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab))
        {
            // ponytail: with no fallback ground either, the sortie still flies but cannot be won; the generator retrying another cluster is the upgrade.
            Log.Warn("core", $"career: every strike target was dropped, the primary cannot be met");
        }

        PlaceCrate(world, parent, scene, gamez, standing, chapter);
        return $" + {_targets.Count} career targets{(Crate != null ? " and a crate to hook" : "")}";
    }

    /// <summary>The strike's supply dumps as objective sites on every pane's Enemy cycle, marked as
    /// the enemy's and dropped from the cycle once destroyed. A near sortie adds the docking
    /// hook (<see cref="Mooring.DockSite"/>), the gang's, shown while the way home is open. An
    /// assault or a raid marks its prize until it strikes, then its dock (<see cref="BoardingSite"/>).
    /// Every sortie adds the way out (<see cref="CareerDirector.WayOut"/>), shown while it is open, and a waypoint patrol or a recon its next waypoint.
    /// A train job marks its locomotive on the moving engine while the train runs.</summary>
    internal ObjectiveSites? Sites(Messages messages)
    {
        var dumps = _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
            .ToDictionary(KeyOf, StringComparer.OrdinalIgnoreCase);
        var keys = dumps.Keys.ToList();
        if (_director.GangHull != null)
        {
            keys.Add(Mooring.DockSite);
        }

        // #433: the prize is marked until it strikes, then its dock.
        string? prize = Boardable ? _director.EnemyHull?.Node : null;
        if (prize != null)
        {
            keys.Add(prize);
            keys.Add(BoardingSite);
        }

        // Read live: the train is placed with the world, which may stand after these sites are bound.
        Train? Running() => ClientTrain ?? EnemyTrain;
        if (_director.Mission.Train != null)
        {
            keys.Add(TrainSite);
        }

        // A win with no hookup ends at the map's edge, marked once it opens.
        keys.Add(CareerDirector.ExitSite);
        var route = _director.Mission.Waypoints;
        if (Show is { } show)
        {
            keys.AddRange(show.Zones.Select((_, k) => ZoneKey(k)));
        }
        else if (route.Count > 0)
        {
            keys.Add(WaypointSite);
        }

        var zoneOf = (Show?.Zones ?? Array.Empty<StuntZone>()).Select((_, k) => k).ToDictionary(ZoneKey, StringComparer.OrdinalIgnoreCase);

        // A recon's checkpoint is marked on its ground, so its range reads as the place; a smuggling run's at its ceiling.
        bool recon = Zoned;
        float MarkY(int k) => _director.Mission.Job == JobType.Recon ? Floor(k) : Ceiling(k);
        int Next() => Math.Min(Reached, route.Count - 1);

        // The campaign's own labels for both hooks (targets.zrd): C3/M01's pzhookpoint and C4/M03's cargo crane read "Dock".
        string dock = messages.Get(DockLabel);

        // A prize with no engine that can die strikes on its escort alone, so it is marked with no action.
        bool engineGoal = PrizeEngines != 0;

        // The original marks a named ship by its name alone; an unnamed one keeps the campaign's label.
        string PrizeName(Messages messages) => _director.Mission.EnemyZeppelinName ?? messages.Get(_director.CargoRaid ? TransportLabel : PrizeLabel);
        return new ObjectiveSites(messages, MissionTargets.Objectives(keys), key => dumps.TryGetValue(key, out var t) ? t.Copy : key == prize ? _target : key == TrainSite ? Running()?.Cars[0].Root : null)
        {
            Sides = key => zoneOf.TryGetValue(key, out int zone)
                ? new SiteSide(AimAssist.PlayerTeam, ZoneName(Show!.Zones[zone]), messages.Get(FlyThroughLabel), "", TargetRef.CategoryOf(FlyThroughLabel), CategoryId.None,
                    Shown: !Show.IsFlown(zone) && _director.Ending == null, At: Show.Zones[zone].Position)
                : key == TrainSite && Running() != null
                ? new SiteSide(_director.TrainDefence ? AimAssist.PlayerTeam : InstantActionRuntime.EnemyTeam, Lines.Text("career_flight.locomotive"), Lines.Text("career_flight.defend"), Lines.Text("career_flight.destroy"), CategoryId.Other, CategoryId.Destroy, Shown: TrainRunning)
                : dumps.TryGetValue(key, out var t)
                ? new SiteSide(SiteTeam, Lines.Text(TargetLine(t.Prefab)), Lines.Text("career_flight.defend"), Lines.Text("career_flight.destroy"), CategoryId.Other, CategoryId.Destroy, Shown: !t.Destroyed)
                : key == Mooring.DockSite && _director.Mooring.DockHook is { } hook
                    ? new SiteSide(AimAssist.PlayerTeam, _director.GangName is { } gang ? Lines.Format("career_flight.docking_hook", gang) : messages.Get("MSG_OBJ_KLONDIKEHOOK"), dock, "", TargetRef.CategoryOf(DockLabel), CategoryId.None, Shown: _director.HookOpen, At: hook.GlobalPosition)
                    : key == BoardingSite && Dock is { } point
                        ? new SiteSide(AimAssist.PlayerTeam, _deck != null ? Lines.Text("career_flight.landing_deck") : messages.Get(_hookpoint != null ? "MSG_TRGT_CARGO_CRANE" : BayLabel), dock, "", TargetRef.CategoryOf(DockLabel), CategoryId.None, Shown: OpenToBoard, At: point.GlobalPosition)
                        : key == prize && _target != null
                            ? new SiteSide(InstantActionRuntime.EnemyTeam, PrizeName(messages), "", engineGoal ? messages.Get(DisableLabel) : "", CategoryId.None, engineGoal ? TargetRef.CategoryOf(DisableLabel) : CategoryId.None,
                                Shown: !_surrendered && Zeppelins?.IsDead(prize) != true)
                            : key == CareerDirector.ExitSite
                                ? new SiteSide(AimAssist.PlayerTeam, Lines.Text("career_flight.way_out"), messages.Get(FlyOverLabel), "", TargetRef.CategoryOf(FlyOverLabel), CategoryId.None,
                                    Shown: _director.WayOut != null && _director.Ending == null, At: _director.WayOut ?? Vector3.Zero)
                                : key == WaypointSite
                                    ? new SiteSide(AimAssist.PlayerTeam, recon ? Lines.Format("career_flight.checkpoint", Next() + 1) : Lines.Format("career_flight.waypoint", Next() + 1), messages.Get(FlyOverLabel), "", TargetRef.CategoryOf(FlyOverLabel),
                                        CategoryId.None, Shown: Reached < route.Count && _director.Ending == null, At: recon ? route[Next()] with { Y = MarkY(Next()) } : route[Next()])
                                    : null,
        };
    }

    /// <summary>Whether <paramref name="objective"/> is met now, read off the targets, the hulls, the prize and the enemies down.</summary>
    internal bool IsMet(MissionObjective objective) => objective.Kind switch
    {
        ObjectiveKind.DestroyTargets => CountBuildings(objective.Site) is { All: > 0 } site && site.Down == site.All,
        ObjectiveKind.DestroyAce => _director.Opposition.AcesDown(),
        ObjectiveKind.DestroyCannons => _director.EnemyHull != null && Zeppelins?.CannonsDown(_director.EnemyHull.Node) == true,
        // B13: dead engines surrender the hull (StepPrize), so the hull falling or a boarding meets it.
        ObjectiveKind.DestroyZeppelin => _director.EnemyHull != null && Zeppelins != null && (Zeppelins.IsDead(_director.EnemyHull.Node) || _capture != null),
        ObjectiveKind.CaptureCargo => _capture != null && _docking == null,
        // B14: the hull still flying at the time, or nothing left to threaten it. A reserve not yet released is not down.
        ObjectiveKind.EscortHull => _elapsed() >= CareerTunes.Default.EscortSeconds || EveryEnemyDown(),
        ObjectiveKind.ReachWaypoint => Reached > objective.Site,
        ObjectiveKind.FlyZones => Show is { } show && show.Count == show.Zones.Count,
        ObjectiveKind.HookCrate => Crate?.Carried == true,
        ObjectiveKind.LeaveArea => Reached > _director.Mission.Waypoints.Count,
        ObjectiveKind.PickUp => _director.Pickup.Left,
        ObjectiveKind.StopTrain => TrainState?.Invoke() is { Stopped: true },
        ObjectiveKind.TrainSafe => TrainState?.Invoke().Arrived == true || EveryEnemyDown(),
        _ => _director.Opposition.WaveDown(objective.Wave),
    };

    /// <summary>The placed targets that are no flak gun, and how many of them are destroyed. A <paramref name="site"/> from 0 up counts its own alone.</summary>
    internal (int All, int Down) CountBuildings(int site = -1)
    {
        int all = 0, down = 0;
        foreach (var target in _targets)
        {
            if (target.Prefab != MissionGenerator.FlakPrefab && (site < 0 || target.Site == site))
            {
                all++;
                down += target.Destroyed ? 1 : 0;
            }
        }

        return (all, down);
    }

    // A base defence's hull (zeppelin-travel decision 20, A4's factors): its turrets awake, its broadside stowed, since raiders
    // are planes. The gunner sets the turrets' scatter, the gun deck their rate and the gas cells the gas bags' hp and sealing.
    internal void ArmDefence(Node3D hull)
    {
        FindHulls(hull);
        if (Zeppelins == null || _director.GangHull == null)
        {
            Log.Warn("core", $"career: no zeppelin runtime holds the gang's hull, the base defence flies without its turrets and cannot be lost to the hull");
            return;
        }

        var tunes = CareerTunes.Default;
        var defence = _worldSpec.CareerSortie?.Defence ?? new CareerDefenceSpec(0, 1.0, 1.0);
        float scatter = CareerSorties.GunnerScatter(defence.GunnerSkill, tunes);
        Zeppelins.WakeTurrets(_director.GangHull.Node, "the base defence");
        int guns = Zeppelins.CrewTurrets(_director.GangHull.Node, (float)defence.GunDeckFactor, scatter);

        int bags = Zeppelins.ScaleGasbags(_director.GangHull.Node, (float)defence.GasCellsHullFactor);
        if (defence.GasCellsSealRate > 0)
        {
            Zeppelins.SealGasbags(_director.GangHull.Node, (float)defence.GasCellsSealRate, (float)tunes.Sortie.GasCellsSealDelaySeconds);
        }

        Log.Info("core", $"career: base defence, the gang's {guns} turret(s) awake, gunner skill {defence.GunnerSkill} scatter x{scatter:0.##}, gun deck rate x{defence.GunDeckFactor:0.##}, gas cells x{defence.GasCellsHullFactor:0.##} on {bags} gas bag(s){(defence.GasCellsSealRate > 0 ? Log.Format($", self-sealing {defence.GasCellsSealRate:0.#} hp/s after {tunes.Sortie.GasCellsSealDelaySeconds:0.#} s quiet") : "")}");
    }

    // B16: the client's own turrets, where its hull has any, on every hostile team.
    internal void ArmClient(Node3D hull)
    {
        FindHulls(hull);
        if (Zeppelins == null || _director.ClientHull == null)
        {
            Log.Warn("core", $"career: no zeppelin runtime holds the client's hull, the defence cannot be lost to it");
            return;
        }

        // C3's cargozep1 record is deactivated, out of the world until a mission script wakes it.
        bool woken = Zeppelins.Wake(_director.ClientHull.Node);
        string job = CareerBriefing.Title(_director.Contract.Job).ToLowerInvariant();
        int guns = Zeppelins.WakeTurrets(_director.ClientHull.Node, "the " + job);
        Log.Info("core", $"career: {job}, the client's {_director.ClientHull.Node}{(woken ? " woken" : "")}, {guns} gun(s) woken, lost below {_director.ClientHull.NumHealthyRequired} of {_director.ClientHull.Healthy.Count} gas bags");
    }

    // B12, B11: the target's or transport's guns woken with it, as Instant Action wakes its objective
    // zeppelin's. Its broadside waits for the flight to come within the record's cannon_fire_range (Step).
    internal void ArmAssault(Node3D hull, AnimRuntime world)
    {
        _world = world;
        FindHulls(hull);
        if (Zeppelins == null || _director.EnemyHull == null)
        {
            Log.Warn("core", $"career: no zeppelin runtime holds the assault's hull, it cannot be brought down");
            return;
        }

        _target = hull;
        _deck = CargoHull.DeckPointOf(hull, world);
        _hooks = _deck == null ? ZeppelinHooks.Of(hull, world, Zeppelins) : null;
        _hook = _hooks?.All[0];
        _hookpoint = _hook?.Point;
        _bay = _hookpoint == null && _deck == null ? world.FindNodes(SiteCatalogue.CargoBayNode, hull).FirstOrDefault() : null;
        PrizeEngines = Zeppelins.PooledEngines(_director.EnemyHull.Node);
        int engines = PrizeEngines ?? 0;
        string job = CareerBriefing.Title(_director.Contract.Job).ToLowerInvariant();

        // B11: C3's cargozep1 record is deactivated, out of the world until a mission script wakes it.
        bool woken = Zeppelins.Wake(_director.EnemyHull.Node);
        int guns = Zeppelins.WakeTurrets(_director.EnemyHull.Node, "the " + job);
        Log.Info("core", $"career: {job} on {_director.EnemyHull.Node}{(woken ? " (woken)" : "")}, {guns} gun(s) woken, its broadside waits for the flight within {_director.EnemyHull.CannonFireRange ?? 0f:0} m, won when its hull falls (survivors below {_director.EnemyHull.NumHealthyRequired} of {_director.EnemyHull.Healthy.Count} gas bags) or when boarded, struck on its {_director.EnemyHull.Engines.Count} engines dead or its escort down with {Math.Ceiling(engines * CareerTunes.Default.Sortie.SurrenderEngineShare)} of its {engines} pooled engines");
    }

    /// <summary>Poses <paramref name="hull"/>, borrowed from <paramref name="site"/>'s mission, which IA1 never loads, on every
    /// machine before it is armed (G63). That mission's RESET_STATEs pose it as the mission starts it. Then each of its
    /// <see cref="DestroyedStates"/> is hidden, since no reset hides a torpedo hit's <c>burnpanels</c>.
    /// A hull of the host mission is left as its own bootstrap posed it.</summary>
    internal void Pose(Node3D hull, ZeppelinSite? site, AnimRuntime world)
    {
        if (site is not { } own || own.Mission == CareerDirector.HostMission || _director.MissionAnim?.Invoke(_worldSpec.Chapter, own.Mission) is not { } anim)
        {
            return;
        }

        int resets = world.ApplyResetsWithin(hull, anim.Defs);
        var hidden = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in DestroyedStates(anim.Defs).Select(s => s.Part).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var node in world.FindNodes(part, hull).Where(n => n.Visible))
            {
                world.SetTargetActive(node, false);
                hidden.Add(part);
            }
        }

        // ponytail: C2/M05 hangs its story's pods (a fighter among them) under cargozep2's brokenzep cranes. No definition
        // of M05 switches them, so no rule of the data reaches them. The hull flies plain; the user may reverse it.
        foreach (var pods in world.FindNodes(StoryPods, hull))
        {
            world.SetTargetActive(pods, false);
        }

        Log.Info("core", $"career: {hull.Name} from {own.Mission} posed by its resets ({resets} definition(s)), destroyed-state parts hidden: {(hidden.Count == 0 ? "none" : string.Join(", ", hidden))}");
    }

    /// <summary>A co-op guest's prize as its host's word leaves it: struck, its guns off with it, and boarded. Its route
    /// has the host's waypoints reached.</summary>
    internal void Follow(bool struck, bool boarded, int reached)
    {
        if (_director.EnemyHull is { } prize)
        {
            if (struck && !_surrendered)
            {
                Zeppelins?.Surrender(prize.Node, CareerTunes.Default.Sortie.HullDriftSpeed);
            }

            // Under its film the prize stays shielded until the crane lets go (EndDocking).
            if (boarded && _docking == null)
            {
                Zeppelins?.Unshield(prize.Node);
            }
        }

        _surrendered = struck;
        _boarded = boarded;
        Reached = reached;
    }

    /// <summary>A co-op guest's danger zones flown, by its host's word.</summary>
    internal void FollowShow(int flown)
    {
        if (Show != null)
        {
            PostZones(Show.Follow(flown));
        }
    }

    /// <summary>The next waypoint reached once a plane among <paramref name="gang"/> flies within <see cref="SortieTunes.WaypointRadius"/> of
    /// it on the ground plane, the earlier ones first. A recon's checkpoint takes <see cref="CareerTunes.CheckpointRadius"/> and its
    /// <see cref="Ceiling"/>, as a smuggling run's does. Past a recon's last, every human-piloted plane flying <see cref="CareerTunes.ReconLeave"/> clear of it
    /// counts one more, the leaving.</summary>
    internal void StepRoute(IReadOnlyList<FlightController> gang)
    {
        if (Show != null)
        {
            PostZones(Show.Step(gang));
            return;
        }

        var route = _director.Mission.Waypoints;
        var tunes = CareerTunes.Default;
        bool zoned = Zoned;
        float radius = zoned ? tunes.CheckpointRadius : tunes.Sortie.WaypointRadius;
        while (Reached < route.Count && Reaches(route[Reached]))
        {
            Log.Info("core", $"career: waypoint {Reached + 1} of {route.Count} reached after {_elapsed():0.0} s");
            Reached++;
        }

        // Every person's plane, not merely one of them; a wingman's AI may stay to fight, and no order of the player's holds it.
        if (_director.Mission.Job == JobType.Recon && Reached == route.Count && EveryoneLeft(route[^1]))
        {
            Log.Info("core", $"career: the recon leaves its last checkpoint after {_elapsed():0.0} s");
            Reached++;
        }

        bool Reaches(Vector3 at)
        {
            for (int i = 0; i < gang.Count; i++)
            {
                if (gang[i].InPlay && Off(gang[i], at) <= radius && (!zoned || gang[i].WorldPosition.Y <= Ceiling(Reached)))
                {
                    return true;
                }
            }

            return false;
        }

        bool EveryoneLeft(Vector3 last)
        {
            int people = 0, left = 0;
            for (int i = 0; i < gang.Count; i++)
            {
                if (gang[i].InPlay && gang[i].IsHumanPiloted)
                {
                    people++;
                    left += Off(gang[i], last) >= tunes.ReconLeave ? 1 : 0;
                }
            }

            return people > 0 && left == people;
        }

        static float Off(FlightController a, Vector3 p) => new Vector2(a.WorldPosition.X - p.X, a.WorldPosition.Z - p.Z).Length();
    }

    /// <summary>The highest a plane passes recon checkpoint <paramref name="index"/>: <see cref="CareerTunes.CheckpointCeiling"/> over the
    /// built world's ground under its middle, else over 0, and a smuggling run's <see cref="CareerTunes.SmuggleCeiling"/>. Read by the suites.</summary>
    internal float Ceiling(int index)
    {
        var tunes = CareerTunes.Default;
        return Floor(index) + (_director.Mission.Job == JobType.Smuggling ? tunes.SmuggleCeiling : tunes.CheckpointCeiling);
    }

    /// <summary>The built world's ground under checkpoint <paramref name="index"/>'s middle, else 0, where a recon's marker stands.</summary>
    internal float Floor(int index)
    {
        if (_floors == null && Ground != null)
        {
            _floors = _director.Mission.Waypoints.Select(p => Ground.Sample(p.X, p.Z)?.Height ?? 0f).ToArray();
        }

        return _floors?[index] ?? 0f;
    }

    /// <summary>B12: a smuggling run's ceiling over the whole route, <see cref="CareerTunes.SmuggleCeiling"/> over the built ground under
    /// each seated plane of <paramref name="gang"/> in play. One over it for more than <see cref="CareerTunes.SmuggleGrace"/> in a row raises an
    /// alert (<see cref="CeilingWatch"/>), and must drop back under before it raises another. The plane whose alert this step raised, else null.
    /// A co-op guest watches its own planes for their warning alone, its host raising the alerts.</summary>
    internal FlightController? StepCeiling(float dt, IReadOnlyList<FlightController> gang)
    {
        var tunes = _director.Tunes;
        FlightController? alerter = null;
        // A plane launched again gets its launch grace again. A dictionary allows removing a key while it is enumerated.
        foreach (var plane in _watches.Keys)
        {
            if (!plane.InPlay || _director.Mooring.Hangs(plane))
            {
                _watches.Remove(plane);
            }
        }

        for (int i = 0; i < gang.Count; i++)
        {
            var plane = gang[i];
            if (!plane.InPlay || _director.Mooring.Hangs(plane))
            {
                continue;
            }

            var at = plane.WorldPosition;
            // ponytail: "below the crests" on a generated world is this ground-relative ceiling; a crest height read across the valley is the upgrade.
            bool over = at.Y > (Ground?.Sample(at.X, at.Z)?.Height ?? 0f) + tunes.SmuggleCeiling;
            if (!_watches.TryGetValue(plane, out var watch))
            {
                _watches[plane] = watch = new CeilingWatch(tunes.Sortie.SmuggleLaunchGrace);
            }

            if (watch.Step(over, dt, tunes.SmuggleGrace) && !_director.Replicated)
            {
                Alerts++;
                alerter = plane;
                Log.Info("core", $"career: {plane.Name} over the smuggling ceiling at {at.Y:0} m raises alert {Alerts} after {_elapsed():0.0} s");
            }
        }

        return alerter;
    }

    /// <summary>Whether <paramref name="plane"/> is over a smuggling run's ceiling with its grace running out.</summary>
    internal bool AlertNears(FlightController plane) => _watches.TryGetValue(plane, out var watch) && watch.Counting;

    /// <summary>The next waypoint selected for the first pane's plane once its target pool offers it, once for each waypoint.</summary>
    internal void MarkWaypoint(IReadOnlyList<PlayerRig> rigs)
    {
        if (Show == null && _waypointMarked != Reached && Reached < _director.Mission.Waypoints.Count && rigs.Count > 0 && rigs[0].Controller?.Targeting.Selection?.Select(WaypointSite) == true)
        {
            _waypointMarked = Reached;
        }
    }

    /// <summary>A train job's locomotive selected for the first pane's plane once its target pool offers it, once.</summary>
    internal void MarkTrain(IReadOnlyList<PlayerRig> rigs)
    {
        if (!_trainMarked && TrainRunning && rigs.Count > 0 && rigs[0].Controller?.Targeting.Selection?.Select(TrainSite) == true)
        {
            _trainMarked = true;
        }
    }

    /// <summary>The boarding point selected for the first pane's plane once its target pool offers it, while it is open.</summary>
    internal void MarkBoarding(IReadOnlyList<PlayerRig> rigs)
    {
        if (!_boardingMarked && OpenToBoard && rigs.Count > 0 && rigs[0].Controller?.Targeting.Selection?.Select(BoardingSite) == true)
        {
            _boardingMarked = true;
        }
    }

    // full-board B13 and decision 10: the prize strikes its colours on its engines or its escort (Boarding). A human on
    // the crane docking's approach under its dock then boards it. Keyed on the hull, not the job; a hunt's navy hull (B15)
    // never strikes, provisional.
    internal void StepPrize(IReadOnlyList<PlayerRig> rigs)
    {
        if (_director.Defence || _target == null || Zeppelins == null || _director.EnemyHull is not { } prize || _capture != null || Zeppelins.IsDead(prize.Node))
        {
            return;
        }

        var tunes = CareerTunes.Default;
        if (!_surrendered)
        {
            int down = _director.Opposition.DownCount();
            bool engines = Zeppelins.EnginesDead(prize.Node);
            // An engine with no pool never dies, so it counts neither dead nor among those the share asks for.
            var motion = Zeppelins.MotionFor(prize.Node);
            int dead = (motion?.TotalEngines ?? 0) - (motion?.AliveEngines ?? 0);
            int total = PrizeEngines ?? 0;
            if (Boarding.Surrenders(engines, dead, total, _director.Opposition.Enemies.Count, down, tunes))
            {
                _surrendered = Zeppelins.Surrender(prize.Node, tunes.Sortie.HullDriftSpeed);
                var (line, dock) = BoardedAt;
                _post(Lines.Text(line));
                Log.Info("core", $"career: the prize {prize.Node} strikes its colours after {_elapsed():0.0} s ({(engines ? "its engines dead" : $"its escort of {_director.Opposition.Enemies.Count} down and {dead} of {total} engines")}), boarded from astern {dock} on {Boarding.For(_deck != null).Anim}'s approach");
            }

            return;
        }

        MarkBoarding(rigs);

        // Every crane swings out once the prize strikes and stands out until it is boarded; a plane boards only on a hook standing out.
        var hooks = _hooks?.All ?? Array.Empty<HullHook>();
        for (int i = 0; i < hooks.Count; i++)
            _hooks!.Swing(hooks[i], deploy: true);
        _boardFrames.Clear();
        for (int i = 0; i < hooks.Count; i++)
        {
            if (_hooks!.Ready(hooks[i]))
                _boardFrames.Add((hooks[i], _hooks.Frame(hooks[i])));
        }

        if (_hooks == null)
            _boardFrames.Add((null, ApproachFrame!.Value));

        // The speed band shows only as a refusal, once each time a plane comes onto the approach too fast.
        bool deck = _deck != null;
        var approach = Boarding.For(deck);
        bool fast = false;
        for (int i = 0; i < rigs.Count; i++)
        {
            foreach (var (_, frame) in _boardFrames)
                fast |= rigs[i].Controller is { InPlay: true } p && Boarding.TooFast(frame, p.WorldPosition, p.Attitude, p.WorldVelocity.Length(), approach);
        }

        if (fast && !_tooFast)
        {
            _post(Lines.Text("career_flight.too_fast_to_board"));
        }

        _tooFast = fast;
        for (int i = 0; i < rigs.Count; i++)
        {
            var rig = rigs[i];
            if (rig.Controller is { InPlay: true } plane && BoardedFrame(plane, approach) is >= 0 and var boarded)
            {
                _hook = _boardFrames[boarded].Hook ?? _hook;
                _hookpoint = _hook?.Point ?? _hookpoint;
                foreach (var hook in hooks.Where(h => h != _hook))
                    _hooks!.Swing(hook, deploy: false);
                // B11: a raid keeps the cargo, not the hull; a transport rolls A4's fitted-plane find instead.
                _capture = new CapturedPrize(_director.CargoRaid ? PrizeKind.Transport : PrizeKind.Zeppelin, prize.Node, tunes.Sortie.PrizeZeppelinCaptives, _director.Mission.EnemyZeppelinName);
                _docking = _hookpoint != null || deck ? DockingRun.Start(this, plane) : null;
                if (_docking != null)
                {
                    _hooks?.Hang(true);
                    _director.SendDocking(rig.Index);
                }
                else
                {
                    Zeppelins!.Unshield(prize.Node);
                }

                _post(Lines.Format(_docking == null ? "career_flight.the_zeppelin_is_boarded" : deck ? "career_flight.you_touch_down" : "career_flight.the_crane_hooks_you",
                    CareerDirector.RadioName(_director.Mission.EnemyZeppelinName)));
                Log.Info("core", $"career: {plane.Name} boards the prize {prize.Node} after {_elapsed():0.0} s, {_capture.Captives} prisoner(s) taken{(_docking != null ? Log.Format($", docking on its {(deck ? "deck" : "crane")} for {_docking.Seconds:0.0} s") : "")}");
                return;
            }
        }
    }

    /// <summary>G64: another machine's docking on this machine's <paramref name="copy"/> of its plane, which that machine's
    /// samples fly. The capture stays that machine's. False where this world has no crane or film to stage it.</summary>
    internal bool FollowDocking(FlightController copy)
    {
        EndDocking();

        // The host boards on the hook nearest its plane. Its word has swung a guest's crane out already; one that missed the
        // word, having built after it, stands out at once.
        _hook = _hooks?.All.MinBy(h => _hooks.Frame(h).Origin.DistanceSquaredTo(copy.WorldPosition)) ?? _hook;
        _hookpoint = _hook?.Point ?? _hookpoint;
        if (_hook != null)
            _hooks!.Swing(_hook, true, atOnce: true);
        _docking = _hookpoint != null || _deck != null ? DockingRun.Start(this, copy) : null;
        _hooks?.Hang(_docking != null);
        return _docking != null;
    }

    /// <summary>The docking film lets go of its plane: the capture now counts (<see cref="IsMet"/>), so the raid's
    /// primary is met. False with no film playing.</summary>
    internal bool EndDocking()
    {
        if (_docking == null)
        {
            return false;
        }

        _docking.Release();
        _docking = null;
        if (_hook != null)
            _hooks!.Swing(_hook, false);
        _hooks?.Hang(false);
        if (_director.EnemyHull is { } prize)
        {
            Zeppelins?.Unshield(prize.Node);
        }

        Log.Info("core", $"career: the {(_deck != null ? "deck" : "crane")} lets the boarding plane go after {_elapsed():0.0} s");
        return true;
    }

    // full-board B19, zeppelin-travel decision 26 on the site: the gang's rounds damage no part of a placed copy, the raiders' still do.
    // Wraps the hulls' gate, which OppositionStage set before the director begins.
    internal void GateSiteFire(ProjectilePool projectiles, AnimRuntime world)
    {
        var hulls = projectiles.WorldDamageGate;
        int logged = 0;
        projectiles.WorldDamageGate = (body, weapon, team) =>
        {
            if (team == AimAssist.PlayerTeam && world.Destructibles.Resolve(body) is { } inst && OnSite(inst))
            {
                if (logged++ < 8)
                {
                    Log.Info("flight", $"career: the site's {TargetPool.NameOf(inst)} hit by team {team}'s {weapon.Id} blocked, its own side");
                }

                return false;
            }

            return hulls?.Invoke(body, weapon, team) ?? true;
        };
        Log.Info("core", $"career: team {AimAssist.PlayerTeam}'s rounds refused on the site's {_targets.Count} placed target(s) and {ClientTrain?.Cars.Count ?? 0} train car(s)");
    }

    /// <summary>An assault's broadside runs out once a gang plane (<see cref="CareerDirector.GangFlight"/>) is within the target's
    /// <c>cannon_fire_range</c>, unless it has struck its colours. The guns can be shot then.</summary>
    internal void StepBroadside()
    {
        if (_target != null && !_broadsideOpen && !_surrendered && _director.GangFlight.AnyWithin(_target.GlobalPosition, _director.EnemyHull!.CannonFireRange ?? 0f))
        {
            _broadsideOpen = Zeppelins!.SetCannonsEngaged(_director.EnemyHull!.Node, true, "the zeppelin assault, the flight in range");
            _post(Lines.Format("career_flight.the_zeppelin_opens_its", CareerDirector.RadioName(_director.Mission.EnemyZeppelinName)));
        }
    }

    /// <summary>D31: one step of the crate's hook over the humans' <paramref name="rigs"/>, its HUD line posted.</summary>
    internal void StepCrate(IReadOnlyList<PlayerRig> rigs)
    {
        if (Crate?.Step(rigs) is { } line)
        {
            _post(line);
        }
    }

    /// <summary>One step of the crane's docking film, letting the plane go at its end.</summary>
    internal void StepDocking(float dt)
    {
        if (_docking?.Step(dt) == true)
        {
            EndDocking();
        }
    }

    private static string ZoneKey(int zone) => FormattableString.Invariant($"{ZoneSite}{zone}");

    // The model a generated root is a copy of, its name between the prefix and the copy's number. Null for any other root.
    private static string? ModelOf(string root) =>
        root.StartsWith(GeneratedModelPrefix, StringComparison.Ordinal) && root.LastIndexOf('_') is var end && end > GeneratedModelPrefix.Length
            ? root[GeneratedModelPrefix.Length..end] : null;

    private static bool Within(SettlementSite camp, Vector3 at) => new Vector2(at.X - camp.Position.X, at.Z - camp.Position.Z).Length() <= camp.Radius;

    private static string ZoneName(StuntZone zone) => zone.Description.Length > 0 ? zone.Description : Lines.Text("career_flight.danger_zone");

    // One target as a copy of its world model, in a holder of its own. Copies keep the model's name,
    // which the animation index reads, and never clash as siblings.
    private CareerTarget? PlaceCopy(PlacedTarget placed, int team, AnimRuntime world, Node3D parent, SceneBuilder scene, GameZ gamez, TurretEmplacementRuntime? guns)
    {
        // #464: our own dump on every world. The world's model is the fallback where our files are missing.
        if (placed.Prefab != MissionGenerator.FlakPrefab && PlaceDump(placed, team, world, parent, scene, gamez) is { } dump)
        {
            return dump;
        }

        // A generated biome's own battery, or its light gun (FlakModels). The chapter's AA gun is the fallback.
        string? biomeGun = placed.Prefab != MissionGenerator.FlakPrefab ? null
            : _flakSlot < _flakModels.Count ? _flakModels[_flakSlot++] : gamez.Generated()?.Profile.Sortie.Battery;
        if (biomeGun != null && PlaceBattery(placed, team, world, parent, scene, gamez, guns, biomeGun) is { } own)
        {
            return own;
        }

        var model = CareerSorties.ModelFor(_worldSpec.Chapter, placed.Prefab) is { } chapterModel ? gamez.FindByName(chapterModel) : null;
        var holder = new Node3D
        {
            Name = $"{TargetHolder}{_targets.Count}",
            Position = placed.Position,
            Rotation = new Vector3(0f, Mathf.DegToRad(placed.YawDeg), 0f),
        };
        Node3D copy;
        DestructibleRegistry.Instance? pool;
        if (model != null && scene.BuildSubtree(model) is { } built)
        {
            copy = built;
            copy.Name = model.Name;
            copy.Position = Vector3.Zero;
            holder.AddChild(copy);
            parent.AddChild(holder);
            pool = world.IndexSpawnedCopy(copy).FirstOrDefault(p => p.Anchor == copy || copy.IsAncestorOf(p.Anchor));
        }
        else if (model == null && placed.Prefab == MissionGenerator.FlakPrefab)
        {
            // A world that ships no AA gun, or whose ground replaced the chapter's, stands our own battery.
            parent.AddChild(holder);
            if (FlakBattery.Build(holder, world, gamez.Generated()?.Seed ?? 0, _targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab)) is not { } battery)
            {
                parent.RemoveChild(holder);
                holder.QueueFree();
                return null;
            }

            (copy, pool) = (battery.Root, battery.Pool);
        }
        else
        {
            Log.Warn("core", $"career: no {_worldSpec.Chapter} world model for prefab '{placed.Prefab}', not placed");
            holder.QueueFree();
            return null;
        }

        string modelName = copy.Name;
        if (pool != null && placed.Prefab != MissionGenerator.FlakPrefab)
        {
            // A team puts the dump on the AI's structure list, as a mission structure's node team does.
            // The flak's adopted gun is already a turret candidate, so its pool stays unowned.
            pool.Team = team;
        }

        IReadOnlyList<TurretController> adopted = guns?.Adopt(copy) ?? Array.Empty<TurretController>();
        string armed = "";
        if (adopted.Count > 0)
        {
            guns!.SetTeamUnder(copy, team);
            int woke = guns.SetActivatedUnder(copy, true);
            armed = $", {adopted.Count} gun(s) adopted, {woke} woken on team {team}";
        }

        Log.Info("core", $"career: {placed.Prefab} as a copy of '{modelName}' at ({placed.Position.X:0},{placed.Position.Y:0},{placed.Position.Z:0}) yaw {placed.YawDeg:0}, {pool?.MaxHealth ?? 0f:0} HP{armed}");
        return new CareerTarget(placed.Prefab, copy, pool, adopted, placed.Site);
    }

    // A dump of our own models (SupplyDump). The target is its holder, so the site's fire gate and the raiders' holder bias
    // reach every part. The counted stack's pool says whether it stands.
    private CareerTarget? PlaceDump(PlacedTarget placed, int team, AnimRuntime world, Node3D parent, SceneBuilder scene, GameZ gamez)
    {
        var holder = new Node3D
        {
            Name = $"{TargetHolder}{_targets.Count}",
            Position = placed.Position,
            Rotation = new Vector3(0f, Mathf.DegToRad(placed.YawDeg), 0f),
        };
        parent.AddChild(holder);
        if (SupplyDump.Build(holder, world, scene, gamez, Ground, _targets.Count) is not { } pool)
        {
            // Out of the tree now, so the fallback's holder takes the same name.
            parent.RemoveChild(holder);
            holder.QueueFree();
            return null;
        }

        // A team puts the dump on the AI's structure list, as a placed copy's does.
        pool.Team = team;
        Log.Info("core", $"career: {placed.Prefab} of generated models at ({placed.Position.X:0},{placed.Position.Y:0},{placed.Position.Z:0}) yaw {placed.YawDeg:0}, {pool.MaxHealth:0} HP counted");
        return new CareerTarget(placed.Prefab, holder, pool, Array.Empty<TurretController>(), placed.Site);
    }

    // A flak battery of the biome's own model (SupplyDump.Battery), its gun adopted and woken as a chapter copy's is. Its
    // pool stays unowned, as the copy's does.
    private CareerTarget? PlaceBattery(PlacedTarget placed, int team, AnimRuntime world, Node3D parent, SceneBuilder scene, GameZ gamez, TurretEmplacementRuntime? guns, string model)
    {
        var holder = new Node3D
        {
            Name = $"{TargetHolder}{_targets.Count}",
            Position = placed.Position,
            Rotation = new Vector3(0f, Mathf.DegToRad(placed.YawDeg), 0f),
        };
        parent.AddChild(holder);
        if (SupplyDump.Battery(holder, world, scene, gamez, model, _targets.Count) is not { } built)
        {
            parent.RemoveChild(holder);
            holder.QueueFree();
            return null;
        }

        IReadOnlyList<TurretController> adopted = guns?.Adopt(built.Copy) ?? Array.Empty<TurretController>();
        int woke = 0;
        if (adopted.Count > 0)
        {
            guns!.SetTeamUnder(built.Copy, team);
            woke = guns.SetActivatedUnder(built.Copy, true);
        }

        Log.Info("core", $"career: {placed.Prefab} of generated '{model}' at ({placed.Position.X:0},{placed.Position.Y:0},{placed.Position.Z:0}) yaw {placed.YawDeg:0}, {built.Pool?.MaxHealth ?? 0f:0} HP, {adopted.Count} gun(s) adopted, {woke} woken on team {team}");
        return new CareerTarget(placed.Prefab, built.Copy, built.Pool, adopted, placed.Site);
    }

    // Each zone newly flown on every pane's HUD, with the count.
    // The first of the hooks standing out this step whose approach takes the plane, -1 with none.
    private int BoardedFrame(FlightController plane, LandingApproach approach)
    {
        for (int i = 0; i < _boardFrames.Count; i++)
        {
            if (Boarding.Boards(_surrendered, _boardFrames[i].Frame, plane.WorldPosition, plane.Attitude, plane.WorldVelocity.Length(), approach))
            {
                return i;
            }
        }

        return -1;
    }

    // An escort's or a train's threat gone: every enemy down, a reserve not yet released not being so.
    private bool EveryEnemyDown() => _director.Opposition.Enemies.Count is > 0 and var all && _director.Opposition.DownCount() == all;

    private void PostZones(IReadOnlyList<StuntZone> flown)
    {
        foreach (var zone in flown)
        {
            _post(Lines.Format("career_flight.danger_zones_flown", ZoneName(zone).ToUpperInvariant(), Show!.Count, Show.Zones.Count));
            Log.Info("core", $"career: danger zone {zone.DzName} flown after {_elapsed():0.0} s, {Show.Count} of {Show.Zones.Count}");
        }
    }

    // D31: a strike with a crate to hook stands it by its first site's first dump on clear, flat, dry ground
    // (ClearGround.CrateSpot). Every machine places it from the same world and spec, so a co-op guest sees it. Where no
    // spot is clear, each machine drops its secondary alike.
    private void PlaceCrate(AnimRuntime world, Node3D parent, SceneBuilder scene, GameZ gamez, IReadOnlyList<PlacedTarget> placed, ClearGround? chapter)
    {
        if (!_director.Mission.Objectives.Any(o => o.Kind == ObjectiveKind.HookCrate)
            || _targets.FirstOrDefault(t => t.Prefab != MissionGenerator.FlakPrefab && t.Site <= 0) is not { } dump)
        {
            return;
        }

        var holder = dump.Copy;
        var tunes = CareerTunes.Default;
        Func<float, float, bool> clear = chapter != null ? (x, z) => chapter.Clear(x, z, ClearGround.CrateReach)
            : gamez.Generated() is { } grid ? (x, z) => !GeneratedSettlements.TrackNear(grid, new Vector2(x, z), ClearGround.CrateReach) : (_, _) => true;
        if (Ground is not { } probe
            || ClearGround.CrateSpot(new Vector2(holder.Position.X, holder.Position.Z), new Vector2(holder.Basis.X.X, holder.Basis.X.Z).Normalized(), clear, probe, placed, tunes) is not { } spot)
        {
            _director.DropCrate();
            Log.Info("core", $"career: no clear ground for the loose crate within {2f * tunes.Sortie.CrateOffset:0} m of {KeyOf(dump)}, the strike has no crate");
            return;
        }

        if (SupplyDump.Crate(gamez, scene) is not { } crate)
        {
            return;
        }

        var at = new Vector3(spot.X, probe.Sample(spot.X, spot.Y)?.Height ?? holder.Position.Y, spot.Y);
        crate.Position = at;
        parent.AddChild(crate);
        Crate = new CrateHook(crate, world, tunes);
        Log.Info("core", $"career: a loose crate to hook at ({at.X:0},{at.Y:0},{at.Z:0}), {(spot - new Vector2(holder.Position.X, holder.Position.Z)).Length():0} m off {KeyOf(dump)}, its sensor {tunes.Sortie.CrateSensorRadius:0} m round a point {tunes.Sortie.CrateSensorHeight:0} m over it");
    }

    // At a pirate base, at works or at a set piece the site's own destructible generated models join its team as the
    // targets. The world laid them neutral, so the team is the sortie's alone and the world stays as laid.
    // A fort's guns wake on that team too, and like a placed battery's their pools stay unowned.
    private void AdoptCamp(AnimRuntime? world, TurretEmplacementRuntime? guns)
    {
        if (_director.Mission.Settlement is not { } camp || !MissionGenerator.OwnTargets(camp) || world == null)
        {
            return;
        }

        foreach (var pool in world.Destructibles.All)
        {
            if (InCamp(camp, pool.Anchor.Name, pool.Anchor.GlobalPosition))
            {
                pool.Team = SiteTeam;
                if (_director.GroundDefence)
                {
                    pool.Reseed(pool.MaxHealth * CareerTunes.Default.Sortie.GroundDefenceHealthScale);
                }

                _targets.Add(new CareerTarget(pool.Anchor.Name, pool.Anchor, pool, Array.Empty<TurretController>()));
            }
            else if (guns != null && IsFortGun(camp, pool.Anchor.Name, pool.Anchor.GlobalPosition))
            {
                guns.SetTeamUnder(pool.Anchor, SiteTeam);
                guns.SetActivatedUnder(pool.Anchor, true);
                _targets.Add(new CareerTarget(MissionGenerator.FlakPrefab, pool.Anchor, pool,
                    guns.Emplacements.Where(t => t.Site is { } gun && GodotObject.IsInstanceValid(gun) && pool.Anchor.IsAncestorOf(gun)).ToList()));
            }
        }

        int awake = _targets.Count(t => t.Guns.Count > 0);
        Log.Info("core", $"career: the {camp.Kind} at ({camp.Position.X:0},{camp.Position.Z:0}), {_targets.Count - awake} of its own model(s) on team {SiteTeam} as the targets, {awake} gun(s) awake");
    }

    // Whether the pool stands in one of the placed targets' copies.
    private bool OnSite(DestructibleRegistry.Instance inst) =>
        _targets.Any(t => t.Copy == inst.Anchor || t.Copy.IsAncestorOf(inst.Anchor))
        || ClientTrain?.Cars.Any(c => c.Root == inst.Anchor || c.Root.IsAncestorOf(inst.Anchor)) == true;

    // A train job's train at the start of its run. A defence's cars stand on the player's team, so the raiders rank them and the
    // gang's rounds are refused on them (GateSiteFire). An attack's stand on the enemy's, in the gang's structure list, its gun cars armed.
    private void PlaceTrain(AnimRuntime? world, SceneBuilder? scene, GameZ gamez, TurretEmplacementRuntime? guns)
    {
        if (_director.Mission.Train is not { } run)
        {
            return;
        }

        bool client = _director.TrainDefence;
        string whose = client ? "the client's" : "the enemy";
        if (world == null || scene == null || gamez.Generated()?.Lines?.Rail is not { } rail
            || Train.Spawn(world, gamez, scene, rail, run.From, run.To, Train.Speed, client ? Train.Consist : Train.Armed, 1) is not { } train)
        {
            Log.Warn("core", $"career: {whose} train did not build, the {CareerBriefing.Title(_director.Contract.Job).ToLowerInvariant()} cannot be won");
            return;
        }

        int team = client ? AimAssist.PlayerTeam : InstantActionRuntime.EnemyTeam;
        foreach (var car in train.Cars)
        {
            car.Pool.Team = team;
        }

        TrainState = () => (train.Arrived, train.Stopped);
        if (client)
        {
            ClientTrain = train;
        }
        else
        {
            EnemyTrain = train;
            WakeGunCars(train, guns);
        }

        Log.Info("core", $"career: {whose} train runs {run.From:0} to {run.To:0} m along the rail, {train.Cars.Count} car(s) on team {team}");
    }

    // Each gun car's gun is adopted, put on the enemy team and woken. It rides its car as a child, leads from its own moved
    // position and dies with the car's pool, which is the target's.
    private void WakeGunCars(Train train, TurretEmplacementRuntime? guns)
    {
        foreach (var car in train.Cars.Where(c => GeneratedModels.RigOf(c.Model) != null))
        {
            IReadOnlyList<TurretController> adopted = guns?.Adopt(car.Root) ?? Array.Empty<TurretController>();
            int woke = 0;
            if (adopted.Count > 0)
            {
                guns!.SetTeamUnder(car.Root, InstantActionRuntime.EnemyTeam);
                woke = guns.SetActivatedUnder(car.Root, true);
            }

            if (car.Model == Train.QuadCar)
            {
                foreach (var gun in adopted)
                {
                    gun.SplitRefire(Train.QuadBarrels);
                }
            }

            _targets.Add(new CareerTarget(MissionGenerator.FlakPrefab, car.Root, car.Pool, adopted));
            Log.Info("core", $"career: the enemy train's {car.Root.Name} carries {adopted.Count} gun(s), {woke} woken on team {InstantActionRuntime.EnemyTeam}");
        }
    }

    private void FindHulls(Node3D hull) => Zeppelins ??= RuntimeOf(hull);

    /// <summary>B12: one plane's watch over a smuggling run's ceiling. Over it for more than the grace in a row raises one alert; the
    /// plane must drop back under before it can raise another. It watches only once the plane has first flown under, since a
    /// moored hull's trapeze or the start's floor can stand over the ceiling. Its first <paramref name="launchGrace"/> seconds count nothing.</summary>
    internal sealed class CeilingWatch(float launchGrace)
    {
        private float _launch = launchGrace;
        private float _over;
        private bool _raised;
        private bool _armed;

        /// <summary>Whether the grace is running out towards an alert.</summary>
        internal bool Counting => _armed && !_raised && _over > 0f;

        /// <summary>One step of <paramref name="dt"/> seconds, <paramref name="over"/> the ceiling or not; true on the step an alert is raised.</summary>
        internal bool Step(bool over, float dt, float grace)
        {
            _launch -= dt;
            if (!over)
            {
                (_over, _raised, _armed) = (0f, false, true);
                return false;
            }

            if (_launch > 0f)
            {
                return false;
            }

            _over += dt;
            if (!_armed || _raised || _over <= grace)
            {
                return false;
            }

            _raised = true;
            return true;
        }
    }

    // B11's boarding on the transport's crane, C4/M03's docking film on this world's crane. The plane rides a
    // carriage under the hook point on cg_hookup_player's script while the crane runs cg_hook_motion's two.
    // Then cg_unhook_player's script lets it go at its boarding speed. A landing deck's boarding touches down on it instead.
    private sealed class DockingRun
    {
        // The slowest a plane leaves the hook, so one boarded nearly stalled still flies off.
        private const float MinLeaveSpeed = 30f;

        // How long our own hull's docking shot runs before the cut.
        private const float PanSeconds = 4f;

        // The touchdown's camera in the deck's frame: astern, to port of the island and over the deck. A remake-only value.
        private static readonly Vector3 DeckEye = new(-20f, 9f, 45f);

        private readonly AnimRuntime _world;
        private readonly FlightController _plane;
        private readonly Node3D _carriage;
        private readonly List<Mech3.Anim.ScriptPlayback> _hookup;
        private readonly SiScript? _ride;
        private readonly SiScript? _leave;
        private readonly float _speed;

        // Our own hull's shot in place of the film: the hull the camera pans away to, null on the film.
        private Node3D? _pan;

        // Where the plane hooked on, in that hull's frame, and the hook it rode to.
        private Transform3D _left;
        private Node3D? _hook;

        // The crane the plane rode, which sets how deep its let-go is.
        private HullHook? _crane;

        // A deck boarding's touchdown pose in the hull's frame, null on a crane.
        private Transform3D? _touch;
        private Mech3.Anim.ScriptPlayback? _unhook;
        private float _t;

        // Our own hull's let-go: where the plane fell from under the hook, and the velocity its fall has reached.
        private Vector3? _dropFrom;
        private Vector3 _dropVelocity;

        // The film's episode, and camera1 on cghookupcam1 for the ride and cgunhookcam1 for the release. Null unfilmed.
        private Action? _endFilm;
        private Node3D? _camera;
        private SiScript? _leaveShot;
        private Mech3.Anim.ScriptPlayback? _leaveCamera;

        private DockingRun(AnimRuntime world, FlightController plane, Node3D carriage, List<Mech3.Anim.ScriptPlayback> hookup, SiScript? ride, SiScript? leave)
        {
            _world = world;
            _plane = plane;
            _carriage = carriage;
            _hookup = hookup;
            _ride = ride;
            _leave = leave;
            _speed = Math.Max(MinLeaveSpeed, plane.WorldVelocity.Length());
        }

        // The film's length: the ride on the hook, then the release.
        public float Seconds => _touch != null ? PanSeconds : _ride != null && _leave != null ? _ride.Duration + _leave.Duration : PanSeconds + ZeppelinHooks.DropSeconds;

        // The film started on plane, or null where the world or the install lacks it, so the boarding takes no time.
        public static DockingRun? Start(Site site, FlightController plane)
        {
            // A landing deck has no film: the plane glides from where it boarded onto the deck under a shot the remake frames.
            if (site._deck is { } deck && site._world is { } decked && site._target is { } carrier)
            {
                var from = new Transform3D(plane.GlobalBasis.Orthonormalized(), plane.GlobalPosition);
                var carried = new Node3D { Name = DockingCarriage };
                carrier.AddChild(carried);
                carried.GlobalTransform = from;
                plane.Held = !plane.RemoteOwned;
                var inHull = carrier.GlobalTransform.AffineInverse();
                var landing = new DockingRun(decked, plane, carried, new(), null, null) { _pan = carrier, _left = inHull * from, _touch = inHull * Boarding.Touchdown(deck.GlobalTransform) };
                if (site.BeginDockingFilm?.Invoke() == true)
                {
                    landing._endFilm = site.EndDockingFilm;
                    landing._camera = decked.FindNodes(CutsceneController.CameraNode).FirstOrDefault();
                }

                landing.Step(0f);
                Log.Info("core", $"career: {plane.Name} touches down on our hull's deck over {Boarding.TouchdownSeconds:0.#} s{(landing._camera == null ? ", no camera" : string.Empty)}");
                return landing;
            }

            // C4/M03's film rides its own crane into its own hull and films it from that hull's bay. On ours the plane
            // flies the start of the film's ride, watched from astern, and the shot cuts before the ride enters the hull.
            if (site._world is { } ours && site._target is { } own && site._hook?.Crane != null)
            {
                var start = new Transform3D(plane.GlobalBasis.Orthonormalized(), plane.GlobalPosition);
                var held = new Node3D { Name = DockingCarriage };
                var moves = new List<Mech3.Anim.ScriptPlayback>();
                var reel = site._director.MissionAnim?.Invoke(DockingWorld, DockingMission);
                if (site._hookpoint is { } dock && reel?.Defs.FirstOrDefault(d => d.AnimName == DockingHookup) is { } hooking
                    && hooking.SiScriptIds.Select(reel.Script).FirstOrDefault(s => s?.ObjectName == "player") is { } flown)
                {
                    dock.AddChild(held);
                    moves.Add(new(ours, held, flown));
                }
                else
                {
                    own.AddChild(held);
                    held.GlobalTransform = start;
                }

                plane.Held = !plane.RemoteOwned;
                Mooring.SwingHook(ours, true);
                var shot = new DockingRun(ours, plane, held, moves, null, null)
                {
                    _pan = own,
                    _left = own.GlobalTransform.AffineInverse() * start,
                    _hook = site._hookpoint,
                    _crane = site._hook,
                };
                if (site.BeginDockingFilm?.Invoke() == true)
                {
                    shot._endFilm = site.EndDockingFilm;
                    shot._camera = ours.FindNodes(CutsceneController.CameraNode).FirstOrDefault();
                }

                shot.Step(0f);
                Log.Info("core", $"career: {plane.Name} docks on our hull's crane, {PanSeconds:0.#} s {(moves.Count > 0 ? "of the film's ride" : "held still")}{(shot._camera == null ? ", no camera" : string.Empty)}");
                return shot;
            }

            if (site._world is not { } world || site._hookpoint is not { } point || point.GetParent() is not Node3D hook
                || hook.GetParent() is not Node3D crane || site._director.MissionAnim?.Invoke(DockingWorld, DockingMission) is not { } film)
            {
                return null;
            }

            SiScript? Script(string anim, string objectName) => film.Defs.FirstOrDefault(d => d.AnimName == anim) is { } def
                ? def.SiScriptIds.Select(film.Script).FirstOrDefault(s => s?.ObjectName == objectName)
                : null;
            if (Script(DockingHookup, "player") is not { } ride || Script(DockingUnhook, "player") is not { } leave)
            {
                return null;
            }

            var carriage = new Node3D { Name = DockingCarriage };
            point.AddChild(carriage);
            var hookup = new List<Mech3.Anim.ScriptPlayback> { new(world, carriage, ride) };
            foreach (var (node, name) in new[] { (crane, Crane), (hook, CraneHook) })
            {
                // A class's crane moves on its own hook's approach, which the film's crane poses do not fit.
                if (!ZeppelinCatalogue.Shipped.Classes.ContainsKey(site._target?.Name ?? string.Empty) && Script(DockingCrane, name) is { } script)
                {
                    hookup.Add(new(world, node, script));
                }
            }

            // A copy is flown by its owner's samples, which ride that machine's crane.
            plane.Held = !plane.RemoteOwned;
            // cg_initiate_hookup's call ahead of the film.
            int hooks = Mooring.SwingHook(world, true);
            var run = new DockingRun(world, plane, carriage, hookup, ride, leave);
            string filmed = "unfilmed";
            if (site._target is { } hull && site.BeginDockingFilm?.Invoke() == true)
            {
                // cg_hookup_player parents camera1 under the hull on cghookupcam1 and calls the letterbox; cg_unhook_player
                // flies it on cgunhookcam1. The host's restore takes camera1 home.
                run._endFilm = site.EndDockingFilm;
                if (world.FindNodes(CutsceneController.CameraNode).FirstOrDefault() is { } camera && Script(DockingHookup, CutsceneController.CameraNode) is { } shot)
                {
                    AnimRuntime.Reparent(camera, hull);
                    run._camera = camera;
                    run._leaveShot = Script(DockingUnhook, CutsceneController.CameraNode);
                    hookup.Add(new(world, camera, shot));
                }

                filmed = $"filmed, {world.Play(DockingBars).Count} letterbox definition(s), camera {(run._camera == null ? "missing" : run._leaveShot == null ? "cghookupcam1" : "cghookupcam1 then cgunhookcam1")}";
            }

            run.Place();
            Log.Info("core", $"career: {plane.Name} docks on the crane, {filmed}, its hook out ({hooks} definition(s))");
            return run;
        }

        // One step of the film; true once it has let the plane go.
        public bool Step(float dt)
        {
            _t += dt;
            if (_touch is { } touch)
            {
                // The plane eases onto the deck and stands there, watched from astern; the release lets it go at the shot's end.
                var hull = _pan!.GlobalTransform;
                _carriage.GlobalTransform = hull * ZeppelinHooks.Reel(_left, touch, _t, Boarding.TouchdownSeconds).Pose;
                Place();
                if (_camera != null)
                    _camera.GlobalTransform = Transform3D.Identity.Translated(hull * (touch * DeckEye)).LookingAt(_carriage.GlobalPosition, hull.Basis.Y.Normalized());
                return _t >= PanSeconds;
            }

            if (_pan != null && _t >= PanSeconds)
            {
                // Our own hull's crane lets go under its hook, and the plane falls clear before it flies on.
                if (_dropFrom == null)
                {
                    Cut();
                    _dropFrom = _carriage.GlobalPosition;
                }

                (_carriage.GlobalPosition, _dropVelocity) = ZeppelinHooks.Drop(_dropFrom.Value, -_carriage.GlobalBasis.Z * _speed, _t - PanSeconds);
                Place();
                return _t >= Seconds;
            }

            if (_pan != null || _ride == null || _leave == null)
            {
                foreach (var playback in _hookup)
                {
                    playback.Seek(_t);
                }

                Place();
                if (_camera != null && _pan != null)
                {
                    // From astern and outboard of where the plane hooked on, the view follows it up to the hull.
                    var at = _carriage.GlobalPosition;
                    var outboard = (at - _pan.GlobalPosition) with { Y = 0f };
                    var eye = (_pan.GlobalTransform * _left.Origin) + (_pan.GlobalBasis * _left.Basis.Z * 38f) + (outboard.Normalized() * 16f) + (Vector3.Up * 7f);
                    _camera.GlobalTransform = Transform3D.Identity.Translated(eye).LookingAt(at, Vector3.Up);
                }

                return false;
            }

            if (_t < _ride.Duration)
            {
                foreach (var playback in _hookup)
                {
                    playback.Seek(_t);
                }
            }
            else
            {
                if (_unhook == null)
                {
                    _unhook = new(_world, _carriage, _leave!);
                    _leaveCamera = _camera != null && _leaveShot != null ? new(_world, _camera, _leaveShot) : null;
                    Mooring.SwingHook(_world, false);
                }

                _unhook.Seek(_t - _ride.Duration);
                _leaveCamera?.Seek(_t - _ride.Duration);
            }

            Place();
            return _t >= Seconds;
        }

        // The plane let go off the carriage's last pose, flying along its nose. The episode ends first: the
        // host's restore hands the plane back the pose it held as the film began.
        public void Release()
        {
            if (_pan != null && _dropFrom == null)
                Cut();
            _endFilm?.Invoke();
            _endFilm = null;

            // The host's restore frees the plane at the film's first pose, so our own hull's cut places it again.
            if (_plane.Held || (_pan != null && !_plane.RemoteOwned))
            {
                Place();
                _plane.ReleaseHeld(_dropFrom != null ? _dropVelocity : -_carriage.GlobalBasis.Z * _speed);
            }

            _carriage.QueueFree();
        }

        // Our own hull's cut: the episode ends and hands the plane back under the hook on the heading it hooked on with.
        // A deck boarding's goes over the deck on the hull's heading.
        private void Cut()
        {
            _endFilm?.Invoke();
            _endFilm = null;
            _plane.Held = !_plane.RemoteOwned;
            var back = _pan!.GlobalTransform * _left;
            _carriage.GlobalTransform = _touch is { } touch ? _pan.GlobalTransform * touch.TranslatedLocal(Vector3.Up * Boarding.DeckLiftM)
                : _hook == null || _crane == null ? back : new Transform3D(back.Basis, _hook.GlobalPosition + (Vector3.Down * CargoHull.LetGoDepth(_pan, _crane, _plane)));
            if (_touch == null)
                Mooring.SwingHook(_world, false);
        }

        private void Place()
        {
            if (_plane.RemoteOwned)
            {
                return;
            }

            var at = _carriage.GlobalPosition;
            _plane.PlaceHeld(at, at - _carriage.GlobalBasis.Z);
        }
    }
}
