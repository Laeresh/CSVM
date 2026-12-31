using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.Mech3.Scene;

/// <summary>Which built nodes a name query has handed out, so that something may write to them.
/// The merge (<see cref="WorldMerge"/>) draws every other static node as part of a shared mesh.</summary>
public interface INodeClaims
{
    /// <summary>Raised the first time a query hands a node out, before any write it was made for.</summary>
    event Action<Node3D>? NodeClaimed;

    /// <summary>Every live node handed out so far, those a definition's symbol table binds included.</summary>
    List<Node3D> ClaimedNodes();
}
