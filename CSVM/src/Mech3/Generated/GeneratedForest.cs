using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Draws a generated world's <see cref="ForestCover"/>. Trees stand in tiers out to the stand-in reach. A canopy surface
/// lifted to the crowns fills between and beyond them, and leaf litter darkens the ground under them. The bands follow the 3D Scenery word while Rich vegetation
/// is on, applied live; otherwise the canopy surface draws alone. Render-side, outside the hashed world.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedForest.cs.
/// </summary>
public sealed partial class GeneratedForest : Node3D
{
    /// <summary>The lab switch, read once at world build: the measure rig's tokens (docs/architecture/Mech3.md).</summary>
    public const string EnvVar = "CSVM_DEBUG_FOREST";

    /// <summary>A pose list for the measure tour: <c>name@x,y,z@dx,dy,dz[@fly][@agl]</c> entries joined by <c>;</c>.</summary>
    public const string TourVar = "CSVM_DEBUG_FOREST_TOUR";

    /// <summary>A folder the tour saves each pose's frame to, as name.png.</summary>
    public const string ShotsVar = "CSVM_DEBUG_FOREST_SHOTS";

    /// <summary>The name of a map-edge cell's forest node.</summary>
    public const string CopyName = "forest";

    private const int Hero = 0, Mid = 1, Far = 2, Sparse = 3, L0 = 4, L1 = 5, L2 = 6, Sheet = 7, Litter = 8;

    // Leaf litter darkens the ground only this near; the canopy surface closes over it farther out.
    private const float LitterReach = 700f;

    // The litter runs on under a lake or a river, which writes no depth. So it sorts behind every other blend, or it darkens
    // the water over it.
    private const float LitterSort = -1e5f;

    // The canopy surface's edge reads the mask per pixel at this texel size. A contour through its 32 and 64 m triangles
    // is a zigzag whatever their vertices hold.
    private const float MaskCell = 16f;

    // The step of the mean that tells a closed forest from a small wood: a 96 m square, wider than a riparian strip's core.
    private const float WoodStep = 48f;

    // The canopy stands a few metres off the coarse ground, so in valley mist it takes a share of its own, a dark patch.
    // So it frays away crown by crown as the mist at its foot thickens, and the ground under it shows.
    // The share is computed once and reused by CanopyFogLines.
    private const string CanopyMistLines =
        "    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;\n"
        + "    fog_world.y -= csky_mist.z > 0.0 ? v_lift : 0.0;\n"
        + "    float mist_under = csky_mist_amount(fog_world, CAMERA_POSITION_WORLD);\n"
        + "    if (csky_mist.z > 0.0 && smoothstep(0.02, 0.2, mist_under) > vnoise(v_world.xz / (forest_crown * 1.5) + 7.7)) {\n        discard;\n    }\n";

    // Under valley mist the canopy surface fogs as the ground under it. At its crowns' height its straight cell edges show.
    private const string CanopyFogLines =
        "    float haze = csky_haze_amount(fog_world, CAMERA_POSITION_WORLD);\n"
        + "    float fog = csky_mist.z > 0.0 ? 1.0 - (1.0 - haze) * (1.0 - mist_under) : haze;\n"
        + "    ALBEDO = mix(ALBEDO, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_on * fog);\n";

    private static readonly float[] CellM = { 64f, 128f, 256f, 256f, 512f, 1024f, 2048f, 4096f, 512f };
    private static readonly float[] GridM = { 0f, 0f, 0f, 0f, 8f, 16f, 32f, 64f, 0f };
    private static readonly int[] StreamedTiers = { Hero, Mid, Far, Sparse, Litter };
    private static readonly int[] QuadCorners = { 0, 3, 2, 0, 1, 3 };
    private static readonly Color[] TierColours =
        { new(1f, 0.3f, 0.3f), new(0.35f, 1f, 0.35f), new(1f, 0.6f, 0.15f), new(1f, 1f, 0.2f), new(0.4f, 0.55f, 1f), new(0.3f, 0.9f, 1f), new(1f, 0.4f, 1f), new(1f, 1f, 0.3f), new(1f, 1f, 1f) };

    private static ModeShader? _surfaceShader;

    // A worker thread's instance lists, kept between its cell builds.
    [ThreadStatic]
    private static Dictionary<(int S, int V), List<float>>? t_bins;

    [ThreadStatic]
    private static List<Vector3>? t_litterVerts;

    [ThreadStatic]
    private static List<Color>? t_litterColours;

    private readonly GeneratedWorld.Grid _grid;
    private readonly ForestCover _cover;
    private readonly Lab _lab;
    private readonly Dictionary<string, Color> _leaf = new();
    private readonly Dictionary<string, Color> _classMean;
    private readonly Dictionary<(int Tier, int X, int Z), Node3D> _cells = new();
    private readonly Dictionary<(int Tier, int X, int Z), Task<object>> _pending = new();
    private readonly HashSet<(int X, int Z)> _crestCells = new();
    private readonly Tour? _tour;
    private readonly float _x0, _z0, _x1, _z1;
    private readonly HashSet<(int Tier, int X, int Z)> _wanted = new();
    private readonly Task<byte[]> _mask;

    // The map edge's canopy sheets by their source cell's corner, null for a bare cell. A copy shares its source's mesh.
    private readonly Dictionary<Vector2, ArrayMesh?> _edgeSheets = new();
    private readonly List<(int Tier, int X, int Z)> _keys = new();
    private readonly List<Rect2> _holes = new();
    private readonly Comparison<(int Tier, int X, int Z)> _nearer;
    private BiomeProfile.ForestTune _t;
    private Species[] _species = Array.Empty<Species>();
    private ForestCover.Bands _b;
    private (string Word, bool Rich) _shown = (string.Empty, false);
    private Vector3 _wantedAt = new(float.NaN, 0f, 0f);
    private Vector3 _eye;
    private bool _settled, _dirty = true;
    private int _frames, _cellsBuilt;
    private double _maxBuildMs, _buildMsTotal, _worstCellMs;
    private Material _ground;
    private ShaderMaterial? _surface;
    private long _lastFrame;
    private double _worstFrameMs, _flyWorstMs;
    private int _framesOver16, _flyOver16, _flyFrames;

    private GeneratedForest(GeneratedWorld.Grid grid, ForestCover cover, Lab lab)
    {
        Name = "generated_forest";
        _grid = grid;
        _cover = cover;
        _t = cover.Tune;
        _lab = lab;
        _nearer = (a, b) => Span(a, _eye).Min.CompareTo(Span(b, _eye).Min);
        _mask = Task.Run(() => cover.Raster(MaskCell, out _));
        _x0 = grid.Centre.X - grid.HalfExtent;
        _z0 = grid.Centre.Y - grid.HalfExtent;
        _x1 = _x0 + (grid.Quads * GeneratedWorld.MeshMetres);
        _z1 = _z0 + (grid.Quads * GeneratedWorld.MeshMetres);
        // The cells holding a crest point: their stand-ins reach farther, so a crest against the sky stays made of trees.
        foreach (var p in grid.RidgeLines.SelectMany(r => r.Crest))
            _crestCells.Add(((int)MathF.Floor(p.X / CellM[Far]), (int)MathF.Floor(p.Z / CellM[Far])));
        foreach (var sp in cover.Species)
            _leaf[sp.Name] = LeafMean(VegetationModels.ForMean(_t.Models, sp.Mid[0], null), cover.WoodUv);
        _classMean = cover.Species.SelectMany(sp => sp.Tints.Select(t => (t.Class, Colour: ForestCover.Hue(t.Colour, ForestCover.ClassOf(_t.ClassHue, t.Class, 0f))
                * ForestCover.ClassOf(_t.ClassValue, t.Class, 1f) * _leaf[sp.Name] * t.Weight * sp.Share, Weight: t.Weight * sp.Share)))
            .GroupBy(t => t.Class).ToDictionary(g => g.Key, g => g.Aggregate(new Color(0f, 0f, 0f), (sum, t) => sum + t.Colour) / g.Sum(t => t.Weight));
        // Behind the load screen: the litter texture's decode, mipmaps and upload cost ~40 ms on the frame the first litter cell lands.
        _ground = GroundMaterial();
        _tour = Tour.Parse(System.Environment.GetEnvironmentVariable(TourVar), System.Environment.GetEnvironmentVariable(ShotsVar), lab);
        var (perHa, _, classes) = cover.Survey(grid.Centre.X, grid.Centre.Y, 2000f);
        string shares = string.Join(" ", classes.OrderByDescending(c => c.Value).Select(c => $"{c.Key} {100f * c.Value:0}%"));
        Log.Info("world", $"generated forest: {cover.Species.Count} species, {cover.CutOvers.Count} cut-overs, {perHa:0} stems/ha at the middle, classes {shares}, lab '{lab.Raw}'");
    }

    /// <summary>The profile the world was laid with, whose forest group the bands were first read from.</summary>
    public BiomeProfile Profile => _grid.Profile;

    /// <summary>The 3D Scenery word the forest draws now.</summary>
    public string Word => _shown.Word;

    /// <summary>The bands the forest draws now.</summary>
    public ForestCover.Bands Bands => _b;

    /// <summary>How many border cells <see cref="Copy"/> has a built canopy sheet or a bare verdict for.</summary>
    internal int EdgeSheets => _edgeSheets.Count;

    // Stand-ins thin past the thin band to a fixed share of the trees, chosen at build time so the dropped ones are never submitted.
    private bool Sparsing => _b.Stand > 0f && _b.Keep < 1f && _b.Thin < _b.Stand;

