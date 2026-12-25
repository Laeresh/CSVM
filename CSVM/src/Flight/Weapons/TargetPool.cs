using System.Collections.Generic;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The player's classed candidate pool: everything selectable right now, split into the
/// original's three cycles. Rebuilt from scratch on every <see cref="Rebuild"/> call, which is the
/// original's own contract, so a runtime spawn appears and a death disappears with no extra
/// plumbing. It reads an <see cref="AimCandidateSet"/> rather than growing a parallel structure:
/// the assist's four typed lists ARE the original's four pools and their collectors are already
/// written, so what this adds is the class split and <see cref="TargetRef"/>'s identity.
/// ⚠ Ordering does not belong here. The cycle order needs the selecting plane's own basis, which a
/// pool has no business holding; it is <see cref="TargetSelection"/>'s.</summary>
public sealed class TargetPool
{
    private readonly List<TargetRef> _enemy = new();
    private readonly List<TargetRef> _ally = new();
    private readonly List<TargetRef> _nonAircraft = new();

    /// <summary>The Enemy/Objective cycle: a different, non-zero team, plus every objective.</summary>
    public IReadOnlyList<TargetRef> Enemy => _enemy;

    /// <summary>The Ally cycle: the same team, or either side unaffiliated.</summary>
    public IReadOnlyList<TargetRef> Ally => _ally;

    /// <summary>The Non-Aircraft cycle: the structures the mission's own <c>targets.zrd</c> flags
    /// <c>other_target</c>, plus the zeppelin sub-parts while a <c>LOCK_ON</c> torpedo is the
    /// selected ordnance. Never a gun emplacement.</summary>
    public IReadOnlyList<TargetRef> NonAircraft => _nonAircraft;

    /// <summary>Everything selectable, across all three cycles.</summary>
    public int Count => _enemy.Count + _ally.Count + _nonAircraft.Count;

    /// <summary>One cycle by name, so a caller stepping "the current class" needs no switch of its
    /// own.</summary>
    public IReadOnlyList<TargetRef> Of(TargetClass cls) => cls switch
    {
        TargetClass.Enemy => _enemy,
        TargetClass.Ally => _ally,
        _ => _nonAircraft,
    };

    public void Clear()
    {
        _enemy.Clear();
        _ally.Clear();
        _nonAircraft.Clear();
    }

    /// <summary>Rebuilds all three cycles through <see cref="TargetRef.Classify"/>, dropping
    /// <paramref name="self"/> by reference. The mission's SITES reach it through
    /// <paramref name="objectives"/> under their own record's flag, and <paramref name="subParts"/>
    /// only while <paramref name="selectedWeapon"/> carries <c>LOCK_ON</c>. ⚠ Never walk
    /// <see cref="AimCandidateSet.Structures"/> or its turret list: every crate and gun would land
    /// on a cycle. ⚠ <paramref name="ownTeam"/> is the <c>FlightController.Team</c> FIELD.</summary>
    public void Rebuild(AimCandidateSet scan, IReadOnlyList<AimCandidate>? subParts, int ownTeam,
        object? self, IReadOnlyList<AimCandidate>? objectives = null,
        WeaponDef? selectedWeapon = null)
    {
        Clear();
        foreach (var c in scan.Vehicles)
        {
            Offer(c, AimTargetKind.Vehicle, ownTeam, self);
        }

        // The fourth pool. Its collector lists every round the engine wraps, fused or TARGETABLE;
        // only a TARGETABLE one carries a source, so the admission byte is what admits it here.
        foreach (var c in scan.Ordnance)
        {
            Offer(c, AimTargetKind.Ordnance, ownTeam, self);
        }

        if (subParts != null && PartsSelectable(selectedWeapon))
        {
            foreach (var c in subParts)
            {
                Offer(c, AimTargetKind.Structure, ownTeam, self);
            }
        }

        if (objectives == null)
        {
            return;
        }

        foreach (var c in objectives)
        {
            // The mission's own record decides the cycle, not the channel: a targets.zrd entry is
            // flagged `objective` (+0x4d, the Enemy cycle) or `other_target` (+0x4c, the
            // Non-Aircraft one). A Danger Zone arrives here with neither and is an objective.
            Offer(c, AimTargetKind.Structure, ownTeam, self,
                objectiveTarget: c.Source is not ObjectiveSite site || site.Objective);
            if (c.Source is ObjectiveSite { AlsoObjective: true })
            {
                // The same site on the Enemy cycle too, so either key reaches it.
                Offer(c, AimTargetKind.Structure, ownTeam, self, objectiveTarget: true);
            }
        }
    }

