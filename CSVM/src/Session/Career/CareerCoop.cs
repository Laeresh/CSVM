using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Spec;
using static CSVM.Utils.JsonRead;

namespace CSVM.Session.Career;

/// <summary>A co-op host's career sortie as its guests build it: the world, a <c>--career-seed=</c> launch's seed, and
/// the launch spec with every seat. The stage a generated world flies rides in <see cref="CareerSortieSpec.Generated"/>.
/// A Legends act's story mission names its <c>cm_sequence</c> position in <paramref name="Legends"/> (B14).</summary>
public sealed record CareerCoopWord(string Chapter, ulong? CareerSeed, CareerSortieSpec Sortie, int? Legends = null);

/// <summary>A co-op host's sortie draft as its guests' flight checks show it (phase 6 C23). It holds the career's packed
/// save text (<see cref="CareerCoop.Pack"/>), each seat's settled pick, the host's name and each seated guest. A Legends
/// act's draft names its story mission's <c>cm_sequence</c> position in <paramref name="Legends"/> (G59).</summary>
public sealed record CareerDraftWord(string Career, IReadOnlyList<SeatPick> Picks, string Host, IReadOnlyList<CareerDraftGuest> Guests, int? Legends = null);

/// <summary>One guest on a host's sortie draft: its network seat, the draft seat it flies, its name and Ready mark. It also
/// counts the guest's picks the host has settled, with the last one's refusal, null when it was taken.</summary>
public sealed record CareerDraftGuest(int Slot, int Seat, string Name, bool Ready, int Settled, string? Refusal)
{
    /// <summary>The <see cref="Seat"/> of a guest flying no draft seat: a guest in a hangar spare or on the loaner.</summary>
    public const int Spare = -1;
}

/// <summary>A co-op guest's request to change its host's career: the career operation's name and its whole-number
/// arguments. A rocket's weapon id rides in <paramref name="Text"/>. <paramref name="Stamp"/> is the
/// <see cref="CareerCoop.Stamp"/> of the copy the guest pressed on, which the host's career must still match.</summary>
public sealed record CareerRequest(string Verb, IReadOnlyList<int> Args, string? Text = null, ulong Stamp = 0);

/// <summary>A co-op host's debrief as its guests show it: the outcome line, the objectives, the flight's lines, the
/// bill and the results block. Each flight line carries the guest whose plane it reports (<see cref="PlaneReport.Guest"/>).
/// The gang's planes and the capture carry null. <paramref name="Chart"/> is the marks on the host's chart, null with none drawn.
/// Its <paramref name="Salvage"/> is the host's salvage pool, each item's name and sale price, shown to a guest read-only.</summary>
public sealed record CareerDebriefWord(string Outcome, IReadOnlyList<string> Objectives, IReadOnlyList<(string Line, int? Guest)> Flight,
    IReadOnlyList<(string Title, string Value)> Bill, IReadOnlyList<(string Title, string Value)> Results, CareerDebriefChart? Chart = null,
    IReadOnlyList<(string Title, string Value)>? Salvage = null)
{
    /// <summary>The flight's lines as guest <paramref name="guest"/> reads them: its own planes' first, then the rest in the
    /// host's order. Null keeps the host's order.</summary>
    public IEnumerable<string> FlightFor(int? guest) => Flight.OrderBy(f => guest != null && f.Guest == guest ? 0 : 1).Select(f => f.Line);
}

/// <summary>The marks on a co-op host's debrief chart, which each guest draws over the chart it was briefed on (G70). The
/// flown contract's id and seed are null for a Legends act's. Then where each enemy fell, the ambush and each stamp.</summary>
public sealed record CareerDebriefChart((int Id, ulong Seed)? Contract, IReadOnlyList<(float X, float Z)> Downs, (float X, float Z)? Ambush,
    IReadOnlyList<bool> Stamps);

/// <summary>
/// A career sortie carried to co-op guests, engine-free. The host's launch spec is the whole input of a sortie. The
/// director (<see cref="CareerDirector.TryCreate"/>) builds the same mission, placement and spawn order from it anywhere.
/// So the host sends the spec (<see cref="Write"/>) and never a generated piece. A guest reads it back
/// (<see cref="Read"/>) and launches in the seat whose <see cref="CareerSeatSpec.Guest"/> names it
/// (<see cref="GuestSpec"/>). The measurement behind the choice is in docs/career-mode.md, "Co-op".
/// </summary>
public static class CareerCoop
{
    /// <summary>The most characters <see cref="Unpack"/> gives. A whole career is far shorter, and 58 KB off a hostile host
    /// can unpack to 45 million.</summary>
    public const int MaxUnpacked = 4 * 1024 * 1024;

