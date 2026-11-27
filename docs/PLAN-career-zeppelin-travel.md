# Career mode, phase 3: the zeppelin and travel

**ACTIVE PLAN** (written 2026-11-26). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers phase 3 of the career mode designed in [`career-mode.md`](career-mode.md#roadmap),
on top of phases 1 and 2 (`PLAN-career-loop.md`, `PLAN-career-wingmen-market.md`) on the career
branch `ccr-8016035e-a2d0lf`. The gang leaves Hawaii. Eight ports, one per world of the install, sit
on a strategic map drawn from nation polygons; the zeppelin travels between them for days and fuel,
each port keeping its own board, market and recruits. The zeppelin gets six upgradable modules. On a
sortie near its mooring the gang's Pandora is on the map: the captain drops from the trapeze, can
relaunch once in a spare plane, and lands on the hook to end the sortie. A trip can be ambushed,
which is a base-defence sortie. Phase 2's deferrals land too: the 60 % broker, the gunner and the
navigator, the mechanic working while travelling, and the wingmen withdrawing when the captain is
out. The career is a remake-only feature: nothing in it is a decode, and every number is a tune.

Out of scope, each in a later phase of the roadmap: the Radio room, Cargo hold and Brig modules,
the remaining job types, negotiation, prizes, capture and the radio operator (phase 4); standing,
heat, fame, rivals, events, morale, the debt collectors and the career-ending fall of the zeppelin
(phase 5); Legends, co-op guests and their relaunch, the starting-region option and Ironman (phase
6). This plan draws no `backlog` issues. Its substance is the design doc, the grilling that settled
it in one session, a read-only code survey run in that session, and a look inside the local KMZ
atlas; the survey's citations were not re-read before writing, so confirm each against the code
before building on it.

## Milestone goal

- Eight ports, one per world (C1, C1B, C1C, C2, C2B, C3, C4, C5), each with its own contract
  board, market shelf and recruit pool, restocking weekly whether or not the gang is there. Each
  port's boards fly its own world, with a threat floor rising by region.
- A strategic map page draws the nations from committed polygons, with Hawaii in an inset, and
  travels the zeppelin: days from distance, fuel per day, an ambush roll per trip.
- The zeppelin has six modules with three levels each, upgraded at shipyards for money and days;
  the hangar deck and crew quarters cap planes and crew.
- A sortie near the mooring has the gang's Pandora on the map: trapeze launch, one relaunch with a
  choice of spare plane, hook recovery ending the sortie.
- An ambush is a base-defence sortie: the Pandora and its gun deck on team 1 against raider waves.
  Losing cripples the zeppelin and costs cash, never the career.
- Gunner and navigator join the crew; a broker turns up at ports by chance and pays 60 % for
  salvage; travel days run the mechanic's queue; a downed captain's wingmen withdraw on partial pay.
- A version 2 career loads and plays on, moored at the Hawaii port.

**Phase 3 builds only on systems phase 3 has.** Heat, standing, rivals and events stay out even
where a stub would be easy: the ambush is phase 3's only trigger for a base defence, and phase 5
adds its own triggers to the same fight.

## Decisions (2026-11-26)

From the phase 3 grilling. The table is the authority when the prose contradicts it.

| # | Question | Decision |
|---|---|---|
| 1 | Scope | **The roadmap's phase 3 plus phase 2's four deferrals**: the strategic map with five regions, ports, travel days and fuel, zeppelin modules, launch and recovery, base defence; the 60 % broker, gunner and navigator, the mechanic while travelling, the wingmen's withdrawal |
| 2 | Which worlds fly | **All eight**. The user: "We could use the instant action missions for them": the site harvest reads each chapter's instant action missions as well as its campaign missions, so the thin worlds (C1B, C1C, C2B) get sites, and the briefing loads a chapter through `IA1` instead of `M01` |
| 3 | The map's art | The user: "In tmp there is a kmz file with the nation's that we could use", then **commit the polygons**: a tool script converts the KMZ atlas's North American nation polygons (lat/long) into a committed, simplified data file whose header names the source; the user takes the provenance. Supersedes phase 1's decision 33 (a trace of the Wikimedia PNG) |
| 4 | Ports | **One port per world**: eight; Northwest has three (C1, C1B, C1C), Hollywood two (C2, C2B), Hawaii, Colorado and Manhattan one each; a port's contracts fly its own world |
| 5 | Port state | **Every port remembers**: each port keeps its board, shelf and recruit pool in the save and restocks weekly whether or not the gang is moored there; stock bought out stays bought until that port's restock |
| 6 | A contract and travel | **Moored until flown**: TRAVEL is refused while a contract is accepted; fly it or abandon it first |
| 7 | Travel days | **From distance**: days = great-circle km between the ports / 800, rounded up, clamped to 1 to 6; fuel $200 a day times the engine level's factor; engine upgrades cut days |
| 8 | Difficulty by region | **The threat floor rises by region**: Hawaii 1, Northwest 1, Hollywood 2, Colorado 2, Manhattan 3, all up to 5; fees follow the skulls. Careers start in Hawaii, and a version 2 save moors there |
| 9 | The map page | **One page with a Hawaii inset**: the mainland projected from the polygons, nations filled and outlined, Hawaii in a corner box; port pins, a click shows days, fuel and threat floor, then TRAVEL; no pan or zoom |
| 10 | Modules | **Six now**: Hangar deck, Machine shop, Crew quarters, Gun deck, Gas cells, Engines; Radio room, Cargo hold and Brig come with phase 4 |
| 11 | Upgrades | **At shipyards, for days, upkeep on levels above 1**: every module starts at level 1; shipyards at Hollywood (C2), Sky Haven (C4) and Manhattan (C5); $8,000 to level 2, $20,000 to level 3, taking 5 and 10 days, during which the zeppelin cannot travel but the port's contracts still fly; upkeep adds $150 per level above 1, so a new career's bill is unchanged |
| 12 | Caps | **A hard cap on adding**: with the hangar deck full, buying an airframe or picking a salvage airframe is refused (selling one at once still works); with the quarters full, HIRE is refused; a save already over a cap keeps everything |
| 13 | The zeppelin on the sortie map | **Near the mooring only**: each port has a mooring point in its world, taken from the zeppelin positions its campaign and instant action missions author; a sortie whose objectives lie within about 6 km has the zeppelin, launches from it and can relaunch; farther sorties start in the air with no relaunch; the board shows which |
| 14 | Launch and recovery | **Trapeze drop, the hook ends it**: the captain starts on the trapeze and drops (CM19's launch hook reused), the wingmen launch from the cargo bay like AI fighters; once the objectives are met, hooking up through the approach cone ends the sortie with the hookup cutscene; ending it any other way charges a ferry fee per plane flown |
| 15 | Relaunch | **Pick the plane**: once downed with the zeppelin on the map, the relaunch unused and a fit spare plane aboard, the HUD offers the relaunch; the respawn button opens a short list of the fit spare planes and launches the pick from the trapeze; waiting about 10 s, or an injury roll of badly hurt, ends the sortie; the injury is applied after the sortie |
| 16 | What starts a base defence | **A travel ambush**: each trip rolls an ambush chance (about 15 %, rising with the destination's threat floor, cut by a navigator); a base-defence sortie on the destination's world, with no contract pay and salvage from the attackers |
| 17 | Losing a base defence | **Crippled, not lost**: a fallen hull, or the captain down with no relaunch, loses; the attackers plunder about 25 % of the cash; the gas cells are wrecked and the zeppelin travels at half speed until they are repaired at a shipyard or by the mechanic. The career-ending fall waits for phase 5's collectors and phase 6's Ironman |
| 18 | The gang's hull | **The Pandora**, the Fortune Hunters' zeppelin; where a world cannot load it, that world's own friendly or cargo zeppelin stands in |
| 19 | The broker | The user: "3. But only available by chance rolled by the weekly change": **any port can have a broker this week**, by a chance rolled at that port's weekly restock; the broker pays 60 % for salvage-marked parts in the hold; bought parts sell at 40 % everywhere |
| 20 | Gunner and navigator | **The best fit one counts**, as with the quartermaster: the gunner's skill sets the gun deck's aim (with none aboard the deck fires at skill 0); the navigator cuts trip days by 5 % per skill point (rounded, never below 1) and the ambush chance by 1 point per skill point; both join the recruit pool on the ground-crew wage band |
| 21 | Wingmen when the captain is out | **The sortie ends at once, on partial pay**: the surviving wingmen count as withdrawn (no more damage, no injury roll), and the debrief pays the objectives met so far |
| 22 | The ambush fight | **Raider waves, won when all are down**: fighters drawn like a contract's opposition at the destination's threat floor, in two waves, the second arriving when the first is half gone; gas cells lost stay lost even in a win, and slow travel until repaired |
| 23 | The map's ground | **Natural Earth under the nations**: the public-domain Natural Earth raster (Cross-blended Hypsometric Tints with Shaded Relief, 1:10m) cropped to the mainland and a Hawaii box, scaled to about 2048 px wide and committed; the nations are drawn semi-transparent over it. The projection is open (see C21) |
| 24 | The thin worlds' ports | **A1's research stands**: C1B La Push, C1C Astoria, C2B Catalina; the design's Legends table follows (CM06 at Astoria, CM14 off Catalina, CM15 in the Mojave) |
| 25 | The zeppelin page | **The port's fourth page** (AMMUNITION, MARKET, SELL, ZEPPELIN), as C22 built it |
| 26 | Friendly fire on the Pandora | **Blocked**: the captain's and the wingmen's rounds do not hurt the gang's hull; raiders do |
| 27 | Repairs on a trip | The user: "So work orders are the same, but when im at port it repairs faster, because of better facilities." **One work queue**: the mechanic works it everywhere, his hours times 1.5 in port and 2 at a shipyard port; without a mechanic the port's crew works it at the fixed yard rate in port and nothing is done on a trip. The separate yard countdown goes |
| 28 | Crew odds and the quarters | **As A5 and A4 built them**: even odds over the five ground roles; the captain counts toward the quarters cap |
| 29 | The salvage mark | **As A6 built it**, the one-live-row sale page included |
| 30 | The ferry fee | The user: "$250 dollar is too steep ... Scale with threat but make that starting fee cheaper 50$ on level 1 and increase by 50$ per level": **$50 times the contract's threat, per plane flown**; the 120 s window home and the 400 m floor stand |
| 31 | The phase 3 tunes | **Start with the values as built** (travel, fuel, ambush, module factors, cell repair, broker, the 6 km near radius); retune after the at-the-controls batch |
| 32 | Gas cells against torpedoes | Gas bags take only torpedoes (`wep_14`, 200) and `wep_28`, and a bag has 120 hp, so x1.25 and x1.5 did nothing. **Level 2 is x1.75 (210 hp, survives one torpedo); level 3 is x1.75 and self-sealing**: a damaged bag that has not burst regains hp during the fight, so spaced attacks fail. The seal's rate and delay are B15's provisional call 11 |
| 33 | The night's provisional calls | **Accepted as starting values** (every "provisional, user to confirm" in phase 3's items), to retune after the at-the-controls batch |

Two settlements were not asked, since earlier answers fix them:
- **The mechanic while travelling** is phase 2's decision 26 ("later the mechanic could work while
  we travel out of port yards"): travel days run the mechanic's queue; the yard works only in port.
- **Port names and positions** are a proposal in "What the data actually ships" below, for the user
  to review in this plan before A1 builds on them.

## ⚠ Read this before implementing anything

Nothing has been disproven yet; the table below is the confidence roll-up only.

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | B11 (the seams only), A2 (the source file) | The survey located the chapter constant, the harvest and the `M01` load; the KMZ's polygons were listed in this session. Confirm, then build. |
| **Direction sound, magnitude a judgement call** | none | |
| **Leads only, no mechanism yet** | A1, A3 to A6, B12 to D31 | Each rests on the grilling. Read the modules named in each Approach before building; an item may end in a redesign of its seam. Every economy number is TUNE. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

**⚠ The battery is near its gate.** The last complete battery ran 278.3 s against the 300 s limit.
Every suite this plan adds must be weighed, and a per-chapter run that only re-measures data goes to
the release tier (`-Release`), never into the gate; the limit is not raised.

## What the data actually ships

From this session's code survey (paths under `CSVM/src/`, not re-read before writing):

- **One world.** `CareerDirector.Chapter = "C3"` (`Session/Career/CareerDirector.cs:48`);
  `ResolveSpec` launches `<chapter>/IA1` (`:131`, `Spec/SessionSpec.cs:2623-2624`), reached from
  `Launch/Launcher.cs:274, 2162` and `Launch/GameSession.cs:360, 713`. About ten call sites read the
  constant (`CareerDirector`, `Testing/CareerSuites.cs:93-195`, `UI/Campaign/CareerSortiePages.cs:74-122`).
- **Sites.** `CareerDirector.HarvestSites` (`:236-240`) hands `SiteCatalogue.Harvest`
  (`Session/Career/SiteCatalogue.cs:92-114`) the chapter's AI nets and its campaign missions (starts
  and zeppelin records); built at runtime, never committed. `SiteCatalogue.Zeppelins` is harvested
  and read by nothing. The land filter `CSVM/data/career_land_sites.json` lists only C3 (49 points),
  read by `Session/Career/CareerLandSites.cs:82` and measured by the `career-land-sites` suite (3.18 s);
  a chapter it does not list keeps every candidate.
- **The `M01` trap.** `CareerSortiePages.cs:75` loads the chapter through mission `M01`. C1 has
  M02, M04, M05; C1B has M03; C2B has M04; every chapter has `IA1` (`Z:\CSVM\extracted\C*`).
- **Target models.** `PrefabModels` names Hawaii's `unit31` and `aagun01`
  (`CareerDirector.cs:60-64`, found by name at `:656-657`); not checked in other chapters.
- **One port, implicitly.** `CareerState` holds single `Shelf`, `Recruits` and `Board` fields
  (`Session/Career/CareerState.cs:57-62`), seeded from the career seed and the day or week
  (`:116-118, 163, 1106-1107`); `CareerStore` writes version 2 (`CareerStore.cs:23`).
  `ContractBoard.cs:96` reads the one `CareerTunes.ThreatFloor` (`CareerTunes.cs:180`).
- **The calendar.** `AdvanceDays` (`CareerState.cs:158-178`) runs day by day (board refresh, injury
  countdown, `WorkShop`, a payday every 7th day). `Payday` (`:1101-1108`) charges `WageBill`,
  `WeeklyUpkeep` 500 ("no modules", `CareerTunes.cs:128`) and `Ledger.ServiceDebt`. A sortie costs
  `SortieDays` 2 (`CareerTunes.cs:329`). `LedgerCategory` (`Ledger.cs:7-26`) has no fuel, mooring
  or travel line.
- **Zeppelins in flight.** `Flight/Airframe/ZeppelinBroadside.cs`, `ZeppelinDamage.cs`,
  `ZeppelinMotion.cs`, `ZeppelinReplica.cs`; `Session/World/ZeppelinRuntime.cs`; `Mech3/Zeppelins.cs`
  reads each mission's `zeppelins.zrd`. They are built only when the spec asks
  (`Launch/OppositionStage.cs:185-224`); `MissionSpec` has no zeppelin. Team 1 is reachable: authored
  `"ally"` maps to `AimAssist.PlayerTeam` (`ZeppelinRuntime.cs:148-153`), and the `--zep=` override
  and `SET_AI_TEAM` also set it. `ZeppelinDamage.IsDead` (`ZeppelinDamage.cs:79-81`, polarity note
  at `:13-15`) falls when healthy zones drop below `num_healthy_required`; only `DAMAGES_ZEPPELIN`
  weapons reach the pool (`:39-42`).
- **Launch and hook.** No player trapeze launch exists. AI fighters launch from a zeppelin's
  `cargobay` (`Mech3/EnemyGenerators.cs:177`, suite `zeppelin-launch` in `Testing/ZeppelinSuites.cs:373`);
  CM19 has a launch hook (`Testing/CampaignLaunchHookSuites.cs`, `CampaignDirector.cs:1516-1600`).
  Hook recovery is the campaign's: a `landings.zrd` approach cone starts the hookup cutscene
  (`Mech3/LandingApproaches.cs`, `Session/Campaign/LandingApproachRuntime.cs`), built only when
  `_campaign != null` (`GameSession.cs:774-783`); C3's `IA1` carries `hooked_to_klondike`. The
  hang offsets are decoded in `docs/formats/anim-definitions/cutscenes.md:630-676`.
- **Downs and respawn.** The career sets `RespawnRule.Campaign` (`CareerDirector.cs:296-300`); the
  captain's `Downed` calls `Finish(captainDown: true)` (`:411, 718-745`) and the sortie ends at once.
  Nothing withdraws a wingman. The closest relaunch precedent is Zeppelin vs Zeppelin's respawn
  near the pilot's own hull (`Flight/Modes/ZeppelinVersus.cs:106-142`).
- **Base defence.** No mode defends a friendly zeppelin. Precedents: CM05's Pandora, lost at six of
  twelve nacelles (`Testing/CampaignPandoraLossSuites.cs:13-18`), and Zeppelin vs Zeppelin's Defend
  (`ZeppelinVersus.cs:144-149`).
- **The bridge.** `UI/Menu/Original/OriginalCareerScreen.cs` plaques at `:379-386` (CONTRACTS,
  HANGAR, CREW, PORT, LEDGER, WAIT A DAY, SCUTTLE, MAIN MENU), at `PlaqueTop` 260 + slot × 40; a new
  page is a key, a plaque row, a click case, an `OriginalScreen` value appended at the end
  (`OriginalShell.cs:144-175`; check every module's `Owns` range after appending) and a Compose case.
  The briefing map draws one chart bitmap with pins through the chart's world window
  (`CareerSortiePages.cs:292-315`, `UI/Overlays/MissionMap.cs`); nothing pans or zooms.
- **The KMZ atlas.** `Z:\CSVM\tmp\Crimson Skies Timeline.kmz`, "An Atlas of Shattered States", no
  author or licence named. Its `doc.kml` has nine year folders (1930 to 1938) of story placemarks and
  a "Borders & Affiliations" folder of 163 nation polygons in lat/long, 20 to 163 points each. The
  North American ones include Kingdom of Hawaii (43), Pacifica (61), Nation of Hollywood (149, plus a
  "Pacifica Warzone" piece of 18), Arixo (52), Colorado Free State (22), Utah (25), Navajo Nation
  (27), Lakota Territory (27), People's Collective (101), Republic of Texas (76), French Louisiana
  (51), Confederation of Dixie (150), Industrial States of America (120), Empire State (75),
  Appalachian Territory (90), Atlantic Coalition (59), Columbia (64), Maritime Provinces (163),
  Republique de Quebec (162), Protectorate of Ontario (68), Alaska (70), Estados Unidos de Mexico (78).
  Some names repeat across pieces (an island group is several placemarks).
- **Ports, proposed** (for review; A1 builds on the reviewed table). Positions from the design's
  Legends table where a world's missions sit there; the world-to-place match for C1B, C1C and C2B is
  not established.

  | World | Region | Port | Position | Shipyard |
  |---|---|---|---|---|
  | C3 | Hawaii | Kapuai Islands | 12.95 N, 160.43 W | no |
  | C1 | Northwest | Neah Bay | 48.37 N, 124.62 W | no |
  | C1B | Northwest | La Push (TUNE, see A1) | 47.91 N, 124.64 W | no |
  | C1C | Northwest | Astoria (TUNE, see A1) | 46.19 N, 123.83 W | no |
  | C2 | Hollywood | Hollywood | 34.14 N, 118.26 W | yes |
  | C2B | Hollywood | Catalina (TUNE, see A1) | 33.34 N, 118.33 W | no |
  | C4 | Colorado | Sky Haven | 37.84 N, 107.91 W | yes |
  | C5 | Manhattan | Manhattan | 40.77 N, 74.01 W | yes |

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

### Wave A, the map and the zeppelin (engine-free)

1. ☑ Ports and regions: eight ports, each with its own board, shelf and recruits; save version 3
2. ☑ The nation polygons from the KMZ, and a port's nation
3. ☑ Travel: days, fuel, the moored rule, the ambush roll, the mechanic on the way
4. ☑ The zeppelin's six modules, shipyard upgrades, upkeep, the caps and the gas cells
5. ☑ Gunner and navigator
6. ☑ The broker and the salvage mark

### Wave B, the worlds and the zeppelin in flight

11. ☑ The career on all eight worlds
12. ☑ The gang's Pandora at the mooring, on near sorties
13. ☑ Trapeze launch, cargo-bay wingmen, hook recovery and the ferry fee
14. ☑ The relaunch with a plane pick, and the withdrawal on partial pay
15. ☑ The base defence: the ambush sortie

### Wave C, the pages

21. ☑ The strategic map page and TRAVEL
22. ☑ The zeppelin page, and the port page's broker and shipyard

### Wave D, the controls

31. ☐ The at-the-controls batch

## Dependency and parallelism notes

A1 blocks every item (each reads the port or the save). A2 is independent of A1's code and can run
beside it; A1 only needs A2's nation lookup for a port off the polygons, which takes an explicit
nation. A3 needs A1 (and A4's Engines and Gas cells for its speed, so A4 lands first or A3 reads a
level-1 default). A5 needs A1's recruit pool; A6 needs A1's shelf and C23's salvage pick from phase 2.
B11 needs A1 (a port names its world). B12 needs B11 (the mooring point comes from the harvest). B13
and B14 need B12; B14 also needs B13's trapeze. B15 needs B12, A3 (the ambush) and A5 (the gunner).
C21 needs A1 to A3; C22 needs A4 and A6. D31 comes last.

File contention: `CareerState.cs`, `CareerTunes.cs` and `CareerStore.cs` are touched by A1 to A6;
run them one at a time or with stated ownership, A1 first. `CareerDirector.cs` is touched by B11 to
B15; B11 first, then B12, then B13 and B14 in sequence. `OriginalCareerScreen.cs` is touched by A3's
refusal text, C21 and C22. <TODO: the per-item file ownership once the Approaches are confirmed>.

---

# Wave A, the map and the zeppelin

## A1 ☑ Ports and regions: eight ports, each with its own board, shelf and recruits; save version 3

**Landed.** `CareerPorts.cs` (`Session.Career`) holds the `CareerRegion` enum, the `Port` record
(id, name, world, region, lat/long, shipyard, an optional explicit nation; `NationIn` reads the
explicit one or `CareerNations.NationAt`) and the eight-port table, Kapuai first, with shipyards at
Hollywood, Sky Haven and Manhattan. `PortState` is what a career keeps of one port: its
`PortShelf`, `RecruitPool` and `ContractBoard`, all drawn on the port's own seed. `CareerState`
holds one `PortState` per port and the moored one; `Shelf`, `Recruits` and `Board` answer the
moored port's, so the pages and every other caller are unchanged, and `Ports`, `PortAt(id)` and
`Moored` sit beside them. The internal `MoorAt(id)` is the seam A3's travel uses. `AdvanceDays`
refreshes every board daily and each payday restocks every shelf and pool. `CareerTunes.ThreatFloor`
is replaced by `ThreatFloors` per region (Hawaii 1, Northwest 1, Hollywood 2, Colorado 2,
Manhattan 3) and `ThreatFloorOf(region)`. `Contract` gains a last positional member,
`string Chapter = CareerPorts.StartWorld` ("C3"), which a port's board stamps with its world;
`CareerStore` writes it as `chapter` and reads a contract without one as `C3`. `CareerStore` writes
version 3: `port` (the moored id) and `ports`, keyed by id, each with the version 2 shape's
`shelf`, `recruits` and `board`. A version 2 (or 1) file's root `shelf`, `recruits` and `board`
become Kapuai's and it moors there; every port a file lacks rolls the week's shelf and the day's
board. An unknown moored id reads as nothing. Board offer ids are unique per port, not per career.

Calls made while the user was away, **provisional, user to confirm**:
1. The port table is a static C# table in `CareerPorts.cs`, not a JSON data file.
2. Every port's board refreshes daily in `AdvanceDays` with the code it always had, each on its
   own seed stream; there is no roll on arrival.
3. Hawaii's seed stream is the career's seed unchanged, so a migrated version 2 career and the
   phase 1 and 2 tests keep their rolls; every other port's seed is
   `CareerDice.For(seed, "port-" + id).Next(0)`.
4. `CareerState`'s `Board`, `Shelf` and `Recruits` answer the moored port's; per-port access sits
   beside them.
5. The C1B, C1C and C2B ports, each **TUNE**:
   - **C1B, La Push (47.91 N, 124.64 W).** `docs/formats/spawns.md` names C1B "a coast of natural
     arches and sea caves" (Rock Archway, Mermaid's, Bootlegger's, Pirate's and Hobo's Tunnel); the
     course editor calls it "NW Lighthouse"; Instant Action's row is "the ocean"; its golden is
     `c1b-night-sea`. Its one campaign mission, CM08 (`C1B/M03`, The Petrol Plot), raids the Soviet
     tanker *Oktober* carrying fuel to Pacifica, guarded by the *Vostok* (langui newspapers 40156
     and 40132, by their story; C1B/M03's nets are `Vostok1` and `Klondike1`). The design's Legends table puts CM07 to CM10 at Neah Bay, which is C1's port. Nothing
     names a town, so the port is La Push, the arch-and-sea-stack coast about 50 km south of Neah
     Bay. The simplified Pacifica polygon leaves it at sea, so it names Pacifica explicitly.
   - **C1C, Astoria (46.19 N, 123.83 W).** C1C is "Above the Clouds" in the menus, rain, a cloud
     deck and heavy fog (golden `c1c-rain`), and Instant Action does not offer it. Its one mission,
     CM06 (`C1C/M01`, The Red Menace), sits in the design's Legends table "off the Pacifica coast, at
     sea (a placement off the Columbia mouth)", 46.2 N, 124.6 W, the user's position. Astoria is the
     port town at that river mouth, inside Pacifica's polygon. A langui newspaper (40033), by its
     story CM06's, instead puts the *Worker's Voyage* raid over Puget Sound near Boeing Field, so
     Seattle is the alternative.
   - **C2B, Catalina (33.34 N, 118.33 W).** The plan's proposed Mojave does not fit: C2B is "The
     Clouds" in the menus, its perf scenario `c2b-water` is "open water plus rain", and its one
     mission, CM14 (`C2B/M04`, Clash of Dreadnaughts), is the *Gemini* fight "high over the Pacific"
     (langui newspaper 40066). The design's Legends table puts CM14 to CM15 in the Mojave Desert,
     the user's position, which CM15 (`C2/M05`) may still suit. Catalina is the island port off
     Hollywood's coast; it lies off the polygon, so it names the Nation of Hollywood explicitly.
6. `Contract.Chapter` defaults to "C3", so version 2 contracts and every `new Contract(...)` call
   site without a world fly Hawaii's.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A career is moored at one of eight ports. Each port keeps its own contract board, market
shelf and recruit pool in the save, restocking weekly whether or not the gang is there; its boards
offer contracts on its own world from its region's threat floor up to 5. A version 2 save loads
moored at the Hawaii port, its global board, shelf and pool becoming that port's.

**Evidence (confidence: lead-only).** Decisions 4, 5, 8. The single fields are `CareerState`'s
`Shelf`, `Recruits` and `Board` (`CareerState.cs:57-62`), seeded from seed and week
(`:116-118, 163, 1106-1107`); `ContractBoard` reads one `ThreatFloor` (`ContractBoard.cs:96`).

**Approach.** A `Port` record in `Session.Career` (id, name, world, region, lat/long, shipyard
flag, an optional explicit nation) and a committed port table (`CSVM/data/career_ports.json` or a
tune list; <TODO: which>) from the reviewed table above. `CareerState` holds the moored port id and
a per-port record of board, shelf and recruits; `Payday` restocks every port's shelf and pool, each
from (seed, port, week). A region's threat floor replaces the one `ThreatFloor`. `CareerStore`
writes version 3; a version 2 file moors at the Hawaii port with its own board, shelf and pool.
<TODO: whether the eight boards all refresh daily or only the moored one, with the others rolled on
arrival from (seed, port, day); decision 5 settles the shelf and pool, not the board's day cycle>.

**Model recommendation.** <TODO>

**Verify.** A unit test loads a version 2 save and finds it moored at Hawaii with its old board,
shelf and pool; a round-trip test of version 3; a test that a port's bought-out stock stays bought
until its restock while the gang is elsewhere. <TODO: the rest>.

**⚠ Traps.** No suite may write `user://Careers`. The port table's C1B, C1C and C2B rows are
unreviewed. Kapuai's position is open ocean, off every polygon, so its nation is explicit.

## A2 ☑ The nation polygons from the KMZ, and a port's nation

**Landed.** `scripts/ConvertCareerNations.ps1` (PowerShell, beside `MakeVegetationModel.ps1`, since
`tools/` is git-ignored) reads `-Kmz <path>` and writes `CSVM/data/career_nations.json`: 38 nations
under the KMZ's own trimmed names, listed explicitly in the script, which fails when one is missing
or a placemark has a hole. Point-only placemarks (capitals, the Bahamas) are skipped. A nation is a
list of rings; "Nation of Hollywood - Pacifica Warzone" stays its own nation; Kingdom of Hawaii is
one polygon. Douglas-Peucker at 0.05 degrees gives 1,323 points in 24,766 bytes, coordinates
written through integer milli-degrees so PowerShell 5.1 and 7 write the same bytes.
`CareerNations` (`Session.Career`) loads it like `CareerLandSites` and answers `NationAt(lat, lon)`,
the first nation by name where borders overlap, null at sea; `Nations` holds the rings for C21.
Phase 1's decision 33 reads as superseded.

**Verified.** 158 Career units green on the item branch, 10 of them new: Neah Bay in Pacifica,
Hollywood and Mojave in the Nation of Hollywood, Sky Haven in the Colorado Free State, Manhattan in
the Empire State, Honolulu in the Kingdom of Hawaii, the open Pacific and Atlantic in none, and
Kapuai in none (its atlas position lies about 0.1 degree south of Hawaii's border, so A1 names its
nation explicitly). Three reruns of the script hash the same.

**Original approach (kept for reference).**

**Goal.** A committed data file holds the North American nations as simplified lat/long polygons,
converted from the local KMZ by a tool script, and the career resolves a position to the nation it
lies in.

**Evidence (confidence: traced, for the source).** Decision 3. The KMZ's "Borders & Affiliations"
folder and its North American nations are listed in "What the data actually ships".

**Approach.** A tool script under `tools/` (pure ASCII, PowerShell or Python per the repo's tool
conventions; <TODO: which>) reads the KMZ from a path argument, keeps the North American and
Caribbean placemarks (<TODO: the exact list, and whether Hawaii's several pieces merge>), simplifies
each ring (Douglas-Peucker at a tolerance a map page cannot see), and writes
`CSVM/data/career_nations.json` with a header naming the atlas and that it was converted from the
KMZ. A `Session.Career` lookup answers a position's nation by point in polygon. `career-mode.md`'s
"kept locally, never in the repo" line and its PNG-trace paragraph are rewritten to the committed
polygons in the same commit, and phase 1's decision 33 is superseded.

**Model recommendation.** <TODO>

**Verify.** A unit test resolves each port's position to the expected nation (Neah Bay in Pacifica,
Hollywood in the Nation of Hollywood, Sky Haven in its nation, Manhattan in the Empire State) and a
point at sea to none. The script reruns to a byte-identical file.

**⚠ Traps.** The KMZ itself never goes into the repo; only the converted file does. Names repeat
across pieces (an archipelago is several placemarks), so a nation is a list of rings, not one.
Pieces with trailing spaces or newlines in their names ("Nation of Hollywood - Pacifica Warzone\n")
need trimming.

## A3 ☑ Travel: days, fuel, the moored rule, the ambush roll, the mechanic on the way

**Landed.** `CareerTravel.cs` (`Session.Career`) holds the arithmetic: `Km` (great circle),
`BaseDays` (km / `KmPerTravelDay` 800, rounded up, clamped to `TravelDays` 1 to 6), `AmbushChance`
and `Ambushed`, and the `Trip` record (days, fuel, refusal or null, ambush). `CareerState.TripQuote(portId)`
prices a trip for C21's map: the base days times `TravelDaysFactor` (engines, doubled by wrecked
cells) and `NavigatorDaysFactor`, rounded half away from zero, at least 1; fuel is `FuelPerDay` $200
a day times `FuelPerDayFactor`, rounded. Its refusal, in order: "Unknown port", "Already moored
here", "Raiders are closing in" (a pending base defence), "Fly the contract or abandon it first"
(decision 6), "The shipyard is at work" (`Zeppelin.InYard`), "Not enough cash for fuel".
`CareerState.Travel(portId)` returns the same `Trip`, refused changing nothing, or else rolls the
ambush at departure, pays the fuel once under the new `LedgerCategory.Fuel` (note "to <port>"), passes the
days through the one day loop with the shipyard paused and the work queue at the trip's rate, and
moors at the destination. Paydays, every board's refresh and the injury countdown run on the way
exactly as in port; the trip passes its days once and nothing else adds any. The one work queue
(decision 27) runs at `CareerState.WorkHoursPerDay(inPort: false)`: the mechanics' own hours times
the machine shop's factor, with no port factor, and nothing without a fit mechanic. An ambush sets
`CareerState.PendingDefence`, the destination `Port`; while set, `Accept` returns null, `Travel` is
refused and `NextEvent` answers the new `CareerEventKind.BaseDefence` in 0 days, so
`SkipToNextEvent` passes none (the fight comes first). B15 clears it through the internal setter
(`PendingDefence = null`), which is also the store's seam. `CareerStore` writes an optional `defence`
(the port id) in version 3, only while one waits, so no version bump; an unknown id fails the load.
The ledger page names categories generically, so it needed no change.

| From | To | km | Days (level 1) | Fuel (level 1) | Days (engines 3, navigator 5) | Fuel (engines 3, navigator 5) |
|---|---|---|---|---|---|---|
| Hollywood | Catalina | 89 | 1 | $200 | 1 | $260 |
| Hollywood | Sky Haven | 1,017 | 2 | $400 | 1 | $260 |
| Hollywood | Neah Bay | 1,668 | 3 | $600 | 2 | $520 |
| Hollywood | Manhattan | 3,932 | 5 | $1,000 | 3 | $780 |
| Kapuai | Hollywood | 4,853 | 6 (7 clamped) | $1,200 | 3 | $780 |
| Kapuai | Manhattan | 8,774 | 6 (11 clamped) | $1,200 | 3 | $780 |

Calls made while the user was away, **provisional, user to confirm**:
1. The ambush chance is `AmbushChance` 0.15 plus `AmbushChancePerThreatFloor` 0.05 per point of
   the destination region's threat floor above 1 (`ThreatFloorOf`), less `NavigatorAmbushCut`, never
   below 0: Hawaii and the Northwest 15 %, Hollywood and Colorado 20 %, Manhattan 25 %. It rolls once
   per trip at departure on the destination's `ambush-<id>` stream keyed by the departure day (a trip
   takes at least a day, so no two leave on one day).
2. Fuel is charged once at departure and the trip is refused when cash cannot cover it; fuel never
   runs into debt.
3. On the way the mechanic works the queue and nobody else does; the shipyard's work holds (the
   shipyard cannot be working, since that refuses travel). The switch is a private
   `AdvanceDays(days, inPort)`; the public `AdvanceDays` is the in-port one. Decision 27 settled the
   rest: the port yard's own countdown is gone and its work is the queue's.
