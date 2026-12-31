using System;
using System.Collections.Generic;
using CSVM.Flight.Ai;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Session.Roster;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Campaign;

/// <summary>What one generator launch builds; see
/// <see cref="CampaignRosterPlan.ResolveGeneratorLaunch"/>.</summary>
public enum GeneratorLaunch
{
    /// <summary>The roster block the <c>vehicle.params</c> label names.</summary>
    Template,

    /// <summary>The CLI airframe: the generator authors no label.</summary>
    Airframe,

    /// <summary>Nothing: the label names no block, and the launch is counted all the same.</summary>
    Empty,

    /// <summary>A surface vehicle: the block names a <c>mode ship</c> def, which has no airframe
    /// and is built by the surface-vehicle runtime, never by the aircraft spawner.</summary>
    Surface,
}

/// <summary>
/// The engine-free planning step of the campaign roster spawner: every block of a mission's
/// <c>aiv</c> roster resolved to a <see cref="RosterSpawnPlan"/>, with the decoded net-versus-
/// escort fork applied and the volumes merged in the original's order. The placement half is
/// <c>CampaignDirector.BuildRoster</c>. A <c>mode ship</c> block plans as a surface vehicle; the
/// player's own block and any other block with no airframe are reported in <see cref="Skipped"/>.
/// </summary>
public sealed class CampaignRosterPlan
{
    /// <summary>The block name the roster gives the human player's aircraft.</summary>
    public const string PlayerBlock = "player";

    /// <summary>Activation radius, metres, that an awake <c>DEDG</c> raises every live member of
    /// the watched group to each tick (<c>FUN_00465850</c>, docs/formats/objectives.md's DEDG row).
    /// Stored squared there, as 8.1e7.</summary>
    public const float DedgActivationRangeM = 9000f;

    private CampaignRosterPlan()
    {
    }

    public IReadOnlyList<RosterSpawnPlan> Spawns { get; private set; } = Array.Empty<RosterSpawnPlan>();

    /// <summary>Blocks that plan to nothing, with the reason.</summary>
    public IReadOnlyList<(string Name, string Why)> Skipped { get; private set; } = Array.Empty<(string, string)>();

    /// <summary>Where a planned block really spawns: a world node of its name in the tree, else
    /// its authored coordinates and yaw. The node lets a mission that animates the aircraft into
    /// place agree with the roster. <c>CampaignDirector.BuildRoster</c> places through this, and
    /// <see cref="AircraftStarts"/> through <see cref="StartPosition"/>, which adds the path seat.</summary>
    public static (Vector3 Position, Vector3 Forward) PlacedPose(RosterSpawnPlan spawn,
        Func<string, IReadOnlyList<Node3D>>? findNodes) =>
        findNodes?.Invoke(spawn.Name) is { Count: > 0 } nodes && nodes[0].IsInsideTree()
            ? (nodes[0].GlobalPosition, -nodes[0].GlobalTransform.Basis.Z)
            : (spawn.Position, spawn.Forward);

    /// <summary>The start of every aircraft in play at mission start: the points a co-op
    /// <see cref="StartGrid"/> keeps its slots clear of. A deactivated block is left out, since an
    /// inert aircraft does not collide. Surface hulls are left out too: none starts within reach
    /// of a shipped line. <paramref name="wingmanNode"/> is the profile's bound wingman airframe,
    /// as <c>CampaignDirector.BuildRoster</c> passes it. Empty, with a warning, when the roster
    /// cannot be read.</summary>
    public static List<Vector3> AircraftStarts(ZrdrSet zrdr, ZrdrSet chapterZrdr, ZrdrSet missionZrdr,
        Func<string, IReadOnlyList<Node3D>>? findNodes, string? wingmanNode = null)
    {
        CampaignRosterPlan plan;
        try
        {
            plan = Build(AiSkills.LoadRoster(missionZrdr), VehicleDefs.Load(zrdr), AiNets.Load(chapterZrdr),
                wingmanNode);
        }
        catch (Exception e)
        {
            Log.Warn("core", $"campaign: cannot read the roster ({e.Message}): the grid keeps clear of no AI start");
            return new List<Vector3>();
        }
        var starts = new List<Vector3>();
        foreach (var spawn in plan.Spawns)
        {
            if (!spawn.Surface && !spawn.Inert)
            {
                starts.Add(StartPosition(spawn, findNodes));
            }
        }
        return starts;
    }

