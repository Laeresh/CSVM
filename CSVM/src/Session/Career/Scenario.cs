using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.World;

namespace CSVM.Session.Career;

/// <summary>Whether a scenario's markers place its sortie, or the generator places it as it places a contract's.</summary>
public enum ScenarioPlacement
{
    Here,
    Generated,
}

/// <summary>What a scenario marker stands for on its world's ground.</summary>
public enum ScenarioMarkerKind
{
    Start,
    Entry,
    Target,
    Asset,
    Waypoint,
    Checkpoint,
    Drop,
}

/// <summary>A reading of a scenario file: the scenario, or null and every reason it was refused.</summary>
public readonly record struct ScenarioRead(Scenario? Scenario, IReadOnlyList<string> Reasons);

/// <summary>One placed marker: its kind and its world position in metres, Godot axes. A target or asset names its
/// <see cref="SiteCatalogue.TargetIds"/> id, null for the first. A start or entry may carry a compass heading (0 north, -Z; 90 east, +X).
/// It may carry a height in metres over the world's zero, null for the builder's. An entry names the wave it brings in, null for wave 1.</summary>
public sealed record ScenarioMarker(ScenarioMarkerKind Kind, double X, double Z, string? Id = null, int? Heading = null, int? Height = null, int? Wave = null);

/// <summary>A zeppelin in a scenario's air: the class it flies (<see cref="Scenario.ZeppelinTypes"/>), null for the career's pick.
/// It also holds where it starts, null for the generator's place, and the ship's name, null for one drawn from the contract
/// (<see cref="ShipNames.Of"/>).</summary>
public sealed record ScenarioZeppelin(string? Type, (double X, double Z)? At, string? Name = null);

/// <summary>One flight of a scenario, which may name its ace: a count of planes of a stock airframe by its Instant Action name.
/// The militia is who they fly for, null for none, and the wave is 1 to <see cref="Scenario.MaxWave"/>. The pilots rate by a tier or by
/// <see cref="Stats"/>, never both; a rating the vector leaves null is the airframe's own.
/// A hostile flight patrols a <see cref="Ring"/> of that radius (null <see cref="Scenario.DefaultRing"/>, 0 none), or the world net its
/// <see cref="Net"/> names. A plane rings its spawn point, a later wave with no entry marker the centre it flies in to. A patrolling flight engages once the
/// gang comes within <see cref="Engage"/> of its patrol and turns back past <see cref="Leash"/> (null the defaults).</summary>
public sealed record ScenarioFlight(string Plane, int Count, string? Militia, int Wave, SkillTier? Skill, AiSkillVector? Stats, bool Ace = false, string? AceName = null,
    int? Ring = null, string? Net = null, int? Engage = null, int? Leash = null);

/// <summary>A later wave's own trigger, in place of the scenario's <see cref="Scenario.LaterWavesJoinWhen"/>. <see cref="DelaySeconds"/> goes
/// with <see cref="WaveJoinWhen.TimeElapsed"/> alone, and <see cref="AfterWave"/>, the wave counted, with a half- or all-down alone.</summary>
public sealed record ScenarioWave(int Wave, WaveJoinWhen JoinWhen, int? DelaySeconds = null, int? AfterWave = null);

