using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>#478: a pirate gang hires the gang on a share of the board's offers of a gang's job. The hire draws only on
/// <see cref="ContractBoard.PirateStream"/>, so an offer it leaves is the offer it was and every pinned seed keeps its roll.</summary>
public class CareerPirateEmployerTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private static readonly CareerTunes Never = Tunes with { Contracts = Tunes.Contracts with { PirateEmployerChance = 0.0 } };

    // Every --career-seed= and career seed a suite, a pose aid or a unit test pins.
    private static readonly ulong[] PinnedSeeds =
    {
        0, 1, 3, 7, 8, 9, 10, 15, 32, 1086, 46, 47, 50, 51, 63, 70, 108, 129, 136, 179, 284, 360, 399, 598, 623, 656, 2963, 1707, 2198, 7711, 7717,
        14136, 41414, 51234, 0xFAC7,
    };

    private static Factions Table => Factions.Shipped;

    [Fact]
    public void TheBoard_HiresOnlyOffersOfAGangsJob_OnItsOwnStream_AndEveryOtherOfferRollsAsBefore()
    {
        foreach (var port in CareerPorts.All)
        {
            for (ulong s = 1; s <= 20; s++)
            {
                var rivals = Rivals.Roll(s * 7919, Table, AceNames.Shipped, Tunes);
                var tuned = Offers(port, s * 7919, Tunes, rivals);
                var plain = Offers(port, s * 7919, Never, rivals);
                Assert.Equal(plain.Keys, tuned.Keys);
                foreach (var (id, was) in plain)
                {
                    var now = tuned[id];
                    bool drawn = CareerDice.For(s * 7919, ContractBoard.PirateStream, id).Unit(0) < Tunes.Contracts.PirateEmployerChance;
                    if (now.Employer != EmployerKind.Pirate)
                    {
                        Assert.False(drawn && Table.Offers(EmployerKind.Pirate, was.Job), $"{port.Id} offer {id} drew a gang's hire and kept its employer");
                        Assert.Equal(was, now);
                        continue;
                    }

                    // Only the employer and what it picks move: its faction, the target among its enemies, the double-cross.
                    Assert.True(Table.Offers(EmployerKind.Pirate, was.Job), $"{port.Id} offer {id}: a {was.Job} went to a gang");
                    Assert.True(drawn, $"{port.Id} offer {id} went to a gang off its draw");
                    Assert.Equal((was.Job, was.Threat, was.Fee, was.OfferedOn, was.ExpiresOn, was.Seed, was.Chapter, was.Generated),
                        (now.Job, now.Threat, now.Fee, now.OfferedOn, now.ExpiresOn, now.Seed, now.Chapter, now.Generated));
                }
            }
        }
    }

    [Fact]
    public void AGangsHire_FliesAGangsJob_AgainstAnEnemyNeverItself_AndFavoursTheGangsHomedInTheRegion()
    {
        int hires = 0, home = 0;
        double even = 0;
        foreach (var port in CareerPorts.All)
        {
            for (ulong s = 1; s <= 40; s++)
            {
                var rivals = Rivals.Roll(s * 7919, Table, AceNames.Shipped, Tunes);
                int homed = rivals.HomeTo(port.Region).Count;
                foreach (var offer in Offers(port, s * 7919, Tunes, rivals).Values.Where(o => o.Employer == EmployerKind.Pirate))
                {
                    var gang = Table.Of(offer.EmployerFaction)!;
                    Assert.Equal(FactionKind.PirateGang, gang.Kind);
                    Assert.Contains(offer.Job, gang.Jobs);
                    Assert.NotEqual(gang.Id, offer.TargetFaction);
                    Assert.Contains(offer.TargetFaction, gang.Enemies);
                    hires++;
                    home += rivals.HomeTo(port.Region).Contains(gang.Id) ? 1 : 0;

                    // A home gang weighs HomeGangWeight among the four gangs, every other gang one.
                    even += homed * (double)Tunes.Heat.HomeGangWeight / ((homed * Tunes.Heat.HomeGangWeight) + 4 - homed);
                }
            }
        }

        Assert.True(hires > 500, $"{hires} gang hires");
        Assert.InRange((double)home / hires, (even / hires) - 0.03, (even / hires) + 0.03);
    }

    [Fact]
    public void EveryRegion_OffersGangWork_AtTheTunedShare()
    {
        var hires = new Dictionary<CareerRegion, (int Hired, int Open, int Gang, int All)>();
        foreach (var port in CareerPorts.All)
        {
            for (ulong s = 1; s <= 60; s++)
            {
                var rivals = Rivals.Roll(s * 7919, Table, AceNames.Shipped, Tunes);
                foreach (var offer in Offers(port, s * 7919, Tunes, rivals).Values)
                {
                    var (hired, open, gang, all) = hires.GetValueOrDefault(port.Region);
                    hires[port.Region] = (hired + (offer.Employer == EmployerKind.Pirate ? 1 : 0), open + (Table.Offers(EmployerKind.Pirate, offer.Job) ? 1 : 0),
                        gang + (Table.Of(offer.EmployerFaction)?.Kind == FactionKind.PirateGang ? 1 : 0), all + 1);
                }
            }
        }

        Assert.Equal(System.Enum.GetValues<CareerRegion>().Length, hires.Count);
        Assert.All(hires, r =>
        {
            Assert.InRange((double)r.Value.Hired / r.Value.Open, Tunes.Contracts.PirateEmployerChance - 0.04, Tunes.Contracts.PirateEmployerChance + 0.04);

            // With the militias' and brokers' gangs beside the hires, about a third of every region's board is gang work.
            Assert.InRange((double)r.Value.Gang / r.Value.All, 0.28, 0.4);
        });
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffer_AndNoneDrawsUnderPointFour()
    {
        foreach (ulong seed in PinnedSeeds)
        {
            var board = new ContractBoard();
            board.Refresh(seed, 1, Never);
            var offer = ContractBoard.FirstOffer(seed);
            Assert.Equal(board.Offers[0], offer);
            Assert.True(!Table.Offers(EmployerKind.Pirate, offer.Job) || CareerDice.For(seed, ContractBoard.PirateStream, 1).Unit(0) >= 0.4, $"seed {seed}");
        }
    }

    [Fact]
    public void GangWork_DrawsABrokersHeatAndDoubleCross_AndMovesStandingWithTheGangAndItsTarget()
    {
        var hire = new Contract(1, JobType.Patrol, EmployerKind.Pirate, 2, 3000, 0, 5, 77, EmployerFaction: "black-hat", TargetFaction: "Pacifica");
        var won = new SortieResult { PrimaryMet = true };
        Assert.Equal(Heat.GainOf(hire with { Employer = EmployerKind.Broker }, won, Tunes, Table), Heat.GainOf(hire, won, Tunes, Table));
        Assert.Equal(Tunes.Heat.HeatBrokerWork + Tunes.Heat.HeatNationTarget, Heat.GainOf(hire, won, Tunes, Table));
        for (ulong seed = 0; seed < 200; seed++)
        {
            var offer = hire with { Seed = seed };
            Assert.Equal(ContractModifiers.Crosses(offer with { Employer = EmployerKind.Broker }, Standing.Neutral, Tunes), ContractModifiers.Crosses(offer, Standing.Neutral, Tunes));
        }

        var standing = new Standing();
        standing.Weigh(hire, met: true, Table, Tunes);
        Assert.Equal(Tunes.Heat.StandingGain, standing.Of("black-hat"));
        Assert.Equal(-Tunes.Heat.StandingTargetLoss, standing.Of("Pacifica"));
    }

    // Every offer a port's board holds over 40 days, by id.
    private static Dictionary<int, Contract> Offers(Port port, ulong seed, CareerTunes tunes, Rivals rivals)
    {
        var board = new ContractBoard(port);
        var all = new Dictionary<int, Contract>();
        for (int day = 1; day <= 40; day += 4)
        {
            board.Refresh(seed, day, tunes, rivals: rivals);
            foreach (var o in board.Offers)
            {
                all[o.Id] = o;
            }
        }

        return all;
    }
}
