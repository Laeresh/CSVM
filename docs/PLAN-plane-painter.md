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
| 3 | Where does the player paint? | **On the 3D plane**, which stands alone at first; Texture View puts the flat texture beside it |
| 4 | Layers | **Three planes (colour zones, free paint, surface)**, with placed items movable until flattened |
| 5 | Planes | **Stock planes and HD models with the original layout first**, other HD models and plane mods after |
| 6 | Resolution | **1x, 2x or 4x per job**, 4x by default |
| 7 | Multiplayer | **Sent under a host rule**, cached by content hash; Hide Others' Decals hides it |
| 8 | Polygon tool reach | **Every visible surface inside the outline**, projected from the view, across textures |
| 9 | Factions | **Shipped data in a source checkout, a mod in a player's install** |
| 10 | File content | **Only the painter's own work**; the game rebuilds the rest from the player's `crimson.rof` |
| 11 | Entry point | **A button on the hangar paint screen**, plus `--paint-editor` |
| 12 | Texture areas used in several places | **Each surface gets its own copy, from the first editor version on**, made only when it is painted differently. A switch paints all linked places together, as the original does. Settled after A1 showed that one stripe on the Devastator repeats all over the plane; the first answer was to separate left and right last. |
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
| **Measured in A1** | B7, B8, C10, F16 (the size limit) | The method works on the stock planes, the limits are in A1. |
| **Leads only** | A2, B5, B6, C9, C11 to E15, G17 (beyond the layout check), G18, H19 | The decisions are settled, the mechanisms are proposals. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy.

## What the data actually ships