4. The distance is the haversine great circle on a 6371 km sphere (`CareerTravel.EarthRadiusKm`, a
   constant rather than a tune).
5. A pending base defence blocks the skip: `NextEvent` answers `BaseDefence` in 0 days, which the
   bridge labels "FIGHT THE RAIDERS" (B15). The user's ruling: "Disable wait a day on an ambush. this is a
   fight that needs to be won now": `CareerFeature.Wait` refuses and the WAIT A DAY plaque greys
   while a defence is pending.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** The gang can travel to another port: the trip's days come from the distance, fuel is
charged per day, the mechanic's queue works through the days, and the trip may end in an ambush.
TRAVEL is refused while a contract is accepted or a module upgrade is working.

**Evidence (confidence: lead-only).** Decisions 6, 7, 11, 16, 17, 20, 22 and phase 2's decision 26.
`AdvanceDays` already runs the workshop daily (`CareerState.cs:158-178`); no fuel line exists
(`Ledger.cs:7-26`).

**Approach.** `CareerState.Travel(port)`: refused under an accepted contract or a working upgrade;
days = ceil(km / 800) clamped 1 to 6 (km by great circle), cut 5 % per point of the best navigator
(rounded, at least 1), scaled by the Engines level and doubled while the gas cells are wrecked
(<TODO: the Engines factors>); fuel $200 a day times the Engines level's factor (<TODO>) on a new
`LedgerCategory.Fuel`; `AdvanceDays(days)` runs the paydays and the mechanic; the yard is not reached
on the way. The ambush rolls on its own seeded stream: about 15 % plus <TODO: the step per threat
floor point>, minus 1 point per navigator skill point; an ambush moors the gang at the destination
and sets a pending base defence that B15 flies.

