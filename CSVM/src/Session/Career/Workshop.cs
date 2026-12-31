using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's one work queue and the hangar's fitting, owned by <see cref="CareerState"/> as <c>Workshop</c>.
/// Every repair and refit is a job in <see cref="Shop"/> (zeppelin-travel decision 27), worked in order daily when the
/// hub's day loop calls <see cref="Work"/>. Fitting moves engines, guns and armour between the hold and a plane,
/// each change tried on a copy of the build first.
/// </summary>
public sealed class Workshop
{
    /// <summary>The name the gas cells' repair job takes in <see cref="Shop"/>, where a plane's build name stands.</summary>
    public const string GasCellsJob = "Gas cells";

    private readonly CareerState _career;
    private readonly List<ShopJob> _shop = new();

    internal Workshop(CareerState career) => _career = career;

    /// <summary>The gang's one work queue in working order: every repair and refit (zeppelin-travel decision 27).</summary>
    public IReadOnlyList<ShopJob> Shop => _shop;

    /// <summary>The work queue's hours a day while moored here (<see cref="WorkHoursPerDay"/>).</summary>
    public int ShopHoursPerDay => WorkHoursPerDay(inPort: true);

    /// <summary>Why the last <see cref="FitEngine"/>, <see cref="FitGun"/>, <see cref="FitArmour"/> or
    /// <see cref="FitHardpoints"/> was refused: overweight, cash or damaged armour. Null after a fit, and
    /// for a refusal the hangar's lists never offer. Not saved.</summary>
    public string? FitRefusal { get; private set; }

    private CareerTunes Tunes => _career.Tunes;

    private IReadOnlyList<PlaneInstance> Planes => _career.Planes;

    /// <summary>Whether the hangar refuses a change to <paramref name="after"/> from a plane weighing <paramref name="before"/>:
    /// over capacity and heavier than before. Each swap of a used offer's rolled fit passes it too.</summary>
    public static bool Overweight(CustomPlaneDef after, int before)
    {
        var bill = HangarEconomy.Price(after, null);
        return bill.Total.Weight > bill.Capacity && bill.Total.Weight > before;
    }

    /// <summary>The work queue's hours a day (zeppelin-travel decision 27). A fit mechanic aboard works the mechanics'
    /// hours summed times the machine shop's factor. Moored, that is times <see cref="MarketTunes.ShipyardWorkFactor"/>
    /// at a shipyard or <see cref="MarketTunes.PortWorkFactor"/> elsewhere. Without one the port's crew
    /// works <see cref="MarketTunes.YardHoursPerDay"/> moored and nobody works on a trip.</summary>
    public int WorkHoursPerDay(bool inPort)
    {
        double mechanics = _career.Hands.Crew.Where(c => c.Role == CrewRole.Mechanic && c.IsFit).Sum(c => Tunes.Market.MechanicHoursFor(c.Skill));
        if (mechanics == 0)
        {
            return inPort ? Tunes.Market.YardHoursPerDay : 0;
        }

        double facilities = !inPort ? 1.0 : _career.Voyage.Moored.Shipyard ? Tunes.Market.ShipyardWorkFactor : Tunes.Market.PortWorkFactor;
        return (int)Math.Round(mechanics * _career.Zeppelin.AtLevel(Tunes.MachineShopFactors, ZeppelinModule.MachineShop) * facilities, MidpointRounding.AwayFromZero);
    }

    /// <summary>The hangar's repair of plane <paramref name="index"/>: <see cref="QueueRepair"/>, since
    /// the port yard works the one queue too (zeppelin-travel decision 27).</summary>
    public bool Repair(int index) => QueueRepair(index);

    /// <summary>What the queue bills for plane <paramref name="index"/>'s outstanding fixes, and the
    /// work hours they take. The bill is in-house while <see cref="Hands.MechanicAboard"/>, the yard's price
    /// otherwise. Hours already put into the current fix are not counted off.</summary>
    public (int Cost, int Hours) ShopQuote(int index) => ShopQuote(Planes[index]);

