using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Utils;

namespace CSVM.UI.Menu;

/// <summary>
/// The career's menu state and operations, engine-free and presentation-neutral: the saved
/// careers, the one open, and every action a career screen offers. Each action that changes the
/// career saves it, so a quit never loses a day. The career's own rules are
/// <see cref="CareerState"/>'s; this feature only opens, starts, saves and deletes careers and hands
/// the open one's operations to a screen.
/// </summary>
public sealed class CareerFeature : IMenuFeature
{
    /// <summary>The longest gang name, which is also the save file's name.</summary>
    public const int NameLimit = 24;

    private readonly Func<CareerStore> _store;
    // ⚠ Read once. The Market tab asks for a stock fit or label many times a frame, and a read per ask held it near 6 fps.
    private readonly Lazy<StockLoadouts?> _stock;
    private readonly Func<ulong> _newSeed;
    private readonly Lazy<CareerNations> _nations;
    private readonly Lazy<CareerWeather> _weather;
    private readonly Lazy<AceNames> _names;

    // Each saved career's Finished by name, read once for the roster; a save or a delete drops it.
    private readonly Dictionary<string, bool> _finished = new(StringComparer.OrdinalIgnoreCase);

    // The decal slots a guest's refit visit picked, a bit each, by plane.
    private readonly Dictionary<int, int> _picked = new();

    // ⚠ The saved careers' names, read once. The store reads every save to list them. The roster asks several times a
    // frame, and a read per ask held the blank log near 12 fps (F61). A save, a delete or a close drops them.
    private IReadOnlyList<string>? _careers;

    // The followed snapshot's stamp, which every request carries, so a host whose career has moved on refuses it.
    private ulong _followed;

    // The host's latest save, which a guest's copy returns to when its refit visit ends, and that visit's picks while open.
    private string? _hostSave;
    private Func<string, byte[]?>? _hostPictures;
    private List<CareerRequest>? _visit;

    /// <summary>A feature over the career store <paramref name="store"/>. Starting planes take their
    /// stock guns off <paramref name="stock"/> when it answers, read on first ask and kept; <paramref name="newSeed"/> draws a new
    /// career's seed, the clock's by default. The map's nation polygons, the board's weather table and
    /// the captives' names come from <paramref name="nations"/>, <paramref name="weather"/> and
    /// <paramref name="names"/> once a page asks, none by default.</summary>
    public CareerFeature(
        Func<CareerStore> store, Func<StockLoadouts?>? stock = null, Func<ulong>? newSeed = null, Func<CareerNations>? nations = null,
        Func<CareerWeather>? weather = null, Func<AceNames>? names = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _stock = new Lazy<StockLoadouts?>(stock ?? (() => null));
        _newSeed = newSeed ?? (() => (ulong)DateTime.UtcNow.Ticks);
        _nations = new Lazy<CareerNations>(nations ?? (() => CareerNations.None));
        _weather = new Lazy<CareerWeather>(weather ?? (() => CareerWeather.None));
        _names = new Lazy<AceNames>(names ?? (() => AceNames.None));
    }

    /// <summary>Why every action of a <see cref="CareerState.Finished"/> career is refused.</summary>
    public static string Over => Lines.Text("career.the_career_is_over");

    /// <summary>The career open, or null.</summary>
    public CareerState? Current { get; private set; }

    /// <summary>Whether the open career is a co-op host's, followed on a guest. It is never saved here. Every action on it
    /// is refused, or sent to the host as a request (<see cref="Relay"/>).</summary>
    public bool Following { get; private set; }

    /// <summary>Opens the paint editor for a gang plane's paint, as <see cref="HangarFeature.PaintEditor"/>; null for no button.</summary>
    public Action<PaintVisit>? PaintEditor { get; set; }

    /// <summary>How many saves the open career has had, so a reader can tell a change without comparing the career.</summary>
    public int Saves { get; private set; }

    /// <summary>Where a followed career's Hangar, Market and Crew actions go while its host allows guest actions. Each goes
    /// to the host as a request (<see cref="CareerCoop.WriteRequest"/>), which <see cref="ApplyGuests"/> applies there. Null
    /// keeps a followed career read-only. The followed copy itself never changes.</summary>
    public Action<string>? Relay { get; set; }

    /// <summary>The strategic map's nation polygons.</summary>
    public CareerNations Nations => _nations.Value;

    /// <summary>The worlds' weather table the board rolls its offers' modifiers on.</summary>
    public CareerWeather Weather => _weather.Value;

    /// <summary>The names a captive's seed picks from (<see cref="Captive.Name"/>).</summary>
    public AceNames Names => _names.Value;

    /// <summary>The stock loadouts a scenario's loaned plane is built from (<see cref="SortieOrder.Loans(Contract, StockLoadouts?)"/>), null without them.</summary>
    public StockLoadouts? Stock => _stock.Value;

    /// <summary>The saved careers' names, sorted.</summary>
    public IReadOnlyList<string> Careers => _careers ??= _store().List();

    /// <summary>Whether the saved career <paramref name="name"/> is over (<see cref="CareerState.Finished"/>); false when it does not read.</summary>
    public bool IsFinished(string name)
    {
        if (!_finished.TryGetValue(name, out bool finished))
        {
            _finished[name] = finished = _store().Load(name)?.Finished ?? false;
        }

        return finished;
    }

    /// <summary>The saved career <paramref name="name"/> as read, without opening it, and when it was last saved; null when it
    /// does not read. The roster's picked log shows it.</summary>
    public (CareerState State, DateTime Saved)? Peek(string name) =>
        _store().Load(name) is { } state ? (state, _store().SavedAt(name)) : null;

    /// <summary>When the saved career <paramref name="name"/> was last saved, its save file's write time.</summary>
    public DateTime SavedAt(string name) => _store().SavedAt(name);

    /// <summary>Why <paramref name="name"/> cannot start a career, or null when it can.</summary>
    public string? NameRefusal(string name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return Lines.Text("career.name_the_gang_first");
        }

        if (trimmed.Length > NameLimit)
        {
            return Lines.Text("career.that_name_is_too");
        }

