using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's screens, remake-only and drawn on the open scrapbook as the join board is. They are
/// the gang roster, the bridge (the career's hub), the contract board, the hangar's repairs, the
/// port's ammunition shelf and the ledger. Every screen reads and acts through
/// <see cref="CareerFeature"/>, which saves after each change. FLY on a taken contract walks the
/// original briefing, flight check and ammo selection boards over a <see cref="CareerSortieDraft"/>.
/// Their last FLY MISSION leaves with the sortie's order. A flown sortie comes back to the debrief
/// on the original scrapbook spread, whose CONTINUE returns to the bridge.
/// </summary>
public sealed class OriginalCareerScreen : IOriginalScreenModule
{
    public const string GangRowPrefix = "CR_GANG_";
    public const string NameKey = "CR_E_NAME";
    public const string StartKey = "CR_START";
    public const string RosterBackKey = "CR_BACK";
    public const string ContractsKey = "CB_CONTRACTS";
    public const string HangarKey = "CB_HANGAR";
    public const string LedgerKey = "CB_LEDGER";
    public const string PortKey = "CB_PORT";
    public const string WaitKey = "CB_WAIT";
    public const string ScuttleKey = "CB_SCUTTLE";
    public const string BridgeBackKey = "CB_BACK";
    public const string OfferRowPrefix = "CC_OFFER_";
    public const string FlyKey = "CC_FLY";
    public const string AbandonKey = "CC_ABANDON";
    public const string PlaneRowPrefix = "CH_PLANE_";
    public const string ShelfRowPrefix = "CS_SHELF_";
    public const string PageBackKey = "CP_BACK";

    /// <summary>The scrapbook page every career screen is drawn on.</summary>
    public const string Background = "SB_BackGround.jpg";

    /// <summary>The <c>--menu=</c> aid value of the career screens (<see cref="Pose"/>).</summary>
    public const string Aid = "career";

    private const int ListedGangs = 8;
    private const int ListedEntries = 14;
    private const int ListedShelf = 16;
    private const int ListedRockets = 9;
    private const float FallbackPlaqueWidth = 162f;
    private const float FallbackPlaqueHeight = 28f;

    // The left page: a heading, then lines or list rows at one pitch. The right page: a heading,
    // its lines, and a plaque column down its lower half.
    private const float LeftX = 80f;
    private const float RightX = 440f;
    private const float HeadingY = 82f;
    private const float BodyTop = 130f;
    private const float LinePitch = 24f;
    private const float RowWidth = 300f;
    private const float RowHeight = 22f;
    private const float PlaqueX = 520f;
    private const float PlaqueTop = 260f;
    private const float PlaquePitch = 40f;
    private const float BoxWidth = 220f;
    private const float BoxHeight = 22f;

    private static readonly float HeadingFont = ChromeType.Size(ChromeSize.Heading);
    private static readonly float BodyFont = ChromeType.Size(ChromeSize.Body);
    private static readonly float SmallFont = ChromeType.Size(ChromeSize.Caption);
    private static readonly BoardTint Black = new(0, 0, 0);

    // The aid's gangs, the first the one its pages open.
    private static readonly string[] AidGangs = { "Sample Gang", "Second Gang" };

    private readonly CareerFeature _career;
    private readonly IOriginalScreenHost _host;
    private readonly BoardArt? _plaque;
    private readonly CampaignLayout _campaignLayout;
    private readonly Func<IReadOnlyList<int>> _captainPads;

    // The sortie FLY opened and its three boards, null outside them.
    private CareerSortieDraft? _sortie;
    private CareerBriefingPage? _briefing;
    private CareerFlightCheckPage? _check;
    private CareerAmmoPage? _ammo;

    // The flown sortie's debrief, null until a sortie lands on it.
    private CareerDebriefPage? _debrief;

    // The new gang's name as typed so far.
    private string _draft = string.Empty;

    /// <summary>The career screens over <paramref name="career"/>, drawn with
    /// <paramref name="layout"/>'s paper plaque strip, calling back into <paramref name="host"/>.
    /// A sortie's captain flies on <paramref name="captainPads"/>, none by default.</summary>
    public OriginalCareerScreen(CareerFeature career, MenuLayout layout, IOriginalScreenHost host, Func<IReadOnlyList<int>>? captainPads = null)
    {
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        ArgumentNullException.ThrowIfNull(layout);
        var plaqueRow = layout.Screen("FlightCheck")?.Widget("FC_B_CHANGEPLANE");
        _plaque = plaqueRow is { Art.Count: > 0 }
            ? new BoardArt(BoardArtLibrary.Ui, plaqueRow.Art[0], plaqueRow.Frames)
            : null;
        _campaignLayout = CampaignLayout.Over(layout);
        _captainPads = captainPads ?? (() => Array.Empty<int>());
    }

