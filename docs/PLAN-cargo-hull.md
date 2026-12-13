# Cargo hull: a CSVM-authored cargo zeppelin (#589)

**ACTIVE PLAN** (written 2026-12-12). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan builds one CSVM-authored rigid cargo airship and flies it on career cargo raids in place
of C2's `cargozep2`, C5's `cargozep3` and the `multiplayer1zep` fallback, and as the client hull of
escort and client defence on the fallback worlds. The hull has 8 destructible engines, five gas
bags whose canvas burns away, light turrets, its owner's faction colours and logo, three crane
positions and an optional landing deck. It starts with a live Blender blockout that the user
judges before any generator or game code is written.

The plan draws one `backlog` issue, #589, read in this session and open
(`<TODO: re-verify still-open against gh issue view 589 --json state + the code>` before wave C).
Its scope was widened by a grilling in the session that wrote this plan; the Decisions table is
that record. Out of scope: boarding by landing on the deck (its own issue), C3's `cargozep1`, the
client hulls of C3 to C5, and any change to plane liveries or faction paint data.

## Milestone goal

- A C2 or C5 cargo raid can strike its prize on engines with a visible engine kill, and the
  briefing and HUD name the engine goal there again.
- Every cargo raid outside C3 boards at a crane hook, at one of three positions drawn by the
  contract seed.
- The hull wears its owner's three colours and logo in one of four paint layouts.
- A dead gas bag burns its envelope section down to the rib frame, and a hull past its loss
  threshold sinks.
- Escort and client defence on the fallback worlds protect the cargo hull in the employer's
  colours.

**The hull is one generated model with data-driven liveries and fittings, never a model per
faction or per world.** A new faction or a new world costs no asset work.

## Decisions (2026-12-12)

| # | Question | Decision |
|---|---|---|
| 1 | Which cargo raids fly the hull | **All but C3**: it replaces `cargozep2` in C2, `cargozep3` in C5 and the `multiplayer1zep` fallback. C3 keeps `cargozep1`, whose engines work |
| 2 | Whose colours | **The hull's owner**: the contract's target faction on a raid, the employer as a client hull |
| 3 | Where the colours come from | **Existing data only**: the hangar pattern table (`CSVM/data/hangar_patterns.json`) for the 12 skin-only factions, the `paint` entry of `career_factions.json` for the 7 map nations. The user: "The colors can be taken from the custom planes hangar paint jobs" |
| 4 | How the livery is applied | **Several baked masks, tinted at run time**: one neutral atlas, one three-channel mask per layout, the faction's three colours tint it, the logo sits on named quads |
| 5 | Paint layouts | **Four, by faction kind**: nations wear flag bands, corporations a company stripe with a logo panel, security companies and the militia a plain hull with coloured bow and fins, pirate gangs a ragged dazzle. Logo on both flanks and the upper fin |
| 6 | Hook variants | **Position and approach**: side crane, ventral trapeze, stern boom, each with its own `hookpoint` |
| 7 | Landing deck | **Modelled, boarding later**: a dorsal deck fitting with collision; landing on it as a boarding is a separate issue |
| 8 | Fitting draw | **Seeded**: the contract seed picks one crane position at equal odds, and about one hull in four also carries the deck. Client hulls draw the same way |
| 9 | Engines | **8, four a side, wreck swap**: a kill stops the propeller, swaps the nacelle to a wreck mesh, bursts once and trails smoke |
| 10 | Hull defences | **Five gas bags and two to four light machine-gun turrets**, each turret destructible and a secondary. No broadside |
| 11 | Hull death | **Per-bag sections, then sinks**, with the user's addition: "use some kind of burning paper effect for it if possible". A dead bag's canvas dissolves along a noise front with an ember edge and leaves the rib frame |
| 12 | Design | **Original proportions, new detail**: the size and outline class of `cargozep2`, with denser detail (ribbed panels, keel freight gallery, outrigger nacelles, control car, ladders, rigging) |
| 13 | Quality bar | **The Appalachian recipe sized up**: a 4K hull atlas, a 2K fittings atlas, normal maps, and near, mid and far meshes. The user judges review renders, then the hull in flight |
| 14 | Client hull | **Fallback worlds too**: the hull replaces `multiplayer1zep` as the client hull of escort and client defence where no cargo hull is authored; those jobs are retuned |
| 15 | Prototype | **Live blockout, then script**: a blockout in the user's open Blender at true size in flat faction colours; once the user picks, the shapes are rewritten as a headless generator |

