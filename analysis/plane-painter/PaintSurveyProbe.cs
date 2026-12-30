using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;
using Tri = CSVM.Testing.ScreenProjection.Tri;

namespace CSVM.Testing;

/// <summary>Throwaway measurements behind the plane painter: shared texture areas, model pack layouts,
/// the cost of a repaint, the size of a saved job and painting through the view. Not compiled here; copy
/// it and ScreenProjection.cs into CSVM/src/Testing, build and run as FINDINGS.md says.</summary>
internal static class PaintSurveyProbe
{
    private const string Chapter = "C1";

    private enum Pose
    {
        Side,
        Top,
        Below,
        Far,
    }

    private static Vector2 ViewSize => new(1600f, 1000f);

    [Suite("probe-paint-uv", "throwaway: shared texture areas per stock plane and skin, and which model packs keep the layout")]
    internal static void Layouts(TestContext ctx)
    {
        var (textures, library) = Data(ctx);
        using var log = Report(ctx, "uv.txt");
        foreach (var plane in AirframeRegistry.Stock)
        {
            var built = Built.Make(ctx.Planes, textures, library, plane.Node);
            var skins = built.Skins(library);
            double all = built.Tris.Sum(Area), painted = built.Tris.Where(t => t.Skin >= 0).Sum(Area);
            var bare = built.Tris.Where(t => t.Skin < 0).GroupBy(t => t.Texture).Select(g => (Name: g.Key, Share: g.Sum(Area) / all)).OrderByDescending(g => g.Share).Take(7);
            log.WriteLine(F($"\n## {plane.DisplayName} {plane.Node}: {built.Tris.Length} triangles, {painted / all:P0} of the drawn surface paintable; not paintable: {string.Join(", ", bare.Select(g => F($"{g.Name} {g.Share:P1}")))}"));
            log.WriteLine(F($"   texels at 1x {skins.Sum(s => s.W * s.H)}; wrapping skins: {string.Join(",", skins.Where((s, i) => built.Tris.Any(t => t.Skin == i && Wraps(t))).Select(s => s.Name))}; patterns {string.Join(",", library.PatternsFor(built.Prefix))}"));
            var shipped = RofFiles.For(ctx.DataRoot).Files.Where(f => f.StartsWith("ASSETS/GRAPHICS/", StringComparison.Ordinal) && f.EndsWith(".BM", StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(f).StartsWith(built.Prefix + "_", StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant()).Distinct().Order().ToList();
            log.WriteLine(F($"   {shipped.Count} skins shipped, not on the near model: {string.Join(",", shipped.Except(skins.Select(s => s.Name.ToLowerInvariant())))}"));
            for (int s = 0; s < skins.Count; s++)
                Survey(log, built.Tris, s, skins[s]);

            var near = new Layout(built.Tris, skins);
            log.WriteLine("   far LOD: " + near.Compare(Others(ctx.Planes, plane.Node, skins, far: true), out _));
            log.WriteLine("   intact panels not drawn: " + near.Compare(Others(ctx.Planes, plane.Node, skins, far: false), out _));
            var wreck = built.Builder.BuildDestroyed(plane.Node);
            log.WriteLine("   wreck pieces: " + near.Compare(wreck == null ? Array.Empty<Tri>() : built.Collect(wreck, all: true), out _));
            var flight = Built.Make(ctx.Planes, textures, library, plane.Node, flight: true);
            flight.Assign(skins);
            log.WriteLine("   damage panels: " + near.Compare(flight.Collect(flight.Model, all: true).Where(t => t.Part.Contains("pdp", StringComparison.OrdinalIgnoreCase)).ToArray(), out _));
            log.Flush();
            wreck?.Free();
            flight.Model.Free();
            built.Model.Free();
        }

        // Each pack alone, so the later one in name order does not hide the other.
        string packs = Path.Combine(ctx.ScratchDir, "a1", "packs");
        const string Dev = "player_pfighter";
        var stock = Built.Make(ctx.Planes, textures, library, Dev);
        var stockSkins = stock.Skins(library);
        var layout = new Layout(stock.Tris, stockSkins);
        foreach (int grid in new[] { 256, 1024, 4096 })
            log.WriteLine(F($"\nstock Devastator hash at 1/{grid}: {Hash(stock.Tris, stockSkins, grid)}"));
        string export = Path.Combine(packs, "export", "pack", "planes", Dev);
        Directory.CreateDirectory(export);
        GltfExporter.Export(stock.Model, Path.Combine(export, Dev + ".glb"));
        foreach (string dir in Directory.GetDirectories(packs))
        {
            var saved = HdModels.Current;
            using var pack = HdModels.Open(packs, Path.GetFileName(dir));
            HdModels.Current = pack;
            try
            {
                var hd = Built.Make(ctx.Planes, textures, library, Dev);
                hd.Assign(stockSkins);
                log.WriteLine(F($"\n## pack {Path.GetFileName(dir)}: {hd.Tris.Length} triangles against {stock.Tris.Length}; {layout.Compare(hd.Tris, out var each)}"));
                foreach (string line in each)
                    log.WriteLine("   " + line);
                foreach (int grid in new[] { 256, 1024, 4096 })
                    log.WriteLine(F($"   hash at 1/{grid}: {Hash(hd.Tris, stockSkins, grid)}"));
                log.WriteLine("   own textures: " + string.Join(", ", hd.Tris.Where(t => t.Skin < 0).GroupBy(t => t.Texture).Select(g => F($"{g.Key} {g.Count()}"))));
                hd.Model.Free();
            }
            finally
            {
                HdModels.Current = saved;
            }
        }

        // Two revisions of one author's model: whether a tolerant comparison sees the layout the hash misses.
        var revisions = new List<Built>();
        foreach (string name in new[] { "v10", "ZLack" })
        {
            var saved = HdModels.Current;
            using var pack = HdModels.Open(packs, name);
            HdModels.Current = pack;
            revisions.Add(Built.Make(ctx.Planes, textures, library, Dev));
            revisions[^1].Assign(stockSkins);
            HdModels.Current = saved;
        }

        foreach (int coarse in new[] { 1, 8 })
        {
            var small = stockSkins.Select(s => s with { W = s.W / coarse, H = s.H / coarse }).ToList();
            log.WriteLine(F($"\n## ZLack against v10 at 1/{coarse} size: {new Layout(revisions[0].Tris, small).Compare(revisions[1].Tris, out var lines)}"));
            foreach (string line in lines)
                log.WriteLine("   " + line);
        }

        foreach (var revision in revisions)
            revision.Model.Free();
        stock.Model.Free();
    }

    [Suite("probe-paint-cost", "throwaway: what a skin costs to composite, mip-map and upload at 1x, 2x and 4x")]
    internal static void Cost(TestContext ctx)
    {
        var (textures, library) = Data(ctx);
        using var log = Report(ctx, "cost.txt");
        bool optimised = typeof(PlanePainter).Assembly.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled != true;
        log.WriteLine(F($"{OS.GetProcessorName()}, {RenderingServer.GetVideoAdapterName()}, code optimised={optimised}"));
        foreach (var (skin, source) in new[] { ("DEV_WING", library.Skin("FORTUNE", "DEV_WING")!), ("DEV_WING", PaintBitmap.Load(File.ReadAllBytes(Path.Combine(ctx.ScratchDir, "a1", "packs", "v10", "devastator_v10", "planes", "player_pfighter", "paint", "FORTUNE", "DEV_WING.BM")))!) })
        {
            foreach (int scale in new[] { 1, 2, 4 })
            {
                int w = source.Width * scale, h = source.Height * scale;
                var bm = Enlarge(source, scale);
                var big = PatternLibrary.Load(RofFiles.Of(new Dictionary<string, byte[]> { [$"ASSETS/GRAPHICS/FORTUNE/{skin}.BM"] = Write(bm) }));
                big.Skin("FORTUNE", skin);
                var scheme = new PaintScheme { Pattern = "fortune", Color1 = Colors.Red, Color2 = Colors.Black, Color3 = Colors.White };
                Rect2I all = new(0, 0, w, h), dab = new(w / 4, h / 4, 64, 64), square = new(0, 0, Math.Min(w, 256), Math.Min(h, 256));
                double whole = Median(15, () => new PlanePainter(textures, big, scheme, "dev").Substitute(skin.ToLowerInvariant(), null), RenderingServer.ForceSync);
                var pixels = new byte[w * h * 4];
                double compose = Median(15, () => Compose(bm, pixels, all, parallel: false));
                double spread = Median(15, () => Compose(bm, pixels, all, parallel: true));
                double small = Median(101, () => Compose(bm, pixels, dab, parallel: false));
                double large = Median(101, () => Compose(bm, pixels, square, parallel: false));
                var chain = Chain(w, h);
                pixels.CopyTo(chain.Data, 0);
                double mips = Median(15, () =>
                {
                    using var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
                    img.GenerateMipmaps();
                });
                Shrink(chain, all);
                using (var theirs = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels))
                {
                    theirs.GenerateMipmaps();
                    var other = theirs.GetData();
                    int off = 0, most = 0;
                    for (int i = 0; i < other.Length; i++)
                    {
                        int d = Math.Abs(other[i] - chain.Data[i]);
                        off += d == 0 ? 0 : 1;
                        most = Math.Max(most, d);
                    }

                    log.WriteLine(F($"   own mip chain against Godot's: {off} of {other.Length} bytes differ, by at most {most}"));
                }

                double mipSmall = Median(101, () => Shrink(chain, dab));
                double mipLarge = Median(101, () => Shrink(chain, square));
                Image Fresh() => Image.CreateFromData(w, h, true, Image.Format.Rgba8, chain.Data);
                var texture = TextureUpload.Create(Fresh());
                RenderingServer.ForceSync();
                double hand = Median(31, () => TextureUpload.Replace(texture, Fresh()), RenderingServer.ForceSync);
                double upload = Median(31, () =>
                {
                    TextureUpload.Replace(texture, Fresh());
                    RenderingServer.ForceSync();
                });
                double part64 = PartUpload(w, h, chain, 64), part256 = PartUpload(w, h, chain, 256);
                log.WriteLine(F($"{skin} {scale}x {w}x{h}: painter whole {whole:0.00}; composite whole {compose:0.00}, on all threads {spread:0.00}, 64 {small:0.000}, 256 {large:0.000}; mips whole {mips:0.00}, 64 {mipSmall:0.000}, 256 {mipLarge:0.000}; whole upload caller {hand:0.00}, caller and render thread {upload:0.00}; part upload 64 {part64:0.000}, 256 {part256:0.000} ms"));
                log.Flush();
            }
        }

        FrameCost(ctx, log);
    }

    [Suite("probe-paint-size", "throwaway: the packed size of plausible paint jobs at 1x, 2x and 4x")]
    internal static void Size(TestContext ctx)
    {
        var (textures, library) = Data(ctx);
        using var log = Report(ctx, "size.txt");
        using var photo = Image.LoadFromFile(System.Environment.GetEnvironmentVariable("CSVM_PROBE_PHOTO"));
        photo.Convert(Image.Format.Rgba8);
        log.WriteLine(F($"photo {photo.GetWidth()}x{photo.GetHeight()}"));
        foreach (var plane in AirframeRegistry.Stock)
        {
            var built = Built.Make(ctx.Planes, textures, library, plane.Node);
            var skins = built.Skins(library);
            foreach (int scale in new[] { 1, 2, 4 })
            {
                var sizes = skins.Select(s => (s.W * scale, s.H * scale)).ToArray();
                var (cover, _) = Stripe(built.Tris, sizes, Pose.Side);
                var light = new long[4];
                var heavy = new long[4];
                long texels = 0;
                for (int s = 0; s < skins.Count; s++)
                {
                    var (w, h) = sizes[s];
                    texels += (long)w * h;
                    if (cover[s] is { } touched && touched.Any(b => b != 0))
                    {
                        var data = new byte[w * h * 4];
                        for (int i = 0; i < touched.Length; i++)
                        {
                            if (touched[i] != 0)
                                (data[i * 4], data[(i * 4) + 1], data[(i * 4) + 2], data[(i * 4) + 3]) = (230, 160, 20, touched[i]);
                        }

                        Add(light, data, w, h);
                    }

                    if (s == 0)
                    {
                        // The logo: a picture 64 texels wide at 1x, cut round.
                        int side = 64 * scale;
                        using var logo = Crop(photo, side, side, 3);
                        var pixels = logo.GetData();
                        for (int i = 0; i < side * side; i++)
                        {
                            float x = (i % side) - (side / 2f), y = (i / side) - (side / 2f);
                            if ((x * x) + (y * y) > side * side / 4f)
                                (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = (0, 0, 0, 0);
                        }

                        Add(light, pixels, side, side);
                    }

                    using var full = Crop(photo, w, h, s);
                    Add(heavy, full.GetData(), w, h);
                }

                log.WriteLine(F($"{plane.DisplayName} {scale}x {texels / 1e6:0.00} M texels: light deflate {light[0] / 1024.0:0} KB, png {light[1] / 1024.0:0}, webp {light[2] / 1024.0:0}; heavy deflate {heavy[0] / 1048576.0:0.00} MB, png {heavy[1] / 1048576.0:0.00}, lossless webp {heavy[2] / 1048576.0:0.00}, webp q90 {heavy[3] / 1048576.0:0.00}"));
                log.Flush();
            }

            built.Model.Free();
        }
    }

    [Suite("probe-paint-project", "throwaway: a stripe painted through the view from fuselage to wing at 4x, checked and captured")]
    internal static void Project(TestContext ctx)
    {
        var (textures, library) = Data(ctx);
        using var log = Report(ctx, "project.txt");
        var capture = (System.Environment.GetEnvironmentVariable("CSVM_PROBE_PLANES") ?? "player_bhawk").Split(',');
        foreach (var plane in AirframeRegistry.Stock)
        {
            var built = Built.Make(ctx.Planes, textures, library, plane.Node);
            var skins = built.Skins(library);
            var sizes = skins.Select(s => (s.W * 4, s.H * 4)).ToArray();
            foreach (var pose in new[] { Pose.Side, Pose.Top })
            {
                var (cover, timing) = Stripe(built.Tris, sizes, pose);
                Verify(ctx, log, built, skins, sizes, cover, pose, F($"{plane.DisplayName} {pose}: {timing}"), capture.Contains(plane.Node));
                log.Flush();
            }

            built.Model.Free();
        }
    }

    [Suite("probe-paint-gpu", "throwaway: whether a shader's integer composite gives PlanePainter's bytes, and what it costs at 4x")]
    internal static void Gpu(TestContext ctx)
    {
        const string Glsl = """
            #version 450
            layout(local_size_x = 8, local_size_y = 8) in;
            layout(set = 0, binding = 0, std430) readonly buffer A { uint shading[]; };
            layout(set = 0, binding = 1, std430) readonly buffer B { uint slots[]; };
            layout(set = 0, binding = 2, std430) readonly buffer C { uint over[]; };
            layout(set = 0, binding = 3, std430) writeonly buffer D { uint result[]; };
            layout(push_constant, std430) uniform P { uvec4 size; uvec4 c1; uvec4 c2; uvec4 c3; } p;
            uint div255(uint x) { return (257u * x + 32768u) >> 16; }
            uvec3 div3(uvec3 x) { return uvec3(div255(x.x), div255(x.y), div255(x.z)); }
            uvec3 tint(uvec3 v, uint m, uvec3 c) { return div3(div3(m * v * c) + (255u - m) * v); }
            uvec3 bytes(uint x) { return uvec3(x & 255u, (x >> 8) & 255u, (x >> 16) & 255u); }
            void main() {
                uint i = gl_GlobalInvocationID.y * p.size.x + gl_GlobalInvocationID.x;
                uvec3 m = bytes(slots[i]);
                uvec3 v = tint(tint(tint(bytes(shading[i]), m.x, p.c1.xyz), m.y, p.c2.xyz), m.z, p.c3.xyz);
                uint a = over[i] >> 24;
                v = div3(a * bytes(over[i]) + (255u - a) * v);
                result[i] = v.x | (v.y << 8) | (v.z << 16) | 0xFF000000u;
            }
            """;
        using var log = Report(ctx, "gpu.txt");
        var rd = RenderingServer.CreateLocalRenderingDevice();
        if (rd == null)
            throw new SuiteSkippedException("no rendering device");
        const int W = 4096, H = 1024, N = W * H;
        // Random bytes in every layer reach the arithmetic's corners, which a shipped skin does not.
        var random = new Random(1);
        byte[] shading = new byte[N * 4], slots = new byte[N * 4], over = new byte[N * 4], want = new byte[N * 4];
        random.NextBytes(shading);
        random.NextBytes(slots);
        random.NextBytes(over);
        int[][] colours = { new[] { 223, 0, 41 }, new[] { 25, 128, 255 }, new[] { 201, 77, 3 } };
        for (int i = 0; i < N; i++)
        {
            int o = i * 4;
            for (int c = 0; c < 3; c++)
            {
                int v = shading[o + c];
                for (int k = 0; k < 3; k++)
                    v = PlanePainter.Tint(v, slots[o + k], colours[k][c]);
                want[o + c] = (byte)PlanePainter.Over(v, over[o + c], over[o + 3]);
            }

            want[o + 3] = 255;
        }

        var spirv = rd.ShaderCompileSpirVFromSource(new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = Glsl });
        ctx.Check(spirv.CompileErrorCompute.Length == 0, $"the shader compiles: {spirv.CompileErrorCompute}");
        var shader = rd.ShaderCreateFromSpirV(spirv);
        var pipeline = rd.ComputePipelineCreate(shader);
        var buffers = new[] { shading, slots, over, new byte[N * 4] }.Select(b => rd.StorageBufferCreate((uint)b.Length, b)).ToArray();
        var uniforms = new Godot.Collections.Array<RDUniform>();
        for (int i = 0; i < buffers.Length; i++)
        {
            var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer, Binding = i };
            uniform.AddId(buffers[i]);
            uniforms.Add(uniform);
        }

        var set = rd.UniformSetCreate(uniforms, shader, 0);
        var push = new[] { new[] { W, H, 0 } }.Concat(colours).SelectMany(c => c.Append(0)).SelectMany(v => BitConverter.GetBytes((uint)v)).ToArray();
        double time = Median(31, () =>
        {
            long list = rd.ComputeListBegin();
            rd.ComputeListBindComputePipeline(list, pipeline);
            rd.ComputeListBindUniformSet(list, set, 0);
            rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
            rd.ComputeListDispatch(list, W / 8, H / 8, 1);
            rd.ComputeListEnd();
            rd.Submit();
            rd.Sync();
        });
        var got = rd.BufferGetData(buffers[3]);
        int off = Enumerable.Range(0, got.Length).Count(i => got[i] != want[i]);
        log.WriteLine(F($"{RenderingServer.GetVideoAdapterName()}: {off} of {got.Length} bytes differ from PlanePainter's arithmetic over random layers; whole 4096x1024 composite {time:0.00} ms submit to finish"));
        ctx.Same(0, off, $"bytes the shader composites differently");
        foreach (var rid in new[] { set, pipeline, shader }.Concat(buffers))
            rd.FreeRid(rid);
        rd.Free();
    }

