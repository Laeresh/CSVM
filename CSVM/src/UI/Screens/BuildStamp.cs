using System;
using System.IO;
using System.Threading.Tasks;
using CSVM.Display;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Screens;

/// <summary>
/// The build's version as <c>CSVM v&lt;version&gt;</c> in the menu's bottom-right corner. A
/// screenshot a stranger sends then carries its build, and the number is not taken for the
/// original game's own. Two mouse-only icons left of it open the logs folder and the user folder,
/// so a player filing a bug report can find the log. A line above it names a newer release when
/// <see cref="ReleaseCheck"/> found one, and opens its page on a click. Built once by
/// <see cref="CSVM.Launch.Launcher"/>, which shows it over every presentation's main menu and the
/// extraction screen, and on no other screen or in flight. The number's home: <see cref="BuildVersion"/>.
/// </summary>
public sealed partial class BuildStamp : Node
{
    /// <summary>The logs icon, PromptFont's page with a pencil (U+1F4DD). Outside the BMP, so a
    /// surrogate pair.</summary>
    public const string LogsGlyph = "\U0001F4DD";

    /// <summary>The user folder icon, PromptFont's floppy disk (U+1F4BE).</summary>
    public const string UserGlyph = "\U0001F4BE";

    // Authored against the menu's 720p chrome metrics, a footer line's size.
    private const float ReferenceFontSize = 15f;
    private const float ReferenceHeight = 720f;

    // The gap between the icons and the text at the reference height, scaled with the font.
    private const float ReferenceGapPx = 6f;

    // A margin against the screen edge rather than a scaled metric, the same choice PerfHud makes
    // for its own corner: a margin that grew with the window would drift off the corner it marks.
    private const float CornerInsetPx = 8f;

    // Dimmer than anything a player navigates by. It is there to be read back off a capture, not
    // to compete with the screen under it. An icon lights up under the pointer.
    private static readonly Color DimColour = new(0.62f, 0.66f, 0.72f, 0.75f);
    private static readonly Color LitColour = new(0.95f, 0.96f, 0.98f, 1f);
    private static readonly Color ShadowColour = new(0f, 0f, 0f, 0.7f);

    private readonly string _root;
    private readonly bool _exported;
    private CanvasLayer _layer = null!;
    private HBoxContainer _row = null!;
    private Label _label = null!;
    private int _fontSize;
    private bool _holding;
    private Task<Release?>? _check;
    private string _releaseUrl = "";

    /// <summary>A stamp whose logs icon falls back to <see cref="Log.DirectoryFor"/> over
    /// <paramref name="root"/> and <paramref name="exported"/> while no log file is open.</summary>
    public BuildStamp(string root, bool exported)
    {
        Name = "build_stamp";
        _root = root;
        _exported = exported;
    }

    /// <summary>What the release line's press says in Steam's Game Mode, which shows no browser.</summary>
    public static string ReleaseDesktopModeOnly => Lines.Text("build.desktop_only");

    /// <summary>The release line's tooltip.</summary>
    public static string ReleaseTooltip => Lines.Text("build.release");

    /// <summary>The user folder icon's tooltip.</summary>
    public static string UserTooltip => Lines.Text("build.user");

    /// <summary>The logs icon's tooltip.</summary>
    public static string LogsTooltip => Lines.Text("build.logs");

    /// <summary>Gets the folder the user icon opens, <see cref="UserData.Root"/>. It holds the
    /// settings, the bindings, the campaign profiles and the custom planes.</summary>
    public static string UserFolder => UserData.Root;

    /// <summary>Gets or sets what an icon's click runs, given the folder and its log name.
    /// <see cref="FolderOpener.Open"/> by default; a suite swaps it so no window opens.</summary>
    public Func<string, string, FolderOpenResult> Opener { get; set; } = FolderOpener.Open;

    /// <summary>Gets or sets the screen's own messagebox: it stands the words there and answers true,
    /// or false where the screen has none. <see cref="DesktopModeNotice"/> carries them then. The
    /// launcher sets it to the Original menu's warning box.</summary>
    public Func<string, bool>? Messagebox { get; set; }

    /// <summary>Gets the logs folder icon.</summary>
    public Button LogsButton { get; private set; } = null!;

    /// <summary>Gets the user folder icon.</summary>
    public Button UserButton { get; private set; } = null!;

    /// <summary>Gets the line above the version naming a newer release, hidden until
    /// a <see cref="Watch"/>ed check answers one. A click opens the release page.</summary>
    public Button ReleaseButton { get; private set; } = null!;

