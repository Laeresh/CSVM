using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.City;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// Where on a chapter world a career supply dump or its loose crate may stand (D31). No rail, road or water is painted
/// under it, and in the city it stands off the streets. The ground probe reads a chapter's painted rails, roads and
/// shallows as plain ground, so they are read by texture name (<see cref="Bare"/>). C5 paints its streets inside the block texture, so they are read off the Enhanced ground
/// layout's street centrelines (<see cref="CityTraffic.Streets"/>). Buildings, slopes and open water stay the ground
/// probe's (<see cref="GroundPlacer.Fits"/>). <see cref="CrateSpot"/> searches fixed bearings with no draw, so every
/// machine finds the same spot.
/// Module entry: docs/architecture/Session.md on src/Session/Career/ClearGround.cs.
/// </summary>
internal sealed class ClearGround
{
    /// <summary>TUNE. How far, in metres, a chapter dump may move to clear ground. C3's shoreline dumps find none within 100 m.</summary>
    internal const float DumpReach = 400f;

    /// <summary>TUNE. The ground a loose crate keeps clear round its middle, in metres.</summary>
    internal const float CrateReach = 3f;

    // Painted ground is read on a square lattice this fine across a footprint, finer than a rail's polygon is wide.
    private const float Step = 3f;

    private const float CellM = 64f;

    // Coplanar layers lie within this of each other (VegetationGround's rule).
    private const float CoplanarM = 0.5f;

    // The crate's further rings, this far apart, out to twice its offset.
    private const float CrateRingStep = 6f;
    private const int CrateBearings = 12;

    private readonly Dictionary<(int, int), List<(Vector3 A, Vector3 B, Vector3 C, bool Bare)>> _cells = new();
    private readonly IReadOnlyList<CityTraffic.Run> _streets;
    private readonly Dictionary<(int, int), bool> _blocked = new();

    private ClearGround(IReadOnlyList<CityTraffic.Run> streets) => _streets = streets;

    /// <summary>The painted ground of <paramref name="gamez"/>'s world, past what builds no collider (clouds, sky), and
    /// the city's <paramref name="streets"/>, empty off the city.</summary>
    internal static ClearGround Of(GameZ gamez, IReadOnlyList<CityTraffic.Run> streets)
    {
        var clear = new ClearGround(streets);
        VegetationGround.WalkWorld(gamez, "world1", (_, mesh, xf) =>
        {
            foreach (var poly in mesh.Polygons)
            {
                if (poly.MaterialIndex < 0 || poly.MaterialIndex >= gamez.Materials.Count || gamez.Materials[poly.MaterialIndex].TextureName is not { } tex)
                    continue;
                bool bare = Bare(tex);
                for (int i = 0; i + 2 < poly.VertexIndices.Count; i++)
                {
                    var (a, b, c) = VegetationGround.Positions(poly, i);
                    clear.Add(xf * mesh.Vertices[poly.VertexIndices[a]], xf * mesh.Vertices[poly.VertexIndices[b]], xf * mesh.Vertices[poly.VertexIndices[c]], bare);
                }
            }
        }, n => WorldParts.NoCollisionNode(gamez, n));
        return clear;
    }

    /// <summary>A ground of hand-laid triangles, for the unit tests.</summary>
    internal static ClearGround Of(IEnumerable<(Vector3 A, Vector3 B, Vector3 C, bool Bare)> triangles, IReadOnlyList<CityTraffic.Run> streets)
    {
        var clear = new ClearGround(streets);
        foreach (var (a, b, c, bare) in triangles)
            clear.Add(a, b, c, bare);
        return clear;
    }

    /// <summary>Whether a texture is a rail, a road or water by the install's naming. Rails are <c>gantry_tracks</c> and
    /// <c>rr_tracks</c>, roads <c>croad</c>, <c>oldroad</c>, <c>tarmac_road</c>, <c>bridgeroad</c> and the like. Water is
    /// what <see cref="SurfaceClass.Of"/> names, the rivers and the falls. A zeppelin's <c>broadmark</c> is no road.</summary>
    internal static bool Bare(string texture)
    {
        string t = texture.ToLowerInvariant();
        return t.Contains("track", StringComparison.Ordinal) || (t.Contains("road", StringComparison.Ordinal) && !t.Contains("broad", StringComparison.Ordinal))
            || t.Contains("river", StringComparison.Ordinal) || t.Contains("falls", StringComparison.Ordinal) || SurfaceClass.Of(t) == "water";
    }

