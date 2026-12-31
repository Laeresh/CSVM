using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.City;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Which floor a painted polygon takes (<see cref="CityGround"/>). A clear one stands its own set, a flagged one the clear
/// layer beneath, else <c>none</c>. Off the layout's repeat, or where two placements disagree, it keeps the paint.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class CityGroundTests
{
    private const string LayoutJson = """
        { "paints": {
            "cblock7": { "streets": [ { "family": "u", "centre": 0.5, "half": 0.07 }, { "family": "v", "centre": 0.494, "half": 0.068 } ],
                         "cell": { "family": ["u", "v"], "origin": [0.5, 0.5] },
                         "sets": [ { "set": "cblock7", "on_street": 0.003 }, { "set": "cblock4", "on_street": 0.001 }, { "set": "none", "on_street": 0.0 } ] },
            "cblock1": { "streets": [ { "family": "u", "centre": 0.502, "half": 0.064 }, { "family": "v", "centre": 0.498, "half": 0.064 } ],
                         "cell": { "family": ["u", "v"], "origin": [0.5, 0.5] },
                         "sets": [ { "set": "cblock1", "on_street": 0.0 }, { "set": "cblock2", "on_street": 0.378 } ] },
            "cblock3": { "streets": [ { "family": "u-v", "centre": 0.5, "half": 0.064 } ], "cell": { "family": ["u-v"], "origin": [0.5] },
                         "sets": [ { "set": "cblock3", "on_street": 0.0 } ] },
            "cblock4": { "streets": [ { "family": "u", "centre": 0.5, "half": 0.07 } ], "cell": { "family": ["u"], "origin": [0.5] } } } }
        """;

    /// <summary>A clear paint stands its own set, a flagged one the clear layer under it, else none. Over a flagged layer
    /// it stands none, and ground in a 45 m frame keeps the paint.</summary>
    [Fact]
    public void EachPaintedPolygonTakesTheSetStandingOnIt()
    {
        var gamez = World(out var polys);
        var found = CityGround.Resolve(gamez, CityGround.Layout.Parse(LayoutJson), out var census);
        var ground = gamez.Nodes[1];
        Assert.Equal(("cblock7", "cblock7"), found[(ground, polys["clear"])]);
        Assert.Equal(("cblock7", "cblock4"), found[(ground, polys["over base"])]);
        Assert.Equal(("cblock7", "none"), found[(ground, polys["bare"])]);
        Assert.Equal(("cblock7", "none"), found[(ground, polys["over flagged"])]);
        Assert.Equal(("cblock1", "cblock2"), found[(ground, polys["over clear cblock2"])]);
        Assert.Equal(("cblock7", (string?)null), found[(ground, polys["45 m"])]);
        Assert.False(found.ContainsKey((ground, polys["base"])));
        Assert.Equal(2, census.OtherFrame);
        Assert.Equal(0, census.TwoFrames);
    }

    /// <summary>A flagged polygon turned a quarter on a street cross takes the set beneath, or none over bare ground. It
    /// reads its floor at world XZ. A turned flagged diagonal paint keeps the paint.</summary>
    [Fact]
    public void ATurnedOverlayOnACrossTakesTheSetBeneath()
    {
        var gamez = World(out var polys);
        var found = CityGround.Resolve(gamez, CityGround.Layout.Parse(LayoutJson), out var census);
        var ground = gamez.Nodes[1];
        Assert.Equal(("cblock1", "none"), found[(ground, polys["turned bare"])]);
        Assert.Equal(("cblock1", "cblock2"), found[(ground, polys["turned over clear cblock2"])]);
        Assert.Equal(new[] { (ground, polys["turned over clear cblock2"]), (ground, polys["turned bare"]) }.ToHashSet(), census.Turned);
        Assert.Null(found[(ground, polys["turned diagonal"])].Set);
    }

    /// <summary>A clear polygon laid mirrored, or turned a quarter or a half, stands its own set and is framed, not turned.
    /// It reads its own UV, where the stamper places its buildings. One laid off every axis-aligned frame keeps the paint.</summary>
    [Fact]
    public void AClearPolygonInAnotherFrameStandsItsSetInItsOwnUv()
    {
        var gamez = World(out var polys);
        var mesh = gamez.Meshes[0];
        GameZPolygon Laid(float x0, System.Func<Vector2, Vector2> uv)
        {
            var poly = Quad(mesh, 0, x0, 0f, 256f, noClutter: false, Vector2.Zero);
            for (int k = 0; k < 4; k++)
            {
                var p = mesh.Vertices[poly.VertexIndices[k]];
                poly.UvCoords![k] = uv(new Vector2(p.X, p.Z));
            }
            return poly;
        }

        var mirrored = Laid(6144f, xz => (new Vector2(-xz.X, xz.Y) / 256f) + new Vector2(5f, 0f));
        var halfTurned = Laid(6656f, xz => -xz / 256f);
        var offAxis = Laid(7168f, xz => xz.Rotated(0.3f) / 256f);
        var found = CityGround.Resolve(gamez, CityGround.Layout.Parse(LayoutJson), out var census);
        var ground = gamez.Nodes[1];
        Assert.Equal(("cblock7", "cblock7"), found[(ground, mirrored)]);
        Assert.Equal(("cblock7", "cblock7"), found[(ground, halfTurned)]);
        Assert.Equal(("cblock7", "cblock7"), found[(ground, polys["turned clear"])]);
        Assert.Null(found[(ground, offAxis)].Set);
        // U-X V+Z, U-X V-Z and U+Z V-X of CityGround.Frames; the flagged turned ones stay turned, the square one neither.
        Assert.Equal(5, census.Framed[(ground, mirrored)]);
        Assert.Equal(2, census.Framed[(ground, halfTurned)]);
        Assert.Equal(1, census.Framed[(ground, polys["turned clear"])]);
        Assert.Equal(3, census.Framed.Count);
        Assert.DoesNotContain((ground, mirrored), census.Turned);
        Assert.Equal(3, census.OtherFrame);
    }

    /// <summary>Each placement of a mesh takes its own set (#366). A copy off the whole-tile grid keeps the paint. A copy
    /// turned a quarter, its base turned with it, stands the base's set turned. The first placement keeps its sets.</summary>
    [Fact]
    public void EachPlacementOfAMeshTakesItsOwnSet()
    {
        var gamez = World(out var polys);
        gamez.Nodes[0].Children.Add(gamez.Nodes.Count);
        gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "off grid", MeshIndex = 0, Index = 2, Local = new Transform3D(Basis.Identity, new Vector3(100f, 0f, 0f)) });
        gamez.Nodes[0].Children.Add(gamez.Nodes.Count);
        gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "turned", MeshIndex = 0, Index = 3, Local = new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2f), new Vector3(0f, 0f, 8192f)) });
        var found = CityGround.Resolve(gamez, CityGround.Layout.Parse(LayoutJson), out var census);
        var (ground, offGrid, turned) = (gamez.Nodes[1], gamez.Nodes[2], gamez.Nodes[3]);
        Assert.Equal(("cblock7", "cblock7"), found[(ground, polys["clear"])]);
        Assert.Null(found[(offGrid, polys["clear"])].Set);
        Assert.Equal(("cblock7", "cblock4"), found[(ground, polys["over base"])]);
        Assert.Equal(("cblock7", "cblock4"), found[(turned, polys["over base"])]);
        Assert.Contains((turned, polys["over base"]), census.Turned);
        Assert.DoesNotContain((ground, polys["over base"]), census.Turned);
        Assert.Equal(0, census.TwoFrames);
    }

    /// <summary>A strip whose triangles lie in the frame at different whole UVs, seamed through triangles of no area,
    /// stands its set. One with a triangle off the frame keeps the paint.</summary>
    [Fact]
    public void AStripSeamedAtWholeUvsStandsItsSet()
    {
        var gamez = World(out _);
        var mesh = gamez.Meshes[0];
        GameZPolygon Strip(float x0, float lastU)
        {
            // Two 256 m tiles; the seam repeats the shared edge with the second tile's UVs, one whole U lower.
            var corners = new (float X, float Z, float U, float V)[]
            {
                (0f, 0f, 0f, 0f), (0f, 256f, 0f, 1f), (256f, 0f, 1f, 0f), (256f, 256f, 1f, 1f),
                (256f, 0f, 0f, 0f), (256f, 256f, 0f, 1f), (512f, 0f, 1f, 0f), (512f, 256f, lastU, 1f),
            };
            var poly = new GameZPolygon { MaterialIndex = 0, TriangleStrip = true, UvCoords = new List<Vector2>() };
            foreach (var c in corners)
            {
                poly.VertexIndices.Add(mesh.Vertices.Count);
                mesh.Vertices.Add(new Vector3(x0 + c.X, 0f, c.Z));
                poly.UvCoords.Add(new Vector2(c.U, c.V));
            }
            mesh.Polygons.Add(poly);
            return poly;
        }

        var seamed = Strip(8192f, 1f);
        var offFrame = Strip(9216f, 1.3f);
        var found = CityGround.Resolve(gamez, CityGround.Layout.Parse(LayoutJson), out _);
        var ground = gamez.Nodes[1];
        Assert.True(CityGround.InFrame(mesh, seamed, Transform3D.Identity));
        Assert.Equal(("cblock7", "cblock7"), found[(ground, seamed)]);
        Assert.False(CityGround.InFrame(mesh, offFrame, Transform3D.Identity));
        Assert.Null(found[(ground, offFrame)].Set);
    }

    /// <summary>Placements of one mesh with one floor share a key, one with another floor takes the next, and one that
    /// floors nothing takes none.</summary>
    [Fact]
    public void PlacementsShareAKeyOnlyWhereTheirFloorsAgree()
    {
        var gamez = World(out var polys);
        GameZNode Node(int i) => new() { Kind = "Object3d", Name = $"n{i}", MeshIndex = 0, Index = i };
        var (a, b, c, d) = (Node(10), Node(11), Node(12), Node(13));
        var uv2 = new Dictionary<(GameZNode, GameZPolygon), Vector2>
        {
            [(a, polys["clear"])] = new(0f, 4f), [(b, polys["clear"])] = new(0f, 4f),
            [(c, polys["clear"])] = new(4f, -3f), [(d, polys["clear"])] = Vector2.Zero,
        };
        var keys = CityGround.Keys(gamez, uv2);
        Assert.Equal((1, 1, 2), (keys[a], keys[b], keys[c]));
        Assert.False(keys.ContainsKey(d));
    }

    /// <summary>The frame test holds for whole UVs on any whole tile and fails a quarter tile off.</summary>
    [Fact]
    public void TheFrameIsOne256MetreRepeatOnWholeTiles()
    {
        var mesh = new GameZMesh();
        var poly = Quad(mesh, 0, 512f, 0f, 256f, noClutter: false, uvOffset: new Vector2(-7f, 3f));
        Assert.True(CityGround.InFrame(mesh, poly, Transform3D.Identity));
        Assert.True(CityGround.InFrame(mesh, poly, new Transform3D(Basis.Identity, new Vector3(-2048f, 5f, 768f))));
        Assert.False(CityGround.InFrame(mesh, poly, new Transform3D(Basis.Identity, new Vector3(64f, 0f, 0f))));
        Assert.False(CityGround.InFrame(mesh, poly, new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2f), Vector3.Zero)));
        // A quarter turn puts u along -Z and v along +X: the fourth frame.
        Assert.True(CityGround.InFrame(mesh, poly, new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2f), Vector3.Zero), 3));
        Assert.False(CityGround.InFrame(mesh, poly, new Transform3D(Basis.Identity.Rotated(Vector3.Up, Mathf.Pi / 2f), Vector3.Zero), 1));
    }

    /// <summary>A repeat is squeezed where one axis covers less than half the ground the other does. C5's 16 m by 128 m
    /// strips are. The square tile, a 128 m one laid off the axes and a tile skewed by a metre are not.</summary>
    [Fact]
    public void ARepeatFarShorterAlongOneAxisIsSqueezed()
    {
        static bool Squeezed(Vector2 u, Vector2 v)
        {
            static Vector3 At(Vector2 xz) => new(xz.X, 5f, xz.Y);
            var tri = UvTriangle.Build(At(Vector2.Zero), At(u), At(v), Vector2.Zero, new Vector2(1f, 0f), new Vector2(0f, 1f), out _);
            return CityGround.Squeezed(tri!);
        }

        Assert.True(Squeezed(new(-16f, 0f), new(0f, -128f)));
        Assert.True(Squeezed(new(-16f, 0.5f), new(-3.6f, -127.9f)));
        Assert.False(Squeezed(new(256f, 0f), new(0f, 256f)));
        Assert.False(Squeezed(new(-35.9f, 123f), new(-123f, -35.5f)));
        Assert.False(Squeezed(new(255f, -0.3f), new(0.4f, 256f)));
    }

    /// <summary>A hand-built tile is a flagged cblock polygon on a node with a mesh below it on the nearest LOD. A bare
    /// flagged tile, one whose only building is a far LOD, a clear tile with a building and a flagged road are none.
    /// One over a stamping layer keeps its paint.</summary>
    [Fact]
    public void AHandBuiltTileIsFlaggedCityGroundCarryingItsOwnBuildings()
    {
        var gamez = new GameZ();
        var world = new GameZNode { Kind = "World", Name = "world1" };
        gamez.Nodes.Add(world);
        gamez.Materials.Add(new GameZMaterial { TextureName = "cblock1.tif" });
        gamez.Materials.Add(new GameZMaterial { TextureName = "road.tif" });
        var building = new GameZMesh();
        building.Vertices.Add(Vector3.Zero);
        gamez.Meshes.Add(building);

        // A tile at x0 on a node of its own, with a building under a LOD whose near edge is lodMin, or none.
        (GameZNode, GameZPolygon) Tile(float x0, int material, bool noClutter, float? lodMin)
        {
            var mesh = new GameZMesh();
            var poly = Quad(mesh, material, x0, 5f, 256f, noClutter, Vector2.Zero);
            gamez.Meshes.Add(mesh);
            var node = new GameZNode { Kind = "Object3d", Name = $"tile{x0}", MeshIndex = gamez.Meshes.Count - 1, Index = gamez.Nodes.Count };
            world.Children.Add(gamez.Nodes.Count);
            gamez.Nodes.Add(node);
            if (lodMin is not { } min)
                return (node, poly);
            node.Children.Add(gamez.Nodes.Count);
            var lod = new GameZNode { Kind = "Lod", Name = "l3", LodRangeMin = min, Index = gamez.Nodes.Count };
            gamez.Nodes.Add(lod);
            lod.Children.Add(gamez.Nodes.Count);
            gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "g55", MeshIndex = 0, Index = gamez.Nodes.Count });
            return (node, poly);
        }

        Tile(0f, 0, noClutter: false, lodMin: null);                 // the clear ground the stamps stand on
        var overStamps = Tile(0f, 0, noClutter: true, lodMin: 0f);   // the hand-built tile over it
        var bare = Tile(512f, 0, noClutter: true, lodMin: null);
        Tile(1024f, 0, noClutter: true, lodMin: 500f);
        Tile(1536f, 0, noClutter: false, lodMin: 0f);
        Tile(2048f, 1, noClutter: true, lodMin: 0f);
        var alone = Tile(2560f, 0, noClutter: true, lodMin: 0f);     // hand-built with nothing beneath

        var tiles = CityGround.HandBuilt(gamez);
        Assert.Equal(12, tiles.Count);
        Assert.True(CityGround.OnHandBuilt(tiles, new Vector3(100f, 5f, 200f)));
        foreach (float x in new[] { 300f, 600f, 1100f, 1600f, 2100f })
            Assert.False(CityGround.OnHandBuilt(tiles, new Vector3(x, 5f, 100f)));

        // Over a stamping layer the tile keeps its paint; with nothing beneath it floors bare, as any flagged tile.
        var found = CityGround.Resolve(gamez, CityGround.Layout.Parse(LayoutJson), out var census);
        Assert.Null(found[overStamps].Set);
        Assert.Equal(("cblock1", "none"), found[bare]);
        Assert.Equal(("cblock1", "none"), found[alone]);
        Assert.Equal(new[] { overStamps }, census.HandBuilt);
        Assert.Equal(0, census.OtherFrame);
    }

    /// <summary>The shipped layout parses: cblock7's two streets and its square cell, and no floor for a base paint.</summary>
    [Fact]
    public void TheShippedLayoutParses()
    {
        var layout = CityGround.Layout.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C5", "ground_layout.json")));
        var paint = layout.Paints["cblock7"];
        Assert.Equal(new[] { new Vector2(1f, 0f), new Vector2(0f, 1f) }, paint.Streets.Select(s => s.Axis));
        Assert.Equal(0.07031f, paint.Streets[0].Half, 5);
        Assert.Equal(new[] { 0.5f, 0.5f }, paint.Cells.Select(c => c.Origin));
        Assert.Contains(paint.Sets, s => s.Set == "none");
        Assert.Equal(new Vector2(1f, -1f), layout.Paints["cblock3"].Streets[0].Axis);
        Assert.False(layout.Paints.ContainsKey("cblock4"));
        Assert.Equal(256f, layout.TileM);
        Assert.Equal(256f, paint.TileM);
    }

    /// <summary>A layout's <c>tile_m</c> sets its repeat. Ground laid at 128 m per UV unit resolves against a 128 m layout.
    /// Against one that names no repeat, 256 m, it keeps its paint. The cell is taken over the same repeat.</summary>
    [Fact]
    public void GroundResolvesAgainstItsLayoutsRepeat()
    {
        const string paints = """
            "paints": { "resblock1": { "streets": [ { "family": "u", "centre": 0.0, "half": 0.039 }, { "family": "v", "centre": 0.0, "half": 0.039 } ],
                        "cell": { "family": ["u", "v"], "origin": [0.0, 0.0] }, "sets": [ { "set": "resblock1", "on_street": 0.0 } ] } }
            """;
        var gamez = new GameZ();
        gamez.Nodes.Add(new GameZNode { Kind = "World", Name = "world1", Children = { 1 } });
        gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "ground", MeshIndex = 0, Index = 1 });
        gamez.Materials.Add(new GameZMaterial { TextureName = "resblock1.tif" });
        var mesh = new GameZMesh();
        var poly = Quad(mesh, 0, 128f, 0f, 128f, noClutter: false, uvOffset: new Vector2(2f, -1f));
        gamez.Meshes.Add(mesh);
        var at = (gamez.Nodes[1], poly);

        var at128 = CityGround.Layout.Parse($$"""{ "conventions": { "tile_m": 128 }, {{paints}} }""");
        Assert.Equal(128f, at128.Paints["resblock1"].TileM);
        Assert.Equal(("resblock1", "resblock1"), CityGround.Resolve(gamez, at128, out var census)[at]);
        Assert.Equal(0, census.OtherFrame);
        Assert.Equal((1, 2), CityGround.CellOf(at128.Paints["resblock1"], 200f, 300f));

        var at256 = CityGround.Layout.Parse($$"""{ {{paints}} }""");
        Assert.Null(CityGround.Resolve(gamez, at256, out census)[at].Set);
        Assert.Equal(1, census.OtherFrame);
        Assert.Equal((0, 1), CityGround.CellOf(at256.Paints["resblock1"], 200f, 300f));
    }

    /// <summary>The shipped C2 layout repeats every 128 m and floors its residential paints.</summary>
    [Fact]
    public void TheShippedC2LayoutRepeatsEvery128Metres()
    {
        var layout = CityGround.Layout.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C2", "ground_layout.json")));
        Assert.Equal(128f, layout.TileM);
        Assert.All(layout.Paints.Values, p => Assert.Equal(128f, p.TileM));
        Assert.Equal(new[] { new Vector2(1f, 0f), new Vector2(0f, 1f) }, layout.Paints["resblock1"].Streets.Select(s => s.Axis));
        // A transition paint's streets are one family, yet its cell is the tile, so a strip of tiles varies along itself.
        Assert.All(layout.Paints.Values, p => Assert.Equal(2, p.Cells.Count));
    }

    /// <summary>The shipped C2 index names three or four floor images for every paint and set of the shipped layout. Each
    /// image exists beside its layout. The index keeps no lamp pool and paints its streets. One that says nothing keeps the pools and the paint's streets.</summary>
    [Fact]
    public void TheShippedC2IndexFloorsEveryPaintAndKeepsNoLampPools()
    {
        string c2 = Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C2");
        string index = File.ReadAllText(Path.Combine(c2, "ground", "index.json"));
        var files = CityGround.Files(index);
        var layout = CityGround.Layout.Parse(File.ReadAllText(Path.Combine(c2, "ground_layout.json")));
        foreach (var (paint, spec) in layout.Paints)
        {
            foreach (var (set, _) in spec.Sets)
            {
                Assert.InRange(files[$"{paint}-{set}"].Count, 3, 4);
                Assert.All(files[$"{paint}-{set}"], f => Assert.True(File.Exists(Path.Combine(c2, "ground", f))
                    && File.Exists(Path.Combine(c2, "ground", f.Replace(".png.bin", ".json", System.StringComparison.Ordinal))), f));
            }
        }
        Assert.False(CityGround.LampPools(index));
        Assert.True(CityGround.LampPools(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "city_models", "C5", "ground", "index.json"))));
        Assert.True(CityGround.LampPools("""{ "combinations": {} }"""));
        Assert.True(CityGround.PaintsStreets(index));
        Assert.False(CityGround.PaintsStreets("""{ "combinations": {} }"""));
    }

    /// <summary>The floor index names each combination's files in layer order.</summary>
    [Fact]
    public void TheIndexNamesEachCombinationsFiles()
    {
        var files = CityGround.Files("""{ "combinations": { "cblock7-cblock7": { "files": ["a-0.png.bin", "a-1.png.bin"] }, "cblock7-none": { "variants": 0 } } }""");
        Assert.Equal(new[] { "a-0.png.bin", "a-1.png.bin" }, files["cblock7-cblock7"]);
        Assert.False(files.ContainsKey("cblock7-none"));
        Assert.Equal("cblock7", CityGround.Stem("CBLOCK7.tif"));
    }

    // One world node over one mesh of 256 m tiles in the U+X V+Z frame, each overlay 2 cm above what it covers.
    private static GameZ World(out Dictionary<string, GameZPolygon> polys)
    {
        var gamez = new GameZ();
        var world = new GameZNode { Kind = "World", Name = "world1" };
        world.Children.Add(1);
        gamez.Nodes.Add(world);
        gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "ground", MeshIndex = 0, Index = 1 });
        foreach (string t in new[] { "cblock7.tif", "cblock4.tif", "cblock1.tif", "cblock2.tif", "cblock3.tif" })
            gamez.Materials.Add(new GameZMaterial { TextureName = t });
        var mesh = new GameZMesh();
        polys = new Dictionary<string, GameZPolygon>
        {
            ["clear"] = Quad(mesh, 0, 0f, 0f, 256f, noClutter: false, uvOffset: new Vector2(3f, -2f)),
            ["base"] = Quad(mesh, 1, 256f, 0f, 256f, noClutter: false, uvOffset: Vector2.Zero),
            ["over base"] = Quad(mesh, 0, 256f, 0.02f, 256f, noClutter: true, uvOffset: Vector2.Zero),
            ["bare"] = Quad(mesh, 0, 1024f, 0f, 256f, noClutter: true, uvOffset: Vector2.Zero),
            ["flagged base"] = Quad(mesh, 1, 1536f, 0f, 256f, noClutter: true, uvOffset: Vector2.Zero),
            ["over flagged"] = Quad(mesh, 0, 1536f, 0.02f, 256f, noClutter: true, uvOffset: Vector2.Zero),
            ["clear cblock2"] = Quad(mesh, 3, 2048f, 0f, 256f, noClutter: false, uvOffset: Vector2.Zero),
            ["over clear cblock2"] = Quad(mesh, 2, 2048f, 0.02f, 256f, noClutter: true, uvOffset: Vector2.Zero),
            ["45 m"] = Quad(mesh, 0, 4096f, 0f, 45f, noClutter: false, uvOffset: Vector2.Zero),
            ["clear cblock2 b"] = Quad(mesh, 3, 2560f, 0f, 256f, noClutter: false, uvOffset: Vector2.Zero),
            ["turned over clear cblock2"] = Quad(mesh, 2, 2560f, 0.02f, 256f, noClutter: true, uvOffset: new Vector2(4f, 1f), turned: true),
            ["turned clear"] = Quad(mesh, 0, 3072f, 0f, 256f, noClutter: false, uvOffset: Vector2.Zero, turned: true),
            ["turned diagonal"] = Quad(mesh, 4, 3584f, 0f, 256f, noClutter: true, uvOffset: Vector2.Zero, turned: true),
            ["turned bare"] = Quad(mesh, 2, 5120f, 0f, 256f, noClutter: true, uvOffset: Vector2.Zero, turned: true),
        };
        gamez.Meshes.Add(mesh);
        return gamez;
    }

    // A 256 m square at x0, its UVs one unit per `metresPerUv` from world zero, shifted by uvOffset. Turned lays U+Z V-X.
    private static GameZPolygon Quad(GameZMesh mesh, int material, float x0, float y, float metresPerUv, bool noClutter, Vector2 uvOffset, bool turned = false)
    {
        int first = mesh.Vertices.Count;
        var corners = new[] { new Vector3(x0, y, 0f), new Vector3(x0 + 256f, y, 0f), new Vector3(x0 + 256f, y, 256f), new Vector3(x0, y, 256f) };
        var poly = new GameZPolygon { MaterialIndex = material, NoClutter = noClutter, UvCoords = new List<Vector2>() };
        foreach (var c in corners)
        {
            mesh.Vertices.Add(c);
            poly.UvCoords.Add(((turned ? new Vector2(c.Z, -c.X) : new Vector2(c.X, c.Z)) / metresPerUv) + uvOffset);
            poly.VertexIndices.Add(first + poly.VertexIndices.Count);
        }
        mesh.Polygons.Add(poly);
        return poly;
    }
}
