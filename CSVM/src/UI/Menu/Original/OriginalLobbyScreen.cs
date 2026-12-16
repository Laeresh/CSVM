using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Flight;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Net;
using CSVM.Session;
using CSVM.Session.Campaign;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Hangar;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>The Multiplayer Lobby's four tabs, in the order the tab strip draws them.</summary>
public enum LobbyTab
{
    /// <summary>Mission Options: environment, type, victory, teams, lives and planes.</summary>
    Mission,

    /// <summary>Select Plane: the stock airframe or custom plane this pilot flies.</summary>
    Plane,

    /// <summary>Select Ammo: the gun ammunition and the rocket on each wing cell.</summary>
    Ammo,

    /// <summary>Game Scores, greyed until a match has been flown.</summary>
    Scores,
}

/// <summary>
/// The original's Multiplayer Lobby over <see cref="DogfightLobby"/>, drawn from the lobby scripts'
/// own placements (<c>docs/org/menu-inventory.md</c>). The player list, Ready, chat, Boot and Leave
/// Game stand on every tab, Boot removing the guest whose row a host picked. Only a Dogfight flies,
/// so Capture the Flag, the zeppelin mode and the teams draw greyed. Select... opens the outlaw list
/// over the tab page while Outlaw Components is ticked. The host's options lock while the host is
/// Ready. Every pilot's own picks stay live, and changing one clears that pilot's Ready.
/// </summary>
public sealed class OriginalLobbyScreen : IOriginalScreenModule
{
    /// <summary>The Mission Options tab.</summary>
    public const string MissionTabKey = "MPL_TAB_MISSION";

    /// <summary>The Select Plane tab.</summary>
    public const string PlaneTabKey = "MPL_TAB_PLANE";

    /// <summary>The Select Ammo tab.</summary>
    public const string AmmoTabKey = "MPL_TAB_AMMO";

    /// <summary>The Game Scores tab, greyed until a match has been flown from this lobby.</summary>
    public const string ScoresTabKey = "MPL_TAB_SCORES";

    /// <summary>The Game Scores scroll bar's up arrow, a row while the scores outgrow the page.</summary>
    public const string ScoresUpKey = "MPL_B_SCORESUP";

    /// <summary>The Game Scores scroll bar's down arrow.</summary>
    public const string ScoresDownKey = "MPL_B_SCORESDOWN";

    /// <summary>The chat pane's scroll bar's up arrow, a row while the chat outgrows the pane.</summary>
    public const string ChatUpKey = "MPL_B_CHATUP";

    /// <summary>The chat pane's scroll bar's down arrow.</summary>
    public const string ChatDownKey = "MPL_B_CHATDOWN";

    /// <summary>The player list's scroll bar's up arrow, a row while the list outgrows its rows.
    /// </summary>
    public const string PlayersUpKey = "MPL_B_PLAYERSUP";

    /// <summary>The player list's scroll bar's down arrow.</summary>
    public const string PlayersDownKey = "MPL_B_PLAYERSDOWN";

    /// <summary>The Mission Environment box.</summary>
    public const string EnvironmentKey = "MPL_D_ENVIRONMENT";

    /// <summary>The Mission Type box.</summary>
    public const string TypeKey = "MPL_D_TYPE";

    /// <summary>The remake-only Course box under the Type box: the Danger Zones or an authored
    /// course. Both ends see it for a Stunt Race in a chapter with courses, live on the host.</summary>
    public const string CourseKey = "MPL_D_COURSE";

    /// <summary>LAUNCH!, live on the host once every pilot is Ready.</summary>
    public const string LaunchKey = "MPL_B_LAUNCH";

    /// <summary>The Time victory radio.</summary>
    public const string TimeRadioKey = "MPL_R_TIME";

    /// <summary>The Score victory radio.</summary>
    public const string ScoreRadioKey = "MPL_R_SCORE";

    /// <summary>The Time box, in minutes.</summary>
    public const string TimeKey = "MPL_E_TIME";

    /// <summary>The Score box.</summary>
    public const string ScoreKey = "MPL_E_SCORE";

    /// <summary>Restrict Number of Teams, live on the host.</summary>
    public const string TeamsKey = "MPL_C_TEAMS";

    /// <summary>The minimum team count box, live while Restrict Number of Teams is ticked.</summary>
    public const string MinTeamsKey = "MPL_E_MINTEAMS";

    /// <summary>The maximum team count box, live while Restrict Number of Teams is ticked.</summary>
    public const string MaxTeamsKey = "MPL_E_MAXTEAMS";

    /// <summary>Capture the Flag's own-flag-home rule, the host's option the original lacks. Shown
    /// only while the type is Capture the Flag.</summary>
    public const string FlagHomeKey = "MPL_C_FLAGHOME";

    /// <summary>Allow Custom Decals, the host's switch the original lacks, which relays players' own
    /// decal pictures.</summary>
    public const string DecalsKey = "MPL_C_DECALS";

    /// <summary>Allow Custom Paint, the host's switch the original lacks, which shows everyone the
    /// paint jobs the others fly.</summary>
    public const string PaintKey = "MPL_C_PAINT";

    /// <summary>The prefix of a team count box's arrows: <c>MIN+</c>, <c>MIN-</c>, <c>MAX+</c> and
    /// <c>MAX-</c> follow it.</summary>
    public const string TeamArrowPrefix = "MPL_B_TEAMS_";

    /// <summary>The prefix of a player list's team row, followed by the team's number, which a press
    /// picks for Join Team.</summary>
    public const string TeamRowKeyPrefix = "MPL_R_TEAM_";

    /// <summary>The Limited Lives checkbox.</summary>
    public const string LimitedLivesKey = "MPL_C_LIVES";

    /// <summary>The Lives box.</summary>
    public const string LivesKey = "MPL_E_LIVES";

    /// <summary>The Auto Respawn checkbox.</summary>
    public const string AutoRespawnKey = "MPL_C_RESPAWN";

    /// <summary>Allow Custom Planes, live on the host.</summary>
    public const string CustomPlanesKey = "MPL_C_CUSTOM";

    /// <summary>Outlaw Components, live on the host.</summary>
    public const string OutlawKey = "MPL_C_OUTLAW";

    /// <summary>The outlaw list's Select..., View... on a guest, live while Outlaw Components is
    /// ticked.</summary>
    public const string SelectKey = "MPL_B_SELECT";

    /// <summary>The Default Planes sub-tab.</summary>
    public const string DefaultPlanesKey = "MPL_TAB_DEFAULT";

    /// <summary>The Custom Planes sub-tab, live while the host allows custom planes.</summary>
    public const string CustomTabKey = "MPL_TAB_CUSTOM";

    /// <summary>The Select Plane box.</summary>
    public const string PlaneKey = "MPL_D_PLANE";

    /// <summary>The Guns sub-tab.</summary>
    public const string GunsTabKey = "MPL_TAB_GUNS";

    /// <summary>The Rockets sub-tab.</summary>
    public const string RocketsTabKey = "MPL_TAB_ROCKETS";

    /// <summary>Boot, live on the host while a guest's row is picked. The script's KDA, which its
    /// refresh 1301 mails live on the host with a player row picked; its press is <c>$$A$$</c> 1005.
    /// </summary>
    public const string BootKey = "MPL_B_BOOT";

    /// <summary>The prefix of a host's player list row, which a press picks for Boot.</summary>
    public const string PlayerKeyPrefix = "MPL_R_PLAYER_";

    /// <summary>The team button: Create Team on no team, Join Team with a team row picked, Leave
    /// Team on a team. Live while this pilot is not Ready, as the script's <c>GDA</c> gates it.
    /// </summary>
    public const string TeamKey = "MPL_B_TEAM";

    /// <summary>The large Ready checkbox.</summary>
    public const string ReadyKey = "MPL_C_READY";

    /// <summary>The chat edit box.</summary>
    public const string ChatKey = "MPL_E_CHAT";

    /// <summary>Send, which sends the chat box's line.</summary>
    public const string SendKey = "MPL_B_SEND";

    /// <summary>Leave Game, back to the games list.</summary>
    public const string LeaveKey = "MPL_B_LEAVE";

    /// <summary>The remake's COPY control on a host's first pinned Network row, which copies its
    /// join code or address. The row spans the line, so a click or a tap on the code copies it.
    /// </summary>
    public const string CopyKey = "MPL_B_COPY";

    /// <summary>Add Bot on Mission Options, remake-only: one bot row (<see cref="DogfightLobby.AddBot"/>).
    /// </summary>
    public const string AddBotKey = "MPL_B_ADDBOT";

    /// <summary>Fill to on Mission Options: bot rows until the field holds the count box's pilots.
    /// </summary>
    public const string FillKey = "MPL_B_FILL";

    /// <summary>Fill to's count box, a total of pilots, people and bots together.</summary>
    public const string FillCountKey = "MPL_E_FILL";

    /// <summary>The prefix of the count box's arrows: <c>+</c> and <c>-</c> follow it.</summary>
    public const string FillArrowPrefix = "MPL_B_FILL_";

    /// <summary>A picked bot's Callsign box, standing on Select Plane in the pilot's own picker's
    /// place.</summary>
    public const string BotNameKey = "MPL_BOT_E_NAME";

    /// <summary>A picked bot's plane box: Random, then the eleven stock airframes.</summary>
    public const string BotPlaneKey = "MPL_BOT_D_PLANE";

    /// <summary>A picked bot's skill box: novice, veteran, ace.</summary>
    public const string BotSkillKey = "MPL_BOT_D_SKILL";

    /// <summary>A picked bot's team box: no team, then every standing team.</summary>
    public const string BotTeamKey = "MPL_BOT_D_TEAM";

    /// <summary>Removes the picked bot's row.</summary>
    public const string RemoveBotKey = "MPL_BOT_B_REMOVE";

    /// <summary>Lets the picked bot go, back to the pilot's own plane.</summary>
    public const string BotDoneKey = "MPL_BOT_B_DONE";

    /// <summary>How many rows the player list shows.</summary>
    public const int VisiblePlayers = 11;

    /// <summary>Where a player row's plane column starts, remake-only: the original's list names
    /// no plane. The column ends <see cref="PlaneWidth"/> on, clear of the bot tag and the Ready mark.
    /// </summary>
    internal const float PlaneX = ListX + 136f;

    /// <summary>The plane column's width, ending 4 px short of the bot tag's box.</summary>
    internal const float PlaneWidth = NameWidth - 14f - 136f - 4f;

    private const string GunKeyPrefix = "MPL_D_GUN_";
    private const string CellKeyPrefix = "MPL_D_CELL_";

    private const string Background = "MP_LOBBY_BACKGROUND.JPG";
    private const string SmallArt = "MP_B_SMALL.PNG";
    private const string MediumArt = "MP_B_MEDIUM.PNG";
    private const string LargeArt = "MP_B_LARGE.PNG";
    private const string ReadyArt = "MP_B_CHECKBOXLARGE.PNG";
    private const string RadioArt = "MP_B_RADIO8STATESSM.PNG";
    private const string CheckArt = "MP_B_CHECKBOX8STATES.PNG";
    private const string MarkArt = "MP_B_CHECKBOX.PNG";
    private const string ArrowArt = "MP_B_LISTBOXARROW.PNG";
    private const float MemberIndent = 12f;

    // The bot editor's faces: the Mission Options dropdowns' for its boxes and captions, and their
    // titles' for its labels. The Select Plane script's typewriter face is the pilot's own page's.
    private const int BotFace = 10558;
    private const int BotLabelFace = 10096;
    private const string TabLargeArt = "MP_LOBBY_TABLARGE.PNG";
    private const string TabSmallArt = "MP_LOBBY_TABSMALL.PNG";
    private const string IconArt = "MP_PLANEICONSTOPFRONT.PNG";

    // The tab page's corner and the two list geometries every tab shares.
    private const float PageX = 314f;
    private const float PageY = 26f;
    private const float ListX = 34f;
    private const float ListY = 83f;
    private const float ListPitch = 20f;
    private const float NameWidth = 230f;
    private const float ChatX = 34f;
    private const float ChatY = 373f;
    private const float ChatWidth = 735f;
    private const float ChatHeight = 165f;
    private const float ChatNameColumn = 100f;

    // Mission Options' left column: the type's description, then the remake's Bots block, whose
    // hint line ends just above LAUNCH!. The description is boxed to the gap between them, so a
    // longer wrap steps its face down rather than running into the block.
    // ⚠ Keep the pitch. Without it the view wraps with the engine's own breaker. That can wrap one
    // line more than the box's fit counted, and the last line lands on the Bots heading.
    private const float DescriptionY = PageY + 134f;
    private const float DescriptionPitch = 16f;
    private const float BotsY = PageY + 205f;

    // The Teams heading's top. The own-flag-home box and label stand on its baseline.
    private const float TeamsY = PageY + 110f;

    // The lines' column in the chat pane, ending 4 px clear of the pane's scroll control at x 757.
    // That control stands over the bar the background paints at the pane's right.
    private const float ChatTextWidth = ChatWidth - ChatNameColumn - 16f;
    private const float CopyWidth = 48f;
    private const float DisabledArrow = 0.45f;
    private const int IconFrames = 11;

    private static readonly string[] TabKeys = { MissionTabKey, PlaneTabKey, AmmoTabKey, ScoresTabKey };
    private static readonly string[] TabPages =
        { "MP_LOBBY_MISSION.PNG", "MP_LOBBY_PLANE.PNG", "MP_LOBBY_AMMO.PNG", "MP_LOBBY_STATSCREEN.PNG" };

    private static readonly float[] TabX = { 324f, 442f, 548f, 656f };
    private static readonly float[] TabWidth = { 110f, 100f, 100f, 100f };
    private static readonly int[] TabIds = { 10094, 10114, 10119, 10507 };
    private static readonly string[] TabNames = { "Mission Options", "Select Plane", "Select Ammo", "Game Scores" };
    private static readonly string[] ShortNames =
    {
        "Hoplite", "Hellhound", "Balmoral", "Bloodhawk", "Brigand", "Devastator", "Firebrand", "Fury",
        "Kestrel", "Peacemaker", "Warhawk",
    };

    private static readonly string[] RatingWords = { "Poor", "Fair", "Average", "Good", "Excellent" };
    private static readonly int[] Calibres = { 70, 60, 50, 40, 30 };
    // The string table's three types; Stunt Race, the fourth, is the remake's and has no id.
    private static readonly string[] TypeNames = { "Capture the Flag", "Deathmatch", "Zeppelin vs Zeppelin" };
    private static readonly int[] TypeDescriptions = { 10124, 10123, 10125 };
    // The fallback words of the scores page's headers, in OriginalRaceTable.HeaderBoxes' order.
    private static readonly string[] ScoreHeaders = { "Team Name", "Points", "Kills", "Deaths", "Hits %" };

    // The scores page's scroll bar over the landed match's lines.
    private static readonly OriginalScrollBar ScoresBar = OriginalRaceTable.ScrollBar(PageX, PageY);

    // The player list's bar, remake-only: the original's sixteen people and no bots fit its rows.
    // It wears the chat's track inside the pane's right border, clear of the Ready marks.
    private static readonly OriginalScrollBar PlayersBar =
        new(292f, ListY - 2f, VisiblePlayers * ListPitch, VisiblePlayers, new BoardTint(0x20, 0x24, 0x18));

