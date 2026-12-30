namespace CSVM.Flight.Weapons;

/// <summary>The pilot's spyglass switch, which the targeting input flips. <c>Hud.TargetHud</c> holds it.</summary>
public interface ISpyglassSwitch
{
    /// <summary>Whether the pilot has the spyglass armed.</summary>
    bool SpyglassOn { get; set; }
}
