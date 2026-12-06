using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The air race wager. The board converts a share of the offers on course worlds on a stream of its own, so every other
/// offer rolls as it did. The captain stakes cash before the start and the purse pays by finishing place.</summary>
public class CareerAirRaceTests
{
    // Every --career-seed= a suite, a menu aid or a unit test pins, whose first offer must keep its job.
    private static readonly ulong[] PinnedSeeds =
    {
        0, 1, 3, 5, 7, 8, 9, 10, 15, 32, 38, 46, 47, 50, 51, 63, 70, 108, 129, 136, 166, 179, 183, 360, 399, 598, 623, 656, 662, 1707, 2198,
        7711, 7717, 14136, 41414, 51234, 0xFAC7, 0x0B7_1095, 0x0badcafe0bad1dea, 0x1A0_3A4, 0x1E6_E2D5, 0x2E_99, 0x4A_01, 0x4A_03, 0x4A_06,
        0x57A, 0x7A_3E1, 0xA2, 0xA3, 0xA4, 0xA5, 0xA8, 0xB16, 0xC21, 0xC22, 0xC23, 0xC38, 0xC39, 0xC4A7, 0xC5_2026, 0xfeedfacecafebeef,
        0xDEF, 0xB0A2D, 0x462,
    };

    [Fact]
    public void TheBoard_ConvertsOnlyOffersOnCourseWorlds_OnItsOwnStream_AndEveryOtherOfferRollsAsBefore()
    {
        var tunes = CareerTunes.Default;
        var before = tunes with { AirRaceChance = 0 };
        int hostable = 0, races = 0;
        foreach (var port in CareerPorts.All)
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var (now, then) = (new ContractBoard(port), new ContractBoard(port));
                for (int day = 1; day <= 20; day += 4)
                {
                    now.Refresh(seed * 7919, day, tunes);
                    then.Refresh(seed * 7919, day, before);
                    Assert.Equal(then.Offers.Select(o => o.Id), now.Offers.Select(o => o.Id));
                    foreach (var (a, b) in then.Offers.Zip(now.Offers))
                    {
                        bool open = a.Id > 0 && port.Biome == null && a.Job is not (JobType.Recon or JobType.Smuggling) && CareerSorties.CanFly(port.World, JobType.AirRace);
                        bool drawn = CareerDice.For(seed * 7919, ContractBoard.AirRaceStream, a.Id).Unit(0) < tunes.AirRaceChance;
                        if (b.Job != JobType.AirRace)
                        {
                            Assert.False(drawn && open, $"{port.Id} offer {a.Id} drew an air race and kept its job");
                            Assert.Equal(a, b);
                            continue;
                        }

                        Assert.True(drawn && open);
                        Assert.Equal((a.Id, a.Threat, a.OfferedOn, a.ExpiresOn, a.Seed, a.Chapter), (b.Id, b.Threat, b.OfferedOn, b.ExpiresOn, b.Seed, b.Chapter));
                        Assert.Equal((0, EmployerKind.Nation, CareerPorts.All.First(p => p.World == port.World).Nation, (string?)null),
                            (b.Fee, b.Employer, b.EmployerFaction, b.TargetFaction));
                    }
                }

                hostable += now.Offers.Count(o => o.Id > 0 && port.Biome == null && CareerSorties.CanFly(port.World, JobType.AirRace));
                races += now.Offers.Count(o => o.Job == JobType.AirRace);
            }
        }

        Assert.InRange((double)races / hostable, tunes.AirRaceChance - 0.04, tunes.AirRaceChance + 0.03);
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffersJob_AndASeedLaunchNeverFliesARace()
    {
        Assert.All(PinnedSeeds, seed =>
        {
            var board = new ContractBoard();
            board.Refresh(seed, 1, CareerTunes.Default);
            Assert.Equal(ContractBoard.FirstOffer(seed), board.Offers[0]);
        });

        // A seed whose board's first offer is a race launches the job it converted.
        ulong raced = Enumerable.Range(0, 1000).Select(s => (ulong)s).First(s =>
        {
            var board = new ContractBoard();
            board.Refresh(s, 1, CareerTunes.Default);
            return board.Offers[0].Job == JobType.AirRace;
        });
        Assert.NotEqual(JobType.AirRace, ContractBoard.FirstOffer(raced).Job);
    }

    [Fact]
    public void ThePurse_PaysByPlace_AndNothingOutsideThePayingPlaces()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(new[] { 4000, 2000, 1000, 0, 0 }, Enumerable.Range(1, 5).Select(p => tunes.AirRacePurse(1000, p)));
        Assert.Equal(0, tunes.AirRacePurse(1000, 0));
        Assert.Equal(0, tunes.AirRacePurse(0, 1));
        Assert.Equal(0.0, tunes.FeeFactor(JobType.AirRace));
    }

    [Fact]
    public void TheStake_IsBoundByCashAndTheTunesMaximum()
    {
        var (state, race) = Accepted();
        Assert.Equal(System.Math.Min(state.Ledger.Cash, state.Tunes.AirRaceMaxStake), state.Jobs.MaxStake);
        Assert.False(state.Jobs.PlaceStake(0));
        Assert.False(state.Jobs.PlaceStake(state.Jobs.MaxStake + 1));
        Assert.True(state.Jobs.PlaceStake(state.Jobs.MaxStake));
        Assert.Equal(state.Jobs.MaxStake, state.Jobs.ActiveContract!.Stake);

        state.Ledger.Charge(state.Day, LedgerCategory.Wager, state.Ledger.Cash - 700);
        Assert.Equal(700, state.Jobs.MaxStake);
        Assert.False(state.Jobs.PlaceStake(701));

        var other = CareerState.New("Other Gang", 1, Starters(), CareerTunes.Default);
        other.Jobs.Accept(other.Voyage.Board.Offers.First(o => o.Job != JobType.AirRace).Id);
        Assert.False(other.Jobs.PlaceStake(100));
        Assert.Equal(race.Id, state.Jobs.ActiveContract!.Id);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 2)]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    [InlineData(0, 0)]
    public void ASettledRace_TakesTheStake_AndPaysThePurse(int place, int times)
    {
        var (state, race) = Accepted();
        Assert.True(state.Jobs.PlaceStake(1000));
        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = place is >= 1 and <= 3, RacePlace = place });
        var wager = state.Ledger.Entries.Where(e => e.Category == LedgerCategory.Wager).Sum(e => e.Cash);
        Assert.Equal((1000 * times) - 1000, wager);
        Assert.Equal((1000 * times, 1000), (outcome.Fee, outcome.Stake));
        Assert.Null(state.Jobs.ActiveContract);
        Assert.Equal(JobType.AirRace, race.Job);
    }

    [Fact]
    public void ADroppedRace_CostsNoStanding_WhereADroppedContractDoes()
    {
        var (state, race) = Accepted();
        var before = state.Standing.All.ToDictionary(s => s.Key, s => s.Value);
        state.Jobs.AbandonContract();
        Assert.Null(state.Jobs.ActiveContract);
        Assert.Equal(before, state.Standing.All.ToDictionary(s => s.Key, s => s.Value));

        // The control: the board's next non-race offer dropped costs its employer's standing.
        var other = state.Voyage.Board.Offers.First(o => o.Job != JobType.AirRace && o.Id != race.Id);
        state.Jobs.Accept(other.Id);
        state.Jobs.AbandonContract();
        Assert.NotEqual(before, state.Standing.All.ToDictionary(s => s.Key, s => s.Value));
    }

    [Fact]
    public void TheStake_SavesWithTheContract_AndASaveWithoutItLoads()
    {
        var (state, _) = Accepted();
        Assert.True(state.Jobs.PlaceStake(1500));
        string text = CareerStore.Serialize(state);
        Assert.Equal(1500, CareerStore.Deserialize(text)!.Jobs.ActiveContract!.Stake);
        string old = System.Text.RegularExpressions.Regex.Replace(text, @",\s*""stake""\s*:\s*1500|""stake""\s*:\s*1500\s*,", string.Empty);
        Assert.DoesNotContain("stake", old, System.StringComparison.Ordinal);
        Assert.Equal(0, CareerStore.Deserialize(old)!.Jobs.ActiveContract!.Stake);
    }

    [Fact]
    public void ARaceCourse_IsDrawnFromItsWorldsCourses_ByTheContractSeed()
    {
        var (_, race) = Accepted();
        Assert.Contains((race.Chapter!, CareerSorties.RaceCourse(race)!), CareerSorties.AllRaceCourses);
        Assert.Equal(CareerSorties.RaceCourse(race), CareerSorties.RaceCourse(race with { Id = 99 }));
        Assert.Equal(3, CareerBriefing.RaceLines(race, CareerTunes.Default).Count);
    }

    private static CustomPlaneDef[] Starters() =>
        new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 }).ToArray();

    // A fresh gang that accepted its board's first air race.
    private static (CareerState State, Contract Race) Accepted()
    {
        for (ulong seed = 1; ; seed++)
        {
            var state = CareerState.New("Racing Gang", seed, Starters(), CareerTunes.Default);
            if (state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.AirRace) is { } race)
            {
                state.Jobs.Accept(race.Id);
                return (state, race);
            }
        }
    }
}
