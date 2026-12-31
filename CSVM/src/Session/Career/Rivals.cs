using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Spec;

namespace CSVM.Session.Career;

/// <summary>Where a rival's named ace is: flying for its gang, in the gang's brig, dead, or defected to the gang.</summary>
public enum AceState
{
    Active,
    Captive,
    Dead,
    Defected,
}

/// <summary>What a sortie came to for a rival's ace (<see cref="CareerState.SettleAce"/>).</summary>
public enum AceFate
{
    Killed,
    Captured,
    Escaped,
}

/// <summary>Why two pirate gangs are allied (<see cref="Rivals.Tick"/>).</summary>
public enum PactKind
{
    /// <summary>A weak gang under a strong one's wing.</summary>
    Shelter,

    /// <summary>Two strong gangs with a grudge, against the gang.</summary>
    AgainstGang,
}

/// <summary>
/// One persistent named ace on a rival's roster, saved whole. Its <see cref="Id"/> is stable for the career,
/// and a captive keeps it. <see cref="Skills"/> are its four ratings (<see cref="CrewMember.FromFour"/>). An ace that escaped
/// carries <see cref="Grudge"/> and is away until <see cref="ReturnsOnWeek"/>.
/// </summary>
public sealed class RosterAce
{
    public RosterAce(int id, string gang, string name, string militia, int[] skills, PilotTraits traits)
    {
        Id = id;
        Gang = gang;
        Name = name;
        Militia = militia;
        Skills = skills;
        Traits = traits;
    }

    public int Id { get; }

    /// <summary>The faction id of the rival it flies for.</summary>
    public string Gang { get; }

    public string Name { get; }

    /// <summary>The Instant Action militia whose paint it wears.</summary>
    public string Militia { get; }

    /// <summary>The stock airframe id it flies.</summary>
    public int Airframe { get; set; }

    public int[] Skills { get; }

    public PilotTraits Traits { get; }

    /// <summary>The six stats of a defected crewman or a player's own person, which a recruit of the ace takes back. Null for
    /// an ace rolled as one.</summary>
    public int[]? Stats { get; init; }

    /// <summary>Their hidden stats, kept for life; null for an ace rolled as one.</summary>
    public HiddenStats? Hidden { get; init; }

    /// <summary>The player's own person this is, as <see cref="CrewMember.Person"/>, and their biography.</summary>
    public string? Person { get; init; }

    public string? Bio { get; init; }

    public AceState State { get; set; }

    /// <summary>Whether the ace escaped the gang or turned on it, and remembers it.</summary>
    public bool Grudge { get; set; }

    /// <summary>The week an escaped ace flies again; before it, an active ace is away.</summary>
    public int ReturnsOnWeek { get; set; }

    /// <summary>Whether it leads its gang; the others are lieutenants.</summary>
    public bool Leader { get; set; }

    /// <summary>Whether it is a nation's law ace (<see cref="Rivals.LawAce"/>): it flies the heat hunt and never for
    /// a rival, even when its nation is one.</summary>
    public bool Law { get; set; }

    /// <summary>The ace as the plain values a launch spec carries.</summary>
    public CareerAceSpec Spec => new(Id, Name, Airframe, Militia, Skills.ToArray(), (int)Traits);

    /// <summary><paramref name="pilot"/> as an ace of <paramref name="gang"/> under roster id <paramref name="id"/>, in
    /// <paramref name="militia"/>'s paint. The four ratings are the pilot's, whose six and hidden stats are kept beside them.</summary>
    public static RosterAce Of(CrewMember pilot, int id, string gang, string militia, int airframe, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(pilot);
        return new RosterAce(id, gang, pilot.Name, militia, pilot.ToFour(tunes), pilot.Traits)
        {
            Airframe = airframe,
            Stats = Enum.GetValues<PilotSkill>().Select(s => pilot[s]).ToArray(),
            Hidden = pilot.Hidden,
            Person = pilot.Person,
            Bio = pilot.Bio,
        };
    }

    /// <summary>Whether it can fly for its gang in <paramref name="week"/>: active and not away.</summary>
    public bool Available(int week) => State == AceState.Active && week >= ReturnsOnWeek;

