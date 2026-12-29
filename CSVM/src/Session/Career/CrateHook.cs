using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Mech3.Anim;
using CSVM.Session.Campaign;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A strike's loose crate on its hook (D31), a mechanic of ours: the original ships no crate pickup. The crate stands by the
/// first dump (<see cref="MissionGenerator.WithCrate"/>). A plane hooks it as the rope-ladder pickup takes its man
/// (<see cref="LadderSwitch"/>, docs/org/ladderSwitch.md): level, inside a sensor over the crate, with the hook out. The hook
/// swings out (<see cref="Mooring.SwingHook"/>) as a level plane nears the sensor. The hooked crate hangs under the plane.
/// <see cref="Site"/> composes it as <c>Crate</c>; its <c>IsMet</c> reads <see cref="Carried"/>, and the director puts
/// <see cref="Cargo"/> into the hold. Module entry: docs/architecture/Session.md on src/Session/Career/CrateHook.cs.
/// </summary>
internal sealed class CrateHook
{
    /// <summary>Metres the hooked crate hangs under the plane's model.</summary>
    internal const float HangMetres = 6f;

    private static readonly int LastGoods = Enum.GetValues<GoodsKind>().Length - 1;

    private readonly Node3D _crate;
    private readonly AnimRuntime? _world;
    private readonly CareerTunes _tunes;
    private bool _hookOut;
    private bool _lost;

    /// <summary>The crate <paramref name="crate"/>, standing in the world; <paramref name="world"/> swings the hook.</summary>
    internal CrateHook(Node3D crate, AnimRuntime? world, CareerTunes tunes)
    {
        _crate = crate;
        _world = world;
        _tunes = tunes;
        Sensor = crate.GlobalPosition + (Vector3.Up * tunes.Sortie.CrateSensorHeight);
    }

    /// <summary>The crate's node, in the world until hooked, then under its carrier's model.</summary>
    internal Node3D Node => _crate;

    /// <summary>The middle of the hook's sensor, over where the crate stood.</summary>
    internal Vector3 Sensor { get; }

    /// <summary>The plane that hooked the crate, null before.</summary>
    internal FlightController? Carrier { get; private set; }

    /// <summary>Whether the crate hangs under a plane still in play: the secondary as the sortie ends.</summary>
    internal bool Carried => Carrier is { InPlay: true };

    /// <summary>Whether the hook is out.</summary>
    internal bool HookOut => _hookOut;

    /// <summary>Whether a plane wants its hook out: level, and within <see cref="SortieTunes.CrateHookOutRadius"/> of the sensor.</summary>
    internal static bool HookWanted(Vector3 plane, Basis attitude, Vector3 sensor, CareerTunes tunes) =>
        LadderSwitch.IsLevel(attitude) && LadderSwitch.WithinSensor(plane, sensor, tunes.Sortie.CrateHookOutRadius);

    /// <summary>Whether a plane hooks the crate: its hook out, level, and inside the sensor's sphere, the ladder's two tests.</summary>
    internal static bool Hooks(bool hookOut, Vector3 plane, Basis attitude, Vector3 sensor, CareerTunes tunes) =>
        hookOut && LadderSwitch.IsLevel(attitude) && LadderSwitch.WithinSensor(plane, sensor, tunes.Sortie.CrateSensorRadius);

    /// <summary>The hooked crate's cargo: one crate of a goods kind drawn on <see cref="MissionGenerator.CrateStream"/> past the
    /// share's draw, pure in the contract's seed.</summary>
    internal static Dictionary<GoodsKind, int> Cargo(ulong contractSeed) =>
        new() { [(GoodsKind)CareerDice.For(contractSeed, MissionGenerator.CrateStream).Range(1, 0, LastGoods)] = 1 };

    /// <summary>One step over the humans' planes in <paramref name="rigs"/>: the hook out or in to match, and the crate hooked by the
    /// first plane that qualifies. A carrier down loses the crate, and the step answers the HUD line saying so; else null.</summary>
    internal string? Step(IReadOnlyList<PlayerRig> rigs)
    {
        if (Carrier != null)
        {
            if (Carrier.InPlay || _lost)
            {
                return null;
            }

            _lost = true;
            _crate.Visible = false;
            Log.Info("core", $"career: {Carrier.Name} is down, the hooked crate is lost with it");
            return Lines.Text("career_flight.the_crate_is_lost");
        }

        bool wanted = false;
        for (int i = 0; i < rigs.Count && !wanted; i++)
        {
            wanted = rigs[i].Controller is { InPlay: true } p && HookWanted(p.WorldPosition, p.Attitude, Sensor, _tunes);
        }

        if (wanted != _hookOut)
        {
            _hookOut = wanted;
            int played = _world == null ? 0 : Mooring.SwingHook(_world, wanted);
            Log.Info("core", $"career: the crate hook swings {(wanted ? "out" : "in")} ({played} definition(s))");
        }

        FlightController? plane = null;
        for (int i = 0; i < rigs.Count && plane == null; i++)
        {
            plane = rigs[i].Controller is { InPlay: true } p && Hooks(_hookOut, p.WorldPosition, p.Attitude, Sensor, _tunes) ? p : null;
        }

        if (plane == null)
        {
            return null;
        }

        Carrier = plane;
        var under = (Node3D?)plane.PlaneModel ?? plane;
        _crate.GetParent()?.RemoveChild(_crate);
        under.AddChild(_crate);
        _crate.Transform = new Transform3D(Basis.Identity, Vector3.Down * HangMetres);
        // A line up to the plane, so the crate reads as hung rather than floating.
        _crate.AddChild(new MeshInstance3D
        {
            Name = "hook_line",
            Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = HangMetres, RadialSegments = 6, Rings = 1 },
            Position = Vector3.Up * (HangMetres * 0.5f),
        });
        // The objective's own SECONDARY COMPLETE line tells the pilot.
        Log.Info("core", $"career: {plane.Name} hooks the crate at ({plane.WorldPosition.X:0},{plane.WorldPosition.Y:0},{plane.WorldPosition.Z:0}), {plane.WorldPosition.DistanceTo(Sensor):0} m from the sensor's middle");
        return null;
    }
}
