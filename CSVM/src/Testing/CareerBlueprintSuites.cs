using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.UI.Hangar;
using Godot;

namespace CSVM.Testing;

/// <summary>The refit blueprint's offscreen top view (<see cref="HangarBlueprint"/>), rendered in the suite's frame as
/// the presentation renders it after a page asks.</summary>
internal static class CareerBlueprintSuites
{
    [Suite("career-blueprint",
        "the refit blueprint draws the Bloodhawk, whose engine is at its back, and the Fury from straight above as white lines on a clear ground, "
        + "with no hangar stage open: the lines span the picture's larger side as framed and cover "
        + "less than a fifth of it, the engine pin stands on a drawn line behind the middle on the Bloodhawk and ahead of it on the Fury, every gun "
        + "pair and pylon lands inside the picture with the left wing's pylons left of the right's, and the pictures are saved to the run's scratch")]
    internal static void CareerBlueprint(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        foreach (var (node, aft) in new[] { ("player_bhawk", true), ("player_fury", false) })
        {
            int airframe = StockAirframes.Nodes.ToList().IndexOf(node);
            var pose = new HangarPreviewPose(airframe, 2, 1, 0, default, default, default, 0, 0, 0);
            ctx.Check(HangarBlueprint.For(pose) == null, $"{node}: the first ask finds no picture and asks for one");
            HangarBlueprint.RenderWanted(ctx.Host, ctx.Data);
            if (HangarBlueprint.For(pose) is not { Picture: { } picture } shot)
            {
                ctx.Check(false, $"{node}: the top view rendered");
                continue;
            }

            ctx.Check(HangarBlueprint.TakeLanded(), $"{node}: the render landing is reported");
            byte[] pixels = picture.GetData();
            int w = picture.GetWidth(), h = picture.GetHeight();
            bool Lit(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && pixels[(((y * w) + x) * 4) + 3] != 0;
            var lit = Enumerable.Range(0, w * h).Where(i => pixels[(i * 4) + 3] != 0).ToList();
            int x0 = lit.Min(i => i % w), x1 = lit.Max(i => i % w), y0 = lit.Min(i => i / w), y1 = lit.Max(i => i / w);
            float span = System.Math.Max((x1 - x0) / (float)w, (y1 - y0) / (float)h);
            ctx.Check(w == HangarBlueprint.Width && h == HangarBlueprint.Height && span > 0.85f && lit.Count < w * h / 5,
                $"{node}: {lit.Count} line pixels spanning {span:P0} of the {w}x{h} picture");

            var pins = shot.Pins(2, 1);
            var engine = pins.Engines.FirstOrDefault();
            // The hub lies under the spinner's outline, a few pixels to a pin's head from it.
            bool onLine = Enumerable.Range(-20, 41).Any(dy => Enumerable.Range(-20, 41).Any(dx => Lit((int)engine.X + dx, (int)engine.Y + dy)));
            ctx.Check(pins.Engines.Count == 1 && onLine && (engine.Y > h / 2f) == aft,
                $"{node}: the engine pin at {engine} stands on a line {(aft ? "behind" : "ahead of")} the middle");
            bool Inside((float X, float Y) p) => p.X >= 0f && p.Y >= 0f && p.X < w && p.Y < h;
            ctx.Check(pins.Guns.All(g => g.Count == 2 && g.All(Inside)) && pins.LeftWing.Concat(pins.RightWing).All(p => Inside(p.At))
                && pins.LeftWing.Max(p => p.At.X) < pins.RightWing.Min(p => p.At.X),
                $"{node}: every muzzle and pylon lands in the picture, the left wing's left of the right's: guns {string.Join("; ", pins.Guns.Select(g => string.Join(" ", g)))}, left {string.Join(" ", pins.LeftWing.Select(p => p.At))}, right {string.Join(" ", pins.RightWing.Select(p => p.At))}");
            string dir = Path.Combine(ctx.ScratchDir, "career-blueprint");
            Directory.CreateDirectory(dir);
            picture.SavePng(Path.Combine(dir, node + ".png"));
        }
    }
}