    /// <summary>Gets the dialog an icon or the release line raises on Game Mode's refusal where the
    /// screen has no messagebox (<see cref="FolderButtonText.DesktopModeOnly"/>).</summary>
    public AcceptDialog DesktopModeNotice { get; private set; } = null!;

    /// <summary>Gets a value indicating whether the stamp is on screen.</summary>
    public bool Shown => _layer.Visible;

    /// <summary>Gets the folder the logs icon opens: the open log file's own directory.</summary>
    public string LogsFolder => LogsFolderFor(Log.SinkPath, _root, _exported);

    /// <summary>The directory of <paramref name="sinkPath"/>, or where <see cref="Log.DirectoryFor"/>
    /// puts the log when no file is open. Pure, so both branches are assertable.</summary>
    public static string LogsFolderFor(string? sinkPath, string root, bool exported) =>
        sinkPath != null && Path.GetDirectoryName(sinkPath) is { Length: > 0 } dir ? dir : Log.DirectoryFor(root, exported);

    /// <summary>Shows the stamp while the main menu or the extraction screen is up and keeps it sized to
    /// the window. Called once a frame by the launcher, which owns both.</summary>
    public void Tick(bool shown)
    {
        if (_check is { IsCompleted: true } done)
        {
            _check = null;
            if (done.IsCompletedSuccessfully && done.Result is { } release)
            {
                ShowRelease(release);
            }
        }

        _layer.Visible = shown;
        if (!shown)
        {
            _holding = false;
            DesktopModeNotice.Hide();
            return;
        }
        int size = Mathf.RoundToInt(ReferenceFontSize * WindowScale());
        if (size != _fontSize)
        {
            _fontSize = size;
            _label.AddThemeFontSizeOverride("font_size", size);
            LogsButton.AddThemeFontSizeOverride("font_size", size);
            UserButton.AddThemeFontSizeOverride("font_size", size);
            ReleaseButton.AddThemeFontSizeOverride("font_size", size);
            _row.AddThemeConstantOverride("separation", Mathf.RoundToInt(ReferenceGapPx * size / ReferenceFontSize));
        }
    }

    /// <summary>Whether a click at <paramref name="at"/> (window pixels) belongs to an icon: the
    /// pointer is over one, or a press began on one. The launcher keeps such a click from a
    /// presentation that polls the mouse rather than taking Godot's GUI events.</summary>
    public bool HoldsPointer(Vector2 at) =>
        _layer.Visible && (_holding || LogsButton.GetGlobalRect().HasPoint(at) || UserButton.GetGlobalRect().HasPoint(at)
                           || (ReleaseButton.Visible && ReleaseButton.GetGlobalRect().HasPoint(at)));

    /// <summary>Shows <paramref name="check"/>'s answer once it arrives, polled on the frame by
    /// <see cref="Tick"/> so no node is touched off the main thread.</summary>
    public void Watch(Task<Release?> check) => _check = check;

    public override void _Ready()
    {
        // The layer sits above the boards, so the icons take their own clicks. The root and the row
        // ignore the mouse, so every other pixel still reaches the menu underneath.
        _layer = new CanvasLayer { Layer = HudLayers.BuildStamp, Visible = false };
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        // A zero-size box on the bottom-right inset, growing up and to the left by its minimum size.
        // The corner holds however wide the text and the font size make it. A hidden release line
        // takes no room, so the row sits where it would alone.
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        column.GrowHorizontal = Control.GrowDirection.Begin;
        column.GrowVertical = Control.GrowDirection.Begin;
        column.OffsetRight = -CornerInsetPx;
        column.OffsetLeft = column.OffsetRight;
        column.OffsetBottom = -CornerInsetPx;
        column.OffsetTop = column.OffsetBottom;
        _row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };

        LogsButton = Icon(LogsGlyph, "logs", LogsTooltip, () => Open(LogsFolder, "logs folder"));
        UserButton = Icon(UserGlyph, "user", UserTooltip, () => Open(UserFolder, "user folder"));
        ReleaseButton = Style(new Button { TooltipText = ReleaseTooltip, Visible = false }, OpenRelease);
        ReleaseButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;

        // Godot's own dialog, embedded in the game window as the install picker is. Its OK takes the
        // focus, so A, B and Escape reach it through Godot's GUI. ⚠ A menu that polls the pad must
        // stand still while it shows (MenuHost.Held), or the A that closes it presses a row too.
        DesktopModeNotice = new AcceptDialog { Title = "CSVM", DialogText = FolderButtonText.DesktopModeOnly };
        AddChild(DesktopModeNotice);

