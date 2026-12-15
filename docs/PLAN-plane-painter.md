# Plane painter: an in-game editor for new paint jobs

**ACTIVE PLAN** (written 2026-12-15). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers an editor inside CSVM that makes new named paint jobs for the eleven stock planes,
then for HD models and plane mods, and carries them through the hangar, the career's factions and
multiplayer. [`plane-painter.md`](plane-painter.md) is the design in short form. The idea and
the prototype it starts from are by **p3r3gr1ne**: a browser page
(`Z:\CSVM\tmp\Devastator-Lackierwerkstatt`, untracked) that edits the flat textures of one Devastator
model.

Out of scope: editing geometry or UVs, normal and roughness maps, new decal slots or decal positions,
gamepad and headset control of the editor, and an online gallery. #489 (liveries for the map nations)
is work this editor makes possible, not an item here.

No item is drawn from a `backlog` issue.

## Milestone goal

- A player opens the painter from the hangar's paint screen, paints a plane in 2D and 3D, saves the
  result under a name, and flies it.
- A paint job is one shareable file that holds no original game art.
- A faction wears a paint job, shipped with CSVM or added by a player's mod.
- Other players in a multiplayer game see the paint job when the host allows it.

**The painter changes how a plane looks and nothing else.** Geometry, hit shapes, gameplay and the
original's fourteen patterns stay untouched, and a game with no paint job installed renders exactly as
before.

## Decisions (2026-12-15)

Rows 1 to 17 are the user's answers. Rows 18 to 24 are defaults the user accepted with the summary.

| # | Question | Decision |
|---|---|---|
| 1 | Where does the painter live? | **Inside CSVM**, since it already loads every plane and repaints it live |
| 2 | What does it produce? | **New named paint jobs** beside the originals |
| 3 | Where does the player paint? | **Flat texture and 3D plane, side by side** |
| 4 | Layers | **Three planes (colour zones, free paint, surface)**, with placed items movable until flattened |
| 5 | Planes | **Stock planes and HD models with the original layout first**, other HD models and plane mods after |
| 6 | Resolution | **1x, 2x or 4x per job**, 4x by default |
| 7 | Multiplayer | **Sent under a host rule**, cached by content hash; Hide Others' Decals hides it |
| 8 | Polygon tool reach | **Every visible surface inside the outline**, projected from the view, across textures |
| 9 | Factions | **Shipped data in a source checkout, a mod in a player's install** |
| 10 | File content | **Only the painter's own work**; the game rebuilds the rest from the player's `crimson.rof` |
| 11 | Entry point | **A button on the hangar paint screen**, plus `--paint-editor` |
| 12 | Mirrored sides | **Marked now, separate left and right textures later** |
| 13 | Coverage | **One job covers any number of planes** |
| 14 | Tools | Brush, eraser, fill, line, rectangle, ellipse, polygon, image, text, colour picker, undo/redo, **surface brushes, live external editing** |
| 15 | Symmetry brush | **Not in this plan** |
| 16 | Look | **Plain tool window**, mouse and keyboard |
| 17 | `scripts/livery-editor.html` | **Stays**, and learns the new jobs |
| 18 | Folder | `Mods/Paint`, a folder or one zip per job |
| 19 | Starting point for a plane | Any pattern that plane has, or a blank one-colour skin |
| 20 | Storage of edits | Differences from the original, so untouched original pixels never enter the file |
| 21 | Decals | The three slots stay separate; a job only suggests defaults |
| 22 | Default colours | Any RGB; the hangar takes its nearest swatch, factions use the exact colour |
| 23 | Missing or forbidden job | Fortune in the same three colours |
| 24 | Safety | The editor autosaves a recovery copy |

## ⚠ Read this before implementing anything

