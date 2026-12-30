using System;
using System.Collections.Generic;

namespace CSVM.Mech3;

/// <summary>Which parts of an aircraft's node tree a name marks as something other than its undamaged outside. The builder
/// skips by these rules, and <see cref="PlaneSurfaces"/> divides what they leave.</summary>
public static class AirframeParts
{
    private static readonly HashSet<string> NeverDrawn = new(StringComparer.OrdinalIgnoreCase)
    {
        "cockpit1", "cockpit2", "destroyed", "shadow", "player_damage_off",
    };

    /// <summary>The airframe's skyhook group node (<c>bal_hook</c>, <c>blood_hook</c>, …), the
    /// subtree a zeppelin hookup cutscene extends through that airframe's own
    /// <c>&lt;x&gt;_hook_extend</c> definition.</summary>
    public static bool IsDockingHook(string name) =>
        name.EndsWith("_hook", StringComparison.OrdinalIgnoreCase);

    /// <summary>An interior, a wreck, a shadow or the torn state: a subtree no exterior build draws.</summary>
    internal static bool IsNeverDrawn(string name) => NeverDrawn.Contains(name);

    /// <summary>The nodes no undamaged exterior draws, whatever a build asks for.</summary>
    internal static bool LeavesOutside(string name) =>
        IsNeverDrawn(name) || IsDamagePanel(name, out _) || IsDockingHook(name) || PropParts.IsDynamic(PropParts.Classify(name));

    /// <summary>A torn panel, <c>pdpN</c> outside or <c>pcdpN</c> in the cockpit. ⚠ <c>pdpN_h</c>, the healthy twin
    /// (<see cref="IsHealthyPanel"/>), must always render. Skipping all of <c>player_damage_on</c> amputates real airframe
    /// sections, not just the torn-skin state.</summary>
    internal static bool IsDamagePanel(string name, out bool cockpit)
    {
        cockpit = name.StartsWith("pcdp", StringComparison.OrdinalIgnoreCase);
        int start = cockpit ? 4
            : name.StartsWith("pdp", StringComparison.OrdinalIgnoreCase) ? 3 : -1;
        if (start < 0 || start == name.Length)
            return false;
        for (int i = start; i < name.Length; i++)
            if (!char.IsDigit(name[i]))
                return false;
        return true;
    }

    /// <summary><c>pdpN_h</c>, the healthy twin of an exterior damage panel.</summary>
    internal static bool IsHealthyPanel(string name) =>
        name.EndsWith("_h", StringComparison.OrdinalIgnoreCase)
        && IsDamagePanel(name[..^2], out bool cockpit) && !cockpit;
}
