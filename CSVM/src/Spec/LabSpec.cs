using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that opens an inspection overlay or a lab. It holds the
/// debug readouts, the scripted twins of a key press, the weapon lab and the collision views. Filled by
/// <see cref="SessionSpec.Parse"/> through <see cref="Take"/> and the resolve steps, then read-only.
/// ⚠ Do not add a setter outside this type; a derived spec shares this record by reference.
/// </summary>
public sealed record LabSpec
{
    // The sim frame a bare `--debug-pause` (no `=frame`) opens the board at: one step. The
    // scripted pause is then as early as a shot of the board alone can want it.
    private const int DefaultDebugPauseFrame = 1;

    internal LabSpec()
    {
    }

    // ---- Inspection overlays and labs ----------------------------------------------------------

    public bool DebugAnim { get; private set; }
    public bool DebugAnimUi { get; private set; }

    /// <summary><c>--debug-net</c>: log a network match's desync counters once a second and draw
    /// them in a corner of the screen. Nothing is shown outside a network match.</summary>
    public bool DebugNet { get; private set; }

    /// <summary><c>--debug-net-trace</c>: <see cref="DebugNet"/>, plus one log line per simulation
    /// step. The line holds the wall time, the clocks and every seat's position. Two machines'
    /// logs can then be laid over each other.</summary>
    public bool DebugNetTrace { get; private set; }
    public string? PlayAnim { get; private set; }
    public bool DebugDzPaths { get; private set; }

    /// <summary><c>--debug-models[=name,…]</c>: a generated world stands a row of our generated models at its first
    /// pad. Null = flag absent; empty = every model; else the comma-separated names, repeats kept (GeneratedModels.Row).</summary>
    public string? DebugModels { get; private set; }

    /// <summary><c>--debug-lake[=metres]</c>: a generated world floods a lake behind its river's narrowest valley. Its
    /// level stands that many metres over the water there, 20 by default. Null = flag absent.</summary>
    public float? DebugLake { get; private set; }

    /// <summary><c>--debug-train[=from:to[:speed]]</c>: a generated world with a rail runs a train along it, its tail from
    /// metres <c>from</c> toward <c>to</c>. Null = flag absent; empty = the whole line downstream at the train's own speed.</summary>
    public float[]? DebugTrain { get; private set; }

    /// <summary><c>--debug-crops=rows|crossed</c>: a biome profile's crops draw as the crop rows' cards or the crossed
    /// wheat cards. Null = flag absent, the profile's own look.</summary>
    public string? DebugCrops { get; private set; }
    /// <summary><c>--debug-ainets[=name,…]</c>: open the AI patrol-net overlay (F13) at
    /// launch. Null = flag absent; empty = every net; else the comma-separated net names to
    /// build.</summary>
    public string? DebugAiNets { get; private set; }

    /// <summary><c>--debug-targets</c>: open the targeting overlay (F14) at launch. It draws a line
    /// from every turret gunner and AI gunner to the target it has acquired. The line is coloured by
    /// the gate that is holding its trigger.</summary>
    public bool DebugTargets { get; private set; }

    public bool DebugScoreboard { get; private set; }

    /// <summary><c>--debug-scores</c>: every local seat reads Display Scores as held. A
    /// <c>--screenshot</c> of a race or a Dogfight then shows the scores table.</summary>
    public bool DebugScores { get; private set; }

    /// <summary><c>--debug-race-ghost</c>: each local seat's own aircraft draws as a race ghost to
    /// its own cameras, so one seat in Chase shows the ghost's dither. A capture aid; a race arms
    /// the ghost only between its pilots.</summary>
    public bool DebugRaceGhost { get; private set; }

    /// <summary><c>--debug-race-end=host|guest</c>: a split screen stunt race's board posed as a
    /// network host's (Restart, Lobby) or guest's (waiting, Leave). Player 2 is marked left once its
    /// first run counts. A capture aid; a network race keeps its own roles.</summary>
    public string? DebugRaceEnd { get; private set; }

    /// <summary><c>--debug-pause[=frame]</c>: open the pause board at that sim frame, the scripted
    /// twin of the Start press. A <c>--screenshot</c> then captures the pause screen with nobody at
    /// the controls. A frame late enough for the mission to have run is the point. The objectives
    /// readout is drawn there, and it can only show a completion the sim has actually reached.
    /// Null when the flag was absent.</summary>
    public int? DebugPauseFrame { get; private set; }

    /// <summary><c>--debug-objective=N</c>: wake campaign objective N on the first sim step, the
    /// scripted twin of whatever the mission normally wakes it with. A dormant objective cannot
    /// complete, so this is what lets a headless run reach a completion. Pair it with
    /// <c>--destroy=</c> on the nodes its INACTIVEn conditions name. Null when the flag was
    /// absent.</summary>
    public int? DebugObjective { get; private set; }