    private static (TextureArchive Textures, PatternLibrary Library) Data(TestContext ctx)
    {
        var set = ctx.ChapterTextures(Chapter);
        ctx.RequireData(set, $"{Chapter} textures");
        return (new TextureArchive(set), PatternLibrary.Load(RofFiles.For(ctx.DataRoot)));
    }

    private static StreamWriter Report(TestContext ctx, string name)
    {
        string dir = Path.Combine(ctx.ScratchDir, "a1");
        Directory.CreateDirectory(dir);
        return new StreamWriter(File.Create(Path.Combine(dir, name)));
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static double Area(Tri t) => (t.B - t.A).Cross(t.C - t.A).Length() * 0.5;

    private static Vector3 Normal(Tri t) => (t.B - t.A).Cross(t.C - t.A).Normalized();

    private static bool Wraps(Tri t) =>
        new[] { t.Ua, t.Ub, t.Uc }.Any(u => u.X < -0.01f || u.Y < -0.01f || u.X > 1.01f || u.Y > 1.01f);

    // One skin's shared texels at twice its size: texels that show at two or more places of the plane,
    // and those that still do once every triangle's left and right halves have textures of their own.
    private static void Survey(StreamWriter log, Tri[] tris, int skin, Skin size)
    {
        const int Scale = 2;
        int w = size.W * Scale, h = size.H * Scale, used = 0, shared = 0, split = 0, mirror = 0, most = 0, byPart = 0;
        var at = new List<(int Tri, Vector3 P)>?[w * h];
        Raster(tris, skin, w, h, (i, t, p) => (at[i] ??= new()).Add((t, p)));
        var parts = new Dictionary<string, int>();
        foreach (var list in at)
        {
            if (list == null)
                continue;
            used++;
            var places = new List<(Vector3 P, Vector3 N, string Part)>();
            foreach (var (t, p) in list)
            {
                var n = Normal(tris[t]);
                // Two triangles in one place and facing one way are one place; a plate's two faces are two.
                if (!places.Any(o => o.P.DistanceTo(p) < 0.05f && o.N.Dot(n) > 0f))
                    places.Add((p, n, Family(tris[t].Part)));
            }

            foreach (string part in list.Select(l => Family(tris[l.Tri].Part)).Distinct())
                parts[part] = parts.GetValueOrDefault(part) + 1;
            most = Math.Max(most, places.Count);
            if (places.Count < 2)
                continue;
            shared++;
            bool Left((Vector3 P, Vector3 N) o) => MathF.Abs(o.P.X) > 0.06f ? o.P.X < 0f : o.N.X < 0f;
            int left = places.Count(o => Left((o.P, o.N)));
            if (left > 1 || places.Count - left > 1)
            {
                split++;
                if (places.GroupBy(o => (Left((o.P, o.N)), o.Part)).Any(g => g.Count() > 1))
                    byPart++;
            }
            else if (new Vector3(-places[0].P.X, places[0].P.Y, places[0].P.Z).DistanceTo(places[1].P) < 0.1f)
                mirror++;
        }

        double Part(int n) => (double)n / Math.Max(used, 1);
        log.WriteLine(F($"   {size.Name} {size.W}x{size.H}: used {(double)used / (w * h):P0}; shared {Part(shared):P0}, of it exact left/right mirror {Part(mirror):P0}, still shared with sides split {Part(split):P0}, and with every part apart too {Part(byPart):P0}, up to {most} places; on {string.Join(", ", parts.OrderByDescending(p => p.Value).Where(p => Part(p.Value) > 0.01).Select(p => F($"{p.Key} {Part(p.Value):P0}")))}"));
    }

    // A part's side-free name: the last node on its path that says more than a group number.
    private static string Family(string part)
    {
        var names = part.Split('/').Where(n => !System.Text.RegularExpressions.Regex.IsMatch(n, @"^(g|o|l)\d+$|^nearest$")).ToArray();
        return names.Length == 0 ? part : names[^1];
    }

    // Texel centres a quarter texel inside every edge of a skin's triangles, so triangles that only
    // share an edge share none.
    private static void Raster(Tri[] tris, int skin, int w, int h, Action<int, int, Vector3> visit)
    {
        for (int t = 0; t < tris.Length; t++)
        {
            if (tris[t].Skin != skin)
                continue;
            var tri = tris[t];
            var s = new Vector2(w, h);
            Vector2 a = tri.Ua * s, b = tri.Ub * s, c = tri.Uc * s;
            float area = (b - a).Cross(c - a);
            if (MathF.Abs(area) < 1e-6f)
                continue;
            float edge = 0.25f * MathF.Max((b - a).Length(), MathF.Max((c - b).Length(), (a - c).Length())) / MathF.Abs(area);
            for (int y = (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y <= MathF.Max(a.Y, MathF.Max(b.Y, c.Y)); y++)
            {
                for (int x = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))); x <= MathF.Max(a.X, MathF.Max(b.X, c.X)); x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float wb = (p - a).Cross(c - a) / area, wc = (b - a).Cross(p - a) / area;
                    if (wb > edge && wc > edge && wb + wc < 1f - edge)
                        visit((Mathf.PosMod(y, h) * w) + Mathf.PosMod(x, w), t, tri.At(wb, wc));
                }
            }
        }
    }

    // A name for the skins' UV triangles that ignores triangle and corner order.
    private static string Hash(Tri[] tris, List<Skin> skins, int grid)
    {
        string Corner(Vector2 u) => F($"{Mathf.RoundToInt(u.X * grid)}/{Mathf.RoundToInt(u.Y * grid)}");
        string One(int skin)
        {
            var lines = tris.Where(t => t.Skin == skin).Select(t => string.Join(",", new[] { t.Ua, t.Ub, t.Uc }.Select(Corner).Order(StringComparer.Ordinal)));
            return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(string.Join(";", lines.Order(StringComparer.Ordinal)))))[..8];
        }

        return string.Join(" ", skins.Select((s, i) => s.Name + "=" + One(i)));
    }

    // Gamez triangles the near model leaves out: the farther detail levels, or the intact panels of player_damage_off.
    private static Tri[] Others(GameZ gamez, string plane, List<Skin> skins, bool far)
    {
        var found = new List<Tri>();
        void Walk(GameZNode node, Transform3D at, bool inside)
        {
            if (node.Name.StartsWith("cockpit", StringComparison.OrdinalIgnoreCase) || node.Name.Equals("destroyed", StringComparison.OrdinalIgnoreCase) || node.Name.Equals("shadow", StringComparison.OrdinalIgnoreCase))
                return;
            at *= node.Local ?? Transform3D.Identity;
            inside |= far ? node.Kind == "Lod" && node.LodRangeMin != 0f : node.Name.Equals("player_damage_off", StringComparison.OrdinalIgnoreCase);
            if (inside && node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count)
            {
                var mesh = gamez.Meshes[node.MeshIndex];
                foreach (var poly in mesh.Polygons)
                {
                    if (poly.MaterialIndex < 0 || poly.UvCoords is not { } uvs || gamez.Materials[poly.MaterialIndex].TextureName is not { } name)
                        continue;
                    int skin = skins.FindIndex(s => s.Texture.Equals(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase));
                    Vector3 Point(int corner) => at * mesh.Vertices[poly.VertexIndices[corner]];
                    for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
                    {
                        // UVs by corner position, never by vertex id: one vertex can carry two.
                        var (a, b, c) = poly.TriangleStrip ? (i, i + 1, i + 2) : (0, i + 1, i + 2);
                        found.Add(new Tri { A = Point(a), B = Point(b), C = Point(c), Ua = uvs[a], Ub = uvs[b], Uc = uvs[c], Skin = skin, Texture = name, Part = node.Name });
                    }
                }
            }

            foreach (int child in node.Children)
                Walk(gamez.Nodes[child], at, inside);
        }

        Walk(gamez.FindByName(plane)!, Transform3D.Identity, false);
        return found.ToArray();
    }

    // A painter's composite over one rectangle: the same calls PlanePainter.SkinImage makes per texel.
    private static void Compose(PaintBitmap bm, byte[] data, Rect2I rect, bool parallel)
    {
        int w = bm.Width, h = bm.Height;
        var tints = new[] { new[] { 255, 0, 0 }, new[] { 0, 0, 0 }, new[] { 255, 255, 255 } };
        var slots = new[] { bm.Slot1, bm.Slot2, bm.Slot3 };
        void Row(int y)
        {
            for (int x = rect.Position.X; x < rect.End.X; x++)
            {
                int j = ((h - 1 - y) * w) + x, s = j * 3;
                int r = bm.Shading[s], g = bm.Shading[s + 1], b = bm.Shading[s + 2];
                for (int k = 0; k < 3; k++)
                {
                    int m = slots[k][j];
                    r = PlanePainter.Tint(r, m, tints[k][0]);
                    g = PlanePainter.Tint(g, m, tints[k][1]);
                    b = PlanePainter.Tint(b, m, tints[k][2]);
                }

                int o = j * 4;
                if (bm.HasOverlay && bm.Overlay![o + 3] is var a and > 0)
                {
                    r = PlanePainter.Over(r, bm.Overlay[o], a);
                    g = PlanePainter.Over(g, bm.Overlay[o + 1], a);
                    b = PlanePainter.Over(b, bm.Overlay[o + 2], a);
                }

                int d = ((y * w) + x) * 4;
                data[d] = (byte)r;
                data[d + 1] = (byte)g;
                data[d + 2] = (byte)b;
                data[d + 3] = 255;
            }
        }

        if (parallel)
        {
            System.Threading.Tasks.Parallel.For(rect.Position.Y, rect.End.Y, Row);
            return;
        }

        for (int y = rect.Position.Y; y < rect.End.Y; y++)
            Row(y);
    }

    private static MipChain Chain(int w, int h)
    {
        var levels = new List<(int At, int W, int H)>();
        int at = 0;
        while (true)
        {
            levels.Add((at, w, h));
            at += w * h * 4;
            if (w == 1 && h == 1)
                break;
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
        }

        return new MipChain(new byte[at], levels);
    }

    // The box-filtered levels under one changed rectangle.
    private static void Shrink(MipChain chain, Rect2I rect)
    {
        for (int l = 1; l < chain.Levels.Count; l++)
        {
            var (from, pw, ph) = chain.Levels[l - 1];
            var (to, w, h) = chain.Levels[l];
            var start = rect.Position / 2;
            rect = new Rect2I(start, ((rect.End + Vector2I.One) / 2) - start).Intersection(new Rect2I(0, 0, w, h));
            for (int y = rect.Position.Y; y < rect.End.Y; y++)
            {
                for (int x = rect.Position.X; x < rect.End.X; x++)
                {
                    int x1 = Math.Min((x * 2) + 1, pw - 1), y1 = Math.Min((y * 2) + 1, ph - 1);
                    int a = from + (((y * 2 * pw) + (x * 2)) * 4), b = from + (((y * 2 * pw) + x1) * 4);
                    int c = from + (((y1 * pw) + (x * 2)) * 4), d = from + (((y1 * pw) + x1) * 4), o = to + (((y * w) + x) * 4);
                    for (int k = 0; k < 4; k++)
                        chain.Data[o + k] = (byte)((chain.Data[a + k] + chain.Data[b + k] + chain.Data[c + k] + chain.Data[d + k] + 2) >> 2);
                }
            }
        }
    }

    // A changed square and its mips sent alone: one small staging texture a level, copied into place on
    // the render thread. The median of 31 in milliseconds there.
    private static double PartUpload(int w, int h, MipChain chain, int side)
    {
        if (RenderingServer.GetRenderingDevice() == null || (h / 4) + side > h)
            return double.NaN;
        var times = new List<double>();
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            var rd = RenderingServer.GetRenderingDevice();
            const RenderingDevice.DataFormat Format = RenderingDevice.DataFormat.R8G8B8A8Unorm;
            var target = rd.TextureCreate(
                new RDTextureFormat
                {
                    Width = (uint)w,
                    Height = (uint)h,
                    Mipmaps = (uint)chain.Levels.Count,
                    Format = Format,
                    UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanCopyToBit | RenderingDevice.TextureUsageBits.CanUpdateBit,
                },
                new RDTextureView(),
                new Godot.Collections.Array<byte[]> { chain.Data });
            for (int n = 0; n < 31; n++)
            {
                var watch = Stopwatch.StartNew();
                int size = side, x = w / 4, y = h / 4;
                var rids = new List<Rid>();
                for (int l = 0; l < chain.Levels.Count && size > 0; l++)
                {
                    var (at, lw, lh) = chain.Levels[l];
                    if (x + size > lw || y + size > lh)
                        break;
                    var part = new byte[size * size * 4];
                    for (int row = 0; row < size; row++)
                        Buffer.BlockCopy(chain.Data, at + ((((y + row) * lw) + x) * 4), part, row * size * 4, size * 4);
                    var staging = rd.TextureCreate(
                        new RDTextureFormat { Width = (uint)size, Height = (uint)size, Format = Format, UsageBits = RenderingDevice.TextureUsageBits.CanCopyFromBit | RenderingDevice.TextureUsageBits.CanUpdateBit },
                        new RDTextureView(),
                        new Godot.Collections.Array<byte[]> { part });
                    rd.TextureCopy(staging, target, Vector3.Zero, new Vector3(x, y, 0), new Vector3(size, size, 1), 0, (uint)l, 0, 0);
                    rids.Add(staging);
                    size /= 2;
                    x /= 2;
                    y /= 2;
                }

                times.Add(watch.Elapsed.TotalMilliseconds);
                foreach (var rid in rids)
                    rd.FreeRid(rid);
            }

            rd.FreeRid(target);
        }));
        RenderingServer.ForceSync();
        times.Sort();
        return times.Count == 0 ? double.NaN : times[times.Count / 2];
    }

    // Whole frames: a drawn quad whose 4096x1024 texture is replaced every frame, against the same still.
    private static void FrameCost(TestContext ctx, StreamWriter log)
    {
        var chain = Chain(4096, 1024);
        Image Fresh() => Image.CreateFromData(4096, 1024, true, Image.Format.Rgba8, chain.Data);
        var texture = TextureUpload.Create(Fresh());
        var quad = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(4f, 1f) }, MaterialOverride = new StandardMaterial3D { AlbedoTexture = texture } };
        var (view, camera) = View(new Vector2I(1920, 1080), quad);
        ctx.Host.AddChild(view);
        camera.Position = new Vector3(0f, 0f, 2f);
        camera.ForceUpdateTransform();
        void Frame()
        {
            RenderingServer.ForceDraw(false);
            RenderingServer.ForceSync();
        }

        for (int i = 0; i < 20; i++)
            Frame();
        double still = Median(61, Frame);
        double moving = Median(61, () =>
        {
            TextureUpload.Replace(texture, Fresh());
            Frame();
        });
        log.WriteLine(F($"frame drawing a 4096x1024 texture unchanged {still:0.00} ms, replaced whole {moving:0.00} ms"));
        ctx.Host.RemoveChild(view);
        view.Free();
    }

    private static double Median(int runs, Action body, Action? after = null)
    {
        // Enough warm-up calls for the JIT's optimised tier on the short bodies.
        for (int i = 0; i < Math.Min(runs, 40); i++)
            body();
        after?.Invoke();
        var times = new double[runs];
        for (int i = 0; i < runs; i++)
        {
            var watch = Stopwatch.StartNew();
            body();
            times[i] = watch.Elapsed.TotalMilliseconds;
            after?.Invoke();
        }

        Array.Sort(times);
        return times[runs / 2];
    }

    private static PaintBitmap Enlarge(PaintBitmap bm, int scale)
    {
        int w = bm.Width * scale, h = bm.Height * scale;
        byte[] Plane(byte[] from, int channels)
        {
            var to = new byte[w * h * channels];
            for (int i = 0; i < to.Length; i++)
            {
                int at = i / channels;
                to[i] = from[((((at / w / scale) * bm.Width) + (at % w / scale)) * channels) + (i % channels)];
            }

            return to;
        }

        return new PaintBitmap
        {
            Width = w,
            Height = h,
            Shading = Plane(bm.Shading, 3),
            Slot1 = Plane(bm.Slot1, 1),
            Slot2 = Plane(bm.Slot2, 1),
            Slot3 = Plane(bm.Slot3, 1),
            Overlay = bm.Overlay == null ? null : Plane(bm.Overlay, 4),
            HasOverlay = bm.HasOverlay,
        };
    }

    private static byte[] Write(PaintBitmap bm) =>
        new[] { (byte)bm.Height, (byte)(bm.Height >> 8), (byte)bm.Width, (byte)(bm.Width >> 8) }
            .Concat(bm.Shading).Concat(bm.Slot1).Concat(bm.Slot2).Concat(bm.Slot3).Concat(bm.Overlay ?? Array.Empty<byte>()).ToArray();

    private static void Add(long[] sums, byte[] rgba, int w, int h)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(rgba);
        sums[0] += packed.Length;
        using var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, rgba);
        sums[1] += image.SavePngToBuffer().Length;
        sums[2] += image.SaveWebpToBuffer(false).Length;
        sums[3] += image.SaveWebpToBuffer(true, 0.9f).Length;
    }

    // The n-th patch of the photo at its own sharpness, scaled up only where the skin is larger than it.
    private static Image Crop(Image photo, int w, int h, int n)
    {
        float fit = MathF.Max(1f, MathF.Max((float)w / photo.GetWidth(), (float)h / photo.GetHeight()));
        int pw = (int)(w / fit), ph = (int)(h / fit);
        int x = n * 577 % (photo.GetWidth() - pw + 1), y = n * 331 % (photo.GetHeight() - ph + 1);
        var part = photo.GetRegion(new Rect2I(x, y, pw, ph));
        if (pw != w || ph != h)
            part.Resize(w, h, Image.Interpolation.Lanczos);
        return part;
    }

    private static (byte[]?[] Cover, string Timing) Stripe(Tri[] tris, (int W, int H)[] sizes, Pose pose)
    {
        var watch = Stopwatch.StartNew();
        var projection = new ScreenProjection(tris, sizes);
        double prepare = watch.Elapsed.TotalMilliseconds;
        var (camera, view) = Look(tris, pose);
        var outline = Outline(tris, camera, view);
        byte[]?[] cover = projection.Cover(view, camera.Origin, ViewSize, outline);
        double time = Median(9, () => projection.Cover(view, camera.Origin, ViewSize, outline));
        var middle = outline.Aggregate((a, b) => a + b) / outline.Length;
        var dab = Enumerable.Range(0, 16).Select(i => middle + (Vector2.Right.Rotated(i * Mathf.Tau / 16f) * 24f)).ToArray();
        double dabTime = Median(31, () => projection.Cover(view, camera.Origin, ViewSize, dab));
        return (cover, F($"prepare {prepare:0} ms, stripe {time:0.0} ms, 48-pixel dab {dabTime:0.0} ms"));
    }

    private static (Transform3D Camera, Projection View) Look(Tri[] tris, Pose pose)
    {
        var box = Box(tris);
        var from = (pose switch
        {
            Pose.Side => new Vector3(-0.75f, 0.55f, -0.75f),
            Pose.Top => new Vector3(0.05f, 1f, 0.12f),
            Pose.Below => new Vector3(-0.6f, -0.7f, 0.5f),
            _ => new Vector3(0.75f, 0.45f, 0.75f),
        }).Normalized();
        float reach = box.Size.Length() * 0.5f;
        var camera = new Transform3D(Basis.Identity, box.GetCenter() + (from * reach * 2.2f)).LookingAt(box.GetCenter(), Vector3.Up);
        var projection = Projection.CreatePerspective(40f, ViewSize.X / ViewSize.Y, 0.1f, 200f, false);
        return (camera, projection * new Projection(camera.AffineInverse()));
    }

    // A stripe a person would draw: from over the fuselage out along one wing, where the plane is widest.
    private static Vector2[] Outline(Tri[] tris, Transform3D camera, Projection view)
    {
        var box = Box(tris);
        float side = camera.Origin.X < 0f ? -1f : 1f, half = box.Size.X * 0.5f, width = box.Size.Z * 0.035f;
        var tip = tris.Where(t => t.Skin >= 0).SelectMany(t => new[] { t.A, t.B, t.C }).Where(p => MathF.Abs(p.X) > half * 0.6f).ToList();
        float z = tip.Average(p => p.Z), y = tip.Average(p => p.Y);
        Vector2 On(float x, float up, float along)
        {
            var p = ScreenProjection.Project(view, ViewSize, new Vector3(x, up, along))!.Value;
            return new Vector2(p.X, p.Y);
        }

        float top = MathF.Min(box.End.Y, y + 1.2f), inner = -side * half * 0.12f, outer = side * half * 0.8f;
        return new[] { On(inner, top, z - width), On(outer, y, z - width), On(outer, y, z + width), On(inner, top, z + width) };
    }

    private static Aabb Box(Tri[] tris)
    {
        var box = new Aabb(tris[0].A, Vector3.Zero);
        foreach (var t in tris)
            box = box.Expand(t.A).Expand(t.B).Expand(t.C);
        return box;
    }

    // Draws the plane with the coverage on it and counts, off the GPU's own depth test, what the pixels
    // in and outside the outline show. Then paints the real skins and captures them from three sides.
    private static void Verify(TestContext ctx, StreamWriter log, Built built, List<Skin> skins, (int W, int H)[] sizes, byte[]?[] cover, Pose pose, string head, bool captures)
    {
        var (camera, view) = Look(built.Tris, pose);
        var outline = Outline(built.Tris, camera, view);
        var (window, eye) = View(new Vector2I((int)ViewSize.X, (int)ViewSize.Y), built.Model);
        ctx.Host.AddChild(window);
        // A suite runs inside one frame, so nothing else flushes the nested nodes' transforms to the renderer.
        foreach (var node in built.Model.FindChildren("*", "Node3D", true, false))
            ((Node3D)node).ForceUpdateTransform();
        var surfaces = built.Surfaces().ToList();
        try
        {
            var flat = skins.Select((s, i) => new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoTexture = TextureUpload.Create(Image.CreateFromData(sizes[i].W, sizes[i].H, false, Image.Format.L8, (byte[]?)cover[i]?.Clone() ?? new byte[sizes[i].W * sizes[i].H])),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                CullMode = BaseMaterial3D.CullModeEnum.Front,
            }).ToList();
            var none = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0f, 0f, 1f), CullMode = BaseMaterial3D.CullModeEnum.Front };
            foreach (var (mesh, surface, texture) in surfaces)
            {
                int skin = skins.FindIndex(s => s.Texture.Equals(texture, StringComparison.OrdinalIgnoreCase));
                mesh.SetSurfaceOverrideMaterial(surface, skin >= 0 ? flat[skin] : none);
            }

            eye.Transform = camera;
            eye.ForceUpdateTransform();
            using var seen = Shot(window);
            int on = 0, gap = 0, spill = 0, other = 0;
            // What a pixel left unpainted shows, and how far the nearest drawn surface lies in front of it.
            var blame = new Dictionary<string, int>();
            var drawn = built.Tris.Where(t => t.DoubleSided || Normal(t).Dot(camera.Origin - t.A) > 0f).ToArray();
            void Blame(int x, int y)
            {
                if (gap % 7 != 0)
                    return;
                var ray = (camera.Basis * new Vector3((((x + 0.5f) / ViewSize.X) - 0.5f) * 2f * ViewSize.X / ViewSize.Y * MathF.Tan(Mathf.DegToRad(20f)), (0.5f - ((y + 0.5f) / ViewSize.Y)) * 2f * MathF.Tan(Mathf.DegToRad(20f)), -1f)).Normalized();
                var hits = new List<(float Far, Tri Tri, Vector2 Uv)>();
                foreach (var t in drawn)
                {
                    Vector3 e1 = t.B - t.A, e2 = t.C - t.A, q = ray.Cross(e2), s = camera.Origin - t.A, r = s.Cross(e1);
                    float det = e1.Dot(q), u = s.Dot(q) / det, v = ray.Dot(r) / det;
                    if (MathF.Abs(det) > 1e-9f && u >= 0f && v >= 0f && u + v <= 1f)
                        hits.Add((e2.Dot(r) / det, t, t.Ua + ((t.Ub - t.Ua) * u) + ((t.Uc - t.Ua) * v)));
                }

                hits.Sort((a, b) => a.Far.CompareTo(b.Far));
                int at = hits.FindIndex(h => h.Tri.Skin >= 0);
                if (at < 0)
                    return;
                string key = string.Join(" < ", hits.Take(3).Select(h => F($"{h.Tri.Part}:{h.Tri.Texture}{(h.Tri.DoubleSided ? " two-sided" : string.Empty)}{(h.Tri.Occludes ? string.Empty : " prop")} +{h.Far - hits[0].Far:0.00} uv {h.Tri.Ua.X:0.000},{h.Tri.Ua.Y:0.000} {h.Tri.Ub.X:0.000},{h.Tri.Ub.Y:0.000} {h.Tri.Uc.X:0.000},{h.Tri.Uc.Y:0.000} at {Area(h.Tri):0.00} m2")));
                blame[key] = blame.GetValueOrDefault(key) + 7;
            }

            for (int y = 0; y < seen.GetHeight(); y++)
            {
                for (int x = 0; x < seen.GetWidth(); x++)
                {
                    var c = seen.GetPixel(x, y);
                    if (c.G > c.R + 0.2f)
                        continue; // background
                    bool plain = c.B > c.R + 0.2f;
                    float depth = ScreenProjection.Depth(outline, new Vector2(x + 0.5f, y + 0.5f));
                    if (depth > 1.5f)
                    {
                        if (plain)
                            other++;
                        else if (c.R > 0.5f)
                            on++;
                        else
                        {
                            gap++;
                            Blame(x, y);
                        }
                    }
                    else if (depth < -1.5f && !plain && c.R > 0.5f)
                    {
                        spill++;
                    }
                }
            }

            // Painted texels that also lie somewhere else on the plane.
            long painted = 0, elsewhere = 0;
            for (int s = 0; s < skins.Count; s++)
            {
                if (cover[s] is not { } c)
                    continue;
                painted += c.Count(b => b > 127);
                var points = new Vector3?[c.Length];
                var twice = new bool[c.Length];
                Raster(built.Tris, s, sizes[s].W, sizes[s].H, (i, _, p) =>
                {
                    if (c[i] <= 127)
                        return;
                    twice[i] |= points[i] is { } first && first.DistanceTo(p) > 0.05f;
                    points[i] ??= p;
                });
                elsewhere += twice.Count(b => b);
            }

            log.WriteLine(F($"{head}; inside the outline {on} painted, {gap} unpainted, {other} not paintable; outside {spill} painted; {painted} texels, {(double)elsewhere / Math.Max(painted, 1):P0} also elsewhere; skins {string.Join(",", skins.Where((_, i) => cover[i]?.Any(b => b > 127) == true).Select(s => s.Name))}"));
            foreach (var (key, count) in blame.OrderByDescending(b => b.Value).Take(5).Where(b => b.Value > 30))
                log.WriteLine(F($"      unpainted {count}: {key}"));
            foreach (var (mesh, surface, _) in surfaces)
                mesh.SetSurfaceOverrideMaterial(surface, null);
            if (!captures)
                return;
            seen.SavePng(Path.Combine(ctx.ScratchDir, "a1", F($"{built.Prefix}-{pose}-mask.png")));
            foreach (var (material, name) in built.Materials)
            {
                int skin = skins.FindIndex(s => s.Texture.Equals(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase));
                if (skin < 0 || cover[skin] is not { } c || material.GetShaderParameter("albedo_tex").As<Texture2D>() is not { } texture)
                    continue;
                using var image = TextureUpload.ReadBack(texture);
                image.ClearMipmaps();
                image.Convert(Image.Format.Rgba8);
                image.Resize(sizes[skin].W, sizes[skin].H, Image.Interpolation.Bilinear);
                var data = image.GetData();
                for (int i = 0; i < c.Length; i++)
                {
                    data[i * 4] = (byte)PlanePainter.Over(data[i * 4], 30, c[i]);
                    data[(i * 4) + 1] = (byte)PlanePainter.Over(data[(i * 4) + 1], 210, c[i]);
                    data[(i * 4) + 2] = (byte)PlanePainter.Over(data[(i * 4) + 2], 60, c[i]);
                }

                var done = Image.CreateFromData(sizes[skin].W, sizes[skin].H, false, Image.Format.Rgba8, data);
                done.GenerateMipmaps();
                material.SetShaderParameter("albedo_tex", TextureUpload.Create(done));
            }

            foreach (var from in new[] { pose, Pose.Below, Pose.Far })
            {
                eye.Transform = Look(built.Tris, from).Camera;
                eye.ForceUpdateTransform();
                using var shot = Shot(window);
                if (from == pose)
                {
                    // The outline itself as a thin white line, so a gap beside it shows.
                    for (int i = 0; i < outline.Length; i++)
                    {
                        for (float t = 0f; t < 1f; t += 0.0008f)
                        {
                            var p = outline[i].Lerp(outline[(i + 1) % outline.Length], t);
                            if (p.X >= 0f && p.Y >= 0f && p.X < ViewSize.X && p.Y < ViewSize.Y)
                                shot.SetPixel((int)p.X, (int)p.Y, Colors.White);
                        }
                    }
                }

                shot.SavePng(Path.Combine(ctx.ScratchDir, "a1", F($"{built.Prefix}-{pose}-from-{from}.png")));
            }

            built.Builder.Repaint(built.Scheme);
        }
        finally
        {
            window.RemoveChild(built.Model);
            ctx.Host.RemoveChild(window);
            window.Free();
        }
    }

    private static Image Shot(SubViewport view)
    {
        for (int i = 0; i < 4; i++)
            RenderingServer.ForceDraw(false);
        RenderingServer.ForceSync();
        return view.GetTexture().GetImage();
    }

    private static (SubViewport View, Camera3D Camera) View(Vector2I size, Node content)
    {
        var view = new SubViewport
        {
            Size = size,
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

    private sealed record MipChain(byte[] Data, List<(int At, int W, int H)> Levels);

    // A skin as the model names it and as the pattern does, at its original size.
    private sealed record Skin(string Texture, string Name, int W, int H);

    // The near model's points by texel, to ask whether another model lies over the same texels.
    private sealed class Layout
    {
        private readonly List<Skin> _skins;
        private readonly List<Vector3>?[][] _at;

        public Layout(Tri[] tris, List<Skin> skins)
        {
            _skins = skins;
            _at = skins.Select((s, i) =>
            {
                var at = new List<Vector3>?[s.W * s.H];
                Raster(tris, i, s.W, s.H, (t, _, p) => (at[t] ??= new()).Add(p));
                return at;
            }).ToArray();
        }

        public string Compare(Tri[] tris, out List<string> each)
        {
            each = new List<string>();
            var all = new List<float>();
            int outside = 0;
            for (int s = 0; s < _skins.Count; s++)
            {
                var off = new List<float>();
                int missed = 0;
                Raster(tris, s, _skins[s].W, _skins[s].H, (i, _, p) =>
                {
                    if (_at[s][i] is { } known)
                        off.Add(known.Min(k => k.DistanceTo(p)));
                    else
                        missed++;
                });
                if (off.Count + missed == 0)
                    continue;
                each.Add(_skins[s].Name + ": " + Line(off, missed));
                all.AddRange(off);
                outside += missed;
            }

            return all.Count + outside == 0 ? F($"{tris.Length} triangles, none on a painted skin")
                : F($"{tris.Length} triangles, {tris.Count(t => t.Skin >= 0)} on painted skins; ") + Line(all, outside);
        }

        private static string Line(List<float> off, int missed)
        {
            off.Sort();
            return off.Count == 0 ? "every texel outside the stock islands"
                : F($"median {off[off.Count / 2]:0.000} m, p90 {off[off.Count * 9 / 10]:0.000} m, within 0.10 m {(double)off.Count(d => d < 0.1f) / off.Count:P0}; outside the stock islands {(double)missed / (off.Count + missed):P1}");
        }
    }

    private sealed class Built
    {
        private List<Skin> _skins = new();

        public required PlaneBuilder Builder { get; init; }

        public required Node3D Model { get; init; }

        public required PaintScheme Scheme { get; init; }

        public required string Prefix { get; init; }

        public required SceneBuilder Scene { get; init; }

        public IReadOnlyList<(ShaderMaterial Material, string TextureName)> Materials => Scene.TexturedMaterials;

        public Tri[] Tris { get; private set; } = Array.Empty<Tri>();

        public static Built Make(GameZ gamez, TextureArchive textures, PatternLibrary library, string plane, bool flight = false)
        {
            var scheme = new PaintScheme { Pattern = "fortune", Color1 = new Color(0.87f, 0f, 0.16f), Color2 = new Color(0.1f, 0.1f, 0.1f), Color3 = Colors.White };
            var builder = new PlaneBuilder(gamez, textures, spinningProps: flight, scheme: scheme, patterns: library);
            var model = builder.Build(plane);
            var scene = (SceneBuilder)typeof(PlaneBuilder).GetField("_scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(builder)!;
            var built = new Built { Builder = builder, Model = model, Scheme = scheme, Prefix = builder.SkinPrefix!, Scene = scene };
            built.Assign(built.Skins(library));
            return built;
        }

        public List<Skin> Skins(PatternLibrary library)
        {
            var found = new List<Skin>();
            foreach (string name in Materials.Select(m => Path.GetFileNameWithoutExtension(m.TextureName).ToLowerInvariant()).Distinct().Order())
            {
                var bm = library.PatternsFor(Prefix).Select(p => library.Skin(p, PlanePainter.SkinNameFor(name))).FirstOrDefault(b => b != null);
                if (bm != null)
                    found.Add(new Skin(name, PlanePainter.SkinNameFor(name), bm.Width, bm.Height));
            }

            return found;
        }

        public void Assign(List<Skin> skins)
        {
            _skins = skins;
            Tris = Collect(Model, all: false);
        }

        public IEnumerable<(MeshInstance3D Mesh, int Surface, string Texture)> Surfaces(Node3D? under = null, bool all = false)
        {
            var names = new Dictionary<Material, string>();
            foreach (var (material, name) in Materials)
                names[material] = Path.GetFileNameWithoutExtension(name);
            var stack = new Stack<Node>(new[] { (Node)(under ?? Model) });
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                if (node is Node3D { Visible: false } && !all)
                    continue;
                foreach (var child in node.GetChildren())
                    stack.Push(child);
                if (node is not MeshInstance3D { Mesh: ArrayMesh mesh } instance)
                    continue;
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    if (mesh.SurfaceGetPrimitiveType(s) == Mesh.PrimitiveType.Triangles)
                        yield return (instance, s, mesh.SurfaceGetMaterial(s) is { } m && names.TryGetValue(m, out var name) ? name : string.Empty);
                }
            }
        }

        public Tri[] Collect(Node3D under, bool all)
        {
            var found = new List<Tri>();
            foreach (var (instance, s, texture) in Surfaces(under, all))
            {
                var at = Transform3D.Identity;
                var path = new List<string>();
                for (Node? n = instance; n != null; n = n == under ? null : n.GetParent())
                {
                    at = ((Node3D)n).Transform * at;
                    if (n != instance && n != under)
                        path.Insert(0, n.Name);
                }

                string part = string.Join("/", path.TakeLast(2));
                var mesh = (ArrayMesh)instance.Mesh;
                string code = (mesh.SurfaceGetMaterial(s) as ShaderMaterial)?.Shader?.Code ?? string.Empty;
                var arrays = mesh.SurfaceGetArrays(s);
                var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var uvs = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? new Vector2[points.Length] : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var order = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? Enumerable.Range(0, points.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                bool mirrored = at.Basis.Determinant() < 0f;
                // A propeller disc turns in flight and the painter looks past it.
                bool prop = path.Any(p => p.Contains("prop", StringComparison.OrdinalIgnoreCase) || p.Contains("rotor", StringComparison.OrdinalIgnoreCase));
                int skin = _skins.FindIndex(k => k.Texture.Equals(texture, StringComparison.OrdinalIgnoreCase));
                for (int i = 0; i + 2 < order.Length; i += 3)
                {
                    int a = order[i], b = order[mirrored ? i + 2 : i + 1], c = order[mirrored ? i + 1 : i + 2];
                    found.Add(new Tri
                    {
                        A = at * points[a],
                        B = at * points[b],
                        C = at * points[c],
                        Ua = uvs[a],
                        Ub = uvs[b],
                        Uc = uvs[c],
                        Skin = skin,
                        DoubleSided = code.Contains("cull_disabled", StringComparison.Ordinal),
                        Occludes = !prop,
                        Part = part,
                        Texture = texture,
                    });
                }
            }

            return found.ToArray();
        }
    }
}
