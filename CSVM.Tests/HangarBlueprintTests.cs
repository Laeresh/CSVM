using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.UI.Hangar;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The refit blueprint's engine-free parts (<see cref="Blueprint"/>, <see cref="HangarBlueprint.Edges"/>) and the engine
/// table (<see cref="PlaneEngines"/>). A gun group's two muzzles pin as a pair, the hardpoints split by wing and the
/// engines go through the same view. A plane mod takes its parent's engines unless it names its own.
/// </summary>
public class HangarBlueprintTests
{
    private static readonly string Shipped = Path.Combine(TestData.RepoRoot, "CSVM", "data", "plane_engines.json");

    [Fact]
    public void Pins_PairEachGunGroupsMuzzles_SplitTheHardpointsByWing_AndPutTheEnginesThroughTheView()
    {
        var shot = Shot(Rig(), new[] { new Vector3(0f, 0f, 3f) });

        var pins = shot.Pins(left: 2, right: 1);

        // W1 owns firepoints 7 and 8, W4 firepoints 1 and 2, each muzzle where the view puts its marker.
        Assert.Equal(4, pins.Guns.Count);
        Assert.Equal(new[] { shot.View.Pixel(shot.Markers["firepoint7"]), shot.View.Pixel(shot.Markers["firepoint8"]) }, pins.Guns[0]);
        Assert.Equal(new[] { shot.View.Pixel(shot.Markers["firepoint1"]), shot.View.Pixel(shot.Markers["firepoint2"]) }, pins.Guns[3]);
        Assert.All(pins.Guns, g => Assert.True(g[0].X < g[1].X, "each pair spans both sides of the centreline"));

        // The odd pylons are the model's left wing, left of the middle, the even its right; 2 and 1 open pylons 1, 2 and 5.
        Assert.Equal(new[] { true, false, true, false }, pins.LeftWing.Select(p => p.Fitted));
        Assert.Equal(new[] { true, false, false, false }, pins.RightWing.Select(p => p.Fitted));
        Assert.All(pins.LeftWing, p => Assert.True(p.At.X < 100f));
        Assert.All(pins.RightWing, p => Assert.True(p.At.X > 100f));

        // An engine 3 m aft stands 30 px below the middle; the nose's spot is above the tail's, the left wing's left of the right's.
        Assert.Equal((100f, 80f), Assert.Single(pins.Engines));
        Assert.True(pins.Nose.Y < pins.Tail.Y && pins.LeftArmour.X < pins.RightArmour.X);
        Assert.Equal((100f, 10f), pins.Nose);
    }

    [Fact]
    public void Pins_ForARigShortOfAFirepoint_PinTheOneMuzzleItHas()
    {
        var rig = Rig();
        rig.Remove("firepoint8");

        var pins = Shot(rig, Array.Empty<Vector3>()).Pins(0, 0);

        Assert.Single(pins.Guns[0]);
        Assert.Empty(pins.Engines);
        Assert.All(pins.LeftWing.Concat(pins.RightWing), p => Assert.False(p.Fitted));
    }

    [Fact]
    public void Edges_LineTheCoversRimAndAFacingOrDepthStep_ButNotAGentleTurn()
    {
        // A 10x10 pass: the middle 8x8 covered; its left half faces one way, its right half another, and each row turns
        // a little.
        const int side = 10;
        var pass = new byte[side * side * 4];
        for (int y = 1; y < 9; y++)
        {
            for (int x = 1; x < 9; x++)
            {
                int i = ((y * side) + x) * 4;
                pass[i] = (byte)(x < 5 ? 128 : 128 + HangarBlueprint.FacingStep + 1);
                pass[i + 1] = (byte)(128 + y);
                pass[i + 2] = 50;
                pass[i + 3] = 255;
            }
        }

        var lines = HangarBlueprint.Edges(pass, side, side);
        bool Lit(int x, int y) => lines[(((y * side) + x) * 4) + 3] == 255;

        Assert.True(Lit(1, 1) && Lit(8, 8), "the rim of the cover");
        Assert.True(Lit(4, 4) && Lit(5, 4), "the crease, two pixels wide");
        Assert.False(Lit(3, 4), "a gentle turn down the left half");
        Assert.False(Lit(0, 0), "the clear ground");

        // A step in depth draws a line too.
        pass[(((6 * side) + 2) * 4) + 2] = 50 + HangarBlueprint.DepthStep + 1;
        Assert.True(HangarBlueprint.Edges(pass, side, side)[((((6 * side) + 2) * 4) + 3)] == 255);
        Assert.Equal(255, lines[(((1 * side) + 1) * 4) + 0]);
    }

