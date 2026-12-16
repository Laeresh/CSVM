using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>
/// The paint job of a plane built before the job arrived from its player's machine. The plane wears its
/// stand-in until the job is here. Then another thread makes the new skins, one is uploaded per frame, and
/// the plane takes them all together.
/// ⚠ Only for a <paramref name="builder"/> with <see cref="PlaneBuilder.ReserveCopies"/>, or the repaint would
/// divide the meshes of a plane in flight again.
/// </summary>
internal sealed class LatePaint(PlaneBuilder builder, FlightController controller, CustomPlaneDef plane, string node)
{
    private PlanePainter? _next;
    private Task<List<(string Skin, string? Surface, Image? Picture)>>? _pictures;
    private int _uploaded;

    /// <summary>One frame of it. True once the plane wears the job, or never will.</summary>
    public bool Step()
    {
        if (!GodotObject.IsInstanceValid(controller) || builder.Painter is not { } worn)
        {
            return true;
        }

        if (_next == null)
        {
            if (ReceivedPaint.Current.Has(plane.PaintHash!))
            {
                var next = worn.Successor(CustomPlaneBuild.PaintOn(plane, node));
                var surfaces = builder.Surfaces();
                _next = next;
                _pictures = Task.Run(() => next.Compose(surfaces));
            }

            return false;
        }

        if (!_pictures!.IsCompleted)
        {
            return false;
        }

        if (!_pictures.IsCompletedSuccessfully)
        {
            Log.Warn("world", $"[paint] {node} keeps its stand-in: {_pictures.Exception?.GetBaseException().Message}");
            return true;
        }

        if (_uploaded < _pictures.Result.Count)
        {
            var (skin, surface, picture) = _pictures.Result[_uploaded++];
            _next.Take(skin, surface, picture);
            return false;
        }

        builder.Wear(_next);
        (controller.Presentation.Scheme, controller.Presentation.Painter) = (_next.Scheme, _next);
        Log.Info("world", $"[paint] {node} of {controller.PilotName ?? controller.Name} repainted in its paint job {plane.PaintHash![..8]}");
        return true;
    }
}
