using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// A ridge-and-valley world's parallel ridges (<see cref="BiomeProfile.ParallelRidgeTune"/>). Crest lines run along one
/// strike heading per world, a jittered spacing apart, each bent along its length. Each ridge is asymmetric and round
/// topped, with saddles, a plunging nose on some, and ravines down its flanks; the floor falls along the valleys. It is a
/// pure field of world position the grid adds over its tiles and holds off pins. Its lines are read back as
/// <see cref="RidgeLine"/> and <see cref="ValleyLine"/>. Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/ParallelRidges.cs.
/// </summary>
public sealed class ParallelRidges
{
    // The most a ridge bends away from a held box, metres. Two lines a least spacing apart, each meandering its most, keep
    // more room than two bends, so bent lines never cross.
    internal const float BendMost = 500f;

    // Metres between two ridges' rows of the bend and crest noises, so neighbouring ridges bend apart.
    private const float RowMetres = 20011f;

    // Metres each ridge's noises shift along the strike, so one ridge's noise lattice lines miss the next ridge's.
    private const float ColumnMetres = 7333.7f;

    // Metres between the points of a read-back line.
    private const float LineStep = 64f;

    // How far either way of the middle the ridge lines are laid, past the grid's corners and a bend.
    private const float Reach = 16000f;

    // The crest width is read within this many metres of the top, as the brief measured it.
    private const float CrestDrop = 20f;

    // The shifts of the ridge set across the strike the steering tries, a spacing's sixteenths.
    private const int Shifts = 16;

    // A ridge bends away from a held box in steps of BendStep metres, easing back over BendRamp along it.
    private const float BendStep = 50f;
    private const float BendRamp = 2500f;

    // A bent ridge whose toe still stands more than this many metres over a held box's margin takes a gap there. The
    // hold flattens a lower toe.
    private const float Toe = 80f;

    // Relief over a held box's points past which it counts as sitting on a ridge, metres.
    private const float Sits = 30f;

    private readonly BiomeProfile.ParallelRidgeTune _t;
    private readonly GeneratedWorld.Grid _grid;
    private readonly Ridge[] _ridges;
    private readonly float _round;
    private readonly List<Gap> _gaps = new();
    private readonly Rect2[] _holds;

    internal ParallelRidges(GeneratedWorld.Grid grid, BiomeProfile.ParallelRidgeTune tune, IReadOnlyList<Rect2> held, IReadOnlyList<Rect2>? fades = null)
    {
        _grid = grid;
        _t = tune;
        float heading = MathF.PI * grid.Hash(grid.Seed, 0, 701);
        Along = new Vector2(MathF.Cos(heading), MathF.Sin(heading));
        SteepSign = grid.Hash(grid.Seed, 0, 702) < 0.5f ? 1 : -1;
        // The fold rounds no wider than half the border block, so it leaves the block's inner edge as it is.
        _round = Math.Min(tune.FoldRound, 0.5f * grid.BorderMetres);
        _holds = held.Concat(fades ?? Array.Empty<Rect2>()).ToArray();

        // The set shifts across the strike by the sixteenths of a spacing that leave the fewest held boxes on a ridge.
        // Among those the lowest Score wins. Shift 0 lays the middle halfway between ridges -1 and 0 and wins a tie.
        _ridges = Lay(0f);
        int best = 0;
        float bestScore = float.MaxValue;
        for (int k = 0; k < Shifts && held.Count > 0; k++)
        {
            _ridges = Lay(k * 0.5f * (_t.SpacingMin + _t.SpacingMax) / Shifts);
            var (score, sitting) = Score(held);
            Steered = k == 0 ? (sitting, sitting) : Steered;
            if (score < bestScore - 1f)
            {
                (best, bestScore, Steered) = (k, score, (Steered.Before, sitting));
            }
        }
        _ridges = Lay(best * 0.5f * (_t.SpacingMin + _t.SpacingMax) / Shifts);

        // Then each ridge still reaching into a held box and its margin bends away from it, up to BendMost. One that
        // still reaches takes a gap as wide as the box and its margin. A ridge bends and is cut once a box.
        foreach (var box in held)
        {
            var grown = box.Grow(_t.GapMargin);
            var c = Folded(box.GetCenter().X, box.GetCenter().Y);
            float s = c.Dot(Along), across = c.Dot(Across);
            float hs = 0.5f * ((grown.Size.X * MathF.Abs(Along.X)) + (grown.Size.Y * MathF.Abs(Along.Y)));
            var bent = new HashSet<int>();
            var cut = new HashSet<int>();
            while (Worst(grown) is var (r, relief) && relief > Sits)
            {
                if (bent.Add(r))
                {
                    // Pushed out a step at a time until none of the box's points it holds stands over the floor.
                    var bends = _ridges[r].Bends;
                    bends.Add((s, 0f, hs));
                    float sign = Line(r, s) > across ? 1f : -1f;
                    for (float push = BendStep; push <= BendMost && Worst(grown, r).Relief > Sits; push += BendStep)
                    {
                        bends[^1] = (s, sign * push, hs);
                    }
                    Bent++;
                }
                else if (relief > Toe && cut.Add(r))
                {
                    Cut(_ridges[r].Index, s, 2f * hs);
                }
                else
                {
                    break;
                }
            }
        }
    }

