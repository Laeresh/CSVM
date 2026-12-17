using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The AUDIO page behind the Options hub, one page module over the decoded <c>[@Audio@]</c>
/// section. It is four slider rows over <see cref="CSVM.Utils.AudioMix"/>'s 0..100 on the
/// section's own lines. Master takes the In-Game Music row, since a slider reaching zero is that checkbox in one
/// fewer widget. A slider answers no Accept. <see cref="PreviewMix"/> is the mix the open page
/// stands at and <see cref="TakeMoved"/> the level a frame moved, the host applying and sounding
/// both. Two remake-only checkboxes stand under the levels: the sound mode and Hit Confirm
/// (<see cref="CSVM.Utils.SoundModeSetting"/>). It leaves through the form's apply exit
/// (<see cref="IOriginalOptionsForm"/>).
/// </summary>
public sealed class OriginalAudioPage : IOriginalOptionsPage
{
    /// <summary>The AUDIO page's layout section.</summary>
    public const string Section = "Audio";

    /// <summary>ACCEPT CHANGES, which leaves as the options apply carrying every choice.</summary>
    public const string AcceptKey = "AP_B_ACCEPTCHANGES";

    /// <summary>CANCEL CHANGES, back to the hub with the levels dropped.</summary>
    public const string CancelKey = "AP_B_CANCELCHANGES";

    /// <summary>The page's Master slider, the page's first row.</summary>
    public const string MasterKey = "AUDIOMASTER";

    /// <summary>The page's Music Volume slider.</summary>
    public const string MusicKey = "AUDIOMUSIC";

    /// <summary>The page's Effects Volume slider.</summary>
    public const string EffectsKey = "AUDIOEFFECTS";

    /// <summary>The page's Voice Volume slider.</summary>
    public const string VoiceKey = "AUDIOVOICE";

    /// <summary>The page's Enhanced Sound checkbox, a remake-only row: ticked is Enhanced Sound.</summary>
    public const string SoundModeKey = "SOUNDMODE";

    /// <summary>The page's Hit Confirm checkbox, a remake-only row.</summary>
    public const string HitConfirmKey = "HITCONFIRM";

    // The section's own checkbox, the In-Game Music box the Master row does not draw. The two switch
    // rows take its strip and its offset from its title.
    private const string CheckKey = "AP_B_MUSIC";

    // The page's authored row shape, used where a layout does not carry the section or one of its
    // rows. It is the title column and its box, the slider column, and the distance from a title's
    // line down to its own slider's. The description column and its width follow. Each row's own
    // line is on its table entry instead, the authored pitch being four different numbers rather
    // than one (docs/org/menu-inventory.md).
    private const float TitleX = 137f;
    private const float TitleWidth = 170f;
    private const float SliderX = 137f;
    private const float SliderOffsetFallback = 26f;
    private const float DescX = 348f;
    private const float DescWidth = 310f;

    // The switch rows' shape where the section does not state it. They are the checkbox's offset from
    // its title, the gap above and between switches, and the gap kept above a plaque.
    private const float CheckDxFallback = 122f;
    private const float SwitchGap = 4f;
    private const float PlaqueGap = 6f;

    // The aid's four levels, one per row and all distinct. A single shot then shows the thumb at
    // four places on the track rather than at the shipped default three times over.
    private const int PoseMaster = 100;
    private const int PoseMusic = 25;
    private const int PoseEffects = 60;
    private const int PoseVoice = 85;

    // The levels, in the authored order of the rows they stand on. The cursor walks the table, and
    // a form is read top to bottom. Each is a title, the authored title, control and description
    // widgets it stands on, and a description. Each also carries the authored lines those two texts
    // fall back to, and how the store field is read and written. A level is never a vocabulary
    // word, so a row reads a never-set field as the shipped default rather than as a first word.
    private static readonly AudioOption[] Options =
    {
        new(MasterKey, MenuMixLevel.Master, "options.audio_master", "AP_T_MusicTitle", null, "AP_T_MusicDesc",
            "options.audio_master_detail", 266f, 278f,
            c => c.AudioMaster ?? CSVM.Utils.AudioMix.DefaultMaster,
            (c, v) => c.AudioMaster = v),
        new(MusicKey, MenuMixLevel.Music, "options.audio_music", "AP_T_MVolTitle", "AP_S_MVOLUME", "AP_T_MVolDesc",
            "options.audio_music_detail", 324f, 332f,
            c => c.AudioMusic ?? CSVM.Utils.AudioMix.DefaultMusic,
            (c, v) => c.AudioMusic = v),
        new(EffectsKey, MenuMixLevel.Effects, "options.audio_effects", "AP_T_EVolTitle", "AP_S_EVOLUME", "AP_T_EVolDesc",
            "options.audio_effects_detail", 381f, 387f,
            c => c.AudioEffects ?? CSVM.Utils.AudioMix.DefaultEffects,
            (c, v) => c.AudioEffects = v),
        new(VoiceKey, MenuMixLevel.Voice, "options.audio_voice", "AP_T_VVolTitle", "AP_S_VVOLUME", "AP_T_VVolDesc",
            "options.audio_voice_detail", 434f, 442f,
            c => c.AudioVoice ?? CSVM.Utils.AudioMix.DefaultVoice,
            (c, v) => c.AudioVoice = v),
    };

