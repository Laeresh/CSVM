# Career sorties: routes, new jobs, regional ambushes, crates, bombs and nation wars

**ACTIVE PLAN** (written 2026-12-04). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it once its first item starts. When every
item lands, the closing commit deletes this file, records the completion in its message, and clears
the "Current status" pointer; any live prose linking this file by path is unlinked in the same
commit.

This plan takes the sortie ideas from `docs/career-mode.md`'s phase 8 list and builds them in one
run. It starts after the career branch (`ccr-8016035e-a2d0lf`) lands on main, and it runs on a new
branch from main, not on the career branch. It adds routes with several waypoints to the generator,
the recon and smuggling jobs on those routes, ambushes over the region's own ground, a crate pickup
hook with our own crate models, a bomb weapon type, and contracts of one nation against another.

Out of scope, filed as their own backlog issues: the rescue job (#473), the air race wager, time of
day on generated worlds, and every gang idea from phase 8 (the tabletop's six stats, portraits and
biographies, the broker as a dealer, retirement and its endings, alliances and factions, map-nation
liveries, the 3D planning room, guests acting in the career pages, the economy retune). The other
filed career issues stay parked.

The four backlog issues this plan draws (#471, #472, #464, #477) were read in this session but not
re-verified still-open against the code. Each item carries a re-verify TODO.

## Milestone goal

- A strike can name several bases to hit, and a patrol flies along waypoints and meets the enemy on
  the way rather than at one spot.
- A port's board offers a recon job and a smuggling run, both flown along those routes.
- A trip's ambush flies over ground that looks like the region it happens in: open water on the
  Hawaii crossings, the region biome's generated world elsewhere.
- A career sortie can carry a crate to pick up, and supply dumps everywhere are our own models, not
  the C2 hut.
- The gang's planes can carry a bomb.
- Map nations hire the gang against rival nations at a tuned share.

**No gang or economy changes ride along.** The plan changes what a sortie flies; the screens between
sorties, the crew and the prices stay as they are, so the economy retune can later judge one settled
set of jobs.

## Decisions (2026-12-04)

| # | Question | Decision |
|---|---|---|
| 1 | Which phase 8 group becomes the plan after career lands | **Sorties**: waypoints, ambush ground, crate hook, bomb. The gang ideas become issues |
| 2 | Do the filed jobs join | **Recon (#471) and smuggling (#472)**, since both build on waypoint routes. Rescue (#473) and the air race wager stay issues |
| 3 | Time of day on generated worlds | **An issue for later**, not this plan and not WorldGenerator's |
| 4 | Filed career issues that join | **#464 (our own crate models) and #477 (nation against nation)**. #470 (flak battery) and #462 (REARM) stay parked |
| 5 | How the left-out ideas are filed | **One backlog issue each**; phase 8's list in `career-mode.md` points at the plan and the issues |
| 6 | Wave order | **Routes, then recon and smuggling, then ambush ground, crates, the bomb, nation contracts last** |

## ⚠ Read this before implementing anything

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | none yet | |
| **Direction sound, magnitude a judgement call** | none yet | |
| **Leads only, no mechanism yet** | every item | The items come from a scoping conversation and the issue texts. Read the generator and the original data before building; a disproof is a fine result. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

<TODO: survey before wave E and wave D: the original's bomb weapons (career-mode.md's full-board
decision 14 names a glidebomb `wep_25`, "gb", in the weapon table; which aircraft and loadouts carry
it), and what the original ships for a crate pickup (CM missions' crates and their trigger). Cite
files by path.>

## Ground rules

- **Original-game data drives everything.** Read the reader/compiled JSON before writing a handler;
  never guess a value. Inventing content is the mistake this project makes most often.
- **Evidence is a lead to verify, not a finding to implement.** Confirm every claim against the
  data/code before building on it; **a correct disproof that lands no code is a success here**, not a
  failure. Mark each item's Evidence with its confidence (traced-to-code / direction-sound-magnitude-
  TUNE / lead-only).
- **`PROJECT_CONTEXT.md` + the module's entry in `docs/architecture/<Namespace>.md` (plus its index
  bullet in `docs/architecture.md`) / `docs/formats/` are updated in the same turn** as each landed
  item; a landed item gets its record in the landing commit's message and its issue is **closed**. New decodes land with their `docs/formats/` page.
- **Read `docs/verification.md` before measuring anything**, the instruments here mislead; cite the
  rule that bites per item.
- **Verify against a full 8-chapter `--freecam --chapter=<X>` regression** (zero errors, same
  mesh/node counts unless the change is meant to add coverage) plus a targeted capture at the
  location the report came from.
- **Read the module's entry in `docs/architecture/<Namespace>.md` (found through the index in
  `docs/architecture.md`) before modifying it,** then the comments on the members you touch; dead
  ends are in the landing commits (`git log --grep=<ID>`), so search those before re-chasing one.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, routes with several waypoints

