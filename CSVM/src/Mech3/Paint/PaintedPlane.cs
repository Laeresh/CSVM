using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CSVM.Mech3.Scene;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>One triangle as a plane draws it at rest.</summary>
/// <param name="At">Where it stands in the plane's own frame, <paramref name="Rest"/> in the original model's rest frame, where
/// <see cref="SkinSurfaces"/> names it.</param>
/// <param name="Texture">The texture it wears, without extension, empty for none. <paramref name="Own"/> where a pack or a mod
/// names it, not the original model.</param>
/// <param name="Holes">Where that texture lets the view through, or null where it does nowhere.</param>
/// <param name="Passes">Whether paint goes past it when it wears no skin: a decal, a propeller.</param>
/// <param name="Clear">Whether its material lets any of the view through.</param>
public readonly record struct DrawnTriangle(
    PaintTriangle At, PaintTriangle Rest, string Texture, PaintHoles? Holes = null, bool Passes = false, bool Clear = false, bool Own = false);

/// <summary>What lies under a point of the view.</summary>
/// <param name="Target">The surface, or null on a part that takes no paint.</param>
/// <param name="X">The texel, as is <paramref name="Y"/>.</param>
/// <param name="TexelMetres">The size of one texel there, to turn a brush size in texels into metres.</param>
/// <param name="Tile">Which repeat of the texture it lies on, for <see cref="PaintedPlane.Places"/>.</param>
public readonly record struct PaintHit(PaintTarget? Target, int X, int Y, Vector3 At, Vector3 Normal, float TexelMetres, (int X, int Y) Tile)
{
    internal int Face { get; init; }
}

/// <summary>Where a texture is see-through. <paramref name="open"/> holds a flag per texel, rows top-down.</summary>
public sealed class PaintHoles(int width, int height, bool[] open)
{
    /// <summary>Whether the texture has a hole at a position in texture units. It repeats past its unit square.</summary>
    public bool At(float u, float v) =>
        open[(Math.Min((int)((v - MathF.Floor(v)) * height), height - 1) * width) + Math.Min((int)((u - MathF.Floor(u)) * width), width - 1)];
}

/// <summary>One place on the plane that shows an area of a skin, with the surface it is on. Its pieces are the
/// parts of triangles that show the area, each a convex outline in the plane's frame.</summary>
public sealed record PaintPlace(PaintTarget Target, (int X, int Y) Tile, IReadOnlyList<Vector3[]> Pieces);

/// <summary>What the painter's camera sees. Clip leads from the plane's frame to the clip space of a perspective
/// view. The eye is in that frame, and the size is in pixels. Points on it count down from the top left.</summary>
public sealed record PaintView(Projection Clip, Vector3 Eye, Vector2 Size)
{
    private readonly Projection _back = Clip.Inverse();

    // The rows of Clip that give the place on the view and the distance.
    private readonly System.Numerics.Vector4 _x = new(Clip.X.X, Clip.Y.X, Clip.Z.X, Clip.W.X);
    private readonly System.Numerics.Vector4 _y = new(Clip.X.Y, Clip.Y.Y, Clip.Z.Y, Clip.W.Y);
    private readonly System.Numerics.Vector4 _w = new(Clip.X.W, Clip.Y.W, Clip.Z.W, Clip.W.W);

    /// <summary>The view of a camera that stands at <paramref name="camera"/> in the plane's frame.</summary>
    public static PaintView Of(Transform3D camera, Projection lens, Vector2 size) =>
        new(lens * new Projection(camera.AffineInverse()), camera.Origin, size);

    /// <summary>The direction from the eye through a point of the view.</summary>
    public Vector3 Ray(Vector2 point)
    {
        var on = _back * new Vector4((point.X / Size.X * 2f) - 1f, 1f - (point.Y / Size.Y * 2f), 0f, 1f);
        return ((new Vector3(on.X, on.Y, on.Z) / on.W) - Eye).Normalized();
    }

