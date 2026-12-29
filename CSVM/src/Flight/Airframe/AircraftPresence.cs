using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>Whether one aircraft is there for the rest of the session, in the places that hold it as state. Those
/// are the airframe drawn, its body on the aircraft collision layer, and its world-positioned loops.
/// Everything else asks <see cref="AircraftLifecycle.InPlay"/>. ⚠ The aircraft writes none of these itself, or
/// a downed or inert one comes back by halves.
/// Module entry: docs/architecture/Flight.md on src/Flight/Airframe/AircraftPresence.cs.</summary>
public sealed class AircraftPresence
{
    private readonly AircraftLifecycle _lifecycle;
    private readonly AircraftPresentation _presentation;
    private readonly AircraftWeapons _weapons;
    private readonly SeatModes _modes;

    public AircraftPresence(
        AircraftLifecycle lifecycle, AircraftPresentation presentation, AircraftWeapons weapons, SeatModes modes)
    {
        _lifecycle = lifecycle;
        _presentation = presentation;
        _weapons = weapons;
        _modes = modes;
    }

    /// <summary>The visible aircraft model, null for a rig built without one.</summary>
    public Node3D? Model { get; set; }

    /// <summary>The airframe's physics body, null until the aircraft enters the tree or where no collider
    /// boxes could be derived.</summary>
    public AircraftBody? Body { get; set; }

    /// <summary>Whether a weapon may reach this aircraft: in play and not in a race.</summary>
    public bool Shootable => _lifecycle.InPlay && !_modes.Racing;

    /// <summary>Holds the aircraft out of the session or puts it back, answering whether that changed
    /// anything.</summary>
    public bool SetInert(bool value)
    {
        if (!_lifecycle.SetInert(value))
            return false;
        if (value)
            StopPositionalLoops();
        Apply();
        return true;
    }

    /// <summary>Writes the drawn state and the body's layer from the lifecycle. Call it wherever a piece that
    /// carries the state comes (back) into existence.</summary>
    public void Apply()
    {
        // ⚠ Hide the pivot, never the model root. That root is the airframe's own archive node and
        // its visibility is the ACTIVE bit a hookup definition reads.
        // Decode: docs/formats/anim-definitions/cutscenes.md.
        if (_presentation.ShakePivot != null)
            _presentation.ShakePivot.Visible = _lifecycle.InPlay;
        // The crash paths hide the airframe itself, which is a death state rather than presence.
        // Coming back into play is what undoes it.
        if (Model != null && _lifecycle.InPlay)
            Model.Visible = true;
        // A race keeps every body off the layer for the whole session. That one rule stops a ram from
        // either side of the pair, and the contact resolver never learns of it.
        Body?.SetHittable(Shootable);
    }

    /// <summary>Draws the aircraft for a film that poses it, in play or not. <see cref="Apply"/> ends it.</summary>
    public void ShowStaged()
    {
        if (_presentation.ShakePivot != null)
            _presentation.ShakePivot.Visible = true;
        if (Model != null)
            Model.Visible = true;
    }

    /// <summary>The airframe is gone. The pivot stays drawn, so what hangs beside the model does too.</summary>
    public void HideModel()
    {
        if (Model != null)
            Model.Visible = false;
    }

    /// <summary>A downed aircraft soaks no rounds and blocks no sweep.</summary>
    public void LeaveLayer() => Body?.SetHittable(false);

    /// <summary>Every world-positioned loop this aircraft owns, stopped now. A downed or inert host takes no
    /// further tick, so a turret's unexpired lease or a held gun loop would sound until the session ends.
    /// The next live tick restarts whatever is still wanted.</summary>
    public void StopPositionalLoops()
    {
        foreach (var turret in _weapons.Turrets)
            turret.Voice?.Stop();
        _presentation.EngineAudio?.Stop();
        _presentation.WeaponAudio?.Stop();
        // The pilot's own flat loops too: an inert aircraft's _Process no longer steps them, so they
        // would drone on. Back in play, FlightAudio.Update restarts them.
        _presentation.Audio?.SetOutOfFlight(true);
        _presentation.Audio?.StopGunLoop();
        _presentation.Audio?.StopNitroLoop();
    }
}