| # | The wrong claim | How it died |
|---|---|---|
| 1 | HD models and mods with their own layout cannot take free paint | `AirframeLivery.Mask` loads a full `.BM`, overlay included, for any material name a pack ships under `paint/<PATTERN>/`. Only the `.mask.png` route lacks free paint. |
| 2 | A pack can already add a new pattern | A pattern `crimson.rof` lacks is never offered ([model-packs.md](formats/model-packs.md), "Liveries"). |

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code** | A3, A4, F16 (what has to change) | Confirm the trace, then implement. |
| **Leads only** | A1, A2, B5 to E15, G17 to H19 | The decisions are settled, the mechanisms are proposals. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

- A `.BM` holds, per texel, a 3-byte shading map, three colour-zone amounts and a 4-byte overlay (free
  paint), rows bottom-up, after a `u16` height and `u16` width ([rof.md](formats/rof.md), "Bitmap
  textures"). These are exactly the editor's three layers.
- The compositing formula is integer arithmetic, bit for bit in `PlanePainter` (`Div255`, `Tint`,
  `Over`; [paint.md](formats/paint.md), "Implementing this in the remake").
- `FORTUNE` covers all eleven planes with 62 skins. Every other pattern covers one to three planes.
- The prototype's Devastator uses skins of 1024x256 (wing), 512x256 (engine), 512x128 (fuselage),
  256x256 (wing flap) and 64x64 (wing edge). At 4x the wing alone is 4096x1024.
- The pattern is a number from 0 to 13 all the way through: `CustomPlaneDef.MaxPaintPattern` clamps it
  (`src/Flight/Hangar/CustomPlaneDef.cs:55`, `:244`, `:310`), the saved plane writes it
  (`CustomPlaneStore.cs:121`, `:243`), and it crosses the network as one byte
  (`src/Net/NetPlaneMessages.cs:523`, `:553`).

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

### Wave A, groundwork in the game

1. ☐ Survey shared texture areas and HD layouts, and measure 4x paint and 3D projection
2. ☐ The paint job file: format, reader, writer, and rebuilding the finished skin
3. ☑ The painter keeps transparency at 2x and 4x
4. ☐ Named paint jobs beside the fourteen patterns: hangar, saves, career refit, viewer

### Wave B, the editor

5. ☐ The editor window: entry points, job list, saving and recovery
6. ☐ Flat view: the three layers, brush, eraser, fill, colour picker, undo
7. ☐ 3D view: live preview, picking, and painting on the plane
8. ☐ Marks on mirrored texture areas

### Wave C, placed items and the polygon tool

9. ☐ Images, text, lines, rectangles and ellipses as movable items
10. ☐ The polygon tool on the 3D plane
11. ☐ Rivet, panel-line, wear and smoothing brushes

### Wave D, files in and out

12. ☐ Export as `.BM` files and PNGs
13. ☐ Live editing in other paint programs

### Wave E, factions

14. ☐ A shipped paint job on a faction, and the faction page's pattern list
15. ☐ A player's faction repaint as a mod

### Wave F, multiplayer

16. ☐ Send, cache and gate paint jobs

### Wave G, more planes and separate sides

17. ☐ HD models and plane mods with their own texture layout
18. ☐ Separate left and right textures

### Wave H, close

19. ☐ Guide, at-the-controls checks, close

## Dependency and parallelism notes

A1 comes first, since its measurements can change A2's storage, B7's method and F16's size limits. A2
blocks A4 and everything after it. A3 is independent of A2 and can run beside it.

B5 → B6 → B7 is a chain. B8, C9 and C11 need B6. C10 needs B7's projection, and placing an image on
the 3D plane needs both B7 and C9. D12 and D13 need B6. E14 needs A4, E15 needs E14, F16 needs A4.
Waves D, E and F can run in parallel with each other. G17 needs B7 and A4; G18 comes last, since it
touches the plane build, the file and the network.

File contention: B6, B7, C9, C10 and C11 all edit the editor window, so never run two of them in
parallel worktrees. A3 and G18 both edit `PlanePainter.cs`.

The Verify lines and model recommendations are proposals made with the plan. The session that set the
decisions did not settle them.

---

# Wave A, groundwork in the game

## A1 ☐ Survey shared texture areas and HD layouts, and measure 4x paint and 3D projection

**Goal.** The numbers the later items rest on: which parts of each stock plane share texture between
left and right, which installed HD models keep the original layout, what a 4x skin costs to rebuild and
to send, and whether painting through the view across textures works on these models.

**Evidence (confidence: lead-only).** The sharing is known only from the prototype's notes on one
modified Devastator. `PlanePainter.SkinImage` composites on the CPU, one texel at a time, and
`PlaneBuilder.Repaint` (`src/Mech3/PlaneBuilder.cs:400`) repaints the whole plane. Both are built for a
change of livery, not for a brush stroke. Sixteen times the texels per skin makes that worse.

**Approach.** A throwaway probe over the stock planes: overlap the UV triangles of each skin and list
the overlapping parts per plane. Time one skin's rebuild at 1x, 2x and 4x, whole and for a small dirty
rectangle. Deflate a plausible 4x job and note its size. Prototype the projection: for each texel of a
front-facing triangle, take its 3D point, project it into the view, and test it against the outline and
against the triangles in front of it. Record the results in this item.

**Model recommendation.** High: the results choose B7's and F16's method.

**Verify.** The overlap list names the same parts on the Devastator that a checker texture shows
mirrored in the viewer. Timings name the machine and the texture size. The projected outline crosses a
fuselage and wing seam in one capture with no gap and no paint on hidden surfaces.

**⚠ Traps.** `VegetationGround.cs:145` warns to read UVs by corner position, never by vertex id, because
one vertex can carry two UVs. The same data feeds this survey.

## A2 ☐ The paint job file: format, reader, writer, and rebuilding the finished skin

**Goal.** A paint job saves to one folder or zip and loads back unchanged, and the game rebuilds each
finished skin from it and the player's own `crimson.rof`.

**Evidence (confidence: lead-only).** The content rule is decided (Decisions 10, 18 to 22). The layout
below is a proposal. `AirframeLivery` already reads a paint folder or zip by relative path and is the
pattern to follow.

**Approach.** `Mods/Paint/<id>/` holds `job.json` (format version, id, name, default colours, suggested
decals, scale, and per plane the base pattern and the texture layout it was painted for), one PNG per
edited layer and skin, and the placed items with their images. An edited layer stores the painted texels
and a mark of which texels were touched. Untouched texels come from the base pattern's `.BM`, scaled up.
A blank start has no base zones and takes only the shading. Keep the reader engine-free where
`PaintBitmap` is. Document the format on a new page under `docs/formats/`. A bad file is skipped with a
logged reason, since paint must never stop a plane from building.

**Model recommendation.** High: every later item and every shared file depends on this format.

**Verify.** Unit tests over synthetic skins: save and load give equal data; an unedited job at 1x
rebuilds each base skin byte for byte; an unedited job's folder contains no layer image; an unknown
version, an oversized image and a zip path that leaves the folder are refused.

**⚠ Traps.** The upscaling is part of the format: if its filter changes, every saved 2x and 4x job
changes its look. Write the filter in CSVM's own code and cover it with a fixed test. Shared files are
untrusted input, so cap the sizes before decoding. Store rows top-down in PNG and flip at the `.BM`
boundary only.

## A3 ☑ The painter keeps transparency at 2x and 4x

**Landed.** A skin painted at a whole multiple of the original's size, the same on both axes, keeps the
original's alpha, each original texel filling its block unfiltered. Any other size stays opaque.

No skin the original's patterns paint has transparency, in any of the eight chapters, so for the stock
`.BM` skins this is a safety rule. It takes effect when a pack, a plane mod or a paint job paints a
texture that has some: `dev_cock` and `war_canopy` are such textures, as are the `*_shadow` and
`*_damage` ones. All of them are uploaded with four-bit alpha. The three shipped skins that do not match
their texture's size are smaller than it and opaque, so the rule cannot reach them ([rof.md](formats/rof.md),
"Known limits"). A plane mod's own texture that the chapter archive does not hold paints opaque, as before.

