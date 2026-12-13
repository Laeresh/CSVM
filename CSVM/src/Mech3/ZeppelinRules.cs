using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;

namespace CSVM.Mech3;

/// <summary>A zeppelin class's level of hull protection. Its value is the lowest penetration tier that hurts its gas bags.</summary>
public enum ArmorGrade
{
    None,
    Light,
    Average,
    Heavy,
}

/// <summary>A role's chosen value per stat, filling what a class's journal does not print. Null where the role names none.</summary>
public sealed record ZeppelinRoleTemplate(string? Speed, string? Lift, ArmorGrade? Armor);

/// <summary>
/// The shared rules in <c>CSVM/data/zeppelins/rules.json</c> that turn a class's journal figures into game numbers.
/// They hold the speed bands, unit factors, gas bag and hit-point rules, weapon tables and role templates. Engine-free. Format page: docs/formats/zeppelin-classes.md.
/// </summary>
public sealed record ZeppelinRules
{
    private static readonly string[] Keys =
    {
        "speed_bands", "mph_to_mps", "feet_to_m", "tons_per_gas_bag", "gas_bag_round_up_from", "armor_words", "base_hp",
        "armor_hp_factor", "penetration_tiers", "gun_weapons", "flak_weapon", "turret_places", "siege_damage_factor",
        "battery_guns", "squadron_aircraft", "size_classes", "lift_bands", "roles",
    };

    public required IReadOnlyDictionary<string, float> SpeedBands { get; init; }

    public required float MphToMps { get; init; }

    public required float FeetToM { get; init; }

    public required float TonsPerGasBag { get; init; }

    /// <summary>The fraction of a gas bag's tonnage past which a part bag counts as a whole one.</summary>
    public required float GasBagRoundUpFrom { get; init; }

    /// <summary>The journal's armor words; a null grade is a word recorded with no effect.</summary>
    public required IReadOnlyDictionary<string, ArmorGrade?> ArmorWords { get; init; }

    public required float BaseBagHp { get; init; }

    public required float BaseEngineHp { get; init; }

    public required float BaseTurretHp { get; init; }

    public required IReadOnlyDictionary<ArmorGrade, float> ArmorHpFactor { get; init; }

    /// <summary>Each weapon id's penetration tier, 0 to 3. A weapon hurts a gas bag when its tier is at least the hull's armor grade.</summary>
    public required IReadOnlyDictionary<string, int> PenetrationTiers { get; init; }

    /// <summary>The gun weapon id a gun turret of each calibre fires.</summary>
    public required IReadOnlyDictionary<string, string> GunWeapons { get; init; }

    public required string FlakWeapon { get; init; }

    public required IReadOnlyList<string> TurretPlaces { get; init; }

    /// <summary>The cannonball's damage factor for each siege gun calibre.</summary>
    public required IReadOnlyDictionary<string, float> SiegeDamageFactor { get; init; }

    /// <summary>The guns in a battery where the journal prints no number.</summary>
    public required int BatteryGuns { get; init; }

    public required int SquadronAircraft { get; init; }

    public required IReadOnlyDictionary<string, (float MaxRateYawDeg, float MaxAccel)> SizeClasses { get; init; }

    public required IReadOnlyDictionary<string, float> LiftBandPitchRate { get; init; }

    public required IReadOnlyDictionary<string, ZeppelinRoleTemplate> Roles { get; init; }

