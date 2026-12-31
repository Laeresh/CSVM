using System.Collections.Generic;
using Godot;

namespace CSVM.Mech3.Files;

/// <summary>What a generator laid in place of a chapter's ground (<see cref="GameZ.LaidGround"/>), as far as the vegetation asks
/// it where nothing may grow.</summary>
public interface ILaidGround
{
    /// <summary>Metres one repeat of a laid ground's picture spans.</summary>
    const float MetresPerRepeat = 256f;

    /// <summary>The gamez node index of each building the generator stood.</summary>
    IReadOnlyCollection<int> ObjectNodes { get; }

    /// <summary>The open ground round the airfield, outlines in world XZ. Empty where nothing is paved.</summary>
    IEnumerable<Vector2[]> AirfieldClearing();

    /// <summary>The ground no cover grows on, three corners each lifted <paramref name="lift"/> over the mesh and stopped
    /// <paramref name="reach"/> short of the paint.</summary>
    Vector3[] Bare(float reach, float lift);
}