    /// <summary>The ace as the pilot a recruited captive becomes: name, skills and traits plus
    /// <see cref="PilotTraits.RivalAce"/>, the gang as <see cref="CrewMember.Rival"/>.</summary>
    public CrewMember AsPilot(CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var pilot = new CrewMember(Name, CrewRole.Pilot)
        {
            Traits = Traits | PilotTraits.RivalAce,
            Rival = Gang,
            Wage = tunes.Crew.WageFor(CrewRole.Pilot, Skills.Average()),
            Morale = tunes.CaptiveRecruitMorale,
            MoraleCause = MoraleCause.Recruited,
            Person = Person,
            Bio = Bio,
        };
        pilot.SetSkills(Stats ?? CrewMember.FromFour(Skills));
        pilot.Hidden = Hidden;
        return pilot;
    }
}

/// <summary>One active rival: its pirate gang, or a hated security company or nation, its home region, strength and grudge against the gang.
/// It keeps <see cref="Lieutenants"/> lieutenants, and a lost one's successor is due in <see cref="Openings"/>.</summary>
public sealed class Rival
{
    public const int MaxGrudge = 100;

    private int _grudge;

    public Rival(string faction, CareerRegion home, int strength, int lieutenants)
    {
        Faction = faction;
        Home = home;
        Strength = strength;
        Lieutenants = lieutenants;
    }

    public string Faction { get; }

    public CareerRegion Home { get; }

    public int Strength { get; set; }

    /// <summary>0 to <see cref="MaxGrudge"/>; setting clamps.</summary>
    public int Grudge
    {
        get => _grudge;
        set => _grudge = Math.Clamp(value, 0, MaxGrudge);
    }

    public int Lieutenants { get; }

    /// <summary>Whether the gang beat it since the last payday: a met contract against it or an ace downed.</summary>
    public bool Beaten { get; set; }

    /// <summary>The weeks a lost lieutenant's successor joins.</summary>
    public List<int> Openings { get; } = new();

    /// <summary>The pirate gang it is allied with, or null; the ally names it back.</summary>
    public string? Ally { get; set; }

    /// <summary>What its alliance with <see cref="Ally"/> is; read only while it has one.</summary>
    public PactKind Pact { get; set; }
}

/// <summary>An offer a rival took off a board; its slot stays empty until the offer would have expired.</summary>
public sealed record TakenOffer(string Port, int Id, int ExpiresOn, string Rival);

/// <summary>An alliance of kind <paramref name="Pact"/> formed or broken at the payday of <paramref name="Day"/>, a dated
/// fact of the Timeline and of both gangs' blocks on STANDING.</summary>
public sealed record AllianceNews(int Day, string Gang, string Ally, bool Formed, PactKind? Pact = null);

/// <summary>
/// The career's rival gangs and their aces' roster. <see cref="Roll"/> picks <see cref="HeatTunes.RivalCount"/>
/// of the faction table's pirate gangs, pure in the career's seed. It mints each a leader and lieutenants.
/// <see cref="Review"/> adds a hated security company or nation.
/// <see cref="Tick"/> is the weekly simulation at payday. Pirate gangs ally and part there. Every draw is on a stream of its own, so no board
/// draw moves. A taken offer leaves its slot empty until it would have expired.
/// </summary>
public sealed class Rivals
{
    /// <summary>The stream a minted ace's seed is drawn on, keyed by its roster id.</summary>
    public const string AceStream = "rival-ace";

    /// <summary>The stream a rival's weekly take is drawn on. ⚠ Never the board's <c>"board"</c> stream:
    /// a draw there re-rolls every pinned seed's offer.</summary>
    public const string TakeStream = "rival-take";

    /// <summary>The stream a flown roster ace is drawn on (<see cref="Flying"/>), keyed by the contract's seed.</summary>
    public const string FlyStream = "rival-fly";

    /// <summary>The stream a hated security company's or nation's rival is drawn on (<see cref="Review"/>), keyed by its table index.</summary>
    public const string HatedStream = "rival-hated";

    /// <summary>How many alliance records <see cref="News"/> keeps, so a long career's save stays bounded.</summary>
    public const int NewsKept = 40;

    private readonly List<Rival> _gangs = new();
    private readonly List<RosterAce> _aces = new();
    private readonly List<TakenOffer> _taken = new();
    private readonly List<AllianceNews> _news = new();
    private readonly ulong _seed;
    private readonly Factions _factions;
    private readonly AceNames _names;

