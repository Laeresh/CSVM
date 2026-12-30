using System;
using System.Collections.Generic;
using System.Globalization;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> about the process rather than the session. It holds
/// where the data comes from, the packs and mods read, audio, vsync and focus. It also holds the
/// agent's control port, logging and the perf and memory probes. Filled by <see cref="SessionSpec.Parse"/> through
/// <see cref="Take"/> and <see cref="Resolve"/>, then read-only.
/// ⚠ Do not add a setter outside this type; a derived spec shares this record by reference.
/// </summary>
public sealed record HostSpec
{
    // The frame a bare `--hitch-inject=` (no `@frame`) fires at, in FrameCount's own space.
    // The wall-time margin this gives on the dev box is measured in docs/cli.md.
    private const int DefaultHitchInjectFrame = 300;

    internal HostSpec()
    {
    }

    // ---- Where the data comes from: override VALUES only, null = not given ---------------------

    /// <summary><c>--data-root=</c> verbatim. The precedence against <c>CSVM_DATA_ROOT</c> and the
    /// repo root, and the paths derived from the winner, are resolution.</summary>
    public string? DataRoot { get; private set; }

    /// <summary><c>--synthetic-data</c>: write an invented data tree into the scratch folder and
    /// read it in place of the data root. Off unless given. See
    /// <see cref="Tooling.SyntheticData"/>.</summary>
    public bool SyntheticData { get; private set; }

    /// <summary><c>--copy-game-files=&lt;source&gt;</c> verbatim: copy that source's game files
    /// into the data root (<c>Extraction/GameFileCopy.cs</c>) and quit. Null without the flag.</summary>
    public string? CopyGameFiles { get; private set; }

    // ---- Everything else ------------------------------------------------------------------------

    public bool Mute { get; private set; }

    /// <summary>Master output gain, linear, 0 (silent) to 1 (unattenuated). Null when
    /// <c>--volume=</c> was not given, which is what lets the <c>audio.volume</c> config key
    /// supply the value instead. An explicit flag always beats the tuning file.
    ///
    /// <para>Unrelated to <see cref="Mute"/>, which skips loading the audio subsystem entirely.
    /// At volume 0 every sound still loads, plays, counts and logs; it is simply inaudible.</para></summary>
    public float? Volume { get; private set; }

    /// <summary><c>--sound-range-scale=</c>: the multiplier on every positional sound's <c>RANGE</c>
    /// radii, read into <see cref="Mech3.Files.SoundFalloff.RangeScale"/> over config.json's
    /// <c>sound.rangeScale</c>. Null when absent. A value that is not a positive number is ignored
    /// with a warning.</summary>
    public float? SoundRangeScale { get; private set; }

    public bool NoVsync { get; private set; }
    public bool Perf { get; private set; }
    public bool GcTypes { get; private set; }

    /// <summary><c>--debug-finalizers</c>: <c>--run-tests</c> parks the finalizer thread for each
    /// suite and drains it at the suite's end (<c>Testing.FinalizerGate</c>).</summary>
    public bool DebugFinalizers { get; private set; }

    /// <summary><c>--debug-finalizers=run</c>: one gate over the whole <c>--run-tests</c> run,
    /// drained after the last suite, so a wrapper one suite drops stays unfinalized through the
    /// next.</summary>
    public bool DebugFinalizersAcrossRun { get; private set; }

    /// <summary><c>--debug-mem</c>: a <c>Utils.MemoryCensus</c> line after every <c>--run-tests</c>
    /// suite, and once a wall second in any other run.</summary>
    public bool DebugMem { get; private set; }

    public bool NoFocus { get; private set; }

    /// <summary><c>--control=&lt;port&gt;</c>: an agent drives this run over a loopback socket
    /// (<c>Tooling/ControlChannel.cs</c>). Null when absent.</summary>
    public int? ControlPort { get; private set; }

    /// <summary><c>--hd=</c>: the HD texture pack folder, under the data root unless rooted. Empty
    /// reads no pack. Null when absent, which leaves config.json's <c>textures.hd</c>.</summary>
    public string? Hd { get; private set; }

