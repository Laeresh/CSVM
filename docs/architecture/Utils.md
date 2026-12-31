# Utils

The things every subsystem depends on: the clock, the log, the seed. Changing one of these changes determinism repo-wide; read `docs/verification.md` first. `Utils` is a leaf: no file here names a `Flight`, `Session` or `Effects` type.

One `## src/...` entry per module, body at most 8 lines, 12 for the highest-traffic modules.

Traps do not live here; the rule is in `docs/architecture.md`.

## src/Utils/CullLayers.cs
The visual-layer bits shared across the world build, effects and the display rig: the Enhanced sun,
the spyglass sun, the flat-sea marker, layer 1, the headset layer, the head overlay and the world
flare band. They live here so `Mech3` and `Effects` can name them without depending on
`Display.SplitScreen`, which keeps the private per-player, own-airframe and first-person bands and
builds the masks.

## src/Utils/CollisionLayers.cs
The named physics collision layers, world, aircraft and moving hull, plus the combined mask. The first and only
place a layer bit is given a meaning; a new layer goes here rather than inline at a collider.

## src/Utils/IRayQuery.cs
The ray half of the seam onto the live physics world, with the `RayReport` a cast answers with. A
caller that asks for a line of sight and nothing else takes this one, as a carried turret does.
`Flight/Airframe/IWorldQuery.cs` extends it by the sweep and the overlap test, which name an
airframe's collision parts.

## src/Utils/GodotRayQuery.cs
`IRayQuery` over Godot's `DirectSpaceState`. It resolves the wrapped node's world at each call rather than
caching it, since the node may be bound before it joins the tree, and holds its one reused query object.
`Flight/Airframe/GodotWorldQuery.cs` extends it by the sweep and the overlap test.

## src/Utils/HoldToRepeat.cs
Tap-versus-hold timing for a single button: `Press` arms the timer, `Tick(dt)` returns true once
the initial delay has elapsed and then once per repeat interval until `Release`. A zero repeat
interval fires every tick after the delay, which is the pause transport's "hold to step every
rendered frame"; a nonzero one is `MenuInput`'s d-pad initial-delay and repeat-rate shape, driven
through `MenuInput.StepAxis` for both cursor axes. Engine-free, so it decodes without a device.
Read `TapHoldButton.cs`, which wraps it for the tap-or-hold split.

## src/Utils/TapHoldButton.cs
One button carrying two actions, split by how long it is held. Feed it the button's LEVEL each
frame; it edge-detects, times over `HoldToRepeat`, and answers `TapHold.Tap` / `Hold` / `None`.
Engine-free: the input read stays with the caller, which is what makes the decoding unit-testable
when the device is not. Pinned by the `target-input` suite.

## src/Utils/GameClock.cs
The session's simulation clock: `BeginFrame(wallDelta)` sets `Steps` and `Dt`, and `GameSession`
turns those into requests to `SessionSimulation`, so pausing, single-stepping and fixed-dt replay
all enter through one ordered step. Modes are Realtime, FixedAccum (the interactive anim lab) and
FixedStep (scripted runs and `--det`); `Halted`, `SimHeld`, `AuthoredAnimationHeld` and
`StartHeld` (a network flight waiting for every machine to load) are orthogonal holds, each carrying its own rule at its own field. `HeldDt` is the time a frame
still spends while a pause or a cutscene hold stops the step. Published as `GameClock.Current`,
session-scoped and nulled on teardown, where null reads as the raw frame delta. Read
`RenderPoses.cs` for the render half of the same tick and `ShaderTime.cs` for the shaders' view.

## src/Utils/RenderPoses.cs
The render half of the fixed-tick simulation, shared by every subsystem that moves something visible. A
realtime session advances poses on the 60 Hz physics tick while the display redraws at its own rate, so a
pose drawn raw is held for a frame and then jumps. Two consumption shapes over one gate and one fraction: a
node writer calls `Record(node)` right after writing the node and `Draw()` places it between the last two
simulation poses, while a subsystem holding its own coordinates (`Projectile`'s rounds) reads `Fraction` and
interpolates its own pair. `Reached` holds a `Puffer`'s newest puffs back until the drawn host is there.
`Restore(tick)` opens every physics callback, so nothing the simulation seeds from a node's transform can
observe a drawn one. Realtime only; elsewhere `Fraction` is 1 and every path is an identity rewrite.

## src/Utils/LineBreaks.cs
Where a line of text may break. A space is always a break; between two characters where either is
Japanese or Chinese (U+2E80 and up) is one too, since the localized game data writes those without
spaces. The kinsoku rules hold a closing mark or small kana off the start of a line and an opening
bracket off its end. `ComposedBoardView` (newspapers, briefings, map objectives) and `SubtitleLine`
wrap greedily over these pieces.

## src/Utils/Lines.cs
The remake's own player-facing lines: `Lines.Text("lobby.team_first")` reads `team_first` from
`CSVM/data/text/<language>/lobby.json`, `Lines.Format` fills its `{0}` slots, and `Lines.Texts` reads
a list. `Lines.Numbered` keeps the filled line, for a caption drawn each frame with a number from a small
range. The launch binds the language from the install's string table
([`src/Mech3/Files/UiStrings.cs`](Mech3.md)), the system's language only while there are no game files. A
line the language lacks reads in English, so a new language is a new folder and one arm in `Use` and
`OfResource`. The original's own rows come from `UiStrings` and `Messages` instead.

## src/Utils/Log.cs
The diagnostic log: `Log.Info("world", $"…")` and its `Warn` / `Error` / `Debug` siblings over a
fixed category vocabulary and four levels, with two sinks that have different jobs. The console is
the human's view and stays quiet by default; the `<mode>-<stamp>.log` file is the machine's and
always takes everything, line-flushed. `DirectoryFor` decides where that file lands, in one place:
`.scratch/logs/` in a repo run, a plain `logs/` beside the exe in an exported build. `ConsoleSink`
and the scoped `PushConsoleSink` redirect console lines, so a plain class that logs is callable
without an engine. Categories, levels, the file-line grammar, the `--log=` filter and the sink
path: [../org/logging.md](../org/logging.md). `HitchSidecar.cs` shares this sink's stem.

## src/Utils/FolderOpener.cs
Shows a folder in the system file browser: `Open` creates it if missing, hands it to
`OS.ShellOpen` (a directory path opens the file browser on Windows and Linux alike) and logs the
open or the failure under `core`. In Game Mode (`SteamOs.cs`) it refuses before the shell and logs
the refusal, since gamescope shows no file browser and the shell still answers `Ok`. It returns a
`FolderOpenResult` (opened, failed or refused, and the path), so a caller's screen tells a refusal
from a failure; `Shell` is the seam a suite records. The two folder icons in
`UI/Screens/BuildStamp.cs` and `Sticks/StickScreens.cs`'s profiles folder button go through it.

## src/Utils/LocalNetworks.cs
The IPv4 networks this machine sits on, for the LAN search: `Ipv4()` lists the address and mask of
every adapter that is up and not the loopback, and an empty list when the system will not say, so a
search still asks at the limited broadcast. It lives here because `CSVM.Net` may not name
`System.Net`, and Godot's interface list carries no masks. `Launch/NetFlight.cs` hands it to the door as
`UI/Menu/LanDoor.cs`'s `Networks`; `Net/LanBroadcast.cs` turns it into addresses.

## src/Utils/HostAddress.cs
The addresses a host names to its guests. `StableGlobalIPv6()` is the first global unicast IPv6
address that is neither temporary (a privacy address) nor deprecated, so never a ULA, link-local
or Teredo one; `LanIPv4()` is the private IPv4 address on an adapter with a gateway. Windows reads
`SuffixOrigin` and the DAD state, Linux reads `/proc/net/if_inet6`, and neither read throws.
`Choose`, `ChooseLan` and `ParseLinuxTable` take data, so a unit test supplies the candidates.
`EnetTransport` binds the stable address, and `NetCarrier` hands both reads to the door.

## src/Utils/MasterAddress.cs
A master server's address as the options file and `--master-server=` spell it: `Parse` takes an
http or https URL or a bare host name (which takes https), keeps a path prefix, and refuses a
query or another scheme; `At` is the URL of a path under it, a socket's in the ws or wss scheme of
the same security. Plain text work over `Uri`. Read `MasterWireTests.cs`.

## src/Utils/BuildVersion.cs
The build's own version, read once from `application/config/version` in `project.godot`, which is
the number's one home. Three surfaces state it back so a report names its build without being
asked: `Log.Open` writes it as the log file's first line, `UI/Screens/BuildStamp.cs` draws it in the menu's
corner, and the Windows export preset stamps it into the exe's file properties (`ExportRelease.ps1`
reads the same key to name the zip, and refuses an export whose exe does not carry it). Reads
`ProjectSettings`, so it resolves only inside a running engine, which is why `Log.Open` takes the
version as an argument instead of reading it.

