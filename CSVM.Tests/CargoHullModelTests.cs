using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Session.World;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's cargo hull (<c>cargo_hull.py</c>), read off its file without the engine.</summary>
[Trait("Tier", "Quick")]
public class CargoHullModelTests
{
    private const string Name = "cargo_hull";

    private static readonly string[] Layouts = { "nation", "corporation", "security", "pirate" };

    private static readonly ZeppelinClass Cargo = Class(Name);

    /// <summary>Every shipped faction resolves to three hull colours and a logo decal of the hangar's set.</summary>
    [Fact]
    public void EveryFactionHasAHullLivery()
    {
        var tables = CSVM.Flight.Hangar.HangarPaintTables.Default;
        Assert.Equal(19, CSVM.Session.Career.Factions.Shipped.All.Count(f => f.Kind != CSVM.Session.Career.FactionKind.Broker));
        foreach (var faction in CSVM.Session.Career.Factions.Shipped.All.Where(f => f.Kind != CSVM.Session.Career.FactionKind.Broker))
        {
            var livery = CSVM.Session.Career.CargoHull.Livery(faction, tables);
            Assert.True(livery is { Colours.Length: 3 }, faction.Id);
            Assert.InRange(livery!.Value.Logo, 0, CSVM.Flight.Hangar.HangarPaintTables.DecalCount - 1);
        }
    }

    /// <summary>A seed always gives the same fittings; over many seeds every crane flies and about one hull in four is decked.</summary>
    [Fact]
    public void ASeedPicksItsCraneAndDeck()
    {
        var drawn = Enumerable.Range(0, 400).Select(i => CSVM.Session.Career.CargoHull.Fittings((ulong)i)).ToList();
        Assert.Equal(drawn, Enumerable.Range(0, 400).Select(i => CSVM.Session.Career.CargoHull.Fittings((ulong)i)));
        foreach (string crane in new[] { "side", "trapeze", "stern" })
        {
            Assert.InRange(drawn.Count(d => d.Crane == crane), 100, 170);
        }

        Assert.InRange(drawn.Count(d => d.Deck), 70, 130);
        Assert.All(drawn, d => Assert.Equal(d.Deck, d.Tail == "fins_h"));
        Assert.Equal(7, drawn.Select(d => d.Tail).Distinct().Count());
        Assert.DoesNotContain(drawn, d => d.Crane == "stern" && d.Tail == "fins_long");
    }