    /// <summary>The new gang's name as typed so far.</summary>
    public string Draft => _draft;

    /// <summary>The campaign board a sortie screen wears, which picks its palette; null elsewhere.</summary>
    public CampaignScreen? Board => Page?.Screen;

    /// <summary>The sortie being readied, null outside its three boards.</summary>
    public CareerSortieDraft? Sortie => _sortie;

    /// <summary>Whether seat 0's typed characters feed the name box.</summary>
    internal bool CapturingText =>
        _host.Screen == OriginalScreen.CareerRoster && !_host.DialogOpen && _host.FocusedKey == NameKey;

    /// <summary>The open drop-down on the ammo board, or null.</summary>
    internal CampaignCombo? OpenCombo =>
        Page is { } page && !_host.DialogOpen && _host.FocusedRow is >= 0 and var focus && focus < page.RowCount
            && page.Combo(focus) is { Open: true } combo ? combo : null;

    // The sortie board showing, or null on the scrapbook screens.
    private ICampaignPage? Page => _host.Screen switch
    {
        OriginalScreen.CareerBriefing => _briefing,
        OriginalScreen.CareerFlightCheck => _check,
        OriginalScreen.CareerAmmo => _ammo,
        OriginalScreen.CareerDebrief => _debrief,
        _ => null,
    };

    /// <summary>Whether <paramref name="aid"/> is a <c>--menu=career[:page]</c> value, whose career
    /// store must be a scratch one.</summary>
    public static bool IsAid(string? aid) => aid == Aid || (aid?.StartsWith(Aid + ":", StringComparison.Ordinal) ?? false);

    /// <summary>Opens the gang roster, the career's door from the main menu.</summary>
    public void Open()
    {
        _career.Close();
        _draft = string.Empty;
        _host.Open(OriginalScreen.CareerRoster);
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

        _debrief = new CareerDebriefPage(state, debrief.Contract, debrief.Ending, debrief.Outcome, _campaignLayout, RoundsName, _career.RocketLabel);
        _host.Open(OriginalScreen.CareerDebrief);
        return true;
    }

    /// <summary>Poses the <c>--menu=career[:page]</c> aid on the launcher's scratch store. The roster
    /// shows two gangs and a typed name. The other pages open the first gang: its bridge with a
    /// contract taken, its hangar with a plane damaged, its ledger past payday. The debrief shows a
    /// fixed strike result.</summary>
    public bool Pose(string aid)
    {
        if (!IsAid(aid))
        {
            return false;
        }

        string page = aid.Length > Aid.Length ? aid[(Aid.Length + 1)..] : "roster";
        if (_career.Careers.Count == 0)
        {
            _career.Start(AidGangs[1]);
            _career.Start(AidGangs[0]);
        }

        _career.Open(AidGangs[0]);
        var state = _career.Current!;
        switch (page)
        {
            case "bridge":
                state.Accept(state.Board.Offers[0].Id);
                _host.Open(OriginalScreen.CareerBridge);
                break;
            case "contracts":
                _host.Open(OriginalScreen.CareerContracts);
                break;
            case "hangar":
                state.Planes[0].Damage(ArmourZone.Nose, 3);
                state.Planes[0].DamagedParts = PlaneInstance.GunPart(0);
                _host.Open(OriginalScreen.CareerHangar);
                break;
            case "port":
                // A lot of each calibre's slug already in the hold, so both pages show stock.
                foreach (var gun in state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().Distinct())
                {
                    _career.BuyRounds(new AmmoLine(gun, AmmoKind.Slug), 1);
                }

                _host.Open(OriginalScreen.CareerPort);
                break;
            case "ledger":
                state.AdvanceDays(CareerTunes.DaysPerWeek + 1);

                _host.Open(OriginalScreen.CareerLedger);
                break;
            case "briefing":
            case "flightcheck":
            case "ammo":
                // A strike, so the map carries pins. AP rounds and rockets in the hold, so the ammo
                // board offers a specialist pick beside slug.
                state.Accept((state.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike) ?? state.Board.Offers[0]).Id);
                foreach (var gun in state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().Distinct())
                {
                    state.Hold.AddRounds(new AmmoLine(gun, AmmoKind.ArmourPiercing), 1000);
                }

                state.Hold.AddRockets(CSVM.Flight.Weapons.Loadout.StockOrdnance, 40);
                OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                if (page != "briefing")
                {
                    _host.Open(OriginalScreen.CareerFlightCheck);
                }

                if (page == "ammo")
                {
                    _host.Open(OriginalScreen.CareerAmmo);
                }

                break;
            case "debrief":
                PoseDebrief(state);
                break;
            default:
                Open();
                _draft = "New Gang";
                break;
        }

