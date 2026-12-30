using System;
using System.Collections.Generic;
using CSVM.Flight.Ai;
using CSVM.Mech3.Anim;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// The mission's scripted-path vehicles: the placement, the freeze, the goal-driven release and
/// the handoff back to the flight model. One registry per campaign mission, owned by
/// <see cref="Campaign.CampaignDirector"/>, which releases from <c>START_TAXI</c> and steps it beside the
/// objectives graph. The law itself is <see cref="PathFollower"/> and the route
/// <see cref="ScriptedPath"/>; this class only owns the lifecycle and the bodies.
/// </summary>
public sealed class ScriptedPathVehicles
{
    private readonly Func<string, IReadOnlyList<Node3D>> _findNodes;
    private readonly Dictionary<string, Entry> _placed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Binds the registry to the built world's one name resolver, which is what the
    /// authored path subtrees are found through.</summary>
    public ScriptedPathVehicles(Func<string, IReadOnlyList<Node3D>> findNodes)
    {
        _findNodes = findNodes;
    }

    /// <summary>Vehicles currently placed on a path, released or not.</summary>
    public int Count => _placed.Count;

    /// <summary>Places a spawned vehicle on its authored path, frozen <paramref name="rideHeight"/>
    /// over the first waypoint, facing down the first leg. False when the chapter carries no such path,
    /// which leaves the vehicle flight-simulated. Reaching the end raises <paramref name="onComplete"/>
    /// once, with <see cref="PathFollower.HandoffVelocity"/>. A body whose pose a simulation of its own owns
    /// takes the follower's through <paramref name="setPose"/> instead. The path lets go of a vehicle for
    /// good, with no handoff, once <paramref name="lost"/> says its wreck is no longer its own.</summary>
    public bool Place(string vehicle, string pathName, Node3D body, Action<Vector3>? onComplete = null,
        Action<PathFollower>? setPose = null, float rideHeight = 0f, Func<bool>? lost = null)
    {
        if (ScriptedPath.Resolve(pathName, _findNodes) is not { } path)
        {
            return false;
        }

        // ⚠ Never seed this from the body's own pose: a roster block that authors a path authors
        // coordinates hundreds of metres off it, and the original overwrites them with waypoint 0
        // and the leg into waypoint 1 (docs/org/flightModel.md, "The scripted-path follower").
        var start = path.Waypoints[0] + (Vector3.Up * rideHeight);
        var leg = path.Waypoints.Count > 1 ? path.Waypoints[1] - path.Waypoints[0] : Vector3.Zero;
        float heading = new Vector2(leg.X, leg.Z).LengthSquared() > 1e-6f
            ? Mathf.Atan2(-leg.X, -leg.Z)
            : body.GlobalRotation.Y;
        var follower = new PathFollower(path.Waypoints, start, heading) { RideHeight = rideHeight };
        var entry = new Entry(follower, body, onComplete, setPose, lost);
        _placed[vehicle] = entry;
        WritePose(entry);
        return true;
    }

    /// <summary>Releases a placed vehicle, which starts it moving at once. False when nothing of
    /// that name is placed, which is what the director reports as an unconsumed directive.</summary>
    public bool Release(string vehicle)
    {
        if (!_placed.TryGetValue(vehicle, out var entry))
        {
            return false;
        }

        entry.Follower.Frozen = false;
        return true;
    }

    /// <summary>Whether a placed vehicle is still held at its start. Unplaced reads false.</summary>
    public bool IsFrozen(string vehicle) =>
        _placed.TryGetValue(vehicle, out var entry) && entry.Follower.Frozen;

    /// <summary>Whether a vehicle is on a path now, held or running, and neither handed off nor lost.</summary>
    public bool IsPlaced(string vehicle) => _placed.ContainsKey(vehicle);

    /// <summary>One tick of every placed vehicle. A finished one is dropped from the registry after
    /// its handoff, a lost one with none. Nothing then keeps writing a pose over the flight model's.</summary>
    public void Step(float dt)
    {
        List<string>? finished = null;
        foreach (var (name, entry) in _placed)
        {
            if (!GodotObject.IsInstanceValid(entry.Body) || entry.Lost?.Invoke() == true)
            {
                (finished ??= new List<string>()).Add(name);
                continue;
            }

            entry.Follower.Step(dt);
            WritePose(entry);
            if (!entry.Follower.Following)
            {
                entry.OnComplete?.Invoke(entry.Follower.HandoffVelocity);
                (finished ??= new List<string>()).Add(name);
            }
        }

        if (finished == null)
        {
            return;
        }

        foreach (var name in finished)
        {
            _placed.Remove(name);
        }
    }

    // The one pose write, so the placement and the per-tick step cannot disagree about which of the
    // two channels a body takes.
    private static void WritePose(Entry entry)
    {
        if (entry.SetPose is { } setPose)
        {
            setPose(entry.Follower);
            return;
        }

        entry.Body.GlobalPosition = entry.Follower.Position;
        entry.Body.GlobalRotation = new Vector3(0f, entry.Follower.Heading, 0f);
        // Only this branch. A SetPose callee owns its own node and its own draw path, which for
        // an aeroplane on a taxi path is the already-interpolated flight controller.
        RenderPoses.Record(entry.Body);
    }

    private readonly record struct Entry(PathFollower Follower, Node3D Body, Action<Vector3>? OnComplete,
        Action<PathFollower>? SetPose, Func<bool>? Lost);
}
