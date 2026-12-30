namespace CSVM.Flight.Airframe;

/// <summary>
/// What a person's plane gains from the ratings of the pilot who flies it, as factors on the plane's own values. A career
/// flight makes one a seat (<c>CareerSorties.BonusOf</c>). Every other flight, and every AI, has <see cref="None"/>.
/// </summary>
public sealed record PilotBonus
{
    /// <summary>The plane as it is. ⚠ An unrated pilot gets this very object, which copies and draws nothing.</summary>
    public static readonly PilotBonus None = new();

    /// <summary>On the gun rounds' launch scatter.</summary>
    public float Scatter { get; init; } = 1f;

    /// <summary>On the rate the aim assist settles at.</summary>
    public float AimCatchup { get; init; } = 1f;

    /// <summary>On the rate guns and rockets fire at.</summary>
    public float FireRate { get; init; } = 1f;

    /// <summary>On the pitch, roll and rudder torque.</summary>
    public float Turn { get; init; } = 1f;

    /// <summary>On the level top speed, given as engine power (<see cref="PlaneStats.WithPilot"/>).</summary>
    public float TopSpeed { get; init; } = 1f;

    /// <summary>On the shake a hit gives.</summary>
    public float HitShake { get; init; } = 1f;

    /// <summary>On the seconds a flash burst blinds for.</summary>
    public float FlashSeconds { get; init; } = 1f;

    /// <summary>On the seconds a sonic burst's wash lasts.</summary>
    public float SonicSeconds { get; init; } = 1f;

    /// <summary>On the seconds a full nitro tank lasts.</summary>
    public float NitroSeconds { get; init; } = 1f;

    /// <summary>On the chance that a crash hurts the pilot, which the career rolls.</summary>
    public float Injury { get; init; } = 1f;

    /// <summary>The chance to dodge a hit, 0 for none.</summary>
    public float Dodge { get; init; }

    /// <summary>The step in percent the target marker reads an enemy's armor and hull at, 1 for exact and 0 for no
    /// reading.</summary>
    public int StatusStep { get; init; }
}