**Model recommendation.** <TODO>

**Verify.** Unit tests for the days (Hollywood to Neah Bay, Hollywood to Manhattan, Kapuai to the
mainland, clamped), the navigator's cut, the refusals, fuel charged per day, the mechanic finishing a
queued fix during a trip, the ambush odds over many seeds. <TODO: the rest>.

**⚠ Traps.** The captain's injury calendar skip and a trip both advance days; one must not double
the other. A pending ambush must survive a quit.

## A4 ☑ The zeppelin's six modules, shipyard upgrades, upkeep, the caps and the gas cells

**Landed.** `Zeppelin.cs` (`Session.Career`) holds the `ZeppelinModule` enum (Hangar deck, Machine
shop, Crew quarters, Gun deck, Gas cells, Engines), each module's level 1 to 3, the shipyard's
`YardWork` in progress (`InYard`) and `GasCellsWrecked`. `CareerState.Zeppelin` keeps it.
`Upgrade(module)` at a shipyard port pays `UpgradeQuote` ($8,000 and 5 days to level 2, $20,000 and
10 days to level 3) under `LedgerCategory.Fitting`, and `AdvanceDays` raises the level when the days
pass; `UpgradeRefusal` names why not (no shipyard, the shipyard already at work, no cash, the top
level). While `Zeppelin.InYard`, A3 refuses TRAVEL; contracts still fly. `WeeklyUpkeep` is 500 + 150
per level above 1. `HangarDeckCap` 3 / 5 / 8 and `CrewQuartersCap` 6 / 10 / 16 (the captain counted)
refuse `BuyAirframe`, an airframe kept from salvage and `Hire` once `HangarFull` or `QuartersFull`; a
salvage sale, a plane sale and a save over a cap keep working. A3 reads `TravelDaysFactor` (the
engines' factor, doubled while the cells are wrecked) and `FuelPerDayFactor`; B15 reads
`GunDeckFactor` and `GasCellsHullFactor` and wrecks the cells through the internal `WreckGasCells`.
`RepairGasCells` mends them at a shipyard, holding it as an upgrade does; `QueueGasCells` puts them
in the mechanic's queue as a `ShopJob` named `CareerState.GasCellsJob`. `NextEvent` gains
`UpgradeDone`, last on a tie. `CareerStore` writes an optional `zeppelin` field in version 3
(`levels` by module name, optional `work` and `cellsWrecked`), so no version bump: a version 3 file
without it, and a version 2 or 1 file, load at level 1 everywhere. Every number is a `CareerTunes`
value. The pages change only where a cap would break them: the market's airframe rows, the salvage
page's take row for an airframe and the crew page's HIRE rows grey out when full (SELL stays live),
the bridge's skip names SHIPYARD DONE, and the flight check aid raises the hangar deck to seat four.

Calls made while the user was away, **provisional, user to confirm**:
1. Machine shop: multiplies the mechanics' daily hours by 1.0 / 1.25 / 1.5 (`MachineShopFactors`),
   rounded once with the port's factor (decision 27: `PortWorkFactor` 1.5 moored, `ShipyardWorkFactor`
   2.0 at a shipyard port, 1 on a trip); the port's crew, working the queue with no mechanic at
   `YardHoursPerDay` 12, is unaffected.