## src/Utils/ReleaseCheck.cs
One GET of GitHub's `releases/latest` per launch, on the thread pool with a timeout, answering a
`Release` (tag and release page) when the tag parses above `BuildVersion.Current`. `Launcher`
starts it only in an exported, non-`--det` run with the `updates.checkReleases` config key on (the
default), so no editor run, suite or agent sends it. Every failure is one info line and a null
answer. `UI/Screens/BuildStamp.cs` polls the task on the frame and shows the line. The check
downloads nothing. Read `ReleaseCheckTests.cs` for the comparison and the answer's checks.

## src/Utils/ShaderTime.cs
The GPU's view of the clock: the `csky_time` global shader uniform (seconds), registered once in
`Launcher._Ready` and written once per rendered frame from `GameClock.Time`. Every animated
shader this project generates reads it instead of Godot's `TIME`.

## src/Utils/StartupProfile.cs
The always-on startup timing report: one `[perf] startup …` line per session build, split into the
phases the build spends its time in. `Mark()` and `Record(phase, mark)` are ambient statics over
`Current`, so the shared build code (`WorldSession`, which the test harness also drives) records
without being handed an accumulator. `Phases` is a read-only view of the same accumulator for a
caller that wants to aggregate the spans without emitting the line, which is how
`src/Testing/PhaseAttribution.cs` reads a harness build. Line grammar, the phase rules and the
`boot` / `rest` / `first_frame` terms: [../org/startup-profile.md](../org/startup-profile.md).

## src/Utils/LoadProgress.cs
The load screen's progress while a build holds the frame loop: the original's sixteen authored
milestone fractions, one per `LoadStep`, a monotonic setter that no step can drag backwards, and a
wall-clock pump throttled to one repaint every 0.1 s. The throttle holds off only a step that left the bar where it was, since our phases can cross ten milestones inside one window and a bar the build skips past shows its first fraction and then the mission; `Trace` and `Draws` are the read-back, every step against the build's own wall clock with the undrawn ones marked.
Ambient over `Current` for the reason `StartupProfile` is, so `Launcher`, `GameSession` and `WorldSession` report a boundary they have crossed without being handed a sink, and a launch with no screen over it draws nothing at all.
Engine-free: `FillPixels` and `FrameAt` are the bar's pixel clip and the propeller's frame, and
`UI/Screens/LoadBoard.cs` is what turns them into a drawn frame. Decode:
[../org/loading-screen.md](../org/loading-screen.md).

## src/Utils/LoadGate.cs
The gate the load screen holds closed while it stands, a network flight's held board included.
`UI/Screens/LoadBoard.cs` closes it on entering the tree and opens it on leaving, counted, so a
second board or a theater rehost cannot open it early. The readers are `Bindings/PlayerActions.cs`
(nothing resolves, and a control held through the drop reads released until it reads under half
travel, `ActiveDevice.PressTravel`), `Bindings/Pads.cs`'s `InputBlocked`, `UI/Boards/ScreenPointer.cs`,
`UI/Boards/MenuInput.cs`'s direct Backspace and Delete (read down, so one held through is no press),
`UI/Screens/MenuSeatDevices.cs`'s join board (primed as the gate opens) and `Launch/LaunchAudio.cs`'s
mute over `Changed`; the board stops root events. Engine-free. Read `UI/Screens/LoadBoard.cs` next.

## src/Utils/StartCover.cs
The ramp behind the cover a session starts under: opaque while the world is still assembling, then
up from a dark tone over about a second once the session reports the first frame the player is
meant to see. Owns the tone, the fade length, the clamp on the huge delta a blocking build hands
the frame that closes over it, and the hold cap that releases a cover no session ever answers. A
`--det` run builds a disabled ramp that covers nothing, so no pinned golden and no `--frames=N`
shot sees it. Engine-free; `UI/Screens/SessionStartFade.cs` paints it and `Launch/Launcher.cs` owns when
one is raised.

## src/Utils/HitchMonitor.cs
The always-on frame-hitch detector, ticked by `Launch/FrameInstruments.cs` every frame in every mode: a frame costing
far more than its recent neighbours gets a `HitchRecord` assembled for it, describing the frame's
cost split, its engine counts as absolutes and as deltas, its GC activity, the ring of frames
leading up to it, and the named work `PerfSample` attributed. It only detects, and nothing is
logged from here, so a clean run is silent and `HitchSidecar.cs` owns the write path. Godot-free by
construction (the caller samples the engine counters into a `FrameCounters` and hands them in), so
the trigger and its edges unit-test off-engine. Trigger formula, the `hitchMonitor.*` keys and the
record's fields: [../org/hitch.md](../org/hitch.md).

## src/Utils/HitchSidecar.cs
`HitchMonitor`'s write path: a tripped record is copied, never referenced, into a small
preallocated queue and drained a few seconds later to one `[perf] hitch …` line plus one JSON line
in `.scratch/logs/<mode>-<stamp>.hitches.jsonl`, which shares the main log's stem. Writing off the
hitching frame is the point, since a string interpolation and a file write are avoidable
allocation-heavy work at the worst possible moment. A record is all numeric apart from the site
names, so the JSON is hand-written rather than serialized. Line grammar, the JSON shape, the
`hitchSidecar.*` keys and the flush behaviour: [../org/hitch.md](../org/hitch.md).

## src/Utils/PerfSample.cs
Ambient timed leaf scopes: `using (PerfSample.Scope(PerfSite.DebrisSpawn))` adds its wall time to
that site's total for the frame in progress, and any code path can do it without knowing the
monitor, the readout, or whether anything is listening. Statics over a preallocated per-site array,
the same ambient shape `StartupProfile` uses and for the same reason, since a scope several call
layers down cannot be handed an accumulator. `Launch/FrameInstruments.cs` calls `EndFrame()` where it stamps
the frame's wall cost, so the scopes and the `frame_ms` they ran inside describe the same span. The
site vocabulary, the seeded call sites and the attribution terms a record carries:
[../org/hitch.md](../org/hitch.md).

## src/Utils/PaneReadback.cs
One frame of a viewport read back without stalling the frame that asks: the Danger Zone camera's
own viewport (`Flight/Modes/DangerZonePhotograph.cs`), a pilot's pane where no frames draw, and the
screenshot key's frame, where a synchronous `GetImage` and encode of a 5120x1440 pane cost over a
second. It copies the render target through `RenderingDevice.TextureGetDataAsync`, on the render
thread since only that thread may call the device, and a worker builds the image (RGB8 for an
opaque viewport, as `GetImage` answers) and runs the caller's continuation, which defers to the main
thread for anything touching the scene. No rendering device, or a render target other than RGBA8,
falls back to the synchronous read.

## src/Utils/MeasuredRenderTime.cs
The root viewport's measured render CPU and GPU times for `Launcher`'s per-frame counter read, which
feeds `HitchMonitor`, the perf readout and `--perf`. Under the separate render thread Godot's two
getters each wait for the previous draw, so a call queued on the render thread publishes the pair
and the frame takes the latest one, a draw older than a synchronous read. On one thread the read is
direct. Why the wait matters: `docs/verification.md` PERF-43.

## src/Utils/SceneCopy.cs
A node subtree's copy for the three places that duplicate one in play: the splitscreen cloud decks
(`Launch/GameSession.cs`), the staged chute figures (`Session/World/WorldSession.cs`) and the glTF
export (`Tooling/GltfExporter.cs`). `Duplicate()` builds each geometry node's property list, which
under the separate render thread queues a call that writes into the caller's finished stack frame
and kills the process. The copy reads a geometry node's properties off its class, then its
metadata, surface materials and blend shapes; other nodes copy through their own list. Instance
uniforms stay behind, as under `Duplicate()`.

## src/Utils/TextureUpload.cs
Every hand-over of an `Image` to a texture: the archive's textures, generated cards and HUD art at
creation, and the repaints (ground shadow, light table, movies, the alpha-depth follow). Under the
separate render thread an update is queued and read later, and a headless run queues creation too,
so each upload builds its own Image. `Create` makes a texture and `Replace` hands it the next
picture, holding each Image by a second native reference until the render thread lets go, so that
thread never swaps the C# wrapper's GC handle, a swap that races the main thread and the finalizer.
`Create` takes `callerKeeps` for a picture the caller still owns.

## src/Utils/BlockCompression.cs
Colour textures block-compressed before upload: BC1 when opaque, BC7 with alpha. Each result is
cached under the user folder by its pixels' hash, and an HD replacement also by a name index of its
pack file, so a hit reads no PNG. The editor encodes with Godot's `Image.Compress`; an export uses the
native `csvm_bc` library (bc7enc_rdo, `native/csvm_bc`) beside the executable, or BCnEncoder.Net
without it and on macOS. A flight's miss uploads uncompressed and swaps in once encoded off thread.

## src/Utils/TextureCompressionSetting.cs
The VIDEO page's texture compression switch (`on`/`off`), with `--texture-compression=` over the saved
option over the config key. `--det` falls back off, so no golden reads one machine's cache. Textures
upload at a load, so a change applies at the next one.

