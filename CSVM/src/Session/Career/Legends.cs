using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSVM.Flight.Hangar;
using CSVM.Session.Campaign;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>Where a Legends act stands on a career's calendar. The save names it.</summary>
public enum ActOutcome
{
    /// <summary>Its day has not come.</summary>
    Ahead,

    /// <summary>Started on its day; its next mission waits to be flown.</summary>
    Running,

    /// <summary>Every mission met.</summary>
    Done,

    /// <summary>Its day passed with the zeppelin away from its region, on a trip or with another act running.</summary>
    Skipped,

    /// <summary>The captain gave it up while it ran; its missions left are not flown.</summary>
    GivenUp,
}

/// <summary>One story mission as the data gives it: its zero-based campaign seq (docs/formats/campaign-missions.md), its
/// employer and target faction ids, its fee and its fame. The employer is null when the gang flies for itself.</summary>
public sealed record LegendsMission(int Seq, string? Employer, string Target, int Fee, int Fame);

/// <summary>One act of the story as the data gives it: its id, its region, its missions in order and its bonus. On its day
/// the zeppelin must be moored in that region; its last mission met pays the bonus.</summary>
public sealed record LegendsAct(string Id, CareerRegion Region, IReadOnlyList<LegendsMission> Missions, int Bonus);

/// <summary>What one Legends mission brought (<see cref="CareerState.CompleteLegendsMission"/>): the act after it, the pay,
/// the fame, the standing moved and any story plane. A failure brings nothing but the act.</summary>
public sealed record LegendsResult(ActState Act, int Fee = 0, int Bonus = 0, int Fame = 0, PlaneInstance? Plane = null)
{
    public IReadOnlyDictionary<string, int> Standing { get; init; } = new Dictionary<string, int>();

    /// <summary>The flown mission's <c>cm_sequence</c> seq, which a debrief rebuilt after the flight names it by (C22).</summary>
    public int Seq { get; init; }

    /// <summary>What the flown planes cost (B11): the stock drawn, the wrecks and the injuries. Null when no result was flown.</summary>
    public SortieOutcome? Flown { get; init; }
}

/// <summary>One act on a career's calendar: the day it opens, its outcome and, while it runs, the index of its next mission.</summary>
public sealed class ActState
{
    internal ActState(LegendsAct act, int day)
    {
        Act = act;
        Day = day;
    }

    public LegendsAct Act { get; }

    /// <summary>The day it opens. The setter is the store's seam: a saved day stands whatever the tunes say.</summary>
    public int Day { get; internal set; }

    public ActOutcome Outcome { get; internal set; }

    /// <summary>The index in <see cref="LegendsAct.Missions"/> of the mission flown next.</summary>
    public int Next { get; internal set; }

    /// <summary>The campaign seq of the mission flown next, null once none is left.</summary>
    public int? NextMission => Next < Act.Missions.Count ? Act.Missions[Next].Seq : null;
}

/// <summary>
/// The Legends acts on a career's calendar, owned by <see cref="CareerState"/> as <c>Legends</c> (phase 6 decisions 2, 3, 9,
/// 16). Each act opens on a fixed day: moored in its region it starts, otherwise it is skipped. While one runs, the hub
/// refuses contracts and trips out of its region. Every event and base defence raised meanwhile is held here until it ends.
/// A met mission is paid here (<see cref="Pay"/>, decisions 4, 6, 8). The acts are read from the committed <c>CSVM/data/career_legends.json</c>; an unknown key fails the file.
/// </summary>
public sealed class Legends
{
    /// <summary>The committed file, read through Godot so it reaches the pck in an exported build.</summary>
    public const string DefaultPath = "res://data/career_legends.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static IReadOnlyList<LegendsAct>? _shipped;

    private readonly CareerState _career;
    private readonly List<ActState> _acts = new();

    internal Legends(CareerState career) => _career = career;

    /// <summary>The committed acts in story order, read on first use. The test assembly binds them from the
    /// repository's file, since <c>res://</c> needs the engine.</summary>
    public static IReadOnlyList<LegendsAct> Shipped
    {
        get => _shipped ??= Load();
        internal set => _shipped = value;
    }

    /// <summary>Every act on the calendar, in story order.</summary>
    public IReadOnlyList<ActState> Acts => _acts;

    /// <summary>The act running now, or null.</summary>
    public ActState? Running => _acts.Find(a => a.Outcome == ActOutcome.Running);

    /// <summary>The next act whose day has not come, or null after the last.</summary>
    public ActState? Next => _acts.Find(a => a.Outcome == ActOutcome.Ahead);

    /// <summary><see cref="Next"/> once its warning is due, <see cref="HeatTunes.LegendsWarningDays"/> before its day; else null.</summary>
    public ActState? Warned => Next is { } next && _career.Day >= next.Day - _career.Tunes.Heat.LegendsWarningDays ? next : null;