        // ⚠ Keep the CSVM prefix on every presentation. A bare version number in the corner of the
        // Original menu is read as the original game's own, and a bug report has to name the build.
        _label = new Label
        {
            Text = $"CSVM v{BuildVersion.Current}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The shadow carries it over the Original presentation's artwork, which is not a flat
        // backdrop.
        _label.AddThemeColorOverride("font_color", DimColour);
        _label.AddThemeColorOverride("font_shadow_color", ShadowColour);
        _label.AddThemeConstantOverride("shadow_offset_x", 1);
        _label.AddThemeConstantOverride("shadow_offset_y", 1);

        _row.AddChild(LogsButton);
        _row.AddChild(UserButton);
        _row.AddChild(_label);
        column.AddChild(ReleaseButton);
        column.AddChild(_row);
        root.AddChild(column);
        _layer.AddChild(root);
        AddChild(_layer);
    }

    // An icon's press. Only Game Mode's refusal says anything, in the screen's own messagebox where
    // it has one; a failed open is the log's.
    private void Open(string folder, string what)
    {
        if (Opener(folder, what).Outcome == FolderOpenOutcome.Refused)
        {
            RaiseDesktopModeOnly(FolderButtonText.DesktopModeOnly);
        }
    }

    // Game Mode's refusal, in the screen's messagebox where it has one, else the stamp's dialog.
    private void RaiseDesktopModeOnly(string words)
    {
        if (Messagebox?.Invoke(words) != true)
        {
            DesktopModeNotice.DialogText = words;
            DesktopModeNotice.PopupCentered();
        }
    }

    // One folder icon, a PromptFont glyph where the face loaded.
    private Button Icon(string glyph, string fallback, string tooltip, Action open)
    {
        var face = PromptFontGlyphs.Font;
        // Both characters default to emoji presentation, and Godot then draws them from a system
        // colour emoji font. The text presentation selector (U+FE0E) keeps them on PromptFont.
        var button = new Button
        {
            Text = face != null ? glyph + "︎" : fallback,
            TooltipText = tooltip,
        };
        if (face != null)
        {
            button.AddThemeFontOverride("font", face);
        }

        return Style(button, open);
    }

    // The line naming a newer release, above the version.
    private void ShowRelease(Release release)
    {
        _releaseUrl = release.Url;
        ReleaseButton.Text = Lines.Format("build.available", release.Tag);
        ReleaseButton.Visible = true;
    }

    // The release line's press. The page went through ReleaseCheck's address check. ⚠ Ask Game
    // Mode first: its shell answers Ok and no browser appears (FolderOpener).
    private void OpenRelease()
    {
        if (SteamOs.InGameMode)
        {
            Log.Info("core", $"release page {_releaseUrl} not opened: refused in Game Mode, which shows no browser");
            RaiseDesktopModeOnly(ReleaseDesktopModeOnly);
            return;
        }

        Log.Info("core", $"release page {_releaseUrl}: {FolderOpener.Shell(_releaseUrl)}");
    }

    // A flat, mouse-only button in the stamp's colours. ⚠ Keep FocusMode None. A focusable button
    // takes the focus on a click. Enter or A on the extraction screen would then press it again
    // instead of extracting, and a headset's menu would lose its row.
    private Button Style(Button button, Action open)
    {
        button.FocusMode = Control.FocusModeEnum.None;
        button.Flat = true;
        button.MouseFilter = Control.MouseFilterEnum.Stop;
        var none = new StyleBoxEmpty();
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" })
        {
            button.AddThemeStyleboxOverride(state, none);
        }

        button.AddThemeColorOverride("font_color", DimColour);
        foreach (string state in new[] { "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
        {
            button.AddThemeColorOverride(state, LitColour);
        }

        button.AddThemeColorOverride("font_outline_color", ShadowColour);
        button.AddThemeConstantOverride("outline_size", 2);
        button.Pressed += open;
        button.ButtonDown += () => _holding = true;
        button.ButtonUp += () => _holding = false;
        return button;
    }

    // The plain window-height ratio against the metrics the menu itself is authored at, floored at
    // 1: a window shorter than the reference draws the menu at 1:1 and the stamp with it.
    private float WindowScale()
    {
        float windowH = GetTree()?.Root?.Size.Y ?? ReferenceHeight;
        return Mathf.Max(1f, windowH / ReferenceHeight);
    }
}
