using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The faction table and the employer and target every contract names. The table is the
/// committed file, bound for the assembly since <c>res://</c> needs the engine. The faction draw
/// moves no board draw, so every pinned suite seed keeps its job, threat and seed.</summary>
public class CareerFactionsTests
{
    private const ulong Seed = 0xFAC7;

    private static Factions Table => Factions.Shipped;

    [Fact]
    public void EveryLivery_IsAnInstantActionGroup_OnceEach_AndNeverThePlayersOwn()
    {
        var groups = InstantAction.Militias.Select(m => m.Name).Where(n => n != InstantAction.PlayerMilitia).ToHashSet();
        var liveries = Table.All.Where(f => f.Livery != null).Select(f => f.Livery!).ToList();
        Assert.All(liveries, l => Assert.Contains(l, groups));
        Assert.Equal(liveries.Count, liveries.Distinct().Count());
        Assert.DoesNotContain(Table.All, f => f.Name == InstantAction.PlayerMilitia || f.Livery == InstantAction.PlayerMilitia);
    }

    [Fact]
    public void TheTable_IsWellFormed_EveryEnemyAFaction_EveryPortOwnedByAMapNation()
    {
        var nations = CareerNations.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_nations.json"));
        var polygons = nations.Nations.Select(n => n.Name).ToHashSet();

        Assert.Equal(Table.All.Count, Table.All.Select(f => f.Id).Distinct().Count());
        Assert.All(Table.All.Where(f => f.Kind != FactionKind.Broker), f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Name));
            Assert.True(System.Enum.IsDefined(f.Kind), $"{f.Id}'s kind");
            Assert.NotEmpty(f.Enemies);
            Assert.All(f.Enemies, e => Assert.NotNull(Table.Of(e)));
            Assert.DoesNotContain(f.Id, f.Enemies);
            Assert.NotEmpty(f.Jobs);
            Assert.DoesNotContain(JobType.Defence, f.Jobs);
        });

        // A map nation is a polygon's name, wears a paint of its own and owns a port.
        var mapNations = Table.All.Where(f => f.Kind == FactionKind.Nation && f.Livery == null).ToList();
        Assert.All(mapNations, f => Assert.Contains(f.Id, polygons));
        Assert.All(mapNations, f => Assert.NotNull(f.Paint));
        // A port's nation is the polygon it stands in, and a map nation of the table.
        Assert.All(CareerPorts.All, p => Assert.Contains(p.Nation, polygons));
        Assert.All(CareerPorts.All, p => Assert.Equal(FactionKind.Nation, Table.Of(p.Nation)?.Kind));
        Assert.Equal(mapNations.Select(f => f.Id).OrderBy(n => n), CareerPorts.All.Select(p => p.Nation).Distinct().OrderBy(n => n));

        // A port's nation and the pirate gangs it fights are each other's enemies.
        Assert.All(CareerPorts.All.Select(p => Table.Of(p.Nation)!).Distinct(), n =>
            Assert.All(n.Enemies.Select(Table.Of).Where(e => e!.Kind == FactionKind.PirateGang), g => Assert.Contains(n.Id, g!.Enemies)));
    }

    [Fact]
    public void EveryContract_NamesAnEmployerOfItsKind_AndATargetAmongItsEnemies()
    {
        var state = Gang();
        int offers = 0;
        for (int day = 0; day < 60; day += 3)
        {
            state.AdvanceDays(3);
            foreach (var port in state.Voyage.Ports)
            {
                foreach (var c in port.Board.Offers)
                {
                    var employer = Table.Of(c.EmployerFaction);
                    var target = Table.Of(c.TargetFaction);
                    Assert.NotNull(employer);
                    if (c.Job == JobType.AirRace)
                    {
                        // An air race is the world's owner's, with no target.
                        Assert.Null(target);
                        continue;
                    }

                    Assert.NotNull(target);
                    var kinds = Factions.KindsOf(c.Employer);
                    Assert.Contains(employer!.Kind, kinds);
                    if (Table.All.Any(f => kinds.Contains(f.Kind) && f.Jobs.Contains(c.Job)))
                    {
                        Assert.Contains(c.Job, employer.Jobs);
                    }

                    // F51: a nation's offer may be turned on one of its rival nations (CareerNationRivalsTests).
                    if (employer.RivalNations?.Contains(target!.Id) == true && !employer.Enemies.Contains(target.Id))
                    {
                        offers++;
                        continue;
                    }

                    Assert.Contains(target!.Id, employer.Enemies);
                    if (c.Job is JobType.ClientDefence or JobType.Escort or JobType.GroundDefence
                        && employer.RivalNations?.Contains(target.Id) != true)
                    {
                        Assert.Equal(FactionKind.PirateGang, target.Kind);
                    }

                    offers++;
                }
            }
        }

        Assert.True(offers > 500, $"{offers} offers checked");
    }

    [Fact]
    public void ThePortsOwnNation_IsTheLikeliestNationEmployer()
    {
        // A generated port's contracts carry its stage, so they hire as its own nation, not its borrowed chapter's.
        foreach (var port in CareerPorts.All)
        {
            var hires = Enumerable.Range(0, 2000)
                .Select(i => Table.Assign(new Contract(i, JobType.Patrol, EmployerKind.Nation, 1, 0, 0, 0, (ulong)i * 7919, port.World, Generated: port.StageFor((ulong)i * 7919, CareerTunes.Default)), CareerTunes.Default))
                .GroupBy(c => c.EmployerFaction)
                .OrderByDescending(g => g.Count())
                .ToList();
            Assert.Equal(port.Nation, hires[0].Key);
        }
    }

    [Fact]
    public void ABaseDefence_NamesNoFaction()
    {
        var defence = new Contract(0, JobType.Defence, EmployerKind.Militia, 1, 0, 0, 0, 5, "C3");
        Assert.Same(defence, Table.Assign(defence, CareerTunes.Default));
        Assert.Null(Factions.None.Assign(defence with { Job = JobType.Patrol }, CareerTunes.Default).EmployerFaction);
    }

    [Fact]
    public void TheFactions_SurviveASave_AndAnOlderSaveRollsTheSameFromItsSeeds()
    {
        var state = Gang();
        state.AdvanceDays(4);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(state.Jobs.ActiveContract, loaded.Jobs.ActiveContract);

        // A version 3 save from before the factions: the same ids from each contract's seed.
        var json = JsonNode.Parse(text)!.AsObject();
        Assert.Equal(3, (int)json["version"]!);
        foreach (var contract in json["ports"]!.AsObject().SelectMany(p => p.Value!["board"]!["offers"]!.AsArray()).Append(json["activeContract"]))
        {
            Assert.NotNull(contract!["employerFaction"]);
            contract.AsObject().Remove("employerFaction");
            contract.AsObject().Remove("targetFaction");
        }

        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(state.Jobs.ActiveContract, older.Jobs.ActiveContract);
        Assert.All(state.Voyage.Ports.Zip(older.Voyage.Ports), p => Assert.Equal(p.First.Board.Offers, p.Second.Board.Offers));
    }

    [Fact]
    public void TheSortie_CarriesTheTargetsLivery_AndNoneForAMapNation()
    {
        var contract = ContractBoard.FirstOffer(Seed);
        Assert.Equal(Table.Of(contract.TargetFaction)!.Livery, CareerSorties.SortieOf(contract, 0).Livery);
        Assert.Equal(contract.TargetFaction, CareerSorties.SortieOf(contract, 0).Target);
        Assert.Null(CareerSorties.SortieOf(contract with { TargetFaction = CareerPorts.Start.Nation }, 0).Livery);
        Assert.Null(CareerSorties.SortieOf(contract with { TargetFaction = null }, 0).Livery);
    }

    // Each pinned --career-seed= suite's first offer, as the board rolled it before any faction.
    [Theory]
    [InlineData(14136UL, JobType.Patrol, 3, 15870224720561111187UL)]
    [InlineData(10UL, JobType.Patrol, 4, 5886406798780808996UL)]
    [InlineData(70UL, JobType.Strike, 3, 16341571705256496426UL)]
    [InlineData(1707UL, JobType.Strike, 3, 10333988126897653559UL)]
    [InlineData(108UL, JobType.Strike, 2, 12882400979064554684UL)]
    [InlineData(179UL, JobType.Patrol, 2, 9951570726537717244UL)]
    [InlineData(598UL, JobType.Bounty, 3, 13469625339353930865UL)]
    [InlineData(284UL, JobType.Duel, 3, 7823509028127330988UL)]
    [InlineData(662UL, JobType.ClientDefence, 3, 8476718966207877444UL)]
    [InlineData(38UL, JobType.ClientDefence, 3, 5820559165559575703UL)]
    [InlineData(32UL, JobType.ZeppelinAssault, 3, 453425249278692893UL)]
    [InlineData(47UL, JobType.CargoRaid, 3, 3367958862886746145UL)]
    [InlineData(9UL, JobType.Escort, 3, 16307479332434564481UL)]
    [InlineData(51UL, JobType.GroundDefence, 3, 16791610379300194332UL)]
    [InlineData(46UL, JobType.Patrol, 2, 9253810349974942533UL)]
    [InlineData(63UL, JobType.Recon, 2, 7374302895180970713UL)]
    [InlineData(399UL, JobType.Smuggling, 1, 13708246764262209212UL)]
    public void EveryPinnedSuiteSeed_KeepsItsJobThreatAndSeed(ulong careerSeed, JobType job, int threat, ulong seed)
    {
        var offer = ContractBoard.FirstOffer(careerSeed);
        Assert.Equal((job, threat, seed), (offer.Job, offer.Threat, offer.Seed));
        Assert.NotNull(offer.EmployerFaction);
    }

    [Fact]
    public void NoPirateGang_IsDrawnFarMoreThanTheOthers()
    {
        // Every port's boards over many seeds. The target is drawn evenly from the employer's enemies,
        // so each of the four gangs takes about a quarter of the gang targets.
        var gangs = new Dictionary<string, int>();
        foreach (var port in CareerPorts.All)
        {
            for (ulong s = 1; s <= 100; s++)
            {
                var board = new ContractBoard(port);
                board.Refresh(s * 7919, 1, CareerTunes.Default);
                foreach (var c in board.Offers.Where(o => Table.Of(o.TargetFaction ?? "")?.Kind == FactionKind.PirateGang))
                {
                    gangs[c.TargetFaction!] = gangs.GetValueOrDefault(c.TargetFaction!) + 1;
                }
            }
        }

        int total = gangs.Values.Sum();
        Assert.Equal(Table.All.Count(f => f.Kind == FactionKind.PirateGang), gangs.Count);
        Assert.All(gangs, g => Assert.InRange((double)g.Value / total, 0.2, 0.3));
    }

    [Fact]
    public void ARegionsOwnGangs_AreItsLikeliestTargets_AndTheOthersStillAppear()
    {
        var state = Gang();
        var region = state.Rivals.All[0].Home;
        var home = state.Rivals.HomeTo(region);
        var gangs = new Dictionary<string, int>();
        foreach (var port in CareerPorts.All.Where(p => p.Region == region))
        {
            for (ulong s = 1; s <= 200; s++)
            {
                var board = new ContractBoard(port);
                board.Refresh(s * 7919, 1, CareerTunes.Default, rivals: state.Rivals);
                foreach (var c in board.Offers.Where(o => Table.Of(o.TargetFaction ?? "")?.Kind == FactionKind.PirateGang))
                {
                    gangs[c.TargetFaction!] = gangs.GetValueOrDefault(c.TargetFaction!) + 1;
                }
            }
        }

        var others = gangs.Where(g => !home.Contains(g.Key)).ToList();
        Assert.Equal(Table.All.Count(f => f.Kind == FactionKind.PirateGang), gangs.Count);
        Assert.NotEmpty(others);
        Assert.All(home, h => Assert.True(gangs[h] > 2 * others.Max(o => o.Value), $"{h} {gangs[h]} against {string.Join(", ", others)}"));
    }

    [Fact]
    public void APaint_IsReadAndPainted_ItsPicturesLookedUpByName()
    {
        var table = Factions.Parse("""
            { "factions": [ { "id": "texas", "kind": "Nation", "livery": null, "enemies": ["x"], "jobs": ["Patrol"],
              "paint": { "pattern": "british", "colors": [[10, 20, 30], [40, 50, 60], [70, 80, 90]], "decals": [21, 7, 8],
                         "pictures": [null, "star", "gone"], "aceOwnDecals": true } } ] }
            """);
        var paint = table.Of("texas")!.Paint!;
        var star = new byte[4];
        var scheme = paint.Scheme("player_fury", name => name == "star" ? star : null);

        Assert.Equal("british", scheme.Pattern);
        Assert.Equal(PaintScheme.FromBytes(40, 50, 60), scheme.Color2);
        Assert.Equal((21, 7, 8), (scheme.NoseDecal, scheme.TailDecal, scheme.WingDecal));
        Assert.Equal(new byte[]?[] { null, star, null }, scheme.CustomDecals);
        Assert.Equal(FactionPaint.WhereMissing, scheme.WhereMissing);
        var bare = new FactionPaint { Decals = { 21, FactionPaint.NoDecal, 7 } }.Scheme("player_fury", _ => null);
        Assert.Equal(new[] { false, true, false }, bare.CustomDecals!.Select(d => d != null && d.Length == DecalPixels.Bytes && d.All(b => b == 0)));
        Assert.False(paint.AceOwnPaint);
        Assert.True(paint.AceOwnDecals);
    }

    [Theory]
    [InlineData(false, false, "fortune", 1)]
    [InlineData(true, false, "blackhat", 1)]
    [InlineData(false, true, "fortune", 30)]
    [InlineData(true, true, "blackhat", 30)]
    public void AnAce_WearsTheFactionPaint_SaveWhatItsFlagsKeepItsOwn(bool ownPaint, bool ownDecals, string pattern, int nose)
    {
        var paint = new FactionPaint { AceOwnPaint = ownPaint, AceOwnDecals = ownDecals };
        var faction = new PaintScheme { Pattern = "fortune", NoseDecal = 1 };
        var own = new PaintScheme { Pattern = "blackhat", NoseDecal = 30 };

        var ace = FactionPaint.Ace(paint, faction, own)!;

        Assert.Equal((pattern, nose), (ace.Pattern, ace.NoseDecal));
        Assert.Equal(("fortune", 1, "blackhat", 30), (faction.Pattern, faction.NoseDecal, own.Pattern, own.NoseDecal));
        Assert.Same(own, FactionPaint.Ace(null, null, own));
        Assert.Equal("fortune", FactionPaint.Ace(new FactionPaint { AceOwnDecals = true }, faction, null)!.Pattern);
    }

    [Fact]
    public void EveryShippedPaint_NamesAPatternOrAShippedJob_ThreeColours_AndStockDecals()
    {
        string[] patterns = { "fortune", "blake", "hughes", "medusas", "blckswan", "studio", "british", "broadway", "blackhat", "sactrust", "german", "itstaxi", "hollywd", "cccp" };
        patterns = patterns.Concat(PaintJobs.OpenShipped(folder: ShippedPaintTests.Repository).Jobs.Keys).ToArray();
        Assert.All(Table.All.Where(f => f.Paint != null), f =>
        {
            var paint = f.Paint!;
            Assert.Contains(paint.Pattern, patterns);
            Assert.Equal(3, paint.Colors.Count);
            Assert.All(paint.Colors, c => Assert.True(c.Length == 3 && c.All(v => v is >= 0 and <= 255), f.Id));
            Assert.Equal(3, paint.Decals.Count);
            Assert.All(paint.Decals, d => Assert.InRange(d, FactionPaint.NoDecal, 49));
            Assert.True((paint.Pictures?.Count ?? 0) <= 3, f.Id);
        });
    }

    /// <summary>Binds <see cref="Factions.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        Factions.Shipped = Factions.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_factions.json"));

    private static CareerState Gang()
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Faction Gang", Seed, new[] { warhawk }, new CareerTunes { StartingCash = 1_000_000 });
    }
}
