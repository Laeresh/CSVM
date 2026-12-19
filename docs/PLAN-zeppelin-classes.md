# Zeppelin classes

**ACTIVE PLAN** (written 2026-12-13). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers a general way to create zeppelins. A zeppelin class is one JSON file holding the
figures the Zeppelin Pilot's Journal prints for it, plus a shape block. One shared rules file turns
those figures into game numbers. One Blender generator builds the hull from a kit of shared parts,
and one generic rigger turns the model's named mount nodes into the records the original's zeppelin
runtimes already consume. Four classes are built on it (Chicago, Imperial, Echo, Stonewall), the
existing cargo zeppelin moves onto the rigger, and career jobs, the gang's own zeppelin, ambient
traffic and co-op career use the classes.

Out of scope: mod packs for zeppelins, team zeppelins as multiplayer match objectives, runway decks
(#616 stays parked), any effect of airframe material or gas type, fire spreading between gas bags,
traffic or new hulls in the campaign's missions, moving the original's zeppelins or their animations
onto the new parts, a zeppelin lab, reputation or bounty consequences for shooting traffic, and every
journal class beyond the four named. The journal is `Z:\CSVM\tmp\Zeps\Zeppelin_ Pilot's Journal - Google Docs.pdf`,
a local file that is not in the repository. Its pictures are separate image files under
`Z:\CSVM\tmp\Zeps\journal\images\`, equally local: Chicago is `image12.png`, Stonewall `image33.png`,
Imperial `image2.png`, Ridgerunner `image14.png`, and Echo has none. Each is a small side view, so it
gives proportions and where colour bands sit, not detail. `Z:\CSVM\tmp\Zeps\journal-outline.txt` is the
journal's text with each picture's position. An agent opens these with the Read tool and no other
program.

Wave F is an exploration, not an implementation: it settles how a class's sounds are handled (engines,
explosions, burning gas bags, sinking, the crash into the ground), from the original's own sounds or
from CC0 recordings, and ends in a decision by the user's ear. The sound work it leads to is written
as new items once that decision exists.

No item is drawn from a `backlog` issue. Two open points of PLAN-cargo-hull move into this plan (the
turret count and the trapeze and stern approach offsets); that plan's owed looks stay in it.
<TODO: re-read PLAN-cargo-hull's open points and strike the two that move here, in the commits that land A5 and B10.>

## Milestone goal

- A new zeppelin class is a class file plus a generated model, with no C# change.
- Engines, gas bags, gun turrets, flak turrets, broadside batteries, hangars with their plane
  generators, landing hooks and door and crane animations work the same on every class and on the
  cargo zeppelin.
- A class's game numbers follow from the journal's figures through one rules file that the generator
  and the game both read.
- Chicago, Imperial, Echo and Stonewall fly in career jobs, as the gang's own zeppelin, as neutral
  traffic and in co-op career, and can be spawned directly with `--zeppelin=<class>`.

**The original's zeppelin runtimes stay the only zeppelin runtimes.** A class feeds them records; it
never brings a second motion, damage, broadside, turret or generator path. The original's mission
zeppelins keep their decoded behaviour unchanged.

## Decisions (2026-12-13)

| # | Question | Decision |
|---|---|---|
| 1 | Where do a class's stats come from? | **Class numbers, role fills gaps.** A figure the journal prints for the class wins; a blank takes a fixed value from the class's role template and size class. |
| 2 | Which uses does the first version serve? | **Career jobs and sorties, ambient traffic, the gang's own zeppelin.** Team zeppelins as multiplayer objectives are out. |
| 3 | Which classes are built first? | **Chicago, Imperial, Echo, Stonewall.** Between them every subsystem and every use is exercised once. |
| 4 | How does a new zeppelin get its subsystems? | **Definitions feed the existing runtimes.** A generic rigger emits the records the original's data produces; `CargoHull.cs`'s hand rigging becomes that rigger. |
| 5 | Where does a class definition live? | **One JSON file per class**, `CSVM/data/zeppelins/<class>.json`. Not open to mods in this plan. |
| 6 | How is a class's model made? | **One generator driven by the class file**, assembling a kit of shared parts. A class needing a new part adds it to the kit. |
| 7 | What scale are hulls built at? | **Journal feet at true scale**, converted to metres. Echo takes 290 m, the middle of its printed range. |
| 8 | What happens to the cargo zeppelin? | **Keep its model, move its rigging.** `cargo_hull.py` stays; its hit points and mounts move to a class file; the generator adopts its node names; it is the rigger's regression check. |
| 9 | How do speed and engine figures map? | **Direct conversion.** Top speed is the band's upper mph in m/s (Slow 18, Average 27, Fast 34). A figure the journal marks with "?" is ignored. Engine count is the pod count and the pool count. Turn and acceleration limits come from the size class. |
| 10 | How do lift, armor, material and gas map? | **Lift sets bags, armor sets hit points.** Gas bags = lift tons / 60, one hull section each. Four armor grades multiply bag, engine and turret hit points. The lift band sets the climb limit. Material and gas are recorded and change nothing. |
| 11 | What does armor gate? | **Gas bags gated, parts open.** Each weapon has a penetration tier 0 to 3; a class's grade is the lowest tier that hurts its bags; a weaker hit does nothing. Heavy equals the original's `DAMAGES_ZEPPELIN` rule. Engines, turrets and cannons take any weapon. |
| 12 | Which weapon is in which tier? | **0: .30 and .40 cal. 1: .50 and .60 cal. 2: .70 cal and armor-piercing rockets. 3: torpedo and cannonball.** The weapon ids are a table in the rules file. |
| 13 | How do the journal's armor words map? | **"NA" is none, "Yes" is average, "Heavy" is heavy.** "Hardened Prow" and "Strafing Wire" are recorded with no effect. |
| 14 | How do the journal's turret lines become turrets? | **Literal mounts, two kinds.** Each listed turret is a mount where the journal places it; a gun turret has a calibre and single or double barrels, mapped to the nearest existing gun weapon; "rocket pods" and "AA Defence" are flak turrets. Deadliness is tuned through gunner accuracy, never by removing turrets. |
| 15 | How do siege guns become a broadside? | **A set is a battery on each flank.** A battery is one kit part with doors and the printed number of guns, 3 where none is printed. Calibre scales the existing cannonball's damage from a 4in baseline through a factor in the class file. |
| 16 | How do hangars work? | **A hangar part with a finite reserve.** One generator per hangar on the existing runtime; the journal's aircraft count is the class's reserve, shared across hangars; how many fly at once and which planes come from the job and the owner; the bay is destructible and wrecking it stops its launches. |
| 17 | How are animations authored and played? | **Blender animations in the model file, played by Godot's animation player.** The original's animations may be mapped onto this player later, outside this plan. |
| 18 | Which clock drives those animations? | **The sim clock.** A broadside fires when its doors are open in sim time. |
| 19 | What is a landing hook? | **Hook parts that carry their own approach.** Trapeze, side crane and stern crane each define their hook point and approach in the kit; a class file lists which hooks sit where. No runway decks. |
| 20 | When do cargo bay doors and cranes move? | **Driven by the hook's approach.** A crane deploys when a received aircraft enters its hook's approach and stows after; cargo bay doors are open while a plane hangs on one of the hull's hooks. |
| 21 | Which class flies in a career job slot? | **Role by job, class by seed and owner.** Each job lists accepted roles; the contract seed picks among that role's classes, preferring the owner faction's nation; the borrowed chapter route is kept; the original's hulls stay in the pool; a scenario's `type` names a class. |
| 22 | How does a class act on the gang's zeppelin? | **Class is the base, modules multiply.** The save holds the class; it supplies the hull and the base figures the module levels multiply. A career starts on Echo, the shipyard sells the others from a plain list priced by size class, and an older save reads as Echo. |
| 23 | What is ambient traffic? | **Neutral traffic in career and free flight.** Up to two extra zeppelins on chapter routes no slot uses, mostly civil, in a regional faction's livery, complete and neutral; one that is shot at fights back. Campaign missions are never touched. |
| 24 | How is a class painted? | **Owner's colours through class masks.** Four owner-kind masks per class, tinted with the owning faction's colours and logo. A class's pattern lives in its masks; its colours never do. |
| 25 | Do classes work in co-op career? | **Yes, in this plan.** The class per slot follows from the contract seed and the host's save; the gang's class is added to the session spec; the broadside event widens to one hull-animation event; launches and the reserve stay host-side. The protocol version rises. |
| 26 | Where does the derivation run? | **Journal sheet in the class file, one shared rules file.** `CSVM/data/zeppelins/rules.json` is read by the generator and the game; a class file may override any derived number; the game reads mount counts from the model and checks them against the file. |
| 27 | What proves a class is finished? | **Data tests, one suite, a spawn flag, the user's verdict.** Unit tests over every class file; one runtime suite with one class in the landing gate and all in the release tier; `--zeppelin=<class>`; a class closes only on the user's look verdict from a montage. |
| 28 | How is the work cut? | **One plan, waves that each fly.** |
| 29 | Do the zeppelin terms go in the glossary? | **Yes**, as an item of this plan. |
| 30 | How are a class's sounds handled? | **Explored in a follow-up wave.** Engines, explosions, burning gas bags, sinking and the crash into the ground each take either the original's sound or a CC0 recording; the choice per event is the user's, made after a survey of both. |
| 31 | Can a class choose its fin form? | **Yes.** The generator builds fins with the cargo zeppelin's own fin code and its forms (the six cross tails and the H tail); a class file's `shape` names one form, fixed for the class. A class whose picture shows a fin no existing form matches gets a new form in the shared table; the cargo zeppelin's own roll of tails does not draw from the new ones. `Z:\CSVM\tmp\Zeps\fins.png` is the user's sketch of the cross tails. |
| 32 | Does the hull-animation event bump the version? | **Yes, 0.10.** `config/version` is 0.10.0; a 0.9 build and this one refuse each other. |
| 33 | How does neutral traffic fight back? | **That hull turns hostile.** Traffic starts on the neutral team; the first damage from a player moves that one hull, its turrets and the planes it launches to the enemy team for the rest of the flight. Other traffic stays neutral. |
| 34 | Whose colours does traffic wear? | **Mostly the port's nation.** In a career sortie most traffic wears the nation of the port the sortie flies from, on that nation's classes where it has any; a seeded minority wears another nation or a corporation. Free flight has no port: a hull there wears its class's home nation, with the same sprinkle. |
| 35 | Which sound does each event take? | **The original's first, CC0 for gaps.** A class hull plays the original's sound wherever the original has one for the event. The one gap is a hull grounding over land, which takes a CC0 recording the user picks by ear. |
| 36 | Does a class hull need a launch or return film? | **Not now.** The hang and drop, and the end on the hook, stay as built until the user has flown them. |
| 37 | What does the gang's own hull wear? | **A livery the player picks.** The save holds a pattern and colours for the gang's hull, chosen on the zeppelin page from the existing faction patterns. |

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

### Wave A, class file, rules and rigger

1. ☑ Settle whether the generated-model reader can carry glTF animation tracks
2. ☑ Settle whether a co-op guest builds the cargo zeppelin through the host's path
3. ☑ Zeppelin terms in `CONTEXT.md`
4. ☑ Class file, rules file and their reader
5. ☑ Generic rigger, with the cargo zeppelin moved onto it
6. ☑ Armor grade as a weapon gate on gas bags

### Wave B, generator and kit, Chicago

7. ☑ `zeppelin.py`: hull, sections, engine pods, stand-ins, collision, debris, masks
8. ☑ `--zeppelin=<class>` spawn flag
9. ☑ Model animations played on the sim clock
10. ☑ Hook parts that carry their own approach, cranes and cargo bay doors driven by it
11. ☐ Chicago class

### Wave C, armament and hangars, Echo and Stonewall

12. ☑ Gun turret and flak turret parts
13. ☑ Hangar bay part with a finite reserve
14. ☐ Echo class
15. ☑ Broadside battery part
16. ☐ Stonewall class

### Wave D, Imperial and the suite

17. ☐ Imperial class
18. ☑ Runtime suite over the classes

### Wave E, uses

19. ☑ Career class choice by role, seed and owner
20. ☑ The gang's zeppelin has a class
21. ☑ Neutral traffic in career and free flight
22. ☑ Classes in co-op career

### Wave F, sound exploration

23. ☑ Survey what a zeppelin sounds like today, event by event
24. ☑ Survey CC0 recordings for each event
25. ☑ The user picks a source per event, and the sound items are written

### Wave G, follow-ups from the decisions

26. ☑ The gang's hull wears a livery the player picks
27. ☑ Class hulls play the original's zeppelin sounds
28. ☑ A CC0 sound for a hull that grounds over land

### Wave H, follow-ups from the user's look at the classes

29. ☑ Hangar bays and cranes sit attached, the trapeze built of girders
30. ☑ The side crane clears the hull and swings from a door
31. ☑ A class's siege guns are spread over its gas bags
32. ☑ Turrets sit on seats built for them
33. ☑ Strafe wires as an option of a hull
34. ☑ Gondolas have front windows and a streamlined form
35. ☑ The Imperial's gallery closes on the hull, with a bridge, a flush crane door and swept fins
36. ☑ Closed gallery ends, outlined hull doors and formed rudders

### Wave I, from the journal's pictures

37. ☑ Paint jobs after the journal's pictures
38. ☑ San Jacinto and Kyritz classes
39. ☑ Sealth and Legacy classes
40. ☑ A narrow painted band keeps a clean edge
41. ☑ Liberty class
42. ☑ Lean bows, straight rudder hinges, engine sizes
43. ☑ Ridgerunner, Altsoba, Paladin, Lorain and Stratoliner classes
44. ◐ Cleveland, Hercules, Machiavellie, Scimitar and Sentinel classes

### Wave J, polish from the user's flights against every class

45. ☑ The cargo hull's flak turrets look like flak turrets
46. ☑ Damaged hangars and gas bags do not smoke
47. ☑ Closed interiors and recessed bay doors
48. ☑ Guns clear of bay doors and windows facing down
49. ☑ The look of a new gallery, a deployed battery, a wrecked engine and the Lorain's hull
50. ☑ Ball turrets beside top turrets
51. ☑ The Liberty and the Lorain dock under cover
52. ☑ Engine turrets stop firing through their engines
53. ☑ The lab docks and releases in motion, and paints in Fortune Hunters' colours
54. ☑ A duel table of every class against every other

### Wave K, turrets and engines as placed parts (#652)

55. ☑ Mount points in the hull bake
56. ☑ A part kit baked once and painted like the hull
57. ☑ The rigger places parts on the mounts at load time
58. ☑ The class file picks a part per mount
59. ☑ A dead part shows its own wreck model
60. ☑ Checks: mounts, kit, node-name baseline, load cost

## Dependency and parallelism notes

A1 blocks B9 and decides its size. A4 blocks A5 and everything in Waves B to E. A5 blocks every item
that rigs a part (B10, C12, C13, C15) and every class item. B7 blocks every class item. B8 sits ahead
of the first class, earlier than the grilling's wave order placed it, because each class's look
verdict is taken through it. B9 blocks B10, C13 and C15, which all carry an animation. C12 and C13 block C14;
C12, C13 and C15 block C16. D18 needs at least one class from each of Waves B and C. Wave E needs D18
green. E22 needs A2's answer and lands last of Wave E, since E19, E20 and E21 each add state a guest must see.
Wave F needs at least one class flying through B8, so there is a hull to listen to; F23 and F24 are
read-only and run side by side at any time after that, and F25 needs both.

File contention: A5, B10, C12, C13 and C15 all extend the rigger, and B7, B10, C12, C13 and C15 all
extend `zeppelin.py` and the kit, so the part items run one at a time. A6 touches the zeppelin damage
code only and can run beside Wave B. E19, E20 and E21 touch the career director and session build and
run one at a time.

---

# Wave A, class file, rules and rigger

## A1 ☑ Settle whether the generated-model reader can carry glTF animation tracks

**Landed.** The generated-model reader carries no animation. `GeneratedModels.Read` parses each file with Godot's
`GltfDocument` (`CSVM/src/Mech3/GeneratedModels.cs:688-689`), keeps each mesh node's surfaces under its
node name and each empty's position (`:694-703`), and drops the node's own transform, the parent
hierarchy and the `animations` array. The kit's exporter writes none (`export_animations=False`,
`CSVM/data/city_models/city_blender.py:803-807`). Node names reach the runtime tree unchanged, so a
track can be retargeted by name. No `AnimationPlayer` exists under `CSVM/src`. The extension has three
parts: the kit exports named actions; the reader builds the file's animation library once through
`GenerateScene`, retargets each track to the built node and keeps each moving part's rest transform; a
manual-callback `AnimationPlayer` under the hull root is advanced from the sim step in the pattern of
`GeneratedModels.Step` (`:407`, `:500-514`). A moving part's Blender origin must sit on its hinge, since
every part pivots at the model origin today. Not checked: `GenerateScene`'s cost at load, the track path
format it writes, and how `export_apply` treats an object origin that is off the model origin.
The cargo zeppelin's propellers are not turned in code: `CargoHull.Spin` hides the blades and shows a
blur disc (`CSVM/src/Session/Career/CargoHull.cs:374-380`).

**Verified.** A read-only finding by an item agent. The orchestrator re-read the reader's parse, the
exporter's flags and `Spin`, and grepped `CSVM/src` for `AnimationPlayer`. Decision 17 stands; the
extension is estimated at about 100 lines of C#.

**Original approach (kept for reference).**

**Goal.** It is known how a generated model's Blender-authored animation reaches a Godot animation
player at run time, and what the reader lacks for it.

**Evidence (confidence: lead-only).** Decision 17 chose model-file animations. The cargo zeppelin's
model is loaded by the repo's own path (`GeneratedModels.Builder.AddNamed`, `CSVM/src/Mech3/GeneratedModels.cs:1166`,
then a gamez `SceneBuilder`; path from the session's mapping agent, not re-read), and nothing in this
session established that this path reads animation channels. The cargo zeppelin has no animation; its
propellers are turned in code.

**Approach.** Read the reader. If it drops animation channels, name the smallest extension: reading
node translation and rotation tracks into a Godot `Animation` on an `AnimationPlayer` under the hull.
Record the answer in B9's section.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** The finding cites the reader's lines. A disproof (the reader cannot be extended at
reasonable cost) goes back to the user as a decision, since it reopens Decision 17.

## A2 ☑ Settle whether a co-op guest builds the cargo zeppelin through the host's path

**Landed.** A co-op guest builds career hulls through the host's own code path from the host's inputs. The host
sends its `CareerSortieSpec` as JSON (`CareerCoop.Write`, `CSVM/src/Session/Career/CareerCoop.cs:117`),
the guest reads it back into a `SessionSpec` (`CareerCoop.GuestSpec`, `:94`) and runs the same
`GameSession` build, so `CareerDirector` fills the three slots on both ends and `CargoHull.Build` runs
with `Contract.Seed` and the employer or target faction on both ends (`CSVM/src/Launch/GameSession.cs:2839-2845`).
At run time the host sends path samples, pool health (world event `DestructibleHealth` = 3) and
cannon moves (`ZeppelinCannon` = 14, `CSVM/src/Net/NetMessages.cs:370`, `:421`), and nothing else per
hull; turrets and the broadside's fire are replayed locally. A world event is a fixed 16-byte
message of code, subject, integer argument and float value, so a hull animation travels as an index,
never as a name. There is no protocol constant: peers compare the major and minor of
`config/version` (`CSVM/project.godot:13`), so a wire change needs a minor version bump. A gang class
added to `CareerSortieSpec` (`CSVM/src/Spec/SessionSpec.cs:139-145`), set in `CareerSorties.SortieOf`
and written and read in `CareerCoop` reaches the guest by the same route. No co-op suite flies a cargo
raid outside C3, so the cargo zeppelin is on neither end of any co-op suite. Not checked: that host
and guest register `cargo_hull`'s pools in the same order, and whether co-op can launch a scenario,
whose text is not sent.
Two paths in this plan's earlier text are wrong: `GameSession` lives in `CSVM/src/Launch/`, and
`CargoHull.Own` does not exist (the entry points are `Record` and `Build`).

**Verified.** A read-only finding by an item agent. The orchestrator re-read the hull build in
`GameSession`, the two event ids, `CareerCoop`'s three entry points, `CareerSortieSpec` and the
version line.

**Original approach (kept for reference).**

**Goal.** It is known whether a guest's session builds a career hull from the same inputs as the
host's, which E22 relies on.

**Evidence (confidence: lead-only).** The mapping agent reported that the suite `net-coop-career-hulls`
(`CSVM/src/Testing/NetCoopCareerSuites.cs:404-435`) covers C3's `cargozep1` only, and that it did not
confirm the guest builds `CargoHull` through the same `GameSession` path (`GameSession.cs:2839-2844`).

**Approach.** Trace the guest's session build for a cargo raid outside C3. Record in E22's section
which inputs (contract seed, owner faction, hull choice) the guest already has.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** The finding cites the lines on both the host and guest paths.

## A3 ☑ Zeppelin terms in `CONTEXT.md`

**Landed.** `CONTEXT.md` has a "Zeppelin classes" section with fourteen entries: zeppelin class, role,
size class, mount, gas bag, section, armor grade, penetration tier, gun turret, flak turret, battery,
hangar bay, reserve and hook (with its three kinds: trapeze, side crane, stern crane). The entries
separate armor grade from the armor ledger that damage spends, a hangar bay from the Hangar where a
pilot picks a plane, a hook from the crate hook, and reserve from the original's dead `capacity` key.

**Verified.** No test covers a glossary. The entries wait for the user's read.

**Original approach (kept for reference).**

**Goal.** The glossary defines the terms this plan's code and files use: class, role, size class,
mount, gas bag, section, armor grade, penetration tier, gun turret, flak turret, battery, hangar bay,
reserve, hook kinds.

**Evidence (confidence: lead-only).** The mapping agent reported that `CONTEXT.md` has no zeppelin-part
terms and that its only zeppelin entry is "Balloon ring" (`CONTEXT.md:331-333`).

**Approach.** Add the entries with the `/domain-modeling` skill, taking each definition from the
Decisions table. Later items use these names for types, JSON keys and node names.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: no check was settled; the entries are read by the user.>

## A4 ☑ Class file, rules file and their reader

**Landed.** `CSVM/data/zeppelins/rules.json` holds every lookup, and `chicago.json`, `echo.json`,
`stonewall.json` and `imperial.json` hold their journal blocks with an empty `shape` and no overrides.
`CSVM/src/Mech3/ZeppelinRules.cs` parses the rules strictly and `CSVM/src/Mech3/ZeppelinClass.cs`
resolves a class file to one record (`ZeppelinClass.Resolve(file, bytes, rules)`), both engine-free.
The format page is `docs/formats/zeppelin-classes.md`. Resolved: Chicago 530.4 m, 18 m/s, 4 gas bags,
16 engines, armor none, reserve 48; Echo 289.6 m, 34 m/s, 2 gas bags, 4 engines, armor average, six
double .50 gun turrets, reserve 9; Stonewall 536.4 m, 18 m/s, 4 gas bags, 16 engines, armor heavy,
eight .30 and eight .50 gun turrets, two flak turrets, one battery of 3 guns a flank, reserve 48;
Imperial 560.8 m, 18 m/s, 7 gas bags, 18 engines, armor none, reserve 72.

A gun turret fires the AI gun of its calibre (`wep_130`, `wep_140`, `wep_150`, `wep_160`, `wep_170`), a
flak turret `wep_27`; every journal calibre has a weapon of its own. The armor-piercing rocket is
`wep_05`. The penetration tier table lists the player and AI guns by calibre, `wep_05`, the torpedo
`wep_14` and the cannonball `wep_28`; a weapon the table omits (the other rockets, the turret guns
`wep_23` and `wep_29`, the flak rocket) has no tier in Decision 12 and takes the gate's fallback.

A class's `role` is the journal's template name ("Civil Heavy Cargo" is `Cargo`), its `size` is the
size class its length falls in, and its lift band always comes from the role, since a class prints
tons. A role template keeps the lower end of each range the journal prints. The reader has no loader
from the game's data folder; A5 adds it.

First values, all TUNE and none from the journal: hit-point factor per armor grade 1, 1.25, 1.5, 2;
yaw rate and acceleration per size class from 15 deg/s and 4.47 (Extra Small) to 5 deg/s and 2 (Extra
Large); pitch rate per lift band 3, 5, 7 deg/s; tons / 60 rounds to nearest.

**Verified.** `dotnet test` over `CSVM.Tests`: 11029 passed, 0 failed, 6 skipped (the item agent's run);
`ZeppelinClassTests` alone, 23 passed, re-run by the orchestrator, which also checked the weapon ids
against the extracted weapon data. Not checked by any test: that a class's length falls inside its
named size class.

**Original approach (kept for reference).**

**Goal.** `CSVM/data/zeppelins/<class>.json` and `CSVM/data/zeppelins/rules.json` exist as formats
with a validating reader, and a class's resolved game numbers can be read in a unit test without the
engine.

**Evidence (confidence: lead-only).** Decisions 1, 5, 9, 10, 12, 13, 15 and 26 fix the content. The
patterns to copy are the plane-mod reader (`Flight/Hangar/ModPlanes.cs`, spec `docs/formats/mod-planes.md`)
and the scenario reader (`Session/Career/Scenario.cs`), both from the mapping agent's report. The
derivations settled in the session:

- Top speed in m/s from the band's upper mph: Slow 18, Average 27, Fast 34. A printed mph is
  converted directly. A figure printed with "?" is ignored.
- Gas bags = lift tons / 60, from Ridgerunner's "2 Gas Cells 120ton". Where two tonnages are printed
  (Echo "69/140ton") the larger is used: Echo 2, Stonewall 4, Chicago 4, Imperial 7.
- Length in metres = printed feet x 0.3048; a printed range takes its middle.
- Armor word to grade (Decision 13); grade to a hit-point factor on the cargo zeppelin's base values
  (bag 120, engine 70, turret 60, `CargoHull.cs:19-48` per the mapping agent).
- Weapon id to penetration tier (Decision 12); calibre to gun weapon; siege calibre to a cannonball
  damage factor with 4in as 1.
- A squadron is 18 aircraft (San Jacinto prints "18 aircraft(one full squadron)").

**Approach.** A class file has three parts: `journal` (nation, maker, role, size, and the printed
figures, verbatim enough to check against the PDF), `shape` (what the generator needs and the journal
does not print: profile, nose and tail style, fins, gondolas, which mounts sit where) and `overrides`
(any derived number). The rules file holds the bands, factors and tables above. The reader resolves a
class to one record of final numbers and refuses a file with an unknown key, an unknown role or a
figure it cannot resolve. Put the reader beside `Mech3/Zeppelins.cs`'s record so the rigger in A5
consumes its output. Write the format page under `docs/formats/`.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** Unit tests in `CSVM.Tests`: every class file under `CSVM/data/zeppelins/` parses and
resolves; each derivation above has one test with the journal's own figure as input; a malformed file
is refused with a message naming the key.

**⚠ Traps.** These magnitudes are TUNE and were not settled: the hit-point factor per armor grade, the
turn, acceleration and climb limits per size class and lift band, the point a blank stat takes inside
a role's printed range ("Slow - Average"), and the rounding of tons / 60. File each as a
`type:tuning` issue with a first value; do not present a first value as derived from the journal.
The weapon ids behind "armor-piercing rocket", ".40 cal" and ".70 cal" were not looked up in this
session. <TODO: read `docs/formats/weapons.md` and the weapon table for the ids before writing the tier table.>

## A5 ☑ Generic rigger, with the cargo zeppelin moved onto it

**Landed.** `Session/World/ZeppelinCatalogue.cs` reads `rules.json` and every class file under
`res://data/zeppelins` once, on first use, and hands the tier table to the gas bag gate.
`Session/World/ZeppelinRigger.cs` holds what was the cargo zeppelin's hand rigging: `Record(cls,
borrowed)` writes a class's hull onto a borrowed route, `Mismatch(cls, nodeNames)` refuses a model whose
part counts differ from the class, naming both, and `Rig(cls, hull, parent, world)` builds gun sites,
engine pools with their wreck swap and blur disc, gas bag pools with their burn front, the stand-in
ranges and the canvas shaders. A part kind is one row of its `Kinds` table: a node pattern, the class's
count and a rig function; flak turrets, batteries, hangar bays and hooks each add a row.

The cargo zeppelin is `CSVM/data/zeppelins/cargo_hull.json`. A class file's `"route_motion": true` keeps
the borrowed record's speed and limits, which is how the cargo zeppelin flies as before; the override
`keel_m` is the depth a dead hull sinks to. `CargoHull.cs` keeps the class's own remainder (its livery
and hangar-pattern table, the seeded crane, deck and tail, the logo panels, the hook point) at 214
lines, down from 491.

Open for the class items: a class without `keel_m` sinks until its node meets the ground; the blur
disc's radius and the burn front's scale are the cargo zeppelin's; a model's engine names are not
compared with the record's, only their count. The cargo zeppelin's class file carries placeholder
values where the journal format wants one (nation, maker, a `.30` calibre its AA gunner does not use).

Changed on the cargo zeppelin: a dead gas bag's three fires sit on its section's frame, computed from
the frame's box. Middle sections move under half a metre; the narrow tail section's fires sit about 10
m lower and further in, on its canvas, where they stood 4 m outside it.

**Verified.** `HullsAsBefore` in the `career-cargo-raid` and `career-cargo-hull-looks` suites builds
seeds 3 and 22 as a raid hull and a client hull and compares pools, hit points, turret and engine
counts, stand-in ranges and the seeded fittings against a print taken from the code before the move;
`TheRecordOnABorrowedRouteIsAsBefore` pins the record's fields the same way. The orchestrator's run on
the plan tree: 10882 unit tests passed, 6 skipped, and `career-cargo-raid`, `career-cargo-hull-looks`,
`net-coop-career-hulls` and `zeppelin-damage` passed with engine errors clean. The item agent's runs
also passed `career-raid-engines`, `zeppelin-gasbag-below-zero`, `zeppelin-broadside`,
`career-zeppelin-heights`, `career-borrowed-hulls`, `career-client-defence` and `-Quick`; one windowed
shard crashed in C5's client defence on an original hull and passed on its one re-run. Not run:
`career-escort` and the `career-worlds-*` suites. The pinned print does not cover fire points.

**Original approach (kept for reference).**

**Goal.** One rigger turns a resolved class plus its model's named nodes into the zeppelin record,
turret emplacements and damage pools the shared runtimes consume. The cargo zeppelin is rigged by it
from a class file and behaves as before.

**Evidence (confidence: traced for the node contract and the borrow, lead-only for the rest).** The
cargo zeppelin's node contract is `CSVM/data/generated_models/cargo_hull.py:1-37`: `envelope0..4` and
`frame0..4`, `leng1..4` and `reng1..4` with `_prop`, `_hub` and `_wreck`, `turret0..3` and `gun0..3`
with `_at` and `firepoint` empties, `crane_*` with `hookpoint_*`, `mid` and `far`, `collision0..n`,
`debris0..n`. `CargoHull.Record(borrowed)` replaces the hull on a borrowed chapter record at
`CSVM/src/Session/Career/CareerDirector.cs:428` and `:440`. From the mapping agent, not re-read:
`CargoHull.Build` (`CargoHull.cs:109-221`) rigs four turrets as `aagun>healthy>turret>gun>firepoint`
gun sites (`:236-279`), eight engine pools with a wreck swap (`:184-204`, `:375-404`), five gas-bag
pools with a burn front (`:206-217`, `:335-371`) and LOD ranges (`:282-294`); the shared runtimes are
`Session/World/ZeppelinRuntime.cs`, `TurretEmplacementRuntime.cs` and `Flight/Airframe/ZeppelinMotion.cs`.

**Approach.** Generalise the cargo zeppelin's node names into the contract every generated hull
follows, with counts read from the model (however many `envelope<n>`, engines and turrets it holds)
and checked against the class file. Move `CargoHull.cs`'s constants into `CSVM/data/zeppelins/cargo_hull.json`
and its rigging into the rigger. Keep what is the cargo zeppelin's alone (seeded cranes, deck and
tails, the faction to hangar-pattern table) as that class's own data or a small remainder. Replace
`CargoHull.Record` with the same operation for any class. Add the loader that reads `rules.json` and the
class files from the game's data folder, assign its tier table to `ZeppelinDamage.PenetrationTiers`, and
set each class record's `ArmorGrade`; that closes A6.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** `CargoHullModelTests` stays green. The career suites and `net-coop-career-hulls` that fly
the cargo zeppelin pass unchanged. <TODO: name the exact suites and take a before and after of a cargo
raid's hull (pool counts, hit points, turret count) so "behaves as before" is a measured statement.>

**⚠ Traps.** The cargo zeppelin's turret count is an open point of PLAN-cargo-hull ("the turret count
(2 to 4)", `docs/PLAN-cargo-hull.md:56`); moving it into a class file must not settle it silently.
Every generated `.cs` needs its `.uid` sidecar.

## A6 ☑ Armor grade as a weapon gate on gas bags

**Landed.** `ZeppelinDef.ArmorGrade` defaults to heavy and is never read from the original's
data. `ZeppelinDamage.MayDamageGasbag(weapon, grade)` returns exactly `weapon.DamagesZeppelin` at
heavy and `PenetrationTier(weapon) >= grade` otherwise; `PenetrationTier` reads the static table
`ZeppelinDamage.PenetrationTiers` and falls back to 3 for a `DamagesZeppelin` weapon and 0 for any
other. `ZeppelinRuntime.GateWeaponDamage` is the only caller and passes each hull's grade. Engines,
turrets and cannons are untouched. The cargo zeppelin's record inherits heavy from its borrowed chapter
record, so its gas bags accept what they accepted before.

`ZeppelinCatalogue.Load` assigns the rules file's tier table to `ZeppelinDamage.PenetrationTiers`, and
`ZeppelinRigger.Record` sets a class record's `ArmorGrade`.

**Verified.** `ZeppelinDamageTests`, 12 passed. The engine suites `zeppelin-damage`,
`zeppelin-gasbag-below-zero` and `zeppelin-broadside` passed on the item agent's tree. `RunTests.ps1
-Quick` on the merged tree: 2191 unit tests and 14 engine suites passed, engine errors clean. Not run:
the career suites that fire guns at a hull's gas bags; they act on heavy hulls, where the rule is the
original's.

**Original approach (kept for reference).**

**Goal.** A gas bag takes damage only from a weapon whose penetration tier is at least its hull's
armor grade. The original's zeppelins behave exactly as before.

**Evidence (confidence: traced).** The gate today is `ZeppelinDamage.MayDamageGasbag(WeaponDef weapon) => weapon.DamagesZeppelin`
(`CSVM/src/Flight/Airframe/ZeppelinDamage.cs:43`), with the comment at `:39-42` stating it gates the
gas-bag zones only and that engines, turrets and cannons are ordinary destructibles. Decisions 11 and
12 set the tiers.

**Approach.** Give the gate the hull's grade: a weapon passes when its tier is at least the grade,
with `DamagesZeppelin` weapons at tier 3 and a hull without a class at grade heavy, which reproduces
today's rule. Tiers come from the rules file by weapon id. A blocked hit does nothing.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** Unit tests on the gate for each grade against one weapon of each tier. The existing
zeppelin suites that fire torpedoes and cannonballs at the original's hulls (`Testing/ZeppelinSuites.cs`)
pass unchanged.

**⚠ Traps.** The gate covers gas bags only. Do not extend it to engines, turrets or cannons
(Decision 11).

# Wave B, generator and kit, Chicago

## B7 ☑ `zeppelin.py`: hull, sections, engine pods, stand-ins, collision, debris, masks

**Landed.** `CSVM/data/generated_models/zeppelin.py` builds a class's model from its class file and
`rules.json`, in the cargo zeppelin's node contract: `scripts\MakeVegetationModel.ps1 -Folder
generated_models -Species zeppelin -Class <class>`, with `-Fins <form>` for a trial build that is not
written into `models/`. `zeppelin_kit.py` holds the blocks both hull scripts share (the loft, sections
and frames, fins, nacelles, logos, debris, stand-ins, collision hulls, mask bakes, export, review
renders); `cargo_hull.py` imports it and writes the same ten files byte for byte. The generator refuses
a class with turrets or siege guns until those part kinds exist; `build()` marks where they go.

A class file's `shape` holds `beam`, `height`, `bow`, `stern`, `stern_power`, `stern_tip`, one `fins`
form, `gondolas` (their count must match the journal's), `engine_rows` (their counts a side must sum to
half the engines), `logo`, and the four `masks` as a base colour, a fin colour and banded areas. An
unknown or missing key and an unknown fin form are refused with the file and key. The fin forms are
the cargo zeppelin's seven, scaled by hull length and radius, and `fins_raked` (large, raked hard, its
tip trailing past the stern), added for Chicago.

Chicago is generated: 530.4 m, 4 sections, 16 engine pods in two rows of four a side, a long ventral
gallery and a nose car, 26 collision hulls, 9 debris parts, a 3.3 MB model with 4096 and 2048 atlases.
Its proportions are a reading of a 640 px side view. Open for B11: its upper and lower fins are the
same size where the picture's lower fin is larger, and a flank logo does not burn with its gas bag.

`CargoHull.LogoOf` gives every class its owner's logo, and a hull with no logo picture hides its
panels.

**Verified.** `git status` on the generator's tree shows the cargo zeppelin's ten model files
unmodified after two regenerations. `ZeppelinModelTests` reads each generated class model and checks
its sections and pods against its class file. On the merged tree the orchestrator ran 10883 unit tests
(passed, 6 skipped) and `zeppelin-class-flag`, `career-cargo-raid`, `career-cargo-hull-looks` and
`net-coop-career-hulls` (passed, engine errors clean), and flew `--zeppelin=chicago` on C1 in four
owners' colours, one per mask: the log wires 4 of 4 gas bags and 16 of 16 engines, and each capture
shows the hull painted with its logo. The user's look verdict on Chicago is owed (B11).

**Original approach (kept for reference).**

**Goal.** One headless Blender script builds a hull from a class file and the rules file and writes a
model that follows A5's node contract, with its atlases and four owner-kind masks.

**Evidence (confidence: traced for the pipeline's outputs, lead-only for the rest).** `cargo_hull.py`
builds on `coal_town`, `farms` and `model_kit` (`cargo_hull.py:39-52`), writes `models/cargo_hull.glb.bin`
with two atlases and `cargo_hull_mask_<layout>.jpg.bin` masks (`:1-37`), and runs through
`scripts/MakeVegetationModel.ps1 -Folder generated_models -Species cargo_hull -NoRender`. Decisions 6,
7, 8, 10 and 24 fix what the generator derives: length, section count from gas bags, engine pod
count, masks per owner kind.

**Approach.** A new `CSVM/data/generated_models/zeppelin.py` taking the class name, reusing
`cargo_hull.py`'s building blocks where they fit (envelope loft, frames, nacelle, stand-ins, collision
hulls, debris, mask bake) by moving them into a shared module that both scripts import.
`cargo_hull.py`'s output must not change. The shape block selects the profile, nose and tail, fin set
and gondolas. The engine pod is the first kit part.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** A unit test in the pattern of `CargoHullModelTests.TheFileHoldsEveryNamedPart` reads each
generated model without the engine and checks it holds exactly the mounts its class file lists.
`cargo_hull.glb.bin` is byte-identical before and after the shared module is split out.
<TODO: confirm the bake is deterministic enough for a byte comparison, or name the comparison to use.>

**⚠ Traps.** <TODO: the shape block's fields were not designed in the grilling; they are settled while
building Chicago and revisited at Echo and Stonewall.>

## B8 ☑ `--zeppelin=<class>` spawn flag

**Landed.** `--zeppelin=<class>[,<owner>]` puts one hull of a class 1200 m ahead of the player in plain
free flight, broadside on, at the player's height, on the enemy team with its turrets awake. `<owner>`
is a career faction id, `black-hat` without one. The hull borrows the flown mission's first zeppelin
record whose net resolves and flies that net (`OppositionStage.FlaggedZeppelin`). One warning line
refuses an unknown class (listing the known ones), a class with no model file, an unknown owner, a
world with no record to borrow, and a session that places zeppelins of its own (a campaign,
`--zeppelins`, `--zep=`, an Instant Action zeppelin run); the session still starts. A career ignores
the flag.

`CargoHull.Build(cls, parent, world, owner, ...)` is the build every class takes: read the model, paint
it through `<class>_mask_<layout>`, build it, rig it. The cargo zeppelin's own `Build` calls it and adds
its read-time rules, logo picture and seeded fittings. A journal class needs its model file, an atlas
named after the class and its four masks. The generic build still sits in `Session/Career/CargoHull.cs`.

**Verified.** The release-tier suite `zeppelin-class-flag` builds `--zeppelin=cargo_hull` on C1 and
checks one hull 1000 to 1400 m from the player with 5 gas bags, 8 engines and 4 turrets live on team 2,
and that an unknown class builds no hull while the session builds. The item agent's runs:
`career-cargo-raid`, `career-cargo-hull-looks`, `net-coop-career-hulls` and `zeppelin-class-flag` passed,
and `-Quick` passed with 2197 unit tests and 14 engine suites. The orchestrator opened the capture: the
cargo zeppelin in Black Hat colours, broadside, ahead of the player's plane over C1. Run on C1/IA1
only; generated stages, other missions and `--stage=empty` were not run.

**Original approach (kept for reference).**

**Goal.** `--zeppelin=<class>` puts a class ahead of the player in free flight, in a stated faction's
colours, so a class can be looked at without a career job.

**Evidence (confidence: lead-only).** The mapping agent found no CLI flag that spawns the cargo
zeppelin; it appears only through `--career-job`, `--career-seed` or `--scenario`. Decision 27 asks
for the flag.

**Approach.** Add the flag beside the existing free-flight flags and document it in `docs/cli.md`
(within the bullet cap). Build the hull through the rigger on a straight or circling route.
<TODO: the route and the faction argument were not settled.>

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** `--zeppelin=cargo_hull` shows the cargo zeppelin in a `--fly` session launched through
`RunProbe.ps1`, with a capture.

## B9 ☑ Model animations played on the sim clock

**Landed.** The kit's exporter writes a scene's actions and writes a scene without one exactly as
before. A generator script authors a moving part with two kit calls: `Z.hinge(obj, pivot)` puts the
object's origin on its hinge, and `Z.action(obj, name, "rotation"|"location", keys)` keys it from
its rest pose; objects that move together share one action name (`docs/tooling.md`, "Moving parts").
`GeneratedModels.Read` keeps a file's animations as one library, each track renamed to its file node,
and keeps the rest transform of every node a track moves; a file without animations reads as before.

`Mech3/ModelAnimations.cs` is the player and the seam. `Attach(hull, model)`, called from the build
every class takes, gives the hull one manual-callback `AnimationPlayer` per animation, so two play at
once; only the sim step advances them, gated on the session clock as `GeneratedModels.Step` is.
`ModelAnimations.Play(runtime, scope, name, backward)` and `Stop` play a generated hull's own
animation and pass any other hull to the animation runtime as before. The broadside's deploy and
retract and the enemy generator's doors go through it; a generated hull whose retract names its deploy
plays it backward.

The fixture is `hinge_box` (a box with a flap, action `open`, 90 degrees in 2 s), regenerated with
`MakeVegetationModel.ps1 -Folder generated_models -Species hinge_box -NoRender`.

A1's three open points: building the animation library costs 1.3 ms for the fixture, 14 ms for Chicago
and 23 ms for the cargo zeppelin, once per file that carries animations; a track path is the node's
name relative to the scene root, one track per keyed channel; the exporter writes a hinged object's
origin as its node translation with the mesh relative to it.

Open for B10: a child hung under a moving part through the reader's `parentOf`, and a mark parented to
a moving part, still take model-frame positions. Several objects sharing one action name is untested.

**Verified.** The suite `model-animations` (landing gate, under half a second) checks the fixture's
flap at rest, at its end pose after the animation's length in sim seconds, unchanged across a held
clock, and back at rest after playing backward. `ModelAnimationFileTests` asserts the fixture carries
`open` and that the cargo zeppelin's and Chicago's files carry no animation; both regenerate
unmodified. The orchestrator's run: 10886 unit tests passed, 6 skipped, and `model-animations`,
`zeppelin-broadside`, `zeppelin-class-flag`, `hangar-door-wake`, `generator-launch-climb-out` and
`net-coop-career-hulls` passed, engine errors clean. The item agent's run passed 17 suites, the other
generator suites and `instant-action-zeppelin` among them, and `-Quick`.

**Original approach (kept for reference).**

**Goal.** An animation authored in the generator plays on a generated hull when a shared runtime asks
for it by name, advances with the sim clock, and reports when it has finished.

**Evidence (confidence: traced for the callers, lead-only for the rest).** The broadside runtime plays
record-named deploy and retract animations and raises `CannonMoved` for co-op
(`CSVM/src/Session/World/ZeppelinRuntime.Cannons.cs:33-35`); the enemy generator runs `open_anim` and
`close_anim` around a wave (`docs/formats/mission-entities/enemy-generators.md`, the key table).
Decisions 17 and 18. A1's finding: the generated-model reader carries no animation. `GeneratedModels.Read` parses each file with Godot's
`GltfDocument` (`CSVM/src/Mech3/GeneratedModels.cs:688-689`), keeps each mesh node's surfaces under its
node name and each empty's position (`:694-703`), and drops the node's own transform, the parent
hierarchy and the `animations` array. The kit's exporter writes none (`export_animations=False`,
`CSVM/data/city_models/city_blender.py:803-807`). Node names reach the runtime tree unchanged, so a
track can be retargeted by name. No `AnimationPlayer` exists under `CSVM/src`. The extension has three
parts: the kit exports named actions; the reader builds the file's animation library once through
`GenerateScene`, retargets each track to the built node and keeps each moving part's rest transform; a
manual-callback `AnimationPlayer` under the hull root is advanced from the sim step in the pattern of
`GeneratedModels.Step` (`:407`, `:500-514`). A moving part's Blender origin must sit on its hinge, since
every part pivots at the model origin today. Not checked: `GenerateScene`'s cost at load, the track path
format it writes, and how `export_apply` treats an object origin that is off the model origin.

**Approach.** One seam where the shared runtimes play a named animation on a hull: the original's
hulls resolve it in the animation runtime as today, a generated hull resolves it to its
`AnimationPlayer`, stepped from the sim step, never from Godot's own process callback. The generator
exports each kit part's motion as a named animation.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: a harness check that a named animation on a generated hull reaches its end pose
after its length in sim seconds, and stays put while the game is paused.>

**⚠ Traps.** The sim clock runs at about half wall time late in some missions on the user's machine;
judge an animation's speed by sim time. A hash golden that includes a moving door must be pinned at a
frame where the pose is stable.

## B10 ☑ Hook parts that carry their own approach, cranes and cargo bay doors driven by it

**Landed.** Trapeze, side crane and stern crane are kit parts that the cargo zeppelin's script and the
class generator both build. Each kind's approach stands once in `rules.json` under `hooks` (`offset`,
`from`, `start_m`, `radius_m`), read by the generator and by `ZeppelinRules.Hooks`. A class file lists
its hooks in `shape.hooks` as `{kind, at, flank}` and its cargo bay doors in `shape.bay_doors`.
`Session/World/ZeppelinHooks.cs` holds a built hull's hooks and their motion: a crane swings out while
a plane is on its hook's approach, takes a plane only once it stands out, and stows after the docking;
the bay doors open while a plane hangs. `Site` boards on any hook through it, and an original hull's
fixed `hookpoint` counts as a side crane's. The reader now places a child or a mark in its parent's
frame, so a hook point rides its crane. Provisional lists: Chicago a side crane (0.55, starboard), a
stern crane and one bay door pair; Echo a trapeze; the cargo zeppelin keeps its three fittings, one
shown per seed.

First values of the approaches, for the user to judge at the controls: the trapeze
starts 450 m out, the side crane 700 m and the stern crane 560 m, each its swing at the boarding band's top speed; the
trapeze takes a plane from astern and 0.3 below within 80 m, the two cranes from dead astern within
120 m; the hook-on volume hangs 2.7 m above the deployed hook point. Swings: side crane 90 degrees in
4 s, trapeze 90 degrees in 3 s, stern crane 75 m of travel in 5 s.

The cargo zeppelin's model file changed in its cranes only: each crane is split into a base and a
moving arm with the same triangles, and its collision hull is renamed to the arm's. Its textures are
byte for byte as before.

Open: on Chicago the stowed stern crane leaves its hook showing as a thin line under the tail cone,
because the stern hook's height is the cargo zeppelin's. A crane's far stand-in range is measured from
its stowed pose. The game's reader does not check a hook's `flank` value; the generator does.

**Verified.** On the plan tree: build with 0 warnings; `RunTests.ps1 -Suite
'career-cargo-raid,career-cargo-hull-looks,zeppelin-class-flag,model-animations,net-coop-career-hulls,
net-coop-career-films,career-hookup,career-mooring,career-zeppelin-assault' -SkipGoldens` PASS (10897
unit tests passed, 6 skipped; 9 suites; engine errors clean). `career-cargo-raid` boards the cargo
zeppelin on seeds 47, 42 and 41, one per hook kind, and checks each crane stowed, out with its hook
point at the hook-on volume, and stowed again. `zeppelin-class-flag` swings Echo's trapeze and
Chicago's cranes and opens Chicago's bay doors. `model-animations` covers two parts sharing an action
and a mark under a moving part. The item agent's `-Quick` passed (2212 unit tests, 14 suites). The
orchestrator viewed the renders of each hook stowed and deployed and the three docking shots.

