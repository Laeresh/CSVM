using System;
using System.Collections.Generic;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Mech3.Anim;

/// <summary>
/// What a definition does when it ends: its RESET_STATE after RESET_TIME, and the removal of a
/// library root its own start put in the world. The runtime reports every start and end here
/// when <see cref="AnimRuntime.EndsDefinitions"/> is set.
/// Decode: docs/org/sequences.md, "What a definition does when it ends".
/// </summary>
internal sealed class DefinitionEnds
{
    // The live world root, read at each removal: the runtime binds it after construction.
    private readonly Func<Node3D?> _worldRoot;

    // Applies a definition's RESET_STATE on an anchor.
    private readonly Action<AnimDefinition, Node3D?> _applyReset;

    // Ended definitions waiting out a positive RESET_TIME, with the seconds still to run and the
    // teardown owed after the reset.
    private readonly List<(AnimDefinition Def, Node3D? Anchor, float Left, Action? TearDown)> _pending = new();

    // Instance ids of the library roots a start can add to the world: call copies and the staged
    // parentless roots. Ids, not nodes, so a freed copy is never hashed.
    private readonly HashSet<ulong> _copies = new();

    // Which definition's start put each root in the world: FUN_004ed600 sets +0x9c bit 0x100 on
    // that record alone, so only its end removes the root.
    private readonly Dictionary<ulong, AnimDefinition> _owners = new();

    // Removed roots, with the visibility the next start gives back.
    private readonly Dictionary<ulong, bool> _removed = new();

    internal DefinitionEnds(Func<Node3D?> worldRoot, Action<AnimDefinition, Node3D?> applyReset)
    {
        _worldRoot = worldRoot;
        _applyReset = applyReset;
    }

    internal bool HasPending => _pending.Count > 0;

    /// <summary>Whether <paramref name="root"/> is a library root a start adds to the world.</summary>
    internal bool IsCopy(Node3D root) => _copies.Contains(root.GetInstanceId());

    /// <summary>Names a library root a start can add to the world. Prunes freed ones first.</summary>
    internal void Mark(Node3D root)
    {
        _copies.RemoveWhere(id => !GodotObject.IsInstanceIdValid(id));
        foreach (ulong id in new List<ulong>(_owners.Keys))
        {
            if (!_copies.Contains(id))
                _owners.Remove(id);
        }

        foreach (ulong id in new List<ulong>(_removed.Keys))
        {
            if (!_copies.Contains(id))
                _removed.Remove(id);
        }

        _copies.Add(root.GetInstanceId());
    }

    /// <summary>A start: FUN_004ed600 adds a root that is out of the world and owns it. A root
    /// another definition's start already added stays that definition's.
    /// ⚠ The original refuses a start during a pending reset; this drops the reset instead.</summary>
    internal void Started(AnimDefinition def, Node3D? anchor)
    {
        _pending.RemoveAll(p => p.Def == def && p.Anchor == anchor);
        if (anchor == null || !GodotObject.IsInstanceValid(anchor))
            return;
        ulong id = anchor.GetInstanceId();
        if (!_copies.Contains(id) || _owners.ContainsKey(id))
            return;
        _owners[id] = def;
        if (_removed.Remove(id, out bool visible))
            anchor.Visible = visible;
    }

    /// <summary>FUN_004ebbb0: a negative RESET_TIME tears down at once, zero or more applies the
    /// RESET_STATE that many seconds later and then tears down.
    /// The tear-down action is the rest of FUN_004ed190, run after the removal. A stop passes none.</summary>
    internal void Ended(AnimDefinition def, Node3D? anchor, Action? tearDown = null)
    {
        if (def.ResetTime < 0f)
        {
            Remove(def, anchor);
            tearDown?.Invoke();
        }
        else if (def.ResetTime > 0f)
            _pending.Add((def, anchor, def.ResetTime, tearDown));
        else
            ResetThenRemove(def, anchor, tearDown);
    }

    /// <summary>Counts down the positive RESET_TIMEs; FUN_004ed6e0 fires once the clock passes
    /// the authored time.</summary>
    internal void Tick(float dt)
    {
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var (def, anchor, left, tearDown) = _pending[i];
            left -= dt;
            if (left >= 0f)
            {
                _pending[i] = (def, anchor, left, tearDown);
                continue;
            }

            _pending.RemoveAt(i);
            ResetThenRemove(def, anchor, tearDown);
        }
    }

    // ⚠ Instant, as every CSVM reset is: no callbacks, no reparents, no FUN_00525ba0 log entry. A
    // reset block that raises a callback is a hand-off's, which CutsceneController runs. A
    // destructible's reset is its healthy pose, which DestructibleDamage owns.
    private void ResetThenRemove(AnimDefinition def, Node3D? anchor, Action? tearDown)
    {
        if ((anchor == null || GodotObject.IsInstanceValid(anchor))
            && def.ResetState is { } reset && !def.Destructible
            && !reset.Events.Exists(e => e.Kind == "Callback"))
            _applyReset(def, anchor);
        Remove(def, anchor);
        tearDown?.Invoke();
    }

    // FUN_004ed190's removal (FUN_004db220), standing in as a hide. The owner bit clears either
    // way, but a root the definition reparented off the world root is not a world child and stays.
    private void Remove(AnimDefinition def, Node3D? anchor)
    {
        if (anchor == null || !GodotObject.IsInstanceValid(anchor))
            return;
        ulong id = anchor.GetInstanceId();
        if (!_owners.TryGetValue(id, out var owner) || owner != def)
            return;
        _owners.Remove(id);
        // ⚠ Even while a callee still runs on the root: the original removes it unconditionally.
        if (anchor.GetParent() == _worldRoot() && _removed.TryAdd(id, anchor.Visible))
            anchor.Visible = false;
    }
}
