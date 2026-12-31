using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Where a generated world's forest stands and what each tree is, from the profile's <see cref="BiomeProfile.ForestTune"/>
/// and the model folder's <c>palette.json</c>. Engine-free and render-side: nothing here enters the hashed world.
/// <see cref="DensityAt"/> is the mask later placers read; <see cref="TreeAt"/> answers one slot of the stand's lattice.
/// <see cref="GeneratedForest"/> draws it. Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/ForestCover.cs.
/// </summary>
public sealed class ForestCover
{
    private const float FieldM = GeneratedWorld.MeshMetres;

    // The open floor's least cover: about one lone tree in two hectares.
    private const float LoneTrees = 0.002f;

    // The cover a rock face's bench keeps: scattered trees on a ledge of scrub.
    private const float BenchKeep = 0.12f;

    // Metres a farm's fencerow reaches off its line, past the widest row's edge; and the trees' clearance round a farmstead's yard.
    private const float RowReach = 26f, YardClear = 6f;

    // Metres past a landing strip's edge and departure run the trees keep clear of, before their frayed fade.
    private const float StripEdge = 6f;

    // Metres past a rail fill skirt's foot the trees keep clear, so no trunk stands in the bank.
    private const float SkirtMargin = 4f;

    // TUNE. Metres off a model the biome's own tiles stand the trees keep clear.
    private const float ModelClear = 8f;

    // Metres a dam's wall and the works below it stand clear of the trees.
    private const float DamClear = 70f;

    // TUNE. Metres above the beach's top over which the forest closes.
    private const float BeachFade = 6f;

    // Metres round a strip's parking point the trees keep clear: past the strip's edge, about 25 m away.
    private const float ParkClear = 32f;

    // TUNE. Metres round a hideout's buildings its grove stands closed, before it fades into the floor over 40 m.
    private const float GroveMetres = 70f;

    // TUNE. Metres across the clumps of trees scattered over a hideout's quiet floor.
    private const float ScatterMetres = 70f;

    private static readonly ConditionalWeakTable<GeneratedWorld.Grid, ForestCover?> Covers = new();

    private readonly GeneratedWorld.Grid _grid;
    private readonly BiomeProfile.ForestTune _t;
    private readonly uint _seed;

    // The farm hedges by mesh quad, each grown by a row's reach, and the farmsteads' yards grown by their clearing.
    private readonly Dictionary<int, GeneratedFarms.Plot[]> _hedges;
    private readonly Dictionary<int, GeneratedFarms.Plot[]> _yards;
    private readonly float[] _shares;
    private readonly Dictionary<string, float> _classGain = new();
    private readonly List<CutOver> _cuts = new();
    private readonly int _pine = -1, _snag = -1;
    private readonly Vector2 _along, _across;

    // The models the tiles stand, by each 64 m square their clearing reaches into.
    private readonly Dictionary<(int, int), List<(Vector2 At, float Radius)>> _models = new();
    private float[] _tpi = Array.Empty<float>(), _aspect = Array.Empty<float>(), _over = Array.Empty<float>(), _slope = Array.Empty<float>();
    private float _x0, _z0, _relief;
    private int _n;

