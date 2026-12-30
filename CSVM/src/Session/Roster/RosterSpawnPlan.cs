using System;
using System.Collections.Generic;
using CSVM.Flight.Ai;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>One campaign roster block, planned: everything the placement step needs. It is resolved
/// from the block's fields, the vehicle def table and the chapter's nets, and reads nothing from
/// the engine. The decoded fork is <see cref="Escorts"/> or <see cref="Net"/>, never both set
/// (docs/org/aiPilot.md "A net demotes a wingman").</summary>
public sealed record RosterSpawnPlan
{
    public required string Name { get; init; }

    /// <summary>The vehicle def the block resolves to (<c>blakepeace_2</c> for
    /// <c>blakepeace_2_1</c>).</summary>
    public required string Def { get; init; }

    /// <summary>The player airframe node the model is built from; on a <see cref="Surface"/>
    /// plan the def's own name, which is the chapter's library-root model of the hull.</summary>
    public required string PlaneNode { get; init; }

    /// <summary>A <c>mode ship</c> block: no airframe, no pilot. Built and driven by
    /// <c>Session.World.SurfaceVehicleRuntime</c>; <c>CampaignRosterPlan.SpawnFor</c> refuses it.</summary>
    public bool Surface { get; init; }

    /// <summary>The AI def the stats resolve down, or null when <see cref="Def"/> does not derive
    /// from the airframe's base def and the plain base def flies instead.</summary>
    public string? AiDef { get; init; }

    /// <summary>The def the livery comes from when <see cref="AiDef"/> is null: the block's own
    /// <see cref="Def"/>, whose paint slots the original's spawn reads whatever airframe flies it
    /// (docs/org/paint.md). Null when the AI def resolved, since it carries the livery, and on a
    /// hull.</summary>
    public string? LiveryDef => Surface || AiDef != null ? null : Def;

    /// <summary>The resolved def's <c>mode</c>.</summary>
    public required string Mode { get; init; }

    public Vector3 Position { get; init; }

    public float YawDeg { get; init; }

    public int? Team { get; init; }

    public int Group { get; init; }

    /// <summary>The block's <c>deactivated</c> flag: built inert, waiting for
    /// <c>WAKEUP_ENEMIES</c> or a generator launch.</summary>
    public bool Inert { get; init; }

    /// <summary>The patrol net the block authored and the chapter carries, or null.</summary>
    public AiNet? Net { get; init; }

    /// <summary>The net id the block authored that the chapter does not carry, or null.</summary>
    public int? MissingNetId { get; init; }

    /// <summary>The decoded fork: <c>mode wingman</c> with no authored net. The pilot flies
    /// <see cref="AiEscort"/> on <see cref="LeaderName"/> and no patrol net.</summary>
    public bool Escorts { get; init; }

    /// <summary>The <c>primary_target</c> name: the formation leader of an escorting block, the
    /// gunner's assignment on any other; null when unset.</summary>
    public string? LeaderName { get; init; }

    /// <summary>The volumes in the decoded order: the net's non-zero values, the block's own
    /// over them. The <c>min_ai_active_dist</c> floor is applied at placement.</summary>
    public AiVolumeSet Volumes { get; init; }

    public AiSkillVector Skills { get; init; }

    public long SignatureMask { get; init; }

    public IReadOnlyList<AiRatingBias> Biases { get; init; } = Array.Empty<AiRatingBias>();

    public int? AccentId { get; init; }

    public bool Nitro { get; init; }

    /// <summary>The roster's own <c>ace</c> flag (slot 67): the block a mission script singles
    /// out. Its skill ratings are exempt from the difficulty offset
    /// (<see cref="CSVM.Flight.Hangar.Difficulty.SkillRatingForSpawn"/>) and its kill goes to the
    /// debrief's starred tally (docs/org/debrief.md#what-the-tallies-count).</summary>
    public bool Ace { get; init; }

    /// <summary>The block's <c>bait</c> flag (slot 42, <see cref="AiSkills.RosterBait"/>).</summary>
    public bool Bait { get; init; } = true;

    /// <summary>The block's <c>init_health</c> (slot 7), the whole-vehicle health-pool override. Null
    /// when the slot is unset, <c>0.0</c> or absent (docs/org/vehicleDamage.md "Where the
    /// numbers come from at spawn").</summary>
    public float? InitHealth { get; init; }

    /// <summary>The block's <c>armor</c> (slot 66): the whole-vehicle armour-pool override, or
    /// null on <c>-1</c> or a short block. ⚠ A missing slot is not a zero: 33 of 414 shipped
    /// blocks stop before this one and must read null here, never <c>0.0</c>.</summary>
    public float? Armor { get; init; }

    public string? TaxiPath { get; init; }

    public float? PrefEngageAlt { get; init; }

    public string? Title { get; init; }

    /// <summary>The block's own <c>objectiveTarget</c> flag (slot 37): true when this block's
    /// aircraft itself carries the mission's objective marker, gated together with
    /// <see cref="HelpLabel"/> (docs/formats/ai-rosters.md "Field table").</summary>
    public bool ObjectiveTarget { get; init; }

    /// <summary>The block's own <c>helpLabel</c> (slot 39) raw. It is the MSG_OBJ_* key its marker
    /// carries when <see cref="ObjectiveTarget"/> is set, or designer text otherwise.
    /// C4/M05's <c>blakepeace_3_1</c>/<c>_2</c> author <c>"Blake Aviation"</c> with the flag unset.
    /// ⚠ Gate on <see cref="ObjectiveTarget"/> before treating this as a message key.</summary>
    public string? HelpLabel { get; init; }

    /// <summary>The block's own <c>categoryLabel</c> (slot 38) raw: the MSG_* key the label half of
    /// its marker's line 1 prints, beside <see cref="HelpLabel"/>'s category half.</summary>
    public string? CategoryLabel { get; init; }

    /// <summary>The menu-chosen loadout laid over the stock table, the campaign wingman's only.</summary>
    public LoadoutChoice? Fit { get; init; }

    /// <summary>The paint this block is built in, overriding whatever its own def and team would
    /// resolve. Set only for the airframe hand-over's <c>wingman_4</c>, which wears the player's
    /// own livery because it is about to be handed the player's own aeroplane.</summary>
    public PaintScheme? Scheme { get; init; }

    /// <summary>The hangar build the block flies, its guns, engine and armour: a Legends mission's gang wingman alone.</summary>
    public CustomPlaneDef? Build { get; init; }

    /// <summary>The spawn nose, from the block's yaw in the mission-data convention.</summary>
    public Vector3 Forward => new Basis(Vector3.Up, Mathf.DegToRad(YawDeg)) * Vector3.Forward;

    /// <summary>This block flown from a gang's seat: the seat's build and paint, and its pilot's skills
    /// by <paramref name="skillsOf"/>. A seat with no pilot keeps the block's own. The armour the
    /// seat's plane has lost is the session's to put on.</summary>
    internal RosterSpawnPlan SeatedBy(CareerSeatSpec seat, Func<CareerPilotSpec, AiSkillVector>? skillsOf)
    {
        var skills = Skills;
        if (seat.Pilot is { } pilot)
        {
            skills = skillsOf?.Invoke(pilot)
                ?? throw new InvalidOperationException($"roster '{Name}' has a crew pilot and nothing to read the skills with");
        }

        return this with
        {
            Build = seat.Build,
            Scheme = seat.ShippedSkins ? null : CustomPlaneBuild.PaintOn(seat.Build, PlaneNode),
            Skills = skills,
            Nitro = CustomPlaneBuild.HasNitrous(seat.Build),
        };
    }
}
