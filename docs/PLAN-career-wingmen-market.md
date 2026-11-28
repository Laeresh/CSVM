# Career mode, phase 2: wingmen and the market

**ACTIVE PLAN** (written 2026-11-25). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers phase 2 of the career mode designed in [`career-mode.md`](career-mode.md#roadmap),
on top of phase 1 (`PLAN-career-loop.md`) on the career branch `ccr-8016035e-a2d0lf`. The gang gets
a crew: wingman pilots with four skills that drive the AI, experience and three traits, and a
mechanic, quartermaster and surgeon, all hired from a weekly pool and paid a wage each. Crashed
pilots roll for injury. The captain gives the flight four orders. The hold gains guns, engines and
bare airframes, bought and sold at the port and fitted in the original hangar in a career mode, with
paint per plane. Enemies downed over land on a won sortie leave a salvage pool. The career is a
remake-only feature: nothing in it is a decode, and every number is a tune.

Out of scope, each in a later phase of the roadmap: the zeppelin, travel, the strategic map, the
relaunch, the broker's 60 % sale and the gunner and navigator (phase 3); negotiation, capture and
the rescue contract, prizes and cargo, the radio operator (phase 4); morale, the Articles, shares,
the Greedy, Loyal and Ace traits (phase 5); Ironman and the pilot-death option (phase 6). This plan
draws no `backlog` issues. Its substance is the design doc and the grilling that settled it in one
session, plus a read-only code survey run in that session; the survey's citations were not re-read
before writing, so confirm each against the code before building on it.

## Milestone goal

- The gang has a roster: pilots with Gunnery, Airmanship, Nerve and Teamwork (0 to 9), experience
  and up to three phase 2 traits, and a mechanic, quartermaster and surgeon. Each draws a wage; the
  flat wage tune is gone.
- A weekly seeded recruit pool at the port; hiring and firing on a crew page, where experience is
  spent on skills.
- Each wingman flies with its pilot's skills, fed into the original AI stats; the captain picks
  who flies which plane on the flight check.
- A crashed pilot rolls unhurt, wounded, badly hurt or killed, with bailing out decided in flight.
  The captain never dies; while hurt, the calendar skips to their recovery.
- The captain gives Attack my target, Cover me, Engage at will and Use rockets; wingmen obey after
  a delay set by Teamwork.
- Guns, engines and bare airframes are stock: bought and sold at the port, fitted in the hangar's
  career mode, salvaged from wrecks.
- A version 1 career loads and plays on.

**Phase 2 builds only on systems phase 2 has.** A trait, role or rule that needs the zeppelin,
travel, negotiation, rivals or morale stays out, even where a stub would be easy, so each phase is
judged at the controls on its own.

## Decisions (2026-11-25)

From the phase 2 grilling. The table is the authority when the prose contradicts it.

| # | Question | Decision |
|---|---|---|
| 1 | Do the flight orders belong in phase 2 | **Yes, all four**, since Teamwork and Hothead mean nothing without them |
| 2 | Pilot growth | **Experience, and the traits Gunslinger, Careful and Hothead**; Greedy, Loyal and Ace of another gang wait for phase 5 |
| 3 | Ground crew roles | **Mechanic, Quartermaster, Surgeon**; gunner and navigator in phase 3, radio operator in phase 4 |
| 4 | Pilot skills to the AI | **Four skills rated 0 to 9**, each feeding original stats by a fixed table: Gunnery to DeadEye and QuickDraw; Airmanship to NaturalTouch, SteadyHand, DareDevil; Nerve to SixthSense, StunRecovery, Constitution; Teamwork to the order following (no original stat); Talker stays flavour |
| 5 | Nerve's "runs home damaged" | **Original stats only**; a damaged wingman fights on, withdrawal comes with the relaunch in phase 3 |
| 6 | What decides "bailed" | **The voice dispatcher's Constitution roll** becomes the bail-out fact, carried on the down event into the result, so the cry matches the injury roll; capture waits for phase 4 |
| 7 | The captain's injury | **Rolls, never dies**: killed becomes badly hurt; while out, the calendar skips to recovery with wages, debt payments and interest charged |
| 8 | Hiring | **A weekly pool rolled from the seed**: pilots and the three roles, a fixed asking wage by skill and role (pilots $150 to $900, crew $100 to $400 a week), no signing fee, free firing; the wage bill is the sum of wages |
| 9 | Who spends experience | **The player, on the crew page**, one point at a time, each point dearer the higher the skill (the curve is a tune) |
| 10 | Ground crew growth | **None**: ground crew keep the skill they were hired at |
| 11 | Which parts are hold stock | **Guns (by calibre, a twin counts as two) and engines**; armour presses and hardpoints are bought at the catalogue price when fitted |
| 12 | Where fitting happens | **`OriginalHangarScreen` in a career mode**: the airframe tab locked, engine and gun choices limited to the hold, a part taken off returns to it, armour and hardpoints charge the ledger |
| 13 | Paint | **Per plane**, with an "apply to the gang" action on the Paint tab that copies the scheme onto every gang plane |
| 14 | A new plane's paint | **Bought planes arrive in stock paint, salvaged ones in the enemy faction's paint** |
| 15 | What the market sells | **Bare airframes**, rolled weekly by the catalogue's availability at the catalogue airframe price, beside guns and engines |
| 16 | Selling | **Planes, guns, engines, specialist rounds and rockets sell at 40 %** of the catalogue price, a damaged part at half that; the 60 % broker waits for phase 3 |
| 17 | Which downs leave a wreck | **Enemies the gang downs over land, when the primary objective was met**; downs over water are lost |
| 18 | What a wreck yields | **Its guns, engine and unfired rockets**, each with a chance to be ruined, plus a whole airframe if the enemy bailed (the decision 6 roll); no armour, no cargo |
| 19 | How many picks | **Set by the contract's skulls** (a tune); a pick goes into the hold or sells at once at 40 %, on a salvage page after the debrief |
| 20 | A picked airframe | **Bare, in the enemy's paint, zones whole**; its engine and guns are separate picks |
| 21 | Order controls | **Four bindable actions**; on a pad, held Y plus a d-pad direction (Y is respawn, used only when crashed), on the keyboard four free keys; each order shows as a HUD message |
| 22 | How Teamwork weights an order | **Always obeyed, after a delay** shrinking with Teamwork; Teamwork also sets how tight a Cover me escort holds; a Hothead ignores Cover me |
| 23 | The frame-budget proof | **No perf item**: a headless suite flies the seeded worst case once; the user's multiplayer sessions with 15 bots and zeppelins are the budget evidence; the roadmap's frame-budget line is struck |
| 24 | Version 1 saves | **Migrated**: the starting crew from the seed, an empty parts hold, each plane's paint kept; a unit test pins the upgrade |
| 25 | A gang without a role | **Phase 1's tunes apply** (repair cost and days, catalogue prices, a base recovery time); a hired member improves on them by skill; the starting gang has a mechanic |
| 26 | The mechanic's work | **An hour queue beside the yard**: each fix costs work hours, the mechanic has hours per day by skill and works the player's queue, a plane is fit once its last fix is done (several small fixes in one day), in-house repair costs less; the port yard keeps phase 1's whole-day repairs. Later the mechanic also works while travelling, away from port yards |
| 27 | Seating on the flight check | **The captain flies seat 1; each wingman seat picks a pilot and a plane**, defaulting to the fittest pilots in the last pairing; injured pilots cannot be seated; a seat with no pilot stays empty |
| 28 | The lasting penalty | **A chance to lose one skill point** when badly hurt; wages run while out; negative perks are a later idea |

## ⚠ Read this before implementing anything

Nothing has been disproven yet; the table below is the confidence roll-up only.

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | B11, B12 (the seams only) | The survey located where the skills and the bail-out roll live; confirm the trace, then build. The mapping table and every magnitude are TUNE. |
| **Direction sound, magnitude a judgement call** | none | |
| **Leads only, no mechanism yet** | A1 to A5, B13 to D32 | Each rests on the grilling. Read the modules named in each Approach before building; an item may end in a redesign of its seam. All economy numbers are TUNE. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

From this session's code survey (paths under `CSVM/src/`, not re-read before writing):

- **The AI's skill vector.** `AiSkillVector` (`Mech3/AiSkills.cs:10-29`) holds the original roster's
  nine 0 to 9 stats: DareDevil, NaturalTouch, SixthSense, DeadEye, QuickDraw, SteadyHand,
  StunRecovery, Talker, Constitution. `player.json`'s `ai_skill_parameters` gives each a
  `[value@0, value@9]` pair interpolated by `AiSkills.Load`/`At` (`AiSkills.cs:166-183, 416-422`),
  for example dead_eye_angle 4.0° to 1.45°, quick_draw_angle 50° to 89°, quick_draw_chance 0.05 to
  0.44; natural_touch is compared raw against a manoeuvre's 1 to 9 difficulty.
- **Where the stats land.** `AiFlightAssembler.PreparePilot` (`Session/Roster/AiFlightAssembler.cs:480-570`):
  `AiGunner.DeadEyeAngleDeg`/`QuickDrawAngleDeg`, `AiRocketeer.QuickDrawChance`, and on the
  `AiModeMachine` SteadyHandExponent, SixthSenseChance/Factor, StunRecoveryIntervalS, NaturalTouch,
  DaredevilChance (jets only, :552). Talker and Constitution feed only `AiVoiceDispatcher`
  (`:166-167, 213, 284`); Constitution picks the "-Bail"/"-NoBail" cry. Precedence
  (`AiFlightAssembler.cs:487-499`): the roster slot, then the airframe's `PlaneStats.AiPilotSkills`,
  then the flat `AttackRating`. `Difficulty.SkillRatingForSpawn` (`Flight/Hangar/Difficulty.cs:54-61`)
  exempts the player's team.
- **Career wingmen today.** `CareerDirector.BuildWingmen` (`Session/Career/CareerDirector.cs:449-489`)
  spawns each seat's gang plane at the Instant Action slot offsets with `AttackRating: 5` and no
  roster vector, flying formation through `AiEscort` (`Flight/Ai/AiEscort.cs:63`, the decoded
  `FUN_0041e760` escort law, tested in `Testing/WingmanSuites.cs:170-395`). Seats: `SortieOrder.MaxSeats`
  (`SortieOrder.cs:62`), `MissionGenerator.MaxWingmen = 3`.
- **Phase 1 state.** `CareerState` (`Session/Career/CareerState.cs:15-235`) has no crew type; wages
  are the flat `CareerTunes.WeeklyWages = 900` (`CareerTunes.cs:34`). `Hold` holds rounds and rockets
  only (`Hold.cs:39-76`); `PortShelf` sells specialist rounds and rockets (`PortShelf.cs:37-101`).
  `CareerStore` writes version 1 (`CareerStore.cs:22`).
- **The catalogue.** `HangarEconomy.cs`: airframes with cost and **Availability** (`:106-119`), wing
  and turret gun prices (`:122-129`), engines (`:132-163`), hardpoint 410, armour 20 per press,
  `Price(def)` (`:187, 293-325`). Rocket prices are career tunes, not original data
  (`CareerTunes.cs:94-109`).
- **The hangar.** `UI/Menu/Original/OriginalHangarScreen.cs`, tabs Airframe, Engine, Armor, Guns,
  HardPoints, Paint (`:227-232`), pattern and decal drops (`:115-118`). `CustomPlaneDef`
  (`Flight/Hangar/CustomPlaneDef.cs:30-283`) carries the paint pattern, colours, shades and decals.
- **What a sortie reports.** `PlaneReport` (`SortieResult.cs:7-24`) per gang plane; enemy downs are
  kept only as `_down` with a killer id (`CareerDirector.cs:519-526`) beside `_enemies`
  (`EnemyFlight`, `MissionSpec.cs:45`); no position, crash kind or enemy fit.
- **Bailing out** is visual only: the player rig's destroy def stages the chute
  (`EffectCatalogue.cs:154-159, 272-278`), AI rigs stage none (`:498-500`), and
  `FlightController.Downed(int, int? killer)` carries no bailed flag.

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

### Wave A, the crew (engine-free)

1. ☑ `CrewMember`, the roster in `CareerState`, save version 2 and the version 1 migration
2. ☑ The weekly recruit pool, hiring, firing and the wage bill
3. ☑ Experience and skill spending
4. ☑ Injury, recovery, the captain's calendar skip and the surgeon
5. ☑ The mechanic's hour queue, the yard, Careful and the quartermaster's prices

### Wave B, the flight

11. ☑ Pilot skills into the AI, and Gunslinger
12. ☑ The bail-out fact and a record per enemy down
13. ☑ The four flight orders
14. ☑ Seating pilots on the flight check
15. ☑ The worst-case smoke suite

### Wave C, the market

21. ☑ Guns, engines and airframes in the hold and on the shelf, and selling
22. ☑ The hangar's career mode and the paint actions
23. ☑ The salvage pool, the picks and the salvage page

### Wave D, the crew page and the controls

31. ☑ The crew page: hire, fire, spend experience
32. ◐ The at-the-controls batch

## Dependency and parallelism notes

A1 blocks everything (every item reads the roster or the save). A2, A3 and A4 follow A1 and can run
in parallel only with stated file ownership, since each adds to `CareerState` and `CareerTunes`. A5
needs A1. B11 and B14 need A1; B12 needs nothing from wave A but A4's wingman injury reads its bail
fact, so B12 lands before A4's flight half is wired. B13 needs B11 (Teamwork) and A1 (Hothead). B15
needs B11, B13 and B14. C21 needs A1 (the hold's save); C22 needs C21; C23 needs B12 and C21. D31
needs A2 and A3; D32 comes last. File contention: <TODO: name the shared files (`CareerState.cs`,
`CareerTunes.cs`, `CareerStore.cs`, `CareerDirector.cs`, `OriginalCareerScreen.cs`) and which items
own each, once the Approaches are written>.

---

# Wave A, the crew

## A1 ☑ `CrewMember`, the roster in `CareerState`, save version 2 and the version 1 migration

**Landed.** `Session/Career/CrewMember.cs` holds the crew model: `CrewRole` (Captain, Pilot,
Mechanic, Quartermaster, Surgeon), `PilotSkill` (Gunnery, Airmanship, Nerve, Teamwork, read and
set through the member's indexer, clamped 0 to 9), `PilotTraits` flags (Gunslinger, Careful,
Hothead) and `InjuryState` (None, Wounded, BadlyHurt, with `InjuryDaysLeft`). A member has an id
(given by `CareerState.Enlist`, never reused), a name, a role, a weekly `Wage` fixed when they join,
the ground crew's one `Skill`, and the pilot's `Experience`, `Traits`, `Sorties` and `Kills`.
`CrewMember.Roll(role, dice, skillBand, tunes)` makes an unenlisted member with a name from a fixed
list of sixteen given names and sixteen surnames, each skill the role has within the band, and the
tunes' wage; it rolls no traits. `CareerState` holds `Crew` (captain first), `Captain`,
`NextCrewId`, `WageBill` (the sum of wages, not yet charged), `Enlist` and `Dismiss` (refuses the
captain). `CareerState.New` rolls the starting crew from the seed on the `start-crew` stream: the
captain, one pilot per plane past the captain's, and `CareerTunes.StartingGroundCrew` (a mechanic).
`CareerStore` writes version 2 with a `crew` object (`nextId`, `members`); a version 1 file loads
with that same starting crew rolled from its seed and plane count, everything else as saved.

**Verified.** The item's unit tests (`CareerCrewTests`, `CareerFeatureTests`, `CareerTests`,
`SortieResultTests`, `AircraftLifecycleTests`, `AiVoiceDispatcherTests` as they apply) and the
complete battery on the career branch with A1, A2, A3 and B12 merged: 8834 units, 657 engine
suites (`career-sortie` and the voice and wingman suites among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `PilotWages` (150, 900) and `GroundCrewWages` (100, 400), linear in skill through
  `CareerTunes.WageFor`; a pilot's wage takes the mean of the four skills. `StartingSkill` (3, 4)
  for every skill of the starting pilots and the mechanic. `StartingGroundCrew` is one mechanic.
- The captain draws no wage. The starting crew's `WageBill` is therefore one pilot ($400 to
  $483) plus a mechanic ($200 to $233), $600 to $716 against the flat $900 the payday still
  charges. A2 swapping the payday line makes the first weeks cheaper unless it retunes.
- The ground crew band is one for all three roles; decision 8 says "by skill and role", so a role
  multiplier is a later tune if wanted.
- A wage is fixed at joining (decision 8's "fixed asking wage"); raising a skill with experience
  does not raise it.
- The starting pilot rolls no traits; the trait roll is A2's, which can set `Traits` on a rolled
  member before enlisting it.
- A version 1 save gets one pilot per saved plane past the first, the same rule as a new career.
  Phase 1 cannot buy planes, so that is the starting gang.
- Names can repeat within a crew (256 combinations); nothing keys on a name.
- No pilot is tied to a plane yet; seating is B14's.
- Parts hold (C21) and the mechanic queue (A5) are not written; the reader tolerates any extra
  top-level field, so each joins version 2 as an optional field that reads empty when absent.

**Original approach (kept for reference).**

**Goal.** A career holds a crew: the captain, wingman pilots (four skills 0 to 9, experience,
traits, injury) and ground crew (role, skill), each with a wage. Version 2 saves round-trip it, and
a version 1 career loads with the starting crew added.

**Evidence (confidence: lead-only).** Decisions 2 to 4, 10, 24, 25. `CareerState` has no crew type
(`CareerState.cs:15-235`); `CareerStore` writes version 1 (`CareerStore.cs:22`). Starting force in
the design's tunes: two pilots of skill 3 to 4 (the captain and one wingman) and a mechanic.

**Approach.** <TODO: the type's fields and where it lives in `Session.Career`; how the starting
crew is rolled from the seed; the migration in `CareerStore`.>

**Model recommendation.** <TODO>

**Verify.** A unit test loads a version 1 save and finds the starting crew, an empty parts hold and
each plane's paint kept. <TODO: the round-trip test and the rest.>

**⚠ Traps.** No suite may write `user://Careers`; stores in tests use a temp root. <TODO>

## A2 ☑ The weekly recruit pool, hiring, firing and the wage bill

**Landed.** `Session/Career/RecruitPool.cs` is the port's weekly pool, `CareerState.Recruits`. Each
payday restocks it beside the shelf, pure in the seed and the week: `RecruitPoolSize` candidates,
each a pilot with chance `RecruitPilotShare` or else a mechanic, quartermaster or surgeon at even
odds, rolled by `CrewMember.Roll` with every skill in `RecruitSkill`, at the `WageFor` asking wage.
A pilot gets each of Gunslinger, Careful and Hothead with chance `RecruitTraitChance`, at most
`RecruitMaxTraits`. `Recruits.Candidates` lists those not yet hired. `CareerState.Hire(candidate)`
takes one out of the pool and enlists it at once, for nothing, with no cap on crew size;
`CareerState.Dismiss(id)` fires anyone but the captain for nothing. The payday charges `WageBill`;
`CareerTunes.WeeklyWages` is gone. The save writes `recruits.hired`, the slots hired this week, as
an optional field: the pool rerolls from the seed and the saved day's week on load, so a hired
candidate stays out of it, and a file without the field offers the whole pool. `CareerFeature.Hire`
and `CareerFeature.Fire` save, as the buy actions do.

The economy simulation (`CareerSimulationTests`, mean of 20 seeds, net worth = cash minus debt)
moves by the starting crew's wages, $600 to $716 a week against the flat $900:

| Week | 1 | 2 | 4 | 8 | 12 | 24 | 52 | 99 |
|---|---|---|---|---|---|---|---|---|
| Before (flat $900) | -14,024 | -10,536 | -6,613 | 3,639 | 15,408 | 44,487 | 118,031 | 249,729 |
| After (`WageBill`) | -13,780 | -10,021 | -5,574 | 5,610 | 18,370 | 50,403 | 130,769 | 273,998 |

Flown, won and wrecks are unchanged, and net worth turns positive between weeks 4 and 8 in both. The
simulated gang never hires, so this is the starting crew's bill alone. Nothing was retuned.

**Verified.** The item's unit tests (`CareerCrewTests`, `CareerFeatureTests`, `CareerTests`,
`SortieResultTests`, `AircraftLifecycleTests`, `AiVoiceDispatcherTests` as they apply) and the
complete battery on the career branch with A1, A2, A3 and B12 merged: 8834 units, 657 engine
suites (`career-sortie` and the voice and wingman suites among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `RecruitPoolSize` 4, `RecruitPilotShare` 0.5, `RecruitSkill` (1, 7), `RecruitTraitChance`
  0.2 per trait, `RecruitMaxTraits` 2. A recruited pilot's four skills each roll in the band, so
  the mean (and the wage) gathers near the middle; an all-7 ace is rare.
- A hire pays a one-off fee at once, `HireFeeWeeks` (2, provisional) of the asking wage, refused
  when cash cannot cover it; the user's call overrides decision 8's no signing fee. The wage falls
  due at the payday, where an uncovered wage becomes arrears like any bill.
- A hire pays a full week at the next payday however late in the week it joins, and a member fired
  the day before a payday costs nothing that week. No proration.
- Traits roll independently, so a pilot can be both Careful and Hothead. A3 to B13 may want them
  exclusive.
- The pool rerolls with the current tunes on load; a changed pool size or band reshuffles the
  current week's candidates, and a hired slot past the new size is dropped.
- The candidates rerolled after a load are new objects; a page must re-read `Recruits.Candidates`
  after a save or load rather than keep references across one.

**Original approach (kept for reference).**

**Goal.** Each week the port offers a few seeded candidates (pilots and the three roles) at a fixed
wage by skill and role; hiring is instant, firing is free, and the weekly bill charges the sum of
the crew's wages instead of the flat tune.

**Evidence (confidence: lead-only).** Decision 8. The flat wage is `CareerTunes.WeeklyWages`
(`CareerTunes.cs:34`), charged in `Payday` (`CareerState.cs:228-234`). `PortShelf` already restocks
weekly from the seed (`PortShelf.cs:37-64`).

**Approach.** <TODO: reuse the shelf's weekly seeding for the pool; the pool's size and the trait
roll.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## A3 ☑ Experience and skill spending

**Landed.** `CareerState.AwardExperience(result, pilotByPlane)` credits a `SortieResult` to the
crew: `pilotByPlane` maps a plane index (`PlaneReport.Plane`) to the crew id who flew it. That
member adds one sortie and the plane's kills to `Sorties` and `Kills`; a pilot also banks
`ExperiencePerSortie` plus `ExperiencePerKill` per kill, whether or not the plane crashed. The
captain's sorties and kills count, but the captain banks no experience. Ground crew, a plane with no
entry, and an id no longer on the crew are skipped. `CareerState.RaiseSkill(id, skill)` raises a
pilot's skill by one point and takes `SkillPointCosts[current rating]` from their experience; it
refuses anyone but a pilot, a skill at 9, and too little experience. `CareerFeature.RaiseSkill`
saves, as `Hire` and `Fire` do. The store already wrote experience, sorties and kills (A1), so
the save format is unchanged. Nothing calls `AwardExperience` yet: no sortie records who flew which
plane.

**Verified.** The item's unit tests (`CareerCrewTests`, `CareerFeatureTests`, `CareerTests`,
`SortieResultTests`, `AircraftLifecycleTests`, `AiVoiceDispatcherTests` as they apply) and the
complete battery on the career branch with A1, A2, A3 and B12 merged: 8834 units, 657 engine
suites (`career-sortie` and the voice and wingman suites among them), 14 goldens hash-identical.

**Known limits.**
- A raised skill raises the pilot's asking wage by `RaiseWageShare` (0.5, provisional) of the step
  a recruit's wage takes for it, so a trained pilot asks less than a recruit of the same skills.
- Tunes: `ExperiencePerSortie` 10, `ExperiencePerKill` 10, `SkillPointCosts` 20, 30, 40, 60, 80,
  110, 150, 200, 260 (indexed by the rating before the raise). A starting pilot (skills 3 to 4)
  scoring one kill a sortie gains a point in three to four sorties; raising all four skills from 3
  to 9 takes 3,440 experience, about 170 such sorties.
- The wiring is B14's. Once the sortie order carries a pilot id per seat, `CareerDirector` (or
  `CareerState.CompleteSortie`, given the map) calls `state.AwardExperience(result, pilotByPlane)`
  once per applied result, with `pilotByPlane[seat.Plane] = seat.PilotId` for every seated plane,
  the captain's included. Call it before A4's injury roll dismisses a killed pilot, or the killed
  pilot's last sortie goes uncredited (harmless, since they leave the crew).