1. ☐ A strike with more than one base to hit
2. ☐ A patrol flown along waypoints, the enemy met on the way

### Wave B, jobs on the routes

11. ☐ The recon job (#471)
12. ☐ The smuggling run (#472)

### Wave C, ambushes over the region's own ground

21. ☐ An ambush on a Hawaii crossing flies over open water
22. ☐ An ambush elsewhere flies the region biome's generated world

### Wave D, crates

31. ☐ A crate pickup hook, with our own crate models on every map (#464)

### Wave E, the bomb

41. ☐ A bomb weapon type the gang's planes can carry

### Wave F, nation against nation

51. ☐ Map nations hire the gang against rival nations (#477)

## Dependency and parallelism notes

A1 and A2 build the route shape B11 and B12 fly, so wave A blocks wave B. Waves C, D and E are
independent of each other and of wave B. F51 comes last because its contracts may use every job
above. Every item touches `MissionGenerator` and the pinned `--career-seed=` sorties in
`CareerSuites`: a new draw takes its own stream so no existing roll moves (as #477 already
requires). <TODO: name the file-ownership boundary for any two items run in parallel worktrees.>

---

# Wave A, routes with several waypoints

## A1 ☐ A strike with more than one base to hit

**Goal.** A strike contract can name two or more ground sites to destroy, briefed as one route, each
a separate objective, and the sortie is won when the primary sites fall.

**Evidence (confidence: lead-only).** From `docs/career-mode.md`'s phase 8 idea "Missions with
several waypoints". <TODO: where the strike picks its one site today, and how objectives are wired
(`MissionGenerator`, `Site.cs`).>

**Approach.** <TODO: how the generator draws several sites, and how the briefing chart pins and
debrief stamps show them.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

## A2 ☐ A patrol flown along waypoints, the enemy met on the way

**Goal.** A patrol contract flies a route of waypoints, and the enemy is met along it rather than
waiting at one spot.

**Evidence (confidence: lead-only).** From the same phase 8 idea. <TODO: how a patrol places its
enemy today.>

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** <TODO>

# Wave B, jobs on the routes

## B11 ☐ The recon job (#471)

**Goal.** A port's board offers recon. The sortie names two to four sites with a checkpoint zone at
each, low enough that the pilot has to come down to it, with enemy fighters or flak near them by the
contract's threat. It is won by passing every checkpoint and leaving, and lost by being shot down,
over a chapter world and over each generated biome that exposes at least two sites.

**Evidence (confidence: lead-only).** Issue #471. Sites come from `GeneratedSites` landmarks and
`SiteCatalogue.Settlements` on a generated world, and authored zones on a chapter. <TODO: re-verify
still-open against gh issue view 471 --json state + the code.>

**Approach.** A new `JobType` on A1/A2's routes, with stunt zones as the camera checkpoints. <TODO>

**Model recommendation.** <TODO>

**Verify.** <TODO>

## B12 ☐ The smuggling run (#472)

**Goal.** Underworld brokers offer a smuggling run that raises heat and pays above the other jobs. A
route of zones runs under a ceiling (below the crests on a generated world); climbing over it for
more than a moment alerts a patrol that hunts the plane. It is won by reaching the destination inside
the time (a landing strip where the world has one), with the pay cut or the patrol called by each
alert.

**Evidence (confidence: lead-only).** Issue #472. <TODO: re-verify still-open against gh issue view
472 --json state + the code.>

**Approach.** A new `JobType` on A2's routes, the stunt danger zones as the route and a hidden
detection volume. <TODO>

**Model recommendation.** <TODO>

**Verify.** <TODO>

# Wave C, ambushes over the region's own ground

## C21 ☐ An ambush on a Hawaii crossing flies over open water

**Goal.** A trip's ambush on the Hawaii crossings flies over open water from an original world such
as C1C or C2B, not over the destination's mooring.

**Evidence (confidence: lead-only).** From `docs/career-mode.md`'s phase 8 idea "Ambushes over the
region's own ground", which notes water needs no generator. <TODO: where a travel ambush picks its
world today.>

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** <TODO>

## C22 ☐ An ambush elsewhere flies the region biome's generated world

**Goal.** A trip's ambush over a region flies a generated world of that region's biome, so the fight
looks like the region.

**Evidence (confidence: lead-only).** Same phase 8 idea. <TODO: which regions have a biome, and the
cost of generating a world for an ambush.>

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** <TODO>

# Wave D, crates

## D31 ☐ A crate pickup hook, with our own crate models on every map (#464)

**Goal.** A career sortie can carry a crate to hook and bring home. Every career strike or ground
defence places a supply dump built from our own models (crate stacks, crates, tents), never the C2
hut, still destroyable, counted, marked "Supply Dump" and aimed at by raiders; the original missions
that place huts themselves are untouched.

**Evidence (confidence: lead-only).** Issue #464: `MissionGenerator.TargetPrefabs` places
`supply_dump`, the C2 hut; the Plains biome (#450) already builds a dump from
`CSVM/data/plains_models`, which is the path to reuse. The crate hook is the phase 8 idea "A crate
pickup hook". <TODO: re-verify #464 still-open against gh issue view 464 --json state + the code; how
the original's crate pickup works.>

**Approach.** Reuse the Plains dump builder, loaded on chapter maps too. <TODO: the hook.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** Existing mission draws stay where they are: the pinned career tests must not change.

# Wave E, the bomb

## E41 ☐ A bomb weapon type the gang's planes can carry

**Goal.** A bomb the market sells and the hangar fits, which strikes can use on ground targets.

**Evidence (confidence: lead-only).** The phase 8 idea "a bomb weapon type". `docs/career-mode.md`'s
full-board decision 14 notes the weapon table has a glidebomb (`wep_25`, "gb"). <TODO: what the
original data ships for it, and whether a player plane can mount it.>

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** <TODO>

# Wave F, nation against nation

## F51 ☐ Map nations hire the gang against rival nations (#477)

**Goal.** Every map nation lists rival nations among its enemies, pairs proposed for the user to
confirm. A nation's contracts aim at a rival nation at a tuned share (`CareerTunes`), so a career in
any region meets nation-against-nation work regularly. Standing follows as for any contract.

**Evidence (confidence: lead-only).** Issue #477: `Factions.Assign` draws the target from the
employer's `enemies` in `CSVM/data/career_factions.json`; most nations list only pirate gangs, and
the port's own nation is the likeliest employer (`HomeNationWeight` 4). <TODO: re-verify still-open
against gh issue view 477 --json state + the code.>

**Approach.** <TODO>

**Model recommendation.** <TODO>

**Verify.** A test over many boards in each region checks the share of nation targets lands near the
tune. <TODO: the rest.>

**⚠ Traps.** No new draw may move an existing roll: the pinned `--career-seed=` sorties keep their
job, threat and seed.
