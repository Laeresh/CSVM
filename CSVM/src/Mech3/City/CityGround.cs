using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.City;

/// <summary>
/// The Enhanced city's block floor over a chapter's painted ground, drawn while <see cref="CityModels.On"/>.
/// A chapter folder's <c>ground_layout.json</c> names each paint's street bands, its variant cells and the
/// building sets standing on it. A polygon takes the floor of its paint and set (<see cref="Resolve"/>). The world
/// shader keeps the paint, authored levels and all, inside the street bands and draws a floor variant per cell of world
/// XZ elsewhere. Ground laid off the repeat's axis-aligned frames and a combination with no floor image keep the paint. Module entry:
/// docs/architecture/Mech3.md.
/// </summary>
public sealed class CityGround
{
    /// <summary>The global the floor shader reads: 1 while <see cref="CityModels.On"/>, else 0.</summary>
    public const string OnParam = "csky_city_ground";

    /// <summary>The variant pick of a world point, <c>w</c> its XZ over the repeat, under the cell uniforms. <see cref="Pick"/>
    /// is its CPU twin. The <c>city-buildings</c> suite runs this text on the GPU against it.</summary>
    internal const string PickCode = """
        uint csky_city_floor_hash(uint x) {
            x ^= x >> 16u;
            x *= 0x7feb352du;
            x ^= x >> 15u;
            x *= 0x846ca68bu;
            x ^= x >> 16u;
            return x;
        }

        uint csky_city_floor_pick(vec2 w) {
            return csky_city_floor_hash(uint(int(floor(dot(city_floor_cell.xy, w) - city_floor_origin.x)))
                ^ csky_city_floor_hash(uint(int(floor(dot(city_floor_cell.zw, w) - city_floor_origin.y))) + 0x9e3779b9u));
        }
        """;

    /// <summary>The vertex-stage line, before the view transform.</summary>
    internal const string VertexLine = "    v_city_floor_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;\n";

    // TUNE. How far inside the band the verge colour is read: past the HD pack's kerb line, on its sidewalk.
    internal const float KerbSampleInsetM = 1f;

    // TUNE. The verge colour is the darkest of the kerb point and the points this far along the kerb either side. A lamp
    // pool painted at the kerb is about 25 m long, so the darkest is the verge between pools and no pool smears.
    internal const float VergeSpanM = 16f;

    // TUNE. The metres past the kerb over which the verge colour fades to the floor. Under a pixel wider than this the fade
    // takes the pixel's width instead, so the kerb never aliases.
    internal const float KerbBlendM = 4f;

    // TUNE. How far past the kerb a painted lamp pool still shows over the floor, faded over the last LightFadeM.
    // The cblock7 paint's pools reach about 12 m past its kerbs, and its painted structure lies beyond them.
    internal const float LightReachM = 14f, LightFadeM = 6f;

    // TUNE. The paint's sRGB luma over which it counts as light, from nothing to whole. Both sit above the floor's own
    // level of about 20, so the dark paint and its black roofs never show through.
    internal const float LightKneeLo = 48f / 255f, LightKneeHi = 96f / 255f;

    // How far, in UV, a corner may sit off the U+X V+Z frame of one repeat with whole UVs on whole tiles.
    internal const float FrameSlack = 0.01f;

    // Twice the XZ area, in square metres, under which a triangle is a strip's seam and has no frame.
    internal const float ZeroAreaM2 = 1e-3f;

    // Coplanar layers lie within this of each other (VegetationGround's rule).
    internal const float CoplanarM = 0.5f;

    /// <summary>The fragment-stage declarations of the floor arm, after the mip bias include.</summary>
    internal static readonly string Declarations = $$"""
        global uniform float {{OnParam}};
        uniform sampler2DArray city_floor_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform vec4 city_floor_street0 = vec4(0.0, 0.0, 0.0, -1.0);
        uniform vec4 city_floor_street1 = vec4(0.0, 0.0, 0.0, -1.0);
        uniform vec4 city_floor_cell = vec4(0.0);
        uniform vec2 city_floor_origin = vec2(0.0);
        uniform float city_floor_tile = 256.0;
        uniform float city_floor_lamps = 1.0;
        uniform float city_floor_streets = 0.0;
        varying vec3 v_city_floor_pos;

        {{PickCode}}

        // How far past one street band's kerb uv lies in metres (0 or less inside), and a pixel's width there in metres.
        // Then the uv just inside that kerb straight across from uv, where the paint's verge colour is read.
        vec4 csky_city_floor_kerb(vec4 s, vec2 uv) {
            float c = dot(s.xy, uv) - s.z;
            float metres = city_floor_tile / max(length(s.xy), 1e-6);
            float f = fract(c + 0.5) - 0.5;
            float d = (abs(f) - s.w) * metres;
            float target = sign(f) * max(s.w - {{F(KerbSampleInsetM)}} / metres, 0.0);
            vec2 kerb = uv + s.xy * (target - f) / max(dot(s.xy, s.xy), 1e-6);
            return s.w < 0.0 ? vec4(1e6, 0.0, uv) : vec4(d, fwidth(c) * metres, kerb);
        }
        """;