    /// <summary><c>--shader-list=</c>: the shader warm list's file, in place of
    /// <c>user://shader_warm.json</c>. Empty reads and writes none. Null when absent; a
    /// <c>--det</c> run then keeps none, so no golden depends on what earlier loads wore.</summary>
    public string? ShaderList { get; private set; }

    /// <summary><c>--hd-models=</c>: the HD model pack folder, under the data root unless rooted.
    /// Empty reads no pack. Null when absent, which leaves config.json's <c>models.hd</c>.</summary>
    public string? HdModels { get; private set; }

    /// <summary><c>--no-hd-models</c>: read no model pack, whatever <see cref="HdModels"/> or
    /// config.json names.</summary>
    public bool NoHdModels { get; private set; }

    /// <summary><c>--mods=</c>: the mods folder in place of <c>Mods</c>, under the data root unless rooted;
    /// its <c>Planes</c> folder holds the plane mods. Empty reads none. Null when absent.</summary>
    public string? Mods { get; private set; }

    /// <summary><c>--decals=</c>: the decal pictures folder in place of <c>Decals</c>, under the data
    /// root unless rooted. It survives <c>--det</c>, as <c>--mods=</c> does.</summary>
    public string? Decals { get; private set; }

    /// <summary><c>--hd-sounds=</c>: the sound pack folder, under the data root unless rooted. Empty
    /// reads no pack. Null when absent, which leaves config.json's <c>sounds.hd</c>.</summary>
    public string? HdSounds { get; private set; }

    /// <summary><c>--mod-folder=</c>: the modding folder of unzbd output this launch reads
    /// (<see cref="ModdingFolder"/>), beating the saved one. Empty names none. Null when absent.</summary>
    public string? ModFolder { get; private set; }

    /// <summary><c>--hitch-inject=</c>: a synthetic stall of known
    /// magnitude, in milliseconds. Every later item in the plan then has something deterministic to
    /// verify against instead of an incidental hitch. Null when the flag was absent.</summary>
    public float? HitchInjectMs { get; private set; }
    /// <summary>Whether the stall burns its time allocating and discarding 4 KB buffers rather than
    /// spinning the CPU, the <c>alloc:</c> value prefix. The buffers move the GC/allocated-bytes
    /// columns; the spin proves only the timing path. Meaningless when <see cref="HitchInjectMs"/> is null.</summary>
    public bool HitchInjectAlloc { get; private set; }
    /// <summary>The <see cref="Utils.HitchMonitor.FrameCount"/>-space frame ordinal the stall fires
    /// on, never the sim frame. The injector has to work with no session built at all (the
    /// launchscreen, <c>--viewer</c>). Meaningless when <see cref="HitchInjectMs"/> is null.</summary>
    public int HitchInjectFrame { get; private set; } = DefaultHitchInjectFrame;
    /// <summary>The <c>--log=</c> specs in command-line order. <c>--debug-anim</c>'s implied
    /// "anim:debug,sound:debug" is not one of them, that is resolution.</summary>
    public IReadOnlyList<string> LogSpecs { get; private set; } = Array.Empty<string>();

