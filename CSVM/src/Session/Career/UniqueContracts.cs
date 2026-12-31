using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// The Instant Action Table of Contents presets (<see cref="Mech3.InstantAction.Presets"/>) as unique contracts. From
/// <see cref="ContractTunes.UniqueFameThreshold"/> fame, each original port's board offers its world's presets one at a time.
/// Each is offered until taken, and taken once, its seed on <see cref="Stream"/> keyed by the
/// preset, so no board draw moves. The preset's type picks the job (<see cref="JobOf"/>) and its waves are the enemies
/// (<see cref="Fly"/>). A stunt preset is an <see cref="JobType.Exhibition"/> over the world's danger zones (<see cref="WithZones"/>).
/// With no preset left, the board draws one of the world's scenarios on some days (<see cref="ScenarioAt"/>), paid by the career, never the file.
/// </summary>
public static class UniqueContracts
{
    /// <summary>The dice stream a unique offer's seed is drawn on, keyed by its preset's index.</summary>
    public const string Stream = "board-unique";

    /// <summary>A unique offer's id is this less its preset's index: below every neighbour offer's, and fixed per preset.</summary>
    public const int IdBase = -100_000;

    /// <summary>The dice stream a scenario offer's seed is drawn on, keyed by <see cref="KeyOf"/> its id.</summary>
    public const string ScenarioStream = "board-scenario";

    /// <summary>A scenario offer's id is this less <see cref="KeyOf"/> its id: below every rescue's, and fixed per scenario.</summary>
    public const int ScenarioIdBase = -2_000_000;

    /// <summary>The dice stream deciding whether a board's empty unique place draws a scenario, and which, keyed by the day.</summary>
    public const string ScenarioRollStream = "board-scenario-roll";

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
        if (port.Biome != null || fame < tunes.Contracts.UniqueFameThreshold)
        {
            return null;
        }

