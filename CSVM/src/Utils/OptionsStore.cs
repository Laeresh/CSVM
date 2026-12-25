using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CSVM.Utils;

/// <summary>The display settings' vocabularies: the words <see cref="OptionsDef.DisplayMode"/>,
/// <see cref="OptionsDef.VSync"/>, the render scale and the anti-aliasing method accept, in the
/// order a picker offers them. They are kept
/// as strings, as the graphics words are. The resolved value is an argument to an
/// engine call, owned by whichever module makes the call, not a type this store carries. The other
/// two display settings have no word list, so <see cref="OptionsStore"/> validates their shape
/// instead.</summary>
public static class DisplayWords
{
    /// <summary>A bordered window, the mode the project ships in.</summary>
    public const string Windowed = "windowed";

    /// <summary>A borderless window filling the screen.</summary>
    public const string Borderless = "borderless";

    /// <summary>Exclusive fullscreen.</summary>
    public const string Fullscreen = "fullscreen";

    /// <summary>V-Sync on, which is the behaviour with no options file.</summary>
    public const string VSyncOn = "on";

    /// <summary>V-Sync off with no frame cap.</summary>
    public const string VSyncOff = "off";

    /// <summary>Native resolution, the scale a launch with no options file renders at.</summary>
    public const string RenderScaleNative = "100";

    /// <summary>No anti-aliasing past the project's own MSAA, the faithful presentation's default.</summary>
    public const string AntiAliasingOff = "off";

    /// <summary>Godot's FXAA screen-space filter.</summary>
    public const string AntiAliasingFxaa = "fxaa";

    /// <summary>Godot's SMAA screen-space filter.</summary>
    public const string AntiAliasingSmaa = "smaa";

    /// <summary>Godot's temporal anti-aliasing, the enhanced presentation's default.</summary>
    public const string AntiAliasingTaa = "taa";

    /// <summary>AMD FidelityFX Super Resolution 2.2, a temporal pass that also upscales.</summary>
    public const string AntiAliasingFsr2 = "fsr2";

    /// <summary>Every display-mode word.</summary>
    public static readonly IReadOnlyList<string> DisplayModes = new[] { Windowed, Borderless, Fullscreen };

    /// <summary>Every V-Sync word. A word that parses as an integer is a frame cap in frames per
    /// second and means V-Sync off at that cap; <see cref="VSyncOn"/> and <see cref="VSyncOff"/>
    /// are the two that do not parse, so one field carries both the choice and the cap.</summary>
    public static readonly IReadOnlyList<string> VSyncChoices = new[] { VSyncOn, VSyncOff, "60", "120", "144" };

    /// <summary>Every render-scale word, a percentage of a 3D viewport's own size. Below native the
    /// image is upscaled; 67 and 77 are FSR's own quality presets. The list stops at 200 because
    /// Godot supersamples in bilinear mode alone, and the quality it buys flattens off well before
    /// the cost does.</summary>
    public static readonly IReadOnlyList<string> RenderScaleChoices =
        new[] { "50", "67", "77", RenderScaleNative, "125", "150", "175", "200" };

    /// <summary>Every anti-aliasing word, in the order the VIDEO page offers them.</summary>
    public static readonly IReadOnlyList<string> AntiAliasingChoices =
        new[] { AntiAliasingOff, AntiAliasingFxaa, AntiAliasingSmaa, AntiAliasingTaa, AntiAliasingFsr2 };
}

/// <summary>The difficulty words <see cref="OptionsDef.Difficulty"/> and <c>--difficulty=</c>
/// carry: the campaign selector's three tier labels in lower case. Kept as strings below the
/// flight layer, which owns the tier each word resolves to. The Instant Action names for the same
/// tiers are a command line's alone, so a file reads back only these three.</summary>
public static class DifficultyWords
{
    /// <summary>The low tier, campaign "Normal".</summary>
    public const string Normal = "normal";

    /// <summary>The middle tier, campaign "Hard".</summary>
    public const string Hard = "hard";

    /// <summary>The high tier, campaign "Hardest".</summary>
    public const string Hardest = "hardest";

    /// <summary>Every difficulty word, lowest tier first.</summary>
    public static readonly IReadOnlyList<string> All = new[] { Normal, Hard, Hardest };
}

/// <summary>The selectable view words <see cref="OptionsDef.DefaultView"/> and <c>--view=</c>
/// carry. Kept as strings below the flight layer, which owns the view mode each word resolves to.
/// A numpad digit or <c>back</c> names a momentary look rather than a selection, so neither is a
/// word here.</summary>
public static class ViewWords
{
    /// <summary>The following third-person camera.</summary>
    public const string Chase = "chase";

