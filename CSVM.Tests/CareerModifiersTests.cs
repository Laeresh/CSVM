using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 A3: a contract's weather, night, hidden ambush and hidden bonuses. The roll is
/// pure in the seed on a stream of its own. A one-weather world never rolls weather. The board
/// shows hidden items up to the radio room's reveal, the ambush first.</summary>
public class CareerModifiersTests
{
    private const int Seeds = 4000;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    // Two variants on C4 and none on C3, by day; C5 at night with none.
    private static readonly CareerWeather Table = CareerWeather.Parse(CareerWeather.Write(
        new Dictionary<string, (bool Night, bool Wet, IReadOnlyList<WeatherVariant> Variants)>
        {
            ["C3"] = (false, false, Array.Empty<WeatherVariant>()),
            ["C4"] = (false, false, new[] { new WeatherVariant("M01", "fog"), new WeatherVariant("M05", "rain, fog") }),
            ["C5"] = (true, false, Array.Empty<WeatherVariant>()),
        }));

    [Fact]
    public void TheRoll_IsPureInTheSeed_AndRevealingChangesNothing()
    {
        foreach (var contract in Contracts("C4").Take(200))
        {
            var a = ContractModifiers.Roll(contract, Table, Tunes);
            for (int shown = 0; shown <= 4; shown++)
            {
                _ = (a.AmbushShown(shown), a.BonusesShown(shown), a.Threat(contract.Threat, shown, Tunes), a.Fee(contract.Fee, Tunes));
            }

            var b = ContractModifiers.Roll(contract, Table, Tunes);
            Assert.Equal((a.Weather, a.Night, a.Ambush), (b.Weather, b.Night, b.Ambush));
            Assert.Equal(a.Bonuses, b.Bonuses);
        }
    }

    [Fact]
    public void TheRoll_DependsOnlyOnTheSeedAndWorld_NotTheContractsOtherFields()
    {
        var contract = Contract(77, "C4");
        var moved = contract with { Id = 9, OfferedOn = 40, ExpiresOn = 44, Employer = EmployerKind.Nation, Terms = new Negotiation(1, 1, 0) };
        var a = ContractModifiers.Roll(contract, Table, Tunes);
        var b = ContractModifiers.Roll(moved, Table, Tunes);
        Assert.Equal((a.Weather, a.Ambush), (b.Weather, b.Ambush));
        Assert.Equal(a.Bonuses, b.Bonuses);
        Assert.NotEqual(ContractModifiers.Stream, "mission");
    }

    [Fact]
    public void TheOdds_AreTheTunes()
    {
        var rolls = Contracts("C4").Select(c => ContractModifiers.Roll(c, Table, Tunes)).ToList();
        Assert.InRange(rolls.Count(m => m.Weather != null) / (double)Seeds, Tunes.Contracts.WeatherChance - 0.03, Tunes.Contracts.WeatherChance + 0.03);
        Assert.InRange(rolls.Count(m => m.Ambush) / (double)Seeds, Tunes.Contracts.ContractAmbushChance - 0.03, Tunes.Contracts.ContractAmbushChance + 0.03);
        Assert.InRange(rolls.Sum(m => m.Bonuses.Count) / (double)Seeds, (2 * Tunes.Contracts.BonusChance) - 0.05, (2 * Tunes.Contracts.BonusChance) + 0.05);
        Assert.Contains(rolls, m => m.Weather?.Mission == "M01");
        Assert.Contains(rolls, m => m.Weather?.Mission == "M05");
        Assert.Contains(rolls, m => m.Bonuses.Count == 2);
        Assert.All(rolls, m => Assert.InRange(m.Bonuses.Count, 0, Tunes.Contracts.MaxBonuses));
        Assert.All(rolls, m => Assert.Equal(m.Bonuses.Count, m.Bonuses.Select(b => b.Kind).Distinct().Count()));
    }

