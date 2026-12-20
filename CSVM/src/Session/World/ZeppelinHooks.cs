using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Mech3;
using Godot;

namespace CSVM.Session.World;

/// <summary>One hook of a built zeppelin: its kind, its hook point, its kind's approach (<see cref="ZeppelinRules.Hooks"/>)
/// and its crane. The crane's animation, of the crane's name, swings it. Crane is null on an original hull's fixed hook.</summary>
public sealed record HullHook(string Kind, Node3D Point, HookApproach Approach, Node3D? Crane)
{
    /// <summary>The hull animation that stows the crane forward and deploys it backward; null with no crane.</summary>
    public string? Animation => Crane is { } crane ? AnimRuntime.NameOf(crane) : null;
}

/// <summary>
/// A built zeppelin's shown hooks and the motion a boarding makes on them. A crane deploys while a plane is on its
/// hook's approach and stows once none is. A hook reels a plane in (<see cref="Reel"/>), and one let go falls clear
/// (<see cref="Drop"/>). The hull's cargo bay doors stand open while a plane hangs on a hook.
/// The approach and the hook-on volume hang where the hook point stands deployed, so a stowed crane is found from its
/// approach. Module entry: docs/architecture/Session.md on src/Session/World/ZeppelinHooks.cs.
/// </summary>
public sealed class ZeppelinHooks
{
    /// <summary>The shared hull animation that opens a class's cargo bay doors.</summary>
    public const string Doors = "bay_doors";

    // An original hull's hook point, which a cargo raid boards on as a side crane's.
    private const string OriginalPoint = "hookpoint";

    // How far under a hook point a plane's origin hangs. The original's films end 1.23 m under the Pandora's trapeze
    // (pzhookup_player) and 1.34 m under the cargo zeppelin's crane (cghookup1), the airframe's own offset apart.
    private const float HangM = 1.3f;

    // How far a plane let go off a hook falls before it flies on, under the open bay doors. TUNE.
    private const float DropM = 6f;

    // How far under a fin tip the top of a plane let go passes. A remake-only value.
    private const float FinClearM = 2f;

    // Sim seconds a hook takes to reel a plane from where it hooked on to where it hangs. TUNE.
    private const float ReelSeconds = 1.2f;

    private readonly Node3D _hull;
    private readonly ZeppelinRuntime? _zeppelins;

    // Each hook point deployed, in the hull's frame.
    private readonly Dictionary<HullHook, Transform3D> _deployed = new();
    private readonly HashSet<HullHook> _out = new();
    private bool _hanging;

    private ZeppelinHooks(Node3D hull, List<HullHook> hooks, ZeppelinRuntime? zeppelins)
    {
        _hull = hull;
        _zeppelins = zeppelins;
        All = hooks;
        var animations = ModelAnimations.Of(hull);
        foreach (var hook in hooks)
        {
            // A crane is built stowed, so it is posed deployed for a moment to find where its hook point stands then.
            if (hook.Animation is { } name)
                animations?.Finish(name, backward: true);
            _deployed[hook] = hull.GlobalTransform.AffineInverse() * hook.Point.GlobalTransform;
            if (hook.Animation is { } stowed)
                animations?.Finish(stowed);
        }
    }

    /// <summary>Sim seconds a plane let go off a hook falls before it flies on (<see cref="Drop"/>).</summary>
    public static float DropSeconds { get; } = Mathf.Sqrt(2f * DropM / PhysicsConstants.NomGravity);

    /// <summary>The hull's shown hooks, in the model's order.</summary>
    public IReadOnlyList<HullHook> All { get; }

    /// <summary>The shown hooks of <paramref name="hull"/>: a generated hull's cranes (<see cref="ZeppelinRigger.Hooks"/>),
    /// else an original hull's hook point as a side crane's. Null where it has none. Each motion is told to
    /// <paramref name="zeppelins"/>, which a co-op host sends (<see cref="ZeppelinRuntime.Played"/>).</summary>
    public static ZeppelinHooks? Of(Node3D hull, AnimRuntime world, ZeppelinRuntime? zeppelins = null)
    {
        var hooks = ZeppelinRigger.Hooks(hull).Where(h => h.Crane!.Visible).ToList();
        if (hooks.Count == 0 && world.FindNodes(OriginalPoint, hull).FirstOrDefault() is { } point)
            hooks.Add(new HullHook("side", point, ZeppelinCatalogue.Shipped.Rules.Hooks["side"], null));
        return hooks.Count > 0 ? new ZeppelinHooks(hull, hooks, zeppelins) : null;
    }

    /// <summary>Poses every crane of a built generated hull stowed, as it is built.</summary>
    public static void Stow(Node3D hull)
    {
        if (ModelAnimations.Of(hull) is not { } animations)
            return;
        foreach (var hook in ZeppelinRigger.Hooks(hull))
            animations.Finish(hook.Animation!);
    }

