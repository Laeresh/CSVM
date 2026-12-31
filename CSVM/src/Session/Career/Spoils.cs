using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// What a sortie brings home, owned by <see cref="CareerState"/> as <c>Spoils</c>: the salvage pool, the hold's
/// crates, treasures, found planes, captured zeppelins and the brig's captives. The hub's <see cref="CareerState.CompleteSortie"/> calls <see cref="RollSalvage"/>, <see cref="TakePrizes"/>
/// and <see cref="TakeCaptives"/> in its own order; the brig's records and rolls are <see cref="Captive"/>'s.
/// </summary>
public sealed class Spoils
{
    private readonly CareerState _career;
    private readonly List<SalvageItem> _salvage = new();
    private readonly Dictionary<GoodsKind, int> _cargo = new();
    private readonly List<PlaneInstance> _foundPlanes = new();
    private readonly List<ZeppelinPrize> _zeppelinPrizes = new();
    private readonly List<Captive> _captives = new();
    private readonly List<Treasure> _treasures = new();

    internal Spoils(CareerState career) => _career = career;

    /// <summary>The last won sortie's salvage pool, dearest first, until its points buy
    /// nothing more or the captain is done; empty otherwise.</summary>
    public IReadOnlyList<SalvageItem> Salvage => _salvage;

    /// <summary>The points left to spend on <see cref="Salvage"/>; zero once the pool is gone.</summary>
    public int SalvagePoints { get; private set; }

    /// <summary>The crates in the cargo hold by goods, none listed at zero.</summary>
    public IReadOnlyDictionary<GoodsKind, int> Crates => _cargo;

    /// <summary>The crates in the cargo hold; a capture stows no more than <see cref="Zeppelin.CargoHoldCap"/>.</summary>
    public int CrateCount => _cargo.Values.Sum();

    /// <summary>Fitted planes found in captured cargo with the hangar deck full. Each waits for the
    /// captain to sell it (<see cref="SellFoundPlane"/>) or make room for it (<see cref="KeepFoundPlane"/>).</summary>
    public IReadOnlyList<PlaneInstance> FoundPlanes => _foundPlanes;

    /// <summary>Captured zeppelins waiting to be sold or ransomed (<see cref="SettleZeppelinPrize"/>).</summary>
    public IReadOnlyList<ZeppelinPrize> ZeppelinPrizes => _zeppelinPrizes;

    /// <summary>The treasures aboard in the order taken, which take no room in the hold. Each waits for a buyer
    /// (<see cref="FindBuyer"/>); one the captain will not sell stays as the gang's collection.</summary>
    public IReadOnlyList<Treasure> Treasures => _treasures;

    /// <summary>Whether a found plane or a captured zeppelin waits for the captain's call; no contract
    /// is accepted until none does.</summary>
    public bool PrizePending => _foundPlanes.Count > 0 || _zeppelinPrizes.Count > 0;

    /// <summary>The captives in the brig in the order taken, each waiting for <see cref="RansomCaptive"/>,
    /// <see cref="RecruitCaptive"/> or <see cref="ReleaseCaptive"/>.
    /// A full brig blocks nothing: the next capture's extra captives are released.</summary>
    public IReadOnlyList<Captive> Captives => _captives;

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>What the port pays at once for salvage <paramref name="item"/>: the sell rate on each of its count.</summary>
    public int SalvageSalePrice(SalvageItem item) => item.Count * _career.Market.SellPrice(item.UnitPrice(Tunes));

    /// <summary>Whether the points left cover salvage <paramref name="item"/>'s (<see cref="SalvageItem.Points"/>).</summary>
    public bool CanAfford(SalvageItem item) => (item ?? throw new ArgumentNullException(nameof(item))).Points(Tunes) <= SalvagePoints;