/// <summary>
/// An authored mission as a <c>format: 1</c> scenario file holds it: a chapter's ground or a biome at a seed, and the job.
/// It also holds the briefing, markers, enemy and allied flights, zeppelins and the gang's seats. A null seat plane is the
/// player's pick at the flight check. The reader names each fault of an untrusted file; the writer's output reads back the same. ⚠ Do not add a field that pays,
/// prices or moves standing; the career computes those. Format: docs/formats/scenarios.md.
/// </summary>
public sealed record Scenario(
    string Name,
    string Map,
    int? Seed,
    JobType Job,
    string Briefing,
    ScenarioPlacement Placement,
    string? CaptainPlane,
    IReadOnlyList<string?> WingmanSeats,
    IReadOnlyList<ScenarioMarker> Markers,
    IReadOnlyList<ScenarioFlight> Enemies,
    ReserveTrigger LaterWavesJoinWhen,
    int? DelaySeconds,
    ScenarioZeppelin? EnemyZeppelin,
    IReadOnlyList<ScenarioFlight> Allies,
    ScenarioZeppelin? AllyZeppelin,
    ScenarioZeppelin? GangZeppelin,
    IReadOnlyList<ScenarioWave>? Waves = null,
    BiomeProfile.SkyTime Time = BiomeProfile.SkyTime.Day,
    BiomeProfile.WeatherKind? Weather = null)
{
    /// <summary>The file format this build reads and writes.</summary>
    public const int Format = 1;

    /// <summary>The longest name, briefing and ace name, in UTF-16 units.</summary>
    public const int MaxName = 80, MaxBriefing = 4000, MaxAceName = 60;

    /// <summary>The most markers, and the most flights a side.</summary>
    public const int MaxMarkers = 64, MaxFlights = 32;

    /// <summary>The most planes in a flight, and the last wave.</summary>
    public const int MaxCount = 8, MaxWave = 20;

    /// <summary>The longest <see cref="DelaySeconds"/>, and the furthest a position lies from the origin on either axis, in metres.</summary>
    public const int MaxDelaySeconds = 3600, MaxCoordinate = 100_000;

    /// <summary>The most faults a refused file reports, then one line counting the rest.</summary>
    public const int MaxReasons = 20;

    /// <summary>The lowest and highest a start or entry marker's height may be, in metres over the world's zero.</summary>
    public const int MinHeight = 50, MaxHeight = 5000;

    /// <summary>A hostile flight's patrol ring radius when the file sets none (the defender ring's), and the least and most one may set, in metres.</summary>
    public const int DefaultRing = 800, MinRing = 200, MaxRing = 5000;

    /// <summary>A patrolling flight's engage range (the airframe attack range) and leash when unset, and the least and most either may be, in metres.</summary>
    public const int DefaultEngage = 2000, DefaultLeash = 3000, MinReach = 200, MaxReach = 20000;

    /// <summary>The jobs a scenario may fly: every board job but the air race, the rescue and the train jobs.
    /// A train runs only on a listed world (<see cref="TrainWorlds"/>).</summary>
    public static readonly IReadOnlyList<JobType> Jobs = new[]
    {
        JobType.Patrol, JobType.Strike, JobType.GroundDefence, JobType.Defence, JobType.ClientDefence, JobType.Escort,
        JobType.ZeppelinAssault, JobType.CargoRaid, JobType.Bounty, JobType.Duel, JobType.Recon, JobType.Smuggling, JobType.Exhibition,
    };

    // The chapters whose IA1 ships danger zones (docs/formats/missions.md); no generated world has any.
    private static readonly string[] ZoneMaps = { "C1", "C1B", "C2", "C3", "C4", "C5" };

    private static readonly string[] RatingKeys =
        { "dareDevil", "naturalTouch", "sixthSense", "deadEye", "quickDraw", "steadyHand", "stunRecovery", "talker", "constitution" };

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The types a zeppelin may name: the shipped zeppelin classes, by name.</summary>
    public static IReadOnlyList<string> ZeppelinTypes => ZeppelinCatalogue.Shipped.Classes.Keys.Order(StringComparer.Ordinal).ToList();

    /// <summary>The worlds a scenario may name: every chapter, then every generated biome.</summary>
    public static IReadOnlyList<string> Maps => ZbdManifest.Chapters.Select(c => c.Chapter).Concat(BiomeProfile.Known).ToList();

    /// <summary>The sky a generated map flies: its biome's default sky of <see cref="Time"/>, else its day. Null over a chapter and a
    /// biome with no sky of its own. The file stores the time, so a sky added to a time later moves no file.</summary>
    public BiomeProfile.SkyState? Sky => BiomeProfile.Named(Map)?.Sky is { } sky ? sky.Default(Time) ?? sky.Default(BiomeProfile.SkyTime.Day) : null;

    /// <summary>The weather kinds a scenario over <paramref name="map"/> may name: a biome's own, none without a sky of its own.
    /// A chapter offers its fixed set, its authored sky first.</summary>
    public static IReadOnlyList<BiomeProfile.WeatherKind> WeatherKinds(string map) => BiomeProfile.Named(map) is { } biome
        ? (biome.Sky.States.Count > 0 ? biome.Sky.Kinds : Array.Empty<BiomeProfile.WeatherKind>())
        : BiomeProfile.ChapterKinds;

    /// <summary>The weather <paramref name="map"/> flies when a scenario names none: a biome's own sky, a chapter's authored one.</summary>
    public static BiomeProfile.WeatherKind DefaultWeather(string map) =>
        BiomeProfile.Known.Contains(map, StringComparer.Ordinal) ? BiomeProfile.WeatherKind.Light : BiomeProfile.WeatherKind.Authored;

    /// <summary><paramref name="weather"/> as a scenario over <paramref name="map"/> holds it: null for the map's default or a kind
    /// the map does not offer, which then flies the default.</summary>
    public static BiomeProfile.WeatherKind? WeatherOn(string map, BiomeProfile.WeatherKind? weather) =>
        weather is { } kind && kind != DefaultWeather(map) && WeatherKinds(map).Contains(kind) ? kind : null;

    /// <summary>Whether <paramref name="map"/> can fly <paramref name="job"/>: an exhibition needs a world with danger zones.</summary>
    public static bool CanHost(string map, JobType job) => job != JobType.Exhibition || ZoneMaps.Contains(map);

    /// <summary>Whether a sortie of <paramref name="job"/> reads markers of <paramref name="kind"/> (<see cref="ScenarioMission.Placed"/>); the
    /// reader refuses one it does not. Every job reads a start, and every job but the duel an entry.</summary>
    public static bool Reads(JobType job, ScenarioMarkerKind kind) => kind switch
    {
        ScenarioMarkerKind.Start => true,
        ScenarioMarkerKind.Entry => job != JobType.Duel,
        ScenarioMarkerKind.Target => job == JobType.Strike,
        ScenarioMarkerKind.Asset => job == JobType.GroundDefence,
        ScenarioMarkerKind.Waypoint => job == JobType.Patrol,
        ScenarioMarkerKind.Checkpoint => job is JobType.Recon or JobType.Smuggling,
        _ => job == JobType.Smuggling,
    };

    /// <summary>Reads a scenario file. A <c>format</c> other than 1 is the one reason given; otherwise every
    /// fault is named by its path. A key starting with <c>_</c> is prose and skipped; any other unknown key is a fault.
    /// A plane is a stock plane's name or the id of a plane mod in <paramref name="mods"/>, which flies for a militia as its parent does.</summary>
    public static ScenarioRead Read(string json, ModPlanes? mods = null)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json ?? string.Empty);
        }
        catch (JsonException e)
        {
            return Refused($"not JSON: {e.Message}");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Refused("not a scenario: the file is no object");
            }

            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out int f))
            {
                return Refused("format: missing or not a whole number");
            }

            if (f != Format)
            {
                return Refused(f > Format ? $"format {f} is newer than this build" : $"format {f} is unknown");
            }

            var r = new Reader(mods);
            Scenario s;
            try
            {
                s = r.Scenario(root);
            }
            catch (InvalidOperationException e)
            {
                // Valid JSON can still hold text .NET will not read as a string, such as a lone surrogate escape.
                return Refused($"not readable text: {e.Message}");
            }

            // A junk file can hold thousands of faults; the first few say what is wrong.
            return r.Reasons.Count == 0 ? new ScenarioRead(s, Array.Empty<string>())
                : new ScenarioRead(null, r.Reasons.Count <= MaxReasons ? r.Reasons : r.Reasons.Take(MaxReasons).Append($"and {r.Reasons.Count - MaxReasons} more").ToList());
        }
    }

    /// <summary>The scenario as a <c>format: 1</c> file, indented.</summary>
    public string Write()
    {
        var o = new JsonObject
        {
            ["format"] = Format,
            ["name"] = Name,
            ["world"] = Seed is { } seed ? new JsonObject { ["map"] = Map, ["seed"] = seed } : new JsonObject { ["map"] = Map },
            ["job"] = Job.ToString(),
            ["briefing"] = Briefing,
            ["placement"] = Lower(Placement),
            ["gang"] = new JsonObject
            {
                ["captainPlane"] = CaptainPlane,
                ["wingmanSeats"] = new JsonArray(WingmanSeats.Select(p => (JsonNode?)p).ToArray()),
            },
            ["markers"] = new JsonArray(Markers.Select(Marker).ToArray()),
            ["enemies"] = new JsonObject
            {
                ["flights"] = Flights(Enemies),
                ["laterWavesJoinWhen"] = LaterWavesJoinWhen.ToString(),
                ["zeppelin"] = Zeppelin(EnemyZeppelin),
            },
            ["allies"] = new JsonObject { ["flights"] = Flights(Allies), ["zeppelin"] = Zeppelin(AllyZeppelin) },
            ["gangZeppelin"] = Zeppelin(GangZeppelin),
        };
        // Written only off day, so a file without a time round-trips unchanged.
        if (Time != BiomeProfile.SkyTime.Day)
        {
            o["world"]!["time"] = Lower(Time);
        }

        // Written only off the map's default, so a file without a weather round-trips unchanged.
        if (WeatherOn(Map, Weather) is { } weather)
        {
            o["world"]!["weather"] = BiomeProfile.NameOf(weather);
        }

        if (DelaySeconds is { } delay)
        {
            o["enemies"]!["delaySeconds"] = delay;
        }

        // Written only when set, so a file without waves round-trips unchanged.
        if (Waves is { Count: > 0 } waves)
        {
            o["enemies"]!["waves"] = new JsonArray(waves.Select(w =>
            {
                var j = new JsonObject { ["wave"] = w.Wave, ["joinWhen"] = w.JoinWhen.ToString() };
                if (w.DelaySeconds is { } d)
                {
                    j["delaySeconds"] = d;
                }

                if (w.AfterWave is { } a)
                {
                    j["afterWave"] = a;
                }

                return (JsonNode)j;
            }).ToArray());
        }

        return o.ToJsonString(Indented);
    }

    private static ScenarioRead Refused(string reason) => new(null, new[] { reason });

    private static string Lower<T>(T value)
        where T : struct, Enum => value.ToString().ToLowerInvariant();

    private static JsonArray Flights(IReadOnlyList<ScenarioFlight> flights) => new(flights.Select(f =>
    {
        var o = new JsonObject { ["militia"] = f.Militia, ["plane"] = f.Plane, ["count"] = f.Count, ["wave"] = f.Wave };
        if (f.Skill is { } skill)
        {
            o["skill"] = skill.ToString();
        }

        if (f.Stats is { } v)
        {
            var stats = new JsonObject();
            int?[] values = { v.DareDevil, v.NaturalTouch, v.SixthSense, v.DeadEye, v.QuickDraw, v.SteadyHand, v.StunRecovery, v.Talker, v.Constitution };
            for (int i = 0; i < RatingKeys.Length; i++)
            {
                if (values[i] is { } rating)
                {
                    stats[RatingKeys[i]] = rating;
                }
            }

            o["stats"] = stats;
        }

        if (f.Ace)
        {
            o["ace"] = f.AceName is { } name ? JsonValue.Create(name) : JsonValue.Create(true);
        }

        if (f.Ring is { } ring)
        {
            o["ring"] = ring;
        }

        if (f.Net is { } net)
        {
            o["net"] = net;
        }

        if (f.Engage is { } engage)
        {
            o["engage"] = engage;
        }

        if (f.Leash is { } leash)
        {
            o["leash"] = leash;
        }

        return (JsonNode)o;
    }).ToArray());

    private static JsonNode Marker(ScenarioMarker m)
    {
        var o = new JsonObject { ["kind"] = Lower(m.Kind), ["x"] = m.X, ["z"] = m.Z };
        (string Key, JsonNode? Value)[] optional = { ("id", m.Id), ("heading", m.Heading), ("height", m.Height), ("wave", m.Wave) };
        foreach (var (key, value) in optional.Where(p => p.Value != null))
        {
            o[key] = value;
        }

        return o;
    }

    private static JsonObject? Zeppelin(ScenarioZeppelin? z)
    {
        if (z == null)
        {
            return null;
        }

        var o = new JsonObject();
        if (z.Name != null)
        {
            o["name"] = z.Name;
        }

        if (z.Type != null)
        {
            o["type"] = z.Type;
        }

        if (z.At is { } at)
        {
            o["at"] = new JsonObject { ["x"] = at.X, ["z"] = at.Z };
        }

        return o;
    }

    // One pass over a file's root, collecting every fault by its path; what it returns is meaningless once a fault is in.
    private sealed class Reader(ModPlanes? mods)
    {
        public List<string> Reasons { get; } = new();

        public Scenario Scenario(JsonElement root)
        {
            Keys(root, string.Empty, "format", "name", "world", "job", "briefing", "placement", "gang", "markers", "enemies", "allies", "gangZeppelin");
            string name = Text(root, "name", string.Empty, MaxName, required: true, line: true) ?? string.Empty;
            if (name.Trim().Length == 0)
            {
                Fault("name", "blank");
            }

            var world = Obj(root, "world", string.Empty, required: true);
            string map = string.Empty;
            int? seed = null;
            var time = BiomeProfile.SkyTime.Day;
            BiomeProfile.WeatherKind? weather = null;
            if (world is { } w)
            {
                Keys(w, "world", "map", "seed", "time", "weather");
                map = Text(w, "map", "world", 40, required: true, line: true) ?? string.Empty;
                bool biome = BiomeProfile.Known.Contains(map, StringComparer.Ordinal);
                if (map.Length > 0 && !biome && !ZbdManifest.Chapters.Any(c => c.Chapter == map))
                {
                    Fault("world.map", $"unknown map {Quote(map)}");
                }

                seed = Int(w, "seed", "world", 0, int.MaxValue - 1, required: false);
                if (biome && seed == null)
                {
                    Fault("world.seed", "a generated world needs a seed");
                }
                else if (!biome && seed != null)
                {
                    Fault("world.seed", "a chapter's world takes no seed");
                }

                time = EnumOf(w, "time", "world", Enum.GetValues<BiomeProfile.SkyTime>(), Lower, required: false, BiomeProfile.SkyTime.Day);
                if (!biome && w.TryGetProperty("time", out var given) && given.ValueKind != JsonValueKind.Null)
                {
                    Fault("world.time", "a chapter's world takes no time");
                }

                var fallback = CSVM.Session.Career.Scenario.DefaultWeather(map);
                var kind = EnumOf(w, "weather", "world", Enum.GetValues<BiomeProfile.WeatherKind>(), BiomeProfile.NameOf, required: false, fallback);
                if (kind != fallback && !CSVM.Session.Career.Scenario.WeatherKinds(map).Contains(kind))
                {
                    Fault("world.weather", $"{map} has no {BiomeProfile.NameOf(kind)} weather");
                }

                weather = CSVM.Session.Career.Scenario.WeatherOn(map, kind);
            }

            int faults = Reasons.Count;
            var job = EnumOf(root, "job", string.Empty, Jobs, j => j.ToString(), required: true, JobType.Patrol);
            bool known = Reasons.Count == faults;
            if (map.Length > 0 && !CSVM.Session.Career.Scenario.CanHost(map, job))
            {
                Fault("job", $"{map} has no danger zones for an exhibition");
            }

            string briefing = Text(root, "briefing", string.Empty, MaxBriefing, required: false, line: false) ?? string.Empty;
            var placement = EnumOf(root, "placement", string.Empty, Enum.GetValues<ScenarioPlacement>(), Lower, required: false, ScenarioPlacement.Here);

            string? captain = null;
            var seats = new List<string?>();
            if (Obj(root, "gang", string.Empty, required: false) is { } gang)
            {
                Keys(gang, "gang", "captainPlane", "wingmanSeats");
                captain = PlaneOrNull(gang, "captainPlane", "gang");
                if (List(gang, "wingmanSeats", "gang", MissionGenerator.MaxWingmen) is { } list)
                {
                    seats = list.Select((e, i) => SeatPlane(e, $"gang.wingmanSeats[{i}]")).ToList();
                }
            }

            var markers = (List(root, "markers", string.Empty, MaxMarkers) ?? new()).Select((e, i) => Marker(e, $"markers[{i}]")).ToList();

            var enemies = new List<ScenarioFlight>();
            var trigger = ReserveTrigger.HalfFirstWaveDown;
            int? delay = null;
            var waves = new List<ScenarioWave>();
            ScenarioZeppelin? enemyZeppelin = null;
            if (Obj(root, "enemies", string.Empty, required: false) is { } en)
            {
                Keys(en, "enemies", "flights", "laterWavesJoinWhen", "delaySeconds", "waves", "zeppelin");
                enemies = Flights(en, "enemies");
                waves = (List(en, "waves", "enemies", MaxWave - 1) ?? new()).Select((e, i) => WaveJoin(e, $"enemies.waves[{i}]")).ToList();
                trigger = EnumOf(en, "laterWavesJoinWhen", "enemies", Enum.GetValues<ReserveTrigger>(), t => t.ToString(), required: false, ReserveTrigger.HalfFirstWaveDown);
                delay = Int(en, "delaySeconds", "enemies", 0, MaxDelaySeconds, required: false);
                if ((trigger == ReserveTrigger.TimeElapsed) != (delay != null))
                {
                    Fault("enemies.delaySeconds", trigger == ReserveTrigger.TimeElapsed ? "TimeElapsed needs a delay" : "a delay only goes with TimeElapsed");
                }

                enemyZeppelin = Zeppelin(en, "zeppelin", "enemies");
            }

            var allies = new List<ScenarioFlight>();
            ScenarioZeppelin? allyZeppelin = null;
            if (Obj(root, "allies", string.Empty, required: false) is { } al)
            {
                Keys(al, "allies", "flights", "zeppelin");
                allies = Flights(al, "allies");
                allyZeppelin = Zeppelin(al, "zeppelin", "allies");
            }

            // Allies fly as the career's support flight does, from the start and with no ace (ScenarioMission).
            for (int i = 0; i < allies.Count; i++)
            {
                if (allies[i].Wave != 1)
                {
                    Fault($"allies.flights[{i}].wave", "allies fly from the start, wave 1");
                }

                if (allies[i].Ace)
                {
                    Fault($"allies.flights[{i}].ace", "an allied flight has no ace");
                }

                if (allies[i].Ring != null || allies[i].Net != null || allies[i].Engage != null || allies[i].Leash != null)
                {
                    Fault($"allies.flights[{i}]", "an allied flight flies no patrol");
                }
            }

            if (known)
            {
                Markers(markers, job, enemies);
                Waves(job, enemies, trigger, waves);
            }

            // The captain alone against the ace (the career's duel seats no wingman).
            if (job == JobType.Duel && seats.Count > 0)
            {
                Fault("gang.wingmanSeats", "a duel has no wingmen");
            }

            if (job == JobType.Duel && (allies.Count > 0 || allyZeppelin != null))
            {
                Fault("allies", "a duel has no allies");
            }

            var gangZeppelin = Zeppelin(root, "gangZeppelin", string.Empty);
            if (job == JobType.Duel && gangZeppelin != null)
            {
                Fault("gangZeppelin", "a duel has no zeppelin");
            }

            return new Scenario(name, map, seed, job, briefing, placement, captain, seats, markers, enemies, trigger, delay,
                enemyZeppelin, allies, allyZeppelin, gangZeppelin, waves.Count > 0 ? waves : null, time, weather);
        }

        private static string Path(string parent, string key) => parent.Length == 0 ? key : $"{parent}.{key}";

        // An untrusted value echoed in a reason, cut short so a reason stays one line.
        private static string Quote(string value) => $"\"{Cut(value)}\"";

        private static string Cut(string value) => value.Length <= 40 ? value : value[..40] + "...";

        private static string Unknown(string plane) => $"unknown plane {Quote(plane)}, no stock plane or installed plane mod";

        private static string Kind(JsonValueKind kind) => kind.ToString().ToLowerInvariant();

        private void Fault(string path, string what) => Reasons.Add($"{path}: {what}");

        // The Instant Action name a plane flies as: its own for a stock plane, its parent's for a loaded plane mod, else null.
        private string? StockName(string plane) =>
            Mech3.InstantAction.Airframes.Any(a => a.Name == plane) ? plane
            : mods?.Find(plane) is { } mod ? Mech3.InstantAction.Airframes.FirstOrDefault(a => string.Equals(a.Node, mod.KindOf, StringComparison.OrdinalIgnoreCase)).Name
            : null;

        private void Keys(JsonElement o, string parent, params string[] allowed)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in o.EnumerateObject())
            {
                if (!seen.Add(p.Name))
                {
                    Fault(Path(parent, p.Name), "given twice");
                }
                else if (!p.Name.StartsWith('_') && !allowed.Contains(p.Name, StringComparer.Ordinal))
                {
                    Fault(Path(parent, Cut(p.Name)), "unknown key");
                }
            }
        }

        // The value at key, or null for one absent or JSON null; a required one absent is a fault.
        private JsonElement? Get(JsonElement o, string key, string parent, bool required)
        {
            if (o.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null)
            {
                return v;
            }

            if (required)
            {
                Fault(Path(parent, key), "missing");
            }

            return null;
        }

        private JsonElement? Obj(JsonElement o, string key, string parent, bool required)
        {
            var v = Get(o, key, parent, required);
            if (v is { ValueKind: not JsonValueKind.Object } bad)
            {
                Fault(Path(parent, key), $"an object expected, {Kind(bad.ValueKind)} found");
                return null;
            }

            return v;
        }

        private List<JsonElement>? List(JsonElement o, string key, string parent, int max)
        {
            var v = Get(o, key, parent, required: false);
            if (v is not { } a)
            {
                return null;
            }

            if (a.ValueKind != JsonValueKind.Array)
            {
                Fault(Path(parent, key), $"a list expected, {Kind(a.ValueKind)} found");
                return null;
            }

            if (a.GetArrayLength() > max)
            {
                Fault(Path(parent, key), $"{a.GetArrayLength()} entries, at most {max}");
                return null;
            }

            return a.EnumerateArray().ToList();
        }

        private string? Text(JsonElement o, string key, string parent, int max, bool required, bool line)
        {
            if (Get(o, key, parent, required) is not { } v)
            {
                return null;
            }

            if (v.ValueKind != JsonValueKind.String)
            {
                Fault(Path(parent, key), $"text expected, {Kind(v.ValueKind)} found");
                return null;
            }

            string s = v.GetString()!;
            if (s.Length > max)
            {
                Fault(Path(parent, key), $"{s.Length} characters, at most {max}");
            }
            else if (s.Any(c => char.IsControl(c) && (line || (c != '\n' && c != '\r' && c != '\t'))))
            {
                Fault(Path(parent, key), "holds a control character");
            }

            return s;
        }

        private int? Int(JsonElement o, string key, string parent, int min, int max, bool required)
        {
            if (Get(o, key, parent, required) is not { } v)
            {
                return null;
            }

            if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n) || n < min || n > max)
            {
                Fault(Path(parent, key), $"a whole number from {min} to {max} expected");
                return null;
            }

            return n;
        }

        private double Coordinate(JsonElement o, string key, string parent)
        {
            if (Get(o, key, parent, required: true) is not { } v)
            {
                return 0;
            }

            if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out double d) || !double.IsFinite(d) || Math.Abs(d) > MaxCoordinate)
            {
                Fault(Path(parent, key), $"a number from -{MaxCoordinate} to {MaxCoordinate} expected");
                return 0;
            }

            return d;
        }

        private T EnumOf<T>(JsonElement o, string key, string parent, IEnumerable<T> allowed, Func<T, string> spelt, bool required, T fallback)
        {
            if (Text(o, key, parent, 40, required, line: true) is not { } s)
            {
                return fallback;
            }

            foreach (var a in allowed)
            {
                if (spelt(a) == s)
                {
                    return a;
                }
            }

            Fault(Path(parent, key), $"unknown {key} {Quote(s)}");
            return fallback;
        }

        private string? PlaneOrNull(JsonElement o, string key, string parent)
        {
            string? plane = Text(o, key, parent, 40, required: false, line: true);
            if (plane != null && StockName(plane) == null)
            {
                Fault(Path(parent, key), Unknown(plane));
            }

            return plane;
        }

        private string? SeatPlane(JsonElement e, string path)
        {
            if (e.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (e.ValueKind != JsonValueKind.String || StockName(e.GetString()!) == null)
            {
                Fault(path, e.ValueKind == JsonValueKind.String ? Unknown(e.GetString()!) : "a plane or null expected");
                return null;
            }

            return e.GetString();
        }

        private ScenarioMarker Marker(JsonElement e, string path)
        {
            if (e.ValueKind != JsonValueKind.Object)
            {
                Fault(path, "an object expected");
                return new ScenarioMarker(ScenarioMarkerKind.Start, 0, 0);
            }

            var kind = EnumOf(e, "kind", path, Enum.GetValues<ScenarioMarkerKind>(), Lower, required: true, ScenarioMarkerKind.Start);
            bool building = kind is ScenarioMarkerKind.Target or ScenarioMarkerKind.Asset, spawn = kind is ScenarioMarkerKind.Start or ScenarioMarkerKind.Entry;
            Keys(e, path, new[] { "kind", "x", "z" }.Concat(building ? new[] { "id" } : spawn ? new[] { "heading", "height" } : Array.Empty<string>())
                .Concat(kind == ScenarioMarkerKind.Entry ? new[] { "wave" } : Array.Empty<string>()).ToArray());
            string? id = building ? Text(e, "id", path, 40, required: false, line: true) : null;
            if (id != null && !SiteCatalogue.TargetIds.Contains(id))
            {
                Fault(Path(path, "id"), $"unknown target id {Quote(id)}");
            }

            return new ScenarioMarker(kind, Coordinate(e, "x", path), Coordinate(e, "z", path), id,
                spawn ? Int(e, "heading", path, 0, 359, required: false) : null, spawn ? Int(e, "height", path, MinHeight, MaxHeight, required: false) : null,
                kind == ScenarioMarkerKind.Entry ? Int(e, "wave", path, 1, MaxWave, required: false) : null);
        }

        // A later wave joins on its own enemies.waves entry, else on the scenario's trigger counted from the wave before. Wave 2 so
        // waits on its trigger alone, as the generated smuggling run needs. A trigger the job never fires, no wave 1, or waves waiting on each
        // other would leave a reserve inert yet counted in the fee.
        private void Waves(JobType job, IReadOnlyList<ScenarioFlight> enemies, ReserveTrigger trigger, IReadOnlyList<ScenarioWave> own)
        {
            var flown = enemies.Select(f => f.Wave).ToHashSet();
            var later = flown.Where(w => w > 1).Order().ToList();
            for (int i = 0; i < own.Count; i++)
            {
                var w = own[i];
                string path = $"enemies.waves[{i}]";
                if (!flown.Contains(w.Wave))
                {
                    Fault(Path(path, "wave"), $"no enemy flight flies wave {w.Wave}");
                }
                else if (own.Take(i).Any(o => o.Wave == w.Wave))
                {
                    Fault(path, $"a second trigger for wave {w.Wave}");
                }

                if (w.AfterWave is { } after && !flown.Contains(after))
                {
                    Fault(Path(path, "afterWave"), $"no enemy flight flies wave {after}");
                }

                Fires(job, w.JoinWhen == WaveJoinWhen.Alert, w.JoinWhen == WaveJoinWhen.FirstTargetDestroyed, Path(path, "joinWhen"));
            }

            if (later.Count == 0)
            {
                return;
            }

            if (!flown.Contains(1))
            {
                Fault("enemies.flights", "a later wave needs a wave 1 before it");
            }

            if (later.Any(w => own.All(o => o.Wave != w)))
            {
                Fires(job, trigger == ReserveTrigger.Alert, trigger == ReserveTrigger.FirstTargetDestroyed, "enemies.laterWavesJoinWhen");
            }

            // The wave each waits on, 1 for none; a chain longer than the waves never reaches wave 1.
            int Waits(int w) => own.FirstOrDefault(o => o.Wave == w) is { } o ? o.AfterWave ?? 1 : later.IndexOf(w) > 0 ? later[later.IndexOf(w) - 1] : 1;
            foreach (int w in later)
            {
                int at = w;
                for (int n = 0; n <= later.Count && at > 1; n++)
                {
                    at = Waits(at);
                }

                if (at > 1)
                {
                    Fault("enemies.waves", $"wave {w} waits on itself");
                    break;
                }
            }
        }

        private void Fires(JobType job, bool alert, bool target, string path)
        {
            if (alert && job != JobType.Smuggling)
            {
                Fault(path, "only a smuggling run raises an alert");
            }

            if (target && job != JobType.Strike)
            {
                Fault(path, "only a strike has targets to destroy");
            }
        }

        private ScenarioWave WaveJoin(JsonElement e, string path)
        {
            if (e.ValueKind != JsonValueKind.Object)
            {
                Fault(path, "an object expected");
                return new ScenarioWave(2, WaveJoinWhen.MissionStart);
            }

            Keys(e, path, "wave", "joinWhen", "delaySeconds", "afterWave");
            int wave = Int(e, "wave", path, 2, MaxWave, required: true) ?? 2;
            var when = EnumOf(e, "joinWhen", path, Enum.GetValues<WaveJoinWhen>(), t => t.ToString(), required: true, WaveJoinWhen.MissionStart);
            int? delay = Int(e, "delaySeconds", path, 0, MaxDelaySeconds, required: false);
            int? after = Int(e, "afterWave", path, 1, MaxWave, required: false);
            if ((when == WaveJoinWhen.TimeElapsed) != (delay != null))
            {
                Fault(Path(path, "delaySeconds"), when == WaveJoinWhen.TimeElapsed ? "TimeElapsed needs a delay" : "a delay only goes with TimeElapsed");
            }

            bool counts = when is WaveJoinWhen.WaveHalfDown or WaveJoinWhen.WaveAllDown;
            if (counts != (after != null))
            {
                Fault(Path(path, "afterWave"), counts ? $"{when} needs the wave it counts" : "a wave to count only goes with WaveHalfDown and WaveAllDown");
            }

            return new ScenarioWave(wave, when, delay, after);
        }

        // Only what the job reads (Reads); one start, one drop, and one entry a wave that some flight flies. A placed strike
        // needs one target that is not flak, which DestroyTargets counts.
        private void Markers(IReadOnlyList<ScenarioMarker> markers, JobType job, IReadOnlyList<ScenarioFlight> enemies)
        {
            var waves = enemies.Count > 0 ? enemies.Select(f => f.Wave).ToHashSet() : new HashSet<int> { 1, 2 };
            var seen = new HashSet<(ScenarioMarkerKind, int)>();
            for (int i = 0; i < markers.Count; i++)
            {
                var m = markers[i];
                int wave = m.Wave ?? 1;
                if (!Reads(job, m.Kind))
                {
                    Fault($"markers[{i}]", $"a {job} reads no {Lower(m.Kind)} marker");
                }
                else if ((m.Kind is ScenarioMarkerKind.Start or ScenarioMarkerKind.Drop or ScenarioMarkerKind.Entry) && !seen.Add((m.Kind, wave)))
                {
                    Fault($"markers[{i}]", m.Kind == ScenarioMarkerKind.Entry ? $"a second entry for wave {wave}" : $"a second {Lower(m.Kind)} marker");
                }
                else if (m.Kind == ScenarioMarkerKind.Entry && !waves.Contains(wave))
                {
                    Fault(Path($"markers[{i}]", "wave"), $"no enemy flight flies wave {wave}");
                }
            }

            var targets = markers.Where(m => m.Kind == ScenarioMarkerKind.Target).ToList();
            if (job == JobType.Strike && targets.Count > 0 && targets.All(m => m.Id == MissionGenerator.FlakPrefab))
            {
                Fault("markers", "a strike's placed targets need one that is not flak");
            }
        }

        private List<ScenarioFlight> Flights(JsonElement side, string parent) =>
            (List(side, "flights", parent, MaxFlights) ?? new()).Select((e, i) => Flight(e, $"{parent}.flights[{i}]")).ToList();

        private ScenarioFlight Flight(JsonElement e, string path)
        {
            if (e.ValueKind != JsonValueKind.Object)
            {
                Fault(path, "an object expected");
                return new ScenarioFlight(string.Empty, 1, null, 1, SkillTier.Regular, null);
            }

            Keys(e, path, "plane", "count", "militia", "wave", "skill", "stats", "ace", "ring", "net", "engage", "leash");
            string plane = Text(e, "plane", path, 40, required: true, line: true) ?? string.Empty;
            string? stock = StockName(plane);
            bool known = stock != null;
            if (plane.Length > 0 && !known)
            {
                Fault(Path(path, "plane"), Unknown(plane));
            }

            string? militia = Text(e, "militia", path, 40, required: false, line: true);
            if (militia != null)
            {
                var row = Mech3.InstantAction.Militias.FirstOrDefault(m => m.Name == militia);
                if (row.Name == null)
                {
                    Fault(Path(path, "militia"), $"unknown militia {Quote(militia)}");
                }
                else if (known && !row.Aircraft.Contains(stock))
                {
                    Fault(Path(path, "plane"), $"{militia} flies no {Quote(plane)}");
                }
            }

            int count = Int(e, "count", path, 1, MaxCount, required: true) ?? 1;
            int wave = Int(e, "wave", path, 1, MaxWave, required: true) ?? 1;
            SkillTier? skill = Get(e, "skill", path, required: false) != null
                ? EnumOf(e, "skill", path, Enum.GetValues<SkillTier>(), t => t.ToString(), required: false, SkillTier.Regular)
                : null;
            AiSkillVector? stats = Obj(e, "stats", path, required: false) is { } st ? Stats(st, Path(path, "stats")) : null;
            if ((skill == null) == (stats == null))
            {
                Fault(path, "give one of skill and stats");
            }

            bool ace = false;
            string? aceName = null;
            if (Get(e, "ace", path, required: false) is { } a)
            {
                if (a.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    ace = a.GetBoolean();
                }
                else
                {
                    ace = true;
                    aceName = Text(e, "ace", path, MaxAceName, required: false, line: true);
                    if (aceName?.Trim().Length == 0)
                    {
                        Fault(Path(path, "ace"), "blank");
                    }
                }
            }

            int? ring = Int(e, "ring", path, 0, MaxRing, required: false);
            if (ring is > 0 and < MinRing)
            {
                Fault(Path(path, "ring"), $"0 for none, else at least {MinRing} m");
            }

            // A net is checked against the world's when flown: the reader has no world.
            string? net = Text(e, "net", path, 40, required: false, line: true);
            if (ring != null && net != null)
            {
                Fault(path, "give one of ring and net");
            }

            int? engage = Int(e, "engage", path, MinReach, MaxReach, required: false);
            int? leash = Int(e, "leash", path, MinReach, MaxReach, required: false);
            if ((engage != null || leash != null) && ring == 0)
            {
                Fault(path, "a flight with no patrol has no engage or leash");
            }
            else if ((leash ?? DefaultLeash) <= (engage ?? DefaultEngage))
            {
                Fault(Path(path, "leash"), "longer than the engage range");
            }

            return new ScenarioFlight(plane, count, militia, wave, skill, stats, ace, aceName, ring, net, engage, leash);
        }

        private AiSkillVector Stats(JsonElement o, string path)
        {
            Keys(o, path, RatingKeys);
            int? R(string key) => Int(o, key, path, 0, 9, required: false);
            return new AiSkillVector
            {
                DareDevil = R("dareDevil"),
                NaturalTouch = R("naturalTouch"),
                SixthSense = R("sixthSense"),
                DeadEye = R("deadEye"),
                QuickDraw = R("quickDraw"),
                SteadyHand = R("steadyHand"),
                StunRecovery = R("stunRecovery"),
                Talker = R("talker"),
                Constitution = R("constitution"),
            };
        }

        private ScenarioZeppelin? Zeppelin(JsonElement o, string key, string parent)
        {
            if (Obj(o, key, parent, required: false) is not { } z)
            {
                return null;
            }

            string path = Path(parent, key);

            // The player names the gang's own ship, so its entry takes no name.
            bool gang = key == "gangZeppelin";
            Keys(z, path, gang ? new[] { "type", "at" } : new[] { "name", "type", "at" });
            string? name = gang ? null : Text(z, "name", path, ShipNames.MaxLength, required: false, line: true);
            if (name != null && (ShipNames.Clean(name) == null || name.Any(c => !char.IsControl(c) && !ShipNames.Takes(c))))
            {
                Fault(Path(path, "name"), "letters, digits, blanks and - ' . & expected");
            }

            string? type = Text(z, "type", path, 40, required: false, line: true);
            if (type != null && !ZeppelinTypes.Contains(type))
            {
                Fault(Path(path, "type"), $"unknown zeppelin class {Quote(type)}");
            }

            (double, double)? at = null;
            if (Obj(z, "at", path, required: false) is { } p)
            {
                string atPath = Path(path, "at");
                Keys(p, atPath, "x", "z");
                at = (Coordinate(p, "x", atPath), Coordinate(p, "z", atPath));
            }

            return new ScenarioZeppelin(type, at, name);
        }
    }
}
