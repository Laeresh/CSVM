using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The post-and-rail fences round a generated world's farmsteads, open at the lane, and the cattle pens beside some
/// barns. Either layout's farmsteads have them where the profile says so; a valley farmstead's kit leaves no room for a
/// pen. Scenery only: code-built meshes with no collision and no hit points. They are laid from the grid without a draw on
/// any of its streams. <see cref="Lay"/> is the engine-free layout the tests read; <see cref="Create"/> builds it.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedFences.cs.
/// </summary>
public static class GeneratedFences
{
    // How far a fence stands inside its yard's side: past a track's paint where one runs, or the town road's, else just inside.
    private const float TrackInset = 5f, TownRoadInset = TrackInset + GeneratedWorld.TownRoadHalf - GeneratedWorld.TrackHalf, Inset = 2.5f;

    // The gate's half width round the lane, a span's length, and a post's and a pen post's height.
    private const float GateHalf = 8f, SpanMetres = 3f, PostHeight = 1.3f;

    // Clear ground a fence keeps from a track's line, a tree's trunk and a model's footprint.
    private const float TrackClear = 4f, TreeClear = 1.5f, ModelClear = 0.5f;

    // A pen's sides, its gate's half width and the ground it keeps from the models, the trees and the lane.
    private const float PenLong = 22f, PenShort = 16f, PenGateHalf = 2f, PenModelClear = 3f, PenTreeClear = 2.5f, PenTrackClear = 8f;

    // The side of a tree cell; every clearance is under it.
    private const float CellMetres = 4f;

    // TUNE. How far the meshes draw.
    private const float DrawMetres = 1800f;

    private static ModeShader? _shader;

    /// <summary>What a prop in a pen is.</summary>
    public enum PropKind
    {
        /// <summary>A round galvanised stock tank.</summary>
        Tank,

        /// <summary>A wooden feed rack over its trough.</summary>
        Rack,

        /// <summary>A steer.</summary>
        Cattle,
    }

