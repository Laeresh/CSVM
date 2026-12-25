using System;
using System.Collections.Generic;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// What has broken off a hull of our own and falls: a killed hull's loose pieces, and a dead engine's propellers and torn
/// plates. It draws no random number, so each peer sees the same pieces fall.
/// </summary>
internal sealed class ZeppelinDebris
{
    // A piece falls no faster than this (m/s) and is aloft this long at most.
    private const float TopFall = 30f, AloftSeconds = 40f;

    private readonly List<(Node3D Piece, Vector3 Velocity, Vector3 Axis, float Turn, float Life)> _pieces = new();

    /// <summary>Lets <paramref name="piece"/> go under <paramref name="world"/>, its origin at <paramref name="from"/>. It turns
    /// about the world axis <paramref name="axis"/> at <paramref name="turn"/> rad/s until it lies on the ground.</summary>
    public void Throw(Node3D piece, Node world, Transform3D from, Vector3 velocity, Vector3 axis, float turn)
    {
        piece.GetParent()?.RemoveChild(piece);
        world.AddChild(piece);
        piece.GlobalTransform = from;
        _pieces.Add((piece, velocity, axis.Normalized(), turn, 0f));
    }

    /// <summary>One step of every piece aloft. <paramref name="ground"/> is the height under a world point, null in a build that gives none.</summary>
    public void Step(float dt, Func<Vector3, float>? ground)
    {
        for (int i = _pieces.Count - 1; i >= 0; i--)
        {
            var (piece, velocity, axis, turn, life) = _pieces[i];
            velocity.Y = MathF.Max(velocity.Y - (9.8f * dt), -TopFall);
            var at = piece.GlobalPosition + (velocity * dt);
            float? floor = ground?.Invoke(at);
            bool lies = floor is { } y && at.Y <= y + 1f;
            piece.GlobalTransform = new Transform3D(piece.GlobalBasis.Rotated(axis, lies ? 0f : turn * dt), lies ? at with { Y = floor!.Value + 1f } : at);
            RenderPoses.Record(piece);
            if (lies)
            {
                _pieces.RemoveAt(i);
            }
            else if (life > AloftSeconds)
            {
                // No ground met (a build with no ground probe): the piece is taken away.
                _pieces.RemoveAt(i);
                piece.QueueFree();
            }
            else
            {
                _pieces[i] = (piece, velocity, axis, turn, life + dt);
            }
        }
    }
}