    // The two switches under the levels, in the order the cursor walks them. Each is a key, a title, a description, and
    // how the staged switch is read and flipped. Hit Confirm reads the staged sound mode while
    // never set, so flipping the mode flips an untouched Hit Confirm with it.
    private static readonly AudioSwitch[] Switches =
    {
        new(SoundModeKey, "options.enhanced_sound",
            "options.enhanced_sound_detail",
            c => c.SoundEnhancedOn,
            (c, on) => c.SoundMode = on ? CSVM.Utils.SoundModeSetting.Enhanced : CSVM.Utils.SoundModeSetting.Original),
        new(HitConfirmKey, "options.hit_confirm",
            "options.hit_confirm_detail",
            c => c.HitConfirmOn,
            (c, on) => c.HitConfirm = on),
    };

    // The first authored slider row, which is where the page's slider geometry is read from. The
    // Master row has no authored slider of its own. Its authored row carries the In-Game Music
    // checkbox, which stands at another column and on the title's own line. A Master slider placed
    // at that widget's corner would sit 122 pixels right of the three below it.
    private static readonly AudioOption SliderRowFallback = Options[1];

    private readonly OriginalOptionsChrome _chrome;
    private readonly IOriginalScreenHost _host;
    private readonly IOriginalOptionsForm _form;
    // The form's staged settings, the four levels among them, shared with the other settings pages.
    private readonly OptionsChoices _choices;

    // Which level a row's slider moved, cleared by the host's read of it. The control writes only
    // where the value actually changed. This stands at None through every frame of a drag that held
    // the thumb still, which keeps a preview off a pointer's frame rate.
    private MenuMixLevel _moved;

    internal OriginalAudioPage(OriginalOptionsChrome chrome, IOriginalOptionsForm form, OptionsChoices choices)
    {
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _form = form ?? throw new ArgumentNullException(nameof(form));
        _choices = choices ?? throw new ArgumentNullException(nameof(choices));
        _host = chrome.Host;
    }

    /// <summary>The mix the page stands at while it is open. The host applies it, so a level can be
    /// judged by ear as it moves. It is null on every other screen, which is what makes leaving
    /// this page by any door drop the preview. Which bus each level reaches, and whether a preview
    /// sounds at all, are the audio service's.</summary>
    public CSVM.Utils.AudioLevels? PreviewMix =>
        _host.Screen == OriginalScreen.Audio
            ? new CSVM.Utils.AudioLevels(
                Level(MenuMixLevel.Master), Level(MenuMixLevel.Music),
                Level(MenuMixLevel.Effects), Level(MenuMixLevel.Voice))
            : null;

    /// <summary>The Master level (<see cref="CSVM.Utils.AudioMix"/>'s 0..100) the page would apply,
    /// or null while nothing has been saved and no row has been touched.</summary>
    public int? MasterChoice => _choices.AudioMaster;

    /// <summary>The Music level the page would apply, or null while never set.</summary>
    public int? MusicChoice => _choices.AudioMusic;

    /// <summary>The Effects level the page would apply, or null while never set.</summary>
    public int? EffectsChoice => _choices.AudioEffects;

    /// <summary>The Voice level the page would apply, or null while never set.</summary>
    public int? VoiceChoice => _choices.AudioVoice;

    /// <summary>The sound mode word the page would apply, or null while never set.</summary>
    public string? SoundModeChoice => _choices.SoundMode;

    /// <summary>The Hit Confirm switch the page would apply, or null while never set.</summary>
    public bool? HitConfirmChoice => _choices.HitConfirm;

    OriginalScreen IOriginalOptionsPage.Screen => OriginalScreen.Audio;

