using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.City;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Trees at a generated world's farmsteads and on its survey grid (counts: <see cref="BiomeProfile.TreeTune"/>). Shelterbelts of parallel rows
/// stand along some section lines and north and west of some farmsteads, low trees outside taller ones. A cluster
/// stands by each farmstead's house, dead at derelict farms and pirate bases. Never solid, as a chapter's tree cards are
/// not, and placed on the first <see cref="Follow"/>, outside the deterministic world. Rich on draws the model inside the
/// 3D Scenery band, its stand-in past it; Rich off draws the stand-in everywhere, as a chapter its card.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedTrees.cs.
/// </summary>
public sealed class GeneratedTrees
{
    /// <summary>TUNE. The far stand-ins' cells: they reach several kilometres, so a cell holds a few sections.</summary>
    public const float FarCellM = 2048f;

    private const float Q = GeneratedWorld.MeshMetres;

    // Metres a belt keeps off a place's whole ground and off a camp's or farm's plots.
    private const float PlaceKeep = 10f;

    // The forest cover past which no belt stands: it would be lost among the forest's own trees.
    private const float ForestShare = 0.5f;

    // TUNE. The trees' authored fade in metres, stretched by the clutter fade scale. A belt still reads from a few
    // kilometres up.
    private static readonly Vector2 FadeMin = new(4000f, 5000f), FadeMax = new(4500f, 5500f);

    private readonly GeneratedWorld.Grid _grid;
    private readonly List<(Look Look, MultiMeshInstance3D Node, bool Far, float Radius)> _nodes = new();
    private Look?[] _looks = Array.Empty<Look?>();
    private bool _built;

    private GeneratedTrees(GeneratedWorld.Grid grid)
    {
        _grid = grid;
        Root.AddChild(NearRoot);
        Root.AddChild(FarRoot);
    }

    /// <summary>The roles a tree stands in, each drawn by the model <see cref="BiomeProfile.TreeTune"/> names for it.</summary>
    public enum Species
    {
        /// <summary>A belt's middle rows and a living farmstead's yard.</summary>
        Middle,

        /// <summary>A belt's outermost rows.</summary>
        Outer,

        /// <summary>A derelict yard's leafless tree.</summary>
        Dead,
    }

    /// <summary>The node every tree cell stands under.</summary>
    public Node3D Root { get; } = new() { Name = "generated_trees" };

    /// <summary>The near models' cells, shown while Rich is on.</summary>
    public Node3D NearRoot { get; } = new() { Name = "near" };

    /// <summary>The far stand-ins' cells.</summary>
    public Node3D FarRoot { get; } = new() { Name = "far" };

    /// <summary>Every tree placed, empty until the first <see cref="Follow"/>.</summary>
    public IReadOnlyList<Tree> Trees { get; private set; } = Array.Empty<Tree>();

    /// <summary>The trees over a generated world whose profile stands any, else null.</summary>
    public static GeneratedTrees? Create(GameZ gamez) =>
        gamez.Generated() is { } grid && Stands(grid.Profile.Trees) ? new GeneratedTrees(grid) : null;

    /// <summary>Places and builds the trees the first time, then shows the near models exactly while Rich is on. The
    /// materials take the standing 3D Scenery band, none with Rich off, so the stand-in draws at every distance.</summary>
    public void Follow()
    {
        if (!_built)
            Build();
        bool rich = VegetationQualitySetting.RichOn;
        NearRoot.Visible = rich;
        foreach (var look in _looks.OfType<Look>())
        {
            look.Near.SetShaderParameter(VegetationModels.BandParam, rich ? VegetationModels.Band : Vector2.Zero);
            look.Far.SetShaderParameter(VegetationModels.BandParam, rich ? VegetationModels.Band : Vector2.Zero);
        }
        float band = VegetationModels.Band.Y, scaleSq = EffectsLevel.RegisteredScaleSq;
        foreach (var (_, node, far, radius) in _nodes)
        {
            float faded = EffectsLevel.RangeEnd(true, false, FadeMax.Y * FadeMax.Y, radius, scaleSq);
            faded = faded > 0f ? faded : FadeMax.Y + radius;
            node.VisibilityRangeEnd = far ? faded : MathF.Min(faded, band + radius);
        }
    }