    /// <summary>Files one already-built ref under its own class. Public so a caller with a source
    /// this pool does not know about can still contribute one.</summary>
    public void Add(in TargetRef target)
    {
        switch (target.Class)
        {
            case TargetClass.Enemy:
                _enemy.Add(target);
                break;
            case TargetClass.Ally:
                _ally.Add(target);
                break;
            default:
                _nonAircraft.Add(target);
                break;
        }
    }

    /// <summary>The IDENTITY name for a source: the plain node/label name. What <c>--target=</c>
    /// matches and what the breadcrumbs print, see <see cref="TargetRef.DisplayName"/> for what the
    /// marker prints instead. Internal rather than private: <c>GunnerAcquisition</c>
    /// matches every candidate's <c>rating_biases</c> name against this same identity. That holds
    /// for hull, turret and structure alike, with no second name-of-source switch.</summary>
    internal static string NameOf(object? source) => source switch
    {
        FlightController fc => fc.NodeName,
        SurfaceVehicle hull => hull.Name,
        ObjectiveSite site => site.Node,
        StuntZone zone => zone.DzName,
        TurretController t => t.Label,
        ProjectilePool.Flyout f => f.Name,
        DestructibleRegistry.Instance inst =>
            GodotObject.IsInstanceValid(inst.Anchor) ? AnchorNameOf(inst) : inst.Def.Name,
        _ => "",
    };

    /// <summary>The name line an aircraft's marker prints for a pane on <paramref name="ownTeam"/>.
    /// A mode's tag (a flag carrier's) wins while it stands, read by that pane's side. Under it a
    /// network seat reads by its callsign. Under that is the airframe's common name (plane type
    /// alone, decision 10), never the node name the selection is held by. Null with no airframe
    /// bound. The race's pilot labels print the same line.</summary>
    internal static string? AircraftDisplayName(FlightController? plane, int ownTeam) =>
        plane?.MarkerName?.Invoke(ownTeam) ?? plane?.PilotName
        ?? (plane?.Stats is { } stats ? PlaneRoster.PlaneDisplayName(stats) : null);

    /// <summary>Every name a candidate ALSO answers to, nearest first, appended to
    /// <paramref name="into"/>: a zeppelin zone's owning airship, then each node above the pool's
    /// anchor in the world tree. Nothing is appended for a whole thing in its own right.
    /// ⚠ The tree half is a docked mission structure's only reach: its engines and guns are pools
    /// named for themselves and no owner is fanned onto them, so the airship's own node name
    /// appears nowhere but above them (docs/org/aiPilot.md).</summary>
    internal static void CollectOwners(object? source, List<string> into)
    {
        if (source is not DestructibleRegistry.Instance inst)
        {
            return;
        }

        if (inst.Owner is { Length: > 0 } owner)
        {
            into.Add(owner);
        }

        if (!GodotObject.IsInstanceValid(inst.Anchor))
        {
            return;
        }

        into.AddRange(OwnerTreeOf(inst));
    }

    /// <summary>Whether a turret candidate stands in the world rather than being carried by an
    /// aircraft. An emplacement is the one with a placement <see cref="TurretController.Site"/>.
    /// The AI's ranked pool takes only emplacements: a carried gunner's host is already ranked in
    /// its own right, and offering both would put two entries on one silhouette. Lives here rather
    /// than on the AI's own path so the carried/emplacement split is written once; the PLAYER's
    /// cycle asks nothing of it, since no turret reaches that cycle at all.</summary>
    internal static bool IsEmplacement(object? source) =>
        source is TurretController { Site: not null };

