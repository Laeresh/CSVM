using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The Game Options page behind the Options hub, one page module over the decoded
/// <c>[@GameOptions@]</c> section. It is a table of options, each a key, a title, a control and
/// the store field it reads and writes. The plate grows a whole band of its own art per row past
/// the three it is painted with, its plaques moving down with it. It stages its settings in
/// the form's shared <see cref="OptionsChoices"/> and leaves through the form's apply exit (<see cref="IOriginalOptionsForm"/>).
/// The rows and their readings are in <c>docs/org/menu-inventory.md</c>.
/// </summary>
public sealed class OriginalGameOptionsPage : IOriginalOptionsPage
{
    /// <summary>The Game Options page's layout section.</summary>
    public const string Section = "GameOptions";

    /// <summary>ACCEPT CHANGES, which leaves as the options apply carrying every choice.</summary>
    public const string AcceptKey = "GO_B_ACCEPTCHANGES";

    /// <summary>CANCEL CHANGES, back to the hub with the choices dropped.</summary>
    public const string CancelKey = "GO_B_CANCELCHANGES";

    /// <summary>The page's difficulty dropdown, the page's first row.</summary>
    public const string DifficultyKey = "DIFFICULTY";

    /// <summary>The page's Default View dropdown, the original's own second row.</summary>
    public const string DefaultViewKey = "DEFAULTVIEW";

    /// <summary>The page's Auto Head Turn checkbox, the original's own third row.</summary>
    public const string AutoHeadTurnKey = "AUTOHEADTURN";

    /// <summary>The page's next-target checkbox.</summary>
    public const string NearestAfterKillKey = "NEARESTAFTERKILL";

    /// <summary>The page's Target Ahead dropdown, a remake-only row.</summary>
    public const string CrosshairPickKey = "CROSSHAIRPICK";

    /// <summary>The page's Zeppelin Guns dropdown, a remake-only row.</summary>
    public const string ZeppelinGunsKey = "ZEPPELINGUNS";

    /// <summary>The page's controller-rumble checkbox.</summary>
    public const string RumbleKey = "RUMBLE";

    /// <summary>The page's Aim Assist dropdown, a remake-only row.</summary>
    public const string AimAssistKey = "AIMASSIST";

    /// <summary>The page's lead marker checkbox, a remake-only row.</summary>
    public const string LeadMarkerKey = "LEADMARKER";

    /// <summary>The page's throttle plate checkbox, a remake-only row.</summary>
    public const string ThrottlePlateKey = "THROTTLEPLATE";

    /// <summary>The page's HUD Mode dropdown, a remake-only row.</summary>
    public const string HudModeKey = "HUDMODE";

    /// <summary>The page's HUD Layout dropdown, a remake-only row.</summary>
    public const string HudLayoutKey = "HUDLAYOUT";

    /// <summary>The page's Instruments dropdown, a remake-only row.</summary>
    public const string InstrumentsKey = "INSTRUMENTS";

    /// <summary>The page's Horizon Gauge dropdown, a remake-only row.</summary>
    public const string HorizonGaugeKey = "HORIZONGAUGE";

    /// <summary>The page's spyglass size dropdown, a remake-only row.</summary>
    public const string SpyglassScaleKey = "SPYGLASSSCALE";

    /// <summary>The page's target bracket size dropdown, a remake-only row.</summary>
    public const string BracketScaleKey = "BRACKETSCALE";

    /// <summary>The page's Keep Camera Zoom checkbox, a remake-only row.</summary>
    public const string KeepCameraZoomKey = "KEEPCAMERAZOOM";

    /// <summary>The page's Flag Markers checkbox, a remake-only row.</summary>
    public const string FlagMarksKey = "FLAGMARKS";

    /// <summary>The page's Reduce Flashing checkbox, a remake-only row.</summary>
    public const string ReduceFlashingKey = "REDUCEFLASHING";

    /// <summary>The page's Head Tracking checkbox, a remake-only row (opentrack over UDP).</summary>
    public const string HeadTrackingKey = "HEADTRACKING";

    /// <summary>The page's Hide Others' Decals checkbox, a remake-only row.</summary>
    public const string OthersDecalsKey = "OTHERSDECALS";

    /// <summary>The page's Pilot Stats checkbox, a remake-only row.</summary>
    public const string PilotStatsKey = "PILOTSTATS";

    /// <summary>The page's Subtitles dropdown, a remake-only row shown only while a subtitle table is
    /// loaded.</summary>
    public const string SubtitlesKey = "SUBTITLES";

    /// <summary>The page's Modding Folder dropdown, a remake-only row: Off, or a folder of unzbd
    /// output read from the next start (<c>Spec.ModdingFolder</c>).</summary>
    public const string ModFolderKey = "MODFOLDER";

    /// <summary>The window the option rows scroll through, its arrows keyed under it.</summary>
    public const string WindowKey = "GO_WINDOW";

    // The one dropdown the Game Options section authors, whose box, window and scroll art every
    // option row of that page takes. The page authors a single D row, and the rows stand at its
    // column.
    private const string DropKey = "GO_D_DIFFICULTY";

    // The page's authored row shape, used where a layout does not carry the section. It is the
    // title column and its box, the first row's line and the 62-pixel pitch, and the dropdown box.
    // The checkbox's offset from its own row and the description column follow.
    // The decode these come from is in docs/org/menu-inventory.md.
    private const float TitleX = 138f;
    private const float TitleWidth = 170f;
    private const float CheckTitleWidth = 112f;
    private const float FirstY = 283f;
    private const float Pitch = 62f;
    private const float DropX = 143f;
    private const float DropDy = 16f;
    private const float DropWidth = 144f;
    private const float ItemHeight = 17f;
    private const float CheckDx = 122f;
    private const float CheckDy = 3f;
    private const float DescX = 346f;
    private const float DescDy = 9f;
    private const float DescWidth = 310f;

    // The plate the section authors and how many rows it holds. GO_BackGround.png draws three
    // raised row panels at the authored pitch over one grey description window, and the section
    // stands three rows on it. A page carrying more grows the plate by whole bands of its own art.
    private const int AuthoredRows = 3;

    // How many option rows the plate shows at once: one row to each band the grown plate has, so
    // no two rows share a frame. The rest scroll through that window as the VIDEO page's rows do.
    private const int WindowRows = 4;

    // The scroll column's gap from the descriptions, and the arrow's size where the art cannot be
    // measured, the VIDEO page's own numbers.
    private const float BarGap = 2f;
    private const float BarWidth = 16f;
    private const float BarArrowHeight = 12f;

