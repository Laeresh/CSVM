using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The rail line drawn (<see cref="GeneratedRail"/>), cut into the world's 1,024 m cells that share one vertex pool. A ribbon
/// of ballast, ties and rails lies at the formation's height, with earthwork skirts to the ground and each siding
/// beside it. Each creek bridge is a deck girder on stone piers between stone abutments. Its shader fades the ties
/// into the track's along-averaged picture by a pixel's footprint, so the regular ties never shimmer. Each cell's
/// triangles are a collider tagged as the ground. Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedTrack.cs.
/// </summary>
public sealed partial class GeneratedTrack : Node3D
{
    /// <summary>Metres between telegraph poles, which stand at odd multiples of half this along the line.</summary>
    internal const float PoleSpacing = 45f;

    /// <summary>The ballast crest's height over the formation, where a car's wheels stand.</summary>
    internal const float CrestHeight = 0.35f;

    // The track picture's metres across (its u) and along (one repeat of four ties); rail_textures.py draws them.
    private const float TextureAcross = 8f, TextureAlong = 2.2f;

    // The ballast crest's half width over the formation, and its toe's half width.
    private const float Crest = 1.9f, Toe = 2.9f;

    // Metres from the middle to each rail's head (half the 1.435 m gauge and half a head).
    private const float RailOffset = 0.7525f;

    // Half a rail head's width, metres: the diverging rails drawn over a turnout's shared ballast.
    private const float RailHead = 0.05f;

    // Metres out from the middle the poles stand on the side away from the river, and how far they are drawn.
    private const float PoleOffset = 11f, PoleRange = 1500f;

    // Metres a pole keeps off the middle of a road over the rail: the road's paint and a metre.
    private const float PoleRoadKeep = 4.5f;

    // Past an abutment's pier line its quarter cone's rows: their spacing and count, and their crest's offset from the
    // middle, outside the deck's spandrels. The end fill's crest lies FillUnder under the formation, beneath the abutment's own ballast.
    private const float ConeStep = 8f, ConeOffset = 5.5f, FillUnder = 0.05f;
    private const int ConeSteps = 12;

    // Metres a skirt column past the ground's meeting runs under it. A shallower sink lets the 16 m chords between columns
    // rise through the 64 m ground's creases, a sawtooth of skirt along the toe.
    private const float Sunk = 1f;

    // A worn rail head's steel, as the track picture draws it: the diverging rails over a turnout.
    private static readonly Color RailSteel = new(0.34f, 0.32f, 0.3f);

    // Metres past the formation's edge the earthwork skirt's columns stand.
    private static readonly float[] SkirtRuns = { 0f, 2f, 5f, 9f, 14f, 20f, 28f, GeneratedRail.Skirt };

    // The rows of a built viaduct's end fill, metres into its span from the deck's end, to the abutment's pier line.
    private static readonly float[] ConeRows = { 0f, 6.5f, 13f, 19.5f, SetPieceKit.AbutmentBack };

    // Rough dressed stone of the bridges' piers and abutments, and the near-black rusted steel of the girders.
    private static readonly Color Stone = new(0.24f, 0.22f, 0.19f), Steel = new(0.075f, 0.06f, 0.05f), Timber = new(0.12f, 0.09f, 0.07f);

    private readonly ShaderMaterial _material;

