using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>When a <see cref="GangEvent"/> can fire. The save and the data name it.</summary>
public enum EventTrigger
{
    /// <summary>The zeppelin moors after a trip.</summary>
    Arrival,

    /// <summary>A payday spent moored; a payday on a trip rolls none.</summary>
    Payday,

    /// <summary>On a trip, held until the zeppelin moors and rolled ahead of an arrival event.</summary>
    Trip,
}

/// <summary>A sortie an event's choice asks for, pending in <see cref="Jobs.PendingEventSortie"/> until flown
/// (<see cref="Jobs.TakeEventSortie"/>) or, for the camera plane, until the next contract taken.</summary>
public enum EventSortieKind
{
    /// <summary>Two of the gang's pilots settle a quarrel in the air.</summary>
    PilotDuel,

    /// <summary>A merchant zeppelin in distress, defended.</summary>
    MerchantDefence,

    /// <summary>A merchant zeppelin in distress, robbed.</summary>
    MerchantRaid,

    /// <summary>A film studio's camera plane flies along on the next contract.</summary>
    CameraPlane,

    /// <summary>Mutineers make off with two of the gang's planes.</summary>
    Mutiny,

    /// <summary>Bounty hunters attack at the mooring.</summary>
    Hunters,
}

/// <summary>
/// What must hold for a <see cref="GangEvent"/> to be drawn; an unset field asks nothing. <see cref="Faction"/>
/// names whose standing the bounds and a choice's standing read. The member fields pick the event's crew member
/// past the captain. At least <see cref="Members"/> such members, or one, must exist when any is set or a choice
/// moves one member. A grudge bound, or a choice moving a grudge, needs a rival: the one with the highest grudge.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EventConditions
{
    /// <summary>The moored port's owner, the default.</summary>
    public const string Owner = "owner";

    /// <summary>The faction the gang stands best with, none while every standing is 0.</summary>
    public const string Best = "best";

    public int? HeatMin { get; init; }

    public int? HeatMax { get; init; }

    /// <summary><see cref="Owner"/>, <see cref="Best"/> or a faction id.</summary>
    public string Faction { get; init; } = Owner;

    public int? StandingMin { get; init; }

    public int? StandingMax { get; init; }

    public int? CashMin { get; init; }

    public int? CashMax { get; init; }

    public int? DebtMin { get; init; }

    public int? DebtMax { get; init; }

    /// <summary>Asks <see cref="Hands.MutinyBrewing"/>.</summary>
    public bool Mutiny { get; init; }

    /// <summary>Asks a moored port that is the law's (<see cref="Heat.Lawful"/>).</summary>
    public bool Lawful { get; init; }

    /// <summary>Asks the bounty hunters on the gang's trail (<see cref="Notoriety.HuntersOnTrail"/>). Answering the event loses it them.</summary>
    public bool OnTrail { get; init; }

    public bool CellsSound { get; init; }

    /// <summary>Asks someone in the brig.</summary>
    public bool Captive { get; init; }

    /// <summary>Asks room in the crew quarters.</summary>
    public bool QuartersRoom { get; init; }

    /// <summary>Asks a fit member of this role aboard; the event's member is then never of it.</summary>
    public CrewRole? Aboard { get; init; }

    public ZeppelinModule? Module { get; init; }

    public int? ModuleMin { get; init; }

    public int? ModuleMax { get; init; }

    public int? GrudgeMin { get; init; }

    public CrewRole? Role { get; init; }

    public PilotTraits? Trait { get; init; }

    public bool Traitor { get; init; }

    public int? MoraleMin { get; init; }

    public int? MoraleMax { get; init; }

    public int Members { get; init; }
}

