using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using CSVM.UI.Hangar;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Takes pictures of planes on a <see cref="HangarPreviewStage"/> of its own, one after another.</summary>
internal sealed partial class PaintPlaneShots : Node
{
    private static readonly int[] Black = new int[3];
    private static readonly int[] White = { 255, 255, 255 };

    private readonly HangarPreviewStage _stage;
    private string _plane = string.Empty;
    private int[][] _colours = { Black, Black, Black };

    /// <param name="dress">What a plane wears in three colours.</param>
    /// <param name="side">The side it is seen from, or null for the hangar's first view.</param>
    public PaintPlaneShots(GameData data, string dataRoot, Func<string, int[][], PaintScheme> dress, HangarPreviewSide? side = null)
    {
        _stage = HangarPreviewStage.Open(data, dataRoot, () => dress(_plane, _colours)) ?? throw new InvalidDataException("the game data holds no planes");
        _stage.Orbit.Still = true;
        if (side is { } from)
        {
            _stage.FitsBoxes = true;
            _stage.Orbit.Look(from);
            _stage.Orbit.Advance(HangarPreviewCamera.SwingSeconds);
        }

        AddChild(_stage);
    }

    /// <summary>Whether a picture can be taken now. The stage draws the stock planes once before the first, and they would stand in it.</summary>
    public bool Warmed()
    {
        if (!_stage.Warming)
        {
            return true;
        }

        _stage.Step(0f, 0f, 0f);
        return false;
    }

    /// <summary>The plane's picture as <see cref="PaintPlates"/>, for any colours, or null where the engine draws nothing.</summary>
    public byte[][]? Plates(string plane, Vector2I size)
    {
        if (Shot(plane, size, Black, Black, Black) is not { } black)
        {
            return null;
        }

        var white = new[] { Shot(plane, size, White, Black, Black)!, Shot(plane, size, Black, White, Black)!, Shot(plane, size, Black, Black, White)! };
        return PaintPlates.Of(black, white);
    }

    /// <summary>The plane in three colours, RGBA8 with the rows top-down, or null where the engine draws nothing.</summary>
    internal byte[]? Shot(string plane, Vector2I size, params int[][] colours)
    {
        (_plane, _colours, _stage.Size) = (plane, colours, size);
        var pose = PaintPlaneView.PoseOf(plane);
        if (_stage.Shown == pose)
        {
            _stage.Repaint();
        }
        else
        {
            _stage.Show(pose);
        }

        _stage.Step(0f, 0f, 0f);

        // The engine moves what it draws at the end of the frame, after the pictures.
        foreach (var node in _stage.FindChildren("*", nameof(Node3D), recursive: true, owned: false).Cast<Node3D>())
        {
            node.ForceUpdateTransform();
        }

        _stage.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        RenderingServer.ForceDraw(false);
        var image = _stage.GetTexture().GetImage();
        _stage.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        if (image == null || image.IsEmpty())
        {
            return null;
        }

        image.Convert(Image.Format.Rgba8);
        return image.GetData();
    }
}