    /// <summary>The pixels a metre spans that stands across the view at a place.</summary>
    public float PixelsPerMetre(Vector3 at)
    {
        var ray = at - Eye;
        var across = ray.Cross(MathF.Abs(ray.Normalized().Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized() * 0.01f;
        return Project(at - across) is { } a && Project(at + across) is { } b ? a.DistanceTo(b) / 0.02f : 0f;
    }

    /// <summary>A closed outline of places on the plane as it shows in the view. What lies behind the eye is cut off, so it
    /// can have fewer points, or none.</summary>
    public Vector2[] Outline(IReadOnlyList<Vector3> places)
    {
        const float Near = 0.01f;
        var shown = new List<Vector2>();
        float Far(Vector3 at) => System.Numerics.Vector4.Dot(_w, new System.Numerics.Vector4(at.Plain(), 1f));
        for (int i = 0; i < places.Count; i++)
        {
            Vector3 a = places[i], b = places[(i + 1) % places.Count];
            float far = Far(a), next = Far(b);
            if (far >= Near)
                shown.Add(Project(a)!.Value);
            if ((far >= Near) != (next >= Near) && Project(a.Lerp(b, (Near - far) / (next - far))) is { } cut)
                shown.Add(cut);
        }

        return shown.ToArray();
    }

    /// <summary>Where a place on the plane shows in the view, or null behind the eye.</summary>
    public Vector2? Project(Vector3 at) => Project(at.Plain()) is { } on ? new Vector2(on.X, on.Y) : null;

    internal System.Numerics.Vector2? Project(System.Numerics.Vector3 at)
    {
        var from = new System.Numerics.Vector4(at, 1f);
        float w = System.Numerics.Vector4.Dot(_w, from);
        return w < 1e-3f ? null : new System.Numerics.Vector2(
            ((System.Numerics.Vector4.Dot(_x, from) / w) + 1f) * 0.5f * Size.X, (1f - (System.Numerics.Vector4.Dot(_y, from) / w)) * 0.5f * Size.Y);
    }
}

/// <summary>
/// A plane as it is drawn, made ready for painting on it in 3D. Every triangle has its skin, its texels and its
/// surface on each side. It answers what a point of the view shows, and which texels make up a UV island.
/// It also finds where else the plane shows a texel. With it, <see cref="PaintProjection"/> turns a shape into texels.
/// Nothing in it changes once made, so threads can share it, and the plane's shape does not depend on its paint.
/// </summary>
public sealed class PaintedPlane
{
    // Points a side to find out which places show one texel.
    private const int Grid = 8;

    // The most faces of a plane without an original that are divided into parts.
    private const int MostInParts = 4000;

    // Two faces that share an edge both hold the points on it.
    private const float Inside = 1e-3f;

    private readonly Dictionary<PaintTarget, PaintSheet> _sheets = new();

    // The part of each triangle it was made from, and the part each part is hidden with (PaintParts.Hosts).
    private readonly int[] _drawn;
    private readonly int[] _hosts;

    // The same plane with nothing hidden, and what this one hides. The whole one keeps every other one made of it.
    private readonly PaintedPlane _whole;
    private readonly HashSet<int> _hidden = new();
    private readonly ConcurrentDictionary<string, PaintedPlane> _made = new();
    private readonly ConditionalWeakTable<IReadOnlyList<Vector3>, PaintedPlane> _behind = new();

    /// <summary>Takes the triangles <see cref="PlaneBuilder.DrawnTriangles"/> collects. It may run on any thread,
    /// and should: it takes up to some tenths of a second.</summary>
    /// <param name="surfaces">The surfaces of a texture (<see cref="PlaneSurfaces.Of"/>), null where it has none.</param>
    /// <param name="skins">The painted size in texels of every skin open in the document, by the name it has there.</param>
    /// <param name="stock">The original plane a model pack stands in for, whose parts its faces take, or null.</param>
    public PaintedPlane(IReadOnlyList<DrawnTriangle> drawn, Func<string, SkinSurfaces?> surfaces, IReadOnlyDictionary<string, (int Width, int Height)> skins, PlaneSurfaces? stock = null)
    {
        var named = new Dictionary<string, (string Skin, int Width, int Height)>(StringComparer.OrdinalIgnoreCase);
        var divided = new Dictionary<string, SkinSurfaces>(StringComparer.OrdinalIgnoreCase);
        foreach (string texture in drawn.Select(d => d.Texture).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (surfaces(texture) is { } known)
                divided[texture] = known;
            string name = PlanePainter.SkinNameFor(texture);
            if (skins.Keys.FirstOrDefault(s => s.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } skin)
                named[texture] = (skin, skins[skin].Width, skins[skin].Height);
        }

        // shortcut: a mod of more faces is one part, since finding parts takes 30 s at 18,000 faces. Speed PaintParts up if painters miss them.
        var from = stock?.Textures.Select(t => (Texture: t, Surfaces: stock.Of(t)!)).ToList() ?? divided.Select(d => (Texture: d.Key, Surfaces: d.Value)).ToList();
        var original = new List<(PaintTriangle Face, int Part)>();
        var parts = from.Sum(s => s.Surfaces.Faces.Count()) > MostInParts ? null : PaintParts.Of(from, out original);
        var on = new ((string? Surface, int Part) Front, (string? Surface, int Part) Back)[drawn.Count];
        Parallel.For(0, drawn.Count, i =>
        {
            var (rest, texture) = (drawn[i].Rest, drawn[i].Texture);
            var (front, back) = (0, 0);
            if (divided.TryGetValue(texture, out var its))
            {
                (front, back) = its.On(rest with { TwoSided = false }, placed: true);
                if (parts != null && (stock == null || stock.Of(texture) == its))
                {
                    on[i] = ((its.NameAt(front), parts[texture][front]), (its.NameAt(back), parts[texture][back]));
                    return;
                }
            }

            // A texture the original lacks, as a model pack's canopy can wear, or one laid out anew.
            int near = original.Count == 0 ? -1 : original.MinBy(o => SkinSurfaces.Apart(o.Face, rest.Centre)).Part;
            on[i] = ((its?.NameAt(front), near), (its?.NameAt(back), near));
        });

        var faces = new List<PaintFace>();
        for (int i = 0; i < drawn.Count; i++)
        {
            var (at, _, texture, holes, passes, _, _) = drawn[i];
            if (at.Normal.LengthSquared() < 1e-14f)
                continue;
            bool painted = named.TryGetValue(texture, out var skin);
            void Add(PaintTriangle t, (string? Surface, int Part) its)
            {
                var scale = painted ? new Vector2(skin.Width, skin.Height) : Vector2.One;
                Vector2 a = t.Ua * scale, ab = (t.Ub * scale) - a, ac = (t.Uc * scale) - a;
                float texels = MathF.Abs(ab.Cross(ac)), longest = MathF.Max((ac - ab).Length(), MathF.Max(ab.Length(), ac.Length()));
                var own = painted ? SheetOf(new PaintTarget(skin.Skin, its.Surface), skin.Width, skin.Height) : null;
                var shared = painted ? SheetOf(new PaintTarget(skin.Skin), skin.Width, skin.Height) : null;

                // A face under a texel wide can lie between the texel centres and would find none.
                bool thin = painted && texels <= longest;
                var face = new PaintFace
                {
                    A = t.A.Plain(),
                    AB = (t.B - t.A).Plain(),
                    AC = (t.C - t.A).Plain(),
                    Normal = t.Normal.Normalized().Plain(),
                    Ua = a.Plain(),
                    UAB = ab.Plain(),
                    UAC = ac.Plain(),
                    Holes = holes,
                    Unit = (Vector2.One / scale).Plain(),
                    Own = own,
                    Shared = shared,
                    Hides = painted || !passes,
                    Part = its.Part,
                    Texel = MathF.Sqrt(t.Normal.Length() / MathF.Max(texels, MathF.Max(longest, 1f))),
                    Thin = thin,
                };
                faces.Add(face);
                own?.Add(face);
                if (shared != own)
                    shared?.Add(face);
            }

            Add(at with { TwoSided = false }, on[i].Front);
            if (at.TwoSided)
                Add(at.Reversed with { TwoSided = false }, on[i].Back);
        }

        Middle = drawn.Aggregate(Vector3.Zero, (sum, d) => sum + d.At.A) / Math.Max(drawn.Count, 1);
        Faces = faces.ToArray();
        Tree = new FaceTree(Faces);

        (Texel, Grain) = (Median(f => f.Texel), Median(ShortSide));
        (_whole, _drawn) = (this, Array.ConvertAll(on, o => o.Front.Part));
        _hosts = PaintParts.Hosts(original, Faces);
        Parts = Faces.Where(f => f.Part >= 0).Select(f => _hosts[f.Part]).Distinct().Order().ToArray();
    }

    // The whole plane without some of its parts.
    private PaintedPlane(PaintedPlane whole, HashSet<int> hidden)
    {
        (_whole, _hidden, _sheets, _drawn, _hosts) = (whole, hidden, whole._sheets, whole._drawn, whole._hosts);
        (Faces, Parts, Middle, Texel, Grain) = (whole.Faces, whole.Parts, whole.Middle, whole.Texel, whole.Grain);
        Tree = new FaceTree(Faces, f => !IsHidden(f));
    }

    /// <summary>Gets the parts that can be hidden, each with the small ones that stand on it. None where the plane is not
    /// divided.</summary>
    public IReadOnlyList<int> Parts { get; }

    /// <summary>Gets a value indicating whether some part is hidden, so nothing sees, meets or paints it.</summary>
    public bool HidesSome => _hidden.Count > 0;

    /// <summary>Gets a place on each hidden part, for <see cref="PaintPlacing.Behind"/>, or null where none is.</summary>
    public IReadOnlyList<Vector3>? HiddenPlaces => !HidesSome ? null
        : Faces.Where(IsHidden).GroupBy(f => _hosts[f.Part]).OrderBy(g => g.Key).Select(g => g.MaxBy(f => System.Numerics.Vector3.Cross(f.AB, f.AC).Length())!.At(1f / 3, 1f / 3).Godot()).ToArray();

    /// <summary>Gets the metres one texel spans on the plane: half its painted area has smaller ones, half larger. It turns
    /// a brush size in texels into one size for the whole plane, so a stroke keeps its width from skin to skin.</summary>
    public float Texel { get; }

    /// <summary>Gets the finest detail in metres that much of the plane can show one way. Half its painted area has texels
    /// whose shorter side is under it. A pattern that keeps to it looks much alike on a texture of any density.</summary>
    public float Grain { get; }

    /// <summary>Gets a place amid the plane, for a point of the view that meets none of it.</summary>
    public Vector3 Middle { get; }

    internal PaintFace[] Faces { get; }

    /// <summary>Gets the faces that are not hidden.</summary>
    internal FaceTree Tree { get; }

    /// <summary>Works out the texels of every surface, which the first stroke there waits for otherwise: up to a second for
    /// a wide brush. Any thread may call it, also while the plane is in use.</summary>
    public void Ready() => Parallel.ForEach(_sheets.Values.Where(s => s.Target.Surface != null), s => s.Ready());

    /// <summary>What a point of the view shows, or null past the plane. It looks through holes in a texture, past
    /// decals and past propellers.</summary>
    public PaintHit? Pick(PaintView view, Vector2 point)
    {
        float reach = float.MaxValue;
        var (from, ray) = PaintProjection.Way(view.Eye.Plain(), (view.Eye + (view.Ray(point) * view.Eye.DistanceTo(Middle))).Plain());
        int f = Tree.Hit(from, ray, ref reach, any: false, out float b, out float c);
        if (f < 0)
            return null;
        var face = Faces[f];
        if (face.Own is not { } sheet)
            return new PaintHit(null, 0, 0, face.At(b, c).Godot(), face.Normal.Godot(), face.Texel, default) { Face = f };
        var uv = face.Uv(b, c);
        int x = (int)MathF.Floor(uv.X), y = (int)MathF.Floor(uv.Y), atX = Mathf.PosMod(x, sheet.Width), atY = Mathf.PosMod(y, sheet.Height);
        return new PaintHit(sheet.Target, atX, atY, face.At(b, c).Godot(), face.Normal.Godot(), face.Texel, ((x - atX) / sheet.Width, (y - atY) / sheet.Height)) { Face = f };
    }

    /// <summary>The place that shows a point of a skin's or a surface's texture, or null where the plane shows it nowhere. Of
    /// several, one on <paramref name="near"/> comes first.</summary>
    public PaintHit? On(PaintTarget target, Vector2 texel, PaintTarget? near = null)
    {
        PaintHit? found = null;
        for (int f = 0; f < Faces.Length; f++)
        {
            var face = Faces[f];
            if (face.Thin || face.Own is not { } own || (found != null && own.Target != near) || (target.Surface == null ? face.Shared! : own).Target != target)
                continue;

            // A face can lie on several repeats of the texture.
            System.Numerics.Vector2 p = face.Ua + face.UAB, q = face.Ua + face.UAC;
            var low = System.Numerics.Vector2.Min(face.Ua, System.Numerics.Vector2.Min(p, q)) - System.Numerics.Vector2.One;
            var high = System.Numerics.Vector2.Max(face.Ua, System.Numerics.Vector2.Max(p, q)) + System.Numerics.Vector2.One;
            for (int ty = (int)MathF.Ceiling((low.Y - texel.Y) / own.Height); (ty * own.Height) + texel.Y <= high.Y; ty++)
            {
                for (int tx = (int)MathF.Ceiling((low.X - texel.X) / own.Width); (tx * own.Width) + texel.X <= high.X; tx++)
                {
                    var at = texel + new Vector2(tx * own.Width, ty * own.Height);
                    if (!Shows(face, at, -Inside))
                        continue;
                    var (b, c) = PaintProjection.Weights(face, at.X, at.Y);
                    var hit = new PaintHit(own.Target, (int)MathF.Floor(texel.X), (int)MathF.Floor(texel.Y), face.At(b, c).Godot(), face.Normal.Godot(), face.Texel, (tx, ty)) { Face = f };
                    if (near == null || own.Target == near)
                        return hit;
                    found ??= hit;
                }
            }
        }

        return found;
    }

    /// <summary>The part of the plane under a point of the view (docs/formats/paint.md, "Parts"), or null past the plane.</summary>
    public int? PartUnder(PaintView view, Vector2 point) => Pick(view, point) is { } hit ? Faces[hit.Face].Part : null;

    /// <summary>The UV island of <paramref name="target"/> that holds a texel, with the margin around it, or null
    /// where the plane shows nothing. On a shared skin, islands that lie over each other are one.</summary>
    public PaintMask? Island(PaintTarget target, int x, int y) => _sheets.GetValueOrDefault(target)?.Island(x, y);

    /// <summary>Fills <paramref name="document"/>'s texels of one colour around a texel, as far as its UV island goes, and the
    /// margin beside them. Nothing happens on a texel the plane never shows. A skin with no face on the plane fills
    /// by colour alone. On a surface's own copy, what only hidden faces show stays as it is.</summary>
    public IReadOnlyList<PaintChange> Fill(PaintDocument document, PaintTarget target, int x, int y, int tolerance, PaintMask? selection = null)
    {
        if (_sheets.GetValueOrDefault(target) is not { } sheet)
            return document.Fill(target, x, y, tolerance, selection: selection);
        (x, y) = sheet.Repeated(x, y);
        if (sheet.Island(x, y, margin: false) is not { } island)
            return Array.Empty<PaintChange>();
        if (target.Surface != null && sheet.Faces.Any(IsHidden))
            island = PaintClip.Cut(island, sheet.ShownBy(f => !IsHidden(f)));
        return document.Region(target, x, y, tolerance, island, selection) is { } found
            ? document.Cover(target, sheet.WithMargin(found), selection) : Array.Empty<PaintChange>();
    }

    /// <summary>The one of <see cref="Parts"/> under a point of the view, or null past the plane.</summary>
    public int? HidePartUnder(PaintView view, Vector2 point) => PartUnder(view, point) is >= 0 and int part ? _hosts[part] : null;

    /// <summary>This plane with those of its <see cref="Parts"/> hidden and no others. One that would hide them all hides none.
    /// The answer for the same parts is the same one, so what is worked out for it can be kept.</summary>
    public PaintedPlane Hiding(IEnumerable<int> parts)
    {
        var hidden = Parts.Intersect(parts).ToHashSet();
        return hidden.Count == 0 || hidden.Count == Parts.Count ? _whole
            : _whole._made.GetOrAdd(string.Join(' ', hidden.Order()), _ => new PaintedPlane(_whole, hidden));
    }

    /// <summary>This plane without one more of its <see cref="Parts"/>, or as it is where that is the last.</summary>
    public PaintedPlane Without(int part) => _hidden.Count + 1 < Parts.Count ? Hiding(_hidden.Append(part)) : this;

    /// <summary>This plane with one of its <see cref="Parts"/> and nothing else.</summary>
    public PaintedPlane Only(int part) => Hiding(Parts.Where(p => p != part));

    /// <summary>This plane as <paramref name="item"/> was placed on it, whatever is hidden now.</summary>
    public PaintedPlane For(PaintPlacing item) => item.Behind is not { } places ? _whole
        : _whole._behind.GetValue(places, _ => Hiding(places.Select(p => _whole.Faces.Where(f => f.Part >= 0).MinBy(f => Apart(f, p)) is { } near ? _hosts[near.Part] : -1)));

    /// <summary>Which of the triangles it was made from are hidden, or null where none is.</summary>
    public bool[]? HiddenTriangles() => HidesSome ? Array.ConvertAll(_drawn, IsHidden) : null;

    /// <summary>The surfaces of a skin that stand on the plane, in no order worth showing.</summary>
    public IEnumerable<string> SurfacesOf(string skin) => _sheets.Keys.Where(t => t.Surface != null && string.Equals(t.Skin, skin, StringComparison.OrdinalIgnoreCase)).Select(t => t.Surface!);

    /// <summary>255 on every texel a surface shows and on the margin around its islands, or null for one with no face on the
    /// plane. Paint anywhere else on its own copy shows nowhere.</summary>
    public PaintMask? Shown(PaintTarget target) => _sheets.GetValueOrDefault(target)?.All();

    /// <summary>Every place on the plane that shows texels of <paramref name="area"/> of a skin, but for the one under
    /// <paramref name="except"/>. That is where paint on the shared skin lands. With <paramref name="except"/>, a place counts
    /// only where it shows a texel that one shows too: what lies beside it in the texture is none.</summary>
    public IReadOnlyList<PaintPlace> Places(string skin, PaintArea area, PaintHit? except = null)
    {
        var places = new Dictionary<(PaintTarget Target, (int X, int Y) Tile), List<Vector3[]>>();
        if (!_sheets.TryGetValue(new PaintTarget(skin), out var sheet))
            return Array.Empty<PaintPlace>();
        var texels = except is { Target: not null } under ? Common(sheet, area, under) : null;
        var showing = new HashSet<(PaintTarget, (int, int))>();
        foreach (var face in sheet.Faces.Where(f => !f.Thin))
        {
            System.Numerics.Vector2 b = face.Ua + face.UAB, c = face.Ua + face.UAC;
            var low = System.Numerics.Vector2.Min(face.Ua, System.Numerics.Vector2.Min(b, c));
            var high = System.Numerics.Vector2.Max(face.Ua, System.Numerics.Vector2.Max(b, c));
            for (int ty = (int)MathF.Floor((low.Y - area.Bottom) / sheet.Height) + 1; (ty * sheet.Height) + area.Y < high.Y; ty++)
            {
                for (int tx = (int)MathF.Floor((low.X - area.Right) / sheet.Width) + 1; (tx * sheet.Width) + area.X < high.X; tx++)
                {
                    var key = (face.Own!.Target, (tx, ty));
                    if (except is { } hit && hit.Target == key.Target && hit.Tile == key.Item2)
                        continue;
                    var piece = Cut(face, (tx * sheet.Width) + area.X, (ty * sheet.Height) + area.Y, area.Width, area.Height);
                    if (piece.Length < 3)
                        continue;
                    if (texels?.Exists(t => Shows(face, t + new Vector2(tx * sheet.Width, ty * sheet.Height), Inside)) == true)
                        showing.Add(key);
                    if (!places.TryGetValue(key, out var pieces))
                        places[key] = pieces = new List<Vector3[]>();
                    pieces.Add(piece);
                }
            }
        }

        return places.Where(p => texels == null || showing.Contains(p.Key)).Select(p => new PaintPlace(p.Key.Target, p.Key.Tile, p.Value)).ToArray();
    }

    /// <summary>The corners of the faces of one of <see cref="Parts"/>.</summary>
    internal IEnumerable<Vector3> CornersOf(int part) => Faces.Where(f => f.Part >= 0 && _hosts[f.Part] == part).SelectMany(f => new[] { f.A.Godot(), (f.A + f.AB).Godot(), (f.A + f.AC).Godot() });

    internal bool IsHidden(PaintFace face) => IsHidden(face.Part);

    private static float Apart(PaintFace face, Vector3 to) =>
        SkinSurfaces.Apart(new PaintTriangle(face.A.Godot(), (face.A + face.AB).Godot(), (face.A + face.AC).Godot(), default, default, default, string.Empty, false), to);

    // The metres a face's texel spans along the way it is stretched least.
    private static float ShortSide(PaintFace face)
    {
        if (face.Thin)
            return face.Texel;
        var across = (face.AB * face.UAC.Y) - (face.AC * face.UAB.Y);
        var down = (face.AC * face.UAB.X) - (face.AB * face.UAC.X);
        float a = across.LengthSquared(), b = down.LengthSquared(), skew = System.Numerics.Vector3.Dot(across, down);
        float shortest = ((a + b) / 2f) - MathF.Sqrt(((a - b) * (a - b) / 4f) + (skew * skew));
        return MathF.Sqrt(MathF.Max(shortest, 0f)) / MathF.Abs(System.Numerics.Vector2.Cross(face.UAB, face.UAC));
    }

    // Some points of an area that the place under a hit shows. Null where its faces are too thin to show any.
    private static List<Vector2>? Common(PaintSheet sheet, PaintArea area, PaintHit hit)
    {
        var tile = new Vector2(hit.Tile.X * sheet.Width, hit.Tile.Y * sheet.Height);
        var own = sheet.Faces.Where(f => !f.Thin && f.Own!.Target == hit.Target).ToArray();
        var points = new List<Vector2> { new(hit.X + 0.5f, hit.Y + 0.5f) };
        for (int i = 0; i < Grid * Grid; i++)
            points.Add(new Vector2(area.X + (((i % Grid) + 0.5f) * area.Width / Grid), area.Y + (((i / Grid) + 0.5f) * area.Height / Grid)));
        points.RemoveAll(p => !Array.Exists(own, f => Shows(f, p + tile, 0f)));
        return points.Count == 0 ? null : points;
    }

    // Whether a point of the texture lies on a face, at least so far inside it as a share of its size.
    private static bool Shows(PaintFace face, Vector2 point, float inside)
    {
        var (b, c) = PaintProjection.Weights(face, point.X, point.Y);
        return b >= inside && c >= inside && b + c <= 1f - inside;
    }

    // The part of a face that shows a rectangle of the texture, cut at one edge of it after the other.
    private static Vector3[] Cut(PaintFace face, float x, float y, float width, float height)
    {
        var corners = new List<(System.Numerics.Vector2 Uv, System.Numerics.Vector3 At)> { (face.Ua, face.A), (face.Ua + face.UAB, face.A + face.AB), (face.Ua + face.UAC, face.A + face.AC) };
        foreach (Func<System.Numerics.Vector2, float> inside in new Func<System.Numerics.Vector2, float>[] { p => p.X - x, p => x + width - p.X, p => p.Y - y, p => y + height - p.Y })
        {
            var before = corners;
            corners = new List<(System.Numerics.Vector2 Uv, System.Numerics.Vector3 At)>();
            for (int i = 0; i < before.Count; i++)
            {
                var (p, q) = (before[i], before[(i + 1) % before.Count]);
                float dp = inside(p.Uv), dq = inside(q.Uv);
                if (dp > 0f)
                    corners.Add(p);
                if ((dp > 0f) != (dq > 0f))
                    corners.Add((System.Numerics.Vector2.Lerp(p.Uv, q.Uv, dp / (dp - dq)), System.Numerics.Vector3.Lerp(p.At, q.At, dp / (dp - dq))));
            }
        }

        return corners.Select(c => c.At.Godot()).ToArray();
    }

    private bool IsHidden(int part) => _hidden.Count > 0 && part >= 0 && _hidden.Contains(_hosts[part]);

    // Half the painted area has a smaller size, half a larger one.
    private float Median(Func<PaintFace, float> size)
    {
        var wearing = Faces.Where(f => f.Own != null).Select(f => (Size: size(f), Area: System.Numerics.Vector3.Cross(f.AB, f.AC).Length())).OrderBy(f => f.Size).ToArray();
        float half = wearing.Sum(f => f.Area) / 2f;
        return wearing.FirstOrDefault(f => (half -= f.Area) <= 0f).Size;
    }

    private PaintSheet SheetOf(PaintTarget target, int width, int height)
    {
        if (!_sheets.TryGetValue(target, out var sheet))
            _sheets[target] = sheet = new PaintSheet(target, width, height);
        return sheet;
    }
}
