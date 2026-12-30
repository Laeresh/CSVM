using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>
/// An outline in a view of the plane that paint stays inside of. It holds every surface seen inside it from there. What it
/// covers is worked out once for each plane and kept, and any thread may ask. One of under three points holds nothing.
/// </summary>
public sealed class PaintClip(PaintView view, IReadOnlyList<Vector2> outline)
{
    /// <summary>The most points a file may give one.</summary>
    public const int MostPoints = 512;

    private readonly Lock _gate = new();
    private readonly Dictionary<bool, (PaintedPlane Plane, IReadOnlyDictionary<PaintTarget, PaintMask> Cover)> _covers = new();

    public PaintView View { get; } = view;

    public IReadOnlyList<Vector2> Outline { get; } = outline;

    /// <summary>What of <paramref name="masks"/> lies inside <paramref name="cover"/>, one of <see cref="Cover"/>'s answers.</summary>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Cut(IReadOnlyDictionary<PaintTarget, PaintMask> masks, IReadOnlyDictionary<PaintTarget, PaintMask> cover) =>
        masks == cover ? cover
            : masks.Where(m => cover.ContainsKey(m.Key)).Select(m => (m.Key, Mask: Cut(m.Value, cover[m.Key])))
                .Where(m => m.Mask.Amounts.AsSpan().ContainsAnyExcept((byte)0)).ToDictionary(m => m.Key, m => m.Mask);

    /// <summary>The texels it holds, on the surfaces or on the skins they share. ⚠ Not to be written to. The first call takes up
    /// to some tenths of a second, and another one meanwhile waits for it.</summary>
    public IReadOnlyDictionary<PaintTarget, PaintMask> Cover(PaintedPlane plane, bool linked, CancellationToken stop = default)
    {
        lock (_gate)
        {
            if (!_covers.TryGetValue(linked, out var known) || known.Plane != plane)
            {
                _covers[linked] = known = (plane, PaintProjection.Polygon(plane, View, Outline, linked, cancel: stop));
            }

            return known.Cover;
        }
    }

    /// <summary>Whether a point of its view lies inside.</summary>
    public bool Has(Vector2 at)
    {
        bool inside = false;
        for (int i = 0, j = Outline.Count - 1; i < Outline.Count; j = i++)
        {
            Vector2 a = Outline[j], b = Outline[i];
            if ((b.Y > at.Y) != (a.Y > at.Y) && at.X < ((b.X - a.X) * (at.Y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>A mask with each amount lowered to the share another one gives its texel.</summary>
    internal static PaintMask Cut(PaintMask mask, PaintMask by)
    {
        var amounts = new byte[mask.Amounts.Length];
        var area = mask.Area.And(by.Area);
        for (int y = area.Y; y < area.Bottom; y++)
        {
            var from = mask.Row(area.X, y);
            var share = by.Row(area.X, y);
            int to = ((y - mask.Area.Y) * mask.Area.Width) + area.X - mask.Area.X;
            for (int x = 0; x < area.Width; x++)
            {
                amounts[to + x] = (byte)PlanePainter.Div255(from[x] * share[x]);
            }
        }

        return new PaintMask(mask.Area, amounts) { Colours = mask.Colours };
    }
}