    /// <summary><see cref="ShopQuote(int)"/> for <paramref name="plane"/>, the gang's or a found one, which a sale reads.</summary>
    public (int Cost, int Hours) ShopQuote(PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var fixes = plane.Fixes(Tunes);
        return (fixes.Sum(f => RepairPrice(plane, f.Cost, _career.Hands.MechanicAboard)), fixes.Sum(f => f.Hours));
    }

    /// <summary>The work hours left on plane <paramref name="index"/>'s job in the queue,
    /// its refit's included; 0 when it is not queued.</summary>
    public int ShopHoursLeft(int index)
    {
        int at = ShopIndex(Planes[index]);
        return at < 0 ? 0 : JobHours(_shop[at], Planes[index]) - _shop[at].Worked;
    }

    /// <summary>Whether plane <paramref name="index"/> stands in the queue for a repair, not
    /// a refit alone.</summary>
    public bool QueuedForRepair(int index) => ShopIndex(Planes[index]) is var at and >= 0 && _shop[at].Repair;

    /// <summary>Whether <see cref="QueueRepair"/> takes plane <paramref name="index"/>: it needs repair
    /// and is not queued for one. Cash must cover <see cref="ShopQuote"/> while a plane can fly; a
    /// grounded gang queues on credit, each unpaid bill becoming debt.</summary>
    public bool CanQueueRepair(int index) => QueueRepairRefusal(index) == null;

    /// <summary>Why <see cref="QueueRepair"/> refuses plane <paramref name="index"/>, or null when it takes it.</summary>
    public string? QueueRepairRefusal(int index) =>
        _career.Finished ? Lines.Text("career.the_career_is_over")
        : QueuedForRepair(index) ? Lines.Text("career_refit.in_the_queue")
        : !Planes[index].NeedsRepair ? Lines.Text("career_refit.nothing_to_repair")
        : !_career.Ledger.CanAfford(ShopQuote(index).Cost) && _career.AnyPlaneCanFly ? Lines.Text("career.not_enough_cash")
        : null;

    /// <summary>Queues every plane <see cref="QueueRepair"/> takes, in the gang's order, and returns how many it queued.</summary>
    public int QueueAllRepairs() => Enumerable.Range(0, Planes.Count).Count(QueueRepair);

    /// <summary>
    /// Puts plane <paramref name="index"/> at the end of the queue, where it cannot fly, or adds the
    /// repair to its queued refit. Each day <see cref="WorkHoursPerDay"/> go down the queue in order,
    /// fix by fix (<see cref="PlaneInstance.Fixes"/>). A fix is charged as a bill when done, at
    /// <see cref="ShopQuote"/>'s price that day. The plane leaves the queue with its last fix.
    /// </summary>
    public bool QueueRepair(int index)
    {
        if (!CanQueueRepair(index))
        {
            return false;
        }

        var plane = Planes[index];
        int at = ShopIndex(plane);
        if (at >= 0)
        {
            _shop[at] = _shop[at] with { Repair = true, Worked = 0 };
            return true;
        }

        _shop.Add(new ShopJob(plane.Build.Name, 0));
        plane.InShop = true;
        return true;
    }

    /// <summary>The work hours a refit turning <paramref name="before"/> into <paramref name="after"/>
    /// takes. An engine or gun into an empty slot takes its fix's hours, one replacing another takes
    /// <see cref="MarketTunes.RefitSwapFactor"/> of them, and one taken off <see cref="MarketTunes.RefitRemoveShare"/>.
    /// Armour goes on at the mechanic's rate and comes off at the remove share. Each hardpoint added or
    /// taken off takes <see cref="MarketTunes.HardpointHours"/>. Paint takes none.</summary>
    public int RefitHours(PlaneInstance before, PlaneInstance after)
    {
        var (engine, guns, armour, left, right) = RefitParts(before, after);
        return engine + guns.Sum() + armour + left + right;
    }