**Verified.** <pending orchestrator run>

**Original approach (kept for reference).**

**Goal.** A skin larger than the original keeps the original's cut-out and blended areas.

**Evidence (confidence: traced).** `PlanePainter.CopyAlphaFrom` (`src/Mech3/PlanePainter.cs`) returns
without copying when the painted size differs from the original skin's, so a 4x skin comes out opaque.

**Approach.** Scale the original's alpha to the painted size when the painted size is a whole multiple
of it. Keep the existing path for equal sizes and the opaque result for any other mismatch, which the
original's own mismatched skins rely on (`rof.md`). Find the skins that have any transparency first.

**Model recommendation.** Medium: one function with a clear contract.

**Verify.** A suite paints a synthetic skin with a cut-out at 1x, 2x and 4x and reads the alpha back.
Existing paint goldens stay unchanged.

**⚠ Traps.** ⚠ `CopyAlphaFrom` must read the archive's own pixels, never `original.GetImage()`; its
comment says why. `TruncateAlphaToNibble` runs after the mipmaps and has to keep doing so.

## A4 ☐ Named paint jobs beside the fourteen patterns: hangar, saves, career refit, viewer

**Goal.** An installed job is listed for the planes it covers, previews, saves with the plane, and flies,
in the hangar, the career's refit page, Instant Action and the viewer's livery lab.

