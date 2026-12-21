using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;
using static CSVM.Mech3.ZeppelinRules;

namespace CSVM.Mech3;

/// <summary>One turret on a mount: its kind (<c>gun</c> or <c>flak</c>), where the journal places it, and the weapon
/// it fires. A flak turret has no calibre and one barrel. A ball turret sits in an open socket out of its mount, so it fires every way but back into it.</summary>
public sealed record ZeppelinTurret(string Kind, string Place, string? Calibre, int Barrels, string Weapon, bool Ball = false);

/// <summary>One hook the class's shape lists: its kind (a key of <see cref="ZeppelinRules.Hooks"/>) and its hook point's
/// station (0 the bow, 1 the stern). A side crane names its flank too.</summary>
public sealed record ZeppelinHookMount(string Kind, float At, string? Flank);

/// <summary>One paint job of an owner kind's masks. It holds its name (null for a kind's lone mask), its label (null
/// shows the name) and the faction ids that always wear it. Its colours fix owner colours 1 to 3 for any owner, sRGB 0 to 1. Its mask is <c>&lt;class&gt;_mask_&lt;kind&gt;</c> for a kind's first, <c>&lt;class&gt;_mask_&lt;kind&gt;_&lt;name&gt;</c> after.</summary>
public sealed record ZeppelinPaintJob(string? Name, IReadOnlyList<string> Owners, string? Label = null, IReadOnlyDictionary<int, float[]>? Colours = null);

/// <summary>
/// A zeppelin class resolved to final game numbers: one class file under <c>CSVM/data/zeppelins/</c> read through
/// <see cref="ZeppelinRules"/>. A figure the journal prints for the class wins, a gap takes its role template's value,
/// and an <c>overrides</c> entry replaces any resolved number. Engine-free. Format page: docs/formats/zeppelin-classes.md.
/// </summary>
public sealed record ZeppelinClass
{
    private static readonly string[] JournalKeys =
    {
        "nation", "maker", "role", "size", "length_ft", "engines", "engine_note", "speed", "mph", "lift_tons", "armor",
        "turrets", "siege_guns", "gondolas", "aircraft", "squadrons", "comfort",
    };

