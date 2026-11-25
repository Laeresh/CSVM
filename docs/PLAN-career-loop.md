# Career mode, phase 1: the loop on one world

**ACTIVE PLAN** (written 2026-11-23). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers phase 1 of the career mode designed in [`career-mode.md`](career-mode.md): the
smallest playable career loop on one chapter world. A player starts a career, takes a generated
patrol or strike contract from one port's board, flies it, and comes back to a debrief that pays
the fee, returns unfired ammunition to the hold and leaves the plane's damage on it until it is
repaired. Days pass, and the weekly bill (wages, upkeep, debt) is charged. The career is a
remake-only feature: nothing in it is a decode, and every number is a tune.

Out of scope, each in a later phase of the design doc's roadmap: travel and the strategic map, more
than one port, the zeppelin on the sortie map and the relaunch (phase 3), pilot skills, hiring,
injury and the full market (phase 2), negotiation, modifiers, prizes and the other job types
(phase 4), standing, heat, rivals, events, morale and traitors (phase 5), Legends acts and co-op
(phase 6), generated worlds (phase 7). This plan draws no `backlog` issues. Its whole substance is
the design doc and the grilling that settled it in one session; no item's evidence was checked
against the code in that session, so every item is `lead-only`.

## Milestone goal

- A career can be started, saved, quit and resumed from the main menu.
- One port on one chapter offers a seeded contract board with patrol and strike contracts, each
  with a threat rating, a fee and an expiry.
- A contract builds a generated sortie, with new ground targets placed into the original world for
  strikes, and the same seed always builds the same sortie (`--career-seed=`).
- The sortie reports back what happened; the debrief pays, the hold's ammunition stock goes down by
  what was fired, and zone damage and damaged parts stay on the plane.
- The calendar advances by repair and rest days, and a weekly bill is charged against the ledger.

**Phase 1 is the loop and nothing else.** Every system the roadmap puts in a later phase stays out,
even where a stub would be easy, so the loop is judged at the controls on its own before anything
builds on it.

## Decisions (2026-11-23)

From the design grilling. The career-wide decisions are recorded here because phase 1 is where they
first bind; the design doc holds the rest.

| # | Question | Decision |
|---|---|---|
| 1 | Where the career sits | **A new milestone**, since the campaign is complete and the project is polishing |
| 2 | First playable slice | **The loop on one world**: ledger, calendar, patrol and strike, added ground targets, persistent damage, ammunition stock, one port, no crew skills |
| 3 | Time model | **Days plus a weekly payday** |
| 4 | Damage carried between sorties | **Armour zones and damaged parts**; no airframe wear |
| 5 | Ammunition economy | **Stock in the hold**; slug unlimited and never bought (decision 42), specialist rounds and rockets limited by market stock |
| 6 | Captain shot down with no relaunch | **The sortie ends**; surviving wingmen withdraw, pay only for objectives met, injury roll. In phase 1 there is never a relaunch (no zeppelin on the map) |
| 7 | New ground targets in original worlds | **Allowed in a career sortie**, install models placed as prefabs, checked against the built world; never changes a campaign or Instant Action mission |
| 8 | Menu presentation | Superseded by decision 30: the repo has one presentation, the Original, and no modern one |
| 9 | Starting region | **Player chooses** later; each region has a threat floor. Phase 1 has one region only |
| 10 | The captain always flies | **Yes**; no auto-resolve |
| 11 | A bill cash cannot cover | **The shortfall becomes debt**; cash never goes negative, seizure is a later phase |
| 12 | Where the tunes live | **One C# class**, `CareerTunes`; a JSON override can come later |
| 13 | How repair works | **The whole plane in one action**: one quote in dollars and days |
| 14 | A damaged part in flight | **A damaged gun cannot fire; a damaged engine loses some top speed** |
| 15 | How gun ammunition is counted | **Rounds per calibre and kind**; specialist rounds sold per hundred; slug is not counted (decision 42) |
| 16 | The board's behaviour | **Five slots, daily refill**; offers last 3 to 7 days |
| 17 | Employers in phase 1 | **Kinds only** (nation, corporation, militia, broker); named employers arrive with standing |
| 18 | Save layout | **One file per career plus a backup**, `user://Careers/<name>.json` and `.json.bak` |
| 19 | Wingmen in phase 1 | **The sortie supports all three wingman seats; the starting gang fills one.** Instant Action already flies up to five wingmen (`InstantActionRuntime.FlownWingmen`), so three is in the engine's range. The other seats fill as the gang grows, once hiring and the market arrive in phase 2 |
| 20 | When the site catalogue is built | **At runtime** from the install, cached in memory; nothing derived from game data is committed |
| 21 | Terrain tags (sea, land, flat ground) | **Checked at placement** in the built world (B13), not stored in the catalogue |
| 22 | How an enemy is valued against the threat budget | **Its hangar price times a skill factor**: airframe, middle engine and stock armour at the decoded prices; flak batteries a fixed value |
| 23 | Reinforcements in phase 1 | **One reserve wave on a trigger**: a third of the air budget, released after a delay on a patrol and by the first destroyed target on a strike |
| 24 | A crashed gang plane | **Comes back a wreck**: every zone emptied, engine and mounted guns damaged, repaired at full cost; never lost |
| 25 | How a contract pays | **The fee, plus 25 % of it per secondary met**; an unmet primary pays nothing |
| 26 | The first economy tune | **Sorties take two days and fees are three quarters of the design's bands**, chosen against the simulated curve |
| 27 | A broke gang with no plane fit to fly | **Repairs on credit**: the moneylender pays the shortfall and adds it to the debt |
| 28 | A broke gang with no ammunition | **Slug costs nothing**: every gun carries it without limit (decision 42); specialist rounds and rockets still cost money |
| 29 | A missed payment, later phase | **The debt collectors attack the zeppelin**: lose and the career ends, win and their wrecks are salvage. Recorded in `career-mode.md`; not phase 1 |
| 30 | Where the career screens draw | **In the Original presentation, as remake-only screens on the scrapbook** like the join board, behind a CAREER door under JOIN BOARD on the main menu |
| 31 | How a gang is named | **The player types the name**, which is also the save file's name |
| 32 | The gang livery | **Phase 2**, picked through the hangar's paint screen; recorded in `career-mode.md` |
| 33 | The strategic map's art, phase 3 | **An SVG traced from the public-domain nations map** on Wikimedia Commons (`File:Crimson_skies_map.png`, released by its author Zaku Two), source and release recorded in the file |
| 34 | The career briefing, phase 1 | **The original briefing page over the chapter's map art**, with the generated text and the targets marked; no reveal script, since a generated sortie has none |
| 35 | The career debrief | **The original debrief spread** (title, objectives, kills, hit ratio) with the career's lines on the right page: fee, bonus, rounds and rockets used, damage per plane, the repair quote |
| 36 | A hold short of a specialist round | **A full load or nothing**: a gun carries a specialist round only when the hold covers its whole load, else a full load of slug; a rocket kind only for a full rack. Never a partial or mixed load |
| 37 | The game killed mid-sortie | **The flight is not counted**: the save is the one from before FLY, the contract stays taken and the player may fly it again |
| 38 | Restart in a career sortie | **Throws the attempt away**: the pause menu's Restart rebuilds the sortie from the same spec with nothing applied, like a killed game; Quit stays a failure |
| 39 | The debrief's Planes Downed | **The whole gang's kills**, where the original counts the player's alone |
| 40 | The debrief's fired stock | **One line per kind**, the rounds by calibre and kind and the rockets by type, in the port's words |
| 41 | The starting gang's planes | **Two stock Devastators**, each with the starting wear (`CareerTunes.StartingAirframes`) |
| 42 | Slug ammunition | **Unlimited and never bought**: every gun loads a full load of slug at the flight check; the port does not sell it and the hold does not count it |
| 43 | A breach of one zone holding a gun pair's muzzle | **Silences that side only**: the pair fires on from its other zone at half rate; the gun comes home damaged either way, and falls silent once every zone holding its muzzles is breached |