    /// <summary>Every tree on <paramref name="g"/>, on a seeded stream of its own. The section-line belts come first, then
    /// each farmstead's windbreak and yard trees.</summary>
    internal static List<Tree> Place(GeneratedWorld.Grid g)
    {
        var t = g.Profile.Trees;
        var trees = new List<Tree>();
        if (!Stands(t))
            return trees;
        var rng = new Random(unchecked((g.Seed * 7919) + 53));
        int n = g.Quads, border = (int)MathF.Round(g.BorderMetres / Q);
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        int[] Sections(IReadOnlyList<(int Edge, int Level)> lines) =>
            lines.Where(l => l.Level == 2 && l.Edge > border && l.Edge < n - border).Select(l => l.Edge).ToArray();
        var xs = Sections(g.SurveyX);
        var zs = Sections(g.SurveyZ);
        var claims = g.Taken.Places.Select(k => k.Bounds.Grow(PlaceKeep)).ToList();

        // Section-line belts, one draw per mile of line between crossings, on a seeded side.
        foreach (var (lines, across, alongX) in new[] { (xs, zs, false), (zs, xs, true) })
        {
            var ends = new List<int> { border };
            ends.AddRange(across);
            ends.Add(n - border);
            foreach (int line in lines)
            {
                for (int k = 0; k + 1 < ends.Count; k++)
                {
                    if (rng.NextDouble() >= t.BeltShare)
                        continue;
                    float side = rng.Next(2) == 0 ? 1f : -1f;
                    var (a, b) = alongX
                        ? (low + (new Vector2(ends[k], line) * Q), low + (new Vector2(ends[k + 1], line) * Q))
                        : (low + (new Vector2(line, ends[k]) * Q), low + (new Vector2(line, ends[k + 1]) * Q));
                    var outward = alongX ? new Vector2(0f, side) : new Vector2(side, 0f);
                    Belt(g, t, a, b, outward, rng.Next(t.RowsMin, Math.Max(t.RowsMin, t.RowsMax) + 1), rng, claims, trees);
                }
            }
        }

        // A farmstead's windbreak stands on its yard's sides that face north (-z) and west (-x), never on its track's side.
        // Like a survey farm's, a valley farm's may stand on its own fields. Its yard trees stand about the house, dead at a
        // derelict farm or a pirate base.
        foreach (var farm in g.Farmsteads)
        {
            var (low0, high) = (farm.Area.Position, farm.Area.End);
            if (farm.Living && rng.NextDouble() < t.FarmBeltShare)
            {
                var others = claims.Where(c => c != farm.Area.Grow(PlaceKeep)).ToList();
                var own = farm.Plots.Count > 0 ? farm.Plots.Where(p => p.Crop != GeneratedFarms.Crop.Lane).ToList() : null;
                foreach (var side in new[] { new Vector2(0f, -1f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 0f) })
                {
                    var outward = farm.Frame.BasisXform(side);
                    if (side == farm.Front || outward.X + outward.Y > -1e-3f)
                        continue;
                    // The side's line, 24 m past the yard at either end.
                    var (a, b) = side.Y != 0f ? (new Vector2(low0.X - 24f, side.Y < 0f ? low0.Y : high.Y), new Vector2(high.X + 24f, side.Y < 0f ? low0.Y : high.Y))
                        : (new Vector2(side.X < 0f ? low0.X : high.X, low0.Y - 24f), new Vector2(side.X < 0f ? low0.X : high.X, high.Y + 24f));
                    Belt(g, t, farm.Frame * a, farm.Frame * b, outward, t.RowsMin, rng, others, trees, 6f, own);
                }
            }
            YardTrees(g, t, farm, rng, trees);
        }
        return trees;
    }

    /// <summary>The tree each of <see cref="Species"/> draws, in its order; null for a role the profile leaves out.</summary>
    internal static BiomeProfile.TreeLook?[] Named(BiomeProfile.TreeTune t) => new[] { t.MiddleTree, t.OuterTree, t.DeadTree };