    /// <summary>A plane let go under a fin tip hangs deep enough for its top to pass under it, never shallower than the least.</summary>
    [Fact]
    public void AReleasePassesUnderTheFinTip()
    {
        Assert.Equal(3f, ZeppelinHooks.ReleaseDepth(3f, -10f, 1.5f));
        float depth = ZeppelinHooks.ReleaseDepth(3f, 14f, 1.5f);
        Assert.True(depth - 1.5f > 14f && depth < 20f, depth.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>On a borrowed chapter record the cargo hull keeps the route, pose and motion and brings its own parts.</summary>
    [Fact]
    public void TheRecordOnABorrowedRouteIsAsBefore()
    {
        var borrowed = new ZeppelinDef
        {
            Node = "cargozep2",
            Position = new Godot.Vector3(1f, 2f, 3f),
            YawDeg = 40f,
            MaxSpeed = 11f,
            MaxAccel = 4.47f,
            MaxRateYawDeg = 14f,
            MaxRatePitchDeg = 5f,
            Net = "net",
            Targets = new[] { "player" },
            Healthy = new[] { new ZeppelinHealthyZone("gasbag1", "x") },
            NumHealthyRequired = 1,
            Engines = new[] { "eng1" },
            Gasbags = new[] { new ZeppelinGasbag("gasbag1", 50f, null) },
            LeftCannons = new ZeppelinCannon[1],
            RightCannons = new ZeppelinCannon[1],
            CannonHealth = new ZeppelinCannonHealth[1],
        };
        var record = ZeppelinRigger.Record(Cargo, borrowed);
        string[] bags = Enumerable.Range(0, 5).Select(i => $"envelope{i}").ToArray();
        Assert.Equal(("cargo_hull", 3, 87.5f, true, ArmorGrade.Light), (record.Node, record.NumHealthyRequired, record.EngineHp, record.Burns, record.ArmorGrade));
        Assert.Equal(bags.Select(b => (b, "panels")), record.Healthy.Select(h => (h.Node, h.Kind)));
        Assert.Equal(bags.Select(b => (b, 150f, (string?)null)), record.Gasbags.Select(g => (g.Node, g.Hp, g.DestroyAnim)));
        Assert.Equal(new[] { "leng1", "leng2", "leng3", "leng4", "reng1", "reng2", "reng3", "reng4" }, record.Engines);
        Assert.Equal((0, 0, 0), (record.LeftCannons.Count, record.RightCannons.Count, record.CannonHealth.Count));
        Assert.Equal((borrowed.Position, 40f, 11f, 4.47f, 14f, 5f, "net"), (record.Position, record.YawDeg, record.MaxSpeed, record.MaxAccel, record.MaxRateYawDeg, record.MaxRatePitchDeg, record.Net));
    }

    /// <summary>A model whose part counts differ from its class is refused, naming the class and the part.</summary>
    [Fact]
    public void AModelThatDoesNotFitItsClassIsRefused()
    {
        var (nodes, _) = Gltf(Path.Combine(GeneratedModels.Folder, Name + ".glb.bin"));
        Assert.Null(ZeppelinRigger.Mismatch(Cargo, nodes));
        Assert.Equal("class cargo_hull: the model holds 4 gas bag(s), the class 5", ZeppelinRigger.Mismatch(Cargo, nodes.Where(n => n != "envelope4")));
        Assert.Equal("class cargo_hull: the model holds 5 gun turret(s), the class 4", ZeppelinRigger.Mismatch(Cargo, nodes.Append("turret4")));
    }

    /// <summary>A class that does not fly its route's motion brings its own speed and turn, acceleration and climb limits.</summary>
    [Fact]
    public void AClassOffItsRouteFliesItsOwnMotion()
    {
        var record = ZeppelinRigger.Record(Cargo with { RouteMotion = false }, new ZeppelinDef
        {
            Node = "cargozep2", Position = default, MaxSpeed = 11f, Net = "net", Targets = Array.Empty<string>(), Healthy = Array.Empty<ZeppelinHealthyZone>(),
            NumHealthyRequired = 1, Engines = Array.Empty<string>(), Gasbags = Array.Empty<ZeppelinGasbag>(), LeftCannons = Array.Empty<ZeppelinCannon>(),
            RightCannons = Array.Empty<ZeppelinCannon>(), CannonHealth = Array.Empty<ZeppelinCannonHealth>(),
        });
        Assert.Equal((Cargo.MaxSpeed, Cargo.MaxAccel, Cargo.MaxRateYawDeg, Cargo.MaxRatePitchDeg), (record.MaxSpeed, record.MaxAccel, record.MaxRateYawDeg, record.MaxRatePitchDeg));
    }

    /// <summary>The file holds every node the generator's docstring names.</summary>
    [Fact]
    public void TheFileHoldsEveryNamedPart()
    {
        var (nodes, _) = Gltf(Path.Combine(GeneratedModels.Folder, Name + ".glb.bin"));
        string[] wanted = new[] { "near0", "fins", "fins_flat", "fins_steep", "fins_long", "fins_swept", "fins_arc", "fins_h", "mid", "far", "mid_deck", "collision0", "debris0" }
            .Concat(Enumerable.Range(0, 5).SelectMany(i => new[] { $"envelope{i}", $"frame{i}" }))
            .Concat(from side in new[] { "l", "r" } from n in Enumerable.Range(1, 4) from part in new[] { string.Empty, "_prop", "_pod_wreck", "_wreck", "_hub", "_loose0", "_loose1", "_loose2" }
                    select $"{side}eng{n}{part}")
            .Concat(from side in new[] { "l", "r" } from n in Enumerable.Range(1, 4) select $"col_{side}eng{n}")
            .Concat(Enumerable.Range(0, 4).SelectMany(i => new[] { $"turret{i}", $"turret{i}_wreck", $"gun{i}", $"turret{i}_at", $"gun{i}_at", $"firepoint{i}", $"col_turret{i}" }))
            .Concat(new[] { "crane_side", "crane_trapeze", "crane_stern", "deck", "hookpoint_side", "hookpoint_trapeze", "hookpoint_stern", "deckpoint" })
            .Concat(new[] { "crane_side_arm", "crane_trapeze_arm", "crane_stern_arm", "col_crane_side_arm", "col_crane_trapeze_arm", "col_crane_stern_arm", "col_deck" })
            .Concat(new[] { "crane_side_hoist", "crane_side_door_r" })
            .Concat(new[] { "logo_r", "logo_l", "logo_fin_r", "logo_fin_l", "logo_finh_r", "logo_finh_l" })
            .ToArray();
        foreach (string node in wanted)
        {
            Assert.Contains(node, nodes);
        }
    }

    /// <summary>The hull wears four atlases, each with its normal map beside it, and every layout's mask lies there too.</summary>
    [Fact]
    public void TheAtlasesAndMasksLieBesideTheFile()
    {
        var (_, materials) = Gltf(Path.Combine(GeneratedModels.Folder, Name + ".glb.bin"));
        foreach (string stem in new[] { Name, Name + "_near", Name + "_frame", Name + "_fit" })
        {
            Assert.Contains(stem, materials);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, stem + ".jpg.bin")), stem);
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, stem + "_n.jpg.bin")), stem);
        }
        Assert.Contains("logo", materials);
        var painted = Layouts.Select(l => "_mask_" + l).Concat(new[] { "_canvas", "_wear" }).SelectMany(s => new[] { s, "_near" + s });
        foreach (string stem in painted.Append("_lines"))
        {
            Assert.True(File.Exists(Path.Combine(GeneratedModels.Folder, Name + stem + ".jpg.bin")), stem);
        }
    }

    /// <summary>The Vostok's baked corners: white from the spine to 30 degrees under the waist, 175 at 60 degrees, 71 at the keel.</summary>
    [Theory]
    [InlineData(1f, 255f)]
    [InlineData(0f, 255f)]
    [InlineData(-0.5f, 255f)]
    [InlineData(-0.8660254f, 175f)]
    [InlineData(-1f, 71f)]
    public void AHullsCornersCarryTheOriginalsKeelLight(float up, float wanted) =>
        Assert.Equal(wanted, CargoHull.KeelLight(up) * 255f, 0.1f);

    // Read without the catalogue, which would set the process-wide tier table under another test.
    private static ZeppelinClass Class(string name)
    {
        string folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "zeppelins");
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(folder, "rules.json")));
        return ZeppelinClass.Resolve(name + ".json", File.ReadAllBytes(Path.Combine(folder, name + ".json")), rules);
    }

    private static (string[] Nodes, string[] Materials) Gltf(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int length = BitConverter.ToInt32(bytes, 12);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, length));
        string[] Names(string key) => doc.RootElement.TryGetProperty(key, out var a)
            ? a.EnumerateArray().Select(e => e.GetProperty("name").GetString() ?? string.Empty).ToArray() : Array.Empty<string>();
        return (Names("nodes"), Names("materials"));
    }
}