    /// <summary>The node every farmstead's fence stands under, over a generated world whose profile fences any, else null.</summary>
    public static Node3D? Create(GameZ gamez)
    {
        if (gamez.Generated() is not { } g || !g.Farmsteads.Any(f => f.Fenced))
            return null;
        var steads = Lay(g, GeneratedTrees.Stands(g.Profile.Trees) ? GeneratedTrees.Place(g) : Array.Empty<GeneratedTrees.Tree>());
        var root = new Node3D { Name = "generated_fences" };
        var wood = Material("wood", new Color(0.5f, 0.42f, 0.33f));
        var old = Material("wood_derelict", new Color(0.44f, 0.41f, 0.37f));
        var tin = Material("galvanised", new Color(0.6f, 0.62f, 0.63f));
        // The coats and the water are colours picked in sRGB.
        var plain = NewMaterial();
        plain.SetShaderParameter("srgb_colour", true);
        int spans = 0, pens = 0, cattle = 0;
        foreach (var s in steads)
        {
            float Y(Vector2 p) => g.HeightAt(p.X, p.Y);
            var mesh = new ArrayMesh();
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var p in s.Posts.Concat(s.PenPosts))
                Post(st, new Vector3(p.X, Y(p), p.Y), PostHeight);
            foreach (var (a, b) in s.Spans.Concat(s.PenSpans))
                Rails(st, new Vector3(a.X, Y(a), a.Y), new Vector3(b.X, Y(b), b.Y));
            foreach (var prop in s.Props.Where(p => p.Kind == PropKind.Rack))
                Rack(st, new Vector3(prop.At.X, Y(prop.At), prop.At.Y), prop.Heading == 0f ? s.Farm.Frame.X : s.Farm.Frame.Y, prop.Heading == 0f ? s.Farm.Frame.Y : s.Farm.Frame.X);
            st.SetMaterial(s.Derelict ? old : wood);
            st.Commit(mesh);
            foreach (var prop in s.Props.Where(p => p.Kind == PropKind.Tank))
            {
                st.Begin(Mesh.PrimitiveType.Triangles);
                Tank(st, new Vector3(prop.At.X, Y(prop.At), prop.At.Y), false);
                st.SetMaterial(tin);
                st.Commit(mesh);
                st.Begin(Mesh.PrimitiveType.Triangles);
                Tank(st, new Vector3(prop.At.X, Y(prop.At), prop.At.Y), true);
                st.SetMaterial(plain);
                st.Commit(mesh);
            }
            if (s.Props.Any(p => p.Kind == PropKind.Cattle))
            {
                st.Begin(Mesh.PrimitiveType.Triangles);
                foreach (var prop in s.Props.Where(p => p.Kind == PropKind.Cattle))
                    Steer(st, new Vector3(prop.At.X, Y(prop.At), prop.At.Y), prop.Heading - Mathf.RadToDeg(s.Farm.Frame.Rotation), prop.Coat);
                st.SetMaterial(plain);
                st.Commit(mesh);
            }
            spans += s.Spans.Count;
            pens += s.PenSpans.Count > 0 ? 1 : 0;
            cattle += s.Props.Count(p => p.Kind == PropKind.Cattle);
            root.AddChild(new MeshInstance3D { Name = $"fence_{root.GetChildCount()}", Mesh = mesh, VisibilityRangeEnd = DrawMetres });
        }
        Log.Info("world", $"farm fences: {steads.Count} farmstead(s), {spans} span(s), {pens} pen(s), {cattle} head of cattle");
        return root;
    }

    /// <summary>A fence part's material: <paramref name="texture"/> from the generated models' folder, else <paramref name="fallback"/>.</summary>
    internal static ShaderMaterial Material(string texture, Color fallback)
    {
        var material = NewMaterial();
        if (PackedPictures.ReadPng($"{GeneratedModels.Folder}/{texture}.png.bin") is { } image)
            material.SetShaderParameter("albedo_tex", TextureUpload.Create(image));
        else
            material.SetShaderParameter("albedo", fallback);
        return material;
    }

    /// <summary>Each farmstead's fence, pen and props on <paramref name="g"/>, clear of <paramref name="trees"/>. Pure:
    /// it draws only on streams seeded by a farmstead's own place. It works in the yard's frame, whose sides are axes.</summary>
    internal static List<Farmstead> Lay(GeneratedWorld.Grid g, IReadOnlyList<GeneratedTrees.Tree> trees)
    {
        var steads = new List<Farmstead>();
        var trackNear = GeneratedSettlements.TrackNearCached(g);
        foreach (var farm in g.Farmsteads.Where(f => f.Fenced))
        {
            var (yard, frame, gate) = (farm.Area, farm.Frame, farm.Gate);
            // A viaduct's pieces and its station stand by the track, which trackNear keeps the fence off.
            var models = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && (GeneratedSettlements.Lays(o.Name) || GeneratedFarms.Lays(o.Name))
                    && yard.Grow(10f).HasPoint(new Vector2(o.Position.X, o.Position.Z) * frame))
                .Select(o => (o.Name, Box: Footprint(farm.Local(o)))).ToList();
            var near = Cells(trees.Select(t => new Vector2(t.At.X, t.At.Z) * frame).Where(t => yard.Grow(10f).HasPoint(t)));
            // Cheapest test first; each is pure, so the order moves no answer.
            bool Blocked(Vector2 p, float track, float tree, float model) =>
                models.Exists(m => m.Box.Grow(model).HasPoint(p)) || TreeNear(near, p, tree) || trackNear(frame * p, track);
            int hash = Hash(g.Seed, farm.Centre);
            bool derelict = !farm.Living;

            // The fence's corners, each side in from the yard's by its inset, round from the low corner.
            // A track runs along a side where one passes the middle of a quad's length of it.
            int quads = (int)MathF.Round(yard.Size.X / GeneratedWorld.MeshMetres);
            bool Tracked(int sx, int sz, float inside, float metres) => Enumerable.Range(0, quads).Any(k => trackNear(frame * (yard.Position + (yard.Size * new Vector2(
                sx > 0 ? 1f : sx < 0 ? 0f : (k + 0.5f) / quads, sz > 0 ? 1f : sz < 0 ? 0f : (k + 0.5f) / quads)) - (new Vector2(sx, sz) * inside)), metres));
            float InsetOf(int sx, int sz) => !Tracked(sx, sz, 0f, 1f) ? Inset : Tracked(sx, sz, TrackInset, TrackClear) ? TownRoadInset : TrackInset;
            float x0 = yard.Position.X + InsetOf(-1, 0), x1 = yard.End.X - InsetOf(1, 0), z0 = yard.Position.Y + InsetOf(0, -1), z1 = yard.End.Y - InsetOf(0, 1);
            var corners = new[] { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) };
            var sides = new[] { new Vector2(0f, -1f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f) };
            var spans = new List<(Vector2 A, Vector2 B)>();
            var posts = new List<Vector2>();
            var rng = new Random(hash);
            for (int side = 0; side < 4; side++)
            {
                var a0 = corners[side];
                var b0 = corners[(side + 1) % 4];
                bool front = sides[side] == farm.Front;
                int count = Math.Max(1, (int)MathF.Round(a0.DistanceTo(b0) / SpanMetres));
                bool InGate(Vector2 p, float slack) => front && MathF.Abs((p - gate).Dot((b0 - a0).Normalized())) < GateHalf - slack;
                for (int i = 0; i < count; i++)
                {
                    var a = a0.Lerp(b0, (float)i / count);
                    var b = a0.Lerp(b0, (float)(i + 1) / count);
                    // A derelict farm's fence has lost a span in five.
                    bool lost = derelict && rng.Next(5) == 0;
                    if (!InGate(a, 0.01f) && !Blocked(a, TrackClear, TreeClear, ModelClear))
                        posts.Add(a);
                    if (!lost && !InGate((a + b) / 2f, 0f) && !Enumerable.Range(0, 7).Any(k => Blocked(a.Lerp(b, k / 6f), TrackClear, TreeClear, ModelClear)))
                        spans.Add((a, b));
                }
            }

            var (penSpans, penPosts, props) = derelict || hash % 4 == 0 ? (new List<(Vector2, Vector2)>(), new List<Vector2>(), new List<Prop>())
                : Pen(farm, new Rect2(x0, z0, x1 - x0, z1 - z0), models, p => Blocked(p, PenTrackClear, PenTreeClear, PenModelClear), hash);
            List<(Vector2 A, Vector2 B)> World(List<(Vector2 A, Vector2 B)> s) => s.ConvertAll(x => (frame * x.A, frame * x.B));
            steads.Add(new Farmstead(farm, derelict, frame * gate, World(spans), posts.ConvertAll(p => frame * p), World(penSpans), penPosts.ConvertAll(p => frame * p),
                props.ConvertAll(p => p with { At = frame * p.At })));
        }
        return steads;
    }

    /// <summary>A model's footprint on the ground, its heading a quarter turn.</summary>
    internal static Rect2 Footprint(GeneratedWorld.PlacedObject o)
    {
        var half = GeneratedModels.FootingOf(o.Name)!.Half;
        if (((int)MathF.Round(o.Heading / 90f) & 1) != 0)
            half = new Vector2(half.Y, half.X);
        return new Rect2(o.Position.X - half.X, o.Position.Z - half.Y, 2f * half.X, 2f * half.Y);
    }

    /// <summary>A post standing on <paramref name="foot"/>, sunk a little so a slope leaves no gap under it.</summary>
    internal static void Post(SurfaceTool st, Vector3 foot, float height) =>
        Box(st, foot + new Vector3(0f, (height / 2f) - 0.15f, 0f), new Vector3(0.07f, 0f, 0f), new Vector3(0f, (height / 2f) + 0.15f, 0f), new Vector3(0f, 0f, 0.07f));

    /// <summary>Two rails from post <paramref name="pa"/> to post <paramref name="pb"/>, on the posts' outer face.</summary>
    internal static void Rails(SurfaceTool st, Vector3 pa, Vector3 pb)
    {
        var along = (pb - pa) / 2f;
        var across = along.Cross(Vector3.Up).Normalized();
        var up = across.Cross(along).Normalized();
        foreach (float h in new[] { 0.55f, 1.05f })
            Box(st, ((pa + pb) / 2f) + new Vector3(0f, h, 0f) + (across * 0.1f), across * 0.035f, up * 0.07f, along);
    }

    /// <summary>A box round centre c with half-axes ex, ey, ez, its bottom left out; uvs in metres. The world draws unlit
    /// with its light in the vertex colours, so the faces take a fixed sun's shade, times <paramref name="tint"/>.</summary>
    internal static void Box(SurfaceTool st, Vector3 c, Vector3 ex, Vector3 ey, Vector3 ez, Color? tint = null)
    {
        var colour = tint ?? Colors.White;
        foreach (var (n, a, b) in new[] { (ex, ey, ez), (-ex, ey, ez), (ez, ex, ey), (-ez, ex, ey), (ey, ex, ez) })
        {
            var f = c + n;
            Vector3[] p = { f - a - b, f + a - b, f + a + b, f - a + b };
            Vector2[] uv = { Vector2.Zero, new(2f * a.Length(), 0f), new(2f * a.Length(), 2f * b.Length()), new(0f, 2f * b.Length()) };
            float shade = 0.55f + (0.45f * Math.Clamp(n.Normalized().Dot(new Vector3(0.4f, 0.8f, 0.45f).Normalized()), 0f, 1f));
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 })
            {
                st.SetColor(new Color(shade * colour.R, shade * colour.G, shade * colour.B));
                st.SetNormal(n.Normalized());
                st.SetUV(uv[i]);
                st.AddVertex(p[i]);
            }
        }
    }

    // Unshaded, as the vertex colours carry a fixed sun's shade. Dimmed as the unshaded trees are, a fence darkens with the
    // ground at dusk and night. Both terms are 1 in a white-lit day zone, so a day frame is a plain unshaded one.
    // It takes a sandstorm's dust along the sight line and none of the zone's fog; with no dust the mix is by 0.
    private static string ShaderCode() => $$"""
        shader_type spatial;
        render_mode unshaded, cull_disabled;

        uniform sampler2D albedo_tex : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
        uniform vec4 albedo : source_color = vec4(1.0);
        uniform bool srgb_colour = false;

        #include "res://shaders/csky_atmosphere.gdshaderinc"{{VegetationBeams.Include}}

        void fragment() {
            vec3 colour = srgb_colour ? mix(COLOR.rgb / 12.92, pow((COLOR.rgb + 0.055) / 1.055, vec3(2.4)), step(0.04045, COLOR.rgb)) : COLOR.rgb;
            ALBEDO = colour * albedo.rgb * texture(albedo_tex, UV * 0.5).rgb * csky_vegetation_light * csky_world_light_at(CAMERA_POSITION_WORLD);
        {{VegetationBeams.Lines("colour * albedo.rgb * texture(albedo_tex, UV * 0.5).rgb")}}    ALBEDO = mix(ALBEDO, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_dusted(0.0, (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD));
        }
        """;

    private static ShaderMaterial NewMaterial() =>
        ShaderTwins.Follow(new ShaderMaterial(), _shader ??= ShaderTwins.Make(ShaderCode, "fence", "fence"));

    // A farmstead's own hash; the places are multiples of a quad, so its low bits are mixed in from the high ones.
    private static int Hash(int seed, Vector2 at)
    {
        uint h = unchecked((uint)(((int)MathF.Round(at.X) * 73856093) ^ ((int)MathF.Round(at.Y) * 19349663) ^ (seed * 83492791)));
        h = unchecked((h ^ (h >> 16)) * 0x45D9F3Bu);
        h = unchecked((h ^ (h >> 16)) * 0x45D9F3Bu);
        return (int)((h ^ (h >> 16)) & 0x7FFFFFFF);
    }

    // A pen near the barn inside the fence, clear of the models, trees and lane, open towards the yard's middle. It holds
    // a stock tank, a feed rack and a few cattle. None where no spot is clear.
    private static (List<(Vector2 A, Vector2 B)> Spans, List<Vector2> Posts, List<Prop> Props) Pen(GeneratedFarms.Farmstead farm, Rect2 inside,
        List<(string Name, Rect2 Box)> models, Func<Vector2, bool> blocked, int hash)
    {
        var none = (new List<(Vector2, Vector2)>(), new List<Vector2>(), new List<Prop>());
        if (models.FirstOrDefault(m => m.Name.StartsWith("barn", StringComparison.Ordinal)) is not { Name: not null } barn)
            return none;
        var size = (hash >> 3) % 2 == 0 ? new Vector2(PenLong, PenShort) : new Vector2(PenShort, PenLong);
        var room = inside.Grow(-1.5f);
        var spots = new List<Rect2>();
        for (float x = room.Position.X; x + size.X <= room.End.X; x += 2f)
        {
            for (float z = room.Position.Y; z + size.Y <= room.End.Y; z += 2f)
            {
                var pen = new Rect2(x, z, size.X, size.Y);
                bool clear = !models.Any(m => m.Box.Grow(PenModelClear).Intersects(pen))
                    && !Enumerable.Range(0, 40).Any(k => blocked(Around(pen, k / 40f)));
                if (clear)
                    spots.Add(pen);
            }
        }
        if (spots.Count == 0)
            return none;
        var chosen = spots.OrderBy(p => p.GetCenter().DistanceTo(barn.Box.GetCenter())).Take(4).ToList()[(hash >> 5) % Math.Min(4, spots.Count)];
        var c = new[] { chosen.Position, new Vector2(chosen.End.X, chosen.Position.Y), chosen.End, new Vector2(chosen.Position.X, chosen.End.Y) };
        // The pen's gate is on the side facing the yard's middle.
        var toward = (farm.Centre * farm.Frame) - chosen.GetCenter();
        int open = MathF.Abs(toward.X) > MathF.Abs(toward.Y) ? (toward.X > 0f ? 1 : 3) : (toward.Y > 0f ? 2 : 0);
        var spans = new List<(Vector2, Vector2)>();
        var posts = new List<Vector2>();
        for (int side = 0; side < 4; side++)
        {
            var a0 = c[side];
            var b0 = c[(side + 1) % 4];
            int count = Math.Max(1, (int)MathF.Round(a0.DistanceTo(b0) / 2.5f));
            var mid = (a0 + b0) / 2f;
            for (int i = 0; i < count; i++)
            {
                var a = a0.Lerp(b0, (float)i / count);
                var b = a0.Lerp(b0, (float)(i + 1) / count);
                bool gate = side == open && ((a + b) / 2f).DistanceTo(mid) < PenGateHalf;
                if (!(side == open && a.DistanceTo(mid) < PenGateHalf - 0.01f))
                    posts.Add(a);
                if (!gate)
                    spans.Add((a, b));
            }
        }

        // The tank in a corner, the rack along the side across from the gate, then the cattle where they fit.
        var rng = new Random(hash);
        var inner = chosen.Grow(-2f);
        var props = new List<Prop>
        {
            new(PropKind.Tank, c[(open + 2) % 4] + ((chosen.GetCenter() - c[(open + 2) % 4]).Normalized() * 2.6f), 0f, default),
        };
        var back = (c[(open + 2) % 4] + c[(open + 3) % 4]) / 2f;
        props.Add(new Prop(PropKind.Rack, back + ((chosen.GetCenter() - back).Normalized() * 1.6f), open % 2 == 0 ? 0f : 90f, default));
        Color[] coats = { new(0.42f, 0.2f, 0.1f), new(0.12f, 0.1f, 0.09f), new(0.55f, 0.45f, 0.38f), new(0.36f, 0.24f, 0.16f) };
        int want = 2 + rng.Next(4);
        for (int tries = 0; tries < 40 && props.Count(p => p.Kind == PropKind.Cattle) < want; tries++)
        {
            var at = new Vector2(inner.Position.X + ((float)rng.NextDouble() * inner.Size.X), inner.Position.Y + ((float)rng.NextDouble() * inner.Size.Y));
            float heading = (float)rng.NextDouble() * 360f;
            var coat = coats[rng.Next(coats.Length)];
            if (props.All(p => p.At.DistanceTo(at) > (p.Kind == PropKind.Cattle ? 2.6f : 3f)))
                props.Add(new Prop(PropKind.Cattle, at, heading, coat));
        }
        return (spans, posts, props);
    }

    // Trees filed by CellMetres square, so a clearance check reads only the cells round its point, not every tree by
    // the yard. The pen search checks many thousands of points a farm.
    private static Dictionary<(int, int), List<Vector2>> Cells(IEnumerable<Vector2> trees)
    {
        var cells = new Dictionary<(int, int), List<Vector2>>();
        foreach (var t in trees)
        {
            var key = ((int)MathF.Floor(t.X / CellMetres), (int)MathF.Floor(t.Y / CellMetres));
            if (!cells.TryGetValue(key, out var list))
                cells[key] = list = new List<Vector2>();
            list.Add(t);
        }
        return cells;
    }

    // Whether a tree stands within clear of p. Every clearance is under CellMetres, so the eight cells round p's hold them all.
    private static bool TreeNear(Dictionary<(int, int), List<Vector2>> cells, Vector2 p, float clear)
    {
        int cx = (int)MathF.Floor(p.X / CellMetres), cz = (int)MathF.Floor(p.Y / CellMetres);
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (cells.TryGetValue((cx + dx, cz + dz), out var list) && list.Exists(t => t.DistanceTo(p) < clear))
                    return true;
            }
        }
        return false;
    }

    // A point a fraction t of the way round a rectangle's sides.
    private static Vector2 Around(Rect2 r, float t)
    {
        // No corner array: the pen search calls this for every point it tries.
        Vector2 Corner(int k) => k switch { 0 => r.Position, 1 => new Vector2(r.End.X, r.Position.Y), 2 => r.End, _ => new Vector2(r.Position.X, r.End.Y) };
        float s = t * 4f;
        int side = Math.Min(3, (int)s);
        return Corner(side).Lerp(Corner((side + 1) % 4), s - side);
    }

    // A feed rack: a trough on the ground under a slatted frame, along one level unit way and across the other.
    private static void Rack(SurfaceTool st, Vector3 foot, Vector2 way, Vector2 side)
    {
        var along = new Vector3(way.X, 0f, way.Y);
        var across = new Vector3(side.X, 0f, side.Y);
        Box(st, foot + new Vector3(0f, 0.25f, 0f), along * 1.5f, new Vector3(0f, 0.3f, 0f), across * 0.45f);
        foreach (float s in new[] { -1.45f, 1.45f })
        {
            foreach (float t in new[] { -0.4f, 0.4f })
                Box(st, foot + (along * s) + (across * t) + new Vector3(0f, 0.75f, 0f), along * 0.05f, new Vector3(0f, 0.8f, 0f), across * 0.05f);
        }
        for (float s = -1.2f; s <= 1.25f; s += 0.4f)
            Box(st, foot + (along * s) + new Vector3(0f, 1.15f, 0f), along * 0.03f, new Vector3(0f, 0.4f, 0f), across * 0.03f);
        foreach (float t in new[] { -0.4f, 0.4f })
            Box(st, foot + (across * t) + new Vector3(0f, 1.55f, 0f), along * 1.5f, new Vector3(0f, 0.04f, 0f), across * 0.04f);
    }

    // A round stock tank: its galvanised wall, or (water) the dark water inside it.
    private static void Tank(SurfaceTool st, Vector3 foot, bool water)
    {
        const int Sides = 16;
        const float R = 1.3f, H = 0.6f;
        for (int k = 0; k < Sides; k++)
        {
            float a0 = MathF.Tau * k / Sides, a1 = MathF.Tau * (k + 1) / Sides;
            var p0 = new Vector3(MathF.Cos(a0) * R, 0f, MathF.Sin(a0) * R);
            var p1 = new Vector3(MathF.Cos(a1) * R, 0f, MathF.Sin(a1) * R);
            if (water)
            {
                foreach (var p in new[] { Vector3.Zero, p0, p1 })
                {
                    st.SetColor(new Color(0.16f, 0.2f, 0.22f));
                    st.SetNormal(Vector3.Up);
                    st.AddVertex(foot + p + new Vector3(0f, H - 0.08f, 0f));
                }
                continue;
            }
            var n = ((p0 + p1) / 2f).Normalized();
            float shade = 0.55f + (0.45f * Math.Clamp(n.Dot(new Vector3(0.4f, 0.8f, 0.45f).Normalized()), 0f, 1f));
            float u0 = a0 * R, u1 = a1 * R;
            foreach (var (p, uv) in new[] { (p0, new Vector2(u0, H)), (p1, new Vector2(u1, H)), (p1 + (Vector3.Up * H), new Vector2(u1, 0f)), (p0, new Vector2(u0, H)), (p1 + (Vector3.Up * H), new Vector2(u1, 0f)), (p0 + (Vector3.Up * H), new Vector2(u0, 0f)) })
            {
                st.SetColor(new Color(shade, shade, shade));
                st.SetNormal(n);
                st.SetUV(uv);
                st.AddVertex(foot + p + new Vector3(0f, -0.1f, 0f));
            }
        }
    }

    // A low-poly steer of boxes: body, head and four legs, facing heading degrees about y.
    private static void Steer(SurfaceTool st, Vector3 foot, float heading, Color coat)
    {
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(heading));
        Vector3 X(float s) => basis * new Vector3(s, 0f, 0f);
        Vector3 Y(float s) => new(0f, s, 0f);
        Vector3 Z(float s) => basis * new Vector3(0f, 0f, s);
        Box(st, foot + Y(1.05f), X(0.36f), Y(0.36f), Z(0.95f), coat);
        Box(st, foot + Y(1.2f) + Z(1.12f), X(0.19f), Y(0.22f), Z(0.26f), coat.Lightened(0.15f));
        foreach (float sx in new[] { -0.24f, 0.24f })
        {
            foreach (float sz in new[] { -0.7f, 0.7f })
                Box(st, foot + X(sx) + Z(sz) + Y(0.36f), X(0.08f), Y(0.36f), Z(0.08f), coat.Darkened(0.2f));
        }
    }

    /// <summary>A prop in a pen: its kind, ground point, heading in degrees in its yard's frame and, for cattle, coat.</summary>
    internal readonly record struct Prop(PropKind Kind, Vector2 At, float Heading, Color Coat);

    /// <summary>One farmstead's fence, in the world: the farmstead, whether it is derelict, the lane's gate point on the front line,
    /// its rail spans and posts. Then its pen's spans and posts, empty where none, and the pen's props.</summary>
    internal readonly record struct Farmstead(GeneratedFarms.Farmstead Farm, bool Derelict, Vector2 Gate, List<(Vector2 A, Vector2 B)> Spans,
        List<Vector2> Posts, List<(Vector2 A, Vector2 B)> PenSpans, List<Vector2> PenPosts, List<Prop> Props);
}