**Evidence (confidence: traced).** The pattern is an index from 0 to 13 (see the survey section).
`HangarFeature.WearablePatterns` (`src/UI/Menu/HangarFeature.cs:269`) and
`HangarPaintTables.Available` (`src/Flight/Hangar/HangarPaintTables.cs:177`) decide what is offered.
`OriginalHangarScreen.cs:1426` and `CareerRefitPage.cs:535`, `:958` list it. The seat builders turn the
index into a name through `CustomPlaneBuild.PatternName` (`CampaignDirector.cs:696`,
`GangFlight.cs:368`, `Opposition.cs:706`, `HumanFlightAdapter.cs:209`). `PatternLibrary.PatternsFor`
(`src/Mech3/PatternLibrary.cs:159`) feeds the labs. The hangar preview loads the original's flat
`PX_ICON_<airframe>_<pattern>_` art (`OriginalHangarScreen.cs:1873`), which no new job has.

**Approach.** Keep the index as the original's own value and add an optional job id beside it on the
saved plane. The index then holds 4 (Fortune), so a build without the job, or an older CSVM, shows the
decided fallback with no extra code. `PatternLibrary` takes jobs as further entries. The pickers list
them after the originals. For a job, draw the plane's preview from the 3D model through
`HangarPreviewStage` instead of the flat art.

**Model recommendation.** High: it touches saves, four seat builders and two hangar pages.

**Verify.** Suites over a synthetic job: it is offered only on planes it covers; a saved plane keeps it
across a reload; with the job removed the plane flies Fortune in its three colours and the save still
names the job; changing the airframe to one the job lacks drops it. Run the hangar, career and livery
suites, and one capture of each picker.

**⚠ Traps.** `CareerFeature.cs:612` packs a refit's paint into a list of integers that
co-op also carries, so the job id needs its own way through. Tests use synthetic folders only, never the
player's `Mods`. New screen text goes into `data/text` in English, German and Japanese.

---

# Wave B, the editor

## B5 ☐ The editor window: entry points, job list, saving and recovery

**Goal.** The hangar's paint screen opens the painter on the plane being built, with its pattern and
colours. Leaving returns there with the job picked. `--paint-editor[=<id>]` opens it without a hangar.