    /// <summary>Parse <c>--hitch-inject=</c>: <c>[alloc:]&lt;ms&gt;[@frame]</c>. The <c>alloc:</c>
    /// prefix is the allocation-burst form, which moves the GC/allocated-bytes columns. Its absence is
    /// the busy-wait form, which proves only the timing path. <paramref name="defaultFrame"/> is what a
    /// bare <c>&lt;ms&gt;</c> with no <c>@frame</c> resolves to.</summary>
    public static (float Ms, bool Alloc, int Frame) ParseHitchInject(string s, int defaultFrame = DefaultHitchInjectFrame)
    {
        bool alloc = s.StartsWith("alloc:", StringComparison.Ordinal);
        if (alloc)
        {
            s = s["alloc:".Length..];
        }
        int at = s.IndexOf('@');
        int frame = defaultFrame;
        if (at >= 0)
        {
            frame = int.Parse(s[(at + 1)..], CultureInfo.InvariantCulture);
            s = s[..at];
        }
        return (float.Parse(s, CultureInfo.InvariantCulture), alloc, frame);
    }

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg == "--perf") { Perf = true; }
        else if (arg == "--gc-types") { Perf = true; GcTypes = true; }
        else if (arg == "--debug-finalizers") { DebugFinalizers = true; }
        else if (arg == "--debug-finalizers=run") { DebugFinalizersAcrossRun = true; }
        else if (arg == "--debug-mem") { DebugMem = true; }
        else if (arg.StartsWith("--log=")) { LogSpecs = [.. LogSpecs, arg["--log=".Length..]]; }
        else if (arg.StartsWith("--data-root=")) { DataRoot = arg["--data-root=".Length..]; }
        else if (arg == "--synthetic-data") { SyntheticData = true; }
        else if (arg.StartsWith("--copy-game-files=")) { CopyGameFiles = arg["--copy-game-files=".Length..]; }
        else if (arg == "--no-focus") { NoFocus = true; }
        else if (arg.StartsWith("--control=")) { ControlPort = int.Parse(arg["--control=".Length..], CultureInfo.InvariantCulture); }
        else if (arg == "--no-vsync") { NoVsync = true; }
        else if (arg.StartsWith("--hd=")) { Hd = arg["--hd=".Length..]; }
        else if (arg.StartsWith("--shader-list=")) { ShaderList = arg["--shader-list=".Length..]; }
        else if (arg.StartsWith("--hd-models=")) { HdModels = arg["--hd-models=".Length..]; }
        else if (arg == "--no-hd-models") { NoHdModels = true; }
        else if (arg.StartsWith("--mods=")) { Mods = arg["--mods=".Length..]; }
        else if (arg.StartsWith("--decals=")) { Decals = arg["--decals=".Length..]; }
        else if (arg.StartsWith("--hd-sounds=")) { HdSounds = arg["--hd-sounds=".Length..]; }
        else if (arg.StartsWith("--mod-folder=")) { ModFolder = arg["--mod-folder=".Length..]; }
        else if (arg.StartsWith("--hitch-inject="))
        {
            (HitchInjectMs, HitchInjectAlloc, HitchInjectFrame) =
                ParseHitchInject(arg["--hitch-inject=".Length..]);
        }
        else if (arg == "--mute") { Mute = true; }
        else if (arg.StartsWith("--volume="))
        {
            // TryParse rather than Parse: a typo in a volume must not take the launch down with a
            // FormatException. The run is still perfectly usable at the default gain.
            string want = arg["--volume=".Length..];
            if (!float.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out float volume))
            {
                notes.Add(new SessionSpec.Note("core", $"--volume={want} is not a number (0-1), leaving the volume alone"));
            }
            else if (volume is < 0f or > 1f)
            {
                Volume = Math.Clamp(volume, 0f, 1f);
                notes.Add(new SessionSpec.Note("core", $"--volume={want} is outside 0-1, using {Volume}"));
            }
            else
            {
                Volume = volume;
            }
        }
        else if (arg.StartsWith("--sound-range-scale="))
        {
            string want = arg["--sound-range-scale=".Length..];
            if (float.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out float scale)
                && float.IsFinite(scale) && scale > 0f)
            {
                SoundRangeScale = scale;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--sound-range-scale={want} is not a positive number, ignored"));
            }
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The rules that read only this record, run by <see cref="SessionSpec.Parse"/> at the
    /// point its own resolution reached them, so the notes keep their order.</summary>
    internal void Resolve(List<SessionSpec.Note> notes)
    {
        // --mute never builds the audio subsystem, so there is no bus carrying anything for a gain
        // to attenuate. Neither flag is cleared, the result is silence either way. A run asking
        // for both wanted the sounds to still play, and would not get them.
        if (Mute && Volume != null)
        {
            notes.Add(new SessionSpec.Note("core", "--mute skips loading audio entirely, so --volume has nothing to attenuate; drop --mute to hear the sounds counted and logged"));
        }
    }
}
