using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Net;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Screens;
using CSVM.Utils;
using CSVM.Video;

namespace CSVM.UI.Menu.Original;

/// <summary>The Original presentation's screens. The top level, the Instant Action screen, the
/// campaign's screens and the hangar's screens are decoded. The others are remake-only screens
/// composed in the decoded chrome's conventions. The campaign's members run from
/// <see cref="CampaignRoster"/> to <see cref="CampaignScrapbookZoom"/> and the hangar's sit last,
/// from <see cref="PlaneName"/> on, which is what the shell reads its two branches off.</summary>
public enum OriginalScreen
{
    /// <summary>The main menu: the decoded <c>[@MainMenu@]</c> rows plus the Free Flight and Dogfight doors.</summary>
    TopLevel,

    /// <summary>The remake-only local Free Flight screen on the Multiplayer Lobby's layout: the map,
    /// the seats and seat 0's aircraft, its rules greyed (<see cref="OriginalLocalLobby"/>).</summary>
    FreeFlight,

    /// <summary>The remake-only local Dogfight screen on the same layout, its mission rules live.</summary>
    Dogfight,

    /// <summary>The remake-only per-seat aircraft screen: the campaign plane-selection board's
    /// shape over the shared roster, one joined seat picking at a time.</summary>
    SeatPlane,

    /// <summary>The Options screen: the decoded <c>[@Preferences@]</c> page, its GAME OPTIONS,
    /// AUDIO and VIDEO doors live and its CONTROLS door drawn disabled.</summary>
    Options,

    /// <summary>The decoded <c>[@GameOptions@]</c> page: the shared options in its authored row
    /// shape, with ACCEPT CHANGES and CANCEL CHANGES under them.</summary>
    GameOptions,

    /// <summary>The decoded <c>[@Audio@]</c> page: the four volume levels as sliders in its
    /// authored row shape, with ACCEPT CHANGES and CANCEL CHANGES under them.</summary>
    Audio,

    /// <summary>The decoded <c>[@Video@]</c> page: the display settings in its authored row shape,
    /// with ACCEPT CHANGES and CANCEL CHANGES beside them.</summary>
    Video,

    /// <summary>The decoded <c>[@ControlsPrefs@]</c> page: the seat whose keymap is edited, the
    /// KEYS AND BUTTONS door, and ACCEPT CHANGES and CANCEL CHANGES under them.</summary>
    ControlsPrefs,

    /// <summary>The decoded <c>[@Keys@]</c> page: the seven category tabs, the action list in its
    /// two control columns, RESET TO DEFAULT and the exit pair.</summary>
    Keys,

    /// <summary>The decoded <c>[@Credits@]</c> screen: the background pane the credit names are
    /// painted into, ABOUT drawn disabled and the DONE plaque.</summary>
    Credits,

    /// <summary>The remake-only join board, the one screen a pad signs onto a seat from
    /// (<see cref="OriginalJoinBoard"/>).</summary>
    JoinBoard,

    /// <summary>The decoded <c>[@InstantAction@]</c> setup screen: the Table of Contents, the
    /// dropdowns, the paged enemy rows, the radio pair and its buttons.</summary>
    InstantAction,

    /// <summary>The Instant Action screen's Weapon Loadout, the decoded <c>[@OrdinanceLayout@]</c>
    /// chrome over the fit of the seat the radio pair names.</summary>
    InstantActionLoadout,

    /// <summary>The decoded <c>[@IA_WrapUp@]</c> page: one ended Instant Action mission's final
    /// numbers on the notepad, with CONTINUE back to the Instant Action screen.</summary>
    InstantActionWrapup,

    /// <summary>The Multiplayer Games list the Multiplayer plaque opens, in the games list script's
    /// placements. It lists the LAN's and the master server's games.</summary>
    Connection,

    /// <summary>The Multiplayer Lobby a Dogfight's host and guests share before its launch: the
    /// player list, the four tabs, Ready, the chat and Leave Game.</summary>
    Lobby,

    /// <summary>The decoded <c>[@Campaign@]</c> player profile screen: the name box, the roster,
    /// CONTINUE, DELETE PLAYER and CANCEL.</summary>
    CampaignRoster,

    /// <summary>The decoded <c>[@PassengerCabin@]</c> hub.</summary>
    CampaignCabin,

    /// <summary>The decoded <c>[@MomentoSelection@]</c> chooser, CHANGE MEMENTO's destination.</summary>
    CampaignMemento,

    /// <summary>The decoded <c>[@ScrapBook_TOC@]</c> table of contents, PREVIOUS MISSIONS' destination.</summary>
    CampaignPreviousMissions,

    /// <summary>The briefing dialog, <c>Briefing.zrd</c>'s own chrome over the mission's reveal.</summary>
    CampaignBriefing,

    /// <summary>The decoded <c>[@FlightCheck@]</c> screen, one check per joined human.</summary>
    CampaignFlightCheck,

    /// <summary>The decoded <c>[@OrdinanceLayout@]</c> ammo selection.</summary>
    CampaignAmmo,

    /// <summary>The decoded <c>[@PlaneSelection@]</c> screen.</summary>
    CampaignPlaneSelection,

    /// <summary>The decoded <c>[@ScrapBook@]</c> spread, the mission end's destination.</summary>
    CampaignScrapbook,

    /// <summary>The decoded <c>[@ScrapbookZoom@]</c> detail view of one scrap.</summary>
    CampaignScrapbookZoom,

    /// <summary>The decoded <c>[@PlaneName@]</c> screen: the edit box, the defaults box, OK and Cancel.</summary>
    PlaneName,

    /// <summary>The Plane Construction hub with the <c>[@AirFrame@]</c> tab on its page.</summary>
    HangarAirframe,

    /// <summary>The hub with the <c>[@Engine@]</c> tab.</summary>
    HangarEngine,

    /// <summary>The hub with the <c>[@Armor@]</c> tab.</summary>
    HangarArmor,

    /// <summary>The hub with the <c>[@Guns@]</c> tab.</summary>
    HangarGuns,

    /// <summary>The hub with the <c>[@HardPoints@]</c> tab.</summary>
    HangarHardpoints,

    /// <summary>The hub with the <c>[@Paint@]</c> tab.</summary>
    HangarPaint,

    /// <summary>The hub with the <c>[@Purchase@]</c> totals page, READY TO PURCHASE's destination.</summary>
    HangarPurchase,

    /// <summary>The <c>[@Hangar@]</c> inventory, SELL PLANES' destination.</summary>
    HangarInventory,

    /// <summary>The remake-only career's gang roster (<see cref="OriginalLogbookScreen"/>), its logs on a shelf.</summary>
    CareerRoster,

    /// <summary>The career's hub, the logbook's Chart tab.</summary>
    CareerBridge,

    /// <summary>The career's contract board, the Contracts tab.</summary>
    CareerContracts,

    /// <summary>The career's hangar, the Hangar tab: the gang's planes, their repairs and refits, and the hold.</summary>
    CareerHangar,

    /// <summary>The career's ledger, the Ledger tab.</summary>
    CareerLedger,

    /// <summary>The career's port, the Market tab: ammunition and parts, bought and sold.</summary>
    CareerPort,

    /// <summary>The career sortie's briefing on the sortie chart.</summary>
    CareerBriefing,

    /// <summary>The career sortie's flight check, the roster clipboard with its pick sheets and armourer's chit.</summary>
    CareerFlightCheck,

    /// <summary>The career sortie's debrief on the stamped sortie chart.</summary>
    CareerDebrief,

    /// <summary>The debrief's salvage sheet after a won sortie: the wreck pool and its picks.</summary>
    CareerSalvage,

    /// <summary>The career's crew, the Crew tab: the crew, the week's recruits and the brig.</summary>
    CareerCrew,

    /// <summary>The career's standing, the Standing tab: standing per faction and the rival gangs.</summary>
    CareerReputation,

    /// <summary>The logbook's Aircraft tab.</summary>
    CareerAircraft,

    /// <summary>The logbook's Zeppelin tab.</summary>
    CareerZeppelin,

    /// <summary>The logbook's Timeline tab.</summary>
    CareerTimeline,

    /// <summary>A co-op guest's page while its host flies a career: the session and the last sortie's result.</summary>
    CareerGuest,

    /// <summary>A career host's co-op page: the players, each guest's leave to act and the network door.</summary>
    CareerCoop,

    /// <summary>The page a new gang's captain is made on, after its name and options.</summary>
    CareerCaptain,
}

/// <summary>How a row draws and reacts.</summary>
public enum OriginalRowKind
{
    /// <summary>A decoded button strip: the words are painted in, the state is the frame drawn.</summary>
    Button,

    /// <summary>A plaque with a label written over it in the four state colours.</summary>
    TextButton,

    /// <summary>One entry of a text list.</summary>
    ListRow,

    /// <summary>A decoded dropdown: its box shows the picked value, Accept opens its list, a
    /// sideways step picks the next value.</summary>
    Dropdown,

    /// <summary>One button of a decoded radio pair, or a checkbox, drawn from an eight-state strip.</summary>
    Radio,

    /// <summary>A decoded edit box: its label is the text typed so far, and the seat's typed
    /// characters feed it while its screen shows.</summary>
    TextField,

    /// <summary>A decoded slider: a thumb held and moved along a slot, or stepped sideways, over
    /// the whole numbers its track spans. The one continuous control the shell has.</summary>
    Slider,
}

/// <summary>One slider carried by its row, for the pointer's hold-and-move and the sideways step.
/// It is the track the thumb runs on, the value it stands at, and the write that puts it somewhere
/// else. The slot art stands under it, the row's own art being the thumb, the one piece that moves.
/// A page declares one of these and the shell needs to know nothing else about the setting behind
/// it. That is the same bargain <see cref="OriginalList"/> strikes for a scrolled list.</summary>
public sealed record OriginalSlider(SliderTrack Track, int Value, Action<int> SetValue, BoardArt? Slot);