    // The band a repeat takes, in the plate art's own pixels. Y 116 to 178 is one whole row panel,
    // both seams inside the dark gaps the art leaves between panels. Those gaps are 112 to 119 and
    // 174 to 181. A repeat therefore cuts no rivet, no panel edge and no window border, and the
    // description window grows with the rows. A vertical stretch would smear all three.
    private const int PlateBandY = 116;
    private const int PlateBandHeight = 62;

    // The first authored row's inset from the top of its band, used where no plate is there to
    // measure it from. A band opens one band above the head crop's bottom edge.
    private const float BandInsetFallback = 14f;

    // The page's options in their authored row order. Each is a title, a control, a description
    // and the words of the store field it reads and writes. A page never saves. The apply exit
    // carries every choice, and LiveSettings.Persist writes the options file for it.
    // The difficulty row's title and description are IDS_GO_DIFFICULTY_TITLE and _DESC as authored.
    // The setting scales enemy armour and health at spawn and nothing about how the enemy flies.
    private static readonly GameOption[] AllOptions =
    {
        new(DifficultyKey, "options.difficulty", _ => Lines.Text("options.difficulty_detail"),
            OriginalRowKind.Dropdown, _ => DifficultyWords,
            c => CSVM.Flight.Hangar.Difficulty.Clamp(c.Difficulty),
            (c, i) => c.Difficulty = CSVM.Flight.Hangar.Difficulty.Clamp(i)),
        new(DefaultViewKey, "options.default_view", _ => Lines.Text("options.default_view_detail"),
            OriginalRowKind.Dropdown, _ => DefaultViewWords,
            c => IndexOfView(c.DefaultViewMode),
            (c, i) => c.DefaultView = CSVM.Flight.Airframe.PilotView.Name(
                CSVM.Flight.Airframe.PilotView.Selectable[Math.Clamp(i, 0, CSVM.Flight.Airframe.PilotView.Selectable.Count - 1)])),
        new(AutoHeadTurnKey, "options.auto_head_turn",
            _ => Lines.Text("options.auto_head_turn_detail"),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.AutoHeadTurnOn ? 1 : 0,
            (c, i) => c.AutoHeadTurn = i == 1),
        new(NearestAfterKillKey, "options.next_target",
            _ => Lines.Text("options.next_target_detail"),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.NearestAfterKillOn ? 1 : 0,
            (c, i) => c.NearestAfterKill = i == 1),
        new(CrosshairPickKey, "options.crosshair_pick",
            _ => CSVM.Utils.CrosshairPickSetting.Lookup.Detail(false),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.CrosshairPickSetting.Labels,
            c => c.At(CSVM.Utils.CrosshairPickSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.CrosshairPickSetting.Lookup, c.Offered(CSVM.Utils.CrosshairPickSetting.Lookup)[i])),
        new(RumbleKey, "options.rumble",
            _ => Lines.Text("options.rumble_detail"),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.RumbleOn ? 1 : 0,
            (c, i) => c.Rumble = i == 1),
        new(AimAssistKey, "options.aim_assist", _ => string.Empty,
            OriginalRowKind.Dropdown, _ => CSVM.Utils.AimAssistSetting.Labels,
            c => DisplaySettingRows.WordIndex(CSVM.Utils.AimAssistSetting.Words, c.AimAssist, CSVM.Utils.AimAssistSetting.Default),
            (c, i) => c.AimAssist = CSVM.Utils.AimAssistSetting.Words[Math.Clamp(i, 0, CSVM.Utils.AimAssistSetting.Words.Count - 1)]),
        new(ZeppelinGunsKey, "options.zeppelin_guns", _ => Lines.Text("options.zeppelin_guns_detail"),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.ZeppelinGunsSetting.Labels,
            c => DisplaySettingRows.WordIndex(CSVM.Utils.ZeppelinGunsSetting.Words, c.ZeppelinGuns, CSVM.Utils.ZeppelinGunsSetting.Default),
            (c, i) => c.ZeppelinGuns = CSVM.Utils.ZeppelinGunsSetting.Words[Math.Clamp(i, 0, CSVM.Utils.ZeppelinGunsSetting.Words.Count - 1)]),
        new(LeadMarkerKey, "options.lead_marker",
            _ => Lines.Text("options.lead_marker_detail"),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.LeadMarkerOn ? 1 : 0,
            (c, i) => c.LeadMarker = i == 1),
        new(ThrottlePlateKey, "options.throttle_plate",
            _ => Lines.Text("options.throttle_plate_detail"),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.ThrottlePlateOn ? 1 : 0,
            (c, i) => c.ThrottlePlate = i == 1),
        new(HudModeKey, "options.hud_mode",
            _ => Lines.Text("options.hud_mode_detail"),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.HudModeSetting.Labels(),
            c => DisplaySettingRows.WordIndex(CSVM.Utils.HudModeSetting.Words, c.HudMode, CSVM.Utils.HudModeSetting.Default),
            (c, i) => c.HudMode = CSVM.Utils.HudModeSetting.Words[Math.Clamp(i, 0, CSVM.Utils.HudModeSetting.Words.Count - 1)]),
        new(HudLayoutKey, "options.hud_layout",
            _ => Lines.Text("options.hud_layout_detail"),
            OriginalRowKind.Dropdown, _ => HudLayoutSetting.Labels(),
            c => DisplaySettingRows.WordIndex(HudLayoutSetting.Words, c.HudLayout, HudLayoutSetting.Default),
            (c, i) => c.HudLayout = HudLayoutSetting.Words[Math.Clamp(i, 0, HudLayoutSetting.Words.Count - 1)]),
        new(InstrumentsKey, "options.instruments",
            _ => CSVM.Utils.InstrumentsSetting.Lookup.Detail(false),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.InstrumentsSetting.Labels,
            c => c.At(CSVM.Utils.InstrumentsSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.InstrumentsSetting.Lookup, c.Offered(CSVM.Utils.InstrumentsSetting.Lookup)[i])),
        new(HorizonGaugeKey, "options.horizon_gauge",
            _ => CSVM.Utils.HorizonGaugeSetting.Lookup.Detail(false),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.HorizonGaugeSetting.Labels,
            c => c.At(CSVM.Utils.HorizonGaugeSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.HorizonGaugeSetting.Lookup, c.Offered(CSVM.Utils.HorizonGaugeSetting.Lookup)[i])),
        new(SpyglassScaleKey, "options.spyglass_size",
            _ => CSVM.Utils.SpyglassScaleSetting.Lookup.Detail(false),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.SpyglassScaleSetting.Labels,
            c => c.At(CSVM.Utils.SpyglassScaleSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.SpyglassScaleSetting.Lookup, c.Offered(CSVM.Utils.SpyglassScaleSetting.Lookup)[i])),
        new(BracketScaleKey, "options.bracket_size",
            _ => CSVM.Utils.BracketScaleSetting.Lookup.Detail(false),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.BracketScaleSetting.Labels,
            c => c.At(CSVM.Utils.BracketScaleSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.BracketScaleSetting.Lookup, c.Offered(CSVM.Utils.BracketScaleSetting.Lookup)[i])),
        new(KeepCameraZoomKey, "options.keep_zoom",
            _ => Lines.Text("options.keep_zoom_detail"),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.KeepCameraZoomOn ? 1 : 0,
            (c, i) => c.KeepCameraZoom = i == 1),
        new(FlagMarksKey, "options.flag_markers",
            _ => CSVM.Utils.FlagMarksSetting.Lookup.Detail(false),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.At(CSVM.Utils.FlagMarksSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.FlagMarksSetting.Lookup, c.Offered(CSVM.Utils.FlagMarksSetting.Lookup)[i])),
        new(ReduceFlashingKey, "options.reduce_flashing",
            _ => CSVM.Utils.ReduceFlashingSetting.Lookup.Detail(false),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.At(CSVM.Utils.ReduceFlashingSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.ReduceFlashingSetting.Lookup, c.Offered(CSVM.Utils.ReduceFlashingSetting.Lookup)[i])),
        new(HeadTrackingKey, "options.head_tracking",
            _ => CSVM.Utils.HeadTrackingSetting.Lookup.Detail(false),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.At(CSVM.Utils.HeadTrackingSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.HeadTrackingSetting.Lookup, c.Offered(CSVM.Utils.HeadTrackingSetting.Lookup)[i])),
        new(OthersDecalsKey, "options.others_decals",
            _ => CSVM.Utils.OthersDecalsSetting.Lookup.Detail(false),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.At(CSVM.Utils.OthersDecalsSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.OthersDecalsSetting.Lookup, c.Offered(CSVM.Utils.OthersDecalsSetting.Lookup)[i])),
        new(PilotStatsKey, "options.pilot_stats",
            _ => CSVM.Utils.PilotStatsSetting.Lookup.Detail(false),
            OriginalRowKind.Radio, _ => SwitchWords,
            c => c.At(CSVM.Utils.PilotStatsSetting.Lookup),
            (c, i) => c.Pick(CSVM.Utils.PilotStatsSetting.Lookup, c.Offered(CSVM.Utils.PilotStatsSetting.Lookup)[i])),
        new(SubtitlesKey, "options.subtitles",
            _ => Lines.Text("options.subtitles_detail"),
            OriginalRowKind.Dropdown, _ => CSVM.Utils.SubtitlesSetting.Labels(),
            c => DisplaySettingRows.WordIndex(CSVM.Utils.SubtitlesSetting.Words, c.Subtitles, CSVM.Utils.SubtitlesSetting.Default),
            (c, i) => c.Subtitles = CSVM.Utils.SubtitlesSetting.Words[Math.Clamp(i, 0, CSVM.Utils.SubtitlesSetting.Words.Count - 1)]),
        new(ModFolderKey, "options.mod_folder", ModFolderDescription,
            OriginalRowKind.Dropdown, ModFolderWords,
            c => c.ModFolder is { } folder ? 1 + IndexOfFolder(c.ModFolders, folder) : 0,
            (c, i) => c.ModFolder = i <= 0 ? null : c.ModFolders[Math.Min(i, c.ModFolders.Count) - 1]),
    };

