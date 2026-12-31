using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Vegetation;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The hangar floors the Rich vegetation keeps off (<see cref="HangarFootprints"/>): which nodes are hangars, their
/// hull and the point test.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class HangarFootprintsTests
{
    /// <summary>A rearm base building and a numbered flag base are hangars; the flag and the rearm node are not.</summary>
    [Fact]
    public void HangarsAreTheRearmAndFlagBases()
    {
        Assert.True(HangarFootprints.IsHangar("rabaset1"));
        Assert.True(HangarFootprints.IsHangar("CTF_2"));
        Assert.False(HangarFootprints.IsHangar("ctf_"));
        Assert.False(HangarFootprints.IsHangar("cs_flag_1"));
        Assert.False(HangarFootprints.IsHangar("rearm_node_1"));
        Assert.False(HangarFootprints.IsHangar("ctf_1x"));
    }

    /// <summary>The hull drops interior and collinear points and runs counter-clockwise.</summary>
    [Fact]
    public void HullKeepsTheOutlineCounterClockwise()
    {
        var hull = HangarFootprints.Hull(new[]
        {
            new Vector2(0, 0), new Vector2(10, 0), new Vector2(5, 0), new Vector2(10, 4), new Vector2(0, 4), new Vector2(3, 2), new Vector2(0, 4),
        });
        Assert.Equal(4, hull.Length);
        float area = 0f;
        for (int i = 0; i < hull.Length; i++)
            area += hull[i].Cross(hull[(i + 1) % hull.Length]);
        Assert.Equal(80f, area, 3);
        Assert.Empty(HangarFootprints.Hull(new[] { new Vector2(0, 0), new Vector2(1, 1), new Vector2(2, 2) }));
    }

    /// <summary>A point inside covers, one outside does not unless the margin reaches it, and a negative margin shrinks it.</summary>
    [Fact]
    public void CoversInsideAndWithinTheMargin()
    {
        var floors = new HangarFootprints(new[] { HangarFootprints.Hull(new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 4), new Vector2(0, 4) }) });
        Assert.True(floors.Covers(5f, 2f));
        Assert.True(floors.Covers(new Vector3(9.9f, 50f, 0.1f)));
        Assert.False(floors.Covers(11f, 2f));
        Assert.True(floors.Covers(11f, 2f, 1.5f));
        Assert.False(floors.Covers(0.05f, 2f, -0.1f));
        Assert.False(HangarFootprints.None.Covers(5f, 2f));
        Assert.Equal(6, floors.Triangles.Count);
    }

    /// <summary>A hangar stands when it and every ancestor are on: a script switch on its group or its island takes it.</summary>
    [Fact]
    public void AHangarStandsWhenItAndEveryAncestorAreOn()
    {
        var gamez = MissionSetupTests.World();
        Assert.Equal((true, true), Standing(HangarFootprints.Of(gamez)));
        Assert.Equal((false, true), Standing(HangarFootprints.Of(gamez, MissionSetupTests.Script("FindNode base", "NodeSetActive off"))));
        Assert.Equal((true, false), Standing(HangarFootprints.Of(gamez, MissionSetupTests.Script("DeleteTree island"))));
        Assert.Equal((true, true), Standing(HangarFootprints.Of(gamez, MissionSetupTests.Script("FindNode base", "NodeSetActive off", "FindNode base", "NodeSetActive on"))));
    }

    /// <summary>With no script switch a node reads its built switch. An area toggle switches on a hangar its build left
    /// off. A hangar never built does not stand.</summary>
    [Fact]
    public void AnAreaToggleStandsAHangarItsBuildLeftOff()
    {
        var gamez = MissionSetupTests.World();
        var built = Enumerable.Range(0, 6).ToDictionary(i => i, i => i != 4);
        Assert.Equal((true, false), Standing(HangarFootprints.Of(gamez, null, built)));
        var setup = MissionSetupTests.Script($"WorldPartitionSetActive on {MissionSetupTests.CellZero}");
        setup.BindPartitions(gamez);
        Assert.Equal((true, true), Standing(HangarFootprints.Of(gamez, setup, built)));
        built.Remove(5);
        Assert.Equal((true, false), Standing(HangarFootprints.Of(gamez, setup, built)));
    }

    /// <summary>A script switch on an ancestor the world never built reaches nothing, as in the bootstrap, so the hangar
    /// under it still stands. Read with no built world, the same switch takes it.</summary>
    [Fact]
    public void ASwitchOnAnAncestorNeverBuiltLeavesTheHangarStanding()
    {
        var gamez = MissionSetupTests.World();
        var setup = MissionSetupTests.Script("FindNode base", "NodeSetActive off");
        var built = Enumerable.Range(0, 6).Where(i => i != 1).ToDictionary(i => i, _ => true);
        Assert.Equal((true, true), Standing(HangarFootprints.Of(gamez, setup, built)));
        Assert.Equal((false, true), Standing(HangarFootprints.Of(gamez, setup)));
    }

    /// <summary>A crown stands only where its reach, its scale times its shape's, misses every floor.</summary>
    [Fact]
    public void ACrownStandsOnlyWhereItsReachMissesEveryFloor()
    {
        var floors = new HangarFootprints(new[] { HangarFootprints.Hull(new[] { new Vector2(0, 0), new Vector2(10, 0), new Vector2(10, 4), new Vector2(0, 4) }) });
        var at = new Vector3(12f, 30f, 2f);
        var crowns = new[]
        {
            new CanopyClumps.NearCrown(at, 1f, false, Colors.White, 0),
            new CanopyClumps.NearCrown(at, 2f, false, Colors.White, 0),
            new CanopyClumps.NearCrown(at, 1f, false, Colors.White, 1),
        };
        Assert.Equal(new[] { crowns[0] }, CanopyClumps.OffHangars(crowns, new[] { 1.5f, 3f }, floors));
    }

    /// <summary>Inside a 5 m clearance a plant 4.9 m off a building, past its own reach, is dropped and one 5.1 m off stands.
    /// That holds for a ground cover card at its foot, along an edge and off a corner, a stamp and a crown.</summary>
    [Theory]
    [InlineData(4.9f, true)]
    [InlineData(5.1f, false)]
    public void TheClearanceRingsABuilding(float off, bool dropped)
    {
        var building = new HangarFootprints(System.Array.Empty<Vector2[]>(), new[] { Floor(0f) }, clearance: 5f);
        Assert.Equal(dropped, building.Covers(10f + off, 2f));
        var corner = new Vector2(10f, 4f) + (Vector2.One.Normalized() * off);
        Assert.Equal(dropped, building.Covers(corner.X, corner.Y));
        Assert.Equal(dropped, building.Covers(new Vector3(11.5f + off, 30f, 2f), 1.5f));
        var crown = new CanopyClumps.NearCrown(new Vector3(13f + off, 30f, 2f), 1f, false, Colors.White, 0);
        Assert.Equal(dropped, CanopyClumps.OffHangars(new[] { crown }, new[] { 3f }, building).Count == 0);
    }

    /// <summary>The shells cut the clearance out, plus the overlays' half-metre reach. A sliver 4.9 m off the building is
    /// cut away and one 5.7 m off stays. The cut reads only the footprints near the piece.</summary>
    [Theory]
    [InlineData(4.9f, 0)]
    [InlineData(5.7f, 1)]
    public void TheShellsCutTheClearance(float off, int kept)
    {
        var building = new HangarFootprints(System.Array.Empty<Vector2[]>(), new[] { Floor(0f), Floor(1000f) }, clearance: 5f);
        Vector3 a = new(10f + off, 0f, 1f), b = new(10.05f + off, 0f, 1f), c = new(10f + off, 0f, 1.5f);
        var near = building.TrianglesNear(new Vector2(a.X - 1f, 0f), new Vector2(b.X + 1f, 2f));
        Assert.Equal(building.Triangles.Count / 2, near.Count);
        Assert.Equal(kept, GroundCoverShells.KeepOff(new[] { Vector3.Right, Vector3.Up, Vector3.Back }, a, b, c, near, anyHeight: true).Count);
    }

    /// <summary>A listed building stands by the hangars' rule and clears one hull per connected piece of its mesh. A village
    /// in one mesh clears each house, not the ground between. The hangars stay the head of the outlines.</summary>
    [Fact]
    public void ABuildingClearsEachPieceOfItsMesh()
    {
        var gamez = MissionSetupTests.World();
        gamez.Nodes[1].Children.Add(6);
        gamez.Nodes.Add(new GameZNode { Kind = "Object3d", Name = "town_buildings", Index = 6, MeshIndex = 2 });
        var town = new GameZMesh();
        foreach (float x in new[] { 50f, 60f })
        {
            int at = town.Vertices.Count;
            town.Vertices.AddRange(new[] { new Vector3(x, 0f, 0f), new Vector3(x + 4f, 0f, 0f), new Vector3(x + 4f, 3f, 4f), new Vector3(x, 3f, 4f) });
            var quad = new GameZPolygon();
            quad.VertexIndices.AddRange(new[] { at, at + 1, at + 2, at + 3 });
            town.Polygons.Add(quad);
        }
        gamez.Meshes.Add(town);
        var listed = new VegetationEntry { Buildings = new[] { "town_b*" } };

        var floors = HangarFootprints.Of(gamez, isBuilding: listed.IsBuilding, clearance: 5f);
        Assert.Equal(2, floors.HangarOutlines.Count);
        Assert.Equal(4, floors.Outlines.Count);
        Assert.True(floors.Covers(66.9f, 2f));
        Assert.False(floors.Covers(59f, 12f));
        Assert.Equal(1, HangarFootprints.Of(gamez, MissionSetupTests.Script("FindNode base", "NodeSetActive off"), isBuilding: listed.IsBuilding).Outlines.Count);
        Assert.Equal(2, HangarFootprints.Of(gamez).Outlines.Count);
    }

    /// <summary>A stood model clears one hull a mesh, its open middle with it. The hull kept for the next copy is turned and
    /// moved with it, and a pitched copy takes its own.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.2f)]
    public void AStoodModelClearsOneHull(float pitch)
    {
        var shed = new GameZMesh();
        foreach (var at in new[] { new Vector3(0f, 0f, 0f), new Vector3(20f, 4f, 0f), new Vector3(0f, 0f, 10f) })
        {
            int first = shed.Vertices.Count;
            shed.Vertices.AddRange(new[] { at, at + new Vector3(2f, 0f, 0f), at + new Vector3(2f, 0f, 2f), at + new Vector3(0f, 0f, 2f) });
            var floor = new GameZPolygon();
            floor.VertexIndices.AddRange(new[] { first, first + 1, first + 2, first + 3 });
            shed.Polygons.Add(floor);
        }
        var known = new Dictionary<GameZMesh, Vector2[]>();
        HangarFootprints.Whole(shed, Transform3D.Identity, known);
        var xf = new Transform3D(new Basis(Vector3.Up, 0.7f) * new Basis(Vector3.Back, pitch), new Vector3(100f, 5f, -40f));
        var hull = HangarFootprints.Whole(shed, xf, known);
        var expected = HangarFootprints.Hull(shed.Vertices.Select(v => xf * v).Select(p => new Vector2(p.X, p.Z)));
        // Rounding may leave a corner on a straight side out of either, so each holds the other's corners.
        HangarFootprints Floor(Vector2[] outline) => new(System.Array.Empty<Vector2[]>(), new[] { outline });
        Assert.All(expected, v => Assert.True(Floor(hull).Covers(v.X, v.Y, 0.001f)));
        Assert.All(hull, v => Assert.True(Floor(expected).Covers(v.X, v.Y, 0.001f)));
        Assert.True(Floor(hull).Covers(xf * new Vector3(6f, 0f, 5f)));
    }

    /// <summary>A pole, a piece that is a line in XZ, keeps a hull 0.5 m wide, so its clearance still rings it. A helper
    /// vertex no polygon draws is no piece.</summary>
    [Fact]
    public void APoleKeepsAHull()
    {
        var pole = new GameZMesh();
        pole.Vertices.AddRange(new[] { new Vector3(10f, 0f, 10f), new Vector3(10f, 5f, 10f), new Vector3(10f, 5f, 10.1f), new Vector3(40f, 0f, 40f) });
        var side = new GameZPolygon();
        side.VertexIndices.AddRange(new[] { 0, 1, 2 });
        pole.Polygons.Add(side);
        var floors = new HangarFootprints(System.Array.Empty<Vector2[]>(), HangarFootprints.Pieces(pole, Transform3D.Identity), 5f);
        Assert.Single(floors.Outlines);
        Assert.True(floors.Covers(14.9f, 10f));
        Assert.False(floors.Covers(15.6f, 10f));
    }

    /// <summary>A building is a listed name, or a listed prefix ending in <c>*</c>, ignoring case.</summary>
    [Fact]
    public void ABuildingIsAListedNameOrPrefix()
    {
        var names = new[] { "grasshut", "g_tower*" };
        Assert.True(HangarFootprints.IsBuilding("GrassHut", names));
        Assert.False(HangarFootprints.IsBuilding("grasshut1", names));
        Assert.True(HangarFootprints.IsBuilding("g_tower7", names));
        Assert.False(HangarFootprints.IsBuilding("tower", names));
    }

    // A 10 x 4 m floor x metres along x.
    private static Vector2[] Floor(float x) =>
        HangarFootprints.Hull(new[] { new Vector2(x, 0), new Vector2(x + 10, 0), new Vector2(x + 10, 4), new Vector2(x, 4) });

    // Whether the fixture's rabaset1 floor (at the origin) and ctf_1 floor (20 m along x) stand.
    private static (bool Rearm, bool Flag) Standing(HangarFootprints floors) => (floors.Covers(5f, 2f), floors.Covers(25f, 2f));
}
