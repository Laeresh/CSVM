using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The water on a generated world's lines and lakes (<see cref="GeneratedLines"/>), cut into the world's 1,024 m cells. A
/// ribbon runs along each river and creek a lip over its carved bed, and a level sheet lies over each lake. Its own shader, not
/// the sea's: the ocean's grid follows the eye at y = 0. The ribbon's vertices carry the line's frame, so the surface flows at
/// the line's speed and shoals, bars and foams where the line says. Its colliders are water, as the sea's.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedWater.cs.
/// </summary>
public sealed partial class GeneratedWater : Node3D
{
    /// <summary>The name of a cell's copy past the map edge (<see cref="Copy"/>).</summary>
    public const string CopyName = "water";

    /// <summary>The pictures under data/generated_ground (water_textures.py writes them).</summary>
    internal const string NormalTexture = "water_normal", FoamTexture = "water_foam";

    /// <summary>Metres the drawn water stands over its line's carved bed. The 64 m ground mesh cannot climb to the water at
    /// its edge, so the bed is carved flat past it. Water at the line's level would hang over that floor.</summary>
    internal const float Lip = 0.3f;

    // Seconds the flowing pattern takes to pass one repeat, each a whole share of csky_time's hour so its wrap lands on an
    // identical frame. Across, metres a repeat. At a pool's speed the two layers' repeats are about square.
    private const float FlowSecs = 15f, FineSecs = 6f, FlowMetres = 12f, FineMetres = 5.3f;

    // The water's metres along a line between its points (GeneratedLines' step).
    private const float Step = 16f;

    // Ribbon columns across a river, a creek and a river in threads, whose shores cross the ribbon.
    private const int RiverColumns = 16, CreekColumns = 4, BraidColumns = 24;

    // The depth under which the shader draws nothing, its shoals' wander included.
    private const float DryUnder = -0.75f;

    // A creek's water runs on into its stem past the stem's shoals and bars, or they lie dry across the mouth. Full to the
    // first share of the stem's half width from its middle, gone at the second. The drawn water ends at GoneDepth.
    private const float MouthFull = 0.45f, MouthGone = 0.2f, GoneDepth = -0.4f;

    // The metres before a creek's end that can lie in its stem.
    private const float MouthReach = 200f;

    // Each cell's mesh, which its copies past the edge share; the tier's material lies on the mesh so they follow it.
    private readonly Dictionary<(int, int), ArrayMesh> _cells = new();
    private readonly GeneratedWorld.Grid _grid;
    private readonly ShaderMaterial _rich, _plain;
    private bool? _richOn;

