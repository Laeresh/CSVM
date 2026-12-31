using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Throwaway measurements of <see cref="PaintProjection"/> on the real planes: its speed, the pixels an
/// outline and a stroke leave bare as the renderer draws them, and captures. Not compiled here; copy it into
/// CSVM/src/Testing, build and run as FINDINGS.md says.</summary>
internal static class PaintProjectionProbe
{
    private const string Dev = "player_pfighter";

    private static Vector2 Size => new(1600f, 1000f);

    private static bool Stress => System.Environment.GetEnvironmentVariable("CSVM_PROBE_STRESS") == "1";

    [Suite("probe-paint-view", "throwaway: speed and coverage of painting through the view, and captures")]
    internal static void View(TestContext ctx)
    {
        string dir = Path.Combine(ctx.ScratchDir, "b7");
        Directory.CreateDirectory(dir);
        using var log = new StreamWriter(new FileStream(Path.Combine(dir, "view.txt"), FileMode.Create, System.IO.FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        bool optimised = !typeof(PaintedPlane).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false).Cast<DebuggableAttribute>().Any(a => a.IsJITOptimizerDisabled);
        log.WriteLine(F($"code optimised={optimised}, {System.Environment.ProcessorCount} threads"));
        using var textures = new TextureArchive(ctx.ChapterTextures("C1"));
        var library = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        string[] only = (System.Environment.GetEnvironmentVariable("CSVM_PROBE_PLANES") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
        foreach (var stock in AirframeRegistry.Stock.Where(s => only.Length == 0 || only.Contains(s.Node)))
            One(ctx, log, dir, textures, library, stock.Node, stock.DisplayName, 4, null);
        string packs = Path.Combine(ctx.ScratchDir, "b7", "packs");
        if (!Directory.Exists(packs) || only.Length > 0)
            return;
        var saved = HdModels.Current;
        using var pack = HdModels.Open(packs, "v10");
        HdModels.Current = pack;
        try
        {
            One(ctx, log, dir, textures, library, Dev, "HD Devastator, stock sizes", 4, null);
            One(ctx, log, dir, textures, library, Dev, "HD Devastator, its own sizes", 4, name =>
                pack.PaintFile(Dev, $"paint/FORTUNE/{name.ToUpperInvariant()}.BM") is { } b && PaintBitmap.Load(b) is { } bm ? (bm.Width, bm.Height) : null);
        }
        finally
        {
            HdModels.Current = saved;
        }
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static void One(TestContext ctx, StreamWriter log, string dir, TextureArchive textures, PatternLibrary library, string node, string title, int scale, Func<string, (int, int)?>? sizes)
    {
        var scheme = new PaintScheme { Pattern = "fortune", Color1 = new Color(0.87f, 0f, 0.16f), Color2 = new Color(0.1f, 0.1f, 0.1f), Color3 = Colors.White };
        var builder = new PlaneBuilder(ctx.Planes, textures, scheme: scheme, patterns: library);
        var model = builder.Build(node);
        var watch = Stopwatch.StartNew();
        var drawn = builder.DrawnTriangles();
        double collect = watch.Elapsed.TotalMilliseconds;
        var skins = new Dictionary<string, (int Width, int Height)>();
        foreach (string texture in drawn.Select(d => d.Texture.ToLowerInvariant()).Distinct())
        {
            string skin = PlanePainter.SkinNameFor(texture);
            if (library.PatternsFor(builder.SkinPrefix!).Any(p => library.Skin(p, skin) != null) && textures.Lookup(texture) is { } t)
            {
                var (w, h) = sizes?.Invoke(skin) ?? (t.Width, t.Height);
                skins[skin] = (w * scale, h * scale);
            }
        }

        var surfaces = PlaneSurfaces.For(ctx.Planes, ctx.Planes.FindByName(node)!);
        watch.Restart();
        foreach (string t in drawn.Select(d => d.Texture).Distinct())
            surfaces.Of(t);
        double divide = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var plane = new PaintedPlane(drawn, surfaces.Of, skins);
        double make = watch.Elapsed.TotalMilliseconds;
        log.WriteLine(F($"\n## {title}: {drawn.Count} triangles, {plane.Faces.Length} faces, {plane.Faces.Count(f => f.Own != null && f.Thin)} thin, skins {string.Join(" ", skins.Select(s => F($"{s.Key}:{s.Value.Width}x{s.Value.Height}")))}"));
        log.WriteLine(F($"collect {collect:0.0} ms (main thread), divide {divide:0} ms, make {make:0} ms"));
        foreach (var g in drawn.Where(d => d.Passes).GroupBy(d => d.Texture))
            log.WriteLine(F($"  looked past: {g.Key} x{g.Count()}"));
        foreach (var g in drawn.Where(d => d.Holes != null).GroupBy(d => d.Texture))
            log.WriteLine(F($"  with holes: {g.Key} x{g.Count()}"));

        var box = new Aabb(drawn[0].At.A, Vector3.Zero);
        foreach (var d in drawn)
            box = box.Expand(d.At.A).Expand(d.At.B).Expand(d.At.C);
        Speed(log, plane, box);

        var (window, eye) = Viewport(model);
        ctx.Host.AddChild(window);
        foreach (var n in model.FindChildren("*", "Node3D", true, false))
            ((Node3D)n).ForceUpdateTransform();
        try
        {
            foreach (string pose in new[] { "side", "top" })
            {
                foreach (bool linked in new[] { true, false })
                    Check(log, dir, builder, model, plane, skins, scheme, window, eye, Look(box, pose), Stripe(box, plane, Look(box, pose)), linked, F($"{builder.SkinPrefix}-{pose}"));
            }

            builder.Repaint(scheme);
            if (sizes == null && Wanted(title))
                Capture(log, dir, builder, library, plane, skins, scheme, window, eye, box, textures);
        }
        finally
        {
            ctx.Host.RemoveChild(window);
            window.Free();
        }
    }

    private static bool Wanted(string title) => title is "Bloodhawk" or "Fury" or "Balmoral";

    private static (Transform3D At, PaintView View) Look(Aabb box, string pose)
    {
        var from = (pose switch
        {
            "side" => new Vector3(-0.75f, 0.55f, -0.75f),
            "top" => new Vector3(0.05f, 1f, 0.12f),
            "over" => new Vector3(-0.45f, 1f, -0.35f),
            "below" => new Vector3(-0.6f, -0.7f, 0.5f),
            "rear" => new Vector3(-0.5f, 0.6f, 0.8f),
            _ => new Vector3(0.75f, 0.45f, 0.75f),
        }).Normalized();
        var at = new Transform3D(Basis.Identity, box.GetCenter() + (from * box.Size.Length() * 1.1f)).LookingAt(box.GetCenter(), Vector3.Up);
        return (at, PaintView.Of(at, Projection.CreatePerspective(40f, Size.X / Size.Y, 0.1f, 200f, false), Size));
    }

    // The stripe the survey drew: from over the fuselage out along one wing.
    private static Vector2[] Stripe(Aabb box, PaintedPlane plane, (Transform3D At, PaintView View) look)
    {
        float side = look.At.Origin.X < 0f ? -1f : 1f, half = box.Size.X * 0.5f, width = box.Size.Z * 0.035f;
        var tip = plane.Faces.Where(f => f.Own != null).SelectMany(f => new[] { f.A.Godot(), (f.A + f.AB).Godot(), (f.A + f.AC).Godot() }).Where(p => MathF.Abs(p.X) > half * 0.6f).ToList();
        float z = tip.Average(p => p.Z), y = tip.Average(p => p.Y), top = MathF.Min(box.End.Y, y + 1.2f), inner = -side * half * 0.12f, outer = side * half * 0.8f;
        return new[] { new Vector3(inner, top, z - width), new Vector3(outer, y, z - width), new Vector3(outer, y, z + width), new Vector3(inner, top, z + width) }
            .Select(p => look.View.Project(p)!.Value).ToArray();
    }

    private static void Guard(StreamWriter log, Action<System.Threading.CancellationToken> work)
    {
        using var stop = new System.Threading.CancellationTokenSource(Stress ? -1 : 3000);
        try
        {
            work(Stress ? default : stop.Token);
        }
        catch (OperationCanceledException e)
        {
            log.WriteLine(e.ToString());
        }
    }

    private static string Times(List<double> times)
    {
        times.Sort();
        return F($"median {times[times.Count / 2]:0.00}, p90 {times[times.Count * 9 / 10]:0.00}, max {times[^1]:0.00} ms");
    }

    private static void Speed(StreamWriter log, PaintedPlane plane, Aabb box)
    {
        var random = new Random(5);
        var first = new List<double>();
        foreach (bool warm in new[] { false, true })
        {
            random = new Random(5);
            List<double> picks = new(), dabs = new(), moves = new(), fulls = new(), stripes = new();
            int texels = 0;
            foreach (string pose in new[] { "side", "top", "below", "far" })
            {
                var view = Look(box, pose).View;
                for (int i = 0; i < (Stress ? 1500 : 60);)
                {
                    var at = new Vector2(random.NextSingle() * Size.X, random.NextSingle() * Size.Y);
                    var watch = Stopwatch.StartNew();
                    var hit = plane.Pick(view, at);
                    double pick = watch.Elapsed.TotalMilliseconds;
                    if (hit is not { Target: not null } on)
                        continue;
                    i++;
                    picks.Add(pick);

                    // 48 pixels across, as the survey's dab, and the same brush moved by 30 pixels.
                    float radius = 24f * on.At.DistanceTo(view.Eye) * MathF.Tan(Mathf.DegToRad(20f)) * 2f / Size.Y;
                    watch.Restart();
                    IReadOnlyDictionary<PaintTarget, PaintMask> found = new Dictionary<PaintTarget, PaintMask>();
                    Guard(log, stop => found = PaintProjection.Dab(plane, view, at, radius, 0.8, false, stop));
                    dabs.Add(watch.Elapsed.TotalMilliseconds);
                    texels += found.Values.Sum(m => m.Amounts.Count(a => a > 0));
                    watch.Restart();
                    var near = at + (Vector2.Right.Rotated(random.NextSingle() * Mathf.Tau) * 30f);
                    Guard(log, stop => PaintProjection.Stroke(plane, view, at, near, radius, 0.8, false, stop));
                    moves.Add(watch.Elapsed.TotalMilliseconds);
                    watch.Restart();
                    var end = at + (Vector2.Right.Rotated(random.NextSingle() * Mathf.Tau) * 400f);
                    Guard(log, stop => PaintProjection.Stroke(plane, view, at, end, radius, 0.8, false, stop));

                    fulls.Add(watch.Elapsed.TotalMilliseconds);
                }

                if (pose is "side" or "top")
                {
                    var outline = Stripe(box, plane, Look(box, pose));
                    for (int i = 0; i < 7; i++)
                    {
                        var watch = Stopwatch.StartNew();
                        PaintProjection.Polygon(plane, view, outline);
                        stripes.Add(watch.Elapsed.TotalMilliseconds);
                    }
                }
            }

            log.WriteLine(F($"{(warm ? "again" : "first use")}: pick {Times(picks)}; dab {Times(dabs)} ({texels / dabs.Count} texels); 30 px move {Times(moves)}; 400 px move {Times(fulls)}; stripe {Times(stripes)}"));
        }
    }

    private static PaintBitmap Grey(PaintMask? mask, int width, int height)
    {
        int n = width * height;
        var bm = new PaintBitmap { Width = width, Height = height, Shading = new byte[n * 3], Slot1 = new byte[n], Slot2 = new byte[n], Slot3 = new byte[n] };
        for (int y = 0; mask != null && y < mask.Area.Height; y++)
        {
            for (int x = 0; x < mask.Area.Width; x++)
            {
                int at = bm.At(mask.Area.X + x, mask.Area.Y + y);
                bm.Shading[at * 3] = bm.Shading[(at * 3) + 1] = bm.Shading[(at * 3) + 2] = mask.Amounts[(y * mask.Area.Width) + x];
            }
        }

        return bm;
    }

    private static List<(MeshInstance3D Mesh, int Surface)> Parts(Node3D model) =>
        model.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().Where(m => m.Mesh != null)
            .SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(s => (m, s))).ToList();

    // Draws the coverage as the paint of the real plane, copies and mipmaps included, and counts the pixels.
    private static void Check(StreamWriter log, string dir, PlaneBuilder builder, Node3D model, PaintedPlane plane, Dictionary<string, (int Width, int Height)> skins, PaintScheme scheme,
        SubViewport window, Camera3D eye, (Transform3D At, PaintView View) look, Vector2[] outline, bool linked, string name)
    {
        var found = PaintProjection.Polygon(plane, look.View, outline, linked);
        var covered = scheme.Copy();
        covered.SurfacePaint = (skin, surface) => skins.TryGetValue(skin.ToLowerInvariant(), out var size) && (surface == null || found.ContainsKey(new PaintTarget(skin.ToLowerInvariant(), surface)))
            ? Grey(found.GetValueOrDefault(new PaintTarget(skin.ToLowerInvariant(), surface)), size.Width, size.Height) : null;
        builder.Repaint(covered);
        var painted = builder.Painter!.Painted.ToHashSet();
        var parts = Parts(model);
        foreach (var (mesh, s) in parts)
        {
            var flat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0f, 0f, 1f), CullMode = BaseMaterial3D.CullModeEnum.Front };
            if (mesh.Mesh.SurfaceGetMaterial(s) is ShaderMaterial m)
            {
                string code = m.Shader.Code;
                flat.CullMode = code.Contains("cull_disabled") ? BaseMaterial3D.CullModeEnum.Disabled : code.Contains("cull_back") ? BaseMaterial3D.CullModeEnum.Back : BaseMaterial3D.CullModeEnum.Front;
                if (m.GetShaderParameter("albedo_tex").As<Texture2D>() is { } t)
                {
                    bool isPaint = t is ImageTexture i && painted.Contains(i) && t.GetWidth() > 64;
                    flat.AlbedoTexture = t;
                    flat.AlbedoColor = isPaint ? Colors.White : new Color(0f, 0f, 1f);
                    flat.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                    flat.AlphaScissorThreshold = 0.5f;
                    if (!isPaint)
                    {
                        // Blue wherever it draws, whatever its colours.
                        using var image = TextureUpload.ReadBack(t);
                        image.ClearMipmaps();
                        image.Convert(Image.Format.Rgba8);
                        var data = image.GetData();
                        for (int i4 = 0; i4 < data.Length; i4 += 4)
                            data[i4] = data[i4 + 1] = data[i4 + 2] = 255;
                        flat.AlbedoTexture = TextureUpload.Create(Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, data));
                    }
                }
            }

            mesh.SetSurfaceOverrideMaterial(s, flat);
        }

