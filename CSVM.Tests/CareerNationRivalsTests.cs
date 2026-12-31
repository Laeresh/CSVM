using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>F51 (#477): a nation hires the gang against its rival nations. The turn draws only on
/// <see cref="Factions.RivalStream"/>, so an offer it leaves is the offer it was and every pinned seed keeps its roll.</summary>
public class CareerNationRivalsTests
{
    private static readonly CareerTunes Tunes = PaidBoard.Tunes;

    private static readonly CareerTunes Never = PaidBoard.Tunes with { Heat = PaidBoard.Tunes.Heat with { RivalTargetChance = 0.0 } };

    private static readonly CareerTunes Always = new() { Heat = new() { RivalTargetChance = 1.0 } };

    // Every --career-seed= the engine suites, the pose aid and the unit tests pin.
    private static readonly ulong[] PinnedSeeds =
    {
        1, 3, 7, 8, 9, 10, 32, 1086, 46, 47, 51, 63, 70, 108, 129, 136, 179, 284, 399, 598, 623, 656, 2963, 1707, 14136, 0xFAC7,
    };

    private static Factions Table => Factions.Shipped;

    [Fact]
    public void EveryRivalNation_IsANationOfTheTable_TheyPairBothWays_AndEveryPortsNationHasOne()
    {
        var nations = Table.All.Where(f => f.Kind == FactionKind.Nation).ToList();
        Assert.All(Table.All.Where(f => f.Kind != FactionKind.Nation), f => Assert.Empty(f.RivalNations ?? new List<string>()));
        Assert.All(nations, n => Assert.All(n.RivalNations ?? new List<string>(), r =>
        {
            Assert.Equal(FactionKind.Nation, Table.Of(r)?.Kind);
            Assert.NotEqual(n.Id, r);
            Assert.Contains(n.Id, Table.Of(r)!.RivalNations!);
        }));
        Assert.All(CareerPorts.All.Select(p => Table.Of(p.Nation)!).Distinct(), n => Assert.NotEmpty(n.RivalNations!));
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void EveryBoard_DiffersFromNoTurn_OnlyInATurnedNationOffersTarget_AtTheTunedShare()
    {
        int eligible = 0;
        int turned = 0;
        foreach (var (port, at) in CareerPorts.All.Select((p, i) => (p, (ulong)i)))
        {
            int portEligible = 0;
            int portTurned = 0;
            for (ulong s = 1; s <= 200; s++)
            {
                // Seeds of their own per port: one seed rolls the same contract seeds on every board.
                ulong seed = (s * 7919) + (at << 32);
                var tuned = Offers(port, seed, Tunes);
                var plain = Offers(port, seed, Never);
                Assert.Equal(plain.Keys.OrderBy(k => k), tuned.Keys.OrderBy(k => k));
                foreach (var (id, was) in plain)
                {
                    var now = tuned[id];
                    var employer = Table.Of(was.EmployerFaction)!;
                    var rivals = employer.RivalNations ?? new List<string>();
                    bool can = was.Employer == EmployerKind.Nation && Factions.RivalJobs.Contains(was.Job) && rivals.Count > 0;
                    if (now != was)
                    {
                        Assert.True(can, $"{port.Id} seed {s} offer {id}: a {was.Employer} {was.Job} turned");
                        Assert.Equal(was, now with { TargetFaction = was.TargetFaction });
                        Assert.Contains(now.TargetFaction, rivals);
                    }

                    // An offer already on a rival cannot show its turn, so the share counts the rest.
                    if (can && !rivals.Contains(was.TargetFaction))
                    {
                        portEligible++;
                        portTurned += now != was ? 1 : 0;
                    }
                }
            }

            Assert.True(portEligible > 100, $"{port.Id}: {portEligible} nation offers");
            Assert.InRange((double)portTurned / portEligible, Tunes.Heat.RivalTargetChance - 0.1, Tunes.Heat.RivalTargetChance + 0.1);
            eligible += portEligible;
            turned += portTurned;
        }

        Assert.InRange((double)turned / eligible, Tunes.Heat.RivalTargetChance - 0.03, Tunes.Heat.RivalTargetChance + 0.03);
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffer_AndNoneDrawsUnderTheTune()
    {
        foreach (ulong seed in PinnedSeeds)
        {
            var board = new ContractBoard();
            board.Refresh(seed, 1, Never);
            Assert.Equal(board.Offers[0], ContractBoard.FirstOffer(seed));
            var offer = board.Offers[0];
            if (offer.Employer == EmployerKind.Nation && Factions.RivalJobs.Contains(offer.Job))
            {
                Assert.True(CareerDice.For(offer.Seed, Factions.RivalStream).Unit(0) >= Tunes.Heat.RivalTargetChance, $"seed {seed}");
            }
        }
    }

    [Fact]
    public void OnlyANationHiringAsANation_TurnsItsTarget_AndNeverOnAHuntAnEventOrABaseDefence()
    {
        var jobs = System.Enum.GetValues<JobType>().Where(j => j != JobType.Defence);
        foreach (var employer in System.Enum.GetValues<EmployerKind>())
        {
            foreach (var job in jobs)
            {
                for (int i = 0; i < 300; i++)
                {
                    var contract = new Contract(i, job, employer, 2, 0, 1, 5, (ulong)i * 104729, "C3");
                    var always = Table.Assign(contract, Always);
                    var never = Table.Assign(contract, Never);
                    bool turns = employer == EmployerKind.Nation && Factions.RivalJobs.Contains(job);
                    if (turns)
                    {
                        Assert.Contains(always.TargetFaction, Table.Of(always.EmployerFaction)!.RivalNations!);
                    }
                    else
                    {
                        Assert.Equal(never, always);
                    }

                    var evented = contract with { Event = EventSortieKind.Mutiny };
                    Assert.Equal(Table.Assign(evented, Never), Table.Assign(evented, Always));
                }
            }
        }

        var defence = new Contract(0, JobType.Defence, EmployerKind.Nation, 1, 0, 0, 0, 5, "C3");
        Assert.Same(defence, Table.Assign(defence, Always));
        Assert.DoesNotContain(JobType.Bounty, Factions.RivalJobs);
        Assert.DoesNotContain(JobType.Duel, Factions.RivalJobs);
    }

    [Fact]
    public void AWonRivalContract_RaisesTheEmployer_AndLowersTheTargetNation()
    {
        var turned = Enumerable.Range(0, 400)
            .Select(i => Table.Assign(new Contract(i, JobType.Strike, EmployerKind.Nation, 2, 1000, 1, 5, (ulong)i * 7919, "C3"), Tunes))
            .First(c => Table.Of(c.EmployerFaction)!.RivalNations!.Contains(c.TargetFaction!) && !Table.Of(c.EmployerFaction)!.Enemies.Contains(c.TargetFaction!));
        var standing = new Standing();
        standing.Weigh(turned, met: true, Table, Tunes);
        Assert.Equal(Tunes.Heat.StandingGain, standing.Of(turned.EmployerFaction));
        Assert.Equal(-Tunes.Heat.StandingTargetLoss, standing.Of(turned.TargetFaction));
        Assert.Equal(FactionKind.Nation, Table.Of(turned.TargetFaction)!.Kind);
    }

    // Every offer a port's board holds over 40 days, by id.
    private static Dictionary<int, Contract> Offers(Port port, ulong seed, CareerTunes tunes)
    {
        var board = new ContractBoard(port);
        var all = new Dictionary<int, Contract>();
        for (int day = 1; day <= 40; day += 4)
        {
            board.Refresh(seed, day, tunes);
            foreach (var o in board.Offers)
            {
                all[o.Id] = o;
            }
        }

        return all;
    }
}