## ⚠ Read this before implementing anything

Nothing has been disproven yet; the table below is the confidence roll-up only.

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | none | |
| **Direction sound, magnitude a judgement call** | none | |
| **Leads only, no mechanism yet** | B13 to C25 | Every item rests on the design discussion. Read the modules named in each Approach before building; an item may end in a redesign of its seam. All economy numbers are TUNE. |

## What the data actually ships

What the design leans on, cited from the repo's docs (not re-checked against code in the planning
session):

- **Prices.** Airframe costs ($1,870 Balmoral to $6,800 Hoplite), gun costs per calibre for wing
  and turret mounts, $410 and 480 lb per hardpoint, armour at $20 per five units: the decode in
  [`org/hangar.md`](org/hangar.md).
- **The saved-plane record** keeps four armour zone dwords (nose, tail, left wing, right wing),
  which is what lets per-zone damage persist: [`org/hangar.md`](org/hangar.md) and
  [`formats/paint.md`](formats/paint.md) "Saved custom planes". `CustomPlaneDef` is the remake's
  pure model of that record.
- **Stock loadouts** of the 11 planes: `CSVM/data/stock_loadouts.json`,
  [`formats/loadouts.md`](formats/loadouts.md).
- **Session building from a description:** `InstantActionDef` and its three producers
  (`src/Mech3/InstantAction.cs`).
- **Site sources** for the catalogue: AI nets (`src/Mech3/AiNets.cs`), landing approaches
  (`src/Mech3/LandingApproaches.cs`), spawn tables (`src/Flight/Modes/SpawnPoints.cs`), enemy
  generators (`src/Mech3/EnemyGenerators.cs`), mission targets
  (`src/Flight/Weapons/MissionTargets.cs`), the world query (`IWorldQuery`).
- **Out-of-mission flow:** `CampaignFlow` and its `ICampaignPage` mount point
  (`src/UI/Campaign/CampaignFlow.cs`), the flight check and ammo selection pages.

**Phase 1 flies on Hawaii (`C3`)**, the design doc's easiest region. `SiteCatalogueTests` pins
what each chapter harvests over its campaign missions. `C3` gives 16 routes, 122 ground candidates,
5 mission starts and 6 zeppelin starts. Most of `C3` is sea, so B13's land and slope checks decide
how many ground candidates survive.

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

### Wave A, the engine-free career core

1. ☑ `Career` namespace, `CareerState` and the versioned save
2. ☑ Calendar and ledger, with the weekly bill and the debt
3. ☑ Plane instances: zone condition, damaged parts, repair cost and days
4. ☑ The hold and the port's ammunition shelf
5. ☑ Contracts and the seeded board (patrol, strike, threat rating, fee, expiry)

### Wave B, the sortie seam

11. ☑ The site catalogue for the phase 1 chapter
12. ☑ `MissionSpec` and the generator for patrol and strike
13. ☑ The ground-target placer and the first prefabs
14. ☑ The session builds a sortie from a `MissionSpec` (`--career-seed=`)
15. ☑ `SortieResult`: what the sortie reports back

### Wave C, the screens and the loop

21. ☑ Career start, save slots and the main menu entry
22. ☑ The bridge, contract board and ledger pages
23. ☑ Flight check and briefing over the career, loading from the hold
24. ☑ Debrief, the bill and the hangar's repair
25. ☑ The economy simulation and the first tune pass

## Dependency and parallelism notes

A1 blocks everything. A2 to A5 depend only on A1 and can run in parallel, each owning its own new
file under the `Career` namespace. B11 is independent of Wave A and can start at once. B12 needs A5
and B11; B13 needs B11; B14 needs B12 and B13; B15 needs B14 and A3/A4 (it writes into them). Wave
C needs the Wave A types; C21 and C22 can start once A1 to A5 land, C23 and C24 need B14 and B15.
C25 needs everything. File contention: C22, C23 and C24 all add pages to the campaign flow's
stack; do not run them in parallel worktrees. <TODO: name the shared files once C21 has chosen
where the career's pages mount.>

---

# Wave A, the engine-free career core

## A1 ☑ `Career` namespace, `CareerState` and the versioned save

**Landed.** `Session.Career` namespace (inside the `Session` family, so the family-order test needed no new row). `CareerState` holds name, seed, day, ledger, planes, hold, shelf, board and the active contract; `CareerStore` writes one file per career at `user://Careers/<name>.json`, copies the previous file to `<name>.json.bak` before each save, and loads from the backup when the file does not read. Plane builds nest `CustomPlaneStore`'s JSON. Starting planes' builds come from the caller (C21), so Wave A reads no game data.

**Verified.** `CareerTests`: exact round-trip through a store and a second store instance, backup fallback on a damaged file, refusal of another version and of malformed text, delete removes both files.

**Original approach (kept for reference).**

**Goal.** A career's whole state is one engine-free object that round-trips through a JSON save at
`user://career/<name>.json`, with a version field and a backup written before each overwrite.

**Evidence (confidence: lead-only).** The design doc's data model sketch: `CareerState` holds the
calendar day, ledger, hangar, hold, the open contracts and the options; nothing in flight reads it.
The repo's existing stores (`ScoreStore`, campaign profiles) write under `user://`.