    [Fact]
    public void AOneWeatherWorld_NeverRollsWeather_AndNightIsTheWorlds()
    {
        Assert.All(Contracts("C3").Concat(Contracts("C5")), c => Assert.Null(ContractModifiers.Roll(c, Table, Tunes).Weather));
        Assert.True(ContractModifiers.Roll(Contract(1, "C5"), Table, Tunes).Night);
        Assert.False(ContractModifiers.Roll(Contract(1, "C4"), Table, Tunes).Night);
        Assert.All(Contracts("C1").Take(200), c => Assert.Null(ContractModifiers.Roll(c, CareerWeather.None, Tunes).Weather));
    }

    [Fact]
    public void TheCommittedTable_GivesC3AndC5NoWeather_AndC1BAndC5Night()
    {
        var committed = CareerWeather.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json"));
        Assert.Empty(committed.Variants("C3"));
        Assert.Empty(committed.Variants("C5"));
        Assert.NotEmpty(committed.Variants("C4"));
        Assert.Equal(new[] { "C1B", "C5" }, CareerPorts.All.Select(p => p.World).Distinct().Where(committed.Night).OrderBy(w => w, StringComparer.Ordinal));
    }

    [Fact]
    public void TheWeather_ShiftsTheFeeAndThreat_AndTheAmbushOnlyOnceShown()
    {
        var contract = Contract(1, "C4") with { Threat = 2, Fee = 3000 };
        var clear = new ContractModifiers(null, false, true, Array.Empty<BonusObjective>());
        var rain = new ContractModifiers(new WeatherVariant("M05", "rain, fog"), false, true, Array.Empty<BonusObjective>());

        Assert.Equal((3000, 2, 3), (clear.Fee(contract.Fee, Tunes), clear.Threat(contract.Threat, 0, Tunes), clear.Threat(contract.Threat, 1, Tunes)));
        Assert.Equal((3450, 3, 4), (rain.Fee(contract.Fee, Tunes), rain.Threat(contract.Threat, 0, Tunes), rain.Threat(contract.Threat, 1, Tunes)));
        Assert.Equal(5, rain.Threat(5, CareerTunes.RevealAll, Tunes));
    }

