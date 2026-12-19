# The golden-image tripwire

Pinned `--det` captures; `manifest.json` lists them and is where the count is read. `RunTests.ps1`
renders each one twice on the machine it runs on, once from the code the tree grew from (the
baseline, kept between runs) and once from the tree, and compares the raw pixels. A mismatch names
the shot and leaves the actual PNG in `.scratch/goldens/` next to that run's engine log. Nothing here
is a picture or a hash of one. `manifest.json` holds command lines only, which is what keeps it
inside the repo's no-game-assets rule.

A shot's `frame` is checked before its hash, off the `frame=N clock=<sim|render>` field the capture
prints: photographing a different moment is a clock regression rather than a pixel one. The capture
names its own counter. A run with a session reports its sim clock; a menu screen has none and
reports the rendered frames its countdown waited, which is the coordinate an animated background's
picture is a function of.

## How to run it

```
.\scripts\RunTests.ps1                              # goldens are a stage of the normal run
.\scripts\RunTests.ps1 -SkipUnits -SkipEngine       # the goldens alone
.\scripts\RunTests.ps1 -Release                     # the release-only shots too, before a release
.\scripts\RunTests.ps1 -SkipGoldens                 # skip the stage (it is the slow one)
```

Reproducing one shot by hand is the manifest entry verbatim plus an absolute `--screenshot=`:

```
& "tools\godot\Godot_v4.7-stable_mono_win64\Godot_v4.7-stable_mono_win64_console.exe" `
    --path CSVM res://scenes/Main.tscn -- `
    --freecam --chapter=C1 "--pos=-7720,60,-3380" "--lookat=-7868,40,-3449" --det --mute `
    --frames=120 "--screenshot=Z:\Crimson Skies\.scratch\one.png"
```

A shot is added by writing its entry into `manifest.json`: a new shot, or one whose frame or args
changed, has no baseline, so the run prints it as `new` and judges nothing until it is on main.
The `[core] shot pixmd5=… size=… gpu=…` line every capture prints is the hash.

## What a shot is compared with

The baseline is the newest of two commits: the published main the branch grew from (`upstream/main`,
`origin/main`, else `main`), or a later landing on local main that carries a green stamp. Local main
alone is not enough, since a queued landing can go in on `-Quick`, which renders nothing.

A baseline is this machine's own. It is kept in the git directory (`.git/csvm-goldens/`), under a key
over the display adapters and their drivers, the Godot build and the game files, then under the
content of `CSVM/`. So a driver update, another GPU or an install in another language, whose menus
draw other text, gets a baseline of its own and moves nothing. What is missing is rendered at the
start of the stage from `.claude/worktrees/goldens-base`, a checkout the runner owns and
`CleanScratch.ps1` may sweep. A tree's own renders are kept the same way, so a branch that landed is
already the next baseline. Entries unused for 14 days are dropped.

## What the hash is over, and what that costs

The md5 is over the **raw pixel buffer** (`Image.GetData()`), never the encoded PNG: all 881 of this
install's C1 texture PNGs differ byte-wise while being pixel-identical, so a file hash reports
encoder state rather than pixels (`docs/verification.md` SHOT-6).

The price of a raw-pixel hash is that it is a property of one GPU, one driver and one install, which
is why none is committed and a run compares only frames drawn on its own machine.

