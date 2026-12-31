using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.City;

/// <summary>
/// The low dressing on the Enhanced city's block floor (<see cref="CityGround"/>), drawn while <see cref="CityModels.On"/>
/// and never solid. Each floor variant's layout gives its slots: walls and fences on its lines, hedges and trees in its
/// gardens and lawns. Sheds, cars and ash cans stand in its yards, courts and alley, benches in its gardens. A block
/// stands the slots of the variant the world shader draws there (<see cref="CityGround.Pick"/>), each kept by a roll of
/// its block. A suburb layout (<see cref="VariantLayout.Parcels"/>) names its own trees, one cell a tree, and
/// stands cars on some driveways and garages on some pads. The <c>gd_</c> kinds
/// draw as the blocks do through <see cref="CityModels"/>' materials, the trees through <see cref="VegetationModels"/>',
/// all built on the first follow with the city on.
/// </summary>
public sealed class CityDressing
{
    /// <summary>TUNE. The edge of the square cells the instances are cut into, one node per cell and mesh. Every node
    /// costs cull time whether drawn or not, and the fades are short, so a cell holds a few blocks.</summary>
    public const float CellM = 512f;

    /// <summary>TUNE. The far meshes' cells: they reach as far as the blocks do, so a cell holds more of them, one node
    /// per kind.</summary>
    public const float FarCellM = 1024f;

    /// <summary>The tree's species name, read through <see cref="VegetationModels.ForMean"/>.</summary>
    public const string Tree = "citytree";

    // TUNE. The keep shares of a slot per block: hedge runs (a whole garden edge), trees, sheds, cars, ash cans, benches.
    private const float HedgeKeep = 0.5f, TreeKeep = 0.6f, ShedKeep = 0.4f, CarKeep = 0.25f, CansKeep = 0.35f, BenchKeep = 0.4f;

    // TUNE. Slot spacing: trees on a jittered grid, cars along a parking side.
    private const float TreeGridM = 10f, TreeJitterM = 2.5f, TreeSpacingM = 7f, CarStepM = 7f;

    // TUNE. A tree trunk stands this far from every lot, so a crown of about 5 m clears the buildings.
    private const float TreeLotM = 5.5f;

    // TUNE. The share of car slots that roll a truck rather than a sedan.
    private const float TruckShare = 0.2f;

    // TUNE. A hedge leaves a garden edge that a fence or wall already runs along, or a path crosses.
    private const float HedgeLineM = 1.2f, HedgePathM = 1.0f;

    // TUNE. A suburb's keep shares per block, sparse as dry ground is: a garage on a pad and a car on a driveway.
    // Then a back yard's shed, washing line and ash cans, a patio's bench, an orchard's tank and a vacant plot's shed.
    private const float GarageKeep = 0.55f, DriveCarKeep = 0.3f, YardShedKeep = 0.2f, LaundryKeep = 0.3f, YardCansKeep = 0.3f,
        PatioBenchKeep = 0.4f, TankKeep = 0.45f, PlotShedKeep = 0.2f;

    // TUNE. A tree cell under CitrusMaxM across is an orchard's citrus. A larger one is a broad crown from BroadMinM to
    // BroadMinM + BroadMixM by its draw, and a medium one below. CypressShare of those under CypressMaxM are a cypress.
    // OakShare of the broad crowns are an oak, and GumShare of the medium ones a gum.
    private const float CitrusMaxM = 4.5f, BroadMinM = 6.2f, BroadMixM = 1.2f, CypressMaxM = 6.2f, CypressShare = 0.12f,
        OakShare = 0.4f, GumShare = 0.1f;

    // TUNE. A yard tree's albedo gain, which sets its crown a step under a watered lawn in daylight.
    private const float YardGain = 0.6f;

    // TUNE. How far a yard tree's instance colour strays below white, in sRGB: its value, and half as far its hue.
    private const float YardTint = 0.14f;

    // TUNE. Each kind: its authored fade start and end in metres, stretched by the clutter fade scale as templates.zrd's
    // far_fade_range is. Then its footprint half extents for the clearance tests, and for a line kind the run it lays.
    // The large kinds take the blocks' 200 to 300 m. Bench and ash cans take the det dressing's 100 to 150 m. They draw
    // no far mesh, since at the default View Distance they fade inside the Near band, a few pixels tall.
    private static readonly Kind[] KindTable =
    {
        new("gd_wall", 200f, 300f, 4f, 0.3f, 8f) { BoardTone = new Vector4(0.3f, 0.3f, 0.3f, 0.45f) },
        new("gd_fence", 200f, 300f, 4f, 0.15f, 8f) { BoardTone = new Vector4(0.32f, 0.32f, 0.32f, 0.4f) },
        new("gd_hedge", 200f, 300f, 1.5f, 0.4f, 3f),
        new("gd_shed", 200f, 300f, 1.7f, 1.4f),
        new("gd_sedan", 200f, 300f, 2.2f, 0.9f),
        new("gd_truck", 200f, 300f, 2.75f, 1.0f) { BoardTone = new Vector4(0.35f, 0.35f, 0.35f, 1f) },
        new("gd_ashcans", 100f, 150f, 0.65f, 0.65f) { Far = false },
        new("gd_bench", 100f, 150f, 0.95f, 0.4f) { Far = false },
        new(Tree, 200f, 300f, 0.6f, 0.6f) { Gain = 0.35f, CrownM = 9f },
        new("gd_garage", 200f, 300f, 2.7f, 1.7f),
        new("gd_laundry", 200f, 300f, 3.5f, 0.5f),
        new("gd_tank", 200f, 300f, 1.2f, 1.2f),
        new("yardtree_broad", 300f, 450f, 0.6f, 0.6f) { Gain = YardGain, CrownM = 7.4f, Sized = true, Tint = YardTint },
        new("yardtree_oak", 300f, 450f, 0.6f, 0.6f) { Gain = YardGain, CrownM = 7.4f, Sized = true, Tint = YardTint },
        new("yardtree_mid", 300f, 450f, 0.6f, 0.6f) { Gain = YardGain, CrownM = 5.6f, Sized = true, Tint = YardTint },
        new("yardtree_gum", 300f, 450f, 0.6f, 0.6f) { Gain = YardGain, CrownM = 5f, Sized = true, Tint = YardTint },
        new("yardtree_citrus", 300f, 450f, 0.6f, 0.6f) { Gain = YardGain, CrownM = 3f, Sized = true, Tint = YardTint },
        new("yardtree_cypress", 300f, 450f, 0.6f, 0.6f) { Gain = YardGain, CrownM = 1.7f, Sized = true, Tint = YardTint },
    };

    private readonly GameZ _gamez;
    private readonly CityGround _ground;
    private readonly string _chapter;
    private readonly Func<string, Image?>? _textures;
    private readonly List<(MultiMeshInstance3D Node, bool Far, float Far2, float Radius)> _ranged = new();
    private Dictionary<string, Look>? _looks;
    private bool _built;

    private CityDressing(GameZ gamez, CityGround ground, string chapter, Func<string, Image?>? textures)
    {
        _gamez = gamez;
        _ground = ground;
        _chapter = chapter;
        _textures = textures;
        Root.AddChild(NearRoot);
        Root.AddChild(FarRoot);
    }

    /// <summary>The node every dressing cell stands under, shown exactly while <see cref="CityModels.On"/>.</summary>
    public Node3D Root { get; } = new() { Name = "city_dressing", Visible = false };

    /// <summary>The near meshes' cells, drawn inside the 3D Scenery band.</summary>
    public Node3D NearRoot { get; } = new() { Name = "near" };

    /// <summary>The far meshes' cells, drawn past the band to the kind's fade.</summary>
    public Node3D FarRoot { get; } = new() { Name = "far" };