/// <summary>One answer to an event and what it does. It moves cash, debt, the event's member's morale or everyone's,
/// standing with its faction, heat, fame and its rival's grudge. Its member may leave and a hand of <see cref="Joins"/>'
/// role may sign on. It may wreck the gas cells and ask for an event sortie.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class EventChoice
{
    public string Text { get; init; } = string.Empty;

    public int Cash { get; init; }

    public int Debt { get; init; }

    public int Morale { get; init; }

    public int CrewMorale { get; init; }

    public int Standing { get; init; }

    public int Heat { get; init; }

    public int Fame { get; init; }

    public int Grudge { get; init; }

    public bool Leaves { get; init; }

    public CrewRole? Joins { get; init; }

    public bool WreckCells { get; init; }

    public EventSortieKind? Sortie { get; init; }

    /// <summary>Pays <see cref="Jobs.ArrearsDue"/> when cash covers it, clearing the debt warning; otherwise nothing.</summary>
    public bool PayArrears { get; init; }

    /// <summary>Sells the treasure the event asks for at its price (<see cref="Spoils.FindBuyer"/>).</summary>
    public bool SellTreasure { get; init; }

    /// <summary>Signs the letter of marque <see cref="CareerEvents.LetterOffer"/> offers, or gives it back on <see cref="CareerEvents.LetterEnd"/>.</summary>
    public bool Letter { get; init; }

    /// <summary>Takes up the militia service <see cref="CareerEvents.LetterOffer"/> or <see cref="CareerEvents.ServiceOffer"/> offers, or
    /// leaves it on <see cref="CareerEvents.ServiceEnd"/>.</summary>
    public bool Service { get; init; }
}

/// <summary>One event of the table: its id, trigger, weight among the trigger's events whose conditions hold, the
/// text and two or three choices. Text may name the drawn subjects as {crew}, {faction}, {rival} and {port}.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class GangEvent
{
    public string Id { get; init; } = string.Empty;

    public EventTrigger Trigger { get; init; }

    public int Weight { get; init; } = 1;

    public EventConditions When { get; init; } = new();

    public string Text { get; init; } = string.Empty;

    public IReadOnlyList<EventChoice> Choices { get; init; } = Array.Empty<EventChoice>();

    internal bool NeedsMember => When.Role != null || When.Trait != null || When.Traitor || When.MoraleMin != null
        || When.MoraleMax != null || When.Members > 0 || Choices.Any(c => c.Morale != 0 || c.Leaves);

    internal bool NeedsRival => When.GrudgeMin != null || Choices.Any(c => c.Grudge != 0);
}

/// <summary>An event fired and waiting for its answer: its id, the day it fired, and the subjects drawn for it.
/// Those are a crew member's id, a faction id and a rival's faction id. A treasure's is its index in
/// <see cref="Spoils.Treasures"/>, with its buyer's price; a letter of marque's price is its bounty for a plane. Each is null when the event names none.</summary>
public sealed record PendingEvent(string Id, int Day, int? Crew = null, string? Faction = null, string? Rival = null, int? Treasure = null, int? Price = null);