Provisional values, the user to confirm at the controls: the turret count (2 to 4), the deck odds
(1 in 4), the triangle figures (near 60 to 80 thousand, far under 5 thousand), and the size of the
escort retune.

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

### Wave A, Blender blockout

1. ☑ Measure `cargozep2`: bounds, engine and hook positions
2. ☑ Live blockout of the hull at true size
3. ☑ Blockout of the fittings: three cranes and the deck
4. ☑ Four paint layouts in flat faction colours, and the user's picks

### Wave B, generator and bake

5. ◐ Headless generator for the hull with its node contract
6. ◐ Bake: atlases, normal maps, layout masks, rib frame

### Wave C, the hull in game

7. ☑ The hull flies as a zeppelin from its own record
8. ◐ 8 engine pools and the engine kill
9. ◐ Five gas bags, the burning envelope and the fall
10. ◐ Light turrets
11. ☑ Cargo raids fly the hull, and C2 and C5 regain the engine goal

### Wave D, liveries

12. ☑ A faction resolves to three colours and a logo
13. ◐ The hull shader tints the layout mask and places the logo

### Wave E, fittings

14. ◐ Seeded crane position, and the boarding follows its `hookpoint`
15. ◐ The deck on one hull in four with the H tail, and the deck boarding issue

### Wave F, client hull

16. ◐ The hull as the client hull on the fallback worlds, with the retune

## Dependency and parallelism notes

A1 blocks A2. A2 to A4 are one live Blender session and end at the user's picks, which block wave
B. B5 blocks B6 and wave C. C7 blocks C8 to C11 and waves D to F. C8, C9 and C10 all edit the
zeppelin runtime (`CSVM/src/Session/World/ZeppelinRuntime.cs`), so they run in sequence. D12 is
pure and can run beside wave C. E14 and F16 both touch `SiteCatalogue.cs` and run in sequence
after C11.

---

# Wave A, Blender blockout

## A1 ☑ Measure `cargozep2`: bounds, engine and hook positions

**Landed.** Read from `extracted/C2/gamez/nodes.json` by summing each node's translation down the tree from `cargozep2` (every rotation in the tree is zero). Game axes: x beam, y up, z length with the bow at -z.

| Part | Figure |
|---|---|
| Envelope | five gas bag sections at z -260, -128, 0, 128, 260; each a left and a right lobe 52 wide and 98.1 tall, 128 long (140.9 at the ends): about 666 long, 104 beam, 98 tall |
| Engines | 14 propellers 9.6 across: inner row at x ±64.7, y -1.0, z -139.4, -11.4, 116.6; outer row at x ±57.1, y 27.3, z -179.9, -51.9, 76.1, 204.1 |
| Cargo bay | 48 x 32 x 24 at (0, -81.0, 80.8) |
| Crane | `zcrane` 92.3 long at (0, -51.9, 46.3); `zcrane_hook` at (85.1, -68.8, 46.3); `hookpoint` at (85.1, -73.0, 46.3) |
| Fins | `tailfins` on `gasbag4`, so the stern is +z |

**Original approach (kept for reference).**

**Goal.** The blockout starts from measured numbers: `cargozep2`'s length, beam and height, its 14
engine node positions, and the crane hook position of a hull that has one.