    /// <summary>The fragment lines after <c>base_col</c>, the paint. UV2 holds the combination's first layer and its
    /// count, 0 to keep the paint, negative to read the floor at world XZ (turned, <see cref="Resolve"/>). The street band
    /// stays the paint, unless the floor paints its streets (<see cref="PaintsStreets"/>), and so does a transparent floor
    /// texel. Past the kerb the verge colour fades to the floor over <see cref="KerbBlendM"/>. A lamp pool stays where it
    /// outshines the floor, on a floor whose index keeps them (<see cref="LampPools"/>).
    /// ⚠ Keep every sample outside a branch: the kerb reads screen derivatives.</summary>
    internal static readonly string FragmentLines = $$"""
            uint city_floor_pick = csky_city_floor_pick(v_city_floor_pos.xz / city_floor_tile);
            float city_floor_count = abs(UV2.y);
            float city_floor_layer = UV2.x + float(city_floor_pick % uint(max(city_floor_count, 1.0) + 0.5));
            vec2 city_floor_uv = UV2.y < 0.0 ? v_city_floor_pos.xz / city_floor_tile : UV;
            vec4 city_floor_col = texture(city_floor_tex, vec3(city_floor_uv, city_floor_layer), csky_mip_bias);
            vec4 city_kerb0 = csky_city_floor_kerb(city_floor_street0, UV);
            vec4 city_kerb1 = csky_city_floor_kerb(city_floor_street1, UV);
            vec4 city_kerb = city_kerb0.x < city_kerb1.x ? city_kerb0 : city_kerb1;
            vec2 city_along = (city_kerb0.x < city_kerb1.x ? city_floor_street0.yx : city_floor_street1.yx) * vec2(-1.0, 1.0);
            city_along *= {{F(VergeSpanM)}} / city_floor_tile / max(length(city_along), 1e-6);
            vec4 city_verge = min(csky_sample_albedo(albedo_tex, city_kerb.zw),
                min(csky_sample_albedo(albedo_tex, city_kerb.zw - city_along), csky_sample_albedo(albedo_tex, city_kerb.zw + city_along)));
            vec4 city_floored = mix(city_verge, city_floor_col, max(smoothstep(0.0, max({{F(KerbBlendM)}}, city_kerb.y), city_kerb.x), city_floor_streets));
            float city_light = smoothstep({{F(Linear(LightKneeLo))}}, {{F(Linear(LightKneeHi))}}, dot(base_col.rgb, vec3(0.2126, 0.7152, 0.0722)))
                * (1.0 - smoothstep({{F(LightReachM - LightFadeM)}}, {{F(LightReachM)}}, city_kerb.x)) * city_floor_lamps;
            city_floored = mix(city_floored, max(city_floored, base_col), city_light);
            base_col.rgb = mix(base_col.rgb, city_floored.rgb, max(float(city_kerb.x > 0.0), city_floor_streets) * step(0.5, csky_city_ground) * step(0.5, city_floor_count) * city_floor_col.a);
        """;

    // The eight axis-aligned frames of one repeat, U+X V+Z first: uv = (dot(U, xz), dot(V, xz)) / repeat + whole.
    internal static readonly (Vector2 U, Vector2 V)[] Frames =
    {
        (new(1f, 0f), new(0f, 1f)), (new(0f, 1f), new(-1f, 0f)), (new(-1f, 0f), new(0f, -1f)), (new(0f, -1f), new(1f, 0f)),
        (new(1f, 0f), new(0f, -1f)), (new(-1f, 0f), new(0f, 1f)), (new(0f, 1f), new(1f, 0f)), (new(0f, -1f), new(-1f, 0f)),
    };

    private readonly Dictionary<string, Floor> _floors;
    private readonly Dictionary<(GameZNode, GameZPolygon), Vector2> _uv2;
    private readonly Dictionary<(GameZNode, GameZPolygon), (string Paint, string? Set)> _sets;
    private readonly Dictionary<GameZNode, int> _keys;
    private readonly Dictionary<(GameZNode, GameZPolygon), int> _framed;

    private CityGround(Dictionary<string, Floor> floors, Dictionary<(GameZNode, GameZPolygon), Vector2> uv2,
        Dictionary<(GameZNode, GameZPolygon), (string Paint, string? Set)> sets, Dictionary<GameZNode, int> keys,
        Dictionary<(GameZNode, GameZPolygon), int> framed, List<string> missing, float tileM)
    {
        _floors = floors;
        _uv2 = uv2;
        _sets = sets;
        _keys = keys;
        _framed = framed;
        Missing = missing;
        TileM = tileM;
    }

    /// <summary>Gets or sets the folder the floor images are read from instead of <c>&lt;chapter folder&gt;/ground</c>
    /// (<c>--city-ground=</c>). Null reads the shipped folder.</summary>
    public static string? Folder { get; set; }

    /// <summary>The value last put on the global, which a headless renderer does not read back.</summary>
    public static float Published { get; private set; }

