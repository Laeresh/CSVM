using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.UI.Paint;
using Godot;

namespace CSVM.Testing;

/// <summary>Throwaway: drives the 3D view of the running paint editor by input events over real frames. It times a stroke from
/// the mouse's move to the frame that shows it, stresses the projections, and takes captures. Not compiled here: FINDINGS.md
/// says how to run it.</summary>
internal sealed partial class PaintEditorProbe : Node
{
    private readonly PaintEditor _editor;
    private readonly string _mode = System.Environment.GetEnvironmentVariable("CSVM_PROBE_MODE") ?? string.Empty;
    private readonly string _dir = System.Environment.GetEnvironmentVariable("CSVM_PROBE_OUT")!;
    private readonly StreamWriter _log;
    private IEnumerator<int>? _run;
    private int _wait = 20;

    public PaintEditorProbe(PaintEditor editor)
    {
        _editor = editor;
        Directory.CreateDirectory(_dir);
        _log = new StreamWriter(new FileStream(Path.Combine(_dir, $"editor-{_mode}.txt"), FileMode.Append, System.IO.FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        ProcessPriority = 100;
    }

    private PaintWorkbench Bench => _editor.Bench;

    private PaintDocument Document => Bench.Document!;

    private PaintView View => Bench.Plane.View!;

    private PaintedPlane Plane => Bench.Plane.Faces!;

    private string Title => F($"{_editor.Session!.Id} ({string.Join(" ", Document.Targets.Where(t => t.Surface == null).Select(t => $"{Document.Finished(t).Width}x{Document.Finished(t).Height}").Distinct())})");

    public override void _Process(double delta)
    {
        if (--_wait > 0)
        {
            return;
        }

        _run ??= (_mode switch { "make" => Make(), "latency" => Latency(), "stress" => Stress(), "texel" => Texel(), _ => Captures() }).GetEnumerator();
        try
        {
            if (_run.MoveNext())
            {
                _wait = _run.Current;
                return;
            }
        }
        catch (Exception e)
        {
            _log.WriteLine(e);
        }

        _log.Dispose();
        GetTree().Quit();
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static string Times(List<double> times)
    {
        times.Sort();
        return F($"median {times[times.Count / 2]:0.0}, p90 {times[times.Count * 9 / 10]:0.0}, max {times[^1]:0.0} ms");
    }

    private IEnumerable<int> Make()
    {
        var store = new PaintJobStore(PaintJobs.Current.Folder!);
        foreach (var stock in AirframeRegistry.Stock)
        {
            var job = new PaintJob { Name = stock.DisplayName, Scale = 4, Colors = new[] { new byte[] { 200, 40, 30 }, new byte[] { 30, 60, 160 }, new byte[] { 230, 230, 220 } } };
            job.Planes[stock.Node] = new PaintJobPlane { Base = "FORTUNE" };
            _log.WriteLine(store.Add(job));
        }

        yield break;
    }

    private void Send(InputEvent @event) => Bench.Plane.Frame.EmitSignal(Control.SignalName.GuiInput, @event);

    private void Press(Vector2 at) => Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true, Position = at });

    private void Move(Vector2 at, bool down = true) => Send(new InputEventMouseMotion { ButtonMask = down ? MouseButtonMask.Left : 0, Position = at });

    private void Release(Vector2 at) => Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at });

    private void Turn(float x, float y) => Send(new InputEventMouseMotion { ButtonMask = MouseButtonMask.Middle, Relative = new Vector2(x, y) });

    private void Ink(byte r, byte g, byte b, int size) => (Bench.Pen.Colour, Bench.Pen.Ink, Bench.Pen.Size, Bench.Pen.Hardness) = ((r, g, b), PaintInk.Paint, size, 80);

    private void Choose(PaintTool tool) => Bench.Tools.Pick(tool);

    // The longest way over paint all along that starts off a wing and ends on one.
    private (Vector2 From, Vector2 To)? Seam()
    {
        var view = View;
        var seen = new List<(Vector2 At, bool Wing)>();
        for (float y = 20f; y < view.Size.Y - 20f; y += 12f)
        {
            for (float x = 20f; x < view.Size.X - 20f; x += 12f)
            {
                if (Plane.Pick(view, new Vector2(x, y)) is { Target: { Surface: { } surface } })
                {
                    seen.Add((new Vector2(x, y), surface.Contains("wing")));
                }
            }
        }

        var ways = from a in seen where !a.Wing from b in seen where b.Wing let far = a.At.DistanceTo(b.At) orderby far descending select (a.At, b.At);
        return ways.Take(400000).Where(w => Enumerable.Range(0, 200).All(i => Plane.Pick(view, w.Item1.Lerp(w.Item2, i / 199f))?.Target != null)).Select(w => ((Vector2, Vector2)?)w).FirstOrDefault();
    }

    // One move of the mouse after another, each waited for, as the player sees them.
    private IEnumerable<int> Latency()
    {
        _log.WriteLine($"## {Title}, {Plane.Faces.Length} faces, view {View.Size}, {Engine.GetFramesPerSecond()} fps before");
        foreach (int size in new[] { 24, 100 })
        {
            var (from, to) = Seam()!.Value;
            Ink(30, 210, 60, size);
            List<double> shown = new(), found = new(), frames = new();
            int moves = Math.Max(2, (int)(from.DistanceTo(to) / 30f));
            for (int pass = 0; pass < 6; pass++)
            {
                Press(from);
                yield return 8;
                for (int i = 1; i <= moves; i++)
                {
                    long changed = 0;
                    void Seen() => changed = Stopwatch.GetTimestamp();
                    long at = Stopwatch.GetTimestamp();
                    Move(from.Lerp(to, i / (float)moves));
                    int frame = 0;
                    var hit = Plane.Pick(View, from.Lerp(to, i / (float)moves))!.Value;
                    for (; frame < 200; frame++)
                    {
                        if (Document.Targets.Contains(hit.Target!.Value) && Document.Pick(hit.Target.Value, hit.X, hit.Y) is { Paint: (30, 210, 60, _) })
                        {
                            break;
                        }

                        yield return 1;
                    }

                    // The frame that took it has uploaded it, and this wait covers the renderer's copy.
                    found.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds);
                    RenderingServer.ForceSync();
                    Seen();
                    shown.Add(Stopwatch.GetElapsedTime(at, changed).TotalMilliseconds);
                    frames.Add(frame);
                }

                Release(to);
                yield return 5;
                Bench.Settle();
                Document.Undo();
                Bench.Repaint();
                yield return 5;
            }

            _log.WriteLine(F($"brush {size}: {shown.Count} moves of 30 px; in the document {Times(found)}; shown {Times(shown)}; frames waited {frames.Average():0.0}, {Engine.GetFramesPerSecond()} fps"));
        }
    }

    // Each skin's size of a texel against the one size the plane's brush takes it for.
    private IEnumerable<int> Texel()
    {
        _log.WriteLine(F($"## {Title}: a texel counts as {Plane.Texel * 1000f:0.0} mm"));
        foreach (var skin in Plane.Faces.Where(f => f.Own != null && !f.Thin).GroupBy(f => f.Own!.Target.Skin))
        {
            var sizes = skin.Select(f => (f.Texel, Area: System.Numerics.Vector3.Cross(f.AB, f.AC).Length())).OrderBy(f => f.Texel).ToList();
            float all = sizes.Sum(s => s.Area);
            float Share(float share)
            {
                float sum = 0f;
                return sizes.First(s => (sum += s.Area) >= all * share).Texel * 1000f;
            }

            _log.WriteLine(F($"{skin.Key}: p10 {Share(0.1f):0.0}, median {Share(0.5f):0.0}, p90 {Share(0.9f):0.0} mm, {all / 2f:0.0} m2"));
        }

        yield break;
    }

    private IEnumerable<int> Stress()
    {
        bool optimised = !typeof(PaintedPlane).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false).Cast<DebuggableAttribute>().Any(a => a.IsJITOptimizerDisabled);
        int want = int.Parse(System.Environment.GetEnvironmentVariable("CSVM_PROBE_STROKES") ?? "2000", CultureInfo.InvariantCulture), seed = int.Parse(System.Environment.GetEnvironmentVariable("CSVM_PROBE_SEED") ?? "1", CultureInfo.InvariantCulture);
        _log.WriteLine(F($"## {Title}, {Plane.Faces.Length} faces, seed {seed}, optimised {optimised}, view {View.Size}"));
        var random = new Random(seed);
        Vector2 Any() => new(random.NextSingle() * View.Size.X, random.NextSingle() * View.Size.Y);
        Vector2 Painted()
        {
            for (int i = 0; ; i++)
            {
                var at = Any();
                if (i > 500 || Plane.Pick(View, at) is { Target: not null })
                {
                    return at;
                }
            }
        }

        var longest = new List<double>();
        int strokes = 0, undone = 0, lost = 0;
        while (strokes < want)
        {
            Turn(random.Next(-300, 300), random.Next(-200, 200));
            yield return 1;
            for (int burst = random.Next(1, 8); burst > 0; burst--, strokes++)
            {
                Ink((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), random.Next(1, 120));
                Vector2 at = Painted(), from = at;
                Press(at);
                for (int i = random.Next(1, 5); i > 0; i--)
                {
                    Move(at = from + (Vector2.Right.Rotated(random.NextSingle() * Mathf.Tau) * 400f));
                }

                if (random.Next(4) == 0)
                {
                    Bench.GetChildren().OfType<PaintHand>().Single()._Notification((int)NotificationApplicationFocusOut);
                    lost++;
                }

                Release(at);
                if (random.Next(5) == 0)
                {
                    long before = Stopwatch.GetTimestamp();
                    Bench.Settle();
                    Document.Undo();
                    longest.Add(Stopwatch.GetElapsedTime(before).TotalMilliseconds);
                    undone++;
                }
            }

            if (random.Next(10) == 0)
            {
                Bench.Settle();
                while (Document.CanUndo)
                {
                    Document.Undo();
                }

                Bench.Repaint();
            }

            if (random.Next(3) == 0)
            {
                yield return 1;
            }
        }

        long last = Stopwatch.GetTimestamp();
        Bench.Settle();
        longest.Add(Stopwatch.GetElapsedTime(last).TotalMilliseconds);
        _log.WriteLine(F($"editor: {strokes} strokes of 1 to 4 legs of 400 px, {undone} undone at once, {lost} with the focus lost; a settle took {Times(longest)}"));

        // Bare projections, four at a time and stopped anywhere.
        var plane = Plane;
        var view = View;
        int done = 0, stopped = 0, failed = 0;
        double worst = 0;
        Parallel.For(0, want, new ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
        {
            var mine = new Random((seed * 1000003) + n);
            using var stop = new CancellationTokenSource();
            if (mine.Next(2) == 0)
            {
                stop.CancelAfter(mine.Next(0, 12));
            }

            var from = new Vector2(mine.NextSingle() * view.Size.X, mine.NextSingle() * view.Size.Y);
            var to = from + (Vector2.Right.Rotated(mine.NextSingle() * Mathf.Tau) * 400f);
            float radius = 0.02f + (mine.NextSingle() * 0.6f);
            long at = Stopwatch.GetTimestamp();
            try
            {
                PaintProjection.Stroke(plane, view, from, to, radius, 0.8, cancel: stop.Token);
                Interlocked.Increment(ref done);
            }
            catch (Exception e) when (e is OperationCanceledException or AggregateException)
            {
                Interlocked.Increment(ref stopped);
                if (!stop.IsCancellationRequested)
                {
                    Interlocked.Increment(ref failed);
                }
            }

            double took = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
            string again = string.Empty;
            for (int i = 0; took > 300 && i < 3; i++)
            {
                // The same stroke at once again tells a slow stroke from a thread that was held up.
                long second = Stopwatch.GetTimestamp();
                PaintProjection.Stroke(plane, view, from, to, radius, 0.8);
                again += F($" {Stopwatch.GetElapsedTime(second).TotalMilliseconds:0}");
            }

            lock (longest)
            {
                worst = Math.Max(worst, took);
                if (again.Length > 0)
                {
                    _log.WriteLine(F($"  stroke {n} took {took:0} ms, again{again} ms: {from} to {to}, radius {radius}"));
                }
            }
        });
        _log.WriteLine(F($"bare: {done} done, {stopped} stopped, {failed} failed, longest {worst:0} ms"));
    }

    private void Shot(string name) => GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_dir, name + ".png"));

    private IEnumerable<int> Captures()
    {
        string name = $"{_editor.Session!.Id}-{GetViewport().GetVisibleRect().Size.X:0}".ToLowerInvariant();
        Bench.Layers.Texture.ButtonPressed = _mode != "alone";
        name += _mode == "alone" ? "-alone" : string.Empty;

        yield return 10;
        _ = Plane;
        yield return 10;
        Shot(name + "-rest");
        var (from, to) = Seam()!.Value;
        Ink(30, 210, 60, 60);
        Press(from);
        for (int i = 1; i <= 12; i++)
        {
            Move(from.Lerp(to, i / 12f));
            yield return 1;
        }

        Release(to);
        Bench.Settle();
        yield return 10;
        Shot(name + "-stroke");
        int bare = Enumerable.Range(0, 2001).Count(i => Plane.Pick(View, from.Lerp(to, i / 2000f)) is { Target: { } target } hit && Document.Pick(target, hit.X, hit.Y)?.Finished != (30, 210, 60));
        _log.WriteLine($"{name}: {bare} of 2001 points along the stroke bare; {string.Join(", ", Document.Targets.Where(t => t.Surface != null))}");
        if (_mode == "ridge")
        {
            Turn(90f, 260f);
            yield return 3;
            for (float y = 0.2f; y < 0.8f; y += 0.06f)
            {
                var ends = new[] { 0.2f, 0.8f }.Select(x => new Vector2(x, y) * View.Size).ToArray();
                Press(ends[0]);
                Move(ends[1]);
                Release(ends[1]);
            }

            Bench.Settle();
            (from, to) = (View.Size * 0.45f, View.Size * 0.45f);
            yield return 5;
            Shot(name + "-above");
            foreach (int y in Ridge(from, to))
            {
                yield return y;
            }

            yield break;
        }

        // A shape as its preview stands over the plane.
        Choose(Bench.Tools.Tools.ElementAt(5));
        Ink(240, 200, 20, 20);
        Bench.Pen.Filled = false;
        Press(to - new Vector2(70f, 40f));
        Move(to + new Vector2(50f, 40f));
        yield return 5;
        Shot(name + "-ellipse-preview");
        Release(to);
        Bench.Settle();
        yield return 5;
        Shot(name + "-ellipse");
    }

    // Whose the nearest texel without full paint is.
    private string Beside(PaintTarget target, PaintHit hit)
    {
        var skin = Document.Finished(target);
        for (int far = 1; far < 8; far++)
        {
            for (int y = hit.Y - far; y <= hit.Y + far; y++)
            {
                for (int x = hit.X - far; x <= hit.X + far; x++)
                {
                    if (Math.Max(Math.Abs(x - hit.X), Math.Abs(y - hit.Y)) != far || x < 0 || y < 0 || x >= skin.Width || y >= skin.Height
                        || Document.Pick(target, x, y) is { Paint: (30, 210, 60, 255) })
                    {
                        continue;
                    }

                    int own = Plane.Places(target.Skin, new PaintArea(x, y, 1, 1)).Count(q => q.Target == target);
                    return $"a bare texel {(far < 3 ? "1 to 2" : "3 to 7")} beside, {(own > 0 ? "on another part of the surface" : "on nothing")}";
                }
            }
        }

        return "no bare texel near";
    }

    // Looks for pixels inside the stroke that are not its colour, as the renderer shows them, near the plane's middle.
    private IEnumerable<int> Ridge(Vector2 from, Vector2 to)
    {
        for (int i = 0; i < 5; i++)
        {
            Send(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = from.Lerp(to, 0.25f) });
        }

        yield return 10;
        using var image = Bench.Plane.Stage!.GetTexture().GetImage();
        image.SavePng(Path.Combine(_dir, _editor.Session!.Id + "-ridge.png"));
        var odd = new Dictionary<string, int>();
        for (int y = 0; y < image.GetHeight(); y += 1)
        {
            for (int x = 0; x < image.GetWidth(); x += 1)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                if (Plane.Pick(View, p) is not { Target: { } target } hit || Document.Pick(target, hit.X, hit.Y) is not { Paint: (30, 210, 60, 255) })
                {
                    continue;
                }

                var c = image.GetPixel(x, y);
                if (c.R > c.G * 0.75f)
                {
                    string key = $"{target.Skin}/{target.Surface}: {Beside(target, hit)}";
                    odd[key] = odd.GetValueOrDefault(key) + 1;
                }
            }
        }

        _log.WriteLine($"{odd.Values.Sum()} pixels under full paint that do not show it");
        foreach (var (key, count) in odd.OrderByDescending(o => o.Value).Take(40))
        {
            _log.WriteLine($"  {count}: {key}");
        }
    }
}
