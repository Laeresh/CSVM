using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Hangar;

/// <summary>One zeppelin class's side view for the logbook's Zeppelin tab: its line drawing and each pixel's module.
/// The modules are <see cref="ZeppelinBlueprint.Compartments"/>' over its gas bags, 255 where none.</summary>
public sealed record ZeppelinSchematic(Image Lines, byte[] Modules, int Width, int Height)
{
    /// <summary>Every compartment washed in its module's colour blended into the paper, with a thin chalk edge between two.</summary>
    public Image Cells() => Paint(_ => true, wash: 0.45f, alpha: 217, edge: 1);

    /// <summary>Module <paramref name="module"/>'s compartments in its full colour with a heavy white edge.</summary>
    public Image Highlight(int module) => Paint(m => m == module, wash: 1f, alpha: 204, edge: 2);

    // Compartments picked by `lit`, in a colour `wash` of the module's and the rest the paper's, their edge `edge` pixels.
    private Image Paint(Func<int, bool> lit, float wash, byte alpha, int edge)
    {
        var rgba = new byte[Width * Height * 4];
        bool In(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && Modules[(y * Width) + x] is var m && m != 255 && lit(m);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = (y * Width) + x;
                if (!In(x, y))
                    continue;
                bool border = false;
                for (int d = 1; d <= edge && !border; d++)
                    border = !In(x - d, y) || !In(x + d, y) || !In(x, y - d) || !In(x, y + d)
                        || Modules[i] != Modules[(y * Width) + Math.Min(x + d, Width - 1)] || Modules[i] != Modules[(Math.Min(y + d, Height - 1) * Width) + x];
                var c = ZeppelinBlueprint.Colours[Modules[i]];
                for (int k = 0; k < 3; k++)
                    rgba[(i * 4) + k] = border ? (byte)235 : (byte)(255 * ((wash * c[k]) + ((1f - wash) * ZeppelinBlueprint.Paper[k])));
                rgba[(i * 4) + 3] = border ? (byte)230 : alpha;
            }
        }

        return Image.CreateFromData(Width, Height, false, Image.Format.Rgba8, rgba);
    }
}

/// <summary>
/// The Zeppelin tab's class drawings. A class's generated model, its kit parts placed on its mounts, is drawn from its
/// right side, nose right. It is drawn offscreen as <see cref="HangarBlueprint.Draw"/> draws a plane. The module
/// compartments of the logbook's generic cutaway are laid over the box of its gas bags, kept where the model covers.
/// A page asks <see cref="For"/> while it composes; the presentation renders the class asked for on its next frame
/// (<see cref="RenderWanted"/>) and recomposes once <see cref="TakeLanded"/> says one landed. With no renderer the
/// page keeps the generic cutaway.
/// </summary>
public static class ZeppelinBlueprint
{
    /// <summary>The picture's size in pixels, twice the cutaway's ship as drawn.</summary>
    public const int Width = 652;
    public const int Height = 208;

    /// <summary>The cutaway's compartments in its 640 by 204 drawing (data/logbook/blender/logbook_scene.py's COMPARTMENTS):
    /// a module, then the box's left, top, width and height. Its hull's box runs 20 to 620 by 17 to 173.</summary>
    internal static readonly (int Module, float X, float Y, float W, float H)[] Compartments =
    {
        (4, 20, 17, 150, 78), (4, 170, 17, 150, 78), (4, 320, 17, 150, 78), (4, 470, 17, 150, 78),
        (5, 20, 95, 110, 78), (3, 130, 95, 100, 45), (8, 130, 140, 100, 33), (0, 230, 95, 170, 78),
        (1, 400, 95, 70, 78), (7, 470, 95, 90, 45), (2, 470, 140, 90, 33), (6, 560, 95, 60, 78),
    };

    /// <summary>Each module's colour and the paper's, as the logbook scene's MODULE_COLOURS and BLUEPRINT.</summary>
    internal static readonly float[][] Colours =
    {
        new[] { 0.69f, 0.28f, 0.23f }, new[] { 0.79f, 0.54f, 0.17f }, new[] { 0.52f, 0.41f, 0.68f }, new[] { 0.60f, 0.29f, 0.29f },
        new[] { 0.56f, 0.68f, 0.42f }, new[] { 0.30f, 0.44f, 0.66f }, new[] { 0.80f, 0.73f, 0.27f }, new[] { 0.37f, 0.61f, 0.56f },
        new[] { 0.78f, 0.42f, 0.60f },
    };

    internal static readonly float[] Paper = { 0.141f, 0.314f, 0.478f };

    // TUNE: how much of the picture the hull's longer side fills.
    private const float Fill = 0.94f;
    private const int Tries = 3;

    private static readonly Dictionary<string, ZeppelinSchematic> Drawn = new();
    private static readonly Dictionary<string, int> Tried = new();
    private static string? _wanted;
    private static bool _landed;

    /// <summary>Class <paramref name="cls"/>'s drawing, or null until it is rendered; a miss asks for it.</summary>
    public static ZeppelinSchematic? For(string cls)
    {
        lock (Drawn)
        {
            if (Drawn.TryGetValue(cls, out var shot))
                return shot;
            if (Tried.GetValueOrDefault(cls) < Tries)
                _wanted = cls;
            return null;
        }
    }