    // The page without the Subtitles row, which a launch with no subtitle table has nothing to set.
    private static readonly GameOption[] NoSubtitles = AllOptions.Where(o => o.Key != SubtitlesKey).ToArray();

    private readonly OriginalOptionsChrome _chrome;
    private readonly IOriginalScreenHost _host;
    private readonly IOriginalOptionsForm _form;

    // The form's staged settings, shared with the other two settings pages.
    private readonly OptionsChoices _choices;

    private string? _open;
    private bool _folderAsked;
    private bool _editAsked;
    private int _listTop;
    // The first option row the window shows.
    private int _top;

    internal OriginalGameOptionsPage(OriginalOptionsChrome chrome, IOriginalOptionsForm form, OptionsChoices choices)
    {
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _form = form ?? throw new ArgumentNullException(nameof(form));
        _choices = choices ?? throw new ArgumentNullException(nameof(choices));
        _host = chrome.Host;
    }

    /// <summary>The Modding Folder list's last item, which asks for the folder picker rather than
    /// naming a folder. No sideways step lands on it.</summary>
    public static string ChooseFolderWord => Lines.Text("options.choose_folder");

    /// <summary>The HUD Layout list's last item, which opens the layout editor rather than naming a
    /// layout. No sideways step lands on it.</summary>
    public static string EditLayoutWord => Lines.Text("options.edit_hud_layout");

    /// <summary>The page's open option list's key, or null when none is open.</summary>
    public string? OpenOption => _open;

    /// <summary>The first option row the window shows, 0 with Difficulty on top.</summary>
    public int Top => _top;

    /// <summary>The difficulty tier (<see cref="CSVM.Flight.Hangar.Difficulty"/>) the page would
    /// apply.</summary>
    public int DifficultyChoice => _choices.Difficulty;

    /// <summary>The targeting setting the page would apply, or null while nothing has been saved
    /// and no row has been touched.</summary>
    public bool? NearestAfterKillChoice => _choices.NearestAfterKill;

    /// <summary>The haptics setting the page would apply, or null while nothing has been saved and
    /// no row has been touched.</summary>
    public bool? RumbleChoice => _choices.Rumble;

    /// <summary>The opening view the page would apply, a
    /// <see cref="CSVM.Flight.Airframe.PilotView.Name"/> word, or null while nothing has been saved and
    /// no row has been touched.</summary>
    public string? DefaultViewChoice => _choices.DefaultView;

    /// <summary>The automatic head turn the page would apply. It is null while nothing has been
    /// saved and no row has been touched, which leaves the config key deciding.</summary>
    public bool? AutoHeadTurnChoice => _choices.AutoHeadTurn;

    /// <summary>The aim assist word the page would apply, null while never set.</summary>
    public string? AimAssistChoice => _choices.AimAssist;

    /// <summary>The staged zeppelin guns word, null while never set.</summary>
    public string? ZeppelinGunsChoice => _choices.ZeppelinGuns;