**Evidence (confidence: traced).** No size for `cargozep2` or `multiplayer1zep` is written down in
the repo. Engine node names are in `extracted/C2/M05/zrdr/zeppelins.zrd.json:89` (`leng11..leng42`,
`reng11..reng42`); their positions live only in the gamez model. The crane nodes are `zcrane_hook`,
`hookpoint` and `cg_manual_hook` (`CSVM/src/Session/Career/Boarding.cs:38-40`).

**Approach.** Read the node transforms and mesh bounds of `cargozep2` (C2) and of C4/M03's crane
hull with the repo's existing model reader. `<TODO: name the reader or CLI that prints a gamez
model's node positions>`. Record the figures in this item's landing commit.

**Model recommendation.** Medium; a lookup and a measurement.

**Verify.** The printed bounds agree with the hull's size against a known plane in a `--freecam`
capture of C2.

## A2 ☑ Live blockout of the hull at true size

**Landed.** The user accepted the blockout's proportions. Axes below are the game's (x beam, y up, z length, bow at -z).

| Part | As blocked out |
|---|---|
| Envelope | one round hull, 32 sides, 666 long (z -333 to 333), half-beam 52, half-height 49; five sections split at z -194, -64, 64, 194; elliptic bow over the first 18 % of the length, full section to 55 %, then a taper to 7 % at the stern |
| Fins | four, cruciform, z 205 to 318, 60 tall at the highest point |
| Keel gallery | 26 wide, 14 tall, z -210 to 150 at y -55, with tapered ends, cargo doors every 40 and a window strip; struts every 37 that end on the envelope |
| Cargo hold | 48 x 22 x 64 at (0, -72, 80.8), under the gallery |
| Control car | 14 x 9 x 44 at (0, -44, -262) |
| Engines | four a side at z -150, -50, 60, 165, on outriggers 14 outside the envelope at y -26; nacelle 18 long, propeller 15 across |
| Turrets | dorsal at z -150 and 150 on the envelope's back, ventral under the gallery at z -205 and 150 |

The user's changes to the first pass: the gallery was shortened and its struts made to reach the envelope, since they hung in the air aft.

**Original approach (kept for reference).**

**Goal.** The user can orbit a true-size blockout in their open Blender: a five-section ribbed
envelope, fins, a keel freight gallery with cargo doors, a control car, 8 outrigger nacelles (four
a side) and the turret mounts.

**Evidence (confidence: lead-only).** Decisions 9, 10, 12 and 15. The shapes are the session's
agreement, not a decode.

**Approach.** Build through the Blender MCP connection (Blender 5.3.1) from Python, in small
parametric steps so the code ports to B5. One collection for the hull, one per fitting. No
textures, no bake.

**Model recommendation.** High; the item is look judgement at every step.

**Verify.** The user's own judgement on renders from the escort ring distance and from under the
hook, per the repo's rule that a look is the user's call.

**⚠ Traps.** The blockout is throwaway. The `.blend` is not a source file and does not enter the
repo.

## A3 ☑ Blockout of the fittings: three cranes and the deck

**Landed.** The user accepted all four fittings.