2. Gun deck: a factor B15 applies to the broadside, 1.0 / 1.35 / 1.7 (`GunDeckFactors`); B15 decides
   whether it multiplies the fire rate or the gun count.
3. Gas cells: a gas bag hp factor B15 applies, 1.0 / 1.75 / 1.75 (`GasCellsHullFactors`, decision 32),
   and at level 3 self-sealing (`GasCellsSealRates` 0 / 0 / 10 hp a second). Wrecked cells
   repair at a shipyard for $3,000 over 3 days (`GasCellsRepairCost`, `GasCellsRepairDays`), holding
   the shipyard slot, or by the mechanic as a 24-hour queue job (`GasCellsShopHours`) billed at the
   in-house share of the shipyard's price ($2,250) when done. While wrecked, a trip's days double
   (`WreckedCellsDaysFactor` 2.0). A shipyard repair takes the cells out of the mechanic's queue.
4. Engines: a days factor 1.0 / 0.85 / 0.7 (`EngineDaysFactors`) and a fuel-per-day factor
   1.0 / 1.15 / 1.3 (`EngineFuelFactors`); A3 computes the trip.
5. `NextEvent` and `SkipToNextEvent` gain `UpgradeDone` for the shipyard's work (an upgrade or the
   cells' repair), ordered after the existing kinds on a tie.
6. Refusals: an upgrade or a cell repair names its reason (`UpgradeRefusal`, `GasCellsRepairRefusal`)
   for C22's page; a cap refusal shows the way the pages show others, a greyed row. The upkeep,
   caps and costs are the tunes' `UpkeepPerModuleLevel`, `HangarDeckCaps`, `CrewQuartersCaps`,
   `UpgradeCosts` and `UpgradeDays`. An upgrade is booked as `Fitting` and a cell repair as `Repair`,
   since `Ledger.cs` gained no category.
7. The crew quarters' cap counts the captain; a new career's three hands leave room for three.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** The zeppelin has Hangar deck, Machine shop, Crew quarters, Gun deck, Gas cells and Engines,
each at level 1 to 3. A shipyard port upgrades one at a time for money and days; upkeep counts the
levels above 1; the deck and quarters cap adding planes and crew; wrecked gas cells halve travel
speed until repaired.

**Evidence (confidence: lead-only).** Decisions 10, 11, 12, 17. `WeeklyUpkeep` is a flat 500
(`CareerTunes.cs:128`).

**Approach.** A `Zeppelin` state in `CareerState` (module levels, an upgrade in progress with its
finish day, the gas cells' state) saved in version 3. Upgrades: $8,000 to level 2 and $20,000 to
level 3, 5 and 10 days, only at a shipyard port. Upkeep 500 + 150 per level above 1. Caps: deck 3 /
5 / 8 planes, quarters 6 / 10 / 16 crew; `BuyAirframe`, a salvage airframe pick into the hold, and
`Hire` are refused when full. Machine shop: <TODO: its effect, for example a multiplier on the
mechanic's daily hours; "part quality" has no system to act on>. Gun deck: <TODO: what each level
adds to B15's broadside>. Gas cells: <TODO: what each level adds to the hull in B15, and the repair
price and hours for wrecked cells at a yard and by the mechanic>.

**Model recommendation.** <TODO>

**Verify.** Unit tests for each refusal (no shipyard, no cash, an upgrade already working, a full
deck, full quarters), the upkeep, a save over a cap keeping everything, a repaired cell restoring
speed. <TODO: the rest>.

**⚠ Traps.** A salvage airframe on a full deck can still be sold at once (decision 12), so the
salvage page must offer SELL where it refuses the hold.

## A5 ☑ Gunner and navigator

**Landed.** `CrewRole` gains `Gunner` and `Navigator`, appended after `Surgeon`; `IsGroundCrew` is
every role but the captain and a pilot. `CareerStore` already writes a member's role by name
(`"role": "Surgeon"`) and parses it back by name, so the new values shift no saved role and the
store needed no change; a version 2 and a version 3 crew from before A5 load and write back
unchanged. `RecruitPool`'s ground-crew draw covers the five ground roles at even odds, each port
rolling them from its own seed; the pool's size stays `RecruitPoolSize` 4 and its pilot share 0.5.
Both roles are paid from `GroundCrewWages` through `WageFor`, and both count toward the crew
quarters' cap like every member. `CareerState.GunnerSkill` and `NavigatorSkill` are the best fit
one's skill, 0 with none aboard, by the quartermaster's rule: the highest skill among the role's fit
members (`BestFitSkill`, which `QuartermasterSkill` now calls). A3 reads `NavigatorDaysFactor`
(1 - `NavigatorDaysCutPerSkill` 0.05 per point, so 0.75 at skill 5 and 0.55 at 9; A3 rounds and
keeps at least one day) and `NavigatorAmbushCut` (`NavigatorAmbushCutPerSkill` 0.01 per point, a
probability A3 subtracts from the ambush chance). B15 reads `GunnerSkill` for the gun deck's aim.
The crew page's ground line prints the role's name, so it needed no change.

Calls made while the user was away, **provisional, user to confirm**:
1. The recruit pool's ground-crew draw covers the five ground roles (mechanic, quartermaster,
   surgeon, gunner, navigator) at even odds, and the pool keeps its size of four. With half the
   candidates pilots, a given week offers a gunner or a navigator in about a third of pools each.
2. A hurt gunner or navigator does not count, as with the quartermaster; ground crew are not hurt
   by any roll today, so this only matters once something hurts them.

A save's pool rerolls from its seed on load, so a save from before A5 offers different candidates
this week than it did; its hired slots stay hired and nobody aboard changes.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** Gunner and navigator are ground-crew roles with one skill 0 to 9, rolled into the weekly
recruit pool and paid from the ground-crew wage band; the best fit one of each counts.

**Evidence (confidence: lead-only).** Decision 20. `CrewRole` and `RecruitPool` are phase 2's
(`Session/Career/CrewMember.cs`, `RecruitPool.cs`).

**Approach.** Two `CrewRole` values; the recruit pool's ground-crew draw covers five roles at even
odds (<TODO: confirm even odds are wanted>); `CareerState` exposes the best fit gunner's and
navigator's skill (none answers 0 and no cut). A3 reads the navigator, B15 the gunner.

**Model recommendation.** <TODO>

**Verify.** Unit tests for the pool rolling both roles, the best-one rule, and a version 2 save
unchanged by the new roles. <TODO>.

**⚠ Traps.** Appending enum values must not shift the saved roles; check how `CareerStore` writes
`CrewRole` (by name or by number).

## A6 ☑ The broker and the salvage mark

**Landed.** `Hold` keeps, beside each rocket, gun and engine count, the salvage-marked share of it
(`SalvagedRocketsOf`, `SalvagedGunsOf`, `SalvagedEnginesOf` and the `Salvaged*` lists); `AddRockets`,
`AddGuns`, `AddEngines` and `AddGun` take an optional `salvaged`, and every take spends the unmarked
first unless asked `salvagedFirst`, capping the mark at what is left. `PickSalvage` puts a kept gun,
engine or rocket stack in with the mark; nothing else adds one. `CareerState` rolls each port's
broker at its restock (`New` and every payday) at `CareerTunes.BrokerChance` 0.3, on the `broker`
stream keyed by the port's seed and the week (`RollsBroker`), and keeps the week's set. C22 reads
`BrokerAt(port)` and `BrokerInPort`, and the hold's marked counts above. `SellPrice` takes an
optional `salvaged`, which pays `CareerTunes.BrokerSellRate` 0.6 in place of `SellRate` 0.4 while a
broker is in port; the quartermaster's rise and the damaged share apply on top. The sale page lists
a marked stock as a second row named "salvaged" and adds "Broker in port: 60 % for salvaged parts."
to its note while one is there. `CareerStore` writes the hold's optional `salvaged` (`rockets`,
`guns`, `engines`, the hold's own shapes, the marked share of the counts) only while a part carries
the mark, and a port's optional `broker: true` only while one is there; the version stays 3.

Calls made while the user was away, **provisional, user to confirm**:
1. The marked parts are a share of the hold's counts, not separate keys, so every existing reader
   of a count (the flight check, the refit pickers, the debrief) is unchanged. A sale takes the
   marked first with a broker in port and the unmarked first without, so the mark is not wasted.
   The sale page shows both rows, and only the row the next sale takes from is live: with a broker
   the bought row waits until the salvaged are sold, without one the salvaged row waits until the
   bought are.
2. The laundering rule: a part fitted onto a plane loses its mark, and taking it off returns it to
   the hold unmarked. Fitting takes the unmarked first, so a marked part is fitted only when no
   unmarked one is left. Rockets a sortie fires come out unmarked first by the same rule.
3. Airframes and whole planes carry no mark: a plane picked from salvage sells at `SellRate`, and a
   salvage item sold at once on the salvage page pays `SellRate` too, since it never reaches the hold.
4. `BrokerChance` 0.3 per port per week, `BrokerSellRate` 0.6, both **TUNE**.
5. The market page change is the sale page's rows and its note; the port page's broker is C22's.
6. The save: a version 3 file without `salvaged` or `broker` loads with nothing marked and no
   broker until the next payday rolls one.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** At each port's weekly restock a broker turns up by chance; while one is there the port
buys salvage-marked hold parts at 60 % instead of 40 %. A part picked from salvage into the hold
carries the mark; a bought part never does.

**Evidence (confidence: lead-only).** Decision 19. The salvage pick and the hold are phase 2's C23
and C21 (`CareerState.PickSalvage`, `Hold`).

**Approach.** The hold counts salvaged guns, engines and rockets apart from bought ones (<TODO: the
shape, a flag on `GunStock`/`EngineStock` or separate counts>); airframes picked as planes carry it
on `PlaneInstance` for a plane sale (<TODO: whether a salvaged plane sells at 60 % at a broker>).
Each port's restock rolls the broker at <TODO: the chance>. The market's sell lines price a marked
part at 60 % with a broker present.

**Model recommendation.** <TODO>

**Verify.** Unit tests: a salvaged gun sells at 60 % with a broker and 40 % without; a bought gun
40 % either way; the broker roll is pure in (seed, port, week). <TODO>.

**⚠ Traps.** Fitting a salvaged part onto a plane and taking it off again must keep or drop the mark
by one stated rule (<TODO: which>), or a refit launders bought parts into salvage.

# Wave B, the worlds and the zeppelin in flight

## B11 ☑ The career on all eight worlds

