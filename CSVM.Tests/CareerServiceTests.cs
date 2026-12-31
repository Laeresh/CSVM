using System.Linq;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Militia service: who hires the gang, the orders it posts, what it pays, and how a term and the service end.</summary>
[Trait("Tier", "Quick")]
public class CareerServiceTests
{
    private const string Company = "blake-aviation";
    private const string Nation = "Kingdom of Hawaii";

    private static readonly CareerTunes Tunes = CareerTunes.Quiet;

    [Fact]
    public void ACompanyThatLikesTheGang_OffersService_AndOneAgreementShutsOutTheOther()
    {
        var state = Gang();
        Assert.False(state.Marque.Ask(Company));
        state.Standing.Change(Company, 40);
        var offer = state.Marque.Offer(EventTrigger.Arrival)!;
        Assert.Equal((CareerEvents.ServiceOffer, Company), (offer.Id, offer.Faction));
        Assert.True(state.Marque.Ask(Company));
        Assert.DoesNotContain("{", CareerEvents.Fill(state.Jobs.PendingEventDef!.Text, state, state.Jobs.PendingEvent!));
        state.Jobs.AnswerEvent(0);
        Assert.Equal((Company, null), (state.Service.Patron, state.Marque.Letter));
        Assert.Equal(0, state.Marque.PlaneBounty);
        state.Standing.Change(Nation, 40);
        Assert.False(state.Marque.Ask(Nation));

        // Left early, it costs standing, and the nation then offers both kinds.
        Assert.True(state.Marque.Ask(Company));
        Assert.Equal(CareerEvents.ServiceEnd, state.Jobs.PendingEvent!.Id);
        state.Jobs.AnswerEvent(0);
        Assert.Equal((null, null, 25), (state.Service.Patron, state.Marque.Patron, state.Standing.Of(Company)));
        Assert.True(state.Marque.Ask(Nation));
        state.Jobs.AnswerEvent(1);
        Assert.Equal((Nation, null), (state.Service.Patron, state.Marque.Letter));
    }

    [Fact]
    public void AnOrderWaitsEachWeek_UntilTheTermsSortiesAreMet_AndThePatronPaysItsShare()
    {
        var state = Serving();
        for (int flown = 1; flown <= Tunes.Heat.ServiceSorties; flown++)
        {
            while (state.Voyage.Board.Offers.All(c => !c.Order))
            {
                state.AdvanceDays(1);
            }

            var order = Assert.Single(state.Voyage.Board.Offers, c => c.Order);
            Assert.Equal((Company, EmployerKind.Corporation), (order.EmployerFaction, order.Employer));
            Assert.InRange(order.Threat, 1, 5);
            Assert.False(string.IsNullOrEmpty(CareerProse.Shipped.Story(state, order, order.Fee)));
            var back = CareerStore.Deserialize(CareerStore.Serialize(state))!;
            Assert.Equal((state.Service.TermEnds, state.Service.Flown, state.Service.Unpaid, state.Service.Ordered), (back.Service.TermEnds, back.Service.Flown, back.Service.Unpaid, back.Service.Ordered));
            Assert.Equal(Company, back.Service.Patron);
            Assert.NotNull(state.Jobs.Accept(order.Id));
            Assert.Equal((flown, Tunes.Heat.ServiceSorties), state.CompleteSortie(new SortieResult { PrimaryMet = true }).ServiceFlown);
        }

        Assert.DoesNotContain(state.Voyage.Board.Offers, c => c.Order);
        int ends = state.Service.TermEnds!.Value;
        state.AdvanceDays(ends - state.Day);
        Assert.Equal((ends + Tunes.Heat.ServiceDays, 0, false), (state.Service.TermEnds, state.Service.Flown, state.Service.Unpaid));
        Assert.Equal(ends / CareerTunes.DaysPerWeek, state.Ledger.Entries.Count(e => e.Category == LedgerCategory.Service));
        Assert.All(state.Ledger.Entries.Where(e => e.Category == LedgerCategory.Service), e => Assert.True(e.Cash > 0));
    }

    [Fact]
    public void AMissedTerm_StopsThePay_ASortieTermRestoresIt_AndTwoInARowEndTheService()
    {
        var state = Serving();
        state.AdvanceDays(state.Service.TermEnds!.Value);
        Assert.True(state.Service.Unpaid);
        Assert.Equal(40 - Tunes.Heat.ServiceMissLoss, state.Standing.Of(Company));
        int paid = state.Ledger.Entries.Count(e => e.Category == LedgerCategory.Service);
        state.Service.Flown = Tunes.Heat.ServiceSorties;
        state.AdvanceDays(Tunes.Heat.ServiceDays);
        Assert.Equal((false, paid), (state.Service.Unpaid, state.Ledger.Entries.Count(e => e.Category == LedgerCategory.Service)));
        state.AdvanceDays(Tunes.Heat.ServiceDays);
        state.AdvanceDays(Tunes.Heat.ServiceDays);
        Assert.Null(state.Marque.Patron);
        Assert.Null(state.Service.TermEnds);
    }

    [Fact]
    public void EveryPort_CanFlyEveryPatronsOrder()
    {
        var patrons = Factions.Shipped.All.Where(f => f.Kind is not (FactionKind.PirateGang or FactionKind.Broker)).ToList();
        Assert.All(CareerPorts.All, port => Assert.All(patrons, patron => Assert.All(Enumerable.Range(0, 20), week =>
        {
            var order = ContractBoard.ServiceOrder(port, 5, ContractBoard.ServiceIdBase - week, 1, patron, Standing.Honoured, Tunes);
            Assert.True(order.Order && order.Fee > 0 && order.TargetFaction != patron.Id);
            Assert.True(CareerSorties.CanFly(port.World, order.Job));
        })));
    }

    [Fact]
    public void AJobAgainstThePatron_EndsTheService()
    {
        var state = Serving();
        state.Voyage.Board.Post(new Contract(900, JobType.Strike, EmployerKind.Nation, 2, 2_000, 0, 30, 5, EmployerFaction: "british", TargetFaction: Company));
        Assert.NotNull(state.Jobs.Accept(900));
        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false });
        Assert.Equal((Company, true), (outcome.LetterEnded, outcome.Served));
        Assert.Null(state.Service.TermEnds);
    }

    private static CareerState Serving()
    {
        var state = Gang();
        state.Ledger.Earn(0, LedgerCategory.Event, 100_000);
        state.Standing.Change(Company, 40);
        Assert.True(state.Marque.Ask(Company));
        state.Jobs.AnswerEvent(0);
        return state;
    }

    private static CareerState Gang() =>
        CareerState.New("Militia", 7, CareerTunes.Default.Sortie.StartingAirframes.Select((a, i) => CareerState.Starter(a, i, null)), Tunes);
}
