using System;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// A generated world's rock face as broken rock standing out of forest, where the profile's <c>rock_face</c> group is
/// live. Its outline frays past the grid's rock edge field. The face stands in ledges that wander about the contour.
/// Benches of forest floor run along some of them, and talus lies below. Pure: the grid's fields in,
/// numbers out. <see cref="GeneratedWorld"/> cuts the ground mesh by it, <see cref="ForestCover"/> keeps trees off it
/// and <see cref="GeneratedStones"/> lays the talus's stones.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/RockFace.cs.
/// </summary>
public sealed class RockFace
{
    // The fray noise's layers (GeneratedWorld.Grid.Noise channels), past every channel the grid reads.
    private const int FrayChannel = 90;

    // Metres between the reads up the fall line that find the face above a point.
    private const float TalusStep = 8f;

    // The share of a boundary's knots where it rises onto the boundary above, so its tier pinches out there.
    private const float PinchShare = 0.25f;

    // The tier boundaries' mean heights, from FirstTier up, every tier `ledge_height` times 0.5 to 2.1 high.
    private const int FirstTier = -64;

    // Metres each side of a quad's middle that Fall reads the land's drop over, past a ledge's or a ravine's own slope.
    private const float FallReach = 96f;

    private readonly GeneratedWorld.Grid _grid;
    private readonly BiomeProfile.RockFaceTune _t;
    private readonly Vector2 _along;
    private readonly uint _seed;
    private readonly float[] _base;

    internal RockFace(GeneratedWorld.Grid grid, BiomeProfile.RockFaceTune t)
    {
        _grid = grid;
        _t = t;
        _along = grid.ParallelRidges?.Along ?? Vector2.Right;
        _seed = (uint)grid.Seed;
        // Enough tiers for 6 km of height from about -1 km, past any ground a profile lays.
        _base = new float[400];
        _base[0] = 0f;
        for (int n = 1; n < _base.Length; n++)
            _base[n] = _base[n - 1] + Height(FirstTier + n - 1);
        float zero = _base[-FirstTier];
        for (int n = 0; n < _base.Length; n++)
            _base[n] -= zero;
    }

    /// <summary>The profile's group.</summary>
    public BiomeProfile.RockFaceTune Tune => _t;

    /// <summary>Metres along the strike between the knots of <see cref="Bottom"/> and <see cref="BenchTop"/>.</summary>
    public float Span => _t.KnotMetres;

    /// <summary>A point's map in metres on the plane tilted 45 degrees that faces down <paramref name="fall"/>: x across
    /// the fall, y down the plane. From flat to upright it stretches no ground by more than a factor of 2. Every quad of
    /// a heading shares the one world map, so neighbouring pieces meet without a seam.</summary>
    public static Vector2 Map(Vector3 v, Vector2 fall) =>
        new((v.X * -fall.Y) + (v.Z * fall.X), ((v.X * fall.X) + (v.Z * fall.Y) - v.Y) * 0.70710677f);

    /// <summary>The face's outline field, 0 and above inside the outline, benches included. It is the grid's rock edge
    /// field plus a noise at most <see cref="BiomeProfile.RockFaceTune.Fray"/> either way. The noise fades out on a
    /// mesh triangle with no rock quad at its corners, so no rock draws away from the rock quads.</summary>
    public float Outer(float x, float z)
    {
        float edge = _grid.EdgeField(x, z, true), near = Math.Min(_grid.RockShare(x, z) * 4f, 1f);
        return near <= 0f ? edge : edge + (near * Math.Clamp(_t.Fray * (_grid.Noise(x, z, _t.FrayMetres, FrayChannel) - 0.5f) / 0.15f, -_t.Fray, _t.Fray));
    }

    /// <summary>Whether a rock quad lies within <paramref name="quads"/> quads of quad (<paramref name="qx"/>, <paramref name="qz"/>).</summary>
    public bool RockWithin(int qx, int qz, int quads)
    {
        for (int dz = -quads; dz <= quads; dz++)
        {
            for (int dx = -quads; dx <= quads; dx++)
            {
                if (_grid.GroundAt(qx + dx, qz + dz) == GeneratedWorld.Ground.Rock)
                    return true;
            }
        }
        return false;
    }