    private static readonly JsonWriterOptions WriterOptions = new() { Indented = false };

    /// <summary>The word a co-op host's launch of <paramref name="spec"/> sends, or null outside a career sortie or act. The
    /// stage the host flies replaces the sortie's own, so a seed launch's flags and a menu sortie's world both cross.</summary>
    public static CareerCoopWord? Of(SessionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.World.Legends is { } seats && spec.World.CampaignMissionSeq is { } seq)
        {
            return new CareerCoopWord(spec.World.Chapter, null, seats, seq);
        }

        if (spec.World.CareerSortie is not { } sortie)
        {
            return null;
        }

        var stage = spec.World.GeneratedSeed is { } seed && spec.World.GeneratedBiome is { } biome
            ? new GeneratedStage(biome, seed, spec.World.GeneratedCoast, sortie.Generated?.Grid, sortie.Generated?.Piece)
            : null;
        return new CareerCoopWord(spec.World.Chapter, spec.World.CareerSeed, sortie with { Generated = stage });
    }

    /// <summary>A guest's launch of <paramref name="word"/> in the seat given to network seat <paramref name="seat"/>,
    /// or null when no seat names it. An air race's guest races in that seat's plane, the host's roster seating the bots.</summary>
    public static SessionSpec? GuestSpec(SessionSpec cli, CareerCoopWord word, int seat)
    {
        ArgumentNullException.ThrowIfNull(word);
        if (word.Sortie.Seats?.FirstOrDefault(s => s.Guest == seat) is not { } flown)
        {
            return null;
        }

        // shortcut: the default tunes' window, which the host's replicated clock overrules; carry the tunes once a gang's can differ.
        if (word.Sortie.Job == (int)JobType.AirRace)
        {
            return CareerSorties.RaceSpec(cli, word.Chapter, word.Sortie.Threat, word.Sortie.Seed, StockAirframes.Node(flown.Build.Airframe), flown.Fit, flown.Build,
                    CareerTunes.Default, world: word.Sortie.Generated)
                .WithCareerRace(word.Sortie.SecondChances, word.Sortie.Sky, word.Sortie.Weather, word.Sortie);
        }

        // A Legends guest flies the campaign co-op's launch over no profile, in its spare (B14).
        return word.Legends is { } seq
            ? SessionSpec.FromLegends(cli, seq, word.Sortie, new[] { StockAirframes.Node(flown.Build.Airframe) }, new[] { flown.Fit }, new CustomPlaneDef?[] { flown.Build })
            : SessionSpec.FromCareerGuest(cli, word.Chapter, word.CareerSeed, word.Sortie, flown);
    }

    /// <summary><paramref name="word"/> as one line of JSON, each own decal as the text <paramref name="picture"/> gives it
    /// (<see cref="CustomPlaneStore.Serialize"/>).</summary>
    public static string Write(CareerCoopWord word, Func<byte[], string?>? picture = null)
    {
        ArgumentNullException.ThrowIfNull(word);
        picture ??= static p => Convert.ToBase64String(DecalPixels.Deflate(p));
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            var s = word.Sortie;
            w.WriteStartObject();
            w.WriteString("chapter", word.Chapter);
            if (word.CareerSeed is { } careerSeed)
            {
                w.WriteNumber("careerSeed", careerSeed);
            }

            WriteInt(w, "legends", word.Legends);

            w.WriteNumber("job", s.Job);
            w.WriteNumber("threat", s.Threat);
            w.WriteNumber("seed", s.Seed);
            w.WriteNumber("wingmen", s.Wingmen);
            WriteSeats(w, "seats", s.Seats, picture);
            WriteSeats(w, "rebels", s.Rebels, picture);
            if (s.Defence is { } d)
            {
                w.WriteStartObject("defence");
                w.WriteNumber("gunner", d.GunnerSkill);
                w.WriteNumber("gunDeck", d.GunDeckFactor);
                w.WriteNumber("gasCells", d.GasCellsHullFactor);
                w.WriteNumber("seal", d.GasCellsSealRate);
                w.WriteNumber("kind", d.Kind);
                w.WriteEndObject();
            }

            w.WriteNumber("shown", s.Shown);
            w.WriteString("livery", s.Livery);
            w.WriteString("target", s.Target);
            w.WriteString("employer", s.Employer);
            w.WriteBoolean("support", s.Support);
            w.WriteNumber("heat", s.Heat);
            w.WriteString("rival", s.Rival);
            w.WriteNumber("grudge", s.Grudge);
            w.WriteNumber("fame", s.Fame);
            w.WriteBoolean("huntersQuiet", s.HuntersQuiet);
            w.WriteString("ally", s.Ally);
            w.WriteString("scenario", s.Scenario);
            w.WriteString("scenarioHash", s.ScenarioHash);
            w.WriteNumber("haul", s.Haul);
            w.WriteString("sky", s.Sky);
            WriteAce(w, "ace", s.Ace);
            WriteAce(w, "rivalAce", s.RivalAce);
            w.WriteBoolean("doubleCross", s.DoubleCross);
            WriteInt(w, "traitor", s.Traitor);
            WriteInt(w, "event", s.Event);
            WriteInt(w, "preset", s.Preset);
            if (s.Generated is { } g)
            {
                w.WriteStartObject("generated");
                w.WriteString("biome", g.Biome);
                w.WriteNumber("seed", g.Seed);
                w.WriteBoolean("coast", g.Coast);
                WriteInt(w, "piece", (int?)g.Piece);
                if (g.Grid is { } grid)
                {
                    WriteStrings(w, "cells", grid.Cells);
                    WriteStrings(w, "pins", grid.Pins);
                }

                w.WriteEndObject();
            }

            w.WriteBoolean("pilotDeath", s.PilotDeath);
            w.WriteBoolean("secondChances", s.SecondChances);
            w.WriteBoolean("ironman", s.Ironman);
            w.WriteBoolean("pilotStats", s.PilotStats);
            w.WriteString("zeppelinName", s.ZeppelinName);
            w.WriteString("zeppelinClass", s.ZeppelinClass);
            w.WriteString("zeppelinLivery", s.ZeppelinLivery);
            w.WriteBoolean("zeppelinWires", s.ZeppelinWires);
            w.WriteString("zeppelinPaint", s.ZeppelinPaint);
            WriteInt(w, "zeppelinLogo", s.ZeppelinDecal);
            if (s.ZeppelinPicture is { } own && picture(own) is { } text)
            {
                w.WriteString("zeppelinPicture", text);
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The word <see cref="Write"/> wrote, or null for text that is not one, which a guest refuses to fly. A decal
    /// <paramref name="picture"/> does not know, or that this machine hides, is the stock one.</summary>
    public static CareerCoopWord? Read(string json, Func<string, byte[]?>? picture = null)
    {
        picture ??= DecalPixels.FromText;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var o = doc.RootElement;
            var defence = o.TryGetProperty("defence", out var d)
                ? new CareerDefenceSpec(d.GetProperty("gunner").GetInt32(), d.GetProperty("gunDeck").GetDouble(),
                    d.GetProperty("gasCells").GetDouble(), d.GetProperty("seal").GetDouble(), d.GetProperty("kind").GetInt32())
                : (CareerDefenceSpec?)null;
            var stage = o.TryGetProperty("generated", out var g)
                ? new GeneratedStage(g.GetProperty("biome").GetString() ?? string.Empty, g.GetProperty("seed").GetInt32(), g.GetProperty("coast").GetBoolean(),
                    g.TryGetProperty("cells", out var cells) ? new SavedGrid(Strings(cells), Strings(g.GetProperty("pins"))) : null, (SetPieceKind?)Int(g, "piece"))
                : null;
            var sortie = new CareerSortieSpec(o.GetProperty("job").GetInt32(), o.GetProperty("threat").GetInt32(), o.GetProperty("seed").GetUInt64(),
                o.GetProperty("wingmen").GetInt32(), ReadSeats(o, "seats", picture), defence, o.GetProperty("shown").GetInt32(), Text(o, "livery"),
                Text(o, "target"), Text(o, "employer"), o.GetProperty("support").GetBoolean(), o.GetProperty("heat").GetInt32(), Text(o, "rival"),
                o.GetProperty("grudge").GetInt32(), o.GetProperty("fame").GetInt32(), ReadAce(o, "ace"), ReadAce(o, "rivalAce"),
                o.GetProperty("doubleCross").GetBoolean(), Int(o, "traitor"), Int(o, "event"), ReadSeats(o, "rebels", picture), stage,
                o.GetProperty("pilotDeath").GetBoolean(), o.GetProperty("secondChances").GetBoolean(), o.GetProperty("ironman").GetBoolean(),
                o.TryGetProperty("huntersQuiet", out var quiet) && quiet.GetBoolean(), Int(o, "preset"), Text(o, "ally"),
                Text(o, "scenario"), Text(o, "scenarioHash"), ZeppelinName: ShipNames.Clean(Text(o, "zeppelinName")), ZeppelinClass: Text(o, "zeppelinClass"), ZeppelinLivery: Text(o, "zeppelinLivery"),
                ZeppelinWires: o.TryGetProperty("zeppelinWires", out var wires) && wires.GetBoolean(), ZeppelinPaint: Text(o, "zeppelinPaint"),
                ZeppelinDecal: Int(o, "zeppelinLogo"), ZeppelinPicture: Text(o, "zeppelinPicture") is { } own ? picture(own) : null, Sky: Text(o, "sky"),
                Haul: Int(o, "haul") ?? 0, PilotStats: o.TryGetProperty("pilotStats", out var felt) && felt.GetBoolean());
            // The weather kind is not sent: the guest rolls it from the seed and world, or reads a scenario's file, as the host did.
            string chapter = o.GetProperty("chapter").GetString() ?? string.Empty;
            sortie = sortie with { Weather = ContractModifiers.OverlayOf(sortie, chapter) };
            return new CareerCoopWord(chapter,
                o.TryGetProperty("careerSeed", out var careerSeed) ? careerSeed.GetUInt64() : null, sortie, Int(o, "legends"));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>A career's save text packed for the wire as gzip in base64. A long career's ledger alone would pass the
    /// career message's 64 KB.</summary>
    public static string Pack(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var packed = new MemoryStream();
        using (var zip = new System.IO.Compression.GZipStream(packed, System.IO.Compression.CompressionLevel.Optimal))
        {
            zip.Write(Encoding.UTF8.GetBytes(text));
        }

        return Convert.ToBase64String(packed.ToArray());
    }

    /// <summary>The text <see cref="Pack"/> packed, or null for one that does not unpack or passes <see cref="MaxUnpacked"/>.</summary>
    public static string? Unpack(string packed)
    {
        try
        {
            using var zip = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(packed)), System.IO.Compression.CompressionMode.Decompress);
            using var text = new StreamReader(zip, Encoding.UTF8);
            var read = new StringBuilder();
            var buffer = new char[8192];
            for (int n; (n = text.Read(buffer)) > 0;)
            {
                if (read.Length + n > MaxUnpacked)
                {
                    return null;
                }

                read.Append(buffer, 0, n);
            }

            return read.ToString();
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or ArgumentNullException)
        {
            return null;
        }
    }

    /// <summary><paramref name="word"/> as one line of JSON.</summary>
    public static string WriteDraft(CareerDraftWord word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("career", word.Career);
            w.WriteString("host", word.Host);
            WriteInt(w, "legends", word.Legends);
            w.WriteStartArray("picks");
            foreach (var pick in word.Picks)
            {
                WritePick(w, pick);
            }

            w.WriteEndArray();
            w.WriteStartArray("guests");
            foreach (var g in word.Guests)
            {
                w.WriteStartObject();
                w.WriteNumber("slot", g.Slot);
                w.WriteNumber("seat", g.Seat);
                w.WriteString("name", g.Name);
                w.WriteBoolean("ready", g.Ready);
                w.WriteNumber("settled", g.Settled);
                w.WriteString("refusal", g.Refusal);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        });
    }

    /// <summary>The word <see cref="WriteDraft"/> wrote, or null for text that is not one.</summary>
    public static CareerDraftWord? ReadDraft(string json) => Parse(json, o => new CareerDraftWord(
        o.GetProperty("career").GetString() ?? string.Empty,
        o.GetProperty("picks").EnumerateArray().Select(ReadPick).ToList(),
        o.GetProperty("host").GetString() ?? string.Empty,
        o.GetProperty("guests").EnumerateArray().Select(g => new CareerDraftGuest(g.GetProperty("slot").GetInt32(), g.GetProperty("seat").GetInt32(),
            g.GetProperty("name").GetString() ?? string.Empty, g.GetProperty("ready").GetBoolean(), g.GetProperty("settled").GetInt32(),
            g.GetProperty("refusal").GetString())).ToList(), Int(o, "legends")));

    /// <summary>A co-op guest's pick for its seat as one line of JSON, its <paramref name="count"/> telling the host a new
    /// one from a repeat (phase 6 C23). The <paramref name="ask"/> is the seat the guest last asked to fly, with its own count
    /// (#482). It rides on every later pick, so a newer pick never hides it.</summary>
    public static string WriteGuestPick(int count, SeatPick pick, (int Count, int Seat)? ask = null)
    {
        ArgumentNullException.ThrowIfNull(pick);
        return Json(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("count", count);
            w.WritePropertyName("pick");
            WritePick(w, pick);
            WriteInt(w, "asks", ask?.Count);
            WriteInt(w, "seat", ask?.Seat);
            w.WriteEndObject();
        });
    }

    /// <summary>The pick <see cref="WriteGuestPick"/> wrote, or null for text that is not one. A pick with no ask, as a
    /// build before #482 sends, reads with a null <c>Ask</c>.</summary>
    public static (int Count, SeatPick Pick, (int Count, int Seat)? Ask)? ReadGuestPick(string json) =>
        Parse(json, o => (o.GetProperty("count").GetInt32(), ReadPick(o.GetProperty("pick")),
            Int(o, "asks") is { } asks && Int(o, "seat") is { } seat ? (asks, seat) : ((int, int)?)null));

    /// <summary><paramref name="request"/> as one line of JSON.</summary>
    public static string WriteRequest(CareerRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("verb", request.Verb);
            WriteInts(w, "args", request.Args);
            w.WriteString("text", request.Text);
            w.WriteNumber("stamp", request.Stamp);
            w.WriteEndObject();
        });
    }

    /// <summary>The request <see cref="WriteRequest"/> wrote, or null for text that is not one.</summary>
    public static CareerRequest? ReadRequest(string json) => Parse(json, o => new CareerRequest(
        o.GetProperty("verb").GetString() ?? string.Empty,
        o.GetProperty("args").EnumerateArray().Select(v => v.GetInt32()).ToArray(),
        o.GetProperty("text").GetString(),
        o.GetProperty("stamp").GetUInt64()));

    /// <summary>A career's save text reduced to one number (FNV-1a), the same on every machine for the same text. A host and
    /// a guest following its last save stamp the same career alike.</summary>
    public static ulong Stamp(string snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ulong hash = 14695981039346656037UL;
        foreach (char c in snapshot)
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        return hash;
    }

    /// <summary><paramref name="word"/> as one line of JSON: each line an array, a flight line's guest after its text.</summary>
    public static string WriteDebrief(CareerDebriefWord word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return Json(w =>
        {
            w.WriteStartObject();
            w.WriteString("outcome", word.Outcome);
            WriteStrings(w, "objectives", word.Objectives);
            w.WriteStartArray("flight");
            foreach (var (line, guest) in word.Flight)
            {
                w.WriteStartArray();
                w.WriteStringValue(line);
                if (guest is { } g)
                {
                    w.WriteNumberValue(g);
                }

                w.WriteEndArray();
            }

            w.WriteEndArray();
            WritePairs(w, "bill", word.Bill);
            WritePairs(w, "results", word.Results);
            if (word.Salvage is { Count: > 0 } salvage)
            {
                WritePairs(w, "salvage", salvage);
            }

            if (word.Chart is { } chart)
            {
                w.WriteStartObject("chart");
                if (chart.Contract is { } contract)
                {
                    w.WriteNumber("contract", contract.Id);
                    w.WriteNumber("seed", contract.Seed);
                }

                w.WriteStartArray("downs");
                foreach (var (x, z) in chart.Downs)
                {
                    WritePoint(w, x, z);
                }

                w.WriteEndArray();
                if (chart.Ambush is { } ambush)
                {
                    w.WritePropertyName("ambush");
                    WritePoint(w, ambush.X, ambush.Z);
                }

                w.WriteStartArray("stamps");
                foreach (bool met in chart.Stamps)
                {
                    w.WriteBooleanValue(met);
                }

                w.WriteEndArray();
                w.WriteEndObject();
            }

            w.WriteEndObject();
        });
    }

    /// <summary>The word <see cref="WriteDebrief"/> wrote, or null for text that is not one.</summary>
    public static CareerDebriefWord? ReadDebrief(string json) => Parse(json, o => new CareerDebriefWord(
        o.GetProperty("outcome").GetString() ?? string.Empty,
        Strings(o.GetProperty("objectives")),
        o.GetProperty("flight").EnumerateArray().Select(f => (f[0].GetString() ?? string.Empty, f.GetArrayLength() > 1 ? f[1].GetInt32() : (int?)null)).ToList(),
        Pairs(o.GetProperty("bill")),
        Pairs(o.GetProperty("results")),
        o.TryGetProperty("chart", out var c)
            ? new CareerDebriefChart(c.TryGetProperty("contract", out var id) ? (id.GetInt32(), c.GetProperty("seed").GetUInt64()) : null,
                c.GetProperty("downs").EnumerateArray().Select(Point).ToList(), c.TryGetProperty("ambush", out var a) ? Point(a) : null,
                c.GetProperty("stamps").EnumerateArray().Select(s => s.GetBoolean()).ToList())
            : null,
        o.TryGetProperty("salvage", out var pool) ? Pairs(pool) : null));

    private static void WritePoint(Utf8JsonWriter w, float x, float z)
    {
        w.WriteStartArray();
        w.WriteNumberValue(x);
        w.WriteNumberValue(z);
        w.WriteEndArray();
    }

    private static (float X, float Z) Point(JsonElement p) => (p[0].GetSingle(), p[1].GetSingle());

    private static void WritePairs(Utf8JsonWriter w, string name, IEnumerable<(string Title, string Value)> pairs)
    {
        w.WriteStartArray(name);
        foreach (var (title, value) in pairs)
        {
            w.WriteStartArray();
            w.WriteStringValue(title);
            w.WriteStringValue(value);
            w.WriteEndArray();
        }

        w.WriteEndArray();
    }

    private static List<(string Title, string Value)> Pairs(JsonElement array) =>
        array.EnumerateArray().Select(p => (p[0].GetString() ?? string.Empty, p[1].GetString() ?? string.Empty)).ToList();

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            write(w);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static T? Parse<T>(string json, Func<JsonElement, T> read)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return read(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or IndexOutOfRangeException)
        {
            return default;
        }
    }

    private static void WritePick(Utf8JsonWriter w, SeatPick pick)
    {
        w.WriteStartObject();
        w.WriteNumber("plane", pick.Plane);
        WriteInt(w, "pilot", pick.Pilot);
        WriteInts(w, "guns", pick.Guns.Select(g => (int)g));
        WriteStrings(w, "pylons", pick.Pylons);
        w.WriteEndObject();
    }

    private static SeatPick ReadPick(JsonElement p) => new(p.GetProperty("plane").GetInt32(),
        p.GetProperty("guns").EnumerateArray().Select(v => (AmmoKind)v.GetInt32()).ToArray(), NullableStrings(p.GetProperty("pylons")).ToArray(), Int(p, "pilot"));

    private static void WriteSeats(Utf8JsonWriter w, string name, IReadOnlyList<CareerSeatSpec>? seats, Func<byte[], string?> picture)
    {
        if (seats == null)
        {
            return;
        }

        w.WriteStartArray(name);
        foreach (var seat in seats)
        {
            w.WriteStartObject();
            w.WriteNumber("plane", seat.Plane);
            w.WritePropertyName("build");
            w.WriteRawValue(CustomPlaneStore.Serialize(seat.Build, picture));
            w.WriteStartArray("zoneDamage");
            foreach (int zone in seat.ZoneDamage)
            {
                w.WriteNumberValue(zone);
            }

            w.WriteEndArray();
            w.WriteNumber("damagedParts", seat.DamagedParts);
            if (seat.Fit is { } fit)
            {
                w.WriteStartObject("fit");
                WriteStrings(w, "guns", Enumerable.Range(1, LoadoutChoice.MaxGunSlot).Select(fit.GunAmmoFor).ToList());
                WriteStrings(w, "pylons", Enumerable.Range(1, LoadoutChoice.MaxPylon).Select(fit.PylonFor).ToList());
                WriteStrings(w, "cells", Enumerable.Range(0, LoadoutChoice.OrdnanceCells).Select(fit.WingCellFor).ToList());
                w.WriteEndObject();
            }

            if (seat.Pilot is { } pilot)
            {
                w.WriteStartObject("pilot");
                w.WriteNumber("id", pilot.Id);
                WriteInts(w, "skills", pilot.Skills);
                w.WriteNumber("traits", pilot.Traits);
                w.WriteString("name", pilot.Name);
                if (pilot.Hidden is { } hidden)
                {
                    WriteInts(w, "hidden", hidden.ToArray());
                }

                w.WriteEndObject();
            }

            w.WriteBoolean("shippedSkins", seat.ShippedSkins);
            WriteInt(w, "guest", seat.Guest);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static List<CareerSeatSpec>? ReadSeats(JsonElement o, string name, Func<string, byte[]?> picture)
    {
        if (!o.TryGetProperty(name, out var seats))
        {
            return null;
        }

        return seats.EnumerateArray().Select(s =>
        {
            var build = CustomPlaneStore.Deserialize(s.GetProperty("build").GetRawText(), picture) ?? throw new FormatException("a seat's build does not read");

            // A job of the same id here may hold other paint, so the seat flies its pattern.
            build.PaintJob = null;
            LoadoutChoice? fit = null;
            if (s.TryGetProperty("fit", out var f))
            {
                fit = new LoadoutChoice();
                var guns = NullableStrings(f.GetProperty("guns"));
                var pylons = NullableStrings(f.GetProperty("pylons"));
                var cells = NullableStrings(f.GetProperty("cells"));
                for (int i = 0; i < guns.Count; i++)
                {
                    fit.SetGunAmmo(i + 1, guns[i]);
                }

                for (int i = 0; i < pylons.Count; i++)
                {
                    fit.SetPylon(i + 1, pylons[i]);
                }

                for (int i = 0; i < cells.Count; i++)
                {
                    fit.SetWingCell(i, cells[i]);
                }
            }

            var pilot = s.TryGetProperty("pilot", out var p)
                ? new CareerPilotSpec(p.GetProperty("id").GetInt32(), p.GetProperty("skills").EnumerateArray().Select(v => v.GetInt32()).ToArray(), p.GetProperty("traits").GetInt32(),
                    p.TryGetProperty("name", out var n) ? n.GetString() : null,
                    p.TryGetProperty("hidden", out var h) ? HiddenStats.Of(h.EnumerateArray().Select(v => v.GetInt32()).ToArray()) : null)
                : null;
            return new CareerSeatSpec(s.GetProperty("plane").GetInt32(), build, s.GetProperty("zoneDamage").EnumerateArray().Select(v => v.GetInt32()).ToArray(),
                s.GetProperty("damagedParts").GetInt32(), fit, pilot, s.GetProperty("shippedSkins").GetBoolean(), Int(s, "guest"));
        }).ToList();
    }

    private static void WriteAce(Utf8JsonWriter w, string name, CareerAceSpec? ace)
    {
        if (ace == null)
        {
            return;
        }

        w.WriteStartObject(name);
        w.WriteNumber("id", ace.Id);
        w.WriteString("name", ace.Name);
        w.WriteNumber("airframe", ace.Airframe);
        w.WriteString("militia", ace.Militia);
        WriteInts(w, "skills", ace.Skills);
        w.WriteNumber("traits", ace.Traits);
        w.WriteEndObject();
    }

    private static CareerAceSpec? ReadAce(JsonElement o, string name) =>
        o.TryGetProperty(name, out var a)
            ? new CareerAceSpec(a.GetProperty("id").GetInt32(), a.GetProperty("name").GetString() ?? string.Empty, a.GetProperty("airframe").GetInt32(),
                a.GetProperty("militia").GetString() ?? string.Empty, a.GetProperty("skills").EnumerateArray().Select(v => v.GetInt32()).ToArray(), a.GetProperty("traits").GetInt32())
            : null;

    private static void WriteInt(Utf8JsonWriter w, string name, int? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
    }

    private static int? Int(JsonElement o, string name) => o.TryGetProperty(name, out var v) ? v.GetInt32() : null;

    private static string? Text(JsonElement o, string name) => o.TryGetProperty(name, out var v) ? v.GetString() : null;

    private static void WriteStrings(Utf8JsonWriter w, string name, IEnumerable<string?> values)
    {
        w.WriteStartArray(name);
        foreach (string? v in values)
        {
            w.WriteStringValue(v);
        }

        w.WriteEndArray();
    }

    private static string[] Strings(JsonElement array) => array.EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToArray();

    private static List<string?> NullableStrings(JsonElement array) => array.EnumerateArray().Select(v => v.GetString()).ToList();
}