    public Rivals(ulong seed, Factions factions, AceNames names)
    {
        _seed = seed;
        _factions = factions ?? throw new ArgumentNullException(nameof(factions));
        _names = names ?? throw new ArgumentNullException(nameof(names));
    }

    /// <summary>The active rivals in the faction table's order.</summary>
    public IReadOnlyList<Rival> All => _gangs;

    /// <summary>The active rivals that are pirate gangs, in the same order: the ones gang-flavoured text and recruits name.</summary>
    public IEnumerable<Rival> Gangs => _gangs.Where(r => _factions.IsGang(r.Faction));

    /// <summary>Every ace ever on a roster, any state, in roster id order.</summary>
    public IReadOnlyList<RosterAce> Aces => _aces;

    /// <summary>The offers taken and not yet expired.</summary>
    public IReadOnlyList<TakenOffer> Taken => _taken;

    /// <summary>The last <see cref="NewsKept"/> alliances formed and broken, oldest first.</summary>
    public IReadOnlyList<AllianceNews> News => _news;

    /// <summary>The roster id the next ace takes; ids are never reused.</summary>
    public int NextAceId { get; private set; }

    /// <summary>Who casts the player's own people as new aces; null casts none.</summary>
    internal Casting? People { get; set; }

    /// <summary>The active rivals of <paramref name="seed"/>, the pirate gangs picked without repeats. Each has a
    /// home region (repeating only past five), a strength in <see cref="HeatTunes.RivalStrength"/> and a grudge of 0.
    /// Each has a leader and <see cref="HeatTunes.RivalLieutenants"/> lieutenants, some cast by <paramref name="people"/>.</summary>
    public static Rivals Roll(ulong seed, Factions factions, AceNames names, CareerTunes tunes, Casting? people = null)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var rivals = new Rivals(seed, factions, names) { People = people };
        var gangs = factions.All.Where(f => f.Kind == FactionKind.PirateGang).ToList();
        int count = Math.Clamp(tunes.Heat.RivalCount, 0, gangs.Count);
        var homes = Shuffled(Enum.GetValues<CareerRegion>().Length, Math.Min(count, Enum.GetValues<CareerRegion>().Length), CareerDice.For(seed, "rival-home"));
        var chosen = Shuffled(gangs.Count, count, CareerDice.For(seed, "rivals")).OrderBy(i => i).ToList();
        for (int n = 0; n < chosen.Count; n++)
        {
            var gang = gangs[chosen[n]];
            var dice = CareerDice.For(seed, "rival", chosen[n]);
            var rival = new Rival(gang.Id, (CareerRegion)homes[n % homes.Length], dice.Range(0, tunes.Heat.RivalStrength.Min, tunes.Heat.RivalStrength.Max),
                dice.Range(1, tunes.Heat.RivalLieutenants.Min, tunes.Heat.RivalLieutenants.Max));
            rivals._gangs.Add(rival);
            rivals.Mint(gang.Id, tunes).Leader = true;
            for (int i = 0; i < rival.Lieutenants; i++)
            {
                rivals.Mint(gang.Id, tunes);
            }
        }

