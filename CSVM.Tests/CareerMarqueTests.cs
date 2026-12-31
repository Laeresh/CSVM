using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The letter of marque: who grants it, what it pays and keeps, what it spares the gang, and how it ends.</summary>
[Trait("Tier", "Quick")]
public class CareerMarqueTests
{
    // Kapuai's owner, one of its enemies and its rival nation.
    private const string Patron = "Kingdom of Hawaii";
    private const string Enemy = "medusa";
    private const string RivalNation = "british";

    private static readonly CareerTunes Tunes = CareerTunes.Quiet;

    [Fact]
    public void ANationThatLikesTheGang_OffersItsLetterInItsOwnPort_AndAsksAgainOnlyMuchLater()
    {
        var state = Gang();
        Assert.Null(state.Marque.Offer(EventTrigger.Arrival));
        Assert.False(state.Marque.Ask(Patron));
        state.Standing.Change(Patron, 25);
        Assert.Null(state.Marque.Offer(EventTrigger.Trip));
        Assert.False(state.Marque.Ask("Pacifica"));

        var offer = state.Marque.Offer(EventTrigger.Arrival)!;
        Assert.Equal((CareerEvents.LetterOffer, Patron, Tunes.Heat.MarquePlaneBounties[3]), (offer.Id, offer.Faction, offer.Price));
        state.Jobs.PendingEvent = offer;
        Assert.Equal(offer, CareerStore.Deserialize(CareerStore.Serialize(state))!.Jobs.PendingEvent);
        Assert.DoesNotContain("{", CareerEvents.Fill(state.Jobs.PendingEventDef!.Text, state, offer));

        // Declined, the nation waits, but the captain may still ask.
        state.Jobs.AnswerEvent(2);
        Assert.Null(state.Marque.Patron);
        Assert.Null(state.Marque.Offer(EventTrigger.Arrival));
        Assert.True(state.Marque.Ask(Patron));
        state.Jobs.AnswerEvent(0);
        Assert.Equal(Patron, state.Marque.Patron);
        Assert.Null(state.Marque.Offer(EventTrigger.Arrival));

        var back = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal((Patron, state.Marque.OfferedOn), (back.Marque.Patron, back.Marque.OfferedOn));
    }

