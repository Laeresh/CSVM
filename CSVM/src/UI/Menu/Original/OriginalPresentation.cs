using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Net;
using CSVM.Session;
using CSVM.Session.Campaign;
using CSVM.Session.InstantAction;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Hangar;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The Original presentation: <see cref="OriginalShell"/> drawn through a <see cref="ComposedBoardView"/>
/// on the board layer, registered under <see cref="PresentationId.Original"/>, with
/// <see cref="Activate"/> building the layer on the first call. It refreshes the shared roster from
/// the saved-plane store and stands the shell on the destination's screen on every call.
/// Each <see cref="Tick"/> keeps the pad roster in step and reads the join board's sign-on gestures
/// on the one screen that opens them (<see cref="OriginalShell.JoiningOpen"/>). It then polls every
/// seat and maps a pointer from window pixels into the authored space through
/// <see cref="BoardFit"/>. It steps the shell per seat, requests its cues and hands its exit to the
/// host. The OS pointer is hidden while the presentation is on screen, since the shell draws the
/// original's own.
/// </summary>
public sealed class OriginalPresentation : IMenuPresentation
{
    /// <summary>The aid value that opens the Free Flight screen.</summary>
    public const string FreeFlightAid = "free-flight";

    /// <summary>The aid value that opens the Dogfight screen.</summary>
    public const string DogfightAid = "dogfight";

    /// <summary>The Free Flight aid's argument that presses FLY's walk, so with <c>--debug-join</c>
    /// the per-seat aircraft screen shows.</summary>
    public const string SeatPlaneAid = "seat-plane";

    /// <summary>The aid value that opens the Options screen.</summary>
    public const string OptionsAid = "options";

    /// <summary>The aid value that opens the Game Options page behind it.</summary>
    public const string GameOptionsAid = "game-options";

    /// <summary>The Game Options aid's argument that leaves its Difficulty dropdown standing open.</summary>
    public const string GameOptionsOpenAid = "open";

    /// <summary>The Game Options aid's argument that scrolls its window to the foot, onto Modding Folder.</summary>
    public const string GameOptionsScrolledAid = "scrolled";

    /// <summary>The Game Options aid's argument that opens the Modding Folder list at the window's foot.</summary>
    public const string GameOptionsFoldersAid = "folders";

    /// <summary>The Game Options aid's argument that opens the Modding Folder row's folder dialog.</summary>
    public const string GameOptionsChooseAid = "choose";

    /// <summary>The Game Options aid's argument that opens the HUD layout editor over its preview.</summary>
    public const string GameOptionsHudLayoutAid = "hud-layout";

    /// <summary>The aid value that opens the AUDIO page behind the Preferences page's second door.</summary>
    public const string AudioAid = "audio";

    /// <summary>The AUDIO aid's argument that stands its four sliders at four distinct levels.</summary>
    public const string AudioMixedAid = "mixed";

    /// <summary>The aid value that opens the VIDEO page behind the Preferences page's third door.</summary>
    public const string VideoAid = "video";

    /// <summary>The VIDEO aid's argument that leaves its Enhanced Graphics checkbox checked.</summary>
    public const string VideoCheckedAid = "checked";

    /// <summary>The VIDEO aid's argument that leaves the Resolution list standing open, the one
    /// leaf list whose items can outrun the window its own row authors.</summary>
    public const string VideoOpenAid = "open";

    /// <summary>The VIDEO aid's argument that scrolls the dropdown window onto View Distance.</summary>
    public const string VideoScrolledAid = "scrolled";

    /// <summary>The aid value that opens the CONTROLS page behind the Preferences page's fourth
    /// door.</summary>
    public const string ControlsAid = "controls";

    /// <summary>The aid value that opens the KEYS AND BUTTONS page behind the CONTROLS page's own
    /// door, on its first category tab.</summary>
    public const string KeysAid = "keys";

    /// <summary>The suffix after a KEYS aid's category, <c>keys:movement:sticks</c>. It poses long
    /// and shared captions on the first rows (<see cref="OriginalKeysPage.PoseStickCaptions"/>),
    /// so the cells' marquee is shot with no stick connected.</summary>
    public const string KeysSticksAid = "sticks";

    /// <summary>The aid value that opens the credits screen behind the top level's fifth row.</summary>
    public const string CreditsAid = "credits";

    /// <summary>The credits aid's argument that leaves the About box standing over the screen.</summary>
    public const string CreditsAboutAid = "about";

    /// <summary>The aid value that opens the Instant Action screen.</summary>
    public const string InstantActionAid = "instant-action";

    /// <summary>The Instant Action aid's argument that leaves its Pilot Plane list standing open.</summary>
    public const string InstantActionPilotPlaneAid = "pilot-plane";

    /// <summary>The Instant Action aid's argument that opens its Weapon Loadout for the pilot.</summary>
    public const string InstantActionLoadoutAid = "weapon-loadout";

    /// <summary>The Instant Action aid's argument that stands its remake-only lives control at the
    /// count a further <c>:n</c> names, and at Unlimited when it names none.</summary>
    public const string InstantActionLivesAid = "lives";

    /// <summary>The Instant Action aid's argument that picks stunt flying and focuses the race time
    /// control, which shows once <c>--debug-join</c> has seated a second pilot.</summary>
    public const string InstantActionRaceTimeAid = "race-time";

    /// <summary>The Instant Action aid's argument that puts a bot row on the join board and picks
    /// stunt flying. The race toggle stands on, with the cursor on it.</summary>
    public const string InstantActionRaceBotsAid = "race-bots";

    /// <summary>The Instant Action aid's argument that picks stunt flying and opens the Course list,
    /// which the first environment's shipped sample course fills.</summary>
    public const string InstantActionCourseAid = "course";

    /// <summary>The Instant Action aid's argument that stands the race bots pose with the cursor on
    /// the join board door instead. No other shot shows the door focused.</summary>
    public const string InstantActionJoinBoardDoorAid = "join-board-door";

    /// <summary>The aid value that opens the Instant Action wrap-up page on a sample completed run,
    /// the page a flown mission's ending lands on.</summary>
    public const string InstantActionWrapupAid = "instant-action-wrapup";

    /// <summary>The wrap-up aid's argument that shows the failed outcome instead of the complete
    /// one, the two headlines being the page's only difference between them.</summary>
    public const string InstantActionWrapupFailedAid = "failed";

    /// <summary>The wrap-up aid's argument that shows a seventeen-zone stunt run, the longest the
    /// install ships, whose splits take more than one post-it.</summary>
    public const string InstantActionWrapupLongAid = "long";

    /// <summary>The wrap-up aid's argument that shows the sample run with a stand-in photograph
    /// per zone, every one landed.</summary>
    public const string InstantActionWrapupPhotosAid = "photos";

    /// <summary>The wrap-up aid's argument that shows the seventeen-zone run with a stand-in
    /// photograph per zone, the last one still on its way.</summary>
    public const string InstantActionWrapupLongPhotosAid = "long-photos";

    /// <summary>The aid value that opens the join board, <c>join-board</c> alone for an empty
    /// manifest or <c>join-board:N</c> with that many entries posed as signed on.</summary>
    public const string JoinBoardAid = "join-board";

    /// <summary>The join board aid's suffix, <c>join-board:N:bots</c>, that stands five bot rows
    /// under the articles.</summary>
    public const string JoinBoardBotsAid = "bots";

    /// <summary>The join board aid's suffix, <c>join-board:N:bot</c>, that also opens the Edit Bot
    /// panel on one of them.</summary>
    public const string JoinBoardBotAid = "bot";

    /// <summary>The aid value that opens the hangar's name screen on a fresh build.</summary>
    public const string PlaneNameAid = "plane-name";

    /// <summary>The aid value that opens the Plane Construction hub on its airframe tab.</summary>
    public const string PlaneConstructionAid = "plane-construction";

    /// <summary>The Plane Construction aid's argument that leaves its airframe list standing open
    /// with a row other than the standing pick under the cursor, so the shot shows the hub's
    /// figures previewing that row.</summary>
    public const string PlaneConstructionOpenAid = "open";

    /// <summary>The Plane Construction aid's argument that builds past the airframe's weight
    /// capacity, so the shot shows the reddened CURRENT WEIGHT.</summary>
    public const string PlaneConstructionOverweightAid = "overweight";

    /// <summary>The Plane Construction aid's argument that leaves the airframe-defaults question
    /// standing: an engine is hand-picked so the build is edited, then the airframe swapped, which
    /// is the only way the question is raised.</summary>
    public const string PlaneConstructionDefaultsAid = "defaults";

    /// <summary>The Plane Construction aid's argument that opens the hardpoints tab with two rockets
    /// on the left wing and three on the right. The live picture's stores are judged on it.</summary>
    public const string PlaneConstructionRocketsAid = "rockets";

    /// <summary>The Plane Construction aid's argument that picks the first plane mod's airframe row
    /// (<c>--mods=</c>) and stands the airframe list open on it. Without a mod it is the plain hub.</summary>
    public const string PlaneConstructionModAid = "mod";

    /// <summary>The aid value that opens the hub's paint tab on a Fury in Fortune Hunters colours.</summary>
    public const string PlanePaintAid = "plane-paint";

    /// <summary>The paint aid's argument that leaves the nose decal list standing open, which is
    /// the five-across grid of tiles over the page rather than a list under its box.</summary>
    public const string PlanePaintDecalsAid = "decals";

    /// <summary>The paint aid's argument that puts the Fury's last paint job on (<c>--mods=</c>) and leaves
    /// the pattern list open on it. Without a job it is the last pattern.</summary>
    public const string PlanePaintJobAid = "job";

    /// <summary>The aid value that opens the hub's construction totals page.</summary>
    public const string PlanePurchaseAid = "plane-purchase";

    /// <summary>The aid value that opens the hangar's inventory.</summary>
    public const string PlaneInventoryAid = "plane-inventory";

    /// <summary>The aid value that opens the two-player profile screen with DELETE PLAYER pressed,
    /// the two-answer messagebox standing over it.</summary>
    public const string CampaignDeleteAid = "campaign-delete";

    /// <summary>The aid value that opens the cabin with its network door open over the aids'
    /// loopback door. Its first colon argument is how many guests are on the wire. A second,
    /// <c>code</c> or <c>offline</c>, poses a master server that listed it or one it cannot reach.
    /// </summary>
    public const string CampaignCoopAid = "campaign-coop";

    /// <summary>The aid value that stands HOST CO-OP's GAME INFORMATION over the cabin, posed with
    /// the aids' sample game.</summary>
    public const string CampaignCoopAskAid = "campaign-coop-ask";

    /// <summary>The aid value that shows a joined co-op guest following the aids' loopback host.
    /// Its colon argument names the host's board: cabin (the default), briefing, flightcheck,
    /// ready, planeselection, ammo or debrief.</summary>
    public const string CampaignCoopGuestAid = "campaign-coop-guest";

    /// <summary>The aid value that shows a co-op host's flight check with two guests on the aids'
    /// loopback wire. The first is Ready and the second not, so FLY MISSION waits.</summary>
    public const string CampaignCoopReadyAid = "campaign-coop-ready";

    /// <summary>The aid value that shows the career's flight check with its co-op door open. Two guests on the aids'
    /// loopback wire each fly a wingman's seat (phase 6 C23).</summary>
    public const string CareerCoopAid = "career:flight-coop";

    /// <summary>The aid value of <see cref="CareerCoopAid"/> after the first guest asked for the third wingman's seat (#482).</summary>
    public const string CareerCoopPickedAid = CareerCoopAid + ":picked";

    /// <summary>The aid value that shows a co-op guest's page while its host flies a career, after a met sortie.</summary>
    public const string CareerCoopGuestAid = "career:coop-guest";

