using System;
using System.Collections.Generic;
using System.Globalization;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that captures a session or drives and ends it by
/// itself. It holds the screenshot and glTF captures, the dumps, the headless tests and the
/// texture census. Filled by <see cref="SessionSpec.Parse"/> through <see cref="Take"/>, then read-only.
/// What these flags mean together with other groups' (the mode votes, <see cref="SessionSpec.ScriptedBy"/>)
/// stays on <see cref="SessionSpec"/>.
/// ⚠ Do not add a setter outside this type; a derived spec shares this record by reference.
/// </summary>
public sealed record ProbeSpec
{
    internal ProbeSpec()
    {
    }

    // ---- Capture ------------------------------------------------------------------------------

    public string? ScreenshotPath { get; private set; }
    public int ScreenshotFrames { get; private set; } = 15;
    public int ScreenshotShots { get; private set; } = 1;
    /// <summary>The <c>--poses=</c> file: one freecam shot per row into the <see cref="ScreenshotPath"/>
    /// folder, which defaults to the file's own. Null without the flag.</summary>
    public string? PosesPath { get; private set; }
    /// <summary>The <c>--export-gltf=</c> target path; null when the flag was absent. The plane
    /// subtree is written there as glTF once the session builds it.</summary>
    public string? ExportGltfPath { get; private set; }

    // ---- The probes that drive and end a session themselves ------------------------------------

    public bool DumpMarkers { get; private set; }
    public string DumpMarkersPlane { get; private set; } = "";
    /// <summary><c>--debug-order-pad</c>: a career sortie keeps the captain's order d-pad up, so a
    /// <c>--screenshot</c> photographs it with no button held.</summary>
    public bool DebugOrderPad { get; private set; }
    public bool DumpWeapons { get; private set; }
    public string DumpWeaponsFilter { get; private set; } = "";
    public bool DumpLoadout { get; private set; }
    public string DumpLoadoutFilter { get; private set; } = "";
    public bool DumpFlight { get; private set; }
    public string DumpFlightPlane { get; private set; } = "";
    public bool DumpConfig { get; private set; }
    public bool DumpMips { get; private set; }
    public string DumpMipsFilter { get; private set; } = "";

    /// <summary><c>--dump[=folder]</c>: where <c>Tooling/DumpGameFiles.cs</c> writes the game
    /// files' models, relative to the run tree. Empty for its default folder, null without the
    /// flag.</summary>
    public string? DumpPath { get; private set; }
    /// <summary><c>--dump-generated-map[=&lt;path&gt;]</c>: write the <c>--stage=generated:</c> world's map there as a PNG and
    /// quit. No world is built; the tile pictures come from the cache or render (<c>Mech3/Generated/GeneratedMap</c>). Empty for the
    /// default file under <c>.scratch</c>.</summary>
    public string? DumpGeneratedMap { get; private set; }

    /// <summary><c>--dump-ai</c>: a pure-data report over the five AI data families (patrol
    /// nets, <c>aiv</c> rosters, <c>ai.zrd</c> turrets, zeppelins, generators), no world, no
    /// scene. Scans every chapter/mission dir under the data root so its totals are the
    /// install-wide counts. An optional value restricts the nets/aiv/zeppelins/egen half to one
    /// chapter (turrets are one shared file and are always reported in full).</summary>
    public bool DumpAi { get; private set; }
    public string DumpAiChapter { get; private set; } = "";

    /// <summary><c>--dump-moonlit</c>: the moonlit candidate table. It lists every flown world
    /// whose dome draws a moon card, with its authored <c>SUNLIGHT</c> pair and night verdict. Pure
    /// data, with no world and no scene (<c>Tooling/Probes.Moonlit</c>).</summary>
    public bool DumpMoonlit { get; private set; }

    /// <summary><c>--dump-tilegrid</c>: build the chapter world, write the map-edge tile census
    /// and quit. The written twin of <c>--debug-tilegrid</c>, and strictly more: the
    /// overlay can only paint the tiles the extender ACCEPTED. A rejected border tile leaves a
    /// void strip through the continuation. On screen it is visible solely as the hole it
    /// causes, and here as a row saying which node and why.</summary>
    public bool DumpTileGrid { get; private set; }

    /// <summary>Where <c>--dump-tilegrid=</c> writes; empty means <c>./.scratch/</c> under a
    /// per-chapter name.</summary>
    public string DumpTileGridPath { get; private set; } = "";

    /// <summary><c>--dump-sticks</c>: log the SDL2 stick roster with each stick's control counts
    /// and resting reads, then quit. ⚠ Not in <see cref="SessionSpec.ScriptedBy"/>: the bundle's
    /// <c>--no-pads</c> would empty the Godot roster the gap-filler subtracts, and a hardware
    /// report has nothing to pin.</summary>
    public bool DumpSticks { get; private set; }

    /// <summary><c>--dump-sticks=&lt;seconds&gt;</c>: after the report, log every stick control that
    /// moves for that many seconds (1 to 120); 0 for the plain report.</summary>
    public int DumpSticksWatch { get; private set; }

