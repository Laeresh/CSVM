using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Anim;

/// <summary>One runtime's <c>IF</c> and <c>ELSEIF</c> conditions: the verdict on each kind, the
/// <c>NODE_UNDERCOVER</c> probe and the census of the verdicts. What a caller configures stays on the runtime: <see
/// cref="AnimRuntime.ContactMask"/>, <see cref="AnimRuntime.FirstPersonView"/>, <see cref="AnimRuntime.QualityLod"/>.
/// The range gates and the node resolution stay there too, and this asks for them. Decode:
/// docs/formats/anim-definitions.md.</summary>
internal sealed class AnimConditions
{
    private readonly AnimRuntime _rt;

    private readonly DestructibleRegistry _registry;

    private readonly Func<string, AnimDefinition, Node3D?, Node3D?> _resolve;

    private readonly Func<AnimDefinition, Node3D?, Node3D?> _inputNodeOf;

    private readonly Func<AnimDefinition, Node3D, float, bool> _playerInRange;

    private readonly Func<Vector3> _playerPos;

    // ---- IF/ELSEIF conditions ----
    // Per condition kind: how often it evaluated true / false. Reported after the bootstrap
    // passes, which is the headless proof that (say) the refinery's AnimationLod branch is
    // now TAKEN rather than skipped.
    private readonly Dictionary<string, (int True, int False)> _conditions = new(StringComparer.Ordinal);

    private readonly Dictionary<(string Kind, Node3D? Anchor), bool> _condLast = new();

    // Per host: the collider RIDs a NODE_UNDERCOVER probe from inside that host ignores. Keyed by instance id rather
    // than by the node. A freed host is then never dereferenced as a dictionary key long after its subtree is gone.
    private readonly Dictionary<ulong, Godot.Collections.Array<Rid>> _undercoverExclude = new();

    public AnimConditions(AnimRuntime rt, DestructibleRegistry registry,
        Func<string, AnimDefinition, Node3D?, Node3D?> resolve, Func<AnimDefinition, Node3D?, Node3D?> inputNodeOf,
        Func<AnimDefinition, Node3D, float, bool> playerInRange, Func<Vector3> playerPos)
    {
        _rt = rt;
        _registry = registry;
        _resolve = resolve;
        _inputNodeOf = inputNodeOf;
        _playerInRange = playerInRange;
        _playerPos = playerPos;
    }

