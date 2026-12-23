using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>Saves whose writer hung the left wing's cells on odd pylons and the right wing's on even
/// ones. They load with the counts and rockets stored in them, each rocket on its cell's own pylon.
/// The files are as written, less their whitespace.</summary>
public class SavedHardpointTests
{
    private const string Hoplite = """
        {"version":2,"name":"Old Hoplite","airframe":0,"engine":1,"armour":{"nose":0,"tail":0,"leftWing":0,"rightWing":0},
        "guns":[{"calibre":0,"twin":true},{"calibre":null,"twin":false},{"calibre":null,"twin":false},{"calibre":null,"twin":false}],
        "hardpoints":{"leftWing":2,"rightWing":0},"paint":{"pattern":0,"colours":[0,0,0],"shades":[0,0,0],"decals":[-1,-1,-1]},
        "loadout":{"ammo":[-1,-1,-1,-1],"ordnance":[3,5,0,0,0,0,0,0]}}
        """;

    private const string Warhawk = """
        {"version":2,"name":"Old Warhawk","airframe":10,"engine":1,"armour":{"nose":0,"tail":0,"leftWing":0,"rightWing":0},
        "guns":[{"calibre":null,"twin":false},{"calibre":null,"twin":false},{"calibre":null,"twin":false},{"calibre":null,"twin":false}],
        "hardpoints":{"leftWing":2,"rightWing":2},"paint":{"pattern":0,"colours":[0,0,0],"shades":[0,0,0],"decals":[-1,-1,-1]},
        "loadout":{"ammo":[-1,-1,-1,-1],"ordnance":[3,5,0,0,2,4,0,0]}}
        """;

    private const string Profile = """
        {"version":3,"name":"Zachary","funds":0,"selectedPlane":0,"wingmanPlane":1,"missionsCompleted":0,"memento":"","planes":[
        {"name":"Stock Hoplite","airframe":0,"ammo":[0,0,0,0],"ordnance":[3,0,0,0,5,0,0,0],"special":false},
        {"name":"Stock Firebrand","airframe":6,"ammo":[0,0,0,0],"ordnance":[3,5,2,0,4,3,5,0],"special":false}],
        "grantedAircraft":[],"missionResults":[],"persistLog":[]}
        """;

    private const string CareerPlane = """
        {"build":{"version":2,"name":"Plane 1","airframe":5,"engine":1,"armour":{"nose":5,"tail":5,"leftWing":5,"rightWing":5},
        "guns":[{"calibre":null,"twin":false},{"calibre":null,"twin":false},{"calibre":null,"twin":false},{"calibre":null,"twin":false}],
        "hardpoints":{"leftWing":2,"rightWing":1},"paint":{"pattern":4,"colours":[1,26,26],"shades":[8,0,9],"decals":[40,8,7]}},
        "zoneDamage":[6,6,6,6],"damagedParts":0,"sorties":0,"kills":0,"rockets":["wep_06","wep_07",null,null,"wep_08",null,null,null]}
        """;

    private static readonly StockLoadouts Stock =
        StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));

    // The left wing's cells 0 and 1 fly on pylons 1 and 2. The four of a two-a-wing build fly on 1, 2, 5 and 6.
    [Theory]
    [InlineData(Hoplite, "1:wep_07 2:wep_09")]
    [InlineData(Warhawk, "1:wep_07 2:wep_09 5:wep_06 6:wep_08")]
    public void ASavedCustomPlaneKeepsItsRockets(string json, string flown)
    {
        var plane = CustomPlaneStore.Deserialize(json)!;

        Assert.Equal(flown, Flown(CampaignLoadout.For(plane, Stock), plane));
    }

    [Fact]
    public void ASavedCampaignFitFliesEveryPickItHolds()
    {
        var planes = CampaignProfileStore.Deserialize(Profile)!.Planes;

        Assert.Equal("1:wep_07 5:wep_09", Fit(CampaignLoadout.For(planes[0], Stock).ApplyTo(Stock.For("pautogyro")!)));
        Assert.Equal(
            "1:wep_07 2:wep_09 3:wep_06 5:wep_08 6:wep_07 7:wep_09",
            Fit(CampaignLoadout.For(planes[1], Stock).ApplyTo(Stock.For("pfirebrand")!)));
    }

    [Fact]
    public void ASavedCareerPlaneKeepsItsRockets()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var career = new CareerFeature(() => store, newSeed: () => 7);
        Assert.True(career.Start("Old Gang"));
        var save = JsonNode.Parse(CareerStore.Serialize(career.Current!))!;
        save["planes"]![0] = JsonNode.Parse(CareerPlane);

        var plane = CareerStore.Deserialize(save.ToJsonString())!.Planes[0];
        var loads = plane.Rockets.Select(r => r == null ? (RocketLoad?)null : new RocketLoad(r, 1)).ToArray();

        Assert.Equal((2, 1), (plane.Build.LeftHardpoints, plane.Build.RightHardpoints));
        Assert.Equal("1:wep_06 2:wep_07 5:wep_08", Flown(new SeatOrder(0, Array.Empty<GunLoad?>(), loads, default!).Fit(), plane.Build));
    }

    private static string Flown(LoadoutChoice fit, CustomPlaneDef plane) =>
        Fit(fit.ApplyTo(CustomPlaneBuild.LoadoutFor(plane, Stock.ForModel(StockAirframes.Node(plane.Airframe))!)));

    private static string Fit(LoadoutDef def) => string.Join(" ", Enumerable.Range(1, LoadoutChoice.MaxPylon)
        .Where(p => Loadout.Hangs(def.Hardpoints, p))
        .Select(p => $"{p}:{def.Hardpoints!.Stock[Array.IndexOf(Loadout.PylonFillOrder, p)]}"));
}