| Fitting | As blocked out | `hookpoint` |
|---|---|---|
| Side crane | starboard lattice jib from a mast on the gallery at z 46.3, stayed to the envelope | (85.1, -73.0, 46.3), `cargozep2`'s own |
| Hold trapeze | a short trapeze 9 under the cargo hold's floor, below an open bay 18 x 16 with a winch, so a hooked plane is drawn up into the hold (the user's change: the first pass hung a long trapeze aft of the hold) | (0, -96.5, 80.8) |
| Stern boom | a lattice boom from the tail cone to z 376, with a railed gangway along it, a platform at its end and a ladder down to the hook (the gangway and ladder are the user's addition) | (0, -28.2, 375) |
| Deck | 30 x 200 on the envelope's back at y 52, z -90 to 110, with a round-down aft, an island to starboard, four arrestor wires, side nets, a lift and a deck crane | none; `deckpoint` at (0, 52.6, 80) for #616 |

**Original approach (kept for reference).**

**Goal.** The side crane, the ventral trapeze, the stern boom and the dorsal landing deck each sit
on the blockout as a separate collection that can be shown or hidden, with an empty at each hook
point.

**Evidence (confidence: traced for the hook geometry, lead-only for the shapes).** The approach
hangs under the hook about 85 m out from the hull (`docs/career-mode.md:786`), inside a 60 degree
cone astern at 50 to 220 mph (`Boarding.cs:9-65`), with `HookToApproach` (0, 2.7, 0) at `:40`.

**Approach.** Place each fitting's hook empty so a plane on the astern approach clears the
envelope, the fins and the nacelles. The deck carries arrestor wires and a deck crane as detail.

**Model recommendation.** High.

**Verify.** A plane-sized box flown along each approach in the blockout clears the hull. The user
picks or rejects each fitting.

**⚠ Traps.** The 85 m offset belongs to the side crane. The trapeze and the boom need their own
approach geometry, which E14 implements; record the offsets chosen here.

## A4 ☑ Four paint layouts in flat faction colours, and the user's picks

**Landed.** The user accepted all four layouts as drawn, shown on the Republic of Texas, Hughes Aviation, Sacred Trust and Black Hat.

| Layout | Colour 1 | Colour 2 | Colour 3 |
|---|---|---|---|
| Nation, flag bands | the hull | two ring bands, z -100 to -34 and 34 to 100 | the ring between them, the bow cap forward of z -290, the fins |
| Corporation, stripe and panel | the hull | a waist stripe within 10 degrees of the equator from z -300 to 260, the belly below -55 degrees, the fins | a panel on each upper flank, z -75 to 75 between 12 and 58 degrees, which carries the logo |
| Security and militia, bow and fins | the bow forward of z -238, the tail aft of z 296, the fins | a ring behind the bow and one ahead of the tail | a thin ring behind the bow ring; the rest of the hull is bare canvas |
| Pirate, dazzle | sawtooth bands about 75 long that cycle through the three colours, with one block in five swapped | as colour 1 | as colour 1, and the fins |

The logo is a disc of radius 17 laid on the envelope's curve on each flank amidships at 30 degrees above the equator, and a disc of radius 10 on each face of the upper fin. The user's correction: the first pass floated the discs off the hull and above the fin.

**Original approach (kept for reference).**

**Goal.** The blockout shows each of the four layouts (decision 5) in at least two factions'
colours with the logo quads placed, and the user has said which shapes, fittings and layouts go
forward.

**Evidence (confidence: traced).** Every faction resolves to three colours and a logo: 12 through
`CSVM/data/hangar_patterns.json` (`colours`, `shades`, `decals`), 7 through `paint` in
`CSVM/data/career_factions.json`.

**Approach.** Flat materials per mask channel, coloured from the two data files. Ask the look
questions with a montage after the renders.

**Model recommendation.** High.

**Verify.** The user's picks, recorded in the landing commit.

**⚠ Traps.** A hangar pattern entry stores colour and shade indices into the swatch table
(`CSVM/data/hangar_swatches.json`), not RGB; resolve them as `HangarPaintTables` does.

# Wave B, generator and bake

## B5 ◐ Headless generator for the hull with its node contract

**Built, the user's look at the render cells is open.** `CSVM/data/generated_models/cargo_hull.py`
writes `models/cargo_hull.glb.bin`; its docstring and the cargo hull section of `docs/tooling.md`
are the node contract. `CargoHullModelTests` pins the named parts. What differs from the blockout:

- The envelope is round and smooth-shaded, with a doped tape over every other ring. Each of the
  five sections carries a closed, domed gas bag end on both sides, so a burnt neighbour shows a
  sealed bag.
- Two tails: `fins` (four rounded fins in a cross, symmetric section) and `fins_h` (an H tail,
  which leaves the approach to a deck clear). A decked hull wears `fins_h`. Each tail has its own
  logo squares and collision hulls, and the stand-ins `mid` and `far` carry no tail, so the game
  shows the chosen tail at every distance.
- Each crane ends in a folding arm after the Pandora's (`pzhookup_crane` in C2: two box segments
  through an elbow, a scissor brace) with a closed triangular hoop at its `hookpoint`.