    /// <summary>First person with the cockpit interior drawn.</summary>
    public const string Cockpit = "cockpit";

    /// <summary>First person with the cockpit interior hidden.</summary>
    public const string Nose = "nose";

    /// <summary>Every selectable view word.</summary>
    public static readonly IReadOnlyList<string> All = new[] { Chase, Cockpit, Nose };
}

/// <summary>Every process-wide option the game saves, one property each, and each said in its own
/// summary below, beside <see cref="Words"/>, one word per registered setting. A missing field means
/// "never set"; the caller, not this def, decides what that falls back to.
/// ⚠ A display field added here is read through a <c>SavedWord(bool det)</c> reader and nowhere
/// else, and that reader returns null under <c>--det</c>. Otherwise a saved size or mode would
/// move every golden, a golden shot being a deterministic run against the player's own options
/// directory. The <c>display-det-guard</c> suite compares this def against the readers by
/// reflection and fails on a field that has none. The volume levels' one reader is
/// <see cref="AudioMix.SavedLevels"/>.</summary>
public sealed class OptionsDef
{
    public string? GraphicsMode { get; set; }

    /// <summary>Whether a rocket warhead's ground burst carves the terrain
    /// (<c>CraterGate</c>). ⚠ No screen offers this. The carve is remake-only chrome
    /// the menu does not advertise. This key, hand-set in the file, is one of its two doors and
    /// <c>--craters</c> the other. Nullable because null is "never set", which reads as OFF, the
    /// original carving nothing in play.</summary>
    public bool? RocketCraters { get; set; }

    /// <summary>Whether the cockpit engine loop takes the exterior views' throttle pitch
    /// (<c>FlightAudio.CockpitLoopPitched</c>), a remake-only rule. ⚠ No screen offers this; the
    /// key is set by hand. Nullable because null is "never set", which takes the flight's own
    /// default rather than reading as off.</summary>
    public bool? CockpitEnginePitch { get; set; }

    /// <summary>Whether a pilot pane draws the flight text block, the remake-only speed,
    /// altitude, throttle and damage readout (<c>FlightHud.TextBlockEnabled</c>). ⚠ No screen
    /// offers this. This key, hand-set in the file, is one of its two doors and <c>--hud-text</c>
    /// the other. Nullable because null is "never set", which reads as OFF, the original drawing
    /// no such readout.</summary>
    public bool? FlightTextBlock { get; set; }

    /// <summary>The difficulty word (<see cref="DifficultyWords"/>): the campaign
    /// selector's tier the launch reads when no flag names one.</summary>
    public string? Difficulty { get; set; }

    /// <summary>Whether a target that dies is replaced by the nearest live member of the current
    /// cycle instead of by the cycle's head (<c>TargetSelection.NearestAfterKill</c>).
    /// ⚠ Nullable because null is "never set", which the consumer reads as off, the decoded rule.
    /// A plain <c>bool</c> would make a saved off indistinguishable from an absent field.</summary>
    public bool? NearestAfterKill { get; set; }

    /// <summary>Whether the gamepad rumbles for this pilot's flight events
    /// (<see cref="Bindings.PadRumble"/>).
    /// ⚠ Nullable for the same reason as the field above, but read the other way round: null is
    /// "never set", which the consumer reads as ON, since the original ships force feedback on.
    /// </summary>
    public bool? Rumble { get; set; }

    /// <summary>The view a flight opens in (<see cref="ViewWords"/>), the original's
    /// own Default View setting. Kept as a word rather than the enum for the reason the difficulty
    /// is: the file carries a spelling, and the mode it resolves to belongs to the flight.
    /// ⚠ A <c>--view=</c> on the command line outranks this, so a scripted capture that names a
    /// view is not silently overruled by whatever is saved at this machine's controls.</summary>
    public string? DefaultView { get; set; }

    /// <summary>Whether the pilot's head turns with the aircraft in the cockpit, the original's
    /// Auto Head Turn box.
    /// ⚠ Nullable because null is "never set", which leaves the <c>headLook.autohead</c> config
    /// key deciding: the row exposes the existing key rather than replacing its default.</summary>
    public bool? AutoHeadTurn { get; set; }

    /// <summary>The gun aim assist level, one of <see cref="AimAssistSetting.Words"/>
    /// (<c>SeatTargeting.AimAssistLevel</c>). Null is never set, which reads as original.</summary>
    public string? AimAssist { get; set; }