/// <summary>One interactive element of a screen in authored 800x600 pixels. It carries what it is,
/// where it is, whether it reacts, and which column of its screen it belongs to. It also carries
/// whether it is on screen, and the slider it carries when it is one. A list row outside its window
/// keeps its index, unseen, unhit and never a cursor stop (<see cref="OriginalFocus"/>).</summary>
public sealed record OriginalRow(
    string Key, string Label, OriginalRowKind Kind, float X, float Y, float Width, float Height,
    bool Enabled, int Column, BoardArt? Art, bool Visible = true, OriginalSlider? Slider = null)
{
    /// <summary>The key an Up press from this row lands on while that row is a stop, ahead of the
    /// spatial walk. Null leaves the walk alone. It is for a box standing beside a nearer one.</summary>
    public string? UpTo { get; init; }

    /// <summary>The key a Down press lands on, as <see cref="UpTo"/> is for Up.</summary>
    public string? DownTo { get; init; }

    /// <summary>The key a Left press lands on, as <see cref="UpTo"/> is for Up: the Chart's walk between ports.</summary>
    public string? LeftTo { get; init; }

    /// <summary>The key a Right press lands on, as <see cref="UpTo"/> is for Up.</summary>
    public string? RightTo { get; init; }

    /// <summary>Whether the row only stands for a page laid over the screen, which no press reaches.</summary>
    public bool Covers { get; init; }

    /// <summary>A page's area laid over the screen (<see cref="BoardLayers.AddPage"/>). It is listed
    /// after the screen's rows and before the page's. A press on the page that misses the page's rows
    /// stops on it, so no row under the page sees it. It is never drawn, focused or activated.</summary>
    public static OriginalRow Cover(string key, float x, float y, float width, float height) =>
        new(key, string.Empty, OriginalRowKind.Button, x, y, width, height, false, 0, null) { Covers = true };

    /// <summary>The index of the row a press at an authored point lands on, or -1 for none.</summary>
    public static int HitTest(IReadOnlyList<OriginalRow> rows, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(rows);
        // Later rows draw over earlier ones, so the last hit wins. A cover hit is nobody's.
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            if (rows[i].Visible && rows[i].Contains(x, y))
            {
                return rows[i].Covers ? -1 : i;
            }
        }

        return -1;
    }

    /// <summary>Whether an authored point lies on the row.</summary>
    public bool Contains(float x, float y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>What one frame of input did: the cues to play, the exit to take if any, and whether
/// the picture changed.</summary>
public sealed record OriginalStep(IReadOnlyList<string> Cues, MenuExit? Exit, bool Changed);

/// <summary>One scrolling list on the screen showing, for the pointer's wheel and thumb drag. It
/// is the window as the list widget describes it, and the write that puts the window's first row
/// somewhere else. That write also pulls the focus inside the window when it stood on a row the
/// move would hide. The arrows and the keyboard never go through this.</summary>
public sealed record OriginalList(string Key, ListWindow Window, Action<int> ScrollTo);

/// <summary>The colours the shell writes in, read off the layout: the file-wide four state
/// colours and the paper plaque's own label tail.</summary>
public sealed record OriginalInks(
    MenuLayoutColor Disabled, MenuLayoutColor Active, MenuLayoutColor Rollover, MenuLayoutColor Depressed,
    MenuLayoutColor LabelNormal, MenuLayoutColor LabelRollover, MenuLayoutColor LabelDepressed);

/// <summary>The colours the Options screen and the pages behind its doors write in, read off
/// <c>[@Preferences@]</c>. They are its description rows' authored text colour and its title's,
/// which <c>[@GameOptions@]</c> and <c>[@Video@]</c> repeat row for row.</summary>
public sealed record OriginalPreferencesInks(MenuLayoutColor Text, MenuLayoutColor Title);

/// <summary>
/// The Original presentation's screen graph, engine-free, driven by each seat's semantic commands
/// and composed into a <see cref="ComposedBoard"/> in the authored 800x600 space. It holds the
/// decoded top level with the remake-only Free Flight and Dogfight doors, the local lobby, and
/// the Options screen over the Preferences chrome. The Game Options, AUDIO and VIDEO pages stand
/// behind its three live doors, the Instant Action, loadout, campaign and hangar screens over
/// their shared features. Seat 0's pointer arrives mapped into that space, and hovering a live
/// row moves the focus onto it: keyboard, pad and pointer share one cursor. A dialog (the
/// original's messagebox) can stand over any screen, and while one does its answers are the only
/// rows. Every rectangle and art name comes from the layout, the art's pixel size from the
/// injected measurer; each screen family is its own partial file.
/// </summary>
public sealed partial class OriginalShell : IOriginalScreenHost
{
    /// <summary>The owner this shell raises the on-screen keyboard under, its edit boxes' keys
    /// being the field ids.</summary>
    public const string KeyboardOwner = "original";

    /// <summary>The Campaign row's key on the top level.</summary>
    public const string CampaignKey = "MM_B_CAMPAIGN";

    /// <summary>The Multiplayer row's key on the top level, the games list's door.</summary>
    public const string MultiplayerKey = "MM_B_MULTIPLAYER";

    /// <summary>The Free Flight door's key on the top level.</summary>
    public const string FreeFlightKey = "FREEFLIGHT";

    /// <summary>The join board's door on the top level.</summary>
    public const string JoinBoardKey = "JOINBOARD";

    /// <summary>The career's door, a plaque under the join board's.</summary>
    public const string CareerKey = "CAREER";

    /// <summary>The local lobby's leave button, and the Options screen's where its section is missing.</summary>
    public const string BackKey = "BACK";

    /// <summary>The local lobby's launch button.</summary>
    public const string FlyKey = "FLY";

    /// <summary>A one-answer dialog's OK (<see cref="OriginalShellDialog.OkKey"/>).</summary>
    public const string DialogOkKey = OriginalShellDialog.OkKey;

    /// <summary>A two-answer dialog's confirming answer.</summary>
    public const string DialogYesKey = OriginalShellDialog.YesKey;

    /// <summary>A two-answer dialog's declining answer.</summary>
    public const string DialogNoKey = OriginalShellDialog.NoKey;

    /// <summary>A three-answer dialog's third answer, which leaves the screen as it was.</summary>
    public const string DialogCancelKey = OriginalShellDialog.CancelKey;

    /// <summary>The Options screen's section in the layout, whose chrome it is composed over.</summary>
    public const string PreferencesSection = "Preferences";

    /// <summary>The Options screen's way back, <c>[@Preferences@]</c>'s own RETURN TO MAIN MENU.</summary>
    public const string OptionsBackKey = "PF_B_MAINMENU";

    /// <summary>The Preferences page's four page doors, in their authored order, onto the Game
    /// Options, AUDIO, VIDEO and CONTROLS pages. The fourth draws disabled only where no shared
    /// <see cref="ControlsFeature"/> stands behind it.</summary>
    public static readonly string[] PreferencesPageKeys =
    {
        OriginalOptionsScreen.GameOptionsDoorKey, OriginalOptionsScreen.AudioDoorKey,
        OriginalOptionsScreen.VideoDoorKey, OriginalOptionsScreen.ControlsDoorKey,
    };

    private const float PreferencesTitleFont = 20f;
    private const float PreferencesTextFont = 14f;

    // The Free Flight door beside the button frame, level with the frame's first row. The frame
    // column is full, so the door stands in the clear left margin at the row pitch's height.
    private const float DoorX = 42f;
    private const float DoorY = 293f;

    // The join board's door, a third plaque under the two local match doors.
    private const float JoinBoardDoorY = DoorY + 72f;

    // The career's door, a fourth plaque under the join board's.
    private const float CareerDoorY = DoorY + 108f;

    // The remake-only Options hub's text: one authored text height (STDTEXTH, 16) per row, its
    // heading, and the plaque column.
    private const float RowFont = 16f;
    private const float HeadingFont = 20f;
    private const float OptionsX = 319f;
    private const float OptionsTop = 300f;
    private const float OptionsPitch = 40f;

    // A plaque's size when its art cannot be measured, so the row still has a rectangle.
    private const float FallbackPlaqueWidth = 162f;
    private const float FallbackPlaqueHeight = 28f;
    private const float FallbackButtonWidth = 220f;
    private const float FallbackButtonHeight = 42f;

    // A dropdown's arrow size where its own art cannot be measured, and the font its value is
    // written in. The numbers are the Instant Action screen's own, borrowed by the plate pages.
    private const float FallbackArrowWidth = 15f;
    private const float FallbackArrowHeight = 14f;
    private const float PlateItemFont = 13f;

    // The layout key every screen that authors a background movie spells it under, [@FinalCinema@]
    // and [@CampaignIntro@] excepted. Those two are cinemas rather than screens with one behind them.
    private const string MovieKey = "MOVIE";

    // Which section's background movie a screen composes. Save and Load author a row of their own
    // and take an entry here whenever Original composes them, needing nothing else.
    // ⚠ The five Preferences leaves author no movie row and still run the page's own behind them.
    // Every leaf still of the film shows that. They take the Preferences row for the same reason
    // they take its logo (docs/org/menu-inventory.md).
    private static readonly IReadOnlyDictionary<OriginalScreen, string> MovieSections =
        new Dictionary<OriginalScreen, string>
        {
            [OriginalScreen.TopLevel] = OriginalAvailability.MainMenuSection,
            [OriginalScreen.Options] = PreferencesSection,
            [OriginalScreen.GameOptions] = PreferencesSection,
            [OriginalScreen.Audio] = PreferencesSection,
            [OriginalScreen.Video] = PreferencesSection,
            [OriginalScreen.ControlsPrefs] = PreferencesSection,
            [OriginalScreen.Keys] = PreferencesSection,
        };

    private static readonly string[] TopLevelButtons =
    {
        "MM_B_CAMPAIGN", "MM_B_INSTANTACTION", "MM_B_MULTIPLAYER", "MM_B_PREFERENCES", "MM_B_CREDITS", "MM_B_QUIT",
    };

    private readonly MenuLayout _layout;
    private readonly FreeFlightFeature _free;
    private readonly PlayerSetupFeature _setup;
    private readonly Func<string, (int Width, int Height)?> _measure;
    private readonly Func<PlayerSeat, IReadOnlyList<int>> _flightDevices;
    private readonly IReadOnlyList<OriginalChapter> _chapters;
    private readonly BoardArt? _plaque;
    private readonly BoardArt _activePointer;
    private readonly BoardArt _passivePointer;
    private readonly ControlsFeature? _controls;
    private readonly CSVM.Flight.Hangar.CustomPlaneStore? _planes;
    // The stock loadouts reader, shared. The campaign opens over it, the Instant Action module
    // holds it, and the per-seat aircraft screen reads a stock fit's ratings off it.
    private readonly Func<CSVM.Flight.Weapons.StockLoadouts?>? _stock;
    private readonly CampaignLayout _campaignLayout;
    private readonly InstantActionFeature _instantAction;
    // The screen modules this shell stands over, each asked which screens it owns. One dispatch
    // lookup (ModuleFor) replaces a field and a screen-range check per family. A further module is
    // one more entry here and one more typed accessor.
    private readonly IReadOnlyList<IOriginalScreenModule> _modules;
    private readonly SliderControl _slider = new();
    private readonly CinemaFilm _film = new();
    private readonly OriginalRest _rest = new();
    // The standing messagebox, which any screen family raises and the shell alone answers.
    private readonly OriginalShellDialog _box;
    // The three typed cheats, whose screens belong to two different modules.
    private readonly OriginalCheats _cheats;
    private readonly int[] _focus = new int[Enum.GetValues<OriginalScreen>().Length];
    private readonly Dictionary<string, (int Width, int Height)?> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<CSVM.Utils.OptionsStore>? _netOptions;
    private readonly Func<CSVM.Session.Campaign.CampaignProfileStore>? _profiles;

    // The network door, replaceable so a screenshot aid or a suite can stand in its own.
    private NetPlayFeature? _net;
    private OriginalScreen _screen;
    private int _hover = -1;
    private int _pressed = -1;
    // The key of the row a press landed on. A press activates nothing. The row draws its held
    // frame while the button is down and fires only when the button comes up still on it. A press
    // released anywhere else fires nothing.
    private string? _armed;
    // How the armed press went down (a double-click, Shift held), and so how the row it fires was pressed while it is
    // activated. Every other press is a plain one.
    private OriginalPress _armedPress;
    private OriginalPress _press;
    // Which bitmap the pointer wears. It answers an enter or a leave and is recomputed only when
    // the pointer moves. A screen drawn under a still pointer keeps the bitmap it arrived with.
    private bool _pointerLive;
    private (float X, float Y)? _pointer;
    private CopyWay _copyWay;
    // The screen the standing box was raised over, so a box raised over it there keeps its focus.
    private OriginalScreen _boxScreen;
    // A thumb drag in progress: which list, where the pointer took hold and where the window stood.
    private (string Key, float StartY, int StartTop)? _drag;

    /// <summary>A shell over <paramref name="layout"/> and the shared features. The measurer
    /// <paramref name="measure"/> answers an art name with its strip's pixel size, null when the file is
    /// missing, and <paramref name="flightDevices"/> a seat with its launch's devices. The chapters
    /// default to <see cref="OriginalRosters"/>, a missing Instant Action feature to a private one.
    /// Instant Action's Build Custom Plane needs <paramref name="hangar"/> and <paramref name="planes"/>
    /// together, the Campaign row <paramref name="campaign"/> and <paramref name="profiles"/>.</summary>
    public OriginalShell(
        MenuLayout layout,
        FreeFlightFeature free,
        PlayerSetupFeature setup,
        Func<string, (int Width, int Height)?> measure,
        Func<PlayerSeat, IReadOnlyList<int>>? flightDevices = null,
        IReadOnlyList<OriginalChapter>? chapters = null,
        InstantActionFeature? instantAction = null,
        HangarFeature? hangar = null,
        CSVM.Flight.Hangar.CustomPlaneStore? planes = null,
        CampaignFeature? campaign = null,
        Func<CSVM.Session.Campaign.CampaignProfileStore>? profiles = null,
        Func<CSVM.Flight.Weapons.StockLoadouts?>? stock = null,
        string? dataRoot = null,
        // The launch's models, the message table among them; null reads none, as a test wants.
        Spec.GameData? data = null,
        // Reads the saved options the Options screen shows back; null opens it on the defaults,
        // which is what an engine-free test wants. The shell never writes them.
        Func<CSVM.Utils.OptionsDef>? options = null,
        // Reads the sizes the window's own screen can hold, the resolution row's words and the size
        // a saved one the screen lacks falls back to. Null offers every candidate size, there being
        // no screen to ask without an engine.
        Func<CSVM.Utils.SizeList>? screenSizes = null,
        // Reads the screens the machine has, the monitor row's words and the screen a saved index
        // that names none falls back to. Null offers the one screen an engine-free caller can.
        Func<CSVM.Utils.ScreenList>? screens = null,
        // The shared rebinding feature the CONTROLS door stands over; null draws that door
        // disabled and leaves the two pages behind it unreachable.
        ControlsFeature? controls = null,
        // The pad roster the join board signs pads onto; null draws four open entries and answers
        // no gesture, which is what an engine-free test sees.
        IJoinRoster? joinRoster = null,
        // The network door the Multiplayer plaque and the cabin's Host Co-op stand over; null
        // draws the plaque disabled and hides the cabin's button.
        NetPlayFeature? net = null,
        // Where the network boxes read and remember the callsign, the voice and the game name; null
        // remembers nothing, which is what an engine-free test wants.
        Func<CSVM.Utils.OptionsStore>? netOptions = null,
        // The career the CAREER door stands over; null leaves the door off the main menu.
        CareerFeature? career = null)
    {
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _free = free ?? throw new ArgumentNullException(nameof(free));
        _setup = setup ?? throw new ArgumentNullException(nameof(setup));
        _measure = measure ?? throw new ArgumentNullException(nameof(measure));
        _flightDevices = flightDevices ?? (_ => Array.Empty<int>());
        _chapters = chapters ?? OriginalRosters.Chapters;
        _instantAction = instantAction ?? new InstantActionFeature(_ => Mech3.InstantAction.Defaults());
        _planes = planes;
        _stock = stock;
        _controls = controls;
        _net = net;
        _netOptions = netOptions;

        _profiles = profiles;
        Data = data ?? Spec.GameData.Empty;
        _campaignLayout = CampaignLayout.Over(layout);
        _box = new OriginalShellDialog(_campaignLayout, Measure, () => MenuStrings, FocusBox);
        NetInfo = new OriginalNetInfoBox(this, dataRoot, RememberNetInfo);
        JoinBoard = new OriginalJoinBoard(layout, this, joinRoster, _setup, dataRoot, _stock);
        InstantAction = new OriginalInstantActionScreen(_instantAction, _setup, planes, layout, measure, this, _stock,
            admits => JoinBoard.Open(admits, OriginalScreen.InstantAction));
        Options = new OriginalOptionsScreen(layout, this, options, screenSizes, screens, controls, () => Spec.ModdingFolder.Offered(dataRoot, Data.ModFolder));
        Campaign = new OriginalCampaignScreen(
            campaign, _setup, planes, _campaignLayout, this, profiles, _stock, _flightDevices, dataRoot, () => _net, (hosting, then) => AskNetInfo(hosting, then));
        Hangar = hangar != null ? new OriginalHangarScreen(hangar, planes, layout, measure, this) : null;
        Wrapup = new OriginalWrapupScreen(_campaignLayout, measure, this, InstantAction.OpenInstantAction);
        Lobby = new OriginalLobbyScreen(
            () => _net, this, dataRoot, _stock,
            local => local < _setup.Seats.Count ? _flightDevices(_setup.Seats[local]) : Array.Empty<int>(),
            () => profiles?.Invoke().LastPlayedPilotName,
            () => planes?.List() ?? Array.Empty<CSVM.Flight.Hangar.CustomPlaneDef>(),
            BeginLobbySeatWalk);
        Connection = new OriginalConnectionScreen(
            () => _net, this, dataRoot, Lobby.OpenHost, (hosting, then, password) => AskNetInfo(hosting, then, asksPassword: password));
        LocalLobby = new OriginalLocalLobby(this, Lobby, _setup, _free, _chapters, _flightDevices, _stock ?? (() => null), BeginLocalSeatWalk);
        Logbook = career != null
            ? new OriginalLogbookScreen(
                career, layout, this, () => _setup.Seats.Count > 0 ? _flightDevices(_setup.Seats[0]) : Array.Empty<int>(), canRefit: Hangar != null,
                () => _net, (hosting, then) => AskNetInfo(hosting, then))
            : null;
        var modules = new List<IOriginalScreenModule> { InstantAction, Options, Campaign };
        if (Hangar != null)
        {
            modules.Add(Hangar);
        }

        modules.AddRange(new IOriginalScreenModule[] { Wrapup, JoinBoard, Connection, Lobby, LocalLobby });
        if (Logbook != null)
        {
            modules.Add(Logbook);
        }

        _modules = modules;
        _cheats = new OriginalCheats(Campaign, Hangar);
        var plaqueRow = layout.Screen("FlightCheck")?.Widget("FC_B_CHANGEPLANE");
        _plaque = plaqueRow is { Art.Count: > 0 } ? new BoardArt(BoardArtLibrary.Ui, plaqueRow.Art[0], plaqueRow.Frames) : null;
        Inks = ReadInks(layout, plaqueRow);
        PreferencesInks = ReadPreferencesInks(layout, Inks);
        _activePointer = new BoardArt(BoardArtLibrary.Ui, PointerArt(layout, "activepointerz.png"));
        _passivePointer = new BoardArt(BoardArtLibrary.Ui, PointerArt(layout, "passivepointerz.png"));
        for (int i = 0; i < _focus.Length; i++)
        {
            _focus[i] = -1;
        }
    }

    /// <summary>The screen showing.</summary>
    public OriginalScreen Screen => _screen;

    /// <summary>The colours the shell writes in.</summary>
    public OriginalInks Inks { get; }

    /// <summary>The colours the Options screen and the Game Options page write in.</summary>
    public OriginalPreferencesInks PreferencesInks { get; }

    /// <summary>The dialog standing over the screen, or null.</summary>
    public OriginalDialog? Dialog => _box.Standing;

    /// <summary>Whether a typed cheat holds the keyboard, which is what makes the seat's letters
    /// text rather than menu commands while one is being typed.</summary>
    public bool TypingCheat => _box.Standing == null && _cheats.Typing(_screen);

    /// <summary>The current screen's rows: a standing dialog's answers alone,
    /// else the screen's own.</summary>
    public IReadOnlyList<OriginalRow> Rows
    {
        get
        {
            RowBuilds++;
            return _box.Standing != null ? _box.Rows() : BuildRows();
        }
    }

    /// <summary>The focused row's index into <see cref="Rows"/>, or -1 when nothing can take focus.</summary>
    public int Focus => EnsureFocus(Rows);

    /// <summary>The focused row's key, or "".</summary>
    public string FocusedKey => _rest.Key(Stand) ?? KeyOf(Rows);

    /// <summary>The row under the pointer, or -1.</summary>
    public int Hover => _hover;

    /// <summary>The key of the row a press is holding, or "". It fires when the button comes up
    /// still on it and never otherwise.</summary>
    public string ArmedKey => _armed ?? string.Empty;

    /// <summary>The screen's scrolling lists as the pointer sees them, the topmost first. Under a
    /// dialog there are none, and while a dropdown stands open its list is the only one. Otherwise
    /// they are the screen's own.</summary>
    public IReadOnlyList<OriginalList> Lists
    {
        get
        {
            var lists = new List<OriginalList>();
            if (_box.Standing != null || NetInfo.IsOpen)
            {
                return lists;
            }

            switch (_screen)
            {
                case var _ when ModuleFor(_screen) is { } module:
                    module.Lists(lists);
                    break;
                case OriginalScreen.SeatPlane:
                    SeatPlaneLists(lists);
                    break;
            }

            return lists;
        }
    }

    /// <summary>Whether the screen showing is one of the hangar's: the name screen, a tab, the
    /// totals page or the inventory. The one family the presentation asks after by name, for the
    /// palette its blueprint pages are drawn in. The answer is the dispatch lookup's own, not a
    /// second reading of the screen's number.</summary>
    public bool IsHangarScreen => Hangar != null && ReferenceEquals(ModuleFor(_screen), Hangar);

    /// <summary>Whether seat 0's typed characters feed a text field right now. The field is the
    /// campaign roster's name box, one of the hangar's own, or an armed typed cheat. That cheat's
    /// latch is the shell's rather than any module's. None of them while a dialog stands over the
    /// screen.</summary>
    public bool CapturingText =>
        _box.Standing == null
        && (NetInfo.CapturingText || TypingCheat || _screen == OriginalScreen.CampaignRoster || (Hangar?.CapturingText ?? false)
            || Connection.CapturingText || Lobby.CapturingText || JoinBoard.CapturingText || LocalLobby.CapturingText
            || (Logbook?.CapturingText ?? false));

    /// <summary>The hangar module behind the hangar screens, with its own state and inks, or null
    /// on a shell built without a hangar feature.</summary>
    public OriginalHangarScreen? Hangar { get; }

    /// <summary>The module behind the Instant Action screen and its Weapon Loadout, with its own
    /// state and inks. A shell without an Instant Action feature keeps a private one, so this
    /// module always stands.</summary>
    public OriginalInstantActionScreen InstantAction { get; }

    /// <summary>The module behind the five pages the Options hub's doors open. It holds the saved
    /// settings every page shows back and the choices each page's apply would carry. The hub
    /// itself is the shell's, being a column of doors and nothing else.</summary>
    public OriginalOptionsScreen Options { get; }

    /// <summary>The module behind the campaign's ten screens, holding the open campaign and the
    /// pages it composes. It stands on a shell built without a campaign feature too, with its
    /// Campaign row disabled and every door inside it shut.</summary>
    public OriginalCampaignScreen Campaign { get; }

    /// <summary>The module behind the Instant Action wrap-up page, holding the final numbers one
    /// ended mission handed over. It stands empty until a session hands one in.</summary>
    public OriginalWrapupScreen Wrapup { get; }

    /// <summary>The module behind the join board, the one screen a pad signs onto a seat from.
    /// </summary>
    public OriginalJoinBoard JoinBoard { get; }

    /// <summary>The module behind the career's 16:9 logbook screens, or null on a shell built without a career
    /// feature.</summary>
    public OriginalLogbookScreen? Logbook { get; }

    /// <summary>The module behind the Multiplayer Games list. It stands on a shell built without a
    /// network door too, with the Multiplayer plaque disabled.</summary>
    public OriginalConnectionScreen Connection { get; }

    /// <summary>The module behind the Multiplayer Lobby, standing empty until a Dogfight is hosted
    /// or joined.</summary>
    public OriginalLobbyScreen Lobby { get; }

    /// <summary>The module behind the local Free Flight and Dogfight screens, the lobby's layout
    /// with no network behind it.</summary>
    public OriginalLocalLobby LocalLobby { get; }

    /// <summary>The GAME INFORMATION and PLAYER INFORMATION boxes. While one stands over a page its
    /// rows are the only rows, as a messagebox's are, and a messagebox can stand over it.</summary>
    public OriginalNetInfoBox NetInfo { get; }

    /// <summary>Which campaign board the screen showing wears, or null when it wears none; what
    /// the presentation picks the board's palette by. The campaign's own screens answer for
    /// themselves and the remake-only per-seat aircraft screen wears the plane-selection board.</summary>
    public CampaignScreen? CampaignPage =>
        Campaign.Board ?? (_screen == OriginalScreen.SeatPlane ? CampaignScreen.PlaneSelection : null);

    /// <summary>The list whose thumb the pointer is dragging, or null.</summary>
    public string? Dragging => _drag?.Key;

    /// <summary>The pointer's last authored position, or null when the seat has none.</summary>
    public (float X, float Y)? Pointer => _pointer;

    /// <summary>The device a host's copy hint names, the one the seat last moved. A command names
    /// the pad or the keyboard by the seat's hint side, and a pointer's move or press names it.
    /// </summary>
    public CopyWay CopyWay => _copyWay;

    /// <summary>The first seat's control hints (<see cref="MenuInput.Hint"/>) on the side it last pressed, which the
    /// presentation hands over; null names no control.</summary>
    public Func<string, Bindings.InputAction, Display.ControlLine>? Hints { get; set; }

    // The campaign's table where one is open, the hangar's otherwise, empty with neither: the words
    // the messagebox answers and the per-seat screen's ratings take. Either family may have loaded one.
    /// <inheritdoc/>
    public Spec.GameData Data { get; }

    /// <summary>How often <see cref="Rows"/> was built, for the suite that holds an idle frame to no build.</summary>
    internal int RowBuilds { get; private set; }

    private OriginalStand Stand => new(_screen, _box.Standing, NetInfo.IsOpen, _focus[(int)_screen]);

    private CSVM.Mech3.Files.UiStrings MenuStrings =>
        Campaign.Strings ?? Hangar?.Strings ?? CSVM.Mech3.Files.UiStrings.Empty;

    // The open drop-down list on the screen showing, campaign, loadout or per-seat, or null. The
    // axis walks its entries, and the pointer takes its rows as one of the screen's lists.
    private CampaignCombo? CurrentCombo => _screen switch
    {
        OriginalScreen.SeatPlane => _seatPage?.List is { Open: true } list ? list : null,
        OriginalScreen.InstantActionLoadout => InstantAction.OpenCombo,
        _ => Campaign.OpenCombo,
    };

    /// <summary>Opens the hangar from the screen showing, wallet-free from Instant Action's and the
    /// games list's Build Custom Plane and over <paramref name="wallet"/> from the cabin's
    /// PLANE CONSTRUCTION. Nothing
    /// happens when the shell has no hangar feature or no store.</summary>
    public void OpenHangar(IHangarWallet? wallet = null) => Hangar?.OpenHangar(wallet, DoorAirframe());

    /// <summary>Opens a hangar tab directly on a default-configuration build named
    /// <paramref name="name"/>, the screenshot aids' door.</summary>
    public void OpenHangarTab(OriginalScreen tab, string name, IHangarWallet? wallet = null) =>
        Hangar?.OpenHangarTab(tab, name, wallet, DoorAirframe());

    /// <summary>Stands the shell on its top level, the landing point of every return and of a cold
    /// start. The list cursors stay where they were. Every seat's pick goes back to browsing, so a
    /// return from flight cannot fly again on a stale pick. An open campaign is dropped, since the
    /// two flight returns reopen it on the profile the mission wrote.</summary>
    public void ReturnToTopLevel()
    {
        _setup.ResetPicks(fits: true);
        Campaign.CloseCampaign();
        Open(OriginalScreen.TopLevel);
    }

    /// <summary>Stands a one-button warning box carrying <paramref name="message"/> over the screen
    /// showing, the way the launcher's notice reaches the player (<see cref="MenuNoticeFeature"/>).
    /// </summary>
    public void ShowNotice(string message) => RaiseDialog(message, DialogIcon.Warning, Ok());

    /// <summary>Opens a screen directly, the screenshot aids' door. Any screen the walk does not
    /// stand on (<see cref="OnSeatWalk"/>) ends a seat walk in progress.</summary>
    public void Open(OriginalScreen screen)
    {
        // A network box belongs to the page it was asked over.
        if (screen != _screen)
        {
            NetInfo.Drop();
        }

        _screen = screen;
        _hover = -1;
        _pressed = -1;
        _armed = null;
        if (!OnSeatWalk)
        {
            _pickingSeat = null;
            _seatPage = null;
            InstantAction.ClearLoadoutSeat();
        }

        _drag = null;
        _slider.LetGo();
        ResetCreditsSecret();
        _cheats.Reset();
        Options.ScreenOpened(screen);
        if (screen == OriginalScreen.Connection)
        {
            Connection.Enter();
        }
    }

    /// <summary>Applies one frame of seat 0's commands, under the rule <see cref="StepSeat"/>
    /// applies to it. On a screen standing for another seat, only its pointer counts. Those screens
    /// are the per-seat aircraft screen picking for one and the campaign check's screens on a
    /// guest's. The pointer, when present, is in authored pixels.</summary>
    public OriginalStep Step(MenuCommands commands) => StepSeat(0, commands);

    /// <summary>Lowers the on-screen keyboard once the box it was raised for no longer takes
    /// text. The presentation calls it after every frame.</summary>
    public void FollowKeyboard() => ScreenKeyboard.Follow(KeyboardOwner, CapturingText ? FocusedKey : null);

    /// <summary>Stands a one-answer warning box over whatever screen shows. It carries a refusal from
    /// outside the screen modules, such as the version stamp's folder icons in Game Mode.</summary>
    public void RaiseWarning(string message) => RaiseDialog(message, DialogIcon.Warning, Ok());

    /// <summary>Takes a report from outside the shell's frames and hands it on. After a true one the next frame builds
    /// its rows, as it does after a frame's own report and a <see cref="Compose"/>.</summary>
    public bool Report(bool changed)
    {
        if (changed)
        {
            _rest.End();
        }

        return changed;
    }

    /// <summary>One menu frame of the network door, whatever screen shows: the door is stepped, the
    /// cabin's co-op offer renewed and the games list kept current. Returns whether the
    /// picture changed. It has whenever the door's <see cref="NetPlayFeature.Revision"/> moved,
    /// as a guest's Ready, a join, a host's word or a lobby line moves it.</summary>
    public bool StepNet(double dt)
    {
        if (_net is not { } net)
        {
            return false;
        }

        int revision = net.Revision;
        net.LocalSeats = _setup.Seats.Count;
        net.Step(dt);
        _ = Report(net.Revision != revision);
        bool changed = FollowCoopGuest(net) | FollowDogfight(net) | Campaign.StepCoop() | (Logbook?.StepCoop() ?? false) | (net.Revision != revision);
        return Report(Connection.Tick(dt) | Lobby.Tick(dt) || changed);
    }

    /// <summary>The games list following the door's join again: a guest whose link to its host
    /// ended lands here, and the list's box says why.</summary>
    public void ReturnToConnection()
    {
        Campaign.CloseCampaign();
        Connection.FollowAgain();
        Connection.OpenConnection();
    }

    /// <summary>A co-op or Dogfight guest's launch once its host has launched, taken after
    /// <see cref="StepNet"/>, or null.</summary>
    public MenuExit? TakeNetExit() => _net != null ? Lobby.GuestLaunch() ?? Campaign.GuestLaunch() ?? Logbook?.GuestLaunch() : null;

    /// <summary>A co-op guest back from its host's flight. A career host's guest lands on the career's guest page (phase 6 C23),
    /// another onto the campaign's boards with its <paramref name="attempt"/>. False when the link has ended.</summary>
    public bool ShowCoopGuest(CSVM.Session.Campaign.MissionAttempt? attempt) =>
        _net is { FollowsCareer: true } && Logbook != null ? Logbook.OpenGuest() : Campaign.ShowGuestDebrief(attempt);

    /// <summary>Stands the network boxes over the page showing: Game Information then Player
    /// Information for a host of <paramref name="hosting"/>, Player Information alone for null.
    /// The last OK hands the answers to the door and runs <paramref name="then"/>; Cancel runs
    /// nothing. Without a door <paramref name="then"/> runs at once. They open on the remembered
    /// answers or the aids' <paramref name="start"/>. A join that <paramref name="asksPassword"/>
    /// may be asked one opens Player Information's Password box.</summary>
    public void AskNetInfo(NetSessionKind? hosting, Action then, NetPlayerInfo? start = null, bool asksPassword = false)
    {
        ArgumentNullException.ThrowIfNull(then);
        if (_net is not { } net)
        {
            then();
            return;
        }

        start ??= RememberedNetInfo(net);
        NetInfo.Open(hosting, start, info =>
        {
            net.Identity.Take(info, hosting != null);
            then();
        }, asksPassword, listable: net.Internet.Master != null);
    }

    /// <summary>Stands <paramref name="door"/> in for the network door, the screenshot aids' and
    /// the suites' way to show a door they drive themselves.</summary>
    internal void StandInNetDoor(NetPlayFeature door) => _net = door ?? throw new ArgumentNullException(nameof(door));

    // A joined co-op guest leaves the games list for its host's boards once the host names one.
    // It goes back to the list when the link ends, and the list then says why.
    private bool FollowCoopGuest(NetPlayFeature net)
    {
        if (Campaign.IsGuest || Logbook?.FollowsHost == true)
        {
            if (net.IsCoopGuest)
            {
                return false;
            }

            Logbook?.DropGuest();
            ReturnToConnection();
            return true;
        }

        if (!net.IsCoopGuest || net.CoopFlow == null || net.Released || !Connection.Owns(_screen))
        {
            return false;
        }

        Connection.StopFollowing();
        return net.FollowsCareer && Logbook != null ? Logbook.OpenGuest() : Campaign.OpenGuestCampaign();
    }

    // A joined Dogfight guest leaves the games list for the lobby once its host's lobby answers. A
    // lobby whose door has closed goes back to the list, which says why.
    private bool FollowDogfight(NetPlayFeature net)
    {
        if (_screen == OriginalScreen.Lobby)
        {
            if (net.Dogfight != null || net.DogfightLaunchDue || net.Released)
            {
                return false;
            }

            ReturnToConnection();
            return true;
        }

        if (!net.IsDogfightGuest || net.Dogfight == null || net.Released || !Connection.Owns(_screen))
        {
            return false;
        }

        Connection.StopFollowing();
        Lobby.OpenGuest();
        return true;
    }

    // The module that owns a screen, or null where the shell itself does. Every dispatch site asks
    // once and calls what comes back, so no site knows how many modules there are or which screens
    // each takes.
    private IOriginalScreenModule? ModuleFor(OriginalScreen screen)
    {
        foreach (var module in _modules)
        {
            if (module.Owns(screen))
            {
                return module;
            }
        }

        return null;
    }

    // The airframe a default-configuration build opens on: the pilot's current plane on whichever
    // screen the hangar door stands on. Instant Action's door means its Pilot Plane pick, and the
    // cabin's means the seated pilot's own aircraft. Any other door, the games list's
    // included, has no current plane to inherit (docs/org/hangar.md, "What Load Default
    // Configuration loads").
    private int DoorAirframe()
    {
        if (_screen == OriginalScreen.InstantAction && _instantAction != null)
        {
            return _instantAction.PlayerPlaneIndex;
        }

        // A campaign left open behind the games list names no pilot of this door.
        if (_screen == OriginalScreen.Connection)
        {
            return HangarFeature.DefaultAirframe;
        }

        return Campaign.SeatedAirframe ?? HangarFeature.DefaultAirframe;
    }

    // The boxes open on what the options remember. With no store behind the shell, what the door
    // already carries stands in, so a second ask this session opens on the first one's answers.
    private NetPlayerInfo RememberedNetInfo(NetPlayFeature net)
    {
        var saved = _netOptions?.Invoke().Load() ?? new CSVM.Utils.OptionsDef();
        var info = NetPlayerInfo.Remembered(saved, _profiles?.Invoke().LastPlayedPilotName);
        if (_netOptions == null)
        {
            info.Callsign = net.Identity.PlayerName.Length > 0 ? net.Identity.PlayerName : info.Callsign;
            info.GameName = net.Identity.GameName.Length > 0 ? net.Identity.GameName : info.GameName;
            info.Voice = net.Identity.Voice >= 0 ? net.Identity.Voice : info.Voice;
        }

        return info;
    }

    private void RememberNetInfo(NetPlayerInfo info, bool game)
    {
        if (_netOptions?.Invoke() is not { } store)
        {
            return;
        }

        var saved = store.Load();
        info.Remember(saved, game);
        store.Save(saved);
    }

    // Typed characters and Backspace into whichever edit box is showing. A standing network box
    // takes them first, then the campaign roster's own rule, else whichever the hangar owns. The
    // name screen and the hub share the hangar name's character set and cap.
    private bool TypeName(MenuCommands commands, List<string> cues) =>
        NetInfo.IsOpen ? NetInfo.TypeText(commands, cues) : _screen switch
        {
            OriginalScreen.CampaignRoster => Campaign.TypeName(commands, cues),
            OriginalScreen.Connection => Connection.TypeText(commands, cues),
            OriginalScreen.Lobby => Lobby.TypeText(commands, cues),
            OriginalScreen.JoinBoard => JoinBoard.TypeText(commands),
            OriginalScreen.Dogfight => LocalLobby.TypeText(commands),
            OriginalScreen.CareerRoster or OriginalScreen.CareerCaptain or OriginalScreen.CareerHangar or OriginalScreen.CareerZeppelin => Logbook?.TypeText(commands, cues) ?? false,
            _ => Hangar?.TypeName(commands, cues) ?? false,
        };

    // The per-seat screen's one list for the pointer: its open drop-down, which hangs over the screen.
    private void SeatPlaneLists(List<OriginalList> lists) => OriginalWidgets.ComboList(_seatPage?.List, lists);

    // A click off an open per-seat list closes it and picks nothing, the rule the campaign module
    // applies to its own.
    private bool CloseSeatCombo() =>
        _screen == OriginalScreen.SeatPlane && _seatPage?.List is { Open: true } list && list.Collapse();

    // Inside an open list the axis walks its entries rather than the screen's rows.
    private bool MoveCombo(int direction) => CurrentCombo is { } combo && combo.Move(direction);

    // Every seat stays on its own plane, found by name, since a plane built, renamed or deleted re-sorts the
    // roster under the seat's index. A seat on the edited plane (edit.From) finds it under edit.To. One
    // whose plane is gone clamps, and drops the fit picked for it. Seat 0 keeps its fit there, since that is
    // the Pilot Plane's too, which may be another plane.
    private void RefreshRosterFromStore((string From, string To, bool Refitted)? edit = null)
    {
        if (_planes == null)
        {
            return;
        }

        var before = _setup.Roster;
        _setup.SetRoster(OriginalRosters.Roster(_planes.List()));
        foreach (var seat in _setup.Seats)
        {
            string? plane = seat.Cursor >= 0 && seat.Cursor < before.Count && before[seat.Cursor] is { IsCustom: true } row ? row.Name : null;
            bool edited = plane != null && plane == edit?.From;
            int stands = plane == null ? -1 : OriginalRosters.IndexOfBuild(_setup.Roster, edited ? edit!.Value.To : plane);
            seat.Cursor = stands >= 0 ? stands : Math.Clamp(seat.Cursor, 0, Math.Max(0, _setup.Roster.Count - 1));
            bool gone = plane != null && stands < 0;
            if (gone ? seat.Fit != InstantAction.PilotFit : edited && edit!.Value.Refitted)
            {
                // The guns and pylons may be other ones now, so the fit drops back as Browse's does.
                seat.Fit.ResetToStock();
            }
        }
    }

    // One seat's frame applied to the screen showing, the seat's own right to drive it already
    // settled by StepSeat.
    private OriginalStep ApplyFrame(MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        _rest.Open(commands);
        // A capture in progress swallows the frame. The player is pressing a control to BIND it.
        // Reading the same press as a menu command would move the cursor and fire a row under them.
        // The capture reads the seat's own hardware, which is where Escape is answered.
        if (_screen == OriginalScreen.Keys && _controls is { Capturing: true } capturing)
        {
            return new OriginalStep(Array.Empty<string>(), null, capturing.Poll());
        }

        // A film in front of the screen owns the frame, and so does the tail of the press that
        // ended one. The board never saw that press go down, so its release fires nothing. The
        // swallowed frame asks for a redraw, the screen having changed unread (CinemaFilm).
        if (_film.Up)
        {
            return new OriginalStep(Array.Empty<string>(), null, false);
        }

        if (_film.Swallows(commands.Pointer is { Pressed: true }))
        {
            return new OriginalStep(Array.Empty<string>(), null, true);
        }

        var cues = new List<string>();
        MenuExit? exit = null;
        Campaign.SyncField();
        // A typed cheat holding the keyboard swallows the frame's characters: the script's own
        // focus moved the caret off whatever edit box the screen carries.
        // A standing box takes no text, whichever seat's frame this is: the field under it is hidden.
        bool changed = TypingCheat ? _cheats.Type(_screen, commands) : _box.Standing == null && TypeName(commands, cues);
        var copyWay = FollowCopyWay(_copyWay, commands, _pointer);
        changed |= copyWay != _copyWay;
        _copyWay = copyWay;
        if (OnSeatWalk && _pickingSeat is not { Joined: true })
        {
            // The seat this screen was picking for has gone. The walk moves on or ends, and a
            // Weapon Loadout it had open on that seat's own fit goes with it.
            InstantAction.DropLoadout();
            exit = AdvanceSeatWalk();
            changed = true;
        }

        if (!changed && _rest.Key(Stand) != null)
        {
            Options.SyncWindows();
            return new OriginalStep(cues, null, false);
        }

        _rest.End();
        var rows = Rows;
        int focus = EnsureFocus(rows);

        if (commands.Pointer is { } pointer)
        {
            bool pointerMoved = _pointer != (pointer.X, pointer.Y);
            changed |= pointerMoved;
            _pointer = (pointer.X, pointer.Y);
            // The one screen that reads the secondary button reads it whatever the rows are doing.
            // Its region holds no row, so no hit test can carry it.
            if (_screen == OriginalScreen.Credits)
            {
                changed |= HoldCreditsSecret(pointer);
            }

            // The three typed cheats read the primary button the same way, their regions holding
            // no row either.
            changed |= _cheats.Arm(_screen, pointer);

            // The thumb, the slider and the wheel come before the rows. A held one owns the
            // pointer until it is let go, and a wheel step moves the rows the hit test then reads.
            // The thumb has first refusal and stands down while a slider holds, so neither crosses.
            bool dragging = _slider.Held == null && DragThumb(pointer, ref changed);
            if (!dragging)
            {
                dragging = _slider.Drive(rows, pointer, out bool moved);
                changed |= moved;
            }

            if (!dragging && pointer.Wheel != 0)
            {
                changed |= WheelList(pointer);
            }

            rows = Rows;
            focus = EnsureFocus(rows);
            int over = dragging ? -1 : OriginalRow.HitTest(rows, pointer.X, pointer.Y);
            if (pointerMoved)
            {
                bool live = over >= 0 && rows[over].Enabled;
                changed |= live != _pointerLive;
                _pointerLive = live;
            }

            if (over != _hover)
            {
                _hover = over;
                changed = true;
                if (over >= 0 && rows[over].Enabled)
                {
                    // An open campaign list's entry takes the highlight, not the focus, which
                    // stays on the field the list hangs from.
                    if (OriginalWidgets.HoverOnly(rows[over]))
                    {
                        OriginalWidgets.Highlight(CurrentCombo, rows[over].Key);
                    }
                    else
                    {
                        focus = over;
                    }

                    if (rows[over].Kind != OriginalRowKind.ListRow)
                    {
                        cues.Add(OriginalCues.Rollover);
                    }
                }
            }

            if (pointer.Clicked && !dragging && over >= 0 && rows[over].Enabled)
            {
                _armed = rows[over].Key;
                _armedPress = new OriginalPress(true, pointer.DoubleClicked, pointer.Shift);
            }

            bool onArmed = _armed != null && over >= 0 && rows[over].Enabled && rows[over].Key == _armed;
            int pressed = onArmed ? over : -1;
            changed |= pressed != _pressed;
            _pressed = pressed;
            bool fires = onArmed && !pointer.Pressed;
            if (!pointer.Pressed)
            {
                _armed = null;
            }

            if (dragging)
            {
                // A drag's click was spent on the thumb or the slider it took hold of; nothing
                // under the pointer is activated.
            }
            else if (fires)
            {
                if (!OriginalWidgets.HoverOnly(rows[over]))
                {
                    focus = over;
                    _focus[(int)_screen] = focus;
                }

                _press = _armedPress;
                exit = Activate(rows[over], cues, byPointer: true);
                _press = default;
                changed = true;
                rows = Rows;
                focus = EnsureFocus(rows);
            }
            else if (pointer.Clicked && over < 0
                && (NetInfo.IsOpen ? NetInfo.CloseDropdown() : (ModuleFor(_screen)?.CloseDropdown() ?? false) || CloseSeatCombo()))
            {
                // A click off an open list closes it and picks nothing.
                changed = true;
                rows = Rows;
                focus = EnsureFocus(rows);
            }
        }

        if (commands.MoveY != 0)
        {
            // Inside an open campaign list the axis walks the list's entries. A sortie step may scroll its document
            // under the focused row instead (the debrief's report under its buttons).
            if (!(_box.Standing == null && MoveCombo(commands.MoveY))
                && !(_box.Standing == null && !NetInfo.IsOpen && ModuleFor(_screen) is OriginalLogbookScreen sortie
                    && sortie.StepVertical(rows, focus, commands.MoveY)))
            {
                focus = OriginalFocus.Move(() => Rows, Lists, focus, 0, commands.MoveY);
                rows = Rows;
            }

            changed = true;
        }

        if (commands.MoveX != 0)
        {
            // A sideways step changes a value where the cursor stands on one. A slider comes first,
            // belonging to no one screen, then the network box or the screen's own module. Only a
            // step that changes no value moves the focus.
            if (SliderControl.StepValue(rows, focus, commands.MoveX)
                || (_box.Standing == null && NetInfo.IsOpen && NetInfo.StepSideways(rows, focus, commands.MoveX))
                || (_box.Standing == null && !NetInfo.IsOpen && ModuleFor(_screen) is { } module
                    && module.StepSideways(rows, focus, commands.MoveX)))
            {
                rows = Rows;
                focus = EnsureFocus(rows);
            }
            else
            {
                focus = OriginalFocus.Move(() => Rows, Lists, focus, commands.MoveX, 0);
            }

            changed = true;
        }

        if (commands.ScrollY != 0 && _box.Standing == null && ScrollList(rows, focus, commands.ScrollY))
        {
            // The right stick scrolls a list and leaves the cursor where it stood, on whatever row now stands there.
            rows = Rows;
            focus = EnsureFocus(rows);
            changed = true;
        }

        _focus[(int)_screen] = focus;
        if (commands.Unbind && _box.Standing == null && _screen == OriginalScreen.Keys && focus >= 0 && Options.Keys.ClearCell(rows[focus]))
        {
            changed = true;
        }

        if (exit == null && _box.Standing == null && !NetInfo.IsOpen && Logbook is { } logbook && StepLogbook(logbook, commands))
        {
            cues.Add(OriginalCues.Click);
            changed = true;
        }
        else if (exit == null && commands.Accept && focus >= 0 && rows[focus].Enabled)
        {
            exit = Activate(rows[focus], cues, byPointer: false, keyless: commands.KeylessAccept);
            changed = true;
        }
        else if (exit == null && commands.Back)
        {
            exit = Back();
            changed = true;
        }

        Options.SyncWindows();
        _rest.Close(commands, Stand, changed || exit != null ? null : KeyOf(rows));
        return new OriginalStep(cues, exit, changed);
    }

    // A tab step changes the screen, so the frame's Accept and Back are not read against it. The contents binding (P, the
    // pad's X) replays a career Legends briefing, as its REPLAY plaque does (#474).
    private bool StepLogbook(OriginalLogbookScreen logbook, MenuCommands commands) =>
        (commands.PreviousTab != commands.NextTab && logbook.StepTab(commands.NextTab ? 1 : -1))
        || (commands.PreviousFilter != commands.NextFilter && logbook.StepFilter(commands.NextFilter ? 1 : -1))
        || (commands.Contents && _screen == OriginalScreen.CareerBriefing && logbook.ReplayBriefing());

#pragma warning disable SA1202 // ApplyFrame above stays beside the Step that delegates to it.
    /// <summary>The screen as a composed board in the authored space, a standing dialog over it
    /// and the pointer drawn last.</summary>
    public ComposedBoard Compose()
    {
        _rest.End();
        var rows = Rows;
        int focus = EnsureFocus(rows);
        // Under a dialog the screen is drawn from its own rows with nothing focused. The dialog's
        // answers are the rows the pointer and the cursor see.
        var screenRows = _box.Standing == null && !NetInfo.IsOpen ? rows : ScreenRows();
        int screenFocus = _box.Standing == null && !NetInfo.IsOpen ? focus : -1;
        var layers = new BoardLayers();
        ComposeMovie(layers.Backdrop);
        var main = _layout.Screen(OriginalAvailability.MainMenuSection);
        var screenModule = ModuleFor(_screen);
        bool ownPage = _screen is OriginalScreen.Options or OriginalScreen.SeatPlane or OriginalScreen.Credits
            || screenModule != null;
        if (!ownPage && main?.Widget("MM_LOGO") is { Art.Count: > 0 } logo)
        {
            layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, logo.Art[0], logo.Frames), logo.Int("X"), logo.Int("Y")));
        }

        if (_screen == OriginalScreen.TopLevel && main?.Widget("BFRAME") is { Art.Count: > 0 } structure)
        {
            layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, structure.Art[0], structure.Frames), structure.Int("X"), structure.Int("Y")));
        }

        switch (_screen)
        {
            case var _ when screenModule != null:
                screenModule.Compose(screenRows, screenFocus, layers);
                break;
            case OriginalScreen.SeatPlane:
                ComposeSeatPlane(focus, layers);
                break;
            case OriginalScreen.Options:
                ComposeOptions(layers);
                break;
            case OriginalScreen.Credits:
                ComposeCredits(layers);
                break;
        }

        if (!ownPage || _screen is OriginalScreen.Options or OriginalScreen.Credits)
        {
            ComposeRows(screenRows, screenFocus, layers);
        }

        // A network box stands over the page, and a messagebox over both.
        if (NetInfo.IsOpen)
        {
            NetInfo.Compose(_box.Standing == null ? rows : BuildRows(), _box.Standing == null ? focus : -1, layers);
        }

        // The box centres on the board just composed; its rows are re-read at that shift.
        _box.Shift = (layers.AuthoredWidth - CSVM.Display.BoardFit.AuthoredWidth) / 2f;
        _box.Compose(_box.Rows(), focus, _hover, _pressed, _pointer, layers.Overlays);

        if (_pointer is { } at)
        {
            layers.Overlays.Add(new BoardPanel(
                Array.Empty<BoardFill>(),
                new[] { new BoardPicture(_pointerLive ? _activePointer : _passivePointer, at.X, at.Y) },
                Array.Empty<BoardLine>()));
        }

        return new ComposedBoard(layers.Pictures, layers.Strokes, layers.Lines, layers.Plaques, layers.Notes,
            backdrop: layers.Backdrop, fills: layers.Fills, overlays: layers.Overlays)
        {
            AuthoredWidth = layers.AuthoredWidth,
        };
    }