- Window frames on the gallery and the control car are flat faces under the glass, and the control
  car has two rows of windows in its nose.
- The file has `mid` and `far` stand-ins as its own nodes; C7 decides the distances they show at.

**Verify.** The generator's render cells, reviewed by the user, and `CargoHullModelTests`.

**Original approach (kept for reference).** Port A2 to A4's Python into `cargo_hull.py`, replacing
each blockout box with built structure, and name nodes for the 8 engines, five envelope sections,
the rib frame, turrets, each fitting and its `hookpoint`, and the logo quads.

## B6 ◐ Bake: atlases, normal maps, layout masks, rib frame

**Built, the user's look at the render cells is open.** `model_bake.py` is used as it stands: one
`bake` call per atlas (`cargo_hull` at 4K, `cargo_hull_fit` at 2K, each with its normal map), with
the rib frame and the stand-ins at a reduced share of the hull atlas. The four layout masks are
written by `bake_masks` in `cargo_hull.py` from a baked position pass on the hull atlas's UV.
`check_materials.py` passes over the models folder.

The hull atlas gives the envelope about 6 texels a metre, which is soft at the hook distance. The
close-up canvas weave is a tiling detail in the hull shader (D13); the atlas carries weathering,
occlusion and the paint's layout.

**Verify.** `analysis/plains-models/check_materials.py` passes, and the user judges renders at the
hook distance.

# Wave C, the hull in the game

## C7 ☑ The hull flies as a zeppelin from its own record

**Landed.** `CargoHull.Record` makes the hull's record from the borrowed hull's (route, pose, motion, team),
naming the model's own nodes: gas bags `envelope0` to `envelope4` (120 hit points, three must survive) and the
eight engines with 70 hit points each through the new `ZeppelinDef.EngineHp`. `CargoHull.Build` copies the model
into the world before `BuildZeppelins`, through `GeneratedModels.Builder.AddNamed`, which keeps every file node
under its own name with its collision hull beneath it. A generated world's cargo raid flies it; chapter worlds
follow in C11. Engine pools came with this item, because a hull with no pooled engine strikes its colours on
its first step.

**Verified.** Suites `career-cargo-raid` (a fourth flight, which photographs the hull) and
`career-raid-engines` (8 of 8 engines pooled, engine goal briefed).

Past 4 km the hull draws its `mid` stand-in and past 9 km its `far` one (`CargoHull.Ranged`); the stand-ins show
no damage and no livery edge finer than the atlas.

## C8 ◐ 8 engine pools and the engine kill

**Landed, the look is the user's to judge.** Each engine is a group (`leng1`) holding its nacelle (`body`),
propeller, wreck and hub mark. `CargoHull.Build` registers its pool on a code-built definition
(`GeneratedModels.PartDefinition`): the original's stage smoke and fire as it weakens, and at its death the
nacelle and propeller hidden, the wreck shown, our own small blast, fire and smoke. Each effect sits at the
middle of the nacelle's body, on a meshless node of its own, and the gun assist aims there. A running engine
hides its blades and draws a blur disc on the hub, from a shader, since the hull's atlases carry no alpha. The
hull strikes its colours by the existing rule.

**Verified.** Suite `career-cargo-raid`: an engine shot dead shows its wreck in place of its nacelle and
propeller, photographed beside its running neighbours. `career-raid-engines` pools 8 of 8.

Open: whether the death's smoke trails behind the moving hull has not been watched, and the blur disc's
strength is a tune.

## C9 ◐ 5 gas bags, the burning envelope and the fall

