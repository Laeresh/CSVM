using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's sortie state behind the logbook's sortie screens. FLY opens the briefing over a
/// <see cref="CareerSortieDraft"/> with the ammo board's content over it, which the armourer's chit edits; LAUNCH
/// leaves with the sortie's order. A flown sortie's debrief comes back here, and leaving it lands on the salvage sheet
/// or the Chart.
/// </summary>
internal sealed class CareerSortieHost
{
    private readonly OriginalLogbookScreen _router;
    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly CampaignLayout _layout;
    private readonly Func<IReadOnlyList<int>> _captainPads;
    private readonly Func<NetPlayFeature?> _net;

    // The sortie seat each co-op guest the host placed flies, by network seat; an unplaced guest takes the next free one.
    private readonly Dictionary<int, int> _pinned = new();

    // The sortie FLY opened and the ammo board's content over it, null outside it.
    private CareerSortieDraft? _sortie;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    /// <summary>The sortie state of <paramref name="router"/>'s over <paramref name="career"/>, its pages laid out by
    /// <paramref name="layout"/>. A sortie's captain flies on <paramref name="captainPads"/>; <paramref name="net"/> is the co-op door.</summary>
    public CareerSortieHost(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host, CampaignLayout layout, Func<IReadOnlyList<int>> captainPads,
        Func<NetPlayFeature?> net)
    {
        _router = router ?? throw new ArgumentNullException(nameof(router));
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _captainPads = captainPads ?? throw new ArgumentNullException(nameof(captainPads));
        _net = net ?? throw new ArgumentNullException(nameof(net));
    }

    /// <summary>The sortie being readied, null before FLY.</summary>
    public CareerSortieDraft? Sortie => _sortie;

    /// <summary>The ammo board's content over the sortie, which the armourer's chit edits; null before FLY.</summary>
    public CareerAmmoPage? Ammo => _ammo;

    /// <summary>The flown sortie's debrief, null once it is left; the logbook's debrief draws it.</summary>
    public CareerDebriefPage? Debrief => _debrief;

    /// <summary>Whether the debrief offers FLY AGAIN (<see cref="CareerDebriefReturn.FlyAgain"/>), false once it is left.</summary>
    public bool FlyAgain { get; private set; }

    /// <summary>The guests an open co-op host's door holds, in join order; none off one.</summary>
    internal IReadOnlyList<CoopGuest> Guests => _net() is { IsCoopHost: true, Released: false } door ? door.CoopGuests : Array.Empty<CoopGuest>();

    /// <summary>The last sortie's result its co-op guests are told: whether the primary was met, the fee, and each
    /// guest's kills by network seat. Null from a launch until the next debrief.</summary>
    internal (bool Met, int Fee, IReadOnlyDictionary<int, int> Kills)? GuestResult { get; private set; }

    /// <summary>Opens the briefing over a fresh draft.</summary>
    public void Open(CareerSortieDraft draft)
    {
        _sortie = draft;
        _pinned.Clear();
        _ammo = new CareerAmmoPage(draft, _layout);
        _host.Open(OriginalScreen.CareerBriefing);
    }

    /// <summary>Opens the debrief of a flown sortie whose result the open career already holds.
    /// False, opening nothing, when no career is open.</summary>
    public bool ShowDebrief(CareerDebriefReturn debrief)
    {
        ArgumentNullException.ThrowIfNull(debrief);
        if (_career.Current is not { } state)
        {
            return false;
        }

        _debrief = new CareerDebriefPage(state, debrief.Contract, debrief.Ending, debrief.Outcome, _layout, line => CareerWords.RoundsName(_career, line), _career.RocketLabel)
        {
            Names = _career.Names,
            Legends = debrief.Legends,
            MissionName = debrief.Legends is { } flown ? LegendsBriefing.NameOf(_host.MenuStrings, flown.Seq) : null,
        };

        // The menu is built afresh after a flight, so the act's debrief rebuilds its mission's chart from the data.
        if (debrief.Legends is { } legends && _sortie?.Story?.Mission.Seq != legends.Seq)
        {
            _sortie = CareerSortieDraft.OpenLegends(_career, _host.Data, _host.MenuStrings, legends.Seq);
        }

        FlyAgain = debrief.FlyAgain;
        TellGuests(debrief.Ending, debrief.Legends is { } act ? act.Fee + act.Bonus : debrief.Outcome.Paid);
        _host.Open(OriginalScreen.CareerDebrief);
        return true;
    }