#pragma warning restore SA1202

    private static OriginalPreferencesInks ReadPreferencesInks(MenuLayout layout, OriginalInks inks)
    {
        var screen = layout.Screen(PreferencesSection);
        var description = screen?.Widget("PF_T_GODESC");
        var title = screen?.Widget("PF_T_TITLE");
        return new OriginalPreferencesInks(
            description != null && description.TryColor("Color", out var text) ? text : inks.Disabled,
            title != null && title.TryColor("Color", out var heading) ? heading : inks.Active);
    }

    private static OriginalInks ReadInks(MenuLayout layout, MenuLayoutWidget? plaque)
    {
        var disabled = layout.GlobalColor("DISABLED") ?? new MenuLayoutColor(255, 188, 188, 188);
        var active = layout.GlobalColor("ACTIVE") ?? new MenuLayoutColor(255, 255, 255, 255);
        var rollover = layout.GlobalColor("ROLLOVER") ?? active;
        var depressed = layout.GlobalColor("DEPRESSED") ?? new MenuLayoutColor(255, 0, 0, 0);
        var labelNormal = plaque != null && plaque.TryColor("ColorActive", out var n) ? n : active;
        var labelRollover = plaque != null && plaque.TryColor("ColorRollover", out var r) ? r : rollover;
        var labelDepressed = plaque != null && plaque.TryColor("ColorDepressed", out var d) ? d : depressed;
        return new OriginalInks(disabled, active, rollover, depressed, labelNormal, labelRollover, labelDepressed);
    }

    // The n-th art a row names as a strip, the shared drop-list rule's own reading. The option
    // pages and the Keys page name their arrows, bars and checkbox strips this way.
    private static BoardArt? StripArt(IReadOnlyList<string> art, int index, int frames = 4) =>
        OriginalDropLists.StripArt(art, index, frames);

    // The pointer bitmaps are named by the globals script, not by any layout row, so they are
    // read off the script-named asset list. The bare file name is the fallback.
    private static string PointerArt(MenuLayout layout, string fileName)
    {
        foreach (var asset in layout.ExternalAssets)
        {
            if (asset.Kind == "file" && asset.Path.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            {
                int slash = asset.Path.LastIndexOf('/');
                return slash >= 0 ? asset.Path[(slash + 1)..] : asset.Path;
            }
        }

        return fileName;
    }

    // A command names the pad or the keyboard by the seat's hint side. A pointer names itself only
    // when it moved or pressed, since a seat reports its standing pointer every frame.
    private static CopyWay FollowCopyWay(CopyWay was, MenuCommands commands, (float X, float Y)? pointer)
    {
        if (commands.MoveX != 0 || commands.MoveY != 0 || commands.Accept || commands.Back
            || commands.Typed.Length > 0 || commands.Erase || commands.Paste)
        {
            return commands.OnPad ? CopyWay.Pad : CopyWay.Keys;
        }

        return commands.Pointer is { } at && (at.Clicked || pointer != (at.X, at.Y)) ? CopyWay.Pointer : was;
    }

    // A strip's one-frame size from this shell's own measurer, the shared reading.
    private (float Width, float Height) StripSize(BoardArt? art, float fallbackWidth, float fallbackHeight) =>
        StripMeasure.StripSize(art, Measure, fallbackWidth, fallbackHeight);

    // One of a section's own button strips as a row, at its authored corner in its measured size.
    private void AddStrip(MenuLayoutScreen screen, List<OriginalRow> rows, string key, OriginalRowKind kind, bool enabled, int column)
    {
        if (screen.Widget(key) is not { } widget)
        {
            return;
        }

        var art = StripArt(widget.Art, 0, widget.Frames);
        var size = StripSize(art, FallbackButtonWidth, FallbackButtonHeight);
        rows.Add(new OriginalRow(key, widget.Text ?? string.Empty, kind, widget.Int("X"), widget.Int("Y"),
            size.Width, size.Height, enabled, column, art));
    }

    // Puts the focus on the row carrying a key, when the current rows have it.
    private void FocusKey(string key)
    {
        var rows = Rows;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Key == key)
            {
                _focus[(int)_screen] = i;
                return;
            }
        }
    }

    // A thumb drag. A click on a list's thumb takes hold of it, and while the button stays down
    // the window follows the pointer down the track. Letting go ends it. True while one holds.
    private bool DragThumb(MenuPointer pointer, ref bool changed)
    {
        if (_drag is { } drag)
        {
            if (!pointer.Pressed)
            {
                _drag = null;
                changed = true;
                return false;
            }

            foreach (var list in Lists)
            {
                if (list.Key != drag.Key)
                {
                    continue;
                }

                int top = list.Window.TopAfterDrag(drag.StartTop, pointer.Y - drag.StartY);
                if (top != list.Window.Top)
                {
                    list.ScrollTo(top);
                    changed = true;
                }

                return true;
            }

            // The list the drag began on is gone with its screen.
            _drag = null;
            return false;
        }

        if (!pointer.Clicked)
        {
            return false;
        }

        foreach (var list in Lists)
        {
            if (list.Window.OnThumb(pointer.X, pointer.Y))
            {
                _drag = (list.Key, pointer.Y, list.Window.Top);
                _hover = -1;
                changed = true;
                return true;
            }
        }

        return false;
    }

    // The right stick's step moves a list's window a row. The list is the one the focused row stands in,
    // else the first on screen that runs past its window. A list at its end that way takes nothing.
    private bool ScrollList(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        OriginalList? scrolled = null;
        OriginalList? first = null;
        foreach (var list in Lists)
        {
            if (!list.Window.Scrolls)
            {
                continue;
            }

            first ??= list;
            if (scrolled == null && focus >= 0 && focus < rows.Count
                && list.Window.Contains(rows[focus].X + (rows[focus].Width / 2f), rows[focus].Y + (rows[focus].Height / 2f)))
            {
                scrolled = list;
            }
        }

        scrolled ??= first;
        if (scrolled == null)
        {
            return false;
        }

        int top = scrolled.Window.TopAfterWheel(Math.Sign(direction));
        if (top == scrolled.Window.Top)
        {
            return false;
        }

        scrolled.ScrollTo(top);
        return true;
    }

    // A wheel step over a list moves its window by that many rows. The first list containing the
    // pointer takes it, and a list that fits its window ignores it.
    private bool WheelList(MenuPointer pointer)
    {
        foreach (var list in Lists)
        {
            if (!list.Window.Contains(pointer.X, pointer.Y))
            {
                continue;
            }

            int top = list.Window.TopAfterWheel(pointer.Wheel);
            if (top == list.Window.Top)
            {
                return false;
            }

            list.ScrollTo(top);
            return true;
        }

        return false;
    }

    // The rows of a screen that has no page of its own, which are the top level and the
    // Options screen. They draw a decoded strip in its state frame, a paper plaque with its
    // label, and list text. A plaque whose art is missing takes an outlined label. Nothing is
    // focused or pressed while a dialog stands over the screen. A row outside its list's window
    // draws nothing, since the window is what the pointer scrolls.
    private void ComposeRows(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!row.Visible)
            {
                continue;
            }

            bool focused = i == focus;
            bool pressed = focus >= 0 && i == _pressed;
            switch (row.Kind)
            {
                case OriginalRowKind.Button when row.Art != null:
                    int stripFrame = row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0;
                    layers.Plaques.Add(new BoardPlaque(row.Art, row.X, row.Y, i, stripFrame, string.Empty, BoardInk.LabelNormal));
                    break;
                case OriginalRowKind.TextButton:
                    var ink = row.Enabled ? ComposedBoard.PlaqueInk(focused, pressed) : BoardInk.Detail;
                    if (row.Art != null)
                    {
                        int plaqueFrame = row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0;
                        layers.Plaques.Add(new BoardPlaque(row.Art, row.X, row.Y, i, plaqueFrame, row.Label, ink));
                    }
                    else
                    {
                        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 255, 255, 255, 0.6f, Border: true));
                        layers.Lines.Add(new BoardLine(row.Label, row.X, row.Y + 4f, row.Width, RowFont, ink, i, false, BoardJustify.Center));
                    }

                    break;
                default:
                    layers.Lines.Add(new BoardLine(row.Label, row.X + 6f, row.Y + 1f, row.Width - 12f, RowFont,
                        focused ? BoardInk.RowFocused : BoardInk.Row, i));
                    break;
            }
        }
    }

    // The screen's background movie, under everything else it draws. The row places it at its own
    // corner and scales the picture by a percentage of the picture's own size. The measurer answers
    // that size, and no number here does. A movie that does not measure composes nothing, which is
    // this screen with its background missing and the rest of it intact.
    private void ComposeMovie(List<BoardPicture> backdrop)
    {
        if (!MovieSections.TryGetValue(_screen, out string? section)
            || _layout.Screen(section)?.Widget(MovieKey) is not { Art.Count: > 0 } row
            || Measure(row.Art[0]) is not { } size)
        {
            return;
        }

        backdrop.Add(new BoardPicture(
            new BoardArt(BoardArtLibrary.Movie, row.Art[0]), row.Int("X"), row.Int("Y"),
            Width: size.Width * row.Int("ScaleX", 100) / 100f,
            Height: size.Height * row.Int("ScaleY", 100) / 100f));
    }

    // The Options screen's chrome, [@Preferences@]'s own: its logo and background panes, its title
    // and the description beside each page door. The rows themselves (the four doors and RETURN TO
    // MAIN MENU) are drawn by the row loop. With no section the page's own door stands alone over
    // the top level's logo.
    private void ComposeOptions(BoardLayers layers)
    {
        var screen = _layout.Screen(PreferencesSection);
        if (screen == null)
        {
            if (_layout.Screen(OriginalAvailability.MainMenuSection)?.Widget("MM_LOGO") is { Art.Count: > 0 } logo)
            {
                layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, logo.Art[0], logo.Frames), logo.Int("X"), logo.Int("Y")));
            }

            layers.Lines.Add(new BoardLine(Lines.Text("shell.options_heading"), OptionsX, OptionsTop - 44f, 0f, HeadingFont, BoardInk.Heading));
            return;
        }

        foreach (string key in new[] { "PF_LOGO", "PF_BACKGROUND" })
        {
            if (screen.Widget(key) is { Art.Count: > 0 } pane)
            {
                layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, pane.Art[0], Math.Max(1, pane.Frames)), pane.Int("X"), pane.Int("Y")));
            }
        }

        if (screen.Widget("PF_T_TITLE") is { } title)
        {
            layers.Lines.Add(new BoardLine(title.Text ?? "PREFERENCES", title.Int("X"), title.Int("Y"), title.Int("Width"), PreferencesTitleFont,
                BoardInk.Heading, -1, false, title.Int("Justify") == 1 ? BoardJustify.Center : BoardJustify.Left));
        }

        foreach (string key in new[] { "PF_T_GODESC", "PF_T_APDESC", "PF_T_VPDESC", "PF_T_CPDESC" })
        {
            if (screen.Widget(key) is { } description)
            {
                layers.Lines.Add(new BoardLine(description.Text ?? string.Empty, description.Int("X"), description.Int("Y"),
                    description.Int("Width"), PreferencesTextFont, BoardInk.Row));
            }
        }
    }

    private string KeyOf(IReadOnlyList<OriginalRow> rows) => EnsureFocus(rows) is >= 0 and var focus ? rows[focus].Key : string.Empty;

    private int EnsureFocus(IReadOnlyList<OriginalRow> rows)
    {
        int focus = _focus[(int)_screen];
        if (focus >= 0 && focus < rows.Count && rows[focus].Enabled)
        {
            return focus;
        }

        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Enabled)
            {
                _focus[(int)_screen] = i;
                return i;
            }
        }

        _focus[(int)_screen] = -1;
        return -1;
    }

    // An edit box as the keyboard sees it. Its words are read off the row each time, so the echo
    // strip shows them masked wherever the box draws them masked.
    private ScreenKeyboardField KeyboardField(string key) =>
        new(KeyboardOwner, key, string.Empty, () => BoxText(key));

    private string BoxText(string key)
    {
        foreach (var row in Rows)
        {
            if (row.Key == key)
            {
                return row.Label;
            }
        }

        return string.Empty;
    }

    // The byPointer flag is whether the gesture is a pointer release on the row rather than the
    // cursor's Accept. Only an edit box tells the two apart. A click in one puts the caret there
    // and does nothing else. Accept in it takes the box's own default button (MB.JM), which on the
    // profile screen is CM_B_START (docs/formats/campaign-screens.md). A tap or a keyless Accept
    // raises the on-screen keyboard instead, where there is one.
    private MenuExit? Activate(OriginalRow row, List<string> cues, bool byPointer, bool keyless = false)
    {
        if (row.Kind != OriginalRowKind.ListRow)
        {
            cues.Add(OriginalCues.Click);
        }

        // A standing dialog takes the answer whatever screen it stands over.
        if (_box.Standing != null)
        {
            AnswerDialog(row.Key);
            return null;
        }

        if (row.Kind == OriginalRowKind.TextField)
        {
            if ((byPointer || keyless) && ScreenKeyboard.Show(KeyboardField(row.Key)))
            {
                return null;
            }

            if (byPointer)
            {
                return null;
            }

            // A key's Accept is the box's Enter, which is where the typing ends.
            ScreenKeyboard.Hide(KeyboardOwner);
        }

        // A standing network box takes its own rows, which are the only rows while it stands.
        if (NetInfo.IsOpen)
        {
            NetInfo.Activate(row.Key);
            return null;
        }

        switch (_screen)
        {
            case OriginalScreen.TopLevel:
                switch (row.Key)
                {
                    case FreeFlightKey:
                        LocalLobby.Enter(OriginalScreen.FreeFlight);
                        break;
                    case DogfightKey:
                        LocalLobby.Enter(OriginalScreen.Dogfight);
                        break;
                    case JoinBoardKey:
                        JoinBoard.Open();
                        break;
                    case CareerKey:
                        Logbook?.Open();
                        break;
                    case CampaignKey:
                        Campaign.OpenCampaign();
                        break;
                    case "MM_B_INSTANTACTION":
                        InstantAction.OpenInstantAction();
                        break;
                    case MultiplayerKey:
                        Connection.OpenConnection();
                        break;
                    case "MM_B_PREFERENCES":
                        Open(OriginalScreen.Options);
                        break;
                    case CreditsDoorKey:
                        Open(OriginalScreen.Credits);
                        break;
                    case "MM_B_QUIT":
                        return new QuitExit();
                }

                break;
            case OriginalScreen.Credits:
                return ActivateCredits(row);
            case var _ when ModuleFor(_screen) is { } module:
                return module.Activate(row);
            case OriginalScreen.SeatPlane:
                return ActivateSeatPlane(row);
            case OriginalScreen.Options:
                switch (row.Key)
                {
                    case OriginalOptionsScreen.GameOptionsDoorKey:
                        Options.GameOptions.Open();
                        break;
                    case OriginalOptionsScreen.AudioDoorKey:
                        Options.Audio.Open();
                        break;
                    case OriginalOptionsScreen.VideoDoorKey:
                        Options.Video.Open();
                        break;
                    case OriginalOptionsScreen.ControlsDoorKey:
                        Options.Controls.Open();
                        break;
                    case BackKey:
                    case OptionsBackKey:
                        Open(OriginalScreen.TopLevel);
                        break;
                }

                break;
        }

        return null;
    }

    // Back with a dialog standing takes its declining answer, the messagebox script's own Escape.
    // The per-seat screen has its own, whose meaning depends on who pressed it. A module answers it
    // on its own screens, each page's own declining answer. The campaign and the hangar walk their
    // graphs back, and the top level quits as MAINMENU.SCRIPT's Quit does.
    private MenuExit? Back()
    {
        if (_box.Standing is { } dialog)
        {
            AnswerDialog(dialog.Answers[dialog.Answers.Count - 1].Key);
            return null;
        }

        if (NetInfo.IsOpen)
        {
            NetInfo.Back();
            return null;
        }

        if (_screen == OriginalScreen.TopLevel)
        {
            return new QuitExit();
        }

        if (_screen == OriginalScreen.SeatPlane)
        {
            return BackSeatPlane();
        }

        // A module answers Back on its own screens. Instant Action leaves one case to the shell's
        // own way out below: nothing open there and nothing to cancel is its Exit.
        if (ModuleFor(_screen) is { } module && module.Back())
        {
            return null;
        }

        Open(OriginalScreen.TopLevel);
        return null;
    }

    // A standing network box's rows, else the screen's own.
    private IReadOnlyList<OriginalRow> BuildRows()
    {
        if (!NetInfo.IsOpen)
        {
            return ScreenRows();
        }

        var rows = new List<OriginalRow>();
        NetInfo.Rows(rows);
        return rows;
    }

    private IReadOnlyList<OriginalRow> ScreenRows()
    {
        var rows = new List<OriginalRow>();
        switch (_screen)
        {
            case OriginalScreen.TopLevel:
                rows.Add(TextButton(FreeFlightKey, Lines.Text("shell.door_free_flight"), DoorX, DoorY, true, 0));
                rows.Add(TextButton(DogfightKey, Lines.Text("shell.door_dogfight"), DoorX, DogfightDoorY, true, 0));
                rows.Add(TextButton(JoinBoardKey, Lines.Text("shell.door_join_board"), DoorX, JoinBoardDoorY, true, 0));
                if (Logbook != null)
                {
                    rows.Add(TextButton(CareerKey, Lines.Text("shell.door_career"), DoorX, CareerDoorY, true, 0));
                }

                var main = _layout.Screen(OriginalAvailability.MainMenuSection);
                foreach (string key in TopLevelButtons)
                {
                    if (main?.Widget(key) is { } widget)
                    {
                        bool enabled = key is "MM_B_QUIT" or "MM_B_PREFERENCES" or "MM_B_INSTANTACTION" or CreditsDoorKey
                            || (key == CampaignKey && Campaign.CanOpen) || (key == MultiplayerKey && _net != null);
                        rows.Add(Button(widget, enabled));
                    }
                }

                break;
            case OriginalScreen.Credits:
                BuildCreditsRows(rows);
                break;
            case var _ when ModuleFor(_screen) is { } module:
                module.BuildRows(rows);
                break;
            case OriginalScreen.SeatPlane:
                if (_seatPage is { } seatPage)
                {
                    OriginalWidgets.PageRows(
                        seatPage, CurrentCombo, _ => true, _campaignLayout, Measure, rows);
                }

                break;
            case OriginalScreen.Options:
                BuildOptionsRows(rows);
                break;
        }

        return rows;
    }

    // The Options screen over [@Preferences@]. It is the four page doors at their authored corners
    // and the section's own RETURN TO MAIN MENU. The GAME OPTIONS, AUDIO and VIDEO doors are live,
    // CONTROLS disabled since no shared controls option stands behind it. Without the section the
    // three live doors stand alone with a BACK plaque, so the screen is still navigable.
    private void BuildOptionsRows(List<OriginalRow> rows)
    {
        var screen = _layout.Screen(PreferencesSection);
        if (screen == null)
        {
            rows.Add(TextButton(OriginalOptionsScreen.GameOptionsDoorKey, Lines.Text("shell.door_game_options"), OptionsX, OptionsTop, true, 0));
            rows.Add(TextButton(OriginalOptionsScreen.AudioDoorKey, Lines.Text("shell.door_audio"), OptionsX, OptionsTop + OptionsPitch, true, 0));
            rows.Add(TextButton(OriginalOptionsScreen.VideoDoorKey, Lines.Text("shell.door_video"), OptionsX, OptionsTop + (2f * OptionsPitch), true, 0));
            rows.Add(TextButton(BackKey, Lines.Text("shell.door_back"), OptionsX, OptionsTop + (3f * OptionsPitch), true, 0));
            return;
        }

        foreach (string key in PreferencesPageKeys)
        {
            if (screen.Widget(key) is { } door)
            {
                rows.Add(Button(door, key != OriginalOptionsScreen.ControlsDoorKey || _controls != null));
            }
        }

        if (screen.Widget(OptionsBackKey) is { } back)
        {
            rows.Add(Button(back, true));
        }
        else
        {
            rows.Add(TextButton(BackKey, Lines.Text("shell.door_back"), OptionsX, OptionsTop, true, 0));
        }
    }

    private OriginalRow Button(MenuLayoutWidget widget, bool enabled)
    {
        string art = widget.Art.Count > 0 ? widget.Art[0] : string.Empty;
        int frames = Math.Max(1, widget.Frames);
        var size = Measure(art);
        float width = size?.Width ?? FallbackButtonWidth;
        float height = size != null ? (float)Math.Floor(size.Value.Height / (float)frames) : FallbackButtonHeight;
        return new OriginalRow(widget.Key, string.Empty, OriginalRowKind.Button, widget.Int("X"), widget.Int("Y"),
            width, height, enabled, 0, art.Length > 0 ? new BoardArt(BoardArtLibrary.Ui, art, frames) : null);
    }

    // The box that marks a focused row on the pages composed over a painted plate. The slider row
    // and the dropdown rows that take boxOnFocus share it, so one outline covers every marked row
    // there. It is the layout's own DISABLED grey rather than the dropdown's authored black, which
    // on dark paint is a dark line nobody sees. It is a mark rather than standing chrome, so only
    // the row the cursor is on ever carries it. The <paramref name="outset"/> argument stands the
    // outline that many pixels clear of the row, for a row whose art fills its own rectangle.
    private BoardFill FocusBox(OriginalRow row, float outset = 0f)
    {
        var mark = Inks.Disabled;
        return new BoardFill(
            row.X - outset, row.Y - outset, row.Width + (2f * outset), row.Height + (2f * outset),
            mark.R, mark.G, mark.B, 0.75f, Border: true);
    }

    // A slider as drawn: the slot, then the thumb at the value's own place on it. The thumb is one
    // frame with no focused or pressed state, so focus is the focus box and the wash under it.
    // ⚠ Do not drop either half of that pair, nor the unmeasured-art rectangles. The box is the
    // readable half, the wash is the region it encloses, and the rectangles are how the level
    // still shows. The readings are in docs/menu-presentations.md and docs/org/menu-inventory.md.
    private void ComposeSlider(OriginalRow row, bool focused, BoardLayers layers)
    {
        if (row.Slider is not { } slider)
        {
            return;
        }

        var track = slider.Track;
        if (focused)
        {
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, 0.10f));
            layers.Fills.Add(FocusBox(row));
        }

        float thumbX = track.ThumbX(slider.Value);
        if (slider.Slot != null && row.Art != null && Measure(slider.Slot.Name) != null && Measure(row.Art.Name) != null)
        {
            layers.Pictures.Add(new BoardPicture(slider.Slot, track.X, track.Y));
            layers.Pictures.Add(new BoardPicture(row.Art, thumbX, track.ThumbY));
            return;
        }

        layers.Fills.Add(new BoardFill(track.X, track.Y, track.Width, track.Height, 255, 255, 255, 0.6f, Border: true));
        layers.Fills.Add(new BoardFill(thumbX, track.ThumbY, track.ThumbWidth, track.ThumbHeight, 255, 255, 255, 0.6f));
    }

    // One row of a page over a painted plate as drawn. ⚠ The dropdown's box is the focus mark, not
    // standing chrome. It draws a dropdown's value in its box, a slider, and the two plaque kinds.
    // A permanent black rectangle over a plate's paint, around boxes the layout authors at
    // differing widths, reads as chrome nobody chose. As a mark it is the one the slider row uses,
    // so one vocabulary covers every marked row. The paper pages print the box every frame instead
    // (OriginalInstantActionScreen.ComposeRow); the hangar's rows fall through here.
    private void ComposePlateRow(OriginalRow row, bool focused, bool pressed, int index, BoardLayers layers)
    {
        switch (row.Kind)
        {
            case OriginalRowKind.Dropdown:
                // No wash under this one. The dropdown's box encloses the plate's own recessed
                // groove and the value written in it, so it already has a region. The slider's
                // encloses flat paint and needs one. A wash that changes nothing is noise.
                if (focused)
                {
                    layers.Fills.Add(FocusBox(row));
                }

                float arrowWidth = 0f;
                if (row.Art != null)
                {
                    var size = StripSize(row.Art, FallbackArrowWidth, FallbackArrowHeight);
                    arrowWidth = size.Width;
                    int frame = row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0;
                    layers.Pictures.Add(new BoardPicture(row.Art, row.X + row.Width - size.Width, row.Y + ((row.Height - size.Height) / 2f), frame));
                }

                layers.Lines.Add(new BoardLine(row.Label, row.X + 4f, row.Y + 2f, Math.Max(1f, row.Width - arrowWidth - 6f), PlateItemFont,
                    focused ? BoardInk.RowFocused : BoardInk.Row, index));
                break;
            case OriginalRowKind.Slider:
                ComposeSlider(row, focused, layers);
                break;
            case OriginalRowKind.TextButton when row.Art != null:
                int labelFrame = row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0;
                var ink = row.Enabled ? ComposedBoard.PlaqueInk(focused, pressed) : BoardInk.Detail;
                layers.Plaques.Add(new BoardPlaque(row.Art, row.X, row.Y, index, labelFrame, row.Label, ink));
                break;
            case OriginalRowKind.Button when row.Art != null:
                int stripFrame = row.Enabled ? ComposedBoard.PlaqueFrame(row.Art.Frames, focused, pressed) : 0;
                layers.Plaques.Add(new BoardPlaque(row.Art, row.X, row.Y, index, stripFrame, string.Empty, BoardInk.LabelNormal));
                break;
        }
    }

    private OriginalRow TextButton(string key, string label, float x, float y, bool enabled, int column)
    {
        var size = PlaqueSize();
        return new OriginalRow(key, label, OriginalRowKind.TextButton, x, y, size.Width, size.Height, enabled, column, _plaque);
    }

    private (float Width, float Height) PlaqueSize()
    {
        if (_plaque == null || Measure(_plaque.Name) is not { } size)
        {
            return (FallbackPlaqueWidth, FallbackPlaqueHeight);
        }

        return (size.Width, (float)Math.Floor(size.Height / (float)Math.Max(1, _plaque.Frames)));
    }

    private (int Width, int Height)? Measure(string art)
    {
        if (art.Length == 0)
        {
            return null;
        }

        if (!_sizes.TryGetValue(art, out var size))
        {
            size = _measure(art);
            _sizes[art] = size;
        }

        return size;
    }

    // A one-answer box's OK, the credits screen's About box being the shell's own one raise.
    private OriginalDialogAnswer Ok() => _box.Ok();

    private void RaiseDialog(string message, DialogIcon icon, params OriginalDialogAnswer[] answers) =>
        RaiseDialog(null, message, icon, answers);

    // A raise in another widget set, which the credits screen's About box is drawn from. A box opens
    // on its first answer, the left button MESSAGEBOX.SCRIPT focuses for the plain 0x4 and 0x8
    // masks. Back still takes the last one, the answer the script's own Escape posts for every mask.
    private void RaiseDialog(
        CampaignBoards.DialogChrome? chrome, string message, DialogIcon icon, params OriginalDialogAnswer[] answers)
    {
        // Over a standing box on the same screen, the focus showing is that box's, not the screen's.
        int focus = _box.Standing != null && _boxScreen == _screen ? _box.FocusBefore : _focus[(int)_screen];
        _boxScreen = _screen;
        _box.Raise(chrome, message, icon, focus, answers);
        _hover = -1;
        _pressed = -1;
        _armed = null;
        _focus[(int)_screen] = 0;
    }

    // The box taken down on one answer. The focus the raise took goes back before the answer runs,
    // so an answer that raises another box remembers the screen's own focus.
    private void AnswerDialog(string key)
    {
        if (!_box.Take(key, out var answer))
        {
            return;
        }

        _focus[(int)_screen] = _box.FocusBefore;
        answer?.Run?.Invoke();
    }