    string IOriginalOptionsPage.AcceptKey => AcceptKey;

    string IOriginalOptionsPage.CancelKey => CancelKey;

    /// <summary>Opens the page on the saved mix with Master focused, which is what the hub's AUDIO
    /// door and the screenshot aid both go through.</summary>
    public void Open()
    {
        _host.Open(OriginalScreen.Audio);
        _host.FocusedRow = -1;
    }

    /// <summary>Stands the four rows at four distinct levels, the screenshot aid's pose for a page
    /// whose four thumbs otherwise sit at two places. Nothing happens off the AUDIO page, and
    /// nothing is saved: the pose is an edit the aid's shot is taken of.</summary>
    public void PoseMix()
    {
        if (_host.Screen != OriginalScreen.Audio)
        {
            return;
        }

        _choices.AudioMaster = PoseMaster;
        _choices.AudioMusic = PoseMusic;
        _choices.AudioEffects = PoseEffects;
        _choices.AudioVoice = PoseVoice;
    }

    /// <summary>Which level has moved since this was last asked, and <see cref="MenuMixLevel.None"/>
    /// when none has. ⚠ Taken rather than read: the host sounds the moved category, so a caller that
    /// saw one move twice would sound it twice.</summary>
    public MenuMixLevel TakeMoved()
    {
        var moved = _moved;
        _moved = MenuMixLevel.None;
        return moved;
    }

    // Each level's slider on its authored line and the two plaques beside them, all one column.
    // Without the section each level stands as a text button carrying its value. The pageless
    // composer draws no slider, and the page still says what the mix is.
    void IOriginalOptionsPage.BuildRows(List<OriginalRow> rows)
    {
        var screen = _chrome.Layout.Screen(Section);
        if (screen == null)
        {
            for (int i = 0; i < Options.Length; i++)
            {
                var fallback = Options[i];
                rows.Add(_host.PlaqueRow(fallback.Key, $"{fallback.Title} {fallback.Read(_choices)}", i, true, 0));
            }

            for (int i = 0; i < Switches.Length; i++)
            {
                var toggle = Switches[i];
                rows.Add(_host.PlaqueRow(toggle.Key, $"{toggle.Title} {Lines.Text(toggle.Read(_choices) ? "options.switch_on" : "options.switch_off")}", Options.Length + i, true, 0));
            }

            _chrome.AddFallbackPlaques(rows, AcceptKey, CancelKey, Options.Length + Switches.Length);
            return;
        }

        // A row with no slider of its own draws the first authored one's slot and thumb.
        var artFrom = screen.Widget(SliderRowFallback.ControlKey!);
        foreach (var option in Options)
        {
            var place = Place(screen, option);
            var control = option.ControlKey is { } key ? screen.Widget(key) : null;
            // The moved level is recorded here rather than in the table's own write. The control
            // calls this only where the value actually changed. A drag that held the thumb on the
            // same whole number records nothing, and the host sounds nothing for it.
            rows.Add(_chrome.SliderRow(control, option.Key, place.SliderX, place.SliderY,
                CSVM.Utils.AudioMix.MinLevel, CSVM.Utils.AudioMix.MaxLevel,
                option.Read(_choices),
                v =>
                {
                    option.Write(_choices, v);
                    _moved = option.Level;
                }, artFrom: artFrom));
        }

        var shape = SwitchShape(screen, rows);
        for (int i = 0; i < Switches.Length; i++)
        {
            rows.Add(new OriginalRow(Switches[i].Key, string.Empty, OriginalRowKind.Radio, shape.CheckX, shape.LineY(i),
                shape.CheckWidth, shape.CheckHeight, true, 0, shape.Check));
        }

        _chrome.AddPlaques(screen, rows, AcceptKey, CancelKey, shape.PlaqueDy);
    }

    // The page has no list, its rows all in view.
    void IOriginalOptionsPage.Lists(List<OriginalList> lists)
    {
    }

    // The sliders are the shell's own step, which runs ahead of the page's. A sideways step on a
    // switch flips it, as a press does.
    bool IOriginalOptionsPage.StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        if (focus < 0 || focus >= rows.Count || SwitchFor(rows[focus].Key) is not { } toggle)
        {
            return false;
        }