    /// <summary>Plans the roster. The block named <paramref name="wingmanName"/> flies
    /// <paramref name="wingmanNode"/>, the profile's wingman airframe, or its own def on null.
    /// The draw a multi-entry <c>netids</c> takes is <paramref name="netDraw"/>, given the count.
    /// The hand-over missions pass the player's airframe and paint as <paramref name="handover"/>,
    /// which <see cref="AirframeHandover.WingmanName"/> flies on its <c>w&lt;plane&gt;</c> def.
    /// </summary>
    public static CampaignRosterPlan Build(
        IReadOnlyList<(string Name, List<object?> Fields)> blocks,
        VehicleDefs defs,
        IReadOnlyList<AiNet> nets,
        string? wingmanNode = null,
        LoadoutChoice? wingmanFit = null,
        string wingmanName = CampaignDirector.WingmanName,
        Func<int, int>? netDraw = null,
        bool includeDisabled = false,
        FlyingAirframe? handover = null)
    {
        var spawns = new List<RosterSpawnPlan>();
        var skipped = new List<(string, string)>();
        foreach (var (name, fields) in blocks)
        {
            if (!includeDisabled && !AiSkills.RosterEnabled(fields))
            {
                skipped.Add((name, "enabled 0 generator template"));
                continue;
            }
            if (name.Equals(PlayerBlock, StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add((name, "the human player's own block"));
                continue;
            }
            if (defs.DefForBlock(name) is not { } def)
            {
                skipped.Add((name, "no vehicle def matches the block name"));
                continue;
            }
            if (AiSkills.RosterSpawnPose(fields) is not { } pose)
            {
                skipped.Add((name, "no spawn position authored"));
                continue;
            }

            // The airframe: the profile's plane for the named wingman when the cabin bound one,
            // the block's own def otherwise. Either way the AI def must derive from the airframe's
            // base def or PlaneStats cannot resolve it, and the plain base def flies instead.
            string? planeNode = null;
            string? baseDef = null;
            bool boundWingman = false;
            bool handedOver = false;
            if (wingmanNode != null && name.Equals(wingmanName, StringComparison.OrdinalIgnoreCase))
            {
                boundWingman = true;
                planeNode = wingmanNode;
                baseDef = defs.BaseDefForPlayerNode(wingmanNode);
            }
            // The hand-over block flies the player's own aeroplane from mission start, because the
            // swap is about to give it that aeroplane. The original decides the same thing at the
            // same point (docs/formats/anim-definitions/cutscenes.md, step 5).
            else if (handover is { } handed
                     && name.Equals(AirframeHandover.WingmanName, StringComparison.OrdinalIgnoreCase))
            {
                handedOver = true;
                planeNode = handed.PlaneNode;
                baseDef = defs.BaseDefForPlayerNode(handed.PlaneNode);
            }
            string mode = defs.ModeOf(def) ?? VehicleDefs.JetMode;
            bool surface = false;
            if (planeNode == null || baseDef == null)
            {
                if (defs.AirframeFor(def) is { } airframe)
                {
                    (planeNode, baseDef) = airframe;
                }
                else if (mode.Equals(VehicleDefs.ShipMode, StringComparison.OrdinalIgnoreCase))
                {
                    // A hull, not an aeroplane: the model is the def's own library root and
                    // nothing here derives from a player airframe.
                    surface = true;
                    planeNode = def;
                    baseDef = def;
                }
                else
                {
                    skipped.Add((name, $"'{def}' ({mode}) has no player airframe"));
                    continue;
                }
            }
            // The block's own def decides the mode; the AI def carries stats and livery. ⚠ Key the
            // w<plane> twin on the bound wingman and hand-over blocks, never an airframe, as the
            // original does. Any other block no variant of its airframe flies the plain base def.
            string? aiDef = surface ? null
                : defs.DerivesFrom(def, baseDef) ? def
                : (boundWingman || handedOver) && defs.Has("w" + baseDef) && defs.DerivesFrom("w" + baseDef, baseDef)
                    ? "w" + baseDef
                    : null;

            var netIds = AiSkills.RosterNetIds(fields);
            AiNet? net = null;
            int? missingNet = null;
            if (netIds.Count > 0)
            {
                int pick = netIds.Count == 1 ? 0 : (netDraw?.Invoke(netIds.Count) ?? 0) % netIds.Count;
                net = AiNets.ById(nets, netIds[pick]);
                if (net is null or { Nodes.Count: 0 })
                {
                    missingNet = netIds[pick];
                    net = null;
                }
            }
            // The decoded fork: a netless wingman escorts; ANY authored net demotes it to a jet
            // that walks the graph, so a block never carries both.
            bool escorts = netIds.Count == 0
                && mode.Equals(VehicleDefs.WingmanMode, StringComparison.OrdinalIgnoreCase);
            if (netIds.Count == 0 && !escorts && AiSkills.RosterEnabled(fields))
            {
                // Built dead in the original (docs/org/aiPilot.md): the dead byte is set before net
                // assignment, and only a resolved net or the wingman mode clears it. A generator
                // template is not gated, since its launch flies the generator's own net.
                skipped.Add((name, $"'{def}' ({mode}) authors no net and is no wingman: the original builds it dead"));
                continue;
            }

            spawns.Add(new RosterSpawnPlan
            {
                Name = name,
                Def = def,
                PlaneNode = planeNode,
                Surface = surface,
                AiDef = aiDef,
                Mode = mode,
                Position = pose.Position,
                YawDeg = pose.YawDeg,
                Team = AiSkills.RosterTeam(fields),
                Group = AiSkills.RosterGroup(fields),
                Inert = AiSkills.RosterDeactivated(fields),
                Net = net,
                MissingNetId = missingNet,
                Escorts = escorts,
                LeaderName = AiSkills.RosterPrimaryTarget(fields),
                Volumes = (net?.Volumes ?? AiVolumeSet.None).Overlaid(AiVolumeSet.FromRosterSlots(fields)),
                Skills = AiSkills.RosterSkills(fields),
                SignatureMask = AiSkills.RosterSignatureMask(fields),
                Biases = AiSkills.RosterRatingBiases(fields),
                AccentId = AiSkills.RosterAccentId(fields),
                Nitro = AiSkills.RosterNitro(fields),
                Ace = AiSkills.RosterAce(fields),
                Bait = AiSkills.RosterBait(fields),
                InitHealth = AiSkills.RosterInitHealth(fields),
                Armor = AiSkills.RosterArmor(fields),
                TaxiPath = AiSkills.RosterTaxiPath(fields),
                PrefEngageAlt = AiSkills.RosterPrefEngageAlt(fields),
                Title = AiSkills.RosterTitle(fields),
                ObjectiveTarget = AiSkills.RosterObjectiveTarget(fields),
                HelpLabel = AiSkills.RosterHelpLabel(fields),
                CategoryLabel = AiSkills.RosterCategoryLabel(fields),
                // ⚠ Key the fit on the block, never the airframe. It outranks an AI def's weapons, so
                // an enemy on the wingman's airframe would fly the player's pick.
                Fit = boundWingman ? wingmanFit : null,
                Scheme = handover is { } paint
                         && name.Equals(AirframeHandover.WingmanName, StringComparison.OrdinalIgnoreCase)
                    ? paint.Scheme
                    : null,
            });
        }
        return new CampaignRosterPlan { Spawns = spawns, Skipped = skipped };
    }

    /// <summary>Plans one authored-disabled generator parameter block. Enabled roster members are
    /// rejected here because they belong to the initial mission roster instead.</summary>
    public static RosterSpawnPlan? BuildGeneratorTemplate(string name, List<object?> fields,
        VehicleDefs defs, IReadOnlyList<AiNet> nets)
    {
        if (AiSkills.RosterEnabled(fields))
            return null;
        var plan = Build(new[] { (name, fields) }, defs, nets, includeDisabled: true);
        return plan.Spawns.Count == 1 ? plan.Spawns[0] : null;
    }

    /// <summary>Writes a plan's volumes onto a spawned pilot's range gates: each authored
    /// radius over the def's, then the activation radius floored to
    /// <paramref name="minAiActiveDist"/> (docs/org/aiPilot.md "No activation volume is smaller
    /// than min_ai_active_dist"). The altitude bands have no consumer yet and are not applied.
    /// A null machine is a pilot the spawner armed nothing on.</summary>
    public static void ApplyVolumes(AiModeMachine? machine, AiVolumeSet volumes, float minAiActiveDist)
    {
        if (machine == null)
            return;
        if (volumes.Activation.Radius != 0f)
            machine.ActivationRange = volumes.Activation.Radius;
        if (volumes.Attack.Radius != 0f)
            machine.AttackRange = volumes.Attack.Radius;
        if (volumes.Return.Radius != 0f)
            machine.ReturnRange = volumes.Return.Radius;
        machine.ActivationRange = Mathf.Max(machine.ActivationRange, minAiActiveDist);
    }

    /// <summary>What an awake <c>DEDG</c> does to one live member of the group it watches: the
    /// activation radius is raised to <see cref="DedgActivationRangeM"/> and never lowered, so a
    /// watched member keeps engaging instead of dropping back to patrol out at the 2,000 m floor.
    /// The altitude bands the same write widens have no consumer, as in
    /// <see cref="ApplyVolumes"/>.</summary>
    public static void WidenForDedg(AiModeMachine? machine)
    {
        if (machine == null)
            return;
        machine.ActivationRange = Mathf.Max(machine.ActivationRange, DedgActivationRangeM);
    }

    /// <summary>The spawn record a planned block launches as. Its rating slots arm the gunner, an
    /// unset one flying the def's, and its objective-marker slots ride onto the aeroplane. Its livery
    /// is what <see cref="RosterSpawnPlan.AiDef"/>, else <see cref="RosterSpawnPlan.LiveryDef"/>,
    /// authors, whatever <c>ShippedSkins</c> says. ⚠ Leave <paramref name="nodeName"/> unset
    /// outside a generator launch: <c>primary_target</c> and <c>rating_biases</c> are authored
    /// against the block's own name. ⚠ Refuses a Surface plan: a hull has no airframe.</summary>
    public static AiSpawn SpawnFor(RosterSpawnPlan plan, Vector3 pos, Vector3 lookAt, AiPilot pilot,
        string? nodeName = null) =>
        plan.Surface
            ? throw new ArgumentException($"'{plan.Name}' is a surface vehicle, not an aircraft", nameof(plan))
            : new(plan.PlaneNode, pos, lookAt, pilot, Scheme: plan.Scheme, Team: plan.Team,
            Inert: plan.Inert, ShippedSkins: plan.Team != AimAssist.PlayerTeam,
            AiDef: plan.AiDef, LiveryDef: plan.LiveryDef, Fit: plan.Fit,
            Nitro: plan.Nitro, RosterSkills: plan.Skills, NodeName: nodeName ?? plan.Name,
            PilotName: plan.Title, InitHealth: plan.InitHealth, Armor: plan.Armor, Ace: plan.Ace, Bait: plan.Bait,
            ObjectiveMarker: plan.ObjectiveTarget,
            ObjectiveTypeLabel: plan.CategoryLabel, ObjectiveCategory: plan.HelpLabel, Build: plan.Build);

    /// <summary>The generator parameter blocks of one mission, keyed by the
    /// <c>vehicle.params</c> label a generator names. Mission data, so a launch resolves its block
    /// whether or not a campaign profile is flying: without this the generated aircraft falls back
    /// to a CLI airframe and carries none of the block's fields.</summary>
    public static Dictionary<string, RosterSpawnPlan> GeneratorTemplates(
        ZrdrSet missionZrdr, VehicleDefs defs, IReadOnlyList<AiNet> nets)
    {
        var templates = new Dictionary<string, RosterSpawnPlan>(StringComparer.OrdinalIgnoreCase);
        foreach (var (parameter, name, fields) in AiSkills.LoadGeneratorRoster(missionZrdr))
        {
            if (BuildGeneratorTemplate(name, fields, defs, nets) is { } plan)
            {
                templates[parameter] = plan;
            }
        }
        return templates;
    }

    /// <summary>What a generator launch builds from its <c>vehicle.params</c> label: the block
    /// the label names (a surface vehicle when that block is a hull), the CLI airframe when no
    /// label is authored, or nothing when the label names no block. ⚠ The caller counts an empty launch rather than replacing it: the decoded
    /// launch reports one with nothing built (docs/formats/mission-entities/enemy-generators.md,
    /// "shipped typo"; C1/M04's <c>Eairg32_params</c>, and the data stays as shipped).</summary>
    public static GeneratorLaunch ResolveGeneratorLaunch(
        IReadOnlyDictionary<string, RosterSpawnPlan> templates, string? parameter,
        out RosterSpawnPlan? plan)
    {
        ArgumentNullException.ThrowIfNull(templates);
        plan = null;
        if (parameter == null)
            return GeneratorLaunch.Airframe;
        if (!templates.TryGetValue(parameter, out plan))
            return GeneratorLaunch.Empty;
        return plan.Surface ? GeneratorLaunch.Surface : GeneratorLaunch.Template;
    }

    /// <summary>Writes the plan's remaining pilot slots onto a spawned pilot: the volumes
    /// (slots 8 to 19) under the <paramref name="minAiActiveDist"/> floor, the signature
    /// maneuvers (slot 32), the gunner's rating biases (slot 33) and its assignment (slot 6).
    /// Called after the spawn, because the assembler is what arms the machine and the gunner.
    /// ⚠ An escorting block's <c>primary_target</c> names its leader rather than a target, so the
    /// gunner keeps its own ranking there and the caller's leader pass wires the escort.</summary>
    public static void ApplyPlan(AiPilot pilot, RosterSpawnPlan plan, float minAiActiveDist)
    {
        ArgumentNullException.ThrowIfNull(pilot);
        ArgumentNullException.ThrowIfNull(plan);
        if (pilot.Machine is { } machine)
        {
            ApplyVolumes(machine, plan.Volumes, minAiActiveDist);
            if (plan.SignatureMask != 0)
            {
                machine.SignatureManeuvers = Maneuvers.SignatureNames(plan.SignatureMask);
            }
        }
        if (pilot.Gunner is { } gunner)
        {
            if (plan.Biases.Count > 0)
            {
                gunner.RatingBiases = plan.Biases;
            }
            if (!plan.Escorts)
            {
                gunner.PrimaryTargetName = plan.LeaderName;
            }
        }
    }

    /// <summary>The formation leader a plan's <see cref="RosterSpawnPlan.LeaderName"/> names,
    /// out of the spawned rigs: the literal <c>player</c> is the first human, anything else a
    /// spawned block by name. Null when unset or not spawned (a dead leader is the pilot's own
    /// fallback, not this lookup's).</summary>
    public static TRig? ResolveLeader<TRig>(string? leaderName,
        IReadOnlyDictionary<string, TRig> rigsByName, TRig? player)
        where TRig : class
    {
        if (leaderName == null)
            return null;
        if (leaderName.Equals(PlayerBlock, StringComparison.OrdinalIgnoreCase))
            return player;
        return rigsByName.TryGetValue(leaderName, out var rig) ? rig : null;
    }

    // Where a planned aircraft stands once the roster is built. A taxi path the world carries seats it
    // on the path's first waypoint, its ride height left out. Otherwise it stands at PlacedPose.
    private static Vector3 StartPosition(RosterSpawnPlan spawn, Func<string, IReadOnlyList<Node3D>>? findNodes) =>
        spawn.TaxiPath is { } taxi && findNodes != null
        && findNodes(taxi + ScriptedPath.RootSuffix) is { Count: > 0 } roots && roots[0].IsInsideTree()
        && ScriptedPath.Resolve(taxi, findNodes) is { } path
            ? path.Waypoints[0]
            : PlacedPose(spawn, findNodes).Position;
}