**Approach.** New namespace `Career` beside `Session`, engine-free so a unit test can drive it
without Godot. `CareerState` plus a store class that reads and writes it with an explicit version
and a backup. Phase 1 holds only the fields the plan needs (calendar, ledger, planes, hold,
contracts, starting options); later phases add theirs. <TODO: where in the namespace family order
`Career` ranks (see `docs/architecture.md`), and whether `Session` or `UI.Campaign` may depend on
it.> <TODO: whether the store reuses an existing JSON helper or the campaign profile's save path.>

**Model recommendation.** <TODO>

**Verify.** <TODO: unit tests: a state round-trips byte-stable; an older version loads or is refused
cleanly; a failed write leaves the backup readable.>

**⚠ Traps.** Every formatted number uses `CultureInfo.InvariantCulture` (coding conventions), or a
German-locale save will not load on another machine.

## A2 ☑ Calendar and ledger, with the weekly bill and the debt

**Landed.** `Ledger` (cash, debt, entries by day and category) and the calendar inside `CareerState` (`Day`, `Week`, `NextPayday`, `AdvanceDays`). A payday charges wages, upkeep, then interest and the instalment. A bill cash cannot cover becomes debt as arrears; cash never goes negative; seizure is deferred. All numbers live in the `CareerTunes` class (decision 12), with a JSON override possible later.

**Verified.** `CareerTests`: the first payday's figures by hand (cash 3,600, debt 24,500), and a broke payday's arrears plus interest.

**Original approach (kept for reference).**

**Goal.** Days advance by explicit actions (repair, rest); every seventh day the ledger charges
wages, upkeep and the debt instalment with interest, and every entry is listed by day and category.

**Evidence (confidence: lead-only).** Design doc "Time and money" and "Economy tunes": starting cash
$6,000, debt $25,000 at $1,000 a week with 2 % weekly interest, upkeep $500 a week, pilot wages
$150 to $900 by skill. All TUNE.

**Approach.** `Calendar` (day count, the next payday) and `Ledger` (entries, balance, debt, the
weekly bill computed from the state). Phase 1 has no fuel (no travel) and no mooring fee (one port).
Tunes live in one data file, not in code. <TODO: the tunes file's path and shape under
`CSVM/data/`.> <TODO: what phase 1 does when cash goes below zero: the design doc's bankruptcy rule
(seizure above a debt limit) is in scope or deferred.>

**Model recommendation.** <TODO>

**Verify.** <TODO: unit tests over the weekly bill and the interest, including a payday crossed by
a multi-day repair.>

**⚠ Traps.** <TODO>

## A3 ☑ Plane instances: zone condition, damaged parts, repair cost and days

**Landed.** `PlaneInstance` wraps an unchanged `CustomPlaneDef` and adds per-zone armour units lost (wings independent), damaged parts (four gun slots, the engine), sorties and kills. Repair is one action for the whole plane (decision 13): `QuoteRepair` charges $5 a unit and half of a part's hangar price, `CareerState.Repair` pays and passes the days. What a damaged part does in flight (decision 14: a damaged gun cannot fire, a damaged engine loses some top speed) is applied on the flight side in B14/B15.

**Verified.** `CareerTests`: the starting wear, a repair quote by hand, a paid repair clearing the damage and passing two days, damage clamped to the zone.

**Original approach (kept for reference).**

**Goal.** Each owned plane is an instance carrying its `CustomPlaneDef` record, the condition of its
four armour zones and a set of damaged parts, and the repair of each has a price and a number of
days.

**Evidence (confidence: lead-only).** Decision 4 (zones and parts, no wear). The saved-plane record's
four zone dwords ([`org/hangar.md`](org/hangar.md)). Repair tune: $5 per armour unit restored, half
the part price for a damaged part.