    /// <summary>The aid value that shows a co-op guest on its career host's flight check, flying seat 2 beside a Ready
    /// guest on seat 3. Its colon argument briefing shows the briefing, planes the guest's plane list, seat the cursor on
    /// the seat the guest may take (#482).</summary>
    public const string CareerCoopGuestSortieAid = "career:coop-guest-sortie";

    /// <summary>The aid value that shows a co-op guest's page over its career host's last save (G68). Its colon argument
    /// opens that career's tab by its rail word, such as contracts.</summary>
    public const string CareerCoopGuestLogAid = "career:coop-guest-log";

    /// <summary>The aid value that shows a co-op guest's debrief of the debrief pose's sortie, the second plane its own (G69).</summary>
    public const string CareerCoopGuestDebriefAid = "career:coop-guest-debrief";

    /// <summary>The aid value that opens the Multiplayer Games list over the session's own door.</summary>
    public const string ConnectionAid = "connection";

    /// <summary>The aid value that opens the games list over a LAN answering with the aids' sample
    /// games.</summary>
    public const string ConnectionGamesAid = "connection-games";

    /// <summary>The <see cref="ConnectionGamesAid"/> argument for a LAN that answers nothing, so the
    /// empty list says Searching.</summary>
    public const string ConnectionSearchingAid = "searching";

    /// <summary>The <see cref="ConnectionGamesAid"/> argument for a door with no LAN socket and no
    /// master server, so the empty list says no search can open.</summary>
    public const string ConnectionOfflineAid = "offline";

    /// <summary>The <see cref="ConnectionGamesAid"/> argument that picks the first sample game.</summary>
    public const string ConnectionPickedAid = "picked";

    /// <summary>The <see cref="ConnectionGamesAid"/> argument that puts the cursor on Build Custom
    /// Plane.</summary>
    public const string ConnectionBuildAid = "build";

    /// <summary>The <see cref="ConnectionAid"/> argument that stands GAME INFORMATION over the page,
    /// posed with the aids' sample game.</summary>
    public const string GameInfoAid = "gameinfo";

    /// <summary>The <see cref="ConnectionAid"/> argument that stands PLAYER INFORMATION over the
    /// page, posed with the aids' sample callsign and voice.</summary>
    public const string PlayerInfoAid = "playerinfo";

    /// <summary>The <see cref="ConnectionAid"/> argument that stands the Join by Code box over the
    /// page on a door with a master server, the sample code in its box.</summary>
    public const string JoinCodeAid = "code";

    /// <summary>The aid value that opens the Multiplayer Lobby over the aids' loopback wire with two
    /// guests on it. Its first colon argument names the view: host (the default), guest (Ready) or
    /// waiting (a guest not yet Ready). The second names the tab or pose, mission by default, and a
    /// third, <c>code</c> or <c>offline</c>, what the host's master server does. Each value is
    /// listed in <c>docs/org/menu-inventory.md</c>.</summary>
    public const string LobbyAid = "lobby";

    /// <summary>The campaign aid values, each over the scratch profile store. They are the empty and
    /// two-player profile screens, the cabin, the contents, the book and the briefing with its
    /// seconds. Then the flight check, ammo and plane selection, the hangar over the wallet with its
    /// tab, and <see cref="CampaignDeleteAid"/>.</summary>
    public static readonly IReadOnlyList<string> CampaignAids = new[]
    {
        "campaign-empty", "campaign-roster", "campaign-cabin", "campaign-previous", "campaign-scrapbook",
        "campaign-briefing", "campaign-flightcheck", "campaign-ammo", "campaign-planeselection", "campaign-hangar",
        CampaignDeleteAid, CampaignCoopAid, CampaignCoopAskAid, CampaignCoopGuestAid, CampaignCoopReadyAid,
    };

    /// <summary>The cabin's palette: the shared cabin board's, with the mission pull-down's words
    /// in the paper forms' list inks. <c>PASSENGERCABIN.SCRIPT</c> gives <c>pc_d_missions</c> the
    /// <c>@shareditems@BUA</c> list, the one the plane selection and ammo screens take, which prints
    /// black on its <c>0xffc8d4e6</c> paper whatever screen it stands on
    /// (<c>docs/formats/campaign-screens.md</c>, "The mission cheat").</summary>
    public static readonly BoardPalette CabinPalette = BoardPalette.Panel with
    {
        Row = BoardPalette.Paper.Row,
        Focus = BoardPalette.Paper.Focus,
    };

    // The aids' scratch build carries this name, so the shots read the same on every machine; it
    // is never committed by an aid.
    private const string AidPlaneName = "Sample Plane";

    // The briefing aid's reveal is advanced in frame-sized slices, since the script blocks on
    // authored waits and cue points and one large step would stand at the first of them.
    private const double AidSlice = 1.0 / 60.0;

    // TUNE: the hangar cover's propeller, its top left in the 800x600 dialog space, at the lower right.
    private const float CoverPropellerX = 744f;
    private const float CoverPropellerY = 544f;

    // The chapter whose archive the HUD layout preview's compass and dials take their art from.
    private const string HudPreviewChapter = "C1";

    // TUNE: the HUD layout preview's plain sky, behind the white outlines and the gold selection.
    private static readonly Color HudPreviewBackdrop = new(0.32f, 0.45f, 0.6f);

    // The campaign-hangar aid's tab argument, each the hub screen it opens on over the wallet.
    private static readonly IReadOnlyDictionary<string, OriginalScreen> CampaignHangarTabs =
        new Dictionary<string, OriginalScreen>(StringComparer.OrdinalIgnoreCase)
        {
            ["airframe"] = OriginalScreen.HangarAirframe,
            ["engine"] = OriginalScreen.HangarEngine,
            ["armor"] = OriginalScreen.HangarArmor,
            ["guns"] = OriginalScreen.HangarGuns,
            ["hardpoints"] = OriginalScreen.HangarHardpoints,
            ["paint"] = OriginalScreen.HangarPaint,
            ["purchase"] = OriginalScreen.HangarPurchase,
        };

    private readonly Node _parent;
    private readonly string _dataRoot;
    private readonly MenuLayout _layout;
    private readonly MenuInput _player1;
    private readonly OriginalArtSizes _sizes;
    // Consumed by the first Activate: an aid names a screen a shot wants, never where a return lands.
    private string _aid;
    private int _debugJoin;
    private CanvasLayer? _layer;
    private ComposedBoardView? _view;

    // The turning leaf's writing, rendered from the faces last captured (CaptureLeaf).
    private SubViewport? _leafCapture;
    private BoardLayers? _leafFaces;
    private ShotViewer? _shotViewer;
    // The Modding Folder row's dialog, built on its first ask. While it stands, and the frame it
    // closes on, the seats' commands are dropped: its own B or Y would otherwise reach the page.
    private InstallPicker? _folderPicker;
    private bool _picking;
    // The HUD Layout row's editor over its flight-less preview, null while none stands. Its seats'
    // commands are dropped as the folder dialog's are.
    private HudLayoutEditor? _hudEditor;
    // The hangar's live plane picture, built while the hub shows under Enhanced. The drag that
    // orbits it is where the pointer stood last frame while the drag holds.
    private HangarPreviewStage? _planePreview;
    private (float X, float Y)? _planeDrag;
    // A blank board with the load screen's turning propeller covers the hub while a stage warms the
    // stock airframes not yet warmed (#407). No seat steps meanwhile.
    private bool _hangarCover;
    private ulong _coverStartMs;
    private OriginalShell? _shell;
    private MenuSeatDevices? _devices;
    private IMenuHost? _host;
    private BoardPalette _palette = BoardPalette.Chalk;
    private BoardPalette _preferencesPalette = BoardPalette.Chalk;
    private BoardPalette _paperPalette = BoardPalette.Paper;
    private BoardPalette _hangarPalette = BoardPalette.Paper;
    private bool _shown;
    private bool _joiningOpen;
    private bool _debugPointerDown;
    // The rebinding pages' seat bookkeeping, null where no shared controls feature is registered.
    private MenuControlsSeats? _controlsSeats;

    // The narration bookkeeping: how many starts the briefing had asked for when playback last
    // began (0 while nothing plays), and whether the reveal was running last frame, so the frame
    // it finishes still repaints.
    private int _narrationStarts;
    private bool _revealRunning;

    /// <summary>A presentation drawing under <paramref name="parent"/> over the art beneath
    /// <paramref name="dataRoot"/>, composed from <paramref name="layout"/>. Its first show opens on
    /// <paramref name="aid"/> (an Original <c>--menu=</c> value or ""), every later one on the
    /// destination. Pads bind over seat 0's poller <paramref name="player1"/>, and the screenshot aid
    /// seats <paramref name="debugJoin"/> device-less players once. The shell's screens read
    /// <paramref name="data"/>, none when null.</summary>
    public OriginalPresentation(
        Node parent, string dataRoot, MenuLayout layout, string aid, MenuInput player1, int debugJoin = 0, Spec.GameData? data = null)
    {
        Data = data ?? Spec.GameData.Empty;
        _parent = parent ?? throw new ArgumentNullException(nameof(parent));
        _dataRoot = dataRoot ?? throw new ArgumentNullException(nameof(dataRoot));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _aid = aid ?? string.Empty;
        _player1 = player1 ?? throw new ArgumentNullException(nameof(player1));
        _debugJoin = debugJoin;
        _sizes = new OriginalArtSizes(_dataRoot, "original presentation");
    }

    public PresentationId Id => PresentationId.Original;

    public bool OnMainMenu => _shell?.Screen == OriginalScreen.TopLevel;

    /// <summary>The shell while built, for the suites that read the screen back.</summary>
    public OriginalShell? Shell => _shell;

    /// <summary>The screenshot aid's pointer (<c>--debug-pointer=</c>) in authored pixels, which
    /// stands in for seat 0's own for the run: a rollover and a held plaque are then shot with
    /// nobody at the controls. Null leaves the mouse alone.</summary>
    public (float X, float Y, bool Down, bool Right)? DebugPointer { get; set; }

    /// <summary>The capture aid <c>--debug-wide-board</c>: every screen composes at
    /// <see cref="BoardFit.WideWidth"/> with a coloured frame on its four edges. A shot then shows
    /// where a wide board ends.</summary>
    public bool DebugWideBoard { get; set; }

    /// <summary>The capture aid <c>--debug-page-overlay</c>: <see cref="PageOverlayProbe"/>'s test
    /// board stands in place of every screen.</summary>
    public bool DebugPageOverlay { get; set; }

    /// <summary>The authored width of the board on show, which the theater screen sizes its quad by.</summary>
    public int BoardWidth => _view?.BoardWidth ?? BoardFit.AuthoredWidth;

    /// <summary>The pad bookkeeping while built, for the suites that read seat 0's claim back.</summary>
    public MenuSeatDevices? Devices => _devices;

    /// <summary>The profile store the Campaign row and the two flight returns open the campaign
    /// over: <c>user://Profiles</c> unless a suite sets a scratch store here, so no driven journey
    /// can write a real player's progress. Read on every open, so it may be set before the first
    /// show or between shows.</summary>
    public CampaignProfileStore? CampaignProfiles { get; set; }

    /// <summary>The saved-plane store the roster, the hangar and Instant Action's custom pilot use.
    /// It is <c>user://Planes</c> unless a suite sets a scratch store here. What a driven journey
    /// sees then never depends on the player's own builds. The first show hands it to the shell,
    /// so it is set with the presentation.</summary>
    public CustomPlaneStore? Planes { get; init; }

    /// <summary>The launch's game data the shell hands its screens.</summary>
    public Spec.GameData Data { get; }

    /// <summary>The viewer showing the wrap-up page's open photograph, for a suite reading it back;
    /// null while the presentation has no layer.</summary>
    internal ShotViewer? PhotoViewer => _shotViewer;