        toggle.Flip(_choices);
        return true;
    }

    bool IOriginalOptionsPage.CloseDropdown() => false;

    // A slider row answers nothing. Its value moves under the pointer or by a sideways step, and an
    // Accept that also moved it would have no opposite. A switch flips.
    MenuExit? IOriginalOptionsPage.Activate(OriginalRow row)
    {
        if (SwitchFor(row.Key) is { } toggle)
        {
            toggle.Flip(_choices);
        }

        return null;
    }

    // The settings this page does not show ride the apply unchanged, read back when it opened.
    MenuExit? IOriginalOptionsPage.Accept() => _form.Apply();

    void IOriginalOptionsPage.Cancel() => _form.Leave();

    // The page carries no list, so the first Back leaves.
    void IOriginalOptionsPage.Back() => _form.Leave();

    // The page as drawn. It is the page's background and its title. Each level's title and
    // description follow at their authored columns, with the sliders and plaques over them.
    void IOriginalOptionsPage.Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        var screen = _chrome.Layout.Screen(Section);
        if (screen == null)
        {
            _host.ComposePlainPage("AUDIO", rows, focus, layers);
            return;
        }

        _chrome.ComposePlate(screen, "AP_BACKGROUND", layers.Backdrop);
        _chrome.ComposePageTitle(screen, "AP_T_TITLE", "AUDIO", layers.Lines);

        // The focused row's title in the focused ink, the mark a list row takes. The cursor then
        // shows where the eye already reads the row's name. The rows are built from this table in
        // this order, so a level's index is its row's.
        for (int i = 0; i < Options.Length; i++)
        {
            var option = Options[i];
            var place = Place(screen, option);
            layers.Lines.Add(new BoardLine(option.Title, place.TitleX, place.TitleY, place.TitleWidth,
                OriginalOptionsChrome.TitleFont, i == focus ? BoardInk.RowFocused : BoardInk.Row));
            layers.Lines.Add(new BoardLine(option.Description, place.DescX, place.DescY, place.DescWidth,
                OriginalOptionsChrome.DescriptionFont, BoardInk.Row));
        }

        var shape = SwitchShape(screen, rows);
        for (int i = 0; i < Switches.Length; i++)
        {
            int at = Options.Length + i;
            // Centred on the box, which stands taller than a title line.
            float line = shape.LineY(i) + shape.TextDy;
            layers.Lines.Add(new BoardLine(Switches[i].Title, shape.TitleX, line, shape.TitleWidth,
                OriginalOptionsChrome.TitleFont, at == focus ? BoardInk.RowFocused : BoardInk.Row));
            layers.Lines.Add(new BoardLine(Switches[i].Description, shape.DescX, line, shape.DescWidth,
                OriginalOptionsChrome.DescriptionFont, BoardInk.Row));
        }

        _chrome.ComposeControls(rows, focus, _host.PressedRow, key => SwitchFor(key)?.Read(_choices) == true, layers);
    }

    private static AudioSwitch? SwitchFor(string key)
    {
        foreach (var toggle in Switches)
        {
            if (toggle.Key == key)
            {
                return toggle;
            }
        }

        return null;
    }

    // The column every slider stands in, read off the first authored slider row. It places the
    // Master row, whose own authored widget is the checkbox. A row with a slider of its own is
    // placed by that widget, and reaches this only when the layout has dropped it.
    private static float SliderColumnX(MenuLayoutScreen screen) =>
        screen.Widget(SliderRowFallback.ControlKey!)?.Int("X", (int)SliderX) ?? SliderX;

    // The drop from a title's line to its own slider's, read off the same row.
    private static float SliderOffset(MenuLayoutScreen screen)
    {
        var title = screen.Widget(SliderRowFallback.TitleKey);
        var slider = screen.Widget(SliderRowFallback.ControlKey!);
        return title != null && slider != null ? slider.Int("Y") - title.Int("Y") : SliderOffsetFallback;
    }

    // One row's shape off the section's own widgets, each number falling back to the authored one
    // when the row is not there. The lines are read per row rather than off a first row and a
    // pitch. This section's pitch changes from row to row (docs/org/menu-inventory.md). A single
    // pitch would misplace the rows under the second by up to five pixels each.
    private static AudioPlacement Place(MenuLayoutScreen screen, AudioOption option)
    {
        var title = screen.Widget(option.TitleKey);
        var description = screen.Widget(option.DescriptionKey);
        float titleY = title?.Int("Y", (int)option.TitleY) ?? option.TitleY;
        return new AudioPlacement(
            title?.Int("X", (int)TitleX) ?? TitleX,
            titleY,
            title?.Int("Width", (int)TitleWidth) ?? TitleWidth,
            SliderColumnX(screen),
            titleY + SliderOffset(screen),
            description?.Int("X", (int)DescX) ?? DescX,
            description?.Int("Y", (int)option.DescY) ?? option.DescY,
            description?.Int("Width", (int)DescWidth) ?? DescWidth);
    }

    // Where the switches stand: one under another below the last level's slider. The box stands at
    // the section's checkbox column, its title left of it and its description in the column. The
    // plaques move down by whatever the switches would otherwise reach into, never up.
    private AudioSwitchShape SwitchShape(MenuLayoutScreen screen, IReadOnlyList<OriginalRow> rows)
    {
        var last = Place(screen, Options[^1]);
        float top = last.SliderY;
        foreach (var row in rows)
        {
            if (row.Key == Options[^1].Key)
            {
                top = row.Y + row.Height;
            }
        }

        var check = screen.Widget(CheckKey);
        var art = OriginalOptionsChrome.StripArt(check?.Art ?? Array.Empty<string>(), 0, check?.Frames ?? 8);
        var size = _chrome.StripSize(art, OriginalOptionsChrome.FallbackCheckSize, OriginalOptionsChrome.FallbackCheckSize);
        var checkTitle = screen.Widget(Options[0].TitleKey);
        float checkDx = check != null && checkTitle != null ? check.Int("X") - checkTitle.Int("X") : CheckDxFallback;
        float checkX = last.TitleX + checkDx;
        float firstLine = top + SwitchGap;
        float pitch = size.Height + SwitchGap;
        float bottom = firstLine + (Switches.Length * pitch);
        float plaqueDy = screen.Widget(AcceptKey) is { } accept ? Math.Max(0f, bottom + PlaqueGap - accept.Int("Y")) : 0f;
        return new AudioSwitchShape(art, checkX, size.Width, size.Height, firstLine, pitch,
            (float)Math.Floor((size.Height - OriginalOptionsChrome.TitleFont) / 2f),
            last.TitleX, Math.Max(1f, checkX - last.TitleX - SwitchGap), last.DescX, last.DescWidth, plaqueDy);
    }

    // The level a row stands at, found through its own table entry so a level and its shipped
    // fallback keep one definition. Every member but None is in the table, so the last answer is
    // unreachable. It is the resting level rather than silence, a preview being no place to invent
    // a mute.
    private int Level(MenuMixLevel level)
    {
        foreach (var option in Options)
        {
            if (option.Level == level)
            {
                return option.Read(_choices);
            }
        }

        return CSVM.Utils.AudioMix.MaxLevel;
    }

    // One level, by its key and which of the mix's levels it is for the host that hears one move.
    // Its title and the authored widgets it composes over: the title, the slider and the
    // description, the slider null where the row has none. Its description, the authored lines the
    // title and description fall back to, and how the store field is read and written follow. The
    // description is a fixed string, since no level says anything the thumb does not already show.
    private sealed record AudioOption(
        string Key, MenuMixLevel Level, string TitleLine, string TitleKey, string? ControlKey,
        string DescriptionKey, string DescriptionLine, float TitleY, float DescY,
        Func<OptionsChoices, int> Read, Action<OptionsChoices, int> Write)
    {
        public string Title => Lines.Text(TitleLine);

        public string Description => Lines.Text(DescriptionLine);
    }

    // One switch: its key, title and description, and how the staged switch is read and written.
    private sealed record AudioSwitch(
        string Key, string TitleLine, string DescriptionLine,
        Func<OptionsChoices, bool> Read, Action<OptionsChoices, bool> Write)
    {
        public string Title => Lines.Text(TitleLine);

        public string Description => Lines.Text(DescriptionLine);

        public void Flip(OptionsChoices choices) => Write(choices, !Read(choices));
    }

    // The switches' shape in authored pixels: the box strip, its column and size, the first line and
    // the pitch. Then the text's drop from a box's top, the two text boxes and the plaques' move.
    private sealed record AudioSwitchShape(
        BoardArt? Check, float CheckX, float CheckWidth, float CheckHeight, float FirstLine, float Pitch,
        float TextDy, float TitleX, float TitleWidth, float DescX, float DescWidth, float PlaqueDy)
    {
        public float LineY(int index) => FirstLine + (index * Pitch);
    }

    // One row's place in authored pixels. It is the title box, the corner its slider stands at
    // where the row authors no slider of its own, and the description box.
    private sealed record AudioPlacement(
        float TitleX, float TitleY, float TitleWidth,
        float SliderX, float SliderY,
        float DescX, float DescY, float DescWidth);
}