    /// <summary>The forest over a generated world whose profile lays one, else null.</summary>
    public static GeneratedForest? Create(GameZ gamez)
    {
        if (gamez.Generated() is not { } grid)
            return null;
        long start = Stopwatch.GetTimestamp();
        if (ForestCover.Of(grid) is not { } cover)
            return null;
        var forest = new GeneratedForest(grid, cover, Lab.Parse(System.Environment.GetEnvironmentVariable(EnvVar)));
        Log.Info("world", $"generated forest: built in ms={Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}");
        return forest;
    }

    /// <summary>Builds the canopy sheets <see cref="Copy"/> will ask for over <paramref name="sources"/> at once. The
    /// surfaces build on the thread pool, as the streamed cells' do.</summary>
    public void PrepareCopies(IEnumerable<Rect2> sources)
    {
        var wanted = sources.Where(r => !_edgeSheets.ContainsKey(r.Position)).DistinctBy(r => r.Position).ToList();
        var built = new SurfaceCell[wanted.Count];
        System.Threading.Tasks.Parallel.For(0, wanted.Count, k => built[k] = BuildSurface(Sheet, wanted[k].Position.X, wanted[k].Position.Y, wanted[k].Size.X));
        for (int k = 0; k < wanted.Count; k++)
            _edgeSheets[wanted[k].Position] = built[k].Uv.Any(u => u.X > 0f) ? SurfaceMesh(built[k]) : null;
    }

