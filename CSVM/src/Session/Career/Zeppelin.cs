using System;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>The zeppelin's nine modules (phase 3 decision 10, phase 4's last three). A save keys each
/// by name, so a later module appends and an older save reads it at level 1.</summary>
public enum ZeppelinModule
{
    /// <summary>Caps the planes the gang keeps.</summary>
    HangarDeck,

    /// <summary>Multiplies the mechanic's daily hours.</summary>
    MachineShop,

    /// <summary>Caps the crew aboard.</summary>
    CrewQuarters,

    /// <summary>A factor on the broadside in a base defence.</summary>
    GunDeck,

    /// <summary>A factor on the hull in a base defence; the cells can be wrecked.</summary>
    GasCells,

    /// <summary>Factors on a trip's days and its fuel per day.</summary>
    Engines,

    /// <summary>The contract's negotiation points, and with a radio operator aboard the most hidden
    /// items the board reveals.</summary>
    RadioRoom,

    /// <summary>Caps the crates of cargo the gang carries.</summary>
    CargoHold,

    /// <summary>Caps the captives held for ransom.</summary>
    Brig,
}

/// <summary>What the shipyard is doing to the zeppelin: <see cref="Module"/> raised a level, or with
/// <see cref="Repair"/> the wrecked gas cells mended, done when <see cref="DaysLeft"/> reaches 0.</summary>
public readonly record struct YardWork(ZeppelinModule Module, int DaysLeft, bool Repair = false);

/// <summary>
/// The gang's zeppelin: each module's level, 1 to <see cref="MaxLevel"/>, the shipyard's work in
/// progress and whether the gas cells are wrecked. State only; <see cref="CareerState"/> prices, refuses
/// and passes the days, reading what each level does from <see cref="CareerTunes"/>.
/// </summary>
public sealed class Zeppelin
{
    public const int MaxLevel = 3;

    private readonly int[] _levels = Enumerable.Repeat(1, Enum.GetValues<ZeppelinModule>().Length).ToArray();

    /// <summary>The shipyard's work in progress, or null.</summary>
    public YardWork? Work { get; internal set; }

    /// <summary>Whether the shipyard is at work, which keeps the zeppelin from travelling (decision 11).</summary>
    public bool InYard => Work != null;

    /// <summary>Whether the gas cells are wrecked, slowing travel until repaired (decision 17).</summary>
    public bool GasCellsWrecked { get; internal set; }

    /// <summary>The levels above 1 summed over every module, which the upkeep charges.</summary>
    public int LevelsAboveFirst => _levels.Sum(l => l - 1);

    public int Level(ZeppelinModule module) => _levels[(int)module];

    /// <summary>Sets <paramref name="module"/>'s level, clamped to 1 to <see cref="MaxLevel"/>; the store's and an upgrade's seam.</summary>
    internal void SetLevel(ZeppelinModule module, int level) => _levels[(int)module] = Math.Clamp(level, 1, MaxLevel);
}