    /// <summary>Whether the outline may come within <paramref name="reach"/> metres of a world point. That needs a rock
    /// quad within the reach and one quad more, since the outline never leaves the quads round a rock quad.</summary>
    public bool RockWithin(float x, float z, float reach)
    {
        float m = GeneratedWorld.MeshMetres, x0 = _grid.Centre.X - _grid.HalfExtent, z0 = _grid.Centre.Y - _grid.HalfExtent;
        int a0 = (int)MathF.Floor((x - reach - x0) / m) - 1, a1 = (int)MathF.Floor((x + reach - x0) / m) + 1;
        int b0 = (int)MathF.Floor((z - reach - z0) / m) - 1, b1 = (int)MathF.Floor((z + reach - z0) / m) + 1;
        for (int b = b0; b <= b1; b++)
        {
            for (int a = a0; a <= a1; a++)
            {
                if (_grid.GroundAt(a, b) == GeneratedWorld.Ground.Rock)
                    return true;
            }
        }
        return false;
    }

    /// <summary>Whether quad (<paramref name="qx"/>, <paramref name="qz"/>) is cut finer: the outline crosses it, read on
    /// the finer cut's lattice. Elsewhere a quad keeps its two triangles.</summary>
    public bool Cuts(int qx, int qz)
    {
        if (!RockWithin(qx, qz, 1))
            return false;
        float m = GeneratedWorld.MeshMetres, x0 = _grid.Centre.X - _grid.HalfExtent + (qx * m), z0 = _grid.Centre.Y - _grid.HalfExtent + (qz * m);
        int n = Math.Max(1, (int)MathF.Round(m / _t.CutMetres));
        bool inside = false, outside = false;
        for (int b = 0; b <= n; b++)
        {
            for (int a = 0; a <= n; a++)
            {
                bool rock = Outer(x0 + (a * m / n), z0 + (b * m / n)) >= 0f;
                (inside, outside) = (inside || rock, outside || !rock);
            }
        }
        return inside && outside;
    }

    /// <summary>Whether a point of the ground is drawn as rock: inside the outline and above its tier's bench.</summary>
    public bool RockAt(float x, float z)
    {
        if (_grid.EdgeField(x, z, true) < -_t.Fray || Outer(x, z) < 0f)
            return false;
        float y = _grid.HeightAt(x, z), along = Along(x, z);
        return y >= BenchTop(Tier(along, y), along);
    }

    /// <summary>The tier a point of a face at height <paramref name="y"/> and <paramref name="along"/> lies in, between
    /// its <see cref="Bottom"/> and the next tier's.</summary>
    public int Tier(float along, float y)
    {
        int n = FirstTier + Math.Max(0, Array.BinarySearch(_base, y) is var b && b < 0 ? ~b - 1 : b);
        while (n > FirstTier && y < Bottom(n, along))
            n--;
        while (n < FirstTier + _base.Length - 2 && y >= Bottom(n + 1, along))
            n++;
        return n;
    }

    /// <summary>The height tier <paramref name="n"/>'s bottom stands at <paramref name="along"/> metres along the strike.</summary>
    /// <remarks>At each knot <see cref="Span"/> apart it is the tier's mean bottom, moved by a hash up to 0.45 of the tier
    /// below or its own. So neighbouring bands do not run parallel. On a <see cref="PinchShare"/> of the knots
    /// it rises onto the next bottom, so the tier pinches out there. Straight between knots, so a cut is a plane in a span.</remarks>
    public float Bottom(int n, float along)
    {
        float s = along / Span, i = MathF.Floor(s);
        float a = Knot(n, (int)i, 0), b = Knot(n, (int)i + 1, 0);
        return a + ((s - i) * (b - a));
    }

    /// <summary>The lowest tier that may reach above <paramref name="y"/> anywhere along the strike. It is five below the
    /// mean, since a bottom pinched onto the third above lies that far up.</summary>
    public int TierBelow(float y)
    {
        int b = Array.BinarySearch(_base, y);
        return FirstTier + Math.Max(0, (b < 0 ? ~b - 1 : b) - 5);
    }

    /// <summary>The highest tier whose bottom may stand at or below <paramref name="y"/> anywhere along the strike.</summary>
    public int TierAbove(float y)
    {
        int b = Array.BinarySearch(_base, y);
        return FirstTier + Math.Min(_base.Length - 2, (b < 0 ? ~b : b) + 1);
    }

    /// <summary>Metres along the strike.</summary>
    public float Along(float x, float z) => (x * _along.X) + (z * _along.Y);