    /// <summary>How fast zeppelin gun turrets fire, one of <see cref="ZeppelinGunsSetting.Words"/>. Null is never set, which
    /// reads as full.</summary>
    public string? ZeppelinGuns { get; set; }

    /// <summary>Whether the targeting HUD marks the tracked hostile's intercept point
    /// (<c>TargetHud</c>'s lead marker). Null is never set, which reads as off.</summary>
    public bool? LeadMarker { get; set; }

    /// <summary>Whether the flight HUD draws the throttle plate beside the speedometer
    /// (<c>ThrottlePlate</c>). Null is never set, which reads as off.</summary>
    public bool? ThrottlePlate { get; set; }

    /// <summary>Whether the paint editor shows the flat texture beside the plane
    /// (<c>PaintWorkbench.ShowsTexture</c>). Null is never set, which reads as off.</summary>
    public bool? PaintTextureView { get; set; }

    /// <summary>The HUD mode of the outside views, one of <see cref="HudModeSetting.Words"/>. Null is
    /// "never set" and reads as full.</summary>
    public string? HudMode { get; set; }

    /// <summary>The HUD layout of the outside views, one of <see cref="HudLayoutSetting.Words"/>. Null
    /// is "never set" and reads as original.</summary>
    public string? HudLayout { get; set; }

    /// <summary>The custom HUD layout's placement in <see cref="Utils.HudLayout.Format"/>'s spelling.
    /// Null is "never saved", which places Custom as the original does.</summary>
    public string? HudLayoutCustom { get; set; }

    /// <summary>Where the subtitles show, one of <see cref="SubtitlesSetting.Words"/>. Null is
    /// "never set" and reads as low.</summary>
    public string? Subtitles { get; set; }

    /// <summary>Whether the external-view zoom is kept through the original's resets and remembered in
    /// <see cref="CameraZoom"/> (<see cref="CameraZoomMemory"/>). Null is "never set" and reads as ON.</summary>
    public bool? KeepCameraZoom { get; set; }

    /// <summary>The external-view zoom the remembering pilot last settled on, 0 (the near end) to 1.
    /// Written only while <see cref="KeepCameraZoom"/> is on, and never read under <c>--det</c>.</summary>
    public float? CameraZoom { get; set; }

    /// <summary>The screen the window opens on, its index rendered decimal (<c>"0"</c>,
    /// <c>"1"</c>). This is not a vocabulary word, so the store proves the shape alone: whether a
    /// screen with that index is plugged in can only be answered by a caller holding an engine,
    /// and that caller owns the fallback to the primary screen.</summary>
    public string? MonitorIndex { get; set; }

    /// <summary>The window size in the canonical <c>"1920x1080"</c> form
    /// (<see cref="OptionsStore.FormatResolution"/>). Shape-validated like
    /// <see cref="MonitorIndex"/>: whether the chosen screen offers the mode is the applying
    /// caller's question, not this def's.</summary>
    public string? Resolution { get; set; }

    /// <summary>The window's display mode, one of <see cref="DisplayWords.DisplayModes"/>.</summary>
    public string? DisplayMode { get; set; }

    /// <summary>The frame pacing, one of <see cref="DisplayWords.VSyncChoices"/>: V-Sync on, off,
    /// or off with the frame cap the word names.</summary>
    public string? VSync { get; set; }

    /// <summary>The word saved for each of <see cref="WordSettings.All"/>, under its
    /// <see cref="WordSetting.SavedField"/>. Each is a display setting, read through its own
    /// <see cref="WordSetting.SavedWord"/>.</summary>
    public WordValues Words { get; } = new();

    /// <summary>The Master level, the multiplier over the three category levels
    /// (<see cref="AudioMix"/>). No vocabulary and no spelling to parse, so the store proves the
    /// range alone.
    /// ⚠ Nullable because 0 is a player's mute and null is "never set", which takes the shipped
    /// default: a plain <c>int</c> would fold the two together and make a mute unsaveable.</summary>
    public int? AudioMaster { get; set; }

    /// <summary>The Music level, <see cref="AudioMix.MinLevel"/> to
    /// <see cref="AudioMix.MaxLevel"/>, null where never set.</summary>
    public int? AudioMusic { get; set; }

    /// <summary>The Effects level, on the same range as <see cref="AudioMusic"/>.</summary>
    public int? AudioEffects { get; set; }

    /// <summary>The Voice level, on the same range as <see cref="AudioMusic"/>.</summary>
    public int? AudioVoice { get; set; }