    /// <summary><c>--debug-wash=N</c>: address two scripted blend washes to viewer N (1-based)
    /// through <c>ScreenFlash.PlayBlend</c>. A red one comes on the first sim step and a white one two
    /// seconds later. The victim-routed channel and its blending can then be seen at the controls
    /// with no weapon firing it. Null = flag absent.</summary>
    public int? DebugWash { get; private set; }

    /// <summary><c>--debug-markers</c>: mark EVERY live aircraft on the targeting HUD at once,
    /// instead of the shipped single nearest-hostile marker. Red is a hostile team and blue your
    /// own. A watching aid for AI work (whose plane is where), never a
    /// gameplay feature.</summary>
    public bool DebugMarkers { get; private set; }

    /// <summary><c>--debug-spectate</c>: build the session exactly as it would be flown, then take
    /// every human OUT of it. The aircraft goes inert: undrawn, uncollidable, and absent from every
    /// AI's live candidate list, so nothing pursues you. The pane switches to the
    /// <c>SpectatorCamera</c>. The way to watch what the AI does when no player is provoking
    /// it.</summary>
    public bool DebugSpectate { get; private set; }
    /// <summary><c>--debug-spectate=enemies</c>: <see cref="DebugSpectate"/>, and the humans' AI teammates are taken
    /// out the same way, so only the enemies fly, undisturbed (a patrol on its route).</summary>
    public bool DebugSpectateEnemies { get; private set; }

    /// <summary><c>--debug-load[=dir]</c>: stand the real load screen over a CLI launch, the way a
    /// menu launch does. It writes one PNG per presented pump frame into that folder. The only way
    /// to watch the bar fill with nobody at the menu; empty string = screen but no captures.</summary>
    public string? DebugLoad { get; private set; }
    public int? DebugLivery { get; private set; }
    public string? DebugMesh { get; private set; }
    public string? DebugNames { get; private set; }
    /// <summary><c>--debug-fps[=compact|full]</c>: start the frame-cost
    /// readout (<c>F14</c>) at launch, the scripted twin for a deterministic screenshot of it.
    /// Null = flag absent (off); no value = compact.</summary>
    public string? DebugFps { get; private set; }

    /// <summary><c>--debug-shaders</c>: the shader census, the frames after a live switch and every
    /// frame over 33 ms with the pipelines it compiled (<c>Tooling/ShaderDiagnostics.cs</c>).</summary>
    public bool DebugShaders { get; private set; }

    /// <summary><c>--shader-warmup=auto|load|off</c>: whether a load compiles the other graphics
    /// mode's shaders, so a live switch only swaps them. The default <c>auto</c> does so once this
    /// process has switched.</summary>
    public string ShaderWarmup { get; private set; } = "auto";

    /// <summary>Resolved. Null outside <c>--freecam</c>/<c>--anim-lab</c>, the two
    /// world-observation modes the shared selection lives in. The viewer's LMB is already the
    /// orbit drag, and flight has no cursor.</summary>
    public string? DebugSelect { get; private set; }
    /// <summary>Resolved. Filtered to the node lab's token grammar
    /// (<see cref="ParseNodeLabSpec"/>), each dropped token a <c>ui</c> warning note, and null
    /// outside <c>--freecam</c>/<c>--anim-lab</c>. The lab reads it as already checked.</summary>
    public string? DebugNodeLab { get; private set; }
    /// <summary>Resolved. Same treatment as <see cref="DebugNodeLab"/>, through
    /// <see cref="ParseDamageScript"/>.</summary>
    public string? DebugDamage { get; private set; }
    /// <summary>Resolved. <c>--debug-ocean=&lt;field&gt;:&lt;value&gt;,...[,open]</c>: the ocean
    /// lab's overrides for this launch, filtered through <see cref="Effects.SeaState.FilterOverrides"/>
    /// and null outside <c>--freecam</c>, the only mode the lab exists in.</summary>
    public string? DebugOcean { get; private set; }
    /// <summary>Resolved. <c>--debug-lighting=zone:&lt;name&gt;,&lt;field&gt;:&lt;value&gt;,...[,plane:,heading:,pitch:,bank:,off,open]</c>:
    /// the lighting lab's twin, filtered through <see cref="Effects.LightingDebug.FilterTokens"/>.
    /// Null outside <c>--freecam</c>, the only mode the lab exists in.</summary>
    public string? DebugLighting { get; private set; }
    /// <summary>Resolved. <c>--debug-biome=&lt;key&gt;:&lt;value&gt;,...[,apply][,save][,open]</c>: the biome lab's script,
    /// run in order on the first frame, filtered through <see cref="FilterBiomeScript"/>. Null outside <c>--freecam</c>.</summary>
    public string? DebugBiome { get; private set; }