    /// <summary>The lead marker the page would apply, null while never set.</summary>
    public bool? LeadMarkerChoice => _choices.LeadMarker;

    /// <summary>The throttle plate the page would apply, null while never set.</summary>
    public bool? ThrottlePlateChoice => _choices.ThrottlePlate;

    /// <summary>The HUD mode word the page would apply, null while never set.</summary>
    public string? HudModeChoice => _choices.HudMode;

    /// <summary>The HUD layout word the page would apply, null while never set.</summary>
    public string? HudLayoutChoice => _choices.HudLayout;

    /// <summary>The Keep Camera Zoom switch the page would apply, null while never set.</summary>
    public bool? KeepCameraZoomChoice => _choices.KeepCameraZoom;

    /// <summary>The subtitle word the page would apply, null while never set.</summary>
    public string? SubtitlesChoice => _choices.Subtitles;

    /// <summary>The modding folder the page would apply, null for none.</summary>
    public string? ModFolderChoice => _choices.ModFolder;

    OriginalScreen IOriginalOptionsPage.Screen => OriginalScreen.GameOptions;

    string IOriginalOptionsPage.AcceptKey => AcceptKey;

    string IOriginalOptionsPage.CancelKey => CancelKey;

    // The checkbox's two words, in the order its eight-frame strip reads them: index 0 unchecked,
    // index 1 checked. Only the page with no section draws them, as a text button's label.
    private static IReadOnlyList<string> SwitchWords => Lines.Texts("options.switch_off", "options.switch_on");

    // The Default View dropdown's own three items, the words and the order the original's list
    // carries. They come from CSVM.Flight.Airframe.PilotView.Selectable and .Label, decoded from uiData 2127
    // in crimson.exe (docs/org/menu-inventory.md holds the addresses).
    private static string[] DefaultViewWords => new[]
    {
        CSVM.Flight.Airframe.PilotView.Label(CSVM.Flight.Airframe.PilotView.Selectable[0]),
        CSVM.Flight.Airframe.PilotView.Label(CSVM.Flight.Airframe.PilotView.Selectable[1]),
        CSVM.Flight.Airframe.PilotView.Label(CSVM.Flight.Airframe.PilotView.Selectable[2]),
    };

    // The three IDS_DIFFICULTY rows as the campaign selector labels them.
    private static string[] DifficultyWords => new[]
    {
        CSVM.Flight.Hangar.Difficulty.Label(CSVM.Flight.Hangar.Difficulty.Normal),
        CSVM.Flight.Hangar.Difficulty.Label(CSVM.Flight.Hangar.Difficulty.Hard),
        CSVM.Flight.Hangar.Difficulty.Label(CSVM.Flight.Hangar.Difficulty.Hardest),
    };

    // The options the page offers this launch.
    private static GameOption[] Options => CSVM.Extraction.Subtitles.Current.Count > 0 ? AllOptions : NoSubtitles;

    // The furthest the window scrolls, which puts the last option on its bottom row.
    private static int LastTop => Math.Max(0, Options.Length - WindowRows);

    // The options the window shows now, top to bottom.
    private IReadOnlyList<GameOption> Shown => Options.Skip(_top).Take(WindowRows).ToArray();

    /// <summary>The word the page would apply for a registered <paramref name="setting"/>, null while
    /// never set.</summary>
    public string? Choice(CSVM.Utils.WordSetting setting) => _choices.Words[setting];

    /// <summary>Opens the page on the saved options with its first row focused. The hub's GAME
    /// OPTIONS door and the screenshot aid both go through it. The page is a form, not a list. It
    /// opens on its first option rather than where the cursor last stood.</summary>
    public void Open()
    {
        _open = null;
        _listTop = 0;
        _top = 0;
        _host.Open(OriginalScreen.GameOptions);
        _host.FocusedRow = -1;
    }

    /// <summary>Whether <see cref="ChooseFolderWord"/> was picked since the last call, which the
    /// presentation answers with its folder dialog.</summary>
    public bool TakeFolderRequest()
    {
        bool asked = _folderAsked;
        _folderAsked = false;
        return asked;
    }

    /// <summary>Whether <see cref="EditLayoutWord"/> was picked since the last call, which the host
    /// answers with the HUD layout editor. The pick stages nothing: a cancelled edit leaves the row as
    /// it stood.</summary>
    public bool TakeEditRequest()
    {
        bool asked = _editAsked;
        _editAsked = false;
        return asked;
    }

    /// <summary>Stages Custom on the HUD Layout row, the host's answer to a saved edit, so an accept
    /// afterwards keeps the layout the editor saved.</summary>
    public void TakeSavedCustom() => _choices.HudLayout = HudLayoutSetting.WordOf(HudLayoutKind.Custom);

    /// <summary>The apply exit carrying every staged setting, as ACCEPT CHANGES would leave with it. The
    /// pause's options apply it before the editor takes the screen, so no staged edit is lost.</summary>
    public OptionsApplyExit Staged() => _form.Apply();

    /// <summary>Stages the folder the dialog chose and offers it from then on. Returns a warning
    /// when it holds no unzbd output CSVM reads, the folder taken all the same.</summary>
    public string? TakeFolder(string folder)
    {
        var mods = new Spec.ModdingFolder(folder);
        _choices.PickModFolder(mods.Root);
        return mods.HoldsAny()
            ? null
            : Lines.Format("options.mod_folder_empty", mods.Root);
    }

    /// <summary>Opens the page with one named row focused rather than its first, the screenshot
    /// aid's way onto a row under the window. That row scrolls into view.</summary>
    public void OpenOn(string key)
    {
        Open();
        _top = Math.Clamp(IndexOf(key) - WindowRows + 1, 0, LastTop);
        _host.FocusKey(key);
    }

    // The rows. An open list's items stand alone while one is open. Otherwise the option controls
    // stand at their authored rows with the two plaques under them, all one column. Without the
    // section the controls stand as text buttons so the page is still walkable.
    void IOriginalOptionsPage.BuildRows(List<OriginalRow> rows)
    {
        var screen = _chrome.Layout.Screen(Section);
        if (screen == null)
        {
            for (int i = 0; i < Options.Length; i++)
            {
                var option = Options[i];
                rows.Add(_host.PlaqueRow(option.Key, option.Words(_choices)[option.Read(_choices)], i, true, 0));
            }

            _chrome.AddFallbackPlaques(rows, AcceptKey, CancelKey, Options.Length);
            return;
        }

        if (OpenDrop() is { } drop)
        {
            _listTop = OriginalOptionsChrome.DropListTop(drop, _listTop, _host.FocusedRow);
            _chrome.AddDropListRows(drop, _listTop, rows);
            return;
        }

        BuildControls(screen, ReadShape(screen), rows);
    }

