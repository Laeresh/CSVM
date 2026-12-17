using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Campaign;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Session.Career;

/// <summary>One gun group's load: the hold's line it draws from and the rounds of its full load.</summary>
public readonly record struct GunLoad(AmmoLine Line, int Rounds);

/// <summary>One pylon's rack: the rocket id and the rockets of its full rack.</summary>
public readonly record struct RocketLoad(string Weapon, int Rockets);

/// <summary>One seat as the flight check picked it. It names the gang plane and an ammunition kind per gun group.
/// It names a rocket id per pylon cell, null for none; cells 0 to 3 are the left wing. <c>Pilot</c> is
/// the crew id flying a wingman seat; seat 0 always seats the captain and does not read it.</summary>
public sealed record SeatPick(int Plane, IReadOnlyList<AmmoKind> Guns, IReadOnlyList<string?> Pylons, int? Pilot = null)
{
    /// <summary>A seat on <paramref name="plane"/> with slug in every group and no rockets.</summary>
    public static SeatPick Slug(int plane) =>
        new(plane, new AmmoKind[CustomPlaneDef.GunSlots], new string?[CustomPlaneDef.MaxHardpointsPerWing * 2]);
}

/// <summary>One seat's confirmed loads: the gang plane, a load per gun group and a rack per pylon
/// cell. A group with no gun and a cell with no rocket hold null. <c>Pilot</c> is its flier as the
/// flight reads them, the captain on seat 0. <c>Loan</c> is the build a loaned seat flies (B14), its <c>Plane</c> then
/// <see cref="SortieOrder.LoanPlane"/>, which names no gang plane; null for a gang plane.</summary>
public sealed record SeatOrder(int Plane, IReadOnlyList<GunLoad?> Guns, IReadOnlyList<RocketLoad?> Pylons, CareerPilotSpec Pilot, CustomPlaneDef? Loan = null)
{
    /// <summary>The loads as the fit a launch seat carries: each gun group's ammunition word and
    /// each wing cell's rocket. A cell with no rack is an explicit empty mount, not the stock fit.</summary>
    public LoadoutChoice Fit()
    {
        var fit = new LoadoutChoice();
        for (int g = 0; g < Guns.Count; g++)
        {
            if (Guns[g] is { } gun)
            {
                fit.SetGunAmmo(g + 1, CampaignLoadout.AmmoNames[(int)gun.Line.Kind]);
            }
        }

        for (int c = 0; c < Pylons.Count; c++)
        {
            fit.SetWingCell(c, Pylons[c]?.Weapon ?? LoadoutChoice.None);
        }

        return fit;
    }
}

/// <summary>
/// What the career's last FLY hands the launch: the contract (a Legends mission's none) and each seat's gang plane and
/// loads, seat 0 the captain's. It is engine-free plain data that a later step turns into the
/// session's spec. Only <see cref="Create"/> builds one, so every order flies fit planes (career-loop decision
/// 19) and fit pilots (wingmen-market decision 27). Slug is unlimited and never in the hold (career-loop decision 42). A specialist round or rocket loads only as a full
/// load the hold covers (career-loop decision 36), an uncovered rocket leaving its pylon empty. Making an order draws nothing from the hold; the debrief takes what was fired.
/// </summary>
public sealed record SortieOrder(Contract? Contract, IReadOnlyList<SeatOrder> Seats)
{
    /// <summary>The captain plus the most wingmen a sortie flies.</summary>
    public const int MaxSeats = 1 + MissionGenerator.MaxWingmen;

    /// <summary>The wingmen the order flies, every seat after the captain's.</summary>
    public int Wingmen => Seats.Count - 1;

    /// <summary>The captain's spares for a relaunch (zeppelin-travel decision 15), each fit plane not seated. Each flies
    /// slug and its kept racks the hold still covers after the seats.</summary>
    public IReadOnlyList<SeatOrder> Spares { get; init; } = Array.Empty<SeatOrder>();