    /// <summary><c>--debug-wake=speed[,turn]</c>: the wave ocean sails its first wake ship on an arc,
    /// at the speed in m/s and turning the degrees a second. A capture then shows a chosen speed and turn.</summary>
    public Godot.Vector2? DebugWake { get; private set; }
    public int DebugJoin { get; private set; }
    /// <summary><c>--debug-pointer=x,y[,down][,right]</c> (the Original presentation only): stand
    /// seat 0's pointer at that authored 800x600 point, its buttons held by the words that follow.
    /// A plaque's rollover and held states are then screenshot-able with nobody at the controls.
    /// Authored rather than window pixels, so a shot lands on the same widget whatever the window.
    /// Null = not asked for.</summary>
    public (float X, float Y, bool Down, bool Right)? DebugPointer { get; private set; }
    /// <summary><c>--debug-marquee=seconds</c>: hold every scrolling menu caption at that phase of
    /// its scroll (<see cref="CSVM.UI.Boards.BoardMarquee"/>), so a shot shows a long caption part
    /// way through. Null = not asked for, and <c>--det</c> then holds the start.</summary>
    public double? DebugMarquee { get; private set; }
    /// <summary><c>--menu-time=seconds</c>: hold the career logbook's motion that long into the screen's arrival, its loops
    /// at that phase (<see cref="CSVM.UI.Menu.Original.LogbookMotion"/>). A shot then shows a flight or a drop part way
    /// through. Null = not asked for, and <c>--det</c> then shows every motion finished.</summary>
    public double? MenuTime { get; private set; }
    /// <summary><c>--scenario-editor[=&lt;id&gt;]</c>: the scenario editor in place of the menu, needing no career save. With an
    /// id, that scenario opens on its order sheet (<see cref="CSVM.UI.Menu.Original.ScenarioEditorScreen"/>). Null = not asked for.</summary>
    public string? ScenarioEditor { get; private set; }
    /// <summary><c>--paint-editor[=&lt;id&gt;]</c>: the paint editor in place of the menu, with an id that paint job open
    /// (<see cref="CSVM.UI.Paint.PaintEditor"/>). Null = not asked for.</summary>
    public string? PaintEditor { get; private set; }
    /// <summary><c>--scenario-flight=&lt;file&gt;</c>: the scenario editor's flight check of that scenario file in place of the menu,
    /// its LAUNCH a test flight. Null = not asked for.</summary>
    public string? ScenarioFlightFile { get; private set; }
    /// <summary><c>--debug-wide-board</c> (the Original presentation only): compose every screen
    /// 1067 wide with a coloured frame on its edges. A capture then shows where a wide board ends.</summary>
    public bool DebugWideBoard { get; private set; }
    /// <summary><c>--debug-page-overlay</c> (the Original presentation only): the menu shows a test
    /// board instead, a page laid over a screen's notes and a dialog over both.</summary>
    public bool DebugPageOverlay { get; private set; }
    /// <summary><c>--debug-pad-hints</c>: the menu's first seat names its pad's controls in its hints, so a capture shows
    /// the pad's glyphs with no button pressed.</summary>
    public bool DebugPadHints { get; private set; }
    public bool MarkersOverlay { get; private set; }
    public bool WeaponLab { get; private set; }
    public string? WeaponSelect { get; private set; }
    public string? WeaponMount { get; private set; }
    public bool WeaponFire { get; private set; }
    /// <summary><c>--weapon-cycle[=frames]</c>: in a weapon-lab session, step the current bank's
    /// weapon list one entry every N physics frames. It is the scripted twin of the panel's weapon
    /// stepper. The arm/ordnance-rebuild path can then be walked with nobody at the controls. 0 = off.</summary>
    public int WeaponCycle { get; private set; }
    /// <summary><c>--weapon-click[=x,y]</c>: replay one weapon-lab click at that viewport pixel on
    /// the first physics frame, the scripted twin of click-to-place. Set with no value to click
    /// the viewport centre, which is why the flag and its coordinates are separate fields.</summary>
    public bool WeaponClick { get; private set; }
    /// <summary>Resolved. The pixel <see cref="WeaponClick"/> names, or null for the
    /// viewport centre.</summary>
    public Vector2? WeaponClickAt { get; private set; }
    /// <summary>Resolved. The <c>,aim</c> suffix: aim at the picked point without
    /// re-parking, the scripted twin of shift-click.</summary>
    public bool WeaponClickAimOnly { get; private set; }
    /// <summary><c>--weapon-target=x,y,z</c>: park the lab's aircraft facing that world point.</summary>
    public Vector3? WeaponTarget { get; private set; }
    /// <summary><c>--weapon-surface=&lt;registry name&gt;</c>: park facing the nearest collider
    /// carrying that surface id. Resolved, a name outside the registry is warned about and
    /// dropped.</summary>
    public string? WeaponSurface { get; private set; }
    /// <summary><c>--weapon-standoff=&lt;m&gt;</c>: the lab's parking distance, 0 for the 90 m
    /// default.</summary>
    public float WeaponStandoff { get; private set; }
    /// <summary><c>--weapon-camera=free</c>: the lab starts with the view handed to its free
    /// camera rather than the orbit.</summary>
    public bool WeaponFreeCamera { get; private set; }
    /// <summary><c>--weapon-camera=&lt;N&gt;</c>: hand the view over and back every N physics
    /// frames, the scripted twin of tapping V. 0 = off.</summary>
    public int WeaponCameraToggle { get; private set; }
    /// <summary><c>--sound-lab</c>: build the sound lab (Shift+F9) over every flight this launch makes,
    /// the menu's included. It puts Enhanced Sound's amounts on live sliders with a save into
    /// <c>data/enhanced_sound.json</c>. Without it nothing reads Shift+F9.</summary>
    public bool SoundLab { get; private set; }
    /// <summary><c>--debug-zeppelin-lab=&lt;token&gt;,...</c>: the zeppelin lab's scripted twin (docs/cli.md). Null = flag absent.</summary>
    public string? DebugZeppelinLab { get; private set; }