**Approach.** `PlaneInstance` wraps `CustomPlaneDef` (do not change the record's shape) and adds the
career fields. A damaged gun or engine is marked, not removed. Prices come from the decoded tables
the hangar already uses. <TODO: what a damaged part does in flight in phase 1 (a dead gun group, a
power cut on the engine, or nothing until a later phase).> <TODO: how many repair days per unit,
and whether repair is one action for the whole plane or per zone.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The original's ARMOR tab moves both wings together, but the record keeps four dwords
and the mission side damages one wing at a time ([`org/hangar.md`](org/hangar.md)); the instance
must keep the wings independent.

## A4 ☑ The hold and the port's ammunition shelf

**Landed.** `Hold` counts gun rounds per calibre and kind (decision 15) and rockets per `wep_*` id. `PortShelf` sells no slug (decision 42), and sells specialist rounds and rockets from a weekly stock rolled from the career's seed; rounds sell in lots of a hundred. Phase 1 sells ammunition only.

**Verified.** `CareerTests`: slug never stocked or sold, a specialist purchase limited by stock, a purchase cash cannot cover changing nothing, the restock pure in seed and week.

**Original approach (kept for reference).**

**Goal.** Ammunition and rockets are stock in the hold. The phase 1 port sells specialist rounds and rockets from a weekly stock.

**Evidence (confidence: lead-only).** Decision 5. Ammunition kinds `slug`, `dumdum`, `ap`,
`magnesium` ([`formats/loadouts.md`](formats/loadouts.md)); rocket ids under `wep_04` to `wep_15`
([`formats/weapons.md`](formats/weapons.md)). Price tune: AP and magnesium three times slug,
rockets $40 to $250 each.

**Approach.** `Hold` (counts per ammunition kind and calibre, per rocket id) and `PortShelf` (stock
and prices, refreshed on the weekly payday from a seed). Phase 1 sells ammunition only; the full
market for planes and parts is phase 2. <TODO: whether rounds are counted per calibre and kind, or
per gun group's magazine as `FireControl` counts them.> <TODO: what phase 1 sells besides
ammunition, if anything (armour for repairs counts as repair, not stock).>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## A5 ☑ Contracts and the seeded board (patrol, strike, threat rating, fee, expiry)

**Landed.** `Contract` and `ContractBoard`: five slots, expired offers drop daily and empty slots refill (decision 16), offers last 3 to 7 days. Threat is the lower of two draws above the threat floor; the fee is a draw in the threat's band; employers are kinds only (decision 17). Draws key on the offer's id, so ids and offers replay exactly. `CareerState.Accept` takes one contract at a time.

**Verified.** `CareerTests`: two careers with one seed show identical boards after 20 days, fees inside their bands, the threat floor holding at 4, one active contract at a time.

**Original approach (kept for reference).**

**Goal.** The port's board offers a few contracts, each a patrol or a strike with a threat rating
of one to five skulls, a fee and an expiry in days, all derived from the career's seed and the day.

**Evidence (confidence: lead-only).** Design doc "Contracts" and "Economy tunes": one skull $1,500
to $2,500, five skulls $10,000 to $16,000; the region's threat floor sets the lowest rating offered.
Phase 1 has no negotiation, so a contract's terms are fixed.

**Approach.** `Contract` (employer, job type, seed, threat rating, fee, expiry) and a board generator
seeded per day. Expired contracts drop at day change; an accepted one leaves the board. <TODO: the
board's size, refresh rule and how many contracts per threat rating.> <TODO: employers in phase 1:
named placeholders or the chapter's militias (`MilitiaPaint`).>

**Model recommendation.** <TODO>

**Verify.** <TODO: unit tests: the same seed and day give the same board; the threat floor holds.>

**⚠ Traps.** <TODO>

# Wave B, the sortie seam

## B11 ☑ The site catalogue for the phase 1 chapter

**Landed.** `SiteCatalogue` in `Session.Career`. `Build` takes already-read nets, spawns and zeppelin starts; `Harvest` reads them from a chapter scope (`AiNets.Load`) and each mission scope (`SpawnPoints.LoadPlayerInit`, `Zeppelins.Load`), a missing file adding nothing. Routes are the fixed nets (a trailer-carried net is dropped: its points are offsets around a moving target), with their edge length. Ground candidates are the fixed nets' points, x and z only, one per 400 m cell. Terrain tags are not stored (decision 21): the placer checks sea, land and slope in the built world. Built at runtime, never committed (decision 20). The catalogue is chapter-agnostic, so which chapter phase 1 uses is still open; the synthetic data tree ships no nets, so per-chapter counts need the install.

**Verified.** `SiteCatalogueTests` over the committed `ainets` and `zeppelins` fixtures and a temp mission scope: trailer nets dropped (5, 11, 13 out; 7 and 9 kept), route lengths by hand, one candidate per cell, ground-plane queries ignoring height, a mission's start and zeppelins harvested, empty scopes giving an empty catalogue.

**Original approach (kept for reference).**

**Goal.** One chapter has a catalogue of tagged sites (`airfield`, `rail`, `canyon`, `city`,
`open_sea`, `dock` and so on) that the generator can ask for by tag inside an area.

**Evidence (confidence: lead-only).** Design doc "Procedural mission generation" step 1: sites are
harvested from data the remake already reads (AI nets, landing approaches, spawn tables, danger
zones, destructibles, open water).

**Approach.** Harvest once per chapter, engine-free where the sources are, and cache it. <TODO: the
chapter (see "What the data actually ships").> <TODO: harvested at build time into a committed
file, or at run time from the install; a committed file must hold positions only, never asset
data.> <TODO: the tag list and the rule that assigns each tag.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The repo never commits game assets. A committed catalogue may hold coordinates and tags
derived from the install, but nothing that reproduces world data in bulk; check against the hard
rule in PROJECT_CONTEXT.md before choosing the build-time option.

## B12 ☑ `MissionSpec` and the generator for patrol and strike

**Landed.** `MissionSpec` (plain data: centre, the flight's start and heading, wingman seats capped at three, enemy flights with airframe, skill tier, position, heading, route, wave and value, ground targets as prefab id and ground point, objectives, the reserve trigger) and `MissionGenerator`. Every draw comes from the contract's seed. Budget is threat times $10,000; an enemy's value is its airframe, middle engine and stock armour at the decoded hangar prices times a skill factor (decision 22), guns left out because the stock fit is data the session reads. Airframes are drawn by the decoded availability column; skill rises with threat. The first wave always gets one plane; a third of the air budget is the reserve (decision 23). Patrol: a fixed route, the first wave on its points, primary "destroy the first wave", secondary "destroy the reserve", reserve after 120 s. Strike: a cluster of two to five ground candidates as `fuel_depot`/`supply_dump` targets, 30 % of the budget as flak batteries (at most four) 200 m off them, defenders on an 800 m ring, primary "destroy the targets", secondary "destroy the first wave", reserve on the first target destroyed. Null when the catalogue lacks routes or candidates. `GroundCandidate` gained the route's altitude so a strike's defenders start at flying height. All numbers are TUNE, to be balanced in C25.

**Verified.** `MissionGeneratorTests` over a hand-built catalogue: one contract one spec, the budget never overrun except by a first wave's single guaranteed plane (200 seeds by 5 threats by both jobs), threat 5 fielding over twice threat 1's mean, a patrol's first wave on its route's points, a strike's targets and flak counts by hand, the flight starting 3,000 m out facing the centre in the spawn heading convention, wingman seats capped, an empty catalogue yielding no spec, a Warhawk's value by hand.

**Original approach (kept for reference).**

**Goal.** Given a contract and the site catalogue, the generator returns a `MissionSpec`: the world,
the area, the player's spawn, the enemies bought against the opposition budget, the placed targets
and the objectives. The same seed always returns the same spec.

**Evidence (confidence: lead-only).** Design doc steps 2, 3 and 5: job templates with roles; the
threat rating becomes an opposition budget in the same currency as the player's force; objectives
are primary (paid) and secondary (paid extra). Modifiers (step 4) are phase 4.

**Approach.** Engine-free generator, unit-tested on a hand-authored site catalogue. Patrol: a route
of waypoints over an AI net leg with enemy groups along it. Strike: two to five target sites and a
flak ring. Enemies come from the employer's enemy's roster with its paint. <TODO: how an enemy
plane is valued for the budget (airframe cost plus guns, or a separate tune table).> <TODO: whether
phase 1 has reinforcement waves through the enemy generators, or a fixed spawn only.> The spec carries up to three wingman seats, one per fit pilot with a fit
plane (decision 19); the starting gang fills one.

**Model recommendation.** <TODO>

**Verify.** Unit tests assert on the spec, not on pixels (design doc "Determinism"). <TODO: the
specific assertions: budget spent within a margin, every required role filled, seed stability.>

**⚠ Traps.** <TODO>

## B13 ☑ The ground-target placer and the first prefabs

**Landed (the rules).** `GroundPlacer` and `IGroundProbe` in `Session.Career`. Targets are placed before flak. A spot must be land at its centre and at eight points on its footprint's edge, rise no more than an 8° slope across the footprint, be clear of the original's nodes (`IGroundProbe.Occupied`) and of targets already placed; a failing spot is searched outward in 50 m rings up to 1,000 m, and a target with no spot is dropped. The height is the lowest sample. `PlacementResult.NoTargets` tells the caller a strike lost every target. Footprints (dump 19 m and flak 13 m, the half-diagonals of `unit31` and `aagun01`), slope and shift are TUNE in `CareerTunes`. Hawaii's land candidates sit on hillsides (median slope about 23 degrees), so the 1,000 m search is what finds flat ground; 50 threat 3 strikes keep every target with it, against 37 losing one at 300 m. The clearance from AI net flight volumes the original approach named was left out: ground candidates already lie under the nets, and a ground target does not reach flight altitude.

**Verified.** `GroundPlacerTests` over a hand-made ground: flat land keeps the requested point, water moves a target to the nearest land, all water or off the world drops it, the slope limit refuses 27° and accepts 6° with the lowest sample as the height, an original node pushes a target aside, two targets on one point stand apart, targets go before flak, yaw is pure in the seed.

**Landed (the probe).** `WorldGroundProbe` answers `IGroundProbe` with rays straight down through `IWorldQuery`. A hit is water by the struck collider's surface id, as a splash reads it. It is ground when its mesh is one the build kept out of the shadow maps (`SceneBuilder.ShadowlessMeshes`, the repo's own terrain test: water sheets and ground tiles with no building wall). Any other hit at the centre or on the half- and full-radius circles is an original node, so the spot is occupied. Placement needs no ocean mask, which only the wave ocean bakes.

**Decided (the prefabs).** Every Hawaii model fit for a target (the AA guns `aagun*`, the camp buildings `unit*` and `u_camp*`, the trucks) is placed world content, not a library root (`SiteCatalogueTests` pins it), so `SurfaceVehicleRuntime.Spawn`'s path refuses them. The user chose to **copy** them at the placer's spots, leaving the world as the original built it, over moving existing ones or striking only the world's own. Hawaii has no destructible fuel tank (its spare `fueltank` has no damage definition, and C1's tanks are another chapter's), so the user dropped `fuel_depot` for phase 1: strikes place supply dumps under flak. In the long run the generated worlds need a remake-owned set of placeable models that is not chapter-specific (the user's direction); the prefab ids stay the seam, so that set replaces the copies without touching the generator or the placer.