    /// <summary>The board the view last composed, for a suite telling a repaint from a quiet frame:
    /// each recompose hands the view a new one.</summary>
    internal ComposedBoard? ShownBoard => _view?.Board;

    /// <summary>The hangar's live plane picture while it stands, for a suite reading it back.</summary>
    internal HangarPreviewStage? PlanePreview => _planePreview;

    /// <summary>Whether the blank board with the turning propeller covers the hub, for a suite.</summary>
    internal bool HangarCovered => _hangarCover;

    /// <summary>The view the board draws through, for a suite reading its live pictures.</summary>
    internal ComposedBoardView? View => _view;

    private CustomPlaneStore PlaneStore => Planes ?? CustomPlaneStore.UserPlanes();

    /// <summary>The board palette the shell's inks resolve to: list text in the file-wide
    /// disabled grey with the active white for the focused row, plaque labels in the paper
    /// button's own three colours.</summary>
    public static BoardPalette PaletteFor(OriginalInks inks) => new(
        Row: ToColor(inks.Disabled),
        Focus: ToColor(inks.Active),
        Heading: ToColor(inks.Active),
        Detail: ToColor(inks.Disabled),
        LabelNormal: ToColor(inks.LabelNormal),
        LabelRollover: ToColor(inks.LabelRollover),
        LabelActivate: ToColor(inks.LabelDepressed),
        Hint: ToColor(inks.Disabled));

    /// <summary>The Options screen's palette, taken from the Preferences page's authored inks.
    /// ⚠ Do not focus with the page title's colour; the focused row takes the file-wide
    /// <c>ACTIVE</c>. The title is duller than the description cream, so it dims what it
    /// highlights (<c>docs/menu-presentations.md</c>, <c>docs/org/menu-inventory.md</c>).</summary>
    public static BoardPalette PaletteFor(OriginalPreferencesInks inks, OriginalInks labels) => new(
        Row: ToColor(inks.Text),
        Focus: ToColor(labels.Active),
        Heading: ToColor(inks.Title),
        Detail: ToColor(inks.Text),
        LabelNormal: ToColor(labels.LabelNormal),
        LabelRollover: ToColor(labels.LabelRollover),
        LabelActivate: ToColor(labels.LabelDepressed),
        Hint: ToColor(inks.Text));

    /// <summary>The Instant Action screen's palette: every text in the screen's own authored text
    /// colour over its paper background, the button labels in the paper buttons' own tail.</summary>
    public static BoardPalette PaletteFor(OriginalInstantActionInks inks) => new(
        Row: ToColor(inks.Text),
        Focus: ToColor(inks.Text),
        Heading: ToColor(inks.Text),
        Detail: ToColor(inks.Text),
        LabelNormal: ToColor(inks.LabelNormal),
        LabelRollover: ToColor(inks.LabelRollover),
        LabelActivate: ToColor(inks.LabelDepressed),
        Hint: ToColor(inks.Text));

    /// <summary>The plane-construction screens' palette: the right page's authored black text with
    /// the title colour for headings, the tab bar's white labels with the standing tab in its
    /// disabled colour, the left page's white through the dialog ink.</summary>
    public static BoardPalette PaletteFor(OriginalHangarInks inks) => new(
        Row: ToColor(inks.Text),
        Focus: ToColor(inks.Title),
        Heading: ToColor(inks.Title),
        Detail: ToColor(inks.TabCurrent),
        LabelNormal: ToColor(inks.TabLabel),
        LabelRollover: ToColor(inks.TabLabel),
        LabelActivate: ToColor(inks.TabDepressed),
        Hint: ToColor(inks.Text));

    /// <summary>The roster every picker reads: the eleven stock airframes, then the
    /// saved customs, each flying its airframe's stock node.</summary>
    public static IReadOnlyList<MenuAircraft> Roster(IReadOnlyList<CustomPlaneDef> customs) =>
        OriginalRosters.Roster(customs);

    public void Activate(IMenuHost host, MenuReturnDestination destination)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        var setup = host.Features.Get<PlayerSetupFeature>();
        if (_shell == null)
        {
            _devices = new MenuSeatDevices(_player1, setup);
            _shell = new OriginalShell(_layout, host.Features.Get<FreeFlightFeature>(), setup, _sizes.Measure, _devices.FlightPads,
                instantAction: host.Features.Get<InstantActionFeature>(),
                hangar: host.Features.TryGet<HangarFeature>(out var hangar) ? hangar : null,
                planes: PlaneStore,
                campaign: host.Features.TryGet<CampaignFeature>(out var campaign) ? campaign : null,
                profiles: () => CampaignProfiles ?? CampaignProfileStore.UserProfiles(),
                stock: () => StockLoadouts.Load(),
                dataRoot: _dataRoot,
                data: Data,
                options: () => OptionsStore.UserOptions().Load(),
                screenSizes: ResolutionSetting.ScreenSizes,
                screens: MonitorSetting.Screens,
                controls: host.Features.TryGet<ControlsFeature>(out var controls) ? controls : null,
                joinRoster: _devices,
                net: host.Features.TryGet<NetPlayFeature>(out var net) ? net : null,
                netOptions: OptionsStore.UserOptions,
                career: host.Features.TryGet<CareerFeature>(out var career) ? career : null);
            _shell.Hints = (template, action) => _player1.Hint(template, action, otherSide: false);
            _controlsSeats = host.Features.TryGet<ControlsFeature>(out var rebinds) ? new MenuControlsSeats(rebinds) : null;
            _palette = PaletteFor(_shell.Inks);
            _preferencesPalette = PaletteFor(_shell.PreferencesInks, _shell.Inks);
            _paperPalette = PaletteFor(_shell.InstantAction.Inks);
            if (_shell.Hangar != null)
            {
                _hangarPalette = PaletteFor(_shell.Hangar.Inks);
            }
        }

        if (_layer == null)
        {
            _layer = new CanvasLayer { Name = "original_menu", Layer = HudLayers.Board };
            _view = ComposedBoardView.Build(_dataRoot, Data.Rimage);
            _layer.AddChild(_view);
            // The shell polls its own pointer, so the viewer over the page takes no click.
            _shotViewer = ShotViewer.Build(clickCloses: false);
            _layer.AddChild(_shotViewer);
            _parent.AddChild(_layer);
        }