    // ---- Collision ----------------------------------------------------------------------------

    public bool ForceCollision { get; private set; }
    public bool ShowColliders { get; private set; }
    public bool DebugCollision { get; private set; }
    public bool ShowClassOverlay { get; private set; }
    public bool ShowTileGrid { get; private set; }

    /// <summary>Parse <c>--debug-pointer=</c>: "x,y" in authored 800x600 pixels, then any of the
    /// words "down" and "right" for a button held. A spec without two numbers stands no pointer at
    /// all. A shot of a half-read one would read as an answer about where the pointer
    /// goes.</summary>
    public static (float X, float Y, bool Down, bool Right)? ParseDebugPointer(string spec)
    {
        var parts = (spec ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 2
            || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
        {
            return null;
        }

        bool down = false;
        bool right = false;
        for (int i = 2; i < parts.Length; i++)
        {
            down |= parts[i].Equals("down", StringComparison.OrdinalIgnoreCase);
            right |= parts[i].Equals("right", StringComparison.OrdinalIgnoreCase);
        }

        return (x, y, down, right);
    }

    /// <summary>Parse <c>--debug-nodelab[=spec]</c>, the node lab's comma-separated token set. It
    /// keeps <c>deps</c>, <c>dest</c>, <c>open</c> and <c>node=&lt;cs_name&gt;</c> in order.
    /// <c>all</c> is accepted and dropped, since an empty value already dumps every readout. Any
    /// other token is dropped, and appended to <paramref name="rejected"/> when one is supplied.</summary>
    public static string ParseNodeLabSpec(string spec, List<string>? rejected = null)
    {
        var kept = new List<string>();
        foreach (string token in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (token.Equals("deps", StringComparison.OrdinalIgnoreCase)
                || token.Equals("dest", StringComparison.OrdinalIgnoreCase)
                || token.Equals("open", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("node=", StringComparison.OrdinalIgnoreCase))
            {
                kept.Add(token);
                continue;
            }
            rejected?.Add(token);
        }
        return string.Join(",", kept);
    }

    /// <summary>Parse <c>--debug-wake=speed[,turn]</c>: a speed in m/s and a turn in degrees a second,
    /// zero when left out. Null, with a warning, for anything else.</summary>
    public static Vector2? ParseDebugWake(string spec)
    {
        var parts = spec.Split(',');
        float turn = 0f;
        if (parts.Length is 1 or 2
            && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float speed)
            && (parts.Length == 1 || float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out turn)))
            return new Vector2(speed, turn);
        Log.Warn("ui", $"--debug-wake={spec} is not <speed>[,<turn>]; ignoring it");
        return null;
    }