    /// <summary>The strike: the unit direction (world x, z) every ridge runs along.</summary>
    public Vector2 Along { get; }

    /// <summary>Across the strike, <see cref="Along"/> turned a right angle; a ridge's position counts along it.</summary>
    public Vector2 Across => Along.Orthogonal();

    /// <summary>+1 where every ridge's steep flank faces along <see cref="Across"/>, -1 where it faces against it.</summary>
    public int SteepSign { get; }

    /// <summary>The strike's heading, degrees from world +x toward +z, 0 to 180.</summary>
    public float Heading => Mathf.RadToDeg(MathF.Atan2(Along.Y, Along.X));

    /// <summary>The gaps cut through ridges so far, the held boxes' and any a caller asked for with <see cref="Cut"/>.</summary>
    public IReadOnlyList<Gap> Gaps => _gaps;

    /// <summary>How many ridges bent away from a held box.</summary>
    public int Bent { get; private set; }

    /// <summary>The held boxes sitting on a ridge before and after the steering shifted the ridge set. A box sits on one
    /// where a point of it or its margin has relief over 30 m.</summary>
    public (int Before, int After) Steered { get; private set; }

    /// <summary>How many ridges the field lays, past the grid both ways; an array index counts 0 to this less 1.</summary>
    internal int Count => _ridges.Length;

    /// <summary>Metres either side of the border block's middle over which <see cref="Folded"/> rounds the fold.</summary>
    internal float Round => _round;

    /// <summary>Cuts a gap through ridge <paramref name="index"/> (a <see cref="RidgeLine.Index"/>) at
    /// <paramref name="along"/> metres along the strike from the grid's middle, <paramref name="floor"/> wide at the floor
    /// or GapFloor if wider. The crest falls to the floor at the gap's wall slope. The flanks narrow with it, so each
    /// side ends in a nose. A <paramref name="slope"/> above 0 replaces GapSlope. Only a cut made before the grid solves
    /// its heights shows in the ground.</summary>
    public Gap Cut(int index, float along, float floor = 0f, float slope = 0f)
    {
        int r = Array.FindIndex(_ridges, x => x.Index == index);
        var ridge = _ridges[r];
        floor = Math.Max(floor, _t.GapFloor);
        // A smooth step's steepest slope is 1.5 times its mean.
        float ramp = 1.5f * (ridge.Height + _t.HeightVary) / (slope > 0f ? slope : _t.GapSlope);
        ridge.Gaps.Add((along, floor, ramp));
        float t = Line(r, along);
        var at = _grid.Centre + (along * Along) + (t * Across);
        var gap = new Gap(index, at, along, floor, floor + ramp);
        _gaps.Add(gap);
        return gap;
    }

    /// <summary>The field at a world point, before the pinned hold. Relief is the ridges' height over the valley floor; fall
    /// is the floor's own rise along the strike (<see cref="BiomeProfile.ParallelRidgeTune.FloorFall"/>).</summary>
    internal (float Relief, float Fall) At(float x, float z)
    {
        var g = Place(x, z);
        var v = g.V;
        float h = Flanks(g, out float fans);

        // The floor's own relief: two low terraces stepping up toward the flanks, a gentle roll, and each hollow's fan at
        // its foot. None lies on the middle line, so the line B4's river and rail take stays smooth.
        float floor = v.Span - v.RunLo - v.RunHi, half = 0.5f * Math.Max(floor, 0f), q = MathF.Abs(g.T - v.LineLo - v.RunLo - half);
        float side = Mathf.SmoothStep(60f, 260f, q), grow = Mathf.SmoothStep(_t.BenchAbove, _t.BenchAbove + 500f, floor);
        float terraces = _t.BenchHeight * grow * (Mathf.SmoothStep(0.25f * half, (0.25f * half) + 160f, q) + Mathf.SmoothStep(0.6f * half, (0.6f * half) + 160f, q));
        float roll = _t.RollHeight * Math.Clamp(0.5f + ((_grid.Fbm(g.S, g.T, _t.RollMetres, 76, 2) - 0.5f) / 0.3f), 0f, 1f);
        h += side * (terraces + roll + fans);

        // Toward a border corner, where both axes fold, the relief fades so the fold's rings stay low.
        float inner = _grid.HalfExtent - _grid.BorderMetres, middle = _grid.HalfExtent - (0.5f * _grid.BorderMetres);
        float corner = Mathf.SmoothStep(inner, middle, MathF.Abs(g.P.X)) * Mathf.SmoothStep(inner, middle, MathF.Abs(g.P.Y));
        return (h * (1f - (_t.CornerFade * corner)), _t.FloorFall * g.S);
    }