**Landed.** A contract flies its port's world: `CareerDirector.ChapterOf(contract)` returns
`contract.Chapter` (A1's), and a menu sortie's rebuilt contract carries the spec's chapter. A port's
board rolls only the jobs its world can fly (`CareerDirector.CanFly`, an engine-free read of the
model table), so C1B, C1C and C2B offer patrols only; on every other world, C3 among them, the job
draw is the one it was. `CareerDirector.Chapter` is gone. A sortie's world comes from `ChapterOf` alone: the flight check's
launch passes it to `SessionSpec.FromCareer`, a `--career-seed=` launch's `ResolveSpec` reads it off
the board's first offer (a menu sortie keeps the world `FromCareer` gave it), and `TryCreate`, the
target copies and the briefing read the spec's or the named chapter. `HarvestSites(chapter, ...)`
reads the chapter's campaign missions and its `IA1`; the briefing loads the chapter through `IA1`
(`HostMission`), not `M01`. `PrefabModels` is a table per world behind `ModelFor(chapter, prefab)`,
and `CareerDirector.Generate(chapter, ...)` is the one generation seam (session and briefing): a
world with no target model offers no ground site, so its strike is refused; a world with no gun
model buys no flak. `career_land_sites.json` lists all eight worlds, measured by the new release-tier
suite `career-worlds`, and a listed candidate now also needs a spot where a lone supply dump fits
(the placer's own ring search), which left C3's 49 points unchanged. A copied target that has a
`destroyed` part must show it and no `healthy` part once dead (`unit31`, `aagun01`, `aagun32`,
`aagun95`); one without (`m_build01`, `grasshut`, `switchhouse`, `man_gens`) must change its shown
parts.

**Verified.** <pending orchestrator run>

**Evidence (confidence: traced to code and data, measured in the built worlds).** Every chapter
ships exactly one Instant Action folder, `IA1` (`Z:\CSVM\extracted\C*`); no other IA mission
exists. The nets are chapter-wide (`AiNets.Load(chapterZrdr)`), so adding `IA1` adds one start and
its zeppelins to the harvest, never ground. `unit31` and `aagun01` exist only in C3's gamez. A
stand-in must copy into its own damage pool by name (`AnimRuntime.IndexSpawnedCopy`; `rocket`,
`ramses`, `kkgate`, `bhf_heliumtank1`, `mineshack`, `pwr_station` and `agyrobus` register none),
change its own visible nodes when it dies (`gate1`, `gate2` and `sghangar` do not, their death acts
on the original), and for flak adopt an `ai.zrd` emplacement (`aagun**` is a root def; C5's
`maagun01` has an emplacement but no damage pool, so it could not be shot down). Per world, from
`career-worlds` (routes, ground candidates, land-filtered, mission starts with `IA1`, zeppelin
starts, target models, jobs):

| World | Routes | Candidates | On land | Starts | Zeppelins | Supply dump | Flak | Refused |
|---|---|---|---|---|---|---|---|---|
| C1 | 24 | 131 | 52 | 4 | 3 | `m_build01` | `aagun32` | none |
| C1B | 19 | 100 | 0 (5 on land, none placeable) | 2 | 3 | none | none | strike |
| C1C | 10 | 102 | 0 (1 on land, not placeable) | 2 | 4 | none | none | strike |
| C2 | 21 | 107 | 44 | 5 | 4 | `grasshut` | none | flak |
| C2B | 8 | 98 | 0 | 2 | 3 | none | none | strike |
| C3 | 16 | 122 | 49 | 6 | 7 | `unit31` | `aagun01` | none |
| C4 | 17 | 135 | 95 (96 on land) | 6 | 8 | `switchhouse` | `aagun95` | none |
| C5 | 26 | 194 | 99 | 5 | 10 | `man_gens` | none | flak |

C1B, C1C and C2B ship no ground destructible at all (only zeppelins), so they fly patrols only.
C3's list was measured by `career-land-sites` (the ground probe under each candidate, 50 threat 3
strikes over the list losing no target); `career-worlds` runs the same method on every world, and
C4's one land candidate no target could stand near (at -3113, -7095) is what the placeable test
removed. The stand-ins' look is the user's to judge at the controls (D31): C2's dump is a grass hut
(15 HP), C4's a rail switch house (20 HP), C5's the construction site's generators (30 HP), C1's a
military building (60 HP, as `unit31`).

**Original approach (kept for reference).**

**Goal.** A contract at any port flies on that port's world, with sites from the world's campaign
and instant action missions, targets placed from models that world has, and a briefing that loads.

**Evidence (confidence: traced, for the seams).** Decision 2. The constant, the harvest, the land
filter, the `M01` load and the prefab models are cited in "What the data actually ships".

**Approach.** The chapter travels on the contract (or the port) instead of `CareerDirector.Chapter`,
through every call site. `HarvestSites` also reads each instant action mission of the chapter. The
briefing loads through `IA1`. `career_land_sites.json` gains an entry per world, measured by the
`career-land-sites` suite run per chapter in the release tier. <TODO: whether `unit31` and
`aagun01` exist in every chapter's gamez, and the substitute models where they do not>.

**Model recommendation.** <TODO>

**Verify.** A suite generates and builds one sortie per world headless (in the release tier if its
cost does not fit the gate) and finds every target placed; the briefing opens on each world.
<TODO: the gate's share of this>.

**⚠ Traps.** The battery is at 278 s of 300 s. The thin worlds' harvest may still be small after
adding the instant action missions; the generator must refuse a contract it cannot place rather
than place one badly.

## B12 ☑ The gang's Pandora at the mooring, on near sorties

**Landed.** Each world's mooring is `SiteCatalogue.Mooring`, computed at runtime from the harvest
and committed nowhere: of the zeppelin records the world's campaign and `IA1` missions author, a
Pandora record (`piratezep`) before a friendly one (`"ally"`) before any, the one nearest the mean of
the mission starts, the first harvested on a tie. Every world authors the Pandora, so every mooring is
a Pandora record and no world needs the fallback. `CareerDirector.Generate` sets
`MissionSpec.Zeppelin` (the mooring's `ZeppelinSite`: position, yaw, net, hull node, mission folder,
team) when `NearMooring` holds: the centre, every target and every first-wave start within
`CareerDirector.MooringRadius` of the mooring on the ground plane; the reserve, which flies in to the
centre, does not count. Nothing of it enters the budget or `Spent`. `TryCreate` reads the record from
its own mission folder as `CareerDirector.GangHull`, and the session passes it to
`OppositionStage.BuildZeppelins(..., moored)`, which builds that hull alone in place of the
mission's: team override `AimAssist.PlayerTeam`, seated at the record's position on a one-node net
whose node is an armed stop point (tags `{1, 1}`; an untagged node let the hull drift 38.7 m in 5 s).
The broadside is wired and stays disengaged. A far sortie builds no zeppelin runtime, and the hull
stays as every `IA1` builds it, switched off. The career briefing's last line reads "Near the mooring:
the zeppelin is on the map." or "Far from the mooring: no zeppelin on the map." The board does not
mark it: knowing it there means harvesting each offer's world, which the board does not do.
`MissionSpec` is a record, so the director adds the zeppelin with `with`. Every career suite flight
checks its sortie's zeppelin (near: the mooring's Pandora alone at its seat, every pool and gun on it
on team 1; far: no runtime, no shown hull). The gate's new `career-mooring` (3.5 s) flies the far C3
patrol; `career-wingman-runs` adds the no-targeting and hold checks to its chase; the release tier's
`career-worlds` now flies each world's first seed near its mooring. `CareerMooringTests` covers the
mooring rule, the near rule and each world's mooring.

Provisional calls, the user to confirm:
1. The mooring is computed at runtime by the rule above, not committed as data.
2. Near means every objective point within 6,000 m horizontally (`CareerDirector.MooringRadius`, a
   tune parked there while A3 owns `CareerTunes`; it moves to `CareerTunes`).
3. The near mark is a line of text on the briefing page; the board shows nothing.
4. The gang's zeppelin holds its position at the mooring (no route).

**Fixed after the first at-the-controls notes.** "Cargo crane deployed and damaged and good hull
mixed": `IA1` loads none of the Pandora's definitions, so no RESET_STATE parks the hull and every
child shows at its gamez bit (all active in C3's `nodes.json`). In the mooring mission the bootstrap
applies them: `finish_pzepgasbag1`..`6` (`gasbagN`'s `panels` on, `structureleft`/`right`,
`gasbagleft`/`right` and the burnt panels `burnpl1`.. off), `pzep_crane` (`crane`, `cargo`,
`extrachain` and `pzep_cargo_point` off), `destroy_pzleng11`.. (`propstill` off) and
`pzep_lbroadmark1`.. (`pleftb1d` off), all in C3/M04's `mis_anim` and alike in all eight mooring
missions. `AnimProgram.Load` now keeps the admit archive's other RESET_STATE definitions as
`AdmittedResets`, and `Begin` applies those anchored within the gang's hull
(`AnimRuntime.ApplyAdmittedResetsWithin`, 42 on C3), less the record's broadside deploys, whose
reset retracts guns this session has no deploy to bring out. Every near flight's `Moored` check
finds the panels shown and the burnt, still and stowed parts hidden; `career-hangar-shots` photographs
the hull whole (`hull-whole.png`).

**Verified.** <pending orchestrator run>

**Evidence (confidence: traced to code and data, measured in the built worlds).** The survey's
lines hold: `BuildZeppelins` at `OppositionStage.cs:185`, `AuthoredTeam` at `ZeppelinRuntime.cs:148-155`.
A zeppelin is a world node a record drives, not a spawned model: `ZeppelinRuntime` resolves
`def.Node` in the built world. So the hull a world can show is one its own gamez carries, and every
chapter's gamez carries `piratezep` (`Z:\CSVM\extracted\C*\gamez\nodes.json`), the Pandora by the
campaign suites' own reading (CM05 C3/M04, CM08 C1B/M03, CM13 C2/M03, C1/M04). No hull from another
chapter's gamez is needed, so none is loaded; a session builds its one chapter's gamez. Every world's
`IA1` builds `piratezep` switched off (logged "hull switched on, its node was built inactive" on all
eight), so a far sortie shows no Pandora with no code of its own. The records each world authors
(campaign missions and `IA1`; MP missions are not harvested):

| World | Records (mission: node, team) | Mooring (record, position) | Near patrols of 40 |
|---|---|---|---|
| C1 | IA1 `multiplayer1zep`; M04, M05 `piratezep` | M04 `piratezep` (-5656, 1400, -3718) | 40 |
| C1B | IA1 `multiplayer1zep`; M03 `vostokzep`, `piratezep` | M03 `piratezep` (-4403, 200, -4775) | 38 |
| C1C | IA1 `multiplayer1zep`; M01 `piratezep`, `workersvoyagezep`, `blackswanzep` | M01 `piratezep` (-3679, 1460, -11985) | 30 |
| C2 | IA1 `multiplayer1zep`; M02, M03 `piratezep`; M05 `cargozep2` enemy | M02 `piratezep` (-2473, 400, -6933) | 27 |
| C2B | IA1 `multiplayer1zep`; M04 `piratezep`, `geminizep` | M04 `piratezep` (-5154, 1500, -9129) | 37 |
| C3 | IA1 `multiplayer1zep`; M01 `cargozep1`, `piratezep`; M02 to M05 `piratezep` | M04 `piratezep` (-8890, 130, -4779) | 29 |
| C4 | IA1 `multiplayer1zep`; M01 to M04 `piratezep`; M05 `cargozep2`, `cargozep3` ally, `blackhatzep` | M02 `piratezep` (-5678, 809, -6868) | 31 |
| C5 | IA1 `multiplayer1zep`; M01, M04 `piratezep`; M02 `workersvoyagezep` ally; M03 three `cargozep` enemy, `beowulfzep`; M04 `dantezep`, `blackswanzep` ally | M04 `piratezep` (-10386, 275, -13186) | 7 |

The near counts are threat 3 patrols over the unfiltered harvest (`CareerMooringTests`). On every world
the built hull wires 6 of 6 gasbag pools on team 1, kill at fewer than 4 of 6 surviving, 0 of 12
engine pools and no cannon pool, and the record's broadside is wired disengaged. Most Pandora records
name `player` as the broadside's target, so a base defence (B15) that engages it needs targets of its own. On C3 the `--career-seed=` patrol 3 and
the menu strike 70 are near, patrol 10 is far. Through `career-wingman-runs`' 30 s Engage at will
chase the wingman's gunner never holds a hull part and the hull stays within 5 m of its seat.
WORLD-12 bites: the checks read the runtime's product (the hull's live position, its pools' team),
not the spec. WORLD-22 bites too: `IA1` hides the hull by design, so a far sortie's absence is read
off the session (no `ZeppelinHulls`) as well as off the node.

**Seam for B13 and B15.** `MissionSpec.Zeppelin` (the mooring), `CareerDirector.GangHull` (its
`ZeppelinDef`), and `GameSession.ZeppelinHulls`, the `ZeppelinRuntime` holding the hull at index 0
(`HullPositionAt(0)`, `CollectHullParts(0, ...)`, `NodeAt(0)`). The hold is stop point 1 on the
record's net name, which `ZeppelinRuntime.SetStopPoint(net, 1, false)` releases; the hull's dock
nodes (`pzhookpoint`, the landing cones) hang off `piratezep` as in CM13.

**Original approach (kept for reference).**

**Goal.** Each port has a mooring point in its world. A sortie whose objectives lie within about
6 km of it has the gang's Pandora on the map on team 1; the board marks such contracts.

**Evidence (confidence: lead-only).** Decisions 13, 18. `SiteCatalogue.Zeppelins` is harvested and
unread; zeppelins are built only on the spec's ask (`OppositionStage.cs:185-224`); team 1 through
`"ally"` (`ZeppelinRuntime.cs:148-153`).

**Approach.** The mooring point per port from the harvested zeppelin records (<TODO: which record
when a world authors several, and a fallback when it authors none>). `MissionSpec` gains the gang's
zeppelin (model, pose, team 1); the generator sets it when the objectives' farthest point lies
within the radius. The Pandora's model per world, with the world's own friendly or cargo zeppelin
standing in where the Pandora cannot load (<TODO: the research, which worlds can load which hull>).

**Model recommendation.** <TODO>

**Verify.** <TODO: a suite flying a near sortie on C3 finds the Pandora on team 1 at the mooring and
not shot at by its own flight; a far sortie has none>.

**⚠ Traps.** The enemy generator places no enemy zeppelin (phase 2's B15 note); the gang's own is
the only one, so nothing in the generator's opposition budget should count it.

## B13 ☑ Trapeze launch, cargo-bay wingmen, hook recovery and the ferry fee

**Landed.** On a near sortie `CareerDirector.Begin` launches from the gang's Pandora, found by name
under the hull node. Each wingman drops out of the hull's `cargobay` the way a zeppelin generator
launches a fighter (`FlightController.Activate` at the bay, nose along
`EnemyGenerators.DropDirection` at the shipped `[-90, 0, 0]` attitude, the carrier drop's
`CarrierLaunchDownwardSpeed`), before the carried damage goes on, since a launch respawns the plane.
`HangOnTrapeze(plane)` plays CM01's launch, the user having judged the crane launch wrong ("B13
that's the wrong animation it somehow mixes the cargo part of pickup with the launch. Just start
cm01 and check which animation plays during the cutscene"). It opens the hull's launch doors
(`open_pzeplaunchdoors`, played within the hull), shows the hangar's `interior` and hides
`pzhookup_crane`, as `generic_intro`'s `gi_scene2` and `gi_1stperson` do. It then carries the plane
on `CareerDirector.Trapeze`, a node under the hull posed by `gi_1stperson`'s `gi_player1` for 9.9 s
(through the hangar, pitching nose down) and `gi_playerdrop`'s `gi_player2` for 1.95 s (the hold
and the drop). The Balmoral and the Warhawk skip the ride, as `check_balmoral`/`check_warhawk` do,
and wait under the doors for their 5 s run. At the drop's end the plane flies off level towards the
flight's start at its spawn speed (B14's `dropSpeed` on a relaunch). The drop closes the doors and
hides the `interior`. A world without the scripts hangs it `CareerTunes.TrapezeHangSeconds` before
that release. The hookup crane (`pz_deploy_hook`, `pz_retract_hook`) is the hookup's alone. Every
call stops a door close still playing and starts the launch from its first frame, so B14's
relaunch with another plane replays it. The captain takes it at `Begin`, and
B14's relaunch calls it with the picked plane. The session builds
the landing trigger for a near sortie (`GameSession`, beside the campaign's), and the world's
animation program admits the `pzep_hookup` closure of `CareerDirector.HookupAnims` (the hookup,
`pzhomebase`, the launch doors and the crane) compiled from the mooring's own mission
(`GameData.LoadMissionAnim`, `WorldSession.Options.AdmitFrom`, `AnimProgram.Load`'s
`admitArchive`), a decode-cache entry of its own, so the hookup film plays its camera and player
scripts. `HookArmed` records that the Pandora's rows bound. A win then flies home instead of out:
MISSION COMPLETED fixes the result as before, the HUD says HOOK UP ON THE ZEPPELIN, `pzhomebase`
opens the hull and deploys its hook, and for `HomewardSeconds` the session ticks the trigger
(`HookOpen`); before the objectives are met it never ticks, so a pass starts nothing. The hookup's
mission-complete code 13 (`CutsceneController.MissionComplete`), raised at the film's end, calls
`HookUp`, which hands the result on unferried; the window home stands still while the film plays
(`FilmPlaying`), so a late hookup is not cut off; the session holds the frame through the 0.5 s
fade (`LeavingOnHook`, `EndingHold`), and phase 1's `Ended`, save and debrief run as for any ending.
The gang's rounds never damage its hull (decision 26): `OppositionStage` sets
`ZeppelinRuntime.FriendlyFireTeam` to the player's team on the moored runtime alone, and
`GateWeaponDamage`, which the round pool asks for every struck body, direct and splash, refuses any
round of that team on any pool under the hull, raiders' rounds keeping the decoded gasbag rule. The window running
out, a quit, a down on the way home, or any ending before the objectives hands it on with
`SortieResult.Ferried`, and `CareerState.CompleteSortie` charges `FerryFeePerThreat` ($50) times the
contract's threat per plane flown on the new `LedgerCategory.Ferry` line (`SortieOutcome.Ferry`). A far sortie, and a near one whose
world arms no row, never waits and is never ferried. The moored hull now holds at no lower than
`MooringMinAltitude` (`Generate` raises the mooring's seat; `OppositionStage.BuildZeppelins` takes
it), and `MooringRadius` is a `CareerTunes` value.

Provisional calls, the user to confirm:
1. The ferry fee is per plane flown, captain and every wingman, crashed or not, on a new `Ferry`
   ledger line. Decision 30 set it at $50 per skull of the contract's threat (`FerryFeePerThreat`):
   $50 a plane at threat 1, $250 at threat 5.
2. A near win flies home for 120 s (`HomewardSeconds`); running it out ends the sortie with the
   ferry fee, so the player is never trapped. A quit on the way home leaves at once, ferried.
3. A hookup before the objectives are met passes through: the trigger is not ticked.
4. The captain launches as CM01's player does, for 11.85 s. CM01 then cuts to its authored spawn,
   350 m lower and 400 m off, in level flight. The career keeps its own drop point and snaps the
   plane from the drop's 71° dive to level flight towards the generated start at its spawn speed.
   The hull's heading flies into a hillside on C3, and an unflown captain released in the dive
   flies into the sea, which broke `career-wingman-runs`. Whether the snap wants a blend is the
   user's eye's call.
5. The moored Pandora holds at 400 m or its record's altitude, whichever is higher
   (`MooringMinAltitude`): C3's record (130 m) hung the trapeze 13 m over the island.
6. Every wingman drops from the one bay point at the same instant, through doors still opening.
7. The launch plays `generic_intro`'s door call and its two player scripts rather than the film:
   the film is a 40 s opening whose hand-back is the authored spawn, and `pzep_launch_player`
   cannot end (Evidence). Its cameras, the two pirate fighters and the scene sounds are not played.

**Fixed after the first at-the-controls notes.**
- "Start cutscene should be skipable. For now i can shoot in it. Start cutscene should have the
  bars like in missions and the camera movement. And the plane hook is not visible on start." The
  launch is now a film on the session's cutscene host. A mission's intro is an episode because
  `generic_intro` raises 20, 2 and 11 (C3's `cam_anim`, `camera1-generic_intro`'s
  `callback_sequence`); code 20 arms the skip any key gives (`CutsceneController.Act`,
  `GameSession._UnhandledInput`), 11 takes the player out of flight. The career plays the
  definitions' scripts rather than the definition, so `CutsceneController.BeginScripted` opens an
  episode no definition owns: codes 2 and 11 and the skip, without 20's world hold, ended by
  `EndScripted` at the drop or by a skip. Out of flight the captain is inert, so neither its guns
  nor an enemy's reach it. As `generic_intro`'s `start_script` does, `camera1` is parented under the
  hull and `letterbox` played; `camera1` then flies `gi_1stperson`'s `gi_cam3` and
  `gi_playerdrop`'s `gi_cam4b` (its 70 % branch) beside the trapeze's own scripts. A skip ends the
  episode and the next step drops the plane from `gi_player2`'s last pose at the launch's speed.
  The hook: CM01's launch never extends it, the hookup film does (`hooked_to_klondike` calls
  `player_extend_hook`, cutscenes.md); the filmed launch plays `player_extend_hook` on its first
  step, once the rigs have staged the flown airframe its arms read (played at `Begin` it found no
  airframe and ran no arm), and `player_retract_hook` at the drop. `career-hookup` checks the
  film, the letterbox, the pane on `camera1`, the hook out and the guns held for 0.25 s firing
  nothing, with the same trigger firing after the drop as the control; `career-relaunch` skips a
  launch and photographs the relaunch's film.
