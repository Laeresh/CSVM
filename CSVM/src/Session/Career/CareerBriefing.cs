using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A short briefing in the campaign's manner, written from a <see cref="MissionSpec"/>. It names the
/// job and threat, where the area lies from the start, and the opposition by wave. Then the reserve's
/// release, the targets with their flak, and the objectives. Engine-free, so the text is
/// unit-tested; the session logs it and the flight check shows it.
/// </summary>
public static class CareerBriefing
{
    // A biome's light gun as the briefing names it, a noun as the prefabs' are.
    private const string LightGun = "light_gun";

    private static string[] CompassPoints => new[] { Utils.Lines.Text("career.north"), Utils.Lines.Text("career.northeast"), Utils.Lines.Text("career.east"), Utils.Lines.Text("career.southeast"), Utils.Lines.Text("career.south"), Utils.Lines.Text("career.southwest"), Utils.Lines.Text("career.west"), Utils.Lines.Text("career.northwest") };

    /// <summary>The briefing, one sentence a line. Over a biome whose <paramref name="sortie"/> names a light gun, the guard
    /// counts its batteries and light guns apart (<see cref="Site.FlakModels"/>).</summary>
    public static IReadOnlyList<string> Lines(MissionSpec spec, BiomeProfile.SortieTune? sortie = null)
    {
        var to = spec.Centre - spec.PlayerStart;
        float bearing = Bearing(to);
        float km = new Vector2(to.X, to.Z).Length() / 1000f;
        int first = spec.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        int reserve = spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve && e.Stage == 0);
        var tunes = CareerTunes.Default;
        string ace = spec.Ace is { } rolled
            ? Utils.Lines.Format("career_sortie.the_ace_flies_a", rolled.Name, Mech3.InstantAction.Airframes[rolled.Airframe].Name, rolled.Militia)
            : spec.Event == EventSortieKind.PilotDuel ? Utils.Lines.Text("career_sortie.your_own_pilot_flies") : Utils.Lines.Text("career_sortie.the_ace");
        var lines = new List<string>
        {
            spec.Job switch
            {
                JobType.Defence => spec.OnTheWay switch
                {
                    DefenceKind.Crossing => Utils.Lines.Format("career_sortie.situation_ambush_sea", spec.Threat),
                    DefenceKind.Overland => Utils.Lines.Format("career_sortie.situation_ambush_land", spec.Threat),
                    _ => Utils.Lines.Format("career_sortie.situation_base_defence", spec.Threat),
                },
                JobType.Duel => Utils.Lines.Format("career_sortie.situation_duel", spec.Threat),
                JobType.ClientDefence => Utils.Lines.Format("career_sortie.situation_client_defence", spec.Threat, spec.ClientName ?? Utils.Lines.Text("career_sortie.zeppelin")),
                JobType.ZeppelinAssault => Utils.Lines.Format("career_sortie.situation_zeppelin_assault", spec.Threat, spec.EnemyZeppelinName ?? Utils.Lines.Text("career_sortie.zeppelin")),
                JobType.CargoRaid => Utils.Lines.Format("career_sortie.situation_cargo_raid_engines", spec.Threat, spec.EnemyZeppelinName ?? Utils.Lines.Text("career_sortie.zeppelin")),
                JobType.Escort => Utils.Lines.Format("career_sortie.situation_escort", spec.Threat, spec.ClientName ?? Utils.Lines.Text("career_sortie.zeppelin")),
                JobType.GroundDefence => Utils.Lines.Format("career_sortie.situation_ground_defence", spec.Threat),
                JobType.Recon => Utils.Lines.Format("career_sortie.situation_recon", spec.Threat, spec.Waypoints.Count, tunes.CheckpointRadius, tunes.CheckpointCeiling),
                JobType.Smuggling => Utils.Lines.Format("career_sortie.situation_smuggling_run", spec.Threat, spec.Waypoints.Count, Clock(MissionGenerator.SmuggleClock(spec, tunes)), tunes.SmuggleCeiling),
                JobType.Exhibition => Utils.Lines.Format("career_sortie.situation_exhibition", spec.Threat),
                JobType.Rescue => Utils.Lines.Format("career_sortie.situation_rescue", spec.Threat, tunes.RescueWaitSeconds),
                JobType.TrainDefence => Utils.Lines.Format("career_sortie.situation_train_defence", spec.Threat, RunKm(spec)),
                JobType.TrainAttack => Utils.Lines.Format("career_sortie.situation_train_attack", spec.Threat, RunKm(spec)),
                _ => Utils.Lines.Format("career_sortie.contract_threat_of_5", spec.Job, spec.Threat),
            },
            spec.Job == JobType.Duel
                ? Utils.Lines.Format("career_sortie.and_waits_km_ahead", ace, 2f * km)
                : Utils.Lines.Format("career_sortie.the_area_lies_km", km, CompassPoint(bearing), bearing),
            spec.Job switch
            {
                JobType.Patrol => Utils.Lines.Format("career_sortie.enemy_aircraft_on_the", first),
                JobType.Defence or JobType.ClientDefence or JobType.Escort or JobType.GroundDefence or JobType.Rescue or JobType.TrainDefence => Utils.Lines.Format("career_sortie.raiders_in_the_first", first),
                JobType.Bounty => first > 1 ? Utils.Lines.Format("career_sortie.with_escort_on_the", ace, first - 1) : Utils.Lines.Format("career_sortie.alone_on_the_patrol", ace),
                JobType.Duel => Utils.Lines.Text("career_sortie.your_wingmen_stay_aboard"),
                JobType.ZeppelinAssault => Utils.Lines.Format("career_sortie.it_flies_with_enemy", first),
                JobType.CargoRaid => Utils.Lines.Format("career_sortie.it_flies_its_route", first),
                JobType.TrainAttack => Utils.Lines.Format("career_sortie.it_runs_with_enemy", first),
                JobType.Recon => Utils.Lines.Format("career_sortie.enemy_aircraft_wait_off", first),
                JobType.Smuggling => Utils.Lines.Format("career_sortie.over_seconds_above_the", tunes.SmuggleGrace, tunes.Contracts.SmuggleAlertCut * 100),
                JobType.Exhibition => Utils.Lines.Format("career_sortie.enemy_aircraft_are_out", first),
                _ => Utils.Lines.Format("career_sortie.enemy_aircraft_defending_the", first),
            },
        };
        if (reserve > 0)
        {
            lines.Add(spec.ReserveTrigger switch
            {
                ReserveTrigger.TimeElapsed => Utils.Lines.Format("career_sortie.a_reserve_of_aircraft", reserve, spec.ReserveDelaySeconds),
                ReserveTrigger.HalfFirstWaveDown => Utils.Lines.Format("career_sortie.a_second_wave_of", reserve),
                ReserveTrigger.Alert => Utils.Lines.Format("career_sortie.a_patrol_of_aircraft", reserve),
                _ => Utils.Lines.Format("career_sortie.a_reserve_of_aircraft_comes", reserve),
            });
        }