## src/Utils/SwitchProfile.cs
The live graphics-mode switch's stopwatch: `EnhancedLook.Switch` and `GameSession.ApplyGraphicsMode`
mark each step, and the switch's log line carries the steps that cost a millisecond. A step that
blocks on the renderer shows the wait there, which is how a compile the switch queued surfaces.

## src/Utils/WallCostBank.cs
One `--perf` cost meter: the open/close bracket, the banked wall milliseconds, the worst single
span, the spans that closed, and a tally carried alongside them (the planes an AI walk stepped).
`PhysicsTickCost`, `ProcessPassCost` and `AiStepCost` are three instances behind static facades
that name their own terms and drop the slots their readout does not print, so the drain semantics
are written once: a close with no open standing banks nothing, a reset drops a half-open span, and
a span still open at the drain is carried into the next window; an optional timestamp source lets a
test assert all three by value. `WallCostBracket` opens or closes one end of a pair, named from the
bank's label and pinned to an extreme of the process or the physics priority order.

## src/Utils/PhysicsTickCost.cs
The wall cost of one whole Godot physics tick and how many ticks a wall second actually got,
measured by two `WallCostBracket` nodes pinned to the extremes of the physics priority order so
the pair spans every `_PhysicsProcess` callback in the tree. `Take()` drains the window as total
milliseconds, the worst single tick in it and the tick count; `NominalHz` turns that count into the
sim seconds a wall second bought, which is what shows a sim running at half speed. Godot's
`TIME_PHYSICS_PROCESS` monitor answers neither question, and the misreading it invites is
`docs/verification.md` PERF-1.

## src/Utils/ProcessPassCost.cs
The wall cost of one whole `_Process` pass, measured by two `WallCostBracket` nodes pinned to the
extremes of the process priority order so the pair spans every `_Process` callback in the tree.
`Take()` drains the window as total milliseconds, the worst single pass in it and the pass count
the `--perf` window means over; a caller reading from inside the pass gets the frame in progress in
its next window instead. `PhysicsTickCost` above is the same bank around the physics tick. Godot's
`TIME_PROCESS` monitor answers neither question, and the misreading it invites is
`docs/verification.md` PERF-1.

## src/Utils/EngineGapCost.cs
The frame time no scene-tree callback owns, banked by the same `WallCostBracket` nodes as the two
pass meters above: the gap after a physics tick (the tree's end-of-tick flush and the physics
server's step), and the gap after the process pass, split at the rendering server's
`frame_pre_draw` and `frame_post_draw` signals into the end-of-frame flush (deferred calls, every
queued `_Draw`, transform notifications), the draw with its present, and the idle rest. `--perf`
hooks the two signals and prints the four terms per frame, so they and the two pass terms sum to
`frame_ms`. Rules: `docs/verification.md` PERF-40, and PERF-43 for the separate render thread.

## src/Utils/AiStepCost.cs
The wall cost of the flight roster's AI walks and how many aircraft they walked, banked by an
`Open`/`Close` pair around `SessionSimulationRuntime.StepCapturedAiAircraft` rather than by bracket
nodes, since no priority order isolates the walk from the callback it rides. It is the only
`--perf` term that attributes frame cost to the AI: `proc_ms` and `phys_tick_ms` bracket whichever
callback the clock mode makes the walk ride, so a plane-count sweep otherwise reads only as a
whole-frame differential. The plane count rides the bank's tally slot, so `ai_planes` comes off the
same bracket as `ai_ms`, which divides its total by FRAMES rather than walks.

## src/Utils/PhaseCost.cs
A row of named WallCostBank slots, one per phase of a pass: only one is open at a time, and opening the next closes
the one before it. SimPhaseCost is the row SessionSimulation.Enter and AnimRuntime's physics advance feed, one slot
per phase, printed as sim_ms= divided by the window's TICKS so it reads beside phys_tick_ms; ProcessSiteCost is the
row a using scope at the projectile pool's, animation runtime's, aircraft's, emitters' and session's _Process feeds,
as proc_sites_ms= divided by FRAMES beside proc_ms. Each slot prints mean/max, the max the longest single span, so a
stall names its slot; the gap to the whole-pass term is unnamed. Each slot also banks the BYTES allocated inside it,
drained by the same TakeRow and printed by AllocRow as sim_alloc_b=, since a millisecond figure names where a GC pause
landed and never what earned it (verification PERF-34).

## src/Utils/GcTrace.cs
The `--perf` GC readout: one `[perf] gc` line per ten wall seconds carrying the pause the process
spent, the collections it spent it in, the bytes allocated, and how many FINALIZABLE objects died,
read off the runtime's own `GCHeapStats` event through an `EventListener` on the GC keyword. The
finalizable count is the figure a change to the frame path moves, and pause per wall second the
figure it is judged on; every line carries process uptime so the world-build regime is excluded by
uptime rather than by guesswork. What the two numbers mean and why the per-collection pause is the
wrong one to read is `docs/verification.md` PERF-19 and PERF-20. Under `--gc-types` the listener
runs Verbose and adds a `[perf] gc-types` line naming the allocation sampler's most-seen types.

## src/Utils/MemoryCensus.cs
The `--debug-mem` readout: one line of `key=value` terms splitting the process's memory by holder.
Private bytes and their peak come from the process; the managed heap from the GC; Godot's own
allocations, texture, buffer and video memory and the object, node and pipeline counts from its
`Performance` monitors. The caller hands in the shader cache's count, which this layer cannot read,
so every line has one shape. Private bytes well above the named holders is native memory no Godot
monitor counts: on the development machine's Vulkan driver, mostly each compiled shader's variants
(`analysis/shard-memory/FINDINGS.md`). It opens a process handle, so it runs at a suite boundary
or once a wall second, never every frame.

## src/Utils/ShaderCensus.cs
Every shader text a suite hands to Godot, as hashes in that suite's `test-report.json` row. A
headless process compiles none of them, so `RunTests.ps1` holds the headless shards' texts against
the windowed ones'. `ShaderTwins.Pooled` and `Rewrite` note theirs, and so does each effect that
makes its own `Shader` (ocean, wind streaks, heat shimmer, precipitation, fog-volume cards); a new
`new Shader { Code = ... }` site notes its text too, or a headless suite could make a shader no
windowed process ever compiles. Collects only between the harness's `Begin` and `Take`.

## src/Utils/ShaderOrder.cs
Finds a shader text that takes a derivative after a `discard`: `dFdx`, `dFdy`, `fwidth`, or a
`texture()` whose sampler has mip levels. The result is undefined there. NVIDIA and lavapipe keep a discarded pixel
running and show nothing. On AMD the mip level then changes from render to render, so a dithered surface shimmers and
no golden of it repeats. Godot's scene shader takes derivatives of its own after the text, for the edge
`ALPHA_ANTIALIASING_EDGE` switches on, and its scissor discards first, so that pair counts too (`docs/org/textures.md`).
The checker follows `fragment()` and `light()` through the functions they call and through `res://` includes. The suite
`shader-discard-order` holds every generator to it, with the fade copy, the burning canvas and the driven car edited
out of each text, and `TestHarness` every text a suite hands to Godot.

## src/Utils/Rng.cs
The session's randomness policy: one master seed and a named generator per subsystem derived from
it, independent across subsystems so a draw added to one cannot shift another's. The stream names
are the `public const string` fields on `Rng` itself, each carrying the reason it is its own
stream; `Bots` and `BotField` exist because only the host builds a network bot's pilot and seats
its field, so those draws must stay off any stream both ends share. `Reset(master, pinned)` runs once per session build, before anything draws; `Stream(name)`
is the shared generator, `SeedFor` / `IntSeedFor` the pure seed, and `NewIntSeed` /
`NewSystemRandom` a per-instance stream off the subsystem's own. Unpinned, the master comes from
`TimeSeed()` so the shipped game keeps its variety; a scripted flag implies `--det` and pins it.

## src/Utils/EffectPools.cs
The `CSVM/data/effect_pools.json` reader: how many copies of each effect-template ROOT the
world-effects stage builds. Hand-authored engine config, in a file rather than a `const` because it
is invented; the original copies its template per CALL_ANIMATION and has no such number, so any
finite pool is our approximation and the user must be able to move it without a rebuild. Three
sections for three namespaces: `roots` / `default` (the world stage, per-player scaled),
`localCallRoots` (library-root clones) and `crashRoots` / `crashDefault` (the per-player crash
rig). `SlotsFor(root, players) = clamp(base + perExtraPlayer × (players − 1), 1, maxSlots)`, and
`UnknownRoots` / `UnknownCrashRoots` name an authored root the derived stage set does not carry.

## src/Utils/Config.cs
Dev-facing tuning-override layer: static `Config` parses an optional sparse `res://config.json`
(beside the executable in an exported build, `ExportedPath`), and the typed getters (`GetFloat` / `GetInt` / `GetBool` / `GetString`) return the file's value for
a present key, else the caller's in-code `const` default, read through at the point of use. Keys
are `moduleCamelCase.fieldCamelCase`, grouped one nesting level in the JSON and flattened to
dot-keys. Nothing writes the file and `config.json` is git-ignored, so the consts stay canonical;
querying a key is also what registers it for `--dump-config`, with the default the caller passed.
`FloatOverride` answers null where the file names no value. `Config` names none of the modules
that read it: the startup read of every key is `Launch/TuningWarmup.cs`.

## src/Utils/EffectsLevel.cs
The original's graphics EffectsLevel option as a config key (`graphics.effectsLevel`: `high`,
`medium` or `low`, default `high`), and the one global it drives today:
`csky_clutter_fade_scale_sq`, the squared distance scale every templates-clutter fade and the
`fvol` cloud field's own fade multiply into their camera distance. The level's meaning and direction:
[../formats/templates.md](../formats/templates.md). A second key, `graphics.clutterFarFade`, is the
remake's own switch: false resolves the global to a never-fades scale, so clutter draws out to the
fog instead of ending at the authored metres. Enhanced mode scales it by
`WeatherRig.EnhancedFogScale()` times `ViewDistance.EnhancedReach()`, squared. Read `ClutterBuilder` and `MapEdgeExtender` next.

