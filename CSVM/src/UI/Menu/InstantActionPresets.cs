using System;
using System.Collections.Generic;
using CSVM.Mech3;

namespace CSVM.UI.Menu;

/// <summary>
/// The original's Instant Action Table of Contents: 19 named preset scenarios that fill the whole
/// setup screen when one is picked. Decoded from 19 records of 0x230 bytes at `0x0061b090`, applied
/// by `FUN_004102c0` over the live setup struct at `0x0064ab5c`. The record layout, the per-preset
/// configuration and the sentinel rules are in docs/formats/instant-action.md, "Table of Contents
/// presets". The table, <see cref="InstantAction.Presets"/>, names each field (an environment by its chapter), not the record's
/// dropdown indices, so a roster reordering cannot silently invalidate it. The indices come from
/// <see cref="Resolve"/> against <see cref="InstantActionFeature"/>'s rosters, every
/// presentation's single source of order. Presets fly STOCK airframes (a record's own two plane
/// blocks are overwritten from the stock table at `0x00619f58`), so nothing here depends on the
/// hangar.
/// </summary>
public static class InstantActionPresets
{
    // What FUN_004102c0 substitutes for a wave whose militia/skill/aircraft are the out-of-range
    // "unset" sentinels (13, 3 and 11, each one past its dropdown's last row): militia 4, skill 1,
    // aircraft 5. The substitution is self-consistent because Fortune Hunter flies all eleven, so
    // the aircraft always resolves. It never reaches a flown mission, the mission builder
    // FUN_004175f0 skips any wave at 0 enemies, but it IS what a pilot inherits on raising the
    // count of an empty wave, so dropping it would be right in one state and wrong in the other.
    private const string UnsetMilitia = InstantAction.PlayerMilitia;
    private const string UnsetAircraft = "Devastator";
    private const string UnsetSkill = "veteran";

    /// <summary>The 19 presets in the order the contents list shows them (<see cref="InstantAction.Presets"/>).</summary>
    public static IReadOnlyList<InstantActionPreset> All => InstantAction.Presets;

    /// <summary>Turns preset <paramref name="index"/> into the cursor positions the setup holds,
    /// resolved against <see cref="InstantActionFeature"/>'s rosters so a preset can never disagree
    /// with the list it is filling. The returned wave array is always <paramref name="waveSlots"/>
    /// long; slots the preset does not use carry 0 enemies and the substitution above. Throws
    /// <see cref="ArgumentException"/> on a name no roster holds, the same fail-loud policy
    /// <see cref="InstantActionFeature.AircraftFor"/> applies to wizard-only data.</summary>
    public static Applied Resolve(int index, int waveSlots)
    {
        if (index < 0 || index >= All.Count)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"there are {All.Count} presets");

        var preset = All[index];
        int environmentIndex = IndexOf(InstantActionFeature.Environments, e => e.Code, preset.Environment, "environment", preset.Name);
        string code = preset.Environment;
        // The mission-type cursor indexes the FILTERED roster for that environment (Stunt Flying is
        // dropped where disallow_missions bars it), not the four-row master list.
        int missionTypeIndex = IndexOf(InstantActionFeature.MissionTypesFor(code), m => m.Key, preset.MissionType, "mission type", preset.Name);

        var planes = InstantActionFeature.Airframes;
        int playerPlaneIndex = IndexOf(planes, p => p.Name, preset.PlayerPlane, "player aircraft", preset.Name);
        int? wingmanPlaneIndex = preset.WingmanPlane is { } wingman
            ? IndexOf(planes, p => p.Name, wingman, "wingman aircraft", preset.Name)
            : null;

        var waves = new AppliedWave[waveSlots];
        for (int i = 0; i < waves.Length; i++)
        {
            var wave = i < preset.Waves.Length
                ? preset.Waves[i]
                : new InstantActionPresetWave(0, UnsetMilitia, UnsetAircraft, UnsetSkill);
            int militiaIndex = IndexOf(InstantActionFeature.Militias, m => m.Name, wave.Militia, "militia", preset.Name);
            waves[i] = new AppliedWave(
                wave.Count,
                militiaIndex,
                IndexOf(InstantActionFeature.AircraftFor(wave.Militia), a => a, wave.Aircraft, $"{wave.Militia} aircraft", preset.Name),
                IndexOf(InstantActionFeature.Skills, s => s, wave.Skill, "skill", preset.Name));
        }

        return new Applied(environmentIndex, missionTypeIndex, playerPlaneIndex,
            preset.NumWingmen, wingmanPlaneIndex, waves);
    }

    private static int IndexOf<T>(IReadOnlyList<T> roster, Func<T, string> name, string value, string what, string preset)
    {
        for (int i = 0; i < roster.Count; i++)
        {
            if (name(roster[i]) == value)
                return i;
        }

        throw new ArgumentException($"preset '{preset}': '{value}' is not a known {what}");
    }

    /// <summary>One wave resolved to the cursor positions the wave editor holds.</summary>
    public readonly record struct AppliedWave(int Count, int MilitiaIndex, int AircraftIndex, int SkillIndex);

    /// <summary>A preset resolved against the live rosters. <c>WingmanPlaneIndex</c> is null when
    /// the preset flies no wingmen, in which case the screen's own wingman-aircraft cursor is left
    /// where it was rather than moved to a value the decode does not report.</summary>
    public sealed record Applied(
        int EnvironmentIndex,
        int MissionTypeIndex,
        int PlayerPlaneIndex,
        int NumWingmen,
        int? WingmanPlaneIndex,
        AppliedWave[] Waves);
}