    [Fact]
    public void Edges_OfATwiceSizedPass_ShrinkToThePicture_WithAPartlyCoveredPixelHalfOpaque()
    {
        // An 8x8 pass covered left of column 6: the rim at column 5 is drawn four pass pixels wide, columns 5 to 7.
        const int side = 8;
        var pass = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                pass[(((y * side) + x) * 4) + 3] = 255;
            }
        }

        var lines = HangarBlueprint.Edges(pass, side, side, scale: 2);
        int Alpha(int x, int y) => lines[(((y * 4) + x) * 4) + 3];

        // A 4x4 picture: its column 2 holds pass columns 4 and 5, half of them line; column 3 is all line, white.
        Assert.Equal(4 * 4 * 4, lines.Length);
        Assert.All(Enumerable.Range(0, 4), y => Assert.Equal((0, 127, 255), (Alpha(1, y), Alpha(2, y), Alpha(3, y))));
        Assert.Equal(255, lines[((1 * 4) + 3) * 4]);
    }

    [Fact]
    public void TheEngineTable_NamesEveryStockAirframe_WithThePushersEnginesAft()
    {
        var table = PlaneEngines.Parse(File.ReadAllBytes(Shipped));

        Assert.Equal(StockAirframes.Nodes.OrderBy(n => n, StringComparer.Ordinal), table.Planes.Keys.OrderBy(n => n, StringComparer.Ordinal));
        foreach (string pusher in new[] { "player_bhawk", "player_pfighter", "player_fbrand", "player_peacemaker" })
        {
            Assert.All(table.Of(pusher), e => Assert.True(e.Z > 0f, pusher));
        }

        Assert.All(table.Of("player_fury"), e => Assert.True(e.Z < 0f));
        Assert.Equal(3, table.Of("player_warhawk").Count);
        Assert.Equal(2, table.Of("player_kestrel").Count);
        Assert.Empty(table.Of("player_unknown"));
    }

    [Fact]
    public void AModPlane_TakesItsParentsEngines_UnlessItsDefinitionNamesItsOwn()
    {
        string root = TestData.TempDir();
        Mod(root, "pusher", """{ "kind_of": "player_bhawk" }""");
        Mod(root, "tractor", """{ "kind_of": "player_bhawk", "engines": [[0.5, 0, -2.5], [-0.5, 0, -2.5]] }""");
        Mod(root, "broken", """{ "kind_of": "player_bhawk", "engines": [[0, 0]] }""");
        var mods = ModPlanes.Open(root);
        var table = PlaneEngines.Parse(File.ReadAllBytes(Shipped));

        Assert.Equal(table.Of("player_bhawk"), table.For("pusher", mods));
        Assert.Equal(new[] { new Vector3(0.5f, 0f, -2.5f), new Vector3(-0.5f, 0f, -2.5f) }, table.For("tractor", mods));
        Assert.Equal(table.Of("player_fury"), table.For("player_fury", mods));
        Assert.Contains("engines", Assert.Single(mods.Skipped).Reason, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => PlaneEngines.Parse("""{ "planes": { "player_fury": [[0, 0, "x"]] } }"""u8.ToArray()));
    }

    // A mirrored rig: firepoints in left and right pairs, the odd pylons to port outboard to inboard, the even to starboard.
    private static Dictionary<string, Vector3> Rig()
    {
        var rig = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        for (int n = 1; n <= 8; n++)
        {
            float side = n % 2 == 1 ? -1f : 1f, reach = 5f - ((n - 1) / 2);
            rig[$"firepoint{n}"] = new Vector3(side * reach * 0.8f, 0f, -1f);
            rig[$"pylon{n}"] = new Vector3(side * reach, 0f, 1f);
        }

        return rig;
    }

    // A 200 by 100 picture at 10 px a metre about the plane's origin, over an 8 m long, 12 m wide model.
    private static Blueprint Shot(Dictionary<string, Vector3> rig, IReadOnlyList<Vector3> engines) =>
        new(null, new BlueprintView(0f, 0f, 10f, 200, 100), rig, new Aabb(new Vector3(-6f, -1f, -4f), new Vector3(12f, 2f, 8f)), engines);

    private static void Mod(string root, string id, string json)
    {
        string folder = Path.Combine(ModPlanes.FolderIn(root), id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plane.json"), json);
        File.WriteAllText(Path.Combine(folder, "plane.glb"), "glb");
    }
}