    /// <summary>The event an act holds until it ends, or null. The setter is the store's seam.</summary>
    public PendingEvent? HeldEvent { get; internal set; }

    /// <summary>The base defence an act holds until it ends, or null; the collectors displace any other. The setter is the store's seam.</summary>
    public DefenceKind? HeldDefence { get; internal set; }

    /// <summary>The acts of <paramref name="json"/> in its order. An unknown key or region throws, as do two acts with one
    /// id. An act needs an id, a region, missions and no negative bonus; a mission a seq, a target and a fee.</summary>
    public static IReadOnlyList<LegendsAct> Parse(string json)
    {
        var rows = (JsonSerializer.Deserialize<Doc>(json, Json) ?? new Doc()).Acts ?? new List<Row>();
        if (rows.Any(r => string.IsNullOrEmpty(r.Id) || r.Region == null || r.Bonus < 0 || r.Missions is not { Count: > 0 }
                || r.Missions.Any(m => m.Seq is not >= 0 || string.IsNullOrEmpty(m.Target) || m.Fee < 0 || m.Fame < 0))
            || rows.GroupBy(r => r.Id).Any(g => g.Count() > 1))
        {
            throw new JsonException("an act needs a unique id, a region and missions, each with a seq of 0 or more, a target and a fee");
        }

        return rows.Select(r => new LegendsAct(
            r.Id!, r.Region!.Value, r.Missions!.Select(m => new LegendsMission(m.Seq!.Value, m.Employer, m.Target!, m.Fee, m.Fame)).ToArray(), r.Bonus)).ToArray();
    }

