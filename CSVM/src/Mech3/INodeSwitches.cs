using System;
using System.Collections.Generic;
using CSVM.Mech3.Files;

namespace CSVM.Mech3;

/// <summary>What a mission's setup script switches on and off, asked before the script runs. A bake
/// over the gamez reads it to leave out what the mission does not show.</summary>
public interface INodeSwitches
{
    /// <summary>The last switch the script writes per gamez node index. <paramref name="built"/> says
    /// which nodes the world build made, null for all of them.</summary>
    IReadOnlyDictionary<int, bool> Switches(GameZ gamez, Func<int, bool>? built = null);
}