    /// <summary>The canopy sheet over the border cell <paramref name="source"/>, moved by <paramref name="mirror"/> for
    /// the map edge. The forest then carries on over the repeated ground as far as the haze shows it. Null where the
    /// cell stands bare.</summary>
    public Node3D? Copy(Rect2 source, Transform3D mirror)
    {
        if (!_edgeSheets.TryGetValue(source.Position, out var mesh))
        {
            var built = BuildSurface(Sheet, source.Position.X, source.Position.Y, source.Size.X);
            _edgeSheets[source.Position] = mesh = built.Uv.Any(u => u.X > 0f) ? SurfaceMesh(built) : null;
        }
        return mesh == null ? null : new MeshInstance3D
        {
            Name = CopyName,
            Mesh = mesh,
            MaterialOverride = _surface ??= SurfaceMaterial(),
            Transform = mirror,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
    }

    /// <summary>Draws the bands of <paramref name="tune"/> from the next frame, through the same rebuild a 3D Scenery change
    /// takes. Only its band numbers may differ from the laid tune's: the trees and their looks stay as built.</summary>
    public void Retune(BiomeProfile.ForestTune tune)
    {
        _t = tune;
        _shown = (string.Empty, false);
    }

    /// <summary>Trees drawn and their triangles per tree tier (hero, mid, far, sparse) round <paramref name="eye"/>, then
    /// the canopy surface's triangles per level.</summary>
    public (long[] Drawn, long[] Tris) Tally(Vector3 eye)
    {
        var drawn = new long[4];
        var tris = new long[8];
        foreach (var ((tier, cx, cz), node) in _cells)
        {
            if (tier == Litter)
                continue;
            if (tier > Sparse)
            {
                tris[tier] += (int)node.GetMeta("tris");
                continue;
            }
            var (near, far) = Reach(tier);
            far = EndOf(tier, cx, cz, far);
            foreach (var child in node.GetChildren())
            {
                if (child is not MultiMeshInstance3D mmi)
                    continue;
                var mm = mmi.Multimesh;
                int faces = mm.Mesh.GetFaces().Length / 3;
                var buffer = mm.Buffer;
                for (int k = 0; k < mm.InstanceCount; k++)
                {
                    float d = eye.DistanceTo(new Vector3(buffer[(k * 16) + 3], buffer[(k * 16) + 7], buffer[(k * 16) + 11]));
                    if (d >= near && d < far)
                    {
                        drawn[tier]++;
                        tris[tier] += faces;
                    }
                }
            }
        }
        return (drawn, tris);
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        var word = VegetationModelsSetting.Forest;
        bool rich = VegetationQualitySetting.RichOn;
        if ((word.Word, rich) != _shown)
            Show(word, rich);
        if (_lab.Haze is { } haze)
            RenderingServer.GlobalShaderParameterSet("csky_fog_range", haze);
        if (GetViewport().GetCamera3D() is not { } camera)
            return;
        _frames++;
        _tour?.Step(this, camera);
        var eye = camera.GlobalPosition;
        long start = Stopwatch.GetTimestamp();
        if (_lastFrame != 0)
        {
            double frameMs = Stopwatch.GetElapsedTime(_lastFrame, start).TotalMilliseconds;
            _worstFrameMs = Math.Max(_worstFrameMs, frameMs);
            _framesOver16 += frameMs > 16.7 ? 1 : 0;
            _flyWorstMs = Math.Max(_flyWorstMs, frameMs);
            _flyOver16 += frameMs > 16.7 ? 1 : 0;
            _flyFrames++;
        }
        _lastFrame = start;
        if (_lab.Off)
            return;
        Stream(eye, start);
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (!_settled)
        {
            _settled = true;
            Log.Info("world", $"generated forest: first build {_cells.Count} cells in {ms:0} ms; {Census(eye)}");
            return;
        }
        _buildMsTotal += ms;
        _maxBuildMs = Math.Max(_maxBuildMs, ms);
        if (_lab.Raw.Length > 0 && _frames % 300 == 0)
        {
            Log.Info("world", $"generated forest: frame {_frames} eye {eye.X:0},{eye.Y:0},{eye.Z:0} cells {_cells.Count} pending {_pending.Count} built {_cellsBuilt} main-thread stream ms total={_buildMsTotal:0} max={_maxBuildMs:0.0} worker cell max={_worstCellMs:0.0} wall frames worst={_worstFrameMs:0.0} ms over16.7={_framesOver16}/300");
            _maxBuildMs = 0;
            _worstFrameMs = 0;
            _framesOver16 = 0;
        }
        if (_lab.CountEvery > 0 && _frames % _lab.CountEvery == 0)
            Log.Info("world", $"generated forest: frame {_frames} {Census(eye)}");
    }

    // Which tier bands a word draws, logged with the rule that chose it. Rich off draws the canopy surface alone.
    private static ForestCover.Bands BandsOf(BiomeProfile.ForestTune t, string word, bool rich) =>
        rich ? ForestCover.BandsFor(t, word, true) : ForestCover.BandsFor(t, VegetationModelsSetting.Off, true) with { Hero = Vector2.Zero, Mid = Vector2.Zero, Stand = 0f, Crest = 0f };

    // The canopy surface: the baked tile's leaves under the tree-tint field, lit by the trees' own vegetation sun term on the
    // tile's height normal. Over the middle band it dithers in crown by crown as the middle trees go.
    private static string SurfaceCode()
    {
        bool shade = ShadowQualitySetting.TerrainShadows;
        return "shader_type spatial;\nrender_mode unshaded, cull_disabled, shadows_disabled;\n"
            + "uniform sampler2D forest_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;\n"
            + "uniform float forest_tile_m = 96.0;\nuniform float forest_tile_bump = 1.0;\nuniform float forest_tile_gain = 1.0;\n"
            + "uniform vec2 surface_band = vec2(400.0, 600.0);\nuniform float forest_crown = 7.5;\nuniform vec3 forest_red;\nuniform vec3 forest_bronze;\nuniform vec3 forest_gold;\nuniform float forest_gold_share = 0.33;\nuniform float forest_tile_lum = 1.0;\nuniform vec3 forest_surface_tint = vec3(1.0);\nuniform float forest_sheen = 0.0;\nuniform float forest_sink = 0.0;\nuniform float forest_alone = 0.0;\nuniform vec2 forest_stand = vec2(1e6, 1e6);\n"
            + "#include \"res://shaders/csky_atmosphere.gdshaderinc\"\n#include \"res://shaders/csky_srgb.gdshaderinc\"\n#include \"res://shaders/csky_clutter_fade.gdshaderinc\"" + VegetationBeams.Include + "\n"
            + (shade ? ShaderText.TerrainShadowInclude + "\n" : string.Empty)
            + "const float csky_fog_on = 1.0;\n" + VegetationModels.ForestLookLines
            + "varying vec3 v_world;\nvarying vec3 v_n;\nvarying vec3 v_shade;\nvarying float v_density;\nvarying float v_lift;\nvarying float v_edge;\nuniform sampler2D forest_mask : filter_linear_mipmap, repeat_disable;\nuniform vec4 forest_mask_rect;\n"
            + "float cell_hash(vec2 c) {\n    uvec2 u = uvec2(ivec2(c) + 1048576);\n    uint h = (u.x * 0x9E3779B1u) ^ (u.y * 0x85EBCA77u);\n    h ^= h >> 16u;\n    h *= 0x7FEB352Du;\n    h ^= h >> 15u;\n    return float(h & 1023u) / 1023.0;\n}\n"
            + "float vnoise(vec2 x) {\n    vec2 c = floor(x);\n    vec2 f = fract(x);\n    f = f * f * (3.0 - 2.0 * f);\n    return mix(mix(cell_hash(c), cell_hash(c + vec2(1.0, 0.0)), f.x), mix(cell_hash(c + vec2(0.0, 1.0)), cell_hash(c + vec2(1.0, 1.0)), f.x), f.y);\n}\n"
            // Under the stand-ins the surface sinks part of its lift, so it fills the gaps between their crowns without hiding them.
            + "void vertex() {\n    float sd = distance(VERTEX, CAMERA_POSITION_WORLD);\n"
            + "    float sunk = UV2.x * forest_sink * (1.0 - smoothstep(forest_stand.x, forest_stand.y, sd)) + max(UV2.x - 1.5, 0.0) * forest_alone * UV.y;\n    VERTEX.y -= sunk;\n"
            + "    v_world = VERTEX;\n    v_n = NORMAL;\n    v_density = UV.x;\n    v_shade = vec3(1.0);\n    v_lift = UV2.x - sunk;\n    v_edge = step(0.01, UV2.x);\n"
            + (shade ? "    v_shade = forest_unlit(VERTEX - vec3(0.0, UV2.x - sunk, 0.0), csky_vegetation_sun, csky_sun_dir);\n" : string.Empty)
            + "}\n"
            // The forest's edge: the surface keeps where the mask's density beats a crown-scale noise, so it frays as the
            // trees do. Near it reads where trees stand, far the canopy closed over narrow creeks. The map edge's copies read
            // their vertices' density instead.
            + "void fragment() {\n    float fray = 0.6 * vnoise(v_world.xz / (forest_crown * 2.0)) + 0.4 * vnoise(mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8)) * v_world.xz / 41.0 + 3.7);\n"
            + "    vec2 mask_uv = (v_world.xz - forest_mask_rect.xy) * forest_mask_rect.zw;\n"
            + "    float density = min(mask_uv.x, mask_uv.y) >= 0.0 && max(mask_uv.x, mask_uv.y) <= 1.0 ? mix(texture(forest_mask, mask_uv).r, texture(forest_mask, mask_uv).g, smoothstep(500.0, 800.0, distance(v_world, CAMERA_POSITION_WORLD))) : v_density;\n"
            // A triangle down to an unlifted vertex stands as a wall at the forest's edge: its lower half frays away.
            + "    density *= smoothstep(0.5, 1.0, v_edge);\n"
            // No crown cells: colour comes in soft patches a few crowns across, the crowns only from the tile. Two samples at
            // turned scales hide its repeat. ⚠ Sample before the discards, which leave a later read no mip level (Utils.ShaderOrder).
            + "    vec2 q = v_world.xz / forest_tile_m;\n    mat2 r = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));\n"
            + "    float t1 = dot(texture(forest_tile, q).rgb, vec3(0.2126, 0.7152, 0.0722));\n"
            + "    float t2 = dot(texture(forest_tile, r * q * 0.73 + 0.31).rgb, vec3(0.2126, 0.7152, 0.0722));\n"
            + "    if (density < 0.15 + 0.7 * fray) {\n        discard;\n    }\n"
            + "    float d = distance(v_world, CAMERA_POSITION_WORLD);\n"
            + "    if (d < surface_band.y) {\n"
            + "        float w = (surface_band.y - surface_band.x) * forest_dither.y + 1.0;\n"
            + "        float share = clamp((d - mix(surface_band.x, surface_band.y - w, vnoise(v_world.xz / forest_crown))) / w, 0.0, 1.0);\n"
            + "        if (!csky_clutter_dither_keep(FRAGCOORD.xy, share)) {\n            discard;\n        }\n    }\n"
            + CanopyMistLines
            + "    float tl = mix(t1, t2, vnoise(v_world.xz / 37.0));\n"
            + "    float n1 = vnoise(v_world.xz / (forest_crown * 2.2)) * 0.65 + vnoise(v_world.xz / (forest_crown * 0.9) + 5.3) * 0.35;\n"
            + "    float n2 = vnoise(v_world.xz / (forest_crown * 1.7) + 11.0);\n"
            + "    float turned = smoothstep(-0.12, 0.12, COLOR.a - n1);\n"
            + "    vec3 warm = mix(mix(forest_bronze, forest_gold, smoothstep(0.4, 0.6, n2 * (1.0 - forest_gold_share) + forest_gold_share * 0.5)), forest_red, smoothstep(-0.1, 0.1, UV2.y - n2));\n"
            + "    vec3 base = mix(COLOR.rgb, warm, turned);\n"
            + "    vec3 n = normalize(v_n);\n"
            + "    float jitter = 1.0 + (vnoise(v_world.xz / forest_crown + 3.1) - 0.5) * 0.3;\n"
            + "    ALBEDO = forest_graded(csky_srgb_to_linear(base)) * mix(1.0, tl / forest_tile_lum, forest_tile_bump) * forest_tile_gain * forest_surface_tint * jitter * csky_vegetation_light * csky_world_light_at(CAMERA_POSITION_WORLD);\n"
            + "    vec2 sun_pair = csky_vegetation_sun;\n"
            + "    float lit = csky_vegetation_vertex_light_at(n, CAMERA_POSITION_WORLD) / max(sun_pair.x + 0.5 * sun_pair.y, 1e-3);\n"
            // MSAA shades a distant sliver at the pixel centre outside it, where v_shade extrapolates below zero: a black dot.
            + "    ALBEDO *= forest_sun(lit) * mix(1.0, lit, forest_sheen) * max(v_shade, vec3(0.0));\n"
            + VegetationBeams.Lines("forest_graded(csky_srgb_to_linear(base)) * mix(1.0, tl / forest_tile_lum, forest_tile_bump) * forest_tile_gain * forest_surface_tint * jitter")
            + "    ALBEDO = forest_finish(ALBEDO);\n"
            + CanopyFogLines + "}\n";
    }

    private static Rect2 Rect((int Tier, int X, int Z) key) => new(key.X * CellM[key.Tier], key.Z * CellM[key.Tier], CellM[key.Tier], CellM[key.Tier]);

    private static float[] Blur(float[] h, int n)
    {
        var o = new float[h.Length];
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                float s = 0f;
                for (int k = 0; k < 9; k++)
                    s += h[(Math.Clamp(b + (k / 3) - 1, 0, n - 1) * n) + Math.Clamp(a + (k % 3) - 1, 0, n - 1)];
                o[(b * n) + a] = s / 9f;
            }
        }
        return o;
    }

    // Gold's share of the gold and bronze crowns; a half where the tree set has neither.
    private static float GoldShare(IReadOnlyDictionary<string, float> t) =>
        t.GetValueOrDefault("gold") is var gold && gold + t.GetValueOrDefault("bronze") is > 0f and var both ? gold / both : 0.5f;

    private static Vector3 V3(Color c) => new(c.R, c.G, c.B);

    private static ArrayMesh SurfaceMesh(SurfaceCell built)
    {
        // Disposed after the call, so the finalizer cannot free the native array while the mesh still reads it.
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = built.Vertices;
        arrays[(int)Mesh.ArrayType.Normal] = built.Normals;
        arrays[(int)Mesh.ArrayType.Color] = built.Colours;
        arrays[(int)Mesh.ArrayType.TexUV] = built.Uv;
        arrays[(int)Mesh.ArrayType.TexUV2] = built.Lift;
        arrays[(int)Mesh.ArrayType.Index] = built.Index;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static Vector3 V3(IReadOnlyList<float> v) => new(v[0], v[1], v[2]);

    private static Vector4 V4(IReadOnlyList<float> v) => new(v[0], v[1], v[2], v[3]);

    // The mean colour of a model's leaves as the tree shader draws them (texture times grade), as an sRGB factor.
    private static Color LeafMean(VegetationModels.Model? m, Vector4 woodUv)
    {
        if (m?.Albedo.GetImage() is not { } image)
            return new Color(1f, 1f, 1f);
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        var sum = Vector3.Zero;
        int count = 0;
        for (int y = 0; y < image.GetHeight(); y += 4)
        {
            for (int x = 0; x < image.GetWidth(); x += 4)
            {
                float u = (x + 0.5f) / image.GetWidth(), v = (y + 0.5f) / image.GetHeight();
                var c = image.GetPixel(x, y);
                if (c.A < 0.5f || (u >= woodUv.X && v >= woodUv.Y && u <= woodUv.Z && v <= woodUv.W))
                    continue;
                var l = c.SrgbToLinear();
                sum += new Vector3(l.R, l.G, l.B);
                count++;
            }
        }
        var mean = count > 0 ? sum / count * m.Grade : Vector3.One;
        return new Color(mean.X, mean.Y, mean.Z).LinearToSrgb();
    }

    // A darkening sheet: it multiplies the ground by the litter picture over its mean, by the forest's density at each vertex.
    // A cut-over's ground pales instead. The leaves let go past 650 m, where the canopy surface closes over the ground.
    private Material GroundMaterial()
    {
        var image = PackedPictures.ReadPng($"{GeneratedWorld.TextureFolder}/{_t.Floor}.png.bin") ?? new Image();
        image.Convert(Image.Format.Rgba8);
        var mean = VegetationModels.MeanLinear(image.GetData(), image.GetWidth(), image.GetHeight()) ?? Vector3.One;
        image.GenerateMipmaps();
        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mul, unshaded, cull_back, depth_draw_never, shadows_disabled;
                    #include "res://shaders/csky_atmosphere.gdshaderinc"
                    uniform sampler2D litter : source_color, filter_linear_mipmap, repeat_enable;
                    uniform vec3 litter_mean = vec3(0.2);
                    uniform float litter_dark = 0.5;
                    uniform float cut_pale = 1.2;
                    void fragment() {
                        float far = smoothstep(450.0, 650.0, length(VERTEX));
                        vec3 tex = texture(litter, UV).rgb / litter_mean;
                        vec3 leaf = mix(vec3(1.0), min(tex * litter_dark, vec3(1.0)), COLOR.r * (1.0 - far));
                        // A cut-over dulls the grass to brush and litter, grey where the texture is dark (slash).
                        // Its pale ground shows only as flecks, on the texture's brightest texels.
                        float l = dot(tex, vec3(0.333));
                        vec3 brush = vec3(0.6, 0.62, 0.78) * mix(vec3(0.85), min(tex, vec3(1.2)), 1.0 - far);
                        brush = mix(brush, vec3(0.62), (1.0 - smoothstep(0.55, 0.75, l)) * (1.0 - far));
                        brush = mix(brush, vec3(cut_pale, cut_pale * 0.97, cut_pale * 0.9), smoothstep(1.4, 1.6, l) * (1.0 - far));
                        ALBEDO = mix(leaf, brush, COLOR.g);
                        // It multiplies the ground after its fog, so it lets go wherever the valley mist covers the ground.
                        ALBEDO = mix(ALBEDO, vec3(1.0), csky_mist_amount((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD));
                    }
                    """,
            },
        };
        material.SetShaderParameter("litter", TextureUpload.CreateColor(image));
        material.SetShaderParameter("litter_mean", mean);
        material.SetShaderParameter("litter_dark", _t.LitterDark);
        material.SetShaderParameter("cut_pale", _t.CutPale);
        return material;
    }

    // A word or the Rich vegetation changed: new bands, new tier looks, and every cell built again before the next frame.
    private void Show(ResolvedWord word, bool rich)
    {
        _shown = (word.Word, rich);
        _b = BandsOf(_t, word.Word, rich);
        Log.Info("world", $"generated forest: 3D Scenery {word.Word}{(word.Rule != null ? $" by {word.Rule}" : string.Empty)}, rich {rich}: {_b}");
        _species = _b.Stand > 0f ? _cover.Species.Select(Looks).ToArray() : Array.Empty<Species>();
        foreach (var node in _cells.Values)
            node.QueueFree();
        _cells.Clear();
        _pending.Clear();
        _wantedAt = new Vector3(float.NaN, 0f, 0f);
        _settled = false;
        if (_surface != null)
        {
            Dress(_surface);
            Band(_surface);
        }
    }

    // A crown class's mean colour. A class the tree set lacks takes the commonest one's, so the surface still draws.
    private Color ClassMean(string cls) => _classMean.TryGetValue(cls, out var c) ? c : _classMean[_cover.ClassTargets.Where(t => _classMean.ContainsKey(t.Key)).MaxBy(t => t.Value).Key];

    // A species' tier looks under the current bands. A stand-in is the variant's baked impostor at its hero's size, else the far model.
    private Species Looks(ForestCover.Kind sp)
    {
        float Width(string m) => VegetationModels.ForMean(_t.Models, m, null) is { } model ? Math.Max(model.Mesh.GetAabb().Size.X, model.Mesh.GetAabb().Size.Z) : 10f;
        var hero = sp.Hero.Select(m => LookOf(m, Width(m), Hero, 0f, 0f)).ToArray();
        float last = Math.Max(_b.Stand, _b.Crest);
        Look[] Stand(int tier, float start, float end) => sp.Mid.Select((m, v) =>
            FileAccess.FileExists($"{ForestCover.ModelsFolder}/{_t.Models}/{m}_imp.glb.bin")
                ? LookOf(m + "_imp", Width(sp.Hero[v]), tier, start, end) with { Size = hero[v].Size }
                : LookOf(sp.Far, Width(sp.Far), tier, start, end)).ToArray();
        return new Species(hero, sp.Mid.Select(m => LookOf(m, Width(m), Mid, 0f, 0f)).ToArray(),
            Stand(Far, 0f, Sparsing ? _b.Thin : _b.Stand), Stand(Far, 0f, Sparsing ? _b.Thin : last),
            Stand(Sparse, _b.Thin, _b.Stand), Stand(Sparse, _b.Thin, last));
    }

    // A tier's look. A stand-in's band ends at its own reach, fading over the last sixth.
    private Look LookOf(string model, float width, int tier, float startM, float endM)
    {
        var m = VegetationModels.ForMean(_t.Models, model, null);
        if (m == null)
            return new Look(null, null!, new Vector2(10f, 18f));
        var aabb = m.Mesh.GetAabb();
        var size = new Vector2(Math.Max(aabb.Size.X, aabb.Size.Z), aabb.End.Y);
        var bands = startM > 0f ? new Vector4(_b.Hero.X, _b.Hero.Y, startM * 0.83f, startM) : new Vector4(_b.Hero.X, _b.Hero.Y, _b.Mid.X, _b.Mid.Y);
        var end = tier >= Far ? new Vector2(endM * 0.83f, endM) : new Vector2(1e6f, 1e6f + 1f);
        var material = VegetationModels.ForestMaterial(m, width, Math.Min(tier, Far), bands, end, _cover.WoodUv, new Vector3(1e6f, 1e6f + 1f, 1f));
        material.SetShaderParameter(VegetationModels.CardMarkParam, model.EndsWith("_imp", StringComparison.Ordinal));
        material.SetShaderParameter(VegetationModels.HandoffParam, tier == Sparse && startM > 0f);
        Dress(material);
        return new Look(m, material, size);
    }

    // Builds run on the thread pool; the main thread only turns finished arrays into nodes, inside the budget.
    // The first frame after a change waits for everything in view, so a still shot never shows a half-built forest.
    private void Stream(Vector3 eye, long start)
    {
        // Nothing here allocates on a quiet frame: the scans run only when the wanted set moved or a node landed, into reused lists.
        _eye = eye;
        var snapped = new Vector3(MathF.Round(eye.X / 16f) * 16f, MathF.Round(eye.Y / 16f) * 16f, MathF.Round(eye.Z / 16f) * 16f);
        if (snapped != _wantedAt)
        {
            _wantedAt = snapped;
            Wanted(eye);
            _dirty = true;
        }
        if (_dirty)
        {
            _dirty = false;
            _holes.Clear();
            foreach (var w in _wanted)
            {
                if (w.Tier is > Sparse and < Litter && !_cells.ContainsKey(w))
                    _holes.Add(Rect(w));
            }
            _keys.Clear();
            foreach (var key in _cells.Keys)
            {
                if (!_wanted.Contains(key) && Retire(key, eye))
                    _keys.Add(key);
            }
            foreach (var key in _keys)
            {
                _cells[key].QueueFree();
                _cells.Remove(key);
            }
            _keys.Clear();
            foreach (var key in _pending.Keys)
            {
                if (!_wanted.Contains(key))
                    _keys.Add(key);
            }
            foreach (var key in _keys)
                _pending.Remove(key);
            _keys.Clear();
            foreach (var key in _wanted)
            {
                if (!_cells.ContainsKey(key) && !_pending.ContainsKey(key))
                    _keys.Add(key);
            }
            _keys.Sort(_nearer);
            int starts = _settled ? Math.Min(16, _keys.Count) : _keys.Count;
            for (int n = 0; n < starts; n++)
            {
                var k = _keys[n];
                _pending[k] = Task.Run(() => k.Tier <= Sparse ? BuildTrees(k) : k.Tier == Litter ? BuildLitter(k) : (object)BuildSurface(k));
            }
            _dirty = starts < _keys.Count;
        }
        if (!_settled)
            Task.WaitAll(_pending.Values.ToArray());
        if (_pending.Count == 0)
            return;
        _keys.Clear();
        foreach (var (key, task) in _pending)
        {
            if (task.IsCompleted)
                _keys.Add(key);
        }
        _keys.Sort(_nearer);
        foreach (var key in _keys)
        {
            if (_settled && Stopwatch.GetElapsedTime(start).TotalMilliseconds > _lab.BudgetMs)
                break;
            var result = _pending[key].Result;
            _pending.Remove(key);
            var node = result switch
            {
                TreeCell trees => TreeNode(key, trees),
                LitterCell litter => LitterNode(key, litter),
                _ => SurfaceNode(key, (SurfaceCell)result),
            };
            _cells[key] = node;
            AddChild(node);
            _cellsBuilt++;
            _dirty = true;
        }
    }

    // The cells each tier wants round the eye. The tree tiers and the litter reach their band's far edge.
    // The canopy surface is a quadtree of 4096 m roots, finer toward the eye.
    private void Wanted(Vector3 eye)
    {
        var set = _wanted;
        set.Clear();
        foreach (int tier in StreamedTiers)
        {
            var (near, far) = Reach(tier);
            if (far <= 0f)
                continue;
            float size = CellM[tier];
            int r = (int)MathF.Ceiling(Math.Max(far, EndOf(tier, 0, 0, far)) / size) + 1, cx = (int)MathF.Floor(eye.X / size), cz = (int)MathF.Floor(eye.Z / size);
            for (int z = cz - r; z <= cz + r; z++)
            {
                for (int x = cx - r; x <= cx + r; x++)
                {
                    var (min, max) = Span((tier, x, z), eye);
                    if (min < EndOf(tier, x, z, far) && max > near && Inside(tier, x, z))
                        set.Add((tier, x, z));
                }
            }
        }
        int roots = (int)MathF.Ceiling(_grid.HalfExtent / CellM[Sheet]) + 1;
        int ox = (int)MathF.Floor(_grid.Centre.X / CellM[Sheet]), oz = (int)MathF.Floor(_grid.Centre.Y / CellM[Sheet]);
        for (int z = oz - roots; z <= oz + roots; z++)
        {
            for (int x = ox - roots; x <= ox + roots; x++)
                Quad(Sheet, x, z, eye, set);
        }
    }

    private void Quad(int tier, int x, int z, Vector3 eye, HashSet<(int, int, int)> set)
    {
        if (!Inside(tier, x, z))
            return;
        var (min, max) = Span((tier, x, z), eye);
        float switchAt = tier switch { Sheet => _b.Sheet, L2 => _b.Surface.Y, L1 => _b.Surface.X, _ => 0f };
        if (tier == Sheet)
        {
            if (min >= switchAt)
                set.Add((tier, x, z));
            else
            {
                int split = (int)(CellM[Sheet] / CellM[L2]);
                for (int k = 0; k < split * split; k++)
                    Quad(L2, (x * split) + (k % split), (z * split) + (k / split), eye, set);
            }
            return;
        }
        if (tier == L0)
        {
            if (max > _b.Mid.X - 32f)
                set.Add((tier, x, z));
            return;
        }
        if (min >= switchAt)
        {
            set.Add((tier, x, z));
            return;
        }
        int ratio = (int)(CellM[tier] / CellM[tier - 1]);
        for (int k = 0; k < ratio * ratio; k++)
            Quad(tier - 1, (x * ratio) + (k % ratio), (z * ratio) + (k / ratio), eye, set);
    }

    // A tree or litter cell goes once 64 m past its reach. A surface cell goes once every wanted cell over its square is built.
    private bool Retire((int Tier, int X, int Z) key, Vector3 eye)
    {
        if (key.Tier is <= Sparse or Litter)
        {
            var (near, far) = Reach(key.Tier);
            far = EndOf(key.Tier, key.X, key.Z, far);
            var (min, max) = Span(key, eye);
            return !(min < far + 64f && max > near - 64f);
        }
        var rect = Rect(key);
        foreach (var hole in _holes)
        {
            if (hole.Intersects(rect))
                return false;
        }
        return true;
    }

    private (float Near, float Far) Reach(int tier)
    {
        float last = _b.Stand > 0f ? Math.Max(_b.Stand, _b.Crest) : 0f;
        return tier switch
        {
            Hero => (0f, _b.Hero.Y),
            Mid => (_b.Hero.X, _b.Mid.Y),
            Far => (_b.Mid.X, Sparsing ? _b.Thin : last),
            Sparse => (_b.Thin * 0.83f, Sparsing ? last : 0f),
            _ => (0f, _b.Stand > 0f ? LitterReach : 0f),
        };
    }

    // The last stand-in tier reaches farther on a crest cell.
    private float EndOf(int tier, int x, int z, float far) =>
        tier == (Sparsing ? Sparse : Far) ? (_crestCells.Contains((x, z)) ? Math.Max(_b.Stand, _b.Crest) : _b.Stand) : far;

    // The nearest and furthest 3D distance from the eye to a cell, the cell taken as its ground height and 60 m of slack.
    private (float Min, float Max) Span((int Tier, int X, int Z) key, Vector3 eye)
    {
        float size = CellM[key.Tier], x0 = key.X * size, z0 = key.Z * size;
        float dx = Math.Max(Math.Max(x0 - eye.X, eye.X - (x0 + size)), 0f), dz = Math.Max(Math.Max(z0 - eye.Z, eye.Z - (z0 + size)), 0f);
        float fx = Math.Max(Math.Abs(eye.X - x0), Math.Abs(eye.X - x0 - size)), fz = Math.Max(Math.Abs(eye.Z - z0), Math.Abs(eye.Z - z0 - size));
        float h = _grid.HeightAt(Math.Clamp(x0 + (size / 2f), _x0, _x1), Math.Clamp(z0 + (size / 2f), _z0, _z1));
        float dy = Math.Max(Math.Abs(eye.Y - h) - 60f, 0f);
        return (MathF.Sqrt((dx * dx) + (dz * dz) + (dy * dy)), MathF.Sqrt((fx * fx) + (fz * fz) + (dy * dy)));
    }

    private bool Inside(int tier, int x, int z)
    {
        float size = CellM[tier];
        return (x + 1) * size > _x0 && x * size < _x1 && (z + 1) * size > _z0 && z * size < _z1;
    }

    // One tree cell's instance rows per model shape, every instance in world coordinates (worker thread).
    // A tree's origin turns it and picks its switch distance, so it must be the same float in every tier.
    private TreeCell BuildTrees((int Tier, int X, int Z) key)
    {
        long start = Stopwatch.GetTimestamp();
        float size = CellM[key.Tier];
        // The thread's own lists, kept between cells so a build grows none; the rows go out in pooled arrays.
        var bins = t_bins ??= new Dictionary<(int S, int V), List<float>>();
        foreach (var l in bins.Values)
            l.Clear();
        // One instance's transform and colour; the zeros never change.
        Span<float> row = stackalloc float[16];
        row.Clear();
        foreach (var (i, j, t) in _cover.TreesIn(key.X * size, key.Z * size, size))
        {
            uint h = ((uint)i * 0x8DA6B343u) ^ ((uint)j * 0xD8163841u);
            bool dropped = Sparsing && ((h ^ (h >> 15)) * 0x2C1B3C6Du >> 22) / 1023f >= _b.Keep;
            if (key.Tier == Sparse && dropped)
                continue;
            // A stand-in card squashed flat reads as a dark blot, so stumps and slash draw in the model tiers only.
            if (key.Tier >= Far && t.Growth is ForestCover.Growth.Stump or ForestCover.Growth.Slash)
                continue;
            var sp = _species[t.Species];
            int v = t.Variant % sp.Mid.Length;
            var look = key.Tier == Hero ? sp.Hero[t.Variant % sp.Hero.Length] : key.Tier == Mid ? sp.Mid[v] : sp.Far[v];
            var mid = sp.Mid[v];
            if (!bins.TryGetValue((t.Species, v), out var list))
                bins[(t.Species, v)] = list = new List<float>();
            // Every tier stands at the middle model's height and crown width; the trunk thickens faster than the tree grows.
            float sy = mid.Size.Y * t.Size * t.Squash / look.Size.Y, sx = mid.Size.X * t.Size / look.Size.X * (key.Tier == Sparse ? ForestCover.Widen(_b.Keep, _t.ThinWiden) : 1f);
            float girth = t.Size * MathF.Pow(t.Size, 0.6f);
            var c = _lab.Tiers ? TierColours[key.Tier] : t.Tint;
            row[0] = t.Mirror ? -sx : sx;
            row[3] = t.At.X;
            row[5] = sy;
            row[7] = t.At.Y;
            row[10] = girth;
            row[11] = t.At.Z;
            row[12] = c.R;
            row[13] = c.G;
            row[14] = c.B;
            row[15] = t.Class == "grey" ? _t.SnagShade : 1f;
            list.AddRange(row);
        }
        var rows = new List<(int S, int V, float[] Rows, int Count)>(bins.Count);
        foreach (var (k, l) in bins)
        {
            if (l.Count == 0)
                continue;
            var a = ArrayPool<float>.Shared.Rent(l.Count);
            l.CopyTo(a);
            rows.Add((k.S, k.V, a, l.Count));
        }
        return new TreeCell(rows, Worst(start));
    }

    // The worker's slowest cell build so far, in ms.
    private double Worst(long start)
    {
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        lock (_pending)
            _worstCellMs = Math.Max(_worstCellMs, ms);
        return ms;
    }

    private Node3D TreeNode((int Tier, int X, int Z) key, TreeCell built)
    {
        var cell = new Node3D { Name = $"t{key.Tier}_{key.X}_{key.Z}" };
        foreach (var (s, v, rows, count) in built.Bins)
        {
            var sp = _species[s];
            bool crest = _crestCells.Contains((key.X, key.Z));
            var look = key.Tier switch { Hero => sp.Hero[v % sp.Hero.Length], Mid => sp.Mid[v], Far => (crest ? sp.FarCrest : sp.Far)[v], _ => (crest ? sp.SparseCrest : sp.Sparse)[v] };
            if (look.Model == null)
            {
                ArrayPool<float>.Shared.Return(rows);
                continue;
            }
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = look.Model.Mesh, InstanceCount = count / 16 };
            // The span overload: the rented array is longer than the rows, and goes back to the pool once copied.
            RenderingServer.MultimeshSetBuffer(mm.GetRid(), rows.AsSpan(0, count));
            ArrayPool<float>.Shared.Return(rows);
            // No visibility range: a range needs a cell-centred node, whose sum would move each tree's origin bits.
            cell.AddChild(new MultiMeshInstance3D
            {
                Name = $"{_cover.Species[s].Name}{v}",
                Multimesh = mm,
                MaterialOverride = look.Material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Layers = VegetationModels.Layer,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            });
        }
        return cell;
    }

    // The ground mesh's own triangles under a litter cell, 0.25 m up (worker thread). Red carries the forest's density at
    // each corner and green a cut-over's depth. Quads with neither are left out.
    private LitterCell BuildLitter((int Tier, int X, int Z) key)
    {
        long start = Stopwatch.GetTimestamp();
        const float m = GeneratedWorld.MeshMetres;
        float size = CellM[key.Tier];
        // The thread's own lists, kept between cells; only the final arrays are new.
        var verts = t_litterVerts ??= new List<Vector3>();
        var colours = t_litterColours ??= new List<Color>();
        verts.Clear();
        colours.Clear();
        int q0 = (int)MathF.Floor(((key.X * size) - _x0) / m), r0 = (int)MathF.Floor(((key.Z * size) - _z0) / m), count = (int)(size / m);
        var corner = new (Vector3 P, Color C)[4];
        for (int qz = r0; qz < r0 + count; qz++)
        {
            for (int qx = q0; qx < q0 + count; qx++)
            {
                if (qx < 0 || qz < 0 || qx >= _grid.Quads || qz >= _grid.Quads || _grid.YardAt(qx, qz))
                    continue;
                bool any = false;
                for (int k = 0; k < 4; k++)
                {
                    float px = _x0 + ((qx + (k & 1)) * m), pz = _z0 + ((qz + (k >> 1)) * m);
                    corner[k] = (new Vector3(px, _grid.HeightAt(px, pz) + 0.25f, pz), new Color(_cover.DensityAt(px, pz), _cover.CutAt(px, pz), 0f));
                    any |= corner[k].C.R > 0f || corner[k].C.G > 0f;
                }
                if (!any)
                    continue;
                // HeightAt's split: the triangle with fv >= fu holds corners 00, 01 and 11.
                foreach (int k in QuadCorners)
                {
                    verts.Add(corner[k].P);
                    colours.Add(corner[k].C);
                }
            }
        }
        return new LitterCell(verts.ToArray(), colours.ToArray(), Worst(start));
    }

    private Node3D LitterNode((int Tier, int X, int Z) key, LitterCell built)
    {
        var cell = new Node3D { Name = $"g{key.X}_{key.Z}" };
        if (built.Vertices.Length == 0)
            return cell;
        // Disposed after the call, so the finalizer cannot free the native array while the mesh still reads it.
        using var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = built.Vertices;
        arrays[(int)Mesh.ArrayType.Color] = built.Colours;
        arrays[(int)Mesh.ArrayType.TexUV] = built.Vertices.Select(p => new Vector2(p.X, p.Z) / 12f).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        cell.AddChild(new MeshInstance3D { Name = "litter", Mesh = mesh, MaterialOverride = _ground, SortingOffset = LitterSort, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled });
        return cell;
    }

    // One canopy surface cell (worker thread): the ground lifted to the crowns' tops on the level's grid.
    // UV.x carries the forest's density, so the surface frays out where the forest does.
    private SurfaceCell BuildSurface((int Tier, int X, int Z) key) =>
        BuildSurface(key.Tier, key.X * CellM[key.Tier], key.Z * CellM[key.Tier], CellM[key.Tier]);

    // The surface over a square from (x0, z0) on a level's grid. A map-edge cell's sheet is a level cut to its 1,024 m tile.
    private SurfaceCell BuildSurface(int tier, float x0, float z0, float size)
    {
        long start = Stopwatch.GetTimestamp();
        float g = GridM[tier], s = _cover.Spacing;
        int q = (int)(size / g), n = q + 1;
        var height = new float[n * n];
        var lift = new float[n * n];
        var colour = new Color[n * n];
        var redShare = new float[n * n];
        var density = new float[n * n];
        int window = tier == L0 ? 2 : 1;
        // Where neighbouring vertices' windows overlap, each tree is picked once for the cell.
        int li = (int)MathF.Floor(x0 / s) - window, lj = (int)MathF.Floor(z0 / s) - window;
        int across = (int)MathF.Floor((x0 + (q * g)) / s) + window - li + 1, deep = (int)MathF.Floor((z0 + (q * g)) / s) + window - lj + 1;
        var trees = g < ((2 * window) + 1) * s ? ArrayPool<ForestCover.Tree?>.Shared.Rent(across * deep) : null;
        for (int k = 0; trees != null && k < across * deep; k++)
            trees[k] = _cover.TreeAt(li + (k % across), lj + (k / across));
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                float x = x0 + (a * g), z = z0 + (b * g), ground = _grid.HeightAt(x, z);
                int si = (int)MathF.Floor(x / s), sj = (int)MathF.Floor(z / s);
                float best = float.MinValue, sum = 0f, weight = 0f, red = 0f, warm = 0f;
                int count = 0, slots = 0;
                var tint = new Color(0f, 0f, 0f);
                for (int j = sj - window; j <= sj + window; j++)
                {
                    for (int i = si - window; i <= si + window; i++)
                    {
                        slots++;
                        if ((trees != null ? trees[((j - lj) * across) + i - li] : _cover.TreeAt(i, j)) is not { Growth: ForestCover.Growth.Standing } t)
                            continue;
                        var sp = _cover.Species[t.Species];
                        var mid = sp.MidSize[t.Variant % sp.MidSize.Length] * t.Size;
                        float r = mid.X * 0.5f, d = new Vector2(t.At.X - x, t.At.Z - z).Length(), top = t.At.Y + mid.Y;
                        if (d < r * 1.15f)
                            best = Math.Max(best, top - (0.22f * mid.Y * (d / r) * (d / r)));
                        sum += top - ground - (0.1f * mid.Y);
                        count++;
                        float w = tier == L0 ? Math.Max(0.05f, 1f - (d / (r * 1.3f))) : 1f;
                        // A crown's colour is its tint times its own leaves' mean, as the tree draws it. A snag gives the surface none.
                        if (t.Class == "grey")
                            continue;
                        if (t.Class is "red" or "bronze" or "gold")
                        {
                            red += t.Class == "red" ? w : 0f;
                            warm += w;
                            continue;
                        }
                        tint += t.Tint * _leaf[sp.Name] * w;
                        weight += w;
                    }
                }
                // Every level but the sheet keeps the highest dome at its vertex, so a ridge seen edge-on shows a ragged line of crowns.
                float rise = tier != Sheet && best > float.MinValue ? best - ground : count > 0 ? sum / slots : 0f;
                int at = (b * n) + a;
                // The cover is the mask's mean round the vertex. The interpolated edge then runs where the mask's does, not
                // stepping from vertex to vertex. Near, only a mean past 0.5 counts. The surface keeps inside the trees, and
                // a narrow stand (a fencerow, brush at an edge) takes none.
                density[at] = count == 0 ? 0f : g >= 32f ? _cover.MeanDensity(x, z, g / 3f) : Math.Clamp((2f * _cover.MeanDensity(x, z, 10f)) - 1f, 0f, 1f);
                lift[at] = density[at] > 0f ? Math.Max(rise, 1.5f) : 0f;
                height[at] = ground + lift[at];
                // The green crowns' mean tint; alpha the turned share, and UV2.y the red share of the turned.
                var c = weight > 0f ? tint / weight : warm > 0f ? ClassMean("green") : new Color(0.3f, 0.26f, 0.19f);
                colour[at] = _lab.Tiers ? new Color(TierColours[tier], 0f) : new Color(c.R, c.G, c.B, warm / Math.Max(weight + warm, 1e-3f));
                redShare[at] = warm > 0f ? red / warm : 0f;
            }
        }
        // An uncovered vertex beside a covered one stands at its neighbours' crown height, so the frayed edge is level, not a wall.
        var edgeLift = (float[])lift.Clone();
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                int at = (b * n) + a;
                for (int k = 0; k < 9 && density[at] <= 0f; k++)
                {
                    int na = a + (k % 3) - 1, nb = b + (k / 3) - 1;
                    if (na >= 0 && nb >= 0 && na < n && nb < n && density[(nb * n) + na] > 0f)
                        edgeLift[at] = Math.Max(edgeLift[at], lift[(nb * n) + na]);
                }
                height[at] += edgeLift[at] - lift[at];
            }
        }
        lift = edgeLift;
        // Normals off a smoothed height: the crowns' maxima fold the mesh, and the tile and the crown domes shade them.
        // A skirt drops 8 m round the edge, so a level's seam with its neighbour shows no gap.
        var smooth = Blur(Blur(height, n), n);
        var edge = Enumerable.Range(0, q).Concat(Enumerable.Range(0, q).Select(b => (b * n) + q))
            .Concat(Enumerable.Range(0, q).Select(a => (q * n) + q - a)).Concat(Enumerable.Range(0, q).Select(b => (q - b) * n)).ToArray();
        // Written straight into arrays of their final size: Godot copies them out, so any list in between doubles the garbage.
        int first = n * n, all = first + edge.Length;
        bool alone = _b.Stand <= 0f;
        var verts = new Vector3[all];
        var normals = new Vector3[all];
        var colours = new Color[all];
        var uvs = new Vector2[all];
        var lifts = new Vector2[all];
        var index = new int[(q * q * 6) + (edge.Length * 6)];
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                int at = (b * n) + a;
                float hx = smooth[(b * n) + Math.Min(a + 1, q)] - smooth[(b * n) + Math.Max(a - 1, 0)];
                float hz = smooth[(Math.Min(b + 1, q) * n) + a] - smooth[(Math.Max(b - 1, 0) * n) + a];
                float span = 2f * g;
                verts[at] = new Vector3(x0 + (a * g), smooth[at], z0 + (b * g));
                normals[at] = new Vector3(-hx / (a == 0 || a == q ? span / 2f : span), 1f, -hz / (b == 0 || b == q ? span / 2f : span)).Normalized();
                colours[at] = colour[at];
                // UV.y is the lift share a surface drawn alone drops. No trunks stand under a small wood's lid, so it lies on the ground.
                uvs[at] = new Vector2(density[at], alone && lift[at] > 0f ? 1f - Mathf.SmoothStep(0.5f, 0.9f, _cover.MeanDensity(verts[at].X, verts[at].Z, WoodStep)) : 0f);
                lifts[at] = new Vector2(lift[at] + smooth[at] - height[at], redShare[at]);
            }
        }
        int wi = 0;
        for (int b = 0; b < q; b++)
        {
            for (int a = 0; a < q; a++)
            {
                int p00 = (b * n) + a, p10 = p00 + 1, p01 = p00 + n, p11 = p01 + 1;
                (index[wi], index[wi + 1], index[wi + 2], index[wi + 3], index[wi + 4], index[wi + 5]) = (p00, p11, p01, p00, p10, p11);
                wi += 6;
            }
        }
        for (int k = 0; k < edge.Length; k++)
        {
            int e = edge[k], d = first + k;
            verts[d] = verts[e] - new Vector3(0f, 8f, 0f);
            normals[d] = normals[e];
            colours[d] = colours[e];
            uvs[d] = uvs[e];
            // The skirt's foot reads as unlifted: seen from above a level seam it stood as a streaked wall, now its lower half frays.
            lifts[d] = new Vector2(0f, lifts[e].Y);
            int a0 = e, a1 = edge[(k + 1) % edge.Length], d1 = first + ((k + 1) % edge.Length);
            (index[wi], index[wi + 1], index[wi + 2], index[wi + 3], index[wi + 4], index[wi + 5]) = (a0, a1, d1, a0, d1, d);
            wi += 6;
        }
        return new SurfaceCell(verts, normals, colours, uvs, lifts, index, Worst(start));
    }

    private Node3D SurfaceNode((int Tier, int X, int Z) key, SurfaceCell built)
    {
        var node = new MeshInstance3D
        {
            Name = $"s{key.Tier}_{key.X}_{key.Z}",
            Mesh = SurfaceMesh(built),
            MaterialOverride = _surface ??= SurfaceMaterial(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
        node.SetMeta("tris", built.Index.Length / 3);
        return node;
    }


    private ShaderMaterial SurfaceMaterial()
    {
        var image = new Image();
        image.LoadPngFromBuffer(FileAccess.GetFileAsBytes($"{ForestCover.ModelsFolder}/{_t.Models}/canopy_tile.png.bin"));
        image.Convert(Image.Format.Rgba8);
        // The tile gives the leaves' light and shade only; the crown's class gives the colour.
        float lum = 0f;
        int seen = 0;
        for (int y = 0; y < image.GetHeight(); y += 8)
        {
            for (int x = 0; x < image.GetWidth(); x += 8, seen++)
            {
                var c = image.GetPixel(x, y).SrgbToLinear();
                lum += (0.2126f * c.R) + (0.7152f * c.G) + (0.0722f * c.B);
            }
        }
        image.GenerateMipmaps();
        var material = ShaderTwins.Follow(new ShaderMaterial(), _surfaceShader ??= ShaderTwins.Make(SurfaceCode, "forest-surface", "forest-surface"));
        material.SetShaderParameter("forest_tile", TextureUpload.CreateColor(image));
        long baked = Stopwatch.GetTimestamp();
        int side = (int)MathF.Ceiling(2f * _grid.HalfExtent / MaskCell);
        var mask = Image.CreateFromData(side, side, false, Image.Format.Rg8, _mask.Result);
        mask.GenerateMipmaps();
        material.SetShaderParameter("forest_mask", TextureUpload.Create(mask));
        material.SetShaderParameter("forest_mask_rect", new Vector4(_x0, _z0, 1f / (side * MaskCell), 1f / (side * MaskCell)));
        Log.Info("world", $"generated forest: the canopy mask, {side} texels a side, waited {Stopwatch.GetElapsedTime(baked).TotalMilliseconds:0} ms");
        material.SetShaderParameter("forest_tile_m", _t.TileMetres);
        material.SetShaderParameter("forest_tile_lum", lum / seen);
        material.SetShaderParameter("forest_surface_tint", V3(_t.SurfaceTint));
        material.SetShaderParameter("forest_sheen", _t.Sheen);
        material.SetShaderParameter("forest_tile_bump", _t.Bump);
        material.SetShaderParameter("forest_tile_gain", _t.TileGain);
        material.SetShaderParameter("forest_crown", _t.CrownMetres);
        material.SetShaderParameter("forest_red", V3(ClassMean("red")));
        material.SetShaderParameter("forest_bronze", V3(ClassMean("bronze")));
        material.SetShaderParameter("forest_gold", V3(ClassMean("gold")));
        material.SetShaderParameter("forest_gold_share", GoldShare(_cover.ClassTargets));
        Dress(material);
        Band(material);
        return material;
    }

    // The surface's band-dependent uniforms: where it sinks under the stand-ins and where it dithers in.
    private void Band(ShaderMaterial m)
    {
        m.SetShaderParameter("forest_sink", _b.Stand > 0f ? _t.Sink : 0f);
        m.SetShaderParameter("forest_alone", _b.Stand > 0f ? 0f : 1f);
        m.SetShaderParameter("forest_stand", new Vector2(_b.Stand * 0.83f, Math.Max(_b.Stand, 1f)));
        // With no stand-ins the surface alone draws the forest. Near the eye its 8 m grid reads as wedges, so it starts past 250 m.
        m.SetShaderParameter("surface_band", _b.Stand > 0f ? _b.Mid : new Vector2(250f, 450f));
    }

    private void Dress(ShaderMaterial m)
    {
        m.SetShaderParameter("bark_tint", V3(_t.Bark));
        m.SetShaderParameter("forest_grade", V4(_t.Grade));
        m.SetShaderParameter("forest_facing", _t.Facing);
        m.SetShaderParameter("forest_light", V4(_t.Light));
        m.SetShaderParameter("forest_dither", _b.Dither);
        m.SetShaderParameter("forest_card_saturation", _t.CardSaturation);
    }

    // Trees alive per tree tier and how many stand inside their reach, before the per-tree dither. Then the surface's cells and
    // triangles per level, the draw count, the worst worker build, and the stems, species and classes round the eye.
    private string Census(Vector3 eye)
    {
        var alive = new long[4];
        var drawn = new long[4];
        var tris = new long[8];
        var cells = new int[9];
        int draws = 0;
        foreach (var ((tier, cx, cz), node) in _cells)
        {
            cells[tier]++;
            if (tier == Litter)
            {
                draws += node.GetChildCount();
                continue;
            }
            if (tier > Sparse)
            {
                tris[tier] += (int)node.GetMeta("tris");
                draws++;
                continue;
            }
            var (near, far) = Reach(tier);
            far = EndOf(tier, cx, cz, far);
            foreach (var child in node.GetChildren())
            {
                draws++;
                if (child is not MultiMeshInstance3D mmi)
                    continue;
                var mm = mmi.Multimesh;
                int faces = mm.Mesh.GetFaces().Length / 3;
                var buffer = mm.Buffer;
                for (int k = 0; k < mm.InstanceCount; k++)
                {
                    alive[tier]++;
                    float d = eye.DistanceTo(new Vector3(buffer[(k * 16) + 3], buffer[(k * 16) + 7], buffer[(k * 16) + 11]));
                    if (d >= near && d < far)
                    {
                        drawn[tier]++;
                        tris[tier] += faces;
                    }
                }
            }
        }
        string[] names = { "hero", "mid", "far", "sparse", "surf8", "surf16", "surf32", "sheet64" };
        var (perHa, species, classes) = _cover.Survey(eye.X, eye.Z, 2000f);
        string Shares(Dictionary<string, float> d) => string.Join(" ", d.OrderByDescending(e => e.Value).Select(e => $"{e.Key} {100f * e.Value:0.0}%"));
        return string.Join("; ", Enumerable.Range(0, 4).Select(t => $"{names[t]} cells={cells[t]} alive={alive[t]} in_reach={drawn[t]} tris_in_reach={tris[t]}"))
            + "; " + string.Join("; ", Enumerable.Range(4, 4).Select(t => $"{names[t]} cells={cells[t]} tris={tris[t]}"))
            + $"; litter cells={cells[Litter]}; tree+surface nodes {draws}; worker cell max {_worstCellMs:0.0} ms; stems {perHa:0}/ha; species {Shares(species)}; classes {Shares(classes)}";
    }

    /// <summary>The lab switch's comma-separated tokens, read in docs/architecture/Mech3.md. <c>off</c> builds nothing and
    /// <c>tiers</c> colours each tier; the rest drive the measure.</summary>
    public sealed record Lab(bool Off, bool Tiers, Vector2? Haze, double BudgetMs, int CountEvery, float FlyMs, float FlyOverM, int Hold, int FlyFrames, int Layers, string Raw)
    {
        /// <summary>The lab tokens in <paramref name="value"/>; all defaults when it is unset.</summary>
        public static Lab Parse(string? value)
        {
            var tokens = (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string? Text(string name) => tokens.FirstOrDefault(t => t.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
            float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            float Num(string name, float fallback) => Text(name) is { } t ? F(t) : fallback;
            var haze = Text("haze") is { } h ? new Vector2(F(h.Split(':')[0]), F(h.Split(':')[1])) : (Vector2?)null;
            return new Lab(tokens.Contains("off"), tokens.Contains("tiers"), haze, Num("budget", 2f), (int)Num("count", 0f), Num("fly", 0f), Num("over", 120f),
                (int)Num("hold", 240f), (int)Num("flyframes", 900f), (int)Num("layers", 0f), value ?? string.Empty);
        }
    }

    // The measure tour: each pose held for Hold frames, the GPU time, draws and primitives read over its second half.
    // A fly pose flies its heading at the fly speed for FlyFrames and reports the worst wall frame.
    private sealed class Tour
    {
        private readonly (string Name, Vector3 At, Vector3 Dir, bool Fly, bool Agl)[] _poses;
        private readonly string? _shots;
        private readonly Lab _lab;
        private readonly List<double> _gpu = new(), _cpu = new();
        private readonly List<long> _draws = new(), _prims = new();
        private readonly List<(string Name, List<GeometryInstance3D> Nodes)> _groups = new();
        private int _pose = -1, _frame, _layer = -1;
        private long _alloc0, _time0;
        private TimeSpan _pause0;
        private Node? _spectator;

        private Tour((string, Vector3, Vector3, bool, bool)[] poses, string? shots, Lab lab) => (_poses, _shots, _lab) = (poses, shots, lab);

        public static Tour? Parse(string? value, string? shots, Lab lab)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            Vector3 V(string s)
            {
                var p = s.Split(',').Select(c => float.Parse(c, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                return new Vector3(p[0], p[1], p[2]);
            }
            var poses = value.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split('@'))
                .Select(p => (p[0], V(p[1]), V(p[2]), p.Skip(3).Contains("fly"), p.Skip(3).Contains("agl"))).ToArray();
            return new Tour(poses, string.IsNullOrEmpty(shots) ? null : shots, lab);
        }

        public void Step(GeneratedForest forest, Camera3D camera)
        {
            var vp = forest.GetViewport().GetViewportRid();
            if (_pose < 0)
            {
                RenderingServer.ViewportSetMeasureRenderTime(vp, true);
                _spectator = forest.GetTree().Root.FindChildren("*", string.Empty, true, false).FirstOrDefault(n => n.HasMethod("LookFrom"));
                Next(forest, camera);
                return;
            }
            var pose = _poses[_pose];
            _frame++;
            int length = pose.Fly ? _lab.FlyFrames : _layer >= 0 ? _lab.Layers : _lab.Hold;
            if (pose.Fly)
            {
                var at = camera.GlobalPosition + (new Vector3(pose.Dir.X, 0f, pose.Dir.Z).Normalized() * (Math.Max(_lab.FlyMs, 100f) / 60f));
                at.Y = forest._grid.HeightAt(at.X, at.Z) + _lab.FlyOverM;
                Place(camera, at, pose.Dir);
            }
            // The teleport onto the line builds a whole view; the flight is read from its second second on, every frame of it.
            if (pose.Fly && _frame == 60)
            {
                forest._maxBuildMs = 0;
                forest._flyWorstMs = 0;
                forest._flyOver16 = 0;
                forest._flyFrames = 0;
                forest._worstCellMs = 0;
                _alloc0 = GC.GetTotalAllocatedBytes(false);
                _pause0 = GC.GetTotalPauseDuration();
                _time0 = Stopwatch.GetTimestamp();
            }
            // ⚠ Do not read a flight's over16.7 count from the tour; read it from a plain --fly run.
            // These getters wait for the previous draw (verification PERF-43), so the tour's wall frames include the render.
            if (pose.Fly ? _frame > 60 : _frame > length / 2)
            {
                _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp));
                _cpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp));
                _draws.Add((long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame));
                _prims.Add((long)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame));
            }
            if (_frame < length)
                return;
            static double Q(List<double> v, double q) => v.Count == 0 ? 0 : v.OrderBy(x => x).ElementAt((int)Math.Min(v.Count - 1, q * v.Count));
            string Read() => FormattableString.Invariant($"gpu_ms median={Q(_gpu, 0.5):0.00} p90={Q(_gpu, 0.9):0.00} draws={Q(_draws.Select(d => (double)d).ToList(), 0.5):0} prims={Q(_prims.Select(d => (double)d).ToList(), 0.5):0}");
            if (_layer >= 0)
            {
                Log.Info("world", $"forest tour: pose {pose.Name} without {_groups[_layer].Name} ({_groups[_layer].Nodes.Count} nodes, {_groups[_layer].Nodes[0].GetPath()}) {Read()}");
                Hide(_layer, false);
                if (++_layer < _groups.Count)
                {
                    Hide(_layer, true);
                    Restart();
                    return;
                }
                _layer = -1;
                Next(forest, camera);
                return;
            }
            string extra = pose.Fly ? $" gpu_p99={Q(_gpu, 0.99):0.00} worst wall frame {forest._flyWorstMs:0.0} ms over16.7={forest._flyOver16} of {forest._flyFrames} main-thread stream max={forest._maxBuildMs:0.0} ms worker cell max={forest._worstCellMs:0.0} ms pending {forest._pending.Count} alloc_mb_s={(GC.GetTotalAllocatedBytes(false) - _alloc0) / 1e6 / Stopwatch.GetElapsedTime(_time0).TotalSeconds:0.0} gc_pause_ms={(GC.GetTotalPauseDuration() - _pause0).TotalMilliseconds:0}" : string.Empty;
            Log.Info("world", $"forest tour: pose {pose.Name} gpu_ms median={Q(_gpu, 0.5):0.00} p90={Q(_gpu, 0.9):0.00} render_cpu_ms={Q(_cpu, 0.5):0.00} draws={Q(_draws.Select(d => (double)d).ToList(), 0.5):0} prims={Q(_prims.Select(d => (double)d).ToList(), 0.5):0}{extra}; {(forest._lab.Off ? "forest off" : forest.Census(camera.GlobalPosition))}");
            if (_shots != null && !pose.Fly)
                forest.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, pose.Name + ".png"));
            if (_lab.Layers > 0 && !pose.Fly)
            {
                Groups(forest);
                Log.Info("world", $"forest tour: pose {pose.Name} ground surfaces in view {GroundSurfaces(forest, camera)}");
                if (_groups.Count > 0)
                {
                    _layer = 0;
                    Hide(0, true);
                    Restart();
                    return;
                }
            }
            Next(forest, camera);
        }

        // The ground tiles' surfaces inside the view, by name: how many draw and their triangles, the most triangles first.
        private static string GroundSurfaces(GeneratedForest forest, Camera3D camera)
        {
            var planes = camera.GetFrustum();
            var by = new Dictionary<string, (int Draws, long Tris)>();
            foreach (var n in forest.GetTree().Root.FindChildren("gen_*", nameof(Node3D), true, false))
            {
                foreach (var child in n.GetChildren())
                {
                    if (child is not MeshInstance3D { Mesh: { } mesh } mi || !mi.IsVisibleInTree())
                        continue;
                    var box = mi.GlobalTransform * mesh.GetAabb();
                    if (planes.Any(pl => Enumerable.Range(0, 8).All(k => pl.IsPointOver(box.GetEndpoint(k)))))
                        continue;
                    for (int k = 0; k < mesh.GetSurfaceCount(); k++)
                    {
                        var mat = mi.GetSurfaceOverrideMaterial(k) ?? mesh.SurfaceGetMaterial(k);
                        string name = mat?.ResourceName is { Length: > 0 } rn ? rn : mat?.GetType().Name ?? "none";
                        var arrays = mesh.SurfaceGetArrays(k);
                        int indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array().Length;
                        long tris = (indices > 0 ? indices : arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length) / 3;
                        var (d, t) = by.GetValueOrDefault(name);
                        by[name] = (d + 1, t + tris);
                    }
                }
            }
            return $"total draws={by.Values.Sum(v => v.Draws)} tris={by.Values.Sum(v => v.Tris)}: "
                + string.Join(", ", by.OrderByDescending(e => e.Value.Tris).Take(24).Select(e => $"{e.Key} {e.Value.Draws}/{e.Value.Tris}"));
        }

        // The forest splits by tier; another generated layer by its root's name; anything else by its path's first four names.
        private static string LayerOf(Node n)
        {
            for (Node? p = n, below = null; p != null; below = p, p = p.GetParent())
            {
                string name = p.Name;
                if (p is GeneratedForest)
                    return "forest_" + (below?.Name.ToString() is { Length: > 1 } cell ? cell[..(cell[0] == 'g' ? 1 : 2)] : "?");
                if (name.StartsWith("generated_", StringComparison.Ordinal))
                    return name;
                if (name.StartsWith("gen_", StringComparison.Ordinal))
                    return "gen:" + System.Text.RegularExpressions.Regex.Replace((below ?? n).Name, "[0-9_-]+$", string.Empty);
            }
            var path = n.GetPath().ToString().Split('/', StringSplitOptions.RemoveEmptyEntries);
            return string.Join("/", path.Skip(1).Take(4));
        }

        // Every visible drawn node in the scene, grouped by the layer that made it, so a pose can be read again without each.
        private void Groups(GeneratedForest forest)
        {
            _groups.Clear();
            var by = new Dictionary<string, List<GeometryInstance3D>>();
            foreach (var n in forest.GetTree().Root.FindChildren("*", nameof(GeometryInstance3D), true, false))
            {
                if (n is GeometryInstance3D g && g.IsVisibleInTree())
                {
                    string key = LayerOf(g);
                    if (!by.TryGetValue(key, out var list))
                        by[key] = list = new List<GeometryInstance3D>();
                    list.Add(g);
                }
            }
            _groups.AddRange(by.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => (e.Key, e.Value)));
        }

        private void Hide(int group, bool hide)
        {
            foreach (var g in _groups[group].Nodes)
            {
                if (GodotObject.IsInstanceValid(g))
                    g.Visible = !hide;
            }
        }

        private void Restart()
        {
            _frame = 0;
            _gpu.Clear();
            _cpu.Clear();
            _draws.Clear();
            _prims.Clear();
        }

        private void Next(GeneratedForest forest, Camera3D camera)
        {
            _pose++;
            _frame = 0;
            _gpu.Clear();
            _cpu.Clear();
            _draws.Clear();
            _prims.Clear();
            forest._worstFrameMs = 0;
            forest._framesOver16 = 0;
            forest._maxBuildMs = 0;
            if (_pose >= _poses.Length)
            {
                Log.Info("world", $"forest tour: done");
                forest.GetTree().Quit();
                _pose = _poses.Length - 1;
                return;
            }
            // An agl pose gives its height over the ground under it.
            var at = _poses[_pose].At;
            if (_poses[_pose].Agl)
                at.Y += forest._grid.HeightAt(at.X, at.Z);
            Place(camera, at, _poses[_pose].Dir);
        }

        private void Place(Camera3D camera, Vector3 at, Vector3 dir)
        {
            camera.GlobalPosition = at;
            camera.LookAt(at + dir, Vector3.Up);
            _spectator?.Call("LookFrom", at, at + dir);
        }
    }

    private sealed record Species(Look[] Hero, Look[] Mid, Look[] Far, Look[] FarCrest, Look[] Sparse, Look[] SparseCrest);

    private sealed record Look(VegetationModels.Model? Model, ShaderMaterial Material, Vector2 Size);

    private sealed record TreeCell(List<(int S, int V, float[] Rows, int Count)> Bins, double BuildMs);

    private sealed record LitterCell(Vector3[] Vertices, Color[] Colours, double BuildMs);

    private sealed record SurfaceCell(Vector3[] Vertices, Vector3[] Normals, Color[] Colours, Vector2[] Uv, Vector2[] Lift, int[] Index, double BuildMs);
}