- A crashed pilot earns the sortie and the kills, so a lost fight still teaches something.
- Experience is a bank: nothing decays, and a pilot can save up across several points. Spending is
  allowed while injured.
- D31 shows a point's cost as `Tunes.SkillPointCosts[pilot[skill]]` when `pilot[skill] < 9`.
- Raising a skill does not raise the wage (A1's fixed wage).

**Original approach (kept for reference).**

**Goal.** Pilots bank experience per sortie and per kill; the player raises one skill by one point
when the pilot has enough, each point dearer as the skill rises. The captain has no skills.

**Evidence (confidence: lead-only).** Decisions 2 and 9. `PlaneReport.Kills` per gang plane
(`SortieResult.cs:7-24`).

**Approach.** <TODO: the award on applying a result; the cost curve as a tune.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** Kills are counted per gang plane, so the award needs the plane's seated pilot (B14).
<TODO>

## A4 ☑ Injury, recovery, the captain's calendar skip and the surgeon

**Landed.** `CareerState.CompleteSortie` rolls an injury for every crashed plane whose report
names a captain or pilot (`RollInjury`), after `AwardExperience` and before `LastPairing` and the
days. The roll draws on the `injury` dice stream keyed by the day and the plane. One of four odds
rows applies, by the report's `Bailed` and whether the plane lost at least `HeavyDamageShare` of
its armour capacity in the sortie (the sum of `ZoneDamage` over the build's four zone capacities;
an unarmoured plane that lost nothing reads as light). The outcome is `InjuryOutcome` Unhurt,
Wounded, BadlyHurt or Killed. A killed pilot is `Dismiss`ed, off the crew and the wage bill; a
killed captain is badly hurt instead. Wounded and badly hurt set `Injury` and `InjuryDaysLeft`,
rolled in the tunes' band and cut by the best surgeon aboard at the roll:
`days x (1 - SurgeonCutPerSkill x skill)`, rounded, at least 1. A badly hurt pilot loses one point
of a random skill rated above 0 with chance `BadlyHurtSkillLossChance`. `AdvanceDays` counts each
hurt member down one day a day and makes them fit at 0, so the sortie's own two days count toward
the recovery. After those days a hurt captain's remaining days pass through `AdvanceDays`, so the
board, the paydays (wages, upkeep, debt and interest), the shelf and the recruit pool run as
usual. `SortieOutcome.Injuries` holds a `CrewInjury` per roll (member, outcome, days, skill lost).

The player sees the debrief first: under each crashed plane's lines comes
`    Name: wounded, 4 day(s)`, `    Name: badly hurt, 21 days`, `    Name: killed` or
`    Name: unhurt` ("Captain" for the captain), and `    Nerve down a point` when a point was lost.
A laid-up captain adds "The captain is laid up; the gang waits." to the left page, above the
"Day N now." line, which already reads the date after the skip. CONTINUE lands on the bridge at that
date, the captain fit, the bills on the ledger.

The economy simulation now seats the captain on the first fit plane and the fit pilots on the rest
(a plane with no flier stays home), and a crash bails out at 70 %. It never hires, so a killed
wingman leaves the captain flying alone. Mean of 20 seeds, net worth:

| Week | 1 | 2 | 4 | 8 | 12 | 24 | 52 | 99 |
|---|---|---|---|---|---|---|---|---|
| Before (no flier on a report) | -13,780 | -10,021 | -5,574 | 5,610 | 18,370 | 50,403 | 130,769 | 273,998 |
| After (injuries rolled) | -14,481 | -10,946 | -7,257 | 2,566 | 14,763 | 48,081 | 125,016 | 269,978 |

Net worth still turns positive between weeks 4 and 8; the test's bounds hold. Later on the gang
flies more sorties (134 against 124 by week 99) with fewer wrecks (21 against 25): a gang that lost
its wingman flies alone, at a lower threat. Nothing was retuned.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: wounded, badly hurt, killed odds `BailedInjuryOdds` (0.20, 0.05, 0.01),
  `BailedHeavyInjuryOdds` (0.30, 0.10, 0.02), `RodeDownInjuryOdds` (0.35, 0.20, 0.10),
  `RodeDownHeavyInjuryOdds` (0.30, 0.30, 0.25), the rest unhurt; `HeavyDamageShare` 0.5;
  `WoundedDays` (3, 7); `BadlyHurtDays` (14, 28); `BadlyHurtSkillLossChance` 0.3;
  `SurgeonCutPerSkill` 0.05 (a skill 9 surgeon cuts 45 %).
- The plane's state is the armour lost this sortie, not the armour left: a plane that took off
  worn and lost a little more reads as light. The report carries nothing better (no fire, no
  pilot hit).
- The captain bails on every air kill and never on a flown-in crash (B12), so a shot-down captain
  always rolls a bailed row.
- The surgeon scales the days at the roll, so the debrief's days are the days out. A surgeon hired
  after the crash does not shorten it, and firing the surgeon does not lengthen it. Several surgeons
  do not stack; the best one counts. A skill 0 surgeon cuts nothing.
- A skill point lost at 0 is impossible (only a skill above 0 is drawn); a pilot at all zeros loses
  nothing.
- Experience is credited before the roll, so a killed pilot's last sortie and kills count (A3).
  `LastPairing` keeps a killed pilot's id; `SortieOrder.DefaultPilots` skips an id off the crew.
- Every crash rolls, a failed or quit sortie too. A crashed plane with no flier (`Pilot` null) rolls
  nothing; neither does a plane that came home, however damaged.
- The captain's skip is only taken in `CompleteSortie`; a save made between cannot hold a hurt
  captain, since the apply and the save are one step.
- Debrief layout (fix F3): with injury lines the per-plane lines ran under the right page's Mission
  Results card. They now stand on the left page under the objectives; the right page keeps fee,
  bonus and stock fired above the card. The plane lines start under the objectives counted at 42
  characters a row at 14 pt (the face's widest measured setting, about 7.6 px a character, over
  the left page's 320 px), which can leave a blank row under an objective that just fits. When the
  lines would pass y 520 (the paper ends near 533), the whole left page drops to 12 pt at a 15 px
  pitch, so four crashed planes, each with an injury and a lost skill, fit under every objective a
  sortie can earn. The `--menu=career:debrief` aid now grows the gang to four seats and wrecks every
  plane past the first.

**Original approach (kept for reference).**

**Goal.** A crashed pilot rolls unhurt, wounded, badly hurt or killed against the plane's state and
whether they bailed; badly hurt may cost a skill point; a killed wingman leaves the roster. The
captain never dies, and while hurt the calendar skips to recovery, charging the bills on the way.
A surgeon shortens recovery by skill.

**Evidence (confidence: lead-only).** Decisions 6, 7, 25, 28. A crash sets `Crashed = true`
(`CareerDirector.cs:629`), then `PlaneInstance.Wreck()`; no injury mechanic exists.

**Approach.** <TODO: the roll's inputs and odds (tunes); how the calendar skip reuses phase 1's day
advance and payday.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** Wages keep running while a pilot is out (decision 28). <TODO>

## A5 ☑ The mechanic's hour queue, the yard, Careful and the quartermaster's prices

**Landed.** `PlaneInstance.Fixes(tunes)` splits a full repair into `RepairFix`es in working order:
the damaged engine, each damaged armour zone, each damaged gun. Each carries the yard's price for it
(phase 1's: `RepairCostPerUnit` per unit, `PartRepairShare` of a part's price) and its work hours
(a zone's units over `ArmourUnitsPerHour` rounded up, `GunFixHours`, `EngineFixHours`).
`QuoteRepair` sums them and keeps phase 1's days, so the yard's quote is unchanged, and `Mend` makes
one fix good. `CareerState.Repair` is still the port yard: it pays `YardQuote` and passes the days at
once, mechanic or not, and takes the plane out of the queue. `CareerState.Shop` is the mechanic's
queue, a list of `ShopJob` (plane build name, hours put into its current fix) in working order.
`QueueRepair` adds a plane at the end (refused without a fit mechanic, for a plane that needs
nothing or is already queued, and when cash cannot cover `ShopQuote` while a plane can fly),
`MoveRepairUp` swaps it with the one before, `UnqueueRepair` takes it out. A queued plane is
`InShop`, and `CanFly` is false while it is. Each day `AdvanceDays` spends `ShopHoursPerDay` (every
fit mechanic's `MechanicHoursFor(skill)`, summed) down the queue: the front plane's fixes are done in
order, each `Mend`ed and charged as a `Repair` bill (`Ledger.Charge`) at `InHouseRepairShare` of the
yard's price, and a plane leaves the shop when it has no fix left. Hours short of the current fix
stay on its job for the next day, so several small fixes finish in a day and a big one spans days.
A plane whose `LastPairing` pilot is still on the crew and Careful pays `CarefulRepairShare` of any
repair, yard or shop. `BuyPrice` takes `QuartermasterBuyCutPerSkill` times the best fit
quartermaster's skill off the catalogue price, and `SellPrice` adds `QuartermasterSellRisePerSkill`
times it; with none both stand as before. The save writes the queue as the optional top-level `shop`
array (`plane`, `worked`); a file without it has no queue, and a job naming a plane no longer in
the gang is dropped. `CareerFeature` saves after `QueueRepair`, `MoveRepairUp` and `UnqueueRepair`.

The hangar page gives each plane a block of the name row (the yard) and REFIT as before, the state
line, the yard line ("yard $545, 2 day(s)") and a row of QUEUE (DROP while queued) and UP, with the
plane's place, hours left and price ("no. 1, 8 h, $92") or the mechanic's quote ("shop $411, 12 h")
beside them. The right page names the mechanics' hours a day ("The mechanics work 10 h a day.", or
"No mechanic: the port yard repairs.") above the hold. The block is 80 px, so five planes fit the
page as before. `--menu=career:hangar` queues the last plane.

The economy simulation does not move: it repairs at the yard only, its gang never hires a
quartermaster or a Careful pilot, and the yard's quote is unchanged.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `MechanicHours` (6, 15) a day, linear in skill, so a starting mechanic works 9 or 10;
  `ArmourUnitsPerHour` 3; `GunFixHours` 3; `EngineFixHours` 8; `InHouseRepairShare` 0.75;
  `CarefulRepairShare` 0.8; `QuartermasterBuyCutPerSkill` 0.02 (82 % at skill 9);
  `QuartermasterSellRisePerSkill` 0.025 (the 40 % sale becomes 49 % at skill 9). A starter's
  starting wear is one shop day; a wrecked Warhawk (75 armour units, an engine and two guns) is
  40 hours, four days, against the yard's five. A plane with more armour finishes sooner at the
  yard, so the yard stays the choice for a big job when time matters.
- Several mechanics' hours add up; the surgeon (A4) counts only the best. Several quartermasters
  do not stack: the best fit one counts.
- A fix is charged when it is done, as a bill: a payday between the queueing and the work can leave
  it unpaid, and the shortfall becomes debt as arrears. Nothing is paid up front, so dropping a plane
  or selling it refunds nothing and owes nothing for fixes not done; the hours put into its current
  fix are lost.
- A sold plane leaves the queue. The yard repairing a queued plane takes it out. The last mechanic
  fired empties the queue, its planes leaving the shop with the fixes done so far. A hurt mechanic
  works no hours and the queue waits, its planes still grounded until dropped or sent to the yard;
  in phase 2 a mechanic is never hurt, since only fliers roll injuries.
- A queued plane cannot fly even when its only fix left is a gun; drop it to fly it.
- Hours put into a fix stay with the job: a refit that changes the plane's fixes (an engine swapped
  from the hold) carries them to the next fix.
- The queue's quote counts the shop's hours left from the plane's fixes, not the hours already
  worked on the current one; the page's "no." line subtracts them.
- Careful is read at the price: from the pilot in `LastPairing`, the last applied sortie's flier,
  while still on the crew. The debrief's repair line (`CareerDebriefPage`) still shows the plain
  yard quote without the Careful cut.
- The quartermaster's cut applies to every `BuyPrice`, armour and hardpoints fitted in the hangar
  included.
- The hold list on the hangar page shows 13 stocks, one less than before, to make room for the
  mechanic line.
- The mechanic working while travelling is phase 3's.

**Original approach (kept for reference).**

**Goal.** With a mechanic, repairs cost work hours from a queue the player orders, several small
fixes can finish in one day, and in-house repair costs less; the port yard keeps phase 1's
whole-day repairs. A Careful pilot's plane repairs for less. A quartermaster lowers buy prices and
raises sell prices by skill.

**Evidence (confidence: lead-only).** Decisions 25 and 26. Phase 1's repair quote uses
`HangarEconomy` part prices (`PlaneInstance.cs:98-120`).

**Approach.** <TODO: hours per fix and per day (tunes); where the queue lives; how the hangar page
shows and orders it.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The yard stays: a gang without a mechanic repairs exactly as in phase 1. The mechanic
working while travelling is phase 3. <TODO>

# Wave B, the flight

## B11 ☑ Pilot skills into the AI, and Gunslinger

**Landed.** `CareerDirector.SkillsOf(CareerPilotSpec, CareerTunes)` turns a seated pilot into the
original's nine-stat `AiSkillVector`, each stat at its skill's own rating with no rescaling:

| Skill | Stats |
|---|---|
| Gunnery | DeadEye, QuickDraw |
| Airmanship | NaturalTouch, SteadyHand, DareDevil |
| Nerve | SixthSense, StunRecovery, Constitution |
| Teamwork | none |
| (Talker) | `CareerTunes.PilotTalker`, 5 for every wingman |

A Gunslinger adds `GunslingerDeadEyeBonus` (2) to DeadEye, the aim cone, and
`GunslingerQuickDrawBonus` (2) to QuickDraw, each capped at 9. QuickDraw is the cone a gunner opens
fire in (`AiGunner.QuickDrawAccepts`) and also sets the rocket roll (`AiRocketeer.QuickDrawChance`),
so a wider one takes more oblique shots and spends more rounds and rockets. `BuildWingmen` passes
the vector as the spawn's `RosterSkills`, which `AiFlightAssembler.PreparePilot` ranks above the
airframe's `AiPilotSkills` and the flat `AttackRating: 5` (still passed, since the gunner and mode
machine are built only when a rating resolves). Wingmen spawn on `AimAssist.PlayerTeam`, which
`Difficulty.SkillRatingForSpawn` exempts from the difficulty shift. `RegisterVoice` now takes the
vector's Talker and Constitution, so the B12 bail chance is `constitution_chance` at the pilot's
Nerve. Teamwork rides no stat: it stays on the wingman's `GangPlane.Seat.Pilot` in
`CareerDirector._gang`, beside `GangPlane.Aircraft`, read as `Skills[(int)PilotSkill.Teamwork]`.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `PilotTalker` 5 (the original's designers left Talker at 5 nearly everywhere),
  `GunslingerDeadEyeBonus` 2, `GunslingerQuickDrawBonus` 2. The table is the identity on each skill's
  rating, a judgement call; a curve would go in `SkillsOf`.
- A Gunslinger with Gunnery 8 or 9 gains little or nothing, since the ratings cap at 9 as the
  original's interpolation does.
- The ammunition half rides QuickDraw, the one fire gate a rating moves. The other gates are the
  original's fixed aim-quality literal and each gun's authored range window, which a bind
  overwrites, so the Gunslinger has no separate burst-length knob and none was invented.
- An Airmanship of 0 gives NaturalTouch 0, which no manoeuvre's 1 to 9 difficulty passes, so such a
  pilot flies no evasive manoeuvre. DareDevil matters only on a jet (`AiFlightAssembler.cs:552`).

**Original approach (kept for reference).**

**Goal.** Each wingman flies with its pilot's skills: Gunnery, Airmanship and Nerve set the
original stats by the decision 4 table; a Gunslinger aims better and spends more rounds.

**Evidence (confidence: traced, for the seam).** The roster slot's skill vector takes precedence
over the airframe's and the flat rating (`AiFlightAssembler.cs:487-499`); career wingmen spawn with
`AttackRating: 5` and no vector (`CareerDirector.cs:449-489`); the player's team is exempt from the
difficulty shift (`Difficulty.cs:54-61`). The table itself and the Gunslinger effect are TUNE.

**Approach.** Build an `AiSkillVector` per seated pilot in `BuildWingmen` from the four skills.
<TODO: the exact table rows, Talker's value, Gunslinger's knobs; how the pilot reaches the
`MissionSpec`/seat without flight reading `CareerState`.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** Nothing in flight reads `CareerState`; the skills travel on the sortie order.
DaredevilChance applies to jets only (`AiFlightAssembler.cs:552`). <TODO>

## B12 ☑ The bail-out fact and a record per enemy down

**Landed.** Every down carries a bail-out fact, decided once in `FlightController.ReportDown` just
before `Downed` fires and held as `FlightController.BailedOut`. The rule is
`AircraftLifecycle.Bails`: a person's rig bails on a destroy (the `player-player` def's `cpeject`
arms always play there) and never on a ground impact (the `player_crash_*` defs author no eject);
an AI pilot bails when a draw on the new `Rng.Bail` stream falls under its `BailChance`, the
`constitution_chance` at its rating. Every down draws once, a person's too. `SessionVoices.RegisterAi`
sets `BailChance` with or without a voice runtime, and `AiVoiceRuntime.RegisterAi`/`RegisterRemotePlayer`
write the chance they are handed. `AiVoiceDispatcher.DeathCry` takes `bailed` and no longer rolls;
the dispatcher's `Speaker.ConstitutionChance` is gone. `PlaneReport.Bailed` carries each gang
plane's fact. `SortieResult.EnemyDowns` holds an `EnemyDown` per enemy down in falling order:
`Airframe` (the stock id), `Guns` (four `GunChoice` slots from the spawned loadout, calibre by
`EnemyDown.CalibreOf` over the base, player-matrix and AI-detuned gun ids, twin from the group's
`Single`), `Engine` (1, the stock engine: a career enemy spawns with no build), `Rockets` (the
pylons' unfired count per `wep_*` id at the down), `OverLand` (the `WorldGroundProbe` under the
down point), `Bailed` and `ByGang`. `CareerDirector` collects them; nothing in flight reads
`CareerState`.

**Verified.** The item's unit tests (`CareerCrewTests`, `CareerFeatureTests`, `CareerTests`,
`SortieResultTests`, `AircraftLifecycleTests`, `AiVoiceDispatcherTests` as they apply) and the
complete battery on the career branch with A1, A2, A3 and B12 merged: 8834 units, 657 engine
suites (`career-sortie` and the voice and wingman suites among them), 14 goldens hash-identical.