    /// <summary>The instances placed per kind, empty until the first build.</summary>
    public IReadOnlyDictionary<string, int> Counts { get; private set; } = new Dictionary<string, int>();

    /// <summary>Every instance placed, with the floor variant its block draws, empty until the first build.</summary>
    internal IReadOnlyList<Placed> Placements { get; private set; } = Array.Empty<Placed>();

    /// <summary>The city's floor this dressing stands on.</summary>
    internal CityGround Floor => _ground;

    /// <summary>The dressing of <paramref name="chapter"/> over <paramref name="ground"/>, null with no ground, or with
    /// no model while the city is drawn. Nothing is placed yet, and no model is read until the city is drawn
    /// (<see cref="CityModels.On"/>). <paramref name="textures"/> lends the facade the chapter's posters.</summary>
    public static CityDressing? Create(GameZ gamez, CityGround? ground, string chapter, Func<string, Image?>? textures)
    {
        if (ground == null)
            return null;
        var dressing = new CityDressing(gamez, ground, chapter, textures);
        return CityModels.On && dressing.Looks().Count == 0 ? null : dressing;
    }

    /// <summary>Shows the dressing exactly while <see cref="CityModels.On"/>, placing and building it the first time, and
    /// puts the standing 3D Scenery band on its materials.</summary>
    public void Follow()
    {
        bool on = CityModels.On;
        // A chapter with no model places nothing, as a session opened under the city has no dressing at all.
        if (on && !_built && Looks().Count > 0)
            Build();
        _built |= on;
        Root.Visible = on;
        foreach (var look in _looks?.Values ?? Enumerable.Empty<Look>())
        {
            foreach (var material in new[] { look.Material, look.Far?.Material }.OfType<ShaderMaterial>())
            {
                material.SetShaderParameter(VegetationModels.BandParam, VegetationModels.Band);
                // The clutter scale alone, as the gd_ kinds and the blocks fade: no 3D Scenery word pushes the tree out.
                if (look.Kind.CrownM > 0f)
                {
                    material.SetShaderParameter(VegetationModels.ReachParam, 1f);
                    material.SetShaderParameter(VegetationModels.GainParam, look.Kind.Gain);
                }
            }
        }
        Range();
    }

    /// <summary>The layout of one floor variant, a file beside its image.</summary>
    internal static VariantLayout ParseVariant(string json)
    {
        var layout = new VariantLayout();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        foreach (var cell in root.GetProperty("cells").EnumerateArray())
        {
            var r = cell.GetProperty("rect").EnumerateArray().Select(v => v.GetSingle()).ToArray();
            layout.Cells.Add(new Cell(cell.GetProperty("kind").GetString() ?? "", cell.GetProperty("region").GetString() ?? "",
                new Rect2(r[0], r[1], r[2] - r[0], r[3] - r[1])));
        }
        foreach (var line in root.GetProperty("lines").EnumerateArray())
            layout.Lines.Add((line.GetProperty("kind").GetString() ?? "", Points(line.GetProperty("line"))));
        if (root.TryGetProperty("paths", out var paths))
        {
            foreach (var path in paths.EnumerateArray())
                layout.Paths.Add(Points(path.GetProperty("line")));
        }
        if (root.TryGetProperty("frame", out var frame))
        {
            layout.Frame = (Points(frame.GetProperty("origin"))[0], Points(frame.GetProperty("x_axis"))[0],
                Points(frame.GetProperty("y_axis"))[0]);
        }
        return layout;
    }

    /// <summary>The lot footprints of building set <paramref name="set"/> in <c>ground_layout.json</c>, convex polygons
    /// in texture UV. A set with no template (<c>none</c>) has none.</summary>
    internal static List<Vector2[]> Lots(string groundLayoutJson, string set)
    {
        var lots = new List<Vector2[]>();
        using var doc = JsonDocument.Parse(groundLayoutJson);
        if (!doc.RootElement.GetProperty("templates").TryGetProperty(set, out var template))
            return lots;
        foreach (var lot in template.GetProperty("lots").EnumerateArray())
        {
            foreach (var poly in lot.GetProperty("poly").EnumerateArray())
                lots.Add(Points(poly));
        }
        return lots;
    }

    /// <summary>The spots of building set <paramref name="set"/> in <c>ground_layout.json</c> where the original stands a
    /// card (C2's palms), in texture UV. A layout that lists none has none.</summary>
    internal static List<Vector2> Spots(string groundLayoutJson, string set)
    {
        using var doc = JsonDocument.Parse(groundLayoutJson);
        return doc.RootElement.GetProperty("templates").TryGetProperty(set, out var template) && template.TryGetProperty("palms", out var palms)
            ? palms.EnumerateArray().Select(p => Points(p)[0]).ToList() : new List<Vector2>();
    }