    /// <summary>Spends salvage item <paramref name="index"/>'s points on it: into the hold,
    /// or sold at once at the port's rate when <paramref name="sell"/>. A picked airframe joins bare, named <paramref name="type"/>
    /// and the lowest free number, in the enemy's shipped skins (<see cref="PlaneInstance.ShippedSkins"/>).
    /// Once the points left cover nothing in the pool the salvage ends, and the employer takes the rest.
    /// Refused past the points left or for no such item, and an airframe kept with the hangar deck full.</summary>
    public bool PickSalvage(int index, bool sell, string type = "Plane")
    {
        if (index < 0 || index >= _salvage.Count || !CanAfford(_salvage[index]))
        {
            return false;
        }

        var item = _salvage[index];
        if (!sell && item.Kind == SalvageKind.Airframe && _career.HangarFull)
        {
            return false;
        }

        var hold = _career.Hold;
        if (sell)
        {
            _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, SalvageSalePrice(item), FormattableString.Invariant($"salvage: {item.Count} x {item.Kind}"));
            _career.Hands.PayShares(SalvageSalePrice(item), "of a salvage sale");
        }
        else if (item.Kind == SalvageKind.Gun)
        {
            hold.AddGun(item.Gun, false);
        }
        else if (item.Kind == SalvageKind.Engine)
        {
            hold.AddEngines(EngineStock.Of(item.Airframe, item.Engine), 1);
        }
        else if (item.Kind == SalvageKind.Rockets)
        {
            hold.AddRockets(item.Rocket, item.Rockets);
        }
        else if (item.Kind == SalvageKind.Rounds)
        {
            hold.AddRounds(item.Line, PortShelf.RoundsPerPackage(item.Line.Calibre));
        }
        else
        {
            _career.AddPlane(new PlaneInstance(CareerState.Bare(item.Airframe, _career.FreeName(type))) { ShippedSkins = true });
        }

        _salvage.RemoveAt(index);
        SalvagePoints -= item.Points(Tunes);
        if (!_salvage.Any(CanAfford))
        {
            EndSalvage();
        }

