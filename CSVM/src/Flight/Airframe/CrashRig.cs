using System;
using System.Collections.Generic;
using CSVM.Mech3.Anim;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>One aircraft's crash rig. It holds the anim runtime the crash and destroy defs play on,
/// their anchor, the surface-indexed def vector and the snapshot a respawn restores. A spawn may
/// hand the build to a frame-budgeted pump (<see cref="Arm"/>). Every reader of the runtime,
/// anchor or defs forces the build, so nothing outside the pump has to ask.
/// ⚠ <see cref="DestroyDef"/> does not force it: the build writes it, so call <see cref="Ensure"/>
/// before writing it on an armed rig. The def selection is <see cref="AircraftLifecycle"/>'s.</summary>
public sealed class CrashRig
{
    private readonly AircraftLifecycle _lifecycle;
    // The built parent, pose and visibility of every node the death defs play on, captured before
    // the first crash. That covers the airframe, the wreck and the adopted eject pilot. A
    // RESET_STATE re-poses only what it names, so a respawn undoes the rest from this.
    private IReadOnlyList<(Node3D Node, Node3D? Parent, Transform3D RestPose, bool Visible)>? _restStates;
    private AnimRuntime? _runtime;
    private Node3D? _anchor;
    private Action? _pending;

    internal CrashRig(AircraftLifecycle lifecycle) => _lifecycle = lifecycle;

    /// <summary>This airframe's DESTROY def, the anim slot the original starts the instant health
    /// reaches zero (<c>fury-fury</c>, <c>player-player</c>), where <see cref="Defs"/> is the
    /// GROUND-IMPACT slot. Set alongside the rig; null leaves a kill with no wreck at all.</summary>
    public string? DestroyDef { get; set; }

    /// <summary>Whether <see cref="DestroyDef"/> takes the hull over itself (an <c>ObjectMotion</c>
    /// on <c>MAIN_ROOT_NODE</c>, with its own bounce landing). It is true on all eleven airframe
    /// defs and false on <c>player</c>. It says who LANDS the wreck, not who flies it. Derived by
    /// <c>EffectCatalogue.FliesOwnHull</c>.</summary>
    public bool DestroyDefFliesWreck { get; set; }

    /// <summary>The data-driven crash: a per-player <see cref="AnimRuntime"/> bound to this plane's
    /// scoped crash subtree, advancing itself in its own <c>_Process</c>. Bound by
    /// <c>CrashRigFactory</c> through <see cref="Bind"/> for every flown plane; null only when
    /// the crash program/scene were unavailable, and the plane then just hides.</summary>
    public AnimRuntime? Runtime
    {
        get
        {
            Ensure();
            return _runtime;
        }
    }

    /// <summary>The node the crash definition anchors to (its <c>player</c> anim-root), passed to
    /// <see cref="AnimRuntime.Play"/> on a crash. Bound with <see cref="Runtime"/>.</summary>
    public Node3D? Anchor
    {
        get
        {
            Ensure();
            return _anchor;
        }
    }

    /// <summary>The crash-def vector the struck surface id indexes (see <see cref="SurfaceDefTable"/>),
    /// built from the bound crash program; null when no rig was built.</summary>
    public SurfaceDefTable? Defs
    {
        get
        {
            Ensure();
            return _lifecycle.CrashDefs;
        }
    }

    /// <summary>Whether the rig has been armed but not yet built. Observation only.</summary>
    public bool Pending => _pending != null;

    /// <summary>The rig as built so far, without forcing an armed build. ⚠ For a placement frame
    /// only: a rig still armed has played nothing, and building it there is the cost the deferral
    /// exists to spare.</summary>
    internal AnimRuntime? Built => _runtime;

    /// <summary>Hands this aircraft a rig that is not built yet. The caller's pump or the first
    /// reader of the rig completes it, whichever comes first. Null disarms it.
    /// ⚠ The delegate must be the whole remaining build, since a reader gets no second chance. An
    /// aeroplane whose damage model is reachable while its rig is not would take a kill with no
    /// wreck (docs/org/vehicleDamage.md).</summary>
    public void Arm(Action? finish) => _pending = finish;

    /// <summary>Builds an armed rig now, if one is still pending. Called by every accessor of the
    /// rig and at the head of both damage intakes and the ground contact. Clears the arming BEFORE
    /// running the build, because the build itself reads those accessors.</summary>
    public void Ensure()
    {
        if (_pending is not { } finish)
        {
            return;
        }
        _pending = null;
        finish();
    }

    /// <summary>Binds the rig: the runtime, the def vector a struck surface indexes, their anchor
    /// and the built-state snapshot a respawn restores. One call, so a rig cannot be
    /// half-bound.</summary>
    public void Bind(AnimRuntime runtime, SurfaceDefTable? defs, Node3D? anchor,
        IReadOnlyList<(Node3D Node, Node3D? Parent, Transform3D RestPose, bool Visible)>? restStates)
    {
        _runtime = runtime;
        _anchor = anchor;
        _lifecycle.CrashDefs = defs;
        _restStates = restStates;
    }

    /// <summary>A respawn's undo of whatever the death defs played. It hard-stops the played def
    /// and re-hides the wreck (its RESET_STATE). Then it puts back what no reset event names: the
    /// flung pieces, the rotor and an eject cut short on the seat. A rig still armed has nothing to
    /// undo and stays unbuilt.</summary>
    internal void ResetToRest()
    {
        if (_runtime == null)
        {
            return;
        }
        _runtime.ResetToBaseState();
        if (_restStates == null)
        {
            return;
        }
        foreach (var (node, parent, rest, vis) in _restStates)
        {
            if (parent != null && node.GetParent() != parent)
                AnimRuntime.Reparent(node, parent);
            // ⚠ Only a pose the rig itself wrote. A rig built mid-flight snapshots the control
            // surfaces deflected, and their own animator owns them.
            if (_runtime.HasPosed(node))
                node.Transform = rest;
            node.Visible = vis;
        }
    }
}