    /// <summary>The debrief's way on: the salvage sheet while a pool waits, else the Chart.</summary>
    public void LeaveDebrief()
    {
        _debrief = null;
        FlyAgain = false;
        _router.OpenBridgeOrSalvage();
    }

    /// <summary>The sortie's launch, the flight check's LAUNCH: null while the picks make no order. The
    /// captain's seat flies its gang plane's build; the order carries every seat's loads. An open co-op door's launch
    /// carries its wire and the wingman seat each joined guest takes (phase 6 C23). A Legends draft leaves for its story
    /// mission through <see cref="LegendsLaunch"/> (C22), its guests in spares.</summary>
    internal MenuExit? Launch()
    {
        if (_sortie?.Order(out _) is not { } order)
        {
            return null;
        }

        var captain = _sortie.State.Planes[order.Seats[0].Plane].FlownBuild();
        var seat = new MenuSeatChoice(StockAirframes.Node(captain.Airframe), _captainPads(), order.Seats[0].Fit(), captain);
        if (_sortie.Story is { } story)
        {
            return CareerSorties.LegendsOf(_sortie.State, order, out _) is { } sortie
                && LegendsLaunch(story.Mission.Seq, sortie, new[] { seat }, null, out _) is { } legends
                ? legends with { Order = order }
                : null;
        }

        var seats = GuestSeats(order);
        GuestResult = null;
        return _net() is { IsCoopHost: true, Released: false } door
            ? new CareerSortieExit(order.Contract!, order.Wingmen, new[] { seat }, order, door.BuildLaunch(), seats)
            : new CareerSortieExit(order.Contract!, order.Wingmen, new[] { seat }, order);
    }

    /// <summary>Why a Legends draft's LAUNCH is greyed: no order, or the joined guests left without a spare (<see
    /// cref="LegendsRefusal"/>). The words are the refusal's, "No spare plane for every guest". Null when it launches.</summary>
    internal string? LegendsLaunchRefusal()
    {
        if (_sortie is not { Story: not null } draft)
        {
            return null;
        }

        string? refusal = null;
        return draft.Order(out refusal) is { } order && CareerSorties.LegendsOf(draft.State, order, out refusal) is { } sortie
            ? LegendsRefusal(sortie, null, out _)
            : refusal ?? "No order";
    }

    /// <summary>The guest flying the sortie's seat <paramref name="seat"/> as the launch would seat it, null for none.</summary>
    internal CoopGuest? GuestAt(int seat)
    {
        if (_sortie?.Order(out _) is not { } order || OrderSeat(seat) is not { } at || at == 0)
        {
            return null;
        }

        int place = GuestSeats(order).IndexOf(at);
        return place >= 0 ? Guests[place] : null;
    }

    /// <summary>Why the sortie's seat <paramref name="seat"/> takes no guest, null when it does. The seat's pilot stays
    /// home in its place, so a seat with no pilot takes none (<see cref="CareerSorties.GuestRefusal"/>).</summary>
    internal string? GuestRefusal(int seat)
    {
        string? refusal = null;
        if (_sortie?.Order(out refusal) is not { } order)
        {
            return refusal ?? "no sortie";
        }

        return OrderSeat(seat) is { } at ? CareerSorties.GuestRefusal(order, at) : "no pilot flies this plane";
    }

    /// <summary>Seats guest <paramref name="slot"/> on the sortie's seat <paramref name="seat"/>. A guest pinned there before
    /// takes the next free wingman seat. False where <see cref="GuestRefusal"/> refuses.</summary>
    internal bool SeatGuest(int seat, int slot)
    {
        if (GuestRefusal(seat) != null)
        {
            return false;
        }

        foreach (int other in _pinned.Where(p => p.Value == seat).Select(p => p.Key).ToList())
        {
            _pinned.Remove(other);
        }

        _pinned[slot] = seat;
        return true;
    }