    private GeneratedWater(GeneratedWorld.Grid grid, IReadOnlyDictionary<(int, int), Piece> pieces, Texture2D? normal, Texture2D? foam)
    {
        Name = "generated_water";
        _grid = grid;
        _rich = Material(true, normal, foam);
        _plain = Material(false, normal, foam);
        foreach (var ((cx, cz), piece) in pieces.OrderBy(p => p.Key))
        {
            var mesh = piece.ToMesh();
            var instance = new MeshInstance3D
            {
                Name = $"water_{cx}_{cz}",
                Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            };
            AddChild(instance);
            _cells[(cx, cz)] = mesh;
            if (piece.Collider() is { Length: > 0 } faces)
            {
                var body = new StaticBody3D { Name = $"water_col_{cx}_{cz}" };
                body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true } });
                body.SetMeta(BuiltNode.SurfaceMeta, "water");
                body.SetMeta(BuiltNode.SurfaceIdMeta, SurfaceRegistry.Water);
                AddChild(body);
            }
        }
        Follow();
    }

    /// <summary>Whether the water draws its full look: Enhanced with the sea's waves on, as the ocean stands. Else the
    /// plain one, as the Steam Deck's flat water and the faithful path draw.</summary>
    public static bool Rich => GraphicsMode.Enhanced && WaterQualitySetting.DrawsWaves;

    /// <summary>The water over a generated world's lines and lakes, null over a world with none.</summary>
    public static GeneratedWater? Create(GameZ gamez)
    {
        if (gamez.Generated() is not { Lines: { All.Count: > 0 } } grid)
            return null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var pieces = Build(grid);
        Texture2D? Load(string stem) => Mipmapped($"{GeneratedWorld.TextureFolder}/{stem}.png.bin");
        var water = new GeneratedWater(grid, pieces, Load(NormalTexture), Load(FoamTexture));
        int verts = pieces.Values.Sum(p => p.Vertices.Count), tris = pieces.Values.Sum(p => p.Indices.Count / 3);
        Log.Info("world", $"generated water: {grid.Lines.All.Count} lines, {grid.Lines.Lakes.Count} lakes, {pieces.Count} cells, {verts} vertices, {tris} triangles, {water.GetChildCount() - pieces.Count} colliders, ms={watch.ElapsedMilliseconds}");
        return water;
    }

    /// <summary>The water over the border cell <paramref name="source"/>, moved by <paramref name="mirror"/> for the map
    /// edge, so a river runs on over the repeated ground. Null where the cell holds none. Drawn only: no collider.</summary>
    public Node3D? Copy(Rect2 source, Transform3D mirror) =>
        _cells.TryGetValue(Cell(_grid, source.GetCenter().X, source.GetCenter().Y), out var mesh)
            ? new MeshInstance3D
            {
                Name = CopyName,
                Mesh = mesh,
                Transform = mirror,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            }
            : null;

    /// <summary>Has a river between open sandbars mirror the sky's own dome, <paramref name="zenith"/> overhead, while the sun
    /// is low. The horizon's colour alone is the sand's then, and the water reads as a track. A valley's river keeps its look.</summary>
    public void MirrorLowSun(Color? zenith)
    {
        if (zenith is not { } z || _grid.Profile.Lines.BraidShare <= 0f)
            return;
        foreach (var material in new[] { _rich, _plain })
            material.SetShaderParameter("zenith", z);
    }

    public override void _Process(double delta)
    {
        if (_richOn != Rich)
            Follow();
    }

    /// <summary>The water's pieces over <paramref name="grid"/>'s lines and lakes, by 1,024 m cell. A line's reach drowned by
    /// a lake is left out, and so is a creek's mouth inside the river's water. So no two sheets lie over each other.</summary>
    internal static Dictionary<(int, int), Piece> Build(GeneratedWorld.Grid grid)
    {
        var pieces = new Dictionary<(int, int), Piece>();
        if (grid.Lines is not { } lines)
            return pieces;
        // Every vertex built, which the quads index; a piece copies in those it uses.
        var pool = new List<Vertex>();
        foreach (var line in lines.All)
            AddRibbon(pieces, pool, grid, lines, line);
        foreach (var lake in lines.Lakes)
            AddLake(pieces, pool, grid, lake);
        return pieces;
    }

    // The 1,024 m cell a world point lies in, the edge cell past the grid.
    private static (int, int) Cell(GeneratedWorld.Grid grid, float x, float z)
    {
        int last = (int)(2f * grid.HalfExtent / GeneratedWorld.ChunkMetres) - 1;
        return (Math.Clamp((int)MathF.Floor((x - grid.Centre.X + grid.HalfExtent) / GeneratedWorld.ChunkMetres), 0, last),
            Math.Clamp((int)MathF.Floor((z - grid.Centre.Y + grid.HalfExtent) / GeneratedWorld.ChunkMetres), 0, last));
    }

    private static Piece PieceAt(Dictionary<(int, int), Piece> pieces, (int, int) cell) =>
        pieces.TryGetValue(cell, out var piece) ? piece : pieces[cell] = new Piece();

    // A line's ribbon: a row of columns across it at each point, its water flat across and falling with the line.
    private static void AddRibbon(Dictionary<(int, int), Piece> pieces, List<Vertex> pool, GeneratedWorld.Grid grid, GeneratedLines lines, GeneratedLines.Line line)
    {
        var t = grid.Profile.Lines;
        var p = line.Points;
        int n = p.Count;
        if (n < 2)
            return;
        bool river = line.Kind == GeneratedLines.LineKind.River;
        float edgeOut = river ? t.WaterEdgeMetres : t.CreekWaterEdgeMetres, deepest = river ? t.Depth : t.CreekDepth;
        bool braided = river && t.BraidShare > 0f;
        int cols = braided ? BraidColumns : river ? RiverColumns : CreekColumns;

        // The direction averaged over 7 points, so a ribbon's sides turn smoothly.
        var dir = new Vector2[n];
        for (int k = 0; k < n; k++)
        {
            var sum = Vector2.Zero;
            for (int m = Math.Max(0, k - 3); m <= Math.Min(n - 1, k + 3); m++)
                sum += p[m].Direction;
            dir[k] = sum.Normalized();
        }
        Vector2 Side(int k) => new(-dir[k].Y, dir[k].X);

        // The fall's slope over 8 points; a rapid where it is steep, its foam carried on downstream as it fades.
        var rapid = new float[n];
        float carried = 0f;
        for (int k = 0; k < n; k++)
        {
            int a = Math.Max(0, k - 4), b = Math.Min(n - 1, k + 4);
            float slope = b > a ? (p[a].Water - p[b].Water) / (p[b].Along - p[a].Along) : 0f;
            carried = Math.Max(Mathf.SmoothStep(0.003f, 0.015f, slope), carried * MathF.Exp(-Step / 120f));
            rapid[k] = carried;
        }
        // And eased in over about 40 m upstream, so the white water does not start on one row.
        for (int k = n - 2; k >= 0; k--)
            rapid[k] = Math.Max(rapid[k], rapid[k + 1] * MathF.Exp(-Step / 40f));

        // A creek's last 80 m riffle into its stem, and the river riffles where a creek comes in.
        var mouths = river ? lines.All.Where(l => l.Into == line.Id).Select(l => l.Points[^1].At).ToList() : new List<Vector2>();
        float Riffle(int k) => river
            ? mouths.Count == 0 ? 0f : 1f - Mathf.SmoothStep(30f, 110f, mouths.Min(m => m.DistanceTo(p[k].At)))
            : line.Into >= 0 ? Mathf.SmoothStep(80f, 10f, p[^1].Along - p[k].Along) : 0f;

        // Speed and the seconds the water takes from the source, the pattern's coordinate along the flow.
        var speed = new float[n];
        var tau = new float[n];
        for (int k = 0; k < n; k++)
        {
            float pace = Mathf.Lerp(t.PoolSpeed, t.RapidSpeed, rapid[k]) * Math.Clamp(MathF.Sqrt(0.75f * t.WidthMax / Math.Max(p[k].Width, 1f)), 0.8f, 1.4f);
            speed[k] = river ? pace : 0.7f * pace;
            tau[k] = k == 0 ? 0f : tau[k - 1] + ((p[k].Along - p[k - 1].Along) / (0.5f * (speed[k] + speed[k - 1])));
        }

        // Where the water falls steeply, two or three ledges share the fall, each a broken diagonal across the channel with
        // a chute. Each row reads its signed metres below the nearest ledge.
        var ledges = new List<(float Along, float Skew, float Chute)>();
        for (int k = 0; k < n && river;)
        {
            int a = Math.Max(0, k - 4), b = Math.Min(n - 1, k + 4);
            if (b <= a || (p[a].Water - p[b].Water) / (p[b].Along - p[a].Along) < 0.009f)
            {
                k++;
                continue;
            }
            int end = k;
            while (end + 1 < n && (p[Math.Max(0, end - 3)].Water - p[Math.Min(n - 1, end + 5)].Water) / (p[Math.Min(n - 1, end + 5)].Along - p[Math.Max(0, end - 3)].Along) >= 0.009f)
                end++;
            float from = p[k].Along, to = p[end].Along;
            int count = Math.Clamp((int)((to - from) / 90f), 2, 3);
            for (int j = 0; j < count; j++)
            {
                float h = grid.Fbm(from + (j * 97f), (line.Id * 131f) + 7f, 40f, 83, 1);
                ledges.Add((Mathf.Lerp(from, to, (j + 0.5f) / count), (j % 2 == 0 ? 1f : -1f) * Mathf.Lerp(0.2f, 0.5f, h), Mathf.Lerp(-0.35f, 0.35f, 1f - h)));
            }
            k = end + 1;
        }

        // How high the valley's sides stand over the water each side, the tangent of their angle from the line. The water
        // reflects them below the sky. A creek under its banks reflects mostly bank.
        var horizon = new Vector2[n];
        for (int k = 0; k < n; k++)
        {
            if (!river)
            {
                horizon[k] = new Vector2(0.45f, 0.45f);
                continue;
            }
            float Rise(float sign)
            {
                float most = 0f;
                foreach (float d in new[] { 80f, 160f, 320f, 640f, 1200f, 2000f })
                {
                    var q = p[k].At + (Side(k) * sign * ((0.5f * p[k].Width) + d));
                    most = Math.Max(most, (grid.HeightAt(q.X, q.Y) - p[k].Water) / ((0.5f * p[k].Width) + d));
                }
                return most;
            }
            horizon[k] = new Vector2(Rise(-1f), Rise(1f));
        }

        var stem = line.Into >= 0 ? lines.All[line.Into] : null;
        // The drawn water, the lip over the bed; a creek's last 80 m fall on to its river's deeper bed. Never under the lip
        // over the ground at the middle: it eases where the bed steps, and stands over a creek's level down a slope.
        var drawn = new float[n];
        for (int k = 0; k < n; k++)
        {
            float mouth = stem?.Kind == GeneratedLines.LineKind.River ? (t.Depth - t.CreekDepth) * Mathf.SmoothStep(80f, 10f, p[^1].Along - p[k].Along) : 0f;
            drawn[k] = Math.Max(p[k].Water - deepest + Lip - mouth, grid.HeightAt(p[k].At.X, p[k].At.Y) + (river ? Lip : 0.15f));
        }
        var unfolded = new Dictionary<(int, bool, bool), int>();
        var (rows, first) = (new int[n], -1);
        for (int k = 0; k < n; k++)
        {
            float hw = 0.5f * p[k].Width;
            // Each bank wanders on its own: coves and points of 5 to 30 m over a broad swing, cut steep on a bend's outside.
            float Rag(float seed) => (0.22f * ((2f * grid.Fbm(p[k].Along, (line.Id * 53f) + seed, 160f, 84, 2)) - 1f)) + (0.12f * ((2f * grid.Fbm(p[k].Along, (line.Id * 59f) + seed, 45f, 84, 1)) - 1f));
            float reach = braided ? hw : (1.3f * hw) + edgeOut;
            var side = Side(k);
            // Turning toward the side (+) or away (-), radians a metre; the bend's inside takes a gravel bar.
            float kappa = (dir[Math.Min(n - 1, k + 2)] - dir[Math.Max(0, k - 2)]).Dot(side) / (4f * Step);
            float bendShare = Mathf.SmoothStep(1f / 1500f, 1f / 350f, MathF.Abs(kappa));
            float bend = bendShare + (0.6f * Mathf.SmoothStep(0.75f, 1f, p[k].Width / t.WidthMax));
            float bar = river && !p[k].Gap ? t.BarShare * Math.Clamp(bend, 0f, 1f) * Mathf.SmoothStep(0.4f, 0.65f, grid.Fbm(p[k].Along, (line.Id * 311f) + 17f, 450f, 82, 2)) * (1f - rapid[k]) : 0f;
            float plain = Mathf.Lerp(t.WidthMin, t.WidthMax, (float)k / Math.Max(n - 1, 1));
            // A wide reach holds a mid-channel bar, an island where it rises clear.
            float island = river && !p[k].Gap ? Mathf.SmoothStep(1.08f, 1.3f, p[k].Width / plain) * Mathf.SmoothStep(0.5f, 0.62f, grid.Fbm(p[k].Along, (line.Id * 911f) + 5f, 500f, 82, 2)) * (1f - rapid[k]) * (1f - bendShare) : 0f;
            var ledge = ledges.Count == 0 ? (Along: 1e5f, Skew: 0f, Chute: 0f) : ledges.MinBy(l => MathF.Abs(p[k].Along - l.Along));
            for (int c = 0; c <= cols; c++)
            {
                float o = -reach + (2f * reach * c / cols);
                float outside = o * kappa < 0f ? bendShare : 0f;
                float rag = river ? Rag(o < 0f ? 0f : 31f) * (1f - outside) : 0.3f * Rag(o < 0f ? 0f : 31f);
                float e = (hw * (1f + Math.Clamp(rag, -0.3f, 0.3f))) - MathF.Abs(o);
                float depth = e < 0f ? 0.3f * e : deepest * Mathf.SmoothStep(0f, Math.Max(t.ShelfShare * hw * (1f - (0.7f * outside)), 2f), e);
                if (o * kappa > 0f)
                    depth -= bar * deepest * Mathf.SmoothStep(0.15f * hw, 0.75f * hw, MathF.Abs(o));
                depth -= island * deepest * 1.8f * (1f - Mathf.SmoothStep(0.06f * hw, 0.32f * hw, MathF.Abs(o)));
                if (braided)
                {
                    (e, float half) = Threads(grid, line, p[k].Along, o, hw, t.BraidShare);
                    // Damp sand for a few metres beside the water.
                    depth = e < 0f ? 0.1f * e : deepest * Mathf.SmoothStep(0f, Math.Max(t.ShelfShare * half, 2f), e);
                }
                var at = p[k].At + (o * side);
                if (stem != null && p[^1].Along - p[k].Along < MouthReach && lines.NearestOn(stem, at.X, at.Y) is { } into)
                {
                    depth = Mathf.Lerp(GoneDepth, depth, Mathf.SmoothStep(MouthGone, MouthFull, 2f * into.Distance / into.Point.Width));
                }
                var sky = new Vector4(horizon[k].X, horizon[k].Y, p[k].Along - ledge.Along - (ledge.Skew * o), (o / Math.Max(hw, 1f)) - ledge.Chute);
                var v = new Vertex(new Vector3(at.X, drawn[k], at.Y), new Vector3(dir[k].X, 0f, dir[k].Y), new Vector2(tau[k], o), new Vector2(depth, e),
                    new Color(rapid[k], speed[k] / 4f, Riffle(k), river ? 0f : 0.5f), sky);
                if (c == 0)
                    rows[k] = pool.Count;
                pool.Add(v);
            }
            first = first < 0 ? rows[k] : first;
        }
        for (int k = 0; k + 1 < n; k++)
        {
            for (int c = 0; c < cols; c++)
            {
                var corners = new[] { rows[k] + c, rows[k + 1] + c, rows[k + 1] + c + 1, rows[k] + c + 1 };
                if (braided && corners.All(i => pool[i].Depth.X < DryUnder))
                    continue;
                var mid = corners.Aggregate(Vector3.Zero, (s, i) => s + pool[i].Position) / 4f;
                float water = Math.Min(drawn[k], drawn[k + 1]);
                // Under a lake the line's water is drowned; a creek's mouth over its stem's middle is the stem's.
                if (corners.Any(i => lines.LakeAt(pool[i].Position.X, pool[i].Position.Z) is { } lake && water < lake.Level + 0.01f))
                    continue;
                if (stem != null && lines.NearestOn(stem, mid.X, mid.Z) is { } s && s.Distance < 0.5f * MouthGone * s.Point.Width)
                    continue;
                // Drawn on the bed the carve folds out of the line, and in the border block on its mirror too.
                bool borderX = corners.Any(i => lines.InBorder(pool[i].Position.X - grid.Centre.X)), borderZ = corners.Any(i => lines.InBorder(pool[i].Position.Z - grid.Centre.Y));
                for (int side = 0; side < 4; side++)
                {
                    bool farX = (side & 1) != 0, farZ = (side & 2) != 0;
                    if ((farX && !borderX) || (farZ && !borderZ))
                        continue;
                    var placed = corners.Select(i => Unfolded(i, farX, farZ)).ToArray();
                    // A mirror on one axis turns the quad over; its corners run the other way round to keep its face.
                    placed = farX != farZ ? new[] { placed[0], placed[3], placed[2], placed[1] } : placed;
                    var q = placed.Select(i => pool[i].Position).ToArray();
                    // Squeezed onto the fold's middle, where the rounded fold reaches no further.
                    if (MathF.Abs(new Vector2(q[2].X - q[0].X, q[2].Z - q[0].Z).Cross(new Vector2(q[3].X - q[1].X, q[3].Z - q[1].Z))) < 2f)
                        continue;
                    var at = (q[0] + q[1] + q[2] + q[3]) / 4f;
                    PieceAt(pieces, Cell(grid, at.X, at.Z)).AddQuad(pool, placed);
                }
            }
        }

        // A ribbon vertex moved by Unfold, made once a side.
        int Unfolded(int i, bool farX, bool farZ)
        {
            var v = pool[i];
            float ox = v.Position.X - grid.Centre.X, oz = v.Position.Z - grid.Centre.Y;
            if (!farX && !farZ && !lines.InBorder(ox) && !lines.InBorder(oz))
                return i;
            if (unfolded.TryGetValue((i, farX, farZ), out int made))
                return made;
            var flow = new Vector3(farX ? -v.Flow.X : v.Flow.X, 0f, farZ ? -v.Flow.Z : v.Flow.Z);
            float x = farX || lines.InBorder(ox) ? lines.Unfold(ox, farX) : ox, z = farZ || lines.InBorder(oz) ? lines.Unfold(oz, farZ) : oz;
            pool.Add(v with { Position = new Vector3(grid.Centre.X + x, v.Position.Y, grid.Centre.Y + z), Flow = flow });
            return unfolded[(i, farX, farZ)] = pool.Count - 1;
        }
    }

    // How far inside a braided river's water a place lies, metres, below 0 on a bar. With it comes the half width of the
    // nearest thread. The first thread wanders from bank to bank. The second leaves it to round a bar and comes back, so the river
    // runs in one thread or two. Each shore wanders on its own, or the water would read as a road.
    private static (float Inside, float Half) Threads(GeneratedWorld.Grid grid, GeneratedLines.Line line, float along, float off, float hw, float share)
    {
        float Wave(float row, float metres) => Math.Clamp((grid.Fbm(along, (line.Id * 67f) + row, metres, 85, 2) - 0.5f) / 0.15f, -1f, 1f);
        float half = share * hw, room = hw - half - 2f, a = 0.9f * room * Wave(0f, 340f), split = Wave(7f, 480f);
        float b = Math.Clamp(a + (MathF.Sign(split) * hw * Mathf.SmoothStep(0.1f, 0.5f, MathF.Abs(split))), -room, room);
        (float, float) In(float middle, float row, float size)
        {
            float wide = half * size * (1f + (0.45f * Wave(row, 190f)) + (0.35f * Wave(row + (off < middle ? 1f : 2f), 60f)));
            // Shoaling out before the bed's edge, where the ribbon ends.
            return (Math.Min(wide - MathF.Abs(off - middle), hw - 3f - MathF.Abs(off)), wide);
        }
        var (first, second) = (In(a, 11f, 1f), In(b, 21f, 0.6f));
        return first.Item1 >= second.Item1 ? first : second;
    }

    // A lake's sheet: a 32 m cell at the level wherever it holds a corner, split low corner to high as the ground is. So its
    // depth runs exactly as the ground under it, and its shore follows the ground.
    private static void AddLake(Dictionary<(int, int), Piece> pieces, List<Vertex> pool, GeneratedWorld.Grid grid, GeneratedLines.Lake lake)
    {
        float x0 = grid.Centre.X - grid.HalfExtent, z0 = grid.Centre.Y - grid.HalfExtent, sp = grid.Spacing;
        bool Wet(int i, int j) => i >= 0 && j >= 0 && i < lake.Cols && j < lake.Rows && lake.Wet[(j * lake.Cols) + i];
        int Corner(int i, int j)
        {
            float x = x0 + ((i + lake.I0) * sp), z = z0 + ((j + lake.J0) * sp);
            float depth = lake.Level - grid.HeightAt(x, z);
            // A dry sample beside the lake is its shore, whatever lies under it.
            depth = Wet(i, j) ? depth : Math.Min(depth, -0.5f);
            // The highest shore round it, for the reflection: the lake's hills stand all round.
            float rise = 0f;
            for (int d = 0; d < 8; d++)
            {
                var way = Vector2.Right.Rotated(d * MathF.PI / 4f);
                foreach (float r in new[] { 200f, 500f, 1100f, 2000f })
                    rise = Math.Max(rise, (grid.HeightAt(x + (way.X * r), z + (way.Y * r)) - lake.Level) / r);
            }
            pool.Add(new Vertex(new Vector3(x, lake.Level, z), new Vector3(1f, 0f, 0f), new Vector2(x, z), new Vector2(depth, depth), new Color(0f, 0f, 0f, 1f), new Vector4(rise, rise, 1e5f, 0f)));
            return pool.Count - 1;
        }
        for (int j = -1; j < lake.Rows; j++)
        {
            for (int i = -1; i < lake.Cols; i++)
            {
                if (!Wet(i, j) && !Wet(i + 1, j) && !Wet(i, j + 1) && !Wet(i + 1, j + 1))
                    continue;
                var corners = new[] { Corner(i, j), Corner(i, j + 1), Corner(i + 1, j + 1), Corner(i + 1, j) };
                var mid = (pool[corners[0]].Position + pool[corners[2]].Position) / 2f;
                PieceAt(pieces, Cell(grid, mid.X, mid.Z)).AddQuad(pool, corners);
            }
        }
    }

    // The picture at path with its mips: a release's packed copy as shipped, else the PNG's chain built here.
    private static ImageTexture? Mipmapped(string path)
    {
        if (PackedPictures.ReadPacked(path) is { } packed)
            return TextureUpload.Create(packed);
        if (PackedPictures.ReadPng(path) is not { } image)
            return null;
        image.GenerateMipmaps();
        return TextureUpload.Create(image);
    }

    private static ShaderMaterial Material(bool rich, Texture2D? normal, Texture2D? foam)
    {
        string code = ShaderCode(rich);
        ShaderCensus.Note(code);
        var material = new ShaderMaterial { Shader = new Shader { Code = code } };
        if (normal != null)
            material.SetShaderParameter("normal_tex", normal);
        if (foam != null)
            material.SetShaderParameter("foam_tex", foam);
        return material;
    }

    private static string F(float v) => v.ToString("0.0#####", System.Globalization.CultureInfo.InvariantCulture);

    // The water's shader. Rich: two flowing wave layers under drifting wind patches, and a fresnel reflection of the
    // valley's sides with the sky between them. A rapid has ledges with tongues, broken white water and rocks. Plain: one
    // flowing foam picture over the depth's colour and the same white water, no normals. Rich turns the engine's ambient
    // light off, whose sky reflection would silver the water over the valley's own.
    private static string ShaderCode(bool rich)
    {
        bool shadows = rich && ShadowQualitySetting.TerrainShadows;
        return $@"shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled{(rich ? ", ambient_light_disabled" : "")};
{ShaderText.TimeInclude}
{ShaderText.AtmosphereInclude}
{(shadows ? ShaderText.TerrainShadowInclude : "")}
uniform sampler2D normal_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D foam_tex : filter_linear_mipmap_anisotropic, repeat_enable;
// The dome's colour overhead, alpha 0 where the water does not mirror it (MirrorLowSun).
uniform vec4 zenith : source_color = vec4(0.0);
varying vec3 v_world;
varying vec3 v_flow;
varying vec4 v_sky;

void vertex() {{
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_flow = TANGENT;
    v_sky = CUSTOM0;
}}

void fragment() {{
    // COLOR: rapid, speed / 4, riffle, kind (0 river, 0.5 creek, 1 lake). UV: seconds from the source and metres across
    // (a lake's world x and z). UV2: depth over the bed and metres inside the edge. v_sky: the valley's rise each side. Then
    // metres below the nearest ledge, the offset from its chute.
    float lake = step(0.75, COLOR.a);
    float creek = step(0.25, COLOR.a) * (1.0 - lake);
    float rapid = COLOR.r * (1.0 - lake);
    float riffle = COLOR.b * (1.0 - lake);
    // A ragged shoal: the edge wanders a few metres more, fixed in the world.
    float depth = UV2.x + (texture(foam_tex, v_world.xz / 53.0).g - 0.5) * 0.9 * (1.0 - smoothstep(0.4, 1.6, UV2.x));
    float edge = mix(UV2.y, 4.0 * UV2.x, lake);
    // A lake's shore keeps a narrow pale rim of drawdown above its level.
    float rim = lake * (1.0 - smoothstep(-0.08, 0.04, depth));
    float drift = csky_time;
    vec2 q1 = mix(vec2((UV.x - drift) / {F(FlowSecs)}, UV.y / {F(FlowMetres)}), UV / 37.0 + vec2(drift / 900.0, 0.0), lake);
    vec2 q2 = mix(vec2((UV.x - drift) / {F(FineSecs)} + 0.37, UV.y / {F(FineMetres)} + 0.61), UV.yx / 13.0 - vec2(drift / 400.0, 0.0), lake);
    // Wind: ruffled patches against glassy slicks a few hundred metres across, drifting slowly.
    float wind = smoothstep(0.38, 0.62, texture(foam_tex, v_world.xz / 610.0 + vec2(drift / 1800.0, drift / 3600.0)).g);
    vec4 f1 = texture(foam_tex, q1 * vec2(0.5, 1.0));
    // Clear tea-brown over the shallows to deep olive; a creek under its banks reads deep.
    vec3 col = mix(vec3(0.20, 0.15, 0.08), vec3(0.028, 0.042, 0.026), smoothstep(0.1, 1.6, depth + creek * 1.2));
    float alpha = mix(0.35, 0.95, smoothstep(0.0, 1.0, depth + creek)) * smoothstep(-0.3, 0.1, depth);
    // A ledge drops into broken white for 20 to 60 m; a smooth dark tongue, a V pointing downstream, enters its chute.
    float onrapid = smoothstep(0.3, 0.7, rapid) * (1.0 - 0.6 * creek);
    // The ledge line wanders across the channel, so it breaks rather than ruling a straight bar.
    float below = v_sky.z + (texture(foam_tex, v_world.xz / 41.0).g - 0.5) * 24.0, chute = abs(v_sky.w);
    float tongue = onrapid * step(-30.0, below) * step(below, 6.0) * (1.0 - smoothstep(0.04, 0.06 + 0.3 * clamp((6.0 - below) / 36.0, 0.0, 1.0), chute));
    float churned = smoothstep(0.0, 4.0, below) * (1.0 - smoothstep(20.0, 60.0, below));
    // The lace picture read blurred: its cells would ring.
    float broken = smoothstep(0.42, 0.72, textureLod(foam_tex, q2 * 1.5, 2.5).g * 0.6 + textureLod(foam_tex, q1 * vec2(1.0, 0.5), 2.0).g * 0.6 + churned * 0.45 - 0.3);
    // Dark eddies beside the white near the banks, foam lines trailing on downstream as the rapid's foam fades.
    float eddy = churned * (1.0 - smoothstep(4.0, 14.0, edge));
    float trail = smoothstep(0.9, 0.98, f1.r) * rapid * (1.0 - churned) * 0.8;
    float foam = max(onrapid * churned * broken, trail) * (1.0 - tongue) * (1.0 - eddy) * smoothstep(0.0, 0.3, depth);
    foam = max(foam, smoothstep(0.55, 0.85, texture(foam_tex, q2 * 2.0).g) * riffle * 0.5 * smoothstep(0.0, 0.25, depth));
    // A creek is a few metres wide. From far its white water, glints and sheen would rule a pale line across the ground,
    // so there it reads as dark water.
    float eye_metres = distance(v_world, CAMERA_POSITION_WORLD);
    float far_creek = creek * smoothstep(300.0, 1200.0, eye_metres);
    foam *= 1.0 - 0.8 * far_creek;
    alpha = max(alpha, far_creek * smoothstep(-0.3, 0.1, depth));
    col = mix(col, col * 0.6, max(tongue, eddy) * onrapid);
    // The sun's path lies within a few degrees of its bearing from the eye. A high sun has no bearing to keep to.
    float sun_path = smoothstep(0.985, 0.999, dot(normalize(v_world.xz - CAMERA_POSITION_WORLD.xz), normalize(csky_sun_dir.xz + vec2(1e-5))) + 2.0 * smoothstep(0.5, 0.9, csky_sun_dir.y))
        * (1.0 - creek * smoothstep(150.0, 600.0, eye_metres));
    // The facets keep their contrast three mip levels further out, so the far band is sparkles and not a sheen.
    float facet = texture(foam_tex, q1 * vec2(0.5, 1.0), -3.0).g;
    float low_sun = zenith.a * (1.0 - smoothstep(0.15, 0.45, csky_sun_dir.y));" + (rich ? $@"
    // Rocks break the surface along each ledge outside its chute, few elsewhere; white water piles round each one.
    float ledge_rock = (1.0 - smoothstep(2.0, 9.0, abs(below))) * step(0.28, chute);
    float keep = 0.06 * (f1.r - 0.5) + 0.1 * ledge_rock - 0.075 - (1.0 - onrapid) - step(edge, 1.5) - creek;
    float rock = smoothstep(0.95, 0.965, texture(foam_tex, v_world.xz / 29.0).b + keep) * (1.0 - tongue);
    // White water heaps close round each rock, from the blurred picture so it is a soft heap.
    foam = max(foam, smoothstep(0.9, 0.95, textureLod(foam_tex, v_world.xz / 29.0, 1.5).b + keep) * 0.85) * (1.0 - rock);
    vec3 n1 = texture(normal_tex, q1).xyz * 2.0 - 1.0;
    vec3 n2 = texture(normal_tex, q2).xyz * 2.0 - 1.0;
    // Ripples flatten with distance, or the grazing fresnel turns far water to frost.
    float waves = mix(1.0, 0.35, smoothstep(80.0, 700.0, length(CAMERA_POSITION_WORLD - v_world))) * mix(0.15, 1.0, wind) * mix(1.0, 2.2, onrapid) * mix(1.0, 0.25, tongue) * mix(1.0, mix(0.6, 0.2, smoothstep(150.0, 900.0, eye_metres)), lake);
    vec2 slope = (n1.xy * 0.7 + n2.xy * 0.5) * waves;
    NORMAL_MAP = normalize(vec3(slope, 1.0)) * 0.5 + 0.5;
    NORMAL_MAP_DEPTH = 1.0;
    // The rippled normal in the world, for the reflection's angle and the fresnel. Real ripples tilt a few degrees;
    // more would throw every reflection up into the sky.
    vec3 nw = normalize(vec3(0.0, 1.0, 0.0) + 0.08 * (slope.x * v_flow + slope.y * vec3(-v_flow.z, 0.0, v_flow.x)));
    vec3 eye = normalize(CAMERA_POSITION_WORLD - v_world);
    float fres = 0.02 + 0.98 * pow(1.0 - clamp(dot(nw, eye), 0.0, 1.0), 5.0);
    // The reflection without a pass: below the valley's side in the reflected direction its dark wooded slope, above it
    // the sky, bluer overhead. Only straight along the valley does the horizon lie lower. Ripples break the line between them.
    vec3 r = reflect(-eye, nw);
    vec2 rh = r.xz / max(length(r.xz), 1e-4);
    float across = dot(rh, vec2(-v_flow.z, v_flow.x));
    float rise = mix(across < 0.0 ? v_sky.x : v_sky.y, 0.5 * min(v_sky.x, v_sky.y), pow(abs(dot(rh, v_flow.xz)), 8.0) * (1.0 - lake));
    float elev = r.y / max(length(r.xz), 1e-3);
    float light = csky_world_light_at(CAMERA_POSITION_WORLD);
    vec3 sky = csky_fog_color_at(CAMERA_POSITION_WORLD) * mix(vec3(1.0), vec3(0.78, 0.87, 1.08), smoothstep(0.05, 0.6, elev)) * light;
    // The dome's own gradient under a low sun, the ripples bringing in some horizon. More of it shows from above too:
    // the bed gives little light back then.
    sky = mix(sky, mix(csky_fog_color_at(CAMERA_POSITION_WORLD), zenith.rgb, 0.93 - 0.93 * pow(1.0 - clamp(r.y, 0.0, 1.0), 4.0)), low_sun);
    fres = max(fres, 0.35 * low_sun);
    col *= 1.0 - fres * low_sun;
    vec3 hill = vec3(0.05, 0.06, 0.03) * light;
    // A lake is wide enough to see far over. Its ripples smear the hills' line into a long gradient and show sky in the
    // ruffled patches, and the hills across it stand in haze.
    hill = mix(hill, mix(hill, csky_fog_color_at(CAMERA_POSITION_WORLD) * light, 0.22 + 0.22 * wind), lake);
    vec3 refl = mix(hill, sky, smoothstep(rise - 0.015 - 0.85 * rise * lake, rise + 0.03 + 0.06 * lake, elev));
    refl *= mix(0.55, 1.0, smoothstep(0.0, 15.0, edge));
    col = mix(col, vec3(0.08, 0.075, 0.065), rock);
    alpha = max(alpha, rock);
    EMISSION = refl * fres * (1.0 - foam) * (1.0 - rock) * (1.0 - 0.8 * far_creek);
    alpha = max(alpha, fres * (1.0 - far_creek) * smoothstep(-0.3, 0.1, depth));
    // The sun glints off the ripples' facets in a band toward it; the water beside the band keeps its colour.
    ROUGHNESS = mix(mix(0.9, 0.32, sun_path * smoothstep(0.53, 0.6, facet)), 0.7, max(foam, rock));
    SPECULAR = {F(ShaderText.WaterSpecular)};" : $@"
    col *= mix(0.85, 1.15, f1.g);
    // The same broken band without a normal map: the flow picture's cells stand in for the facets.
    ROUGHNESS = mix(mix(1.0, 0.24, sun_path * smoothstep(0.52, 0.6, facet)), 0.8, foam);
    SPECULAR = {F(ShaderText.WaterSpecular)};
    col *= 1.0 - 0.4 * low_sun;
    EMISSION = mix(csky_fog_color_at(CAMERA_POSITION_WORLD) * csky_world_light_at(CAMERA_POSITION_WORLD) * 0.12, mix(csky_fog_color_at(CAMERA_POSITION_WORLD), zenith.rgb, 0.85) * 0.35, low_sun) * (1.0 - foam) * (1.0 - 0.8 * far_creek);") + $@"
    col = mix(col, vec3(0.62, 0.65, 0.64), foam);
    col = mix(col, vec3(0.42, 0.38, 0.30), rim);
    ALPHA = max(max(alpha, foam * 0.95), rim);
    ALBEDO = col;
    METALLIC = 0.0;
    vec3 world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    FOG = vec4(csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_amount(world, CAMERA_POSITION_WORLD));" + (shadows ? @"
    AO = csky_cloud_ao(v_world);
    EMISSION += ALBEDO * csky_gi_ambient_fill * csky_cloud_ao(v_world);" : @"
    EMISSION += ALBEDO * csky_gi_ambient_fill;") + @"
    // Last: a discard leaves the reads above without a mip level (Utils.ShaderOrder).
    if (depth < -0.3) {
        discard;
    }
}
" + (shadows ? ShaderText.TerrainShadowLight("csky_terrain_sun(v_world)", ShaderText.WaterSpecular, "v_world") : "");
    }
    // Puts the standing tier's material on every piece.
    private void Follow()
    {
        _richOn = Rich;
        foreach (var mesh in _cells.Values)
            mesh.SurfaceSetMaterial(0, _richOn.Value ? _rich : _plain);
    }

    /// <summary>One water vertex: its place and the flow's direction (the tangent). Uv is seconds from the source and metres
    /// across; Depth is metres over the bed and inside the edge. Look is rapid, speed / 4, riffle and kind. Sky is the valley's
    /// rise each side (tangents), metres below the nearest ledge and the across offset from its chute in half widths.</summary>
    internal readonly record struct Vertex(Vector3 Position, Vector3 Flow, Vector2 Uv, Vector2 Depth, Color Look, Vector4 Sky);

    /// <summary>One cell's water: its vertices and triangles. A quad's corners are copied in from the pool it was built over.</summary>
    internal sealed class Piece
    {
        private readonly Dictionary<int, int> _from = new();

        public List<Vertex> Vertices { get; } = new();

        public List<int> Indices { get; } = new();

        /// <summary>Adds a quad over pool vertices, (x0,z0), (x0,z1), (x1,z1), (x1,z0) round, as two triangles.</summary>
        public void AddQuad(List<Vertex> pool, int[] corners)
        {
            var local = corners.Select(c => _from.TryGetValue(c, out int i) ? i : Add(pool, c)).ToArray();
            Indices.AddRange(new[] { local[0], local[1], local[2], local[0], local[2], local[3] });
        }

        /// <summary>The triangles inside the water's edge (a lake's deeper than 0), as collision faces.</summary>
        public Vector3[] Collider()
        {
            var faces = new List<Vector3>();
            for (int k = 0; k < Indices.Count; k += 3)
            {
                var tri = new[] { Vertices[Indices[k]], Vertices[Indices[k + 1]], Vertices[Indices[k + 2]] };
                if (tri.Average(v => v.Look.A > 0.75f ? v.Depth.X : v.Depth.Y) > 0f)
                    faces.AddRange(tri.Select(v => v.Position));
            }
            return faces.ToArray();
        }

        public ArrayMesh ToMesh()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = Vertices.Select(v => v.Position).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = Vertices.Select(_ => Vector3.Up).ToArray();
            arrays[(int)Mesh.ArrayType.Tangent] = Vertices.SelectMany(v => new[] { v.Flow.X, v.Flow.Y, v.Flow.Z, 1f }).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = Vertices.Select(v => v.Uv).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV2] = Vertices.Select(v => v.Depth).ToArray();
            arrays[(int)Mesh.ArrayType.Color] = Vertices.Select(v => v.Look).ToArray();
            arrays[(int)Mesh.ArrayType.Custom0] = Vertices.SelectMany(v => new[] { v.Sky.X, v.Sky.Y, v.Sky.Z, v.Sky.W }).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = Indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));
            return mesh;
        }

        private int Add(List<Vertex> pool, int pooled)
        {
            Vertices.Add(pool[pooled]);
            return _from[pooled] = Vertices.Count - 1;
        }
    }
}