## src/Utils/GraphicsMode.cs
The opt-in enhanced-lighting mode's setting (`original` or `enhanced`, default `original`),
resolved at launch by `Launch/LiveSettings.cs` into the single boolean `GraphicsMode.Enhanced` every scene builder
reads. `Set` is the live switch (`EnhancedLook.Switch`), and `SwitchLocked`, true in a network
session, refuses one. `--graphics=` beats the saved `graphicsMode` option (`OptionsStore`), which
beats the `graphics.mode` config key, which beats the default; an unknown word at any layer warns
and falls back. `--det` drops both machine-state layers and keeps only an explicit `--graphics=`,
which is how a golden or a deterministic capture pins the mode on purpose. The mode itself is
written up as a divergence in `docs/architecture/Spec.md`.

## src/Utils/WordSetting.cs
One word setting's descriptor, each setting's `Lookup`: its words, config key, flag, options-file field (`SavedField`), labels,
detail, `Fallback` over a `SettingContext` (`--det`, the mode, the panes) naming its own rule,
`Take` (where the word is stored) and live-apply hook over `ILiveWorld`, one surface for every setting (the sun, the session's follow).
`Resolve` takes the flag, then the saved word, then the config key, then the fallback; a retired word in `Legacy` reads as the word it
maps to (`Known`, which the flag parser and the options file share too), a word outside the list falls through, a key spelling
the fallback reads as it, and an unknown config word the lookup reaches warns. `ResolveFrom` keeps its inputs, so `Refresh` resolves again
only when a moved mode or pane count moves the fallback of a setting already resolved, and `Retake` lets the render scale follow the
anti-aliasing method. `SourceName` spells a source, or the fallback's rule, for a log line. The registry is `WordSettings.cs`.

## src/Utils/WordSettings.cs
The registry of word settings, in resolve order, and `WordValues`, one word per registered setting with value equality: the options
file's, a screen's staged ones, an apply's and a command line's. `OptionsStore`, `Spec/SessionSpec.cs`, `UI/Menu/OptionsChoices.cs`, the
VIDEO page's word rows, `Launch/LiveSettings.cs` (`ResolveLaunch` at startup, `ResolveAll` on an apply, then `ApplyAll`), `Launch/EnhancedLook.cs`
(`FollowMode` on a live switch) and `Launch/GameSession.cs` (`FollowPanes`) walk it. `ReadSaved` is the words' `--det` guard. A new setting
is its own file, one line in `All` and an authored VIDEO row where it shows there; one that changes a session build adds it to
`EnhancedLook.FollowWordSettings`.

## src/Utils/AntiAliasingSetting.cs
The anti-aliasing method, a VIDEO page display setting over `DisplayWords.AntiAliasingChoices`: `off`, `fxaa`, `smaa`,
`taa` or `fsr2`. `Resolve` runs `WordSetting` over its flag (`--anti-aliasing=`, else the VR profile's word under a headset, `LiveSettings.Flags`), the saved `antiAliasing` word, then the `graphics.antiAliasing` config
key, then `DefaultFor` the graphics mode, which is `off` under Original and `taa` under Enhanced. A chosen method is
written whichever mode won, since only the default follows the mode. The resolve runs at launch after `GraphicsMode.Resolve`, and again
on a live mode switch or an Options apply, landing in the static `Method` and `Word`, whose one reader is `ViewportQuality.Apply`;
`LiveSettings`' `[world] graphics mode:` line announces the word and its source. FSR 2.2 refuses a render scale above native, which
`RenderScaleSetting.ClampFor` applies; its registry `Take` has the stored scale taken again under the new method.

## src/Utils/ShadowQualitySetting.cs
The Enhanced sun's shadow quality, a VIDEO page row over `Words` (`off` to `ultra`). `Resolve` runs `WordSetting` over `--shadow-quality=`,
the saved `shadowQuality` word, the `graphics.shadowQuality` key, then the fallback: `ultra` under `--det`, otherwise
`FallbackFor(integrated, panes)`, which is `ultra` on a discrete GPU, `high` on an integrated one (the Steam Deck) and `off`
there at three or four panes (rule `default_integrated_gpu_panes`). `Pick` is the same lookup without the store. `Launch/GameSession.cs`
re-resolves it through `WordSettings.FollowPanes` as its rigs are built and at its exit. Each word maps to a `SunShadowPlan`: whether the sun
casts, its angular distance and blur, and the renderer's soft filter and atlas edge. `ApplyTo` is the one writer, called by
`EnhancedLook.ApplyShadowQuality` at the sun's build and by the live-apply hook on an Options apply, under `HardShadows` (`--no-soft-shadows`); it writes nothing on the faithful path and bumps
`Revision`, which the cockpit pass re-copies the sun on. Why each level stands where it does: `analysis/screen-dither/FINDINGS.md`.

## src/Utils/WaterQualitySetting.cs
The Enhanced sea's water quality: `flat`, the sea-level sheet the faithful path draws, or `waves`, the wave ocean
(`Effects/Ocean.cs`) in its place. `Resolve` runs `WordSetting` over `--water-quality=`, the saved `waterQuality` word,
the `graphics.waterQuality` key, then `DefaultFor(det)`: `waves` under `--det`, otherwise `FallbackFor(integrated)`,
which is `flat` on an integrated GPU (`ShadowQualitySetting.IntegratedGpu`) on any OS, so the Steam Deck runs flat, under
the rule `default_integrated_gpu`. `Pick` is the lookup without the store.
`Launch/LiveSettings.cs` resolves it at startup and on every Options apply, then its live-apply hook (the session's follow, `EnhancedLook.FollowWordSettings`) has
`Launch/GameSession.cs` build or drop the ocean, which reads `DrawsWaves`. The VIDEO page shows it as the Ocean Waves box.

## src/Utils/VegetationQualitySetting.cs
The Enhanced vegetation's quality: `original`, the clutter as the faithful path stamps and draws it, or `rich`, the remake's
richer vegetation over the same stamps. It resolves as `ShadowQualitySetting` does: `--vegetation-quality=`,
the saved `vegetationQuality` word, the `graphics.vegetationQuality` key, then `rich` under `--det` and otherwise
`FallbackFor(integrated, panes)`: `original` on an integrated GPU (the Steam Deck) drawing two or more panes, under
`default_integrated_gpu_panes`, and `rich` otherwise, whatever the OS. A splitscreen session resolves it again (`WordSettings.FollowPanes`).
The clutter reads `RichOn`, the word and the Enhanced mode together, never the word alone, so the faithful path stays Original.
A live change runs `EnhancedLook.FollowWordSettings`, which has `Launch/VegetationStage.cs` recut the clutter and the map edge's copies
(`Follow`); a mode switch recuts them too. The VIDEO page shows it as the Vegetation dropdown under View Distance.

## src/Utils/VegetationModelsSetting.cs
How far the Rich vegetation draws its near 3D models (`Mech3/Vegetation/VegetationModels.cs`): `off`, `near` (400 to 600 m, the default),
`far` (600 to 900 m), `veryfar` (900 to 1350 m) or `extreme` (1200 to 1800 m); `VegetationModels.BandFor` holds the bands.
`veryfar` and `extreme` also push the Rich cards' fade, their cells' ranges, the clump handover and C3's crown models out 1.5x or 2x
(`VegetationModels.Reach`), so the models stand where cards still draw; other clutter keeps the View Distance fade. It resolves as `VegetationQualitySetting` does: `--vegetation-models=`,
the saved `vegetationModels` word, the `graphics.vegetationModels` key, then `near` on every machine and under `--det`, the Steam Deck
included. A live change runs `EnhancedLook.FollowWordSettings`, which recuts the clutter with no rebuild: the model cells drop
or stand and take the word's range, the cards and models take its band. The VIDEO page shows it as the 3D Scenery dropdown under
Vegetation, since a word other than `off` also draws C5's script-built city (`Mech3/City/CityModels.cs`).

## src/Utils/CloudShadowSetting.cs
Whether Enhanced draws the cloud shadows (`Effects/CloudShadow.cs`): `off` or `on`. It resolves as `GroundCoverSetting` does:
`--cloud-shadows=`, the saved `cloudShadows` word, the `graphics.cloudShadows` key, then `on`, or `off` under `--det`
(`default_det`), so a golden draws none unless its command line asks. It has no live-apply hook: the owner reads `Enabled`
every frame. The shadows ride the terrain shadow's `light()`, so under `--terrain-shadows=off` none draws and the row's
description says so. The VIDEO page shows it as the Cloud Shadows dropdown under Ground Cover.

## src/Utils/CloudGlowSetting.cs
Whether Enhanced's volumetric clouds glow round the point lights inside them (`Session/World/VolumetricClouds.cs`): `off`
or `on`. It resolves as `SpeedWispsSetting` does: `--cloud-glow=`, the saved `cloudGlow` word, the `graphics.cloudGlow`
key, then `on`, or `off` on an integrated GPU (`FallbackFor`, as `GlobalIlluminationSetting` does). It has no live-apply hook: the clouds read `Drawn` every frame and glow round the first
`WorldLights.RankedHead` lights of the ranked texture, or none. The VIDEO page shows it as the Cloud Glow dropdown under
Volumetric Clouds.

## src/Utils/BrightTracersSetting.cs
Whether Enhanced draws its long, bright tracers (`Effects/GunfireLook.cs`): `off` or `on`. It resolves as `SpeedWispsSetting` does: `--bright-tracers=`, the saved `brightTracers` word, the `graphics.brightTracers` key, then `off`. It has no live-apply hook: the rounds read `Drawn` every frame. The VIDEO page shows it as the Bright Tracers dropdown under Speed Wisps.

## src/Utils/SpeedWispsSetting.cs
Whether Enhanced draws the authored speed cue wisps (`Effects/SpeedCue.cs`): `off` or `on`. It resolves as
`CloudShadowSetting` does: `--speed-wisps=`, the saved `speedWisps` word, the `graphics.speedWisps` key, then `off`.
It has no live-apply hook: the cue reads `Drawn` every step, which is always true under Original graphics, and clears
its live wisps on the step the word turns them off. The VIDEO page shows it as the Speed Wisps dropdown under Global
Illumination.

## src/Utils/FlagMarksSetting.cs
Whether a Capture the Flag pane marks the flags and bases that matter beside its target (`Flight/Hud/TargetHud.cs`,
`Flight/Modes/FlagMarkers.Passive`): `off` or `on`, a remake-only aid. It resolves as `SpeedWispsSetting` does:
`--flag-marks=`, the saved `flagMarks` word, the `hud.flagMarks` key, then `on`. It has no live-apply hook: the HUD
reads `Drawn` every frame. The GAME OPTIONS page shows it as the Flag Markers checkbox under Keep Camera Zoom.

## src/Utils/OthersDecalsSetting.cs
Whether other players' own decal pictures and paint jobs are drawn: `show` or `hide`, a remake-only option. It resolves as
`FlagMarksSetting` does: `--others-decals=`, the saved `othersDecals` word, the `net.othersDecals` key, then
`show`. `Launch/SeatFields.SeatBuildFor` reads `Hidden` as it builds another seat's plane, which then wears
its stock decals and the Fortune pattern. `Net/NetPaintShare.cs` then fetches no paint for this player. The GAME OPTIONS page shows it as the Hide Others' Decals checkbox under Head Tracking.

## src/Utils/InstrumentsSetting.cs
Which heading tape, cockpit compass and cockpit horizon are drawn: `new` (CSVM's own) or `original`, a remake-only
option. It resolves as `FlagMarksSetting` does: `--instruments=`, the saved `instruments` word, the
`hud.instruments` key, then `new`, so a `--det` run draws the new ones. The HUD and the cockpit read `OwnDrawn` every
frame. The GAME OPTIONS page shows it as the Instruments dropdown under HUD Layout.

## src/Utils/HorizonGaugeSetting.cs
The artificial horizon of the outside views: `off`, `horizon` or `horizonCompass`, a remake-only aid. It resolves as
`FlagMarksSetting` does: `--horizon-gauge=`, the saved `horizonGauge` word, the `hud.horizonGauge` key, then
`horizon`. `Drawn` shows the gauge; `Ring` adds its heading ring and hides the tape. The GAME OPTIONS page shows it
as the Horizon Gauge dropdown under Instruments.

## src/Utils/AimAssistSetting.cs
The gun aim assist level, `AimAssistLevel` Off, Original or Strong, and its words `off`, `original` and `strong`.
It is no registered word setting: the level reaches each human seat through the spec (`--aim-assist=`, then the
saved `aimAssist` word, which `--det` ignores, then `original`) and a pause apply. The GAME OPTIONS page shows it as
the Aim Assist dropdown. What each level fires is `Flight/Weapons/AimAssist.FireDirection`.

## src/Utils/PilotStatsSetting.cs
Whether a career pilot's stats change the plane a person flies: `off` or `on`. It resolves as `FlagMarksSetting` does:
`--pilot-stats=`, the saved `pilotStats` word, the `career.pilotStats` key, then `on`. `Launch/Launcher.cs` writes `Active` into a career
launch's `CareerSortieSpec.PilotStats`, so a flight keeps the word it began with and a co-op guest flies by the host's.
The captain's page and file say nothing of an effect while it is off. The GAME OPTIONS page shows it as the Pilot Stats checkbox under Hide Others' Decals.

## src/Utils/ReduceFlashingSetting.cs
The Reduce Flashing accessibility option: `off` or `on`, in both graphics modes. It resolves as `FlagMarksSetting` does:
`--reduce-flashing=`, the saved `reduceFlashing` word, the `accessibility.reduceFlashing` key, then `off`. It has no live-apply hook, since each reader asks `Active` as it draws.
It keeps gun lights dark and lightning calm, and it softens explosion lights and full-screen flashes. `Swell` is the factor a flash is drawn at over
its own length, and `Dim` holds a screen flash's colour. The rule, the reason for its numbers, what it covers and what it does not:
[`../reduce-flashing.md`](../reduce-flashing.md).
The GAME OPTIONS page shows it as the Reduce Flashing checkbox under Flag Markers, and the first start's warning offers it (`UI/Screens/SourceFlow.cs`).

## src/Utils/CrosshairPickSetting.cs
How Select Target Nearest Crosshairs ranks what stands in its 15° nose cone: `range`, the decoded slant-range rule, or
`angle`, a remake departure that takes the target nearest the nose. It resolves as `ReduceFlashingSetting` does:
`--crosshair-pick=`, the saved `crosshairPick` word, the `targeting.crosshairPick` key, then `range`. It has no live-apply
hook: `Flight/Weapons/TargetSelection.NearestCrosshairs` reads `ByAngle` at each press. The GAME OPTIONS page shows it as
the Target Ahead dropdown under Next Target.

## src/Utils/HeadTrackingSetting.cs
The Head Tracking option: `off` or `on`. It resolves as `ReduceFlashingSetting` does: `--head-tracking=`, the saved
`headTracking` word, the `headLook.tracking` key, then `off`. It also names `headLook.trackingPort` (4242), the loopback port
`Flight/Camera/OpentrackReceiver.cs` binds. It has no live-apply hook: the cockpit head reads `Active` every frame through
`OpentrackReceiver.SharedAim`. The GAME OPTIONS page shows it as the Head Tracking checkbox under Reduce Flashing.

## src/Utils/ShadowDistanceSetting.cs
How far the Enhanced sun casts: `normal` (the zone's shadow distance, where its haze begins), `far` (1.5 times it) or `extreme`
(2 times it). It resolves as `VegetationModelsSetting` does: `--shadow-distance=`, the saved `shadowDistance` word, the
`graphics.shadowDistance` key, then `normal` on every machine and under `--det`. `SunShadow.Stretch` multiplies the sun's given
distance by the scale and divides its three split fractions by it, so the near cascades keep their metres and only the far one
reaches further, at coarser texels. A live change stretches the session sun again. The VIDEO page shows it as the Shadow Distance
dropdown under Cloud Shadows.

## src/Utils/PostProcessingSetting.cs
Whether Enhanced grades the lit world (`Session/World/WeatherRig.cs`'s `WriteGrade`, at the zone tune's grade): `off` or `on`. It resolves as
`CloudShadowSetting` does: `--post-processing=`, the saved `postProcessing` word, the `graphics.postProcessing` key, then
`on`, or `off` under `--det` (`default_det`), so a golden stays ungraded unless its command line asks. Its live-apply hook
follows the session, which writes the active zone's tuned grade on the world's Environment and each cockpit pass's copy. The VIDEO page
shows it as the Post-processing dropdown under Cloud Shadows.

## src/Utils/VolumetricCloudsSetting.cs
Whether Enhanced draws the volumetric clouds (`Session/World/VolumetricClouds.cs`) in place of the deck, the cloud field and
the placed cloud sprites: `off`, or the march resolution `quarter`, `half` or `full` (`MarchDivisor`). An older build's `on`
reads as `half` (`WordSetting.Legacy`). It resolves as `ShadowDistanceSetting` does: `--volumetric-clouds=`, the saved
`volumetricClouds` word, the `graphics.volumetricClouds` key, then `off` everywhere. Its live-apply hook follows the session,
which builds or frees the clouds (`GameSession.FollowVolumetricClouds`). `TakeUnsaved` is the cloud lab's button: it moves
the run's word and never the options file, and the session's exit puts the resolved word back (`WordSetting.Retake`). The VIDEO page shows it as the Volumetric Clouds dropdown under Post-processing.

## src/Utils/GlobalIlluminationSetting.cs
Whether Enhanced lights the world with SDFGI plus SSIL (`Effects/GlobalIllumination.cs`): `off` or `on`. It resolves
`--global-illumination=` (or a headset's VR quality profile, `off`), the saved `globalIllumination` word, the
`graphics.globalIllumination` key, then `FallbackFor(det, integrated)`: `on` on a discrete GPU, `off` on an integrated one
(`default_integrated_gpu`, the GPU test `ShadowQualitySetting` holds) until the Steam Deck measures SDFGI, and `off` under `--det`
(`default_det`), so a golden lights without GI unless its command line asks. Its live-apply hook follows the session, which writes GI on the world's
Environment alone (a cockpit pass's copy keeps it off), then relights the zone (`GameSession.FollowGlobalIllumination`). `TakeUnsaved` is the
lighting lab's toggle, unsaved as the cloud lab's is. The VIDEO page shows it as the Global Illumination dropdown under
Volumetric Clouds.

## src/Utils/GroundCoverSetting.cs
How the Rich vegetation draws grass and crops near the camera: `off`, `shells` (`Mech3/Vegetation/GroundCoverShells.cs`) or `cards`
(`Mech3/Vegetation/GroundCover.cs`), the default. It resolves as `VegetationModelsSetting` does: `--ground-cover=`, the saved
`groundCover` word, the `graphics.groundCover` key, then `cards` under `--det` and otherwise `FallbackFor(integrated)`: `off` on an
integrated GPU (the Steam Deck) under `default_integrated_gpu`, `cards` otherwise, whatever the OS. A live change reaches
`Launch/VegetationStage.cs`'s `Follow`, which builds the word's cover and drops the other with no
other rebuild. The VIDEO page shows it as the Ground Cover dropdown under 3D Scenery.
## src/Utils/ViewportQuality.cs
What `AntiAliasingSetting` and `RenderScaleSetting` write on a 3D viewport, gathered here because
there are four viewports to write them on: the root viewport `Launch/Launcher.cs` owns, and the SubViewports
`Flight/Hud/CockpitOverlay.cs`, `Flight/Camera/SpyglassView.cs` and `Display/SplitScreen.cs` build. `Apply` runs once per viewport at
construction and remembers it weakly; `ReapplyAll` writes the settings resolved now on every one still alive (a live mode switch, an Options apply). FXAA and SMAA go to `ScreenSpaceAA`, TAA to `UseTaa`. Below native the scale runs through
`Scaling3DModeEnum.Fsr2` under `fsr2` and `Fsr` otherwise, and above native through `Bilinear`, the one mode Godot
supersamples in. At native only `fsr2` writes a scaling mode, `Fsr2` at 1.0, which runs as anti-aliasing alone. `off` at
native writes nothing, so a faithful `--det` run reads back Godot's own defaults. MSAA stays `project.godot`'s.

## src/Utils/ViewDistance.cs
Enhanced mode's view distance: four saved words (`normal`, `far`, `veryfar`, `unlimited`), one
label table beside them, resolving to how much further the clutter draws than the fade enhanced
mode already gives it, and every puffer than its authored far fade: 1x, 2x, 4x or no fade. The fog never moves with it, the early chapters'
haze being part of their scenery; C5's city blocks fade well inside theirs. The faithful path keeps
the decoded fade. The VIDEO page offers it as the last row of its dropdown window, dead until
Enhanced is chosen. `Resolve` runs `WordSetting` over `--view-distance`, the saved word (never under `--det`),
the `graphics.viewDistance` key and the default Far, the largest step four C5 panes run at Normal's
cost. `Launcher` folds `EnhancedReach` into the clutter fade global at startup and on every apply.

## src/Utils/SunShadow.cs
The shadow settings one `DirectionalLight3D` hands another, clamped to the receiving pass's far
plane: `Flight/Hud/CockpitOverlay.cs`'s own sun takes the session sun's at build and on a live
graphics-mode switch, and `Launch/EnhancedLook.cs` resets the session sun from a fresh light
through it. Below Flight and Session so both share one field list. It also keeps the session sun's given shadow distance and
split fractions (`WriteDistance`, `WriteSplits`) and writes them under the Shadow Distance scale (`Stretch`); a copy takes
the given splits, so the cockpit pass's short range never stretches.

## src/Utils/VSyncSetting.cs
The frame pacing, one setting carrying both whether the loop waits for the screen and the cap it
runs to without it, since a cap only means anything with V-Sync off. `Resolve` layers the sources
the way `GraphicsMode` does: `--no-vsync`, then the saved `vsync` word, then the `display.vsync`
config key (true turns it on), then off and uncapped; a word outside `DisplayWords.VSyncChoices`
reads as never set, and `Default` is the word a never-set VIDEO row shows. `Headset` replaces all of
them while `Launch/XrSession.cs` drives a headset. `SavedWord` holds the `--det` guard. `Apply` is the one place `DisplayServer.WindowSetVsyncMode` and `Engine.MaxFps` are
called, by `Launch/LiveSettings.cs` at startup and on an Options apply, and logs the source that won. The cap is a
render rate and reaches no simulation. Read `Launch/LiveSettings.cs` next for both call sites.

## src/Utils/DisplayModeSetting.cs
The window's display mode over `DisplayWords.DisplayModes`: a bordered window, a borderless one filling
the screen, or exclusive fullscreen. `Resolve` layers the way `VSyncSetting` does with one layer fewer,
there being no config key: the saved `displayMode` word, then borderless; an unknown word reads as never
set. `SavedWord` holds the `--det` guard. `Apply` is the one place `DisplayServer.WindowSetMode` is called
and skips it when the window already stands in that mode. Godot's names invert the reading: `Fullscreen`
is the borderless window, `ExclusiveFullscreen` the exclusive mode. Nothing here touches focus, which
`Launcher._Ready` owns (`../verification.md`'s SHELL-13); that startup call is skipped for a scripted run,
which keeps `project.godot`'s windowed 1280x720 viewport, so the borderless default never reaches a golden.

## src/Utils/ResolutionSetting.cs
The size the game draws at, whose meaning the display mode sets. Godot exposes no video-mode list, only a screen's own size, so `Sizes` builds the
per-screen `SizeList` as the standard desktop sizes that fit inside `ScreenGetSize` plus that size, the list's fallback; the standard table's 4:3 ladder
carries four rungs, that being the original's own shape. `SizeList.Including` widens a list with the size `options.json` names where the table lacks it and
the screen holds it, which is how a hand-written size is shown, picked and saved back rather than replaced; `Unknown` is the engine-free list, `SavedWord`
the `--det` guard. `Resolve` layers the saved `resolution` over the list, a size the screen cannot hold falling back to that fallback and never to the
nearest, which would hand the player an aspect ratio they did not pick; a `Pinned` mode, which borderless is, takes the fallback whatever is saved, and both
Options screens draw the size row dead under it. `Apply` sizes only a windowed window, through `Window.Size` so the picture follows on X11 too, and re-centres it, a resize growing off-screen; Godot's exclusive
fullscreen keeps the screen's size on Windows and switches no display mode, so the chosen size becomes the render target through `Window.ContentScaleSize`.

## src/Utils/ModFolders.cs
`Existing` resolves a mod folder name to the folders that exist, in load order. `Mods/<name>` also
reads the older `<name>` beside `Mods`, first, so a file in `Mods` wins; any other name is one folder.
`PackIndex.cs`, `Subtitles.cs` and `UI/Hangar/DecalFolder.cs` read through it. Coverage:
`CSVM.Tests/ModFoldersTests.cs`.

## src/Utils/MonitorSetting.cs
The screen the window sits on. `Screens` labels the machine's screens one per index, "Screen 0 (1920x1080)"
off the engine's own zero-based index so the page, the options file and the log line name a screen the same
way, and carries the screen the window stands on as the fallback. `Resolve` layers the saved `monitorIndex`
over that: this is the one display setting whose saved value can name something absent, so an index no
screen answers to is dropped like an unknown word, and the standing screen (the primary on a launch that has
moved nothing) leaves a window where the player is looking. `SavedWord` holds the `--det` guard. `Apply` is
the one place `DisplayServer.WindowSetCurrentScreen` is called and skips a window already there; both of
`LiveSettings`' call sites make it before the mode and the size, a mode applied first filling the old screen.

## src/Utils/RenderScaleSetting.cs
The render scale, a VIDEO page display setting: the multiple of its own size a 3D viewport renders at. Above native the
image is resampled down, spending GPU headroom on edges; below native it is upscaled, buying frame rate on a machine
without it. The words are `DisplayWords.RenderScaleChoices`, percentages of native from 50 to 200. `Resolve` runs
`WordSetting` over the saved `renderScale` word, then the `graphics.renderScale` config key, then native. The winner is then clamped under the anti-aliasing word: `fsr2` pulls a scale
above native to 100 (`ClampFor`, which the VIDEO page applies when FSR 2.2 is picked) and `ChoicesFor` offers it only 50
to 100. The resolve runs at launch and on a live apply, landing in the static `Scale`, whose one
reader is `ViewportQuality.Apply`; `LiveSettings`' `[world] graphics mode:` line announces it and any clamp.

## src/Utils/VrRenderScaleSetting.cs
The VR render scale, a headset setting: the multiple of the runtime's recommended eye size the session
renders at, OpenXR's `render_target_size_multiplier`, which Godot 4.7 applies live by recreating the
swapchain on the next frame whose size differs. It cuts the GPU's work and the runtime's compositing and
encoding, where `RenderScaleSetting.cs` resamples the 3D inside that size; under a headset the two
multiply, and the root's 2D layout (the eye's render target) shrinks with it. Words 50 to 125 percent
(a runtime set to 2112x2304 against a 3072x3264 recommendation is about 70);
`Resolve` takes `--xr-render-scale=` over the saved `vrRenderScale` over 100, and `SavedWord`
holds the `--det` guard. `Launch/XrSession.cs` applies it at boot and on every options apply.

## src/Utils/VrVignetteSetting.cs
The headset's comfort vignette as a word, `off`, `mild` or `strong`, and its `VrVignette` level.
`Resolve` takes `--xr-vignette=` over the saved `vrVignette` over off, the shipped default, and
`SavedWord` holds the `--det` guard. The composition sets `Current` at boot and on every options
apply; `UI/Boards/ComfortQuads.cs` reads it each frame and `UI/Boards/XrVignette.cs` holds the curve.

## src/Utils/SpyglassScaleSetting.cs
The player's Spyglass Size as a word, `100`, `125`, `150` or `200`, and the factor it spells, a registered
word setting with no flag: the saved `spyglassScale` word, the `hud.spyglassScale` key, then 100, the decoded
size. Its `Take` stores the factor as `Current` at launch and on every options apply; `Display/HudMetrics.cs`
reads it each frame for `Flight/Hud/TargetHud.cs`'s flat disc. The headset ring keeps its own factor. The GAME
OPTIONS page shows it as the Spyglass Size dropdown under HUD Layout.

## src/Utils/BracketScaleSetting.cs
The player's Bracket Size as a word, `100`, `125`, `150` or `200`, and the factor it spells. It resolves as
`SpyglassScaleSetting` does: the saved `bracketScale` word, the `hud.bracketScale` key, then 100, the decoded box.
Its `Take` stores the factor as `Current`; `Display/HudMetrics.cs` reads it each frame for
`Flight/Hud/TargetHud.cs`'s flat bracket box. The headset's cards keep the decoded box. The GAME OPTIONS page shows
it as the Bracket Size dropdown under Spyglass Size.

## src/Utils/SubtitlesSetting.cs
Where the voice subtitles show as a word, `off`, `low` or `high`, saved as `subtitles` (null reads
low). `SavedWord` holds the `--det` guard. The launcher reads it at startup, before any briefing,
and every options apply stores it again. `Flight/Hud/SubtitleLine.cs` reads `Word` each frame: off
draws nothing, high moves the flight caption to the top of the pane, and a briefing's caption keeps
its own area at low and high. The Game Options row shows only while a subtitle table is loaded.

## src/Utils/HudModeSetting.cs
The HUD mode of the outside views (`HudMode`: Full, Minimal, None) as a word, `full`, `minimal`
or `none`, saved as `hudMode` (null reads Full). `Resolve` takes the saved word over Full and
`SavedWord` holds the `--det` guard on the launch's read (`ApplySaved`); under `--det` an options
apply leaves the running mode alone. `Launch/GameSession.cs`'s Cycle HUD Mode step moves
it and saves it through `Cycle`, which writes nothing to a null store.
Every pilot pane follows `Current` each frame through `Flight/Hud/FlightHud.cs`'s `SetHudMode`.

## src/Utils/HudLayoutSetting.cs
The HUD layout of the outside views (`HudLayoutKind`: Original, Sides, Custom) as a word, `original`,
`sides` or `custom`, saved as `hudLayout` (null reads Original), apart from the HUD mode. The custom
placement rides beside it as `hudLayoutCustom` (`HudLayout.cs`'s spelling). `SavedWord` and
`SavedCustom` hold the `--det` guard: the launch reads through `ApplySaved`, an options apply through
`ApplyAfterOptions`, which changes nothing under `--det`. `SaveCustom` is
`Flight/Hud/HudLayoutEditor.cs`'s save; every pilot pane follows the layout through that editor's `Active`.

## src/Utils/HudLayout.cs
A stored HUD layout, immutable: one `HudPlacement` per `HudElement` (the two dial columns, the
heading tape, the throttle plate, the horizon gauge), each an anchor per axis (`HudAnchor`: start, centre, end of the
reading box, or of the pane for a `PaneRelative` custom layout) and an offset in 1440p reference pixels. `Format` and `TryParse` are the options file's
spelling; a hand-edited one that does not parse reads as never saved, and one without a gauge reads with it at
`GaugePlace`, so a layout saved by an earlier build keeps its placement. The pixels are
`Flight/Hud/HudLayoutPlacement.cs`'s.

## src/Utils/SoundModeSetting.cs
The AUDIO page's two remake-only switches: the sound mode, `soundMode` (`original` or `enhanced`,
null reads Enhanced), and Hit Confirm, `hitConfirm` (null reads on under Enhanced Sound, off under
Original). `ApplySaved` sets `EnhancedOn` and `HitConfirmOn` at launch and on every options apply,
both Original and off under `--det`, so no golden hears the remix. `Flight/Audio/FlightAudio.cs`
reads both on every play; the amounts are `Flight/Audio/EnhancedSoundTuning.cs`.

## src/Utils/CameraZoomMemory.cs
The Keep Camera Zoom option, `keepCameraZoom` (null reads on), and the external-view zoom it
remembers as `cameraZoom`. On, `Flight/Camera/CameraController.cs` skips the original's three
zoom resets, seeds this machine's first player's zoom from `Seed` at each camera init and writes it
through `Save` when the target settles. Off, the resets apply and nothing is written, and `Stage`
clears the saved zoom on the apply. The launch and every options apply reload `Current` in place;
under `--det` it holds no store, so it reads on, seeds the near end and writes nothing.

## src/Utils/VrQuality.cs
The VR quality profile: what a headset or `--xr-sim` session flies at in place of the flat words, resolved once by `Launch/LiveSettings.cs`
before any viewport is built (`XrSession.WillBoot`) and kept in `Current`. Anti-aliasing off (MSAA carries the edges, no
temporal history to smear on a head turn), the project's 4x MSAA, shadow quality `low` (no penumbra), GI off (unmeasured in stereo) and foveation off. On
Godot 4.7.0 and 4.7.1 a sun with an angular distance costs more the farther the camera is from the world origin (the PCSS
search radius takes the cascade's world-space near plane against a view-space depth, fixed in 4.7.2), which the VR cockpit,
drawn in the main world, pays at every pixel: at 3072x3264 per eye Ultra cost 20-43 ms where `low` costs 5.7-6.3. A setting's
own flag beats the profile, `--xr-quality=flat` keeps the flat words, `--xr-foveation=on` sets the root's VRS mode to XR
(about -0.9 ms at 3072x3264, but the night city's window textures drop toward coarser mips at each eye's edge, hence off). The shadow trap is `docs/verification.md` PERF-49.
## src/Utils/WindowResizeGuard.cs
Stands before the engine's window procedure on Windows and lets the render thread finish before the window takes a new size.
Godot 4.7 writes the surface's size from the window's thread without a lock (`RenderingContextDriverVulkan::surface_set_size`), and
`RenderingDevice::draw_list_begin_for_screen` reads it after the frame's image is acquired, so a window that grows in between is drawn
past its image ("WIDTH CT Violation" in the Windows event log, then a lost device). `Launcher` installs it once the window has its
launch size and removes it first thing at teardown. `render-thread-handoffs` checks it.

## src/Utils/ScriptedWindow.cs
Win32-only window hiding for scripted runs: `ScriptedWindow.Hide()` calls `ShowWindow(SW_HIDE)` on
the native window handle. Fully static, one call site in `Launcher._Ready` right after the `--det`
block, where the same predicate drives both window hiding and the interactive run's focus request.

## src/Utils/OptionsStore.cs
Process-wide, version-tolerant JSON persistence for `OptionsDef`: the graphics mode and difficulty words, the four
display settings (monitor index, resolution, display mode, V-Sync), one word per registered word setting (`WordSettings.All`, each under its own `SavedField`), the four volume levels, the nearest-after-a-kill targeting switch, the default view a flight opens in, the automatic head turn, the spyglass and bracket sizes, VR mode (read only where `Launch/XrRelaunch.cs`'s dev-run rule allows), the headset's render scale and comfort vignette words, the remembered install folder (fully qualified or dropped), and the network callsign, voice and game name the Game and Player Information boxes remember. One file, `user://options.json`,
independent of `Session/Campaign/CampaignProfileStore.cs`. A missing or malformed file reads as empty (a malformed one moved to `.bad`), an unknown version invalidates it, an
unknown value drops only that field, and a field the file does not carry reads as never set, which is why adding a field does not bump
`Version`. Four reads hold that one contract: a word set (`DisplayWords`, `DifficultyWords` and `ViewWords` hold the vocabularies, whose resolved tier and view mode belong to `Flight`), a shape predicate for the
monitor index and the canonical `1920x1080` resolution, `AudioMix`'s 0..100 range for a level, which is `int?` so a saved mute stays
distinct from never set, and a JSON-kind check for the switch, `bool?` for the same reason. `Save` writes through `AtomicFile`. Under `--run-tests`, `UserOptions()` uses an emptied scratch
directory (`DirectoryOverride`), so no suite touches the player's file; `Launch/LiveSettings.cs`'s `Persist` (the menu's Options apply and the pause leaf's) and those boxes' OK are its writers.

## src/Utils/AtomicFile.cs
Whole-file replacement for player data: `WriteAllText` writes BOM-less UTF-8 to `<path>.tmp` and flushes it to disk, then one `File.Move` with overwrite puts it over the target.
The flush comes first because NTFS can persist the rename ahead of the data, which after a power cut leaves a zero-filled file.
A kill or a full disk mid-write therefore leaves the previous file, or none on a first save, never a truncated one, which `File.WriteAllText`
on the target would. A temp file a killed write left is overwritten by the next. IO failures reach
the caller, since each store keeps its own policy for a failed save. The writers are the player-data
stores, the two UPnP memories, the labs' sidecars and the VR cockpit tuner; `WriteAllBytes` is the same for bytes, the vegetation mask's. The options, keymap and stick-profile stores also read through
`ReadAllText`: a failed read leaves the path unwritable until a reread succeeds, and `SetAside` moves
a file their parser refuses to `.bad`, so defaults saved in its place never replace a hand edit. `ScoreStore` reads through Godot but sets a malformed file aside the same way.

## src/Utils/JsonRead.cs
Small readers the JSON stores and data files share: `BomLength` (a UTF-8 byte order mark an editor saved, which `JsonDocument.Parse` over bytes refuses) and `ReadInt` (an integer field with a fallback), used by `CustomPlaneStore` and `CampaignProfileStore`.

## src/Utils/AudioBuses.cs
The names of the four buses `CSVM/default_bus_layout.tres` ships: `Master`, and `Music`, `Effects`
and `Voice` sending into it. A resource rather than an `AudioServer.AddBus` call at startup, so a
bus exists before the first node enters the tree. Every site that builds an `AudioStreamPlayer` or
`AudioStreamPlayer3D` sets `Bus` from here at construction, because Godot resolves an unknown or
unset bus name to Master with no error and a misplaced player is therefore silent about it. Bus 0
carries the developer `--volume=` gain and the focus mute (`Launch/LaunchAudio.cs`); the three
children carry the player's mix, written by `AudioMix`. The `audio-buses` suite holds both.

## src/Utils/AudioMix.cs
The player's mix: four 0..100 levels (Master, Music, Effects, Voice) into one linear gain per category bus,
`category/100 x master/100`, floored at -80 dB so a level of 0 is silence rather than negative infinity. Master multiplies
the other three instead of being a level of its own, so `Apply` writes only the three child buses and refuses index 0,
which keeps `--volume=0` silencing a scripted run whatever the levels say. `Apply` takes a nullable level per category
and falls back to the shipped default (Music 77, Effects 50, Voice 98, the original's category balance); it is the startup apply (`Launch/Launcher.cs`), the live one, and idempotent.
`SavedLevels(det)` is the levels' one reader and answers four nulls under `--det`, so a mix saved at one machine's
controls never reaches a scripted run. `Capture`/`Restore` take and put back the three child buses' gains verbatim, for
the AUDIO page's preview, which owes back the mix it opened over. The arithmetic is pure and unit-tested.

## src/Utils/MasterVolume.cs
The developer output gain, the whole of what bus 0 carries: `Resolve` takes the command line's `--volume=` over the
`audio.volume` config key over a default that is silence in a repo run and the resting gain in an exported one, and
`VolumeDb` converts it with the same -80 dB floor `AudioMix` uses. The config key is read even where the flag beats it,
so it self-registers for `--dump-config`. Resolution only: `Launch/LaunchAudio.cs` is the one caller that writes the bus,
and is where a launch resolving to the resting gain writes nothing at all, keeping a full-volume launch byte-identical
in output and console log. ⚠ The player's four saved levels are no part of this gain. They multiply on the three child
buses underneath it (`AudioMix`), so the two reach the output as a product and a level saved at the controls cannot
un-silence a scripted run. The `audio-levels-launch` suite drives that whole ladder from a parsed command line.

## src/Utils/PresentationResolution.cs
The requested-versus-active menu presentation resolver: the CLI override, else the Original
default, with the caller's availability check applied only after the request is picked, so an
unknown or unavailable request lands on Original with a reason. `Resolve` never rewrites what
`Requested` would answer. ⚠ No saved word takes part: a `menuPresentation` an older build wrote
stays in the options file unread. Presentation names are plain strings; no presentation contract type lives here.

## src/Utils/WorldBackdrop.cs
The background of the process's one `WorldEnvironment`, which is a `ProceduralSkyMaterial` as the
lighting rig builds it and belongs to no menu and no mission. `Black` writes flat black and `Sky`
puts the sky back, leaving the sky material in place either way, and `IsBlack` is what a suite asks
of a frame. `Launch/Launcher.cs` owns every call: black on each menu show and at the quits that
still draw a frame, the sky at each launch, before a world or the cockpit pass's copy of the
environment can read it. A menu frame with no presentation on screen is what this exists for: the
apply's switch runs a frame after the exit that asked for it, and the presentation is already
hidden. Read `Launch/Launcher.cs` next for the three sites.

## src/Utils/ScreenKeyboard.cs
Steam's on-screen keyboard, raised through `OS.ShellOpen("steam://open/keyboard")` and lowered
through `steam://close/keyboard`, so no Steamworks SDK is needed and a non-Steam shortcut gets it.
`Available` starts as `SteamOs.InGameMode`; Desktop Mode would open it behind the window.
One `ScreenKeyboardField` holds it at a time. An owner raises it with `Show` on a pad press or a
tap, never on focus, and calls `Follow` each frame so leaving its field lowers it. The owners are
`Original/OriginalShell.cs`, `Screens/SourceScreen.cs` and `Launch/SessionNet.cs`.

## src/Utils/ScreenKeyboardField.cs
One field the on-screen keyboard can be raised for: its owner and id, the label and the live text
the echo strip repeats (masked where the field masks it), and whether the strip repeats it at all.
The in-flight chat opts out, its line being drawn at the top left already. `ScreenKeyboard.cs` holds it.

## src/Utils/SteamOs.cs
Whether the run is in SteamOS Game Mode: `InGameMode` is read once from the environment
(`SteamDeck` or `SteamOS` set to 1, under `XDG_CURRENT_DESKTOP=gamescope`) and is settable, so a
suite takes either branch. `ScreenKeyboard.cs` raises its keyboard only there, and
`FolderOpener.cs` refuses to open a folder there.

## src/Utils/UserData.cs
The one answer to where the player's own files live. `UserData.Root` is Godot's user folder until `Settle`, which the
launcher calls once the command line is parsed, turns portable mode on: a `portable.txt` in the run's root or
`--portable` moves every store to `userdata/` beside the executable (`.scratch/userdata/` in a repo run). A non-empty
`RECOMPLAUNCHER_DATA`, the folder RecompLauncher and Quiver keep through updates and back up, wins over both
(`packaging/recomplauncher.json` lists the saves in it), and `RECOMPLAUNCHER=1` skips `ReleaseCheck`, since those
launchers install every release. Every production store uses `Root`: `OptionsStore`, `BindingStore`,
`CampaignProfileStore`, `CustomPlaneStore`, `ScoreStore`, `StickProfiles`, `StuntCapture` and the UPnP router
memories. Godot's log and `Launch/XrShaderCache.cs`'s shader cache stay in Godot's folder.

## src/Utils/ZeppelinGunsSetting.cs
How fast a zeppelin's gun turrets fire, as the words `full`, `half` and `original`: a plane gun's rate for the turret's
calibre, half of it, or the turret's own. It is no registered word setting: the saved `zeppelinGuns` word reaches the
world spec (`--det` ignores it, and a launch with nothing saved runs `full`), and the GAME OPTIONS page shows it as the
Zeppelin Guns dropdown. `Launch/OppositionStage` paces every hull's gun turrets by it as the session builds; a flak turret
keeps its own rate.