    /// <summary><see cref="RefitHours"/> part by part, as the refit's work order lists them: the engine, each gun slot,
    /// the armour of every zone together, and each wing's hardpoints.</summary>
    public (int Engine, int[] Guns, int Armour, int LeftHardpoints, int RightHardpoints) RefitParts(PlaneInstance before, PlaneInstance after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        int Part(bool had, bool has, bool same, int fit) => (had, has) switch
        {
            (false, true) => fit,
            (true, false) => (int)Math.Ceiling(fit * Tunes.Market.RefitRemoveShare),
            (true, true) when !same => (int)Math.Ceiling(fit * Tunes.Market.RefitSwapFactor),
            _ => 0,
        };

        var (from, to) = (FittedEngine(before), FittedEngine(after));
        int engine = Part(from != null, to != null, from == to, Tunes.Market.EngineFixHours);
        var guns = new int[CustomPlaneDef.GunSlots];
        for (int slot = 0; slot < guns.Length; slot++)
        {
            var (was, now) = (MountedGun(before, slot), MountedGun(after, slot));
            guns[slot] = Part(!was.Gun.IsEmpty, !now.Gun.IsEmpty, was == now, Tunes.Market.GunFixHours);
        }

        var change = Enum.GetValues<ArmourZone>().Select(z => after.ZoneCapacity(z) - before.ZoneCapacity(z)).ToList();
        int armour = (int)Math.Ceiling(change.Where(d => d > 0).Sum() / (double)Tunes.Market.ArmourUnitsPerHour)
            + (int)Math.Ceiling(-change.Where(d => d < 0).Sum() * Tunes.Market.RefitRemoveShare / Tunes.Market.ArmourUnitsPerHour);
        return (engine, guns, armour, Math.Abs(after.Build.LeftHardpoints - before.Build.LeftHardpoints) * Tunes.Market.HardpointHours,
            Math.Abs(after.Build.RightHardpoints - before.Build.RightHardpoints) * Tunes.Market.HardpointHours);
    }

    /// <summary>Sets the work a refit of plane <paramref name="index"/> from <paramref name="before"/>, the
    /// plane as the refit found it, takes, and returns its <see cref="RefitHours"/>. They join the plane's
    /// job in the queue, or a new one at its end, and the plane is grounded until they are done.</summary>
    public int QueueRefit(int index, PlaneInstance before)
    {
        var plane = Planes[index];
        int hours = RefitHours(before, plane);
        AddRefit(plane, hours);
        return hours;
    }

    /// <summary>Renames plane <paramref name="index"/> to <paramref name="name"/> trimmed; its queued job and its last pilot
    /// pairing, both keyed by name, follow it. Refused, changing nothing, for a blank name, one past
    /// <see cref="CustomPlaneDef.MaxNameLength"/>, or one another plane, a found plane or the gas cells' job carries.</summary>
    public bool RenamePlane(int index, string name)
    {
        string to = (name ?? string.Empty).Trim();
        if (index < 0 || index >= Planes.Count || to.Length == 0 || to.Length > CustomPlaneDef.MaxNameLength || to == GasCellsJob
            || Planes.Concat(_career.Spoils.FoundPlanes).Any(p => p != Planes[index] && p.Build.Name == to))
        {
            return false;
        }

        string from = Planes[index].Build.Name;
        for (int i = 0; i < _shop.Count; i++)
        {
            _shop[i] = _shop[i].Plane == from ? _shop[i] with { Plane = to } : _shop[i];
        }

        if (_career.LastPairing.TryGetValue(from, out int pilot))
        {
            var pairing = _career.LastPairing.Where(p => p.Key != from).ToDictionary(p => p.Key, p => p.Value);
            pairing[to] = pilot;
            _career.LastPairing = pairing;
        }

        Planes[index].Build.Name = to;
        return true;
    }

    /// <summary>Moves plane <paramref name="index"/> one place up the queue; false when it is first or not queued.</summary>
    public bool MoveRepairUp(int index)
    {
        int at = _shop.FindIndex(j => j.Plane == Planes[index].Build.Name);
        if (at <= 0)
        {
            return false;
        }

        (_shop[at - 1], _shop[at]) = (_shop[at], _shop[at - 1]);
        return true;
    }