    /// <summary>The sound mode, <see cref="SoundModeSetting.Original"/> or <see cref="SoundModeSetting.Enhanced"/>. Null is "never set" and
    /// reads as Enhanced Sound.</summary>
    public string? SoundMode { get; set; }

    /// <summary>Whether a gun round of the player's striking an enemy aircraft sounds the hit
    /// confirm. Null is "never set", which reads as on under Enhanced Sound and off under
    /// Original Sound (<see cref="SoundModeSetting.HitConfirmOf"/>).</summary>
    public bool? HitConfirm { get; set; }

    /// <summary>The game files last picked, a folder, drive or disc image, fully qualified, which
    /// <c>GameFileSource.Locate</c> tries and the next picker pre-fills
    /// (<c>Extraction.RememberedInstall</c>). Not a display setting and never read by a golden shot.</summary>
    public string? InstallPath { get; set; }

    /// <summary>Whether the player answered the question about an old <c>extracted</c> folder,
    /// keeping or deleting it, so it is asked once (<c>UI.Screens.SourceFlow</c>).</summary>
    public bool? ExtractedPromptAnswered { get; set; }

    /// <summary>Whether the photosensitivity warning was shown, so it stands before one boot sequence
    /// only (<c>UI.Screens.SourceFlow</c>).</summary>
    public bool? FlashWarningShown { get; set; }

    /// <summary>The modding folder of unzbd output a launch reads (<c>Spec.ModdingFolder</c>), fully
    /// qualified; null reads none. Game Options' Modding Folder row sets it and
    /// <c>--mod-folder=</c> beats it. Never read under <c>--det</c>.</summary>
    public string? ModFolder { get; set; }

    /// <summary>The network callsign the Player Information box last took, which prefills it next
    /// session. At most <see cref="OptionsStore.NameLimit"/> characters. Not a display setting.
    /// </summary>
    public string? NetCallsign { get; set; }

    /// <summary>The pilot voice the Player Information box last took, as its place in the Voice
    /// list, 0 to <see cref="OptionsStore.MaxVoice"/>.</summary>
    public int? NetVoice { get; set; }

    /// <summary>The game name the Game Information box last took, which prefills it next session.
    /// </summary>
    public string? NetGameName { get; set; }

    /// <summary>The master server the multiplayer door lists games on and joins by code through,
    /// as <see cref="MasterAddress.Parse"/> reads it. ⚠ No screen offers this; the key is set by
    /// hand and <c>--master-server=</c> beats it. Null takes <see cref="MasterAddress.Default"/>.
    /// </summary>
    public string? NetMasterServer { get; set; }

    /// <summary>Whether the game starts in a PC VR headset through OpenXR. Godot starts OpenXR only
    /// with the engine, so a launch that did not ask for it restarts itself
    /// (<c>Launch/XrRelaunch.cs</c>). Null is "never set" and reads as off. ⚠ Read only where that
    /// module's dev-run rule allows, never under <c>--det</c> or <c>--run-tests</c>.</summary>
    public bool? VrMode { get; set; }

    /// <summary>The headset's eye size as a percentage of the runtime's recommendation, one of
    /// <see cref="VrRenderScaleSetting.Words"/>. Null is "never set" and reads as 100.</summary>
    public string? VrRenderScale { get; set; }

    /// <summary>The headset's tunnel vignette, one of <see cref="VrVignetteSetting.Words"/>.
    /// Null is "never set" and reads as off.</summary>
    public string? VrVignette { get; set; }
}

/// <summary>
/// JSON persistence for <see cref="OptionsDef"/>: one file, <c>user://options.json</c>, independent
/// of any campaign profile (<c>CampaignProfileStore</c> is per-profile; this store is
/// process-wide). Plain System.IO over an absolute directory, like the profile and plane stores, so
/// it unit-tests without an engine; a missing or malformed file reads as an empty
/// <see cref="OptionsDef"/> rather than throwing. Unlike those stores, <see cref="Save"/> writes
/// atomically (temp file, then rename), so a process killed mid-write keeps the previous save.
/// </summary>
public sealed class OptionsStore
{
    /// <summary>The schema version written into every file. A file claiming a version this reader
    /// does not know is treated as malformed rather than half-read.
    /// ⚠ A field added to <see cref="OptionsDef"/> does not bump this: a missing field already
    /// reads as "never set", so a file written before the field existed loads with every other
    /// field intact. Bump it only when an existing field changes meaning or shape, which is the
    /// one case a reader cannot recover from by reading what is there.</summary>
    public const int Version = 1;

