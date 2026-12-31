using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The gang's standing with each faction, which a contract moves. It changes the board, the
/// negotiation, a port's shelf and its mooring. A career at 0 rolls as before.</summary>
public class CareerStandingTests
{
    private const ulong Seed = 0x57A;

    private static readonly CareerTunes Tunes = PaidBoard.Tunes;

    [Fact]
    public void AMetContract_RaisesTheEmployerMoreThanItLowersTheTarget_AndMovesNoOtherFaction()
    {
        var contract = new Contract(1, JobType.Patrol, EmployerKind.Nation, 1, 0, 0, 0, 1, "C3", EmployerFaction: "Kingdom of Hawaii", TargetFaction: "black-hat");
        var standing = new Standing();

        standing.Weigh(contract, met: true, Factions.Shipped, Tunes);

        Assert.Equal(Tunes.Heat.StandingGain, standing.Of("Kingdom of Hawaii"));
        Assert.Equal(-Tunes.Heat.StandingTargetLoss, standing.Of("black-hat"));
        Assert.All(new[] { "black-swan", "medusa", "broadway-bomber" }, id => Assert.Equal(0, standing.Of(id)));
        Assert.True(Tunes.Heat.StandingGain > Tunes.Heat.StandingTargetLoss);
        Assert.Equal(0, standing.Of("Pacifica"));

        // A failure costs only the employer.
        standing.Weigh(contract, met: false, Factions.Shipped, Tunes);
        Assert.Equal(Tunes.Heat.StandingGain - Tunes.Heat.StandingFailedLoss, standing.Of("Kingdom of Hawaii"));
        Assert.Equal(-Tunes.Heat.StandingTargetLoss, standing.Of("black-hat"));

        standing.Change("black-hat", -1000);
        Assert.Equal(Standing.Min, standing.Of("black-hat"));
        standing.Change("black-hat", 100);
        Assert.False(standing.All.ContainsKey("black-hat"));
    }

    [Fact]
    public void CompleteSortie_WeighsTheStanding_AndABaseDefenceMovesNone()
    {
        var state = Gang();
        var offer = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        state.CompleteSortie(new SortieResult { PrimaryMet = true });

        Assert.Equal(Tunes.Heat.StandingGain, state.Standing.Of(offer.EmployerFaction));
        Assert.Equal(-Tunes.Heat.StandingTargetLoss, state.Standing.Of(offer.TargetFaction));

        var before = state.Standing.All.ToList();
        state.Jobs.PendingDefence = state.Voyage.Moored;
        state.Jobs.TakeDefence();
        state.CompleteSortie(new SortieResult { PrimaryMet = false });
        Assert.Equal(before, state.Standing.All.ToList());
    }

    [Fact]
    public void AbandoningAContract_CostsItsEmployerHalfTheSuccessGain_AndNothingElse()
    {
        var state = Gang();
        // A broker's commission costs its broker too (CareerBrokerTests).
        var offer = state.Jobs.Accept(state.Voyage.Board.Offers.First(o => o.Employer != EmployerKind.Broker).Id)!;
        state.Standing.Change("Pacifica", 30);
        var won = new Standing();
        won.Weigh(offer, met: true, Factions.Shipped, Tunes);
        int gain = won.Of(offer.EmployerFaction);
        var (others, cash, debt, lines, heat, fame) = (state.Standing.All.ToList(), state.Ledger.Cash, state.Ledger.Debt, state.Ledger.Entries.Count, state.Notoriety.Heat, state.Notoriety.Fame);

        state.Jobs.AbandonContract();

        Assert.Null(state.Jobs.ActiveContract);
        Assert.True(gain > 1, $"gain {gain}");
        Assert.Equal(-(int)Math.Round(gain / 2.0, MidpointRounding.AwayFromZero), state.Standing.Of(offer.EmployerFaction));
        Assert.Equal(others, state.Standing.All.Where(s => s.Key != offer.EmployerFaction).ToList());
        Assert.Equal((cash, debt, lines, heat, fame), (state.Ledger.Cash, state.Ledger.Debt, state.Ledger.Entries.Count, state.Notoriety.Heat, state.Notoriety.Fame));

        // An odd gain rounds the half away from zero, as standing's other shares do.
        var odd = new Standing();
        odd.Abandon(offer, new CareerTunes { Heat = new() { StandingGain = 7 } });
        Assert.Equal(-4, odd.Of(offer.EmployerFaction));
    }

