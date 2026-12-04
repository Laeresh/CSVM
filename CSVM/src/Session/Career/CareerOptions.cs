namespace CSVM.Session.Career;

/// <summary>What a new career starts with (phase 6 decision 15). The numbers are <see cref="CareerTunes"/>'s.</summary>
public enum StartingPosition
{
    /// <summary>The moneylender's loan: <see cref="CareerTunes.StartingCash"/> and <see cref="CareerTunes.StartingDebt"/>.</summary>
    DebtRidden,

    /// <summary>A letter of marque from the starting region's nation: less cash, no debt, its standing, heat cooling faster.</summary>
    Privateer,

    /// <summary>Rich and already wanted: much cash, no debt, heat, and every map nation's standing low.</summary>
    Notorious,
}

/// <summary>How a career's fees and costs scale (phase 6 decision 17); <see cref="CareerTunes.For"/> applies it.</summary>
public enum CareerEconomy
{
    Generous,
    Standard,
    Harsh,
}

/// <summary>
/// The options a career is started with, saved with it (PLAN-career-legends-coop A1). The career's tunes are
/// <see cref="CareerTunes.For"/> these. They are never saved, so a loaded career re-derives them. With pilot death
/// off no flier is killed. <see cref="SecondChances"/> allows the sortie restart; <see cref="Ironman"/> saves the launch,
/// takes the restart away and lets the captain die (A2). The defaults play as a career before the options.
/// </summary>
public sealed record CareerOptions(
    CareerRegion Region = CareerRegion.Hawaii,
    StartingPosition Position = StartingPosition.DebtRidden,
    CareerEconomy Economy = CareerEconomy.Standard,
    bool PilotDeath = true,
    bool SecondChances = true,
    bool Ironman = false)
{
    // Decision 21 held in the fields, so no constructor, `with` or save ever reads Ironman with second chances on.
    private readonly bool _ironman = Ironman;
    private readonly bool _secondChances = SecondChances && !Ironman;

    /// <summary>A career's options when it names none: an older save's and today's new-career page's.</summary>
    public static CareerOptions Default { get; } = new();

    /// <summary>Whether a sortie may be flown again from its launch: the pause menu's restart. Always off under
    /// <see cref="Ironman"/> (phase 6 decision 21).</summary>
    public bool SecondChances
    {
        get => _secondChances;
        init => _secondChances = value && !_ironman;
    }

    /// <summary>Whether every result stands: the launch is saved, a quit is a failure and the captain can die.</summary>
    public bool Ironman
    {
        get => _ironman;
        init => (_ironman, _secondChances) = (value, _secondChances && !value);
    }
}
