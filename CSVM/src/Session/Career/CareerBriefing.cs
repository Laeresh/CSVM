using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    private static readonly string[] CompassPoints =
        { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

    // The enemy hulls, as chapter world/node, whose record engines carry no damage pool on that world, so none of them can die.
    // The briefing is written before the world is built, so it cannot read ZeppelinRuntime.PooledEngines; career-raid-engines
    // pins this table against it on every world.
    private static readonly HashSet<string> EngineFreeHulls = new(StringComparer.OrdinalIgnoreCase) { "C2/cargozep2", "C5/cargozep3" };

    /// <summary>Whether <paramref name="spec"/>'s enemy hull has an engine that can die, so its briefing names an engine goal.
    /// True with no enemy hull, and with no chapter world (a generated stage or a hand-built spec).</summary>
    public static bool EngineGoal(MissionSpec spec) =>
        spec.EnemyZeppelin is not { } hull || spec.ChapterWorld is not { } world || !EngineFreeHulls.Contains(world + "/" + hull.Node);

    /// <summary>The briefing, one sentence a line.</summary>
    public static IReadOnlyList<string> Lines(MissionSpec spec)
    {
        var to = spec.Centre - spec.PlayerStart;
        float bearing = Bearing(to);
        float km = new Vector2(to.X, to.Z).Length() / 1000f;
        int first = spec.Enemies.Count(e => e.Wave == EnemyWave.Initial);
        int reserve = spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve && e.Stage == 0);
        var tunes = CareerTunes.Default;
        string ace = spec.Ace is { } rolled
            ? Inv($"The ace {rolled.Name} flies a {Mech3.InstantAction.Airframes[rolled.Airframe].Name} in {rolled.Militia} paint")
            : spec.Event == EventSortieKind.PilotDuel ? "Your own pilot flies their own plane" : "The ace";
        var lines = new List<string>
        {
            spec.Job switch
            {
                JobType.Defence => spec.OnTheWay switch
                {
                    DefenceKind.Crossing => Inv($"Ambush, threat {spec.Threat} of 5: raiders jump the flight over the open sea."),
                    DefenceKind.Overland => Inv($"Ambush, threat {spec.Threat} of 5: raiders jump the flight over open country."),
                    _ => Inv($"Base defence, threat {spec.Threat} of 5: raiders are closing in on the zeppelin."),
                },
                JobType.Duel => Inv($"Duel, threat {spec.Threat} of 5: one plane each, guns only."),
                JobType.ClientDefence => Inv($"Client defence, threat {spec.Threat} of 5: raiders are closing in on the client's {spec.Client?.Node ?? "zeppelin"}. Lose it and the fee is lost."),
                JobType.ZeppelinAssault => Inv($"Zeppelin assault, threat {spec.Threat} of 5: bring down the {spec.EnemyZeppelin?.Node ?? "zeppelin"}. Only torpedoes reach its gas bags; its engines take any gun."),
                JobType.CargoRaid => Inv($"Cargo raid, threat {spec.Threat} of 5: the {spec.EnemyZeppelin?.Node ?? "zeppelin"} carries cargo. {(EngineGoal(spec) ? "Kill its engines, or its escort and half its engines," : "Shoot down its escort")} until it strikes, then board it from astern. Bring it down and the cargo is lost."),
                JobType.Escort => Inv($"Escort, threat {spec.Threat} of 5: raiders are after the client's {spec.Client?.Node ?? "zeppelin"} on its route. Lose it and the fee is lost."),
                JobType.GroundDefence => Inv($"Ground defence, threat {spec.Threat} of 5: raiders are coming for the client's site. Lose more than half its buildings and the fee is lost."),
                JobType.Recon => Inv($"Recon, threat {spec.Threat} of 5: {spec.Waypoints.Count} checkpoints, each passed within {tunes.CheckpointRadius:0} m and under {tunes.CheckpointCeiling:0} m over its ground."),
                JobType.Smuggling => Inv($"Smuggling run, threat {spec.Threat} of 5: {spec.Waypoints.Count} checkpoints to the drop inside {Clock(MissionGenerator.SmuggleClock(spec, tunes))}, under {tunes.SmuggleCeiling:0} m over the ground the whole way."),
                JobType.Exhibition => Inv($"Exhibition, threat {spec.Threat} of 5: fly the danger zones in any order for the studio's cameras."),
                JobType.Rescue => Inv($"Rescue, threat {spec.Threat} of 5: a pilot is down at waypoint 1. A pickup lands there once you arrive, waits {tunes.RescueWaitSeconds:0} seconds and leaves. Lose it and the rescue is lost."),
                JobType.TrainDefence => Inv($"Train defence, threat {spec.Threat} of 5: raiders are after the client's train on its run{RunKm(spec)}. Lose the locomotive and the fee is lost."),
                JobType.TrainAttack => Inv($"Train attack, threat {spec.Threat} of 5: stop the enemy train on its run{RunKm(spec)}. Kill its locomotive before it gets through; two gun cars guard it."),
                _ => Inv($"{spec.Job} contract, threat {spec.Threat} of 5."),
            },
            spec.Job == JobType.Duel
                ? Inv($"{ace} and waits {2f * km:0.0} km ahead, head-on at your altitude.")
                : Inv($"The area lies {km:0.0} km {CompassPoint(bearing)} of your start, bearing {bearing:000}."),
            spec.Job switch
            {
                JobType.Patrol => Inv($"{first} enemy aircraft on the patrol route."),
                JobType.Defence or JobType.ClientDefence or JobType.Escort or JobType.GroundDefence or JobType.Rescue or JobType.TrainDefence => Inv($"{first} raiders in the first wave."),
                JobType.Bounty => first > 1 ? Inv($"{ace}, with {first - 1} escort on the patrol route.") : Inv($"{ace}, alone on the patrol route."),
                JobType.Duel => "Your wingmen stay aboard and your rockets on their racks.",
                JobType.ZeppelinAssault => Inv($"It flies with {first} enemy aircraft as escort, and its broadside opens once you close in."),
                JobType.CargoRaid => Inv($"It flies its route with {first} enemy aircraft as escort."),
                JobType.TrainAttack => Inv($"It runs with {first} enemy aircraft as escort."),
                JobType.Recon => Inv($"{first} enemy aircraft wait off the checkpoints."),
                JobType.Smuggling => Inv($"Over {tunes.SmuggleGrace:0} seconds above the ceiling raises an alert, each cutting the pay by {tunes.SmuggleAlertCut * 100:0} %."),
                JobType.Exhibition => Inv($"{first} enemy aircraft are out to spoil the show."),
                _ => Inv($"{first} enemy aircraft defending the targets."),
            },
        };
        if (reserve > 0)
        {
            lines.Add(spec.ReserveTrigger switch
            {
                ReserveTrigger.TimeElapsed => Inv($"A reserve of {reserve} aircraft comes in {spec.ReserveDelaySeconds} seconds after the start, or as soon as the first wave is down."),
                ReserveTrigger.HalfFirstWaveDown => Inv($"A second wave of {reserve} raiders comes in once half the first is down."),
                ReserveTrigger.Alert => Inv($"A patrol of {reserve} aircraft hunts you from the first alert."),
                _ => Inv($"A reserve of {reserve} aircraft comes in once the first target is destroyed."),
            });
        }

        var targets = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
            .GroupBy(t => t.Prefab)
            .Select(g => Noun(g.Key, g.Count()))
            .ToList();
        int flak = spec.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab);
        if (targets.Count > 0 && spec.Job == JobType.GroundDefence)
        {
            lines.Add(flak > 0
                ? Inv($"The client's site: {string.Join(", ", targets)}, with {Noun(MissionGenerator.FlakPrefab, flak)} of its own.")
                : Inv($"The client's site: {string.Join(", ", targets)}."));
        }
        else if (targets.Count > 0)
        {
            lines.Add(flak > 0
                ? Inv($"Targets: {string.Join(", ", targets)}, guarded by {Noun(MissionGenerator.FlakPrefab, flak)}.")
                : Inv($"Targets: {string.Join(", ", targets)}."));
        }

        // B16: what the event sortie adds to its job.
        if (spec.Event is { } kind and not (EventSortieKind.MerchantDefence or EventSortieKind.MerchantRaid))
        {
            lines.Insert(1, kind switch
            {
                EventSortieKind.PilotDuel => "A quarrel in the gang, settled in the air at the first down.",
                EventSortieKind.Mutiny => Inv($"The deserters are making off with {first} of the gang's planes. Down them before {(int)CareerTunes.Default.DeserterEscapeSeconds / 60} minutes are out, or they are gone."),
                EventSortieKind.CameraPlane => "The studio's camera plane flies with you; bring it through to a met primary for the studio's bonus.",
                _ => "Bounty hunters are circling the mooring.",
            });
        }

        // A unique contract names its preset and each wave as the preset sets it up.
        if (UniqueContracts.PresetOf(spec.Preset) is { } preset)
        {
            lines.Insert(1, Inv($"Unique: {preset.Name}."));
            lines.InsertRange(2, preset.Waves.Select((w, k) => Inv($"Wave {k + 1}: {w.Count} {w.Militia} {w.Aircraft}, {w.Skill}.")));
            if (spec.Job == JobType.Exhibition && spec.Waypoints.Count > 0)
            {
                lines.Add(Inv($"Zones: {spec.Waypoints.Count}."));
            }
        }

        // An authored scenario's name, then its author's briefing a line each, as written.
        if (spec.Scenario is { } scenario)
        {
            lines.InsertRange(1, scenario.Briefing.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Prepend(scenario.Name));
        }

        lines.AddRange(spec.Objectives.Select(o => $"{(o.Primary ? "Primary" : "Secondary")}: {Objective(o)}."));
        return lines;
    }

    /// <summary>A <paramref name="job"/>'s name as a board heads it.</summary>
    public static string Title(JobType job) => job switch
    {
        JobType.Defence => "Base defence",
        JobType.ClientDefence => "Client defence",
        JobType.ZeppelinAssault => "Zeppelin assault",
        JobType.CargoRaid => "Cargo raid",
        JobType.GroundDefence => "Ground defence",
        JobType.Smuggling => "Smuggling run",
        JobType.AirRace => "Air race",
        JobType.Rescue => "Rescue",
        JobType.TrainDefence => "Train defence",
        JobType.TrainAttack => "Train attack",
        _ => job.ToString(),
    };

    /// <summary>An air race <paramref name="contract"/>'s briefing: its course and window, then its rivals, then the purse table.</summary>
    public static IReadOnlyList<string> RaceLines(Contract contract, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(tunes);
        string course = CareerSorties.RaceCourse(contract)?.Replace('_', ' ') ?? "no course";
        var purses = tunes.AirRacePurses.Select((p, i) => Inv($"{Flight.Modes.StuntRace.Ordinal(i + 1)} {p:0.#}x"));
        return new[]
        {
            Inv($"Air race, threat {contract.Threat} of 5: {course}, best run in {tunes.AirRaceMinutes} minutes."),
            Inv($"{tunes.AirRaceRivals} rivals."),
            "Purse: " + string.Join(", ", purses) + " the stake.",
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
        ObjectiveKind.DestroyTargets when objective.Site >= 0 => Inv($"destroy every ground target at site {objective.Site + 1}"),
        ObjectiveKind.DestroyTargets => "destroy every ground target",
        ObjectiveKind.DestroyAce => "shoot down the ace",
        ObjectiveKind.DestroyCannons => "destroy the zeppelin's cannons",
        ObjectiveKind.DestroyZeppelin => "bring the hull down or capture it",
        ObjectiveKind.CaptureCargo => "board the transport once it strikes and take its cargo",
        ObjectiveKind.ReachWaypoint when objective.Site < 0 => "reach the drop in time",
        ObjectiveKind.ReachWaypoint => Inv($"reach waypoint {objective.Site + 1}"),
        ObjectiveKind.FlyZones => "fly through every danger zone, in any order",
        ObjectiveKind.HookCrate => "hook the loose crate by the supply dump and carry it home",
        ObjectiveKind.LeaveArea => Inv($"fly {CareerTunes.Default.ReconLeave / 1000f:0.#} km clear of the last checkpoint"),
        ObjectiveKind.FinishRace => "finish in a paying place",
        ObjectiveKind.PickUp => "keep the pickup flying until it has the pilot and leaves the area",
        ObjectiveKind.TrainSafe => "keep the client's locomotive running until the train reaches the end of its run or every raider is down",
        ObjectiveKind.StopTrain => "destroy the enemy train's locomotive before the train reaches the end of its run",
        ObjectiveKind.EscortHull => Inv($"keep the client's zeppelin flying for {(int)CareerTunes.Default.EscortSeconds / 60}:{(int)CareerTunes.Default.EscortSeconds % 60:00}, or down every raider"),
        _ => objective.Wave == EnemyWave.Reserve ? "shoot down the reserve fighters" : "shoot down the enemy fighters",
    };

    /// <summary>What <paramref name="bonus"/> asks, in the board's, the HUD's and the debrief's words.</summary>
    public static string Bonus(BonusObjective bonus) => bonus.Kind switch
    {
        BonusKind.NoTransportLost => "no gasbag lost",
        BonusKind.UnderTime => Inv($"finish under {bonus.Seconds / 60}:{bonus.Seconds % 60:00}"),
        BonusKind.CaptureInsteadOfDestroy => "capture instead of destroy",
        BonusKind.WeaponKill => bonus.Weapon == BonusWeapon.Guns ? "a kill with guns" : "a kill with rockets",
        _ => Inv($"a gun hit rate above {CareerTunes.Default.DuelHitRate * 100:0} %"),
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

    private static string Inv(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    // A train's run in kilometres and minutes at its speed, empty with no run.
    private static string RunKm(MissionSpec spec) => spec.Train is { } run
        ? Inv($" of {MathF.Abs(run.To - run.From) / 1000f:0.0} km, about {MathF.Abs(run.To - run.From) / Train.Speed / 60f:0} minutes")
        : "";
}