**Known limits.**
- The captain bails on every air kill and never on a flown-in crash, read off the authored eject
  rather than a roll; a mid-air collision takes the crash path, so no bail.
- `OverLand` samples under the point of the kill, not where the wreck lands. A shot-down wreck
  flies on for seconds, so a kill near a coast may read the wrong side. With no built world (or a
  ray that misses) a down reads as not over land, which decision 17 treats as lost.
- What moves: the voice's own `System.Random` (seeded off `Rng.Ai` at the voice build, read by
  nothing in flight) loses the one draw each registered speaker's death cry used to take, so the
  voice lines (and their subtitles) after a death cry can differ in a pinned run. No flight stream
  moves, and `Rng.Bail` is a new stream, so its draws shift nothing else. It could not stay on the
  voice stream: that stream exists only with a voice runtime, and the fact must not depend on one.
- An AI's destroy def stages `chuteman` at 3.0 s on every air kill whatever the roll, so a NoBail
  enemy still shows a parachute. The fact follows decision 6; the visual is unchanged.
- Two gun groups on one slot keep the last one read (a `ponytail:` note in `DownOf`).

**Original approach (kept for reference).**

**Goal.** Every down carries whether the pilot bailed, decided by the Constitution roll the voice
already makes; the sortie result reports it per gang plane and adds a record per enemy down
(airframe, fit, over land or water, bailed).