        var targets = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
            .GroupBy(t => t.Prefab)
            .Select(g => Noun(g.Key, g.Count()))
            .ToList();
        int flak = spec.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab);
        int light = Site.FlakModels(spec, sortie)?.Count(m => m == sortie!.Gun) ?? 0;
        string guard = string.Join(", ", new[] { (MissionGenerator.FlakPrefab, flak - light), (LightGun, light) }.Where(g => g.Item2 > 0).Select(g => Noun(g.Item1, g.Item2)));
        if (Works(spec) is { } works)
        {
            targets.Add(works);
        }

        bool fort = spec.Place == "fort" && targets.Count > 0;
        if (fort && spec.Job == JobType.Strike)
        {
            guard = Utils.Lines.Text("career_sortie.the_forts_own_guns");
        }

        if (targets.Count > 0 && spec.Job == JobType.GroundDefence)
        {
            lines.Add(flak > 0
                ? Utils.Lines.Format("career_sortie.the_clients_site_with", string.Join(", ", targets), guard)
                : Utils.Lines.Format("career_sortie.the_clients_site", string.Join(", ", targets)));
            if (fort)
            {
                lines.Add(Utils.Lines.Text("career_sortie.its_guns_fire_on"));
            }
        }
        else if (targets.Count > 0)
        {
            lines.Add(guard.Length > 0
                ? Utils.Lines.Format("career_sortie.targets_guarded_by", string.Join(", ", targets), guard)
                : Utils.Lines.Format("career_sortie.targets", string.Join(", ", targets)));
        }

        if (spec.Place != null && spec.Job is JobType.Patrol or JobType.Recon)
        {
            lines.Insert(2, Utils.Lines.Format(spec.Job == JobType.Patrol ? "career_sortie.the_route_circles" : "career_sortie.the_first_checkpoint_is", Place(spec.Place)));
        }

        // B16: what the event sortie adds to its job.
        if (spec.Event is { } kind and not (EventSortieKind.MerchantDefence or EventSortieKind.MerchantRaid))
        {
            lines.Insert(1, kind switch
            {
                EventSortieKind.PilotDuel => Utils.Lines.Text("career_sortie.a_quarrel_in_the"),
                EventSortieKind.Mutiny => Utils.Lines.Format("career_sortie.the_deserters_are_making", first, (int)CareerTunes.Default.DeserterEscapeSeconds / 60),
                EventSortieKind.CameraPlane => Utils.Lines.Text("career_sortie.the_studios_camera_plane"),
                _ => Utils.Lines.Text("career_sortie.bounty_hunters_are_circling"),
            });
        }

        // A unique contract names its preset and each wave as the preset sets it up.
        if (UniqueContracts.PresetOf(spec.Preset) is { } preset)
        {
            lines.Insert(1, Utils.Lines.Format("career_sortie.unique", preset.Name));
            lines.InsertRange(2, preset.Waves.Select((w, k) => Utils.Lines.Format("career_sortie.wave", k + 1, w.Count, w.Militia, w.Aircraft, w.Skill)));
            if (spec.Job == JobType.Exhibition && spec.Waypoints.Count > 0)
            {
                lines.Add(Utils.Lines.Format("career_sortie.zones", spec.Waypoints.Count));
            }
        }

        // An authored scenario's name, then its author's briefing a line each, as written.
        if (spec.Scenario is { } scenario)
        {
            lines.InsertRange(1, scenario.Briefing.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Prepend(scenario.Name));
        }

        lines.AddRange(spec.Objectives.Select(o => o.Primary ? Utils.Lines.Format("career_sortie.primary", Objective(o)) : Utils.Lines.Format("career_sortie.secondary", Objective(o))));
        return lines;
    }

    /// <summary>A <paramref name="job"/>'s name as a board heads it.</summary>
    public static string Title(JobType job) => job switch
    {
        JobType.Defence => Utils.Lines.Text("career_sortie.base_defence"),
        JobType.ClientDefence => Utils.Lines.Text("career_sortie.client_defence"),
        JobType.ZeppelinAssault => Utils.Lines.Text("career_sortie.zeppelin_assault"),
        JobType.CargoRaid => Utils.Lines.Text("career_sortie.cargo_raid"),
        JobType.GroundDefence => Utils.Lines.Text("career_sortie.ground_defence"),
        JobType.Smuggling => Utils.Lines.Text("career_sortie.smuggling_run"),
        JobType.AirRace => Utils.Lines.Text("career_sortie.air_race"),
        JobType.Rescue => Utils.Lines.Text("career_sortie.rescue"),
        JobType.TrainDefence => Utils.Lines.Text("career_sortie.train_defence"),
        JobType.TrainAttack => Utils.Lines.Text("career_sortie.train_attack"),
        _ => job.ToString(),
    };

    /// <summary>An air race <paramref name="contract"/>'s briefing: its course and window, then its rivals, then the purse table.</summary>
    public static IReadOnlyList<string> RaceLines(Contract contract, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(tunes);
        string course = CareerSorties.RaceCourse(contract)?.Replace('_', ' ') ?? Utils.Lines.Text("career_sortie.no_course");
        var purses = tunes.Contracts.AirRacePurses.Select((p, i) => Inv($"{Ordinal(i + 1)} {p:0.#}x"));
        return new[]
        {
            Utils.Lines.Format("career_sortie.situation_air_race", contract.Threat, course, tunes.AirRaceMinutes),
            Utils.Lines.Format("career_sortie.rivals", tunes.AirRaceRivals),
            Utils.Lines.Format("career_sortie.purse_the_stake", string.Join(", ", purses)),
        };
    }

    /// <summary>The primary a <paramref name="job"/> contract asks, the one the debrief names.</summary>
    public static MissionObjective Primary(JobType job) => new(job switch
    {
        JobType.Strike => ObjectiveKind.DestroyTargets,
        JobType.Bounty or JobType.Duel => ObjectiveKind.DestroyAce,
        JobType.ZeppelinAssault => ObjectiveKind.DestroyZeppelin,
        JobType.CargoRaid => ObjectiveKind.CaptureCargo,
        JobType.Escort => ObjectiveKind.EscortHull,
        JobType.Recon => ObjectiveKind.LeaveArea,
        JobType.Smuggling => ObjectiveKind.ReachWaypoint,
        JobType.Exhibition => ObjectiveKind.FlyZones,
        JobType.AirRace => ObjectiveKind.FinishRace,
        JobType.Rescue => ObjectiveKind.PickUp,
        JobType.TrainDefence => ObjectiveKind.TrainSafe,
        JobType.TrainAttack => ObjectiveKind.StopTrain,
        _ => ObjectiveKind.DestroyWave,
    }, true);

    /// <summary>What <paramref name="objective"/> asks, in the briefing's words.</summary>
    public static string Objective(MissionObjective objective) => objective.Kind switch
    {
        ObjectiveKind.DestroyTargets when objective.Site >= 0 => Utils.Lines.Format("career_sortie.destroy_every_target_at", objective.Site + 1),
        ObjectiveKind.DestroyTargets => Utils.Lines.Text("career_sortie.destroy_every_target"),
        ObjectiveKind.DestroyAce => Utils.Lines.Text("career_sortie.shoot_down_the_ace"),
        ObjectiveKind.DestroyCannons => Utils.Lines.Text("career_sortie.destroy_the_zeppelins_cannons"),
        ObjectiveKind.DestroyZeppelin => Utils.Lines.Text("career_sortie.bring_the_hull_down"),
        ObjectiveKind.CaptureCargo => Utils.Lines.Text("career_sortie.board_the_transport_once"),
        ObjectiveKind.ReachWaypoint when objective.Site < 0 => Utils.Lines.Text("career_sortie.reach_the_drop_in"),
        ObjectiveKind.ReachWaypoint => Utils.Lines.Format("career_sortie.reach_waypoint", objective.Site + 1),
        ObjectiveKind.FlyZones => Utils.Lines.Text("career_sortie.fly_every_danger_zone"),
        ObjectiveKind.HookCrate => Utils.Lines.Text("career_sortie.hook_the_loose_crate"),
        ObjectiveKind.LeaveArea => Utils.Lines.Format("career_sortie.fly_km_clear_of", CareerTunes.Default.ReconLeave / 1000f),
        ObjectiveKind.FinishRace => Utils.Lines.Text("career_sortie.finish_in_a_paying"),
        ObjectiveKind.PickUp => Utils.Lines.Text("career_sortie.keep_the_pickup_flying"),
        ObjectiveKind.TrainSafe => Utils.Lines.Text("career_sortie.keep_the_clients_locomotive"),
        ObjectiveKind.StopTrain => Utils.Lines.Text("career_sortie.destroy_the_enemy_trains"),
        ObjectiveKind.EscortHull => Utils.Lines.Format("career_sortie.keep_the_clients_zeppelin", (int)CareerTunes.Default.EscortSeconds / 60, (int)CareerTunes.Default.EscortSeconds % 60),
        _ => objective.Wave == EnemyWave.Reserve ? Utils.Lines.Text("career_sortie.shoot_down_the_reserve") : Utils.Lines.Text("career_sortie.shoot_down_the_enemy"),
    };

    /// <summary>What <paramref name="bonus"/> asks, in the board's, the HUD's and the debrief's words.</summary>
    public static string Bonus(BonusObjective bonus) => bonus.Kind switch
    {
        BonusKind.NoTransportLost => Utils.Lines.Text("career_sortie.no_gasbag_lost"),
        BonusKind.UnderTime => Utils.Lines.Format("career_sortie.finish_under", bonus.Seconds / 60, bonus.Seconds % 60),
        BonusKind.CaptureInsteadOfDestroy => Utils.Lines.Text("career_sortie.capture_instead_of_destroy"),
        BonusKind.WeaponKill => bonus.Weapon == BonusWeapon.Guns ? Utils.Lines.Text("career_sortie.a_kill_with_guns") : Utils.Lines.Text("career_sortie.a_kill_with_rockets"),
        _ => Utils.Lines.Format("career_sortie.a_gun_hit_rate", CareerTunes.Default.Contracts.DuelHitRate * 100),
    };

    /// <summary>A race's finishing place: 1 reads "1st".</summary>
    internal static string Ordinal(int place) => place switch
    {
        1 => Utils.Lines.Text("career_sortie.place_1"),
        2 => Utils.Lines.Text("career_sortie.place_2"),
        3 => Utils.Lines.Text("career_sortie.place_3"),
        _ => Utils.Lines.Format("career_sortie.place_n", place),
    };

    /// <summary><paramref name="seconds"/> as minutes and seconds, rounded down: 247.9 reads "4:07".</summary>
    internal static string Clock(float seconds) => Inv($"{(int)seconds / 60}:{(int)seconds % 60:00}");

    // Degrees clockwise from north, which is world -Z: the compass tape's convention.
    private static float Bearing(Vector3 to) =>
        Mathf.PosMod(Mathf.RadToDeg(MathF.Atan2(to.X, -to.Z)), 360f);

    private static string CompassPoint(float bearing) =>
        CompassPoints[(int)MathF.Round(bearing / 45f) % CompassPoints.Length];

    // A prefab id as a counted noun: "supply_dump" twice reads "2 supply dumps".
    private static string Noun(string prefab, int count)
    {
        string name = prefab.Replace('_', ' ');
        string plural = count == 1 ? name : name.EndsWith('y') ? name[..^1] + "ies" : name + "s";
        return Inv($"{count} {plural}");
    }

    // The set piece's works a strike destroys or a ground defence keeps, null for a job about none.
    private static string? Works(MissionSpec spec) => spec.Job is not (JobType.Strike or JobType.GroundDefence) ? null : spec.Place switch
    {
        "dam" => Utils.Lines.Text("career_sortie.works_dam"),
        "harbour" => Utils.Lines.Text("career_sortie.works_harbour"),
        "fort" => Utils.Lines.Text("career_sortie.works_fort"),
        _ => null,
    };

    // A set piece as a sentence names it.
    private static string Place(string place) => place switch
    {
        "dam" => Utils.Lines.Text("career_sortie.place_dam"),
        "harbour" => Utils.Lines.Text("career_sortie.place_harbour"),
        "fort" => Utils.Lines.Text("career_sortie.place_fort"),
        "mission" => Utils.Lines.Text("career_sortie.place_mission"),
        "temple" => Utils.Lines.Text("career_sortie.place_temple"),
        "grain_town" => Utils.Lines.Text("career_sortie.place_grain_town"),
        _ => Utils.Lines.Text("career_sortie.place_ironworks"),
    };

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // A train's run in kilometres and minutes at its speed, empty with no run.
    private static string RunKm(MissionSpec spec) => spec.Train is { } run
        ? Utils.Lines.Format("career_sortie.train_run", MathF.Abs(run.To - run.From) / 1000f, MathF.Abs(run.To - run.From) / Train.Speed / 60f)
        : "";
}
