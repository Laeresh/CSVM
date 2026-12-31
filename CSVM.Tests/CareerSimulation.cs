using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.Session.World;

namespace CSVM.Tests;

/// <summary>The one term a simulated gang spends every negotiation point on.</summary>
public enum NegotiationTerm
{
    Fee,
    Salvage,
    Expenses,
    NoQuestions,
}

/// <summary>One week of a simulated career: the day, cash, debt and contracts flown so far.</summary>
public readonly record struct SimulatedWeek(int Week, int Cash, int Debt, int Flown, int Won, int Wrecks);

/// <summary>A whole simulated career: its weeks, every ledger entry, and whether the collectors ended it. It counts the
/// salvage pools that offered a plane and the planes taken out of them.</summary>
public sealed record SimulatedCareer(IReadOnlyList<SimulatedWeek> Weeks, IReadOnlyList<LedgerEntry> Entries, bool Finished, int PlanePools, int PlanesTaken, double KillsASortie)
{
    /// <summary>The tips and commissions flown, and the first week any nation, company or militia liked, trusted and honoured the gang, null for never.</summary>
    public (int Tips, int Commissions, int? Liked, int? Trusted, int? Honoured, int Fame) Plan { get; init; }

    /// <summary>What the gang did with the brokers: tips bought, orders filled, the week one first liked and first trusted it, and
    /// the treasures still aboard.</summary>
    public (int Bought, int Orders, int? Liked, int? Trusted, int Kept) Brokers { get; init; }

    /// <summary>The broker chain jobs flown, and the marked targets flown and brought home.</summary>
    public (int Jobs, int Marked, int Met) Chains { get; init; }

    /// <summary>The week the gang first held a letter of marque, null for never.</summary>
    public int? Signed { get; init; }
}

/// <summary>How well a simulated gang flies. ⚠ Assumptions, but for <c>Average</c>'s crash rate and kills, which match the
/// 43 captain sorties in the user's own saves. There 12 % crashed, with four kills a sortie with the wingman's. <c>KillShare</c> is the
/// share of the enemies met that a won sortie downs. The race places are the odds of first, second and third.</summary>
public sealed record GangSkill(string Name, double WinShift, double CrashFactor, int ThreatReach, double KillShare, double CapturesZeppelin, (double First, double Second, double Third) Race)
{
    public static readonly GangSkill Weak = new("weak", -0.20, 1.5, 0, 0.5, 0.0, (0.10, 0.20, 0.30));
    public static readonly GangSkill Average = new("average", 0.0, 1.0, 1, 0.75, 0.15, (0.35, 0.30, 0.20));
    public static readonly GangSkill Strong = new("strong", 0.10, 0.6, 2, 0.9, 0.4, (0.70, 0.20, 0.05));
}

/// <summary>How freely a simulated gang spends. It keeps <c>ReserveWeeks</c> of its weekly bills in hand. It buys <c>AmmoGroups</c>
/// specialist gun loads and <c>Racks</c> rocket racks a plane. It grows to <c>Planes</c>, <c>GroundCrew</c> and <c>ModuleLevel</c>.
/// ⚠ Assumptions; the average ammunition bill is near the 2,600 to 3,200 dollars a sortie of the user's saves.</summary>
public sealed record GangSpending(string Name, int ReserveWeeks, int AmmoGroups, int Racks, int Planes, int GroundCrew, int ModuleLevel)
{
    public static readonly GangSpending Thrifty = new("thrifty", 4, 1, 1, 2, 1, 1);
    public static readonly GangSpending Free = new("free", 1, 3, 4, 4, 5, 3);
}

/// <summary>
/// A scripted gang plays a career through the real <see cref="CareerState"/>, a sortie outcome model in place of flying,
/// to judge the economy tunes as curves. The model and the gang's policy are the test's assumptions, not the game's. The gang
/// arms, repairs, hires, buys planes, upgrades the zeppelin, races, travels every other week, sells its cargo and ransoms its
/// captives. It keeps and outfits a salvaged plane while it wants one, and sells all other salvage. It never trades goods,
/// refits a whole plane, takes a broker's deal, or flies Legends, an event's sortie or a pilots' duel.
/// </summary>
public static class CareerSimulation
{
    /// <summary>What the note of a bill the <see cref="EconomyPlan"/> adds starts with.</summary>
    public const string BillNote = "plan: ";

