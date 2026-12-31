using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The ground a generated world's features took (<see cref="GeneratedWorld.Grid.Taken"/>). A later placer keeps off them
/// without knowing which they are. The grid enters a pass's features once the pass is done, so a rejected one never enters.
/// Within its own pass a placer keeps its features apart itself. Pads, rivers and the rail have records of their own.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/TakenGround.cs.
/// </summary>
internal sealed class TakenGround
{
    /// <summary>A place people built, which says where it stands and leaves the clearance to whoever asks.</summary>
    internal interface IPlace
    {
        /// <summary>The world box holding all of the place's ground, which a feature that must not join it stays out of.</summary>
        Rect2 Bounds { get; }

        /// <summary>Whether it is a town, which a hideout keeps far from; a lone farm or barn is none.</summary>
        bool IsTown { get; }

        /// <summary>Metres from a world point to what the place built, 0 inside it. Everything built lies in <see cref="Bounds"/>.</summary>
        float Distance(Vector2 p);
    }

    /// <summary>The settlements and coal towns.</summary>
    public List<IPlace> Places { get; } = new();

    /// <summary>Plots nothing may be laid on, their clearance inside their outline: the camps' ground, then the farms' too.</summary>
    public List<GeneratedFarms.Plot> Kept { get; } = new();

    /// <summary>Plots a lane may cross and nothing else may be laid on: the camps' tracks, then every lane.</summary>
    public List<GeneratedFarms.Plot> Crossed { get; } = new();

    /// <summary>The survey grid's fields and tracks, their clearance inside their outline, entered where valley farms or camps
    /// may lie beside them. Not among <see cref="Kept"/>, since a tree belt stands on a survey field.</summary>
    public GeneratedFarms.PlotIndex Survey { get; } = new();

    /// <summary>Whether a world point lies in a place or nearer than <paramref name="metres"/> to one, <paramref name="except"/> aside.</summary>
    public bool Near(Vector2 p, float metres, IPlace? except = null)
    {
        foreach (var place in Places)
        {
            // The box is the cheap test: this runs for every sample of every field.
            if (!ReferenceEquals(place, except) && place.Bounds.Grow(metres).HasPoint(p) && place.Distance(p) is var d && (d < metres || d <= 0f))
                return true;
        }
        return false;
    }

    /// <summary>Whether a world point lies on a kept or crossed plot or nearer than <paramref name="metres"/> to one's sides,
    /// <paramref name="except"/> aside.</summary>
    public bool OnPlot(Vector2 p, float metres, IReadOnlyList<GeneratedFarms.Plot>? except = null)
    {
        // shortcut: a scan of every plot, for the few thousand points a tree belt asks; index the plots by quad before a hot loop asks.
        foreach (var plots in new[] { Kept, Crossed })
        {
            foreach (var plot in plots)
            {
                if (plot.Bounds.Grow(metres).HasPoint(p) && plot.Depth(p.X, p.Y) > -metres && !(except?.Any(e => ReferenceEquals(e, plot)) ?? false))
                    return true;
            }
        }
        return false;
    }
}