    /// <summary>Whether a profile's tree tune stands any tree.</summary>
    internal static bool Stands(BiomeProfile.TreeTune t) =>
        (t.BeltShare > 0 && t.RowsMax > 0) || (t.FarmBeltShare > 0 && t.RowsMin > 0) || t.YardTreesMax > 0 || t.DeadMax > 0;

    /// <summary>Whether a tree may stand at <paramref name="p"/>: inside the border strip, on a clear quad that is no yard.
    /// Beside a valley farm (<paramref name="own"/>, its plots) the ground is clear as its fields' is, off water, rock and pads.
    /// The quad is no steeper than the tune's slope, off every claim, plot and line's bed. No track is nearer
    /// than its clearance, and no closed forest stands there.</summary>
    internal static bool Clear(GeneratedWorld.Grid g, BiomeProfile.TreeTune t, Vector2 p, IReadOnlyList<Rect2> claims, IReadOnlyList<GeneratedFarms.Plot>? own = null)
    {
        int border = (int)MathF.Round(g.BorderMetres / Q);
        int qx = (int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / Q), qz = (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / Q);
        return qx >= border && qz >= border && qx < g.Quads - border && qz < g.Quads - border && (own == null ? g.SettleClear(qx, qz) : Dry(g, p)) && !g.YardAt(qx, qz)
            && g.QuadSlope(qx, qz) <= t.MaxSlope && !claims.Any(c => c.HasPoint(p)) && !GeneratedSettlements.TrackNear(g, p, t.TrackClear)
            && !(g.Lines?.OnBed(p.X, p.Y) ?? false) && !g.Taken.OnPlot(p, PlaceKeep, own)
            && !(ForestCover.Of(g)?.DensityAt(p.X, p.Y) > ForestShare);
    }

    private static bool Dry(GeneratedWorld.Grid g, Vector2 p) => !g.WaterAt(p.X, p.Y) && !g.PadAt(p.X, p.Y) && !(g.Face?.RockAt(p.X, p.Y) ?? g.RockAt(p.X, p.Y));

    // Rows parallel to a to b, stepping out along outward from the tune's offset (or offset). The middle rows are tall,
    // the next ones lower, the outermost the outer role's. Planted rows, never ruled lines: the belt bends gently,
    // spacing and size vary. Trees go missing alone, in runs along a row and in gaps across the belt.
    private static void Belt(GeneratedWorld.Grid g, BiomeProfile.TreeTune t, Vector2 a, Vector2 b, Vector2 outward, int rows, Random rng,
        IReadOnlyList<Rect2> claims, List<Tree> trees, float? offset = null, IReadOnlyList<GeneratedFarms.Plot>? own = null)
    {
        // A belt's own stream, so retuning its noise moves no other belt.
        rng = new Random(rng.Next());
        float length = a.DistanceTo(b), mid = (rows - 1) / 2f;
        var dir = (b - a) / length;
        // TUNE. The bend's amplitude and wavelength in metres, and the gaps where a stretch of the whole belt died.
        float bend = Lerp(rng, 1f, 2.5f), wave = Mathf.Tau / Lerp(rng, 80f, 200f), phase = Lerp(rng, 0f, Mathf.Tau);
        var gaps = new List<(float From, float To)>();
        for (float s = Lerp(rng, 40f, 300f); s < length; s += Lerp(rng, 150f, 450f))
            gaps.Add((s, s + Lerp(rng, 8f, 25f)));
        for (int r = 0; r < rows; r++)
        {
            float d = MathF.Abs(r - mid);
            var species = rows > 1 && d >= mid - 0.01f ? Species.Outer : Species.Middle;
            float scale = species == Species.Outer ? Lerp(rng, 0.85f, 1.1f) : d < 0.6f ? Lerp(rng, 1.3f, 1.6f) : Lerp(rng, 0.95f, 1.2f);
            float across = (offset ?? t.OffsetMetres) + (r * t.RowMetres), end = length - Lerp(rng, 0f, 2f * t.TreeMetres);
            int skip = 0;
            for (float s = Lerp(rng, 0f, 2f * t.TreeMetres); s < end; s += t.TreeMetres * Lerp(rng, 0.75f, 1.3f))
            {
                var p = a + (dir * (s + Lerp(rng, -0.8f, 0.8f)))
                    + (outward * (across + (bend * MathF.Sin((s * wave) + phase)) + Lerp(rng, -1f, 1f)));
                float size = scale * Lerp(rng, 0.8f, 1.2f), roll = (float)rng.NextDouble();
                bool mirror = rng.Next(2) == 0;
                // TUNE. One tree in 13 missing, one in 70 starting a run of 2 to 5 missing.
                if (roll < 0.015f)
                    skip = rng.Next(2, 6);
                if (skip-- > 0 || roll < 0.075f || gaps.Any(x => s >= x.From && s < x.To))
                    continue;
                if (Clear(g, t, p, claims, own))
                    trees.Add(new Tree(Foot(g, p), size, species, mirror));
            }
        }
    }