    /// <summary>The heading the land round quad (<paramref name="qx"/>, <paramref name="qz"/>) falls to. It is the one of
    /// the strike's four headings the ground drops along most, read <see cref="FallReach"/> metres each side of the
    /// quad's middle. So it holds over a flank and turns only at a crest, a valley or a gap's corner.</summary>
    public Vector2 Fall(int qx, int qz)
    {
        float m = GeneratedWorld.MeshMetres;
        var c = new Vector2(_grid.Centre.X - _grid.HalfExtent + ((qx + 0.5f) * m), _grid.Centre.Y - _grid.HalfExtent + ((qz + 0.5f) * m));
        var across = _along.Orthogonal();
        float Rise(Vector2 d) => _grid.HeightAt(c.X + (d.X * FallReach), c.Y + (d.Y * FallReach)) - _grid.HeightAt(c.X - (d.X * FallReach), c.Y - (d.Y * FallReach));
        float s = Rise(_along), a = Rise(across);
        return MathF.Abs(a) >= MathF.Abs(s) ? (a > 0f ? -across : across) : (s > 0f ? -_along : _along);
    }

    /// <summary>The height tier <paramref name="n"/>'s bench reaches at <paramref name="along"/> metres along the strike.
    /// At each knot a <see cref="BiomeProfile.RockFaceTune.BenchKeep"/> share carries a bench, straight between knots.</summary>
    /// <remarks>A bench stands <see cref="BiomeProfile.RockFaceTune.BenchShare"/> of the tier's mean height over its bottom,
    /// give or take half. Where a knot has none the bench ends in a taper, so benches run for one span or several.</remarks>
    public float BenchTop(int n, float along)
    {
        float s = along / Span, i = MathF.Floor(s);
        float Bench(float k) => ForestCover.U(ForestCover.Hash(n, (int)k, _seed, 92)) < _t.BenchKeep
            ? Height(n) * _t.BenchShare * (0.5f + ForestCover.U(ForestCover.Hash(n, (int)k, _seed, 93)))
            : 0f;
        return Bottom(n, along) + Bench(i) + ((s - i) * (Bench(i + 1f) - Bench(i)));
    }

    /// <summary>Metres up the fall line to the nearest face, as a negative: 0 on a face, down to
    /// <see cref="BiomeProfile.RockFaceTune.TalusMetres"/> below it. It is less where no face stands within reach or the
    /// ground is near level. Read every 8 m and found between the reads, so it is continuous.</summary>
    public float Talus(float x, float z)
    {
        float none = -_t.TalusMetres - TalusStep;
        float last = Outer(x, z);
        if (last >= 0f)
            return 0f;
        var up = new Vector2(_grid.HeightAt(x + 4f, z) - _grid.HeightAt(x - 4f, z), _grid.HeightAt(x, z + 4f) - _grid.HeightAt(x, z - 4f)) / 8f;
        if (up.Length() < 0.02f)
            return none;
        up = up.Normalized();
        float floor = _grid.HeightAt(x, z);
        for (float d = TalusStep; d <= _t.TalusMetres; d += TalusStep)
        {
            float px = x + (up.X * d), pz = z + (up.Y * d);
            // Past a crest the walk would find a face on the far side, which stands over other ground.
            if (_grid.HeightAt(px, pz) <= floor)
                return none;
            float o = Outer(px, pz);
            if (o >= 0f)
                return -(d - (TalusStep * o / (o - last)));
            last = o;
        }
        return none;
    }

    /// <summary>How thick the talus lies at a point, 1 at a face's foot to 0 at its reach.</summary>
    public float TalusShare(float x, float z) => Math.Clamp(1f + (Talus(x, z) / _t.TalusMetres), 0f, 1f);

    // Tier n's mean height, hashed between 0.5 and 2.1 of `ledge_height`.
    private float Height(int n) => _t.LedgeHeight * (0.5f + (1.6f * ForestCover.U(ForestCover.Hash(n, 2, _seed, 95))));

    // Tier n's bottom at knot i. A pinched knot takes the next bottom's, three deep at most, so the bottoms keep their order.
    private float Knot(int n, int i, int depth)
    {
        int k = Math.Clamp(n - FirstTier, 1, _base.Length - 2);
        if (depth < 3 && ForestCover.U(ForestCover.Hash(n, i, _seed, 96)) < PinchShare)
            return Knot(n + 1, i, depth + 1);
        float u = (2f * ForestCover.U(ForestCover.Hash(n, i, _seed, 94))) - 1f;
        return _base[k] + (0.45f * u * (u < 0f ? _base[k] - _base[k - 1] : _base[k + 1] - _base[k]));
    }
}
