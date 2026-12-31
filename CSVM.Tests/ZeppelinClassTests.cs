using System;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Mech3.Files;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The zeppelin class files and their shared rules (<see cref="ZeppelinClass"/>, <see cref="ZeppelinRules"/>). Each
/// derivation is checked against the journal's own figure, and each refusal names the file and the key.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class ZeppelinClassTests
{
    private static readonly string Folder = Path.Combine(TestData.RepoRoot, "CSVM", "data", "zeppelins");

    private static readonly ZeppelinRules Rules = ZeppelinRules.Parse("rules.json", File.ReadAllBytes(Path.Combine(Folder, "rules.json")));

    [Fact]
    public void EveryClassFileResolves()
    {
        var files = Directory.GetFiles(Folder, "*.json").Where(f => Path.GetFileName(f) != "rules.json").ToArray();
        Assert.NotEmpty(files);
        Assert.All(files, f => Assert.Equal(Path.GetFileNameWithoutExtension(f), Shipped(Path.GetFileNameWithoutExtension(f)).Name));
    }

    [Fact]
    public void EveryNamedPaintJobHasALabel()
    {
        var jobs = Directory.GetFiles(Folder, "*.json").Where(f => Path.GetFileName(f) != "rules.json")
            .SelectMany(f => Shipped(Path.GetFileNameWithoutExtension(f)).PaintJobs.Values.SelectMany(j => j)).Where(j => j.Name != null).ToList();
        Assert.NotEmpty(jobs);
        Assert.All(jobs, j => Assert.False(string.IsNullOrWhiteSpace(j.Label), j.Name));
    }

    [Fact]
    public void StratolinersRedLinesFixColourOneToRed()
    {
        var job = Shipped("stratoliner").PaintJobs["nation"].Single(j => j.Name == "redline");
        Assert.Equal(new[] { 168 / 255f, 36 / 255f, 30 / 255f }, job.Colours![1]);
        Assert.Null(Shipped("stratoliner").PaintJobs["nation"][0].Colours);
    }

    [Fact]
    public void RidgerunnersOneHundredTwentyTonsIsTwoGasBags() =>
        Assert.Equal(2, Resolve(Journal("\"lift_tons\": 120")).GasBags);

    [Fact]
    public void TheLargerOfTwoTonnagesSetsTheGasBags() => Assert.Equal(2, Shipped("echo").GasBags);

    [Fact]
    public void StonewallsTwoHundredFortyTonsIsFourGasBags() => Assert.Equal(4, Shipped("stonewall").GasBags);

    [Fact]
    public void FourHundredTwentyTonsIsSevenGasBags() => Assert.Equal(7, Resolve(Journal("\"lift_tons\": 420")).GasBags);

    /// <summary>Imperial's override gives it the nine gas bags of the original's hull, at the unarmored bag's hit points.</summary>
    [Fact]
    public void ImperialCarriesNineGasBags() => Assert.Equal((9, Rules.BaseBagHp), (Shipped("imperial").GasBags, Shipped("imperial").BagHp));

    [Fact]
    public void SeventeenSixtyFeetIsBuilt708MetresLong() => Assert.Equal(708, Math.Round(Shipped("stonewall").LengthM));

    [Fact]
    public void APrintedRangeOfFeetTakesItsMiddle() => Assert.Equal(382, Math.Round(Shipped("echo").LengthM));

    /// <summary>The cargo hull is the original's own size already, so the journal's scale does not touch it.</summary>
    [Fact]
    public void TheCargoHullKeepsItsOwnLength() => Assert.Equal(666f, Shipped("cargo_hull").LengthM);

    [Fact]
    public void AnMphMarkedWithAQuestionMarkIsIgnored() => Assert.Equal(34f, Shipped("echo").MaxSpeed);

    [Fact]
    public void APrintedMphConvertsDirectly() =>
        Assert.Equal(100 * 0.44704, Resolve(Journal("\"mph\": 100")).MaxSpeed, 3);

    [Fact]
    public void ABlankSpeedTakesTheRolesBand() => Assert.Equal(18f, Shipped("stonewall").MaxSpeed);

    [Fact]
    public void HardenedProwHasNoEffectSoStonewallIsHeavyFromItsRole()
    {
        var stonewall = Shipped("stonewall");
        Assert.Equal(ArmorGrade.Heavy, stonewall.ArmorGrade);
        Assert.Equal(Rules.BaseBagHp * Rules.ArmorHpFactor[ArmorGrade.Heavy], stonewall.BagHp);
    }

    [Fact]
    public void FourSquadronsIsAReserveOf72() => Assert.Equal(72, Shipped("imperial").Reserve);

    /// <summary>Imperial's role prints "Low - Med", whose lower end is Slow; its override sets the Average band.</summary>
    [Fact]
    public void ImperialResolvesItsJournalFiguresAndOneTrapeze()
    {
        var imperial = Shipped("imperial");
        Assert.Equal((32.2f, 740, 18, ArmorGrade.None, 8, 0), (MathF.Round(imperial.MaxSpeed, 1), (int)Math.Round(imperial.LengthM), imperial.Engines, imperial.ArmorGrade, imperial.Turrets.Count, imperial.BatteriesPerFlank));
        Assert.Equal(new[] { ("trapeze", 0.54f) }, imperial.Hooks.Select(h => (h.Kind, h.At)));
    }

    [Fact]
    public void TurretLinesBecomeOneTurretEach()
    {
        var echo = Shipped("echo");
        Assert.Equal(6, echo.Turrets.Count);
        Assert.All(echo.Turrets, t => Assert.Equal(new ZeppelinTurret("gun", t.Place, ".50", 2, Rules.GunWeapons[".50"], t.Place is "outrigger" or "tail"), t));
        var stonewall = Shipped("stonewall");
        Assert.Equal((8, 8), (stonewall.Turrets.Count(t => t.Kind == "gun" && t.Place == "engine"), stonewall.Turrets.Count(t => t.Place == "outrigger")));
        Assert.Equal(new[] { "nose", "tail" }, stonewall.Turrets.Where(t => t.Kind == "flak").Select(t => t.Place));
        Assert.All(stonewall.Turrets.Where(t => t.Kind == "flak"), t => Assert.Equal(Rules.FlakWeapon, t.Weapon));
    }

    [Fact]
    public void AGunPodIsATurretPlace()
    {
        var pod = Resolve(Journal("\"turrets\": [{ \"count\": 2, \"kind\": \"gun\", \"place\": \"pod\", \"calibre\": \".30\" }]"));
        Assert.Equal(new[] { "pod", "pod" }, pod.Turrets.Select(t => t.Place));
    }

    /// <summary>A side turret stands on the hull's flank and a boom turret at its boom's end. Each takes a platform or a ball.
    /// A spine turret takes no ball.</summary>
    [Theory]
    [InlineData("side")]
    [InlineData("boom")]
    public void AFlankTurretTakesEitherMount(string place)
    {
        string line = $"\"turrets\": [{{ \"count\": 2, \"kind\": \"gun\", \"place\": \"{place}\", \"calibre\": \".50\"";
        Assert.All(Resolve(Journal(line + " }]")).Turrets, t => Assert.Equal((place, false), (t.Place, t.Ball)));
        Assert.All(Resolve(Journal(line + ", \"mount\": \"ball\" }]")).Turrets, t => Assert.Equal((place, true), (t.Place, t.Ball)));
        Assert.Throws<InvalidDataException>(() => Resolve(Journal(line.Replace(place, "dorsal") + ", \"mount\": \"ball\" }]")));
    }

    [Fact]
    public void ASetOfSiegeGunsIsABatteryOfThreeOnEachFlank()
    {
        var stonewall = Shipped("stonewall");
        Assert.Equal((1, 3, 1f), (stonewall.BatteriesPerFlank, stonewall.BatteryGuns, stonewall.BatteryDamageFactor));
    }

    /// <summary>San Jacinto prints 68 mph, two sets of 5 inch guns and 18 aircraft. Kyritz prints no speed, so its
    /// Destroyer role's band sets it.</summary>
    [Fact]
    public void TheFrigateAndTheDestroyerResolveTheirJournalFigures()
    {
        var frigate = Shipped("san_jacinto");
        Assert.Equal((604, 5, 10, ArmorGrade.Average, 14, 2, 3, 1.25f, 18), ((int)Math.Round(frigate.LengthM), frigate.GasBags, frigate.Engines, frigate.ArmorGrade, frigate.Turrets.Count, frigate.BatteriesPerFlank, frigate.BatteryGuns, frigate.BatteryDamageFactor, frigate.Reserve));
        Assert.Equal(68 * 0.44704, frigate.MaxSpeed, 3);
        var destroyer = Shipped("kyritz");
        Assert.Equal((612, 5, 16, ArmorGrade.Average, 27f, 1, 3, 1f), ((int)Math.Round(destroyer.LengthM), destroyer.GasBags, destroyer.Engines, destroyer.ArmorGrade, destroyer.MaxSpeed, destroyer.BatteriesPerFlank, destroyer.BatteryGuns, destroyer.BatteryDamageFactor));
        Assert.All(destroyer.Turrets.Take(16), t => Assert.Equal((true, ".40", 2), (t.Place is "engine" or "outrigger", t.Calibre, t.Barrels)));
        Assert.Equal(new (string, string?)[] { ("nose", ".70"), ("tail", ".70") }, destroyer.Turrets.Skip(16).Select(t => (t.Place, t.Calibre)));
    }

    /// <summary>Sealth prints one set of two 2 inch guns. Legacy prints one set of 6 inch guns with no count, and 420
    /// tons for its seven gas cells. Neither prints a speed, so their roles' bands set it.</summary>
    [Fact]
    public void SealthAndLegacyResolveTheirJournalFigures()
    {
        var sealth = Shipped("sealth");
        Assert.Equal((539, 3, 12, ArmorGrade.Average, 27f, 14, 1, 2, 0.5f, 18, true), ((int)Math.Round(sealth.LengthM), sealth.GasBags, sealth.Engines, sealth.ArmorGrade, sealth.MaxSpeed, sealth.Turrets.Count, sealth.BatteriesPerFlank, sealth.BatteryGuns, sealth.BatteryDamageFactor, sealth.Reserve, sealth.Wires));
        var legacy = Shipped("legacy");
        Assert.Equal((805, 7, 18, ArmorGrade.Heavy, 18f, 21, 1, 3, 1.5f, 72, false), ((int)Math.Round(legacy.LengthM), legacy.GasBags, legacy.Engines, legacy.ArmorGrade, legacy.MaxSpeed, legacy.Turrets.Count, legacy.BatteriesPerFlank, legacy.BatteryGuns, legacy.BatteryDamageFactor, legacy.Reserve, legacy.Wires));
        Assert.Equal((9, 9), (legacy.Turrets.Count(t => t.Calibre == ".40"), legacy.Turrets.Count(t => t.Calibre == ".60")));
        Assert.Equal(new[] { "nose", "tail", "gondola" }, legacy.Turrets.Skip(18).Select(t => t.Place));
    }

    /// <summary>Zodiac, Zephir and River print the San Jacinto's hull and engines at their own sizes. River's 264 tons count
    /// four gas bags, and an override gives it the five of the original's Vostok. Each prints its nose and tail apart.</summary>
    [Fact]
    public void ZodiacZephirAndRiverResolveTheirJournalFigures()
    {
        static (int, int, int, ArmorGrade, int, int, int, float, int, string) Of(string name)
        {
            var c = Shipped(name);
            return ((int)Math.Round(c.LengthM), c.GasBags, c.Engines, c.ArmorGrade, c.Turrets.Count, c.BatteriesPerFlank, c.BatteryGuns, c.BatteryDamageFactor, c.Reserve, c.Nation);
        }

        Assert.Equal((612, 5, 10, ArmorGrade.Average, 13, 2, 3, 1.25f, 54, "hughes-aviation"), Of("zodiac"));
        Assert.Equal((612, 5, 10, ArmorGrade.Heavy, 14, 2, 3, 1.25f, 54, "german"), Of("zephir"));
        Assert.Equal((636, 5, 10, ArmorGrade.Average, 14, 2, 3, 1.25f, 18, "russian"), Of("river"));
        Assert.Equal(new[] { 69f, 70f, 60f }, new[] { "zodiac", "zephir", "river" }.Select(n => MathF.Round(Shipped(n).MaxSpeed / 0.44704f)));
        Assert.Equal(new (string, string, string?)[] { ("nose", "flak", null), ("tail", "flak", null) }, Shipped("zodiac").Turrets.Skip(11).Select(t => (t.Place, t.Kind, t.Calibre)));
        Assert.Equal(new (string, string?)[] { ("nose", ".70"), ("tail", ".70") }, Shipped("zephir").Turrets.Skip(12).Select(t => (t.Place, t.Calibre)));
        Assert.Equal(new (string, string?)[] { ("nose", ".70"), ("pod", ".70"), ("pod", ".70") }, Shipped("river").Turrets.Skip(11).Select(t => (t.Place, t.Calibre)));
    }

    /// <summary>Liberty prints 84 mph, faster than any band. It prints no armor or aircraft. Its class file
    /// arms it as a warship, and it keeps no reserve. Its weapons are the Pandora's: fifteen light guns, two flak and six a
    /// flank. A ball turret sits at each outrigger platform's tip and one at the stern. Its trapeze lowers through its bay doors.</summary>
    [Fact]
    public void LibertyResolvesItsJournalFigures()
    {
        var liberty = Shipped("liberty");
        Assert.Equal((559, 3, 12, ArmorGrade.Average, 18, 2, 0, "Empire State"), ((int)Math.Round(liberty.LengthM), liberty.GasBags, liberty.Engines, liberty.ArmorGrade, liberty.Turrets.Count, liberty.BatteriesPerFlank, liberty.Reserve, liberty.Nation));
        Assert.Equal(84 * 0.44704, liberty.MaxSpeed, 3);
        Assert.Equal(new[] { ("trapeze", 0.38f), ("side", 0.22f) }, liberty.Hooks.Select(h => (h.Kind, h.At)));
        Assert.Equal((12, 13), (liberty.Turrets.Count(t => t.Place == "outrigger"), liberty.Turrets.Count(t => t.Ball)));
        Assert.All(liberty.Turrets.Where(t => t.Ball), t => Assert.Contains(t.Place, new[] { "outrigger", "tail" }));
    }

    /// <summary>A warship splits its engine turrets between the tops of its nacelles and ball turrets on outriggers. A
    /// cargo hull or a liner keeps them all on top. A ball turret keeps its line's gun. The classes of eight broadside
    /// turrets stand them on booms, as their originals do.</summary>
    [Fact]
    public void WarshipsSplitTheirEngineTurretsWithOutriggers()
    {
        Assert.All(new[] { "altsoba", "echo", "kyritz", "legacy", "paladin", "ridgerunner", "sealth", "stonewall" }, name =>
        {
            var engines = Shipped(name).Turrets.Where(t => t.Place is "engine" or "outrigger").ToList();
            Assert.All(engines, t => Assert.Equal(t.Place == "outrigger", t.Ball));
            Assert.Contains(engines, t => t.Place == "engine");
            Assert.Contains(engines, t => t.Place == "outrigger");
        });
        Assert.DoesNotContain(CSVM.Session.World.ZeppelinCatalogue.Shipped.Classes.Values.Where(c => c.Role is "Cargo" or "Luxury Passenger" && c.Name != "liberty"), c => c.Turrets.Any(t => t.Ball));
        Assert.All(new[] { "river", "san_jacinto", "zephir", "zodiac" }, name =>
            Assert.Equal((8, 8), (Shipped(name).Turrets.Count(t => t.Place == "boom"), Shipped(name).Turrets.Count(t => t.Ball && t.Place == "boom"))));
        Assert.Equal(("engine", ".50", 2, false), Shipped("echo").Turrets.Select(t => (t.Place, t.Calibre, t.Barrels, t.Ball)).First());
    }

    /// <summary>The journal prints no lift for Lorain, Stratoliner and the five after them, so an override counts their gas bags. Altsoba's
    /// lift is a span, whose upper end counts.</summary>
    [Fact]
    public void ThePatrolsTheCarrierAndTheLinersResolveTheirJournalFigures()
    {
        static (int, int, int, float, int, int) Of(string name)
        {
            var c = Shipped(name);
            return ((int)Math.Round(c.LengthM), c.GasBags, c.Engines, c.MaxSpeed, c.Turrets.Count, c.Reserve);
        }

        Assert.Equal((286, 2, 6, 34f, 6, 18), Of("ridgerunner"));
        Assert.Equal((249, 2, 8, 34f, 10, 0), Of("altsoba"));
        Assert.Equal((628, 5, 10, 64 * 0.44704f, 15, 54), Of("paladin"));
        Assert.Equal((644, 4, 16, 34f, 4, 0), Of("lorain"));
        Assert.Equal((708, 5, 8, 18f, 0, 0), Of("stratoliner"));
        Assert.Equal((563, 6, 8, 18f, 1, 0), Of("cleveland"));
        Assert.Equal((483, 4, 4, 18f, 2, 0), Of("hercules"));
        Assert.Equal((684, 6, 10, 18f, 14, 0), Of("machiavellie"));
        Assert.Equal((322, 2, 4, 34f, 4, 0), Of("scimitar"));
        Assert.Equal((382, 3, 8, 34f, 3, 0), Of("sentinel"));
        var paladin = Shipped("paladin");
        Assert.Equal((1, 6, 1.5f), (paladin.BatteriesPerFlank, paladin.BatteryGuns, paladin.BatteryDamageFactor));
    }

    /// <summary>Armor goes by function: freighters and liners light, patrol and escort ships and armed freighters average,
    /// battleships and Paladin heavy. The two classes the journal prints "NA" for have none.</summary>
    [Fact]
    public void ArmorGoesByFunction()
    {
        static string Of(ArmorGrade grade) => string.Join(" ", CSVM.Session.World.ZeppelinCatalogue.Shipped.Classes.Values.Where(c => c.ArmorGrade == grade).Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.Equal("chicago imperial", Of(ArmorGrade.None));
        Assert.Equal("cargo_hull hercules lorain stratoliner", Of(ArmorGrade.Light));
        Assert.Equal("altsoba cleveland echo kyritz liberty ridgerunner river san_jacinto scimitar sealth sentinel zodiac", Of(ArmorGrade.Average));
        Assert.Equal("legacy machiavellie paladin stonewall zephir", Of(ArmorGrade.Heavy));
    }

    [Fact]
    public void AnOverrideReplacesAResolvedNumber() =>
        Assert.Equal(5, Resolve(Journal(string.Empty), "\"gas_bags\": 5").GasBags);

    [Theory]
    [InlineData("\"tonnage\": 1", "journal.tonnage")]
    [InlineData("\"role\": \"Yacht\"", "journal.role")]
    [InlineData("\"size\": \"Huge\"", "journal.size")]
    [InlineData("\"armor\": \"Plated\"", "journal.armor")]
    [InlineData("\"turrets\": [{ \"count\": 1, \"kind\": \"gun\", \"place\": \"nose\", \"calibre\": \".45\" }]", "journal.turrets[0].calibre")]
    [InlineData("\"siege_guns\": { \"sets\": 1, \"calibre\": \"8in\" }", "journal.siege_guns.calibre")]
    [InlineData("\"turrets\": [{ \"count\": 1, \"kind\": \"gun\", \"place\": \"engine\", \"calibre\": \".30\", \"mount\": \"side\" }]", "journal.turrets[0].mount")]
    [InlineData("\"turrets\": [{ \"count\": 1, \"kind\": \"gun\", \"place\": \"dorsal\", \"calibre\": \".30\", \"mount\": \"ball\" }]", "journal.turrets[0].mount")]
    public void AnUnknownKeyOrWordIsRefusedByName(string field, string key)
    {
        var e = Assert.Throws<InvalidDataException>(() => Resolve(Journal(field)));
        Assert.StartsWith($"test.json {key}:", e.Message);
    }

    [Fact]
    public void AnUnknownOverrideIsRefusedByName()
    {
        var e = Assert.Throws<InvalidDataException>(() => Resolve(Journal(string.Empty), "\"speed\": 3"));
        Assert.StartsWith("test.json overrides.speed:", e.Message);
    }

    [Fact]
    public void AStatNeitherTheClassNorItsRoleResolvesIsRefused()
    {
        string noLift = "{ \"journal\": { \"nation\": \"N\", \"maker\": \"M\", \"role\": \"Cargo\", \"size\": \"Small\", \"length_ft\": 800, \"engines\": 4 } }";
        Assert.StartsWith("test.json gas_bags:", Assert.Throws<InvalidDataException>(() => Resolve(noLift)).Message);
        var roles = Rules.Roles.ToDictionary(r => r.Key, r => r.Value);
        roles["Cargo"] = new ZeppelinRoleTemplate(null, "Average", ArmorGrade.Light);
        var rules = Rules with { Roles = roles };
        Assert.StartsWith("test.json max_speed:", Assert.Throws<InvalidDataException>(() => ZeppelinClass.Resolve("test.json", Encoding.UTF8.GetBytes(Journal(string.Empty)), rules)).Message);
    }

    [Fact]
    public void TheCargoHullFliesItsRoutesMotionOnItsOwnParts()
    {
        var cargo = Shipped("cargo_hull");
        Assert.Equal((true, ArmorGrade.Light, 5, 8, 4), (cargo.RouteMotion, cargo.ArmorGrade, cargo.GasBags, cargo.Engines, cargo.Turrets.Count));
        Assert.Equal((150f, 87.5f, 75f), (cargo.BagHp, cargo.EngineHp, cargo.TurretHp));
    }

    [Fact]
    public void AJournalClassFliesItsOwnMotion() => Assert.False(Shipped("echo").RouteMotion);

    [Fact]
    public void RouteMotionIsTrueOrFalse()
    {
        string json = Journal(string.Empty);
        Assert.StartsWith("test.json route_motion:", Assert.Throws<InvalidDataException>(() => Resolve(json.Insert(json.LastIndexOf('}'), ", \"route_motion\": \"yes\""))).Message);
    }

    [Fact]
    public void EachHookKindHasItsOwnApproach()
    {
        Assert.Equal(new[] { "side", "stern", "trapeze" }, Rules.Hooks.Keys.Order(StringComparer.Ordinal));
        var side = Rules.Hooks["side"];
        Assert.Equal((new Godot.Vector3(0f, 2.7f, 0f), 700f, 120f), (side.Offset, side.StartM, side.RadiusM));
        Assert.Equal(new Godot.Vector3(0f, -0.3f, 1f), Rules.Hooks["trapeze"].From);

        // On a hook point at the origin, the approach runs astern from the offset to its start and holds its radius.
        var frame = side.Frame(Godot.Transform3D.Identity);
        Assert.True(side.Holds(frame, new Godot.Vector3(0f, 2.7f, 300f)));
        Assert.True(side.Holds(frame, new Godot.Vector3(100f, 2.7f, 10f)));
        Assert.False(side.Holds(frame, new Godot.Vector3(0f, 2.7f, 710f)));
        Assert.False(side.Holds(frame, new Godot.Vector3(0f, 2.7f, -10f)));
        Assert.False(side.Holds(frame, new Godot.Vector3(130f, 2.7f, 10f)));
    }

    [Fact]
    public void AHookApproachWithNoDirectionIsRefused()
    {
        string rules = File.ReadAllText(Path.Combine(Folder, "rules.json")).Replace("\"from\": [0, 0, 1]", "\"from\": [0, 0, 0]");
        Assert.StartsWith("rules.json hooks.side.from:", Assert.Throws<InvalidDataException>(() => ZeppelinRules.Parse("rules.json", Encoding.UTF8.GetBytes(rules))).Message);
    }

    [Fact]
    public void ThreeShippedClassesListTheirHooks()
    {
        Assert.Equal(new[] { ("side", "starboard"), ("trapeze", (string?)null), ("stern", null) }, Shipped("cargo_hull").Hooks.Select(h => (h.Kind, h.Flank)));
        Assert.Equal(new[] { 0.55f }, Shipped("chicago").Hooks.Select(h => h.At));
        Assert.Equal(new[] { ("trapeze", 0.62f) }, Shipped("stonewall").Hooks.Select(h => (h.Kind, h.At)));
    }

    [Fact]
    public void AClassCountsTheHangarBaysItsShapeLists()
    {
        Assert.Equal((1, 1, 1, 2, 0), (Shipped("stonewall").Hangars, Shipped("chicago").Hangars, Shipped("echo").Hangars, Shipped("imperial").Hangars, Shipped("cargo_hull").Hangars));
        string json = Journal(string.Empty);
        json = json.Insert(json.LastIndexOf('}'), ", \"shape\": { \"hangars\": { \"at\": 0.5 } }");
        Assert.StartsWith("test.json shape.hangars:", Assert.Throws<InvalidDataException>(() => Resolve(json)).Message);
    }

    [Theory]
    [InlineData("--zeppelin-lab", "imperial", null, null)]
    [InlineData("--zeppelin-lab=chicago", "chicago", null, null)]
    [InlineData("--zeppelin-lab=legacy,medusa", "legacy", "medusa", null)]
    [InlineData("--zeppelin-lab=legacy,medusa,3", "legacy", "medusa", 3)]
    public void TheLabFlagFliesItsHullOnTheEmptyStage(string flag, string cls, string? owner, int? wear)
    {
        var spec = CSVM.Spec.SessionSpec.Parse(new[] { flag });
        Assert.True(spec.Kind.Fly && spec.World.EmptyStage && spec.World.ZeppelinLab);
        Assert.Equal((cls, owner, wear), (spec.World.ZeppelinClass, spec.World.ZeppelinOwner, spec.World.ZeppelinWear));
        Assert.False(CSVM.Spec.SessionSpec.Parse(new[] { "--zeppelin=echo" }).World.ZeppelinLab);
    }

    [Fact]
    public void TheDuelFlagGraftsItsOriginals_AndTheLabTakesAnOriginalsMission()
    {
        var duel = CSVM.Spec.SessionSpec.Parse(new[] { "--zeppelin-duel=hercules,C1/M04:piratezep" });
        Assert.True(duel.World.EmptyStage && duel.Det);
        Assert.Equal(new CSVM.Spec.ZeppelinDuelSpec("hercules", "C1/M04:piratezep", 500f, 300f), duel.World.ZeppelinDuel);
        Assert.Equal(("C1", "M04", "piratezep"), (duel.World.Chapter, duel.World.Mission, duel.World.Zep?.Record));
        Assert.Equal((800f, 60f), CSVM.Spec.SessionSpec.Parse(new[] { "--zeppelin-duel=echo,echo,800,60" }).World.ZeppelinDuel is { } d ? (d.RangeM, d.CapS) : default);
        Assert.Equal("pt11", CSVM.Spec.SessionSpec.Parse(new[] { "--zeppelin-duel=echo,echo" }).World.Zep?.Record);

        var lab = CSVM.Spec.SessionSpec.Parse(new[] { "--zeppelin-lab=C5/M03:beowulfzep" });
        Assert.Equal(("C5", "M03", "beowulfzep"), (lab.World.Chapter, lab.World.Mission, lab.World.Zep?.Record));
        var back = lab.WithLabHull("imperial");
        Assert.Equal(("C1", "IA1", "pt11", "imperial"), (back.World.Chapter, back.World.Mission, back.World.Zep?.Record, back.World.ZeppelinClass));
        Assert.Null(CSVM.Spec.WorldSpec.OriginalZeppelin("imperial"));
    }

    [Fact]
    public void AShapeAsksForWiresByTrueOrFalse_AndOnlyKyritzAndSealthDo()
    {
        var names = Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Where(n => n != "rules");
        Assert.Equal(new[] { "kyritz", "sealth" }, names.Where(name => Shipped(name).Wires).Order(StringComparer.Ordinal));
        string json = Journal(string.Empty);
        Assert.False(Resolve(json).Wires);
        Assert.True(Resolve(json.Insert(json.LastIndexOf('}'), ", \"shape\": { \"wires\": true }")).Wires);
        Assert.StartsWith("test.json shape.wires:", Assert.Throws<InvalidDataException>(() => Resolve(json.Insert(json.LastIndexOf('}'), ", \"shape\": { \"wires\": 1 }"))).Message);
    }

    [Theory]
    [InlineData("{ \"kind\": \"boom\", \"at\": 0.5 }", "test.json shape.hooks[0].kind:")]
    [InlineData("{ \"kind\": \"trapeze\" }", "test.json shape.hooks[0]")]
    [InlineData("{ \"kind\": \"trapeze\", \"at\": 0.5, \"side\": \"port\" }", "test.json shape.hooks[0]")]
    public void AnUnknownOrIncompleteHookIsRefusedByName(string hook, string message)
    {
        string json = Journal(string.Empty);
        json = json.Insert(json.LastIndexOf('}'), $", \"shape\": {{ \"hooks\": [ {hook} ] }}");
        Assert.StartsWith(message, Assert.Throws<InvalidDataException>(() => Resolve(json)).Message);
    }

    private static ZeppelinClass Shipped(string name) =>
        ZeppelinClass.Resolve(name + ".json", File.ReadAllBytes(Path.Combine(Folder, name + ".json")), Rules);

    private static ZeppelinClass Resolve(string json) => ZeppelinClass.Resolve("test.json", Encoding.UTF8.GetBytes(json), Rules);

    private static ZeppelinClass Resolve(string json, string overrides) =>
        Resolve(json.Insert(json.LastIndexOf('}'), $", \"overrides\": {{ {overrides} }}"));

    // A cargo class with every stat its role cannot fill, plus one more journal field that replaces a same-named default.
    private static string Journal(string field)
    {
        var fields = new System.Collections.Generic.Dictionary<string, string>
        {
            ["nation"] = "\"N\"", ["maker"] = "\"M\"", ["role"] = "\"Cargo\"", ["size"] = "\"Small\"",
            ["length_ft"] = "800", ["engines"] = "4", ["lift_tons"] = "100",
        };
        if (field.Length > 0)
        {
            int colon = field.IndexOf(':');
            fields[field[..colon].Trim().Trim('"')] = field[(colon + 1)..].Trim();
        }

        return "{ \"journal\": { " + string.Join(", ", fields.Select(f => $"\"{f.Key}\": {f.Value}")) + " } }";
    }
}
