using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Spec;

namespace CSVM.Session.Career;

/// <summary>What a crew member does. The captain is the player's own pilot; a pilot flies a
/// wingman seat; the other six are ground crew. The save writes a role by name.</summary>
public enum CrewRole
{
    Captain,
    Pilot,
    Mechanic,
    Quartermaster,
    Surgeon,
    Gunner,
    Navigator,
    RadioOperator,
}

/// <summary>A pilot's six tabletop stats, the captain's too, the order <see cref="CrewMember"/> indexes them in. Each is the
/// original AI stat of its name (<see cref="Career.CareerSorties.SkillsOf"/>).</summary>
public enum PilotSkill
{
    Constitution,
    QuickDraw,
    DeadEye,
    SteadyHand,
    NaturalTouch,
    SixthSense,
}

/// <summary>A pilot's traits; a pilot may hold any of them together. The save writes them by name.</summary>
[Flags]
public enum PilotTraits
{
    None = 0,
    Gunslinger = 1,
    Careful = 2,
    Hothead = 4,

    /// <summary>Asks a bigger wage at hire and a bigger share under the Articles.</summary>
    Greedy = 8,

    /// <summary>Never joins a mutiny and never turns traitor; holds a code some contracts break.</summary>
    Loyal = 16,

    /// <summary>Ace of another gang: comes with a rival's grudge attached (<see cref="CrewMember.Rival"/>).</summary>
    RivalAce = 32,
}

/// <summary>How hurt a pilot is. Killed is not a state: a killed pilot leaves the crew.</summary>
public enum InjuryState
{
    None,
    Wounded,
    BadlyHurt,
}

/// <summary>What a crashed flier's injury roll came to. Killed takes a pilot off the crew; the
/// captain is never killed, badly hurt instead.</summary>
public enum InjuryOutcome
{
    Unhurt,
    Wounded,
    BadlyHurt,
    Killed,
}

/// <summary>What moved a member's morale last (G86), for the crew page. None until the first move; the save writes it by name.</summary>
public enum MoraleCause
{
    None,

    /// <summary>A payday: the wage met, the week in port, the zeppelin's upkeep and quarters.</summary>
    Payday,
    Unpaid,
    Share,
    Won,
    Failed,
    Abandoned,
    WingmanDown,
    Killed,
    CodeBroken,
    LongTrip,
    DuelWon,
    DuelLost,
    Event,
    Recruited,

    /// <summary>A payday under way with too little food aboard (<see cref="Hands.Feed"/>).</summary>
    ShortRations,

    /// <summary>A payday under the Shares Articles with the crew paid well under its wages, or well over (<see cref="Hands.SharesAgainstWages"/>).</summary>
    ThinShares,
    RichShares,
}

/// <summary>
/// One member of the gang's crew. A pilot has six stats rated 0 to 9, three hidden ones, a level and its points, traits, an
/// injury and a flying record. The captain has the same once <see cref="Settled"/>, but for the hidden stats and the traits, and
/// never dies. Ground crew have one skill, kept for life, and no experience.
/// Everyone asks a weekly wage fixed when they join, the captain nothing, and the Articles pay from
/// it. Everyone but the captain carries morale.
/// </summary>
public sealed class CrewMember
{
    /// <summary>The highest rating a skill takes; the lowest is 0.</summary>
    public const int MaxSkill = 9;

    /// <summary>The highest morale; the lowest is 0.</summary>
    public const int MaxMorale = 100;

    /// <summary>The stream a pilot's hidden stats are rolled on, keyed by the crew id.</summary>
    public const string HiddenStream = "pilot-hidden";

    /// <summary>The number of a pilot's stats, one per <see cref="PilotSkill"/>.</summary>
    public static readonly int StatCount = Enum.GetValues<PilotSkill>().Length;

