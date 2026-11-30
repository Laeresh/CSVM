using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The faction table and the employer and target every contract names. The table is the
/// committed file, bound for the assembly since <c>res://</c> needs the engine. The faction draw
/// moves no board draw, so every pinned suite seed keeps its job, threat and seed.</summary>
public class CareerFactionsTests
{
    private const ulong Seed = 0xFAC7;

    private static readonly string[] Pirates = { "Black Hat", "Black Swan", "Medusa", "Broadway Bomber" };

    private static Factions Table => Factions.Shipped;

    [Fact]
    public void TheTable_HoldsTheInstantActionGroups_InTheUsersKinds_AndNotThePlayersOwn()
    {
        string KindOf(string name) => Table.All.Single(f => f.Name == name).Kind.ToString();

        Assert.All(Pirates, n => Assert.Equal(nameof(FactionKind.PirateGang), KindOf(n)));
        Assert.All(new[] { "Blake Aviation", "Hughes Aviation" }, n => Assert.Equal(nameof(FactionKind.Corporation), KindOf(n)));
        Assert.All(new[] { "Sacred Trust", "Studio Security" }, n => Assert.Equal(nameof(FactionKind.SecurityCompany), KindOf(n)));
        Assert.Equal(nameof(FactionKind.Militia), KindOf("Hollywood Knight"));
        Assert.All(new[] { "British", "Russian", "German" }, n => Assert.Equal(nameof(FactionKind.Nation), KindOf(n)));
        Assert.DoesNotContain(Table.All, f => f.Name == InstantAction.PlayerMilitia || f.Livery == InstantAction.PlayerMilitia);

        // Every group but the player's flies its own livery.
        var groups = InstantAction.Militias.Select(m => m.Name).Where(n => n != InstantAction.PlayerMilitia).ToList();
        Assert.Equal(groups.OrderBy(n => n), Table.All.Where(f => f.Livery != null).Select(f => f.Livery!).OrderBy(n => n));
    }

    [Fact]
    public void TheTable_IsWellFormed_EveryEnemyAFaction_EveryPortOwnedByAMapNation()
    {
        var nations = CareerNations.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_nations.json"));
        var polygons = nations.Nations.Select(n => n.Name).ToHashSet();

        Assert.Equal(Table.All.Count, Table.All.Select(f => f.Id).Distinct().Count());
        Assert.All(Table.All, f =>
        {
            Assert.NotEmpty(f.Enemies);
            Assert.All(f.Enemies, e => Assert.NotNull(Table.Of(e)));
            Assert.DoesNotContain(f.Id, f.Enemies);
            Assert.NotEmpty(f.Jobs);
            Assert.DoesNotContain(JobType.Defence, f.Jobs);
        });

        // A map nation is a polygon's name, flies the shipped skins and owns a port.
        var mapNations = Table.All.Where(f => f.Kind == FactionKind.Nation && f.Livery == null).ToList();
        Assert.All(mapNations, f => Assert.Contains(f.Id, polygons));
        // A port's nation is the polygon it stands in: a map nation of the table, unless the table has none for it yet.
        var owned = CareerPorts.All.Where(p => Table.Of(p.Nation) != null).ToList();
        Assert.All(CareerPorts.All, p => Assert.Contains(p.Nation, polygons));
        Assert.All(owned, p => Assert.Equal(FactionKind.Nation, Table.Of(p.Nation)!.Kind));
        Assert.Equal(new[] { "Republic of Texas" }, CareerPorts.All.Select(p => p.Nation).Distinct().Where(n => Table.Of(n) == null));
        Assert.Equal(mapNations.Select(f => f.Id).OrderBy(n => n), owned.Select(p => p.Nation).Distinct().OrderBy(n => n));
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
                    Assert.NotNull(target);
                    var kinds = Factions.KindsOf(c.Employer);
                    Assert.Contains(employer!.Kind, kinds);
                    if (Table.All.Any(f => kinds.Contains(f.Kind) && f.Jobs.Contains(c.Job)))
                    {
                        Assert.Contains(c.Job, employer.Jobs);
                    }

                    Assert.Contains(target!.Id, employer.Enemies);
                    if (c.Job is JobType.ClientDefence or JobType.Escort or JobType.GroundDefence)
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
        // A port whose nation has no faction (Amarillo's Republic of Texas) hires as the port flying its world's does.
        foreach (var port in CareerPorts.All.Where(p => Table.Of(p.Nation) != null))
        {
            var hires = Enumerable.Range(0, 2000)
                .Select(i => Table.Assign(new Contract(i, JobType.Patrol, EmployerKind.Nation, 1, 0, 0, 0, (ulong)i * 7919, port.World), CareerTunes.Default))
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
    public void TheSortie_CarriesTheTargetsLivery_AndAMapNationFliesTheShippedSkins()
    {
        var contract = ContractBoard.FirstOffer(Seed);
        Assert.Equal(Table.Of(contract.TargetFaction)!.Livery, CareerSorties.SortieOf(contract, 0).Livery);
        Assert.Equal(contract.TargetFaction, CareerSorties.SortieOf(contract, 0).Target);
        Assert.Null(CareerSorties.SortieOf(contract with { TargetFaction = "Empire State" }, 0).Livery);
        Assert.Null(CareerSorties.SortieOf(contract with { TargetFaction = null }, 0).Livery);
    }

    // Each pinned --career-seed= suite's first offer, as the board rolled it before any faction.
    [Theory]
    [InlineData(14136UL, JobType.Patrol, 3, 15870224720561111187UL)]
    [InlineData(10UL, JobType.Patrol, 4, 5886406798780808996UL)]
    [InlineData(70UL, JobType.Strike, 3, 16341571705256496426UL)]
    [InlineData(3UL, JobType.Bounty, 3, 3970566105622742982UL)]
    [InlineData(129UL, JobType.Duel, 3, 3341905684178651877UL)]
    [InlineData(662UL, JobType.ClientDefence, 3, 8476718966207877444UL)]
    [InlineData(38UL, JobType.ClientDefence, 3, 5820559165559575703UL)]
    [InlineData(32UL, JobType.ZeppelinAssault, 3, 453425249278692893UL)]
    [InlineData(47UL, JobType.CargoRaid, 3, 3367958862886746145UL)]
    [InlineData(9UL, JobType.Escort, 3, 16307479332434564481UL)]
    [InlineData(51UL, JobType.GroundDefence, 3, 16791610379300194332UL)]
    [InlineData(46UL, JobType.Patrol, 2, 9253810349974942533UL)]
    public void EveryPinnedSuiteSeed_KeepsItsJobThreatAndSeed(ulong careerSeed, JobType job, int threat, ulong seed)
    {
        var offer = ContractBoard.FirstOffer(careerSeed);
        Assert.Equal((job, threat, seed), (offer.Job, offer.Threat, offer.Seed));
        Assert.NotNull(offer.EmployerFaction);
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