        return true;
    }

    /// <summary>Ends the salvage: the points left are lost and the pool goes to the employer.</summary>
    public void EndSalvage()
    {
        _salvage.Clear();
        SalvagePoints = 0;
    }

    /// <summary>What <see cref="SellFoundPlane"/> pays for found plane <paramref name="found"/>.</summary>
    public int FoundPlaneSalePrice(int found) => _career.Market.PlaneSalePrice(_foundPlanes[found]);

    /// <summary>Sells found plane <paramref name="found"/> whole, as <see cref="Market.SellPlane"/> sells a plane.
    /// False for no such plane.</summary>
    public bool SellFoundPlane(int found)
    {
        if (found < 0 || found >= _foundPlanes.Count)
        {
            return false;
        }

        _career.Market.SellOff(_foundPlanes[found]);
        _foundPlanes.RemoveAt(found);
        return true;
    }

    /// <summary>Moves found plane <paramref name="found"/> onto the hangar deck, first selling gang plane
    /// <paramref name="sell"/> as <see cref="Market.SellPlane"/> does when given. That sale may leave only the
    /// found plane able to fly. Refused, changing nothing, while the deck would still be full.</summary>
    public bool KeepFoundPlane(int found, int? sell = null)
    {
        var planes = _career.Planes;
        if (found < 0 || found >= _foundPlanes.Count || planes.Count - (sell == null ? 0 : 1) >= _career.Zeppelin.HangarDeckCap)
        {
            return false;
        }

        var plane = _foundPlanes[found];
        if (sell is { } index)
        {
            if (index < 0 || index >= planes.Count || !(_career.Market.CanSellPlane(index) || plane.CanFly))
            {
                return false;
            }

            _career.Market.SellOff(planes[index]);
        }

        _foundPlanes.RemoveAt(found);
        _career.AddPlane(plane);
        return true;
    }

    /// <summary>Why <see cref="KeepZeppelinPrize"/> refuses captured zeppelin <paramref name="index"/>, or null when it keeps it.</summary>
    public string? KeepRefusal(int index) =>
        index < 0 || index >= _zeppelinPrizes.Count || !_zeppelinPrizes[index].CanKeep ? Lines.Text("career_zeppelin.cannot_keep")
        : _career.Zeppelin.InYard ? Lines.Text("career_zeppelin.keep_in_yard")
        : null;

    /// <summary>Makes captured zeppelin <paramref name="index"/> the gang's hull, of the class it is.
    /// Every module keeps its level, the gas cells start wrecked and the old hull sells for <see cref="MarketTunes.OldHullSaleShare"/>
    /// of its class's price. The owner loses standing and the law hears of it. False, changing nothing, for any <see cref="KeepRefusal"/>.</summary>
    public bool KeepZeppelinPrize(int index)
    {
        if (KeepRefusal(index) != null)
        {
            return false;
        }

        var prize = _zeppelinPrizes[index];
        _zeppelinPrizes.RemoveAt(index);
        var zeppelin = _career.Zeppelin;
        string old = zeppelin.Class;
        int sale = (int)Math.Round(zeppelin.ClassPrice(old) * Tunes.Market.OldHullSaleShare, MidpointRounding.AwayFromZero);
        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, sale, "old zeppelin " + old);
        zeppelin.Class = prize.Node;
        zeppelin.Paint = null;
        zeppelin.WreckGasCells();
        _career.Standing.Change(prize.Owner, -Tunes.Market.KeptZeppelinStanding);
        _career.Notoriety.Add(Tunes.Market.HeatKeptZeppelin);
        return true;
    }

    /// <summary>Sells captured zeppelin <paramref name="index"/> for its price, or takes its
    /// <see cref="ZeppelinPrize.Ransom"/> under <see cref="LedgerCategory.Ransom"/>. False for no such prize.</summary>
    public bool SettleZeppelinPrize(int index, bool ransom)
    {
        if (index < 0 || index >= _zeppelinPrizes.Count)
        {
            return false;
        }

        var prize = _zeppelinPrizes[index];
        _zeppelinPrizes.RemoveAt(index);
        _career.Ledger.Earn(_career.Day, ransom ? LedgerCategory.Ransom : LedgerCategory.Sale, ransom ? prize.Ransom(Tunes) : prize.Price, "zeppelin " + prize.Title);
        return true;
    }

    /// <summary>Ransoms captive <paramref name="index"/> at the moored port, any port paying, for its
    /// <see cref="Captive.Ransom"/> under <see cref="LedgerCategory.Ransom"/>. A rival ace goes back to its gang,
    /// its grudge kept. False for no such captive.</summary>
    public bool RansomCaptive(int index)
    {
        if (TakeCaptive(index) is not { } captive)
        {
            return false;
        }

        if (CapturedAce(captive) is { } ace)
        {
            ace.State = AceState.Active;
        }

        _career.Ledger.Earn(_career.Day, LedgerCategory.Ransom, captive.Ransom, FormattableString.Invariant($"captive {captive.Rank} at {_career.Voyage.Moored.Id}"));
        return true;
    }

    /// <summary>Recruits captive <paramref name="index"/> into the crew for no fee, the wage running from the next payday,
    /// as <see cref="Captive.Recruit"/> rolls it. A rival ace's roster entry becomes <see cref="AceState.Defected"/> and its
    /// gang's grudge rises by <see cref="MarketTunes.CaptiveRecruitGrudge"/>. Null, changing nothing, for no such captive,
    /// the quarters full or the career <see cref="CareerState.Finished"/>.</summary>
    public CrewMember? RecruitCaptive(int index)
    {
        if (_career.Finished || _career.Hands.QuartersFull || TakeCaptive(index) is not { } captive)
        {
            return null;
        }

        var ace = CapturedAce(captive);
        var member = _career.Hands.Enlist(captive.Recruit(ace, AceNames.Shipped, Tunes));
        if (ace != null)
        {
            ace.State = AceState.Defected;
            GrudgeOf(ace.Gang, Tunes.Market.CaptiveRecruitGrudge);
        }

        return member;
    }

    /// <summary>Releases captive <paramref name="index"/> at the moored port: its faction's standing rises by
    /// <see cref="MarketTunes.CaptiveReleaseStanding"/> and fame by <see cref="MarketTunes.CaptiveReleaseFame"/>. A rival ace
    /// goes back to its gang, its grudge flag cleared, and the gang's grudge falls by <see cref="MarketTunes.CaptiveReleaseGrudgeCut"/>.
    /// False for no such captive or the career <see cref="CareerState.Finished"/>.</summary>
    public bool ReleaseCaptive(int index)
    {
        if (_career.Finished || TakeCaptive(index) is not { } captive)
        {
            return false;
        }

        _career.Standing.Change(captive.Faction, Tunes.Market.CaptiveReleaseStanding);
        _career.Notoriety.Fame += Tunes.Market.CaptiveReleaseFame;
        if (CapturedAce(captive) is { } ace)
        {
            ace.State = AceState.Active;
            ace.Grudge = false;
            GrudgeOf(ace.Gang, -Tunes.Market.CaptiveReleaseGrudgeCut);
        }

        return true;
    }

    /// <summary>Puts <paramref name="plane"/> on the hangar deck, or with the deck full in <see cref="FoundPlanes"/> to wait.</summary>
    internal void Stow(PlaneInstance plane)
    {
        if (_career.HangarFull)
        {
            _foundPlanes.Add(plane);
        }
        else
        {
            _career.AddPlane(plane);
        }
    }

    /// <summary>Restores the saved crates, the found planes and the captured zeppelins waiting for a
    /// call; the store's seam.</summary>
    internal void RestorePrizes(IEnumerable<KeyValuePair<GoodsKind, int>> crates, IEnumerable<PlaneInstance> found, IEnumerable<ZeppelinPrize> zeppelins)
    {
        foreach (var (kind, n) in crates)
        {
            StowCrates(kind, Math.Max(0, n));
        }

        _foundPlanes.AddRange(found);
        _zeppelinPrizes.AddRange(zeppelins);
    }

    /// <summary>Restores the saved treasures; the store's seam.</summary>
    internal void RestoreTreasures(IEnumerable<Treasure> treasures) => _treasures.AddRange(treasures);

    /// <summary>Takes <paramref name="treasure"/> aboard, or nothing for none.</summary>
    internal void StowTreasure(Treasure? treasure)
    {
        if (treasure != null)
        {
            _treasures.Add(treasure);
        }
    }

    /// <summary>The offer a broker in port brings for one of the <see cref="Treasures"/> on <paramref name="trigger"/>, as the event that
    /// asks the captain. Null with no broker to ask, no treasure to ask for or the chance missed. The treasure asked for is not asked for again
    /// within <see cref="MarketTunes.TreasureAskDays"/>, sold or not.</summary>
    internal PendingEvent? FindBuyer(EventTrigger trigger)
    {
        int day = _career.Day;
        var open = Enumerable.Range(0, _treasures.Count).Where(i => _treasures[i].AskedOn is not { } asked || day - asked >= Tunes.Market.TreasureAskDays).ToList();
        var dice = CareerDice.For(_career.Seed, "treasure-buyer", day, (int)trigger);
        if (trigger == EventTrigger.Trip || open.Count == 0 || _career.Broker.Fence is not { } fence || dice.Unit(0) >= Tunes.Market.TreasureBuyerChance)
        {
            return null;
        }

        int at = open[dice.Range(1, 0, open.Count - 1)];
        var (min, max) = Tunes.Market.TreasureOffer;
        int price = (int)Math.Round(_treasures[at].Value * (min + ((max - min) * dice.Unit(2))) * _career.Broker.TreasureFactor(fence) / 100, MidpointRounding.AwayFromZero) * 100;
        _treasures[at] = _treasures[at] with { AskedOn = day };
        return new PendingEvent(CareerEvents.TreasureBuyer, day, Treasure: at, Price: price);
    }

    /// <summary>Sells the treasure <paramref name="offer"/> asks for at its price. Nothing for an event that asks for none.</summary>
    internal void SellTreasure(PendingEvent offer)
    {
        if (offer is not { Treasure: { } at, Price: { } price } || at < 0 || at >= _treasures.Count)
        {
            return;
        }

        _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, price, "treasure: " + _treasures[at].Id);
        _treasures.RemoveAt(at);
        _career.Standing.Change(_career.Broker.Fence?.Id, Tunes.BrokerTrust);
        _career.Hands.PayShares(price, "of a treasure sale");
    }

    /// <summary>Restores the saved brig; the store's seam. A save over the cap keeps every captive.</summary>
    internal void RestoreCaptives(IEnumerable<Captive> captives) => _captives.AddRange(captives);

    /// <summary>Restores a saved salvage pool and its points exactly; the store's seam.</summary>
    internal void RestoreSalvage(IEnumerable<SalvageItem> pool, int points)
    {
        _salvage.AddRange(pool);
        SalvagePoints = _salvage.Count > 0 ? points : 0;
    }

    /// <summary>Puts <paramref name="captive"/> in the brig, its room checked by the caller: a rival ace or a
    /// rebel taken in the hub's settling.</summary>
    internal void Imprison(Captive captive) => _captives.Add(captive);

    /// <summary>Gives each captive the personnel file <paramref name="file"/> answers for the member it would become.</summary>
    internal void FileCaptives(Func<CrewMember, PersonnelFile> file)
    {
        for (int i = 0; i < _captives.Count; i++)
        {
            _captives[i] = _captives[i] with { File = file(_captives[i].Recruit(CapturedAce(_captives[i]), AceNames.Shipped, Tunes)) };
        }
    }

    /// <summary>Adds <paramref name="n"/> crates of <paramref name="kind"/>, or takes them when negative; a kind at zero
    /// leaves the list.</summary>
    internal void StowCrates(GoodsKind kind, int n)
    {
        int left = _cargo.GetValueOrDefault(kind) + n;
        if (left > 0)
        {
            _cargo[kind] = left;
        }
        else
        {
            _cargo.Remove(kind);
        }
    }

    /// <summary>Puts a sortie's captives in the brig, met primary or not, rolled by <see cref="Captive.Roll"/> from the
    /// contract's target faction. Pilots go in before crew, each in boarding order, up to <see cref="Zeppelin.BrigCap"/>; the rest are
    /// released. One held may be a player's own person (<see cref="Casting"/>).</summary>
    internal CaptiveOutcome TakeCaptives(SortieResult result, Contract contract)
    {
        var taken = result.Prizes
            .SelectMany((prize, p) => Enumerable.Range(0, Math.Max(0, prize.Captives))
                .Select(i => Captive.Roll(_career.Seed, _career.Day, p, i, contract.Threat, Tunes, contract.TargetFaction)))
            .OrderByDescending(c => c.Rank)
            .ToList();
        var held = taken.Take(Math.Max(0, _career.Zeppelin.BrigCap - _captives.Count)).Select(_career.People.Cast).ToList();
        _captives.AddRange(held);
        return new CaptiveOutcome(held, taken.Skip(held.Count).ToList());
    }

    /// <summary>Takes a sortie's capture, met primary or not. Crates go into the cargo hold dearest first up to
    /// <see cref="Zeppelin.CargoHoldCap"/>, the rest sold at once at <see cref="Cargo.AtOncePrice"/>. A captured
    /// zeppelin joins <see cref="ZeppelinPrizes"/> at <paramref name="threat"/> skulls' price less the prize court's <paramref name="courtShare"/>. A captured
    /// transport rolls <see cref="Cargo.FoundAirframe"/>, a <see cref="CareerState.Starter"/> build of <paramref name="stockFit"/>'s fit.
    /// It joins the planes unworn, or waits in <see cref="FoundPlanes"/>; no lookup leaves it gunless.</summary>
    internal PrizeOutcome TakePrizes(SortieResult result, int threat, Func<int, LoadoutDef?>? stockFit, double courtShare = 0, string? owner = null)
    {
        var stowed = new Dictionary<GoodsKind, int>();
        var sold = new Dictionary<GoodsKind, int>();
        foreach (var (kind, n) in result.Crates.Where(c => c.Value > 0).OrderByDescending(c => Cargo.BasePrice(c.Key, Tunes)).ThenBy(c => c.Key))
        {
            int take = Math.Min(n, Math.Max(0, _career.Zeppelin.CargoHoldCap - CrateCount));
            if (take > 0)
            {
                StowCrates(kind, take);
                stowed[kind] = take;
            }

            if (n > take)
            {
                sold[kind] = n - take;
            }
        }

        int cash = sold.Sum(s => s.Value * Cargo.AtOncePrice(s.Key, Tunes));
        if (cash > 0)
        {
            _career.Ledger.Earn(_career.Day, LedgerCategory.Sale, cash, FormattableString.Invariant($"cargo sold at once: {sold.Values.Sum()} crate(s)"));
        }

        var found = new List<PlaneInstance>();
        for (int i = 0; i < result.Prizes.Count; i++)
        {
            var prize = result.Prizes[i];
            if (prize.Kind == PrizeKind.Zeppelin)
            {
                _zeppelinPrizes.Add(new ZeppelinPrize(prize.Node, (int)Math.Round(Math.Max(1, threat) * Tunes.Market.ZeppelinPrizePerThreat * (1 - courtShare), MidpointRounding.AwayFromZero), prize.Name, owner));
            }
            else if (Cargo.FoundAirframe(_career.Seed, _career.Day, i, Tunes) is { } airframe)
            {
                var fit = stockFit?.Invoke(airframe);
                var build = CareerState.Starter(airframe, 0, fit);
                build.Name = _career.FreeName(fit is { Display.Length: > 0 } ? fit.Display : "Plane");
                var plane = new PlaneInstance(build);
                Stow(plane);
                found.Add(plane);
            }
        }

        return new PrizeOutcome(stowed, sold, cash, found);
    }

    /// <summary>
    /// Replaces the salvage pool with <paramref name="result"/>'s wrecks (wingmen-market decisions 17 and 18). Only a
    /// met primary leaves any. A gang kill over land yields its guns, engine, stocked rockets and specialist rounds.
    /// Each is ruined at its tune's chance (<c>salvage</c> stream, by day and down); the airframe stays at its own (G84).
    /// The pool waits on <paramref name="points"/> even when they cover nothing in it, so the captain sees what was there.</summary>
    internal void RollSalvage(SortieResult result, int points)
    {
        EndSalvage();
        if (!result.PrimaryMet)
        {
            return;
        }

        var pool = new List<SalvageItem>();
        for (int i = 0; i < result.EnemyDowns.Count; i++)
        {
            var down = result.EnemyDowns[i];
            if (!down.ByGang || !down.OverLand)
            {
                continue;
            }

            // One draw per part at a fixed index, so one part's roll never moves another's.
            var dice = CareerDice.For(_career.Seed, "salvage", _career.Day, i);
            bool Whole(int draw) => dice.Unit(draw) >= Tunes.Market.SalvageRuinChance;
            bool Unspent(int draw) => dice.Unit(draw) >= Tunes.Market.SalvageMunitionsRuinChance;
            for (int slot = 0; slot < down.Guns.Count; slot++)
            {
                if (!down.Guns[slot].IsEmpty && Whole(slot))
                {
                    pool.Add(new SalvageItem(SalvageKind.Gun, down.Airframe, Gun: down.Guns[slot]));
                }
            }

            int draw = CustomPlaneDef.GunSlots;
            if (down.Engine != CustomPlaneDef.EngineNone && Whole(draw))
            {
                pool.Add(new SalvageItem(SalvageKind.Engine, down.Airframe, Engine: down.Engine));
            }

            // The AI flies slug, which the shelf never sells, so the wreck's rounds are a specialist kind rolled as the shelf stocks them.
            if (down.Guns.FirstOrDefault(g => !g.IsEmpty) is { IsEmpty: false } gun && Unspent(draw + 1))
            {
                var kind = PortShelf.SpecialistKinds[dice.Range(draw + 2, 0, PortShelf.SpecialistKinds.Length - 1)];
                pool.Add(new SalvageItem(SalvageKind.Rounds, down.Airframe, Gun: new GunChoice(gun.Calibre, false), Ammo: kind));
            }

            if (dice.Unit(draw + 3) < Tunes.Market.SalvageAirframeChance)
            {
                pool.Add(new SalvageItem(SalvageKind.Airframe, down.Airframe));
            }

            // Only rockets the shelf stocks are loot: an AI-only weapon such as the incendiary wep_04 fits no pylon.
            draw += 4;
            foreach (var (id, n) in down.Rockets.Where(r => r.Value > 0 && Tunes.Market.RocketPrices.ContainsKey(r.Key)).OrderBy(r => r.Key, StringComparer.Ordinal))
            {
                if (Unspent(draw++))
                {
                    pool.Add(new SalvageItem(SalvageKind.Rockets, down.Airframe, Rocket: id, Rockets: n));
                }
            }
        }

        // Dearest first, so the page's capped list shows the best of it.
        RestoreSalvage(pool.OrderByDescending(SalvageSalePrice), points);
    }

    /// <summary>The roster entry of a captured rival ace still held captive, or null; the Crew tab's captive file reads its recruit.</summary>
    internal RosterAce? CapturedAce(Captive captive) =>
        captive.Ace is { } id && _career.Rivals.Ace(id) is { State: AceState.Captive } ace ? ace : null;

    // Takes captive index out of the brig, or null for no such captive.
    private Captive? TakeCaptive(int index)
    {
        if (index < 0 || index >= _captives.Count)
        {
            return null;
        }

        var captive = _captives[index];
        _captives.RemoveAt(index);
        return captive;
    }

    // Moves an active rival gang's grudge by delta; a gang no longer active moves nothing.
    private void GrudgeOf(string gang, int delta)
    {
        if (_career.Rivals.Of(gang) is { } rival)
        {
            rival.Grudge += delta;
        }
    }
}