**Verified (the copy).** The `career-target-copy` suite copies the camp building `unit31` and the AA gun `aagun01` with `SceneBuilder.BuildSubtree`, adds each to the world and indexes it through `AnimRuntime.IndexSpawnedCopy`, the surface-vehicle spawn's path. Each copy gets its own damage pool at its definition's health (60 and 30 HP), dies through its own death sequence to its destroyed pose, and leaves the original's pool at full health and its healthy pose untouched. The copied gun becomes a live emplacement through `TurretEmplacementRuntime.Adopt`, which builds only the sites on the new subtree (`TurretController.BuildEmplacements`' `under` filter) and registers them with the pool. It stands on the copy, is alive while the copy is, dies with it, and starts dormant like every shipped AA gun, so the sortie wakes it. The camp building adopts none.

**Closed in B14.** `unit31` reads as a supply dump at the controls; the placement tunes moved to the measured footprints and a 1,000 m search (B14 "Landed (land only)").

**Original approach (kept for reference).**

**Goal.** A strike's targets are placed into the original world as prefabs of install models, each
checked against the built world, so nothing floats, buries itself or overlaps an original node.

**Evidence (confidence: lead-only).** Design doc "Added ground targets": the placer samples the
ground through the world query, refuses slopes above a limit, keeps a clearance from original nodes
and AI net flight volumes, and drops an object that fails. Prefabs are small authored layouts in
remake data naming install models.

**Approach.** A pure placement rule over `IWorldQuery` (`Ray` for ground height, `Overlaps` for
clearance), and a prefab data file. Phase 1 ships two or three prefabs (a fuel depot, a flak
battery). <TODO: which install models the prefabs name, and which reader loads a mission entity or
destructible outside the mission that authored it.> <TODO: the slope limit and clearance distances
(TUNE).>

**Model recommendation.** <TODO>

**Verify.** <TODO: a targeted capture of each prefab on the phase 1 chapter, plus the 8-chapter
freecam regression unchanged (the placer only runs in a career sortie).>

**⚠ Traps.** Decision 7: placement must never reach a campaign or Instant Action session. A placed
destructible needs its full damage and destroy choreography, not a static mesh.

## B14 ☑ The session builds a sortie from a `MissionSpec` (`--career-seed=`)

**Landed.** `CareerDirector` and `CareerBriefing` in `Session.Career`. `SessionSpec` carries the sortie as plain values (`CareerSortieSpec`, since Spec ranks below Session) or the `--career-seed=` seed; `ContractBoard.FirstOffer` rolls the flag's contract; `GameData.LoadMissionZrdr` reads the other missions for the harvest. The captain starts at the spec's start; wingmen fly their seats' gang planes (B15) on the formation escort; enemies take Normal difficulty for Rookie and Regular, Hard for Veteran, Hardest for Ace, with attack ratings 3, 5, 7 and 9. Supply dumps copy `unit31`, which reads as a destroyable dump at the controls, and flak copies `aagun01`, each in a holder of its own, adopted, woken and on the enemy team. Flak does not count toward "every target" or the reserve trigger. The supply dumps ride every pane's Enemy cycle as enemy objective sites, labelled "Supply Dump" under the original's red "Destroy" category (#418 makes that category an enum), and leave it once destroyed; plants within 5 m of a target's footprint are cleared through the crater cull, clutter and canopy crowns alike; the HUD counts the dumps left and posts SORTIE COMPLETE or SORTIE FAILED at the end. A strike's fighters stay a paid secondary with their HUD lines (the user's call), worded as fighters, not waves. Every human seat flies the campaign's no-respawn rule. The flight check's FLY MISSION emits `CareerSortieExit`; the `Launcher` seats the order's gang planes through `CareerDirector.SortieOf(order, career)` and an ended menu sortie lands on the career debrief (C24). A career sortie's pause menu offers Restart, which throws the attempt away: the session is rebuilt from the same spec with nothing applied and the contract still taken, as a game killed mid-flight leaves it (the user's ruling). Quit is a failure.

**Verified.** `CareerSortieTests`: the flag's parse and contract, a menu sortie's values through the spec, `FromMenu` and `FromCampaign` dropping a command-line seed, the briefing text of a strike and a patrol. The `career-sortie` suite on C3: the captain within 1 m of the spec start on its heading, every enemy spawned with the reserve inert, a strike's three target copies with their own pools and their flak adopted, awake and on team 2, the reserve held until the first target dies, every enemy and target down ending the sortie with every objective met; a patrol's reserve released after 120 s, the captain down ending it with the primary not met. At the controls the user flew a strike (seed 70) to its end, its dumps marked and cycled, and a patrol, both as expected.

**Landed (land only).** 73 of Hawaii's 122 ground candidates are sea. `CareerLandSites` reads the committed `CSVM/data/career_land_sites.json` (the user's choice over generating after the world loads or snapping to the shore), and the director filters the catalogue through it before generating, so the briefing before a flight matches what flies. The `career-land-sites` suite measures the 49 land candidates with `WorldGroundProbe`, fails if the file drifts, and stands 50 strikes through the placer with none losing a target.