    /// <summary>The slots of one variant in its layout's frame, each inside a layout cell. Each is clear of the streets,
    /// every slot before it and the lots, each lot tested again a tile over. A suburb layout's pieces also keep off
    /// <paramref name="spots"/>, the places in texture UV where the original stands a card (<see cref="Spots"/>).</summary>
    internal static List<Slot> Slots(VariantLayout layout, IReadOnlyList<Vector2[]> lots, CityGround.PaintLayout spec,
        IReadOnlyList<Vector2>? spots = null)
    {
        var free = new Ground(layout, lots, spec);
        float tileM = spec.TileM;
        var slots = new List<Slot>();
        var taken = new List<(Vector2 At, float R)>();
        int roll = 0;

        // Walls and fences stand on every line, laid end to end.
        foreach (var (kind, points) in layout.Lines)
        {
            if (Find("gd_" + kind) is not { } k)
                continue;
            bool flip = (Mix((uint)roll * 0x9E3779B1u) & 1u) == 1u;
            for (int s = 0; s + 1 < points.Length; s++)
            {
                foreach (var (at, yaw, stretch) in Run(points[s], points[s + 1], k.RunM, tileM))
                {
                    if (free.Clear(at, yaw, k.HalfLength * stretch * 0.9f, 0f, line: true))
                        slots.Add(new Slot(k.Name, at, flip ? yaw + MathF.PI : yaw, stretch, roll, 1f));
                }
            }
            roll++;
        }
        if (layout.Parcels)
        {
            Parcel(layout, free, tileM, spots ?? Array.Empty<Vector2>(), slots, roll);
            // Stand shifts the frame [0.5, 1.5), and a suburb layout lies in [0, 1].
            return slots.Select(s => s with { At = s.At - new Vector2(MathF.Floor(s.At.X - 0.5f), MathF.Floor(s.At.Y - 0.5f)) }).ToList();
        }

        // Hedges round gardens and lawns where no fence, wall or path is, a whole edge kept or not.
        var hedge = Find("gd_hedge")!;
        foreach (var cell in layout.Cells.Where(c => c.Kind is "garden" or "lawn"))
        {
            var r = cell.Rect.Grow(-0.5f / tileM);
            var corners = new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) };
            for (int e = 0; e < 4; e++, roll++)
            {
                foreach (var (at, yaw, stretch) in Run(corners[e], corners[(e + 1) % 4], hedge.RunM, tileM))
                {
                    if (free.LineDistance(at) >= HedgeLineM / tileM && free.PathDistance(at) >= HedgePathM / tileM
                        && free.TopKind(at) is "garden" or "lawn" or "bed"
                        && free.Clear(at, yaw, hedge.HalfLength * stretch, hedge.HalfDepth, line: false))
                    {
                        slots.Add(new Slot(hedge.Name, at, yaw, stretch, roll, HedgeKeep));
                        taken.Add((at, hedge.HalfDepth / tileM));
                    }
                }
            }
        }

        // Pieces, largest first, each clear of the lines and of every piece before it.
        void Piece(Kind k, Vector2 at, float yaw, float keep, int id)
        {
            float reach = MathF.Max(k.HalfLength, k.HalfDepth) / tileM;
            if (taken.Any(t => t.At.DistanceTo(at) < t.R + reach) || !free.Clear(at, yaw, k.HalfLength, k.HalfDepth, line: false)
                || free.PathDistance(at) < (k.HalfDepth + 0.3f) / tileM || free.LineDistance(at) < (k.HalfDepth + 0.15f) / tileM)
                return;
            taken.Add((at, reach));
            slots.Add(new Slot(k.Name, at, yaw, 1f, id, keep));
        }
        var shed = Find("gd_shed")!;
        var sedan = Find("gd_sedan")!;
        var truck = Find("gd_truck")!;
        var cans = Find("gd_ashcans")!;
        var bench = Find("gd_bench")!;
        for (int c = 0; c < layout.Cells.Count; c++)
        {
            var cell = layout.Cells[c];
            var r = cell.Rect;
            float w = r.Size.X * tileM, h = r.Size.Y * tileM;
            bool alongU = w >= h;
            float yaw = alongU ? 0f : -MathF.PI / 2f;
            if (cell.Region == "yard" && cell.Kind != "bed" && w * h >= 60f && free.TopCell(r.GetCenter()) == c)
                Piece(shed, Inside(r, shed, alongU, Unit(c, 1), Unit(c, 2), tileM), yaw, ShedKeep, roll++);
            if (cell.Kind is "asphalt" or "concrete" or "gravel" or "alley" && cell.Region is "core" or "yard" or "alley")
            {
                float length = (alongU ? w : h) - 2f;
                for (float along = 4f; along + 3f <= length; along += CarStepM, roll++)
                {
                    bool isTruck = Unit(roll, 3) < TruckShare;
                    var k = isTruck ? truck : sedan;
                    float side = Unit(roll, 4) < 0.5f ? 1.6f : (alongU ? h : w) - 1.6f;
                    var at = alongU ? new Vector2(r.Position.X + ((along + 1f) / tileM), r.Position.Y + (side / tileM))
                        : new Vector2(r.Position.X + (side / tileM), r.Position.Y + ((along + 1f) / tileM));
                    float turn = Unit(roll, 5) < 0.5f ? 0f : MathF.PI;
                    Piece(k, at, yaw + turn + ((Unit(roll, 6) - 0.5f) * 0.1f), CarKeep, roll);
                }
            }
            if (cell.Kind is "concrete" or "asphalt" or "gravel" or "flagstone" or "dirt" or "alley" && cell.Region is "yard" or "apron" or "core" or "alley")
                Piece(cans, Corner(r, 0.9f, Unit(c, 7), tileM), yaw, CansKeep, roll++);
            if (cell.Kind is "garden" or "lawn" && w >= 6f && h >= 6f)
            {
                float across = Unit(c, 8) < 0.5f ? 2.2f : (alongU ? h : w) - 2.2f;
                var at = alongU ? new Vector2(r.GetCenter().X, r.Position.Y + (across / tileM)) : new Vector2(r.Position.X + (across / tileM), r.GetCenter().Y);
                // A bench faces +Z, so it turns to face into the garden from the edge it stands by.
                bool low = across < 3f;
                Piece(bench, at, yaw + (low == alongU ? 0f : MathF.PI), BenchKeep, roll++);
            }
        }

        // Trees in gardens and lawns on a jittered grid, clear of the lots by a crown.
        var tree = Find(Tree)!;
        var trees = new List<Vector2>();
        for (int c = 0; c < layout.Cells.Count; c++)
        {
            var cell = layout.Cells[c];
            if (cell.Kind is not ("garden" or "lawn"))
                continue;
            var r = cell.Rect.Grow(-2f / tileM);
            for (float y = r.Position.Y; y <= r.End.Y; y += TreeGridM / tileM)
            {
                for (float x = r.Position.X; x <= r.End.X; x += TreeGridM / tileM, roll++)
                {
                    var at = new Vector2(x + ((Unit(roll, 9) - 0.5f) * 2f * TreeJitterM / tileM), y + ((Unit(roll, 10) - 0.5f) * 2f * TreeJitterM / tileM));
                    if (!r.HasPoint(at) || free.TopKind(at) is not ("garden" or "lawn" or "bed") || free.LotDistance(at) < TreeLotM / tileM
                        || free.LineDistance(at) < 0.8f / tileM || free.PathDistance(at) < 1f / tileM
                        || trees.Any(t => t.DistanceTo(at) < TreeSpacingM / tileM) || taken.Any(t => t.At.DistanceTo(at) < t.R + (tree.HalfLength / tileM))
                        || !free.Clear(at, 0f, tree.HalfLength, tree.HalfDepth, line: false))
                        continue;
                    trees.Add(at);
                    slots.Add(new Slot(tree.Name, at, 0f, 1f, roll, TreeKeep));
                }
            }
        }
        return layout.Frame == null ? slots : slots.Select(s => InUv(layout, s)).ToList();
    }

    /// <summary>Stands the slots on one polygon placement, <paramref name="triangles"/> its world corners, three a
    /// triangle. Its texture UV is world XZ in <paramref name="frame"/> of <see cref="CityGround.Frames"/> over the
    /// repeat plus <paramref name="offset"/>. A slot stands inside the polygon where <see cref="CityGround.Pick"/> gives
    /// the cell under it the slot's variant. It stands by its block's roll against its keep share, unless
    /// <paramref name="covered"/> refuses it. In a mirrored frame a piece keeps its facing but not its handedness.</summary>
    internal static void Stand(IReadOnlyList<Vector3> triangles, Vector2 offset, CityGround.PaintLayout spec,
        IReadOnlyList<List<Slot>?> variants, Func<Vector3, bool>? covered, List<Placed> into, int frame = 0)
    {
        if (triangles.Count < 3 || variants.Count == 0)
            return;
        var (fu, fv) = CityGround.Frames[frame];
        float minX = triangles.Min(p => p.X), maxX = triangles.Max(p => p.X), minZ = triangles.Min(p => p.Z), maxZ = triangles.Max(p => p.Z);
        float tileM = spec.TileM;
        // The polygon's bounds in UV, the frame's two axes being world X or Z either way round.
        var uvs = triangles.Select(p => new Vector2(fu.Dot(new Vector2(p.X, p.Z)), fv.Dot(new Vector2(p.X, p.Z))) / tileM).ToList();
        float minU = uvs.Min(p => p.X), maxU = uvs.Max(p => p.X), minV = uvs.Min(p => p.Y), maxV = uvs.Max(p => p.Y);
        // Only the shifts whose frame, [k + 0.5, k + 1.5] in UV, meets the polygon's bounds.
        int u0 = (int)MathF.Ceiling(minU + offset.X - 1.5f), u1 = (int)MathF.Floor(maxU + offset.X - 0.5f);
        int v0 = (int)MathF.Ceiling(minV + offset.Y - 1.5f), v1 = (int)MathF.Floor(maxV + offset.Y - 0.5f);
        for (int ku = u0; ku <= u1; ku++)
        {
            for (int kv = v0; kv <= v1; kv++)
            {
                // The polygon's triangles over this frame alone, since a ground polygon can hold hundreds.
                var a0 = World(new Vector2(ku + 0.5f, kv + 0.5f), offset, tileM, frame);
                var a1 = World(new Vector2(ku + 1.5f, kv + 1.5f), offset, tileM, frame);
                Vector2 lo = a0.Min(a1), hi = a0.Max(a1);
                var near = new List<Vector3>();
                for (int t = 0; t + 2 < triangles.Count; t += 3)
                {
                    Vector3 a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                    if (MathF.Max(a.X, MathF.Max(b.X, c.X)) >= lo.X && MathF.Min(a.X, MathF.Min(b.X, c.X)) <= hi.X
                        && MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) >= lo.Y && MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) <= hi.Y)
                        near.AddRange(new[] { a, b, c });
                }
                if (near.Count == 0)
                    continue;
                // Each slot stands where its own cell draws its variant. A frame can straddle cells, as every diagonal
                // strip does, and the shader picks per point. Only the variants of the cells the frame meets are tried.
                var drawn = FrameVariants(spec, ku, kv, offset, variants.Count, frame);
                for (int variant = 0; variant < variants.Count; variant++)
                {
                    if (!drawn[variant] || variants[variant] is not { } slots)
                        continue;
                    foreach (var slot in slots)
                    {
                        var at = World(slot.At + new Vector2(ku, kv), offset, tileM, frame);
                        if (at.X < minX || at.X > maxX || at.Y < minZ || at.Y > maxZ)
                            continue;
                        var cell = CityGround.CellOf(spec, at.X, at.Y);
                        uint block = CityGround.Pick(cell.I, cell.J);
                        if (block % (uint)variants.Count != (uint)variant || Unit(Mix(block ^ slot.RollKey)) >= slot.Keep
                            || Height(near, at) is not { } y)
                            continue;
                        var foot = new Vector3(at.X, y, at.Y);
                        if (covered?.Invoke(foot) == true)
                            continue;
                        into.Add(new Placed(slot.Kind, new Transform3D(Turn(slot, frame), foot), variant, variants.Count, cell, spec));
                    }
                }
            }
        }
    }

    // A variant's slots, read once per floor file: its layout beside the image, against its set's lots. Null where the
    // layout is missing or unreadable, so that variant's blocks stand nothing.
    /// <summary>The ground height at <paramref name="at"/> (world XZ) over a triangle list, null off every triangle.</summary>
    internal static float? Height(IReadOnlyList<Vector3> triangles, Vector2 at)
    {
        var p = new Vector3(at.X, 0f, at.Y);
        for (int i = 0; i + 2 < triangles.Count; i += 3)
        {
            if (VegetationGround.HeightIn(triangles[i], triangles[i + 1], triangles[i + 2], p) is { } y)
                return y;
        }
        return null;
    }

    /// <summary>The city's integer hash, shared by the dressing and the traffic.</summary>
    internal static uint Mix(uint x)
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

    /// <summary>A MultiMesh buffer of instances about <paramref name="centre"/>, uploaded once per node. Each holds its
    /// basis by rows, each row closed by an origin component, then the custom data.</summary>
    internal static float[] Buffer(List<(Transform3D Xf, Color Custom)> list, Vector3 centre)
    {
        var buffer = new float[list.Count * 16];
        for (int i = 0; i < list.Count; i++)
        {
            var (b, o, c) = (list[i].Xf.Basis, list[i].Xf.Origin - centre, list[i].Custom);
            var row = buffer.AsSpan(i * 16, 16);
            (row[0], row[1], row[2], row[3]) = (b.X.X, b.Y.X, b.Z.X, o.X);
            (row[4], row[5], row[6], row[7]) = (b.X.Y, b.Y.Y, b.Z.Y, o.Y);
            (row[8], row[9], row[10], row[11]) = (b.X.Z, b.Y.Z, b.Z.Z, o.Z);
            (row[12], row[13], row[14], row[15]) = (c.R, c.G, c.B, c.A);
        }
        return buffer;
    }

    /// <summary><paramref name="buffer"/> with an instance colour in every row, before its custom data. The colour is
    /// drawn from the row's seed: up to <paramref name="spread"/> under white, leaning yellow or blue by half of it.</summary>
    internal static float[] Tinted(float[] buffer, float spread)
    {
        var tinted = new float[buffer.Length / 16 * 20];
        for (int i = 0; i < buffer.Length / 16; i++)
        {
            var from = buffer.AsSpan(i * 16, 16);
            var to = tinted.AsSpan(i * 20, 20);
            from[..12].CopyTo(to);
            from[12..].CopyTo(to[16..]);
            uint seed = (uint)from[15];
            float value = 1f - (spread * Unit(Mix(seed ^ 0x51ED270Bu)));
            float lean = Unit(Mix(seed ^ 0x2545F491u));
            (to[12], to[13], to[14], to[15]) = (value * (1f - (0.5f * spread * lean)), value, value * (1f - (0.5f * spread * (1f - lean))), 1f);
        }
        return tinted;
    }

    private static List<Slot>? SlotsFor(string image, string set, CityGround.PaintLayout spec, string? groundJson,
        Dictionary<string, List<Slot>?> slotsOf)
    {
        if (slotsOf.TryGetValue(image, out var known))
            return known;
        string path = image.EndsWith(".png.bin", StringComparison.Ordinal) ? image[..^".png.bin".Length] + ".json" : image + ".json";
        List<Slot>? slots = null;
        try
        {
            if (groundJson != null && FileAccess.FileExists(path))
                slots = Slots(ParseVariant(FileAccess.GetFileAsString(path)), Lots(groundJson, set), spec, Spots(groundJson, set));
            else
                Log.Warn("world", $"city dressing {path}: no layout, its blocks stand no dressing");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Log.Warn("world", $"city dressing {path}: {e.Message}, its blocks stand no dressing");
        }
        slotsOf[image] = slots;
        return slots;
    }

    // Every flagged textured triangle of the world, binned, which a clear polygon's dressing is kept off.
    private static Overlay Flagged(GameZ gamez)
    {
        var overlay = new Overlay();
        VegetationGround.WalkWorld(gamez, "world1", (_, mesh, xf) =>
        {
            foreach (var poly in mesh.Polygons)
            {
                if (!poly.NoClutter || poly.MaterialIndex < 0)
                    continue;
                for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
                {
                    var (a, b, c) = VegetationGround.Positions(poly, i);
                    overlay.Add(xf * mesh.Vertices[poly.VertexIndices[a]], xf * mesh.Vertices[poly.VertexIndices[b]], xf * mesh.Vertices[poly.VertexIndices[c]]);
                }
            }
        });
        return overlay;
    }

    // A suburb layout's trees and pieces. Every tree cell stands one tree, its species and size from the crown's box.
    // A pad stands a garage, its doors toward its driveway, a driveway a car short of its house end. A back yard may
    // stand a shed, a washing line and ash cans, and a patio a bench. An orchard may stand a tank, a vacant plot a shed.
    private static void Parcel(VariantLayout layout, Ground free, float tileM, IReadOnlyList<Vector2> spots, List<Slot> slots, int roll)
    {
        var taken = new List<(Vector2 At, float R)>();
        for (int c = 0; c < layout.Cells.Count; c++, roll++)
        {
            var cell = layout.Cells[c];
            if (cell.Region != "tree")
                continue;
            float side = cell.Rect.Size.X * tileM;
            string species = side < CitrusMaxM ? "yardtree_citrus"
                : side < CypressMaxM && Unit(c, 11) < CypressShare ? "yardtree_cypress"
                : side >= BroadMinM + (BroadMixM * Unit(c, 12)) ? (Unit(c, 14) < OakShare ? "yardtree_oak" : "yardtree_broad")
                : Unit(c, 15) < GumShare ? "yardtree_gum" : "yardtree_mid";
            // A cypress is no wider for a wider cell: it rolls its own height.
            float size = species == "yardtree_cypress" ? 0.8f + (0.45f * Unit(c, 13)) : side / Find(species)!.CrownM;
            slots.Add(new Slot(species, cell.Rect.GetCenter(), 0f, 1f, roll, 1f, size));
            taken.Add((cell.Rect.GetCenter(), 0.3f * side / tileM));
        }

        // A piece stands whole on free ground, with its middle on the cell it is for when the cell is given.
        bool Piece(string name, Vector2 at, float yaw, float keep, int id, int own = -1)
        {
            var k = Find(name)!;
            float reach = MathF.Max(k.HalfLength, k.HalfDepth) / tileM;
            if ((own >= 0 && free.TopCell(at) != own) || taken.Any(t => t.At.DistanceTo(at) < t.R + reach)
                || spots.Any(s => s.DistanceTo(at) < reach + (1f / tileM)) || !free.Clear(at, yaw, k.HalfLength, k.HalfDepth, line: false)
                || free.LineDistance(at) < (k.HalfDepth + 0.15f) / tileM)
                return false;
            taken.Add((at, reach));
            slots.Add(new Slot(k.Name, at, yaw, 1f, id, keep));
            return true;
        }

        // The first of a few hashed places in the cell that takes the piece.
        void Somewhere(string name, int c, float keep, int salt)
        {
            var r = layout.Cells[c].Rect;
            bool alongU = r.Size.X >= r.Size.Y;
            int id = roll++;
            for (int t = 0; t < 4 && !Piece(name, Inside(r, Find(name)!, alongU, Unit(c, salt + t), Unit(c, salt + 4 + t), tileM), alongU ? 0f : -MathF.PI / 2f, keep, id, c); t++)
            {
            }
        }

        var drives = layout.Cells.Where(c => c.Region == "drive" && MathF.Min(c.Rect.Size.X, c.Rect.Size.Y) * tileM >= 2.5f
            && MathF.Max(c.Rect.Size.X, c.Rect.Size.Y) * tileM >= 7f).ToList();
        var garage = Find("gd_garage")!;
        for (int c = 0; c < layout.Cells.Count; c++)
        {
            var r = layout.Cells[c].Rect;
            if (layout.Cells[c].Region != "pad" || drives.Find(d => d.Rect.Grow(0.3f / tileM).Intersects(r)) is not { } drive)
                continue;
            // Along the driveway's axis, its doors (+X) toward the driveway, on the driveway's line where the pad has room.
            bool alongU = drive.Rect.Size.X >= drive.Rect.Size.Y;
            var to = drive.Rect.GetCenter() - r.GetCenter();
            var door = alongU ? new Vector2(MathF.Sign(to.X), 0f) : new Vector2(0f, MathF.Sign(to.Y));
            float half = garage.HalfDepth / tileM;
            var at = r.GetCenter();
            if ((alongU ? r.Size.Y : r.Size.X) < 2f * half || (alongU ? r.Size.X : r.Size.Y) < 2f * garage.HalfLength / tileM)
                continue;
            if (alongU)
                at.Y = Math.Clamp(drive.Rect.GetCenter().Y, r.Position.Y + half, r.End.Y - half);
            else
                at.X = Math.Clamp(drive.Rect.GetCenter().X, r.Position.X + half, r.End.X - half);
            Piece(garage.Name, at, MathF.Atan2(-door.Y, door.X), GarageKeep, roll++, c);
        }
        foreach (var drive in drives)
        {
            // The car stands toward the end away from the street or lane the driveway opens on.
            var r = drive.Rect;
            bool alongU = r.Size.X >= r.Size.Y;
            var axis = alongU ? new Vector2(r.Size.X, 0f) : new Vector2(0f, r.Size.Y);
            var mid = r.GetCenter();
            bool low = free.Road(mid - (axis * 0.5f) - (axis.Normalized() / tileM)), high = free.Road(mid + (axis * 0.5f) + (axis.Normalized() / tileM));
            int id = roll++;
            if (low == high)
                continue;
            float along = (0.15f + (0.25f * Unit(id, 3))) * (low ? 1f : -1f);
            float yaw = (alongU ? 0f : -MathF.PI / 2f) + (Unit(id, 5) < 0.5f ? 0f : MathF.PI) + ((Unit(id, 6) - 0.5f) * 0.1f);
            Piece(Unit(id, 4) < TruckShare ? "gd_truck" : "gd_sedan", mid + (axis * along), yaw, DriveCarKeep, id);
        }
        for (int c = 0; c < layout.Cells.Count; c++)
        {
            var cell = layout.Cells[c];
            float w = cell.Rect.Size.X * tileM, h = cell.Rect.Size.Y * tileM;
            if (cell.Region == "yard" && MathF.Min(w, h) >= 6f)
            {
                if (w * h >= 90f)
                    Somewhere("gd_shed", c, YardShedKeep, 20);
                if (MathF.Max(w, h) >= 9f)
                    Somewhere("gd_laundry", c, LaundryKeep, 30);
                Piece("gd_ashcans", Corner(cell.Rect, 0.9f, Unit(c, 7), tileM), 0f, YardCansKeep, roll++, c);
            }
            else if (cell.Region == "patio" && MathF.Min(w, h) >= 2f)
            {
                Somewhere("gd_bench", c, PatioBenchKeep, 40);
            }
            else if (cell.Region == "plot" && MathF.Min(w, h) >= 8f)
            {
                if (cell.Kind == "orchard")
                    Piece("gd_tank", Corner(cell.Rect, 2f, Unit(c, 8), tileM), 0f, TankKeep, roll++);
                else if (cell.Kind == "dirt")
                    Piece("gd_shed", Corner(cell.Rect, 3f, Unit(c, 9), tileM), w >= h ? 0f : -MathF.PI / 2f, PlotShedKeep, roll++);
            }
        }
    }

    // A slot of a layout in its own frame, turned into texture UV and wrapped into the frame Stand shifts, [0.5, 1.5).
    // The frame turns without mirroring, so the yaw turns with it.
    private static Slot InUv(VariantLayout layout, Slot s)
    {
        var uv = layout.ToUv(s.At);
        var dir = layout.ToUv(s.At + new Vector2(MathF.Cos(s.Yaw), -MathF.Sin(s.Yaw))) - uv;
        uv -= new Vector2(MathF.Floor(uv.X - 0.5f), MathF.Floor(uv.Y - 0.5f));
        // A new slot, not a with-copy, which would keep the old yaw's Turn.
        return new Slot(s.Kind, uv, MathF.Atan2(-dir.Y, dir.X), s.Stretch, s.Roll, s.Keep, s.Size);
    }

    // The variants the cells under frame (ku, kv) draw. A cell index is linear in UV, so the cells the frame meets lie
    // between its corners' indices. The corners sit a hair inside, so a square paint's frame meets its own cell alone.
    private static bool[] FrameVariants(CityGround.PaintLayout spec, int ku, int kv, Vector2 offset, int count, int frame)
    {
        var cells = new[] { (0.501f, 0.501f), (1.499f, 0.501f), (0.501f, 1.499f), (1.499f, 1.499f) }
            .Select(c => World(new Vector2(ku + c.Item1, kv + c.Item2), offset, spec.TileM, frame))
            .Select(w => CityGround.CellOf(spec, w.X, w.Y)).ToList();
        var drawn = new bool[count];
        for (int i = cells.Min(c => c.I); i <= cells.Max(c => c.I); i++)
        {
            for (int j = cells.Min(c => c.J); j <= cells.Max(c => c.J); j++)
                drawn[CityGround.Pick(i, j) % (uint)count] = true;
        }
        return drawn;
    }

    private static Kind? Find(string name) => Array.Find(KindTable, k => k.Name == name);

    // A frame's axes are orthonormal, so its inverse sends the UV's metres back along them.
    private static Vector2 World(Vector2 uv, Vector2 offset, float tileM, int frame)
    {
        var m = (uv - offset) * tileM;
        if (frame == 0)
            return m;
        var (fu, fv) = CityGround.Frames[frame];
        return (fu * m.X) + (fv * m.Y);
    }

    // A slot's turn in the world: its UV heading carried through the frame. A mirrored frame turns the piece, never
    // mirrors it, as the original stamps its buildings.
    private static Basis Turn(Slot slot, int frame)
    {
        if (frame == 0)
            return slot.Turn;
        var (fu, fv) = CityGround.Frames[frame];
        var dir = (fu * MathF.Cos(slot.Yaw)) - (fv * MathF.Sin(slot.Yaw));
        return new Slot(slot.Kind, slot.At, MathF.Atan2(-dir.Y, dir.X), slot.Stretch, slot.Roll, slot.Keep, slot.Size).Turn;
    }

    // Pieces of a run from a to b: as many as keep each within a quarter of its length, stretched to fit. A stub
    // under half a piece stands none.
    private static IEnumerable<(Vector2 At, float Yaw, float Stretch)> Run(Vector2 a, Vector2 b, float pieceM, float tileM)
    {
        float length = a.DistanceTo(b) * tileM;
        if (length < pieceM * 0.5f)
            yield break;
        int n = Math.Max(1, (int)MathF.Ceiling(length / (pieceM * 1.25f)));
        var d = b - a;
        float yaw = MathF.Atan2(-d.Y, d.X);
        for (int i = 0; i < n; i++)
            yield return (a + (d * ((i + 0.5f) / n)), yaw, length / (n * pieceM));
    }

    // A piece's centre at a hashed spot inside the rect, its long axis along the rect's.
    private static Vector2 Inside(Rect2 r, Kind k, bool alongU, float s, float t, float tileM)
    {
        float hx = (alongU ? k.HalfLength : k.HalfDepth) + 1f, hz = (alongU ? k.HalfDepth : k.HalfLength) + 1f;
        return new Vector2(Mathf.Lerp(r.Position.X + (hx / tileM), r.End.X - (hx / tileM), s), Mathf.Lerp(r.Position.Y + (hz / tileM), r.End.Y - (hz / tileM), t));
    }

    // One of the rect's corners, by the draw, inset by the margin in metres.
    private static Vector2 Corner(Rect2 r, float marginM, float draw, float tileM)
    {
        var inner = r.Grow(-marginM / tileM);
        int q = (int)(draw * 4f) & 3;
        return new Vector2((q & 1) == 0 ? inner.Position.X : inner.End.X, (q & 2) == 0 ? inner.Position.Y : inner.End.Y);
    }

    private static Vector2[] Points(JsonElement flat)
    {
        var v = flat.EnumerateArray().Select(e => e.GetSingle()).ToArray();
        var points = new Vector2[v.Length / 2];
        for (int i = 0; i < points.Length; i++)
            points[i] = new Vector2(v[2 * i], v[(2 * i) + 1]);
        return points;
    }


    // A draw in [0, 1) from a slot's index and a salt, fixed by the layout alone.
    private static float Unit(int index, int salt) => Unit(Mix(unchecked(((uint)index * 0x9E3779B1u) ^ ((uint)salt * 0x85EBCA77u))));

    private static float Unit(uint h) => (h >> 8) * (1f / 16777216f);

    // The kinds' models, read once.
    private Dictionary<string, Look> Looks()
    {
        if (_looks != null)
            return _looks;
        _looks = new Dictionary<string, Look>(StringComparer.Ordinal);
        foreach (var kind in KindTable)
        {
            if (kind.CrownM > 0f)
            {
                if (VegetationModels.ForMean(_chapter, kind.Name, null) is { } model)
                {
                    var far = VegetationModels.ForMean(_chapter, kind.Name + "_far", null) is { } stand
                        ? (stand.Mesh, (Material)VegetationModels.Material(stand, lit: true, fogged: true, cardWidth: kind.CrownM, far: true, gain: true, scaled: kind.Sized)) : ((Mesh, Material)?)null;
                    // A species may ship further shapes on the first one's atlas, numbered from 2.
                    var shapes = new List<Mesh> { model.Mesh };
                    while (kind.Sized && VegetationModels.ForMean(_chapter, $"{kind.Name}{shapes.Count + 1}", null) is { } shape)
                        shapes.Add(shape.Mesh);
                    _looks[kind.Name] = new Look(kind, shapes.ToArray(),
                        VegetationModels.Material(model, lit: true, fogged: true, cardWidth: kind.CrownM, gain: true, scaled: kind.Sized), far);
                }
            }
            else if (CityModels.For(_chapter, kind.Name, _textures) is { Near.Count: > 0 } hull)
            {
                if (kind.BoardTone != Vector4.One)
                    CityModels.Tone(hull, kind.BoardTone);
                _looks[kind.Name] = new Look(kind, hull.Near.Cast<Mesh>().ToArray(), hull.NearMaterial, kind.Far ? (hull.Box, hull.BoxMaterial) : null);
            }
        }
        if (_looks.Count > 0)
            Log.Info("world", $"city dressing: models for {string.Join(", ", _looks.Keys)}");
        return _looks;
    }

    // Places every slot on the floored polygons reached from world1 and builds one node per cell and mesh.
    private void Build()
    {
        _built = true;
        var clock = Stopwatch.StartNew();
        var placed = new List<Placed>();
        var slotsOf = new Dictionary<string, List<Slot>?>(StringComparer.Ordinal);
        string? groundJson = null;
        string layoutPath = $"{CityModels.Root}/{_chapter.ToUpperInvariant()}/ground_layout.json";
        if (FileAccess.FileExists(layoutPath))
            groundJson = FileAccess.GetFileAsString(layoutPath);
        var cover = Flagged(_gamez);
        double overlay = clock.Elapsed.TotalMilliseconds;
        VegetationGround.WalkWorld(_gamez, "world1", (node, mesh, xf) =>
        {
            foreach (var poly in mesh.Polygons)
            {
                if (_ground.FloorOf(node, poly) is not { } floor || poly.UvCoords is not { Count: >= 3 } uvs)
                    continue;
                var variants = floor.Files.Select(file => SlotsFor(file, floor.Set, floor.Spec, groundJson, slotsOf)).ToList();
                var corners = new List<Vector3>();
                for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
                {
                    var (a, b, c) = VegetationGround.Positions(poly, i);
                    corners.Add(xf * mesh.Vertices[poly.VertexIndices[a]]);
                    corners.Add(xf * mesh.Vertices[poly.VertexIndices[b]]);
                    corners.Add(xf * mesh.Vertices[poly.VertexIndices[c]]);
                }
                var p0 = xf * mesh.Vertices[poly.VertexIndices[0]];
                // A turned polygon draws its floor at world XZ, so its layout's UV is that. A framed one draws it in its own UV.
                float tileM = floor.Spec.TileM;
                var (fu, fv) = CityGround.Frames[floor.Frame];
                var offset = floor.Turned ? Vector2.Zero
                    : floor.Frame == 0 ? new Vector2(uvs[0].X - (p0.X / tileM), uvs[0].Y - (p0.Z / tileM))
                    : uvs[0] - (new Vector2(fu.Dot(new Vector2(p0.X, p0.Z)), fv.Dot(new Vector2(p0.X, p0.Z))) / tileM);
                // The flagged layer draws over a clear one, so a clear polygon stands nothing where one lies over it.
                Stand(corners, offset, floor.Spec, variants, poly.NoClutter || !cover.Meets(corners) ? null : cover.Covers, placed, floor.Frame);
            }
        });
        Placements = placed;
        Counts = placed.GroupBy(p => p.Kind).ToDictionary(g => g.Key, g => g.Count());
        double placing = clock.Elapsed.TotalMilliseconds;
        long bytes = Draw(placed);
        if (CityTraffic.Wanted && Looks().TryGetValue("gd_sedan", out var sedan) && Looks().TryGetValue("gd_truck", out var truck))
        {
            var traffic = new Node3D { Name = "traffic" };
            Root.AddChild(traffic);
            _ranged.AddRange(CityTraffic.Build(_gamez, _ground, sedan, truck, traffic));
            Range();
        }
        Log.Info("world", $"city dressing: {placed.Count} instances ({string.Join(", ", Counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}"))}) in {NearRoot.GetChildCount()} near and {FarRoot.GetChildCount()} far nodes holding {bytes / 1048576.0:0.0} MB; flagged ground in {overlay:0} ms, placed in {placing - overlay:0} ms, built in {clock.Elapsed.TotalMilliseconds - placing:0} ms");
    }

    // The near meshes in CellM cells keyed by variant and the far mesh in FarCellM cells, each node on the models' layer
    // and casting nothing. Follow ranges them. Returns the bytes their instance buffers hold.
    private long Draw(List<Placed> placed)
    {
        var bins = new Dictionary<(bool Far, int X, int Z, string Kind, int Mesh), List<(Transform3D Xf, Color Custom)>>();
        void Add((bool, int, int, string, int) key, Transform3D xf, Color custom)
        {
            if (!bins.TryGetValue(key, out var list))
                bins[key] = list = new();
            list.Add((xf, custom));
        }
        foreach (var p in placed)
        {
            if (!Looks().TryGetValue(p.Kind, out var look))
                continue;
            var o = p.Transform.Origin;
            float seed = CityModels.Seed(o);
            // The tree's shader mirrors by the basis' X sign and turns by its origin itself, and a sized one scales by Y.
            float size = p.Transform.Basis.Y.Y;
            var xf = look.Kind.CrownM > 0f && ((uint)seed & 1u) == 1u ? new Transform3D(Basis.FromScale(new Vector3(-size, size, size)), o) : p.Transform;
            var custom = new Color(look.Kind.Fade.X, look.Kind.Fade.Y, look.Kind.Fade.Z, seed);
            Add((false, (int)MathF.Floor(o.X / CellM), (int)MathF.Floor(o.Z / CellM), p.Kind, CityModels.VariantOf(seed, look.Meshes.Length)), xf, custom);
            if (look.Far != null)
                Add((true, (int)MathF.Floor(o.X / FarCellM), (int)MathF.Floor(o.Z / FarCellM), p.Kind, 0), xf, custom);
        }
        long bytes = 0;
        foreach (var ((far, _, _, kind, m), list) in bins)
        {
            var look = Looks()[kind];
            var mesh = far ? look.Far!.Value.Mesh : look.Meshes[m];
            // The origins' box grown by the mesh's reach, stretch included, bounds every instance however it turns.
            var meshBox = mesh.GetAabb();
            float reach = 1.25f * MathF.Max(meshBox.Position.Length(), meshBox.End.Length());
            var bounds = new Aabb(list[0].Xf.Origin, Vector3.Zero);
            foreach (var (xf, _) in list)
                bounds = bounds.Expand(xf.Origin);
            bounds = bounds.Grow(reach);
            var centre = bounds.GetCenter();
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = look.Kind.Tint > 0f,
                UseCustomData = true,
                Mesh = mesh,
                InstanceCount = list.Count,
            };
            // Count the packed array, not mm.Buffer: its getter is a GPU readback here (#446).
            var buffer = Buffer(list, centre);
            if (look.Kind.Tint > 0f)
                buffer = Tinted(buffer, look.Kind.Tint);
            mm.Buffer = buffer;
            bytes += buffer.Length * sizeof(float);
            var group = far ? FarRoot : NearRoot;
            var node = new MultiMeshInstance3D
            {
                Name = $"{kind}_{m}_{group.GetChildCount()}",
                Multimesh = mm,
                MaterialOverride = far ? look.Far!.Value.Material : look.Material,
                Position = centre,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Layers = VegetationModels.Layer,
            };
            group.AddChild(node);
            _ranged.Add((node, far, look.Kind.Fade.Y, (bounds.Size * 0.5f).Length()));
        }
        Range();
        return bytes;
    }

    // Each node's visibility range lies past its kind's fade at the standing clutter scale, as a building's box cell's
    // does. A near node's lies past the 3D Scenery band too, where its model has handed over to the far one.
    private void Range()
    {
        float scaleSq = EffectsLevel.RegisteredScaleSq;
        float band = VegetationModels.Band.Y;
        foreach (var (node, far, far2, radius) in _ranged)
        {
            float faded = EffectsLevel.RangeEnd(true, false, far2, radius, scaleSq);
            node.VisibilityRangeEnd = far ? faded : faded > 0f ? MathF.Min(faded, band + radius) : band + radius;
        }
    }
    /// <summary>A place a kind may stand in a variant's frame, with its yaw and stretch along X. A block draws its roll
    /// against the share of blocks that keep it. Size scales a sized tree whole.</summary>
    internal readonly record struct Slot(string Kind, Vector2 At, float Yaw, float Stretch, int Roll, float Keep, float Size = 1f)
    {
        /// <summary>Gets the turn, stretch and size every block stands it with.</summary>
        public Basis Turn { get; } = new Basis(Vector3.Up, Yaw) * Basis.FromScale(new Vector3(Stretch * Size, Size, Size));

        /// <summary>Gets the roll's half of a block's key, the same on every block.</summary>
        public uint RollKey { get; } = Mix(unchecked((uint)Roll * 0x9E3779B1u));
    }

    /// <summary>One placed instance: its kind, world transform, the floor variant of its block of so many, and that block's
    /// cell. Spec is the paint layout the cell is taken in.</summary>
    internal readonly record struct Placed(string Kind, Transform3D Transform, int Variant, int Variants, (int I, int J) Cell,
        CityGround.PaintLayout Spec);

    /// <summary>A dressing kind: its model name, fade band in metres, footprint half extents and run length.</summary>
    internal sealed record Kind(string Name, float FadeNearM, float FadeFarM, float HalfLength, float HalfDepth, float RunM = 0f)
    {
        /// <summary>The fade as the clutter's custom data takes it: near², far² and their reciprocal span.</summary>
        public Vector3 Fade => ClutterKindProps.FadeThresholds(new Vector2(FadeNearM, FadeFarM), new Vector2(FadeNearM, FadeFarM), 0f);

        /// <summary>Gets a value indicating whether the kind draws its far mesh past the band.</summary>
        public bool Far { get; init; } = true;

        /// <summary>Gets the tone of a gd_ kind's boards (<see cref="CityModels.BoardToneParam"/>), all ones for the atlas's own.
        /// TUNE. Walls and fences take one toward the floor, since the board class skips the hull's grade.</summary>
        public Vector4 BoardTone { get; init; } = Vector4.One;

        /// <summary>Gets the tree's albedo gain (<see cref="VegetationModels.GainParam"/>). TUNE. The unlit tree has no night
        /// lighting of its own, so this puts it at the walk-ups' level.</summary>
        public float Gain { get; init; } = 1f;

        /// <summary>Gets the crown's diameter in metres of a tree kind's model, 0 on a <c>gd_</c> kind.</summary>
        public float CrownM { get; init; }

        /// <summary>Gets a value indicating whether a tree is scaled to its slot's size, CrownM being the model's own.</summary>
        public bool Sized { get; init; }

        /// <summary>Gets how far a tree's instance colour strays below white, 0 for a kind drawn without one.</summary>
        public float Tint { get; init; }
    }

    /// <summary>One cell of a variant layout: its surface kind, its region and its rect in the layout's frame.</summary>
    internal sealed record Cell(string Kind, string Region, Rect2 Rect);

    /// <summary>A variant layout's cells in paint order, its fence and wall lines, and its paths.</summary>
    internal sealed class VariantLayout
    {
        public List<Cell> Cells { get; } = new();

        public List<(string Kind, Vector2[] Points)> Lines { get; } = new();

        public List<Vector2[]> Paths { get; } = new();

        /// <summary>Gets a value indicating whether this is a suburb layout, cut into house parcels with its trees as
        /// cells. It holds a region a city block's layout never has.</summary>
        public bool Parcels => Cells.Any(c => c.Region is "lawn" or "drive" or "plot" or "tree");

        /// <summary>Gets or sets the turn from the layout's frame to texture UV, null where the layout is in UV. A diagonal
        /// paint's layout lies along its strip: a point (x, y) is at <c>Origin + x * X + y * Y</c>.</summary>
        public (Vector2 Origin, Vector2 X, Vector2 Y)? Frame { get; set; }

        /// <summary>A layout point in texture UV.</summary>
        public Vector2 ToUv(Vector2 p) => Frame is { } f ? f.Origin + (f.X * p.X) + (f.Y * p.Y) : p;
    }

    /// <summary>A kind's meshes (its near variants), the material drawing them and its far mesh and material.</summary>
    internal sealed record Look(Kind Kind, Mesh[] Meshes, Material Material, (Mesh Mesh, Material Material)? Far);

    // The free-ground tests in one variant's frame. Lengths are in layout units.
    private sealed class Ground
    {
        // How far inside a lot's edge a point must lie to count as under it: the float error of a wrapped point.
        private const float EdgeM = 0.02f;

        private readonly VariantLayout _layout;
        private readonly List<(Vector2[] Poly, Rect2 Box)> _lots = new();
        private readonly CityGround.PaintLayout _spec;
        private readonly List<(Vector2 A, Vector2 B)> _lines = new(), _paths = new();

        public Ground(VariantLayout layout, IReadOnlyList<Vector2[]> lots, CityGround.PaintLayout spec)
        {
            _layout = layout;
            _spec = spec;
            foreach (var poly in lots)
            {
                var box = new Rect2(poly[0], Vector2.Zero);
                foreach (var p in poly)
                    box = box.Expand(p);
                _lots.Add((poly, box));
            }
            foreach (var (_, points) in layout.Lines)
                Segments(points, _lines);
            foreach (var points in layout.Paths)
                Segments(points, _paths);
        }

        // The topmost cell holding the point, -1 in a sliver no cell covers.
        public int TopCell(Vector2 p)
        {
            for (int i = _layout.Cells.Count - 1; i >= 0; i--)
            {
                if (_layout.Cells[i].Rect.HasPoint(p))
                    return i;
            }
            return -1;
        }

        public string? TopKind(Vector2 p) => TopCell(p) is >= 0 and var i ? _layout.Cells[i].Kind : null;

        // Whether a footprint of the half extents at the point, turned by the yaw, stands on free ground. Every corner
        // and the centre lie in a cell, under no lot and on no street. A line piece tests its centre line only, since a
        // lot-line fence stands within a lot's half-metre growth.
        public bool Clear(Vector2 at, float yaw, float halfLengthM, float halfDepthM, bool line)
        {
            float tileM = _spec.TileM;
            var x = new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw)) * (halfLengthM / tileM);
            var z = new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * (halfDepthM / tileM);
            Span<Vector2> points = stackalloc Vector2[] { at, at + x + z, at + x - z, at - x + z, at - x - z };
            foreach (var p in points)
            {
                if (TopCell(p) < 0 || OnStreet(p) || (!line && UnderLot(p)))
                    return false;
            }
            return !line || !UnderLot(at);
        }

        public float LotDistance(Vector2 p)
        {
            if (UnderLot(p))
                return 0f;
            var q = Wrap(_layout.ToUv(p));
            float best = float.MaxValue;
            foreach (var (poly, _) in _lots)
            {
                for (int du = -1; du <= 1; du++)
                {
                    for (int dv = -1; dv <= 1; dv++)
                    {
                        var s = new Vector2(du, dv);
                        for (int i = 0; i < poly.Length; i++)
                            best = MathF.Min(best, SegmentDistance(q, poly[i] + s, poly[(i + 1) % poly.Length] + s));
                    }
                }
            }
            return best;
        }

        public float LineDistance(Vector2 p) => Nearest(p, _lines);

        public float PathDistance(Vector2 p) => Nearest(p, _paths);

        // Whether the point lies on a street band or on a lane or street cell.
        public bool Road(Vector2 p) => OnStreet(p) || (TopCell(p) is >= 0 and var i && _layout.Cells[i].Region is "lane" or "street");

        private static void Segments(Vector2[] points, List<(Vector2, Vector2)> into)
        {
            for (int i = 0; i + 1 < points.Length; i++)
                into.Add((points[i], points[i + 1]));
        }

        private static float Nearest(Vector2 p, List<(Vector2 A, Vector2 B)> segments)
        {
            float best = float.MaxValue;
            foreach (var (a, b) in segments)
                best = MathF.Min(best, SegmentDistance(p, a, b));
            return best;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a;
            float t = d.LengthSquared() > 0f ? Math.Clamp((p - a).Dot(d) / d.LengthSquared(), 0f, 1f) : 0f;
            return p.DistanceTo(a + (d * t));
        }

        private static Vector2 Wrap(Vector2 p) => new(p.X - MathF.Floor(p.X), p.Y - MathF.Floor(p.Y));

        // Inside a convex polygon of either winding by more than EdgeM, so a lot-line fence on its grown edge stands outside.
        private static bool InConvex(Vector2[] poly, Vector2 p, float tileM)
        {
            int sign = 0;
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Length];
                float cross = ((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X));
                if (MathF.Abs(cross) < EdgeM / tileM * (b - a).Length())
                    return false;
                int s = cross > 0f ? 1 : -1;
                if (sign != 0 && s != sign)
                    return false;
                sign = s;
            }
            return true;
        }

        // A lot's origin is wrapped into one tile and its polygons are not, so each is tested again a tile over.
        private bool UnderLot(Vector2 p)
        {
            var q = Wrap(_layout.ToUv(p));
            foreach (var (poly, box) in _lots)
            {
                for (int du = -1; du <= 1; du++)
                {
                    for (int dv = -1; dv <= 1; dv++)
                    {
                        var r = q - new Vector2(du, dv);
                        if (box.HasPoint(r) && InConvex(poly, r, _spec.TileM))
                            return true;
                    }
                }
            }
            return false;
        }

        private bool OnStreet(Vector2 p)
        {
            var uv = _layout.ToUv(p);
            foreach (var s in _spec.Streets)
            {
                float c = s.Axis.Dot(uv) - s.Centre;
                if (MathF.Abs(c - MathF.Floor(c + 0.5f)) <= s.Half)
                    return true;
            }
            return false;
        }
    }

    // Flagged triangles binned by 64 m cell.
    private sealed class Overlay
    {
        private const float BinM = 64f;
        private readonly Dictionary<(int, int), List<(Vector3 A, Vector3 B, Vector3 C)>> _bins = new();

        public void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            int x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / BinM), x1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / BinM);
            int z0 = (int)MathF.Floor(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) / BinM), z1 = (int)MathF.Floor(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) / BinM);
            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    if (!_bins.TryGetValue((x, z), out var list))
                        _bins[(x, z)] = list = new();
                    list.Add((a, b, c));
                }
            }
        }

        // Whether any flagged triangle shares a bin with the corners' bounds, so a polygon far from all of them skips the test.
        public bool Meets(IReadOnlyList<Vector3> corners)
        {
            int x0 = (int)MathF.Floor(corners.Min(p => p.X) / BinM), x1 = (int)MathF.Floor(corners.Max(p => p.X) / BinM);
            int z0 = (int)MathF.Floor(corners.Min(p => p.Z) / BinM), z1 = (int)MathF.Floor(corners.Max(p => p.Z) / BinM);
            for (int x = x0; x <= x1; x++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    if (_bins.ContainsKey((x, z)))
                        return true;
                }
            }
            return false;
        }

        // Whether a flagged triangle lies over the foot, coplanar within half a metre.
        public bool Covers(Vector3 foot)
        {
            if (!_bins.TryGetValue(((int)MathF.Floor(foot.X / BinM), (int)MathF.Floor(foot.Z / BinM)), out var list))
                return false;
            foreach (var (a, b, c) in list)
            {
                if (VegetationGround.HeightIn(a, b, c, foot) is { } y && MathF.Abs(y - foot.Y) <= 0.5f)
                    return true;
            }
            return false;
        }
    }
}