    private GeneratedTrack(IReadOnlyDictionary<(int, int), Piece> pieces, IReadOnlyDictionary<(int, int), List<Transform3D>> poles, ShaderMaterial material)
    {
        Name = "generated_track";
        _material = material;
        foreach (var ((cx, cz), piece) in pieces.OrderBy(p => p.Key))
        {
            AddChild(new MeshInstance3D
            {
                Name = $"track_{cx}_{cz}",
                Mesh = piece.ToMesh(),
                MaterialOverride = _material,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            });
            var body = new StaticBody3D { Name = $"track_col_{cx}_{cz}" };
            body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = piece.Collider(), BackfaceCollision = true } });
            body.SetMeta(BuiltNode.SurfaceIdMeta, SurfaceRegistry.Default);
            AddChild(body);
        }
        var pole = PoleMesh();
        foreach (var ((cx, cz), list) in poles.OrderBy(p => p.Key))
        {
            var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = pole, InstanceCount = list.Count };
            for (int k = 0; k < list.Count; k++)
                multi.SetInstanceTransform(k, list[k]);
            AddChild(new MultiMeshInstance3D
            {
                Name = $"poles_{cx}_{cz}",
                Multimesh = multi,
                MaterialOverride = _material,
                GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                VisibilityRangeEnd = PoleRange,
            });
        }
    }

    /// <summary>The rail line of a generated world, null over a world with none or a profile that names no track picture.</summary>
    public static GeneratedTrack? Create(GameZ gamez)
    {
        if (gamez.Generated() is not { Lines.Rail: { } rail } grid || grid.Profile.Lines.RailTexture.Length == 0)
            return null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var pieces = Build(grid);
        ImageTexture? Load(string stem) => Mipmapped($"{GeneratedWorld.TextureFolder}/{stem}.png.bin");
        string name = grid.Profile.Lines.RailTexture;
        var poles = Poles(grid);
        // The slopes take the ground's own picture and normal map, from the folder the ground reads, so they match it.
        ImageTexture? Ground(string stem) => Mipmapped($"{GeneratedWorld.GroundFolder}{stem}.png.bin");
        string sand = grid.Profile.Grounds.Sand.Texture;
        var track = new GeneratedTrack(pieces, poles, Material(Load(name), Load(name + "_far"), Ground(sand), Ground(sand + "_normal"), grid.Profile.Lines.RailDetail));
        int verts = pieces.Values.Sum(p => p.Vertices.Count), tris = pieces.Values.Sum(p => p.Indices.Count / 3);
        Log.Info("world", $"generated track: {rail.Line.Points[^1].Along:F0} m, {rail.Bridges.Count} bridges, {rail.Sidings.Count} sidings, {rail.Viaducts.Count} viaducts and {rail.Tunnels.Count} tunnels unbuilt, {poles.Values.Sum(p => p.Count)} poles, {pieces.Count} cells, {verts} vertices, {tris} triangles, ms={watch.ElapsedMilliseconds}");
        return track;
    }

    /// <summary>The track's pieces by 1,024 m cell: the main line's ribbon and skirts, the sidings and the bridges.</summary>
    internal static Dictionary<(int, int), Piece> Build(GeneratedWorld.Grid grid)
    {
        var pieces = new Dictionary<(int, int), Piece>();
        if (grid.Lines?.Rail is not { } rail)
            return pieces;
        var pool = new List<Vertex>();
        AddLine(pieces, pool, grid, rail);
        foreach (var siding in rail.Sidings)
            AddSiding(pieces, pool, grid, rail, siding);
        foreach (var bridge in rail.Bridges)
            AddBridge(pieces, pool, grid, rail, bridge);
        return pieces;
    }

    /// <summary>The telegraph poles by 1,024 m cell, one every PoleSpacing metres beside the built track. They stand on the
    /// ground on the side away from the river it runs beside, or on one seeded side across open country. None stand on a bridge, a viaduct, in a
    /// tunnel or in a road over the rail.</summary>
    internal static Dictionary<(int, int), List<Transform3D>> Poles(GeneratedWorld.Grid grid)
    {
        var cells = new Dictionary<(int, int), List<Transform3D>>();
        if (grid.Lines?.Rail is not { } rail)
            return cells;
        var river = grid.Profile.Lines.RailRoute == BiomeProfile.LineTune.OpenRoute ? null : grid.Lines.River;
        // On open country the poles keep one seeded side of the line.
        float open = grid.Hash(grid.Seed, 6, 850) < 0.5f ? -1f : 1f;
        for (float a = 0.5f * PoleSpacing; a < rail.Line.Points[^1].Along; a += PoleSpacing)
        {
            if (rail.Unbuilt(a) || rail.Bridges.Any(b => a > b.From - 6f && a < b.To + 6f))
                continue;
            var (at, _, dir, side) = Frame(rail, a);
            float s = river == null ? open : grid.Lines.NearestOn(river, at.X, at.Y) is { } r && (at - r.Point.At).Dot(side) < 0f ? -1f : 1f;
            var p = at + (side * s * PoleOffset);
            if (GeneratedSettlements.TrackNear(grid, p, PoleRoadKeep))
                continue;
            var basis = new Basis(new Vector3(side.X, 0f, side.Y), Vector3.Up, new Vector3(-dir.X, 0f, -dir.Y));
            var cell = Cell(grid, p);
            if (!cells.TryGetValue(cell, out var list))
                cells[cell] = list = new List<Transform3D>();
            list.Add(new Transform3D(basis, new Vector3(p.X, grid.HeightAt(p.X, p.Y) - 0.4f, p.Y)));
        }
        return cells;
    }

    // A telegraph pole 8 m over the ground with two crossarms across the line, weathered timber.
    private static ArrayMesh PoleMesh()
    {
        var piece = new Piece();
        var pool = new List<Vertex>();
        var wood = new Color(0.2f, 0.16f, 0.12f);
        LocalBox(piece, pool, new Vector3(-0.13f, 0f, -0.13f), new Vector3(0.13f, 8.4f, 0.13f), wood);
        LocalBox(piece, pool, new Vector3(-1.1f, 7.8f, -0.07f), new Vector3(1.1f, 7.95f, 0.08f), wood);
        LocalBox(piece, pool, new Vector3(-0.8f, 7.2f, -0.07f), new Vector3(0.8f, 7.35f, 0.08f), wood);
        return piece.ToMesh();
    }

    // An axis-aligned box from min to max in plain colour, each face with its own normal.
    private static void LocalBox(Piece piece, List<Vertex> pool, Vector3 min, Vector3 max, Color colour)
    {
        Vector3 P(float x, float y, float z) => new(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);
        var faces = new (Vector3 N, Vector3[] C)[]
        {
            (Vector3.Up, new[] { P(0, 1, 0), P(0, 1, 1), P(1, 1, 1), P(1, 1, 0) }),
            (Vector3.Left, new[] { P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0) }),
            (Vector3.Right, new[] { P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1) }),
            (Vector3.Forward, new[] { P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), P(1, 0, 0) }),
            (Vector3.Back, new[] { P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1) }),
        };
        foreach (var (n, c) in faces)
        {
            int first = pool.Count;
            foreach (var v in c)
                pool.Add(new Vertex(v, n, Vector2.Zero, new Vector2(2f, 0f), colour));
            piece.AddQuad(pool, new[] { first, first + 1, first + 2, first + 3 });
        }
    }

    // The 1,024 m cell a world point lies in.
    private static (int, int) Cell(GeneratedWorld.Grid grid, Vector2 p) =>
        ((int)MathF.Floor((p.X - grid.Centre.X + grid.HalfExtent) / GeneratedWorld.ChunkMetres), (int)MathF.Floor((p.Y - grid.Centre.Y + grid.HalfExtent) / GeneratedWorld.ChunkMetres));

    private static Piece PieceAt(Dictionary<(int, int), Piece> pieces, (int, int) cell) =>
        pieces.TryGetValue(cell, out var piece) ? piece : pieces[cell] = new Piece();

    // The line's frame at metres along: its middle, the formation's height, the direction and the normal to the +1 side.
    private static (Vector2 At, float Y, Vector2 Dir, Vector2 Side) Frame(GeneratedRail rail, float along)
    {
        var p = GeneratedLines.At(rail.Line, along);
        return (p.At, p.Water, p.Direction, new Vector2(-p.Direction.Y, p.Direction.X));
    }

    // The main line: a row at every point and at each bridge's and span's ends. A segment in an unbuilt span is left out,
    // and one on a bridge keeps only the ballast's crest, which the bridge's deck carries. A built viaduct's deck carries
    // the whole ribbon between its parapets, with no skirts.
    private static void AddLine(Dictionary<(int, int), Piece> pieces, List<Vertex> pool, GeneratedWorld.Grid grid, GeneratedRail rail)
    {
        float end = rail.Line.Points[^1].Along;
        var stops = rail.Line.Points.Select(p => p.Along)
            .Concat(rail.Bridges.SelectMany(b => new[] { b.From, b.To }))
            .Concat(rail.Viaducts.Concat(rail.Tunnels).SelectMany(s => new[] { s.From, s.To }))
            .Where(a => a >= 0f && a <= end).Distinct().OrderBy(a => a).ToList();
        bool OnBridge(float a) => rail.Bridges.Any(b => a > b.From && a < b.To);
        bool OnDeck(float a) => rail.Viaducts.Any(s => s.Pieces != null && a > s.From && a < s.To);
        float half = rail.HalfWidth;
        var track = new[] { -half, -Toe, -Crest, Crest, Toe, half };
        var crest = new[] { -Crest, Crest };
        int[]? Row(float along, float[] cols, bool skirts)
        {
            var (at, y, dir, side) = Frame(rail, along);
            int first = pool.Count;
            foreach (float o in cols)
                pool.Add(TrackVertex(at, y, dir, side, o, MathF.Abs(o) <= Crest ? CrestHeight : MathF.Abs(o) >= half ? 0f : CrestHeight * (Toe - MathF.Abs(o)) / (Toe - Crest), along));
            if (!skirts)
                return new[] { first };
            int left = pool.Count;
            AddSkirt(pool, grid, at, y, side, -1f, half);
            int right = pool.Count;
            AddSkirt(pool, grid, at, y, side, 1f, half);
            return new[] { first, left, right };
        }
        for (int k = 0; k + 1 < stops.Count; k++)
        {
            float a = stops[k], b = stops[k + 1], mid = 0.5f * (a + b);
            bool deck = OnDeck(mid);
            if (rail.Unbuilt(mid) && !deck)
                continue;
            bool bridge = OnBridge(mid), skirts = !bridge && !deck;
            var cols = bridge ? crest : track;
            var (ra, rb) = (Row(a, cols, skirts)!, Row(b, cols, skirts)!);
            var piece = PieceAt(pieces, Cell(grid, Frame(rail, mid).At));
            Strip(piece, pool, ra[0], rb[0], cols.Length);
            if (skirts)
            {
                // The left skirt runs outward to the -1 side, so its columns are wound the other way round. A skirt triangle
                // wholly under the ground is left out: its 16 m chords cross the 64 m ground's creases and would show through.
                bool Shows(int[] q) => q.Any(c => pool[c].Position.Y > grid.HeightAt(pool[c].Position.X, pool[c].Position.Z));
                Strip(piece, pool, ra[1], rb[1], SkirtRuns.Length, reverse: true, Shows);
                Strip(piece, pool, ra[2], rb[2], SkirtRuns.Length, keep: Shows);
            }
        }

        // A built viaduct's fill runs on at the formation between its wing walls to the abutment's pier line, its sides
        // falling at the skirt's slope. Past the pier line it wraps the abutment's face as a quarter cone down toward the river.
        foreach (var s in rail.Viaducts.Where(s => s.Pieces != null))
        {
            var mid = Frame(rail, 0.5f * (s.From + s.To)).At;
            float water = grid.Lines!.River is { } river && grid.Lines.NearestOn(river, mid.X, mid.Y) is { } w ? w.Point.Water : float.MinValue;
            bool Shows(int[] q) => q.Any(c => pool[c].Position.Y > Math.Max(water, grid.HeightAt(pool[c].Position.X, pool[c].Position.Z)));
            foreach (var (deckEnd, inward) in new[] { (s.From, 1f), (s.To, -1f) }.Where(e => s.Abutted(e.Item2 > 0f)))
            {
                int[]? last = null;
                var rows = ConeRows.Concat(Enumerable.Range(1, ConeSteps).Select(k => SetPieceKit.AbutmentBack + (k * ConeStep)))
                    .Where(e => e <= 0.5f * (s.To - s.From));
                foreach (float e in rows)
                {
                    var (at, y, _, side) = Frame(rail, deckEnd + (inward * e));
                    float past = Math.Max(e - SetPieceKit.AbutmentBack, 0f), top = y - FillUnder - (past / 1.5f);
                    float offset = past > 0f ? ConeOffset : half;
                    int left = pool.Count;
                    foreach (float sign in new[] { -1f, 1f })
                        AddSkirt(pool, grid, at, top, side, sign, offset);
                    var row = new[] { left, left + SkirtRuns.Length };
                    if (last != null)
                    {
                        // Wound as the line's skirts are, the far end's rows run back toward the deck.
                        var (a, b) = inward > 0f ? (last, row) : (row, last);
                        var piece = PieceAt(pieces, Cell(grid, at));
                        Strip(piece, pool, a[0], b[0], SkirtRuns.Length, reverse: true, Shows);
                        Strip(piece, pool, a[1], b[1], SkirtRuns.Length, keep: Shows);
                        // The crest between the two sides, under the ribbon and on under the first arch. A slot left
                        // there opens through the bank.
                        foreach (var t in new[] { new[] { a[0], b[0], b[1] }, new[] { a[0], b[1], a[1] } }.Where(Shows))
                            piece.AddTriangle(pool, t);
                    }
                    last = row;
                    if (pool[left].Position.Y < Math.Max(water, grid.HeightAt(pool[left].Position.X, pool[left].Position.Z)))
                        break;
                }
            }
        }
    }

    // A skirt from the formation's edge over SkirtRuns, down at 2 in 3 to filled ground or up at 1 in 1 to cut ground.
    // Past where it meets the ground it runs Sunk under it, the last column further under. It draws the ground picture in the
    // ground's own tone (GeneratedWorld.Shade), times the profile's fill or cut factor.
    private static void AddSkirt(List<Vertex> pool, GeneratedWorld.Grid grid, Vector2 at, float y, Vector2 side, float sign, float half)
    {
        // A fill deeper than the runs reach at 2 in 3 stretches them until the slope meets the ground, so no column drops sheer.
        float stretch = MathF.Round(4f * (grid.Lines!.Rail!.SkirtReach(grid.HeightAt, at, y, side * sign) - half) / GeneratedRail.Skirt) / 4f;
        var runs = SkirtRuns.Select(r => r * stretch).ToArray();
        float Ground(float r) => grid.HeightAt(at.X + (side.X * sign * (half + r)), at.Y + (side.Y * sign * (half + r)));
        bool Met(float r) => Ground(r) < y ? y - (r / 1.5f) <= Ground(r) : y + r >= Ground(r);
        // The last column short of the ground moves out along the slope to where it meets it. Left where it stood, each row
        // meets the ground between different columns, and the quads between rows draw the toe as a sawtooth.
        int m = Array.FindIndex(runs, Met);
        if (m >= 2)
        {
            float lo = runs[m - 1], hi = runs[m];
            for (int i = 0; i < 8; i++)
            {
                float mid = 0.5f * (lo + hi);
                (lo, hi) = Met(mid) ? (lo, mid) : (mid, hi);
            }
            runs[m - 1] = lo;
        }
        for (int c = 0; c < runs.Length; c++)
        {
            float r = runs[c];
            var p = at + (side * sign * (half + r));
            float g = grid.HeightAt(p.X, p.Y);
            float h = r == 0f ? y : g < y ? Math.Max(g - Sunk, y - (r / 1.5f)) : Math.Min(g - Sunk, y + r);
            h = c == runs.Length - 1 ? Math.Min(h, g - Sunk - 0.2f) : h;
            var k = grid.Profile.Lines.RailSkirt;
            // The ground's own shade, sun term included, in sRGB, so a bank wears the colour of the ground it stands on. The
            // shoulder's profile colour is a linear factor, carried in sRGB the same way.
            var tone = GeneratedWorld.Shade(grid, new Vector3(p.X, h, p.Y), GroundNormal(grid, p.X, p.Y));
            int f = g > y + 0.5f ? 6 : 3;
            var tint = SkirtRuns[c] * stretch <= 2f ? new Color(Srgb(k[0]), Srgb(k[1]), Srgb(k[2])) : new Color(tone.R * k[f], tone.G * k[f + 1], tone.B * k[f + 2]);
            // The ground picture top-down at the ground's own metres, as the ground's UV is, so the bank's toe shows no seam.
            var uv = (p / GeneratedWorld.MetresPerRepeat) + GeneratedWorld.GroundUvOffset;
            pool.Add(new Vertex(new Vector3(p.X, h, p.Y), Vector3.Up, uv, new Vector2(1f, 0f), tint));
        }
    }

    // The ground's normal under a point, by the rule the ground's own vertices take (GeneratedWorld.GroundNormal).
    private static Vector3 GroundNormal(GeneratedWorld.Grid grid, float x, float z)
    {
        const float D = GeneratedWorld.MeshMetres;
        return GeneratedWorld.GroundNormal(grid.HeightAt(x - D, z), grid.HeightAt(x + D, z), grid.HeightAt(x, z - D), grid.HeightAt(x, z + D));
    }

    // A linear factor as the sRGB value the shader's 2.2 power turns back into it.
    private static float Srgb(float linear) => MathF.Pow(linear, 1f / 2.2f);

    private static Vertex TrackVertex(Vector2 at, float y, Vector2 dir, Vector2 side, float o, float dy, float along)
    {
        var p = at + (side * o);
        var carry = new Color((0.5f * side.X) + 0.5f, 0.5f + (o / TextureAcross), (0.5f * side.Y) + 0.5f);
        return new Vertex(new Vector3(p.X, y + dy, p.Y), Vector3.Up, new Vector2(0.5f + (o / TextureAcross), along), Vector2.Zero, carry);
    }

    // Quads between two rows of `cols` columns from pool indices a and b. With `keep`, each triangle that passes it.
    private static void Strip(Piece piece, List<Vertex> pool, int a, int b, int cols, bool reverse = false, Func<int[], bool>? keep = null)
    {
        for (int c = 0; c + 1 < cols; c++)
        {
            var q = new[] { a + c, b + c, b + c + 1, a + c + 1 };
            q = reverse ? new[] { q[0], q[3], q[2], q[1] } : q;
            if (keep == null)
            {
                piece.AddQuad(pool, q);
                continue;
            }
            foreach (var t in new[] { new[] { q[0], q[1], q[2] }, new[] { q[0], q[2], q[3] } }.Where(keep))
            {
                piece.AddTriangle(pool, t);
            }
        }
    }

    // A siding's track beside the main line, its offset easing out over each turnout from a switch at each end. Where its
    // ballast overlaps the main line's crest it lies a little under it. There its two rails are drawn over the shared ballast.
    private static void AddSiding(Dictionary<(int, int), Piece> pieces, List<Vertex> pool, GeneratedWorld.Grid grid, GeneratedRail rail, GeneratedRail.Siding s)
    {
        float Offset(float a) => GeneratedRail.SidingOffset * Mathf.SmoothStep(0f, 1f, (a - s.From) / GeneratedRail.Turnout) * Mathf.SmoothStep(0f, 1f, (s.To - a) / GeneratedRail.Turnout);
        var cols = new[] { -Toe, -Crest, Crest, Toe };
        int? last = null;
        for (float a = s.From; a <= s.To; a += 8f)
        {
            float o = Offset(a);
            var (at, y, dir, side) = Frame(rail, a);
            // Under the main crest while the siding's crest overlaps it, so the main line's ties show at the switch.
            float dy = Mathf.Lerp(-0.1f, 0.02f, Mathf.SmoothStep(2.8f, 3.8f, o));
            int row = pool.Count;
            foreach (float c in cols)
            {
                var v = TrackVertex(at + (side * s.Side * o), y + dy, dir, side, c, MathF.Abs(c) <= Crest ? CrestHeight : 0f, a);
                pool.Add(v);
            }
            if (last is { } prev)
                Strip(PieceAt(pieces, Cell(grid, at)), pool, prev, row, cols.Length);
            last = row;
        }

        // The diverging rails over the main line's crest, every 2 m through each turnout.
        foreach (float start in new[] { s.From, s.To - GeneratedRail.Turnout })
        {
            foreach (float r in new[] { -RailOffset, RailOffset })
            {
                int? prev = null;
                for (float a = start; a <= start + GeneratedRail.Turnout; a += 2f)
                {
                    float o = (s.Side * Offset(a)) + r;
                    if (MathF.Abs(o) > Crest + 0.1f)
                    {
                        prev = null;
                        continue;
                    }
                    var (at, y, _, side) = Frame(rail, a);
                    int row = pool.Count;
                    foreach (float w in new[] { -RailHead, RailHead })
                    {
                        var p = at + (side * (o + w));
                        pool.Add(new Vertex(new Vector3(p.X, y + CrestHeight + 0.04f, p.Y), Vector3.Up, Vector2.Zero, new Vector2(2f, 0f), RailSteel));
                    }
                    if (prev is { } before)
                        Strip(PieceAt(pieces, Cell(grid, at)), pool, before, row, 2);
                    prev = row;
                }
            }
        }
    }

    // A 1930s deck plate girder bridge: an open timber deck under the track and two riveted plate girders under the rails.
    // The girders are a tenth of the span deep. Battered stone piers stand at the joints and an abutment at each end, down past the ground.
    private static void AddBridge(Dictionary<(int, int), Piece> pieces, List<Vertex> pool, GeneratedWorld.Grid grid, GeneratedRail rail, GeneratedRail.Bridge b)
    {
        var piece = PieceAt(pieces, Cell(grid, Frame(rail, 0.5f * (b.From + b.To)).At));
        float span = (b.To - b.From) / b.Spans, depth = Math.Max(0.1f * span, 0.9f), under = -0.2f - depth;
        float Ground(float a, float o)
        {
            var (at, _, _, side) = Frame(rail, a);
            var p = at + (side * o);
            return grid.HeightAt(p.X, p.Y);
        }
        for (int k = 0; k < b.Spans; k++)
        {
            float a0 = b.From + (k * span), a1 = a0 + span;
            Box(piece, pool, rail, a0, a1, -1.6f, 1.6f, CrestHeight - 0.05f, -0.2f, Timber);
            Box(piece, pool, rail, a0 + 0.15f, a1 - 0.15f, -1.0f, -0.7f, -0.2f, under, Steel);
            Box(piece, pool, rail, a0 + 0.15f, a1 - 0.15f, 0.7f, 1.0f, -0.2f, under, Steel);
        }
        for (int k = 1; k < b.Spans; k++)
        {
            float a = b.From + (k * span);
            float low = Math.Min(Ground(a, -3f), Ground(a, 3f)) - 2f - Frame(rail, a).Y, mid = 0.5f * (under + low);
            Box(piece, pool, rail, a - 0.7f, a + 0.7f, -1.9f, 1.9f, under, mid, Stone);
            Box(piece, pool, rail, a - 1.0f, a + 1.0f, -2.6f, 2.6f, mid, low, Stone);
        }
        foreach (var (a0, a1) in new[] { (b.From - 3f, b.From + 0.4f), (b.To - 0.4f, b.To + 3f) })
        {
            float a = 0.5f * (a0 + a1);
            float low = Math.Min(Ground(a, -4f), Ground(a, 4f)) - 2f;
            Box(piece, pool, rail, a0, a1, -4f, 4f, -0.2f, low - Frame(rail, a).Y, Stone);
        }
    }
    // A box in the line's frame from a0 to a1 along, o0 to o1 across, top and bottom over the formation at its middle.
    private static void Box(Piece piece, List<Vertex> pool, GeneratedRail rail, float a0, float a1, float o0, float o1, float top, float bottom, Color colour)
    {
        var (at, y, dir, side) = Frame(rail, 0.5f * (a0 + a1));
        float h0 = 0.5f * (a1 - a0);
        Vector3 P(float a, float o, float dy)
        {
            var q = at + (dir * a) + (side * o);
            return new Vector3(q.X, y + dy, q.Y);
        }
        var d3 = new Vector3(dir.X, 0f, dir.Y);
        var s3 = new Vector3(side.X, 0f, side.Y);
        var faces = new (Vector3 N, Vector3[] C)[]
        {
            (Vector3.Up, new[] { P(-h0, o0, top), P(h0, o0, top), P(h0, o1, top), P(-h0, o1, top) }),
            (Vector3.Down, new[] { P(-h0, o0, bottom), P(-h0, o1, bottom), P(h0, o1, bottom), P(h0, o0, bottom) }),
            (-s3, new[] { P(-h0, o0, bottom), P(h0, o0, bottom), P(h0, o0, top), P(-h0, o0, top) }),
            (s3, new[] { P(-h0, o1, bottom), P(-h0, o1, top), P(h0, o1, top), P(h0, o1, bottom) }),
            (-d3, new[] { P(-h0, o0, bottom), P(-h0, o0, top), P(-h0, o1, top), P(-h0, o1, bottom) }),
            (d3, new[] { P(h0, o0, bottom), P(h0, o1, bottom), P(h0, o1, top), P(h0, o0, top) }),
        };
        foreach (var (n, c) in faces)
        {
            int first = pool.Count;
            foreach (var v in c)
                pool.Add(new Vertex(v, n, Vector2.Zero, new Vector2(2f, 0f), colour));
            piece.AddQuad(pool, new[] { first, first + 1, first + 2, first + 3 });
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

    private static ShaderMaterial Material(Texture2D? track, Texture2D? far, Texture2D? ground, Texture2D? normal, float detail)
    {
        string code = ShaderCode();
        ShaderCensus.Note(code);
        var material = new ShaderMaterial { Shader = new Shader { Code = code } };
        material.SetShaderParameter("rail_detail", detail);
        if (track != null)
            material.SetShaderParameter("track_tex", track);
        if (far != null)
            material.SetShaderParameter("far_tex", far);
        if (ground != null)
            material.SetShaderParameter("ground_tex", ground);
        if (normal != null)
            material.SetShaderParameter("ground_normal_tex", normal);
        return material;
    }

    private static string F(float v) => v.ToString("0.0#####", System.Globalization.CultureInfo.InvariantCulture);

    // The track's shader. UV2.x picks the part: 0 the track picture, 1 a skirt in the ground picture tinted by COLOR, 2 a
    // bridge's plain COLOR. The ties fade into the along-averaged picture as a pixel's footprint grows past a fifth of
    // their spacing, and the rails' worn tops shine near.
    private static string ShaderCode()
    {
        bool shadows = ShadowQualitySetting.TerrainShadows;
        return $@"shader_type spatial;
render_mode cull_disabled;
{ShaderText.AtmosphereInclude}
{ShaderText.MipBiasInclude}
{(shadows ? ShaderText.TerrainShadowInclude : "")}
uniform sampler2D track_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D far_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D ground_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D ground_normal_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform float rail_detail = 0.0;
varying vec3 v_world;
{ShaderText.FineDetailFunction}

void vertex() {{
    // Not in the sun's orthographic shadow pass, whose metres a pixel would widen the shadow 12 times.
    if (UV2.x < 0.5 && PROJECTION_MATRIX[3][3] < 0.5) {{
        // The track widens with distance so its dark middle stays over a pixel wide, as a map's line is held. COLOR
        // carries the side vector (r, b) and the offset across (g); the widened edge lifts over the shoulder's ground.
        float mpp = max(-(MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).z, 0.0) * 2.0 / (PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y);
        float grow = clamp(1.3 * mpp / {F(Crest)}, 1.0, 12.0) - 1.0;
        float o = (COLOR.g - 0.5) * {F(TextureAcross)};
        VERTEX.xz += (vec2(COLOR.r, COLOR.b) * 2.0 - 1.0) * o * grow;
        VERTEX.y += grow * (0.25 * abs(o) + 0.2);
    }}
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}}

void fragment() {{
    // Plain parts give their colour as sRGB, and so does the skirt its tint on the ground picture.
    // Clamped: a far turnout rail is a sliver MSAA shades outside, where COLOR extrapolates below 0 and pow gives a NaN.
    vec3 tint = clamp(COLOR.rgb, 0.0, 1.0);
    vec3 col = pow(tint, vec3(2.2));
    float metal = 0.0;
    if (UV2.x < 0.5) {{
        // Metres a pixel spans along the track or across it, whichever is more: the ties' spacing must stay several pixels.
        float foot = max(length(vec2(dFdx(UV.y), dFdy(UV.y))), {F(TextureAcross)} * length(vec2(dFdx(UV.x), dFdy(UV.x))));
        float ties = 1.0 - smoothstep(0.05, 0.13, foot);
        vec4 t_far = texture(far_tex, vec2(UV.x, 0.5));
        vec4 t_near = ties > 0.0 ? texture(track_tex, vec2(UV.x, UV.y / {F(TextureAlong)})) : t_far;
        vec4 t = mix(t_far, t_near, ties);
        col = t.rgb;
        metal = t.a * ties;

        // The rails as two crisp lines out past 300 m: never thinner than a pixel, their brightness kept by their coverage.
        float across = (UV.x - 0.5) * {F(TextureAcross)};
        float fw = max(fwidth(across), 1e-4);
        float d = abs(abs(across) - {F(RailOffset)});
        float rail = (1.0 - smoothstep(0.5 * max(0.07, fw), 0.5 * max(0.07, fw) + fw, d)) * clamp(0.12 / fw, 0.0, 1.0) * (1.0 - smoothstep(0.3, 0.6, fw)) * (1.0 - ties);
        col = mix(col, vec3(0.6, 0.58, 0.55), rail);
        metal = max(metal, rail);
    }} else if (UV2.x < 1.5) {{
        // UV is the ground's own (AddSkirt). The tone is the ground's shade in sRGB, as its vertex colour is, so the bank
        // wears the meadow's colour. The light alone reads the bank's own slope.
        vec2 m = UV;
        col = texture(ground_tex, m).rgb * pow(tint, vec3(2.2)) * csky_fine_detail(ground_tex, m, rail_detail, length(v_world - CAMERA_POSITION_WORLD));
    }}
    ALBEDO = col;
    // The ground's normal map on the slopes, outside the branches as its screen derivatives need; other parts keep theirs.
    vec3 flat_normal = NORMAL;
{ShaderText.GroundNormalBump}
    NORMAL = abs(UV2.x - 1.0) < 0.5 ? NORMAL : flat_normal;
    ROUGHNESS = mix(0.95, 0.3, metal);
    METALLIC = 0.7 * metal;
    SPECULAR = 0.5;
    vec3 world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    FOG = vec4(csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_amount(world, CAMERA_POSITION_WORLD));" + (shadows ? @"
    AO = csky_cloud_ao(v_world);
    EMISSION = ALBEDO * csky_gi_ambient_fill * csky_cloud_ao(v_world);" : @"
    EMISSION = ALBEDO * csky_gi_ambient_fill;") + @"
}
" + (shadows ? ShaderText.TerrainShadowLight("csky_terrain_sun(v_world)", 0.5f, "v_world") : "");
    }

    /// <summary>One track vertex: its place and normal, Uv (the picture's across and metres along), Part (UV2: 0 track, 1
    /// skirt, 2 plain) and its colour.</summary>
    internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 Uv, Vector2 Part, Color Colour);

    /// <summary>One cell's track: its vertices and triangles. A quad's corners are copied in from the pool it was built over.</summary>
    internal sealed class Piece
    {
        private readonly Dictionary<int, int> _from = new();

        public List<Vertex> Vertices { get; } = new();

        public List<int> Indices { get; } = new();

        /// <summary>Adds a quad over pool vertices, wound round, as two triangles.</summary>
        public void AddQuad(List<Vertex> pool, int[] corners)
        {
            var local = corners.Select(c => _from.TryGetValue(c, out int i) ? i : Add(pool, c)).ToArray();
            Indices.AddRange(new[] { local[0], local[1], local[2], local[0], local[2], local[3] });
        }

        public void AddTriangle(List<Vertex> pool, int[] corners) =>
            Indices.AddRange(corners.Select(c => _from.TryGetValue(c, out int i) ? i : Add(pool, c)));

        /// <summary>Every triangle, as collision faces.</summary>
        public Vector3[] Collider() => Indices.Select(i => Vertices[i].Position).ToArray();

        public ArrayMesh ToMesh()
        {
            var normals = Smoothed();
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = Vertices.Select(v => v.Position).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.TexUV] = Vertices.Select(v => v.Uv).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV2] = Vertices.Select(v => v.Part).ToArray();
            arrays[(int)Mesh.ArrayType.Color] = Vertices.Select(v => v.Colour).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = Indices.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }

        // A ribbon vertex's normal from the faces round it, turned up; a box keeps its face's own.
        internal Vector3[] Smoothed()
        {
            var sum = new Vector3[Vertices.Count];
            for (int k = 0; k < Indices.Count; k += 3)
            {
                var (a, b, c) = (Vertices[Indices[k]].Position, Vertices[Indices[k + 1]].Position, Vertices[Indices[k + 2]].Position);
                var n = (b - a).Cross(c - a);
                n = n.Y < 0f ? -n : n;
                for (int m = 0; m < 3; m++)
                    sum[Indices[k + m]] += n;
            }
            return Vertices.Select((v, i) => v.Part.X > 1.5f || sum[i].LengthSquared() < 1e-8f ? v.Normal : sum[i].Normalized()).ToArray();
        }

        private int Add(List<Vertex> pool, int pooled)
        {
            Vertices.Add(pool[pooled]);
            return _from[pooled] = Vertices.Count - 1;
        }
    }
}