    /// <summary>The class file's name without <c>.json</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The class's name as the shipyard and the markers write it: its file's name, words joined by underscores, capitalised.</summary>
    public string Title => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Name.Replace('_', ' '));

    public required string Nation { get; init; }

    public required string Maker { get; init; }

    public required string Role { get; init; }

    public required string SizeClass { get; init; }

    /// <summary>The shipyard's price when the class file's overrides set one, else null for its size class's price.</summary>
    public int? Price { get; init; }

    public required float LengthM { get; init; }

    /// <summary>Top speed, m/s.</summary>
    public required float MaxSpeed { get; init; }

    public required int GasBags { get; init; }

    /// <summary>The journal's lift in tons, the larger where two are printed; gas bags times the tons a bag lifts where none is.</summary>
    public float LiftTons { get; init; }

    /// <summary>The engine pod count, which is also the engine pool count.</summary>
    public required int Engines { get; init; }

    public required ArmorGrade ArmorGrade { get; init; }

    public required float BagHp { get; init; }

    public required float EngineHp { get; init; }

    public required float TurretHp { get; init; }

    /// <summary>One entry per turret, in the journal's order.</summary>
    public required IReadOnlyList<ZeppelinTurret> Turrets { get; init; }

    public required int BatteriesPerFlank { get; init; }

    public required int BatteryGuns { get; init; }

    /// <summary>The factor on the cannonball's damage for this class's batteries.</summary>
    public required float BatteryDamageFactor { get; init; }

    /// <summary>The aircraft the class's hangar bays launch in all.</summary>
    public required int Reserve { get; init; }

    /// <summary>m/s², from the size class.</summary>
    public required float MaxAccel { get; init; }

    /// <summary>Turn-rate limit, °/s, from the size class.</summary>
    public required float MaxRateYawDeg { get; init; }

    /// <summary>Climb limit as a pitch-rate limit, °/s, from the role's lift band.</summary>
    public required float MaxRatePitchDeg { get; init; }

    /// <summary>True where the class flies its borrowed route record's speed, acceleration and turn and climb limits
    /// in place of its own.</summary>
    public required bool RouteMotion { get; init; }

    /// <summary>The hooks the shape lists, in its order. The generator builds them; the rigger counts them in the model.</summary>
    public IReadOnlyList<ZeppelinHookMount> Hooks { get; init; } = Array.Empty<ZeppelinHookMount>();

    /// <summary>The hangar bays the shape lists, which share <see cref="Reserve"/>. The generator places them; the rigger
    /// counts them in the model.</summary>
    public int Hangars { get; init; }

    /// <summary>True where the shape asks for strafe wires: the model's <c>wires</c> node shown and its <c>col_wire</c> hulls solid.</summary>
    public bool Wires { get; init; }


    /// <summary>The paint jobs the shape's masks list, by owner kind (<c>nation</c>, <c>corporation</c>, <c>security</c>,
    /// <c>pirate</c>), first the kind's own mask. A kind the shape does not list has none here and one mask of its own.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ZeppelinPaintJob>> PaintJobs { get; init; } = new Dictionary<string, IReadOnlyList<ZeppelinPaintJob>>();

    /// <summary>How far under its node the hull's lowest part lies, m, where the dead hull comes to rest. Null where the
    /// class file gives none.</summary>
    public float? KeelM { get; init; }

    /// <summary>The class in <paramref name="json"/>, read from <paramref name="file"/>. Throws <see cref="InvalidDataException"/>
    /// naming the file and key on an unknown key, an unknown word or a number neither the class nor its role resolves.</summary>
    public static ZeppelinClass Resolve(string file, byte[] json, ZeppelinRules rules)
    {
        using var doc = JsonDocument.Parse(json.AsMemory(JsonRead.BomLength(json)));
        var root = Fields(doc.RootElement, file, "journal", "shape", "overrides", "route_motion");
        var j = Fields(Required(root, "journal", file), $"{file} journal", JournalKeys);
        string at = $"{file} journal";
        JsonElement? Opt(string key) => j.TryGetProperty(key, out var v) ? v : null;

        string role = Text(Required(j, "role", at), $"{at}.role");
        var template = rules.Roles.TryGetValue(role, out var t) ? t : throw Fail($"{at}.role", $"names no role \"{role}\"");
        string size = Text(Required(j, "size", at), $"{at}.size");
        var sizeClass = rules.SizeClasses.TryGetValue(size, out var s) ? s : throw Fail($"{at}.size", $"names no size class \"{size}\"");

        ArmorGrade? grade = template.Armor;
        if (Opt("armor") is { } armorWord)
        {
            string word = Text(armorWord, $"{at}.armor");
            grade = (rules.ArmorWords.TryGetValue(word, out var g) ? g : throw Fail($"{at}.armor", $"is an unknown armor word \"{word}\"")) ?? grade;
        }

        if (grade is not { } armor)
        {
            throw Fail($"{at}.armor", "neither the class nor its role resolves it");
        }

        var siege = Opt("siege_guns") is { } sg ? Fields(sg, $"{at}.siege_guns", "sets", "calibre", "guns") : (JsonElement?)null;
        var numbers = new Dictionary<string, double?>(StringComparer.Ordinal)
        {
            ["length_m"] = Opt("length_ft") is { } ft ? Feet(ft, $"{at}.length_ft") * rules.FeetToM * rules.JournalScale : null,
            ["max_speed"] = Speed(Opt("speed"), Opt("mph"), template, rules, at),
            ["gas_bags"] = Opt("lift_tons") is { } tons
                ? Math.Floor((Tons(tons, $"{at}.lift_tons") / rules.TonsPerGasBag) + 1 - rules.GasBagRoundUpFrom)
                : null,
            ["engines"] = Opt("engines") is { } e ? Whole(e, $"{at}.engines", 0, 999) : null,
            ["bag_hp"] = rules.BaseBagHp * rules.ArmorHpFactor[armor],
            ["engine_hp"] = rules.BaseEngineHp * rules.ArmorHpFactor[armor],
            ["turret_hp"] = rules.BaseTurretHp * rules.ArmorHpFactor[armor],
            ["batteries_per_flank"] = siege is { } b1 ? Whole(Required(b1, "sets", $"{at}.siege_guns"), $"{at}.siege_guns.sets", 1, 99) : 0,
            ["battery_guns"] = siege is { } b2 ? (b2.TryGetProperty("guns", out var guns) ? Whole(guns, $"{at}.siege_guns.guns", 1, 99) : rules.BatteryGuns) : 0,
            ["battery_damage_factor"] = siege is { } b3 ? SiegeFactor(Required(b3, "calibre", $"{at}.siege_guns"), rules, $"{at}.siege_guns.calibre") : 0,
            ["reserve"] = (Opt("aircraft") is { } a ? Whole(a, $"{at}.aircraft", 0, 999) : 0)
                + ((Opt("squadrons") is { } sq ? Whole(sq, $"{at}.squadrons", 0, 99) : 0) * rules.SquadronAircraft),
            ["max_accel"] = sizeClass.MaxAccel,
            ["max_rate_yaw_deg"] = sizeClass.MaxRateYawDeg,
            ["max_rate_pitch_deg"] = template.Lift is { } lift ? rules.LiftBandPitchRate[lift] : null,
            ["keel_m"] = null,
            ["price"] = null,
        };

        // A recorded figure still has to be well formed, though it changes no number.
        foreach (string key in new[] { "engine_note", "comfort" })
        {
            if (Opt(key) is { } v)
            {
                Text(v, $"{at}.{key}");
            }
        }

        if (Opt("gondolas") is { } gondolas)
        {
            Whole(gondolas, $"{at}.gondolas", 0, 99);
        }

        if (root.TryGetProperty("overrides", out var overrides))
        {
            foreach (var p in Fields(overrides, $"{file} overrides", numbers.Keys.ToArray()).EnumerateObject())
            {
                numbers[p.Name] = Number(p.Value, $"{file} overrides.{p.Name}");
            }
        }

        double Value(string key) => numbers[key] ?? throw Fail($"{file} {key}", "neither the class nor its role resolves it");
        int Count(string key) => Value(key) is var v && v == Math.Floor(v) && v >= 0 ? (int)v : throw Fail($"{file} {key}", "is not a whole number");

        return new ZeppelinClass
        {
            Name = Path.GetFileNameWithoutExtension(file),
            Nation = Text(Required(j, "nation", at), $"{at}.nation"),
            Maker = Text(Required(j, "maker", at), $"{at}.maker"),
            Role = role,
            SizeClass = size,
            Price = numbers["price"] is { } price ? (int)price : null,
            LengthM = (float)Value("length_m"),
            MaxSpeed = (float)Value("max_speed"),
            GasBags = Count("gas_bags"),
            LiftTons = (float)(Opt("lift_tons") is { } printed ? Tons(printed, $"{at}.lift_tons") : Count("gas_bags") * rules.TonsPerGasBag),
            Engines = Count("engines"),
            ArmorGrade = armor,
            BagHp = (float)Value("bag_hp"),
            EngineHp = (float)Value("engine_hp"),
            TurretHp = (float)Value("turret_hp"),
            Turrets = Opt("turrets") is { } turrets ? TurretList(turrets, rules, $"{at}.turrets") : Array.Empty<ZeppelinTurret>(),
            BatteriesPerFlank = Count("batteries_per_flank"),
            BatteryGuns = Count("battery_guns"),
            BatteryDamageFactor = (float)Value("battery_damage_factor"),
            Reserve = Count("reserve"),
            MaxAccel = (float)Value("max_accel"),
            MaxRateYawDeg = (float)Value("max_rate_yaw_deg"),
            MaxRatePitchDeg = (float)Value("max_rate_pitch_deg"),
            RouteMotion = root.TryGetProperty("route_motion", out var route)
                && (route.ValueKind is JsonValueKind.True or JsonValueKind.False ? route.GetBoolean() : throw Fail($"{file} route_motion", "is not true or false")),
            KeelM = numbers["keel_m"] is { } keel ? (float)keel : null,
            Hooks = root.TryGetProperty("shape", out var shape) && shape.ValueKind == JsonValueKind.Object && shape.TryGetProperty("hooks", out var hooks)
                ? HookList(hooks, rules, $"{file} shape.hooks")
                : Array.Empty<ZeppelinHookMount>(),
            Hangars = root.TryGetProperty("shape", out var bays) && bays.ValueKind == JsonValueKind.Object && bays.TryGetProperty("hangars", out var hangars)
                ? hangars.ValueKind == JsonValueKind.Array ? hangars.GetArrayLength() : throw Fail($"{file} shape.hangars", "is not a list")
                : 0,
            Wires = root.TryGetProperty("shape", out var strung) && strung.ValueKind == JsonValueKind.Object && strung.TryGetProperty("wires", out var wires)
                && (wires.ValueKind is JsonValueKind.True or JsonValueKind.False ? wires.GetBoolean() : throw Fail($"{file} shape.wires", "is not true or false")),
            PaintJobs = root.TryGetProperty("shape", out var painted) && painted.ValueKind == JsonValueKind.Object && painted.TryGetProperty("masks", out var masks)
                ? PaintJobList(masks, $"{file} shape.masks")
                : new Dictionary<string, IReadOnlyList<ZeppelinPaintJob>>(),
        };
    }

    // A kind's lone mask or its list of named ones; the patterns are the generator's to read.
    private static Dictionary<string, IReadOnlyList<ZeppelinPaintJob>> PaintJobList(JsonElement masks, string at)
    {
        ZeppelinPaintJob Job(JsonElement mask, string here, bool named)
        {
            string? name = mask.ValueKind != JsonValueKind.Object ? throw Fail(here, "is not an object")
                : mask.TryGetProperty("name", out var n) ? Text(n, $"{here}.name") : named ? throw Fail($"{here}.name", "is missing") : null;
            var owners = mask.TryGetProperty("owners", out var o)
                ? o.ValueKind == JsonValueKind.Array ? o.EnumerateArray().Select((e, i) => Text(e, $"{here}.owners[{i}]")).ToArray() : throw Fail($"{here}.owners", "is not a list")
                : Array.Empty<string>();
            string? label = mask.TryGetProperty("label", out var l) ? Text(l, $"{here}.label") : null;
            var colours = mask.TryGetProperty("colours", out var cs)
                ? cs.ValueKind == JsonValueKind.Object
                    ? cs.EnumerateObject().ToDictionary(
                        e => int.TryParse(e.Name, out int k) && k is >= 1 and <= 3 ? k : throw Fail($"{here}.colours", "names a colour other than 1, 2 or 3"),
                        e => Rgb(e.Value, $"{here}.colours.{e.Name}"))
                    : throw Fail($"{here}.colours", "is not an object")
                : null;
            return new ZeppelinPaintJob(name, owners, label, colours);
        }

        static float[] Rgb(JsonElement v, string at) =>
            v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 3 && v.EnumerateArray().All(b => b.TryGetInt32(out int n) && n is >= 0 and <= 255)
                ? v.EnumerateArray().Select(b => b.GetInt32() / 255f).ToArray()
                : throw Fail(at, "is not three whole numbers from 0 to 255");

        if (masks.ValueKind != JsonValueKind.Object)
        {
            throw Fail(at, "is not an object");
        }

        return masks.EnumerateObject().ToDictionary(kind => kind.Name, kind => (IReadOnlyList<ZeppelinPaintJob>)(kind.Value.ValueKind == JsonValueKind.Array
            ? kind.Value.EnumerateArray().Select((m, i) => Job(m, $"{at}.{kind.Name}[{i}]", true)).ToArray()
            : new[] { Job(kind.Value, $"{at}.{kind.Name}", false) }), StringComparer.Ordinal);
    }

    // The rest of the shape is the generator's to check (zeppelin.py), which builds what it holds.
    private static ZeppelinHookMount[] HookList(JsonElement list, ZeppelinRules rules, string at) => list.ValueKind == JsonValueKind.Array
        ? list.EnumerateArray().Select((entry, i) =>
        {
            string here = $"{at}[{i}]";
            var h = Fields(entry, here, "kind", "at", "flank");
            string kind = Text(Required(h, "kind", here), $"{here}.kind");
            return rules.Hooks.ContainsKey(kind)
                ? new ZeppelinHookMount(kind, Number(Required(h, "at", here), $"{here}.at"), h.TryGetProperty("flank", out var f) ? Text(f, $"{here}.flank") : null)
                : throw Fail($"{here}.kind", $"names no hook kind \"{kind}\"");
        }).ToArray()
        : throw Fail(at, "is not a list");

    // A printed range of feet takes its middle.
    private static double Feet(JsonElement e, string at) => e.ValueKind == JsonValueKind.Array
        ? e.GetArrayLength() == 2 ? (Number(e[0], at) + Number(e[1], at)) / 2.0 : throw Fail(at, "is not a [low, high] range")
        : Number(e, at);

    // Where two tonnages are printed the larger is the lift.
    private static double Tons(JsonElement e, string at) => e.ValueKind == JsonValueKind.Array
        ? e.GetArrayLength() > 0 ? e.EnumerateArray().Max(v => Number(v, at)) : throw Fail(at, "is an empty list")
        : Number(e, at);

    // A printed mph wins over a band word; an mph printed with "?" is ignored.
    private static double? Speed(JsonElement? band, JsonElement? mph, ZeppelinRoleTemplate template, ZeppelinRules rules, string at)
    {
        if (mph is { } m)
        {
            if (m.ValueKind == JsonValueKind.Number)
            {
                return Number(m, $"{at}.mph") * rules.MphToMps;
            }

            if (!Text(m, $"{at}.mph").EndsWith('?'))
            {
                throw Fail($"{at}.mph", "is neither a number nor a figure marked \"?\"");
            }
        }

        string? word = band is { } b ? Text(b, $"{at}.speed") : template.Speed;
        return word == null ? null : rules.SpeedBands.TryGetValue(word, out float mps) ? mps : throw Fail($"{at}.speed", $"names no speed band \"{word}\"");
    }

    private static double SiegeFactor(JsonElement calibre, ZeppelinRules rules, string at)
    {
        string c = Text(calibre, at);
        return rules.SiegeDamageFactor.TryGetValue(c, out float f) ? f : throw Fail(at, $"is an unknown calibre \"{c}\"");
    }

    private static ZeppelinTurret[] TurretList(JsonElement list, ZeppelinRules rules, string at)
    {
        if (list.ValueKind != JsonValueKind.Array)
        {
            throw Fail(at, "is not a list");
        }

        var turrets = new List<ZeppelinTurret>();
        int i = 0;
        foreach (var entry in list.EnumerateArray())
        {
            string here = $"{at}[{i++}]";
            // A line's part is the generator's alone: the model's mounts file carries it (GeneratedModels.Mount).
            var t = Fields(entry, here, "count", "kind", "place", "calibre", "barrels", "mount", "part");
            int count = Whole(Required(t, "count", here), $"{here}.count", 1, 99);
            string kind = Text(Required(t, "kind", here), $"{here}.kind");
            string place = Text(Required(t, "place", here), $"{here}.place");
            if (!rules.TurretPlaces.Contains(place))
            {
                throw Fail($"{here}.place", $"names no turret place \"{place}\"");
            }

            ZeppelinTurret turret;
            if (kind == "flak")
            {
                if (t.TryGetProperty("calibre", out _) || t.TryGetProperty("barrels", out _))
                {
                    throw Fail(here, "a flak turret takes no calibre or barrels");
                }

                turret = new ZeppelinTurret(kind, place, null, 1, rules.FlakWeapon);
            }
            else if (kind == "gun")
            {
                string calibre = Text(Required(t, "calibre", here), $"{here}.calibre");
                string weapon = rules.GunWeapons.TryGetValue(calibre, out var w) ? w : throw Fail($"{here}.calibre", $"is an unknown calibre \"{calibre}\"");
                int barrels = t.TryGetProperty("barrels", out var bv) ? Whole(bv, $"{here}.barrels", 1, 2) : 1;
                turret = new ZeppelinTurret(kind, place, calibre, barrels, weapon);
            }
            else
            {
                throw Fail($"{here}.kind", $"names no turret kind \"{kind}\"");
            }

            // Only an engine's nacelle, an outrigger's platform and the stern have room for a ball's socket.
            string mount = t.TryGetProperty("mount", out var mv) ? Text(mv, $"{here}.mount") : "top";
            if (mount is not ("top" or "ball") || (mount == "ball" && place is not ("engine" or "outrigger" or "tail")))
            {
                throw Fail($"{here}.mount", $"is \"{mount}\", where top, or ball on an engine, outrigger or tail turret, is expected");
            }

            turrets.AddRange(Enumerable.Repeat(turret with { Ball = mount == "ball" }, count));
        }

        return turrets.ToArray();
    }
}
