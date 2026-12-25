using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Weapons;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>One zeppelin hull as the physics server has stood it over the last sim steps. A contact
/// probe is swept against its motion as well as the plane's (<see cref="AircraftContactSweep"/>).
/// The server has a hull's bodies where the engine last handed the tree's transforms over, which is not
/// the node's own pose. A shapeless body on the hull rides that same hand-over, and its pose is read
/// back each step.
/// Everything on the hull is carried with it, turning or sinking. A crane's arm, which swings on its
/// hull, is one of its own.</summary>
public sealed class MovingHull
{
    // How far past its box a hull still counts as near, metres. TUNE: the 3.6 m a battery's guns run out of that
    // box, and slack (docs/formats/zeppelin-classes.md "Probes against a moving hull").
    private const float NearM = 4f;

    // A hull that moved further than this in one step was placed there and did not fly there. It is the decoded
    // moving-host cut over one step (docs/formats/zeppelin-classes.md "Probes against a moving hull").
    private const float JumpM = TurretController.MaxPlatformSpeed * GameClock.FixedDt;

    private readonly Node3D _host;
    private readonly Aabb _near;
    private readonly StaticBody3D _mark = new() { Name = "hull_motion", CollisionLayer = 0, CollisionMask = 0 };

    private Transform3D _now;

    // The world into the hull's frame now, a step ago and two steps ago, and how many of the three are known.
    private Transform3D _onNow;
    private Transform3D _onOneBack;
    private Transform3D _onTwoBack;
    private int _known;

    /// <summary>Follows <paramref name="host"/>, a hull or a crane's arm, whose drawn extent in its own
    /// frame is <paramref name="box"/>, and puts its bodies on <see cref="CollisionLayers.MovingHull"/>.</summary>
    public MovingHull(Node3D host, Aabb box)
    {
        _host = host;
        _near = box.Grow(NearM);
        foreach (var body in host.FindChildren("*", nameof(StaticBody3D), recursive: true, owned: false).Cast<StaticBody3D>())
            body.CollisionLayer |= CollisionLayers.MovingHull;
        host.AddChild(_mark);
    }

    /// <summary>Takes the pose this step's rays meet the hull at. Call it once a sim step, ahead of every
    /// aircraft. A jump forgets the poses before it.</summary>
    public void Note()
    {
        if (!GodotObject.IsInstanceValid(_mark) || !_mark.IsInsideTree() || PhysicsServer3D.BodyGetDirectState(_mark.GetRid()) is not { } state)
        {
            _known = 0;
            return;
        }

        var pose = state.Transform;
        if ((pose * _near.Position).DistanceTo(_now * _near.Position) > JumpM || (pose * _near.End).DistanceTo(_now * _near.End) > JumpM)
            _known = 0;
        _now = pose;
        (_onTwoBack, _onOneBack, _onNow) = (_onOneBack, _onNow, pose.AffineInverse());
        _known = System.Math.Min(_known + 1, 3);
    }

    /// <summary>Where on the hull, as it stands now, a plane was that stood at <paramref name="from"/>
    /// <paramref name="steps"/> steps ago and is at <paramref name="to"/> now. False where the hull has not
    /// moved since, is not near, or where its pose then is not known.</summary>
    public bool Carry(Vector3 from, Vector3 to, int steps, out Vector3 carried)
    {
        carried = from;
        if (steps < 1 || steps >= _known)
            return false;
        var onThen = steps == 1 ? _onOneBack : _onTwoBack;
        if (onThen == _onNow)
            return false;
        var onHull = onThen * from;
        if (!_near.IntersectsSegment(onHull, _onNow * to))
            return false;
        carried = _now * onHull;
        return true;
    }

    /// <summary>Whether <paramref name="body"/> stands on this hull.</summary>
    public bool Owns(Node? body) => body != null && GodotObject.IsInstanceValid(_host) && _host.IsAncestorOf(body);
}