        // Re-reads the roster on every show as well. A plane saved in the hangar or exported by a campaign is
        // offered without a restart, and every seat stays on its own plane.
        _shell.ReturnToTopLevel();
        StopNarration();
        // The pause leaf may have registered these player numbers during a flight. Before the aids,
        // since the Controls and Keys aids register the seats again.
        _controlsSeats?.Forget();
        // Seated before the aid opens its screen, so a pose that walks the seats finds them.
        DebugJoin(setup);
        string aid = _aid;
        _aid = string.Empty;
        if (destination is CabinReturn cabin)
        {
            // The two flight returns reopen the campaign on the user's store and seat the profile
            // the mission wrote; a profile that cannot be read leaves the profile screen showing.
            _shell.Campaign.OpenCampaign();
            if (!_shell.Campaign.ShowCabin(cabin.Profile))
            {
                Log.Warn("ui", $"original presentation: cabin return could not seat '{cabin.Profile}'; the profile screen shows instead");
            }
        }
        else if (destination is InstantActionReturn)
        {
            // The sortie's settings are the feature's, which outlives the flight, so the screen
            // stands on them again; the roster re-read is the door's own.
            _shell.InstantAction.OpenInstantAction();
        }
        else if (destination is FreeFlightReturn)
        {
            _shell.LocalLobby.Enter(OriginalScreen.FreeFlight);
        }
        else if (destination is LocalDogfightReturn)
        {
            _shell.LocalLobby.Enter(OriginalScreen.Dogfight);
        }
        else if (destination is InstantActionWrapupReturn wrapup)
        {
            // The numbers are final at the ending and travel with the destination. The session
            // that counted them is already gone by the time this page draws.
            _shell.Wrapup.ShowWrapup(wrapup.Snapshot);
        }
        else if (destination is DebriefReturn debrief)
        {
            _shell.Campaign.OpenCampaign();
            if (!_shell.Campaign.ShowScrapbook(debrief.Profile, debrief.MissionSeq, debrief.MissionWon, debrief.SkipOffer))
            {
                Log.Warn("ui", $"original presentation: debrief return could not seat '{debrief.Profile}'; the profile screen shows instead");
            }
        }
        else if (destination is CareerDebriefReturn sortie)
        {
            // The result is already applied and saved; the page only shows it.
            if (!(_shell.Logbook?.ShowDebrief(sortie) ?? false))
            {
                Log.Warn("ui", $"original presentation: career debrief return found no open career; the top level shows instead");
            }
        }
        else if (destination is CoopGuestReturn guest)
        {
            // Back onto the host's boards, or onto the games list saying why the link ended.
            if (!_shell.ShowCoopGuest(guest.Attempt))
            {
                _shell.ReturnToConnection();
            }
        }
        else if (destination is LobbyReturn landing)
        {
            // The lobby the match was launched from, on its scores, or the games list saying
            // why the link ended.
            if (!_shell.Lobby.Land(landing.Scores, landing.Race, landing.Cancelled))
            {
                _shell.ReturnToConnection();
            }
        }
        else if (aid.Length > 0 && OpenCampaignAid(aid))
        {
            // A campaign aid over the scratch store.
        }
        else if (aid is CareerCoopAid or CareerCoopPickedAid or CareerCoopGuestAid && _shell.Logbook is { } book
                 && PoseCareerCoop(book, aid == CareerCoopGuestAid, aid == CareerCoopPickedAid))
        {
            // A career co-op aid over the aids' loopback door.
        }
        else if (aid.StartsWith(CareerCoopGuestLogAid, StringComparison.Ordinal) && _shell.Logbook is { } logBook
                 && PoseCareerGuestLog(logBook, aid[CareerCoopGuestLogAid.Length..].TrimStart(':')))
        {
            // A guest browsing its career host's last save, sent over the aids' loopback door.
        }
        else if (aid == CareerCoopGuestDebriefAid && _shell.Logbook is { } debriefBook && PoseCareerGuestDebrief(debriefBook))
        {
            // A guest's debrief, its host's word sent over the aids' loopback door.
        }
        else if (aid.StartsWith(CareerCoopGuestSortieAid, StringComparison.Ordinal) && _shell.Logbook is { } guestBook
                 && PoseCareerGuestSortie(guestBook, aid[CareerCoopGuestSortieAid.Length..].TrimStart(':')))
        {
            // A guest on its career host's sortie screens, the host's draft sent over the aids' loopback door.
        }
        else if (aid.Length > 0 && (_shell.Logbook?.Pose(aid) ?? false))
        {
            // A career aid over the scratch store the launcher gave the feature.
        }
        else
        {
            switch (aid)
            {
                case CampaignAidProfiles.PlayerDoor:
                    // The player's own door, over the presentation's store and never the scratch one.
                    _shell.Campaign.OpenCampaign();
                    break;
                case FreeFlightAid:
                    _shell.LocalLobby.Enter(OriginalScreen.FreeFlight);
                    break;
                case FreeFlightAid + ":" + SeatPlaneAid:
                    _shell.LocalLobby.Enter(OriginalScreen.FreeFlight);
                    _shell.PoseSeatWalk();
                    break;
                case DogfightAid:
                    _shell.LocalLobby.Enter(OriginalScreen.Dogfight);
                    break;
                case OptionsAid:
                    _shell.Open(OriginalScreen.Options);
                    break;
                case GameOptionsAid:
                case GameOptionsAid + ":" + GameOptionsOpenAid:
                    OpenGameOptionsAid(aid);
                    break;
                case GameOptionsAid + ":" + GameOptionsScrolledAid:
                    _shell.Options.GameOptions.OpenOn(OriginalGameOptionsPage.ModFolderKey);
                    break;
                case GameOptionsAid + ":" + GameOptionsFoldersAid:
                    _shell.Options.GameOptions.OpenOn(OriginalGameOptionsPage.ModFolderKey);
                    _shell.Step(new MenuCommands { Accept = true });
                    break;
                case GameOptionsAid + ":" + GameOptionsChooseAid:
                    _shell.Options.GameOptions.OpenOn(OriginalGameOptionsPage.ModFolderKey);
                    OpenFolderPicker();
                    break;
                case GameOptionsAid + ":" + GameOptionsHudLayoutAid:
                    _shell.Options.GameOptions.Open();
                    OpenHudEditor();
                    break;
                case AudioAid:
                    _shell.Options.Audio.Open();
                    break;
                case AudioAid + ":" + AudioMixedAid:
                    // The four rows open on two levels between them, so a shot of the shipped mix
                    // says nothing about where a thumb stands at a level it was moved to.
                    _shell.Options.Audio.Open();
                    _shell.Options.Audio.PoseMix();
                    break;
                case VideoAid:
                    _shell.Options.Video.Open();
                    break;
                case VideoAid + ":" + VideoCheckedAid:
                    // Onto the checkbox by name: the page opens on its first row, which is a
                    // display setting rather than the graphics one this pose is about.
                    _shell.Options.Video.OpenOn(OriginalVideoPage.GraphicsKey);
                    _shell.Step(new MenuCommands { Accept = true });
                    break;
                case VideoAid + ":" + VideoOpenAid:
                    // Onto the Resolution row by name: the page opens on the monitor row above it,
                    // whose one screen on this machine says nothing about a windowed list.
                    _shell.Options.Video.OpenOn(OriginalVideoPage.ResolutionKey);
                    _shell.Step(new MenuCommands { Accept = true });
                    break;
                case VideoAid + ":" + VideoScrolledAid:
                    _shell.Options.Video.OpenOn(OriginalVideoPage.ViewDistanceKey);
                    break;
                case ControlsAid:
                    SyncControlsSeats();
                    _shell.Options.Controls.Open();
                    break;
                case KeysAid:
                    SyncControlsSeats();
                    _shell.Options.Keys.Open();
                    break;
                case string keys when keys.StartsWith(KeysAid + ":", StringComparison.Ordinal):
                    SyncControlsSeats();
                    _shell.Options.Keys.Open();
                    string tab = keys[(KeysAid.Length + 1)..];
                    bool posed = tab.EndsWith(":" + KeysSticksAid, StringComparison.Ordinal);
                    _shell.Options.Keys.ShowTab(KeysTabOf(posed ? tab[..^(KeysSticksAid.Length + 1)] : tab));
                    if (posed)
                    {
                        _shell.Options.Keys.PoseStickCaptions();
                    }

                    break;
                case CreditsAid:
                    _shell.Open(OriginalScreen.Credits);
                    break;
                case ConnectionAid:
                    _shell.Connection.OpenConnection();
                    break;
                case ConnectionAid + ":" + GameInfoAid:
                case ConnectionAid + ":" + PlayerInfoAid:
                    // The aids' own door, so the pose never reads or writes the player's options.
                    _shell.StandInNetDoor(NetDoorAid.Searching(silent: true));
                    _shell.Connection.OpenConnection();
                    _shell.AskNetInfo(aid.EndsWith(GameInfoAid, StringComparison.Ordinal) ? NetSessionKind.Dogfight : null,
                        () => { }, NetDoorAid.SamplePlayer());
                    break;
                case ConnectionAid + ":" + JoinCodeAid:
                    _shell.StandInNetDoor(NetDoorAid.CodeGuest());
                    _shell.Connection.OpenConnection();
                    _shell.Connection.PoseCode(NetDoorAid.SampleCode);
                    break;
                case ConnectionGamesAid:
                case ConnectionGamesAid + ":" + ConnectionSearchingAid:
                case ConnectionGamesAid + ":" + ConnectionOfflineAid:
                case ConnectionGamesAid + ":" + ConnectionPickedAid:
                case ConnectionGamesAid + ":" + ConnectionBuildAid:
                    _shell.StandInNetDoor(aid.EndsWith(ConnectionOfflineAid, StringComparison.Ordinal)
                        ? NetDoorAid.Offline()
                        : NetDoorAid.Searching(silent: aid.EndsWith(ConnectionSearchingAid, StringComparison.Ordinal)));
                    _shell.Connection.OpenConnection();
                    _shell.StepNet(0.0);
                    if (aid.EndsWith(ConnectionPickedAid, StringComparison.Ordinal))
                    {
                        // The first answers put the cursor on the first game, so one accept picks it.
                        _shell.Step(new MenuCommands { Accept = true });
                    }
                    else if (aid.EndsWith(ConnectionBuildAid, StringComparison.Ordinal))
                    {
                        ((IOriginalScreenHost)_shell).FocusKey(OriginalConnectionScreen.BuildKey);
                    }

                    break;
                case string lobby when lobby == LobbyAid || lobby.StartsWith(LobbyAid + ":", StringComparison.Ordinal):
                    OpenLobbyAid(lobby[LobbyAid.Length..].TrimStart(':'), setup);
                    break;
                case CreditsAid + ":" + CreditsAboutAid:
                    // The screen opens on ABOUT, its first row, so one accept raises the box.
                    _shell.Open(OriginalScreen.Credits);
                    _shell.Step(new MenuCommands { Accept = true });
                    break;
                case InstantActionAid:
                    _shell.InstantAction.OpenInstantAction();
                    break;
                case InstantActionAid + ":" + InstantActionPilotPlaneAid:
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.OpenDropdownOn(OriginalInstantActionScreen.PlayerPlaneKey);
                    break;
                case InstantActionAid + ":" + InstantActionLoadoutAid:
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.OpenLoadout();
                    break;
                case string lives when lives.StartsWith(InstantActionAid + ":" + InstantActionLivesAid, StringComparison.Ordinal):
                    // The screen opens on one life, so neither the unlimited reading nor a count
                    // above one is a state a plain shot of it can show.
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.PoseLives(AidCount(lives));
                    break;
                case InstantActionAid + ":" + InstantActionRaceTimeAid:
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.PoseRaceTime();
                    break;
                case InstantActionAid + ":" + InstantActionRaceBotsAid:
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.PoseRaceBots();
                    break;
                case InstantActionAid + ":" + InstantActionCourseAid:
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.PoseCourse();
                    break;
                case InstantActionAid + ":" + InstantActionJoinBoardDoorAid:
                    _shell.InstantAction.OpenInstantAction();
                    _shell.InstantAction.PoseRaceBots();
                    ((IOriginalScreenHost)_shell).FocusKey(OriginalInstantActionScreen.JoinBoardKey);
                    break;
                case InstantActionWrapupAid:
                    _shell.Wrapup.ShowWrapup(InstantActionWrapupPage.Sample(won: true));
                    break;
                case InstantActionWrapupAid + ":" + InstantActionWrapupFailedAid:
                    _shell.Wrapup.ShowWrapup(InstantActionWrapupPage.Sample(won: false));
                    break;
                case InstantActionWrapupAid + ":" + InstantActionWrapupLongAid:
                    _shell.Wrapup.ShowWrapup(InstantActionWrapupPage.LongSample());
                    break;
                case InstantActionWrapupAid + ":" + InstantActionWrapupPhotosAid:
                    _shell.Wrapup.ShowWrapup(WithSamplePhotos(InstantActionWrapupPage.Sample(won: true), pending: 0));
                    break;
                case InstantActionWrapupAid + ":" + InstantActionWrapupLongPhotosAid:
                    _shell.Wrapup.ShowWrapup(WithSamplePhotos(InstantActionWrapupPage.LongSample(), pending: 1));
                    break;
                case JoinBoardAid:
                    _shell.JoinBoard.Open();
                    break;
                case string board when board.StartsWith(JoinBoardAid + ":", StringComparison.Ordinal)
                    && board.Split(':') is { Length: 3 } parts && parts[2] is JoinBoardBotsAid or JoinBoardBotAid:
                    _shell.JoinBoard.PoseBots(AidCount(parts[0] + ":" + parts[1]), parts[2] == JoinBoardBotAid);
                    break;
                case string board when board.StartsWith(JoinBoardAid + ":", StringComparison.Ordinal):
                    _shell.JoinBoard.Pose(AidCount(board));
                    break;
                case PlaneNameAid:
                    _shell.OpenHangar();
                    break;
                case PlaneConstructionAid:
                    _shell.OpenHangarTab(OriginalScreen.HangarAirframe, AidPlaneName);
                    break;
                case PlaneConstructionAid + ":" + PlaneConstructionOpenAid:
                    // The airframe list open on a row that is not the standing pick, the pose the
                    // hub's previewed figures need, reached by the keyboard walk a pilot has.
                    _shell.OpenHangarTab(OriginalScreen.HangarAirframe, AidPlaneName);
                    _shell.Step(new MenuCommands { Accept = true });
                    _shell.Step(new MenuCommands { MoveY = 1 });
                    break;
                case PlaneConstructionAid + ":" + PlaneConstructionDefaultsAid:
                    // The airframe swap's own question, which only an edited build raises: a
                    // hand-picked engine is the edit and the list's next row is the swap, taken
                    // through the same presses a pilot has.
                    _shell.OpenHangarTab(OriginalScreen.HangarAirframe, AidPlaneName);
                    if (host.Features.TryGet<HangarFeature>(out var asked) && asked.IsOpen)
                    {
                        asked.SetEngine(2);
                    }

                    _shell.Step(new MenuCommands { Accept = true });
                    _shell.Step(new MenuCommands { MoveY = 1 });
                    _shell.Step(new MenuCommands { Accept = true });
                    break;
                case PlaneConstructionAid + ":" + PlaneConstructionModAid:
                    _shell.OpenHangarTab(OriginalScreen.HangarAirframe, AidPlaneName);
                    if (host.Features.TryGet<HangarFeature>(out var modded) && modded.IsOpen
                        && modded.AirframeRows > HangarEconomy.Airframes.Length)
                    {
                        modded.PickAirframe(HangarEconomy.Airframes.Length);
                        _shell.Step(new MenuCommands { Accept = true });
                    }

                    break;
                case PlaneConstructionAid + ":" + PlaneConstructionOverweightAid:
                    // A build past its airframe's capacity: the lightest airframe carrying every
                    // armour press and every hardpoint, which is the state the weight line reddens
                    // on and which no default build reaches.
                    _shell.OpenHangarTab(OriginalScreen.HangarHardpoints, AidPlaneName);
                    if (host.Features.TryGet<HangarFeature>(out var heavy) && heavy.IsOpen)
                    {
                        heavy.PickAirframe(0);
                        for (int zone = 0; zone < 4; zone++)
                        {
                            heavy.SetArmour(zone, CustomPlaneDef.MaxArmourUnits);
                        }

                        heavy.SetHardpoints(0, CustomPlaneDef.MaxHardpointsPerWing);
                        heavy.SetHardpoints(1, CustomPlaneDef.MaxHardpointsPerWing);
                    }

                    break;
                case PlaneConstructionAid + ":" + PlaneConstructionRocketsAid:
                    _shell.OpenHangarTab(OriginalScreen.HangarHardpoints, AidPlaneName);
                    if (host.Features.TryGet<HangarFeature>(out var stores) && stores.IsOpen)
                    {
                        stores.SetHardpoints(0, 2);
                        stores.SetHardpoints(1, 3);
                    }

                    break;
                case PlanePaintAid:
                case PlanePaintAid + ":" + PlanePaintDecalsAid:
                case PlanePaintAid + ":" + PlanePaintJobAid:
                    // A Fury in Fortune Hunters colours with a nose decal chosen.
                    _shell.OpenHangarTab(OriginalScreen.HangarPaint, AidPlaneName);
                    if (host.Features.TryGet<HangarFeature>(out var paint) && paint.IsOpen)
                    {
                        paint.PickAirframe(7);
                        paint.SetPattern(4);
                        paint.SetDecal(0, 40);
                        if (aid.EndsWith(PlanePaintJobAid, StringComparison.Ordinal))
                        {
                            HangarPaint.SetPaint(paint.Scratch, HangarPaint.PaintPicks(paint.Scratch, PaintJobs.Current)[^1]);
                            _shell.Hangar?.OpenHangarDropdownOn(OriginalHangarScreen.PatternDropKey);
                        }
                    }

                    if (aid.EndsWith(PlanePaintDecalsAid, StringComparison.Ordinal))
                    {
                        _shell.Hangar?.OpenHangarDropdownOn(OriginalHangarScreen.NoseDecalKey);
                    }

                    break;
                case PlanePurchaseAid:
                    _shell.OpenHangarTab(OriginalScreen.HangarPurchase, AidPlaneName);
                    break;
                case PlaneInventoryAid:
                    _shell.OpenHangarTab(OriginalScreen.HangarInventory, AidPlaneName);
                    break;
            }
        }