    /// <summary>True once after a render landed, so a page composed before it composes again.</summary>
    public static bool TakeLanded()
    {
        lock (Drawn)
        {
            bool landed = _landed;
            _landed = false;
            return landed;
        }
    }

    /// <summary>Renders the class last asked for in a viewport under <paramref name="host"/>. Call it from a frame.</summary>
    public static void RenderWanted(Node host)
    {
        ArgumentNullException.ThrowIfNull(host);
        string? cls;
        lock (Drawn)
            (cls, _wanted) = (_wanted, null);
        if (cls == null)
            return;
        var shot = Render(host, cls);
        lock (Drawn)
        {
            if (shot == null)
            {
                Tried[cls] = Tried.GetValueOrDefault(cls) + 1;
                return;
            }

            // shortcut: keeps every class asked for, about 0.7 MB each; twenty classes fit.
            Drawn[cls] = shot;
            _landed = true;
        }
    }

    /// <summary>Each picture pixel's compartment module, 255 where none: the cutaway's compartments stretched over
    /// <paramref name="bag"/> (left, top, width, height in pixels), kept where <paramref name="covered"/> holds.</summary>
    internal static byte[] Modules(int width, int height, (float X, float Y, float W, float H) bag, Func<int, int, bool> covered)
    {
        var modules = new byte[width * height];
        Array.Fill(modules, (byte)255);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float u = 20f + ((x + 0.5f - bag.X) / bag.W * 600f), v = 17f + ((y + 0.5f - bag.Y) / bag.H * 156f);
                if (!covered(x, y))
                    continue;
                foreach (var c in Compartments)
                {
                    if (u >= c.X && u < c.X + c.W && v >= c.Y && v < c.Y + c.H)
                    {
                        modules[(y * width) + x] = (byte)c.Module;
                        break;
                    }
                }
            }
        }

        return modules;
    }

    // The class's model read bare, with no paint, rigging or wires, and drawn once.
    private static ZeppelinSchematic? Render(Node host, string cls)
    {
        if (DisplayServer.GetName() == "headless")
        {
            Log.Warn("ui", $"zeppelin blueprint: no renderer, so {cls} draws no side view");
            return null;
        }

        var gamez = new GameZ();
        if (new GeneratedModels.Builder(gamez).AddNamed(cls, cls, part => ZeppelinRigger.Shown(part), ZeppelinRigger.HullOf, ZeppelinRigger.ParentOf) is not { } root
            || new SceneBuilder(gamez, new TextureArchive(TextureSet.Empty)).BuildSubtree(gamez.Nodes[root], applyActive: true) is not { } model)
        {
            Log.Warn("ui", $"zeppelin blueprint: {cls} has no generated model, so it draws no side view");
            return null;
        }

        GeneratedModels.HideHullsOf(model);
        // The near model only: the mid and far stand-ins the rigger ranges out up close would draw over it.
        foreach (var part in model.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("logo_", StringComparison.Ordinal)
            || n.Name.ToString() is ZeppelinRigger.WiresPart or "mid" or "mid_deck" or "far"))
            AnimRuntime.SetSubtreeActive(part, false);

        var (bounds, bag, mid, perMetre) = (default(Aabb), default(Aabb), Vector3.Zero, 1f);
        var drawn = HangarBlueprint.Draw(host, model, Width, Height, $"the side view of {cls}", camera =>
        {
            bounds = HangarBlueprint.Bounds(model);
            bag = HangarBlueprint.Bounds(model, m => Under(m, model).StartsWith("envelope", StringComparison.Ordinal));
            mid = bounds.GetCenter();
            perMetre = Fill * Math.Min(Width / Math.Max(bounds.Size.Z, 0.1f), Height / Math.Max(bounds.Size.Y, 0.1f));
            camera.Size = Height / perMetre;
            camera.Near = HangarBlueprint.Clearance / 2f;
            camera.Far = HangarBlueprint.Clearance + bounds.Size.X + 1f;
            camera.LookAtFromPosition(new Vector3(bounds.End.X + HangarBlueprint.Clearance, mid.Y, mid.Z), new Vector3(bounds.Position.X, mid.Y, mid.Z), Vector3.Up);
            return bounds.Size.X;
        });
        if (drawn is not { } lines)
            return null;

        // From the right side the nose (-z) runs right and up is up.
        (float X, float Y) Pixel(float z, float y) => ((Width / 2f) + ((mid.Z - z) * perMetre), (Height / 2f) - ((y - mid.Y) * perMetre));
        var (left, top) = Pixel(bag.End.Z, bag.End.Y);
        var (right, foot) = Pixel(bag.Position.Z, bag.Position.Y);
        int across = Width * HangarBlueprint.PassScale;
        var modules = Modules(Width, Height, (left, top, right - left, foot - top),
            (x, y) => lines.Pass[((((y * HangarBlueprint.PassScale) * across) + (x * HangarBlueprint.PassScale)) * 4) + 3] >= 128);
        Log.Info("ui", $"zeppelin blueprint: drew {cls}'s side view, {bounds.Size.Z:0.0} by {bounds.Size.Y:0.0} m at {perMetre:0.00} px/m");
        return new ZeppelinSchematic(lines.Picture, modules, Width, Height);
    }

    // The name of the hull's child that holds `mesh`.
    private static string Under(Node mesh, Node model)
    {
        var node = mesh;
        while (node.GetParent() is { } parent && parent != model)
            node = parent;
        return node.Name;
    }
}