    /// <summary>The flanks' height at a world point with their ledge, hollows and spurs. It leaves out the floor's terraces,
    /// roll and fans and the corner fade, so where a floor ends reads from it.</summary>
    internal float FlankRelief(float x, float z) => Flanks(Place(x, z), out _);

    /// <summary>The share of the field kept at a world point, which the grid multiplies the relief by. It is 0 within 0.7
    /// of a held box's half-size and 1 past the box and its gap margin.</summary>
    internal float Keep(float x, float z)
    {
        float keep = 1f;
        foreach (var box in _holds)
        {
            var (middle, half) = (box.GetCenter(), 0.5f * box.Size);
            keep *= 1f - (Mathf.SmoothStep(half.X + _t.GapMargin, 0.7f * half.X, MathF.Abs(x - middle.X)) * Mathf.SmoothStep(half.Y + _t.GapMargin, 0.7f * half.Y, MathF.Abs(z - middle.Y)));
        }
        return keep;
    }

    /// <summary>Whether the ground at a world point is the field's rock. That is the steep flank's ledge where it runs,
    /// and the deepest steep hollows. The grid draws rock only where the quad is steep as well.</summary>
    internal bool Rock(float x, float z)
    {
        var g = Place(x, z);
        var steep = Steep(g);
        if (steep.Height < _t.HeightMin * 0.5f || steep.D <= 0f || steep.D >= steep.Run)
        {
            return false;
        }
        // The band: the ledge's face and a little either side, where the ledge noise passes.
        float face = LedgeAt(steep.Crest);
        if (Ledge(steep.Ridge, g.S) > 0.5f && MathF.Abs(steep.D - face) < (0.5f * _t.LedgeWidth) + 40f)
        {
            return true;
        }
        // A streak down the axis of a deep hollow, over the flank's middle.
        var (off, depth, _) = Hollow(g.S, steep.D, steep.Ridge, true);
        float u = steep.D / steep.Run;
        return off < 0.45f && depth > 1f && u > 0.25f && u < 0.85f;
    }