    // A few trees round the farmstead's house, clear of its models, its lane and each other, inside the yard.
    private static void YardTrees(GeneratedWorld.Grid g, BiomeProfile.TreeTune t, GeneratedFarms.Farmstead farm, Random rng, List<Tree> trees)
    {
        bool dead = !farm.Living;
        int want = dead ? rng.Next(t.DeadMin, Math.Max(t.DeadMin, t.DeadMax) + 1) : rng.Next(t.YardTreesMin, Math.Max(t.YardTreesMin, t.YardTreesMax) + 1);
        var models = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && farm.Area.HasPoint(new Vector2(o.Position.X, o.Position.Z) * farm.Frame)).ToList();
        if (want <= 0 || models.FirstOrDefault(o => o.Name.StartsWith("house", StringComparison.Ordinal) || o.Name.StartsWith("farmhouse", StringComparison.Ordinal)) is not { Name: not null } house)
            return;
        var inside = farm.Area.Grow(-4f);
        var placed = new List<Vector2>();
        for (int tries = 0; tries < 40 && placed.Count < want; tries++)
        {
            float angle = Lerp(rng, 0f, Mathf.Tau), radius = Lerp(rng, 10f, 22f);
            var p = new Vector2(house.Position.X, house.Position.Z) + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius);
            float scale = dead ? Lerp(rng, 0.8f, 1.1f) : Lerp(rng, 0.9f, 1.4f);
            bool mirror = rng.Next(2) == 0;
            if (!inside.HasPoint(p * farm.Frame) || models.Any(o => p.DistanceTo(new Vector2(o.Position.X, o.Position.Z)) < o.Radius + 4f)
                || placed.Any(q => q.DistanceTo(p) < 7f) || GeneratedSettlements.TrackNear(g, p, 6f) || (g.Lines?.OnBed(p.X, p.Y) ?? false))
                continue;
            placed.Add(p);
            trees.Add(new Tree(Foot(g, p), scale, dead ? Species.Dead : Species.Middle, mirror));
        }
    }

    private static Vector3 Foot(GeneratedWorld.Grid g, Vector2 p) => new(p.X, g.HeightAt(p.X, p.Y) - 0.2f, p.Y);

    private static float Lerp(Random rng, float a, float b) => a + ((b - a) * (float)rng.NextDouble());

    // A tree's material: lit, fogged and scaled by its basis, the clutter scale alone fading it as the city tree does.
    private static ShaderMaterial Material(VegetationModels.Model model, float width, bool far)
    {
        var material = VegetationModels.Material(model, lit: true, fogged: true, cardWidth: width, far: far, scaled: true);
        material.SetShaderParameter(VegetationModels.ReachParam, 1f);
        return material;
    }

    // Places the trees and draws them: near models in the vegetation models' cells, far stand-ins in larger ones.
    private void Build()
    {
        _built = true;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Trees = Place(_grid);
        long placed = System.Diagnostics.Stopwatch.GetTimestamp();
        var named = Named(_grid.Profile.Trees);
        _looks = named.Select(m => m != null && VegetationModels.ForMean(m.Folder, m.Model, null) is { } near && VegetationModels.ForMean(m.Folder, m.Far, null) is { } far
            ? new Look(near.Mesh, Material(near, m.Width!.Value, false), far.Mesh, Material(far, m.Width!.Value, true)) : null).ToArray();
        string lost = string.Join(", ", named.Where((m, k) => m != null && _looks[k] == null).Select(m => $"{m!.Folder}/{m.Model}"));
        var bins = new Dictionary<(bool Far, int X, int Z, Species S), List<(Transform3D Xf, Color Custom)>>();
        foreach (var tree in Trees)
        {
            if (_looks[(int)tree.Species] == null)
                continue;
            var o = tree.At;
            // The shader turns each tree by its origin and mirrors by the basis' X sign.
            var xf = new Transform3D(Basis.FromScale(new Vector3(tree.Mirror ? -tree.Scale : tree.Scale, tree.Scale, tree.Scale)), o);
            var fade = ClutterKindProps.FadeThresholds(FadeMin, FadeMax, (float)((o.X * 0.37f) + (o.Z * 0.61f) - MathF.Floor((o.X * 0.37f) + (o.Z * 0.61f))));
            var custom = new Color(fade.X, fade.Y, fade.Z, 0f);
            Add((false, (int)MathF.Floor(o.X / VegetationModels.CellM), (int)MathF.Floor(o.Z / VegetationModels.CellM), tree.Species), xf, custom);
            Add((true, (int)MathF.Floor(o.X / FarCellM), (int)MathF.Floor(o.Z / FarCellM), tree.Species), xf, custom);
        }
        foreach (var ((far, _, _, species), list) in bins)
        {
            var look = _looks[(int)species]!;
            var mesh = far ? look.FarMesh : look.NearMesh;
            var box = mesh.GetAabb();
            float reach = 1.7f * MathF.Max(box.Position.Length(), box.End.Length());
            var bounds = new Aabb(list[0].Xf.Origin, Vector3.Zero);
            foreach (var (xf, _) in list)
                bounds = bounds.Expand(xf.Origin);
            bounds = bounds.Grow(reach);
            var centre = bounds.GetCenter();
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = list.Count };
            mm.Buffer = CityDressing.Buffer(list, centre);
            var group = far ? FarRoot : NearRoot;
            var node = new MultiMeshInstance3D
            {
                Name = $"{species}_{group.GetChildCount()}",
                Multimesh = mm,
                MaterialOverride = far ? look.Far : look.Near,
                Position = centre,
                CastShadow = VegetationModels.Casting,
                Layers = VegetationModels.Layer,
            };
            group.AddChild(node);
            _nodes.Add((look, node, far, (bounds.Size * 0.5f).Length()));
        }
        Log.Info("world", $"generated trees: {Trees.Count} placed ({string.Join(", ", Trees.GroupBy(x => x.Species).OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Count()}"))}) in {NearRoot.GetChildCount()} near and {FarRoot.GetChildCount()} far nodes, place ms={System.Diagnostics.Stopwatch.GetElapsedTime(start, placed).TotalMilliseconds:0} build ms={System.Diagnostics.Stopwatch.GetElapsedTime(placed).TotalMilliseconds:0}{(lost.Length > 0 ? $"; {lost} or its stand-in is missing and draws none" : "")}");

        void Add((bool, int, int, Species) key, Transform3D xf, Color custom)
        {
            if (!bins.TryGetValue(key, out var list))
                bins[key] = list = new();
            list.Add((xf, custom));
        }
    }

    /// <summary>One tree: its foot, its scale on the model, its species and whether it is mirrored.</summary>
    public readonly record struct Tree(Vector3 At, float Scale, Species Species, bool Mirror);

    // A species' near and far meshes and their materials.
    private sealed record Look(Mesh NearMesh, ShaderMaterial Near, Mesh FarMesh, ShaderMaterial Far);
}
