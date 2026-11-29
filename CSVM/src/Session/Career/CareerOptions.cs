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
/// off no flier is killed. <see cref="SecondChances"/> and <see cref="Ironman"/> are only stored here; the restart
/// and the captain's death read them. The defaults play as a career before the options.
/// </summary>
public sealed record CareerOptions(
    CareerRegion Region = CareerRegion.Hawaii,
    StartingPosition Position = StartingPosition.DebtRidden,
    CareerEconomy Economy = CareerEconomy.Standard,
    bool PilotDeath = true,
    bool SecondChances = true,
    bool Ironman = false)
{
    /// <summary>A career's options when it names none: an older save's and today's new-career page's.</summary>
    public static CareerOptions Default { get; } = new();
}
