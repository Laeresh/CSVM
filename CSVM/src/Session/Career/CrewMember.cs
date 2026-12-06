using System;
using System.Linq;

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

/// <summary>A wingman pilot's four skills, the order <see cref="CrewMember"/> indexes them in.</summary>
public enum PilotSkill
{
    Gunnery,
    Airmanship,
    Nerve,
    Teamwork,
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

/// <summary>
/// One member of the gang's crew. The captain has no skills, only an injury state, and never dies.
/// A pilot has four skills rated 0 to 9, banked experience, traits, an injury and its days left, and
/// a sortie, kill and crash history. Ground crew have one skill, kept for life, and no experience.
/// Everyone asks a weekly wage fixed when they join, the captain nothing, and the Articles pay from
/// it. Everyone but the captain carries morale.
/// </summary>
public sealed class CrewMember
{
    /// <summary>The highest rating a skill takes; the lowest is 0.</summary>
    public const int MaxSkill = 9;

    /// <summary>The highest morale; the lowest is 0.</summary>
    public const int MaxMorale = 100;

    private static readonly string[] GivenNames =
    {
        "Jack", "Betty", "Frank", "Rosa", "Hank", "Lou", "Mabel", "Eddie",
        "Vera", "Sam", "Ruby", "Buck", "Ida", "Walt", "June", "Gus",
    };

    private static readonly string[] Surnames =
    {
        "Malone", "Kowalski", "Doyle", "Reyes", "Hartley", "Brennan", "Okafor", "Stroud",
        "Lindqvist", "Carver", "Moreau", "Quill", "Tanaka", "Haskins", "Vance", "Delgado",
    };

    private readonly int[] _skills = new int[4];
    private int _morale = CareerTunes.Default.StartingMorale;

    public CrewMember(string name, CrewRole role)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Role = role;
    }

    /// <summary>The member's id within the career, stable for life and never reused; -1 until the
    /// career enlists them.</summary>
    public int Id { get; internal set; } = -1;

    public string Name { get; }

    public CrewRole Role { get; }

    public bool IsPilot => Role == CrewRole.Pilot;

    public bool IsGroundCrew => Role is not (CrewRole.Captain or CrewRole.Pilot);

    /// <summary>The ground crew's one skill, 0 to <see cref="MaxSkill"/>.</summary>
    public int Skill { get; init; }

    public PilotTraits Traits { get; set; }

    /// <summary>Experience banked and not yet spent on a skill.</summary>
    public int Experience { get; set; }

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
    /// without it starts at the default tunes' <see cref="CareerTunes.StartingMorale"/>.</summary>
    public int Morale
    {
        get => _morale;
        set => _morale = Math.Clamp(value, 0, MaxMorale);
    }

    /// <summary>Whether the member is in a rival's or the law's pay, rolled weekly by
    /// <see cref="Articles.TraitorChance"/>. A traitor wingman may turn in flight, a mechanic sabotage and a ground hand tip off an ambush.</summary>
    public bool Traitor { get; set; }

    /// <summary>The rival gang a <see cref="PilotTraits.RivalAce"/> member came from, whose grudge
    /// follows them; null until the rivals attach one.</summary>
    public string? Rival { get; set; }

    /// <summary>A pilot's rating in <paramref name="skill"/>; setting clamps to 0 to <see cref="MaxSkill"/>.</summary>
    public int this[PilotSkill skill]
    {
        get => _skills[(int)skill];
        set => _skills[(int)skill] = Math.Clamp(value, 0, MaxSkill);
    }

    /// <summary>A new member of <paramref name="role"/> rolled from <paramref name="dice"/>: a name,
    /// each skill the role has within <paramref name="skill"/>, the tunes' wage for it and their
    /// starting morale. Not yet enlisted; traits are left to the caller. A <paramref name="name"/> given replaces the
    /// rolled one and moves no other draw.</summary>
    public static CrewMember Roll(CrewRole role, CareerDice dice, (int Min, int Max) skill, CareerTunes tunes, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        name ??= FormattableString.Invariant(
            $"{GivenNames[dice.Range(0, 0, GivenNames.Length - 1)]} {Surnames[dice.Range(1, 0, Surnames.Length - 1)]}");
        if (role == CrewRole.Captain)
        {
            return new CrewMember(name, role) { Morale = tunes.StartingMorale };
        }

        if (role != CrewRole.Pilot)
        {
            int rating = dice.Range(2, skill.Min, skill.Max);
            return new CrewMember(name, role) { Skill = rating, Wage = tunes.WageFor(role, rating), Morale = tunes.StartingMorale };
        }

        var ratings = new int[4];
        for (int i = 0; i < ratings.Length; i++)
        {
            ratings[i] = dice.Range(2 + i, skill.Min, skill.Max);
        }

        var pilot = new CrewMember(name, role) { Wage = tunes.WageFor(role, ratings.Average()), Morale = tunes.StartingMorale };
        for (int i = 0; i < ratings.Length; i++)
        {
            pilot[(PilotSkill)i] = ratings[i];
        }

        return pilot;
    }
}