    /// <summary>The share of crashes, the gang's and an enemy ace's alike, that bail out.</summary>
    private const double BailShare = 0.7;

    /// <summary>The share of enemies that fall over land, where a wreck can be salvaged.</summary>
    private const double OverLandShare = 0.7;

    /// <summary>The share of a specialist load fired in a sortie; a loaded rack is fired whole.</summary>
    private const double RoundsFiredShare = 0.5;

    /// <summary>What a full set of specialist loads and racks adds to the odds of winning.</summary>
    private const double ArmedWinBonus = 0.10;

    /// <summary>The loads of a fully armed plane: three gun groups and four racks.</summary>
    private const int FullLoads = 7;

    private static readonly StockLoadouts Stock =
        StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));

    public static SimulatedCareer Run(ulong seed, int weeks, GangSkill skill, GangSpending spending, CareerTunes? tunes = null, NegotiationTerm term = NegotiationTerm.Fee, EconomyPlan? plan = null)
    {
        tunes ??= CareerTunes.Default;
        plan ??= EconomyPlan.Today;
        // A new career sets both scales from its economy option, so the simulated tunes' own go in as that option's.
        // The contract economy alone: a running Legends act would refuse the board for weeks.
        var state = CareerState.New("Sim", seed, tunes.Sortie.StartingAirframes.Select((a, i) => CareerState.Starter(a, i, Fit(a))),
            tunes with { Heat = tunes.Heat with { LegendsOn = false }, HarshScales = (tunes.FeeScale, tunes.CostScale) }, CareerOptions.Default with { Economy = CareerEconomy.Harsh, Position = plan.Privateer ? StartingPosition.Privateer : StartingPosition.DebtRidden });
        var history = new List<SimulatedWeek>();
        int flown = 0;
        int won = 0;
        int wrecks = 0;
        int sortie = 0;
        int nextTrip = 2;
        int pools = 0;
        int taken = 0;
        int kills = 0;
        int billed = 0;
        int tips = 0;
        int commissions = 0;
        var reached = new int?[5];
        int bought = 0;
        int orders = 0;
        int? signed = null;
        (int Jobs, int Marked, int Met) chains = default;
        void Record(int through)
        {
            // A sortie can pass a week's end; each week it skipped reads the state after it.
            while (history.Count <= through)
            {
                history.Add(new SimulatedWeek(history.Count, state.Ledger.Cash, state.Ledger.Debt, flown, won, wrecks));
            }
        }

        while (state.Week < weeks && !state.Finished)
        {
            Record(state.Week);
            for (; billed < state.Week; billed++)
            {
                foreach (var (note, cost) in plan.WeeklyBills(state))
                {
                    state.Ledger.Charge(state.Day, LedgerCategory.Upkeep, cost, BillNote + note);
                }
            }

            int best = state.Standing.All.Keys.Where(f => Factions.Shipped.Of(f)?.Kind is not (FactionKind.PirateGang or FactionKind.Broker)).Select(f => state.Standing.TierOf(f, state.Tunes)).DefaultIfEmpty(0).Max();
            reached[0] ??= best > Standing.Neutral ? state.Week : null;
            reached[1] ??= best >= Standing.Trusted ? state.Week : null;
            reached[4] ??= best == Standing.Honoured ? state.Week : null;
            int friend = Factions.Shipped.All.Where(f => f.Kind == FactionKind.Broker).Max(state.Broker.TierOf);
            reached[2] ??= friend > Standing.Neutral ? state.Week : null;
            reached[3] ??= friend >= Standing.Trusted ? state.Week : null;
            // The gang takes an event's first answer, so no day waits on it. It signs a letter only where the plan says so.
            state.Jobs.AnswerEvent(state.Jobs.PendingEvent?.Id switch
            {
                CareerEvents.LetterOffer => plan.Letter ? 0 : plan.Service ? 1 : 2,
                CareerEvents.ServiceOffer => plan.Service ? 0 : 1,
                _ => 0,
            });
            signed ??= state.Marque.Patron != null ? state.Week : null;
            pools += state.Spoils.Salvage.Any(s => s.Kind == SalvageKind.Airframe) ? 1 : 0;
            taken += SettleSpoils(state, spending, plan);
            // Raiders waiting bring the planes out of the shop, scratched as they are: a conceded fight costs a share of the cash.
            for (int i = 0; i < state.Planes.Count; i++)
            {
                if (state.Jobs.PendingDefence != null)
                {
                    state.Workshop.UnqueueRepair(i);
                }
                else if (state.Planes[i].NeedsRepair)
                {
                    state.Workshop.Repair(i);
                }
            }

            // The captain takes the first fit plane, fit pilots the rest in crew order; a plane left over stays home.
            var fliers = state.Hands.Crew.Where(c => c.Role == CrewRole.Captain || (c.IsPilot && c.IsFit)).Select(c => c.Id).Take(SortieOrder.MaxSeats).ToList();
            var fit = Enumerable.Range(0, state.Planes.Count).Where(i => state.Planes[i].CanFly).Take(fliers.Count).ToList();
            bool ready = fit.Count > 0 && state.Hands.Captain.IsFit;
            var dice = CareerDice.For(seed, "sim", sortie);

            // Raiders or collectors at the mooring are fought first, or conceded by a gang that cannot fly.
            if (state.Jobs.TakeDefence() is { } defence)
            {
                if (ready)
                {
                    Settle(Fly(state, fit, fliers, defence, skill, spending, dice));
                }
                else
                {
                    state.Jobs.AbandonContract();
                }

                state.ContinueTravel();
                continue;
            }

            if (state.ContinueTravel())
            {
                continue;
            }

            orders += state.Broker.Orders.Count(o => state.Broker.FillOrder(o.Index));
            Invest(state, spending);
            if (state.Week >= nextTrip)
            {
                nextTrip = state.Week + 2;
                if (Travel(state, skill, spending, plan, dice))
                {
                    sortie++;
                    continue;
                }
            }

            // A broker's tip is bought where it beats the board by more than its price.
            double board = state.Voyage.Board.Offers.Where(c => c.Threat <= fit.Count + skill.ThreatReach).Select(c => Worth(state, c, fit.Count, skill)).DefaultIfEmpty(0).Max();
            if (ready && state.Broker.Tips.Where(t => t.Contract.Threat <= fit.Count + skill.ThreatReach && t.Price <= Spare(state, spending))
                .OrderByDescending(t => Worth(state, t.Contract, fit.Count, skill) - t.Price)
                .Where(t => Worth(state, t.Contract, fit.Count, skill) - t.Price > board).Select(t => (TipOffer?)t).FirstOrDefault() is { } tipped)
            {
                bought += state.Broker.BuyTip(tipped.Index) ? 1 : 0;
            }

            // A hurt captain grounds the gang; the days pass one at a time, the queue working.
            var pick = !ready ? null : state.Voyage.Board.Offers
                .Where(c => c.Threat <= fit.Count + skill.ThreatReach && !state.Marque.Breaks(c))
                .OrderByDescending(c => state.Service.Patron is { } patron && state.Service.Flown < state.Tunes.Heat.ServiceSorties && !c.Tip && c.EmployerFaction == patron)
                .ThenByDescending(c => (plan.Letter || plan.Service) && state.Marque.Patron == null && !c.Tip && (plan.Service || CareerPorts.All.Any(p => p.Nation == c.EmployerFaction)))
                .ThenByDescending(c => plan.Court && !c.Tip ? state.Standing.Of(c.EmployerFaction) : Standing.Min - 1)
                .ThenByDescending(c => Worth(state, c, fit.Count, skill))
                .FirstOrDefault(c => Worth(state, c, fit.Count, skill) > 0);
            int points = pick == null ? 0 : state.Jobs.NegotiationPointsFor(pick);
            bool tip = pick is { Tip: true };
            // A tip has no fee to raise, so its points go on the salvage.
            if (pick == null || state.Jobs.Accept(pick.Id, Terms(tip ? NegotiationTerm.Salvage : term, points)) is not { } contract)
            {
                state.AdvanceDays(1);
                continue;
            }

            if (contract.Job == JobType.AirRace)
            {
                state.Jobs.PlaceStake(Stake(state));
                double at = dice.Unit(0);
                int place = at < skill.Race.First ? 1 : at < skill.Race.First + skill.Race.Second ? 2 : at < skill.Race.First + skill.Race.Second + skill.Race.Third ? 3 : 0;
                Settle(new SortieResult { PrimaryMet = place == 1, RacePlace = place });
                continue;
            }

            // A duel is the captain's alone.
            var flying = contract.Job == JobType.Duel ? fit.Take(1).ToList() : fit;
            tips += tip ? 1 : 0;
            commissions += tip ? 0 : 1;
            var flew = Fly(state, flying, fliers, contract, skill, spending, dice);
            chains.Jobs += contract.ChainSteps > 0 && !contract.Marked ? 1 : 0;
            chains.Marked += contract.Marked ? 1 : 0;
            chains.Met += contract.Marked && flew.PrimaryMet ? 1 : 0;
            Settle(flew);
        }

        Record(weeks - 1);
        return new SimulatedCareer(history, state.Ledger.Entries, state.Finished, pools, taken, kills / (double)Math.Max(1, flown))
        {
            Plan = (tips, commissions, reached[0], reached[1], reached[4], state.Notoriety.Fame),
            Brokers = (bought, orders, reached[2], reached[3], state.Spoils.Treasures.Count),
            Chains = chains,
            Signed = signed,
        };

        void Settle(SortieResult result)
        {
            state.CompleteSortie(result, Fit);
            sortie++;
            flown++;
            won += result.PrimaryMet ? 1 : 0;
            wrecks += result.Planes.Count(p => p.Crashed);
            kills += result.EnemyDowns.Count;
        }
    }

    private static Negotiation Terms(NegotiationTerm term, int points) => term switch
    {
        NegotiationTerm.Fee => new Negotiation(points, 0, 0),
        NegotiationTerm.Salvage => new Negotiation(0, points, 0),
        NegotiationTerm.Expenses => new Negotiation(0, 0, points),
        _ => new Negotiation(0, 0, 0, points),
    };

    private static LoadoutDef? Fit(int airframe) => Stock.ForModel(StockAirframes.Node(airframe));

    // The cash above the weeks of bills the gang keeps in hand.
    private static int Spare(CareerState state, GangSpending spending)
    {
        int week = state.Hands.WageBill + state.Zeppelin.WeeklyUpkeep + state.PlaneUpkeep + Math.Min(state.Tunes.DebtInstalment, state.Ledger.Debt);
        return state.Ledger.Cash - (week * spending.ReserveWeeks);
    }

    private static int Stake(CareerState state) =>
        Math.Min(state.Jobs.MaxStake, state.Ledger.Cash / 2) / state.Tunes.AirRaceStakeStep * state.Tunes.AirRaceStakeStep;

    private static double WinOdds(int threat, int planes, GangSkill skill) =>
        Math.Clamp(0.9 - (0.15 * (threat - planes)) + skill.WinShift, 0.15, 0.95);

    // What a contract is expected to bring before its costs: a race by its purses, any other by its fee or haul and the odds.
    private static double Worth(CareerState state, Contract contract, int planes, GangSkill skill)
    {
        // A chain's job counts its share of the marked target, won if every step is, over the sorties it takes.
        int later = contract.ChainSteps - contract.ChainStep;
        if (later > 0)
        {
            var (min, max) = state.Tunes.Contracts.FeeBand(contract.Threat);
            double haul = (min + max) / 2.0 * state.Tunes.FeeScale * state.Tunes.Contracts.HaulFactor * state.Tunes.Contracts.BrokerChainHaul * contract.ChainSteps;
            double odds = WinOdds(contract.Threat, planes, skill);
            return ((contract.Fee * odds) + (haul * Math.Pow(odds, later + 1))) / (later + 1);
        }

        if (contract.Job != JobType.AirRace)
        {
            // Bounties are paid won or lost, on about four planes met.
            double bounties = state.Marque.Hunts(contract.TargetFaction) ? state.Marque.PlaneBounty * 4 * skill.KillShare : 0;
            return ((contract.Fee + (contract.HaulValue * (1 - state.Marque.CourtShare(contract)))) * WinOdds(contract.Threat, planes, skill)) + bounties;
        }

        int stake = Stake(state);
        return (skill.Race.First * state.Tunes.Contracts.AirRacePurse(stake, 1)) + (skill.Race.Second * state.Tunes.Contracts.AirRacePurse(stake, 2))
            + (skill.Race.Third * state.Tunes.Contracts.AirRacePurse(stake, 3)) - stake;
    }

    // The hull an assault captures: the class the game picks for it, or an original hull as big as the fight.
    private static string SimHull(Contract contract) => HullChoice.Choose(contract, original: true, ZeppelinCatalogue.Shipped.Classes.Values) ?? contract.Threat switch { <= 2 => "piratezep", 3 => "multiplayer1zep", 4 => "cargozep1", _ => "dantezep" };

    // Takes the dearest salvage it may, keeping a plane the gang wants and selling the rest. It settles every prize, since
    // a pending one refuses the next contract. Returns the planes taken, kept or sold.
    private static int SettleSpoils(CareerState state, GangSpending spending, EconomyPlan plan)
    {
        int planes = 0;
        for (int i = 0; i < state.Spoils.Salvage.Count;)
        {
            bool plane = state.Spoils.Salvage[i].Kind == SalvageKind.Airframe;
            // A part a broker here seeks waits in the hold until the order is whole.
            var item = state.Spoils.Salvage[i];
            bool sought = state.Broker.Orders.Any(o => o.Lot.Goods == BrokerGoods.Guns ? item.Gun is { Calibre: { } c } && c == o.Lot.Calibre
                : item.Kind == SalvageKind.Engine && EngineStock.Of(item.Airframe, item.Engine) == o.Lot.Engine);
            bool keep = sought || (plane && state.Planes.Count < spending.Planes && !state.HangarFull);
            if (!state.Spoils.PickSalvage(i, sell: !keep))
            {
                i++;
                continue;
            }

            planes += plane ? 1 : 0;
            i = 0;
        }

        state.Spoils.EndSalvage();

        if (plan.KeepZeppelins && state.Spoils.ZeppelinPrizes.Count > 0 && state.Notoriety.Heat < plan.KeepUnderHeat
            && state.Spoils.ZeppelinPrizes[0].CanKeep
            && state.Zeppelin.ClassPrice(state.Spoils.ZeppelinPrizes[0].Node) > state.Zeppelin.ClassPrice(state.Zeppelin.Class))
        {
            state.Spoils.KeepZeppelinPrize(0);
        }

        // Wrecked cells go to a shipyard moored at, else to the mechanic's queue.
        if (state.Zeppelin.GasCellsWrecked && !state.Zeppelin.RepairGasCells())
        {
            state.Workshop.QueueGasCells();
        }

        while (state.Spoils.SellFoundPlane(0) || state.Spoils.SettleZeppelinPrize(0, ransom: false) || state.Spoils.RansomCaptive(0))
        {
        }

        // Food stays aboard for the next paydays.
        foreach (var (goods, n) in state.Spoils.Crates.Where(c => state.Tunes.CrateRations.All(f => f.Goods != c.Key)).ToList())
        {
            state.Market.SellCargo(goods, n);
        }

        return planes;
    }

    // Gives each bare plane a whole engine its bay takes, its stock armour and one twin gun, bought in port out of spare cash.
    private static void Outfit(CareerState state, GangSpending spending)
    {
        for (int i = 0; i < state.Planes.Count; i++)
        {
            var build = state.Planes[i].Build;
            if (build.Engine != CustomPlaneDef.EngineNone)
            {
                continue;
            }

            var engine = state.Voyage.Shelf.Engines.Select(e => e.Key).Where(e => e.Fits(build.Airframe)).OrderBy(e => e.CataloguePrice).Select(e => (EngineStock?)e).FirstOrDefault();
            var gun = state.Voyage.Shelf.Guns.Where(g => g.Value >= 2).Select(g => (int?)g.Key).LastOrDefault();
            int presses = HangarEconomy.StockArmourUnits[build.Airframe] / HangarEconomy.ArmourUnitsPerStep / 4;
            if (engine is not { } bought || gun is not { } calibre)
            {
                continue;
            }

            int cost = state.Market.BuyPrice(bought.CataloguePrice) + (2 * state.Market.BuyPrice(new GunStock(calibre).CataloguePrice))
                + state.Market.BuyPrice(4 * presses * HangarEconomy.ArmourStepCost);
            if (cost <= Spare(state, spending) && state.Market.BuyEngine(bought) && state.Market.BuyGuns(calibre, 2))
            {
                state.Workshop.FitEngine(i, bought);
                state.Workshop.FitGun(i, 0, new GunChoice(calibre, true), false);
                foreach (var zone in new[] { ArmourZone.Nose, ArmourZone.Tail, ArmourZone.LeftWing })
                {
                    state.Workshop.FitArmour(i, zone, presses);
                }
            }
        }
    }

    // Crew first, then planes for them, then the zeppelin, each only out of spare cash.
    private static void Invest(CareerState state, GangSpending spending)
    {
        foreach (var candidate in state.Voyage.Recruits.Candidates.ToList())
        {
            bool wanted = candidate.IsPilot
                ? state.Hands.Crew.Count(c => c.IsPilot) < spending.Planes - 1
                : state.Hands.Crew.All(c => c.Role != candidate.Role) && state.Hands.Crew.Count(c => c.Role != CrewRole.Captain && !c.IsPilot) < spending.GroundCrew;
            if (wanted && state.Hands.HireFee(candidate) <= Spare(state, spending))
            {
                state.Hands.Hire(candidate);
            }
        }

        Outfit(state, spending);
        if (state.Planes.Count < spending.Planes && !state.HangarFull)
        {
            var cheapest = state.Voyage.Shelf.Airframes.Select(a => (Airframe: a.Key, Price: state.Market.PlaneBuyPrice(a.Key, Fit(a.Key)))).OrderBy(a => a.Price).FirstOrDefault();
            if (cheapest.Price > 0 && cheapest.Price <= Spare(state, spending))
            {
                state.Market.BuyAirframe(cheapest.Airframe, "Plane", Fit(cheapest.Airframe));
            }
        }

        foreach (var module in NextModules(state, spending))
        {
            if (state.Zeppelin.UpgradeQuote(module).Cost <= Spare(state, spending) && state.Zeppelin.Upgrade(module))
            {
                return;
            }
        }
    }

    private static IEnumerable<ZeppelinModule> NextModules(CareerState state, GangSpending spending) =>
        Enum.GetValues<ZeppelinModule>().Where(m => state.Zeppelin.Level(m) < spending.ModuleLevel).OrderBy(state.Zeppelin.Level);

    // To a shipyard with an upgrade to pay for, else to any port whose lowest contracts the gang can fly.
    private static bool Travel(CareerState state, GangSkill skill, GangSpending spending, EconomyPlan plan, CareerDice dice)
    {
        bool yard = NextModules(state, spending).Any(m => state.Zeppelin.UpgradeQuote(m).Cost <= Spare(state, spending));
        var ports = CareerPorts.All
            .Where(p => state.Tunes.ThreatFloorOf(p.Region) <= state.Planes.Count + skill.ThreatReach && state.Voyage.TripQuote(p.Id).Refusal == null)
            .ToList();
        ports = yard && ports.Any(p => p.Shipyard) ? ports.Where(p => p.Shipyard).ToList() : ports;
        // A privateer keeps to its patron's ports, and a gang after a letter goes where a nation likes it.
        if (plan.Letter)
        {
            var home = ports.Where(p => state.Marque.Patron is { } patron ? p.Nation == patron : state.Standing.TierOf(p.Nation, state.Tunes) > Standing.Neutral).ToList();
            ports = home.Count > 0 || state.Marque.Patron != null ? home : ports;
        }

        if (ports.Count == 0)
        {
            return false;
        }

        // A trip over a payday takes a week's food along.
        string to = ports[dice.Range(0, 0, ports.Count - 1)].Id;
        while (state.Day + state.Voyage.TripQuote(to).Days >= state.NextPayday && state.Hands.RationsAboard < state.Hands.Crew.Count
            && state.Market.BuyCargo(state.Tunes.CrateRations[0].Goods, 1))
        {
        }

        state.Travel(to);
        return true;
    }

    // The outcome model. Odds fall as threat outruns the flight, and damage, part hits and crashes
    // rise with threat. A lost sortie doubles the crash odds.
    private static SortieResult Fly(CareerState state, List<int> fit, List<int> fliers, Contract contract, GangSkill skill, GangSpending spending, CareerDice dice)
    {
        int draw = 10;
        var claimed = new Dictionary<AmmoLine, int>();
        var loads = fit.Select(i => Arm(state, state.Planes[i].Build, spending, claimed)).ToList();
        double armed = loads.Average(l => (l.Rounds.Count + l.Racks) / (double)FullLoads) * ArmedWinBonus;
        // Only a warned target's ambush is weighed, as every other is part of the odds already.
        bool ambush = contract.Warned && ContractModifiers.Roll(contract, CareerWeather.None, state.Tunes).Ambush;
        double win = Math.Min(0.95, WinOdds(contract.Threat + (ambush ? state.Tunes.Contracts.AmbushThreatShift : 0), fit.Count, skill) + armed);
        bool primary = dice.Unit(draw++) < win;
        int secondaries = Enumerable.Range(0, 2).Count(_ => dice.Unit(draw++) < win * 0.5);
        var downs = Downs(state, contract, primary, skill, dice);
        var reports = new List<PlaneReport>();
        foreach (var (i, seat) in fit.Select((plane, seat) => (plane, seat)))
        {
            var damage = new int[4];
            for (int z = 0; z < 4; z++)
            {
                damage[z] = dice.Range(draw++, 0, 5 * contract.Threat);
            }

            bool crashed = dice.Unit(draw++) < 0.03 * contract.Threat * (primary ? 1 : 2) * skill.CrashFactor;
            var parts = dice.Unit(draw++) < 0.1 * contract.Threat ? PlaneInstance.GunPart(0) : PlaneParts.None;
            bool bailed = dice.Unit(draw++) < BailShare;
            reports.Add(new PlaneReport
            {
                Plane = i,
                Pilot = fliers[seat],
                ZoneDamage = damage,
                PartsHit = parts,
                Crashed = crashed,
                Bailed = crashed && bailed,
                // The captain scores most of them, as in the user's saves.
                Kills = seat == 0 ? downs.Count - (fit.Count > 1 ? downs.Count / 4 : 0) : seat == 1 ? downs.Count / 4 : 0,
                RoundsFired = loads[seat].Rounds,
                RocketsFired = loads[seat].Rockets,
            });
        }

        var result = new SortieResult
        {
            PrimaryMet = primary,
            SecondariesMet = primary ? secondaries : 0,
            Planes = reports,
            EnemyDowns = downs,
            // Every collectors' defence lost is the hull lost, which ends the career.
            HullLost = !primary && contract.Job == JobType.Defence,
        };
        // A raid is won by its boarding; an assault can be won without one.
        bool raid = contract.Job == JobType.CargoRaid;
        if (primary && (raid || (contract.Job == JobType.ZeppelinAssault && dice.Unit(draw++) < skill.CapturesZeppelin)))
        {
            result.Prizes.Add(new CapturedPrize(raid ? PrizeKind.Transport : PrizeKind.Zeppelin, SimHull(contract), state.Tunes.Sortie.PrizeZeppelinCaptives));
            foreach (var (goods, n) in raid ? Boarding.RaidCargo(contract.Seed, contract.Threat, state.Tunes) : Boarding.ZeppelinCargo(contract.Seed, state.Tunes))
            {
                result.Crates[goods] = n;
            }
        }

        return result;
    }

    // Buys and loads one plane's specialist rounds and racks, the hold's unclaimed stock first. A load the shelf or the
    // spare cash cannot cover flies slug, or an empty pylon.
    private static (Dictionary<AmmoLine, int> Rounds, Dictionary<string, int> Rockets, int Racks) Arm(CareerState state, CustomPlaneDef build,
        GangSpending spending, Dictionary<AmmoLine, int> claimed)
    {
        var rounds = new Dictionary<AmmoLine, int>();
        int Free(AmmoLine line) => state.Hold.RoundsOf(line) - claimed.GetValueOrDefault(line);
        foreach (var gun in build.Guns.Where(g => !g.IsEmpty).Take(spending.AmmoGroups))
        {
            int load = PortShelf.RoundsPerPackage(gun.Calibre!.Value) / (gun.Twin ? 1 : 2);
            var line = PortShelf.SpecialistKinds.Select(k => new AmmoLine(gun.Calibre.Value, k))
                .OrderByDescending(Free).ThenByDescending(state.Voyage.Shelf.PackagesOf).First();
            if (Free(line) >= load || (state.Market.PackageBuyPrice(line) <= Spare(state, spending) && state.Market.BuyRounds(line, 1)))
            {
                claimed[line] = claimed.GetValueOrDefault(line) + load;
                rounds[line] = rounds.GetValueOrDefault(line) + (int)(load * RoundsFiredShare);
            }
        }

        var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
        int racks = 0;
        for (int cells = Math.Min(spending.Racks, build.LeftHardpoints + build.RightHardpoints); racks < cells; racks++)
        {
            // The cheapest rack on the shelf.
            string? id = state.Voyage.Shelf.RocketStock.Select(r => r.Key).Where(r => state.Voyage.Shelf.RacksOf(r, state.Tunes) > 0)
                .OrderBy(state.Market.RackBuyPrice).FirstOrDefault();
            if (id == null || state.Market.RackBuyPrice(id) > Spare(state, spending) || !state.Market.BuyRockets(id, 1))
            {
                break;
            }

            rockets[id] = rockets.GetValueOrDefault(id) + state.Tunes.Market.RocketRack(id);
        }

        return (rounds, rockets, racks);
    }

    // The enemies a won sortie downs, its KillShare of those met and half as many in a lost one. They are bought from the contract's budget as the generator buys them.
    private static List<EnemyDown> Downs(CareerState state, Contract contract, bool primary, GangSkill skill, CareerDice dice)
    {
        var downs = new List<EnemyDown>();
        if (contract.Job is JobType.Recon or JobType.Smuggling or JobType.Exhibition)
        {
            return downs;
        }

        var airframes = MissionGenerator.EnemyAirframes(contract.TargetFaction, contract.Threat, state.Tunes);
        double money = contract.Threat * state.Tunes.Contracts.BudgetPerSkull * skill.KillShare * (primary ? 1.0 : 0.5);
        for (int draw = 100; ; draw += 5)
        {
            int airframe = airframes[dice.Range(draw, 0, airframes.Count - 1)];
            int tier = Math.Clamp(((contract.Threat - 1) * 3 / 4) + dice.Range(draw + 1, -1, 1), 0, 3);
            money -= MissionGenerator.PlaneValue(airframe) * state.Tunes.Contracts.SkillFactors[tier];
            if (money < 0 && downs.Count > 0)
            {
                break;
            }

            var fit = Fit(airframe);
            var rockets = (fit?.Hardpoints?.Stock ?? Array.Empty<string>()).GroupBy(id => id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => Math.Max(1, g.Count() * state.Tunes.Market.RocketRack(g.Key) / 2), StringComparer.Ordinal);
            downs.Add(new EnemyDown(airframe, CareerState.Starter(airframe, 0, fit).Guns, 1, rockets,
                OverLand: dice.Unit(draw + 2) < OverLandShare, Bailed: dice.Unit(draw + 3) < BailShare, ByGang: true));
        }

        // A bounty's rival ace falls with a won contract, the brig's dearest captive when it bails out.
        if (primary && state.Rivals.Target(contract, state.Week) is { } ace)
        {
            downs[0] = downs[0] with { Ace = ace.Id };
        }

        return downs;
    }
}