**Evidence (confidence: lead-only).** The scenario editor is the nearest precedent: a `Control` the
launcher stands in the menu's place (`src/UI/Menu/Original/ScenarioEditorScreen.cs`), with a list, New,
Open, Import, Export and Remove over a `Mods` folder.

**Approach.** Build the window with the layout in Decisions 16. The list offers the player's jobs, and in
a source checkout the shipped ones. New asks for name, size and starting pattern or blank. Add plane
lists the planes not yet covered. Save writes the job; an autosave writes a recovery copy to user data,
offered when the editor next opens and removed after a save. Closing with unsaved work asks. Follow the
`stop-describing-ui` skill for every label.

**Model recommendation.** High: it sets the structure every later editor item builds in.

**Verify.** A menu suite opens it from the paint screen, creates a job, saves, leaves, and finds the job
picked. A recovery copy survives a killed run. A capture at 16:9, 16:10 and 4:3 goes to the user.

**⚠ Traps.** The layout is the user's call, so show captures before polishing. Never write the player's
real folders from a test.

## B6 ☐ Flat view: the three layers, brush, eraser, fill, colour picker, undo

**Goal.** The player zooms and pans a skin with its UV outline and paints colour zones, free paint and
surface on it, with undo and redo.

**Evidence (confidence: lead-only).** The prototype works this way: its brush, strength, eraser, layer
views and compositing are readable in its page. Its eraser restores the original on zones and surface
and lowers opacity on free paint.

**Approach.** One document class holds the layers, the touched marks and the undo history, with no
Godot UI in it, so unit tests cover it. A stroke changes a rectangle of one layer, and undo stores that
rectangle's old texels. Painting zone 1 lowers the other zones under it, so an area changes colour
cleanly. Views: finished, zones, free paint, surface. The finished view uses `PlanePainter`'s own
compositing, never a copy of the formula.

**Model recommendation.** High.

**Verify.** Unit tests on the document: stroke, undo, redo and eraser each give the expected texels, and
a full undo gives the saved data back. Painting at 4x on a 4096x1024 skin stays smooth.
<TODO: the frame-time limit, from A1's timings>

**⚠ Traps.** Cap the undo history by memory, not by count: one full 4x fill is far larger than a dab.

## B7 ☐ 3D view: live preview, picking, and painting on the plane

**Goal.** The 3D plane shows every stroke as it happens, clicking it opens the texture under the cursor,
and the brush, fill, eraser and colour picker work on it.

**Evidence (confidence: lead-only, pending A1).** The livery lab already repaints a parked plane through
`PlaneBuilder.Repaint`. `VegetationGround.RayHit` (`src/Mech3/VegetationGround.cs:223`) is an existing
ray test over plain triangles. Nothing updates part of a texture today.

**Approach.** Build the plane as `HangarPreviewStage` does. Collect its triangles with texture and UVs.
Build one projection routine from A1 that answers which texels of which skins lie under a screen shape
and are visible. The brush, the line, the polygon tool and placed images all use it. Recomposite only
the changed rectangle and upload that. Dabs on the 3D plane keep one size on the surface.

**Model recommendation.** Max: it is the hardest and most shared piece of the editor.

**Verify.** A suite paints across a known seam on a synthetic two-texture model and checks both skins.
Captures on the Bloodhawk, Fury and Balmoral show one stroke from fuselage to wing with no gap. The
finished view in the editor equals the flown plane's skin byte for byte.

**⚠ Traps.** Control surfaces and propellers move; preview them at rest. HD replacement meshes keep
the skin but have other triangles, so collect triangles from what is drawn, not from the gamez model.
Paint a small margin beyond each UV edge, or the mipmaps show the old colour along seams.

## B8 ☐ Marks on mirrored texture areas

**Goal.** Both views show which areas appear twice on the plane.

**Evidence (confidence: lead-only, pending A1).** The shared areas come from A1's overlap survey.

**Approach.** Turn A1's overlap test into a small routine run when a skin opens, so it also covers HD
models. Tint or hatch the shared areas, switchable. Text and images placed there show a warning icon.