    /// <summary>Each ridge's crest line and each valley's floor line, running downhill, read back from the solved
    /// <paramref name="grid"/> (<see cref="GeneratedWorld.Grid.HeightAt"/>). Only the part of the grid the border fold leaves
    /// as it is counts. A ridge broken by its nose, a dam or that edge gives one line a piece.</summary>
    internal (IReadOnlyList<RidgeLine> Ridges, IReadOnlyList<ValleyLine> Valleys) Lines(GeneratedWorld.Grid grid)
    {
        float limit = grid.HalfExtent - (0.5f * grid.BorderMetres) - _round;
        var ridges = new List<RidgeLine>();
        var valleys = new List<ValleyLine>();
        int steps = (int)(Reach / LineStep);
        Vector3 Point(float s, float t) => new(grid.Centre.X + (s * Along.X) + (t * Across.X), 0f, grid.Centre.Y + (s * Along.Y) + (t * Across.Y));
        // A designed block stands hills of its own, so no ridge or valley runs through it.
        bool Inside(Vector3 p) => MathF.Abs(p.X - grid.Centre.X) <= limit && MathF.Abs(p.Z - grid.Centre.Y) <= limit && !grid.SetPieces.Any(s => s.Box.HasPoint(new Vector2(p.X, p.Z)));
        Vector3 Ground(Vector3 p) => p with { Y = grid.HeightAt(p.X, p.Z) };
        for (int r = 0; r + 1 < _ridges.Length; r++)
        {
            var crest = new List<Vector3>();
            var floor = new List<Vector3>();
            void FlushCrest()
            {
                if (crest.Count >= 2)
                {
                    var saddles = _ridges[r].Saddles.Select(d => (d.S, d.Depth, P: Point(d.S, Line(r, d.S))))
                        .Where(d => Inside(d.P) && crest.Any(c => (new Vector2(c.X, c.Z) - new Vector2(d.P.X, d.P.Z)).Length() <= LineStep))
                        .Select(d => new Saddle(Ground(d.P), d.Depth)).ToList();
                    ridges.Add(new RidgeLine(_ridges[r].Index, crest.ToList(), saddles));
                }
                crest.Clear();
            }
            void FlushFloor()
            {
                if (floor.Count >= 2 && grid.Lines is { } lines && lines.Regraded(r))
                {
                    // A river's valley falls as its water does and rises past the reach's ends. Each end runs down to the
                    // low point, one line a side.
                    float Designed(Vector3 p) => lines.Fall(p.X, p.Z, At(p.X, p.Z).Fall, 0f);
                    var heights = floor.Select(Designed).ToList();
                    int low = heights.IndexOf(heights.Min());
                    foreach (var (part, from, to) in new[] { (floor.Take(low + 1).ToList(), 0, low), (floor.Skip(low).Reverse().ToList(), floor.Count - 1, low) })
                    {
                        if (part.Count >= 2)
                        {
                            valleys.Add(new ValleyLine(_ridges[r].Index, part, (heights[from] - heights[to]) / (LineStep * (part.Count - 1))));
                        }
                    }
                }
                else if (floor.Count >= 2)
                {
                    // Downhill: the floor rises along the strike where the fall is above 0.
                    valleys.Add(new ValleyLine(_ridges[r].Index, _t.FloorFall > 0f ? floor.AsEnumerable().Reverse().ToList() : floor.ToList(), MathF.Abs(_t.FloorFall)));
                }
                floor.Clear();
            }
            for (int k = -steps; k <= steps; k++)
            {
                float s = k * LineStep;
                var c = Point(s, Line(r, s));
                if (Inside(c) && Presence(_ridges[r], s) > 0.05f)
                {
                    crest.Add(Ground(c));
                }
                else
                {
                    FlushCrest();
                }
                var v = Valley(r, r + 1, s);
                var f = Point(s, v.LineLo + v.RunLo + (0.5f * (v.Span - v.RunLo - v.RunHi)));
                if (Inside(f))
                {
                    floor.Add(Ground(f));
                }
                else
                {
                    FlushFloor();
                }
            }
            FlushCrest();
            FlushFloor();
        }
        return (ridges, valleys);
    }

    // The valley between ridges lo and hi = lo + 1 at s: both lines and leans, each ridge's height, crest width and flank
    // run. The floor takes the room the flanks leave, at least FloorMin. It is never wider than the spacing less the flanks'
    // least run. Where the ridges close in, the flanks keep their least run and meet.
    internal (float LineLo, float LineHi, float LeanLo, float LeanHi, float HeightLo, float HeightHi, float CrestLo, float CrestHi,
        float RunLo, float RunHi, float Span) Valley(int lo, int hi, float s)
    {
        float lineLo = Line(lo, s), lineHi = Line(hi, s), span = lineHi - lineLo;
        float mean = 0.5f * (_ridges[lo].Height + _ridges[hi].Height), least = _t.FlankPerMetre * mean;
        float floor = Math.Clamp(span - (mean / _t.SteepSlope / _t.SteepShare), _t.FloorMin, Math.Max(_t.FloorMin, span - least));
        float flanks = Math.Max(span - floor, least);
        // The lower ridge's steep side faces the higher where the steep sign is +1.
        float shareLo = SteepSign > 0 ? _t.SteepShare : 1f - _t.SteepShare;
        float pLo = Presence(_ridges[lo], s), pHi = Presence(_ridges[hi], s);
        return (lineLo, lineHi, Lean(lo, s), Lean(hi, s), CrestHeight(lo, s), CrestHeight(hi, s), CrestWidth(lo, s), CrestWidth(hi, s),
            flanks * shareLo * (0.4f + (0.6f * pLo)), flanks * (1f - shareLo) * (0.4f + (0.6f * pHi)), span);
    }

    /// <summary>The <see cref="RidgeLine.Index"/> of the ridge at array index <paramref name="r"/>.</summary>
    internal int IndexOf(int r) => _ridges[r].Index;

    /// <summary>The middle line of the floor between ridges <paramref name="lo"/> and lo + 1 (array indices) at
    /// <paramref name="s"/>, metres across the strike, and the floor's width.</summary>
    internal (float Middle, float Floor) FloorAt(int lo, float s)
    {
        var v = Valley(lo, lo + 1, s);
        float floor = v.Span - v.RunLo - v.RunHi;
        return (v.LineLo + v.RunLo + (0.5f * floor), floor);
    }