    /// <summary>A Legends act's co-op guests in their spares or loaners, in join order. They draw on the hold after the
    /// gang's seats. A guest is no crew member, so <c>Pilot</c> means nothing on one.</summary>
    public IReadOnlyList<SeatOrder> Guests { get; init; } = Array.Empty<SeatOrder>();

    /// <summary>Every seat that flies: the gang's, then the guests'.</summary>
    public IEnumerable<SeatOrder> Flown => Seats.Concat(Guests);

    /// <summary>The weapon id a gun of calibre id <paramref name="calibre"/> fires with
    /// <paramref name="kind"/>: each calibre's four kinds are consecutive ids from <c>wep_30</c>.</summary>
    public static string GunWeapon(int calibre, AmmoKind kind) =>
        string.Create(CultureInfo.InvariantCulture, $"wep_{((calibre + 3) * 10) + (int)kind}");

    /// <summary>A gun group's full load in <paramref name="kind"/>: its weapon's cluster size, half
    /// of it on a single mount. That is the count <c>Loadout.Bind</c> gives the group in flight.</summary>
    public static int FullLoad(GunChoice gun, AmmoKind kind, Func<string, int> cluster)
    {
        ArgumentNullException.ThrowIfNull(cluster);
        if (gun.Calibre is not { } calibre)
        {
            return 0;
        }

        int full = cluster(GunWeapon(calibre, kind));
        return gun.Twin ? full : (int)(full * 0.5f);
    }

    /// <summary>Whether pylon cell <paramref name="cell"/> (0 to 3 left, 4 to 7 right) exists on
    /// <paramref name="build"/>.</summary>
    public static bool HasPylon(CustomPlaneDef build, int cell)
    {
        ArgumentNullException.ThrowIfNull(build);
        return cell < CustomPlaneDef.MaxHardpointsPerWing
            ? cell >= 0 && cell < build.LeftHardpoints
            : cell - CustomPlaneDef.MaxHardpointsPerWing < build.RightHardpoints;
    }

    /// <summary>The order for <paramref name="career"/>'s active contract over <paramref name="seats"/>, or null with <paramref name="refusal"/> saying
    /// why. Seats draw on one hold in seat order, so two seats cannot both claim the same stock. A weapon id's cluster size comes from
    /// <paramref name="cluster"/>, 0 for an unknown id. With <paramref name="legends"/> it is the running act's next mission instead (phase 6 C22):
    /// no contract and no spares, since an act has no relaunch. <paramref name="loans"/> (<see cref="Loans"/>, B14) binds the seat count,
    /// a loan seat flying its build, not its pick's plane; without, an order seats 1 to <see cref="MaxSeats"/>. An act's
    /// <paramref name="guests"/> become <see cref="Guests"/>, each with the loaner it flies or null for a gang plane.</summary>
    public static SortieOrder? Create(CareerState career, IReadOnlyList<SeatPick> seats, Func<string, int> cluster, out string? refusal, bool legends = false,
        IReadOnlyList<CustomPlaneDef?>? loans = null, IReadOnlyList<(SeatPick Pick, CustomPlaneDef? Loaner)>? guests = null)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(seats);
        ArgumentNullException.ThrowIfNull(cluster);
        refusal = legends && career.Legends.Running?.NextMission == null ? Lines.Text("career_sortie.no_act_running") : Refusal(career, seats, legends, loans);
        if (refusal != null)
        {
            return null;
        }

        var rounds = new Dictionary<AmmoLine, int>();
        var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
        var orders = new List<SeatOrder>(seats.Count);
        string? uncovered = null;
        foreach (var seat in seats)
        {
            if (Load(seat, orders.Count == 0 ? career.Hands.Captain : career.Hands.Crew.First(c => c.Id == seat.Pilot), loans?[orders.Count]) is not { } loaded)
            {
                refusal = uncovered;
                return null;
            }

            orders.Add(loaded);
        }

        if (legends)
        {
            var flying = new List<SeatOrder>();
            foreach (var (pick, loaner) in guests ?? Array.Empty<(SeatPick, CustomPlaneDef?)>())
            {
                if (Load(pick, career.Hands.Captain, loaner) is not { } loaded)
                {
                    refusal = uncovered;
                    return null;
                }

                flying.Add(loaded with { Plane = pick.Plane });
            }

            return new SortieOrder(null, orders) { Guests = flying };
        }