/// <summary>
/// The events between sorties, read from the committed <c>CSVM/data/career_events.json</c>. A new event is a
/// row with no code change, and an unknown key fails the file. Each <see cref="Roll"/> draws on the <see cref="Stream"/>
/// dice keyed by the day and the trigger. It rolls the tunes' chance, then picks by weight among the events whose
/// conditions hold, then picks the event's member. The table's order is the draw order.
/// </summary>
public sealed class CareerEvents
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_events.json";

    /// <summary>The dice stream every event draw takes. ⚠ Never another system's stream: a draw there moves its rolls.</summary>
    public const string Stream = "event";

    /// <summary>The event a first missed instalment raises (<see cref="Jobs.MissedInstalment"/>); its weight 0 keeps it out of every draw.</summary>
    public const string DebtWarning = "debt-warning";

    /// <summary>The event a radio operator's catch of a sabotage or a tip-off raises over the culprit (<see cref="Jobs.Accept(int)"/>, <see cref="CareerState.Travel"/>).</summary>
    public const string TraitorSuspected = "traitor-suspicion";

    /// <summary>The event a broker's buyer for a treasure raises (<see cref="Spoils.FindBuyer"/>).</summary>
    public const string TreasureBuyer = "treasure-buyer";

    /// <summary>The event that offers a letter of marque (<see cref="Marque.Offer"/>, <see cref="Marque.Ask"/>).</summary>
    public const string LetterOffer = "letter-offer";

    /// <summary>The event that asks whether to give the letter of marque back (<see cref="Marque.Ask"/>).</summary>
    public const string LetterEnd = "letter-end";

    /// <summary>The event that offers a company's militia service alone (<see cref="Marque.Offer"/>, <see cref="Marque.Ask"/>).</summary>
    public const string ServiceOffer = "service-offer";

    /// <summary>The event that asks whether to leave the militia service (<see cref="Marque.Ask"/>).</summary>
    public const string ServiceEnd = "service-end";

    private const int ChanceDraw = 0;
    private const int PickDraw = 1;
    private const int MemberDraw = 2;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static CareerEvents? _shipped;

    private readonly GangEvent[] _all;

    public CareerEvents(IEnumerable<GangEvent> events)
    {
        _all = events.ToArray();
    }

    /// <summary>No events: nothing ever fires.</summary>
    public static CareerEvents None { get; } = new(Array.Empty<GangEvent>());

    /// <summary>The committed table, read on first use. The test assembly binds it from the
    /// repository's file, since <c>res://</c> needs the engine.</summary>
    public static CareerEvents Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    public IReadOnlyList<GangEvent> All => _all;

    /// <summary>The events of <paramref name="json"/>; one with no id or no choice is dropped, an unknown key throws.</summary>
    public static CareerEvents Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc();
        return new CareerEvents((doc.Events ?? new List<GangEvent>()).Where(e => e.Id.Length > 0 && e.Choices.Count > 0));
    }

    /// <summary>The committed file, or <see cref="None"/> when it is missing or unreadable.</summary>
    public static CareerEvents Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no events at {path}, none will fire");
                return None;
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            Log.Warn("core", $"career: cannot read the events at {path} ({e.Message}), none will fire");
            return None;
        }
    }

    /// <summary><paramref name="text"/> with the subjects of <paramref name="pending"/> named in place of {crew},
    /// {faction}, {rival}, {port}, {treasure} and {price}, and the militia service's {aid}, {sorties} and {weeks}.</summary>
    public static string Fill(string text, CareerState state, PendingEvent pending)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(pending);
        string Named(string? id) => Factions.Shipped.Of(id)?.Name ?? id ?? string.Empty;
        return text
            .Replace("{crew}", state.Hands.Crew.FirstOrDefault(c => c.Id == pending.Crew)?.Name ?? string.Empty, StringComparison.Ordinal)
            .Replace("{faction}", Named(pending.Faction), StringComparison.Ordinal)
            .Replace("{rival}", Named(pending.Rival), StringComparison.Ordinal)
            .Replace("{port}", state.Voyage.Moored.Name, StringComparison.Ordinal)
            .Replace("{treasure}", pending.Treasure is { } at && at < state.Spoils.Treasures.Count ? state.Spoils.Treasures[at].Name : string.Empty, StringComparison.Ordinal)
            .Replace("{price}", string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", pending.Price ?? 0), StringComparison.Ordinal)
            .Replace("{aid}", string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:N0}", state.Service.Aid), StringComparison.Ordinal)
            .Replace("{sorties}", state.Tunes.Heat.ServiceSorties.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{weeks}", (state.Tunes.Heat.ServiceDays / CareerTunes.DaysPerWeek).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>The event <paramref name="id"/>, or null for none or an id the table lacks.</summary>
    public GangEvent? Of(string? id) => id == null ? null : Array.Find(_all, e => e.Id == id);

    /// <summary>The event <paramref name="trigger"/> fires for <paramref name="state"/> today, with its subjects, or null:
    /// the chance (<see cref="TravelTunes.EventChances"/>) missed or no event's conditions hold. Pure in the state.</summary>
    public PendingEvent? Roll(CareerState state, EventTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(state);
        var dice = CareerDice.For(state.Seed, Stream, state.Day, (int)trigger);
        if (dice.Unit(ChanceDraw) >= state.Tunes.Travel.EventChances.GetValueOrDefault(trigger))
        {
            return null;
        }

        var held = _all.Where(e => e.Trigger == trigger && e.Weight > 0 && Holds(e, state)).ToList();
        if (held.Count == 0)
        {
            return null;
        }

        int pick = dice.Range(PickDraw, 0, held.Sum(e => e.Weight) - 1);
        int at = 0;
        while (pick >= held[at].Weight)
        {
            pick -= held[at++].Weight;
        }

        var ev = held[at];
        var members = MembersOf(ev.When, state);
        int? crew = ev.NeedsMember ? members[dice.Range(MemberDraw, 0, members.Count - 1)].Id : null;
        return new PendingEvent(ev.Id, state.Day, crew, FactionOf(ev.When, state), ev.NeedsRival ? TopRival(state)!.Faction : null);
    }

    private static bool Holds(GangEvent ev, CareerState s)
    {
        var w = ev.When;
        return In(s.Notoriety.Heat, w.HeatMin, w.HeatMax)
            && In(s.Standing.Of(FactionOf(w, s)), w.StandingMin, w.StandingMax)
            && In(s.Ledger.Cash, w.CashMin, w.CashMax)
            && In(s.Ledger.Debt, w.DebtMin, w.DebtMax)
            && (w.Module is not { } module || In(s.Zeppelin.Level(module), w.ModuleMin, w.ModuleMax))
            && (!w.Mutiny || s.Hands.MutinyBrewing)
            && (!w.Lawful || Heat.Lawful(s.Voyage.Moored, Factions.Shipped))
            && (!w.OnTrail || s.Notoriety.HuntersOnTrail)
            && (!w.CellsSound || !s.Zeppelin.GasCellsWrecked)
            && (!w.Captive || s.Spoils.Captives.Count > 0)
            && (!w.QuartersRoom || !s.Hands.QuartersFull)
            && (w.Aboard is not { } role || s.Hands.Crew.Any(c => c.Role == role && c.IsFit))
            && (!ev.NeedsMember || MembersOf(w, s).Count >= Math.Max(1, w.Members))
            && (!ev.NeedsRival || (TopRival(s) is { } rival && rival.Grudge >= (w.GrudgeMin ?? 0)));
    }

    private static bool In(int value, int? min, int? max) => value >= (min ?? int.MinValue) && value <= (max ?? int.MaxValue);

    // The crew past the captain that hold every member condition, in crew order.
    private static List<CrewMember> MembersOf(EventConditions w, CareerState s) => s.Hands.Crew.Where(c =>
        c.Role != CrewRole.Captain
        && c.Role != w.Aboard
        && (w.Role == null || c.Role == w.Role)
        && (w.Trait is not { } trait || c.Traits.HasFlag(trait))
        && (!w.Traitor || c.Traitor)
        && In(c.Morale, w.MoraleMin, w.MoraleMax)).ToList();

    private static string? FactionOf(EventConditions w, CareerState s) => w.Faction switch
    {
        EventConditions.Owner => s.Voyage.Moored.Nation,
        EventConditions.Best => s.Standing.All.OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key).FirstOrDefault(),
        var id => id,
    };

    // The pirate-gang rival with the highest grudge, the table's order breaking a tie: the events are written for a gang.
    private static Rival? TopRival(CareerState s) => s.Rivals.Gangs.OrderByDescending(r => r.Grudge).FirstOrDefault();

    private sealed class Doc
    {
        public List<GangEvent>? Events { get; set; }
    }
}