    private ForestCover(GeneratedWorld.Grid grid, string palette)
    {
        _grid = grid;
        _t = grid.Profile.Forest;
        _seed = (uint)grid.Seed;
        _hedges = GeneratedFarms.Index(grid, grid.Farms, RowReach, GeneratedFarms.Crop.Hedge);
        _yards = GeneratedFarms.Index(grid, grid.Farms, YardClear + 45f, GeneratedFarms.Crop.Yard);
        var doc = JsonDocument.Parse(palette).RootElement;
        var wood = doc.GetProperty("wood_uv").EnumerateArray().Select(e => e.GetSingle()).ToArray();
        WoodUv = new Vector4(wood[0], wood[1], wood[2], wood[3]);
        var models = doc.GetProperty("models");
        Vector2 Size(string m) => new(models.GetProperty(m).GetProperty("width_m").GetSingle(), models.GetProperty(m).GetProperty("height_m").GetSingle());
        Species = doc.GetProperty("species").EnumerateArray().Select(s =>
        {
            string[] Names(string k) => s.GetProperty(k).EnumerateArray().Select(e => e.GetString()!).ToArray();
            var tints = s.GetProperty("tints").EnumerateArray().Select(t =>
            {
                var c = t.GetProperty("srgb").EnumerateArray().Select(e => e.GetSingle()).ToArray();
                return new Tint(new Color(c[0], c[1], c[2]), t.GetProperty("weight").GetSingle(), t.GetProperty("class").GetString()!);
            }).ToArray();
            string[] mids = Names("mid");
            return new Kind(s.GetProperty("name").GetString()!, s.GetProperty("share").GetSingle(), tints, Names("hero"), mids, s.GetProperty("far").GetString()!,
                mids.Select(Size).ToArray());
        }).ToArray();
        _shares = Species.Select(s => s.Share).ToArray();
        _pine = Species.ToList().FindIndex(s => s.Name == "pine");
        _snag = Species.ToList().FindIndex(s => s.Name == "chestnut");
        ClassTargets = doc.GetProperty("classes").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetSingle());
        float heading = grid.ParallelRidges is { } ridges ? Mathf.DegToRad(ridges.Heading) : 0f;
        _along = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        _across = new Vector2(-_along.Y, _along.X);
        Fields();
        Models();
        if (grid.CutOvers is { } planned)
            _cuts.AddRange(planned);
        else
            PlanCuts();
        Calibrate();
    }

    // The fields and cut-overs alone, read off the ground before the camps level it (PlanCutOvers).
    private ForestCover(GeneratedWorld.Grid grid)
    {
        _grid = grid;
        _t = grid.Profile.Forest;
        _seed = (uint)grid.Seed;
        _hedges = new Dictionary<int, GeneratedFarms.Plot[]>();
        _yards = _hedges;
        _shares = Array.Empty<float>();
        Species = Array.Empty<Kind>();
        ClassTargets = new Dictionary<string, float>();
        float heading = grid.ParallelRidges is { } ridges ? Mathf.DegToRad(ridges.Heading) : 0f;
        _along = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        _across = new Vector2(-_along.Y, _along.X);
        Fields();
        PlanCuts();
    }

    /// <summary>What a slot of the lattice holds: a standing tree, young growth (an edge's brush or a cut-over's regrowth),
    /// a stump, or a slash pile.</summary>
    public enum Growth
    {
        Standing,
        Young,
        Stump,
        Slash,
    }

    /// <summary>Where the profile's model folders sit, read through Godot in the game. The test assembly binds the
    /// repository's folder, since <c>res://</c> needs the engine.</summary>
    public static string ModelsFolder { get; internal set; } = "res://data/vegetation_models";

    /// <summary>The species in palette order, each with its tints and the model names of its tiers.</summary>
    public IReadOnlyList<Kind> Species { get; }

    /// <summary>The atlas rectangle (u0, v0, u1, v1) of the bark, which takes no crown tint.</summary>
    public Vector4 WoodUv { get; }

    /// <summary>palette.json's crown-class shares, which <see cref="TreeAt"/>'s colours are calibrated to.</summary>
    public IReadOnlyDictionary<string, float> ClassTargets { get; }

    /// <summary>The cut-over patches (lumber camps' slopes, PLAN-appalachia-biome decision 9), for E12's camps.</summary>
    public IReadOnlyList<CutOver> CutOvers => _cuts;

    /// <summary>The profile's tune, for the drawing.</summary>
    public BiomeProfile.ForestTune Tune => _t;

    /// <summary>Metres between the lattice's slots.</summary>
    public float Spacing => _t.Spacing;

    /// <summary>The forest over <paramref name="grid"/>, built once per grid; null where its profile lays none.</summary>
    public static ForestCover? Of(GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return Covers.GetValue(grid, g => Lays(g) ? new ForestCover(g, ReadPalette(g.Profile.Forest.Models)) : null);
    }

    /// <summary>The cut-overs <see cref="CutOvers"/> holds on <paramref name="grid"/>, planned on its ground as it stands, or null
    /// where the forest lays none. The grid plans them before the camps level ground at their feet, which would move them.</summary>
    public static List<CutOver>? PlanCutOvers(GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return Lays(grid) ? new ForestCover(grid)._cuts : null;
    }

    /// <summary>The model-folder text at <paramref name="path"/> under <see cref="ModelsFolder"/>, through Godot for a
    /// <c>res://</c> folder.</summary>
    public static string ReadText(string path)
    {
        string full = $"{ModelsFolder}/{path}";
        return full.StartsWith("res://", StringComparison.Ordinal) ? Godot.FileAccess.GetFileAsString(full) : File.ReadAllText(full);
    }

    /// <summary>How much wider a kept stand-in draws past the thinning distance: 1 at <paramref name="widen"/> 0, and
    /// one over the kept share's square root at 1, which fills the thinned crowns' ground.</summary>
    public static float Widen(float keep, float widen) => 1f + (widen * ((1f / MathF.Sqrt(keep)) - 1f));

    /// <summary>The tier bands the 3D Scenery word <paramref name="word"/> asks for (<see cref="Utils.VegetationModelsSetting"/>),
    /// Off's when <paramref name="richOn"/> is false: the option acts only under Rich vegetation.</summary>
    public static Bands BandsFor(BiomeProfile.ForestTune t, string word, bool richOn)
    {
        ArgumentNullException.ThrowIfNull(t);
        int k = richOn ? Math.Max(0, Utils.VegetationModelsSetting.Words.ToList().IndexOf(word)) : 0;
        float hero = t.HeroMetres[k], mid = t.MidMetres[k];
        return new Bands(hero > 0f ? new Vector2(hero * t.HeroFade[k], hero) : Vector2.Zero, mid > 0f ? new Vector2(mid * t.MidFade[k], mid) : Vector2.Zero,
            t.StandMetres[k], t.CrestMetres[k], t.ThinMetres[k], t.ThinKeep, new Vector2(t.SurfaceMetres[k], t.SurfaceFarMetres[k]), t.SheetMetres[k],
            new Vector2(t.HeroDither[k], t.MidDither[k]));
    }

    /// <summary>The share of ground the standing forest covers at a world point, 0 to 1. The mask's terms are in
    /// docs/architecture/Mech3.md; it is 0 wherever <see cref="TreeAt"/> may place no tree.</summary>
    public float DensityAt(float x, float z)
    {
        float clear = Clear(x, z);
        return clear <= 0f ? 0f : Open(x, z) * clear * (1f - CutAt(x, z));
    }

    /// <summary>The mean of <see cref="DensityAt"/> over a 3 by 3 square of points <paramref name="step"/> metres apart round
    /// a world point: the canopy surface's cover at a vertex.</summary>
    public float MeanDensity(float x, float z, float step)
    {
        float sum = 0f;
        for (int k = 0; k < 9; k++)
            sum += DensityAt(x + (((k % 3) - 1) * step), z + (((k / 3) - 1) * step));
        return sum / 9f;
    }

    /// <summary><see cref="DensityAt"/> then <see cref="CanopyAt"/> over the whole grid at <paramref name="cell"/> texel centres,
    /// two bytes 0 to 255 a texel. Rows run along +X then +Z from the grid's corner, <paramref name="side"/> texels a side.</summary>
    public byte[] Raster(float cell, out int side)
    {
        int n = side = (int)MathF.Ceiling(2f * _grid.HalfExtent / cell);
        var texels = new byte[2 * n * n];
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float x = _x0 + ((i + 0.5f) * cell), z = _z0 + ((j + 0.5f) * cell);
                texels[2 * ((j * n) + i)] = (byte)MathF.Round(255f * DensityAt(x, z));
                texels[(2 * ((j * n) + i)) + 1] = (byte)MathF.Round(255f * CanopyAt(x, z));
            }
        });
        return texels;
    }

    /// <summary>The cover the far canopy draws at a world point, <see cref="DensityAt"/>. Over a creek no wider than its slope
    /// width the crowns from both banks meet, and the lesser bank's cover closes over the water.</summary>
    public float CanopyAt(float x, float z)
    {
        if (_grid.Lines is { } lines && lines.Nearest(x, z, lines.Reach) is { Line.Kind: GeneratedLines.LineKind.Creek } n
            && n.Point.Width <= _grid.Profile.Lines.CreekSlopeWidth + 0.5f)
        {
            // Past the bank's widest wander and the bed's fade, where the trees stand.
            var lt = _grid.Profile.Lines;
            float o = (1.5f * n.Point.Width) + _t.BankClear + (lt.CreekFadeMetres * Math.Min(1f, n.Point.Width / Math.Max(lt.CreekWidthMin, 1f))) + 2f;
            if (n.Distance < o)
            {
                var across = new Vector2(-n.Point.Direction.Y, n.Point.Direction.X) * o;
                return Math.Min(DensityAt(n.Point.At.X + across.X, n.Point.At.Y + across.Y), DensityAt(n.Point.At.X - across.X, n.Point.At.Y - across.Y));
            }
        }
        return DensityAt(x, z);
    }

    /// <summary>The cut-over a world point lies in, by its ragged edge, or null.</summary>
    public CutOver? CutOverAt(float x, float z)
    {
        foreach (var cut in _cuts)
        {
            if (Depth(cut, x, z) > 0f)
                return cut;
        }
        return null;
    }

    /// <summary>The slot (<paramref name="i"/>, <paramref name="j"/>) of the lattice: the tree, stump or slash it holds, or null.
    /// A hash of the slot and the seed picks everything, so any thread asks it in any order.</summary>
    public Tree? TreeAt(int i, int j)
    {
        var p = SlotAt(i, j);
        float rank = U(Hash(i, j, _seed, 10)), min2 = _t.MinSpacing * _t.MinSpacing;
        for (int k = 0; k < 9; k++)
        {
            int ni = i + (k % 3) - 1, nj = j + (k / 3) - 1;
            if (k != 4 && (SlotAt(ni, nj) - p).LengthSquared() < min2 && U(Hash(ni, nj, _seed, 10)) > rank)
                return null;
        }
        float x = p.X, z = p.Y;
        if (!InGrid(x, z) || InGap(x, z))
            return null;
        float clear = Clear(x, z);
        if (clear <= 0f)
            return null;
        float cut = CutAt(x, z);
        var growth = Growth.Standing;
        float density = 1f;
        if (cut > 0f && U(Hash(i, j, _seed, 50)) < cut)
        {
            // A cut-over slot: regrowth, a stump or slash, or bare ground. Its edge mixes into standing forest by depth.
            float u = U(Hash(i, j, _seed, 51));
            growth = u < _t.CutYoung * clear ? Growth.Young : u < (_t.CutYoung + _t.CutStumps) * clear ? Growth.Stump
                : u < (_t.CutYoung + _t.CutStumps + _t.CutSlash) * clear ? Growth.Slash : (Growth)(-1);
            if ((int)growth < 0)
                return null;
        }
        else
        {
            density = Open(x, z) * clear;
            if (U(Hash(i, j, _seed, 49)) >= density)
                return null;
            // Where the canopy thins toward its edge, more of what stands is brush.
            if (U(Hash(i, j, _seed, 48)) < _t.BrushShare * (1f - SmoothStep(0.25f, 0.9f, density)))
                growth = Growth.Young;
        }
        return Make(i, j, x, z, growth, density);
    }

    /// <summary>Every slot's holding in the square from (<paramref name="x0"/>, <paramref name="z0"/>), <paramref name="size"/>
    /// metres a side, with its slot.</summary>
    public IEnumerable<(int I, int J, Tree Tree)> TreesIn(float x0, float z0, float size)
    {
        float s = _t.Spacing;
        for (int j = (int)MathF.Floor(z0 / s); j < (int)MathF.Floor((z0 + size) / s); j++)
        {
            for (int i = (int)MathF.Floor(x0 / s); i < (int)MathF.Floor((x0 + size) / s); i++)
            {
                if (TreeAt(i, j) is { } t)
                    yield return (i, j, t);
            }
        }
    }

    /// <summary>Stems a hectare, species and crown-class shares over a square of <paramref name="span"/> metres round a point,
    /// every second slot, counting standing trees only.</summary>
    public (float PerHa, Dictionary<string, float> Species, Dictionary<string, float> Classes) Survey(float cx, float cz, float span)
    {
        int i0 = (int)((cx - (span / 2f)) / _t.Spacing), j0 = (int)((cz - (span / 2f)) / _t.Spacing), count = (int)(span / _t.Spacing);
        var species = new Dictionary<string, float>();
        var classes = new Dictionary<string, float>();
        int stems = 0, slots = 0;
        // The rows read TreeAt alone, so they run in parallel; each row's trees join in scan order, as one loop adds them.
        int rows = count <= 0 ? 0 : ((count - 1) / 2) + 1;
        var found = new List<Tree>[rows];
        System.Threading.Tasks.Parallel.For(0, rows, r =>
        {
            int j = j0 + (2 * r);
            var row = new List<Tree>();
            for (int i = i0; i < i0 + count; i += 2)
            {
                if (TreeAt(i, j) is { Growth: Growth.Standing } t)
                    row.Add(t);
            }
            found[r] = row;
        });
        foreach (var row in found)
        {
            slots += rows;
            foreach (var t in row)
            {
                stems++;
                species[Species[t.Species].Name] = species.GetValueOrDefault(Species[t.Species].Name) + 1;
                classes[t.Class] = classes.GetValueOrDefault(t.Class) + 1;
            }
        }
        float total = Math.Max(1, stems);
        return (slots == 0 ? 0f : stems / (slots * _t.Spacing * _t.Spacing / 10000f), species.ToDictionary(e => e.Key, e => e.Value / total), classes.ToDictionary(e => e.Key, e => e.Value / total));
    }

    // Whether the grid's seed and profile lay a forest.
    internal static bool Lays(GeneratedWorld.Grid g) => g.Profile.Forest is { SeedShare: > 0 } t && Hash(g.Seed, 0, 0, 77) < t.SeedShare;

    internal static uint Hash(int i, int j, uint seed, uint salt)
    {
        uint h = ((uint)i * 0x9E3779B1u) ^ ((uint)j * 0x85EBCA77u) ^ (seed * 0xC2B2AE3Du) ^ (salt * 0x27D4EB2Fu);
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return h;
    }

    internal static float U(uint h) => (h >> 8) / 16777216f;

    // Smooth value noise on a unit lattice, 0 to 1.
    internal static float Noise(float x, float z, uint seed)
    {
        int a = (int)MathF.Floor(x), b = (int)MathF.Floor(z);
        float fx = x - a, fz = z - b;
        fx = fx * fx * (3f - (2f * fx));
        fz = fz * fz * (3f - (2f * fz));
        float top = Mathf.Lerp(U(Hash(a, b, seed, 9)), U(Hash(a + 1, b, seed, 9)), fx);
        float bottom = Mathf.Lerp(U(Hash(a, b + 1, seed, 9)), U(Hash(a + 1, b + 1, seed, 9)), fx);
        return Mathf.Lerp(top, bottom, fz);
    }

    internal static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    internal static Color Hue(Color c, float degrees) => degrees == 0f ? c : Color.FromHsv((((c.H + (degrees / 360f)) % 1f) + 1f) % 1f, c.S, c.V);

    // A class's entry in a green:bronze:gold:red list.
    internal static float ClassOf(IReadOnlyList<float> v, string cls, float other) => cls switch
    {
        "green" => v[0],
        "bronze" => v[1],
        "gold" => v[2],
        "red" => v[3],
        _ => other,
    };

    /// <summary>The floor's woodlot cover at a world point, 0 to 1, a seeded noise the farms' fields keep off.</summary>
    internal static float Woodlot(BiomeProfile.ForestTune t, uint seed, float x, float z)
    {
        float lot = (0.75f * Noise(x / t.WoodlotMetres, z / t.WoodlotMetres, seed + 62)) + (0.25f * Noise(x / (t.WoodlotMetres * 0.3f), z / (t.WoodlotMetres * 0.3f), seed + 63));
        return SmoothStep(1f - t.WoodlotShare, 1f - t.WoodlotShare + 0.05f, lot);
    }

    /// <summary>How deep inside a cut-over a world point lies, 0 outside its ragged edge to 1 well inside.</summary>
    internal float CutAt(float x, float z)
    {
        float best = 0f;
        foreach (var c in _cuts)
            best = Math.Max(best, Depth(c, x, z));
        // The fellers left a strip along a creek, so through a cut-over it keeps its line of trees.
        if (best > 0f && _grid.Lines?.Nearest(x, z, 40f) is { Line.Kind: GeneratedLines.LineKind.Creek } n)
            best *= 1f - (0.8f * Riparian(x, z) * (1f - SmoothStep(12f, 30f, n.Distance - (0.5f * n.Point.Width))));
        return best;
    }

    /// <summary>The strip of trees along a river or creek, past its bed, 0 to 1. It crowds the outside of a bend, leaves the
    /// inside's point bar bare, and breaks into stretches along the bank.</summary>
    internal float Riparian(float x, float z) =>
        _t.RiparianMetres > 0f && _grid.Lines is { } lines && lines.Nearest(x, z, lines.Reach) is { } n ? Strip(n, x, z) : 0f;

    private static float Hash(int seed, int a, int b, uint salt) => U(Hash(a, b, (uint)seed, salt));

    private static string ReadPalette(string models) => ReadText($"{models}/palette.json");

    private static int Pick(ReadOnlySpan<float> weights, float u)
    {
        float sum = 0f;
        foreach (float w in weights)
            sum += w;
        float at = u * sum;
        for (int k = 0; k < weights.Length; k++)
        {
            at -= weights[k];
            if (at < 0f)
                return k;
        }
        return weights.Length - 1;
    }

    // A patch shifts a class's odds, it never picks the class: a calm patch is nearly all green, the hottest about one red in
    // five. The slope and aspect lean moves a turned class by at most 1.5 times.
    private static float ClassOdds(string cls, float turn, float lean) => cls switch
    {
        "green" => 1.4f - turn,
        "red" => (0.08f + (2.8f * turn * turn * turn)) * MathF.Pow(1.5f, lean),
        "bronze" or "gold" => (0.3f + (1.5f * turn)) * MathF.Pow(1.5f, lean),
        _ => 1f,
    };

    private static bool InTunnel(GeneratedRail rail, float along)
    {
        for (int k = 0; k < rail.Tunnels.Count; k++)
        {
            if (along >= rail.Tunnels[k].From && along <= rail.Tunnels[k].To)
                return true;
        }
        return false;
    }

    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float f = ab.LengthSquared() > 0f ? Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return (p - (a + (ab * f))).Length();
    }

    // A separable box filter of radius r, summed and averaged or folded to its minimum.
    private static float[] Box(float[] h, int n, int r, Func<float, float, float> fold, float start, bool average)
    {
        var row = new float[n * n];
        var o = new float[n * n];
        for (int pass = 0; pass < 2; pass++)
        {
            var src = pass == 0 ? h : row;
            var dst = pass == 0 ? row : o;
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    float s = start;
                    for (int k = -r; k <= r; k++)
                        s = fold(s, pass == 0 ? src[(z * n) + Math.Clamp(x + k, 0, n - 1)] : src[(Math.Clamp(z + k, 0, n - 1) * n) + x]);
                    dst[(z * n) + x] = average ? s / ((2 * r) + 1) : s;
                }
            }
        }
        return o;
    }

    // The tree a kept slot holds: species, colour, size and turn.
    private Tree Make(int i, int j, float x, float z, Growth growth, float density)
    {
        float tpi = Math.Clamp(Field(_tpi, x, z) / _relief, -1f, 1f), aspect = Field(_aspect, x, z);
        float north = Math.Max(aspect, 0f), south = Math.Max(-aspect, 0f);
        float crest = SmoothStep(0.05f, 0.6f, tpi), hollow = SmoothStep(0.05f, 0.6f, -tpi + (0.5f * north));
        float pineClump = SmoothStep(0.5f, 0.75f, Noise(x / _t.PineClumpMetres, z / _t.PineClumpMetres, _seed + 11));
        float ribbon = SmoothStep(0.45f, 0.7f, Noise(x / 60f, z / 140f, _seed + 12));
        Span<float> w = stackalloc float[Species.Count];
        for (int k = 0; k < w.Length; k++)
        {
            w[k] = Species[k].Name switch
            {
                "oak" => _shares[k] * (1f + (0.6f * crest)),
                "maple" or "poplar" => _shares[k] * (1f + (0.8f * hollow)),
                "pine" => 0.03f + (_t.CrestPine * crest * pineClump),
                "hemlock" => 0.02f + (_t.HollowHemlock * hollow * ribbon),
                "chestnut" => (0.035f + (0.04f * Math.Max(tpi, 0f))) * _classGain.GetValueOrDefault("grey", 1f) * _t.SnagGain,
                _ => _shares[k],
            };
        }
        // A stump or slash keeps no species' look but the snag's wood; young growth has no snag.
        if (growth == Growth.Young && _snag >= 0)
            w[_snag] = 0f;
        int species = Pick(w, U(Hash(i, j, _seed, 3)));
        if (growth == Growth.Standing && _pine >= 0 && RockMargin(x, z) > 0.25f && U(Hash(i, j, _seed, 44)) < _t.RockPine)
            species = _pine;
        var sp = Species[species];
        float turn = SmoothStep(0.3f, 0.7f, (0.5f * Noise(x / _t.PatchMetres[0], z / _t.PatchMetres[0], _seed + 13))
            + (0.3f * Noise(x / _t.PatchMetres[1], z / _t.PatchMetres[1], _seed + 14)) + (0.2f * Noise(x / _t.PatchMetres[2], z / _t.PatchMetres[2], _seed + 15)));
        float lean = Math.Clamp((0.6f * tpi) + (0.4f * south) - (0.3f * north), -1f, 1f);
        Span<float> odds = stackalloc float[sp.Tints.Length];
        for (int k = 0; k < odds.Length; k++)
            odds[k] = sp.Tints[k].Weight * ClassOdds(sp.Tints[k].Class, turn, lean) * _classGain.GetValueOrDefault(sp.Tints[k].Class, 1f);
        var stop = sp.Tints[Pick(odds, U(Hash(i, j, _seed, 4)))];
        var tint = Hue(stop.Colour, ClassOf(_t.ClassHue, stop.Class, 0f)) * ClassOf(_t.ClassValue, stop.Class, 1f);
        float jitter = sp.Name is "pine" or "hemlock" ? _t.ConiferJitter : _t.Jitter;
        tint *= 1f + ((U(Hash(i, j, _seed, 5)) - 0.5f) * 2f * jitter);
        // Along the water a share of the crowns is pale, the sycamores of a riparian strip.
        if (growth == Growth.Standing && stop.Class != "grey" && Riparian(x, z) > 0.5f && U(Hash(i, j, _seed, 52)) < _t.RiparianPale)
            tint = tint.Lerp(new Color(0.62f, 0.63f, 0.5f), 0.6f);
        float age = SmoothStep(0.25f, 0.75f, (0.65f * Noise(x / _t.AgeMetres[0], z / _t.AgeMetres[0], _seed + 21)) + (0.35f * Noise(x / _t.AgeMetres[1], z / _t.AgeMetres[1], _seed + 22)));
        float size = (1f - _t.AgeSpread + (2f * _t.AgeSpread * age)) * (0.92f + (0.16f * U(Hash(i, j, _seed, 7))));
        // Out of the closed forest, in rows, strips and lone, trees differ more in size.
        size *= Mathf.Lerp(0.6f + (0.8f * U(Hash(i, j, _seed, 56))), 1f, SmoothStep(0.5f, 0.95f, density));
        float squash = 1f;
        if (growth == Growth.Young)
            size *= 0.25f + (0.3f * U(Hash(i, j, _seed, 53)));
        else if (growth is Growth.Stump or Growth.Slash)
        {
            species = growth == Growth.Stump && _snag >= 0 ? _snag : species;
            squash = growth == Growth.Stump ? 0.06f + (0.04f * U(Hash(i, j, _seed, 54))) : 0.12f;
            size = growth == Growth.Stump ? 0.55f : 0.5f + (0.3f * U(Hash(i, j, _seed, 55)));
            tint = growth == Growth.Stump ? new Color(0.42f, 0.37f, 0.3f) : new Color(0.55f, 0.48f, 0.38f);
        }
        return new Tree(new Vector3(x, _grid.HeightAt(x, z) - 0.2f, z), species, (int)(Hash(i, j, _seed, 6) & 7), size, squash,
            (Hash(i, j, _seed, 8) & 1) == 0, new Color(tint.R, tint.G, tint.B), growth is Growth.Stump or Growth.Slash ? "grey" : stop.Class, growth);
    }

    // The river's strip alone: on open ground a creek runs bare, so its trees end with the forest.
    private float RiverStrip(float x, float z) =>
        _t.RiparianMetres > 0f && _grid.Lines is { River: { } river } lines && lines.NearestOn(river, x, z) is { } n ? Strip(n, x, z) : 0f;

    private float Strip(GeneratedLines.Nearby n, float x, float z)
    {
        var turn = GeneratedLines.At(n.Line, n.Point.Along + 80f).Direction - GeneratedLines.At(n.Line, n.Point.Along - 80f).Direction;
        float bend = SmoothStep(0.15f, 0.6f, turn.Length());
        bool inside = (new Vector2(x, z) - n.Point.At).Dot(turn) > 0f;
        // A stretch narrows and thins into its gap along a warped line, so no break cuts square across the strip.
        float warp = (Noise(x / 40f, z / 40f, _seed + 78) - 0.5f) * 90f;
        float stretches = SmoothStep(0.2f, 0.5f, Noise((n.Point.Along + warp) / 70f, 0.5f, _seed + 74));
        // A creek's strip, which stands through a cut-over, thins but does not break.
        if (n.Line.Kind == GeneratedLines.LineKind.Creek)
            stretches = 0.6f + (0.4f * stretches);
        float reach = _t.RiparianMetres * (inside ? 1f - (0.85f * bend) : 1f + (0.5f * bend)) * (0.6f + (0.8f * Noise(n.Point.Along / 150f, 1.5f, _seed + 75)))
            * (0.3f + (0.7f * stretches));
        // The finer octaves read a lattice turned 37 degrees, so the value noise's square cells do not line up into steps.
        float u = (0.8f * x) - (0.6f * z), v = (0.6f * x) + (0.8f * z);
        float edge = n.Distance - (0.5f * n.Point.Width) + ((Noise(x / 35f, z / 35f, _seed + 69) - 0.5f) * 36f) + ((Noise(u / 12f, v / 12f, _seed + 79) - 0.5f) * 16f);
        // Thickets and thin stretches inside it, so seen from afar it reads as no hedge line.
        float clumps = 0.3f + (0.7f * SmoothStep(0.3f, 0.7f, (0.6f * Noise(x / 28f, z / 28f, _seed + 76)) + (0.4f * Noise(u / 13f, v / 13f, _seed + 81))));
        return (1f - SmoothStep(reach * 0.4f, reach, edge)) * stretches * clumps;
    }

    private Vector2 SlotAt(int i, int j) =>
        new((i + 0.04f + (0.92f * U(Hash(i, j, _seed, 1)))) * _t.Spacing, (j + 0.04f + (0.92f * U(Hash(i, j, _seed, 2)))) * _t.Spacing);

    private bool InGrid(float x, float z)
    {
        int qx = (int)MathF.Floor((x - _x0) / FieldM), qz = (int)MathF.Floor((z - _z0) / FieldM);
        return qx >= 1 && qz >= 1 && qx < _n - 2 && qz < _n - 2 && !_grid.YardAt(qx, qz);
    }

    // The natural forest before any clearing: the slopes closed, the floors open but for woodlots, fencerows and the water's strip.
    private float Open(float x, float z)
    {
        float fray = ((Noise(x / _t.FrayMetres, z / _t.FrayMetres, _seed + 60) - 0.5f) * 2f * _t.FrayDepth)
            + ((Noise(x / (_t.FrayMetres * 0.37f), z / (_t.FrayMetres * 0.37f), _seed + 61) - 0.5f) * 1.2f * _t.FrayDepth);
        float rise = Field(_over, x, z) + (Field(_slope, x, z) * _t.SlopeLift) + fray;
        float open = SmoothStep(_t.OpenBelow, _t.OpenBelow + _t.EdgeSoft, rise);
        if (open >= 1f)
            return 1f;
        // A few lone trees stand anywhere on the open floor.
        return Math.Max(Math.Max(Math.Max(open, Woodlot(_t, _seed, x, z)), Math.Max(Fencerow(x, z), RiverStrip(x, z))), Math.Max(LoneTrees, Grove(x, z, fray)));
    }

    // A hideout's grove: woods standing close round its buildings on the open floor, so it hides from above. Its quiet
    // ground holds clumps of trees and brush, fading out at its edge, none on the strip's line out to the approach.
    private float Grove(float x, float z, float fray)
    {
        float grove = 0f;
        var p = new Vector2(x, z);
        for (int k = 0; k < _grid.Camps.Count; k++)
        {
            var camp = _grid.Camps[k];
            if (camp.Strip is not { } strip || camp.Quiet is not { } quiet || !quiet.Bounds.HasPoint(p))
                continue;
            float near = camp.Distance(p);
            grove = Math.Max(grove, 1f - SmoothStep(GroveMetres, GroveMetres + 40f, near + fray));
            float edge = Math.Min(near, Math.Max(strip.Outside(p, 0f), 0f)), remote = _grid.Profile.Camps.HideoutRemote;
            float clumps = SmoothStep(0.58f, 0.72f, Noise(x / ScatterMetres, z / ScatterMetres, _seed + 94)) * (0.4f + (0.6f * Noise(x / 17f, z / 17f, _seed + 95)));
            float line = SmoothStep(20f, 50f, MathF.Abs((p - new Vector2(strip.Middle.X, strip.Middle.Z)).Cross(strip.Along)) - (0.5f * strip.Width));
            grove = Math.Max(grove, clumps * line * (1f - SmoothStep(remote - 150f, remote, edge)));
        }
        return grove;
    }

    // Rows of trees along the floor's field edges: fields in the strike's frame, each edge kept on a share. A row wanders
    // off its line, runs in clumps and stops, about a third of it empty, from one tree wide to a small thicket.
    private float Fencerow(float x, float z)
    {
        if (_t.FencerowShare <= 0f)
            return 0f;
        var p = new Vector2(x, z);
        // Farmland draws its rows along its hedges, and the lattice's none.
        int quad = Quad(x, z);
        if (_hedges.TryGetValue(quad, out var hedges))
            return HedgeRows(hedges, p);
        if (_grid.PlotsOn(quad % _grid.Quads, quad / _grid.Quads) != null)
            return 0f;
        float u = p.Dot(_along) + ((Noise(x / 230f, z / 230f, _seed + 64) - 0.5f) * 40f), v = p.Dot(_across) + ((Noise(x / 190f, z / 190f, _seed + 65) - 0.5f) * 30f);
        float fu = u / _t.FencerowAlong, fv = v / _t.FencerowAcross;
        int iu = (int)MathF.Round(fu), iv = (int)MathF.Round(fv);
        float best = 0f;
        if (U(Hash(iu, (int)MathF.Floor(fv), _seed, 66)) < _t.FencerowShare)
            best = Row(((fu - iu) * _t.FencerowAlong) + Wander(v, iu, 70), v, iu);
        if (U(Hash((int)MathF.Floor(fu), iv, _seed, 67)) < _t.FencerowShare)
            best = Math.Max(best, Row(((fv - iv) * _t.FencerowAcross) + Wander(u, iv, 71), u, iv));
        return best;
    }

    // Rows along the farm hedges, on each hedge's line with a little wander, as the lattice's rows fray. The fields either
    // side clear what strays off the hedge (Clear).
    private float HedgeRows(GeneratedFarms.Plot[] hedges, Vector2 p)
    {
        float best = 0f;
        foreach (var hedge in hedges)
        {
            var q = p - hedge.Middle;
            float along = q.Dot(hedge.Rows), half = 0.5f * (hedge.Corners[0] - hedge.Corners[2]).Length();
            if (MathF.Abs(along) > half + 4f)
                continue;
            int row = (int)(Hash((int)MathF.Floor(hedge.Middle.X), (int)MathF.Floor(hedge.Middle.Y), _seed, 86) & 0xFFFF);
            best = Math.Max(best, Row(hedge.Rows.Cross(q) + (0.1f * Wander(along, row, 87)), along, row));
        }
        return best;
    }

    // The mesh quad (qz * quads + qx) a world point lies on, as the farm plots are indexed.
    private int Quad(float x, float z) =>
        ((int)MathF.Floor((z - _grid.Centre.Y + _grid.HalfExtent) / GeneratedWorld.MeshMetres) * _grid.Quads) + (int)MathF.Floor((x - _grid.Centre.X + _grid.HalfExtent) / GeneratedWorld.MeshMetres);

    // A row's own drift across its line, metres, along its length.
    private float Wander(float along, int row, uint salt) => (Noise(along / 120f, row * 7.3f, _seed + salt) - 0.5f) * 26f;

    // One row's cover at an offset across it: its width, gaps and clumps all vary along it.
    private float Row(float across, float along, int row)
    {
        float width = _t.FencerowWidth * (0.3f + (1.4f * Noise(along / 90f, row * 5.7f, _seed + 72)));
        float gaps = SmoothStep(0.36f, 0.46f, Noise(along / 60f, row * 3.1f, _seed + 68));
        float clumps = 0.5f + (0.5f * Noise(along / 22f, row * 2.3f, _seed + 73));
        return (1f - SmoothStep(width * 0.4f, width, MathF.Abs(across))) * gaps * clumps;
    }

    // Whether `p` lies within a fill's skirt, as wide as GeneratedTrack draws it there, and SkirtMargin past its foot.
    // A fill is where the formation stands a metre or more over the ground at the skirt's unstretched reach.
    // Over a viaduct only the end cones carry a skirt.
    private bool OnFillSkirt(GeneratedRail rail, GeneratedLines.Nearby r, Vector2 p)
    {
        float along = r.Point.Along;
        for (int k = 0; k < rail.Viaducts.Count; k++)
        {
            var s = rail.Viaducts[k];
            if (along > s.From + SetPieceKit.AbutmentBack && along < s.To - SetPieceKit.AbutmentBack)
                return false;
        }
        var across = new Vector2(-r.Point.Direction.Y, r.Point.Direction.X);
        var side = (p - r.Point.At).Dot(across) < 0f ? -across : across;
        var edge = r.Point.At + (side * (rail.HalfWidth + GeneratedRail.Skirt));
        return _grid.HeightAt(edge.X, edge.Y) < r.Point.Water - 1f && r.Distance < rail.SkirtReach(_grid.HeightAt, r.Point.At, r.Point.Water, side) + SkirtMargin;
    }

    // 1 where trees may stand, 0 where nothing may, easing over a frayed margin round the soft clearings.
    private float Clear(float x, float z)
    {
        if (_grid.WaterAt(x, z) || Built(x, z))
            return 0f;
        float clear = Shore(x, z);
        if (clear <= 0f)
            return 0f;
        if (_grid.Lines is { } lines)
        {
            // The bank's clearance wanders by noise, up to the water's width and at most 20 m. A drawn bed leaves no straight
            // wall of trunks, and a narrow stream keeps its trees at its banks.
            if (lines.OnBed(x, z) || (lines.NearestBank(x, z) is { } bank && bank.Distance < (0.5f * bank.Point.Width) + _t.BankClear + (Math.Min(20f, bank.Point.Width) * Noise(x / 23f, z / 23f, _seed + 92))))
                return 0f;
            if (lines.Rail is { } rail)
            {
                if (rail.Nearest(x, z, rail.HalfWidth + Math.Max(_t.RailClear, (GeneratedRail.Skirt * GeneratedRail.SkirtStretch) + SkirtMargin)) is { } r
                    && !InTunnel(rail, r.Point.Along) && (r.Distance < rail.HalfWidth + _t.RailClear || OnFillSkirt(rail, r, new Vector2(x, z))))
                    return 0f;
                var p = new Vector2(x, z);
                float fray = (Noise(x / 40f, z / 40f, _seed + 70) - 0.5f) * 2f * _t.FrayDepth;
                for (int k = 0; k < rail.Sidings.Count; k++)
                {
                    var s = rail.Sidings[k];
                    var half = new Vector2(MathF.Cos(Mathf.DegToRad(s.Heading)), MathF.Sin(Mathf.DegToRad(s.Heading))) * (0.5f * s.Length);
                    var mid = new Vector2(s.Middle.X, s.Middle.Z);
                    clear = Math.Min(clear, SmoothStep(_t.SidingClear, _t.SidingClear + 40f, Segment(p, mid - half, mid + half) + fray));
                }
                for (int k = 0; k < rail.Viaducts.Count; k++)
                {
                    var s = rail.Viaducts[k];
                    clear = Math.Min(clear, SmoothStep(_t.SpanClear, _t.SpanClear + 20f, Segment(p, new Vector2(s.Start.X, s.Start.Z), new Vector2(s.End.X, s.End.Z)) + fray));
                }
                for (int k = 0; k < rail.Tunnels.Count; k++)
                {
                    var s = rail.Tunnels[k];
                    clear = Math.Min(clear, SmoothStep(_t.SpanClear, _t.SpanClear + 20f, (p - new Vector2(s.Start.X, s.Start.Z)).Length() + fray));
                    clear = Math.Min(clear, SmoothStep(_t.SpanClear, _t.SpanClear + 20f, (p - new Vector2(s.End.X, s.End.Z)).Length() + fray));
                }
            }
        }
        for (int k = 0; k < _grid.Pads.Count; k++)
        {
            var pad = _grid.Pads[k];
            clear = Math.Min(clear, SmoothStep((1.15f * pad.Radius) + _t.PadClear, (1.15f * pad.Radius) + _t.PadClear + 20f, new Vector2(pad.Position.X - x, pad.Position.Z - z).Length()));
        }
        for (int k = 0; k < _grid.Landmarks.Count; k++)
        {
            var cone = _grid.Landmarks[k];
            if (cone.PadRadius > 0f)
                clear = Math.Min(clear, SmoothStep(cone.PadRadius + _t.PadClear, cone.PadRadius + _t.PadClear + 20f, new Vector2(cone.Position.X - x, cone.Position.Z - z).Length()));
        }
        for (int k = 0; k < _grid.Blocks.Count; k++)
        {
            var box = _grid.Blocks[k];
            // The dam's hills are wooded; only its wall and the works below it stand clear.
            if (_grid.SetPieces.FirstOrDefault(s => s.Kind == SetPieceKind.Dam && s.Box == box) is { } dam)
            {
                if (box.HasPoint(new Vector2(x, z)))
                    clear = Math.Min(clear, SmoothStep(DamClear, DamClear + 40f, GeneratedSetPieces.DamDistance(dam, _grid.Profile.SetPieces, new Vector2(x, z))));
                continue;
            }
            float dx = Math.Max(Math.Max(box.Position.X - x, x - box.End.X), 0f), dz = Math.Max(Math.Max(box.Position.Y - z, z - box.End.Y), 0f);
            clear = Math.Min(clear, SmoothStep(_t.PinClear, _t.PinClear + 30f, MathF.Sqrt((dx * dx) + (dz * dz))));
        }
        for (int k = 0; k < _grid.CoalTowns.Count; k++)
        {
            var town = _grid.CoalTowns[k];
            if (town.Bounds.HasPoint(new Vector2(x, z)))
            {
                float fray = (Noise(x / 40f, z / 40f, _seed + 77) - 0.5f) * 2f * _t.FrayDepth;
                clear = Math.Min(clear, SmoothStep(town.Clear, town.Clear + 30f, town.Distance(new Vector2(x, z)) + fray));
            }
        }
        // A settlement clears its whole ground, a fly-through barn's approach with it. The fray only widens the clearing.
        for (int k = 0; k < _grid.Settlements.Count; k++)
        {
            var place = _grid.Settlements[k];
            if (place.Bounds.Grow(YardClear + 40f).HasPoint(new Vector2(x, z)))
            {
                float fray = MathF.Abs(Noise(x / 30f, z / 30f, _seed + 97) - 0.5f) * 30f;
                clear = Math.Min(clear, SmoothStep(YardClear, YardClear + 25f, place.Distance(new Vector2(x, z)) - fray));
            }
        }
        if (_models.TryGetValue(((int)MathF.Floor(x / FieldM), (int)MathF.Floor(z / FieldM)), out var models))
        {
            foreach (var (at, radius) in models)
                clear = Math.Min(clear, SmoothStep(radius + ModelClear, radius + (2f * ModelClear), at.DistanceTo(new Vector2(x, z))));
        }
        // A camp clears its own margin round its buildings, frayed; a landing strip its ends' overruns too.
        for (int k = 0; k < _grid.Camps.Count; k++)
        {
            var camp = _grid.Camps[k];
            if (camp.Reach.HasPoint(new Vector2(x, z)))
            {
                // The fray only widens a clearing, so no trunk stands in a building or on the strip.
                float fray = MathF.Abs(Noise(x / 30f, z / 30f, _seed + 89) - 0.5f) * 2f * _t.FrayDepth;
                clear = Math.Min(clear, SmoothStep(camp.Clear, camp.Clear + 12f, camp.Distance(new Vector2(x, z)) - (fray * camp.Clear / (camp.Clear + 10f))));
                if (camp.Strip is { } strip)
                {
                    clear = Math.Min(clear, SmoothStep(StripEdge, StripEdge + 25f, strip.Outside(new Vector2(x, z), camp.Overrun) - fray));

                    // The parking ground and its way onto the strip stay open, so planes taxi out.
                    clear = Math.Min(clear, SmoothStep(ParkClear, ParkClear + 15f, new Vector2(strip.Parking.X - x, strip.Parking.Z - z).Length() - fray));
                }
            }
        }
        // No tree in a field, a lane or a yard, a hedge aside; a farmstead's yard clears with a frayed margin.
        if (_grid.Farms.Count > 0)
        {
            if (InField(x, z))
                return 0f;
            if (_yards.TryGetValue(Quad(x, z), out var yards))
            {
                float fray = (Noise(x / 30f, z / 30f, _seed + 88) - 0.5f) * 20f;
                foreach (var yard in yards)
                    clear = Math.Min(clear, SmoothStep(YardClear, YardClear + 25f, Math.Max(0f, -yard.Depth(x, z)) + fray));
            }
        }
        if (clear <= 0f)
            return 0f;
        // Rock ground is whole 64 m quads: its edge is wobbled by noise, and trees thin across a margin of it. A rock face
        // keeps them off the rock it draws, its ledges' benches left to them.
        var (wx, wz) = _grid.Face == null ? Wobble(x, z) : (x, z);
        if (_grid.Face?.RockAt(x, z) ?? _grid.RockAt(wx, wz))
            return 0f;
        if (_grid.Face is { } face && face.RockWithin(x, z, face.Tune.TalusMetres))
        {
            // A bench holds a few trees, never a stand, and the upper talus is open scree.
            clear *= face.Outer(x, z) >= 0f ? BenchKeep : Math.Clamp(2f * (1f - face.TalusShare(x, z)), 0f, 1f);
        }
        return clear * Mathf.Lerp(1f, _t.RockKeep, SmoothStep(0f, 0.75f, RockMargin(x, z)));
    }

    // Whether a farm plot other than a hedge holds the point. A loop, not Any: a capturing lambda allocates on every call.
    private bool InField(float x, float z)
    {
        int quad = Quad(x, z);
        foreach (var plot in _grid.PlotsOn(quad % _grid.Quads, quad / _grid.Quads) ?? Array.Empty<GeneratedFarms.Plot>())
        {
            if (plot.Crop != GeneratedFarms.Crop.Hedge && plot.Holds(x, z))
                return true;
        }
        return false;
    }

    // Ground the survey grid's fields and tracks or a dry wash's bed hold, which has no soft edge.
    private bool Built(float x, float z) => _grid.Taken.Survey.Holds(new Vector2(x, z), 0f) || _grid.Bed(x, z) > 0f;

    // 0 on the beach, easing to 1 over the ground above it, so the forest's edge follows a contour and not the beach's quads.
    private float Shore(float x, float z)
    {
        float over = _grid.HeightAt(x, z) - _grid.Profile.BeachTop;
        return over >= 2f * BeachFade ? 1f : SmoothStep(0f, BeachFade, over - (BeachFade * Noise(x / 40f, z / 40f, _seed + 98)));
    }

    private (float X, float Z) Wobble(float x, float z) =>
        (x + (2f * _t.RockWobble * (Noise(x / 40f, z / 40f, _seed + 41) - 0.5f)), z + (2f * _t.RockWobble * (Noise(x / 40f, z / 40f, _seed + 42) - 0.5f)));

    // How far into the margin round rock ground a point lies, 0 to 1. It is the share of eight points round it on rock,
    // at a radius the noise varies. A share, not a yes, so the thinning and the canopy surface fade with no quad edge.
    private float RockMargin(float x, float z)
    {
        var face = _grid.Face;
        var (wx, wz) = face != null ? (x, z) : Wobble(x, z);
        float m = _t.RockMargin * (0.4f + (1.2f * Noise(x / 70f, z / 70f, _seed + 43)));
        // A face's own outline is frayed already, so it is read unwobbled, and only where a rock quad is near.
        if (face != null && !face.RockWithin(x, z, m))
            return 0f;
        int hits = 0;
        for (int k = 0; k < 8; k++)
        {
            float a = k * MathF.PI / 4f, px = wx + (m * MathF.Cos(a)), pz = wz + (m * MathF.Sin(a));
            hits += (face != null ? face.Outer(px, pz) >= 0f : _grid.RockAt(px, pz)) ? 1 : 0;
        }
        return hits / 8f;
    }
    // Blowdowns: about a share of the blocks hold one ragged clearing 12 to 34 m across.
    private bool InGap(float x, float z)
    {
        float block = _t.GapBlock;
        int bx = (int)MathF.Floor(x / block), bz = (int)MathF.Floor(z / block);
        for (int k = 0; k < 9; k++)
        {
            int cx = bx + (k % 3) - 1, cz = bz + (k / 3) - 1;
            if (U(Hash(cx, cz, _seed, 30)) > _t.GapShare)
                continue;
            float gx = (cx + U(Hash(cx, cz, _seed, 31))) * block, gz = (cz + U(Hash(cx, cz, _seed, 32))) * block;
            float r = (6f + (11f * U(Hash(cx, cz, _seed, 33)))) * (0.75f + (0.5f * Noise(x / 9f, z / 9f, _seed + 34)));
            if (((x - gx) * (x - gx)) + ((z - gz) * (z - gz)) < r * r)
                return true;
        }
        return false;
    }

    // How deep inside a cut-over a point is: 0 outside its ragged edge, 1 a fifth of its radius in.
    private float Depth(CutOver c, float x, float z)
    {
        var d = new Vector2(x, z) - c.Centre;
        var a = new Vector2(MathF.Cos(Mathf.DegToRad(c.Heading)), MathF.Sin(Mathf.DegToRad(c.Heading)));
        float u = d.Dot(a) / c.Radii.X, v = d.Dot(new Vector2(-a.Y, a.X)) / c.Radii.Y;
        float r = MathF.Sqrt((u * u) + (v * v));
        if (r > 1f + _t.CutRag)
            return 0f;
        float rag = (Noise(x / 60f, z / 60f, _seed + 80 + (uint)c.Index) - 0.5f) * 2f * _t.CutRag;
        return SmoothStep(1f + rag, 0.8f + rag, r);
    }

    // The cut-overs: on gentle flanks near a siding or a creek, apart from each other and the lines, by the seed's draw.
    private void PlanCuts()
    {
        int want = _t.CutsMin + (int)(Hash(_grid.Seed, 1, 0, 81) * (_t.CutsMax - _t.CutsMin + 1));
        if (want <= 0 || _grid.Lines is not { } lines)
            return;
        var sites = new List<(float Score, Vector2 At)>();
        float margin = _grid.BorderMetres + 1000f;
        for (float z = _z0 + margin; z < _z0 + (2f * _grid.HalfExtent) - margin; z += 192f)
        {
            for (float x = _x0 + margin; x < _x0 + (2f * _grid.HalfExtent) - margin; x += 192f)
            {
                float slope = Field(_slope, x, z), over = Field(_over, x, z);
                if (slope < _t.CutSlopeMin || slope > _t.CutSlopeMax || over < _t.OpenBelow + _t.EdgeSoft || lines.Nearest(x, z, lines.Reach) != null)
                    continue;
                var p = new Vector2(x, z);
                bool siding = lines.Rail?.Sidings.Any(s => (new Vector2(s.Middle.X, s.Middle.Z) - p).Length() < _t.CutNear) ?? false;
                bool creek = !siding && lines.Nearest(x, z, _t.CutNear * 0.5f) is { Line.Kind: GeneratedLines.LineKind.Creek };
                if ((siding || creek) && !lines.Near(x, z, 150f))
                    sites.Add((U(Hash((int)x, (int)z, _seed, 82)), p));
            }
        }
        foreach (var (_, at) in sites.OrderBy(s => s.Score))
        {
            if (_cuts.Count >= want)
                break;
            float rx = 0.5f * (_t.CutMin + (U(Hash((int)at.X, (int)at.Y, _seed, 83)) * (_t.CutMax - _t.CutMin)));
            float rz = rx * (0.55f + (0.35f * U(Hash((int)at.X, (int)at.Y, _seed, 84))));
            if (_cuts.Any(c => (c.Centre - at).Length() < c.Radii.X + rx + 300f) || _grid.Pads.Any(p => new Vector2(p.Position.X, p.Position.Z).DistanceTo(at) < rx + p.Radius + 200f) || Holds(at, rx))
                continue;
            float heading = Mathf.RadToDeg(_grid.ParallelRidges != null ? MathF.Atan2(_along.Y, _along.X) : Contour(at)) + ((U(Hash((int)at.X, (int)at.Y, _seed, 85)) - 0.5f) * 40f);
            _cuts.Add(new CutOver(_cuts.Count, at, new Vector2(rx, rz), heading));
        }
    }

    // Whether a settlement, a field, a track, a wash or the beach lies within a cut-over's reach.
    private bool Holds(Vector2 at, float radius)
    {
        float reach = radius * (1f + _t.CutRag);
        if (_grid.Settlements.Any(s => s.Distance(at) < reach))
            return true;
        // A track is 9 m wide, so a wider step would pass over one.
        for (float z = -reach; z <= reach; z += 8f)
        {
            for (float x = -reach; x <= reach; x += 8f)
            {
                if ((x * x) + (z * z) <= reach * reach && (Built(at.X + x, at.Y + z) || Shore(at.X + x, at.Y + z) < 1f))
                    return true;
            }
        }
        return false;
    }

    // The way along the slope at a point, in radians: a cut-over's length where no ridges give the strike.
    private float Contour(Vector2 at)
    {
        const float Step = 128f;
        float dx = _grid.HeightAt(at.X + Step, at.Y) - _grid.HeightAt(at.X - Step, at.Y), dz = _grid.HeightAt(at.X, at.Y + Step) - _grid.HeightAt(at.X, at.Y - Step);
        return MathF.Atan2(dx, -dz);
    }

    private void Models()
    {
        // A feature clears its own models' ground, and a tunnel's lie under the forest.
        foreach (var o in _grid.Objects.Take(_grid.TileObjects))
        {
            var at = new Vector2(o.Position.X, o.Position.Z);
            float reach = o.Radius + (2f * ModelClear);
            for (int b = (int)MathF.Floor((at.Y - reach) / FieldM); b <= (int)MathF.Floor((at.Y + reach) / FieldM); b++)
            {
                for (int a = (int)MathF.Floor((at.X - reach) / FieldM); a <= (int)MathF.Floor((at.X + reach) / FieldM); a++)
                    (_models.TryGetValue((a, b), out var on) ? on : _models[(a, b)] = new()).Add((at, o.Radius));
            }
        }
    }

    // The 64 m fields: slope position (height less its 576 m box mean), aspect (+1 north), height over the valley floor and slope.
    // The floor is the lowest ground in the profile's floor window.
    private void Fields()
    {
        _n = _grid.Quads + 1;
        _x0 = _grid.Centre.X - _grid.HalfExtent;
        _z0 = _grid.Centre.Y - _grid.HalfExtent;
        int n = _n;
        var h = new float[n * n];
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
                h[(z * n) + x] = _grid.HeightAt(_x0 + (x * FieldM), _z0 + (z * FieldM));
        }
        var mean = Box(h, n, 4, (a, b) => a + b, 0f, true);
        var low = Box(h, n, Math.Max(1, (int)(_t.FloorWindow / FieldM)), Math.Min, float.MaxValue, false);
        _tpi = new float[n * n];
        _aspect = new float[n * n];
        _over = new float[n * n];
        _slope = new float[n * n];
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int at = (z * n) + x;
                _tpi[at] = h[at] - mean[at];
                _over[at] = h[at] - low[at];
                float dz = h[(Math.Min(z + 1, n - 1) * n) + x] - h[(Math.Max(z - 1, 0) * n) + x];
                float dx = h[(z * n) + Math.Min(x + 1, n - 1)] - h[(z * n) + Math.Max(x - 1, 0)];
                // North is -z; a slope facing north falls toward -z, so its height rises with z.
                _aspect[at] = Math.Clamp(dz / (2f * FieldM) / 0.25f, -1f, 1f);
                _slope[at] = MathF.Sqrt((dx * dx) + (dz * dz)) / (2f * FieldM);
            }
        }
        var abs = _tpi.Select(Math.Abs).OrderBy(v => v).ToArray();
        _relief = Math.Max(abs[(int)(abs.Length * 0.9f)], 8f);
    }

    private float Field(float[] f, float x, float z)
    {
        float u = (x - _x0) / FieldM, v = (z - _z0) / FieldM;
        int a = Math.Clamp((int)u, 0, _n - 2), b = Math.Clamp((int)v, 0, _n - 2);
        float fu = Math.Clamp(u - a, 0f, 1f), fv = Math.Clamp(v - b, 0f, 1f);
        float top = Mathf.Lerp(f[(b * _n) + a], f[(b * _n) + a + 1], fu), bottom = Mathf.Lerp(f[((b + 1) * _n) + a], f[((b + 1) * _n) + a + 1], fu);
        return Mathf.Lerp(top, bottom, fv);
    }

    // Scales each colour class's odds (and the snags' weight) until a survey of the forested ground meets palette.json's shares.
    // It surveys round the middle crest, or without ridges round the best covered of points 1 km apart, the middlemost of equals.
    private void Calibrate()
    {
        var at = _grid.RidgeLines.Count > 0 && _grid.RidgeLines[0].Crest.Count > 0
            ? _grid.RidgeLines.SelectMany(r => r.Crest).MinBy(p => new Vector2(p.X, p.Z).DistanceTo(_grid.Centre))
            : Thickest();
        for (int pass = 0; pass < 4; pass++)
        {
            var (perHa, _, shares) = Survey(at.X, at.Z, 2000f);
            // With no tree to read, every gain would rise to its most and a world of snags would follow.
            if (perHa <= 0f)
                return;
            foreach (var (cls, target) in ClassTargets)
                _classGain[cls] = _classGain.GetValueOrDefault(cls, 1f) * Math.Clamp(target / Math.Max(shares.GetValueOrDefault(cls), 1e-3f), 0.25f, 4f);
        }
    }

    private Vector3 Thickest()
    {
        int reach = (int)((_grid.HalfExtent - 1000f) / 1024f);
        var points = Enumerable.Range(0, ((2 * reach) + 1) * ((2 * reach) + 1))
            .Select(k => new Vector2(((k % ((2 * reach) + 1)) - reach) * 1024f, ((k / ((2 * reach) + 1)) - reach) * 1024f)).OrderBy(p => p.LengthSquared()).ToArray();
        var cover = new float[points.Length];
        System.Threading.Tasks.Parallel.For(0, points.Length, k =>
        {
            for (int j = 0; j < 64; j++)
                cover[k] += DensityAt(_grid.Centre.X + points[k].X + (((j % 8) - 3.5f) * 250f), _grid.Centre.Y + points[k].Y + (((j / 8) - 3.5f) * 250f));
        });
        var at = points[Array.IndexOf(cover, cover.Max())];
        return new Vector3(_grid.Centre.X + at.X, 0f, _grid.Centre.Y + at.Y);
    }

    /// <summary>One palette stop: sRGB colour, weight and crown class.</summary>
    public readonly record struct Tint(Color Colour, float Weight, string Class);

    /// <summary>One slot's holding: its foot, species, variant, size against its middle model and growth. Squash flattens
    /// a stump or slash; mirror, tint and class pick its look.</summary>
    public readonly record struct Tree(Vector3 At, int Species, int Variant, float Size, float Squash, bool Mirror, Color Tint, string Class, Growth Growth);

    /// <summary>A cut-over patch: its middle, its radii along and across its heading (degrees from +x toward +z).</summary>
    public readonly record struct CutOver(int Index, Vector2 Centre, Vector2 Radii, float Heading);

    /// <summary>One 3D Scenery word's draw bands in metres. Hero and Mid fade from x to y, zero for none. Stand and Crest
    /// reach the stand-ins, Thin and Keep thin them, Surface reaches the 8 m and 16 m levels, and Sheet starts the sheet.
    /// Dither is the share of the hero and middle bands one tree fades over.</summary>
    public readonly record struct Bands(Vector2 Hero, Vector2 Mid, float Stand, float Crest, float Thin, float Keep, Vector2 Surface, float Sheet, Vector2 Dither);

    /// <summary>A species: palette share, tints, and the model names of each tier, with each middle model's crown width and
    /// height (palette.json's <c>width_m</c>, <c>height_m</c>).</summary>
    public sealed record Kind(string Name, float Share, Tint[] Tints, string[] Hero, string[] Mid, string Far, Vector2[] MidSize);
}
