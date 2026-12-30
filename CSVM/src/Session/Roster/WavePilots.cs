using CSVM.Mech3;
using CSVM.Mech3.Files;

namespace CSVM.Session.Roster;

/// <summary>The draws that make an Instant Action wave member's pilot: the nine stats and the accent.
/// A bot seat and a career ace draw through them too. Pure over the caller's own <c>rand()</c>
/// pull.</summary>
public static class WavePilots
{
    // The five hand-authored pilot personalities a wave member's nine-stat vector is rolled from,
    // `row = draw % 5` per aircraft. The decode is docs/formats/instant-action.md "A wave enemy's nine
    // pilot stats are drawn at random from a table of five, not from its skill".
    private static readonly int[][] Personalities =
    {
        new[] { 5, 7, 5, 3, 2, 1, 4, 4, 4 },
        new[] { 4, 3, 4, 5, 7, 5, 3, 5, 5 },
        new[] { 3, 4, 3, 7, 3, 6, 4, 5, 4 },
        new[] { 7, 5, 6, 3, 3, 2, 4, 4, 4 },
        new[] { 4, 4, 4, 4, 4, 4, 4, 4, 4 },
    };

    /// <summary>One wave member's nine pilot stats, the wave sequencer's own per-aircraft roll
    /// (<c>FUN_0045a280</c>): <c>row = draw % 5</c> over <see cref="Personalities"/>. Pure
    /// over the caller's own <c>rand()</c> pull. The row is the spawn's
    /// <see cref="AiSpawn.RosterSkills"/> and comes without the wave's skill, which the spawn adds.</summary>
    public static AiSkillVector Stats(uint draw)
    {
        var row = Personalities[draw % 5];
        return new AiSkillVector
        {
            DareDevil = row[0],
            NaturalTouch = row[1],
            SixthSense = row[2],
            DeadEye = row[3],
            QuickDraw = row[4],
            SteadyHand = row[5],
            StunRecovery = row[6],
            Talker = row[7],
            Constitution = row[8],
        };
    }

    /// <summary>The wingman accent range's own re-roll (docs/formats/instant-action.md "an
    /// accentID of exactly 12 is re-rolled as 12 + rand() % 5"). It applies to a wave member's
    /// <see cref="InstantActionWave.EnemyAccentId"/> at spawn time. It never applies to the ace's or a
    /// wingman's accent, both of which are already decided elsewhere. Pure over the caller's own
    /// <c>rand()</c> pull. Any other accent id, the built-in -1 default included, passes through
    /// unchanged.</summary>
    public static int AccentId(int accentId, uint draw) =>
        accentId == 12 ? 12 + (int)(draw % 5) : accentId;
}