        // zeppelin-travel decision 15: each fit plane left aboard is the captain's spare. It flies slug and its kept
        // racks, drawing on what the flown seats left in the hold.
        var flown = orders.Select(s => s.Plane).Concat(career.Jobs.EventRebels.Select(r => r.Plane)).ToHashSet();
        var spares = career.Planes.Select((plane, i) => (plane, i))
            .Where(p => !flown.Contains(p.i) && Offered(p.plane))
            .Select(p => Load(SeatPick.Slug(p.i) with { Pylons = p.plane.Rockets.ToArray() }, career.Hands.Captain)!)
            .ToList();
        return new SortieOrder(career.Jobs.ActiveContract!, orders) { Spares = spares };

        // One seat's loads drawn on the hold in seat order, or null with `uncovered` saying why.
        SeatOrder? Load(SeatPick seat, CrewMember flier, CustomPlaneDef? loan = null)
        {
            var build = loan ?? career.Planes[seat.Plane].Build;
            var guns = new GunLoad?[CustomPlaneDef.GunSlots];
            for (int g = 0; g < guns.Length; g++)
            {
                if (build.Guns[g].Calibre is not { } calibre)
                {
                    continue;
                }

                var kind = g < seat.Guns.Count ? seat.Guns[g] : AmmoKind.Slug;
                var line = new AmmoLine(calibre, kind);
                int full = FullLoad(build.Guns[g], kind, cluster);
                if (kind != AmmoKind.Slug && !Claim(rounds, line, full, career.Hold.RoundsOf(line)))
                {
                    uncovered = Lines.Format("career_sortie.the_hold_lacks_a", kind, seat.Plane, g + 1);
                    return null;
                }

                guns[g] = new GunLoad(line, full);
            }

            var pylons = new RocketLoad?[CustomPlaneDef.MaxHardpointsPerWing * 2];
            for (int c = 0; c < seat.Pylons.Count && c < pylons.Length; c++)
            {
                if (seat.Pylons[c] is not { } weapon)
                {
                    continue;
                }

                // A rack the hold cannot fill flies empty, the plane keeping its choice for the next sortie.
                int rack = cluster(weapon);
                if (HasPylon(build, c) && Claim(rockets, weapon, rack, career.Hold.RocketsOf(weapon)))
                {
                    pylons[c] = new RocketLoad(weapon, rack);
                }
            }

            return new SeatOrder(loan == null ? seat.Plane : LoanPlane(orders.Count), guns, pylons, PilotOf(flier, career.Tunes), loan);
        }
    }

    /// <summary>The plane index a loan in seat <paramref name="seat"/> carries into the launch spec and its <see cref="PlaneReport"/>.
    /// It is negative and one a seat, so it names no gang plane and the result settles none.</summary>
    public static int LoanPlane(int seat) => -1 - seat;

    /// <summary>The seat a loan's plane index <paramref name="plane"/> (<see cref="LoanPlane"/>) names.</summary>
    public static int LoanSeat(int plane) => -1 - plane;

    /// <summary>The seats <paramref name="scenario"/> flies (B14), seat 0 the captain's: a loaned build where it fixes the plane,
    /// null where the gang picks one. Its count is the order's seat count. Null when a fixed plane names neither a stock plane nor
    /// an installed plane mod. Only an authored scenario binds seats: a preset's contract passes no loans to <see cref="Create"/>.</summary>
    public static IReadOnlyList<CustomPlaneDef?>? Loans(Scenario scenario, StockLoadouts? stock)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var planes = scenario.WingmanSeats.Prepend(scenario.CaptainPlane).ToList();
        var loans = planes.Select(p => p == null ? null : Loan(p, stock)).ToList();
        return planes.Where((p, i) => p != null && loans[i] == null).Any() ? null : loans;
    }

    /// <summary>The seats <paramref name="contract"/>'s scenario flies (<see cref="UniqueContracts.ScenarioOf(Contract)"/>), else null:
    /// a preset's or a generated contract seats the gang's planes as before.</summary>
    public static IReadOnlyList<CustomPlaneDef?>? Loans(Contract contract, StockLoadouts? stock) =>
        UniqueContracts.ScenarioOf(contract) is { } scenario ? Loans(scenario, stock) : null;

    /// <summary>A loaned <paramref name="plane"/>, by its Instant Action name or a plane mod's id: the airframe's stock build
    /// (<see cref="CareerState.Starter"/>) under that name, unworn. Null for a name that is neither.</summary>
    public static CustomPlaneDef? Loan(string plane, StockLoadouts? stock)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var mod = Mech3.InstantAction.Airframes.Any(a => a.Name == plane) ? null : ModPlanes.Current.Find(plane);
        string? node = mod?.KindOf ?? Mech3.InstantAction.Airframes.FirstOrDefault(a => a.Name == plane).Node;
        if (node == null || StockAirframes.IdOf(node) is not { } airframe)
        {
            return null;
        }

        var build = CareerState.Starter(airframe, 0, stock?.ForModel(node));
        build.Name = plane;
        build.ModAirframe = mod?.Id;
        return build;
    }

    /// <summary>Whether <paramref name="plane"/> may fly a seat. The one place the flight check, its
    /// default seats and the order decide which planes are offered.</summary>
    public static bool Offered(PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        return plane.CanFly;
    }

    /// <summary><paramref name="member"/> as the plain values a seat carries into the flight. Low morale
    /// flies every skill <see cref="Articles.SkillPenalty"/> lower, never below 0, by <paramref name="tunes"/> or the defaults.</summary>
    public static CareerPilotSpec PilotOf(CrewMember member, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(member);
        int low = Articles.SkillPenalty(member, tunes ?? CareerTunes.Default);
        return new CareerPilotSpec(member.Id, Enum.GetValues<PilotSkill>().Select(s => Math.Max(0, member[s] - low)).ToArray(), (int)member.Traits, member.Name,
            member.Hidden);
    }

    /// <summary>The fit planes the flight check seats, at most <paramref name="seats"/>. The last sortie's
    /// captain's plane takes seat 0 and its wingmen's planes follow in their seat order. Every other fit
    /// plane follows in gang order, so a seat stays as it was flown while its plane can fly.</summary>
    public static IReadOnlyList<int> DefaultPlanes(CareerState career, int seats)
    {
        ArgumentNullException.ThrowIfNull(career);
        var last = career.LastPairing.Keys.ToList();
        int captain = career.Hands.Captain.Id;
        var rebels = career.Jobs.EventRebels.Select(r => r.Plane).ToList();
        return career.Planes.Select((plane, index) => (plane, index)).Where(p => Offered(p.plane) && !rebels.Contains(p.index))
            .OrderBy(p => !career.LastPairing.TryGetValue(p.plane.Build.Name, out int id) ? 2 : id == captain ? 0 : 1)
            .ThenBy(p => last.IndexOf(p.plane.Build.Name) is var at and >= 0 ? at : int.MaxValue)
            .Take(seats).Select(p => p.index).ToList();
    }

    /// <summary>The default flier of each wingman plane in <paramref name="planes"/> (wingmen-market decision 27).
    /// A plane keeps the pilot who last flew it while they are fit. The rest take the remaining fit
    /// pilots, best skill sum first; a plane left over gets null and stays home.</summary>
    public static IReadOnlyList<int?> DefaultPilots(CareerState career, IReadOnlyList<int> planes)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(planes);
        var rebels = career.Jobs.EventRebels;
        var free = career.Hands.Crew.Where(c => c.IsPilot && c.IsFit && rebels.All(r => r.Member != c)).ToList();
        var seated = new int?[planes.Count];
        for (int i = 0; i < planes.Count; i++)
        {
            if (career.LastPairing.TryGetValue(career.Planes[planes[i]].Build.Name, out int id) && free.Find(c => c.Id == id) is { } paired)
            {
                seated[i] = id;
                free.Remove(paired);
            }
        }

        using var best = free.OrderByDescending(c => Enum.GetValues<PilotSkill>().Sum(s => c[s])).GetEnumerator();
        for (int i = 0; i < seated.Length; i++)
        {
            if (seated[i] == null && best.MoveNext())
            {
                seated[i] = best.Current.Id;
            }
        }

        return seated;
    }

    // The checks that need no stock: a contract and a fit captain, one to four seats of distinct fit planes, and distinct
    // fit wingman pilots. A Legends mission needs no contract. A loan seat's plane is not the gang's, so only its pilot is checked.
    private static string? Refusal(CareerState career, IReadOnlyList<SeatPick> all, bool legends, IReadOnlyList<CustomPlaneDef?>? loans)
    {
        if (!legends && career.Jobs.ActiveContract == null)
        {
            return Lines.Text("career.no_contract_taken");
        }

        if (career.Hands.CaptainDaysToFit > 0 && (legends || !career.Jobs.CaptainMayFly))
        {
            return career.Hands.CaptainDaysToFit == 1 ? Lines.Text("career_sortie.the_captain_is_hurt_fit") : Lines.Format("career_sortie.the_captain_is_hurt_fit_in", career.Hands.CaptainDaysToFit);
        }

        if (all.Count is 0 or > MaxSeats)
        {
            return Lines.Format("career_sortie.a_sortie_flies_1", MaxSeats);
        }

        if (loans != null && all.Count != loans.Count)
        {
            return loans.Count == 1 ? Lines.Text("career_sortie.this_sortie_flies_1") : Lines.Format("career_sortie.this_sortie_flies_seats", loans.Count);
        }

        var seats = all.Where((_, i) => loans?[i] == null).ToList();

        if (seats.Any(s => s.Plane < 0 || s.Plane >= career.Planes.Count))
        {
            return Lines.Text("career_sortie.a_seat_names_no");
        }

        if (seats.Select(s => s.Plane).Distinct().Count() != seats.Count)
        {
            return Lines.Text("career_sortie.two_seats_name_one");
        }

        if (seats.FirstOrDefault(s => !Offered(career.Planes[s.Plane])) is { } grounded)
        {
            return Lines.Format("career_sortie.is_grounded", career.Planes[grounded.Plane].Build.Name);
        }

        // B16: a duel's opponent and a mutiny's deserters fly their planes against the gang.
        var rebels = career.Jobs.EventRebels;
        if (seats.FirstOrDefault(s => rebels.Any(r => r.Plane == s.Plane)) is { } taken)
        {
            return Lines.Format("career_sortie.flies_against_the_gang", career.Planes[taken.Plane].Build.Name);
        }

        var pilots = all.Skip(1).Select(s => s.Pilot).ToList();
        if (pilots.Any(p => p == null))
        {
            return Lines.Text("career_sortie.a_wingman_seat_has");
        }

        if (pilots.Distinct().Count() != pilots.Count)
        {
            return Lines.Text("career_sortie.two_seats_name_one_pilot");
        }

        foreach (int? id in pilots)
        {
            var member = career.Hands.Crew.FirstOrDefault(c => c.Id == id);
            if (member is not { IsPilot: true, IsFit: true })
            {
                return member == null ? Lines.Text("career_sortie.a_seat_names_no_one") : Lines.Format("career_sortie.cannot_fly", member.Name);
            }

            if (rebels.Any(r => r.Member == member))
            {
                return Lines.Format("career_sortie.flies_against_the_gang", member.Name);
            }
        }

        return null;
    }

    // Takes a full load from what the hold has left of one line, or nothing (career-loop decision 36). A load
    // of 0 means the weapon is unknown, so its cover cannot be judged.
    private static bool Claim<TKey>(Dictionary<TKey, int> claimed, TKey key, int full, int held)
        where TKey : notnull
    {
        int taken = claimed.GetValueOrDefault(key);
        if (full <= 0 || held - taken < full)
        {
            return false;
        }

        claimed[key] = taken + full;
        return true;
    }
}
