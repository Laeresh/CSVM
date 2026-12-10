# Generated world load times, second pass (#605)

**ACTIVE PLAN** (written 2026-12-10). It sits in `docs/`, which by this repo's convention makes it a
live plan. When every item lands, the closing commit deletes this file and records the completion in
its message.

The first pass landed on main at `43eae84da` (`git log --grep=#605` has the measurements and what
changed). A ridge-and-valley world (`--fly "--stage=generated:appalachia,1"`) loads in about 31 s
against 86.5 s before, against about 5 s for an original chapter. This plan takes the next steps, in
the order below. Streaming objects by distance is out of scope: placing them costs 0.5 s.

## Milestone goal

- The complete battery is back inside its budget, or the overrun is shown not to be this work's.
- The grid solve no longer sits on the load's critical path for a career sortie.
- The exact, cheap fixes below land with output unchanged.

**Every change keeps the output byte-identical.** A load-time change that moves a map, a frame or a
placement is a bug, not a trade.

## Ground rules

- **Evidence is a lead to verify.** Each item's Evidence line gives its confidence.
- **Read `docs/verification.md` before measuring.** Timings on the user's rig vary by 30 % between
  runs under load (the sweep gave 42 s where a lone run gave 31 s); compare runs taken back to back.
- **Measure with a probe, never a foreground window:**
  `.\scripts\RunProbe.ps1 -TimeoutSec 400 --fly '--stage=generated:appalachia,1' --frames=2 "--screenshot=<abs png>"`,
  then read the `[perf] startup` line and `pixmd5=` in the probe's `.out`. Add `--career-seed=1` for
  the career path. A solve alone: `'--stage=generated:appalachia,1' "--dump-generated-map=<abs png>"`.
- **Equality check before landing:** map dumps for appalachia, desert, islands and plains at seeds 1,
  7, 42 and 1104217627, and `--fly` frame-2 `pixmd5` at seeds 1 and 42, against main. Baseline
  hashes (main at `6ac837088`, unchanged by `43eae84da`): maps appalachia-1 `CF7705D1`, `--fly`
  appalachia-1 `8a26b43e`, appalachia-42 `23a67cda`, desert-1 `607f7aa3`, desert-42 `11b001b8`,
  islands-1 `28c386a0`, islands-42 `063c6042`, plains-1 `3b83b3b3`, plains-42 `8f7dbe69`. A
  sweep script that runs all of it is easy to rebuild from those flags.
- **Profiling works:** `dotnet-trace collect -p <godot pid> --duration 00:00:01:05 --format Speedscope`
  attached to a `--fly` probe that stays alive (no `--screenshot`, `-TimeoutSec 100`). A process that
  exits before the trace ends gives a trace with no managed stacks. Aggregate the `evented` profile
  of the main thread by inclusive time.
- Land through `Land.ps1`; StyleCop wants fields before methods and public before private members.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, regression check

1. ☑ Check whether `43eae84da` slowed the unit tests: the landing battery took 334 s against its
   300 s limit, units 118 s against 75 s. Evidence: lead-only. Compare `RunTests.ps1 -SkipEngine
   -SkipGoldens` unit time on `43eae84da^1` and `43eae84da`, back to back. Suspects: the parallel
   chunk build, `ForestCover.Survey` and `GeneratedForest.PrepareCopies` competing with xUnit's own
   parallelism in the generated-world tests. If it is ours, fix it (cap the degree of parallelism, or
   run the inner loop serially under tests); if not, the overrun is the landing gate's to settle by
   moving suites to the release tier, never by raising the limit.
   **Outcome:** not ours. Two alternating rounds of `-SkipEngine -SkipGoldens`: CSVM.Tests took
   2 m 24 s / 2 m 16 s at `6ac837088` and 2 m 0 s / 2 m 3 s at `43eae84da`.

### Wave B, solve off the critical path

2. ☑ Start the grid solve on a worker thread as soon as a sortie's seed is known, so the world build
   finds it cached. Evidence: traced-to-code. `GeneratedWorld.Solve` keeps one grid keyed on the
   `SeamTiles.Load` instance and its arguments; the solve makes no Godot call. Seed known at the
   contract board (`CareerSortiePages`, which already solves for the briefing) and at the launch
   (`GameSession`'s `Generated`). The cache must let a second caller wait on the running solve
   rather than start its own. Saves about 8 s (setup) on a career load.
   **Done on `perf-605b`:** the cache holds a `Lazy<Grid>`, so a caller during a running solve waits
   on it (`GeneratedSolveCacheTests`). A menu sortie's briefing solve now covers the launch. A CLI
   launch gains nothing from an early start, since the solve starts at once there; not done.

### Wave C, exact cheap fixes

3. ☑ `HangarFootprints.Pieces`: cache each mesh's connected-piece grouping, so shared model meshes
   are not unioned again for every placed copy. Evidence: traced-to-code, 1.4 s walk.
   **Done on `perf-605b`:** grouping cached per mesh in `Of`; `Hull` keeps Distinct+stable-sort order
   without LINQ. Footprints 1.46 s to 1.23 s and 2.06 s to 1.88 s in back-to-back pairs.
4. ☑ Viaduct site search (`GeneratedRail.PlaceViaduct`, `Holds`, `Spills`, `Dry`): 2.7 s a solve.
   Cache `Dry`/`Wet` by exact point, or run the cheap abutment tests before `Spills`. Evidence:
   traced-to-code for the cost, lead-only for which fix keeps the order of tries and so the site.
   **Done on `perf-605b`:** a point cache never hits (bays move the pier 22.5 m, rows step 4 m).
   Instead each turn's sites run in parallel, `ParallelLoopState.Break` keeping the first fit in
   order. `gamez` 13.8 s to 10.6 s and 15.2 s to 12.2 s in back-to-back pairs (appalachia seed 1).
   Wave B and C kept all 16 maps and 8 `--fly` frames identical to main.
5. ❌ `ForestCover.Calibrate`'s four surveys and `GeneratedForest`'s own: share one survey where the
   gains have not moved it. Evidence: lead-only, 1.7 s forest creation.
   **Disproven:** each pass reads the gains the last one moved, and the forest's and the census's
   surveys stand at other points (grid centre, the eye), so none can be shared exactly.

### Wave D, investigate before fixing

6. ☐ Texture uploads, about 4 s inside `ImageTexture.CreateFromImage` from
   `SceneBuilder.BuildMaterial`. Log texture count and sizes first; decide only once it is known
   whether it is count, size (HD packs) or render-thread sync. Evidence: lead-only. The 4 s was
   profiled on a run that read the HD pack; a `--det` run (every `--screenshot` probe) reads none
   and still spends about 4.5 s in `world`, so measure both.
7. ☐ Farm blocks (2.3 s) and camps (1.6 s) in the solve: profile `GeneratedFarms.LayBlock` and
   `GeneratedCamps.Lay`. Both lay in a fixed random order, so any fix must keep that order.
   Evidence: lead-only.

## Dependency and parallelism notes

Linear: A1 first, since it may change how B2 and C items use threads. B2 and C4 both touch the solve
path but different files (`GeneratedWorld.cs` and its callers against `GeneratedRail.cs`).