**Landed, the look is the user's to judge.** Each `envelope<i>` is a group holding its canvas (`body`) and its
`frame<i>`. Its pool's death shows the frame and fades the canvas out over 5 s under the original's large
fireballs at three points of the section. The record sets `ZeppelinDef.Sinks`: a killed hull noses down to 12
degrees, slows and sinks at up to 22 m/s until its keel meets the ground, water or a building, and lies there.
`CareerDirector` gives the runtime its ground probe (`ZeppelinRuntime.GroundUnder`, `KeelClearance.Under`); the keel
is probed at the bow, the middle and the stern. The first point down grounds it; it then skids to a stop and
pivots until both ends lie on the slope, or its middle on a rise between them.

**Verified.** Suite `career-cargo-raid`: one bag dead leaves its frame showing and the hull alive, the death
routes its fireballs, and three bags down kill the hull, which loses height, comes to rest and stays shown. Pictures of the burnt section
and the sinking hull are taken; the suite's still camera draws no effects, so the fire is unwatched.

The wreck also heels onto a slope across its beam, probed either side of its keel.

The canvas burns from a front: its material is a copy of the fade shader whose opacity cuts the canvas away
from the back of the hull down to its belly behind a glowing ragged edge (`CargoHull.Burning`), and the weave
overlay is cut with it. A dead bag takes its section's engines and dorsal turrets with it half a second later
(`ZeppelinRuntime.DoomSection`); the turrets under the gallery are spared. A sinking hull sheds the model's
`debris*` pieces one a second, each thrown outboard to tumble down and lie on the ground (`StepDebris`).

Open: the burn front and the falling debris are unwatched at the controls.

## C10 ◐ Light turrets

**Landed, the look is the user's to judge.** `CargoHull.Build` rigs each of the four turrets as a gun site of the
shape the chapter's AA gunner binds (`aagun` > `healthy` > `turret` > `gun` > `firepoint`), at the model's
`turret<i>_at`, `gun<i>_at` and `firepoint<i>` marks. A ventral turret's site hangs upside down, so its gunner
elevates downward. Each site has a pool of 60 hit points whose death hides `healthy`, which silences the gunner.
The zeppelin runtime puts the hull's team on them and the raid wakes them, as it does an original hull's guns.

**Verified.** Suite `career-cargo-raid`: four turrets under the hull, awake, alive and on the enemy team; one
shot dead reads dead and the other three live. A dorsal turret is photographed on its seat.

A dead turret leaves its burnt cupola (`turret<i>_wreck`) on the seat.

Open: nobody has watched them track and fire, and the ventral pair's upside-down aim is unwatched. The career has
no rule that counts a hull's turret as a secondary, and none is added.

## C11 ☑ Cargo raids fly the hull, and C2 and C5 regain the engine goal