    /// <summary>The rules in <paramref name="json"/>, read from <paramref name="file"/>. Throws <see cref="InvalidDataException"/>
    /// naming the file and key on a missing, unknown or malformed entry.</summary>
    public static ZeppelinRules Parse(string file, byte[] json)
    {
        using var doc = JsonDocument.Parse(json.AsMemory(JsonRead.BomLength(json)));
        var root = Fields(doc.RootElement, file, Keys);
        JsonElement Get(string key) => root.TryGetProperty(key, out var v) ? v : throw Fail($"{file} {key}", "is missing");

        var grades = Map(Get("armor_hp_factor"), $"{file} armor_hp_factor", (v, at) => Number(v, at));
        var hpFactor = grades.ToDictionary(g => Grade(g.Key, $"{file} armor_hp_factor.{g.Key}"), g => g.Value);
        var speedBands = Map(Get("speed_bands"), $"{file} speed_bands", (v, at) => Number(v, at));
        var liftBands = Map(Get("lift_bands"), $"{file} lift_bands", (v, at) => Number(Fields(v, at, "max_rate_pitch_deg").GetProperty("max_rate_pitch_deg"), at));
        var baseHp = Fields(Get("base_hp"), $"{file} base_hp", "bag", "engine", "turret");
        return new ZeppelinRules
        {
            SpeedBands = speedBands,
            MphToMps = Number(Get("mph_to_mps"), $"{file} mph_to_mps"),
            FeetToM = Number(Get("feet_to_m"), $"{file} feet_to_m"),
            TonsPerGasBag = Number(Get("tons_per_gas_bag"), $"{file} tons_per_gas_bag"),
            GasBagRoundUpFrom = Number(Get("gas_bag_round_up_from"), $"{file} gas_bag_round_up_from"),
            ArmorWords = Map(Get("armor_words"), $"{file} armor_words", (v, at) => v.ValueKind == JsonValueKind.Null ? (ArmorGrade?)null : Grade(Text(v, at), at)),
            BaseBagHp = Number(Required(baseHp, "bag", $"{file} base_hp"), $"{file} base_hp.bag"),
            BaseEngineHp = Number(Required(baseHp, "engine", $"{file} base_hp"), $"{file} base_hp.engine"),
            BaseTurretHp = Number(Required(baseHp, "turret", $"{file} base_hp"), $"{file} base_hp.turret"),
            ArmorHpFactor = Enum.GetValues<ArmorGrade>().All(hpFactor.ContainsKey) ? hpFactor : throw Fail($"{file} armor_hp_factor", "does not name every armor grade"),
            PenetrationTiers = Map(Get("penetration_tiers"), $"{file} penetration_tiers", (v, at) => Whole(v, at, 0, 3)),
            GunWeapons = Map(Get("gun_weapons"), $"{file} gun_weapons", Text),
            FlakWeapon = Text(Get("flak_weapon"), $"{file} flak_weapon"),
            TurretPlaces = Get("turret_places").ValueKind == JsonValueKind.Array
                ? Get("turret_places").EnumerateArray().Select(v => Text(v, $"{file} turret_places")).ToArray()
                : throw Fail($"{file} turret_places", "is not a list"),
            SiegeDamageFactor = Map(Get("siege_damage_factor"), $"{file} siege_damage_factor", (v, at) => Number(v, at)),
            BatteryGuns = Whole(Get("battery_guns"), $"{file} battery_guns", 1, 99),
            SquadronAircraft = Whole(Get("squadron_aircraft"), $"{file} squadron_aircraft", 1, 999),
            SizeClasses = Map(Get("size_classes"), $"{file} size_classes", (v, at) =>
            {
                var size = Fields(v, at, "max_rate_yaw_deg", "max_accel");
                return (Number(Required(size, "max_rate_yaw_deg", at), $"{at}.max_rate_yaw_deg"), Number(Required(size, "max_accel", at), $"{at}.max_accel"));
            }),
            LiftBandPitchRate = liftBands,
            Roles = Map(Get("roles"), $"{file} roles", (v, at) =>
            {
                var role = Fields(v, at, "speed", "lift", "armor");
                string? speed = role.TryGetProperty("speed", out var s) ? Text(s, $"{at}.speed") : null;
                string? lift = role.TryGetProperty("lift", out var l) ? Text(l, $"{at}.lift") : null;
                if (speed != null && !speedBands.ContainsKey(speed))
                {
                    throw Fail($"{at}.speed", $"names no speed band \"{speed}\"");
                }

                if (lift != null && !liftBands.ContainsKey(lift))
                {
                    throw Fail($"{at}.lift", $"names no lift band \"{lift}\"");
                }

                return new ZeppelinRoleTemplate(speed, lift, role.TryGetProperty("armor", out var a) ? Grade(Text(a, $"{at}.armor"), $"{at}.armor") : null);
            }),
        };
    }

    internal static InvalidDataException Fail(string at, string what) => new($"{at}: {what}");

    /// <summary><paramref name="e"/> as an object whose keys are all in <paramref name="known"/>.</summary>
    internal static JsonElement Fields(JsonElement e, string at, params string[] known)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw Fail(at, "is not an object");
        }

        foreach (var p in e.EnumerateObject())
        {
            if (!known.Contains(p.Name, StringComparer.Ordinal))
            {
                throw Fail($"{at}.{p.Name}", "is an unknown key");
            }
        }

        return e;
    }

    internal static JsonElement Required(JsonElement obj, string key, string at) =>
        obj.TryGetProperty(key, out var v) ? v : throw Fail($"{at}.{key}", "is missing");

    internal static float Number(JsonElement e, string at) =>
        e.ValueKind == JsonValueKind.Number ? e.GetSingle() : throw Fail(at, "is not a number");

    internal static int Whole(JsonElement e, string at, int min, int max) =>
        e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int n) && n >= min && n <= max
            ? n
            : throw Fail(at, $"is not a whole number from {min} to {max}");

    internal static string Text(JsonElement e, string at) =>
        e.ValueKind == JsonValueKind.String ? e.GetString()! : throw Fail(at, "is not a string");

    private static ArmorGrade Grade(string word, string at) =>
        Enum.GetValues<ArmorGrade>().Cast<ArmorGrade?>().FirstOrDefault(g => string.Equals(g.ToString(), word, StringComparison.OrdinalIgnoreCase))
            ?? throw Fail(at, $"names no armor grade \"{word}\"");

    private static Dictionary<string, T> Map<T>(JsonElement e, string at, Func<JsonElement, string, T> value)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw Fail(at, "is not an object");
        }

        return e.EnumerateObject().ToDictionary(p => p.Name, p => value(p.Value, $"{at}.{p.Name}"), StringComparer.Ordinal);
    }
}