**At the controls.** Restart and Quit behave as ruled, and a target moved up to 1 km from its contract point reads right.

**Decided.** A `CareerDirector` sits beside `InstantActionDirector` as one more nullable director on `GameSession`, since an `InstantActionDef` forces four waves, authored spawn points and the chapter's first net. The world is the chapter's Instant Action folder (`C3/IA1`), so no campaign script runs. The session generates the spec itself from a contract and the wingman count, harvesting the site catalogue from the chapter's campaign missions, so the menu and `--career-seed=<n>` share one path. The flag rolls the first offer of a board seeded with `n`. Enemies spawn through `FlightRoster.SpawnAi` at their spec positions; a patrol route becomes an AI net built from the route's points; the reserve is built inert and released by its trigger. Targets are copied after the emplacements, placed through `WorldGroundProbe`, and their flak guns adopted and woken. The generator also writes a briefing text from the spec, in the campaign briefing's manner (the user's suggestion). The sortie ends when every objective is resolved, the captain is down, or the player quits it through the pause menu, which is a failure (nothing paid, damage and fired stock still count). From phase 3, when the gang's zeppelin is in the sky, docking at it once the primary is met ends the sortie too.

**Goal.** A `MissionSpec` launches a playable sortie, and `--career-seed=<seed>` builds and flies
one from the command line without a career save.

**Evidence (confidence: lead-only).** Design doc: the session builds a spec the way it builds
Instant Action from an `InstantActionDef`; nothing in flight reads `CareerState`.

**Approach.** Extend or sit beside the `InstantActionDef` producers so the session takes a spec.
<TODO: whether `InstantActionDef` can carry targets, objectives and enemy groups, or a new
definition type is needed (read `src/Mech3/InstantAction.cs` and its consumers first).> <TODO: how
objectives from a spec reach the existing objective and HUD message systems.> <TODO: where the
`--career-seed=` flag is parsed and its `docs/cli.md` bullet.>

**Model recommendation.** <TODO>

**Verify.** <TODO: a scripted `--career-seed=` run through `RunProbe.ps1`, the same seed twice
giving the same spawn and targets; a `tier:ci` suite if the synthetic data tree can host it.>

**⚠ Traps.** Every scripted Godot launch goes through `RunProbe.ps1`, never the executable directly.

## B15 ☑ `SortieResult`: what the sortie reports back

**Landed (the career side).** `SortieResult` (primary met, secondaries met, a `PlaneReport` per gang plane: zone damage, parts hit, crash, kills, rounds and rockets fired), `SortieOutcome`, and `CareerState.CompleteSortie`. A met primary pays the fee plus 25 % per secondary, an unmet one nothing (decision 25). A crashed plane becomes a wreck through `PlaneInstance.Wreck` (decision 24). Fired stock leaves the hold, clamped to what it held. The contract closes and the sortie takes one day. A sortie that ends early reports only what was met before it ended.

**Verified.** `SortieResultTests`: pay for primary met with none and two secondaries and for primary unmet, damage, parts and kills landing on the right plane, a wreck's zones and parts, fired stock clamped to the hold, a sortie with no contract refused.