- "Docking target", answered "Show where to fly": `Sites` adds the hookup cone's wide end
  (`DockSite` at `DockEntry`, the manual row's `BaseCentre` in its approach node's frame) as a
  friendly objective site shown while `HookOpen`, and the way home selects it for the captain, so
  the target box sits on the cone's mouth.
- "Autodock does not work", answered "The auto-land key/button": the remake binds it
  (`InputAction.AutoLand`, A or the left stick click, `DefaultBindings`) and `LandingApproachRuntime`
  starts `pz_auto_land`'s row on it, but `Finish` held a win's seat at
  `FlightControlHold.CommandsOnly`, which swallows every discrete command, the auto-land among them
  (`FlightController.AutoLandPressed` reads `ReadLatched`). The way home now keeps every control
  (`FlightControlHold.None`), as a story mission's flight home does; a fly-out without a hookup keeps
  `CommandsOnly`. `career-hookup` now ends on the auto-land: offered in the sphere at a speed under
  the manual row's band, nothing starts until the key is pressed.

Owed to D31, the look: the airframe's mount offset on the hook is not applied; in the
`career-hangar-shots` montage, 8 s into the hookup film the captain's aircraft stands 18.2 m from
the hook while the outside views show only dark hook parts at the trapeze, which wants the user's
eye against the original's docking.

**Verified.** <pending orchestrator run>

**Evidence (confidence: traced to code and data, measured in C3's built world).**
- CM01's launch (C3/M01's `StartAnims.zrd` starts `generic_intro`; the compiled `C3/cam_anim`
  definitions and their `gi_player1`/`gi_player2` scripts; table and script paths in
  `cutscenes.md`, "The Pandora's launch and hookup"): `gi_scene1` to 15.9 s, `gi_scene2` to 28.3 s
  (the launch doors open 5 s in), `gi_1stperson` to 38.2 s (the plane through the hangar on
  `gi_player1`, the crane switched off, the `interior` on) and `gi_playerdrop` to 40.15 s (the drop
  on `gi_player2`), then the RESET_STATE's codes and the hand-back. A headless run of CSVM's CM01
  (`--campaign=<copied profile>:0 --debug-anim`, a scratch `--profiles=` store) logs `'generic_intro'
  has the session` and its end at t=40.2 s. No definition it calls touches `pz_deploy_hook`.