    // The scripts' colours beyond the plaque labels' four: the tab ink, the picked sub-tab's red,
    // the Ready? label, the LAUNCH! blink and the own name.
    private static readonly BoardTint TabDisabled = new(128, 128, 128);
    private static readonly BoardTint Black = new(0, 0, 0);
    private static readonly BoardTint Picked = new(142, 0, 0);
    private static readonly BoardTint ReadyLabel = new(255, 255, 170);
    private static readonly BoardTint LaunchBlink = new(255, 50, 25);
    private static readonly BoardTint OwnName = new(255, 0, 0);

    // The remake's pinned internet line, in the picked sub-tab's dark red so it reads apart from chat.
    private static readonly BoardTint Pinned = Picked;

    // The bot tag, a remake word too, in the same dark red so it reads apart from the names.
    private static readonly BoardTint BotInk = Picked;

    // The picked row's fill, the script's KEA.NF on the player list (MULTIPLAYERLOBBY_READY.SCRIPT).
    private static readonly (byte R, byte G, byte B) PickedRow = (209, 180, 120);

    private readonly Func<NetPlayFeature?> _net;
    private readonly IOriginalScreenHost _host;
    private readonly MultiplayerBoardText _text;
    private readonly Func<StockLoadouts?> _stock;
    private readonly Func<int, IReadOnlyList<int>> _pads;
    private readonly Action _walkSeats;
    private readonly Func<string?> _pilotName;
    private readonly Func<IReadOnlyList<CustomPlaneDef>> _customs;
    private readonly OriginalOutlawList _outlaw;
    private readonly OriginalTeamBox _teamBox;

    // The Course box's courses by chapter, read once per visit to the lobby.
    private readonly Dictionary<string, IReadOnlyList<CSVM.Flight.Modes.Course>> _courses = new(StringComparer.Ordinal);
    private string? _open;

    // The team row picked for Join Team, 0 for none. A pick is a team or a player, never both.
    private byte _pickedTeam;

    // The name the last Create Team took, which the box opens on next, as the script's 2142 keeps it.
    private string _lastTeamName = string.Empty;
    private int _listTop;
    private int _scoresTop;
    private int _playersTop;

    // The chat window's first line, and whether the reader scrolled it up off the newest line.
    private int _chatTop;
    private bool _chatHeld;
    private string _chat = string.Empty;
    private string? _typing;
    private string _draft = string.Empty;
    private double _clock;
    private int _blink;
    private int _heard;

    // The peer whose row the host picked for Boot, -1 for none. Held by peer, so a row moving up
    // when another guest leaves never boots the wrong pilot.
    private int _picked = -1;

    // The bot whose row the host picked for editing, -1 for none, held by the bot's id as _picked
    // is by peer. A pick is a peer, a bot or a team, never two of them.
    private int _pickedBot = -1;
    private int _fillTo = DogfightLobby.DefaultFillTo;
    private IReadOnlyList<string>? _botNames;

    /// <summary>A lobby module over the door <paramref name="net"/> answers. Its words come from the
    /// string table under <paramref name="dataRoot"/>, its fits from <paramref name="stock"/>. Each
    /// local seat's flight devices are <paramref name="pads"/>, and the pilot's name is
    /// <paramref name="pilotName"/>, null for none. The pilot's saved custom planes are
    /// <paramref name="customs"/>, none when null. Ready with a further seat joined runs
    /// <paramref name="walkSeats"/>, the per-seat aircraft screen, which ends in <see cref="ReadySeats"/>.</summary>
    public OriginalLobbyScreen(
        Func<NetPlayFeature?> net, IOriginalScreenHost host, string? dataRoot, Func<StockLoadouts?>? stock,
        Func<int, IReadOnlyList<int>>? pads = null, Func<string?>? pilotName = null,
        Func<IReadOnlyList<CustomPlaneDef>>? customs = null, Action? walkSeats = null)
    {
        _walkSeats = walkSeats ?? (() => { });
        _customs = customs ?? (() => Array.Empty<CustomPlaneDef>());
        _net = net ?? throw new ArgumentNullException(nameof(net));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _text = new MultiplayerBoardText(_host, dataRoot);
        _outlaw = new OriginalOutlawList(_text);
        _teamBox = new OriginalTeamBox(_host, _text);
        _stock = stock ?? (() => null);
        _pads = pads ?? (_ => Array.Empty<int>());
        _pilotName = pilotName ?? (() => null);
    }

    private enum TeamButtonAction
    {
        Create,
        Join,
        Leave,
    }

    /// <summary>The line under the Type box for a Stunt Race, the remake-only type, so no string
    /// table id carries it. It is written in the register of the original's three.</summary>
    public static string StuntRaceDescription => Lines.Text("lobby.stunt_race_description");

    /// <summary>The line pinned over a guest's chat while its host flies a match the guest joined
    /// too late for. Remake-only rule: no langui line says what happens next.</summary>
    public static string MatchInProgress => Lines.Text("lobby.match_in_progress");

    /// <summary>The tag a bot's row carries in the player list's Ready column, where a person's
    /// Ready mark stands, and beside its name on Game Scores. Remake-only rule: the original has no
    /// bots.</summary>
    public static string BotTag => Lines.Text("lobby.bot_tag");

    /// <summary>The bot team box's first item, which hands the bot to the lobby's balancing.</summary>
    public static string AutoTeam => Lines.Text("lobby.auto_team");

    /// <summary>The tab showing.</summary>
    public LobbyTab Tab { get; private set; } = LobbyTab.Mission;

    /// <summary>Whether the Select Ammo tab shows its Rockets page rather than its Guns page.</summary>
    public bool Rockets { get; private set; }

    /// <summary>Whether the Select Plane tab lists the pilot's custom planes rather than the stock
    /// ones.</summary>
    public bool CustomPlanes { get; private set; }

    /// <summary>The dropdown whose list stands open, or null.</summary>
    public string? OpenDropdown => _open;

    /// <summary>Whether the outlaw list stands over the tab page.</summary>
    public bool OutlawListOpen => _outlaw.IsOpen;

    /// <summary>The outlaw list's sub-tab showing.</summary>
    public OutlawPage OutlawPage => _outlaw.Page;

    /// <summary>The chat box's line as typed so far.</summary>
    public string ChatDraft => _chat;

    /// <summary>The rows pinned over the chat under <see cref="PinnedName"/>. On a host they are
    /// <see cref="CoopDoorText.HostLobbyLines"/>: its join code or its wait for one, else its address
    /// and why there is no code. The copy hint follows the seat's device. A guest that joined while
    /// its host flies a match reads <see cref="MatchInProgress"/>. Empty on any other guest. A
    /// machine flying fewer seats than it joined reads <see cref="NetPlayFeature.SeatsShort"/> last.</summary>
    public IReadOnlyList<string> NetworkRows
    {
        get
        {
            if (_net() is not { } net)
            {
                return Array.Empty<string>();
            }

            var rows = new List<string>(WaitsOnMatch ? new[] { MatchInProgress } : (IEnumerable<string>)CoopDoorText.HostLobbyLines(net, _host.CopyWay));
            if (net.SeatsShort is { Length: > 0 } cut)
            {
                rows.Add(cut);
            }

            return rows;
        }
    }

    /// <summary>The name the first pinned row stands under, <see cref="CoopDoorText.NoteName"/>.
    /// While a guest waits on its host's match it is langui 10090 "In Progress", the original's word
    /// for a running game.</summary>
    public string PinnedName => WaitsOnMatch ? _text.Word(10090, "In Progress") : CoopDoorText.NoteName;

    /// <summary>Whether this lobby is a guest's, held while its host flies a match it joined too late
    /// for (<see cref="DogfightLobby.WaitsOnMatch"/>).</summary>
    public bool WaitsOnMatch => _net() is { } net && Lobby is { } lobby && lobby.WaitsOnMatch(net.Advert?.Status);

    /// <summary>The peer whose row the host picked for Boot, or -1 while none is picked or that
    /// guest has left.</summary>
    public int PickedPeer => Lobby is { IsHost: true } lobby && RowOf(lobby, _picked) > 0 ? _picked : -1;

    /// <summary>Whether the CREATE TEAM box stands over the lobby.</summary>
    public bool TeamBoxOpen => _teamBox.IsOpen;

    /// <summary>The team row picked for Join Team, 0 while none is picked or that team is gone.
    /// </summary>
    public byte PickedTeam => Lobby is { } lobby && HasTeam(lobby, _pickedTeam) ? _pickedTeam : (byte)0;

    /// <summary>The id of the bot whose row the host picked, which Select Plane then edits. It is
    /// -1 while none is picked or that row is gone.</summary>
    public int PickedBot => Lobby is { IsHost: true } lobby && lobby.BotById(_pickedBot) != null ? _pickedBot : -1;

    /// <summary>The pilots Fill to fills the field to, its count box's value.</summary>
    public int FillCount => _fillTo;

    /// <summary>Whether seat 0's typed characters feed one of the lobby's boxes. That holds while
    /// the lobby shows with a box focused and nothing over it, or the CREATE TEAM box's name.
    /// </summary>
    internal bool CapturingText =>
        _host.Screen == OriginalScreen.Lobby && !_host.DialogOpen && _open == null
        && (_teamBox.IsOpen ? _teamBox.CapturingText : IsBox(_host.FocusedKey));

    private DogfightLobby? Lobby => _net()?.Dogfight;

    // The chat line face's size, and the pane's pitch a line and the COPY row stand on.
    private float ChatSize => _text.Regular(10575)?.Pixels ?? MultiplayerBoardText.TextFallback;

    private float ChatPitch => ChatSize + 2f;

    // The view draws a plain line's baseline at its top plus its size.
    private float TeamsBaseline => TeamsY + (_text.Regular(10099)?.Pixels ?? MultiplayerBoardText.TextFallback);

    private float PlanesBaseline => PageY + 227f + (_text.Regular(10101)?.Pixels ?? MultiplayerBoardText.TextFallback);

    // Allow Custom Paint stands in the gap over Allow Custom Decals, clear of the Lives box.
    private float PaintBaseline => PlanesBaseline - 12f;

    // The lobby while the outlaw list stands over its tab page, else null.
    private DogfightLobby? Outlawing => _outlaw.IsOpen ? Lobby : null;

    /// <summary>A host's player list row's key by its place in the list, the host's own being 0.
    /// </summary>
    public static string PlayerKey(int row) => PlayerKeyPrefix + row.ToString(CultureInfo.InvariantCulture);

    /// <summary>A player list's team row's key by the team's number.</summary>
    public static string TeamRowKey(int team) => TeamRowKeyPrefix + team.ToString(CultureInfo.InvariantCulture);

    /// <summary>What a team row reads: the team's name and its member count, each seat a member
    /// machine flies counted once.</summary>
    public static string TeamRowText(string name, int members) =>
        $"{name} ({members.ToString(CultureInfo.InvariantCulture)})";

    /// <summary>A gun box's key by its zero-based slot.</summary>
    public static string GunKey(int slot) => GunKeyPrefix + slot.ToString(CultureInfo.InvariantCulture);

    /// <summary>A rocket box's key by its zero-based wing cell.</summary>
    public static string CellKey(int cell) => CellKeyPrefix + cell.ToString(CultureInfo.InvariantCulture);

    /// <summary>The chat pane's scroll bar over a window of rows, which the race sheet's splits
    /// borrow with the pane. It is MULTIPLAYERLOBBY_CHAT.SCRIPT's <c>KG</c> at (757, 368), 175 tall,
    /// over its <c>KF</c> 0xff202418.</summary>
    public static OriginalScrollBar ChatBar(int rows) => new(757f, 368f, 175f, rows, new BoardTint(0x20, 0x24, 0x18));

    /// <summary>Whether a screen is this module's.</summary>
    public bool Owns(OriginalScreen screen) => screen == OriginalScreen.Lobby;

    /// <summary>The games list's Create Game: a listen server with the lobby standing on it. The
    /// host goes by the callsign Player Information set, else by the pilot's own name. A socket that will not open says why over the page it was asked from.</summary>
    public void OpenHost()
    {
        if (_net() is not { } net)
        {
            return;
        }

        net.StopSearch();
        if (net.Stage is NetDoorStage.Failed)
        {
            net.Close();
        }

        TakePilotName(net);
        net.OpenDogfightHost(NetSeats.MaxPlayers - 1);
        if (net.Dogfight == null)
        {
            _host.RaiseDialog(net.Fault.Length > 0 ? net.Fault : Lines.Text("lobby.not_hosted"), DialogIcon.Warning,
                new OriginalDialogAnswer(OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey, _text.Word(100, "OK"), null));
            return;
        }

        net.Dogfight.CallsignPool = BotNames();
        Enter();
    }

    /// <summary>A joined Dogfight guest's way in, once its host's advert names a Dogfight.</summary>
    public void OpenGuest()
    {
        if (_net() is { } net)
        {
            TakePilotName(net);
            net.Dogfight?.Show();
        }

        Enter();
    }

    /// <summary>Back from a match onto its lobby's Game Scores page, every Ready cleared, a stunt race's
    /// table in <paramref name="race"/>. A start or game the host <paramref name="cancelled"/> lands
    /// on the lobby's first tab instead, the last scores kept. False when the door no longer holds a
    /// lobby, and the caller then shows the games list.</summary>
    public bool Land(IReadOnlyList<DogfightScore> scores, IReadOnlyList<RaceTableRow>? race = null, bool cancelled = false)
    {
        ArgumentNullException.ThrowIfNull(scores);
        if (_net() is not { CanLaunch: true } || Lobby is not { Shown: true } lobby)
        {
            return false;
        }

        if (cancelled)
        {
            lobby.Land(lobby.Scores, lobby.RaceScores.Count > 0 ? lobby.RaceScores : null);
            Enter();
            return true;
        }

        lobby.Land(scores, race);
        Enter();
        Tab = LobbyTab.Scores;
        _scoresTop = 0;
        return true;
    }

    /// <summary>Shows a tab directly, the screenshot aids' door. It opens Game Scores too, which
    /// the pointer cannot.</summary>
    public void ShowTab(LobbyTab tab, bool rockets = false)
    {
        _open = null;
        _outlaw.Close();
        Tab = tab;
        Rockets = rockets;
    }

    /// <summary>Opens the outlaw list on a sub-tab directly over Mission Options, the screenshot
    /// aids' door. Nothing opens without a lobby.</summary>
    public void ShowOutlawList(OutlawPage page)
    {
        ShowTab(LobbyTab.Mission);
        if (Lobby is { } lobby)
        {
            _outlaw.Open(lobby);
            _outlaw.Show(page);
        }
    }

    /// <summary>Picks bot row <paramref name="id"/> and shows Select Plane on it, as a press on its
    /// row does, the screenshot aids' door. Nothing is picked on a guest or for a row not there.
    /// </summary>
    public void ShowBot(int id)
    {
        ShowTab(LobbyTab.Plane);
        _pickedBot = Lobby is { IsHost: true } lobby && lobby.BotById(id) != null ? id : -1;
        _picked = -1;
        _pickedTeam = 0;
    }

    /// <summary>Stands the CREATE TEAM box over the lobby, as the team button's Create Team does.
    /// Nothing opens without a lobby or while this pilot may not create a team.</summary>
    public void ShowTeamBox()
    {
        if (Lobby is { } lobby && TeamButton(lobby) == TeamButtonAction.Create && !lobby.Ready)
        {
            _open = null;
            _teamBox.Open(_lastTeamName);
        }
    }

