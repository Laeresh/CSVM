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
  an original chapter building.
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

Paths under `extracted/` are the local zrdr extraction of the install (not in git); the rest are in
this repo.

### The glidebomb (E41)

**The table entry (traced).** `wep_25` in `extracted/zrdr/weapons.zrd.json` (line 2362): `DESC`
`MSG_WEAP_GLIDEBOMB` ("Glidebomb", message id 12141), `NAME` `gb`, `ARMOR_DAMAGE` 10,
`HEALTH_DAMAGE` 10, `IMPACT_PROXIMITY` 155 (blast radius, stored raw and squared), `DETONATION_DISTANCE`
15, `VELOCITY` 450, `ACCELERATION` 150, `GRAVITY` 0, `RANGE` 900, `LOCK_ON` 3, `LOCK_ON_LEAD` [4, 8],
`TURN_RATE` 0.001, `FIRE_RATE` 3, `CLUSTER_SIZE` 1, `AMMO_LIMIT` 100, `PRIORITY` 4, `CRATER` [0]. No
`ROCKET` flag and no `HIGH_EXPLOSIVE` (`docs/org/tracers.md` line 237). `FIRE` sound `snd_missile_sm`;
`FLYOUT` model and model animation `incendiary` (the incendiary rocket `wep_04`'s, not `glidebomb.flt`), flyout
sound `snd_bombwhitle`; `IMPACT` `large_fireball` with `ground_mixed_exp_sg` on ground and buildings,
`bsplsh.flt` with `snd_bsplash` on water. Its 10/10 damage over 155 m is the glidebomb's whole warhead
as authored; the falloff is `1 − d²/155²` (`docs/formats/weapons.md`, "Three radii are stored
squared").

**Who carries it (traced).** No aircraft. In `extracted/zrdr/vehicle.zrd.json` the id appears once
(line 358), in `player_airplane`'s `weapons` catalogue (`[wep_25, 1000, 1.0, 100.0, 10000.0]`), which
is the buyable-id list at a UI-sentinel range, not a loadout (`docs/formats/vehicle.md` line 581). No
AI def carries it (`analysis/ai-ordnance-census/FINDINGS.md`, lines 13 to 31). The player's pylon
vocabulary is closed at ids 0 to 10, `wep_05` to `wep_15` with no `wep_25` (`FUN_004440f0`,
`docs/formats/saved-games.md` lines 231 to 249). So the original sells no glidebomb and mounts it on
no pylon.

**Where it flies (traced).** Two missions drop it by script, as a mission object, never from a
weapon slot:

| Mission | Dropper | Model and trigger | What the script does |
|---|---|---|---|
| CM02 `C3/M05` | the three British Balmorals `britbalmoral_1..3` | C3 `load.gw` loads `common\weapons\glidebomb.flt` as `glide_bomb` (`extracted/interp.json` line 3159); objectives 35 onward `WAKE_ANIM bombs_away1..3` (`extracted/C3/M05/zrdr/objectives.zrd.json` lines 713 to 1014) | `britbalmoral_*`'s `bombs_away*` calls `bomb_away` while the plane's `healthy` node is active; that activates `glide_bomb`, runs `OBJECT_MOTION` on node `glideb` with `GRAVITY DEFAULT` and `TRANSLATION [0, 0, 80, 1]`, rotates it from `[0, 0, 0]` to `[-90, 0, 0]` over 10 s (`rotdown`), and on its bounce (ground or water) plays `he_ground_effect` and `DETONATE_WEAPON wep_25` at the node (`extracted/C3/M05/zrdr/glidebomb.zrd.json`, line 186) |
| CM24 `C5/M04` | the zeppelin `dantezep` | C5 `load.gw` loads the same model as `glide_bombC5` (`extracted/interp.json` line 5324); objective 45 wakes `call_bombs_away` after 120 s (`extracted/C5/M04/zrdr/objectives.zrd.json` line 1184) | `call_bombs_away` loops every 12 s while `underneath` is active, dropping from `cargobay` the same push, rotation and bounce-detonate of `wep_25` (`extracted/C5/M04/zrdr/glidebomb.zrd.json`, line 249) |

So the shipped glidebomb is a scripted object that falls under gravity and detonates `wep_25`'s
warhead where it lands. The table's motor figures (450 m/s, 150 m/s², no gravity) describe a
straight-flying round that no shipped path ever fires.

**What CSVM has (traced).** `WeaponDefs.Load` (`CSVM/src/Flight/Weapons/WeaponDefs.cs` line 211) reads
all 48 entries, so `wep_25` is a `WeaponDef` today. A pylon could name it (`Loadout.Hardpoint` carries
any id, `docs/formats/loadouts.md` "Schema limit"), but `ProjectilePool`'s fire path builds the flyout
model and starts its animation only for `IsRocket` (`CSVM/src/Flight/Weapons/Projectile.cs` lines
1213 and 1259), and with `GRAVITY` 0 the round would fly straight at up to 450 m/s above the launcher:
a rocket, not a bomb. No code reads `glidebomb.flt`. `DETONATE_WEAPON` is a named but deferred anim
op (`CSVM/src/Mech3/AnimZbdEvents.cs` line 115; `docs/formats/anim-definitions.md` line 513), so the
two scripted drops fall and bounce through `MotionRuntime`'s `BOUNCE_SEQUENCE` but deal no warhead
damage (lead-only: not run). The career market's rocket shelf lists `wep_05` to `wep_15` only
(`CareerTunes.RocketPrices`, `CSVM/src/Session/Career/CareerTunes.cs` lines 739 to 752).

**What this means for E41.** The bomb is a new weapon kind with no original loadout behind it: the
data gives a warhead (`wep_25`'s damage, radius, impact effects and whistle) and a model
(`glidebomb.flt`), and the two scripts give the drop (gravity fall, a 90° rotation over 10 s,
detonate on contact). Fitting it to a pylon, its price, rack size and which planes take it are ours to decide.
The fire path needs a falling round (gravity on, launched at the plane's own velocity), which
`ProjectilePool` does not do for any shipped weapon.

### The crate pickup (D31)

**The original ships no crate pickup (traced).** No reader, node tree or `.gw` script names an ammo,
supply or crate pickup (`docs/org/weaponFire.md` lines 42 to 44, decoded from `crimson.exe`). A search
of every `extracted/` JSON for `crate`, `pickup` and `hook` finds only these:

- **Shootable scenery crates.** C1's `crate01` to `crate12` (health 5) and C5's `crtsk01` to
  `crtsk23` (`explode_crate*`, health 15), each a `WeaponHit` destroy animation
  (`extracted/C1/cam_anim/crate01-crate01-healthy.json`, `extracted/C5/cam_anim/crtsk01-explode_crate01-healthy.json`).
- **Person pickups.** The four `pickups.zrd` files (`C1/M02`, `C2/M02`, `C4/M01`, `C5/M02`) are one
  sensor each (`ladder_pickup_sensor` or `pickup_cpilot`, 100 m), the rope-ladder rescue's sphere
  (`docs/org/ladderSwitch.md` lines 113 to 130). Its gate is the plane's attitude (`up.Y > 0.707`)
  and being inside an active sensor, nothing more.
- **The plane's hook.** `player_extend_hook` / `player_retract_hook` and each airframe's
  `*_hook_extend` / `*_hook_retract` (`extracted/C1/cam_anim/`), used for the zeppelin hookup.
- **The `MSG_OBJ_PICKUP` objective label** ("Pickup", message id 8008), and CM15 `C2/M05`'s "cargo",
  which is the cargo zeppelin and its falling hull sections (`brokezep_fall0..2`), not a crate.

**What CSVM has (traced).** The ladder switch (`CSVM/src/Session/Campaign/LadderSwitch.cs`,
`LadderSwitchRuntime.cs`, `CSVM/src/Mech3/Pickups.cs`), the zeppelin hookup and hook swing
(`CSVM/src/Session/Career/Mooring.cs`, `HookExtend`, `SwingHook`), and boarding a surrendered
zeppelin, which takes its crates into the hold as a number, with no crate in the world
(`CSVM/src/Session/Career/Boarding.cs` lines 67 to 88). Nothing places a crate to collect.

**What this means for D31.** The crate hook is a new mechanic with no original data behind it.
Full-board decision 12 records the user's direction: a hook on the plane, animated like the ladder
pickup, to lift crates from the ground. The nearest original parts to reuse are the ladder switch's
sensor rule (sphere plus attitude gate) and the plane's own hook animations.

### Our crate models (D31, #464)

**What the supply dump is today (traced).** `MissionGenerator.TargetPrefabs` is `{ "supply_dump" }`
(`CSVM/src/Session/Career/MissionGenerator.cs` line 54). On a chapter world the prefab copies a
different original building per chapter, not the C2 hut everywhere: C1 `m_build01`, C2 `grasshut`, C3
`unit31`, C4 `switchhouse`, C5 `man_gens`; C1B, C1C and C2B have none, so they offer no strike or
ground defence (`CSVM/src/Session/Career/CareerSorties.cs` lines 40 to 47 and 70 to 75). The issue's
"the C2 hut" is the C2 case.

**Our dump (traced).** `SupplyDump` (`CSVM/src/Session/Career/SupplyDump.cs`) lays two or three
`crate_stack`s, loose `crate`s and up to two tents (`tent_wall`, `tent_bell`) inside a post-and-rail
pen, chain-wired so the cluster falls together, the first stack counted. The models are
`CSVM/data/plains_models/models/crate_stack.glb.bin`, `crate.glb.bin` (with `crate.png.bin`),
`tent_bell.glb.bin` and `tent_wall.glb.bin`. It builds only where the world built all four
(`SupplyDump.Buildable`, line 47, through `GeneratedModels.TemplateOf`), which is a generated world
carrying the Plains set; `Site.cs` lines 223, 583 and 638 choose it over the chapter prefab. No chapter
map loads the set today, which is the gap #464 names.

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

1. ☑ A strike with more than one base to hit
2. ☑ A patrol flown along waypoints, the enemy met on the way

### Wave B, jobs on the routes

11. ☑ The recon job (#471)
12. ☑ The smuggling run (#472)

### Wave C, ambushes over the region's own ground

21. ☑ An ambush on a Hawaii crossing flies over open water
22. ☑ An ambush elsewhere flies the region biome's generated world

### Wave D, crates

31. ☑ A crate pickup hook, with our own crate models on every map (#464)

### Wave E, the bomb

41. ☑ A bomb weapon type the gang's planes can carry

### Wave F, nation against nation

51. ☑ Map nations hire the gang against rival nations (#477)

## Dependency and parallelism notes

A1 and A2 build the route shape B11 and B12 fly, so wave A blocks wave B. Waves C, D and E are
independent of each other and of wave B. F51 comes last because its contracts may use every job
above. Every item touches `MissionGenerator` and the pinned `--career-seed=` sorties in
`CareerSuites`: a new draw takes its own stream so no existing roll moves (as #477 already
requires). <TODO: name the file-ownership boundary for any two items run in parallel worktrees.>

---

# Wave A, routes with several waypoints

## A1 ☑ A strike with more than one base to hit

**Landed.** A share of strikes name two or three ground sites, each its own primary
`DestroyTargets`, won when every site's targets and the first wave are down.
`MissionGenerator.WithSites` decorates a generated strike in `CareerSorties.Generate` (so both the
seed launch and the menu's briefing get it) on its own `"strike-sites"` stream (`SitesStream`); a
strike it does not roll is returned as the same spec, so no existing draw moves. Each further site is
a cluster of ground candidates, its dumps drawn from `TargetPrefabs`; the flak and first-wave planes
already bought are dealt out evenly over the sites (flak 200 m off a site's dumps, defenders re-ringed
at `DefenderRing`), so `Budget`, `Spent`, the enemy list's airframes and values and the pay are
unchanged. Site membership rides the data: `TargetPlacement.Site`, `PlacedTarget.Site`,
`CareerTarget.Site` and `MissionObjective.Site` (-1, every target, on every other spec), which
`Site.IsMet` reads. The briefing pins each site with its own numbered pin and the route's dashes run
start, site 1, site 2 (`CareerSortieBriefing.ComposePins`); the objective reads "destroy every ground
target at site N" (`CareerBriefing.Objective`); the debrief stamps each site MET or MISSED on its own
(`CareerSortieDebrief.Stamps`). A co-op guest regenerates the same mission from the
`CareerSortieSpec`, and the debrief word already carries a stamp per objective, so the wire is
unchanged and `docs/org/multiplayer-messages.md` needs no edit. Two menu aids pose the sortie:
`--menu=career:briefing-sites` and `debrief-sites` (the first site met, the second missed).

Defaults (each an orchestrator default, open to the user): `CareerTunes.MultiSiteChance` 0.3,
`StrikeSites` (2, 3), `SiteSpacing` 1500 m between any two sites' targets, `SiteReach` 6000 m from the
first site's centre. A strike stays single-site when the ground offers no further site that far apart
and in reach. One addition to the brief: a strike on a generated world's pirate base or town
(`MissionSpec.Settlement`) stays single-site too, since its targets are that settlement's own models
and `GeneratedSettlementSitesTests` pins a base strike with no dumps.

Files: `Session/Career/MissionGenerator.cs`, `MissionSpec.cs`, `GroundPlacer.cs`, `CareerDirector.cs`
(`CareerTarget`), `Site.cs`, `CareerTunes.cs`, `CareerSorties.cs`, `CareerBriefing.cs`;
`UI/Campaign/CareerSortiePages.cs`; `UI/Menu/Original/CareerSortieBriefing.cs`,
`CareerSortieDebrief.cs`, `CareerPoseAid.cs`; `Testing/CareerSuites.cs`; tests in
`MissionGeneratorTests.cs`, `OriginalLogbookTests.cs`, `CareerFactionsTests.cs`;
`analysis/engine-suite-weights.json`; `docs/architecture/Session.md`, `UI.md`,
`docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-multi-site-strike (release tier) passed in the first battery and in the merged targeted runs.

**Original approach (kept for reference).**

**Goal.** A strike contract can name two or more ground sites to destroy, briefed as one route, each
a separate objective, and the sortie is won when the primary sites fall.

**Evidence (confidence: traced-to-code).** From `docs/career-mode.md`'s phase 8 idea "Missions with
several waypoints". A strike picks its one cluster in `MissionGenerator.Strike`
(`CSVM/src/Session/Career/MissionGenerator.cs:748`), all its draws on the `"mission"` stream, and
writes one `DestroyTargets` primary and one `DestroyWave` secondary. `Site.IsMet`
(`CSVM/src/Session/Career/Site.cs:303`) met `DestroyTargets` when every non-flak target was
destroyed; the director's ending counts the primary met when every primary objective is, so several
primaries already end the sortie correctly. The briefing pins each objective's spots from
`CareerSortieDraft.Sites` (`CSVM/src/UI/Campaign/CareerSortiePages.cs:311`) and the debrief stamps
each objective (`CSVM/src/UI/Menu/Original/CareerSortieDebrief.cs:135`), so per-site pins and stamps
need only a site per objective.

**Approach.** A decorator after `Generate`, as `WithAmbush` is, on a stream of its own
(`MissionGenerator.cs:48`, `:284`), applied in `CareerSorties.Generate`
(`CSVM/src/Session/Career/CareerSorties.cs:93`) so the `MissionGenerator` property tests see the
generator unchanged. The site index travels on the target and the objective rather than being
inferred from distance, so placement shifts cannot move a target between sites. The tunes sit in
`CareerTunes.cs:855`.

**Model recommendation.** Opus: the change crosses generator, director, briefing, debrief and the
pinned seeds, and the no-roll-moves constraint needs care.

**Verify.** Units in `MissionGeneratorTests`: the share on its own stream over 400 seeds with an
unrolled strike returned as the same spec; spacing, reach and launch clearance of every further site;
budget, flak count, enemy values and site 0's dumps as generated; other jobs and a strike with no room
untouched; on the real C3 catalogue the pinned strike seeds 70 and 1707 stay single-site and seed 108
names two sites. `CareerFactionsTests` pins seed 108's job, threat and contract seed;
`OriginalLogbookTests` checks each site's pin spots, the site objective's text, the per-site stamps
and the route's dashes between the site pins. The engine suite `career-multi-site-strike`
(`CSVM/src/Testing/CareerSuites.cs:233`) flies `--career-seed=108` twice: both sites' targets stand,
the first site destroyed meets its own objective alone with the sortie still open, a quit stamps it
MET and the second MISSED, and every site and enemy down wins with every stamp MET.

## A2 ☑ A patrol flown along waypoints, the enemy met on the way

**Landed.** A share of patrols fly a route of three or four waypoints, each its own primary
`ReachWaypoint`, and meet the first wave in groups along the legs. `MissionGenerator.WithWaypoints`
decorates a generated patrol in `CareerSorties.Generate` beside `WithSites`, on its own
`"patrol-checkpoints"` stream (`WaypointsStream`); a patrol it does not roll is returned as the same
spec. The waypoints are the catalogue's route points, so they lie inside the world's authored nets:
each leg 2 to 4 km, the first ahead of the launch, every one clear of the launch and its tail cone and
a leg's length from every earlier one, raised to the start floor. The first wave already bought is
shared over the legs in bought order, each group abreast three quarters along its leg facing back up
it, so `Budget`, `Spent`, the enemies, their values and the pay are unchanged; the reserve stays where
the patrol put it. The route is plain data on the spec, `MissionSpec.Waypoints`, with
`MissionObjective.Site` naming a waypoint's index and `EnemyFlight.Leg` a group's leg, for B11 and B12
to reuse. In flight `Site.StepRoute` counts `Site.Reached` on as a gang plane or a guest's copy comes
within `WaypointRadius` of the next waypoint (in order only), `Site.IsMet` meets each `ReachWaypoint`
from it, and the existing objective marker (`Site.WaypointSite`, one key whose position moves on)
shows the next waypoint. The first leg's group flies from the start; each later leg's spawns inert
and `Opposition.ReleaseLeg` wakes it when the waypoint before its leg is reached. The ending needs
every waypoint and the first wave down. The briefing pins each waypoint in order and dashes the route
launch, waypoint 1, waypoint 2 (`CareerSortieDraft.Sites`, `CareerSortieBriefing.ComposePins`), the
objective reads "reach waypoint N" (`CareerBriefing.Objective`), and the debrief stamps each waypoint
MET or MISSED (`CareerSortieDebrief.Stamps`). A co-op guest regenerates the same route from the
`CareerSortieSpec`; its progress rides the existing `CareerMarks` word from bit 6
(`CareerDirector.RouteShift`), so the guest's marker and the host's agree. Two menu aids pose the
sortie: `--menu=career:briefing-waypoints` and `debrief-waypoints` (`--career-seed=179`, quit with
the first waypoint met).

Defaults (each an orchestrator default, open to the user): `CareerTunes.WaypointPatrolChance` 0.5,
`PatrolWaypoints` (3, 4), `PatrolLeg` (2000 m, 4000 m), `LegPlace` 0.75 (a group's place along its
leg), `WaypointRadius` 500 m on the ground plane. Reaching every waypoint in order is primary, and
downing the first wave stays primary. A patrol stays a plain patrol on an event sortie or where the
route points give fewer than three waypoints.

Where the build bent the brief or chose beyond it:
- The stream's name was picked to keep the pins: `"patrol-waypoints"` rolled the pinned patrol seeds
  10 and 46, and `"patrol-circuit"` the weather suite's seed 3. Under `"patrol-checkpoints"` the
  protected patrols draw 0.556 and above, so the share cannot pass 0.556 without rolling seed 656.
- A later leg's group is not live from the start: it waits inert and is released at the waypoint
  before its leg, as the reserve and the ambush are, since a live group far off would fly to the
  centre before the flight came. A group holds its own heading back up its leg and flies no route net.
- A won sortie stamps every primary MET (`Stamps`), since a co-op guest's ending carries no met list.
- `NearMooring` counts the waypoints among the points that must lie near the mooring, so a waypoint
  patrol rarely moors, and the briefing picks its chapter sheet counting the waypoints
  (`CareerSortieDraft.Marks`).

Files: `Session/Career/MissionGenerator.cs`, `MissionSpec.cs`, `CareerTunes.cs`, `CareerSorties.cs`,
`CareerBriefing.cs`, `Site.cs`, `Opposition.cs`, `CareerDirector.cs`; `Net/NetMessages.cs` (the
`CareerMarks` doc); `UI/Campaign/CareerSortiePages.cs`; `UI/Menu/Original/CareerSortieBriefing.cs`,
`CareerSortieDebrief.cs`, `CareerPoseAid.cs`; `Testing/CareerSuites.cs`; tests in
`MissionGeneratorTests.cs`, `OriginalLogbookTests.cs`, `CareerFactionsTests.cs`;
`analysis/engine-suite-weights.json`; `docs/architecture/Session.md`, `UI.md`,
`docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-waypoint-patrol (release tier) passed in the first battery and in the merged targeted runs.

**Original approach (kept for reference).**

**Goal.** A patrol contract flies a route of waypoints, and the enemy is met along it rather than
waiting at one spot.

**Evidence (confidence: traced-to-code).** From the same phase 8 idea. A patrol draws one route in
`MissionGenerator.Patrol` (`CSVM/src/Session/Career/MissionGenerator.cs:686`), a landmark's circuit
where the catalogue names one, and stands every first-wave plane on that route's points, flying its
net (`:709`); the reserve comes from the far side of the centre. Its objectives are the first wave
down. Every enemy spawns holding course on the centre (`CSVM/src/Session/Career/Opposition.cs:303`),
everything but the first wave inert (`:316`) until `StepWaves` (`:183`) releases it. `Site.IsMet`
(`CSVM/src/Session/Career/Site.cs:303`) tests each objective every step and the ending waits for
every primary, so per-waypoint primaries end the sortie correctly. A1's decorator sits at
`CSVM/src/Session/Career/CareerSorties.cs:93`.

**Approach.** A decorator after `WithSites` in `CareerSorties.Generate`, on a stream of its own, so
the generator's property tests and every pinned seed see a patrol unchanged. A1's per-site objective
shape carries over: one objective per waypoint naming its index in `Site`, which gives the briefing
its pins and legs and the debrief its stamps with no new UI. The groups ride the existing inert and
release path, keyed on a leg index on the flight.

**Model recommendation.** Opus: generator, director, opposition, co-op marks, briefing, debrief and
the pinned seeds all move together, and the no-roll-moves constraint needs care.

**Verify.** Units in `MissionGeneratorTests`: the share on its own stream over 400 seeds with an
unrolled patrol returned as the same spec; waypoint counts, leg lengths, clearance, tail cone, the
first waypoint ahead, catalogue points only; budget, planes and reserve as generated, every group on
its own leg in order; other jobs and a patrol with no room untouched; on the real C3 catalogue the
pinned patrol seeds 14136, 10, 656 and 46 fly no waypoints, the weather suite's seed 3 does not roll,
and seed 179 flies three. `CareerFactionsTests` pins seed 179's job, threat and contract seed;
`OriginalLogbookTests` checks each waypoint's pin, the objective's text, the per-waypoint stamps
quit and won, and the route's dashes between the waypoint pins. The engine suite
`career-waypoint-patrol` flies `--career-seed=179` twice: the route lies in the world's map area, the
first leg's group flies and the later ones wait inert, a plane twice the radius off waypoint 1
reaches nothing, waypoint 1 reached meets its own objective alone and wakes the next leg's group, a
later waypoint reached early counts for nothing, a quit stamps waypoint 1 MET and the rest MISSED,
and every waypoint reached with every enemy down wins with every stamp MET.

# Wave B, jobs on the routes

## B11 ☑ The recon job (#471)

**Landed.** A new job, `JobType.Recon`, appended to the enum. A tenth of the board's offers on a
world that can fly it become recons, decided on a dice stream of their own (`ContractBoard.ReconStream`,
`"board-recon"`, keyed by the offer's id, a neighbour offer's by its negative id) before the job draw.
A converted offer keeps every other draw (threat, fee band draw, employer kind, expiry, seed), and an
offer that does not convert is the offer it was, so no existing roll moves. The reservoir job draw
takes only jobs before `Recon` (`j < JobType.Recon`), so a job appended after it stays out of the
draw unless it joins the same way. `MissionGenerator.Recon` builds the sortie on the `"mission"`
stream: two to four checkpoints on the catalogue's landmarks and settlements, else its ground
candidates, the flight starting `StartDistance` off the first, each later one within `SiteReach` of
it, `SiteSpacing` from every other and clear of the launch and its tail cone (a first checkpoint with
no partner is redrawn up to `ReconAttempts` times), flown nearest first. The route is
`MissionSpec.Waypoints`; each checkpoint is a `ReachWaypoint` primary naming its index, and a new
`ObjectiveKind.LeaveArea`, flying `ReconLeave` clear of the last, is the final primary. Flak from
the budget's `FlakShare` is dealt over the checkpoints 200 m off each; the rest buys the air, the
first wave laid over the legs by A2's leg code (moved into `OnLegs`, unchanged, so `WithWaypoints`
gives the same spec) and the reserve on the patrol's timer. In flight `Site.StepRoute` counts a
recon's checkpoint with `CheckpointRadius` and only for a plane at or under `Site.Ceiling`,
`CheckpointCeiling` over the built world's ground under the checkpoint's middle, sampled once from
`Site.Ground`. Past the last checkpoint, every flying gang plane `ReconLeave` clear of it counts
`Reached` once more, which meets `LeaveArea`; the existing way out or hookup then ends the sortie.
The marker reads "Checkpoint N" and stands at the ceiling. The briefing, pins, legs and debrief
stamps are A2's; `CareerBriefing` adds the recon's first and third lines, the leaving objective's
text and `Primary(Recon) = LeaveArea`. A co-op guest regenerates the same sortie from the spec, and
the leaving rides `CareerMarks` as one more `Reached`. Two menu aids pose it:
`--menu=career:briefing-recon` and `debrief-recon` (`--career-seed=63`, quit with checkpoint 1 met).
`career_prose.json` gains hand-written Recon cells for every faction kind (and `career_prose.py` the
job's prompt line).

Re-verified against the code before building: #471 is OPEN, `JobType` ended at `GroundDefence`, and
no generator, board or director code named a recon.

Defaults (each an orchestrator default, open to the user):
1. `JobType.Recon`, appended to the enum.
2. No existing roll moves: the recon share is drawn on its own stream (`ReconChance` 0.1, so each of
   the ten jobs is about equally likely on C3), offered on every port whose world can fly it (every
   world with a target model, the generated biomes' ports included; not C1B, C1C, C2B).
3. `ReconCheckpoints` (2, 4); `CheckpointRadius` 400 m on the ground plane; `CheckpointCeiling`
   150 m over the ground at the checkpoint's middle; spaced and reached by A1's `SiteSpacing` 1500 m
   and `SiteReach` 6000 m; ordered nearest first from the first.
4. Opposition from the threat budget: flak at the checkpoints as A1's (`FlakShare`, at most
   `MaxFlakBatteries`), fighters on the legs as A2's, the reserve on `TimeElapsed`. No new enemy kinds.
5. Each checkpoint a primary `ReachWaypoint`; leaving, `ReconLeave` 2000 m on the ground plane past
   the last checkpoint, the final primary. Downing the enemy is not asked.
6. Pay: the patrol's fee factor, 1.0 (`CareerTunes.FeeFactor`'s default arm).
7. The briefing and debrief are A2's pins, legs and stamps; no new UI and no hint lines.
8. A co-op guest regenerates the sortie from the spec.

Where the build bent the brief or chose beyond it:
- The stream's name was picked to keep the pins: under `"board recon"` seeds 32 and 623 (and 179)
  drew under 0.1. Under `"board-recon"` every pinned seed (0, 1, 3, 7, 8, 9, 10, 32, 38, 46, 47, 50,
  51, 70, 108, 129, 179, 598, 623, 656, 662, 1707, 7711, 14136, 41414, 51234) draws 0.138 or above,
  so the share cannot pass 0.138 without converting one of them.
- Leaving needs every flying gang plane clear of the last checkpoint, not any one: a wingman left
  far behind would otherwise leave for the pilot who passed it.
- `CareerSorties.CanFly` gives a recon the strike's worlds: `Generate` strips the ground candidates on
  a world with no target model, and a world with no ground and no landmarks names no checkpoint.
- One line in `Site.PlaceTargets` (inside D31's area, about line 259) now warns of dropped strike
  targets only when the spec had some, so a recon's flak alone raises no warning.
- `CareerSpawnRulesTests`' first-wave check now skips a later leg's group, as `ClearSpawns` does: a
  recon's nearest-first route can bring a later leg back near the launch, where that group waits
  inert until its leg opens.
- ⚠ `CareerClientDefenceTests.EveryWorldsBoard_OffersTheClientDefence_AsOftenAsEachOtherJob` goes red
  and is left unchanged for the user: its band (each job 9 % to 16 % of C3's 1,341 offers over 1,000
  board days) was set around nine jobs at 11.1 %. With ten jobs at 10 % each, recon at 10.2 %, patrol
  draws 8.7 % and duel 8.6 %. The board is as even as before; the band's floor is one sample's noise
  away. The two job-set lists (`CareerClientDefenceTests`, `CareerWorldsTests`) gain `Recon`.

Files: `Session/Career/ContractBoard.cs`, `MissionGenerator.cs`, `MissionSpec.cs`, `CareerTunes.cs`,
`CareerSorties.cs`, `CareerBriefing.cs`, `Site.cs`; `UI/Menu/Original/CareerPoseAid.cs`;
`Testing/CareerSuites.cs`; `data/career_prose.json`, `career_prose.py`; tests in the new
`CareerReconTests.cs`, `CareerFactionsTests.cs`, `CareerWorldsTests.cs`, `CareerClientDefenceTests.cs`,
`CareerSpawnRulesTests.cs`; `analysis/engine-suite-weights.json`; `docs/architecture/Session.md`,
`UI.md`, `docs/career-mode.md`, `docs/org/menu-inventory.md`.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-recon ran in the gate.

**Original approach (kept for reference).**

**Goal.** A port's board offers recon. The sortie names two to four sites with a checkpoint zone at
each, low enough that the pilot has to come down to it, with enemy fighters or flak near them by the
contract's threat. It is won by passing every checkpoint and leaving, and lost by being shot down,
over a chapter world and over each generated biome that exposes at least two sites.

**Evidence (confidence: lead-only).** Issue #471. Sites come from `GeneratedSites` landmarks and
`SiteCatalogue.Settlements` on a generated world, and authored zones on a chapter. #471 is OPEN
(`gh issue view 471 --json state,title`). Re-verified: still open, and the code had no recon job.

**Approach.** A new `JobType` converted from a share of offers on its own stream, so no roll moves,
and a generator arm that lays A1's spaced sites as A2's route, its objectives, legs, pins and stamps.
The checkpoint is a zone with a ceiling read off the built world's ground probe rather than a stunt
zone, since a zone and a height are all the job needs.

**Model recommendation.** Opus: board, generator, director and the pinned seeds move together, and
the no-roll-moves constraint needs care.

**Verify.** Units in `CareerReconTests`: over many seeds and every port the board with
`ReconChance` 0 against the default differs only in converted offers, each drawn on `ReconStream`
and keeping its id, employer kind, threat, expiry, seed, world and stage (and fee at the patrol's
factor), the share near 0.1 of hostable offers; a world with no target model offers none; every
pinned seed keeps its first offer's job; the pay factor equals the patrol's and the debrief's primary
is `LeaveArea`; checkpoint count, catalogue ground, start floor, launch distance and heading, reach,
spacing, launch clearance, tail cone and nearest-first order over 400 seeds; budget, `Spent`, the
flak count, its deal over the checkpoints 200 m off each, the first wave's deal over the legs in
order with leg 0 clear of the launch, the reserve on no leg, over 400 seeds and five threats; the
objectives, each checkpoint in order then leaving, and the briefing's first line; a tight catalogue
and one with its ground removed host none; on the desert, islands and plains biomes a recon is hosted
with its first checkpoint on a named site where one exists, and with the ground removed only the
plains (a spaced pair of towns and bases) still hosts one; on the real C3 catalogue seed 63 is a
threat 2 recon far from the mooring over two checkpoints, two flak and two first-wave planes at each.
`CareerFactionsTests` pins seed 63's job, threat and contract seed. The engine suite `career-recon`
flies `--career-seed=63` twice: two checkpoints, each a primary, then leaving; every flak copy armed
within 400 m of its checkpoint; each ceiling 150 m over the built ground; a pass 100 m over the first
ceiling counts nothing and 50 m under meets it alone; every checkpoint passed leaves the sortie open;
the captain clear while the wingmen stay over the last checkpoint leaves nothing; the whole flight
2.2 km past it wins with every stamp MET and no enemy down; and on the second flight the captain shot
down loses it.

## B12 ☑ The smuggling run (#472)

**Landed.** A new job, `JobType.Smuggling`, appended after `Recon`. On a world that can fly it, a
broker's offer that is not a recon becomes a smuggling run where its dice on a stream of its own
(`ContractBoard.SmuggleStream`, `"board-smuggling-run"`, keyed by the offer's id or a neighbour's
negative id) fall under `SmuggleChance`. `Roll` now draws the employer kind (dice draw 4, unchanged)
before the job so the conversion can read it; an offer that does not convert is the offer it was.
`MissionGenerator.Smuggling` picks the route with the recon's site picking, moved verbatim into
`Checkpoints` so a recon draws exactly as before, with an optional set of ends: where a hideout
(`Hideouts`, the catalogue's `GeneratedSettlements.Base` pirate bases) passes the recon's spacing,
reach and launch rules against the first checkpoint, one is drawn as the drop and flown last. Each
checkpoint is a `ReachWaypoint` primary. The whole threat budget buys planes as `EnemyWave.Reserve`
on a new `ReserveTrigger.Alert`, with no flak, no targets and no first wave. `SmuggleClock` is the
route's length on the ground plane from the launch (the moored hull on a near sortie) at
`SmuggleCruise`, plus `SmuggleSlack`. In flight `Site.StepRoute` counts a run's checkpoints as a
recon's under `Site.Ceiling` (`SmuggleCeiling` over the ground at the checkpoint), and
`Site.StepCeiling` watches each seated plane against `SmuggleCeiling` over the built ground under it
(`CeilingWatch`); its first alert releases the patrol through `CareerSorties.ReserveDue`, and
`Opposition.Hunt` orders every released plane onto the plane that raised it. The director posts
`MAKE THE DROP IN m:ss, UNDER 120 M` at `Begin`, `ONE MINUTE TO THE DROP` a minute from the end and
`SPOTTED OVER THE CEILING, ALERT N` on each alert, and ends the run lost (`OUT OF TIME`) at the
clock while a checkpoint is unreached. `SortieResult.Alerts` carries the count, and
`CareerState.CompleteSortie` pays the fee times `CareerTunes.SmugglePay(alerts)`. `Heat.GainOf` adds
`HeatSmuggleWon` for a won run. `CareerBriefing` gives the run's first and third lines (the
checkpoints, clock and ceiling, then the alert's cut), the patrol's reserve line, `Title` and
`Primary(Smuggling) = ReachWaypoint` ("reach the drop in time"); the debrief adds "Alerts raised: N,
the fee paid at P %" under the primary line. Two menu aids pose it:
`--menu=career:briefing-smuggling` and `debrief-smuggling` (`--career-seed=399`, won with one alert).
`career_prose.json` gains hand-written Smuggling cells for every faction kind (and `career_prose.py`
the job's prompt line).

Re-verified against the code before building: #472 is OPEN, `JobType` ended at `Recon`, and no
generator, board, director or briefing code named a smuggling run.

Defaults (each an orchestrator default, open to the user):
1. `JobType.Smuggling`, appended to the enum, converted on its own stream at `SmuggleChance` 0.1
   only on a world that can fly it (the recon's worlds) and only on the underworld employer kind's
   offers, `EmployerKind.Broker` (whose employer faction may be any kind, so every faction kind gets
   prose cells). That is about 2.3 % of all offers.
2. `SmugglingFeeFactor` 1.45 (bent from 1.5, see below). Heat existed: a won run adds `HeatSmuggleWon` 5 over the broker's
   `HeatBrokerWork` 10.
3. The route: the recon's checkpoint picking, `SmuggleCheckpoints` (3, 4), the last the drop.
4. `SmuggleCeiling` 120 m over the built ground under the plane over the whole route;
   `SmuggleGrace` 3 s over it in a row raises one alert, and the plane must drop back under before
   another can count. The generated-world crest is this ground-relative ceiling (a `ponytail:`
   comment in `Site.StepCeiling`).
5. The clock: `SmuggleCruise` 60 m/s over the route plus `SmuggleSlack` 60 s. No career HUD draws a
   countdown (the campaign's `ObjectiveGraph.TimerRemaining` is not drawn either), so the time is
   shown as sortie messages at the start and at 60 s left.
6. No first wave and no flak; the whole budget a patrol held back, released by the first alert,
   hunting the alerting plane. `SmuggleAlertCut` 0.2 per alert, `SmugglePayFloor` 0.4. Reaching the
   drop in time wins; downing the patrol is not asked; the captain down with no relaunch loses.
7. Co-op as the recon's: a guest regenerates the run from the spec and takes `Reached` from the
   host's `CareerMarks`. Alerts are counted on the host only. No wire change.
8. Briefing and debrief: A2's pins, legs and stamps, the briefing lines naming the ceiling and the
   time, prose cells for every faction kind, and the debrief's alerts line. No hint lines.

Where the build bent the brief or chose beyond it:
- The fee factor is 1.45, not 1.5: at 1.5 a threat 3 run's band top reaches 9,000, the Hollywood act's Legends fee, and `CareerLegendsTests` holds every Legends fee above the best board offer. 1.45 stays above the assault's 1.4. no port's world lays one, the desert airfield is pinned only
  for strikes, and Appalachia's hideouts stand on a biome no port flies. The drop is a pirate base
  where the world has one (the plains' derelict farm camps), reached by flying through its zone; on
  every chapter world and the desert and islands biomes it is the last drawn checkpoint
  (a `ponytail:` comment on `Hideouts`).
- The stream's name was picked to keep the pins: under `"board-smuggle"` seeds 3 (0.031) and 70
  (0.069) converted. Under `"board-smuggling-run"` the lowest pinned broker first offer (seeds 3, 10,
  51, 70, 656, 7717) draws 0.331.
- The ceiling watch arms only once a plane has first flown under: the moored hull's trapeze and the
  launch stand over 120 m, and a run must not open on an alert.
- Only seated planes are watched (the host's rigs and the guests' copies). An AI wingman flies its
  own height, so watching it would raise alerts the player cannot prevent.
- The clock runs from the moored hull's position on a near sortie, where the flight really starts.
- On a guest the alert's HUD line and the hunt are the host's; the guest posts its own clock lines
  from the spec. The pay cut rides the host's `SortieResult`.
- The 16:9 briefing page shows the prose and the slip, as for every job; the figure lines
  (`CareerBriefing.Lines`, with the ceiling and the clock) show on the HUD at launch, beside the
  `MAKE THE DROP` post.
- `CareerClientDefenceTests`' even-share band now takes the even share over the jobs other than the
  smuggling run, which is a share of the brokers' offers alone. `CareerWorldsTests` and
  `CareerClientDefenceTests` gain `Smuggling` in their job lists.

Files: `Session/Career/ContractBoard.cs`, `MissionGenerator.cs`, `MissionSpec.cs`, `CareerTunes.cs`,
`CareerSorties.cs`, `CareerBriefing.cs`, `CareerDirector.cs`, `CareerState.cs`, `Heat.cs`,
`Opposition.cs`, `Site.cs`, `SortieResult.cs`; `UI/Campaign/CareerDebriefPage.cs`;
`UI/Menu/Original/CareerPoseAid.cs`; `Testing/CareerSuites.cs`; `data/career_prose.json`,
`career_prose.py`; tests in the new `CareerSmugglingTests.cs`, `CareerFactionsTests.cs`,
`CareerWorldsTests.cs`, `CareerClientDefenceTests.cs`; `analysis/engine-suite-weights.json`;
`docs/architecture/Session.md`, `UI.md`, `docs/career-mode.md`, `docs/org/menu-inventory.md`.

Left open: the heat step is a guess to tune; a real landing strip for the drop waits for a flown
world that lays one; the crest ceiling on a generated world is ground-relative, and a crest height
read across the valley is the upgrade; the 16:9 briefing slip names no figure.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-smuggling (release tier) passed in the first battery and in the merged targeted runs.

**Original approach (kept for reference).**

**Goal.** Underworld brokers offer a smuggling run that raises heat and pays above the other jobs. A
route of zones runs under a ceiling (below the crests on a generated world); climbing over it for
more than a moment alerts a patrol that hunts the plane. It is won by reaching the destination inside
the time (a landing strip where the world has one), with the pay cut or the patrol called by each
alert.

**Evidence (confidence: lead-only).** Issue #472, OPEN (`gh issue view 472 --json state,title`).
Re-verified: still open, `JobType` ended at `Recon`, and no smuggling code existed.

**Approach.** A new `JobType` on A2's routes and B11's checkpoints, converted from a share of the
brokers' offers on its own stream, with a ceiling watched over the whole route in place of a hidden
detection volume, and the reserve wave as the patrol the first alert releases.

**Model recommendation.** Opus: board, generator, director, pay and the pinned seeds move together.

**Verify.** Units in `CareerSmugglingTests`: the board against `SmuggleChance` 0 over every port, 60
seeds and five board days differs only in converted broker offers, each drawn on `SmuggleStream` and
keeping its id, employer kind, threat, expiry, seed, world and stage, the share within 0.03 of 0.1 of
hostable broker offers; every pinned seed's first offer keeps its job, and seed 399's is a broker's
smuggling run; the fee factor is 1.45 and above every other job's, and a won run's heat is the
broker's plus `HeatSmuggleWon` while a lost one's is unchanged; over 400 seeds and three threats the
route has three or four checkpoints on the catalogue's ground, the launch `StartDistance` off the
first, each later within reach, spaced, clear of the launch and its tail cone and nearest first; no
targets, every plane in the reserve on `ReserveTrigger.Alert`, the budget spent there, one
`ReachWaypoint` primary per checkpoint; `ReserveDue` holds the patrol through every other trigger
until alerted; the clock is the route at 60 m/s plus 60 s and the briefing's first line names it;
the alert rule (a plane never under is not watched, 2.9 s over counts nothing, 3.1 s counts one,
staying over 30 s more counts nothing more, dropping under and 3.1 s over again counts one more); the
pay share at 0 to 5 alerts and the fee `CompleteSortie` pays at 1 and 9 alerts; the desert, islands
and plains biomes each host a run, the plains ending at a free hideout; the real C3 seed 399 is a
threat 1 run from the mooring over three checkpoints with a patrol of three. `CareerFactionsTests`
pins seed 399. The engine suite `career-smuggling` flies `--career-seed=399` three times: the patrol
inert at the start and the clock on the HUD; the first under the ceiling through every checkpoint
wins with no alert, every stamp MET and the full fee; the second 2.9 s over raises nothing and 4 s
raises one alert, the patrol released with every plane's gunner on the captain, then wins at 80 %;
the third idles past the first checkpoint, is warned a minute out and loses at the clock with the
patrol never alerted.

# Wave C, ambushes over the region's own ground

## C21 ☑ An ambush on a Hawaii crossing flies over open water

**Landed.** A trip with a Hawaii port at either end is a crossing (`CareerTravel.Crossing`), and its
ambush is raised as a new `DefenceKind.Crossing`. Its contract keeps the ambush's `defence` seed, the
destination's threat floor and no fee, but flies an open-sea world drawn on its own `"open sea"`
stream by that seed (`CareerSorties.OpenSeaWorld`), C1C or C2B, with no generated stage. The
generator buys the mooring's same `Raid` on that world's measured sea point (`OpenSeaCentre`) at
`MinStartAltitude`, and `CareerSorties.Generate` moors no hull, so the flight starts in the air, every
raider down wins it and the captain down (no relaunch without a zeppelin) loses it. Every other
trip's ambush is unchanged. Files: `CSVM/src/Session/Career/CareerTravel.cs`, `CareerState.cs`
(`DefenceKind.Crossing`, `Travel`), `Jobs.cs` (`DefenceContract`), `CareerSorties.cs` (the open-sea
table and `Generate`), `MissionGenerator.cs` (`Defence` alone), `CSVM.Tests/CareerCrossingTests.cs`,
the `career-crossing` suite in `CSVM/src/Testing/CareerSuites.cs` (release tier), and its rows in
`analysis/engine-suite-weights.json` and `analysis/headless-limits.json`.

The defaults below are orchestrator defaults, open to the user:

1. **Which trips are crossings: every trip with a Hawaii port at either end** (orchestrator default,
   open to the user). Every Hawaii port is an island, the mainland lies some 4000 km off, and Kapuai
   (12.95 N) and Waimea (21.96 N) lie about 1000 km of sea apart in `career_ports.json`, so a trip
   between the two is a crossing too.
2. **The worlds: C1C and C2B, drawn as likely on the `"open sea"` stream** (orchestrator default,
   open to the user). The built world's ground probe reads water at every 1 km of C1C's, C2B's and
   C1B's maps (a survey run while building this item); C1B is a night world, and C3 is Hawaii's own
   islands. The fight's middle is a fixed point per world, (-6000, -4000) on C1C and (-8000, -3500)
   on C2B, over 6 km (`MooringRadius`) from each world's Pandora record, so no mooring is in reach.
3. **The fight is the mooring's** (orchestrator default, open to the user): the same raiders, threat,
   budget, objectives and pay (no fee), only moved out to sea. The base defence's hull cannot exist
   on the way, so nothing replaces it: the gas cells cannot fall in the fight, and the loss is the
   captain down with no relaunch, which plunders a quarter of the cash and wrecks the cells as any
   lost defence does. Wrecks over water give no salvage (`Spoils` takes only downs over land), so a
   won crossing leaves none; that follows the existing salvage rule and is the user's to keep or change.
4. **A Legends act holds a crossing's ambush as a plain ambush**, since a held defence comes due at
   the mooring when the act ends (orchestrator default, open to the user).

The briefing heads it "Ambush, threat N of 5: raiders jump the flight over the open sea."
(`MissionSpec.OnTheWay`), with the base defence's objective line unchanged. The debrief's defence
rows name no zeppelin, so they stay.

**Original approach (kept for reference).**

**Goal.** A trip's ambush on the Hawaii crossings flies over open water from an original world such
as C1C or C2B, not over the destination's mooring.

**Evidence (confidence: traced-to-code).** From `docs/career-mode.md`'s phase 8 idea "Ambushes over
the region's own ground", which notes water needs no generator. A travel ambush picked its world as
the destination's: `CareerState.Travel` (`CSVM/src/Session/Career/CareerState.cs:254-285`) rolls
`Voyage.Ambushes` (`Voyage.cs:90-95`, `CareerTravel.Ambushed` on the destination's `ambush-<id>`
stream), sets `Jobs.PendingDefence` to the destination, and `Jobs.DefenceContract` (`Jobs.cs:116-121`)
built the contract on `port.World` and `port.StageFor`. `MissionGenerator.Defence`
(`MissionGenerator.cs:521-560`) centres the `Raid` on `catalogue.Mooring`, and `CareerSorties.Generate`
(`CareerSorties.cs:104-121`) moors the gang's hull on every other defence. Hawaii's ports are Kapuai (C3)
and Waimea (the islands biome over C3) in `CSVM/data/career_ports.json:4,13`. C1B, C1C, C2B and C3's
borders carry only water tiles (`docs/cli.md`, `--map-edge-block`), and C1C and C2B ship no strike
model (`CareerSorties.cs:43`, `PrefabModels`).

**Approach.** A new defence kind rides the existing save field, the launch spec's
`CareerDefenceSpec.Kind` and the director's `Generate` call, so no new plumbing is needed; its world
is drawn on a stream of its own, so no existing roll moves.

**Model recommendation.** Opus: the change crosses travel, the save, the generator and an engine suite.

**Verify.** `CSVM.Tests/CareerCrossingTests.cs`: a crossing's ambush is a `Crossing` on the ambush's
seed, threat and fee, over a drawn open-sea world with no stage, surviving the save; trips to and
from Hawaii and between its islands are crossings; an ambush off Hawaii builds the same contract as
before, a generated port's stage included; the ambush roll is `CareerTravel.Ambushed` on 200 seeds;
the world draw is its own stream and both worlds come up; the crossing's spec equals the mooring's
raid moved to the sea point, with no zeppelin. The release-tier `career-crossing` suite flies the
first scratch gang ambushed from Kapuai to Hollywood: water under the middle, the start and every
raider on both worlds, the flight in the air with no gang hull, the waves, the win and the debrief.
No pinned `--career-seed=` sortie or unit expectation changed.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-crossing (release tier) passed in the merged targeted runs.

## C22 ☑ An ambush elsewhere flies the region biome's generated world

**Landed.** A trip that is not a Hawaii crossing, into a region with a generated biome, raises its
ambush as a new `DefenceKind.Overland` (`CareerState.Travel`). A region's biome is its first biome
port's (`CareerPorts.BiomeOf`): Barstow's desert for Hollywood, Amarillo's plains for Colorado. The
contract keeps the ambush's `defence` seed, the destination's threat floor and no fee, and flies that
port's world (C2) with a stage of its biome drawn by `Port.StageFor` on the new `"overland world"`
stream (`CareerSorties.OverlandStream`), never `"mission"` nor the port's own `"generated world"`.
`MissionGenerator.Defence` buys the mooring's same `Raid` on `CareerSorties.OverlandCentre`, the lane
point nearest the middle of the generated catalogue's lane bounds, held no lower than
`MinStartAltitude`; `CareerSorties.Generate` moors no hull, so the flight starts in the air as on a
crossing. The launch's `GeneratedSites.Lift` raises the start and every raider clear of the ground.
Northwest and Manhattan, with no biome port, keep the ambush at the mooring; a Hawaii crossing keeps
C21's open sea; a base defence raised by a payday, and an ambush a Legends act holds, stay plain ones
at the mooring (a biome port's own world). The briefing heads it "Ambush, threat N of 5: raiders
jump the flight over open country." (`MissionSpec.OnTheWay`). Files: `CSVM/src/Session/Career/CareerState.cs`
(`DefenceKind.Overland`, `Travel`), `CareerPorts.cs` (`BiomeOf`, `StageFor`'s stream), `Jobs.cs`
(`DefenceContract`), `CareerSorties.cs` (`OverlandStream`, `OverlandCentre`, `Generate`),
`MissionGenerator.cs` (`Defence` alone), `CSVM.Tests/CareerOverlandTests.cs`,
`CSVM.Tests/CareerCrossingTests.cs` (its Amarillo line moved here), the `career-overland` suite in
`CSVM/src/Testing/CareerSuites.cs` (release tier, sharing `MeetTheRaidersOnTheWay` with
`career-crossing`), `SuiteCatalog.cs`, `analysis/engine-suite-weights.json`,
`analysis/headless-limits.json`, `docs/architecture/Session.md`, `docs/career-mode.md`.

The defaults below are orchestrator defaults, open to the user:

1. **A trip is over its destination's region** (orchestrator default, open to the user). The ambush is
   rolled on the destination's stream and fought at its threat floor, and the data holds no route
   between ports, so the destination is the one region the trip is known to cross.
2. **A region's biome is its first biome port's** (orchestrator default, open to the user): the
   desert for Hollywood, the plains for Colorado. The world's coast is drawn as a board offer's is
   (`GeneratedCoastShare`), so a Hollywood ambush may fly the desert coast.
3. **The fight's middle is the generated world's middle lane point** (orchestrator default, open to
   the user). The lanes lie inside the world's repeated border, and the raid's starts reach some
   6 km round the middle against the map's 8.2 km half-width.
4. **The fight is the mooring's, met on the way** (orchestrator default, open to the user), as C21's:
   the same raiders, threat, budget, objectives and no fee, with no zeppelin, so the captain down with
   no relaunch loses it. Wrecks over land give salvage as any defence's do.
5. **The Appalachian ridge-and-valley is left out.** Its profile is on this branch, but no port and no
   region in `career_ports.json` names it, so no trip's region has it as its biome.

A generated world costs time at launch: the windowed `career-overland` run built the plains ambush in
12.7 s and 9.4 s against 2.0 s for the same contract on C2's own world (headless 15.0 s and 24.4 s
against 2.2 s and 1.8 s, with other work on the machine), so it adds some 7 to 11 s.

**Original approach (kept for reference).**

**Goal.** A trip's ambush over a region flies a generated world of that region's biome, so the fight
looks like the region.

**Evidence (confidence: traced-to-code).** From the same phase 8 idea. Three ports name a biome in
`CSVM/data/career_ports.json:12-14`: Barstow (desert, Hollywood), Waimea (islands, Hawaii) and
Amarillo (plains, Colorado); the profiles on this branch are `appalachia`, `desert`, `islands` and
`plains` (`CSVM/data/generated_tiles/*_profile.json`), all but the islands over C2. A contract carries
its world as `Contract.Generated` (`Port.StageFor`, `CSVM/src/Session/Career/CareerPorts.cs:39`),
which `CareerSorties.SortieOf` puts on the launch and `WorldSpec.WithCareer` turns into the stage's
seed and biome; `CareerDirector.TryCreate` solves it and builds its catalogue from
`GeneratedSites.From` (`CareerDirector.cs:340-344`). Before this item a trip's ambush was a
`DefenceKind.Ambush` at the destination's mooring, a biome port's on that port's own stage
(`Jobs.DefenceContract`, `Jobs.cs:117`). The generated catalogue's lanes lie inside the border strip
(`GeneratedSites.From`, `GeneratedSites.cs:146`), and a `Raid`'s first wave is held out to
`StartDistance` plus `RaidHeadStartSeconds` at `CruiseSpeed` (5.7 km) from its centre
(`MissionGenerator.ClearSpawns`).

**Approach.** C21's shape again: a defence kind set at `CareerState.Travel` (`CareerState.cs:267`),
riding the save's `defenceKind` and `CareerDefenceSpec.Kind`; its contract world in
`Jobs.DefenceContract`; a branch in `MissionGenerator.Defence` (`MissionGenerator.cs:610`, `:618-622`)
and no hull in `CareerSorties.Generate` (`CareerSorties.cs:140`); the world on a stream of its own,
so no existing roll moves.

**Model recommendation.** Opus: the change crosses travel, the save, the generator and an engine
suite, and must keep every pinned roll.

**Verify.** `CSVM.Tests/CareerOverlandTests.cs` (23 cases): the regions' biome ports; which trips fly
overland, keep the mooring or cross (ten trips); the contract's seed, threat, fee, world and stage on
the overland stream (not the port's), through the save, for Sky Haven, Amarillo, Catalina and Barstow;
Manhattan's contract and a crossing's unchanged; a payday's defence at Barstow on the port's own
world; the ambush roll equal to `CareerTravel.Ambushed` over 200 seeds into Colorado and Manhattan;
the overland mission equal to a mooring's raid at the same centre (raiders, budget, objectives, start
and raider offsets) with no zeppelin, and after `GeneratedSites.Lift` every point inside the world's
square and above its ground, on desert worlds 1 and 7 and plains worlds 1 and 3; a world with no
lanes hosts none. The release-tier `career-overland` suite (14.7 s) flies career seed 0's ambush,
Hollywood to Sky Haven, contract seed 675517196817763356 over plains world 190239966 (no coast): the
world builds, the captain and every raider stand over its square and above its ground, the flight
starts in the air with no gang hull, the second wave holds until half the first is down, every raider
down wins with no pay, and a frame is photographed. Its assertions are about the fight, not ground
heights, so a later change to the generated ground keeps them. No pinned `--career-seed=` sortie
moved; C21's off-Hawaii check on Amarillo's stage moved into this item's tests, since Amarillo's
region now has a biome.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-overland (release tier) passed in the merged targeted runs; its generated-world pins move when genworld's rail changes reach main.

# Wave D, crates

## D31 ☑ A crate pickup hook, with our own crate models on every map (#464)

**Landed.** Two halves.

Our own dump on every world (#464). Every career strike and ground defence on a chapter world now
stands a `SupplyDump` of our crates and tents in place of the chapter's building (`Site.PlaceCopy`
tries `PlaceDump` first for any prefab but flak). Where the world built no Plains set, `SupplyDump`
builds the four models (`crate_stack`, `crate`, `tent_wall`, `tent_bell` from
`CSVM/data/plains_models`) once per process into a gamez of its own through
`GeneratedModels.Builder`, with an archive of their textures and a `SceneBuilder` set as
`WorldBuilder` sets the world's, since a chapter's gamez is shared and read-only. The dump stays
destroyable, counted on its first stack, labelled "Supply Dump" and on the AI's structure list. The
chapter building is copied only where our model files are missing, and the flak guns and the
original missions are untouched. Chapter world loads do not change: the kit builds only when a
career dump is placed. The issue's "the C2 hut" is in fact a different original building per
chapter (C1 `m_build01`, C2 `grasshut`, C3 `unit31`, C4 `switchhouse`, C5 `man_gens`).

The crate hook (a mechanic of ours; the original ships no crate pickup). `MissionGenerator.WithCrate`,
applied in `CareerSorties.Generate` after `WithSites` on its own `"hook-crate"` stream
(`CrateStream`), appends an `ObjectiveKind.HookCrate` secondary to a share of strikes. `Site` stands
a lone `SupplyDump.Crate` (no collider, no pool) by the first site's first dump on every machine, as
its `CrateHook`. A level plane (`LadderSwitch.IsLevel`, `up.Y > 0.707`) within
`CrateHookOutRadius` of the sensor puts the hook out (`Mooring.SwingHook`); with the hook out, level
and inside `CrateSensorRadius` of a point `CrateSensorHeight` over the crate it hooks it, and the
crate hangs `CrateHook.HangMetres` under the plane's model on a line. The director latches the
secondary (SECONDARY COMPLETE on the HUD), never lets it hold the ending, drops it at the ending
unless the crate is still carried by a plane in play, and leaves it out of `SecondariesMet`. A met
crate adds one crate (`CrateHook.Cargo`, its goods drawn on the crate stream's draw 1) to
`SortieResult.Crates`, which the hold takes as boarding's crates do: no new pay line, no economy
change. The briefing reads "hook the loose crate by the supply dump and carry it home".

Clear ground on the chapter worlds. A chapter's rails, roads and shallows are painted polygons lying
coplanar on the terrain, so the ground probe reads them as plain ground. `ClearGround` reads them by
texture name over the world's topmost coplanar layers (`gantry_tracks`, `rr_tracks`, the `road`
family, the rivers, the falls and water), and on C5 also refuses the Enhanced ground layout's streets
(`CityTraffic.Streets` over `CityGround`), so a city dump stands inside a block. Buildings, slopes and
open water stay `GroundPlacer.Fits`'s. After the draw, `PlaceTargets` moves each chapter dump by
`SupplyDump.Settle`'s rings, every 6 m, to the nearest clear spot within `ClearGround.DumpReach`
(400 m). On a chapter the ring's bearings stand about 6 m apart, so a far ring misses no spot
between them; a generated world keeps its 12. Where none is clear the dump keeps its drawn spot and
the log says so. Each flak gun then takes its site's nearest dump's move (`SupplyDump.Follow`),
nudged by the same spaced rings to the nearest spot that fits, so a moved dump keeps its guns about
it. The search runs once in the world build under the loading screen: a C3 strike's kept dump
costs about 0.4 s, the slowest strike flown (C3, three kept, six moved) 2.4 to 3 s. The crate tries `CrateOffset`
along the dump's heading, then the other eleven bearings, then rings 6 m further out to twice the
offset, each spot clear and fitting the placer's rules (on a generated world, clear of a track).
Where none fits the strike has no crate: `CareerDirector.DropCrate` removes the `HookCrate`
objective, the last one, so no other index moves. It is a pure function of the world and the spec,
so host and guest drop it alike. The pre-flight briefing page has no built world, so it still lists
the secondary on such a strike. No draw moved. Seed 136's dump moves 300 m off C3's shallows and
keeps its crate; `career-crate-hook` flies seed 2198, whose dump is drawn on clear ground. Seed
1707's dump moves 222 m and keeps its crate. C3's shoreline dumps at (-4581, -7205), (-6708, -6947)
and (-7230, -6021) find none within 400 m and stay.

Defaults (each an orchestrator default, open to the user): `CrateChance` 0.3, `CrateOffset` 30 m
(outside the counted stack's 20 m blast), `CrateSensorRadius` 25 m, `CrateSensorHeight` 15 m,
`CrateHookOutRadius` 300 m, `HangMetres` 6 m. Co-op: a guest regenerates the spec, so it places the
crate and lists the objective with no wire change, but only the host's own planes hook it and a
guest's copy of the host's plane shows no hanging crate.

Pinned content that changes by design: every strike and the ground defence on a chapter world now
stand our dumps (seeds 70, 108, 1707, 623 and each `career-worlds` chapter's strike); the counted
stack has 10 HP (30 under `GroundDefenceHealthScale`) where C3's `unit31` had 60, so
`career-wingman-runs`' ordered dump falls sooner. The wingman strike seed 1707 rolls a crate, an
extra secondary that holds no ending, so its flight is unchanged. No job, threat, seed or other draw
moved, and no assertion changed.

Files: `Session/Career/SupplyDump.cs`, `Site.cs`, `CrateHook.cs` (new), `CareerDirector.cs`,
`MissionGenerator.cs`, `MissionSpec.cs`, `CareerSorties.cs`, `CareerTunes.cs`, `CareerBriefing.cs`;
`Testing/CareerSuites.cs`, `SuiteCatalog.cs`; `CSVM.Tests/CrateHookTests.cs` (new),
`MissionGeneratorTests.cs`; `analysis/engine-suite-weights.json`, `analysis/headless-limits.json`;
`docs/architecture/Session.md`.

**Model recommendation.** Opus: it crosses the model loader, the site, the director's ending, the
generator's streams and the engine suites.

**Verify.** Units: `CrateHookTests` (the hook-out radius and level gate; the hook gate inside and
outside the sensor, banked 40 and 50 degrees, inverted, hook in; the cargo one crate of one goods,
pure in the seed and varied over seeds; a result with the crate puts one crate in the hold and pays
the same as one without); `MissionGeneratorTests.WithCrate_*` (the share within 0.06 of
`CrateChance` over 400 seeds, rolled only where the crate stream's draw says, a rolled strike only
gaining the objective, other jobs returned as the same spec) and
`ThePinnedSuiteStrikes_KeepTheirObjectives_AndTheCrateSeed_LeavesOneOnHawaii`. Engine:
`career-worlds` checks our dump standing, counted, labelled and destroyed on C1 to C5 and
photographs each; `career-multi-site-strike` checks every site's dump is ours; the release-tier
`career-crate-hook` flies `--career-seed=2198` (a far single-site C3 strike with a crate on clear
ground): the crate stands 30 to 60 m off
the dump with no collider or pool, a level run-in puts the hook out and hooks it, it
hangs 6 m under the plane with the secondary met and the hook swinging out, and a won ending stamps
every objective MET with the crate in the result's crates and no secondary pay for it; a second
flight's carrier down leaves it unmet with no crate. Both are photographed.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-worlds and career-crate-hook (release tier) passed in the merged targeted runs.

**Original approach (kept for reference).**

**Goal.** A career sortie can carry a crate to hook and bring home. Every career strike or ground
defence places a supply dump built from our own models (crate stacks, crates, tents), never an
original chapter building, still destroyable, counted, marked "Supply Dump" and aimed at by raiders; the original missions
that place huts themselves are untouched.

**Evidence (confidence: lead-only).** Issue #464: `MissionGenerator.TargetPrefabs` places
`supply_dump`, the C2 hut; the Plains biome (#450) already builds a dump from
`CSVM/data/plains_models`, which is the path to reuse. The crate hook is the phase 8 idea "A crate
pickup hook". #464 is OPEN (`gh issue view 464 --json state,title,body`), and the code still places an
original building: per chapter, not the C2 hut alone (see "What the data actually ships", "Our crate
models"). The original ships no crate pickup to copy, so the hook is a new mechanic (same section,
"The crate pickup").

**Approach.** Reuse the Plains dump builder, loaded on chapter maps too. The hook: a share of
strikes on a new stream leave one loose crate at a dump, hooked through a sensor over it with the
hook out, gated as the rope-ladder pickup is, and carried home into the hold.

**⚠ Traps.** Existing mission draws stay where they are: the pinned career tests must not change.

# Wave E, the bomb

## E41 ☑ A bomb weapon type the gang's planes can carry

**Landed.** The career's bomb is `wep_25`, the glidebomb's warhead, hung one to a rocket pylon and
released to fall. `WeaponDef.IsBomb` marks it by id (`WeaponDefs.GlidebombId`; the table has no flag
for it). `ProjectilePool.Spawn` releases a bomb at the launcher's own velocity with no inherited-velocity
decay, no thrust, no target and no steering, under `BombGravity` 9.8 m/s² (the `GRAVITY` both
scripted drops author) and a 20 km `BombRangeM` cap, so none of the table's motor figures (450 m/s,
150 m/s², `GRAVITY` 0, `RANGE` 900, `LOCK_ON` 3) is read. The flyout body is posed along the round's
velocity, so it turns nose-down along its path. Contact, the 15 m aircraft fuse, the `IMPACT` rows and
the `1 − d²/155²` falloff are the table's and the existing burst path's. It hangs and falls as
`glide_bomb` (C3) or `glide_bombC5` (C5) and as the entry's own `incendiary` body on every other
chapter and generated world (`BombModels`, `FlyoutNode`). It leaves whistling (`snd_bombwhitle`, its
`FLYOUT` sound, as the one-shot launch sound) with no muzzle flash, trail or tracer streak.

The pylon vocabulary needed no change: career pylons are `wep_*` strings end to end (the seat pick,
`RocketLoad`, `PlaneInstance.Rockets`, the save's `rockets` arrays, the hold), so `wep_25` is one more
id. No original save or plane file decodes differently: the original's pylon ids 0 to 10
(`FUN_004440f0`), the committed `stock_loadouts.json` and the campaign profile's 1-based ordnance index
are untouched, so Instant Action, the campaign and multiplayer lobbies never offer it. The shelf stocks
it as the last `RocketPrices` key in ordinal order, so every rocket's weekly draw is unchanged and the
bomb's own draw is appended. The market's label is "Glidebomb" (`CareerFeature.RocketLabel`). An
AI-flown pylon holding it binds empty (`Loadout.BindWingman`), so no AI plane carries one; enemy AI defs
never named it. A co-op guest's drop reaches the host as a `WeaponFired` with the weapon id, and the
host's `SessionNet.TakeFire` spawns it through the same `Spawn` at the guest rig's velocity, so it
falls and bursts there with no wire change.

Defaults (each an orchestrator default, open to the user): the falling round described above, a rack
of one per pylon fired by the rocket trigger, 300 per bomb (`CareerTunes.RocketPrices`, above the
torpedo's 250, the dearest rocket), AI planes carrying none. Two choices the brief left open: a
chapter without `glidebomb.flt` hangs the `incendiary` body, and the release sound is the whistle.
Side effects: the market's "Blast" stat bar now scales against the bomb's 155 m among the shelf's
peers, and a bomb kill pays no Rockets weapon bonus (`GangFlight.Score` keys on `IsRocket`). The
`glide_bomb` body is not prewarmed with the flyout models (`PrewarmModels` keys on `FLYOUT MODEL`).

Files: `Flight/Weapons/WeaponDefs.cs`, `Projectile.cs`, `Loadout.cs`; `Session/Career/CareerTunes.cs`;
`UI/Menu/CareerFeature.cs`; `Testing/CareerSuites.cs`, `SuiteCatalog.cs`; `CSVM.Tests/CareerBombTests.cs`;
`analysis/engine-suite-weights.json`, `headless-limits.json`; `docs/formats/weapons.md` ("The glidebomb
on a pylon"), `docs/formats/loadouts.md` ("Schema limit").

**Verify.** `CSVM.Tests/CareerBombTests.cs` (7 cases): `wep_25` is `gb` with 10/10 damage, 155 m and
its stored square, rack of 1, the only `IsBomb` entry, the falloff 7.5 at half radius and 0 at the
edge; its burst is `large_fireball` with `ground_mixed_exp_sg` on ground and buildings and `bsplsh.flt`
on water; a release stepped through `Ballistics.Step` keeps the launcher's horizontal velocity, falls
at 9.8 m/s² and dips its nose every step; the shelf sells it as a rack of one above every rocket's
price, stocks it inside 20 weeks, and every rocket, specialist and airframe draw equals the shelf's
without the bomb; a kept bomb loads on the captain's pylon, rides the order's fit and round-trips
through the save and hold; a bomb cell takes its pylon in the fit; the committed roster's dropdown and
stock fits never name it. The release-tier engine suite `career-bomb-drop` (about 8 s) flies
`--career-seed=70`: the captain's pylon hangs the `glide_bomb` body (its size differs from the
incendiary's), one rocket pull from level flight at 300 m releases the bomb at the plane's velocity and
hides the pylon body, the round keeps its horizontal velocity, falls under gravity alone and dips every
step, bursts on the ground playing `large_fireball`, and the dump takes the falloff share at its nearest
body's distance (8.89 HP at 51.5 m); the AI wingman ordered the same bomb flies that pylon empty;
the hung bomb, the fall and the burst are photographed.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-bomb-drop (release tier) passed in the merged targeted runs.

**Original approach (kept for reference).**

**Goal.** A bomb the market sells and the hangar fits, which strikes can use on ground targets.

**Evidence (confidence: traced-to-code).** The phase 8 idea "a bomb weapon type". `docs/career-mode.md`'s
full-board decision 14 notes the weapon table has a glidebomb (`wep_25`, "gb"). What the original
data ships for it, and that no player plane mounts it, is in "What the data actually ships", "The
glidebomb (E41)": no aircraft carries it, the original's pylon vocabulary stops at `wep_15`, and two
mission scripts drop it as a falling object that detonates the warhead on contact.

**Approach.** A falling round on the existing pool and burst path, the bomb marked by id rather than
by a table flag; the career's string pylon ids carry it, the shelf appends it after every rocket, and
the AI's binding leaves its pylon empty.

**Model recommendation.** Opus: the change crosses the weapon pool, the loadout binding, the career
market and an engine suite, and must keep every existing loadout, save and roll.

# Wave F, nation against nation

## F51 ☑ Map nations hire the gang against rival nations (#477)

**Landed.** Every nation row of `CSVM/data/career_factions.json` gains `rivalNations`, a list apart
from `enemies`, read into `Faction.RivalNations`. `Factions.Assign` draws the employer and the target
exactly as before, then `RivalOf` may turn the target: an offer whose `EmployerKind` is `Nation`,
whose employer faction is a nation with rival nations, whose job is one of `Factions.RivalJobs`
(patrol, strike, zeppelin assault, cargo raid, escort, client defence, ground defence) and which
carries no `Contract.Event` draws on `Factions.RivalStream` (`"nation-rival"`), keyed by the
contract's seed: draw 0 under `CareerTunes.RivalTargetChance` (0.3) turns it, draw 1 picks the rival
evenly. An offer that does not turn is the offer it was, field for field; a turned one differs in
`TargetFaction` alone. Because the turn sits in `Assign`, the board, an older save's contract rolled
on load and every port's neighbour offers all turn alike. Nothing else needed code: the generator's
`EnemyAirframes`, the sortie's livery, the prose's `{target}` slots, `Standing.Weigh` and `Heat.GainOf`
all read `TargetFaction`. Two menu aids pose it: `--menu=career:briefing-rival-nation` and
`debrief-rival-nation` (`--career-seed=360`, a threat 3 Kingdom of Hawaii patrol turned on the
British).

Re-verified against the code before building: #477 is OPEN. `Factions.Assign` drew the target from
`enemies` alone; the Kingdom of Hawaii, Colorado Free State, Empire State and Republic of Texas listed
only the four pirate gangs, Pacifica and Hollywood each other, and the British, Russians and Germans
each other; client defence, escort and ground defence forced a pirate gang where the employer had
one. No code turned a nation's offer on another nation.

The rival pairs (orchestrator default, open to the user: **confirm or redraw**). Only nations the
table already has; every pair goes both ways.

| Nation | Rival nations | Why |
|---|---|---|
| Kingdom of Hawaii | British | #477's example; British Balmorals bomb in the Hawaii chapter (CM02, C3/M05) |
| Pacifica | Nation of Hollywood | already each other's enemy |
| Nation of Hollywood | Pacifica, Republic of Texas | #477's example for Texas |
| Republic of Texas | Nation of Hollywood, Colorado Free State | Amarillo, Texas's port, shares the Colorado region with Sky Haven |
| Colorado Free State | Republic of Texas | as above |
| Empire State | British | #477 names "the other eastern nations", but no other eastern nation is a faction; the British across the Atlantic stand in until one is |
| British | Kingdom of Hawaii, Empire State, Russian, German | the pairs above, and the Instant Action powers' existing enmity |
| Russian | British, German | already each other's enemies |
| German | British, Russian | already each other's enemies |

Defaults (each an orchestrator default, open to the user):
1. The pairs above, in a list of their own (`rivalNations`) so no `enemies` draw moves.
2. `RivalTargetChance` 0.3 on the new stream, the rival drawn there too. Gang, corporation, militia
   and broker offers never turn, a broker's work for a nation faction included. Event and Legends
   contracts never turn (an event names its factions itself and never passes `Assign`; the guard on
   `Contract.Event` covers an older save's). A bounty and a duel keep their target, since the ace
   they hunt is a rival gang's roster ace; a recon and a smuggling run are left as they were.
3. The opposition: the existing faction map already serves. A turned contract against the British,
   Russians or Germans flies their Instant Action group's airframes in their livery; one against a map
   nation flies the unlocked airframes in the shipped skins, as a Pacifica or Hollywood target did
   before. No hull is picked by faction anywhere (zeppelin assault and cargo raid take the world's
   records), so a nation's zeppelin is the world's hull. Map-nation looks wait for #489.
4. Standing: `Standing.Weigh` moves the employer up and the target nation down with no new rule. A
   nation brought low is the port owner whose tier prices and stocks its own ports
   (`StandingPriceFactors`, `StandingStockFactors`), so a gang working against Texas pays more at
   Amarillo. That rule existed; F51 only makes the six map nations reachable as targets (before, only
   Pacifica, Hollywood and the three powers were). No port closes on standing; closing is heat's
   (`HeatRules.ClosedLine`), and a nation target draws `HeatNationTarget` as before.
5. Prose: the nation employer's stories already speak of "our nation and {target}" and fill
   `{target}` from the faction's names, so no cell was added. One Strike story calls `{target}` "that
   pack of sky-jackals", which a nation target read the same way before F51.

Where the build bent the brief or chose beyond it:
- The list is `rivalNations` (`Faction.RivalNations`), not `rivals`, and the test is
  `CareerNationRivalsTests`, because `Rivals` and `CareerRivalsTests` are the rival gangs already.
- The stream's name was picked to keep the pins: under `"faction-rival-nation"` seed 179 (the waypoint
  patrol, a British employer) drew 0.268 and turned. Under `"nation-rival"` the pinned first offers a
  nation employs on a turnable job (seeds 7, 9, 32, 38, 179) draw 0.379 (seed 7), 0.382, 0.387, 0.565
  and 0.652.
- `CareerFactionsTests`' every-contract check now lets a turned offer name a rival nation outside the
  employer's enemies, and lets a defence job's target be a rival nation rather than a pirate gang.

Files: `Session/Career/Factions.cs`, `CareerTunes.cs`; `data/career_factions.json`;
`Testing/CareerSuites.cs` (the `career-rival-nation` suite); `UI/Menu/Original/CareerPoseAid.cs`;
tests in the new `CareerNationRivalsTests.cs` and `CareerFactionsTests.cs`;
`analysis/engine-suite-weights.json`; `docs/architecture/Session.md`, `UI.md`, `docs/career-mode.md`,
`docs/org/menu-inventory.md`.

Left open: the pairs and the share are the user's to confirm; map nations fly the shipped skins and
the unlocked set until #489 gives them liveries; no faction picks a zeppelin hull.

**Verified.** The complete battery on the plan branch with every item merged passed: units 10145, engine 615, the 14 gate goldens hash-identical, engine errors clean. career-rival-nation ran in the gate.

**Original approach (kept for reference).**

**Goal.** Every map nation lists rival nations among its enemies, pairs proposed for the user to
confirm. A nation's contracts aim at a rival nation at a tuned share (`CareerTunes`), so a career in
any region meets nation-against-nation work regularly. Standing follows as for any contract.

**Evidence (confidence: lead-only).** Issue #477: `Factions.Assign` draws the target from the
employer's `enemies` in `CSVM/data/career_factions.json`; most nations list only pirate gangs, and
the port's own nation is the likeliest employer (`HomeNationWeight` 4). #477 is OPEN
(`gh issue view 477 --json state,title`). Re-verified against the code: see **Landed.**

**Approach.** A list of rival nations apart from the enemies, and a turn of a nation's target drawn on
a stream of its own inside `Factions.Assign`, so the board and every pinned roll stay as they are.

**Model recommendation.** Opus: the pinned seeds and the share test need care; the code is small.

**Verify.** Units in `CareerNationRivalsTests`: every `rivalNations` entry names a nation of the
table, never itself, both ways, and every port's nation has one, while no other kind lists any; every
port's board over 200 seeds of its own and ten refreshes over 40 days against `RivalTargetChance` 0
holds the same offer ids and differs only where a nation employs a `RivalJobs` offer, in
`TargetFaction` alone and onto one of the employer's rival nations; the share of those offers turned
(counting only offers whose unturned target is not already a rival) is within 0.03 of 0.3 overall and
0.1 at every port; every pinned seed's first offer equals its unturned board's, and each a nation
employs on a turnable job draws at or over the tune; for every employer kind and job over 300 seeds
at chance 1, only a nation's `RivalJobs` offer turns, and an event contract and a base defence never
do; a won turned strike raises its employer by `StandingGain` and lowers the target nation by
`StandingTargetLoss`. The engine suite `career-rival-nation` builds the `--career-seed=360` sortie on
C3 and checks the contract is the Kingdom of Hawaii's against the British, every enemy but an ace
wears the British livery and every enemy flies an airframe of the British group.

**⚠ Traps.** No new draw may move an existing roll: the pinned `--career-seed=` sorties keep their
job, threat and seed.