#pragma warning disable SA1201 // Explicit, since the interface's own vocabulary (Screen,
    // FocusedRow, RaiseDialog, ...) is narrower and sometimes differently named than the shell's
    // public one. It is grouped here rather than beside each member it wraps, the seam being the
    // screen modules' alone to see.
    OriginalScreen IOriginalScreenHost.Screen => _screen;

    bool IOriginalScreenHost.DialogOpen => _box.Standing != null;

    string IOriginalScreenHost.FocusedKey => FocusedKey;

    int IOriginalScreenHost.FocusedRow
    {
        get => _focus[(int)_screen];
        set => _focus[(int)_screen] = value;
    }

    int IOriginalScreenHost.PressedRow => _pressed;

    int IOriginalScreenHost.HoveredRow => _hover;

    CopyWay IOriginalScreenHost.CopyWay => _copyWay;

    Display.ControlLine IOriginalScreenHost.Hint(Bindings.InputAction action) => Hints?.Invoke("%1", action) ?? Display.ControlLine.Empty;

    int IOriginalScreenHost.FocusBeforeDialog => _box.FocusBefore;

    (float X, float Y)? IOriginalScreenHost.Pointer => _pointer;

    OriginalPress IOriginalScreenHost.Press => _press;

    CSVM.Flight.Hangar.CustomPlaneStore? IOriginalScreenHost.CampaignPlanes => Campaign.Planes;

    CSVM.Mech3.Files.UiStrings IOriginalScreenHost.MenuStrings => MenuStrings;

    bool IOriginalScreenHost.CanBuildPlane => Hangar != null && _planes != null;

    void IOriginalScreenHost.Open(OriginalScreen screen) => Open(screen);

    void IOriginalScreenHost.FocusKey(string key) => FocusKey(key);

    void IOriginalScreenHost.RaiseDialog(string message, DialogIcon icon, params OriginalDialogAnswer[] answers) =>
        RaiseDialog(message, icon, answers);
