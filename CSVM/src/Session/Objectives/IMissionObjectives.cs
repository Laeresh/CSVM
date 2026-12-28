namespace CSVM.Session.Objectives;

/// <summary>The flown mission's objectives as <see cref="ObjectiveSites"/> reads them. A campaign
/// mission's director is one.</summary>
public interface IMissionObjectives
{
    /// <summary>The mission's parsed choreography script.</summary>
    ObjectiveScript Script { get; }

    /// <summary>The objectives runtime, null until the mission's world is bound.</summary>
    ObjectiveGraph? Graph { get; }
}