        eye.Transform = look.At;
        eye.ForceUpdateTransform();
        using var seen = Shot(window);
        foreach (var (mesh, s) in parts)
            mesh.SetSurfaceOverrideMaterial(s, null);
        int on = 0, gap = 0, spill = 0, other = 0, dim = 0;
        var blame = new Dictionary<string, int>();
        var kinds = new Dictionary<string, int>();
        for (int y = 0; y < seen.GetHeight(); y++)
        {
            for (int x = 0; x < seen.GetWidth(); x++)
            {
                var c = seen.GetPixel(x, y);
                if (c.G > c.R + 0.2f)
                    continue;
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float depth = Depth(outline, p);
                if (c.B > c.R + 0.2f)
                {
                    other += depth > 1.5f ? 1 : 0;
                }
                else if (depth > 1.5f)
                {
                    if (c.R > 0.5f)
                    {
                        on++;
                        if (plane.Pick(look.View, p) is { Target: not null } hit)
                        {
                            string kind = plane.Faces[hit.Face].Thin ? "flat in the texture" : Why(plane, look.View, new Dictionary<PaintTarget, PaintMask>(), linked, p).Split(':')[0];
                            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                        }

                        if (c.R < 0.9f && depth > 3f)
                        {
                            dim++;
                            string dimKey = "dim, " + Beside(plane, look.View, found, linked, p);
                            blame[dimKey] = blame.GetValueOrDefault(dimKey) + 1;
                        }

                        continue;
                    }

                    gap++;
                    string key = Why(plane, look.View, found, linked, p);
                    blame[key] = blame.GetValueOrDefault(key) + 1;
                }
                else if (depth < -1.5f && c.R > 0.5f)
                {
                    spill++;
                    if (!linked)
                    {
                        string spillKey = "outside, " + Again(plane, look.View, outline, p);
                        blame[spillKey] = blame.GetValueOrDefault(spillKey) + 1;
                    }
                }
            }
        }