**Original approach (kept for reference).**

**Goal.** Trapeze, side crane and stern crane are kit parts, each with its hook point and its own
approach. Boarding and mooring work on any class that lists one, with no per-hull offsets. A crane
deploys when a received aircraft enters its approach and stows after; cargo bay doors stand open
while a plane hangs on one of the hull's hooks.

**Evidence (confidence: traced for the plan lines, lead-only for the code).** PLAN-cargo-hull places
the three fittings and their hook points (`docs/PLAN-cargo-hull.md:205-206`, `:211-227`) and states
that the 85 m approach offset belongs to the side crane and that the trapeze and the boom need their
own (`:227`). From the mapping agent: `Boarding.cs:9-65` holds the approach cone and `HookToApproach`,
`Mooring.cs:12-17` the trapeze launch and hookup, `Session/Campaign/LandingApproachRuntime.cs:12-18`
the original's landing approaches. Decisions 19 and 20.

**Approach.** Move the approach from `Boarding.cs`'s constants into the kit's definition of each hook
kind, and have the rigger emit it per hook on the hull. Trigger the crane and bay-door animations
(B9) from the approach's state. Apply the same to the cargo zeppelin's three fittings.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** A boarding on each hook kind in a seeded cargo raid (PLAN-cargo-hull names seed 47 for the
stern crane, `:438`). <TODO: the trapeze and stern approach offsets are the user's to judge at the
controls; add them to the batch of owed checks.>

