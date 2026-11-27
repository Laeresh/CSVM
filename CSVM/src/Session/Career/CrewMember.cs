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

/// <summary>A pilot's traits; a pilot may hold any of them together.</summary>
[Flags]
public enum PilotTraits
{
    None = 0,
    Gunslinger = 1,
    Careful = 2,
    Hothead = 4,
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
/// a kill and sortie history. Ground crew have one skill, kept for life, and no experience.
/// Everyone draws a weekly wage fixed when they join; the captain's is nothing.
/// </summary>
public sealed class CrewMember
{
    /// <summary>The highest rating a skill takes; the lowest is 0.</summary>
    public const int MaxSkill = 9;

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

    public bool IsFit => Injury == InjuryState.None;

    public int Sorties { get; set; }

    public int Kills { get; set; }

    /// <summary>The weekly wage in dollars, fixed when the member joins.</summary>
    public int Wage { get; init; }

    /// <summary>A pilot's rating in <paramref name="skill"/>; setting clamps to 0 to <see cref="MaxSkill"/>.</summary>
    public int this[PilotSkill skill]
    {
        get => _skills[(int)skill];
        set => _skills[(int)skill] = Math.Clamp(value, 0, MaxSkill);
    }

    /// <summary>A new member of <paramref name="role"/> rolled from <paramref name="dice"/>: a name,
    /// each skill the role has within <paramref name="skill"/>, and the tunes' wage for it. Not yet
    /// enlisted; traits are left to the caller.</summary>
    public static CrewMember Roll(CrewRole role, CareerDice dice, (int Min, int Max) skill, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        string name = FormattableString.Invariant(
            $"{GivenNames[dice.Range(0, 0, GivenNames.Length - 1)]} {Surnames[dice.Range(1, 0, Surnames.Length - 1)]}");
        if (role == CrewRole.Captain)
        {
            return new CrewMember(name, role);
        }

        if (role != CrewRole.Pilot)
        {
            int rating = dice.Range(2, skill.Min, skill.Max);
            return new CrewMember(name, role) { Skill = rating, Wage = tunes.WageFor(role, rating) };
        }

        var ratings = new int[4];
        for (int i = 0; i < ratings.Length; i++)
        {
            ratings[i] = dice.Range(2 + i, skill.Min, skill.Max);
        }

        var pilot = new CrewMember(name, role) { Wage = tunes.WageFor(role, ratings.Average()) };
        for (int i = 0; i < ratings.Length; i++)
        {
            pilot[(PilotSkill)i] = ratings[i];
        }

        return pilot;
    }
}
