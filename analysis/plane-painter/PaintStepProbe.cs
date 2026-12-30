using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using Godot;

namespace CSVM.Testing;

/// <summary>Throwaway measurement of one brush step on the flat view: the dab into the document, the tint and the mipmaps of
/// its area, and the upload. Not compiled here; copy it into CSVM/src/Testing, build and run as FINDINGS.md says.</summary>
internal static class PaintStepProbe
{
    [Suite("probe-paint-step", "throwaway: what one 256x256 brush step costs on the flat view")]
    internal static void Step(TestContext ctx)
    {
        bool optimised = !typeof(PaintPicture).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false).Cast<DebuggableAttribute>().Any(a => a.IsJITOptimizerDisabled);
        ctx.Note($"code optimised={optimised}, {System.Environment.ProcessorCount} threads");
        foreach (var (w, h) in new[] { (1024, 512), (4096, 1024) })
        {
            var bm = Noise(w / 4, h / 4);
            var job = new PaintJob { Name = "Probe", Scale = 4 };
            job.Planes["probe"] = new PaintJobPlane { Base = "FORTUNE" };
            var doc = new PaintDocument(job, "probe", (_, _) => bm);
            doc.AddSkin("probe", w / 4, h / 4);
            var target = new PaintTarget("probe");
            byte[][] colours = { new byte[] { 200, 10, 60 }, new byte[] { 20, 90, 60 }, new byte[] { 220, 210, 60 } };
            var picture = new PaintPicture(doc.Finished(target), colours);
            foreach (var layer in new[] { PaintLayer.Zones, PaintLayer.Paint, PaintLayer.Shading })
            {
                var all = new double[3][];
                for (int k = 0; k < 3; k++)
                {
                    all[k] = new double[300];
                }

                var brush = (layer == PaintLayer.Zones ? PaintBrush.Zone(1) : new PaintBrush(layer, 40, 40, 40)) with { Size = 256, Hardness = 0.5 };
                for (int i = -50; i < 300; i++)
                {
                    // Each dab is a stroke of its own, undone after it, since a stroke never paints a texel twice as strong.
                    doc.Begin(brush);
                    RenderingServer.ForceSync();
                    long start = Stopwatch.GetTimestamp();
                    var changes = doc.Dab(target, 128 + ((i + 50) * 37 % (w - 256)), 128 + ((i + 50) * 23 % (h - 256)));
                    double dab = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    foreach (var change in changes)
                    {
                        picture.Update(doc.Finished(target), colours, change.Area);
                    }

                    double sent = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    RenderingServer.ForceSync();
                    ctx.Check(changes.Count > 0, $"dab {i} changes the skin");
                    if (i >= 0)
                    {
                        (all[0][i], all[1][i], all[2][i]) = (dab, sent, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    }

                    doc.End();
                    foreach (var change in doc.Undo())
                    {
                        picture.Update(doc.Finished(target), colours, change.Area);
                    }
                }

                string Of(double[] t)
                {
                    Array.Sort(t);
                    return F($"{t[150]:0.00} / {t[285]:0.00} / {t[299]:0.00}");
                }

                ctx.Note($"{w}x{h} {layer}: dab {Of(all[0])}, with the main thread's part {Of(all[1])}, with the upload done {Of(all[2])} ms (median / 95 % / worst of 300)");
            }
        }
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static PaintBitmap Noise(int w, int h)
    {
        var random = new Random(3);
        byte[] Fill(int count)
        {
            var data = new byte[count];
            random.NextBytes(data);
            return data;
        }

        return new PaintBitmap { Width = w, Height = h, Shading = Fill(w * h * 3), Slot1 = Fill(w * h), Slot2 = Fill(w * h), Slot3 = Fill(w * h), Overlay = Fill(w * h * 4), HasOverlay = true };
    }
}