    /// <summary>A standing target's current geometry and liveness, off its source type: aircraft, hull,
    /// turret, destructible, the player's <see cref="ObjectiveSite"/>, or a <c>TARGETABLE</c> round's
    /// <see cref="ProjectilePool.Flyout"/>. No non-aircraft source carries a facing axis, so
    /// forward comes back zero. That collapses the aspect test and the lead offset to "aim at the
    /// position". A pool's velocity is its own centre's, so a zeppelin's part far out on a turning
    /// hull is led along its own track.</summary>
    internal static bool TryTargetGeometry(object? target, out Vector3 position, out Vector3 velocity,
        out Vector3 forward, out bool live)
    {
        switch (target)
        {
            case FlightController fc:
                position = fc.WorldPosition;
                velocity = fc.WorldVelocity;
                forward = fc.NoseDirection;
                // A round in flight holds its target across frames, so the node can be gone by now.
                live = fc.InPlay && GodotObject.IsInstanceValid(fc) && fc.IsInsideTree();
                return true;
            case SurfaceVehicle hull:
                // A hull that has not been woken is present but not live, as an inert pilot is. It is
                // not a target until its WAKEUP_ENEMIES clause runs.
                live = !hull.Inert && !hull.IsDestroyed && GodotObject.IsInstanceValid(hull.Body)
                    && hull.Body.IsInsideTree();
                position = live ? hull.Centre : Vector3.Zero;
                velocity = hull.Velocity;
                forward = Vector3.Zero;
                return true;
            case TurretController t:
                position = t.Centre;
                velocity = t.PlatformVelocity;
                forward = Vector3.Zero;
                live = t.Alive;
                return true;
            case DestructibleRegistry.Instance inst:
                live = inst.Status != DestructibleRegistry.State.Destroyed
                    && GodotObject.IsInstanceValid(inst.Anchor) && inst.Anchor.IsInsideTree();
                position = live ? inst.Centre : Vector3.Zero;
                velocity = inst.Velocity;
                forward = Vector3.Zero;
                return true;
            case ObjectiveSite site:
                live = site.Pool?.Status != DestructibleRegistry.State.Destroyed;
                position = site.Position;
                velocity = site.Pool?.Velocity ?? Vector3.Zero;
                forward = Vector3.Zero;
                return true;
            case ProjectilePool.Flyout round:
                live = round.Live;
                position = round.Position;
                velocity = round.Velocity;
                forward = Vector3.Zero;
                return true;
            // A StuntZone ends here on purpose. The next race gate selects itself, and a rocket fired through it would burst there.
            default:
                position = velocity = forward = Vector3.Zero;
                live = false;
                return false;
        }
    }

    /// <summary>The node a judged hit on <paramref name="target"/> lands on: an aircraft's hull, a surface
    /// vehicle's root, an emplacement's site, a structure's damage node. Null for any other source and for
    /// one already freed.</summary>
    internal static Node? BodyOf(object? target)
    {
        Node? node = target switch
        {
            FlightController fc when GodotObject.IsInstanceValid(fc) => fc.Body,
            SurfaceVehicle hull => hull.Body,
            TurretController gun => gun.Site,
            DestructibleRegistry.Instance pool => pool.DamageNode,
            _ => null,
        };
        return GodotObject.IsInstanceValid(node) ? node : null;
    }

    /// <summary>Where a target source is DRAWN this frame, as opposed to where the gun solves to. An
    /// aircraft's node sits on its render pose, interpolated between sim steps as the chase camera
    /// follows. A marker projected from the physics pose stalls between ticks and jumps on each.
    /// Turret and structure positions are node positions already. False on a freed, out-of-tree or
    /// unknown source, where the caller keeps its physics snapshot.</summary>
    internal static bool TryRenderPosition(object? source, out Vector3 position)
    {
        switch (source)
        {
            case FlightController fc when GodotObject.IsInstanceValid(fc) && fc.IsInsideTree():
                position = fc.GlobalPosition;
                return true;
            case TurretController t:
                position = t.Centre;
                return true;
            case DestructibleRegistry.Instance inst when GodotObject.IsInstanceValid(inst.Anchor)
                && inst.Anchor.IsInsideTree():
                position = inst.Centre;
                return true;
            default:
                position = Vector3.Zero;
                return false;
        }
    }