    /// <summary>Moves plane <paramref name="index"/>'s job to the front of the queue. Each job keeps its
    /// worked hours. False when it is first or not queued.</summary>
    public bool MoveRepairFirst(int index)
    {
        int at = ShopIndex(Planes[index]);
        if (at <= 0)
        {
            return false;
        }

        var job = _shop[at];
        _shop.RemoveAt(at);
        _shop.Insert(0, job);
        return true;
    }

    /// <summary>Takes plane <paramref name="index"/>'s repair out of the queue with the fixes done so far;
    /// the hours put into its current fix are lost. A queued refit stays in the queue. False when it
    /// was not queued for a repair.</summary>
    public bool UnqueueRepair(int index)
    {
        var plane = Planes[index];
        int at = ShopIndex(plane);
        if (at < 0 || !_shop[at].Repair)
        {
            return false;
        }

        if (_shop[at].Refit > 0)
        {
            _shop[at] = _shop[at] with { Repair = false, Worked = 0 };
            return true;
        }

        return Unqueue(plane);
    }

    /// <summary>Puts the wrecked gas cells at the end of the mechanic's queue as a <see cref="GasCellsJob"/>
    /// of the tunes' hours, billed at the in-house share when done. Refused with the cells sound, no
    /// fit mechanic, the job already queued, or the shipyard mending them.</summary>
    public bool QueueGasCells()
    {
        var zeppelin = _career.Zeppelin;
        if (!zeppelin.GasCellsWrecked || !_career.Hands.MechanicAboard || _shop.Any(j => j.Plane == GasCellsJob) || zeppelin.Work is { Repair: true })
        {
            return false;
        }

        // ponytail: a plane renamed to exactly GasCellsJob would share the job's key; give ShopJob a kind if that matters.
        _shop.Add(new ShopJob(GasCellsJob, 0, Tunes.GasCellsShopHours, Repair: false));
        return true;
    }

    /// <summary>What plane <paramref name="index"/>'s engine bay can take. Its own engine (null for
    /// none) comes first, then none when it has one, then each hold engine that fits its airframe.</summary>
    public IReadOnlyList<EngineStock?> EngineChoices(int index)
    {
        var plane = Planes[index];
        var fitted = FittedEngine(plane);
        var choices = new List<EngineStock?> { fitted };
        if (fitted != null)
        {
            choices.Add(null);
        }

        choices.AddRange(_career.Hold.Engines.Select(p => p.Key).Where(e => e.Fits(plane.Build.Airframe) && e != fitted).Select(e => (EngineStock?)e));
        return choices;
    }

    /// <summary>
    /// Fits <paramref name="engine"/> out of the hold to plane <paramref name="index"/>, or takes its
    /// engine off when null. The engine taken off goes to the hold as it was, damaged or whole, and the
    /// plane's engine damage becomes the fitted engine's. Refused, changing nothing, when the hold lacks
    /// the engine, it does not fit the airframe, or the plane would end up overweight.
    /// </summary>
    public bool FitEngine(int index, EngineStock? engine)
    {
        FitRefusal = null;
        var hold = _career.Hold;
        var plane = Planes[index];
        var fitted = FittedEngine(plane);
        if (engine == fitted || (engine is { } wanted && (!wanted.Fits(plane.Build.Airframe) || hold.EnginesOf(wanted) == 0))
            || !Refit(plane, b => b.Engine = engine?.Id ?? CustomPlaneDef.EngineNone, 0))
        {
            return false;
        }

        if (fitted is { } old)
        {
            hold.AddEngines(old, 1);
        }

        if (engine is { } fit)
        {
            hold.TakeEngines(fit, 1);
        }

        plane.DamagedParts = Mark(plane.DamagedParts, PlaneParts.Engine, engine?.Damaged == true);
        return true;
    }