    /// <summary>The first names rolled, each marked in <c>career_crew_files.json</c> for its photo.</summary>
    internal static readonly string[] GivenNames =
    {
        "Jack", "Betty", "Frank", "Rosa", "Hank", "Lou", "Mabel", "Eddie",
        "Vera", "Sam", "Ruby", "Buck", "Ida", "Walt", "June", "Gus",
        "Clara", "Otis", "Hazel", "Amos", "Nell", "Floyd", "Edna", "Virgil",
        "Opal", "Roscoe", "Lena", "Cyrus", "Pearl", "Elmer", "Dot", "Abe",
        "Marta", "Ike", "Lottie", "Hector", "Fern", "Mack", "Inez", "Wes",
        "Greta", "Tom", "Alma", "Chester", "Bea", "Luis", "Winnie", "Earl",
        "Agnes", "Joe", "Myrtle", "Rufus", "Cora", "Nate", "Tillie", "Dex",
    };

    private static readonly string[] Surnames =
    {
        "Malone", "Kowalski", "Doyle", "Reyes", "Hartley", "Brennan", "Okafor", "Stroud",
        "Lindqvist", "Carver", "Moreau", "Quill", "Tanaka", "Haskins", "Vance", "Delgado",
        "Pike", "Sullivan", "Nakamura", "Bianchi", "Fenwick", "Grady", "Horvath", "McCall",
        "Ashby", "Benson", "Castellano", "Drummond", "Engstrom", "Fitch", "Gallo", "Harlan",
        "Iverson", "Jansen", "Keogh", "Lomax", "Mendez", "Nash", "Oakley", "Petrakis",
        "Rhodes", "Schultz", "Tolliver", "Ulrich", "Wade", "Yoder", "Zamora", "Becker",
    };

    // Distinct from the rival aces' nicknames (career_ace_names.json), so a callsign on the radio names our side.
    private static readonly string[] Callsigns =
    {
        "Ace", "Bandit", "Bingo", "Boots", "Buzzard", "Chalk", "Cobra", "Comet",
        "Corky", "Deuce", "Doc", "Dynamo", "Falcon", "Flash", "Gator", "Ghost",
        "Hammer", "Hoss", "Jumbo", "Mustang", "Nickel", "Nitro", "Pepper", "Pistol",
        "Rebel", "Rook", "Sarge", "Scooter", "Sparky", "Stinger", "Tiger", "Torch",
        "Trapper", "Twister", "Vulture", "Wasp", "Wishbone", "Wrangler", "Yankee", "Zeke",
    };

    private readonly int[] _skills = new int[StatCount];
    private int _morale = CareerTunes.Default.Crew.StartingMorale;