- A `.BM` holds, per texel, a 3-byte shading map, three colour-zone amounts and a 4-byte overlay (free
  paint), rows bottom-up, after a `u16` height and `u16` width ([rof.md](formats/rof.md), "Bitmap
  textures"). These are exactly the editor's three layers.
- The compositing formula is integer arithmetic, bit for bit in `PlanePainter` (`Div255`, `Tint`,
  `Over`; [paint.md](formats/paint.md), "Implementing this in the remake").
- `FORTUNE` covers all eleven planes with 62 skins. Every other pattern covers one to three planes.
- The largest stock skin is 256x128, so 1024x512 at 4x. A whole plane holds 0.07 to 0.13 M texels at 1x
  and 1.1 to 2.1 M at 4x.
- The prototype's Devastator is an HD pack with larger skins: 1024x256 (wing), 512x256 (engine), 512x128
  (fuselage), 256x256 (wing flap) and 64x64 (wing edge). At 4x its wing alone is 4096x1024.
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

1. ☑ Survey shared texture areas and HD layouts, and measure 4x paint and 3D projection
2. ☑ The paint job file: format, reader, writer, and rebuilding the finished skin
3. ☑ The painter keeps transparency at 2x and 4x
20. ☑ Each surface can wear its own copy of a skin
4. ☑ Named paint jobs beside the fourteen patterns: hangar, saves, career refit, viewer

### Wave B, the editor

5. ☑ The editor window: entry points, job list, saving and recovery
6. ☑ Flat view: the three layers, brush, eraser, fill, colour picker, undo
7. ☑ 3D view: live preview, picking, and painting on the plane
8. ☑ The linked-places switch, and showing where else paint lands

### Wave C, placed items and the polygon tool

9. ☑ Images, text, lines, rectangles and ellipses as movable items
   - C9b ☑ Straight views of the plane's six sides
10. ☑ The polygon tool on the 3D plane
11. ☑ Rivet, panel-line, wear and smoothing brushes

### Wave D, files in and out

12. ☑ Export as `.BM` files and PNGs
13. ☑ Live editing in other paint programs

### Wave E, factions

14. ☑ A shipped paint job on a faction, and the faction page's pattern list
15. ☑ A player's faction repaint as a mod

### Wave F, multiplayer

16. ☑ Send, cache and gate paint jobs

### Wave G, more planes

17. ☑ HD models and plane mods with their own texture layout
18. ❌ Separate left and right textures (superseded by A20)

### Wave H, close

19. ◐ Guide, at-the-controls checks, close

## Dependency and parallelism notes

A2 and A20 run side by side: A20 decides what a surface is and names it, A2 stores layers under that name
without reading anything into it. Both block A4 and everything after it. A20 edits the plane build and
`PlanePainter.cs`, A2 adds new files.

B5 → B6 → B7 is a chain. B8, C9 and C11 need B6. C10 needs B7's projection, and placing an image on
the 3D plane needs both B7 and C9. D12 and D13 need B6. E14 needs A4, E15 needs E14, F16 needs A4.
Waves D, E and F can run in parallel with each other. G17 needs B7, A4 and A20.

File contention: B6, B7, C9, C10 and C11 all edit the editor window, so never run two of them in
parallel worktrees.

The Verify lines and model recommendations are proposals made with the plan. The session that set the
decisions did not settle them.

---

# Wave A, groundwork in the game

## A1 ☑ Survey shared texture areas and HD layouts, and measure 4x paint and 3D projection

**Landed.** The numbers below come from the probe in `analysis/plane-painter/`, whose `FINDINGS.md` holds
the table of every skin, the run recipe and the limits. Machine: Ryzen 7 7800X3D, GeForce RTX 5080.

**1. Shared texture areas.** Most of every plane's paint shows in more than one place, and a left and right
mirror explains only part of it. "Left" is the share still doubled after left and right are separated.

| Plane | Skins almost wholly a left and right mirror | Skins still shared within one side (shared %, left %) |
|---|---|---|
| Hoplite | fusalage2 | fusalage1 (76, 24), fusalage3 (77, 23) |
| Hellhound | fusalage1 | engine (100, 98), spinner (100, 97), wing (98, 97) |
| Balmoral | none | bunghole (100, 99), flap (100, 100), fuslage (97, 24), spinner (98, 95), wing (100, 80) |
| Bloodhawk | fin | fusalagetop (19, 13), fusalagebottom (5, 5), wing (85, 82) |
| Brigand | fuselage, spinner, wingbottom | engine (100, 93), flap (100, 100), wingcenter (99, 97), wingctrbtm (99, 97), wingtop (95, 93) |
| Devastator | engine | fusalage1 (95, 9), spinner (99, 46), wing (100, 95), wingedge (100, 100), wingflap (99, 99) |
| Firebrand | engine | fusalage (25, 20), fusalagebot (15, 15), spinner (100, 91), tail (99, 98), wing (92, 85) |
| Fury | fusalage1, spinner | cannon (96, 65), engine (100, 100), wing (99, 95) |
| Kestrel | gunhousing, wingbottom | flap (100, 100), fuselage (81, 65), wingtop (100, 80) |
| Peacemaker | none | cowling (97, 97), flap (100, 96), fuslage (98, 95), spinner (73, 53), wing (100, 100) |
| Warhawk | fin | engine (100, 100), fusalage1 (98, 37), spinner (99, 98), wing (100, 98) |

Not listed: Hoplite `noglare` (5 % shared), Brigand `reartop` and Peacemaker `cowlingback` (nothing
shared). A main wing skin also paints tail, elevators, rudders and ailerons, and the top and bottom of one
wing often use the same texels, so one texel shows in up to 16 places (61 on the Devastator's wing edge).
Giving every part on each side its own copy still leaves the main wing skins 53 to 100 % shared, apart from
the Kestrel's and Brigand's `wingbottom`. Between 11 and 37 % of each plane's drawn surface (logos, cockpit,
guns, propeller) has no `.BM` and takes no paint.

**2. HD models.** The layout is a property of a skin, not of a model. The probe compares, texel by texel,
the 3D point the pack paints with the nearest one the stock model paints.

| Pack | Stock layout (median distance) | Own layout |
|---|---|---|
| Unedited export of the Devastator | all skins, 0.000 m | none |
| `devastator_v10` | engine, fusalage1, spinner, wingedge, wingflap (up to 0.07 m) | wing (0.72 m) |
| `ZDevastator_Eigener_Lack`, folder and zip alike | fusalage1, wingedge, wingflap | wing (0.70 m), engine (0.89 m) |

A UV hash is stable across export, folder and zip, but it differs on nearly every edited skin, kept
layout or not. Use it only as a quick exact match. Decide fit per skin by position: a median of at most
0.10 m and at most 5 % of texels outside the stock islands separates every case above. Two packs of one
plane are a small sample for those limits.

**3. Cost** (medians in ms, optimised build, quiet machine; a skin of 1024x256 is the HD pack's wing):

| Skin | Whole, as `PlanePainter` does it | Whole on all threads | Mipmaps whole | Upload whole | 64x64: composite, mips | 256x256: composite, mips |
|---|---|---|---|---|---|---|
| 256x128 (stock 1x) | 0.6 | 0.5 | 0.03 | 0.1 | 0.30 (warm-up), 0.03 | 0.7, 0.14 |
| 512x256 (stock 2x) | 2.8 | 0.6 | 0.2 | 0.2 | 0.09, 0.02 | 1.4, 0.27 |
| 1024x512 (stock 4x) | 10.3 | 1.7 | 1.1 | 1.2 | 0.09, 0.02 | 1.4, 0.23 |
| 2048x512 (HD 2x) | 22 | 4.8 | 3.1 | 1.2 | 0.12, 0.02 | 2.0, 0.31 |
| 4096x1024 (HD 4x) | 85 | 11 to 24 | 10.2 | 5.4 | 0.09, 0.04 | 1.4, 0.23 |

**Recommendation: composite the changed rectangle on the CPU, rebuild its mipmaps there, and upload.** A
256x256 step costs about 3 ms on a stock skin at 4x and 7 to 8 ms on the 4096x1024 one, where the whole
upload is most of it. Copying only the rectangle through `RenderingDevice` takes 0.2 to 0.3 ms instead. The
probe's partial mipmaps equal Godot's byte for byte. A compute shader using `uint` arithmetic also matched
`PlanePainter` on all 16,777,216 bytes of a random 4096x1024 skin in 0.09 ms, so it is exact, but it still
needs the changed layers uploaded and a second copy of the formula. It is the fallback, not the first choice.

**4. Size** of one plane's difference layers, deflated. Light is a stripe and a logo; heavy covers every
texel of the free-paint layer with a detailed photo-like texture.

| Scale | Light | Heavy |
|---|---|---|
| 1x | 10 to 11 KB | 0.2 to 0.3 MB |
| 2x | 38 to 40 KB | 0.7 to 1.3 MB |
| 4x | 139 to 145 KB | 2.7 to 5.1 MB |

A smooth picture packs about ten times smaller. Lossless WebP saves a further 20 %. PNG is about 20 %
larger than plain deflate. **Recommended limit: 8 MB per plane, packed.** It holds the largest
heavy stock job with room for surface edits. It does not hold a fully detailed 4x job on the HD Devastator
(about 8.5 M texels, near 20 MB by the same ratio); that fits at 2x.

**5. Projection.** Painting through the view works on all eleven planes. A stripe from fuselage to wing,
from the side and from above (22 views at 4x), painted 306,039 paintable pixels inside the outline
and missed 638. On the Bloodhawk the fuselage belly, which shares almost no texels, stays clean.
`analysis/plane-painter/ScreenProjection.cs` is clean enough to be B7's starting point.

- **Speed is the open problem.** Preparation takes 0.2 to 1.4 s once per plane, a stripe 27 to 334 ms, a
  48-pixel dab 3 to 39 ms (machine not quiet). A dab must run off the main thread or get cheaper.
- **Cutout occluders hide too much.** The Fury's cockpit frame is a two-sided cutout texture, and the
  routine treats its holes as solid. That is most of the 186 pixels missed there.
- **A triangle with two corners on one texel takes no paint**. That is most of the 324 pixels missed on
  the Kestrel from above.
- The 69 pixels missed on the Brigand from above are unexplained.
- Logos lie just above the skin. A tolerance of 2 cm paints under them, and they still draw on top.
- 64 to 100 % of the painted texels also show elsewhere: the stripe appears on the other wing, the tail and
  the wing undersides. The projection is right and the shared texture repeats it.
- The Verify line's checker texture was not flown. The repeated stripe in the captures shows the same sharing.
- Control surfaces were measured at rest only. CSVM draws only the nearest LOD of a plane.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with A1 to A4, A20 and the first halves of B6 and
B7 in it: 10946 units, 600 engine suites, 13 goldens identical. The release tier was not run.

**Original approach (kept for reference).**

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

## A2 ☑ The paint job file: format, reader, writer, and rebuilding the finished skin

**Landed.** [formats/paint-jobs.md](formats/paint-jobs.md) is the format. `PaintJobFile` reads, checks, writes
and hashes a job, `PaintJobSkins.Skin` rebuilds one skin or surface copy, and `PaintJobs` lists the folder.
Nothing in the game uses them before A4.

What the later items build on, and where it departs from the approach below:

- **A layer texel is a value and an amount**, not a finished value and a mark. A finished value under a soft
  brush would be mostly original texel, which the content rule forbids. B6's document holds the same pair.
- **`erase` is a fourth stored layer**, for taking the base pattern's artwork away. The surface layer is
  called `shading` in the file, since "surface" names A20's pieces.
- **The grid is the game texture's size times the scale**, stored per skin, because three Fortune `.BM`s are
  smaller than the same skin in other patterns.
- **The id is the folder or zip name**, as for every other mod, and is not repeated in the file.
- **Pictures are named by their content.** No path comes from a file, a save can be stopped anywhere, and a
  plane's hash needs no picture read. A picture edited inside the folder is refused, so D13 needs its own folder.
- **Items carry their drawn result per skin and surface.** C9 defines `kind` and `data` only.
- **New keys**: the reader refuses keys it does not know, so E15's faction list and G17's layout record are added
  to the reader and the page. An older build then refuses such a job by that key's name.
- **Scaling interpolates zones, shading and artwork alike**, the user's choice from crops: closest to the
  original's look. A thin lighter line can show between two dark zones.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with A1 to A4, A20 and the first halves of B6 and
B7 in it: 10946 units, 600 engine suites, 13 goldens identical. The release tier was not run.

**Original approach (kept for reference).**

**Goal.** A paint job saves to one folder or zip and loads back unchanged, and the game rebuilds each
finished skin from it and the player's own `crimson.rof`.

**Evidence (confidence: lead-only).** The content rule is decided (Decisions 10, 18 to 22). The layout
below is a proposal. `AirframeLivery` already reads a paint folder or zip by relative path and is the
pattern to follow.

**Approach.** `Mods/Paint/<id>/` holds `job.json` (format version, id, name, default colours, suggested
decals, scale, and per plane the base pattern and the texture layout it was painted for), one PNG per
edited layer and skin, and the placed items with their images. An edited layer stores the painted texels
and a mark of which texels were touched. A layer belongs to a skin, or to one named surface of it
(A20). A surface's layers lie over the skin's, so it stores only where it differs. Untouched texels come from the base pattern's `.BM`, scaled up.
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

**Verified.** The complete `RunTests.ps1` passes on the plan branch with A1 to A4, A20 and the first halves of B6 and
B7 in it: 10946 units, 600 engine suites, 13 goldens identical. The release tier was not run.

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

## A20 ☑ Each surface can wear its own copy of a skin

**Landed.** Every paintable skin of the eleven stock planes is divided into named surfaces, 378 in all and
14 (Bloodhawk) to 56 (Balmoral) per plane. A paint can give any of them its own copy, and only that surface
draws it. The rules, the counts and the limits are in [paint.md](formats/paint.md), "Surfaces". The full list of
names is in `CSVM.Tests/PlaneSurfacesTests.cs`.

- **Supplying a paint.** `PaintScheme.SurfacePaint` is a delegate, `PaintBitmap? (string skin, string? surface)`.
  `skin` is the `.BM` name as `PlanePainter.SkinNameFor` gives it, so `dev_fusalage1` and not `dev_fusalage`.
  A null surface asks for the shared skin, and an answer there goes ahead of every pattern and pack. Because it
  sits on the scheme, every seat, AI plane, preview and repaint takes it without further changes.
- **Listing surfaces.** `PlaneSurfaces.For(gamez, root).Of(texture).Names`. `Faces` gives the triangles of each.
- **Repeats.** A connected piece that tiles its texture stays one surface, and paint on it repeats (40 surfaces, all
  flaps, edges and small plates). Loose pieces under 0.5 m² share a `trim` surface per side.

**Cost** (Ryzen 7 7800X3D, RTX 5080, optimised build). Without copies a plane builds the same meshes in the same
time, 4 to 10 ms. The division takes 20 to 105 ms once per plane and session, and only where a paint asks for a
copy. With every surface copied, 12 to 66 mesh surfaces are added to the 52 to 104 a plane draws. At 4x the copies hold
27 to 76 MB of texture memory per plane against 6 to 11 MB for the shared skins, and such a build takes 0.2 to
0.5 s, nearly all of it compositing. At 1x it is 2 to 5 MB and 0.06 to 0.16 s.

**For later items.**
- A4: `PaintScheme.ToString` does not name the paint, and `AiAirframePool.KeyFor` and the AI painters are keyed on
  it, so add the job's id there. `PlanePainter.PatternMissesAircraft` does not know of a job either.
- A4 and B7: composite the copies off the main thread or ahead of the build. Half a second is a visible stall.
- B7: the first stroke on a surface changes the set of copies, so `PlaneBuilder.Repaint` then divides the meshes
  again. A stroke on a surface that has its copy only swaps the texture.
- F16: 8 MB packed holds about 3.3 M texels of photo detail at A1's ratio. The surfaces of one plane have 1.5 to 7.6 M
  texels of their own at 4x, so a job that covers every surface that way reaches about 18 MB on the
  Devastator. Ordinary jobs and every 2x job fit. Limit the unpacked texels too, counting each copy as a whole skin.
- G17: `SkinSurfaces.Divide` takes the triangles of any mesh. The prototype's HD Devastator takes the stock names
  with single triangles off at the wing edge, and its paint does not fit its own layout.

**Not covered.** The aircraft a cutscene stages wear the shared skin alone.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with A1 to A4, A20 and the first halves of B6 and
B7 in it: 10946 units, 600 engine suites, 13 goldens identical. The release tier was not run.

**Original approach (kept for reference).**

**Goal.** A painted plane can show different paint on two surfaces that use the same texels, so a stripe
stays where it was drawn and text on a wing reads correctly. A surface nobody painted differently keeps
the shared skin.

**Evidence (confidence: measured in A1 for the need, lead-only for the method).** One texel of a wing skin
shows in up to 16 places (A1, part 1). Apart from the sides and the parts, the two faces of one wing share
texels too, so neither a split by side nor one by model part is enough.

**Approach.** Divide each plane's triangles of a paintable skin into surfaces: pieces a player sees as one
(the left wing's top, the right side of the fin) inside which no texel appears twice. The UVs stay as they
are. Each surface has a name made from the game data alone, so it is the same on every machine and run. The
plane build gives a surface its own material only when the paint has a copy for it, and the painter
composites that copy as it does the shared skin. A plane without copies builds exactly as before: same
meshes, same surfaces, same goldens.

**Model recommendation.** Max: it changes how painted planes are built, and the names end up in saved files.

**Verify.** On every stock plane, no surface holds an overlapping texel, and the list of surfaces per plane
is short enough to show a player. The names are equal across two runs and two chapters. A probe with a copy
on one wing face shows the stripe there and nowhere else. A plane without copies keeps its surface count and
all goldens. The cost in draw calls and texture memory is measured for a plane with every surface copied.

**⚠ Traps.** Damage panels, wreck pieces, the damage states, the cockpit's outside view and the ground
shadow build the plane's surfaces too. Two triangles that share an edge do not overlap. Some skins repeat
within one flat piece (tiled flaps), where a surface must be divided further or stay shared. HD models and
plane mods have their own meshes, so do not tie the division to the gamez model alone.

## A4 ☑ Named paint jobs beside the fourteen patterns: hangar, saves, career refit, viewer

**Landed.** The hangar's paint tab, the career's refit page and the livery lab list the jobs in `Mods/Paint` after
the original patterns, for the planes each covers. A picked job shows on the 3D preview, saves with the plane as an id
beside pattern 4, and flies in free flight, Instant Action, the campaign and the career. Instant Action has no paint
picker of its own: its Pilot Plane list flies the saved plane. `--paint=job:<id>` flies one without a saved plane.

What the later items build on:

- **`PaintJobs.Current.Wear(scheme, id, plane)`** is the one way on. It supplies `SurfacePaint` and names the job in
  `PaintScheme.ToString`, so two jobs never share an AI painter. A job that is missing or lacks the plane leaves the scheme alone.
- **No picker has a "missing" entry.** The list stands on Fortune Hunters, which is what the plane wears, and the save
  keeps the id until another paint is picked.
- **Rebuilt skins are kept to 256 MB**, the longest unused dropped first. On a Ryzen 7 7800X3D, optimised, with
  other test runs on the machine: a 4x job on the shared skins rebuilds in 16 to 120 ms on worker threads, and one
  with every surface copied in 99 to 257 ms. It then holds 69 to 154 MB.
- **The build itself still composites and uploads on the main thread**: 15 to 45 ms for shared skins against 4 to 13 ms in
  Fortune, and 143 to 522 ms with every surface copied. Planes are built while a flight loads. The exception is a career captain's
  relaunch in a spare, whose skins are rebuilt ahead but whose build can stall that long.
- **B5 and B7**: opening the list again after a save starts a new one without the old skins. A hangar preview already
  showing that job does not repaint by itself, since its pose has not changed.
- **F16**: no wire format names a job, and the receiving side strips ids from career data. A lobby flight
  builds the pilot's own plane from `CustomPlaneWire` too, so a job the build does not name is missing there as well. Both need the id and `PaintJobFile.HashOf` of the
  flown plane beside the build, since two machines can hold different jobs under one id.
- **G17**: a shared skin the job leaves alone is painted as its pattern is, a texture pack included. A surface copy is
  rebuilt from `crimson.rof` alone.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with A1 to A4, A20 and the first halves of B6 and
B7 in it: 10946 units, 600 engine suites, 13 goldens identical. The release tier was not run.

**Original approach (kept for reference).**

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

**From A2.** In `PlanePainter.SkinImage`, a scheme that names a job asks `PaintJobSkins.Skin(job, plane,
SkinNameFor(baseName), surface, library.Skin)` and tints the answer as usual. Null means the job does not apply
there: a surface then wears the shared skin, and a plane the job lacks wears Fortune. `Surfaces.Keys` of the
job's skin lists the surfaces that need a material of their own. `Skin` caches nothing, so keep the result per
job, plane, skin and surface, and time a rebuild on a quiet machine. Open `PaintJobs` again after the editor
saves, since a save deletes pictures an older job object may name. The reader lets a job's id equal an original
pattern's name.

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

## B5 ☑ The editor window: entry points, job list, saving and recovery

**Landed.** An Edit button on the hangar's paint tab, and one on the career's refit page, opens the editor on the plane being
built. A plane in a pattern starts with the New dialog on that pattern, its colours and decals. A plane in a paint job opens
that job. Leaving returns to the page with the job picked. `--paint-editor[=<id>]` opens it in the menu's place. No button
shows to a co-op guest on the refit page, in a headset, without a paint folder or on a plane mod.

- **Saving.** A recovery copy is written 2.5 s after the last change, and at once when the window goes without asking. The
  packing runs on the main thread, the file work on another one. The next start offers the copy, and a save or Discard
  removes it. Cancel keeps it, and the job asks again before it opens. A failed save stands in the message bar and the work stays unsaved.
- **Files.** A new job's folder is named after the job. Renaming changes the name alone, because saved planes name the folder.
  Remove deletes `job.json` and the pictures a save names. Other files in that folder stay, and a folder that is no paint job
  or is a link is refused.
- **A save shows everywhere.** The editor opens `PaintJobs.Current` again, and the hangar's 3D picture now repaints a job it
  already shows.
- **Left out.** The list shows the player's jobs only, as the game ships none yet (E14 brings the first). One plane's undo
  history is held at a time, so it ends when another plane opens. The suggested decals are those of the start and
  have no control.

**Where later items plug in** (`src/UI/Paint/`). None of them goes into `PaintEditor`.

| Item | Class |
|---|---|
| C9, C11 tools, buttons and options | a `PaintTool` of their own, handed to `PaintToolBar.Add`; a new option goes into `PaintPen` and `PaintOptions` |
| B7 live 3D view, picking, painting | `PaintPlaneView`, over the `HangarPreviewStage` it holds; `PaintSkinList.Pick` opens the clicked texture |
| B8 surface picker, Reset to shared, linked places | a list beside `PaintSkinList`, the outlines in both views |
| C10 outline and selection | `PaintPlaneView`; the selection belongs on `PaintWorkbench`, which every tool sees |
| D12, D13 | `PaintJobList` buttons for whole jobs, `PaintEditor`'s header for the open one |

A tool draws into `PaintSession.Document`. Its `PaintChange`s go to `PaintWorkbench.Painting`, from which both views take the
changed areas. Where `CanPaint` answers false, the reason goes to `PaintWorkbench.Messages`. `PaintHand` does all of this for
a tool of the flat view and `PaintPlaneHand` for one of the 3D view.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with B5 in it: 10967 units, 601 engine suites, 13 goldens
identical. The release tier was not run. The German and Japanese texts were not looked at on screen.

**Original approach (kept for reference).**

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

## B6 ☑ Flat view: the three layers, brush, eraser, fill, colour picker, undo

**Landed.** The flat view paints. The wheel zooms about the mouse, the middle or right button pans, and Fit shows the whole
texture. The UV outline draws where a surface's faces end and can be turned off.

- **Tools**: brush, eraser, line, rectangle, ellipse (filled or outlined), fill and colour picker, with size, hardness,
  strength and the fill's tolerance. A line or a shape stands under the mouse until the release, and Escape drops it.
  The cursor is the brush's true size. Keys: B, E, L, R, O, G, I, the two keys right of P for the size, + and - for the
  zoom, Ctrl+0, Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z.
- **What the brush paints**: zone 1, 2 or 3, free paint in a colour of its own, light or dark. Views: finished, zones, free
  paint, surface. Paint on a layer the open view hides brings the finished view back.
- **One stroke is one undo step**, also when the mouse leaves the view or the window loses the focus. Undo reaches past a save
  and marks the job unsaved.
- **A fill** stays on its UV island and takes the 8-texel margin with it. A click on texels the plane never shows does nothing.
- **Upload.** `PaintPicture.Update` tints the changed area, works out its mip levels and sends the whole chain. The flat
  view does it once a frame, and so does the 3D view with each texture the plane wears.
- **Hex colours.** Every picker has Godot's own hex field. It takes 3, 4, 6 or 8 digits with or without `#`, in either case
  and with spaces around, by Enter or by closing the picker, and never makes a colour transparent. Four and eight digits
  lose their alpha. A text of 1, 2, 5 or 7 digits gave some other colour, and now changes nothing.
- **Cost** of one 256x256 step with composite, mipmaps and upload, optimised build, 300 steps a layer, twice, the CPU at 12 to
  26 % before each run and busier after it. On 1024x512 the median is 1.3 to 1.7 ms, and 95 % stay under 4.2 ms but for one
  layer of one run (7.0 ms). On 4096x1024 the median is 7.5 to 8.0 ms, but 95 % only stay under 20 to 25 ms, so the limit of
  10 ms holds for the median alone. The main thread's own part stays under 9.1 ms there in 95 %. The rest is the wait for
  the renderer to take the whole chain (22 MB), which no frame of the editor waits for. Single steps reached 69 ms.
- **Left out.** Shift for straight lines and squares, Alt for a passing colour picker, and typing a slider's figure.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with B6 in it: 10979 units, 604 engine suites, 13 goldens
identical. The release tier was not run, and nobody has painted with a real mouse yet.

**The document below it.** `PaintDocument` (`src/Mech3/PaintDocument.cs`, engine-free) holds
one plane while it is painted and gives it back for the save. Between `Begin(brush)` and `End()`, `Dab`, `Line`, `Cover`
(any mask, for B7 and C10) and `Fill` are one undo step over any number of skins and copies, each with an
optional selection. Every call answers with one area per changed skin or copy.

- **A stroke never adds up.** It keeps the strongest amount per texel and paints from the texels as they were
  before it. A line is the distance to its nearest point, so it has no dab spacing.
- **A layer lives in tiles of 64x64**, made where paint lands, and undo holds the tiles a step replaced (256 MB, the
  last step always). A copy nobody painted shares the skin's bitmap. A painted one holds 10 bytes a texel once it is
  shown: 5 MB for a stock skin at 4x, 40 MB for the 4096x1024 HD wing.
- **A zone takes the others' place in proportion**, the sum staying at 255. At a half-covered edge between two black
  zones the slots' compounding leaves a light line (50 of a shading of 200). Keeping the lower zone at full removes it
  and turns a red and blue edge black. Clearing it leaves bare metal. Lifting both amounts halves the error, but
  depends on the zone below and breaks the format's sum. The original's own edges have the same line.
- **The eraser** lowers the painter's coverage. On free paint it also fills `erase`, where artwork lies below, so the
  finished artwork keeps its colour and loses the eraser's share. It makes no copy where it takes nothing away.
- **Cost** of one 256x256 step with the finished texels, optimised build, other work loading the machine to 55 to 77 %:
  median 0.4 to 0.8 ms, nine in ten under 1.4 ms, both on 1024x512 and on 4096x1024. A1's tint, mipmaps and upload
  add about 2.8 ms and 7 ms. The whole step, measured in one run, is above.
- Slower single actions: a fill of a whole skin 40 ms (4096x1024: 220 ms), opening a skin 20 to 35 ms, packing four
  full layers for a save 65 ms (650 ms).

**For later items.** B8's "Reset to shared" is a step that drops a copy's tiles and its `Listed` mark. C9 edits the
items, which pass through today, and needs them in the undo step. C11's panel line and wear are brushes with a dark
or light value at low strength; smoothing is a brush whose value `Pick` sampled; a rivet needs a value per
texel, set where `PaintDocument.Paint` sets `put`. D13's reloaded layer needs a tool that replaces a layer whole.

**Original approach (kept for reference).**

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

**From A2.** The document holds, per layer texel, the painter's value and how far it covers the texel below,
never a finished value: under a soft brush that would be mostly original texel. Removing the base pattern's
artwork goes into a fourth layer, `erase`. The eraser on free paint therefore lowers the painter's own
coverage and raises `erase`. `PaintImage.Edited` turns a whole layer into the stored picture.

**Model recommendation.** High.

**Verify.** Unit tests on the document: stroke, undo, redo and eraser each give the expected texels, and
a full undo gives the saved data back. On the
development machine (A1), one 256x256 brush step, composite, mipmaps and upload together, takes at most
4 ms on a 1024x512 skin (stock at 4x) and at most 10 ms on a 4096x1024 one (HD at 4x).

**⚠ Traps.** Cap the undo history by memory, not by count: one full 4x fill is far larger than a dab.

## B7 ☑ 3D view: live preview, picking, and painting on the plane

**Landed.** Every tool paints on the 3D plane, and every stroke shows on it as it is made, from either view. The left button
paints, the middle or right button and the arrow keys turn, the wheel zooms about the mouse, and Ctrl+0 or Fit shows all.

- **Where paint lands.** A 3D stroke goes into the own copy of each surface it meets, and a press on the plane opens the texture
  under it in the flat view, once a stroke. What the flat view shows and paints is B8's rule. The eraser on the plane
  takes paint off the copy; zones and shading painted on the shared skin stay below it.
- **The brush's size, one rule.** The size is a diameter in texels. On the plane a texel counts as the plane's median texel by
  area (`PaintedPlane.Texel`: 4.9 mm on the Devastator, 8.2 on the Hellhound, 15.4 on the Balmoral, at 4x), so a stroke
  keeps one width over all skins. The large skins' own medians lie from 0.5 to 1.6 times that, small spinners' and
  gondolas' further off, so a stroke there comes out wider or narrower in texels than on the flat view. The cursor is a
  ring of that size flat on the surface.
- **Rectangle and ellipse** lie on the plane as they stood over it in the view. Their outline is as wide as the brush where
  the press was. The preview stands until the release.
- **The plane stands alone at first.** Texture View, off until the player turns it on, brings the flat view, the texture list, the view
  buttons, UV Outline (on) and Fit. The choice is in `options.json` (`paintTextureView`), never in a paint job. `--det`
  runs neither read nor write it and open on the plane alone, as the game does without a choice.
- **One stroke is one undo step.** Projections run one at a time on another thread (`PaintQueue`), and the document's steps wait
  for them in order on the main thread. Undo, Save, a change of plane, a press on the flat view and closing
  wait for the rest first. The plane stands still during a stroke. A projection that does not end within 10 s is given up.
- **At rest** the camera fits the plane's own points from the angle it has, no longer its whole sphere.
- `--paint-editor` without `--screenshot` opened the menu. It now opens the editor, as `docs/cli.md` says.

- **From the mouse's move to the paint on screen**, 30-pixel moves at the 4x skins, optimised build, 1280x720, the CPU at 27 to 98 %
  before the runs. The median is 4 to 14 ms on the stock Devastator, Hellhound and Balmoral, and nine in ten take under
  50 ms. The HD Devastator (51,329 faces, the same skin sizes) has a median of 10 ms, nine in ten under 42 ms. Single
  moves, most likely first touches of a surface, reach 350 ms. The stroke then lags but the window does not stop.
- **The hang and the crash of the early projection did not come back, and their cause is not found.** The editor's own queue
  took 76,000 strokes of one to four 400-pixel legs: 40,000 on the Hellhound, 8,000 on the HD Devastator,
  10,000 on the stock one, 6,000 each on the Balmoral, Bloodhawk and Fury. One in five was undone at once and one in four lost
  the focus. As many single strokes ran four at a time, 9,600 of them stopped anywhere. Six of the thirteen runs changed how
  .NET compiles (no tiered compilation, no profile, early replacement on the stack). None hung, died or failed.
  One single stroke took 3.5 s in the run with early replacement, and the same strokes again took 92 ms at most.
- **The line in a stroke on the Balmoral's ridge** stays. It shows where a painted texel lies beside a bare one that another part
  of the same surface wears, since the two islands touch in the texture: 75 of 89 such pixels in one view. Paint on
  that neighbour would put a line on the other part.
- **Paint outside an outline** is the texture repeating on a tiled surface, and up to 21 pixels a view beside it, most under 3
  pixels out. Their cause is not proven. B8 divides a tiled surface into its connected pieces, so a stroke on one wing's edge of the
  Devastator repeats along that edge alone.
- **The editor's textures are the flown ones**, byte for byte with mipmaps and alpha, for each skin the job paints (suite
  `paint-plane-flown`). A skin nobody painted flies in its pattern at 1x, which the editor shows enlarged.
- **Left out.** Painting a zone or light and dark while the flat view shows another layer does not switch that view, as a flat stroke does.

**For later items.** Whoever reads the document calls `PaintWorkbench.Settle` first; D12's export of the open job has to.
A tool of C10 or C9 gets `PaintAim.Project`, and everything it queues falls into the stroke's one undo step.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with B7, B8, D12 and F16 in it: 11043 units, 611 engine suites,
13 goldens identical. The release tier was not run. The cause of the hang an early projection had is not known; it did not come back in 76327 editor strokes.

**The projection below it.** `PlaneBuilder.DrawnTriangles` collects the triangles of a built plane at
rest, HD meshes included. `PaintedPlane` (`src/Mech3/PaintedPlane.cs`) and `PaintProjection` hold the rest, engine-free.
`Pick` answers surface, skin, texel and position under a point of the view. `Dab`, `Stroke` and `Polygon` answer with
one `PaintMask` per `PaintTarget`, which go into `PaintDocument.Cover` as they are.

- **A brush's radius is in metres**, so it keeps its size on the surface. A stroke follows the plane between two points of
  the view and has no dab spacing. A dab covers every visible surface inside its radius. An outline may have
  any number of corners, bent inwards too.
- **The margin is 8 texels past each UV edge.** A mip level n reads up to 1.5 * 2^n texels past an edge, so two whole
  levels stay clean, at 4x down to the original's own size. It never enters texels another face shows, so islands that
  touch in the texture have none between them, and a distant mip blends them as the original's do.
- **A1's faults.** Holes in a cutout let paint through (the Fury). A triangle that is flat in the texture takes paint from
  points along it (the Kestrel). The Brigand from above now misses 0 of 17,600 pixels, but which change fixed A1's
  69 was not traced.
- **Coverage**, the stripe of A1 drawn on all eleven planes from two sides with every surface in its own copy: 324,217 pixels
  inside the outline painted, 236 bare. The worst view has 38 bare. Most bare ones have a covered texel that the
  renderer blends with bare ones beside it, on faces seen at a slant or with islands touching in the texture. Paint outside is the texture repeating on tiled surfaces (Devastator wing
  edge, Kestrel elevators and ailerons), and up to 23 pixels a view that were not traced.
- **Cost**, optimised build, quiet machine (CPU 1 to 17 % before each run), skins at 4x: a 48-pixel dab takes 0.14 to 0.24 ms median, nine in
  ten under 0.8 ms, at most 14 ms. A 30-pixel move takes 0.2 to 0.5 ms, at most 34 ms. The first touch of a surface
  works out its texels and took up to 75 ms once. A stripe takes 5 to 21 ms. Collecting takes 15 to 43 ms on the main
  thread, the division 25 to 139 ms and the plane 3 to 16 ms on any thread. The HD Devastator (51,329 faces) takes 144 ms to make, and
  a dab 0.3 ms (at most 10 ms), or at its own larger skins 0.9 ms (at most 21 ms). Its 400-pixel strokes reach 0.4 s.
  The final code was not timed on a loaded machine. An earlier version there was many times slower.

**On using it.** Collect once after `Build`, before anything animates, from a build without a cockpit interior.
Make the `PaintedPlane` off the main thread. `linked: true` gives the masks for the shared skins, and `Places` with the hit
under the cursor as `except` gives B8's outlines. `Island` is the fill tool's limit. Its mask holds the margin
too, but a fill stops at another colour and may leave the margin bare, so fill through `PaintedPlane.Fill`. A dab reaches every surface in its radius: keep only
the hit's target to paint one surface. C9 can keep a `PaintView` with an item, as it is a plain value.

**The projection was verified** by the complete `RunTests.ps1` on the plan branch with A1 to A4, A20 and the first halves of B6 and
B7 in it: 10946 units, 600 engine suites, 13 goldens identical. The release tier was not run.

**Original approach (kept for reference).**

**Goal.** The 3D plane shows every stroke as it happens, clicking it opens the texture under the cursor,
and the brush, fill, eraser and colour picker work on it.

**Evidence (confidence: measured in A1, method proven on all eleven stock planes).**
`analysis/plane-painter/ScreenProjection.cs` is the routine to start from. The livery lab already repaints a parked plane through
`PlaneBuilder.Repaint`. `VegetationGround.RayHit` (`src/Mech3/VegetationGround.cs:223`) is an existing
ray test over plain triangles. Nothing updates part of a texture today.

**Approach.** Build the plane as `HangarPreviewStage` does. Collect its triangles with texture and UVs.
Build one projection routine from A1 that answers which texels of which skins lie under a screen shape
and are visible. The brush, the line, the polygon tool and placed images all use it. Recomposite only
the changed rectangle and upload that. Dabs on the 3D plane keep one size on the surface. A1's dab takes 3
to 39 ms and the plane's preparation up to 1.4 s, so run both off the main thread and show the stroke when
each result arrives. A stroke lands on the surface under the cursor, in that surface's own copy (A20), which
the first stroke creates. With the linked-places switch on, it lands in the shared skin instead.

**Model recommendation.** Max: it is the hardest and most shared piece of the editor.

**Verify.** A suite paints across a known seam on a synthetic two-texture model and checks both skins.
Captures on the Bloodhawk, Fury and Balmoral show one stroke from fuselage to wing with no gap. The
finished view in the editor equals the flown plane's skin byte for byte.

**⚠ Traps.** Control surfaces and propellers move; preview them at rest. HD replacement meshes keep
the skin but have other triangles, so collect triangles from what is drawn, not from the gamez model.
Paint a small margin beyond each UV edge, or the mipmaps show the old colour along seams. Read the alpha
of a cutout texture before letting it hide paint, and give a triangle whose UVs collapse to a line its
texels. `PlaneBuilder` keeps its material-to-texture table private; A1's probe read it by reflection.

## B8 ☑ The linked-places switch, and showing where else paint lands

**Landed.** The right column has an Area list, a Linked Places switch and Reset to Shared (`PaintSurfacePicker`), above
Texture View, so all three work on the plane alone.

- **The rule.** List and switch are one setting. All Places in the list is the switch turned on, and a surface in the list is
  the switch turned off. Off, a stroke on the plane stays on the surfaces under it, and the flat view shows and paints the surface
  in the list. On, both views paint the shared skin. A press on the plane picks the surface under it, and while the switch is on
  that surface is kept for when it goes off.
- **The flat view paints only what shows.** With a surface picked, the texels it does not show are dark and take no paint.
- **Shared paint always shows.** A linked stroke also recolours or erases a surface's own paint under it, in the same undo step.
  A linked color-zone stroke below a surface's free paint stays hidden, as on the shared skin. A linked fill finds its region on the shared skin.
- **Outlines.** With the switch on, the plane outlines every other place of the area under the mouse, faint where the plane
  hides it, and the flat view rings the area. With it off, the plane outlines the picked surface while the mouse is on the flat view or on
  the list, and the open list's entry under the mouse. `PaintedPlane.Places` counts a place only if it shows a texel the first one
  shows, so neighbours in the texture are none.
- **Reset to Shared** (`PaintDocument.Reset`) drops a surface's copy in one undo step, with what placed items draw on it (C9).
- **Tiled surfaces are divided.** Pieces that share no edge in space are surfaces of their own, named `left-wing-front_1` and on. The
  Devastator goes from 36 to 44 surfaces, the Balmoral from 53 to 56, the Brigand from 46 to 50 and the Kestrel from 33 to 39. A saved
  copy under the old name goes to each piece, so no paint is lost. A stroke still repeats along one edge.

**Cost** (Ryzen 7 7800X3D, RTX 5080, optimised build, 400 mouse moves over the plane, switch on). The outlines take 0.2 to
0.4 ms a move at the median and 0.9 ms at the 90th percentile. The slowest move took 17 ms on the Devastator and 9 ms on the Balmoral.
Opening another surface in the flat view takes up to 47 ms, once per press. Not measured on an HD plane.

Suite `paint-linked` drives both settings through input events and checks texels, undo, redo, Save and recovery.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with B7, B8, D12 and F16 in it: 11043 units, 611 engine suites,
13 goldens identical. The release tier was not run. The outline cost on an HD plane is not measured.

**Original approach (kept for reference).**

**Goal.** The player chooses whether a stroke stays on one surface or lands in every place that uses the same
texels, and sees those places before painting.

**Evidence (confidence: measured in A1).** Most skins are shared almost everywhere, so a plain "appears
twice" mark would cover nearly the whole plane. Showing where else the area under the cursor appears says
more than a tint.

**Approach.** The switch is off at first, so paint stays on its surface. While it is on, both views outline
every other place the area under the cursor appears. The flat view has a picker for the surface it shows, the
shared skin included, and "Reset to shared" drops a surface's copy. Reuse A20's division.

**Model recommendation.** Medium.

**Verify.** With the switch off, a stroke on one wing face of the Devastator shows there alone; with it on,
it shows in every outlined place. Captures of both.

**⚠ Traps.** Two triangles that share an edge do not overlap. Test with a tolerance.

---

# Wave C, placed items and the polygon tool

## C9 ☑ Images, text, lines, rectangles and ellipses as movable items

**Landed.** Images, texts, lines, rectangles and ellipses are items (`PaintPlacing`, `PaintItemHand`), listed under the tools
(`PaintItemPanel`). A drag on the frame moves, turns or resizes one in either view, with the plane alone too.

- **The rule for the shape tools.** What the line, rectangle or ellipse tool draws stays picked as an item. A press outside its
  frame lets it go and does what the tool does, so shapes follow each other without a click between them. Enter and Escape let it
  go as well. While an item is picked, the tool bar's values, the colours and Linked Places change the item. No new mode and no
  Apply button. A press with a shape tool that moves nowhere draws nothing.
- **Ink.** An image on Free Paint has its own colours. On a colour zone, light or dark it is a stencil of its alpha. A text is always a stencil.
- **The view.** An item on the plane keeps its `PaintView`. From another view its frame is a flat card at the item's place, and the
  mouse is carried through that card, so handles work until the card is seen nearly from its edge.
- **Resizing and mirroring.** A corner changes width and height on their own, and Shift keeps the proportions. Past the opposite side
  the item turns over, as with the two flip buttons. A mirrored image or text has a size under zero in the job.
- **A drag costs no projection.** The skins show without the item (`PaintDocument.Hide`) and a flat ghost follows the mouse. The release
  projects once through `PaintQueue`. A slider and typing take effect after 0.25 s of rest, as one undo step.
- **Undo.** `PaintDocument.Place` takes a whole new list of items, so placing, changing, reordering, copying and deleting are one
  kind of step. An undo of a change keeps the item picked.
- **Flatten changes no finished byte.** Two coats round twice and one only once, so `Flatten` looks for the one coat that ends on the
  same byte, with the alpha nearest the plain result. It takes the items of the layer along that the flattened one lies on, since
  brushed paint always lies below items. Where artwork under thin paint leaves no such coat, the eraser layer takes more of it.
- **Reset to Shared** also drops what items draw on that surface's copy, in the same undo step. An item that lies nowhere else goes.
  Otherwise the surface would not show the shared skin after it. A later move of an item that stayed draws it there again.
- **Linked Places.** A linked item also draws on a surface's copy, as far as that copy's own paint would hide it. Paint that the copy
  gets later lies over the item there.
- **Fonts.** Libre Baskerville (SIL Open Font License 1.1, shipped for the charts) and Open Sans (the engine's own, SIL Open Font
  License 1.1, in Godot's third-party notices). No font was added. The drawn letters are the item's picture, so moving one needs no font. A letter neither
  font has, as in Japanese, comes from a font of the player's system, and the job keeps it drawn.
- **Import.** Only PNG and JPG, by `PaintArt`: the file's length and the header's size are checked before decoding, and the picture is
  kept at 2048 pixels on its longest side without its name. A photo's rotation mark is not read.

**Cost** (Ryzen 7 7800X3D, RTX 5080, Debug build, the Devastator at 4x, an image 260 pixels wide across fuselage and wings). A mouse
move of the drag takes 0.02 ms and the slowest 1.1 ms. The item lies on the skins 0.6 to 0.9 s after its first release.

**One part.** A new image or text on the plane covers only the part under its middle (`PaintPlacing.OnePart`, `PaintParts`), as if
the other parts were not in the way. The All Parts switch in the item panel brings back everything in view. Built with C10.

`PaintShapeTool` no longer paints at once, so a shape is no part of a stroke's undo step. C10 places an image in its area with
`PaintSpot.Place` and `PaintAim.Place`, and needs a mask on `PaintPlacing` for that.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C9, C9b and F16 in it: 11083 units, 614 engine suites,
13 goldens identical. The release tier was not run. A 4x job on a graphics card was not timed as it lands.

**Original approach (kept for reference).**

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

## C9b ☑ Straight views of the plane's six sides

**Landed.** A gizmo in the corner of the 3D view (`PaintGizmo`) names Left, Right, Front, Back, Top and Bottom, and turns with the
camera. A click, or number pad 1, 3 and 7 with Ctrl for the opposite side, swings there in 0.3 s and fits the plane.

- **A long lens, no orthographic camera.** `HangarPreviewCamera.Lens` goes to 0.05, a field of view of about 1.5 degrees from twenty
  times as far, 268 m to 355 m on the Devastator. `PaintView` and `PaintProjection` keep their eye point. Over 6 m of depth the
  size changes by about 2.4 %. Turning away eases back to the 30 degree lens without a jump.
- **Up.** Top and bottom have the nose up, so letters across the wings stand with their heads to the leading edge. Text along the
  fuselage is placed from a side, or turned a quarter. A still camera's pitch now reaches exactly 90 degrees. The hangar's
  turntable keeps its limit.
- **The side looked at has no label**, so the one behind it can be clicked in the middle. A label that would lie over a nearer one
  steps aside. Near labels are bright and far ones dim.
- **Float precision needed two changes.** From 320 m the ray tests let 10 % of the sight lines through the seams between faces
  (1200 of 12,000 aimed exactly at seams, 4 after the change, 0 from 16 m). `PaintProjection.Way` starts a ray at most 40 m before its
  place. `FaceTree.Between` missed 14 of 12,000 hiding faces, and now counts from the patch instead of the eye.
- **Safe while the mouse works.** The gizmo takes every press on its disc. A key or click during a stroke or an item's drag is
  dropped. A press during the swing holds the camera until the release.
- **Items** placed on a side keep that view through save and reload and move from other views.

Not built: turning the plane by dragging the gizmo, and a way back to the view an item was placed through. The second is small:
`PaintPlacing.View` holds the eye and axes, and a job made before this item has such views too.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C9, C9b and F16 in it: 11083 units, 614 engine suites,
13 goldens identical. The release tier was not run. Planes other than the Devastator were not looked at from the sides.

**Original approach (kept for reference).**

**Goal.** The user's words: "Can you add a Navigation tool to get the view from the main axis? Could be better for placing text
and images."

**Approach.** A small axis gizmo with six clickable ends in the 3D view's corner, the number pad keys Blender uses, and a view with
next to no perspective, so proportions hold. A very long lens is tried before an orthographic camera.

**Verify.** Unit tests for the six views and for a circle on a flat side. A suite clicks each end through input events.

## C10 ☑ The polygon tool on the 3D plane

**Landed.** The polygon tool (key P, `PaintPolygonTool`) sets points on the plane, and the closed outline (`PaintSelection`, owned by
the workbench) keeps every tool inside until it is cleared. What the player sees is in `docs/plane-painter.md`.

- **One clip type.** `PaintClip` is an outline in a `PaintView`. Strokes, the eraser and the fill are cut by its exact mask, and an
  item carries one of its own (`PaintPlacing.Clip`). Both run through `PaintProjection.Polygon`.
- **The points are on the plane, the area is not.** Each view gives a new clip, which is worked out when something paints.
- **The cut of an item stays on the plane when the item moves.** A picture can be shifted until it sits right inside its area. With a
  cut that moved along, a wrong place could only be mended by a new outline. A cut cannot be taken off an item.
- **Live display.** A coarse hatching asks one ray per 3 x 3 pixels on another thread, one question at a time. The exact mask
  is used for the flat view only, after 0.15 s of rest.
- **Undo.** Points are no step of the document. Ctrl+Z takes back the last point while the outline is open and the tool is picked.
- **The flat view sets no points.** A place on the texture is often hidden in the 3D view, so it would need a second kind of selection.

**Cost** (Ryzen 7 7800X3D, Debug build, the Devastator at 4x, 880 x 670 view). The frame's share is at most 0.06 ms. The hatching takes
under 1 ms for a stripe across fuselage and wing and 7 ms for the whole view. The exact mask takes 54 to 79 ms for the stripe and
about 400 ms for the whole view, 835 ms the first time. It runs in the stroke's queue. A press on the flat view waits for it in the frame
where it is not known yet, which is the case for a moment after the plane turned.

**Limits.** 1 of 994 places sampled inside a filled outline stayed bare, at the wing root: the texel's middle lies behind the wing. The
Devastator's wing edge repeats its texture, so paint on it shows again along the edge, as with every tool. The outline takes 256 points.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C10 in it: 11101 units, 616 engine suites, 13 goldens
identical. The release tier was not run. The parts of the planes other than the Devastator were not looked at on screen.

**Original approach (kept for reference).**

**Goal.** The player clicks points on the plane, drags them until the outline fits, then fills the area,
brushes inside it, or places an image in it.

**Evidence (confidence: measured in A1).** The user asked for this tool. The outline covers every
surface visible inside it (Decisions 8). A1 painted such an outline across fuselage and wing on every stock
plane in 27 to 334 ms, so the live cover display needs a background job or a coarser answer while dragging.

**Approach.** Each point sticks to the plane where it was clicked, so turning the view keeps it in
place. The area is worked out from the view at the moment the player applies it. Reuse B7's routine with
the outline as the screen shape, with smooth edges. Keep the area as a selection that other tools
respect until it is cleared. Enter closes the outline, Backspace removes the last point, Escape clears.

**Model recommendation.** High.

**Verify.** On a synthetic model the fill reaches exactly the visible texels inside the outline and none
behind. In a capture, one stripe runs from a fuselage onto a wing.

**⚠ Traps.** When the player turns the view after placing points, the straight edges between them cover
other surfaces than before. Show the covered area live, so the result is never a surprise.

## C11 ☑ Rivet, panel-line, wear and smoothing brushes

**Landed.** Four tools, `PaintDetailTool` over the engine-free `PaintDetail`: Rivets (N), Panel Line (J), Wear (W) and Smooth (S). What
the player sees is in `docs/plane-painter.md`.

- **Metres, not texels.** Size and spacing are centimetres on the plane. The flat view's strokes go through the plane's 3D places, so
  a row has one rhythm in both views, on texels of any shape and over a seam between skins. This replaces the approach below.
- **Values per texel** go through `PaintMask.Colours`, which `PaintDocument.Cover` now takes for strokes too. All masks of one stroke
  have colours, or none has.
- **Wear** is value noise over the place in the plane's frame, so the pattern is the same from any view. Its detail ends at one size for
  the whole plane (`PaintedPlane.Grain`, the median of a texel's shorter side: at 4x 3.9 mm on the Devastator, 4.2 mm on the Fury and 11.8 mm on
  the Balmoral). The longer side (20 mm on the Balmoral) made the flakes there visibly large and soft. With each texture's own texels as the limit, the Devastator's
  wing edge (2.3 to 2.9 mm) was sharper than the wing (3.9 to 5.0 mm). Its scratches lie in every surface. Thin in span and height at
  once, they broke into grains on faces that look forward.
- **Smoothing stores one colour a stroke**, the mean shading of a square of at least 8 x 8 of the game's own texels around the press
  (`PaintDocument.Tone`). Where the surface or the polygon holds only part of the square that part counts, down to a quarter of it. A
  test looks for original texels in the saved job.
- **Light and Dark stay inks.** Shapes, texts, images and the fill need them. The prototype's darken and lighten brushes would repeat
  them and are left out.
- **Form.** Four buttons in the tool grid. The left column needs at most 486 of 670 pixels at 1280x720 in all three languages.

**Cost** (Debug build, 4x, the whole plane in view, other test runs on the machine), most of it off the frame's thread. A stroke over
the whole span at the default size, in 30 moves: wear 0.76 s on the Devastator, 0.68 s on the Brigand (the most texels) and 1.0 s on
the Fury; smoothing 0.19, 0.25 and 0.46 s. A wear brush of 1 m takes 1.9, 2.2 and 4.1 s, so it trails a fast mouse.

**Limits.** On dark paint rivets almost vanish. At 1x a rivet's head is one or two texels, so a row at 10 cm is readable but uneven,
and on the Balmoral a texel (6 cm) is wider than a rivet. A smoothed area is one flat tone, whose edge shows where the shading around
it changes.

**Wear paints bare metal.** It puts a grey of its own into the free paint, in place of a brightness in the surface layer.

- **Why free paint.** The other way was to clear the colour zones and brighten the shading. That keeps the original's rivets whole on
  the metal, but it goes under free paint and artwork, so a painted stripe could not wear. It takes the player's own zones along, so an
  eraser could not give them back, and one stroke would fill up to four layers. In the free paint, undo, the eraser, linked places,
  the polygon and the export work as they are, and the file format is unchanged.
- **The look.** A middle grey of 138 of 255, 95 % cover at most. A grey of 182 read nearly white on a lit wing from a distance, like snow,
  and one of 105 is lost on the dark side of the body. At 85 % cover the metal was visibly pink on red paint. A slow mottling (25 either
  way) and scratches of 7 mm by 12 cm along the plane (35 either way) vary the grey, and the paint's edge is a rim of 20. All of it
  is worked out from the place, so nothing of the original gets into a job. Cover and grey rise together, or an earlier piece of a
  stroke would leave its dark rim inside a later one.
- **Eraser.** The eraser works on the picked ink's layer. Picked right after a detail brush, with no item picked, it now changes the ink to
  that brush's layer.
- **Cost.** A stroke looked at texels up to 1.5 times its width away, and wear and smoothing reach half of it. With the true reach, on the
  Devastator at 4x from the top, 30 moves over 504 pixels, Debug build, three runs each: wear of 1 m 2.0 to 2.5 s before and 0.38 to
  0.47 s now, of 25 cm 0.22 to 0.49 s and 0.08 to 0.39 s, smoothing of 1 m 0.9 to 1.1 s and 0.2 to 0.55 s. The Brigand and the Fury were
  not timed again.
- **Limits.** Rivets and panel lines show on worn metal only as a trace, also when stamped later. Erasing worn metal takes the free
  paint and the original's artwork under it along. At 1x the Devastator's texels of about 2 cm show the smallest
  flakes only weakly, and its scratches are 14 mm wide.

**Verified, wear as bare metal.** Complete battery on c592303b4: PASS, 11194 units (6 skipped), 622 engine suites (5 skipped), 13 goldens identical.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C11, D13, E14 and E15 in it: 11177 units, 621 engine
suites, 13 goldens identical. The release tier was not run. ⚠ It took 405 s beside other sessions' builds, so the five-minute limit is
still to be shown on a quiet machine.

**Original approach (kept for reference).**

**Goal.** The surface layer takes rivets stamped along a line or singly, dark panel lines, bright worn
edges, and smoothing that removes existing detail.

**Evidence (confidence: lead-only).** The prototype has all four as brightness changes on the shading
map, which is how the original carries them.

**Approach.** Four brush modes over B6's surface layer. Rivet spacing and size scale with the job's
resolution.

**Model recommendation.** Medium.

**Verify.** Unit tests for each mode's effect on a flat grey patch, and one capture the user judges.

**From A2.** ⚠ Smoothing must not store a blurred copy of the original's detail, which would be original art
in the file. It has to put down a value of the painter's own with a coverage.

**⚠ Traps.** These are brightness only. The skin has no depth and no normal map, so do not offer
controls that suggest it.

---

# Wave D, files in and out

## D12 ☑ Export as `.BM` files and PNGs

**Landed.** An Export button in the open job's header asks for the plane or all planes, the kind, the pattern and the folder, and
writes the job as it stands, unsaved work included. The files are in [formats/paint-jobs.md](formats/paint-jobs.md),
"Exported files".

- **Same paint.** On all eleven planes every texture under an exported pack equals the job's, texel for texel, through `HdModels` and
  `PlaneBuilder`. That was run with made-up patterns in the original's names and sizes, for a job at 2x without surface copies that
  repaints another pattern than its base.
- **Patterns.** The dialog offers the patterns every picked plane has in the hangar, since a pack under any other is never
  offered there. For all planes that is Fortune Hunters alone.
- **Left out.** Under a pack the dialog lists the surfaces with paint of their own. A copy that looks like the skin is not named.
- **Safety.** An export is a new folder, numbered where the name is taken, and appears only once whole. A git working tree is
  refused, also through a link. ⚠ So a developer cannot export into `Mods` or `HDModels` of their own checkout.
- **Cost**, debug build, at 4x with every surface copied: a pack of one plane 14 ms and of all 0.1 s, finished PNGs 2.5 s and
  24 s (358 MB), layers 4.4 s and 42 s (1084 MB). It runs on another thread. Painting goes on meanwhile, Close waits, and quitting
  the game stops the export and deletes its folder.
- **Left out of the dialog.** The folder window is the one the install picker uses, whose own labels are the engine's English.

**For later items.** D13 can take `PaintExport.LayerPng` for what it writes. Its pictures hold the whole finished layer, original
texels included, as D13's "only texels that differ" needs. D13's folder in user data needs its own writer, since `Write` always
makes a new folder. `PaintSession.Snapshot` gives any other thread the job with its unsaved work.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with B7, B8, D12 and F16 in it: 11043 units, 611 engine suites,
13 goldens identical. The release tier was not run. The original game has not loaded a written `.BM`.

**Original approach (kept for reference).**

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

**⚠ Traps.** A `.BM` pack has one image per skin and cannot hold a surface's own copy. Name the surfaces whose
paint the pack export leaves out before it writes. PNG export writes each copy as its own file.
The Devastator's fuselage skin is `dev_fusalage` on the model and `DEV_FUSALAGE1.BM` in the
pattern. Use `PlanePainter.SkinNameFor`. Never write an export into the repository.

## D13 ☑ Live editing in other paint programs

**Landed.** Edit Outside in the right column writes the shown skin's or surface copy's three layers as PNGs into a folder in user data
and opens it. A save of another program is on the plane within a second. The rules are in [plane-painter.md](plane-painter.md),
"Other paint programs", and the arithmetic in [formats/paint-jobs.md](formats/paint-jobs.md), "Layers edited in another program".

- **Only what changed since the last save comes in.** Each file is compared with what the same file held before. So paint of both
  sides stays, the last save wins where they meet, and one save is one undo step. The editor never rewrites a file that is out: the
  other program would not see it, and its next save would undo the editor's paint. Every press hands out a new copy instead.
- **No silent loss.** A save waits for the end of a stroke and for its plane. Saving and closing the job collect what is there. A
  refused file is asked about at closing.
- **No original shading in the job.** What comes back is stored as the least coat over the texel below, not as the texel. A soft
  brush of 15, 50 and 80 % over nearly half of a detailed shading leaves pure black at that strength, and `ShippedPaintCheck` finds
  no original. Cloned or smudged detail still gets in as the painter's picture, which the docs say.
- **Tolerance.** 4 of 255 is no change. More than half of the texels 5 to 32 off is a colour profile, and the file is refused. ⚠ A faint
  brush over more than half of the picture looks the same and is refused too. Two saves, each over less than half, get through.
- **Cost**, debug build, at 4x on the Devastator's wing (1024x512): the copy is out after 0.13 s, and a save shows after 0.13 to 0.35 s,
  with one frame of up to 0.19 s. A changed file of a whole layer costs no more than a part. A copy that is out holds 6 MB for a
  skin of that size.
- **Form.** The left tool bar is full, so the button stands under Reset to Shared. The editor fits 1024x768 and 1280x720 in all three
  languages with the flat view on and off.

**For later items.** `PaintDocument.Bring` takes a whole changed layer as one step. A file's plane and target stay with its copy, so no
other item has to end the copies, only whoever ends the job.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C11, D13, E14 and E15 in it: 11177 units, 621 engine
suites, 13 goldens identical. The release tier was not run. ⚠ It took 405 s beside other sessions' builds, so the five-minute limit is
still to be shown on a quiet machine.

**Original approach (kept for reference).**

**Goal.** "Edit outside" writes a skin's layers as PNGs, and each save in Krita, GIMP or Photoshop shows
on the plane within a second.

**Evidence (confidence: lead-only).** Decided in Decisions 14.

**Approach.** Write the layers to a folder in user data and open it. Poll the files' times, as a watcher
misses saves that replace the file. A reloaded layer is one undo step, and only texels that differ from
what was written count as touched. Refuse a wrong size with a message.

**From A2.** The job's own folder is not the exchange folder. Its pictures are named by their content and cut to
their touched part, so one saved in place by another program is left out.

**Model recommendation.** Medium.

**Verify.** A suite rewrites an exported PNG and finds the change in the document and one undo step.
The user tries it once with their own program.

**⚠ Traps.** A file can be read half-written: keep the old layer and retry. Zones cross as three amounts
in red, green and blue, not as the colours seen on the plane. Some programs drop colour under fully
transparent pixels.

---

# Wave E, factions

## E14 ☑ A shipped paint job on a faction, and the faction page's pattern list

**Landed.** In a source checkout the job list has an Assign button. It asks for a faction, ships a copy of the job into
`CSVM/data/paint_jobs` and names it in the faction's `paint`. The rules are in [formats/paint-jobs.md](formats/paint-jobs.md),
"Shipped jobs". No real job is shipped and no real faction is repainted.

- **Where a faction flies.** Every reader of `paint.pattern` is in `Opposition.cs`: the target faction's enemies, third parties and
  aces. Each flight now asks for its own airframe. The gang's cargo hull takes only a faction's colours and decals.
- **Ids.** Shipped jobs and the player's are two lists. A faction looks in the first alone, the hangar in the second alone. An
  original pattern's name always means the pattern.
- **One field.** Assign replaces the bytes of that faction's `paint`, or adds it as the row's last line. Putting the old paint back gives
  the old file for each of the nineteen rows, with both line ends.
- **What ships.** The finished layers without the sources of placed items. The author's own job in `Mods/Paint` stays the one to
  paint on.
- **Source checkout.** `ShippedPaint.In`: not an exported game, the faction table is there, and the folder is in a git working tree.
- **The page's pictures.** Assign draws each covered plane four times, in black and with each colour white, and writes them as the
  paint screen's own art is built. The page puts its colours on live. Against the plane drawn in three other colours the result is off by
  1.7 of 255 on average. They lie in `.scratch/paint-previews`, which git ignores. Without them the page shows the base pattern with
  a "No picture" badge.
- **The page's save.** It wrote a second `paint` into a row of a table with Windows line ends, which is how a Windows checkout has it.
  It keeps the file's own line ends now.
- **No original art.** Assign refuses a job that shows an original skin, `CheckPaintJobs.ps1` checks the files before each commit, and a
  unit test checks the committed jobs. ⚠ A copy that was resized or recoloured first passes, so a person looks at each job.

**For later items.** E15 takes `PaintDialogs.Faction`, which knows no file. `PaintJobs.Shipped` is the one list a faction's paint looks in,
so a player's repaint needs its own answer there. The painter cannot open a shipped job, and it removes no assignment; the page does
the second.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C11, D13, E14 and E15 in it: 11177 units, 621 engine
suites, 13 goldens identical. The release tier was not run. ⚠ It took 405 s beside other sessions' builds, so the five-minute limit is
still to be shown on a quiet machine.

**Original approach (kept for reference).**

**Goal.** In a source checkout the painter saves a job into CSVM's shipped data and assigns it to a
faction, whose planes fly it. The faction page lists it as a pattern.

**Evidence (confidence: lead-only).** A faction's look is its `paint` field in
`CSVM/data/career_factions.json` (`pattern`, `colors`, `decals`), edited by
`scripts/livery-editor.html` ([livery-editor.md](guides/livery-editor.md)). A plane the pattern lacks
already falls back to Fortune through `PaintScheme.WhereMissing`.

**Approach.** Shipped jobs live in a data folder beside the factions file and load through A2's reader.
`pattern` names a job by id. The painter's Assign writes that one field and leaves the rest of the file
alone. The page reads the job folder for its list and the job's default colours. Its previews use the
original's flat art, so a new job needs another picture. The painter renders one on Assign.

**Model recommendation.** Medium.

**Verify.** A synthetic faction with a synthetic job flies it on a covered plane and Fortune on another.
The content gate passes on a commit that adds a shipped job. The page saves and reloads the assignment.

**⚠ Traps.** Only the painter's own work may be committed (the repository's hard rule). Check that a
shipped job's images hold no original texels before the first one lands. Godot must not import the
images; other shipped art uses the `.png.bin` name for this.

## E15 ☑ A player's faction repaint as a mod

**Landed.** The job list's Assign button writes the picked faction into the player's own job, and that faction flies the job in this
player's career. What a player sees is in [plane-painter.md](plane-painter.md), "Factions", and the field in
[formats/paint-jobs.md](formats/paint-jobs.md#a-faction).

- **The field.** `factions` in `job.json`, by faction id, each with optional `colors` and `decals`. Assign writes an empty entry, so the
  faction follows the job's own colours. An unknown id is kept and does nothing: the reader does not know the table, and a save
  must not lose it.
- **At flight time.** `Factions.PaintOf` answers per plane, on the machine that builds it. `Factions.Shipped` and its file never change. It
  builds its own `FactionPaint` with the job's id from `PaintJobs.Current`, so equal ids in the two lists never clash.
- **A plane the job lacks** keeps the faction's shipped paint or its militia's. Fortune, which a shipped job falls back to, is the
  player's own gang's pattern.
- **Two jobs for one faction.** The last in id order wins whole, with a warning in the log. Assign takes the faction from the other jobs,
  so only copied-in jobs can clash.
- **Source checkout.** One dialog with Save In: My Mods first, Game Data second. An installed game has no such row. Clear is for the
  player's own job.
- **Co-op.** A host sends a livery name and a target faction's id, never paint. `net-coop-faction-repaint` flies a host and a guest with
  different repaints, and each sees its own. A job sent to other players loses the field, and a received one that has it is refused.
- **The cargo airship** takes the repaint's colours and logo. Its model is now rebuilt when those change and not only when its owner does.

**For later items.** G17's layout record goes into the reader as this field did. H19's guide needs the two forms of Assign. Any new
reader of a faction's look asks `Factions.PaintOf` and not `Faction.Paint`.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C11, D13, E14 and E15 in it: 11177 units, 621 engine
suites, 13 goldens identical. The release tier was not run. ⚠ It took 405 s beside other sessions' builds, so the five-minute limit is
still to be shown on a quiet machine.

**Original approach (kept for reference).**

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

## F16 ☑ Send, cache and gate paint jobs

**Landed.** In a lobby game whose host ticks Allow Custom Paint, every player sees the others' paint jobs, and each job crosses
each link once. The messages and limits are in [org/multiplayer-messages.md](org/multiplayer-messages.md), the cache in
[formats/paint-jobs.md](formats/paint-jobs.md).

- **What crosses** is the flown plane's part, named by its content hash, without the job's name or its items' sources. The receiver
  asks for it in 4 KB parts through the host, at 512 KB a second until the flight starts and 64 KB a second in flight, for all peers together.
  At the flight rate an 8 MB job takes over two minutes to one guest, and longer to several.
- **Received jobs** are checked whole, written anew and kept in `PaintCache` in the user data folder, 256 MB in all. They enter no
  list, editor or export.
- **The load screen waits for paint.** LAUNCH! works while jobs are on their way. A machine counts as loaded once every plane it draws
  wears its job, or 30 seconds after its world is built. It waits only for a job that can still come: a guest that left, a refused job, Hide
  Others' Decals and a rule that is off hold nobody. A guest is not told when its host cannot get a job, so there the 30 seconds apply, once
  for that job. A host goes on serving its guests while it waits. No message is added, and Esc leaves the wait as it leaves the start.
- **Nothing is repainted in flight.** A plane whose job is missing at the start wears Fortune in the job's colours for the round. The job goes
  on arriving and is worn from the next round, which is a new launch from the lobby. A Stunt Race's Restart keeps its planes, so a
  stand-in stays until the race returns to the lobby. A plane built before its job is there has every surface divided, so the
  repaint behind the load screen changes no mesh.
- **The waiting line** stays "Waiting for other players (n/m)". A machine without its paint is not counted in and writes it too.
- ⚠ A host gives a guest's silent transfer up after 15 seconds plus the job's size at 8 KB a second, so it can stop waiting before the 30 seconds.
- **The lobby rule** is off by default. With it on the others see a plane's job. With it off they see
  Fortune, and nothing about the job leaves its pilot's machine. That machine flies its own seats in their jobs either way, split-screen
  seats included, as it does own decals. Hide Others' Decals leaves received paint off and downloads none.
- **The plane rules have a page of their own.** Mission Options carries one Plane Settings plaque under Planes, live on every end. It
  opens Allow Custom Planes, Outlaw Components with Select..., Allow Custom Decals and Allow Custom Paint over the tab page, live on a
  host that is not Ready and greyed elsewhere. Ticks take effect at once and Back closes it. The rules, the messages, Ready and the
  launch are unchanged, and the Lives block already stood at the original's spacing.
- **A late joiner** waits in the lobby as before. It gets the rules and the jobs being flown while it waits.
- **Co-op is unchanged.** A host's job shows on the host's machine alone, and a guest is offered none.
- **Versions.** The build message is unchanged, and a host sends the new messages only to a guest that said it wants paint. An older
  build of the same version line plays on and sees stand-ins. This ships in a minor release.
- **Game messages keep their pace.** Over two real links on localhost, 40 ms added each way, a message beside a transfer lands within 0.1 ms
  of its twin on an idle link at the median, in six runs, and within 1.6 ms in 95 of 100. Transfers ran at 48 to 62 KB a second.
  ⚠ Localhost has no narrow line, so this does not show a host whose upload is slower than the flight rate.
- ⚠ The repaint holds one frame of the load screen. A small 2x job took 66 ms headless, and 438 ms on a machine busy with other work. A 4x job on
  a graphics card and a session over two machines are not measured.

**Verified.** The complete `RunTests.ps1` passes on the plan branch with C9, C9b and F16 in it: 11083 units, 614 engine suites,
13 goldens identical. The release tier was not run. No session over two machines was flown.

**Original approach (kept for reference).**

**Goal.** With the host's permission, every player sees the paint jobs the others fly, and nobody
downloads the same one twice.

**Evidence (confidence: traced for the decal route it copies, lead-only for size).** Custom decals cross
as `PlaneDecalMessage` parts of up to 60,000 bytes ahead of the plane's build, assembled by
`NetDecalInbox` (`src/Net/NetDecalMessages.cs`). The host rule is `NetPlaneRules.AllowDecals`
(`src/Net/NetPlaneMessages.cs:145`), off by default. A decal takes at most five parts. **The limit is
8 MB packed per plane** (A1): a light 4x job is about 145 KB or 3 parts, the heaviest stock one 5.1 MB or
about 90, and the limit itself 140. A job that covers every surface's own copy (A20) at 4x can exceed it. Also limit the unpacked texel count, since a smooth picture packs far
smaller than it unpacks.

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

# Wave G, more planes

## G17 ☑ HD models and plane mods with their own texture layout

**Landed.** The painter opens every plane as this machine draws it, HD packs and plane mods included, and the job flies on it. A skin
painted on a layout of its own records that layout, and on a model it does not fit the plane wears there what it would wear without
the job. The rules are in [formats/paint-jobs.md](formats/paint-jobs.md), "The layout of a skin" and "Planes drawn by a pack or a mod".

- **The record.** `layout` in a skin: 64 points of five whole numbers, about 1.5 KB. It fits at 85 % of the points within 20 cm. Over
  the stock Devastator, the prototype author's package, a second HD Devastator and the plane mod at hand the same layout gives 92
  to 100 %, another one 14 % at most.
- **Corrected: no hash.** It differs on nearly every skin a pack touched, and the comparison takes tens of milliseconds, 290 at worst.
- **Corrected: not always Fortune.** The stand-in is whatever a missing job leaves in that place: the hangar build's pattern, the
  faction's own paint, the sender's pattern. Fortune is it in the editor, the lab and by `--paint=job:`.
- **Corrected: `.BM` precedence was only half of it.** The scene builder sent only materials with an original's name through the
  painter, so a pack's own names stayed unpainted, also under the pack's own mask. They go through it now on airframes.
- **Parts.** A pack's face takes the part of the nearest stock face. `PaintParts` took 31 s on the package's 19,000 faces, so a mod
  past 4000 faces is one part.
- **Surfaces.** A layout of its own is divided by the stock rules over its own triangles. Their names say nothing about the stock
  plane's. `SkinSurfaces` finds pairs through a grid now, and the names of the stock planes are unchanged.
- **Shipped jobs** may hold no `layout`. No check knows a pack's pictures, so one pasted onto an original's layout passes.
- **An older build** refuses the job by the key's name. Its own copy is listed as left out, a received one shows as the stand-in.

**For later items.** H19's guide should say that one job holds one paint per texture, so the original and a pack need a job each, and
that a pack's author keeps names and UVs between versions. Its checks need the look of the package's Devastator after the pack is gone:
the wing is Fortune, and the wing's edge keeps its paint, since that small skin has the original's layout.

**Verified.** Complete battery on c592303b4: PASS, 11194 units (6 skipped), 622 engine suites (5 skipped), 13 goldens identical. A real pack in flight, and export and Edit Outside on a real pack, are checks at the controls.

**Original approach (kept for reference).**

**Goal.** The painter opens an HD model or plane mod whose textures are laid out differently, and the
job flies on it.

**Evidence (confidence: lead-only).** `AirframeLivery.Mask` accepts a full `.BM` under any material
name, so zones, free paint and surface can all reach such a model. Its order of precedence is in
[model-packs.md](formats/model-packs.md), "Liveries".

**Approach.** The job records, for each skin, which layout it was painted for: the stock one or a pack's. A1
shows one pack mixing both, and a UV hash that changes even where the layout is kept. So store a coarse
table of texel to position per skin, compare by distance, and use the hash only as a quick exact match. A
skin whose layout does not fit wears Fortune. The base is the pack's own `.BM` or mask for
that pattern, else the model's own texture as a blank start. Do not store the pack's pixels in the job,
for the same reason as the original's.

**Model recommendation.** High.

**Verify.** The prototype author's Devastator package (`Z:\CSVM\tmp\Devastator-v10-CSVM-Testpaket`)
opens with its own layout, takes paint and flies it. With the package removed the plane wears Fortune.
A plane mod does the same.

**⚠ Traps.** In multiplayer the other machine may run another model of the same plane. The layout check
decides there too. A player can install a new version of a pack with changed UVs.

## G18 ❌ Separate left and right textures

**Superseded by A20.** A1 showed that separate sides free most fuselages and fins but not the wings, whose
texels repeat on the tail, on control surfaces and on both faces of one wing. A20 gives each surface its own
copy instead.

---

# Wave H, close

## H19 ◐ Guide, at-the-controls checks, close

**Landed.** Players have a guide, [guides/plane-painter.md](guides/plane-painter.md), linked from the README, the readmes of the
Windows and Linux downloads, PROJECT_CONTEXT.md and `docs/cli.md`. The developer's part, a faction's paint in the game's own
data, is in [guides/livery-editor.md](guides/livery-editor.md), "Shipping a paint job for a faction". `docs/cli.md` already
described `--paint-editor` and `--paint=job:` as the code has them and gained only the link.

**Open.**

- The checks at the controls. The list is one run in order, handed to the user outside the repository.
- The credit in the release notes. The notes of v0.9.0 belong to a published release and no later draft exists. The guide and the
  README's Credits carry it already. For the notes: "The plane painter began with p3r3gr1ne, who had the idea and built the prototype."
- `docs/plane-painter.md` and this plan go when the checks are done.

**What has to move before `docs/plane-painter.md` goes.** The guide holds what a player needs and leaves out the exact rules. These
are nowhere else in full:

| Section | To |
|---|---|
| "Placed items": one part, All Parts, letters kept for a machine without the font, limits | `formats/paint-jobs.md`, "The editor's items", as far as it lacks them |
| "Polygon tool" and "Detail brushes": how the cut stays with an item, the smallest mark, what lies over what | `docs/architecture/UI.md`, at the painter's entries |
| "Shared areas" and "One rule for both views" | The same |
| "Other paint programs": paint on both sides, undo, a save for a plane that is not open, when the folder is swept | `formats/paint-jobs.md`, "Layers edited in another program" |
| "Planes": what lies under the paint, the stand-in, parts of a large mod | `formats/paint-jobs.md`, "Planes drawn by a pack or a mod", as far as it lacks them |
| "Where a player's repaint shows" | `formats/paint-jobs.md`, "A faction" |
| "Multiplayer" | Nothing. `org/multiplayer-messages.md` has it. |

**Links that change then.** `docs/architecture/Mech3.md`, the `PaintOutside.cs` entry, to `formats/paint-jobs.md`. PROJECT_CONTEXT.md's
"Current status" loses both links and keeps the guide. The comments under `analysis/plane-painter/` that name this plan lose the name.

**Corrected: undo.** `docs/plane-painter.md` gives undo and redo as working on everything. The three default colours, an added plane and
the job list's actions have none, and opening another plane ends the history. The guide says so.

**Corrected: messages and labels.** The limit of 50 items has its own message. Paint Jobs lists the jobs that did not load, grey and
with the reason. The reasons a player meets in normal use are in the text tables. Those of a broken `job.json` and of the system stay English.
Edit Outside says "Files to edit: ...". The text of Hide Others' Decals names the paint jobs. Its label stays, since "Hide Others' Decals
and Paint" runs over its row. German has Rückgängig, Wiederholen and Wieder gemeinsam. Japanese has one form of "could not be read".

**Verified.** Complete battery on 5aabd00f8: PASS in 280 s, 11194 units (6 skipped), 622 engine suites (5 skipped), 13 goldens identical. The checks at the controls are open.

**Original approach (kept for reference).**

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