    /// <summary>The largest width or height a saved resolution may name. A ceiling, not a mode
    /// list: it keeps a hand-edited file from asking for a window no screen could hold, while the
    /// modes a monitor actually offers stay the applying caller's question.</summary>
    public const int MaxDimension = 32767;

    /// <summary>The largest screen index a saved monitor may name, for the same reason
    /// <see cref="MaxDimension"/> exists. A shaped index can still name a screen that is not
    /// plugged in.</summary>
    public const int MaxMonitorIndex = 63;

    /// <summary>The longest network name a file may carry, the Game Name box's limit and so the
    /// longer of the two boxes'. A longer one reads as never set.</summary>
    public const int NameLimit = 14;

    /// <summary>The last place in the Voice list's seven voices.</summary>
    public const int MaxVoice = 6;

    /// <summary>The file's name in its directory, which a setting's log line also names as the saved
    /// source.</summary>
    public const string FileName = "options.json";

    // The only graphics words this option accepts, the pair GraphicsMode.TryParse knows. Kept as
    // strings, not an enum: the resolved value is a boolean owned by the module that reads it, not
    // a type this store carries.
    private static readonly HashSet<string> ValidGraphicsModes = new(StringComparer.Ordinal)
    {
        GraphicsMode.Default,
        GraphicsMode.EnhancedWord,
    };

    // The three campaign words alone. The command line's wider vocabulary (Instant Action's names,
    // bare digits) is a convenience this file never carries. A file reads back only what the
    // options screens write.
    private static readonly HashSet<string> ValidDifficulties = new(DifficultyWords.All, StringComparer.Ordinal);

    // The three selectable views, spelt as --view= takes them.
    private static readonly HashSet<string> ValidDefaultViews = new(ViewWords.All, StringComparer.Ordinal);

    // The two display vocabularies, DisplayWords' own lists as sets, held here like the sets above.
    // The words a file may carry are this reader's business. A file reads back only what an
    // options screen writes.
    private static readonly HashSet<string> ValidDisplayModes = new(DisplayWords.DisplayModes, StringComparer.Ordinal);