        return true;
    }

    /// <inheritdoc/>
    public bool Owns(OriginalScreen screen) => screen is OriginalScreen.CareerRoster or OriginalScreen.CareerBridge
        or OriginalScreen.CareerContracts or OriginalScreen.CareerHangar or OriginalScreen.CareerLedger or OriginalScreen.CareerPort
        or OriginalScreen.CareerBriefing or OriginalScreen.CareerFlightCheck or OriginalScreen.CareerAmmo
        or OriginalScreen.CareerDebrief;

    /// <inheritdoc/>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Page is { } page)
        {
            OriginalWidgets.PageRows(page, OpenCombo, row => page.Focusable(row) && RowLive(page, row), _campaignLayout, _host.Measure, rows);
            return;
        }

        var state = _career.Current;
        switch (_host.Screen)
        {
            case OriginalScreen.CareerRoster:
                var gangs = _career.Careers.Take(ListedGangs).ToList();
                for (int i = 0; i < gangs.Count; i++)
                {
                    rows.Add(ListRow(GangRowPrefix, i, gangs[i], LeftX, BodyTop + (i * LinePitch)));
                }

                rows.Add(new OriginalRow(NameKey, _draft, OriginalRowKind.TextField, RightX, BodyTop + LinePitch,
                    BoxWidth, BoxHeight, true, 0, null));
                rows.Add(Plaque(StartKey, "START", 0, _career.NameRefusal(_draft) == null));
                rows.Add(Plaque(RosterBackKey, "BACK", 4));
                break;
            case OriginalScreen.CareerBridge when state != null:
                rows.Add(Plaque(ContractsKey, "CONTRACTS", -1));
                rows.Add(Plaque(HangarKey, "HANGAR", 0));
                rows.Add(Plaque(PortKey, "PORT", 1));
                rows.Add(Plaque(LedgerKey, "LEDGER", 2));
                rows.Add(Plaque(WaitKey, "WAIT A DAY", 3));
                rows.Add(Plaque(ScuttleKey, "SCUTTLE", 4));
                rows.Add(Plaque(BridgeBackKey, "MAIN MENU", 5));
                break;
            case OriginalScreen.CareerContracts when state != null:
                for (int i = 0; i < state.Board.Offers.Count; i++)
                {
                    rows.Add(ListRow(OfferRowPrefix, i, OfferHead(state.Board.Offers[i]), LeftX, BodyTop + (i * LinePitch * 2f),
                        state.ActiveContract == null));
                }

                rows.Add(Plaque(FlyKey, "FLY", 2, state.ActiveContract != null && state.AnyPlaneCanFly));
                rows.Add(Plaque(AbandonKey, "ABANDON", 3, state.ActiveContract != null));
                rows.Add(Plaque(PageBackKey, "BACK", 4));
                break;
            case OriginalScreen.CareerHangar when state != null:
                for (int i = 0; i < state.Planes.Count; i++)
                {
                    rows.Add(ListRow(PlaneRowPrefix, i, state.Planes[i].Build.Name, LeftX, BodyTop + (i * LinePitch * 3f),
                        state.Planes[i].NeedsRepair));
                }

                rows.Add(Plaque(PageBackKey, "BACK", 4));
                break;
            case OriginalScreen.CareerLedger when state != null:
                rows.Add(Plaque(PageBackKey, "BACK", 4));
                break;
            case OriginalScreen.CareerPort when state != null:
                // Rounds down the left page, rockets down the right, packed at the row height so four
                // calibres' sixteen lines fit.
                var shelf = ShelfLines(state);
                int rounds = shelf.Count(s => s.Rounds != null);
                for (int i = 0; i < shelf.Count; i++)
                {
                    bool left = i < rounds;
                    rows.Add(ListRow(ShelfRowPrefix, i, ShelfText(state, shelf[i]), left ? LeftX : RightX,
                        BodyTop + LinePitch + ((left ? i : i - rounds) * RowHeight), Price(state, shelf[i]) <= state.Ledger.Cash));
                }

                rows.Add(Plaque(PageBackKey, "BACK", 4));
                break;
        }
    }

    /// <inheritdoc/>
    public void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (OpenCombo is { } combo && CampaignBoards.ComboWindow(combo) is { } open)
        {
            lists.Add(new OriginalList(OriginalWidgets.EntryKeyPrefix + "LIST", open, top => combo.ScrollTo(top)));
        }
    }

    /// <inheritdoc/>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Page is not { } page || _host.DialogOpen || focus < 0 || focus >= rows.Count || rows[focus].Kind != OriginalRowKind.Dropdown)
        {
            return false;
        }

        page.Step(focus, direction);
        return true;
    }

    /// <inheritdoc/>
    public bool CloseDropdown() => OpenCombo is { } combo && combo.Collapse();

    /// <inheritdoc/>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Page is { } page)
        {
            return ActivateSortie(page, row);
        }

        if (OriginalWidgets.Indexed(row.Key, GangRowPrefix) is { } gang)
        {
            if (gang < _career.Careers.Count && _career.Open(_career.Careers[gang]))
            {
                _host.Open(OriginalScreen.CareerBridge);
            }

            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, OfferRowPrefix) is { } offer && _career.Current is { } withBoard)
        {
            if (offer < withBoard.Board.Offers.Count)
            {
                _career.Accept(withBoard.Board.Offers[offer].Id);
            }

            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, ShelfRowPrefix) is { } item && _career.Current is { } withShelf)
        {
            var lines = ShelfLines(withShelf);
            if (item < lines.Count)
            {
                _ = lines[item].Rounds is { } line ? _career.BuyRounds(line, 1) : _career.BuyRockets(lines[item].Rocket!, 1);
            }

            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, PlaneRowPrefix) is { } plane)
        {
            _career.Repair(plane);
            return null;
        }

        switch (row.Key)
        {
            case StartKey:
                if (_career.Start(_draft))
                {
                    _draft = string.Empty;
                    _host.Open(OriginalScreen.CareerBridge);
                }

                break;
            case RosterBackKey:
            case BridgeBackKey:
                _career.Close();
                _host.Open(OriginalScreen.TopLevel);
                break;
            case ContractsKey:
                _host.Open(OriginalScreen.CareerContracts);
                break;
            case HangarKey:
                _host.Open(OriginalScreen.CareerHangar);
                break;
            case LedgerKey:
                _host.Open(OriginalScreen.CareerLedger);
                break;
            case PortKey:
                _host.Open(OriginalScreen.CareerPort);
                break;
            case WaitKey:
                _career.Wait();
                break;
            case ScuttleKey:
                AskScuttle();
                break;
            case AbandonKey:
                _career.Abandon();
                break;
            case FlyKey:
                OpenSortie(CareerSortieDraft.Open(_career, _host.Data));
                break;
            case PageBackKey:
                _host.Open(OriginalScreen.CareerBridge);
                break;
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Back()
    {
        switch (_host.Screen)
        {
            case OriginalScreen.CareerRoster:
            case OriginalScreen.CareerBridge:
                _career.Close();
                _host.Open(OriginalScreen.TopLevel);
                break;
            case OriginalScreen.CareerBriefing:
                _host.Open(OriginalScreen.CareerContracts);
                break;
            case OriginalScreen.CareerFlightCheck:
                _host.Open(OriginalScreen.CareerBriefing);
                break;
            case OriginalScreen.CareerAmmo:
                if (!_ammo!.Back())
                {
                    _ammo.Discard();
                    _host.Open(OriginalScreen.CareerFlightCheck);
                }

                break;
            default:
                _host.Open(OriginalScreen.CareerBridge);
                break;
        }

        return true;
    }

    /// <inheritdoc/>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Page is { } page)
        {
            ComposeSortie(page, rows, focus, layers);
            return;
        }

        layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, Background), 0f, 0f));
        var state = _career.Current;
        switch (_host.Screen)
        {
            case OriginalScreen.CareerRoster:
                ComposeRoster(layers);
                break;
            case OriginalScreen.CareerBridge when state != null:
                ComposeBridge(state, layers);
                break;
            case OriginalScreen.CareerContracts when state != null:
                ComposeContracts(state, layers);
                break;
            case OriginalScreen.CareerHangar when state != null:
                ComposeHangar(state, layers);
                break;
            case OriginalScreen.CareerLedger when state != null:
                ComposeLedger(state, layers);
                break;
            case OriginalScreen.CareerPort when state != null:
                ComposePort(state, layers);
                break;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            bool on = i == focus && !_host.DialogOpen;
            switch (row.Kind)
            {
                case OriginalRowKind.TextField:
                    ComposeBox(row, on, layers);
                    break;
                case OriginalRowKind.ListRow:
                    ComposeListRow(row, on, layers);
                    break;
                default:
                    _host.ComposeGenericRow(row, on, i == _host.PressedRow, i, layers);
                    break;
            }
        }
    }

    /// <summary>Typed characters and Backspace into the name box.</summary>
    internal bool TypeText(MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (!CapturingText || (commands.Typed.Length == 0 && !commands.Erase))
        {
            return false;
        }

        foreach (char c in commands.Typed)
        {
            if (c is >= ' ' and < (char)127 && _draft.Length < CareerFeature.NameLimit)
            {
                _draft += c;
            }
        }

        if (commands.Erase && _draft.Length > 0)
        {
            _draft = _draft[..^1];
        }

        return true;
    }

    private static string Money(int amount) =>
        string.Format(CultureInfo.InvariantCulture, amount < 0 ? "-${0:N0}" : "${0:N0}", Math.Abs((long)amount));

    // A ledger category as words: DebtPayment reads "Debt payment".
    private static string Words(LedgerCategory category) => string.Concat(category.ToString()
        .Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    // An offer in two lines, the job and fee then its terms, so neither crosses the book's gutter.
    private static string OfferHead(Contract c) => string.Format(
        CultureInfo.InvariantCulture, "{0} {1}  {2}", c.Job == JobType.Patrol ? "PATROL" : "STRIKE", new string('*', c.Threat), Money(c.Fee));

    private static string OfferTerms(Contract c) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, until day {1}", c.Employer, c.ExpiresOn);

    private static string OfferText(Contract c) => OfferHead(c) + "  " + OfferTerms(c);

    // A plane's state in two lines, its armour and parts then the repair quote.
    private static (string State, string Repair) PlaneText(PlaneInstance plane, CareerTunes tunes)
    {
        int armour = Enum.GetValues<ArmourZone>().Sum(plane.ZoneArmour);
        int capacity = Enum.GetValues<ArmourZone>().Sum(plane.ZoneCapacity);
        var quote = plane.QuoteRepair(tunes);
        string parts = plane.DamagedParts == PlaneParts.None
            ? "guns and engine sound"
            : "damaged: " + plane.DamagedParts.ToString().Replace("Gun", "gun ", StringComparison.Ordinal).Replace("Engine", "engine", StringComparison.Ordinal);
        string repair = quote.IsNothing
            ? "nothing to repair"
            : string.Format(CultureInfo.InvariantCulture, "repair {0}, {1} day(s)", Money(quote.Cost), quote.Days);
        return (string.Format(CultureInfo.InvariantCulture, "armour {0}/{1}, {2}", armour, capacity, parts), repair);
    }

    private static void Line(BoardLayers layers, string text, float x, float y, float size, BoardInk ink, bool bold = false) =>
        layers.Lines.Add(new BoardLine(text, x, y, 0f, size, ink, Bold: bold));

    // What the port offers this gang: slug for every calibre its planes mount, the week's
    // specialist rounds in those calibres, then the week's rockets. Each list is capped to its page.
    private static List<(AmmoLine? Rounds, string? Rocket)> ShelfLines(CareerState state)
    {
        var calibres = state.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().ToHashSet();
        var rounds = calibres.Select(c => new AmmoLine(c, AmmoKind.Slug))
            .Concat(state.Shelf.SpecialistStock.Where(p => p.Value >= PortShelf.RoundsPerLot && calibres.Contains(p.Key.Calibre)).Select(p => p.Key))
            .OrderBy(l => l.Calibre).ThenBy(l => l.Kind)
            .Select(l => ((AmmoLine?)l, (string?)null));
        var rockets = state.Shelf.RocketStock.Where(p => p.Value > 0).Select(p => ((AmmoLine?)null, (string?)p.Key));
        return rounds.Take(ListedShelf).Concat(rockets.Take(ListedRockets)).ToList();
    }

    private static int Price(CareerState state, (AmmoLine? Rounds, string? Rocket) item) =>
        item.Rounds is { } line ? PortShelf.LotPrice(line, state.Tunes) : state.Tunes.RocketPrice(item.Rocket!);

    private void ComposeRoster(BoardLayers layers)
    {
        Line(layers, "THE GANGS", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (_career.Careers.Count == 0)
        {
            Line(layers, "No gang flies yet.", LeftX, BodyTop, BodyFont, BoardInk.Detail);
        }

        Line(layers, "A NEW GANG", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "Name the gang:", RightX, BodyTop, SmallFont, BoardInk.Detail);
        if (_draft.Length > 0 && _career.NameRefusal(_draft) is { } refusal)
        {
            Line(layers, refusal, RightX, BodyTop + (LinePitch * 2.5f), SmallFont, BoardInk.Detail);
        }
    }

    private void ComposeBridge(CareerState state, BoardLayers layers)
    {
        Line(layers, state.Name.ToUpperInvariant(), LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var lines = new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Day {0}, week {1}", state.Day, state.Week + 1),
            "Cash " + Money(state.Ledger.Cash),
            "Debt " + Money(state.Ledger.Debt),
            string.Format(CultureInfo.InvariantCulture, "Next payday: day {0}", state.NextPayday),
            state.ActiveContract is { } active ? "Contract: " + OfferHead(active) : "No contract taken",
        };
        if (state.ActiveContract is { } terms)
        {
            lines.Add(OfferTerms(terms));
        }

        lines.Add(string.Empty);
        lines.AddRange(state.Planes.Select(p => p.Build.Name + (p.CanFly ? (p.NeedsRepair ? ", damaged" : ", ready") : ", grounded")));
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], LeftX, BodyTop + (i * LinePitch), BodyFont, BoardInk.Row);
        }

        Line(layers, "THE BRIDGE", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
    }

    private void ComposeContracts(CareerState state, BoardLayers layers)
    {
        Line(layers, "CONTRACT BOARD", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        for (int i = 0; i < state.Board.Offers.Count; i++)
        {
            Line(layers, OfferTerms(state.Board.Offers[i]), LeftX, BodyTop + (i * LinePitch * 2f) + LinePitch, SmallFont, BoardInk.Detail);
        }

        Line(layers, "THE JOB", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        string job = state.ActiveContract is { } active ? OfferText(active) : "Take a job from the board.";
        Line(layers, job, RightX, BodyTop, SmallFont, BoardInk.Row);
        if (state.ActiveContract != null && !state.AnyPlaneCanFly)
        {
            Line(layers, "No plane is fit to fly. Repair one in the hangar.", RightX, BodyTop + LinePitch, SmallFont, BoardInk.Detail);
        }
    }

    private void ComposeHangar(CareerState state, BoardLayers layers)
    {
        Line(layers, "THE HANGAR", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            var (planeState, repair) = PlaneText(state.Planes[i], state.Tunes);
            float y = BodyTop + (i * LinePitch * 3f) + LinePitch;
            Line(layers, planeState, LeftX, y, SmallFont, BoardInk.Detail);
            Line(layers, repair, LeftX, y + (LinePitch * 0.8f), SmallFont, BoardInk.Detail);
        }

        ComposeHold(state, layers, BodyTop);
    }

    private void ComposePort(CareerState state, BoardLayers layers)
    {
        Line(layers, "THE PORT", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "Gun rounds, by the hundred.", LeftX, BodyTop, SmallFont, BoardInk.Detail);
        Line(layers, "ROCKETS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        string rockets = ShelfLines(state).Any(s => s.Rocket != null) ? "Cash " : "None in stock until payday. Cash ";
        Line(layers, rockets + Money(state.Ledger.Cash), RightX, BodyTop, SmallFont, BoardInk.Detail);
    }

    // The hold's contents on the right page from y, a heading and one line a stock.
    private void ComposeHold(CareerState state, BoardLayers layers, float y)
    {
        Line(layers, "THE HOLD", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var stock = state.Hold.Rounds
            .Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, RoundsName(p.Key)))
            .Concat(state.Hold.Rockets.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, _career.RocketLabel(p.Key))))
            .DefaultIfEmpty("Empty. Slug rounds are free at the port.")
            .Take(ListedEntries)
            .ToList();
        for (int i = 0; i < stock.Count; i++)
        {
            Line(layers, stock[i], RightX, y + (i * LinePitch * 0.8f), SmallFont, BoardInk.Row);
        }
    }

    private string ShelfText(CareerState state, (AmmoLine? Rounds, string? Rocket) item)
    {
        int price = Price(state, item);
        string cost = price == 0 ? "free" : Money(price);
        return item.Rounds is { } line
            ? string.Format(CultureInfo.InvariantCulture, "{0}  {1}", RoundsName(line), cost)
                + (line.Kind == AmmoKind.Slug
                    ? string.Format(CultureInfo.InvariantCulture, ", {0} held", state.Hold.RoundsOf(line))
                    : string.Format(CultureInfo.InvariantCulture, ", {0} left", state.Shelf.LotsOf(line)))
            : string.Format(CultureInfo.InvariantCulture, "{0}  {1}, {2} left", _career.RocketLabel(item.Rocket!), cost, state.Shelf.RocketsOf(item.Rocket!));
    }

    private string RoundsName(AmmoLine line) =>
        string.Format(CultureInfo.InvariantCulture, ".{0} {1}", (line.Calibre + 3) * 10, _career.AmmoLabel(line.Kind));

    private void ComposeLedger(CareerState state, BoardLayers layers)
    {
        Line(layers, "THE LEDGER", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var recent = state.Ledger.Entries.Reverse().Take(ListedEntries).ToList();
        for (int i = 0; i < recent.Count; i++)
        {
            var e = recent[i];
            string amount = e.Cash != 0 ? Money(e.Cash) : "debt " + Money(e.Debt);
            Line(layers, string.Format(CultureInfo.InvariantCulture, "day {0}  {1}  {2}", e.Day, Words(e.Category), amount),
                LeftX, BodyTop + (i * LinePitch * 0.8f), SmallFont, BoardInk.Row);
        }

        Line(layers, "THIS WEEK", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        int weekStart = state.Week * CareerTunes.DaysPerWeek;
        var week = state.Ledger.Entries.Where(e => e.Day >= weekStart).ToList();
        Line(layers, "In " + Money(week.Where(e => e.Cash > 0).Sum(e => e.Cash)), RightX, BodyTop, BodyFont, BoardInk.Row);
        Line(layers, "Out " + Money(-week.Where(e => e.Cash < 0).Sum(e => e.Cash)), RightX, BodyTop + LinePitch, BodyFont, BoardInk.Row);
    }

    // A sortie board's row, live unless it is FLY MISSION and the picks make no order.
    private bool RowLive(ICampaignPage page, int row) =>
        page.Button(row).Button != BoardButton.FlyMission || _sortie?.Order(out _) != null;

    // The three boards over a fresh draft, opening on the briefing.
    private void OpenSortie(CareerSortieDraft draft)
    {
        _sortie = draft;
        _briefing = new CareerBriefingPage(draft, _campaignLayout);
        _check = new CareerFlightCheckPage(draft, _campaignLayout);
        _ammo = new CareerAmmoPage(draft, _campaignLayout);
        _host.Open(OriginalScreen.CareerBriefing);
    }

    // A press on a sortie board: a field's list or a button, by the row's key.
    private MenuExit? ActivateSortie(ICampaignPage page, OriginalRow row)
    {
        int focus = _host.FocusedRow;
        if (OriginalWidgets.Entry(row.Key) != null)
        {
            OriginalWidgets.Highlight(OpenCombo, row.Key);
            page.Accept(focus);
            return null;
        }

        var rows = new List<OriginalRow>();
        BuildRows(rows);
        int index = rows.FindIndex(r => r.Key == row.Key);
        if (index < 0 || index >= page.RowCount || !RowLive(page, index))
        {
            return null;
        }

        var reference = page.Button(index);
        switch (reference.Button)
        {
            case BoardButton.None:
                page.Accept(index);
                break;
            case BoardButton.ReturnToCabin:
            case BoardButton.ReturnToBriefing:
                _host.Open(reference.Button == BoardButton.ReturnToCabin ? OriginalScreen.CareerContracts : OriginalScreen.CareerBriefing);
                break;
            case BoardButton.GoToFlightCheck:
            case BoardButton.CancelLoadout:
                _ammo!.Discard();
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case BoardButton.AcceptLoadout:
                _ammo!.Commit();
                _host.Open(OriginalScreen.CareerFlightCheck);
                break;
            case BoardButton.ChangeAmmo:
                _sortie!.AmmoSeat = reference.Slot;
                _ammo!.Discard();
                _host.Open(OriginalScreen.CareerAmmo);
                break;
            case BoardButton.ChangePlane:
                _sortie!.ChangePlane(reference.Slot);
                break;
            case BoardButton.FlyMission:
                return Launch();
            case BoardButton.Continue:
                _debrief = null;
                _host.Open(OriginalScreen.CareerBridge);
                break;
        }

        return null;
    }

    // The captain's seat flies its gang plane's build; the order carries every seat's loads.
    private CareerSortieExit? Launch()
    {
        if (_sortie?.Order(out _) is not { } order)
        {
            return null;
        }

        var captain = _sortie.State.Planes[order.Seats[0].Plane].Build;
        var seat = new MenuSeatChoice(CSVM.Flight.Hangar.StockAirframes.Node(captain.Airframe), _captainPads(), order.Seats[0].Fit(), captain);
        return new CareerSortieExit(order.Contract, order.Wingmen, new[] { seat }, order);
    }

    // A sortie board as the campaign's shared board component draws it, a row the screen refuses
    // drawn on its strip's disabled frame.
    private void ComposeSortie(ICampaignPage page, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        int pageFocus = _host.DialogOpen ? _host.FocusBeforeDialog : focus;
        bool pressed = !_host.DialogOpen && _host.PressedRow >= 0 && _host.PressedRow == focus;
        string detail = pageFocus >= 0 && pageFocus < page.RowCount ? page.Detail(pageFocus) : string.Empty;
        var board = CampaignBoards.For(page, pageFocus, pressed, detail, null, _campaignLayout);
        layers.Backdrop.AddRange(board.Backdrop);
        layers.Fills.AddRange(board.Fills);
        layers.Pictures.AddRange(board.Pictures);
        layers.Strokes.AddRange(board.Strokes);
        foreach (var plaque in board.Plaques)
        {
            bool live = plaque.Row < rows.Count && rows[plaque.Row].Enabled;
            layers.Plaques.Add(live ? plaque : plaque with { Frame = 0 });
        }

        layers.Notes.AddRange(board.Notes);
        layers.Overlays.AddRange(board.Overlays);
        layers.Lines.AddRange(board.Lines);
    }

    // The debrief aid: a strike won with one secondary and both planes scuffed. It is applied to the
    // first gang the way a flown sortie's result is.
    private void PoseDebrief(CareerState state)
    {
        var contract = state.Accept((state.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike) ?? state.Board.Offers[0]).Id)!;
        var planes = state.Planes.Select((plane, i) => new PlaneReport
        {
            Plane = i,
            ZoneDamage = i == 0 ? new[] { 6, 0, 4, 2 } : new[] { 0, 3, 0, 0 },
            PartsHit = i == 0 ? PlaneInstance.GunPart(0) : PlaneParts.None,
            Kills = 2 - i,
            // Two kinds and a rocket on the first plane, so the debrief shows its lines per kind.
            RoundsFired = plane.Build.Guns.Select(g => g.Calibre).OfType<int>().Take(1)
                .SelectMany(c => i == 0 ? new[] { (new AmmoLine(c, AmmoKind.Slug), 240), (new AmmoLine(c, (AmmoKind)1), 80) }
                    : new[] { (new AmmoLine(c, AmmoKind.Slug), 140) })
                .ToDictionary(r => r.Item1, r => r.Item2),
            RocketsFired = i == 0 ? new Dictionary<string, int> { ["wep_07"] = 2 } : new Dictionary<string, int>(),
        }).ToList();
        var result = new SortieResult { PrimaryMet = true, SecondariesMet = 1, Planes = planes, GunShots = 240, GunHits = 57 };
        var met = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false) };
        var ending = new SortieEnding(true, met, false, false, 431.5f, result);
        if (_career.CompleteSortie(contract, result) is { } outcome)
        {
            ShowDebrief(new CareerDebriefReturn(contract, ending, outcome));
        }
    }

    private void AskScuttle()
    {
        if (_career.Current is not { } state)
        {
            return;
        }

        string name = state.Name;
        _host.RaiseDialog(
            "Scuttle " + name + "? The gang and its save are gone for good.",
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, "Scuttle", () =>
            {
                _career.Delete(name);
                _host.Open(OriginalScreen.CareerRoster);
            }),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, "Keep", null));
    }

    private OriginalRow Plaque(string key, string label, int slot, bool enabled = true)
    {
        var size = OriginalWidgets.StripSize(_plaque, _host.Measure, FallbackPlaqueWidth, FallbackPlaqueHeight);
        return new OriginalRow(key, label, OriginalRowKind.TextButton, PlaqueX, PlaqueTop + (slot * PlaquePitch),
            size.Width, size.Height, enabled, 0, _plaque);
    }

    private OriginalRow ListRow(string prefix, int index, string label, float x, float y, bool enabled = true) =>
        new(prefix + index.ToString(CultureInfo.InvariantCulture), label, OriginalRowKind.ListRow, x, y, RowWidth, RowHeight, enabled, 0, null);

    private void ComposeListRow(OriginalRow row, bool focused, BoardLayers layers)
    {
        if (focused)
        {
            layers.Fills.Add(_host.FocusMark(row));
        }

        layers.Lines.Add(new BoardLine(row.Label, row.X + 2f, row.Y + 2f, row.Width - 4f, BodyFont,
            row.Enabled ? BoardInk.Row : BoardInk.Detail));
    }

    private void ComposeBox(OriginalRow row, bool focused, BoardLayers layers)
    {
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 209, 180, 120));
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, Border: true));
        var caret = focused ? new BoardCaret(0, 0, 0, 1f, row.Height - 4f) : (BoardCaret?)null;
        layers.Lines.Add(new BoardLine(row.Label, row.X + 4f, row.Y + 3f, row.Width - 8f, BodyFont, BoardInk.Row, -1,
            Caret: caret, Colour: Black));
    }
}