**Evidence (confidence: traced, for the seam).** Constitution picks the "-Bail"/"-NoBail" cry in
`AiVoiceDispatcher` (`:166-167, 213, 284`); `FlightController.Downed(int, int? killer)` carries no
bailed flag (`:697, 3519, 3773`); enemy downs are only `_down` with a killer id
(`CareerDirector.cs:519-526`).

**Approach.** Move the roll out of the voice path to where the down is decided, and hand both the
cry and the result the same value. <TODO: where; the land or water test; the enemy fit source.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The roll must happen with the voice muted or absent; a cry and an injury that disagree
is the failure decision 6 rules out. The player's chute effect is staged regardless of the roll.
<TODO>

## B13 ☑ The four flight orders

**Landed.** Four flight actions, `OrderAttackMyTarget`, `OrderCoverMe`, `OrderEngageAtWill` and
`OrderUseRockets`, appended to `InputAction` and listed last on the Original controls page's Other
tab. The keyboard defaults are `U`, `I`, `O` and `P`, which no flight action holds. The pad defaults
are d-pad up, down, right and left, read only while the pad half holds `Respawn` (Y):
`Bindings/FlightOrderKeys.cs` reads them, and while the layer is up its `Mask` stores the d-pad's
own flight actions (target cycle, gun and rocket selectors, view cycle and headlight) as released
until each direction is let go. `ActionMap.Shares(left, right, binding)` lets an order share a pad
control with any non-order action, so neither a rebind nor a saved keymap naming only the d-pad's
flight actions strips the d-pad from either side; a key, or two orders on one pad control, still steal.