    public CrewMember(string name, CrewRole role)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Role = role;
        if (role == CrewRole.Captain)
        {
            Array.Fill(_skills, CaptainStory.FirstRating);
        }
    }

    /// <summary>The member's id within the career, stable for life and never reused; -1 until the
    /// career enlists them.</summary>
    public int Id { get; internal set; } = -1;

    /// <summary>The whole name. Only the captain's changes, for the player's own (<see cref="CareerState.MakeCaptain"/>).</summary>
    public string Name { get; internal set; }

    public CrewRole Role { get; }

    public bool IsPilot => Role == CrewRole.Pilot;

    /// <summary>Whether this is the captain, with the first stats the player gave them (<see cref="Hands.SettleCaptain"/>). Before, each
    /// stat stands at <see cref="CaptainStory.FirstRating"/>, and the captain banks no experience.</summary>
    public bool Settled => Role == CrewRole.Captain && _skills.Sum() > StatCount * CaptainStory.FirstRating;

    public bool IsGroundCrew => Role is not (CrewRole.Captain or CrewRole.Pilot);

    /// <summary>The ground crew's one skill, 0 to <see cref="MaxSkill"/>.</summary>
    public int Skill { get; init; }

    public PilotTraits Traits { get; set; }

    /// <summary>Experience banked toward the next level (<see cref="LevelUp"/>).</summary>
    public int Experience { get; set; }

    /// <summary>The levels a pilot has reached; each sets the experience the next one costs.</summary>
    public int Level { get; set; }

    /// <summary>Stat points the levels gave and not yet spent (<see cref="Hands.RaiseSkill"/>).</summary>
    public int StatPoints { get; set; }

    /// <summary>A pilot's hidden stats; null until <see cref="RollHidden"/>, and for anyone but a pilot.</summary>
    public HiddenStats? Hidden { get; internal set; }

    public InjuryState Injury { get; set; }

    /// <summary>Days until a hurt member is fit again; 0 when unhurt.</summary>
    public int InjuryDaysLeft { get; set; }

    /// <summary>Whether a wingman who bailed out is down behind the lines, off the roster until his rescue is flown (<see cref="Contract.Downed"/>).</summary>
    public bool Downed { get; set; }

    public bool IsFit => Injury == InjuryState.None && !Downed;

    public int Sorties { get; set; }

    public int Kills { get; set; }

    /// <summary>Planes lost under this flier: each report that went down, shot down, flown in or bailed out of. A
    /// relaunch's second loss counts again; a plane that withdrew or came home damaged does not.</summary>
    public int Crashes { get; set; }

    /// <summary>The asking weekly wage in dollars, fixed when the member joins; the Articles pay a
    /// part of it (<see cref="Articles.WageOf"/>). A Greedy recruit's is raised at the roll.</summary>
    public int Wage { get; internal set; }

    /// <summary>Morale, 0 to <see cref="MaxMorale"/>; setting clamps. A member read from a save
    /// without it starts at the default tunes' <see cref="CrewTunes.StartingMorale"/>.</summary>
    public int Morale
    {
        get => _morale;
        set => _morale = Math.Clamp(value, 0, MaxMorale);
    }

    /// <summary>What moved <see cref="Morale"/> last (<see cref="MoveMorale"/>).</summary>
    public MoraleCause MoraleCause { get; set; }

    /// <summary>Whether the member is in a rival's or the law's pay, rolled weekly by
    /// <see cref="Articles.TraitorChance"/>. A traitor wingman may turn in flight, a mechanic sabotage and a ground hand tip off an ambush.</summary>
    public bool Traitor { get; set; }

    /// <summary>The rival gang a <see cref="PilotTraits.RivalAce"/> member came from, whose grudge
    /// follows them; null until the rivals attach one.</summary>
    public string? Rival { get; set; }

    /// <summary>The photo and notes of the member's personnel file, kept for life once <see cref="CareerState.FileHands"/>
    /// drew them. Null before, and for the captain.</summary>
    public PersonnelFile? File { get; internal set; }

    /// <summary>The id of the player's own person this is (<see cref="ModPerson.Id"/>), which finds their picture; null for a
    /// rolled hand.</summary>
    public string? Person { get; internal set; }

    /// <summary>Such a person's own biography, which stands in place of the file's notes; null for none.</summary>
    public string? Bio { get; internal set; }

    /// <summary>A pilot's rating in <paramref name="skill"/>; setting clamps to 0 to <see cref="MaxSkill"/>.</summary>
    public int this[PilotSkill skill]
    {
        get => _skills[(int)skill];
        set => _skills[(int)skill] = Math.Clamp(value, 0, MaxSkill);
    }

    /// <summary>A new member of <paramref name="role"/> rolled from <paramref name="dice"/>: a name,
    /// each skill the role has within <paramref name="skill"/>, the tunes' wage for it and their
    /// starting morale. Not yet enlisted; traits are left to the caller. A <paramref name="name"/> given replaces the
    /// rolled one and moves no other draw. A rolled name skips a given name or callsign already in <paramref name="taken"/>,
    /// and a pilot's or captain's carries a callsign: "Ida 'Rook' Quill".</summary>
    public static CrewMember Roll(
        CrewRole role, CareerDice dice, (int Min, int Max) skill, CareerTunes tunes, string? name = null, IReadOnlyCollection<string>? taken = null)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        if (name == null)
        {
            var (given, call, surname) = RollName(dice, taken ?? Array.Empty<string>());
            name = role is CrewRole.Pilot or CrewRole.Captain ? $"{given} '{call}' {surname}" : $"{given} {surname}";
        }
        if (role == CrewRole.Captain)
        {
            return new CrewMember(name, role) { Morale = tunes.Crew.StartingMorale };
        }

        if (role != CrewRole.Pilot)
        {
            int rating = dice.Range(2, skill.Min, skill.Max);
            return new CrewMember(name, role) { Skill = rating, Wage = tunes.Crew.WageFor(role, rating), Morale = tunes.Crew.StartingMorale };
        }

        var ratings = new int[StatCount];
        for (int i = 0; i < ratings.Length; i++)
        {
            ratings[i] = dice.Range(2 + i, skill.Min, skill.Max);
        }

        var pilot = new CrewMember(name, role) { Wage = tunes.Crew.WageFor(role, ratings.Average()), Morale = tunes.Crew.StartingMorale };
        pilot.SetSkills(ratings);
        return pilot;
    }

    /// <summary>The six stats of a four-skill rating (gunnery, airmanship, nerve, teamwork), each at the skill that fed it.
    /// Gunnery gives QuickDraw and DeadEye, airmanship SteadyHand and NaturalTouch, nerve Constitution and SixthSense.
    /// Teamwork feeds only the hidden Talker (<see cref="HiddenFromFour"/>). A save with four skills and a rolled ace convert by it.</summary>
    public static int[] FromFour(IReadOnlyList<int> four)
    {
        ArgumentNullException.ThrowIfNull(four);
        return new[] { four[2], four[0], four[0], four[1], four[1], four[2] };
    }

    /// <summary>The hidden stats a four-skill pilot flew with: airmanship as DareDevil, nerve as StunRecovery and teamwork
    /// as Talker. A converted save keeps its AI and order delay.</summary>
    public static HiddenStats HiddenFromFour(IReadOnlyList<int> four)
    {
        ArgumentNullException.ThrowIfNull(four);
        return new HiddenStats(four[1], four[2], four[3]);
    }

    /// <summary><paramref name="hidden"/>, or for a pilot without them (a rolled ace) what its <paramref name="stats"/> give:
    /// DareDevil at SteadyHand, StunRecovery at Constitution and Talker at the tunes' <see cref="CrewTunes.PilotTalker"/>.</summary>
    public static HiddenStats HiddenOf(IReadOnlyList<int> stats, HiddenStats? hidden, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(tunes);
        return hidden ?? new HiddenStats(stats[(int)PilotSkill.SteadyHand], stats[(int)PilotSkill.Constitution], tunes.Crew.PilotTalker);
    }

    /// <summary>The hand as a prisoner who may be recruited again: off the crew, with the stats, traits and record they had, at
    /// <see cref="CareerTunes.CaptiveRecruitMorale"/>.</summary>
    public CrewMember AsPrisoner(CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var prisoner = new CrewMember(Name, Role)
        {
            Skill = Skill,
            Traits = Traits,
            Experience = Experience,
            Level = Level,
            StatPoints = StatPoints,
            Hidden = Hidden,
            Sorties = Sorties,
            Kills = Kills,
            Crashes = Crashes,
            Wage = Wage,
            Morale = tunes.CaptiveRecruitMorale,
            MoraleCause = MoraleCause.Recruited,
            File = File,
            Person = Person,
            Bio = Bio,
        };
        prisoner.SetSkills(_skills);
        return prisoner;
    }

    /// <summary>Moves morale by <paramref name="delta"/> for <paramref name="cause"/>; a move of 0 keeps the last cause.</summary>
    public void MoveMorale(int delta, MoraleCause cause)
    {
        Morale += delta;
        if (delta != 0)
        {
            MoraleCause = cause;
        }
    }

    /// <summary>The pilot as a rival ace's four ratings, the reverse of <see cref="FromFour"/>. Each pair gives its mean,
    /// rounded down, and teamwork is the Talker of <see cref="HiddenOf"/>.</summary>
    public int[] ToFour(CareerTunes tunes)
    {
        int Mean(PilotSkill a, PilotSkill b) => (this[a] + this[b]) / 2;
        return new[]
        {
            Mean(PilotSkill.QuickDraw, PilotSkill.DeadEye), Mean(PilotSkill.SteadyHand, PilotSkill.NaturalTouch),
            Mean(PilotSkill.Constitution, PilotSkill.SixthSense), HiddenOf(_skills, Hidden, tunes).Talker,
        };
    }

    /// <summary>Sets the six stats from <paramref name="ratings"/> in <see cref="PilotSkill"/> order.</summary>
    public void SetSkills(IReadOnlyList<int> ratings)
    {
        ArgumentNullException.ThrowIfNull(ratings);
        for (int i = 0; i < _skills.Length; i++)
        {
            this[(PilotSkill)i] = ratings[i];
        }
    }

    /// <summary>Rolls a pilot's <see cref="Hidden"/> stats once, in <see cref="CrewTunes.HiddenStat"/> on
    /// <see cref="HiddenStream"/> by the career's seed and the crew id. A pilot who has them keeps them.</summary>
    public void RollHidden(ulong careerSeed, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        if (!IsPilot || Hidden != null)
        {
            return;
        }

        var dice = CareerDice.For(careerSeed, HiddenStream, Id);
        var (min, max) = tunes.Crew.HiddenStat;
        Hidden = new HiddenStats(dice.Range(0, min, max), dice.Range(1, min, max), dice.Range(2, min, max));
    }

    /// <summary>Spends banked experience on levels: each level costs its <see cref="CrewTunes.LevelExperience"/>
    /// entry, the last for every level past the list, and gives <see cref="CrewTunes.StatPointsPerLevel"/>.</summary>
    public void LevelUp(CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        for (int cost = NextLevelCost(tunes); (IsPilot || Settled) && Experience >= cost; cost = NextLevelCost(tunes))
        {
            Experience -= cost;
            Level++;
            StatPoints += tunes.Crew.StatPointsPerLevel;
        }
    }

    /// <summary>The experience the pilot's next level costs.</summary>
    public int NextLevelCost(CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        return tunes.Crew.LevelExperience[Math.Min(Level, tunes.Crew.LevelExperience.Count - 1)];
    }

    /// <summary>A name's three parts from <paramref name="dice"/>, the given name and the callsign ones <paramref name="taken"/> lacks.</summary>
    internal static (string Given, string Call, string Surname) RollName(CareerDice dice, IReadOnlyCollection<string> taken) => (
        Unused(GivenNames, dice.Range(0, 0, GivenNames.Length - 1), g => taken.Any(t => t.StartsWith(g + " ", StringComparison.Ordinal))),
        // Draw 8 sits past the pilot's six stat draws (2 to 7).
        Unused(Callsigns, dice.Range(8, 0, Callsigns.Length - 1), c => taken.Any(t => t.Contains($"'{c}'", StringComparison.Ordinal))),
        Surnames[dice.Range(1, 0, Surnames.Length - 1)]);

    /// <summary>The first entry of <paramref name="pool"/> from <paramref name="start"/> on, wrapping, that is not
    /// <paramref name="used"/>; the start entry when every one is.</summary>
    private static string Unused(string[] pool, int start, Func<string, bool> used)
    {
        for (int i = 0; i < pool.Length; i++)
        {
            string entry = pool[(start + i) % pool.Length];
            if (!used(entry))
            {
                return entry;
            }
        }

        return pool[start];
    }
}
