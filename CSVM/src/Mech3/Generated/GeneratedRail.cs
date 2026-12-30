using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// A generated world's rail line, a line of kind Rail on the line layer (<see cref="GeneratedLines"/>), laid beside the river
/// on the profile's rail keys. It keeps one bank and takes each water gap's bench. It crosses the river only where two
/// gaps' benches lie on opposite banks, inside the later gap. Its grade and curves are limited, and its ground is graded to a
/// formation clear of every line's water. Each creek it crosses is bridged; river crossings and deep cuts are left as
/// unbuilt spans, and sidings as data, on hash layer 850. Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedRail.cs.
/// </summary>
public sealed class GeneratedRail
{
    /// <summary>Metres between a siding's track and the main line's, and the run of the turnout onto it at each end.</summary>
    public const float SidingOffset = 4.5f, Turnout = 60f;

    /// <summary>Metres past the formation's edge a tree or stone keeps off: about the toe of a low embankment.</summary>
    public const float Shoulder = 6f;

    /// <summary>Metres past the formation's edge the drawn embankment or cut slope reaches (<see cref="GeneratedTrack"/>).</summary>
    public const float Skirt = 38f;

    /// <summary>The most the skirt's reach stretches over a fill deeper than it meets at 2 in 3.</summary>
    public const float SkirtStretch = 3f;

    /// <summary>Metres behind a face where the ground steps from the cutting's floor up to the hill. The 1.6 m headwall hides
    /// the step.</summary>
    public const float StepBehind = 0.8f;

    /// <summary>Half the built bore's width over its lining, metres: the large bore's 20 and 1.2.</summary>
    public static readonly float BoreHalf = SetPieceKit.Bore(false).HalfWidth + 1.2f;

    /// <summary>Metres past a line's water edge a cut keeps off entirely.</summary>
    internal const float WaterInner = 8f;

    // Metres between the line's points, as the water lines'.
    private const float Step = 16f;

    // The side of the index's cells, metres.
    private const float CellMetres = 128f;

    // The side of the squares Within keeps a clearance for; it divides CellMetres.
    private const float ClearMetres = 32f;

    // A cut is graded flat this far past the formation's edge. So every corner of a 64 m ground quad holding the formation
    // is cut, and no ground stands over the bed.
    private const float CutCore = 96f;

    // The ground under the formation lies this far below it, so the drawn bed stands on it.
    private const float Sink = 0.3f;

    // The river's line is averaged over this many metres either way into the rail's axis, so the rail ignores the meanders.
    private const float AxisMetres = 400f;

    // The clearance the rail needs is held over this many metres either way, then averaged over as many: long tangents.
    private const float HoldMetres = 300f;

    // The run over which the rail crosses from one bank to the other, centred on its gap.
    private const float CrossMetres = 800f;

    // What a gap passed off its bench costs. Deep cut costs the sum of squared metres past 3 m a point.
    private const float OffBenchCost = 1500f;

    // Metres over the river's water the viaduct carries the line at the crossing. At 28 over the rail's least 2 the arches
    // spring 7 m over the water and pass the largest plane (decision 32).
    private const float ViaductAbove = 28f;

    // The most bays a river viaduct takes, and the metres its abutments' pier lines keep off the water.
    private const int ViaductBays = 7;
    private const float AbutmentClear = 10f, CreekClear = 60f;

    // The most spans a trestle over a river runs on either side of its water, about 700 m.
    private const int TrestleSpans = 60;

    // The highest fill a trestle over a river ends on, metres.
    private const float TrestleBank = 8f;

    // Metres the grade's limit may lift a viaduct's formation over its planned height, read as the end fills are planned.
    // Over seeds 1 to 40 it lifts it up to 9 m.
    private const float FillLift = 10f;

    // Metres under its water's level a ground corner in a river stays when an abutment's foot is raised.
    private const float WetUnder = 0.1f;

    // River metres either way of the planned crossing a viaduct's site is sought, and the least turn off the river, degrees.
    private const float SiteReach = 800f, SiteTurnLeast = 20f;

    // The depth under the formation an open route's viaduct reaches somewhere along it, metres: the kit's springing and a
    // short pier. There an arch reads as a bridge, not as an arcade standing on the ground.
    private const float ViaductDeep = 25f;

    // Metres a point of an open route's viaduct span may stand off the chord between its ends. The kit's deck is straight.
    // A bent span is relaid on a chord this many metres longer at each end, at most this many times.
    private const float StraightOff = 0.05f, RelayMargin = 64f;
    private const int RelaysMost = 3;

    // Metres either side of a bent span over which a nudge onto its chord eases out.
    private const float RelayEase = 400f;

    // Metres an open route's viaduct end fill may lift the drawn ground at an abutment's pier line, over the quads it shares with it.
    private const float FillLiftsGround = 10f;

    // The most metres of viaduct and tunnel an open route may need. Land that asks more, or a viaduct deeper than the kit's piers reach, lays no rail.
    private const float OpenSpansMost = 1200f;

    // The passes of a three-point mean that round an open route's changes of grade into vertical curves of about 200 m.
    private const int VerticalPasses = 40;

    // Metres over the water through a gap, and how far inside the gap floor's edge the formation's edge keeps. The inset
    // lets the 64 m ground carry the bench without notching the wall.
    private const float GapAbove = 6f, GapInset = 48f;

    // The share of seeds whose line may cut through a ridge nose where the river loops, and the shortest chord tried.
    private const float TunnelShare = 0.67f, ChordMin = 600f, ChordMax = 4000f;

    // A chord's least and most run under a third of the tunnel depth, metres. The eased grade lengthens the drawn span\r
    // by up to 300 m, so the most keeps a tunnel under 1.5 km.
    private const float TunnelMin = 300f, TunnelMax = 1150f;

    // Metres the ground is clamped under the formation's height out from its middle: past every 64 m quad holding it.
    private const float ClampMetres = 92f;

    // How far inside the border block the line stops, metres.
    private const float EndMargin = 200f;

    // Metres an open route is held level either side of each mirror, so it meets its image without a crease.
    private const float MirrorLevel = 200f;

    // Metres past a line's water edge where a cut is whole again.
    private const float WaterOuter = 32f;

    // The same for a fill. A raised ground corner tilts every 64 m triangle it shares, so a fill keeps a diagonal off the
    // water. The formation stands on its drawn embankment there.
    private const float FillInner = 64f, FillOuter = 96f;

    // The built bore's lining thickness and the margin of ground kept over it, metres.
    private const float Lining = 1.2f, CoverMargin = 1.5f;

    // A portal's cutting: the headwall's half width, the wing walls' splay to 13 m more, the cut's slope and its reach
    // before the face, metres.
    private const float HeadwallHalf = 32f, WingSplay = 13f, CutSlope = 1.5f, CutReach = 64f;

    // Metres behind a face the cutting's side slopes first rise.
    private const float FaceClear = 12f;

    // Metres a portal's cutting floor lies under the formation: just under the bore's floor, so the two never fight.
    private const float PortalFloor = 0.05f;

    // Metres the drawn ground may stand over the formation's middle and edges along an unbuilt tunnel laid as plain track.
    private const float FlatOver = 0.01f;

    // The hill raised over the bore behind a portal, metres over the formation, and how far in it reaches.
    private const float HillRise = 28f, HillReach = 160f;

    // The built bore is the large one, so the Balmoral passes.
    private static readonly (float HalfWidth, float Wall, float Rise) Bore = SetPieceKit.Bore(false);

    // The ground a built bore keeps over its formation: the crown, the lining and a margin.
    private static readonly float Cover = Bore.Wall + Bore.Rise + Lining + CoverMargin;

    private readonly GeneratedWorld.Grid _grid;
    private readonly GeneratedLines _lines;
    private readonly BiomeProfile.LineTune _t;
    private readonly List<GeneratedLines.LinePoint> _points = new();
    private readonly List<Span> _viaducts = new();
    private readonly List<Span> _tunnels = new();
    private readonly List<Bridge> _bridges = new();
    private readonly List<Siding> _sidings = new();
    private readonly Dictionary<(int, int), List<int>> _cells = new();
    private readonly GeneratedLines.SquareCache<float> _clearance;

    // Each built portal: its face's middle, the unit way into the bore, the formation's height there and its hill's reach.
    private readonly List<(Vector2 At, Vector2 In, float Y, float Hill)> _faces = new();

    // Metres along the line inside the map's inner square, where sidings may lie (Inside).
    private (float From, float To) _inside;

    private GeneratedRail(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune tune)
    {
        _grid = grid;
        _clearance = new GeneratedLines.SquareCache<float>(grid, ClearMetres, Clearance);
        _lines = lines;
        _t = tune;
    }

    /// <summary>The line itself: each point's Water is the formation's height, its Width the formation's, its Floor and Gap
    /// the river's beside it. It runs downstream as the river does.</summary>
    public GeneratedLines.Line Line { get; private set; } = null!;

    /// <summary>Where the line crosses the river, a viaduct's place, left unbuilt.</summary>
    public IReadOnlyList<Span> Viaducts => _viaducts;

    /// <summary>Where the line runs deeper than the tunnel depth under the ground, a tunnel's place. It is built where the
    /// ground covers the bore, a narrow or short hill by a short bore, its ends the portals' faces. On the open route a
    /// stretch no bore takes is plain track. Beside a river so is one whose hill the cut has taken.</summary>
    public IReadOnlyList<Span> Tunnels => _tunnels;

    /// <summary>Each creek crossing's bridge.</summary>
    public IReadOnlyList<Bridge> Bridges => _bridges;

    /// <summary>The short parallel spurs on straight level reaches, where towns can stand.</summary>
    public IReadOnlyList<Siding> Sidings => _sidings;

    /// <summary>Half the formation's width, metres.</summary>
    public float HalfWidth => 0.5f * _t.RailFormation;

    /// <summary>The built portals' faces: each one's middle, the unit way into the bore, the formation's height and the hill's reach.</summary>
    public IReadOnlyList<(Vector2 At, Vector2 In, float Y, float Hill)> Faces => _faces;
    /// <summary>Metres from the middle the earthwork reaches: a cut reaches farther than a fill.</summary>
    internal float Reach => HalfWidth + Math.Max(_t.RailCore, CutCore) + _t.RailEase;

    // The least radius a siding's reach counts as straight on: past the route's own curves, so a siding lies on a tangent.
    private float Tangent => Math.Max(1500f, 2f * _t.RailCurve);

    /// <summary>Whether metres <paramref name="along"/> the line fall in a viaduct's or a tunnel's span, where no track is drawn.</summary>
    public bool Unbuilt(float along) => _viaducts.Concat(_tunnels).Any(s => along >= s.From && along <= s.To);

    /// <summary>The siding beside metres <paramref name="along"/> the line on <paramref name="side"/>, null where none is.</summary>
    public Siding? SidingAt(float along, float side)
    {
        foreach (var s in _sidings)
        {
            if (along >= s.From && along <= s.To && MathF.Sign(side) == s.Side)
                return s;
        }
        return null;
    }

    /// <summary>Whether a world point lies on the rail's bed: the formation and its shoulder, a siding's beside it. Not over a tunnel.</summary>
    public bool OnBed(float x, float z)
    {
        if (InCutting(x, z))
        {
            return true;
        }
        if (Nearest(x, z, HalfWidth + Shoulder + SidingOffset) is not { } n)
        {
            return false;
        }
        // A loop, not Any: this is asked per tree, and a capturing lambda allocates on every call.
        foreach (var s in _tunnels)
        {
            if (n.Point.Along >= s.From && n.Point.Along <= s.To)
            {
                return false;
            }
        }
        return n.Distance <= HalfWidth + Shoulder + (SidingAt(n.Point.Along, n.Side) != null ? SidingOffset : 0f);
    }

    /// <summary>Metres from the middle the drawn skirt reaches toward <paramref name="side"/> (a unit vector) at a point of the
    /// line at <paramref name="at"/>, formation <paramref name="y"/>. Over a fill deeper than <see cref="Skirt"/> meets at 2 in 3 it
    /// stretches, up to <see cref="SkirtStretch"/> times, until the slope meets <paramref name="ground"/>.</summary>
    public float SkirtReach(Func<float, float, float> ground, Vector2 at, float y, Vector2 side)
    {
        float stretch = 1f;
        while (stretch < SkirtStretch && ground(at.X + (side.X * (HalfWidth + (Skirt * stretch))), at.Y + (side.Y * (HalfWidth + (Skirt * stretch)))) < y - (Skirt * stretch / 1.5f))
        {
            stretch += 0.25f;
        }
        return HalfWidth + (Skirt * stretch);
    }

    /// <summary>Whether the rail's earthwork comes within <paramref name="margin"/> metres of a world point.</summary>
    public bool Near(float x, float z, float margin) => Nearest(x, z, Reach + margin) is { } n && n.Distance - Reach < margin;