        var presets = Mech3.InstantAction.Presets;
        return Enumerable.Range(0, presets.Count).Where(i => presets[i].Environment == port.World && taken?.Contains(i) != true).Select(i => (int?)i).FirstOrDefault();
    }

    /// <summary>The scenarios <paramref name="port"/>'s board may offer a gang of <paramref name="fame"/>, in <see cref="ScenarioLibrary.Current"/>'s
    /// order. Each flies the port's world, and neither its id nor its hash is in <paramref name="taken"/>.
    /// A chapter's scenario is its original port's, a biome's the port of that biome. A job the port's world cannot fly is not
    /// admitted (<see cref="CareerSorties.CanFly"/>, an exhibition aside). None under the fame line.</summary>
    public static IReadOnlyList<LoadedScenario> ScenariosAt(Port port, int fame, IReadOnlyCollection<string>? taken, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(tunes);
        return fame < tunes.Contracts.UniqueFameThreshold ? Array.Empty<LoadedScenario>() : ScenarioLibrary.Current.Scenarios.Where(s =>
            s.Scenario.Map == (port.Biome ?? port.World) && (CareerSorties.CanFly(port.World, s.Scenario.Job) || s.Scenario.Job == JobType.Exhibition)
            && taken?.Contains(s.Id, StringComparer.OrdinalIgnoreCase) != true && taken?.Contains(s.Hash) != true).ToList();
    }

    /// <summary>The scenario <paramref name="port"/>'s board draws on <paramref name="day"/>, on <see cref="ScenarioRollStream"/> under its
    /// <paramref name="boardSeed"/>. It draws one at <see cref="ContractTunes.ScenarioOfferChance"/>, each of <see cref="ScenariosAt"/> as likely.</summary>
    public static LoadedScenario? ScenarioAt(Port port, int fame, IReadOnlyCollection<string>? taken, ulong boardSeed, int day, CareerTunes tunes)
    {
        var admitted = ScenariosAt(port, fame, taken, tunes);
        var dice = CareerDice.For(boardSeed, ScenarioRollStream, day);
        return admitted.Count == 0 || dice.Unit(0) >= tunes.Contracts.ScenarioOfferChance ? null : admitted[dice.Range(1, 0, admitted.Count - 1)];
    }

    /// <summary>Preset <paramref name="index"/>'s contract on <paramref name="port"/>'s board on <paramref name="day"/>. Its threat is
    /// <see cref="ThreatOf(InstantActionPreset, CareerTunes)"/>; its fee the middle of that band times the job's factor and
    /// <see cref="ContractTunes.UniqueFeeFactor"/>. The target is the first wave's faction; an exhibition is a studio's corporate hire.</summary>
    public static Contract Offer(int index, Port port, ulong careerSeed, int day, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(tunes);
        var preset = PresetOf(index)!;
        return Unique(IdBase - index, JobOf(preset), ThreatOf(preset, tunes), CareerDice.For(careerSeed, Stream, index).Next(0), port, day, tunes,
            preset.Waves.Length > 0 ? FactionOf(preset.Waves[0].Militia) : null) with
        { Preset = index };
    }

    /// <summary><paramref name="loaded"/>'s contract, priced as a preset's from <see cref="ThreatOf(Scenario, CareerTunes)"/>. It
    /// carries the scenario's id and hash (<see cref="ScenarioOf(Contract)"/>); a biome's flies its world at the scenario's seed.</summary>
    public static Contract Offer(LoadedScenario loaded, Port port, ulong careerSeed, int day, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(port);
        ArgumentNullException.ThrowIfNull(tunes);
        var scenario = loaded.Scenario;
        int key = KeyOf(loaded.Id);
        string? militia = scenario.Enemies.OrderBy(f => f.Wave).FirstOrDefault()?.Militia;
        return Unique(ScenarioIdBase - key, scenario.Job, ThreatOf(scenario, tunes), CareerDice.For(careerSeed, ScenarioStream, key).Next(0), port, day, tunes,
            militia != null ? FactionOf(militia) : null) with
        {
            Scenario = loaded.Id,
            ScenarioHash = loaded.Hash,
            Generated = port.Biome != null ? new GeneratedStage(scenario.Map, scenario.Seed ?? 0, false) : null,
        };
    }

    /// <summary>The scenario <paramref name="contract"/> was offered for, null for none or when the library no longer holds that
    /// file unchanged (its hash). A scenario edited or removed after its offer never flies under the offer's pay.</summary>
    public static Scenario? ScenarioOf(Contract contract) =>
        ScenarioOf((contract ?? throw new ArgumentNullException(nameof(contract))).Scenario, contract.ScenarioHash);

    /// <summary>The library's scenario <paramref name="id"/> while its file still has <paramref name="hash"/>, else null.</summary>
    public static Scenario? ScenarioOf(string? id, string? hash) =>
        id != null && ScenarioLibrary.Current.Find(id) is { } held && held.Hash == hash ? held.Scenario : null;

    /// <summary>A unique contract's name as the board heads it: its preset's or scenario's, else the scenario's id, null for none.</summary>
    public static string? NameOf(Contract contract) =>
        PresetOf(contract)?.Name ?? (contract.Scenario is { } id ? ScenarioLibrary.Current.Find(id)?.Scenario.Name ?? id : null);

    /// <summary>A scenario id's key on <see cref="ScenarioStream"/> and under <see cref="ScenarioIdBase"/>, the same in every build and
    /// case. Two ids may share one; only one unique offer stands on a board at a time.</summary>
    public static int KeyOf(string id) =>
        (int)(BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes((id ?? throw new ArgumentNullException(nameof(id))).ToLowerInvariant()))) % 1_000_000);

    /// <summary><paramref name="preset"/>'s threat, its scenario's (<see cref="ScenarioOf(InstantActionPreset)"/>).</summary>
    public static int ThreatOf(InstantActionPreset preset, CareerTunes tunes) => ThreatOf(ScenarioOf(preset), tunes);

    /// <summary><paramref name="scenario"/>'s threat: its enemy flights' value (a zeppelin assault's hull with it) over
    /// <see cref="ContractTunes.BudgetPerSkull"/>, rounded up into one to five skulls. A weak one pays the one-skull floor. Allied
    /// flights do not lower it. One with no enemy flight flies the generator's opposition, an ace's duel, and is five.</summary>
    public static int ThreatOf(Scenario scenario, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(tunes);
        if (scenario.Enemies.Count == 0)
        {
            return 5;
        }

        int value = ScenarioMission.Flights(scenario, tunes).Sum(f => f.Value) + (scenario.Job == JobType.ZeppelinAssault ? tunes.Contracts.ZeppelinHullValue : 0);
        return Math.Clamp((int)Math.Ceiling((double)value / tunes.Contracts.BudgetPerSkull), 1, 5);
    }

    /// <summary>The career faction flying <paramref name="militia"/>'s livery, null for the player's own.</summary>
    public static string? FactionOf(string militia) => Factions.Shipped.All.FirstOrDefault(f => f.Livery == militia)?.Id;

    /// <summary><paramref name="spec"/>, generated for <paramref name="contract"/>'s job, flying its preset's scenario (<see cref="ScenarioOf(InstantActionPreset)"/>,
    /// <see cref="ScenarioMission.Fly"/>) or its own (<see cref="ScenarioOf(Contract)"/>). Any other contract, an ace's duel, which names no wave,
    /// and a scenario edited or removed since its offer keep the spec as generated.</summary>
    public static MissionSpec Fly(MissionSpec spec, Contract contract, CareerTunes tunes, SiteCatalogue? catalogue = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(contract);
        return PresetOf(contract) is { } preset ? ScenarioMission.Fly(spec, ScenarioOf(preset), tunes)
            : ScenarioOf(contract) is { } scenario ? ScenarioMission.Fly(spec, scenario, tunes, catalogue) : spec;
    }

    /// <summary><paramref name="spec"/>, an exhibition, with the studio's two camera autogyros (<see cref="MissionGenerator.WithCameraPlane"/>),
    /// one either side of the flight's start. Every other job is returned as it is.</summary>
    public static MissionSpec WithCameras(MissionSpec spec, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Job != JobType.Exhibition ? spec
            : MissionGenerator.WithCameraPlane(MissionGenerator.WithCameraPlane(spec, tunes, 200f), tunes, -200f);
    }

    /// <summary><paramref name="spec"/>, an exhibition, flying <paramref name="zones"/> in any order: each a waypoint, all of them one primary. The
    /// danger zones stand in the world's mesh, so the caller reads them there. Every other job, or no zones, keeps its spec.</summary>
    public static MissionSpec WithZones(MissionSpec spec, IReadOnlyList<Vector3> zones)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(zones);
        return spec.Job != JobType.Exhibition || zones.Count == 0 ? spec : spec with
        {
            Waypoints = zones.ToList(),
            Objectives = new[] { new MissionObjective(ObjectiveKind.FlyZones, true) },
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
        var flights = preset.Waves.Select((w, k) => new ScenarioFlight(w.Aircraft, w.Count, w.Militia, k + 1, SkillOf(w.Skill), null, Ring: 0)).ToList();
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

    // The fee is the middle of the threat's band times the job's factor and UniqueFeeFactor. An exhibition is a studio's corporate hire.
    private static Contract Unique(int id, JobType job, int threat, ulong seed, Port port, int day, CareerTunes tunes, string? target)
    {
        var band = tunes.Contracts.FeeBand(threat);
        int fee = (int)Math.Round((band.Min + band.Max) / 2.0 / 100 * tunes.Contracts.FeeFactor(job) * tunes.Contracts.UniqueFeeFactor * tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;
        return new Contract(id, job, job == JobType.Exhibition ? EmployerKind.Corporation : EmployerKind.Militia, threat, fee, day, day + tunes.Contracts.MaxExpiryDays,
            seed, port.World, TargetFaction: target);
    }
}
