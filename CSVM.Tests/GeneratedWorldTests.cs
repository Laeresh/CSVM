using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Vegetation;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The generated world's swap (<see cref="GeneratedWorld"/>) on a hand-built world. The
/// ground leaves the partition, markers stay, and chunks fill a 16 km grid. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedWorldTests
{
    // Square metres under which a cut piece is a sliver along a cut line, whose middle rounding may put a hair past its outline.
    private const float SliverArea = 0.01f;

    // Islands seed 1, built once for the edge overlay tests.
    private static readonly Lazy<GameZ> IslandSeedOne = new(() => IslandWorld(TileSolverTests.Islands, 1));

    /// <summary>The Plains: breaks and mesas on seed 1, and a butte on seed 3. Breaks earth lies on walls and cliffs, and on the
    /// sides a descent is graded into.
    /// Every top is level. Seed 2 lays none and draws no breaks earth. No ground is steeper than 0.7, off a rail's cutting, or under the beach top.</summary>
    [Fact]
    public void APlainsWorldCutsBreaksOnSomeSeedsAndRaisesAButteOnOthers()
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        foreach (var (seed, breaks, butte) in new[] { (1, true, false), (2, false, false), (3, false, true) })
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            Assert.Equal((breaks, butte, breaks), (g.BreaksDepth > 0f, g.Butte != null, g.Mesas.Count > 0));
            int rock = 0;
            for (int qz = 0; qz < g.Quads; qz++)
            {
                for (int qx = 0; qx < g.Quads; qx++)
                {
                    float x = g.Centre.X - g.HalfExtent + ((qx + 0.5f) * GeneratedWorld.MeshMetres), z = g.Centre.Y - g.HalfExtent + ((qz + 0.5f) * GeneratedWorld.MeshMetres);
                    bool isRock = g.GroundAt(qx, qz) == GeneratedWorld.Ground.Rock;
                    rock += isRock ? 1 : 0;
                    bool cut = g.Descents.Any(d => d.Reach.HasPoint(new Vector2(x, z))) || new[] { -32f, 32f }.Any(dx => new[] { -32f, 32f }.Any(dz => g.BreaksAt(x + dx, z + dz) > 0f));
                    Assert.False(isRock && !cut && (g.Butte is not { } b || new Vector2(x - b.X, z - b.Z).Length() > b.Foot) && g.Mesas.All(m => new Vector2(x - m.X, z - m.Z).Length() > m.Foot), $"seed {seed}: breaks earth off the breaks, the butte and the mesas at {x},{z}");
                }
            }
            Assert.True(breaks || butte ? rock > 0 : rock == 0, $"seed {seed}: {rock} breaks-earth quads");
            for (int j = 1; j < g.Samples - 1; j++)
            {
                for (int i = 1; i < g.Samples - 1; i++)
                {
                    Assert.True(g.At(i, j) > g.Profile.BeachTop, $"seed {seed}: ground {g.At(i, j)} m at sample {i},{j}");
                    float gx = (g.At(i + 1, j) - g.At(i - 1, j)) / (2f * g.Spacing), gz = (g.At(i, j + 1) - g.At(i, j - 1)) / (2f * g.Spacing);
                    float x = g.Centre.X - g.HalfExtent + (i * g.Spacing), z = g.Centre.Y - g.HalfExtent + (j * g.Spacing);
                    Assert.True(MathF.Sqrt((gx * gx) + (gz * gz)) <= 0.7f || g.Lines?.Rail?.Near(x, z, g.Spacing) == true, $"seed {seed}: slope past 0.7 at sample {i},{j}");
                }
            }
            foreach (var top in g.Butte is { } bt ? g.Mesas.Append(bt) : g.Mesas)
            {
                float middle = g.HeightAt(top.X, top.Z);
                Assert.InRange(g.HeightAt(top.X + (0.5f * top.Radius), top.Z) - middle, -3f, 3f);
            }
        }
    }

    /// <summary>Corn is a field ground any profile can grow. The Plains' profile with a corn ground and a corn share, and no
    /// other edit, lays corn fields under the corn's picture. The stock Plains lays none.</summary>
    [Fact]
    public void APlainsProfileGrowsCornByAProfileEditAlone()
    {
        string path = Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains_profile.json");
        string json = File.ReadAllText(path).Replace("\"corn_share\": 0,", "\"corn_share\": 0.3,")
            .Replace("\"stubble\": { \"texture\": \"field_stubble\" },", "\"stubble\": { \"texture\": \"field_stubble\" }, \"corn\": { \"texture\": \"field_corn\", \"cover\": \"crop\", \"cover_height\": 2.2 },");
        var profile = BiomeProfile.Parse(json);
        Assert.Equal(0.3, profile.Fields.CornShare);
        Assert.Contains(GeneratedWorld.CoverPicks(profile), p => p.Texture == "field_corn.tif" && p.Grows == GroundCover.Cover.Crop);
        string tiles = File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json"));
        int Corn(BiomeProfile p)
        {
            var gz = HandBuiltWorld(out _, out _, out _);
            GeneratedWorld.Apply(gz, 2, SeamTiles.Parse(tiles, p));
            int corn = gz.Materials.FindIndex(m => m.TextureName == "field_corn.tif");
            return corn < 0 ? 0 : gz.Meshes.Sum(m => m.Polygons.Count(q => q.MaterialIndex == corn));
        }
        Assert.True(Corn(profile) > 100, "the edited Plains lays corn");
        Assert.Equal(0, Corn(BiomeProfile.Named("plains")!));
    }

    /// <summary>The Plains' survey grid: lines a quarter-quarter mile apart on quad edges, every fourth a section line. So fields
    /// are 6 or 7 quads and the mile holds on average. Fields cover most of the map at the profile's kind shares, keep off
    /// pads, and a turned field's quads swap u and v. Tracks run only on section and half-mile lines (and farm lanes) and off pads. The
    /// desert lays no grid.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void APlainsWorldLaysASurveyGridOfSnappedFieldsAndTracks()
    {
        Assert.False(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.Fielded);
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        var gz = HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 2, plains);
        var g = gz.Generated()!;
        var f = g.Profile.Fields;
        Assert.True(g.Fielded && !g.Drought);
        foreach (var lines in new[] { g.SurveyX, g.SurveyZ })
        {
            float metres = f.SectionMetres / f.Split;
            Assert.Equal(2, lines[0].Level);
            for (int k = 1; k < lines.Count; k++)
            {
                Assert.InRange(lines[k].Edge - lines[k - 1].Edge, 6, 7);
                Assert.InRange(((lines[k].Edge - lines[0].Edge) * GeneratedWorld.MeshMetres) - (k * metres), -GeneratedWorld.MeshMetres, GeneratedWorld.MeshMetres);
                Assert.Equal(k % f.Split == 0, lines[k].Level == 2);
            }
        }

        int border = (int)MathF.Round(g.BorderMetres / GeneratedWorld.MeshMetres), inner = 0, fields = 0, wheat = 0;
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        for (int qz = 0; qz < g.Quads; qz++)
        {
            for (int qx = 0; qx < g.Quads; qx++)
            {
                var field = g.FieldAt(qx, qz);
                bool inside = qx >= border && qz >= border && qx < g.Quads - border && qz < g.Quads - border;
                inner += inside ? 1 : 0;
                fields += field != GeneratedWorld.Field.None ? 1 : 0;
                wheat += field is GeneratedWorld.Field.WheatRipe or GeneratedWorld.Field.WheatYoung ? 1 : 0;
                Assert.True(inside || field == GeneratedWorld.Field.None);
                bool pad = g.PadAt(x0 + ((qx + 0.5f) * GeneratedWorld.MeshMetres), z0 + ((qz + 0.5f) * GeneratedWorld.MeshMetres));
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    Assert.False(pad && (field != GeneratedWorld.Field.None || g.TrackAt(qx, qz, dx, dz)), $"a field or track on a pad at quad {qx},{qz}");
                    int edge = dx != 0 ? qx + Math.Max(dx, 0) : qz + Math.Max(dz, 0);
                    // A farm lane runs between two of its yard's quads.
                    Assert.True(!g.TrackAt(qx, qz, dx, dz) || (g.YardAt(qx, qz) && g.YardAt(qx + dx, qz + dz)) || (dx != 0 ? g.SurveyX : g.SurveyZ).Any(l => l.Edge == edge && l.Level > 0), $"a track off the section and half-mile lines at quad {qx},{qz}");
                }
            }
        }
        Assert.Contains(g.Pads, p => p.Size != GeneratedWorld.PadSize.Large);
        Assert.InRange((float)fields / inner, 0.65f, 0.9f);
        Assert.InRange((float)wheat / fields, f.WheatShare - 0.05, f.WheatShare + 0.05);

        // Along a field quad's first side (x0, z0) to (x0, z1) u holds and v runs a quarter repeat, or the other way when turned.
        var materials = new[] { "field_wheat_ripe", "field_wheat_young", "field_fallow", "field_stubble" }
            .Select(n => gz.Materials.FindIndex(m => m.TextureName == n + ".tif")).ToHashSet();
        int turned = 0, plain = 0;
        foreach (var mesh in gz.Meshes)
        {
            // Whole quads only: one cut by a yard's gravel spill starts elsewhere.
            foreach (var p in mesh.Polygons.Where(p => materials.Contains(p.MaterialIndex) && p.VertexIndices.Count == 4
                && mesh.Vertices[p.VertexIndices[1]] - mesh.Vertices[p.VertexIndices[0]] is { X: 0f, Z: GeneratedWorld.MeshMetres }))
            {
                var a = mesh.Vertices[p.VertexIndices[0]];
                bool turn = g.TurnedAt((int)MathF.Floor((a.X - x0) / GeneratedWorld.MeshMetres), (int)MathF.Floor((a.Z - z0) / GeneratedWorld.MeshMetres));
                var step = (p.UvCoords![1] - p.UvCoords[0]).Abs();
                Assert.Equal(turn ? new Vector2(0.25f, 0f) : new Vector2(0f, 0.25f), step.Snapped(new Vector2(1e-3f, 1e-3f)));
                (turned, plain) = turn ? (turned + 1, plain) : (turned, plain + 1);
            }
        }
        Assert.True(turned > 0 && plain > 0, $"{turned} turned and {plain} plain field polygons");
    }

    /// <summary>The gravel's edge overlay lies only on ground beside the gravel, fading across each piece.
    /// A piece read at one row of the strip draws its colours as stripes.</summary>
    [Fact]
    public void TheGravelEdgeOverlayFadesAcrossItsPieces() => GravelEdgeFades(1);

    /// <summary><see cref="TheGravelEdgeOverlayFadesAcrossItsPieces"/> on seeds 1 to 5. Release tier: a world build costs
    /// about 1.5 s, and every seed asserts the same rule on its own yards.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheGravelEdgeOverlayFadesAcrossItsPiecesOverManySeeds() => GravelEdgeFades(1, 2, 3, 4, 5);

    /// <summary>An island's edge overlays keep their patches round where they draw. Seed 1 stretched 1.5 million square
    /// metres past 8 times the overlay's own rate with u on one fixed diagonal. With u along the diagonal nearer the edge it
    /// stretches about 11 thousand.</summary>
    [Fact]
    public void AnIslandsEdgeOverlaysAreNotStretchedAlongTheirEdges()
    {
        var gz = IslandSeedOne.Value;
        var edges = gz.Materials.Select((m, k) => (m, k)).Where(p => p.m.TextureName?.EndsWith("_edge.tif") == true).Select(p => p.k).ToHashSet();
        float stretched = 0f;
        int drawn = 0;
        foreach (var mesh in gz.Meshes)
        {
            foreach (var p in mesh.Polygons)
            {
                foreach (var pass in p.OverlayPasses?.Where(o => edges.Contains(o.MaterialIndex)) ?? Enumerable.Empty<GameZPolygonPass>())
                {
                    for (int k = 1; k + 1 < p.VertexIndices.Count; k++)
                    {
                        var w = new[] { 0, k, k + 1 }.Select(i => mesh.Vertices[p.VertexIndices[i]]).ToArray();
                        var uv = new[] { 0, k, k + 1 }.Select(i => pass.UvCoords![i]).ToArray();
                        float ax = w[1].X - w[0].X, az = w[1].Z - w[0].Z, bx = w[2].X - w[0].X, bz = w[2].Z - w[0].Z, det = (ax * bz) - (az * bx);
                        // Partly drawn triangles only: a wholly opaque or wholly clear one shows no stretch.
                        if (uv.All(q => q.Y <= 0.02f) || uv.All(q => q.Y >= 0.98f) || MathF.Abs(det) < 1e-3f)
                        {
                            continue;
                        }
                        drawn++;
                        stretched += EdgeStretch(w, uv) > 8f && MathF.Abs(det) > 100f ? MathF.Abs(det) / 2f : 0f;
                    }
                }
            }
        }
        Assert.True(drawn > 10000, $"{drawn} partly drawn edge overlay triangles");
        Assert.True(stretched < 50000f, $"{stretched:F0} square metres of edge overlay stretched past 8 times");
    }

    /// <summary>No island edge overlay lies wholly opaque over a piece, where it would draw one row of its picture as
    /// stripes. Rock takes a blended beach inside its field, and beach the land under the beach top, so none should.</summary>
    [Fact]
    public void AnIslandsEdgeOverlaysDrawNoSingleRowOverAPiece()
    {
        var gz = IslandSeedOne.Value;
        var edges = gz.Materials.Select((m, k) => (m, k)).Where(p => p.m.TextureName?.EndsWith("_edge.tif") == true).Select(p => p.k).ToHashSet();
        float opaque = 0f;
        foreach (var mesh in gz.Meshes)
        {
            foreach (var p in mesh.Polygons.Where(p => p.OverlayPasses?.Any(o => edges.Contains(o.MaterialIndex) && o.UvCoords!.All(q => q.Y >= 0.999f)) == true))
            {
                for (int k = 1; k + 1 < p.VertexIndices.Count; k++)
                {
                    Vector3 a = mesh.Vertices[p.VertexIndices[0]];
                    opaque += (mesh.Vertices[p.VertexIndices[k]] - a).Cross(mesh.Vertices[p.VertexIndices[k + 1]] - a).Length() / 2f;
                }
            }
        }
        // Slivers where the cut's field and the fade's contour part by rounding sum to a few square metres.
        Assert.True(opaque < 50f, $"{opaque:F0} square metres of edge overlay drawn at one row");
    }

    /// <summary>Island ground steeper than 45 degrees keeps its picture within 2.5 times as long one way as the other, but for
    /// under 60,000 square metres. The tilted map holds a plane quad to about 2; a bent quad's triangles reach past it.
    /// Top-down past 45 degrees has no bound, and draws streaks down a cliff.</summary>
    [Fact]
    public void AnIslandsSteepGroundKeepsItsTextureScaleWithinBounds() => SteepStretchWithin(IslandSeedOne.Value, "islands");

    /// <summary><see cref="AnIslandsSteepGroundKeepsItsTextureScaleWithinBounds"/> on the desert's seed 1, whose mesa faces
    /// are the steepest ground. Release tier: a desert world build costs about 1.5 s.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void ADesertsSteepGroundKeepsItsTextureScaleWithinBounds()
    {
        var desert = HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(desert, 1, TileSolverTests.Desert);
        SteepStretchWithin(desert, "desert");
    }

    /// <summary>Appalachia seed 1's steep ground within 120 m of a portal's face keeps its picture within 2.5 times as long one way
    /// as the other. The cutting's walls stand steep in quads whose corners lie gentle, and mapped top-down they smear down the slope.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void APortalsSteepGroundKeepsItsTextureScale()
    {
        var gz = HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 1, SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), ParallelRidgesTests.Profile));
        var faces = gz.Generated()!.Lines!.Rail!.Faces;
        Assert.NotEmpty(faces);
        var (steep, stretched) = SteepStretched(gz, 2f, v => faces.Any(f => f.At.DistanceTo(new Vector2(v.X, v.Z)) < 120f));
        Assert.True(steep > 50, $"{steep} steep ground triangles by the faces");
        Assert.True(stretched < 500f, $"{stretched:F0} square metres of steep ground by a face stretched past 2.5 times");
    }

    /// <summary>A plateau with no contour in reach takes no rock or jungle overlay. The noise's clamp holds plateaus under 0,
    /// and read over the field's slope their rims drew the overlay as pale blades.</summary>
    [Fact]
    public void APlateauWithNoEdgeInReachTakesNoOverlay()
    {
        var gz = IslandSeedOne.Value;
        var g = gz.Generated()!;
        float q = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        // Reach: the fade, plus a triangle's diagonal on each side, as a cut piece's corner lies within one of the contour.
        float reach = TileSolverTests.Islands.Profile!.GroundEdges.Fade + (3f * q);
        // Whether any lattice corner within reach of a point lies on the overlay's side of its field.
        bool InReach(float x, float z, bool rock)
        {
            for (float dz = -reach; dz <= reach; dz += q)
            {
                for (float dx = -reach; dx <= reach; dx += q)
                {
                    if (g.EdgeField(x0 + (MathF.Round((x + dx - x0) / q) * q), z0 + (MathF.Round((z + dz - z0) / q) * q), rock) >= 0f)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        int overlaid = 0;
        foreach (var (texture, rock) in new[] { ("island_rock_edge.tif", true), ("island_jungle_edge.tif", false) })
        {
            int material = gz.Materials.FindIndex(m => m.TextureName == texture);
            foreach (var mesh in gz.Meshes)
            {
                foreach (var p in mesh.Polygons.Where(p => p.OverlayPasses?.Any(o => o.MaterialIndex == material) == true))
                {
                    overlaid++;
                    var c = p.VertexIndices.Aggregate(Vector3.Zero, (a, i) => a + mesh.Vertices[i]) / p.VertexIndices.Count;
                    Assert.True(InReach(c.X, c.Z, rock), $"{texture} on a plateau at {c.X:F0},{c.Z:F0}");
                }
            }
        }
        // The plateaus exist: corners with no contour in reach that the field over its slope put inside the fade.
        int plateau = 0;
        for (float z = z0 + q; z < z0 + (2f * g.HalfExtent) - q; z += 2f * q)
        {
            for (float x = x0 + q; x < x0 + (2f * g.HalfExtent) - q; x += 2f * q)
            {
                foreach (bool rock in new[] { true, false })
                {
                    float f = g.EdgeField(x, z, rock), gx = g.EdgeField(x + q, z, rock) - g.EdgeField(x - q, z, rock), gz2 = g.EdgeField(x, z + q, rock) - g.EdgeField(x, z - q, rock);
                    float slope = MathF.Sqrt((gx * gx) + (gz2 * gz2)) / (2f * q);
                    plateau += f < 0f && slope > 0f && f / slope > -TileSolverTests.Islands.Profile!.GroundEdges.Fade && !InReach(x, z, rock) ? 1 : 0;
                }
            }
        }
        Assert.True(overlaid > 1000 && plateau > 100, $"{overlaid} rock and jungle overlays, {plateau} plateau corners");
    }

    /// <summary>A lot's mesh draws its run-in field, or its scour, just where the grid runs it in.</summary>
    [Fact]
    public void ALotsRunInMeshFollowsItsField() => RunInMeshFollows(1);

    /// <summary><see cref="ALotsRunInMeshFollowsItsField"/> on seeds 1 to 8. Release tier: a world build costs about 1.5 s,
    /// and seed 1 alone draws run-in fields and scour.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void ALotsRunInMeshFollowsItsFieldOverManySeeds() => RunInMeshFollows(Enumerable.Range(1, 8).ToArray());

    /// <summary>The cover keeps off the painted tracks out to their edge, their junctions' rounded corners and the yards' gravel, and
    /// grows right beside a track.</summary>
    [Fact]
    public void TheCoverKeepsOffTracksAndYards()
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        var g = GeneratedWorld.Solve(plains, 2)!;
        var bare = new VegetationGround.Overlays(g.Bare(VegetationGround.OverlayReachM, 0.6f));
        const float Q = GeneratedWorld.MeshMetres;
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        Vector3 Ground(float x, float z) => new(x, g.HeightAt(x, z), z);
        int sides = 0, yards = 0, junctions = 0;
        for (int qz = 0; qz < g.Quads; qz++)
        {
            for (int qx = 0; qx < g.Quads; qx++)
            {
                float lx = x0 + (qx * Q), lz = z0 + (qz * Q);
                if (g.YardAt(qx, qz))
                {
                    // A yard's gravel, inside its outline; a town lot's prairie off it may grow.
                    if (g.GravelAt(qx, qz) && g.YardField(lx + (0.5f * Q), lz + (0.5f * Q)) > 1f)
                    {
                        yards++;
                        Assert.True(bare.Covers(Ground(lx + (0.5f * Q), lz + (0.5f * Q))), $"cover in the yard at quad {qx},{qz}");
                    }
                    continue;
                }
                if (g.TrackAt(qx, qz, 1, 0) && !g.TrackAt(qx, qz, -1, 0))
                {
                    // Middle of the side, so no other track is near; the paint is opaque to 3.2 m and gone by 3.8 m.
                    sides++;
                    float ex = lx + Q, mz = lz + (0.5f * Q);
                    foreach (float off in new[] { 0f, 1.5f, 3.2f })
                        Assert.True(bare.Covers(Ground(ex - off, mz)), $"cover on the track {off} m off its line at quad {qx},{qz}");
                    Assert.False(bare.Covers(Ground(ex - 4f, mz)), $"no cover beside the track at quad {qx},{qz}");
                }
                if (g.TrackAt(qx, qz, 1, 0) && g.TrackAt(qx, qz, 0, 1))
                {
                    junctions++;
                    Assert.True(bare.Covers(Ground(lx + Q - 3.6f, lz + Q - 3.6f)), $"cover in the junction's corner at quad {qx},{qz}");
                }
            }
        }
        Assert.True(sides > 100 && yards > 30 && junctions > 30, $"{sides} sides, {yards} yards, {junctions} junctions");
    }

    /// <summary>The stage spec reads a biome a profile names, landlocked or with a coast its profile offers, with or without
    /// a seed, and nothing else. A refused biome's warning lists the known ones.</summary>
    [Fact]
    public void TheSpecNamesAKnownBiomeAndItsSeed()
    {
        Assert.Contains("desert", BiomeProfile.Known);
        Assert.Equal(new GeneratedStage("desert", 42, false), GeneratedWorld.Parse("desert,42"));
        Assert.Equal(new GeneratedStage("desert", 1, false), GeneratedWorld.Parse("Desert"));
        Assert.Equal(new GeneratedStage("desert", 7, true), GeneratedWorld.Parse("desert-coast,7"));
        Assert.Equal(new GeneratedStage("desert", 1, true), GeneratedWorld.Parse("Desert-Coast"));
        Assert.Null(GeneratedWorld.Parse("tundra,3"));
        Assert.Null(GeneratedWorld.Parse("desert,x"));
        var refused = Spec.SessionSpec.Parse(new[] { "--stage=generated:tundra,3" });
        Assert.Null(refused.World.GeneratedSeed);
        Assert.Contains(refused.Warnings, n => n.Message.Contains("tundra") && n.Message.Contains($"({string.Join(", ", BiomeProfile.Known)})"));

        // A biome whose profile offers no coast lays its plain stage alone, and may lay no harbour.
        string json = System.IO.File.ReadAllText(System.IO.Path.Combine(BiomeProfile.Folder, "desert_profile.json"));
        var inland = BiomeProfile.Parse(json.Replace("\"layouts\": [\"landlocked\", \"coast\"]", "\"layouts\": [\"landlocked\"]").Replace("\"harbour_share\": 0.5", "\"harbour_share\": 0")) with { Biome = "dunes" };
        BiomeProfile? Named(string biome) => biome.Equals("dunes", StringComparison.OrdinalIgnoreCase) ? inland : null;
        Assert.Equal(new GeneratedStage("dunes", 3, false), GeneratedWorld.Parse("dunes,3", Named));
        Assert.Null(GeneratedWorld.Parse("dunes-coast,3", Named));
        Assert.Null(GeneratedWorld.Parse("desert,3", Named));

        // The islands lay an archipelago and offer no coast.
        Assert.Equal(new GeneratedStage("islands", 5, false), GeneratedWorld.Parse("islands,5"));
        Assert.Null(GeneratedWorld.Parse("islands-coast,5"));
        Assert.Equal(BiomeProfile.Archipelago, GeneratedWorld.LayoutOf(BiomeProfile.Named("islands")!, false));
        Assert.Equal(BiomeProfile.Landlocked, GeneratedWorld.LayoutOf(BiomeProfile.Named("desert")!, false));
    }

    /// <summary>A coastal world's sea polygons are C2's sea material, flat at y = 0, at the repeat and tint C2's own
    /// sea polygons draw. The -z strip is all sea, and the land past the coast cells has none.</summary>
    [Fact]
    public void ACoastalWorldDrawsItsSeaAsTheChaptersSea()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        gz.Materials.Add(new GameZMaterial { TextureName = "water1.tif" });
        int water = gz.Materials.Count - 1;
        var sea = new GameZMesh();
        sea.Vertices.Add(new Vector3(0f, 0f, 0f));
        sea.Vertices.Add(new Vector3(300f, 0f, 400f));
        var tint = new Color(0.5f, 0.6f, 0.7f);
        var poly = new GameZPolygon { MaterialIndex = water, UvCoords = new List<Vector2> { Vector2.Zero, new(1f, 0f) }, VertexColors = new List<Color> { tint, tint } };
        poly.VertexIndices.AddRange(new[] { 0, 1 });
        sea.Polygons.Add(poly);
        gz.Meshes.Add(sea);

        GeneratedWorld.Apply(gz, 2, TileSolverTests.Desert, null, coast: true);
        var grid = gz.Generated()!;
        Assert.True(grid.WaterQuads > 0);
        int quads = 0;
        foreach (var idx in world.PartitionNodes!.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons.Where(p => p.MaterialIndex == water))
            {
                quads++;
                Assert.Null(p.OverlayPasses);
                var (a, b) = (mesh.Vertices[p.VertexIndices[0]], mesh.Vertices[p.VertexIndices[1]]);
                Assert.All(p.VertexIndices, v => Assert.Equal(0f, mesh.Vertices[v].Y));
                Assert.Equal(500f, a.DistanceTo(b) / (p.UvCoords![1] - p.UvCoords[0]).Length(), 0.01);
                Assert.All(p.VertexColors!, c => Assert.Equal(tint, c));
            }
        }
        // Every sea quad, and the shore quads dipping under the sea.
        Assert.True(quads > grid.WaterQuads, $"{quads} sea polygons for {grid.WaterQuads} sea quads");

        float z0 = GeneratedWorld.Centre.Y - grid.HalfExtent, open = GeneratedWorld.BorderCells(grid.Profile) * GeneratedWorld.ChunkMetres;
        float land = (GeneratedWorld.BorderCells(grid.Profile) + grid.Profile.Sea.CoastCells) * GeneratedWorld.ChunkMetres;
        for (float x = GeneratedWorld.Centre.X - grid.HalfExtent + 32f; x < GeneratedWorld.Centre.X + grid.HalfExtent; x += 64f)
        {
            for (float z = z0 + 32f; z < z0 + (2f * grid.HalfExtent); z += 64f)
            {
                if (z < z0 + open)
                    Assert.True(grid.WaterAt(x, z) && grid.HeightAt(x, z) < 0f, $"no open sea at ({x}, {z})");
                else if (z > z0 + land)
                    Assert.False(grid.WaterAt(x, z), $"sea past the coast at ({x}, {z})");
            }
        }
    }

    /// <summary>A coastal world's land stops at the waterline: no land corner lies under the sea, and the shore's cut
    /// corners lie on y = 0. With the chapter's surf ring material, a ring runs along the shore flat at y = 0 over the
    /// sheet. Its U is at most 1 at the seaward edge and below 0 under the land.</summary>
    [Fact]
    public void ACoastalWorldsLandStopsAtTheWaterlineUnderItsSurf()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        var sea = new GameZMesh();
        sea.Vertices.Add(new Vector3(0f, 0f, 0f));
        sea.Vertices.Add(new Vector3(300f, 0f, 400f));
        foreach (var name in new[] { "water1.tif", "srf0001.tif" })
        {
            gz.Materials.Add(new GameZMaterial { TextureName = name });
            var poly = new GameZPolygon { MaterialIndex = gz.Materials.Count - 1, UvCoords = new List<Vector2> { Vector2.Zero, new(1f, 0f) } };
            poly.VertexIndices.AddRange(new[] { 0, 1 });
            sea.Polygons.Add(poly);
        }
        gz.Meshes.Add(sea);
        int water = gz.Materials.Count - 2, surf = gz.Materials.Count - 1;

        GeneratedWorld.Apply(gz, 2, TileSolverTests.Desert, null, coast: true);
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 2, null, true)!;
        int cut = 0, rings = 0, underLand = 0;
        float worst = 0f;
        foreach (var idx in world.PartitionNodes!.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons.Where(p => p.MaterialIndex != water))
            {
                var corners = p.VertexIndices.Select(v => mesh.Vertices[v]).ToList();
                if (p.MaterialIndex != surf)
                {
                    Assert.All(corners, v => Assert.True(v.Y >= 0f, $"land under the sea at {v}"));
                    cut += corners.Count(v => v.Y == 0f);
                    continue;
                }
                rings++;
                Assert.Equal(1, p.Priority);
                Assert.All(corners, v => Assert.Equal(0f, v.Y));
                Assert.All(p.UvCoords!, uv => Assert.True(uv.X <= 1.0001f, $"a ring corner past its seaward edge, u {uv.X}"));
                underLand += p.UvCoords!.Count(uv => uv.X < 0f);
                // The ring's distance across each of its triangles follows the waterline, as across a cove's mouth.
                for (int k = 1; k + 1 < corners.Count; k++)
                {
                    var middle = (corners[0] + corners[k] + corners[k + 1]) / 3f;
                    float drawn = (p.UvCoords![0].X + p.UvCoords[k].X + p.UvCoords[k + 1].X) / 3f * grid.Profile.Surf.RingMetres;
                    float exact = grid.ShoreDistance(middle.X, middle.Z);
                    if (exact > 0f)
                        worst = Math.Max(worst, Math.Abs(Math.Min(drawn, grid.Profile.Surf.RingMetres) - Math.Min(exact, grid.Profile.Surf.RingMetres)));
                }
            }
        }
        Assert.True(cut > 0 && rings > 0 && underLand > 0, $"{cut} cut land corners, {rings} ring polygons, {underLand} ring corners under land");
        Assert.True(worst < 6f, $"the ring's distance strays {worst:0.0} m from the waterline's");
    }

    /// <summary>On a coastal world sand and scrub reaching below the beach line are beach, so no ground under the sea
    /// grows plants. Every land quad dipping under it is beach or rock. A world without sea has no beach.</summary>
    [Fact]
    public void ACoastsLowSandIsBeach()
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 1, null, true)!;
        Assert.Equal(0, GeneratedWorld.Solve(TileSolverTests.Desert, 1)!.BeachQuads);
        Assert.True(grid.BeachQuads > 0);
        int stride = (int)(GeneratedWorld.MeshMetres / grid.Spacing), shore = 0;
        for (int qz = 0; qz < grid.Quads; qz++)
        {
            for (int qx = 0; qx < grid.Quads; qx++)
            {
                float low = new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Min(c => grid.At((qx + c.Item1) * stride, (qz + c.Item2) * stride));
                var ground = grid.GroundAt(qx, qz);
                if (ground is GeneratedWorld.Ground.Sand or GeneratedWorld.Ground.Scrub)
                    Assert.True(low >= grid.Profile.BeachTop, $"low {ground} at quad ({qx}, {qz}), {low:0.0} m");
                if (ground == GeneratedWorld.Ground.Beach)
                    Assert.True(low < grid.Profile.BeachTop);
                if (low < 0f && ground != GeneratedWorld.Ground.Water)
                {
                    shore++;
                    Assert.True(ground is GeneratedWorld.Ground.Beach or GeneratedWorld.Ground.Rock, $"{ground} under the sea at quad ({qx}, {qz})");
                    // A shore quad holds the waterline, so its corners read their distance to it, signed by side.
                    float x = GeneratedWorld.Centre.X - grid.HalfExtent + (qx * GeneratedWorld.MeshMetres), z = GeneratedWorld.Centre.Y - grid.HalfExtent + (qz * GeneratedWorld.MeshMetres);
                    Assert.True(grid.ShoreDistance(x, z) is var d && (grid.At(qx * stride, qz * stride) >= 0f ? d <= 0f : d > 0f) && MathF.Abs(d) < 2f * GeneratedWorld.MeshMetres);
                }
            }
        }
        Assert.True(shore > 0);
    }

    /// <summary>A box the channel check calls unreached reads no bed anywhere inside it. The check passes the boxes a
    /// bed crosses and skips most of the map.</summary>
    [Fact]
    public void BedReachesSkipsOnlyBoxesWithNoBed()
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 22)!;
        var rng = new Random(5);
        int reached = 0, skipped = 0, bedded = 0;
        for (int n = 0; n < 40000; n++)
        {
            float size = n % 3 == 0 ? 64f : n % 3 == 1 ? 8f : 300f;
            float x0 = GeneratedWorld.Centre.X - grid.HalfExtent - 100f + (float)(rng.NextDouble() * ((2f * grid.HalfExtent) + 200f));
            float z0 = GeneratedWorld.Centre.Y - grid.HalfExtent - 100f + (float)(rng.NextDouble() * ((2f * grid.HalfExtent) + 200f));
            float x1 = x0 + size, z1 = z0 + size;
            bool any = false;
            for (int k = 0; k <= 64 && !any; k++)
                any = grid.Bed(Mathf.Lerp(x0, x1, (k % 9) / 8f), Mathf.Lerp(z0, z1, (k / 9) / 8f)) > 0f;
            if (grid.BedReaches(x0, z0, x1, z1))
            {
                reached++;
                bedded += any ? 1 : 0;
            }
            else
            {
                Assert.False(any, $"a bed inside ({x0}, {z0})..({x1}, {z1}) the check skipped");
                skipped++;
            }
        }
        Assert.True(bedded > 100 && skipped > 2 * reached, $"reached {reached} ({bedded} with a bed read), skipped {skipped}");
    }

    /// <summary>Hill country covers part of each map and leaves the rest flat. A pinned airfield's paving stays level
    /// with hills near its box. The border's outer samples equal those a block in, so the repeats meet. No sand or
    /// scrub in hill country is steeper than the tool's rock rule.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void HillCountryIsHeldOverAPinAndFoldedAtTheBorder()
    {
        var tiles = TileSolverTests.Desert;
        int air = tiles.Tiles.Select(t => t.Name).ToList().IndexOf("airfield");
        bool hillsBesideAPin = false;
        for (int seed = 1; seed <= 6; seed++)
        {
            var grid = GeneratedWorld.Solve(tiles, seed, new[] { new TileSolver.Pin(air, seed % 4, 6, 6) })!;
            int stride = (int)(GeneratedWorld.MeshMetres / grid.Spacing), hilly = 0;
            float x0 = GeneratedWorld.Centre.X - grid.HalfExtent, z0 = GeneratedWorld.Centre.Y - grid.HalfExtent;
            var paved = new List<float>();
            for (int qz = 0; qz < grid.Quads; qz++)
            {
                for (int qx = 0; qx < grid.Quads; qx++)
                {
                    var corners = new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Select(c => grid.At((qx + c.Item1) * stride, (qz + c.Item2) * stride)).ToArray();
                    float mx = x0 + ((qx + 0.5f) * GeneratedWorld.MeshMetres), mz = z0 + ((qz + 0.5f) * GeneratedWorld.MeshMetres);
                    bool hill = grid.Hill(mx, mz) > 0f;
                    hilly += hill ? 1 : 0;
                    var ground = grid.GroundAt(qx, qz);
                    if (ground == GeneratedWorld.Ground.Paved)
                        paved.AddRange(corners);
                    if (hill && ground is GeneratedWorld.Ground.Sand or GeneratedWorld.Ground.Scrub)
                        Assert.True(corners.Max() - corners.Min() <= 0.7f * GeneratedWorld.MeshMetres, $"seed {seed}: steep {ground} at quad ({qx}, {qz})");
                }
            }
            Assert.InRange(hilly / (float)(grid.Quads * grid.Quads), 0.02f, 0.9f);
            Assert.NotEmpty(paved);
            Assert.True(paved.Max() - paved.Min() <= 0.5f, $"seed {seed}: the paving spans {paved.Max() - paved.Min():0.00} m");
            var box = grid.Pinned[0].Grow(300f);
            for (float x = box.Position.X; x <= box.End.X; x += 64f)
                for (float z = box.Position.Y; z <= box.End.Y; z += 64f)
                    hillsBesideAPin |= grid.Hill(x, z) > 50f;

            int fold = (int)(grid.BorderMetres / grid.Spacing), last = grid.Samples - 1;
            for (int k = 0; k < grid.Samples; k++)
            {
                Assert.Equal(grid.At(0, k), grid.At(fold, k), 3);
                Assert.Equal(grid.At(last, k), grid.At(last - fold, k), 3);
                Assert.Equal(grid.At(k, 0), grid.At(k, fold), 3);
                Assert.Equal(grid.At(k, last), grid.At(k, last - fold), 3);
            }
        }
        Assert.True(hillsBesideAPin);
    }

    /// <summary>Plateau channels lie on plateau tops only and leave the tile's ground under them. No quad a bed reaches has
    /// a tile corner near the basin, and none lies in a pinned box. The channel field reads alike on both sides of the
    /// border block, so its repeats meet.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void PlateauChannelsKeepToPlateauTopsOffPinsAndFoldAtTheBorder()
    {
        var tiles = TileSolverTests.Desert;
        int air = tiles.Tiles.Select(t => t.Name).ToList().IndexOf("airfield"), per = tiles.Samples - 1, stride = per / tiles.Quads;
        int beds = 0, bordered = 0;
        for (int seed = 1; seed <= 6; seed++)
        {
            var grid = GeneratedWorld.Solve(tiles, seed, new[] { new TileSolver.Pin(air, seed % 4, 6, 6) })!;
            float x0 = GeneratedWorld.Centre.X - grid.HalfExtent, z0 = GeneratedWorld.Centre.Y - grid.HalfExtent;
            int here = 0;
            for (int qz = 0; qz < grid.Quads; qz++)
            {
                for (int qx = 0; qx < grid.Quads; qx++)
                {
                    var middle = new Vector2(x0 + ((qx + 0.5f) * GeneratedWorld.MeshMetres), z0 + ((qz + 0.5f) * GeneratedWorld.MeshMetres));
                    if (grid.Bed(middle.X, middle.Y) <= 0f)
                        continue;
                    here++;
                    var (tile, rot, dx, dz) = grid.Placements[(qz / tiles.Quads * GeneratedWorld.ChunksPerSide) + (qx / tiles.Quads)];
                    int a = (dx * tiles.Quads) + (qx % tiles.Quads), b = (dz * tiles.Quads) + (qz % tiles.Quads);
                    float low = new[] { (0, 0), (1, 0), (0, 1), (1, 1) }.Min(c => tiles.HeightOf(tile, rot, (a + c.Item1) * stride, (b + c.Item2) * stride));
                    Assert.True(low > 180f, $"seed {seed}: a bed at quad ({qx}, {qz}) reaches down to {low:0} m");
                    Assert.Equal((GeneratedWorld.Ground)tiles.GroundOf(tile, rot, a, b), grid.GroundAt(qx, qz));
                    Assert.DoesNotContain(grid.Pinned, box => box.HasPoint(middle));
                }
            }
            beds += here;

            // Mirrored about the border block's middle, a point reads the same channel weight as its twin.
            for (float s = 0f; s <= grid.BorderMetres; s += 16f)
            {
                for (float t = 8f; t < 2f * grid.HalfExtent; t += 96f)
                {
                    float w = grid.Channel(x0 + s, z0 + t);
                    Assert.Equal(w, grid.Channel(x0 + grid.BorderMetres - s, z0 + t));
                    Assert.Equal(grid.Channel(x0 + t, z0 + s), grid.Channel(x0 + t, z0 + grid.BorderMetres - s));
                    bordered += w > 0.5f ? 1 : 0;
                }
            }
        }
        Assert.True(beds > 0 && bordered > 0, $"{beds} bed quads, {bordered} border points on a bed");
    }

    /// <summary>A channel's plants follow its weight. The bushes take it whole and the listed trees only past half of it,
    /// so the trees stand toward a bed's middle. An entry whose sand has no set grows none.</summary>
    [Fact]
    public void BedPlantsThickenTowardABedsMiddle()
    {
        var grid = GeneratedWorld.Solve(TileSolverTests.Desert, 22)!;
        var kinds = new[] { "brush1.flt", "spruce.flt", "palmtree1.flt" }.Select(m => new VegetationKind(m)).ToList();
        var entry = new VegetationEntry
        {
            Kinds = kinds,
            Sets = new[] { new VegetationSet("scrub", new[] { "brush1.flt" }, 2.9f) },
            Picks = new[] { new TexturePick("terpat04.tif", "scrub") },
        };
        var plants = GeneratedWorld.BedPlants(grid, entry);
        Assert.Equal(2, plants.Count);
        Assert.Equal(new[] { "brush1.flt" }, plants[0].Set.Models);
        Assert.Equal(new[] { "spruce.flt", "palmtree1.flt" }, plants[1].Set.Models);
        int middles = 0;
        for (float z = -8000f; z < -4000f; z += 48f)
        {
            for (float x = -8000f; x < -4000f; x += 8f)
            {
                float w = grid.Bed(x, z), tree = plants[1].Weight(x, z);
                Assert.Equal(w, plants[0].Weight(x, z));
                Assert.True(w > 0.5f || tree == 0f, $"a tree's weight {tree} at ({x}, {z}), where the bed's is {w}");
                middles += tree > 0.9f ? 1 : 0;
            }
        }
        Assert.True(middles > 0);
        Assert.Empty(GeneratedWorld.BedPlants(grid, new VegetationEntry { Kinds = kinds }));
    }

    /// <summary>The old tile leaves the grid and the marker moves into the chunk under it. Every
    /// chunk is one cell of upward ground in the chapter's own materials.</summary>
    [Fact]
    public void TheGroundIsReplacedAndTheMarkersKept()
    {
        var gz = HandBuiltWorld(out var world, out int tile, out int marker);
        // A seed with no fort, whose yard would add its own materials.
        GeneratedWorld.Apply(gz, 1, TileSolverTests.Desert);

        int cells = GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunksPerSide;
        Assert.Equal(cells, world.PartitionCellNodes!.Count);
        Assert.DoesNotContain(tile, world.PartitionNodes!);
        Assert.Contains(marker, world.PartitionNodes!);
        Assert.Equal(cells + 1, world.PartitionNodes!.Count);
        Assert.Equal(GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunkMetres, world.AreaRight - world.AreaLeft);

        var used = new HashSet<int>();
        foreach (var idx in world.PartitionNodes.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons)
            {
                used.Add(p.MaterialIndex);
                var a = mesh.Vertices[p.VertexIndices[0]];
                var b = mesh.Vertices[p.VertexIndices[1]] - a;
                var c = mesh.Vertices[p.VertexIndices[2]] - a;
                Assert.True((b.Z * c.X) - (b.X * c.Z) > 0f, "a chunk polygon faces down");
            }
        }
        // Sand, scrub and rock, and the bare sand and scrub the density noise paints (6, 7).
        Assert.Subset(new HashSet<int> { 1, 2, 3, 6, 7 }, used);
        Assert.Subset(used, new HashSet<int> { 1, 2, 3, 6 });
    }

    /// <summary>The chapter's own zeppelins off the partition stand on its ground. The swap builds only those the session
    /// places, beside the horizon and the empty nodes. An unbuilt one is no library root an
    /// animation could call up.</summary>
    [Fact]
    public void TheChapterObjectsOffThePartitionAreBuiltOnlyWhenPlaced()
    {
        var gz = HandBuiltWorld(out var world, out _, out _);
        int Child(string name, bool geometry)
        {
            int at = gz.Nodes.Count;
            gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = name, Index = at, MeshIndex = geometry ? 0 : -1 });
            world.Children.Add(at);
            return at;
        }

        int cargo = Child("cargozep1", true), pirate = Child("piratezep", true), horizon = Child("horizon", true), empty = Child("ctf_marker", false);
        GeneratedWorld.Apply(gz, 3, TileSolverTests.Desert, placed: new[] { "PirateZep" });

        Assert.Equal(new[] { pirate, horizon, empty }, world.Children);
        var unbuilt = gz.FindByName(GeneratedWorld.UnbuiltNode)!;
        Assert.Equal(new[] { cargo }, unbuilt.Children);
        Assert.False(unbuilt.Active);
        Assert.False(gz.IsLibraryRoot(gz.Nodes[cargo]) || gz.IsStagedProp(gz.Nodes[cargo]));
    }

    /// <summary>The swap leaves its grid on the gamez with the stone shapes beside the chunks, every stone face turned
    /// outward. The grid's height read lies on the chunk's own triangles inside a quad, not only at its corners.</summary>
    [Fact]
    public void TheGridAndItsStonesRideTheGamez()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        GeneratedWorld.Apply(gz, 3, TileSolverTests.Desert);
        var grid = gz.Generated()!;

        Assert.Equal(GeneratedStones.Variants, grid.StoneMeshes.Count);
        foreach (int index in grid.StoneMeshes)
        {
            var mesh = gz.Meshes[index];
            var middle = mesh.Vertices.Aggregate(Vector3.Zero, (a, b) => a + b) / mesh.Vertices.Count;
            Assert.Equal(20, mesh.Polygons.Count);
            Assert.All(mesh.Polygons, p =>
            {
                Assert.Equal(3, p.MaterialIndex);
                var (a, b, c) = (mesh.Vertices[p.VertexIndices[0]], mesh.Vertices[p.VertexIndices[1]], mesh.Vertices[p.VertexIndices[2]]);
                Assert.True((b - a).Cross(c - a).Dot(((a + b + c) / 3f) - middle) > 0f, "a stone face turns inward");
            });
        }

        // Each quad is two triangles, (c0, c1, c2) and (c0, c2, c3); a point inside either lies on its plane.
        var chunk = gz.Meshes[gz.Nodes[world.PartitionNodes!.First(i => i != marker)].MeshIndex];
        foreach (var p in chunk.Polygons.Take(200))
        {
            var c = p.VertexIndices.Select(i => chunk.Vertices[i]).ToArray();
            foreach (var (u, v, w) in new[] { (0, 1, 2), (0, 2, 3) })
            {
                var at = (c[u] * 0.2f) + (c[v] * 0.3f) + (c[w] * 0.5f);
                Assert.Equal(at.Y, grid.HeightAt(at.X, at.Z), 0.01);
            }
        }
    }

    /// <summary>World-scale noise reads the border block's two sides alike, so where the
    /// continuation repeats the block its copies meet; inside, positions pass unchanged.</summary>
    [Fact]
    public void TheBorderFoldReadsTheBlocksSidesAlike()
    {
        const float half = 8192f, block = 2048f;
        Assert.Equal(GeneratedWorld.FoldBorder(-half, half, block), GeneratedWorld.FoldBorder(-half + block, half, block));
        Assert.Equal(GeneratedWorld.FoldBorder(half, half, block), GeneratedWorld.FoldBorder(half - block, half, block));
        Assert.Equal(1234f, GeneratedWorld.FoldBorder(1234f, half, block));
        Assert.Equal(-half + block - 300f, GeneratedWorld.FoldBorder(-half + 300f, half, block));
    }

    /// <summary>Some 256 m columns and rows of ground draw mirrored. Still every corner where ground
    /// quads meet takes one texture position and one height from all of them, tile edges included,
    /// so no seam opens.</summary>
    [Fact]
    public void MirroredRepeatsMeetWithoutSeams()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        GeneratedWorld.Apply(gz, 5, TileSolverTests.Desert);

        var heights = new Dictionary<(int, int), float>();
        var at = new Dictionary<(int, int), Vector2>();
        bool forward = false, mirrored = false;
        foreach (var idx in world.PartitionNodes!.Where(i => i != marker))
        {
            var mesh = gz.Meshes[gz.Nodes[idx].MeshIndex];
            foreach (var p in mesh.Polygons.Where(p => p.MaterialIndex != 3))
            {
                var a = mesh.Vertices[p.VertexIndices[0]];
                var d = mesh.Vertices[p.VertexIndices[3]];
                float dudx = (p.UvCoords![3].X - p.UvCoords[0].X) / (d.X - a.X);
                forward |= dudx > 0f;
                mirrored |= dudx < 0f;
                for (int k = 0; k < 4; k++)
                {
                    var v = mesh.Vertices[p.VertexIndices[k]];
                    var key = ((int)MathF.Round(v.X), (int)MathF.Round(v.Z));
                    Assert.Equal(heights.TryAdd(key, v.Y) ? v.Y : heights[key], v.Y);
                    var frac = new Vector2(Wrap(p.UvCoords[k].X), Wrap(p.UvCoords[k].Y));
                    if (at.TryGetValue(key, out var seen))
                    {
                        Assert.True(Near(seen.X, frac.X) && Near(seen.Y, frac.Y), $"seam at {key}: {seen} vs {frac}");
                    }
                    else
                    {
                        at[key] = frac;
                    }
                }
            }
        }
        Assert.True(forward && mirrored, $"forward={forward} mirrored={mirrored}");
    }

    /// <summary>An object turns with its tile. On every turn it stands on the height sample it stood on unturned, and
    /// its heading gains a quarter per turn.</summary>
    [Fact]
    public void TileObjectsTurnWithTheirTile()
    {
        var tiles = SeamTiles.Parse(ObjectTiles(width: 2, objects: """[{"kind":"node","name":"hut","x":96,"z":160,"heading":10}]"""), TileSolverTests.DesertProfile);
        int camp = 1, per = tiles.Samples - 1;
        float unturned = tiles.HeightOf(camp, 0, 3, 5);
        for (int rotation = 0; rotation < 4; rotation++)
        {
            var o = Assert.Single(tiles.ObjectsOf(camp, rotation));
            float spacing = tiles.CellMetres / per;
            Assert.Equal(unturned, tiles.HeightOf(camp, rotation, (int)MathF.Round(o.X / spacing), (int)MathF.Round(o.Z / spacing)));
            Assert.Equal((10f + (90f * rotation)) % 360f, o.Heading);
            Assert.Equal(SeamTiles.TileObject.DefaultRadius, o.Radius);
        }
        Assert.Throws<FormatException>(() => SeamTiles.Parse(ObjectTiles(width: 1, objects: """[{"kind":"node","name":"hut","x":1500,"z":10}]""")));
    }

    /// <summary>A pinned tile's node object is copied from the chapter's node of that name into the partition cell
    /// under it. The copy stands turned with the tile, its lowest point on the lowest ground under it. A missing name is skipped.</summary>
    [Fact]
    public void ANodeObjectIsCopiedOntoItsTile()
    {
        var gz = HandBuiltWorld(out var world, out _, out int marker);
        // A 10 m by 4 m hut authored in world coordinates far from where the tile stands it, as an untransformed node is.
        var hutMesh = new GameZMesh();
        foreach (var (x, y, z) in new[] { (-5005f, 50f, -3002f), (-4995f, 55f, -2998f), (-5005f, 52f, -2998f) })
        {
            hutMesh.Vertices.Add(new Vector3(x, y, z));
        }
        gz.Meshes.Add(hutMesh);
        int hut = gz.Nodes.Count;
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "hut", Index = hut });
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "hut_body", Index = hut + 1, MeshIndex = gz.Meshes.Count - 1 });
        gz.Nodes[hut].Children.Add(hut + 1);

        var tiles = SeamTiles.Parse(ObjectTiles(width: 1, objects: """[{"kind":"node","name":"hut","x":100,"z":300},{"kind":"node","name":"nothere","x":500,"z":500}]"""), TileSolverTests.DesertProfile);
        GeneratedWorld.Apply(gz, 3, tiles, new[] { new TileSolver.Pin(1, 1, 5, 7) });
        var grid = gz.Generated()!;

        // A quarter turn carries (100, 300) to (1024 - 300, 100) in the box at cell (5, 7).
        Assert.Equal(2, grid.Objects.Count(o => o.Kind == SeamTiles.TileObject.NodeKind));
        var at = new Vector2(GeneratedWorld.Centre.X - 8192f + (5 * 1024f) + 724f, GeneratedWorld.Centre.Y - 8192f + (7 * 1024f) + 100f);
        int copy = Assert.Single(world.PartitionNodes!, i => gz.Nodes[i].Name == "hut");
        Assert.Equal("hut", gz.Nodes[copy].Name);
        Assert.Contains(marker, world.PartitionNodes!);
        Assert.Equal((GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunksPerSide) + 2, world.PartitionNodes!.Count);
        int Cell(float x, float z) => ((int)MathF.Floor((GeneratedWorld.Centre.Y + 8192f - z) / 1024f) * 16) + (int)MathF.Floor((x - GeneratedWorld.Centre.X + 8192f) / 1024f);
        Assert.Contains(copy, world.PartitionCellNodes![Cell(at.X, at.Y)]);

        var body = gz.Nodes[gz.Nodes[copy].Children.Single()];
        Assert.Same(hutMesh, gz.Meshes[body.MeshIndex]);
        var placed = hutMesh.Vertices.Select(v => gz.Nodes[copy].Local!.Value * v).ToList();
        float x0 = placed.Min(v => v.X), x1 = placed.Max(v => v.X), z0 = placed.Min(v => v.Z), z1 = placed.Max(v => v.Z), low = placed.Min(v => v.Y);
        Assert.Equal(at.X, (x0 + x1) / 2f, 0.01);
        Assert.Equal(at.Y, (z0 + z1) / 2f, 0.01);
        // The tile's quarter turn swaps the hut's 10 m along x onto z.
        Assert.Equal(4f, x1 - x0, 0.01);
        Assert.Equal(10f, z1 - z0, 0.01);
        foreach (var (cx, cz) in new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1) })
        {
            Assert.True(low <= grid.HeightAt(cx, cz) + 0.001f, $"a corner floats at ({cx:0},{cz:0})");
        }
        Assert.True(grid.HeightAt(at.X, at.Y) - low < 1f, $"sunk {grid.HeightAt(at.X, at.Y) - low:0.00} m");
    }

    /// <summary>Every node the swap appends, the chunks and a tile object's copy with its child, is marked appended, and
    /// no shipped node is. Their indices land where C2's program points into the aircraft archive, which hid whole chunks.</summary>
    [Fact]
    public void TheSwapMarksEveryNodeItAppends()
    {
        var gz = HandBuiltWorld(out _, out _, out _);
        var hutMesh = new GameZMesh();
        hutMesh.Vertices.Add(new Vector3(0f, 50f, 0f));
        gz.Meshes.Add(hutMesh);
        int hut = gz.Nodes.Count;
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "hut", Index = hut });
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "hut_body", Index = hut + 1, MeshIndex = gz.Meshes.Count - 1 });
        gz.Nodes[hut].Children.Add(hut + 1);
        int shipped = gz.Nodes.Count;

        var tiles = SeamTiles.Parse(ObjectTiles(width: 1, objects: """[{"kind":"node","name":"hut","x":100,"z":300}]"""), TileSolverTests.DesertProfile);
        GeneratedWorld.Apply(gz, 3, tiles, new[] { new TileSolver.Pin(1, 1, 5, 7) });

        Assert.All(gz.Nodes.Take(shipped), n => Assert.False(n.Appended, n.Name));
        var appended = gz.Nodes.Skip(shipped).ToList();
        Assert.All(appended, n => Assert.True(n.Appended, n.Name));
        Assert.Equal((GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunksPerSide) + 2, appended.Count);
        Assert.Contains(appended, n => n.Name == "hut_body");

        // The aircraft stage lays its pointer base against the shipped table, as on the chapter itself.
        Assert.Equal(shipped, gz.ShippedNodeCount);
    }

    /// <summary>A paint's texture coordinate at a point of its tile is the same under every turn of the tile, so the
    /// markings turn with it. An across span maps the rectangle's width onto it. A point off its rectangle has none.</summary>
    [Fact]
    public void APaintTurnsWithItsTile()
    {
        var tiles = SeamTiles.Parse(ObjectTiles(width: 2, objects: "[]", ground: '4',
            extra: ""","paint":[{"texture":"stripe","rect":[64,128,1280,192],"u":"x","across":[0.25,0.75]},{"texture":"spots","rect":[0,0,2048,1024],"repeat":128,"u":"z","overlay":true}]"""), TileSolverTests.DesertProfile);
        (float X, float Z) World(int rotation, float x, float z)
        {
            float d = 1024f, w = 2048f;
            for (int k = 0; k < rotation; k++)
            {
                (x, z) = (d - z, x);
                (w, d) = (d, w);
            }
            return (GeneratedWorld.Centre.X - 8192f + (5 * 1024f) + x, GeneratedWorld.Centre.Y - 8192f + (7 * 1024f) + z);
        }

        for (int rotation = 0; rotation < 4; rotation++)
        {
            var grid = GeneratedWorld.Solve(tiles, 3, new[] { new TileSolver.Pin(1, rotation, 5, 7) })!;
            var (x, z) = World(rotation, 300f, 150f);
            var paints = grid.PaintsAt(x, z);
            Assert.Equal(new[] { "stripe", "spots" }, paints.Select(p => p.Paint.Texture));
            var stripe = paints[0].Uv(x, z);
            Assert.Equal((300f - 64f) / 64f, stripe.X, 0.001);
            Assert.Equal(0.25f + ((150f - 128f) / 64f * 0.5f), stripe.Y, 0.001);
            var spots = paints[1].Uv(x, z);
            Assert.Equal(150f / 128f, spots.X, 0.001);
            Assert.Equal(300f / 128f, spots.Y, 0.001);
            var (ox, oz) = World(rotation, 300f, 400f);
            Assert.Equal("spots", Assert.Single(grid.PaintsAt(ox, oz)).Paint.Texture);
        }
    }

    /// <summary>A tile object and a paint naming another chapter read that chapter's world once. The copy's mesh keeps
    /// its own texture through a material of the build's, and the textures are listed for the archive to borrow.
    /// A chapter the install lacks leaves its object out and its paint on the plain paving.</summary>
    [Fact]
    public void ANodeAndAPaintComeFromAnotherChapter()
    {
        var gz = HandBuiltWorld(out var world, out _, out _);
        var donor = new GameZ();
        donor.Materials.Add(new GameZMaterial { TextureName = "unused.tif" });
        donor.Materials.Add(new GameZMaterial { TextureName = "tower.tif" });
        var towerMesh = new GameZMesh();
        towerMesh.Vertices.AddRange(new[] { new Vector3(0f, 0f, 0f), new Vector3(4f, 0f, 0f), new Vector3(0f, 20f, 4f) });
        var face = new GameZPolygon { MaterialIndex = 1 };
        face.VertexIndices.AddRange(new[] { 0, 1, 2 });
        towerMesh.Polygons.Add(face);
        donor.Meshes.Add(towerMesh);
        donor.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "tower", Index = 0, MeshIndex = 0 });

        var tiles = SeamTiles.Parse(ObjectTiles(width: 1, ground: '4',
            objects: """[{"kind":"node","name":"tower","x":100,"z":300,"chapter":"C1"},{"kind":"node","name":"tower","x":500,"z":500,"chapter":"C9"}]""",
            extra: ""","paint":[{"chapter":"C1","texture":"stripe","rect":[0,0,1024,512]},{"chapter":"C9","texture":"other","rect":[0,512,1024,1024]}]"""), TileSolverTests.DesertProfile);
        var read = new List<string>();
        GeneratedWorld.Apply(gz, 3, tiles, new[] { new TileSolver.Pin(1, 0, 5, 7) }, chapters: c =>
        {
            read.Add(c);
            return c == "C1" ? donor : null;
        });

        Assert.Equal(new[] { "C1", "C9" }, read.Order());
        int copy = Assert.Single(world.PartitionNodes!, i => gz.Nodes[i].Name == "tower");
        var mesh = gz.Meshes[gz.Nodes[copy].MeshIndex];
        Assert.Same(towerMesh, mesh);
        Assert.Equal("tower.tif", gz.Materials[mesh.Polygons[0].MaterialIndex].TextureName);
        Assert.Equal(
            new[] { new GeneratedWorld.Borrowing("C1", "stripe", true), new GeneratedWorld.Borrowing("C1", "tower", false) },
            gz.Generated()!.Borrowed.OrderBy(b => b.Texture));
        var textures = world.PartitionNodes!.Where(i => gz.Nodes[i].Name.StartsWith("gen_", StringComparison.Ordinal))
            .SelectMany(i => gz.Meshes[gz.Nodes[i].MeshIndex].Polygons).Select(p => gz.Materials[p.MaterialIndex].TextureName).ToHashSet();
        Assert.Contains("stripe.tif", textures);
        Assert.Contains(TileSolverTests.DesertProfile.Grounds.Paved.Texture + ".tif", textures);
        Assert.DoesNotContain("other.tif", textures);
    }

    /// <summary>An island's grounds meet along the height, the waterline and their edge fields, not the 64 m quads. Little of
    /// the beach's, rock's or jungle's outline lies along a quad line, where much did drawn per quad. A reef seed draws its
    /// lagoon's shallows and the reef's surf, a seed without one neither, and the sea lightens over the shallows. The
    /// desert draws per quad.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AnIslandsGroundsFollowTheirFieldsAndItsReefDrawsOnSomeSeeds()
    {
        var islands = TileSolverTests.Islands;
        var g = islands.Profile!.Grounds;
        var perQuad = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "islands.json")),
            islands.Profile.With("beach_blend", 0).With("ground_edges.metres", 0));
        var grounds = new[] { new[] { g.Beach.Texture }, new[] { g.Rock.Replaces! }, new[] { g.Scrub.Replaces!, g.Scrub.Bare! } };
        // Each world built once: seed 1 serves both halves.
        var built = new Dictionary<int, GameZ>();
        GameZ Built(int seed) => built.TryGetValue(seed, out var gz) ? gz : built[seed] = IslandWorld(islands, seed);
        foreach (int seed in new[] { 1, 7 })
        {
            GameZ now = Built(seed), was = IslandWorld(perQuad, seed);
            foreach (var names in grounds)
            {
                float a = OnQuadLines(now, names), b = OnQuadLines(was, names);
                Assert.True(a < 0.3f && b > 0.45f, $"seed {seed}: {a:P0} of {names[0]}'s outline on quad lines, {b:P0} drawn per quad");
            }
        }
        foreach (var (seed, reef) in new[] { (24, true), (1, false) })
        {
            var gz = Built(seed);
            int shallows = gz.Materials.FindIndex(m => m.TextureName == "shore2.tif"), surf = gz.Materials.FindIndex(m => m.TextureName == "shore1.tif");
            int water = gz.Materials.FindIndex(m => m.TextureName == "water1.tif");
            var polys = gz.Meshes.SelectMany(m => m.Polygons).ToList();
            Assert.Equal(reef, polys.Any(p => p.MaterialIndex == shallows) && polys.Any(p => p.MaterialIndex == surf && p.Priority == 2));
            var tints = polys.Where(p => p.MaterialIndex == water && p.VertexColors != null).SelectMany(p => p.VertexColors!).Select(c => c.R).ToList();
            Assert.True(tints.Max() > tints.Min() + 0.2f, $"seed {seed}: the sea's tint spans {tints.Min():0.00} to {tints.Max():0.00}");
        }
        Assert.Equal(0f, TileSolverTests.DesertProfile.BeachBlend);
        Assert.Equal(0f, TileSolverTests.DesertProfile.GroundEdges.Metres);
        Assert.Equal(0f, TileSolverTests.DesertProfile.Shallows.FarMetres);
    }

    /// <summary>An island's valley floors are jungle and carry more Rich plants than its upper slopes, which keep their grass.
    /// The desert lays no jungle valley.</summary>
    [Fact]
    public void AnIslandsValleyFloorsCarryDenserCanopyThanItsUpperSlopes()
    {
        var islands = TileSolverTests.Islands;
        var plants = islands.Profile!.Plants;
        foreach (int seed in new[] { 1, 7 })
        {
            var g = GeneratedWorld.Solve(islands, seed)!;
            var mask = GeneratedWorld.DensityMask(g);
            var floors = new List<float>();
            var upper = new List<float>();
            float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
            for (int qz = 0; qz < g.Quads; qz++)
            {
                for (int qx = 0; qx < g.Quads; qx++)
                {
                    float x = x0 + ((qx + 0.5f) * GeneratedWorld.MeshMetres), z = z0 + ((qz + 0.5f) * GeneratedWorld.MeshMetres);
                    var ground = g.GroundAt(qx, qz);
                    float jungle = g.Jungle(x, z);
                    if (ground is not (GeneratedWorld.Ground.Sand or GeneratedWorld.Ground.Scrub) || jungle is > -2f and < 1f || g.PadAt(x, z))
                    {
                        continue;
                    }
                    // Rich plants a hectare: the ground's rate times the density mask.
                    (jungle >= 1f ? floors : upper).Add((ground == GeneratedWorld.Ground.Scrub ? plants.ScrubPerHa : plants.SandPerHa) * mask.At(x, z));
                    Assert.True(jungle < 0f || ground == GeneratedWorld.Ground.Scrub, $"seed {seed}: valley floor at ({x:0}, {z:0}) is {ground}");
                }
            }
            Assert.True(floors.Count > 100 && upper.Count > 100, $"seed {seed}: {floors.Count} floor and {upper.Count} upper quads");
            Assert.True(floors.Average() > 1.1f * upper.Average(), $"seed {seed}: valley floors {floors.Average():0.0} a hectare, upper slopes {upper.Average():0.0}");
        }
        var desert = GeneratedWorld.Solve(TileSolverTests.Desert, 1)!;
        Assert.Equal(float.MinValue, desert.Jungle(desert.Centre.X, desert.Centre.Y));
    }

    /// <summary>With Rich off an island's beaches still carry palms. C3's palm template stamps a strip of sand below every
    /// beach top at C3's own repeat, though nothing draws it. The desert lays none.</summary>
    [Fact]
    public void AnIslandsBeachTopsCarryAPalmStripTheTemplateStamps()
    {
        var islands = TileSolverTests.Islands;
        var p = islands.Profile!;
        var gz = IslandWorld(islands, 1);
        var g = gz.Generated()!;
        var strip = g.TemplateGround;
        Assert.NotEmpty(strip);
        var chunks = gz.Nodes.Where(n => n.Name.StartsWith("gen_", StringComparison.Ordinal)).Select(n => n.Index).ToHashSet();
        double world = 0, repeats = 0;
        foreach (var t in strip)
        {
            Assert.Equal(p.BeachPalms.Texture + ".tif", t.Texture);
            Assert.Contains(t.Owner, chunks);
            foreach (var v in new[] { t.A, t.B, t.C })
            {
                Assert.True(v.Y >= -0.01f && v.Y <= p.BeachTop + 0.01f,$"a strip corner at ({v.X:0}, {v.Y:0.0}, {v.Z:0}) is off the sand");
            }
            world += Math.Abs(((t.B.X - t.A.X) * (t.C.Z - t.A.Z)) - ((t.C.X - t.A.X) * (t.B.Z - t.A.Z))) * 0.5;
            repeats += Math.Abs(((t.UvB.X - t.UvA.X) * (t.UvC.Y - t.UvA.Y)) - ((t.UvC.X - t.UvA.X) * (t.UvB.Y - t.UvA.Y))) * 0.5;
        }
        // C3's template stands six palms a repeat; at its 7,062 m² a repeat that is about 48 a kilometre of its 57 m strip.
        Assert.Equal(p.BeachPalms.RepeatMetres * p.BeachPalms.RepeatMetres, world / repeats, 1.0);
        // The clump noise keeps about a third of the strip: some hundreds a world, near C3's 707.
        Assert.InRange(6 * repeats, 200, 1500);
        var desert = HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(desert, 1, TileSolverTests.Desert, null, true);
        Assert.Empty(desert.Generated()!.TemplateGround);
    }

    /// <summary>A Plains survey track and its junctions draw their pictures at their own scale on every piece they cover. A
    /// track's v moves one picture per <see cref="GeneratedWorld.TrackMetresAcross"/> metres across, a junction's u and v one per
    /// <see cref="GeneratedWorld.JunctionMetres"/>, each inside its picture. The town road's pictures keep their own metres. A
    /// clamped corner would squeeze one. Only a town street's rounded end does, where the ribbon narrows. Release tier: it builds
    /// a world of its own.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void APlainsTrackKeepsItsPicturesScale()
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        var gz = HandBuiltWorld(out _, out _, out _);
        GeneratedWorld.Apply(gz, 1, plains);
        // Each picture's metres, and whether it is a junction's.
        var pictures = new[]
        {
            ("dirt_track_edge", GeneratedWorld.TrackMetresAcross, false), ("dirt_track_junction", GeneratedWorld.JunctionMetres, true),
            ("gravel_road", GeneratedWorld.TownRoadMetresAcross, false), ("gravel_road_street", GeneratedWorld.TownRoadMetresAcross, false),
            ("gravel_road_junction", GeneratedWorld.TownJunctionMetres, true),
        }.ToDictionary(n => gz.Materials.FindIndex(m => m.TextureName == n.Item1 + ".tif"), n => (Name: n.Item1, Metres: n.Item2, Junction: n.Item3));
        var pieces = pictures.Values.ToDictionary(p => p.Name, _ => 0);
        var ends = GeneratedWorld.Solve(plains, 1)!.Streets.SelectMany(s => GeneratedCrossings.Ribbon(s, s.Half.Max()))
            .Where(p => Math.Min(p.HalfA, p.HalfB) < p.Half).Select(GeneratedFarms.Plot.Of).ToList();
        int rounded = 0;
        // Triangles under a square metre (det is twice the area): a cut sliver's rate is all rounding.
        const float SquareMetre = 1f;
        foreach (var mesh in gz.Meshes)
        {
            foreach (var p in mesh.Polygons.Where(p => p.VertexIndices.Count >= 3))
            {
                var w = p.VertexIndices.Take(3).Select(i => mesh.Vertices[i]).ToArray();
                float ax = w[1].X - w[0].X, az = w[1].Z - w[0].Z, bx = w[2].X - w[0].X, bz = w[2].Z - w[0].Z, det = (ax * bz) - (az * bx);
                // Metres in x and z per picture along one uv axis, from the first triangle.
                float Rate(Func<Vector2, float> axis, List<Vector2> uv)
                {
                    float d1 = axis(uv[1]) - axis(uv[0]), d2 = axis(uv[2]) - axis(uv[0]);
                    return new Vector2(((d1 * bz) - (d2 * az)) / det, ((d2 * ax) - (d1 * bx)) / det).Length();
                }
                foreach (var pass in p.OverlayPasses?.Where(o => pictures.ContainsKey(o.MaterialIndex)) ?? Enumerable.Empty<GameZPolygonPass>())
                {
                    var (name, metres, junction) = pictures[pass.MaterialIndex];
                    Assert.All(pass.UvCoords!, uv => Assert.InRange(uv.Y, 0f, 1f));
                    if (MathF.Abs(det) < 2f * SquareMetre)
                    {
                        continue;
                    }
                    var middle = (w[0] + w[1] + w[2]) / 3f;
                    if (!junction && ends.Exists(e => e.Depth(middle.X, middle.Z) > 0f))
                    {
                        rounded++;
                        continue;
                    }
                    pieces[name]++;
                    foreach (var axis in junction ? new Func<Vector2, float>[] { q => q.X, q => q.Y } : new Func<Vector2, float>[] { q => q.Y })
                    {
                        float across = Rate(axis, pass.UvCoords!) * metres;
                        Assert.True(MathF.Abs(across - 1f) < 0.02f, $"a {name} piece at {w[0]} maps {across:F3} pictures per its width");
                    }
                }
            }
        }
        Assert.All(pieces, p => Assert.True(p.Value > 10, $"{p.Value} {p.Key} pieces"));
        Assert.InRange(rounded, 1, pieces["gravel_road_street"]);
    }

    // The share, by length, of one ground's outline lying along a 64 m quad line of C3's grid. Its `textures` are the
    // ground's and its bare name's.
    internal static float OnQuadLines(GameZ gz, params string[] textures)
    {
        var drawn = textures.Select(n => gz.Materials.FindIndex(m => m.TextureName == n + ".tif")).ToHashSet();
        var edges = new Dictionary<((int, int), (int, int)), int>();
        (int, int) Key(Vector3 v) => ((int)MathF.Round(v.X * 20f), (int)MathF.Round(v.Z * 20f));
        foreach (var mesh in gz.Meshes)
        {
            foreach (var p in mesh.Polygons.Where(p => drawn.Contains(p.MaterialIndex)))
            {
                for (int k = 0; k < p.VertexIndices.Count; k++)
                {
                    var (a, b) = (Key(mesh.Vertices[p.VertexIndices[k]]), Key(mesh.Vertices[p.VertexIndices[(k + 1) % p.VertexIndices.Count]]));
                    var key = a.CompareTo(b) < 0 ? (a, b) : (b, a);
                    edges[key] = edges.GetValueOrDefault(key) + 1;
                }
            }
        }
        bool OnLine(int a) => Math.Abs((a + (16384 * 20)) % (64 * 20)) <= 1;
        float all = 0f, on = 0f;
        foreach (var (((ax, az), (bx, bz)), count) in edges.Where(e => e.Value == 1))
        {
            float length = MathF.Sqrt(((ax - bx) * (ax - bx)) + ((az - bz) * (az - bz))) / 20f;
            all += length;
            on += (Math.Abs(ax - bx) <= 1 && OnLine(ax)) || (Math.Abs(az - bz) <= 1 && OnLine(az)) ? length : 0f;
        }
        return on / all;
    }

    // An edge overlay triangle's stretch: u's own rate of one repeat per mesh quad's diagonal over the uv map's smaller
    // singular value, read top-down. A flat triangle reads 0.
    internal static float EdgeStretch(Vector3[] w, Vector2[] uv)
    {
        float ax = w[1].X - w[0].X, az = w[1].Z - w[0].Z, bx = w[2].X - w[0].X, bz = w[2].Z - w[0].Z, det = (ax * bz) - (az * bx);
        if (MathF.Abs(det) < 1e-3f)
        {
            return 0f;
        }
        Vector2 du = uv[1] - uv[0], dv = uv[2] - uv[0];
        Vector2 ddx = ((du * bz) - (dv * az)) / det, ddz = ((dv * ax) - (du * bx)) / det;
        float sum = ddx.LengthSquared() + ddz.LengthSquared(), d = MathF.Abs((ddx.X * ddz.Y) - (ddz.X * ddx.Y));
        float big = MathF.Sqrt((sum / 2f) + MathF.Sqrt(MathF.Max((sum * sum / 4f) - (d * d), 0f)));
        return MathF.Sqrt(2f) / GeneratedWorld.MeshMetres / MathF.Max(d / MathF.Max(big, 1e-9f), 1e-9f);
    }

    // C3's ground, sea, surf, shallows and crater materials, one polygon each, its world laid with `tiles` for `seed`.
    internal static GameZ IslandWorld(SeamTiles tiles, int seed)
    {
        var gz = new GameZ();
        foreach (var name in new[] { "wall.tif", "cliff1.tif", "forest1.tif", "rockbase.tif", "water1.tif", "shore1.tif", "shore2.tif", "crateredge.tif" })
        {
            gz.Materials.Add(new GameZMaterial { TextureName = name });
            var mesh = new GameZMesh();
            mesh.Vertices.Add(Vector3.Zero);
            var poly = new GameZPolygon { MaterialIndex = gz.Materials.Count - 1 };
            poly.VertexIndices.Add(0);
            if (name == "water1.tif")
            {
                // C3's open sea tint, so the shallows have room to lighten.
                mesh.Vertices.Add(new Vector3(300f, 0f, 400f));
                poly.VertexIndices.Add(1);
                poly.UvCoords = new List<Vector2> { Vector2.Zero, new(1f, 0f) };
                poly.VertexColors = new List<Color> { new(0.72f, 0.76f, 0.82f), new(0.72f, 0.76f, 0.82f) };
            }
            mesh.Polygons.Add(poly);
            gz.Meshes.Add(mesh);
        }
        var world = new GameZNode
        {
            Kind = "World", Name = "world1", Index = 0, HasArea = true,
            AreaLeft = -16384f, AreaRight = 0f, AreaTop = -16384f, AreaBottom = 0f,
            PartitionCols = 1, PartitionRows = 1, PartitionCellX = 16384f, PartitionCellZ = 16384f,
            PartitionOriginX = -16384f, PartitionOriginZ = 0f,
        };
        gz.Nodes.Add(world);
        world.PartitionCellNodes = new List<List<int>> { new() };
        world.PartitionNodes = new List<int>();
        GeneratedWorld.Apply(gz, seed, tiles);
        return gz;
    }

    // Materials 1-3 are the desert's (sand, scrub, rock), 0 a building's. One partition cell holds
    // a ground tile and a marker; the world's area is C2's.
    internal static GameZ HandBuiltWorld(out GameZNode world, out int tile, out int marker)
    {
        var gz = new GameZ();
        foreach (var name in new[] { "wall.tif", "terpat04.tif", "terpat01.tif", "cliff01.tif" })
        {
            gz.Materials.Add(new GameZMaterial { TextureName = name });
        }
        foreach (int material in new[] { 1, 2, 3 })
        {
            var mesh = new GameZMesh();
            mesh.Vertices.Add(Vector3.Zero);
            var poly = new GameZPolygon { MaterialIndex = material };
            poly.VertexIndices.Add(0);
            mesh.Polygons.Add(poly);
            gz.Meshes.Add(mesh);
        }

        world = new GameZNode
        {
            Kind = "World", Name = "world1", Index = 0, HasArea = true,
            AreaLeft = -12288f, AreaRight = 0f, AreaTop = -12288f, AreaBottom = 0f,
            PartitionCols = 1, PartitionRows = 1, PartitionCellX = 12288f, PartitionCellZ = 12288f,
            PartitionOriginX = -12288f, PartitionOriginZ = 0f,
        };
        gz.Nodes.Add(world);
        tile = 1;
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "g1", Index = tile, MeshIndex = 0 });
        marker = 2;
        gz.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "player_start", Index = marker });
        world.PartitionCellNodes = new List<List<int>> { new() { tile, marker } };
        world.PartitionNodes = new List<int> { tile, marker };
        return gz;
    }

    // A flat tile set: "plain" fills, "camp" (weight 0, `width` cells along x, `ground` on every quad) carries the
    // objects and any `extra` fields. Heights count up along both axes, so a turned sample is told apart from its neighbours.
    private static string ObjectTiles(int width, string objects, string extra = "", char ground = '0')
    {
        string Heights(int w, bool ramp) => string.Join(",", Enumerable.Range(0, 33).SelectMany(j => Enumerable.Range(0, (w * 32) + 1)
            .Select(i => ramp ? (120f + (i * 0.01f) + (j * 0.0001f)).ToString(System.Globalization.CultureInfo.InvariantCulture) : "120")));
        string cells = width == 1 ? "[[0,0]]" : "[[0,0],[1,0]]";
        string edges = string.Join(",", Enumerable.Repeat("\"LL\"", 2 + (2 * width)));
        return $$"""
            {"cell_metres":1024,"height_samples":33,"ground_quads":16,"tiles":[
            {"name":"plain","edges":["LL","LL","LL","LL"],"weight":1,"heights":[{{Heights(1, false)}}],"ground":"{{new string('0', 256)}}"},
            {"name":"camp","cells":{{cells}},"edges":[{{edges}}],"weight":0,"heights":[{{Heights(width, true)}}],"ground":"{{new string(ground, 256 * width)}}","objects":{{objects}}{{extra}}}]}
            """;
    }

    private static float Wrap(float u) => u - MathF.Floor(u);

    // Equal on the unit circle, so 0.9999 and 0.0001 count as the same texel.
    private static bool Near(float a, float b) => MathF.Min(MathF.Abs(a - b), 1f - MathF.Abs(a - b)) < 1e-3f;

    // The area of ground triangles past 45 degrees whose uv map's singular values part by over 2.5 times.
    private static void SteepStretchWithin(GameZ gz, string name)
    {
        // Slivers of a cut under 50 square metres show no texel's stretch.
        var (steep, stretched) = SteepStretched(gz, 50f, _ => true);
        Assert.True(steep > 100, $"{name}: {steep} steep ground triangles");
        Assert.True(stretched < 60000f, $"{name}: {stretched:F0} square metres of steep ground stretched past 2.5 times");
    }

    // Counts the ground triangles past 45 degrees of at least minSquareMetres whose first corner `where` takes. Also sums the
    // area of those whose uv map's singular values part by over 2.5 times.
    private static (int Steep, float Stretched) SteepStretched(GameZ gz, float minSquareMetres, Func<Vector3, bool> where)
    {
        int steep = 0;
        float stretched = 0f;
        foreach (var mesh in gz.Meshes)
        {
            foreach (var p in mesh.Polygons.Where(p => p.UvCoords?.Count == p.VertexIndices.Count))
            {
                for (int k = 1; k + 1 < p.VertexIndices.Count; k++)
                {
                    Vector3 a = mesh.Vertices[p.VertexIndices[0]], e1 = mesh.Vertices[p.VertexIndices[k]] - a, e2 = mesh.Vertices[p.VertexIndices[k + 1]] - a;
                    var n = e1.Cross(e2);
                    if (n.Length() < 2f * minSquareMetres || MathF.Abs(n.Y) >= n.Length() * MathF.Sqrt(0.5f) || !where(a))
                    {
                        continue;
                    }
                    steep++;
                    Vector2 du = p.UvCoords![k] - p.UvCoords[0], dv = p.UvCoords[k + 1] - p.UvCoords[0];
                    Vector3 t1 = e1.Normalized(), t2 = n.Normalized().Cross(t1);
                    float a1 = e1.Dot(t1), a2 = e2.Dot(t1), b2 = e2.Dot(t2);
                    // The uv map's gradient in the triangle's own frame.
                    Vector2 g1 = du / a1, g2 = (dv - (g1 * a2)) / b2;
                    float sum = g1.LengthSquared() + g2.LengthSquared(), det = MathF.Abs((g1.X * g2.Y) - (g2.X * g1.Y));
                    float root = MathF.Sqrt(MathF.Max((sum * sum) - (4f * det * det), 0f));
                    stretched += MathF.Sqrt((sum + root) / MathF.Max(sum - root, 1e-12f)) > 2.5f ? n.Length() / 2f : 0f;
                }
            }
        }
        return (steep, stretched);
    }

    // A piece's area seen from above, measured from its first corner, as float products of world coordinates give a millimetre
    // sliver metres of area.
    private static float Area(IList<Vector3> w)
    {
        var v = w.Select(q => q - w[0]).ToList();
        return MathF.Abs(Enumerable.Range(0, v.Count).Sum(k => (v[k].X * v[(k + 1) % v.Count].Z) - (v[(k + 1) % v.Count].X * v[k].Z))) / 2f;
    }

    private static void GravelEdgeFades(params int[] seeds)
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        foreach (int seed in seeds)
        {
            var gz = HandBuiltWorld(out _, out _, out _);
            GeneratedWorld.Apply(gz, seed, plains);
            int edge = gz.Materials.FindIndex(m => m.TextureName == "farm_yard_edge.tif"), yard = gz.Materials.FindIndex(m => m.TextureName == "farm_yard.tif");
            int passes = 0;
            // Pieces of a square metre and more: a cut leaves slivers no texel shows on.
            foreach (var p in gz.Meshes.SelectMany(m => m.Polygons.Where(p => Area(p.VertexIndices.Select(i => m.Vertices[i]).ToList()) >= 1f)))
            {
                foreach (var pass in p.OverlayPasses?.Where(o => o.MaterialIndex == edge) ?? Enumerable.Empty<GameZPolygonPass>())
                {
                    passes++;
                    Assert.NotEqual(yard, p.MaterialIndex);
                    Assert.True(pass.UvCoords!.Max(uv => uv.Y) - pass.UvCoords!.Min(uv => uv.Y) > 1e-3f, $"seed {seed}: an edge overlay piece reads one row");
                }
            }
            Assert.True(passes > 0, $"seed {seed}: no gravel edge overlay");
        }
    }

    private static void RunInMeshFollows(params int[] seeds)
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        int lot = 0;
        foreach (int seed in seeds)
        {
            var gz = HandBuiltWorld(out _, out _, out _);
            GeneratedWorld.Apply(gz, seed, plains);
            var g = gz.Generated()!;
            int mat = gz.Materials.FindIndex(m => m.TextureName == "plains_scoured.tif");
            var fields = new[] { "wheat_ripe", "wheat_young", "fallow", "stubble" }.ToDictionary(f => gz.Materials.FindIndex(m => m.TextureName == $"field_{f}.tif"), f => f.Replace("_", string.Empty));
            var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
            foreach (var m in gz.Meshes)
            {
                foreach (var p in m.Polygons.Where(p => p.MaterialIndex == mat || fields.ContainsKey(p.MaterialIndex)))
                {
                    var c = p.VertexIndices.Aggregate(Vector3.Zero, (a, i) => a + m.Vertices[i]) / p.VertexIndices.Count;
                    var at = (new Vector2(c.X, c.Z) - low) / GeneratedWorld.MeshMetres;
                    if (!g.YardAt((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y)) || Area(p.VertexIndices.Select(i => m.Vertices[i]).ToList()) < SliverArea)
                        continue;
                    lot++;
                    var under = g.FieldUnder(c.X, c.Z);
                    Assert.True(p.MaterialIndex == mat ? g.ScouredAt(c.X, c.Z) : !g.ScouredAt(c.X, c.Z) && string.Equals(under.ToString(), fields[p.MaterialIndex], StringComparison.OrdinalIgnoreCase), $"seed {seed}: run-in mesh off its field at {c}");
                }
            }
        }
        Assert.True(lot > 0, $"no run-in field on seeds {string.Join(", ", seeds)}");
    }
}