    [Fact]
    public void ABaseDefenceOrAnEventSortie_AbandonsWithoutStanding()
    {
        var state = Gang();
        state.Jobs.PendingDefence = state.Voyage.Moored;
        state.Jobs.TakeDefence();
        state.Jobs.AbandonContract();
        Assert.Empty(state.Standing.All);

        // The merchant's defence names the port's nation as its employer, and still owes it nothing.
        state.Jobs.PendingEventSortie = EventSortieKind.MerchantDefence;
        var merchant = state.Jobs.TakeEventSortie()!;
        Assert.NotNull(merchant.EmployerFaction);
        state.Jobs.AbandonContract();
        Assert.Null(state.Jobs.ActiveContract);
        Assert.Empty(state.Standing.All);
    }

    [Fact]
    public void AtNeutral_TheBoardRollsAsWithoutStanding()
    {
        Assert.Equal(Offers(null), Offers(new Standing()));
        Assert.Equal(Offers(null), Offers(Everyone(24)));
        Assert.Equal(Offers(null), Offers(Everyone(-25)));
    }

    [Fact]
    public void AHatedFaction_StillOffersItsWork_AtAWorseFee()
    {
        var plain = Offers(null);
        var hated = Offers(Everyone(Standing.Min));

        Assert.Equal(plain.Count, hated.Count);
        Assert.All(plain.Zip(hated), p =>
        {
            // B13: a hated employer's offer may also hide a double-cross.
            Assert.Equal(p.First with { Fee = 0, DoubleCross = false }, p.Second with { Fee = 0, DoubleCross = false });
            // An air race pays no fee, only its purse.
            Assert.True(p.Second.Fee < p.First.Fee || p.First.Job == JobType.AirRace, $"offer {p.First.Id}: {p.Second.Fee} against {p.First.Fee}");
        });
    }

    [Fact]
    public void ATrustedFaction_OffersTheRicherThreatDraw_AndSometimesASupportFlight()
    {
        var plain = Offers(null);
        var trusted = Offers(Everyone(70));

        Assert.All(plain.Zip(trusted), p =>
        {
            Assert.Equal(p.First with { Threat = 0, Fee = 0 }, p.Second with { Threat = 0, Fee = 0, Support = false });
            Assert.True(p.Second.Threat >= p.First.Threat);
            if (p.Second.Threat == p.First.Threat)
            {
                // The factor lands before the rounding to the hundred.
                Assert.InRange(p.Second.Fee, (p.First.Fee * PaidBoard.Tunes.Contracts.StandingFeeFactors[Standing.Trusted]) - 100, (p.First.Fee * PaidBoard.Tunes.Contracts.StandingFeeFactors[Standing.Trusted]) + 100);
            }
        });
        Assert.Contains(plain.Zip(trusted), p => p.Second.Threat > p.First.Threat);
        Assert.Contains(trusted, c => c.Support);
        Assert.Contains(trusted, c => !c.Support);
        Assert.DoesNotContain(plain, c => c.Support);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(24, 0)]
    [InlineData(25, 1)]
    [InlineData(59, 1)]
    [InlineData(60, 2)]
    [InlineData(-25, 0)]
    [InlineData(-26, -1)]
    [InlineData(-61, -2)]
    public void TheEmployersStanding_AddsNegotiationPoints_FromTwentyFiveAndSixty(int standing, int added)
    {
        var state = Gang();
        var offer = state.Voyage.Board.Offers[0];
        state.Standing.Change(offer.EmployerFaction, standing);

        Assert.Equal(Math.Max(0, state.Zeppelin.NegotiationPoints + added), state.Jobs.NegotiationPointsFor(offer));
    }

    [Fact]
    public void Accept_SpendsTheOffersOwnPoints()
    {
        var state = Gang();
        var offer = state.Voyage.Board.Offers[0];
        state.Standing.Change(offer.EmployerFaction, 60);
        Assert.Null(state.Jobs.Accept(offer.Id, new Negotiation(state.Zeppelin.NegotiationPoints + 3, 0, 0)));
        Assert.NotNull(state.Jobs.Accept(offer.Id, new Negotiation(state.Zeppelin.NegotiationPoints + 2, 0, 0)));

        var hated = Gang();
        var other = hated.Voyage.Board.Offers[0];
        hated.Standing.Change(other.EmployerFaction, Standing.Min);
        Assert.Null(hated.Jobs.Accept(other.Id, new Negotiation(1, 0, 0)));
        Assert.NotNull(hated.Jobs.Accept(other.Id, Negotiation.None));
    }

