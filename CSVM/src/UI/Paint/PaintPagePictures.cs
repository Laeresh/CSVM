using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Draws the pictures by which the faction page (<c>scripts/livery-editor.html</c>) shows a shipped job. A plane has
/// four (<see cref="PaintPlates"/>), so the page can put its own colours on. ⚠ They show the original's skins under the paint and belong in
/// <see cref="ShippedPaint.Pictures"/> alone, which git ignores.</summary>
internal sealed partial class PaintPagePictures : Node
{
    /// <summary>The size of the paint screen's plane pictures, which the page draws at.</summary>
    public const int Wide = 358;
    public const int High = 335;

    private readonly PaintPlaneShots _shots;
    private readonly string _folder;
    private readonly Queue<string> _planes;

    /// <param name="id">The shipped job, in <see cref="PaintJobs.Shipped"/>.</param>
    /// <param name="folder">The job's own folder of pictures, whose old ones go.</param>
    public PaintPagePictures(GameData data, string dataRoot, string id, string folder)
    {
        _folder = folder;
        var job = PaintJobs.Shipped.Jobs.GetValueOrDefault(id) ?? throw new InvalidDataException($"the game ships no paint job {id}");
        _planes = new Queue<string>(job.Planes.Keys.Where(p => StockAirframes.IdOf(p) != null));
        GameFileCopy.TryDelete(folder);

        // Without decals, as the page shows no pattern's.
        AddChild(_shots = new PaintPlaneShots(data, dataRoot, (plane, colours) => new FactionPaint { Pattern = id, Colors = colours.ToList() }.Scheme(plane, _ => null)));
    }

    /// <summary>Draws one plane. Answers true once all are drawn, and at once where the engine draws nothing.</summary>
    public bool Step()
    {
        if (!_shots.Warmed())
        {
            return false;
        }

        if (!_planes.TryDequeue(out string? plane) || _shots.Plates(plane, new Vector2I(Wide, High)) is not { } plates)
        {
            return true;
        }

        Directory.CreateDirectory(_folder);
        foreach (var (plate, n) in plates.Select((p, n) => (p, n)))
        {
            File.WriteAllBytes(Path.Combine(_folder, $"{plane}_{n}.png"), PngWriter.EncodeRgba(Wide, High, plate));
        }

        return _planes.Count == 0;
    }

    /// <summary>The plane in the job and three colours, as <see cref="PaintPlaneShots.Shot"/> answers.</summary>
    internal byte[]? Shot(string plane, params int[][] colours) => _shots.Shot(plane, new Vector2I(Wide, High), colours);
}