The layer is live only on a seat with `FlightController.Seat.FlightOrdered` set, which
`CareerDirector.Begin` sets on the captain when a wingman flies. `PollInput` turns the mask off
while crashed, and `PollFlightOrders` reads no order while crashed, halted or under a sheet, so Y
stays the respawn there. `CareerDirector.Order` posts `WINGMEN: <ORDER>` on every pane and queues
the order in `FlightOrders` (engine-free), which each wingman obeys after
`CareerTunes.OrderDelay(teamwork)`; a Hothead drops Cover me. `Step` applies what came due and every
wingman's standing order:

| Order | What changes on the wingman |
|---|---|
| Attack my target | The captain's enemy selection (a supply dump's site read as its damage pool) is written onto `AiGunner.Target`, which the acquisition's hold keeps while it lives; `AiEscort.FreeToEngage` on |
| Cover me | `FreeToEngage` only while the gunner holds an enemy aircraft whose gunner holds the captain; the nearest such attacker is put on the gunner; `AiEscort.LeashM` is `CareerTunes.CoverLeash(teamwork)` |
| Engage at will | `FreeToEngage` on, the normal ranking picks, the decoded 1200 m break-off |
| Use rockets | `AiRocketeer.RefireScale` at `RocketOrderRefireShare`; the targeting order stands |

`FreeToEngage` is a remake-only escort knob: `AiPilot.Next` hands the step to the mode machine's
own dispatch (pursue, evade, manoeuvre) when the pilot holds a quarry, the machine has left patrol
and `AiEscort.Releases` finds it inside the break-off distance. Otherwise the decoded escort law
flies the station. That station, held all sortie with fire only at what crosses the guns, is the
decoded wingman's behaviour and Cover me's with no attacker, so Cover me is the starting order. A
Hothead starts on Engage at will.