    /// <summary>The showing tab's rows, or the open list's items alone while one stands open, or
    /// the CREATE TEAM box's alone while it stands.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_teamBox.IsOpen)
        {
            _teamBox.Rows(rows);
            return;
        }

        if (OpenList() is { } drop)
        {
            _listTop = OriginalDropLists.Top(drop, _listTop, _host.FocusedRow);
            OriginalDropLists.AddRows(drop, _listTop, rows,
                (art, width, height) => OriginalWidgets.StripSize(art, _host.Measure, width, height));
            return;
        }

        Widgets(rows);
    }

    /// <summary>Every dropdown shows all its items, so only the outlaw list's long pages, a long
    /// Game Scores page and a long chat scroll.</summary>
    public void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_open == null)
        {
            _outlaw.Lists(lists);
            if (!_outlaw.IsOpen && Tab == LobbyTab.Scores && Lobby is { } lobby && ScoresBar.Scrolls(ScoreCount(lobby)))
            {
                lists.Add(new OriginalList("MPL_L_SCORES", ScoresBar.Window(PageX + OriginalRaceTable.RowX, ScoreCount(lobby), _scoresTop),
                    top => _scoresTop = top));
            }

            if (!_outlaw.IsOpen && Lobby is { } listed && ListEntries(listed).Count is var entries && PlayersBar.Scrolls(entries))
            {
                lists.Add(new OriginalList("MPL_L_PLAYERS", PlayersBar.Window(ListX, entries, _playersTop),
                    top => _playersTop = PlayersBar.Clamp(top, entries)));
            }

            if (Lobby is { } talk && ChatWindow(talk.Chat.Count) is var (bar, _, first) && bar.Scrolls(talk.Chat.Count))
            {
                lists.Add(new OriginalList("MPL_L_CHAT", bar.Window(ChatX, talk.Chat.Count, first),
                    top => ScrollChat(bar, talk.Chat.Count, top)));
            }
        }
    }

    /// <summary>A sideways step on a live dropdown picks its next allowed value.</summary>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_open != null || focus < 0 || focus >= rows.Count || direction == 0)
        {
            return false;
        }

        var row = rows[focus];
        if (row.Kind != OriginalRowKind.Dropdown || !row.Enabled || DropdownFor(row.Key) is not { } list || list.Items.Count == 0)
        {
            return false;
        }

        int step = Math.Sign(direction);
        int at = list.Current;
        for (int i = 0; i < list.Items.Count; i++)
        {
            at = ((at + step) % list.Items.Count + list.Items.Count) % list.Items.Count;
            if (list.Allowed(at))
            {
                list.Select(at);
                return true;
            }
        }

        return true;
    }

    /// <summary>Closes the open list and puts the focus back on its box.</summary>
    public bool CloseDropdown()
    {
        if (_open is not { } key)
        {
            return false;
        }

        _open = null;
        _host.FocusKey(key);
        return true;
    }

    /// <summary>The lobby's answer to an activated row.</summary>
    public MenuExit? Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _typing = null;
        var lobby = Lobby;
        if (OriginalTeamBox.Owns(row.Key))
        {
            if (_teamBox.Activate(row.Key) is { } name)
            {
                _lastTeamName = name;
                lobby?.CreateTeam(name);
            }

            if (!_teamBox.IsOpen)
            {
                _host.FocusKey(TeamKey);
            }

            return null;
        }

        if (row.Key.IndexOf(':', StringComparison.Ordinal) is var colon and > 0)
        {
            PickFromList(row.Key[..colon], row.Key[(colon + 1)..]);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, PlayerKeyPrefix) is { } listed)
        {
            // A second press on the picked row lets it go, as the script's row mailbox does. A bot's
            // row opens Select Plane on that bot.
            _pickedTeam = 0;
            if (lobby?.BotAt(listed) is int bot and >= 0)
            {
                _pickedBot = bot == _pickedBot ? -1 : bot;
                _picked = -1;
                Tab = _pickedBot >= 0 ? LobbyTab.Plane : Tab;
                return null;
            }

            int peer = lobby?.PeerAt(listed) ?? -1;
            _picked = peer == _picked ? -1 : peer;
            _pickedBot = -1;
            return null;
        }

        if (row.Key.StartsWith(FillArrowPrefix, StringComparison.Ordinal))
        {
            _fillTo = Math.Clamp(_fillTo + (row.Key.EndsWith('+') ? 1 : -1), 2, NetSeats.MaxPlayers);
            return null;
        }

        if (OriginalWidgets.Indexed(row.Key, TeamRowKeyPrefix) is { } team)
        {
            _pickedTeam = team == _pickedTeam ? (byte)0 : (byte)team;
            _picked = -1;
            _pickedBot = -1;
            return null;
        }

        if (row.Key.StartsWith(TeamArrowPrefix, StringComparison.Ordinal) && lobby != null)
        {
            string arrow = row.Key[TeamArrowPrefix.Length..];
            int by = arrow.EndsWith('+') ? 1 : -1;
            _ = arrow.StartsWith("MIN", StringComparison.Ordinal)
                ? lobby.SetMinTeams(lobby.Options.MinTeams + by)
                : lobby.SetMaxTeams(lobby.Options.MaxTeams + by);
            return null;
        }

        if (OriginalOutlawList.Owns(row.Key))
        {
            _outlaw.Activate(lobby, row.Key);
            if (!_outlaw.IsOpen)
            {
                _host.FocusKey(SelectKey);
            }

            return null;
        }

        switch (row.Key)
        {
            case SelectKey:
                if (lobby is { Rules.Outlawing: true })
                {
                    _outlaw.Open(lobby);
                    _host.FocusKey(OriginalOutlawList.TabKey(OutlawPage.Airframes));
                }

                return null;
            case MissionTabKey:
            case PlaneTabKey:
            case AmmoTabKey:
            case ScoresTabKey:
                Tab = (LobbyTab)Array.IndexOf(TabKeys, row.Key);
                _pickedBot = -1;
                return null;
            case ScoresUpKey:
            case ScoresDownKey:
                if (lobby != null)
                {
                    _scoresTop = ScoresBar.Clamp(_scoresTop + (row.Key == ScoresUpKey ? -1 : 1), ScoreCount(lobby));
                }

                return null;
            case PlayersUpKey:
            case PlayersDownKey:
                if (lobby != null)
                {
                    _playersTop = PlayersBar.Clamp(_playersTop + (row.Key == PlayersUpKey ? -1 : 1), ListEntries(lobby).Count);
                }

                return null;
            case ChatUpKey:
            case ChatDownKey:
                if (lobby != null)
                {
                    var (chatBar, _, chatTop) = ChatWindow(lobby.Chat.Count);
                    ScrollChat(chatBar, lobby.Chat.Count, chatTop + (row.Key == ChatUpKey ? -1 : 1));
                }

                return null;
            case AddBotKey:
                lobby?.AddBot();
                return null;
            case FillKey:
                lobby?.FillTo(_fillTo);
                return null;
            case RemoveBotKey:
                if (lobby != null && lobby.RemoveBot(PickedBot))
                {
                    _pickedBot = -1;
                }

                return null;
            case BotDoneKey:
                _pickedBot = -1;
                return null;
            case GunsTabKey:
                Rockets = false;
                return null;
            case RocketsTabKey:
                Rockets = true;
                return null;
            case DefaultPlanesKey:
                CustomPlanes = false;
                return null;
            case CustomTabKey:
                CustomPlanes = true;
                return null;
            case CustomPlanesKey:
                lobby?.SetAllowCustomPlanes(!lobby.Rules.AllowCustom);
                return null;
            case OutlawKey:
                lobby?.SetOutlawComponents(!lobby.Rules.Outlawing);
                return null;
            case TimeRadioKey:
                lobby?.SetVictory(DogfightLobby.Toggled(lobby.Options.Victory, DogfightVictory.Time));
                return null;
            case ScoreRadioKey:
                lobby?.SetVictory(DogfightLobby.Toggled(lobby.Options.Victory, DogfightVictory.Score));
                return null;
            case TeamsKey:
                lobby?.SetRestrictTeams(!lobby.Options.RestrictTeams);
                return null;
            case FlagHomeKey:
                lobby?.SetFlagHomeToCapture(!lobby.Options.FlagHomeToCapture);
                return null;
            case DecalsKey:
                lobby?.SetAllowCustomDecals(!lobby.Rules.AllowDecals);
                return null;
            case PaintKey:
                lobby?.SetAllowCustomPaint(!lobby.Rules.AllowPaint);
                return null;
            case TeamKey:
                PressTeam(lobby);
                return null;
            case LimitedLivesKey:
                lobby?.SetLimitedLives(!lobby.Options.LimitedLives);
                return null;
            case AutoRespawnKey:
                lobby?.SetAutoRespawn(!lobby.Options.AutoRespawn);
                return null;
            case ReadyKey:
                // Remake-only: a machine flying further seats walks them through the per-seat
                // aircraft screen first, and the last confirm is the Ready (ReadySeats).
                if (lobby is { Ready: false, SeatsFlown: > 1 })
                {
                    _walkSeats();
                    return null;
                }

                if (lobby != null && !lobby.SetReady(!lobby.Ready))
                {
                    Refused(lobby);
                }

                return null;
            case ChatKey:
            case SendKey:
                if (lobby != null && lobby.Say(_chat))
                {
                    _chat = string.Empty;
                }

                return null;
            case LaunchKey:
                if (lobby is { CanLaunch: true } && lobby.LaunchRefusal is var refusal and not TeamLaunchRefusal.None)
                {
                    RefuseLaunch(refusal);
                    return null;
                }

                return _net() is { } net && lobby is { CanLaunch: true } ? Exit(net, lobby) : null;
            case LeaveKey:
                Leave();
                return null;
            case CopyKey:
                _net()?.Reach.CopyForGuests();
                return null;
            case BootKey:
                // The script re-presses the picked row after the boot, which lets the pick go.
                if (PickedPeer >= 0)
                {
                    _net()?.Boot(_picked);
                }

                _picked = -1;
                return null;
        }

        if (row.Kind == OriginalRowKind.Dropdown && DropdownFor(row.Key) is { } list)
        {
            _open = row.Key;
            _listTop = 0;
            _host.FocusedRow = Math.Max(0, list.Current);
        }

        return null;
    }

    /// <summary>Back closes an open list, then the outlaw list as its Cancel does, and otherwise
    /// leaves the game as Leave Game does.</summary>
    public bool Back()
    {
        if (_teamBox.IsOpen)
        {
            _teamBox.Close();
            _host.FocusKey(TeamKey);
            return true;
        }

        if (CloseDropdown())
        {
            return true;
        }

        if (_outlaw.IsOpen)
        {
            _outlaw.Activate(Lobby, OriginalOutlawList.CancelKey);
            _host.FocusKey(SelectKey);
            return true;
        }

        Leave();
        return true;
    }

    /// <summary>The lobby as drawn: the background, the tab page, the players, the chat and the
    /// plaques. An open list stands over all of it.</summary>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);

        // The widgets are rebuilt closed, so the page under an open list is drawn as it stands.
        var widgets = new List<OriginalRow>();
        Widgets(widgets);
        bool boxed = _teamBox.IsOpen;
        string focused = boxed ? string.Empty : _open ?? (focus >= 0 && focus < rows.Count && !_host.DialogOpen ? rows[focus].Key : string.Empty);
        int pressedAt = _host.DialogOpen || _open != null || boxed ? -1 : _host.PressedRow;
        string pressed = pressedAt >= 0 && pressedAt < rows.Count ? rows[pressedAt].Key : string.Empty;

        ComposeBackdrop(layers, Tab, Outlawing is { } ? OriginalOutlawList.Pane : null);
        ComposePlayers(layers);
        ComposeChat(layers);
        foreach (var row in widgets)
        {
            if (Outlawing is { } lobby && OriginalOutlawList.Owns(row.Key))
            {
                _outlaw.ComposeWidget(lobby, row, row.Key == focused, row.Key == pressed, layers);
                continue;
            }

            ComposeWidget(row, row.Key == focused, row.Key == pressed, Ticked(row.Key), layers);
        }

        if (Outlawing != null)
        {
            _outlaw.ComposePage(layers);
        }
        else
        {
            ComposePage(layers);
        }
        if (_open is { } key)
        {
            ComposeOpenList(rows, focus, DropdownFor(key) is { } open ? open.Current : -1, key, layers);
        }

        if (boxed)
        {
            _teamBox.Compose(rows, _host.DialogOpen ? -1 : focus, layers);
        }

        if (_host.SeatPanel(false) is { } strip)
        {
            layers.Overlays.Add(strip);
        }
    }

    /// <summary>One menu frame's upkeep while the lobby shows, after the door was stepped. It moves
    /// the LAUNCH! blink, and it notices a changed list, option or chat line. Returns whether the
    /// picture changed.</summary>
    public bool Tick(double dt)
    {
        if (_host.Screen != OriginalScreen.Lobby)
        {
            return false;
        }

        if (_typing != null && _host.FocusedKey != _typing)
        {
            _typing = null;
        }

        _clock += dt;
        int blink = (int)(_clock * 4.0) % 2;
        bool changed = blink != _blink && Lobby is { CanLaunch: true } && Tab == LobbyTab.Mission;
        _blink = blink;
        int heard = Hash(Lobby);
        changed |= heard != _heard;
        _heard = heard;
        return changed;
    }

    /// <summary>The per-seat aircraft screen's end over this lobby. Each further seat takes the
    /// aircraft under its cursor in <paramref name="roster"/> and the fit it confirmed. A saved custom
    /// plane goes as its wire build, on its saved fit when the seat confirmed none. Then this machine
    /// marks Ready, or the original's refusal says why not.</summary>
    public void ReadySeats(IReadOnlyList<PlayerSeat> seats, IReadOnlyList<MenuAircraft> roster)
    {
        ArgumentNullException.ThrowIfNull(seats);
        ArgumentNullException.ThrowIfNull(roster);
        if (Lobby is not { } lobby)
        {
            return;
        }

        for (int local = 1; local < seats.Count && local < lobby.SeatsFlown; local++)
        {
            var seat = seats[local];
            var row = seat.Cursor >= 0 && seat.Cursor < roster.Count ? roster[seat.Cursor] : null;
            var fit = CampaignLoadout.FitOf(seat.Fit.IsStock ? null : seat.Fit, _stock());
            if (row?.Custom is { } def && CSVM.Flight.Hangar.CustomPlaneWire.Build(def, lobby.Mods) is { } build)
            {
                lobby.PickCustom(build, seat.Fit.IsStock ? SavedFit(def) : fit, local);
                continue;
            }

            int airframe = row != null && lobby.Mods.RowOf(row.Node) is >= 0 and var id ? id : DogfightLobby.DefaultAirframe;
            lobby.PickSeat(local, airframe, fit);
        }

        if (!lobby.SetReady(true))
        {
            Refused(lobby);
        }
    }

    /// <summary>A Dogfight guest's launch once its host has launched, taken after the door was
    /// stepped, or null.</summary>
    public MenuExit? GuestLaunch() =>
        _net() is { DogfightLaunchDue: true } net && net.Dogfight is { } lobby ? Exit(net, lobby) : null;

    /// <summary>What a player row's plane column reads: the custom plane's name, else the airframe
    /// row's in <paramref name="mods"/>, Random on a bot's Random plane. A person's row whose pick the
    /// host has not heard reads nothing.</summary>
    internal static string PlaneText(DogfightLobbySeat seat, NetModSet mods) =>
        PlaneText(seat.Plane is { Length: > 0 } custom ? custom : ModName(mods, seat.Airframe), seat.Airframe, seat.IsBot);

    /// <summary>A plane column's words from a custom plane's name (empty for none), a stock airframe
    /// and whether the row is a bot's. The local lobby's rows read the same.</summary>
    internal static string PlaneText(string custom, int airframe, bool bot) =>
        custom is { Length: > 0 } ? custom
        : airframe >= 0 && airframe < ShortNames.Length ? ShortNames[airframe]
        : bot ? MultiplayerBoardText.RandomPlaneWord : string.Empty;

    /// <summary>A plane mod row's name in <paramref name="mods"/>, as this machine registered it, else
    /// its id; empty for a stock row.</summary>
    internal static string ModName(NetModSet mods, int row) =>
        row >= DogfightLobby.AirframeCount && mods.NodeOf(row) is { Length: > 0 } id
            ? CSVM.Mech3.AirframeRegistry.Shared.Find(id)?.DisplayName ?? id
            : string.Empty;

    /// <summary>Whether a mission rule's radio or checkbox stands ticked under
    /// <paramref name="options"/>. The local lobby asks it of its own options.</summary>
    internal static bool Ticked(string key, DogfightOptionsMessage options) => key switch
    {
        TimeRadioKey => DogfightLobby.Arms(options.Victory, DogfightVictory.Time),
        ScoreRadioKey => DogfightLobby.Arms(options.Victory, DogfightVictory.Score),
        TeamsKey => options.RestrictTeams,
        FlagHomeKey => options.FlagHomeToCapture,
        LimitedLivesKey => options.LimitedLives,
        AutoRespawnKey => options.AutoRespawn,
        _ => false,
    };

    /// <summary>The four tabs, each live where <paramref name="live"/> says.</summary>
    internal static void TabRows(List<OriginalRow> rows, Func<int, bool> live)
    {
        for (int i = 0; i < TabKeys.Length; i++)
        {
            rows.Add(new OriginalRow(TabKeys[i], string.Empty, OriginalRowKind.TextButton, TabX[i], 24f, TabWidth[i], 25f,
                live(i), 1, null));
        }
    }

    /// <summary>Mission Options' Environment and Type boxes reading <paramref name="environment"/>
    /// and <paramref name="type"/>.</summary>
    internal static void MapRows(List<OriginalRow> rows, string environment, string type, bool live, bool typeLive)
    {
        rows.Add(Drop(EnvironmentKey, environment, PageX + 25f, PageY + 63f, 175f, 22f, live));
        rows.Add(Drop(TypeKey, type, PageX + 25f, PageY + 108f, 175f, 22f, typeLive));
    }

    /// <summary>The victory radios and their boxes. The Time box is live with <paramref name="live"/>
    /// while armed, every other row with <paramref name="rules"/>, the Score box while armed.</summary>
    internal static void VictoryRows(List<OriginalRow> rows, DogfightOptionsMessage options, string time, string score, bool live, bool rules)
    {
        rows.Add(Check(TimeRadioKey, RadioArt, PageX + 241f, PageY + 70f, 120f, 12f, rules));
        rows.Add(Box(TimeKey, time, PageX + 370f, PageY + 68f, 73f, 18f, live && DogfightLobby.Arms(options.Victory, DogfightVictory.Time)));
        rows.Add(Check(ScoreRadioKey, RadioArt, PageX + 241f, PageY + 92f, 120f, 12f, rules));
        rows.Add(Box(ScoreKey, score, PageX + 370f, PageY + 92f, 73f, 18f, rules && DogfightLobby.Arms(options.Victory, DogfightVictory.Score)));
    }

    /// <summary>Limited Lives, its box (live while ticked) and Auto Respawn.</summary>
    internal static void LivesRows(List<OriginalRow> rows, DogfightOptionsMessage options, string lives, bool rules)
    {
        rows.Add(Check(LimitedLivesKey, CheckArt, PageX + 241f, PageY + 192f, 110f, 11f, rules));
        rows.Add(Box(LivesKey, lives, PageX + 360f, PageY + 193f, 25f, 22f, rules && options.LimitedLives));
        rows.Add(Check(AutoRespawnKey, CheckArt, PageX + 241f, PageY + 207f, 110f, 11f, rules));
    }

    /// <summary>Select Plane's box reading <paramref name="label"/>.</summary>
    internal static OriginalRow PlaneRow(string label, bool enabled) => Drop(PlaneKey, label, PageX + 11f, PageY + 80f, 195f, 36f, enabled);

    /// <summary>An open dropdown's list hung under its closed box. The Select Plane box is taller
    /// than its items, so its list starts under the box at the items' own height.</summary>
    internal static OpenDropList DropOver(string key, IReadOnlyList<string> items, OriginalRow box, Func<int, bool>? allowed)
    {
        float item = Math.Min(box.Height, 22f);
        return OriginalDropLists.Over(key, null, items, (box.X, box.Y + box.Height - item, box.Width, item), allowed);
    }

    /// <summary>A box's text after one frame's typing: printable characters into the callsign box,
    /// digits into a number box, each up to its width, then Backspace.</summary>
    internal static string Typed(string draft, MenuCommands commands, string key)
    {
        ArgumentNullException.ThrowIfNull(commands);
        bool named = key == BotNameKey;
        foreach (char c in commands.Typed)
        {
            bool takes = named ? c is >= ' ' and < (char)127 : char.IsAsciiDigit(c);
            if (takes && draft.Length < BoxWidth(key))
            {
                draft += c;
            }
        }

        return commands.Erase && draft.Length > 0 ? draft[..^1] : draft;
    }

    /// <summary>The lobby's background and a tab's page, or <paramref name="page"/> in its place.
    /// </summary>
    internal static void ComposeBackdrop(BoardLayers layers, LobbyTab tab, BoardPicture? page = null)
    {
        layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, Background), 0f, 0f));
        // The page is backdrop so the boxes' fills land over it and under their words.
        layers.Backdrop.Add(page ?? new BoardPicture(new BoardArt(BoardArtLibrary.Ui, TabPages[(int)tab]), PageX, PageY));
    }

    /// <summary>Typed characters and Backspace into the focused box. The chat box takes printable
    /// characters up to its width. The number boxes take digits, and a value inside the box's range
    /// is set as it is typed.</summary>
    internal bool TypeText(MenuCommands commands, List<string>? cues = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (_teamBox.IsOpen)
        {
            return CapturingText && _teamBox.TypeText(commands, cues ?? new List<string>());
        }

        if (!CapturingText || Lobby is not { } lobby || (commands.Typed.Length == 0 && !commands.Erase))
        {
            return false;
        }

        string key = _host.FocusedKey;
        if (key == ChatKey)
        {
            string before = _chat;
            foreach (char c in commands.Typed)
            {
                if (c is >= ' ' and < (char)127 && _chat.Length < LobbyChatMessage.MaxChars)
                {
                    _chat += c;
                }
            }

            if (commands.Erase && _chat.Length > 0)
            {
                _chat = _chat[..^1];
            }

            return _chat != before;
        }

        // The callsign box keeps what is typed as a draft. Emptied on the way to a new name, it
        // leaves the bot its old one. Each name the lobby takes is set as it is typed.
        bool named = key == BotNameKey;
        string draft = Typed(_typing == key ? _draft : BoxText(key, lobby), commands, key);
        _typing = key;
        _draft = draft;
        if (named)
        {
            lobby.SetBotCallsign(PickedBot, draft);
            return true;
        }

        if (int.TryParse(draft, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
        {
            _ = key switch
            {
                TimeKey => lobby.SetTimeMinutes(value),
                ScoreKey => lobby.SetScore(value),
                MinTeamsKey => lobby.SetMinTeams(value),
                MaxTeamsKey => lobby.SetMaxTeams(value),
                FillCountKey => SetFill(value),
                _ => lobby.SetLives(value),
            };
        }

        return true;
    }

    /// <summary>The shipped pilot names a new bot row draws its callsign from, read once from the
    /// host's message table. A missing table leaves every bot "Bot n".</summary>
    internal IReadOnlyList<string> BotNames() =>
        _botNames ??= BotSeats.CallsignPool(_host.Data.Messages);

    /// <summary>LAUNCH!'s plaque under Mission Options' left column, keyed <paramref name="key"/>.
    /// </summary>
    internal OriginalRow LaunchRow(string key, bool enabled) => _text.Strip(key, LargeArt, PageX + 47f, PageY + 284f, enabled, 1, 131f, 37f);

    /// <summary>Leave Game's plaque in the screen's bottom right, keyed <paramref name="key"/>.</summary>
    internal OriginalRow LeaveRow(string key) => _text.Strip(key, LargeArt, 655f, 548f, true, 1, 131f, 37f);

    /// <summary>A Mission Type box's word for a type the box lists.</summary>
    internal string TypeWord(int type) => type switch
    {
        >= 0 and < 3 => _text.Word(10555 + type, TypeNames[type]),
        (int)DogfightMissionType.StuntRace => DogfightLobby.StuntRaceName,
        _ => string.Empty,
    };

    /// <summary>A chapter's name in this page's string table, the word Free Flight's map box shows
    /// too.</summary>
    internal string ChapterWord(string code) => MenuChapters.Name(code, _text.Strings);

    /// <summary>One line pinned at the chat pane's top in the pinned rows' ink.</summary>
    internal BoardLine PinnedLine(string text) => _text.Line(10575, string.Empty, ChatX + 4f, ChatY, ChatWidth - 8f, Pinned, text: text);

    /// <summary>The list's title, langui 10046's words unless <paramref name="title"/> names one, and
    /// its header. The header counts the people against <paramref name="cap"/> in langui 10048's
    /// words, and the bots after them, since the cap counts only people.</summary>
    internal void ComposeListHead(BoardLayers layers, string? title, int people, int bots, int cap)
    {
        string count = _text.Strings.Format(10048, people, cap);
        string header = count.Length > 0 ? count : $"Players ({people} of {cap})";
        header = bots switch
        {
            0 => header,
            1 => Lines.Format("lobby.players_bots_one", header),
            _ => Lines.Format("lobby.players_bots_many", header, bots),
        };

        layers.Lines.Add(_text.Line(10046, "MULTIPLAYER LOBBY", 60f, 22f, 0f, Black, text: title));
        layers.Lines.Add(_text.Line(10048, string.Empty, 34f, 54f, 0f, Black, text: header));
        layers.Lines.Add(_text.Line(10052, "Ready", 256f, 54f, 0f, Black));
    }

    /// <summary>One pilot's row at list slot <paramref name="slot"/>. Its name is indented under a
    /// team and red where <paramref name="own"/>, then its plane, then its Ready mark or a bot's tag.
    /// </summary>
    internal void ComposePlayerRow(BoardLayers layers, int slot, string name, string plane, bool own, float indent, bool bot, bool ready)
    {
        var face = _text.Regular(10575);
        float size = face?.Pixels ?? MultiplayerBoardText.TextFallback;
        float y = ListY + (slot * ListPitch);
        float textY = y + ((ListPitch - size) / 2f);
        var colour = own ? OwnName : Black;

        // A plain line wider than its box would wrap onto the row below. A marquee line stays on
        // its row, clipped to the box, and scrolls through its whole text.
        layers.Lines.Add(new BoardLine(name, ListX + 2f + indent, textY, PlaneX - ListX - 6f - indent, size,
            BoardInk.Row, -1, Face: face, Colour: colour)
        { Marquee = true });
        if (plane.Length > 0)
        {
            layers.Lines.Add(new BoardLine(plane, PlaneX, textY, PlaneWidth, size, BoardInk.Row, -1, Face: face, Colour: colour)
            {
                Marquee = true,
            });
        }

        // A bot gives no consent to stand Ready, so its column carries the bot tag in place of
        // a mark that would always read ticked.
        if (bot)
        {
            layers.Lines.Add(_text.Line(10052, BotTag, ListX + NameWidth - 14f, textY, 40f, BotInk,
                BoardJustify.Center, text: BotTag));
            return;
        }

        layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, MarkArt, 4), ListX + NameWidth, y + 6f, ready ? 3 : 1));
    }

    /// <summary>Mission Options' words beside its rules: the description under the Type box for
    /// <paramref name="type"/>, none for null, and the Victory Conditions and Lives headings.</summary>
    internal void ComposeMissionHead(BoardLayers layers, int? type)
    {
        if (type == (int)DogfightMissionType.StuntRace)
        {
            // The remake-only line, in the face the string table's three are drawn in.
            layers.Lines.Add(_text.Line(10123, string.Empty, PageX + 25f, DescriptionY, 200f, Black, text: StuntRaceDescription)
                with
            { Leading = DescriptionPitch, Height = BotsY - DescriptionY - 4f });
        }
        else if (type is { } shown)
        {
            int at = Math.Clamp(shown, 0, TypeDescriptions.Length - 1);
            layers.Lines.Add(_text.Line(TypeDescriptions[at], string.Empty, PageX + 25f, DescriptionY, 200f, Black)
                with
            { Leading = DescriptionPitch, Height = BotsY - DescriptionY - 4f });
        }

        layers.Lines.Add(_text.Line(10098, "Victory Conditions", PageX + 241f, PageY + 46f, 0f, Black));
        layers.Lines.Add(_text.Line(10100, "Lives", PageX + 241f, PageY + 170f, 0f, Black));
    }

    /// <summary>Select Plane's title and the picked airframe's column beside its box, on
    /// <paramref name="def"/>'s guns and pylons.</summary>
    internal void ComposePlane(int airframe, LoadoutDef? def, BoardLayers layers)
    {
        layers.Lines.Add(_text.Line(10114, "Select Plane", PageX + 11f, PageY + 43f, 0f, Black));
        ComposeAirframe(airframe, def, 10566, layers);
    }

    /// <summary>An open list over the finished page: its items on the box's own fill, item
    /// <paramref name="picked"/> marked.</summary>
    internal void ComposeOpenList(IReadOnlyList<OriginalRow> rows, int focus, int picked, string key, BoardLayers layers)
    {
        var face = _text.Regular(DropFace(key));
        layers.Overlays.Add(OriginalDropLists.ComposeOpen(rows, focus, picked, face, MultiplayerBoardText.TextFallback,
            item => item.Enabled ? Black : TabDisabled));
    }

    /// <summary>One widget in its state, and the words the script writes beside it. A radio or a
    /// checkbox draws <paramref name="ticked"/>, so the local lobby draws its own rules here too.
    /// </summary>
    internal void ComposeWidget(OriginalRow row, bool focused, bool pressed, bool ticked, BoardLayers layers)
    {
        if (row.Key == CopyKey)
        {
            ComposeCopy(row, focused, pressed, layers);
            return;
        }

        // A player row's name is the list's own line, so the row draws only its pick and focus.
        if (OriginalWidgets.Indexed(row.Key, PlayerKeyPrefix) is { } listed)
        {
            if (Lobby is { } lobby && ((lobby.PeerAt(listed) is var peer and >= 0 && peer == _picked)
                || (lobby.BotAt(listed) is var bot and >= 0 && bot == PickedBot)))
            {
                layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, PickedRow.R, PickedRow.G, PickedRow.B));
            }

            if (focused)
            {
                layers.Fills.Add(_host.FocusMark(row));
            }

            return;
        }

        if (OriginalWidgets.Indexed(row.Key, TeamRowKeyPrefix) is { } team)
        {
            if (team != 0 && team == PickedTeam)
            {
                layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, PickedRow.R, PickedRow.G, PickedRow.B));
            }

            if (focused)
            {
                layers.Fills.Add(_host.FocusMark(row));
            }

            return;
        }

        switch (row.Kind)
        {
            case OriginalRowKind.TextButton:
                int tab = Array.IndexOf(TabKeys, row.Key);
                layers.Lines.Add(_text.Line(TabIds[tab], TabNames[tab], row.X, row.Y + 6f, row.Width, row.Enabled ? Black : TabDisabled,
                    BoardJustify.Center));
                break;
            case OriginalRowKind.Dropdown:
                ComposeDropdown(row, focused, layers);
                break;
            case OriginalRowKind.TextField:
                ComposeBox(row, focused, layers);
                break;
            case OriginalRowKind.Radio:
                ComposeCheck(row, ticked, focused, pressed, layers);
                break;
            default:
                ComposePlaque(row, focused, pressed, layers);
                break;
        }
    }

    /// <summary>A stock airframe's column on Select Plane: its name, its icon, its four ratings and its
    /// guns. The pilot's own page captions it in the script's typewriter face, a bot's page in BotFace.</summary>
    internal void ComposeAirframe(int airframe, LoadoutDef? def, int captionFace, BoardLayers layers)
    {
        string plane = _text.Word(10566, "Plane:") + " " + _text.Word(10565, "Stock");
        layers.Lines.Add(_text.Line(10566, "Plane:", PageX + 225f, PageY + 75f, 0f, Black, text: plane, faceId: captionFace));
        layers.Lines.Add(_text.Line(3000 + airframe, ShortNames[airframe], PageX + 225f, PageY + 90f, 220f, Black, faceId: captionFace));
        layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, IconArt, IconFrames), PageX + 251f, PageY + 102f, airframe));
        var fit = PlaneFit.For(airframe, null, def);
        var ratings = PlaneRatings.For(fit);
        var labels = MultiplayerBoardText.RatingLabels;
        for (int i = 0; i < labels.Count; i++)
        {
            int at = Math.Clamp(ratings[i], 0, RatingWords.Length - 1);
            string text = $"{labels[i]}  {_text.Word(501 + at, RatingWords[at])}";
            layers.Lines.Add(_text.Line(1008, string.Empty, PageX + 225f, PageY + 170f + (15f * i), 0f, Black, text: text));
        }

        float y = PageY + 230f;
        foreach (int calibre in Calibres)
        {
            if (fit.Barrels.TryGetValue(calibre, out int barrels))
            {
                int idx = Math.Clamp((calibre - 30) / 10, 0, 4);
                string text = $"({barrels}) {_text.Word(3320 + idx, $".{calibre}-cal.")}";
                layers.Lines.Add(_text.Line(1008, string.Empty, PageX + 225f, y, 0f, Black, text: text));
                y += 15f;
            }
        }

        if (fit.Hardpoints > 0)
        {
            layers.Lines.Add(_text.Line(1008, "Hardpoints", PageX + 225f, y, 0f, Black,
                text: $"({fit.Hardpoints}) {_text.Word(1008, "Hardpoints")}"));
        }
    }

    private static OriginalRow Check(string key, string art, float x, float y, float hitWidth, float size, bool enabled) =>
        new(key, string.Empty, OriginalRowKind.Radio, x, y, hitWidth, size, enabled, 1, new BoardArt(BoardArtLibrary.Ui, art, 8));

    private static OriginalRow Drop(string key, string label, float x, float y, float width, float height, bool enabled) =>
        new(key, label, OriginalRowKind.Dropdown, x, y, width, height, enabled, 1, null);

    private static OriginalRow Box(string key, string label, float x, float y, float width, float height, bool enabled, int column = 1) =>
        new(key, label, OriginalRowKind.TextField, x, y, width, height, enabled, column, null);

    private static bool IsBox(string key) =>
        key is ChatKey or TimeKey or ScoreKey or LivesKey or MinTeamsKey or MaxTeamsKey or FillCountKey or BotNameKey;

    private static bool HasTeam(DogfightLobby lobby, byte team)
    {
        foreach (var named in lobby.Teams)
        {
            if (named.Number == team && team != 0)
            {
                return true;
            }
        }

        return false;
    }

    // No langui row words a bot on no team, so that word is remake-only.
    private static string TeamWord(DogfightLobby lobby, byte team)
    {
        foreach (var named in lobby.Teams)
        {
            if (named.Number == team && team != 0)
            {
                return named.Name;
            }
        }

        return Lines.Text("lobby.no_team");
    }

    // A team count box's arrow, the script's BG and CG beside the box: 16 by 11, four frames.
    private static OriginalRow Arrow(string key, string art, float x, float y, bool enabled) =>
        new(key, string.Empty, OriginalRowKind.Button, x, y, 16f, 11f, enabled, 1, new BoardArt(BoardArtLibrary.Ui, art, 4));

    // A dropdown's face: the Mission Options boxes' and the bot editor's, else the pickers'.
    private static int DropFace(string key) =>
        key is EnvironmentKey or TypeKey or CourseKey or BotPlaneKey or BotSkillKey or BotTeamKey ? BotFace : 10144;

    // The lines Game Scores lists: a landed race's standings, else the match's.
    private static int ScoreCount(DogfightLobby lobby) => lobby.RaceScores.Count > 0 ? lobby.RaceScores.Count : lobby.Scores.Count;

    // The pick by title, the Danger Zones for none; a guest that refused its host's course says why.
    private static string CourseText(DogfightLobby lobby) =>
        lobby.Course?.DisplayName ?? (lobby.CourseRefusal is { Length: > 0 } why ? why : InstantActionFeature.DangerZonesLabel);

    // The player list as drawn: each team's row followed by its members, then every player on no
    // team. The ready script's rows of kind 1 and kind 0 stand so. Player is the index into Players,
    // -1 for a team row.
    private static List<ListEntry> ListEntries(DogfightLobby lobby)
    {
        var players = lobby.Players;
        var entries = new List<ListEntry>(players.Count + lobby.Teams.Count);
        var listed = new bool[players.Count];
        foreach (var team in lobby.Teams)
        {
            int members = 0;
            foreach (var player in players)
            {
                members += player.Team == team.Number ? 1 : 0;
            }

            entries.Add(new ListEntry(team.Number, -1, TeamRowText(team.Name, members)));
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].Team == team.Number)
                {
                    listed[i] = true;
                    entries.Add(new ListEntry(team.Number, i, players[i].Name));
                }
            }
        }

        for (int i = 0; i < players.Count; i++)
        {
            if (!listed[i])
            {
                entries.Add(new ListEntry(0, i, players[i].Name));
            }
        }

        return entries;
    }

    // The row the host's list names a peer on, or -1 while it names it on none.
    private static int RowOf(DogfightLobby lobby, int peer)
    {
        if (peer < 0)
        {
            return -1;
        }

        for (int row = 1; row < lobby.Players.Count; row++)
        {
            if (lobby.PeerAt(row) == peer)
            {
                return row;
            }
        }

        return -1;
    }

    private static int BoxWidth(string key) => key switch
    {
        ScoreKey => 3,
        BotNameKey => BotSeats.CallsignLimit,
        _ => 2,
    };

    private static int Hash(DogfightLobby? lobby)
    {
        if (lobby == null)
        {
            return 0;
        }

        var hash = default(HashCode);
        hash.Add(lobby.Options);
        hash.Add(lobby.Rules);
        hash.Add(lobby.HasOptions);
        hash.Add(lobby.Ready);
        hash.Add(lobby.You);
        hash.Add(lobby.Chat.Count);
        hash.Add(lobby.Scores.Count);
        hash.Add(lobby.RaceScores.Count);
        hash.Add(lobby.LobbyCourse?.Hash);
        foreach (var player in lobby.Players)
        {
            hash.Add(player);
        }

        foreach (var team in lobby.Teams)
        {
            hash.Add(team);
        }

        return hash.ToHashCode() | 1;
    }

    private static int StateFrame(OriginalRow row, bool focused, bool pressed) =>
        !row.Enabled ? 0 : pressed ? 3 : focused ? 2 : 1;

    private static GunSpec? GunFor(LoadoutDef? def, int slot)
    {
        if (def == null)
        {
            return null;
        }

        foreach (var gun in def.Guns)
        {
            if (gun.Slot == slot && !gun.Turret)
            {
                return gun;
            }
        }

        return null;
    }

    private static CoopFit Refit(CoopFit fit, int slot, int ammo, int cell, int ordnance)
    {
        var ammoPicks = new int[CoopFit.GunSlots];
        for (int i = 0; i < ammoPicks.Length; i++)
        {
            ammoPicks[i] = i == slot ? ammo : fit.AmmoAt(i);
        }

        var cells = new int[CoopFit.Cells];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = i == cell ? ordnance : fit.OrdnanceAt(i);
        }

        return CoopFit.Of(ammoPicks, cells);
    }

    private static string Item(DropdownList list) =>
        list.Current >= 0 && list.Current < list.Items.Count ? list.Items[list.Current] : string.Empty;

    // The fit a saved plane flies when picked: its stored loadout, else the stock fit.
    private static CoopFit SavedFit(CustomPlaneDef def) => def.HasLoadout ? CoopFit.Of(def.Ammo, def.Ordnance) : default;

    // What the team button does for this pilot, the ready script's 1200 to 1202. It is Leave Team on
    // a team, Join Team with a team row picked, else Create Team.
    private TeamButtonAction TeamButton(DogfightLobby lobby) =>
        lobby.OwnTeam != 0 ? TeamButtonAction.Leave : PickedTeam != 0 ? TeamButtonAction.Join : TeamButtonAction.Create;

    private void PressTeam(DogfightLobby? lobby)
    {
        if (lobby == null || lobby.Ready)
        {
            return;
        }

        switch (TeamButton(lobby))
        {
            case TeamButtonAction.Leave:
                lobby.LeaveTeam();
                break;
            case TeamButtonAction.Join:
                lobby.JoinTeam(PickedTeam);
                _pickedTeam = 0;
                break;
            default:
                ShowTeamBox();
                break;
        }
    }

    // The team refusals raise the original's OK messagebox, as the mission script's LAUNCH! does.
    private void RefuseLaunch(TeamLaunchRefusal refusal)
    {
        int id = refusal switch
        {
            TeamLaunchRefusal.TooManyTeams => 10518,
            TeamLaunchRefusal.TooFewTeams => 10519,
            TeamLaunchRefusal.NotEnoughPlayers => 10520,
            _ => 0,
        };

        string fallback = DogfightLobby.RefusalText(refusal);
        string text = id != 0 ? _text.Word(id, fallback) : fallback;
        _host.RaiseDialog(text, DialogIcon.Warning,
            new OriginalDialogAnswer(OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey, _text.Word(100, "OK"), null));
    }

    // The callsign Player Information set names the pilot, and a door that asked none goes by the
    // pilot's own name.
    private void TakePilotName(NetPlayFeature net)
    {
        if (net.Identity.PlayerName.Length == 0)
        {
            net.Identity.PlayerName = _pilotName() ?? string.Empty;
        }
    }

    private void Enter()
    {
        _picked = -1;
        _pickedBot = -1;
        _pickedTeam = 0;
        _teamBox.Drop();
        _open = null;
        _outlaw.Close();
        _typing = null;
        _chat = string.Empty;
        _chatHeld = false;
        _courses.Clear();
        Tab = LobbyTab.Mission;
        Rockets = false;
        CustomPlanes = false;
        _host.CloseDialog();
        _host.Open(OriginalScreen.Lobby);
    }

    // The original's own refusal at Ready: langui 10517, then 10514, 10515 and 10516 for each
    // reason, on its OK dialog. A refused host's course adds the remake's own line, its reason, and a
    // teamless pilot in a team match adds the Ready box's hint. Overweight is the remake's own rule,
    // worded with the hangar's 1227.
    private void Refused(DogfightLobby lobby)
    {
        string text = _text.Word(10517, "You cannot select Ready yet.");
        if (lobby.RefusesCourse)
        {
            text += " " + Lines.Format("lobby.course_refused", lobby.CourseRefusal);
        }

        if (lobby.NeedsTeam)
        {
            text += " " + Lines.Text("lobby.team_first_sentence");
        }

        foreach (var refusal in lobby.ReadyRefusals)
        {
            text += " " + refusal switch
            {
                PlaneRefusal.Ammo => _text.Word(10515, "You have not selected the necessary ammunition for your guns."),
                PlaneRefusal.Rockets => _text.Word(10516, "You have not selected the necessary rockets for your plane's hardpoints."),
                PlaneRefusal.Overweight => _text.Word(10514, "You have not selected a valid plane.") + " " + _text.Word(1227, "OVERWEIGHT"),
                _ => _text.Word(10514, "You have not selected a valid plane."),
            };
        }

        _host.RaiseDialog(text, DialogIcon.Warning,
            new OriginalDialogAnswer(OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey, _text.Word(100, "OK"), null));
    }

    private void Leave()
    {
        _picked = -1;
        _pickedBot = -1;
        _pickedTeam = 0;
        _teamBox.Drop();
        _open = null;
        _outlaw.Close();
        _typing = null;
        _chat = string.Empty;
        _net()?.Close();
        _host.CloseDialog();
        _host.Open(OriginalScreen.Connection);
    }

    // Every seat this machine flies on the plane and fit it picked, on the chapter, rules and course
    // the host names. The wire rides out with it. ⚠ A custom plane flies as its wire build reads
    // back, the copy every other machine builds, never the stored def.
    private LaunchExit Exit(NetPlayFeature net, DogfightLobby lobby)
    {
        var options = lobby.Options;
        var seats = new List<MenuSeatChoice>
        {
            new(lobby.Mods.NodeOf(lobby.Airframe), _pads(0), CampaignLoadout.For(lobby.LaunchFit, _stock()),
                CSVM.Flight.Hangar.CustomPlaneWire.Def(lobby.Build?.Copy(paint: lobby.Rules.AllowPaint), lobby.Mods)),
        };
        for (int local = 1; local < lobby.SeatsFlown; local++)
        {
            var (airframe, fit, build) = lobby.SeatPick(local);
            seats.Add(new MenuSeatChoice(lobby.Mods.NodeOf(airframe), _pads(local), CampaignLoadout.For(lobby.Rules.Enforce(fit), _stock()),
                CSVM.Flight.Hangar.CustomPlaneWire.Def(build?.Copy(paint: lobby.Rules.AllowPaint), lobby.Mods)));
        }

        return new LaunchExit(
            DogfightLobby.ChapterOf(options.Environment), seats, DogfightLobby.LaunchMode(options),
            Match: DogfightLobby.RulesOf(options), Net: net.BuildLaunch(), Course: lobby.LaunchCourse);
    }

    // The COPY control over the first pinned Network row, where the code or the address with the
    // copy mark stands. Null while the host shows nothing to copy, while the master server is still
    // answering (the row names neither yet), and on a guest.
    private OriginalRow? CopyRow()
    {
        if (_net() is not { } net || net.Internet.AwaitingCode || CoopDoorText.CopyTarget(net).Length == 0)
        {
            return null;
        }

        return new OriginalRow(CopyKey, CoopDoorText.CopyButton, OriginalRowKind.TextButton, ChatX + ChatNameColumn,
            BoardLine.CapsBoxTop(ChatY, ChatSize, ChatPitch), ChatTextWidth, ChatPitch, true, 0, null);
    }

    // Every widget of the showing tab and its frame, in row order. The tabs and the page come
    // first, then the player list's plaques, the chat line and Leave Game. The outlaw list stands
    // in the page's place with the tabs greyed, as the Select... press's mail(1) to each does.
    private void Widgets(List<OriginalRow> rows)
    {
        var lobby = Lobby;
        TabRows(rows, i => lobby != null && !_outlaw.IsOpen && (i != (int)LobbyTab.Scores || lobby.HasScores));
        if (lobby != null && _outlaw.IsOpen)
        {
            _outlaw.Widgets(lobby, rows);
        }
        else if (lobby != null)
        {
            switch (Tab)
            {
                case LobbyTab.Mission:
                    MissionRows(lobby, rows);
                    break;
                case LobbyTab.Plane when lobby.BotById(PickedBot) is { } bot:
                    BotRows(lobby, bot, rows);
                    break;
                case LobbyTab.Plane:
                    PlaneRows(lobby, rows);
                    break;
                case LobbyTab.Ammo:
                    AmmoRows(lobby, rows);
                    break;
                case LobbyTab.Scores when ScoresBar.Scrolls(ScoreCount(lobby)):
                    int count = ScoreCount(lobby);
                    _scoresTop = ScoresBar.Clamp(_scoresTop, count);
                    rows.Add(ScoresBar.ArrowRow(ScoresUpKey, down: false, count, _scoresTop));
                    rows.Add(ScoresBar.ArrowRow(ScoresDownKey, down: true, count, _scoresTop));
                    break;
            }
        }

        // A team row is picked by anyone, for Join Team. A player row is picked only on the host,
        // for Boot; the host's own rows are never booted (FUN_00413090 refuses it).
        if (lobby != null && !_outlaw.IsOpen)
        {
            var entries = ListEntries(lobby);
            _playersTop = PlayersBar.Clamp(_playersTop, entries.Count);
            for (int slot = 0; _playersTop + slot < entries.Count && slot < VisiblePlayers; slot++)
            {
                var entry = entries[_playersTop + slot];
                string key = entry.Player < 0 ? TeamRowKey(entry.Team) : PlayerKey(entry.Player);
                if (entry.Player < 0 || (lobby.IsHost && entry.Player >= lobby.SeatsFlown))
                {
                    rows.Add(new OriginalRow(key, entry.Text, OriginalRowKind.ListRow, ListX, ListY + (slot * ListPitch),
                        NameWidth + ListPitch, ListPitch, true, 0, null));
                }
            }

            if (PlayersBar.Scrolls(entries.Count))
            {
                rows.Add(PlayersBar.ArrowRow(PlayersUpKey, down: false, entries.Count, _playersTop));
                rows.Add(PlayersBar.ArrowRow(PlayersDownKey, down: true, entries.Count, _playersTop));
            }
        }

        rows.Add(_text.Strip(BootKey, SmallArt, 19f, 325f, PickedPeer >= 0, 0, 74f, 37f));
        rows.Add(_text.Strip(TeamKey, LargeArt, 105f, 325f, lobby is { Ready: false } && !_outlaw.IsOpen, 0, 131f, 37f));
        rows.Add(new OriginalRow(ReadyKey, string.Empty, OriginalRowKind.Radio, 250f, 325f, 58f, 37f,
            lobby is { HasOptions: true, NeedsTeam: false }, 0, new BoardArt(BoardArtLibrary.Ui, ReadyArt, 8)));
        if (CopyRow() is { } copy)
        {
            rows.Add(copy);
        }

        if (lobby != null && ChatWindow(lobby.Chat.Count) is var (chatBar, _, chatTop) && chatBar.Scrolls(lobby.Chat.Count))
        {
            rows.Add(chatBar.ArrowRow(ChatUpKey, down: false, lobby.Chat.Count, chatTop));
            rows.Add(chatBar.ArrowRow(ChatDownKey, down: true, lobby.Chat.Count, chatTop));
        }

        rows.Add(Box(ChatKey, _chat, 88f, 552f, 481f, 18f, lobby != null, 0));
        rows.Add(_text.Strip(SendKey, SmallArt, 577f, 548f, lobby != null, 1, 74f, 37f));
        rows.Add(LeaveRow(LeaveKey));
    }

    private void MissionRows(DogfightLobby lobby, List<OriginalRow> rows)
    {
        var options = lobby.Options;
        bool live = lobby.IsHost && !lobby.Ready;
        MapRows(rows, EnvironmentWord(options.Environment), TypeWord(options.MissionType), live, live);
        // Remake-only, at the Type box's pitch under it, in the race description's place; a guest's reads its host's pick.
        if (CourseShown(lobby))
        {
            rows.Add(Drop(CourseKey, CourseText(lobby), PageX + 25f, PageY + 153f, 175f, 22f, live));
        }

        rows.Add(LaunchRow(LaunchKey, lobby.CanLaunch));
        // A Stunt Race keeps the Time box alone, the race window; every other option greys.
        bool race = DogfightLobby.IsStuntRace(options);
        bool rules = live && !race;
        VictoryRows(rows, options, BoxText(TimeKey, lobby), BoxText(ScoreKey, lobby), live, rules);
        // Capture the Flag and Zeppelin vs Zeppelin fix the team count at two, as their type change's
        // mail(5) and mail(1109) do. The remake-only own-flag-home option stands beside the Teams
        // heading, the column's one clear line, on its baseline, and runs to the page's right edge.
        bool ctf = DogfightLobby.IsCtf(options);
        bool fixedTeams = DogfightLobby.FixesTeams(options);
        rows.Add(Check(TeamsKey, CheckArt, PageX + 241f, PageY + 133f, 180f, 11f, rules && !fixedTeams));
        bool counts = rules && options.RestrictTeams && !fixedTeams;
        if (ctf)
        {
            rows.Add(Check(FlagHomeKey, CheckArt, PageX + 293f, TeamsBaseline - 11f, 165f, 11f, live));
        }

        rows.Add(Box(MinTeamsKey, BoxText(MinTeamsKey, lobby), PageX + 300f, PageY + 150f, 42f, 22f, counts));
        rows.Add(Arrow(TeamArrowPrefix + "MIN+", OriginalScrollBar.UpArt, PageX + 342f, PageY + 150f, counts && options.MinTeams < options.MaxTeams));
        rows.Add(Arrow(TeamArrowPrefix + "MIN-", OriginalScrollBar.DownArt, PageX + 342f, PageY + 161f, counts && options.MinTeams > 0));
        rows.Add(Box(MaxTeamsKey, BoxText(MaxTeamsKey, lobby), PageX + 387f, PageY + 150f, 42f, 22f, counts));
        rows.Add(Arrow(TeamArrowPrefix + "MAX+", OriginalScrollBar.UpArt, PageX + 429f, PageY + 150f, counts && options.MaxTeams < DogfightLobby.MaxTeams));
        rows.Add(Arrow(TeamArrowPrefix + "MAX-", OriginalScrollBar.DownArt, PageX + 429f, PageY + 161f, counts && options.MaxTeams > options.MinTeams));
        LivesRows(rows, options, BoxText(LivesKey, lobby), rules);
        rows.Add(Check(CustomPlanesKey, CheckArt, PageX + 241f, PageY + 247f, 150f, 11f, rules));
        rows.Add(Check(DecalsKey, CheckArt, PageX + 293f, PlanesBaseline - 11f, 165f, 11f, live));
        rows.Add(Check(PaintKey, CheckArt, PageX + 293f, PaintBaseline - 11f, 165f, 11f, live));
        rows.Add(Check(OutlawKey, CheckArt, PageX + 265f, PageY + 262f, 150f, 11f, rules));
        // Live on either end while the tick stands and greyed while it is clear, a Ready host's
        // included. The mission script's refresh 1015 mails 2 or 1 to it on that alone.
        rows.Add(_text.Strip(SelectKey, MediumArt, PageX + 295f, PageY + 277f, lobby.Rules.Outlawing && !race, 1, 96f, 37f));

        // The remake's bot controls, in the left column's free space under the type's description.
        // A guest's draw greyed, as its options do.
        bool bots = lobby.EditsBots;
        rows.Add(_text.Strip(AddBotKey, SmallArt, PageX + 20f, BotsY + 20f, bots && lobby.BotRoom > 0, 1, 74f, 37f));
        rows.Add(_text.Strip(FillKey, SmallArt, PageX + 98f, BotsY + 20f, bots && lobby.FieldSeats < _fillTo, 1, 74f, 37f));
        rows.Add(Box(FillCountKey, BoxText(FillCountKey, lobby), PageX + 176f, BotsY + 27f, 28f, 22f, bots));
        rows.Add(Arrow(FillArrowPrefix + "+", OriginalScrollBar.UpArt, PageX + 204f, BotsY + 27f, bots && _fillTo < NetSeats.MaxPlayers));
        rows.Add(Arrow(FillArrowPrefix + "-", OriginalScrollBar.DownArt, PageX + 204f, BotsY + 38f, bots && _fillTo > 2));
    }

    // Select Plane on a picked bot: its callsign, plane, skill and team in the pilot's own picker's
    // column, then Remove and Accept. The words beside them are ComposeBot's.
    private void BotRows(DogfightLobby lobby, DogfightBot bot, List<OriginalRow> rows)
    {
        bool live = lobby.EditsBots;
        string plane = bot.RandomPlane ? MultiplayerBoardText.RandomPlaneWord : PlaneWord(bot.Airframe);
        rows.Add(Box(BotNameKey, BoxText(BotNameKey, lobby), PageX + 11f, PageY + 88f, 195f, 22f, live));
        rows.Add(Drop(BotPlaneKey, plane, PageX + 11f, PageY + 134f, 195f, 22f, live));
        rows.Add(Drop(BotSkillKey, _text.SkillWord(bot.Skill), PageX + 11f, PageY + 180f, 195f, 22f, live));
        rows.Add(Drop(BotTeamKey, bot.Placed ? TeamWord(lobby, bot.Team) : AutoTeam, PageX + 11f, PageY + 226f, 195f, 22f, live));
        rows.Add(_text.Strip(RemoveBotKey, MediumArt, PageX + 11f, PageY + 262f, live, 1, 96f, 37f));
        rows.Add(_text.Strip(BotDoneKey, MediumArt, PageX + 110f, PageY + 262f, true, 1, 96f, 37f));
    }

    private void PlaneRows(DogfightLobby lobby, List<OriginalRow> rows)
    {
        bool customs = lobby.Rules.AllowCustom;
        CustomPlanes &= customs;
        rows.Add(_text.Strip(DefaultPlanesKey, TabLargeArt, PageX + 194f, PageY + 44f, true, 1, 119f, 23f));
        rows.Add(_text.Strip(CustomTabKey, TabLargeArt, PageX + 316f, PageY + 44f, customs, 1, 119f, 23f));
        string label = lobby.Build is { } build ? build.Name : PlaneWord(lobby.Airframe);
        rows.Add(PlaneRow(label, !CustomPlanes || SavedPlanes().Count > 0));
    }

    // The pilot's custom planes the pickers offer: every saved one the campaign has exported. One on a
    // plane mod is offered only where the session holds the mod.
    private List<CustomPlaneDef> SavedPlanes()
    {
        var planes = new List<CustomPlaneDef>();
        var mods = Lobby?.Mods ?? NetModSet.None;
        foreach (var def in _customs())
        {
            if (!def.AwaitingExport && (def.ModAirframe == null || mods.RowOf(def.ModAirframe) >= 0))
            {
                planes.Add(def);
            }
        }

        return planes;
    }

    private void AmmoRows(DogfightLobby lobby, List<OriginalRow> rows)
    {
        rows.Add(_text.Strip(GunsTabKey, TabSmallArt, PageX + 287f, PageY + 46f, true, 1, 69f, 23f));
        rows.Add(_text.Strip(RocketsTabKey, TabSmallArt, PageX + 363f, PageY + 46f, true, 1, 69f, 23f));
        var def = StockDef(lobby.Airframe);
        if (!Rockets)
        {
            for (int slot = 0; slot < CoopFit.GunSlots; slot++)
            {
                bool gun = GunFor(def, slot + 1) != null;
                string label = gun && DropdownFor(GunKey(slot)) is { } list ? Item(list) : _text.Word(10144, "<none>");
                rows.Add(Drop(GunKey(slot), label, PageX + 11f, PageY + 100f + (50f * slot), 195f, 22f, gun));
            }

            return;
        }

        for (int cell = 0; cell < CoopFit.Cells; cell++)
        {
            bool hung = Loadout.PylonForCell(cell, def?.Hardpoints) != 0;
            string label = hung && DropdownFor(CellKey(cell)) is { } list ? Item(list) : _text.Word(10144, "<none>");
            rows.Add(Drop(CellKey(cell), label, PageX + 25f, PageY + 80f + (30f * cell), 195f, 22f, hung));
        }
    }

    // Either end shows the box for a Stunt Race in a chapter with courses, or on a host's course word.
    private bool CourseShown(DogfightLobby lobby) =>
        DogfightLobby.IsStuntRace(lobby.Options) && (CourseChoices(lobby).Count > 0 || lobby.LobbyCourse != null);

    private IReadOnlyList<CSVM.Flight.Modes.Course> CourseChoices(DogfightLobby lobby)
    {
        string chapter = DogfightLobby.ChapterOf(lobby.Options.Environment);
        if (!_courses.TryGetValue(chapter, out var choices))
        {
            choices = _net()?.Courses?.Invoke(chapter) ?? Array.Empty<CSVM.Flight.Modes.Course>();
            _courses[chapter] = choices;
        }

        return choices;
    }

    private string BoxText(string key, DogfightLobby lobby) => _typing == key ? _draft : BoxValue(key, lobby);

    private string BoxValue(string key, DogfightLobby lobby) => key switch
    {
        TimeKey => lobby.Options.TimeMinutes.ToString(CultureInfo.InvariantCulture),
        ScoreKey => lobby.Options.Score.ToString(CultureInfo.InvariantCulture),
        MinTeamsKey => lobby.Options.MinTeams.ToString(CultureInfo.InvariantCulture),
        MaxTeamsKey => lobby.Options.MaxTeams.ToString(CultureInfo.InvariantCulture),
        FillCountKey => _fillTo.ToString(CultureInfo.InvariantCulture),
        BotNameKey => lobby.BotById(PickedBot)?.Callsign ?? string.Empty,
        _ => lobby.Options.Lives.ToString(CultureInfo.InvariantCulture),
    };

    // A typed count inside the field's range; a lower one is a step on the way to two digits.
    private bool SetFill(int pilots)
    {
        _fillTo = Math.Clamp(pilots, 2, NetSeats.MaxPlayers);
        return true;
    }

    private string EnvironmentWord(int environment) => DogfightLobby.EnvironmentName(environment, _text.Strings);

    // An airframe row's words: a stock airframe's short name, or a plane mod's of the session.
    private string PlaneWord(int airframe) =>
        _text.Word(10565, "Stock") + " " + (ModName(Lobby?.Mods ?? NetModSet.None, airframe) is { Length: > 0 } mod
            ? mod
            : ShortNames[Math.Clamp(airframe, 0, ShortNames.Length - 1)]);

    // The bot's lists: Random then every airframe row (the stock planes, then the session's plane
    // mods), the three tiers, no team then each standing team. Null for any other key.
    private DropdownList? BotDropdown(DogfightLobby lobby, string key)
    {
        if (lobby.BotById(PickedBot) is not { } bot)
        {
            return null;
        }

        switch (key)
        {
            case BotPlaneKey:
                {
                    var items = new string[lobby.Mods.Rows + 1];
                    items[0] = MultiplayerBoardText.RandomPlaneWord;
                    for (int i = 1; i < items.Length; i++)
                    {
                        items[i] = PlaneWord(i - 1);
                    }

                    int Airframe(int i) => i == 0 ? DogfightLobbySeat.RandomAirframe : i - 1;
                    return new DropdownList(items, bot.RandomPlane ? 0 : lobby.BotRow(bot) + 1, i => lobby.AdmitsBotAirframe(Airframe(i)),
                        i => lobby.SetBotAirframe(bot.Id, Airframe(i)));
                }

            case BotSkillKey:
                return new DropdownList(new[] { _text.SkillWord(NetBotSkill.Novice), _text.SkillWord(NetBotSkill.Veteran), _text.SkillWord(NetBotSkill.Ace) },
                    (int)bot.Skill, _ => true, i => lobby.SetBotSkill(bot.Id, (NetBotSkill)i));
            case BotTeamKey:
                {
                    var teams = lobby.Teams;
                    var items = new string[teams.Count + 1];
                    items[0] = AutoTeam;
                    int current = 0;
                    for (int i = 0; i < teams.Count; i++)
                    {
                        items[i + 1] = teams[i].Name;
                        current = bot.Placed && teams[i].Number == bot.Team ? i + 1 : current;
                    }

                    return new DropdownList(items, current, _ => true,
                        i => lobby.SetBotTeam(bot.Id, i == 0 ? (byte)0 : teams[i - 1].Number));
                }
        }

        return null;
    }

    // The fit the Select Ammo tab edits over: a custom plane's own guns and pylons, or the airframe
    // row's stock ones. A plane mod's are its own default.
    private LoadoutDef? StockDef(int airframe)
    {
        var mods = Lobby?.Mods ?? NetModSet.None;
        var stock = _stock() is { } table
            ? ModPlanes.Current.StockFitFor(table, mods.NodeOf(airframe) is { Length: > 0 } node ? node : StockAirframes.Node(airframe))
            : null;
        return stock != null && CSVM.Flight.Hangar.CustomPlaneWire.Def(Lobby?.Build, mods) is { } custom
            ? CustomPlaneBuild.LoadoutFor(custom, stock)
            : stock;
    }

    // The list behind a dropdown: its words, the value it stands on, which values can be picked and
    // how a pick is written. Null for a key that is not a live dropdown.
    private DropdownList? DropdownFor(string key)
    {
        if (Lobby is not { } lobby)
        {
            return null;
        }

        if (key is BotPlaneKey or BotSkillKey or BotTeamKey)
        {
            return BotDropdown(lobby, key);
        }

        switch (key)
        {
            case EnvironmentKey:
                {
                    var items = new string[DogfightLobby.EnvironmentCount];
                    for (int i = 0; i < items.Length; i++)
                    {
                        items[i] = EnvironmentWord(i);
                    }

                    return new DropdownList(items, lobby.Options.Environment,
                        i => DogfightLobby.Offers(DogfightLobby.TypeOf(lobby.Options), i, lobby.Courses), i => lobby.SetEnvironment(i));
                }

            case TypeKey:
                {
                    var types = new string[DogfightLobby.TypeCount];
                    for (int i = 0; i < types.Length; i++)
                    {
                        types[i] = TypeWord(i);
                    }

                    return new DropdownList(types, lobby.Options.MissionType,
                        i => DogfightLobby.Flies((DogfightMissionType)i), i => lobby.SetMissionType((DogfightMissionType)i));
                }

            case CourseKey when lobby.IsHost:
                {
                    var choices = CourseChoices(lobby);
                    var items = new string[choices.Count + 1];
                    items[0] = InstantActionFeature.DangerZonesLabel;
                    int current = 0;
                    for (int i = 0; i < choices.Count; i++)
                    {
                        items[i + 1] = choices[i].DisplayName;
                        current = string.Equals(lobby.Course?.Name, choices[i].Name, StringComparison.OrdinalIgnoreCase) ? i + 1 : current;
                    }

                    return new DropdownList(items, current, i => i > 0 || MenuChapters.DangerZonesFor(DogfightLobby.ChapterOf(lobby.Options.Environment)),
                        i => lobby.SetCourse(i == 0 ? null : choices[i - 1]));
                }

            case PlaneKey when CustomPlanes:
                {
                    var saved = SavedPlanes();
                    var items = new string[saved.Count];
                    int current = -1;
                    for (int i = 0; i < items.Length; i++)
                    {
                        items[i] = saved[i].Name;
                        current = lobby.Build?.Name == saved[i].Name ? i : current;
                    }

                    return new DropdownList(items, current, _ => true, i =>
                        lobby.PickCustom(CSVM.Flight.Hangar.CustomPlaneWire.Build(saved[i], lobby.Mods)!, SavedFit(saved[i])));
                }

            case PlaneKey:
                {
                    var items = new string[lobby.Mods.Rows];
                    for (int i = 0; i < items.Length; i++)
                    {
                        items[i] = PlaneWord(i);
                    }

                    return new DropdownList(items, lobby.Airframe, _ => true, i =>
                    {
                        if (i != lobby.Airframe || lobby.Build != null)
                        {
                            lobby.Pick(i, default);
                        }
                    });
                }
        }

        var def = StockDef(lobby.Airframe);
        if (key.StartsWith(GunKeyPrefix, StringComparison.Ordinal) && GunFor(def, (OriginalWidgets.Indexed(key, GunKeyPrefix) ?? -1) + 1) is { } gun)
        {
            int slot = (OriginalWidgets.Indexed(key, GunKeyPrefix) ?? -1);
            var options = _stock()?.Options.GunAmmo;
            var items = new string[CampaignLoadout.AmmoNames.Length];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = options != null && i < options.Count ? options[i].Label : CampaignLoadout.AmmoNames[i];
            }

            int stored = lobby.Fit.AmmoAt(slot);
            int current = stored is >= 0 and < 4 ? stored : Math.Max(0, Array.IndexOf(CampaignLoadout.AmmoNames, gun.Ammo));
            return new DropdownList(items, current, _ => true, i => lobby.Refit(Refit(lobby.Fit, slot, i, -1, 0)));
        }

        if (key.StartsWith(CellKeyPrefix, StringComparison.Ordinal) && _stock()?.Options.PylonOrdnance is { Count: > 0 } table)
        {
            int cell = (OriginalWidgets.Indexed(key, CellKeyPrefix) ?? -1);
            int pylon = Loadout.PylonForCell(cell, def?.Hardpoints);
            if (pylon == 0)
            {
                return null;
            }

            var items = new string[table.Count];
            int current = -1;
            int entry = Array.IndexOf(Loadout.PylonFillOrder, pylon);
            string? stock = def?.Hardpoints is { } hp && entry >= 0 && entry < hp.Stock.Length ? hp.Stock[entry] : null;
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = table[i].Label;
                if (table[i].Id == stock)
                {
                    current = i;
                }
            }

            int stored = lobby.Fit.OrdnanceAt(cell);
            current = stored is > 0 && stored <= table.Count ? stored - 1 : current;
            return new DropdownList(items, current, _ => true, i => lobby.Refit(Refit(lobby.Fit, -1, 0, cell, i + 1)));
        }

        return null;
    }

    // The open dropdown's list hung under its box.
    private OpenDropList? OpenList()
    {
        if (_open is not { } key || DropdownFor(key) is not { } list)
        {
            return null;
        }

        var closed = new List<OriginalRow>();
        Widgets(closed);
        var box = closed.Find(row => row.Key == key);
        return box == null ? null : DropOver(key, list.Items, box, list.Allowed);
    }

    private void PickFromList(string key, string suffix)
    {
        if (DropdownFor(key) is { } list && int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            && index >= 0 && index < list.Items.Count && list.Allowed(index))
        {
            list.Select(index);
        }

        _open = null;
        _host.FocusKey(key);
    }

    private void ComposePlayers(BoardLayers layers)
    {
        var lobby = Lobby;
        var players = lobby?.Players ?? Array.Empty<DogfightLobbySeat>();
        ComposeListHead(layers, null, lobby?.PeopleListed ?? 0, lobby?.BotsListed ?? 0, _net()?.SessionCap ?? NetSeats.MaxPlayers);
        var face = _text.Regular(10575);
        float size = face?.Pixels ?? MultiplayerBoardText.TextFallback;
        var entries = lobby != null ? ListEntries(lobby) : new List<ListEntry>();
        int top = PlayersBar.Clamp(_playersTop, entries.Count);
        if (!_outlaw.IsOpen)
        {
            PlayersBar.Compose(ListX, entries.Count, top, layers);
        }

        for (int slot = 0; top + slot < entries.Count && slot < VisiblePlayers; slot++)
        {
            var entry = entries[top + slot];
            float y = ListY + (slot * ListPitch);
            if (entry.Player < 0)
            {
                // A team row takes its team's colour, the table the original indexes by team slot.
                uint rgb = NetSeats.SeatColor((entry.Team - 1) % NetSeats.SeatCapacity);
                var tint = new BoardTint((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                layers.Lines.Add(new BoardLine(entry.Text, ListX + 2f, y + ((ListPitch - size) / 2f), NameWidth - 4f, size,
                    BoardInk.Row, -1, Face: face, Colour: tint));
                continue;
            }

            var player = players[entry.Player];
            bool own = lobby != null && entry.Player >= lobby.You && entry.Player < lobby.You + lobby.SeatsFlown;
            ComposePlayerRow(layers, slot, entry.Text, PlaneText(player, lobby?.Mods ?? NetModSet.None), own, entry.Team != 0 ? MemberIndent : 0f, player.IsBot, player.Ready);
        }
    }

    private void ComposeChat(BoardLayers layers)
    {
        var lobby = Lobby;
        var chat = lobby?.Chat ?? Array.Empty<DogfightChatLine>();
        string own = lobby != null && lobby.You < lobby.Players.Count ? lobby.Players[lobby.You].Name : string.Empty;
        var face = _text.Regular(10575);
        float size = ChatSize;
        float pitch = ChatPitch;

        // ⚠ Do not post the host's address as a chat note; it would outlive the code that replaces it.
        // The pinned rows follow the door each frame, so the address shows only while there is no code.
        var pinned = NetworkRows;
        var (bar, top, first) = ChatWindow(chat.Count);
        bar.Compose(ChatX, chat.Count, first, layers);
        float copy = CopyRow() != null ? CopyWidth + 6f : 0f;
        for (int i = 0; i < top; i++)
        {
            float y = ChatY + (i * pitch);
            if (i == 0)
            {
                layers.Lines.Add(new BoardLine(PinnedName, ChatX + 4f, y, ChatNameColumn - 8f, size, BoardInk.Row, -1,
                    Face: face, Colour: Black));
            }

            layers.Lines.Add(new BoardLine(pinned[i], ChatX + ChatNameColumn, y, ChatTextWidth - (i == 0 ? copy : 0f), size,
                BoardInk.Row, -1, Face: face, Colour: Pinned));
        }

        for (int i = first; i < Math.Min(chat.Count, first + bar.Rows); i++)
        {
            float y = ChatY + ((i - first + top) * pitch);
            layers.Lines.Add(new BoardLine(chat[i].Name, ChatX + 4f, y, ChatNameColumn - 8f, size, BoardInk.Row, -1,
                Face: face, Colour: chat[i].Name == own ? OwnName : Black));
            layers.Lines.Add(new BoardLine(chat[i].Text, ChatX + ChatNameColumn, y, ChatTextWidth, size,
                BoardInk.Row, -1, Face: face, Colour: Black));
        }
    }

    // The chat pane's KG over the lines under the pinned Network rows, which stay above its window.
    // The window's first line is the newest page's unless the reader scrolled up. Nothing is written
    // here, so a new line moves an unheld window by itself.
    private (OriginalScrollBar Bar, int Pinned, int First) ChatWindow(int count)
    {
        int fits = Math.Max(1, (int)(ChatHeight / ChatPitch));
        int pinned = Math.Min(NetworkRows.Count, fits - 1);
        var bar = ChatBar(fits - pinned);
        return (bar, pinned, bar.Follow(_chatTop, _chatHeld, count));
    }

    // The reader's scroll, the one write to the chat window: a top short of the newest line holds it.
    private void ScrollChat(OriginalScrollBar bar, int count, int top)
    {
        _chatTop = bar.Clamp(top, count);
        _chatHeld = bar.CanDown(_chatTop, count);
    }

    // The COPY box at the right end of the line its row spans, the line itself being the pinned
    // row's words. The word is drawn on that line and the box stands round it, so the two share a
    // baseline. The focus outlines the box, which is what a pad presses.
    private void ComposeCopy(OriginalRow row, bool focused, bool pressed, BoardLayers layers)
    {
        var box = row with { X = row.X + row.Width - CopyWidth, Width = CopyWidth };
        var fill = pressed ? PickedRow : (R: (byte)222, G: (byte)207, B: (byte)156);
        layers.Fills.Add(new BoardFill(box.X, box.Y, box.Width, box.Height, fill.R, fill.G, fill.B));
        layers.Fills.Add(new BoardFill(box.X, box.Y, box.Width, box.Height, 0, 0, 0, Border: true));
        if (focused)
        {
            layers.Fills.Add(_host.FocusMark(box));
        }

        var face = _text.Regular(10575);
        float size = face?.Pixels ?? MultiplayerBoardText.TextFallback;
        layers.Lines.Add(new BoardLine(CoopDoorText.CopyButton, box.X, ChatY, box.Width, size, BoardInk.Row, -1,
            Justify: BoardJustify.Center, Face: face, Colour: Pinned));
    }

    private void ComposeDropdown(OriginalRow row, bool focused, BoardLayers layers)
    {
        var fill = row.Enabled ? (R: (byte)222, G: (byte)207, B: (byte)156) : (R: (byte)181, G: (byte)174, B: (byte)156);
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, fill.R, fill.G, fill.B));
        layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, Border: true));
        if (focused && row.Enabled)
        {
            layers.Fills.Add(_host.FocusMark(row));
        }

        int faceId = DropFace(row.Key);
        var face = _text.Regular(faceId);
        float size = face?.Pixels ?? MultiplayerBoardText.TextFallback;
        float textY = row.Key == PlaneKey ? row.Y + 5f : row.Y + ((row.Height - size) / 2f) - 1f;
        layers.Lines.Add(new BoardLine(row.Label, row.X + 8f, textY, row.Width - 34f, size, BoardInk.Row, -1, Face: face, Colour: Black));
        layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, ArrowArt), row.X + row.Width - 24f, row.Y + 1f,
            Opacity: row.Enabled ? 1f : DisabledArrow));

        // The Environment and Type boxes carry their titles, and a gun or a rocket box its own.
        switch (row.Key)
        {
            case EnvironmentKey:
                layers.Lines.Add(_text.Line(10096, "Mission Environment", row.X, row.Y - 20f, 0f, Black));
                break;
            case TypeKey:
                layers.Lines.Add(_text.Line(10097, "Mission Type", row.X, row.Y - 20f, 0f, Black));
                break;
            case CourseKey:
                // No langui row names a course, so the word is the remake's, in Mission Type's face.
                layers.Lines.Add(_text.Line(-1, Lines.Text("lobby.course"), row.X, row.Y - 20f, 0f, Black, faceId: 10097));
                break;
            case var gun when gun.StartsWith(GunKeyPrefix, StringComparison.Ordinal):
                layers.Lines.Add(_text.Line(1008, string.Empty, row.X, row.Y - 23f, 0f, Black, text: GunTitle((OriginalWidgets.Indexed(gun, GunKeyPrefix) ?? -1))));
                break;
            case var cell when cell.StartsWith(CellKeyPrefix, StringComparison.Ordinal):
                string place = ((OriginalWidgets.Indexed(cell, CellKeyPrefix) ?? -1) + 1).ToString(CultureInfo.InvariantCulture) + ")";
                layers.Lines.Add(_text.Line(1008, string.Empty, row.X - 15f, row.Y + 3f, 0f, Black, text: place));
                break;
        }
    }

    private string GunTitle(int slot)
    {
        var gun = Lobby is { } lobby ? GunFor(StockDef(lobby.Airframe), slot + 1) : null;
        if (gun == null)
        {
            return _text.Word(10548, "No Gun");
        }

        int idx = Math.Clamp((gun.Caliber - 30) / 10, 0, 4);
        return _text.Word(3320 + idx, $".{30 + (idx * 10)}-cal.");
    }

    private void ComposeBox(OriginalRow row, bool focused, BoardLayers layers)
    {
        var face = _text.Regular(row.Key switch
        {
            ChatKey => 10575,
            BotNameKey => BotFace,
            _ => 10105,
        });
        float size = face?.Pixels ?? MultiplayerBoardText.TextFallback;
        if (row.Key == ChatKey)
        {
            layers.Lines.Add(_text.Line(10060, "Chat:", row.X - 42f, row.Y, 0f, Black));
        }
        else
        {
            var fill = row.Enabled ? (R: (byte)209, G: (byte)180, B: (byte)120) : (R: (byte)181, G: (byte)174, B: (byte)156);
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, fill.R, fill.G, fill.B));
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 0, 0, 0, Border: true));
        }

        var caret = focused && row.Enabled && !_host.DialogOpen ? new BoardCaret(0, 0, 0, 1f, row.Height - 4f) : (BoardCaret?)null;
        layers.Lines.Add(new BoardLine(row.Label, row.X + 4f, row.Y + ((row.Height - size) / 2f) - 1f, row.Width - 8f, size,
            BoardInk.Row, -1, Caret: caret, Face: face, Colour: Black));
    }

    // Whether this lobby's radio or checkbox stands ticked.
    private bool Ticked(string key)
    {
        var lobby = Lobby;
        return key switch
        {
            CustomPlanesKey => lobby?.Rules.AllowCustom == true,
            DecalsKey => lobby?.Rules.AllowDecals == true,
            PaintKey => lobby?.Rules.AllowPaint == true,
            OutlawKey => lobby?.Rules.Outlawing == true,
            ReadyKey => lobby?.Ready == true,
            _ => lobby != null && Ticked(key, lobby.Options),
        };
    }

    private void ComposeCheck(OriginalRow row, bool on, bool focused, bool pressed, BoardLayers layers)
    {
        var lobby = Lobby;
        layers.Pictures.Add(new BoardPicture(row.Art!, row.X, row.Y, (on ? 4 : 0) + StateFrame(row, focused, pressed)));
        var (id, word) = row.Key switch
        {
            TimeRadioKey => (10105, "Time (mins):"),
            ScoreRadioKey => (10107, "Score"),
            TeamsKey => (10108, "Restrict Number of Teams"),

            // No langui row words it, so the fallback is always what shows.
            FlagHomeKey => (-1, Lines.Text("lobby.flag_home")),
            DecalsKey => (-1, Lines.Text("lobby.custom_decals")),
            PaintKey => (-1, Lines.Text("lobby.custom_paint")),
            LimitedLivesKey => (10110, "Limited Lives"),
            AutoRespawnKey => (10111, "Auto Respawn"),
            CustomPlanesKey => (10112, "Allow Custom Planes"),
            OutlawKey => (10113, "Outlaw Components"),
            _ => (0, string.Empty),
        };

        if (row.Key == ReadyKey)
        {
            bool host = lobby?.IsHost == true;
            string? hint = lobby?.NeedsTeam == true ? DogfightLobby.TeamFirstHint : null;
            layers.Lines.Add(_text.Line(host ? 10063 : 10059, "Ready?", row.X - 100f, row.Y - 20f, 160f, ReadyLabel, BoardJustify.Right, hint));
        }
        else if (id != 0)
        {
            float lift = row.Key == AutoRespawnKey ? 3f : 2f;
            var line = _text.Line(id, word, row.X + (row.Key is TimeRadioKey or ScoreRadioKey ? 25f : 20f), row.Y - lift, 0f,
                row.Enabled || row.Key is TimeRadioKey or ScoreRadioKey or TeamsKey or FlagHomeKey or LimitedLivesKey or AutoRespawnKey or CustomPlanesKey or OutlawKey or DecalsKey or PaintKey
                    ? Black
                    : TabDisabled);

            // A pixel under its siblings, the own-flag-home label ends on the Teams heading's baseline.
            // It sits 3 px nearer its box, which reads as its own. Allow Custom Decals does so on Planes'.
            layers.Lines.Add(row.Key switch
            {
                FlagHomeKey => line with { X = row.X + 17f, Size = line.Size - 1f, Y = TeamsBaseline - line.Size + 1f },
                DecalsKey => line with { X = row.X + 17f, Size = line.Size - 1f, Y = PlanesBaseline - line.Size + 1f },
                PaintKey => line with { X = row.X + 17f, Size = line.Size - 1f, Y = PaintBaseline - line.Size + 1f },
                _ => line,
            });
        }
    }

    private void ComposePlaque(OriginalRow row, bool focused, bool pressed, BoardLayers layers)
    {
        bool subTab = row.Key is DefaultPlanesKey or CustomTabKey or GunsTabKey or RocketsTabKey;
        bool picked = (row.Key == DefaultPlanesKey && !CustomPlanes) || (row.Key == CustomTabKey && CustomPlanes)
            || (row.Key == GunsTabKey && !Rockets) || (row.Key == RocketsTabKey && Rockets);
        int frame = !row.Enabled ? 0 : subTab && picked ? 3 : ComposedBoard.PlaqueFrame(row.Art!.Frames, focused, pressed);
        layers.Pictures.Add(new BoardPicture(row.Art!, row.X, row.Y, frame));
        var (id, word) = row.Key switch
        {
            LaunchKey => (10102, "LAUNCH!"),
            SelectKey => Lobby?.IsHost == false ? (10508, "View...") : (10103, "Select..."),
            DefaultPlanesKey => (10115, "Default Planes"),
            CustomTabKey => (10116, "Custom Planes"),
            GunsTabKey => (10120, "Guns"),
            RocketsTabKey => (10121, "Rockets"),
            BootKey => (10054, "Boot"),
            TeamKey => Lobby is { } lobby ? TeamButton(lobby) switch
            {
                TeamButtonAction.Leave => (10058, "Leave Team"),
                TeamButtonAction.Join => (10057, "Join Team"),
                _ => (10056, "Create Team"),
            } : (10056, "Create Team"),
            SendKey => (10061, "Send"),
            LeaveKey => (10062, "Leave Game"),
            BotDoneKey => (10540, "Accept"),

            // The local lobby's launch takes LAUNCH!'s word; its way out, remake-only, takes none.
            OriginalShell.FlyKey => (10102, "LAUNCH!"),
            OriginalShell.BackKey => (-1, Lines.Text("lobby.back")),

            // The bot plaques are remake-only, so no langui row words them.
            AddBotKey => (-1, Lines.Text("lobby.add_bot")),
            FillKey => (-1, Lines.Text("lobby.fill_to")),
            RemoveBotKey => (-1, Lines.Text("lobby.remove_bot")),
            _ => (0, string.Empty),
        };

        if (id == 0)
        {
            return;
        }

        BoardTint tint;
        if (subTab)
        {
            tint = !row.Enabled ? MultiplayerBoardText.LabelDisabled : picked ? Picked : Black;
        }
        else if (row.Key == LaunchKey && row.Enabled && !focused && !pressed)
        {
            tint = _blink == 0 ? LaunchBlink : MultiplayerBoardText.LabelNormal;
        }
        else
        {
            tint = MultiplayerBoardText.LabelTint(row.Enabled, focused, pressed);
        }

        // An unworded plaque takes Boot's face, the small plaque's own.
        var face = _text.Regular(id > 0 ? id : 10054);
        float size = face?.Pixels ?? MultiplayerBoardText.TextFallback;
        layers.Lines.Add(new BoardLine(_text.Word(id, word), row.X, row.Y + ((row.Height - size) / 2f) - 1f, row.Width, size,
            BoardInk.Row, -1, Justify: BoardJustify.Center, Face: face, Colour: tint));
    }

    // The words and pictures a tab page carries beside its widgets.
    private void ComposePage(BoardLayers layers)
    {
        if (Lobby is not { } lobby)
        {
            return;
        }

        switch (Tab)
        {
            case LobbyTab.Mission:
                ComposeMission(lobby, layers);
                break;
            case LobbyTab.Plane when lobby.BotById(PickedBot) is { } bot:
                ComposeBot(bot, layers);
                break;
            case LobbyTab.Plane:
                ComposePlane(Math.Max(0, lobby.Mods.StockOf(lobby.Airframe)), StockDef(lobby.Airframe), layers);
                break;
            case LobbyTab.Ammo:
                layers.Lines.Add(_text.Line(10549, "Select Ammo", PageX + 11f, PageY + 43f, 0f, Black));
                layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Ui, IconArt, IconFrames), PageX + 251f, PageY + 102f,
                    lobby.Airframe));
                layers.Lines.Add(_text.Line(10550, "No Information Available", PageX + 251f, PageY + 176f, 192f, Black,
                    BoardJustify.Center, faceId: 10144));
                break;
            case LobbyTab.Scores:
                ComposeScores(lobby, layers);
                break;
        }
    }

    private void ComposeMission(DogfightLobby lobby, BoardLayers layers)
    {
        // The Course box takes the race description's place, whose Danger Zone words a course would belie.
        ComposeMissionHead(layers, CourseShown(lobby) ? null : lobby.Options.MissionType);
        layers.Lines.Add(_text.Line(10099, "Teams", PageX + 241f, TeamsY, 0f, Black));
        layers.Lines.Add(_text.Line(10101, "Planes", PageX + 241f, PageY + 227f, 0f, Black));

        // The team count boxes are widgets; "to" stands between them, 20 left of the second.
        layers.Lines.Add(_text.Line(10109, "to", PageX + 367f, PageY + 154f, 0f, Black));

        // The bot controls' heading in the section headings' face, and on the host how to edit one.
        layers.Lines.Add(_text.Line(-1, Lines.Text("lobby.bots"), PageX + 25f, BotsY, 0f, Black, faceId: 10099));
        if (lobby.IsHost)
        {
            layers.Lines.Add(_text.Line(-1, Lines.Text("lobby.pick_bot_row"), PageX + 25f, BotsY + 60f, 200f, Black, faceId: 10123));
        }
    }

    // Select Plane on a picked bot: its words beside BotRows' boxes. On the right stands its plane
    // as the pilot's own page shows one, or a line saying a Random plane is drawn at launch.
    private void ComposeBot(DogfightBot bot, BoardLayers layers)
    {
        layers.Lines.Add(_text.Line(-1, Lines.Text("lobby.edit_bot"), PageX + 11f, PageY + 43f, 0f, Black, faceId: 10114));
        var labels = Lines.Texts("lobby.callsign", "lobby.plane", "lobby.skill", "lobby.team");
        for (int i = 0; i < labels.Count; i++)
        {
            layers.Lines.Add(_text.Line(-1, labels[i], PageX + 11f, PageY + 68f + (46f * i), 0f, Black, faceId: BotLabelFace));
        }

        if (bot.RandomPlane)
        {
            layers.Lines.Add(_text.Line(10566, "Plane:", PageX + 225f, PageY + 75f, 0f, Black,
                text: _text.Word(10566, "Plane:") + " " + MultiplayerBoardText.RandomPlaneWord, faceId: BotFace));
            layers.Lines.Add(_text.Line(-1, Lines.Text("lobby.drawn_at_launch"), PageX + 225f, PageY + 90f, 220f, Black, faceId: BotFace));
            return;
        }

        // A bot flies the stock loadout, never the host's own custom plane.
        ComposeAirframe(bot.Airframe, _stock()?.ForModel(StockAirframes.Node(bot.Airframe)), BotFace, layers);
    }

    // The scores page: the headers over the last match's lines, best first, ten from the scroll
    // bar's top. A team match lists each team's line with its pilots indented under it. Hits % stays
    // blank, since no end counts a pilot's hits. A stunt race's table takes the race board's own
    // columns and grey rows.
    private void ComposeScores(DogfightLobby lobby, BoardLayers layers)
    {
        if (lobby.RaceScores.Count > 0)
        {
            OriginalRaceTable.ComposeRows(lobby.RaceScores, PageX, PageY, _text.Strings, layers, _scoresTop);
            return;
        }

        for (int i = 0; i < ScoreHeaders.Length; i++)
        {
            var (id, x, headerY, width) = OriginalRaceTable.HeaderBoxes[i];
            layers.Lines.Add(_text.Line(id, ScoreHeaders[i], PageX + x, PageY + headerY, width, Black,
                i == 0 ? BoardJustify.Left : BoardJustify.Center));
        }

        var scores = lobby.Scores;
        bool teams = System.Linq.Enumerable.Any(scores, line => line.IsTeam);
        int top = ScoresBar.Clamp(_scoresTop, scores.Count);
        for (int i = 0; top + i < scores.Count && i < OriginalRaceTable.VisibleRows; i++)
        {
            float y = PageY + 69f + (ListPitch * i);
            var line = scores[top + i];
            float indent = teams && !line.IsTeam ? 12f : 0f;
            // A name wider than its column scrolls in place, as the player list's does.
            layers.Lines.Add(_text.Line(10575, string.Empty, PageX + 24f + indent, y, 150f - indent, Black, text: line.Name)
                with
            { Marquee = true });
            if (line.IsBot)
            {
                // At the name column's end, clear of its rule, since a callsign holds 12 characters.
                layers.Lines.Add(_text.Line(10052, BotTag, PageX + 24f + indent, y, 144f - indent, BotInk, BoardJustify.Right,
                    text: BotTag));
            }

            string[] figures =
            {
                line.Points.ToString(CultureInfo.InvariantCulture), line.Kills.ToString(CultureInfo.InvariantCulture),
                line.Deaths.ToString(CultureInfo.InvariantCulture),
            };
            OriginalRaceTable.AddFigures(figures, PageX + OriginalRaceTable.RowX, y, _text.Strings, layers, Black);
        }

        ScoresBar.Compose(PageX + OriginalRaceTable.RowX, scores.Count, top, layers);
    }

    private readonly record struct ListEntry(byte Team, int Player, string Text);

    private sealed record DropdownList(IReadOnlyList<string> Items, int Current, Func<int, bool> Allowed, Action<int> Select);
}
