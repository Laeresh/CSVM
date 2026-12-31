using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using Xunit;

namespace CSVM.Tests;

/// <summary>The class models <c>zeppelin.py</c> builds, read off their files without the engine.</summary>
[Trait("Tier", "Quick")]
public sealed class ZeppelinModelTests
{
    private static readonly string Classes = Path.Combine(TestData.RepoRoot, "CSVM", "data", "zeppelins");

    private static readonly string Models = Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_models", "models");

    /// <summary>Every class file with a shape has a model holding exactly the sections and engine pods the class resolves to.</summary>
    [Fact]
    public void EachModelHoldsItsClassesSectionsAndPods()
    {
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Classes, "rules.json")));
        var shaped = Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)).ToArray();
        Assert.NotEmpty(shaped);
        foreach (string file in shaped)
        {
            var cls = ZeppelinClass.Resolve(Path.GetFileName(file), File.ReadAllBytes(file), rules);
            string[] nodes = Nodes(Path.Combine(Models, cls.Name + ".glb.bin"));
            foreach (string part in new[] { "envelope", "frame" })
            {
                Assert.Equal(Enumerable.Range(0, cls.GasBags).Select(i => $"{part}{i}").Order(StringComparer.Ordinal), nodes.Where(n => Numbered(n, part)).Order(StringComparer.Ordinal));
            }

            int perSide = cls.Engines / 2;
            Assert.Equal(cls.Engines, nodes.Count(n => Numbered(n, "leng") || Numbered(n, "reng")));
            var parts = from side in new[] { "l", "r" } from n in Enumerable.Range(1, perSide) from part in new[] { string.Empty, "_prop", "_pod_wreck", "_wreck", "_hub", "_loose0", "_loose1", "_loose2" }
                        select $"{side}eng{n}{part}";
            foreach (string node in parts.Concat(new[] { "fins", "near0", "mid", "far", "collision0", "debris0", "logo_r", "logo_l", "logo_fin_r", "logo_fin_l" }))
            {
                Assert.Contains(node, nodes);
            }

            foreach (string stem in new[] { string.Empty, "_near", "_frame", "_fit", "_lines", "_canvas", "_wear", "_near_canvas", "_near_wear" }.Select(s => cls.Name + s))
            {
                Assert.True(File.Exists(Path.Combine(Models, stem + ".jpg.bin")), stem);
            }
        }
    }

    /// <summary>Every class model strings at least one ring of strafe wires: the node <c>wires</c> and its first hull.</summary>
    [Fact]
    public void EachModelHoldsItsStrafeWires()
    {
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            string[] nodes = Nodes(Path.Combine(Models, Path.GetFileNameWithoutExtension(file) + ".glb.bin"));
            Assert.True(nodes.Contains("wires") && nodes.Contains("col_wire0"), file);
        }
    }

    /// <summary>The reader lists each kind's paint jobs, first the kind's own, with the owners that always wear one. A baked
    /// mask lies beside the model for every paint job a class file names, and for each kind it lists none of.</summary>
    [Fact]
    public void EachPaintJobOfAClassFileHasItsMask()
    {
        var imperial = Class("imperial");
        Assert.Equal(new[] { "imperial", "caledonia", "worker" }, imperial.PaintJobs["nation"].Select(j => j.Name));
        Assert.Equal(new[] { "russian" }, imperial.PaintJobs["nation"][2].Owners);
        Assert.Null(Class("echo").PaintJobs["security"].Single().Name);
        Assert.Equal(new[] { "cargo", "lorain" }, Class("cargo_hull").PaintJobs["corporation"].Select(j => j.Name));
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            var cls = Class(Path.GetFileNameWithoutExtension(file));
            foreach (string kind in new[] { "nation", "corporation", "security", "pirate" })
            {
                var jobs = cls.PaintJobs.GetValueOrDefault(kind) ?? new[] { new ZeppelinPaintJob(null, Array.Empty<string>()) };
                foreach (string stem in jobs.Select((j, i) => i == 0 ? $"mask_{kind}" : $"mask_{kind}_{j.Name}").SelectMany(m => new[] { $"{cls.Name}_{m}", $"{cls.Name}_near_{m}" }))
                {
                    Assert.True(File.Exists(Path.Combine(Models, stem + ".jpg.bin")), stem);
                }
            }
        }
    }

    /// <summary>Every class model holds exactly the gun and flak turrets its class resolves to, each with its rig and hull.
    /// An engine mount stands on top of its pod in the rigger's pod order.</summary>
    [Fact]
    public void EachModelHoldsItsClassesTurrets()
    {
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Classes, "rules.json")));
        var echo = Class("echo");
        Assert.Equal(6, echo.Turrets.Count);
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            var cls = ZeppelinClass.Resolve(Path.GetFileName(file), File.ReadAllBytes(file), rules);
            string path = Path.Combine(Models, cls.Name + ".glb.bin");
            string[] nodes = Nodes(path);
            var at = Positions(path);
            foreach (var (kind, prefix) in new[] { ("gun", string.Empty), ("flak", "flak_") })
            {
                var mounts = cls.Turrets.Where(t => t.Kind == kind).ToList();
                Assert.Equal(Enumerable.Range(0, mounts.Count).Select(i => $"{prefix}turret{i}").Order(StringComparer.Ordinal), nodes.Where(n => Numbered(n, prefix + "turret")).Order(StringComparer.Ordinal));
                for (int i = 0; i < mounts.Count; i++)
                {
                    foreach (string part in new[] { $"{prefix}gun{i}", $"{prefix}turret{i}_wreck", $"{prefix}turret{i}_at", $"{prefix}gun{i}_at", $"{prefix}firepoint{i}", $"col_{prefix}turret{i}" })
                    {
                        Assert.Contains(part, nodes);
                    }
                }
            }

            var engine = cls.Turrets.Select((t, i) => (t, Number: cls.Turrets.Take(i).Count(o => o.Kind == t.Kind))).Where(m => m.t.Place == "engine").ToList();
            int port = (engine.Count + 1) / 2;
            for (int k = 0; k < engine.Count; k++)
            {
                string pod = k < port ? $"leng{k + 1}" : $"reng{k - port + 1}";
                var turret = at[$"{(engine[k].t.Kind == "flak" ? "flak_" : string.Empty)}turret{engine[k].Number}_at"];
                var hub = at[pod + "_hub"];
                Assert.True(Math.Abs(turret[0] - hub[0]) < 1f && Math.Abs(turret[2] - hub[2]) < 10f && turret[1] > hub[1], $"{cls.Name} engine mount {k} stands on {pod}");
            }
        }
    }

    /// <summary>Every class model places its turrets and whole engines from the part kit, struts and hulls included. They
    /// share only the fixed parts and the mid stand-in with its own file. Every turret mount carries the clear elevation its
    /// part swings to.</summary>
    [Fact]
    public void EachModelPlacesItsPartsFromTheKit()
    {
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            // The cargo hull is cargo_hull.py's, which bakes its turrets and nacelles in.
            string name = Path.GetFileNameWithoutExtension(file), path = Path.Combine(Models, name + ".glb.bin");
            if (name == "cargo_hull")
                continue;
            var baked = Baked(path).Select(n => n.Name).ToHashSet(StringComparer.Ordinal);
            var placed = Mounted(path);
            Assert.NotEmpty(placed);
            Assert.DoesNotContain(placed, m => baked.Contains(m.Node) && m.Node is not ("near0" or "mid"));
            Assert.DoesNotContain(baked, n => System.Text.RegularExpressions.Regex.IsMatch(n, @"^(col_)?[lr]eng\d"));
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Models, name + "_mounts.json.bin")));
            foreach (var mount in doc.RootElement.EnumerateArray().Where(m => m.GetProperty("node").GetString()!.Contains("turret", StringComparison.Ordinal)))
            {
                float clear = mount.GetProperty("clear").GetSingle();
                Assert.True(clear is < 0f and > -90f, $"{name}'s {mount.GetProperty("node").GetString()} swings clear down to {clear} degrees");
            }
        }
    }

    /// <summary>Every class model holds the hooks its class lists, in order: each crane, its moving arm and the arm's hull.
    /// Each hook point stands at its listed station, a side crane's on its flank. The rigger counts them as one part kind.</summary>
    [Fact]
    public void EachModelHoldsItsClassesHooks()
    {
        Assert.Equal(new[] { "side" }, Class("chicago").Hooks.Select(h => h.Kind));
        Assert.Equal(new[] { "trapeze" }, Class("echo").Hooks.Select(h => h.Kind));
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            var cls = Class(Path.GetFileNameWithoutExtension(file));
            string path = Path.Combine(Models, cls.Name + ".glb.bin");
            string[] nodes = Nodes(path);
            var at = Positions(path);
            for (int i = 0; i < cls.Hooks.Count; i++)
            {
                var hook = cls.Hooks[i];
                int n = cls.Hooks.Take(i).Count(h => h.Kind == hook.Kind);
                string suffix = n == 0 ? string.Empty : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string crane = $"crane_{hook.Kind}{suffix}";
                foreach (string part in new[] { crane, crane + "_arm", $"col_{crane}_arm" })
                {
                    Assert.Contains(part, nodes);
                }

                var point = at[$"hookpoint_{hook.Kind}{suffix}"];
                float z = (-cls.LengthM / 2f) + (cls.LengthM * hook.At);
                Assert.True(Math.Abs(point[2] - z) < 0.5f, $"{cls.Name}'s {crane} hook point stands at z {point[2]:0.0}, station {hook.At} is z {z:0.0}");
                Assert.True(hook.Kind != "side" || Math.Sign(point[0]) == (hook.Flank == "port" ? -1 : 1), $"{cls.Name}'s {crane} hangs off its {hook.Flank} flank");
            }

            Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(cls, nodes));
        }
    }

    /// <summary>The rigger counts gun and flak turrets apart, each against its own kind in the class.</summary>
    [Fact]
    public void TheRiggerCountsEachTurretKind()
    {
        var echo = Class("echo");
        string[] nodes = Nodes(Path.Combine(Models, "echo.glb.bin"));
        Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(echo, nodes));
        Assert.Equal("class echo: the model holds 5 gun turret(s), the class 6", CSVM.Session.World.ZeppelinRigger.Mismatch(echo, nodes.Where(n => n != "turret5")));
        Assert.Equal("class echo: the model holds 1 flak turret(s), the class 0", CSVM.Session.World.ZeppelinRigger.Mismatch(echo, nodes.Append("flak_turret0")));
        var flak = echo with { Turrets = echo.Turrets.Append(new ZeppelinTurret("flak", "tail", null, 1, "wep_27")).ToArray() };
        Assert.Equal("class echo: the model holds 0 flak turret(s), the class 1", CSVM.Session.World.ZeppelinRigger.Mismatch(flak, nodes));
        Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(flak, nodes.Append("flak_turret0")));
    }

    /// <summary>Stonewall holds four sections, sixteen pods and sixteen gun turrets, alternating .50 and .30, eight
    /// on its engines and eight in outrigger balls. It has a flak turret on the nose and the tail. Each flank's battery holds three guns, each with its
    /// door and hull. The rigger counts batteries against the class.</summary>
    [Fact]
    public void StonewallHoldsItsWholeArmament()
    {
        var cls = Class("stonewall");
        string[] nodes = Nodes(Path.Combine(Models, "stonewall.glb.bin"));
        Assert.Equal((4, 16, 16, 2), (nodes.Count(n => Numbered(n, "envelope")), nodes.Count(n => Numbered(n, "leng") || Numbered(n, "reng")),
            nodes.Count(n => Numbered(n, "turret")), nodes.Count(n => Numbered(n, "flak_turret"))));
        var calibres = cls.Turrets.Where(t => t.Place is "engine" or "outrigger").Select(t => t.Calibre).ToList();
        Assert.Equal(Enumerable.Range(0, 16).Select(i => i % 2 == 0 ? ".50" : ".30"), calibres);
        Assert.Equal(new[] { "nose", "tail" }, cls.Turrets.Where(t => t.Kind == "flak").Select(t => t.Place));
        Assert.Equal(new[] { "lbattery1", "rbattery1" }, nodes.Where(n => Numbered(n, "lbattery") || Numbered(n, "rbattery")).Order(StringComparer.Ordinal));
        foreach (string gun in new[] { "l", "r" }.SelectMany(side => Enumerable.Range(1, 3).Select(k => $"{side}broad{k}")))
        {
            Assert.Contains(gun, nodes);
            Assert.Contains(gun + "_door", nodes);
            Assert.Contains("col_" + gun, nodes);
        }

        Assert.Equal(6, nodes.Count(n => Numbered(n, "lbroad") || Numbered(n, "rbroad")));
        Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(cls, nodes));
        Assert.Equal("class stonewall: the model holds 1 battery(s), the class 2", CSVM.Session.World.ZeppelinRigger.Mismatch(cls, nodes.Where(n => n != "rbattery1")));
    }

    /// <summary>Stonewall's class file gives each siege gun its own station. Its model spreads each flank's guns one to a
    /// gas bag, bow first, further apart than a torpedo's 30 m blast reaches.</summary>
    [Fact]
    public void StonewallSpreadsItsSiegeGunsOverItsGasBags()
    {
        var cls = Class("stonewall");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Classes, "stonewall.json")));
        var stations = doc.RootElement.GetProperty("shape").GetProperty("batteries")[0].GetProperty("at").EnumerateArray().Select(s => s.GetDouble()).ToArray();
        Assert.Equal(cls.BatteryGuns, stations.Length);
        var at = Positions(Path.Combine(Models, "stonewall.glb.bin"));
        foreach (string side in new[] { "l", "r" })
        {
            float[] z = Enumerable.Range(1, cls.BatteryGuns).Select(k => at[$"{side}broad{k}"][2]).ToArray();
            int[] bags = z.Select(v => (int)Math.Floor(((v / cls.LengthM) + 0.5f) * cls.GasBags)).ToArray();
            Assert.Equal(bags.Length, bags.Distinct().Count());
            Assert.All(z.Zip(z.Skip(1)), p => Assert.True(p.Second - p.First > 30f, $"{side}: guns at z {p.First:0.0} and {p.Second:0.0}"));
        }
    }

    /// <summary>Imperial holds nine sections, eighteen pods (nine a side), its inverted Y of three swept fins, its one
    /// trapeze and no armament. The trapeze and both bays sit behind doors in its gallery's floor, far under the envelope's
    /// keel, each door two leaves.</summary>
    [Fact]
    public void ImperialHoldsItsCensus()
    {
        var cls = Class("imperial");
        string path = Path.Combine(Models, "imperial.glb.bin");
        string[] nodes = Nodes(path);
        Assert.Equal((9, 9, 9, 8, 0, 0), (nodes.Count(n => Numbered(n, "envelope")), nodes.Count(n => Numbered(n, "leng")), nodes.Count(n => Numbered(n, "reng")),
            nodes.Count(n => Numbered(n, "turret") || Numbered(n, "flak_turret")), nodes.Count(n => Numbered(n, "lbattery") || Numbered(n, "rbattery")), cls.Reserve - 72));
        Assert.Equal(new[] { "crane_trapeze" }, nodes.Where(n => n.StartsWith("crane_", StringComparison.Ordinal) && !n.EndsWith("_arm", StringComparison.Ordinal) && !n.Contains("_door_", StringComparison.Ordinal)));
        Assert.All(new[] { "crane_trapeze", "hangar0", "hangar1" }, door => Assert.Equal(2, nodes.Count(n => n == door + "_door_l" || n == door + "_door_r")));
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Classes, "imperial.json")));
        Assert.Equal("fins_tri_y", doc.RootElement.GetProperty("shape").GetProperty("fins").GetString());
        Assert.Equal(new[] { "col_fins0", "col_fins1", "col_fins2" }, nodes.Where(n => Numbered(n, "col_fins")).Order(StringComparer.Ordinal));
        var at = Positions(path);
        Assert.All(new[] { "hookpoint_trapeze", "hangar0_origin", "hangar1_origin" }, mark => Assert.True(at[mark][1] < -60f, $"{mark} stands at y {at[mark][1]:0.0}"));
        Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(cls, nodes));
    }

    /// <summary>A class's record lists each flank's guns in battery order, each at the original's cannon hp. Every gun
    /// deploys and retracts through its battery's one action. A borrowed route's own broadside keys win, and a class with no
    /// battery keeps an empty broadside.</summary>
    [Fact]
    public void TheRecordListsEachFlanksGuns()
    {
        var borrowed = new ZeppelinDef
        {
            Node = "multiplayer1zep",
            Position = Godot.Vector3.Zero,
            Net = "net",
            Targets = Array.Empty<string>(),
            Healthy = Array.Empty<ZeppelinHealthyZone>(),
            NumHealthyRequired = 1,
            Engines = Array.Empty<string>(),
            Gasbags = Array.Empty<ZeppelinGasbag>(),
            LeftCannons = Array.Empty<ZeppelinCannon>(),
            RightCannons = Array.Empty<ZeppelinCannon>(),
            CannonHealth = Array.Empty<ZeppelinCannonHealth>(),
        };
        var stonewall = Class("stonewall");
        var record = CSVM.Session.World.ZeppelinRigger.Record(stonewall, borrowed);
        foreach (var (side, flank) in new[] { ("l", record.LeftCannons), ("r", record.RightCannons) })
        {
            Assert.Equal(Enumerable.Range(1, 3).Select(k => ($"{side}broad{k}", $"deploy_{side}battery1", $"deploy_{side}battery1")), flank.Select(c => (c.Node, c.DeployAnim, c.RetractAnim)));
        }

        Assert.Equal(record.LeftCannons.Concat(record.RightCannons).Select(c => c.Node), record.CannonHealth.Select(h => h.Cannon));
        Assert.All(record.CannonHealth, h => Assert.Equal((200f, "envelope2", 0, (string?)null), (h.Hp, h.Gasbag, h.Stages.Count, h.DestroyAnim)));
        Assert.Equal((10f, 3000f, 1f), (record.CannonFireDelay, record.CannonFireRange, record.CannonDamageFactor));
        var authored = CSVM.Session.World.ZeppelinRigger.Record(stonewall, borrowed with { CannonFireDelay = 20f, CannonFireRange = 500f });
        Assert.Equal((20f, 500f), (authored.CannonFireDelay, authored.CannonFireRange));

        var two = CSVM.Session.World.ZeppelinRigger.Record(stonewall with { BatteriesPerFlank = 2, BatteryDamageFactor = 1.5f }, borrowed);
        Assert.Equal(new[] { 1, 1, 1, 2, 2, 2 }.Select(b => $"deploy_rbattery{b}"), two.RightCannons.Select(c => c.DeployAnim));
        Assert.Equal(("rbroad6", 1.5f), (two.RightCannons[^1].Node, two.CannonDamageFactor));

        var echo = CSVM.Session.World.ZeppelinRigger.Record(Class("echo"), borrowed);
        Assert.Equal((0, 0, 0, (float?)null, 1f), (echo.LeftCannons.Count, echo.RightCannons.Count, echo.CannonHealth.Count, echo.CannonFireRange, echo.CannonDamageFactor));
    }

    /// <summary>Every class model holds the hangar bays its class lists, each at its station. A bay is its casing, hull,
    /// burnt casing and two leaves, with its launch origin under the opening. The rigger counts bays as one part kind.</summary>
    [Fact]
    public void EachModelHoldsItsClassesHangarBays()
    {
        Assert.Equal((1, 48, 1, 48), (Class("stonewall").Hangars, Class("stonewall").Reserve, Class("chicago").Hangars, Class("chicago").Reserve));
        Assert.Equal(0, Class("cargo_hull").Hangars);
        Assert.Equal(new[] { "trapeze" }, Class("stonewall").Hooks.Select(h => h.Kind));
        foreach (string file in Directory.GetFiles(Classes, "*.json").Where(f => Path.GetFileName(f) != "rules.json" && HasShape(f)))
        {
            var cls = Class(Path.GetFileNameWithoutExtension(file));
            string path = Path.Combine(Models, cls.Name + ".glb.bin");
            string[] nodes = Nodes(path);
            var at = Positions(path);
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            var stations = doc.RootElement.GetProperty("shape").TryGetProperty("hangars", out var list)
                ? list.EnumerateArray().Select(h => h.GetProperty("at").GetSingle()).ToArray() : Array.Empty<float>();
            Assert.Equal(cls.Hangars, nodes.Count(n => Numbered(n, "hangar")));
            for (int i = 0; i < cls.Hangars; i++)
            {
                foreach (string part in new[] { $"hangar{i}", $"col_hangar{i}", $"hangar{i}_wreck", $"hangar{i}_door_l", $"hangar{i}_door_r" })
                {
                    Assert.Contains(part, nodes);
                }

                var origin = at[$"hangar{i}_origin"];
                float z = (-cls.LengthM / 2f) + (cls.LengthM * stations[i]);
                Assert.True(Math.Abs(origin[0]) < 0.01f && Math.Abs(origin[2] - z) < 0.5f, $"{cls.Name}'s hangar{i} launches from its middle at station {stations[i]}");
                Assert.True(at[$"hangar{i}_door_l"][1] - origin[1] > 8f && at[$"hangar{i}_door_r"][0] > 0f, $"{cls.Name}'s hangar{i} leaves hinge at its outer edges, its origin under the opening");
            }

            Assert.Null(CSVM.Session.World.ZeppelinRigger.Mismatch(cls, nodes));
        }

        string[] stonewall = Nodes(Path.Combine(Models, "stonewall.glb.bin"));
        Assert.Equal("class stonewall: the model holds 0 hangar bay(s), the class 1", CSVM.Session.World.ZeppelinRigger.Mismatch(Class("stonewall"), stonewall.Where(n => n != "hangar0")));
    }

    /// <summary>The rigger writes one plane generator per hangar bay on the hull's record. Each launches one plane at a
    /// time through its bay's doors from its origin mark at the given max_active, and names its bay's healthy node. The
    /// bays share the hull's reserve, and no budget is authored on the record.</summary>
    [Fact]
    public void TheRiggerWritesOneGeneratorPerBay()
    {
        var record = new ZeppelinDef
        {
            Node = "stonewall",
            Position = Godot.Vector3.Zero,
            Net = "multiplayer1zep",
            Targets = Array.Empty<string>(),
            Healthy = Array.Empty<ZeppelinHealthyZone>(),
            NumHealthyRequired = 1,
            Engines = Array.Empty<string>(),
            Gasbags = Array.Empty<ZeppelinGasbag>(),
            LeftCannons = Array.Empty<ZeppelinCannon>(),
            RightCannons = Array.Empty<ZeppelinCannon>(),
            CannonHealth = Array.Empty<ZeppelinCannonHealth>(),
        };
        var bays = CSVM.Session.World.ZeppelinRigger.Bays(Class("stonewall") with { Hangars = 2 }, record, 2);
        Assert.Equal(2, bays.Count);
        for (int i = 0; i < 2; i++)
        {
            var bay = bays[i];
            Assert.Equal(("stonewall", "multiplayer1zep", 2, 1, true, true), (bay.Node, bay.Nets.Single(), bay.MaxActive, bay.WaveSize, bay.IsZeppelin, bay.SharesReserve));
            Assert.Equal(($"open_hangar{i}", $"open_hangar{i}", $"hangar{i}_origin", $"hangar{i}_healthy"), (bay.OpenAnim, bay.CloseAnim, bay.Origin, bay.HealthyNode));
            Assert.Equal((0, (Godot.Vector3?)new Godot.Vector3(-90f, 0f, 0f), (string?)null), (bay.Capacity, bay.RotationDeg, bay.VehicleParams));
            Assert.True(bay.MinAltitude > 0f && bay.IndPeriod + bay.WavePeriod > 0f);
        }

        Assert.Empty(CSVM.Session.World.ZeppelinRigger.Bays(Class("cargo_hull"), record, 2));
    }

    private static ZeppelinClass Class(string name)
    {
        var rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Classes, "rules.json")));
        return ZeppelinClass.Resolve(name + ".json", File.ReadAllBytes(Path.Combine(Classes, name + ".json")), rules);
    }

    // A model's marks where they stand as the game reads it, with each mounted part's marks (Mounted).
    private static System.Collections.Generic.Dictionary<string, float[]> Positions(string path)
    {
        var at = Baked(path).Where(n => n.At != null).ToDictionary(n => n.Name, n => n.At!);
        foreach (var (node, _, mark) in Mounted(path))
        {
            if (mark != null)
                at[node] = mark;
        }
        return at;
    }

    // A model file's nodes and each one's translation, if it has one.
    private static List<(string Name, float[]? At)> Baked(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes, 20, BitConverter.ToInt32(bytes, 12)));
        return doc.RootElement.GetProperty("nodes").EnumerateArray()
            .Select(e => (e.GetProperty("name").GetString() ?? string.Empty, e.TryGetProperty("translation", out var t) ? t.EnumerateArray().Select(v => v.GetSingle()).ToArray() : null)).ToList();
    }

    // The nodes a model's mounts file places from the part kit, as GeneratedModels.Mount does. Each comes with the kit piece
    // it takes, or with the mark's place in the hull. A model with no mounts file places none.
    private static List<(string Node, string Piece, float[]? Mark)> Mounted(string path)
    {
        string mounts = path[..^".glb.bin".Length] + "_mounts.json.bin";
        var placed = new List<(string, string, float[]?)>();
        if (!File.Exists(mounts))
            return placed;
        var kit = Baked(Path.Combine(Models, GeneratedModels.PartsKit + ".glb.bin")).ToDictionary(n => n.Name, n => n.At);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(mounts));
        foreach (var mount in doc.RootElement.EnumerateArray())
        {
            string part = mount.GetProperty("part").GetString()!;
            float[] at = mount.GetProperty("places")[0].EnumerateArray().Select(v => v.GetSingle()).ToArray();
            foreach (var name in mount.GetProperty("names").EnumerateObject())
            {
                string piece = $"{part}__{name.Name}";
                Assert.True(kit.ContainsKey(piece), $"{Path.GetFileName(mounts)} places {piece}, which the part kit lacks");
                float[]? mark = kit[piece] is { } p ? Enumerable.Range(0, 3).Select(i => at[i] + (at[3 + (3 * i)] * p[0]) + (at[4 + (3 * i)] * p[1]) + (at[5 + (3 * i)] * p[2])).ToArray() : null;
                placed.Add((name.Value.GetString()!, piece, mark));
            }
        }
        return placed;
    }

    private static bool Numbered(string node, string prefix) =>
        node.Length > prefix.Length && node.StartsWith(prefix, StringComparison.Ordinal) && node[prefix.Length..].All(char.IsAsciiDigit);

    private static bool HasShape(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
        return doc.RootElement.TryGetProperty("shape", out var shape) && shape.EnumerateObject().Any();
    }

    // A model's node names as the game reads it, with the nodes its mounts place.
    private static string[] Nodes(string path) =>
        Baked(path).Select(n => n.Name).Concat(Mounted(path).Select(m => m.Node)).Distinct(StringComparer.Ordinal).ToArray();
}
