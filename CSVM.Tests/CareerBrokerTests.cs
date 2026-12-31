using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The brokers: one at every port and three travelling, each a faction. What a broker trades grows with its standing.
/// It pays over the port's rate only for the parts it seeks. The save keeps what was settled this week.</summary>
public class CareerBrokerTests
{
    private const ulong Seed = 0xC21;

    // The .70 wing gun's $580 at the port's 40 %.
    private const int PortPrice = 232;

    private static readonly GunStock Seventy = new(4);

    [Fact]
    public void APart_SellsAtThePortsRate_WhateverTheBrokersThinkOfTheGang()
    {
        foreach (bool dealing in new[] { false, true })
        {
            var state = Gang(dealing);
            state.Hold.AddGuns(Seventy, 2);
            int cash = state.Ledger.Cash;
            Assert.True(state.Market.SellGuns(Seventy, 2));
            Assert.Equal(cash + (2 * PortPrice), state.Ledger.Cash);
        }
    }

    [Fact]
    public void EveryPortHasItsOwnBroker_AndTheTravellersMoveOn_NeverTwoToAPort_AllFromTheSeed()
    {
        Assert.All(CareerPorts.All, p => Assert.Single(Factions.Shipped.All, f => f.Kind == FactionKind.Broker && f.Port == p.Id));
        Assert.All(Factions.Shipped.All.Where(f => f.Port != null), f => Assert.NotNull(CareerPorts.Of(f.Port!)));
        Assert.DoesNotContain(FactionKind.Broker, System.Enum.GetValues<EmployerKind>().SelectMany(Factions.KindsOf));

        var state = Gang(dealing: true);
        var twin = Gang(dealing: true);
        var travellers = Factions.Shipped.All.Where(f => f.Kind == FactionKind.Broker && f.Port == null).ToList();
        Assert.Equal(3, travellers.Count);
        int moves = 0;
        string[]? last = null;
        for (int week = 0; week < 40; week++)
        {
            Assert.All(CareerPorts.All, p => Assert.InRange(state.Broker.At(p).Count, 1, 2));
            Assert.All(CareerPorts.All, p => Assert.Equal(p.Id, state.Broker.At(p)[0].Port));
            var stops = travellers.Select(t => CareerPorts.All.Single(p => state.Broker.At(p).Contains(t)).Id).ToArray();
            Assert.Equal(stops, travellers.Select(t => CareerPorts.All.Single(p => twin.Broker.At(p).Contains(t)).Id));
            moves += last == null ? 0 : stops.Zip(last).Count(s => s.First != s.Second);
            last = stops;

            // Only a gang it trusts hears where a traveller goes, on the Chart too.
            Assert.Null(state.Broker.NextStop(travellers[0]));
            state.Standing.Change(travellers[0].Id, 200);
            string next = state.Broker.NextStop(travellers[0])!.Id;
            Assert.Contains(travellers[0].Name, CSVM.UI.Menu.Original.CareerMapContent.PortTag(state, CareerPorts.Of(stops[0])!));
            state.Standing.Change(travellers[0].Id, -200);
            Assert.DoesNotContain(travellers[0].Name, CSVM.UI.Menu.Original.CareerMapContent.PortTag(state, CareerPorts.Of(stops[0])!));
            state.Ledger.Earn(state.Day, LedgerCategory.Sale, 10_000, "test");
            twin.Ledger.Earn(twin.Day, LedgerCategory.Sale, 10_000, "test");
            NextWeek(state);
            NextWeek(twin);
            Assert.True(state.Broker.At(CareerPorts.Of(next)!).Contains(travellers[0]));
        }

        Assert.InRange(moves, 40, 80);
    }