        return rivals;
    }

    /// <summary>The active rival that is faction <paramref name="faction"/>, or null.</summary>
    public Rival? Of(string? faction) => _gangs.Find(r => r.Faction == faction);

    /// <summary>A rival's strength: its fleet (<see cref="Rival.Strength"/>) and <see cref="HeatTunes.RivalStrengthPerAce"/>
    /// for each living ace on its roster, a captive's left out.</summary>
    public int StrengthOf(Rival rival, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(rival);
        ArgumentNullException.ThrowIfNull(tunes);
        return rival.Strength + (tunes.Heat.RivalStrengthPerAce * RosterOf(rival.Faction).Count(a => a.State == AceState.Active));
    }

    /// <summary>The active rivals' faction ids homed in <paramref name="region"/>.</summary>
    public IReadOnlyList<string> HomeTo(CareerRegion region) => _gangs.Where(r => r.Home == region).Select(r => r.Faction).ToList();

    /// <summary>The ace with roster id <paramref name="id"/>, or null.</summary>
    public RosterAce? Ace(int id) => _aces.Find(a => a.Id == id);

    /// <summary>Every ace ever on <paramref name="gang"/>'s roster, any state, its nation's law aces left out.</summary>
    public IEnumerable<RosterAce> RosterOf(string gang) => _aces.Where(a => a.Gang == gang && !a.Law);

    /// <summary>The roster ace a bounty or a duel against an active rival hunts in <paramref name="week"/> (B12). Null for
    /// any other contract, or with none available: it keeps <see cref="RolledAce.Roll"/>'s ace.</summary>
    public RosterAce? Target(Contract contract, int week)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return contract.Job is JobType.Bounty or JobType.Duel ? Flying(contract.TargetFaction, week, contract.Seed) : null;
    }

    /// <summary>One of active rival <paramref name="gang"/>'s aces available in <paramref name="week"/>, leader or lieutenant,
    /// drawn on <see cref="FlyStream"/> by the contract's <paramref name="seed"/>; null when it has none.</summary>
    public RosterAce? Flying(string? gang, int week, ulong seed)
    {
        var pool = gang == null || Of(gang) == null ? new List<RosterAce>() : RosterOf(gang).Where(a => a.Available(week)).ToList();
        return pool.Count == 0 ? null : pool[CareerDice.For(seed, FlyStream).Range(0, 0, pool.Count - 1)];
    }

    /// <summary>The law's ace of nation <paramref name="faction"/> for B15's heat-100 hunt: a roster ace in no gang, kept
    /// for the career and settled as any other. Its active one, minted when it has none; null while that one is away.
    /// It is never one of the nation's rival aces, so a hunt by a hated nation flies two different aces.</summary>
    public RosterAce? LawAce(string faction, int week, CareerTunes tunes)
    {
        var ace = _aces.Find(a => a.Gang == faction && a.Law && a.State == AceState.Active) ?? Mint(faction, tunes, law: true);
        return ace.Available(week) ? ace : null;
    }

    /// <summary>The offers taken at port <paramref name="port"/> that <paramref name="day"/>'s board still holds a slot for.</summary>
    public int HeldAt(string port, int day) => _taken.Count(t => t.Port == port && t.ExpiresOn >= day);

    /// <summary>A defecting <paramref name="member"/> joins <paramref name="gang"/>'s roster with their name,
    /// stats and hidden ones, traits and the <paramref name="airframe"/> they flew off in. The ace wears the gang's livery and a
    /// grudge. Null when <paramref name="gang"/> is no active rival.</summary>
    public RosterAce? Join(CrewMember member, string gang, int airframe, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(tunes);
        if (Of(gang) == null)
        {
            return null;
        }

        var ace = RosterAce.Of(member, NextAceId++, gang, LiveryOf(gang) ?? RolledAce.MilitiasFlying(airframe)[0], airframe, tunes);
        ace.Grudge = true;
        _aces.Add(ace);
        return ace;
    }

    /// <summary>Makes security company or nation <paramref name="faction"/> a rival while <paramref name="hated"/>, and
    /// drops it once not; a pirate gang or any other kind stays as it is. A new rival's home is the region of the nation's
    /// first port, else drawn; its strength and lieutenants are drawn as <see cref="Roll"/>'s, all on
    /// <see cref="HatedStream"/>. It starts at <see cref="CareerTunes.RivalGrudgeLine"/>, so it flies after the gang at once.
    /// Its active aces stay on the roster when it is dropped and lead it again when it returns; any missing are minted.</summary>
    internal void Review(string faction, bool hated, CareerTunes tunes)
    {
        int index = TableIndex(faction);
        if (index < 0 || _factions.All[index].Kind is not (FactionKind.SecurityCompany or FactionKind.Nation) || hated == (Of(faction) != null))
        {
            return;
        }

        if (!hated)
        {
            _gangs.RemoveAll(r => r.Faction == faction);
            return;
        }

        var dice = CareerDice.For(_seed, HatedStream, index);
        var home = CareerPorts.All.FirstOrDefault(p => p.Nation == faction)?.Region ?? (CareerRegion)dice.Range(0, 0, Enum.GetValues<CareerRegion>().Length - 1);
        var rival = new Rival(faction, home, dice.Range(1, tunes.Heat.RivalStrength.Min, tunes.Heat.RivalStrength.Max), dice.Range(2, tunes.Heat.RivalLieutenants.Min, tunes.Heat.RivalLieutenants.Max))
        {
            Grudge = tunes.RivalGrudgeLine,
        };
        // Kept in the faction table's order, as Roll's are.
        _gangs.Insert(_gangs.Count(r => TableIndex(r.Faction) < index), rival);
        var active = RosterOf(faction).Where(a => a.State == AceState.Active).ToList();
        if (!active.Any(a => a.Leader))
        {
            Mint(faction, tunes).Leader = true;
        }

        for (int i = active.Count(a => !a.Leader); i < rival.Lieutenants; i++)
        {
            Mint(faction, tunes);
        }
    }

    /// <summary>Sets <paramref name="member"/>'s <see cref="CrewMember.Rival"/> when they are a
    /// <see cref="PilotTraits.RivalAce"/> without one: an active pirate-gang rival drawn by their crew id.</summary>
    internal CrewMember Attach(CrewMember member)
    {
        // Only a pirate gang: a recruit is an ace of another gang, never a nation's or a security company's.
        var gangs = Gangs.ToList();
        if (member.Traits.HasFlag(PilotTraits.RivalAce) && member.Rival == null && gangs.Count > 0)
        {
            member.Rival = gangs[CareerDice.For(_seed, "rival-recruit", member.Id).Range(0, 0, gangs.Count - 1)].Faction;
        }

        return member;
    }

    /// <summary>Applies a flown <paramref name="contract"/> against an active rival. Its grudge rises by
    /// <see cref="HeatTunes.RivalGrudgeFlown"/> and a share per enemy downed and per prize taken. Met, it is beaten.
    /// Every rival, the target, its ally or a team 3 rival, loses <see cref="HeatTunes.RivalStrengthPerDown"/> a plane of it the gang downed.</summary>
    internal void Weigh(Contract contract, SortieResult result, CareerTunes tunes)
    {
        foreach (var down in result.EnemyDowns.Where(d => d.ByGang))
        {
            if (Of(down.Faction ?? contract.TargetFaction) is { } hit)
            {
                hit.Strength = Math.Max(tunes.Heat.RivalMinStrength, hit.Strength - tunes.Heat.RivalStrengthPerDown);
            }
        }

        if (Of(contract.TargetFaction) is not { } rival)
        {
            return;
        }

        // A team 3 plane is another gang's (B11), so it raises no grudge here.
        rival.Grudge += tunes.Heat.RivalGrudgeFlown + (tunes.Heat.RivalGrudgePerDown * result.EnemyDowns.Count(d => d.ByGang && !d.Third))
            + (tunes.Heat.RivalGrudgePerPrize * result.Prizes.Count);
        rival.Beaten |= result.PrimaryMet;
    }

    /// <summary>An escaped <paramref name="ace"/> is away for <see cref="HeatTunes.AceReturnWeeks"/> and keeps a grudge.
    /// It comes back in its gang's next dearer airframe or with a point on its lowest skill.</summary>
    internal void Escape(RosterAce ace, int week, CareerTunes tunes)
    {
        ace.Grudge = true;
        ace.ReturnsOnWeek = week + tunes.Heat.AceReturnWeeks;
        var better = Factions.AirframesOfLivery(ace.Law ? _factions.Of(ace.Gang)?.Livery : LiveryOf(ace.Gang)).Where(a => MissionGenerator.PlaneValue(a) > MissionGenerator.PlaneValue(ace.Airframe))
            .OrderBy(MissionGenerator.PlaneValue).ThenBy(a => a).ToList();
        int lowest = Array.IndexOf(ace.Skills, ace.Skills.Min());
        bool raise = ace.Skills[lowest] < CrewMember.MaxSkill;
        if (better.Count > 0 && (!raise || CareerDice.For(_seed, "ace-return", ace.Id, week).Unit(0) < tunes.Heat.AceReturnPlaneChance))
        {
            ace.Airframe = better[0];
        }
        else if (raise)
        {
            ace.Skills[lowest]++;
        }
    }

    /// <summary>The weekly simulation for <paramref name="week"/>. Each rival grows or shrinks and keeps its leader
    /// and lieutenants. It may then take one offer from a board of its home region.</summary>
    internal void Tick(int week, int day, IReadOnlyList<PortState> ports, CareerTunes tunes)
    {
        _taken.RemoveAll(t => t.ExpiresOn < day);
        foreach (var rival in _gangs)
        {
            rival.Strength = Math.Clamp(rival.Strength + (rival.Beaten ? -tunes.Heat.RivalShrink : tunes.Heat.RivalGrowth), tunes.Heat.RivalMinStrength, tunes.Heat.RivalMaxStrength);
            rival.Beaten = false;
            Staff(rival, week, tunes);
            Take(rival, week, ports, tunes);
        }

        // A fresh career opens with no pact: the strengths it rolled are not yet the career's doing.
        if (week >= tunes.Heat.AllyFromWeek)
        {
            ReviewPacts(day, tunes);
        }
    }

    /// <summary>Restores a saved roster exactly; the store's seam.</summary>
    internal void Restore(IEnumerable<Rival> gangs, IEnumerable<RosterAce> aces, IEnumerable<TakenOffer> taken, int nextAceId, IEnumerable<AllianceNews>? news = null)
    {
        _gangs.AddRange(gangs);
        _aces.AddRange(aces);
        _taken.AddRange(taken);
        _news.AddRange(news ?? Enumerable.Empty<AllianceNews>());
        NextAceId = nextAceId;
    }

    // The first count of 0..n-1 after a partial Fisher-Yates shuffle, draw i picking slot i.
    private static int[] Shuffled(int n, int count, CareerDice dice)
    {
        var order = Enumerable.Range(0, n).ToArray();
        for (int i = 0; i < count; i++)
        {
            int j = dice.Range(i, i, n - 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        return order.Take(count).ToArray();
    }

    // The faction's place in the table, the key its rival draws are made on; -1 for none.
    private int TableIndex(string faction) => _factions.All.ToList().FindIndex(f => f.Id == faction);

    // The militia whose planes a rival's aces fly: its faction's livery, else a stand-in for a map nation. The stand-in is drawn
    // on HatedStream from the Instant Action militias that neither a pirate gang nor the player wears.
    private string? LiveryOf(string gang)
    {
        if (_factions.Of(gang)?.Livery is { } livery)
        {
            return livery;
        }

        var pirate = _factions.All.Where(f => f.Kind == FactionKind.PirateGang).Select(f => f.Livery).ToHashSet(StringComparer.Ordinal);
        var free = Mech3.InstantAction.Militias.Select(m => m.Name).Where(m => m != Mech3.InstantAction.PlayerMilitia && !pirate.Contains(m)).ToList();
        return free.Count == 0 ? null : free[CareerDice.For(_seed, HatedStream, TableIndex(gang)).Range(3, 0, free.Count - 1)];
    }

    // A new ace of gang, pure in the career's seed and its roster id, named apart from every ace ever on a roster.
    // A law ace keeps the faction's own livery or none, as it always has; a rival's wears LiveryOf and may be a player's person.
    private RosterAce Mint(string gang, CareerTunes tunes, bool law = false)
    {
        int id = NextAceId++;
        string? livery = law ? _factions.Of(gang)?.Livery : LiveryOf(gang);
        var rolled = RolledAce.Mint(CareerDice.For(_seed, AceStream, id).Next(0), Factions.AirframesOfLivery(livery), livery, _names, tunes,
            _aces.Select(a => a.Name).ToHashSet(StringComparer.Ordinal));
        var ace = new RosterAce(id, gang, rolled.Name, rolled.Militia, rolled.Skills.ToArray(), rolled.Traits) { Airframe = rolled.Airframe, Law = law };
        ace = law ? ace : People?.Cast(ace, tunes) ?? ace;
        _aces.Add(ace);
        return ace;
    }

    // A lost leader's place goes to the best lieutenant, or a new ace, and the grudge goes with the old
    // leader. Lieutenants due join; each still missing is due ReplaceWeeks on.
    private void Staff(Rival rival, int week, CareerTunes tunes)
    {
        var active = RosterOf(rival.Faction).Where(a => a.State == AceState.Active).ToList();
        if (!active.Any(a => a.Leader))
        {
            foreach (var gone in RosterOf(rival.Faction).Where(a => a.Leader))
            {
                gone.Leader = false;
            }

            (active.OrderByDescending(a => a.Skills.Sum()).ThenBy(a => a.Id).FirstOrDefault() ?? Mint(rival.Faction, tunes)).Leader = true;
            rival.Grudge = 0;
        }

        for (int due = rival.Openings.RemoveAll(w => w <= week); due > 0; due--)
        {
            Mint(rival.Faction, tunes);
        }

        int lieutenants = RosterOf(rival.Faction).Count(a => a.State == AceState.Active && !a.Leader);
        for (int missing = rival.Lieutenants - lieutenants - rival.Openings.Count; missing > 0; missing--)
        {
            rival.Openings.Add(week + tunes.Heat.RivalReplaceWeeks);
        }
    }

    // At RivalTakeChancePerStrength a strength point, one offer of a home-region board not aimed at the rival, never a wingman's
    // rescue or an air race. A hated security company or nation never takes an offer it posts; a pirate gang's pool stays as it was.
    private void Take(Rival rival, int week, IReadOnlyList<PortState> ports, CareerTunes tunes)
    {
        var dice = CareerDice.For(_seed, TakeStream, week, TableIndex(rival.Faction));
        bool gang = _factions.IsGang(rival.Faction);
        if (dice.Unit(0) >= rival.Strength * tunes.Heat.RivalTakeChancePerStrength)
        {
            return;
        }

        // ponytail: never a generated world's offer, so the original boards' takes stand. Open it when rivals should fly them.
        var pool = ports.Where(p => p.Port.Region == rival.Home)
            .SelectMany(p => p.Board.Offers.Where(o => o.TargetFaction != rival.Faction && o.Generated == null && !o.Unique && o.Downed == null && o.Broker == null
                && o.Job != JobType.AirRace && (gang || o.EmployerFaction != rival.Faction)).Select(o => (Port: p, Offer: o)))
            .ToList();
        if (pool.Count == 0)
        {
            return;
        }

        var (port, offer) = pool[dice.Range(1, 0, pool.Count - 1)];
        port.Board.Accept(offer.Id);
        _taken.Add(new TakenOffer(port.Port.Id, offer.Id, offer.ExpiresOn, rival.Faction));
    }

    // The pirate gangs' alliances, a pair each, after the week's strengths. A pact breaks once its reason is gone. A weak
    // gang's breaks when both are strong or both weak. One against the gang breaks when a grudge falls under the line or
    // either is weak. Then, in the table's order, strong gangs with a grudge pair up, and each weak gang takes the strongest left.
    private void ReviewPacts(int day, CareerTunes tunes)
    {
        var gangs = Gangs.ToList();
        int Power(Rival r) => StrengthOf(r, tunes);
        bool Grudged(Rival r) => r.Grudge >= tunes.RivalGrudgeLine;
        foreach (var gang in gangs.Where(g => g.Ally != null))
        {
            if (Of(gang.Ally) is not { } ally)
            {
                gang.Ally = null;
                continue;
            }

            int low = Math.Min(Power(gang), Power(ally)), high = Math.Max(Power(gang), Power(ally));
            bool holds = gang.Pact == PactKind.AgainstGang ? Grudged(gang) && Grudged(ally) && low >= tunes.Heat.AllyWeakBelow
                : low < tunes.Heat.AllyStrongFrom && high >= tunes.Heat.AllyWeakBelow;
            if (!holds && TableIndex(gang.Faction) < TableIndex(ally.Faction))
            {
                Part(gang, ally);
            }
        }

        var free = gangs.Where(g => g.Ally == null).ToList();
        var sworn = free.Where(g => Power(g) >= tunes.Heat.AllyStrongFrom && Grudged(g)).ToList();
        for (int i = 0; i + 1 < sworn.Count; i += 2)
        {
            Form(sworn[i], sworn[i + 1], PactKind.AgainstGang);
        }

        foreach (var weak in free.Where(g => g.Ally == null && Power(g) < tunes.Heat.AllyWeakBelow).ToList())
        {
            if (free.Where(g => g.Ally == null && g != weak && Power(g) >= tunes.Heat.AllyStrongFrom).OrderByDescending(Power).FirstOrDefault() is { } strong)
            {
                Form(weak, strong, PactKind.Shelter);
            }
        }

        void Form(Rival a, Rival b, PactKind kind)
        {
            (a.Ally, b.Ally, a.Pact, b.Pact) = (b.Faction, a.Faction, kind, kind);
            Record(new AllianceNews(day, a.Faction, b.Faction, Formed: true, kind));
        }

        void Part(Rival a, Rival b)
        {
            (a.Ally, b.Ally) = (null, null);
            Record(new AllianceNews(day, a.Faction, b.Faction, Formed: false, a.Pact));
        }
    }

    // Keeps the newest NewsKept records.
    private void Record(AllianceNews news)
    {
        _news.Add(news);
        _news.RemoveRange(0, Math.Max(0, _news.Count - NewsKept));
    }
}