    /// <summary>The committed file, or no acts when it is missing or unreadable.</summary>
    public static IReadOnlyList<LegendsAct> Load(string path = DefaultPath)
    {
        try
        {
            bool viaGodot = path.StartsWith("res://", StringComparison.Ordinal);
            if (viaGodot ? !Godot.FileAccess.FileExists(path) : !File.Exists(path))
            {
                Log.Warn("core", $"career: no Legends acts at {path}, none will open");
                return Array.Empty<LegendsAct>();
            }

            return Parse(viaGodot ? Godot.FileAccess.GetFileAsString(path) : File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or NotSupportedException)
        {
            Log.Warn("core", $"career: cannot read the Legends acts at {path} ({e.Message}), none will open");
            return Array.Empty<LegendsAct>();
        }
    }

    /// <summary><paramref name="dollars"/> of a fee or bonus as the career pays it: through its economy's fee scale,
    /// rounded to the hundred as the board does. The act's mission page shows what <see cref="Pay"/> will pay.</summary>
    public int Scaled(int dollars) => (int)Math.Round(dollars / 100.0 * _career.Tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;

    /// <summary>Gives up the running act: its missions left are not flown, later acts stay, and what it held comes due.
    /// False, changing nothing, with no act running or the career <see cref="CareerState.Finished"/>.</summary>
    public bool GiveUp()
    {
        if (_career.Finished || Running is not { } act)
        {
            return false;
        }

        End(act, ActOutcome.GivenUp);
        return true;
    }

    /// <summary>The default calendar: the <see cref="Shipped"/> acts one <see cref="HeatTunes.LegendsWeeksApart"/> apart from
    /// <see cref="HeatTunes.LegendsFirstWeek"/>. An act whose day is already past, an older save's, reads skipped.</summary>
    internal void Lay()
    {
        var tunes = _career.Tunes;
        _acts.Clear();
        _acts.AddRange(Shipped.Select((act, i) => new ActState(act, (tunes.Heat.LegendsFirstWeek - 1 + (i * tunes.Heat.LegendsWeeksApart)) * CareerTunes.DaysPerWeek)));
        foreach (var act in _acts.Where(a => a.Day <= _career.Day))
        {
            act.Outcome = ActOutcome.Skipped;
        }
    }

    /// <summary>Settles every act whose day has come, on a day spent moored or on mooring. An act starts on its day when
    /// the zeppelin is moored in its region and no act runs. Otherwise it is skipped.</summary>
    internal void Open()
    {
        if (!_career.Tunes.Heat.LegendsOn)
        {
            return;
        }

        foreach (var act in _acts.Where(a => a.Outcome == ActOutcome.Ahead && a.Day <= _career.Day))
        {
            bool starts = act.Day == _career.Day && Running == null && _career.Voyage.Moored.Region == act.Act.Region;
            act.Outcome = starts ? ActOutcome.Running : ActOutcome.Skipped;
        }
    }

    /// <summary>The next stop of the skip: the next act's warning day, then its day. Null with none ahead.</summary>
    internal CareerEvent? NextStop()
    {
        if (!_career.Tunes.Heat.LegendsOn || Next is not { } next)
        {
            return null;
        }

        int warning = next.Day - _career.Tunes.Heat.LegendsWarningDays;
        return warning > _career.Day ? new CareerEvent(CareerEventKind.LegendsWarning, warning - _career.Day)
            : next.Day > _career.Day ? new CareerEvent(CareerEventKind.LegendsAct, next.Day - _career.Day)
            : null;
    }

    /// <summary>Holds base defence <paramref name="kind"/> while an act runs: true when held. The first is kept, but the
    /// collectors displace any other, so a broke gang cannot fly an act to escape them.</summary>
    internal bool Hold(DefenceKind kind)
    {
        if (Running == null)
        {
            return false;
        }

        HeldDefence = HeldDefence == null || kind == DefenceKind.Collectors ? kind : HeldDefence;
        return true;
    }

    /// <summary>Holds <paramref name="ev"/> while an act runs, unless one is held already: true when an act runs.</summary>
    internal bool Hold(PendingEvent? ev)
    {
        if (Running == null)
        {
            return false;
        }

        HeldEvent ??= ev;
        return true;
    }

    /// <summary>The running act's mission result: a met one moves the act to its next mission, and the last ends it done.
    /// A failed one leaves the act on it. Null with no act running.</summary>
    internal ActState? Record(bool met)
    {
        if (Running is not { } act)
        {
            return null;
        }

        act.Next += met ? 1 : 0;
        if (act.NextMission == null)
        {
            End(act, ActOutcome.Done);
        }

        return act;
    }

    /// <summary>Pays <paramref name="act"/>'s next mission met (decisions 4, 6, 8): its fee and, on the act's last, the bonus.
    /// Both scale as a board fee and pay crew shares. Then its fame, its sides' standing and its story plane.</summary>
    internal LegendsResult Pay(ActState act, int objectives)
    {
        var mission = act.Act.Missions[act.Next];
        var tunes = _career.Tunes;
        int fee = Scaled(mission.Fee);
        int bonus = act.Next == act.Act.Missions.Count - 1 ? Scaled(act.Act.Bonus) : 0;
        string cm = FormattableString.Invariant($"Legends CM{mission.Seq + 1:D2}");
        _career.Ledger.Earn(_career.Day, LedgerCategory.ContractFee, fee + bonus, cm);
        _career.Hands.PayShares(fee + bonus, "of " + cm);
        _career.Notoriety.Fame += mission.Fame;

        var standing = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (faction, delta) in new[] { (mission.Employer, tunes.Heat.StandingGain), (mission.Target, -tunes.Heat.StandingTargetLoss) })
        {
            int before = _career.Standing.Of(faction);
            _career.Standing.Change(faction, delta);
            if (faction != null && _career.Standing.Of(faction) != before)
            {
                standing[faction] = _career.Standing.Of(faction) - before;
            }
        }

        return new LegendsResult(act, fee, bonus, mission.Fame, StoryPlane(mission.Seq, objectives)) { Standing = standing };
    }

    // The original's reward table, keyed by ordinal, under its objective gate; met sets bit 0. A mission is met once per
    // career, so each plane comes once, and a swap mission's plane is this one, never a second.
    private PlaneInstance? StoryPlane(int seq, int objectives)
    {
        int mask = objectives | CampaignProgression.PrimaryObjectiveMask;
        var reward = CampaignProgression.MissionRewards
            .Where(r => r.Ordinal == seq + 1 && r.AwardsAircraft && (mask & (1 << r.ObjectiveBit)) != 0)
            .Select(r => (MissionReward?)r).FirstOrDefault();
        if (reward is not { } r || AwardPlanes.Build(r.Airframe) is not { } build)
        {
            return null;
        }

        bool taken = _career.Planes.Concat(_career.Spoils.FoundPlanes).Any(p => p.Build.Name == r.Name);
        build.Name = taken ? _career.FreeName(r.Name) : r.Name;
        var plane = new PlaneInstance(build);
        _career.Spoils.Stow(plane);
        return plane;
    }

    // The act ends, and what it held comes due as if raised now: the event waits for its answer, the defence at the mooring.
    private void End(ActState act, ActOutcome outcome)
    {
        act.Outcome = outcome;
        var (ev, defence) = (HeldEvent, HeldDefence);
        (HeldEvent, HeldDefence) = (null, null);
        _career.Jobs.PendingEvent ??= ev;
        if (defence is { } kind)
        {
            _career.Jobs.RaiseDefence(kind);
        }
    }

    private sealed class Doc
    {
        public List<Row>? Acts { get; set; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed class Row
    {
        public string? Id { get; set; }

        public CareerRegion? Region { get; set; }

        public int Bonus { get; set; }

        public List<MissionRow>? Missions { get; set; }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed class MissionRow
    {
        public int? Seq { get; set; }

        public string? Employer { get; set; }

        public string? Target { get; set; }

        public int Fee { get; set; }

        public int Fame { get; set; }
    }
}