- What opens the hangar and deploys the crane (decoded from `C3/M04/mis_anim`, `C3/cam_anim` and
  the shared `pzep_hookup.zrd`; table in `docs/formats/anim-definitions/cutscenes.md`, "The
  Pandora's launch and hookup"): `open_pzeplaunchdoors` swings `front_door_left`/`right` 110° in
  5 s, `open_pzepcargodoors` the rear pair, and `pz_deploy_hook` activates `pzhookup_crane` and
  swings and lowers it over 10 s, carrying `pzhookpoint` on `hook_seg`. The missions' launch is
  `generic_intro`, whose `gi_scene2` opens the launch doors 5 s in and whose `gi_1stperson`
  switches the crane off; `pzhomebase` opens the cargo doors and deploys the crane before arming
  the rows. `pzep_launch_player` calls `pz_open_hanger_doors`/`pz_close_hanger_doors`, defined
  nowhere, starts the deploy and the retract at the same instant, and calls `alldone` where its 951
  and 1 sit in `all_done`, so it never hands back; no mission calls it.
- Measured on C3 (`career-hookup`): the admit loads the hookup closure compiled from `M04`
  (`CareerMooringTests`: every admitted name once, every SI slot of `hooked_to_klondike` resolving;
  the reader form has no archive). Through the launch the trapeze moves and the captain rides it
  within 1 m, the launch door stands past 86°, and the hookup film runs more than 15 s from its
  start to the fade's end, against the zero-time reader form. A suite spends one engine frame, so
  `career-hookup` steps the animation runtime and the cutscene host itself (`FlyLive`).
- Friendly fire: through the session's own gate, the captain's team's torpedo and gun are refused on
  every pool of the gang hull, an enemy's torpedo passes on all and its gun on every pool but the
  gasbags; `zeppelin-damage` fires a blocked team's `DAMAGES_ZEPPELIN` round at C1/M04's gasbag
  and finds it struck and refused, hp untouched. The block lives on the moored runtime only, so no
  campaign hull changes.
- CM19's launch hook cannot be reused for the captain. It is `CampaignDirector.LaunchHookCallback`
  (`CampaignDirector.cs:1516-1539`), a link in the anim runtime's `CALLBACK` chain that answers
  codes 801 to 803 by re-activating the lowest dormant roster block of a C4/M04 family where it
  stands (`ActivateDormantRoster`, `:1587-1613`: `rig.Activate(at, at + nose)`). The definitions
  that raise those codes (`launch_warhawk`, `launch_brigand`) exist in C4/M04 alone, and a career
  session has no roster. What carries over is its shape, a plane held where the hook is and handed
  back to flight, which `HangOnTrapeze` does with `Held`/`PlaceHeld`/`ReleaseHeld` (an `Activate`
  would respawn the captain and wipe the carried damage). The original's own player launch from
  the Pandora is `pzep_launch_player` in the shared `pzep_hookup.zrd`, unfinished (first bullet).
- `LandingApproachRuntime` needs nothing of `_campaign`: `GameSession` built it only for a campaign
  session. Its rows resolve only when the mission's program carries the row's animation, and no
  `IA1` does: `hooked_to_klondike` is the reader `zrdr/pzep_hookup.zrd` plus each docking mission's
  compiled `player-hooked_to_klondike`, and the shared file gate (`AnimProgram.ListedSharedFiles`)
  skips the reader file for `IA1`, which never lists it. Measured on C3: 0 rows bound before the
  admit, 2 after; with it all eight worlds bind both rows and find the trapeze and the bay
  (`career-worlds`' near sorties, log line "2 hookup row(s) armed"). The "C3/IA1 carries hooked_to_klondike" reading above ("What the data actually
  ships") is stale for the gated program; `cutscenes.md`'s Limits now says so.
- The approach cone is authored on every world's own Pandora: `pz_manual_land` (`angle 35`,
  `speed 50 to 220`) and `pz_auto_land` (`auto`) hang off `piratezep`'s `tilt_zeppelin` in each
  chapter's gamez (C3: 116.6 m aft of the hull origin, 35.3 m below), and all eight chapters'
  `landings.zrd` author both rows. `pzhookpoint` (on `pzhookup_crane`) and a `cargobay` under the
  hull's `hangerdoors` exist on every world's Pandora. So the cone needs no placing from hook
  offsets and no mooring mission's `landings.zrd`; only the animation is missing from `IA1`.
- The generator's cargo-bay launch (`AiGeneratorRuntime.Spawn`) is the origin node's live
  position, the host's level forward pitched by the record's rotation, `hostVelocity + down ×
  22.352 m/s` and `Activate(..., carrierDrop: true)`. The drop maths moved to
  `EnemyGenerators.DropDirection`/`CarrierLaunchDownwardSpeed` so the career shares them; the
  wingmen keep `BuildWingmen`'s spawn (builds, pilots, `SkillsOf`) and are only re-homed. A dropped
  AI wingman enters "avoid crash" over the water and pulls out (`ai mode: ... avoid crash`).
- Measured: `career-hookup` (gate, 6.4 s) drops the captain after its 11.85 s launch and hooks up
  on C3. The release tier's `career-hangar-shots` (windowed, 14.4 s) photographs five of CM01's
  launch moments, then hangs the captain again: the trapeze starts at its first pose and drops it
  again. `career-relaunch` (B14's) launches the spare through the same sequence. A release in the
  trapeze's own 43 m/s dive puts the unflown captain in the sea during `career-wingman-runs`'
  chase, which then reverts, so the release is level. A release on the hull's heading flies the
  captain into C3's island in 5.3 s (`career-worst-case`), so it heads for the start, above the
  altitude floor. WORLD-12 bites: every check reads the
  runtime (hook node, bay node, aircraft poses, the trigger's own `LastStarted`).

**Original approach (kept for reference).**

**Goal.** On a sortie with the Pandora the captain starts hanging on the trapeze and drops, the
wingmen launch from the cargo bay, and once the objectives are met hooking up through the approach
cone ends the sortie with the hookup cutscene. A sortie with the zeppelin that ends any other way
charges a ferry fee per plane flown.

**Evidence (confidence: lead-only).** Decision 14. CM19's launch hook
(`CampaignDirector.cs:1516-1600`), the cargo-bay launch (`EnemyGenerators.cs:177`), the hookup runtime
built only for campaign sessions (`GameSession.cs:774-783`, `LandingApproachRuntime.cs`).

**Approach.** <TODO: how CM19's launch hook is reached from a non-campaign session; whether
`LandingApproachRuntime` can be built from a `MissionSpec` without `_campaign`; the Pandora's
approach cone per world (authored on the Pandora's records, or placed from the hull's hook offsets);
the ferry fee tune>.

**Model recommendation.** <TODO>

**Verify.** <TODO: a suite on C3 drops the captain from the trapeze and runs a hookup to the
sortie's end>.

**⚠ Traps.** Phase 1's sortie end and its debrief must still run after the cutscene; a hookup before
the objectives are met must not end the sortie.

## B14 ☑ The relaunch with a plane pick, and the withdrawal on partial pay

**Landed.** `SortieOrder.Create` makes each fit plane not seated a spare (`SortieOrder.Spares`: out
of the work queue, airworthy, `SortieOrder.Offered`), flown by the captain on slug and the rockets it
keeps per pylon (`PlaneInstance.Rockets`), each rack claimed from what the flown seats left in the
hold (decision 36). A menu launch seats them after the flown seats (`CareerDirector.SortieOf(order,
career)`), each with its fit, and the director reads them as `Spares`, the seats past the captain's
and the wingmen's. Every gang plane's injury is rolled at its down (`CareerState.InjuryOf` on the contract's
seed and the plane, the odds row picked by the bail-out and `HeavyDamage`) and carried on its
`PlaneReport.Injury`; `RollInjury` applies that outcome after the sortie, rolling only the days and
the skill point. The captain's down then asks `RelaunchRefusal`: no gang zeppelin (or no session
swap), the relaunch used, no fit spare, or a badly hurt roll ends the sortie as before. Otherwise the
seat is held whole (`FlightControlHold.All`), so the seat's own respawn stays refused, and a
`RelaunchOffer` stands for `CareerTunes.RelaunchWaitSeconds`. The offer reads the crashed seat raw
through the hold (`FlightController.HoldsThroughHold`) by edges, every control counted as held at the
down, so a respawn held through the crash fires nothing until let go. A fresh respawn press opens the
list; up and down move the pick, wrapping (keys and sticks by the pitch pair, the pad's d-pad by the
order arms it binds, ATTACK up and COVER down); respawn or fire launches it. The HUD is
`Flight/Hud/RelaunchHud.cs`, on the message layer beside the crash prompt (the crash camera hides the
HUD layer): the respawn prompt's control with "for a spare plane" or "to launch" and the seconds
left, then the spares' names, the pick marked. A pick settles the wreck's report, asks the session's
`SwapCaptain` (`GameSession.SwapCareerCaptain`: `FlightRoster.SwapPlayerAirframe` on the spare's
build, paint and fit, the fit riding the new `AirframeSwapRequest.Fit`) for the captain's new
aircraft, re-points the wingmen's escort and every gunner holding the wreck, and hangs it on the
trapeze through `HangOnTrapeze` at the first drop's speed: the launch doors and CM01's ride and drop
play again from their first pose (B13). `HangOnTrapeze` first stops a door close still playing. The new plane gets its own `GangPlane`, so its `PlaneReport` stands beside the
first's. Objectives met while the offer stands end the sortie as a down. Any ending the captain's down
causes marks every wingman still flying `PlaneReport.Withdrawn`; its report is fixed at the ending,
so it takes no more damage and rolls no injury, and the debrief pays the objectives met so far
(decision 21, the quit's rule). `CompleteSortie` rolls one injury per flier, a captain crashed twice
keeping the worse roll, and `AwardExperience` credits a member on two planes one sortie and its
experience once, with the kills of both. The release tier's `career-relaunch` (windowed, 12.4 s)
flies it on C3 and photographs the open list; the gate's `career-mooring` (now 6.3 s) ends its far
flight at the down with a spare aboard; `CareerRelaunchTests` covers the offer, the refusals, the
pay, the withdrawal, the second report, the spare's rack and the one credited sortie.

Provisional calls, the user to confirm:
1. The wait is 10 s (`RelaunchWaitSeconds`), running whether or not the list is open.
2. The injury roll moves to the moment of the down, so a badly hurt captain is refused the
   relaunch; its effect still applies after the sortie. A killed roll is badly hurt for the captain.
3. The relaunched plane's ferry fee counts it as a plane flown: a ferried sortie with a relaunch
   pays for three planes where two flew at once.
4. A second down ends the sortie: one relaunch per sortie.
5. A spare flies slug and its kept racks, claimed after the flown seats; it never loads a
   specialist round, since phase 2 keeps no ammunition choice per plane.
6. Respawn or Fire Guns launches the pick; there is no pointer on the list (the flight HUD takes
   no pointer).

Owed to D31, the look: the pick list at the controls, the crash camera under it, and the relaunch's
ride and drop replaying from the hangar.

**Fixed after the first at-the-controls notes.** The relaunch replays the launch through
`HangOnTrapeze`, so it is the same skippable letterboxed film with the hook out (B13's fix). "I can
restart the mission during a crash, fly it again and it fails with the crash": the crash's down ends
the sortie and `Launcher.EndCareerSortie` applies and saves its failure at once, then holds the
ending for the fly-out. A pause-menu Restart rebuilt the session but kept that pending ending and the
cleared contract, so the restarted flight landed on the old debrief and its own result applied
nothing. A menu career launch now keeps the career's snapshot (`CareerFeature.Snapshot`), and
`RestartSession` drops the pending ending and, when an ending already applied, restores the
snapshot and the flown contract, so the sortie flies again. Restart stays offered.
`CareerSortieEndTests` covers the career's half (a crash's applied failure put back and the
restarted win paid on the same contract); the launcher's half has no suite, since no suite builds a
`Launcher`.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A downed captain with the Pandora on the map, the relaunch unused and a fit spare plane
aboard is offered the relaunch: the respawn button opens a short list of fit spare planes, and the
pick launches from the trapeze. Waiting about 10 s, or an injury roll of badly hurt, ends the
sortie. A sortie the captain's down ends counts the surviving wingmen as withdrawn and pays the
objectives met so far.

**Evidence (confidence: lead-only).** Decisions 15, 21. The career's `RespawnRule.Campaign` and the
captain's `Finish(captainDown: true)` (`CareerDirector.cs:296-300, 411, 718-745`).

**Approach.** <TODO: the HUD offer and the pick list (pad and keyboard, the respawn button opening
it, up and down to choose); the relaunched plane's own `PlaneReport` beside the first's; partial pay
by objective in `CompleteSortie`; the injury roll moved to the down with its effect after the
sortie>.

**Model recommendation.** <TODO>

**Verify.** <TODO: a suite downs the captain on a near sortie, picks the second plane and finds it
launched from the trapeze; a far sortie ends at the down; unit tests for partial pay and a badly
hurt roll refusing the relaunch>.

**⚠ Traps.** Y is the respawn button and the order modifier (phase 2's B13): holding it through a
crash respawns at once today, so the pick list must not fire on a held Y.

## B15 ☑ The base defence: the ambush sortie

**Landed.** A pending defence is a contract: `JobType.Defence` (appended, never on a board:
`CareerDirector.CanFly` refuses it, so the board's draw is unchanged) and `CareerState.DefenceContract`,
no fee, the destination region's threat floor, its world, a seed on the `defence` stream by the day.
The bridge's skip row reads FIGHT THE RAIDERS while `NextEvent` is `BaseDefence`; a press takes the
defence as the active contract (`CareerState.TakeDefence`, `CareerFeature.TakeDefence`) and opens
the sortie's boards, or CONTRACTS where the gang cannot fly it. Because it is the active contract,
the flight check, `SortieOrder`, the launch, the save and `CareerFeature.CompleteSortie` take it
unchanged. `CareerDirector.SortieOf(order, career)` adds a `CareerDefenceSpec` (gunner skill, gun deck
and gas cells factors, the cells' seal rate) to the launch's `CareerSortieSpec`.

The fight. `MissionGenerator` centres a defence on the catalogue's `Mooring` (raised to
`MooringMinAltitude`) and buys the air budget as any contract does, the reserve now at least one
plane: the first wave comes in abreast, 200 m apart, 3.6 km out on the flight's side, the second
from the far side on the new `ReserveTrigger.HalfFirstWaveDown` (`ReserveDue`: half or more of the
first wave down). Both waves are primary objectives, and the sortie's primary is met only when every
primary is (`Finish`; one-primary jobs read as before). `CareerDirector.Generate` always carries the
mooring on a defence; the budget and `Spent` never count it. In `Begin` the director finds the
session's `ZeppelinRuntime` (the node `zeppelins` above the hull) and arms it: `BroadsideTargetTeam`
puts the broadside on the raiders' team alone (the nearest live aircraft of it, never the gang),
`BroadsideInaccuracyDeg` is `BroadsideScatter` of the gunner's skill, the broadside's
`FireDelaySeconds` is `BroadsideDelay` (the record's 20 s over the gun deck's factor, so the gun deck
multiplies the fire rate, not the gun count), the gas bags' hp is times `GasCellsHullFactor`
(`ScaleGasbags`), and the cannons are engaged. At gas cells level 3 `SealGasbags` arms self-sealing on
the gang's hull alone (decision 32): each `ZeppelinRuntime` step, a bag that is damaged and not burst
regains `GasCellsSealRate` hp a second once `GasCellsSealDelaySeconds` have passed since its last hp
drop, up to its scaled maximum (`ZeppelinDamage.Sealed`). A torpedo leaves a 210 hp bag at 10 hp, so a
second torpedo bursts it within 24 s of the first and fails after. Each raider flies `DefenceRaiderOrdnance` (the torpedo
`wep_14`) on every pylon and ranks its own targets (no `"player"` primary). B13's friendly-fire
block stays on the gang's team only, and the torpedo is `DAMAGES_ZEPPELIN`, so raiders reach the gas
bags. `Step` ends the defence lost when `ZeppelinRuntime.IsDead` holds (survivors below
`num_healthy_required`, the polarity note's reading); there is no way home then. The captain down
with no relaunch ends it lost as on any sortie, and B13's launch and B14's relaunch run as on a near
sortie. Every ending records `SortieResult.GasbagsLost` (the hull's healthy entries less its
survivors). `CompleteSortie` on a defence charges no ferry fee, picks salvage at the threat floor's
skulls, and calls `EndDefence`: a loss pays `DefencePlunderShare` of the cash under the new
`LedgerCategory.Plunder` and wrecks the cells; a win wrecks them when `GasbagsLost` is above 0; either
way `PendingDefence` clears. `SortieOutcome` carries `Plunder` and `CellsWrecked`. `AbandonContract`
on a defence concedes it as a loss, so a gang that cannot fly is never stuck. The briefing names a
base defence and its second wave's trigger. The gate's new `career-defence` (windowed for its
photograph, 6.5 s) flies a scratch gang's defence on C3 the menu's way: level 3's sealing rides the
launch and level 2's does not, the broadside holds its fire on the captain hanging in range while a
bag dented 15 hp seals back to its maximum, then volleys at a raider held in its arc, the second wave waits for
half the first, and the win clears the defence with salvage and no pay. `CareerDefenceTests` covers
the contract, the waves, the primaries, the win, the loss, the cells, the concession, the save and
the spec's gunner and factors.

Calls made while the user was away, **provisional, user to confirm** (numbers in `CareerTunes`):
1. A loss plunders `DefencePlunderShare` 0.25 of the cash.
2. A win with any gas bag lost wrecks the cells (A4's repair rules apply); a loss always does.
3. The broadside's targets are the raiders only, the nearest live raider aircraft, never the flight.
4. The defence pays no fee, and its salvage picks are a threat-floor contract's skulls.
5. A defence charges no ferry fee: the gang is home.
6. The gun deck's factor divides the broadside's re-fire delay (fire rate, not gun count).
7. The gunner's aim is scatter: `GunDeckScatterDeg` 10 (the authored `cannon_inaccuracy` of the
   three records that carry one) at skill 0, less `GunnerScatterCutPerSkill` 0.1 of it per point,
   1 degree at skill 9. The Pandora's own records author none.
8. Raiders carry `DefenceRaiderOrdnance` `wep_14` on every pylon: no stock fit carries a
   `DAMAGES_ZEPPELIN` round, so without it the hull could never fall. A torpedo does 200 to a gas bag
   of 120 hp; decision 32 settles the cells against it (x1.75, self-sealing at level 3).
9. ABANDON on a taken defence concedes it as a loss.
10. A defence takes `SortieDays` 2 like any sortie.
11. The self-sealing rate and delay: `GasCellsSealRates` 10 hp a second at level 3 after
    `GasCellsSealDelaySeconds` 5 quiet seconds, so a torpedo pair more than 24 s apart fails and a
    quicker pair bursts the bag.

Owed to D31, the look and feel: whether torpedo raiders, who rank aircraft first
(`AiTargetRanking.AircraftFirst`), go for the gas bags often enough to threaten the hull; the
broadside's volleys at a fighter; the debrief, which shows no plunder or cells line yet
(`CareerDebriefPage` was not in B15's files).

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A pending ambush flies as a base defence on the destination's world: the Pandora on team
1 with its gun deck firing at the best gunner's aim, the flight launching from it, two raider waves
at the destination's threat floor (the second when the first is half gone). Won when every attacker
is down, with salvage and no pay; lost when the hull falls or the captain is down with no relaunch,
plundering about 25 % of the cash and wrecking the gas cells. Cells lost in a win stay lost.

**Evidence (confidence: lead-only).** Decisions 16, 17, 20, 22. `ZeppelinBroadside`, `ZeppelinDamage.IsDead`
(`ZeppelinDamage.cs:79-81`), Zeppelin vs Zeppelin's Defend (`ZeppelinVersus.cs:144-149`).

**Approach.** <TODO: the defence as a `MissionSpec` kind; the raider waves from the opposition
draw; the gunner's skill onto the broadside's aim; the Gun deck and Gas cells levels onto the hull;
the cells lost read from `ZeppelinDamage` into the result; plunder and the wrecked state>. The
`career-worst-case` suite gains a base-defence pose, or a second smoke suite flies one for ten
seconds (<TODO: which, against the gate>).

**Model recommendation.** <TODO>

**Verify.** <TODO: a suite flies the defence on C3 and finds the Pandora on team 1 firing at the
raiders; unit tests for the win, the loss, the plunder and the cells kept>.

**⚠ Traps.** `ZeppelinDamage`'s polarity note (`:13-15`). Only `DAMAGES_ZEPPELIN` weapons hurt the
hull, so the raiders' loadouts decide whether the hull is ever in danger.

# Wave C, the pages

## C21 ☑ The strategic map page and TRAVEL

**Landed.** MAP, now the bridge's first plaque (the other plaques move down a slot, MAIN MENU to
slot 6, still on the paper), opens `OriginalScreen.CareerMap`, appended last (only the career
module's `Owns` lists it; the campaign's and the hangar's ranges end before the career values).

The map page reworked at the user's request: "Can we extend and shape the map that only the table is
visible? with a fringe outline? Buttons could be placed in the atlantic. Citys get selected by
location instead of a list and a tooltip shows the stats for the selected city. Our cash and time is
moving on every screen. Can we set them at the upper screen as overlay?" Later: "The agents should
make the tooltip class generic so we can reuse it on other pages. If he finds a diegetic way to
include it the better." and "use the tinted water version of the map." Read together with the
earlier idea (a map on a table, under "Later" below) as follows; **the user to correct the reading**:
1. The map lies on the table. `CareerMapPage` draws the mainland as a paper sheet that covers the
   scrapbook's open book (the book still draws under it, so the wood round the sheet is the
   scrapbook background's own); no book shows. The window widens to 135 W to 55 W, 15 N to 58 N,
   its map drawn 768 x 550 at (16, 34) inside a 10 px paper margin, so a degree of longitude is three
   quarters as long as a degree of latitude, true near 41 N. 55 W rather than 60 W leaves open
   Atlantic wide enough for the plaques. Hawaii (179 W to 151 W, 11 N to 32 N) is a small sheet of
   its own, 144 x 116 inside a 6 px margin, over the mainland's open Pacific in the lower left.
2. The fringe is baked: `scripts/CropCareerMapGround.ps1 -Raster <HYP_LR_SR_W.tif>` crops Natural
   Earth's Cross Blended Hypso with Shaded Relief and Water raster at 1:10m (the medium 16200 x 8100
   variant, `HYP_LR_SR_W`, with its `.tfw`), scales each window to twice its authored size with GDI+'s
   bicubic filter, tones it slightly toward aged paper (the water stays blue), lays it on a paper
   sheet with a neatline round the map, and outlines a ragged deckle edge walked in 4-pixel steps
   whose bite wanders by a seeded generator. Each sheet is a JPEG at quality 85 plus a mask PNG, white
   where the paper is: `career_map_mainland.jpg.bin` (1576 x 1140, 278,608 bytes) with
   `career_map_mainland.mask.png.bin` (19,451 bytes), and `career_map_hawaii.jpg.bin` (312 x 256,
   9,165 bytes) with `career_map_hawaii.mask.png.bin` (2,792 bytes), 310,016 bytes in all;
   `career_map_ground.json` names the source, its public-domain terms, each window and margin. A PNG
   with alpha came to 2.6 MB for the mainland alone, so `ComposedBoardView` takes a committed
   `.jpg.bin`'s alpha from its sibling `.mask.png.bin` instead. Reruns write identical bytes under
   PowerShell 7 and 5.1. The raster stays in `Z:\CSVM\tmp\naturalearth\` (git-ignored).
3. TRAVEL and BACK stand in the Atlantic, right-aligned at 56 W between about 27 N and 22 N, with
   status lines above them: "Moored at ...", after a trip "N day(s) passed on the way" and "Fuel paid
   $X", "Pick a port to see the trip" before a pick, and "Raiders are closing in!" while a base
   defence is pending (B15 flies the fight; until then the career waits with it pending).
4. No port list. Each pin is its port's row, its hit box a 14 px square cut at the midpoint toward
   a closer pin (`CareerMapPage.PinBox`; Neah Bay and La Push stand 6 px apart). The pointer hovers
   (which focuses) and clicks a pin; keys and pad walk the pins through the shell's spatial focus,
   nearest pin in the pressed direction, and confirm picks. The focused pin wears a focus ring, the
   picked one a black ring, the moored one is larger and blue. The tag shows on the focused pin, else
   the picked one: the name in bold, "Region: ...", "N day(s), fuel $X" (`CareerState.TripQuote`;
   none for the moored port), "Threat floor N, shipyard yes/no" (`CareerTunes.ThreatFloorOf`) and the
   quote's refusal, which the raiders' line replaces while a defence is pending. TRAVEL is live only
   while the pick's quote has no refusal and calls `CareerFeature.Travel`, which saves.
5. The tooltip is `OriginalTooltip`, a generic piece any Original page can tie to a point: a luggage
   tag on the scrapbook's own paper (a crop of `SB_BackGround.jpg`), with a shadow, an outline, an
   eyelet on the end facing the point and a string from the eyelet to the point. A tag tied to a city
   pin reads as a label on the map lying on the table, rather than a floating box.
6. Cash and day: every career screen (roster aside, which has no gang open; bridge, contracts, hangar,
   crew, port pages, ledger, salvage, map, plane picker and the sortie's briefing, flight check, ammo
   and debrief boards) carries one paper tag centred over the top edge reading "Day N, week W    Cash
   $X", an overlay drawn at the same place everywhere. The per-page copies are gone: the bridge's
   "Day N, week W" and "Cash" lines, the map's "Day N, cash", the ammunition, market, sale and
   zeppelin pages' "Cash", the salvage page's and the crew page's cash. The original hangar's own
   authored cash note on the refit screens stays, and the debrief's "Day N now." line stays (that
   page's composer, `CareerDebriefPage.cs`, was outside this rework's files).

The nations come through `CareerFeature`'s `nations` loader (`CareerNations.Load` in the game, none
by default), so the engine-free tests never reach Godot; A2's nations draw over the sheets at 35 % in
seven cycled tints with dark outlines, as one-pixel `BoardFill` rows and clipped `BoardStroke`s built
once per polygon set. `--menu=career:map` poses the page with Hollywood picked and focused, its tag
showing.
**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A MAP plaque on the bridge opens a page that draws the mainland's nations from the
polygons, filled and outlined, with Hawaii in a corner inset, and the eight ports as pins. A pin
shows the trip's days, fuel and the port's threat floor, and TRAVEL goes there, refused with its
reason under a contract or an upgrade. An ambush on arrival opens the base defence's flight check.

**Evidence (confidence: lead-only).** Decisions 9 and 23. The bridge's plaques and how a page plugs
in (`OriginalCareerScreen.cs:379-386, 642-779`, `OriginalShell.cs:144-175`).

**Approach.** The ground is the Natural Earth raster (decision 23): a tool script crops the mainland
window and the Hawaii box out of the downloaded raster (given by path, never committed whole),
scales them and writes the two images under `CSVM/data/`, with a header file naming the source and
its public-domain terms. The nations from A2 are drawn semi-transparent over it in the same
projection. <TODO: the projection; a plain latitude/longitude window lets the script crop the
raster without reprojecting (recommended for the first cut), an Albers window looks more like an
atlas but needs the script to reproject the raster as well as the polygons>. <TODO: the polygons
drawn through the menu's own primitives; pins as rows the pointer, keys and pad reach>. Career
pages are temporary: fix breakage, don't polish.

**Later (polish, not this item).** The user's idea for the career's own UI: the map lies on a table,
like the scrapbook's background, and a small zeppelin figurine on a base moves over it on travel
(the gang's own model, or a scaled-down Pandora).

**Model recommendation.** <TODO>

**Verify.** <TODO: a coverage journey opening the map, picking a pin and travelling; a shot aid
`--menu=career:map`>.

**⚠ Traps.** Appending `OriginalScreen` values: check every module's `Owns` range.

## C22 ☑ The zeppelin page, and the port page's broker and shipyard

**Landed.** The zeppelin's page is the port's fourth page: the port's page plaque steps AMMUNITION,
MARKET, SELL, ZEPPELIN and back, so no `OriginalScreen` value was added. Its rows span the spread as
tables, one per module (the level, the next level's days and UPGRADE or `CareerState.UpgradeRefusal`,
the price from `UpgradeQuote`), and with the gas cells wrecked REPAIR AT YARD (`GasCellsRepairRefusal`,
$3,000, 3 days) and QUEUE FOR MECHANIC (24 h, $2,250, refused while queued, while the yard mends the
cells or with no mechanic aboard). Lines under the rows give the cells' state, the yard's work with its
days left, "Planes x of N on the hangar deck", "Crew x of N in the quarters" and the weekly upkeep.
`CareerFeature` gains `Upgrade`, `RepairGasCells` and `QueueGasCells`, each saving as the other
actions do. Every port page names the moored port, its region and "a shipyard" or "no shipyard" under
BACK, and "Broker in port: 60 % for salvaged parts." while `BrokerInPort`. The caps still grey the
market's airframe rows and the crew page's HIRE rows (a UI test pins both). `--menu=career:zeppelin`
poses the page at Hollywood with $10,000, the hangar deck at level 3, the gun deck at 2 and the cells
wrecked, so a live row, a top level, a short purse and both cell rows show; the coverage journey
`career-zeppelin` moors the gang at Hollywood with cash (the internal `MoorAt`) and starts the hangar
deck's upgrade by pointer, keys and pad.

Calls made while the user was away, **provisional, user to confirm**:
1. ZEPPELIN is not on the bridge. The bridge already holds nine plaques (MAP at slot -2 to MAIN MENU
   at slot 6, y 180 to 528) under the skip row; a tenth at slot 7 would stand at y 540, past the
   paper's foot at 533, and slot -3 overlaps the skip row. The zeppelin's content is the port page's
   fourth page instead. A bridge-only plaque pitch of 38 from y 156 would fit ten plaques if the user
   wants ZEPPELIN on the bridge.
2. The port page keeps its pages and gains the port's two foot lines; no page of its own for the
   broker.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A ZEPPELIN plaque opens a page listing the six modules with their levels, the upgrade
price and days at a shipyard, the working upgrade, and the gas cells with their repair. The port
page names the port, shows a broker's 60 % on marked parts while one is there, and the caps' refusals
read in the market and crew pages.

**Evidence (confidence: lead-only).** Decisions 10 to 12, 17, 19.

**Approach.** <TODO>. Career pages are temporary.

**Model recommendation.** <TODO>

**Verify.** <TODO: coverage journeys and a shot aid>.

**⚠ Traps.** <TODO>

# Wave D, the controls

## D31 ☐ The at-the-controls batch

**Goal.** The user flies one batch over a fresh career and a migrated phase 2 save, and gives a
verdict per item.

**Approach.** <TODO: the batch's steps once the items land: the map and a trip with an ambush, a
module upgrade, a near sortie's trapeze drop, relaunch and hookup, a far sortie, a base defence won
and lost, the broker, a thin world (C1B, C1C or C2B)>.

**Verify.** The user's verdicts, recorded per item.