    /// <summary>How a standing target is named in a log line and in the F15 overlay's roll-call:
    /// "P{n}" for an aircraft slot, <see cref="NameOf"/> for anything else. One rule for both, since
    /// the two get read side by side when a run is being explained.</summary>
    internal static string TargetLabel(object? source) =>
        source is FlightController fc ? $"P{fc.PlayerIndex + 1}" : NameOf(source);

    // The torpedo gate on the zeppelin sub-part channel. No shipped mission table flags a gasbag,
    // an engine or a cannon, so those parts stand in for a flag nothing authors, and the stand-in
    // is offered only for the capability it exists for: aiming a LOCK_ON torpedo at an airship.
    // Under any other selected ordnance the cycle is the original's flagged list alone
    // (docs/org/targeting.md). ⚠ Read the SELECTED weapon, never the fired one: a torpedo steers
    // to the selection, so a part must be pickable before the launch.
    private static bool PartsSelectable(WeaponDef? selectedWeapon) =>
        selectedWeapon != null && ProjectilePool.CarriesLockOn(selectedWeapon);

    // The gamez tree, by the node's ORIGINAL name: Godot sanitizes and de-duplicates Name, and an
    // authored pattern names the node the mission data named. ⚠ Held on the instance rather than
    // walked per ask: every AI shooter asks every ranked structure candidate for this chain on
    // every physics tick, and each ancestor's name comes back out of Godot as a fresh string and a
    // fresh finalizable StringName wrapper, which is the rate the collector's pause follows
    // (docs/verification.md PERF-20). The walk repeats only when the anchor's own parent changes.
    private static List<string> OwnerTreeOf(DestructibleRegistry.Instance inst)
    {
        var parent = inst.Anchor.GetParent();
        ulong parentId = parent != null ? parent.GetInstanceId() : 0UL;
        if (inst.CachedOwnerTree is { } cached && inst.CachedOwnerTreeParent == parentId)
        {
            return cached;
        }

        var names = new List<string>();
        for (var n = parent; n is Node3D up; n = n.GetParent())
        {
            names.Add(AnimRuntime.NameOf(up));
        }

        inst.CachedOwnerTree = names;
        inst.CachedOwnerTreeParent = parentId;
        return names;
    }

    // ⚠ Held on the instance rather than read per ask, for OwnerTreeOf's reason. The AI ranking asks
    // for every structure candidate's name on every physics tick. Each Godot read is a fresh string
    // plus a finalizable StringName (docs/verification.md PERF-20).
    private static string AnchorNameOf(DestructibleRegistry.Instance inst)
    {
        var parent = inst.Anchor.GetParent();
        ulong parentId = parent != null ? parent.GetInstanceId() : 0UL;
        if (inst.CachedAnchorName is { } cached && inst.CachedAnchorNameParent == parentId)
        {
            return cached;
        }

        string name = inst.Anchor.Name;
        inst.CachedAnchorName = name;
        inst.CachedAnchorNameParent = parentId;
        return name;
    }

    private static string? NullIfEmpty(string s) => s.Length > 0 ? s : null;