    [Fact]
    public void AnEnemysTip_PaysBounties_LessTheCourtsShare_AndDrawsNoHeat()
    {
        var result = new SortieResult
        {
            PrimaryMet = true,
            EnemyDowns = { Down(), Down(), Down() with { ByGang = false }, Down() with { Hunter = true, Faction = RivalNation }, Down() with { Faction = "Pacifica" } },
            Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "zep") },
        };
        var tip = Tip(RivalNation);
        var free = Gang();
        var plain = Fly(free, tip, result);
        Assert.Equal((4_000, 0, 0), (plain.Fee, plain.Court, plain.Bounties));
        Assert.True(plain.Heat > 0);

        var state = Signed();
        var outcome = Fly(state, tip, result);
        Assert.Equal((3_000, 1_000, 2 * Tunes.Heat.MarquePlaneBounties[3]), (outcome.Fee, outcome.Court, outcome.Bounties));
        Assert.Equal(outcome.Bounties, state.Ledger.Entries.Single(e => e.Category == LedgerCategory.Bounty).Cash);
        Assert.Equal((0, null, Patron), (outcome.Heat, outcome.LetterEnded, state.Marque.Patron));
        Assert.Equal(free.Spoils.ZeppelinPrizes[0].Price * 3 / 4, state.Spoils.ZeppelinPrizes[0].Price);

        // Somebody else's enemy is no business of the patron's.
        var other = Fly(Signed(), Tip("Pacifica"), result);
        Assert.Equal((4_000, 0, 0), (other.Fee, other.Court, other.Bounties));
        Assert.True(other.Heat > 0);
    }

    [Fact]
    public void AZeppelinBroughtDown_PaysItsBounty_EvenAPiratesOne_AndALostSortiePaysForItsPlanes()
    {
        var assault = new Contract(901, JobType.ZeppelinAssault, EmployerKind.Nation, 2, 2_000, 0, 30, 5, EmployerFaction: Patron, TargetFaction: Enemy);
        var state = Signed();
        var won = Fly(state, assault, new SortieResult { PrimaryMet = true, EnemyDowns = { Down() } });
        Assert.Equal((2_000, (Tunes.Heat.MarqueHullPlanes + 1) * Tunes.Heat.MarquePlaneBounties[3]), (won.Fee, won.Bounties));
        state = Signed();
        var lost = Fly(state, assault, new SortieResult { PrimaryMet = false, EnemyDowns = { Down() } });
        Assert.Equal((0, Tunes.Heat.MarquePlaneBounties[3]), (lost.Fee, lost.Bounties));
    }

    [Fact]
    public void AttackingThePatron_EndsTheLetterDearly_GivingItBackCostsLess_AndDislikeTakesIt()
    {
        var state = Signed();
        var breach = Tip(Patron);
        Assert.True(state.Marque.Breaks(breach));
        Assert.Equal(Patron, Fly(state, breach, new SortieResult { PrimaryMet = false }).LetterEnded);
        Assert.Null(state.Marque.Patron);
        Assert.Equal(40 - Tunes.Heat.MarqueBreachLoss, state.Standing.Of(Patron));

        state = Signed();
        Assert.True(state.Marque.Ask(Patron));
        state.Jobs.AnswerEvent(0);
        Assert.Equal((null, 25), (state.Marque.Patron, state.Standing.Of(Patron)));

        state = Signed();
        state.Standing.Change(Patron, -60);
        Assert.Equal(Patron, state.Marque.Patron);
        state.Standing.Change(Patron, -6);
        Assert.Null(state.Marque.Patron);
    }

    [Fact]
    public void ThePatronsPorts_ChargeNoLawFee_AndStayOpen()
    {
        var (free, state) = (Gang(), Signed());
        free.Notoriety.Heat = state.Notoriety.Heat = 80;
        Assert.True(free.Notoriety.LawFee > 0);
        Assert.Equal(0, state.Notoriety.LawFee);
        string closed = CareerPorts.All.First(p => p.Nation == Patron && p.Id != state.Voyage.Moored.Id && !p.Lawless).Id;
        free.Ledger.Earn(0, LedgerCategory.Event, 50_000);
        state.Ledger.Earn(0, LedgerCategory.Event, 50_000);
        Assert.NotNull(free.Voyage.TripQuote(closed).Refusal);
        Assert.Null(state.Voyage.TripQuote(closed).Refusal);
    }

    [Fact]
    public void APrivateerStart_HoldsItsNationsLetter() =>
        Assert.Equal("Colorado Free State", Gang(new CareerOptions(Region: CareerRegion.Colorado, Position: StartingPosition.Privateer)).Marque.Patron);

    private static CareerState Gang(CareerOptions? options = null) =>
        CareerState.New("Letter", 7, CareerTunes.Default.Sortie.StartingAirframes.Select((a, i) => CareerState.Starter(a, i, null)), Tunes, options);

    private static CareerState Signed()
    {
        var state = Gang();
        state.Standing.Change(Patron, 40);
        state.Marque.Patron = Patron;
        return state;
    }

    private static Contract Tip(string target) =>
        new(900, JobType.CargoRaid, EmployerKind.Nation, 2, 0, 0, 30, 5, EmployerFaction: "Republic of Texas", TargetFaction: target, Haul: 4_000);

    private static EnemyDown Down() => new(0, new List<GunChoice>(), 0, new Dictionary<string, int>(), OverLand: false, Bailed: true, ByGang: true);

    private static SortieOutcome Fly(CareerState state, Contract contract, SortieResult result)
    {
        state.Voyage.Board.Post(contract);
        Assert.NotNull(state.Jobs.Accept(contract.Id));
        return state.CompleteSortie(result);
    }
}