A hash also depends on the order in which Godot draws two surfaces that tie in its transparent
sort. That sort orders by render priority, then by the instance's sort depth, and it is not stable,
so two transparent-pass surfaces of one mesh instance at one priority (a waterfall edge's two
layers, a terrain tile's road and shoreline blends) come out in whatever order the sort leaves
them, and that order follows the input list. Under Enhanced Graphics the transparent pass holds the
cutouts as well as the blends. The coverage arm writes `ALPHA_ANTIALIASING_EDGE` beside `ALPHA`,
and Godot 4.7 counts such a shader as alpha (`uses_alpha && (!uses_alpha_clip ||
uses_alpha_antialiasing)` in its forward clustered `uses_alpha_pass`), then draws it with
`BLEND_MODE_ALPHA_TO_COVERAGE`, which blends `SRC_ALPHA` over the target on the covered samples.
A mesh with two cutout textures, or a cutout and a blend, therefore ties at its overlapping edge
pixels. The input list is the instance cull's output, which the threaded cull assembles with an
unordered page merge, so it changes with the worker pool's size and with the scenario's instance
count and layout, on screen or off. With `threading/worker_pool/max_threads=2`, two of the
Enhanced shots move. `c1-rocket-hit-enhanced` moves 5 pixels by one level at the radio tower's
cutouts; a build without the coverage arm renders that shot to one hash at both pool sizes.
`c1-lake-enhanced`, measured with SSR on, moved 344 pixels by up to two levels on the waterfall
edge's two blended layers (one texture, one layer double-sided and one not). The tower shot also moves at most other pool sizes and with
seven or fifty extra invisible instances parked 100 km below the map; `c1-waterfall` and
`c1-stunt-marker` move at the pool size of 2 as well. A single-threaded cull makes the pool size
irrelevant, but the tie still follows the list's order. For a fixed scene and a fixed pool the
order is fixed: every default-pool render of these shots lands on one hash. The sort's only
per-surface key is render priority, which outranks depth for every transparent draw in the scene,
so ordering one mesh's surfaces by priority would also draw them over a nearer smoke puff or cutout
edge. A fix that keeps the depth sort needs a surface-order key inside the engine's sort or one
instance per tied surface; for the cutouts alone, `alpha_to_coverage_and_one` with
`depth_draw_always` would resolve each sample by depth instead, at the cost of the shipped edge
look. The single-pixel flips on record (`c1-cloud-deck-enhanced`, `c1-cockpit-enhanced`,
`c1b-ocean-enhanced`) do not sit on such a tie, and their cause is unknown. A process affinity mask
(gaming mode's) leaves the pool at the processor count, and CPU load, a second render on the same
GPU, `--frame-delay` and `--time-scale` move no Enhanced shot. A GPU held near full load does:
Godot's screen-space reflections then draw a few water pixels one level apart from render to
render, and with `--no-ssr` the lake renders one hash under the same load (GOLD-22), so
`c1-lake-enhanced` passes `--no-ssr` and SSR is pinned only by the release-only Enhanced shots.
A moved Enhanced shot is therefore re-rendered once and reported as `FLAKE` rather than red when
it is back on the baseline, or when neither frame was more than one level off it: with SSR on,
`c1-lake-enhanced` drew one of several frames one level apart on an AMD RX 6800
(`docs/tooling.md`). A real change of one level in an Enhanced shot
therefore reads as `FLAKE`; a Faithful shot has no allowance.
`docs/verification.md` GOLD-20 holds the rule.

One shot depends on the machine in a second way: `campaign-4p-grid` names a campaign profile,
`csvm-golden`, that lives in `user://Profiles/` and that no checkout carries, so it is pinned as a
campaign launch flying with no director. A machine whose cabin holds a profile of that name renders
a different frame from the same tree (`docs/verification.md` GOLD-17).

## The rule this file exists to enforce

**A commit that moves a shot on purpose names it in its message, on a line of its own,
`Goldens: c2-city, c4-snow (the new fog curve)`. An unexplained flip is stop-the-line.** The run reads those
lines from every commit since the baseline and fails on a moved shot none of them names. A named shot
that does not move is printed as `not checked:` and is no failure, since a small change can move a
shot on one GPU and not on another. The before and after PNGs of every moved shot are in
`.scratch/goldens-failures/<stamp>/`.

**That explanation goes in the commit message, and only there.** `exercises` says what a shot covers
**today** — one sentence, under 250 characters, optionally plus its measured frame-sensitivity.
**Rewrite it when the shot changes; never append.** A commit hook enforces both halves and names the offending
shot: over the cap, or carrying an item id, a date, or an "also exercises …" clause. The
history of moves is `git log --grep='^Goldens:'`; a durable finding about the *mechanism*
belongs in `docs/architecture.md` or `docs/formats/`.

## Goldens are a tripwire, not a diagnosis

A failing shot tells you *that* pixels moved, never *why*. Do not diagnose by staring at the diff —
go to the headless instruments: `--tex-census` / `--tex-override` for "is this surface drawing",
`--debug-anim` for pose, condition and emitter state, `--perf` for the frame split, the mesh lab for
shading and normals. The saved `.scratch/goldens/<shot>.png` is for eyeballing *which* thing moved so
you know which instrument to reach for. The next run deletes it, so a moved shot's PNG and logs are
also copied to `.scratch/goldens-failures/<stamp>/`, which the stage's FAIL or FLAKE line names.
Every moved shot, Faithful or Enhanced, and every run, clean or not, is also recorded in the goldens
ledger, which outlives the run tree; `.\scripts\GoldenLedger.ps1` prints which shots move, how often and
when last, against how many runs were clean (`docs/tooling.md`).

## What the set does and does not cover

Each entry's `exercises` field says what that shot covers and carries its measured
frame-sensitivity — frame N against N+1, which is
the check that a pose has any animated surface in it at all (SHOT-12: a pose that renders identically
twice proves nothing, because most poses show nothing that moves). Nine shots move on a one-frame
perturbation (`c1-flight-kill` 78.07 %, `c1-cockpit-xr-sim` 19.82 %, `campaign-4p-grid` 73.79 %, `c1-cockpit` 43.35 %,
`empty-stage` 12.21 %, `c4-snow` 3.74 %, `campaign-intro-fill` 3.89 %, `c1c-rain` 2.50 %,
`c1-waterfall` 1.28 %); the rest are geometry-and-shading shots and say so.

**The `-enhanced` shots pin the Enhanced Graphics stack** (`--graphics=enhanced` in their own
args, which `--det` honours while it drops the saved mode): the lake's sun shadows,
the night city's omni pool and its script-built buildings (`c5-city-towers-enhanced` over the dense
towers), the deck's lit puffs, a rocket burst's lit effects, the cockpit pass,
and the wave ocean. `c1b-ocean-enhanced` passes `--water-quality=waves` itself, so a change to the
water-quality ladder cannot turn its subject off; the lake, the night city and the rocket shot also
draw the ocean, through `--det`'s own `waves` fallback. `--det` resolves Vegetation Quality to `rich`
as well, so every C1 and C1B Enhanced shot draws the Rich vegetation cards; the C5 night city has no
vegetation entry and draws none. Every other shot is the faithful path, and `RunTests.ps1 -Graphics` reaches
none of them. Their frame sensitivity is mostly TAA's jitter: a static freecam pose moves 5.77 % to
24.69 % from one frame to the next, against 0.01 % (the C5 pose) and 1.04 % (the lake, its falls
scrolling) with TAA forced off, so the hash pins the jitter phase along with the picture. That phase
is the same on every run: each shot rendered one hash over five launches, and the same hash again
under `--render-thread safe`.

**`c1-cockpit-xr-sim` pins the stereo path** through the `--xr-sim` stand-in headset: both eyes
side by side at 640x720 each, so the shot keeps the manifest's 1280x720, through Godot's multiview
shader variants and the XR origin a headset session uses. The runner needs nothing extra: its
launch helper gives a shot whose args carry `--xr-sim` the feature tag those variants need.
Canvas layers draw nothing in stereo (SHOT-44), so the shot has no HUD. A stereo session never
builds the cockpit pass and draws the interior in the main world whatever the flag says.

**Seventeen shots are release-only** (`"release": true`): every `-xr-sim` shot, every Enhanced
shot but `c1-lake-enhanced`, `viewer-bhawk`, `empty-stage`, `c1-debris-rest`, `c1-stunt-marker`,
`campaign-4p-grid`, `campaign-intro-fill` and `menu-original-flag`. Only `RunTests.ps1 -Release`
renders them, so between releases a change to the stereo path, the Enhanced C5 city or coasts, the
stunt marker, a co-op campaign launch or the Original menu is caught at the next release battery,
not at its landing. Run
`-SkipUnits -SkipEngine -Release` after touching one of those subjects.

**The 2-second window is itself a gap.** Every shot is captured at frame 120 = **2.00 s** of clock
(`viewer-bhawk` 30, `c1-crash` 20, `c1-stunt-marker` 90, `c1-flight-kill` 280, `c1-debris-rest`
360), so anything whose period is seconds long is barely sampled: the
ground-vehicle route animations loop on 1.0 s and up, and two rollovers do not move a car far enough
to change a hash. A change to authored animation *timing* can pass all 13 untouched and still be
wrong — `BL-237` (2026-08-02) was exactly that, and a long-horizon unit test covers it instead.
`campaign-4p-grid` and `campaign-intro-fill` share that 2-second window too, so neither one samples
a campaign mission's later minutes.

**Not covered, deliberately.** The `TextureCycler` flipbooks are below screenshot resolution — the
water frames differ by ~2/255 and no pose in this set moves more than 9 px across a full cycle
(SHOT-3), so `--debug-anim`'s per-flipbook frame log remains the only instrument for them. Sound is
muted in every shot. The labs are unrepresented; add a shot rather than assuming they are watched.
Of the front end, only Original's top level is pinned, for the movie running behind it; C2B, the
least played map, has no shot. `campaign-4p-grid` and `campaign-intro-fill` cover a co-op campaign
launch and its intro collapse alone — a mid-mission cutscene trigger, a guest capture, a downed
pilot's spectator camera and a cutscene skip all need a human at the controls (`playtest.md`
`PT-90`–`PT-93`) rather than a scripted frame. `c1-cockpit` pins the **shipped** cockpit pass alone:
`--no-cockpit-pass` draws the same panel in the main world instead, 5.10 % of the frame apart, and
no shot pins that path. `c1-flight-kill` flies the chase-camera exterior under its own held input
(straight and firing, then a gentle bank), so a moved hash is read across the two: both moving is a
world or flight change, `c1-cockpit` alone is the interior.