    private static readonly HashSet<string> ValidVSyncChoices = new(DisplayWords.VSyncChoices, StringComparer.Ordinal);

    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true };

    private readonly string _dir;

    /// <summary>A store over <paramref name="directory"/>, which must be absolute (a relative path
    /// would resolve against whatever the process's working directory happens to be).</summary>
    public OptionsStore(string directory)
    {
        if (!Path.IsPathRooted(directory))
        {
            throw new ArgumentException($"options store needs an absolute directory, got '{directory}'");
        }

        _dir = directory;
    }

    /// <summary>Where <see cref="UserOptions"/> reads and writes instead of <c>user://</c> while
    /// set. The in-engine suites point it at an emptied scratch directory before any suite runs,
    /// so a suite that drives an Options screen opens it on the shipped defaults and its Apply
    /// lands in scratch: the player's own options.json is one machine's state, and a suite that
    /// read it would pass or fail with the last choice saved at the controls.</summary>
    public static string? DirectoryOverride { get; set; }

    /// <summary>The production store, in <see cref="UserData.Root"/>, or the
    /// <see cref="DirectoryOverride"/> while one is set.</summary>
    public static OptionsStore UserOptions() => new(DirectoryOverride ?? UserData.Root);

    /// <summary>The canonical JSON text for <paramref name="def"/>.</summary>
    public static string Serialize(OptionsDef def)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, WriterOptions))
        {
            w.WriteStartObject();
            w.WriteNumber("version", Version);
            Write(w, "graphicsMode", def.GraphicsMode);

            WriteFlag(w, "rocketCraters", def.RocketCraters);
            WriteFlag(w, "cockpitEnginePitch", def.CockpitEnginePitch);
            WriteFlag(w, "flightTextBlock", def.FlightTextBlock);
            Write(w, "difficulty", def.Difficulty);
            WriteFlag(w, "nearestAfterKill", def.NearestAfterKill);
            WriteFlag(w, "rumble", def.Rumble);
            Write(w, "defaultView", def.DefaultView);
            WriteFlag(w, "autoHeadTurn", def.AutoHeadTurn);
            Write(w, "aimAssist", def.AimAssist);
            Write(w, "zeppelinGuns", def.ZeppelinGuns);
            WriteFlag(w, "leadMarker", def.LeadMarker);
            WriteFlag(w, "throttlePlate", def.ThrottlePlate);
            WriteFlag(w, "paintTextureView", def.PaintTextureView);
            Write(w, "hudMode", def.HudMode);
            Write(w, "hudLayout", def.HudLayout);
            Write(w, "hudLayoutCustom", def.HudLayoutCustom);
            Write(w, "subtitles", def.Subtitles);
            WriteFlag(w, "keepCameraZoom", def.KeepCameraZoom);
            WriteNumber(w, "cameraZoom", def.CameraZoom);
            Write(w, "monitorIndex", def.MonitorIndex);
            Write(w, "resolution", def.Resolution);
            Write(w, "displayMode", def.DisplayMode);
            Write(w, "vsync", def.VSync);
            foreach (var setting in WordSettings.All)
            {
                Write(w, setting.SavedField, def.Words[setting]);
            }

            WriteLevel(w, "audioMaster", def.AudioMaster);
            WriteLevel(w, "audioMusic", def.AudioMusic);
            WriteLevel(w, "audioEffects", def.AudioEffects);
            WriteLevel(w, "audioVoice", def.AudioVoice);
            Write(w, "soundMode", def.SoundMode);
            WriteFlag(w, "hitConfirm", def.HitConfirm);
            Write(w, "installPath", def.InstallPath);
            WriteFlag(w, "extractedPromptAnswered", def.ExtractedPromptAnswered);
            WriteFlag(w, "flashWarningShown", def.FlashWarningShown);
            Write(w, "modFolder", def.ModFolder);
            Write(w, "netCallsign", def.NetCallsign);
            WriteNumber(w, "netVoice", def.NetVoice);
            Write(w, "netGameName", def.NetGameName);
            Write(w, "netMasterServer", def.NetMasterServer);
            WriteFlag(w, "vrMode", def.VrMode);
            Write(w, "vrRenderScale", def.VrRenderScale);
            Write(w, "vrVignette", def.VrVignette);
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The def a JSON text describes, or null when the text is not valid JSON, not an
    /// object, or not <see cref="Version"/>. An unknown value in any field is dropped like a
    /// missing one rather than invalidating the whole file, and a field the file does not carry
    /// at all reads as never set, so a file written before a field existed still loads. Only the
    /// version gate rejects a whole file.</summary>
    public static OptionsDef? Deserialize(string json) => Deserialize(json, out _);

    /// <summary>The same read, with the reason a null came back in <paramref name="error"/>, which is
    /// what <see cref="Load"/> logs.</summary>
    public static OptionsDef? Deserialize(string json, out string error)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "not a JSON object";
                return null;
            }

            int version = root.TryGetProperty("version", out var v)
                && v.ValueKind == JsonValueKind.Number
                && v.TryGetInt32(out int value)
                    ? value
                    : -1;
            if (version != Version)
            {
                error = "version " + version.ToString(CultureInfo.InvariantCulture) + ", this build reads "
                    + Version.ToString(CultureInfo.InvariantCulture);
                return null;
            }

            error = string.Empty;
            var def = new OptionsDef
            {
                GraphicsMode = Read(root, "graphicsMode", ValidGraphicsModes),
                RocketCraters = ReadFlag(root, "rocketCraters"),
                CockpitEnginePitch = ReadFlag(root, "cockpitEnginePitch"),
                FlightTextBlock = ReadFlag(root, "flightTextBlock"),
                Difficulty = Read(root, "difficulty", ValidDifficulties),
                NearestAfterKill = ReadFlag(root, "nearestAfterKill"),
                Rumble = ReadFlag(root, "rumble"),
                DefaultView = Read(root, "defaultView", ValidDefaultViews),
                AutoHeadTurn = ReadFlag(root, "autoHeadTurn"),
                // A file from before the level reads its Leading Aim box: checked is Strong, unchecked Original.
                AimAssist = ReadShaped(root, "aimAssist", AimAssistSetting.IsWord)
                    ?? ReadFlag(root, "leadingAimAssist") switch { true => AimAssistSetting.WordOf(AimAssistLevel.Strong), false => AimAssistSetting.Default, null => null },
                ZeppelinGuns = ReadShaped(root, "zeppelinGuns", ZeppelinGunsSetting.IsWord),
                LeadMarker = ReadFlag(root, "leadMarker"),
                ThrottlePlate = ReadFlag(root, "throttlePlate"),
                PaintTextureView = ReadFlag(root, "paintTextureView"),
                HudMode = ReadShaped(root, "hudMode", HudModeSetting.Lookup.IsWord),
                HudLayout = ReadShaped(root, "hudLayout", HudLayoutSetting.Lookup.IsWord),
                HudLayoutCustom = ReadShaped(root, "hudLayoutCustom", Utils.HudLayout.IsValid),
                Subtitles = ReadShaped(root, "subtitles", SubtitlesSetting.Lookup.IsWord),
                KeepCameraZoom = ReadFlag(root, "keepCameraZoom"),
                CameraZoom = ReadZoom(root, "cameraZoom"),
                MonitorIndex = ReadShaped(root, "monitorIndex", static v => TryParseMonitorIndex(v, out _)),
                Resolution = ReadShaped(root, "resolution", static v => TryParseResolution(v, out _, out _)),
                DisplayMode = Read(root, "displayMode", ValidDisplayModes),
                VSync = Read(root, "vsync", ValidVSyncChoices),
                AudioMaster = ReadLevel(root, "audioMaster"),
                AudioMusic = ReadLevel(root, "audioMusic"),
                AudioEffects = ReadLevel(root, "audioEffects"),
                AudioVoice = ReadLevel(root, "audioVoice"),
                SoundMode = ReadShaped(root, "soundMode", SoundModeSetting.IsWord),
                HitConfirm = ReadFlag(root, "hitConfirm"),
                InstallPath = ReadShaped(root, "installPath", Path.IsPathFullyQualified),
                ExtractedPromptAnswered = ReadFlag(root, "extractedPromptAnswered"),
                FlashWarningShown = ReadFlag(root, "flashWarningShown"),
                ModFolder = ReadShaped(root, "modFolder", Path.IsPathFullyQualified),
                NetCallsign = ReadShaped(root, "netCallsign", static v => v.Length <= NameLimit),
                NetVoice = root.TryGetProperty("netVoice", out var voice) && voice.ValueKind == JsonValueKind.Number
                    && voice.TryGetInt32(out int place) && place >= 0 && place <= MaxVoice
                        ? place
                        : null,
                NetGameName = ReadShaped(root, "netGameName", static v => v.Length <= NameLimit),
                NetMasterServer = ReadShaped(root, "netMasterServer", static v => MasterAddress.Parse(v) != null),
                VrMode = ReadFlag(root, "vrMode"),
                VrRenderScale = ReadShaped(root, "vrRenderScale", VrRenderScaleSetting.Lookup.IsWord),
                VrVignette = ReadShaped(root, "vrVignette", VrVignetteSetting.Lookup.IsWord),
            };
            foreach (var setting in WordSettings.All)
            {
                def.Words[setting] = setting.Known(ReadShaped(root, setting.SavedField, static _ => true));
            }

            return def;
        }
        catch (JsonException e)
        {
            error = e.Message;
            return null;
        }
    }

    /// <summary>The canonical text for a window size, the one spelling
    /// <see cref="OptionsDef.Resolution"/> carries and <see cref="TryParseResolution"/> reads
    /// back. Callers that build a resolution go through this rather than composing the string, so
    /// the writing side and the validating side cannot drift apart.</summary>
    public static string FormatResolution(int width, int height) =>
        width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture);

    /// <summary>The width and height a resolution string names, false when it is not the canonical
    /// shape: two decimal numbers from 1 to <see cref="MaxDimension"/> around one <c>x</c>. False
    /// is what makes <see cref="Deserialize"/> drop the field, so a hand-edited size that is not a
    /// size reads as never set instead of reaching a window.</summary>
    public static bool TryParseResolution(string? value, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (value == null)
        {
            return false;
        }

        int at = value.IndexOf('x', StringComparison.Ordinal);
        return at > 0
            && TryParseCanonical(value.AsSpan(0, at), 1, MaxDimension, out width)
            && TryParseCanonical(value.AsSpan(at + 1), 1, MaxDimension, out height);
    }

    /// <summary>The screen index a monitor string names, false when it is not a plain decimal
    /// index from 0 to <see cref="MaxMonitorIndex"/>. Shape only: a well-shaped index can still
    /// name a screen that is not plugged in, and only a caller holding an engine can tell.</summary>
    public static bool TryParseMonitorIndex(string? value, out int index)
    {
        index = 0;
        return value != null && TryParseCanonical(value.AsSpan(), 0, MaxMonitorIndex, out index);
    }

    /// <summary>The stored options, or an empty <see cref="OptionsDef"/> when the file is absent,
    /// unreadable or malformed. A read failure is never the caller's problem to handle. A malformed
    /// file is moved aside to <c>options.json.bad</c>. An unreadable one is not saved over this
    /// session, as <see cref="AtomicFile"/> rules.</summary>
    public OptionsDef Load()
    {
        var path = Path.Combine(_dir, FileName);
        if (AtomicFile.ReadAllText(path) is not { } text)
        {
            return new OptionsDef();
        }

        if (Deserialize(text, out string error) is { } def)
        {
            return def;
        }

        AtomicFile.SetAside(path, error);
        return new OptionsDef();
    }

    /// <summary>Writes <paramref name="def"/> atomically: the JSON lands in a sibling temp file
    /// first, then a rename replaces the real file in one filesystem operation, so a run that dies
    /// mid-write leaves the previous save (or, on a first save, no file at all) rather than a
    /// half-written one.</summary>
    public void Save(OptionsDef def)
    {
        Directory.CreateDirectory(_dir);
        AtomicFile.WriteAllText(Path.Combine(_dir, FileName), Serialize(def));
    }

    // A never-set field is written as an explicit null rather than left out, so the file names
    // every option the build knows and a reader can tell "not set" from "written by an older
    // build" by eye.
    private static void Write(Utf8JsonWriter w, string name, string? value)
    {
        if (value is { } set)
        {
            w.WriteString(name, set);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    // The numeric sibling of Write above, and null for the same reason: a level the build knows but
    // the player has never set is named in the file rather than left out of it.
    private static void WriteLevel(Utf8JsonWriter w, string name, int? value)
    {
        if (value is { } set)
        {
            w.WriteNumber(name, set);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    // The fractional sibling of WriteLevel, the zoom's and the voice's writer. A whole number writes
    // without a fraction, so the voice reads in the file as it did.
    private static void WriteNumber(Utf8JsonWriter w, string name, float? value)
    {
        if (value is { } set)
        {
            w.WriteNumber(name, set);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    // The boolean sibling of the writers above, and null for the same reason. A switch the build
    // knows but the player has never touched is named in the file rather than left out of it.
    private static void WriteFlag(Utf8JsonWriter w, string name, bool? value)
    {
        if (value is { } set)
        {
            w.WriteBoolean(name, set);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    // Digits alone in range, and no leading zero past a single digit: NumberStyles.None already
    // refuses a sign, whitespace and separators, and refusing "01" as well leaves a value with one
    // spelling, so two files that ask for the same screen or size read the same by eye.
    private static bool TryParseCanonical(ReadOnlySpan<char> text, int min, int max, out int value)
    {
        value = 0;
        if (text.Length == 0 || text.Length > 5 || (text.Length > 1 && text[0] == '0'))
        {
            return false;
        }

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value >= min && value <= max;
    }

    private static string? Read(JsonElement root, string name, HashSet<string> valid) =>
        root.TryGetProperty(name, out var field)
        && field.ValueKind == JsonValueKind.String
        && valid.Contains(field.GetString() ?? string.Empty)
            ? field.GetString()
            : null;

    // The numeric read, the same drop-an-unknown-value contract as the reads either side of it with
    // a range in place of the set: a level has no word list and no spelling, so what stands in for
    // membership is the range the sliders take. A value out of range, of another JSON kind or not a
    // whole number reads as never set, which keeps a hand-edited level from taking the file down
    // with it.
    private static int? ReadLevel(JsonElement root, string name) =>
        root.TryGetProperty(name, out var field)
        && field.ValueKind == JsonValueKind.Number
        && field.TryGetInt32(out int level)
        && level >= AudioMix.MinLevel && level <= AudioMix.MaxLevel
            ? level
            : null;

    // The zoom read, the level read's contract over the axis's own 0..1 range. A value outside it, or
    // of another JSON kind, reads as never set, so a hand-edited zoom cannot leave the axis.
    private static float? ReadZoom(JsonElement root, string name) =>
        root.TryGetProperty(name, out var field)
        && field.ValueKind == JsonValueKind.Number
        && field.TryGetSingle(out float zoom)
        && zoom >= 0f && zoom <= 1f
            ? zoom
            : null;

    // The boolean read, the same drop-an-unknown-value contract as the reads either side of it: a
    // switch has neither a vocabulary nor a range, so what stands in for membership is the JSON kind
    // alone, and anything else (a quoted "true", a number) reads as never set.
    private static bool? ReadFlag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var field) && field.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? field.GetBoolean()
            : null;

    // The predicate read, the same drop-an-unknown-value contract as the vocabulary read above with
    // a predicate in place of the set. A resolution and a monitor index have no word list, so the
    // canonical form parsing back stands in for membership. A registered word asks its own setting.
    private static string? ReadShaped(JsonElement root, string name, Func<string, bool> valid) =>
        root.TryGetProperty(name, out var field)
        && field.ValueKind == JsonValueKind.String
        && valid(field.GetString() ?? string.Empty)
            ? field.GetString()
            : null;
}
