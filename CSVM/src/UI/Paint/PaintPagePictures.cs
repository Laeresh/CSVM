using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Hangar;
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

    private static readonly int[] Black = new int[3];
    private static readonly int[] White = { 255, 255, 255 };

    private readonly HangarPreviewStage _stage;
    private readonly string _id;
    private readonly string _folder;
    private readonly Queue<string> _planes;
    private string _plane = string.Empty;
    private int[][] _colours = { Black, Black, Black };

    /// <param name="id">The shipped job, in <see cref="PaintJobs.Shipped"/>.</param>
    /// <param name="folder">The job's own folder of pictures, whose old ones go.</param>
    public PaintPagePictures(GameData data, string dataRoot, string id, string folder)
    {
        (_id, _folder) = (id, folder);
        var job = PaintJobs.Shipped.Jobs.GetValueOrDefault(id) ?? throw new InvalidDataException($"the game ships no paint job {id}");
        _planes = new Queue<string>(job.Planes.Keys.Where(p => StockAirframes.IdOf(p) != null));
        GameFileCopy.TryDelete(folder);
        _stage = HangarPreviewStage.Open(data, dataRoot, () => Dressed(_plane, _colours)) ?? throw new InvalidDataException("the game data holds no planes");
        _stage.Size = new Vector2I(Wide, High);
        _stage.Orbit.Still = true;
        AddChild(_stage);
    }

    /// <summary>Draws one plane. Answers true once all are drawn, and at once where the engine draws nothing.</summary>
    public bool Step()
    {
        // It draws the stock planes once before the first picture, and they would stand in it.
        if (_stage.Warming)
        {
            _stage.Step(0f, 0f, 0f);
            return false;
        }

        if (!_planes.TryDequeue(out string? plane))
        {
            return true;
        }

        if (Shot(plane, Black, Black, Black) is not { } black)
        {
            return true;
        }

        var white = new[] { Shot(plane, White, Black, Black)!, Shot(plane, Black, White, Black)!, Shot(plane, Black, Black, White)! };
        Directory.CreateDirectory(_folder);
        foreach (var (plate, n) in PaintPlates.Of(black, white).Select((p, n) => (p, n)))
        {
            File.WriteAllBytes(Path.Combine(_folder, $"{plane}_{n}.png"), PngWriter.EncodeRgba(Wide, High, plate));
        }

        return _planes.Count == 0;
    }

    /// <summary>The plane in the job and three colours, RGBA8 with the rows top-down, or null where the engine draws nothing.</summary>
    internal byte[]? Shot(string plane, params int[][] colours)
    {
        (_plane, _colours) = (plane, colours);
        var pose = new HangarPreviewPose(StockAirframes.IdOf(plane)!.Value, 0, 0, CustomPlaneDef.StockPattern, default, default, default, 0, 0, 0);
        if (_stage.Shown == pose)
        {
            _stage.Repaint();
        }
        else
        {
            _stage.Show(pose);
            _stage.Step(0f, 0f, 0f);

            // The engine moves what it draws at the end of the frame, after the pictures.
            foreach (var node in _stage.FindChildren("*", nameof(Node3D), recursive: true, owned: false).Cast<Node3D>())
            {
                node.ForceUpdateTransform();
            }
        }

        _stage.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        RenderingServer.ForceDraw(false);
        if (_stage.GetTexture().GetImage() is not { } image || image.IsEmpty())
        {
            return null;
        }

        image.Convert(Image.Format.Rgba8);
        return image.GetData();
    }

    // Without decals, as the page shows no pattern's.
    private PaintScheme Dressed(string plane, int[][] colours) => new FactionPaint { Pattern = _id, Colors = colours.ToList() }.Scheme(plane, _ => null);
}
