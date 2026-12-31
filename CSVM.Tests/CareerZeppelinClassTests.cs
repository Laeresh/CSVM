using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Session.World;
using Xunit;

namespace CSVM.Tests;

/// <summary>The gang's zeppelin class. A career starts on Echo, whose figures are the module rows' own. Another class
/// scales the hangar deck, the cargo hold and a trip's days by its reserve, lift and speed. The shipyard sells a class at
/// its size class's price, and the save keeps the class, an older or unknown one reading as Echo.</summary>
public class CareerZeppelinClassTests
{
    private static readonly int[] Levels = { 1, 2, 3 };

    [Fact]
    public void ANewCareer_IsOnEcho_WhoseFiguresAreTheRowsAtEveryLevel()
    {
        var state = Gang();
        Assert.Equal("echo", state.Zeppelin.Class);
        Assert.Equal(new[] { 3, 5, 8 }, Levels.Select(state.Zeppelin.HangarDeckCapAt));
        Assert.Equal(new[] { 4, 8, 14 }, Levels.Select(state.Zeppelin.CargoHoldCapAt));
        Assert.Equal(new[] { 1.0, 0.85, 0.7 }, Levels.Select(state.Zeppelin.EngineDaysFactorAt));
        Assert.Equal((3, 4, 1.0), (state.Zeppelin.HangarDeckCap, state.Zeppelin.CargoHoldCap, state.Zeppelin.TravelDaysFactor));
    }