#pragma warning restore SA1201

    void IOriginalScreenHost.CloseDialog() => _box.Close();

    void IOriginalScreenHost.Frame(MenuCommands commands) => Step(commands);

    void IOriginalScreenHost.PlayFilm(Action<Action> play, Action then) => _film.Play(play, then);

    (int Width, int Height)? IOriginalScreenHost.Measure(string art) => Measure(art);

    void IOriginalScreenHost.ResumeCampaign() => Campaign.ResumeCampaign();

    void IOriginalScreenHost.RefreshInstantActionRoster() => InstantAction.RefreshRoster();

    void IOriginalScreenHost.RefreshRosterFromStore() => RefreshRosterFromStore();

    void IOriginalScreenHost.FollowEditedPlane(string from, string to, bool refitted)
    {
        RefreshRosterFromStore((from, to, refitted));
        InstantAction.FollowEditedBuild(from, to);
    }

    void IOriginalScreenHost.OpenHangar(IHangarWallet? wallet) => OpenHangar(wallet);

    void IOriginalScreenHost.OpenPlaneList() => Hangar?.OpenPlaneList();

    void IOriginalScreenHost.ImportOriginalPlanes() => Hangar?.ImportOriginalPlanes();

    MenuExit? IOriginalScreenHost.BeginSeatWalk() => BeginInstantActionSeatWalk();

    int IOriginalScreenHost.CheatedMission(int ordinary) => _cheats.Mission(ordinary);

    BoardPanel? IOriginalScreenHost.SeatPanel(bool onPaper) => CampaignSeatPanel(onPaper);

    void IOriginalScreenHost.ComposeGenericRow(OriginalRow row, bool focused, bool pressed, int index, BoardLayers layers) =>
        ComposePlateRow(row, focused, pressed, index, layers);

    OriginalRow IOriginalScreenHost.PlaqueRow(string key, string label, int row, bool enabled, int column) =>
        TextButton(key, label, OptionsX, OptionsTop + (row * OptionsPitch), enabled, column);

    void IOriginalScreenHost.ComposePlainPage(string heading, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        layers.Lines.Add(new BoardLine(heading, OptionsX, OptionsTop - 44f, 0f, HeadingFont, BoardInk.Heading));
        ComposeRows(rows, focus, layers);
    }

    BoardFill IOriginalScreenHost.FocusMark(OriginalRow row) => FocusBox(row);
}