**Model recommendation.** Medium.

**Verify.** The marks on the Devastator match A1's list, and a stroke in a marked area shows on both
sides in one capture.

**⚠ Traps.** Two triangles that share an edge do not overlap. Test with a tolerance.

---

# Wave C, placed items and the polygon tool

## C9 ☐ Images, text, lines, rectangles and ellipses as movable items

**Goal.** Each is placed, moved, turned, resized, reordered and deleted until the player flattens it.

**Evidence (confidence: lead-only).** Decided in Decisions 4 and 14. `DecalFolder`
(`src/UI/Hangar/DecalFolder.cs`) already decodes a player's PNG and JPG files.

**Approach.** An item belongs to one layer and is drawn above that layer's brushed texels. On the flat
view it holds a texture position. On the 3D plane, images, text and lines project from the view through
B7's routine, and the item keeps that projection so it can be adjusted later. The job stores the items
and their images. On the zones layer an item paints the chosen zone; an image gives its alpha there.

**Model recommendation.** High.

**Verify.** Unit tests: flattening an item leaves the finished skin unchanged; save and load keep each
item. A logo placed across the fuselage and wing looks right in one capture.

**⚠ Traps.** Text is stored as text plus font. The fonts must be ones CSVM ships, or a job changes its
look on another machine; the saved job therefore also keeps the drawn result. Check each font's licence.

## C10 ☐ The polygon tool on the 3D plane

**Goal.** The player clicks points on the plane, drags them until the outline fits, then fills the area,
brushes inside it, or places an image in it.

**Evidence (confidence: lead-only, pending A1).** The user asked for this tool. The outline covers every
surface visible inside it (Decisions 8).

**Approach.** Each point sticks to the plane where it was clicked, so turning the view keeps it in
place. The area is worked out from the view at the moment the player applies it. Reuse B7's routine with
the outline as the screen shape, with smooth edges. Keep the area as a selection that other tools
respect until it is cleared. Enter closes the outline, Backspace removes the last point, Escape clears.

**Model recommendation.** High.

**Verify.** On a synthetic model the fill reaches exactly the visible texels inside the outline and none
behind. In a capture, one stripe runs from a fuselage onto a wing.

**⚠ Traps.** When the player turns the view after placing points, the straight edges between them cover
other surfaces than before. Show the covered area live, so the result is never a surprise.

## C11 ☐ Rivet, panel-line, wear and smoothing brushes

**Goal.** The surface layer takes rivets stamped along a line or singly, dark panel lines, bright worn
edges, and smoothing that removes existing detail.

**Evidence (confidence: lead-only).** The prototype has all four as brightness changes on the shading
map, which is how the original carries them.

**Approach.** Four brush modes over B6's surface layer. Rivet spacing and size scale with the job's
resolution.

**Model recommendation.** Medium.

**Verify.** Unit tests for each mode's effect on a flat grey patch, and one capture the user judges.

**⚠ Traps.** These are brightness only. The skin has no depth and no normal map, so do not offer
controls that suggest it.

---

# Wave D, files in and out

## D12 ☐ Export as `.BM` files and PNGs

**Goal.** A job exports for one plane or all of them, as finished `.BM` files in the model pack layout,
or as PNGs of the finished skins and single layers.

**Evidence (confidence: lead-only).** `PaintBitmap.Load` reads `.BM`; nothing writes one. The prototype's
`encode` function is a working writer to compare with.

**Approach.** Write `.BM` as [rof.md](formats/rof.md) describes: height first, rows bottom-up. The pack
export uses `planes/<model node>/paint/<PATTERN>/<skin>.BM`, so it works in a CSVM without this feature,
in place of the pattern the player names. The export dialog carries one line saying the files contain
original game art.

**Model recommendation.** Medium.

**Verify.** Reading a written `.BM` gives the same planes back, and an exported pack paints the plane as
the job does.

