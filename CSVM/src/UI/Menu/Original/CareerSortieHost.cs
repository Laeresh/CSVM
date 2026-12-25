using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Campaign;
using CSVM.Utils;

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

    // On a co-op host: each guest's last settled pick by network seat, its count and refusal, and its last seat ask's count.
    private readonly Dictionary<int, (int Count, string? Refusal)> _settled = new();
    private readonly Dictionary<int, int> _asked = new();

    // The sortie FLY opened and the ammo board's content over it, null outside it.
    private CareerSortieDraft? _sortie;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    // On a co-op host: the career packed for the draft word, at the save count and the decals switch it was packed on.
    private (int Saves, bool Decals, string Packed, IReadOnlyDictionary<string, byte[]> Pictures)? _packed;

    // On a guest: the host's draft word's text as last read, its saved career's as last followed, and how many picks this
    // guest has sent.
    private string? _heard;
    private string? _saved;
    private int _picks;

    // On a guest: the draft seat it last asked its host for, under its own count (#482); null before one.
    private (int Count, int Seat)? _ask;

    // On a guest: the host's debrief word last opened, so a debrief left is not opened again.
    private string? _debriefHeard;

    // On a guest: the draft of the host's briefing it last left, whose chart its debrief draws (G70).
    private CareerSortieDraft? _briefed;

    // On a guest: the chart and orders of the host's last contract draft heard, with that contract's seed (HearOrders).
    private (ulong Seed, Boards.ComposedBoard Board)? _launchOrders;

    // On a guest: HearOrders' last draft text and the career it follows drafts on. Then the packed career last followed there,
    // and the draft it composes from.
    private string? _ordersHeard;
    private CareerFeature? _ordersCareer;
    private string? _ordersCareerText;
    private CareerSortieDraft? _ordersDraft;

    // On a guest: the draft word whose generated world this machine is still making, null with none (HearOrders).
    private CareerDraftWord? _ordersAwaited;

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

    /// <summary>The last debrief as a co-op host's guests open it (<see cref="CareerCoop.WriteDebrief"/>, G69). Null from a
    /// launch until the next debrief.</summary>
    internal string? DebriefWord { get; private set; }

    /// <summary>On a co-op guest: the host's debrief it shows, null once it is left or off one (G69).</summary>
    internal CareerDebriefWord? HeardDebrief { get; private set; }

    /// <summary>The sortie this machine was last briefed on: the open one, else on a co-op guest the host's last (G70).</summary>
    internal CareerSortieDraft? Briefed => _sortie ?? _briefed;

    /// <summary>The debrief's outcome line and report as this machine shows them: the host's own, or a guest's
    /// <see cref="HeardDebrief"/>, its own planes first (G69). Null with no debrief.</summary>
    internal (string Outcome, IReadOnlyList<(string Text, string Value, bool Head)> Lines)? Report =>
        _debrief != null ? (_debrief.Results.Outcome, CareerSortieDebrief.Report(_debrief))
        : HeardDebrief is { } heard ? (heard.Outcome, CareerSortieDebrief.Report(heard, _net()?.CoopFlow?.Slot)) : null;

    /// <summary>The host's sortie draft as this co-op guest last heard it, null off a guest's sortie (phase 6 C23).</summary>
    internal CareerDraftWord? HostDraft { get; private set; }

    /// <summary>The text of the host's draft word this co-op guest last read, which changes as the host's draft does.</summary>
    internal string? Heard => _heard;

    /// <summary>Whether this machine is a co-op guest on its host's sortie screens: the career is the host's, followed.</summary>
    internal bool Following => _career.Following && HostDraft != null;

    /// <summary>Whether this co-op guest has heard its host's sortie and is still making the generated world it flies over.</summary>
    internal bool AwaitsWorld => _ordersAwaited != null;

    /// <summary>The draft seat this co-op guest flies, as its host settled it; <see cref="CareerDraftGuest.Spare"/> in an
    /// act's spare, null off a guest or with no seat.</summary>
    internal int? OwnSeat => _net()?.CoopFlow is { } flow && HostDraft?.Guests.FirstOrDefault(g => g.Slot == flow.Slot) is { } own ? own.Seat : null;

    /// <summary>Whether every guest is Ready, as the campaign's FLY MISSION waits on (<see cref="NetPlayFeature.CoopAllReady"/>);
    /// true off a co-op host's door.</summary>
    internal bool GuestsReady => _net() is not { IsCoopHost: true, Released: false } door || door.CoopAllReady;

    /// <summary>Opens the briefing over a fresh draft.</summary>
    public void Open(CareerSortieDraft draft)
    {
        _sortie = draft;
        _pinned.Clear();
        _settled.Clear();
        _asked.Clear();
        _packed = null;

        // A guest's last ask was for the sortie before, so it counts as settled and pins nothing here.
        if (_net() is { IsCoopHost: true, Released: false } door)
        {
            foreach (var guest in door.CoopGuests)
            {
                if (door.CareerPickOf(guest.Peer) is { } json && CareerCoop.ReadGuestPick(json)?.Ask is { } ask)
                {
                    _asked[guest.Slot] = ask.Count;
                }
            }
        }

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
        DebriefWord = CareerCoop.WriteDebrief(Told()!);
        _host.Open(OriginalScreen.CareerDebrief);
        return true;
    }

    /// <summary>The debrief's way on: the salvage sheet while a pool waits, else the Chart. A co-op guest's goes back to the
    /// host's Chart (<see cref="OriginalLogbookScreen.OpenGuest"/>).</summary>
    public void LeaveDebrief()
    {
        _debrief = null;
        FlyAgain = false;
        if (HeardDebrief != null)
        {
            HeardDebrief = null;
            _router.OpenGuest();
            return;
        }

        _router.OpenBridgeOrSalvage();
    }

    /// <summary>A guest's callsign, else its player tag.</summary>
    internal static string GuestName(CoopGuest guest) => guest.Name.Length > 0 ? guest.Name : Net.NetSeats.PlayerTag(guest.Slot);

    /// <summary>The debrief as a co-op host's guests open it, with its chart's marks while a chart stands. It carries the
    /// salvage pool as it opened. Null with none.</summary>
    internal CareerDebriefWord? Told() => _debrief is not { } debrief ? null
        : debrief.Word with
        {
            Chart = CareerSortieDebrief.ChartOf(_sortie, debrief.Contract is { } c ? (c.Id, c.Seed) : null) is { } chart
                ? CareerSortieDebrief.Marks(debrief, chart.Mission) : null,
            Salvage = _career.Current is { } state
                ? state.Spoils.Salvage.Select(i => (CareerSalvageContent.Name(_career, i), CareerSalvageContent.SellText(state, i))).ToList() : null,
        };

    /// <summary>Drops what this co-op guest shows of its host, the draft and the debrief, once its link has ended.</summary>
    internal void DropGuest()
    {
        if (HostDraft != null)
        {
            DropDraft();
        }

        HeardDebrief = null;
    }

    /// <summary>On a co-op guest back from a flight: takes the host's debrief of the round its flow shows, once. True when
    /// one arrived that this guest has not opened.</summary>
    internal bool HearDebrief(NetPlayFeature door)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (door.CoopCareerDebrief is not { } json || json == _debriefHeard)
        {
            return false;
        }

        _debriefHeard = json;
        HeardDebrief = CareerCoop.ReadDebrief(json);
        return HeardDebrief != null;
    }

    /// <summary>Who other than this machine's player holds the draft's seat <paramref name="seat"/>, by name, null for none.
    /// On a host that is the guest flying it. On a guest, another guest flying it, the host on the captain's seat, else the
    /// seat's pilot, the gang's AI wingman.</summary>
    internal string? Holder(int seat)
    {
        if (HostDraft is not { } word)
        {
            return GuestAt(seat) is { } guest ? GuestName(guest) : null;
        }

        return seat == OwnSeat ? null : word.Guests.FirstOrDefault(g => g.Seat == seat)?.Name
            ?? (seat > 0 && _sortie is { } draft ? draft.State.Hands.Crew.FirstOrDefault(c => c.Id == draft.Picks[seat].Pilot)?.Name : null)
            ?? word.Host;
    }

    /// <summary>Whether a co-op guest flies the draft seat <paramref name="seat"/>: on a guest as its host's draft names
    /// the guests, on a host as <see cref="GuestAt"/> seats them.</summary>
    internal bool GuestFlies(int seat) => HostDraft is { } word ? word.Guests.Any(g => g.Seat == seat) : GuestAt(seat) != null;

    /// <summary>Whether this machine picks the draft seat <paramref name="seat"/>'s plane and loads: a host every seat no guest
    /// flies, a guest its own seat alone.</summary>
    internal bool Edits(int seat) => HostDraft != null ? seat == OwnSeat : GuestAt(seat) == null;

    /// <summary>The Ready mark and last refusal of the guest flying the draft seat <paramref name="seat"/>, null for none.</summary>
    internal (bool Ready, string? Refusal)? GuestState(int seat)
    {
        if (HostDraft is { } word)
        {
            return word.Guests.FirstOrDefault(g => g.Seat == seat) is { } heard
                ? (heard.Slot == _net()?.CoopFlow?.Slot ? _net()!.CoopReady : heard.Ready, heard.Refusal)
                : null;
        }

        return GuestAt(seat) is { } guest ? (guest.Ready, _settled.GetValueOrDefault(guest.Slot).Refusal) : null;
    }

    /// <summary>After this co-op guest changed its own seat: the pick goes to the host at once, and the Ready mark clears.</summary>
    internal void Picked()
    {
        if (_net() is not { IsCoopGuest: true } door || _sortie == null || OwnSeat is not { } seat || seat < 1)
        {
            return;
        }

        door.TellCareerPick(CareerCoop.WriteGuestPick(++_picks, _sortie.Picks[seat], _ask));
        door.Pick.Set(door.Pick.Airframe, ready: false, door.Pick.Fit);
    }

    /// <summary>Whether this co-op guest may ask for the draft seat <paramref name="seat"/> (#482). It must be another AI
    /// wingman's seat that takes a guest (<see cref="GuestRefusal"/>), and no other guest may fly it.</summary>
    internal bool TakesSeat(int seat) =>
        HostDraft is { } word && OwnSeat > 0 && seat > 0 && seat != OwnSeat && GuestRefusal(seat) == null && word.Guests.All(g => g.Seat != seat);

    /// <summary>This co-op guest asks its host for the draft seat <paramref name="seat"/>, its plane and pilot with it, and
    /// its Ready mark clears. The host settles it (<see cref="StepHost"/>).</summary>
    internal void AskSeat(int seat)
    {
        if (_net() is not { IsCoopGuest: true } door || !TakesSeat(seat))
        {
            return;
        }

        _ask = ((_ask?.Count ?? 0) + 1, seat);
        door.TellCareerPick(CareerCoop.WriteGuestPick(_picks, _sortie!.Picks[OwnSeat!.Value], _ask));
        door.Pick.Set(door.Pick.Airframe, ready: false, door.Pick.Fit);
    }

    /// <summary>This co-op guest's READY: marks it Ready, or clears the mark.</summary>
    internal void ToggleReady()
    {
        if (_net() is { IsCoopGuest: true } door)
        {
            door.Pick.Set(door.Pick.Airframe, !door.Pick.Ready, door.Pick.Fit);
        }
    }

    /// <summary>One frame of a co-op host's sortie screens. Each guest's new pick is settled as it arrives, so the first
    /// holds a plane or pilot. Its new seat ask follows, in join order (<see cref="TakeSeat"/>). The draft with the settled
    /// picks then goes to every guest.</summary>
    internal void StepHost(NetPlayFeature door)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (_sortie == null)
        {
            return;
        }

        _sortie.SeatDuelGuests(door.CoopGuests.Count);
        _sortie.SeatSpareGuests(door.CoopGuests.Count);
        var seated = new List<CareerDraftGuest>();
        foreach (var guest in door.CoopGuests)
        {
            // An authored scenario's guest flies a spare the launch settles, so it is listed with no draft seat and picks nothing.
            int seat = CareerSorties.AuthoredScenario(_sortie.Contract) ? CareerDraftGuest.Spare : SeatOf(guest.Slot);
            var was = _settled.GetValueOrDefault(guest.Slot);
            if (seat > 0 && door.CareerPickOf(guest.Peer) is { } json && CareerCoop.ReadGuestPick(json) is { } pick)
            {
                // The pick was made for the seat the guest flew, so it settles before the ask moves it.
                if (pick.Count != was.Count)
                {
                    _settled[guest.Slot] = was = (pick.Count, _sortie.SettleGuestPick(seat, pick.Pick, GuestFlies));
                }

                if (pick.Ask is { } ask && ask.Count != _asked.GetValueOrDefault(guest.Slot))
                {
                    _asked[guest.Slot] = ask.Count;
                    _settled[guest.Slot] = was = (was.Count, TakeSeat(guest.Slot, ask.Seat));
                    seat = SeatOf(guest.Slot);
                }
            }

            // Every guest but a pilot duel's flies: one the draft holds no seat for flies a spare or loaner (CareerSorties.SeatGuests).
            if (seat == 0 && _sortie.Contract is { Event: not EventSortieKind.PilotDuel })
            {
                seat = CareerDraftGuest.Spare;
            }

            if (seat is > 0 or CareerDraftGuest.Spare)
            {
                seated.Add(new CareerDraftGuest(guest.Slot, seat, GuestName(guest), guest.Ready, was.Count, was.Refusal));
            }
        }

        if (DraftWord(door.Identity.PlayerName, seated, door.HostFlow) is { } word)
        {
            door.TellCareer(word, Net.CoopCareerKind.Draft, _packed?.Pictures);
        }
    }

    /// <summary>The open career packed for the wire (<see cref="CareerCoop.Pack"/>), null with none open. The own decals it
    /// names by key come beside it where <paramref name="flow"/> lets guests have them. It packs again only after a save or a
    /// turn of that switch, so the draft word and the saved word carry the same text.</summary>
    internal (string Text, IReadOnlyDictionary<string, byte[]> Pictures)? Packed(CoopHostFlow? flow = null)
    {
        bool decals = flow is { AllowDecals: true };
        if ((_packed?.Saves, _packed?.Decals) != (_career.Saves, decals))
        {
            var pictures = new Dictionary<string, byte[]>();
            if (_career.KeyedSnapshot(flow == null ? static _ => null : flow.DecalText(pictures)) is { } snapshot)
            {
                _packed = (_career.Saves, decals, CareerCoop.Pack(snapshot), pictures);
            }
        }

        return _packed is { } now ? (now.Packed, now.Pictures) : null;
    }

    /// <summary>The open sortie as a draft word's text, sent by <paramref name="host"/> with <paramref name="guests"/> seated and
    /// <paramref name="flow"/>'s rule for own decals; null off a sortie.</summary>
    internal string? DraftWord(string host, IReadOnlyList<CareerDraftGuest> guests, CoopHostFlow? flow = null) =>
        _sortie != null && Packed(flow) is { } packed
            ? CareerCoop.WriteDraft(new CareerDraftWord(packed.Text, _sortie.Picks.ToList(), host, guests, _sortie.Story?.Mission.Seq))
            : null;

    /// <summary>On a co-op guest: the chart and orders of the host's sortie <paramref name="word"/> launches, as the host's
    /// launch builds them. They are composed off the host's last draft this guest heard. Null for an act, which keeps its own
    /// screens, and for a briefing of another contract.</summary>
    internal Boards.ComposedBoard? GuestOrders(CareerCoopWord word) =>
        word is { Legends: null } && _launchOrders is { } held && held.Seed == word.Sortie.Seed ? held.Board : null;

    /// <summary>One frame of a co-op guest. On its host's sortie screens the host's draft opens the host's career unsaved,
    /// and its settled picks replace this machine's. Between sorties the sortie drops and the career followed is the
    /// host's last saved one (G68). False while the host shows no sortie.</summary>
    internal bool StepGuest(NetPlayFeature door)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (door.CoopFlow is not { Screen: Net.NetCoopScreen.Briefing or Net.NetCoopScreen.FlightCheck } || door.CoopCareerDraft is not { } json)
        {
            if (HostDraft != null)
            {
                DropDraft();
                _career.Close();
            }

            if (door.CoopCareerSaved is { } saved && (saved != _saved || !_career.Following))
            {
                _saved = saved;
                _ = CareerCoop.Unpack(saved) is { } unpacked && _career.Follow(unpacked, door.CareerPicture);
            }

            return false;
        }

        // The guest keeps the page it shows until HearOrders, which runs first, has the sortie's world.
        if (AwaitsWorld)
        {
            return HostDraft != null;
        }

        if (json == _heard)
        {
            return HostDraft != null;
        }

        _heard = json;
        if (CareerCoop.ReadDraft(json) is not { } word)
        {
            return HostDraft != null;
        }

        if (HostDraft?.Career != word.Career && !(CareerCoop.Unpack(word.Career) is { } text && _career.FollowSortie(text, door.CareerPicture)))
        {
            return HostDraft != null;
        }

        HostDraft = word;
        HeardDebrief = null;
        if (word.Legends is { } seq ? _sortie?.Story?.Mission.Seq != seq : _sortie == null || _sortie.Contract?.Id != _career.Current?.Jobs.ActiveContract?.Id)
        {
            // An act's draft is the story mission's, as the host opened it; the followed career may hold a contract too.
            _sortie = word.Legends is { } act ? CareerSortieDraft.OpenLegends(_career, _host.Data, _host.MenuStrings, act) : CareerSortieDraft.Open(_career, _host.Data);
            _ammo = new CareerAmmoPage(_sortie, _layout);
        }

        // The host's settled picks stand over whatever this machine last tried.
        _sortie.Picks.Clear();
        _sortie.Picks.AddRange(word.Picks);
        return true;
    }

    /// <summary>One frame of a co-op guest on any page. Each new contract draft of its host's composes the chart and orders
    /// that <see cref="GuestOrders"/> hands out. They are composed off a career of its own (<see cref="CareerFeature.Sibling"/>).
    /// Neither the page showing nor the career the guest's pages hold plays a part. A generated world is made off this
    /// thread first, and the draft waits for it.</summary>
    internal void HearOrders(NetPlayFeature door)
    {
        ArgumentNullException.ThrowIfNull(door);
        if (door.CoopFlow is not { Screen: Net.NetCoopScreen.Briefing or Net.NetCoopScreen.FlightCheck } || door.CoopCareerDraft is not { } json)
        {
            if (AwaitsWorld)
            {
                // The host left its sortie during the wait, so the same draft, opened again, is heard afresh.
                (_ordersHeard, _ordersAwaited) = (null, null);
            }

            return;
        }

        if (json == _ordersHeard && !AwaitsWorld)
        {
            return;
        }

        var orders = _ordersCareer ??= _career.Sibling();
        if (json != _ordersHeard)
        {
            (_ordersHeard, _ordersAwaited) = (json, null);
            if (CareerCoop.ReadDraft(json) is not { Legends: null } read
                || (read.Career != _ordersCareerText && !(CareerCoop.Unpack(read.Career) is { } text && orders.Follow(text, door.CareerPicture))))
            {
                return;
            }

            (_ordersCareerText, _ordersAwaited) = (read.Career, read);
        }

        var word = _ordersAwaited!;
        if (orders.Current?.Jobs.ActiveContract is not { } contract)
        {
            _ordersAwaited = null;
            return;
        }

        if (!SortieGround.Ready(contract, _host.Data))
        {
            return;
        }

        _ordersAwaited = null;
        if (_ordersDraft?.Contract is not { } held || (held.Id, held.Seed) != (contract.Id, contract.Seed))
        {
            _ordersDraft = CareerSortieDraft.Open(orders, _host.Data);
        }

        _ordersDraft.Picks.Clear();
        _ordersDraft.Picks.AddRange(word.Picks);
        _launchOrders = (contract.Seed, CareerSortieBriefing.Orders(_ordersDraft));
    }

    /// <summary>The sortie's launch, the flight check's LAUNCH: null while the picks make no order. The
    /// captain's seat flies its gang plane's build; the order carries every seat's loads. An open co-op door's launch
    /// carries its wire and the wingman seat each joined guest takes (phase 6 C23). A Legends draft leaves for its story
    /// mission, its guests in the spares they picked.</summary>
    internal MenuExit? Launch()
    {
        _sortie?.SeatDuelGuests(Guests.Count);
        _sortie?.SeatSpareGuests(Guests.Count);
        if (_sortie?.Order(out _) is not { } order || !GuestsReady)
        {
            return null;
        }

        // A duel flies no AI wingman, so every seat past the captain's must be a guest's; a scenario's stay as authored.
        if (order.Contract?.Job == JobType.Duel && !CareerSorties.AuthoredScenario(order.Contract) && GuestSeats(order).Count(s => s > 0) != order.Wingmen)
        {
            return null;
        }

        var captain = order.Seats[0].Loan ?? _sortie.State.Planes[order.Seats[0].Plane].FlownBuild();
        var seat = new MenuSeatChoice(StockAirframes.Node(captain.Airframe), _captainPads(), order.Seats[0].Fit(), captain);
        if (_sortie.Story is { } story)
        {
            if (CareerSorties.LegendsOf(_sortie.State, order, out _) is not { } sortie)
            {
                return null;
            }

            (GuestResult, DebriefWord) = (null, null);
            var legends = new LegendsMissionExit(story.Mission.Seq, sortie, new[] { seat }) { Order = order };
            return order.Guests.Count > 0 && _net() is { } wire
                ? legends with { Net = wire.BuildLaunch(), Spares = CareerSorties.GuestSeatsOf(_sortie.State, order) }
                : legends;
        }

        if (order.Contract?.Job == JobType.AirRace)
        {
            if (!_sortie.State.Jobs.PlaceStake(_sortie.Stake))
            {
                return null;
            }

            // ⚠ The staked contract is a new record: the flown contract must be it, or the ending's apply finds no match.
            order = order with { Contract = _sortie.State.Jobs.ActiveContract };
        }

        // ⚠ Read before BuildLaunch, which releases the door and so its guests.
        var seats = GuestSeats(order);
        var spares = UnseatedSpares(order, seats.Count(s => s == 0));
        (GuestResult, DebriefWord) = (null, null);
        // Composed after the stake is placed; the slip reads no field the stake changes.
        var orders = CareerSortieBriefing.Orders(_sortie);
        return _net() is { IsCoopHost: true, Released: false } door
            ? new CareerSortieExit(order.Contract!, order.Wingmen, new[] { seat }, order, door.BuildLaunch(), seats, orders, spares)
            : new CareerSortieExit(order.Contract!, order.Wingmen, new[] { seat }, order, Orders: orders);
    }

    /// <summary>Why LAUNCH is greyed on a Legends draft with no order, worded as the refusal; null when it launches. Any other
    /// draft has none.</summary>
    internal string? LaunchRefusal()
    {
        if (_sortie is not { Story: not null } draft)
        {
            return null;
        }

        string? refusal = null;
        return draft.Order(out refusal) is { } order && CareerSorties.LegendsOf(draft.State, order, out refusal) != null
            ? null
            : refusal ?? Lines.Text("career_sortie.no_order");
    }

    /// <summary>The guest flying the sortie's seat <paramref name="seat"/> as the launch would seat it, null for none.</summary>
    internal CoopGuest? GuestAt(int seat)
    {
        if (_sortie?.IsSpare(seat) == true)
        {
            int joined = seat - Enumerable.Range(0, _sortie.Picks.Count).First(_sortie.IsSpare);
            return joined < Guests.Count ? Guests[joined] : null;
        }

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
            return refusal ?? Lines.Text("career_sortie.no_sortie");
        }

        return OrderSeat(seat) is { } at ? CareerSorties.GuestRefusal(order, at) : Lines.Text("career_sortie.no_pilot_flies_this");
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

    // A guest's ask for draft seat `seat` (#482), pinned as the host's pilot list pins one. A seat GuestRefusal refuses, or
    // that another guest flies, is refused with why; a host's later pin overrides it until the guest asks again.
    private string? TakeSeat(int slot, int seat)
    {
        if ((GuestRefusal(seat) ?? (GuestAt(seat) is { } other && other.Slot != slot ? Lines.Text("career_sortie.a_guest_already_flies") : null)) is { } refusal)
        {
            return refusal;
        }

        // The other guests are pinned where they fly, so an unplaced one does not slide into the seat this one leaves.
        foreach (var (guest, at) in Guests.Select(g => (g.Slot, SeatOf(g.Slot))).ToList())
        {
            if (guest != slot && at > 0)
            {
                _pinned.TryAdd(guest, at);
            }
        }

        return SeatGuest(seat, slot) ? null : Lines.Text("career_sortie.no_seat_mark");
    }

    // The draft seat guest `slot` flies, 0 for none.
    private int SeatOf(int slot) =>
        _sortie == null ? 0 : Enumerable.Range(1, Math.Max(0, _sortie.Picks.Count - 1)).FirstOrDefault(s => GuestAt(s)?.Slot == slot);

    // The order's seat of the draft's seat `seat`: a seat with no pilot stays out of the order (wingmen-market decision 27).
    private int? OrderSeat(int seat) =>
        _sortie is { } draft && seat >= 0 && seat < draft.Picks.Count && (seat == 0 || draft.Picks[seat].Pilot != null)
            ? draft.Picks.Take(seat).Where((p, s) => s == 0 || p.Pilot != null).Count()
            : null;

    // The wingman seat each guest takes, in join order: its pin while that seat takes a guest, else the first free wingman
    // seat. A guest past them gets seat 0 and flies a spare or loaner (UnseatedSpares).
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

    // The spare, else loaner, of each of the `unseated` guests GuestSeats leaves without a wingman seat, in join order.
    // CareerSorties.SeatGuests seats them beside the flying ones. Null with none.
    private List<CareerSeatSpec>? UnseatedSpares(SortieOrder order, int unseated) =>
        unseated == 0 || _career.Current is not { } state ? null
        : CareerSorties.GuestSpares(state, CareerSorties.SortieOf(order with { Spares = Array.Empty<SeatOrder>() }, state),
            Enumerable.Repeat(Session.Campaign.CoopPlanePool.Unpicked, unseated).ToList(), _career.Stock, out _);

    // The host's briefing left: its draft goes, and stays only as the chart a debrief draws.
    private void DropDraft() => (_briefed, _sortie, _ammo, HostDraft, _heard) = (_sortie, null, null, null, null);
}