    [Fact]
    public void ABrokersOrder_PaysOverThePort_TakesTheDamagedPartFirst_AndEarnsItsTrust_Once()
    {
        var state = Gang(dealing: true);
        var broker = state.Broker.At(state.Voyage.Moored)[0];
        var order = state.Broker.Orders.First(o => o.Lot.Goods == BrokerGoods.Guns);
        var gun = new GunStock(order.Lot.Calibre);
        Assert.False(state.Broker.FillOrder(order.Index));
        state.Hold.AddGuns(gun.As(true), 1);
        state.Hold.AddGuns(gun, order.Lot.Count);
        int price = state.Broker.OrderPrice(order);
        int plain = state.Market.SellPrice(gun.CataloguePrice, true) + ((order.Lot.Count - 1) * state.Market.SellPrice(gun.CataloguePrice));
        Assert.InRange(price, (2 * plain) - 4, (2 * plain) + 4);

        int cash = state.Ledger.Cash;
        int standing = state.Standing.Of(broker.Id);
        Assert.True(state.Broker.FillOrder(order.Index));
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Equal((0, 1), (state.Hold.GunsOf(gun.As(true)), state.Hold.GunsOf(gun)));
        Assert.Equal(standing + state.Tunes.BrokerTrust, state.Standing.Of(broker.Id));
        Assert.DoesNotContain(order, state.Broker.Orders);
        state.Hold.AddGuns(gun, 5);
        Assert.False(state.Broker.FillOrder(order.Index));
        Assert.DoesNotContain(order, CareerStore.Deserialize(CareerStore.Serialize(state))!.Broker.Orders);
    }

    [Fact]
    public void ABoughtTip_StandsOnTheBoardApartFromItsOwnOffers_AndBroughtHomeEarnsTheBrokersTrust()
    {
        var state = Gang(dealing: true);
        var broker = state.Broker.At(state.Voyage.Moored)[0];
        var own = state.Voyage.Board.Offers.ToList();
        var tip = state.Broker.Tips.First(t => state.Broker.Of(t.Index) == broker);
        Assert.True(tip.Contract.Tip && tip.Price > 0);
        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.BuyTip(tip.Index));
        Assert.False(state.Broker.BuyTip(tip.Index));
        Assert.Equal(cash - tip.Price, state.Ledger.Cash);
        Assert.Equal(own.Append(tip.Contract), state.Voyage.Board.Offers);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(tip.Contract, loaded.Voyage.Board.Offers[^1]);
        Assert.DoesNotContain(loaded.Broker.Tips, t => t.Index == tip.Index);
        Assert.StartsWith("Tip from " + broker.Name, CSVM.UI.Menu.Original.CareerContractsContent.OfferSides(state, tip.Contract), System.StringComparison.Ordinal);