**⚠ Traps.** The Devastator's fuselage skin is `dev_fusalage` on the model and `DEV_FUSALAGE1.BM` in the
pattern. Use `PlanePainter.SkinNameFor`. Never write an export into the repository.

## D13 ☐ Live editing in other paint programs

**Goal.** "Edit outside" writes a skin's layers as PNGs, and each save in Krita, GIMP or Photoshop shows
on the plane within a second.

**Evidence (confidence: lead-only).** Decided in Decisions 14.

**Approach.** Write the layers to a folder in user data and open it. Poll the files' times, as a watcher
misses saves that replace the file. A reloaded layer is one undo step, and only texels that differ from
what was written count as touched. Refuse a wrong size with a message.

**Model recommendation.** Medium.

**Verify.** A suite rewrites an exported PNG and finds the change in the document and one undo step.
The user tries it once with their own program.

**⚠ Traps.** A file can be read half-written: keep the old layer and retry. Zones cross as three amounts
in red, green and blue, not as the colours seen on the plane. Some programs drop colour under fully
transparent pixels.

---

# Wave E, factions

## E14 ☐ A shipped paint job on a faction, and the faction page's pattern list

**Goal.** In a source checkout the painter saves a job into CSVM's shipped data and assigns it to a
faction, whose planes fly it. The faction page lists it as a pattern.

**Evidence (confidence: lead-only).** A faction's look is its `paint` field in
`CSVM/data/career_factions.json` (`pattern`, `colors`, `decals`), edited by
`scripts/livery-editor.html` ([livery-editor.md](guides/livery-editor.md)). A plane the pattern lacks
already falls back to Fortune through `PaintScheme.WhereMissing`.

**Approach.** Shipped jobs live in a data folder beside the factions file and load through A2's reader.
`pattern` names a job by id. The painter's Assign writes that one field and leaves the rest of the file
alone. The page reads the job folder for its list and the job's default colours. Its previews use the
original's flat art, so a new job needs another picture.
<TODO: how the page previews a new job, for example a picture the painter renders on save>

**Model recommendation.** Medium.

**Verify.** A synthetic faction with a synthetic job flies it on a covered plane and Fortune on another.
The content gate passes on a commit that adds a shipped job. The page saves and reloads the assignment.

**⚠ Traps.** Only the painter's own work may be committed (the repository's hard rule). Check that a
shipped job's images hold no original texels before the first one lands. Godot must not import the
images; other shipped art uses the `.png.bin` name for this.

## E15 ☐ A player's faction repaint as a mod

**Goal.** In an installed game, Assign to faction repaints that faction in the player's own career.

**Evidence (confidence: lead-only).** Decided in Decisions 9.

**Approach.** The job's `job.json` lists the factions it repaints and the colours and decals they wear.
The faction loader applies it over the shipped `paint` field. When two jobs name one faction, the later
in name order wins, and the log says so. The job list in the painter shows and clears assignments.

**Model recommendation.** Medium.

**Verify.** With a synthetic mod folder the faction wears the job; without it, the shipped paint. The
save file is the same in both cases.

**⚠ Traps.** It must not touch the career save or what a co-op host sends. Each machine applies its own
mods.

---

# Wave F, multiplayer

## F16 ☐ Send, cache and gate paint jobs

**Goal.** With the host's permission, every player sees the paint jobs the others fly, and nobody
downloads the same one twice.

**Evidence (confidence: traced for the decal route it copies, lead-only for size).** Custom decals cross
as `PlaneDecalMessage` parts of up to 60,000 bytes ahead of the plane's build, assembled by
`NetDecalInbox` (`src/Net/NetDecalMessages.cs`). The host rule is `NetPlaneRules.AllowDecals`
(`src/Net/NetPlaneMessages.cs:145`), off by default. A decal takes at most five parts; a 4x plane needs
many more. <TODO: the size limit per plane, from A1's measurement>