    /// <summary>A pilot picked for the sortie's seat <paramref name="seat"/> takes it back from a guest pinned there.</summary>
    internal void UnpinGuest(int seat)
    {
        foreach (int slot in _pinned.Where(p => p.Value == seat).Select(p => p.Key).ToList())
        {
            _pinned.Remove(slot);
        }
    }

    /// <summary>Tells the guests <paramref name="ending"/>'s result with the fee <paramref name="fee"/>: the debrief's
    /// call, and a Legends debrief's (C22). Each guest's kills are its rows' (<see cref="PlaneReport.Guest"/>).</summary>
    internal void TellGuests(SortieEnding ending, int fee)
    {
        ArgumentNullException.ThrowIfNull(ending);
        var kills = ending.Result.Planes.Where(p => p.Guest != null).GroupBy(p => p.Guest!.Value).ToDictionary(g => g.Key, g => g.Sum(p => p.Kills));
        GuestResult = (ending.Result.PrimaryMet, fee, kills);
    }

    /// <summary>A Legends act's launch, C22's seam: the career seats, and on an open co-op door each joined guest.
    /// A guest flies the spare <paramref name="picks"/> names for it, in join order (<see cref="CareerSorties.LegendsSpares"/>).
    /// Null with <paramref name="refusal"/> when the spares fall short, which the page shows on its greyed LAUNCH.</summary>
    internal LegendsMissionExit? LegendsLaunch(int seq, CareerSortieSpec sortie, IReadOnlyList<MenuSeatChoice> seats, IReadOnlyList<int>? picks,
        out string? refusal)
    {
        refusal = LegendsRefusal(sortie, picks, out var spares);
        if (refusal != null)
        {
            return null;
        }

        GuestResult = null;
        return spares != null && _net() is { } door
            ? new LegendsMissionExit(seq, sortie, seats, door.BuildLaunch(), spares)
            : new LegendsMissionExit(seq, sortie, seats);
    }

    /// <summary>Why the joined guests cannot fly <paramref name="sortie"/> in <paramref name="picks"/>' spares, such as "No
    /// spare plane for every guest"; null when they can, or with no guest. A page greys its choice with it.</summary>
    internal string? LegendsRefusal(CareerSortieSpec sortie, IReadOnlyList<int>? picks, out List<CareerSeatSpec>? spares)
    {
        spares = null;
        var guests = Guests;
        if (guests.Count == 0 || _career.Current is not { } state)
        {
            return null;
        }

        spares = CareerSorties.LegendsSpares(state, sortie, picks ?? guests.Select(_ => Session.Campaign.CoopPlanePool.Unpicked).ToList(), out string? refusal);
        return refusal;
    }

    // The order's seat of the draft's seat `seat`: a seat with no pilot stays out of the order (wingmen-market decision 27).
    private int? OrderSeat(int seat) =>
        _sortie is { } draft && seat >= 0 && seat < draft.Picks.Count && (seat == 0 || draft.Picks[seat].Pilot != null)
            ? draft.Picks.Take(seat).Where((p, s) => s == 0 || p.Pilot != null).Count()
            : null;

    // The wingman seat each guest takes, in join order: its pin while that seat takes a guest, else the first free wingman
    // seat. A guest past them flies none (seat 0).
    private List<int> GuestSeats(SortieOrder order)
    {
        var taken = new HashSet<int>();
        var pins = Guests.Select(g => _pinned.TryGetValue(g.Slot, out int seat) && OrderSeat(seat) is { } at && CareerSorties.GuestRefusal(order, at) == null ? at : 0).ToList();
        taken.UnionWith(pins.Where(p => p > 0));
        for (int i = 0; i < pins.Count; i++)
        {
            if (pins[i] == 0 && Enumerable.Range(1, order.Wingmen).FirstOrDefault(s => !taken.Contains(s) && CareerSorties.GuestRefusal(order, s) == null) is > 0 and var free)
            {
                pins[i] = free;
                taken.Add(free);
            }
        }

        return pins;
    }
}
