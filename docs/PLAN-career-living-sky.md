# Career mode, phase 5: the living sky

**ACTIVE PLAN** (written 2026-11-28). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers phase 5 of the career mode designed in [`career-mode.md`](career-mode.md#roadmap),
on top of phases 1 to 4 (`PLAN-career-loop.md`, `PLAN-career-wingmen-market.md`,
`PLAN-career-zeppelin-travel.md`, `PLAN-career-full-board.md`) on the career branch
`ccr-8016035e-a2d0lf`. The sky starts answering back. Contracts are offered by named factions and
aimed at named factions, and the gang's standing with each one moves with the work. Heat makes the
law close in, and fame opens better work. Rival pirate gangs run a weekly life of their own, and
their named aces remember the gang. Text events fire between sorties, the crew are paid by the
Articles and carry morale, and a crew member may turn traitor in flight. A third party may join a
sortie, an employer may double-cross the gang, and the debt collectors can end a career. The career
is a remake-only feature: nothing in it is a decode, and every number is a tune.

The plan also takes every item phase 4 deferred to phase 5: the "No questions" negotiation term,
standing adding negotiation points, recruiting and releasing Brig captives, the Greedy, Loyal and
"Ace of another gang" traits, persistent aces, a third party in sorties, the employer's
double-cross, and named employers. Out of scope: alliances between pirate gangs (the user: "That
could give us a story element later where pirate gangs join alliances"), more factions from the
lore beyond Instant Action's and the map's (added later as data), the Legends acts, co-op guests,
the career options and Ironman (phase 6), the smuggling run, recon, rescue and the air race wager.
This plan draws no `backlog` issues. Its substance is the design doc, the phase 5 grilling, and a
read-only code survey at af60f44ec (below, "What the code has today").

This plan starts on top of phase 4's landed code; phases 2 to 4 owe only their at-the-controls
batches, and their verdicts may land fixes on the career branch while this plan runs.

## Milestone goal

- Every contract names an employer faction and a target faction from a faction table that is
  data: Instant Action's livery groups with their kinds, and the map's lore nations, which own their
  ports.
- The gang holds a standing of -100 to 100 with each faction. A contract met raises the employer's
  and lowers the target's by less. Standing sets a faction's terms on the board, adds negotiation
  points, prices the shelves, refuses mooring when low, and sometimes brings a support flight when
  high.
- Heat (0 to 100, gang-wide, decaying weekly) brings a fee at 25, bounty hunters at 50, closed
  lawful ports and a hunted region at 75, and a law ace with a navy zeppelin at 100. Fame unlocks
  better employers and pilots. The "No questions" term trades points for less heat.
- Three or four of the lore pirate gangs are active rivals, each with a leader and lieutenants who
  are persistent named aces, a home region, a strength and a grudge, simulated weekly.
- About 15 data-driven events fire on arrival, at payday and on a trip, some leading to a sortie.
- The Articles set wages, shares or mixed pay; each crew member has morale, which can lead to
  leaving, mutiny and treachery.
- A missed debt instalment brings a warning, a second one brings the collectors, and losing that
  fight with the hull down ends the career.

**Phase 5 adds no new job type and no new world.** Its sorties are the existing jobs and base
defence with new parties in them; a new kind of contract waits for a later phase.

## Decisions (2026-11-28)

From the phase 5 grilling. The table is the authority when the prose contradicts it.

| # | Question | Decision |
|---|---|---|
| 1 | Scope | **All of it, one plan**: the roadmap's phase 5 plus every phase 4 deferral that hangs on it |
| 2 | Who standing is held with (only four employer kinds exist) | **Factions as data.** The user: "the "militias" from instant actions are mixture of pirate gangs and security corporations. i think only the hollywood knights are a real militia. They fly in there liverys. Every mission has two faction the one we fly for and against. reputation los should should be not as string as reputation gain, so if we want we can keep a balance. As the crimson skies lore is extensive we want to later add more factions". Each contract names an employer and a target faction; standing per faction; a loss smaller than a gain |
| 3 | Where rivals come from | **The lore pirate gangs from the faction data**, each career rolling the active ones, their home regions and named aces, in their own liveries. The user: "Sacred Trust or Sacred Trust Incorporated is a security company not a pirate gang" |
| 4 | How a career ends | **The collectors' fall ends it**: losing the collectors' fight with the hull down ends the career, with a final debrief and the save readable as finished. Every other base defence still cripples; Ironman (phase 6) adds the captain's death |
| 5 | Heat thresholds | **All four**: 25 the fee, 50 bounty hunters on the road and in sorties, 75 lawful ports closed and a hunted region (a raised ambush chance on trips there, no map entity), 100 a persistent law ace and a navy zeppelin in a base defence |
| 6 | How a third party fights | **By whom it hunts.** The user: "Bounty hunters after me=> join enemies, Bounty hunters could hunt the enemy pirate gang, they join my team. Pirate hunters/a 3rd pirate gang that attack everyone are in team 3. That could give us a story element later where pirate gangs join alliances. And if we have very good standing with a faction they sometime send us support." Alliances are later |
| 7 | A traitor wingman's fate | **Down or gone**, with the user's change: "but plane comes back wrecked in the hangar not in the salvage pool". Shot down: the plane comes home wrecked to the hangar, the traitor dies or goes to the Brig on a bail-out. Alive at the end: they fly off with the plane, which is lost, and join the rival who paid them as a named ace with a grudge |
| 8 | Events | **About 15, a few with sorties**: the design's six plus about nine tied to phase 5's systems; fired on arrival, at payday and on a trip (held until the zeppelin moors). Event sorties reuse existing jobs |
| 9 | The double-cross | **A hostile pickup in flight**: a hidden modifier like the ambush, rolled more on broker work and low standing; once the primary is met the employer's own flight attacks; beating it pays the fee plus their salvage and drops the employer's standing; a good radio room can reveal it |
| 10 | An ace after a fight | **Downed is out, escaped returns**: downed is killed, or captured into the Brig on a bail-out roll; an ace alive at the end comes back later with a skill point or a better plane and a grudge; the rival promotes a replacement over a few weeks. The user's change: "but dont end the gang. They get a new leader but loose the grude": beating a leader gets the gang a new leader and resets its grudge |
| 11 | When the collectors come | **After a warning**: the first missed debt instalment is a warning event (pay now with a penalty, or not); a second missed instalment while the first is unpaid sends the collectors, a base defence at the mooring; winning clears the penalty and leaves their wrecks as salvage |
| 12 | What standing changes | **Board, negotiation points, shelves, mooring and support**, with the user's change: "faction with bad standing offer contracts too so we can back into good standing. but at worse conditions". A disliked faction never offers nothing, only worse terms |
| 13 | Where the new state shows | **One new Reputation page** from the ledger (heat, fame, standing per faction, the rivals with their grudge and aces); the Articles and morale on the crew page; events in the existing message box with two or three buttons |
| 14 | Who owns a port, whose law heat answers to | **The map's nations are factions** of kind nation: each owns its ports and is the law there (the heat fee, the closed ports) and offers lawful work. British, Russian and German stay foreign factions in their liveries; a map nation with no Instant Action livery flies a default one. Heat stays one gang-wide number |
| 15 | Enemy airframes (the generator weighs its draw by the availability column, which `docs/org/hangar.md:106` decodes as the campaign unlock threshold, so the latest unlocks come most often: Warhawk 21 %, Hellhound 18 %, Firebrand 13.5 %; the user: "i see a lot of heavy planes") | **Each faction flies its own planes**: the target faction's enemies draw from its Instant Action group's aircraft list; a faction with no list (the map nations) draws from the airframes unlocked by the contract's threat. The user: "i want it on in phase 5" |
| 16 | Heat 75 with every port lawful (all eight ports belong to a nation, so closed lawful ports would refuse every trip and the hunted region could never be reached) | **Sky Haven is lawless**: the Colorado port answers to no nation, never charges the law's fee, never closes and never refuses a mooring, so a wanted gang can always run there to lie low; more lawless ports can come as data later |
| 17 | How many rivals (the design's three to five exceeds the four pirate gangs the data has) | **All four**: Black Hat, Black Swan, Medusa and Broadway Bomber are active in every career (`CareerTunes.RivalCount` 4). The user: "all four" |
| 18 | The debrief's "3 others -2" (a met contract lowered each of the employer's other enemies by 2, up to a dozen factions for a pirate employer) | **Drop the side effect**: a met contract moves the employer and the target only. The user: "Drop the side effect" |
| 19 | The relaunch refused a captain rolled badly hurt at the down, even one who bailed out (phase 3 decision 15) | **Badly hurt is out**: the rule stands. The user: "Badly hurt = out" |
| 20 | Pirate hunters needed a gate decision 6 did not name (a flat chance put them on pinned seeds at heat 0) | **From fame 10**, as B11 built it. The user: "10 fame for pirate hunters is ok" |

## ⚠ Read this before implementing anything

The survey found five places where the design and the code disagree. The decisions above settle
four of them; the plan follows the decisions.

### ⚠ Design against code

| # | The design says | The code does | This plan |
|---|---|---|---|
| 1 | The zeppelin falling ends the career (`career-mode.md` "Failure and how a career ends") | A lost base defence cripples it: about 25 % of the cash plundered, gas cells wrecked (`CareerState.cs:1548-1565`, phase 3 decision 17) | Decision 4: only the collectors' fall ends it |
| 2 | Standing per nation, corporation and militia; a "Rival gangs" employer row | Four `EmployerKind`s, no named powers; nations only in the UI's polygon data (`ContractBoard.cs:45-52`, `CareerNations.cs`) | Decisions 2, 3 and 14: a faction table |
| 3 | The Articles change pay at any port | `CrewMember.Wage` is `init`-only, fixed at hire (`CrewMember.cs:119-120`) | A5 makes the wage computed from the Articles |
| 4 | Events fire "during travel" | `Travel` is one atomic call (`CareerState.cs:384-399`) | Decision 8: a trip event is held until the zeppelin moors |
| 5 | The collectors come after a "missed payment" | `ServiceDebt` returns nothing; only an `Arrears` line marks a short charge (`Ledger.cs:112-142`) | A8 adds the missed-instalment fact |

The phase 3 base defence's contract names its employer `Militia` (`CareerState.cs:120-123`); a
base defence has no employer, and A1 gives it none.

### Confidence

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code** | the seams in every item's Evidence (survey at af60f44ec) | Confirm the line, then build. |
| **Direction sound, magnitude a judgement call** | none measured | |
| **Leads only** | every number and rule from the design and the grilling | Every rate, threshold and chance is a tune: propose it, mark it "provisional, user to confirm", and record it in the item's Landed section. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the code has today

Survey of the career worktree at af60f44ec (paths under `CSVM/src/` unless they start `docs/` or
`CSVM.Tests/`). None of standing, heat, fame, morale, rivals or events exists; the ledger holds the
debt and `ServiceDebt`.

**Save and calendar.**
- `CareerStore.Version = 3`, versions 1 and 2 still read (`Session/Career/CareerStore.cs:23-27`,
  `:211-215`). A new field is an optional key written when set and read with `TryGetProperty`, no
  version bump: the brig (`:181-195`, `:355-362`), `defence` (`:123-125`, `:328-330`). Restores go
  through `internal Restore*` (`CareerState.cs:1455-1531`). Tunes are never saved
  (`CareerState.cs:71`).
- Every day passes through `AdvanceDays(days, inPort)` (`CareerState.cs:1867-1896`): boards refresh,
  injuries count down, shipyard and shop work, and `Payday()` runs when `Day % 7 == 0`
  (`:1891-1893`). `Payday` (`:1922-1934`) charges wages (`WageBill`, `:87`), upkeep, then
  `Ledger.ServiceDebt` (`:1926`), then restocks shelves and recruits and rolls brokers.
- `Travel` (`:384-399`) quotes, rolls the ambush at departure, pays fuel, advances the trip's days
  in one go, `MoorAt` (`:396`), then sets `PendingDefence`.
- `PendingDefence` (`:116`) is the template for any blocking event: it short-circuits `NextEvent`
  (`:567`), refuses `Accept` (`:671`), `TripQuote` (`:370`) and `Wait`
  (`UI/Menu/CareerFeature.cs:121-130`); the bridge's skip label reads "FIGHT THE RAIDERS"
  (`UI/Menu/Original/OriginalCareerScreen.cs:1303-1308`). `CareerEventKind`'s order is the tie order
  (`CareerState.cs:10-26`).

**Employers and the board.**
- `EmployerKind {Nation, Corporation, Militia, Broker}` (`Session/Career/ContractBoard.cs:45-52`),
  saved by name (`CareerStore.cs:872`, `:896`), drawn as `dice.Range(4, 0, EnumCount-1)`
  (`ContractBoard.cs:184`) on the port seed's `"board"` stream keyed by `NextId` (`:177`).
- The director never sees the employer: `ContractFor` rebuilds the contract with `Broker`, id 0 and
  fee 0 (`CareerDirector.cs:457-458`); `CareerSortieSpec` carries job, threat, seed and seats
  (`Spec/SessionSpec.cs:134-135`).
- Gates: `ContractBoard.Refresh`/`Roll` take no state today; shelves and recruits `Restock` at
  `Payday`; `TripQuote`'s refusal chain (`CareerState.cs:368-375`); `NegotiationPoints` (`:243`).
- Other streams: `"shelf"`, `"market"` (`PortShelf.cs:62`, `:97`), `"recruit-pick"`, `"recruits"`
  (`RecruitPool.cs:28-38`), `"broker"` (`CareerState.cs:1429`), `"ace"` (`RolledAce.cs`),
  `"defence"` (`CareerState.cs:120-123`).

**Factions.** Instant Action's thirteen livery groups (`Mech3/InstantAction.cs:76-91`), with the
user's kinds:

| Faction | Kind |
|---|---|
| Black Hat, Black Swan, Medusa, Broadway Bomber | pirate gang |
| Blake Aviation, Hughes Aviation | corporation |
| Sacred Trust, Studio Security | security company |
| Hollywood Knight | militia |
| British, Russian, German | nation (foreign) |
| Fortune Hunter | the player's own (not a faction) |

The map's nations come from the polygons (`Session/Career/CareerNations.cs:19`, `:66`), loaded only
by the UI (`_career.Nations`, `OriginalCareerScreen.cs:2212`); `Port.Nation` names one for the three
ports the simplified polygons leave at sea (Kingdom of Hawaii, Pacifica, Nation of Hollywood;
`CareerPorts.cs:20-46`). `Mech3/MilitiaPaint.cs:13` resolves a militia's paint.

**Crew and the Brig.**
- `CrewMember` (`Session/Career/CrewMember.cs`): four skills (`:123-127`), `Experience` (`:106`),
  injury (`:108-113`), `Wage` init-only (`:119-120`), traits `[Flags]` Gunslinger 1, Careful 2,
  Hothead 4 (`:30-37`), saved by name (`CareerStore.cs:556`, `:606`). Recruits roll traits from
  `Traits[]` with `pick.Unit(2+t)` (`RecruitPool.cs:16`, `:41-47`), so an appended trait keeps the
  earlier draws. Readers: Hothead `CareerDirector.cs:1259`, Careful `CareerState.cs:1958-1959`,
  Gunslinger `SkillsOf` (`CareerDirector.cs:545-546`).
- A death goes `RollInjury` then `Dismiss` (`CareerState.cs:1725-1728`). Ground roles read through
  `BestFitSkill` (`:1951`).
- `Captive(Seed, Rank, Ransom)` has no skills (`Session/Career/Brig.cs:19`); ransom is the only
  action (`CareerState.cs:1015-1026`, UI rows `OriginalCareerScreen.cs:2071-2078`). A recruit is
  `CrewMember.Roll` (`CrewMember.cs:132`) plus `Enlist` (`CareerState.cs:723`), refused when
  `QuartersFull` (`:176`).

**In flight.**
- `FlightController.Team` has a setter (`Flight/Airframe/FlightController.cs:741-745`); the
  campaign's `SET_AI_TEAM` sets `rig.Team` and clears `gunner.Target`
  (`Session/Campaign/CampaignDirector.cs:2267-2271`).
- A career wingman sits in `_gang`, `_wingmen` and `_orders` with `AiEscort{Leader}` and
  `PrimaryTargetName = "player"` (`CareerDirector.cs:1256-1266`); its `AiSpawn` takes `Build:`
  (`:1248-1250`). `SpawnEnemy` spawns stock nodes on `EnemyTeam` (`:1291-1295`, `:1310`).
- Downs are tracked for `_enemies` only (`:1332`) and the objectives count `_enemies`
  (`:1493-1500`). `Post()` (`:2137-2143`) writes a HUD line. `AiVoiceDispatcher` keeps its own
  `Team` (`Flight/Ai/AiVoiceDispatcher.cs:313`); unread whether it follows a team change.
- Two different nonzero teams are hostile (`Flight/Weapons/AimAssist.cs:325-326`), and gunner
  acquisition uses that test (`Flight/Ai/GunnerAcquisition.cs:226`, `:406`): a team 3 is hostile to
  both sides with no engine change. The career is two-sided: `EnemyFlight` has no team
  (`Session/Career/MissionSpec.cs:72`), `BroadsideTargetTeam` is one value (`CareerDirector.cs:1729`,
  `:1759`), `ZeppelinRuntime.FriendlyFireTeam` one `int?` (`Session/World/ZeppelinRuntime.cs:144`,
  set at `Launch/OppositionStage.cs:256`). `CareerHull` carries a `Team` (`CareerDirector.cs:25`).

**Aces.** `RolledAce.Roll(contract)` is pure in the seed on `"ace"`, unsaved
(`Session/Career/RolledAce.cs:73-132`), rolled for Bounty and Duel (`MissionGenerator.cs:55-56`),
set as `MissionSpec.Ace` (`MissionSpec.cs:140`), regenerated by the director (`CareerDirector.cs:595`)
and spawned with stats, name and militia paint (`:1199-1214`, `:1288-1295`). `EnemyDown` has no ace
flag (`SortieResult.cs:57-58`).

**Base defence.** The trip's ambush roll (`CareerState.cs:393`, `:397`), then `NextEvent` returns
`BaseDefence`, then `TakeDefence` (`:711-720`) builds `DefenceContract` (`:120-123`); the generator's
`Defence` places two raider waves at the mooring (`MissionGenerator.cs:198-200`, `:211`); the debrief
calls `EndDefence(lost, gasbags)` (`CareerState.cs:1419`, `:1548-1565`); abandoning concedes it
(`:701-704`). `PendingDefence` is a `Port` only. Nothing in `CareerState` can end a career.

**Negotiation.** A new term touches the `Negotiation(Fee, Salvage, Expenses)` record and its
`Points` (`ContractBoard.cs:57-74`), `Accept`'s range check (`CareerState.cs:687`), the store
(`CareerStore.cs:879-884`, `:903`), `TermWords` (`OriginalCareerScreen.cs:209`), `Term` and `Spend`
whose `_ =>` arm is Expenses (`:1252-1263`), `TermText` (`:1267-1276`), the row layout (`:585-590`,
`:1636-1639`) and `CompleteSortie` (`CareerState.cs:1336-1424`).

**Choice UI.** `IOriginalScreenHost.RaiseDialog(message, icon, params OriginalDialogAnswer[])`
(`UI/Menu/Original/OriginalScreenHost.cs:66`) opens the message box with three button slots
(`UI/Campaign/CampaignBoards.cs:51-58`, `:481-498`); Fire (`OriginalCareerScreen.cs:1861-1873`) and
Scuttle (`:2391-2399`) use it. `CareerFeature.Change` saves after a state change
(`CareerFeature.cs:333-347`). The bridge's plaque column is full (`OriginalCareerScreen.cs:199-201`).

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

### Wave A, the career's state (engine-free)

1. ☑ Factions: the table, port owners, and an employer and a target on every contract
2. ☑ Standing: gains and losses, the board's terms, negotiation points, shelves and mooring
3. ☑ Heat and fame, and the "No questions" term
4. ☑ Rival gangs and persistent named aces, and their weekly simulation
5. ☑ The Articles, morale, and the Greedy, Loyal and rival-ace traits
6. ☑ Events: the data format, the triggers, and about 15 events
7. ☑ The Brig: recruit and release
8. ☑ The debt collectors and the end of a career
9. ☑ Enemies fly their faction's airframes

### Wave B, the sky in flight

11. ☑ Third parties: team 3, hunters on either side, and support flights
12. ☑ Rival aces in flight: bounty and duel targets, grudge appearances, escape and return
13. ☑ The double-cross
14. ☑ Traitors in flight, and ground crew sabotage
15. ☑ The collectors' attack and the heat-100 hunt
16. ☑ Event sorties and the mutiny fight

### Wave C, the pages

21. ☑ The Reputation page
22. ☑ The crew page's Articles and morale, the Brig's recruit and release, and events in the message box
23. ☑ The board and debrief: factions, standing, heat and fame changes; the career's end

### Wave D, the controls

31. ☐ The at-the-controls batch

## Dependency and parallelism notes

A1 blocks every other item (they all read factions). A2 and A3 need A1; A4 needs A1 (the gangs) and
reads A2's standing for its rivals' offers. A5 is independent of A1 to A4. A6 needs A2, A3 and A5 for
its outcomes; its engine can land first with money outcomes and the rest added as each lands. A7
needs A1 (a captive's faction) and A2. A8 needs A6 (the warning is an event). B11 needs A1 and A2
(support flights) and A3 (hunters). B12 needs A4 and B11 (grudge third parties). B13 needs A1, A2 and
B11's per-team bookkeeping. B14 needs A5 and A4. B15 needs A8, A3 and A4 (the law ace). B16 needs A6,
A5 and B11. C21 needs A2 to A4; C22 needs A5 to A7; C23 needs A1 to A3 and A8. D31 comes last.

⚠ **No appended enum value or new draw may move an existing roll.** The employer is drawn at the
`"board"` stream's index 4 (`ContractBoard.cs:184`); appending an `EmployerKind`, or drawing the
factions on that stream, re-rolls every new offer's employer and may shift later draws. The suites
pin `--career-seed=` sorties by job (`Testing/CareerSuites.cs`: patrol 14136 and 10, strike 70,
bounty 3, duel 129, client defence 662 and 38, assault 32, cargo raid 47, escort 9, ground defence
51, ambush 46). Draw factions, standing terms, third parties and the double-cross on new streams
(`"faction"`, `"third"`, `"cross"`) at fixed indices, keep the kind draw where it is, and re-run
every pinned suite after A1, B11 and B13.

File contention: `CareerState.cs`, `CareerTunes.cs` and `CareerStore.cs` are touched by every A
item (run them one at a time, A1 first); `CareerDirector.cs`, `MissionSpec.cs`,
`MissionGenerator.cs` and `Testing/CareerSuites.cs` by every B item; `OriginalCareerScreen.cs` by
every C item. A wave A item and a wave B item can run in parallel only with stated file ownership.

**Per-item file ownership** (paths under `CSVM/src/Session/Career/` unless named; "new" is a new
file the item owns alone):

| Item | Writes | Shares with |
|---|---|---|
| A1 | new `Factions.cs`, new `CSVM/data/career_factions.json`; `ContractBoard.cs` (`Contract` gains employer and target faction ids), `CareerPorts.cs` (port owner), `CareerNations.cs` (loaded where `CareerState` can read it), `CareerStore.cs`, `CareerState.cs` (`DefenceContract`) | every A item |
| A2 | new `Standing.cs`; `CareerState.cs` (`CompleteSortie`, `NegotiationPoints`, `TripQuote`), `ContractBoard.cs` (terms by standing), `PortShelf.cs`, `CareerStore.cs`, `CareerTunes.cs` | A1, A3 |
| A3 | new `Heat.cs` (heat and fame); `ContractBoard.cs` (`Negotiation` gains No questions), `CareerState.cs`, `CareerStore.cs`, `CareerTunes.cs`, `RecruitPool.cs` (fame) | A2 on `ContractBoard.cs` |
| A4 | new `Rivals.cs`; `CareerState.cs` (weekly tick, board vanishing), `CareerStore.cs`, `CareerTunes.cs`, `RolledAce.cs` (an ace from a roster) | B12 |
| A5 | new `Articles.cs`; `CrewMember.cs` (wage computed, morale, traits appended), `RecruitPool.cs`, `CareerState.cs` (`Payday`, `WageBill`), `CareerStore.cs`, `CareerTunes.cs` | |
| A6 | new `CareerEvents.cs`, new `CSVM/data/career_events.json`; `CareerState.cs` (`CareerEventKind`, `NextEvent`, a pending event), `CareerStore.cs` | A8 |
| A7 | `Brig.cs` (a captive's faction and skills), `CareerState.cs`, `CareerStore.cs` | A1 |
| A9 | `MissionGenerator.cs` (`WeightedAirframe`), `Factions.cs`, `CSVM/data/career_factions.json`, `Testing/CareerSuites.cs` and the generator tests (re-pins) | every B item on `MissionGenerator.cs` |
| A8 | `Ledger.cs` (the missed-instalment fact), `CareerState.cs` (a defence kind, the career's end), `CareerStore.cs`, `CareerTunes.cs` | A6 |
| B11 | `MissionSpec.cs` (`EnemyFlight` gains a team), `MissionGenerator.cs`, `CareerDirector.cs` (per-team downs, broadside targets), `Session/World/ZeppelinRuntime.cs` (friendly fire per team), `Launch/OppositionStage.cs`, `Testing/CareerSuites.cs` | every B item |
| B12 | `MissionGenerator.cs`, `CareerDirector.cs` (`SpawnEnemy` from a roster ace, the escape fact), `SortieResult.cs` (an ace flag on `EnemyDown`) | A4 |
| B13 | `ContractModifiers.cs` (the double-cross), `MissionGenerator.cs`, `CareerDirector.cs` | B11 |
| B14 | `CareerDirector.cs` (a wingman turns), `SortieResult.cs`, `Flight/Ai/AiVoiceDispatcher.cs` only if it must follow a team change | B11 |
| B15 | `MissionGenerator.cs` (`Defence` by kind), `CareerDirector.cs`, `Launch/OppositionStage.cs` (the navy hull) | A8 |
| B16 | `MissionGenerator.cs`, `CareerDirector.cs` (deserters on gang builds) | A6 |
| C21 | `UI/Menu/Original/OriginalCareerScreen.cs`, `UI/Menu/CareerFeature.cs` | every C item |
| C22 | `UI/Menu/Original/OriginalCareerScreen.cs`, `UI/Menu/CareerFeature.cs` | every C item |
| C23 | `UI/Menu/Original/OriginalCareerScreen.cs`, `UI/Campaign/CareerDebriefPage.cs`, `UI/Campaign/CareerSortiePages.cs` | every C item |

---

# Wave A, the career's state

## A1 ☑ Factions: the table, port owners, and an employer and a target on every contract

**Landed** in 0c7ecc443 (its message has the record and the provisional calls): `CSVM/data/career_factions.json` (the twelve Instant Action groups and the five port-owning map nations), `Factions.Assign` on the `"faction"` stream keyed by the contract's own seed, `Port.Nation` on every port, the target's livery on every enemy but the ace. `CareerState` reads no polygon file: each port's owner is a column a unit test keeps in agreement with the polygons.

**Verified.** `CareerFactionsTests` (every pinned seed keeps its job, threat and seed) and
`CareerPortsTests` pass, and the complete battery passes on the career branch at 86b2762f7 (9,513
units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** Every contract on every board names the faction that hires the gang and the faction it
works against, and each port has an owner faction. The faction list is a data file that later
factions extend with no code change.

**Evidence (confidence: traced for the seams, lead-only for the kinds).** Decisions 2, 3 and 14.
The thirteen Instant Action groups and their kinds are in "What the code has today"; their liveries
resolve through `MilitiaPaint` (`Mech3/MilitiaPaint.cs:13`). Map nations come from
`CareerNations` (`CareerNations.cs:19`, `:66`) and `Port.NationIn` (`CareerPorts.cs:23`), loaded today
only by the UI. The employer kind is drawn at `ContractBoard.cs:184`; the director rebuilds the
contract without it (`CareerDirector.cs:457-458`).

**Approach.**
- A committed `CSVM/data/career_factions.json`, read through `res://` like the ace names: each faction
  has an id, a display name, a kind (pirate gang, corporation, security company, militia, nation), a
  livery key (an Instant Action militia name, or none for the default), its enemies (faction ids), and
  the job types it offers. Map nations are rows of kind nation whose ids match the polygon names.
- `Port` gains its owner, the nation it lies in. `CareerState` reads the nations itself rather than
  through the UI.
- A contract keeps its `EmployerKind` draw untouched and draws its employer faction (of that kind,
  with lawful work from the port's own nation weighted up) and a target faction (one of the employer's
  enemies that suits the job) on a new `"faction"` stream at fixed indices. Saved as two optional ids;
  a version 3 save's offers roll theirs from their seed on load.
- The base defence's contract names no employer.
- The target faction flies its livery in the sortie through `CareerSortieSpec` (a new optional
  field), as the rolled ace's militia does.

**Model recommendation.** high: every later item reads it, and the draw stability is the trap.

**Verify.** Unit tests: every contract on a seed names an employer and a target from the table; the
target is an enemy of the employer; the same seed draws the same factions after a save and a load;
every pinned suite seed keeps its job, threat and seed. `-Filter career` passes.

**⚠ Traps.** Do not append to `EmployerKind` or draw on the `"board"` stream (the pinned seeds).
The faction names are the original's Instant Action labels and the lore's nation names, which the
code already ships; write no faction description text from the original's manuals. A faction table
read from a modding folder is out of bounds for tests.

## A2 ☑ Standing: gains and losses, the board's terms, negotiation points, shelves and mooring

**Landed** in 4d4055044 (its message has the record and the provisional tunes): `Standing.cs` (a met contract +10 employer, -6 target; a failure -4; the user dropped the -2 on each of the employer's other enemies: "Drop the side effect"), five tiers (hated, disliked, neutral, liked, trusted) setting the fee, `NegotiationPointsFor`, buy prices and stock at the owner's port, a trusted employer's richer threat and support roll (`Contract.Support`, the `"support"` stream), and `TripQuote`'s mooring refusal below -50. A neutral standing changes nothing.

**Verified.** `CareerStandingTests` pass, and the complete battery passes on the career branch at
86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** The gang has a standing of -100 to 100 with every faction, moved by the work it does, and
standing changes what each faction offers, at what price, and whether a port lets the zeppelin moor.

**Evidence (confidence: traced for the seams, lead-only for every number).** Decisions 2 and 12. The
seams: `CompleteSortie` (`CareerState.cs:1336-1424`), `NegotiationPoints` (`:243`), the
`TripQuote` refusal chain (`:368-375`), shelf `Restock` at `Payday` (`:1922-1934`), the board's
`Refresh`/`Roll` (`ContractBoard.cs`), which take no state today.

**Approach.**
- `Standing`: a map of faction id to an int clamped to -100..100, saved as optional keys, 0 for any
  faction not stored.
- A contract met raises the employer's standing and lowers the target's by a smaller amount, and
  lowers the employer's other enemies by less again (decision 2: "reputation los should should be not
  as string as reputation gain"). A failed contract lowers the employer's a little.
- The board: a faction's offers carry terms by standing. Below a threshold the fee shrinks and the
  negotiation points fall; a hostile faction still offers work (decision 12), never none. High
  standing unlocks its richer contracts (a higher threat ceiling).
- Negotiation: +1 point from 25, +2 from 60 with the employer, on top of phase 4's points.
- Shelves: a port whose owner likes the gang stocks more and sells cheaper; one that dislikes it
  sells dearer.
- Mooring: `TripQuote` refuses a port whose owner is below -50, with its own refusal reason.
- Support: the chance, from 60, that a contract for that faction brings a friendly flight, rolled on
  a new stream and carried on the contract for B11 to fly.
- Every number is provisional, user to confirm.

**Model recommendation.** high: many small rules on the economy's hot path.

**Verify.** Unit tests: a met contract's gain exceeds the target's loss; a -100 faction still offers
work at worse terms; the points at 25 and 60; mooring refused below -50 with the reason; a version 3
save loads at standing 0. `-Filter career` passes.

**⚠ Traps.** Standing must not change a board's draws for a career at standing 0 (the pinned seeds).
Terms are applied after the roll, not by rolling differently.

## A3 ☑ Heat and fame, and the "No questions" term

**Landed** in 57e9ab191 (its message has the record and the provisional tunes): `Heat.cs` (heat from broker work, a nation target, a cargo raid, prizes and being seen: a failed primary and each bailed enemy pilot; fame from a met primary, an ace and prizes), the law's fee from 25 on a payday moored at a lawful port, `HuntersOut` at 50, `PortsClosed` and the hunted region's own ambush roll at 75, `HuntOn` at 100, fame lifting some offers' threat and the recruits' band, and the fourth term No questions. Decision 16 made Sky Haven lawless (`Port.Lawless`), so heat 75 no longer closes every port. Not done: the design's "nation work lowers heat".

**Verified.** `CareerHeatTests` (Sky Haven lawless among them) and the four-term negotiation page
test pass, and the complete battery passes on the career branch at 86b2762f7 (9,513 units, 676
engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** The gang carries heat and fame. Heat rises with underworld work, captures and attacks on a
lawful nation's targets, decays weekly, and sets the law's response; fame rises with every success
and opens better employers and pilots. "No questions" trades negotiation points for less heat.

**Evidence (confidence: traced for the seams, lead-only for the rules).** Decision 5; the design's
"Standing, heat and the law" table. Negotiation's eight places are listed in "What the code has
today"; `Term`/`Spend`'s `_ =>` arm is Expenses (`OriginalCareerScreen.cs:1252-1263`), so a fourth
term needs explicit arms. Recruits roll at `Payday` (`RecruitPool.cs:28-38`).

**Approach.**
- Heat 0..100 and fame (an open count) on `CareerState`, saved as optional keys.
- Heat gains: broker work, a capture or boarding, a contract against a nation faction, and being seen
  (a sortie whose enemy escapes; `<TODO: what counts as "being seen" in a sortie's result>`). Weekly
  decay at `Payday` while the gang took no heat that week.
- Thresholds, read by later items: at 25 a lawful port (owner of kind nation) charges a weekly fee
  to look away while moored; at 50 the hunters (B11, and an event in A6); at 75 lawful ports refuse
  mooring and the region of the last heat gain is hunted (its trips' ambush chance raised); at 100 the
  hunt (B15).
- Fame: gains per met contract, ace kill and prize. It raises the board's threat ceiling and the
  recruits' skill roll.
- "No questions": a fourth `Negotiation` term; each point cuts the contract's heat gain by a share.
  An old save's contract reads 0 points on it.
- `<TODO: which targets count as civilian (the design's "attacks on civilian targets"); a cargo
  raid on a corporation is the obvious candidate>`.

**Model recommendation.** high.

**Verify.** Unit tests: heat gain per source; decay only in a quiet week; each threshold's effect
(the fee line, the refused mooring, the raised ambush chance on the hunted region's trips); the
fourth term saved, refused above the points, and applied at the debrief; fame raising the board's
ceiling. `-Filter career` passes.

**⚠ Traps.** The fourth term must not reshuffle the three phase 4 terms' save keys or a pinned
negotiation test. The ambush roll for the hunted region must not move an unhunted trip's roll.

## A4 ☑ Rival gangs and persistent named aces, and their weekly simulation

**Landed** in adf49ff9e (its message has the record and the provisional tunes): `Rivals.cs` (the active gangs rolled from the pirate-gang factions, `RivalCount` 4, all four by decision 17; strength, grudge, a leader and lieutenants as `RosterAce`s minted by `RolledAce.Mint`), the weekly `Tick` (growth, shrink, succession with the grudge reset, replacement, one take from a home-region board whose slot stays empty until it would have expired), `Weigh`, `Escape`, `Join` for B14, `Attach` for a RivalAce recruit, and `CareerState.SettleAce` for B12. A captured ace keeps its roster id in the Brig.

**Verified.** `CareerRivalsTests` pass, and the complete battery passes on the career branch at
86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A career has active rival gangs from the lore's pirate gangs, each with a leader and
lieutenants who are named aces kept for the whole career, a home region, a strength and a grudge
against the gang, all moving week by week.

**Evidence (confidence: traced for the seams, lead-only for the rules).** Decisions 3 and 10. The
census lists four pirate gangs (Black Hat, Black Swan, Medusa, Broadway Bomber). `RolledAce`
(`RolledAce.cs:73-132`) rolls a name, airframe, militia paint and skills, unsaved; its names come
from `CSVM/data/career_ace_names.json`. Payday is the weekly hook (`CareerState.cs:1891-1893`).

**Approach.**
- At a career's start (and on loading a version 3 save) roll the active rivals from the pirate-gang
  factions: `<TODO: the user's call: three of the four, or all four, since the design's "three to
  five" exceeds the four the data has>`. Each gets a home region, a strength, a grudge 0..100, a
  leader and two or three lieutenants.
- A persistent ace: a saved roster entry with a name, airframe, the gang's livery, skills (above any
  recruit, as `RolledAce`'s 7 to 9), a state (active, captive, dead, defected to the gang) and a
  grudge flag. `RolledAce`'s roll is reused to mint one.
- The weekly tick: each rival grows when left alone and shrinks when beaten; takes a contract from a
  board in its home region (an offer vanishes); replaces a lost lieutenant after a few weeks; a lost
  leader is replaced by a lieutenant and the gang's grudge resets to 0 (decision 10).
- Grudge rises when the gang downs a rival's pilot or ace, robs its prize, or flies against it.
- An ace's fate after a sortie (B12 reports it): downed is killed or captured (a bail-out roll), alive
  at the end returns later with a skill point or a better airframe and the grudge flag.
- The traitor who defects (B14) joins the roster of the rival who paid them.

**Model recommendation.** high: the largest new state of the plan.

**Verify.** Unit tests: the same seed rolls the same rivals and aces; a week's tick grows an
untouched rival; a lost leader's successor and grudge reset; a vanished offer; a version 3 save loads
with rivals rolled from its seed. `-Filter career` passes.

**⚠ Traps.** `RolledAce` stays pure for a contract that is not about a rival's ace; do not re-key
the `"ace"` stream (the bounty 3 and duel 129 pins). No original-game pilot names.

## A5 ☑ The Articles, morale, and the Greedy, Loyal and rival-ace traits

**Landed** in f51c395fd (its message has the record and the provisional tunes): `Articles.cs`, morale per member, shares as their own ledger line, the low-morale step in `SortieOrder.PilotOf`, leaving on arrival, `AngryCrew`/`MutinyBrewing` for A6, the weekly traitor roll on the `"traitor"` stream for B14, and `CrewMember.Rival` as the seam A4 fills. `Wage` is now `internal set` (the asking wage, a Greedy recruit's raised).

**Verified.** `CareerArticlesTests` pass, and the complete battery passes on the career branch at
86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** The captain sets the Articles (wages, shares or mixed) at the start and at any port; each
crew member has morale that moves with pay, wins, rest, deaths and travel, lowers their skill in
flight when low, and makes them leave or join a mutiny when very low.

**Evidence (confidence: traced for the seams, lead-only for the rules).** The design's "Wages,
shares and the Articles". `Wage` is init-only (`CrewMember.cs:119-120`); `WageBill` (`CareerState.cs:87`);
death at `:1725-1728`; skills in flight at `SortieOrder.PilotOf` (`SortieOrder.cs:195-198`) or
`SkillsOf` (`CareerDirector.cs:546`); traits `[Flags]` (`CrewMember.cs:30-37`) and the recruit's trait
draw (`RecruitPool.cs:16`, `:41-47`).

**Approach.**
- `Articles`: a mode and its rates, saved on the career. The hire wage stays as the member's asking
  wage; the paid wage and share are computed from it and the Articles.
- Shares: a percentage of each contract's pay and salvage sale, split among the crew at the debrief,
  as a ledger line of its own.
- Morale 0..100 per member, saved. Rises with pay met, a won sortie, a week in port, a well-kept
  zeppelin (`<TODO: what "well-kept" reads: the gas cells and modules' condition>`); falls with unpaid
  wages, a death in the gang, long trips, and a contract against the member's own code
  (`<TODO: which members have a code, and which contracts break it>`).
- In flight, morale below a line lowers a wingman's skills by a step through `SkillsOf`.
- Very low morale: the member leaves at the next port (a ledger note). Enough angry members at once
  raise A6's mutiny event.
- Traits appended after Hothead: Greedy (asks a bigger share and wage), Loyal (never joins a mutiny,
  never turns traitor), Ace of another gang (a rival's grudge attached, A4). The traitor chance per
  member (very small, rising as morale falls) is rolled here and read by B14.

**Model recommendation.** high.

**Verify.** Unit tests: each Articles mode's weekly bill and debrief share; morale moves per cause;
a low-morale wingman's skills drop; a leaver at the next port; Loyal never mutinies; appended traits
keep every earlier recruit's draw; a version 3 save loads at wages with morale at a starting value.
`-Filter career` passes.

**⚠ Traps.** The recruits' trait draw must keep its index for Gunslinger, Careful and Hothead. Morale
must not change a pinned suite's wingman skills (a suite career starts at the starting morale).

## A6 ☑ Events: the data format, the triggers, and about 15 events

**Landed** in d7e41c837 (its message has the record and the provisional tunes): `CSVM/data/career_events.json` read strictly by `CareerEvents`, fifteen events written for the remake, `PendingEvent` blocking Accept, Wait and Travel until `AnswerEvent`, rolled on the `"event"` stream at a payday spent moored and on a trip (the trip's first, then the arrival's), a 5-day cooldown, `PendingEventSortie` for B16, and `CareerTunes.Quiet` to switch events off.

**Verified.** `CareerEventsTests` pass, and the complete battery passes on the career branch at
86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** Between sorties, short text events fire on arrival at a port, at the weekly payday and on a
trip, each with two or three choices whose outcomes move money, morale, standing, heat or fame, and
some of which start a sortie.

**Evidence (confidence: traced for the seams, lead-only for the content).** Decision 8; the design's
"Between missions: events". The blocking template is `PendingDefence` (`CareerState.cs:116`, `:567`,
`:671`, `:370`; `CareerFeature.cs:121-130`); the arrival hook is after `MoorAt` (`:396`); payday at
`:1891-1893`; the trip is atomic (`:384-399`).

**Approach.**
- A committed `CSVM/data/career_events.json`: each event has an id, a trigger (arrival, payday,
  trip), conditions (heat, standing, morale, cash, debt, a crew trait, a module), weight, text, and
  two or three choices, each with outcomes (cash, debt, morale of one or all, standing with the
  port's owner or a named faction, heat, fame, a crew member leaving or joining, a sortie of a kind
  B16 knows).
- A `PendingEvent` on `CareerState`, saved, blocking as `PendingDefence` does, rolled on an
  `"event"` stream keyed by the day. A trip's event fires on arrival, ahead of an arrival event.
- About 15 events: the design's six (the leaking gas cell, the pilots' card-game debt, the
  stowaway, the merchant in distress, the collectors at the mooring, the film studio's camera plane)
  and about nine tied to this plan (the heat-25 fee offered as a bribe, bounty hunters on the road at
  heat 50, a faction's envoy at high standing, a rival's taunt or offer of a truce, a captive's plea,
  a crew member's grievance at low morale, the mutiny (A5's trigger), the radio operator's suspicion
  of a traitor, a deserter's return). Text is the remake's own.
- `<TODO: how often an event fires: a chance per trigger, a cooldown>`.

**Model recommendation.** high: a format other content will grow on.

**Verify.** Unit tests: the file loads and every event's outcomes are known kinds; a pending event
blocks Accept, Wait and Travel until answered and survives a save; each trigger fires on its hook;
the same seed and day pick the same event. `-Filter career` passes.

**⚠ Traps.** No event text from the original's manuals or scripts. An event must never fire inside a
pinned suite's flow unless the suite asks for one (the suites' careers start with events off or
seeded quiet).

## A7 ☑ The Brig: recruit and release

**Landed** in 2a3ae3008: a captive carries the contract's target faction (a captured ace its gang); `RecruitCaptive` rolls it on `"captive-recruit"` (a pilot stays a pilot, a captured rival ace joins with the RivalAce trait and Defects), `ReleaseCaptive` gives standing and fame and returns an ace to its gang; a ransomed ace returns too.

**Verified.** `CareerBrigTests` pass, and the complete battery passes on the career branch at
86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A captive in the Brig can be recruited into the crew or released, besides being ransomed.

**Evidence (confidence: traced).** `Captive(Seed, Rank, Ransom)` (`Brig.cs:19`); ransom at
`CareerState.cs:1015-1026`; `CrewMember.Roll` (`CrewMember.cs:132`), `Enlist` (`CareerState.cs:723`)
and `QuartersFull` (`:176`); phase 4 decision 4.

**Approach.** A captive gains a faction (the faction of the hull it came from; an ace captive keeps
its roster entry). Recruit rolls the member from the captive's seed and enlists it, refused when the
quarters are full; the member starts at a low morale. Release frees the captive at a port for a
standing gain with its faction and a little fame. A captured rival ace recruited becomes the "Ace of
another gang" with that gang's grudge.

**Model recommendation.** medium: small and well bounded.

**Verify.** Unit tests: recruit refused when the quarters are full; the recruit is pure in the
captive's seed; release raises the faction's standing; a version 3 save's captives load with no
faction and can still be ransomed. `-Filter career` passes.

## A8 ☑ The debt collectors and the end of a career

**Landed** in 1c32c0997: `ServiceDebt` reports the shortfall, the first miss raises the `debt-warning` event, a second while it stands sets a Collectors defence; `PendingDefenceKind` (Ambush, Collectors, Hunt) seeds each kind on its own stream; a collectors' win clears the warning, their loss with `SortieResult.HullLost` sets `Finished` and every action is refused; a payday at heat 100 raises the Hunt for B15.

**Verified.** `CareerCollectorsTests` pass, and the complete battery passes on the career branch at
86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A missed debt instalment brings a warning; a second one while the first stands sends the
collectors to the mooring in a base defence; losing it with the hull down ends the career.

**Evidence (confidence: traced for the seams, lead-only for the rules).** Decisions 4 and 11.
`ServiceDebt` returns void (`Ledger.cs:120-142`), `Arrears` at `:112-116`; base defence at
`CareerState.cs:711-720`, `:1548-1565`; `PendingDefence` is a `Port` (`:116`); `Ledger.cs:49`'s
comment names seizure a later phase.

**Approach.**
- `ServiceDebt` reports a missed instalment (paid less than due). A first miss raises the warning
  event (A6): pay now with a penalty, or not. A second miss while the first is unpaid sets a pending
  defence of kind Collectors at the mooring.
- `PendingDefence` gains its kind (Ambush, Collectors, the heat-100 Hunt for B15), each on its own
  seed stream so a collectors' fight never shares the ambush's `"defence"` seed.
- Winning clears the arrears' penalty; the collectors' wrecks go to the salvage pool.
- Losing with the hull down sets a career-over state: saved, every action refused, the career list
  shows it as finished. Losing with the hull up cripples, as today.
- `Ledger.cs:49`'s comment is updated.

**Model recommendation.** high: the only rule that ends a career.

**Verify.** Unit tests: a full payment is no miss; a first miss raises the warning; a second sets the
collectors; a won fight clears the penalty; a lost fight with the hull down ends the career and the
save reloads as finished; an ambush's base defence still only cripples. `-Filter career` passes.

**⚠ Traps.** The career store must never write `user://Careers` from a test. The career-over state
must not delete the save.

## A9 ☑ Enemies fly their faction's airframes

**Landed** in 5f10e7faa: `MissionGenerator.EnemyAirframes` draws each enemy uniformly over the target faction's Instant Action aircraft (`Factions.AirframesOf`), else over the airframes whose unlock threshold `CareerTunes.UnlockedByThreat` reaches (3, 7, 11, 15, 19 per skull, provisional: threat 1 is Devastator, Kestrel, Balmoral and Peacemaker, threat 5 all eleven). One draw on the old index; `CareerSortieSpec.Target` carries the faction so a menu sortie matches its board contract. No pinned seed needed a re-pin. `Cargo.FoundAirframe` still weighs a found plane by the threshold.

**Verified.** the enemy airframe cases of `MissionGeneratorTests` pass, and the complete battery
passes on the career branch at 86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical,
473.0 s).

**Original approach (kept for reference).**

**Goal.** A contract's enemies fly the planes their faction flies: Black Hat's Hoplites, Brigands
and Warhawks, Medusa's Brigands and Kestrels, the British Balmorals and Peacemakers. A faction with
no list flies the planes the campaign would have unlocked by the contract's threat.

**Evidence (confidence: traced).** Decision 15. `WeightedAirframe`
(`Session/Career/MissionGenerator.cs:363-378`) draws each enemy in proportion to
`HangarEconomy.Airframes[id].Availability` (`Flight/Hangar/HangarEconomy.cs:106-118`), which
`docs/org/hangar.md:106` decodes as the "availability threshold (campaign progress)" the hangar
dropdown compares campaign progress against (`FUN_00410120`). The weights are Hoplite 12, Hellhound
16, Balmoral 3, Bloodhawk 8, Brigand 6, Devastator 1, Firebrand 12, Fury 7, Kestrel 2, Peacemaker
3, Warhawk 19 (total 89). Each Instant Action group's aircraft are in `Mech3/InstantAction.cs:76-91`
(Hollywood Knight flies only the Firebrand). A1 puts the target faction on every contract and its
livery key is the group's name. `RolledAce` draws its own airframe by value
(`RolledAce.cs:124-141`) and is not this item's.

**Approach.** The generator takes the contract's target faction. An enemy draws uniformly over the
faction's airframes (its livery group's list in `InstantAction.Militias`, or an explicit list in
the faction row if one is added later); a faction with none, or no target, draws uniformly over
the airframes whose threshold the contract's threat unlocks (`<TODO: the threat-to-threshold map,
provisional>`). Every wave (initial, reserve, ambush, raid) draws the same way. The budget rule is
unchanged.

**Model recommendation.** medium: one draw, then the re-pins.

**Verify.** Unit tests: a Black Hat target's enemies are all Hoplites, Brigands or Warhawks; a map
nation's at threat 1 are all early unlocks; the draw is pure in the seed. Every pinned suite is
re-run, and a seed re-pinned only where its suite's checks depend on the enemy airframes (job,
threat and seed do not move). `-Filter career` passes.

**⚠ Traps.** Do not change the draw count per enemy: draw on the same `"mission"` index the
current draw uses, so only the airframe changes and every later draw (skill, position) keeps its
value. The availability column stays the campaign's unlock threshold; do not rename or reinterpret
it in `HangarEconomy`.
---

# Wave B, the sky in flight

## B11 ☑ Third parties: team 3, hunters on either side, and support flights

**Landed** in 7aefc6f15 (its message has the provisional tunes): `MissionSpec.ThirdParties` on the `"third"` stream (hunters on the enemy team from heat 50, pirate hunters on the gang's team against a pirate target from fame 10, a grudging home-region rival on team 3, the employer's support flight), inert until their time, downs counted per team, never an objective; `BroadsideOnHostiles` and `OwnTeamRefused` replace the single-team zeppelin fields. Gate suite `career-third-party`.

**Verified.** `CareerThirdPartyTests` and the gate suite `career-third-party` pass, and the complete
battery passes on the career branch at 86b2762f7 (9,513 units, 676 engine suites, 14 goldens
hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A sortie can carry a third party: bounty hunters after the gang on the enemy's side,
hunters after the enemy gang on the gang's side, pirate hunters or a third gang on team 3 against
everyone, and a support flight from a faction with high standing.

**Evidence (confidence: traced).** Decision 6. Any two nonzero teams are hostile
(`AimAssist.cs:325-326`, `GunnerAcquisition.cs:226`, `:406`); the career's bookkeeping is two-sided
(`MissionSpec.cs:72`, `CareerDirector.cs:1292`, `:1310`, `:1332`, `:1493-1500`, `:1729`, `:1759`;
`ZeppelinRuntime.cs:144`; `OppositionStage.cs:256`).

**Approach.**
- `EnemyFlight` gains a team and a faction (its livery). The generator adds a third-party flight on
  the `"third"` stream when heat is 50 or more (hunters after the gang, on the enemy team), when a
  rival with a grudge works the region (team 3), and when A2 rolled support (the player's team). A
  hunter after the enemy gang flies on the player's team when the target faction is a pirate gang.
- The director tracks downs per team; the objectives still count only the contract's enemy; a team
  3 or allied flight is never an objective. Downs of team 3 pay salvage and fame.
- The broadside and friendly fire learn more than one hostile team: a zeppelin fires on every team
  hostile to its own, and refuses rounds only from its own team.
- An allied flight escorts the captain as wingmen do but takes no orders.
- `<TODO: when in a sortie a third party arrives (at the start, at a time, at the primary)>`.

**Model recommendation.** high: the bookkeeping change touches every job.

**Verify.** A gate suite `career-third-party` on a pinned seed: a team 3 flight engages both the gang
and the enemy; the win counts only the enemy; an allied flight fights the enemy; a hunter flight on
the enemy team counts for no objective. Re-run every pinned career suite. `-Filter career`, `-Filter
zep` and `-Filter ai` pass.

**⚠ Traps.** A third party must not change a sortie without one (every pinned seed draws none at
heat 0 and standing 0). Zeppelin friendly fire is per team since phase 4's B12; keep the
`zeppelin-damage` suite's team set-up.

## B12 ☑ Rival aces in flight: bounty and duel targets, grudge appearances, escape and return

**Landed** in 5b03f1058: a bounty or duel against an active rival hunts one of its roster aces (`Rivals.Target`, `CareerAceSpec` on the spec), a grudging rival's team 3 flight is led by one, `EnemyDown.Ace` and `SortieResult.AcesAlive` feed `SettleAce` at the debrief, `Rivals.LawAce` mints the heat-100 law ace, and minting skips names already on a roster. The bounty 3 and duel 129 pins target Broadway Bomber, a rival, so they fly roster aces now.

**Verified.** `CareerRivalsTests`, `CareerBountyDuelTests` and `career-bounty-duel` (seeds 3 and 129
settling their roster aces) pass, and the complete battery passes on the career branch at 86b2762f7
(9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A bounty or duel against a rival names one of its living aces; a rival with a grudge may
send an ace into any sortie; an ace who escapes is reported back so A4 can bring them back better.

**Evidence (confidence: traced).** Decision 10. `RolledAce` and its spawn path (`RolledAce.cs:73-132`,
`MissionGenerator.cs:55-56`, `MissionSpec.cs:140`, `CareerDirector.cs:595`, `:1199-1214`,
`:1288-1295`); `EnemyDown` has no ace flag (`SortieResult.cs:57-58`).

**Approach.** A bounty or duel whose target faction is an active rival takes a living ace from that
rival's roster (carried on `CareerSortieSpec`, since the director rebuilds from the spec); other
contracts keep `RolledAce`. `EnemyDown` gains the ace's roster id and a bail-out fact; the result
names each roster ace alive at the end. A grudge-carrying rival's ace may lead B11's team 3 flight.
The heat-100 law ace (B15) uses the same path.

**Model recommendation.** high.

**Verify.** Unit and gate tests: a rival's bounty spawns that roster ace with its name and livery; a
downed ace is reported with its bail-out; an ace alive at the end is reported as escaped; a bounty on
a non-rival keeps the rolled ace (the bounty 3 and duel 129 pins hold). `career-bounty-duel` passes.

## B13 ☑ The double-cross

**Landed** in 6cbc0eabd: a hidden modifier on the `"cross"` stream rolled at the board (more on broker work and low standing) and saved on the contract, revealed as the ambush is, no ambush beside it; the employer's flight waits inert until the primary, turns ("DOUBLE-CROSS!") and holds the ending until downed or the captain gets home (the hookup near, 90 s far); the employer's standing nets -15. Gate suite `career-double-cross`.

**Verified.** `CareerDoubleCrossTests` and the gate suite `career-double-cross` pass, and the
complete battery passes on the career branch at 86b2762f7 (9,513 units, 676 engine suites, 14
goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** Some contracts hide a betrayal: once the primary is met, the employer's own flight arrives
and attacks the gang.

**Evidence (confidence: traced for the seams).** Decision 9. The hidden ambush is the precedent:
`EnemyWave.Ambush`, `MissionGenerator.WithAmbush`, `AmbushSuits`, and the radio's reveal
(`ContractModifiers.cs`, phase 4's B17 and A3).

**Approach.** A hidden modifier on the `"cross"` stream, more likely on broker work and on low
standing with the employer; revealed by the radio room as the ambush is. The generator adds a
wave in the employer's livery, held until the primary is met, then released hostile. The sortie is
won once that wave is down or the captain reaches home; beating it pays the fee and their salvage and
lowers the employer's standing. `<TODO: which jobs a double-cross suits (the duel and the defences
likely not)>`.

**Model recommendation.** high.

**Verify.** A gate suite on a pinned seed: the wave is held until the primary, then attacks; downed,
it pays the fee and salvage; the employer's standing drops. Every pinned seed draws no double-cross.

## B14 ☑ Traitors in flight, and ground crew sabotage

**Landed** in 5fa5ad163: `CareerState.Turncoat` puts a traitor wingman on the spec; the director warns ("RADIO: WINGMAN ON A PRIVATE CHANNEL"), turns it 5 s later onto the captain, and it counts for nothing; the debrief keeps a downed traitor's plane wrecked in the hangar (decision 7) or loses it to the paying rival through `Rivals.Join`; a traitor mechanic sabotages a gun at `Accept`, a traitor hand tips an ambush on `Travel`, a radio operator catches either; the voice dispatcher follows a team change. Gate suite `career-traitor`.

**Verified.** `CareerTraitorTests`, the live-team case of `AiVoiceDispatcherTests` and the gate
suite `career-traitor` pass, and the complete battery passes on the career branch at 86b2762f7
(9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A traitor wingman speaks a suspicious radio line, breaks formation a few seconds later and
flies as an enemy; a traitor among the ground crew sabotages a plane or tips off an ambush.

**Evidence (confidence: traced for the seams).** Decision 7. `FlightController.Team`'s setter and
`SET_AI_TEAM` (`FlightController.cs:741-745`, `CampaignDirector.cs:2267-2271`); a wingman in
`_gang`, `_wingmen`, `_orders` (`CareerDirector.cs:1256-1266`); `Post()` (`:2137-2143`);
`AiVoiceDispatcher.Team` (`AiVoiceDispatcher.cs:313`).

**Approach.**
- A5's traitor roll travels with the sortie. At a time the director posts the warning line (a HUD
  line and, if one fits, a voice line from the combat voice chain), then after a few seconds moves the
  wingman to the enemy team: out of the escort and order lists, its target cleared and retargeted to
  the captain. The turned plane counts as a down for no objective.
- Shot down: the plane comes home wrecked to the hangar (not the salvage pool); the pilot dies or
  goes to the Brig on a bail-out. Alive at the end: the plane and pilot are lost, and the pilot joins
  the paying rival's roster (A4).
- Ground crew: a traitor mechanic damages a plane before a sortie, or a traitor tips the ambush (a
  raised ambush chance on the next trip). A good radio operator catches either before the sortie
  (A6's suspicion event).
- `<TODO: whether a traitor always turns on a sortie it flies or rolls per sortie>`.

**Model recommendation.** high.

**Verify.** A gate suite on a pinned seed with a forced traitor: the warning line comes first, the
plane changes team after the gap, attacks the captain, and its down counts for no objective; the
debrief puts the wrecked plane in the hangar. Unit tests for the sabotage and the tip-off.

**⚠ Traps.** Check the voice dispatcher follows the team change before relying on it; if it does not,
the turned plane must not keep speaking as a friend.

## B15 ☑ The collectors' attack and the heat-100 hunt

**Landed** in f463ba797: `CareerDefenceSpec.Kind`; the collectors fly a security company's torpedo raiders in two waves at the mooring and their hull-down win ends the career through A8's `Finished`; the hunt adds `multiplayer1zep` as the navy hull 1,000 m off the mooring and the law's roster ace leading the first wave, won with every raider down. Gate suites `career-collectors`, `career-hunt`.

**Verified.** the kind cases of `CareerDefenceTests` and the gate suites `career-collectors` and
`career-hunt` pass, and the complete battery passes on the career branch at 86b2762f7 (9,513 units,
676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** The collectors' fighters attack the zeppelin at its mooring; at heat 100 a named law ace
and a navy zeppelin attack it.

**Evidence (confidence: traced for the seams).** Decisions 4, 5 and 11. The generator's `Defence`
(`MissionGenerator.cs:198-200`, `:211`), `CareerDefenceSpec` (`CareerDirector.cs:480-481`),
`CareerHull` with a team (`:25`), `OppositionStage.BuildZeppelins` with a hull list (phase 4's B12).

**Approach.** `Defence` takes A8's kind: Collectors fly their own flights (`<TODO: the collectors'
airframes and fit>`), Hunt adds a navy zeppelin as an enemy `CareerHull`
(`multiplayer1zep` or a world's own) and the law ace from B12's path. Both reuse the two-wave
release. The end of a lost collectors' fight with the hull down is A8's career-over.

**Model recommendation.** high.

**Verify.** Gate suites on pinned seeds: the collectors' waves at the mooring; the hunt's navy hull
and ace; a lost collectors' fight with the hull down ends the career at the debrief.

## B16 ☑ Event sorties and the mutiny fight

**Landed** in 232a7a6a7: the bridge's FLY THE EVENT row takes a pending event sortie as a contract (`TakeEventSortie`): the pilots' duel against a gang pilot in their own build, the merchant as a client defence or a cargo raid, the hunters as a base defence, the mutiny as the deserters in gang builds on the enemy team (escaping at 240 s); the camera plane rides the next contract and pays the studio if it lives. Gate suite `career-event-sorties`.

**Verified.** `CareerEventSortieTests` and the gate suite `career-event-sorties` pass, and the
complete battery passes on the career branch at 86b2762f7 (9,513 units, 676 engine suites, 14
goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** An event's choice can start a sortie: the pilots' duel, helping or robbing the merchant
in distress, the film studio's camera plane, and the mutiny fight against deserters stealing two
planes.

**Evidence (confidence: traced for the seams).** Decision 8; the design's events; the wingman
`AiSpawn` takes `Build:` (`CareerDirector.cs:1248-1250`), so gang builds can spawn on the enemy team.

**Approach.** Each event sortie maps to an existing job with a few fixed parts: the pilots' duel is a
duel against the gang's own pilot and build; the merchant is a client defence (help) or a cargo raid
(rob) on that world's hull; the camera plane is a bonus objective (a friendly plane kept alive) on the
next contract; the mutiny is a fight against two gang planes flown by the deserters on the enemy team,
whose planes come home wrecked if downed and are lost if they escape.

**Model recommendation.** high.

**Verify.** A gate suite per event sortie on a pinned seed; the deserters fly the gang's own builds
on the enemy team.

---

# Wave C, the pages

## C21 ☑ The Reputation page

**Landed** in 9dfad65d3: the ledger's REPUTATION page (heat, fame, the next threshold, standing per met faction with a tag of what its tier gives, the four rivals and their aces), both tables scrolling, BACK in the lower right corner; aid `--menu=career:reputation`.

**Verified.** the Reputation page test in `OriginalCareerTests` and the `career-reputation` coverage
walk pass, and the complete battery passes on the career branch at 86b2762f7 (9,513 units, 676
engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A new page from the ledger shows heat and fame, standing with every faction met so far, and
the active rivals with their strength, grudge and aces.

**Evidence (confidence: traced for the seam).** Decision 13; the plaque column is full
(`OriginalCareerScreen.cs:199-201`). The career UI is temporary: build it to work, not to look.

**Approach.** A page reached from the ledger, drawn with the career pages' existing widgets.

**Model recommendation.** medium.

**Verify.** A screenshot from `RunTests.ps1`'s hidden desktop, montage for the user.

## C22 ☑ The crew page's Articles and morale, the Brig's recruit and release, and events in the message box

**Landed** in f15fdf810: a pending event (the debt warning too) as the message box with numbered buttons, ANSWER THE EVENT on the skip row; the crew page's Articles rows and each member's morale; RANSOM, RECRUIT and RELEASE on each captive; a finished career refused in `CareerFeature.Change` and marked on every page and in the roster; aids `event`, `debt-warning`, `articles`, `brig`, `finished`.

**Verified.** the event box, Articles, Brig and finished-career tests in `OriginalCareerTests` pass,
and the complete battery passes on the career branch at 86b2762f7 (9,513 units, 676 engine suites,
14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** The crew page sets the Articles and shows each member's morale; the Brig rows offer
recruit and release beside ransom; a pending event shows in the message box with its two or three
choices.

**Evidence (confidence: traced for the seams).** `RaiseDialog` with three slots
(`OriginalScreenHost.cs:66`, `CampaignBoards.cs:51-58`, `:481-498`); the Brig rows
(`OriginalCareerScreen.cs:2071-2078`); `CareerFeature.Change` saves (`CareerFeature.cs:333-347`).

**Approach.** The Articles as a row of choices on the crew page; morale as a number per member;
recruit and release buttons on the Brig rows; the bridge raises a pending event's message box on
open, as the base defence's skip label does today.

**Model recommendation.** medium.

**Verify.** Screenshots from the hidden desktop; page tests for the Articles change, recruit, release
and an event's answer saved.

## C23 ☑ The board and debrief: factions, standing, heat and fame changes; the career's end

**Landed** in f2cd93a2d: offers read "employer vs target" with the employer's tier where it changes the terms; THE JOB adds "Standing terms" and a promised support flight, and its term rows no longer sit under ACCEPT; the briefing names both sides; `SortieOutcome` carries the standing, heat and fame moved and `SortieResult` the third parties met, which the debrief lists with each ace's fate, a traitor's fate, the double-cross and the collectors' end. It also fixed B14's debrief indexing after a traitor's plane leaves the hangar.

**Verified.** `OriginalCareerSidesTests` pass, and the complete battery passes on the career branch
at 86b2762f7 (9,513 units, 676 engine suites, 14 goldens hash-identical, 473.0 s).

**Original approach (kept for reference).**

**Goal.** A contract shows its employer and target and the standing terms; the debrief lists the
standing, heat and fame changes and an ace's fate; a career that has ended shows a final page.

**Evidence (confidence: lead-only).** Decision 13; the debrief page (`UI/Campaign/CareerDebriefPage.cs`).

**Approach.** Text lines on the existing pages; a final debrief page for the career's end, the
career list marking the save finished.

**Model recommendation.** medium.

**Verify.** Screenshots from the hidden desktop; page tests.

---

# Wave D, the controls

## D31 ☐ The at-the-controls batch

**Goal.** The user flies one batch over a career with standing, heat, rivals, events, morale and a
traitor, and gives a verdict per item and per provisional call.

**Approach.** One new menu career (`& $career --menu`, CAREER, a new career; it saves to
`user://Careers`), flown in this order, then a few seed launches. Each step names what to judge;
every number is a provisional call from the item's commit message.

1. **The board and the contract page** (A1, A2, A9, C23): offers name "employer vs target" with a
   tier in brackets; THE JOB shows "Standing terms" and a support flight when there is one. Fly a
   few contracts for one faction and against another: the Reputation page (ledger, REPUTATION) moves
   +10 / -6 / -2. Enemies fly their faction's planes (Black Hat's Hoplites, Brigands, Warhawks).
2. **Heat, fame and No questions** (A3, C21): take broker work and a cargo raid; heat climbs, the
   law's fee shows at 25 on a payday moored at a lawful port; No questions cuts the heat. Fame lifts
   some offers' threat and the recruits.
3. **The Articles and morale** (A5, C22): switch to SHARES on the crew page (in force from the next
   payday), watch the shares ledger line after a contract, morale per member, a low-morale wingman.
4. **Events** (A6, C22): wait and travel until events fire; answer two or three in the message box
   (numbered buttons). Fly one event sortie from FLY THE EVENT (B16): the merchant, or the pilots'
   duel.
5. **Rivals and their aces** (A4, B12): take a bounty or duel against a rival (Reputation page shows
   the four gangs and their aces); the debrief names the ace's fate; an escaped ace returns later.
6. **The Brig** (A7, C22): capture a crew (a cargo raid or an assault), then RECRUIT one captive and
   RELEASE another on the sale page.
7. **Third parties and the double-cross** (B11, B13): `& $career --career-seed=10` flies none; in
   the career, at heat 50 bounty hunters join; a revealed "Double-cross expected" contract turns its
   employer's planes after the primary ("DOUBLE-CROSS!").
8. **A traitor** (B14): needs a traitor in the crew (weekly roll, rare); if one turns, the radio
   warning, then the attack; the debrief keeps the wreck or loses the plane to a rival.
9. **The collectors** (A8, B15): run the cash out until an instalment is missed: the warning event,
   then a second miss sends the collectors; win once; lose once with the hull down (a throwaway
   career): "The career is over" on every page and in the roster.
10. **The hunt** (A3, B15): heat 100 raises the navy zeppelin and the law ace at the mooring.
11. **Sky Haven** (decision 16): at heat 75 every port but Sky Haven refuses the zeppelin.

Screenshots to judge first: `p5-c21\reputation.png`, `p5-c22\montage.png`, `p5-c23\montage.png` in
`Z:\CSVM\.claude\worktrees\career\.scratch\career-p3\`.

**Verify.** The user's verdicts, recorded per item.