    /// <summary>Wraps one classed candidate as a <see cref="TargetRef"/>. The KIND picks the shape
    /// (which is why an unrecognised source still lands in the right cycle with an empty name rather
    /// than vanishing); the source supplies only the strings and the health figures. This is the one
    /// place in the targeting path that reads a concrete source type at all.</summary>
    private static TargetRef Describe(AimCandidate c, AimTargetKind kind, TargetClass cls,
        bool objective, int ownTeam)
    {
        string name = NameOf(c.Source);
        switch (kind)
        {
            case AimTargetKind.Vehicle when c.Source is SurfaceVehicle hull:
                // The hull's block slot 20, else its def's own title, resolved at spawn (docs/org/
                // targeting.md). Never the airframe-style fallback the aeroplane arm takes below.
                return TargetRef.ForHull(c, cls, name, hull.MarkerName, objective: objective);
            case AimTargetKind.Vehicle:
                var plane = c.Source as FlightController;
                var dmg = plane?.Damage;
                return TargetRef.ForAircraft(c, cls, name, AircraftDisplayName(plane, ownTeam),
                    dmg == null ? null : TargetRef.Fraction(dmg.WholeHealth, dmg.WholeHealthMax),
                    dmg == null ? null : TargetRef.Fraction(dmg.WholeArmor, dmg.WholeArmorMax),
                    objective, plane?.ObjectiveTypeLabel, plane?.ObjectiveCategory,
                    plane?.ObjectiveCategoryId ?? CategoryId.None);
            case AimTargetKind.Turret:
                // No health figure exists for an emplacement: the retail loaders read no HEALTH key
                // and its aliveness is its healthy node's visibility.
                return TargetRef.ForTurret(c, cls, name);
            case AimTargetKind.Ordnance:
                var round = c.Source as ProjectilePool.Flyout;
                // The marker prints the weapon's own DESC. The original hard-codes message 0x2f6a
                // there (MSG_WEAP_AERIAL_TORPEDO) for every wrapper it builds, which is the same
                // string on the one entry that can reach this, and honest on any other.
                return TargetRef.ForOrdnance(c, cls, name, round?.Weapon.DisplayName,
                    round == null ? null : TargetRef.Fraction(round.Health, round.HealthMax));
            default:
                // A flagged site is scenery the MISSION named, so its two label lines and its own
                // name come off the target table rather than off a health model it has none of.
                if (c.Source is ObjectiveSite site)
                {
                    return TargetRef.ForStructure(c, cls, name, site.TypeLabel,
                        site.CategoryFor(ownTeam), objective, displayName: site.DisplayName,
                        categoryId: site.CategoryIdFor(ownTeam));
                }

                // A Danger Zone reads its targets.zrd triple in the objective's blue, as the original's
                // stunt marker does. A course's sequence entry has no label pair, so line 1 stays blank.
                if (c.Source is StuntZone zone)
                {
                    return TargetRef.ForStructure(c, cls, name, NullIfEmpty(zone.Category), NullIfEmpty(zone.Help),
                        objective: true,
                        displayName: zone.Description.Length > 0 ? zone.Description : zone.DzName);
                }

                var inst = c.Source as DestructibleRegistry.Instance;
                return TargetRef.ForStructure(c, cls, name,
                    health: inst == null ? null : TargetRef.Fraction(inst.Health, inst.MaxHealth));
        }
    }

    private void Offer(AimCandidate c, AimTargetKind kind, int ownTeam, object? self,
        bool objectiveTarget = false)
    {
        if (c.Source == null || ReferenceEquals(c.Source, self))
        {
            return;
        }

        // Another race pilot is never a target, so no cycle, --target= or spyglass reaches it. Its
        // label is TargetHud.RaceMarks' instead. An AI aircraft in a race session stays selectable.
        if (c.Source is FlightController { Modes.Racing: true, IsHumanPiloted: true })
        {
            return;
        }

        // The admission byte, read explicitly rather than inferred from a non-null source: a round
        // wrapped only because it is fused is on the same list and must not become selectable.
        if (kind == AimTargetKind.Ordnance
            && c.Source is not ProjectilePool.Flyout { Targetable: true, Live: true })
        {
            return;
        }

        // An aeroplane whose own roster block authors the flag is the mission's marker: one
        // candidate, ranked Objective ahead of every Enemy Target, rather than a synthetic site
        // beside the aeroplane it stands on (docs/org/targeting.md).
        bool objective = objectiveTarget
            || (kind == AimTargetKind.Vehicle && c.Source is FlightController { ObjectiveTarget: true });

        // ⚠ Plumb objectiveTarget, never fake it through otherTarget: that lands an objective site
        // on the Non-Aircraft cycle instead of the Enemy one. A zeppelin sub-part stands in for a
        // flag nothing authors for it; a gun gets no such stand-in (docs/org/targeting.md).
        bool otherTarget = !objective && kind == AimTargetKind.Structure;
        if (TargetRef.Classify(kind, c.Live, c.Team, ownTeam, otherTarget, objective)
            is not { } cls)
        {
            return;
        }

        Add(Describe(c, kind, cls, objective, ownTeam));
    }
}