    /// <summary>The line's point nearest a world point, folded about the border block's middle: the distance, and the side, +1
    /// right looking downstream. Null past <paramref name="within"/>, or past the earthwork's reach.</summary>
    public GeneratedLines.Nearby? Nearest(float x, float z, float within)
    {
        // A plain mirror, not the ridge field's rounded fold. The line is laid in world space up to the mirror and meets it
        // square, so its image is the line itself carried on (CarryBesideRiver).
        var q = _grid.Centre + new Vector2(GeneratedWorld.FoldBorder(x - _grid.Centre.X, _grid.HalfExtent, _grid.BorderMetres),
            GeneratedWorld.FoldBorder(z - _grid.Centre.Y, _grid.HalfExtent, _grid.BorderMetres));
        if (!_cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list))
        {
            return null;
        }
        GeneratedLines.Nearby? best = null;
        foreach (int k in list)
        {
            float d = Distance(k, q);
            best = d <= within && (best == null || d < best.Value.Distance) ? Project(k, q) : best;
        }
        return best;
    }

    /// <summary>Whether the centreline lies within <paramref name="within"/> metres, as <see cref="Nearest"/> says. A 32 m
    /// square whose clearance passes <paramref name="within"/> skips the look.</summary>
    public bool Within(float x, float z, float within)
    {
        var q = _grid.Centre + new Vector2(GeneratedWorld.FoldBorder(x - _grid.Centre.X, _grid.HalfExtent, _grid.BorderMetres),
            GeneratedWorld.FoldBorder(z - _grid.Centre.Y, _grid.HalfExtent, _grid.BorderMetres));
        var square = ((int)MathF.Floor(q.X / ClearMetres), (int)MathF.Floor(q.Y / ClearMetres));
        return _clearance[square] <= within && Nearest(x, z, within) != null;
    }

    /// <summary>The built viaducts' pieces stood in the world, each by its own origin on the deck's datum. The works, a
    /// piece with no height, stand on <paramref name="ground"/>.</summary>
    public IEnumerable<GeneratedWorld.PlacedObject> ViaductModels(Func<float, float, float> ground)
    {
        foreach (var s in _viaducts.Where(s => s.Pieces != null))
        {
            var start = new Vector2(s.Start.X, s.Start.Z);
            var dir = (new Vector2(s.End.X, s.End.Z) - start).Normalized();
            var side = new Vector2(-dir.Y, dir.X);
            foreach (var p in s.Pieces!)
            {
                var at = start + (dir * p.Along) + (side * p.Across);
                yield return float.IsNaN(p.Y)
                    ? new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(at.X, ground(at.X, at.Y), at.Y), s.StartHeading + p.Heading, 8f)
                    : new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(at.X, s.Start.Y + p.Y, at.Y), s.StartHeading + p.Heading, 8f, Origin: true);
            }
        }
    }

    /// <summary>The built tunnels' pieces stood in the world, each by its origin on the formation where it stands. Each turns
    /// with the line there, which may curve and climb in a bore. The works stand on <paramref name="ground"/>.</summary>
    public IEnumerable<GeneratedWorld.PlacedObject> TunnelModels(Func<float, float, float> ground)
    {
        foreach (var s in _tunnels.Where(s => s.Pieces != null))
        {
            foreach (var o in BoreOf(s))
            {
                yield return o;
            }
            foreach (var p in s.Pieces!.Where(p => SetPieceKit.LengthOf(p.Model) == 0f))
            {
                var on = GeneratedLines.At(Line, s.From + p.Along);
                var at = on.At + (new Vector2(-on.Direction.Y, on.Direction.X) * p.Across);
                yield return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(at.X, ground(at.X, at.Y), at.Y), Heading(on.Direction) + p.Heading, 8f);
            }
        }
    }

    /// <summary>A built tunnel's bore pieces, the portals and linings, in the order its <see cref="Span.Pieces"/> hold them.</summary>
    public IEnumerable<GeneratedWorld.PlacedObject> BoreOf(Span s) =>
        s.Pieces!.Where(p => SetPieceKit.LengthOf(p.Model) > 0f).Select(p => Bored(s, p, SetPieceKit.LengthOf(p.Model)));

    /// <summary>The ground under a world point where a built portal cuts or covers it, from the <paramref name="plain"/>
    /// ground there. Before each face a cutting at the formation runs between the wing walls; behind it a hill closes over
    /// the bore. Elsewhere the plain ground.</summary>
    public float PortalGround(float x, float z, float plain)
    {
        foreach (var (at, inward, y, reach) in _faces)
        {
            var d = new Vector2(x, z) - at;
            float s = d.Dot(inward), c = MathF.Abs(d.Cross(inward)), floor = y - Sink;
            if (s < -CutReach - 400f || s > HillReach + 400f || c > 400f)
            {
                continue;
            }
            float wide = HeadwallHalf + Math.Clamp(-s * MathF.Tan(Mathf.DegToRad(30f)), 0f, WingSplay);
            // The cutting's floor falls at the ruling grade before the face, so it never stands over a line falling away.
            // The cutting's floor stands at the bore's own floor, so the track bed meets both at the ballast's toe.
            float cut = y - PortalFloor - (_t.RailGrade * Math.Max(0f, -s)) + (CutSlope * Math.Max(Math.Max(0f, c - wide), Math.Max(s - FaceClear, -s - CutReach)));
            // Behind the step the hill stands at its full rise over the bore at once. GeneratedWorld cuts the ground at the step.
            // A short bore's two hills meet at full rise at its middle. The 64 m ground between its cut portals sags under the crown.
            bool behind = s >= StepBehind;
            float rise = reach < HillReach && s <= reach ? HillRise : Math.Min(HillRise, CutSlope * (reach - s));
            float hill = behind ? floor + rise - (CutSlope * Math.Max(0f, c - HeadwallHalf)) : float.MinValue;
            bool onFloor = s > -CutReach && !behind && c < wide;
            if (onFloor && Nearest(x, z, wide + 8f) is { } n)
            {
                // On the floor the formation is the line's own height, whichever way it grades, so the track bed sits flush.
                cut = n.Point.Water - PortalFloor;
            }
            plain = Math.Max(onFloor ? cut : Math.Min(plain, cut), hill);
            // Past the floor's open end the cutting's end wall rises over the bed where a 64 m quad leans on the hill. That
            // reaches a quad's diagonal past the floor's end.
            if (!behind && !onFloor && s > -CutReach - (GeneratedWorld.MeshMetres * 1.5f) && plain > y - (_t.RailGrade * Math.Max(0f, -s)) - PortalFloor && Nearest(x, z, HalfWidth + Shoulder) is { } m)
            {
                plain = Math.Min(plain, m.Point.Water - PortalFloor);
            }
        }
        return plain;
    }

    /// <summary>Whether the square from (<paramref name="x0"/>, <paramref name="z0"/>) <paramref name="size"/> metres a side
    /// crosses a face's step (<see cref="StepBehind"/>). Its corners then stand on two grounds.</summary>
    public bool Steps(float x0, float z0, float size)
    {
        foreach (var (at, inward, _, _) in _faces)
        {
            bool before = false, behind = false;
            for (int k = 0; k < 4; k++)
            {
                var d = new Vector2(x0 + ((k & 1) * size), z0 + ((k >> 1) * size)) - at;
                // Past 80 m to the side the hill has met the plain ground (GeneratedWorld.Stepped).
                if (MathF.Abs(d.Cross(inward)) < 80f)
                {
                    (before, behind) = d.Dot(inward) < StepBehind ? (true, behind) : (before, true);
                }
            }
            if (before && behind)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a ground point lies inside a built bore: within the lining of the line, over the floor and under
    /// the crown's cover. A ground piece with such a corner is not drawn.</summary>
    public bool InBore(Vector3 v)
    {
        // A finer cut's cell past the lining still reaches into the bore, so the reach takes one more cell.
        if (_faces.Count == 0 || Nearest(v.X, v.Z, Bore.HalfWidth + Lining + GeneratedCoalTowns.HeapCutMetres) is not { } n)
        {
            return false;
        }
        foreach (var s in _tunnels)
        {
            if (s.Pieces != null && n.Point.Along > s.From && n.Point.Along < s.To)
            {
                return v.Y > n.Point.Water + 0.5f - Sink && v.Y < n.Point.Water + Cover;
            }
        }
        return false;
    }

    /// <summary>Lays the rail beside the river of <paramref name="lines"/> and grades the solved heights <paramref name="h"/>
    /// to its formation. Null where the seed lays none (rail_share), there is no river, or the river's inner run is too short.</summary>
    internal static GeneratedRail? Lay(GeneratedWorld.Grid grid, GeneratedLines lines, ParallelRidges ridges, BiomeProfile.LineTune tune, IReadOnlyList<Rect2> held, float[] h)
    {
        if (lines.River is not { } river || !Rolled(grid, tune))
        {
            return null;
        }
        var rail = new GeneratedRail(grid, lines, tune);
        return rail.Plan(river, ridges, h) ? rail : null;
    }

    /// <summary>Lays a rail across open country, along no river (<see cref="RailRoute"/>) and grades the solved heights
    /// <paramref name="h"/> to its formation. A wash it crosses is bridged, a fill deeper than a viaduct's springing is a
    /// viaduct's span, straight and level. Null where every route is barred, needs more than OpenSpansMost of viaduct and tunnel, or
    /// curves over a span its relays cannot straighten.</summary>
    internal static GeneratedRail? LayOpen(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune tune, float[] h)
    {
        if (!Rolled(grid, tune))
        {
            return null;
        }
        // The routes in RailRoute's order, the first one that plans. A failed plan grades nothing.
        foreach (var route in RailRoute.Plan(grid, lines, tune, h))
        {
            var rail = new GeneratedRail(grid, lines, tune);
            if (rail.PlanOpen(route, h))
            {
                return rail;
            }
        }
        return null;
    }

    /// <summary>Whether the seed rolls a rail, on the rail's own hash layer.</summary>
    internal static bool Rolled(GeneratedWorld.Grid grid, BiomeProfile.LineTune tune) => tune.RailShare > 0d && grid.Hash(grid.Seed, 0, 850) < tune.RailShare;

    // The radius of the circle through three points, metres; infinite on a straight.
    internal static float Radius(Vector2 a, Vector2 b, Vector2 c)
    {
        float area2 = MathF.Abs((b - a).Cross(c - a));
        return area2 < 1e-4f ? float.PositiveInfinity : a.DistanceTo(b) * b.DistanceTo(c) * c.DistanceTo(a) / (2f * area2);
    }

    // The smallest function over y whose step to a neighbour never exceeds `rise` a metre: the grade limit, raising only.
    private static void Limit(float[] y, IReadOnlyList<float> along, float rise)
    {
        for (int k = 1; k < y.Length; k++)
        {
            y[k] = Math.Max(y[k], y[k - 1] - (rise * (along[k] - along[k - 1])));
        }
        for (int k = y.Length - 2; k >= 0; k--)
        {
            y[k] = Math.Max(y[k], y[k + 1] - (rise * (along[k + 1] - along[k])));
        }
    }

    // A moving mean over `w` points either way, the window shrinking at the ends.
    private static float[] Mean(float[] v, int w)
    {
        var o = new float[v.Length];
        for (int k = 0; k < v.Length; k++)
        {
            int a = Math.Max(0, k - w), b = Math.Min(v.Length - 1, k + w);
            float sum = 0f;
            for (int m = a; m <= b; m++)
            {
                sum += v[m];
            }
            o[k] = sum / (b - a + 1);
        }
        return o;
    }

    // Per river point, 1 in a gap's water and easing to 0 over 300 m of the river either side.
    private static float[] GapWeight(IReadOnlyList<GeneratedLines.LinePoint> rp)
    {
        var inGap = rp.Where(q => q.Gap).Select(q => q.Along).ToArray();
        return rp.Select(q => inGap.Length == 0 ? 0f : 1f - Mathf.SmoothStep(0f, 300f, inGap.Min(a => MathF.Abs(a - q.Along)))).ToArray();
    }

    // Metres down the river the line crosses it, just below the gap's water. The line takes the gap on one bank and its
    // crossing whole on the far side. The crossing is in the gap itself where the run ends too soon after it.
    private static float CrossingBelow(IReadOnlyList<GeneratedLines.LinePoint> rp, GeneratedLines.WaterGap gap, float end)
    {
        float below = rp.Where(q => q.Gap && MathF.Abs(q.Along - gap.Along) < 1500f).Select(q => q.Along).DefaultIfEmpty(gap.Along).Max();
        float c = below + (0.5f * CrossMetres) + 50f;
        return c + (0.5f * CrossMetres) < end ? c : gap.Along;
    }

    // The shortest way from a heading along ta to b heading along tb: an arc of `radius`, a straight and an arc. Each arc
    // turns under half a turn. It is sampled about every Step metres, every point passing `keep`. Null where none fits.
    private static List<Vector2>? Path(Vector2 a, Vector2 ta, Vector2 b, Vector2 tb, float radius, Func<Vector2, bool> keep)
    {
        List<Vector2>? best = null;
        float shortest = float.MaxValue;
        static float Wrap(float t) => ((t % MathF.Tau) + MathF.Tau) % MathF.Tau;
        static Vector2 Left(Vector2 v, float s) => new(-v.Y * s, v.X * s);
        foreach (var (s1, s2) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
        {
            // Each arc's centre lies a quarter turn toward its turn: left for 1, right for -1.
            Vector2 c1 = a + (Left(ta, s1) * radius), c2 = b + (Left(tb, s2) * radius), dd = c2 - c1;
            float dist = dd.Length();
            var tangents = new List<(Vector2 N1, Vector2 N2)>();
            if (s1 == s2 && dist > 1e-3f)
            {
                // Both arcs turn the same way: the straight runs along dd, off each circle at the same radius n.
                var n = Left(dd / dist, -s1);
                tangents.Add((n, n));
            }
            else if (s1 != s2 && dist >= 2f * radius)
            {
                // Opposite turns: the straight crosses between the circles, leaving the first where its radius meets dd at 2 radius.
                float beta = MathF.Acos(2f * radius / dist);
                tangents.AddRange(new[] { beta, -beta }.Select(t => dd.Normalized().Rotated(t)).Select(n => (n, -n)));
            }
            foreach (var (n1, n2) in tangents)
            {
                var u = Left(n1, s1);
                Vector2 q1 = c1 + (n1 * radius), q2 = c2 + (n2 * radius);
                float straight = (q2 - q1).Dot(u);
                float sweep1 = Wrap(s1 * (n1.Angle() - (a - c1).Angle())), sweep2 = Wrap(s2 * ((b - c2).Angle() - n2.Angle()));
                float length = (radius * (sweep1 + sweep2)) + straight;
                if (straight < 0f || MathF.Abs((q2 - q1).Cross(u)) > 0.5f || sweep1 > MathF.PI || sweep2 > MathF.PI || length >= shortest)
                {
                    continue;
                }
                int steps = Math.Max(2, (int)MathF.Round(length / Step));
                float spacing = length / steps, from = radius * sweep1, to = from + straight;
                var points = Enumerable.Range(0, steps + 1).Select(j => j * spacing).Select(s =>
                    s <= from ? c1 + (a - c1).Rotated(s1 * s / radius)
                    : s <= to ? q1 + (u * (s - from))
                    : c2 + (n2 * radius).Rotated(s2 * (s - to) / radius)).ToList();
                points[^1] = b;
                if (points.All(keep))
                {
                    (best, shortest) = (points, length);
                }
            }
        }
        return best;
    }

    private static Vector2 Direction(IReadOnlyList<Vector2> p, int k) => (p[Math.Min(k + 1, p.Count - 1)] - p[Math.Max(k - 1, 0)]).Normalized();

    private static float Heading(Vector2 d) => Mathf.RadToDeg(MathF.Atan2(d.Y, d.X));

    // Each run of the points 0 to count - 1 over which `inside` holds, first to last.
    private static List<(int From, int To)> Runs(int count, Func<int, bool> inside)
    {
        var runs = new List<(int, int)>();
        for (int k = 0, start = -1; k <= count; k++)
        {
            bool on = k < count && inside(k);
            start = on && start < 0 ? k : start;
            if (!on && start >= 0)
            {
                runs.Add((start, k - 1));
                start = -1;
            }
        }
        return runs;
    }

    // A lower bound on the metres from any point of a 32 m square (folded) to the centreline.
    // It is each indexed segment's distance from the square's middle, less the square's half diagonal.
    private float Clearance((int X, int Z) square)
    {
        var middle = new Vector2((square.X + 0.5f) * ClearMetres, (square.Z + 0.5f) * ClearMetres);
        if (!_cells.TryGetValue(((int)MathF.Floor(middle.X / CellMetres), (int)MathF.Floor(middle.Y / CellMetres)), out var list))
            return float.MaxValue;
        return list.Count == 0 ? float.MaxValue : list.Min(k => Distance(k, middle)) - (ClearMetres * 0.7072f);
    }

    // Project's distance alone, by the same arithmetic, so a search looks up the line point only for the nearest.
    private float Distance(int k, Vector2 q)
    {
        var (a, b) = (_points[k].At, _points[k + 1].At);
        var along = b - a;
        float f = along.LengthSquared() > 0f ? Math.Clamp((q - a).Dot(along) / along.LengthSquared(), 0f, 1f) : 0f;
        return q.DistanceTo(a.Lerp(b, f));
    }

    private GeneratedLines.Nearby Project(int k, Vector2 q)
    {
        var (a, b) = (_points[k], _points[k + 1]);
        var along = b.At - a.At;
        float f = along.LengthSquared() > 0f ? Math.Clamp((q - a.At).Dot(along) / along.LengthSquared(), 0f, 1f) : 0f;
        var p = GeneratedLines.At(Line, Mathf.Lerp(a.Along, b.Along, f)) with { At = a.At.Lerp(b.At, f) };
        return new GeneratedLines.Nearby(Line, p, q.DistanceTo(p.At), along.Cross(q - a.At) > 0f ? 1f : -1f);
    }

    private bool Plan(GeneratedLines.Line river, ParallelRidges ridges, float[] h)
    {
        var rp = river.Points;
        float inner = _grid.HalfExtent - _grid.BorderMetres - EndMargin;
        bool Inside(Vector2 p) => Math.Max(MathF.Abs(p.X - _grid.Centre.X), MathF.Abs(p.Y - _grid.Centre.Y)) <= inner;

        // The river's longest run inside the border block, which the rail follows.
        int a0 = 0, best = -1;
        for (int k = 0, start = -1; k <= rp.Count; k++)
        {
            bool inside = k < rp.Count && Inside(rp[k].At);
            start = inside && start < 0 ? k : start;
            if (!inside && start >= 0)
            {
                (a0, best) = k - start > best ? (start, k - start) : (a0, best);
                start = -1;
            }
        }
        int n = best;
        if (n < 64)
        {
            return false;
        }

        // The axis: the river averaged over AxisMetres either way, and its normal toward the +1 side.
        int wa = (int)(AxisMetres / Step);
        var axis = new Vector2[n];
        for (int k = 0; k < n; k++)
        {
            int w = Math.Min(wa, Math.Min(k, n - 1 - k));
            var sum = Vector2.Zero;
            for (int m = k - w; m <= k + w; m++)
            {
                sum += rp[a0 + m].At;
            }
            axis[k] = sum / ((2 * w) + 1);
        }
        // Through a gap the axis is the river itself, so the bench is measured from its water.
        var gapWeight = GapWeight(rp);
        for (int k = 0; k < n; k++)
        {
            axis[k] = axis[k].Lerp(rp[a0 + k].At, gapWeight[a0 + k]);
        }
        var tangent = axis.Select((_, k) => (axis[Math.Min(k + 4, n - 1)] - axis[Math.Max(k - 4, 0)]).Normalized()).ToArray();
        var normals = tangent.Select(d => new Vector2(-d.Y, d.X)).ToArray();

        // The distance each point needs on a bank to clear the water abeam of it, held and averaged over equal windows. A
        // mean of maxima over a window no wider than theirs never falls below the need at its middle.
        int wh = (int)(HoldMetres / Step);
        float[] Clearance(int bank)
        {
            var need = new float[n];
            for (int k = 0; k < n; k++)
            {
                float most = (0.5f * rp[a0 + k].Width) + _t.RailClear;
                for (int m = Math.Max(0, k - 40); m <= Math.Min(n - 1, k + 40); m++)
                {
                    var o = rp[a0 + m].At - axis[k];
                    if (MathF.Abs(o.Dot(tangent[k])) <= 48f)
                    {
                        most = Math.Max(most, (bank * o.Dot(normals[k])) + (0.5f * rp[a0 + m].Width) + _t.RailClear);
                    }
                }
                need[k] = most;
            }
            return Mean(need.Select((_, k) => need.Skip(Math.Max(0, k - wh)).Take(Math.Min(n - 1, k + wh) - Math.Max(0, k - wh) + 1).Max()).ToArray(), wh);
        }
        var clear = new[] { Clearance(-1), Clearance(1) };

        // Through a gap the line keeps to the floor's wall side, GapInset inside its edge. It runs on the bench on the bench's
        // bank, else on the narrow side. The gap weight eases it in over 300 m of the gap's water.
        int Bank(GeneratedLines.WaterGap g) => GeneratedLines.At(river, g.Along).Direction.Cross(MathF.Sign(g.Bench) * ridges.Along) > 0f ? 1 : -1;
        for (int k = 0; k < n; k++)
        {
            float w = gapWeight[a0 + k];
            if (w <= 0f || _lines.Gaps.Count == 0)
            {
                continue;
            }
            var g = _lines.Gaps.MinBy(q => MathF.Abs(q.Along - rp[a0 + k].Along));
            for (int s = 0; s < 2; s++)
            {
                float edge = ((2 * s) - 1) == Bank(g) ? MathF.Abs(g.Bench) : _t.GapFloor - MathF.Abs(g.Bench);
                float want = Math.Max(edge - HalfWidth - GapInset, (0.5f * rp[a0 + k].Width) + 30f);
                clear[s][k] = Mathf.Lerp(clear[s][k], want, w);
            }
        }

        // The bank of each reach between gaps, +1 right looking downstream. The line changes bank once, just below a gap, on a
        // viaduct. The reaches take the banks cheapest in deep cut and in gaps passed off their bench.
        var gaps = _lines.Gaps.Where(g => g.Along > rp[a0].Along + CrossMetres && g.Along < rp[a0 + n - 1].Along - CrossMetres).OrderBy(g => g.Along).ToList();
        int ReachOf(int k) => gaps.Count(g => rp[a0 + k].Along > g.Along);
        var cost = new float[gaps.Count + 1, 2];
        for (int k = 0; k < n; k++)
        {
            for (int s = 0; s < 2; s++)
            {
                var q = axis[k] + (normals[k] * ((2 * s) - 1) * clear[s][k]);
                float cut = Math.Max(_lines.Ground(h, q.X, q.Y) - rp[a0 + k].Water - _t.RailAbove - 3f, 0f);
                cost[ReachOf(k), s] += cut * cut;
            }
        }
        int Side(int c, int r) => ((c >> r) & 1) == 1 ? 1 : -1;
        int Changes(int c) => Enumerable.Range(0, gaps.Count).Count(j => Side(c, j) != Side(c, j + 1));
        int pick = Enumerable.Range(0, 1 << (gaps.Count + 1)).Where(c => gaps.Count == 0 || Changes(c) == 1).MinBy(c =>
        {
            float sum = Enumerable.Range(0, gaps.Count + 1).Sum(r => cost[r, (Side(c, r) + 1) / 2]);
            for (int j = 0; j < gaps.Count; j++)
            {
                sum += Side(c, j) != Bank(gaps[j]) ? OffBenchCost : 0f;
            }
            return sum;
        });
        int crossed = Enumerable.Range(0, gaps.Count).Where(j => Side(pick, j) != Side(pick, j + 1)).DefaultIfEmpty(-1).First();
        float crossing = crossed < 0 ? rp[a0 + (n / 2)].Along : CrossingBelow(rp, gaps[crossed], rp[a0 + n - 1].Along);
        int sideBefore = Side(pick, 0), sideAfter = crossed < 0 ? -sideBefore : Side(pick, gaps.Count);
        var offset = Enumerable.Range(0, n).Select(k =>
        {
            int side = rp[a0 + k].Along < crossing ? sideBefore : sideAfter;
            return side * clear[(side + 1) / 2][k];
        }).ToArray();
        // The crossing: two arcs a tenth over the radius limit. The line meets the water as squarely as its curves allow, so
        // the viaduct's span stays short.
        float radius = 1.1f * _t.RailRadius;
        int Near(float a) => Enumerable.Range(0, n).MinBy(k => MathF.Abs(rp[a0 + k].Along - a));
        float lateral = Math.Min(MathF.Abs(offset[Near(crossing + 400f)] - offset[Near(crossing - 400f)]), 1.6f * radius);
        float span = 2f * radius * MathF.Sin(MathF.Acos(1f - (lateral / (2f * radius))));
        int cs = Near(crossing - (0.5f * span)), ce = Near(crossing + (0.5f * span));
        float cFrom = offset[cs], cTo = offset[ce];
        for (int k = cs; k <= ce; k++)
        {
            float x = Math.Clamp(rp[a0 + k].Along - rp[a0 + cs].Along, 0f, span);
            float d = Math.Abs(cTo - cFrom);
            float rise = x <= 0.5f * span ? radius - MathF.Sqrt(Math.Max((radius * radius) - (x * x), 0f)) : d - (radius - MathF.Sqrt(Math.Max((radius * radius) - ((span - x) * (span - x)), 0f)));
            offset[k] = cFrom + (MathF.Sign(cTo - cFrom) * Math.Clamp(rise, 0f, d));
        }
        var raw = Enumerable.Range(0, n).Select(k => axis[k] + (normals[k] * offset[k])).ToList();
        if (_grid.Hash(0, 4, 850) < TunnelShare)
        {
            Shortcut(raw, rp, a0, crossing, h);
        }
        var (even, from0) = GeneratedLines.Even(raw);
        var source = from0.Select(f => a0 + f).ToList();
        var p = Ease(even, source, gapWeight, crossing);
        (p, source) = Resample(p, source);

        int ks = -1, ke = -1;
        float site = crossing;
        if (crossed >= 0 && PlaceViaduct(river, p, source, radius, crossing, h) is { } placed)
        {
            (p, source, ks, ke, site) = placed;
        }
        int count = p.Count;
        var alongs = new float[count];
        for (int k = 1; k < count; k++)
        {
            alongs[k] = alongs[k - 1] + p[k].DistanceTo(p[k - 1]);
        }

        // The grade: the target height over the river beside each point. It is never under the floor height, a creek's
        // clearance, the gap's bench height or the viaduct's. It is held to the grade limit both ways and eased into curves.
        var low = source.Select(s => rp[s].Water + Math.Max(_t.RailAboveMin, GapAbove * gapWeight[s])
            + (crossed >= 0 && MathF.Abs(rp[s].Along - site) < 250f ? ViaductAbove : 0f)).ToArray();
        var draft = new GeneratedLines.Line(_lines.All.Count, GeneratedLines.LineKind.Rail,
            p.Select((q, k) => new GeneratedLines.LinePoint(q, 0f, _t.RailFormation, Direction(p, k), alongs[k], rp[source[k]].Floor, rp[source[k]].Gap)).ToList(), -1, 0f);
        var creekCrossings = new List<(GeneratedLines.Line Creek, float Along, float CreekAlong)>();
        foreach (var creek in _lines.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            foreach (var (_, ar, ac) in GeneratedLines.Crossings(draft, creek))
            {
                var at = GeneratedLines.At(creek, ac);
                creekCrossings.Add((creek, ar, ac));
                for (int k = 0; k < count; k++)
                {
                    low[k] = MathF.Abs(alongs[k] - ar) < 64f ? Math.Max(low[k], at.Water + _t.RailBridgeClear) : low[k];
                }
            }
        }
        var y = source.Select((s, k) => Math.Max(rp[s].Water + _t.RailAbove, low[k])).ToArray();
        Limit(y, alongs, _t.RailGrade);
        y = Mean(y, 6);
        for (int k = 0; k < count; k++)
        {
            y[k] = Math.Max(y[k], low[k]);
        }
        Limit(y, alongs, _t.RailGrade);
        if (ks >= 0)
        {
            // Level over the viaduct, as its bays are; the grade limit then raises the approaches to meet it.
            float top = y.Skip(ks).Take(ke - ks + 1).Max();
            for (int k = ks; k <= ke; k++)
            {
                y[k] = top;
            }
            Limit(y, alongs, _t.RailGrade);
        }
        for (int k = 0; k < count; k++)
        {
            _points.Add(draft.Points[k] with { Water = y[k] });
        }
        Line = draft with { Points = _points };
        Index();
        if (ks >= 0)
        {
            var mid = GeneratedLines.At(river, crossing);
            _viaducts.Add(Viaduct(ks, ke, mid.Water, mid.Width, h));
        }

        AddTunnels(p, y, alongs, h);
        _inside = (0f, alongs[^1]);
        float carried = CarryBesideRiver(rp, source, ridges.Round, h);
        // The planned run's crossings move with it; the carried ends' are found on the whole line.
        creekCrossings = creekCrossings.Select(c => (c.Creek, c.Along + carried, c.CreekAlong)).ToList();
        foreach (var creek in _lines.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            creekCrossings.AddRange(GeneratedLines.Crossings(Line, creek).Where(c => c.AlongA < _inside.From || c.AlongA > _inside.To).Select(c => (creek, c.AlongA, c.AlongB)));
        }
        BuildTunnels(h);
        Grade(h);
        PlainTrack(h);
        foreach (var (creek, along, creekAlong) in creekCrossings.Where(c => !Unbuilt(c.Along)))
        {
            AddBridge(creek, along, creekAlong);
        }
        LaySidings();
        AddImages();
        return true;
    }

    // The line carried on beside the river through the border block past each end of its planned run. Returns the metres
    // it adds before the start. It keeps its offset from the river, eased in from the planned end, and the river's height
    // over the water within the grade. Near the block's middle the ridge field's fold rounds the ground over `round`
    // metres. There the line is laid where its folded place shows, so it meets the mirror square and level.
    private float CarryBesideRiver(IReadOnlyList<GeneratedLines.LinePoint> rp, IReadOnlyList<int> source, float round, float[] h)
    {
        var head = Carry(rp, _points[0], source[0], -1, round);
        var tail = Carry(rp, _points[^1], source[^1], 1, round);
        head.Reverse();
        var at = head.Select(q => q.At).Concat(_points.Select(q => q.At)).Concat(tail.Select(q => q.At)).ToList();
        var ys = head.Select(q => q.Y).Concat(_points.Select(q => q.Water)).Concat(tail.Select(q => q.Y)).ToArray();
        var floors = head.Select(q => q.Floor).Concat(_points.Select(q => q.Floor)).Concat(tail.Select(q => q.Floor)).ToArray();
        var gaps = head.Select(_ => false).Concat(_points.Select(q => q.Gap)).Concat(tail.Select(_ => false)).ToArray();
        Ease(at, head.Count, tail.Count);
        var alongs = new float[at.Count];
        for (int k = 1; k < at.Count; k++)
        {
            alongs[k] = alongs[k - 1] + at[k].DistanceTo(at[k - 1]);
        }
        float carried = alongs[head.Count];
        // The river's water steps at rapids; the carried ends keep the grade between neighbours, as the planned run does.
        Limit(ys, alongs, _t.RailGrade);
        Rebuild(at, ys, alongs, floors, gaps, carried);
        // A carried end that runs under a ridge nose is a tunnel's place, as on the planned run.
        AddTunnels(at, ys, alongs, h);
        return carried;
    }

    // Eases the carried ends' bends tighter than the rail's radius. A river may cross the block aslant, and the rounded
    // fold then bends the line hard at the mirror. Each such point moves toward its neighbours' mean. An end on the mirror
    // takes its own image for its outer neighbour, so it stays on the mirror and square to it.
    private void Ease(List<Vector2> at, int headCount, int tailCount)
    {
        float middle = _grid.HalfExtent - (0.5f * _grid.BorderMetres);
        float Rim(Vector2 e) => Math.Max(MathF.Abs(e.X - _grid.Centre.X), MathF.Abs(e.Y - _grid.Centre.Y));
        Vector2 Image(Vector2 q, Vector2 e)
        {
            var o = e - _grid.Centre;
            return MathF.Abs(o.X) >= MathF.Abs(o.Y) ? new Vector2((2f * e.X) - q.X, q.Y) : new Vector2(q.X, (2f * e.Y) - q.Y);
        }
        bool first = MathF.Abs(Rim(at[0]) - middle) < 1f, last = MathF.Abs(Rim(at[^1]) - middle) < 1f;
        int n = at.Count;
        // Point k, or past an end on the mirror, the image of the point as far inside it.
        Vector2 P(int k) => k < 0 && first ? Image(at[-k], at[0]) : k >= n && last ? Image(at[(2 * (n - 1)) - k], at[^1]) : at[Math.Clamp(k, 0, n - 1)];
        // The carried points and the planned run's last 128 m, which bends to meet them.
        bool Moves(int k) => k < headCount + 8 || k >= n - tailCount - 8;
        float limit = 1.05f * _t.RailRadius;
        for (int pass = 0; pass < 2000; pass++)
        {
            var tight = Enumerable.Range(0, n).Where(k => (k < headCount + 12 || k >= n - tailCount - 12) && Radius(P(k - 4), P(k), P(k + 4)) < limit).ToList();
            if (tight.Count == 0)
            {
                break;
            }
            var eased = new HashSet<int>(tight.SelectMany(k => Enumerable.Range(k - 4, 9)).Where(k => k >= 0 && k < n && Moves(k)));
            var moved = eased.ToDictionary(k => k, k => (0.5f * at[k]) + (0.25f * (P(k - 1) + P(k + 1))));
            foreach (var (k, q) in moved)
            {
                at[k] = q;
            }
        }
        // An end on the mirror slides along it to its neighbour's place across, so the first step is square.
        at[0] = first ? Image(at[1], at[0]).Lerp(at[1], 0.5f) : at[0];
        at[^1] = last ? Image(at[^2], at[^1]).Lerp(at[^2], 0.5f) : at[^1];
    }

    // One end carried on beside the river from the line's point `end`, whose river point is `s`, stepping `dir`. It
    // returns the points after `end`, outward, each with its height and the river's floor.
    private List<(Vector2 At, float Y, float Floor)> Carry(IReadOnlyList<GeneratedLines.LinePoint> rp, GeneratedLines.LinePoint end, int s, int dir, float round)
    {
        static Vector2 Normal(Vector2 d) => new(-d.Y, d.X);
        float offset = (end.At - rp[s].At).Dot(Normal(rp[s].Direction));
        var beside = new List<(Vector2 At, int River)>();
        for (int i = s + dir; i >= 0 && i < rp.Count; i += dir)
        {
            beside.Add((rp[i].At + (Normal(rp[i].Direction) * offset), i));
        }
        var folded = new List<(Vector2 At, float Y, float Floor)> { (end.At, end.Water, end.Floor) };
        if (beside.Count == 0)
        {
            return new List<(Vector2, float, float)>();
        }

        // The river's line averaged over 200 m either way, eased in from the end's own heading over 256 m.
        const int Window = 12, EaseIn = 16;
        var heading = end.Direction * dir;
        var path = new List<Vector2> { end.At };
        for (int j = 0; j < beside.Count; j++)
        {
            int a = Math.Max(0, j - Window), b = Math.Min(beside.Count - 1, j + Window);
            var mean = Enumerable.Range(a, b - a + 1).Aggregate(Vector2.Zero, (sum, m) => sum + beside[m].At) / (b - a + 1);
            path.Add((end.At + (heading * Step * (j + 1))).Lerp(mean, Mathf.SmoothStep(0f, 1f, (j + 1f) / EaseIn)));
        }
        var (even, from) = GeneratedLines.Even(path);
        float run = 0f;
        for (int k = 1; k < even.Count; k++)
        {
            run += even[k].DistanceTo(even[k - 1]);
            var river = rp[beside[Math.Max(from[k], 1) - 1].River];
            float y = Math.Clamp(river.Water + _t.RailAbove, end.Water - (_t.RailGrade * run), end.Water + (_t.RailGrade * run));
            folded.Add((even[k], y, river.Floor));
        }
        var shown = round > 0f ? Unfold(folded, round) : folded;
        return shown.Skip(1).ToList();
    }

    // A folded run from the line's end, laid where the ridge field's rounded fold shows it. Each world point's folded
    // place is on the run. From `round` metres short of the block's middle it is sampled every Step metres. At the
    // middle it meets its mirror square and level.
    private List<(Vector2 At, float Y, float Floor)> Unfold(List<(Vector2 At, float Y, float Floor)> run, float round)
    {
        float middle = _grid.HalfExtent - (0.5f * _grid.BorderMetres);
        var last = run[^1].At - _grid.Centre;
        bool alongX = MathF.Abs(last.X) >= MathF.Abs(last.Y);
        float sign = MathF.Sign(alongX ? last.X : last.Y);
        float Axis(Vector2 v) => sign * (alongX ? v.X - _grid.Centre.X : v.Y - _grid.Centre.Y);
        float Lateral(Vector2 v) => alongX ? v.Y - _grid.Centre.Y : v.X - _grid.Centre.X;
        Vector2 World(float a, float l) => _grid.Centre + (alongX ? new Vector2(sign * a, l) : new Vector2(l, sign * a));
        // The world offset on the line's side whose rounded fold is f; past the fold's reach, the middle.
        float Open(float f)
        {
            float w = middle - MathF.Abs(f);
            return w >= round ? f : MathF.CopySign(middle - MathF.Sqrt(Math.Max(0f, 2f * round * (w - (0.5f * round)))), f);
        }
        float start = middle - round;
        var shown = run.TakeWhile(q => Axis(q.At) <= start).Select(q => (World(Axis(q.At), Open(Lateral(q.At))), q.Y, q.Floor)).ToList();
        int k = Math.Max(shown.Count - 1, 0);
        int steps = (int)MathF.Ceiling(round / Step);
        for (int i = 1; i <= steps; i++)
        {
            float a = start + (round * i / steps);
            float u = Math.Max(middle - a, 0f), folded = middle - (u >= round ? u : (u * u / (2f * round)) + (0.5f * round));
            while (k + 2 < run.Count && Axis(run[k + 1].At) < folded)
            {
                k++;
            }
            var (p, q) = (run[Math.Min(k, run.Count - 2)], run[Math.Min(k + 1, run.Count - 1)]);
            float span = Axis(q.At) - Axis(p.At), f = span > 1e-3f ? Math.Clamp((folded - Axis(p.At)) / span, 0f, 1f) : 0f;
            shown.Add((World(Math.Min(a, middle), Open(Mathf.Lerp(Lateral(p.At), Lateral(q.At), f))), Mathf.Lerp(p.Y, q.Y, f), q.Floor));
        }
        return shown;
    }

    // Replaces the line's points, every record moved `by` metres along it, and indexes them again.
    private void Rebuild(List<Vector2> at, float[] ys, float[] alongs, float[] floors, bool[] gaps, float by)
    {
        _points.Clear();
        for (int k = 0; k < at.Count; k++)
        {
            _points.Add(new GeneratedLines.LinePoint(at[k], ys[k], _t.RailFormation, Direction(at, k), alongs[k], floors[k], gaps[k]));
        }
        Line = Line with { Points = _points };
        for (int k = 0; k < _viaducts.Count; k++)
        {
            _viaducts[k] = _viaducts[k] with { From = _viaducts[k].From + by, To = _viaducts[k].To + by };
        }
        for (int k = 0; k < _tunnels.Count; k++)
        {
            _tunnels[k] = _tunnels[k] with { From = _tunnels[k].From + by, To = _tunnels[k].To + by };
        }
        for (int k = 0; k < _bridges.Count; k++)
        {
            _bridges[k] = _bridges[k] with { From = _bridges[k].From + by, To = _bridges[k].To + by };
        }
        for (int k = 0; k < _sidings.Count; k++)
        {
            _sidings[k] = _sidings[k] with { From = _sidings[k].From + by, To = _sidings[k].To + by };
        }
        _inside = (_inside.From + by, _inside.To + by);
        _cells.Clear();
        _clearance.Clear();
        Index();
    }

    // The line carried on past each end to the grid's edge as its image in the border block's mirror. Each end lies on the
    // mirror, square and level, so the image continues it. The bridges and spans of the mirrored reach are mirrored with it.
    private void AddImages()
    {
        var p = _points.ToList();
        float end = p[^1].Along;
        // Point k reflected through the end point e, across the edge e lies nearest.
        Vector2 Image(int k, Vector2 e)
        {
            var o = e - _grid.Centre;
            var q = p[k].At;
            return MathF.Abs(o.X) >= MathF.Abs(o.Y) ? new Vector2((2f * e.X) - q.X, q.Y) : new Vector2(q.X, (2f * e.Y) - q.Y);
        }
        // Only an end on the mirror has an image.
        float middle = _grid.HalfExtent - (0.5f * _grid.BorderMetres);
        float Rim(Vector2 e) => Math.Max(MathF.Abs(e.X - _grid.Centre.X), MathF.Abs(e.Y - _grid.Centre.Y));
        bool OnMirror(Vector2 e) => MathF.Abs(Rim(e) - middle) < 1f;
        // The mirrored reach runs back to the inner square, so its image runs to the grid's edge.
        float inner = _grid.HalfExtent - _grid.BorderMetres;
        // A point's offset from the centre across the mirror end e lies on.
        float Across(Vector2 q, Vector2 e) => MathF.Abs(e.X - _grid.Centre.X) >= MathF.Abs(e.Y - _grid.Centre.Y) ? MathF.Abs(q.X - _grid.Centre.X) : MathF.Abs(q.Y - _grid.Centre.Y);
        var head = Enumerable.Range(1, p.Count - 1).TakeWhile(k => OnMirror(p[0].At) && Across(p[k].At, p[0].At) >= inner).Reverse().ToList();
        var tail = Enumerable.Range(0, p.Count - 1).Reverse().TakeWhile(k => OnMirror(p[^1].At) && Across(p[k].At, p[^1].At) >= inner).ToList();
        float headReach = head.Count > 0 ? p[head[0]].Along : 0f, tailReach = tail.Count > 0 ? end - p[tail[^1]].Along : 0f;
        float by = head.Count > 0 ? p[head[0]].Along : 0f;
        var points = head.Select(k => p[k] with { At = Image(k, p[0].At), Along = by - p[k].Along })
            .Concat(p.Select(q => q with { Along = by + q.Along }))
            .Concat(tail.Select(k => p[k] with { At = Image(k, p[^1].At), Along = by + end + (end - p[k].Along) })).ToList();
        var viaducts = _viaducts.SelectMany(s => Mirrored(s.From, s.To, end, headReach, tailReach).Select(m => (s, m.From + by, m.To + by))).ToList();
        var tunnels = _tunnels.SelectMany(s => Mirrored(s.From, s.To, end, headReach, tailReach).Select(m => (s, m.From + by, m.To + by))).ToList();
        var bridges = _bridges.SelectMany(b => Mirrored(b.From, b.To, end, headReach, tailReach).Select(m => b with { From = m.From + by, To = m.To + by })).ToList();
        Rebuild(points.Select(q => q.At).ToList(), points.Select(q => q.Water).ToArray(), points.Select(q => q.Along).ToArray(),
            points.Select(q => q.Floor).ToArray(), points.Select(q => q.Gap).ToArray(), by);
        int Nearest(float along) => Enumerable.Range(0, _points.Count).MinBy(k => MathF.Abs(_points[k].Along - along));
        _viaducts.AddRange(viaducts.Select(v => v.s.Pieces != null ? ImageOf(v.s, v.Item2, v.Item3) : SpanOf(Nearest(v.Item2), Nearest(v.Item3), v.s.Water, v.s.Width)));
        _tunnels.AddRange(tunnels.Select(v => v.s.Pieces != null ? ImageOf(v.s, v.Item2, v.Item3) : SpanOf(Nearest(v.Item2), Nearest(v.Item3), v.s.Water, v.s.Width)));
        _bridges.AddRange(bridges);
        foreach (var s in _tunnels.Where(s => s.Pieces != null))
        {
            var (a, b) = (GeneratedLines.At(Line, s.From), GeneratedLines.At(Line, s.To));
            // A hill reaches half the bore at most, so a short or curved bore's hill never stands past its other face.
            float reach = Math.Min(HillReach, 0.5f * (s.To - s.From));
            _faces.Add((a.At, a.Direction, a.Water, reach));
            _faces.Add((b.At, -b.Direction, b.Water, reach));
        }
    }

    // The images, in metres along, of the stretch from `from` to `to` where it lies within an end's mirrored reach. An image
    // before the start is negative; one past `end` lies beyond it.
    private IEnumerable<(float From, float To)> Mirrored(float from, float to, float end, float headReach, float tailReach)
    {
        if (from < headReach)
        {
            yield return (-to, -from);
        }
        if (to > end - tailReach)
        {
            yield return ((2f * end) - to, (2f * end) - from);
        }
    }

    // The open route's line from its planned points. It is graded over its washes on bridges, levelled at its sidings and
    // carried over deep ground on a viaduct. Its tunnels are built, and its earthwork and sidings follow, as the river line's are.
    private bool PlanOpen(List<Vector2> p, float[] h, int relays = 0)
    {
        int count = p.Count;
        var alongs = new float[count];
        for (int k = 1; k < count; k++)
        {
            alongs[k] = alongs[k - 1] + p[k].DistanceTo(p[k - 1]);
        }
        var g = p.Select(q => _lines.Ground(h, q.X, q.Y)).ToArray();
        var bed = p.Select(q => _lines.Wash(q, WaterInner)).ToArray();
        var washes = Runs(count, k => bed[k] > RailRoute.WashBed);

        // A wash's bridge stands its clearance and a girder's depth over the wash's floor.
        var low = new float[count];
        foreach (var (ks, ke) in washes)
        {
            float floor = Enumerable.Range(ks, ke - ks + 1).Min(k => g[k]) + _t.RailBridgeClear + 1.5f;
            for (int k = ks; k <= ke; k++)
            {
                low[k] = floor;
            }
        }
        var y = RailRoute.Profile(RailRoute.HeldAtEdge(_grid, p, g), bed.Select(b => b > RailRoute.WashBed ? 0.05f : 1f).ToArray(), low, Step, _t.RailGrade);
        _inside = Inside(p, alongs);
        var level = LevelSidings(p, alongs, g, y, washes);
        // Level at each mirror, so the line and its image meet without a crease.
        foreach (var reach in new[] { (0, Array.FindLastIndex(alongs, a => a <= MirrorLevel)), (Array.FindIndex(alongs, a => a >= alongs[^1] - MirrorLevel), count - 1) })
        {
            Level(y, alongs, reach.Item1, reach.Item2);
            level.Add(reach);
        }
        // A vertical curve at each change of grade: the drawn ground's samples cannot follow a sharp sag, which would bury the track.
        for (int pass = 0; pass < VerticalPasses; pass++)
        {
            var was = (float[])y.Clone();
            for (int k = 1; k + 1 < count; k++)
            {
                y[k] = level.Any(r => k >= r.From && k <= r.To) ? was[k] : (was[k - 1] + was[k] + was[k + 1]) / 3f;
            }
        }
        Limit(y, alongs, _t.RailGrade);

        // A run standing more than a viaduct's depth over the ground, ViaductDeep at its deepest and two bays long, is a
        // viaduct's span. The kit's deck is straight: a span the line curves over is relaid on its chord and planned again.
        var spans = Runs(count, k => y[k] - g[k] > RailRoute.SpanDepth)
            .Where(r => alongs[r.To] - alongs[r.From] >= (2f * SetPieceKit.Pitch) + (2f * SetPieceKit.AbutmentBack)
                && Enumerable.Range(r.From, r.To - r.From + 1).Max(k => y[k] - g[k]) >= ViaductDeep).ToList();
        var bent = spans.Where(r => Enumerable.Range(r.From, r.To - r.From + 1).Any(k => MathF.Abs((p[k] - p[r.From]).Cross((p[r.To] - p[r.From]).Normalized())) > StraightOff)).ToList();
        if (bent.Count > 0)
        {
            // A course whose span no relay straightens lays no rail, as one deeper than the piers reach does.
            return relays < RelaysMost && Relaid(p, bent, h) is { } relaid && PlanOpen(relaid, h, relays + 1);
        }
        // Level, as the kit's bays are, at the mean height; a span on a mirror or overlapping a level reach at its level. Its height
        // keeps within the grade of every other level reach, a span levelled before it included, so each stays level.
        foreach (var (ks, ke) in spans)
        {
            float at = ks == 0 ? y[0] : ke == count - 1 ? y[^1] : level.Where(r => r.From <= ke && r.To >= ks).Select(r => y[r.From])
                .DefaultIfEmpty(Enumerable.Range(ks, ke - ks + 1).Average(m => y[m])).First();
            foreach (var (from, to) in level.Where(r => r.To < ks || r.From > ke))
            {
                float gap = to < ks ? alongs[ks] - alongs[to] : alongs[from] - alongs[ke], held = y[from];
                at = Math.Min(Math.Max(at, held - (_t.RailGrade * gap)), held + (_t.RailGrade * gap));
            }
            Level(y, alongs, ks, ke, at);
            level.Add((ks, ke));
        }
        for (int k = 0; k < count; k++)
        {
            _points.Add(new GeneratedLines.LinePoint(p[k], y[k], _t.RailFormation, Direction(p, k), alongs[k], 0f, false));
        }
        Line = new GeneratedLines.Line(_lines.All.Count, GeneratedLines.LineKind.Rail, _points, -1, 0f);
        Index();
        foreach (var (ks, ke) in spans)
        {
            var under = Enumerable.Range(ks, ke - ks + 1).ToList();
            float deep = under.Count(k => y[k] - g[k] >= ViaductDeep) * Step;
            _viaducts.Add(SpanOf(ks, ke, under.Min(k => g[k]), deep));
        }
        AddTunnels(p, y, alongs, h);
        // Spans in the border block count once toward the length: the block mirrors the map's edge, so its lead repeats
        // the one inside. Every viaduct, the block's included, keeps within the piers' reach.
        float Inner(Span s) => Math.Max(0f, Math.Min(s.To, _inside.To) - Math.Max(s.From, _inside.From));
        if (_viaducts.Concat(_tunnels).Sum(Inner) > OpenSpansMost || _viaducts.Any(v => MathF.Max(v.Start.Y, v.End.Y) - v.Water > RailRoute.SpanMost))
        {
            return false;
        }
        // Each span is built over its dry ground.
        for (int k = 0; k < spans.Count; k++)
        {
            var (ks, ke) = spans[k];
            _viaducts[k] = Viaduct(ks, ke, _viaducts[k].Water, _viaducts[k].Width, h, ks == 0 ? -1 : ke == count - 1 ? 1 : 0, true);
        }
        // A span by a mirror whose bays there would bury their feet is carried on an embankment instead.
        _viaducts.RemoveAll(v => !v.Pieces!.Any(q => q.Model == "viaduct_bay"));
        BuildTunnels(h);
        foreach (var (ks, ke) in washes.Where(r => !Unbuilt(alongs[r.From]) && !Unbuilt(alongs[r.To])))
        {
            AddWashBridge(alongs[ks], alongs[ke]);
        }
        Grade(h);
        LaySidings();
        AddImages();
        FitPiers(h);
        return true;
    }

    // Levels the line over up to SidingsMax sites where LaySidings will look for sidings. Each is a straight reach clear of
    // washes and deep ground, rising no more than the ruling grade end to end. Each is set to its mean height; the reaches are returned.
    private List<(int From, int To)> LevelSidings(List<Vector2> p, float[] alongs, float[] g, float[] y, List<(int From, int To)> washes)
    {
        int count = p.Count, ease = (int)(200f / Step);
        float end = alongs[^1];
        var picks = new List<(float Slope, int From, int To)>();
        // The seed's draws count from the first point inside the map, as LaySidings' do, so it finds these reaches.
        int k0 = Array.FindIndex(alongs, a => a >= _inside.From);
        for (int k = k0 + ease + 4; k < count; k += 4)
        {
            float length = Mathf.Lerp(_t.SidingMin, _t.SidingMax, _grid.Hash(_grid.Seed, 3 + k - k0, 850));
            float from = alongs[k], to = from + length + (2f * Turnout);
            int km = Array.FindIndex(alongs, a => a >= to);
            if (to > _inside.To - 400f || from < _inside.From + 400f || km < 0 || km + ease >= count)
            {
                continue;
            }
            bool straight = Enumerable.Range(k, km - k + 1).All(m => m < 4 || m + 4 >= count || Radius(p[m - 4], p[m], p[m + 4]) > Tangent);
            bool clear = !washes.Any(w => alongs[w.To] > from - 300f && alongs[w.From] < to + 300f)
                && !Enumerable.Range(Math.Max(0, k - ease), Math.Min(count, km + ease + 1) - Math.Max(0, k - ease)).Any(m => y[m] - g[m] > 10f);
            float slope = MathF.Abs(y[km] - y[k]) / (to - from);
            if (straight && clear && slope <= _t.RailGrade)
            {
                picks.Add((slope, k, km));
            }
        }
        var laid = new List<int>();
        var reaches = new List<(int From, int To)>();
        // Reaches under half the grade first, up to the most sidings; steeper ones only to make up the fewest.
        foreach (var (slope, k, km) in picks.OrderBy(q => q.Slope))
        {
            if (laid.Count >= (slope <= 0.5f * _t.RailGrade ? _t.SidingsMax : _t.SidingsMin))
            {
                break;
            }
            if (laid.Any(m => MathF.Abs(alongs[m] - alongs[k]) < 2000f))
            {
                continue;
            }
            Level(y, alongs, k, km);
            laid.Add(k);
            reaches.Add((k, km));
        }
        return reaches;
    }

    // Sets points k to km to their mean height, or to `at`. The rest is held within the grade's cone of that level reach, which keeps
    // the line within the grade throughout.
    private void Level(float[] y, float[] alongs, int k, int km, float? at = null)
    {
        float level = at ?? Enumerable.Range(k, km - k + 1).Average(m => y[m]);
        for (int m = 0; m < y.Length; m++)
        {
            float off = _t.RailGrade * (m < k ? alongs[k] - alongs[m] : m > km ? alongs[m] - alongs[km] : 0f);
            y[m] = Math.Clamp(y[m], level - off, level + off);
        }
    }

    // Metres along the line inside the map's inner square, first and last, where its sidings may lie.
    private (float From, float To) Inside(IReadOnlyList<Vector2> p, float[] alongs)
    {
        float inner = _grid.HalfExtent - _grid.BorderMetres + 1f;
        var inside = Enumerable.Range(0, p.Count).Where(k => Math.Max(MathF.Abs(p[k].X - _grid.Centre.X), MathF.Abs(p[k].Y - _grid.Centre.Y)) <= inner).ToList();
        return (alongs[inside[0]], alongs[inside[^1]]);
    }

    // A tunnel: each run with more than the tunnel depth of ground over the grade. It reaches out to its portals, where
    // the cut is a third of that.
    private void AddTunnels(IReadOnlyList<Vector2> p, float[] y, float[] alongs, float[] h)
    {
        int count = p.Count;
        var depth = p.Select((q, k) => _lines.Ground(h, q.X, q.Y) - y[k]).ToArray();
        for (int k = 0; k < count; k++)
        {
            if (depth[k] <= _t.RailTunnelDepth || _viaducts.Concat(_tunnels).Any(s => alongs[k] >= s.From && alongs[k] <= s.To))
            {
                continue;
            }
            int ks = k, ke = k;
            while (ks > 0 && depth[ks - 1] > _t.RailTunnelDepth / 3f)
            {
                ks--;
            }
            while (ke < count - 1 && depth[ke + 1] > _t.RailTunnelDepth / 3f)
            {
                ke++;
            }
            _tunnels.Add(SpanOf(ks, ke, 0f, 0f));
        }
    }

    // A bridge over the wash met from `from` to `to` metres along the line, in whole spans with the earthwork's margin either
    // side. As a creek's bridge, it takes a span more at an end whose ground lies more than 4 m under the formation,
    // up to three. Over a line's water it runs on as a trestle until the fill is no higher than TrestleBank.
    private void AddWashBridge(float from, float to)
    {
        float end = Line.Points[^1].Along, mid = 0.5f * (from + to);
        var over = GeneratedLines.At(Line, mid).At;
        bool river = _lines.WaterAt(over.X, over.Y) != null;
        int most = river ? TrestleSpans : 3;
        float deep = river ? TrestleBank : 4f;
        int spans = Math.Max(2, (int)MathF.Ceiling((to - from + (2f * WaterInner) + 4f) / _t.RailSpan));
        float half = 0.5f * spans * _t.RailSpan;
        (from, to) = (Math.Max(mid - half, 0f), Math.Min(mid + half, end));
        bool Low(float a) => a > 0f && a < end && !Unbuilt(a) && GeneratedLines.At(Line, a) is var q && _grid.HeightAt(q.At.X, q.At.Y) < q.Water - deep;
        for (int k = 0; k < most && Low(from); k++)
        {
            from = Math.Max(from - _t.RailSpan, 0f);
        }
        for (int k = 0; k < most && Low(to); k++)
        {
            to = Math.Min(to + _t.RailSpan, end);
        }
        _bridges.Add(new Bridge(-1, from, to, (int)MathF.Round((to - from) / _t.RailSpan)));
    }

    // Where the river loops out and back, the line may leave it on a straight chord through the ridge nose between. The
    // chord holds one run of TunnelMin to TunnelMax metres under the tunnel depth. It keeps clear of water, pins and the
    // viaduct's crossing, and the chord saving the most is taken.
    private void Shortcut(List<Vector2> raw, IReadOnlyList<GeneratedLines.LinePoint> rp, int a0, float crossing, float[] h)
    {
        var river = _lines.River!;
        int n = raw.Count;
        var path = new float[n];
        for (int k = 1; k < n; k++)
        {
            path[k] = path[k - 1] + raw[k].DistanceTo(raw[k - 1]);
        }
        (int I, int K, float Saved) best = (-1, -1, 0f);
        for (int i = 0; i < n; i += 8)
        {
            for (int k = i + 16; k < n; k += 8)
            {
                float chord = raw[i].DistanceTo(raw[k]), saved = path[k] - path[i] - chord;
                if (chord < ChordMin || chord > ChordMax || saved < 0.2f * chord || saved <= best.Saved
                    || MathF.Abs(rp[a0 + i].Along - crossing) < CrossMetres || MathF.Abs(rp[a0 + k].Along - crossing) < CrossMetres
                    || (rp[a0 + i].Along < crossing) != (rp[a0 + k].Along < crossing))
                {
                    continue;
                }
                if (Chord(raw[i], raw[k], rp[a0 + i].Water + _t.RailAbove, Math.Max(rp[a0 + k].Water, rp[a0 + i].Water - (_t.RailGrade * chord)) + _t.RailAbove, river, h))
                {
                    best = (i, k, saved);
                }
            }
        }
        if (best.I < 0)
        {
            return;
        }
        for (int m = best.I + 1; m < best.K; m++)
        {
            raw[m] = raw[best.I].Lerp(raw[best.K], (path[m] - path[best.I]) / (path[best.K] - path[best.I]));
        }
    }

    // Whether a straight chord from a to b, graded from ya to yb, holds one tunnel run and nothing else deep. It must keep off
    // the water and pins.
    private bool Chord(Vector2 a, Vector2 b, float ya, float yb, GeneratedLines.Line river, float[] h)
    {
        int steps = (int)(a.DistanceTo(b) / Step);
        // Runs deeper than a third of the tunnel depth, where its portals stand: exactly one, reaching the full depth.
        int runs = 0, run = 0, longest = 0;
        bool deep = false;
        for (int s = 0; s <= steps; s++)
        {
            float f = (float)s / steps;
            var q = a.Lerp(b, f);
            float cover = _lines.Ground(h, q.X, q.Y) - Mathf.Lerp(ya, yb, f);
            if (cover > _t.RailTunnelDepth / 3f)
            {
                runs += run == 0 ? 1 : 0;
                run++;
                longest = Math.Max(longest, run);
                deep |= cover > _t.RailTunnelDepth;
            }
            else
            {
                run = 0;
            }
        }
        if (runs != 1 || !deep || longest * Step < TunnelMin || longest * Step > TunnelMax)
        {
            return false;
        }
        for (int s = 0; s <= steps; s += 2)
        {
            var q = a.Lerp(b, (float)s / steps);
            if (_lines.Guard(_lines.Fold(q.X, q.Y)) < 1f || (_lines.NearestOn(river, q.X, q.Y) is { } r && r.Distance < (0.5f * r.Point.Width) + 60f))
            {
                return false;
            }
        }
        return true;
    }

    // The rail eased round any bend tighter than the radius limit, its ends fixed, then pushed back off the water. Each
    // pass smooths only the points near a tight bend.
    private List<Vector2> Ease(List<Vector2> p, List<int> source, float[] gapWeight, float crossing)
    {
        var river = _lines.River!;
        for (int round = 0; round < 4; round++)
        {
            for (int pass = 0; pass < 400; pass++)
            {
                var tight = new bool[p.Count];
                bool any = false;
                for (int k = 4; k + 4 < p.Count; k++)
                {
                    if (Radius(p[k - 4], p[k], p[k + 4]) < 1.02f * _t.RailRadius)
                    {
                        any = true;
                        for (int m = Math.Max(2, k - 12); m <= Math.Min(p.Count - 3, k + 12); m++)
                        {
                            tight[m] = true;
                        }
                    }
                }
                if (!any)
                {
                    break;
                }
                p = p.Select((q, k) => tight[k] ? (p[k - 2] + p[k - 1] + q + p[k + 1] + p[k + 2]) / 5f : q).ToList();
            }
            if (round == 3)
            {
                break;
            }

            // Where easing pulled the rail onto the water's clearance, push it back out, eased over 200 m either way.
            var push = new Vector2[p.Count];
            bool pushed = false;
            for (int k = 0; k < p.Count; k++)
            {
                var near = _lines.NearestOn(river, p[k].X, p[k].Y);
                float want = (0.5f * river.Points[source[k]].Width) + _t.RailClear - 4f;
                if (near is { } nn && nn.Distance < want && gapWeight[source[k]] <= 0f && MathF.Abs(river.Points[source[k]].Along - crossing) > (0.5f * CrossMetres) + 100f)
                {
                    push[k] = (p[k] - nn.Point.At).Normalized() * (want - nn.Distance + 4f);
                    pushed = true;
                }
            }
            if (!pushed)
            {
                break;
            }
            int ease = (int)(200f / Step);
            p = p.Select((q, k) =>
            {
                var most = Vector2.Zero;
                for (int m = Math.Max(0, k - ease); m <= Math.Min(p.Count - 1, k + ease); m++)
                {
                    var s = push[m] * (1f - ((float)Math.Abs(k - m) / (ease + 1)));
                    most = s.LengthSquared() > most.LengthSquared() ? s : most;
                }
                return q + most;
            }).ToList();
        }
        return p;
    }

    // The eased points resampled every Step metres, each keeping the river point its nearest source came from.
    private (List<Vector2>, List<int>) Resample(List<Vector2> p, List<int> source)
    {
        var (even, from) = GeneratedLines.Even(p);
        return (even, from.Select(f => source[f]).ToList());
    }

    private Span SpanOf(int ks, int ke, float water, float width)
    {
        var (a, b) = (_points[ks], _points[ke]);
        return new Span(a.Along, b.Along, new Vector3(a.At.X, a.Water, a.At.Y), new Vector3(b.At.X, b.Water, b.At.Y), Heading(a.Direction), Heading(b.Direction), water, width);
    }

    // The line `p` relaid over a viaduct's site, planned from the river. It is sought near river metres `crossing` where
    // the river runs nearly straight, squarest first. The deck crosses with both abutments AbutmentClear off the water and
    // takes the fewest bays whose end fills keep off it. Arcs of `radius` lead into its ends, kept off the water. It gives the points, their river sources, the deck's
    // first and last point and the site's river metres. Null where no site holds.
    private (List<Vector2>, List<int>, int, int, float)? PlaceViaduct(GeneratedLines.Line river, List<Vector2> p, List<int> source, float radius, float crossing, float[] h)
    {
        var rp = river.Points;
        float Dry(Vector2 q) => _lines.NearestOn(river, q.X, q.Y) is { } r ? r.Distance - (0.5f * r.Point.Width) : float.MaxValue;
        bool Clear(Vector2 q) => Dry(q) > WaterInner;
        int Nearest(Vector2 q) => Enumerable.Range(0, p.Count).MinBy(k => p[k].DistanceSquaredTo(q));
        var nearCreek = _lines.WithinOf(_lines.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek).ToList(), CreekClear);
        var sites = Enumerable.Range(8, Math.Max(rp.Count - 16, 0)).Where(j => j % 4 == 0 && MathF.Abs(rp[j].Along - crossing) <= SiteReach)
            .OrderBy(j => MathF.Abs(rp[j].Along - crossing)).ToList();
        // Each site of a turn is tried on its own, so the turn's sites run in parallel. Break keeps every site before a
        // fitting one tried, so the first that fits in the sequential order is the one taken.
        (List<Vector2>, List<int>, int, int, float)? Site(int j, float turn)
        {
            var c = rp[j].At;
            var t = (rp[j + 4].At - rp[j - 4].At).Normalized();
            float w = Enumerable.Range(j - 8, 17).Max(i => rp[i].Width), sine = MathF.Sin(Mathf.DegToRad(turn));
            int least = Math.Max(2, (int)MathF.Ceiling(((0.5f * w) + AbutmentClear) * 2f / (sine * SetPieceKit.Pitch)));
            int kc = Nearest(c);
            if (least > ViaductBays || kc < 40 || kc > p.Count - 41)
            {
                return null;
            }
            // The deck runs downstream from the line's bank before the crossing to its bank after.
            float before = MathF.Sign(t.Cross(p[kc - 40] - c));
            var d = t.Rotated(Mathf.DegToRad(turn) * -before);
            bool Holds(int bays)
            {
                float pier = 0.5f * bays * SetPieceKit.Pitch, reach = pier + SetPieceKit.AbutmentBack + Step;
                // A creek bridge cannot stand against an abutment, so no creek runs within CreekClear past either one.
                bool creek = new[] { -1f, 1f }.Any(e => Enumerable.Range(0, (int)((reach - pier + CreekClear) / 8f) + 1)
                    .Select(k => c + (d * e * (pier + (k * 8f)))).Any(q => nearCreek(q.X, q.Y)));
                return !creek && new[] { -1f, 1f }.All(e => Dry(c + (d * e * pier)) >= AbutmentClear && Dry(c + (d * e * reach)) >= AbutmentClear
                    && !Spills(river, c + (d * e * pier), -d * e, rp[j].Water, h) && !RaisesWater(c + (d * e * pier), rp[j].Water, h));
            }
            // At a skew an end fill's slope can reach the water beside its abutment; another bay carries the deck past it.
            int fit = Enumerable.Range(least, ViaductBays - least + 1).FirstOrDefault(Holds);
            if (fit == 0)
            {
                return null;
            }
            float half = (0.5f * fit * SetPieceKit.Pitch) + SetPieceKit.AbutmentBack + Step;
            Vector2 a = c - (d * half), b = c + (d * half);
            int ka = Nearest(a), kb = Nearest(b);
            List<Vector2>? first = null, last = null;
            int i1 = -1, i2 = -1;
            for (int r = 6; r <= 60 && first == null && ka - r >= 4; r += 4)
            {
                (first, i1) = (Path(p[ka - r], Direction(p, ka - r), a, d, radius, Clear), ka - r);
            }
            for (int r = 6; r <= 60 && first != null && last == null && kb + r < p.Count - 4; r += 4)
            {
                (last, i2) = (Path(b, d, p[kb + r], Direction(p, kb + r), radius, Clear), kb + r);
            }
            if (first == null || last == null || i1 >= i2)
            {
                return null;
            }
            int steps = (int)MathF.Round(2f * half / Step);
            var deck = Enumerable.Range(1, steps - 1).Select(k => a.Lerp(b, (float)k / steps));
            var run = first.Concat(deck).Concat(last).ToList();
            int m = run.Count;
            var src = Enumerable.Range(0, m).Select(k => source[i1 + (int)MathF.Round(k * (i2 - i1) / (m - 1f))]);
            return (p.Take(i1).Concat(run).Concat(p.Skip(i2 + 1)).ToList(), source.Take(i1).Concat(src).Concat(source.Skip(i2 + 1)).ToList(),
                i1 + first.Count - 1, i1 + first.Count - 1 + steps, rp[j].Along);
        }
        for (float turn = 90f; turn >= SiteTurnLeast; turn -= 5f)
        {
            var tried = new (List<Vector2>, List<int>, int, int, float)?[sites.Count];
            System.Threading.Tasks.Parallel.For(0, sites.Count, (k, state) =>
            {
                tried[k] = Site(sites[k], turn);
                if (tried[k] != null)
                {
                    state.Break();
                }
            });
            if (tried.FirstOrDefault(t => t != null) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    // A viaduct's formation over the river at `water` as its ends are planned, with the grade's lift.
    private float Planned(float water) => water + Math.Max(_t.RailAbove, _t.RailAboveMin + ViaductAbove) + FillLift;

    // Whether an abutment's foot at `pier` stands on ground Grade must raise, in a ground quad with a corner in water.
    private bool RaisesWater(Vector2 pier, float water, float[] h)
    {
        if (_lines.Ground(h, pier.X, pier.Y) >= Planned(water) - SetPieceKit.AbutmentDepth + 0.5f)
        {
            return false;
        }
        float quad = GeneratedWorld.MeshMetres, x0 = _grid.Centre.X - _grid.HalfExtent, z0 = _grid.Centre.Y - _grid.HalfExtent;
        float x = x0 + (MathF.Floor((pier.X - x0) / quad) * quad), z = z0 + (MathF.Floor((pier.Y - z0) / quad) * quad);
        return new[] { (x, z), (x + quad, z), (x, z + quad), (x + quad, z + quad) }.Any(q => _lines.WaterAt(q.Item1, q.Item2) != null);
    }

    // Whether the end fill at an abutment's pier line `pier`, the deck running on `inward`, stands over the river's water.
    // It is read as GeneratedTrack builds it, at the formation the viaduct is planned for over the river at `water`.
    // Each row falls at 2 in 3 to each side until it meets the ground `h`. Past the pier line the rows' crest falls too.
    private bool Spills(GeneratedLines.Line river, Vector2 pier, Vector2 inward, float water, float[] h)
    {
        float formation = Planned(water), crest = 0.5f * _t.RailFormation;
        var side = new Vector2(-inward.Y, inward.X);
        bool Wet(Vector2 q) => _lines.NearestOn(river, q.X, q.Y) is { } r && r.Distance < 0.5f * r.Point.Width;
        float Under(Vector2 q) => Math.Max(water, _lines.Ground(h, q.X, q.Y));
        // The built rows stand every 8 m past the pier line. The first whose crest edges both lie under the ground is the last drawn.
        for (int k = -(int)((SetPieceKit.AbutmentBack + Step) / 4f); ; k++)
        {
            float u = 4f * k, top = formation - (Math.Max(u, 0f) / 1.5f);
            var row = pier + (inward * u);
            if (k > 0 && k % 2 == 0 && top < Under(row + (side * crest)) && top < Under(row - (side * crest)))
            {
                return false;
            }
            foreach (float sign in new[] { -1f, 1f })
            {
                for (float v = 0f; top - (v / 1.5f) > water; v += 4f)
                {
                    var q = row + (side * sign * (crest + v));
                    if (top - (v / 1.5f) < _lines.Ground(h, q.X, q.Y))
                    {
                        break;
                    }
                    if (Wet(q))
                    {
                        return true;
                    }
                }
            }
        }
    }

    // The built viaduct on the straight, level run from point ks to ke over the ground `h`. The span is trimmed to the kit's
    // deck between its wing walls' ends. There the drawn track meets the deck's own track at the formation. A run whose end
    // `mirror` lies on a mirror (-1 its first, 1 its last) goes on as its own image there. The kit lays the whole run.
    // The span keeps this side's pieces, its end on the mirror, and the image stands the rest. `drawn` reads the drawn ground.
    private Span Viaduct(int ks, int ke, float water, float width, float[] h, int mirror = 0, bool drawn = false)
    {
        var (a, b) = (_points[ks], _points[ke]);
        float run = b.Along - a.Along, datum = a.Water, length = mirror == 0 ? run : 2f * run, offset = mirror < 0 ? run : 0f;
        float Run(float f) => mirror < 0 ? MathF.Abs((2f * f) - 1f) : mirror > 0 ? 1f - MathF.Abs(1f - (2f * f)) : f;
        // Over dry ground the kit reads the drawn ground every 4 m, raised by what the end fills will lift it. So no end
        // bay's arch feet stand buried in a rise. FitPiers stands the piers on the graded ground.
        int n = drawn ? (int)(length / 4f) : 40;
        var depth = Enumerable.Range(0, n + 1).Select(i => a.At.Lerp(b.At, Run((float)i / n)))
            .Select(q => drawn ? datum - Mirrored(h, q) - FillLiftsGround : datum - _lines.Ground(h, q.X, q.Y)).ToArray();
        var pieces = SetPieceKit.Viaduct(length, depth, datum - water);
        float from = mirror < 0 ? run : pieces[0].Along - SetPieceKit.AbutmentBack, to = mirror > 0 ? run : pieces[1].Along + SetPieceKit.AbutmentBack;
        if (mirror != 0 && pieces.Take(2).All(p => p.Along > from - 0.01f && p.Along < to + 0.01f))
        {
            // The kit dropped the bays by the mirror, so an embankment runs up to the rest: it is carried on the bank too.
            pieces.Clear();
        }
        var dir = (b.At - a.At).Normalized();
        var (start, end) = (a.At + (dir * (from - offset)), a.At + (dir * (to - offset)));
        return new Span(a.Along + from - offset, a.Along + to - offset, new Vector3(start.X, datum, start.Y), new Vector3(end.X, datum, end.Y), Heading(dir), Heading(dir), water, width,
            pieces.Where(p => float.IsNaN(p.Y) || (p.Along > from - 0.01f && p.Along < to + 0.01f)).Select(p => p with { Along = p.Along - from }).ToList());
    }

    // The drawn ground at `q`, or in the border block its image's across the mirror where that is higher. The image stands
    // the same pieces on the border's own ground, which is not the inner ground mirrored.
    private float Mirrored(float[] h, Vector2 q)
    {
        float ground = Drawn(h, q), inner = _grid.HalfExtent - _grid.BorderMetres;
        foreach (var e in new[] { _points[0].At, _points[^1].At })
        {
            var o = e - _grid.Centre;
            bool alongX = MathF.Abs(o.X) >= MathF.Abs(o.Y);
            float across = alongX ? q.X - _grid.Centre.X : q.Y - _grid.Centre.Y, side = alongX ? o.X : o.Y;
            if (MathF.Abs(across) >= inner && MathF.Sign(across) == MathF.Sign(side))
            {
                ground = Math.Max(ground, Drawn(h, alongX ? new Vector2((2f * e.X) - q.X, q.Y) : new Vector2(q.X, (2f * e.Y) - q.Y)));
            }
        }
        return ground;
    }

    // The line `p` with each bent run relaid straight on a chord RelayMargin past its ends. Arcs a tenth over the radius
    // limit meet it from the line before and after, kept off barred ground. A run near a mirror takes the straight lead
    // there on back over it instead. Null where no arc fits.
    private List<Vector2>? Relaid(List<Vector2> p, List<(int From, int To)> runs, float[] h)
    {
        int margin = (int)(RelayMargin / Step);
        float radius = 1.1f * _t.RailRadius;
        bool Keep(Vector2 q) => !RailRoute.Barring(_grid, _lines, h, q);
        float Between(List<Vector2> q, int from, int to) => Enumerable.Range(from, to - from).Sum(k => q[k].DistanceTo(q[k + 1]));
        var q = p.ToList();
        // The last run first, so the earlier runs' points keep their places.
        foreach (var (ks, ke) in runs.OrderByDescending(r => r.From))
        {
            int ka = ks - margin, kb = ke + margin, n = q.Count;
            bool head = ka < 8, tail = kb > n - 9;
            if (head && tail)
            {
                return null;
            }
            var (a, b) = (q[Math.Max(ka, 0)], q[Math.Min(kb, n - 1)]);
            var d = (b - a).Normalized();
            if (!head && !tail && Nudged(q, ka, kb, radius, Keep) is { } nudged)
            {
                q = nudged;
                continue;
            }
            if (head)
            {
                (a, d) = (q[0], Direction(q, 0));
                b = a + (d * Between(q, 0, kb));
            }
            else if (tail)
            {
                (b, d) = (q[^1], Direction(q, n - 1));
                a = b - (d * Between(q, ka, n - 1));
            }
            List<Vector2>? first = head ? new List<Vector2> { a } : null, last = tail ? new List<Vector2> { b } : null;
            int i1 = head ? 0 : -1, i2 = tail ? n - 1 : -1;
            for (int r = 6; r <= 60 && first == null && ka - r >= 4; r += 4)
            {
                (first, i1) = (Path(q[ka - r], Direction(q, ka - r), a, d, radius, Keep), ka - r);
            }
            for (int r = 6; r <= 60 && first != null && last == null && kb + r < n - 4; r += 4)
            {
                (last, i2) = (Path(b, d, q[kb + r], Direction(q, kb + r), radius, Keep), kb + r);
            }
            if (first == null || last == null)
            {
                return null;
            }
            int steps = Math.Max(1, (int)MathF.Round(a.DistanceTo(b) / Step));
            var chord = Enumerable.Range(1, steps - 1).Select(k => a.Lerp(b, (float)k / steps));
            q = q.Take(i1).Concat(first).Concat(chord).Concat(last).Concat(q.Skip(i2 + 1)).ToList();
        }
        return q;
    }

    // The line `q` with points ka to kb moved square onto their chord. The move eases out over RelayEase either side, so
    // a gentle bend moves least. Null where a curve comes under `radius` or a point onto barred ground.
    private List<Vector2>? Nudged(List<Vector2> q, int ka, int kb, float radius, Func<Vector2, bool> keep)
    {
        int ease = (int)(RelayEase / Step), from = ka - ease, to = kb + ease;
        if (from < 8 || to > q.Count - 9)
        {
            return null;
        }
        var (a, d) = (q[ka], (q[kb] - q[ka]).Normalized());
        var side = new Vector2(-d.Y, d.X);
        var moved = q.ToList();
        for (int k = from; k <= to; k++)
        {
            float w = k < ka ? Mathf.SmoothStep(0f, 1f, (float)(k - from) / ease) : k > kb ? Mathf.SmoothStep(0f, 1f, (float)(to - k) / ease) : 1f;
            moved[k] = q[k] - (side * (q[k] - a).Dot(side) * w);
        }
        bool holds = Enumerable.Range(from - 4, to - from + 9).All(k => keep(moved[k]) && Radius(moved[k - 4], moved[k], moved[k + 4]) >= radius);
        return holds ? moved : null;
    }

    // Each built viaduct's piers on the drawn ground `h`. The kit fits them to the ungraded ground its samples read. An
    // image stands on its own side of the mirror. A pier line whose foot would float takes the pier its ground needs.
    private void FitPiers(float[] h)
    {
        for (int k = 0; k < _viaducts.Count; k++)
        {
            var s = _viaducts[k];
            if (s.Pieces == null)
            {
                continue;
            }
            var start = new Vector2(s.Start.X, s.Start.Z);
            var dir = (new Vector2(s.End.X, s.End.Z) - start).Normalized();
            float length = s.To - s.From, springing = s.Start.Y - SetPieceKit.Spring;
            var pieces = s.Pieces.ToList();
            var abutments = pieces.Where(p => p.Model == "viaduct_abutment").Select(p => p.Along).ToList();
            var lines = pieces.Where(p => p.Model == "viaduct_bay").SelectMany(p => new[] { p.Along - (0.5f * SetPieceKit.Pitch), p.Along + (0.5f * SetPieceKit.Pitch) })
                .Where(a => a > -0.01f && a < length + 0.01f && abutments.All(b => MathF.Abs(b - a) > 0.1f)).DistinctBy(a => MathF.Round(a)).ToList();
            foreach (float a in lines)
            {
                var foot = start + (dir * a);
                float need = springing - Drawn(h, foot);
                int at = pieces.FindIndex(p => p.Model.StartsWith("viaduct_pier_", StringComparison.Ordinal) && MathF.Abs(p.Along - a) < 0.1f);
                // A pier line on the mirror stands in the span it is mirrored from; its image gains none.
                bool mirror = a < 0.01f || a > length - 0.01f;
                if (need > (at < 0 ? 0f : -SetPieceKit.Spring - pieces[at].Y) && !(mirror && at < 0))
                {
                    var pier = SetPieceKit.Pier(at < 0 ? a : pieces[at].Along, need);
                    if (at < 0)
                    {
                        pieces.Add(pier);
                    }
                    else
                    {
                        pieces[at] = pier;
                    }
                }
            }
            _viaducts[k] = s with { Pieces = pieces };
        }
    }

    // Builds each tunnel stretch a bore can take. A hill too narrow to cover the walls or too short for two linings takes a
    // short bore. It needs cover over the middle alone and one lining. PortalGround's hills close the ground over its walls. On the
    // open route a stretch no bore takes is dropped, and Grade cuts it as plain track; the river's line keeps it for PlainTrack.
    private void BuildTunnels(float[] h)
    {
        float inner = _grid.HalfExtent - _grid.BorderMetres;
        for (int k = _tunnels.Count - 1; k >= 0; k--)
        {
            // No short bore in the border block: its folded ground leaves the narrow hill open over the bore at the mirror.
            var s = _tunnels[k];
            bool inside = _points.Where(q => q.Along >= s.From && q.Along <= s.To)
                .All(q => Math.Max(MathF.Abs(q.At.X - _grid.Centre.X), MathF.Abs(q.At.Y - _grid.Centre.Y)) < inner);
            if ((Tunnel(s, h, true, 2) ?? (inside ? Tunnel(s, h, false, 1) : null)) is { } built)
            {
                _tunnels[k] = built;
            }
            else if (_t.RailRoute == BiomeProfile.LineTune.OpenRoute)
            {
                _tunnels.RemoveAt(k);
            }
        }
    }

    // After the grade, an unbuilt tunnel whose drawn ground lies under the formation throughout is laid as plain track. The
    // cut has taken its short hill, so this moves no ground.
    private void PlainTrack(float[] h) =>
        _tunnels.RemoveAll(s => s.Pieces == null && _points.Where(q => q.Along >= s.From && q.Along <= s.To)
            .All(q => new[] { -HalfWidth, 0f, HalfWidth }.All(o => Drawn(h, q.At + (new Vector2(-q.Direction.Y, q.Direction.X) * o)) - q.Water <= FlatOver)));

    // The built tunnel in the stretch `s`. It takes the longest run whose drawn ground keeps the bore's cover over its middle,
    // and over its walls where `walls`. That run is trimmed to whole lining segments about its middle; null under `least`.
    private Span? Tunnel(Span s, float[] h, bool walls, int least)
    {
        var at = _points.Where(q => q.Along >= s.From && q.Along <= s.To).ToList();
        var covered = Runs(at.Count, k =>
        {
            var side = new Vector2(-at[k].Direction.Y, at[k].Direction.X) * (Bore.HalfWidth + Lining);
            return (walls ? new[] { at[k].At - side, at[k].At, at[k].At + side } : new[] { at[k].At }).All(q => Drawn(h, q) - at[k].Water >= Cover);
        });
        if (covered.Count == 0)
        {
            return null;
        }
        var (ks, ke) = covered.MaxBy(r => r.To - r.From);
        float run = at[ke].Along - at[ks].Along;
        int segments = (int)((run - (2f * SetPieceKit.PortalDepth)) / SetPieceKit.Segment);
        if (segments < least)
        {
            return null;
        }
        float length = (2f * SetPieceKit.PortalDepth) + (segments * SetPieceKit.Segment), from = at[ks].Along + (0.5f * (run - length));
        var (a, b) = (GeneratedLines.At(Line, from), GeneratedLines.At(Line, from + length));
        return new Span(from, from + length, new Vector3(a.At.X, a.Water, a.At.Y), new Vector3(b.At.X, b.Water, b.At.Y), Heading(a.Direction), Heading(b.Direction), 0f, 0f,
            SetPieceKit.Tunnel(length));
    }

    // The ground at a point as the chunk mesh draws it from the heights `h`. It reads one sample a mesh quad, each quad split
    // from its low corner to its high one, as Grid.HeightAt does.
    private float Drawn(float[] h, Vector2 q)
    {
        int n = _grid.Samples, stride = (int)(GeneratedWorld.MeshMetres / _grid.Spacing);
        float u = (q.X - _grid.Centre.X + _grid.HalfExtent) / GeneratedWorld.MeshMetres, v = (q.Y - _grid.Centre.Y + _grid.HalfExtent) / GeneratedWorld.MeshMetres;
        int a = Math.Clamp((int)MathF.Floor(u), 0, ((n - 1) / stride) - 1), b = Math.Clamp((int)MathF.Floor(v), 0, ((n - 1) / stride) - 1);
        float fu = u - a, fv = v - b;
        float H(int i, int j) => h[(j * stride * n) + (i * stride)];
        float h00 = H(a, b), h01 = H(a, b + 1), h11 = H(a + 1, b + 1), h10 = H(a + 1, b);
        return fv >= fu ? h00 + (fu * (h11 - h01)) + (fv * (h01 - h00)) : h00 + (fu * (h10 - h00)) + (fv * (h11 - h10));
    }

    // A bore piece `length` metres long, laid on the chord of the line it covers and pitched and turned to it. So each floor
    // meets the next at the line. A lining also stretches past each end by the wedge a turn opens there.
    private GeneratedWorld.PlacedObject Bored(Span s, SetPieceKit.Piece p, float length)
    {
        float s0 = s.From + (p.Heading == 180f ? p.Along - length : p.Along), s1 = s0 + length;
        Vector3 On(float along) => GeneratedLines.At(Line, along) is var q ? new Vector3(q.At.X, q.Water, q.At.Y) : default;
        var (a, b) = p.Heading == 180f ? (On(s1), On(s0)) : (On(s0), On(s1));
        var d = (b - a).Normalized();
        float ea = 0f, eb = 0f;
        if (p.Model.StartsWith("tunnel_lining", StringComparison.Ordinal))
        {
            // The wedge at a joint is the reach of the lining's widest point times the turn between this chord and the next.
            float reach = Math.Max(Bore.HalfWidth, Bore.Wall + Bore.Rise) + Lining;
            // Two linings each close half the wedge; one beside a portal closes all of it, as a portal never stretches.
            float Wedge(Vector3 next, float at) => (reach * MathF.Tan(d.AngleTo(next) * (Portal(at) ? 1f : 0.5f))) + 0.02f;
            bool Portal(float at) => MathF.Abs(at - s.From - SetPieceKit.PortalDepth) < 0.01f || MathF.Abs(s.To - SetPieceKit.PortalDepth - at) < 0.01f;
            // The neighbour's chord: a portal's, a mouth's two segments, or one lining's.
            float Up(float at) => Portal(at) ? SetPieceKit.PortalDepth : MathF.Abs(s.To - SetPieceKit.PortalDepth - (2f * SetPieceKit.Segment) - at) < 0.01f ? 2f * SetPieceKit.Segment : SetPieceKit.Segment;
            float Down(float at) => Portal(at) ? SetPieceKit.PortalDepth : MathF.Abs(at - s.From - SetPieceKit.PortalDepth - (2f * SetPieceKit.Segment)) < 0.01f ? 2f * SetPieceKit.Segment : SetPieceKit.Segment;
            ea = p.Heading == 180f ? Wedge((On(s1) - On(s1 + Up(s1))).Normalized(), s1) : Wedge((On(s0) - On(s0 - Down(s0))).Normalized(), s0);
            eb = p.Heading == 180f ? Wedge((On(s0 - Down(s0)) - On(s0)).Normalized(), s0) : Wedge((On(s1 + Up(s1)) - On(s1)).Normalized(), s1);
        }
        var origin = a - (d * ea);
        return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, origin, Mathf.RadToDeg(MathF.Atan2(d.Z, d.X)), 8f, Origin: true,
            Pitch: Mathf.RadToDeg(MathF.Asin(Math.Clamp(d.Y, -1f, 1f))), Stretch: ((b - a).Length() + ea + eb) / length);
    }

    // Whether a point lies in a built portal's cutting, where nothing is placed.
    private bool InCutting(float x, float z)
    {
        foreach (var (at, inward, _, _) in _faces)
        {
            var d = new Vector2(x, z) - at;
            float s = d.Dot(inward);
            if (s > -CutReach - 32f && s < FaceClear + 20f && MathF.Abs(d.Cross(inward)) < HeadwallHalf + WingSplay + 40f)
            {
                return true;
            }
        }
        return false;
    }

    // A built span's image between `from` and `to` along the mirrored line: its pieces run back from its far end, turned about.
    // A viaduct's image cut off at the grid's edge keeps its place on the straight past it and only the pieces on the grid. A
    // viaduct piece on the mirror stands once, in the span it is mirrored from.
    private Span ImageOf(Span s, float from, float to)
    {
        float end = Line.Points[^1].Along, length = to - from;
        bool viaduct = s.Pieces!.Any(p => p.Model.StartsWith("viaduct", StringComparison.Ordinal));
        var (a, b) = (GeneratedLines.At(Line, from), GeneratedLines.At(Line, to));
        var dir = (b.At - a.At).Normalized();
        var (start, finish) = viaduct ? (a.At - (dir * Math.Max(-from, 0f)), b.At + (dir * Math.Max(to - end, 0f))) : (a.At, b.At);
        float heading = Heading(dir);
        return s with
        {
            From = from,
            To = to,
            Start = new Vector3(start.X, s.Start.Y, start.Y),
            End = new Vector3(finish.X, s.Start.Y, finish.Y),
            StartHeading = heading,
            EndHeading = heading,
            Pieces = s.Pieces!.Where(p => !viaduct || (MathF.Abs(p.Along) > 0.01f && MathF.Abs(p.Along - length) > 0.01f
                    && from + length - p.Along >= 0f && from + length - p.Along <= end))
                .Select(p => p with { Along = length - p.Along, Heading = p.Heading + 180f }).ToList(),
        };
    }

    // Puts each segment into every cell within the earthwork's reach of it, a siding's offset beyond.
    private void Index()
    {
        float reach = Reach + SidingOffset;
        for (int s = 0; s + 1 < _points.Count; s++)
        {
            var (a, b) = (_points[s].At, _points[s + 1].At);
            int x0 = (int)MathF.Floor((Math.Min(a.X, b.X) - reach) / CellMetres), x1 = (int)MathF.Floor((Math.Max(a.X, b.X) + reach) / CellMetres);
            int z0 = (int)MathF.Floor((Math.Min(a.Y, b.Y) - reach) / CellMetres), z1 = (int)MathF.Floor((Math.Max(a.Y, b.Y) + reach) / CellMetres);
            for (int cz = z0; cz <= z1; cz++)
            {
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!_cells.TryGetValue((cx, cz), out var list))
                    {
                        _cells[(cx, cz)] = list = new List<int>();
                    }
                    list.Add(s);
                }
            }
        }
    }

    // 1 away from the unbuilt spans. It eases to 0 over 32 m outside a viaduct, so its ground is left alone. A built
    // viaduct's fill runs 16 m in under its wing walls. It eases over 32 m inside a tunnel, so the cut runs whole to the portal.
    private float Keep(float along)
    {
        float keep = 1f;
        foreach (var s in _viaducts)
        {
            // A built span's end on a mirror has no abutment: its image carries the deck on.
            float beyond = s.Pieces == null ? Math.Max(s.From - along, along - s.To)
                : Math.Max(s.Abutted(true) ? s.From - along : float.MinValue, s.Abutted(false) ? along - s.To : float.MinValue);
            keep *= s.Pieces != null ? Mathf.SmoothStep(-16f, 16f, beyond) : Mathf.SmoothStep(0f, 32f, beyond);
        }
        // A built tunnel's cut stops at its faces; PortalGround shapes the ground at each face.
        foreach (var s in _tunnels)
        {
            keep *= Mathf.SmoothStep(s.Pieces != null ? -8f : -32f, 0f, Math.Max(s.From - along, along - s.To));
        }
        // A wash's bridge stands over the wash as it is, so no fill dams it.
        foreach (var b in _bridges)
        {
            keep *= b.Creek < 0 ? Mathf.SmoothStep(0f, 32f, Math.Max(b.From - along, along - b.To)) : 1f;
        }
        return keep;
    }

    // Cuts and fills the heights to the formation, flat RailCore past its edge (CutCore in a cut), easing back over RailEase. Never within
    // a line's water and its margin, a held box, or an unbuilt span.
    private void Grade(float[] h)
    {
        int n = _grid.Samples;
        float flat = HalfWidth + _t.RailCore;
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float x = _grid.Centre.X - _grid.HalfExtent + (i * _grid.Spacing), z = _grid.Centre.Y - _grid.HalfExtent + (j * _grid.Spacing);
                if (Nearest(x, z, Reach) is not { } near)
                {
                    continue;
                }
                int k = (j * n) + i;
                bool cut = h[k] > near.Point.Water - Sink;
                float target = near.Point.Water - Sink, core = cut ? HalfWidth + CutCore : flat;
                float w = (1f - Mathf.SmoothStep(core, core + _t.RailEase, near.Distance)) * Keep(near.Point.Along);
                float guard = _lines.Guard(_lines.Fold(x, z));
                // Beside the viaduct a fill comes nearer the river, as its approach embankments must, but never nearer a creek.
                bool abutment = !cut && _viaducts.Any(s => near.Point.Along > s.From - 300f && near.Point.Along < s.To + 300f)
                    && _lines.All.All(l => l.Kind != GeneratedLines.LineKind.Creek || _lines.DistanceTo(l, x, z) > FillOuter + 20f);
                w *= (cut ? _lines.WaterGuard(x, z, WaterInner, WaterOuter) : abutment ? _lines.WaterGuard(x, z, WaterOuter, FillInner) : _lines.WaterGuard(x, z, FillInner, FillOuter)) * guard;
                h[k] += (target - h[k]) * w;

                // No ground stands over the formation outside a tunnel's depth: every quad holding the formation is cut under it.
                if (near.Distance < ClampMetres && guard >= 1f && !_tunnels.Any(s => near.Point.Along > s.From + (s.Pieces != null ? 0f : CutCore) && near.Point.Along < s.To - (s.Pieces != null ? 0f : CutCore)))
                {
                    h[k] = Math.Min(h[k], target);
                }
            }
        });

        // A bank too low for an abutment's foot is raised under it, so the abutment never floats.
        foreach (var s in _viaducts.Where(s => s.Pieces != null))
        {
            var start = new Vector2(s.Start.X, s.Start.Z);
            var dir = (new Vector2(s.End.X, s.End.Z) - start).Normalized();
            foreach (var p in s.Pieces!.Where(p => p.Model == "viaduct_abutment"))
            {
                // The ground is drawn in mesh quads, so the foot's quad corners are read and lifted, which lifts the foot by the same.
                var q = start + (dir * p.Along);
                int stride = (int)(GeneratedWorld.MeshMetres / _grid.Spacing);
                float u = (q.X - _grid.Centre.X + _grid.HalfExtent) / _grid.Spacing / stride, v = (q.Y - _grid.Centre.Y + _grid.HalfExtent) / _grid.Spacing / stride;
                int a = (int)u * stride, b = (int)v * stride;
                if (a < 0 || b < 0 || a + stride >= n || b + stride >= n)
                {
                    continue;
                }
                int[] corners = { (b * n) + a, (b * n) + a + stride, ((b + stride) * n) + a, ((b + stride) * n) + a + stride };
                float fu = u - (int)u, fv = v - (int)v;
                float ground = Mathf.Lerp(Mathf.Lerp(h[corners[0]], h[corners[1]], fu), Mathf.Lerp(h[corners[2]], h[corners[3]], fu), fv);
                float lift = s.Start.Y - SetPieceKit.AbutmentDepth + 0.5f - ground;
                if (lift <= 0f)
                {
                    continue;
                }
                // A corner in water rises no higher than under its level; the corners on land rise further to make up its share.
                float[] weight = { (1f - fu) * (1f - fv), fu * (1f - fv), (1f - fu) * fv, fu * fv };
                float? Water(int k) => _lines.WaterAt(_grid.Centre.X - _grid.HalfExtent + (k % n * _grid.Spacing), _grid.Centre.Y - _grid.HalfExtent + (k / n * _grid.Spacing));
                float owed = 0f, dry = 0f;
                for (int c = 0; c < 4; c++)
                {
                    if (Water(corners[c]) is { } level)
                    {
                        float rise = Math.Clamp(level - WetUnder - h[corners[c]], 0f, lift);
                        h[corners[c]] += rise;
                        owed += weight[c] * (lift - rise);
                    }
                    else
                    {
                        dry += weight[c];
                    }
                }
                for (int c = 0; c < 4; c++)
                {
                    h[corners[c]] += Water(corners[c]) == null ? lift + (owed / dry) : 0f;
                }
            }
        }
    }

    // A bridge over the creek met `along` the line, in whole spans. It spans the creek's water as it slants under the toe of a
    // low embankment, and the margin the earthwork keeps off it either side.
    private void AddBridge(GeneratedLines.Line creek, float along, float creekAlong)
    {
        var c = GeneratedLines.At(creek, creekAlong);
        var d = GeneratedLines.At(Line, along).Direction;
        float sine = Math.Max(MathF.Abs(d.Cross(c.Direction)), 0.4f), cosine = MathF.Abs(d.Dot(c.Direction));
        float toe = HalfWidth + (1.5f * (_t.RailBridgeClear + 3f));
        float length = ((c.Width + (2f * toe * cosine)) / sine) + (2f * WaterInner) + 4f;
        int spans = Math.Max(2, (int)MathF.Ceiling(length / _t.RailSpan));
        float half = 0.5f * spans * _t.RailSpan, end = Line.Points[^1].Along;
        float from = Math.Max(along - half, 0f), to = Math.Min(along + half, end);

        // A span more at an end whose ground lies more than 4 m under the formation, up to three. No skirt hangs over a hole.
        bool Low(float a) => a > 0f && a < end && GeneratedLines.At(Line, a) is var q && _grid.HeightAt(q.At.X, q.At.Y) < q.Water - 4f;
        for (int k = 0; k < 3 && Low(from); k++)
        {
            from = Math.Max(from - _t.RailSpan, 0f);
        }
        for (int k = 0; k < 3 && Low(to); k++)
        {
            to = Math.Min(to + _t.RailSpan, end);
        }
        _bridges.Add(new Bridge(creek.Id, from, to, (int)MathF.Round((to - from) / _t.RailSpan)));
    }
    // The sidings on straight level reaches away from the gaps, bridges and spans, at least 2 km apart. Each lies on the
    // side away from the river.
    private void LaySidings()
    {
        int want = _t.SidingsMin + (int)(_grid.Hash(_grid.Seed, 2, 850) * (_t.SidingsMax - _t.SidingsMin + 1));
        var p = _points;
        var picks = new List<(float Rank, float From, float Length)>();
        // The seed's draws count from the first point inside the map, so a line carried on past its ends keeps its sidings.
        int k0 = p.FindIndex(q => q.Along >= _inside.From);
        for (int k = k0; k < p.Count; k += 4)
        {
            float length = Mathf.Lerp(_t.SidingMin, _t.SidingMax, _grid.Hash(_grid.Seed, 3 + k - k0, 850));
            float from = p[k].Along, to = from + length + (2f * Turnout);
            if (to > _inside.To - 200f || from < _inside.From + 200f)
            {
                continue;
            }
            var run = p.Where(q => q.Along >= from && q.Along <= to).ToList();
            bool level = run.Zip(run.Skip(1), (a, b) => MathF.Abs(b.Water - a.Water) / Math.Max(b.Along - a.Along, 1f)).All(g => g < 0.002f);
            bool straight = run.Count > 8 && Enumerable.Range(4, run.Count - 8).All(m => Radius(run[m - 4].At, run[m].At, run[m + 4].At) > Tangent);
            bool clear = !run.Any(q => q.Gap) && !_bridges.Any(b => b.To > from - 200f && b.From < to + 200f)
                && !_viaducts.Concat(_tunnels).Any(s => s.To > from - 300f && s.From < to + 300f);
            if (level && straight && clear)
            {
                picks.Add((_grid.Hash(_grid.Seed, 1000 + k - k0, 850), from, length));
            }
        }
        foreach (var (_, from, length) in picks.OrderBy(q => q.Rank))
        {
            if (_sidings.Count >= want)
            {
                break;
            }
            if (_sidings.Any(s => MathF.Abs(s.From - from) < 2000f))
            {
                continue;
            }
            float to = from + length + (2f * Turnout), mid = 0.5f * (from + to);
            var at = GeneratedLines.At(Line, mid);
            // Away from the river it runs beside; on open country to the seed's side, where GeneratedTrack stands its poles.
            bool open = _t.RailRoute == BiomeProfile.LineTune.OpenRoute;
            var near = !open && _lines.River is { } river ? _lines.NearestOn(river, at.At.X, at.At.Y) : null;
            int side = open ? (_grid.Hash(_grid.Seed, 6, 850) < 0.5f ? -1 : 1) : near is { } r ? (at.At - r.Point.At).Dot(new Vector2(-at.Direction.Y, at.Direction.X)) > 0f ? 1 : -1 : 1;
            var off = at.At + (new Vector2(-at.Direction.Y, at.Direction.X) * side * SidingOffset);
            _sidings.Add(new Siding(from, to, side, new Vector3(off.X, at.Water, off.Y), Heading(at.Direction), length));
        }
        _sidings.Sort((a, b) => a.From.CompareTo(b.From));
    }

    /// <summary>A stretch of the line left unbuilt: metres along from and to, and its ends (a tunnel's portals) at the
    /// formation's height. Each end has the line's heading in degrees from world x toward z. A viaduct's also carries the
    /// river's water height and width at the crossing; a tunnel's are 0. A built viaduct's <see cref="Pieces"/> run from
    /// its start along the straight to its end, the formation their datum. A built tunnel's run along the line, each on
    /// the formation where it stands. An unbuilt span has none.</summary>
    public readonly record struct Span(float From, float To, Vector3 Start, Vector3 End, float StartHeading, float EndHeading, float Water, float Width,
        IReadOnlyList<SetPieceKit.Piece>? Pieces = null)
    {
        /// <summary>Whether a built viaduct's start, else its end, stands on an abutment. An end on the border block's mirror has
        /// none: the deck goes on as its image.</summary>
        public bool Abutted(bool start)
        {
            float at = start ? SetPieceKit.AbutmentBack : To - From - SetPieceKit.AbutmentBack;
            return Pieces != null && Pieces.Any(p => p.Model == "viaduct_abutment" && MathF.Abs(p.Along - at) < 0.01f);
        }
    }

    /// <summary>A creek bridge: the creek's line id, metres along the rail from and to, and its count of equal spans.</summary>
    public readonly record struct Bridge(int Creek, float From, float To, int Spans);

    /// <summary>A siding: metres along the main line from and to, its turnouts included, and its side, +1 right looking downstream.
    /// Then its middle at the formation's height, its heading in degrees from world x toward z, and its straight length.</summary>
    public readonly record struct Siding(float From, float To, int Side, Vector3 Middle, float Heading, float Length);
}