        // A failed tip costs no trust, a met one earns it.
        int standing = state.Standing.Of(broker.Id);
        state.Standing.Weigh(tip.Contract, met: false, Factions.Shipped, state.Tunes);
        Assert.Equal(standing, state.Standing.Of(broker.Id));
        state.Standing.Weigh(tip.Contract, met: true, Factions.Shipped, state.Tunes);
        Assert.Equal(standing + state.Tunes.BrokerTrust, state.Standing.Of(broker.Id));
    }

    [Theory]
    [InlineData(25, 2)]
    [InlineData(70, 3)]
    public void ABrokersChain_LeadsJobByJob_ToAMarkedTarget_OfOneFaction_AndSurvivesTheSave(int standing, int steps)
    {
        var state = Gang(dealing: true, chains: 1.0);
        var broker = state.Broker.At(state.Voyage.Moored)[0];
        state.Standing.Change(broker.Id, standing - state.Standing.Of(broker.Id));
        state.AdvanceDays(1);
        state.AdvanceDays(1);
        var job = Assert.Single(state.Voyage.Board.Offers, c => c.ChainSteps > 0);
        string? target = job.TargetFaction;
        Assert.NotNull(target);
        Assert.Equal(state.Tunes.Contracts.BoardSize, state.Voyage.Board.Offers.Count(c => c.Id > 0));
        for (int step = 1; step <= steps; step++)
        {
            Assert.Equal((step, steps, broker.Id, broker.Id, target), (job.ChainStep, job.ChainSteps, job.Broker, job.EmployerFaction, job.TargetFaction));
            Assert.Equal((step == steps, step == steps), (job.Marked, job.Tip));
            Assert.True(job.Tip || job.Fee > 0);
            Assert.False(job.DoubleCross || job.Support);
            Assert.False(string.IsNullOrEmpty(CareerProse.Shipped.Story(state, job, job.Fee)));
            Assert.False(string.IsNullOrEmpty(CareerProse.Shipped.Tail(job, Godot.Vector3.Forward, null)));
            Assert.Equal(job, CareerStore.Deserialize(CareerStore.Serialize(state))!.Voyage.Board.Offers.Single(c => c.Id == job.Id));

            // Met, the broker alone gains, once, and the next step stands on the board.
            int before = state.Standing.Of(broker.Id);
            Assert.NotNull(state.Jobs.Accept(job.Id));
            var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = true });
            Assert.Equal(before + state.Tunes.BrokerTrust, state.Standing.Of(broker.Id));
            Assert.Equal(step == steps, outcome.Next == null);
            if (outcome.Next is { } next)
            {
                Assert.Equal(next, Assert.Single(state.Voyage.Board.Offers, c => c.Broker == broker.Id));
                job = next;
            }
        }
    }

    [Fact]
    public void AFailedChainJob_EndsTheChain_AndNoSecondStartsThatWeek_NorFromABrokerWhoDoesNotLikeTheGang()
    {
        var state = Gang(dealing: true, chains: 1.0);
        state.AdvanceDays(1);
        var job = state.Voyage.Board.Offers.Single(c => c.ChainSteps > 0);
        int before = state.Standing.Of(job.Broker);
        state.Jobs.Accept(job.Id);
        Assert.Null(state.CompleteSortie(new SortieResult { PrimaryMet = false }).Next);
        Assert.Equal(before - state.Tunes.Heat.StandingFailedLoss, state.Standing.Of(job.Broker));
        Assert.DoesNotContain(state.Voyage.Board.Offers, c => c.ChainSteps > 0);
        state.Standing.Change(job.Broker, 30);
        state.AdvanceDays(1);
        Assert.DoesNotContain(state.Voyage.Board.Offers, c => c.ChainSteps > 0);

        var stranger = Gang(dealing: false, chains: 1.0);
        stranger.Standing.Change(job.Broker, 30);
        stranger.AdvanceDays(1);
        Assert.Equal(Standing.Neutral, stranger.Broker.TierOf(stranger.Broker.At(stranger.Voyage.Moored)[0]));
        Assert.DoesNotContain(stranger.Voyage.Board.Offers, c => c.ChainSteps > 0);
    }

    [Fact]
    public void ANationThatHonoursTheGang_RunsAChainInItsOwnPort_AgainstOneOfItsFoes_WithItsMostDangerousWork()
    {
        const string Nation = "Kingdom of Hawaii";
        var state = Gang(dealing: false, chains: 1.0);
        state.Standing.Change(Nation, 84);
        state.AdvanceDays(1);
        Assert.DoesNotContain(state.Voyage.Board.Offers, c => c.ChainSteps > 0);

        state.Standing.Change(Nation, 1);
        state.AdvanceDays(1);
        var job = Assert.Single(state.Voyage.Board.Offers, c => c.ChainSteps > 0);
        string? target = job.TargetFaction;
        var nation = Factions.Shipped.Of(Nation)!;
        Assert.Contains(target, nation.Enemies.Concat(nation.RivalNations!));
        for (int step = 1; step <= 3; step++)
        {
            Assert.Equal((step, 3, EmployerKind.Nation, Nation, target), (job.ChainStep, job.ChainSteps, job.Employer, job.EmployerFaction, job.TargetFaction));
            Assert.Equal(step == 3, job.Marked && job.Tip);
            Assert.True(job.Tip || (job.Threat == step + 3 && job.Fee > 0));
            Assert.False(string.IsNullOrEmpty(CareerProse.Shipped.Story(state, job, job.Fee)));
            Assert.Equal(job, CareerStore.Deserialize(CareerStore.Serialize(state))!.Voyage.Board.Offers.Single(c => c.Id == job.Id));
            Assert.NotNull(state.Jobs.Accept(job.Id));
            job = state.CompleteSortie(new SortieResult { PrimaryMet = true }).Next ?? job;
        }
    }

    [Fact]
    public void EveryPort_CanFlyAWholeChain()
    {
        var state = Gang(dealing: true);
        Assert.All(CareerPorts.All, p => Assert.All(Enumerable.Range(1, 3), step =>
            Assert.Equal(step, ContractBoard.BrokerStep(p, Seed, -5, 1, "ma-kealoha", step, 3, null, state.Tunes, state.Standing, state.Rivals)?.ChainStep)));
        Assert.All(CareerPorts.All, p => Assert.All(Enumerable.Range(1, 3), step =>
            Assert.NotNull(ContractBoard.BrokerStep(p, Seed, -5, 1, p.Nation, step, 3, null, state.Tunes, state.Standing, state.Rivals)?.TargetFaction)));
    }

    [Fact]
    public void ABrokersCommission_IsAnsweredForByThePortsOwnBroker()
    {
        var state = Gang(dealing: true);
        var broker = state.Broker.At(state.Voyage.Moored)[0];
        int standing = state.Standing.Of(broker.Id);
        state.Voyage.Board.Post(new Contract(900, JobType.Strike, EmployerKind.Broker, 2, 2_000, 0, 30, 5, EmployerFaction: "british", TargetFaction: "russian"));
        Assert.Equal(broker.Id, state.Jobs.Accept(900)!.Broker);
        state.Jobs.AbandonContract();
        Assert.Equal(standing - 2, state.Standing.Of(broker.Id));
    }

    [Fact]
    public void ARicherTier_BringsRicherTips_AndADislikedGangGetsNothing()
    {
        var state = Gang(dealing: false);
        Assert.Empty(state.Broker.Tips);
        Assert.Empty(state.Broker.Orders);
        Assert.Empty(state.Broker.Deals);
        Assert.Null(state.Broker.Fence);

        var broker = state.Broker.At(state.Voyage.Moored)[0];
        int Haul(int standing)
        {
            state.Standing.Change(broker.Id, -state.Standing.Of(broker.Id) + standing);
            return Assert.Single(state.Broker.Tips, t => state.Broker.Of(t.Index) == broker).Contract.Haul;
        }

        int neutral = Haul(0);
        Assert.Equal(1.2, Haul(60) / (double)neutral, 1);
    }

    [Fact]
    public void AnOlderFilesSalvageMarksAndBrokers_AreReadPast()
    {
        var state = Salvaged();
        state.Hold.AddRockets("wep_07", 3);
        string text = CareerStore.Serialize(state);
        Assert.Equal(text, CareerStore.Serialize(CareerStore.Deserialize(text)!));

        // A file written before C38 carries the marked share of the counts; it loads with every count whole.
        var old = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        var hold = old["hold"]!.AsObject();
        hold["salvaged"] = new System.Text.Json.Nodes.JsonObject
        {
            ["rockets"] = hold["rockets"]!.DeepClone(),
            ["guns"] = hold["guns"]!.DeepClone(),
        };
        foreach (var (_, port) in old["ports"]!.AsObject())
        {
            port!.AsObject()["broker"] = true;
        }

        var before = CareerStore.Deserialize(old.ToJsonString())!;
        Assert.Equal((1, 3), (before.Hold.GunsOf(Seventy), before.Hold.RocketsOf("wep_07")));
        Assert.Equal(text, CareerStore.Serialize(before));
    }

    [Fact]
    public void TheDeals_ArePureInTheSeedAndWeek_InTheirBands_AndSometimesAPlane()
    {
        var tunes = CareerTunes.Default;
        var all = Enumerable.Range(0, 400).SelectMany(w => Broker.Roll(0xBEEF, w, tunes).Select(d => (Week: w, Deal: d))).ToList();
        Assert.Equal(Broker.Roll(0xBEEF, 7, tunes), Broker.Roll(0xBEEF, 7, tunes));
        Assert.All(Enumerable.Range(0, 400).Select(w => Broker.Roll(0xBEEF, w, tunes).Count), n => Assert.InRange(n, tunes.Market.BrokerDeals.Min, tunes.Market.BrokerDeals.Max));
        Assert.All(all, d => Assert.InRange(d.Deal.Discount, 20, 40));
        Assert.All(all, d => Assert.InRange(d.Deal.LastDay - d.Deal.FirstDay + 1, tunes.Market.BrokerDealDays.Min, tunes.Market.BrokerDealDays.Max));
        Assert.All(all, d => Assert.True(d.Deal.FirstDay >= d.Week * CareerTunes.DaysPerWeek && d.Deal.LastDay < (d.Week + 1) * CareerTunes.DaysPerWeek));
        Assert.All(all, d => Assert.True(d.Deal.Lot.Count > 0));
        double planes = all.Count(d => d.Deal.Lot.Goods == BrokerGoods.Plane) / (double)all.Count;
        Assert.InRange(planes, 0.10, 0.20);
        Assert.All(new[] { BrokerGoods.Guns, BrokerGoods.Engine, BrokerGoods.Rockets }, g => Assert.Contains(all, d => d.Deal.Lot.Goods == g));
    }

    [Fact]
    public void TheDeals_OpenOnTheirOwnDays_SoAPortWithABrokerOffersSomethingOnMostDays_TheWeeksLastToo()
    {
        var tunes = CareerTunes.Default;
        var covered = Enumerable.Range(0, CareerTunes.DaysPerWeek).Select(weekday => Enumerable.Range(0, 400)
            .Count(w => Broker.Roll(0xBEEF, w, tunes).Any(d => d.OpenOn((w * CareerTunes.DaysPerWeek) + weekday))) / 400.0).ToList();
        Assert.All(covered, share => Assert.True(share >= 0.5, string.Join(", ", covered)));
        Assert.True(covered.Average() >= 0.75, string.Join(", ", covered));
    }

    [Fact]
    public void ADeal_SellsUnderTheMarketPriceInPort_Once_AndOnlyOnItsDays()
    {
        var none = Gang(dealing: false);
        Assert.Empty(none.Broker.Deals);
        Assert.Equal("No broker here deals with you", none.Broker.Refusal);

        // Each day of the week the port offers exactly its roll's deals open that day; the payday rolls the new week's.
        var state = Gang(dealing: true);
        ulong seed = state.Voyage.PortAt(state.Voyage.Moored.Id)!.Seed;
        for (int day = 0; day <= CareerTunes.DaysPerWeek; day++)
        {
            state.AdvanceDays(day - state.Day);
            Assert.Equal(Broker.Roll(seed, state.Week, state.Tunes).Where(d => d.OpenOn(day)), state.Broker.Deals);
        }

        var deal = OpenPartsDeal(state = Gang(dealing: true));
        Assert.False(state.Broker.BuyDeal(Broker.Roll(seed, 0, state.Tunes).FirstOrDefault(d => !d.OpenOn(state.Day)) is { } shut ? shut.Index : -1, "Used"));
        int price = state.Broker.DealPrice(deal);
        int market = state.Broker.MarketPrice(deal.Lot);
        Assert.Equal((int)System.Math.Round(market * (100 - deal.Discount) / 100.0, System.MidpointRounding.AwayFromZero), price);
        Assert.True(price < market);

        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.BuyDeal(deal.Index, "Used"));
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(deal.Lot.Count, deal.Lot.Goods switch
        {
            BrokerGoods.Guns => state.Hold.GunsOf(new GunStock(deal.Lot.Calibre)),
            BrokerGoods.Engine => state.Hold.EnginesOf(deal.Lot.Engine),
            _ => state.Hold.RocketsOf(deal.Lot.Rocket!) / state.Tunes.Market.RocketRack(deal.Lot.Rocket!),
        });
        Assert.Null(state.Broker.OpenDeal(deal.Index));
        Assert.False(state.Broker.BuyDeal(deal.Index, "Used"));
    }

    [Fact]
    public void APlaneDeal_JoinsTheGang_AndAFullHangarDeckRefusesIt()
    {
        var state = Gang(dealing: true, planeChance: 1);
        var deal = OpenDeal(state);
        Assert.Equal(BrokerGoods.Plane, deal.Lot.Goods);
        int market = state.Broker.MarketPrice(deal.Lot);
        Assert.Equal(market, state.Market.UsedPlaneBuyPrice(deal.Lot.Plane.Plane(null)));
        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.BuyDeal(deal.Index, "Used"));
        Assert.Equal(cash - state.Broker.DealPrice(deal), state.Ledger.Cash);
        Assert.True(state.Broker.DealPrice(deal) < market);
        Assert.Equal("Used 1", state.Planes[^1].Build.Name);
        Assert.Equal(deal.Lot.Plane.Plane(null).ZoneDamage(ArmourZone.Nose), state.Planes[^1].ZoneDamage(ArmourZone.Nose));

        var full = Gang(dealing: true, planeChance: 1);
        deal = OpenDeal(full);
        while (!full.HangarFull)
        {
            full.AddPlane(new PlaneInstance(CareerState.Starter(0, 0, null)));
        }

        cash = full.Ledger.Cash;
        Assert.False(full.Broker.BuyDeal(deal.Index, "Used"));
        Assert.Equal(cash, full.Ledger.Cash);
        Assert.NotNull(full.Broker.OpenDeal(deal.Index));
    }

    [Fact]
    public void ASearchRequest_IsPaidAtTheMarkup_AndReachesTheHoldOnItsDay_EvenUnderWay()
    {
        var state = Gang(dealing: true);
        var lot = state.Broker.Searchable.First(l => l.Goods == BrokerGoods.Guns && l.Calibre == 4);
        int price = state.Broker.SearchPrice(lot);
        Assert.Equal((int)System.Math.Round(state.Market.BuyPrice(Seventy.CataloguePrice) * 1.5, System.MidpointRounding.AwayFromZero), price);
        Assert.DoesNotContain(state.Broker.Searchable, l => l.Goods == BrokerGoods.Plane);

        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.Search(lot));
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(state.Day + state.Tunes.Market.BrokerSearchDays, Assert.Single(state.Broker.Searches).Due);

        // The request survives the save, and a file without one loads with none.
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(state.Broker.Searches, loaded.Broker.Searches);
        Assert.Equal(CareerStore.Serialize(state), CareerStore.Serialize(loaded));

        loaded.AdvanceDays(state.Tunes.Market.BrokerSearchDays - 1);
        Assert.Equal(0, loaded.Hold.GunsOf(Seventy));
        loaded.AdvanceDays(1);
        Assert.Equal(1, loaded.Hold.GunsOf(Seventy));
        Assert.Empty(loaded.Broker.Searches);

        var none = Gang(dealing: false);
        Assert.False(none.Broker.Search(lot));
        Assert.Empty(none.Broker.Searches);
    }

    [Fact]
    public void ASearchRequest_OfOtherThanOne_OrOfAnUnpricedRocket_IsRefused()
    {
        var state = Gang(dealing: true);
        int cash = state.Ledger.Cash;
        var gun = state.Broker.Searchable.First(l => l.Goods == BrokerGoods.Guns);
        var rack = state.Broker.Searchable.First(l => l.Goods == BrokerGoods.Rockets);

        Assert.False(state.Broker.Search(gun with { Count = 1_000_000 }));
        Assert.False(state.Broker.Search(gun with { Count = 2 }));
        Assert.False(state.Broker.Search(rack with { Rocket = "made-up" }));
        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Empty(state.Broker.Searches);

        // ABLE-TO-FAIL CONTROL: the searchable rack itself is placed.
        Assert.True(state.Broker.Search(rack));
    }

    [Fact]
    public void TheRadio_ReportsDealsAtOtherPortsWithinItsReach_SetByTheRoomAndTheOperator()
    {
        var state = Gang(dealing: true);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal(0, state.Broker.RadioReachKm);
        Assert.Empty(state.Broker.Reports);

        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 0 });
        Assert.Equal(300, state.Broker.RadioReachKm);
        Assert.Equal(new[] { "catalina", "barstow" }, InReach(state, 300, withFrom: false));
        Assert.Equal(Expected(state, 300, withFrom: false), state.Broker.Reports);

        state = Gang(dealing: true);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 3);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 5 });
        Assert.Equal(3500, state.Broker.RadioReachKm);
        Assert.Contains("sky-haven", InReach(state, 3500, withFrom: false));
        Assert.Equal(Expected(state, 3500, withFrom: false), state.Broker.Reports);
    }

    [Fact]
    public void UnderWay_TheRadioMeasuresFromThePortAhead_AndReportsItsDealsToo()
    {
        var state = Gang(dealing: true);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 0 });
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Voyage.Held = (CareerPorts.Of("sky-haven")!, new Trip(2, 400, null, Ambush: true));
        Assert.Empty(state.Broker.Deals);
        Assert.Equal(new[] { "hollywood", "catalina", "barstow" }, InReach(state, 300, withFrom: true));
        Assert.Equal(Expected(state, 300, withFrom: true), state.Broker.Reports);
    }

    [Fact]
    public void ABoughtDeal_StaysBoughtThroughTheSave()
    {
        var state = Gang(dealing: true);
        var deal = OpenPartsDeal(state);
        Assert.True(state.Broker.BuyDeal(deal.Index, "Used"));
        string text = CareerStore.Serialize(state);
        Assert.Contains("dealsTaken", text);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(state.Broker.Deals, loaded.Broker.Deals);
        Assert.Null(loaded.Broker.OpenDeal(deal.Index));
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    // The ports within `km` of the mooring, nearest first; the mooring itself only `withFrom`.
    private static List<string> InReach(CareerState state, int km, bool withFrom) => state.Voyage.Ports
        .Select(p => (p.Port, Km: (int)System.Math.Round(CareerTravel.Km(state.Voyage.Moored, p.Port), System.MidpointRounding.AwayFromZero)))
        .Where(p => p.Km <= km && (withFrom || p.Port != state.Voyage.Moored)).OrderBy(p => p.Km).Select(p => p.Port.Id).ToList();

    // Every open deal at those ports, nearest first, as the radio should report them.
    private static List<DealReport> Expected(CareerState state, int km, bool withFrom) => InReach(state, km, withFrom)
        .Select(id => CareerPorts.Of(id)!)
        .SelectMany(p => state.Broker.DealsAt(p).Select(d => new DealReport(p, (int)System.Math.Round(CareerTravel.Km(state.Voyage.Moored, p), System.MidpointRounding.AwayFromZero), d)))
        .ToList();

    // The first open deal, the days passed within the week until one opens.
    private static Deal OpenDeal(CareerState state, System.Func<Deal, bool>? pick = null)
    {
        while (state.Day < CareerTunes.DaysPerWeek - 1 && !state.Broker.Deals.Any(pick ?? (_ => true)))
        {
            state.AdvanceDays(1);
        }

        return state.Broker.Deals.First(pick ?? (_ => true));
    }

    private static Deal OpenPartsDeal(CareerState state) => OpenDeal(state, d => d.Lot.Goods != BrokerGoods.Plane);

    // To the next payday, whatever event waits on the way.
    private static void NextWeek(CareerState state)
    {
        int week = state.Week;
        while (state.Week == week)
        {
            state.Jobs.AnswerEvent(0);
            state.AdvanceDays(1);
        }
    }

    // A gang with one .70 wing gun picked from salvage into the hold.
    private static CareerState Salvaged()
    {
        var state = Gang(dealing: true);
        state.Spoils.RestoreSalvage(new[] { new SalvageItem(SalvageKind.Gun, 10, Gun: new GunChoice(4, false)) }, 100);
        Assert.True(state.Spoils.PickSalvage(0, sell: false));
        Assert.Equal(1, state.Hold.GunsOf(Seventy));
        return state;
    }

    // An unarmed Warhawk, rich enough for anything. Every port's own broker likes it when dealing; every other dislikes it.
    private static CareerState Gang(bool dealing, double planeChance = 0.15, double chains = 0)
    {
        var state = CareerState.New(
            "Broker Gang",
            Seed,
            new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4 } },
            CareerTunes.Quiet with { StartingCash = 50_000, Market = CareerTunes.Quiet.Market with { BrokerDealPlaneChance = planeChance, BrokerChainChance = chains }, Heat = CareerTunes.Quiet.Heat with { LegendsOn = false } });
        foreach (var broker in Factions.Shipped.All.Where(f => f.Kind == FactionKind.Broker))
        {
            state.Standing.Change(broker.Id, dealing && broker.Port != null ? 25 : -30);
        }

        return state;
    }
}
