using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The board's tips: which offers become one, what the haul pays and whom it pleases. A treasure is followed
/// from its sortie to its buyer.</summary>
[Trait("Tier", "Quick")]
public class CareerTipTests
{
    private static readonly CareerTunes Calm = CareerTunes.Quiet with { Contracts = CareerTunes.Quiet.Contracts with { CommissionShares = new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 } } };

    [Fact]
    public void ABoard_IsMostlyTips_EachOnAJobWithLootAndNoFee_AndACommissionPaysAsItDid()
    {
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { AirRaceChance = 0, CommissionThreats = null } };
        var paid = tunes.Paid();
        var offers = CareerPorts.All.SelectMany(p => Enumerable.Range(1, 12).SelectMany(s => Pairs(p, (ulong)s))).ToList();
        (Contract Offer, Contract Paid)[] Pairs(Port port, ulong seed)
        {
            var (board, plain) = (new ContractBoard(port), new ContractBoard(port));
            board.Refresh(seed, 1, tunes);
            plain.Refresh(seed, 1, paid);
            return board.Offers.Zip(plain.Offers).Where(o => !o.First.Unique).ToArray();
        }

        var tips = offers.Where(o => o.Offer.Tip).ToList();
        Assert.InRange(1 - (tips.Count / (double)offers.Count), 0.17, 0.33);
        Assert.All(offers.Where(o => !o.Offer.Tip), o => Assert.Equal(o.Paid, o.Offer));
        Assert.All(tips, o =>
        {
            Assert.Contains(o.Offer.Job, ContractBoard.LootJobs);
            Assert.True(CareerSorties.CanFly(o.Offer.Chapter, o.Offer.Job), $"{o.Offer.Job} on {o.Offer.Chapter}");
            Assert.Equal((0, o.Paid.Id, o.Paid.Threat, o.Paid.Seed), (o.Offer.Fee, o.Offer.Id, o.Offer.Threat, o.Offer.Seed));
            var (min, max) = tunes.Contracts.FeeBand(o.Offer.Threat);
            double factor = tunes.Contracts.FeeFactor(o.Offer.Job) * tunes.Contracts.HaulFactor;
            Assert.InRange(o.Offer.Haul, (min * factor) - 100, (max * factor) + 100);
            Assert.NotNull(o.Offer.EmployerFaction);
        });
        Assert.All(ContractBoard.LootJobs, j => Assert.Contains(tips, o => o.Offer.Job == j));

        // A treasure is worth what the tunes say, and only a hull or a train carries one.
        var treasures = tips.Where(o => o.Offer.Treasure != null).Select(o => o.Offer).ToList();
        Assert.NotEmpty(treasures);
        Assert.All(treasures, o => Assert.InRange(o.Treasure!.Value, 15_000, 30_000));
        Assert.DoesNotContain(treasures, o => o.Job is JobType.Strike or JobType.Smuggling);
    }

    [Fact]
    public void AWonTip_PaysItsHaulAsLoot_AndATargetsEnemyMayHearOfIt_AFailedOnePaysWhatWasTaken()
    {
        var state = Gang(Calm);
        var tip = Take(state, new Contract(900, JobType.Strike, EmployerKind.Nation, 2, 0, 0, 30, 5, EmployerFaction: "british", TargetFaction: "russian", Haul: 4_000));
        var won = state.CompleteSortie(new SortieResult { PrimaryMet = true });

        Assert.Equal((4_000, (Treasure?)null), (won.Fee, won.Treasure));
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Sale && e.Cash == 4_000);
        Assert.DoesNotContain(state.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee);
        int heard = state.Standing.Of("british");
        Assert.InRange(heard, 0, state.Tunes.Heat.StandingHeardMax);
        Assert.Equal(-state.Tunes.Heat.StandingTargetLoss, state.Standing.Of("russian"));

        Take(state, tip with { Id = 901 });
        Assert.Equal(0, state.CompleteSortie(new SortieResult { PrimaryMet = false }).Paid);
        Take(state, tip with { Id = 902 });
        state.Jobs.AbandonContract();
        Take(state, tip with { Id = 903 });
        Assert.Equal(1_600, state.CompleteSortie(new SortieResult { PrimaryMet = false, LootShare = 0.4 }).Paid);
        Assert.Equal(heard, state.Standing.Of("british"));
    }

    [Fact]
    public void ATip_NamesNoFaction_AndWhatItsTargetsEnemyHears_IsMostlyLittle()
    {
        var state = Gang(Calm);
        var tip = new Contract(1, JobType.Strike, EmployerKind.Corporation, 2, 0, 0, 30, 5, EmployerFaction: "hughes-aviation", TargetFaction: "black-hat", Haul: 4_200);
        var heard = Enumerable.Range(1, 600).Select(s =>
        {
            var named = tip with { Seed = (ulong)s };
            Assert.DoesNotContain("Hughes", CareerContractsContent.OfferSides(state, named) + CareerProse.Shipped.Story(state, named, 0), StringComparison.Ordinal);
            Assert.Contains(CareerProse.Shipped.SourceOf(named), CareerProse.Shipped.Story(state, named, 0), StringComparison.OrdinalIgnoreCase);
            var standing = new Standing();
            standing.Weigh(named, met: true, Factions.Shipped, Calm);
            return standing.Of("hughes-aviation");
        }).ToList();
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, heard.Distinct().Order());
        Assert.InRange(heard.Average(), 1.2, 1.9);
        Assert.Equal("Tip from Ma Kealoha on Black Hat", CareerContractsContent.OfferSides(state, tip with { Broker = "ma-kealoha" }));
    }

    [Fact]
    public void ACommission_IsAsDangerousAsItsEmployerTrustsTheGang_InEveryRegion_AndATipAsItsRegion()
    {
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { AirRaceChance = 0 } };
        foreach (var (value, min, max) in new[] { (0, 1, 2), (30, 2, 3), (70, 3, 4), (Standing.Max, 4, 5) })
        {
            var standing = new Standing();
            foreach (var faction in Factions.Shipped.All)
            {
                standing.Change(faction.Id, value);
            }

            var offers = CareerPorts.All.SelectMany(p => Enumerable.Range(1, 25).SelectMany(s =>
            {
                var board = new ContractBoard(p);
                board.Refresh((ulong)s, 1, tunes, standing);
                return board.Offers.Where(o => !o.Unique).Select(o => (Port: p, Offer: o));
            })).ToList();
            var paid = offers.Where(o => !o.Offer.Tip).Select(o => o.Offer.Threat).ToList();
            Assert.Equal((min, max), (paid.Min(), paid.Max()));
            Assert.Equal(5, offers.Where(o => o.Offer.Tip).Max(o => o.Offer.Threat));
            Assert.All(offers.Where(o => o.Offer.Tip && o.Offer.Id > 0), o => Assert.True(o.Offer.Threat >= tunes.ThreatFloorOf(o.Port.Region)));
        }
    }

    [Fact]
    public void AFailedTip_WarnsItsTarget_UntilADayOrAMetTip_AndOnlyTipsOnItMeetMoreAmbushes()
    {
        var state = Gang(Calm);
        var tip = new Contract(900, JobType.Strike, EmployerKind.Nation, 2, 0, 0, 300, 5, EmployerFaction: "british", TargetFaction: "russian", Haul: 4_000);
        Assert.False(Take(state, tip).Warned);
        int until = state.Day + state.Tunes.Contracts.WarnedDays;
        var failed = new SortieResult { PrimaryMet = false };
        var ending = new SortieEnding(false, Array.Empty<MissionObjective>(), false, false, 60f, failed);
        var lost = state.CompleteSortie(failed);
        Assert.Equal(until, lost.WarnedUntil);
        Assert.Contains((Factions.NameOf("russian") + " warned", FormattableString.Invariant($"until day {until}")),
            new CareerDebriefPage(state, tip, ending, lost, CampaignLayout.Fallback, _ => "rounds", id => id).BillRows);

        // Another target and paid work stand as they were, and the board names the warning with no radio aboard.
        Assert.False(state.Jobs.AsFlown(tip with { TargetFaction = "british" }).Warned);
        Assert.False(state.Jobs.AsFlown(tip with { Haul = 0, Fee = 4_000 }).Warned);
        Assert.Contains("Target warned, ambush likely", CareerContractsContent.Revealed(state, tip, CareerWeather.None));

        // The warning and a warned contract keep through a save.
        var taken = Take(state, tip with { Id = 901 });
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.True(taken.Warned && loaded.Jobs.ActiveContract!.Warned);
        Assert.Equal(until, loaded.Jobs.Warnings["russian"]);

        // It only adds ambushes: every one an unwarned tip rolls stays.
        double Share(bool warned) => Enumerable.Range(1, 2000).Count(s => Ambush((ulong)s, warned)) / 2000.0;
        bool Ambush(ulong seed, bool warned) => ContractModifiers.Roll(tip with { Seed = seed, Warned = warned }, CareerWeather.None, state.Tunes).Ambush;
        Assert.InRange(Share(warned: false), 0.15, 0.25);
        Assert.InRange(Share(warned: true), 0.65, 0.75);
        Assert.All(Enumerable.Range(1, 200).Where(s => Ambush((ulong)s, false)), s => Assert.True(Ambush((ulong)s, true)));

        // A met tip ends it, and so do the days.
        Assert.Null(state.CompleteSortie(new SortieResult { PrimaryMet = true }).WarnedUntil);
        Assert.False(state.Jobs.AsFlown(tip).Warned);
        Assert.True(loaded.Jobs.AsFlown(tip).Warned);
        loaded.AdvanceDays(state.Tunes.Contracts.WarnedDays);
        Assert.False(loaded.Jobs.AsFlown(tip).Warned);
    }

    [Fact]
    public void ATreasure_ComesHomeInsteadOfCash_TakesNoHold_AndSurvivesASave()
    {
        var state = Gang(Calm);
        var egg = new Treasure("career_treasure.jewelled_egg", 22_000);
        Take(state, new Contract(900, JobType.Strike, EmployerKind.Nation, 2, 0, 0, 30, 5, EmployerFaction: "british", TargetFaction: "russian", Haul: 4_000, Treasure: egg));

        // The taken contract keeps its haul through a save.
        var taken = CareerStore.Deserialize(CareerStore.Serialize(state))!.Jobs.ActiveContract!;
        Assert.Equal((4_000, 22_000, egg), (taken.Haul, taken.HaulValue, taken.Treasure));

        int room = state.Market.CargoRoom;
        var won = state.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Equal((0, egg), (won.Fee, won.Treasure));
        Assert.Equal(new[] { egg }, state.Spoils.Treasures);
        Assert.Equal(room, state.Market.CargoRoom);
        Assert.False(state.Spoils.PrizePending);
        Assert.Equal(new[] { ("A jewelled egg of the last tsar", 22_000) }, CareerHangarContent.Treasures(state, kept: false));
        Assert.Equal(new[] { egg }, CareerStore.Deserialize(CareerStore.Serialize(state))!.Spoils.Treasures);
    }

    [Fact]
    public void ABuyer_ComesOnlyThroughABroker_PayingAStrangerBadly_AndTheCaptainSellsOrKeeps()
    {
        var state = Gang(Calm with { Market = Calm.Market with { TreasureBuyerChance = 1 } });
        state.Spoils.StowTreasure(new Treasure("career_treasure.jewelled_egg", 20_000));
        string broker = state.Broker.At(state.Voyage.Moored)[0].Id;
        foreach (var other in state.Broker.At(state.Voyage.Moored))
        {
            Assert.Equal(other.Port != null ? 0.6 : 0.69, state.Broker.TreasureFactor(other), 5);
            state.Standing.Change(other.Id, -30);
        }

        Assert.Null(state.Spoils.FindBuyer(EventTrigger.Payday));
        state.Standing.Change(broker, 55);
        Assert.Equal(broker, state.Broker.Fence?.Id);

        state.Jobs.RollEvent(EventTrigger.Payday);
        var offer = state.Jobs.PendingEvent!;
        Assert.Equal(CareerEvents.TreasureBuyer, offer.Id);
        Assert.InRange(offer.Price!.Value, 16_000, 25_000);
        string box = CareerBridgeContent.EventBox(state, 3)!.Value.Message;
        Assert.Contains("a jewelled egg of the last tsar", box, StringComparison.Ordinal);
        Assert.Contains(FormattableString.Invariant($"1. Sell it for ${offer.Price:N0}"), box, StringComparison.Ordinal);
        Assert.DoesNotContain('{', box);
        Assert.Equal(offer, CareerStore.Deserialize(CareerStore.Serialize(state))!.Jobs.PendingEvent);

        // Kept, it stays, and no buyer asks for it again until the days are up.
        state.Jobs.AnswerEvent(1);
        Assert.Single(state.Spoils.Treasures);
        Assert.Null(state.Spoils.FindBuyer(EventTrigger.Payday));
        state.Spoils.StowTreasure(new Treasure("career_treasure.violin", 16_000));

        // The other sells at the buyer's price.
        int cash = state.Ledger.Cash;
        state.Jobs.PendingEvent = state.Spoils.FindBuyer(EventTrigger.Arrival);
        int price = state.Jobs.PendingEvent!.Price!.Value;
        state.Jobs.AnswerEvent(0);
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Equal(25 + state.Tunes.BrokerTrust, state.Standing.Of(broker));
        Assert.Equal("career_treasure.jewelled_egg", Assert.Single(state.Spoils.Treasures).Id);
    }

    [Fact]
    public void EveryTip_HasItsOwnStory_AndItsDebriefNamesTheHaul()
    {
        var state = Gang(Calm);
        foreach (var job in ContractBoard.LootJobs)
        {
            foreach (var treasure in new[] { null, new Treasure("career_treasure.violin", 16_000) }.Where(t => t == null || job is not (JobType.Strike or JobType.Smuggling)))
            {
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    var tip = new Contract(1, job, EmployerKind.Nation, 2, 0, 0, 30, seed, EmployerFaction: "british", TargetFaction: "russian", Haul: 4_200, Treasure: treasure);
                    string story = CareerProse.Shipped.Story(state, tip, 0)!;
                    Assert.Contains(treasure == null ? "$4,200" : "a Stradivarius violin", story, StringComparison.OrdinalIgnoreCase);
                    Assert.DoesNotContain('{', story + CareerProse.Shipped.Tail(tip, new Godot.Vector3(0f, 0f, -1000f), null)!);
                }
            }
        }

        var flown = Take(state, new Contract(900, JobType.CargoRaid, EmployerKind.Nation, 2, 0, 0, 30, 5, EmployerFaction: "british", TargetFaction: "russian", Haul: 4_200,
            Treasure: new Treasure("career_treasure.violin", 16_000)));
        var result = new SortieResult { PrimaryMet = true };
        var ending = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 60f, result);
        var page = new CareerDebriefPage(state, flown, ending, state.CompleteSortie(result), CampaignLayout.Fallback, _ => "rounds", id => id);
        Assert.Contains(("a Stradivarius violin", "$16,000"), page.BillRows);
    }

    [Fact]
    public void ATip_OffersNoFeeAndNoExpenses_ToNegotiate()
    {
        var state = Gang(Calm);
        var tip = new Contract(1, JobType.CargoRaid, EmployerKind.Nation, 2, 0, 0, 30, 5, EmployerFaction: "british", TargetFaction: "russian", Haul: 4_200);
        Assert.Equal(new[] { 1, 3 }, CareerContractsContent.TermsOf(state, tip));
        Assert.Equal(new[] { 0, 1, 2, 3 }, CareerContractsContent.TermsOf(state, tip with { Haul = 0, Fee = 4_200 }));
        Assert.StartsWith("Tip from ", CareerContractsContent.OfferSides(state, tip), StringComparison.Ordinal);
    }

    private static Contract Take(CareerState state, Contract contract)
    {
        state.Voyage.Board.Post(contract);
        return state.Jobs.Accept(contract.Id)!;
    }

    private static CareerState Gang(CareerTunes tunes) =>
        CareerState.New("Tip Gang", 7, new[] { new CustomPlaneDef { Name = "Raider", Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern } }, tunes);
}
