namespace CSVM.Flight.Weapons;

/// <summary>A Danger Zone as the target cycle shows it: its name and the resolved <c>targets.zrd</c> triple, each part
/// empty where the data has none. <c>Modes.StuntZone</c> is the one implementation.</summary>
public interface IDangerZone
{
    /// <summary>The marker's own name, <c>dz1</c> and up.</summary>
    string ZoneName { get; }

    /// <summary>The label line's category, "Danger Zone".</summary>
    string CategoryText { get; }

    /// <summary>The action asked for, "Fly Through".</summary>
    string HelpText { get; }

    /// <summary>What the zone is, "Train Tunnel Mid".</summary>
    string DescriptionText { get; }
}