    [Fact]
    public void BonusesSuitTheirJobs_AndPayAShareOfTheBaseFee()
    {
        var kinds = new[] { JobType.Patrol, JobType.Strike }
            .SelectMany(job => Contracts("C4").Take(500).Select(c => c with { Job = job }))
            .SelectMany(c => ContractModifiers.Roll(c, Table, Tunes).Bonuses.Select(b => (b, c.Fee)))
            .ToList();
        Assert.Equal(new[] { BonusKind.UnderTime, BonusKind.WeaponKill }, kinds.Select(k => k.b.Kind).Distinct().OrderBy(k => k));
        Assert.All(kinds, k => Assert.Equal((int)Math.Round(k.Fee * Tunes.Contracts.BonusPayShare, MidpointRounding.AwayFromZero), k.b.Pay));
        Assert.All(kinds.Where(k => k.b.Kind == BonusKind.UnderTime), k => Assert.Equal(Tunes.Contracts.BonusTimeSeconds, k.b.Seconds));
        Assert.Contains(kinds, k => k.b.Kind == BonusKind.WeaponKill && k.b.Weapon == BonusWeapon.Rockets);

        Assert.False(Tunes.Contracts.BonusSuits(BonusKind.NoTransportLost, JobType.Patrol));
        Assert.False(Tunes.Contracts.BonusSuits(BonusKind.CaptureInsteadOfDestroy, JobType.Strike));
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.UnderTime, JobType.Strike));

        // A later job appends itself to a kind's row; here the patrol stands in for the escort.
        var escort = new CareerTunes { Contracts = new() { BonusJobs = new Dictionary<BonusKind, IReadOnlyList<JobType>> { [BonusKind.NoTransportLost] = new[] { JobType.Patrol } } } };
        Assert.Contains(Contracts("C4").Take(500), c => ContractModifiers.Roll(c, Table, escort).Bonuses.Any(b => b.Kind == BonusKind.NoTransportLost));
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 1, 0)]
    [InlineData(3, 1, 2)]
    public void TheBoardReveals_UpToTheRadioRoom_AmbushFirst_AndNothingWithoutAnOperator(int level, int ambushShown, int bonusesShown)
    {
        var full = Contracts("C4").Select(c => (c, m: ContractModifiers.Roll(c, Table, Tunes))).First(x => x.m.Ambush && x.m.Bonuses.Count == 2);
        var state = Gang();
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, level);

        int none = state.Jobs.Reveals(full.m.Hidden);
        Assert.Equal((0, false, 0), (none, full.m.AmbushShown(none), full.m.BonusesShown(none).Count));
        Assert.Equal(full.c.Threat + (full.m.Weather == null ? 0 : 1), full.m.Threat(full.c.Threat, none, Tunes));

        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        int shown = state.Jobs.Reveals(full.m.Hidden);
        Assert.Equal((ambushShown == 1, bonusesShown), (full.m.AmbushShown(shown), full.m.BonusesShown(shown).Count));
        Assert.Equal(full.m.Bonuses.Take(bonusesShown), full.m.BonusesShown(shown));

        // With no ambush the first reveal goes to the first bonus.
        var quiet = Contracts("C4").Select(c => ContractModifiers.Roll(c, Table, Tunes)).First(m => !m.Ambush && m.Bonuses.Count == 2);
        Assert.Equal(quiet.Bonuses.Take(Math.Min(2, ambushShown + bonusesShown)), quiet.BonusesShown(state.Jobs.Reveals(quiet.Hidden)));
    }

    [Fact]
    public void AnAcceptedContract_SavesNoModifier_AndRollsTheSameAfterALoad()
    {
        var state = Gang();
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        string text = CareerStore.Serialize(state);

        // The rivals' aces carry names, one of which ("Fairweather") holds a key word.
        var saved = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        saved.Remove("rivals");
        Assert.DoesNotContain("weather", saved.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bonus", saved.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        var loaded = CareerStore.Deserialize(text)!.Jobs.ActiveContract!;
        var a = ContractModifiers.Roll(contract, Table, Tunes);
        var b = ContractModifiers.Roll(loaded, Table, Tunes);
        Assert.Equal((a.Weather, a.Night, a.Ambush), (b.Weather, b.Night, b.Ambush));
        Assert.Equal(a.Bonuses, b.Bonuses);
    }

    [Fact]
    public void AMenuSortie_FliesTheWeatherTheBoardRolled_EachVariantAndNone()
    {
        // The session rolls from the contract it rebuilds out of the launch spec, not the board's own.
        var committed = CareerWeather.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json"));
        var rolls = Contracts("C4").Take(400).Select(contract =>
        {
            var spec = SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), CareerSorties.ChapterOf(contract),
                CareerSorties.SortieOf(contract, 0), new[] { "player_bhawk" });
            var rebuilt = CareerSorties.ContractFor(spec.World)!.Value.Contract;
            return (Board: ContractModifiers.Roll(contract, committed, Tunes).Weather?.Mission, Flown: ContractModifiers.Roll(rebuilt, committed, Tunes).Weather?.Mission);
        }).ToList();

        Assert.All(rolls, r => Assert.Equal(r.Board, r.Flown));
        Assert.Equal(new[] { "-", "M01", "M05" }, rolls.Select(r => r.Board ?? "-").Distinct().OrderBy(m => m, StringComparer.Ordinal));

        // The career-weather-flown suite's C4 sortie, seed 3, flies M05's weather.
        Assert.Equal("M05", ContractModifiers.Roll(Contract(3, "C4"), committed, Tunes).Weather?.Mission);
    }

    private static IEnumerable<Contract> Contracts(string chapter) =>
        Enumerable.Range(1, Seeds).Select(s => Contract((ulong)s, chapter));

    private static Contract Contract(ulong seed, string chapter) =>
        new(1, JobType.Patrol, EmployerKind.Broker, 3, 2000, 1, 5, seed, chapter);

    private static CareerState Gang()
    {
        var planes = Enumerable.Range(0, 2).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Sky Gang", 0x4A_03, planes, CareerTunes.Default);
    }
}