**Approach.** The build names the job by content hash. A machine without it asks for it, and receives
only the flown plane's part of the job, in parts at a limited rate, through the host. Received jobs stay
in a size-limited cache outside `Mods`. Until it arrives the plane wears Fortune in its colours, then
repaints. The lobby gets its own rule for paint, off by default like decals. Hide Others' Decals hides
received paint. Everything received passes A2's checks.

**Model recommendation.** Max: untrusted data from strangers and a protocol change.

**Verify.** Loopback suites: a job arrives once and is found in the cache the second time; a forbidden,
oversized, damaged or wrongly hashed job leaves Fortune; a player joining mid-match gets it; hiding
works. A two-machine session at 4x shows no hitch when a job arrives.

**⚠ Traps.** The plane's build is also compared and hashed for equality, so the new field belongs in
both. A large transfer must not delay game messages on the same channel. Two
builds play together when their MAJOR.MINOR match (`src/Net/NetBuildVersion.cs`), so this ships in a
minor release, never in a patch.

---

# Wave G, more planes and separate sides

## G17 ☐ HD models and plane mods with their own texture layout

**Goal.** The painter opens an HD model or plane mod whose textures are laid out differently, and the
job flies on it.

**Evidence (confidence: lead-only).** `AirframeLivery.Mask` accepts a full `.BM` under any material
name, so zones, free paint and surface can all reach such a model. Its order of precedence is in
[model-packs.md](formats/model-packs.md), "Liveries".

**Approach.** The job records which layout a plane was painted for: the stock one, or a pack's, known by
a hash of its UVs. On another layout the game uses Fortune. The base is the pack's own `.BM` or mask for
that pattern, else the model's own texture as a blank start. Do not store the pack's pixels in the job,
for the same reason as the original's.

**Model recommendation.** High.

**Verify.** The prototype author's Devastator package (`Z:\CSVM\tmp\Devastator-v10-CSVM-Testpaket`)
opens with its own layout, takes paint and flies it. With the package removed the plane wears Fortune.
A plane mod does the same.

**⚠ Traps.** In multiplayer the other machine may run another model of the same plane. The layout hash
decides there too. A player can install a new version of a pack with changed UVs.

## G18 ☐ Separate left and right textures

**Goal.** On a plane whose sides share texture, the player can split a skin and paint each side on its
own, so text reads correctly on both.

**Evidence (confidence: lead-only, pending A1).** Decided in Decisions 12.

**Approach.** Splitting copies the skin into a second set of layers for the right side. The plane build
gives triangles of the shared area on the right side the second texture. Only split skins cost more.
Design it once A1's list shows which planes and parts need it.

**Model recommendation.** High: it changes how every painted plane is built.

**Verify.** A split skin shows different text on each side in one capture, and a plane with no split
skin keeps its surface count and its goldens.

**⚠ Traps.** Damage panels, wreck pieces and the cockpit's outside view build the plane's surfaces too.
Triangles on the centre line belong to neither side and need a rule.

---

# Wave H, close

## H19 ☐ Guide, at-the-controls checks, close

**Goal.** Players can learn the painter from a guide, and the user has judged it in use.

**Evidence (confidence: lead-only).** The course and scenario editors each have a guide under
`docs/guides/`.

**Approach.** Credit p3r3gr1ne with the idea and the prototype, in the guide and in the thanks of the
release notes that ship the painter. Write `docs/guides/plane-painter.md`, covering a first paint job, sharing one, painting a
faction, and multiplayer. Update `docs/cli.md` for `--paint-editor`. Collect the owed checks into one
ordered batch for the user. Fold what stays true of `docs/plane-painter.md` into the guide and delete it
with this plan.

**Model recommendation.** Medium.

**Verify.** The complete `RunTests.ps1` passes on the merged tree, and the user has painted, shared and
flown one job from start to finish.

**⚠ Traps.** The complete battery has a five-minute limit, so new suites must stay small.