    /// <summary>What gun slot <paramref name="slot"/> of plane <paramref name="index"/> can mount. Its
    /// own gun comes first, then an empty slot when it has one. Then come each calibre's single and
    /// twin, whole or damaged, the hold has the barrels for once the slot's own are back in it.</summary>
    public IReadOnlyList<(GunChoice Gun, bool Damaged)> GunChoices(int index, int slot)
    {
        var plane = Planes[index];
        var mounted = MountedGun(plane, slot);
        var choices = new List<(GunChoice Gun, bool Damaged)> { mounted };
        if (!mounted.Gun.IsEmpty)
        {
            choices.Add((default, false));
        }

        var stocks = _career.Hold.Guns.Select(p => p.Key).ToHashSet();
        if (mounted.Gun.Calibre is { } calibre)
        {
            stocks.Add(new GunStock(calibre, mounted.Damaged));
        }

        foreach (var stock in stocks.OrderBy(s => s.Calibre).ThenBy(s => s.Damaged))
        {
            foreach (bool twin in new[] { false, true })
            {
                var pick = (new GunChoice(stock.Calibre, twin), stock.Damaged);
                if (pick != mounted && BarrelsFor(plane, slot, stock) >= (twin ? 2 : 1))
                {
                    choices.Add(pick);
                }
            }
        }

        return choices;
    }

    /// <summary>Mounts <paramref name="gun"/> in slot <paramref name="slot"/> of plane <paramref name="index"/>
    /// out of the hold's <paramref name="damaged"/> or whole barrels, a twin taking two. Empty takes the
    /// gun off, and a gun taken off goes to the hold as it was. Refused, changing nothing, when the hold lacks the
    /// barrels or the plane would end up overweight. A turret slot charges nothing: the turret
    /// column's extra prices the mount, which comes with the airframe.</summary>
    public bool FitGun(int index, int slot, GunChoice gun, bool damaged)
    {
        FitRefusal = null;
        if (slot < 0 || slot >= CustomPlaneDef.GunSlots)
        {
            return false;
        }

        var plane = Planes[index];
        var mounted = MountedGun(plane, slot);
        damaged &= !gun.IsEmpty;
        var stock = new GunStock(gun.Calibre ?? 0, damaged);
        if ((gun, damaged) == mounted || (!gun.IsEmpty && BarrelsFor(plane, slot, stock) < Barrels(gun))
            || !Refit(plane, b => b.Guns[slot] = gun, 0))
        {
            return false;
        }

        _career.Hold.AddGun(mounted.Gun, mounted.Damaged);
        if (!gun.IsEmpty)
        {
            _career.Hold.TakeGuns(stock, Barrels(gun));
        }

        plane.DamagedParts = Mark(plane.DamagedParts, PlaneInstance.GunPart(slot), damaged);
        return true;
    }

    /// <summary>Whether plane <paramref name="index"/> has a gun or an engine for <see cref="Strip"/> to take off.</summary>
    public bool CanStrip(int index) => FittedEngine(Planes[index]) != null || Planes[index].Build.Guns.Any(g => !g.IsEmpty);

    /// <summary>Takes every gun and the engine off plane <paramref name="index"/>, each into the hold as it was through
    /// <see cref="FitGun"/> and <see cref="FitEngine"/>, and queues the work as <see cref="QueueRefit"/> does. Armour and
    /// hardpoints stay. False, changing nothing, with nothing to take off.</summary>
    public bool Strip(int index)
    {
        if (!CanStrip(index))
        {
            return false;
        }

        var plane = Planes[index];
        var before = new PlaneInstance(CustomPlaneStore.Copy(plane.Build)) { DamagedParts = plane.DamagedParts };
        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            if (!plane.Build.Guns[slot].IsEmpty)
            {
                FitGun(index, slot, default, false);
            }
        }

        if (FittedEngine(plane) != null)
        {
            FitEngine(index, null);
        }