    [Fact]
    public void AnotherClass_ScalesEachRowByItsFigureOverEchos()
    {
        var state = Gang();
        state.Zeppelin.Class = "chicago";

        // Reserve 48 over 9, lift 240 over 140, speed 34 over 18.
        Assert.Equal(new[] { 16, 27, 43 }, Levels.Select(state.Zeppelin.HangarDeckCapAt));
        Assert.Equal(new[] { 7, 14, 24 }, Levels.Select(state.Zeppelin.CargoHoldCapAt));
        Assert.Equal(new[] { 1.889, 1.606, 1.322 }, Levels.Select(l => System.Math.Round(state.Zeppelin.EngineDaysFactorAt(l), 3)));
        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, 2);
        Assert.Equal(27, state.Zeppelin.HangarDeckCap);
    }

    [Fact]
    public void BuyingAClass_ChargesItsSizeClassPrice_AndSetsTheClass()
    {
        var state = Gang(cash: 200_000);
        Assert.Equal("No shipyard at this port", state.Zeppelin.ClassRefusal("chicago"));
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal("Owned", state.Zeppelin.ClassRefusal("echo"));
        Assert.False(state.Zeppelin.BuyClass("echo"));
        Assert.Equal(150_000, state.Zeppelin.ClassPrice("chicago"));
        string name = state.Zeppelin.ClassesOnOffer.First(c => state.Zeppelin.ClassPrice(c) <= 200_000);

        Assert.True(state.Zeppelin.BuyClass(name));

        Assert.Equal(name, state.Zeppelin.Class);
        Assert.Equal(200_000 - state.Zeppelin.ClassPrice(name), state.Ledger.Cash);
        Assert.Equal("Not enough cash", state.Zeppelin.ClassRefusal("imperial"));
        // Legacy's own price puts it under the Large Stonewall, though it is Extra Large.
        Assert.Equal(120_000, state.Zeppelin.ClassPrice("legacy"));
        Assert.Equal(new[] { "echo", "ridgerunner", "san_jacinto", "sealth", "legacy", "chicago", "kyritz", "paladin", "river", "stonewall", "zephir", "zodiac", "imperial" }, Zeppelin.ClassesForSale);
    }

    [Fact]
    public void AShipyard_SellsThreeClassesAWeek_AndEveryClassInTime()
    {
        var state = Gang(cash: 1_000_000);
        Assert.Empty(state.Zeppelin.ClassesOnOffer);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        var first = state.Zeppelin.ClassesOnOffer;
        Assert.Equal(first, state.Zeppelin.ClassesOnOffer);
        string missing = Zeppelin.ClassesForSale.First(c => c != "echo" && !first.Contains(c));
        Assert.False(state.Zeppelin.BuyClass(missing));

        var seen = new HashSet<string>();
        for (int week = 0; week < 30; week++)
        {
            var offer = state.Zeppelin.ClassesOnOffer;
            Assert.Equal(3, offer.Count);
            seen.UnionWith(offer);
            state.AdvanceDays(CareerTunes.DaysPerWeek);
        }

        Assert.Equal(Zeppelin.ClassesForSale.Where(c => c != "echo").ToHashSet(), seen);
    }

    [Fact]
    public void TheSave_RoundTripsTheClass_AndAnOlderOrUnknownOneReadsAsEcho()
    {
        var state = Gang();
        state.Zeppelin.Class = "stonewall";
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal("stonewall", loaded.Zeppelin.Class);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        var json = JsonNode.Parse(text)!.AsObject();
        json["zeppelin"]!.AsObject().Remove("class");
        Assert.Equal("echo", CareerStore.Deserialize(json.ToJsonString())!.Zeppelin.Class);
        json["zeppelin"]!["class"] = "hindenburg";
        Assert.Equal("echo", CareerStore.Deserialize(json.ToJsonString())!.Zeppelin.Class);
    }

    [Fact]
    public void TheSave_RoundTripsTheLivery_AndAnOlderOrUnknownOneReadsAsTheGangsOwn()
    {
        var state = Gang();
        Assert.Equal(CargoHull.Gang.Id, state.Zeppelin.Livery);
        Assert.False(state.Zeppelin.PickLivery("no-such-faction"));
        Assert.True(state.Zeppelin.PickLivery("black-hat"));
        Assert.Equal("black-hat", CargoHull.Wearing(state.Zeppelin.Livery).Id);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal("black-hat", loaded.Zeppelin.Livery);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        var json = JsonNode.Parse(text)!.AsObject();
        json["zeppelin"]!.AsObject().Remove("livery");
        Assert.Same(CargoHull.Gang, CargoHull.Wearing(CareerStore.Deserialize(json.ToJsonString())!.Zeppelin.Livery));
        json["zeppelin"]!["livery"] = "no-such-faction";
        Assert.Equal(CargoHull.Gang.Id, CareerStore.Deserialize(json.ToJsonString())!.Zeppelin.Livery);
    }

    [Fact]
    public void BuyingWires_ChargesTheirPriceOnce_AndTheSaveKeepsThem_AnOlderSaveReadingAsNotFitted()
    {
        var state = Gang(cash: 25_000);
        Assert.False(state.Zeppelin.Wires);
        Assert.Equal("No shipyard at this port", state.Zeppelin.WiresRefusal());
        Assert.True(state.Voyage.MoorAt("hollywood"));
        string old = CareerStore.Serialize(state);
        Assert.DoesNotContain("\"wires\"", old, System.StringComparison.Ordinal);

        Assert.True(state.Zeppelin.BuyWires());
        Assert.Equal(25_000 - state.Tunes.Travel.ZeppelinWiresPrice, state.Ledger.Cash);
        Assert.Equal("Owned", state.Zeppelin.WiresRefusal());
        Assert.False(state.Zeppelin.BuyWires());
        Assert.Equal(25_000 - state.Tunes.Travel.ZeppelinWiresPrice, state.Ledger.Cash);

        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.True(loaded.Zeppelin.Wires);
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.False(CareerStore.Deserialize(old)!.Zeppelin.Wires);
    }

    [Fact]
    public void ThePaintJob_IsOneOfTheLiverysKind_ANewLiveryResetsIt_AndTheSaveKeepsIt()
    {
        var state = Gang();
        state.Zeppelin.Class = "imperial";
        Assert.True(state.Zeppelin.PickLivery("russian"));
        Assert.Equal(new[] { "imperial", "caledonia", "worker" }, state.Zeppelin.PaintJobs);
        Assert.False(state.Zeppelin.PickPaint("bullrun"));
        Assert.True(state.Zeppelin.PickPaint("caledonia"));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal("caledonia", loaded.Zeppelin.Paint);
        Assert.Equal(text, CareerStore.Serialize(loaded));
        var json = JsonNode.Parse(text)!.AsObject();
        json["zeppelin"]!.AsObject().Remove("paint");
        Assert.Null(CareerStore.Deserialize(json.ToJsonString())!.Zeppelin.Paint);

        Assert.True(state.Zeppelin.PickLivery("russian"));
        Assert.Equal("caledonia", state.Zeppelin.Paint);
        Assert.True(state.Zeppelin.PickLivery("black-hat"));
        Assert.Null(state.Zeppelin.Paint);
        Assert.Empty(state.Zeppelin.PaintJobs);
    }

    [Fact]
    public void AHull_WearsItsNamedPaintJob_ElseItsOwnersOwn_ElseOneDrawnTheSameEveryTime()
    {
        var imperial = ZeppelinCatalogue.Shipped.Classes["imperial"];
        var russian = Factions.Shipped.Of("russian")!;
        var british = Factions.Shipped.Of("british")!;
        Assert.Equal(("imperial_mask_nation_worker", (string?)"worker"), CargoHull.PaintJob(imperial, russian, "hull"));
        Assert.Equal(("imperial_mask_nation_caledonia", (string?)"caledonia"), CargoHull.PaintJob(imperial, russian, "hull", "caledonia"));
        Assert.Equal(("imperial_mask_nation", (string?)"imperial"), CargoHull.PaintJob(imperial, british, "hull", seeded: false));
        var drawn = Enumerable.Range(0, 60).Select(i => CargoHull.PaintJob(imperial, british, $"hull{i}").Mask).ToList();
        Assert.Equal(drawn, Enumerable.Range(0, 60).Select(i => CargoHull.PaintJob(imperial, british, $"hull{i}").Mask));
        Assert.Equal(3, drawn.Distinct().Count());
        // Wear is drawn the same way, within its owner's kind and the class's role.
        (int Least, int Most) Worn(string cls, string id)
        {
            var each = Enumerable.Range(0, 60).Select(i => CargoHull.Wear(ZeppelinCatalogue.Shipped.Classes[cls], Factions.Shipped.Of(id), $"hull{i}")).ToList();
            return (each.Min(), each.Max());
        }

        Assert.Equal(((0, 1), (1, 2), (2, 3)), (Worn("imperial", "british"), Worn("chicago", "hughes-aviation"), Worn("chicago", "black-hat")));
        // A wired class strings its wires on most military and pirate hulls and few freighters.
        int Wired(string id) => Enumerable.Range(0, 100).Count(i => CargoHull.Strung(ZeppelinCatalogue.Shipped.Classes["kyritz"], Factions.Shipped.Of(id), $"hull{i}"));
        Assert.InRange(Wired("black-hat"), 55, 85);
        Assert.InRange(Wired("hughes-aviation"), 8, 32);
        Assert.True(CargoHull.Strung(ZeppelinCatalogue.Shipped.Classes["kyritz"], null, "hull"));
        Assert.Equal(("echo_mask_security", (string?)null), CargoHull.PaintJob(ZeppelinCatalogue.Shipped.Classes["echo"], Factions.Shipped.Of("sacred-trust")!, "hull"));
    }

    [Fact]
    public void TheLiveries_AreTheGangsOwnThenEveryPaintedFaction_EachOnce()
    {
        var liveries = Zeppelin.Liveries;
        Assert.Same(CargoHull.Gang, liveries[0]);
        Assert.Equal(Factions.Shipped.All.Count(f => f.Kind != FactionKind.Broker) + 1, liveries.Count);
        Assert.Equal(liveries.Count, liveries.Select(f => f.Id).Distinct().Count());
    }

    private static CareerState Gang(int cash = 6000)
    {
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        brigand.Guns[0] = new GunChoice(3, false);
        return CareerState.New("Class Gang", 0x2E_9A, new[] { brigand }, new CareerTunes { StartingCash = cash });
    }
}
