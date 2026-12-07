using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// The Instant Action Table of Contents presets (<see cref="Mech3.InstantAction.Presets"/>) as unique contracts. From
/// <see cref="CareerTunes.UniqueFameThreshold"/> fame, each original port's board offers its world's presets one at a time.
/// Each is offered until taken, and taken once. An offer's seed is on <see cref="Stream"/>, keyed by the
/// preset, so no board draw moves. The preset's type picks the job (<see cref="JobOf"/>) and its waves are the enemies
/// (<see cref="Fly"/>). A stunt preset is an <see cref="JobType.Exhibition"/> over the world's danger zones (<see cref="WithZones"/>).
/// </summary>
public static class UniqueContracts
{
    /// <summary>The dice stream a unique offer's seed is drawn on, keyed by its preset's index.</summary>
    public const string Stream = "board-unique";

    /// <summary>A unique offer's id is this less its preset's index: below every neighbour offer's, and fixed per preset.</summary>
    public const int IdBase = -100_000;

    /// <summary>The job a <paramref name="preset"/> flies: an ace duel, a squadron's patrol, a zeppelin assault or a stunt exhibition.</summary>
    public static JobType JobOf(InstantActionPreset preset) => (preset ?? throw new ArgumentNullException(nameof(preset))).MissionType switch
    {
        "dogfight_ace" => JobType.Duel,
        "zeppelin_run" => JobType.ZeppelinAssault,
        "stunt_flying" => JobType.Exhibition,
        _ => JobType.Patrol,
    };

    /// <summary>The preset of index <paramref name="preset"/>, null for none or an index off the table, as a save or a guest may send.</summary>
    public static InstantActionPreset? PresetOf(int? preset) =>
        preset is { } index && index >= 0 && index < Mech3.InstantAction.Presets.Count ? Mech3.InstantAction.Presets[index] : null;

    /// <summary><paramref name="contract"/>'s preset, null for a contract that is no unique one.</summary>
    public static InstantActionPreset? PresetOf(Contract contract) => PresetOf((contract ?? throw new ArgumentNullException(nameof(contract))).Preset);

    /// <summary>The factions <paramref name="preset"/>'s waves fly for, each once and in wave order; the player's own militia is none.</summary>
    public static IReadOnlyList<string> TargetsOf(InstantActionPreset preset) =>
        (preset ?? throw new ArgumentNullException(nameof(preset))).Waves.Select(w => FactionOf(w.Militia)).OfType<string>().Distinct().ToList();

    /// <summary>The preset <paramref name="port"/>'s board offers a gang of <paramref name="fame"/>: the first of its world not in
    /// <paramref name="taken"/>. Null under the fame line, at a generated world's port, and once its world's are all taken.</summary>
    public static int? OfferAt(Port port, int fame, IReadOnlyCollection<int>? taken, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(tunes);
        if (port.Biome != null || fame < tunes.UniqueFameThreshold)
        {
            return null;
        }

        var presets = Mech3.InstantAction.Presets;
        return Enumerable.Range(0, presets.Count).Where(i => presets[i].Environment == port.World && taken?.Contains(i) != true).Select(i => (int?)i).FirstOrDefault();
    }