    // Evaluates one IF/ELSEIF condition; every kind the data uses is answerable, and semantics per
    // kind are in docs/formats/anim-definitions.md.
    // ⚠ Two units bite: compiled PlayerRange is metres SQUARED, and compiled AnimHealth is a
    // "damaged down to" threshold, so an undamaged object fails it.
    // ⚠ An unparseable or unknown condition returns false. Skipping a branch is the safe
    // direction; a branch that should not have run poses objects wrongly.
    public bool Evaluate(AnimData? condition, AnimDefinition def, Node3D? anchor)
    {
        if (condition?.Union() is not { } union)
        {
            Count("<absent>", false);
            return false;
        }
        var (kind, value) = union;
        var obj = value is Dictionary<string, object?> fields ? new AnimData(fields) : null;
        float num = AnimData.AsNum(value) ?? 0f;
        bool result = kind switch
        {
            // The exe's roll is inclusive (`draw <= threshold`). NextDouble() is [0,1), so <= matches it exactly. A
            // strict < would exclude the num==0 case's draw==0.0.
            "RandomWeight" => _rt._rng.NextDouble() <= num,
            "AnimationLod" => _rt.QualityLod >= (int)num,
            // The 4-byte value slot is unused for these two. The reader form takes no argument (`IF HW_RENDER`) and
            // every compiled instance stores 0. So the condition is the runtime flag itself.
            "HwRender" => true,
            "PlayerFirstPerson" => _rt.FirstPersonView?.Invoke() ?? false,
            "PlayerRange" => anchor != null && _playerInRange(def, anchor, num),
            // ANIM_HEALTH gates damage effects: "if this object has been worn down to N".
            // Read against the LIVE per-instance HP, not the def's authored value, so a
            // tower damaged to 30 smokes while its undamaged siblings do not.
            "AnimHealth" => HealthOf(def, anchor) <= num,
            "AnimHealthRange" => obj != null
                                 && HealthOf(def, anchor) >= (obj.Num("min") ?? 0f)
                                 && HealthOf(def, anchor) <= (obj.Num("max") ?? 0f),
            "NodeActive" => NodeOf(value, def, anchor) is { } n && n.Visible,
            "NodeBelowAlt" => obj != null
                              && NodeOf(obj.Get("node_index") ?? obj.Get("node"), def, anchor)
                                 is { } n2
                              && AnimRuntime.WorldPos(n2).Y < (obj.Num("altitude") ?? 0f),
            // NODE_UNDERCOVER (the reader spells it NODE_NEAR_GROUND): a vertical probe of the
            // authored signed length from the node, true when it meets world geometry. The
            // operand needs decoding first, and the probe is the surface read.
            "NodeUndercover" => obj != null
                                && NodeOf(obj.Get("node_index") ?? obj.Get("node"), def, anchor)
                                   is { } n3
                                && NodeUndercover(n3, def, anchor, UndercoverReach(obj.Num("distance") ?? 0f)),
            _ => false,
        };
        Count(kind, result);
        // --debug-anim: each condition on first evaluation and thereafter only when its verdict
        // flips. The poll idiom re-evaluates every frame, so logging each one buries the log.
        if (_rt.DebugMotions && Flipped(kind, anchor, result))
        {
            var at = anchor == null ? "<global>"
                : $"{BuiltNode.NameOf(anchor)} {AnimRuntime.WorldPos(anchor).Snapped(Vector3.One)}";
            Log.Debug("anim", $"anim/debug: cond {kind}({AnimRuntime.Describe(value)}) on {at} [player {_playerPos().Snapped(Vector3.One)}] → {(result ? "TRUE" : "false")}");
        }
        return result;
    }

    /// <summary><see cref="AnimRuntime.ConditionTally"/>.</summary>
    public (int True, int False) Tally(string kind) =>
        _conditions.TryGetValue(kind, out var c) ? c : (0, 0);

    public void Report()
    {
        if (_conditions.Count == 0)
            return;
        var parts = _conditions.OrderByDescending(kv => kv.Value.True + kv.Value.False)
            .Select(kv => $"{kv.Key} {kv.Value.True}✓/{kv.Value.False}✗");
        Log.Info("anim", $"anim: conditions evaluated (lod {_rt.QualityLod}): {string.Join(", ", parts)}");
    }

    // NODE_UNDERCOVER's operand is the compiled record's raw 4-byte slot. The extraction types it as u32 while it
    // holds the IEEE-754 bit pattern of a SIGNED length in metres. The reader form spells the same argument as a
    // plain number. Reinterpreting only above 2^24 separates them, since no authored probe is 16.7 million metres
    // long. Census and the sign convention: docs/formats/anim-definitions.md.
    private static float UndercoverReach(float raw) =>
        raw >= 16777216f && raw <= uint.MaxValue && raw == Mathf.Floor(raw)
            ? BitConverter.Int32BitsToSingle(unchecked((int)(uint)raw))
            : raw;

    // The body the probe must not see: the definition's own root above the probed node, else the
    // anchor. ⚠ Never the anchor alone. A callee runs on its CALL SITE's anchor here
    // (docs/org/sequences.md, CALL_ANIMATION). cargozep1_crash, called by a hydrogen tank's death,
    // is anchored on the tank. An exclusion read off that anchor leaves the hull's own gasbags
    // under the 65 m probe. The wreck then holds in the air, main_altitude_check having opened at
    // cruise altitude.
    private static Node3D UndercoverHost(Node3D node, AnimDefinition def, Node3D? anchor)
    {
        if (def.RootName is { } root)
        {
            for (Node? n = node; n is Node3D n3; n = n.GetParent())
            {
                if (string.Equals(BuiltNode.NameOf(n3), root, StringComparison.OrdinalIgnoreCase))
                    return n3;
            }
        }
        return anchor != null && GodotObject.IsInstanceValid(anchor) ? anchor : node;
    }