**Landed.** `CareerDirector` flies `CargoHull` on every cargo raid outside C3, on the borrowed record's route.
`CareerBriefing.EngineFreeHulls`, `EngineGoal` and the engine-free briefing line are gone: every raid briefs the
engine kill. The hull carries a `hookpoint` on its side crane (`crane_side` > `hook_side` > `hookpoint`, at
the model's `hookpoint_side` mark), so the boarding docks there and plays the docking film. The film's crane
poses are skipped on our hull, whose crane is a fixed arm. `docs/career-mode.md`'s cargo raid row names the hull.

**Verified.** `career-raid-engines`: 8 of 8 engines pooled on C1, C1B, C1C, C2, C2B, C4, C5 and the generated
stage, 14 of 14 on C3's cargozep1. `career-cargo-raid`: C2's raid flies the hull, marked "Disable Engines",
its escort and half its engines down strike it, the captain rides its crane on the film and the boarding wins.
`CareerCargoRaidTests` pass.

The trap of `Site.Pose` hiding C2/M05's story pods no longer bites: the pods hang under `cargozep2`, which the
raid does not show. The seeded crane choice stays with E14.

# Wave D, liveries

## D12 ☑ A faction resolves to three colours and a logo

**Landed.** `CargoHull.Livery(faction, tables)` gives three colours (body, dark trim, light trim) and a logo
decal index. A faction with a `paint` entry uses its colours and decals. A skin-only faction's `livery` names its
hangar pattern through a twelve-row table in `CargoHull` (`Black Hat` to `blackhat`), resolved through
`HangarPaintTables`. The logo is the tail decal where there is one, else the nose decal, since a pattern's nose
decal is the shared roundel.

**Verified.** `CargoHullModelTests.EveryFactionHasAHullLivery`: all 19 factions resolve to three colours and a
decal index inside the hangar's 50.

## D13 ◐ The hull is tinted through its layout mask, the logo is open

**Landed, the look is the user's to judge.** A raid's hull wears its contract's target faction's colours. As the
hull's textures load, `CargoHull.Painted` multiplies the neutral atlas by the three colours through the three
channels of its kind's layout mask (pirate, corporation, security, and nation for a militia or a nation). One
painted kit is kept per session. A contract that names no faction flies unpainted.

**Verified.** Suite `career-cargo-raid` builds one hull per layout (Black Hat, Blake Aviation, Sacred Trust,
Pacifica) and photographs each; the montage was put to the user.

The logo is the faction's decal from the session's texture archive (`FindByDecalIndex`), drawn up to 256 pixels and
added to the hull's own textures, so the hull's shader draws it fogged with the rest. It is on both flanks and both
faces of the tail the hull wears. A woven canvas is drawn over the envelope and the tails within 140 m of the
camera, as a multiplying overlay. The tint runs on the CPU as the textures load, a row to a thread.

The fittings' painted plate (the nacelle cowls, the turret cupolas, the crane's and the deck island's plating)
takes the owner's third colour through `cargo_hull_fit_mask`, which `bake_plate_mask` writes.

The colour edges wander a metre by design (`bake_masks`' ragged edge).

# Wave E, fittings

## E14 ◐ Seeded crane position, and the boarding follows its `hookpoint`

**Landed, the look is the user's to judge.** `CargoHull.Fittings(seed)` hashes the contract seed on its own, so
no other roll moves, and picks one of the three cranes. `Build` shows that crane alone and hangs the `hookpoint`
on it, from the model's `hookpoint_<crane>` mark, so the boarding's dock, marker and approach follow it.

**Verified.** `CargoHullModelTests.ASeedPicksItsCraneAndDeck`: a seed gives the same fittings twice and every crane
flies. Suite `career-cargo-raid` builds a hull per crane and checks that crane alone is shown and carries the
`hookpoint`; C2's raid (seed 47, the stern crane) is boarded on the docking film.

On our hull the docking is a short shot of our own: the plane flies the first 4 s of the film's ride under a
camera astern and outboard of the hook, then it is cut and handed back where it hooked on (`Site.DockingRun`).

Open: the approach offset (`Boarding.HookToApproach`) is the side crane's. On the trapeze and the stern crane the
approach and the shot are unwatched.

## E15 ◐ The deck on one hull in four, with the H tail

**Landed, the look is the user's to judge.** The same hash decks one hull in four. A decked hull shows `deck`,
`mid_deck` and the H tail `fins_h` in place of `fins`, wears its fin logos on the H tail's end plates, and its
deck and island are solid (`col_deck`, `col_deck_island`). Landing on the deck as a boarding is #616.

A hull without the deck wears one of six cross tails the same hash rolls (`fins`, `fins_flat`, `fins_steep`,
`fins_long`, `fins_swept`, `fins_arc`; `TAILS` in `cargo_hull.py`). Their fins stop under the envelope's greatest
radius and each carries a rudder's hinge line.

**Verified.** The unit test above (about a quarter of 400 seeds decked) and the suite's decked hull, photographed.

# Wave F, client hull

## F16 ◐ The hull as the client hull on the fallback worlds

**Landed.** An escort's or a client defence's client that would fly `multiplayer1zep` flies `CargoHull` on that
record's route, in its employer's colours (`Contract.EmployerFaction`).

**Verified.** The complete battery, whose escort and client defence suites fly it.

Open: no retune. The hull has four light turrets where `multiplayer1zep` had a broadside, so whether these jobs
stay winnable is the user's to judge at the controls.
