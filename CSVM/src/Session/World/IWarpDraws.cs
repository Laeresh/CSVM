using System;

namespace CSVM.Session.World;

/// <summary>A mission's <c>WARP_VEHICLE</c> draws as <see cref="NetWorldLink"/> carries them. The
/// host sends each draw it makes, and a guest places by the host's.</summary>
public interface IWarpDraws
{
    /// <summary>Raised on each draw with the vehicle's name and the index drawn from the
    /// directive's list, before the placement.</summary>
    event Action<string, int>? WarpDrawn;

    /// <summary>Makes every later <c>WARP_VEHICLE</c> wait for the host's draw instead of drawing
    /// from this machine's world stream.</summary>
    void TakeWarpsFromHost();

    /// <summary>The host's draw for the vehicle whose name hashes to <paramref name="vehicleKey"/>
    /// (<see cref="NetWorldLink.NameKey"/>).</summary>
    void TakeHostWarp(int vehicleKey, int index);
}
