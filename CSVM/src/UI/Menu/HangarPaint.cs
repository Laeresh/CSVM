using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.UI.Menu;

/// <summary>One row of a paint list: an original pattern's index, or a paint job's id over the stock pattern.</summary>
public readonly record struct PaintChoice(int Pattern, string? Job = null);

/// <summary>The paint rules over any <see cref="CustomPlaneDef"/>, with no state of their own.
/// <see cref="HangarFeature"/> paints its scratch plane through them and the career's refit an owned one.</summary>
public static class HangarPaint
{
    /// <summary>The paint patterns <paramref name="airframe"/> may wear, as record indices, from the pattern
    /// table's own availability masks. With no table loaded every pattern is offered, the hangar's
    /// missing-data idiom rather than an empty list.</summary>
    public static IReadOnlyList<int> WearablePatterns(int airframe)
    {
        var roster = new List<int>();
        for (int pattern = 0; pattern < HangarPaintTables.PatternCount; pattern++)
        {
            if (HangarPaintTables.Default.Available(pattern, airframe))
            {
                roster.Add(pattern);
            }
        }

        return roster;
    }

    /// <summary>Selects a paint pattern, copying its six colour/shade defaults over the plane's own and
    /// touching nothing else, which is all the original's SET handler does.</summary>
    public static bool SetPattern(CustomPlaneDef plane, int pattern) => SetPaint(plane, new PaintChoice(pattern));

    /// <summary>The paint list a build is offered: the original patterns its airframe may wear, then the
    /// <paramref name="jobs"/> that cover the plane it flies as.</summary>
    public static IReadOnlyList<PaintChoice> PaintPicks(CustomPlaneDef plane, PaintJobs jobs)
    {
        ArgumentNullException.ThrowIfNull(plane);
        ArgumentNullException.ThrowIfNull(jobs);
        return WearablePatterns(plane.Airframe).Select(p => new PaintChoice(p))
            .Concat(jobs.For(plane.FlownNode(ModPlanes.Current)).Select(id => new PaintChoice(CustomPlaneDef.StockPattern, id))).ToList();
    }

    /// <summary>The paint a build wears. One that names a missing job wears Fortune and stands on it here.</summary>
    public static PaintChoice PaintOf(CustomPlaneDef plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        return plane.PaintJob != null && PaintJobs.Current.Covering(plane.PaintJob, plane.FlownNode(ModPlanes.Current)) is { } id
            ? new PaintChoice(CustomPlaneDef.StockPattern, id)
            : new PaintChoice(plane.PaintPattern);
    }

    /// <summary>Puts <paramref name="pick"/> on a build with its default colours and decals. The paint it wears already
    /// changes nothing, so a build keeps naming a missing job until another paint is picked.</summary>
    public static bool SetPaint(CustomPlaneDef plane, PaintChoice pick)
    {
        if (PaintOf(plane) == pick)
        {
            return false;
        }

        if (pick.Job == null)
        {
            plane.LoadPatternDefaults(pick.Pattern);
        }
        else if (PaintJobs.Current.Jobs.TryGetValue(pick.Job, out var job))
        {
            plane.WearJob(pick.Job, job);
        }

        return true;
    }

    /// <summary>A paint's name in the list: the job's own, or the pattern's (<see cref="PatternLabel"/>).</summary>
    public static string PaintLabel(UiStrings strings, PaintChoice pick) =>
        pick.Job != null && PaintJobs.Current.Jobs.TryGetValue(pick.Job, out var job) ? job.Name : PatternLabel(strings, pick.Pattern);

    /// <summary>Picks a paint slot's swatch row, which resets the slot's shade to that row's default.</summary>
    public static bool SetColour(CustomPlaneDef plane, int slot, int colour)
    {
        ArgumentNullException.ThrowIfNull(plane);
        if (slot < 0 || slot >= HangarPaintTables.Slots || plane.PaintColours[slot] == colour)
        {
            return false;
        }

        plane.SetPaintColour(slot, colour);
        return true;
    }

    /// <summary>Picks a paint slot's shade within its colour's ramp.</summary>
    public static bool SetShade(CustomPlaneDef plane, int slot, int shade)
    {
        ArgumentNullException.ThrowIfNull(plane);
        if (slot < 0 || slot >= HangarPaintTables.Slots)
        {
            return false;
        }

        int count = Math.Max(1, HangarPaintTables.Default.ShadeCount(plane.PaintColours[slot]));
        int next = Math.Clamp(shade, 0, count - 1);
        if (plane.PaintShades[slot] == next)
        {
            return false;
        }

        plane.PaintShades[slot] = next;
        return true;
    }

    /// <summary>Sets a decal slot (0 nose, 1 tail, 2 wing) to a texture of the 00-49 set.</summary>
    public static bool SetDecal(CustomPlaneDef plane, int slot, int decal)
    {
        ArgumentNullException.ThrowIfNull(plane);
        int next = Math.Clamp(decal, 0, HangarPaintTables.DecalCount - 1);
        bool own = slot is >= 0 and < HangarPaintTables.Slots && plane.CustomDecals[slot] != null;
        if (Decal(plane, slot) == next && !own)
        {
            return false;
        }

        if (own)
        {
            plane.CustomDecals[slot] = null;
        }

        switch (slot)
        {
            case 0: plane.NoseDecal = next; break;
            case 1: plane.TailDecal = next; break;
            default: plane.WingDecal = next; break;
        }

        return true;
    }

    /// <summary>Puts a player's own picture (<see cref="Mech3.Paint.DecalPixels"/>) on a decal slot of <paramref name="plane"/>, over
    /// its index.</summary>
    public static bool SetCustomDecal(CustomPlaneDef plane, int slot, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(plane);
        ArgumentNullException.ThrowIfNull(pixels);
        pixels = Mech3.Paint.DecalPixels.Shared(pixels);
        if (slot is < 0 or >= HangarPaintTables.Slots || ReferenceEquals(plane.CustomDecals[slot], pixels))
        {
            return false;
        }

        plane.CustomDecals[slot] = pixels;
        return true;
    }

    /// <summary>One decal slot's texture index, or <see cref="CustomPlaneDef.KeepDecal"/>.</summary>
    public static int Decal(CustomPlaneDef plane, int slot)
    {
        ArgumentNullException.ThrowIfNull(plane);
        return slot switch
        {
            0 => plane.NoseDecal,
            1 => plane.TailDecal,
            _ => plane.WingDecal,
        };
    }

    /// <summary>A pattern's name as the paint list prints it.</summary>
    public static string PatternLabel(UiStrings strings, int pattern)
    {
        ArgumentNullException.ThrowIfNull(strings);
        string name = HangarPaintTables.Default.PatternName(pattern);
        return strings.Text(3425 + pattern, name.Length == 0 ? $"pattern {pattern}" : name.ToUpperInvariant());
    }
}