    /// <summary>Hollow <paramref name="cell"/> on ridge <paramref name="r"/>'s steep or gentle flank, <paramref name="d"/>
    /// metres down it. It gives the axis in metres along the strike, the depth's draw and the head as a share of the run.
    /// The axis is where the hollow's warped cell meets the cell's offset, found by fixed-point steps.</summary>
    internal (float S, float Depth, float Head) HollowAxis(int r, bool steep, int cell, float d)
    {
        int side = (_ridges[r].Index * 2) + (steep ? 1 : 0);
        float target = (cell + 0.35f + (0.3f * _grid.Hash(cell, side, 724))) * _t.RavineMetres, s = target;
        for (int k = 0; k < 6; k++)
        {
            s = target - (_t.RavineWarp * (Noise(_ridges[r].Index, s, d, 3f * _t.RavineMetres, 75) - 0.5f) / 0.15f);
        }
        return (s, 0.4f + (1.2f * _grid.Hash(cell, side, 723)), 0.05f + (0.4f * _grid.Hash(cell, side, 725)));
    }

    // The two ridges either side of (s, t), as array indices; the lines never cross, so the first above t closes it.
    internal (int Lo, int Hi) Bracket(float s, float t)
    {
        int lo = 0, hi = _ridges.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            (lo, hi) = Line(mid, s) <= t ? (mid, hi) : (lo, mid);
        }
        return (lo, hi);
    }

    // A ridge's line across the strike at s, its base bent by a noise along the strike. The bend is held to 1.5 meanders
    // either way, so two lines a least spacing apart never cross.
    internal float Line(int r, float s)
    {
        float line = _ridges[r].Base + (_t.Meander * Math.Clamp((Noise(_ridges[r].Index, s, 0f, _t.BendMetres, 70) - 0.5f) / 0.15f, -1.5f, 1.5f));
        // Bent away from a held box: the whole push across the box, eased back over the ramp past it.
        foreach (var (at, push, half) in _ridges[r].Bends)
        {
            line += push * (1f - Mathf.SmoothStep(half, half + BendRamp, MathF.Abs(s - at)));
        }
        return line;
    }

    internal float Lean(int r, float s) => (Line(r, s + 16f) - Line(r, s - 16f)) / 32f;

    internal float CrestHeight(int r, float s)
    {
        var ridge = _ridges[r];
        float vary = _t.HeightVary * Math.Clamp((Noise(ridge.Index, s, 0f, _t.VaryMetres, 71) - 0.5f) / 0.15f, -1.5f, 1.5f) / 1.5f;
        float dip = 0f;
        foreach (var (at, depth) in ridge.Saddles)
        {
            float u = (s - at) / _t.SaddleWidth;
            dip += MathF.Abs(u) < 2f ? depth * MathF.Exp(-4f * MathF.Log(2f) * u * u) : 0f;
        }
        // Knobs and sags along the crest, from two octaves so none is narrower than the knob metres' half.
        float knob = _t.KnobHeight * Math.Clamp((Noise(ridge.Index, s, 0f, _t.KnobMetres, 73, 2) - 0.5f) / 0.15f, -1.5f, 1.5f) / 1.5f;
        return Math.Max(((ridge.Height + vary + knob) * Presence(ridge, s)) - dip, 0f);
    }

    // The grid's offset from its middle, folded at the border as GeneratedWorld.FoldBorder folds it. The fold is rounded over
    // _round metres either side of the block's middle, so a flank crossing it bends there instead of creasing.
    internal Vector2 Folded(float x, float z)
    {
        float half = _grid.HalfExtent, block = _grid.BorderMetres, middle = half - (0.5f * block);
        float Fold(float offset)
        {
            float a = MathF.Abs(offset);
            if (a <= half - block)
            {
                return offset;
            }
            float u = MathF.Abs(a - middle);
            return MathF.CopySign(middle - (u >= _round ? u : (u * u / (2f * _round)) + (0.5f * _round)), offset);
        }
        return new Vector2(Fold(x - _grid.Centre.X), Fold(z - _grid.Centre.Y));
    }

    // The two flanks' height at a point, rounded where they meet, with the ledge, hollows and spurs; and the hollows' fans.
    private float Flanks(Spot g, out float fans)
    {
        var v = g.V;
        float a = Profile(v.HeightLo, g.RunLo, v.CrestLo, g.DLo), b = Profile(v.HeightHi, g.RunHi, v.CrestHi, g.DHi);
        // The steep flank's ledge just under its crest, on the ridges that carry one.
        var steep = Steep(g);
        float ledge = _t.LedgeHeight * Math.Min(steep.Height / _t.HeightMin, 1f) * Ledge(steep.Ridge, g.S) * LedgeShelf(steep.Crest, steep.D);
        (a, b) = SteepSign > 0 ? (a + (a > 0f ? ledge : 0f), b) : (a, b + (b > 0f ? ledge : 0f));
        // Two flanks that meet above the floor round into one another rather than crease, over at most the lower's height.
        float k = Math.Min(_t.Smooth, Math.Min(a, b)), overlap = Math.Max(k - MathF.Abs(a - b), 0f);
        float h = Math.Max(a, b) + (k > 0f ? overlap * overlap / (4f * k) : 0f);

        // Hollows down each flank, deeper on the gentle side, and spurs between them. They follow the fall line, deepen
        // downslope and fade out at the crest and the toe.
        float ravine = Ravine(g.S, g.DLo, g.RunLo, g.Lo, SteepSign > 0, out float fanLo) + Ravine(g.S, g.DHi, g.RunHi, g.Hi, SteepSign < 0, out float fanHi);
        fans = fanLo + fanHi;
        return Math.Max(h - (ravine * Mathf.SmoothStep(0f, 2f * _t.RavineDepth, h)), 0f);
    }

    // A height profile across one flank. The top curves at a radius that makes it crest width wide within CrestDrop. Then a
    // straight flank, and a concave toe over ToeShare of the run that eases into the floor.
    private float Profile(float height, float run, float crest, float d)
    {
        if (height <= 0f || d >= run)
        {
            return 0f;
        }
        float rc = crest * crest / (8f * CrestDrop), toe = _t.ToeShare * run, b = run - (0.5f * toe);
        float disc = (b * b) - (2f * rc * height);
        float m = disc > 0f ? (b - MathF.Sqrt(disc)) / rc : b / rc;
        float top = Math.Min(m * rc, run - toe);
        m = height / (run - (0.5f * top) - (0.5f * toe));
        float drop = d <= top ? m * d * d / (2f * Math.Max(top, 1e-3f))
            : d <= run - toe ? (m * top * 0.5f) + (m * (d - top))
            : height - (m * (run - d) * (run - d) / (2f * Math.Max(toe, 1e-3f)));
        return Math.Max(height - drop, 0f);
    }

    // A hollow's depth less its spur's height at d down a flank, and the fan the hollow spreads past its toe.
    private float Ravine(float s, float d, float run, int ridge, bool steep, out float fan)
    {
        fan = 0f;
        float u = d / Math.Max(run, 1f);
        if (_t.RavineDepth <= 0f || u <= 0f || u >= 1.3f)
        {
            return 0f;
        }
        var (off, depth, head) = Hollow(s, d, ridge, steep);
        float gully = off < 1f ? MathF.Pow(MathF.Cos(0.5f * MathF.PI * off), 2f) : 0f;
        // The fan: a low mound across the toe, widest at the hollow's axis.
        fan = _t.FanHeight * gully * (u > 0.85f ? MathF.Sin(MathF.PI * (u - 0.85f) / 0.45f) : 0f);
        if (u >= 1f)
        {
            return 0f;
        }
        // Deepest two thirds of the way down. The spur's lift uses no per-hollow draw, so it runs on across a cell's edge.
        float amp = _t.RavineDepth * (steep ? _t.RavineSteep : 1f) * MathF.Sin(MathF.PI * MathF.Pow(u, 1.6f));
        return amp * ((depth * gully * Mathf.SmoothStep(head, head + 0.15f, u)) - (_t.SpurHeight * (1f - gully) * Mathf.SmoothStep(0.1f, 0.3f, u)));
    }

    // The hollow nearest s on one flank: its offset from s in half-widths, its depth's draw and where it heads. One hollow
    // every ravine metres along the strike runs down the fall line, wandering by the warp as it goes, off its cell's middle.
    private (float Off, float Depth, float Head) Hollow(float s, float d, int ridge, bool steep)
    {
        float w = (s + (_t.RavineWarp * (Noise(_ridges[ridge].Index, s, d, 3f * _t.RavineMetres, 75) - 0.5f) / 0.15f)) / _t.RavineMetres;
        int cell = (int)MathF.Floor(w), side = (_ridges[ridge].Index * 2) + (steep ? 1 : 0);
        float off = MathF.Abs(w - cell - 0.35f - (0.3f * _grid.Hash(cell, side, 724))) / 0.3f;
        return (off, 0.4f + (1.2f * _grid.Hash(cell, side, 723)), 0.05f + (0.4f * _grid.Hash(cell, side, 725)));
    }

    // Where the point lies: folded, along and across the strike, its ridges either side and their valley. Distances and
    // runs are square to each leaning line, so a run keeps its share of the span across the strike.
    private Spot Place(float x, float z)
    {
        var p = Folded(x, z);
        float s = p.Dot(Along), t = p.Dot(Across);
        var (lo, hi) = Bracket(s, t);
        var v = Valley(lo, hi, s);
        float kLo = MathF.Sqrt(1f + (v.LeanLo * v.LeanLo)), kHi = MathF.Sqrt(1f + (v.LeanHi * v.LeanHi));
        return new Spot(p, s, t, lo, hi, v, (t - v.LineLo) / kLo, (v.LineHi - t) / kHi, v.RunLo / kLo, v.RunHi / kHi);
    }

    // The steep flank in the point's valley: its ridge, distance down it, run, crest width and crest height.
    private (int Ridge, float D, float Run, float Crest, float Height) Steep(Spot g) =>
        SteepSign > 0 ? (g.Lo, g.DLo, g.RunLo, g.V.CrestLo, g.V.HeightLo) : (g.Hi, g.DHi, g.RunHi, g.V.CrestHi, g.V.HeightHi);

    // 1 where a ledge ridge's ledge runs at s, 0 where its noise breaks it, eased between.
    private float Ledge(int r, float s) =>
        _grid.Hash(_ridges[r].Index, 0, 726) >= _t.LedgeShare ? 0f : Mathf.SmoothStep(0.45f, 0.6f, Noise(_ridges[r].Index, s, 0f, _t.LedgeMetres, 74, 2));

    // The ledge's face, metres down the steep flank from the crest line: two ledge widths past the crest's edge.
    private float LedgeAt(float crest) => (0.5f * crest) + (2f * _t.LedgeWidth);

    // 1 over the ledge's shelf, rising from the crest and dropping over the face, 0 below it.
    private float LedgeShelf(float crest, float d)
    {
        float face = LedgeAt(crest), w = 0.5f * _t.LedgeWidth;
        return Mathf.SmoothStep(0.25f * crest, face - w, d) * (1f - Mathf.SmoothStep(face - w, face + w, d));
    }

    // The ridge set laid with the middle `shift` metres across the strike past halfway between ridges -1 and 0.
    private Ridge[] Lay(float shift)
    {
        var ridges = new List<Ridge> { Make(-1, shift - (0.5f * Spacing(-1))), Make(0, shift + (0.5f * Spacing(-1))) };
        while (ridges[^1].Base < Reach)
        {
            ridges.Add(Make(ridges[^1].Index + 1, ridges[^1].Base + Spacing(ridges[^1].Index)));
        }
        while (ridges[0].Base > -Reach)
        {
            ridges.Insert(0, Make(ridges[0].Index - 1, ridges[0].Base - Spacing(ridges[0].Index - 1)));
        }
        return ridges.ToArray();
    }

    // The laid set's score ranks the boxes sitting on a ridge first, by a 5 by 5 lattice of each. Then it ranks the
    // highest relief on those lattices, then the relief summed over the boxes' lattices with their margins.
    private (float Score, int Sitting) Score(IReadOnlyList<Rect2> held)
    {
        float score = 0f;
        int sitting = 0;
        foreach (var box in held)
        {
            float most = Points(box, 5).Max(p => At(p.X, p.Z).Relief);
            sitting += most > Sits ? 1 : 0;
            score += (100f * most) + Points(box.Grow(_t.GapMargin), 5).Sum(p => At(p.X, p.Z).Relief);
        }
        return (score + (1e7f * sitting), sitting);
    }

    // An n by n lattice of world points over a box, its edges included.
    private IEnumerable<(float X, float Z)> Points(Rect2 box, int n) =>
        Enumerable.Range(0, n * n).Select(k => (box.Position.X + (box.Size.X * (k % n) / (n - 1)), box.Position.Y + (box.Size.Y * (k / n) / (n - 1))));

    // The ridge (array index) whose flank holds the highest point of a box's 5 by 5 lattice, and that point's relief. With
    // a ridge given, the highest of the points that ridge holds.
    private (int Ridge, float Relief) Worst(Rect2 box, int only = -1)
    {
        int Holder(Spot g) => g.DLo / Math.Max(g.RunLo, 1f) <= g.DHi / Math.Max(g.RunHi, 1f) ? g.Lo : g.Hi;
        var points = Points(box, 5).Select(p => (R: Holder(Place(p.X, p.Z)), H: At(p.X, p.Z).Relief)).Where(p => only < 0 || p.R == only).ToList();
        return points.Count == 0 ? (only, 0f) : points.MaxBy(p => p.H);
    }

    private float CrestWidth(int r, float s)
    {
        float n = Math.Clamp((Noise(_ridges[r].Index, s, 0f, _t.CrestMetres, 72) - 0.5f) / 0.15f, -1.5f, 1.5f) / 1.5f;
        return Math.Clamp(_t.CrestWidth + (n * (n > 0f ? _t.CrestMax - _t.CrestWidth : _t.CrestWidth - _t.CrestMin)), _t.CrestMin, _t.CrestMax);
    }

    // 1 along a ridge, falling to 0 over the nose's metres to where a nosed ridge ends, and over a gap's ramp into its floor.
    private float Presence(Ridge ridge, float s)
    {
        float p = ridge.NoseSide == 0 ? 1f : Mathf.SmoothStep(0f, _t.NoseMetres, ridge.NoseSide * (ridge.NoseAt - s));
        foreach (var (at, floor, ramp) in ridge.Gaps)
        {
            p *= Mathf.SmoothStep(0.5f * floor, (0.5f * floor) + ramp, MathF.Abs(s - at));
        }
        return p;
    }

    // A ridge's own value noise at s along the strike and an offset across it.
    private float Noise(int index, float s, float across, float metres, int channel, int octaves = 3) =>
        _grid.Fbm(s + (index * ColumnMetres), (index * RowMetres) + across, metres, channel, octaves);

    private float Spacing(int index) => Mathf.Lerp(_t.SpacingMin, _t.SpacingMax, _grid.Hash(index, 0, 710));

    // A ridge's draws, from its index on the field's own layers: height, saddles a least spacing apart, and a nose.
    private Ridge Make(int index, float baseAt)
    {
        var g = _grid;
        float height = Mathf.Lerp(_t.HeightMin, _t.HeightMax, 0.5f * (g.Hash(index, 0, 711) + g.Hash(index, 0, 712)));
        var saddles = new List<(float S, float Depth)>();
        int count = Math.Min((int)(g.Hash(index, 0, 713) * (_t.SaddlesMax + 1)), _t.SaddlesMax);
        for (int k = 0; k < count; k++)
        {
            float at = (g.Hash(index, k, 714) - 0.5f) * 2f * _t.SaddleReach;
            if (saddles.All(d => MathF.Abs(d.S - at) > 3f * _t.SaddleWidth))
            {
                // A saddle keeps a fifth of the ridge: a cut to the floor is a water gap, the river's to make.
                saddles.Add((at, Math.Min(Mathf.Lerp(_t.SaddleDepthMin, _t.SaddleDepthMax, g.Hash(index, k, 715)), 0.8f * height)));
            }
        }
        // A nose lies on the outer half of the reach, pointing away from the middle. So a ridge crosses the middle whole.
        int side = g.Hash(index, 0, 722) < 0.5f ? 1 : -1;
        bool nosed = g.Hash(index, 0, 720) < _t.NoseShare;
        return new Ridge(index, baseAt, height, saddles.ToArray(), nosed ? side * _t.SaddleReach * (0.5f + (0.5f * g.Hash(index, 0, 721))) : 0f,
            nosed ? side : 0, new List<(float S, float Floor, float Ramp)>(), new List<(float S, float Push, float Half)>());
    }

    /// <summary>A saddle (wind gap): its lowest point on the crest line at the ground's height. Its depth is how far it dips
    /// under the ridge's crest either side, metres.</summary>
    public readonly record struct Saddle(Vector3 Position, float Depth);

    /// <summary>A gap through ridge <see cref="Index"/>. Its middle lies on the crest line (world x, z), metres
    /// <see cref="Along"/> the strike from the grid's middle. Its widths are at the floor and at half the ridge's height.</summary>
    public readonly record struct Gap(int Index, Vector2 Position, float Along, float FloorWidth, float HalfWidth);

    private readonly record struct Ridge(int Index, float Base, float Height, (float S, float Depth)[] Saddles, float NoseAt, int NoseSide,
        List<(float S, float Floor, float Ramp)> Gaps, List<(float S, float Push, float Half)> Bends);

    private readonly record struct Spot(Vector2 P, float S, float T, int Lo, int Hi,
        (float LineLo, float LineHi, float LeanLo, float LeanHi, float HeightLo, float HeightHi, float CrestLo, float CrestHi, float RunLo, float RunHi, float Span) V,
        float DLo, float DHi, float RunLo, float RunHi);

    /// <summary>One ridge's crest as a polyline (world x, ground height, world z) every 64 m along the strike, with its
    /// saddles. The index counts across the strike; ridge 0 is the first past the grid's middle.</summary>
    public sealed record RidgeLine(int Index, IReadOnlyList<Vector3> Crest, IReadOnlyList<Saddle> Saddles);

    /// <summary>A valley's floor line (thalweg) every 64 m, downhill, between ridge <see cref="Below"/> and the next across
    /// the strike. Its fall is the floor's designed drop along it, metres a metre.</summary>
    public sealed record ValleyLine(int Below, IReadOnlyList<Vector3> Floor, float Fall);
}