        string key = CustomPlaneStore.FileKey(trimmed);
        return Careers.Any(c => string.Equals(CustomPlaneStore.FileKey(c), key, StringComparison.OrdinalIgnoreCase))
            ? Lines.Text("career.a_gang_of_that")
            : _store().HasFile(trimmed) ? Lines.Text("career.that_names_save_does") : null;
    }

    /// <summary>A whole captain for the captain page, another for each <paramref name="roll"/>, in a photo that <paramref name="worn"/> lacks,
    /// and where their own points go (<see cref="CaptainStory.Place"/>).</summary>
    public (OwnCaptain Captain, int[] Placed) RollCaptain(int roll, IReadOnlySet<string> worn)
    {
        var dice = CareerDice.For(_newSeed(), "own-captain", roll);
        var captain = CaptainStory.Shipped.Roll(dice, CrewFiles.Shipped, worn);
        return (captain, CaptainStory.Place(dice, CaptainStory.Shipped.Stats(captain)));
    }

    /// <summary>Makes <paramref name="captain"/> the open career's captain, with <paramref name="stats"/> where they have none of their own
    /// yet. Refused on a co-op guest's copy, whose captain is the host's.</summary>
    public bool EditCaptain(OwnCaptain captain, IReadOnlyList<int>? stats = null) => Change(c =>
    {
        c.MakeCaptain(captain, stats);
        return true;
    });

    /// <summary>Starts and saves a new career named <paramref name="name"/> on <paramref name="options"/>, the defaults
    /// when null, and opens it. Its captain is <paramref name="captain"/> with <paramref name="stats"/>, or the one rolled when null. Refused, with nothing
    /// written, when <see cref="NameRefusal"/> answers.</summary>
    public bool Start(string name, CareerOptions? options = null, OwnCaptain? captain = null, IReadOnlyList<int>? stats = null)
    {
        if (NameRefusal(name) != null)
        {
            return false;
        }

        var tunes = CareerTunes.Default;
        var starters = tunes.Sortie.StartingAirframes.Select((airframe, i) =>
            CareerState.Starter(airframe, i, StockFit(airframe)));
        Current = CareerState.New(name.Trim(), _newSeed(), starters, tunes, options);
        if (captain != null)
        {
            Current.MakeCaptain(captain, stats);
        }

        Following = false;
        Save();
        return true;
    }

    /// <summary>Opens the saved career <paramref name="name"/>; false when it does not read. A launch it saved and never
    /// landed, a quit or a crash in flight, is settled as a failed sortie and saved (<see cref="Jobs.SettleLaunch"/>).</summary>
    public bool Open(string name)
    {
        Current = _store().Load(name);
        Following = false;
        Current?.FileHands();
        if (Current?.Jobs.Launch != null)
        {
            Current.Jobs.SettleLaunch();
            Save();
        }

        return Current != null;
    }

    /// <summary>Deletes the saved career <paramref name="name"/>, closing it if it is open.</summary>
    public void Delete(string name)
    {
        if (Current != null && string.Equals(CustomPlaneStore.FileKey(Current.Name), CustomPlaneStore.FileKey(name), StringComparison.OrdinalIgnoreCase))
        {
            Current = null;
        }

        _store().Delete(name);
        _finished.Remove(name);
        _careers = null;
    }

    /// <summary>A second feature over this one's store and tables, with no career open. A co-op guest follows its host's
    /// sortie draft on it whatever page shows, leaving the career its pages hold alone.</summary>
    public CareerFeature Sibling() =>
        new(_store, () => _stock.Value, _newSeed, () => _nations.Value, () => _weather.Value, () => _names.Value);

    /// <summary>Closes the open career, which is already saved. The roster it returns to reads the store afresh.</summary>
    public void Close() => (Current, Following, _careers, _visit) = (null, false, null, null);

    /// <summary>Opens a co-op host's career from its <paramref name="snapshot"/> on a guest, which keeps no career, so
    /// nothing saves it. False, opening nothing, for text that does not read. During the guest's refit visit
    /// (<see cref="OpenRefit"/>) the copy holds still and takes the snapshot when the visit ends. The own decals it names come
    /// from <paramref name="picture"/>.</summary>
    public bool Follow(string snapshot, Func<string, byte[]?>? picture = null)
    {
        if (CareerStore.Deserialize(snapshot, picture ?? (static _ => null)) is not { } state)
        {
            return false;
        }

        // The host's job ids say nothing about what this machine holds under the same names, so its planes show
        // their pattern here.
        foreach (var plane in state.Planes)
        {
            plane.Build.PaintJob = null;
        }

        // A picture the host does not send, or that this machine hides, leaves a shipped photo.
        if (state.OwnCaptain is { Picture: null, Photo: null } bare)
        {
            state.MakeCaptain(CaptainStory.StandIn(bare, CrewFiles.Shipped, state.WornPhotos()));
        }

        (_hostSave, _hostPictures) = (snapshot, picture);
        if (_visit == null)
        {
            (Current, Following, _followed) = (state, true, CareerCoop.Stamp(snapshot));
        }

        return true;
    }

    /// <summary>Opens a co-op host's sortie draft career as <see cref="Follow"/> does. A guest's refit visit ends first,
    /// unbooked, since the sortie flies the host's career as it stands.</summary>
    public bool FollowSortie(string snapshot, Func<string, byte[]?>? picture = null)
    {
        _visit = null;
        return Follow(snapshot, picture);
    }

    /// <summary>Opens a refit visit and gives the career as it stands, which SCRAP IT puts back. On a followed career whose
    /// host allows guest actions the visit fits this copy alone, and BOOK THE WORK sends its picks as one request.</summary>
    public string? OpenRefit()
    {
        _visit = Following && Relay != null ? new() : null;
        _picked.Clear();
        return Snapshot();
    }

    /// <summary>Lets one day pass, for a gang with nothing better to do. Refused while raiders close
    /// in, an event waits or raiders hold the trip: the defence is flown, and the event answered, before a day passes.</summary>
    public bool Wait() => Change(c =>
    {
        if (c.Jobs.PendingDefence != null || c.Jobs.PendingEvent != null || c.Voyage.Held != null)
        {
            return false;
        }

        c.AdvanceDays(1);
        return true;
    });

    /// <summary>Travels to port <paramref name="portId"/>, as <see cref="CareerState.Travel"/> rules, and
    /// saves when the zeppelin leaves. The trip, or null with no career open or a followed one (<see cref="Following"/>).</summary>
    public Trip? Travel(string portId)
    {
        if (Current is not { } state || Following)
        {
            return null;
        }

        var trip = state.Travel(portId);
        if (trip.Refusal == null)
        {
            Save();
        }

        return trip;
    }

    /// <summary>CONTINUE TRAVEL, as <see cref="CareerState.ContinueTravel"/> rules.</summary>
    public bool ContinueTravel() => Change(c => c.ContinueTravel());

    /// <summary>Sets the moored shipyard raising <paramref name="module"/> a level, as <see cref="Zeppelin.Upgrade"/> rules.</summary>
    public bool Upgrade(ZeppelinModule module) => Change(c => c.Zeppelin.Upgrade(module));

    /// <summary>Buys zeppelin class <paramref name="name"/> at the moored shipyard, as <see cref="Zeppelin.BuyClass"/> rules.</summary>
    public bool BuyZeppelinClass(string name) => Change(c => c.Zeppelin.BuyClass(name));

    /// <summary>Names the gang's zeppelin <paramref name="name"/>, as <see cref="Zeppelin.Rename"/> rules.</summary>
    public bool RenameZeppelin(string name) => Change(c => c.Zeppelin.Rename(name));

    /// <summary>Paints the gang's hull in faction <paramref name="id"/>'s livery, as <see cref="Zeppelin.PickLivery"/> rules.</summary>
    public bool PickZeppelinLivery(string id) => Change(c => c.Zeppelin.PickLivery(id));

    /// <summary>Paints the gang's hull in paint job <paramref name="name"/>, as <see cref="Zeppelin.PickPaint"/> rules.</summary>
    public bool PickZeppelinPaint(string name) => Change(c => c.Zeppelin.PickPaint(name));

    /// <summary>Puts a logo of the gang's choice on its hull, as <see cref="Zeppelin.PickLogo"/> rules. A co-op guest has no say in it.</summary>
    public bool PickZeppelinLogo(int? decal, byte[]? picture = null) => Change(c => c.Zeppelin.PickLogo(decal, picture));

    /// <summary>Strings strafe wires around the gang's hull at the moored shipyard, as <see cref="Zeppelin.BuyWires"/> rules.</summary>
    public bool BuyZeppelinWires() => Change(c => c.Zeppelin.BuyWires());

    /// <summary>Pays the moored shipyard to mend the wrecked gas cells, as <see cref="Zeppelin.RepairGasCells"/> rules.</summary>
    public bool RepairGasCells() => Change(c => c.Zeppelin.RepairGasCells());

    /// <summary>Puts the wrecked gas cells in the mechanic's queue, as <see cref="Workshop.QueueGasCells"/> rules.</summary>
    public bool QueueGasCells() => Change(c => c.Workshop.QueueGasCells());

    /// <summary>Passes the days to the next event, as <see cref="CareerState.SkipToNextEvent"/> rules.</summary>
    public void SkipToNextEvent() => Change(c => c.SkipToNextEvent());

    /// <summary>Sets the work of a refit visit to plane <paramref name="plane"/>, which found the career as
    /// <paramref name="entry"/> (a <see cref="Snapshot"/>), as <see cref="Workshop.QueueRefit"/> rules. A guest's visit sends
    /// its picks to the host instead, stamped with the copy it opened on. The copy then returns to the host's latest save.</summary>
    public bool CommitRefit(int plane, string entry)
    {
        if (Following && _visit is { Count: > 0 } visit && Relay is { } relay && Current is { Finished: false })
        {
            relay(CareerCoop.WriteRequest(Request(nameof(CommitRefit), plane) with { Text = string.Join('\n', visit.Select(CareerCoop.WriteRequest)) }));
            EndVisit();
            return true;
        }

        if (Following)
        {
            EndVisit();
            return false;
        }

        return Change(c => HasPlane(c, plane) && CareerStore.Deserialize(entry) is { } before && HasPlane(before, plane)
            && c.Workshop.QueueRefit(plane, before.Planes[plane]) > 0);
    }

    /// <summary>Takes offer <paramref name="id"/> as the active contract.</summary>
    public bool Accept(int id) => Change(c => c.Jobs.Accept(id) != null);

    /// <summary>Takes offer <paramref name="id"/> on <paramref name="terms"/>, as
    /// <see cref="Jobs.Accept(int, Negotiation)"/> rules.</summary>
    public bool Accept(int id, Negotiation terms) => Change(c => c.Jobs.Accept(id, terms) != null);

    /// <summary>Keeps <paramref name="grid"/> on the active contract's generated world, as <see cref="Jobs.KeepGrid"/> rules.</summary>
    public bool KeepGrid(Mech3.Generated.SavedGrid grid) => Change(c => c.Jobs.KeepGrid(grid));

    /// <summary>Drops the active contract, which pays nothing; a base defence dropped is conceded.</summary>
    public void Abandon() => Change(c => c.Jobs.AbandonContract());

    /// <summary>Takes the pending base defence as the active contract, as <see cref="Jobs.TakeDefence"/> rules.</summary>
    public bool TakeDefence() => Change(c => c.Jobs.TakeDefence() != null);

    /// <summary>Takes the pending event sortie as the active contract, as <see cref="Jobs.TakeEventSortie"/> rules (B16).</summary>
    public bool TakeEventSortie() => Change(c => c.Jobs.TakeEventSortie() != null);

    /// <summary>Repairs plane <paramref name="index"/> fully, as <see cref="Workshop.Repair"/> rules.</summary>
    public bool Repair(int index) => Change(c => HasPlane(c, index) && c.Workshop.Repair(index));

    /// <summary>Puts plane <paramref name="index"/> in the mechanic's queue, as <see cref="Workshop.QueueRepair"/> rules.</summary>
    public bool QueueRepair(int index) => Ask(Request(nameof(QueueRepair), index), c => HasPlane(c, index) && c.Workshop.QueueRepair(index));

    /// <summary>Moves plane <paramref name="index"/> one place up the mechanic's queue.</summary>
    public bool MoveRepairUp(int index) => Ask(Request(nameof(MoveRepairUp), index), c => HasPlane(c, index) && c.Workshop.MoveRepairUp(index));

    /// <summary>Moves plane <paramref name="index"/> to the front of the mechanic's queue.</summary>
    public bool MoveRepairFirst(int index) => Ask(Request(nameof(MoveRepairFirst), index), c => HasPlane(c, index) && c.Workshop.MoveRepairFirst(index));

    /// <summary>Queues every plane the mechanic's queue takes, as <see cref="Workshop.QueueAllRepairs"/> rules.</summary>
    public bool QueueAllRepairs() => Ask(Request(nameof(QueueAllRepairs)), c => c.Workshop.QueueAllRepairs() > 0);

    /// <summary>Takes plane <paramref name="index"/> out of the mechanic's queue.</summary>
    public bool UnqueueRepair(int index) => Ask(Request(nameof(UnqueueRepair), index), c => HasPlane(c, index) && c.Workshop.UnqueueRepair(index));

    /// <summary>Applies the result of the sortie flown for <paramref name="flown"/> and saves at once.
    /// It applies only while <paramref name="flown"/> is still the active contract, which the apply
    /// closes, so a second delivery of one ending changes nothing. Null when refused.</summary>
    public SortieOutcome? CompleteSortie(Contract flown, SortieResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (Current is not { } state || flown == null || state.Jobs.ActiveContract != flown)
        {
            return null;
        }

        var outcome = state.CompleteSortie(result, StockFit);
        Save();
        return outcome;
    }

    /// <summary>Applies a flown Legends mission's <paramref name="result"/> to the running act and saves at once
    /// (<see cref="CareerState.CompleteLegendsMission"/>). Null, saving nothing, when no act runs.</summary>
    public LegendsResult? CompleteLegends(SortieResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (Current?.CompleteLegendsMission(result.PrimaryMet, result.Objectives, result) is not { } outcome)
        {
            return null;
        }

        Save();
        return outcome;
    }

    /// <summary>Buys <paramref name="packages"/> packages of <paramref name="line"/> into the hold.</summary>
    public bool BuyRounds(AmmoLine line, int packages) =>
        Ask(Request(nameof(BuyRounds), [.. Wire(line), packages]), c => c.Market.BuyRounds(line, packages));

    /// <summary>Buys <paramref name="racks"/> racks of <paramref name="weaponId"/> into the hold.</summary>
    public bool BuyRockets(string weaponId, int racks) =>
        Ask(Request(nameof(BuyRockets), racks) with { Text = weaponId }, c => c.Market.BuyRockets(weaponId, racks));

    /// <summary>Buys <paramref name="airframe"/> off the market in its <see cref="StockFit"/>, named by its stock type.</summary>
    public bool BuyAirframe(int airframe) => Change(c => c.Market.BuyAirframe(airframe, AirframeLabel(airframe), StockFit(airframe)) != null);

    /// <summary>Buys used offer <paramref name="index"/> off the market, the plane its line shows, named by its stock type.</summary>
    public bool BuyUsedPlane(int index) => Change(c => index >= 0 && index < c.Voyage.Shelf.Used.Count
        && c.Voyage.Shelf.Used[index].Airframe is var airframe && c.Market.BuyUsedPlane(index, AirframeLabel(airframe), StockFit(airframe)) != null);

    /// <summary>Buys the broker's deal of roll index <paramref name="index"/>, a plane named by its type.</summary>
    public bool BuyDeal(int index) => Ask(Request(nameof(BuyDeal), index), c => c.Broker.OpenDeal(index) is { } deal
        && c.Broker.BuyDeal(index, AirframeLabel(deal.Lot.Plane.Airframe), StockFit(deal.Lot.Plane.Airframe)));

    /// <summary>Buys the broker's tip numbered <paramref name="index"/> onto the port's board.</summary>
    public bool BuyTip(int index) => Ask(Request(nameof(BuyTip), index), c => c.Broker.BuyTip(index));

    /// <summary>Sells the broker the parts of order <paramref name="index"/>.</summary>
    public bool FillOrder(int index) => Ask(Request(nameof(FillOrder), index), c => c.Broker.FillOrder(index));

    /// <summary>Places a search request for <paramref name="lot"/> with the broker in port. A plane is never searched for,
    /// so its offer does not cross to a host.</summary>
    public bool Search(BrokerLot lot) =>
        Ask(Request(nameof(Search), [(int)lot.Goods, lot.Count, lot.Calibre, .. Wire(lot.Engine)]) with { Text = lot.Rocket },
            c => c.Broker.Search(lot));

    /// <summary>Buys <paramref name="count"/> guns of <paramref name="calibre"/> into the hold.</summary>
    public bool BuyGuns(int calibre, int count) => Ask(Request(nameof(BuyGuns), calibre, count), c => c.Market.BuyGuns(calibre, count));

    /// <summary>Buys <paramref name="count"/> of <paramref name="engine"/> into the hold.</summary>
    public bool BuyEngine(EngineStock engine, int count = 1) =>
        Ask(Request(nameof(BuyEngine), [.. Wire(engine), count]), c => c.Market.BuyEngine(engine, count));

    /// <summary>Sells <paramref name="packages"/> packages of <paramref name="line"/> out of the hold, the last a part-package.</summary>
    public bool SellRounds(AmmoLine line, int packages) =>
        Ask(Request(nameof(SellRounds), [.. Wire(line), packages]), c => c.Market.SellRounds(line, packages));

    /// <summary>Sells <paramref name="racks"/> racks of <paramref name="weaponId"/> out of the hold, the last a part-rack.</summary>
    public bool SellRockets(string weaponId, int racks) =>
        Ask(Request(nameof(SellRockets), racks) with { Text = weaponId }, c => c.Market.SellRockets(weaponId, racks));

    /// <summary>Sells <paramref name="count"/> loose guns out of the hold.</summary>
    public bool SellGuns(GunStock guns, int count) =>
        Ask(Request(nameof(SellGuns), [.. Wire(guns), count]), c => c.Market.SellGuns(guns, count));

    /// <summary>Sells <paramref name="count"/> loose engines out of the hold.</summary>
    public bool SellEngine(EngineStock engine, int count = 1) =>
        Ask(Request(nameof(SellEngine), [.. Wire(engine), count]), c => c.Market.SellEngine(engine, count));

    /// <summary>Sells plane <paramref name="index"/>, as <see cref="Market.SellPlane"/> rules.</summary>
    public bool SellPlane(int index) => Change(c => c.Market.SellPlane(index));

    /// <summary>Fits <paramref name="engine"/> from the hold to plane <paramref name="plane"/>, null
    /// taking its engine off, as <see cref="Workshop.FitEngine"/> rules.</summary>
    public bool FitEngine(int plane, EngineStock? engine) => Fit(c => HasPlane(c, plane) && c.Workshop.FitEngine(plane, engine),
        _ => Request(nameof(FitEngine), engine is { } fitted ? [plane, .. Wire(fitted)] : [plane]));

    /// <summary>Mounts <paramref name="gun"/> in a slot of plane <paramref name="plane"/>, as <see cref="Workshop.FitGun"/> rules.</summary>
    public bool FitGun(int plane, int slot, GunChoice gun, bool damaged) => Fit(c => HasPlane(c, plane) && c.Workshop.FitGun(plane, slot, gun, damaged),
        _ => Request(nameof(FitGun), plane, slot, gun.Calibre ?? -1, gun.Twin ? 1 : 0, damaged ? 1 : 0));

    /// <summary>Takes every gun and the engine off plane <paramref name="plane"/> into the hold, as <see cref="Workshop.Strip"/> rules.</summary>
    public bool StripPlane(int plane) => Ask(Request(nameof(StripPlane), plane), c => HasPlane(c, plane) && c.Workshop.Strip(plane));

    /// <summary>Sets a zone's armour presses on plane <paramref name="plane"/>, as <see cref="Workshop.FitArmour"/> rules.</summary>
    public bool FitArmour(int plane, ArmourZone zone, int presses) => Fit(c => HasPlane(c, plane) && c.Workshop.FitArmour(plane, zone, presses),
        _ => Request(nameof(FitArmour), plane, (int)zone, presses));

    /// <summary>Sets a wing's hardpoints on plane <paramref name="plane"/>, as <see cref="Workshop.FitHardpoints"/> rules.</summary>
    public bool FitHardpoints(int plane, int wing, int count) => Fit(c => HasPlane(c, plane) && c.Workshop.FitHardpoints(plane, wing, count),
        _ => Request(nameof(FitHardpoints), plane, wing, count));

    /// <summary>Renames plane <paramref name="plane"/>, as <see cref="Workshop.RenamePlane"/> rules.</summary>
    public bool RenamePlane(int plane, string name) => Fit(c => c.Workshop.RenamePlane(plane, name), _ => Request(nameof(RenamePlane), plane) with { Text = name });

    /// <summary>Repaints plane <paramref name="plane"/> through <paramref name="paint"/>, which answers whether it changed the
    /// build; the plane then flies that paint, not its shipped skins. Paint is free and takes no work hours. A host hears a
    /// guest's as the paint it left.</summary>
    public bool Repaint(int plane, Func<CustomPlaneDef, bool> paint) => Fit(c =>
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (!HasPlane(c, plane))
        {
            return false;
        }

        var build = c.Planes[plane].Build;
        var (paper, worn) = (HangarPaint.PaintOf(build), Decals(build));
        if (!paint(build))
        {
            return false;
        }

        // Another pattern loads three decals of its own, which is no pick of a decal.
        if (_visit != null && HangarPaint.PaintOf(build) == paper)
        {
            _picked[plane] = _picked.GetValueOrDefault(plane) | Decals(build).Select((now, slot) => now == worn[slot] ? 0 : 1 << slot).Sum();
        }

        c.Planes[plane].ShippedSkins = false;
        return true;
    }, c => Request(nameof(Repaint), [plane, .. Wire(c.Planes[plane].Build), _picked.GetValueOrDefault(plane)]));

    /// <summary>Copies plane <paramref name="plane"/>'s paint scheme onto the gang, as <see cref="Workshop.PaintGang"/> rules.</summary>
    public bool PaintGang(int plane) => Fit(c => HasPlane(c, plane) && c.Workshop.PaintGang(plane), _ => Request(nameof(PaintGang), plane));

    /// <summary>Spends the points of salvage item <paramref name="index"/>, sold at once when <paramref name="sell"/>,
    /// as <see cref="Spoils.PickSalvage"/> rules; a picked airframe is named by its stock type.</summary>
    public bool PickSalvage(int index, bool sell) =>
        Change(c => index >= 0 && index < c.Spoils.Salvage.Count && c.Spoils.PickSalvage(index, sell, AirframeLabel(c.Spoils.Salvage[index].Airframe)));

    /// <summary>Ends the salvage, the employer taking what is left.</summary>
    public void EndSalvage() => Change(c => c.Spoils.EndSalvage());

    /// <summary>Sells <paramref name="count"/> crates of <paramref name="kind"/> at the moored port, as <see cref="Market.SellCargo"/> rules.</summary>
    public bool SellCargo(GoodsKind kind, int count) => Ask(Request(nameof(SellCargo), (int)kind, count), c => c.Market.SellCargo(kind, count));

    /// <summary>Buys <paramref name="count"/> crates of <paramref name="kind"/> at the moored port, as <see cref="Market.BuyCargo"/> rules.</summary>
    public bool BuyCargo(GoodsKind kind, int count) => Ask(Request(nameof(BuyCargo), (int)kind, count), c => c.Market.BuyCargo(kind, count));

    /// <summary>Sells captured zeppelin <paramref name="index"/>, or ransoms it when <paramref name="ransom"/>.</summary>
    public bool SettleZeppelinPrize(int index, bool ransom) => Change(c => c.Spoils.SettleZeppelinPrize(index, ransom));

    /// <summary>Keeps captured zeppelin <paramref name="index"/> as the gang's hull, as <see cref="Spoils.KeepZeppelinPrize"/> rules.</summary>
    public bool KeepZeppelinPrize(int index) => Change(c => c.Spoils.KeepZeppelinPrize(index));

    /// <summary>Sells found plane <paramref name="found"/>, as <see cref="Spoils.SellFoundPlane"/> rules.</summary>
    public bool SellFoundPlane(int found) => Change(c => c.Spoils.SellFoundPlane(found));

    /// <summary>Keeps found plane <paramref name="found"/>, first selling gang plane <paramref name="sell"/>
    /// when given, as <see cref="Spoils.KeepFoundPlane"/> rules.</summary>
    public bool KeepFoundPlane(int found, int? sell = null) => Change(c => c.Spoils.KeepFoundPlane(found, sell));

    /// <summary>Ransoms captive <paramref name="index"/> at the moored port, as <see cref="Spoils.RansomCaptive"/> rules.</summary>
    public bool RansomCaptive(int index) => Ask(Request(nameof(RansomCaptive), index), c => c.Spoils.RansomCaptive(index));

    /// <summary>Enlists captive <paramref name="index"/>, as <see cref="Spoils.RecruitCaptive"/> rules.</summary>
    public bool RecruitCaptive(int index) => Ask(Request(nameof(RecruitCaptive), index), c => c.Spoils.RecruitCaptive(index) != null);

    /// <summary>Frees captive <paramref name="index"/>, as <see cref="Spoils.ReleaseCaptive"/> rules.</summary>
    public bool ReleaseCaptive(int index) => Ask(Request(nameof(ReleaseCaptive), index), c => c.Spoils.ReleaseCaptive(index));

    /// <summary>Asks after the letter of marque with <paramref name="faction"/>, as <see cref="Marque.Ask"/> rules.</summary>
    public bool AskLetter(string faction) => Change(c => c.Marque.Ask(faction));

    /// <summary>Answers the pending event with choice <paramref name="choice"/>, as <see cref="Jobs.AnswerEvent"/> rules.</summary>
    public bool AnswerEvent(int choice) => Change(c => c.Jobs.AnswerEvent(choice) != null);

    /// <summary>Signs <paramref name="mode"/> as the Articles, as <see cref="Hands.SetArticles"/> rules.</summary>
    public bool SetArticles(ArticlesMode mode) => Ask(Request(nameof(SetArticles), (int)mode), c =>
    {
        c.Hands.SetArticles(mode);
        return true;
    });

    /// <summary>The stock loadout's name for <paramref name="airframe"/>, or its node without stock loadouts.</summary>
    public string AirframeLabel(int airframe) =>
        StockFit(airframe)?.Display is { Length: > 0 } display ? display : StockAirframes.Node(airframe);

    /// <summary>The stock loadout of <paramref name="airframe"/>, which a starting, found or bought plane wears; null without stock loadouts.</summary>
    public LoadoutDef? StockFit(int airframe) => _stock.Value?.ForModel(StockAirframes.Node(airframe));

    /// <summary>Hires <paramref name="candidate"/> off the week's recruit pool, as <see cref="Hands.Hire"/> rules. A host
    /// hears it as the candidate's place in the pool.</summary>
    public bool Hire(CrewMember candidate) =>
        Ask(Request(nameof(Hire), Current?.Voyage.Recruits.Candidates.ToList().IndexOf(candidate) ?? -1), c => c.Hands.Hire(candidate) != null);

    /// <summary>Dismisses crew member <paramref name="id"/>; the captain is refused.</summary>
    public bool Fire(int id) => Ask(Request(nameof(Fire), id), c => c.Hands.Dismiss(id));

    /// <summary>Spends one of <paramref name="id"/>'s stat points on <paramref name="skill"/>, as <see cref="Hands.RaiseSkill"/> rules.
    /// A guest's request never raises the captain, who is the host's own.</summary>
    public bool RaiseSkill(int id, PilotSkill skill) => Ask(Request(nameof(RaiseSkill), id, (int)skill), c => c.Hands.RaiseSkill(id, skill));

    /// <summary>The Ammo Selection dropdown's word for <paramref name="kind"/>, or the kind's name
    /// without stock loadouts.</summary>
    public string AmmoLabel(AmmoKind kind) => _stock.Value?.Options.GunAmmo.ElementAtOrDefault((int)kind).Label ?? kind.ToString();

    /// <summary>The Ammo Selection dropdown's word for rocket <paramref name="weaponId"/>, the glidebomb's
    /// message 12141 for the career's bomb, which no dropdown offers, or else the id.</summary>
    public string RocketLabel(string weaponId) =>
        _stock.Value?.Options.PylonOrdnance.FirstOrDefault(o => o.Id == weaponId).Label
        ?? (weaponId == WeaponDefs.GlidebombId ? Lines.Text("career.glidebomb") : weaponId);

    /// <summary>Rocket <paramref name="weaponId"/>'s row in the Ammo Selection screen's rocket table, the index its langui
    /// strings take (<c>docs/formats/campaign-screens.md</c>). It is -1 where the table lacks it or none was read.</summary>
    public int RocketRow(string weaponId)
    {
        var table = _stock.Value?.Options.PylonOrdnance;
        for (int i = 0; table != null && i < table.Count; i++)
        {
            if (table[i].Id == weaponId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Writes the open career to its save.</summary>
    public void Save()
    {
        Saves++;
        // A guest's copy of its host's career never reaches this machine's careers.
        if (Current != null && !Following)
        {
            Current.FileHands();
            _store().Save(Current);
            _finished.Remove(Current.Name);
            _careers = null;
        }
    }

    /// <summary>The open career as save text, for <see cref="Restore"/>; null with none open.</summary>
    public string? Snapshot() => Current == null ? null : CareerStore.Serialize(Current);

    /// <summary>The open career as text that names each own decal as <paramref name="picture"/> does, its
    /// <see cref="DecalPixels.KeyOf"/> by default, and holds none; null with none open. A host's guests follow it.</summary>
    public string? KeyedSnapshot(Func<byte[], string?>? picture = null) => Current == null ? null : CareerStore.Serialize(Current, picture ?? DecalPixels.KeyOf);

    /// <summary>The open career as a sortie's restart puts it back (<see cref="Restore"/>), taken at launch. Null with none
    /// open or under options with no second chances, Ironman among them (phase 6 decision 21).</summary>
    public string? RestartSnapshot() => Current is { Options.SecondChances: true } ? Snapshot() : null;

    /// <summary>Saves the launch of <paramref name="order"/>, Legends mission <paramref name="legends"/>'s when given, under
    /// Ironman, before its world loads, as <see cref="Jobs.MarkLaunch(SortieOrder, int?)"/> rules. A quit or a crash from here on loads as a failed sortie.</summary>
    public bool MarkLaunch(SortieOrder order, int? legends = null) => Change(c => c.Jobs.MarkLaunch(order, legends));

    /// <summary>Gives up the running Legends act, as <see cref="Legends.GiveUp"/> rules.</summary>
    public bool GiveUpAct() => Change(c => c.Legends.GiveUp());

    /// <summary>Saves a Legends mission's launch under Ironman before its world loads (B11), as the contract's overload does.</summary>
    public bool MarkLaunch(int seq, Spec.CareerSortieSpec seats) => Change(c => c.Jobs.MarkLaunch(seq, seats));

    /// <summary>Drops the saved launch of a sortie whose world failed to build, so it never counts as flown.</summary>
    public void DropLaunch() => Change(c => c.Jobs.DropLaunch());

    /// <summary>Puts the open career back as <paramref name="snapshot"/> held it, and saves it. A followed copy returns to
    /// the host's latest save instead, which ends a guest's refit visit.</summary>
    public void Restore(string snapshot)
    {
        if (Following)
        {
            EndVisit();
            return;
        }

        Current = CareerStore.Deserialize(snapshot) ?? Current;
        Save();
    }

    /// <inheritdoc/>
    public void Discard()
    {
    }

    /// <summary>Applies each co-op guest's request in <paramref name="requests"/> (<see cref="CareerCoop.WriteRequest"/>) as
    /// this career's own press of that action does, its refusals included. The door hands over only guests' with leave
    /// (<see cref="CoopHostFlow.GuestActs"/>). One stamped on a copy older than this career (<see cref="CareerCoop.Stamp"/>)
    /// is refused: its indices may name other planes, recruits or captives. The guests' copy was
    /// written with <paramref name="picture"/>. Returns how many changed the career.</summary>
    public int ApplyGuests(IEnumerable<string> requests, Func<byte[], string?>? picture = null)
    {
        ArgumentNullException.ThrowIfNull(requests);
        return requests.Count(json => !Following && KeyedSnapshot(picture) is { } now
            && CareerCoop.ReadRequest(json) is { } request && request.Stamp == CareerCoop.Stamp(now) && Apply(request));
    }

    private static bool HasPlane(CareerState state, int plane) => plane >= 0 && plane < state.Planes.Count;

    // Each flattened stock type has one writer here and one reader below, so the argument order lives in one place.
    private static int[] Wire(AmmoLine line) => new[] { line.Calibre, (int)line.Kind };

    private static int[] Wire(GunStock guns) => new[] { guns.Calibre, guns.Damaged ? 1 : 0 };

    private static int[] Wire(EngineStock engine) => new[] { engine.Size, engine.Id, engine.Damaged ? 1 : 0 };

    // What a build wears in each decal slot, the stock decal and the own one over it.
    private static (int Stock, byte[]? Own)[] Decals(CustomPlaneDef build) =>
        [(build.NoseDecal, build.CustomDecals[0]), (build.TailDecal, build.CustomDecals[1]), (build.WingDecal, build.CustomDecals[2])];

    // A build's paint: the pattern, the three colours, their shades and the nose, tail and wing decals.
    private static int[] Wire(CustomPlaneDef build) =>
        [build.PaintPattern, .. build.PaintColours, .. build.PaintShades, build.NoseDecal, build.TailDecal, build.WingDecal];

    // The paint Wire wrote, from a, onto a build. A pattern the airframe may not wear, or a decal off the sheet, is refused;
    // colours and shades are held to their tables.
    private static bool Paint(CustomPlaneDef build, IReadOnlyList<int> a, int at)
    {
        const int slots = HangarPaintTables.Slots;
        if (at + 1 + (3 * slots) > a.Count || (a[at] != build.PaintPattern && !HangarPaint.WearablePatterns(build.Airframe).Contains(a[at]))
            || Enumerable.Range(at + 1 + (2 * slots), slots).Any(k => a[k] != CustomPlaneDef.KeepDecal && (a[k] < 0 || a[k] >= HangarPaintTables.DecalCount)))
        {
            return false;
        }

        // A guest sees a job's plane in its pattern, so only another pattern takes the job off.
        if (build.PaintPattern != a[at])
        {
            (build.PaintPattern, build.PaintJob) = (a[at], null);
        }

        for (int slot = 0; slot < slots; slot++)
        {
            build.SetPaintColour(slot, a[at + 1 + slot]);
            HangarPaint.SetShade(build, slot, a[at + 1 + slots + slot]);
        }

        // A guest may not have been sent a picture, so it stands until the guest picks a decal in its slot.
        int picked = at + 1 + (3 * slots) is var last && last < a.Count ? a[last] : 0;
        for (int slot = 0; slot < slots; slot++)
        {
            if ((picked & (1 << slot)) != 0)
            {
                build.CustomDecals[slot] = null;
            }
        }

        (build.NoseDecal, build.TailDecal, build.WingDecal) = (a[at + 1 + (2 * slots)], a[at + 2 + (2 * slots)], a[at + 3 + (2 * slots)]);
        return true;
    }

    private static AmmoLine? Ammo(IReadOnlyList<int> a, int at) =>
        Calibre(a, at) && Enum.IsDefined((AmmoKind)a[at + 1]) ? new AmmoLine(a[at], (AmmoKind)a[at + 1]) : null;

    private static GunStock? Guns(IReadOnlyList<int> a, int at) =>
        Calibre(a, at) && Flag(a, at + 1) ? new GunStock(a[at], a[at + 1] == 1) : null;

    private static EngineStock? Engine(IReadOnlyList<int> a, int at) =>
        at + 2 < a.Count && a[at] >= 0 && a[at] < EngineStock.Sizes && a[at + 1] >= 0 && a[at + 1] < HangarEconomy.EngineCostOffsets.Length
        && Flag(a, at + 2) ? new EngineStock(a[at], a[at + 1], a[at + 2] == 1) : null;

    private static bool Calibre(IReadOnlyList<int> a, int at) => at + 1 < a.Count && a[at] >= 0 && a[at] < HangarEconomy.GunTable.Length;

    private static bool Flag(IReadOnlyList<int> a, int at) => at < a.Count && a[at] is 0 or 1;

    private CareerRequest Request(string verb, params int[] args) => new(verb, args, Stamp: _followed);

    // A guest's request names one of the actions Ask sends, with the arguments that action wrote. Every value off the wire
    // is checked here first; the catch only backstops a rule that throws on a value these checks let through.
    private bool Apply(CareerRequest request)
    {
        var a = request.Args;
        int Arg(int i) => i < a.Count ? a[i] : -1;
        try
        {
            return request.Verb switch
            {
                nameof(QueueRepair) => QueueRepair(Arg(0)),
                nameof(MoveRepairUp) => MoveRepairUp(Arg(0)),
                nameof(MoveRepairFirst) => MoveRepairFirst(Arg(0)),
                nameof(QueueAllRepairs) => QueueAllRepairs(),
                nameof(UnqueueRepair) => UnqueueRepair(Arg(0)),
                nameof(StripPlane) => StripPlane(Arg(0)),
                nameof(BuyRounds) => Ammo(a, 0) is { } bought && BuyRounds(bought, Arg(2)),
                nameof(SellRounds) => Ammo(a, 0) is { } sold && SellRounds(sold, Arg(2)),
                nameof(BuyRockets) => request.Text is { } rocket && BuyRockets(rocket, Arg(0)),
                nameof(SellRockets) => request.Text is { } rack && SellRockets(rack, Arg(0)),
                nameof(BuyGuns) => Calibre(a, 0) && BuyGuns(Arg(0), Arg(1)),
                nameof(SellGuns) => Guns(a, 0) is { } guns && SellGuns(guns, Arg(2)),
                nameof(BuyEngine) => Engine(a, 0) is { } engine && BuyEngine(engine, Arg(3)),
                nameof(SellEngine) => Engine(a, 0) is { } spare && SellEngine(spare, Arg(3)),
                nameof(BuyCargo) => Enum.IsDefined((GoodsKind)Arg(0)) && BuyCargo((GoodsKind)Arg(0), Arg(1)),
                nameof(SellCargo) => Enum.IsDefined((GoodsKind)Arg(0)) && SellCargo((GoodsKind)Arg(0), Arg(1)),
                nameof(BuyDeal) => BuyDeal(Arg(0)),
                nameof(BuyTip) => BuyTip(Arg(0)),
                nameof(FillOrder) => FillOrder(Arg(0)),
                nameof(Search) => Enum.IsDefined((BrokerGoods)Arg(0)) && Calibre(a, 2) && Engine(a, 3) is { } sought
                    && Search(new BrokerLot((BrokerGoods)Arg(0), Arg(1), Arg(2), sought, request.Text)),
                nameof(Hire) => Current?.Voyage.Recruits.Candidates.ElementAtOrDefault(Arg(0)) is { } candidate && Hire(candidate),
                nameof(Fire) => Fire(Arg(0)),
                nameof(RaiseSkill) => Enum.IsDefined((PilotSkill)Arg(1)) && Arg(0) != Current?.Hands.Captain.Id && RaiseSkill(Arg(0), (PilotSkill)Arg(1)),
                nameof(SetArticles) => Enum.IsDefined((ArticlesMode)Arg(0)) && SetArticles((ArticlesMode)Arg(0)),
                nameof(RansomCaptive) => RansomCaptive(Arg(0)),
                nameof(RecruitCaptive) => RecruitCaptive(Arg(0)),
                nameof(ReleaseCaptive) => ReleaseCaptive(Arg(0)),
                nameof(CommitRefit) => Refit(Arg(0), request.Text),
                _ => false,
            };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // No garbled request may throw out of the host's frame.
            return false;
        }
    }

    // A guest's refit visit: its picks replayed in order on the visited plane, then booked as the host's own BOOK THE WORK
    // is. One refused pick, or one that throws, puts the career back as the visit found it.
    private bool Refit(int plane, string? picks)
    {
        if (picks == null || Snapshot() is not { } entry)
        {
            return false;
        }

        bool fitted;
        try
        {
            fitted = picks.Split('\n').All(line => CareerCoop.ReadRequest(line) is { Args: [var on, ..] } pick && on == plane && Pick(pick));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            fitted = false;
        }

        if (!fitted)
        {
            Restore(entry);
            return false;
        }

        // A visit of paint or a name alone books no hours, as at the host's own table.
        _ = CommitRefit(plane, entry);
        return true;
    }

    // One pick of a guest's refit visit, through the action of its name; Wire's flattenings are read back as Apply reads them.
    // A wing is 0 or 1, and a name holds only what the name box takes.
    private bool Pick(CareerRequest pick)
    {
        var a = pick.Args;
        int Arg(int i) => i < a.Count ? a[i] : -1;
        return pick.Verb switch
        {
            nameof(FitEngine) => a.Count == 1 ? FitEngine(Arg(0), null) : Engine(a, 1) is { } engine && FitEngine(Arg(0), engine),
            nameof(FitGun) => Flag(a, 3) && Flag(a, 4) && (Arg(2) == -1 || Calibre(a, 2))
                && FitGun(Arg(0), Arg(1), new GunChoice(Arg(2) == -1 ? null : Arg(2), a[3] == 1), a[4] == 1),
            nameof(FitArmour) => Enum.IsDefined((ArmourZone)Arg(1)) && FitArmour(Arg(0), (ArmourZone)Arg(1), Arg(2)),
            nameof(FitHardpoints) => Flag(a, 1) && FitHardpoints(Arg(0), Arg(1), Arg(2)),
            nameof(RenamePlane) => pick.Text is { } name && name.All(HangarFeature.AcceptsNameChar) && RenamePlane(Arg(0), name),
            nameof(Repaint) => Repaint(Arg(0), b => Paint(b, a, 1)),
            nameof(PaintGang) => PaintGang(Arg(0)),
            _ => false,
        };
    }

    // A refit pick. A guest's visit fits its own copy, each pick kept for the host, which books them as one request at
    // BOOK THE WORK (CommitRefit). A followed copy without a visit refuses it.
    private bool Fit(Func<CareerState, bool> action, Func<CareerState, CareerRequest> request)
    {
        if (!Following)
        {
            return Change(action);
        }

        if (_visit is not { } visit || Relay == null || Current is not { Finished: false } state || !action(state))
        {
            return false;
        }

        // A name or a paint pick stands for the whole of it, so a run of them keeps the last.
        var pick = request(state);
        if (visit.Count > 0 && visit[^1].Verb == pick.Verb && pick.Verb is nameof(RenamePlane) or nameof(Repaint))
        {
            visit[^1] = pick;
        }
        else
        {
            visit.Add(pick);
        }

        Save();
        return true;
    }

    // Ends a guest's open refit visit, the copy back on the host's latest save. With none open the copy is already the host's.
    private void EndVisit()
    {
        if (_visit == null)
        {
            return;
        }

        _visit = null;
        if (_hostSave != null)
        {
            _ = Follow(_hostSave, _hostPictures);
        }
    }

    // A followed career's action goes to its host as a request while the host allows guest actions. Otherwise it changes
    // this career as Change rules.
    private bool Ask(CareerRequest request, Func<CareerState, bool> action)
    {
        if (Following && Relay is { } relay && Current is { Finished: false })
        {
            relay(CareerCoop.WriteRequest(request));
            return true;
        }

        return Change(action);
    }

    // Every page action passes here, so a finished career refuses them all in one place (Over). So does a co-op guest's
    // copy of its host's, which it only browses.
    private bool Change(Func<CareerState, bool> action)
    {
        if (Current is not { Finished: false } || Following || !action(Current))
        {
            return false;
        }

        Save();
        return true;
    }

    private void Change(Action<CareerState> action)
    {
        if (Current is { Finished: false } && !Following)
        {
            action(Current);
            Save();
        }
    }
}