**The orders glyph.** D32's fix draws the order d-pad (`Flight/Hud/OrderPad.cs`, `OrderPadHud.cs`)
while Y is held, in place of the HUD lines: the standing order's arm glows and a given order's label
flashes for 1 s. The user's call on the pressed direction: "Light the press". While Y and a d-pad
direction are held, `OrderPad.Pressed` names that direction's order and its arm draws brighter than
the standing glow; `Advance` takes the pad half's held actions to know it.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `OrderDelaySeconds` (4 s at Teamwork 0, 0.25 s at 9, linear), `CoverLeashMetres` (1200 m,
  the decoded break-off, at 0; 400 m at 9, linear), `RocketOrderRefireShare` 0.25 (the wingman slot's
  20 s wait falls to 5 s).
- Judgement: "how tight Cover me holds" is read as the leash, how far the wingman strays to fight,
  not the formation station itself, whose decoded offset and separation push stay as they are.
- Judgement: Use rockets stands beside the targeting order for the rest of the sortie; nothing turns
  it off. It shortens the next wait stamped, not one already running.
- Attack my target with no enemy selected changes nothing but the order; once the target dies the
  wingman ranks normally, as Engage at will. A flak battery the captain selects is a structure the
  gunner may not reach; the order still writes it.
- Cover me counts only enemy aircraft whose gunner holds the captain as attackers, not flak (a
  `ponytail:` note in `AttacksCaptain`).
- Pad edges: a d-pad direction pressed before Y and held into the layer reads released at once,
  which a tap/hold splitter reads as a tap. Y held through a crash respawns at once, which is the crashed branch's own read and untouched here.
- `analysis/engine-suite-weights.json` carries `career-orders` at its first measured 6.9 s.

**Original approach (kept for reference).**

**Goal.** The captain orders the flight to Attack my target, Cover me, Engage at will or Use
rockets; each order shows as a HUD message; wingmen obey after a Teamwork delay, Cover me holds
tighter with Teamwork, and a Hothead ignores Cover me.

**Evidence (confidence: lead-only).** Decisions 1, 21, 22. Wingmen already escort the captain
through `AiEscort` (`Flight/Ai/AiEscort.cs:63`).

**Approach.** Four bindable actions in the action map; pad default held Y plus a d-pad direction,
keyboard default four free keys. <TODO: the keys; each order's AI behaviour (target override,
escort, ranking, rocket wait); the delay curve.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** Y is respawn, used only when crashed; the order layer must not fire while crashed.
Never drive the keyboard or mouse in a check. <TODO>

## B14 ☑ Seating pilots on the flight check