    public bool DamageTest { get; private set; }
    public string DamageTestFilter { get; private set; } = "";
    public float DamageHd { get; private set; }
    public bool EffectsTest { get; private set; }
    public bool WeaponTest { get; private set; }
    public bool RunTests { get; private set; }
    public string RunTestsFilter { get; private set; } = "";
    public bool HudFontTest { get; private set; }
    public string HudFontTestText { get; private set; } = "GUNS 30: 2000  ROCKETS 06: 9";

    // ---- The texture census ---------------------------------------------------------------------

    public bool TexCensus { get; private set; }
    public string TexCensusFilter { get; private set; } = "";

    /// <summary>Whether a flag here asks for content, the probes' share of
    /// <see cref="SessionSpec.HasContentArg"/>. Every term only ever turns on during a parse.</summary>
    internal bool HasContentArg =>
        DamageTest || EffectsTest || WeaponTest || DumpTileGrid || ScreenshotPath != null || ExportGltfPath != null;

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg == "--dump-markers") { DumpMarkers = true; }
        else if (arg == "--debug-order-pad") { DebugOrderPad = true; }
        else if (arg.StartsWith("--dump-markers=")) { DumpMarkers = true; DumpMarkersPlane = arg["--dump-markers=".Length..]; }
        else if (arg == "--dump-weapons") { DumpWeapons = true; }
        else if (arg.StartsWith("--dump-weapons=")) { DumpWeapons = true; DumpWeaponsFilter = arg["--dump-weapons=".Length..]; }
        else if (arg == "--dump-loadout") { DumpLoadout = true; }
        else if (arg.StartsWith("--dump-loadout=")) { DumpLoadout = true; DumpLoadoutFilter = arg["--dump-loadout=".Length..]; }
        else if (arg == "--dump-flight") { DumpFlight = true; }
        else if (arg.StartsWith("--dump-flight=")) { DumpFlight = true; DumpFlightPlane = arg["--dump-flight=".Length..]; }
        else if (arg == "--dump-config") { DumpConfig = true; }
        else if (arg == "--damage-test") { DamageTest = true; }
        else if (arg.StartsWith("--damage-test=")) { DamageTest = true; DamageTestFilter = arg["--damage-test=".Length..]; }
        else if (arg.StartsWith("--damage-hd=")) { DamageHd = float.Parse(arg["--damage-hd=".Length..], CultureInfo.InvariantCulture); }
        else if (arg == "--effects-test") { EffectsTest = true; }
        else if (arg == "--hud-font-test") { HudFontTest = true; }
        else if (arg.StartsWith("--hud-font-test=")) { HudFontTest = true; HudFontTestText = arg["--hud-font-test=".Length..]; }
        else if (arg == "--weapon-test") { WeaponTest = true; }
        else if (arg == "--run-tests") { RunTests = true; }
        else if (arg.StartsWith("--run-tests=")) { RunTests = true; RunTestsFilter = arg["--run-tests=".Length..]; }
        else if (arg == "--dump") { DumpPath = ""; }
        else if (arg.StartsWith("--dump=")) { DumpPath = arg["--dump=".Length..]; }
        else if (arg == "--dump-generated-map") { DumpGeneratedMap = ""; }
        else if (arg.StartsWith("--dump-generated-map=")) { DumpGeneratedMap = arg["--dump-generated-map=".Length..]; }
        else if (arg == "--dump-mips") { DumpMips = true; }
        else if (arg.StartsWith("--dump-mips=")) { DumpMips = true; DumpMipsFilter = arg["--dump-mips=".Length..]; }
        else if (arg == "--dump-ai") { DumpAi = true; }
        else if (arg.StartsWith("--dump-ai=")) { DumpAi = true; DumpAiChapter = arg["--dump-ai=".Length..]; }
        else if (arg == "--dump-moonlit") { DumpMoonlit = true; }
        else if (arg == "--dump-sticks") { DumpSticks = true; }
        else if (arg.StartsWith("--dump-sticks="))
        {
            string want = arg["--dump-sticks=".Length..];
            DumpSticks = true;
            if (int.TryParse(want, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) && seconds >= 1)
            {
                DumpSticksWatch = Math.Min(seconds, 120);
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--dump-sticks={want} is not a number of seconds, dumping without the watch"));
            }
        }
        else if (arg == "--dump-tilegrid") { DumpTileGrid = true; }
        else if (arg.StartsWith("--dump-tilegrid=")) { DumpTileGrid = true; DumpTileGridPath = arg["--dump-tilegrid=".Length..]; }
        else if (arg == "--tex-census") { TexCensus = true; }
        else if (arg.StartsWith("--tex-census=")) { TexCensus = true; TexCensusFilter = arg["--tex-census=".Length..]; }
        else if (arg.StartsWith("--frames=")) { ScreenshotFrames = int.Parse(arg["--frames=".Length..]); }
        else if (arg.StartsWith("--shots=")) { ScreenshotShots = Math.Max(1, int.Parse(arg["--shots=".Length..])); }
        else if (arg.StartsWith("--screenshot=")) { ScreenshotPath = arg["--screenshot=".Length..]; }
        else if (arg.StartsWith("--poses="))
        {
            PosesPath = arg["--poses=".Length..];
            ScreenshotPath ??= System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(PosesPath));
        }
        else if (arg.StartsWith("--export-gltf=")) { ExportGltfPath = arg["--export-gltf=".Length..]; }
        else
        {
            return false;
        }

        return true;
    }
}