    [Fact]
    public void APortWhoseOwnerIsBelowMinusFifty_RefusesTheMooring_WithItsOwnReason()
    {
        var state = Gang();
        var to = CareerPorts.Of("hollywood")!;
        state.Standing.Change(to.Nation, -50);
        Assert.Null(state.Voyage.TripQuote(to.Id).Refusal);

        state.Standing.Change(to.Nation, -1);
        Assert.Equal("Nation of Hollywood refuses the zeppelin a mooring", state.Voyage.TripQuote(to.Id).Refusal);
        Assert.NotNull(state.Travel(to.Id).Refusal);
        Assert.Equal(CareerPorts.Start, state.Voyage.Moored);
    }

    [Fact]
    public void TheOwnersStanding_PricesThePort_AndStocksItsShelfAtPayday()
    {
        var state = Gang();
        string owner = state.Voyage.Moored.Nation;
        Assert.Equal(1000, state.Market.BuyPrice(1000));
        state.Standing.Change(owner, 25);
        Assert.Equal(900, state.Market.BuyPrice(1000));
        state.Standing.Change(owner, -51);
        Assert.Equal(1200, state.Market.BuyPrice(1000));

        state.Standing.Change(owner, 51);
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        var plain = new PortShelf();
        plain.Restock(Seed, state.Week, Tunes);
        Assert.NotEmpty(plain.SpecialistStock);
        Assert.All(plain.SpecialistStock, p => Assert.Equal((int)Math.Round(p.Value / PortShelf.RoundsPerPackage(p.Key.Calibre) * 1.5, MidpointRounding.AwayFromZero), state.Voyage.Shelf.PackagesOf(p.Key)));
        Assert.NotEmpty(plain.Airframes.Concat(plain.Used.Select(u => KeyValuePair.Create(u.Airframe, 1))));
        Assert.All(Enumerable.Range(0, HangarEconomy.Airframes.Length), a => Assert.Equal((int)Math.Round(Offered(plain, a) * 1.5, MidpointRounding.AwayFromZero), Offered(state.Voyage.Shelf, a)));

        // An airframe's offers new and used together, since the used share comes out of the scaled count.
        static int Offered(PortShelf shelf, int airframe) => shelf.AirframesOf(airframe) + shelf.Used.Count(u => u.Airframe == airframe);
    }

    [Fact]
    public void TheStore_RoundTripsTheStandingAndSupport_AndAnOlderSaveLoadsAtZero()
    {
        var state = Gang();
        foreach (var f in Factions.Shipped.All)
        {
            state.Standing.Change(f.Id, Standing.Max);
        }

        state.Standing.Change("black-hat", -180);
        state.AdvanceDays(20);
        Assert.Contains(state.Voyage.Ports.SelectMany(p => p.Board.Offers), c => c.Support);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(state.Standing.All.OrderBy(s => s.Key), loaded.Standing.All.OrderBy(s => s.Key));
        Assert.All(state.Voyage.Ports.Zip(loaded.Voyage.Ports), p => Assert.Equal(p.First.Board.Offers, p.Second.Board.Offers));
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // A version 3 save from before the standing.
        var json = JsonNode.Parse(text)!.AsObject();
        Assert.Equal(3, (int)json["version"]!);
        json.Remove("standing");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Empty(older.Standing.All);
        Assert.Equal(0, older.Standing.Of("Pacifica"));
    }

    // Every offer the start port's board rolls over sixty days at a fixed standing, in id order.
    private static List<Contract> Offers(Standing? standing)
    {
        var board = new ContractBoard();
        var seen = new SortedDictionary<int, Contract>();
        for (int day = 0; day < 60; day++)
        {
            board.Refresh(Seed, day, Tunes, standing);
            foreach (var c in board.Offers)
            {
                seen[c.Id] = c;
            }
        }

        return seen.Values.ToList();
    }

    private static Standing Everyone(int value)
    {
        var standing = new Standing();
        foreach (var f in Factions.Shipped.All)
        {
            standing.Change(f.Id, value);
        }

        return standing;
    }

    private static CareerState Gang()
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Standing Gang", Seed, new[] { warhawk }, PaidBoard.Tunes with { StartingCash = 1_000_000 });
    }
}