        log.WriteLine(F($"{name}{(linked ? " linked" : " own copies")}: inside {on} painted ({dim} dimmed), {gap} bare, {other} take no paint; outside {spill} painted"));
        log.WriteLine(F($"    painted ones: {string.Join(", ", kinds.OrderByDescending(k => k.Value).Take(6).Select(k => k.Key + " " + k.Value))}"));
        foreach (var (key, count) in blame.OrderByDescending(b => b.Value).Where((b, i) => b.Key.StartsWith("outside") || (i < 12 && b.Value > 1)))
            log.WriteLine(F($"    {count}: {key}"));
        if (!linked)
            seen.SavePng(Path.Combine(dir, name + "-mask.png"));
    }

    // Whether paint outside the outline is the texture repeating: the same texel shows under the outline too.
    private static string Again(PaintedPlane plane, PaintView view, Vector2[] outline, Vector2 p)
    {
        if (plane.Pick(view, p) is not { Target: { } target } hit)
            return "nothing to paint there";
        bool within = plane.Places(target.Skin, new PaintArea(hit.X - 2, hit.Y - 2, 5, 5)).Any(q => q.Target == target && q.Pieces.Any(piece =>
            view.Project(piece.Aggregate((a, b) => a + b) / piece.Length) is { } on && Depth(outline, on) > -1.5f));
        return (within ? "the texture repeats: " : F($"STRAY {(Depth(outline, p) > -3f ? "under 3" : "3 or more")} px out, {(plane.Faces[hit.Face].Thin ? "flat in the texture" : plane.Faces[hit.Face].Texel * view.PixelsPerMetre(hit.At) > 1.5f ? "a texel covers more than a pixel" : "a texel within a pixel")}: ")) + target;
    }

    private static string Beside(PaintedPlane plane, PaintView view, IReadOnlyDictionary<PaintTarget, PaintMask> found, bool linked, Vector2 p)
    {
        if (plane.Pick(view, p) is not { Target: { } target } hit)
            return "nothing to paint there";
        var on = linked ? target with { Surface = null } : target;
        var mask = found.GetValueOrDefault(on);
        for (int far = 0; far < 12; far++)
        {
            for (int y = -far; y <= far; y++)
            {
                for (int x = -far; x <= far; x++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != far || (mask != null && mask.Area.Has(hit.X + x, hit.Y + y) && mask.Row(hit.X + x, hit.Y + y)[0] > 200))
                        continue;
                    int shows = plane.Places(target.Skin, new PaintArea(hit.X + x, hit.Y + y, 1, 1)).Count(q => linked || q.Target == target);
                    return F($"{target}: a bare texel {far} beside, {(shows > 0 ? "on another part" : "on nothing")}");
                }
            }
        }

        return F($"{target}: no bare texel near, {plane.Faces[hit.Face].Texel * 100:0.0} cm a texel");
    }

    private static string Why(PaintedPlane plane, PaintView view, IReadOnlyDictionary<PaintTarget, PaintMask> found, bool linked, Vector2 p)
    {
        if (plane.Pick(view, p) is not { } hit)
            return "the model has nothing there";
        if (hit.Target is not { } target)
            return "the model has an unpainted part there";
        var face = plane.Faces[hit.Face];
        var mask = found.GetValueOrDefault(linked ? target with { Surface = null } : target);
        int amount = mask != null && mask.Area.Has(hit.X, hit.Y) ? mask.Row(hit.X, hit.Y)[0] : 0;
        var (b, c) = PaintProjection.Weights(face, hit.X + (hit.Tile.X * face.Own!.Width) + 0.5f, hit.Y + (hit.Tile.Y * face.Own.Height) + 0.5f);
        bool inside = b >= 0f && c >= 0f && b + c <= 1f;
        string what = amount > 127 ? "covered, drawn bare" : face.Thin ? "thin face" : !inside ? "texel centre off the face" : "texel centre hidden";
        if (what == "texel centre hidden")
        {
            float reach = 1f;
            var ray = face.At(b, c) - view.Eye.Plain();
            int by = plane.Tree.Hit(view.Eye.Plain(), ray, ref reach, any: false, out _, out _);
            what += by < 0 || by == hit.Face ? " by nothing" : F($" by {plane.Faces[by].Own?.Target} {(1f - reach) * ray.Length():0.00} m ahead");
        }

        return F($"{what}: {target}, {face.Texel * 100:0.0} cm a texel{(linked ? string.Empty : F($", texel {hit.X},{hit.Y}"))}");
    }

    private static void Capture(StreamWriter log, string dir, PlaneBuilder builder, PatternLibrary library, PaintedPlane plane, Dictionary<string, (int Width, int Height)> skins, PaintScheme scheme,
        SubViewport window, Camera3D eye, Aabb box, TextureArchive textures)
    {
        var job = new PaintJob { Name = "probe", Scale = 4 };
        job.Planes["plane"] = new PaintJobPlane { Base = "FORTUNE" };
        var doc = new PaintDocument(job, "plane", (p, s) => library.Skin(p, s));
        foreach (var (skin, (w, h)) in skins)
            doc.AddSkin(skin, w / 4, h / 4);
        var shown = scheme.Copy();
        shown.SurfacePaint = (skin, surface) =>
        {
            var target = doc.Targets.FirstOrDefault(t => t.Skin.Equals(skin, StringComparison.OrdinalIgnoreCase) && t.Surface == surface);
            return target.Skin == null ? null : doc.Finished(target);
        };

        var look = Look(box, "over");
        var sky = window.GetChildren().OfType<WorldEnvironment>().Single().Environment;
        sky.BackgroundColor = new Color(0.45f, 0.5f, 0.6f);
        var stripe = Stripe(box, plane, look);
        Vector2 from = (stripe[0] + stripe[3]) / 2f, to = (stripe[1] + stripe[2]) / 2f;

        // Ten mouse steps of one stroke, each answer put through the document as it comes.
        doc.Begin(new PaintBrush(PaintLayer.Paint, 30, 210, 60));
        for (int i = 0; i < 10; i++)
        {
            foreach (var (target, mask) in PaintProjection.Stroke(plane, look.View, from.Lerp(to, i / 10f), from.Lerp(to, (i + 1) / 10f), box.Size.Z * 0.03f, 0.9))
                doc.Cover(target, mask);
        }

        doc.End();
        builder.Repaint(shown);
        int bare = 0, along = 0;
        for (float t = 0f; t <= 1f; t += 0.0005f)
        {
            var hit = plane.Pick(look.View, from.Lerp(to, t));
            if (hit?.Target is not { } target)
                continue;
            along++;
            var pick = doc.Pick(doc.Targets.Contains(target) ? target : target with { Surface = null }, hit.Value.X, hit.Value.Y)!.Value;
            bare += pick.Paint != (30, 210, 60, 255) ? 1 : 0;
        }

        log.WriteLine(F($"stroke: {along} points along it on skins, {bare} not fully painted; copies: {string.Join(", ", doc.Targets.Where(t => t.Surface != null).Select(t => t.Skin + "/" + t.Surface))}"));
        void Save(string name, Transform3D at, float fov)
        {
            eye.Fov = fov;
            eye.Transform = at;
            eye.ForceUpdateTransform();
            using var shot = Shot(window);
            shot.SavePng(Path.Combine(dir, F($"{builder.SkinPrefix}-stroke-{name}.png")));
        }

        foreach (string pose in new[] { "over", "side", "top", "rear", "below", "far" })
            Save(pose, Look(box, pose).At, 40f);
        var root = Enumerable.Range(0, 400).Select(i => plane.Pick(look.View, from.Lerp(to, i / 400f))).FirstOrDefault(h => h?.Target?.Surface?.Contains("wing") == true);
        Save("close", look.At.LookingAt(root?.At ?? box.GetCenter(), Vector3.Up), 12f);
        eye.Fov = 40f;
        sky.BackgroundColor = new Color(0f, 0.5f, 0.1f);
    }

    private static float Depth(Vector2[] outline, Vector2 p)
    {
        bool inside = false;
        float nearest = float.MaxValue;
        for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
        {
            Vector2 a = outline[j], d = outline[i] - a;
            if ((outline[i].Y > p.Y) != (a.Y > p.Y) && p.X < (d.X * (p.Y - a.Y) / d.Y) + a.X)
                inside = !inside;
            nearest = MathF.Min(nearest, p.DistanceTo(a + (d * Math.Clamp((p - a).Dot(d) / d.LengthSquared(), 0f, 1f))));
        }

        return inside ? nearest : -nearest;
    }

    private static Image Shot(SubViewport view)
    {
        for (int i = 0; i < 4; i++)
            RenderingServer.ForceDraw(false);
        RenderingServer.ForceSync();
        return view.GetTexture().GetImage();
    }

    private static (SubViewport View, Camera3D Camera) Viewport(Node content)
    {
        var view = new SubViewport
        {
            Size = new Vector2I((int)Size.X, (int)Size.Y),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        view.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0f, 0.5f, 0.1f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.White,
                AmbientLightEnergy = 0.6f,
            },
        });
        var camera = new Camera3D { Fov = 40f, Near = 0.1f, Far = 200f, Current = true };
        view.AddChild(camera);
        camera.AddChild(new DirectionalLight3D { LightEnergy = 0.9f, RotationDegrees = new Vector3(-30f, -20f, 0f) });
        view.AddChild(content);
        return (view, camera);
    }
}