        foreach (var seat in host.Seats)
        {
            seat.Prime();
        }

        _devices!.Sync(0f);
        _devices.PrimeBoard();
        _joiningOpen = _shell.JoiningOpen;
        if (host.Features.TryGet<MenuNoticeFeature>(out var notice) && notice.Take() is { } message)
        {
            _shell.ShowNotice(message);
        }

        _layer.Visible = true;
        _shown = true;
        Input.MouseMode = MouseCapture.DrawnPointerMode;
        Redraw();
    }

    public void Tick(float dt)
    {
        // Held, not set once: a session freed under the menu restores its pause sheet's pointer after Show.
        if (_shown && Input.MouseMode != MouseCapture.DrawnPointerMode)
        {
            Input.MouseMode = MouseCapture.DrawnPointerMode;
        }

        if (!_shown || _shell == null || _host == null || _devices == null || _host.Seats.Count == 0 || _view == null)
        {
            return;
        }

        if (_hangarCover)
        {
            _shell.DropStaleLeaveAsk();
            SyncPlanePreview(dt, null);
            Redraw();
            return;
        }

        // Before anything that can skip the seat loop, so a box whose guest left this frame comes down.
        bool changed = _devices.Sync(dt) | _shell.DropStaleLeaveAsk();
        bool joining = _shell.JoiningOpen;
        if (joining && !_joiningOpen)
        {
            _devices.PrimeBoard();
        }

        _joiningOpen = joining;
        // The board's gestures are read raw off the pads, a pad with no seat having no commands to
        // read. Nowhere else does a button reach the roster: seat 0 no longer claims a pad by
        // steering with it.
        bool signing = false;
        if (joining)
        {
            var scan = _devices.ScanBoard();
            changed |= scan.Moved;
            signing = scan.Pressed;
            if (scan.Cast)
            {
                changed |= _shell.JoinBoard.CastOff();
            }
        }

        // Before the poll, so a pad that joined this frame already has its player row and a seat
        // whose pad left has lost one before anything reads the keymaps.
        if (_shell.Screen is OriginalScreen.ControlsPrefs or OriginalScreen.Keys)
        {
            changed |= SyncControlsSeats();
        }

        // The board drawn last frame: on a frame the screen changes width, the next frame corrects it.
        var fit = _view.Fit;
        changed |= TickBriefing(dt);
        // The network door is stepped every frame whatever shows. A guest arriving, a search
        // answer or a hang-up then lands without waiting for a screen to ask.
        changed = _shell.Report(_shell.StepNet(dt) | changed);
        if (_shell.TakeNetExit() is { } launched)
        {
            _host.Audio.EndMixPreview();
            _host.Exit(launched);
            return;
        }

        bool picking = _picking || _folderPicker?.Visible == true || _hudEditor != null;
        _picking = _folderPicker?.Visible == true || _hudEditor != null;

        // Text capture is set before the poll: the name screen's letters must be text, not
        // cursor aliases, for the frame that reads them.
        _host.Seats[0].CapturingText = _shell.CapturingText;
        MenuPointer? seatPointer = null;
        // The seat list is live and a Back can shorten it mid-loop, so the count is re-read.
        for (int i = 0; i < _host.Seats.Count; i++)
        {
            var commands = _host.Seats[i].Poll(dt);
            if (picking)
            {
                continue;
            }

            // ⚠ A board gesture is not also a press on its plaques. Seat 0 reads every pad nobody
            // holds, so the same A would arrive here as Accept and arm CONTINUE under it. The
            // keyboard and the mouse still drive the plaques on any frame no gesture landed in.
            if (i == 0 && signing)
            {
                commands = commands with { Accept = false, Back = false, Join = false };
            }

            if (commands.Pointer is { } pointer)
            {
                commands = commands with
                {
                    Pointer = pointer with
                    {
                        X = (pointer.X - fit.OriginX) / fit.Scale,
                        Y = (pointer.Y - fit.OriginY) / fit.Scale,
                    },
                };
            }

            // The aid's pointer is already in the authored space, so it replaces seat 0's mapped
            // one rather than being mapped again. Its press arrives as an edge once, which is what
            // arms the plaque under it; it is never released, so the held state is what gets shot.
            if (i == 0 && DebugPointer is { } aid)
            {
                bool edge = aid.Down && !_debugPointerDown;
                _debugPointerDown = aid.Down;
                commands = commands with { Pointer = new MenuPointer(aid.X, aid.Y, aid.Down, edge, 0, aid.Right) };
            }

            if (i == 0)
            {
                seatPointer = commands.Pointer;
            }

            var step = _shell.StepSeat(i, commands);
            foreach (string cue in step.Cues)
            {
                _host.Audio.Cue(new MenuCue(cue));
            }

            if (step.Exit != null)
            {
                // The exit ends this presentation, so a mix page's preview goes before the host acts
                // on it. LiveSettings.Persist applies an accepted mix, and every other door owes back
                // the mix the page opened over.
                _host.Audio.EndMixPreview();
                _host.Exit(step.Exit);
                return;
            }

            changed |= step.Changed;
        }

        // A handover to the other device redraws the hints the first seat names (Hints).
        changed |= _player1.DeviceMoved;
        if (_shell.Options.GameOptions.TakeFolderRequest())
        {
            OpenFolderPicker();
        }

        if (_shell.Options.GameOptions.TakeEditRequest())
        {
            OpenHudEditor();
        }

        // Leaving the briefing this frame, by any door, ends its narration and lifts the duck.
        if (_shell.Screen is not (OriginalScreen.CampaignBriefing or OriginalScreen.CareerBriefing))
        {
            StopNarration();
        }

        // The AUDIO page's levels are heard while it is open and the mix it opened over goes back the
        // moment it is left, by any door. Read off the shell rather than a seat's step: the page is
        // seat 0's, and a guest's own step carries no mix, so its poll would end the preview.
        if (_shell.Options.Audio.PreviewMix is { } mix)
        {
            _host.Audio.PreviewMix(mix, _shell.Options.Audio.TakeMoved());
        }
        else
        {
            _host.Audio.EndMixPreview();
        }

        // And again after the frame, so a screen change this frame is what the next poll reads.
        _host.Seats[0].CapturingText = _shell.CapturingText;
        _shell.FollowKeyboard();
        // The same for the player rows, so the press that opened a rebinding page leaves it already
        // holding its seats rather than blank until the next frame.
        if (_shell.Screen is OriginalScreen.ControlsPrefs or OriginalScreen.Keys)
        {
            changed |= SyncControlsSeats();
        }

        changed |= SyncPlanePreview(dt, seatPointer);

        // The board's own movies run on the step the host was given. A new picture repaints without
        // recomposing: nothing about the screen changed, only the pixels behind it.
        bool picture = _view.AdvanceMovies(dt);
        // An edit box's caret blinks on the same step, and repaints for the same reason: the
        // screen has not changed, only the pixels the box draws.
        picture |= _view.AdvanceCaret(dt);
        // A caption too wide for its cell scrolls on the same step, for the same reason.
        picture |= _view.AdvanceMarquee(dt);
        // A photograph landing after the wrap-up page woke fills its print, which is a new picture
        // on the board rather than new pixels in one already drawn, so the page is composed again.
        changed |= _shell.Screen == OriginalScreen.InstantActionWrapup && _shell.Wrapup.TakeLanded();
        // A plane mod's menu render landing after the screen was composed is a new picture too.
        changed |= Hangar.ModPlaneArt.TakeLanded();
        // So is the refit blueprint's top view, or a zeppelin class's side view, rendered here on the frame after a page asked for it.
        if (_layer != null)
        {
            Hangar.HangarBlueprint.RenderWanted(_layer, Data);
            Hangar.ZeppelinBlueprint.RenderWanted(_layer);
        }

        changed |= Hangar.HangarBlueprint.TakeLanded();
        changed |= Hangar.ZeppelinBlueprint.TakeLanded();
        // An arrival in the logbook is drawn by composing its pose at the clock's time, each frame until it has landed.
        changed |= _shell.Logbook?.Advance(dt) ?? false;
        // Its motions' art decodes on a worker while its screens show, so a motion's first frame only draws it. One upload
        // a frame, so the uploads never stack (F61).
        if (_shell.Logbook is { } logbook && logbook.Owns(_shell.Screen))
        {
            foreach (string art in OriginalLogbookScreen.WarmArt)
            {
                if (_view.Warm(art))
                {
                    break;
                }
            }
        }

        SyncShotViewer();
        if (changed)
        {
            Redraw();
        }
        else
        {
            if (picture)
            {
                _view.QueueRedraw();
            }

            // The logbook's loops never rest: the zeppelin's bob, the marching route and the port's pulse move over a standing board.
            if (_shell.Logbook is { Motion.Runs: true })
            {
                _view.PoseMoving();
            }
        }
    }

    /// <summary>Stands <paramref name="message"/> in the shell's warning box and redraws. False while
    /// the menu is not on screen, where nothing would show it.</summary>
    public bool RaiseWarning(string message)
    {
        if (!_shown || _shell == null)
        {
            return false;
        }

        _shell.RaiseWarning(message);
        Redraw();
        return true;
    }

    public void Hide()
    {
        _shown = false;
        if (_layer != null)
        {
            _layer.Visible = false;
        }

        _shotViewer?.Close();
        _folderPicker?.Hide();
        _hudEditor?.Close(save: false);
        ClosePlanePreview();

        // Off screen nothing types, so a seat left capturing on the name screen is released, and
        // nothing narrates: a launch from the briefing's flight check ends the voice with it.
        if (_host is { Seats.Count: > 0 } host)
        {
            host.Seats[0].CapturingText = false;
        }

        ScreenKeyboard.Hide(OriginalShell.KeyboardOwner);

        StopNarration();
        // Off screen the AUDIO page's preview goes with it, the mix it opened over put back: a hide
        // is a door out that no frame follows.
        _host?.Audio.EndMixPreview();
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public void Deactivate()
    {
        Hide();
        _host = null;
        if (_layer == null)
        {
            return;
        }

        _parent.RemoveChild(_layer);
        _layer.QueueFree();
        _layer = null;
        _view = null;
        (_leafCapture, _leafFaces) = (null, null);
        _shotViewer = null;
    }

    private static Color ToColor(MenuLayoutColor c) => new(c.R / 255f, c.G / 255f, c.B / 255f, 1f);

    // The --debug-wide-board frame: four 4 px fills on the wide board's edges, over everything.
    private static ComposedBoard Widened(ComposedBoard board)
    {
        const int W = BoardFit.WideWidth, H = BoardFit.AuthoredHeight, T = 4;
        var frame = new BoardPanel(
            new[]
            {
                new BoardFill(0, 0, W, T, 255, 0, 255), new BoardFill(0, H - T, W, T, 255, 0, 255),
                new BoardFill(0, 0, T, H, 0, 255, 0), new BoardFill(W - T, 0, T, H, 0, 255, 0),
            },
            Array.Empty<BoardPicture>(),
            Array.Empty<BoardLine>());
        return new ComposedBoard(board.Pictures, board.Strokes, board.Lines, board.Plaques, board.Notes,
            board.Backdrop, board.Fills, board.Overlays.Append(frame).ToList())
        {
            AuthoredWidth = W,
        };
    }

    // The --debug-page-overlay board's plaque strip, the flight check's CHANGE PLANE.
    private static BoardArt? ProbePlaque(MenuLayout layout) =>
        layout.Screen("FlightCheck")?.Widget("FC_B_CHANGEPLANE") is { Art.Count: > 0 } row
            ? new BoardArt(BoardArtLibrary.Ui, row.Art[0], row.Frames) : null;

    // An aid's trailing count: the digits after its last colon, else 0 (the lives aid's unlimited
    // reading, the board's empty manifest). Each aid clamps its own, so an out-of-range argument
    // poses the nearest state rather than failing.
    private static int AidCount(string aid)
    {
        int colon = aid.LastIndexOf(':');
        return colon > 0 && int.TryParse(
            aid[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int lives) ? lives : 0;
    }

    // Which category the KEYS aid's argument names, matched against the tabs' line keys
    // with underscores and case ignored, so "views1" reaches tab_views_1. An argument that names no tab
    // leaves the page on its first category, which is where the bare aid opens it anyway.
    private static int KeysTabOf(string argument)
    {
        var tabs = OriginalKeysPage.ControlTabs;
        for (int i = 0; i < tabs.Count; i++)
        {
            if (string.Equals(tabs[i].Key["controls.tab_".Length..].Replace("_", string.Empty), argument, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }

    // One stand-in photograph per zone the sample completed, the last pending ones never landing.
    // Each is a sky over a tilted horizon in its own hue, so the prints tell apart in a shot.
    private static IaWrapupSnapshot WithSamplePhotos(IaWrapupSnapshot sample, int pending)
    {
        var shots = new List<StuntShot>();
        for (int i = 0; i < sample.ZonesCompleted; i++)
        {
            var shot = new StuntShot { DzName = $"dz{i + 1}", At = i, Path = $"sample_dz{i + 1}.png" };
            if (i < sample.ZonesCompleted - pending)
            {
                shot.Thumb = SamplePhoto(i);
                shot.Landed = true;
            }

            shots.Add(shot);
        }

        return sample with { Shots = shots };
    }

    private static Image SamplePhoto(int index)
    {
        const int width = StuntCapture.ThumbWidth, height = StuntCapture.ThumbWidth * 9 / 16;
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        var sky = Color.FromHsv(0.55f + (index * 0.037f % 0.2f), 0.45f, 0.9f);
        var ground = Color.FromHsv(0.25f + (index * 0.053f % 0.12f), 0.5f, 0.45f);
        float tilt = ((index % 5) - 2) * 0.12f;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float horizon = (height * 0.6f) + ((x - (width / 2f)) * tilt);
                image.SetPixel(x, y, y < horizon ? sky.Darkened(y / (float)height * 0.3f) : ground);
            }
        }

        return image;
    }

    // The hangar's live plane picture follows the pose the hub composes. It is built on the first,
    // shown each frame, and freed once the hub or Enhanced is gone. A press inside its rect with no
    // list or dialog over it starts a drag. True when the board must recompose to draw a new stage.
    private bool SyncPlanePreview(float dt, MenuPointer? pointer)
    {
        var hangar = _shell?.Hangar;
        var pose = hangar?.Preview;
        var area = hangar?.PreviewArea;
        // A new build opens on the name screen, which raises the stage under Enhanced too. The warm-up
        // runs there, and the hub opens on a warm stage with its skins decoded. An edit off the plane list
        // opens the hub at once, which raises the stage and warms it there. A rename opens no hub.
        bool naming = _shell?.Screen == OriginalScreen.PlaneName && hangar?.Renaming != true && GraphicsMode.Enhanced;
        if ((pose == null || area == null) && !naming || _view == null || _layer == null)
        {
            ClosePlanePreview();
            return false;
        }

        // The opening frame builds nothing, so the hub draws before the first build's pause.
        bool opening = _planePreview == null;
        if (opening)
        {
            if (HangarPreviewStage.Open(Data, _dataRoot) is not { } stage)
            {
                return false;
            }

            _planePreview = stage;
            _layer.AddChild(stage);
            if (naming && stage.Warming && hangar?.DoorPose is { } door)
            {
                stage.WarmPainted(door);
            }

            _hangarCover = stage.Warming;
            _coverStartMs = Time.GetTicksMsec();
            return _hangarCover;
        }

        if (pose == null || area is not { } rect)
        {
            _planePreview!.Step(dt, 0f, 0f);
            return Uncover();
        }

        // Rendered at the picture's drawn size, so it stays sharp at any window size.
        var fit = _view.Fit;
        _planePreview!.Size = new Vector2I(Math.Max(1, (int)(rect.Width * fit.Scale)), Math.Max(1, (int)(rect.Height * fit.Scale)));
        _planePreview.Show(pose, browsing: hangar!.OpenHangarDropdown == OriginalHangarScreen.AirframeDropKey);
        float dragX = 0f, dragY = 0f;
        if (pointer is { Pressed: true } held && _planeDrag is { } last)
        {
            (dragX, dragY) = (held.X - last.X, held.Y - last.Y);
            _planeDrag = (held.X, held.Y);
        }
        else if (pointer is { Clicked: true } press && hangar!.OpenHangarDropdown == null && _shell!.Dialog == null
            && press.X >= rect.X && press.X < rect.X + rect.Width && press.Y >= rect.Y && press.Y < rect.Y + rect.Height)
        {
            _planeDrag = (press.X, press.Y);
        }
        else
        {
            _planeDrag = null;
        }

        _planePreview.Step(dt, dragX, dragY);
        bool uncovered = Uncover();
        if (_view.LivePictures.ContainsKey(OriginalHangarScreen.LivePictureName))
        {
            return uncovered;
        }

        _view.LivePictures[OriginalHangarScreen.LivePictureName] = _planePreview.GetTexture();
        return true;
    }

    // Lifts the cover once the stage has warmed and shows what it was raised for: the name screen,
    // or the hub's plane. True when it lifted, so the board under it is composed again.
    private bool Uncover()
    {
        if (!_hangarCover || _planePreview is not { Warming: false } stage
            || (stage.Shown == null && _shell?.Screen != OriginalScreen.PlaneName))
        {
            return false;
        }

        _hangarCover = false;
        _view?.HoldMoving(Array.Empty<BoardPicture>());
        return true;
    }

    private void ClosePlanePreview()
    {
        _planeDrag = null;
        if (_planePreview == null)
        {
            return;
        }

        _view?.LivePictures.Remove(OriginalHangarScreen.LivePictureName);
        if (_hangarCover)
        {
            _hangarCover = false;
            _view?.HoldMoving(Array.Empty<BoardPicture>());
        }

        _planePreview.GetParent()?.RemoveChild(_planePreview);
        _planePreview.QueueFree();
        _planePreview = null;
    }

    // The Game Options aid's posed state, the keyboard walk that reaches it rather than a state the
    // page can only be put in from outside: Accept on the opening focus stands the Difficulty
    // dropdown's list open.
    // The rebinding pages' player rows, in step with the joined seats. Seat 0 reads the poller this
    // presentation was built on; every other seat is a one-pad poller of its own.
    private bool SyncControlsSeats()
    {
        if (_controlsSeats == null || _host == null)
        {
            return false;
        }

        var pollers = new List<MenuInput?>(_host.Seats.Count);
        for (int i = 0; i < _host.Seats.Count; i++)
        {
            pollers.Add(i == 0 ? _player1 : MenuSeatDevices.PollerOf(_host.Seats[i]));
        }

        return _controlsSeats.Sync(pollers);
    }

    // The lobby posed over the aids' wire. The shown door is opened through the screen itself, so it
    // goes by the pilot's name the way a player's own lobby does.
    private void OpenLobbyAid(string argument, PlayerSetupFeature setup)
    {
        string[] parts = argument.Split(':');
        if (parts[0] == "late")
        {
            // A guest that joined while its host flies a match: no options, no list but its own row.
            _shell!.StandInNetDoor(NetDoorAid.LateDogfightGuest());
            _shell.Lobby.OpenGuest();
            _shell.StepNet(0.0);
            return;
        }

        bool waiting = parts[0] == "waiting";
        bool guestView = parts[0] == "guest" || waiting;
        string tab = parts.Length > 1 ? parts[1] : parts[0] is "host" or "guest" or "waiting" ? string.Empty : parts[0];
        var (host, guests) = NetDoorAid.DogfightDoors(NetDoorAid.InternetOf(parts.Length > 2 ? parts[2] : string.Empty));
        var shown = guestView ? guests[waiting ? 1 : 0] : host;
        if (tab == "seats")
        {
            // A second seat at the host's machine and at the first guest's, the shown one's a
            // device-less seat of this menu's own.
            host.LocalSeats = 2;
            guests[0].LocalSeats = 2;
            if (setup.Seats.Count < 2)
            {
                setup.Join(new MenuIdleSource());
            }
        }

        _shell!.StandInNetDoor(shown);
        if (guestView)
        {
            host.OpenDogfightHost(NetSeats.MaxPlayers - 1);
            if (host.Dogfight is { } drawn)
            {
                drawn.CallsignPool = _shell.Lobby.BotNames();
            }
        }
        else
        {
            _shell.Lobby.OpenHost();
        }

        foreach (var guest in guests)
        {
            guest.OpenJoin();
        }

        NetDoorAid.SettleDogfight(host, guests);
        if (guestView)
        {
            _shell.Lobby.OpenGuest();
        }

        if (tab == "seats")
        {
            // Each second seat on a plane of its own, so its row reads apart from its machine's first.
            host.Dogfight?.PickSeat(1, 3, default);
            guests[0].Dogfight?.PickSeat(1, 7, default);
        }

        bool outlaw = tab.StartsWith("outlaw", StringComparison.Ordinal);
        if (outlaw && host.Dogfight is { } rules)
        {
            // Before the pose, whose Ready the rules change would otherwise clear.
            rules.SetOutlawComponents(true);
            rules.SetOutlawed(NetPlaneRules.AirframeFlag + 1, true);
            rules.SetOutlawed(NetPlaneRules.AirframeFlag + 3, true);
            rules.SetOutlawed(NetPlaneRules.AllRocketsFlag, true);
        }

        if (tab == "plane-settings" && host.Dogfight is { } planes)
        {
            // Before the pose too. One of the remake's two boxes stands ticked beside a clear one.
            planes.SetOutlawComponents(true);
            planes.SetAllowCustomPaint(true);
        }

        NetDoorAid.PoseDogfight(host, guests);
        if (tab is "bots" or "bot" or "bot-scores" or "race" && host.Dogfight is { } field)
        {
            // Three bot rows after the two guests, the first an ace on the Fury.
            field.FillTo(6);
            field.SetBotAirframe(field.Bots[0].Id, 7);
            field.SetBotSkill(field.Bots[0].Id, NetBotSkill.Ace);
            if (tab == "race")
            {
                // A Stunt Race over those rows, which fly it as the course's bots.
                field.SetMissionType(Spec.DogfightMissionType.StuntRace);
            }

            NetDoorAid.SettleDogfight(host, guests);
            if (tab == "bot")
            {
                _shell.Lobby.ShowBot(field.Bots[0].Id);
                _shell.StepNet(0.0);
                return;
            }
        }

        if (tab == "ctf" && host.Dogfight is { } flag)
        {
            flag.SetMissionType(Spec.DogfightMissionType.CaptureTheFlag);
            NetDoorAid.SettleDogfight(host, guests);
        }

        if (tab is "course" or "course-zones" && host.Dogfight is { } race)
        {
            // A Stunt Race on Airfield, every door listing the shipped courses, over the first
            // of them or the Danger Zones.
            foreach (var door in guests.Prepend(host))
            {
                door.Courses = CSVM.Flight.Modes.CourseLibrary.ShippedChoices;
            }

            race.SetMissionType(Spec.DogfightMissionType.StuntRace);
            race.SetEnvironment(DogfightLobby.EnvironmentOf("C1"));
            if (tab == "course")
            {
                race.SetCourse(CSVM.Flight.Modes.CourseLibrary.ShippedChoices("C1").FirstOrDefault());
            }

            NetDoorAid.SettleDogfight(host, guests);
        }

        if (outlaw)
        {
            _shell.Lobby.ShowOutlawList(tab == "outlaw-rockets" ? OutlawPage.Rockets : OutlawPage.Airframes);
            _shell.StepNet(0.0);
            return;
        }

        if (tab == "plane-settings")
        {
            _shell.Lobby.ShowPlaneSettings();
            _shell.StepNet(0.0);
            return;
        }

        if (tab is "scores" or "bot-scores")
        {
            // Game Scores fills only on the way back from a match, so every door lands one.
            var scores = tab == "scores" ? NetDoorAid.PlayedScores(host) : NetDoorAid.PlayedBotScores(host);
            foreach (var door in guests.Prepend(host).Where(door => door != shown))
            {
                door.Dogfight?.Land(scores);
            }

            _shell.Lobby.Land(scores);
            NetDoorAid.SettleDogfight(host, guests);
        }

        _shell.Lobby.ShowTab(
            tab switch
            {
                "plane" => LobbyTab.Plane,
                "ammo" or "rockets" => LobbyTab.Ammo,
                "scores" or "bot-scores" => LobbyTab.Scores,
                _ => LobbyTab.Mission,
            },
            rockets: tab == "rockets");
        _shell.StepNet(0.0);
    }

    private void OpenGameOptionsAid(string aid)
    {
        _shell!.Options.GameOptions.Open();
        if (aid.IndexOf(':') >= 0)
        {
            _shell.Step(new MenuCommands { Accept = true });
        }
    }

    // The briefing's clock and its narration, the two things the shared feature leaves to the
    // presentation: the reveal moves on by the frame, playback begins whenever the script asks
    // for its narration again (REPLAY BRIEFING raises the count), and the board repaints while
    // the reveal runs and once more when it stops. Returns whether to redraw.
    private bool TickBriefing(float dt)
    {
        if (_shell == null || _host == null)
        {
            return false;
        }

        // The career's Legends briefing plays on the same clock (#474); off its own screen each reads 0.
        var career = _shell.Logbook;
        bool running = _shell.Campaign.AdvanceBriefing(dt) | (career?.AdvanceBriefing(dt) ?? false);
        bool onCareer = _shell.Screen == OriginalScreen.CareerBriefing && career != null;
        int starts = onCareer ? career!.NarrationStarts : _shell.Campaign.NarrationStarts;
        if (starts != _narrationStarts && starts > 0)
        {
            _narrationStarts = starts;
            _host.Audio.BeginNarration(onCareer ? career!.NarrationWav : _shell.Campaign.NarrationWav);
        }

        bool repaint = running || _revealRunning;
        _revealRunning = running;
        return repaint;
    }

    // Ends the narration where one has begun, which lifts the music duck too; idempotent, so
    // every door out of the briefing and every hide can call it.
    private void StopNarration()
    {
        _revealRunning = false;
        if (_narrationStarts == 0)
        {
            return;
        }

        _narrationStarts = 0;
        _host?.Audio.EndNarration();
    }

    // A campaign aid over the scratch store, so a shot shows one seeded player. False for a value
    // that is not one.
    private bool OpenCampaignAid(string aid)
    {
        if (_shell == null)
        {
            return false;
        }

        int colon = aid.IndexOf(':');
        string value = colon < 0 ? aid : aid[..colon];
        string argument = colon < 0 ? string.Empty : aid[(colon + 1)..];
        if (!CampaignAids.Contains(value))
        {
            return false;
        }

        bool seeded = value != "campaign-empty";
        _shell.Campaign.OpenCampaignOver(
            CampaignAidProfiles.Store(seeded, progressed: value != "campaign-roster"), CampaignAidProfiles.Planes());
        switch (value)
        {
            case CampaignDeleteAid:
                _shell.Campaign.ShowDeleteConfirm(CampaignAidProfiles.Pilot);
                break;
            case "campaign-cabin":
                // A leading typed word stands the mission pull-down up as typing it on the wall
                // would, and the script after it walks the cabin with the field there.
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                if (argument.StartsWith(CampaignCheats.MissionWord, StringComparison.Ordinal))
                {
                    _shell.Campaign.Cheats?.ShowMissionList();
                    argument = argument[CampaignCheats.MissionWord.Length..];
                }

                break;
            case CampaignCoopAid:
                // The cabin with its network door open over the aids' loopback door. The colon arguments are the guests on its wire and
                // what its master server does. The host and each guest go by a callsign.
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                string[] coop = argument.Split(':');
                int.TryParse(coop[0], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int guests);
                var door = NetDoorAid.Host(guests, out _, out var named, NetDoorAid.InternetOf(coop.Length > 1 ? coop[1] : string.Empty));
                door.Identity.PlayerName = NetDoorAid.HostName;
                _shell.StandInNetDoor(door);
                NetDoorAid.OpenCoopHost(door, CampaignAidProfiles.MissionsFlown, localPlayers: 1);
                _shell.StepNet(0.0);
                NetDoorAid.NameGuests(door, named);
                _shell.StepNet(0.0);
                argument = string.Empty;
                break;
            case CampaignCoopAskAid:
                // HOST CO-OP's Game Information over the cabin. The aids' own answer and door stand
                // in, so the pose never reads or writes the player's options.
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                _shell.StandInNetDoor(NetDoorAid.Host(0, out _));
                _shell.AskNetInfo(NetSessionKind.CampaignCoop, () => { }, NetDoorAid.SamplePlayer());
                break;
            case CampaignCoopGuestAid:
                PoseCoopGuest(argument);
                argument = string.Empty;
                break;
            case CampaignCoopReadyAid:
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                var ready = NetDoorAid.Host(2, out _, out var guestEnds);
                ready.Identity.PlayerName = NetDoorAid.HostName;
                _shell.StandInNetDoor(ready);
                NetDoorAid.OpenCoopHost(ready, CampaignAidProfiles.MissionsFlown, localPlayers: 1);
                _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignFlightCheck);
                _shell.StepNet(0.0);
                NetDoorAid.NameGuests(ready, guestEnds);
                NetDoorAid.AnswerReady(ready, guestEnds[0], _shell.Campaign.SeatedAirframe ?? HangarFeature.DefaultAirframe,
                    NetDoorAid.GuestNames[0]);
                _shell.StepNet(0.0);
                break;
            case "campaign-previous":
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignPreviousMissions);
                break;
            case "campaign-scrapbook":
                // The book as a finished mission leaves it: opened on the last mission this
                // profile flew. No win is reported, so the shot is the book and never the film.
                _shell.Campaign.ShowScrapbook(
                    CampaignAidProfiles.Pilot, Math.Max(0, CampaignAidProfiles.MissionsFlown - 1), missionWon: false);
                break;
            case "campaign-briefing":
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignBriefing);
                double.TryParse(argument, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double seconds);

                for (double t = 0; t < seconds; t += AidSlice)
                {
                    _shell.Campaign.AdvanceBriefing(AidSlice);
                }

                break;
            case "campaign-flightcheck":
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignFlightCheck);
                break;
            case "campaign-ammo":
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignAmmo);
                break;
            case "campaign-planeselection":
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignPlaneSelection);
                break;
            case "campaign-hangar":
                // The cabin's own PLANE CONSTRUCTION press, so the shot carries the cash note: the
                // name screen bare, or the named tab on the aid's build.
                _shell.Campaign.ShowCabin(CampaignAidProfiles.Pilot);
                if (colon >= 0 && CampaignHangarTabs.TryGetValue(aid[(colon + 1)..], out var tab))
                {
                    _shell.OpenHangarTab(tab, AidPlaneName, _shell.Campaign.Wallet);
                }
                else
                {
                    _shell.OpenHangar(_shell.Campaign.Wallet);
                }

                break;
        }

        // The briefing spends its colon on the reveal's seconds and the hangar's names a tab, both
        // taken above. Every other screen's is the script CampaignAidScript reads.
        if (value is not ("campaign-briefing" or "campaign-hangar") && !_shell.Campaign.RunAidScript(argument))
        {
            // A script this presentation cannot press leaves nothing worth shooting, so the run
            // ends before the capture takes a screen that looks like it simply did not respond.
            _parent.GetTree()?.Quit(1);
        }

        return true;
    }

    // The guest as the host's boards leave it, three humans on the wire and this guest the second.
    // The third is Ready on the check, so a shot shows another's mark beside this guest's own. The
    // aid pilot's hangar is named first, so the guest stands on the first plane nobody holds.
    // The career co-op poses: the host's flight check with Nathan and Sheila on its wire, or a guest's page.
    private bool PoseCareerCoop(OriginalLogbookScreen book, bool guest, bool picked)
    {
        if (guest)
        {
            _shell!.StandInNetDoor(NetDoorAid.CoopGuest(CareerGuestPage.SampleFlow(result: true), ready: false));
            return book.OpenGuest();
        }

        if (!book.Pose(CareerPoseAid.Aid + ":flight-check"))
        {
            return false;
        }

        var door = NetDoorAid.Host(2, out _, out var named);
        door.Identity.PlayerName = NetDoorAid.HostName;
        _shell!.StandInNetDoor(door);
        NetDoorAid.OpenCoopHost(door, SessionAdvertMessage.NoMission, localPlayers: 1);
        _shell.StepNet(0.0);
        NetDoorAid.NameGuests(door, named);
        _shell.StepNet(0.0);
        if (picked && book.Draft is { } draft)
        {
            NetDoorAid.TellCareerPick(door, named[0], Session.Career.CareerCoop.WriteGuestPick(0, draft.Picks[1], (1, 3)));
            _shell.StepNet(0.0);
        }

        return true;
    }

    private bool PoseCareerGuestLog(OriginalLogbookScreen book, string tab)
    {
        // The hangar pose's career is the host's, packed and sent to a guest door as its last save.
        if (!book.Pose(CareerPoseAid.Aid + ":hangar") || book.Sortie.Packed()?.Text is not { } saved)
        {
            return false;
        }

        _shell!.StandInNetDoor(NetDoorAid.CoopGuest(CareerGuestPage.SampleFlow(result: false), ready: false, careerSaved: saved));
        if (!book.OpenGuest())
        {
            return false;
        }

        _shell.StepNet(0.0);
        int at = Array.FindIndex(OriginalLogbookScreen.Tabs, t => string.Equals(t.Word, tab, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            book.OpenTab(at);
        }

        return true;
    }

    private bool PoseCareerGuestDebrief(OriginalLogbookScreen book)
    {
        // The debrief pose's word, told once its chart's marks are placed, and the career saved after it, the word's second
        // plane marked as this guest's. The pose's draft stays the guest's briefed chart.
        if (!book.Pose(CareerPoseAid.Aid + ":debrief") || book.Sortie.Told() is not { } word || book.Sortie.Packed()?.Text is not { } saved)
        {
            return false;
        }

        var flow = CareerGuestPage.SampleFlow(result: true);
        var flight = new List<(string Line, int? Guest)>();
        int block = -1;
        foreach (var (line, _) in word.Flight)
        {
            block += line.StartsWith("    ", StringComparison.Ordinal) ? 0 : 1;
            flight.Add((line, block == 1 ? flow.Slot : null));
        }

        book.LeaveDebrief();
        string debrief = Session.Career.CareerCoop.WriteDebrief(word with { Flight = flight });
        _shell!.StandInNetDoor(NetDoorAid.CoopGuest(flow, ready: false, careerSaved: saved, careerDebrief: debrief));
        if (!book.OpenGuest())
        {
            return false;
        }

        _shell.StepNet(0.0);
        return true;
    }

    private bool PoseCareerGuestSortie(OriginalLogbookScreen book, string page)
    {
        // The host's career and draft are posed here first, then sent to a guest door as its host's word.
        if (!book.Pose(CareerPoseAid.Aid + ":flight-check")
            || book.Sortie.DraftWord(NetDoorAid.HostName, new[]
            {
                new Session.Career.CareerDraftGuest(1, 1, NetDoorAid.GuestNames[0], false, 0, null),
                new Session.Career.CareerDraftGuest(2, 2, NetDoorAid.GuestNames[1], true, 0, null),
            }) is not { } draft)
        {
            return false;
        }

        var flow = CareerGuestPage.SampleFlow(result: false) with { Screen = page == "briefing" ? NetCoopScreen.Briefing : NetCoopScreen.FlightCheck };
        _shell!.StandInNetDoor(NetDoorAid.CoopGuest(flow, ready: false, careerDraft: draft));
        if (!book.OpenGuest())
        {
            return false;
        }

        _shell.StepNet(0.0);
        if (page != "briefing")
        {
            _shell.Open(OriginalScreen.CareerFlightCheck);
        }

        if (page == "planes")
        {
            ((IOriginalScreenHost)_shell).FocusKey(CareerSortieFlightCheck.PlaneKey(1));
            _shell.Step(new MenuCommands { Accept = true });
        }
        else if (page == "seat")
        {
            ((IOriginalScreenHost)_shell).FocusKey(CareerSortieFlightCheck.PilotKeyPrefix + "3");
        }

        return true;
    }

    private void PoseCoopGuest(string board)
    {
        var host = CampaignAidProfiles.Store(seeded: true, progressed: true).Load(CampaignAidProfiles.Pilot);
        ushort airframes = CampaignFeature.HangarAirframes(host);
        byte flown = CampaignAidProfiles.MissionsFlown;
        var flow = board switch
        {
            "briefing" => new CoopFlowMessage(NetCoopScreen.Briefing, flown, 1, 1, 0, 3, flown, false, airframes, 0, 0),
            "flightcheck" or "planeselection" or "ammo" =>
                new CoopFlowMessage(NetCoopScreen.FlightCheck, flown, 1, 1, 0, 3, flown, false, airframes, 0, 0),
            "ready" => new CoopFlowMessage(NetCoopScreen.FlightCheck, flown, 1, 1, 0b100, 3, flown, false, airframes, 0, 0),
            "debrief" => new CoopFlowMessage(NetCoopScreen.Debrief, (byte)(flown - 1), 2, 1, 0, 3, flown, true, airframes, 0b11, 4500),
            _ => new CoopFlowMessage(NetCoopScreen.Cabin, flown, 1, 1, 0, 3, flown, false, airframes, 0, 0),
        };

        _shell!.StandInNetDoor(NetDoorAid.CoopGuest(flow, ready: board == "ready", NetDoorAid.HangarWords(host, 3)));
        _shell.Connection.OpenConnection();
        _shell.StepNet(0.0);
        if (board == "planeselection")
        {
            _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignPlaneSelection);
        }
        else if (board == "ammo")
        {
            _shell.Campaign.ShowMissionScreen(OriginalScreen.CampaignAmmo);
        }
    }

    // --debug-join=N, once: N device-less seats with distinct cursors, the last one selected, so
    // the seat strip and the aircraft tags can be shot with one controller.
    private void DebugJoin(PlayerSetupFeature setup)
    {
        int extra = _debugJoin;
        _debugJoin = 0;
        for (int i = 0; i < extra; i++)
        {
            var seat = setup.Join(new MenuIdleSource());
            if (seat == null)
            {
                break;
            }

            seat.Cursor = (i + 1) % Math.Max(1, OriginalRosters.Airframes.Count);
            if (i == extra - 1)
            {
                setup.Select(seat);
            }
        }

        if (extra > 0)
        {
            Log.Info("ui", $"original presentation: --debug-join seated {setup.Seats.Count} players (the added ones have no device)");
        }
    }

    // The source picker's dialog, folders only, over the menu from the staged folder or the data
    // root. A chosen folder is staged there and then, its warning raised when it holds no output.
    private void OpenFolderPicker()
    {
        if (_layer == null || _shell is not { } shell)
        {
            return;
        }

        if (_folderPicker == null)
        {
            _folderPicker = SourceScreen.NewFolderPicker(Lines.Text("shell.choose_mod_folder"));
            _folderPicker.Chosen = folder =>
            {
                if (shell.Options.GameOptions.TakeFolder(folder) is { } warning)
                {
                    shell.RaiseWarning(warning);
                }

                Redraw();
            };
            _layer.AddChild(_folderPicker);
        }

        _folderPicker.Open(shell.Options.GameOptions.ModFolderChoice ?? _dataRoot);
    }

    // The layout editor over a preview HUD on a plain backdrop, a whole-window layer over the menu as
    // the paint editor's is. The OS pointer shows for the drag, and the menu's pads drive it.
    private void OpenHudEditor()
    {
        if (_hudEditor != null)
        {
            return;
        }

        // The HUD art ships in every chapter's archive. The built parts keep their textures once it closes,
        // and ReadChapterTextures leaves the chapter GameData holds where it is.
        using var textures = Data.Planes != null ? new TextureArchive(Data.ReadChapterTextures(HudPreviewChapter)) : null;
        var plane = Data.Planes is { } planes ? new FlightHud.PreviewPlane(planes, textures!, Data.Zrdr, Spec.AircraftSpec.DefaultPlane) : null;
        var canvas = new CanvasLayer { Name = "hud_layout_preview", Layer = HudLayers.PaintEditor };
        var backdrop = new ColorRect { Color = HudPreviewBackdrop, MouseFilter = Control.MouseFilterEnum.Ignore };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        canvas.AddChild(backdrop);
        _parent.AddChild(canvas);
        var mode = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        try
        {
            _hudEditor = HudLayoutEditor.OpenPreview(canvas, OptionsStore.UserOptions(), HudLayoutEditor.PadsFor(0, _player1.Pads), plane);
        }
        catch
        {
            // ⚠ Never leave the backdrop up or the pointer freed on a failed open. The menu would stand
            // behind a sky no key closes.
            Input.MouseMode = MouseCapture.Restorable(mode);
            canvas.QueueFree();
            throw;
        }

        _hudEditor.Closed += saved =>
        {
            // A saved edit stages Custom, so an accept afterwards keeps it; a cancel leaves the row.
            if (saved)
            {
                _shell?.Options.GameOptions.TakeSavedCustom();
            }

            Input.MouseMode = MouseCapture.Restorable(mode);
            canvas.QueueFree();
            _hudEditor = null;
            Redraw();
        };
    }

    private void Redraw()
    {
        if (_hangarCover && _view != null)
        {
            // The propeller turns at its authored rate by the wall clock, so a stalled frame moves it
            // on by the beats that passed.
            int frame = LoadProgress.FrameAt((Time.GetTicksMsec() - _coverStartMs) / 1000.0);
            _view.Show(LoadScreens.Empty, _palette, string.Empty, string.Empty);
            _view.HoldMoving(new[]
            {
                new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, LoadScreens.Propeller[frame]), CoverPropellerX, CoverPropellerY),
            });
        }
        else if (_shell != null && _view != null)
        {
            // Each family writes in its own palette. Paper pages take authored black, the loadout
            // the ammo form's and the join board the scrapbook's. The options pages take the
            // Preferences page's, the hub its own inks, a campaign screen its board component's.
            var palette = _shell.Screen is OriginalScreen.InstantAction or OriginalScreen.InstantActionWrapup
                    or OriginalScreen.HangarInventory ? _paperPalette
                : _shell.Screen == OriginalScreen.InstantActionLoadout ? BoardPalette.Paper
                : _shell.Screen == OriginalScreen.JoinBoard || (_shell.Logbook?.Owns(_shell.Screen) ?? false) ? OriginalJoinBoard.Palette
                : _shell.Screen is OriginalScreen.Options or OriginalScreen.GameOptions or OriginalScreen.Audio
                    or OriginalScreen.Video or OriginalScreen.ControlsPrefs or OriginalScreen.Keys ? _preferencesPalette
                : _shell.IsHangarScreen ? _hangarPalette
                : _shell.CampaignPage == CampaignScreen.Cabin ? CabinPalette
                : _shell.CampaignPage is { } campaign ? CampaignBoards.Palette(campaign)
                : _palette;
            var board = DebugPageOverlay ? PageOverlayProbe.Compose(ProbePlaque(_layout)) : _shell.Compose();
            CaptureLeaf();
            _view.Show(DebugWideBoard ? Widened(board) : board, DebugPageOverlay ? BoardPalette.Paper : palette,
                string.Empty, string.Empty);
        }
    }

    // Renders a turning leaf's two faces into the texture its writing is cut from, once a turn. The logbook makes them while
    // the leaf still lies, so the texture is drawn before the leaf lifts.
    private void CaptureLeaf()
    {
        if (_view == null || _layer == null || _shell?.Logbook?.LeafFaces is not { } faces || ReferenceEquals(faces, _leafFaces))
        {
            return;
        }

        _leafFaces = faces;
        if (_leafCapture == null)
        {
            float texels = OriginalLogbookScreen.LeafTexels;
            _leafCapture = new SubViewport
            {
                Size = new Vector2I((int)(BoardFit.WideWidth * texels), (int)(BoardFit.AuthoredHeight * texels)),
                TransparentBg = true,
                Disable3D = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            };
            _leafCapture.AddChild(ComposedBoardView.Build(_dataRoot, Data.Rimage, grounded: false));
            _layer.AddChild(_leafCapture);
            _view.LivePictures[OriginalLogbookScreen.LeafFacesName] = _leafCapture.GetTexture();
        }

        var board = new ComposedBoard(faces.Pictures, faces.Strokes, faces.Lines, faces.Plaques, faces.Notes,
            backdrop: faces.Backdrop, fills: faces.Fills, overlays: faces.Overlays)
        {
            AuthoredWidth = faces.AuthoredWidth,
        };
        _leafCapture.GetChild<ComposedBoardView>(0).Show(board, OriginalJoinBoard.Palette, string.Empty, string.Empty);
        _leafCapture.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    // The viewer follows the wrap-up page's open photograph, which the page's own rows open and
    // close, so any other screen shows none.
    private void SyncShotViewer()
    {
        if (_shotViewer == null || _shell == null)
        {
            return;
        }

        var shot = _shell.Screen == OriginalScreen.InstantActionWrapup ? _shell.Wrapup.Viewing : null;
        if (shot == _shotViewer.Shot)
        {
            return;
        }

        if (shot == null)
        {
            _shotViewer.Close();
        }
        else
        {
            _shotViewer.Open(shot);
        }
    }
}
