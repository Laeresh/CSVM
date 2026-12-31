using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Paint;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// JSON persistence for careers, one file per career under <c>user://Careers/&lt;name&gt;.json</c>.
/// Each save first copies the previous file to <c>&lt;name&gt;.json.bak</c>, and a career whose file
/// is unreadable loads from that backup. Plain System.IO, like the campaign profile store, so it
/// unit-tests without the engine. Plane builds are written in <see cref="CustomPlaneStore"/>'s own
/// JSON, nested, so a plane reads the same here as in the hangar.
/// </summary>
public sealed class CareerStore
{
    /// <summary>The schema version written, which keeps every port. Version 2 had one port and reads
    /// moored at the start port. Version 1, crewless, also gains the starting crew. Any other is unreadable.</summary>
    public const int Version = 3;

    private const int OnePortVersion = 2;

    private const int CrewlessVersion = 1;

    private const string Extension = ".json";
    private const string BackupExtension = ".json.bak";

    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true };

    // A held event as its record's own fields, the unset subjects left out.
    private static readonly JsonSerializerOptions EventJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _dir;

    /// <summary>A store over <paramref name="directory"/>, which must be absolute.</summary>
    public CareerStore(string directory)
    {
        if (!Path.IsPathRooted(directory))
        {
            throw new ArgumentException($"career store needs an absolute directory, got '{directory}'");
        }

        _dir = directory;
    }

    /// <summary>The production store, <c>Careers/</c> in <see cref="UserData.Root"/>.</summary>
    public static CareerStore UserCareers() => new(Path.Combine(UserData.Root, "Careers"));

    /// <summary>The canonical JSON text for <paramref name="state"/>. Each own decal, the captain's picture too, stands once, under its key, in the
    /// <c>pictures</c> its wearers name. With <paramref name="picture"/> none stands in the text, and each wearer holds
    /// what that gives, null for the stock decal.</summary>
    public static string Serialize(CareerState state, Func<byte[], string?>? picture = null)
    {
        var pictures = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var text = picture ?? DecalPixels.Keyed(pictures);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            w.WriteStartObject();
            w.WriteNumber("version", Version);
            w.WriteString("name", state.Name);
            w.WriteNumber("seed", state.Seed);
            w.WriteNumber("day", state.Day);

            // Optional, written only off the defaults: a file without it, an older one included, has the default options.
            if (state.Options != CareerOptions.Default)
            {
                var o = state.Options;
                w.WriteStartObject("options");
                w.WriteString("region", o.Region.ToString());
                w.WriteString("position", o.Position.ToString());
                w.WriteString("economy", o.Economy.ToString());
                w.WriteBoolean("pilotDeath", o.PilotDeath);
                w.WriteBoolean("secondChances", o.SecondChances);
                w.WriteBoolean("ironman", o.Ironman);
                w.WriteEndObject();
            }

            WriteLedger(w, state.Ledger);
            w.WriteStartArray("planes");
            foreach (var plane in state.Planes)
            {
                WritePlane(w, plane, text);
            }

            w.WriteEndArray();
            WriteCrew(w, state);
            WriteCaptain(w, state.OwnCaptain, text);

            // Optional, written only when set: a file without them is on wages, nothing signed, no day away.
            if (state.Hands.ArticlesMode != ArticlesMode.Wages)
            {
                w.WriteString("articles", state.Hands.ArticlesMode.ToString());
            }

            if (state.Hands.ArticlesSigned is { } signed)
            {
                w.WriteString("articlesSigned", signed.ToString());
            }

            if (state.Hands.DaysAway > 0)
            {
                w.WriteNumber("daysAway", state.Hands.DaysAway);
            }

            if (state.Hands.Rations > 0)
            {
                w.WriteNumber("rations", state.Hands.Rations);
            }

            // Optional, written only while a faction's standing is off 0: the standing by faction id.
            if (state.Standing.All.Count > 0)
            {
                w.WriteStartObject("standing");
                foreach (var (faction, value) in state.Standing.All.OrderBy(s => s.Key, StringComparer.Ordinal))
                {
                    w.WriteNumber(faction, value);
                }

                w.WriteEndObject();
            }

            // Optional, written only while a target stands warned: the day each warning ends, by faction id.
            if (state.Jobs.Warnings.Any(p => p.Value > state.Day))
            {
                w.WriteStartObject("warnings");
                foreach (var (faction, until) in state.Jobs.Warnings.Where(p => p.Value > state.Day).OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    w.WriteNumber(faction, until);
                }

                w.WriteEndObject();
            }

            // Optional, written only when set: the agreement's patron, the day one was last offered, and the militia service's term.
            if (state.Marque.Patron is { } patron)
            {
                w.WriteString("patron", patron);
            }

            if (state.Marque.OfferedOn is { } letterDay)
            {
                w.WriteNumber("letterDay", letterDay);
            }

            if (state.Service.TermEnds is { } termEnds)
            {
                w.WriteNumber("serviceEnds", termEnds);
                w.WriteNumber("serviceFlown", state.Service.Flown);
                w.WriteBoolean("serviceUnpaid", state.Service.Unpaid);
                w.WriteNumber("serviceOrdered", state.Service.Ordered ?? -1);
            }

            // Optional, written only when set: a file without them is at heat 0 and fame 0.
            if (state.Notoriety.Heat > 0)
            {
                w.WriteNumber("heat", state.Notoriety.Heat);
            }

            if (state.Notoriety.HeatRegion is { } heatRegion)
            {
                w.WriteString("heatRegion", heatRegion.ToString());
            }

            if (state.Notoriety.Fame > 0)
            {
                w.WriteNumber("fame", state.Notoriety.Fame);
            }

            if (state.Notoriety.HuntersQuietUntil > 0)
            {
                w.WriteNumber("huntersQuietUntil", state.Notoriety.HuntersQuietUntil);
            }

            w.WriteStartArray("shop");
            foreach (var job in state.Workshop.Shop)
            {
                w.WriteStartObject();
                w.WriteString("plane", job.Plane);
                w.WriteNumber("worked", job.Worked);

                // Optional, written only when set: a job without them is a repair with no refit.
                if (job.Refit > 0)
                {
                    w.WriteNumber("refit", job.Refit);
                }

                if (!job.Repair)
                {
                    w.WriteBoolean("repair", false);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteStartObject("hold");
            WriteRounds(w, state.Hold.Rounds);
            WriteRockets(w, state.Hold.Rockets);
            WriteGuns(w, state.Hold.Guns);
            WriteEngines(w, state.Hold.Engines);

            // Optional, written only while the cargo hold has a crate: the count by goods name.
            if (state.Spoils.Crates.Count > 0)
            {
                w.WriteStartObject("cargo");
                foreach (var (kind, n) in state.Spoils.Crates.OrderBy(c => c.Key))
                {
                    w.WriteNumber(kind.ToString(), n);
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
            WriteZeppelin(w, state.Zeppelin, text);
            w.WriteString("port", state.Voyage.Moored.Id);
            if (state.Jobs.PendingDefence is { } defence)
            {
                w.WriteString("defence", defence.Id);
                if (state.Jobs.PendingDefenceKind != DefenceKind.Ambush)
                {
                    w.WriteString("defenceKind", state.Jobs.PendingDefenceKind.ToString());
                }
            }

            // B11: optional, written only once raiders have ambushed a trip; a file without it has no cooldown running.
            if (state.Voyage.LastAmbushDay is { } ambushDay)
            {
                w.WriteNumber("ambushDay", ambushDay);
            }

            // B14: optional, written only while raiders hold a trip; a file without it is moored.
            if (state.Voyage.Held is { } held)
            {
                w.WriteString("heldFrom", held.From.Id);
                w.WriteNumber("heldDays", held.Trip.Days);
                w.WriteNumber("heldFuel", held.Trip.Fuel);
            }

            // Optional, written only when set: a file without them has no debt warning and is not finished.
            if (state.Jobs.MissedInstalment > 0)
            {
                w.WriteNumber("missed", state.Jobs.MissedInstalment);
            }

            if (state.Finished)
            {
                w.WriteBoolean("finished", true);
            }

            // A2: optional, written only when set: a file without them ended by the collectors and saved no launch.
            if (state.CaptainKilled)
            {
                w.WriteBoolean("captainKilled", true);
            }

            if (state.Jobs.Launch is { } launch)
            {
                WriteLaunch(w, launch);
                if (state.Jobs.LaunchLegends is { } seq)
                {
                    w.WriteNumber("launchLegends", seq);
                }
            }

            // Optional, written only when set: a file without them has no event waiting, none fired and no event sortie.
            if (state.Jobs.PendingEvent is { } pending)
            {
                w.WriteStartObject("event");
                w.WriteString("id", pending.Id);
                w.WriteNumber("day", pending.Day);
                if (pending.Crew is { } crew)
                {
                    w.WriteNumber("crew", crew);
                }

                if (pending.Faction != null)
                {
                    w.WriteString("faction", pending.Faction);
                }

                if (pending.Rival != null)
                {
                    w.WriteString("rival", pending.Rival);
                }

                if (pending.Treasure is { } asked)
                {
                    w.WriteNumber("treasure", asked);
                }

                if (pending.Price is { } price)
                {
                    w.WriteNumber("price", price);
                }

                w.WriteEndObject();
            }

            if (state.Jobs.LastEventDay is { } eventDay)
            {
                w.WriteNumber("eventDay", eventDay);
            }

            if (state.Jobs.PendingEventSortie is { } sortie)
            {
                w.WriteString("eventSortie", sortie.ToString());
            }

            // B16: optional, written only while a pending duel or mutiny names who flies against the gang.
            if (state.Jobs.EventSortieCrew.Count > 0)
            {
                w.WriteStartArray("eventSortieCrew");
                foreach (int id in state.Jobs.EventSortieCrew)
                {
                    w.WriteNumberValue(id);
                }

                w.WriteEndArray();
            }

            // Optional, written only once a unique contract is taken: a file without it has taken none.
            if (state.Jobs.FlownPresets.Count > 0)
            {
                w.WriteStartArray("flownPresets");
                foreach (int preset in state.Jobs.FlownPresets)
                {
                    w.WriteNumberValue(preset);
                }

                w.WriteEndArray();
            }

            if (state.Jobs.FlownScenarios.Count > 0)
            {
                w.WriteStartArray("flownScenarios");
                foreach (string scenario in state.Jobs.FlownScenarios)
                {
                    w.WriteStringValue(scenario);
                }

                w.WriteEndArray();
            }

            w.WriteStartObject("ports");
            foreach (var port in state.Voyage.Ports)
            {
                w.WriteStartObject(port.Port.Id);
                WritePort(w, port);

                // Optional, written only once a deal, an order or a tip there is settled this week: a port without it has settled none.
                // The brokers and all they trade roll from the seed.
                if (state.Broker.TakenAt(port.Port).ToList() is { Count: > 0 } taken)
                {
                    w.WriteStartArray("dealsTaken");
                    taken.ForEach(w.WriteNumberValue);
                    w.WriteEndArray();
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();

            // Optional, written only while a search request is on its way: a file without it has none.
            if (state.Broker.Searches.Count > 0)
            {
                w.WriteStartArray("searches");
                foreach (var search in state.Broker.Searches)
                {
                    w.WriteStartObject();
                    w.WriteString("goods", search.Lot.Goods.ToString());
                    w.WriteNumber("count", search.Lot.Count);
                    w.WriteNumber("calibre", search.Lot.Calibre);
                    w.WriteNumber("engineSize", search.Lot.Engine.Size);
                    w.WriteNumber("engineId", search.Lot.Engine.Id);
                    if (search.Lot.Rocket != null)
                    {
                        w.WriteString("rocket", search.Lot.Rocket);
                    }

                    w.WriteNumber("due", search.Due);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            if (state.Jobs.ActiveContract is { } active)
            {
                w.WritePropertyName("activeContract");
                WriteContract(w, active);
            }

            if (state.Jobs.SortieCosts.Count > 0)
            {
                w.WriteStartArray("sortieCosts");
                foreach (int cost in state.Jobs.SortieCosts)
                {
                    w.WriteNumberValue(cost);
                }

                w.WriteEndArray();
            }

            if (state.Spoils.Salvage.Count > 0)
            {
                WriteSalvage(w, state);
            }

            // Optional, written only while a prize waits for the captain's call, so a quit keeps it.
            if (state.Spoils.FoundPlanes.Count > 0)
            {
                w.WriteStartArray("foundPlanes");
                foreach (var plane in state.Spoils.FoundPlanes)
                {
                    WritePlane(w, plane, text);
                }

                w.WriteEndArray();
            }

            if (state.Spoils.ZeppelinPrizes.Count > 0)
            {
                w.WriteStartArray("zeppelinPrizes");
                foreach (var prize in state.Spoils.ZeppelinPrizes)
                {
                    w.WriteStartObject();
                    w.WriteString("node", prize.Node);
                    w.WriteNumber("price", prize.Price);
                    w.WriteString("owner", prize.Owner);
                    if (prize.Name != null)
                    {
                        w.WriteString("name", prize.Name);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            // Optional, written only with a treasure aboard.
            if (state.Spoils.Treasures.Count > 0)
            {
                w.WriteStartArray("treasures");
                foreach (var treasure in state.Spoils.Treasures)
                {
                    WriteTreasure(w, treasure);
                }

                w.WriteEndArray();
            }

            // Optional, written only while the brig holds someone.
            if (state.Spoils.Captives.Count > 0)
            {
                w.WriteStartArray("brig");
                foreach (var captive in state.Spoils.Captives)
                {
                    w.WriteStartObject();
                    w.WriteNumber("seed", captive.Seed);
                    w.WriteString("rank", captive.Rank.ToString());
                    w.WriteNumber("ransom", captive.Ransom);
                    if (captive.Ace is { } ace)
                    {
                        w.WriteNumber("ace", ace);
                        w.WriteString("aceName", captive.AceName);
                    }

                    if (captive.Faction != null)
                    {
                        w.WriteString("faction", captive.Faction);
                    }

                    WriteFile(w, captive.File);

                    // Optional, written only for a player's own person: the hand they are, which no seed rolls again.
                    if (captive.Hand is { } hand)
                    {
                        w.WritePropertyName("hand");
                        WriteMember(w, hand);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            // Optional, written only once a player's own person has been in the career.
            if (state.People.Met.Count > 0)
            {
                w.WriteStartArray("people");
                foreach (string person in state.People.Met)
                {
                    w.WriteStringValue(person);
                }

                w.WriteEndArray();
            }

            WriteRivals(w, state.Rivals);
            WriteLegends(w, state.Legends);

            // Optional, written only when a plane or the hull wears an own decal: each one deflated, by its key.
            if (pictures.Count > 0)
            {
                w.WriteStartObject("pictures");
                foreach (var (key, pixels) in pictures)
                {
                    w.WriteBase64String(key, DecalPixels.Deflate(pixels));
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The career a JSON text describes, or null when the text is not a known version's
    /// shape. Any malformed part fails the whole career: a half-read ledger is worse than none. An own decal that does not
    /// read is the exception, whose wearer keeps its stock one. Given <paramref name="picture"/>, each decal's key is looked
    /// up there and the text's own pictures are read past.</summary>
    public static CareerState? Deserialize(string json, Func<string, byte[]?>? picture = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            int version = root.ValueKind == JsonValueKind.Object ? root.GetProperty("version").GetInt32() : -1;
            if (version != Version && version != OnePortVersion && version != CrewlessVersion)
            {
                return null;
            }

            var ledgerJson = root.GetProperty("ledger");
            var ledger = Ledger.Restore(
                ledgerJson.GetProperty("cash").GetInt32(),
                ledgerJson.GetProperty("debt").GetInt32(),
                ledgerJson.GetProperty("entries").EnumerateArray().Select(ReadEntry).ToList());
            picture ??= PicturesOf(root);
            var planes = root.GetProperty("planes").EnumerateArray().Select(p => ReadPlane(p, picture)).ToList();
            if (planes.Any(p => p == null))
            {
                return null;
            }

            // The rivals are optional: a file without them rolls the career's from its seed. Read first, since a contract
            // saved before the factions rolls its target with the rivals' home regions, as the board would.
            ulong seed = root.GetProperty("seed").GetUInt64();
            var careerOptions = root.TryGetProperty("options", out var options) ? ReadOptions(options) : CareerOptions.Default;
            var rivals = root.TryGetProperty("rivals", out var rivalsJson)
                ? ReadRivals(rivalsJson, seed)
                : Rivals.Roll(seed, Factions.Shipped, AceNames.Shipped, CareerTunes.Default.For(careerOptions));
            Contract? active = root.TryGetProperty("activeContract", out var a) ? ReadContract(a, rivals) : null;
            var state = CareerState.Restore(
                root.GetProperty("name").GetString() ?? string.Empty,
                seed,
                root.GetProperty("day").GetInt32(),
                ledger,
                planes!,
                active,
                careerOptions);
            state.People.Restore(root.TryGetProperty("people", out var people) ? people.EnumerateArray().Select(p => p.GetString() ?? string.Empty) : Array.Empty<string>());
            state.Rivals = rivals;
            if (version == CrewlessVersion)
            {
                state.Hands.EnlistStartingCrew();
            }
            else
            {
                var crew = root.GetProperty("crew");
                state.Hands.RestoreCrew(crew.GetProperty("members").EnumerateArray().Select(m => ReadMember(m, state.Tunes)), crew.GetProperty("nextId").GetInt32());
                state.LastPairing = ReadPairing(crew);
                foreach (var member in state.Hands.Crew)
                {
                    // A pilot saved without hidden stats rolls them on load, on their own stream, so every load agrees.
                    member.RollHidden(seed, state.Tunes);
                }
            }

            if (root.TryGetProperty("captain", out var captain))
            {
                state.MakeCaptain(ReadCaptain(captain, picture));
            }

            state.Hands.ArticlesMode = root.TryGetProperty("articles", out var articles) ? Enum.Parse<ArticlesMode>(articles.GetString() ?? string.Empty) : ArticlesMode.Wages;
            state.Hands.ArticlesSigned = root.TryGetProperty("articlesSigned", out var signed) ? Enum.Parse<ArticlesMode>(signed.GetString() ?? string.Empty) : null;
            state.Hands.DaysAway = root.TryGetProperty("daysAway", out var away) ? Math.Max(0, away.GetInt32()) : 0;
            state.Hands.Rations = root.TryGetProperty("rations", out var rations) ? Math.Max(0, rations.GetInt32()) : 0;

            // The standing is optional, read before any board a missing port refills: a file without it is at 0 with everyone.
            // Its replay goes through Standing.Change, which reviews the rivals assigned above (Rivals.Review). A hated rival the
            // file holds is already there; a hated security company or nation it lacks becomes one.
            if (root.TryGetProperty("standing", out var standing))
            {
                foreach (var faction in standing.EnumerateObject())
                {
                    state.Standing.Change(faction.Name, faction.Value.GetInt32());
                }
            }

            if (root.TryGetProperty("warnings", out var warnings))
            {
                foreach (var warning in warnings.EnumerateObject())
                {
                    state.Jobs.RestoreWarning(warning.Name, warning.Value.GetInt32());
                }
            }

            state.Marque.Patron = root.TryGetProperty("patron", out var patron) && Factions.Shipped.Of(patron.GetString()) is { } nation ? nation.Id : null;
            state.Marque.OfferedOn = root.TryGetProperty("letterDay", out var letterDay) ? letterDay.GetInt32() : null;
            if (state.Marque.Patron != null && root.TryGetProperty("serviceEnds", out var termEnds))
            {
                state.Service.TermEnds = termEnds.GetInt32();
                state.Service.Flown = root.TryGetProperty("serviceFlown", out var served) ? served.GetInt32() : 0;
                state.Service.Unpaid = root.TryGetProperty("serviceUnpaid", out var unpaid) && unpaid.GetBoolean();
                state.Service.Ordered = root.TryGetProperty("serviceOrdered", out var ordered) && ordered.GetInt32() >= 0 ? ordered.GetInt32() : null;
            }

            // Read before the ports, whose fresh boards the fame lifts.
            state.Notoriety.Heat = root.TryGetProperty("heat", out var heat) ? Math.Clamp(heat.GetInt32(), 0, Heat.Max) : 0;
            state.Notoriety.HeatRegion = root.TryGetProperty("heatRegion", out var heatRegion) ? Enum.Parse<CareerRegion>(heatRegion.GetString() ?? string.Empty) : null;
            // An older save's heatThisWeek is read as nothing: every payday cools now.
            state.Notoriety.Fame = root.TryGetProperty("fame", out var fame) ? Math.Max(0, fame.GetInt32()) : 0;
            state.Notoriety.HuntersQuietUntil = root.TryGetProperty("huntersQuietUntil", out var quiet) ? Math.Max(0, quiet.GetInt32()) : 0;

            // The zeppelin is optional, read before the queue its gas cells' job joins: a file without it is all level 1.
            if (root.TryGetProperty("zeppelin", out var zeppelin))
            {
                ReadZeppelin(zeppelin, state.Zeppelin, picture);
            }

            // The mechanic's queue is optional: a file without it has none.
            if (root.TryGetProperty("shop", out var shop))
            {
                state.Workshop.RestoreShop(shop.EnumerateArray().Select(j => new ShopJob(
                    j.GetProperty("plane").GetString() ?? string.Empty,
                    j.GetProperty("worked").GetInt32(),
                    j.TryGetProperty("refit", out var refit) ? refit.GetInt32() : 0,
                    !j.TryGetProperty("repair", out var repair) || repair.GetBoolean())).ToList());
            }

            // A plane's yard days, which a save from before the one queue may hold, join it as refit hours.
            var yardDays = root.GetProperty("planes").EnumerateArray()
                .Select(p => p.TryGetProperty("yardDays", out var yard) ? Math.Max(0, yard.GetInt32()) : 0).ToList();
            for (int i = 0; i < yardDays.Count; i++)
            {
                state.Workshop.RestoreYardDays(i, yardDays[i]);
            }

            var hold = root.GetProperty("hold");
            foreach (var (line, n) in ReadRounds(hold))
            {
                state.Hold.AddRounds(line, n);
            }

            foreach (var (id, n) in ReadRockets(hold))
            {
                state.Hold.AddRockets(id, n);
            }

            // Loose guns and engines, and the market below, are optional: a file without them holds none.
            foreach (var (guns, n) in ReadGuns(hold))
            {
                state.Hold.AddGuns(guns, n);
            }

            foreach (var (engine, n) in ReadEngines(hold))
            {
                state.Hold.AddEngines(engine, n);
            }

            // An older file's "salvaged" object is read past. PLAN-career-logbook C38 removed the salvage marks. Its counts
            // are shares of the counts above, so the hold stands whole without it.

            // A file without it has taken no unique contract. Read before the boards, which offer the rest.
            state.Jobs.FlownPresets = root.TryGetProperty("flownPresets", out var flown) ? flown.EnumerateArray().Select(p => p.GetInt32()).ToArray() : Array.Empty<int>();
            state.Jobs.FlownScenarios = root.TryGetProperty("flownScenarios", out var flownScenarios)
                ? flownScenarios.EnumerateArray().Select(p => p.GetString() ?? string.Empty).ToArray() : Array.Empty<string>();

            // A version 2 file holds one port's stock at its root, which becomes the start port's
            // (zeppelin-travel decision 8). A port the file lacks rolls this week's stock and today's board.
            var ports = version == Version ? root.GetProperty("ports") : default;
            JsonElement? Saved(Port p) =>
                version != Version ? (p == CareerPorts.Start ? root : null) : ports.TryGetProperty(p.Id, out var e) ? e : null;
            foreach (var port in state.Voyage.Ports)
            {
                if (Saved(port.Port) is { } saved)
                {
                    ReadPort(saved, state, port);

                    if (saved.TryGetProperty("dealsTaken", out var taken))
                    {
                        foreach (var index in taken.EnumerateArray())
                        {
                            state.Broker.RestoreTaken(port.Port, index.GetInt32());
                        }
                    }
                }
                else
                {
                    port.Shelf.Restock(port.Seed, state.Week, state.Tunes, cheap: port.Port.Cheap);
                    port.Board.Refresh(port.Seed, state.Day, state.Tunes, state.Standing, state.Notoriety.Fame, rivals: state.Rivals, taken: state.Jobs.FlownPresets,
                        takenScenarios: state.Jobs.FlownScenarios);
                }
            }

            if (version == Version && !state.Voyage.MoorAt(root.GetProperty("port").GetString() ?? string.Empty))
            {
                return null;
            }

            // A pending base defence is optional: a file without one has none, and an unknown port reads as nothing.
            if (root.TryGetProperty("defence", out var defence))
            {
                state.Jobs.PendingDefence = CareerPorts.Of(defence.GetString() ?? string.Empty) ?? throw new FormatException("unknown defence port");
                state.Jobs.PendingDefenceKind = root.TryGetProperty("defenceKind", out var kind) ? Enum.Parse<DefenceKind>(kind.GetString() ?? string.Empty) : DefenceKind.Ambush;
            }

            state.Voyage.LastAmbushDay = root.TryGetProperty("ambushDay", out var ambushDay) ? ambushDay.GetInt32() : null;
            if (root.TryGetProperty("searches", out var searches))
            {
                foreach (var s in searches.EnumerateArray())
                {
                    var lot = new BrokerLot(
                        Enum.Parse<BrokerGoods>(s.GetProperty("goods").GetString() ?? string.Empty),
                        s.GetProperty("count").GetInt32(),
                        s.GetProperty("calibre").GetInt32(),
                        new EngineStock(s.GetProperty("engineSize").GetInt32(), s.GetProperty("engineId").GetInt32()),
                        s.TryGetProperty("rocket", out var rocket) ? rocket.GetString() : null);
                    state.Broker.RestoreSearch(new SearchRequest(lot, s.GetProperty("due").GetInt32()));
                }
            }

            state.Voyage.Held = root.TryGetProperty("heldFrom", out var heldFrom)
                ? (CareerPorts.Of(heldFrom.GetString() ?? string.Empty) ?? throw new FormatException("unknown held port"),
                    new Trip(root.GetProperty("heldDays").GetInt32(), root.GetProperty("heldFuel").GetInt32(), null, Ambush: true))
                : null;
            state.Jobs.MissedInstalment = root.TryGetProperty("missed", out var missed) ? missed.GetInt32() : 0;
            state.Finished = root.TryGetProperty("finished", out var finished) && finished.GetBoolean();
            state.CaptainKilled = root.TryGetProperty("captainKilled", out var killed) && killed.GetBoolean();
            state.Jobs.Launch = root.TryGetProperty("launch", out var launch) ? ReadLaunch(launch, state.Planes.Count) : null;
            state.Jobs.LaunchLegends = state.Jobs.Launch != null && root.TryGetProperty("launchLegends", out var seq) ? seq.GetInt32() : null;

            // The event keys are optional; an event the table no longer holds reads as none, so nothing waits on it.
            if (root.TryGetProperty("event", out var ev) && CareerEvents.Shipped.Of(ev.GetProperty("id").GetString()) != null)
            {
                state.Jobs.PendingEvent = new PendingEvent(
                    ev.GetProperty("id").GetString()!,
                    ev.GetProperty("day").GetInt32(),
                    ev.TryGetProperty("crew", out var evCrew) ? evCrew.GetInt32() : null,
                    ev.TryGetProperty("faction", out var evFaction) ? evFaction.GetString() : null,
                    ev.TryGetProperty("rival", out var evRival) ? evRival.GetString() : null,
                    ev.TryGetProperty("treasure", out var evTreasure) ? evTreasure.GetInt32() : null,
                    ev.TryGetProperty("price", out var evPrice) ? evPrice.GetInt32() : null);
            }

            state.Jobs.LastEventDay = root.TryGetProperty("eventDay", out var eventDay) ? eventDay.GetInt32() : null;
            state.Jobs.PendingEventSortie = root.TryGetProperty("eventSortie", out var sortie) ? Enum.Parse<EventSortieKind>(sortie.GetString() ?? string.Empty) : null;
            state.Jobs.EventSortieCrew = root.TryGetProperty("eventSortieCrew", out var rebels) ? rebels.EnumerateArray().Select(r => r.GetInt32()).ToArray() : Array.Empty<int>();

            // Optional: an older save has no estimate until its next sortie.
            state.Jobs.SortieCosts = root.TryGetProperty("sortieCosts", out var costs) ? costs.EnumerateArray().Select(c => c.GetInt32()).ToArray() : Array.Empty<int>();

            // An unpicked salvage pool is optional: a file without one has none.
            if (root.TryGetProperty("salvage", out var salvage))
            {
                var pool = salvage.GetProperty("items").EnumerateArray().Select(ReadSalvageItem).ToList();
                // An older save's picks read as the points of as many of its dearest items.
                state.Spoils.RestoreSalvage(pool, salvage.TryGetProperty("points", out var points) ? points.GetInt32()
                    : pool.Select(i => i.Points(state.Tunes)).OrderDescending().Take(salvage.GetProperty("picks").GetInt32()).Sum());
            }

            // The crates, found planes and captured zeppelins are optional: a file without them has none.
            var found = root.TryGetProperty("foundPlanes", out var f) ? f.EnumerateArray().Select(p => ReadPlane(p, picture)).ToList() : new();
            if (found.Any(p => p == null))
            {
                return null;
            }

            state.Spoils.RestorePrizes(
                hold.TryGetProperty("cargo", out var cargo)
                    ? cargo.EnumerateObject().Select(c => KeyValuePair.Create(Enum.Parse<GoodsKind>(c.Name), c.Value.GetInt32())).ToList()
                    : new(),
                found!,
                root.TryGetProperty("zeppelinPrizes", out var z)
                    ? z.EnumerateArray().Select(p => new ZeppelinPrize(p.GetProperty("node").GetString() ?? string.Empty, p.GetProperty("price").GetInt32(), ShipName(p),
                        p.TryGetProperty("owner", out var owner) ? owner.GetString() : null)).ToList()
                    : new());

            // The treasures are optional: a file without them has none.
            if (root.TryGetProperty("treasures", out var treasures))
            {
                state.Spoils.RestoreTreasures(treasures.EnumerateArray().Select(ReadTreasure).ToList());
            }

            // The brig is optional: a file without it holds no captive, and a captive without a faction was taken before factions.
            if (root.TryGetProperty("brig", out var brig))
            {
                state.Spoils.RestoreCaptives(brig.EnumerateArray().Select(c => new Captive(
                    c.GetProperty("seed").GetUInt64(),
                    Enum.Parse<CaptiveRank>(c.GetProperty("rank").GetString() ?? string.Empty),
                    c.GetProperty("ransom").GetInt32(),
                    c.TryGetProperty("ace", out var ace) ? ace.GetInt32() : null,
                    c.TryGetProperty("aceName", out var aceName) ? ModPeople.Plain(aceName.GetString(), ModPeople.MaxName) : null,
                    c.TryGetProperty("faction", out var faction) ? faction.GetString() : null,
                    ReadFile(c),
                    c.TryGetProperty("hand", out var hand) ? ReadMember(hand, state.Tunes) : null)).ToList());
            }

            // The Legends calendar is optional: a file without it keeps the default one Restore laid, its passed acts skipped.
            if (root.TryGetProperty("legends", out var legends))
            {
                ReadLegends(legends, state.Legends);
            }

            return state;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException
            or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>The names of every saved career, sorted.</summary>
    public IReadOnlyList<string> List()
    {
        if (!Directory.Exists(_dir))
        {
            return Array.Empty<string>();
        }

        return Directory.GetFiles(_dir, "*" + Extension)
            .Select(p => Load(Path.GetFileNameWithoutExtension(p))?.Name)
            .OfType<string>()
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The career saved as <paramref name="name"/>, from its backup when the file itself
    /// does not read; null when neither does.</summary>
    public CareerState? Load(string name)
    {
        string path = PathFor(name);
        return Read(path) ?? Read(Path.ChangeExtension(path, null) + BackupExtension);
    }

    /// <summary>Writes <paramref name="state"/>, keeping the previous file as the backup. A write
    /// the disk refuses (a sync client holding the file) is logged, not thrown, since menu
    /// callbacks save.</summary>
    public void Save(CareerState state)
    {
        string path = PathFor(state.Name);
        try
        {
            Directory.CreateDirectory(_dir);
            if (File.Exists(path) && Read(path) != null)
            {
                File.Copy(path, Path.ChangeExtension(path, null) + BackupExtension, overwrite: true);
            }

            AtomicFile.WriteAllText(path, Serialize(state));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("core", $"career {path}: not saved ({e.Message})");
        }
    }

    /// <summary>Deletes the career and its backup.</summary>
    public void Delete(string name)
    {
        string path = PathFor(name);
        File.Delete(path);
        File.Delete(Path.ChangeExtension(path, null) + BackupExtension);
    }

    /// <summary>The file a career named <paramref name="name"/> saves to.</summary>
    public string PathFor(string name) => Path.Combine(_dir, CustomPlaneStore.FileKey(name) + Extension);

    /// <summary>Whether a file stands where <paramref name="name"/> saves to, readable or not.</summary>
    public bool HasFile(string name) => Directory.Exists(_dir) && Directory.EnumerateFiles(_dir)
        .Any(f => string.Equals(Path.GetFileName(f), Path.GetFileName(PathFor(name)), StringComparison.OrdinalIgnoreCase));

    /// <summary>When the career <paramref name="name"/> was last saved: its file's write time, local. The save holds no time of its own.</summary>
    public DateTime SavedAt(string name) => File.GetLastWriteTime(PathFor(name));

    private static CareerState? Read(string path) => AtomicFile.ReadAllText(path) is { } text ? Deserialize(text) : null;

    private static void WriteLedger(Utf8JsonWriter w, Ledger ledger)
    {
        w.WriteStartObject("ledger");
        w.WriteNumber("cash", ledger.Cash);
        w.WriteNumber("debt", ledger.Debt);
        w.WriteStartArray("entries");
        foreach (var e in ledger.Entries)
        {
            w.WriteStartObject();
            w.WriteNumber("day", e.Day);
            w.WriteString("category", e.Category.ToString());
            w.WriteNumber("cash", e.Cash);
            w.WriteNumber("debt", e.Debt);
            w.WriteString("note", e.Note);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    // Each option is optional within the object: one it lacks takes its default.
    private static CareerOptions ReadOptions(JsonElement o)
    {
        var d = CareerOptions.Default;
        T Named<T>(string key, T fallback)
            where T : struct, Enum => o.TryGetProperty(key, out var v) ? Enum.Parse<T>(v.GetString() ?? string.Empty) : fallback;
        bool Flag(string key, bool fallback) => o.TryGetProperty(key, out var v) ? v.GetBoolean() : fallback;
        return new CareerOptions(Named("region", d.Region), Named("position", d.Position), Named("economy", d.Economy),
            Flag("pilotDeath", d.PilotDeath), Flag("secondChances", d.SecondChances), Flag("ironman", d.Ironman));
    }

    private static LedgerEntry ReadEntry(JsonElement e) => new(
        e.GetProperty("day").GetInt32(),
        Enum.Parse<LedgerCategory>(e.GetProperty("category").GetString() ?? string.Empty),
        e.GetProperty("cash").GetInt32(),
        e.GetProperty("debt").GetInt32(),
        e.GetProperty("note").GetString() ?? string.Empty);

    // Reads the own decals a save's planes and hull name, each decoded once. ⚠ The save may be another machine's, so the count
    // is capped here, and DecalPixels.FromText checks a text's length before it decodes any.
    private static Func<string, byte[]?> PicturesOf(JsonElement root)
    {
        var saved = root.TryGetProperty("pictures", out var table) && table.ValueKind == JsonValueKind.Object ? table : (JsonElement?)null;
        var read = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
        return key =>
        {
            if (read.TryGetValue(key, out var pixels) || read.Count >= DecalPixels.MaxOfCareer)
            {
                return pixels;
            }

            pixels = saved is { } held && held.TryGetProperty(key, out var whole) && whole.ValueKind == JsonValueKind.String ? DecalPixels.FromText(whole.GetString()) : null;
            read.Add(key, pixels);
            return pixels;
        };
    }

    private static void WritePlane(Utf8JsonWriter w, PlaneInstance plane, Func<byte[], string?> picture)
    {
        w.WriteStartObject();
        w.WritePropertyName("build");
        w.WriteRawValue(CustomPlaneStore.Serialize(plane.Build, picture));
        w.WriteStartArray("zoneDamage");
        foreach (var zone in Enum.GetValues<ArmourZone>())
        {
            w.WriteNumberValue(plane.ZoneDamage(zone));
        }

        w.WriteEndArray();
        w.WriteNumber("damagedParts", (int)plane.DamagedParts);
        w.WriteNumber("sorties", plane.Sorties);
        w.WriteNumber("kills", plane.Kills);

        // Optional, written only when set: a plane without them wears its build's paint.
        if (plane.ShippedSkins)
        {
            w.WriteBoolean("shippedSkins", true);
        }

        if (plane.Rockets.Any(r => r != null))
        {
            w.WriteStartArray("rockets");
            foreach (string? rocket in plane.Rockets)
            {
                w.WriteStringValue(rocket);
            }

            w.WriteEndArray();
        }

        if (plane.GunAmmo.Any(a => a != AmmoKind.Slug))
        {
            w.WriteStartArray("gunAmmo");
            foreach (var kind in plane.GunAmmo)
            {
                w.WriteNumberValue((int)kind);
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    private static PlaneInstance? ReadPlane(JsonElement p, Func<string, byte[]?> picture)
    {
        if (CustomPlaneStore.Deserialize(p.GetProperty("build").GetRawText(), picture) is not { } build)
        {
            return null;
        }

        // A plane saved before new planes took stock paint holds pattern 0, which most airframes cannot wear.
        if (build.PaintPattern == 0 && !HangarPaintTables.Default.Available(0, build.Airframe))
        {
            build.LoadPatternDefaults(CustomPlaneDef.StockPattern);
        }

        var plane = new PlaneInstance(build)
        {
            DamagedParts = (PlaneParts)p.GetProperty("damagedParts").GetInt32(),
            Sorties = p.GetProperty("sorties").GetInt32(),
            Kills = p.GetProperty("kills").GetInt32(),
            ShippedSkins = p.TryGetProperty("shippedSkins", out var skins) && skins.GetBoolean(),
        };
        var damage = p.GetProperty("zoneDamage").EnumerateArray().Select(d => d.GetInt32()).ToArray();
        foreach (var zone in Enum.GetValues<ArmourZone>())
        {
            plane.SetZoneDamage(zone, damage[(int)zone]);
        }

        if (p.TryGetProperty("rockets", out var rockets))
        {
            var cells = rockets.EnumerateArray().Select(r => r.GetString()).Take(plane.Rockets.Length).ToArray();
            cells.CopyTo(plane.Rockets, 0);
        }

        // A plane saved before gun loads were kept has none and flies slug.
        if (p.TryGetProperty("gunAmmo", out var ammo))
        {
            var kinds = ammo.EnumerateArray().Select(a => a.GetInt32()).Take(plane.GunAmmo.Length).ToArray();
            for (int g = 0; g < kinds.Length; g++)
            {
                plane.GunAmmo[g] = Enum.IsDefined((AmmoKind)kinds[g]) ? (AmmoKind)kinds[g] : AmmoKind.Slug;
            }
        }

        return plane;
    }

    // Each member writes only the fields its role has. Every field past id, name and role is optional
    // on read, so a later field needs no version bump. A file without it reads the default.
    private static void WriteCrew(Utf8JsonWriter w, CareerState state)
    {
        w.WriteStartObject("crew");
        w.WriteNumber("nextId", state.Hands.NextCrewId);
        w.WriteStartArray("members");
        foreach (var m in state.Hands.Crew)
        {
            WriteMember(w, m);
        }

        w.WriteEndArray();
        w.WriteStartArray("pairing");
        // A pairing whose plane has left the gang is dropped.
        foreach (var (plane, pilot) in state.LastPairing.Where(p => state.Planes.Any(q => q.Build.Name == p.Key)))
        {
            w.WriteStartObject();
            w.WriteString("plane", plane);
            w.WriteNumber("pilot", pilot);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    // Optional, written only for a captain the player made. Its picture is named as an own decal is.
    private static void WriteCaptain(Utf8JsonWriter w, OwnCaptain? captain, Func<byte[], string?> picture)
    {
        if (captain == null)
        {
            return;
        }

        w.WriteStartObject("captain");
        w.WriteString("first", captain.First);
        w.WriteString("call", captain.Call);
        w.WriteString("last", captain.Last);
        w.WriteString("pronoun", captain.Pronoun.ToString());
        w.WriteStartObject("answers");
        foreach (var (question, answer) in captain.Answers.OrderBy(a => a.Key))
        {
            w.WriteString(question.ToString(), answer);
        }

        w.WriteEndObject();
        if (captain.Words is { } words)
        {
            w.WriteString("words", words);
        }

        if (captain.Photo is { } photo)
        {
            w.WriteString("photo", photo);
        }

        if (captain.Picture is { } own && picture(own) is { } key)
        {
            w.WriteString("picture", key);
        }

        w.WriteEndObject();
    }

    // Every text is cut as the page cuts it, since the save may be another machine's.
    private static OwnCaptain ReadCaptain(JsonElement c, Func<string, byte[]?> picture)
    {
        string? Text(string key) => c.TryGetProperty(key, out var v) ? v.GetString() : null;
        return new OwnCaptain(Text("first"), Text("call"), Text("last"), Enum.Parse<CaptainPronoun>(Text("pronoun") ?? string.Empty))
        {
            Answers = Enum.GetValues<CaptainQuestion>().Where(q => c.GetProperty("answers").TryGetProperty(q.ToString(), out _))
                .ToDictionary(q => q, q => OwnCaptain.KeyOf(c.GetProperty("answers").GetProperty(q.ToString()).GetString())),
            Words = ModPeople.Plain(Text("words"), OwnCaptain.MaxWords) is { Length: > 0 } words ? words : null,
            Photo = Text("photo"),
            Picture = Text("picture") is { } own ? picture(own) : null,
        };
    }

    // One hand whole: a crew member, or a player's own person on offer or in the brig.
    private static void WriteMember(Utf8JsonWriter w, CrewMember m)
    {
        w.WriteStartObject();
        w.WriteNumber("id", m.Id);
        w.WriteString("name", m.Name);
        w.WriteString("role", m.Role.ToString());
        w.WriteNumber("wage", m.Wage);
        // Optional, written only when set: a member without them is at the starting morale, no traitor, not down, no rival.
        if (m.Morale != CareerTunes.Default.Crew.StartingMorale)
        {
            w.WriteNumber("morale", m.Morale);
        }

        if (m.MoraleCause != MoraleCause.None)
        {
            w.WriteString("moraleCause", m.MoraleCause.ToString());
        }

        if (m.Traitor)
        {
            w.WriteBoolean("traitor", true);
        }

        if (m.Downed)
        {
            w.WriteBoolean("downed", true);
        }

        if (m.Rival is { } rival)
        {
            w.WriteString("rival", rival);
        }

        if (m.IsGroundCrew)
        {
            w.WriteNumber("skill", m.Skill);
        }
        else
        {
            w.WriteString("injury", m.Injury.ToString());
            w.WriteNumber("injuryDays", m.InjuryDaysLeft);
            w.WriteNumber("sorties", m.Sorties);
            w.WriteNumber("kills", m.Kills);
            if (m.Crashes > 0)
            {
                w.WriteNumber("crashes", m.Crashes);
            }
        }

        // A captain without them has the ratings of one who is not settled (CrewMember.Settled).
        if (m.IsPilot || m.Settled)
        {
            w.WriteStartArray("skills");
            foreach (var skill in Enum.GetValues<PilotSkill>())
            {
                w.WriteNumberValue(m[skill]);
            }

            w.WriteEndArray();
            WriteHidden(w, m.Hidden);

            w.WriteNumber("experience", m.Experience);

            // Optional on read: a pilot without them is at level 0 with no points, its experience cut short of level 1.
            w.WriteNumber("level", m.Level);
            w.WriteNumber("points", m.StatPoints);
            w.WriteString("traits", m.Traits.ToString());
        }

        WriteFile(w, m.File);

        // Optional, written only for a player's own person.
        WritePerson(w, m.Person, m.Bio);
        w.WriteEndObject();
    }

    private static void WritePerson(Utf8JsonWriter w, string? person, string? bio)
    {
        if (person != null)
        {
            w.WriteString("person", person);
        }

        if (bio != null)
        {
            w.WriteString("bio", bio);
        }
    }

    // The rival gangs, the aces' roster and the offers taken. Fields at their defaults are left out.
    private static void WriteRivals(Utf8JsonWriter w, Rivals rivals)
    {
        w.WriteStartObject("rivals");
        w.WriteNumber("nextAce", rivals.NextAceId);
        w.WriteStartArray("gangs");
        foreach (var r in rivals.All)
        {
            w.WriteStartObject();
            w.WriteString("faction", r.Faction);
            w.WriteString("home", r.Home.ToString());
            w.WriteNumber("strength", r.Strength);
            w.WriteNumber("grudge", r.Grudge);
            w.WriteNumber("lieutenants", r.Lieutenants);
            if (r.Beaten)
            {
                w.WriteBoolean("beaten", true);
            }

            if (r.Openings.Count > 0)
            {
                w.WriteStartArray("openings");
                r.Openings.ForEach(w.WriteNumberValue);
                w.WriteEndArray();
            }

            // Optional, written only while allied: a gang without them has no ally.
            if (r.Ally != null)
            {
                w.WriteString("ally", r.Ally);
                w.WriteString("pact", r.Pact.ToString());
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("aces");
        foreach (var a in rivals.Aces)
        {
            w.WriteStartObject();
            w.WriteNumber("id", a.Id);
            w.WriteString("gang", a.Gang);
            w.WriteString("name", a.Name);
            w.WriteString("militia", a.Militia);
            w.WriteNumber("airframe", a.Airframe);
            w.WriteStartArray("skills");
            Array.ForEach(a.Skills, w.WriteNumberValue);
            w.WriteEndArray();

            // Optional, written only for a defected crewman or a player's own person: an ace without it holds its four ratings alone.
            if (a.Stats is { } stats)
            {
                w.WriteStartArray("stats");
                Array.ForEach(stats, w.WriteNumberValue);
                w.WriteEndArray();
            }

            WriteHidden(w, a.Hidden);
            WritePerson(w, a.Person, a.Bio);
            w.WriteString("traits", a.Traits.ToString());
            w.WriteString("state", a.State.ToString());
            if (a.Grudge)
            {
                w.WriteBoolean("grudge", true);
            }

            if (a.ReturnsOnWeek > 0)
            {
                w.WriteNumber("returns", a.ReturnsOnWeek);
            }

            if (a.Leader)
            {
                w.WriteBoolean("leader", true);
            }

            // Optional, written only for an ace outside a pirate gang or a law ace: an ace without it is law exactly when outside a gang.
            if (a.Law || !Factions.Shipped.IsGang(a.Gang))
            {
                w.WriteBoolean("law", a.Law);
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("taken");
        foreach (var t in rivals.Taken)
        {
            w.WriteStartObject();
            w.WriteString("port", t.Port);
            w.WriteNumber("id", t.Id);
            w.WriteNumber("expires", t.ExpiresOn);
            w.WriteString("by", t.Rival);
            w.WriteEndObject();
        }

        w.WriteEndArray();

        // Optional, written only once a pact has formed or broken: a file without it has no alliance record.
        if (rivals.News.Count > 0)
        {
            w.WriteStartArray("allianceNews");
            foreach (var n in rivals.News)
            {
                w.WriteStartObject();
                w.WriteNumber("day", n.Day);
                w.WriteString("gang", n.Gang);
                w.WriteString("ally", n.Ally);
                w.WriteBoolean("formed", n.Formed);
                if (n.Pact is { } pact)
                {
                    w.WriteString("pact", pact.ToString());
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    private static Rivals ReadRivals(JsonElement r, ulong seed)
    {
        bool Flag(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.GetBoolean();
        var gangs = r.GetProperty("gangs").EnumerateArray().Select(g =>
        {
            var rival = new Rival(g.GetProperty("faction").GetString() ?? string.Empty, Enum.Parse<CareerRegion>(g.GetProperty("home").GetString() ?? string.Empty),
                g.GetProperty("strength").GetInt32(), g.GetProperty("lieutenants").GetInt32())
            {
                Grudge = g.GetProperty("grudge").GetInt32(),
                Beaten = Flag(g, "beaten"),
                Ally = g.TryGetProperty("ally", out var ally) ? ally.GetString() : null,
                Pact = g.TryGetProperty("pact", out var pact) ? Enum.Parse<PactKind>(pact.GetString() ?? string.Empty) : PactKind.Shelter,
            };
            if (g.TryGetProperty("openings", out var openings))
            {
                rival.Openings.AddRange(openings.EnumerateArray().Select(o => o.GetInt32()));
            }

            return rival;
        }).ToList();
        var aces = r.GetProperty("aces").EnumerateArray().Select(a => new RosterAce(
            a.GetProperty("id").GetInt32(),
            a.GetProperty("gang").GetString() ?? string.Empty,
            ModPeople.Plain(a.GetProperty("name").GetString(), ModPeople.MaxName),
            a.GetProperty("militia").GetString() ?? string.Empty,
            a.GetProperty("skills").EnumerateArray().Select(s => s.GetInt32()).ToArray(),
            Enum.Parse<PilotTraits>(a.GetProperty("traits").GetString() ?? string.Empty))
        {
            Airframe = a.GetProperty("airframe").GetInt32(),
            State = Enum.Parse<AceState>(a.GetProperty("state").GetString() ?? string.Empty),
            Grudge = Flag(a, "grudge"),
            ReturnsOnWeek = a.TryGetProperty("returns", out var returns) ? returns.GetInt32() : 0,
            Leader = Flag(a, "leader"),
            Stats = a.TryGetProperty("stats", out var stats) ? stats.EnumerateArray().Select(s => s.GetInt32()).ToArray() : null,
            Hidden = ReadHidden(a),
            Person = ReadPerson(a),
            Bio = ReadBio(a),

            // An ace without the key is a nation's law ace exactly when it sits outside a pirate gang.
            Law = a.TryGetProperty("law", out var law) ? law.GetBoolean() : !Factions.Shipped.IsGang(a.GetProperty("gang").GetString()),
        }).ToList();
        var taken = r.GetProperty("taken").EnumerateArray().Select(t => new TakenOffer(
            t.GetProperty("port").GetString() ?? string.Empty,
            t.GetProperty("id").GetInt32(),
            t.GetProperty("expires").GetInt32(),
            t.GetProperty("by").GetString() ?? string.Empty)).ToList();
        // A file without it has no alliance record; a record without a known "pact" has no kind.
        var news = r.TryGetProperty("allianceNews", out var pacts)
            ? pacts.EnumerateArray().Select(n => new AllianceNews(n.GetProperty("day").GetInt32(), n.GetProperty("gang").GetString() ?? string.Empty,
                n.GetProperty("ally").GetString() ?? string.Empty, n.GetProperty("formed").GetBoolean(),
                n.TryGetProperty("pact", out var kind) && kind.ValueKind == JsonValueKind.String && Enum.TryParse<PactKind>(kind.GetString(), out var pact) && Enum.IsDefined(pact) ? pact : null)).ToList()
            : new List<AllianceNews>();
        var rivals = new Rivals(seed, Factions.Shipped, AceNames.Shipped);
        rivals.Restore(gangs, aces, taken, r.GetProperty("nextAce").GetInt32(), news);
        return rivals;
    }

    // The last pairing is optional: a crew written before it pairs nobody.
    private static Dictionary<string, int> ReadPairing(JsonElement crew)
    {
        var pairing = new Dictionary<string, int>(StringComparer.Ordinal);
        if (crew.TryGetProperty("pairing", out var entries))
        {
            foreach (var p in entries.EnumerateArray())
            {
                pairing[p.GetProperty("plane").GetString() ?? string.Empty] = p.GetProperty("pilot").GetInt32();
            }
        }

        return pairing;
    }

    private static CrewMember ReadMember(JsonElement m, CareerTunes tunes)
    {
        int Int(string key) => m.TryGetProperty(key, out var v) ? v.GetInt32() : 0;
        T Word<T>(string key)
            where T : struct, Enum => m.TryGetProperty(key, out var v) ? Enum.Parse<T>(v.GetString() ?? string.Empty) : default;

        var member = new CrewMember(ModPeople.Plain(m.GetProperty("name").GetString(), ModPeople.MaxName), Enum.Parse<CrewRole>(m.GetProperty("role").GetString() ?? string.Empty))
        {
            Id = m.GetProperty("id").GetInt32(),
            Wage = Int("wage"),
            Skill = Int("skill"),
            Injury = Word<InjuryState>("injury"),
            InjuryDaysLeft = Int("injuryDays"),
            Experience = Int("experience"),
            Traits = Word<PilotTraits>("traits"),
            Sorties = Int("sorties"),
            Kills = Int("kills"),
            Crashes = Int("crashes"),
            Traitor = m.TryGetProperty("traitor", out var traitor) && traitor.GetBoolean(),
            Downed = m.TryGetProperty("downed", out var downed) && downed.GetBoolean(),
            Rival = m.TryGetProperty("rival", out var rival) ? rival.GetString() : null,
            MoraleCause = Word<MoraleCause>("moraleCause"),
            File = ReadFile(m),
            Person = ReadPerson(m),
            Bio = ReadBio(m),
        };
        if (m.TryGetProperty("morale", out var morale))
        {
            member.Morale = morale.GetInt32();
        }
        member.Hidden = ReadHidden(m);

        // A pilot saved with the four grouped skills takes the six stats and the hidden three they fed.
        if (m.TryGetProperty("skills", out var skills))
        {
            var ratings = skills.EnumerateArray().Select(s => s.GetInt32()).ToArray();
            bool four = ratings.Length == 4;
            member.SetSkills(four ? CrewMember.FromFour(ratings) : ratings);
            member.Hidden ??= four ? CrewMember.HiddenFromFour(ratings) : null;
        }

        (member.Level, member.StatPoints) = (Int("level"), Int("points"));

        // A pilot without a level may bank a level's cost; it counts toward that level and buys none.
        if (!m.TryGetProperty("level", out _) && member.IsPilot)
        {
            member.Experience = Math.Min(member.Experience, member.NextLevelCost(tunes) - 1);
        }

        return member;
    }

    private static string? ReadPerson(JsonElement hand) => hand.TryGetProperty("person", out var person) ? person.GetString() : null;

    // Cut on reading: a co-op host's save can hold a text of any length.
    private static string? ReadBio(JsonElement hand) => hand.TryGetProperty("bio", out var bio) ? ModPeople.Plain(bio.GetString(), ModPeople.MaxBio) : null;

    // Optional, written only once drawn: a hand without it is given one when the career opens or saves (CareerState.FileHands).
    private static void WriteFile(Utf8JsonWriter w, PersonnelFile? file)
    {
        if (file == null)
        {
            return;
        }

        w.WriteStartObject("file");
        if (file.Photo != null)
        {
            w.WriteString("photo", file.Photo);
        }

        w.WriteNumber("town", file.Town);
        w.WriteNumber("outfit", file.Outfit);
        w.WriteNumber("from", file.From);
        w.WriteNumber("before", file.Before);
        w.WriteString("trait", file.Trait.ToString());
        w.WriteNumber("like", file.Like);
        w.WriteEndObject();
    }

    private static PersonnelFile? ReadFile(JsonElement hand) => !hand.TryGetProperty("file", out var f) ? null : new PersonnelFile(
        f.TryGetProperty("photo", out var photo) ? photo.GetString() : null,
        f.GetProperty("town").GetInt32(),
        f.GetProperty("outfit").GetInt32(),
        f.GetProperty("from").GetInt32(),
        f.GetProperty("before").GetInt32(),
        Enum.Parse<PilotTraits>(f.GetProperty("trait").GetString() ?? string.Empty),
        f.GetProperty("like").GetInt32());

    // Optional, written only once rolled: a pilot without it rolls them on load, an ace without it has none.
    private static void WriteHidden(Utf8JsonWriter w, HiddenStats? hidden)
    {
        if (hidden is { } h)
        {
            w.WriteStartArray("hidden");
            Array.ForEach(h.ToArray(), w.WriteNumberValue);
            w.WriteEndArray();
        }
    }

    private static HiddenStats? ReadHidden(JsonElement e) =>
        e.TryGetProperty("hidden", out var h) ? HiddenStats.Of(h.EnumerateArray().Select(s => s.GetInt32()).ToArray()) : null;

    private static void WriteRounds(Utf8JsonWriter w, IEnumerable<KeyValuePair<AmmoLine, int>> rounds)
    {
        w.WriteStartArray("rounds");
        foreach (var (line, n) in rounds)
        {
            w.WriteStartObject();
            w.WriteNumber("calibre", line.Calibre);
            w.WriteString("kind", line.Kind.ToString());
            w.WriteNumber("count", n);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static List<KeyValuePair<AmmoLine, int>> ReadRounds(JsonElement owner) =>
        owner.GetProperty("rounds").EnumerateArray()
            .Select(r => new KeyValuePair<AmmoLine, int>(
                new AmmoLine(r.GetProperty("calibre").GetInt32(), Enum.Parse<AmmoKind>(r.GetProperty("kind").GetString() ?? string.Empty)),
                r.GetProperty("count").GetInt32()))
            .ToList();

    private static void WriteRockets(Utf8JsonWriter w, IEnumerable<KeyValuePair<string, int>> rockets)
    {
        w.WriteStartArray("rockets");
        foreach (var (id, n) in rockets)
        {
            w.WriteStartObject();
            w.WriteString("id", id);
            w.WriteNumber("count", n);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static List<KeyValuePair<string, int>> ReadRockets(JsonElement owner) =>
        owner.GetProperty("rockets").EnumerateArray()
            .Select(r => new KeyValuePair<string, int>(r.GetProperty("id").GetString() ?? string.Empty, r.GetProperty("count").GetInt32()))
            .ToList();

    // Jobs.Launch: per seat its plane, its flier and the loads it carried.
    private static void WriteLaunch(Utf8JsonWriter w, IReadOnlyList<PlaneReport> launch)
    {
        w.WriteStartArray("launch");
        foreach (var seat in launch)
        {
            w.WriteStartObject();
            w.WriteNumber("plane", seat.Plane);
            if (seat.Pilot is { } pilot)
            {
                w.WriteNumber("pilot", pilot);
            }

            WriteRounds(w, seat.RoundsFired);
            WriteRockets(w, seat.RocketsFired);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    // A negative plane is a loaned seat's (SortieOrder.LoanPlane, B14).
    private static List<PlaneReport> ReadLaunch(JsonElement launch, int planes) => launch.EnumerateArray().Select(s => new PlaneReport
    {
        Plane = s.GetProperty("plane").GetInt32() is var plane && plane < planes ? plane : throw new FormatException("launch seat names no plane"),
        Pilot = s.TryGetProperty("pilot", out var pilot) ? pilot.GetInt32() : null,
        RoundsFired = ReadRounds(s).ToDictionary(r => r.Key, r => r.Value),
        RocketsFired = ReadRockets(s).ToDictionary(r => r.Key, r => r.Value, StringComparer.Ordinal),
    }).ToList();

    private static void WriteGuns(Utf8JsonWriter w, IEnumerable<KeyValuePair<GunStock, int>> guns)
    {
        w.WriteStartArray("guns");
        foreach (var (g, n) in guns)
        {
            w.WriteStartObject();
            w.WriteNumber("calibre", g.Calibre);
            w.WriteBoolean("damaged", g.Damaged);
            w.WriteNumber("count", n);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static List<KeyValuePair<GunStock, int>> ReadGuns(JsonElement owner) =>
        owner.TryGetProperty("guns", out var guns)
            ? guns.EnumerateArray()
                .Select(g => KeyValuePair.Create(new GunStock(g.GetProperty("calibre").GetInt32(), g.GetProperty("damaged").GetBoolean()), g.GetProperty("count").GetInt32()))
                .ToList()
            : new();

    private static void WriteEngines(Utf8JsonWriter w, IEnumerable<KeyValuePair<EngineStock, int>> engines)
    {
        w.WriteStartArray("engines");
        foreach (var (e, n) in engines)
        {
            w.WriteStartObject();
            w.WriteNumber("size", e.Size);
            w.WriteNumber("id", e.Id);
            w.WriteBoolean("damaged", e.Damaged);
            w.WriteNumber("count", n);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static List<KeyValuePair<EngineStock, int>> ReadEngines(JsonElement owner) =>
        owner.TryGetProperty("engines", out var engines)
            ? engines.EnumerateArray()
                .Select(e => KeyValuePair.Create(
                    new EngineStock(e.GetProperty("size").GetInt32(), e.GetProperty("id").GetInt32(), e.GetProperty("damaged").GetBoolean()),
                    e.GetProperty("count").GetInt32()))
                .ToList()
            : new();

    private static void WriteSalvage(Utf8JsonWriter w, CareerState state)
    {
        w.WriteStartObject("salvage");
        w.WriteNumber("points", state.Spoils.SalvagePoints);
        w.WriteStartArray("items");
        foreach (var item in state.Spoils.Salvage)
        {
            w.WriteStartObject();
            w.WriteString("kind", item.Kind.ToString());
            w.WriteNumber("airframe", item.Airframe);
            w.WriteNumber("calibre", item.Gun.Calibre ?? -1);
            w.WriteBoolean("twin", item.Gun.Twin);
            w.WriteNumber("engine", item.Engine);
            w.WriteString("rocket", item.Rocket);
            w.WriteNumber("rockets", item.Rockets);
            if (item.Kind == SalvageKind.Rounds)
            {
                w.WriteString("ammo", item.Ammo.ToString());
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static SalvageItem ReadSalvageItem(JsonElement s)
    {
        int calibre = s.GetProperty("calibre").GetInt32();
        return new SalvageItem(
            Enum.Parse<SalvageKind>(s.GetProperty("kind").GetString() ?? string.Empty),
            s.GetProperty("airframe").GetInt32(),
            calibre < 0 ? default : new GunChoice(calibre, s.GetProperty("twin").GetBoolean()),
            s.GetProperty("engine").GetInt32(),
            s.GetProperty("rocket").GetString() ?? string.Empty,
            s.GetProperty("rockets").GetInt32(),
            s.TryGetProperty("ammo", out var ammo) ? Enum.Parse<AmmoKind>(ammo.GetString() ?? string.Empty) : AmmoKind.Slug);
    }

    // The ship's name, class, livery, paint job and logo, and each module's level by name. Then the shipyard's work and the wrecked cells, each written only when set.
    private static void WriteZeppelin(Utf8JsonWriter w, Zeppelin zeppelin, Func<byte[], string?> picture)
    {
        w.WriteStartObject("zeppelin");
        w.WriteString("name", zeppelin.Name);
        w.WriteString("class", zeppelin.Class);
        w.WriteString("livery", zeppelin.Livery);
        if (zeppelin.Paint is { } paint)
        {
            w.WriteString("paint", paint);
        }

        if (zeppelin.LogoDecal is { } logo)
        {
            w.WriteNumber("logo", logo);
        }

        if (zeppelin.LogoPicture is { } pixels && picture(pixels) is { } key)
        {
            w.WriteString("logoPicture", key);
        }

        if (zeppelin.Wires)
        {
            w.WriteBoolean("wires", true);
        }

        w.WriteStartObject("levels");
        foreach (var module in Enum.GetValues<ZeppelinModule>())
        {
            w.WriteNumber(module.ToString(), zeppelin.Level(module));
        }

        w.WriteEndObject();
        if (zeppelin.Work is { } work)
        {
            w.WriteStartObject("work");
            w.WriteString("module", work.Module.ToString());
            w.WriteNumber("days", work.DaysLeft);
            if (work.Repair)
            {
                w.WriteBoolean("repair", true);
            }

            w.WriteEndObject();
        }

        if (zeppelin.GasCellsWrecked)
        {
            w.WriteBoolean("cellsWrecked", true);
        }

        w.WriteEndObject();
    }

    // A ship's name as a save holds it, null where the file omits it. ⚠ The save may be another machine's, so clean it here.
    private static string? ShipName(JsonElement ship) =>
        ship.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? ShipNames.Clean(name.GetString()) : null;

    // A module the levels omit stays at level 1. A class the file omits or no shipped class file names reads as the start's,
    // as a held event the table lacks reads as none.
    private static void ReadZeppelin(JsonElement z, Zeppelin zeppelin, Func<string, byte[]?> picture)
    {
        _ = zeppelin.Rename(ShipName(z));
        if (z.TryGetProperty("class", out var cls) && cls.GetString() is { } name && ZeppelinCatalogue.Shipped.Classes.ContainsKey(name))
        {
            zeppelin.Class = name;
        }

        // A livery the file omits or the table lacks reads as the gang's own.
        if (z.TryGetProperty("livery", out var livery) && livery.GetString() is { } id)
        {
            _ = zeppelin.PickLivery(id);
        }

        // A paint job the file omits, or the class no longer lists for the livery, reads as the livery's default.
        if (z.TryGetProperty("paint", out var paint) && paint.GetString() is { } job)
        {
            _ = zeppelin.PickPaint(job);
        }

        // A logo the file omits, or one that does not read, is the livery's own.
        _ = zeppelin.PickLogo(
            z.TryGetProperty("logo", out var logo) && logo.ValueKind == JsonValueKind.Number && logo.TryGetInt32(out int decal) ? decal : null,
            z.TryGetProperty("logoPicture", out var own) && own.ValueKind == JsonValueKind.String ? picture(own.GetString()!) : null);

        // Wires the file omits are not fitted.
        zeppelin.Wires = z.TryGetProperty("wires", out var wires) && wires.ValueKind == JsonValueKind.True;

        if (z.TryGetProperty("levels", out var levels))
        {
            foreach (var level in levels.EnumerateObject())
            {
                zeppelin.SetLevel(Enum.Parse<ZeppelinModule>(level.Name), level.Value.GetInt32());
            }
        }

        if (z.TryGetProperty("work", out var work))
        {
            zeppelin.Work = new YardWork(
                Enum.Parse<ZeppelinModule>(work.GetProperty("module").GetString() ?? string.Empty),
                Math.Max(1, work.GetProperty("days").GetInt32()),
                work.TryGetProperty("repair", out var repair) && repair.GetBoolean());
        }

        zeppelin.GasCellsWrecked = z.TryGetProperty("cellsWrecked", out var wrecked) && wrecked.GetBoolean();
    }

    // One port's shelf, hired recruit slots and board, the shape a version 2 file kept at its root.
    private static void WritePort(Utf8JsonWriter w, PortState port)
    {
        w.WriteStartObject("shelf");
        WriteRounds(w, port.Shelf.SpecialistStock);
        WriteRockets(w, port.Shelf.RocketStock);
        w.WriteStartArray("airframes");
        foreach (var (airframe, n) in port.Shelf.Airframes)
        {
            w.WriteStartObject();
            w.WriteNumber("airframe", airframe);
            w.WriteNumber("count", n);
            w.WriteEndObject();
        }

        w.WriteEndArray();

        // Optional, written only when the shelf holds used offers: a save without it has none.
        if (port.Shelf.Used.Count > 0)
        {
            w.WriteStartArray("used");
            foreach (var offer in port.Shelf.Used)
            {
                w.WriteStartObject();
                w.WriteNumber("airframe", offer.Airframe);
                w.WriteNumber("seed", offer.Seed);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        WriteGuns(w, port.Shelf.Guns.Select(p => KeyValuePair.Create(new GunStock(p.Key), p.Value)));
        WriteEngines(w, port.Shelf.Engines);

        // The cheap goods' crates by goods name, a sold-out good at zero; a save without it rolls this week's (#465).
        w.WriteStartObject("goods");
        foreach (var (kind, n) in port.Shelf.Goods)
        {
            w.WriteNumber(kind.ToString(), n);
        }

        w.WriteEndObject();
        w.WriteEndObject();
        w.WriteStartObject("recruits");

        // Optional, written only when fame lifted the week's band.
        if (port.Recruits.SkillLift > 0)
        {
            w.WriteNumber("lift", port.Recruits.SkillLift);
        }

        w.WriteStartArray("hired");
        foreach (int slot in port.Recruits.HiredSlots)
        {
            w.WriteNumberValue(slot);
        }

        w.WriteEndArray();

        // Optional, the player's own people on offer whole, each with its slot: no roll makes them again.
        var people = port.Recruits.Slots.Select((hand, slot) => (hand, slot)).Where(r => r.hand.Person != null && !port.Recruits.HiredSlots.Contains(r.slot)).ToList();
        if (people.Count > 0)
        {
            w.WriteStartArray("people");
            foreach (var (hand, slot) in people)
            {
                w.WriteStartObject();
                w.WriteNumber("slot", slot);
                w.WritePropertyName("hand");
                WriteMember(w, hand);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        // Optional, one entry a slot, written only once the gang has moored here this week.
        if (port.Recruits.Slots.Any(r => r.File != null))
        {
            w.WriteStartArray("files");
            foreach (var recruit in port.Recruits.Slots)
            {
                w.WriteStartObject();
                WriteFile(w, recruit.File);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
        w.WriteStartObject("board");
        w.WriteNumber("nextId", port.Board.NextId);
        w.WriteStartArray("offers");
        foreach (var offer in port.Board.Offers)
        {
            WriteContract(w, offer);
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void ReadPort(JsonElement owner, CareerState state, PortState port)
    {
        var shelf = owner.GetProperty("shelf");
        port.Shelf.Restore(ReadRounds(shelf), ReadRockets(shelf));
        if (shelf.TryGetProperty("airframes", out var airframes))
        {
            port.Shelf.RestoreMarket(
                airframes.EnumerateArray().Select(a => KeyValuePair.Create(a.GetProperty("airframe").GetInt32(), a.GetProperty("count").GetInt32())).ToList(),
                ReadGuns(shelf).Select(p => KeyValuePair.Create(p.Key.Calibre, p.Value)).ToList(),
                ReadEngines(shelf),
                shelf.TryGetProperty("used", out var used)
                    ? used.EnumerateArray().Select(u => new UsedOffer(u.GetProperty("airframe").GetInt32(), u.GetProperty("seed").GetUInt64())).ToList()
                    : new List<UsedOffer>());
        }
        else
        {
            // A save from before the market rolls this week's market as the payday did.
            port.Shelf.RestockMarket(port.Seed, state.Week, state.Tunes);
        }

        if (shelf.TryGetProperty("goods", out var goods))
        {
            port.Shelf.RestoreGoods(goods.EnumerateObject().Select(g => KeyValuePair.Create(Enum.Parse<GoodsKind>(g.Name), g.Value.GetInt32())).ToList());
        }
        else
        {
            port.Shelf.RestockGoods(port.Seed, state.Week, port.Port.Cheap, state.Tunes);
        }

        // The pool rerolls from the seed and the saved day's week; only its hired slots and the player's own people are saved.
        if (owner.TryGetProperty("recruits", out var recruits))
        {
            // A pool fame lifted rerolls with its saved lift; one without it rolled with none.
            if (recruits.TryGetProperty("lift", out var lift))
            {
                port.Recruits.Restock(port.Seed, state.Week, state.Tunes, lift.GetInt32());
            }

            port.Recruits.RestoreHired(recruits.GetProperty("hired").EnumerateArray().Select(s => s.GetInt32()));
            if (recruits.TryGetProperty("people", out var people))
            {
                foreach (var person in people.EnumerateArray())
                {
                    port.Recruits.Seat(person.GetProperty("slot").GetInt32(), ReadMember(person.GetProperty("hand"), state.Tunes));
                }
            }

            if (recruits.TryGetProperty("files", out var files))
            {
                foreach (var (recruit, file) in port.Recruits.Slots.Zip(files.EnumerateArray()))
                {
                    recruit.File = ReadFile(file);
                }
            }
        }

        var board = owner.GetProperty("board");
        port.Board.Restore(
            board.GetProperty("nextId").GetInt32(),
            board.GetProperty("offers").EnumerateArray().Select(c => ReadContract(c, state.Rivals)).ToList());
    }

    private static void WriteTreasure(Utf8JsonWriter w, Treasure treasure)
    {
        w.WriteStartObject();
        w.WriteString("id", treasure.Id);
        w.WriteNumber("value", treasure.Value);
        if (treasure.AskedOn is { } asked)
        {
            w.WriteNumber("askedOn", asked);
        }

        w.WriteEndObject();
    }

    private static Treasure ReadTreasure(JsonElement t) =>
        new(t.GetProperty("id").GetString() ?? string.Empty, t.GetProperty("value").GetInt32(), t.TryGetProperty("askedOn", out var asked) ? asked.GetInt32() : null);

    private static void WriteContract(Utf8JsonWriter w, Contract c)
    {
        w.WriteStartObject();
        w.WriteNumber("id", c.Id);
        w.WriteString("job", c.Job.ToString());
        w.WriteString("employer", c.Employer.ToString());
        w.WriteNumber("threat", c.Threat);
        w.WriteNumber("fee", c.Fee);
        w.WriteNumber("offeredOn", c.OfferedOn);
        w.WriteNumber("expiresOn", c.ExpiresOn);
        w.WriteNumber("seed", c.Seed);
        w.WriteString("chapter", c.Chapter);
        if (c.Terms != Negotiation.None)
        {
            w.WriteStartObject("terms");
            w.WriteNumber("fee", c.Terms.Fee);
            w.WriteNumber("salvage", c.Terms.Salvage);
            w.WriteNumber("expenses", c.Terms.Expenses);

            // Optional, written only when spent, so a contract on the other three terms keeps their keys alone.
            if (c.Terms.NoQuestions > 0)
            {
                w.WriteNumber("noQuestions", c.Terms.NoQuestions);
            }

            w.WriteEndObject();
        }

        if (c.EmployerFaction != null)
        {
            w.WriteString("employerFaction", c.EmployerFaction);
        }

        if (c.TargetFaction != null)
        {
            w.WriteString("targetFaction", c.TargetFaction);
        }

        if (c.Support)
        {
            w.WriteBoolean("support", true);
        }

        if (c.DoubleCross)
        {
            w.WriteBoolean("cross", true);
        }

        if (c.Event is { } kind)
        {
            w.WriteString("event", kind.ToString());
        }

        // Optional, written only when set: a contract without them is no defence on the way, no staked race, no unique
        // contract and no wingman's rescue.
        if (c.OnTheWay is { } way)
        {
            w.WriteString("onTheWay", way.ToString());
        }

        if (c.Stake > 0)
        {
            w.WriteNumber("stake", c.Stake);
        }

        if (c.Preset is { } preset)
        {
            w.WriteNumber("preset", preset);
        }

        if (c.Downed is { } downed)
        {
            w.WriteNumber("downed", downed);
        }

        if (c.Scenario is { } scenario)
        {
            w.WriteString("scenario", scenario);
            w.WriteString("scenarioHash", c.ScenarioHash);
        }

        // Optional, written only on a tip: a contract without a haul is paid by its fee.
        if (c.Tip)
        {
            w.WriteNumber("haul", c.Haul);
        }

        if (c.Treasure is { } treasure)
        {
            w.WritePropertyName("treasure");
            WriteTreasure(w, treasure);
        }

        if (c.Warned)
        {
            w.WriteBoolean("warned", true);
        }

        // Optional, written only on a tip bought from a broker or a commission one passed on.
        if (c.Broker is { } broker)
        {
            w.WriteString("broker", broker);
        }

        // Optional, written only on a broker chain's step.
        if (c.ChainSteps > 0)
        {
            w.WriteNumber("chainStep", c.ChainStep);
            w.WriteNumber("chainSteps", c.ChainSteps);
        }

        // Optional, written only over a generated world, its grid once a briefing solved it (PLAN-generated-worlds decision 21).
        if (c.Generated is { } stage)
        {
            w.WriteStartObject("generated");
            w.WriteString("biome", stage.Biome);
            w.WriteNumber("seed", stage.Seed);
            w.WriteBoolean("coast", stage.Coast);
            if (stage.Piece is { } piece)
            {
                w.WriteString("piece", piece.ToString());
            }

            if (stage.Grid is { } grid)
            {
                w.WriteStartArray("cells");
                foreach (string cell in grid.Cells)
                {
                    w.WriteStringValue(cell);
                }

                w.WriteEndArray();
                w.WriteStartArray("pins");
                foreach (string pin in grid.Pins)
                {
                    w.WriteStringValue(pin);
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        w.WriteEndObject();
    }

    // A contract saved without factions rolls them from its seed, as its board would have. One
    // without support has none, as every offer of an older save's neutral standing, and one without a cross none.
    // One without a generated world flies its chapter, and a generated one without a grid solves from its seed.
    private static Contract ReadContract(JsonElement c, Rivals rivals)
    {
        var contract = ReadContractTerms(c) with
        {
            Support = c.TryGetProperty("support", out var s) && s.GetBoolean(),
            DoubleCross = c.TryGetProperty("cross", out var x) && x.GetBoolean(),
            Event = c.TryGetProperty("event", out var e) ? Enum.Parse<EventSortieKind>(e.GetString() ?? string.Empty) : null,
            OnTheWay = c.TryGetProperty("onTheWay", out var way) ? Enum.Parse<DefenceKind>(way.GetString() ?? string.Empty) : null,
            Stake = c.TryGetProperty("stake", out var stake) ? stake.GetInt32() : 0,
            // A preset off the table loads as an ordinary contract.
            Preset = c.TryGetProperty("preset", out var preset) && UniqueContracts.PresetOf(preset.GetInt32()) != null ? preset.GetInt32() : null,
            Downed = c.TryGetProperty("downed", out var downed) ? downed.GetInt32() : null,
            // A scenario gone or changed since its offer is withdrawn from the board, and flies as generated once taken.
            Scenario = c.TryGetProperty("scenario", out var scenario) ? scenario.GetString() : null,
            ScenarioHash = c.TryGetProperty("scenarioHash", out var hash) ? hash.GetString() : null,
            Haul = c.TryGetProperty("haul", out var haul) ? haul.GetInt32() : 0,
            Treasure = c.TryGetProperty("treasure", out var treasure) ? ReadTreasure(treasure) : null,
            Warned = c.TryGetProperty("warned", out _),
            Broker = c.TryGetProperty("broker", out var broker) ? broker.GetString() : null,
            ChainStep = c.TryGetProperty("chainStep", out var step) ? step.GetInt32() : 0,
            ChainSteps = c.TryGetProperty("chainSteps", out var steps) ? steps.GetInt32() : 0,
            Generated = c.TryGetProperty("generated", out var g)
                ? new GeneratedStage(g.GetProperty("biome").GetString() ?? string.Empty, g.GetProperty("seed").GetInt32(), g.GetProperty("coast").GetBoolean(),
                    g.TryGetProperty("cells", out var cells)
                        ? new SavedGrid(cells.EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToArray(), g.GetProperty("pins").EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToArray())
                        : null,
                    g.TryGetProperty("piece", out var piece) ? Enum.Parse<SetPieceKind>(piece.GetString() ?? string.Empty) : null)
                : null,
        };

        // An event sortie names its factions as it was rolled, none included, as a unique contract and a wingman's rescue do.
        return c.TryGetProperty("employerFaction", out var employer) || contract.Event != null || contract.Unique || contract.Downed != null
            ? contract with
            {
                EmployerFaction = employer.ValueKind == JsonValueKind.String ? employer.GetString() : null,
                TargetFaction = c.TryGetProperty("targetFaction", out var target) ? target.GetString() : null,
            }
            : Factions.Shipped.Assign(contract, CareerTunes.Default, rivals);
    }

    // The chapter is optional: a version 2 contract flies Hawaii's world, the only one it had. The
    // terms are optional too: a contract without them was accepted on none.
    private static Contract ReadContractTerms(JsonElement c) => new(
        c.GetProperty("id").GetInt32(),
        Enum.Parse<JobType>(c.GetProperty("job").GetString() ?? string.Empty),
        Enum.Parse<EmployerKind>(c.GetProperty("employer").GetString() ?? string.Empty),
        c.GetProperty("threat").GetInt32(),
        c.GetProperty("fee").GetInt32(),
        c.GetProperty("offeredOn").GetInt32(),
        c.GetProperty("expiresOn").GetInt32(),
        c.GetProperty("seed").GetUInt64(),
        c.TryGetProperty("chapter", out var chapter) ? chapter.GetString() ?? CareerPorts.StartWorld : CareerPorts.StartWorld,
        c.TryGetProperty("terms", out var t)
            ? new Negotiation(t.GetProperty("fee").GetInt32(), t.GetProperty("salvage").GetInt32(), t.GetProperty("expenses").GetInt32(),
                t.TryGetProperty("noQuestions", out var noQuestions) ? noQuestions.GetInt32() : 0)
            : Negotiation.None);

    // Every act by id with its day and outcome, its next mission once one is met, then what a running act holds.
    private static void WriteLegends(Utf8JsonWriter w, Legends legends)
    {
        w.WriteStartObject("legends");
        w.WriteStartObject("acts");
        foreach (var act in legends.Acts)
        {
            w.WriteStartObject(act.Act.Id);
            w.WriteNumber("day", act.Day);
            w.WriteString("outcome", act.Outcome.ToString());
            if (act.Next > 0)
            {
                w.WriteNumber("next", act.Next);
            }

            w.WriteEndObject();
        }

        w.WriteEndObject();
        if (legends.HeldEvent is { } ev)
        {
            w.WritePropertyName("heldEvent");
            JsonSerializer.Serialize(w, ev, EventJson);
        }

        if (legends.HeldDefence is { } defence)
        {
            w.WriteString("heldDefence", defence.ToString());
        }

        w.WriteEndObject();
    }

    // An act the table lacks is dropped and one the save lacks keeps its default; a held event the table lacks reads as none.
    private static void ReadLegends(JsonElement saved, Legends legends)
    {
        var acts = saved.GetProperty("acts");
        foreach (var act in legends.Acts)
        {
            if (acts.TryGetProperty(act.Act.Id, out var a))
            {
                act.Day = a.GetProperty("day").GetInt32();
                act.Outcome = Enum.Parse<ActOutcome>(a.GetProperty("outcome").GetString() ?? string.Empty);
                act.Next = a.TryGetProperty("next", out var next) ? next.GetInt32() : 0;
            }
        }

        var ev = saved.TryGetProperty("heldEvent", out var e) ? e.Deserialize<PendingEvent>(EventJson) : null;
        legends.HeldEvent = CareerEvents.Shipped.Of(ev?.Id) != null ? ev : null;
        legends.HeldDefence = saved.TryGetProperty("heldDefence", out var d) ? Enum.Parse<DefenceKind>(d.GetString() ?? string.Empty) : null;
    }
}
