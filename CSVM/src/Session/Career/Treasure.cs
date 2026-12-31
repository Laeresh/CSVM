using System;
using System.Collections.Generic;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// One very valuable thing a tip's haul can be instead of cash. It waits in <see cref="Spoils.Treasures"/>, taking
/// no room in the cargo hold, until a broker finds a buyer (<see cref="Spoils.FindBuyer"/>).
/// A buyer offers a share of its <see cref="Value"/>. <see cref="AskedOn"/> is the day the last one asked, null before any.
/// </summary>
public sealed record Treasure(string Id, int Value, int? AskedOn = null)
{
    /// <summary>The dice stream a tip's treasure is rolled on, keyed by the contract's seed.</summary>
    public const string Stream = "treasure";

    /// <summary>Every treasure's id, the key of its name's line. ⚠ Append only: the order is the draw order.</summary>
    public static readonly IReadOnlyList<string> Ids = new[]
    {
        "career_treasure.black_pearls",
        "career_treasure.gold_buddha",
        "career_treasure.jewelled_egg",
        "career_treasure.death_mask",
        "career_treasure.violin",
        "career_treasure.old_master",
        "career_treasure.sapphire",
        "career_treasure.first_folio",
        "career_treasure.jade_dragon",
        "career_treasure.tea_service",
        "career_treasure.sun_disc",
        "career_treasure.tiara",
        "career_treasure.samurai_sword",
        "career_treasure.bronze_horse",
        "career_treasure.illuminated_bible",
        "career_treasure.gold_bars",
        "career_treasure.rough_diamonds",
        "career_treasure.stamp_album",
        "career_treasure.marble_venus",
        "career_treasure.music_box",
    };

    /// <summary>The thing as a sentence names it, "a rope of black pearls".</summary>
    public string Name => Lines.Text(Id);

    /// <summary>The treasure the contract seeded <paramref name="seed"/> carries, its value to the 500 dollars.</summary>
    public static Treasure Roll(ulong seed, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var dice = CareerDice.For(seed, Stream);
        return new Treasure(Ids[dice.Range(0, 0, Ids.Count - 1)], dice.Range(1, tunes.Market.TreasureValue.Min / 500, tunes.Market.TreasureValue.Max / 500) * 500);
    }
}