    /// <summary>Preset <paramref name="index"/>'s contract on <paramref name="port"/>'s board on <paramref name="day"/>. Its threat is
    /// <see cref="ThreatOf"/>; its fee the middle of that band times the job's factor and <see cref="CareerTunes.UniqueFeeFactor"/>.
    /// The target is the first wave's faction; an exhibition is a studio's corporate hire.</summary>
    public static Contract Offer(int index, Port port, ulong careerSeed, int day, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(tunes);
        var preset = PresetOf(index)!;
        var job = JobOf(preset);
        int threat = ThreatOf(preset, tunes);
        var band = tunes.FeeBand(threat);
        int fee = (int)Math.Round((band.Min + band.Max) / 2.0 / 100 * tunes.FeeFactor(job) * tunes.UniqueFeeFactor * tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;
        return new Contract(IdBase - index, job, job == JobType.Exhibition ? EmployerKind.Corporation : EmployerKind.Militia, threat, fee, day, day + tunes.MaxExpiryDays,
            CareerDice.For(careerSeed, Stream, index).Next(0), port.World, TargetFaction: preset.Waves.Length > 0 ? FactionOf(preset.Waves[0].Militia) : null, Preset: index);
    }

    /// <summary><paramref name="preset"/>'s threat: its waves' value (a zeppelin's hull with it) over <see cref="CareerTunes.BudgetPerSkull"/>,
    /// rounded up into one to five skulls. An ace's duel, which names no wave, is five.</summary>
    public static int ThreatOf(InstantActionPreset preset, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(tunes);
        if (preset.Waves.Length == 0)
        {
            return 5;
        }

        int value = ScenarioMission.Flights(ScenarioOf(preset), tunes).Sum(f => f.Value) + (JobOf(preset) == JobType.ZeppelinAssault ? tunes.ZeppelinHullValue : 0);
        return Math.Clamp((int)Math.Ceiling((double)value / tunes.BudgetPerSkull), 1, 5);
    }

    /// <summary>The career faction flying <paramref name="militia"/>'s livery, null for the player's own.</summary>
    public static string? FactionOf(string militia) => Factions.Shipped.All.FirstOrDefault(f => f.Livery == militia)?.Id;

    /// <summary><paramref name="spec"/>, generated for <paramref name="contract"/>'s job, flying its preset's scenario (<see cref="ScenarioOf"/>,
    /// <see cref="ScenarioMission.Fly"/>). A contract of no preset, and an ace's duel, which names no wave, keep the spec as generated.</summary>
    public static MissionSpec Fly(MissionSpec spec, Contract contract, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(contract);
        return PresetOf(contract) is { } preset ? ScenarioMission.Fly(spec, ScenarioOf(preset), tunes) : spec;
    }

    /// <summary><paramref name="spec"/>, an exhibition, with the studio's two camera autogyros (<see cref="MissionGenerator.WithCameraPlane"/>),
    /// one either side of the flight's start. Every other job is returned as it is.</summary>
    public static MissionSpec WithCameras(MissionSpec spec, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Job != JobType.Exhibition ? spec
            : MissionGenerator.WithCameraPlane(MissionGenerator.WithCameraPlane(spec, tunes, 200f), tunes, -200f);
    }

    /// <summary><paramref name="spec"/>, an exhibition, flying <paramref name="zones"/> in order: each a waypoint and a primary. The
    /// danger zones stand in the world's mesh, so only the launch can place them. Every other job, or no zones, keeps its spec.</summary>
    public static MissionSpec WithZones(MissionSpec spec, IReadOnlyList<Vector3> zones)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(zones);
        return spec.Job != JobType.Exhibition || zones.Count == 0 ? spec : spec with
        {
            Waypoints = zones.ToList(),
            Objectives = Enumerable.Range(0, zones.Count).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k)).ToList(),
        };
    }

    /// <summary><paramref name="preset"/> as a scenario as the career flies it: its chapter's world, placed by the generator, the job
    /// <see cref="JobOf"/>. Each wave is a flight of its own wave number at <see cref="SkillOf"/>'s tier. The duel's ace and the
    /// assault's hull are the generator's. Every seat is the player's pick, the wingman seats capped at <see cref="MissionGenerator.MaxWingmen"/>.
    /// The preset's own planes are dropped, since the career flies none of them. <see cref="Fly"/> and <see cref="ThreatOf"/> read the preset through it.</summary>
    public static Scenario ScenarioOf(InstantActionPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var job = JobOf(preset);
        var flights = preset.Waves.Select((w, k) => new ScenarioFlight(w.Aircraft, w.Count, w.Militia, k + 1, SkillOf(w.Skill), null)).ToList();
        return new Scenario(preset.Name, preset.Environment, null, job, string.Empty, ScenarioPlacement.Generated, null,
            new string?[Math.Min(preset.NumWingmen, MissionGenerator.MaxWingmen)], Array.Empty<ScenarioMarker>(), flights, ReserveTrigger.HalfFirstWaveDown, null,
            job == JobType.ZeppelinAssault ? new ScenarioZeppelin(null, null) : null, Array.Empty<ScenarioFlight>(), null, null);
    }

    /// <summary>The setup screen's three skills on the career's four tiers.</summary>
    internal static SkillTier SkillOf(string skill) => skill switch
    {
        "novice" => SkillTier.Rookie,
        "ace" => SkillTier.Ace,
        _ => SkillTier.Veteran,
    };
}