**⚠ Traps.** Runway decks are out (#616). The cargo zeppelin's deck fitting stays as it is.

## B11 ☐ Chicago class

**Goal.** Chicago, a civil heavy cargo zeppelin, exists as a class file and a generated model and
flies through `--zeppelin=chicago`.

**Evidence (confidence: traced to the journal).** The journal prints: role Civil Heavy Cargo, size
1,740ft, speed "16 Engines Inferior", lift 240, armor NA, weapons NA, usable space "2 Gondolas, 48
Aircraft", maker Good Year Akron Shipyards, Industrial States of America; its picture shows a blunt
cylinder with a swept two-fin tail, a long ventral gallery and a small forward car. Derived: 530 m, 4
gas bags, 16 engine pods, armor none, no turrets, no battery.

**Approach.** Write `chicago.json`, build the model, add hooks from B10.
<TODO: which hook kinds Chicago carries and where; the journal prints none.>
<TODO: whether "48 Aircraft" on an unarmed cargo class is a launching hangar's reserve or cargo; if a
hangar, Chicago waits for C13.> <TODO: top speed, since the class prints no mph and the Cargo role
prints "Slow - Average".>

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** A4's and B7's unit tests cover the file and the model. The class closes on the user's
look verdict from a montage (several distances, each owner kind's livery), asked with
AskUserQuestion after the captures have been viewed.

# Wave C, armament and hangars, Echo and Stonewall

## C12 ☑ Gun turret and flak turret parts

**Landed.** The generator places a class's turret mounts in class-file order, gun and flak counted
apart as `turret<n>` and `flak_turret<n>` from 0, each in the cargo zeppelin's turret node shape. An
`engine` mount sits on a pod, in the rigger's pod order (port 1 to N, then starboard 1 to N); `nose`
sits in the bow, `tail` at the stern looking aft, `dorsal` along the back, `gondola` under the cars in
turn. A gun turret is a cupola with one or two barrels, a flak turret a drum with a six-rocket rack.
The generator refuses more engine mounts than pods, more than one nose or tail mount, and a gondola
mount on a class with no car.

The rigger's `Arm` writes each mount's weapon and barrel count onto its gun site, and
`TurretController.BuildEmplacements` reads them only where present, so the original's emplacements
are untouched. A double turret halves its refire window through the existing `SplitRefire(2)`, the
original's rule for a twin turret slot, and fires from one point between its barrels. Each turret has
its own pool at the class's turret hit points. The flak turret is one more row of the rigger's `Kinds`.
The cargo zeppelin builds with `chapterGuns: true` and keeps the chapter AA gun at its rate.

Echo is generated on a provisional shape the user has not approved, taken from the journal's
Ridgerunner picture: 289.6 m, beam 48, the rounded cross tail, one car under the bow, two pods a side,
six double .50 gun turrets (four on the pods, nose, tail), 2 sections, a 1.9 MB model. It has no
hangar bay and no hook yet (C13, C14).

Open: no class carries a flak turret until Stonewall (C16), so flak is proven by a trial build
(`MakeVegetationModel.ps1 ... -Class echo -Flak`, written outside `models/`) and a unit test over node
names, not by a firing check. No class uses a dorsal or gondola mount.

**Verified.** `zeppelin-class-flag` builds `--zeppelin=echo`: six pooled turrets awake on the hull's
team, each firing `wep_150` at half the refire, one shot dead goes quiet while five stay alive; it also
asserts the cargo zeppelin's turrets keep the chapter gun. `ZeppelinModelTests` checks Echo's turret
census and the flak node names. The cargo zeppelin's and Chicago's model files regenerate unmodified.
The orchestrator's run on the merged tree: 10888 unit tests passed, 6 skipped, and
`zeppelin-class-flag`, `model-animations`, `career-cargo-raid`, `career-cargo-hull-looks`,
`net-coop-career-hulls`, `world-turrets` and `zeppelin-broadside` passed, engine errors clean. The item
agent's run passed 15 turret, cargo and zeppelin suites and `-Quick`. The orchestrator opened Echo's
broadside, an engine turret close-up, the flak nose turret and the game capture. Owed: the user's look
verdict on Echo and on both turret parts.

**Original approach (kept for reference).**

**Goal.** A class file's turret mounts become working gun turrets (calibre, single or double) and
flak turrets on the hull, driven by the existing turret runtime.

**Evidence (confidence: traced for the weapons, lead-only for the rigging).** `docs/formats/turrets.md:444-447`
lists the turret weapons in the install: `wep_29` turret gun, `wep_27` AA flak rocket, `wep_23`
turret gun (multiplayer), `wep_30` 30-cal and `wep_60` 60-cal. From the mapping agent: turrets are
`ai.zrd` TURRET emplacements whose nodes sit under the hull (`TurretEmplacementRuntime.cs:11-22`,
`docs/formats/turrets.md:15-36`), fanned onto teams by `FanTeamsOntoTurrets` (`ZeppelinRuntime.cs:205-224`),
and the cargo zeppelin carries gun turrets only. Decision 14.

**Approach.** Two kit parts with the cargo zeppelin's turret node shape. The rigger emits one
emplacement per mount with the weapon the rules file maps its calibre to; a double turret has two
barrels. Mount places are the journal's: engine pod, nose, tail, gondola.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: a harness check that each mount kind fires its weapon at a hostile in arc and stops
when its pool is spent.>

**⚠ Traps.** A flak burst beside the emplacement that fired it reaches its neighbours
(`docs/formats/turrets.md:413-416`); sixteen turrets on one hull sit close together. The journal's
.40 and .50 calibres have no weapon of their own in the table above; the nearest-weapon mapping is
TUNE.

## C13 ☑ Hangar bay part with a finite reserve

**Landed.** A hangar bay is one kit part: `hangar<i>` with its hull `col_hangar<i>`, its burnt casing
`hangar<i>_wreck`, two door leaves `hangar<i>_door_l` and `_r` and the launch mark `hangar<i>_origin`.
It sits in the gondola floor at its station, or under the keel where no gondola is. The action
`open_hangar<i>` swings both leaves 90 degrees down in 2.5 s. A class places its bays in
`shape.hangars` (`at`); the generator refuses a bay on a class with no reserve. The rigger's hangar row
gives each bay a damage pool at the class's engine hit points, and `ZeppelinRigger.Bays` writes one
plane generator record per bay on the existing generator runtime: `healthy` names the bay, the door
action is its open and close animation, and a launch is held under 100 m. The class's reserve is one
`LaunchReserve` shared by the hull's bays (`EnemyGeneratorDef.SharesReserve`): a credit fills it once
and a launch from any bay spends one. A generator without the flag keeps a budget of its own, so the
original's records behave as before. The `--zeppelin=` hull launches its owner faction's airframes in
turn, two in the air at once, on the enemy team.

Stonewall has one bay at 0.35 and a trapeze at 0.62; Chicago has one bay at 0.45 in its gallery's
floor. Both are provisional.

Open: the bay's size, its pool and the launch timing are first values. `max_active` is per bay, so a
class with two bays flies twice as many at once. A hull whose route flies under 100 m never launches.
In a career job a bay launches nothing yet; the job's escort and roster reach it with the career items.

Every journal class now carries a bay: Chicago one at 0.45, Stonewall one at 0.35, Echo one at 0.32 under
its keel behind the car, and Imperial two in its gondola floors at 0.33 and 0.76 on one reserve of 72.
Echo's and Imperial's stations are first values the user has not looked at.

**Verified.** On the plan tree: build with 0 warnings; 10907 unit tests passed, 6 skipped; `RunTests.ps1
-Suite 'zeppelin-hangar-bay,zeppelin-class-flag,generator-callback-credit,generator-launch-climb-out,
generator-launch-danger-zone,generator-launch-dedg,generator-roster-params,
generator-sub-kill-disables-bay,generator-takeoff-run,hangar-door-wake,zeppelin-broadside,
model-animations,career-cargo-raid,net-coop-career-hulls,career-hookup,career-zeppelin-assault'
-SkipUnits -SkipGoldens` PASS (16 suites, engine errors clean). The new release-tier suite
`zeppelin-hangar-bay` checks that a bay's doors open, that exactly the reserve launches and no more with
at most `max_active` in the air, and that wrecking the bay stops launches with reserve left. The item
agent's `-Quick` passed (2219 unit tests, 14 suites). The orchestrator viewed the bay shut and open on
both classes and an in-game capture of Stonewall with its bay and trapeze. No capture shows a plane
leaving the bay.

**Original approach (kept for reference).**

**Goal.** A hangar bay on a class launches the owner's planes through its doors until the class's
reserve is spent or the bay is wrecked.

**Evidence (confidence: traced).** `docs/formats/mission-entities/enemy-generators.md` documents the
generator: `max_active`, `wave_size`, `wave_period`, `ind_period`, `open_anim` and `close_anim`,
`origin`, `rotation`, `min_altitude`, and `healthy` (the node whose destruction stops it). It also
states that `capacity` is dead data and that a generator starts with a zero launch budget and
launches only what a script, a film or a wave credits. Decision 16.

**Approach.** One kit part with doors (B9), a launch origin and a destructible pool. The rigger emits
one generator record per bay, with `healthy` naming the bay. The class's reserve is credited to its
generators as launch budget and shared between them. `max_active` and the plane roster come from the
job and the owner faction.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: a harness check that a class with reserve N launches N planes and no more, and that
wrecking the bay stops launches with reserve left.> `Testing/GeneratorLaunchCountSuites.cs` passes
unchanged.

**⚠ Traps.** The launch budget is credited, never read from `capacity`. `min_altitude` holds launches
on a low hull. <TODO: how the reserve is shared between two bays was not settled.>

## C14 ☐ Echo class

**Goal.** Echo, a small military patrol zeppelin, exists as a class and flies through
`--zeppelin=echo` with its turrets and hangar working.

**Evidence (confidence: traced to the journal).** The journal prints: role Military Patrol, size
700-1,200 ft, speed "4 Engines Extended Fast (100mph?)", lift 69/140ton, armor Yes, weapons "4 Engine
Mounted Double .50 Cal Turrets, as well as a nose & tail mounted Double .50 Cal Turret", usable space
9 Fighters, maker Austin Airship Company, Republic of Texas. It has no picture. Derived: 290 m, Fast
at 34 m/s (the "?" figure is ignored), 2 gas bags, 4 engine pods, armor average, 6 double gun
turrets, reserve 9.

**Approach.** Write `echo.json` and build the model. <TODO: the hull's shape, since the journal shows
no picture; the user's call.> <TODO: hangar count and hook kinds.>

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** As B11, plus the turrets and the hangar seen working in a `--fly` session.

## C15 ☑ Broadside battery part

**Landed.** A battery is one kit part: a plated casemate on each flank (`lbattery<i>`, `rbattery<i>`) with
the class's guns behind doors (`lbroad<n>`, `rbroad<n>`, each with `col_<gun>` and `<gun>_door`; a gun's
origin is its muzzle). One action a battery, `deploy_<side>battery<i>`, swings the doors 100 degrees and
runs the guns out 3.6 m in 4 s; the retract is the same action played backward. A class places its
batteries in `shape.batteries` (`at`, `height`). The rigger's battery row checks the count, and `Record`
writes the guns as the record's left and right cannons, pooled at 200 hit points with no damage stages,
so the existing broadside runtime deploys, fires and loses guns on a generated hull. The class's calibre
factor rides the record (`ZeppelinDef.CannonDamageFactor`): a hull whose factor is not 1 fires its own
copy of `wep_28` (`WeaponDef.WithDamage`), and the shared entry is untouched. The `--zeppelin=` hull
targets `player` and has its broadside engaged from the start.

Stonewall's model is built with it, on a provisional shape from the journal's picture: beam 82, height
80, a new shared fin form `fins_low`, one gondola under the bow, four engine rows of two pods a side,
sixteen pod turrets alternating .50 and .30 from the bow, a flak turret on the nose and one on the tail,
one battery of three guns a flank at station 0.475. Its hangar bay and hook are not built.

Open: a dead gun disappears and has no wreck. The battery's timing, gun travel and 9 m gun spacing are
first values. The `-Quick` unit run takes 31.8 s against its 15 s budget and the complete unit run 70 s
against 75 s; neither was compared with main.

**Verified.** On the plan tree with the hook item merged in: build with 0 warnings; the cargo zeppelin,
Chicago, Echo and Stonewall regenerate byte for byte from the merged generator; `RunTests.ps1 -Suite
'zeppelin-class-flag,zeppelin-broadside,zeppelin-damage,model-animations,career-cargo-raid,
career-cargo-hull-looks,net-coop-career-hulls,zeppelin-cannon-burnout,zeppelin-cannon-stowed,
career-zeppelin-assault,net-zeppelin-vs-zeppelin,career-hookup' -SkipGoldens` PASS (10901 unit tests
passed, 6 skipped; 12 suites; engine errors clean); `RunTests.ps1 -Quick` PASS (2216 unit tests, 14
suites). `zeppelin-class-flag` flies Stonewall: the facing flank deploys on the sim clock while the far
flank stays stowed, a volley of three `wep_28` rounds leaves that side at the class's factor, a gun shot
dead drops out of the next volley, the battery retracts once the player is out of range, and the nose
flak turret fires `wep_27`. The orchestrator viewed Stonewall's broadside, stern quarter, deployed
battery and in-game captures.

**Original approach (kept for reference).**

**Goal.** A battery on each flank opens its doors, runs out its guns and fires the existing
cannonball at a target in arc and range, scaled by the class's calibre factor.

**Evidence (confidence: traced).** The broadside ammunition id is the constant `BroadsideWeaponId = "wep_28"`
(`CSVM/src/Session/World/ZeppelinRuntime.Cannons.cs:23`). The record carries left and right cannons
with deploy and retract animations and `cannon_health` stages (`Mech3/Zeppelins.cs:226-330`, from the
mapping agent). Decision 15.

**Approach.** One kit part: a door section with the class's guns behind it, mirrored. The rigger emits
the record's left and right cannon lists and their deploy and retract animation names (B9). The
calibre factor multiplies the cannonball's damage for that hull's rounds; the weapon stays `wep_28`.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: a harness check in the pattern of the existing broadside suites (`Testing/ZeppelinSuites.cs:908`,
`:1248`) on a class with a battery.>

**⚠ Traps.** A borrowed record may author no `targets`, in which case its broadside never fires
(`CareerDirector.cs:434-437` adds `player` for that reason). The damage factor is per hull, not a
change to `wep_28`, which the original's zeppelins also fire.

## C16 ☐ Stonewall class

**Goal.** Stonewall, a military battleship, exists as a class and flies through
`--zeppelin=stonewall` with turrets, flak, batteries and a hangar working.

**Evidence (confidence: traced to the journal).** The journal prints: role Military Battleship, size
1,760ft, speed "16 Engines Variable Mounted", lift 240ton, armor Hardened Prow, weapons ".30 & .50
Cal Engine Mount Turrets, Nose & Tail Rocket Pods, 1 set 4in "Punch" Siege Guns", usable space "1
Gondola 48 Aircraft", comfort Low, maker Birmingham Shipyards, Confederation of Dixie; its picture
shows a long cigar hull with a red nose cap and tail cone, block camouflage and two fins. The
Battleship role prints speed Low and armor Heavy. Derived: 536 m, Slow at 18 m/s, 4 gas bags, 16
engine pods, armor heavy (from the role, since "Hardened Prow" has no effect), 16 gun turrets, 2 flak
turrets, 1 battery of 3 guns a flank at factor 1, reserve 48.

**Approach.** Write `stonewall.json` and build the model (built with the battery item, on a provisional
shape and turret order; its hangar bay and trapeze came with the hangar item). <TODO: which engine mounts carry .30 and
which .50; the journal prints only the two calibres.> <TODO: hook kinds.>

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** As C14, plus a broadside volley and a flak burst seen in a `--fly` session.

# Wave D, Imperial and the suite

## D17 ☐ Imperial class

**Reshaped to the original's Worker's Voyage, open on the user's look verdict.** The original's hull
`workersvoyagezep` is the ship in the journal's Imperial picture, by the user's eye and by its record's
18 engines. The class's `shape` is set from that hull's measured proportions at the journal's length
(the original's envelope is 708 m against the journal's 560.8 m, so every dimension is scaled by 0.792):
beam and height 58.5 m, bow and stern 0.076 with a blunt tail, eight pods a side on the waist and a ninth
pair hung low aft, nine gas bags by `overrides.gas_bags`, and one gallery under the hull from 0.16 to 0.9
with two windowed decks in place of the two gondolas. Its fins are the new form `fins_tri_y`, three
straight-edged triangles in an inverted Y. Its two hangar bays and its trapeze sit in the gallery's
floor. Only measured numbers entered the repository.

The kit gained the gallery (a gondola entry with `decks`, canvas that takes the owner's paint through a
mask's `gallery` colour) and the fin form, both usable by any class. Nine bags at 120 hp hold 1080 hp
against the 840 of seven, and the hull dies with five burnt, not four.

Still different from the original, for the user to judge: the cross-section is round, not a flat-sided
octagon with a belly fairing; the bow closes to a point; the fins' leading edges are straight; the
gallery's floor is wider and its decks are a glazed wall, not a recessed band; the low aft pod pair
hangs higher; pods stand 14 m off the envelope against about 9 m; the original's nine turrets are not
built, the journal printing no weapons; the bays and hook keep the class's stations. `fins_fish` stays
in the table with no class using it.

Checked on the plan tree, merged: the complete `.\scripts\RunTests.ps1` PASS in 277.2 s (10936 unit
tests passed, 6 skipped; 596 engine suites passed, 5 skipped, engine errors clean; 13 goldens
hash-identical). The item agent regenerated Echo, Chicago, Stonewall and the cargo zeppelin with the
changed generator and found them byte for byte. The orchestrator viewed the matched pair of the original
and the new hull, the stern quarter and the gallery deck.

**Built, open on the user's look verdict.** `imperial.json` carries its shape and the model is generated:
beam 56, height 58, bow 0.11, stern 0.07, a new shared fin form `fins_fish` for the picture's fish tail,
two long gondolas (0.17 to 0.48 and 0.60 to 0.92), one row of nine engine pods a side, a lower tone and a
waistband as mask areas in all four owner kinds, one trapeze at 0.54 between the gondolas, and
`overrides.max_speed` 27 (the Average band; without it the class resolves to 18 m/s). The trapeze and
the speed are provisional. Its hangar (reserve 72) is not placed.

Against the journal's picture: the nose is elliptic where the picture's is pointed (the hull profile
draws no ogive), the picture's deep belly with the gondolas set into it is not built, and the tail lobes
are narrower than the picture's.

Checked on the plan tree with the hangar item merged in: build with 0 warnings; Imperial regenerates
byte for byte; 10910 unit tests passed, 6 skipped; `zeppelin-class-flag`, `zeppelin-hangar-bay`,
`model-animations` and `career-hookup` pass; a `--zeppelin=imperial` probe on C1 logs 7 of 7 gas bag
zones and 18 of 18 engines pooled. `zeppelin-class-flag` does not build Imperial.

**Goal.** Imperial, a civil luxury passenger zeppelin, exists as a class and flies through
`--zeppelin=imperial`.

**Evidence (confidence: traced to the journal).** The journal prints: role Civil Luxury Passenger,
size 1,840ft, speed 18 Engines, lift 420, armor NA, weapons NA, usable space "2 Gondolas 4 Squadron
Hangar", comfort High, maker Imperial Air Hudson Yards, Empire State; its picture shows a two-tone
hull with a fish tail, a waistband of windows and two long ventral gondolas. Derived: 561 m, 7 gas
bags, 18 engine pods, armor none, no turrets, a hangar with reserve 72 (4 squadrons of 18).

**Approach.** Write `imperial.json` and build the model. <TODO: top speed, since the class prints no
mph and the Luxury Passenger role prints "Low - Med".> <TODO: hook kinds.>

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** As B11.

## D18 ☑ Runtime suite over the classes

**Landed.** One suite per class, `zeppelin-class-live-<class>` (`cargo-hull`, `chicago`, `echo`,
`imperial`, `stonewall`), each a one-line entry on `ClassLive(ctx, class)` in
`Testing/ZeppelinSuites.cs`. It builds the class as `--zeppelin=` does and takes every count from the
resolved class file: the gas bag, engine, battery gun, hangar bay and turret pools with the class's hit
points; a gun turret and a flak turret firing their mount's weapon; a battery deploying on the sim
clock, volleying at the class's factor and retracting; a hangar bay opening, launching and stopping at
its reserve; every animation of the model reaching its far pose and returning; each crane swinging out
for a point on its approach until its hook point stands in the hook-on frame. Each suite also builds a
copy of its model with its first mount dropped and checks that the rigger refuses it and names the part.
Stonewall's suite runs in the landing gate, since it mounts every subsystem; the other four run in the
release tier. `zeppelin-class-flag` and `zeppelin-hangar-bay` use the same helpers.

The unit run's time is not this plan's: its tests take 0.42 s of the quick tier, and the slowest quick
tests are generated-world tests (two of 16 s and 14 s).

**Verified.** On the plan tree with the career item merged in: build with 0 warnings; `RunTests.ps1
-Suite 'zeppelin-class-live-stonewall,zeppelin-class-live-cargo-hull,zeppelin-class-live-chicago,
zeppelin-class-live-echo,zeppelin-class-live-imperial,zeppelin-class-flag,zeppelin-hangar-bay,
zeppelin-broadside,model-animations,world-turrets,career-zeppelin-assault' -SkipUnits -SkipGoldens`
PASS (11 suites, engine errors clean; the class suites take 2.6 to 3.6 s each); `RunTests.ps1 -Quick`
PASS (2223 unit tests, 14 suites).

**Original approach (kept for reference).**

**Goal.** One suite rigs a class in the harness and asserts each subsystem it mounts is live. One
class runs in the landing gate and every class in the release tier.

**Evidence (confidence: lead-only).** Decision 27. The landing gate's complete battery stays under
300 s, and work over that limit moves to the release tier.

**Approach.** For the class under test: every pool the file lists exists with its resolved hit
points, a gun turret and a flak turret each fire, a battery deploys and volleys, a hangar launches
and stops at its reserve, each animation reaches its end pose, and a hook's approach arms.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** The suite fails when a mount is removed from a class's model. <TODO: which class runs in
the gate, and the measured battery time with it.>

**⚠ Traps.** Suites run in one frame and physics can miss enabled shapes; a collider claim is settled
in a live `--fly` session. Tests read no modding folder and no real user data.

# Wave E, uses

## E19 ☑ Career class choice by role, seed and owner

**Landed.** `Session/Career/HullChoice.cs` holds the choice: `HullChoice.Choose(contract, original,
classes)` returns a class name, or null for the hull the slot borrows. A cargo raid accepts Cargo; an
escort and a client defence accept Cargo or Passenger (Luxury Passenger serves as Passenger); a zeppelin
assault accepts the warship role of the contract's threat. The pick draws from its own dice stream on
the contract seed, among the accepted roles' classes sorted by name, preferring classes whose journal
nation is the slot owner's faction (the target for a raid or an assault, the employer for a client).
The world's own hull is one more candidate at a class's weight, and C3's cargo raid always keeps
`cargozep1`. `CareerDirector.Classed` puts the chosen class on the borrowed route's record, and the
session builds it through the generic build in the owner's colours. A scenario's zeppelin `type` names
a class, and an unknown name is refused with its key. A class's hangar bays stay shut in a job.

First values the user has not settled: threat 1 flies Patrol, 2 Frigate, 3 Destroyer, 4 and 5
Battleship; a role with no class falls to the nearest warship role that has one, the heavier first.
With the five classes that gives: a raid outside C3 the cargo zeppelin or Chicago; an escort or a client
defence the cargo zeppelin, Chicago or Imperial, or the world's own hull; an assault Echo at threat 1
and 2 and Stonewall from 3, or the world's own hull.

Suite seeds moved so each check still flies what it means to check: C2's hook raids 47 to 57 (stern) and
41 to 44 (trapeze); the generated raid flies contract seed 3; `career-borrowed-hulls` flies contract seed
11; the assault's bay boarding flies seed 196, and seed 32 now strikes Stonewall and boards it on its
trapeze. The escort (seed 9) guards Liberty and the client defence near the mooring (seed 38) Imperial; the co-op suite's client defence flies seed 662, whose client is Chicago.

Open: a transport on a generated world is unpainted, because its contract names no owner. No class
lacks a hook, so boarding a class at a cargo bay or at the hull itself is untested.

**Verified.** On the plan tree: build with 0 warnings; `RunTests.ps1 -Suite
'career-cargo-raid,career-cargo-hull-looks,career-zeppelin-assault,career-escort,career-client-defence,
career-borrowed-hulls,career-zeppelin-heights,career-raid-engines,career-hookup,career-mooring,
net-coop-career-hulls,net-coop-career-films,zeppelin-class-flag' -SkipGoldens` PASS (10917 unit tests
passed, 6 skipped; 13 suites; engine errors clean). `net-coop-career-hulls` checks that host and guest
fly the same hull. The item agent's full `dotnet test` passed (11075, 6 skipped) and its `-Quick`
passed (2223 unit tests, 14 suites). The orchestrator viewed Imperial as an escort's client, Stonewall
as an assault's target and Chicago as a raid's transport with a plane on its side crane.

**Original approach (kept for reference).**

**Goal.** A career job's client and enemy slots fly a class picked by the job's accepted roles, the
contract seed and the owner faction's nation, on the borrowed chapter route. A scenario's zeppelin
`type` names a class.

**Evidence (confidence: traced).** `CSVM/src/Session/Career/CareerDirector.cs:417-441` loads the three
slots (`mission.Zeppelin`, `mission.Client`, `mission.EnemyZeppelin`) from chapter records and
applies `CargoHull.Record` for a client on the fallback node (`:428`) and for a cargo raid outside C3
or on a generated world (`:440`). From the mapping agent: a scenario's zeppelin is `{type, at}` and
`type` is not read (`docs/formats/scenarios.md:190-196`, `:248`). Decision 21.

**Approach.** Replace the two `CargoHull.Record` call sites with one choice: roles accepted by the job
(cargo raid: Cargo; escort and client defence: Cargo or Passenger; a warship target: Patrol up to
Battleship by the contract's difficulty), then the seed among that role's classes, preferring the
owner's nation. The original's hulls stay candidates where a world has its own.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: a unit test that a fixed seed and owner give a fixed class, and the career suites
that fly a raid and an escort.> C3's cargo raid keeps `cargozep1`.

**⚠ Traps.** <TODO: how a contract's difficulty maps to Patrol, Frigate, Destroyer or Battleship, and
the odds between an original hull and a class, were not settled.> The escort retune is an open point
of PLAN-cargo-hull.

## E20 ☑ The gang's zeppelin has a class

**Landed.** The save's zeppelin object holds `class`; a save without it, or naming a class the game does
not ship, reads as `echo` (`CareerTunes.ZeppelinBaseClass`), and a career starts on Echo. The class gives
the base figures the module levels multiply, under one rule: Echo gives today's figures at every level,
and another class scales the plane cap by its reserve over Echo's, the crates by its lift over Echo's and
a trip's days by Echo's speed over its own (conversions in `CareerTunes`, TUNE). The zeppelin page's last
row, `Hull`, opens a list of the classes on the right page, the owned one marked and each other priced by
size class; a press buys it. The cargo zeppelin is not for sale.

A menu sortie's spec carries the gang's class (`CareerSortieSpec.ZeppelinClass`, written and read by
`CareerCoop`), and the class's hull stands at the mooring in the Pandora's place, on the Pandora's seat
and route, in the gang's colours. Launch and hookup run on the class's trapeze with no film: the captain
hangs 2 s on the deployed trapeze and drops; coming home, the crane swings out for a plane on its
approach and the sortie ends on the hook. Wingmen drop from a hangar bay where the class has one. A
`--career-seed=` sortie names no class and flies the Pandora with its films, as before.

First values, all TUNE and none judged by the user. Prices by size class: Extra Small 25,000, Small
40,000, Average 80,000, Large 150,000, Extra Large 250,000. Figures at module levels 1, 2 and 3:

| Class | Planes | Crates | Trip days factor |
|---|---|---|---|
| Echo | 3, 5, 8 | 4, 8, 14 | 1, 0.85, 0.7 |
| Chicago, Stonewall | 16, 27, 43 | 7, 14, 24 | 1.889, 1.606, 1.322 |
| Imperial | 24, 40, 64 | 12, 24, 42 | 1.259, 1.070, 0.881 |

Open, for the user: a career's launch and return on a class hull play no film, where the Pandora's play
the original's; the gang's hull wears the Fortune Hunters pattern, which the item agent chose; buying a
class does not check that its hangar deck holds the planes owned; the list shows no figures per class;
no co-op suite flies a class as the gang's hull (the guest's spec is covered by a unit test).

**Verified.** On the plan tree: build with 0 warnings; `RunTests.ps1 -Suite
'career-hookup,career-mooring,career-defence,career-relaunch,career-sortie,career-zeppelin-assault,
career-cargo-raid,career-escort,career-client-defence,net-coop-career-hulls,net-coop-career-films,
zeppelin-class-live-echo' -SkipGoldens` PASS (10922 unit tests passed, 6 skipped; 12 suites; engine
errors clean). `career-hookup` flies an Echo career from the hang to the end on the hook, and
`career-defence` stands Stonewall at the seat with the Pandora hidden. The item agent's full `dotnet
test` passed (11080, 6 skipped) and its `-Quick` passed. The orchestrator viewed the class list on the
zeppelin page, Echo moored in the gang's colours and the captain hung under its trapeze.

**Original approach (kept for reference).**

**Goal.** The career save holds the gang's zeppelin class. The class supplies the hull at the mooring
and in a base defence and the base figures the module levels multiply. A career starts on Echo, the
shipyard sells the other classes, and an older save reads as Echo.

**Evidence (confidence: traced).** `CSVM/src/Session/Career/Zeppelin.cs:10-39` defines the nine
modules (Hangar Deck caps planes, Gun Deck is a factor on the broadside in a base defence, Gas Cells
a factor on the hull, Engines factors on a trip's days and fuel, Cargo Hold caps crates), keyed by
name in the save, with levels read from `CareerTunes`. The gang's hull is a borrowed original record
(`CareerDirector.cs:417-421`). Decision 22.

**Approach.** Add the class to the save beside the module levels, with a missing value read as Echo.
Base figures: plane cap from the class's aircraft count, cargo from its lift, trip days from its
speed, each multiplied by the module's level row. The shipyard page gains a plain list of classes
priced by size class. The moored and defended hull is built from the class through the rigger.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: unit tests for an old save reading as Echo and for the base figure times level
arithmetic; a base defence flown on a class.>

**⚠ Traps.** The conversions from aircraft count, lift and speed to plane cap, crates and trip days,
and the prices, are TUNE and were not settled. Career pages are placeholders: a list with labels and
figures, no hint lines. New text lines go into `data/text` (career lines in English only).

## E21 ☑ Neutral traffic in career and free flight

**Landed.** A career sortie, the menu's Free Flight and a `--traffic` launch carry one or two traffic
hulls, the count and the picks by seed (`Session/Career/Traffic.cs`). Each is a class hull on its own
chapter route, and only routes no job slot and no mooring flies are offered; its node is
`traffic<i>_<class>`. Classes are mostly civil (cargo, passenger, luxury passenger), a warship one time in
four. In a career sortie three in four hulls wear the port nation's colours, on that nation's classes
where it has any, and the rest another nation's or a corporation's; in free flight a hull wears its
class's journal nation where that nation is a faction, else it falls into the minority draw. Both shares
are first values, TUNE.

A traffic hull starts on `AimAssist.NeutralTeam`. `ZeppelinRuntime.TurnOnFire` registers it, and the
first player-team round that passes the damage gate moves that hull's pools and turrets to the enemy
team through `SetTeam`, the path a mission script's team change takes, and engages its broadside. A
round the gate refuses turns nothing. Other traffic stays neutral, and nothing else follows from
shooting it.

Where traffic is left out: a campaign mission; a `--det` launch without `--traffic`, so the existing
suites and goldens are unchanged; plain `--fly` without `--traffic`; versus and stunt sessions; a session
that places zeppelins of its own. Open, for the user: a career sortie with a co-op guest and a networked
free flight carry no traffic, because the turn to hostile is not replicated; a traffic hull's hangar bays
launch nothing, as on a class hull in a career job; a wingman's round turns a hull as the player's does,
and a ram does not; no suite flies the menu's Free Flight with traffic or a sortie over a generated
world.

**Verified.** On the plan tree: build with 0 warnings; `RunTests.ps1 -Suite
'career-traffic,career-client-defence,career-escort,career-zeppelin-assault,career-hookup,career-mooring,
career-defence,career-sortie,career-relaunch,zeppelin-class-flag,zeppelin-damage,net-coop-career-hulls,
net-coop-career-classes,campaign-zeppelins' -SkipGoldens` PASS (10932 unit tests passed, 6 skipped; 14
suites; engine errors clean). The release-tier suite `career-traffic` flies a C3 client defence with two
traffic hulls: both start neutral, an enemy round leaves the first neutral, the captain's round on an
engine turns it with its broadside engaged while the second stays neutral, and the same mission flown
as a campaign mission builds none. The orchestrator viewed both hulls in Kingdom of Hawaii colours.

**Original approach (kept for reference).**

**Goal.** A career sortie's world and a free-flight world carry up to two extra zeppelins on chapter
routes no job slot uses, picked by seed, mostly civil, in a regional faction's livery. They are
neutral, and one that is shot at fights back. Campaign missions are unchanged.

**Evidence (confidence: lead-only).** Decision 23. Job slots borrow chapter records for their routes,
and a generated world re-places the borrowed chapter's zeppelin records over its own ground
(`CareerDirector.cs:406-412`, read in this session).

**Approach.** After the job's slots are filled, give the unused chapter records to traffic hulls
built through the rigger, each complete on the shared runtimes. A traffic hull starts on
`AimAssist.NeutralTeam`, which nobody targets and which targets nobody; the first damage a player deals
moves that one hull, its turrets and the planes its bays launch to the enemy team for the rest of the
flight (decision 33). Its owner is the nation of the sortie's port (`Port.Nation`), on that nation's
classes where it has any, and for a seeded minority another nation or a corporation; in free flight a
hull wears its class's journal nation with the same sprinkle (decision 34). The share of the minority is
a first value, TUNE.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** <TODO: a harness check that a campaign mission builds no traffic, and that a career sortie
builds at most two on routes no slot holds.>

**⚠ Traps.** Traffic gets no reduced simulation. Shooting traffic has no reputation or bounty
consequence in this plan.

## E22 ☑ Classes in co-op career

**Landed.** What a guest saw before: a battery in step, since its deploy rides the
cannon event; a crane's swing and the bay doors not at all on the approach, and at once at the docking.
Now a crane's swing and the cargo bay doors travel as a sibling world event, `ZeppelinAnimation` = 16:
the subject is the zeppelin's placement index as event 14's is, the argument's bit 0 a backward play and
the bits above it the animation's index in the model's library, which `ModelAnimations` keeps in ordinal
order so both ends agree. Event 14 is byte for byte as it was. `ZeppelinHooks.Swing` and `Hang` tell
`ZeppelinRuntime.Played`, the host's `NetWorldLink` broadcasts it, and the guest plays it on its sim
clock. Both ends fly the same class, by the contract seed.

The wire changed, so `config/version` is 0.10.0 (decision 32): a 0.9 build and this one refuse each other.

Open: no career job launches from a hangar bay, so bay doors and launches have nothing to replicate. A
guest that builds while the host's crane stands out sees it stowed until the next swing. The gang's own
class hull at the mooring does not tell the runtime of its trapeze's swings, so a guest does not see
them, and no co-op suite flies a class as the gang's hull. Chicago's doors are checked through hooks the
suite drives, not through a boarding.

Checked on the plan tree with the gang class item merged in: build with 0 warnings; `RunTests.ps1 -Suite
'net-coop-career-classes,net-coop-career-hulls,net-coop-career-films,net-coop-career,net-coop-mission,
net-zeppelin-vs-zeppelin,net-zeppelin-path,zeppelin-broadside,zeppelin-class-live-stonewall,
zeppelin-class-flag,model-animations,career-cargo-raid,career-zeppelin-assault,career-hookup,
career-mooring,career-defence' -SkipGoldens` PASS (10926 unit tests passed, 6 skipped; 16 suites; engine
errors clean). The new release-tier suite `net-coop-career-classes` flies Stonewall on a host and a
guest: the host's battery stands deployed on the guest, the trapeze swings on the guest over its swing
time and ends within 0.05 m of the host's hook point, and neither end launches from the bay.

**Goal.** A guest in a co-op career session sees the same class in every slot as the host, sees its
doors and cranes move, and sees the planes its hangars launch.

**Evidence (confidence: traced for the event, lead-only for the rest).** `ZeppelinRuntime.CannonMoved`
exists so that a co-op host sends a broadside cannon's deploy and retract to guests
(`ZeppelinRuntime.Cannons.cs:33-35`). From the mapping agent: the host is authoritative
(`Session/World/NetWorldLink.cs:17-21`), paths are sampled every 0.5 s and replayed by
`ZeppelinReplica` (`:176-193`), broadside deploy and retract travel as world event 14, and a guest's
damage pools spend nothing locally. A2's finding: a co-op guest builds career hulls through the host's own code path from the host's inputs. The host
sends its `CareerSortieSpec` as JSON (`CareerCoop.Write`, `CSVM/src/Session/Career/CareerCoop.cs:117`),
the guest reads it back into a `SessionSpec` (`CareerCoop.GuestSpec`, `:94`) and runs the same
`GameSession` build, so `CareerDirector` fills the three slots on both ends and `CargoHull.Build` runs
with `Contract.Seed` and the employer or target faction on both ends (`CSVM/src/Launch/GameSession.cs:2839-2845`).
At run time the host sends path samples, pool health (world event `DestructibleHealth` = 3) and
cannon moves (`ZeppelinCannon` = 14, `CSVM/src/Net/NetMessages.cs:370`, `:421`), and nothing else per
hull; turrets and the broadside's fire are replayed locally. A world event is a fixed 16-byte
message of code, subject, integer argument and float value, so a hull animation travels as an index,
never as a name. There is no protocol constant: peers compare the major and minor of
`config/version` (`CSVM/project.godot:13`), so a wire change needs a minor version bump. A gang class
added to `CareerSortieSpec` (`CSVM/src/Spec/SessionSpec.cs:139-145`), set in `CareerSorties.SortieOf`
and written and read in `CareerCoop` reaches the guest by the same route. No co-op suite flies a cargo
raid outside C3, so the cargo zeppelin is on neither end of any co-op suite. Not checked: that host
and guest register `cargo_hull`'s pools in the same order, and whether co-op can launch a scenario,
whose text is not sent. Decision 25.

**Approach.** The class per slot follows from the contract seed, which both sides hold, and the
gang's class, which is added to the session spec. Carry a hull animation on the world event path, with the hull's placement index as subject and the
animation's index in the model's library as argument, so doors and cranes travel on it. Whether event 14
widens or gains a sibling is decided by what keeps the original hulls' cannon moves unchanged. Launches and the reserve stay on the host. Raise the minor version, which is the protocol version.

**Model recommendation.** <TODO: not settled in the grilling.>

**Verify.** Extend `net-coop-career-hulls` (`Testing/NetCoopCareerSuites.cs:404-435`) to a class with
a battery and a hangar.

**⚠ Traps.** A protocol change sets the next release's version. Never run a complete battery while a
test-running agent is active.

# Wave F, sound exploration

## F23 ☑ Survey what a zeppelin sounds like today, event by event

**Landed.** A generated hull is silent in every event but a projectile's impact. An original hull's
sounds hang on its animation definitions (`SOUND` and `SOUND_NODE` events), and a generated hull has
none: the rigger's parts play effects and shaders only.

| Event | An original hull | A generated hull | Smallest seam |
|---|---|---|---|
| Engines running | `snd_zepengine`, a looped positional `SOUND_NODE` on each propeller's `spin` node in the `*_zep_nacelles` definitions, started by the mission's start animations | nothing | In the rigger's engine rigging, `WorldSounds.Create` and `Attach` the loop to `<engine>_prop`, which the pool's death hides; add the name to `ExtraPrewarmNames` |
| Engine shot dead | `zep_engine_boom`, twice: `air_mixed_exp_sg` and `snd_metalbend1` to `4` | nothing | A sound event in `GeneratedModels.PartDefinition`'s death list |
| Explosion on the hull | A turret's death plays `air_mixed_exp_sg`; a projectile plays its weapon's `IMPACT` row | Impacts sound through the same path on the `default` row; part deaths play nothing | The same death-list event |
| Gas bag burning | `snd_gasbagexp1` to `4` at the gas bag, and a looped `snd_fire1` on the starboard bags; the port bags name `fire1`, which no sound defines | nothing | Sound events in the gas bag's part definition, or a one-shot at the zone's kill in `ZeppelinRuntime.PollDamage` |
| Sinking | none on most hulls: the fall is a silent motion. Only C1/M04's hull plays `snd_zepfall1` | nothing | In `PlayHullDeath`'s branch for a hull with no death definition, a loop attached to the hull |
| Crash into the ground | Each engine near the ground plays `zep_engine_boom`; debris on water plays `snd_bsplash`; over land nothing more | nothing | A one-shot where the hull first grounds in `SimStep` |

A positional loop on a moving object is `WorldSounds.Create`, `Attach`, `SetActive`; the career's train
does it for a generated object (`Session/Career/Train.cs:188-190`). A name must be prewarmed through
`ExtraPrewarmNames`, or a later `Create` returns null. The original's data holds 17 zeppelin sounds.
`snd_zepcrash1` is defined and used by no data file and no code, and `snd_zepfall1` only by one hull, so
the original itself has a crash sound and a fall sound it barely uses.

**Verified.** A code and data trace by the item agent, with no recording. The orchestrator checked
four claims against the data and code: `snd_zepcrash1` appears only in the sound table (C3's node
`zepcrashhere` is a marker, not a sound), `snd_zepfall1` only in the sound table and
`locklear_gasbag`, `snd_zepengine` in 16 definition files, and the train's `Create` and `Attach` calls.
Not determined by reading: whether the original hulls' loops and booms are audible in a session, which
surface row an original hull's colliders take, and whether a mission prewarms `snd_zepengine` for a
generated hull by accident. A level-checked recording settles the first.

**Original approach (kept for reference).**

**Goal.** For each of five events (engines running, an explosion on the hull, a gas bag burning, the
hull sinking, the hull crashing into the ground) it is known what the original's zeppelins play, where
that sound is named in the original's data, and what the cargo zeppelin and a generated class play for
the same event through the shared runtimes: the same sound, a different one, or nothing.

**Evidence (confidence: lead-only).** Decision 30. Nothing about zeppelin sound was read in the session
that wrote this wave. A generated hull feeds the original's runtimes (Decision 4), so some events may
already sound; which ones is this item's finding.

**Approach.** Read-only. Trace each event from the runtime that raises it (`Session/World/ZeppelinRuntime.cs`,
the destroy choreography, the engine pools) to the sound it starts, and name the original's sound and
the data key that selects it. Do the same walk for the cargo zeppelin (`Session/Career/CargoHull.cs` and
the rigger), noting every event where a generated hull has no sound node or animation definition to
carry the sound. Report a table: event, the original's sound, how it is attached, what a generated hull
plays today.

**Model recommendation.** <TODO: not settled.>

**Verify.** Each row cites the code and data lines. A recording of one class through each event backs
the "plays nothing" rows. <TODO: name the class and the launch once B8 exists.>

**⚠ Traps.** A capture's audio track can be all zeros: measure its level before reading anything
from it. A game recording needs `--volume=1.0` and goes through `RunProbe.ps1` with `--write-movie`.
The absence of a log line is not evidence that a sound did not play.

## F24 ☑ Survey CC0 recordings for each event

**Landed.** Every candidate is a freesound.org page that states "Creative Commons 0". Nothing was
downloaded or listened to: each judgement rests on the page's description, tags and stated length.

| Event | Candidate | Page | Notes |
|---|---|---|---|
| Engines running (loop) | Cessna 152 starting and taxiing | <https://freesound.org/people/keng-wai-chane-chick-te/sounds/443290/> | 4:28; cut a steady stretch, loop it, pitch down about an octave |
|  | Cessna 172E start, idle, takeoff, flight | <https://freesound.org/people/JLWSound/sounds/322321/> | 21:54; a long cruise to loop from, probably recorded in the cabin |
|  | Double Prop plane | <https://freesound.org/people/Mozfoo/sounds/440164/> | 2:40; its page says loop, its source is not stated |
|  | propeller plane.wav | <https://freesound.org/people/Blahoslav/sounds/276492/> | 0:59; a two-propeller aircraft in flight, voices at the start to trim |
|  | 75 Hz Flying Plane Sound Loop | <https://freesound.org/people/TheRandomSoundByte2637/sounds/607776/> | a 4 s synthesized exact loop, a bed layer only |
| Explosion on the hull | Explosion in a can | <https://freesound.org/people/SamsterBirdies/sounds/587887/> | 3.4 s; a firecracker in a metal can, pitched down, ready to use |
|  | Bang/Explosion Metallic | <https://freesound.org/people/Werra/sounds/244394/> | 8 s; trim to 2 or 3 s |
|  | Metal Boom | <https://freesound.org/people/Johnnyfarmer/sounds/209772/> | 2.1 s; a metal transient layer |
| Gas bag igniting | Bonfire Being Lit | <https://freesound.org/people/samararaine/sounds/186374/> | 7.5 s; cut the match, pitch down |
|  | Whoosh02 | <https://freesound.org/people/kingsrow/sounds/181578/> | 10.7 s; a gas fire lighting |
|  | fire-whoosh | <https://freesound.org/people/hnhnh/sounds/244926/> | 3.9 s; close to ready |
| Gas bag burning (loop) | BURNER RUMBLE | <https://freesound.org/people/martypinso/sounds/22602/> | 2:25; low and steady, crossfade a loop; its catalogue prefix wants a provenance check |
|  | Hot air balloon burner | <https://freesound.org/people/YannSauvin/sounds/778358/> | 38.5 s; crossfade a loop, layer a crackle |
|  | Fire Large Roar And Hiss With Crackles | <https://freesound.org/people/theoneandtruelybitch/sounds/698209/> | 3:04; source not stated |
| Sinking | grincements_helvetia | <https://freesound.org/people/f_ilippo/sounds/59160/> | 1:30; a moored paddle steamer's metal creaks, pick 5 to 20 s, pitch down |
|  | Creaking Metal - Slow | <https://freesound.org/people/EagleStealthTeam/sounds/172411/> | 36.4 s; a slowed desk creak |
|  | Sub Sul FONDO | <https://freesound.org/people/Lewooz/sounds/514306/> | 12.1 s; has a tail, source not stated |
| Crash into the ground | Big falling debris | <https://freesound.org/people/xkeril/sounds/703247/> | 4.7 s; tiles, stone and metal, pitch down, layer a low boom |
|  | Concrete and Glass breaking in dumpster | <https://freesound.org/people/OverlookHotelRecords/sounds/321143/> | 4.9 s; a hollow steel body |
|  | crash.wav | <https://freesound.org/people/moxobna/sounds/40158/> | 4.5 s; a loud metal crash |

The engine loop is the thin one: no CC0 field recording of a large radial or inline engine turned up,
only small Cessna engines that need pitching down and layering, and no field recording is a seamless
loop. Explosion, ignition, groan and crash each have a recording whose page says how it was made.

Left out: one uploader's period aircraft recordings (C-47, DC-4), marked CC0 but described on their
pages as copies of studio effects libraries; a flyover its uploader says came from a video; and
recordings under CC-BY, CC-BY-SA or CC-BY-NC.

A shipped CC0 sound keeps a record: the page address, the uploader, the title, the licence text as
shown, the day it was fetched, a hash of the file and the edits made.

**Verified.** The orchestrator had two pages fetched again (the can explosion and the Cessna 152):
title, uploader, the "Creative Commons 0" statement and the length match the survey. The other pages
are the item agent's reading. Not searched: archive.org, US government recordings, and anything past
the first page of each search.

**Original approach (kept for reference).**

**Goal.** For each of the five events there is a short list of CC0 recordings that could serve, each
with its source, its licence as stated at the source, and what would have to be done to it (loop
points, pitch range for engine speed, length).

**Evidence (confidence: lead-only).** Decision 30. The repository ships code, documentation and assets
of its own making; none of the original's sounds is ever committed.

**Approach.** Read-only research. Search CC0 libraries for airship or large propeller engines, canvas
and gas fire, large structural groans and collapses, and heavy ground impacts. Keep only recordings
whose page states CC0 or public domain; record the page and the statement. Download nothing into the
repository. <TODO: where a shipped CC0 sound would live, how it is credited, and whether the release
documents need a line for it, are the user's to decide in F25.>

**Model recommendation.** <TODO: not settled.>

**Verify.** Every candidate's licence statement is quoted with its page. A candidate whose licence is
CC-BY or unclear is listed apart and marked unusable.

**⚠ Traps.** A recording uploaded as CC0 by someone who did not make it is not CC0. Prefer sources
that state who recorded it.

## F25 ☑ The user picks a source per event, and the sound items are written

**Landed.** The user chose one rule for every event (decision 35): the original's sound wherever the
original has one, a CC0 recording for a gap. By F23's table the original has a sound for the engines,
an engine's death, an explosion on the hull, a gas bag igniting and burning, and the sinking
(`snd_zepfall1`, which one original hull plays). The one gap is a hull grounding over land. G27 attaches
the original's sounds to a class hull and G28 holds the CC0 crash, whose three candidates the user
listens to on their freesound pages.

**Original approach (kept for reference).**

**Goal.** For each event the user has chosen the original's sound or a CC0 recording, by ear, and this
plan (or a plan after it) holds one implementation item per decision.

**Evidence (confidence: lead-only).** F23's table and F24's lists.

**Approach.** Give the user one batch: per event, the original's sound as the game plays it on a
class, and the CC0 candidates. Ask per event with AskUserQuestion after they have listened. Write the
resulting items, with how each sound is attached to a generated hull taken from F23.

**Model recommendation.** <TODO: not settled.>

**Verify.** The Decisions table carries one row per event with the user's choice.

**⚠ Traps.** A listening judgement is the user's, as a look judgement is; no item is closed on a
level meter. <TODO: how the candidates reach the user for listening, since nothing is downloaded into
the repository.>

## G26 ☑ The gang's hull wears a livery the player picks

**Landed.** The save's zeppelin object holds `livery`: a faction id from the faction table, or `gang` for
the Fortune Hunters pattern. A save without it, or naming a faction the table lacks, reads as `gang`. The
zeppelin page's last line holds `Hull` and `Livery` side by side; the livery row lists Fortune Hunters
and every faction on the right page, the worn one marked, and a press picks one at no charge. The gang's
class hull is built in the chosen faction's pattern, colours and logo (`CargoHull.Wearing`), and the
sortie spec carries the livery to a co-op guest as it carries the class.

Open, for the user: the choice is among whole faction liveries, logo included, with no free pick of
pattern and colours; picking is free; the half-width livery cell cuts a long name in a still picture;
no co-op suite flies a chosen livery on a guest (a unit test covers the spec).

**Verified.** On the plan tree: build with 0 warnings; `RunTests.ps1 -Suite
'career-hookup,career-mooring,career-defence,career-sortie,career-relaunch,career-traffic,
net-coop-career-hulls,net-coop-career-classes,net-coop-career-films,zeppelin-class-flag' -SkipGoldens`
PASS (10935 unit tests passed, 6 skipped; 10 suites; engine errors clean). `career-defence` stands
Stonewall as the gang's hull painted as Black Hat. The orchestrator viewed the page with the list open
and Stonewall in Black Hat's brown with its logo.

**Original approach (kept for reference).**

**Goal.** The save holds a pattern and colours for the gang's own hull, the zeppelin page lets the player
pick them from the existing faction patterns, and the gang's class hull is built in them (decision 37).

**Evidence (confidence: traced).** E20 builds the gang's hull with `CargoHull.Gang`, a fixed owner in the
Fortune Hunters pattern, because the save stores no livery. A class is painted through its four masks
tinted with an owner's colours and logo (decision 24).

**Approach.** Add the livery to the save's zeppelin object beside `class`, with today's pattern as the
value a save without it reads. Give the zeppelin page one more row that opens the choice on the right
page, as the `Hull` row does. Build the gang's hull from the saved livery in place of `CargoHull.Gang`,
and carry it in the sortie spec for a co-op guest as the class is carried.

**Model recommendation.** Opus.

**Verify.** A unit test round-trips the livery through the save and the co-op spec, and an old save reads
as today's pattern. A career suite stands the gang's hull in a chosen livery. The user judges the page
and the painted hull.

**⚠ Traps.** The career's pages are temporary: no look polish beyond the row and the list. No hint
lines on the page.

## G27 ☑ Class hulls play the original's zeppelin sounds

**Landed.** A part definition takes sounds for its death and a loop (`GeneratedModels.PartDefinition`),
and the rigger names the original's sound ids for each part. What plays, from the user's game data:

| Event | Sound | Where |
|---|---|---|
| Engines running | `snd_zepengine`, looped from the build | each propeller's hub; the engine's death hides it |
| Engine shot dead | `air_mixed_exp_sg` twice and one of `snd_metalbend1` to `4`, at the death and 5 s later | the engine |
| Turret shot dead | `air_mixed_exp_sg` twice | the turret's wreck |
| Gas bag ignites | one of `snd_gasbagexp1` to `4` | the gas bag |
| Gas bag burns | `snd_fire1`, looped while the canvas burns | the gas bag |
| Sinking | `snd_zepfall1`, repeated until the keel grounds or the wreck is switched off | the hull |

Different from the original, and stated in the format page: every burning gas bag is heard, where the
original's port bags name a sound nothing defines; the fall sound repeats, where the one original hull
that has it plays it once; a death sound waits for the death's own effect bursts, about 0.2 s; battery
guns and hangar bays have no death sound. Every session prewarms the twelve sounds, since a class hull
is built after the sound archive closes. F23's table was short in two rows: an engine's death plays
its boom twice, 5 s apart, and a turret's two explosions.

Open: the mix is the user's to hear at the controls; the engine loop also runs on the gang's hull at its
mooring; no check covers the fall sound stopping when the keel grounds.

**Verified.** On the plan tree, merged: build with 0 warnings; `RunTests.ps1 -Suite
'zeppelin-class-sounds,career-traffic,zeppelin-class-flag,zeppelin-damage,career-defence,career-mooring,
net-coop-career-hulls,enhanced-sound-goose' -SkipUnits -SkipGoldens` PASS, 8 suites, engine errors
clean. On the item's own tree before the merge: 10926 unit tests passed, 6 skipped, and 12 suites. The
suite `zeppelin-class-sounds` flies Echo and checks four engine loops on their propellers, then for an
engine's, a turret's and a gas bag's death the named sounds and their node, the dead engine's loop
silent, and the fire loop and the fall loop each stopping.

**Original approach (kept for reference).**

**Goal.** A class hull sounds as an original hull does for every event the original has a sound for:
engines running, an engine's death, an explosion on the hull, a gas bag igniting and burning, and the
sinking (decision 35).

**Evidence (confidence: traced).** F23's table names, per event, the original's sound and the smallest
seam on a generated hull.

**Approach.** Take each seam from F23's table: the looped engine sound on each engine in the rigger's
engine rigging, sound events in the part definitions' death lists for an engine, a turret and a gas bag,
the fire loop on a burning gas bag, and `snd_zepfall1` as a loop on a hull that falls with no death
definition. The sounds are named by the original's sound ids and played from the user's game data, as
every original sound is; nothing is copied into the repository.

**Model recommendation.** Opus.

**Verify.** A harness check per event that the hull's player holds the named sound when the event fires.
The user judges the mix by ear at the controls.

**⚠ Traps.** A level meter closes nothing. The port gas bags of the original name `fire1`, which no
sound defines: a class hull plays `snd_fire1` on every burning bag, and that difference is stated.

## G28 ☑ A CC0 sound for a hull that grounds over land

**Landed.** The repository ships its first own sound, `CSVM/data/sounds/zeppelin_crash.mp3.bin`: the user's
pick, bytes unchanged, with its record and SHA-256 in the `credits.txt` beside it (a unit test holds the
file to that hash). `WorldSounds.AddShipped` decodes it under the falling loop's definition, and
`ZeppelinRuntime` plays it once at the frame a sinking hull first grounds on land. Over water the hull
plays the original's `snd_exp_water_a`, by the user's word: `KeelClearance.WaterUnder` asks the keel
probe's hit the surface question a crash asks. A hull with no ground probe plays neither. A co-op guest
plays it from its own sink. The export presets' `data/*.bin` filter carries the file into a release.

**Verified.** Build and the format gate clean; `zeppelin-class-crash` (land and water, once each, the
fall's loop off, no second play while settling), `zeppelin-class-sounds`, `career-zeppelin-assault` and
`career-zeppelin-heights` pass with the unit tests. Not checked: an inspected export, a hull sunk onto a
chapter's real sea (the suite stubs the water answer), a co-op guest's hearing, the mix by ear. Level and
range are the falling loop's, as first values.

**Original approach (kept for reference).**

**Goal.** A hull that hits the ground over land plays a crash, which the original lacks (decision 35).

**Evidence (confidence: lead-only).** F24 lists three CC0 candidates for the crash, judged from their
pages alone.

**Approach.** The user listens to the three candidates on their freesound pages and picks one. The pick is
fetched once, edited as F24 notes, shipped with the record F24 describes (page, uploader, title, licence
text, day fetched, file hash, edits), and played as a one-shot where the hull first grounds.

**Model recommendation.** Opus.

**Verify.** The user's pick is recorded in this section. A harness check that a class hull grounding over
land plays the one-shot once.

**⚠ Traps.** Waits on the user's ear. A recording uploaded as CC0 by someone who did not make it is not
CC0. The user's first pick by ear, "THE CRASH.wav" by sandyrb
(<https://freesound.org/people/sandyrb/sounds/95078/>), is under CC BY 4.0 and is not used: the user keeps
the rule at CC0. It is the sound a CC0 pick should come close to: a layered crash of metal, glass and a
low boom, 6.3 s. The user's pick is "Medium Explosion.mp3" by JuveriSetila
(<https://freesound.org/people/JuveriSetila/sounds/514133/>): the page states "Creative Commons 0" with
the public domain dedication's address, 2.1 s, MP3 at 132 kbps, 44.1 kHz stereo, described by its
uploader as a sound they made. It plays alone at the hull's first ground contact. A crunching loop over
the settle was considered and dropped: no CC0 recording the user heard matched.

## H29 ☑ Hangar bays and cranes sit attached, the trapeze built of girders

**Landed.** The faults were in the kit parts, and each is closed there.

- **Trapeze.** On Echo, Stonewall and the cargo hull the old door leaves hung 1.1 to 1.8 m under the curved
  skin, the A-frames hung from a floor plane and the stowed arm lay half inside the canvas. `crane_trapeze`
  is now one part: a girder boom after the Pandora's hookup crane (`TRAPEZE_BOOM`, three square X-braced
  lattice stages with collars down to a triangular hoop, the stage lengths as shares of the drop) hinged
  under a base plate on a girder scissor mount that stands on the envelope's skin, or on the floor of a
  plain car, with the hinge 3.5 m under it. Over a gallery the same boom stows behind the floor door.
  `crane_trapeze_in` is gone. The arm's collision hull covers the boom's upper stage only, so it stays
  clear of a plane on the hook.
- **Hangar bays.** A plain car more than 6.5 m tall holds its bay behind a flush floor door (`hangar_in`),
  so Chicago's `hangar0` loses its hanging casing; its origin stands 9 m under the floor, 3 m higher than
  before. Chicago's bay doors sit against the car's floor. The keel casings of Echo and Stonewall already
  joined the hull.
- **Kept.** Every action name, hook point, hook node parent and bay station, and the trapeze's single
  90 degree fold over 3 s. The Pandora folds its boom 75 degrees and telescopes it; ours does not.

**Verified.** Build 0 warnings. The zeppelin, model-animation, hull-choice, cargo-hull and career-zeppelin
unit tests (251) pass. The five `zeppelin-class-live-*` suites, `zeppelin-class-flag`,
`zeppelin-class-crash`, `zeppelin-hangar-bay`, `career-hookup`, `career-mooring`, `career-traffic`,
`net-coop-career-classes` and `net-coop-career-hulls` pass, `-Quick` passes, and the complete battery
passes on the committed tree. `career-hookup` caught the first boom's collision hull reaching into the
hung plane. The orchestrator viewed the review renders of the trapeze deployed and stowed and the in-game
pictures of Chicago and the Imperial from below.

**Still open.** No picture sets the Pandora's crane beside the new one, and no in-game picture shows a
crane deployed or the cargo hull. The user's look verdict is owed.

**Original approach (kept for reference).**

**Goal.** No hangar bay or crane shows a part hanging free of the hull, and the crane under the keel is a
girder frame like the Pandora's trapeze, not the kit's present arm.

**Evidence (confidence: lead-only).** The user's look at the parked classes in the free camera: the bays
and cranes are partly not attached, and the trapeze should read like the Pandora's.

**Approach.** Look at each class's bays and cranes from below and from the side, stowed and deployed, and
list every gap between a part and the hull or gondola it hangs from. Close each gap in the kit part, not
per class. Rebuild `crane_trapeze` as a girder frame after the Pandora's trapeze, taken from pictures of
the original's hull and from measured proportions, keeping its hook point, its swing and its action name
so the hook rules and the rigger are untouched.

**Model recommendation.** Opus.

**Verify.** Every class regenerates; the hook and bay suites pass unchanged. The user judges matched
pictures of the Pandora's trapeze and the new one, and of each class's bays and cranes.

**⚠ Traps.** Nothing of the original's mesh or texture enters the repository; the girder frame is the
kit's own geometry. The kit files are one lane: this item, H30, H31 and the Imperial's reshape do not run
at the same time.

## H30 ☑ The side crane clears the hull and swings from a door

**Landed.** The side crane was drawn at fixed heights over the car's floor, sized for the cargo hull's
14 m gallery, so on Chicago's 7 m car its cab, jib root and stowed jib lay inside the envelope. It is
now measured from the car's own roof and wall: the mast stands 2.5 m inside the wall, the jib's top
1.2 m under the roof, and the jib stows inside the car behind one plated leaf in the wall
(`crane_side_door_r`, hinged at its foot, a dark well behind it), which swings out and down to lie
level. A hoist with a triangular hoop (`crane_side_hoist`) hangs from the tip and reels up first. Door,
hoist and arm are keyed in the crane's own action, which is 6.5 s long (hoist 1 s, swing 4 s, door
1.5 s); `ZeppelinHooks` reads the length from the model, so no game code changed. The generator refuses
a side crane on a gallery, in a car too low for its jib, or with a door past the car's straight stretch.
The cargo hull's side crane takes the same door in its gallery's starboard wall. Hook points are
unchanged.

**Verified.** The runs under H29, on the same tree. The orchestrator viewed the review render of
Chicago's crane deployed through its doorway and the in-game pictures of the door shut.

**Still open.** Chicago's stowed stern crane was not looked at. No in-game picture shows the side crane
deployed. The user's look verdict is owed.

**Original approach (kept for reference).**

**Goal.** A side crane is not stuck in its hull, on Chicago first, and it comes out of a door in the
gondola or gallery beside it, so its place on the hull makes sense.

**Evidence (confidence: lead-only).** The user's look: Chicago's side crane sits inside the hull, and a
side crane has no opening it could come from.

**Approach.** Mount `crane_side` on the gondola or gallery at its station in place of the envelope, with
a door in that wall that opens before the arm swings and shuts after it stows, in the crane's own action
so the hook's approach drives both. A class whose side crane has no gondola or gallery at its station is
refused by the generator with a line that says so.

**Model recommendation.** Opus.

**Verify.** Chicago and the cargo zeppelin regenerate with the crane clear of the hull stowed and
deployed; the hook suites pass; the door travels to a co-op guest with the crane's action. The user
judges the pictures.

**⚠ Traps.** Chicago's stowed stern crane leaves its hook showing under the tail cone; fix it here if
it is the same fault, and say so if it is not.

## H31 ☑ A class's siege guns are spread over its gas bags

**Landed.**

- **Class file.** A `shape.batteries` entry's `at` is one station or a list with one station per gun. Each
  station gets a casemate of one gun, all in the battery's one node, and the one deploy action opens
  every door.
- **The rule.** The generator refuses a class file that puts more of a flank's guns under one gas bag than
  an even spread needs (guns over bags, rounded up).
- **Stonewall.** Each flank's three guns stand at stations 0.13, 0.47 and 0.80, one to a gas bag, 177 m and
  182 m apart. A torpedo (`wep_14`) bursts within 30 m.
- **Unchanged.** Node names, the firing order, each gun's own door and pool, the rigger and the class
  reader. No other class gained guns.

**Verified.** The agent's runs: build 0 warnings; the unit test `StonewallSpreadsItsSiegeGunsOverItsGasBags`
over the class file and the baked model; `zeppelin-broadside`, `zeppelin-cannon-burnout`,
`zeppelin-cannon-stowed` and `zeppelin-class-live-stonewall` pass unchanged. The complete battery passes
on the committed tree.

**Still open.** The user's verdict on the picture. No in-game picture shows the doors open. Whether another
class carries siege guns the journal does not list is the user's decision.

**Original approach (kept for reference).**

**Goal.** As a rule for every class, a hull's siege guns are spread over its gas bags, so that neither
one strike nor the loss of one gas bag takes all of them: a set's guns stand at separate stations along
each flank, no two under one gas bag where the hull has bags enough.

**Evidence (confidence: traced).** Of the journal classes only Stonewall lists siege guns (one set, 4
inch), built as one battery of three guns a flank at station 0.475 with 9 m between the guns
(`stonewall.json`, `rules.json` `battery_guns`).

**Approach.** Let a class's `batteries` place its guns at several stations, a battery of one gun being
the smallest, and spread Stonewall's three a flank along its length, one to a gas bag. The generator
refuses a class file that puts more guns under one gas bag than the spread needs. Each gun keeps its own door, its own
hit points and its place in the broadside's firing order. <TODO: the user decides whether any other class
should carry siege guns the journal does not list.>

**Model recommendation.** Opus.

**Verify.** Stonewall regenerates with its guns apart by more than a torpedo's blast radius; the battery
and broadside suites pass with the new stations; a unit test over the class file. The user judges the
picture.

**⚠ Traps.** A dead battery gun disappears with no wreck; that stays as it is unless the user asks.

## H32 ☑ Turrets sit on seats built for them

**Landed.**

- **The seat.** Every turret stands in a steel ring collar (3.35 m radius) on a plinth that fairs from the
  surface under it. The plinth is of what it stands on: canvas on the envelope, plate under a car or pod,
  steel on a nacelle. A plinth point that would lie along the skin goes under it instead.
- **The cupola.** A gun turret is a glazed ball on a turning ring, framed in steel ribs, with a slot the
  guns elevate in, after the journal's renders. Its metal is bare steel under every livery. The flak mount
  keeps its drum.
- **The tail.** The stern carries on in its own canvas into a housing with a deck for the turret, with no
  band and no neck.
- **The engine place.** A nacelle that carries a turret widens behind its exhaust into a deck.
- **The gun pod.** A new turret place `pod`: a nacelle with no engine on an engine's outrigger, refused
  where it fouls a nacelle. No committed class uses it.
- **The cargo hull** takes the same seat and cupola for its dorsal and ventral guns.

**Verified.** The agent's runs: build 0 warnings; turret counts and node names unchanged; the five
`zeppelin-class-live-*` suites, `zeppelin-class-flag`, `zeppelin-class-crash`, `career-hookup`,
`career-mooring`, `career-traffic` and both co-op class suites pass; the unit test `AGunPodIsATurretPlace`.
The complete battery passes on the committed tree.

**Still open.** The user's verdict on the pictures, and which class takes a gun pod. Echo's tail housing is
about 20 m long. The guns depress to 17 degrees before they meet the collar. The cargo hull's plinth edge
reads soft.

**Original approach (kept for reference).**

**Goal.** No turret looks stuck on. The tail turret is seated in the stern, and a turret that rides an
engine today rides a pod of its own shape.

**Evidence (confidence: lead-only).** The user's screenshots of Chicago in the free camera: the tail
turret is a pedestal that touches the tail cone's point from behind, and an engine's turret is a cupola
set on top of the engine nacelle, as large as the nacelle's nose.

**Approach.** Both forms exist, by the user's word. Give the kit a gun pod, a nacelle shaped to carry a
turret and no engine, as a turret place of its own in the class file, and reshape the engine nacelle's
back so a turret at the `engine` place sits in it and not on it. Seat the tail turret in a collar that closes the stern's point. Look at
every other place (nose, dorsal, gondola) on all four classes and fix what floats or sinks.

**Model recommendation.** Opus.

**Verify.** Every class regenerates, turret counts and the turret suites unchanged. The user judges
pictures of each place on each class, beside the screenshots that showed the fault.

**⚠ Traps.** A turret's node names and its place in the rigger's order stay as they are, or the
journal's mount counts and the runtime suite move with them.

## H33 ☑ Strafe wires as an option of a hull

**Landed.**

- **The original.** Only the Pandora (`rock_zeppelin`) carries wires: `battlement1/2/3/5`, each under a gas
  bag, polygon-tested collision with no record, script or health of their own. Four rings stand at the
  gas-bag seams (z -128, -32, +64, +160 on a 559 m hull of radius 38.8), each raked 12 aft, with five
  posts at 30, 90, 150, 210 and 330 degrees from the envelope out to radius 57.1, four inner spans (corners
  at radius 45.3, sagging to 39.5) and four outer spans (corners at 53, sagging to 45.9). The bottom is
  open and no wire runs along the hull.
- **Node contract.** A model that can carry wires holds one drawn part `wires` and convex hulls
  `col_wire0..n`. `CargoHull.Build` shows the part and keeps its colliders where the class's `shape.wires`
  or the caller asks, and hides it otherwise; a hidden part's colliders are off. Asking on a model without
  the nodes logs one line.
- **The gang's upgrade.** The save holds `zeppelin.wires`; the Hull list at a shipyard ends with a
  `Strafe wires` row at 10,000 (TUNE), bought once, in force at once, kept through a change of class and
  not removable. The sortie spec carries it to a co-op guest.
- **The rings.** The kit strings the Pandora's ring at a class's gas bag seams, scaled by the envelope's
  radius, one collision hull `col_wire<i>` a ring. A ring is strung only where every run stands 2 m clear of
  the fins, pods, propellers, turret traverses, gondolas, cranes, bay launch paths and lines of fire. A
  ring whose seam fouls slides along the hull to the nearest clear station, at most a quarter of a gas
  bag. Echo has one ring, Chicago three, Stonewall two, Imperial two, the cargo hull one. No class asks
  for wires by default.
- **Not built or unsure.** The wires are one node on the hull, so a burnt gas bag does not take its ring
  with it. The suite sweeps the player's hulls through Echo's own ring and over it; no AI attack run on a
  class hull exists in any suite, so none is checked against the wires.

**Verified.** The agent's runs: build 0 warnings; `zeppelin-strafe-wires`, `zeppelin-class-flag`,
`zeppelin-class-live-echo`, `career-hookup`, `career-mooring`, `career-defence`, `career-sortie`,
`net-coop-career-hulls` and `net-coop-career-classes` pass with the unit tests; `-Quick` passes. A unit
test holds every committed model to `wires` and `col_wire0`, and the suite builds the Imperial with its
rings. The complete battery passes on the committed tree.

**Still open.** The user's look verdict and a strafing pass at the controls. The Imperial's rings pass
2.4 m from its engine pods.

**Original approach (kept for reference).**

**Goal.** A class hull can carry strafe wires, the cables strung around the Pandora and some other
original hulls, as an option of the class or as an upgrade of the gang's zeppelin.

**Evidence (confidence: lead-only).** The user's recall of the original's hulls: the wires are extra
colliders that make it harder to strafe alongside the zeppelin. They bear on players, since AI planes do
not strafe close to a hull.

**Approach.** Confirm against the Pandora's model that its wires are collision geometry with no damage
rule of their own. Then build them as a kit part around the envelope, drawn thin and given collision
hulls a plane strikes as it strikes the hull. Both switches exist, by the user's word: a class file can
carry wires for the class, and the gang's zeppelin can buy them on the zeppelin page whatever its class.
The model holds the wires as nodes of their own, shown and solid only where one of the two asks.

**Model recommendation.** Opus.

**Verify.** A harness check that a plane flown into a wire collides and one flown clear of the wires does
not, and that an AI plane's attack run on a wired hull does not end in the wires. The user judges the
look and flies a strafing pass.

**⚠ Traps.** Collision hulls thin enough to read as wires can be missed by a fast plane between two
physics steps; size the hulls for the fastest plane, not for the drawn wire.

## H34 ☑ Gondolas have front windows and a streamlined form

**Landed.**

- **Front windows.** The box gondola has windows in its nose taper on every class.
- **The streamlined form.** A gondola entry's `"form": "streamlined"` gives a rounded glazed nose and a
  faired tail on the same flat floor and straight walls. The generator refuses it on a gallery and where a
  bay or hangar passes the flat floor. No committed class uses it.

**Verified.** The agent's runs: the Imperial's build is byte identical with no form named; a scratch Echo
with the streamlined form builds and renders; the class suites listed under H32 pass.

**Still open.** The user's verdict on both forms, and which class takes which.

**Original approach (kept for reference).**

**Goal.** Every gondola that faces forward has windows in its front, and a class can choose a streamlined
gondola in place of the plated box.

**Evidence (confidence: traced).** The kit has one gondola (`zeppelin.py` `gondola`): a plated box with
tapered ends and a row of windows on each side, none in the front.

**Approach.** Add front windows to the existing gondola's forward taper. Add a second gondola form with a
rounded nose and a faired tail, after the control cars of the original's hulls and of period airships,
named in the class file's gondola entry; the box stays the default so no class moves until its file asks.

**Model recommendation.** Opus.

**Verify.** A class that names no form regenerates with only its front windows changed. The user judges
pictures of both forms, and says which class takes which.

**⚠ Traps.** A gondola carries turrets, hangar bays and a side crane's door; the streamlined form
keeps the flat floor and walls those parts mount on.

## H35 ☑ The Imperial's gallery closes on the hull, with a bridge, a flush crane door and swept fins

**Landed.** All five points are built, with numbers measured off the original's `workersvoyagezep`.

- **Gallery ends.** The gallery takes the original's lower-unit section (`GALLERY` in the kit) and closes
  through a measured taper at each end whose top stays on the envelope: the bow to an edge from station
  0.161 (full section from 0.252), the stern through a long curve to a thin edge at 0.936.
- **Bridge.** Where the front deck holds the bow, the wall is glazed round the nose with a mullion at each
  ring. The deck windows run 0.161 to 0.392 and 0.749 to 0.936.
- **Overhang.** The modelled sill bar is gone. The sill is a painted strip on the straight wall only, and
  no window stands where the section narrows.
- **Flush door.** `hull_door(ring, za, zb, leaves, centre)` cuts a stretch of the hull's own lofted skin
  into hinged leaves (canvas outside, plate inside), `door_well` builds the dark well behind it and
  `door_motion` keys a leaf. The trapeze's leaves `crane_trapeze_door_l/_r` are keyed inside the crane's own
  action, now 4.5 s (arm in over 0 to 3 s, door shut over 3 to 4.5 s), so the door cannot fall out of step
  and no game code changed. The trapeze stows inside; the action's name, the hook
  point and the swing are kept. Both hangar bays take the same flush door (`hangar_in`, leaves
  `hangarN_door_l/_r`), as the original's bay doors lie flush in the gallery floor.
- **Fins.** `fins_tri_y` follows the original's measured leading and trailing edges (`TRI_Y`): the tips
  sweep aft and up.

**Verified.** The agent's runs on this tree: build 0 warnings; the zeppelin, model-animation, hull-choice
and career-zeppelin unit tests (240) pass; `zeppelin-class-live-imperial`, `zeppelin-class-flag`,
`zeppelin-hangar-bay`, `career-hookup`, `career-traffic` and `net-coop-career-classes` pass; `-Quick`
passes. Echo, Chicago, Stonewall and the cargo hull regenerate byte for byte. The orchestrator viewed the
gallery's front and back, the door open, the fins from the side and the hull in flight.

**Still unlike the original, or flawed.** The gallery's
collision is one box from end to end, so it covers empty air beside the tapers. The original's belly
fairing and the skeg at the stern are not built; its tail hook is fixed where ours is a crane
behind a door; our fins are about 1 m thicker at the root. The look verdict is D17's.

**Original approach (kept for reference).**

**Goal.** The reshaped Imperial reads as the original's Worker's Voyage where the user found it short: the
gallery meets the envelope at its front and its back with no gap, it has a bridge with windows to the
front, nothing long and thin overhangs its ends, the crane's door is part of the gallery's own hull, and
the fins are swept as the original's are.

**Evidence (confidence: lead-only).** The user's look at the reshaped Imperial in the free camera. The
review renders show the gaps where the gallery's ends curve up short of the envelope, and thin rails at
window level that run past both ends of the gallery.

**Approach.** Close the gallery's ends onto the envelope. Give its bow a bridge: a glazed front under the
forward deck. Take the long modelled elements under the windows off the model and, where they read as
detail worth keeping, paint them into the gallery's texture. Build the trapeze's door as a piece of the
gallery's hull, the same curved shape and the same canvas, opening as a bay's leaves do, in place of the
casing that hangs under the floor. Sweep `fins_tri_y`'s leading edges after the original's fins.

**Model recommendation.** Opus.

**Verify.** The Imperial regenerates and the other classes stay byte for byte; the hook, bay and class
suites pass. The user judges matched pictures of the original and the new hull: bow, stern, the gallery's
ends, the bridge, the door shut and open, the fins from the side.

**⚠ Traps.** The trapeze's action name, its hook point and the door's place in the hook's approach stay
as they are, so the hook rules and a co-op guest's replay are untouched. A flush door for the trapeze is
the same idea as the side crane's door in H30; build the door once, for both.

## H36 ☑ Closed gallery ends, outlined hull doors and formed rudders

**Landed.**

- **Bow.** The hole was face winding: the taper's faces were oriented from the middle of the full section,
  so the narrowed keel faces pointed inward and the game culled them. Each face is wound from its own
  section's middle (`gallery()`); a count of inward-facing taper faces fell from 50 to 0.
- **Stern.** `GALLERY_STERN` closes through a long curve to a thin edge, its top on the envelope. The
  taper takes 0.19 of the gallery's length, clear of the aft hangar door, the aft engines and the lower
  fin.
- **Door outlines.** Every `hull_door` leaf carries a dark seam 0.3 m wide (`DOOR_LINE`) round its edges
  and along the split, as strips in the skin's own plane. The strips are not canvas, so a livery does not
  repaint them.
- **Rudders.** The kit's `fin()` builds a rudder on every fin form but `fins_h`: a panel of up to 18 m
  chord and at most half the fin's, four tenths of the fin's thickness at its hinge, behind a 0.25 m
  slot, in the fins' canvas a tone darker (`hull_tape`), so it takes the owner's paint. The painted hinge
  line is gone. Fin logos moved forward to clear it (`LOGO_Z`), and the cargo hull's `fins_swept` rudder
  starts past the shared logo (`RUDDER_FROM`). The rudders do not move, as the original's hulls have no
  rudder part at all.

**Verified.** The runs under H29, on the same tree. The orchestrator viewed the in-game pictures: the bow
from ahead and from below, the stern from the side and from astern, the floor doors in Empire State and
black-swan, and the fins of the Imperial and Chicago beside the user's picture of the original.

**Still open.** On the Imperial the rudder's forward edge follows the blade's bent trailing edge where the
original's is straighter. No balance horn or hinge fairing is built. The user's look verdict is owed.

**Original approach (kept for reference).**

**Goal.** The class hulls look better than the original's, by the user's word. The Imperial's gallery is
closed at its bow, its stern closes by its own curve, a flush hull door shows its outline, and a fin
carries a formed rudder.

**Evidence (confidence: lead-only).** The user's look in the free camera and two pictures. Their
screenshot from ahead shows the gallery's bow as an open ring one sees through, which a Blender review
render showed only as a sliver. The stern's blunt end face reads as cut off. A shut hull door shows no
seam. The original's fins carry each rudder as a distinct stepped panel, where the generated fin has a
painted chevron line.

**Approach.** Close the bow taper's last ring and check the winding in the game. Carry the stern taper's
curve on until the section reaches a point or a thin edge, with no end face, shortening the full section
where the tail would meet the lower fin, the aft engines or the aft bay; this departs from the original's
blunt stern on purpose. Paint a thin dark seam round each leaf of a `hull_door` and along the split, with
nothing proud of the skin, readable under any livery. Build each fin's rudder as a control surface of its
own form along the trailing edge, with a hinge step against the fixed fin, through one kit helper for
every fin form; it does not move.

**Model recommendation.** Opus. It rides with H29 and H30, which hold the same kit files.

**Verify.** In-game pictures, since a review render hid the hole: the gallery's bow from ahead, its stern
from the side and from below, the gallery floor with its doors shut in two liveries, the fins from the
side and from astern. The user judges them.

**⚠ Traps.** A cap face wound inward is drawn in Blender and culled in the game. The seam must survive
the livery masks, which repaint the canvas.

## I37 ☑ Paint jobs after the journal's pictures

**Landed.**

- **Several paint jobs a kind.** A class file's `shape.masks.<kind>` is one mask or a list of named ones.
  The first keeps the kind's file name; each further one bakes to a file of its own name. A mask may list
  the factions that always wear it. A new area kind, `blocks`, paints seeded block camouflage.
- **Pattern from the picture, colours from the owner.** A paint job carries no colour; the owner's three
  livery colours tint it as before.
- **Which one a hull wears.** The job its caller names, else the first that lists its owner, else a draw
  from the owner's id and the hull's node, the same on every co-op peer and after a load.
- **The gang's hull.** The livery list's worn row names the paint job and a press steps to the next. The
  save keeps the pick, a new livery clears it, and the sortie carries it to a co-op guest.
- **The jobs.** Stonewall `bullrun` (block camouflage, the Confederation of Dixie's), Chicago `schaumburg`
  (a flank stripe sweeping into the belly), Imperial `caledonia` (waistband, the Empire State's) and
  `worker` (waistband and fins, the Russians'), Echo `legacy` (a rising belly, the Republic of Texas's)
  and `sanjacinto` (dark hull, light fins, the Black Swan's), cargo hull `lorain` (a broken band between
  pinstripes) and `phoenix` (sawtooth).

**Verified.** The agent's runs: build 0 warnings; unit tests over the class reader's paint jobs, the pick
and a baked file for every job; the class, career and co-op class suites pass; each job's "painted as"
log line read from a probe of its owner. The complete battery passes on the committed tree.

**Still open.** The user's verdict on every paint job. Chicago under Blake Aviation and `phoenix` under
the Black Hats read low in contrast, since their owners' colours sit close. `caledonia` under the Empire
State is navy where the picture is white. No suite presses the picker's row or asserts the co-op field.
Reordering a class file's mask list changes which job a seeded hull draws.

**Goal.** The classes wear the paint of the journal's pictures as variants, by the user's word.

**Evidence (confidence: lead-only).** The journal's pictures of the Bull Run, the Schaumburg Freight hull,
the Caledonia, the Workers Voyage, the Legacy, the San Jacinto, the Lorain and the Phoenix.

## I38 ☑ San Jacinto and Kyritz classes

**Landed.**

- **San Jacinto.** The Republic of Texas's frigate: 457 m, five gas bags, six engines, 20.1 m/s, average
  armor, eight twin .50 turrets (six on the engines, nose, tail), two batteries of three 5 inch guns a
  flank, two hangar bays, a trapeze, a reserve of 18, fish tail fins, two cars. Price 80,000.
- **Kyritz.** The German destroyer: 463 m, five gas bags, sixteen engines in two clusters, 27 m/s, average
  armor, strafe wires shown as built, sixteen twin .40 engine turrets with a .70 turret at nose and tail,
  one battery of three 4 inch guns a flank, one hangar bay, a trapeze, a reserve of 18. Price 150,000.
- **The ladder.** Every rung of the hull ladder has a class: an assault at threat 2 draws San Jacinto and
  at threat 3 Kyritz. Seed 32's assault strikes Kyritz and boards it on its trapeze.
- **Rules.** A 5 inch siege gun does 1.25 of the 4 inch gun's damage. No kit change; the five older models
  are untouched.
- **Paint.** Each class has masks for the four owner kinds, the nation's first after its journal picture
  and one more paint job (`legacy` on San Jacinto, `doppelganger` on Kyritz).

**Verified.** The agent's runs: build 0 warnings; the whole unit project; 23 engine suites, the two new
`zeppelin-class-live-*` (release tier) among them; `-Quick`. The complete battery passes on the
committed tree.

**Still open.** The user's verdict on both. The guesses the journal left: San Jacinto's size class
(Average, 1500 ft is the boundary), its six turrets on its engines, Kyritz's reserve of 18, "3x4in" as one
set of three, the heavy turret as .70. Kyritz's engines stand in two clusters where its picture has even
rows, since even rows left room for one wire ring. Its bow band's edge is ragged and its middle siege gun
stands close under an engine pod. San Jacinto's fins reach past the hull's radius and carry no stripes.

**Goal.** New zeppelins built from the journal, by the user's word, that fill the frigate and destroyer
rungs.

**Evidence (confidence: lead-only).** The journal's stat blocks and pictures of the San Jacinto and the
Kyritz; every figure the journal does not print is a guess listed above.

## I39 ☑ Sealth and Legacy classes

**Landed.**

- **Sealth.** Pacifica's carrier frigate: 408 m, 54 m beam, three gas bags, twelve engines along the
  waist, 27 m/s, average armor, strafe wires shown as built, twelve .40 engine turrets with a .70 turret
  at nose and tail, one set of two 2 inch guns a flank, one long streamlined gondola with the bay doors,
  one hangar for a reserve of 18, a trapeze, and five fins in a star. Price 80,000.
- **Legacy.** The Republic of Texas's battleship: 610 m, 108 m beam, seven gas bags, eighteen engines,
  18 m/s, average armor, nine .40 and nine .60 engine turrets with .70 turrets at nose, tail and gondola,
  one set of three 6 inch guns a flank, two hangars for a reserve of 72, a trapeze, two streamlined cars.
  Price 250,000.
- **Kit.** A fin form `fins_star`, five fins 72 degrees apart with one on the spine. The seven older
  models build byte identical with it.
- **Rules.** Siege factors of 0.5 for a 2 inch and 1.5 for a 6 inch gun.
- **The ladder.** Two classes share the frigate rung and two the battleship rung; an owner's own nation's
  class comes first, as before.
- **Paint.** Each has masks for the four owner kinds, the nation's first after its journal picture
  (`tacoma`, `bluebonnet`) and one more (`utah`, `yellowrose`).

**Verified.** The agent's runs: build 0 warnings; 25 engine suites with the two new release-tier
`zeppelin-class-live-*`; `-Quick`. The complete battery passes on the committed tree.

**Still open.** The user's verdict on both. Legacy grades average in armor and flies 18 m/s, weaker than
Stonewall, since the journal prints only "Yes" and a slow role; its 108 m beam is wider than any hull flown
at the controls so far. Legacy's fins are the long form with no blended root and its doubled engines are
single pods. Sealth's colour boundary is ragged (I40). Some pictures of the round predate a paint fix.

**Goal.** Two more of the journal's classes, by the user's word: a frigate for Pacifica with a star tail
and the largest hull the journal allows.

**Evidence (confidence: lead-only).** The journal's stat blocks and pictures of the Sealth and the Legacy.

## I40 ☑ A narrow painted band keeps a clean edge

**Landed.**

- **Edge wander by width.** An area narrower than 60 m along the hull or 45 degrees round it takes that
  share of the mask bake's edge wander, so a band a few metres wide has an even edge and a wide area
  keeps its wander. An area with `clean: true` takes none.
- **Sealth.** The `tacoma` job's colour boundary is `clean`, a straight line.
- **Rebaked masks.** Kyritz's band and stripe, the Imperial's waistbands, Sealth's boundary and every
  other narrow area of the eight classes.

**Verified.** Every model and atlas of the eight classes is byte identical after the rebake, and so is
every mask without a narrow area (the pirate masks, San Jacinto's nation masks, all cargo zeppelin
masks). Before and after pictures of Kyritz's band, the Imperial's `caledonia` and `worker` waistbands
and Sealth's boundary, taken in the game.

**Still open.** The user's look verdict. Kyritz's band keeps a slight soft fringe.

**Original approach (kept for reference).**

**Goal.** A narrow band of a paint job (Kyritz's bow band, the Imperial's waistbands, Sealth's colour
boundary) has an edge that reads as painted, not as a fault.

**Evidence (confidence: traced).** The mask bake roughens every area's edge by the same amount
(`bake_masks` and `layout` in the kit), which on a band a few metres wide is most of its width. A mask
bakes only with its model, since it needs Blender's position map of the atlas.

**Approach.** Scale each area's edge roughness by its width over a reference width, capped at 1, so wide
areas stay bit identical. Rebake the classes with narrow bands.

**Model recommendation.** Opus.

**Verify.** Before and after pictures of Kyritz's bow band; a wide area's mask hashes unchanged.

**⚠ Traps.** A full rebake of a class regenerates its atlases, so its other baked files may move.

## I41 ☑ Liberty class

**Landed.**

- **Liberty.** The Empire State's military cargo zeppelin: 423 m, 55.5 m beam, three gas bags, twelve
  engines in two rows on outriggers, 37.6 m/s (the journal's 84 mph), light armor, no turrets, no siege
  guns and no hangar, one long streamlined car with the bay doors, a trapeze ahead of the car and a side
  crane behind a door in the car's wall, a fish tail. Wire rings at its two seams, not shown as built.
- **Paint.** Masks for the four owner kinds; the nation's first, `liberty`, is plain after the journal's
  picture, and a second nation job `appalachia` paints the belly in the second colour.
- **Traffic.** A candidate hull for the escort and client jobs beside the other cargo classes. It keeps
  no reserve, so the shipyard does not list it.
- **Cargo zeppelin.** A hull without the side crane hides that crane's hoist with it. The door leaf in
  the gallery wall shows on every hull, since the wall has its doorway on every hull.
- **Suite seeds.** The generated raid flies contract seed 3 and the co-op client defence seed 662, so
  each check still flies the hull it means to check.

**Verified.** A release-tier live suite `zeppelin-class-live-liberty`; unit tests on its resolved
figures; pictures in the game from the side and from ahead and below, in every paint job.

**Still open.** The user's look verdict. Its size class (Average) is a judgement by length. It is the
fastest hull, above the Fast band. A career hull that launches planes from a trapeze yet is not for sale may want a shipyard
row.

**Evidence (confidence: lead-only).** The journal's stat block and picture of the Liberty.

## I42 ☑ Lean bows, straight rudder hinges, engine sizes

**Landed.**

- **Bows and sterns.** `shape.nose` names the bow's form, `round`, `fair` or `pointed`. Every class wears the
  `fair` bow over a longer share of its length; Stonewall, San Jacinto, Sealth, Legacy and Liberty taper over a longer
  stern, and Imperial closes nearly to a point. A nose turret stands where the lean bow has flattened.
- **Rudders.** Every rudder turns on one straight hinge with two straps a face. The fish tail is redrawn
  through the Imperial's pictured fin, with its hinge slanted across the crescent; the inverted Y has the
  same hinge.
- **Engines.** An engine row's `size`: `small` (Imperial), `medium` (the other classes) and `large` (the cargo
  zeppelin). A turret on an engine scales with it. The outrigger's struts meet the
  envelope beside their pod, so an upper row's no longer climb the hull. The spinning disc takes its
  width from the model's blades.
- **Paint.** Imperial's `caledonia` and Liberty's `liberty` leave the canvas bare where the journal's
  pictures are white and grey.

- **Lab.** `--zeppelin-lab` stands one hull on the empty stage to pick, animate, shoot apart, fight, dock on and respawn
  from the files on disk (`docs/controls.md`).
- **Effects.** A class hull's parts die in their fireballs, fires and smoke in a shipped chapter too.
- **Approaches.** Each crane stands out before a plane at the boarding band's top speed arrives.
- **Ways aboard.** A docked plane hangs under the hook by its own, as the original's does. A ladder and a door lead from
  every hook into the hull. Legacy's and San Jacinto's trapezes stand in their second hangar bay; a hull with one bay keeps
  its trapeze beside it, since its wingmen drop out of that bay while the captain hangs. Imperial's comes through a door of
  its own in the gallery's floor.
- **Stern cranes.** Only a tail whose spine fin clears the doorway takes one, so Chicago carries its side crane alone and
  the cargo zeppelin's seed never pairs the crane with its long tail.
- **Broadside guns.** A dead gas bag takes the guns standing on it, with their casemates. It also takes every
  turret that stands off the keel line.
- **Broadside targets.** A broadside fires at zeppelins alone. At a plane it runs out and holds its fire. The turrets defend
  a career's hull, and the Gun Deck module and the gunner's skill work on them.
- **Liberty's weapons.** Liberty is the Pandora's class and carries its weapons. Its twelve side turrets stand on a new
  mount, `outrigger`: a railed gangway from an engine's nacelle out to a small platform, as the Pandora's do.
- **Built size.** A class's hull is 1.32 times its journal length, the factor between the original's hulls and the journal:
  the Pandora is 556 m against Liberty's 423, the Workers Voyage 740 m against Imperial's 561. The envelope, fins and
  gondolas grow; engines, turrets, cranes and bays keep their size. The cargo zeppelin stays at 666 m.
- **Canvas lines.** The canvas's lines run from bow to stern as the journal draws them, 18 round the hull, 12 on San Jacinto
  and 8 on Imperial. Only Imperial and Kyritz also carry a ring at each gas bag seam.
  They are a picture of their own over the hull's atlas (`<class>_lines`), drawn with the paint masks off the finished model,
  so a change to either needs no bake.
- **Tail at a distance.** The stand-ins a hull draws past 4 km hold no fins, so the fins stay drawn at every distance.

**Verified.** The complete battery passes with all ten hulls baked at their built size. `zeppelin`, `career-hookup` and
`model-animations` pass, with `zeppelin-class-live-*` for every hull and `zeppelin-lab`. Every hull's lines read in the game from
430 m and 700 m. The wire ring table in `docs/formats/zeppelin-classes.md` matches the models. The paint on the stand-ins past
4 km is not judged, since the empty stage's fog covers it there.

**Still open.** The user's look verdict.

**Evidence (confidence: direction-sound).** The journal's side views and the original's nacelles,
measured: 13.0 m by 3.8 m on most hulls, 15.5 m by 7.4 m on the Pandora.

## I43 ☑ Ridgerunner, Altsoba, Paladin, Lorain and Stratoliner classes

**Landed.**

- **Patrols.** Ridgerunner (Appalachian Territory: six engines with a light gun each, a reserve of 18, for sale) and
  Altsoba (Navajo Nation: eight engines in stacked pairs near the tail, ten light guns, no reserve). Both stand beside
  Echo for a threat 1 assault.
- **Carrier.** Paladin (Blake Aviation: 1,560 ft long and 84 m across at journal size, the user's choice over the entry's 215 ft, ten engines, 64 mph, twelve .70 guns, three rocket turrets, six
  6 inch guns a flank, two hangar bays, a reserve of 54), fitted out after the original's Promised Land (`hk_zep`, C1/M04). No career job asks for the Carrier role, so it flies in traffic and is for sale.
- **Freight deck.** A gondola form any class file can ask for: an open deck on braced frames, a control car under its
  fore end, and loads along it, `tanks` or a `shed`. Lorain carries it (sixteen engines in stacked pairs, Fast).
- **Passenger decks.** A second gondola form, `tiered`, and canvas `masts` on the spine or the keel. Stratoliner carries
  both (British, eight engines, three speed stripes).
- **Fins.** Three tails: `fins_notch`, `fins_box` and `fins_flare`.
- **Suite seeds.** The client defences fly seeds 1086 (Imperial) and 2963 (Chicago). `HullChoiceTests` ties each suite
  seed to its class, so a further class that moves a pick fails there.
- **Shipyard.** A yard sells three classes a week (`CareerTunes.ShipyardClasses`), drawn from its port's seed and the week,
  never the gang's own hull.

**Verified.** The complete battery, the 95 release-tier career, zeppelin and co-op suites, and
`zeppelin-class-live-*` for the five hulls.

**Still open.** The user's look verdict. The journal prints neither Lorain's nor Stratoliner's length, size or lift; Stratoliner's
708 m is the user's choice of about 700 m at an unchanged beam, and
Altsoba's length is a guess.

**Evidence (confidence: lead-only).** The journal's stat blocks and pictures of the five.

## I44 ◐ Cleveland, Hercules, Machiavellie, Scimitar and Sentinel classes

**Landed.** Twenty hulls in all, the cargo zeppelin counted.

- **Cargo.** Cleveland (Empire State: eight engines, Slow, Lorain's freight deck full of tanks, six gas bags) and Hercules
  (Hughes Aviation: four large engines, a deep pointed hull, a cargo bay). A contract for or against Hughes Aviation flies
  Hercules, since a nation's own class is preferred.
- **Warships.** Machiavellie (Industrial States, Kahn & Sons: a battleship of ten engines and ten twin .50 turrets, no siege
  guns), and the patrols Scimitar (Kahn & Sons) and Sentinel (Hollywood). None has a plane reserve, so no shipyard sells one.
- **Fins and paint.** One tail, `fins_round`, and leaning bands by edges past ±90°.

**Verified.** The complete battery and the 100 release-tier career, zeppelin and co-op suites, `zeppelin-class-live-*` for
the five among them. A raid boards Hercules on its trapeze.

**Still open.** The user's look verdict. The journal prints no length for any of the five.

**Evidence (confidence: lead-only).** The journal's entries and pictures of the five.

## J45 ☑ The cargo hull's flak turrets look like flak turrets

**Landed.** The cargo hull carries the flak turret model.

**Original approach (kept for reference).** The cargo hull fires flak from turrets modelled as gun turrets. Its turrets take the flak model, as the classes' flak turrets do.

## J46 ☑ Damaged hangars and gas bags do not smoke

**Landed.** No smoke rises from hangars or gas bags. A damaged gas bag dips between its girders instead.

**Original approach (kept for reference).** A damaged hangar or gas bag smokes as an engine does. Fabric and hangar walls do not burn that way, so neither smokes.
**Decision.** A damaged gas bag's envelope sags a little and its canvas darkens as its damage rises; a damaged hangar shows
nothing extra. Hit feedback
on the envelope is #651.

## J47 ☑ Closed interiors and recessed bay doors

**Landed.** Bay interiors are closed, and the doors sit recessed in the hull.

**Original approach (kept for reference).** A hangar's or bay door's opening shows the gallery and the hull through its open sides. Each opening has dark walls on all four
sides, and bay doors sit in the same recess as hangar doors.

## J48 ☑ Guns clear of bay doors and windows facing down

**Landed.** Guns stand clear of the bay doors, and the chins carry Macon-style windows facing down.

**Original approach (kept for reference).** On the Hercules, Imperial, Liberty and San Jacinto a gun turret stands where the bay doors open; the turret moves clear of
them. Every front gondola gets windows facing down, which a crew needs to see a plane dock.
**Decision.** The windows are an angled row in the gondola's lower nose, sloping down and forward.

## J49 ☑ The look of a new gallery, a deployed battery, a wrecked engine and the Lorain's hull

**Landed.** The Imperial's gallery pattern runs to both of its ends. The battery, the wrecked engine and the Lorain's hull pass the user's look.

**Original approach (kept for reference).** The Imperial's gallery reads as one flat colour on a new hull, so its girders show. A deployed battery is hard to see against
its black recess and door, so the recess is lighter. A destroyed engine is plain black, so it keeps its structure charred. The
Lorain's white stripe down the middle of its hull goes.

## J50 ☑ Ball turrets beside top turrets

**Landed.** Outriggers carry ball turrets on a bracket at the gangway's end, with no platform. Engine nacelles keep top turrets, and the stern carries a ball. Each part's lowest elevation comes from its own geometry, and the bake stops if a barrel would cross its base.

**Original approach (kept for reference).** **Decision.** A ball turret, hanging below its mount, joins the kit and an engine row may choose it. The Liberty takes it on its
engines and at its stern in place of the tail point. The top turret stays the other choice, since it leaves an attack angle from
below. Turrets and engines as parts placed at load time are #652.
Every warship (Patrol, Destroyer, Frigate, Battleship and Carrier roles) takes ball turrets on its engines too; cargo hulls
and liners keep top turrets. A ball turret fires from straight down to 30° above level, all round except through its own
engine or the hull, and keeps the gun, calibre and hit points of the turret it replaces.

## J51 ☑ The Liberty and the Lorain dock under cover

**Landed.** The Liberty's trapeze lowers through its bay doors. The Lorain's trapeze sits in the closed part of its gallery.

**Original approach (kept for reference).** **Decision.** The Liberty's trapeze lowers through its bay doors. The Lorain's trapeze moves into the closed part of its gallery;
it gains no hangar and no reserve.

## J52 ☑ Engine turrets stop firing through their engines

**Landed.** Engine turrets keep the original's firing limits, raised where the part's own clearance demands it.

**Original approach (kept for reference).** An engine turret's downward limit lets it fire through its own nacelle. The limit is reduced until it clears.

## J53 ☑ The lab docks and releases in motion, and paints in Fortune Hunters' colours

**Landed.** The lab drops and reels in the hook in motion, and offers Fortune Hunters' colours as the `gang` owner.

**Original approach (kept for reference).** The lab's take and release jump the plane between states. Both play in motion, and a released plane drops clear before it flies
on (one struck the Hercules' bay doors). Fortune Hunters joins the lab's owners.
**Decision.** The drop applies to every hook release, career launches included, and the lab shares that path.

## J54 ☑ A duel table of every class against every other

**Landed.** `--zeppelin-duel` and `scripts/ZeppelinDuels.ps1` run headless at 500 m. The table also reports the rounds armour stopped. Turrets that cannot pierce a hull's gas bags aim at its engines, then its turrets.

**Original approach (kept for reference).** **Decision.** A headless run per pair of hulls at a fixed range and seed writes the time to kill, the winner and the parts that
went first. Each class also meets itself, and the original game's zeppelins, read from the user's data, take part beside the
new classes. It is a scratch report for tuning, not a gate. Each duel is a broadside pass: both hulls level, 1500 m apart, on
opposite parallel courses at their own speeds, capped at 5 minutes. After the first sample runs drew (class gun turrets see
500 m), the hulls turn back and pass again until one dies or the cap, and the default range is 500 m. The original zeppelins also join the lab's class picker.

## Wave K: turrets and engines as placed parts

**Why.** Every turret or engine change forced a rebake of all 19 classes and the cargo hull. With placed parts a hull bake holds
only mounting points, and the turret and engine models bake once and are shared. Source: #652.

**Decisions.** Wave J's look changes are not baked on their own: they bake once, together with K's mount points and part kit.
K builds only the mechanism; career upgrades (heavier turrets, bigger engines) stay out. #653 (hull-side sponson turrets) stays
later and becomes one more mount kind once K lands. Original zeppelins are untouched.

## K55 ☑ Mount points in the hull bake

**Landed.** Each class writes a `<class>_mounts.json.bin` beside its model, and the hull bake holds no turret or nacelle mesh.

**Original approach (kept for reference).** The generator writes a named empty per mount (`turret<i>`, `leng<i>`, `reng<i>`, outrigger, stern) carrying position, facing,
mount kind and arc. The hull bake holds no turret or nacelle mesh.

## K56 ☑ A part kit baked once and painted like the hull

**Landed.** `zeppelin.py --kit` bakes `zeppelin_parts` with 12 parts and its own atlas, painted in the owner's colours.

**Original approach (kept for reference).** A separate baked model per part: top turret, socket ball, flak turret, nacelle by size. Each has its own
atlas, painted by the hull's compositor so owner paint and wear reach it.

## K57 ☑ The rigger places parts on the mounts at load time

**Landed.** `GeneratedModels.Mount` places kit pieces under today's node names. A model with no mounts file reads as baked, so the cargo hull is unchanged.

**Original approach (kept for reference).** The rigger instances parts on the mounts and keeps today's node names, so damage parts, colliders, smoke, wrecks and the lab's
destroy and play tokens work unchanged.

## K58 ☑ The class file picks a part per mount

**Landed.** A turret line's `part` key picks a kit design, and the default for each mount is baked into the mounts file.

**Original approach (kept for reference).** A class names the part for each mount, with the class default used when nothing else says. A save field may override it later
for upgrades. Co-op peers read the same class default, so they agree without new net data.

## K59 ☑ A dead part shows its own wreck model

**Landed.** A dead part swaps to its kit wreck through the existing pool.

**Original approach (kept for reference).** A dead part swaps to its kit wreck (charred nacelle, burnt ball) instead of a baked twin in the hull.

## K60 ☑ Checks: mounts, kit, node-name baseline, load cost

**Landed.** `EachModelPlacesItsPartsFromTheKit` and `zeppelin_baseline.json` guard the mounts. Every class's live suite compares its nodes against the baseline. Liberty loads in about 1.5 s, against about 1.7 s before.

**Original approach (kept for reference).** ZeppelinModelTests check the mounts and the kit. An engine suite compares node names and part counts against a pre-K baseline
for every class. Load time is measured on the largest hull. Risk: a large rigger change; the baseline is its guard.
