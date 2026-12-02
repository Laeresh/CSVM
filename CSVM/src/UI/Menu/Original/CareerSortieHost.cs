using System;
using System.Collections.Generic;
using CSVM.Flight.Hangar;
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

    // The sortie FLY opened and the ammo board's content over it, null outside it.
    private CareerSortieDraft? _sortie;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    /// <summary>The sortie state of <paramref name="router"/>'s over <paramref name="career"/>, its pages laid out by
    /// <paramref name="layout"/>. A sortie's captain flies on <paramref name="captainPads"/>.</summary>
    public CareerSortieHost(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host, CampaignLayout layout, Func<IReadOnlyList<int>> captainPads)
    {
        _router = router ?? throw new ArgumentNullException(nameof(router));
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _captainPads = captainPads ?? throw new ArgumentNullException(nameof(captainPads));
    }

    /// <summary>The sortie being readied, null before FLY.</summary>
    public CareerSortieDraft? Sortie => _sortie;

    /// <summary>The ammo board's content over the sortie, which the armourer's chit edits; null before FLY.</summary>
    public CareerAmmoPage? Ammo => _ammo;

    /// <summary>The flown sortie's debrief, null once it is left; the logbook's debrief draws it.</summary>
    public CareerDebriefPage? Debrief => _debrief;

    /// <summary>Whether the debrief offers FLY AGAIN (<see cref="CareerDebriefReturn.FlyAgain"/>), false once it is left.</summary>
    public bool FlyAgain { get; private set; }

    /// <summary>Opens the briefing over a fresh draft.</summary>
    public void Open(CareerSortieDraft draft)
    {
        _sortie = draft;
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
        };
        FlyAgain = debrief.FlyAgain;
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
    /// captain's seat flies its gang plane's build; the order carries every seat's loads.</summary>
    internal CareerSortieExit? Launch()
    {
        if (_sortie?.Order(out _) is not { } order)
        {
            return null;
        }

        var captain = _sortie.State.Planes[order.Seats[0].Plane].FlownBuild();
        var seat = new MenuSeatChoice(StockAirframes.Node(captain.Airframe), _captainPads(), order.Seats[0].Fit(), captain);
        return new CareerSortieExit(order.Contract, order.Wingmen, new[] { seat }, order);
    }
}