**Landed (the session side).** `CareerSortieSpec` carries the seats as `CareerSeatSpec` (gang plane index, build, zone damage, damaged parts, loaded fit); `CareerDirector.SeatOf` builds one from a `PlaneInstance`. Seat 0 is the captain; the rest fly as wingmen through `AiSpawn.Build` (the build's engine, guns, pylons, livery and the person's zoned damage ledger), and fewer seats fly fewer wingmen. `--career-seed=` seats a fresh gang (`FreshGangSeats`: each starting plane that can fly, slug in the guns, no rockets, since a new hold has none; decision 36). `Begin` puts each seat's carried armour loss and parts on its aircraft. Every ending fills a `SortieResult`: every objective resolved, the captain down, and a pause-menu quit (`GameSession.LeaveFlight`), which meets nothing while damage and fired stock still count. Per plane, armour lost is the zone pools at `Begin` less at the end; parts hit are the parts damaged this sortie; a crash is the aircraft's `Downed`; kills are enemy `Downed` events credited to its shooter id; rounds and rockets fired are each gun's and pylon's load at `Begin` less what is left, a gun line read off its `wep_30` to `wep_73` id (`AmmoLine.OfWeapon`). The result also carries the captain's cannon rounds fired and hit (`GunShots`, `GunHits`), the projectile pool's counters with the captain made a scored shooter at `Begin`. The result rides `SortieEnding.Result` to the Launcher's `CareerSortieEnded`, logs as `career: result` lines, and is applied to the open career at once (C24). Decision 14 in flight, career sorties only: nothing in flight damaged a gun or an engine before this, the `engine` flag on a zone was recorded only. Now a zone whose structure a hit reaches damages the parts it holds: the engine in the zone the vehicle def flags `engine`, a gun in each zone one of its muzzles sits in (within `CareerTunes.FuselageHalfWidth` of the centreline the nose, else its wing). A breach silences the muzzles in that zone (decision 43): a pair with one muzzle in each wing fires on from the other wing, and a gun whose last muzzle is breached, or one carried damaged, has its rounds go to zero, so it cannot fire and its rounds return to the hold. A damaged engine sets `FlightModel.ThrustScale` to `CareerTunes.DamagedEngineThrust` (0.85), the same thrust scalar the hangar's engine pick moves; on the Warhawk and on the Devastator that costs 6.1 % of the level top speed. `CareerState.Starter` (from the menu's `CareerFeature`) and `CustomPlaneBuild.LoadStockWeapons` (from `HangarFeature`) moved down so the session can build a gang.

**Verified.** `CareerSortieTests`: a seed seats a fresh gang with the captain in its first plane, its wear, slug and no rockets; fewer seats fly fewer wingmen; a seat carries its plane's damage; gun weapon ids map to stock lines. The `career-sortie` suite on C3: every seat in its gang plane with its bought armour less the carried wear; the strike's win carries a result with the primary met, the captain's 25-round burst and one kill; the patrol's captain down reports the captain crashed and the primary unmet; a wingman's carried damaged gun cannot fire while its others can and its carried engine runs at 0.85 thrust; the captain's breached zones leave none of its guns able to fire and its top speed lower, while no enemy loses thrust; a pause-menu quit ends the sortie unmet with the captain's damage reported and the wingman's carried parts not counted as hit.

**Known limits.** A damaged engine at 0.85 thrust went unnoticed at the controls; `CareerTunes.DamagedEngineThrust` is the user's to retune. A carried damaged engine cannot reach a sortie, since `PlaneInstance.CanFly` grounds it; only a mid-sortie engine hit flies slower. A carried turret gunner's rounds are not counted. A second splitscreen human flies outside the gang. A mod plane's build flies as a wingman on its stock parent's node. The far-field AI plant holds `fd_speed`, so a wingman beyond it ignores a damaged engine.

**Original approach (kept for reference).**

**Goal.** When a sortie ends, the session returns objectives met, rounds and rockets fired per plane,
zone damage and damaged parts per plane, crashes and kills, and the career applies them to the hold
and the plane instances.

**Evidence (confidence: lead-only).** Design doc data model sketch. `FireControl` already draws
ammunition down; the airframe already keeps armour and health per zone.

**Approach.** The session fills a plain record; the career applies it in one engine-free step that
a unit test can drive. A crashed captain ends the sortie (decision 6). <TODO: what a crashed plane
costs in phase 1: written off, or recovered as a wreck needing heavy repair.> <TODO: where the
session knows a sortie has ended, for a win, a loss and a quit.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

# Wave C, the screens and the loop

## C21 ☑ Career start, save slots and the main menu entry

**Landed (first pass).** `CareerFeature` in `CSVM.UI.Menu` (engine-free: saved gangs, the one open, the name rule, start, open, delete, every career action saved at once), wired in `ProcessMenu` over `user://Careers/` and in `MenuSuiteHost` over a temp store. `OriginalCareerScreen`, a module of the Original shell drawn on the scrapbook (decision 30), with a CAREER door under JOIN BOARD. The gang roster lists saved gangs and takes a typed name (decision 31); START is enabled only for a name `NameRefusal` accepts. `OriginalHangarScreen.Owns` was bounded to the hangar's own screens: it claimed every screen after `PlaneName`, which caught the new career screens.

**Verified.** `CareerFeatureTests`, `OriginalCareerTests` (the door, a typed name onto the bridge, a saved gang continuing) and `OriginalCoverageTests` with six career journeys, by pointer, keyboard and pad. At the controls the roster, the text box and the palette work. The career pages are temporary until later phases bring the systems their own screens need, so their look is judged good enough for now, not final.

**Original approach (kept for reference).**

**Goal.** The main menu offers Career; the player can start a new career (a name and the starting
options phase 1 supports), continue one, or delete one.

**Evidence (confidence: lead-only).** Decision 8 (modern presentation only, logic UI-free). Design
doc "Career options".

**Approach.** New pages mounted in the campaign flow's stack, drawn by the modern presentation.
<TODO: where the career's pages mount, and whether `CampaignFlow` is shared or the career gets its
own flow over the same `ICampaignPage` seam.> <TODO: which options phase 1 exposes (economy level
only, or none).>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** The modern presentation will be replaced; keep every career operation callable without
a page, so the replacement draws the same state.

## C22 ☑ The bridge, contract board, port and ledger pages

**Landed (first pass).** The bridge (day, week, cash, debt, next payday, the contract taken, each plane ready, damaged or grounded; CONTRACTS, HANGAR, PORT, LEDGER, WAIT A DAY, SCUTTLE with a confirm, MAIN MENU), the contract board (offers as rows, a press takes one, ABANDON, FLY disabled until B14), the port and the ledger (the last fourteen entries and this week's in and out), all in `OriginalCareerScreen`. The port is `PortShelf` on a page: gun rounds on the left (the week's specialist lots in the calibres the gang's planes mount; slug is never sold, decision 42), the week's rockets on the right, named with the Ammo Selection dropdown's words. A press buys one lot of a hundred rounds or one rocket into the hold, and a line the cash cannot cover is disabled. The shelf stocks only the rockets that dropdown offers, so never the incendiary `wep_04`. `--menu=career[:page]` shoots each page over a scratch store.

**Verified.** `OriginalCareerTests`: the bridge reaching every page and back, waiting a day, taking and abandoning a contract with the offers disabled meanwhile, a paid specialist lot and a paid rocket bought at the port, and no slug offered, scuttling only after the confirm. The pages were shot through the aid and read, and the user judged the layout good enough for phase 1.

**Original approach (kept for reference).**

**Goal.** The bridge shows the date, cash, debt, next payday and the way to every other page; the
contract board lists the offers; the ledger lists the entries by week.

**Evidence (confidence: lead-only).** Design doc "Screens".

**Approach.** Modern-presentation pages over the Wave A state. <TODO: layout and art; the design doc
reuses the campaign board's parchment and plaques where it fits.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## C23 ☑ Flight check and briefing over the career, loading from the hold

**Landed (the menu half).** FLY on the contract board is live once a contract is taken and a plane can fly. It opens three pages in `OriginalCareerScreen`, drawn by `CampaignBoards` with the original briefing, flight check and ammo selection chrome (`UI/Campaign/CareerSortiePages.cs`). The campaign's own pages are bound to a profile, so these are new `ICampaignPage`s on the same boards. The menu generates the sortie as the session does: it harvests C3's sites from the campaign missions' readers (no world), filters them through the committed land file and calls `MissionGenerator`. The briefing (decision 34) draws a C3 map sheet whole, `CareerBriefing`'s text on the parchment, a numbered pin on each strike target or each of a patrol's first wave, and the ownship icon on the start, in their final state. Pins go through the pause screen's decoded world window for that sheet (`docs/org/pause-screen.md`), moved so the crop's corner stands at the origin; every C3 dialog's pause flags land within a pixel of its briefing flags under that move. Of C3's two sheets the one showing the most marks is drawn. The flight check seats each fit plane (two crews, the page's own) and CHANGE PLANE swaps them (decision 19). Ammo selection loads from the hold: slug is always offered without limit (decision 42); a specialist round or rocket is greyed unless the hold covers its full load after the seats before it (decision 36). The last FLY MISSION builds a `SortieOrder` (`Session/Career/SortieOrder.cs`: the contract, and per seat the plane index and a `GunLoad` per gun group and `RocketLoad` per pylon) and leaves with it on `CareerSortieExit.Order`. Nothing is drawn from the hold at FLY: the debrief takes what was fired (B15). `--menu=career:briefing`, `:flightcheck` and `:ammo` shoot the pages.

**Verified.** `SortieOrderTests` (a full slug load from an empty hold, a specialist refused one round short of a full load, two seats never claiming past the hold, a rocket only as a full rack on a pylon the plane has, grounded, repeated or five seats and no contract refused, an unknown weapon never covered). `CareerBriefingMapTests` on the install (each C3 pause flag within a pixel of its briefing flag; 40 contracts' strike targets all on the chosen sheet). `OriginalCareerTests` walks a contract through all three pages onto the exit and its order, and `OriginalCoverageTests` reaches and leaves each page by pointer, keyboard and pad. The complete battery passes on the career branch with B15, C23 and C24 merged.

**Landed (the wiring).** The `Launcher` turns the order into the session's seats: `CareerDirector.SortieOf(order, career)` gives each ordered plane its build, carried zone damage and parts, and `SeatOrder.Fit()`; the captain's launch seat flies the same fit. The career stays open on the menu's `CareerFeature` across the flight, and the launcher keeps the flown contract.

**Verified.** `OriginalCareerTests` checks that the order's seats become the spec's seats: the gang's planes, builds and damage, and the captain's fit. The `career-sortie` suite flies its strike from a scratch career's order through `SessionSpec.FromCareer`, as the launcher does. The complete battery passes on the career branch with B15, C23 and C24 merged.

**At the controls.** The three pages work, overlapping pins included. The career pages are temporary until later phases bring the systems their own screens need, so their look is judged good enough for now, not final. A patrol's eastern route points lie past the C3 sheets' windows, so those marks draw nothing. Two targets a few hundred metres apart draw overlapping pins.

**Original approach (kept for reference).**

**Goal.** Accepting a contract shows the briefing (the generated map, objectives, known threats)
and the flight check, where the player picks a plane and loads ammunition from the hold.

**Evidence (confidence: lead-only).** Decision 8: existing original-presentation pages (briefing,
flight check, ammo selection) are reused where they match. `LoadoutChoice` holds a pilot's edits to
a fit.

**Approach.** <TODO: whether the briefing page can draw a generated map at all, or the career's
briefing is a new modern page.> <TODO: how the ammo selection page is limited by the hold's
stock.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## C24 ☑ Debrief, the bill and the hangar's repair

**Landed (the hangar half).** The career hangar page: each plane as a row with its armour, damaged parts and repair quote; a press repairs it (credit rules as `CareerState.Repair`); the hold's stock beside it.

**Verified.** `OriginalCareerTests`: a worn plane repaired by a press, its row then disabled.

**Landed (the debrief half).** Applying the result: every ending, the pause-menu quit included, reaches `Launcher.EndCareerSortie` inside the session's step, which calls `CareerFeature.CompleteSortie` (pay, damage, wrecks, fired stock out of the hold, the contract closed, days passed) and saves at once. It applies only while the flown contract is still the active one, and the apply closes it, so a second delivery changes nothing; the launcher also drops the flown contract at the first ending. The debrief (decision 35) is `CareerDebriefPage` on the original scrapbook spread: the gang and job as the left page's title over the contract, the primary met or not, each secondary met and how the sortie ended; on the right the book's own results card and block (Mission Completed or Failed, Run Time, Gun Hit Ratio from the captain's cannon counters, Cash Earned, Overall Planes Downed as the gang's kills), with the career's lines above it in the block's face: fee, bonus, the rounds and rockets fired on one line per kind as the port names them (the user's choice), and each flown plane's kills, armour lost, parts hit or wreck, and its repair quote. CONTINUE, the original's strip at RETURN TO CABIN's place, returns to the bridge. `--menu=career:debrief` shoots it over a fixed strike result.

**Verified.** `CareerFeatureTests`: a result applied once and saved on a temp store, a second delivery and a contract never taken refused. `OriginalCareerTests`: a fixed result's debrief shows its title, outcome, hit ratio, run time, planes downed, fee, bonus, plane lines and repair quote, and CONTINUE lands on the bridge. `OriginalCoverageTests` reaches and leaves the debrief by pointer, keyboard and pad. The `career-sortie` suite applies the won strike's result through the feature and saves it once, and checks the pause menu offers Restart. The complete battery passes on the career branch with B15, C23 and C24 merged.

**At the controls.** The bridge, board, port, ledger, hangar and debrief work. Each plane's parts hit stand on a line of their own and a wreck's fate beside its repair quote, so no plane line wraps into the next. The career pages are temporary until later phases bring the systems their own screens need, so their look is judged good enough for now, not final. **Still open.** No kill stamps and no tabs: a kill is counted per gang plane, not per victim airframe, and a career keeps no best run. A process killed mid-flight applies nothing: the contract stays taken and that sortie's damage and fired stock are lost.

**Original approach (kept for reference).**

**Goal.** After a sortie the debrief shows objectives, kills, the fee, the ammunition used and the
damage; the hangar repairs zones and parts for money and days.

**Evidence (confidence: lead-only).** Design doc "Screens" (debrief, hangar). The custom-plane
hangar already edits armour per zone.

**Approach.** <TODO: reuse the existing debrief page or a new career debrief.> <TODO: the hangar in
phase 1 is repair only, or also refits from the hold.>

**Model recommendation.** <TODO>

**Verify.** <TODO>

**⚠ Traps.** <TODO>

## C25 ☑ The economy simulation and the first tune pass

**Landed (the simulation and the first tune).** `CSVM.Tests/CareerSimulation.cs`: a scripted gang over a real `CareerState` for 100 weeks, with an outcome model in place of flying (win odds fall as threat outruns the flight; damage, part hits and crashes rise with threat; a loss doubles the crash odds). It repairs what it can, flies on unlimited slug, and takes the best-paying contract its flight can handle. The model and the policy are the test's tunes, not the game's. `CareerSimulationTests` prints the mean curve of 20 seeds and pins its shape: mean net worth below -$5,000 at week 2 and above zero at week 24.

The design's starting tunes were far too generous (cash doubled in the first week, $490k by week 99). The chosen tune (decision 26): sorties take two days and fee bands are 75 % of the design's. Two soft-locks then showed: a gang whose planes were all wrecks with no cash to repair them, and a gang with fit planes and no cash for ammunition. Both are closed: repairs on credit for a grounded gang (decision 27, `CareerState.Repair`, `PlaneInstance.CanFly`) and free slug (decision 28). The resulting mean curve: net worth -$19,000 at the start, -$10,700 at week 2, break-even about week 7, +$42,800 at week 24, the debt cleared about week 36. All 20 seeds recover.

**Still open.** A few days were played at the controls. The economy is retuned once later phases add systems; zeppelin upgrades and the full market, the long-term money sinks, arrive in later phases, so money piles up after the first months.

**Original approach (kept for reference).**

**Goal.** A scripted gang takes random contracts for a hundred weeks, and the tunes are set so the
first two weeks are tight and a well-run gang is comfortable by the end of the region.

**Evidence (confidence: lead-only).** Design doc "Economy tunes": balance by simulation first, then
at the controls.

**Approach.** An engine-free simulation over the Wave A types with a sortie outcome model in place
of flying. <TODO: the outcome model (win odds per threat rating, ammunition and damage per sortie)
and where the simulation runs (a unit test, a script, a `--run-tests` suite).>

**Model recommendation.** <TODO>

**Verify.** <TODO: the curve's shape as the pass criterion, then a playtest at the controls.>

**⚠ Traps.** The tunes are TUNE, not fact; a number that only feels right in the simulation is
still owed a playtest.
