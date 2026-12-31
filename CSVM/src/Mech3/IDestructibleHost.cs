using System;
using System.Collections.Generic;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using Godot;

namespace CSVM.Mech3;

/// <summary>The world animation runtime as <see cref="GeneratedModels"/> uses it. The models register
/// their hit points there, hear of the damage they take, and play their named effects through it.</summary>
public interface IDestructibleHost
{
    /// <summary>Raised when a spend moves a destructible to a new damage stage or kills it.</summary>
    event Action<DestructibleRegistry.Instance>? DestructibleDamaged;

    /// <summary>The live hit points of every destructible in the world.</summary>
    DestructibleRegistry Destructibles { get; }

    /// <summary>Hands a named effect to the world-effects runtime: name, world point, the node it was
    /// called on, and whether it rides that node. Null where the session has no such runtime.</summary>
    Func<string, Vector3, Node3D?, bool, bool>? ExternalEffect { get; }

    /// <summary>Every world node of that original name, under <paramref name="scope"/> when given.
    /// ⚠ The query claims what it hands out (<see cref="INodeClaims"/>).</summary>
    IReadOnlyList<Node3D> FindNodes(string pattern, Node3D? scope = null);

    /// <summary>Spends damage on the destructible <paramref name="struck"/> belongs to, for the
    /// <paramref name="shooter"/> that fired. Returns whether one took it.</summary>
    bool DamageAt(Node? struck, float healthDamage, int shooter);
}