    /// <summary>The combinations, <c>paint-set</c>, that keep the paint for want of a floor image.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>The metres of one repeat of the layout's paints, <c>conventions.tile_m</c>.</summary>
    public float TileM { get; }

    /// <summary>How many polygons draw a floor.</summary>
    public int Floored => _uv2.Values.Count(v => v.Y != 0f);

    /// <summary>Gets a value indicating whether <see cref="Fill"/> has read the floor images.</summary>
    internal bool Filled { get; private set; }

    /// <summary>Declares the global off. Must run before the first floor shader is built.</summary>
    public static void RegisterGlobal() =>
        RenderingServer.GlobalShaderParameterAdd(OnParam, RenderingServer.GlobalShaderParameterType.Float, 0f);

    /// <summary>Puts <see cref="CityModels.On"/> on the global, so the floor draws exactly with the city, and reads
    /// <paramref name="ground"/>'s floor images the first time it does (<see cref="Fill"/>).</summary>
    public static void Follow(CityGround? ground = null)
    {
        Published = CityModels.On ? 1f : 0f;
        RenderingServer.GlobalShaderParameterSet(OnParam, Published);
        if (CityModels.On)
            ground?.Fill();
    }

    /// <summary>The floor of <paramref name="chapter"/>'s world over <paramref name="gamez"/>. Null where the chapter
    /// folder holds no layout or no floor image at all, so that world builds as it always did.</summary>
    public static CityGround? Load(GameZ gamez, string chapter)
    {
        string folder = $"{CityModels.Root}/{chapter.ToUpperInvariant()}";
        string layoutPath = $"{folder}/ground_layout.json";
        if (!FileAccess.FileExists(layoutPath))
            return null;
        var clock = Stopwatch.StartNew();
        var layout = Layout.Parse(FileAccess.GetFileAsString(layoutPath));
        string dir = Folder is { Length: > 0 } f ? Rooted(f) : $"{folder}/ground";
        string indexJson = FileAccess.FileExists($"{dir}/index.json") ? FileAccess.GetFileAsString($"{dir}/index.json") : "{\"combinations\": {}}";
        var index = Files(indexJson);
        bool lamps = LampPools(indexJson), streets = PaintsStreets(indexJson);
        var floors = new Dictionary<string, Floor>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        int variants = 0;
        foreach (var (paint, spec) in layout.Paints)
        {
            int layers = 0;
            var sets = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (set, _) in spec.Sets)
            {
                var listed = new List<string>();
                foreach (string file in index.TryGetValue($"{paint}-{set}", out var named) ? named : new List<string>())
                {
                    if (FileAccess.FileExists($"{dir}/{file}") || FileAccess.FileExists(PackedPictures.PackedPath($"{dir}/{file}")))
                        listed.Add($"{dir}/{file}");
                    else
                        Log.Warn("world", $"city ground {dir}/{file}: no such file, left out");
                }
                if (listed.Count == 0)
                    missing.Add($"{paint}-{set}");
                else
                {
                    sets[set] = new Vector2(layers, listed.Count);
                    paths[set] = listed;
                    layers += listed.Count;
                }
            }
            if (layers == 0)
                continue;
            variants += layers;
            floors[paint] = new Floor(new Texture2DArray(), spec, sets, paths, lamps, streets);
        }
        if (floors.Count == 0)
        {
            Log.Info("world", $"city ground: no floor image under {dir}, {chapter}'s paint is kept");
            return null;
        }
        var resolved = Resolve(gamez, layout, out var census);
        var uv2 = new Dictionary<(GameZNode, GameZPolygon), Vector2>();
        foreach (var (at, (paint, set)) in resolved)
        {
            uv2[at] = set != null && floors.TryGetValue(paint, out var floor) && floor.Sets.TryGetValue(set, out var layers)
                ? census.Turned.Contains(at) ? new Vector2(layers.X, -layers.Y) : layers : Vector2.Zero;
        }
        var keys = Keys(gamez, uv2);
        var ground = new CityGround(floors, uv2, resolved, keys, census.Framed, missing, layout.TileM);
        Follow(ground);
        Log.Info("world",
            $"city ground: {variants} floor variant(s) for {string.Join(", ", floors.Keys)} from {dir}; placed polygons floored={ground.Floored} turned={census.Turned.Count} framed={census.Framed.Count} other_frame={census.OtherFrame} two_frames={census.TwoFrames} hand_built={census.HandBuilt.Count} kept={resolved.Count - ground.Floored - census.OtherFrame - census.TwoFrames - census.HandBuilt.Count}; placements built apart={keys.Values.Count(k => k > 1)}; paint kept for {(missing.Count == 0 ? "none" : string.Join(", ", missing))}; {clock.Elapsed.TotalMilliseconds:0} ms");
        return ground;
    }

    /// <summary>Reads the floor images into the arrays the world materials already hold, once, when the city is first
    /// drawn (<see cref="CityModels.On"/>). An unreadable file or one of another size takes a
    /// transparent layer, which keeps the paint, so every layer stays where the meshes' UV2 points.</summary>
    public void Fill()
    {
        if (Filled)
            return;
        Filled = true;
        var clock = Stopwatch.StartNew();
        foreach (var (paint, floor) in _floors)
        {
            var files = floor.Sets.OrderBy(s => s.Value.X).SelectMany(s => floor.Files[s.Key]).ToList();
            var images = files.Select(ReadImage).ToList();
            if (images.Find(i => i != null) is not { } first)
            {
                Log.Warn("world", $"city ground {paint}: no floor image reads, the paint is kept");
                images = files.Select(_ => (Image?)null).ToList();
                first = Image.CreateEmpty(4, 4, true, Image.Format.Rgba8);
            }
            bool alpha = images.Exists(i => i?.GetFormat() == Image.Format.Rgba8);
            var layers = new Godot.Collections.Array<Image>();
            for (int i = 0; i < images.Count; i++)
            {
                var image = images[i];
                if (image == null || image.GetSize() != first.GetSize())
                {
                    Log.Warn("world", $"city ground {files[i]}: unreadable or not {first.GetSize()}, drawn transparent");
                    image = Image.CreateEmpty(first.GetWidth(), first.GetHeight(), true, Image.Format.Rgba8);
                    alpha = true;
                }
                layers.Add(image);
            }
            PackedPictures.Uniform(layers);
            alpha |= layers.Any(l => l.GetFormat() == Image.Format.Rgba8);
            foreach (var image in layers)
            {
                if (alpha)
                    image.Convert(Image.Format.Rgba8);
            }
            if (floor.Array.CreateFromImages(layers) != Error.Ok)
                Log.Warn("world", $"city ground {paint}: the floor images differ in format, the paint is kept");
        }
        Log.Info("world", $"city ground: {_floors.Values.Sum(f => f.Array.GetLayers())} floor image(s) read, {clock.Elapsed.TotalMilliseconds:0} ms");
    }

    /// <summary>Whether polygons wearing <paramref name="texture"/> take the floor arm: a paint with a floor image.</summary>
    public bool Paints(string? texture) => texture != null && _floors.ContainsKey(Stem(texture));

    /// <summary>The UV2 a polygon of a paint carries where <paramref name="node"/> places it: its combination's first
    /// layer and variant count, negative turned, zero to keep the paint.</summary>
    public Vector2 Uv2Of(GameZNode? node, GameZPolygon poly) => node != null && _uv2.TryGetValue((node, poly), out var at) ? at : Vector2.Zero;

    /// <summary>The key that tells apart the floors of one mesh's placements (<see cref="Uv2Of"/>), 0 for none.</summary>
    public int FloorKey(GameZNode? node) => node != null && _keys.TryGetValue(node, out int key) ? key : 0;

    /// <summary>Sets the paint's floor uniforms on <paramref name="mat"/>.</summary>
    public void Bind(ShaderMaterial mat, string texture)
    {
        if (!_floors.TryGetValue(Stem(texture), out var floor))
            return;
        var streets = floor.Spec.Streets;
        mat.SetShaderParameter("city_floor_tex", floor.Array);
        for (int i = 0; i < 2; i++)
        {
            mat.SetShaderParameter($"city_floor_street{i}", i < streets.Count
                ? new Vector4(streets[i].Axis.X, streets[i].Axis.Y, streets[i].Centre, streets[i].Half)
                : new Vector4(0f, 0f, 0f, -1f));
        }
        var cells = floor.Spec.Cells;
        mat.SetShaderParameter("city_floor_cell", new Vector4(cells[0].Axis.X, cells[0].Axis.Y,
            cells.Count > 1 ? cells[1].Axis.X : 0f, cells.Count > 1 ? cells[1].Axis.Y : 0f));
        mat.SetShaderParameter("city_floor_origin", new Vector2(cells[0].Origin, cells.Count > 1 ? cells[1].Origin : 0f));
        mat.SetShaderParameter("city_floor_tile", floor.Spec.TileM);
        mat.SetShaderParameter("city_floor_lamps", floor.Lamps ? 1f : 0f);
        mat.SetShaderParameter("city_floor_streets", floor.Streets ? 1f : 0f);
    }

    /// <summary>Each placement of a polygon of a paint in <paramref name="layout"/> reached from <paramref name="worldName"/>,
    /// with the set standing on it. A clear one stands its own, a flagged one the clear layer beneath that takes stamps,
    /// else <c>none</c>. The set is null off the frame <see cref="InFrame"/> tests, or where one node reached twice
    /// disagrees, and on a hand-built tile over a stamping layer. A flagged polygon on a street cross may lie turned,
    /// the cross turned into itself and its set in the world's frame. A clear polygon in another of <see cref="Frames"/>
    /// stands its own set in its own UV (<see cref="Census.Framed"/>). Pure, so a hand-built world pins it.</summary>
    internal static Dictionary<(GameZNode Node, GameZPolygon Poly), (string Paint, string? Set)> Resolve(GameZ gamez, Layout layout,
        out Census census, string worldName = "world1")
    {
        var found = new Dictionary<(GameZNode Node, GameZPolygon Poly), (string Paint, string? Set)>();
        var counted = new Census();
        string? TextureOf(GameZPolygon poly) =>
            poly.MaterialIndex >= 0 && poly.MaterialIndex < gamez.Materials.Count && gamez.Materials[poly.MaterialIndex].TextureName is { } t
                ? Stem(t) : null;

        // Every clear polygon of a layout texture, as world triangles: the layers a flagged paint can stand over.
        var known = new HashSet<string>(layout.Paints.Keys.Concat(layout.Paints.Values.SelectMany(p => p.Sets.Select(s => s.Set))), StringComparer.OrdinalIgnoreCase);
        var bases = new List<(Vector3 A, Vector3 B, Vector3 C, string Texture)>();
        VegetationGround.WalkWorld(gamez, worldName, (_, mesh, xf) =>
        {
            foreach (var poly in mesh.Polygons)
            {
                if (poly.NoClutter || TextureOf(poly) is not { } tex || !known.Contains(tex))
                    continue;
                for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
                {
                    var (a, b, c) = VegetationGround.Positions(poly, i);
                    bases.Add((xf * mesh.Vertices[poly.VertexIndices[a]], xf * mesh.Vertices[poly.VertexIndices[b]],
                        xf * mesh.Vertices[poly.VertexIndices[c]], tex));
                }
            }
        });

        VegetationGround.WalkWorld(gamez, worldName, (node, mesh, xf) =>
        {
            foreach (var poly in mesh.Polygons)
            {
                if (TextureOf(poly) is not { } paint || !layout.Paints.TryGetValue(paint, out var spec))
                    continue;
                bool square = InFrame(mesh, poly, xf, 0, spec.TileM);
                bool turned = !square && poly.NoClutter && spec.Streets.Count == 2
                    && Enumerable.Range(1, Frames.Length - 1).Any(f => InFrame(mesh, poly, xf, f, spec.TileM));
                // A clear polygon in another frame stamps its set in its own UV, so its floor reads that UV too.
                int framed = square || poly.NoClutter ? 0
                    : Enumerable.Range(1, Frames.Length - 1).FirstOrDefault(f => InFrame(mesh, poly, xf, f, spec.TileM));
                string? set = !square && !turned && framed == 0 ? null
                    : !poly.NoClutter ? paint
                    : BaseUnder(Centre(mesh, poly, xf), bases) ?? "none";
                var at = (node, poly);
                // A hand-built tile over a stamping layer keeps its paint. Its floor would be laid out for the stamps the
                // city hides there (HandBuilt), not for the tile's own buildings.
                if (poly.NoClutter && set != null && set != "none" && node.Children.Any(c => CarriesMesh(gamez, c)))
                {
                    counted.HandBuilt.Add(at);
                    set = null;
                }
                else if (set == null)
                    counted.OtherFrame++;
                if (found.TryGetValue(at, out var had) && (had.Set != set || counted.Turned.Contains(at) != turned
                    || counted.Framed.GetValueOrDefault(at) != framed))
                {
                    counted.TwoFrames++;
                    set = null;
                }
                if (turned && set != null)
                    counted.Turned.Add(at);
                else
                    counted.Turned.Remove(at);
                if (framed != 0 && set != null)
                    counted.Framed[at] = framed;
                else
                    counted.Framed.Remove(at);
                found[at] = (paint, set);
            }
        });
        census = counted;
        return found;
    }

    /// <summary>The hand-built city tiles reached from <paramref name="worldName"/>, as world triangles of three corners.
    /// A tile is a flagged <c>cblock</c> polygon on a node with a mesh below it, its modelled buildings. A clear layer beneath still takes stamps (docs/org/clutter.md), which then stand inside those
    /// buildings (#363). Pure, so a hand-built world pins it.</summary>
    internal static List<Vector3> HandBuilt(GameZ gamez, string worldName = "world1")
    {
        var found = new List<Vector3>();
        VegetationGround.WalkWorld(gamez, worldName, (node, mesh, xf) =>
        {
            if (!node.Children.Any(c => CarriesMesh(gamez, c)))
                return;
            foreach (var poly in mesh.Polygons)
            {
                if (!poly.NoClutter || poly.MaterialIndex < 0 || poly.MaterialIndex >= gamez.Materials.Count
                    || gamez.Materials[poly.MaterialIndex].TextureName is not { } tex
                    || !Stem(tex).StartsWith("cblock", StringComparison.Ordinal))
                    continue;
                for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
                {
                    var (a, b, c) = VegetationGround.Positions(poly, i);
                    found.Add(xf * mesh.Vertices[poly.VertexIndices[a]]);
                    found.Add(xf * mesh.Vertices[poly.VertexIndices[b]]);
                    found.Add(xf * mesh.Vertices[poly.VertexIndices[c]]);
                }
            }
        });
        return found;
    }

    /// <summary>Whether the paint's repeat covers less than half as much ground along one axis as along the other. C5
    /// holds nine such clear polygons, whose one lot stands again every 16 m (docs/org/clutter.md).</summary>
    internal static bool Squeezed(UvTriangle tri)
    {
        float u = tri.AxisU.Length(), v = tri.AxisV.Length();
        return MathF.Min(u, v) < 0.5f * MathF.Max(u, v);
    }

    /// <summary>Whether a point's XZ falls on any of <paramref name="tiles"/> (<see cref="HandBuilt"/>).</summary>
    internal static bool OnHandBuilt(IReadOnlyList<Vector3> tiles, Vector3 at)
    {
        for (int i = 0; i + 2 < tiles.Count; i += 3)
        {
            Vector3 a = tiles[i], b = tiles[i + 1], c = tiles[i + 2];
            if (at.X < MathF.Min(a.X, MathF.Min(b.X, c.X)) || at.X > MathF.Max(a.X, MathF.Max(b.X, c.X))
                || at.Z < MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) || at.Z > MathF.Max(a.Z, MathF.Max(b.Z, c.Z)))
                continue;
            if (VegetationGround.HeightIn(a, b, c, at) != null)
                return true;
        }
        return false;
    }

    /// <summary>Whether every triangle of <paramref name="poly"/> placed by <paramref name="xf"/> lies on the U+X V+Z frame
    /// of one <paramref name="tileM"/> repeat, or the <paramref name="frame"/>-th of <see cref="Frames"/>. A triangle of no
    /// area is skipped. Each triangle's whole UVs then fall on world multiples of the repeat. In U+X V+Z, u = x / tileM + i and v = z / tileM + j.</summary>
    internal static bool InFrame(GameZMesh mesh, GameZPolygon poly, Transform3D xf, int frame = 0, float tileM = Layout.DefaultTileM)
    {
        var uvs = poly.UvCoords;
        int n = poly.VertexIndices.Count;
        if (uvs == null || uvs.Count < n || n < 3)
            return false;
        var (fu, fv) = Frames[frame];
        Vector2 Tile(int k)
        {
            var p = xf * mesh.Vertices[poly.VertexIndices[k]];
            var xz = new Vector2(p.X, p.Z) / tileM;
            return new Vector2(uvs[k].X - fu.Dot(xz), uvs[k].Y - fv.Dot(xz));
        }
        // Each triangle takes its own whole UVs, since the floor repeats every whole UV. A strip may seam its UV at a
        // whole repeat through triangles of no area, which draw nothing.
        bool any = false;
        for (int i = 0; i + 2 < n; i++)
        {
            var (a, b, c) = VegetationGround.Positions(poly, i);
            Vector3 pa = xf * mesh.Vertices[poly.VertexIndices[a]], pb = xf * mesh.Vertices[poly.VertexIndices[b]], pc = xf * mesh.Vertices[poly.VertexIndices[c]];
            if (MathF.Abs(((pb.X - pa.X) * (pc.Z - pa.Z)) - ((pc.X - pa.X) * (pb.Z - pa.Z))) < ZeroAreaM2)
                continue;
            var whole = Tile(a).Round();
            foreach (int k in new[] { a, b, c })
            {
                var off = Tile(k) - whole;
                if (MathF.Abs(off.X) > FrameSlack || MathF.Abs(off.Y) > FrameSlack)
                    return false;
            }
            any = true;
        }
        return any;
    }

    /// <summary>The file stem a texture name compares by: <c>cblock7.tif</c> is <c>cblock7</c>.</summary>
    internal static string Stem(string texture)
    {
        int dot = texture.IndexOf('.', StringComparison.Ordinal);
        return (dot < 0 ? texture : texture[..dot]).ToLowerInvariant();
    }

    /// <summary>The floor folder's <c>index.json</c>: each combination's file names, <c>combinations.&lt;paint-set&gt;.files</c>,
    /// in layer order.</summary>
    internal static Dictionary<string, List<string>> Files(string json)
    {
        var files = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        foreach (var combination in doc.RootElement.GetProperty("combinations").EnumerateObject())
        {
            if (combination.Value.TryGetProperty("files", out var named))
                files[combination.Name] = named.EnumerateArray().Select(n => n.GetString() ?? "").Where(n => n.Length > 0).ToList();
        }
        return files;
    }

    /// <summary>Whether the floor folder's <c>index.json</c> keeps the paint's lamp pools over the floor near a kerb:
    /// its <c>lamp_pools</c>, true where absent. A daylight chapter's index says false, since its whole paint is brighter
    /// than the knee and would show through the floor along every street.</summary>
    internal static bool LampPools(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return !doc.RootElement.TryGetProperty("lamp_pools", out var lamps) || lamps.GetBoolean();
    }

    /// <summary>Whether the floor folder's <c>index.json</c> says its images paint the streets too: its <c>streets</c>,
    /// false where absent. The floor then draws inside the street bands, and the verge that meets the paint is left out.</summary>
    internal static bool PaintsStreets(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("streets", out var streets) && streets.GetBoolean();
    }

    /// <summary>Each placement's floor key: 0 where it floors nothing, else one more than the distinct floors its mesh
    /// took before it. Placements of one mesh with one key share a built mesh.</summary>
    internal static Dictionary<GameZNode, int> Keys(GameZ gamez, Dictionary<(GameZNode, GameZPolygon), Vector2> uv2)
    {
        var keys = new Dictionary<GameZNode, int>();
        var seen = new Dictionary<int, List<Vector2[]>>();
        foreach (var node in uv2.Keys.Select(k => k.Item1).Distinct())
        {
            var floor = gamez.Meshes[node.MeshIndex].Polygons.Select(p => uv2.TryGetValue((node, p), out var at) ? at : Vector2.Zero).ToArray();
            if (floor.All(v => v == Vector2.Zero))
                continue;
            if (!seen.TryGetValue(node.MeshIndex, out var floors))
                seen[node.MeshIndex] = floors = new List<Vector2[]>();
            int k = floors.FindIndex(f => f.SequenceEqual(floor));
            if (k < 0)
            {
                k = floors.Count;
                floors.Add(floor);
            }
            keys[node] = k + 1;
        }
        return keys;
    }

    /// <summary>The variant cell of world point (<paramref name="x"/>, <paramref name="z"/>) on a paint, as
    /// <see cref="PickCode"/> takes it. Each family gives floor(dot(axis, xz / repeat) - origin), a missing one 0.</summary>
    internal static (int I, int J) CellOf(PaintLayout spec, float x, float z)
    {
        float u = x / spec.TileM, v = z / spec.TileM;
        int Index(int k) => k < spec.Cells.Count
            ? (int)MathF.Floor((spec.Cells[k].Axis.X * u) + (spec.Cells[k].Axis.Y * v) - spec.Cells[k].Origin) : 0;
        return (Index(0), Index(1));
    }

    /// <summary><see cref="PickCode"/>'s pick of cell (<paramref name="i"/>, <paramref name="j"/>). A polygon's layer is
    /// its first plus the pick modulo its count.</summary>
    internal static uint Pick(int i, int j) => Hash(unchecked((uint)i) ^ Hash(unchecked((uint)j + 0x9e3779b9u)));

    /// <summary>The floor a polygon draws where <paramref name="node"/> places it, null where it keeps the paint. It names
    /// the paint's layout, the set and the layers' floor files in order; <c>&lt;file&gt;.json</c> beside an image is its
    /// dressing layout. A turned one reads its floor at world XZ over the repeat. Frame is the index in <see cref="Frames"/>
    /// its UV lies in, 0 for a turned one.</summary>
    internal (PaintLayout Spec, string Set, IReadOnlyList<string> Files, bool Turned, int Frame)? FloorOf(GameZNode node, GameZPolygon poly) =>
        _uv2.TryGetValue((node, poly), out var at) && at.Y != 0f && _sets.TryGetValue((node, poly), out var combo) && combo.Set is { } set
            && _floors.TryGetValue(combo.Paint, out var floor) && floor.Files.TryGetValue(set, out var files)
            ? (floor.Spec, set, files, at.Y < 0f, _framed.GetValueOrDefault((node, poly))) : null;

    // The centre of the polygon's largest triangle in the world. A paint overlies its base wholly or not at all, so one
    // point inside it answers for the polygon.
    private static Vector3 Centre(GameZMesh mesh, GameZPolygon poly, Transform3D xf)
    {
        var best = Vector3.Zero;
        float area = -1f;
        for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
        {
            var (a, b, c) = VegetationGround.Positions(poly, i);
            Vector3 pa = xf * mesh.Vertices[poly.VertexIndices[a]], pb = xf * mesh.Vertices[poly.VertexIndices[b]], pc = xf * mesh.Vertices[poly.VertexIndices[c]];
            float twice = (pb - pa).Cross(pc - pa).Length();
            if (twice > area)
            {
                area = twice;
                best = (pa + pb + pc) / 3f;
            }
        }
        return best;
    }

    // Whether the node, or a node under it, draws a mesh on the clutter's walk (the nearest LOD only).
    private static bool CarriesMesh(GameZ gamez, int index)
    {
        if (index < 0 || index >= gamez.Nodes.Count)
            return false;
        var node = gamez.Nodes[index];
        if (WorldParts.SkipWorldNode(node) || (node.Kind == "Lod" && node.LodRangeMin != 0f))
            return false;
        return (node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count) || node.Children.Any(c => CarriesMesh(gamez, c));
    }

    private static string? BaseUnder(Vector3 at, List<(Vector3 A, Vector3 B, Vector3 C, string Texture)> bases)
    {
        foreach (var (a, b, c, tex) in bases)
        {
            if (at.X < MathF.Min(a.X, MathF.Min(b.X, c.X)) || at.X > MathF.Max(a.X, MathF.Max(b.X, c.X))
                || at.Z < MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) || at.Z > MathF.Max(a.Z, MathF.Max(b.Z, c.Z)))
                continue;
            if (VegetationGround.HeightIn(a, b, c, at) is { } y && MathF.Abs(y - at.Y) <= CoplanarM)
                return tex;
        }
        return null;
    }

    // One floor file, a PNG, as an sRGB image with mipmaps: RGB8, or RGBA8 where it holds a transparent texel, which
    // keeps the paint. A release's packed copy as shipped, BC1 or BC7 (TexturePack). Null where it does not read.
    private static Image? ReadImage(string path)
    {
        if (PackedPictures.ReadPacked(path) is { } packed)
            return packed;
        var image = new Image();
        if (!FileAccess.FileExists(path) || image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(path)) != Error.Ok)
            return null;
        image.Convert(image.DetectAlpha() == Image.AlphaMode.None ? Image.Format.Rgb8 : Image.Format.Rgba8);
        image.GenerateMipmaps();
        return image;
    }

    private static uint Hash(uint x)
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }
    }

    private static string F(float v) => v.ToString("0.0######", CultureInfo.InvariantCulture);

    // The sRGB transfer's decode, since the floor arm compares a linear sample against an sRGB knee.
    private static float Linear(float srgb) => srgb <= 0.04045f ? srgb / 12.92f : MathF.Pow((srgb + 0.055f) / 1.055f, 2.4f);

    private static string Rooted(string folder) =>
        folder.Contains("://", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(folder) ? folder : System.IO.Path.GetFullPath(folder);

    /// <summary>A line family in UV: <c>c = dot(Axis, uv)</c>, with a street band's centre and half-width, or a variant
    /// cell's origin.</summary>
    internal readonly record struct Family(Vector2 Axis, float Centre, float Half, float Origin);

    /// <summary>The placed polygons <see cref="Resolve"/> kept on the paint: laid in another frame, or reached twice and
    /// disagreeing, or a hand-built tile over a stamping layer. Then those it floors turned, which read the floor at world XZ.</summary>
    internal sealed class Census
    {
        public readonly HashSet<(GameZNode, GameZPolygon)> Turned = new();

        /// <summary>The clear polygons floored in another of <see cref="Frames"/>, by its index, which read their own UV.</summary>
        public readonly Dictionary<(GameZNode, GameZPolygon), int> Framed = new();
        public readonly HashSet<(GameZNode, GameZPolygon)> HandBuilt = new();
        public int OtherFrame;
        public int TwoFrames;
    }

    /// <summary>One paint of the layout: its streets, its cell families and the sets standing on it. Each set carries
    /// the share of its footprint inside the streets. TileM is the metres of one UV unit, the layout's repeat.</summary>
    internal sealed record PaintLayout(List<Family> Streets, List<Family> Cells, List<(string Set, float OnStreet)> Sets,
        float TileM = Layout.DefaultTileM);

    /// <summary><c>ground_layout.json</c>'s paints that carry sets; a base paint with none takes no floor.</summary>
    internal sealed class Layout
    {
        /// <summary>The repeat of a layout that names none, C5's.</summary>
        public const float DefaultTileM = 256f;

        public Dictionary<string, PaintLayout> Paints { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gets the metres of one repeat, <c>conventions.tile_m</c>.</summary>
        public float TileM { get; private set; } = DefaultTileM;

        public static Layout Parse(string json)
        {
            var layout = new Layout();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("conventions", out var conventions) && conventions.TryGetProperty("tile_m", out var tile))
                layout.TileM = tile.GetSingle();
            foreach (var paint in doc.RootElement.GetProperty("paints").EnumerateObject())
            {
                if (!paint.Value.TryGetProperty("sets", out var sets))
                    continue;
                var streets = paint.Value.GetProperty("streets").EnumerateArray()
                    .Select(s => new Family(Axis(s.GetProperty("family").GetString()), s.GetProperty("centre").GetSingle(), s.GetProperty("half").GetSingle(), 0f))
                    .ToList();
                var cell = paint.Value.GetProperty("cell");
                var origins = cell.GetProperty("origin").EnumerateArray().Select(o => o.GetSingle()).ToList();
                var cells = cell.GetProperty("family").EnumerateArray().Select((f, i) => new Family(Axis(f.GetString()), 0f, 0f, origins[i])).ToList();
                var standing = sets.EnumerateArray().Select(s => (s.GetProperty("set").GetString() ?? "", s.GetProperty("on_street").GetSingle())).ToList();
                layout.Paints[paint.Name] = new PaintLayout(streets, cells, standing, layout.TileM);
            }
            return layout;
        }

        private static Vector2 Axis(string? family) => family switch
        {
            "u" => new Vector2(1f, 0f),
            "v" => new Vector2(0f, 1f),
            "u+v" => new Vector2(1f, 1f),
            "u-v" => new Vector2(1f, -1f),
            _ => throw new FormatException($"ground layout: unknown family '{family}'"),
        };
    }

    private sealed record Floor(Texture2DArray Array, PaintLayout Spec, Dictionary<string, Vector2> Sets, Dictionary<string, List<string>> Files,
        bool Lamps, bool Streets);
}