        QueueRefit(index, before);
        return true;
    }

    /// <summary>Sets plane <paramref name="index"/>'s <paramref name="zone"/> to <paramref name="presses"/>,
    /// the two wings together as the ARMOR tab sets them. A press added is bought at the catalogue
    /// price; one taken off refunds nothing. Refused, changing nothing, when cash cannot cover it or
    /// the plane would end up overweight. Presses never come off below the zone's damaged units.</summary>
    public bool FitArmour(int index, ArmourZone zone, int presses)
    {
        FitRefusal = null;
        var plane = Planes[index];
        presses = Math.Clamp(presses, 0, CustomPlaneDef.MaxArmourUnits);
        var zones = zone is ArmourZone.LeftWing or ArmourZone.RightWing ? new[] { ArmourZone.LeftWing, ArmourZone.RightWing } : new[] { zone };
        int added = zones.Sum(z => Math.Max(0, presses - Presses(plane, z)));
        if (!zones.Any(z => Presses(plane, z) != presses))
        {
            return false;
        }

        if (!zones.All(z => presses * HangarEconomy.ArmourUnitsPerStep >= plane.ZoneDamage(z)))
        {
            FitRefusal = Lines.Text("career_refit.the_armour_taken_off");
            return false;
        }

        return Refit(plane, b => Array.ForEach(zones, z => SetPresses(b, z, presses)), _career.Market.BuyPrice(added * HangarEconomy.ArmourStepCost));
    }

    /// <summary>Sets plane <paramref name="index"/>'s hardpoints on <paramref name="wing"/> (0 left,
    /// 1 right) to <paramref name="count"/>, bought and refused as <see cref="FitArmour"/> buys and refuses.</summary>
    public bool FitHardpoints(int index, int wing, int count)
    {
        FitRefusal = null;
        var plane = Planes[index];
        count = Math.Clamp(count, 0, CustomPlaneDef.MaxHardpointsPerWing);
        int had = wing == 0 ? plane.Build.LeftHardpoints : plane.Build.RightHardpoints;
        return count != had && Refit(
            plane,
            b =>
            {
                if (wing == 0)
                {
                    b.LeftHardpoints = count;
                }
                else
                {
                    b.RightHardpoints = count;
                }
            },
            _career.Market.BuyPrice(Math.Max(0, count - had) * HangarEconomy.HardpointCost));
    }

    /// <summary>Copies plane <paramref name="index"/>'s paint scheme (pattern or paint job, colours and shades) onto
    /// every other plane of the gang (wingmen-market decision 13). Decals stay each plane's own; a plane whose airframe
    /// cannot wear the pattern keeps its own and takes the colours. No gang livery is kept, so a plane
    /// that joins later arrives in its own paint. Every plane, the source too, leaves its shipped skins
    /// for that paint. False when the gang has no other plane.</summary>
    public bool PaintGang(int index)
    {
        var from = Planes[index].Build;
        var others = Planes.Select(p => p.Build).Where(b => !ReferenceEquals(b, from)).ToList();
        if (others.Count == 0)
        {
            return false;
        }

        foreach (var plane in Planes)
        {
            plane.ShippedSkins = false;
        }

        string? job = PaintJobs.Current.Covering(from.PaintJob, from.FlownNode(ModPlanes.Current));
        foreach (var to in others)
        {
            if (job != null ? PaintJobs.Current.Covering(job, to.FlownNode(ModPlanes.Current)) != null
                : HangarPaintTables.Default.Available(from.PaintPattern, to.Airframe))
            {
                (to.PaintPattern, to.PaintJob) = (from.PaintPattern, job);
            }

            from.PaintColours.CopyTo(to.PaintColours, 0);
            from.PaintShades.CopyTo(to.PaintShades, 0);
        }

        return true;
    }

    /// <summary>The queue in working order, each job with its hours left and its done day. The day counts the jobs
    /// ahead at the moored rate (<see cref="ShopHoursPerDay"/>), and there is none with nobody working. A job is done
    /// the day after at the soonest, since a day's work comes with the day. The one source of a job's done day: the
    /// hangar's tickets, the Timeline and <see cref="NextDone"/> read it.</summary>
    public IReadOnlyList<WorkOrder> WorkOrders()
    {
        int rate = ShopHoursPerDay, ahead = 0;
        var orders = new List<WorkOrder>(_shop.Count);
        foreach (var job in _shop)
        {
            int left = Math.Max(0, JobHours(job, Planes.FirstOrDefault(p => p.Build.Name == job.Plane)) - job.Worked);
            ahead += left;
            orders.Add(new WorkOrder(job, left, rate > 0 ? _career.Day + Math.Max(1, (ahead + rate - 1) / rate) : null));
        }

        return orders;
    }

    /// <summary>Restores a saved repair queue; the store's seam. A job whose plane has left the gang
    /// is dropped.</summary>
    internal void RestoreShop(IEnumerable<ShopJob> jobs)
    {
        foreach (var job in jobs)
        {
            if (Planes.FirstOrDefault(p => p.Build.Name == job.Plane) is { InShop: false } plane)
            {
                _shop.Add(job);
                plane.InShop = true;
            }
            else if (job.Plane == GasCellsJob && _career.Zeppelin.GasCellsWrecked && !_shop.Contains(job))
            {
                _shop.Add(job);
            }
        }
    }

    /// <summary>Queues a version 3 save's yard days of plane <paramref name="index"/> as refit hours at
    /// <see cref="MarketTunes.YardHoursPerDay"/>, which the yard then worked; the store's seam.</summary>
    internal void RestoreYardDays(int index, int days) => AddRefit(Planes[index], days * Tunes.Market.YardHoursPerDay);

    /// <summary>Takes the gas cells' job out of the queue: the shipyard's repair's seam, and the last mechanic's leaving.</summary>
    internal void DropGasCellsJob() => _shop.RemoveAll(j => j.Plane == GasCellsJob);

    /// <summary>The front job's <see cref="CareerEventKind.ShopDone"/> at the moored rate, or null with the queue
    /// empty or nobody working it; the hub's <see cref="CareerState.NextEvent"/> reads it.</summary>
    internal CareerEvent? NextDone() => WorkOrders() is [{ DoneDay: { } day } front, ..]
        ? new CareerEvent(CareerEventKind.ShopDone, day - _career.Day, front.Job.Plane)
        : null;

    /// <summary>Takes the plane's job out of the queue: a sale's, a plane leaving the gang, or a dropped
    /// repair with no refit queued.</summary>
    internal bool Unqueue(PlaneInstance plane)
    {
        plane.InShop = false;
        int at = ShopIndex(plane);
        if (at < 0)
        {
            return false;
        }

        _shop.RemoveAt(at);
        return true;
    }

    /// <summary>One day's <paramref name="hours"/> down the queue, the day loop's step. The front plane's fixes are
    /// done in order, each charged as a bill, then its refit; an unfinished one keeps its hours. A plane with nothing
    /// left leaves, and the gas cells' job done mends the cells.</summary>
    internal void Work(int hours)
    {
        while (_shop.Count > 0)
        {
            var job = _shop[0];
            var plane = Planes.FirstOrDefault(p => p.Build.Name == job.Plane);
            var fixes = JobFixes(job, plane);
            if (fixes.Count == 0 && (job.Refit == 0 || (plane == null && job.Plane != GasCellsJob)))
            {
                _shop.RemoveAt(0);
                if (plane != null)
                {
                    plane.InShop = false;
                }
                else if (job.Plane == GasCellsJob && job.Refit == 0)
                {
                    _career.Zeppelin.GasCellsWrecked = false;
                    _career.Ledger.Charge(_career.Day, LedgerCategory.Repair, (int)Math.Round(Tunes.GasCellsRepairCost * Tunes.InHouseRepairShare, MidpointRounding.AwayFromZero), GasCellsJob);
                }

                continue;
            }

            int need = (fixes.Count > 0 ? fixes[0].Hours : job.Refit) - job.Worked;
            if (hours < need)
            {
                _shop[0] = job with { Worked = job.Worked + hours };
                return;
            }

            hours -= need;
            if (fixes.Count == 0)
            {
                _shop[0] = job with { Worked = 0, Refit = 0 };
                continue;
            }

            var fix = fixes[0];
            _shop[0] = job with { Worked = 0 };
            plane!.Mend(fix);
            _career.Ledger.Charge(_career.Day, LedgerCategory.Repair, RepairPrice(plane, fix.Cost, _career.Hands.MechanicAboard), plane.Build.Name);
        }
    }

    private static EngineStock? FittedEngine(PlaneInstance plane) =>
        plane.Build.Engine == CustomPlaneDef.EngineNone
            ? null
            : EngineStock.Of(plane.Build.Airframe, plane.Build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine));

    private static (GunChoice Gun, bool Damaged) MountedGun(PlaneInstance plane, int slot)
    {
        var gun = plane.Build.Guns[slot];
        return (gun, !gun.IsEmpty && plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot)));
    }

    private static int Barrels(GunChoice gun) => gun.IsEmpty ? 0 : gun.Twin ? 2 : 1;

    private static PlaneParts Mark(PlaneParts parts, PlaneParts part, bool damaged) => damaged ? parts | part : parts & ~part;

    private static int Presses(PlaneInstance plane, ArmourZone zone) => plane.ZoneCapacity(zone) / HangarEconomy.ArmourUnitsPerStep;

    private static void SetPresses(CustomPlaneDef build, ArmourZone zone, int presses)
    {
        switch (zone)
        {
            case ArmourZone.Nose: build.ArmourNose = presses; break;
            case ArmourZone.Tail: build.ArmourTail = presses; break;
            case ArmourZone.LeftWing: build.ArmourLeftWing = presses; break;
            default: build.ArmourRightWing = presses; break;
        }
    }

    // Barrels of stock slot could mount: the hold's, plus its own when it already mounts that stock.
    private int BarrelsFor(PlaneInstance plane, int slot, GunStock stock)
    {
        var (gun, damaged) = MountedGun(plane, slot);
        return _career.Hold.GunsOf(stock) + (gun.Calibre == stock.Calibre && damaged == stock.Damaged ? Barrels(gun) : 0);
    }

    // A hangar change tried on a copy of the build first. It is refused when it would leave the plane
    // over capacity and heavier than now (the hangar's purchase gate), or when cash cannot cover it.
    // Otherwise it is paid and made. Career planes are stock airframes, so no mod is priced.
    private bool Refit(PlaneInstance plane, Action<CustomPlaneDef> change, int cost)
    {
        var after = CustomPlaneStore.Copy(plane.Build);
        change(after);
        FitRefusal = Overweight(after, HangarEconomy.Price(plane.Build, null).Total.Weight)
            ? Lines.Text("career_refit.the_plane_would_be")
            : cost > 0 && !_career.Pay(LedgerCategory.Fitting, cost, plane.Build.Name) ? Lines.Text("career.not_enough_cash")
            : null;
        if (FitRefusal != null)
        {
            return false;
        }

        change(plane.Build);
        return true;
    }

    // A repair the yard prices at yardCost, in-house at the tunes' share, times the economy's cost scale. A plane whose
    // last pilot is still aboard and Careful pays less again.
    private int RepairPrice(PlaneInstance plane, int yardCost, bool inHouse)
    {
        bool careful = _career.LastPairing.TryGetValue(plane.Build.Name, out int id) && _career.Hands.Crew.FirstOrDefault(c => c.Id == id) is { } pilot
            && pilot.Traits.HasFlag(PilotTraits.Careful);
        double share = (inHouse ? Tunes.InHouseRepairShare : 1.0) * (careful ? Tunes.CarefulRepairShare : 1.0) * Tunes.CostScale;
        return (int)Math.Round(yardCost * share, MidpointRounding.AwayFromZero);
    }

    // Adds refit hours to the plane's job, or queues a new refit-only job at the end.
    private void AddRefit(PlaneInstance plane, int hours)
    {
        if (hours <= 0)
        {
            return;
        }

        int at = ShopIndex(plane);
        if (at >= 0)
        {
            _shop[at] = _shop[at] with { Refit = _shop[at].Refit + hours };
            return;
        }

        _shop.Add(new ShopJob(plane.Build.Name, 0, hours, Repair: false));
        plane.InShop = true;
    }

    private int ShopIndex(PlaneInstance plane) => _shop.FindIndex(j => j.Plane == plane.Build.Name);

    // The fixes a job works: the plane's repair when it was queued for one, else none.
    private IReadOnlyList<RepairFix> JobFixes(ShopJob job, PlaneInstance? plane) =>
        job.Repair && plane != null ? plane.Fixes(Tunes) : Array.Empty<RepairFix>();

    private int JobHours(ShopJob job, PlaneInstance? plane) => JobFixes(job, plane).Sum(f => f.Hours) + job.Refit;
}