    /// <summary>Parse <c>--debug-damage[=script]</c>, the world damage lab's ordered script:
    /// <c>node=&lt;cs_name&gt;</c>, <c>pool=&lt;n&gt;</c>, <c>hp=&lt;value&gt;</c>, <c>kill</c>,
    /// <c>reset</c>, <c>tick=&lt;seconds&gt;</c> and <c>open</c>, comma-separated. Any other step is
    /// dropped, and appended to <paramref name="rejected"/> when one is supplied.</summary>
    public static string ParseDamageScript(string spec, List<string>? rejected = null)
    {
        var kept = new List<string>();
        foreach (string step in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (step.Equals("open", StringComparison.OrdinalIgnoreCase)
                || step.Equals("kill", StringComparison.OrdinalIgnoreCase)
                || step.Equals("reset", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("node=", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("pool=", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("hp=", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("tick=", StringComparison.OrdinalIgnoreCase))
            {
                kept.Add(step);
                continue;
            }
            rejected?.Add(step);
        }
        return string.Join(",", kept);
    }

    /// <summary>Whether <paramref name="arg"/>, a flag <see cref="Take"/> claimed, selects content
    /// and so bypasses the launchscreen. Every weapon-lab flag does, as do the anim lab's, the
    /// marker overlay's and the scenario editor's.</summary>
    internal static bool IsContentArg(string arg) =>
        arg is "--debug-anim-ui" or "--markers" or "--scenario-editor" or "--paint-editor"
        || arg.StartsWith("--scenario-editor=", StringComparison.Ordinal)
        || arg.StartsWith("--paint-editor=", StringComparison.Ordinal)
        || arg.StartsWith("--scenario-flight=", StringComparison.Ordinal)
        || arg.StartsWith("--play-anim=", StringComparison.Ordinal)
        || arg.StartsWith("--weapon-", StringComparison.Ordinal);

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg.StartsWith("--play-anim=")) { PlayAnim = arg["--play-anim=".Length..]; }
        else if (arg == "--debug-anim-ui") { DebugAnimUi = true; }
        else if (arg == "--debug-anim") { DebugAnim = true; }
        else if (arg == "--debug-net") { DebugNet = true; }
        else if (arg == "--debug-net-trace") { DebugNet = true; DebugNetTrace = true; }
        else if (arg == "--debug-dzpaths") { DebugDzPaths = true; }
        else if (arg == "--debug-models") { DebugModels ??= ""; }
        else if (arg == "--debug-lake") { DebugLake ??= 20f; }
        else if (arg.StartsWith("--debug-lake=") && float.TryParse(arg["--debug-lake=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rise)) { DebugLake = rise; }
        else if (arg.StartsWith("--debug-models=")) { DebugModels = arg["--debug-models=".Length..]; }
        else if (arg == "--debug-train") { DebugTrain ??= Array.Empty<float>(); }
        else if (arg.StartsWith("--debug-train=")) { DebugTrain = arg["--debug-train=".Length..].Split(':').Select(v => float.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray(); }
        else if (arg.StartsWith("--debug-crops=")) { DebugCrops = arg["--debug-crops=".Length..]; }
        else if (arg == "--debug-ainets") { DebugAiNets ??= ""; }
        else if (arg.StartsWith("--debug-ainets=")) { DebugAiNets = arg["--debug-ainets=".Length..]; }
        else if (arg == "--debug-targets") { DebugTargets = true; }
        else if (arg.StartsWith("--debug-join=")) { DebugJoin = int.Parse(arg["--debug-join=".Length..]); }
        else if (arg.StartsWith("--debug-pointer=")) { DebugPointer = ParseDebugPointer(arg["--debug-pointer=".Length..]); }
        else if (arg == "--debug-wide-board") { DebugWideBoard = true; }
        else if (arg == "--debug-page-overlay") { DebugPageOverlay = true; }
        else if (arg == "--debug-pad-hints") { DebugPadHints = true; }
        else if (arg == "--paint-editor") { PaintEditor = string.Empty; }
        else if (arg.StartsWith("--paint-editor=")) { PaintEditor = arg["--paint-editor=".Length..]; }
        else if (arg == "--scenario-editor") { ScenarioEditor = string.Empty; }
        else if (arg.StartsWith("--scenario-editor=")) { ScenarioEditor = arg["--scenario-editor=".Length..]; }
        else if (arg.StartsWith("--scenario-flight=")) { ScenarioFlightFile = arg["--scenario-flight=".Length..]; }
        else if (arg.StartsWith("--menu-time=")) { MenuTime = double.TryParse(arg["--menu-time=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double at) ? Math.Max(0d, at) : null; }
        else if (arg.StartsWith("--debug-marquee=")) { DebugMarquee = double.TryParse(arg["--debug-marquee=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double phase) ? Math.Max(0d, phase) : null; }
        else if (arg == "--debug-scoreboard") { DebugScoreboard = true; }
        else if (arg == "--debug-scores") { DebugScores = true; }
        else if (arg == "--debug-race-ghost") { DebugRaceGhost = true; }
        else if (arg.StartsWith("--debug-race-end=")) { string role = arg["--debug-race-end=".Length..]; DebugRaceEnd = role is "host" or "guest" ? role : null; }
        else if (arg == "--debug-pause") { DebugPauseFrame = DefaultDebugPauseFrame; }
        else if (arg.StartsWith("--debug-pause=")) { DebugPauseFrame = int.Parse(arg["--debug-pause=".Length..]); }
        else if (arg.StartsWith("--debug-objective=")) { DebugObjective = int.Parse(arg["--debug-objective=".Length..]); }
        else if (arg.StartsWith("--debug-wash=")) { DebugWash = int.Parse(arg["--debug-wash=".Length..]); }
        else if (arg == "--debug-markers") { DebugMarkers = true; }
        else if (arg == "--debug-spectate") { DebugSpectate = true; }
        else if (arg == "--debug-spectate=enemies") { DebugSpectate = DebugSpectateEnemies = true; }
        else if (arg == "--debug-load") { DebugLoad ??= ""; }
        else if (arg.StartsWith("--debug-load=")) { DebugLoad = arg["--debug-load=".Length..]; }
        else if (arg == "--debug-livery") { DebugLivery ??= 0; }
        else if (arg.StartsWith("--debug-livery=")) { DebugLivery = int.Parse(arg["--debug-livery=".Length..]); }
        else if (arg == "--debug-mesh") { DebugMesh ??= ""; }
        else if (arg.StartsWith("--debug-mesh=")) { DebugMesh = arg["--debug-mesh=".Length..]; }
        else if (arg == "--debug-names") { DebugNames ??= "meshes"; }
        else if (arg.StartsWith("--debug-names=")) { DebugNames = arg["--debug-names=".Length..]; }
        else if (arg == "--debug-fps") { DebugFps ??= "compact"; }
        else if (arg == "--debug-shaders") { DebugShaders = true; }
        else if (arg.StartsWith("--shader-warmup="))
        {
            string want = arg["--shader-warmup=".Length..];
            if (want is "auto" or "load" or "off")
            {
                ShaderWarmup = want;
            }
            else
            {
                notes.Add(new SessionSpec.Note("world", $"--shader-warmup={want} is not one of auto/load/off, keeping {ShaderWarmup}"));
            }
        }
        else if (arg.StartsWith("--debug-fps=")) { DebugFps = arg["--debug-fps=".Length..]; }
        else if (arg == "--debug-select") { DebugSelect ??= ""; }
        else if (arg.StartsWith("--debug-select=")) { DebugSelect = arg["--debug-select=".Length..]; }
        else if (arg == "--debug-nodelab") { DebugNodeLab ??= ""; }
        else if (arg.StartsWith("--debug-nodelab=")) { DebugNodeLab = arg["--debug-nodelab=".Length..]; }
        else if (arg == "--collision") { ForceCollision = true; }
        else if (arg.StartsWith("--collision="))
        {
            ForceCollision = true;
            string want = arg["--collision=".Length..];
            ShowColliders = want == "show";
            if (!ShowColliders && want.Length > 0)
            {
                notes.Add(new SessionSpec.Note("world", $"--collision='{want}' is not a value it takes (only '=show', which opens the C overlay), building collision anyway"));
            }
        }
        else if (arg == "--debug-colliders") { ShowColliders = true; }
        else if (arg == "--debug-classoverlay") { ShowClassOverlay = true; }
        else if (arg == "--debug-tilegrid") { ShowTileGrid = true; }
        else if (arg == "--debug-collision") { DebugCollision = true; }
        else if (arg == "--debug-damage") { DebugDamage ??= ""; }
        else if (arg.StartsWith("--debug-damage=")) { DebugDamage = arg["--debug-damage=".Length..]; }
        else if (arg == "--debug-ocean") { DebugOcean ??= ""; }
        else if (arg.StartsWith("--debug-ocean=")) { DebugOcean = arg["--debug-ocean=".Length..]; }
        else if (arg == "--debug-lighting") { DebugLighting ??= ""; }
        else if (arg.StartsWith("--debug-lighting=")) { DebugLighting = arg["--debug-lighting=".Length..]; }
        else if (arg == "--debug-biome") { DebugBiome ??= ""; }
        else if (arg.StartsWith("--debug-biome=")) { DebugBiome = arg["--debug-biome=".Length..]; }
        else if (arg.StartsWith("--debug-wake=")) { DebugWake = ParseDebugWake(arg["--debug-wake=".Length..]); }
        else if (arg == "--markers") { MarkersOverlay = true; }
        else if (arg == "--weapon-lab") { WeaponLab = true; }
        else if (arg.StartsWith("--weapon-lab=")) { WeaponLab = true; WeaponSelect = arg["--weapon-lab=".Length..]; }
        else if (arg.StartsWith("--weapon-mount=")) { WeaponMount = arg["--weapon-mount=".Length..]; }
        else if (arg == "--weapon-fire") { WeaponFire = true; }
        else if (arg.StartsWith("--weapon-target=")) { WeaponTarget = SessionSpec.ParseVec3(arg["--weapon-target=".Length..]); }
        else if (arg.StartsWith("--weapon-surface=")) { WeaponSurface = arg["--weapon-surface=".Length..]; }
        else if (arg.StartsWith("--weapon-standoff=")) { WeaponStandoff = float.Parse(arg["--weapon-standoff=".Length..], CultureInfo.InvariantCulture); }
        else if (arg.StartsWith("--weapon-camera="))
        {
            // free | orbit (the default) | a frame count that toggles between the two.
            string want = arg["--weapon-camera=".Length..];
            if (string.Equals(want, "free", StringComparison.OrdinalIgnoreCase))
            {
                WeaponFreeCamera = true;
            }
            else if (int.TryParse(want, NumberStyles.Integer, CultureInfo.InvariantCulture, out int every) && every > 0)
            {
                WeaponCameraToggle = every;
            }
            else if (!string.Equals(want, "orbit", StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(new SessionSpec.Note("ui", $"--weapon-camera={want} is not free/orbit/<frames>, keeping the orbit camera"));
            }
        }
        else if (arg == "--weapon-click") { WeaponClick = true; }
        else if (arg.StartsWith("--weapon-click="))
        {
            WeaponClick = true;
            string want = arg["--weapon-click=".Length..];
            var parts = want.Split(',', StringSplitOptions.TrimEntries);
            // A trailing "aim" is the scripted shift-click: aim without re-parking.
            if (parts.Length == 3 && string.Equals(parts[2], "aim", StringComparison.OrdinalIgnoreCase))
            {
                WeaponClickAimOnly = true;
                parts = new[] { parts[0], parts[1] };
            }
            if (parts.Length == 2
                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float cx)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float cy))
            {
                WeaponClickAt = new Vector2(cx, cy);
            }
            else if (!string.Equals(want, "aim", StringComparison.OrdinalIgnoreCase))
            {
                notes.Add(new SessionSpec.Note("ui", $"--weapon-click={want} is not x,y[,aim], clicking the viewport centre instead"));
            }
            else
            {
                WeaponClickAimOnly = true;
            }
        }
        else if (arg == "--weapon-cycle") { WeaponCycle = 30; }
        else if (arg.StartsWith("--weapon-cycle=")) { WeaponCycle = Math.Max(1, int.Parse(arg["--weapon-cycle=".Length..])); }
        else if (arg == "--sound-lab") { SoundLab = true; }
        else if (arg.StartsWith("--debug-zeppelin-lab=")) { DebugZeppelinLab = arg["--debug-zeppelin-lab=".Length..]; }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The weapon lab's two rules, run where <see cref="SessionSpec.Parse"/>'s resolution
    /// reached them. <paramref name="fly"/> says whether the arbitrated mode is flight, the only
    /// one the lab builds in.</summary>
    internal void ResolveWeaponLab(List<SessionSpec.Note> notes, bool fly)
    {
        // An unknown surface name would otherwise search for an id no collider can carry and
        // report it missing. That reads as a map fact rather than a typo.
        if (WeaponSurface is { } wantSurface && Mech3.SurfaceRegistry.IdForName(wantSurface) == null)
        {
            notes.Add(new SessionSpec.Note("ui", $"--weapon-surface={wantSurface} is not a surface-registry name "
                       + $"({string.Join('/', Mech3.SurfaceRegistry.Names)}), ignoring it"));
            WeaponSurface = null;
        }
        // A non-flight mode that won the arbitration above would silently leave the weapon lab
        // half-built, so this is reported instead.
        if ((WeaponLab || WeaponMount != null || WeaponFire || WeaponCycle > 0 || WeaponClick
             || WeaponTarget != null || WeaponSurface != null || WeaponStandoff > 0f
             || WeaponFreeCamera || WeaponCameraToggle > 0) && !fly)
        {
            notes.Add(new SessionSpec.Note("core", "the --weapon-lab flags need flight; another mode flag won this session, so the lab will not build"));
        }
    }

    /// <summary>Drops each world-observation tool the arbitrated <paramref name="mode"/> has no
    /// home for, with a note, at the point <see cref="SessionSpec.Parse"/>'s resolution reached
    /// them.</summary>
    internal void ResolveObservers(List<SessionSpec.Note> notes, SessionMode mode)
    {
        bool observing = mode == SessionMode.Freecam || mode == SessionMode.AnimLab;
        if (DebugSelect != null && !observing)
        {
            notes.Add(new SessionSpec.Note("ui", "--debug-select is a --freecam/--anim-lab tool; ignoring it here"));
            DebugSelect = null;
        }
        if (DebugNodeLab != null && !observing)
        {
            notes.Add(new SessionSpec.Note("ui", "--debug-nodelab is a --freecam/--anim-lab tool; ignoring it here"));
            DebugNodeLab = null;
        }
        if (DebugDamage != null && !observing)
        {
            notes.Add(new SessionSpec.Note("ui", "--debug-damage is a --freecam/--anim-lab tool; ignoring it here (--damage-test is the headless twin)"));
            DebugDamage = null;
        }
        if (DebugOcean != null && mode != SessionMode.Freecam)
        {
            notes.Add(new SessionSpec.Note("ui", "--debug-ocean is the --freecam ocean lab's twin; ignoring it here"));
            DebugOcean = null;
        }
        if (DebugLighting != null && mode != SessionMode.Freecam)
        {
            notes.Add(new SessionSpec.Note("ui", "--debug-lighting is the --freecam lighting lab's twin; ignoring it here"));
            DebugLighting = null;
        }
        if (DebugBiome != null && mode != SessionMode.Freecam)
        {
            notes.Add(new SessionSpec.Note("ui", "--debug-biome is the --freecam biome lab's twin; ignoring it here"));
            DebugBiome = null;
        }
    }

    /// <summary>The rules that read only this record, run by <see cref="SessionSpec.Parse"/> at the
    /// point its own resolution reached them, so the notes keep their order.</summary>
    internal void Resolve(List<SessionSpec.Note> notes)
    {
        // A malformed lab value is reported here, at launch, so the lab only ever sees tokens its
        // own reader acts on.
        DebugNodeLab = FilterSpec(notes, DebugNodeLab, ParseNodeLabSpec, "--debug-nodelab token",
            "is not deps/dest/open/all/node=<cs_name>");
        DebugDamage = FilterSpec(notes, DebugDamage, ParseDamageScript, "--debug-damage step",
            "is not node=/pool=/hp=/kill/reset/tick=/open");
        DebugOcean = FilterSpec(notes, DebugOcean, Effects.SeaState.FilterOverrides, "--debug-ocean token",
            "is not open or <field>:<number> over a SeaState field");
        DebugLighting = FilterSpec(notes, DebugLighting, Effects.LightingDebug.FilterTokens, "--debug-lighting token",
            "is not open/off, zone:/plane:<name>, heading:/pitch:/bank:<deg> or <field>:<number> over a ZoneLighting field");
        DebugBiome = FilterSpec(notes, DebugBiome, FilterBiomeScript, "--debug-biome token",
            "is not open, apply, save or <key>:<number> over a biome profile number, whole where the key is");
    }

    /// <summary>The biome lab's script with every token it cannot run dropped into <paramref name="rejected"/>:
    /// <c>open</c>, <c>apply</c>, <c>save</c> and <c>&lt;key&gt;:&lt;number&gt;</c> over <see cref="Mech3.Generated.BiomeProfile.Numbers"/>.</summary>
    internal static string FilterBiomeScript(string spec, List<string>? rejected)
    {
        var kept = new List<string>();
        foreach (string token in spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool runs = token is "open" or "apply" or "save"
                || (token.Split(':') is [var key, var number]
                    && Mech3.Generated.BiomeProfile.Numbers.FirstOrDefault(n => n.Key == key) is { Key: not null } known
                    && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                    && double.IsFinite(value) && (!known.Whole || value == Math.Floor(value)));
            (runs ? kept : rejected)?.Add(token);
        }

        return string.Join(',', kept);
    }

    // Runs a lab flag's token grammar over its value and reports each dropped token as a note.
    private static string? FilterSpec(List<SessionSpec.Note> notes, string? spec,
        Func<string, List<string>?, string> filter, string what, string wanted)
    {
        if (spec == null)
        {
            return null;
        }
        var rejected = new List<string>();
        string kept = filter(spec, rejected);
        foreach (var token in rejected)
        {
            notes.Add(new SessionSpec.Note("ui", $"{what} '{token}' {wanted}, ignoring it"));
        }
        return kept;
    }
}