    /// <summary>A plane's pose <paramref name="t"/> sim seconds after a hook took it at <paramref name="from"/>, eased
    /// onto <paramref name="hung"/> over <paramref name="seconds"/>. Also whether it hangs there yet.</summary>
    public static (Transform3D Pose, bool Hung) Reel(Transform3D from, Transform3D hung, float t, float seconds = ReelSeconds)
    {
        float s = Mathf.Clamp(t / seconds, 0f, 1f);
        float eased = 1f - ((1f - s) * (1f - s) * (1f - s));
        var basis = new Basis(from.Basis.Orthonormalized().GetRotationQuaternion().Slerp(hung.Basis.Orthonormalized().GetRotationQuaternion(), eased));
        return (new Transform3D(basis, from.Origin.Lerp(hung.Origin, eased)), s >= 1f);
    }

    /// <summary>Where a plane let go at <paramref name="from"/> stands <paramref name="t"/> sim seconds into its drop, and its
    /// velocity. It falls a few metres under the game's gravity, clear of the hull's open doors. It gathers
    /// <paramref name="leave"/> as it falls and flies on at that plus its fall.</summary>
    public static (Vector3 At, Vector3 Velocity) Drop(Vector3 from, Vector3 leave, float t)
    {
        t = Mathf.Clamp(t, 0f, DropSeconds);
        float share = t / DropSeconds;
        float g = PhysicsConstants.NomGravity;
        return (from + (leave * (t * share * share / 3f)) + (Vector3.Down * (0.5f * g * t * t)), (leave * share * share) + (Vector3.Down * (g * t)));
    }

    /// <summary>How far under a hook point a plane is let go: <paramref name="least"/>, or deeper to pass under a fin tip.
    /// The tip hangs <paramref name="tipUnder"/> under the hook point; the plane's top stands <paramref name="planeTop"/> over its origin.</summary>
    public static float ReleaseDepth(float least, float tipUnder, float planeTop) => Mathf.Max(least, tipUnder + planeTop + FinClearM);

    /// <summary>The frame <paramref name="hook"/>'s hook-on volume (<see cref="CSVM.Session.Career.Boarding.Approach"/>) and
    /// its approach hang in, from where its hook point stands deployed.</summary>
    public Transform3D Frame(HullHook hook) => hook.Approach.Frame(_hull.GlobalTransform * _deployed[hook]);

    /// <summary>Where a plane hangs on <paramref name="hook"/> deployed, its nose along the hull's. The plane's own hook,
    /// swung out (<see cref="CSVM.Session.Career.Mooring.SwingHook"/>), closes the gap and sets the airframe's offset.</summary>
    public Transform3D Hung(HullHook hook)
    {
        var frame = Frame(hook);
        return new Transform3D(frame.Basis, (_hull.GlobalTransform * _deployed[hook]).Origin - (frame.Basis.Y.Normalized() * HangM));
    }

    /// <summary>Whether <paramref name="plane"/> is on <paramref name="hook"/>'s approach.</summary>
    public bool OnApproach(HullHook hook, Vector3 plane) => hook.Approach.Holds(Frame(hook), plane);

    /// <summary>Deploys <paramref name="hook"/>'s crane, or stows it, over the swing's time or <paramref name="atOnce"/>.
    /// A crane already headed that way is left alone. One still swinging finishes over its own time even
    /// <paramref name="atOnce"/>, as a co-op guest's does that its host's word already swung.</summary>
    public void Swing(HullHook hook, bool deploy, bool atOnce = false)
    {
        if (hook.Animation is not { } name || ModelAnimations.Of(_hull) is not { } animations || _out.Contains(hook) == deploy)
            return;
        if (deploy)
            _out.Add(hook);
        else
            _out.Remove(hook);
        if (atOnce && animations.Finished(name))
            animations.Finish(name, backward: deploy);
        else
            animations.Play(name, backward: deploy);
        _zeppelins?.Played(_hull, name, deploy);
    }

    /// <summary>Whether <paramref name="hook"/> takes a plane: a fixed hook always, a crane once it stands deployed.</summary>
    public bool Ready(HullHook hook) =>
        hook.Animation is not { } name || (_out.Contains(hook) && ModelAnimations.Of(_hull)?.Finished(name) != false);

    /// <summary>Sim seconds <paramref name="hook"/>'s crane takes to swing; 0 with no crane.</summary>
    public float LengthOf(HullHook hook) => hook.Animation is { } name ? ModelAnimations.Of(_hull)?.LengthOf(name) ?? 0f : 0f;

    /// <summary>Opens the hull's cargo bay doors while a plane hangs on a hook, and shuts them after.</summary>
    public void Hang(bool hanging)
    {
        if (hanging == _hanging)
            return;
        _hanging = hanging;
        if (ModelAnimations.Of(_hull)?.Play(Doors, backward: !hanging) == true)
            _zeppelins?.Played(_hull, Doors, !hanging);
    }
}