    // The page's lists for the pointer: an open option list alone, and only once it outruns the
    // authored window. Otherwise the option rows' window, which the wheel and a walk off its end scroll.
    void IOriginalOptionsPage.Lists(List<OriginalList> lists)
    {
        if (OpenDrop() is { } drop)
        {
            if (_chrome.DropListWindow(drop, _listTop) is { } window)
            {
                lists.Add(new OriginalList(drop.Key, window, top => _listTop = _chrome.ScrollDropList(drop, top)));
            }

            return;
        }

        if (_chrome.Layout.Screen(Section) is { } screen)
        {
            lists.Add(new OriginalList(WindowKey, RowWindow(screen, ReadShape(screen)), line => _top = Math.Clamp(line, 0, LastTop)));
        }
    }

    // A sideways step on a focused option picks the next value with wrap, as the hangar's and the
    // Instant Action screen's dropdowns do. False on anything else, so the step moves the focus.
    bool IOriginalOptionsPage.StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        if (focus < 0 || focus >= rows.Count || OptionFor(rows[focus].Key) is not { } option)
        {
            return false;
        }

        int count = option.Words(_choices).Count;
        option.Write(_choices, ((option.Read(_choices) + direction) % count + count) % count);
        _host.FocusKey(option.Key);
        return true;
    }

    bool IOriginalOptionsPage.CloseDropdown() => CloseDropdown();

    // What a press does. A list item picks and closes, a dropdown opens its list, a checkbox flips,
    // and the window's own arrows scroll it a row.
    MenuExit? IOriginalOptionsPage.Activate(OriginalRow row)
    {
        if (row.Key.StartsWith(WindowKey + ":", StringComparison.Ordinal))
        {
            _top = Math.Clamp(_top + (row.Key.EndsWith(OriginalDropLists.UpSuffix, StringComparison.Ordinal) ? -1 : 1), 0, LastTop);
            return null;
        }

        int colon = row.Key.IndexOf(':');
        if (colon > 0 && OptionFor(row.Key[..colon]) is { } picked)
        {
            string suffix = row.Key[(colon + 1)..];
            if (suffix is OriginalDropLists.UpSuffix or OriginalDropLists.DownSuffix)
            {
                if (OpenDrop() is { } open)
                {
                    _listTop = _chrome.ScrollDropList(open, _listTop + (suffix == OriginalDropLists.UpSuffix ? -1 : 1));
                }

                return null;
            }

            int item = int.Parse(suffix, CultureInfo.InvariantCulture);
            if (picked.Key == ModFolderKey && item == picked.Words(_choices).Count)
            {
                _folderAsked = true;
            }
            else if (picked.Key == HudLayoutKey && item == picked.Words(_choices).Count)
            {
                _editAsked = true;
            }
            else
            {
                picked.Write(_choices, item);
            }

            _open = null;
            _host.FocusKey(picked.Key);
            return null;
        }

        if (OptionFor(row.Key) is not { } option)
        {
            return null;
        }

        if (option.Kind == OriginalRowKind.Dropdown && _chrome.Layout.Screen(Section) != null)
        {
            _open = option.Key;
            _listTop = 0;
            _host.FocusedRow = Math.Max(0, option.Read(_choices));
            return null;
        }

        option.Write(_choices, (option.Read(_choices) + 1) % option.Words(_choices).Count);
        return null;
    }

    MenuExit? IOriginalOptionsPage.Accept() => _form.Apply();

    void IOriginalOptionsPage.Cancel() => _form.Leave();

    // An open list closes first, then the page leaves the way CANCEL CHANGES does.
    // GO_B_CANCELCHANGES is the declining answer the layout gives the page.
    void IOriginalOptionsPage.Back()
    {
        if (!CloseDropdown())
        {
            _form.Leave();
        }
    }

    // The plate, the title, each option's title and description, the controls and an open list as
    // the overlay. ⚠ Keep the plate in the backdrop, never among the pictures. A board draws its
    // fills between the two layers, so a plate there buries every focus mark the rows compose.
    void IOriginalOptionsPage.Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        var screen = _chrome.Layout.Screen(Section);
        if (screen == null)
        {
            _host.ComposePlainPage("GAME OPTIONS", rows, focus, layers);
            return;
        }

        var shape = ReadShape(screen);
        ComposePlate(screen, shape.ExtraRows, layers.Backdrop);
        _chrome.ComposePageTitle(screen, "GO_T_TITLE", "GAME OPTIONS", layers.Lines);
        var bar = Bar(screen, shape);
        // A window that scrolls keeps its descriptions short of the bar, as the VIDEO page's do.
        float descWidth = bar.Window.Scrolls ? Math.Min(shape.DescWidth, bar.Window.ThumbX - BarGap - shape.DescX) : shape.DescWidth;
        var shown = Shown;
        for (int i = 0; i < shown.Count; i++)
        {
            var option = shown[i];
            layers.Lines.Add(new BoardLine(option.Title, shape.TitleX, shape.TitleYFor(i, option.Kind),
                shape.TitleWidthFor(option.Kind), OriginalOptionsChrome.TitleFont, BoardInk.Row));
            layers.Lines.Add(new BoardLine(option.Description(this), shape.DescX, shape.DescY(i), descWidth,
                OriginalOptionsChrome.DescriptionFont, BoardInk.Row));
        }

        // With a list open the page under it is drawn from the closed controls with the open one
        // focused. The items become the overlay, as the Instant Action screen's own list does.
        IReadOnlyList<OriginalRow> controls = rows;
        int controlFocus = focus;
        int controlPressed = _host.PressedRow;
        if (_open != null)
        {
            var closed = new List<OriginalRow>();
            BuildControls(screen, shape, closed);
            controls = closed;
            controlFocus = IndexOf(_open);
            controlPressed = -1;
        }

        _chrome.ComposeControls(controls, controlFocus, controlPressed, key => OptionFor(key)?.Read(_choices) == 1, layers);
        if (bar.Window.Scrolls && bar.Thumb != null)
        {
            layers.Pictures.Add(new BoardPicture(bar.Thumb, bar.Window.ThumbX, bar.Window.ThumbY, Height: bar.Window.ThumbHeight));
        }

        if (OpenDrop() is { } drop && rows.Count > 0)
        {
            layers.Overlays.Add(_chrome.ComposeOptionList(drop, _listTop, rows, focus));
        }
    }

    // Off, then each offered folder by its own name; the description names the whole path.
    private static IReadOnlyList<string> ModFolderWords(OptionsChoices choices) =>
        new[] { Lines.Text("settings.off") }.Concat(choices.ModFolders.Select(f => System.IO.Path.GetFileName(f) is { Length: > 0 } name ? name : f)).ToArray();

    // The folder's whole path, and that a change waits for the next start, the game data being read once.
    private static string ModFolderDescription(OriginalGameOptionsPage page) => page.ModFolderChoice is { } folder
        ? Lines.Format("options.mod_folder_next", folder)
        : Lines.Text("options.mod_folder_detail");

    private static int IndexOfFolder(IReadOnlyList<string> folders, string folder)
    {
        for (int i = 0; i < folders.Count; i++)
        {
            if (string.Equals(folders[i], folder, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }

    // Where a view stands in the Default View dropdown's own list.
    private static int IndexOfView(CSVM.Flight.Airframe.PilotViewMode mode)
    {
        for (int i = 0; i < CSVM.Flight.Airframe.PilotView.Selectable.Count; i++)
        {
            if (CSVM.Flight.Airframe.PilotView.Selectable[i] == mode)
            {
                return i;
            }
        }

        return 0;
    }

    // Where each row's own line falls on the plate, or null where the rows do not fit its bands. A
    // dropdown takes a band to itself, its open list standing under the box. The checkbox rows take
    // the bands left over, paired from the top of their run where they outnumber the bands. The
    // bottom band then keeps one row, its description clear of the plaques under it. A pair's upper
    // row stands at its band's own top, inset above the authored line. The lower one stands a
    // checkbox below it, the only way two boxes fit a band drawn for one.
    private static float[]? BandedLines(IReadOnlyList<GameOption> shown, float firstY, float pitch, float inset, float checkHeight, int bands)
    {
        int drops = 0;
        foreach (var option in shown)
        {
            drops += option.Kind == OriginalRowKind.Dropdown ? 1 : 0;
        }

        int spare = bands - drops;
        if (spare < 1 || shown.Count - drops > 2 * spare)
        {
            return null;
        }

        var lines = new float[shown.Count];
        int pairs = Math.Max(0, shown.Count - drops - spare);
        int band = -1;
        int held = 0;
        int allow = 0;
        for (int i = 0; i < shown.Count; i++)
        {
            bool drop = shown[i].Kind == OriginalRowKind.Dropdown;
            if (drop || held >= allow)
            {
                band++;
                held = 0;
                allow = !drop && pairs > 0 ? 2 : 1;
                pairs -= allow == 2 ? 1 : 0;
            }

            if (band >= bands)
            {
                return null;
            }

            float line = firstY + (band * pitch);
            lines[i] = allow == 1 ? line : line - inset + (held * checkHeight);
            held++;
        }

        return lines;
    }

    // The first authored row's own inset from the top of its band, measured off the plate. The head
    // crop ends one band below that band's own top, so the band opens at the plate's corner plus the
    // difference. Clamped at zero, a layout standing its first row above its own plate stating
    // nothing about where a band opens.
    private static float BandInset(MenuLayoutScreen screen, float firstY) =>
        screen.Widget("GO_BACKGROUND") is { } plate
            ? Math.Max(0f, firstY - plate.Int("Y") - (PlateBandY - PlateBandHeight))
            : BandInsetFallback;

    // The rows one under another at a single pitch, the placement a page falls back to when its rows
    // outrun the plate's bands.
    private static float[] TightLines(int count, float firstY, float pitch)
    {
        var lines = new float[count];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = firstY + (i * pitch);
        }

        return lines;
    }

    // Whether every row's reach stops above the moved plaque line. ⚠ Never draw a row over the
    // button: the press regions would overlap and one pointer press would land on two rows.
    private static bool LinesClearThePlaques(float[] lines, float below, MenuLayoutWidget? accept, float plaqueDy)
    {
        if (accept == null)
        {
            return true;
        }

        float limit = accept.Int("Y") + plaqueDy;
        foreach (float line in lines)
        {
            if (line + below > limit)
            {
                return false;
            }
        }

        return true;
    }

    // The authored section carries three rows and this page holds more. The plate grows a whole
    // band per extra row and takes the plaques down with it. The authored pitch stands for as many
    // rows as the canvas holds bands. Past that the rows tighten into the space between the first
    // line and the moved button. Here below is how far a row reaches under its own line, plaqueDy
    // how far the growth took the button down.
    private static float FitPitch(int count, float authored, float firstY, float below, MenuLayoutWidget? accept, float plaqueDy)
    {
        if (accept == null || count < 2)
        {
            return authored;
        }

        // Floored to a whole point: the authored pitches are integers and a fractional one would put
        // every row below the first on a half pixel.
        float fit = MathF.Floor((accept.Int("Y") + plaqueDy - firstY - below) / (count - 1));
        return fit > 0f && fit < authored ? fit : authored;
    }

    private static int IndexOf(string key)
    {
        for (int i = 0; i < Options.Length; i++)
        {
            if (Options[i].Key == key)
            {
                return i;
            }
        }

        return -1;
    }

    private static GameOption? OptionFor(string key)
    {
        int at = IndexOf(key);
        return at >= 0 ? Options[at] : null;
    }

    private bool CloseDropdown()
    {
        if (_open == null)
        {
            return false;
        }

        string key = _open;
        _open = null;
        _host.FocusKey(key);
        return true;
    }

    // The open option's list, or null while none is open. It is that option's words under the
    // authored dropdown's box on its own row, windowed by the TotalDisplayed the section authors.
    private OpenDropList? OpenDrop()
    {
        if (_open is not { } key || _chrome.Layout.Screen(Section) is not { } screen
            || OptionFor(key) is not { } open)
        {
            return null;
        }

        // The Modding Folder list ends in the picker's item and the HUD Layout list in the editor's,
        // which only the open list offers.
        var words = key switch
        {
            ModFolderKey => open.Words(_choices).Append(ChooseFolderWord).ToArray(),
            HudLayoutKey => open.Words(_choices).Append(EditLayoutWord).ToArray(),
            _ => open.Words(_choices),
        };
        return OriginalOptionsChrome.DropList(key, screen.Widget(DropKey), words,
            ReadShape(screen).DropBoxFor(IndexOf(key) - _top));
    }

    // Every option keeps its index in walk order. One outside the window stands at the window's
    // nearer end, unseen, unhit and never a stop, as the VIDEO page's scrolled-out rows do.
    private void BuildControls(MenuLayoutScreen screen, GameOptionsShape shape, List<OriginalRow> rows)
    {
        for (int i = 0; i < Options.Length; i++)
        {
            var option = Options[i];
            int line = i - _top;
            bool visible = line >= 0 && line < shape.Lines.Count;
            line = Math.Clamp(line, 0, shape.Lines.Count - 1);
            if (option.Kind == OriginalRowKind.Dropdown)
            {
                var box = shape.DropBoxFor(line);
                rows.Add(new OriginalRow(option.Key, option.Words(_choices)[option.Read(_choices)], OriginalRowKind.Dropdown,
                    box.X, box.Y, box.Width, box.Height, true, 0, shape.Arrow, visible));
                continue;
            }

            var size = _chrome.StripSize(shape.Box, OriginalOptionsChrome.FallbackCheckSize, OriginalOptionsChrome.FallbackCheckSize);
            rows.Add(new OriginalRow(option.Key, string.Empty, OriginalRowKind.Radio,
                shape.TitleX + shape.CheckDx, shape.RowY(line) + shape.CheckDy, size.Width, size.Height, true, 0, shape.Box,
                visible));
        }

        _chrome.AddPlaques(screen, rows, AcceptKey, CancelKey, shape.PlaqueDy);
        var bar = Bar(screen, shape);
        if (!bar.Window.Scrolls)
        {
            return;
        }

        var window = bar.Window;
        rows.Add(new OriginalRow(WindowKey + ":" + OriginalDropLists.UpSuffix, string.Empty, OriginalRowKind.Button,
            window.ThumbX, window.Y, bar.UpSize.Width, bar.UpSize.Height, _top > 0, 0, bar.Up));
        rows.Add(new OriginalRow(WindowKey + ":" + OriginalDropLists.DownSuffix, string.Empty, OriginalRowKind.Button,
            window.ThumbX, window.TrackTop + window.TrackHeight, bar.DownSize.Width, bar.DownSize.Height,
            _top < LastTop, 0, bar.Down));
    }

    // The option rows' window and its scroll column, built as the VIDEO page builds its own. The
    // dropdown's arrows stand at its two ends and its thumb on the track between, right-aligned on
    // the description column's edge. The window spans the shown rows from the first line to the last reach.
    private GameOptionsBar Bar(MenuLayoutScreen screen, GameOptionsShape shape)
    {
        var art = screen.Widget(DropKey)?.Art ?? Array.Empty<string>();
        var up = OriginalOptionsChrome.StripArt(art, 1);
        var down = OriginalOptionsChrome.StripArt(art, 2);
        var thumb = OriginalOptionsChrome.StripArt(art, 0, 1);
        var upSize = _chrome.StripSize(up, BarWidth, BarArrowHeight);
        var downSize = _chrome.StripSize(down, BarWidth, BarArrowHeight);
        var thumbSize = _chrome.StripSize(thumb, upSize.Width, BarArrowHeight);
        float top = shape.Lines.Min();
        float bottom = shape.Lines.Max() + Math.Max(shape.DropDy + shape.ItemHeight, shape.CheckDy + shape.CheckHeight);
        float x = shape.DescX + shape.DescWidth - upSize.Width;
        float trackTop = top + upSize.Height;
        float trackHeight = bottom - top - upSize.Height - downSize.Height;
        int shown = Math.Min(Options.Length, WindowRows);
        float thumbHeight = ListWindow.ThumbHeightFor(trackHeight, shown, Options.Length, thumbSize.Height);
        var window = new ListWindow(shape.TitleX, top, x + upSize.Width - shape.TitleX, bottom - top,
            x, ListWindow.ThumbYFor(trackTop, trackHeight, thumbHeight, _top, LastTop), thumbSize.Width, thumbHeight,
            trackTop, trackHeight, Options.Length, shown, _top);
        return new GameOptionsBar(window, up, upSize, down, downSize, thumb);
    }

    private ListWindow RowWindow(MenuLayoutScreen screen, GameOptionsShape shape) => Bar(screen, shape).Window;

    // The page's row shape off the section's own widgets, each number falling back to the authored
    // one when the row is not there. It is the title column, the first row's line and the pitch
    // between the authored rows. The dropdown box, the checkbox's offset from its row and the
    // description column follow.
    private GameOptionsShape ReadShape(MenuLayoutScreen screen)
    {
        var first = screen.Widget("GO_T_DIFFTITLE");
        var second = screen.Widget("GO_T_VIEWTITLE");
        var third = screen.Widget("GO_T_HEADTITLE");
        var drop = screen.Widget(DropKey);
        var box = screen.Widget("GO_B_HEADTURN");
        var description = screen.Widget("GO_T_DIFFDESC");
        float titleX = first?.Int("X", (int)TitleX) ?? TitleX;
        float firstY = first?.Int("Y", (int)FirstY) ?? FirstY;
        float pitch = first != null && second != null ? second.Int("Y") - first.Int("Y") : Pitch;
        float descDy = description != null ? description.Int("Y") - firstY : DescDy;
        float dropDy = drop != null ? drop.Int("Y") - firstY : DropDy;
        float dropHeight = drop?.Int("ItemHeight", (int)ItemHeight) ?? ItemHeight;
        var checkArt = box != null ? OriginalOptionsChrome.StripArt(box.Art, 0, box.Frames) : null;
        float checkDy = box != null && third != null ? box.Int("Y") - third.Int("Y") : CheckDy;
        float checkHeight = _chrome.StripSize(checkArt, OriginalOptionsChrome.FallbackCheckSize, OriginalOptionsChrome.FallbackCheckSize).Height;
        float below = Math.Max(descDy + OriginalOptionsChrome.DescriptionFont,
            Math.Max(dropDy + dropHeight, checkDy + checkHeight));
        int extraRows = ExtraRows(screen);
        float plaqueDy = extraRows * PlateBandHeight;
        var accept = screen.Widget(AcceptKey);
        pitch = pitch > 0f ? pitch : Pitch;
        var shown = Shown;
        var lines = BandedLines(shown, firstY, pitch, BandInset(screen, firstY), checkHeight, AuthoredRows + extraRows);
        if (lines == null || !LinesClearThePlaques(lines, below, accept, plaqueDy))
        {
            lines = TightLines(shown.Count, firstY, FitPitch(shown.Count, pitch, firstY, below, accept, plaqueDy));
        }

        return new GameOptionsShape(
            titleX,
            first?.Int("Width", (int)TitleWidth) ?? TitleWidth,
            third?.Int("Width", (int)CheckTitleWidth) ?? CheckTitleWidth,
            firstY,
            lines,
            drop?.Int("X", (int)DropX) ?? DropX,
            dropDy,
            drop?.Int("Width", (int)DropWidth) ?? DropWidth,
            dropHeight,
            box != null ? box.Int("X") - titleX : CheckDx,
            checkDy,
            checkHeight,
            description?.Int("X", (int)DescX) ?? DescX,
            descDy,
            description?.Int("Width", (int)DescWidth) ?? DescWidth,
            OriginalOptionsChrome.StripArt(drop?.Art ?? Array.Empty<string>(), 4),
            checkArt,
            extraRows);
    }

    // The plate grows by whole bands of its own art rather than stretching. A page with more rows
    // than the section authors still stands on art at its authored scale. The pieces are the head
    // above the band, that band once per row, then the tail below it. An extraRows of 0 draws the
    // one authored picture and nothing else.
    // ⚠ The band is the art's, not the row pitch a layout reads. The seams are chosen against the
    // bitmap's own gaps, so a section authoring another pitch still repeats these 62 pixels.
    private void ComposePlate(MenuLayoutScreen screen, int extraRows, List<BoardPicture> backdrop)
    {
        if (screen.Widget("GO_BACKGROUND") is not { Art.Count: > 0 } plate)
        {
            return;
        }

        var art = new BoardArt(BoardArtLibrary.Ui, plate.Art[0], Math.Max(1, plate.Frames));
        float x = plate.Int("X");
        float y = plate.Int("Y");
        if (extraRows <= 0 || _host.Measure(plate.Art[0]) is not { } size)
        {
            backdrop.Add(new BoardPicture(art, x, y));
            return;
        }

        backdrop.Add(new BoardPicture(art, x, y, Crop: new BoardCrop(0f, 0f, size.Width, PlateBandY)));
        for (int i = 0; i <= extraRows; i++)
        {
            backdrop.Add(new BoardPicture(art, x, y + PlateBandY + (i * PlateBandHeight),
                Crop: new BoardCrop(0f, PlateBandY, size.Width, PlateBandHeight)));
        }

        float below = PlateBandY + PlateBandHeight;
        backdrop.Add(new BoardPicture(art, x, y + below + (extraRows * PlateBandHeight),
            Crop: new BoardCrop(0f, below, size.Width, size.Height - below)));
    }

    // How many whole bands the plate grows by, one per row past the three the section authors. The
    // count is capped at what the authored canvas still holds under the plate's own corner. A grown
    // plate that ran off the canvas would put its bottom band and the two plaques on it out of
    // sight. The rows past the cap tighten instead (FitPitch).
    private int ExtraRows(MenuLayoutScreen screen)
    {
        int wanted = Math.Max(0, Math.Min(Options.Length, WindowRows) - AuthoredRows);
        if (wanted == 0 || screen.Widget("GO_BACKGROUND") is not { Art.Count: > 0 } plate
            || _host.Measure(plate.Art[0]) is not { } size)
        {
            return 0;
        }

        int room = (int)Math.Floor(
            (BoardFit.AuthoredHeight - plate.Int("Y") - size.Height) / (float)PlateBandHeight);
        return Math.Clamp(room, 0, wanted);
    }

    // One option of the page. It carries its title and its description, read off the page since a
    // row can say something about its saved state. The control it takes, the words of the store
    // field it shows, and how that field is read and written follow.
    // The option rows' window as the pointer reads it, with its two arrows' art and sizes and the thumb.
    private sealed record GameOptionsBar(
        ListWindow Window, BoardArt? Up, (float Width, float Height) UpSize,
        BoardArt? Down, (float Width, float Height) DownSize, BoardArt? Thumb);

    private sealed record GameOption(
        string Key, string TitleLine, Func<OriginalGameOptionsPage, string> Description, OriginalRowKind Kind,
        Func<OptionsChoices, IReadOnlyList<string>> Words,
        Func<OptionsChoices, int> Read, Action<OptionsChoices, int> Write)
    {
        public string Title => Lines.Text(TitleLine);
    }

    // The page's row shape in authored pixels, every number off the section's own widgets. It is
    // the title column, the first row's line and every row's own line. The dropdown box, the
    // checkbox's offset from its row and its own height, the description column and the two
    // controls' strips follow.
    private sealed record GameOptionsShape(
        float TitleX, float TitleWidth, float CheckTitleWidth, float FirstY, IReadOnlyList<float> Lines,
        float DropX, float DropDy, float DropWidth, float ItemHeight,
        float CheckDx, float CheckDy, float CheckHeight, float DescX, float DescDy, float DescWidth,
        BoardArt? Arrow, BoardArt? Box, int ExtraRows)
    {
        // How far the plate's growth took the two plaques and everything else standing on its
        // bottom band down from their authored line.
        public float PlaqueDy => ExtraRows * PlateBandHeight;

        public float RowY(int row) => Lines[Math.Clamp(row, 0, Lines.Count - 1)];

        // Where a row's description stands in the column beside it. That column is one window rather
        // than a row of panels. The paragraphs are spread evenly from the first row's line to the last
        // row's, not crowded where two rows share a band. Each still stands beside its own control.
        // With every row on a band of its own this is the authored offset again.
        public float DescY(int row)
        {
            float first = RowY(0) + DescDy;
            float last = RowY(Lines.Count - 1) + DescDy;
            return Lines.Count < 2
                ? first
                : MathF.Floor(first + ((last - first) * Math.Clamp(row, 0, Lines.Count - 1) / (Lines.Count - 1)));
        }

        // Where a row's own words stand. A dropdown row's title keeps the row's line, its box
        // opening under it. A checkbox row's title stands on its box's centre line instead, the box
        // being taller than the face and standing beside the words. That is what the VIDEO section
        // authors for the same pair, its clutter title seven pixels under a 29-pixel box against a
        // 14-pixel face. A line is drawn from the top of its own em box, so half the difference
        // between the two centres it.
        public float TitleYFor(int row, OriginalRowKind kind) =>
            kind == OriginalRowKind.Radio
                ? RowY(row) + CheckDy + MathF.Floor((CheckHeight - OriginalOptionsChrome.TitleFont) / 2f)
                : RowY(row);

        // A checkbox row takes the head-turn row's own narrower title box, which leaves the box
        // beside it clear of the words. A dropdown row takes the wide one.
        public float TitleWidthFor(OriginalRowKind kind) =>
            kind == OriginalRowKind.Radio ? CheckTitleWidth : TitleWidth;

        public (float X, float Y, float Width, float Height) DropBoxFor(int row) =>
            (DropX, RowY(Math.Max(0, row)) + DropDy, DropWidth, ItemHeight);
    }
}