**Landed.** `SeatPick` names a wingman seat's pilot by crew id (`Pilot`); seat 0 always seats the
captain. `SortieOrder.Create` refuses a wingman seat with no pilot, a member who is not a fit pilot,
an id off the crew and one pilot in two seats, and gives each `SeatOrder` its flier as a
`Spec.CareerPilotSpec` (crew id, the four skills in `PilotSkill` order, the `PilotTraits` bits;
`SortieOrder.PilotOf`), the captain's with skills all 0. `CareerDirector.SortieOf` copies it onto
`CareerSeatSpec.Pilot`, which is all the flight knows of its fliers; `GangPlane.Report` writes the
id back as `PlaneReport.Pilot`. `CareerState.CompleteSortie` calls `AwardExperience` once with every
report's pilot after the planes' damage and wrecks, then keeps the pairing as `LastPairing`, keyed by
the plane's build name. The save writes it as the optional `crew.pairing`, dropping a plane no
longer in the gang. `SortieOrder.DefaultPilots` seats each wingman plane with its last pilot while
fit, then the best remaining fit pilots by skill sum, null once none are left.
`SortieOrder.Offered(plane)` is the one test of which planes the flight check offers (the draft,
`ChangePlane`, the CHANGE PLANE row, `FreshGangSeats` and the order's refusal all use it).
`CareerSortieDraft` opens with the captain and those defaults, keeps each seat's pilot through
CHANGE PLANE, and leaves a pilotless wingman seat out of the order. The flight check has a pilot
field per wingman seat: no pilot, then every crew pilot with the four skills, a hurt or already
seated one greyed; its detail lists the seated pilot's skills and traits. A `--career-seed=` launch
seats the captain and the fresh gang's default pilot too.

Wiring for later items:
- B11 reads the pilot in `CareerDirector.BuildWingmen` from `seat.Pilot` (`seat = Seats[i + 1]`, a
  `CareerSeatSpec`): `Skills[(int)PilotSkill.Gunnery]` and the rest, `Traits` as `PilotTraits`
  bits. It is null only for a seat built without a flier, which no current launch makes.
- A4's injury roll goes in `CareerState.CompleteSortie` right after `AwardExperience(result,
  pilotByPlane)` and before `LastPairing` is set and the days pass. `pilotByPlane` (plane index to
  crew id) and each report's `Pilot`, `Crashed` and `Bailed` are what it reads.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- No new tune. The pilot field stands at a hand-placed spot (x 554, y 350, width 206) in the
  objectives' column, a seat pitch lower for each further wingman: the original's flight check
  authors no pilot widget.
- Four seats (fix F2): the draft seats up to `SortieOrder.MaxSeats` fit planes. With one wingman the
  page is the original's two blocks. With more it goes compact: the captain keeps the top block, and
  each wingman is a heading, a CHANGE PLANE / CHANGE AMMO pair and one loads line ("Guns .50 .40 Slug.
  Rockets 2 of 4."), the next one `CampaignBoards.FlightCheckSeatPitch` (70) lower, with no
  silhouette. The third and fourth crews' plaques are `BoardSlot`s 2 and 3 on the wingman's art.
- The default keeps the planes phase 1 picked (the first fit planes) and seats pilots on them; it
  does not move the captain back to the plane they last flew.
- Plane build names are unique on this branch (`Starter` numbers them); if two planes ever share a
  name, the later report's pilot wins the pairing.
- The store wrote a captain's sorties and kills nowhere (only a pilot's), so `AwardExperience`'s
  captain credit was lost on load; the captain and pilots now both write them.
- A failed wingman spawn files no report, so its pilot is neither credited nor paired.

**Original approach (kept for reference).**

**Goal.** The captain flies seat 1; each wingman seat picks a pilot and a plane, defaulting to the
fittest pilots in the last pairing; injured pilots cannot be seated and a seat with no pilot stays
empty.

**Evidence (confidence: lead-only).** Decision 27. Seats and fits are `SeatPick`/`SeatOrder.Fit()`
(`SortieOrder.cs:19-45, 100-155`).

**Approach.** <TODO: the flight check page's pilot picker; how the pilot id rides on the order.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## B15 ☑ The worst-case smoke suite

**Landed.** The `career-worst-case` engine suite in `Testing/CareerSuites.cs` flies the heaviest
career sortie the generator makes: four starter planes, the captain first and three AI wingmen, each
wingman seated with a pilot of distinct skills (one a Gunslinger), on a strike at threat 5 with seed
70. Threat 5 is the top of `ContractBoard`'s roll; at it `MissionGenerator` buys only Veteran and Ace
planes on a 50 000 budget, and a strike's 30 % flak share buys the four-battery cap. Seed 70 stands
three supply dumps, four flak batteries, an Ace and a Veteran in the first wave and an Ace in reserve
(35 419 of the budget spent). The suite reuses `FlySortie` and its seat checks, so every enemy spawns
and every wingman is checked armed on its pilot's own stats. It then destroys the first target to
release the reserve, runs 600 frames of the `--det` fixed-step clock through `GameSession._Process`
(10 s of sim time), checks every gang plane moved, no new engine error line was logged, and a
pause-menu quit ends the sortie with a report per gang plane. `CheckSeats` now admits more seats than
the fresh gang's two. The generator places no enemy zeppelin (`SiteCatalogue.Zeppelins` is harvested
but nothing in `MissionGenerator` reads it), so the suite flies none. In `docs/career-mode.md` the
roadmap's frame-budget sentence is replaced: no career sortie is measured against the frame budget,
and the user's multiplayer sessions with 15 bots and zeppelins are that evidence (decision 23).

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Runtime: 4.6 s alone (build included); the 600 frames took about 0.4 s of wall time headless,
  which is not a frame-budget figure. `analysis/engine-suite-weights.json` carries it at 4.61 s. It
  stays in the gate.
- Judgement: a strike, not a patrol, is the worst case. Both jobs spend the same threat 5 budget; a
  patrol puts all of it into aircraft, a strike puts 6 000 into four flak batteries and adds
  targets, so it builds every kind of opposition the generator makes. Seed 70 was kept because its
  three targets stand on Hawaii's land; it buys three aircraft, and a patrol at threat 5 may buy one
  or two more.
- The wingman pilots are hand-written `CareerPilotSpec`s (crew ids 901 to 903) rather than a rolled
  crew; the flight reads nothing else of a pilot.
- The engine-error check brackets the flight with `TestHarness.EngineErrorsSoFar`, which reads the
  log file; a line still buffered when the flight ends is caught by the shard's own screen instead.

**Original approach (kept for reference).**

**Goal.** A headless suite flies a seeded sortie with three wingmen and the highest opposition the
generator makes, proving it builds and runs.

**Evidence (confidence: lead-only).** Decision 23: the user flies multiplayer with 15 bots and
zeppelins without trouble, which is the budget evidence.

**Approach.** <TODO: the seed and the suite's home (beside the `career-sortie` suite).> Strike the
frame-budget sentence from the roadmap in `career-mode.md`.

**Model recommendation.** <TODO>

**Verify.** The suite passes in the complete battery. <TODO>

**⚠ Traps.** The complete battery stays under 300 s; a slow suite goes to the release tier.

# Wave C, the market

## C21 ☑ Guns, engines and airframes in the hold and on the shelf, and selling

**Landed.** `Hold` counts loose guns by calibre row (`GunStock(Calibre, Damaged)`, one count a
barrel; `Hold.AddGun(GunChoice, damaged)` puts a twin mount in as two) and loose engines
(`EngineStock(Size, Id, Damaged)`). The calibre row is `GunChoice.Calibre`'s and `EnemyDown.Guns`'.
An engine carries a size beside its `CustomPlaneDef.Engine` id because the catalogue prices an
engine by its airframe's engine base, which takes three values (850, 1700 and 2550): an engine of
one size fits only airframes of that size (`EngineStock.Of(airframe, id)`, `Fits(airframe)`), and
its `CataloguePrice` equals `HangarEconomy.EngineLine` on every airframe it fits. A damaged part
counts apart from a whole one. The shelf (`PortShelf.RestockMarket`, called by every restock, on a
dice stream of its own so the ammunition stock rolls as before) offers `MarketAirframes` bare
airframes, each drawn with weight `20 - Availability` (the catalogue's value is the original's
campaign-progress threshold, so a low one is common), up to `MaxMarketGuns` guns per calibre and
`MarketEngines` engines of a random size and id. The shelf holds stock only. `CareerState` buys and
sells: `BuyRounds`, `BuyRockets` (moved off the shelf), `BuyAirframe`, `BuyGuns`, `BuyEngine`,
`SellRounds`, `SellRockets`, `SellGuns`, `SellEngine` and `SellPlane`, every price through
`BuyPrice(catalogue)` (the catalogue price) or `SellPrice(catalogue, damaged)` (`SellRate`, times
`DamagedSellShare` when damaged). Slug is never sold. A bought airframe joins the planes as
`CareerState.Bare`: engine id 6 (`CustomPlaneDef.EngineNone`, the record's own no-engine value), no
guns, armour or hardpoints, the default paint every starter wears, named for its type and the lowest
free number. `PlaneInstance.CanFly` is false without an engine; `Wreck` marks no engine a bare plane
lacks. `SellPlane` puts the plane's engine and guns in the hold (damaged ones as damaged), then sells
`PlaneInstance.BareValue` (airframe, hardpoints and the armour units still held) at the sell rate; it
is refused when no other plane can fly (`CanSellPlane`). The ledger gains `Market` and `Sale`.
`CareerFeature` has a saving entry point for each, and `AirframeLabel`. The save writes `hold.guns`,
`hold.engines`, `shelf.airframes`, `shelf.guns` and `shelf.engines` as optional fields: a file without
them holds no parts and rolls the week's market from its seed. The port page has a page plaque that
steps through the ammunition shelf, the market and the sale page; one press buys or sells one. The
hangar page's hold lists the loose guns and engines.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `MarketAirframes` 3, `MaxMarketGuns` 4, `MarketEngines` 4, `SellRate` 0.4,
  `DamagedSellShare` 0.5.
- A gun's catalogue price is the gun table's wing column for one barrel. A turret slot's dearer
  column also prices the mount; C22 decides whether fitting a hold gun into a turret charges the
  difference.
- The airframe weight inverts a progress threshold into a rarity; the original never offered planes
  at random. A week can offer two of one airframe.
- A plane's sale keeps no zone damage value: lost armour units sell for nothing, the airframe sells
  whole whatever its wear.
- Selling a plane shifts the later planes' indices down by one. Nothing holds a plane index across a
  port visit today; B14's "last pairing" default must not keep one across a sale.
- Nothing guards a sale while a contract is taken: FLY opens a fresh draft, so a plane sold before
  it is simply not offered.
- The market's lines are capped at 25 on the page (16 left, 9 right); a hold with more stock lists the
  first 25.

**Original approach (kept for reference).**

**Goal.** The hold counts guns by calibre and engines; bare airframes join the hangar as planes.
The weekly shelf offers airframes by availability, guns and engines at catalogue prices. Planes,
guns, engines, specialist rounds and rockets sell at 40 %, a damaged part at half that.

**Evidence (confidence: lead-only).** Decisions 11, 14 to 16. `Hold` holds rounds and rockets only
(`Hold.cs:39-76`); catalogue prices and availability in `HangarEconomy.cs:106-163`.

**Approach.** <TODO: the hold's part keys (a twin counts as two guns); the shelf's roll; the sell
action on the port page.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** Slug stays unlimited and never sold or bought (phase 1 decision 42). <TODO>

## C22 ☑ The hangar's career mode and the paint actions

**Landed.** The career's hangar page has a REFIT beside each plane's name, which opens the original
`OriginalHangarScreen` on that plane (`OpenCareer`) through `HangarFeature.OpenInPlace`: the build is
the plane itself, so nothing commits and every pick edits it. The tabs open on Engine. The airframe
box stands locked. The Engine list holds the plane's own engine, none, and every hold engine that
fits the airframe (`CareerState.EngineChoices`); each gun slot's list holds its own gun, none, and
each calibre single or twinned that the hold has the barrels for once the slot's own are back
(`GunChoices`). `FitEngine` and `FitGun` take the part from the hold and return the old one as it
was, the plane's `DamagedParts` following the part. `FitArmour` (both wings together, as the ARMOR tab
sets them) and `FitHardpoints` charge each press or hardpoint added at `BuyPrice` of the catalogue
price under the new `LedgerCategory.Fitting`. Every fit is tried on a copy of the build and refused,
changing nothing, when cash cannot cover it or the plane would end up over its weight capacity and
heavier than before; the screen raises a one-line notice. The Paint tab edits the plane's paint as
before and carries APPLY TO GANG on SELL PLANES's place, which runs `PaintGang`: every other plane
takes the pattern (where its airframe can wear it), the colours and the shades, and keeps its decals.
No gang livery is stored. Every pick saves through `CareerFeature`. READY returns to the hangar page
keeping the visit; CANCEL and Back return to it restoring the career's snapshot taken on entry. SELL
PLANES is not built in the career mode, the cash note shows the career's
cash, and the hub's name box takes no typing. The non-career hangar is unchanged. `--menu=career:refit`
and `--menu=career:refit-paint` are the shot aids.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- No new tunes: every price is the catalogue's through `BuyPrice`.
- A turret slot takes a hold gun at no charge. The turret column's extra over the wing column prices
  the mount, and the mount comes with the airframe. Charging the difference per barrel at the fit is
  the alternative.
- Armour and hardpoints taken off refund nothing, so a refit cannot be used to sell armour around the
  40 % sale rate. Armour never comes off below a zone's damaged units: removing damaged plates and
  buying new ones would undercut the repair price and its days.
- The weight gate is the original purchase gate's, applied per pick: a change that leaves the plane
  over capacity is refused unless it makes the plane lighter. A starting Devastator stands at exactly
  its capacity, so a heavier engine or gun needs armour or hardpoints off first.
- The hub's own strips are the exits, as in the original: READY TO PURCHASE keeps the visit, CANCEL
  PURCHASE undoes it by restoring the career serialized on entry. A quit inside the hangar keeps the
  picks, since each one saves.
- Stock paint (fix F1): `CareerState.Starter` and `Bare` load `CustomPlaneDef.StockPattern`'s
  defaults (Fortune Hunters, pattern 4, which every airframe may wear, with its colours, shades and
  decals 40/8/7), the paint a fresh non-career hangar build wears. The stock loadouts carry no paint.
  A save's plane still on pattern 0 that its airframe cannot wear loads as stock paint
  (`CareerStore`); a pattern 0 the airframe can wear (Fury, Brigand, Warhawk) is kept, since it may be
  a pick. In flight a career plane wears its build's paint, so it now flies in Fortune Hunters, where
  its build used to ask for pattern 0 (blackhat) in swatch 0's colours.
- The REFIT row shares a line with the plane's repair row, so a sideways press wraps between them;
  each of the last plane's rows names BACK as its down neighbour.

**Original approach (kept for reference).**

**Goal.** The career opens `OriginalHangarScreen` on a gang plane: the airframe tab locked, engine
and gun choices limited to the hold, a part taken off returns to it, armour and hardpoints charge
the ledger. The Paint tab edits the plane's paint and offers "apply to the gang".

**Evidence (confidence: lead-only).** Decisions 12 to 14. Tabs at `OriginalHangarScreen.cs:227-232`;
`HangarEconomy.Price(def)` (`:187, 293-325`).

**Approach.** <TODO: how the screen takes a stock source and a ledger in place of the catalogue
and the profile's money.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The non-career hangar must behave exactly as before. <TODO>

## C23 ☑ The salvage pool, the picks and the salvage page

**Landed.** `CareerState.CompleteSortie` replaces the salvage pool (`RollSalvage`). Only a met
primary leaves one. Each `EnemyDown` that is `ByGang` and `OverLand` yields a `SalvageItem` per
gun mount (a twin is one item of two barrels), one for its engine and one per rocket id's unfired
stack, each kept only when its draw on the `salvage` dice stream (keyed by the sortie's day and the
down's index, one fixed draw index per part) clears `SalvageRuinChance`. A `Bailed` down adds its
whole airframe. The pool is ordered dearest first, and `CareerTunes.SalvagePicks(threat)` sets
`SalvagePicks`. `PickSalvage(index, sell, type)` spends one pick: into the hold (`Hold.AddGun`,
`Hold.AddEngines(EngineStock.Of(airframe, id))`, `Hold.AddRockets`), or a plane joining `Bare` and
marked `PlaneInstance.ShippedSkins` (fix F4 below), or sold at once for `SalvageSalePrice` (`Count`
times `SellPrice` of the unit's catalogue price) under `LedgerCategory.Sale`. The last pick or the
pool's last item ends the salvage; `EndSalvage` (DONE, Back) hands the rest to the employer. A career
enemy spawns with no scheme in its airframe's shipped skins, and the mark flies the salvaged plane
the same way, so it looks as the enemy did. The pool survives a save and quit as the optional
`salvage` field (`picks`, `items`), written only while a pool waits. The salvage page
(`OriginalScreen.CareerSalvage`) follows the debrief's CONTINUE (and its Back) while a pool waits,
and a gang reopened with one opens on it. It lists the first ten items, a take row on the left page
and a sell row with the sale price level with it on the right, the picks left and the cash, and
DONE. `--menu=career:salvage` poses it after the debrief aid's strike, whose result now carries
three enemy downs.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- Tunes: `SalvageRuinChance` 0.3, `SalvageBasePicks` 1, `SkullsPerSalvagePick` 2 (one, two, two,
  three, three picks for one to five skulls).
- The enemy's paint is its airframe's shipped skins because career enemies have no faction yet:
  `CareerDirector.SpawnEnemy` passes no scheme with `ShippedSkins`. When enemies fly a militia's
  def (`MilitiaPaint`, phase 5), a salvaged plane should take that militia's pattern and colours
  where the airframe can wear them, in place of the mark.
- Salvaged look (fix F4): the first landing gave a salvaged plane the first pattern its airframe
  cannot wear, which C22's fix F1 then read on load as an old save's pattern 0 and turned into
  Fortune Hunters, and which left the Paint tab's pattern box empty. Now the plane is `Bare` (stock
  paint underneath, so the Paint tab works) with `PlaneInstance.ShippedSkins` set, saved as the
  plane's optional `shippedSkins` (version 2, written only when set). `CareerDirector.SeatOf`
  carries it onto `CareerSeatSpec.ShippedSkins`, and a wingman seat with it spawns under no scheme
  with `ShippedSkins`, as an enemy does. The captain's seat has no shipped-skins route through the
  player's seated build, so `OriginalCareerScreen.Launch` hands it `PlaneInstance.FlownBuild()`: a
  copy in the first pattern the airframe cannot wear, decals kept, which the player's painter leaves
  unpainted. That copy only rides the launch and is never saved. Any pick on the career hangar's
  Paint tab clears the mark on that plane (`OriginalHangarScreen.Pick`), and `PaintGang` clears it
  on every plane, the source too, since the whole gang then wears the shown paint. A salvaged plane
  saved by the first landing (pattern 0) loads in stock paint; nothing tells it from an old save's
  plane. The hangar's live plane picture shows the stock paint underneath, not the shipped skins.
- A salvaged part is whole: a part is either ruined (left out) or sound. Damaged salvage, sold at
  the damaged share, is the alternative.
- A rocket stack is one part with one ruin roll and one pick, however many rockets it holds.
- The page lists ten items; the pool is dearest first, so what a pick is worth stays listed. A
  bigger pool's cheapest items cannot be picked.
- A new sortie's result replaces any pool still waiting, and a lost sortie clears it.
- The economy simulation (`CareerSimulationTests`) flies results with no enemy downs, so it does
  not move; salvage income is not in its curve.

**Original approach (kept for reference).**

**Goal.** After a won sortie, each enemy the gang downed over land puts its guns, engine and unfired
rockets into a pool, each possibly ruined, plus a bare airframe in its own paint if it bailed. The
captain takes picks set by the contract's skulls on a salvage page after the debrief; each pick
goes to the hold or sells at once at 40 %.

**Evidence (confidence: lead-only).** Decisions 17 to 20. Needs B12's record per enemy down.

**Approach.** <TODO: the pool's roll; picks per skull and ruin odds (tunes); the page in the
career's flow after the debrief.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** A salvaged airframe arrives with its zones whole; enemy zone damage is not tracked.
<TODO>

# Wave D, the crew page and the controls

## D31 ☑ The crew page: hire, fire, spend experience

**Landed.** The bridge's CREW plaque (between HANGAR and PORT; CONTRACTS and HANGAR moved up one
slot) opens `OriginalScreen.CareerCrew` on the scrapbook spread. The left page lists the crew,
captain first, one block a member: the name with a FIRE row at its right (none for the captain),
a pilot's four raise rows (`Gun 3`, `Air 4`, `Nerve 4`, `Team 3`), then caption lines. The captain
shows sorties and kills; a pilot shows role, wage, sorties and kills, then `Exp 60; a point costs
60, 80, 80, 60` ("-" at 9), then its traits or "No traits"; ground crew show role, skill and wage;
a hurt member adds `Badly hurt, 21 day(s) left`. A raise row is live when the banked experience
covers `SkillPointCosts[rating]` and greyed when short or at 9; a press calls
`CareerFeature.RaiseSkill`. FIRE raises a Fire/Keep dialog, as SCUTTLE does, and Fire calls
`CareerFeature.Fire`. A block that would pass y 520 starts a new page; MORE (plaque slot 3, only
when the crew needs two pages) steps through them and the heading reads `THE CREW 1/2`. The right
page heads RECRUITS, with the wage bill and cash, then the first four `Recruits.Candidates` (read
afresh each frame and at the press, since a save or load rerolls them): a HIRE row with the name,
then role, wage and a pilot's traits, then a pilot's four skills. "No one left to hire until
payday." stands when the pool is empty. `--menu=career:crew` poses the first aid gang with its
starting pilot given Gunslinger and just the experience to raise its lowest skill, a badly hurt
pilot with Careful and Hothead, the mechanic and the week's whole pool.

**Verified.** The item's own unit tests and suites (named in its landing commit) and the complete
battery on the career branch with every phase 2 item but D32 merged: 8908 units, 659 engine suites
(`career-sortie`, `career-orders` and `career-worst-case` among them), 14 goldens hash-identical.

**Known limits.**
- No tunes: the page adds no number to the economy.
- The page lists four recruits, the pool's tune size; a larger `RecruitPoolSize` lists only its
  first four, since a fifth would run under the plaques.
- A recruit's first caption line carries its traits; a pilot with all three traits runs to 48
  characters, past the right page's width. Recruits roll at most `RecruitMaxTraits` (2), which
  fits.
- FIRE asks first. Decision 8 says firing is free; it does not say whether it asks. The dialog
  guards an irreversible press a cursor walk can land on.
- Raise row and FIRE keys index the crew list (`CW_RAISE_` takes crew index times four plus the
  skill), so they shift when a member above is fired; nothing keeps a key across a press.
- The `OriginalCoverageTests` gang now banks 1000 experience per pilot, so the coverage walk
  presses a live raise row.
- Bridge layout: CONTRACTS moved from slot -1 to -2 (y 180) and HANGAR from 0 to -1.

**Original approach (kept for reference).**

**Goal.** A crew page lists the roster with skills, traits, wages, injury and experience, the
week's recruit pool to hire from, firing, and spending experience on a skill.

**Evidence (confidence: lead-only).** Decisions 8 and 9. The design's Screens table names a Crew
page whose closest original is the profile roster.

**Approach.** <TODO: the page among the career pages, reached from the bridge.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The career pages are temporary: fix breakage, don't polish their look.

## D32 ◐ The at-the-controls batch

**The batch.** One career, started fresh, flown in this order; each step names the items it
judges.

1. **Bridge and crew** (A1, A2, A3, D31). Start a new career. Open CREW: the captain, one pilot and
   a mechanic, the week's four recruits. Hire a pilot, fire someone through the Fire/Keep dialog,
   and see the wage bill change. Does the page read right, and is anything cramped?
2. **Market and hangar** (C21, C22, A5, F1). At the port, buy a bare airframe and an engine and a
   gun or two; sell something. In the hangar, REFIT the new plane: fit the engine and guns from the
   hold, add armour, paint it, then APPLY TO GANG. Leave through READY TO PURCHASE; refit again and
   leave through CANCEL PURCHASE to see the visit undone. Queue a worn plane for the mechanic and
   watch the days work it off.
3. **Flight check** (B14, F2). Take a contract. Seat the captain and three wingmen, each with a
   pilot; leave a seat empty once to see that plane stay home. The pilot list in the objectives
   column stands until the career gets its own UI.
4. **Flight** (B11, B13, B12). Fly it. Give each order: pad hold Y plus d-pad up (attack my
   target), down (cover me), right (engage at will), left (use rockets); keyboard U, I, O, P. Do
   the HUD lines show, do the wingmen follow after a short delay, does the d-pad keep its own job
   when Y is not held? Do skilled wingmen fly visibly better than poor ones? Do the planes wear
   Fortune Hunters paint in flight (F1)?
5. **Debrief and salvage** (A4, C23, F3). Win, with kills over land. Read the debrief's left page
   (each plane, any injury); take and sell salvage picks. If a wingman crashed, see the injury and,
   for the captain, the calendar skip on the bridge.
6. **Salvaged plane** (F4). Pick an airframe if one is offered, fit it, fly it: does it wear the
   enemy's skins, and does painting it end them?

**Goal.** The user flies phase 2 and judges it: skilled and unskilled wingmen, the orders, an
injury, the market, fitting, paint and salvage.

**Evidence (confidence: lead-only).** Every other item.

**Approach.** Collect the owed checks into one ordered batch once every self-checkable item lands.
<TODO: the batch's steps.>

**Model recommendation.** <TODO>

**Verify.** The user's verdicts, recorded per item.

**⚠ Traps.** Look judgements are the user's.