    // The live HP an ANIM_HEALTH threshold tests against: the registered destructible instance for this (def, anchor)
    // pair. A pair that is no registered destructible falls back to the def's authored value. That is an unanchored
    // evaluation, or a def whose NAME resolved nothing at bootstrap. The fallback is the def's own authored constant,
    // so anything the registry does not cover reads a fixed value.
    private float HealthOf(AnimDefinition def, Node3D? anchor) =>
        _registry.Get(def, anchor)?.Health ?? def.Health;

    private Node3D? NodeOf(object? reference, AnimDefinition def, Node3D? anchor)
    {
        if (reference is string name)
            return AnimRuntime.IsSelfNodeRef(name) ? anchor : _resolve(name, def, anchor);
        if (AnimData.AsNum(reference) is not { } idx)
            return null;
        if (idx > 1e9f)
            return _inputNodeOf(def, anchor) ?? anchor; // negative sentinel = INPUT_NODE
        int i = (int)idx;
        if (i < 1 || i > def.NodeList.Count)
            return null;
        return _resolve(def.NodeList[i - 1], def, anchor);
    }

    // The condition's probe: a vertical segment of `reach` metres from the node, positive up and
    // negative down, true when it meets world geometry. No mask wired means no collision world,
    // which the original answers false the same way (docs/org/sequences.md).
    private bool NodeUndercover(Node3D node, AnimDefinition def, Node3D? anchor, float reach)
    {
        if (_rt.ContactMask == 0 || Mathf.IsZeroApprox(reach) || !GodotObject.IsInstanceValid(node))
            return false;
        if (node.GetWorld3D()?.DirectSpaceState is not { } space)
            return false;
        // The original casts from the node's ORIGIN. An absolute-modelled subtree holds its vertices in world space
        // under an identity transform, so its origin is the map corner. VisualOriginOf is that same point corrected,
        // and needs the node in the tree.
        var from = node.IsInsideTree() ? AnimRuntime.VisualOriginOf(node) : AnimRuntime.WorldPos(node);
        using var query = PhysicsRayQueryParameters3D.Create(
            from, from + new Vector3(0f, reach, 0f), _rt.ContactMask);
        query.Exclude = UndercoverExclusion(UndercoverHost(node, def, anchor));
        using var hit = space.IntersectRay(query);
        return hit.Count > 0;
    }

    // The original clears the probed node's own collidable bit for the duration of the cast, so a body cannot detect
    // itself. One gamez node is a whole subtree of collider bodies here, and the probe is authored on a PART of a
    // vehicle. So the exclusion has to cover the host, not the part: `killpzep` casts from a gasbag down through the
    // hull it hangs under. Cached per host: the poll idiom re-evaluates every frame and a zeppelin carries hundreds
    // of bodies.
    private Godot.Collections.Array<Rid> UndercoverExclusion(Node3D host)
    {
        ulong key = host.GetInstanceId();
        if (_undercoverExclude.TryGetValue(key, out var cached))
            return cached;
        var rids = new Godot.Collections.Array<Rid>();
        var stack = new Stack<Node>();
        stack.Push(host);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n is CollisionObject3D body)
                rids.Add(body.GetRid());
            for (int i = 0, count = n.GetChildCount(); i < count; i++)
                stack.Push(n.GetChild(i));
        }
        return _undercoverExclude[key] = rids;
    }

    private bool Flipped(string kind, Node3D? anchor, bool result)
    {
        var key = (kind, anchor);
        if (_condLast.TryGetValue(key, out bool prev) && prev == result)
            return false;
        _condLast[key] = result;
        return true;
    }

    private void Count(string kind, bool result)
    {
        var (t, f) = _conditions.TryGetValue(kind, out var c) ? c : (0, 0);
        _conditions[kind] = result ? (t + 1, f) : (t, f + 1);
    }
}