    /// <summary>D31: where a loose crate stands by a dump at <paramref name="dump"/>. First <see cref="SortieTunes.CrateOffset"/>
    /// out along <paramref name="along"/>, the dump's heading; then the other bearings at that offset, turning from it; then
    /// rings further out to twice the offset. A spot is clear by <paramref name="clear"/>, fits the placer's rules over
    /// <paramref name="ground"/> and stands apart from every <paramref name="placed"/> target. Null where none does.</summary>
    internal static Vector2? CrateSpot(Vector2 dump, Vector2 along, Func<float, float, bool> clear, IGroundProbe ground, IReadOnlyList<PlacedTarget> placed, CareerTunes tunes)
    {
        for (float r = tunes.Sortie.CrateOffset; r <= 2f * tunes.Sortie.CrateOffset; r += CrateRingStep)
        {
            for (int i = 0; i < CrateBearings; i++)
            {
                var at = dump + (along.Rotated(MathF.Tau * i / CrateBearings) * r);
                if (clear(at.X, at.Y) && placed.All(p => new Vector2(p.Position.X - at.X, p.Position.Z - at.Y).Length() >= GroundPlacer.Footprint(p.Prefab, tunes) + CrateReach)
                    && GroundPlacer.Fits(at.X, at.Y, CrateReach, ground, tunes) != null)
                    return at;
            }
        }
        return null;
    }

    /// <summary>Whether every point within <paramref name="reach"/> of (<paramref name="x"/>, <paramref name="z"/>) is
    /// clear. It needs painted ground with no bare texture among its topmost layers, and no street.</summary>
    internal bool Clear(float x, float z, float reach)
    {
        // The lattice is the world's, not the footprint's, so the far rings' overlapping footprints read each point once.
        bool any = false;
        for (int i = (int)MathF.Ceiling((x - reach) / Step); i * Step <= x + reach; i++)
        {
            for (int j = (int)MathF.Ceiling((z - reach) / Step); j * Step <= z + reach; j++)
            {
                float dx = (i * Step) - x, dz = (j * Step) - z;
                if ((dx * dx) + (dz * dz) > reach * reach)
                    continue;
                any = true;
                if (Blocked(i, j))
                    return false;
            }
        }
        return any || !Blocked((int)MathF.Round(x / Step), (int)MathF.Round(z / Step));
    }

    private static (int, int) Cell(float x, float z) => ((int)MathF.Floor(x / CellM), (int)MathF.Floor(z / CellM));

    private void Add(Vector3 a, Vector3 b, Vector3 c, bool bare)
    {
        var (x0, z0) = Cell(MathF.Min(a.X, MathF.Min(b.X, c.X)), MathF.Min(a.Z, MathF.Min(b.Z, c.Z)));
        var (x1, z1) = Cell(MathF.Max(a.X, MathF.Max(b.X, c.X)), MathF.Max(a.Z, MathF.Max(b.Z, c.Z)));
        for (int x = x0; x <= x1; x++)
        {
            for (int z = z0; z <= z1; z++)
            {
                if (!_cells.TryGetValue((x, z), out var list))
                    _cells[(x, z)] = list = new();
                list.Add((a, b, c, bare));
            }
        }
    }

    private bool Blocked(int i, int j)
    {
        if (!_blocked.TryGetValue((i, j), out bool blocked))
            _blocked[(i, j)] = blocked = BareAt(i * Step, j * Step) || OnStreet(i * Step, j * Step);
        return blocked;
    }

    // Whether a bare texture lies among the topmost coplanar layers over the point, or no ground at all. A building's
    // roof tops its own band, and the ground probe refuses it.
    private bool BareAt(float x, float z)
    {
        if (!_cells.TryGetValue(Cell(x, z), out var list))
            return true;
        var p = new Vector3(x, 0f, z);
        var layers = list.Select(t => (Y: VegetationGround.HeightIn(t.A, t.B, t.C, p), t.Bare)).Where(l => l.Y != null).ToList();
        return layers.Count == 0 || (layers.Max(l => l.Y!.Value) is var top && layers.Any(l => l.Bare && l.Y >= top - CoplanarM));
    }

    private bool OnStreet(float x, float z)
    {
        foreach (var s in _streets)
        {
            var d = new Vector2(x, z) - s.Start;
            float along = d.Dot(s.Dir);
            if (along >= 0f && along <= s.Length && MathF.Abs(d.Dot(s.Normal)) <= s.HalfM)
                return true;
        }
        return false;
    }
}
