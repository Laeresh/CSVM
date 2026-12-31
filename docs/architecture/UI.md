# UI

The menu screens and splitscreen rig, the in-flight pause and results boards, plus the interactive debug labs. Six sub-namespaces, one folder each, beside the `UI.Menu` presentation tree (`docs/menu-presentations.md`), and one page for all of them: `UI.Boards` (the widget library every screen draws with: the composed board, its view, fit and palette, the board menu and the seat input it polls, the splitscreen rig and the canvas-layer order), `UI.Campaign` (the campaign pages, their flow and the scrapbook), `UI.Screens` (the seat input, boot, cinema, load, pause, results and wrap-up boards), `UI.Hangar` (the plane-picking tables and the hangar's shared readings), `UI.Overlays` (the debug and HUD overlays) and `UI.Labs` (the inspection labs). Nothing else in `UI` names `Labs`, `Hangar` names only `Boards` and the shared `UI.Menu` (`CSVM.Tests/FamilyOrderTests.cs` holds these rules), and `Campaign`, `Screens`, `Overlays` and `Labs` are built from `Boards`. Every lab has a scripted `--debug-*` twin so a finding can be reproduced headlessly; see `docs/cli.md`. The module index in `docs/architecture.md` groups the entries by sub-namespace.

One `## src/...` entry per module, body at most 8 lines, 12 for the highest-traffic modules.

Traps do not live here; the rule is in `docs/architecture.md`.

## src/UI/Menu/InstantActionPresets.cs
The original's Instant Action Table of Contents applied to the setup screen. The 19 preset rows are
`Mech3.InstantAction.Presets`; `Resolve` finds each row's dropdown indices in `InstantActionFeature`'s
rosters, every presentation's single source of order, and fills an unused wave slot with the decoded
sentinel substitution. Presets fly stock airframes, so nothing here waits on the hangar.

## src/UI/Hangar/PlanePickerRoster.cs
The picker roster rule behind every human plane pick, engine-free so it tests without a menu
instance: `Build(stock, customs)` lists the stock rows in their given order, then one row per saved
`CustomPlaneDef` in the store's name-sorted order, each carrying its store name and its airframe's
stock node off `Flight/Hangar/StockAirframes.cs` (a build on a loaded mod airframe the mod's id,
`CustomPlaneDef.FlownNode`), skipping a campaign plane nobody has exported.
`IndexOf` is the after-build auto-select's case-blind lookup. Deliberately not `Session.Roster.HumanFieldPlanes`, which answers "which plane does player N
fly" off a `SessionSpec`: this is the menu-side list, that one the session-side read. Tests:
`CSVM.Tests/PlanePickerRosterTests.cs`.

## src/UI/Hangar/PlaneNameTables.cs
The two word lists the PLANENAME screen composes a name from, and the roll across them. Authored
fiction rather than a decode, which is why it is code and not a data table: there is no original
table to diff against, and an unreadable file would leave a pad with no name to offer. Every
adjective is meant to read against every noun, so the pair needs no compatibility table.

## src/UI/Hangar/PlaneFit.cs
What one campaign aircraft is carrying: the four gun slots, barrels by calibre, hardpoint count,
armour units and engine id. Resolved from its hangar build where it has one and from the stock fit
where it does not, which is the case for the profile-seeded starters and every granted reward
aircraft. Engine-free, so the screens that print it test off engine. The caller resolves the build,
never this class. The wallet and the award templates: [../org/hangar.md](../org/hangar.md).

## src/UI/Hangar/PlaneRatings.cs
The four ratings the plane selection screen prints beside an aircraft, each a 0-to-4 index into
langui 501-505, Poor to Excellent. All four are the original's own integer arithmetic over one plane
record and its airframe's stat row: the engine's power for speed, the armour units, the agility stat
and what the armament weighs for offense. The four formulas and the aircraft they reproduce:
[../org/hangar.md](../org/hangar.md), "The four rating words".

## src/UI/Hangar/HangarArt.cs
One picture a page asks its board to draw: a decoded TGA (blueprint, icon, paint preview) and the
caption under it. The page decodes and the board owns the one Godot texture; the campaign pages
(Campaign/Campaign*Page.cs) return it from their Art and RowArt.

## src/UI/Hangar/DecalFolder.cs
The player's own decal pictures: the PNG and JPG files in `<dataRoot>/Mods/Decals` (`--decals=`), read once by
name, each scaled so its longer side is 256 and centred on a transparent 256x256 RGBA8 square. A file that does not decode is skipped
with a warning. The hangar's decal picker (`Menu/Original/OriginalHangarScreen.cs`) and the career's (`Menu/Original/CareerDecalGrid.cs`)
list them after the fifty stock decals by `Count`, `At` and `ItemOf`; picking one stores its pixels on the plane. `--det` and test runs read no folder
unless `--decals=` names one. Tests: the `net-custom-planes` suite paints them; the picker is posed by
`--menu=plane-paint:decals --decals=<folder>`.

## src/UI/Hangar/HangarPreviewPose.cs
What the hangar's live 3D plane picture shows under Enhanced, engine-free: the airframe or plane mod, the two
hardpoint counts and the paint, as a value record the hub composes off its scratch build
(`Menu/Original/OriginalHangarScreen.cs`'s `Preview`). `FocusFor` names the part an edit swings
the camera to: the side of the model the opened or shut pylon hangs on, or the decal's area. The stage that draws
it is `HangarPreviewStage.cs`. Tests: `CSVM.Tests/HangarPreviewTests.cs`.

## The rules the plane painter keeps
The players' guide is [../guides/plane-painter.md](../guides/plane-painter.md). These are the exact rules behind it. What a job stores is in
[../formats/paint-jobs.md](../formats/paint-jobs.md).

**Views.** A small compass in the corner of the 3D view names the plane's six sides and turns with the camera. A click on a
label looks straight at that side, with the whole plane in view.

| | Rule |
|---|---|
| Perspective | Next to none on a side, so a circle stays round and text keeps its proportions. Turning the plane away brings the usual perspective back at the same size. |
| Up | From above and from below the nose is up, so text across the wings is upright, its top at the leading edge. Text along the fuselage is placed from the left or the right, or turned a quarter. |
| Keys | Number pad 1 front, 3 right, 7 top. With Ctrl the opposite side: back, left, bottom. |
| While the mouse holds the plane | A stroke or a drag of an item goes on in the view it began in. |

**Placed items.** What the line, rectangle and ellipse tools draw stays picked as an item, with handles to move, turn and
resize it. A press outside its frame, Enter or Escape lets it go, and the press then does what the tool does. While an item
is picked, the tool bar's values, the colours and Linked Places change that item. The list under the tools picks it again
later. An image comes from the Image button, a file dropped on the window or Ctrl+V, a text from the Text button.

| | Rule |
|---|---|
| View | An item on the plane keeps the view it was placed through, and its handles work from other views too. One on the flat view keeps its place on that texture. |
| Resize | A corner changes width and height on their own. With Shift held the item keeps the proportions it had when the drag began, and Shift can be pressed or let go at any moment of the drag. A line's ends move freely. A stretched text keeps its stretch when its words or font change. |
| Mirror | A corner dragged past the opposite side turns the item over that way, and back again. Flip Horizontal and Flip Vertical (⇄ and ⇅) do it about the item's middle. What a polygon cut off stays where it is on the plane. |
| One part | An image or a text on the plane covers only the part under its middle: the body, one wing, one fin. It is drawn there as if the other parts were not in the way, so a name on the body is whole from another side too. With the middle beside the plane it takes the nearest part inside its frame. |
| All Parts | The switch lets a picked image or text cover everything in view. Lines, rectangles and ellipses always do. |
| Image | Its own colours on Free Paint. On a colour zone, light or dark, its opacity alone, as a stencil. |
| Text | In the picked colour, zone, light or dark. The job keeps the drawn letters, so a machine without the font shows and moves them. |
| Fonts | Libre Baskerville and Open Sans, both shipped with the game. A letter that neither has, as in Japanese, is drawn in a font of the player's system. |
| Flatten | Changes no texel. Items of the same layer that it lies on are flattened with it. |
| Limits | 50 items a plane. A picture file up to 64 MB and 64 million pixels, kept at 2048 pixels on its longest side. |

**Polygon tool.** The player clicks points on the plane to outline an area and drags them until it fits.
The outline covers every surface visible inside it, across textures, so one stripe can run from the
fuselage onto the wing. White and dark stripes show that area on both views. It follows the view at every moment, so a turn of
the plane changes what lies inside.

| | Rule |
|---|---|
| Close | Enter, or a click on the first point, which is the larger one. The points can still be dragged. |
| Take back | Backspace or Ctrl+Z removes the last point while the outline is open. Once it is closed, Backspace opens it again and Ctrl+Z is the paint's undo. Points are no undo step of the paint. |
| Clear | Escape, with any tool. A picked item is let go first. |
| Paint | Every tool stays inside the closed outline, on the flat view too. Enter, with any tool, and Fill fill all of it, whatever its colours. On the flat view it fills the share of the texture shown. |
| Items | A new item is cut to the outline, and an image or a text comes in at its size with All Parts on. The cut stays on the plane when the item moves, so a picture can be shifted inside it. It stays with the item once the outline is cleared. |
| Flat view | Shows the area and sets no points. |

**Hiding parts.** Hide Part (H) takes the part under a click out of the 3D view: the body, one wing, one fin, with its control
surfaces, decals, guns and lights, and a propeller with its engine or body. Only This Part (K) leaves the clicked one alone. Stripes mark the
part under the mouse. Show All brings everything back. The three buttons stand in the 3D view's corner, and are grey on a plane mod that is
all one part.

| | Rule |
|---|---|
| Paint | Nothing on the 3D view meets a hidden part, and what lies behind it can be seen and painted. The last part cannot be hidden. |
| Shared texels | With Linked Places on, paint also reaches hidden places. With it off, a hidden part takes paint only where one surface shows the same texels on a visible part too, since those are one texel. |
| How long | Until Show All, another plane or the editor's end. It is no undo step and is not in the job. Undo and redo of paint reach hidden parts. |
| Flat view, Edit Outside | Always have every part. |
| Items | An item keeps to what was hidden when it was placed, so no later hiding, showing or change cuts it or lets it onto another part. An image or a text of one part that is dragged goes to the part that shows under it. |

**Detail brushes.** Rivets (N), panel lines (J) and smoothing (S) change brightness only and go into the surface layer, whatever ink is
picked. The colour zones tint them, so they take the colours of whoever flies the plane, and on dark paint they show less. Wear (W) puts
grey bare metal into the free paint, so it looks the same on every colour and stays grey in anyone's colours.

| Brush | What it paints |
|---|---|
| Rivets | Light heads with a dark rim: one by a click, or a row at even spacing. A row keeps its spacing from one texture onto the next. |
| Panel Line | A dark line with a faint light edge on its upper side. A click alone draws nothing. |
| Wear | Bare metal with fine scratches along the plane, ragged edges and a thin dark rim where the paint breaks off. A trace of what lies below shows through, more of it at a lower Strength. The pattern belongs to the place on the plane, so the same stroke always looks the same. |
| Smooth | One even brightness, the average around the place where the stroke began. A new stroke takes a new one. |

| | Rule |
|---|---|
| Size and spacing | Centimetres on the plane, the same at 1x, 2x and 4x and in both views. Each brush keeps its own size, and `[` and `]` change it. |
| Straight | Rivets and panel lines run straight from press to release, and Escape drops them. With the switch off they follow the mouse. |
| Smallest mark | One texel: on the Devastator 2 cm at 1x and 5 mm at 4x, on the Balmoral 6 cm and 15 mm. |
| Wear's detail | Flakes, scratches and rim have one size in centimetres on the whole plane, and its finest detail follows the plane's textures as a whole. So a wing's edge looks like the wing, and wear is softer at 1x than at 4x, and on the Balmoral than on the Devastator. |
| Free paint | Lies above the surface layer, so it hides rivets, panel lines and smoothing. Worn metal does too: they show on it only faintly, whichever came first. Wear covers free paint and the original's artwork. |
| Erasing | The eraser (E) picked right after one of these brushes takes the marks of that brush off, since the ink changes to its layer: Free Paint for Wear, Light for the others. ⚠ On Free Paint it also takes the free paint and the original's artwork under the metal, as it always does. |

Light and Dark are inks for the brush, the fill, shapes, texts and images, and lay down an even tone. The detail brushes make the
marks an even tone cannot.

**Shared areas.** The original planes use most texture areas in several places: left and right, both faces
of a wing, the tail and the control surfaces. In the painter, paint stays on the surface it was put on,
which gets its own copy of the texture once it is painted differently. The Linked Places switch paints every
place together, as the original does, and outlines those places under the mouse first. A `.BM` export cannot hold
separate surfaces.

**One rule for both views.** The Area list and the switch are one setting. The list names a surface in plain words
("Left Wing, Top"), or All Places, which is the switch turned on. A press on the plane picks the surface under it.

| | A stroke on the plane | The flat view shows and paints |
|---|---|---|
| Switch off | Each surface it meets, on its own copy | The surface in the list, only where the plane shows it |
| Switch on | The shared skin, in every place | The shared skin |

Paint on the shared skin also shows where a surface has paint of its own: that paint takes the new colour. Reset to
Shared drops a surface's copy as one undo step, with what placed items draw on it. An item that lies nowhere else goes too.

## src/UI/Paint/PaintEditor.cs
The paint editor's window (`--paint-editor`, or the paint tab's Edit button). It shows `PaintJobList` or the open job's
`PaintWorkbench` and decides what is open. `LetGo` asks before unsaved work is lost, and `Try` sends every refusal to
`PaintMessageBar`. Files go through `PaintJobStore`, and each change on disk reopens `PaintJobs.Current`.
An export runs on another thread (`PaintExport`), and so does shipping a job to a faction (`ShippedPaint`); Close waits for both.
The launcher stands it over the menu, whose host holds still meanwhile (`MenuHost.Held`). Leaving the tree writes the
recovery copy. No painting tool belongs in here. Suite `paint-editor`.

## src/UI/Paint/PaintWorkbench.cs
The open job's working area. It hands the `PaintSession` to `Tools`, `Skins`, `Texture`, `Plane` and `Layers`, which do
not know each other. Each change of the document goes to `Painting`, whose areas both views take on the next `Step`.
⚠ Call `Settle` before reading the document: a 3D stroke's last masks may still be on their way. `Open` picks the surface
under a press on the plane, and `Wanted` is what the flat view shows and paints, from `PaintSurfacePicker.cs`. `Point` works
out the outlines of the linked places once a frame, where the mouse moved. `ShowsTexture` is the player's switch for the
flat view, off until turned on, kept in `OptionsDef.PaintTextureView`. Suites `paint-tools`, `paint-plane-alone`, `paint-linked`.

## src/UI/Paint/PaintSurfacePicker.cs
The surface list, the linked-places switch, the reset and Edit Outside, in the right column so they work without the flat view. List and
switch are one setting. ⚠ Every tool reads `Linked` at the press, and the flat view shows `Surface`: a control that paints
by another rule can paint where the player does not see it. `NameOf` is a surface's name in the player's language.

## src/UI/Paint/PaintJobList.cs
The list page, each job with the factions that wear it, then each that did not load with its reason. It raises an event per button and changes no file; `PaintEditor` acts on them.

## src/UI/Paint/PaintHand.cs
Runs the picked tool from press to release as one step of the document. A stroke ends where the window loses the focus or
closes, and a release outside the view counts. It says in `PaintMessageBar` when the plane has no room for more paint.
It also takes the keys for tools, undo, redo, brush size, zoom and the picked item, and files dropped on the window. A text
field with the focus keeps its own keys. It holds the 3D view's `PaintPlaneHand` and the `PaintItemHand`, whose work it ends
before anything else touches the document.

## src/UI/Paint/PaintOutsideHand.cs
The Edit Outside button and what comes back. `Step` looks at the open plane's copies (`PaintOutside.cs`) four times a second on
another thread, and takes each save between two strokes through `PaintWorkbench.Turn`. `Collect` takes all of them at once, before a
save and at the end of the job, for other planes too. `Left` is a copy with a save the job does not hold, which `PaintEditor.LetGo`
asks about, and `Close` deletes the files. ⚠ A test sets `Opener` and `Root`, so no folder window opens. Suite `paint-outside`.

## src/UI/Paint/PaintItemHand.cs
Places, picks, moves and changes the items of both views. A shape tool hands it a drawn item (`Place`), `Import` and `Paste`
a picture. Each change is a `PaintStamp.Draw` in the `PaintQueue` it shares with the 3D view's strokes, then one
`PaintDocument.Place`. A drag hides the item from the skins and draws a flat ghost, so it costs no projection until the
release. Sliders and typing wait for a short rest. ⚠ `Settle` before reading the document, as for a stroke. Suite `paint-items`.

## src/UI/Paint/PaintItemFrame.cs
A picked item's handles in one view's pixels, what a point meets and what a drag makes of the `PaintPlacing`, with its
proportions kept (`locked`, Shift in `PaintItemHand.Locks`) or free. Another view
than the item's own shows it as a flat card at its place on the plane, so the handles work there too. Tests:
`CSVM.Tests/PaintItemTests.cs`.

## src/UI/Paint/PaintItemPanel.cs
The item list with its buttons for order, mirroring and copies, the All Parts switch, and a text's words and font. It raises events and changes nothing.
Suite `paint-part`.

## src/UI/Paint/PaintArt.cs
The pictures of items. ⚠ `Import` is the only way in for a picture file, and checks its sizes before it decodes. `Letters`
draws a text on the CPU from the engine's glyph pictures, in a font the game ships.

## src/UI/Paint/PaintPlaneHand.cs
`PaintHand`'s counterpart on the 3D view. A tool hands it projections, which `PaintQueue` runs, and `Step` paints what came
back. The stroke's start and end wait in the same queue, so a late mask still falls inside its undo step. The plane stands
still from press to release (`PaintPlaneView.Held`). A `PaintPartTool` gets its press alone, with no stroke and without
opening the area under it. Suites `paint-plane`, `paint-plane-flown`.

## src/UI/Paint/PaintQueue.cs
Projections one at a time on another thread, and the document's own steps between them, taken in order by the thread that
owns the document. `Finish` waits. It gives up a projection that does not end, so the window cannot hang on one. Tests:
`CSVM.Tests/PaintPlaneToolTests.cs`, with the tools over a plane of two textures.

## src/UI/Paint/PaintTool.cs
`PaintTool` and the tools. On the flat view a tool gets texel points and changes the document. On the 3D view it gets
points of the view and a `PaintAim`, which takes projections. `PaintAim.Radius` turns the brush's size into metres.
`Options` names the `PaintPen` values it uses and `Draw` shows what a release would paint. A new tool is a class handed to
`PaintToolBar.Add`, and works on both views. A shape tool paints nothing: it hands its shape to `Place` as an item.
`PaintAim.Stroke` gathers the moves that come while a projection runs into the next one, so a wide brush keeps up with the mouse.

## src/UI/Paint/PaintPartTool.cs
Hide Part and Only This Part, two of one class. A click hands its point to the view, and the part under the mouse shows in stripes.
Their buttons and Show All stand in `PaintPlaneView.Corner`, where `PaintWorkbench` puts them and greys them out. Suite `paint-hide`.

## src/UI/Paint/PaintDetailTool.cs
The four tools over `PaintDetail.cs`. Both views project through the plane, so the flat view's strokes are in metres too. A
straight one is held until the release. Wear paints the free paint and the others the surface layer, at a size of their own,
through `PaintTool.Brush` and `Cursor`. `PaintToolBar.Pick` hands that layer to an eraser picked next. Suite `paint-detail`.

## src/UI/Paint/PaintSelection.cs
The outline the player sets with `PaintPolygonTool`, as points in the plane's frame, so they stay when it turns. `Clip` is a closed
one as it stands in a view. `PaintPlaneHand` cuts every projection to it, `PaintHand` every flat stroke, and
`PaintItemHand.Place` every new item. Enter fills a closed one (`PaintPlaneHand.Fill`). The hatching on the plane asks for a point every 3 pixels on another thread, the flat
view's takes the exact masks once the outline rests. Suite `paint-polygon`.

## src/UI/Paint/PaintPen.cs
What every tool paints with, engine-free. `Brush` makes the document's brush of it, and `On` and `Take` carry the values to
and from a picked item. Tests:
`CSVM.Tests/PaintFlatViewTests.cs`, for `PaintFraming.cs` and `PaintViews.cs` too.

## src/UI/Paint/PaintToolBar.cs
Undo, redo, a button per tool in the order of `Add`, which can also put one elsewhere, and the controls of the picked tool's `Options`, or the picked item's (`Item`).

## src/UI/Paint/PaintSkinList.cs
The open plane's shared textures by name. `Picked` is the player's pick, and `Pick` sets one without raising it.

## src/UI/Paint/PaintTextureView.cs
The flat view over a `PaintPicture`: the wheel zooms about the mouse, the middle or right button pans. It raises the left
button as texel points and paints nothing. `Drawing` lets a tool draw over the picture. `Refresh` takes a changed area.
`Shade` darkens what the shown surface does not hold, and `Mark` rings the place the mouse on the plane points at.

## src/UI/Paint/PaintFraming.cs
Zoom and place of the flat view's picture, engine-free. The texel under the mouse stays there through a zoom.

## src/UI/Paint/PaintViews.cs
The four views. Each is a `PaintBitmap` that shares the skin's texels, so `PlanePainter` tints them all by its one formula.

## src/UI/Paint/PaintPlaneView.cs
The 3D view over a `HangarPreviewStage` of its own, whose `Livery` is the open document's finished skins and copies.
The middle or right button and the arrow keys turn it, the wheel zooms about the mouse, and the left button comes out as
events. `Take` notes changed areas, which `Step` sends to the plane's textures once a frame, during a stroke up to a limit of texels. `Ring` is the brush's edge on
the surface. `HidePart`, `ShowPart` and `ShowParts` say which parts stand there: `Faces` is the plane without the hidden ones, for every tool, and `Whole` the one for the flat view. `Outline` takes lines on the plane, drawn faint where the plane hides them. `Skins` lists a plane's textures, their sizes
and surfaces for `PaintSession`. `Faces` is the `PaintedPlane`, made on
another thread. `Look` turns to a side, and does nothing while the mouse holds the plane.

## src/UI/Paint/PaintOverview.cs
The view behind the top row's All Planes, which `PaintWorkbench.ShowAll` puts in place of the open plane and its tools. It wears a
`PaintSession.Snapshot` through a `PaintJobs.Over` list, so unsaved work shows. A plane's picture is a `PaintPlates`: a colour
only tints the masks, even while it is being picked, and a decal or new paint draws the plane again. The pictures come one a frame, and a plane
whose paint did not change keeps its own. Suite `paint-recolour`.

## src/UI/Paint/PaintPlaneShots.cs
Takes the pictures of `PaintOverview` and `PaintPagePictures` on a `HangarPreviewStage` of its own. Seen straight from a side it
fits the meshes' boxes (`HangarPreviewStage.FitsBoxes`). ⚠ Reading their vertices waits for the graphics card at each mesh, up to
half a second a plane.

## src/UI/Paint/PaintGizmo.cs
The labels of the plane's six sides in the 3D view's corner, over everything else there. They follow
`HangarPreviewCamera.Axes`, and one that would lie over a nearer one steps aside. The control keeps every press on its
disc, so nothing is painted under it. `SideOf` is the number pad's key for a side, which `PaintHand` asks. Suite `paint-sides`.

## src/UI/Paint/PaintLayerPanel.cs
The right column: a colour picker per default colour, a button per decal, what the brush paints, the free paint's colour, `PaintSurfacePicker.cs`,
the switch for the flat view (`Texture`) and what only that view needs, which goes with it.
A hex text of 1, 2, 5 or 7 digits, which the engine's picker reads as another colour, leaves the colour as it was.

## src/UI/Paint/PaintMessageBar.cs
The refusal at the window's foot, or where an export or the files of Edit Outside went. The next step that works clears it.

## src/UI/Paint/PaintDialogs.cs
One dialog at a time, embedded in the game's window: `Ask`, `Name`, `Start` for a new job or more planes, whose
All Planes stands for each one that has the pattern, `Decal`, `Show` around a `PaintHullForm`, and `Export` around a `PaintExportForm`. `Faction` asks which of the factions it is given wears a job, in
the first of its `PaintAssignTo` places or, where there are several, the one picked.

## src/UI/Paint/PaintPagePictures.cs
Draws each plane a shipped job covers through `PaintPlaneShots`, one plane a `Step`, into `ShippedPaint.Pictures` for
`scripts/livery-editor.html`. ⚠ The pictures hold original art and stay in a folder git ignores. Suite `paint-assign`.

## src/UI/Paint/PaintPlates.cs
Four pictures of a plane, in black and with each colour white, as the paint screen's own art is built: a mask for each colour and
a plate. The page then puts any colours on. Tests: `CSVM.Tests/ShippedPaintTests.cs`.

## src/UI/Paint/PaintExportForm.cs
The export dialog's fields: plane or all, kind, pattern, folder, and the surface copies a pack leaves out. It offers the
patterns every picked plane has in the hangar. The folder comes from the system's own window (`Picker`). `PaintEditor` writes.
Suite `paint-export`.

## src/UI/Paint/PaintHullForm.cs
A zeppelin of a picked class in the open job's colours and logo, worn by a picked faction as `Factions.PaintOf` gives it once the
job is assigned. The hull comes from `CargoHull.Stand` and turns under a `Still` `HangarPreviewCamera`, lit by
`HangarPreviewStage.Light`. Suite `paint-recolour`.

## src/UI/Paint/PaintLook.cs
The theme, its type and margins scaled from 1280x720. `ScaleFor` gives 3 at 3840x2160.

## src/UI/Hangar/HangarPreviewCamera.cs
The live picture's orbit, engine-free: the turntable, a focus swing that holds and then eases back
into the turn, and a drag or stick orbit that does the same after an idle. `Aim` is where each
`HangarPreviewFocus` looks from. A `Still` one, the paint editor's, stands where `Fit` shows every vertex from its
angle, and `ZoomAt` brings it nearer to a place that stays put. Its `Look` swings to a `HangarPreviewSide` and narrows
the `Lens` to a twentieth from twenty times as far, so a side shows next to no perspective. `Orbit` eases the lens back.
⚠ Its zoom is kept in the normal lens's metres, so a change of lens keeps the size. Tests: `CSVM.Tests/HangarPreviewTests.cs`.

## src/UI/Hangar/HangarPreviewStage.cs
The Godot half of the live picture: a transparent `SubViewport` with its own world, the plane built
through `PlaneBuilder` (so the HD model pack applies), the HE rockets hung through
`ProjectilePool.PylonScene` on the pylons `CustomPlaneBuild.OpenPylons` opens, the paint through
`PlaneBuilder.Repaint`, and two white lights riding the camera over the flight materials as built.
From the hangar's name screen on, or the hub's where an Edit opens it, it warms each unwarmed stock airframe,
one a step, too small to see, under a blank board with the load screen's propeller, so no pick compiles a shader (#407).
`Menu/Original/OriginalPresentation.cs` builds it while a new build's name screen or the hub shows under Enhanced, or in either mode for a
plane in a paint job, which has no 2D art (the paint editor's own one follows strokes through `Follow`), and hands its texture to `Boards/ComposedBoardView.cs` as a `BoardArtLibrary.Live` picture. `Parts` (C1's skins and the HE rocket) and `HangRockets` are shared with `HangarBlueprint.cs`, which builds the same plane.

## src/UI/Hangar/HangarBlueprint.cs
The refit blueprint's top view, in either graphics mode. A page asks `For` a `HangarPreviewPose` while it composes, and
`OriginalPresentation` renders the last pose asked on its next frame (`RenderWanted`, under its layer) and recomposes on
`TakeLanded`. Pictures are held by the pose with its paint cleared, so a repaint keeps the picture already drawn rather
than showing for a frame the condition report `CareerRefitBlueprint` draws while a picture is missing. The plane is built as `HangarPreviewStage` builds it, rockets included, unpainted, in a private
`SubViewport` under an orthographic camera straight above (nose up), framed round its meshes and markers. A data pass
(view-space facing and depth, unshaded, no MSAA) reads back at twice the picture's size (`PassScale`), and `Edges` turns it into lines two picture pixels wide, white on a clear ground, shrunk to the picture with each pixel's alpha the share it covers, which smooths them. `Blueprint` holds the picture, its `BlueprintView`, the markers, the mesh bounds and the engines;
`Blueprint.Pins` puts the engines, each gun slot's firepoint pair, each wing's pylons and the armour spots through the
view. Headless, or a read-back with no cover, gets no picture after three tries. `Draw`, the viewport, data pass and read-back, is shared with `ZeppelinBlueprint.cs`. Tests: `CSVM.Tests/HangarBlueprintTests.cs`; the `career-blueprint` suite.

## src/UI/Hangar/ZeppelinBlueprint.cs
A zeppelin class's side view for the logbook's Zeppelin tab, asked `For` by class name and rendered and landed as
`HangarBlueprint`'s pose is (`RenderWanted`, `TakeLanded`). The class's generated model is read bare (`GeneratedModels.Builder.AddNamed`), so the part kit stands on its mounts; its logo panels, wires and the `mid`, `mid_deck` and `far` stand-ins are hidden, leaving the near model the rigger shows up close. It is drawn by `HangarBlueprint.Draw` from its right side, nose right. `Modules` stretches the generic cutaway's compartments (`Compartments`, the logbook scene's) over the box of the `envelope` parts and keeps them where the model covers; `ZeppelinSchematic` paints them as the cutaway's washes (`Cells`) or one module's highlight (`Highlight`). `CareerZeppelinSpread` lays it over the cutaway's ship on plain paper cut from the refit blueprint: the gang's class, or with the hull picked the focused class row's. Headless it gets no picture and the spread keeps the cutaway and its highlight frames.

## src/UI/Hangar/ModPlaneArt.cs
Each plane mod's menu pictures, by node: the portrait (`plane.json`'s image, else a three-quarter
render in the mod's own paint) and black plan and head-on silhouettes. `Bind` takes the portrait and
the renders cached under Godot's user folder (`mod_art/<id>_<hash>_<view>.png`); `RenderPending`
builds the grafted airframe once in a private viewport for what the cache lacks, and `TakeLanded`
lets `OriginalPresentation` recompose. `Picture` fits one into a slot's box, null keeping the parent's
art; the hangar, the seat picker and Instant Action's Weapon Loadout ask it. Rules:
[../formats/mod-planes.md](../formats/mod-planes.md), "Menu art".

## src/UI/Campaign/CampaignFlow.cs
The campaign screen graph as one engine-free flow over the shared `CampaignFeature`
(`Menu/CampaignFeature.cs`): the feature owns the profile, the seated player and every write into
the store; a page owns its rows and its navigation; `Menu/Original/OriginalCampaignScreen.cs`
hosts the flow and owns the drawing. Screens are a stack rather than a fixed
order, since the campaign's navigation is a graph, and `Registry` maps a `CampaignScreen` to its
page factory. A page contributes pictures, strokes and captions and names which authored button
each row presses; `CampaignBoards` supplies the geometry through `Layout`, which is the
flow's alone. `Modal` and `Message` are the dialog and the refusal band every screen shares; `OpenCabin` is every door onto the cabin, RETURN TO CABIN and the back press included, and `OpenScrapbookAfterMission` the mission end's door onto the book, each playing one of the feature's two cinemas through `Film`, the span (`Video/CinemaHandoff.cs`) a polling presentation reads before it applies a frame. The cursor walks past a row its page refuses (`Focusable`), which is how ammo selection's fieldless slots are skipped, and every cursor move closes each open drop-down but the focused row's, so a pointer that moves the focus leaves no list standing.

## src/UI/Menu/CampaignFlightField.cs
Owns a campaign sortie's humans as part of the shared `CampaignFeature` (`Feature.Field`, in
`CSVM.UI.Menu` so every screen walks the same field): joined count, the flight check showing,
and each guest's aeroplane. Player 0 keeps the seated profile's aircraft; each later player picks
from session-scoped copies of the hangar's planes and a stock Devastator record (`StockChoice`), so
nothing a guest flies is the profile's own record. `Holder` and `HolderOf` name the seat flying a
plane, by `Session/Campaign/CoopPlanePool.cs`'s rule, and `Choose` refuses a held one. A guest with
no pick of its own opens on the first free plane; at a network guest's machine the field is its further players, picking from the host's hangar. `Advance`/`Retreat`/`Rewind` walk one reused flight-check page through the field, and
the seated player's first FLY MISSION latches `Locked`.

## src/UI/Campaign/Campaign*Page.cs
The ten campaign screens, one file each, every one an `ICampaignPage` over `CampaignFlow`: the
player roster with its name field and confirmed delete, the cabin hub, the memento chooser its wall
opens over `Session/Campaign/CampaignMementos.cs`, the previous-missions contents list, the briefing with its
revealed map and parchment note, the flight check, ammo selection, plane selection with its ratings
and export, the scrapbook and one scrap's zoom view, whose torn mount over a photograph is the
book's sepia. Each names its own `LAYOUT.CSV` script and reads geometry through `CampaignLayout`, so
a page holds rows, detail text and its own refusals and nothing about pixels. The chrome:
[../org/campaign-board.md](../org/campaign-board.md) and [../org/debrief.md](../org/debrief.md); the scripts: [../formats/campaign-screens.md](../formats/campaign-screens.md).

## src/UI/Campaign/MissionMap.cs
The one chart drawer every screen showing a mission's map shares, engine-free: the sheet as a
cropped picture, a reveal's visible elements as pictures in placement order over two layers, its
cycling element (`Cycle`), its connector lines as strokes, and one icon placed by world position through the map's own window,
turned so its drawn nose reads against the compass: the heading, less however far that bitmap's own
art is drawn off the top of the sheet. It exists as one module because the original reaches all of
it through one control class from two dialog constructors, so the briefing, the pause screen and
the campaign load screen cannot drift apart here.
Decode: [../org/pause-screen.md](../org/pause-screen.md).

## src/UI/Campaign/AmmoSource.cs
`IAmmoSource`, the seam between `CampaignAmmoPage` and what it fits. `Fit` is the aeroplane as an
`AmmoFit`: the plane line, the node and airframe its diagrams show, and one `AmmoField` per gun group
and pylon, null where the screen draws none. A field holds the original's table rows its list offers
and the row standing. `Fit` stays the same instance until the plane or its options change, and the
page refills its lists only on a new one. `PickAmmo`, `PickOrdnance`, `Accept`, `Cancel` and `Leave`
are where a press goes. Implemented by `CampaignAmmoSource.cs` and
`Menu/Original/InstantActionAmmoSource.cs`; the career's `CareerAmmoPage` stands outside it.

## src/UI/Campaign/CampaignAmmoSource.cs
The campaign's `IAmmoSource`: the flight check's crew slot (`CampaignFlow.AmmoSlot`) as an
`OwnedPlane`, whose `Ammo` and `Ordnance` indices are edited in a working copy and written, with the
profile, only by ACCEPT LOADOUT. The rocket lists hold what `OrdnanceThreshold` unlocks at the
profile's progress. A build's fields come from its own `CustomPlaneDef`, any other plane's from its
stock `LoadoutDef`. The plane line is `CampaignFlightCheckPage.PlaneLine`.

## src/UI/Campaign/CareerSortiePages.cs
A career contract's sortie: one `CareerSortieDraft` (the campaign's pages are bound to a profile) and its ammo selection, `CareerAmmoPage`, the ammo board's fields that the logbook's armourer's chit edits. `CareerSortieDraft.Open` generates the `MissionSpec` through `CareerSorties.Generate` from the contract's world (`ChapterOf`, or a chapter a suite names), its mission readers loaded through `IA1`, which every chapter ships, and the land file, with no world. `Sides` names the employer and the target (a base defence the collectors' firm or the hunt's law through `CareerSorties.DefenceFaction`), which the briefing slip writes over `Briefing`: the prose pool's story (the employer's, or a base defence's or an ambush's), or the generated text without its objectives' lines, which the slip lists. The generated text's last line says whether the sortie lies near the mooring, with the gang's zeppelin on the map (`MissionSpec.Zeppelin`).
The briefing pins each mark through the pause screen's world window (`EscapeMap`) moved onto the whole sheet, the crop's corner at the origin (`CareerBriefingMapTests`); of the chapter's sheets it draws the one holding most marks. An air race generates no mission, so its course's start and gates (`CareerSortieDraft.Course`, read from the shipped courses) stand in for the marks, choosing the sheet and centring the window. Over the contract's generated world (`Contract.Generated`) the sites and the map are `SortieGround`'s, solved with the contract's pins and coast, and `GeneratedChart` lays the map's file over C2's sheet inside its chart frame (`ChartFrame`, TUNE, wider than the pause crop), the window the world's middle at one scale. The first `Open` keeps that solve on the contract (`CareerFeature.KeepGrid`), not each offer on the board, which would solve every offer, nor the accept, which is engine-free; every later briefing and the flight lay the kept grid, and the briefing's second line names the place ("Over the Mojave desert.", or "... coast."). A crossing's open-sea world is no chapter's sheet, so `OpenSeaChart` lays a crop of plain Pacific off the logbook chart's art (`ChartArt`, `OpenSeaCrop`, TUNE) in the same frame, the window round the start and the raiders, and `ChartName` names the held trip ("Kapuai Islands to Hollywood"), else "Open sea"; else it names a generated world's place or the port flying the chapter's world. The crossing reads off `MissionSpec.OnTheWay`, generated from the flown contract's `Contract.OnTheWay` once settlement has cleared the pending defence. Ammo selection greys what `SortieOrder.Create` refuses and a rocket whose full rack it would not load (`CareerSortieDraft.Allows` with the pylon).
The logbook's briefing (`CareerSortieBriefing`) pins through `Sites`, where an objective stands before the flight (a strike's non-flak targets, each site's own on a multi-site strike (`MissionObjective.Site`), a waypoint patrol's waypoint (`MissionSpec.Waypoints`), a struck pirate base's middle, the ace, the first wave's flights less an ace with its own objective, the enemy hull, the client's hull; none for the reserve), grouped by `PinGroups` onto the base pads they stand on, and `Threats`, the first wave's flights no objective pins and a strike's flak (a ground defence's flak is the client's). The ambush, third parties and a double-cross are rolled at the launch (`CareerDirector`), so the draft's `MissionSpec` never holds them. `Window` cuts the map to the sortie chart's window shape: a band of `ChartFrame` as wide as the frame (567x415 for the 560x410 window, near one sheet pixel per authored pixel), slid up or down to centre the pins and clamped inside the frame, with the world rectangle it shows extended linearly from the map's clip and world windows. Over a generated world the band crops `Chart`'s own crop the same way.
The draft seats the captain and `SortieOrder.DefaultPilots`, up to four fit planes, or the captain alone on a duel, the other planes staying aboard as spares, never a pilot duel's or mutiny's rebel plane (`CanSeatPlane`, `Jobs.EventRebels`); a pilotless seat stays out of the order. The logbook's roster seats a pilot through `SwapPilot` (`CanSwapPilot`: any fit pilot or none), which swaps with the wingman seat holding them, as `SeatPlane` swaps planes. `LoadRows` is a seat's loads as the flight check's load cell lists them, a row per gun's round and hardpoint's rocket by short name, and `LoadLine` the same on one line, the cell's label. For the logbook's armourer's chit the draft answers a mount's count and catalogue cost (`Mount`, a gun group's full load, a pylon's rack only where it loads; `PortShelf.RoundsValue`, the employer's expenses share's price too), the stock `Left` once every flying seat is loaded (`OrderWith`, the order with one seat's pick replaced), a weapon's data (`Weapon`, from `Open`'s `WeaponDefs`) and the chart's name (`ChartName`, above). `RearmLines` and `Rearm` are the chit's REARM (#462) over `Market.RearmLines` and `Market.Rearm`: a seat the caller rearms asks for its plane's kept rounds and racks (what `Kept` reads, a kept round the hold lacked flying slug), any other flying seat for its pick; after the buy each rearmed flying seat is seated again through `Kept`, the other seats' claims standing, and the career saved. `CareerAmmoPage` offers the chit its fields (`Combo`), `Loadout`, `Mount` names, `EntryLoad`, `Take`, `RocketOnEveryPylon`, `Commit` and `Discard`. `CareerSortieDraft.Contract` is the contract drafted, the active one or a settled one `Open` is handed for the debrief's pose, which the logbook's debrief matches to the flown contract.
Each seat's pick starts from its plane's kept `PlaneInstance.Rockets` with slug in every gun. `SeatPlane` seats a fit plane (the plane list's pick), swapping with the seat flying it, each seat taking its new plane's kept rockets. `SettleGuestPick` settles a co-op guest's pick the same way, refusing with "Another seat flies that plane" only a plane a player flies (`PlayerPlaneHolder`: the captain's, or a seat the caller's `guestFlies` names), so an AI wingman's plane swaps; a refusal, the hold's included, puts every seat back. ACCEPT LOADOUT (`CareerSortieDraft.Commit`) writes the pick's rockets back onto the plane and saves. A kept rocket the hold cannot fill as a full rack stays picked: the flight check draws its pylon line greyed, the ammo field words it "(empty)", and the order flies the pylon empty (`Loaded`).
A Legends draft (`OpenLegends`, phase 6 C22) flies the running act's next mission with no contract: `Story` (`LegendsBriefing`) holds its `cm_sequence` entry, its long name (langui `3450 + seq`), the original briefing's map, objectives note and reveal run to its end in 640x480 board pixels (`LegendsBriefing.Frame`), the `CampaignBriefing` as `Playing` where the install holds its narration wav, and `Seats` is the captain plus a wingman where the mission authors one. `Window` then cuts a full-width band of that map slid to centre the reveal, its world the band itself, so `CareerSortieBriefing.ComposeStory` places the reveal through the same `EscapeMap` projection the pins use. The order is `SortieOrder.Create` with `legends`, which refuses with no act running and keeps no spares.
Decisions: PLAN-career-loop C23. `Open` passes `SortieOrder.Loans(contract, career.Stock)`, so a board scenario that fixes seat planes seats as B14 rules and a preset's contract passes none; a scenario contract's `Briefing` is `CareerBriefing.Lines`, never the employer's story. Given `loans` (`SortieOrder.Loans` of an authored scenario, B14) the draft flies exactly that many seats: a loan seat's pick names `SortieOrder.LoanPlane(seat)`, its pilot the next spare fit pilot, and every reader of a seat's build goes through `BuildOf`, so a loan reads its loaned build where a gang plane reads the hangar's. `SeatPlane` refuses a loan seat, `Commit` keeps nothing for it, and `Order` and REARM pass the loans on (C21).

## src/UI/Campaign/SortieGround.cs
A career contract's generated world as its briefing needs it (`World`): the grid, the sites on it, the borrowed chapter's harvest and the drawn map. A worker makes it, one world at a time, and the last contract's is kept.
`Warm` starts one, `Ready` is what a waiting page polls, and `WaitFor` blocks. The map's missing tile pictures are the one part the main thread makes (`GeneratedMap.RenderTiles`), tried once per world. Its suite is `career-generated-wait`.

## src/UI/Campaign/CareerDebriefPage.cs
The career's debrief (career-loop decision 35) as text, which the logbook's debrief (`CareerSortieDebrief`) draws: the objectives, then each flown plane's lines: damage and repair quote, then a crashed flier's injury line, "Captain" for the captain, and a lost skill point on a line of its own. Under them the capture (`CaptureLines`): crates stowed and sold at once with the cash, each plane found (on the deck, or waiting with the page that settles it), each captured zeppelin, and the captives held (named through `Names`) and released. The objectives end on what else the sortie met (`Events`): a double-cross that turned, each rival ace's fate by its gang and name (`SortieOutcome.Aces`), each third party that joined (`SortieResult.ThirdParties`, which `CareerDirector` fills with the parties not left inert) and, when the collectors' win finished the career, "The collectors took the zeppelin. The career is over." A traitor's plane (`SortieOutcome.Traitor`) shot down keeps its lines with the traitor's fate in place of an injury; one flown off reads "gone with the traitor" and the rival it joined, and the plane reports after it index one lower, since the plane left the hangar. `FlightBlocks` tags each flight line with the co-op guest whose plane it reports (`PlaneReport.Guest`), and `Word` is the whole debrief as the host sends it to its guests (`Session/Career/CareerCoop.cs`, G69).
`ObjectiveLines`, `FlightLines`, `BillRows` and `Results` give those lines as text, with `Contract` and `Ending`, which the logbook's debrief report and chart read.
`Results` is the original results block in its own words (`CampaignScrapbookResults.Rows` over plain values). `BillRows` holds fee, bonus, a base defence's plunder and its gas cells wrecked or sound (`SortieOutcome.Plunder`, `CellsWrecked`), and rounds and rockets fired one line per kind in the port's words. Under them the standing the sortie moved (`SortieOutcome.Standing`, read back in `CompleteSortie` before the days pass): a Standing heading, the employer and the target (a sortie moves no other faction), then Heat and Fame (`SortieOutcome.Heat`, `Fame`), each signed and left out at 0. The primary line names the job's own primary (`CareerBriefing.Primary`); a smuggling run's is followed by the alerts it raised and the share of the fee paid (`SortieResult.Alerts`, `ContractTunes.SmugglePay`).
A captain still hurt after the sortie's days adds "no contract until fit" to the objectives, and a queued plane's repair line ends ", queued". It shows a result `CareerFeature.CompleteSortie` already applied.

## src/UI/Campaign/CampaignCombo.cs
A campaign screen's drop-down field (`PS_D_PILOTPLANE`, `OL_D_AMMO0`): the authored rectangle, the
row height and visible row count the list opens at, the window that scrolls when the cursor leaves
it, and a closed field's horizontal step. It never moves its own pick; a candidate comes back and
the owning screen selects, because some screens refuse some picks. `Allowed` greys entries the
owner refuses, and the open list's cursor steps over them.

## src/UI/Campaign/CampaignModal.cs
The dialog a campaign screen raises over the composed board, the original's `messagebox.script`: a
message, one button and the callback its answer runs. Held by `CampaignFlow` rather than by a page,
since two screens reach the same box.

## src/UI/Campaign/CampaignTextEntry.cs
A campaign screen's one-line text field, the original's `cm_e_name` edit box: typed from the
keyboard and stepped through one alphabet from a pad, so the field needs no keyboard at all. What it
accepts is the shared feature's own name rule, so a stepped or typed name is always one the feature
would seat.

## src/UI/Campaign/CampaignAidScript.cs
The input script a campaign screenshot aid's `--menu=` colon argument spells, replayed on the
campaign screen where the walk left it: counted cursor verbs, a confirm, a back and a secondary press, joined by
`-`, plus a word naming a `BoardButton` to focus and confirm. A confirm is what lets an aid leave a
drop-down standing open, which a step count could not reach. A count with no verb after it is a run
of downs, so a bare number is the step count it always was, and `export` is a button word rather
than a case beside the language. The replay refuses a script spelling a press the presentation
lacks, which is how the secondary verb fails loudly under Original. `docs/cli.md` states the grammar for the command line.

## src/UI/Campaign/ScrapbookComposition.cs
The scrapbook's per-spread scrap layout, read from the shipped `SCRAPBOOK.CSV` rather than invented:
`Items` walks a spread from item 1 and stops at the first missing key, the way the original's reader
does; `Pictures` gates each row against the mission's merged best-to-date mask and stacks the
survivors by draw order; `Openable` narrows the same gate to the rows that open a detail view;
`ZoomFamily` reads a family's three text boxes, each with the height its row authors beside its
width, which is what the zoom page's blocks are fitted against. A player capture resolves through a caller-supplied
path rather than the asset library, is forced into the page's own 164x123 region so the smudge cut
for that rectangle lands on the print, and is skipped when no file is there. Parsed rows are cached per file behind a lock. The columns and the gate: [../formats/campaign-screens.md](../formats/campaign-screens.md).

## src/UI/Campaign/ScrapbookExport.cs
EXPORT TO DESKTOP's copy: the open scrap's own file to the desktop under its own base name,
overwriting, answering whether it landed and either the name or the OS reason, which are langui
705's and 706's arguments. Engine-free, and the folder is a parameter so a test writes elsewhere.

## src/UI/Boards/LanguiFace.cs
A langui `[FONTID]` tag read as a typeface: the family letters resolved to the Windows face they
abbreviate, the point size, and the bold and italic suffixes. `Pixels` is the size in board pixels at
96 dpi, which is also the pitch the original sets that face's wrapped lines at. Engine-free; the
renderer decides whether the machine has the face. The tag table and the size rule:
[../formats/strings.md](../formats/strings.md).

## src/UI/Boards/ListWindow.cs
A scrolled list as a pointer sees it, in the board's authored pixels: the window's box, the thumb's
box on its track, and where the list stands inside it. `TopAfterWheel` steps the window by rows and
`TopAfterDrag` maps the thumb's free run down the track onto the rows the window can move, both
clamped. `ThumbHeightFor` and `ThumbYFor` are the one rule every list draws its thumb by: the share
of the list the window shows, floored at the scroll tile's own height and capped at the track, so a
thumb's length says how much is in view and a longer one shortens the run the drag divides by. Each
list widget builds one from its own geometry and the presentation that owns the pointer decides what
a new top writes back, so the arrows and the keyboard keep their own rules.

## src/UI/Boards/SpatialFocus.cs
The one cursor rule the Original presentation steps by, over rectangles as drawn. `Step` takes the
nearest stop ahead in the focus's band (the stops overlapping it across the press), else the band's
far end, else the nearest ahead anywhere, else the farthest behind. `Ahead` holds a stop ahead when
it lies wholly past the focus's middle, or, for overlapping rectangles, when its centre does.
Outside the band the nearest is the smallest edge gap, the gap across weighted by `AcrossGapWeight`.
`Leave` is the press out of a band: the centre decides which stops lie ahead, the edge gap the
nearest. All three are remake-only rules. `PauseScreens.Step` hands it the strips' plates and
`Menu/Original/OriginalFocus.cs` a screen's rows. Tests: `SpatialFocusTests`, `PauseScreensTests`.

## src/UI/Boards/SliderTrack.cs
A continuous control's track as a pointer sees it, the list window's opposite number: the slot a
thumb slides along, the thumb's own size, and the whole numbers the slot spans. `ValueAt` reads a
pointer's X as a value and `ThumbX` puts the thumb back where it read, so the drawn thumb sits under
the finger that moved it; `Stepped` moves a value sideways. Every answer is clamped into the range
and none wraps, which is what keeps a step away from an end from landing on the other one. Each
slider widget builds one from its own geometry and the presentation that owns the pointer decides
what a new value writes back. Driven by `Menu/Original/SliderControl.cs`.

## src/UI/Boards/StripMeasure.cs
What one frame of a board's art measures: a strip's file size with the height divided by its frames, or
the caller's fallback where the file is missing, and a plaque's size by the same rule, with the shipped
size for the briefing's rimage plaque, which the measurer cannot see. The menu's screens and
`UI/Screens/LoadBoard.cs`'s leave question size their buttons by it.

## src/UI/Boards/AuthoredPointer.cs
A keyboard seat's mouse on a board drawn in the authored 800x600 space: the viewport pointer
(`ScreenPointer.cs`) mapped back through `BoardFit` into authored pixels, with the left button, and
none for a pad seat or a board out of the tree. The Original race and pause boards
(`Menu/Original/OriginalRaceBoard.cs`, `OriginalPauseBoard.cs`) hand it to `BoardMenuPointer`. A wide board
(a career sortie's pause) passes its own authored width, which picks the fit it maps through.
`PausePreferences` and the chrome `PauseBoard` read `ScreenPointer.cs` their own way, the second
capture-aware.

## src/UI/Boards/ComposedBoard.cs
What a composed campaign screen is made of, engine-free: the screen's fixed backdrop, the fills a
page paints on it, pictures at authored pixel positions, connector strokes, text lines, button
plaques and flowed list widgets, each in draw order. The backdrop is its own layer so a fill can
sit over the background and stay under the page's pictures, where a selection bar goes. `BoardNote`
is a widget's entries plus its wrap box (cut at a word where the box has no room for the rest, shrunk
to a face the whole list fits in, or no box at all where the widget's own list stops nowhere), its
marks, a face and colour of its own and the entry a marker pen went over (`Lit`), a report of where its entries were drawn (`Spans`), and `BoardCaret` an edit box's cursor on the line it follows, all placed by a caller that can measure text. A `BoardLine` carrying a `Height` names the box its block is fitted to, the renderer stepping its face down until the block fits, since only the renderer can measure; one marked `Marquee` stays on one line and scrolls inside its width when wider, and one marked `KeepEnd`, an edit box's, is clipped to its width showing its end. `PlaqueFrame` and `PlaqueInk` are a plaque's states, and a plaque whose art leaves
part of its frame empty carries its label's own baseline. `BoardArt` names a file and its frame count and the renderer resolves it; one of its libraries is a movie, so a background film reaches the backdrop with no engine type here, and one is an image already in memory (`Held`), a stunt photograph's thumbnail. A `Loose` file is a path outside the extraction, or a `res://` path for committed data (the career map's ground), whose trailing `.bin` the renderer drops before decoding. `BoardCrop` takes a region of the source instead of the whole frame, which is a chart sheet's own window. A picture's scale and spin act about its middle, or about its authored corner where it is marked `FromCorner`, as a script pane's `scale()` and `rotate()` do (the cabin's memento). A `BoardLine` carrying a `Glyph` names the pad button drawn where `GlyphSlot` stands in its text, the renderer owning the gap after the picture since only it can measure one, and a `BoardFill` carrying an `Ink` takes the palette's colour instead of three bytes, which is what a seat chip paints with. `AuthoredWidth` is the board's space, 800 by default and `BoardFit.WideWidth` (1067) for a career screen, which `Menu/Original/BoardLayers.cs` carries from a screen module's compose. A `BoardPanel` is what draws over the finished screen (a laid page, an open list, a dialog) and carries every layer the board does, the backdrop, strokes, notes and plaques defaulting to empty. `InDrawOrder` is the one draw order, on a panel its seven layers and on the board its own layers as a panel then each overlay's, so a later shape covers an earlier one and a page draws the same laid over a screen as it would as one. `Panels` yields the same panels in that order. A panel with `Revs` turns whole about its `Pivot`, its text included: a card thrown on the career chart. Its rows keep their square hit boxes, and a panel with none draws as before. A `BoardPanel` may also grow about its pivot (`Scale`), move after its turn (`Shift`) and fade (`Fade`), which the logbook's motion lays a landing stamp or a dropping note with.

## src/UI/Boards/BoardMarquee.cs
The scroll of a one-line caption wider than its box, engine-free: `Offset` is how far it has moved
at a clock reading, resting `HoldSeconds` at the start, scrolling at `PixelsPerSecond` until its end
shows, resting and scrolling back, and 0 for a caption that fits. Both numbers are TUNE, chosen to
read calmly on the KEYS AND BUTTONS page. `PinnedSeconds` holds every marquee at one phase: the
launcher pins the start under `--det` and `--run-tests` and any phase for `--debug-marquee=`, so a
capture never depends on how many frames ran. The renderer is `ComposedBoardView.cs`.

## src/UI/Campaign/CampaignBoards.cs
The fixed chrome of all eight campaign screens, plus the composer that turns a page and a cursor
into a `ComposedBoard`. Every button slot, background pane and text slot names its `LAYOUT.CSV`
section and row and reads through `CampaignLayout` with the value the board drew before the layout
existed as its fallback, so a screen composes the same with or without the file; the briefing's
chrome is `Briefing.zrd`'s own, and a slot marked pinned keeps a measured value instead. `SlotOf`
and `DialogSlot` answer a plaque's rectangle for a pointer to hit-test, `DetailSlot` and
`DetailPaned` the description panes, `DialogChrome` the messagebox widget set a box draws and
where its pane lands, and `Palette` the `BoardPalette` a screen writes in. The pinned values: [../org/campaign-board.md](../org/campaign-board.md).

## src/UI/Campaign/CampaignLayout.cs
The decoded menu layout as the campaign boards read it: one widget row's authored geometry and art
by section and key, every read taking the value the board drew before the layout existed as its
fallback. Engine-free, over `Menu/MenuLayout.cs`. `At` and `Box` answer with the whole row or the
whole fallback, never one coordinate from each, so a row missing a column cannot shift an element
half-way. `For(dataRoot)` reads the extracted layout once per data root and keeps it; a missing or
unreadable file is the `Fallback` instance with its reason logged once. The file's own sections and
keys: [../formats/menu-layout.md](../formats/menu-layout.md).

## src/UI/Screens/InstantActionWrapupPage.cs
The Instant Action wrap-up page's own content, engine-free over `CampaignLayout`: the heading, the four title/value pairs at `[@IA_WrapUp@]`'s authored rows, the magazine spread and the four
brushstrokes, the CONTINUE plaque's art and corner, and three pieces of remake furniture. `PostIts` writes the further lines the shipped page has no row for (the context naming the chapter and the
mission type, and the stunt run's splits without their total, which is the time row's figure again) onto yellow post-its: the first under the last value row and clear of the plaque, each further
one to its left, the lines shared out evenly and each post-it as tall as what it holds. `Prints` lays a stunt run's photographs out in marker order to the left of the post-its, in the grid `ShotGrid` picks for the room. `TickStrokes` draws the outcome as a box above CONTINUE, ticked on a win and empty on a loss. Every value is
read off the `IaWrapupSnapshot` the ending froze and never recomputed; the geometry is read off the page's own rows, so a layout that spaces them differently moves the furniture with them.
`Sample` and `LongSample` are the stand-in runs the `--menu=` aids and the coverage walk stand the page on. What the four numbers count:
[../formats/instant-action/wrap-up.md](../formats/instant-action/wrap-up.md).

## src/UI/Boards/ComposedBoardView.cs
The Godot half of the campaign boards: draws one `ComposedBoard` over the whole window through
`BoardFit`, panel by panel in the board's `Panels` and shape by shape in each one's `InDrawOrder` (a turned panel through its turn about its pivot, a spun picture in it composing with that turn, a turned panel's strokes smoothed, as is a square panel's stroke marked `Smooth`; a stroke draws at its own `Width`, 2 by default). A canvas item samples every texture and glyph through one filter, and nearest steps every edge a turn tilts and misshapes turned glyphs, so the panels from the first turned one on are drawn by part views over this one (`ShowParts`): each run of turned panels samples linear, a later square run (the pointer, a dialog) nearest. A square panel marked `Linear` (the refit's blueprint, a picture drawn at half its pixels) counts as turned here (`BoardPanel.Smooth`). A panel that follows a clock (`BoardPanel.Repose`, the logbook's bobbing zeppelin) has a part of its own, from the first such panel on, and `PoseMoving` draws those parts anew while every other canvas item keeps its commands. A board with no such panel makes no part and draws exactly as before; a part draws no ground, hints or moving layer, with texture filtering pinned to Nearest so the authored pixel grid stays hard. Owns the
texture cache and the only art resolution there is, mission art and screen chrome under their own
extraction roots, a loose file from disk or, under `res://`, through Godot (so it reaches the pck), a committed `.jpg.bin` taking its alpha from a sibling `.mask.png.bin`, and caches a miss so an absent extraction is probed once per name. A part reads its board's file textures, so a picture loads once whichever part draws it. `Warm` readies a loose file ahead of its first draw: the first call decodes it on a worker, a later call uploads it and answers true, and the draw finds it loaded (F61, the logbook's strips). A movie resolves
to a `MovieSurface`, whose one texture the cache holds and the surface rewrites in place, so the
picture animates with nothing invalidated; a held image gets one texture per image, dropped once a shown board stops drawing it; `AdvanceMovies` runs their clocks off the caller's own step and
`AdvanceCaret` blinks a text cursor off it and `AdvanceMarquee` scrolls an overflowing marquee line, each saying whether to repaint; a marquee line is drawn through the text server with whole glyphs clipped to its box, so it keeps its place in the draw order under overlays and the pointer, and a `KeepEnd` line wider than its box is drawn the same way shifted left by `EndShift`, so the text's end and the caret after it show. A line naming a `LanguiFace` draws in that installed Windows face, cached per tag, and keeps the board's own where the machine lacks it; a pitched block honours authored line breaks and indents and justifies as a whole, its lines left-aligned under the widest. Supplies the font metric a flowed
`BoardNote` and a caret cannot take, `Fitted` shrinking a note's face until its list fits its box rather than losing a row and stepping a `BoardLine` carrying a box height down a point at a time until its wrapped block fits, `Block` being that measurement on its own, the two-line hint band a pad needs, and `ArtSize` for a caller that must clip against a bitmap's own authored width. `PresentMoving` is the one repaint a caller holding the frame loop can still make: its pictures go on a canvas item of the view's own, fitted by the same maths and re-fitted on a resize, rather than through a queued redraw callback the blocked loop would never reach, so a load screen's build can move the bar it draws. A line carrying a glyph is drawn through `ControlLine`, the composition the flight prompts already use, so the picture and the gap around it are measured in one place and a board composer never spaces them itself. `Fit` is the window's fit for the shown board's `AuthoredWidth`, which the draw, the moving pictures and the hint band read, and through which the Original presentation maps the pointer and sizes the hangar's plane picture. A panel's `Scale` and `Shift` join its turn in one transform, and its `Fade` multiplies every shape's opacity while it draws.

## src/UI/Screens/CinemaScreen.cs
One cinema on screen: a `CinemaPlayback`, the `ImageTexture` its pictures upload into, and the
`AudioStreamGenerator` its samples are pushed to on the Voice bus, a cinema being a narrated film
rather than score or world sound. The picture fills the same 800x600 rectangle `BoardFit` maps a
board into, so a cinema and the screen it hands off to own one area of the window. `Open` answers
null for a file that will not read, `Ended` is how a flow learns it stopped, and a `CinemaSkip`
set (`Video/CinemaHandoff.cs`) is which presses end it early: `BootKeys` here, the campaign films'
own `Keys` there. It mounts itself on `HudLayers.Cinema` and frees itself; `PlayCinema` is the seam.

## src/UI/Screens/CinemaSkips.cs
Which press ends a cinema, for every screen that offers a skip. `Skips` is the one member that
decides, and it takes a `CinemaPress` rather than a device event, so all three sets are pinned off
engine; `PressOf` is the engine's half, reading a key, a click or a pad button into one of those and
holding no policy of its own. A press is not a set: only an any-press set takes a key with no name
of its own. A pad button is in every set, because a player holding one has no other press to offer
and would otherwise sit through a 145-second film; it counts only where pad input does at all
(`--no-pads`, an unfocused window), since a pad reports its first button as it connects. What each
cinema's set is, and why they differ, is [../formats/cinemas.md](../formats/cinemas.md).

## src/UI/Screens/TexturePrepareScreen.cs
The prepare step's screen: `TextureWarmup` runs off the game's thread under a bar naming the chapter.
Startup shows it when the warm-up is owed, and the VIDEO page's Prepare Textures button opens it.
Skip stops the run and records it as declined; the cache keeps what was filled.

## src/UI/Screens/BootSequence.cs
`fmv.zrd`'s boot block with no engine in it: `Card` composes the copyright card in the authored
800x600 space out of the extraction's own art, message-table strings and font metrics, and `Run`
calls the block's eight actions in the reader's order over three injected delegates, a `CinemaPlay`
for a film, one that puts up a still and one that takes the card down as the first film starts. Every
name, position and duration is the reader's ([../formats/cinemas.md](../formats/cinemas.md)), which
is also where the card's one showing, the unseen fade and the films running back to back are
settled; `Held` is the one member that says how much of an authored hold reaches the screen.
`BootCard` supplies the stills, `Launch/LaunchAudio.cs`'s `PlayCinema` the films.

## src/UI/Screens/BootCard.cs
The boot sequence's engine half, and the only file that knows a boot still is drawn at all: the
black the block runs on, a `ComposedBoardView` for the card, a countdown per hold, and the press
that ends a hold early, read through `CinemaSkips` against the films' own set so a still and a film
answer one rule. It mounts on `HudLayers.Board`, the launchscreen's own layer, so a
film at `HudLayers.Cinema` covers it; the card goes down with the first film and the black outlives
it, and a hold of no seconds runs on without a frame of its own. `Play` is the whole surface: it
mounts the node, runs a `BootSequence` over the caller's film call, and frees everything before the
handoff.

## src/UI/Screens/LogoCard.cs
CSVM's own logo, held on black after the engine's splash and ahead of the boot sequence, so it plays
exactly when `BootSequence` does. The picture is `logo-splash.png`, kept rather than imported like
the engine's splash, rendered from `packaging/logo-splash.svg`. It mounts on `HudLayers.Board`
like `BootCard`, skips on `CinemaScreen.BootKeys` so one rule ends every boot screen, and starts
its clock on its first drawn frame, because the first frame's delta carries the launch's setup.

## src/UI/Boards/BoardPalette.cs
The ink a campaign board writes in, one palette per background family, because the screens are
painted art and the grey the flight check's forms use is invisible on the cabin's dark hangar. The
flight check and ammo values are their layout rows' own ARGB fields; the rest are chosen to read on
their background, and [../org/campaign-board.md](../org/campaign-board.md) says which is which.
`EscapeBlackboard` is the one crossing, the load screen's own chalk under the near-black labels the
escape strips' light plates need, which an Instant Action pause is the only screen to want both of.

## src/UI/Boards/SeatStrip.cs
The shape of the player chip strip, so every corner it stands in reads the same: the
face, the inset from the top-right corner, the cell a chip centres in where a strip cannot measure
its own text, the ground's margin and height, and the `BoardInk` a seat's chip takes. The tag and
the colour themselves stay `SplitScreen`'s, and `ComposedBoardView` is what resolves a seat ink to
that colour. Original composes them as a board overlay (`Menu/Original/OriginalSeats.cs`), and
the two chip marks (`RemoteMark`, `ReadyMark`) are here too.

## src/UI/Boards/BoardMenu.cs
A board's cursor and item list, engine-free so the selection rules test off engine. Holds no input
source: the board polls its owner through `MenuInput` and feeds one frame to `Handle`, which is what
stops a pad steering a menu it does not own, and the return says whether the highlight moved so a
board repaints only when it has to. It opens on the first item, so a board orders its rows with the
harmless one first and a stray confirm on a menu that just appeared cannot destroy a run. A results
board is not dismissable, since dismissing it would leave the player in a halted world with no way
back. `MoveTo` is how a board's pointer puts the cursor on the row under it, refusing a row outside
the list so a miss leaves the cursor alone. Off-engine coverage: `CSVM.Tests/BoardMenuTests.cs`.

## src/UI/Screens/LoadBoard.cs
The load screen drawn over the whole window while a session builds: `LoadScreens`' composition
through `ComposedBoardView`, so it inherits the authored-pixel surface and `BoardFit`'s scaling.
Populated in `_Ready`, since the view sizes itself off the viewport, and it tracks the window every
frame the way every shared board does. Holds no composition of its own, so what the screen says
tests off engine; a campaign launch hands it the `LoadSheet` its story position resolves. It is
also the pump `Utils/LoadProgress.cs` repaints through, installed for its own tree lifetime alone: it composes the board pumped and opens the moving layer on the cycle's first frame, then a step the build reports puts the bar's fill and the propeller's frame on that layer and presents there, which is how the screen moves at all, a queued redraw being no use while the build holds the loop that would flush it.
`--debug-load` stands the screen over a CLI launch and photographs each presented frame, the only way to read the bar back with nobody at the menu, and `_ExitTree` writes every reported step against the build's own wall clock as one line.
For its tree lifetime it holds `Utils/LoadGate.cs` closed and the root window's input events off, and while a network start is held it chalks the waiting line on from its own frames (`Wait`, `Chalk`) and, given a `LeaveQuestion`, stands it in the query box on Esc, reading its own keys and pointer past the gate (`Press`, `Point`, `LeaveConfirmed`).

## src/UI/Screens/LoadScreens.cs
What the load screen is made of, engine-free. `LoadSheet` is the campaign screen's authored half,
one `Loading.zrd` dialog with its mission's objectives and the seated profile's own memento; `LoadScreens`
composes that chart sheet, through `MissionMap` the way `PauseScreens` does, the Instant
Action blackboard with the four texts its own `loading_i` dialog places, or a Dogfight's `loading_m` briefing as authored, keyed by `MultiplayerKey` (the original's environment number and mode letter); `DialogTexts` takes that composition by file and key, so an Instant Action pause writes its `ia_escape.zrd` dialog's texts through it. The mission type picks the
blackboard's dialog by the exe's own letter; free flight is ours, so it writes the
mode's name and nothing else. An authored course is ours too: its name, and a `note` line in the blurb's place, face and wrap. `LoadMotion` is the moving half, the fill strip and the six propeller frames the sheet's own `Cycle` beat names, `Moving` places those two at a fraction and a frame, the clipped fill and the propeller face a pump presents on their own layer, and `Painted` re-lays the same pair into `Overlays` for a caller composing a whole board, so the still composition under them is never rewritten; `WaitingText` and `Written` are a held start's line and its overlay the same way, and `Asked` its leave question in the messagebox. A pumped composition (`For`'s `pumped`) leaves the still propeller frame to that layer, the sheet's `Cycle` element excluded by identity, so a build shows one propeller; a still capture keeps the one still frame. A career sortie's screen is `Orders` instead: the briefing's wide chart and orders slip (`CareerSortieBriefing.Orders`, G91) with the blackboard's propeller and lamp bar under the slip, the bar laid before the first turned page because from that page on the view draws parts over the moving layer, and `OrdersMotion` its moving half. An absent extraction yields the frame and the bar rather than
throwing, since this screen is shown while everything else is still loading. The dialogs, the beat
sheet and the face mapping: [../org/loading-screen.md](../org/loading-screen.md).

## src/UI/Screens/PauseScreens.cs
What the Original presentation's pause screen is made of, engine-free: the frame behind it, the
mission's chart at its authored source crop, the pins and icons its dialog's script places, the
objectives parchment, the memento, and the labelled button strips, the block's four plus the remake's own PHOTO MODE at the place that block leaves free. An Instant Action sortie's dialog carries none of that and draws the load screen's blackboard instead, its four texts composed through `LoadScreens` and its parchment left off by the dialog's own script; a Dogfight's `LoadMultiplayer` sheet is its mode's `escape.zrd` briefing, or `Loading.zrd`'s where that file numbers the row differently, with no propeller and `ia_escape.zrd`'s strips.
`PauseSheet` is the authored half, read once per sortie, and `PauseReadout` the live half, read afresh on every
pause: its memento is the seated profile's own picture, `Rows` marks a note line by the runtime's answer for that line's own objective number, and
`Icon` turns one world pose into the chart icon a session and a suite place alike, through the
shared `MissionMap`, which draws nothing for a pose off the window. `RowAt` is the pointer's hit
test over the five 132x28 plates, `Step` moves the pad and arrow cursor to the strip drawn in the pressed direction by `Boards/SpatialFocus.cs`'s rule, and a pointer draws the dialog's own cursor; an unreadable extraction leaves the pause to the chrome board. Decode: [../org/pause-screen.md](../org/pause-screen.md).

## src/UI/Boards/BoardMenuItem.cs
The rows a board menu can offer: Resume, Photo, Restart, Preferences, Exit and Scroll. The board owning the
menu decides which it carries and what each does; Resume appears only on a pause board, Preferences
only where a `PausePreferences` leaf stands behind it, and Exit's label follows whether the session
can return to the launchscreen or only quit. Scroll is a scroll bar's arrow, on the Original race
board only while a list outgrows its window; the board reads which arrow from the cursor's row.

## src/UI/Boards/CursorRow.cs
One centred list row with its cursor marker, shared by every menu that has one: the launchscreen's
screens, its per-player aircraft panes, and every board menu through `BoardMenuView`. The marker is
a cell of its own with a mirror cell opposite it, which is what puts a label on the panel's centre
line whether or not its row is selected; the rule and its failure mode sit on the marker itself.

## src/UI/Boards/BoardMenuView.cs
Draws a `BoardMenu`'s rows as `CursorRow`s inside the board style all five boards share, so the
cursor reads the same wherever it appears and a layout fix lands once. `Refresh` recolours from the
current highlight, touching only label overrides; `ShowsCursor` false draws no highlight while
the board's cursor stands on its photographs. A results board's footer is a `ControlHintBar`
over the seat's own Select and Confirm, composed off that seat's bindings and device rather than
off the shipped defaults, since nothing else on such a board teaches the cursor; `Relegend`
rewrites the row when the seat changes device. A pause board asks for no footer, as the original's
pause sheet carries none. `RowAt` is the pointer's hit test over the drawn rows, in canvas pixels.

## src/UI/Boards/BoardMenuHost.cs
`BoardMenu` plus `BoardMenuView` plus the reader, kept together so a board wires a menu in two lines
rather than restating the poll, handle and repaint order five times. `Build` primes the reader, so a
button still held from whatever raised the board is not read as a fresh press. It reads the pad's
back button alone, Escape and Start reaching the pause toggle through `FlightController` instead.
`Poll` can offer each frame first to a second cursor region on the board (a results board's
photographs), which the rows then do not read. A poll that reports the seat moved device relegends the view, which is the one seam that gives every
results board its control hint; `Build`'s legend flag is how the pause board declines one.

## src/UI/Boards/BoardMenuPointer.cs
The menu owner's pointer over a `BoardMenu`, engine-free, the one rule both pause boards read the
mouse by, each handing it a frame's pointer and its own hit test. Entering a row moves the shared
cursor there, so a pointer resting on a row leaves the pad free; a press takes hold of a row and
fires it through the menu's confirm when the button comes up still on it. `Prime` reads the button
as it stands, so a click still down from whatever stood over the board is not a fresh press.
`SettlesFirstSight` makes a fresh board's first pointer mark its row without entering it, since the
chrome board's rows stand where a flight's released capture leaves the pointer.
Off-engine coverage: `CSVM.Tests/BoardMenuPointerTests.cs`.

## src/UI/Screens/ShotGrid.cs
The Danger Zone photographs' grid rule, engine-free and shared by the chrome boards'
`StuntShotStrip` and the Original page's `InstantActionWrapupPage.Prints`: `Fit` takes the fewest
rows whose pictures come within `Slack` of the widest any grid in the room allows, capped at the
thumbnail width, and the widest of those, so a few shots read as one strip and a long course wraps
before its pictures shrink. `ShotGridCursor` walks such a grid for a board: sideways in reading
order, up and down to the nearest cell by column, never onto a cell that refuses it (a frame not
yet landed), and off the grid on a step down past its last row.

## src/UI/Screens/ShotViewer.cs
One Danger Zone photograph shown large over the board that opened it, the one viewer every board
uses: the camera's own PNG fitted to the window on a dark backdrop, with the marker,
the run clock and the way out under it, and the strip thumbnail where the file cannot be read. It
reads no device; the owner decides when it closes. A chrome results board builds it to take
clicks and raise `Dismissed`, and the Original presentation builds it to take none, since the shell
polls its own pointer and closes it through the wrap-up page's rows.

## src/UI/Screens/ResultsBoard.cs
The shared shell every results board is built on (`StuntScoreboard`, `StuntRaceBoard`, `VersusBoard`, `IaWrapupBoard`): backdrop and centred panel, palette and label factories, the
halt-and-retire contract on the sim clock, and the standard Photo Mode, Restart and Exit menu, whose exit row reads Exit to Menu or `QuitLabel` unless a subclass hands `InitShell` its own words.
`RestartWithheld` leaves the Restart row off and draws its line over the other two. A panel taller than the window is re-centred and shrunk about its centre to fit. Photographs added
through `AddShotStrip` are the cursor's second region above the rows: up off Photo Mode (the
resting row) enters the grid, confirm opens one in a `ShotViewer` over the board, back or a click
closes it on its cell, and down out of the grid returns to Photo Mode. `PauseBoard` shares the
chrome statics but not the shell, since a held clock is not an ended run.

## src/UI/Screens/StuntScoreboard.cs
Stunt Flying's end-of-run results overlay on `ResultsBoard`'s shell: the plane and chapter heading
over a `StuntSplits` section of per-zone splits, total and best-time comparison, and under it the
pilot's `StuntShotStrip`. Wakes on `StuntMission.RunCompleted`, records through `ScoreStore.RecordIfBest` and logs the split
table so a headless run is reviewable. The one per-pane board among the results boards, which is
why it overrides the shell's whole-window placement. `FlightController` holds a finished pilot's
finish pose and takes R as a rerun only while it has this board, so an Instant Action pilot, who
has none, flies on through the ending's hold. Read `ResultsBoard` for the shared shell and
its halt contract, and `IaWrapupBoard` for the board Instant Action carries the splits on instead.

## src/UI/Screens/StuntShotStrip.cs
A stunt run's Danger Zone photographs as a board section, shared by `StuntScoreboard` and
`IaWrapupBoard`: one captioned thumbnail per shot in marker order, in the grid `ShotGrid` picks so
a long course wraps into rows. `Cursor` walks the landed cells for the board; the pointer reaches
them through `CellPointed` and `CellClicked`. It follows its `StuntCapture` in the tree: a marker
latched on the frame that completes the run arrives after the board woke and `ShotLatched` draws
the grid again with it. A pending cell is drawn empty and filled on `ShotLanded` (the first landing
under a guessed aspect lays the grid out again), and a frame that never arrived is left out.
Hidden while there is no shot.

## src/UI/Screens/StuntSplits.cs
The stunt run's split section, shared by `StuntScoreboard` and `IaWrapupBoard`: the per-zone rows
in the order flown with split and cumulative times, placeholder rows for zones never reached, the
total, and the new-best or stored-best comparison line. `Flight/Modes/StuntSummary.cs` is the value
a board hands it, one run with its total and the stored best, and its `Lines` is the same table as
flat text for the Original wrap-up page. A single flag keeps the two boards' shipped layouts apart,
since the scoreboard rules off its total and the wrap-up board runs the table straight into it.

## src/UI/Screens/StuntRaceBoard.cs
The time-attack race's shared chrome results overlay on `ResultsBoard`'s shell: one row per pilot from `StuntRace.Standings()` with placing, callsign, plane, best time, gap to the winner and runs, a
pilot with no completed run showing their furthest run's zones and time to them (the columns' words are `RaceRows`', which the Original board shares; every column but the placing is headed), then each
pilot's best-run splits, a row per zone in course order. Whole-window, since a race ends for everybody at once, and built in Instant Action too, where the race rather than the mission ends a
multi-seat run. Wakes on `RaceCompleted` and retires once `Ended` clears, so a new window is reachable without the menu; `Rows` is the ranked text the suite reads. Its exit row is
`ExitLabel`: Back from a menu launch, which returns to the screen the race was launched from, and Quit Game from the command line, the label both race boards take; a network race's is `NetworkExitLabel`, Lobby on the host and Leave on a guest, whose board shows `WaitingForHost` in place of Restart. A pilot who left reads dim, marked by `RaceRows.NameText`. `StuntScoreboard` is the
single-pilot form; an install with the lobby's scores art gets `Menu/Original/OriginalRaceBoard.cs` instead.

## src/UI/Screens/RaceRows.cs
The one reading of a stunt race's standings as board rows, engine-free: `Of(standings, zoneCount)`
gives each pilot's `RaceRow` (place, name marked when they left, aircraft, best, gap to the
winner, runs finished of started) and the `Racer` behind it for its seat and colour. `NameText`,
`BestText` and `GapText` are the column words. `StuntRaceBoard`, `Overlays/ScoresTable.cs`,
`Overlays/OriginalScoresText.cs` and `Menu/Original/OriginalRaceTable.cs` lay the rows out their own
way. It lives in `UI.Screens` because `UI.Boards` ranks below `Flight` in the family order.

## src/UI/Screens/VersusBoard.cs
The whole-window Dogfight results overlay on `ResultsBoard`'s shell: the winner in their own
`SplitScreen.PlayerColor` (`Title`, a team match's leading team, or a draw, from the winner `Build` is handed and `NameOf`), ranked team rows,
then one ranked row per player with tag (the seat's callsign from the seat list `Build` takes, `BotTag` after a bot's, else its player tag),
score, kills and deaths from `VersusMatch.Standings()`; score is the ranked column. Wakes on `Raise`, which the director calls once the end has held, and retires on the rematch, its rows drawn
from that raise alone, so `Restart()` zeroing the live state never redraws them. Restart
routes through `VersusDirector.Restart`, which R and pad Y reach directly. A network guest's
board offers no Restart and reads `HostCallsTheRematch`, since that call refuses off the host;
Zeppelin vs Zeppelin keeps the row, which leaves for the lobby. A match under an Original lobby host builds no board and lands on Game Scores. `StuntRaceBoard` is its twin.

## src/UI/Screens/IaWrapupBoard.cs
Instant Action's wrap-up board on `ResultsBoard`'s shell, whole-window since the mission ends for
every human at once: four label and value rows for time to complete, enemies shot down, danger
zones completed and shot percentage. `GameSession` builds it and `InstantActionDirector` holds it as
an `IIaWrapupBoard`, handing in one `IaWrapupSnapshot`, so this class draws what it is given. Its static `FormatElapsed` is the decoded time row, which
the Original presentation's wrap-up page prints too. On a stunt mission it also grows a `StuntSplits` section and player 1's `StuntShotStrip` (the one live source, handed over at the wrap-up rather than the
ending so a marker latched after the run completed is on it), and no per-pane scoreboard is built. Its Restart reaches the Launcher's session restart
and rebuilds the world, because a mission's waves, ace and zeppelin cannot be put back in place.

## src/UI/Screens/PauseBoard.cs
The shared pause overlay, whole-window because pausing stops the game for everybody at once. Built
once by `Launch/SessionBoards.cs` on the shared board layer and wired to `PauseState.Changed` rather than a
completion event, it shows the pausing player's tag in their own colour and a Resume, Photo Mode,
Preferences, Restart and Exit menu driven by that player alone, since `PauseState` lets only the
owner resume; the Preferences row is built only where a `PausePreferences` leaf stands behind it. A fresh menu each pause, so the cursor starts on Resume and a stray confirm cannot destroy a run. Its
menu carries no control hints, the original's pause sheet having none. It shares `ResultsBoard`'s chrome but not its shell, and a campaign session's objectives readout rides
the same pause on a layer of its own. The pauser's mouse shares the cursor on `BoardMenuPointer`'s rule when they hold the keyboard seat, so a pad pauser's board reads no pointer. It writes no mouse mode, since the flight's halt releases the capture and the resume takes it again, and it is `Reprime`d when photo mode or the Preferences leaf closes.
The Original presentation puts `OriginalPauseBoard` in its place.

## src/UI/Boards/MenuInput.cs
One player's menu input source: the keyboard flag, a `Pads` binding and the edge and auto-repeat
state, with `Poll(dt)` filling the cursor axes, accept, back and start out of the `Menu` binding
context (`src/Bindings/`) from three readings of one seat: keyboard live, keyboard minus the
typeable keys, and the pad alone. Its pad rows sit on the seat-local `SeatPads` identity, since a
seat reads a set of pads and no binding may hold a connection index. `Typed` and `Erase` serve a
text field, `PadMove`/`PadMoveX` are the axes such a screen reads instead, since W, A, S and D
are letters there. `Typed` is read off `TypedText`, so each character is the one the pilot's own layout produced, and `Paste` is a Ctrl+V or Shift+Insert chord whose text a box reads through the `Clipboard` seam; `KeylessAccept` is an accept the keyboard half did not give, which a text field answers with `Utils/ScreenKeyboard.cs`; `TypeableKeys` names the US key positions text entry takes off the cursor bindings. `PreviousTab` and `NextTab` are the tab edges (Page Up and Page Down, the shoulders), held silent while `TextEntry` is set. `Scroll` is the right stick's vertical (`MenuScrollUp`/`MenuScrollDown`), auto-repeated quicker than the cursor. `PreviousFilter` and `NextFilter` are the triggers' edges (`MenuPreviousFilter`/`MenuNextFilter`), under the tabs' text entry rule. `Device` and `DeviceMoved` come from an `ActiveDevice` over a fourth reading, the keyboard half alone, so a board hint names the side the seat last used and knows the tick it changed; `Hint` composes one such line, falling back to the other side's binding unless `otherSide` is off, and `PadHints` (`--debug-pad-hints`) makes it name the pad side for a capture. Wrapped by `Screens/MenuInputSeat.cs`, bound by `MenuSeatDevices`; it also serves the in-flight boards. Beside all of that stand three static raw pad reads, `JoinPressed`, `SignOnPressed` and `SignOffPressed` for Start, A and B: a pad no seat owns has no keymap, so nothing bound can answer for the join gesture or the join board's two. Player 1 also reads the flight sticks, and its menu stick rows follow the active profiles (`Sticks/StickProfileSet.cs`); a joined seat never reads a stick.

## src/UI/Boards/TypedText.cs
The characters the keyboard typed as the pilot's own layout produced them, engine-free, which every
`MenuInput.Typed` reads. A polled key code names a US key position, so a German ':' (Shift and the
period key) read that way is '>'; only a key event's Unicode carries the character. The launcher
feeds `Live` from `_Input`, where no screen marks a key handled, dropping releases, auto-repeat
echoes and control codes, and counts paste chords apart as `Pastes`, since a paste is read off the
clipboard by the box it lands in. Each reader keeps its own mark, so two seats polled on one frame
both see a character, and one further behind than `Kept` is handed the newest.

## src/UI/Boards/ScreenFlash.cs
The full-screen colour wash, two channels over one hidden `ColorRect` per rendered view. The ramp
channel is the `FBFX_COLOR_FROM_TO` wash a close HE, AP or flak burst authors, lerped in RGBA on sim
time and then ended rather than held, replacing whatever that pane was running, and painted on every
pane whose own camera stands inside the burst def's authored player-range gate. The blend channel is
`BlendWash`, addressed by the struck aircraft's player index and painting nothing for an AI; a sonic or flash hit's `PlayBlinding` also keeps its envelope alone (`BlindingFor`) for the target marker. The two
composite at paint time alone, the blend over the ramp, so a pane with no blend wash paints exactly
the ramp's own colour. One state per pane, never one global: in splitscreen each pane is its own
picture. Under Reduce Flashing `PlayBlend` dims the colour and the release is the soft one; the `BlindingFor` envelope never changes. The wash keys: [../formats/anim-definitions.md](../formats/anim-definitions.md).

## src/UI/Boards/BlendWash.cs
One pane's victim-routed wash state, the original's start and tick routines held per pane instead of
in their one global; pure state and arithmetic, no node, so the rules test off the engine. A first
hit takes its weight as the peak and starts the displayed weight at zero; a hit landing on a running
wash blends both the weights and the colour by the original's own arithmetic and restarts the
envelope without dropping what is displayed. The envelope is attack, sustain and release at fixed
fractions of the duration, stepped on sim time, with a hard cut at the end, or under Reduce Flashing (`Step`'s `soft`) a straight fall to nothing there. `Composite` is the
paint-time rule `ScreenFlash` applies. Decode: [../org/ordnanceTypes.md](../org/ordnanceTypes.md).

## src/UI/Boards/ComfortQuads.cs
The headset's comfort layers, one per process beside the theater: a black quad locked to the head
that every cut lands on (`XrFade.cs`), and the optional tunnel vignette (`XrVignette.cs`), a black
ring easing in past a clear cone. Both stand on `CullLayers.HeadsetLayer`, so a cutscene's pair never
draws them. The fade draws at 127, over the theater's surround and screen so a cutscene's take and
hand-back fade too, and drops to 123 under the surround while a board shows (`TheaterScreen.BoardShown`);
the vignette draws at 122, over every `HeadLockedQuads` tier. It darkens as a canvas fade does, linearly
in sRGB. `Launch/Launcher.cs` builds it and hands it the rig's cuts; the first flight frame after a load
is a cut of its own. The `xr-comfort-*` suites pin it.

## src/UI/Boards/XrVignette.cs
The tunnel vignette's curve, engine-free. The rate is the XR origin's own turn a second, to which head
tracking adds nothing, and a cut is no turn. The strength is a smoothstep from 20 deg/s (nothing) to
90 deg/s (full), followed in 0.1 s, held while the rate has been over 20 deg/s within the last
second, then let go in 0.4 s, so a manoeuvre holds the tunnel rather than pumping it, and closes the clear cone's half-angle from
60 degrees (past any eye's edge) to 40 (Mild) or 28 (Strong), feathered over 12. Every number is
TUNE. Pinned by `CSVM.Tests/XrComfortTests.cs`; the level is `Utils/VrVignetteSetting.cs`.

## src/UI/Boards/TheaterPointer.cs
The pointer on the theater screen. With a hand controller on it is a laser from that hand's aim pose
(`Bindings/XrControllers.cs`), a beam and a dot placed from the eye feed, clicking with the trigger;
the other trigger hands it over, and a listening capture takes the pull instead. With none it holds
the desktop mouse (`Flight/Airframe/MouseCapture.cs`, `HoldForTheater`), whose travel moves a virtual
cursor over the layout, drawn as the dot. Controls and event readers get either as mouse events at
the layout point, polled readers through `ScreenPointer.cs`, which it overrides while it points.
`Launch/Launcher.cs` builds it beside the screen; the `xr-pointer` suites drive it.

## src/UI/Boards/ScreenPointer.cs
The one pointer every polled reader takes: the desktop mouse's viewport position and left button,
or the reading of the pointer that overrides it (`TheaterPointer.cs` under a headset, whose layout is
the eye's size where the desktop cursor cannot reach). With no override every read is the mouse's,
call for call, and every read is off the screen while the load screen stands (`Utils/LoadGate.cs`),
`SecondaryPressed` (the right button) included. Its readers are `AuthoredPointer.cs`, `Screens/PauseBoard.cs`,
`Menu/Original/PausePreferences.cs`, `Screens/LoadBoard.cs`'s leave question (the override alone) and seat 0's
pointer in `Launch/ProcessMenu.cs`, which the Original presentation reads.

## src/UI/Overlays/ObjectivesHud.cs
The flown campaign mission's objectives readout, drawn on the pause screen and nowhere else: the
original keeps its objectives on the pause parchment and leaves the flight HUD to the gauges. Reads
`CampaignDirector`'s `ObjectiveGraph` rows directly, resolves text through the message table, and
shows every row rather than gating on its awake flag, which the member explains; a row with no
message key is dropped from the drawing but still counted. A completed row is marked with the art
(`obj_check1`, loaded once through `LoadMark`) centred on that row's origin, over its leading
characters, and keeps the colour an open row carries. Self-mounting, and one per rig where
`PerfHud` is one per window. Decode: [../formats/objectives.md](../formats/objectives.md).

## src/UI/Screens/MissionEndFade.cs
A full-screen `ColorRect` on a `CanvasLayer` at `HudLayers.MissionEndFade`, polling
`CampaignDirector.LeavingFade` (or a career sortie's `CareerDirector.LeavingFade`) every frame and painting that straight onto the rect's alpha. That
layer sits above the flight HUD and `SunWash` but under `Debug`/`Lab`, so the fade darkens the HUD
and the wash the way the original's copied framebuffer does, while the debug instruments stay
readable through it. This paints live over the running world instead of freezing a copy, since the
hold already stops the sim clock underneath it. Self-mounting, one per rig's `Seat.HudParent`, hidden
until the director's fade leaves 0. Decode: [../formats/objectives.md](../formats/objectives.md),
"The mission-end path, and what the player sees after it".

## src/UI/Screens/SessionStartFade.cs
A full-screen `ColorRect` on a `CanvasLayer` at `HudLayers.SessionStartFade`, raised with the load
screen and painting `Utils/StartCover.cs`'s alpha until that ramp is spent. It shares
`MissionEndFade`'s tier, so it covers the flight HUD, the world and the sun wash while the world
assembles and while an intro's camera is still being posed, and the load screen on `Board` keeps
drawing over it. `Build` returns null under `--det`, which is the one gate: nothing stands over a
frame a golden hashes. The launcher builds it, drops it once `Finished`, and hands it the session's
own first-frame answer; `Tick` is public because a suite never yields a frame.

## src/UI/Labs/LiveryLab.cs
The `--viewer` livery editor (key L): a stepper over the plane's patterns, then its paint jobs, that loads the whole livery,
per-slot RGB sliders, decal steppers, a random livery and copy-CLI-args.

## src/UI/Overlays/NodeLabels.cs
Floating node-name labels in both the static viewer and flight, in a meshes mode and an all mode;
`--debug-names` sets the mode at launch and is the only way in, the labels carry no key. In
splitscreen the nearest and de-clutter pick is player 1's viewpoint alone, while every pane still
renders the resulting labels, since they are ordinary world-space children of the root.

## src/UI/Overlays/DebugMarkerToggle.cs
The all-aircraft markers key (F16): writes one answer to `TargetHud.MarkAll` on every human pane,
the overlay `--debug-markers` switches on at launch. Session-level rather than one handler per
pane, because a splitscreen pane's HUD sits in a `SubViewport` that routes unhandled input to the
window and never to its own nodes. The panes are read through a closure, since a rig's HUD is built
after this node and can go away mid-session.

## src/UI/Overlays/MarkerOverlay.cs
The `--viewer` marker overlay (key K, `--markers` at launch): every firepoint, pylon and target on
the parked aircraft as a coloured gizmo with a billboarded label. Reuses `MarkerRig`'s own
classification and co-location grouping, so its gizmos agree with the marker dump by construction.

## src/UI/Overlays/ScoresOverlay.cs
One pane's held Display Scores, attached by `Launch/GameSession.cs` to every local pane of a race or
a Dogfight. Each frame it reads the pane's seat (`FlightController.ScoresShown`), so it stands only
while that seat holds the action and survives an airframe swap. It draws `OriginalScoresText`'s
lines in Courier New on the original's character cell at the decoded HUD positions, with the flag
column. `Flight/Hud/ChatPanel.cs` steps aside on the same reading, and so do the pane's top-centre
status lines (`StuntRunHud`'s status and leaderboard lines, `VersusStatusLine`). Decode:
[../org/multiplayer-scoring.md](../org/multiplayer-scoring.md) "The in-flight scores".

## src/UI/Overlays/OriginalScoresText.cs
The original's in-flight scores as monospaced lines, engine-free: a Dogfight's header, team lines
and pilot lines in the decoded 21- and 7-character columns and order, the remake's kills and deaths
after them, each pilot line carrying the flag it holds, and a race's standings borrowing that grid for its own columns. `OriginalScoresWords`
reads the three header strings out of the message table. Capped at the HUD's 18 lines. Drawn by
`ScoresOverlay.cs`.

## src/UI/Overlays/ScoresSource.cs
What a held Display Scores reads, engine-free: a session's race or Dogfight, its seat names and
flag carriers and the original's header words, answering `OriginalScoresText`'s lines, or nothing
where no mode keeps scores. Drawn by `ScoresOverlay.cs`.

## src/UI/Overlays/PhotoModeHud.cs
Photo mode's only screen furniture and its way out: a hint line naming the bindings on a layer of
its own, and the Escape or pad-B read that raises `Exit` for `SessionBoards.ExitPhotoMode` to act on.
It decides nothing about the mode itself. The hint fades rather than persisting, since the mode
exists to compose a frame, and the fade runs on wall time because photo mode holds the clock. Pad
reads go through the seat's own device filter, so in splitscreen another player's pad cannot close a
mode that is not theirs. The mode itself is `Launch/SessionBoards.cs`'s.

## src/UI/Overlays/PerfHud.cs
The frame-cost readout (key F14, `--debug-fps` presets it): fps, the current frame's cost and the
worst recent frame, cycling off, compact and full. Built once by `Launcher`, never per session and
never per pane, since fps, frame cost and GC counts are process-wide facts; that hosting is also
what makes it work at the launchscreen, in the viewer and in flight alike. Fed the same raw
stopwatch cost `HitchMonitor` ticks on, every frame, so the worst-frame peak is already warm when
someone presses the key, and off by default so the golden screenshots stay byte-identical. Full adds
the frame's cost split, GC counts, breadcrumbs and a rolling frame-time strip, every term a second
view of data collected elsewhere rather than a new sample. What a frame number proves: PERF-1.

## src/UI/Screens/BuildStamp.cs
The build's version as `CSVM v<version>` in the menu's bottom-right corner, so a screenshot a
stranger sends carries its build and the number is not read as the original game's own. Two
PromptFont icons left of it open the logs folder (the open log file's directory) and Godot's user
folder through `Utils/FolderOpener.cs`; a line above it names a newer release (`Utils/ReleaseCheck.cs`)
and opens its page. All three are mouse-only and never focusable, and `Launcher` keeps their clicks
from Original's polled pointer. In Game Mode all three refuse, since the shell there answers Ok and
shows no window, and the refusal shows in `Messagebox` (Original's box) or `DesktopModeNotice`. Built once by `Launcher` beside `PerfHud`, on `HudLayers.BuildStamp`, and shown only on `MenuHost.OnMainMenu`
or `SourceScreen.cs`: deeper screens' bottom plaques sit under it at a Steam Deck's aspect. Pinned by `build-stamp-icons` and `build-stamp-focus`; the number is `Utils/BuildVersion.cs`.

## src/UI/Screens/ScreenKeyboardEcho.cs
A strip across the top of the screen repeating the field Steam's on-screen keyboard types into, its
label and its text with a caret, since the keyboard covers the lower half where a field such as the
lobby chat line is drawn. Built once by `Launcher` beside `BuildStamp`, on `HudLayers.KeyboardEcho`
above everything; it shows while `Utils/ScreenKeyboard.cs` names a field that asks to be echoed and
reads that field's text every frame. Original's boxes carry no label, so their text stands alone.

## src/UI/Overlays/NetReadout.cs
The `--debug-net` corner readout: a network match's desync counters as
`Net/NetInstruments.cs`'s `Describe` writes them, one section to a line. Built by `Launcher` only
under the flag, so an ordinary run and the golden sweep never build it, and fed once a wall
second from `Launcher.TickNetReadout`, which logs the same line. Hidden while no session holds a
wire. Drawn on `HudLayers.Debug`, unscaled, in the top-left corner.

## src/UI/Screens/SourceScreen.cs
Shown instead of the menu (`Launch/GameFileScreen.cs`) when `BasePaths.Game` is null, when
`OriginalAvailability.Load` refuses the located files (`SourceFlow.Refused`), or when the
photosensitivity warning or a question is owed. It lays out `SourceFlow`'s title, body and buttons per view, the first focused and Quit last
except while a worker runs; the field shows in the asking view, the bar in the copy and delete.
Esc cancels a copy, waits out a delete, quits otherwise. `GameFileScreen` takes the
hand-back. A pad's A or a tap on the field raises `Utils/ScreenKeyboard.cs`.

## src/UI/Screens/SourceFlow.cs
The game-file screen's engine-free state. `Validate` opens a pick through `GameFileSource.Open` or
names why not (`InstallLocator.Check`'s message, or the image reader's). A pick is remembered and
offers `GameFileCopy.Run`, never onto its own folder, asking before a replace. The photosensitivity warning comes first, once (`OptionsDef.FlashWarningShown`, saved as it is shown), on a launch that plays the boot sequence for a player (`SessionSpec.WarnsOfFlashing`); its Reduce Flashing button saves the word at each press. The question asked
once (`OptionsDef.ExtractedPromptAnswered`, never in a scripted or `--det` run): keep or delete an
old `extracted/`, never adopted, deleted after a second confirmation by
`DeleteWithoutFollowingLinks`, which unlinks a junction and never enters it. A missing
`crimptch.rof` is not asked about: its one member is a hangar script CSVM never runs. Workers run
on a dedicated thread, crossing only through `Tick`.

## src/UI/Screens/InstallPicker.cs
Godot's own `FileDialog` in folder mode over the whole file system, never the native dialog, so
it stays inside the game window where a controller or touchscreen reaches it. The file-managing
extras are off because the install is only read. Godot's navigation covers the list; the left
shoulder goes up a folder and Y takes the folder shown, since focus cannot leave the list without
Tab. Hidden folders show outside Windows, where Wine and Steam prefixes live under dot folders.
A folder-only variant (`SourceScreen.NewFolderPicker`, the same theme and controller hint) is the
Modding Folder row's dialog, which `OriginalPresentation` opens over the menu, dropping the seats'
commands while it stands.

## src/UI/Labs/MeshLab.cs
The geometry and shading lab (key M): normal lines, the smoothing-seam wireframe, collider boxes,
light sliders with a headlight, and cull by normal-source override cyclers, all scripted by
`--debug-mesh`. Two shapes: the `--viewer` lab owns the parked plane, and the scoped lab over a
`SelectionService` attaches to the current selection and restores on a change or a deselect. Its
override shader samples through `ShaderText.SampleAlbedo`, so a surface under the cull override
keeps the chapter's mip LOD bias and the lab stays a diagnostic twin of the real arm.

## src/UI/Labs/WeaponLab.cs
The weapon lab's panel (`--weapon-lab`, key B): a configurator for the held aircraft's live loadout,
hosted top right in flight. It owns no weapon and fires nothing; the steppers write into the
controller's bound loadout and the aircraft's own trigger fires it. Gun steppers arm a gun group,
hardpoint steppers re-arm every pylon, and "reset to stock" restores the fit the session launched
with. A left click casts the lab's own ray, names what it hit and re-parks the held plane on that
ray at the panel's stand-off; the scripted twins all end in the same placement. V hands the rig's
camera to a spectator camera and back. In splitscreen the lab stays player 1's alone, one panel on
rig 0's aircraft, and a log line says so while the other panes fly normally.

## src/UI/Screens/SelectionService.cs
The shared world selection in `--freecam` and `--anim-lab`: a left click picks the mesh under the
cursor, PgUp and PgDn walk its `cs_name` ancestor ladder, and a breadcrumb line and wireframe box
show the current rung. Objects are picked by box, map-scale meshes (terrain) by triangle. `Current`,
`Ladder`, `Level`, `CurrentBox` and the `Changed` event are what the other inspect tools read, and
`--debug-select` replays a click for a scripted run. A Ctrl-held pick is reported as `CtrlPicked`,
and a tool may append a line to the breadcrumb through `HudLine`, which is how the export set
attaches without this service knowing what an export is. `ExtraRoots` walks props parked beside the
world content; `SubtreeWorldAabb` (over `Mech3/Scene/SubtreeBounds.cs`), `NewBoxInstance` and `DrawBox` are shared with the other tools.

## src/UI/Overlays/TargetingOverlay.cs
The targeting overlay (key F15, `--debug-targets`): a per-frame line from every turret gunner and AI
gunner to its acquired target, coloured by the gate holding the trigger, with that gate named per
shooter in the HUD. Depth test off, since the line into a hull is the one worth seeing. In
splitscreen the world-space lines draw in every pane on their own while the roll-call is drawn once
for the window, like `PerfHud`, because it is process-wide combat state.

## src/UI/Overlays/DebugKillTarget.cs
The debug kill key (F17): kills player 1's currently selected target through its own death path, so
kill counts and objective bookkeeping see it exactly as a real shot would, never by freeing the
node. It routes on the selection's source type, an aircraft through the attributed crash path and a
zeppelin sub-part through the anim runtime's damage call, the same call a rocket makes; a turret
selection is inert for a reason the member states. Over the wire, a target another machine owns is
claimed on its owner as one lethal hit (`../org/multiplayer-messages.md`). Player 1 only.
`KillSource` is exposed so a suite can drive the routing against hand-built sources.

## src/UI/Overlays/TileGridOverlay.cs
The map-edge tile-grid overlay, flag-only (`--debug-tilegrid`; no key is bound): every ground tile
tinted by repetition band, so one colour band is one block. `--map-edge-block` and `--map-edge-mode`
set the depth and the fold once at launch. This is the instrument the map-edge fold was settled
with; the measurements are in [../formats/world-structure.md](../formats/world-structure.md).

## src/UI/Overlays/ColliderOverlay.cs
The collision wireframe overlay (key C, scripted by `--collision=show` and `--debug-colliders`) in
`--freecam`, `--anim-lab` and `--fly`: one immediate mesh per collider host, coloured by the surface
id its body resolves to plus the three owner keys neither surface tag decides, rebuilt from the live
tree on every show. The legend is sourced from the colour function alone, so a palette change cannot
desync it, and it is drawn only where wireframes are. The id drawn is the resolved one and the
picture is of what the engine will select, not of the material data: the id is stamped per body
while the displayed name comes from the texture-derived class, and the two can disagree.

## src/UI/Overlays/AiNetsOverlay.cs
The AI patrol-net overlay (key F13, `--debug-ainets` scripts it) in every chapter world. Each net
in a stable id-derived colour, edges off the edge list, a sphere per node and a label, depth-tested;
nets load on the first toggle, the census to the world log, and a HUD field narrows them by prefix.
Suppliers from the session, not aircraft knowledge, give each AI's live leash to the node it flies
at and every net an AI flies that was not loaded (a career ring), drawn each frame where its
follower carries it. A loaded anchored net moves by its trailer offset as its root's position, so
nothing is rebuilt. The key range: [../controls.md](../controls.md).

## src/UI/Overlays/ClassOverlay.cs
The colour-by-class overlay (key H, `--debug-classoverlay` scripts it) over the same modes as
`ColliderOverlay`, a findable-targets view rather than a collision one. Mixes a class colour over
every drawn mesh at half strength, so a target stays recognisable as itself: destructible through
the registry's own resolve, facade through the billboard classification, clutter as every multimesh
under the world root, everything else scenery. Rebuilt on every press rather than cached. Keyed on
neither surface tag deliberately: one decides which collider a mesh's polygons join and the other
what happens when you touch it, and neither answers "what is this object".

## src/UI/Labs/NodeLab.cs
The node lab (key N) in `--freecam` and `--anim-lab`: the world's `cs_name` tree, a search box,
per-node frame, hide and glTF export into `Exports/`, the export set's three buttons, a dependency readout for the current selection (anim defs, destructible
pools, geometry and textures, colliders) and a destructibles view with coverage columns, plus
top-level branches for props parked beside the world content. `--debug-nodelab` is the scripted
twin, its token grammar checked at launch by `SessionSpec`. A row's text and colour follow live
visibility, re-read on the panel's own status cadence. A branch fills on a deferred call after
the click that expanded it, because Godot refuses to create tree rows inside its mouse handling.

## src/UI/Screens/ExportSet.cs
The node lab's export set: the nodes gathered with Ctrl+click or the panel's ± set, written as one
timestamped GLB in `Exports/` at their world transforms. It rides `SelectionService.CtrlPicked`
rather than reading the mouse itself, outlines each member in a cyan box that follows that member's
transform, and puts the count on the selection's breadcrumb through `HudLine`, because a set is
gathered whether or not the panel was ever opened. A member freed under it (a destructible swapping
to its wreck) leaves on its own. Nothing is drawn until the first node joins.

## src/UI/Labs/OceanLab.cs
The ocean lab (Shift+F1), built by `InspectionLabs.BuildOceanLab` in `--freecam` on a sea chapter and nowhere else:
a panel down the right edge with one slider per `Effects/SeaState.cs` field in its five groups, each with its value
and default. An edit reaches the session on release or a quarter second after a click, and the session hands it to
the standing ocean and to any ocean a switch rebuilds. Reset to defaults, Revert to saved, and Save, which writes
this chapter's differing fields through `Effects/OceanSeas.cs` into the source tree's file and is off in an
exported build. The sliders take no keyboard focus and the freecam looks on the right button. `--debug-ocean` is
the scripted twin, checked at launch by `SessionSpec`.

## src/UI/Labs/BiomeLab.cs
The biome lab (Shift+F6), built by `InspectionLabs.BuildBiomeLab` in `--freecam` over a generated world alone: one slider
per `Mech3/Generated/BiomeProfile.cs` number (`Numbers`), one step to twice the applied value, beside the file's value; `rock_slope`
notes that the tile tool's cliffs follow only after a regeneration. Apply puts the edit in place of the read profile
(`BiomeProfile.Replace`) and restarts the session, so every system built from the ground is laid again (meshes,
colliders, tile objects, stones, clutter, plants, sea, surf, shore mask, map key); the camera pose
(`SpectatorCamera.Pose`) and the open panel carry across in a static the next lab takes once. Save writes the applied
profile through `BiomeProfile.Write` into the source tree's file, refused in an exported build. Each logs one `biome lab:`
line. `--debug-biome` is the scripted twin, run on a launch's first frame, never after an apply.

## src/UI/Labs/ForestLab.cs
The forest distance lab (Ctrl+F9), built by `InspectionLabs.BuildForestLab` in every session over a generated forest and
drawing nothing until its key. One slider per draw band of the 3D Scenery word the forest draws (`KeysFor`: that word's
entry of each per-word `forest` list, `card_saturation`, `thin_keep` and `thin_widen`). An edit settles for 0.3 s, then `GeneratedForest.Retune` redraws
the forest through the rebuild a word change takes, with no session restart. The panel shows frame and GPU time and
`GeneratedForest.Tally`'s trees and triangles per tier. Save writes the edit through `BiomeProfile.Write`, refused in an
exported build. Open, it holds a `Flight/Airframe/MouseCapture.cs` panel mark, so the flight lets go of the mouse.
`CSVM_DEBUG_FOREST_LAB` is the scripted twin (`docs/cli.md`).

## src/UI/Labs/LightingLab.cs
The lighting lab (Shift+F5), built by `InspectionLabs.BuildLightingLab` in `--freecam` over a world with weather alone:
a panel down the right edge with one slider per `Effects/ZoneLighting.cs` field for the zone shown. A dropdown
follows the camera's zone or holds the world in one (`WeatherRig.ForceZone`). An edit goes to `WeatherRig.SetLighting`,
which lights the session sun, the Environment and every registered clone with it; the grade fields reach the Environment only while Post-processing is on, the sky tint the dome through `csky_tune_sky_tint` and the cloud tint the deck and the cloud sprites through `csky_tune_cloud_tint` and the whiteout overlay directly. A field the mission overrides is
marked with a reset to the chapter's value. Save to chapter and Save to this mission write through `LightingTable.WithZone`
and are off in an exported build. The sliders edit one layer, named under the title: `gi` while Global Illumination stands on, else `clouds` while Volumetric Clouds does, else the base block. That layer's blocks hold only what differs from the tune beneath them, and never a field that belongs in another layer (`god_rays` and `fog_far` in `clouds`, the GI fields in `gi`). A clouds field edited under the `gi` layer is saved to the chapter's `clouds` block (`LightingTable.WithLayerOwn`), and the save note names any other edit so left unsaved.
`FollowLayer` re-reads the layer when either box flips, the panel opens or a Save starts, and drops any unsaved edit made over the other layer, so a Save never writes the wrong one. Entry off shows the untuned look. Night relights the mission as moonlit
(`WeatherRig.SetMoonlit`) and either Save writes its flag; it is off over a generated biome's own sky, whose time decides night (`WeatherRig.TimedSky`). A parked plane, the anim lab's stage prop placed by `LabParking.cs`, turns on heading, pitch and bank sliders. `--debug-lighting` is the scripted twin.

## src/UI/Labs/LabParking.cs
The ray the weapon lab's stand-off and the lighting lab's parked plane share: how far along a line from a point is
clear of world colliders, shortened a margin short of the first hit and never under a floor.

## src/UI/Labs/VegetationLab.cs
The vegetation lab (Shift+F2), the ocean lab's twin for `Mech3/Vegetation/VegetationSidecar.cs`, built by `InspectionLabs.BuildVegetationLab`
in `--freecam` on a vegetation chapter alone; no session calls it until one can rebuild the clutter from an entry. A panel down
the right edge holds the seed and one slider per `VegetationKind.Fields` value of each listed kind, beside its saved value. An
edit is a new `VegetationEntry` (`With`, `WithSeed`) handed to the session's callback on release or a quarter second after a
click, so a drag rebuilds no clutter per frame. Revert to saved, and Save, which writes the entry through `VegetationSidecar.Save`
into the source tree's file, refuses a file it cannot parse and is off in an exported build. The status line compares the text
Save would write, so a slider dragged back reads as saved. No flag twins it.
The paint tool takes a left click off the panel (`PaintTool`) and finds the ground under the cursor through the session's ground ray (`VegetationGround.RayHit` over the world's own triangles). ⚠ Never the physics ray: a `--freecam` world builds no colliders, so a collider ray hits nothing there. `Pick` gives the texture `Mech3/Vegetation/VegetationGround.cs` names under the hit (the coplanar layer that takes stamps, never a `no_clutter` overlay) the checked kinds through `VegetationEntry.WithPick`, applied at once; `Brush` dabs the session's `VegetationMask` while held (`Paint`, a radius and strength slider, `Thicken`, `Thin`, `Clear`, `Neutral`), names `vegetation/<chapter>.bin` in the entry, and hands the mask to its own callback on release (`ApplyMask`). While the brush is chosen, every mouse motion (`_Input`, before the panel takes it) stands a ring of the brush radius on the ground under the cursor (`Ring`): a 64-segment line strip at the hit's height, unshaded and drawn through the ground (`SelectionService.NewBoxInstance`), coloured by mode (Clear red, Thin amber, Thicken green, Neutral white) and tagged `SelectionService.OverlayMeta`. It hides off the brush, over the panel, over the sky and with the lab closed. Under Thicken a dim note says the stroke adds no original stamp, since the density rule only thins those. Save writes the mask before the entry; Revert restores both. Each tool is off when the session hands no mask, no texture lookup or no ground ray.

## src/UI/Labs/SoundLab.cs
The sound lab (Shift+F9), built by `InspectionLabs.BuildSoundLab` over a flight launched with `--sound-lab` and nowhere
else, a menu flight of that launch included. A panel down the right edge holds one slider per
`Flight/Audio/EnhancedSoundTuning.cs` `Fields` amount, beside Original Sound's value, and a pick of the hit confirm's
sound group. Every edit sets `EnhancedSoundTuning.Current` at once, which the flown mixes read on their next frame, so
it is heard only under Enhanced Sound. A readout shows player 1's throttle and engine slot pitch and gain. Original
values, Revert to saved, and Save, which writes every amount through `EnhancedSoundTuning.Save` into the source tree's
file and is off in an exported build. The sliders and buttons take no keyboard focus, so the flight keeps its keys.
Under a sound pack's override the lab starts and saves as `EnhancedSoundTuning.SaveTargetFor` says: the override alone.

## src/UI/Labs/ZeppelinLab.cs
The zeppelin lab (Shift+F7), built by `InspectionLabs.BuildZeppelinLab` over the one hull `--zeppelin-lab` stands and nowhere else, open at launch.
The flag grafts an empty node of C1 onto the empty stage (`WorldSpec`), so the stage has the world runtime a hull's pools and effects need. `OppositionStage.FlaggedZeppelin` seats the hull still and neutral, as `LabZeppelin` picks it: `Asked`, what the last `Respawn` wanted, else the flag. A cargo hull is built on the raid's seed for its picked fitting (`Choice.Fitting`, `CargoHull.SeedOf`): one crane, or the deck, which takes the crane's place as a raid's does. `InspectionLabs` gives the stage's ground to the hull's sink (`KeelClearance.Ground`), so a destroyed hull crashes on it.
`Respawn` reads the class files again, drops the cached models (`GeneratedModels.Forget`, `CargoHull.Forget`) and restarts the session, carrying the free camera's pose. A class file that does not parse is refused and nothing is rebuilt.
`Step` works the hooks on the physics tick by the rules a boarding uses (`ZeppelinHooks`, `Boarding.InApproach`) and reels a taken plane onto the hook (`ZeppelinHooks.Reel`). A crane swings out only by hand (`Swing`) or for the docking `PutOnApproach` calls on it, until `Release`. `Release` lets it go where the raid's crane does (`CargoHull.LetGoDepth`) to fall clear (`ZeppelinHooks.Drop`) before it flies. On the hull the Deck pick builds to land (`CargoHull.DeckPointOf`) `PutOnDeck` and `Step` take the plane on the deck's approach (`Boarding.DeckApproach`) and glide it onto `Boarding.Touchdown`, and `Release` lets it fly on from over the deck. The hook just left takes none until the plane is out of its volume. `Owners` are the factions and the gang's own Fortune Hunters (`CargoHull.Gang`). `Parts` are the pools standing on the hull; `Destroy` spends one through `AnimRuntime.DamageAt`.
`Fight` moves the hull to the enemy team and engages its broadside, which runs out and spares the plane, through `ZeppelinRuntime.SetTeam` and `SetCannonsEngaged`, the two writes a player's fire makes.
Read `Session/World/ZeppelinHooks.cs` next.

## src/UI/Labs/CourseLab.cs
The course editor lab (Shift+F3), built by `InspectionLabs.BuildCourseLab` in `--freecam` over a chapter world, open at launch
under `--course-edit`. A right-edge panel lists (a titled course as "title [name]"), opens, starts (its start at the camera) and saves courses to `CourseLab.Target`, a course opened from the game folder back there and any other to the build's `CourseDraft.SaveTarget`, the name field giving the file name, the title field (`course_title`) the title and a menu of checkable stock airframes (`course_planes`) the planes it admits.
A left click off the panels selects the course gate whose drawn part's box the ray meets, else places the chosen kind facing the
camera's yaw on the vegetation lab's world-triangle ray (no colliders in `--freecam`; over the sea it meets the sea-level sheet),
else falls through to the freecam's selection; a `CourseGizmo` handle claims a press first (`PressAt`). Motion (`MoveTo`) drags
a grabbed handle, else the held-H ground drag, else lights the handle under the cursor (never while RMB look captures the mouse).
Each `CourseDraft.Changed` rebuilds the `CourseVisuals`, the amber box and the `CourseSequenceOverlay`. A sequence panel has a flat
button row per entry (rebuilt only when `Course.Sequence` is a new list), Up, Down, Flip, Remove and Add again; a row click (`ChooseEntry`) eases the camera 0.6 s behind the gate on that entry's approach via `SpectatorCamera.LookFrom`, and a right click cancels it.

## src/UI/Labs/CloudLab.cs
The cloud lab (Shift+F4), built by `InspectionLabs.BuildCloudLab` in `--freecam` alone. A panel down the right edge holds
one slider per `Effects/CloudShadowPattern.cs` `Tune` field and the drift's speed and heading, each beside its saved value.
Every edit writes the `Effects/CloudShadow.cs` globals at once, so no shader rebuilds; the volumetric head taper and deck
shares reach `Session/World/VolumetricClouds.cs` on its next frame. A switch tints the shadows red, so the
pattern and its drift show plainly; the tint is never saved. A button steps the Volumetric Clouds option through off, quarter, half and full for the flight (`VolumetricCloudsSetting.TakeUnsaved`), unsaved. Revert to saved, and Save, which writes the chapter's entry
through `Effects/CloudShadowChapters.cs` into the source tree's file and is off in an exported build. The sliders edit one layer, named under the title: the entry's `clouds` block while the volumetric clouds stand, holding only what differs from the entry, else the entry itself. `FollowLayer` re-reads it when the word moves, the panel opens or a Save starts, and the shadows then take that layer's saved tune, dropping unsaved edits. The status line says
whether the shadows draw, since a clear or night mission shows none. A second column holds the volumetric clouds' look (`LookRows`, one slider per slab uniform, read and written through `VolumetricClouds.LookValue` and `LabSet`): `SaveLook` writes the options that differ from the weather preset into the chapter's `look` block. Either column's Save button runs `SaveBoth`, the tunes and then the look while a slab stands. Reset drops the live edits, and Copy puts them on the clipboard as the control channel's `cloud` verb takes them.

## src/UI/Labs/CourseDraft.cs
The course lab's edits, engine-free: the course, its selected gate and selected entry (the insertion point), and `Changed` after
each edit. `Place` adds a default-sized gate (`PylonWidthM`, `PylonHeightM`, `RingDiameterM`, a ring `RingAboveGroundM` up,
all TUNE) with a forward entry after the selected entry, or at the end, selecting both; `AddEntry` adds a pool gate again so,
either way round. `Select` sets the gate alone, so a world click keeps the insertion point; `SelectEntry` sets both.
`MoveEntry`, `Flip`, `RemoveEntry` (the gate stays) and `Delete` (every entry naming the gate) keep the selected entry valid.
Ids are `p`/`r` and one past the highest in use. `HeadingOf` is a camera basis's yaw on `SpawnPoint`'s convention; a ring
stores world Y, so `WithAboveGround`/`MovedTo` take the ground under it. `Centre`, `EntryNumbers` ("2, 5") and
`CourseGate.FlownWay` feed the overlay. `SaveTarget` is the shipped root from the editor build, else the game folder, null without one (`--det`); its overload sends a course opened from the game folder back there, Save off without one. `Rename` sets the file name, `Retitle` the title players see, `SetAdmitted` a plane in or out of its list (all eleven drop the list, and the last one stays).

## src/UI/Labs/CourseSequenceOverlay.cs
The course lab's drawing of the sequence over the world, redrawn on every `CourseDraft.Changed`. One `Label3D` per pool
gate (pooled) carries its entry numbers over the top of the gate's drawn bounds, at a fixed screen size and through the
ground, amber for the selected gate. One line-list `ImmediateMesh` on the selection box's unshaded through-everything
material joins the opening middles in sequence order, each leg with a two-barb head at its middle, and each entry draws a
short arrow through its gate the way it is flown; a leg between one gate and itself draws nothing. Nothing moves per frame,
so the gates' metre of idle bob is not followed.

## src/UI/Labs/CourseGizmo.cs
The course lab's move and turn tool on `CourseDraft.Selected` at `CourseDraft.Centre`: world X, Y, Z arrows (red, green, blue)
and a magenta heading ring, primitive meshes on unshaded materials drawn through the ground. `Fit` scales it each frame by
`ScreenScale` to a 110 px arrow at its depth along the view. `HandleAt` projects the arrows (past their inner fifth) and the ring
to screen polylines and `Pick` takes the nearest within 10 px, the lower handle on a tie; the hovered or grabbed one turns pale
yellow. An arrow drag moves the gate by `AlongAxis` (the axis point nearest the cursor's ray); the ring turns the heading by the
angle swept round the middle in its horizontal plane (`AngleAround`, `Turned`, wrapped to [-180, 180), Ctrl snaps to 15 degrees).
A pylon gate has no Y arrow and stands on the ground as an X or Z drag moves it; a ring keeps its world Y. Each drag step is
one `CourseDraft.Update`, which keeps the sequence list. Sizes and colours are TUNE.

## src/UI/Labs/DamageLab.cs
The damage lab that F19 toggles: one armour slider for the parts the data gives an armour pool, one
health slider per destroyable part, and a `PartFrac` reading of health, armour or the combined
scale the mirrored gauge dial is on. `ReadSliders` floors a part's armour once its health reads
short of full, mirroring the real armour-first path, and a `--damage=` preset takes the same route.
One panel with two hosts chosen by the injected `IDamageLabTarget`: one drives `DamageVisuals` on
a parked plane, the other writes the flown plane's real `PlaneDamage` through single-pool `Apply`
calls. Neither host reimplements the visuals. The flag's own behaviour is in [../cli.md](../cli.md).

## src/UI/Labs/WorldDamageLab.cs
The world damage lab (key F19) in `--freecam` and `--anim-lab`: the destructible pools of whatever
the selection holds, each with live HP, and a slider with kill and reset on the one a weapon hit
reaches, driving the anim runtime's damage and reset calls. `--debug-damage` is the scripted twin,
an ordered script rather than a token set, checked at launch by `SessionSpec`. Only the pool the registry resolves is drivable, since a
node can carry several; the rest are listed read-only with the reason, because driving a twin would
damage a pool nothing can ever hit.

## src/UI/Labs/AnimLab.cs
The `--anim-lab` debugger: a quiet world stage with a pinned seed, a fixed-dt clock, a transport
panel, a def picker, an `AnimTimeline`, a spectator freecam following the shared selection, and a
staged effect and crash anchor set so placeless on-call defs play at the camera. Interactive frames
draw each live transform-motion target interpolated between its last two sim poses, and sim poses
are restored before any step runs, so render smoothing never leaks into event held-pose seeding and
fixed stepping stays byte-identical. Puffer particle spread is unseeded, so same-step shots differ
in particle noise alone. The picker toggle is bound away from the camera's target key.

## src/UI/Labs/AnimTimeline.cs
The anim lab's authored-against-fired timeline, a custom-drawn control: authored blocks above, fired
ticks below, one lane per initial sequence, and a slanted first-firing connector meaning the
scheduler diverged. It re-derives the documented scheduling rule rather than calling the runtime's
own `SequenceRunner`, and that independence is the whole instrument.

## src/UI/Menu/PresentationId.cs
The identity a menu presentation registers under and `--presentation=` names: a value token
wrapping a non-empty string, compared ordinally, with `Original` (`original`) the shipped identity.
No option persists it; an unknown token falls back to Original rather than throwing. Off-engine coverage: `CSVM.Tests/MenuSeamContractTests.cs`.

## src/UI/Menu/IMenuPresentation.cs
One menu presentation: a screen graph plus its navigation, interaction, animation and cue
selection over the shared features. `Activate(host, destination)` shows it at the screen its own
graph maps the semantic destination to, `Tick` drives it over the host's seats, `Hide` takes it
off screen with its state kept, and `Deactivate` tears it down for good. A flight is a re-`Activate`
on the same instance, so cursors survive it; a presentation switch builds a fresh instance, which
is what discards transient state. The shipped implementation is `Original/OriginalPresentation.cs`
and the host is `MenuHost.cs`; the seam end to end, with the checklist a further presentation follows,
is [../menu-presentations.md](../menu-presentations.md).

## src/UI/Menu/PresentationRegistry.cs
Where presentations register: one factory per `PresentationId`, filled once at startup, duplicate
registration refused. `TryCreate` hands out a fresh instance and answers an unknown id with
false, so an unknown token degrades to the Original fallback instead of a throw.
Availability (the Original presentation's asset manifest) is decided before asking here; the
registry only says what exists in the build.

## src/UI/Menu/IMenuHost.cs
What the process-lifetime menu host lends the active presentation: `Features`
(`MenuFeatureSet`), `Audio` (`IMenuAudio`), `Seats` (one `IMenuInputSource` each, a live list the
join flow grows) and `Exit(MenuExit)`, the only way out. The host owns all four across
presentation switches; a presentation borrows them between `Activate` and `Deactivate` and keeps
no reference past that. The implementation is `MenuHost` below.

## src/UI/Menu/MenuHost.cs
The process-lifetime host, engine-free, one per `Launcher`: it owns the feature set, the audio
service, the seats and the exit sink across every presentation switch. `Select` settles which
presentation runs through `PresentationResolution.Resolve` over registration plus the owner's
availability answer from the `--presentation=` flag alone, keeps the pre-availability request for the startup log, and answers a
blank, unknown or unavailable request with Original and a reason rather than a throw; an unavailable Original stays selected. `Show` creates
the selected presentation once and re-activates that instance on every later call, so a return
from flight lands on the screens as they were left; `Tick` runs it only while `Shown` and not
`Held` (a dialog owning the pad, every seat primed once it goes), and `Deactivate` ends it and discards the features' transient state, the first half of a switch.

## src/UI/Screens/MenuInputSeat.cs
A seat's `IMenuInputSource` over one `MenuInput`: polls it and translates the result into a
`MenuCommands` frame (`Move`/`MoveX` to `MoveY`/`MoveX`, `Start` to `Join`, `Presets` to
`Contents`, `TextEntry` to `CapturingText`). Seat 0's wraps the keyboard plus every unclaimed pad
under `Menu/Original/PointerSeat.cs` (the same `MenuInput` is handed to `MenuSeatDevices`, which
binds the devices behind the seat); a seat a pad joined on wraps a poller bound to that one pad,
which is how `MenuSeatDevices.PadOf` reads the pad back. The seat itself carries only commands.

## src/UI/Menu/IMenuFeature.cs
The contract every shared menu feature implements. A feature is typed state plus semantic
operations for one area of play (configuration, validation, persistence, player setup, launch),
exposed as its own concrete members rather than a universal row/button/picture schema, so each
presentation decides how the operations are offered. `Discard()` drops unfinished setup when the
active presentation changes; persisted data survives.

## src/UI/Menu/MenuFeatureSet.cs
The host-owned registry of shared features, fetched by concrete type (`Get<T>`/`TryGet<T>`), one
instance outliving every presentation switch. `DiscardTransient()` calls every feature's
`Discard` and is the whole of what a switch discards, so anything a feature keeps past it is by
definition persisted data.

## src/UI/Menu/PaintVisit.cs
What the hangar's paint tab and the career's refit page hand the paint editor: the plane, its pattern, colours, decals
and paint job, and `Done`, which picks the job the editor was left on. `HangarFeature.PaintEditor` and
`CareerFeature.PaintEditor` open it. Both are null in a headset and without a paint folder, and no button then shows.

## src/UI/Menu/MenuNoticeFeature.cs
One notice the launcher posts for the player to read at the menu's next show: VR mode posts one
for the flat game it fell back to or a restart whose new process did not start
(`Launch/XrRelaunch.cs`'s `MenuNotice`, posted through `Launch/ProcessMenu.cs`'s `Notice`), and a
menu-launched flight one for an aircraft that flew without its bad `rig.json`
(`Mech3/Scene/PlaneRigPatch.cs`'s `PlayerNotice`). Each post adds its message to the pending notice as
a paragraph of its own, and a message already there is not repeated. Original
raises it as the one-button warning box (`OriginalShell.ShowNotice`); a presentation takes it once,
and a switch keeps one nothing has shown.

## src/UI/Menu/MenuCommands.cs
The device-neutral input seam: `MenuCommands` is one frame of one seat's semantic commands
(auto-repeated cursor steps, edge presses with `KeylessAccept` marking an accept no key gave, a `PreviousTab`/`NextTab` pair no source raises while it captures text, a `PreviousFilter`/`NextFilter` pair under the same rule, a `ScrollY` step that scrolls a list without moving the cursor, typed text and a paste, `OnPad` naming the side a hint words itself for, an optional window-pixel `MenuPointer` whose
primary button arrives as a press and an edge, marked `DoubleClicked` and `Shift` where the click was a double-click's
second or Shift was held, and whose secondary as a held state driving no command of its own), and `IMenuInputSource` is the per-seat producer (`Poll`/`Prime`/`CapturingText`). A
source is not synonymous with a pad: keyboard-plus-unclaimed-pads, one claimed pad, a mouse or a
future HOTAS/HOSAS binding all sit behind this contract, and a presentation never reads a device.
The implementations are `Screens/MenuInputSeat.cs`, `Original/PointerSeat.cs` and `MenuIdleSource.cs`;
the seats themselves are the `PlayerSetupFeature`'s, claimed by source identity.

## src/UI/Menu/MenuIdleSource.cs
An `IMenuInputSource` with no device behind it: labelled "no device" and idle every frame. The
screenshot aid that seats extra players on a one-controller machine joins one per seat, so the
shot is deterministic and every seat still has a source to claim; each instance is its own claim,
since a claim is an identity. Read `MenuCommands.cs` for the seam and `PlayerSetupFeature.cs` for
the seats it is claimed by.

## src/UI/Menu/IMenuAudio.cs
The shared menu audio contract: a presentation requests a `MenuCue` by semantic name, starts or
stops narration at moments it owns, and states through `PreviewMix`/`EndMixPreview` the mix a page
that sets one stands at and which `MenuMixLevel` a frame moved; the service owns resolution,
playback, volume, the buses and the handoff into a launching session. The host implementation is
`MenuAudioService` (`src/Launch/MenuAudioService.cs`).

## src/UI/Menu/MenuExit.cs
The one typed way out of the menu, handed to `IMenuHost.Exit` and consumed by `Launcher`:
`LaunchExit` (chapter, per-seat `MenuSeatChoice`, `MenuMode`, optional `InstantActionDef` with the wingmen's edited fit beside it, and for Dogfight, a lobby Stunt Race or an Instant Action course race a `VersusRules` of kill target, minutes, lives, auto-respawn and the lobby type that an explicit `--vs-kills=`/`--vs-time=`/`--vs-lives=`/`--vs-no-respawn` beats, and the join board's bot rows a local Dogfight run carries as `Bots`, as a local Stunt Flying run does only with the Race Bots toggle on, and a Stunt Flying run's authored `Course` name with no def),
`CampaignMissionExit` (profile, `cm_sequence` position, per-seat choices), `CareerSortieExit` (the accepted contract, the wingmen, per-seat choices, and on a co-op host the wire and each guest's wingman seat), `CareerGuestExit` (a co-op guest's flight of its host's career sortie in the seat it was given, with the host's chart and orders as it followed them), `CareerFlyAgainExit` (a failed sortie's FLY AGAIN on its debrief, which the launcher's `RestartSession` takes), `QuitExit` and
`OptionsApplyExit` (the graphics-mode and difficulty words, the six display settings, the four volume levels, the gameplay switches, VR mode and the headset's render scale and vignette, null where never set).
An applied choice rides the exit rather than being saved by the screen that took it, and a screen
hands back the settings it does not show; none of the twenty-one is defaulted, so a page cannot hand back a null it never read, and a field no screen offers any more is dropped rather than left riding as a null the consumer would save. A custom
plane rides the exit as a resolved `CustomPlaneDef`, never a store name. Presentations never construct
sessions. The return side is `MenuReturnDestination`; the exit table and the scans holding the seam: [../menu-presentations.md](../menu-presentations.md).

## src/UI/Menu/DisplaySettingRows.cs
How the monitor, size, display mode and V-Sync read as rows, shared so the VIDEO page and the options store cannot disagree
about a saved value: one label per `DisplayWords` entry in that order, since a row reads and writes the store word by index,
plus the forgiving reads (an unknown word is the setting's own default, a size the screen does not offer is the
screen's own) and the wrap a sideways step takes, which the word rows share. Under a `Pinned` display mode the size row reads the screen's own size
whatever is saved. A word setting's labels, detail and offered words are its own descriptor's (`Utils/WordSetting.cs`). The VR mode row's description says it is Windows only where the VIDEO page holds it dead off Windows, and the headset's render-scale and vignette rows carry their own fixed descriptions. The
screens and the sizes are enumerated per machine by `Utils/MonitorSetting.cs` and `Utils/ResolutionSetting.cs`.
Engine-free, so the rules test without a screen (`CSVM.Tests/DisplaySettingRowsTests.cs`).

## src/UI/Menu/OptionsChoices.cs
The settings an Options screen stages before the apply, one instance per screen, and the rules that couple them: a `Pinned`
display mode freezes the size (the saved size kept), a registered word setting stages in `Words` (`Pick` runs its partner rule, as FSR 2.2
clamps the render scale; an Enhanced-only one is `Live` under `Enhanced` alone).
`Load` takes an `OptionsDef` (null for the shipped defaults) and `ToExit` hands every setting back as the `OptionsApplyExit`,
VR mode and the headset's render scale and vignette among them, three settings outside the registry.
Original's `OriginalOptionsScreen` shares one instance among its Game Options, AUDIO and
VIDEO pages, which read and write the values and the `*At` and `At` positions from their own authored rows. The screens and sizes come from
readers handed in, so it tests engine-free (`CSVM.Tests/OptionsChoicesTests.cs`).

## src/UI/Menu/MenuLayout.cs
The runtime reader of `menu_layout.json`, the decoded menu layout `Extraction/RofFiles.cs` makes, engine-free in the shared namespace. `TryLoad` answers a missing or unreadable file with
null and a reason, never an empty layout; `Parse` builds the typed model of screens, widgets, the
file-wide macros, the `ScriptToExe` navigation edges, the script-named external assets and the
missing art. A `MenuLayoutWidget` keeps every field's resolved string beside the raw macro token
and the decoder's derived readings, and its typed accessors consult the artifact's own per-type
kind table and refuse a field of another kind, so the reader carries no field table of its own.
Schema, kinds and the extraction stamp: [../formats/menu-layout.md](../formats/menu-layout.md).

## src/UI/Menu/HangarFeature.cs
The hangar as a shared engine-free feature in the host's feature set: the rules and the store
operations a presentation walks, one build at a time. `Open` takes a `CustomPlaneStore` and an
optional `IHangarWallet` (what `CampaignWallet` implements: funds, affordability, airframe
availability, the owned builds, purchase and sale); the three starts pick how the scratch plane
begins, the per-tab operations clamp and report change, and `Refusal`, `CanCommit`, `Bill` and
`Commit` are the purchase gate and the write. An airframe at rest is seeded from its stock fit through `Flight/Hangar/CustomPlaneBuild.LoadStockWeapons`, which takes its per-wing hardpoint counts from `Loadout.WingCounts`, so a stock plane's cells are the ones it hangs. It also owns every label the screens write, the wallet
line, the would-be cost behind the mark on an over-priced row, the name rules, and `Discard`, which
drops the build and touches nothing saved. `RenameSaved` renames a saved plane with no build open, and `DeleteSaved` keeps one that `CampaignOwner` says a campaign player owns. The scratch plane's paint members call the rules in `HangarPaint.cs`. `OfferedAirframes` is the rows the airframe list shows, over a wallet only the unlocked ones. Every airframe it takes is a row of `AirframeRows`: the stock ids 0-10, then each plane mod (`Mods`, else `ModPlanes.Current`), which a pick stores as the mod's id beside its parent's id and whose defaults are `ModPlane.StockLoadout`; `Price` and `ScratchStats` price a build on its mod's row. `StartFromSaved` opens a saved plane as a copy to edit, which `CanEdit` allows wallet-free on any plane the campaign does not own; its commit writes back over the plane, or under a new name moves the file (`Renames`). `Refusal` keeps every commit, a new build's too, off another plane's name. `ImportOriginalPlanes` copies the original game's saved planes (the folders `OriginalSaves` answers at each press) into the wallet-free store it is handed through `CustomPlaneRecord.ImportInto` and answers the line to show. Economy and strings: [../org/hangar.md](../org/hangar.md).

## src/UI/Menu/HangarPaint.cs
The paint rules over any `CustomPlaneDef`, stateless: which patterns and paint jobs a build is offered (`WearablePatterns`,
`PaintPicks`), what it wears (`PaintOf`, a `PaintChoice`), and the setters for the paint, a slot's colour, shade and decal.
Each setter clamps and answers whether anything changed. `HangarFeature.cs` paints its scratch plane through them, the
career's refit (`Original/CareerRefitPage.cs`) an owned plane.

## src/UI/Menu/HangarDescriptions.cs
What one Plane Construction tab's description box holds, engine-free and presentation-neutral: a
`HangarInfo` of the figure lines, the heading over the prose and the prose itself, one composer per
tab. Each fills the tab's own shipped figures string from the decoded economy and appends the
component's prose row where the component has one, then splits the result at the string's own blank
line, so the heading is the shipped text's and never a literal here. A component with no prose row
leaves it empty and an unpicked engine or gun slot is prose alone. `Body` joins the three back into
the one string a box scrolls through. The string ids, the figure
arithmetic and which tab reads which block: [../org/hangar.md](../org/hangar.md).

## src/UI/Menu/CampaignFeature.cs
The campaign as a shared engine-free feature: the state and operations a presentation reads and
write, with neither one's screen shell in it. `Open` opens a campaign over a `CampaignProfileStore`;
`OpenGuest` opens a co-op guest's with no profile, on the host's mission and stock hangar, writing
nothing and standing on the pick the network door kept, `GuestCoopFit` is its ammo pick as the wire carries it, and `GuestPickOf` each of its players' picks, a further player's from the field. The roster operations create, seat, delete and record the last-played player in the
original's own words; the mission operations settle which `cm_sequence` entry the screens after the
cabin are about, with its briefing, wingman flag, per-slot change-plane rules, story aircraft and the planes its pilot may fly (`PilotMayFly`, any autogyro on mission 17, a remake-only rule);
the writes save the loadout, planes, memento (refused unless held), an exported build and the
mission exit, whose seat flies an owned mod plane as the mod's node (`ModSet`), a co-op host's too; a hangar word's build names its mod's row of `ModSet.Wire`. The co-op runs through it: `OfferCoop` is a host's word to its guests each frame (advert, hangar, board, debrief result), `CoopLaunchWaits` its wait on every guest's Ready, and `OpenCoopGuest`, `FollowCoopHost` and `CoopGuestExit` a guest's campaign, pick and launch behind its host. It carries the host's `ChapterCinema` and `ClosingCinema`. Read `CampaignFlow.cs` next.

## src/UI/Menu/BriefingScript.cs
The briefing reveal script, engine-free: the `Briefing.zrd` reader (`BriefingDialog`,
`BriefingState`, `BriefingStep`) and `BriefingReveal`, the interpreter that runs a state's
twelve-opcode beat sheet against a caller-advanced clock, blocking on an authored wait and on the
narration's cue times and keeping each element's opacity, rotation and position as its tweens
land. Elements come out in placement order, which is draw order; with no cue points every marker
releases at once, so the map finishes under the narration rather than a timing being invented.
Opcodes: [../formats/briefing.md](../formats/briefing.md). `ParseScript` is shared with
`EscapeDialog`, whose two scripts add only `Cycle`, the load screen's propeller.

## src/UI/Menu/EscapeDialog.cs
The reader behind the pause screen and the campaign load screen: one dialog's chart sheet with its
source crop and world window, its memento slot and its beat sheet, plus the block every dialog
borrows, which is the objectives parchment, the two icons the pause screen places by world position,
the four button strips and the cursor the screen is pointed at with. `escape.zrd`, `ia_escape.zrd`
and `Loading.zrd` read through it, and `Settled` runs a beat sheet out to the still either screen
draws. `EscapeMap.TryProject` is the world window: world X across, negated world Z down, false rather than a clamp for a position off it.
⚠ The `CLIP` is a rectangle in the bitmap and not on the screen, and every `WORLD` bound is
truncated toward zero, both of which the type's own members say. [../org/pause-screen.md](../org/pause-screen.md).

## src/UI/Menu/BriefingObjectives.cs
The briefing's parchment note, read from a mission's own `objectives.zrd`: every `IDENTITY`
carrying a message key, ordered by priority ascending, which is the list an `Objective id index`
opcode indexes 0-based. Each line also carries the `OBJECTIVEn` block it was read from, the number
the objectives runtime answers about, since priority is the note's row order and nothing more.
Takes the reader rather than a path, so it resolves without an extraction, and leaves an unresolved
key visible as its raw `MSG_*` symbol rather than inventing English. Why keyless entries are not
lines, and why file order is not the order, are recorded on the type itself.
Decode: [../formats/objectives.md](../formats/objectives.md).

## src/UI/Menu/CampaignBriefing.cs
One mission's briefing as the campaign feature holds it: the `cm_sequence` entry, the
`BriefingState` its formula names, the narration wav its sound resolves to, the objectives note,
the messages the buttons are labelled from, and the running `BriefingReveal`, whose progress is
feature state. `Load` reads everything once and degrades to a briefing with no state on a broken
or absent extraction; `Advance` and `Restart` are the presentation's, called on its own clock and
on REPLAY BRIEFING, and when to draw stays the presentation's business. `BriefingScript.cs` and
`BriefingObjectives.cs` sit beside it, since a reveal is authored campaign data every presentation
runs identically rather than a drawing.

## src/UI/Menu/CampaignWallet.cs
The seated campaign profile as the hangar's `IHangarWallet`, built by `CampaignFeature.Wallet()`
for the cabin's Plane Construction and null on every wallet-free door: the funds and the
affordability answer, the airframe availability threshold against campaign progress (a mod build's `ModPlane.CampaignAvailability`, its `unlock`), whether a
plane is a reward and whether it may be sold, the owned builds resolved to their stored build or
their award template or the campaign's starting spec, the sale price, and the purchase and sale
writes that move the funds, the ownership record (a mod build's id beside its parent's) and the build together.
Off-engine coverage: `CSVM.Tests/CampaignWalletTests.cs`, `CSVM.Tests/ModPlaneCampaignTests.cs`. The thresholds, prices and decoded comparisons:
[../org/hangar.md](../org/hangar.md).

## src/UI/Menu/TypedCheat.cs
One screen's typed-word latch, the rule the cabin, the scrapbook contents and the plane
construction hub share in the original: a left click inside the script's authored region gives it
the keyboard, each character that follows extends a buffer, and the first character that leaves the
target word's prefix empties the buffer outright so a mistyped word starts again from its first
letter. The compare is case-sensitive, arming and disarming leave the buffer alone (the script's
`focus` moves only the caret), and reopening the screen resets both. Off-engine coverage:
`CSVM.Tests/CampaignCheatTests.cs`. The words, the regions and the script lines:
[../formats/campaign-screens.md](../formats/campaign-screens.md).

## src/UI/Menu/CampaignCheats.cs
What the original's four menu cheats leave switched on, carried by `CampaignFeature` so both
presentations read one answer: the cabin's mission pull-down and the mission it stands on, the
gallery reveal (the engine's `fViewAll`, 24 spreads whatever the campaign position), the
unlock-everything flag (`fAllowAll`) that the hidden pilot name sets, and the words and money
constants themselves. Closing a campaign drops the pull-down and its pick; the two engine globals
stay, because the original clears neither short of leaving the game. Off-engine coverage:
`CSVM.Tests/CampaignCheatTests.cs`.

## src/UI/Menu/CampaignAidProfiles.cs
The scratch profile store the campaign screenshot aids read, in the shared namespace so every
presentation's aids seat one player: `%TEMP%\CSVM\menu-aid-profiles`, emptied on every open,
seeded with two players when asked, the first progressed through the campaign's first three
missions with every objective bit set, plus the scratch build store the export aid writes into.
`OriginalPresentation`'s `campaign-*` aids read it; nothing here can reach
`user://Profiles` or `user://Planes`.

## src/UI/Menu/Original/OriginalShell.cs
The Original presentation's screen graph (`CSVM.UI.Menu.Original`), engine-free over `MenuLayout` and the shared Free Flight, player-setup,
Instant Action, hangar and campaign features, with the art measurer and the flight-devices answer injected. It owns the top level composed
from `[MainMenu]`'s own rows, the remake-only local lobby behind the Free Flight and Dogfight doors, the Options hub over the decoded Preferences chrome, and the messagebox
idiom every refusal and confirm goes through, whose box is the one `OriginalShellDialog` it holds beside its `OriginalCheats`; the seat rules and the credits screen are its own partials, below, while the campaign, hangar, Instant Action, join-board, local lobby and option families stand outside them as `OriginalCampaignScreen.cs`, `OriginalHangarScreen.cs`, `OriginalInstantActionScreen.cs`, `OriginalJoinBoard.cs` (behind the top level's remake-only JOIN BOARD door), `OriginalLocalLobby.cs` and `OriginalOptionsScreen.cs`. Each is held as one `IOriginalScreenModule` in a list and reaches back through `IOriginalScreenHost` (`OriginalScreenHost.cs`); `ModuleFor` answers which module owns the screen showing, so `BuildRows`, `Lists`, the sideways step, the dropdown close, `Activate`, `Back` and `Compose` name a module through that one lookup rather than a field and a screen-range check per family, and `Campaign`, `Hangar`, `InstantAction`, `JoinBoard`, `LocalLobby` and `Options` are the typed accessors the presentation and the suites read module-specific state through, the seat walk and the shell's own hangar and seat-strip members reaching campaign state through the first of them. `Step` applies one seat's frame, no typed text, open-list step or unbind reaching the screen under a standing box, a cursor press that changes no value moving the focus through `OriginalFocus.cs`, `Compose` is
the screen as a `ComposedBoard` whose backdrop takes a section's `movie` row at its bottom, and every page's row kinds live here,
`OriginalSlider` among them. A pointer press arms a row and only the release still on it activates (`ArmedKey`), on an edit box taking the
caret alone where Accept in one reaches the screen's own commit; the pointer's bitmap answers an enter or leave; and a film
in front of the board takes every frame, the tail of the press that ended it included (`CinemaFilm`). `CopyWay` is the device the seat last moved, which a host's copy hint names. `OriginalRow.HitTest` is the pointer's row, the last listed row under it winning, and a hit on an `OriginalRow.Cover` (a laid page's area) answers none. A `ScrollY` step (the right stick) moves one of the screen's `Lists` a row, the one the focused row stands in, else the first that runs past its window, and leaves the cursor where it stood; no step while a messagebox stands. `Logbook` is the career's 16:9 router (`OriginalLogbookScreen.cs`), built only with `logbook` set and listed ahead of `Career`; a frame's `PreviousTab` or `NextTab` edge goes to its `StepTab` while no box stands, and a step that moves takes the place of that frame's Accept and Back. Screen by screen: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalRest.cs
When the shell may answer a frame without building its rows. A rest begins at the end of a whole frame that asked for nothing
(`MenuCommands.Silent`, a pointer lying still with no button down) and changed nothing. It holds while the next frames ask for nothing either and
the `OriginalStand` (the screen, the messagebox, whether a network box asks, the focused row) is the same. In a rest `OriginalShell.ApplyFrame`
returns before the rows and `FocusedKey` answers the key kept here. No row list is kept, so a press always meets rows built in its own frame.
⚠ Whatever changes a screen's rows outside `ApplyFrame` has to go through `OriginalShell.Report`, which ends the rest as `Compose` does: `StepNet` reports the door's
`Revision` and the tickers behind it, and `OriginalPresentation.Tick` and `PausePreferences.Drive` hand in what moved before the seats run. In a rest
`FocusedKey` answers an unreported row's old key until the next input. `CSVM.Tests/OriginalIdleFrameTests.cs` holds each kind of input to a build of its own.

## src/UI/Menu/Original/OriginalShellDialog.cs
The standing messagebox as a type of its own, which the shell holds one of: the `OriginalDialog`/`OriginalDialogAnswer` pair,
the `DIALOG:*` answer keys (`OkKey` and its three siblings, which `OriginalShell` restates as `DialogOkKey` and the rest), the box
standing (`Standing`) and the focus its raise took (`FocusBefore`), `Raise`, `Take` on one answer, `Close`, the answers' `Rows`
at the messagebox slots and `Compose` over the screen's own picture. It holds no screen and no cursor: the shell's `RaiseDialog`
hands it the focus (the standing box's own `FocusBefore` for a box raised over one on the same screen) and moves the cursor onto the first answer, and its `AnswerDialog` puts the remembered focus back before the
answer runs. The rollover frame is the pointer's alone, the cursor's answer marked with an outline three pixels clear of the strip.
An answer plaque is sized through `Boards/StripMeasure.cs`, so the box reaches into no module; every module only raises, and a door onto a new screen closes the box it left behind. `Shift` moves the box and its answer rows right by half a wide board's extra width, centring it over a 1067-wide career screen; the shell sets it from the board it composed, the board the pointer maps through too. [../org/campaign-board.md](../org/campaign-board.md).

## src/UI/Menu/Original/OriginalScreenHost.cs
The two sides of the seam between `OriginalShell` and a standalone screen module. `IOriginalScreenHost` is what a module reads off the shell and
calls back into it for: the screen showing, the per-screen focus cursor every family shares, the pointer's row and position, how the row being activated was pressed (`Press`, an `OriginalPress`: by the pointer, a double-click, Shift held; a plain key press by default), the device a copy hint names, the first seat's control for an action (`Hint`: the `OriginalShell.Hints` the presentation hands over from seat 0's `MenuInput.Hint` on its active side alone, empty by default), whether a dialog stands,
the string table and the art measurer, the hangar door, its plane list and its plane import, the seat strip and the shell's own plate-row rule, the film a cinema plays in front of the board and the one
frame a screenshot aid replays, and the crossings into another family (the hangar a Build door opens, the walk FLY MISSION begins, a campaign resume, a roster re-read, the mission the cabin's typed cheat launches). The shell implements it explicitly, so the narrower vocabulary stays
the modules' own, and each module's tests implement it as a fake and build the module with no shell at all. `IOriginalScreenModule` is the other
side, what the shell calls on a module: `Owns` plus the seven dispatch members (`BuildRows`, `Lists`, `StepSideways`, `CloseDropdown`, `Activate`,
`Back`, `Compose`). The shell holds its modules as these alone, so a further family is one more entry in its list and no new dispatch arm.

## src/UI/Menu/Original/BoardLayers.cs
The eight lists a `ComposedBoard` is built out of (backdrop, fills, pictures, strokes, lines, plaques, notes, overlays) gathered into one collector, so
every composer in the Original presentation takes one parameter instead of the same eight in an order of its own. It is lists and nothing else: no
drawing rule, no clear, since the shell builds a fresh set per compose and hands them to the board. A composer adds to the layer its shape belongs to by
name, which is what keeps a misordered argument list from moving a shape between layers; draw order stays the board's own and is not this type's to
state. `Revs` and `Pivot` turn the layers `AddPage` lays: a card thrown on a chart, which `CareerLogbookChrome.Card` makes. `Linear` lays them sampled smoothly though square (`BoardPanel.Linear`), as the refit's halved blueprint picture is. `Add` takes a whole `ComposedBoard`, the shared component's page, each shape to its own layer. A helper that writes one layer still takes that one list, so its signature names the layer it writes and no reader has to open it to find out.
The seam that carries it across the shell/module boundary is `OriginalScreenHost.cs`, and the board it fills is `ComposedBoard.cs`.
`AddPage` lays a page composed into its own `BoardLayers` over everything added so far (the open log over the chart): an optional full-board dim fill, the page as one `BoardPanel` carrying all its layers, then the page's own overlays. The page covers every layer of the screen, text included, and an overlay added after the call (the messagebox, the pointer) covers the page. `AddMoving` lays a panel that follows a clock and keeps its composer as the panel's `Repose`, which reads only the clock and what holds until the next compose.
Hits are the rows' business: the page lists an `OriginalRow.Cover` over its area after the screen's rows and before its own, so a press on the page reaches no row under it. The wheel and a slider's grab see no cover, so a page leaves a screen list or slider under it out of its rows. `PageOverlayProbe.cs` is the test board. `Scale`, `Shift` and `Fade` are the page's growth about `Pivot`, move and opacity; `AddPage` hands all three and its turn on to the pages already laid into it (`Within`), so a page laid into a turned card turns with it (a sortie clipboard turning as it curves in) and needs no turn of its own.

## src/UI/Menu/Original/PageOverlayProbe.cs
The test board behind `--debug-page-overlay`, engine-free: five paper notes with titles, list text and plaques on the wide table, one wholly under the
log and one across its left edge, the log laid over them through `BoardLayers.AddPage` with its own lines, list and plaque, and a dialog panel over
both. `Rows` lists a row per note, the log's `OriginalRow.Cover`, then the log's plaque, which `PageOverlayTests` hit-tests. No screen draws it; it
shows the mechanism before a career page uses it.

## src/UI/Menu/Original/OriginalWidgets.cs
The layout-widget readings more than one Original screen module needs, a file-level static because a module is a sealed class of its own and a rule
two of them follow can live in neither: the slot number a numbered widget key carries (`AR_D_POINT2`, `OL_D_AMMO1`, and the same key behind a
`<key>:<index>` list row), where a section's background pane lands on the board, which for art smaller than the board is the centre its own
script sets rather than the corner it is authored at. What a strip or a plaque measures is `Boards/StripMeasure.cs`'s.
The rows a screen drawn by the shared board component carries are here too, read off an `ICampaignPage`, because the campaign module and the shell's
per-seat aircraft screen build them the same way, with `ENTRY:` naming a scrapbook row the pointer only highlights. A pane that fills the board centres onto its own corner, and one authored away from the corner
keeps it. Each module binds its own measurer to the pane rule once, so no call site carries one. The open-dropdown window rule is the other such
reading, on `OriginalDropList.cs`.

## src/UI/Menu/Original/OriginalCheats.cs
The three typed cheats of the Original presentation as a type the shell holds one of, over the `gui_char` bodies of `PASSENGERCABIN.SCRIPT`,
`SCRAPBOOK_TOC.SCRIPT` and `PLANECONSTRUCTION.SCRIPT`: the authored region of each screen, its own `TypedCheat`, `Arm` for the primary-button press
the shell reads off the pointer before its row hit test (the secondary button belongs to the credits line alone), `Type` for the characters the
shell routes here instead of to a screen's edit box while `Typing` holds the keyboard, and what a completed word fires through `CampaignCheats` and
`CampaignWallet`. It is built over the two modules whose screens carry the latches, reading `Campaign.Cheats`, `Hangar.IsHub` and `Hangar.OpenWallet`;
the screen showing is an argument, never a field. The campaign module reads the cheated mission back through `IOriginalScreenHost.CheatedMission`,
which the shell answers with `Mission`: the cabin's NEXT MISSION reads and empties the buffer, so the press after a cheated launch is the ordinary
one, and the shell's every screen change calls `Reset`. Engine coverage: `menu-original-cheats`.

## src/UI/Menu/Original/OriginalDropList.cs
The one rule every open dropdown of the Original shell follows, held as the file-level `OriginalDropLists` because every page standing on it is a
standalone screen module of its own: a page hands over its key, its items, the box the list hangs
under and the layout widget behind it, and takes back the windowed rows, the `ListWindow` for the pointer and the write that scrolls it. The
window is the widget's authored `TotalDisplayed` clamped to the item count, so a short list is exactly as tall as its items and carries no
chrome. Every item is a row keyed `<key>:<index>`, the ones outside the window built but hidden, since the rows are the hit-test surface and a
dropped row would let a pointer hit what it cannot see; a scrolling list adds `<key>:up` and `<key>:down` in an arrow's width of its own right
edge and hangs the thumb between them. The Instant Action module's two screens and the Game Options and VIDEO pages (through `OriginalOptionsChrome.cs`) come through here;
`OriginalHangarScreen.cs`'s list does not, its arrows being the closed box's `DropUp`/`DropDown` art. `ComposeOpen` draws the multiplayer pages' open list (the Lobby's and the bot panel's) in their cream box, with one face and one ink rule per page. [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/SliderControl.cs
The Original shell's continuous control: a pointer's hold-and-move over a slider row, and the
sideways step that moves one from the keyboard or the pad. It is the shell's second hold-and-move
and keeps a hold of its own, the list thumb's being the first; the shell gives the thumb first
refusal each frame and consults this one only when no list holds, so neither drag can be continued
as the other. `Drive` reports a slider holding the pointer, which is how the shell knows a click was
spent and activates nothing under it. A row declares its slider through `OriginalShell.cs`'s
`OriginalSlider`; this class knows a track and a value and nothing about the setting behind them.

## src/UI/Menu/Original/OriginalFocus.cs
Where a pad or arrow press moves the focus on any Original screen, once no slider, network box or
module took it as a value. `Step` hands the live rows on screen to `Boards/SpatialFocus.cs`, so
neither row order nor `Column` decides a walk, though `OriginalRow.UpTo`/`DownTo`/`LeftTo`/`RightTo` name a
live stop the press that way takes first. `IsStop` names the rows that take the cursor: a list's scroll arrows,
the rows on its `ListWindow`'s bar, take none where the window holds rows to walk. A band of value
rows alone (`TakesValue`: dropdowns, radios, sliders) lets a wrapping press out through
`SpatialFocus.Leave`. `Move` adds the scroll: a vertical press running off a list with more rows
that way moves its window one row and lands on the row now standing where the focus stood.

## src/UI/Menu/Original/OriginalOptionsScreen.cs
The form behind the Options hub's four doors, one standalone `IOriginalScreenModule` standing five page modules (below) over the decoded
`[@GameOptions@]`, `[@Audio@]`, `[@Video@]`, `[@ControlsPrefs@]` and `[@Keys@]` sections; the hub itself stays the shell's. It keeps the frame
(the hub's logo behind every page), the page switch (the one page whose `Screen` is showing answers every dispatch member) and each page's
ACCEPT CHANGES and CANCEL CHANGES, routed to that page's `Accept` and `Cancel` before any other row reaches its `Activate`. Its `IOriginalOptionsPage`
is the page-sized sibling of the module seam, and `IOriginalOptionsForm` the narrow way back a page has: `Apply`, the one `OptionsApplyExit` the three
settings pages' shared `OptionsChoices` hands back, and `Leave`, back to the hub with the edits dropped. `ScreenOpened` re-reads the saved settings into
that instance, so a page carries the settings it does not show and only `LiveSettings.Persist` writes the store. The shell exposes it as `Options`, and
`OriginalOptionsTests` drives it over a hand-written host. Rows and readings: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalOptionsChrome.cs
What every options page stands on, held once so no page restates it: a section's button strips at their measured size, the ACCEPT CHANGES and
CANCEL CHANGES pair as strips or as the shell's labelled plaques, the slider row and its press region, the open-dropdown rule
(`OriginalDropList.cs`) and the dark option list drawn over a page, the plate, the page title, the eight-state checkbox and the row type sizes
(14 for a title, 12 for a description or an item). It holds no page's state and reaches the shell only through `IOriginalScreenHost`, which it
also hands each page as `Host`. Its pages are `OriginalGameOptionsPage.cs`, `OriginalAudioPage.cs`, `OriginalVideoPage.cs`,
`OriginalControlsPage.cs` and `OriginalKeysPage.cs`; the form is `OriginalOptionsScreen.cs`.

## src/UI/Menu/Original/OriginalGameOptionsPage.cs
The Game Options page: the original's own Difficulty, Default View and Auto Head Turn rows (the difficulty tiers, the three views its decoded
`GO_D_VIEW` list names and the head-turn switch) plus the remake-only Next Target and Rumble rows, one table whose entry is a key, a title, a control
and the store field it reads and writes. The plate grows one whole 62-pixel band per row past the three the art is painted with, tiled from the band
between its own seams so the border art survives, the two plaques moving down with it; a dropdown takes a band to itself and the checkbox rows pair
from the top of their run where the canvas caps the growth, each checkbox title on its box's centre line, the descriptions spread evenly down their
window, and a single tightened pitch is the fallback. It stages its five settings in the form's `OptionsChoices`, shows them as `*Choice`, and leaves through the form's `Apply`.
Two open lists end in an item that names no value: Modding Folder's asks for the folder dialog (`TakeFolderRequest`) and HUD Layout's Edit Custom asks for the layout editor
(`TakeEditRequest`, a saved edit staging Custom through `TakeSavedCustom`), which `OriginalPresentation.cs` opens over a flight-less preview and `PausePreferences.cs` over the flight.

## src/UI/Menu/Original/OriginalAudioPage.cs
The AUDIO page: four slider rows over `Utils/AudioMix.cs`'s 0..100 on the authored pitches 58, 57, 53 and 53, Master taking the In-Game Music row
because a slider reaching zero is that checkbox in one fewer widget, and Sound Quality left out. A slider answers no Accept (`SliderControl.cs`).
`PreviewMix` is the mix the open page stands at and `TakeMoved` the level a frame moved, taken once, the host applying and sounding them; `PoseMix`
is the screenshot aid's four distinct levels. It stages the four levels in the form's `OptionsChoices`, shows them as `*Choice`, and leaves through the form's `Apply`.

## src/UI/Menu/Original/OriginalVideoPage.cs
The VIDEO page, the Game Options table's shape over the authored Video rows: the monitor and Resolution rows enumerated per machine
(`Utils/MonitorSetting.cs`, `Utils/ResolutionSetting.cs`, that row dead under borderless, which owns the size), Display Mode, V-Sync, Render Scale and
Anti-aliasing over `Utils/OptionsStore.cs`'s `DisplayWords`, and Enhanced Graphics on the Shadows checkbox whose gate it owns. Render Scale stands on
the Objects Detail line and Anti-aliasing on the Lighting Quality line (whose `VP_D_DLight` authors five items), picking FSR 2.2 narrowing the scale
list to 50..100 on the spot; Shadow Quality (`Utils/ShadowQualitySetting.cs`) stands on the Texture Quality line, dead while Enhanced Graphics is
clear. The three word rows bind to their registered setting by key, which gives their words, labels, description and gate; the titles and
places are the page's. The pin, the FSR clamp and the Enhanced gate are `OptionsChoices`', the form's shared instance, which also carries the other word settings unshown. VR Mode is the scrolled dropdown window's last row, live on Windows alone. While a headset is live (`Headset`) the comfort vignette and VR render scale (`Utils/VrVignetteSetting.cs`, `Utils/VrRenderScaleSetting.cs`) take Display Mode's and V-Sync's places in the window, whose words ride the apply unshown.

## src/UI/Menu/Original/OriginalControlsPage.cs
The CONTROLS page over the shared `ControlsFeature`: the seat chooser on the Controller Type row, the authored Mouse Sensitivity slider over
`Bindings/SensitivityScale.cs`'s levels, the flying-scheme chooser on the Mouse panel's title line (the right half of the seat chooser's column,
stopping above the slider's press region), then a third panel holding the control-scheme and chase-camera choosers in the same column, and the KEYS AND
BUTTONS door, which opens `OriginalKeysPage.cs`. The third panel is the plate grown by one band of its own art (`PlateBandY`, `PlateBandHeight`, the
Mouse panel cut inside the dark gaps around it), which takes the door, its description and the plaques one band down. Its edits are staged in the feature, so
ACCEPT CHANGES writes the keymaps and CANCEL CHANGES and Back drop the visit, a pending steal going first; both then leave through the form's `Leave`.

## src/UI/Menu/Original/OriginalKeysPage.cs
The KEYS AND BUTTONS page over the shared `ControlsFeature`: seven category tabs (`ControlTabs`, the Throttle tab ending with the port's Throttle
(lever) row after the original's eleven), one action list under its heading in the listbox's own window, and each row's key and pad controls in the
two authored columns (the first in Control A, the rest in Control B) with its stick controls in the port's Stick column between them
(`KeysStickColumn.cs`). A cell press arms a capture on that row's action and slot, a Stick cell a stick-only one, and the shell swallows the frame
while one runs; `ClearCell` is the clear gesture. The exit pair writes or drops the visit and returns to CONTROLS, and `SyncWindow` keeps the
window over the cursor at the end of a frame.

## src/UI/Menu/Original/OriginalCredits.cs
The credits screen, the shell's partial over the decoded `[@Credits@]` section behind the top
level's fifth row. The section is three widgets: a full-screen background pane, ABOUT and the DONE
plaque. The credit names are painted into the background art, so the pane is the whole composition
and the two buttons are drawn over it by the shell's row loop. DONE and Escape both land on the top
level, the plaque's own `ScriptToExe` and what `CREDITS.SCRIPT`'s `gui_char` does, so `Back` needs
no arm here. ABOUT raises the messagebox in its `ma_` set, centred on its own background and carrying
langui 1301 over the product id; the script's hidden line shows while the pointer's secondary button
is held in its region. The screen: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/KeysStickColumn.cs
How the KEYS AND BUTTONS page splits a row's bindings: those on a stick model's identity go to the
port's Stick column, the rest to the authored Control A and Control B. `SlotOfOther` maps Control A
and Control B to the first and second non-stick binding, so a stick bound ahead of the keys never
shifts which binding those cells replace. The Stick cell lists every stick binding's caption in the
row's order, joined by `Separator` (" / ", which Control B shares), the first listed being the one
the clear gesture drops; a line wider than its cell scrolls (`Boards/BoardMarquee.cs`). Captions
come from `Sticks/StickLabels.cs`'s `Columns`. The page placing the column:
`OriginalKeysPage.cs`; the stick-only capture it arms: `ControlsFeature.cs`.

## src/UI/Menu/Original/OriginalJoinBoard.cs
The join board, one standalone module behind the top level's remake-only JOIN BOARD door and Instant Action's "[join board ...]" note, and the only screen a pad signs onto a
seat from. It draws as the open scrapbook (`SB_BackGround.jpg`, the `Album` palette): the CREW MANIFEST down the left page, one
entry per seat carrying that seat's identity chip and player tag and either the device name over "signed on" or the open seat
over the press that takes it (or, under VR mode's one seat, a closed seat saying why), and the ARTICLES OF THE CREW down the right, three rules and the captain's cast-off line whose pad
buttons are drawn inline through `BoardLine.Glyph`. The gestures are `MenuSeatDevices`'s (`PrimeBoard`/`ScanBoard`), read raw off
the devices because a pad with no seat has no commands to read; CONTINUE keeps the manifest and BACK drops every sign-on, each returning to the screen whose door opened the board. The
keyboard is never listed, since it holds seat 1 whatever the manifest says and the first pad to sign on shares that seat, and
`Pose` fills the entries for a screenshot with nobody at the controls: [../menu-presentations.md](../menu-presentations.md). Under the articles stand a Dogfight's bot rows and, in the articles' place while one is picked, the Edit Bot panel (`OriginalBotPanel.cs`); `PoseBots` stands them for a screenshot.

## src/UI/Menu/Original/OriginalBotPanel.cs
The join board's bot rows, the keyboard's and the mouse's to edit: the Bots block under the articles (ADD BOT, FILL TO and its 2-to-16 count, then a row per bot in two columns with its tier) and the Edit Bot panel (Callsign, Plane with Random, the eleven stock airframes and each registered plane mod, Skill from langui 3695 to 3697, REMOVE, ACCEPT, the stock plane's icon and ratings, a mod's being its parent's under its own name).
The rows are `PlayerSetupFeature.Bots`, so the local Dogfight lobby lists and counts them and its launch carries them; the pilot names load from the message table on the first add. A local Dogfight has no teams, so the panel offers none. The plane list greys and steps over an airframe the rule its door passes refuses (`OriginalJoinBoard.Open`); Instant Action's door passes `InstantActionFeature.AdmitsBot`, and the top level's, which a local Dogfight shares, passes none.
Words, boxes and lists take the Multiplayer Lobby's bot faces through `MultiplayerBoardText`, the plaques the board's own paper strip. The lobby's twin: `OriginalLobbyScreen.cs`.

## src/UI/Menu/Original/CampaignSeatStrip.cs
The seat strip the campaign boards and the Instant Action screen take as an overlay once a second seat has joined, a chip
row on `SeatStrip`'s shape. `Panel` is a function of the network session, whether this campaign is a guest's, the seats
here, the focused seat and the ground. A co-op chip is named by `NetPlayFeature.CoopSeatName`, a guest's strip is the
host's whole field, and a Ready guest's chip says so. Remake-only by design: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalSeats.cs
The seat rules every Original screen shares, a shell partial: the Dogfight door's key, a later seat's
frame (`StepSeat`) and the strip over the campaign boards. The local match screens behind the Free
Flight and Dogfight doors are `OriginalLocalLobby.cs`. A later seat's Back off its own screens raises the box "Leave Game?" (langui 10062) on No, named by the seat's chip label, which its pad alone answers: Yes unjoins it, No or a second Back keeps it.
`MenuSeatDevices`' unjoins ask nothing and take a standing box down, which the presentation checks through `DropStaleLeaveAsk` every frame, a frame that steps no seat included.
`JoiningOpen` is the per-screen joining rule the presentation reads, true on the join board alone, so every other screen reads the roster that board wrote and takes no join gesture of its own. `CampaignSeatPanel` hands
`CampaignSeatStrip` the shell's state. Remake-only by design: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalLocalLobby.cs
The local Free Flight and Dogfight screens, one `IOriginalScreenModule` on the Multiplayer Lobby's
layout with no network behind it, its rows and drawing built by `OriginalLobbyScreen`'s builders.
Mission Options holds the map box over the shell's chapters (each mode's pick its own) and the
lobby's victory and lives rules, which a Dogfight edits into `PlayerSetupFeature.MatchOptions` and
Free Flight greys. Select Plane holds seat 0's aircraft, and the player list names each seat and a
Dogfight's join board bots, a plane mod bot's plane by the mod's name. FLY walks every
further seat through `OriginalSeatPlane.cs` and launches on the walk's last confirm. Remake-only:
[../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalSeatPlane.cs
The remake-only per-seat aircraft screen, a shell partial. Once seat 0 has pressed FLY on the local
lobby, pressed FLY MISSION on Instant Action with a second pilot joined, or pressed the lobby's
Ready, each further seat picks here in player order; the lobby's walk lists the stock rows alone
unless the host allows custom planes. `SeatPlanePage` is an `ICampaignPage` over the roster, so `CampaignBoards.For` draws it in the
plane-selection board's shape with the seat strip over it. The picking seat's own device drives
it, and the mouse riding seat 0's source. Accept selects, a second Accept confirms, Back and
CANCEL SELECTIONS drop a selection then leave the walk with nothing unjoined, and the last confirm
is the launch or the lobby's Ready (`OriginalLobbyScreen.ReadySeats`), and over Instant Action's course the list greys a refused plane and a seat on one is walked again: [../menu-presentations.md](../menu-presentations.md).

## src/UI/Menu/Original/InstantActionAmmoSource.cs
Instant Action's `IAmmoSource`, over seat 0's fit, the wingmen's shared one or a further seat's
`PlayerSeat.Fit`. A pick writes the option's id into the live `LoadoutChoice`, ACCEPT has nothing
left to write, and CANCEL and Back put back the picks that stood on entry. Every option of the stock
table is offered. A saved build's fields come from its own fit, so a fill-order entry it leaves empty
gets no rocket field, and a turret slot gets none because a pick there changes nothing.

## src/UI/Menu/Original/OriginalInstantActionScreen.cs
The Original Instant Action screen and its Weapon Loadout, one standalone module over the shared `InstantActionFeature` and the decoded `[@InstantAction@]` section. Its rows are
the section's own widgets keyed by their layout keys: the contents list in its authored window with its arrows and thumb, the dropdowns at their authored boxes, the enemy rows on two pages under both
paging buttons, the radio pair and the buttons. A box no setting can fill stands blank with a pale arrow rather than leaving the page; an open list is windowed by `OriginalDropList.cs`, bands its picked
row and the row under the pointer, and a closed box redraws its outline in cream under one. The Pilot Plane list is `OriginalRosters.Roster` (stock, then the saved builds, rows named `Stock <airframe>`
and `<build name> <airframe>`), re-read on every entry and on the hangar's return; a picked build flies its airframe's stock node with its def on the seat. Under a course's plane list the Pilot Plane list greys a refused row, FLY MISSION answers a refused seat 0 with the course's reason, and every pick, the screen's open and FLY MISSION put a refused racing bot back on Random. Build opens the wallet-free hangar
(`OriginalHangarScreen.cs`), and the remake's Import and Manage Planes, on Weapon Loadout's paper strip on the desk left of Build, hand the host the original game's plane import and the hangar's plane list; Weapon Loadout hosts the campaign's `CampaignAmmoPage` over an `InstantActionAmmoSource`, its rows from `OriginalWidgets.PageRows` and its
board from `CampaignBoards`, over seat 0's fit or the wingmen's shared one by the radio pair, or the per-seat picker's own `PlayerSeat.Fit`, which is what
decides the screen its exit returns to. It is one `IOriginalScreenModule` and reaches `OriginalShell` only through the shared `IOriginalScreenHost` seam (`OriginalScreenHost.cs`), so `OriginalInstantActionTests` drives it over a hand-written host with no shell at all; the shell still owns `Rows`/`Compose`/`ApplyFrame` dispatch, routes to whichever module owns the screen showing and exposes this one whole as `InstantAction`. Its `Back` answers false where nothing is open and nothing is to cancel, which is how Instant Action's own Exit is left to the shell. The Lives box is a remake-only row, which the section authors nothing for: it takes the mission dropdown's column and item height on the first clear line the setup stack leaves (read off the gaps between the authored boxes, never written down as a Y), and steps the shared `InstantActionFeature.StepLives`, reading Unlimited at zero and the count to nine. The Race Time box is the second, shown only for stunt flying with more than one pilot: it takes the Lives box's line, where the cursor reaches it by where it is drawn as it does every row, and picks `InstantActionFeature.SelectRaceWindow`; hidden, it keeps its row index unseen, unhit and in no column, and a focus left on it lifts to the live box above. A race spends no lives, so while it shows the Lives box is hidden the same way, title included, its count kept. The Race Bots toggle is the third, shown for stunt flying while the join board holds bot rows: Off or On over `InstantActionFeature.RaceBots`, on the Race Time box's line to its right, hidden the Race Time box's way. Only with it on do the board's bots count as pilots (`InstantActionFeature.Pilots`), so a solo run with rows left on the board keeps its Lives box and leaves without them. The Course box is the fourth, alone on the second clear line, shown while `InstantActionFeature.OffersCourse` holds; the Race Bots toggle then stands on the first, a 45 px box ending where the mission dropdown ends, titled "Bots:" between it and the Race Time box. The column has no room for the title "Race Bots:" and a 60 px box there. The line walks in reading order through `OriginalRow.UpTo`/`DownTo`: Down from the Race Time or Lives box and Up from the mission type land on the toggle, which a spatial press would pass over for the nearer left box. A picked course blanks the wingman, enemy and Lives boxes, a course run taking none of them. The "[join board ...]" note on the "[continued ...]" line, at the title column, is the screen's own door onto the join board, opening it under `InstantActionFeature.AdmitsBot` so a course's refused planes grey in its Edit Bot list; the board's CONTINUE and BACK return here. `PoseCourse` is the `--menu=instant-action:course` pose. Option sets: [../formats/instant-action.md](../formats/instant-action.md); what the fit means at launch: `src/Flight/Weapons/LoadoutChoice.cs`.

## src/UI/Menu/Original/OriginalWrapupScreen.cs
The Original Instant Action wrap-up page, one standalone module over the decoded `[@IA_WrapUp@]` section and `InstantActionWrapupPage.cs`'s content. It stands only while it holds a snapshot, which
arrives as `InstantActionWrapupReturn` when a flown mission's hold ends and the session hands the menu its frozen numbers; `ShowWrapup` takes that run and opens the page. Its rows are the CONTINUE
plaque at its authored corner and one per print, enabled once that print's frame has landed; a print opens its photograph as `Viewing`, which the presentation shows in its `ShotViewer`, and while one is open the page is a single row covering it, which closes it as Back does, the cursor returning to the print. Otherwise both CONTINUE and Back drop the run and reopen the Instant Action screen through that screen's own door, so the sortie's roster and environment are re-read on the
way. `Compose` is the magazine spread as the backdrop, the four brushstrokes, the heading and the eight row lines, each post-it as fills under a shrinking `BoardNote` of its lines, the photographs as prints, the tick box as strokes, and the plaque. A print drawn empty because its shot has not landed is what `TakeLanded` reports once it has, which the presentation's tick reads to compose the page again. It is one `IOriginalScreenModule`
reaching the shell only through `IOriginalScreenHost` (`OriginalScreenHost.cs`); the shell exposes it as `Wrapup`. The page's own decode:
[../formats/instant-action/wrap-up.md](../formats/instant-action/wrap-up.md).

## src/UI/Menu/Original/OriginalPauseBoard.cs
The Original presentation's pause screen, on `PauseBoard`'s own seam: built once by `Launch/SessionBoards.cs`
over a `PauseSheet` its mission resolves, following `PauseState.Changed`, driven by the pausing
player's reader alone. What it draws is `PauseScreens`' composition through `ComposedBoardView`, so
the screen tests off engine and this node owns the cursor, the pointer and the five actions. An Instant Action sortie's sheet is the blackboard, which it writes in `BoardPalette.EscapeBlackboard` rather than the campaign sheet's ink. A career sortie's board sets `Under` to the briefing's chart and orders slip (`CareerSortieBriefing.Orders`, G91): the blackboard sheet's strips, moved under the slip by `CareerSortieBriefing.PauseStrips`, and its cursor stand over that wide board with none of the dialog's frame or words, and the pointer maps through the wide fit. The readout's icons stand on that chart through `ComposedBoard.ChartAt`: the pausing player's plane in the ownship art, each wingman still flying, AI or human, in its grey twin (`MissionMap.WingmanArt`), one off the chart held at its edge. While the clock runs on under a network pause the board recomposes ten times a second. That
seat's pointer shares the cursor on `BoardMenuPointer`'s rule: entering a strip moves it, a press holds the strip, the release on it fires, and the OS pointer gives way to the dialog's own. Its readout is a delegate, since the objectives follow the running mission. Preferences stands `PausePreferences` over the held world and `Reprime`s on its close, and photo mode does the same over the frozen world. It draws no control hints, since the original's sheet carries none. Decode: [../org/pause-screen.md](../org/pause-screen.md).

## src/UI/Menu/Original/PausePreferences.cs
The Preferences leaf over a paused mission: an `OriginalShell` of its own on the Options screen,
over the held world and drawn through `ComposedBoardView`, its display rows the `DisplaySettingRows`
both Options screens draw. Either pause board's PREFERENCES opens it, the pausing player's reader
drives it, and every door out closes it onto the sheet with an `OptionsApplyExit` already applied;
the halt is never touched. Its other features are throwaways and its `ControlsFeature` the menu's
own, whose `Accepted` it hands to the flying seats `Open` was given (`ApplyProfile`), so a rebind
or mouse scheme takes hold before the resume, as do the head turn and targeting switch it carries. The Game Options
page's Edit Custom applies its staged edits (`Staged`) and closes it for `EditHudLayout`, the session's HUD layout editor. `Build` answers null with no decoded layout. Decode: [../org/pause-screen.md](../org/pause-screen.md).

## src/UI/Menu/Original/OriginalRaceTable.cs
A stunt race's standings drawn as the original's multiplayer scores page, engine-free. `Rows(standings, zoneCount)` turns `StuntRace.Standings()` into `RaceTableRow`s in `UI/Screens/RaceRows.cs`' words, and `Compose(rows, pageX, pageY, strings, layers, top)` writes `MP_LOBBY_STATSCREEN.PNG` into the backdrop at that page corner and the headers and ten rows from `top` into the lines, at `MULTIPLAYERLOBBY_STATS.SCRIPT`'s positions and faces: rows from (+24, +69) at a 20-pixel pitch, the name column 154 wide and left-justified, then cells 62, 61, 60 and 57 wide, centred. The original has no race table, so the race borrows the page: place and callsign at the name column's left and the aircraft at its right, each in its own box (`AircraftWidth` holds every stock name) and scrolling there when wider, best, gap and runs in the next three, the fifth empty, under remake-only headers. A row whose pilot left the race draws in the scores page's grey for a flagged row (`0xffbbbbbb`), and `ComposeRows` writes the headers and rows alone over a page already drawn, the lobby's own Game Scores after a race; that page's Dogfight lines take the same header boxes (`HeaderBoxes`) and figure cells (`AddFigures`). A held scores display composes it over its own frame. A field past ten rows draws the thumb of `ScrollBar`, the script's `OriginalScrollBar` at (+419, +66), 195 tall, with no track since its `KF` is clear; the arrows are the caller's rows. Geometry: [../org/menu-inventory.md](../org/menu-inventory.md), the Multiplayer Lobby.

## src/UI/Menu/Original/OriginalScrollBar.cs
The multiplayer scripts' scroll control (`@ctl@EO`), engine-free, one implementation for every list that carries one: Game Scores (`OriginalRaceTable.ScrollBar`), the outlaw list's long pages, the lobby's chat pane, and the race board's scores page and splits. A bar is its corner, height, visible rows and the track colour of an opaque `KF`. It answers whether a list scrolls, clamps a top, keeps a growing list's window on its newest row until the reader scrolls up (`Follow`, the chat script's `RAA`), gives the `ListWindow` the shell's wheel and thumb drag read, composes the track and the thumb stretched to the window's share (nothing while the list fits), and builds the arrows as shell rows (`ArrowRow`, live while they can move the window) or as pictures for a board with no shell rows (`Arrow`). Its `UpArt` and `DownArt` are the one copy of the arrow strips, which the lobby's and Player Information's spinners wear too. Decode: [../org/menu-inventory.md](../org/menu-inventory.md), [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/UI/Menu/Original/OriginalRaceResults.cs
The Original presentation's end-of-race screen, engine-free. `RaceResultsSheet.Of(race, zoneNames, context, exitLabel)` freezes one ended race (standings, zone names, each pilot's splits in race order), so a restart's cleared field never redraws it, and `Compose(sheet, strings, focus, pressed)` draws it into the screen a Dogfight's end lands on, the Multiplayer Lobby on its Game Scores tab: `MP_LOBBY_BACKGROUND.JPG`, `OriginalRaceTable` at the tab page's corner, the title in the lobby's title box, the zone key down the player list's lines (two columns past eleven zones; past twenty-two it keys the run from the splits' first zone, so it scrolls with `ZonesBar`), the splits in the chat pane (zone numbers on its first line, a pilot per line with a name wider than its column scrolling, at most `ZoneColumns` zones across at `SplitColumn`, the scores page's Best column width), the context in the chat line, and Photo Mode, Restart and the exit on the Create Team, Send and Leave Game plaques with the lobby's strip frames and label tints. Every word but the tab's is remake-only, in the face of the lobby string at that place. A network guest's sheet carries `Withheld`, its line after the context, and leaves the Send plaque empty, so the exit keeps its slot (`Slots`); a pilot who left draws grey in the splits too. A field past ten scrolls the scores page under `ScoresBar`, and past seven the splits under `SplitsBar`, the lobby's chat pane control (`OriginalLobbyScreen.ChatBar`), and a longer course's zones across under `ZonesBar`, that control held transposed and drawn a quarter turn at the pane's foot (`RaceResultsList` names the three lists); each list's two arrows follow the plaques in `Slots`, `Scrolled` moves a list one row, `Window` is a list's `ListWindow` for the wheel and the thumb, and `Compose` takes the three tops. The zones' window is transposed as `ZonesBar` is, so the board tests it with the pointer's y for x. `RowAt` is the pointer's hit test, `MenuRowAt` the menu row on a plaque or an arrow.

## src/UI/Menu/Original/OriginalRaceBoard.cs
The Original presentation's end-of-race board, in `UI/Screens/StuntRaceBoard.cs`'s place: `Launch/SessionBoards.cs` builds it when the presentation is Original and the install carries the lobby art and the string table. Whole-window over the panes, it wakes on `RaceCompleted` with the sim halted, freezes a `RaceResultsSheet` and draws `OriginalRaceResults` through `ComposedBoardView`, and retires once a new window clears `Ended`, so R and pad Y reach the rerun without it. Player 1's reader steps Photo Mode, Restart, the exit and any scrolling list's arrows in turn with any arrow, resting on Photo Mode, and player 1's pointer shares the cursor on `BoardMenuPointer`'s rule; an arrow's confirm moves its list one row, a wheel step over a list moves it one row and a held thumb drags it, the Original shell's rule (a wheel over the zone bar moves the zones, and a list that fits takes no wheel), and a new end starts every list at its head; `RestartWithheld` takes Restart off a network guest's board. `Rows`, `Sheet`, `Shown`, `Menu` and `Tops` are what the suite reads, and `PointerSource` and `WheelSource` what it drives.

## src/UI/Menu/Original/OriginalHangarScreen.cs
The Original hangar, a standalone module over the shared `HangarFeature` and the decoded hangar
sections: the PLANE NAME screen, the Plane Construction hub with one of six tab sections on its
right page, the totals page and the INVENTORY, entered from Instant Action's or the games list's Build Custom Plane or
the cabin, the door naming the airframe a default build opens on. It is one `IOriginalScreenModule` and reaches `OriginalShell` only through `IOriginalScreenHost` (`OriginalScreenHost.cs`), the shell's own explicit-interface implementation narrowing it to the screen/cursor/dialog surface a screen family needs (`Open`, `FocusKey`, `RaiseDialog`, the focused row and the campaign plane roster), so `OriginalHangarTests` drives it over a hand-written host with no shell at all; the shell still owns `Rows`/`Compose`/`ApplyFrame` dispatch, finds this module through its own `Owns` (every screen from `PlaneName` on) and exposes it whole as `Hangar` (its typed name, open list, last build and `OriginalHangarInks`) rather than forwarding member by member. It owns the plane picture over
the blueprint panes, under Enhanced the live 3D one it names as `Preview` (`Hangar/HangarPreviewStage.cs` draws it); the hub's figures, which `HubBill` prices on the row an open list has under the cursor so they preview it and take nothing, the cost line reddening on that bill's funds verdict and the weight line on its capacity verdict, bar a previewed airframe row, whose weight line is pending and plain; the cash note on both doors (the wallet's funds, else the export door's figure), every combo row staying bare over either;
the tab bar with the standing tab latched and its labels on the strips' own baseline; the tab pages' description box, which `HangarDescriptions` fills and whose whole body flows as one note inside it, scrolling as one with its slider inside the box's right edge and the words wrapped short of it; every list under its box bar the decal picker, the page's own five-across grid of tiles carrying its chrome inside its right edge; the two name boxes with their
caret, the inventory's plane line on the middle of the dashed box the background paints rather than on its authored row, the airframe swap's own three-answer question as the shared messagebox (its answer keys mirroring `OriginalShellDialog`'s `OkKey`/`YesKey`/`NoKey`/`CancelKey`), and the export door's own Export, Delete and delete confirm, its Import on the Export strip's place and its Edit above Delete, which opens the picked plane in the hub, the commit then reading Rename under a new name and handing the host `FollowEditedPlane` so the seats and the Pilot Plane pick follow it; `OpenPlaneList`, Instant Action's Manage Planes, which stands the same inventory with no build behind it and a Rename on Import's strip, the name screen being its box (`Renaming`), every edit and rename coming back to the list; `ImportOriginalPlanes`, which that row and Instant Action's own Import reach, imports into the wallet-free store and shows `HangarFeature.ImportOriginalPlanes`' result line in the messagebox; the shared pane rule (`OriginalWidgets.cs`) centres a small pane and this module places its rows on it. [../org/hangar.md](../org/hangar.md), [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalCampaignScreen.cs
The Original campaign, one standalone module over the shared `CampaignFeature`: the profile screen,
the cabin (with a co-op host's HOST CO-OP, BOOT and the band's COPY), the table of contents, the flight check, ammo and plane selection, the book, a scrap's
zoom and the briefing. What each screen draws is the shared board component, so the module hosts
the campaign pages in a `CampaignFlow` of its own and copies every composed layer into the
board it hands back, the cabin's painting going down as backdrop so the mission pull-down's paper stands over it; that flow is never walked, its screen and cursor mirroring this module's. The
screen graph, the rows at the rectangles the board draws them at, the pointer hit-testing, the cues and every dialog raise are this file's, as are `OpenCabin` (every door onto the cabin, which is why RETURN TO CABIN is taken here rather than mirrored off a page), `ShowScrapbook`, where the feature's two cinemas play (a co-op host's go to its guests, each guest plays the one its host names and ends it with the host's, and a launch ends one still up), and `CheckSeat`: the check and the two screens it opens stand for one player at a time, that seat's own device driving them while seat 0 keeps its pointer alone. A co-op guest's READY marks the player whose check shows and walks on to the next at its machine, and CANCEL READY takes every mark back. It is one `IOriginalScreenModule` and reaches `OriginalShell` only through `IOriginalScreenHost` (`OriginalScreenHost.cs`), which raises its messageboxes, runs a script's frames and plays its films, so `OriginalCampaignTests` drives it over a hand-written host with no shell at all; the shell dispatches through `ModuleFor` and exposes it whole as `Campaign`, which is also how the seat walk and the hangar door's wallet reach campaign state. The scrapbook's pen is the only stroke any module draws, which is why `Compose` carries a strokes layer. Read `src/UI/Campaign/CampaignFlow.cs` for the pages; the screens and
their strings: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/MultiplayerBoardText.cs
The words, faces, label tints and plaques the Multiplayer Games list and Lobby pages share, one instance per page over its `IOriginalScreenHost` and data root. It loads the original's string table once, drops the leading `]` several lobby strings carry, draws every multiplayer face in regular weight as the original's capture does, words a bot's tier and a Random plane, and sizes a plaque strip by its art. Its static `Word` and `Regular` take a string table directly, for the race boards drawn in flight with no page host.

## src/UI/Menu/Original/OriginalConnectionScreen.cs
The Multiplayer Games list, one `IOriginalScreenModule` over `NetPlayFeature`, which the Multiplayer plaque opens directly: the original's Connection page is left out. The shell calls `Enter` on every open of the page, which starts a fresh search of the LAN and the master server together. The multiplayer scripts place their widgets inline, so every corner is the scripts' own rather than the layout's.
An empty list draws a red status line over the rows in place of the original's modal Searching box, so every plaque stays live; `Status` says Searching, or why no game can be heard (no search can open, `Internet.MasterOutdated`, the master server's fault). Auto refresh starts checked. The cursor opens on Create Game and moves to the first game on the first answers only if it was not moved.
Join by Code stands a box of our own over the list in the CREATE TEAM box's art, holding the Join code edit box; its rows replace the page's while it stands, as `OriginalTeamBox` does in the lobby. The box takes the code alphabet and the dash in capitals, OK reads it through `MasterWire.TryCode` and joins by `NetPlayFeature.JoinByCode`, and while the door's `Internet.CodeFault` names a reason the plaque raises that reason instead.
Build Custom Plane opens the wallet-free `OriginalHangarScreen` on the default airframe and comes back here on CANCEL or a commit, its builds being what the lobby's Custom Planes tab lists. Create Game opens `OriginalLobbyScreen` as a Dogfight's host once the shell's `OriginalNetInfoBox` is answered, as every join is first. A join started here is followed on the shared messagebox over the list until it lands or fails.
A game of another build version lists in grey with its version as its status, and Join Game refuses it in a box before any socket opens. A game that asks a password reads Need Password, and its Player Information takes one. Plaques draw as pictures, over a script's labels. Exit and Back go to the main menu and close the search.
The geometry and strings, and how the page departs from the original: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalLobbyScreen.cs
The original's Multiplayer Lobby, one `IOriginalScreenModule` over the door's `DogfightLobby`, with its four tabs (Mission Options, Select Plane, Select Ammo, Game Scores) in the scripts' own placements and art.
The host's option controls are live until it is Ready, a guest's are drawn greyed with the host's values, and all four types fly; Capture the Flag greys the two environments with no flags and the team count, and adds the own-flag-home box, Zeppelin vs Zeppelin greys the team count, and Stunt Race, the remake's fourth (no string table id for its name or its line under the box), greys a chapter with neither Danger Zones nor a course (Above the Clouds, unless it has one) and every Mission Option but the Time box. In a chapter with courses a Stunt Race shows the remake's Course box in the race description's place: the Danger Zones (greyed where the chapter ships none), then `NetPlayFeature.Courses` by title, a pick through `DogfightLobby.SetCourse`; a guest's box stands for the same races and reads its host's course, or the Danger Zones, greyed, and a guest whose lobby refused the host's course may not stand Ready (`DogfightLobby.RefusesCourse`), the refusal dialog naming why. A host picks a guest's row in the player list, and Boot removes that guest. The player list draws each team's row over its members; the team button creates (standing `OriginalTeamBox`), joins the picked team row or leaves, while its pilot is not Ready. Restrict Number of Teams and its count boxes are live on the host, the victory radios arm Time, Score or both, and a refused LAUNCH! raises the original's 10518 to 10520 or the remake's own line. The Lives box is live only while Limited Lives is ticked. Plane Settings stands `OriginalPlaneSettings` over the tab page with the tabs greyed, on every end, and that page's Select... stands `OriginalOutlawList` over it. Closing either returns to the one under it.
The bot controls are the remake's own, with no original layout: Add Bot, Fill to and its count box (2 to 16 pilots) stand on Mission Options under the type's description, greyed on a guest; every mission type takes bots. A host's press on a bot's row opens Select Plane on that bot in place of its own picker (callsign, plane with Random first, skill with its langui words capitalised, team, Remove and Accept) in the Mission Options dropdowns' face, and any tab press lets it go; a guest sees bot rows in the list only. A bot row carries `BotTag` in the Ready column in place of a mark, Game Scores tags a bot's line, and the list's header counts the people against the cap with the bots after it. Each row names its pilot's plane (`PlaneText`) in a column of the remake's own between the name and the Ready column. A row's name and plane, and a Game Scores line's name, scroll inside their column when wider (`Boards/BoardMarquee.cs`).
Every player picks a stock plane or one of the host's plane mods (a row of `DogfightLobby.Mods`, named by its `name` over its parent's icon and ratings), or one of its saved custom planes while the host allows them (one on a mod only where the session holds it), and its ammunition, live at all times. Ready is live once the options have been heard and, in a team match, once its pilot is on a team; until then the box greys and its "Ready?" label reads `DogfightLobby.TeamFirstHint`. A refused Ready raises the original's langui 10517 dialog with each reason. `Land` stands a completed match's peers back here on Game Scores, which is greyed until then, a match's figures centred in `OriginalRaceTable`'s cells, an ended stunt race's with its table in `OriginalRaceTable`'s columns and grey rows. The page lists ten lines, and a longer match or race scrolls under `OriginalRaceTable.ScrollBar`: its arrows are rows in the cursor's walk, and the wheel and the thumb drag reach it through `Lists`. LAUNCH! is live on the host once every row is Ready, and hands the shell a `LaunchExit` in the type's mode (`DogfightLobby.LaunchMode`, a stunt launch for a Stunt Race) on the environment's chapter with the lobby's rules, its course (`DogfightLobby.LaunchCourse`, a guest's from its host's word) and the door's wire; `GuestLaunch` is a guest's same exit once its host has launched.
Leave Game closes the door and lands on the games list. The chat pane shows the lines that fit under its pinned rows, and a longer chat scrolls under the pane's own control (`ChatBar`, `MULTIPLAYERLOBBY_CHAT.SCRIPT`'s `KG` at (757, 368), 175 tall, track 0xff202418) by the same arrow rows, wheel and thumb drag, following new lines at the bottom and holding once scrolled up. A host's chat carries `NetworkRows` pinned at its top, above the scrolled window (`CoopDoorText.HostLobbyLines`): the join code alone, the wait alone while the master server is still answering, else the address with why there is no code. Its first row is the COPY control's row, absent during the wait, so a click, a tap or a pad's Accept copies through the door. A guest that joined while its host flies a match reads `MatchInProgress` there under langui 10090's In Progress (`WaitsOnMatch`). The shell follows a Dogfight guest into this screen and out of it when the link ends. Geometry and strings: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalPlaneSettings.cs
The lobby's Plane Settings page, the remake's own in the outlaw list's pane, which `OriginalLobbyScreen` builds, draws and answers while it is open: Allow Custom Planes, Outlaw Components with the outlaw list's Select... (View... on a guest) beside it, Allow Custom Decals and Allow Custom Paint.
Each tick goes straight to `DogfightLobby`'s rules and a toggle of Outlaw Components empties the list, so the page keeps no state but whether it is open, and Back is its one way out. The boxes are live only on a host that is not Ready, and a Stunt Race greys the two original ones and Select.... Select... is live while Outlaw Components is ticked, on every end. Placement: [../org/menu-inventory.md](../org/menu-inventory.md).

## src/UI/Menu/Original/OriginalOutlawList.cs
The lobby's outlaw list pane, which `OriginalLobbyScreen` builds, draws and answers while it is open, and `OutlawRows`, the pure map from each of its five sub-tabs' rows to a `NetPlaneRules` flag and the string naming it.
Every tick goes through `DogfightLobby.SetOutlawed`, so it starts a new round, clears every Ready and reaches every guest at once. Cancel restores the list the host opened with, and Accept only closes. The boxes are live only on a host that is not Ready, and a guest's pane has no Accept. Airframes and Rockets show four rows under an `OriginalScrollBar` at (+393, +104), 167 tall, over its `KF` 0xff282418.
An ammunition or rocket row reads ticked and ignores a click while its page's Outlaw All is set. Airframes and Rockets show four rows under a scroll bar. The decode: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/UI/Menu/Original/OriginalNetInfoBox.cs
The original's GAME INFORMATION and PLAYER INFORMATION boxes in their scripts' placements and art. `OriginalShell` stands them over whatever page asked (`AskNetInfo`), as it does a messagebox: their rows are the only rows, and a refusal's messagebox stands over them.
A host answers Game Information (name, masked password, the Maximum spinner, and the remake's Listing chooser beside it, opening on the kind's default and greyed while the door has no master server) and then Player Information (callsign, the Voice drop-down, a greyed password); a join answers Player Information alone, its password live when the game may ask one. OK is greyed on an empty name, and a name of spaces raises langui 10510 or 10511.
The last OK hands a `NetPlayerInfo` to the door and the options. The games list's Create Game and joins and the cabin's HOST CO-OP ask them. The decode: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/UI/Menu/Original/OriginalTeamBox.cs
The original's CREATE TEAM box in `MULTIPLAYERTEAMMODAL.SCRIPT`'s placements and art, which `OriginalLobbyScreen` stands over its page: while it is open its rows are the lobby's only rows. One Team Name box of 12 characters, OK greyed while it is empty, and Cancel. A name of spaces raises langui 10512 and empties the box; an accepted name goes back to the lobby, which creates the team through `DogfightLobby.CreateTeam`. The decode: [../org/multiplayer-messages.md](../org/multiplayer-messages.md), "Lobby teams".

## src/UI/Menu/Original/OriginalPresentation.cs
The Original presentation node, registered under `PresentationId.Original`: a `CanvasLayer` on the board layer holding one
`ComposedBoardView`, so every screen scales as the campaign boards do. `Activate` builds the shell and the device
bookkeeping once, refreshes the roster from the saved-plane store on every call (`user://Planes`, or the scratch store a suite sets on `Planes`), stands the shell on the top level, maps the
return destination onto it and applies the `--menu=` aid on the first show. `Tick` keeps the pads in step (the board's sign-on scan
while the shell stands on the join board, and that frame's presses dropped from seat 0's commands, since seat 0 borrows every unheld pad and would otherwise read the same A as Accept), polls every seat, maps a window-pixel pointer into the
authored space, steps the shell, requests its cues, states the AUDIO page's mix while that page is open and ends the
preview on every door out and on `Hide`, drives the briefing's reveal and begins its narration whenever its starts rise (the campaign's, or the career's Legends briefing through `OriginalLogbookScreen.AdvanceBriefing`), ending it on any screen but those two and on `Hide`, warms the logbook's `WarmArt` while a career screen shows (one upload a frame), and runs the board's movies on the step the host was given,
`DebugPointer` standing in for seat 0's pointer when the screenshot aid asks. A `ShotViewer` over the view follows the wrap-up page's `Viewing` photograph. The shell's art sizes come from `OriginalArtSizes`; `PaletteFor` is the inks, and `CabinPalette` writes the cabin's pull-down in the paper forms' list inks.

## src/UI/Menu/Original/OriginalArtSizes.cs
The art measurer every host of `OriginalShell` hands it, since the layout carries a widget's
position and its art name but not that art's size, and a name that does not measure leaves the row
on a fallback rectangle, which is the rectangle the pointer then hits. One name answered with the
file's pixel size, cached per name over one extraction root: a bitmap through `Image.LoadFromFile`,
a movie off its sequence header, which no bitmap loader can read. A file that is not there measures
as null once and is logged once, under the host's own name, so the presentation and the in-flight
`PausePreferences` leaf are told apart in the log. Both hosts hold their own instance, so the cache
follows the screen that is standing rather than being shared across a teardown.

## src/UI/Menu/Original/OriginalAvailability.cs
The availability answer Original is selected on: `Load(dataRoot, out reason, out degraded)` reads the
layout through `MenuLayout` from the game files bound to the data root (no extraction stamp gates it), requires a `[MainMenu]` section in it, and then checks the manifest
derived from that layout. Returns the loaded layout when Original can run, else null and the one
reason, which the host appends to its fallback reason; `degraded` is the optional half, for the
caller to log once. `RelativeArtPath` is where a layout art name sits in `RofFiles`, in `RofTree`'s upper case; `IsMovie` puts the movies one directory deeper,
under `MPG`, where the executable resolves them. Coverage: `CSVM.Tests/OriginalManifestTests.cs`.

## src/UI/Menu/Original/SyntheticShell.cs
The `--synthetic-data` tree's Original shell, held in memory and bound to the tree's data root: `fixtures/menu-layout-original/LAYOUT.CSV`
decoded by `Extraction/MenuLayoutDecoder.cs` into `menu_layout.json`, the invented string rows of
`fixtures/synthetic/rof/ui_strings.json` (a layout symbol's row, or a row the code reads by id), and
one generated picture per `fixtures/synthetic/rof/art.json` entry at that size. A file the asset
manifest requires with no size stops the build. The backdrop movies stay absent, the one optional
gap. It sits in UI because it reads the manifest, so `TreeFamilies` here composes the whole tree's
family list over `Tooling/SyntheticData.cs`'s. Read `OriginalAvailability.cs` for what the tree must satisfy.

## src/UI/Menu/Original/OriginalAssetManifest.cs
The versioned required/optional asset manifest, derived from the decoded layout rather than
hand-listed. `Derive` classes the art of the sections Original composes required, less two short
tables (rows it does not draw, and rows it draws whose file the screen survives the absence of,
which is where the background movies sit), everything else optional, and the files the scripts
name and Original draws anyway (the pointers, the font, the multiplayer pages and the lobby's art) required. `Check` reads no bitmap: existence plus the PNG signature
and IHDR size for a required entry, existence alone for an optional one, and one report naming every
fault with its section, row and file. `Schema` carries the rule for its own bumps; the asset policy
and the reconciliation against what the screens draw are [../menu-presentations.md](../menu-presentations.md).

## src/UI/Menu/Original/OriginalRosters.cs
The two rosters the Original local lobby lists. `Chapters` is the shared `MenuChapters` roster,
which the lobby names through `OriginalLobbyScreen.ChapterWord`, the Multiplayer box's own word;
`Airframes` is the eleven stock names in the string table's own
order, resolved to their `planes.zbd` nodes through the Instant Action decode, so the
name-to-node map has one home. `Roster(customs)` appends the saved custom planes through the
shared player setup's roster rule, which is what every picker reads and what the
Instant Action Pilot Plane list offers. Read `src/UI/Menu/PlayerSetupFeature.cs` next.

## src/UI/Menu/Original/OriginalCues.cs
The four cue names the Original presentation asks the shared audio service for: a button rollover,
a button press, and an edit box's keystroke and reject sounds, which are the four the original's
globals script binds. The names are semantic and the cue table owns which wav each resolves to, so
the presentation names no file. The contract is `IMenuAudio.cs` and the table is
`src/Launch/MenuCueTable.cs`.

## src/UI/Menu/Original/PointerSeat.cs
Seat 0 with a pointer: wraps the seat that polls the keyboard and the unclaimed pads and adds the
mouse as the frame's `MenuPointer` in window pixels, `Pressed` while the left button is down,
`Clicked` on the press edge, `Wheel` as the steps turned since the last poll and `RightPressed` while the right button
is down; a click within `DoubleClickSeconds` and `DoubleClickReach` of the last is `DoubleClicked`, `Shift` read at the click. `Prime` reads the primary button and drains the wheel, which also
drains every frame whether or not a pointer is on screen, so input from before the menu showed never
arrives as one jump. The four device reads are injected delegates, so the seat is engine-free and
`Launch/ProcessMenu.cs` supplies the mouse position, both button reads and the wheel `Launcher` counts in `_Input`.
Original maps it into its authored space; a later pad seat has none.

## src/UI/Menu/MenuReturnDestination.cs
Where the menu stands when it comes back, said semantically: `TopLevel`, `InstantAction`, `FreeFlight`, `LocalDogfight`, `InstantActionWrapupReturn(snapshot)`, `CabinReturn(profile)`, `DebriefReturn(profile, missionSeq, won, skipOffer)`, `CareerDebriefReturn(contract, ending, outcome, flyAgain)` (a flown career sortie's result, already applied and saved, and whether its debrief offers FLY AGAIN) and `LobbyReturn(scores, race)`, a completed Dogfight's or an ended stunt race's landing on the lobby's Game Scores. The host names the destination and the
active presentation maps it into its own graph at `Activate`, so no presentation-specific screen id crosses the seam. `ForLaunch(exit)` reads off a launch's own exit the screen it came from (an Instant Action def or an authored course with no wire names the Instant Action screen; a lobby's course launch does not; a Free Flight names its screen, and a Dogfight with no wire the local Dogfight screen), which is
where a flight left early lands and where a refused course returns; the exit and not the session's spec, since a spec inherits the command line's `--campaign=` and would call a Free Flight launched afterwards a campaign mission. A
destination names where the player stands and never a store: the two campaign returns name a profile, the store it is re-read from is the presentation's own, and the Instant Action, Free Flight and local Dogfight returns name
nothing, the sortie's setup being the features'. The one exception is the wrap-up return, which carries `IaWrapupSnapshot` (declared by the session in `Session/InstantAction/IaWrapupSnapshot.cs`, so no other presentation type crosses the seam):
the session that counted an ended Instant Action mission's numbers is freed before any page can draw them. The career debrief return carries the session's `SortieEnding` and the career's `SortieOutcome` for the same reason. The `--menu=` aid is not a destination either, reaching the cold start alone, so a return is
always one of these. The namespace seam this whole
folder is held to, and the two scans that enforce it, are in [../menu-presentations.md](../menu-presentations.md).

## src/UI/Menu/MenuChapters.cs
The shared chapter roster every mode reads: the eight chapter worlds as `MenuChapter(Code,
DangerZones)` in code order, with `For(mode)` (Stunt Flying only the six with Danger Zones), `Find`
and `DangerZonesFor`. The codes are separate terrain databases, not lighting variants
([../formats/spawns.md](../formats/spawns.md)); the flag says whether `ia.json` ships `dzones`.
`Name(code, strings)` is the one name every mode shows for a chapter, an English table by
remake-only rule, or the game's own word from one langui row when `strings` is a translation
([../formats/instant-action.md](../formats/instant-action.md#environment-mapping)). Coverage:
`CSVM.Tests/FreeFlightFeatureTests.cs`, `CSVM.Tests/MenuChapterNamesTests.cs`.

## src/UI/Menu/FreeFlightFeature.cs
Free Flight as a shared `IMenuFeature`: the chapter
roster it offers, the pick (`SelectChapter`, a code outside the roster throwing), the launch gate
(`Refusal`/`CanLaunch`: a chapter picked, at least one seat, every seat confirmed), `BuildExit`
(the typed `LaunchExit` with mode Free, refusing a closed gate or a seat with no plane) and
`Discard`. Free Flight is the remake's own mode, so nothing here is decoded. The seats are the `PlayerSetupFeature`'s, so this feature never reads a
roster, a lock or a store. Owned by the host's feature set and read out of it by `OriginalShell`. Off-engine coverage: `CSVM.Tests/FreeFlightFeatureTests.cs`.

## src/UI/Menu/ControlsFeature.cs
The rebinding screen as a shared `IMenuFeature`, engine-free: one seat's keymap, the context, the
row and slot cursors, the capture (given the focused row, so a stick axis binds a whole pair) and
the pending steal, which names every loser but a full axis's pair partner and waits for
`ConfirmSteal`. `BeginStickCapture`/`OfferStick` serve the original's Stick column, replacing only
the same stick model's binding. `UnbindSlot`, `ResetContext`/`ResetSeat` (player 1's stick rows
through the injected `IStickRows`), `OpenProfilesFolder`, the injected save (player 1's through
`Sticks/StickScreens.cs`) and `Accepted` are the rest; the seat's three profile choices are staged
with the maps. Model: [../org/input.md](../org/input.md).

## src/UI/Menu/PlayerSetupFeature.cs
Player setup as a shared `IMenuFeature`, device-neutral and engine-free. `Seats` are `PlayerSeat`s
in join order, each bound to the `IMenuInputSource` that claimed it: a claim is one source and one
seat, settled in arrival order, and seat 0 never leaves. `Roster` is the `MenuAircraft` list every
seat picks from, set by the presentation and built by the shared rule (the stock rows in their given
order, then one row per saved custom flying its airframe's stock node or its loaded mod's id, a
campaign plane nobody has exported left out). Per seat it owns the cursor, the two stages of the pick, the loadout door and
the backing-out ladder; the gate is the mode's minimum of pilots and every seat confirmed. A local Dogfight's bot rows are its `Bots` (`DogfightBots.cs`, edited on the join board): they count toward that minimum and the 16-pilot field (`Pilots`, `FieldPilots`, `BotRoom`, `FillBots`), a seat signing onto a full field takes the newest bot's place, and they ride a Versus exit, or a Stunt Flying one with its race toggle on through `InstantActionFeature.BuildExit`, and survive a return from flight. `SeatLimit` is one while a headset or the `--xr-sim` stand-in draws (the launcher sets it), so a second claim is refused and a local Dogfight with no bot row is refused with `VrOneSeat`. It also holds a local Dogfight's map (`MatchChapter`) and mission rules, `MatchOptions` in the network lobby's own shape, opening on its values (`DogfightLobby.OpeningOptions`) and riding a Versus exit as `DogfightLobby.RulesOf` reads them. `Choices`
and `BuildExit` are the typed result; a networked launch skips the minimum in `Refusal` and `BuildExit` alike, given the one answer the caller gated on. Nothing here reads a pad: `src/UI/Screens/MenuSeatDevices.cs`, below.

## src/UI/Menu/NetPlayFeature.cs
The multiplayer door as a shared `IMenuFeature`, engine-free and carrier-free: the port and address a board edits (`TypeAddress`, `PasteAddress`, up to `AddressLimit`), the socket it opens, and the readouts a board draws (`Stage`, `Peers`, `Link`, `Fault`, `HostStarted`, `Advert`). `OpenJoin` opens on `JoinTarget`, the address parsed by `Net/NetEndpoint.cs`.
Carriers and the LAN socket arrive as delegates (the launcher's `Net/NetCarrier.cs`, or a suite's loopback mesh), the router as a `Net/RouterAccess.cs` (`Router`); every open wraps its carrier in a `Net/NetLobby.cs`.
`OpenHost`, `OpenCoopHost` (whose `Offer` names the mission), `OpenDogfightHost` and `OpenJoin` open; `Step` carries the link and moves `Revision` on news, which both menus repaint on; `Close` gives the router back. A co-op career host's `TellCoopCareer` sends its sortie under the round; a guest reads it as `CoopCareer` while that round flies, and `CareerGuestExit` is its launch once the opener waits, which `CampaignFeature.CoopGuestExit` then leaves alone. `TellCareer` sends a career word of a `CoopCareerKind` (the sortie draft, or the career as last saved), each text once to each guest, a guest seated later on the next call; a guest reads them as `CoopCareerDraft` and `CoopCareerSaved` (G68). The host's debrief (`CoopCareerKind.Debrief`, G69) is its round's: the same text goes again under a new round, and a guest reads it as `CoopCareerDebrief` only while its host's flow shows the debrief under that round, so an earlier sortie's never stands for the one just flown. A guest whose host gives leave (`CoopGuestActionsAllowed`) sends each career request with `TellCareerRequest`, repeats included; the host takes its seated guests' in arrival order with `TakeCareerRequests`, dropping those of a guest without leave (`CoopHostFlow.GuestActs`), and a new round or a closed door drops those not taken.
In co-op the door seats guests and keeps the round of picks. A guest asks a seat per player at its machine (`LocalSeats`); every seat counts against the cap, a further one is granted only from room the first seats leave, and `CoopSeats` is what the guest got. A host's own joined seats, a Dogfight's pads or a campaign's local players, count the same way: it flies those its admission granted (a campaign host's are its `CoopSeats`, which its cabin flies), and one past them sits out with `SeatsShort`. `ShowCoop` names the host's boards through `HostFlow` (`CoopHostFlow.cs`), `CoopAllReady` holds FLY MISSION until every guest seat is Ready, `CoopLaunchDue` tells a guest to follow, and `TellSeatFits`, `TellSeatBuilds`, `TellCoopWingman` and `TellCoopPersisted` go out before the opener.
`ShowCoopFilm` and `EndCoopFilm` share the host's campaign films (`CoopFilm` is a guest's latest word). `OfferCoopHangar` hands `HostFlow` the hangar with each plane's holder and the plane each seat flies, `CoopGuests` and `CoopGuestPlanes` list every guest seat side by side, `CoopHangar` is a guest's latest hangar words, and `CoopSeatName` is any co-op seat's callsign on either end. A guest's picks are `Pick` and `PickOf` (`CoopGuestPick.cs`), one per seat, and `LeaveCoopMission` tells the host at once that it walked out.
`Dogfight` is the `DogfightLobby` either end stands in, unshown until a lobby screen stands; `DogfightLaunchDue` tells a guest its host has launched, and a guest back from a match waits for the next round. A host's door in flight steps neither its wire nor its lobby but still advertises, In mission, to its peers, the LAN and its listing, so a player who joins mid-match waits in the lobby with no options until the match lands there. `Version` is `Net/NetBuildVersion.cs`: either end refuses the other's version, with both on `Fault`. A host's lobby names its plane mods (`Mods`, `ModPlanes.Current`), and a guest lacking one refuses with `CoopDoorText.ModsMissing`. `Courses` is what a Stunt Race host's Course box offers per chapter, which the launcher sets from the launch's course library; none on a suite's door unless it sets one.
It composes one module per reason to change, each told when the door opens and shuts: `Identity` (`NetIdentity.cs`, the boxes' answers), `Internet` (`InternetDoor.cs`, the master server link), `Reach` (`HostReach.cs`, the host's address and copy), `Lan` (`LanDoor.cs`, LAN discovery) and a private `NetAdmission.cs`. `Games` merges the LAN's and the master server's lists, `JoinByCode` and a typed code with its dash join through the internet door (`LinkedTo` names the code), and `Boot` removes a seated guest through admission. Boards: `Original/OriginalConnectionScreen.cs` and `Original/OriginalLobbyScreen.cs`. The field and member census behind the split: `analysis/netplay-census/CENSUS.md`.

## src/UI/Menu/NetIdentity.cs
What the Game and Player Information boxes answered (`Take`, from `NetPlayerInfo.cs`), the door's `Identity`: `PlayerName` is the callsign every pick carries and a host's first seat takes, `Voice` rides every pick, and a host's `GameName`, `MaxPlayers` and `Private` are its advert's name, cap and listing. `Private` defaults to the hosted kind's listing, which the door names through a delegate.
`Password` is the one a host asks before admitting a guest, or a guest's answer; it and `Private` end with the session that used them (`ForgetAnswers`, which the door's close and failure call). Coverage: `CSVM.Tests/NetPlayFeatureBootTests.cs`.

## src/UI/Menu/InternetDoor.cs
The door's master server link, its `Internet`. `Master` (`Net/MasterDirectory.cs`) is the internet games list the door merges into `Games`; `OpenCode` opens a join by code and `GuestCode` is the code the join under way was opened by, which names it; `CodeFault` says why a guest cannot join by code (no master server, or `WebRtcReady` false).
A host hands it its carrier as it opens: the carrier's listing (`INetListing`) takes each advert, unlisted while the identity's `Private`, and `JoinCode` is the code the boards show; `AwaitingCode`, `ListingFault` and `InternetFault` say why there is none yet. `MasterOutdated` is a list the server no longer serves this build. Coverage: `CSVM.Tests/NetPlayFeatureMasterTests.cs`.

## src/UI/Menu/HostReach.cs
What a host hands its guests to reach it, the door's `Reach`. It reads `StableIpv6` and `LanIpv4` as the host opens (`HostIpv6`, `HostLanIpv4`); `GuestAddress` is what a guest types, the IPv6 address, else the router's mapping (`Net/RouterAccess.cs`), else the LAN address, with the door's port by `Dial`.
`CopyForGuests` hands `CopyText` (the launcher's clipboard, on Ctrl+C) the internet door's join code, else that address; `Copies` and `Copied` say what was copied since the host opened. Coverage: `CSVM.Tests/HostAddressDoorTests.cs`.

## src/UI/Menu/LanDoor.cs
The door's LAN discovery, its `Lan`, over the socket factory the door was built with (`Net/NetCarrier.cs`'s `Lan`, or a suite's). A board's search asks at `SearchAddress`, the broadcast address and each of `Networks`' directed broadcasts by default (`Net/LanBroadcast.cs`), through a `Net/LanSearch.cs` whose games the door merges into `Games`; `SearchFault` says why a search would not open.
A host answers other machines' searches with its advert through a `Net/LanResponder.cs` (`Answering`); a second door on one machine finds the port taken and goes unanswered. Coverage: `CSVM.Tests/LanDiscoveryTests.cs`.

## src/UI/Menu/NetAdmission.cs
Who a host seats, private to the door. It refuses a guest of another version and one the lobby turned away (a wrong password, a boot, the player cap), says why with the lobby's farewell, and hangs up after `RefuseGraceSeconds`. A refused guest is off the door's `Peers`, the wire's peer lists and the launch from the step that refuses it, before ENet's hang-up lands.
Either kind of host seats guests in arrival order and grants each its further seats only from the room the first seats leave. The door hands it the wire, its own joined seats and the cap on every call. The host's granted seats (`HostSeats`) never come out of a seat a guest holds, first or further: it keeps the ones it flies and its first, and a further one waits for room a leaving guest or a guest's dropped pad frees, ahead of guest extras and newcomers. A guest's seat counts against the host only while its picks still ask for it. Between guests the same holds: a further seat a guest was granted and still asks for stands, and another guest's added pad waits for freed room, which goes to waiting guest extras in arrival order. Coverage: `CSVM.Tests/NetPlayFeatureBootTests.cs`, `CSVM.Tests/NetPlayFeatureTests.cs`, the `net-admission-over-cap` suite.

## src/UI/Menu/NetPlayerInfo.cs
What the original asks before a network game opens, engine-free for any presentation: the game's name, password and Maximum # of Players, the remake's Public or Private listing (`Private`, never remembered; `DefaultPrivate` is Private for co-op and Public for a Dogfight), and the player's callsign and voice, with the scripts' limits. `ClampPlayers` holds the cap to the spinner's floor and the kind's cap, four humans for co-op and sixteen for a Dogfight. `IsValidName` is the original's name test.
`PilotVoices` is the Voice list's seven voices with their speaker values (pilot VO ids, `SpeakerFor` reads one off a voice byte) and the pick's voice byte; `CoopHost` is the voice a co-op host's first seat speaks in. `Remembered` and `Remember` read and write the callsign, the voice and the game name in `Utils/OptionsStore.cs` for the next session.
The decode: [../org/multiplayer-messages.md](../org/multiplayer-messages.md). Coverage: `CSVM.Tests/NetPlayerInfoTests.cs`.

## src/UI/Menu/CoopHostFlow.cs
What a co-op host names to its guests, owned apart from the door: the board (`Screen`), the mission, the campaign's progress, the hangar it offers, the debrief's result (`ShowResult`) and the campaign film it shares (`FilmShown`). A career host's result (`ShowCareerResult`) carries the primary and the fee, and each guest's own kills in its flow's objectives field.
It builds each seated guest's `CoopFlowMessage`, naming its first seat and how many it was given, and sends one again only when it changed. It holds the hangar and each seat's settled plane (`ShowHangar`, read back by `HangarAt` and `PlaneOf`) and sends each guest every `CoopHangarMessage` it has not heard as it stands before the flow, so a plain join with no hangar shown sends none. Every seat's callsign goes the same way, as the Dogfight lobby's `DogfightRosterMessage`.
The round of picks is the door's: `NetPlayFeature.ShowCoop` advances it on this module's answer and hands it to every send.
`GuestActs` is a career host's leave for one guest's requests on its Hangar, Crew and Market, kept by peer and never by callsign, which a guest types itself: `SetGuestActs` changes it. It ends when the guest leaves or the door closes, and nothing saves it. Each guest's flow carries its own. `AllowDecals` is the same host's leave for its gang's own decal pictures to go to the guests, off until switched on and ended by the closed door.
Wire: [../org/multiplayer-messages.md](../org/multiplayer-messages.md). Coverage: `CSVM.Tests/NetPlayFeatureTests.cs`.

## src/UI/Menu/CoopGuestPick.cs
One seat's pick at a guest, owned apart from the door: `Airframe`, `Fit` and the Ready it means, set together by `Set`, the hangar plane it names (`Plane`, set by `Choose`), and the walk-out mark `NetPlayFeature.LeaveCoopMission` sets.
It lasts the joined session across flights and starts on `StarterAirframe`, the stock fit and no plane. The door sends it under the host's round and again only when it changed; a new round clears Ready and the walk-out. A co-op host settles a guest's `Plane` against every earlier seat's and seats it on the answer, with the pick's fit while that is the plane it picked.
`NetPlayFeature.CoopReady` is Ready as the host last heard it. Coverage: `CSVM.Tests/NetPlayFeatureTests.cs`.

## src/UI/Menu/DogfightLobby.cs
The Multiplayer Lobby's state over a `Net/NetLobby.cs`, engine-free, one class for both ends.
The host owns the options (environment, mission type, Time, Score or both, Restrict Number of Teams with its bounds, the lives rule), the plane `Rules` (Allow Custom Planes ticked on its first `Show`, as the original's lobby opens) and the teams (a `Net/NetTeams.cs` book), and sends them to every guest; any option change advances the round and clears every Ready, its own included. `CreateTeam`, `JoinTeam` and `LeaveTeam` act on the host's book or ask the host, `Teams` and each row's team read the outcome, `LaunchRefusal` is the team launch check and `TeamOfPeer` a seat's team at launch.
Every airframe byte here is a row of `Mods`, the host's plane mod set: `Pick`, `PickSeat`, a bot's plane (`SetBotAirframe`, `BotRow`), and the rules judge a mod row by its parent. A guest reads the options and the host's player list, and sends its plane (a custom one as its `Build`), fit and Ready under the round it heard once a lobby screen `Show`s it; a changed pick clears its own Ready. `SetReady` runs the original's Ready check, and the host counts a guest Ready only on a plane its rules admit. In a team match (`NeedsTeams`: Capture the Flag, Zeppelin vs Zeppelin, or a Deathmatch once a team stands or while Restrict Number of Teams asks for one) a pilot on no team may not stand Ready (`NeedsTeam`): `SetReady` refuses it, `Step` clears a mark whose team is gone, and the host does not count a teamless guest Ready whatever its pick says. `Say` sends one chat line, which the host relays under the sender's player list name, whatever name the guest wrote; `Announce` posts a host's notice under no name, and `PeerAt` names the peer on a host's row. Every seat a machine flies has its own row and pick (`SeatsFlown`, `SeatPick`, `PickSeat`, and `PickCustom` for any seat's custom plane, sent under that seat's own byte), one Ready standing for all of them until a seat is given or taken; a further seat's row reads the name its machine's first row shows and its pane number there (`NetSeats.FurtherSeatName`), as the launch's roster names it. `SeatOwners` is the rows' machines and places, which the launch's field seats in the same order; that order, not a row's name, maps a row to its seat.
The host also keeps bot rows (`Bots`, each a `DogfightBot` with an id that outlives its place, held in a `DogfightBots` whose list rules the local join board shares), listed and seated after the guests and kept across matches: `AddBot` (a Random plane at veteran, a callsign drawn from `CallsignPool`, balanced across the teams by `Arrange` until the host places it, opening a `Bots` team where one team alone holds a person or a placed bot), `FillTo(n)` (n counts people and bots together), `RemoveBot` and the per-row setters, all refused on a guest and while the host is Ready, and `SetBotAirframe` also on an airframe the plane rules refuse a person's stock pick of, while a rules or course change puts a bot standing on one back on Random; every type takes bots (`LaunchBots`). `FieldSeats` and `BotRoom` keep people and bots within `NetSeats.MaxPlayers`, and a host's `Step` lets the newest bots go while seated people push the field past it, one per seat with a chat notice (`YieldLine`), so a person who joins a full field takes the newest bot's place and a leaver's seat is not refilled; a disbanded team's bots go teamless; `PeopleListed` and `BotsListed` count the list's people and bot rows apart; `WaitsOnMatch` is a guest held in the lobby while its host flies a match; `LaunchRefusal` and `Teamed` count bot rows; `LaunchBots` is what the launch resolves and seats.
`CanLaunch` is the host's gate, every row Ready; the type is `Spec.DogfightMissionType` (`TypeOf` reads the wire byte); `RulesOf` is the `VersusRules` a launch carries, lives clamped to 1..99 and the type with Capture the Flag's option, a Stunt Race its Time box alone, and `LaunchMode` the menu mode it leaves in; `ChapterOf` the chapter an environment flies on, the world its row's number names (Above the Clouds is `C1C`); `EnvironmentNumber` and `ModeOf` are the numbers the original's session setup writes for a row and a launch, and `Teamed` whether any pilot joined a team. Capture the Flag fixes two teams numbered 1 and 2 and offers the five environments with an `MP2` map (`Offers`); Zeppelin vs Zeppelin fixes two teams of any number (`FixesTeams`) on all seven; Stunt Race offers each chapter that ships Danger Zones or has a course in `Courses` (the door's list), sets the Time box to 5, refuses every other option and launches whatever teams stand. `SetCourse` is the host's pick of an authored course for it (null for the Danger Zones): a new round, its `LobbyCourse` (`Net.LobbyCourseMessage`) sent ahead of that round's options to every guest and to each one seated later, refused on a guest and for a course `Flight/Modes/Course.cs`'s `FitsWire` leaves out: one past the one message, or past a racer line's 255 splits. `Course` is the host's pick or a guest's checked copy of the host's word, `CourseRefusal` why a guest refused it; `Course.FromWord` is that one check and wording, which a lobby flight's launch also runs when it builds every machine's run from `LobbyCourse`, and `Course.WordFor` the one builder of a word. `CourseLibrary.Choices` lists what the Course box offers, every course of a chapter that loads and fits, by title; `SetCourse` refuses a course outside a Stunt Race on its chapter, and any options change off either drops the pick for the Danger Zones in the same round, or for the chapter's first course where it ships no Danger Zones, which `SetCourse` then refuses (`Change`); `RefusesCourse` keeps a guest that refused its host's course from standing Ready; a course's plane list reaches every end's `Rules` as `Course.Limits`, so a seat or bot on a plane it refuses is refused as an outlawed airframe is, and the Danger Zones or another course leave no bar behind; `LaunchCourse` is the file name a launch from either end flies, a guest's from its host's word. Setters refuse on a guest and for a greyed choice. `RefusalText` words the team refusals LAUNCH! raises, and `Land` holds a match's `Scores` (from `ScoresOf`, each seat named by its callsign on the session's seat roster with a bot's line marked, the launch's list the fallback, a team match's team lines with their pilots under them), or a stunt race's `RaceScores` (`RaceTableRow`s), and opens the next round.
Wire: [../org/multiplayer-messages.md](../org/multiplayer-messages.md). Coverage: `CSVM.Tests/DogfightLobbyTests.cs`, `CSVM.Tests/LobbyCourseTests.cs`.

## src/UI/Menu/DogfightBots.cs
The bot rows a Dogfight host keeps and the rules every such list follows, engine-free, shared by the network lobby (`DogfightLobby.cs`) and the local join board (`PlayerSetupFeature.Bots`).
`Add` makes a row on a Random plane at veteran under a callsign drawn from `CallsignPool` that neither a row nor a person holds, else `Bot n`; `Rename` (cut to 12, refusing a blank or held name), `SetAirframe` (a plane mod as its id in `DogfightBot.ModAirframe` beside its parent's stock id), `SetSkill`, `SetTeam`, `Remove`, `DropNewest` (the row a joining person takes the place of) and `ClearTeam` (a disband) edit them in place by id. `ResetRefused` puts a row on a refused airframe back on Random, a mod judged by its parent. `Room` and `FillTo` are the 16-pilot rules, and `LaunchEntries` is what a launch resolves through `Session/Roster/BotSeats.cs`.
The owner holds the gates: who may edit, how many pilots its field holds and which team a new row joins. Coverage: `CSVM.Tests/DogfightLobbyTests.cs`, `CSVM.Tests/JoinBoardBotTests.cs`.

## src/UI/Menu/CoopDoorText.cs
The words the network door is drawn in, engine-free and built off the door alone: the host's band
(`HostBand`: the join code and Public or Private when there is one, else port, router address, guest
count, then `HostFallbackLines`, which waits for the master server's outcome: the wait alone while it answers, else `HostAddressLine` and `InternetLine`'s reason), a Dogfight host's `HostCodeLine` and its lobby's pinned rows, the code alone or `HostFallbackLines` (`HostLobbyLines`), each naming Ctrl+C only for `CopyWay.Keys`, and what a COPY control copies (`CopyTarget`), the router's answers
(`RouterStatus`, `PinholeStatus`; `HostPinholeStatus` omits an address already named), what a
guest types (`HostAddressStatus` on the board), an advert's session (`SessionName`), the join and waiting boards' status (`JoinedStatus`,
`WaitingStatus`, naming a join by code by its code), why a guest cannot join by code (`NoMasterServer`, `NoWebRtc`, `CodeJoinUnavailable`), the games list's cells with a version and a Need Password mark (`Status`), a guest's band and its line for players the cap left out, which a host's band also ends on (`GuestBand`, `SeatsShort`), the booted and wrong-password refusals, the refusal naming both
versions (`VersionMismatch`), the one naming the host's plane mods to install (`ModsMissing`), and those boards' rows and presses. The mission's long name comes in as a delegate and a Dogfight's environment is named in the caller's langui table, since only the caller holds it.

## src/UI/Menu/FolderButtonText.cs
The words a folder button's screen shows, CSVM's own: `DesktopModeOnly`, which the version stamp's
icons and the Controls screen's stick profiles button show when `Utils/FolderOpener.cs` refused
the open in SteamOS Game Mode.

## src/UI/Menu/NetDoorAid.cs
The multiplayer doors the `--menu=` screenshot aids stand on: a host door over a loopback wire with
guests already on it and a router stub mapping at a documentation address, and a guest door already
joined to a loopback host advertising a campaign mission. `CoopGuest` stands a guest on a given
host flow and hangar words (`HangarWords`, a host profile's planes held as its seats settle before any guest picks), and `AnswerReady` makes a host's guest Ready, `NameGuests` gives each its callsign from `GuestNames`, and `TellCareerPick` sends a host a guest's career pick word. `DogfightDoors` is a Dogfight host and two
guests on one wire, `PoseDogfight` sets the lobby the `lobby` aid shows, `PlayedScores` and `PlayedBotScores` (named off a seat roster, bots tagged) are the
finished matches its Game Scores page lands, and `LateDogfightGuest` a guest waiting on its host's match. The games list's sample LAN holds one game of
`OtherVersion`, which the list marks. `AidInternet` poses a host's master server: `Listed` gives a
carrier `SampleCode`, or the server is set with no carrier. `CodeGuest` is a shut guest door with a master server, so the games list's Join by Code stands its box, and Offline a door with neither a LAN socket nor a master server. No aid opens a socket or asks a router.

## src/UI/Screens/MenuSeatDevices.cs
The pad side of the shared player setup, for any presentation, over seat 0's `MenuInput` and the
feature. `P1Pad` is the captain's pad, the first to sign on. `Sync` reconciles the
seats with the connected pads: a seat whose pad vanished is unjoined, a vanished captain's pad frees
seat 0, and seat 0's poller is bound to the captain's pad or to every unclaimed one.
`PrimeBoard`, `ScanBoard` and the `BoardScan` it answers with are the join board's and the only way a pad takes a seat, A signing a pad on, B signing it off and Start on the captain's pad casting off, over `SignOn`, `SignOff`, `IsCaptain` and the `IJoinRoster` each board draws its manifest from, whose `Closed` entries are the seats past the feature's `SeatLimit`. A first sign-on takes `P1Pad` rather than a seat of its own, since the keyboard holds seat 1 whatever the manifest says, and `DropSignOns` is BACK giving every one of them back. The first scan after the load gate opens primes, so a button held through the load screen takes no seat.
`PadOf` reads a joined seat's pad back off its
`MenuInputSeat`, and `FlightPads` is the binding a launch carries, the answer the presentation
hands the feature's `Choices`. Read `src/UI/Menu/PlayerSetupFeature.cs` for the seats themselves.

## src/UI/Screens/MenuControlsSeats.cs
The rebinding screen's seat bookkeeping, for any presentation. `Sync` keeps the shared
`ControlsFeature`'s player rows in step with this frame's pollers: a registration stays while the
same poller holds its number, and a seat with nothing to press gets no row. It also follows the
stick profile set into seat 1's registration (`ControlsFeature.Follow`). `Forget` drops every row
on a presentation's activation, since the pause leaf registers the same numbers. `PadOf` is the
identity a context's rows sit on, for the capture reader and the captured control alike. A seat is
staged from the menu poller's live map plus the saved flight and camera maps. Read
`src/UI/Menu/ControlsFeature.cs` for the editing itself.

## src/UI/Menu/InstantActionFeature.cs
Instant Action as a shared `IMenuFeature`, owned by the host's feature set and configured by both
presentations. The option sets are static and decoded: the environments, the mission types with
the bans a chapter and stunt flying impose, the eleven airframes, the militias with their
aircraft and wave accent (`Mech3/InstantAction.cs`'s table), the skills and the preset table. The setup is typed state with semantic
operations: select and confirm an environment (which re-fits the mission type and loads the chapter's own base def), the mission type, the lives,
the race window (3, 5, 10 or 15 minutes, offered by `OffersRaceWindow` to a stunt run with more than one pilot, the join board's bots counted by `Pilots` only while the `RaceBots` toggle is on, the same answer that hides both presentations' lives control, since a race spends none), the four waves, the wingmen, both plane
picks and a preset. `TakesNoWaves` answers for the ace duel and for that race, whose AI would fly armed through its weapons-off rule: the screen blanks or skips the wave and wingman controls, and `BuildDef` leaves them out while keeping the cursors, so a solo run gets them back. `Refusal`/`CanLaunch`, `BuildDef`, `LaunchWingmanFit` and `BuildExit` are the gate and the launch; a Stunt Flying exit with `RaceBots` on carries the join board's bot rows, which race it, and with it off (the default, which `Discard` restores and no file stores) a solo run stays solo whatever rows the board holds. The Course option is remake-only. The constructor takes a course lister of file name and title pairs (the launcher's `Flight/Modes/CourseLibrary.ForLaunch` with its `DisplayName`, a suite's the shipped root alone), read once per `ConfirmEnvironment`. A chapter with an authored course offers stunt flying without Danger Zones (`StuntOffered`, `AllowsEnvironment`, `MissionTypes`), while the static `MissionTypesFor`/`EnvironmentAllowed` and `MenuChapters.DangerZonesFor` stay on the Danger Zones; the network lobby's Stunt Race counts courses the same way (`DogfightLobby.Offers`). `CourseOptions` is "Danger Zones" where the chapter ships them, then its courses' titles in file name order. `Course` is the pick's file name, null for the zones, and a chapter without zones takes its first course. `OffersCourse` holds for stunt flying in a chapter with courses whatever the join board holds, and `LaunchCourse` is the pick it offers. The pick is read through a course loader on every Course or environment change, and its `planes` list answers `PlaneRefusal`/`Admits` for a seat's node (a build by its airframe) and `AdmitsBot` for a join board bot while `BotsRaceCourse` holds. `BuildExit` then leaves with `LaunchExit.Course` and no def, which `SessionSpec.FromMenu` settles as `--course=` is settled; a race also carries the racing bot rows and the window as a Stunt Race `VersusRules`. `ApplyPreset` maps a preset's mission type by key, since courses can widen a chapter's list.
`Discard` resets every field. Decode: [../formats/instant-action.md](../formats/instant-action.md).

## src/UI/Boards/MovieSurface.cs
A movie as something a composition can draw: a `CSVM.Video.MoviePlayback` and the `ImageTexture`
its pixels are uploaded to, made once and updated in place. There is no node, so a caller hangs
the texture where its own layout row puts it and this surface never learns which screen that is.
`Open` answers null for a file that cannot be read or is not a movie, because a screen missing its
background still has everything else on it. `Advance` says whether the picture changed, so a caller
repaints on the frames that need it and no others. Every timing decision belongs to the playback,
which holds no engine type, so this half is the upload alone. Read `src/Video/MoviePlayback.cs`
next.

## src/UI/Menu/CareerFeature.cs
The career as a shared feature, engine-free: the saved gangs (`Careers`), the one open
(`Current`), the name rule (`NameRefusal`), `Start` (on the `CareerOptions` given, the defaults when none, as the roster's blank log passes its picks), `Open`, `Delete`, `Peek` (a saved gang as read and when it was saved, never opened), `SavedAt` (when a saved gang was last saved, its file's write time), and every action a career
screen offers (wait, skip to the next event, take the pending base defence (`TakeDefence`) or event sortie (`TakeEventSortie`, B16), travel to a port (`Travel`, saved only when the zeppelin leaves), the shipyard's `Upgrade` and `RepairGasCells`, `QueueGasCells` for the mechanic, accept, abandon, queue (`Repair` or `QueueRepair`, every worn plane at once by `QueueAllRepairs`), move a plane up (`MoveRepairUp`) or to the front (`MoveRepairFirst`) or unqueue it in the work queue, buy rounds, rockets, airframes, guns or engines, sell any of them or a plane, hire a recruit, fire a crew member, the hangar's `FitEngine`, `FitGun`, `FitArmour`, `FitHardpoints`, `RenamePlane`, `Repaint` (a paint change through a function on the build, which ends the plane's shipped skins) and `PaintGang`, `CommitRefit` (READY's queueing of the visit's work hours, from the entry `Snapshot`), the salvage page's `PickSalvage` and `EndSalvage`, the sale page's `SellCargo`, `SettleZeppelinPrize`, `KeepZeppelinPrize`, `SellFoundPlane`, `KeepFoundPlane`, `RansomCaptive`, `RecruitCaptive` and `ReleaseCaptive`, the crew page's `SetArticles`, and the event box's `AnswerEvent`), each saved at once through
`Session/Career/CareerStore`. Every one of them passes one private `Change`, which refuses them all on a `CareerState.Finished` career (`Over`, "The career is over") and on a co-op guest's copy of its host's career (`Following`, opened by `Follow` and never saved; `Travel`, which saves outside `Change`, refuses it too, G68); `Wait` is refused too while a base defence or an event is pending. The Hangar, Crew and Market actions pass `Ask` first: on a followed copy with a `Relay` set (the host's leave) each goes to the host as a `CareerRequest`, stamped with the followed save, and the copy stays as it is; the host's `ApplyGuests` checks every value off the wire, then replays each through the action of its name, refusals included, and refuses one whose stamp is not its career's, whose indices may name another plane, recruit or captive. The refit's picks pass `Fit`: a guest's visit (`OpenRefit` with a `Relay`) fits its own copy, which holds still under `Follow` until the visit ends, and keeps each pick (a paint pick as the paint it left); `CommitRefit` sends them as one request and `Restore` drops them, both putting the copy back on the host's latest save; `FollowSortie`, the host's sortie draft, ends the visit unbooked. The host replays a visit's picks in order on its one plane and books them, and one refused pick restores the career as the visit found it. `IsFinished` reads a saved career's end once for the roster, dropped on a save or a delete. `Careers` is read once too and dropped on a save, a delete or a `Close`: the store reads every save to list the names, and the roster shelf asks several times a frame (F61). `CompleteSortie` applies a flown sortie's result only while its contract
is still active, which the apply closes, so a second delivery changes nothing; the feature outlives a
flight. The career's own rules are `Session/Career/CareerState`'s. Starting
planes (`CareerState.Starter`) take their stock guns and display name off the stock loadouts, which also name the
ammunition, rockets and airframes the career shows (`AmmoLabel`, `RocketLabel`, `AirframeLabel`). `StockFit` is an airframe's stock loadout, which a starting, found or bought plane wears and the market's price line reads. The stock loadouts are read once, on the first ask, and kept: the Market tab asks for them on every line many times a frame. `Nations` is the map's polygon set, `Weather` the board's weather table and `Names` the names a captive's seed picks from, each read once from a loader the constructor takes (`CareerNations.Load`, `CareerWeather.Load` and `AceNames.Load` in the game, none by default, so a unit test never reaches Godot). `Accept(id, terms)` takes an offer on negotiated terms. `Open` settles a launch an Ironman career saved and never landed (`Jobs.SettleLaunch`) and saves at once. `MarkLaunch` saves an order's launch under Ironman and `DropLaunch` drops one whose world failed to build. `RestartSnapshot` is the launch's `Snapshot` for the pause menu's restart, null without second chances (Ironman's included); `Snapshot` and `Restore` stay open for the refit page's SCRAP IT, an in-menu undo no sortie passes through.

## src/UI/Menu/Original/CareerPoseAid.cs
The `--menu=career[:page]` aid over the launcher's scratch store: the career state under `OriginalLogbookScreen.Pose`, which picks, focuses or lifts what a pose shows on the logbook's screens (`IsAid` says whether a value is one, whose store must be a scratch one). The roster shows two gangs and a typed name; every other aid opens the first gang, posed as `docs/org/menu-inventory.md` lists, and opens its screen through the host. `:debrief` grows the gang to four planes and pilots and applies a fixed strike result with three enemy downs, every plane past the first a wreck and each flown by the crew in seating order, `:salvage` continues it onto the salvage sheet, `:briefing-desert` moors at Barstow and briefs its first inland desert strike with its rendered map (`GeneratedMap`), `:briefing-desert-coast` a coastal one (each waiting days for the offer, at most 120), `:briefing-raid`, `:briefing-crossing` and `:briefing-overland` take a base defence at the mooring, an ambush on the crossing to Hollywood and one over the plains on the trip to Sky Haven and open its briefing, `:contracts-<port id>` moors at any port of `career_ports.json` and shows its board, a port flying a biome or beside one in its region with its first generated offer picked after the days it takes (`:contracts-barstow`, `:contracts-hollywood`, `:contracts-waimea`), an unknown id refused as an unknown page is, `:briefing-sites` briefs the `--career-seed=108` C3 strike naming two sites and `:debrief-sites` debriefs it quit with the first site met, `:briefing-waypoints` and `:debrief-waypoints` the same for the `--career-seed=179` C3 waypoint patrol, `:briefing-recon` and `:debrief-recon` the same for the `--career-seed=63` C3 recon over two checkpoints, `:briefing-recon-hollywood` briefs seed 2's recon moved to C2, whose checkpoints lie past the chapter's chart and are pinned at the window's edge (G90), `:briefing-smuggling` and `:debrief-smuggling` for the `--career-seed=399` C3 smuggling run, its debrief won with one alert, `:briefing-rival-nation` and `:debrief-rival-nation` for the `--career-seed=360` C3 patrol turned on a rival nation (F51), `:debrief-fates` debriefs a won job double-crossed by its employer with a wingman flown off as a traitor, three rival aces killed, captured and escaped, and bounty hunters, a rival gang and a support flight met, `:last-debrief` the collectors' win with the hull down that ends the career, `:flightcheck` first grows the gang to four planes and pilots, `:planepick` does too with the last plane's engine damaged, `:ammo` stocks AP rounds and stock rockets, `:map` and `:voyage` open the Chart, `:brig` fills the brig with a corporation's pilot, a pirate gang's hand and a rival's captured ace, and `:prizes` leaves `PrizeHaul`'s debrief. `FillSeats` grows a gang to every seat and `PrizeHaul` is a won sortie's capture for the prize aids; the tests use both.

## src/UI/Menu/Original/MapSheets.cs
A map on paper, `MapSheets`: its windows, each a `MapWindow` (a plain latitude/longitude rectangle mapped linearly into an authored one, with no projection) with the sheet cut to it and that sheet's paper margin. A port stands in the first window holding it, else the last. The sheet is a printed political map painted by `scripts/PaintCareerChart.py` (`CSVM/data/career_map_chart.jpg.bin`, with a `.mask.png.bin` giving its deckled edge; window, margin and sources in `career_map_ground.json`): A2's nations as flat colours on Natural Earth's coasts, lakes, rivers and faint relief, each nation's name set in Libre Baskerville, sized to its nation and laid along an arc fitted to its midline, clear of the chart's notes, its pins and the ports' names. The game draws no nation itself. A port's pin is a small city, three outlined blocks on a base line (`CityBlocks`), red, the moored port's blue, the picked one ringed; the cities are a page laid over the names. `Spread` nudges clustered pins apart on the chart alone (travel keeps the true lat/lon), and `PortLabels` names five ports in bold Libre Baskerville (`LanguiFace.Chart`, loaded from `data/librebaskerville.ttf.bin`), each under its pin, west of it or between two pins. The painting script holds the same two tables as `SPREAD` and `LABELS`. The gang's zeppelin is the pause sheet's own zeppelin icon (`NW-m1wv_icon`, escape.zrd's MYZEP, shrunk to three tenths), level above the moored city. `PinBox` is a pin's hit box, cut at the midpoint toward a pin standing within it. The career's one set is `CareerChartPage.Sheets`, which the Chart, the sortie sheet and the refit's table draw. Given a `LogbookMotion`, `Compose` lays the zeppelin with its bob and the dashed pencil route marching from it to the picked port (`CareerSortieBriefing.Dashes`) on one panel that follows the clock (`BoardLayers.AddMoving`), under the names and the cities, and the picked port's pulse (a red ring spreading and fading from its city) on another over them; without one the zeppelin stands still in the map's own layers.

## src/UI/Menu/Original/CareerMapContent.cs
What the Chart writes of travel, pure over a `CareerState`: whether TRAVEL can go to the pick, a port's tag lines (`PortTag`: name, the blank `MarksLine` the tag draws `Marks` on, a skull per threat point and a crane at a shipyard, the trip's "1 day" or "N days" and fuel, and the refusal unless the raiders' line stands for it; the map names the region) and the moored note's lines (`StatusLines`: the mooring, the last trip, the raiders; a held trip reads "Under way to" its port with no trip lines).

## src/UI/Menu/Original/CareerLedgerContent.cs
What the ledger shows, pure over a `CareerState`: every day's entries summed by category, newest first, as the day and category, the amount and whether it cost the gang, a day's categories in their latest entry's order (`Entries`), this week's in and out (`Week`), and this week's entries totalled by category (`WeekByKind`: money in, then money out, then debt moved with no cash). The logbook's `CareerLedgerSpread` draws them.

## src/UI/Menu/Original/CareerReputationContent.cs
The words of the career's standing, pure over a `CareerState`; the Standing spread lays them out. `Met`: the factions the gang has met, a standing off 0 or named on the board's offers or the taken contract, the best standing first. `Cells`: a standing row's standing, name and tier (hated, disliked, neutral, liked, trusted, `Standing.Tier`). `Kind`: what a faction is (Nation, Corporation, Security company, Militia, Pirate gang), "Unknown" for one off the table. `Gang`: a rival's name and home region, its strength (`Rivals.StrengthOf`), grudge and ally, then each ace, the leader first, as four cells: rank, name, airframe and state (active, away until a week counted from 1 as the status tag counts it, captive, dead, defected). `Pacts`: the newest `PactsShown` (5) kept `AllianceNews` naming a faction, newest first, as its day, allied with or broke with, the other gang and the pact kind when the record has one; `PactCount` counts them without writing them. `Gauged`: `Met`, then the rival gangs not met yet, the factions the Standing spread gauges.

## src/UI/Menu/Original/CareerSortieHost.cs
The career's sortie state behind the logbook's sortie screens, which `OriginalLogbookScreen` holds. FLY on a taken contract is live only by `Jobs.CanFlyContract` and opens the briefing (`Open`) over a `CareerSortieDraft` with the ammo board's content over it (`Ammo`, a `CareerAmmoPage`), which the armourer's chit edits. LAUNCH leaves with a `CareerSortieExit` carrying the `SortieOrder`, the captain's seat flying its order's fit (`Launch`). A `CareerDebriefReturn` opens `ShowDebrief` (`UI/Campaign/CareerDebriefPage.cs`, whose content the logbook's debrief draws); `Debrief` is the debrief shown, null once it is left, `FlyAgain` the return's offer of a restart (false once it is left), and `LeaveDebrief` lands on the salvage sheet while `Spoils.Salvage` holds a pool, else on the Chart.
On an open co-op host's door (phase 6 C23) `Guests` are the joined guests, and each takes a wingman's seat: the one the host pinned through the pilot list (`SeatGuest`, `UnpinGuest` when a pilot is picked back), else the first free one by `CareerSorties.GuestRefusal`. `GuestAt` and `GuestRefusal` answer per draft seat, a seat with no pilot taking none. A guest asks for another AI wingman's seat itself (#482): `TakesSeat` says which it may, `AskSeat` sends the seat under its own count on the guest's pick word, which rides on every later pick, and the host's `StepHost` settles a new ask after the pick in join order. `GuestFlies` says whether a guest flies a draft seat, on a host by `GuestAt` and on a guest by the draft word, the one rule `SettleGuestPick` and a guest's plane list both read. The ask pins the guest there and every other guest where it flies, so none slides into the seat it leaves; a seat `GuestRefusal` refuses or another guest flies is refused with "a guest already flies it" on the guest's pilot cell. A host's later pin overrides an ask until the guest asks again, and `Open` counts each guest's last ask as settled, so an ask for the sortie before pins nothing. LAUNCH then carries the door's wire and those seats as `GuestSeats`. The debrief calls `TellGuests`, which keeps `GuestResult` (the primary, the fee, each guest's kills by `PlaneReport.Guest`) until the next launch. An act's draft word names its mission, which a guest opens with `CareerSortieDraft.OpenLegends`. Its guests fly seats of their own after the gang's (`CareerSortieDraft.SeatSpareGuests`), each in a free gang plane or a loaner with no pilot, and pick that plane and its loads off the host's hold as a contract's guest does; LAUNCH carries them as `Spares` (`SortieOrder.Guests`). An authored scenario's draft lists its guests with no draft seat (`CareerDraftGuest.Spare`), as does any other contract's but a pilot duel's for a guest left without a wingman seat, and LAUNCH carries those guests' spares or loaners as `Spares` (`UnseatedSpares`), read before the door's wire releases the guests. `LaunchRefusal` words an act's greyed LAUNCH: why its picks make no order. `Packed` is the career packed for the wire, again only after a save, which the draft word and the host's saved word (`CoopCareerKind.Saved`, G68) both carry. On a guest `StepGuest` follows the draft's career on the host's sortie screens and, between sorties, the host's last saved one. A draft over a generated world waits in `HearOrders` until this machine has made that world (`SortieGround.Ready`); `AwaitsWorld` is that wait, which the logbook covers with its Loading box.
The debrief also keeps `DebriefWord`, the shown debrief's word as JSON (`Told`: `CareerDebriefPage.Word` with its chart's marks, `CareerSortieDebrief.Marks`, G70), until the next launch (G69). A guest keeps the draft of the host's briefing it last left as `Briefed`, whose chart its debrief draws under the heard marks when the flown contract's id and seed match it (`CareerSortieDebrief.ChartOf`), or a Legends act's draft for an act. On a guest `HearDebrief` takes the host's word of the round its flow shows once, as `HeardDebrief`; `Report` is the outcome line and report the debrief draws, the host's own or the heard word's with the guest's planes first (`CareerDebriefWord.FlightFor`, by the guest's `CoopFlowMessage.Slot`), and a guest's `LeaveDebrief` opens its CO-OP page (`OriginalLogbookScreen.OpenGuest`). A draft from the host drops the heard debrief.

## src/UI/Menu/Original/CareerActionPage.cs
The base of one career page's keys, state and presses, with no drawing: the logbook spreads build rows on its keys and hand a press to it. The roster (`CareerRosterPage`), the bridge (`CareerBridgePage`), the contract board (`CareerContractsPage`), the hangar (`CareerHangarPage`), the port (`CareerPortPage`) and the crew (`CareerCrewPage`) each keep one, built once by `OriginalLogbookScreen` and handed to the spreads that show them, so a row's rule lives once however many spreads show it: the bridge's on the Chart and the Timeline, the port's on Market, Aircraft, Zeppelin and the Crew tab's brig. A page reaches the career, the host and the router's doors (`OpenBridge`, `OpenSortie`). What a page's rows say lives in its content class, pure over the career.

## src/UI/Menu/Original/CareerContractsPage.cs
The contract board's keys and presses, a `CareerActionPage` that keeps the picked offer (by id) and the points spent on it, which `CareerContractsSpread` draws (`Bargain`); the rules are `CareerContractsContent`'s. A press on an offer picks it and starts its negotiation afresh. Per term (Fee, Salvage, Expenses, and No questions only where the job can draw heat, `Heat.CanDraw`) a minus and a plus row spend the points of `NegotiationPoints`. ACCEPT takes the pick through `CareerFeature.Accept(id, terms)`, refused with its reason while a prize waits, raiders close in, an event waits or the career is over, and starts the contract's generated world on a worker (`SortieGround.Warm`); FLY opens the briefing through the router (`FlyContract`), or while a raid stands untaken flies it as FIGHT THE RAIDERS (`CareerBridgePage.FightRaiders`), ABANDON calls `CareerFeature.Abandon`. `Pick` sets the pick and its points for the contracts aids.

## src/UI/Menu/Original/CareerContractsContent.cs
What the contract board shows, pure over a `CareerState` and the weather table: an offer's head (`OfferHead`, `BoardHead` with the modifiers' fee and threat, a `ContractHead` whose threat `CareerContractsSpread.ComposeHead` draws as F63's skulls in a column between the title and the right-aligned fee, on the board, THE JOB and the orders slip), its sides and terms lines, what the radio reveals (`Revealed`), THE JOB's lines (`JobLines`) and head (`JobHead`), the job standing over any pick (`Job`: the taken contract, else the pending raid as `Jobs.DefenceContract`), a raid's head (`RaidHead`: AMBUSH for one met on the way, else BASE DEFENCE, and its threat) and terms (`RaidLines`: who raids by `CareerSorties.DefenceFaction`, else "Raiders under no flag"; the open sea, the generated ground or the mooring with the weather; "No fee"), the pick still on the board while no job stands (`Picked`), ACCEPT's refusal, the points line, and per term (`TermWords`) its points (`Term`), a spend (`Spend`) and what the points buy (`TermText`). `Modifiers` rolls an offer's `ContractModifiers`, never saved. `WeatherLabel` names its weather after the expiry, the rolled kind's label or else the world's variant's (`career_contracts.weather_*`; light cloud names nothing), which the orders slip lists as its weather threats.

## src/UI/Menu/Original/CareerHangarPage.cs
The hangar's keys and presses, a `CareerActionPage` that `CareerHangarSpread` draws; the rules are `CareerHangarContent`'s. QUEUE puts a plane's repair in the work queue and on a queued plane takes it out (`ToggleQueue`), a ticket's DROP takes it out (`CareerFeature.UnqueueRepair`), UP moves it a place up, FIRST to the front, and QUEUE ALL queues every plane `CanQueueRepair` takes (`CareerFeature.QueueAllRepairs`). STRIP ALL takes every gun and the engine into the hold (`CareerFeature.StripPlane`). `CanRefit` says whether REFIT and STRIP ALL stand, which they do with a hangar feature (the shell's `canRefit`); REFIT itself is the spread's, the plane's blueprint on the table.

## src/UI/Menu/Original/CareerHangarContent.cs
What the hangar shows, pure over a `CareerState`: a plane's state, repair and queue lines (`PlaneText`), whether its UP and FIRST rows and QUEUE ALL are live (`CanQueueAll`, which the debrief's QUEUE ALL shares), QUEUE's toggle (`ToggleQueue`) and the hold's stock by kind for its page (`HoldStock`: rounds, rockets, guns and engines, each a name and a count). For the Hangar spread it also writes the deck's heading (`DeckHeading`) and a plane's condition report (`FitLines`: armour by zone, engine, guns with a damaged one marked, hardpoints), its damage and work line (`DamageLine`), and for the refit blueprint's one-line parts list the engine and a gun in short words (`ShortEngineWords`, "Engine: Medium 2"; `ShortGunWords`, "Twin .50"); for the Aircraft spread, `FitLines` of any `PlaneInstance` and its damage with the repair quote (`ConditionLine`); the queue's job tickets (`Tickets`, over `Workshop.WorkOrders`: number, plane, job, hours left and done day; a plane's repair and refit are one work order, so one ticket), the planes whose repair is not queued (`NotQueued`) and the queue's hours a day moored here (`RateLine`).

## src/UI/Menu/Original/CareerPortPage.cs
The port's keys and presses, a `CareerActionPage` that four spreads press through: the shelf's and the trade's rows on the Market and Aircraft tabs, the zeppelin's on the Zeppelin tab and the brig's on the Crew tab. It keeps whether the trade is the market's or the sale's (`TurnTo`, `MarketPage` or `SellPage`; a spread turns it before a press) and the found plane a KEEP asks about on a full deck (`Keeping`, which the Aircraft spread reads). A shelf row buys its lot (`CareerPortContent.Buy`); a trade row acts on `CareerPortContent.TradeLines`, the sale's led by the prizes (`CareerPrizesContent.Lines`): a found plane's SELL IT and KEEP IT, which with the hangar deck full turns the table into the gang planes to sell for room and CANCEL; a captured zeppelin's SELL and RANSOM; each crate kind's one and ALL at the moored port's `CargoPrice`; and per captive RANSOM, RECRUIT (`CareerFeature.RecruitCaptive`) and RELEASE (`CareerFeature.ReleaseCaptive`). A zeppelin row (`ModuleRowPrefix`, `CellsYardKey`, `CellsQueueKey`) calls `CareerFeature.Upgrade`, `RepairGasCells` or `QueueGasCells` through `CareerZeppelinContent.Rows`.

## src/UI/Menu/Original/CareerPortContent.cs
What the port trades, pure over a `CareerState`: the shelf's lines (`ShelfLines`: the week's specialist rounds in the calibres the gang mounts, then its rockets), a shelf line's price, cells and buy, the market's and the sale's table rows with their refusals and actions (`TradeLines`, the sale's led by the prize rows), and the port's, the broker's and the sale's lines. For the Aircraft spread, `AircraftLines` gives its BUY or SELL table as `AircraftLine`s: the shelf's airframes, each with the stock-fitted plane it sells as and `PlaneBuyPrice`, then its used offers (`Used`), each the plane `Market.UsedPlane` delivers at `UsedPlaneBuyPrice`, or the found planes marked PRIZE (their SELL IT and KEEP IT keys) and then the gang's planes, each line with its `TradeLines` key and refusal.

## src/UI/Menu/Original/CareerPrizesContent.cs
The prizes the port's sale settles, pure over a `CareerState`: their rows with refusals, actions and tags (`Lines`, a captive's tag from `CaptiveTip`), and the found plane a KEEP still asks about (`Keeping`). `CareerPortPage` keeps the asking; `Lines` starts and ends it through a callback. A captured zeppelin's SELL and RANSOM rows are `ZeppelinLines`, which `Lines` and the Zeppelin tab both read. The brig's RANSOM, RECRUIT and RELEASE rows are `CaptiveLines`, which `Lines` and the Crew tab both read; `CaptiveTop` is the first one's index in `Lines`.

## src/UI/Menu/Original/CareerZeppelinContent.cs
What the Zeppelin tab shows, pure over a `CareerState`: the modules' upgrade rows and the wrecked cells' two repairs (`Rows`), each with its refusal, action and tag (`ModuleTip`), and the lines under them (`Lines`). `CareerPortPage` keys the rows.

## src/UI/Menu/Original/CareerCrewPage.cs
The crew's keys and presses, a `CareerActionPage` that `CareerCrewSpread` draws; the rules are `CareerCrewContent`'s. FIRE asks before `CareerFeature.Fire` (never the captain), a pilot's raise calls `CareerFeature.RaiseSkill` (`RaiseRowPrefix`, indexed by crew index times six plus the stat), HIRE takes a candidate of the week's `Recruits.Candidates`, read afresh on the press since a save or load rerolls them (`CareerFeature.Hire`), and an Articles choice calls `CareerFeature.SetArticles`.

## src/UI/Menu/Original/CareerCrewContent.cs
What the crew shows, pure over a `CareerState`: the skills in raise-row order (`Skills`) and whether a raise row is live (`CanRaise`, a stat point to spend below 9), a member's morale cell (`MoraleCell`), the cause of its last morale move in words (`MoraleCauseWords`, none before the first) and caption lines (`CrewLines`, the record counting sorties, kills and crashes, and the level, experience toward the next and points), a recruit's lines and HIRE's refusal, the traits a pilot holds (`TraitsOf`) and a trait's tag (`TraitTip`, its figures from the tunes), and the Articles' line and a choice's tag (`ArticlesTip`). For the Crew spread it also gives the heading with the quarters' bunks (`CrewHeading`), the wage bill line (`WageBillLine`), a member's one list line (`ListLine`: the injury, else the first caption line) and what Articles pay a hand (`ArticlesPay`, the tag's second line), and a skill's word (`SkillWord`) for the personnel file's stat rows.

## src/UI/Menu/Original/CareerSalvageContent.cs
What the debrief's salvage sheet shows, pure over a `CareerState`: the pool's listed items (`Listed`), an item in the port's words (`Name`), why it cannot be taken (`TakeRefusal`), its sale price and the picks left.

## src/UI/Menu/Original/CareerPlanePickContent.cs
What the flight check's plane list shows, pure over a `CareerState` and the `CareerSortieDraft`: a plane's three cells (`Row`: name, airframe, and fit for the seat, another seat's, grounded and why, or flown against the gang by a rebel), and its heading for a seat (`Heading`). `State` is a plane's state on its own, which the roster's plane cell shows.

## src/UI/Menu/Original/CareerBridgePage.cs
The bridge's keys and presses, a `CareerActionPage` that the Chart and the Timeline press through; its words are `CareerBridgeContent`'s. FLY (`FlyKey`), the Chart's, opens the taken contract's briefing as CONTRACTS' FLY does. `FightRaiders` is FIGHT THE RAIDERS' press, which CONTRACTS' FLY makes too while a raid stands. The skip row (`SkipKey`) names `CareerState.NextEvent` and its days ("SKIP TO PAYDAY (3 DAYS)") and skips to it, or with a base defence pending reads FIGHT THE RAIDERS, takes the defence as the contract (`CareerFeature.TakeDefence`) and opens its briefing, the Contracts tab instead when the gang cannot fly it (ABANDON there concedes it), or with an event pending reads ANSWER THE EVENT and raises its box. WAIT A DAY (`WaitKey`) is greyed, and refused by `CareerFeature.Wait`, while a base defence or an event is pending. A pending event sortie (`Jobs.PendingEventSortie`, B16) has its row (`EventSortieKey`), FLY THE EVENT: and its kind, live while no other contract, base defence or event waits, which takes it as the contract (`CareerFeature.TakeEventSortie`) and opens its briefing as FIGHT THE RAIDERS does. A pending event (`Jobs.PendingEvent`, the debt warning among them) stands as the shell's message box (`AskEvent`, which the router raises on opening the Chart and after a trip): the event's text filled by `CareerEvents.Fill`, then its two or three choices numbered, the debt warning's payment with its sum, over one button a choice labelled with its number (three take the left, centre and right slots, two the outer pair), the answer going through `CareerFeature.AnswerEvent`. Back takes the last choice, as the box's Escape does. None rises on a co-op guest's followed career. None stands on a finished career, whose skip row reads THE CAREER IS OVER greyed. `AskScuttle` asks before `CareerFeature.Delete`, for the roster's picked gang. `:event` poses the Chart under a stowaway's three choices naming a rival and the port, `:debt-warning` under the debt warning's two, `:finished` a finished career's Chart.

## src/UI/Menu/Original/CareerBridgeContent.cs
What the bridge's rows and lines say, pure over a `CareerState`: the skip row's label (CONTINUE TRAVEL once a held trip's defence is over, #501), the event sortie's row and whether it is live, whether WAIT A DAY is (not while a trip is held), and the pending event's box (its filled text with the choices numbered, and how many). An offer's head line is `CareerContractsContent.OfferHead`. `OfferHead`, `OfferTerms` and `PlaneStatus` (the taken contract's head and terms, a plane's state) are the Chart's (`CareerChartContent`).

## src/UI/Menu/Original/CareerCaptainPage.cs
The page a new gang's captain is made on (`CareerCaptain`, `Spread` false, no rail): three turned papers on the table's wood. The newspaper prints `CaptainStory.Print` for the page's captain, the roster's typed gang and its options: the paper's name, the headline, the photo between two arrows with the name under it, and the sentences as one `BoardNote` in the chart's serif, a dashed gap for each unanswered question. The answer under the cursor prints before it is picked, and the sentence of the question on show is lit. A press on a sentence or a gap (`SentencePrefix`) opens its question on the picked answer; those rows stand where the renderer last drew the entries (`BoardNote.Spans`). The name card holds three boxes (`FirstKey`, `CallKey`, `LastKey`) and the three pronouns; the question card one question with its answers (`AnswerPrefix`), arrows to the others, and on the fifth a box for the player's own words, which stand before a picked answer until one is picked anew. A pick goes on to the next question, and the last one to the stats.
The stats are the question card's last: each one's name, its pips with the points the player placed in the pen's colour, what it does in the player's hands (`CareerCrewContent.PlayerTip`) and the two arrows that place a point or take it back (`StatUpPrefix`, `StatDownPrefix`). An answer changed later takes back the points that no longer fit under `CaptainStory.MostFirst`. The last point goes on to START. The sentences' rows stand last, because the shell keeps its cursor by place and they come with the first drawing, and `Stay` moves the cursor off an arrow its press shut.
`Ready` rolls a name and a photo (`CareerFeature.RollCaptain`) with nothing answered, or keeps the captain Back left; `Clear`, on a start and at the CAREER door, forgets it. RANDOM rolls a whole captain, places the points and shows the stats. The pictures on offer are the player's own (`CaptainPictures`), the page opening on the first, then the shipped pilot photos; one that does not decode is passed over. START is live with a name, five answers and every point placed. It is `OriginalLogbookScreen.StartGang`, and nothing is saved before it.
`Edit` lays the open career's captain on the page instead, under the career's own name and options. A settled captain's stats stand there without arrows; one made before there were stats opens on them. The button reads DONE and calls `CareerFeature.EditCaptain`; Back changes nothing, and both return to the captain's file. The save's own picture is on offer first, since its file may be gone, and no photo the crew wears is. A rolled captain comes with their name and the first photo that goes with it (`CaptainStory.Named`), nothing answered.

## src/UI/Menu/Original/CareerNewspaper.cs
Draws the newspaper for the captain page and the Crew tab, both from a `CaptainArticle`. `Print` is the front page as a turned sheet: the paper's name, the headline, the photo with the name under it and the article as a `BoardNote`, which the captain page has lit and reported (`BoardNote.Spans`). `Clipping` is its folded top, the headline over strokes in place of print. `Sheet` is the plain paper under every one of them and the captain page's cards.

## src/UI/Menu/Original/CareerRosterPage.cs
The gang roster's keys and presses, a `CareerActionPage` that `CareerRosterShelf` draws: a saved gang's spine key (`GangRowPrefix`) opens it onto the Chart, or onto the salvage sheet while a pool waits (`OpenBridgeOrSalvage`), an option row's arrows (`LessPrefix`, `MorePrefix`, both under `OptionPrefix`, then the row) step the new gang's `Options` through `CareerRosterContent.Step`, and START (`StartKey`) opens the captain page (`OriginalLogbookScreen.OpenCaptain`), live while `CareerFeature.NameRefusal` passes the typed name (`Draft`, typed through `Type`, the router's `TypeText` on the roster). That page starts the gang on both; a start, and the CAREER door, put them back to the defaults. Its words and name rule are `CareerRosterContent`'s.

## src/UI/Menu/Original/CareerRosterContent.cs
The roster's words and name rule, engine-free: a saved gang's label, marked "(finished)" by `CareerFeature.IsFinished`, the name box's refusal once something is typed, and `Typed`, the draft after a frame's typed characters and erase (printable ASCII up to `CareerFeature.NameLimit`). The blank log's six option rows (`OptionRows`: region, position, economy, pilot death, second chances, Ironman) are `OptionLine` (what the row sets and its value), `Steps` (false for second chances under Ironman, so its row greys) and `Step` (the next or previous value, wrapping, a switch flipping either way; Ironman off gives second chances back). For the open log, `Summary` (last saved, day and week, cash, planes, crew), `Options` (region and position, the economy, then Ironman, pilot death off and second chances off where they hold, the last unsaid under Ironman) and `Next` (the taken contract's two telegram lines or a finished career's end, else the first coming event, both in `CareerChartContent`'s words). `LastFlown` is the gang saved most recently (`CareerFeature.SavedAt`), which the shelf marks with its ribbon: a sortie's return saves (`CareerFeature.CompleteSortie`), but so does every change at the hub.

## src/UI/Menu/Original/CareerRosterShelf.cs
The career's gang roster (`CareerRoster`, `Spread` false), the CAREER door (`OriginalLogbookScreen.Open`): on a wall of dark wood panelling (the `wall` slot) instead of the table, with no rail, a bookshelf hangs (the `shelf` slot at `ShelfX`, `ShelfY`: two sides and a top, open at the back so the wall shows between them, and the shelf board whose top edge is the spines' feet, y 470). On it the saved gangs' logs stand spine out side by side (`ComposeSpine`, the `spine` slot's `gang` frame), each spine its gang's row with `CareerRosterContent.GangLabel` down its label, top to bottom, and the blank log last (the `blank` frame, `BlankKey` `LB_BLANK`), its label the name typed so far or "NAME THE GANG". The last flown gang's log (`CareerRosterContent.LastFlown`) leans `Lean` degrees clockwise about its foot's right corner, and a red silk ribbon (the `ribbon` slot) hangs from its foot over the shelf board, drawn under the spine so its top tucks under the foot (`RibbonX`, `RibbonTuck`); the blank log never takes it. Its row stays upright and its focus mark leans with it. A press on a spine picks its gang (`Picked`), never opening it, and a press on the blank log opens it: the log's place on the shelf stands empty and the log lies open over the shelf on a veil, the career logbook's open log at 0.62 (`OpenScale`, so its width, height and pages keep `CareerLogbookChrome.LogHalf`, `LogHeight` and the page's proportions; `ComposeOpenLog`), centred on the board. While it is open only its rows stand: its area as a dead row (`OpenLogKey`), so a press on its paper does nothing, and a press anywhere off it finds no row and reaches the router's `CloseDropdown`, which puts the log back, as Back does, the cursor on its spine. A gang's log heads the gang's name over `CareerRosterContent.Summary` and its `Options`, read through `CareerFeature.Peek` (the save as read; last saved is the file's write time, `CareerStore.SavedAt`, since the save holds no time), and WHAT'S NEXT over `Next`, with OPEN (`OpenKey`, `LB_OPEN`) and SCUTTLE (`ScuttleKey`, `LB_SCUTTLE`) at the right page's foot. The blank log heads A NEW GANG over "Name the gang:" and the name box (`CareerRosterPage.NameKey`, ruled in ink), with the name's refusal in red under it; down the right page, from the box's level, the option rows, each two small plaques (`<` and `>`, as the Contracts terms' minus and plus) before its `OptionLine`, the second chances row greyed in faded ink under Ironman; and START (`CareerRosterPage.StartKey`) at the right page's foot. The arrows are cursor rows like any other, so a pointer press or Accept on one steps its option. Up to eight gangs, so nine logs at most, the row centred on the board (`SpineX`). The name box's label is the roster page's `Draft`; START, or Enter (Accept) in the box while the name passes, is `CareerRosterPage.StartKey`, and OPEN is the picked gang's spine key, both pressed on `CareerRosterPage`: OPEN opens the gang onto the Chart (or the salvage sheet while a pool waits), START the captain page, whose Back finds the blank log open as it was. SCUTTLE raises the bridge's box (`CareerBridgePage.AskScuttle`) for the picked gang, which deletes the save on Scuttle and leaves the roster standing; no gang is opened to ask. With no log open, Back leaves the career to the top level. The slide to the chart and the book into its corner are E52's motion.

## src/UI/Menu/Original/OriginalLogbookScreen.cs
The career's screens in the Original presentation, remake-only: the 16:9 table with the brass tab rail and the flight log laid over it, behind the CAREER door under the join board's and present only over a `CareerFeature` (`OriginalShell.Logbook`). It owns every career screen: the roster, drawn as `CareerRosterShelf` on the panelled wall (the `wall` slot) with no rail; the ten tabs in rail order (`Tabs`: Chart, Contracts, Hangar, Crew, Market, Aircraft, Zeppelin, Standing, Ledger, Timeline), each a screen (the Chart is `CareerBridge`, Market `CareerPort`, Standing `CareerReputation`, the others their namesakes); and the sortie's briefing, flight check, debrief and salvage screens, routed to `CareerSortieBriefing`, `CareerSortieFlightCheck` and `CareerSortieDebrief`, whose rail shows the sortie's steps. It builds the `CareerActionPage`s (roster, bridge, contracts, hangar, port, crew) and hands each to the spreads that press through it (`Bridge` and `Port` are the two several spreads share), holds the sortie's state (`CareerSortieHost`: `Draft`, `Ammo`, `Debrief`, `OpenSortie`, `Launch`, `LeaveDebrief`, `ShowDebrief`) and owns the doors between screens: `Open` (the CAREER door: no career open, the roster with no name typed and the default options), `OpenBridge` (the Chart), `OpenBridgeOrSalvage` (the salvage sheet while a pool waits), `AskEvent` (the bridge's event box). `OpenCaptain` (the captain page) and `StartGang` (its START) stand between the roster and the Chart. `CapturingText` and `TypeText` carry typed characters to the roster's name box, the captain page's, the refit's or the Zeppelin tab's, which the shell asks on those screens. Leaving the Hangar tab with a refit on the table asks `CareerHangarSpread.AskLeave`'s box first when the visit changed the career, the tab opening after Book it or Scrap it, and otherwise takes the refit off unbooked (`LeaveRefit`). Its rows are the tabs (`TabKey`, `LB_TAB_<WORD>`), then on a spread the log's `OriginalRow.Cover` (`LogCoverKey`), then the page's. A click or Accept on a tab, or `StepTab` from the shell's `PreviousTab` and `NextTab` edges, opens that tab with the cursor on its plate; the step wraps round, Timeline's next being the Chart and the Chart's previous Timeline; on a sortie `StepTab` walks the steps. The controls of those two commands stand at the rail's ends, the tabs' and the sortie steps' alike (`CareerLogbookChrome.ComposeRailHints` over `IOriginalScreenHost.Hint`): LB and RB on a pad, the keys' words on the keyboard, nothing where the seat's device has no binding; the presentation recomposes on the seat's device handover. Opening the Chart raises a pending event's box. A key's or a pad's press on a spread follows the pad rule (`CareerLogbookPage.ActionAfter`), and Back from a right page's row returns to the pick (`BackTo`) before the page's own Back. Back closes a spread onto the Chart. On the Chart it raises the shell's box "Close the log of <gang>?": OK closes the career onto the roster's shelf (`Open`) with the cursor on the gang's spine, and Cancel, or Back again, stays; on the roster Back leaves for the top level, and a co-op guest's Chart closes onto its CO-OP page. A click on no row reaches `CloseDropdown`: on the roster it puts an open log back; on a tab the page's `ClickOff` first puts an open sheet away (the Crew spread's personnel file, the Aircraft spread's full-deck question). When that closed nothing, a click on a spread outside the log's leather (the shell's `Pointer` outside `LogCover`'s rectangle, on the dimmed chart or the table) closes the spread onto the Chart as Back does, while one on the bare paper (a cover hit, which the shell reads as no row) does nothing. On the Chart, the refit and the sortie screens a click off does nothing more. The Chart's closed log (`ClosedLogKey`) opens the last spread shown (`OpenLast`, Contracts before any). While a trip is held (#501) the Market and Aircraft tabs are closed: their plates grey, `OpenTab` refuses them, `StepTab` steps over them and `OpenLast` opens Contracts instead. `Compose` sets the board 1067 wide, draws the table and the rail, lets the page draw on the table (`ComposeTable`), then on a spread lays the Chart under the log (`CareerChartPage.ComposeUnder`, no row of it listed) and the open log as one page over it, whose veil dims the chart and whose pages cover its text, and the page's own layers as a second over it with `BoardLayers.AddPage`, so no stroke or line of the table's shows through the paper and a page's fills (a picked row's wash) draw over the paper rather than under it. The tab plates stay on the board's own layers, above which the page never reaches. `Lists` takes a sortie page's list too and `StepSideways` hands a sideways step to it (the chit's load) or to a refit's paint box, `StepVertical` an up or down one, which the shell asks before it moves the focus (the debrief's report scrolling under its buttons), or off a sortie the tab's page (the Ledger's entries). `Compose` first reads the arrival (`LogbookMotion.ArrivalFor`) against the screen it last composed and starts its motion. While the log flies out (`Open`) it draws the closed log's cover growing from its corner to the open log's right half over the rising veil, and the spread waits unseen though its rows already take a press; on a `Close` it draws the cover flying home over the Chart's paper as the veil goes. Where the flight lands the log opens on its spine (`ComposeSpread`): the `log_open` strip's frame stands for the left half over the right half's still art, the landed cover before its first frame, and while the plate faces up the cover's words ride it (`ComposePlateWords`: `CareerLogbookChrome.ComposeCoverWords` moved with the plate's middle, grown with its nearness and narrowed by its slant). On a `Turn` the `leaf_turn` strip plays over the open log, backward to a tab left of the last (`ArrivalFor`'s turn read against the tabs' order). The leaf carries its two faces' writing: `LeafFaces`, made once a turn from the page it lifts and the page it lands as, which `OriginalPresentation` renders to a texture once (a live picture named `LeafFacesName`); `ComposeLeafWriting` cuts it into strips along the leaf posed as `build_leaf_turn` poses it, seen from the strip camera. While the log opens the right page's writing shows as the cover clears it and the left page's once the cover lands. While a leaf turns, the page it lands on keeps the last spread's writing (the log last laid, kept as the turn starts) and the page it uncovers shows the arriving spread's, each page cut from its spread's writing by `CareerLogbookChrome.Part`. A step between one sortie page's two screens (the debrief's report and salvage) arrives as a `Flip` of its clipboard's sheet, backward to the earlier rail step (`CareerSortiePage.RailStep`). `Advance`, the presentation's per-frame step, runs the clock and asks for a compose while the table shows. `WarmArt` names the art a motion first draws part way through (the three strips, the open log's boards and pages), which the presentation warms while a career screen shows (F61).
`Pose` stands a `--menu=career[:page]` aid over `CareerPoseAid`'s state, picking, focusing or lifting what the pose shows; an aid it adds nothing to is the pose aid's alone, and `docs/cli.md`'s `--menu` entry lists them. `career:chart` (and `map`) is the map aid's gang with Hollywood picked on the Chart and TRAVEL focused, `voyage` the same after TRAVEL, `voyage-held` that trip held half way by raiders with FIGHT THE RAIDERS offered (the hold laid on, not rolled) and `voyage-continued` the same after the fight with CONTINUE TRAVEL pressed; `career:contracts-taken` the bridge aid's taken contract on the Contracts spread, `contracts-raid` the map aid's gang with raiders met on the crossing on it, `chart-leave` the bridge aid's Chart under the box B raises, `chart-close` the Chart come back to from it so the log flies home, and `contracts-tag-first` and `-last` Hollywood's board with a full radio room and its second or last offer focused; `career:roster-shelf`, `-blank`, `-picked`, `-scuttle` and `-contract` the roster aid's shelf filled to eight gangs, its blank log open on the typed name, `-ironman` that log with Ironman on, `-options` Hollywood Hellcats started on Colorado, Notorious, Harsh, pilot death off and Ironman with its log open, Hollywood Hellcats' log open with the cursor on OPEN or under its scuttle box, and Rusty Gulls' open with a contract taken; `career:captain` and `captain-done` the captain page at its third question, and with every question answered and the player's own words at their longest; `career:hangar-picked`, `-stripped` and `-tickets` the hangar aid's fourth plane picked, its second stripped, or both Devastators stripped and the first picked; `career:refit-blueprint` and `-N` the hangar aid's first or Nth plane's refit (`ShowBlueprint`), `career:refit` its first plane's work order with gun 3 taken off and a nose press bought, and `refit-parts`, `-armour` and `-paint` that work order lifted to gun 1's parts, the presses or the paint, `refit-paint-colour` and `-decal` the paint with colour 1's list or the nose decal's grid open, `refit-leave` that work order under its leave box after RB; `career:crew-picked`, `-hire`, `-scrolled`, `articles`, `crew-brig` and `brig` the Crew spread with the starting pilot's file, the first live HIRE, the last member's file, CHANGE opened, or the brig's rival ace picked; `career:market-buy` and `-sell` the Market spread with a part's BUY greyed, or over a stocked hold with its rounds picked; `career:aircraft-buy`, `-used`, `-sell`, `-full` and `prizes` the Aircraft spread's BUY with the cash for its first plane or, picked, its first used offer, the prizes aid's capture on SELL with its waiting prize picked, and that prize's KEEP pressed on the full deck; `career:zeppelin` and `-away` the Zeppelin spread with the gas cells picked, at Hollywood's shipyard or at the start port with the cells wrecked and a captured zeppelin waiting; `career:standing-rivals` the reputation aid with two pilots defected to the last rival, scrolled to it; `career:ledger-payday` a week with a payday, a fee and two sales summed into one line; `career:timeline` the hangar aid's queue with a contract taken, raiders closing in, the captain and two pilots hurt and the shipyard at work; `career:flight-check`, `-pilots`, `-planes`, `-chit`, `-chit-pad`, `ammo` and `planepick` the flight check with every seat filled, eight more pilots with wingman 1's pilot list lifted, the last plane in the shop with wingman 1's plane list lifted, the captain's chit over a hold one full load of magnesium and one rocket short of a rack, that chit with the pad stepped to the second mount, the captain's chit, or the captain's plane list; and `career:turn` and `turn-back` the bridge aid's Contracts spread seen open then the Crew tab, or the Crew tab then Contracts, so a leaf turns forward or back under `--menu-time`; `career:sheet-flip` and `sheet-flip-back` the flight check seen with its roster on top then wingman 1's pilot list lifted, or that list seen then laid back, so the roster turns up over the clip or back down; and `career:debrief`, `debrief-fates`, `last-debrief` and `salvage` the debrief aids on the debrief's clipboard, the last on its salvage sheet, over the flown contract's chart drafted again through `CareerSortieDraft.Open`, the aid's wrecks pencilled round the sortie's pins and an ambush beyond the first, away from the start.
Co-op: `StepCoop` names a career host's boards to its guests each frame, no mission and the gang's name, then the last sortie's result (`CareerSortieHost.GuestResult`) on a debrief flow. Leaving the career closes a host's door. `OpenCoop` opens a host's `CareerCoopPage` (`CareerCoop`), whose HOST CO-OP is `ToggleCoop`. `OpenGuest` opens `CareerGuestPage` (`CareerGuest`) for a guest whose host names no mission (`NetPlayFeature.FollowsCareer`), and `GuestLaunch` is its `CareerGuestExit` on whatever page shows, carrying `CareerSortieHost.GuestOrders`: the chart and orders `HearOrders` composed off the last host draft it heard on any page, on a `CareerFeature.Sibling` career, when that drafts the contract the host launched. `TellGuests` is the Legends pages' seam. Each host frame also applies the requests of the guests with leave (`CareerFeature.ApplyGuests`), held back while a refit lies on the table; a guest's frame sets its career's `Relay` while its host gives leave, which keeps the Hangar, Crew and Market rows live, the refit's included. Every move of a guest off the tabs (the host's briefing, its debrief, the guest page, a dropped link) takes an open refit off the table unbooked (`CareerHangarSpread.LeaveRefit`).

`FlyContract` is every FLY of a taken contract. While the contract's generated world is being made (`SortieGround`) a Loading box stands over the page, with a Cancel; over a co-op guest's page it has a LEAVE, which asks as Back does.
A Legends briefing plays (#474): the presentation calls `AdvanceBriefing` once a frame, which runs the draft's `LegendsBriefing.Playing` while the briefing step shows and restarts it on each arrival, and reads `NarrationStarts` and `NarrationWav` as it reads the campaign's; off the step both read 0 and "". `ReplayBriefing` starts the reveal and the narration over. The `career:legends-briefing:<seconds>` aid holds the reveal that far in for a capture, as `campaign-briefing:<seconds>` does.
A host's `StepCoop` also sends its career packed as last saved (`CareerSortieHost.Packed`, `NetPlayFeature.TellCareer` with `CoopCareerKind.Saved`), a guest joining later hearing it on its next step (G68). A guest follows it between sorties (`CareerFeature.Follow`), and lands on its Chart from the CO-OP page once that career has arrived, after joining and after a debrief (its page's FLIGHT LOG opens the Chart again): the ten tabs, their spreads and rail as the host sees them, turned freely. `FollowsHost` holds on those tabs too, so the host's briefing still pulls the guest in from one. On a followed career `BuildRows` greys every row not in `Browsing` (the rail, the log, a list's pick, a filter, a sub-tab, the hold's bookmarks), `OpenSortie` opens nothing, and the Chart's Back opens the CO-OP page rather than closing the career; `CareerFeature`'s `Change` refuses every action besides.
On the debrief board the host also sends its debrief (`CareerSortieHost.DebriefWord`, `CoopCareerKind.Debrief`, G69). A guest back from the flight opens it over its CO-OP page or a tab once (`CareerSortieHost.HearDebrief`), and `FollowsHost` holds while it shows, so the host's next briefing pulls the guest in from the debrief too.

## src/UI/Menu/Original/LogbookMotion.cs
The career logbook's flat motion, engine-free: one clock the router advances, the arrival it last saw (`LogbookArrival`: `Hub`, `Open`, `Close`, `Turn`, `Unroll`, `Step`, `Flip`, `Voyage`, picked by `ArrivalFor` from where the logbook stood, `LogbookPlace`, as the prototype's `arrival()` picks), and the timings each composer reads. A composer asks how far a motion has gone (`Progress`, `Flying`, `Unroll`, `Hands`) or a loop's phase (`Bob`, `March`, `Pulse`) and draws that pose, so a board stays a function of state and time. `Advance` asks for a compose each frame until one has drawn the last motion the arrival's composers read at its end; the loops ask for none, being drawn on panels that follow the clock (`BoardLayers.AddMoving`), which the presentation poses each frame over the standing board. `Drop` and `DropDocument` set a page's shift and growth, solid, and hide it before its turn; `Stamp` sets its growth and fade. `Ease` is CSS's cubic-bezier, `Unrolled` a picture cropped at an unrolling edge. A sliding document comes in over the whole unroll on a curve, from `SlideLow` below and turned `SlideTurn`, both settling to 0, and a dropping one lands as the unroll does. The rendered strips (`log_open`, `leaf_turn`, `sheet_flip` in `slots.json`, evenly spaced in time with their easing rendered in, frame k of n the pose at (k + 1) / (n + 1) of the time, the flip holding its end as one frame more) play through `Strip`: the frame an arrival's share of its time reaches (`Frame`: -1 the start's still art, n the end's), and `Posed` gives the share of the motion a frame poses for the writing that follows a frame, the forward strip run back in time when `Arrive` marks the arrival `Backward`, and null once landed or under the settled pin. The timings are the prototype's at 1/1.2 and all TUNE.
`LaunchPin` is what a new clock reads: `Settled` unless the launcher lets it run, so unit suites, `--run-tests` and `--det` see every motion finished and every loop at rest, and `--menu-time=` pins a time for a capture. Tests: `CSVM.Tests/LogbookMotionTests.cs`; the input-during-flight rule in `OriginalLogbookTests.cs`.

## src/UI/Menu/Original/CareerLogbookPage.cs
One logbook tab for `OriginalLogbookScreen`: its screen, whether it lies in the open log (`Spread`, false for the Chart and for the Hangar while its blueprint lies on the table), and virtual rows, lists, a press, Back (false leaves it to the router), a click on no row (`ClickOff`, which the router's `CloseDropdown` passes on; the Crew spread's file closes on it), what it lays on the table under its paper (`ComposeTable`, the Chart's map), an up or down press it takes before the cursor moves (`StepVertical`, the Ledger's text scrolling) and a compose into its own layers, which the router lays over the table whole. The class as it stands is a blank spread; a page derives from it and keeps its content class. The pad rule (PLAN-career-logbook F70) is the base's: a page with a list on the left and the pick's actions on the right names its picked row (`PickKey`, scrolled into view) and those actions best first (`PickActions`). After a key's or a pad's press on the picked row the router moves the focus to the first live action (`ActionAfter`), or leaves it on the row when none is live; a pointer's press only picks. Back with the focus on a row of the right page returns it to the live picked row (`BackTo`), ahead of the page's own Back; Back on the list is the page's and the router's as before. The actions: ZEPPELIN UPGRADE, then the wrecked cells' REPAIR AT YARD and REPAIR IN SHOP (the picked row is the one pressed, a repair's row included); AIRCRAFT the line's BUY or SELL, then a prize's KEEP, none while the full deck's question asks; CONTRACTS the fee's plus, then ACCEPT, then FLY (ABANDON never), and a term's button or ACCEPT that its press greyed goes on to the first live of them (`CareerContractsSpread.ActionAfter`); HANGAR QUEUE REPAIR, then REFIT, none on the hold or a refit; CREW a pilot's live RAISE, then FIRE (which asks), or a captive's RANSOM, RECRUIT and RELEASE, none while the recruits show; MARKET BUY, then SELL.

## src/UI/Menu/Original/CareerSortiePage.cs
The base of one sortie step on the logbook's table, beside `CareerLogbookPage`; the briefing, the flight check and the debrief (C33 to C36) derive from it and fill its document. `OriginalLogbookScreen` routes the shell's calls to it on the screens it `Shows` (its own by default: `CareerBriefing`, `CareerFlightCheck`; the debrief's `CareerDebrief` and `CareerSalvage`). `Compose` draws the strategic chart on the table through `CareerChartPage.Sheets`, then lays one page over it with `BoardLayers.AddPage`, so none of the chart's names show through: the soft veil below the rail (0.36, lighter than the open log's), the sheet's map window as bare paper, the step's `Map` picture stretched into the window, the `sortie_sheet` art, the `sortie_roll` at the sheet's right edge, the step's document, then as cards thrown on the sheet (`CareerLogbookChrome.Card`, each at a fixed tilt) the `sortie_title` block at the sheet's `title` rectangle, naming where the chart is in capitals like a map's cartouche (`Title`, the draft's `CareerSortieDraft.ChartName`; blank with none; on one line, or two for a name longer than the card) and the hub's own stopwatches (`CareerChartPage.ComposeWatches`, the career's heat and fame). Placement is the prototype's sortie screens at 1/1.2, except that the sheet stands just under the rail and the `Watches` lie side by side under its lower left, faces on the table and bows on its foot margin, so they cover none of its grid or letters: the sheet's body `Sheet` (30, 50, 584x434), its `MapWindow` (42, 62, 560x410), the `Document` column (637, 58, 403x534) for the step's document and plaques. `Map` gives a picture and the world rectangle (`EscapeRect`) it shows, null leaving the paper; with one, `ComposeMap` pins on the sheet over its frame through `Window`, the window as an `EscapeMap` over that rectangle. The rows are the rail's steps (`Rail`, by default the sortie's three `Steps`, `StepKey`, `Key`, `LB_STEP_<WORD>`: CHART, BRIEFING, FLIGHT CHECK; the debrief's DEBRIEF and SALVAGE), plates four of which would span the ten tabs, each live by `StepLive`, then the document's (`DocumentRows`). CHART opens the hub, BRIEFING and FLIGHT CHECK their screens with the cursor on their plate. LAUNCH is no step: it is the flight check's plaque under its board alone (the user's call). `Step` (the previous-tab and next-tab commands) walks Chart, Briefing and Flight check without wrapping. `StepSideways` is a step's sideways change on its focused row, none by default, and `StepVertical` an up or down press that scrolls its document under the focused row instead of moving the focus, none by default. Back on the briefing opens the Contracts spread, as the briefing board's does, and on a later step the briefing. `ActivateDocument`, `ComposeDocument`, `ComposeRow` and `Lists` are the step's, and `Go` takes a step's page to another step, first calling the step's `Leave`. On an unroll (`LogbookMotion`) the sheet's crop widens from its left edge with the roll riding at it, the map's marks and the title card waiting until the paper is out; then the pins and the stopwatches drop in turn, and the document with its rows comes in as one, with the unroll or on each step: the orders slip drops to land as the sheet is out, and a step whose `DocumentSlides` (the flight check's and the debrief's clipboards) comes in from the right edge on a curve over the whole unroll, landing with it (`LogbookMotion.DropDocument`). `RailStep` is the rail step that opens a screen.

## src/UI/Menu/Original/CareerSortieBriefing.cs
The sortie's briefing on `CareerSortiePage`'s frame, over the `CareerSortieDraft` the router's sortie host holds (`OriginalLogbookScreen.Draft`). The map window shows `CareerSortieDraft.Window` at the window's shape: the chapter's own sheet, loaded from the game data at run time, or a generated world's chart, both cut to a band that centres the pins. `ComposeMap` draws a pencilled start mark on the sortie's start (`StartMark`, held inside the window's edge when the start lies past it) and a dashed pencil line from it to the first pinned objective, on a multi-site strike or a waypoint patrol running on from each site's or waypoint's pin to the next. Each objective gets a `pin_objective`, numbered by its objective, at the mean world position of its `Sites`, or one on each base pad its sites stand on (`CareerSortieDraft.PinGroups` over `MissionSpec.Pads`, which a chapter world never has); each clump of `Threats` (points within 1.5 pin rooms of a clump's first) one red `pin_threat` at its mean. A pin for several carries "x<count>" on a scrap of paper at its head's right. Every pin stands clear: the first objective's pin and the line to it are placed first, and a pin that would overlap a placed pin, a count, the start mark or the line tries a fixed ring of steps aside and hangs on a dashed pencil leader from its true point. The document is the typed orders slip (`orders_slip`), a card thrown at 0.7 degrees (`Slip`, 642, 63, 392x467): SORTIE ORDERS, THE JOB's head (`CareerContractsContent.JobHead`: a raid's AMBUSH or BASE DEFENCE with no fee, else the board head), "Employer: " and "Target: " with `CareerSortieDraft.Sides`' names (a base defence or ambush under no flag "Target: raiders under no flag", a side with no faction left out), the briefing's text, then from the slip's foot up OBJECTIVES, KNOWN THREATS and TERMS. OBJECTIVES lists each of the sortie's objectives, numbered as its pin, as "Primary: " or "Secondary: " and `CareerBriefing.Objective`, then the bonuses the radio revealed (`CareerContractsContent.Revealed`); the threats are the revealed ambush or double-cross, the weather ("Weather: " and each of `CareerContractsContent.WeatherLabels`) and the night, or a generated world's dawn or dusk; the terms are the four `TermText` lines. The text takes the room left between the job and the sections, a wrapped block the renderer shrinks to fit. FLIGHT CHECK (`GoToFlightCheck`, the briefing board's key) and BACK TO THE LOG (`ReturnToCabin`, onto the Contracts spread) stand under the slip. `ComposePins` is the map's drawing on its own, which the flight check's and the debrief's charts repeat; it answers where each pinned objective's head stands, which the debrief stamps. `Pencil` is its graphite stroke. Given a `LogbookMotion`, `ComposePins` lays each pin on a page of its own that drops after the unroll in its turn, and the line to the first and the route on from it march on a panel that follows the clock; `Dashes` draws a marching pencil line, the Chart's route too. A Legends draft's map is its original briefing instead (`ComposeStory`), its slip the mission's name, OBJECTIVES and TERMS (`StoryTerms`). Where the draft's `LegendsBriefing.Playing` stands, the map draws that reveal as it stands and OBJECTIVES writes the lines it has revealed, so the briefing plays on the campaign briefing's timeline; a REPLAY plaque (`ReplayBriefing`) stands between the two, and the contents binding (P, the pad's X) presses it too (`OriginalShell`). The flight check and the debrief draw the end state.

## src/UI/Menu/Original/CareerClipboard.cs
A clipboard in a sortie step's document column, generic over the page's sheets (an enum whose default is the top sheet): the `clipboard` board with its body on `CareerSortiePage.Document`, a `sheet_blank` peeking 3 px out under the showing sheet, the showing sheet (`Sheet`, 383.3x441.7, in the slot the caller names, `sheet_chit` for the flight check's chit) and the `clipboard_clip` over their heads, laid as one page (`Compose`; `LayBoard` lays it with no sheet held), which answers the layers for the sheet's writing that the caller lays over it so its fills draw over the paper. `Plaque` puts plaques under the board, sharing its width, and `Heading` writes a sheet's heading with its count against the right. It holds the sheet showing (`Showing`) and whom it is for (`Subject`): `Lift` lifts the top sheet to another with a fresh list at its top, `Drop` puts it back. A lifted sheet's list is a `CareerLogbookChrome.Scroll` across the sheet's writing (`WritingX`, `WritingWidth`, `ListTop`, `ListFoot`). The flight check's roster is the first use; the debrief's report and salvage sheet (`CareerSortieDebrief`) the second. A `Lift` from the top sheet arrives as the motion's `Flip` and a `Drop` as a backward one; `Show` sets the sheet a screen of its own shows (the debrief's salvage), whose flip the router's arrival plays. `Lay` lays the page's writing, then the top sheet where the flip puts it (the `sheet_flip` strip, the plain paper of every top sheet), then the clip over it. A lifted sheet's top sheet lies turned up over the clip, under it, the strip's last frame. Turning up, the top sheet uncovers the lifted sheet's writing as it goes; turning down, it covers the lifted sheet's writing, kept from the last frame laid, as it goes, and the top sheet's writing appears as it lands. While the top sheet lies within about 20 degrees of flat (the strip's first two frames) its own writing rides it.

## src/UI/Menu/Original/ScenarioEditorScreen.cs
The scenario editor (PLAN-career-scenarios D31, the prototype's layout C), a `Control` the launcher stands in the menu's place for `--scenario-editor[=<id>]`, over no career and no world. A `ComposedBoardView` draws the logbook's pieces with no career state: `CareerLogbookChrome.ComposeTable`, the sortie sheet (`CareerSortiePage.ComposeSheet` with no map, its title card the world's place from `CareerPorts`) and a still clipboard (`CareerClipboard.LayBoard`). The chart goes under the sheet's paper art, framed whole at its own aspect in `MapWindow`: a chapter's escape-dialog sheet (`EscapeDialog`, `CampaignSequence`, from the player's game files) cut to `CareerSortieDraft.ChartFrame`, or a biome's `GeneratedMap.MapOf` through `CareerSortieDraft.GeneratedChart`. A chapter with several sheets shows the one holding the most placed items, CHART n/m stepping through them. A generated map is solved and rendered in `_Process` a frame after it is asked for, one a frame, the last asked, and cached by biome and seed, so a reroll shows its seed at once and its map a frame later (the render itself still takes that frame). Markers and placed zeppelins are `CareerSortieBriefing.Pin`s (the enemy's `pin_threat`), the route `Dashes` through the waypoints, checkpoints and drop. The fields are Godot controls laid over the clipboard's sheet, under the chart and as plaques under the board, through the board's `BoardFit`, in a theme of the logbook's inks at the fit's scale. The list shows Yours, Shipped and Skipped from `ScenarioLibrary.Current`, the picked one's chart and figures, and OPEN (a player folder's alone), FLY, DUPLICATE, EXPORT and REMOVE (which asks). The order sheet edits a `Scenario` record: name, world, seed with REROLL, a generated map's time (an option list of dawn, day, dusk and night, absent on a chapter, which resets it to day), the weather (an option list of the map's kinds, `Scenario.WeatherKinds`, live on a chapter as on a biome, each named by the board's word or "light cloud" and "as authored"; a map change keeps a kind the new map lists and resets any other to its default through `Scenario.WeatherOn`), job, briefing, each side's flights (militia, plane by the militia's aircraft, count, tier or nine ratings; a hostile flight's wave, ace and its name, and its patrol: a ring with its radius, none, or a world net by its chart label N1, N2...), the enemy zeppelin, its type and its name, the later waves' trigger and delay, the gang's seats and zeppelin, the allies; under the chart the placement and the marker tools, and the picked item's X, Z and STRIKE OFF. The marker tools are the kinds `Scenario.Reads` allows for the job (B15), so a marker left over from another job stands only as a loader reason; the first marker opens picked. A picked target or asset picks its id from `SiteCatalogue.TargetIds` (written null for the first), a start or entry takes a whole-number heading and height that may stay empty, and an entry picks its wave among those the hostile flights fly. The tools lie on the wood, so their labels are in the paper's colour and their fields on paper (`WoodTheme`). A click places the tool's marker (start and drop are held once and an entry once a wave, so another moves it; a new entry takes the first wave with none), a drag moves one, a right click strikes it off. An entry's pin reads E and its wave. SHOW NETS draws the world's nets (a chapter's harvested routes, a generated world's from `GeneratedSites.From` solved with no pins), cached by map and seed, faded and labelled, a patrolled net and each ringed flight's ring about its wave's entry and a later wave's with none about `Hub` (the placed enemy hull, else a placed scenario's marker centre) in the enemy's red, with each patrolling flight's engage range dashed and leash dotted (`Reach`), each labelled; the circle whose field has the pointer or keyboard is lit, SHOW NETS on or off. Every edit reads the scenario back through `Scenario.Read` with the loaded plane mods; the reasons, then the duel's own (no wingmen, no allies), are listed in red at the sheet's top, and SAVE and FLY grey while any stand. Names are drawn as plain text. SAVE writes through `ScenarioLibrary.Save`, IMPORT and EXPORT open the system's file dialog, and leaving unsaved edits asks first. Labels and refusals are in the sheet's words: a job by `CareerBriefing.Title`, a trigger spelt out, and a loader reason's field path named as the sheet names that field (`Plain`), `markers[n].heading` as `Marker n+1, heading`, and a job named in a reason by its title. Every button wears the career's plaque art (`CareerLogbookChrome.PlaqueLook`), and the table's compass moves along its plank beside the marker tools so it stands under no plaque. FLY opens the flight check (C21), also the start view for `--scenario-flight=<file>`: a row a seat, the captain the player and each wingman an AI pilot, a fixed plane shown loaned and an open seat a pick of `ScenarioTestFlight.Planes`, first the scenario's captain's plane, else `ScenarioTestFlight.OpenSeatPlane` (the Fury). A file that does not load lists its reasons and greys LAUNCH. LAUNCH calls `TestFlight` with the scenario and the picks; the launcher sets it, and null greys FLY and LAUNCH. Esc or BACK returns to the view the check was opened from.

## src/UI/Menu/Original/CareerSortieFlightCheck.cs
The sortie's flight check on `CareerSortiePage`'s frame, the chart showing the briefing's map and pins (`CareerSortieBriefing.ComposePins`), over the `CareerSortieDraft` the router's sortie host holds. The document is a `CareerClipboard` whose sheets are `FlightSheet`: the roster on top, then a seat's pilot list, plane list or armourer's chit. The roster heads FLIGHT ROSTER with "N of 4 seats fly" and PILOT, PLANE and LOAD, then four seat bands. A drafted seat has three cells: the pilot (name and the six stats in the crew page's words, "The captain flies seat 1." for the captain, "No pilot: this plane stays home." for an empty wingman seat), the plane (name, airframe, `CareerPlanePickContent.State`, red when it cannot fly) and the load (`CareerSortieDraft.LoadRows` in two columns, each gun's round and each hardpoint's rocket). A seat the draft does not fill reads "No seat". A launch the picks refuse writes `CareerSortieDraft.Order`'s refusal in red at the sheet's foot. The cells are rows: `PilotKeyPrefix` (`LB_PILOT_<seat>`, the captain's never live), and the original board's keys for the plane and load (`PlaneKey`, `LoadKey`: `ChangePlane`, `ChangePlane:<seat>`, `ChangeAmmo`...), the plane cell live only while another plane can fly, as CHANGE PLANE stands. LAUNCH (`FlyMission`, live while the order stands, leaving through `OriginalLogbookScreen.Launch`) and BRIEFING (`ReturnToBriefing`) stand under the board. A pilot or plane cell lifts its seat's list with the cursor on the seat's own entry, washed: no pilot then the crew's pilots in enlistment order (skills and traits; "this seat", another seat's, "free", or a hurt pilot's injury from `CareerCrewContent.ListLine`), or every gang plane (`CareerPlanePickContent.Row`'s airframe and state). An entry that cannot take the seat is faded with its reason in red (`CareerSortieDraft.CanSwapPilot`, `CanSeatPlane`). Entries (`PickKeyPrefix`) scroll at a 40 px pitch, nine to the sheet, with the bar; BACK TO THE ROSTER (`RosterKey`) and LAUNCH stand under the board. A pick seats through `SwapPilot` or `SeatPlane`, both swapping with a seat that holds it, and drops the list with the cursor on the cell; Back drops it too, and on the roster steps back to the briefing. The load cell lifts the seat's armourer's chit (`sheet_chit`) over a fresh working copy of the ammo board's content (`OriginalLogbookScreen.Ammo`, a `CareerAmmoPage` with `AmmoSeat` set), so the chit's keys, entries and greying are that board's: ARMOURER'S CHIT with the seat and plane, then one row per mount (`FIELD:<row>`, the board's field key: each gun group with a gun, then each pylon the plane has) with its load, count and cost (`CareerSortieDraft.Mount`). Under the rows, the focused mount's list of what the hold has (`ENTRY:<index>`, the board's list entry keys, which take no focus from the pointer): each type's armour and health damage a hit and a gun's fire rate or a rocket's blast radius from the game's `WeaponDef`, the stock `Left` once every flying plane is loaded ("no limit" for slug) and the catalogue price (a lot of 100 rounds, a rocket; slug "free"). A type the board's field greys stays listed, faded, with its count; a gun's round the hold alone holds no full load of greys even on a seat that stays home, and a mount whose load its field greys (a kept rack flying empty) writes its line faded. The focused mount follows the keys' and pad's focus; under the pointer only a click picks it, so a hover crossing the mounts on its way to the list leaves it. A press on a mount from the keys or pad puts the focus on its list at its load, and a pick or Back puts it back on the mount. On the pad the focused mount draws A before its name and the d-pad's left and right either side of its load. Left and right step the focused mount's load to the next type its field allows, skipping a greyed one; a pressed line takes it (`CareerAmmoPage.Take`); on a pylon, SAME ON EVERY HARDPOINT (`AllPylonsKey`) puts its rocket on every pylon whose field allows it (`RocketOnEveryPylon`). Each pick is live, as the roster's are: a step, a line or the action that changes the load writes it into the seat at once through the board's ACCEPT (`CareerAmmoPage.Commit`, which saves the plane's kept rockets). REARM (`RearmKey`, #462) stands beside BACK TO THE ROSTER (`RosterKey`) under the board, absent on a co-op guest: it reads "REARM $N", the cost of what `CareerSortieDraft.RearmLines` buys, and greys as plain REARM while it buys nothing (nothing short, every short line uncovered, or `Market.RearmRefusal` while raiders hold the trip). Its press is `CareerSortieDraft.Rearm` for every flying seat the machine edits (`CareerSortieHost.Edits`), then a fresh working copy. The chit's foot names in red the refusal, else each line REARM cannot buy and why. BACK TO THE ROSTER it and Back drop the chit with the loads kept, the cursor on the load cell. A new draft, or a step away (`Leave`), puts the roster back on top. The page draws every row itself into the clipboard's writing, the focus mark included, so nothing of it lies under the board.
The host opens the door from `CareerCoopPage`. While it is open the host band (`OriginalCampaignScreen.ComposeBand`) sits at the table's foot. A seat a guest flies names the guest in its pilot cell, with its pilot staying home. Each joined guest follows the crew's pilots in a wingman's pilot list, faded with `CareerSortieHost.GuestRefusal`'s reason where the seat takes no guest. On a co-op guest the pilot cell of another AI wingman's seat it may take is live (`CareerSortieHost.TakesSeat`), and a press asks its host for that seat (`AskSeat`, #482); its own seat's lifts its pilot list. A loan seat's plane cell reads its loaned build and "Loaned plane" for its state, never red, and is not live (C21).

## src/UI/Menu/Original/CareerSortieDebrief.cs
The sortie's debrief on `CareerSortiePage`'s frame (C36, with C30's salvage), over the `CareerDebriefPage` the router's sortie host holds (`OriginalLogbookScreen.Debrief`). It `Shows` two screens, so every door into them lands here: `CareerDebrief`, the report, and `CareerSalvage`, the salvage sheet, the rail's two plates DEBRIEF (live while a debrief stands) and SALVAGE (live while `Spoils.Salvage` holds a pool). The chart is the briefing's (`CareerSortieDraft.Window`) when the draft the host keeps is of the flown contract (`CareerSortieDraft.Contract`, matched by id and seed), else bare paper. The title card names that chart's place (`Title`), blank without it. Over it a pencil cross stands where each enemy fell (`EnemyDown.At`) and a red ring with AMBUSH where the ambush came in (`SortieResult.Ambush`), each through the window; then `CareerSortieBriefing.ComposePins`, each objective's pin with a tilted MET or MISSED stamp under its head (`Stamps`: a primary as the report's primary line reads, `SortieEnding.PrimaryMet`; a secondary, a multi-site strike's site and a waypoint patrol's waypoint, met when the ending counts it; a won sortie's every primary reads MET, since a guest's ending carries no list). A result with no recorded positions pencils nothing. The document is a `CareerClipboard` (`DebriefSheet`). The report heads AFTER-ACTION REPORT with the results' outcome, then `Report`'s lines at a 17 px pitch, scrolled with the bar: OBJECTIVES (`CareerDebriefPage.ObjectiveLines`), THE FLIGHT (`FlightLines`), THE BILL (`BillRows`, each value against the right) and RESULTS (`Results`), every line today's debrief gives. The lines are text and take no cursor, so a walk from the rail lands on the buttons at once; the wheel, the bar's thumb and the right stick scroll the report, and Up or Down on QUEUE ALL or CONTINUE scrolls it a line while it can go that way (`StepVertical`, which the shell asks through `OriginalLogbookScreen.StepVertical` before it moves the focus), the press walking on at its end. QUEUE ALL (`QueueAllRepairs`, live as the board's) and CONTINUE (`Continue`, "SALVAGE" while a pool waits, else "TO THE CHART") stand under the board, with FLY AGAIN (`FlyAgainKey`) first while `OriginalLogbookScreen.FlyAgain` offers a failed sortie's restart; it stays live on a finished career, since the collectors' fall is offered the restart too, and leaves with a `CareerFlyAgainExit`; CONTINUE, or Back, turns to the salvage sheet while a pool waits, else leaves through `OriginalLogbookScreen.LeaveDebrief` (`CareerSortieHost.LeaveDebrief`) onto the Chart. The salvage sheet heads SALVAGE with `CareerSalvageContent.PicksLine`, then each listed item's band: its name, a refused take's reason in red, a TAKE cell and a SELL cell with the sale price (`SalvageTakePrefix`, `SalvageSellPrefix`: `CV_TAKE_<n>`, `CV_SELL_<n>`), TAKE live while `CareerSalvageContent.TakeRefusal` passes; the employer's share at the foot and DONE (`SalvageDoneKey`, `CV_DONE`) under the board. A pick goes through `CareerFeature.PickSalvage`; the pick that ends the salvage, DONE and Back (after `EndSalvage`) leave onto the Chart. Its stamps land one after another after the unroll or a step (`LogbookMotion.Stamp`). The salvage sheet is the clipboard's lifted sheet (`CareerClipboard.Show`), so on it the report lies turned up over the clip, and a step between the two flips the report up or down.
A co-op guest's debrief (G69) draws its host's word rather than a `CareerDebriefPage` (`CareerSortieHost.Report`). Its chart is the one it was briefed on (`CareerSortieHost.Briefed`) with the title card, crosses, ambush ring and stamps the word's `Chart` carries (G70); a guest briefed on no matching draft, or a word with no chart, shows bare paper. Its own planes' lines lead THE FLIGHT, QUEUE ALL is greyed, no FLY AGAIN stands, and CONTINUE reads CO-OP and goes back to the guest's page. Its SALVAGE plate is live while the word carries a pool (`CareerDebriefWord.Salvage`): the sheet lists the host's items with their sale prices, no TAKE or SELL, and its one row, CO-OP, leaves without ending the host's salvage.

## src/UI/Menu/Original/CareerGuestPage.cs
A co-op guest's page while its host flies a career (phase 6 C23, decision 13), routed by `OriginalLogbookScreen` on `CareerGuest`: the table and one clipboard headed CO-OP with the guest's player number, then the host's game, the players and whether the host is in flight (`Lines`), and once a sortie has been flown LAST SORTIE: completed or failed, the guest's kills and the fee (`ResultLines`, from a debrief flow by `CoopHostFlow.ShowCareerResult`). FLIGHT LOG (`LogKey`), live once the host's saved career has arrived, opens it read-only on the Chart, whose Back comes back here (G68); the page stays the guest's landing and its one way out of the session. LEAVE and Back ask `CoopDoorText.LeaveQuestion` before closing the door; with no joined door Back goes to the top level. `SampleFlow` is the poses' and tests' flow. Tests: `CSVM.Tests/OriginalLogbookTests.cs`.

## src/UI/Menu/Original/CareerCoopPage.cs
A career host's co-op page, routed by `OriginalLogbookScreen` on `CareerCoop` and opened by the Chart's CO-OP: the table and one clipboard headed CO-OP with "N of 4 players", then the player list (`Lines`, the host and each seat its guests hold). One `<CALLSIGN> ACTS` switch per seated guest machine (`GuestKey`, `GuestMachines`) toggles its `CoopHostFlow.GuestActs`; a guest with no callsign reads GUEST. Above them, while the door is open, CUSTOM DECALS (`DecalsKey`) toggles `CoopHostFlow.AllowDecals`. Under the board HOST CO-OP (`NetworkKey`) opens the career's co-op door through the network boxes (`OriginalLogbookScreen.ToggleCoop`) and reads CLOSE NETWORK while it is open, greyed while a door the games list opened stands. CHART (`ChartKey`) and Back return to the Chart with the cursor on CO-OP. The host band lies at the table's foot while the door is open. Tests: `CSVM.Tests/OriginalLogbookTests.cs`.

## src/UI/Menu/Original/CareerChartPage.cs
The logbook's Chart tab (`CareerBridge`, `Spread` false): the strategic map on the table below the rail through `Sheets` (`MapSheets` over `Chart`, 1030x518 at (18, 65) on the 1067-wide table, 179 W to 57 W and 9 N to 55 N, with Hawaii in its true place and the open Pacific west of the coast left for the hub's notes; a degree of longitude is three quarters of one of latitude, and every port stands at least 40 px inside it): the painted sheet, the ports' names, a city per port and the gang's zeppelin above its mooring (`ComposeTable`), and the career's hub on it. A port's pin is its row (`PortRowPrefix`, the hit box `MapSheets.PinBox`); a pad walks from pin to pin, each row naming its neighbour each way (`Toward`: the nearest pin that way, the distance across counting double, none past twice the distance along, where the spatial walk takes the press off the map), and the focused pin wears a red ring. A press picks it and hangs its string tag (`TagAt`) with `CareerMapContent.PortTag`'s lines, the marks drawn as ink strokes on the card (`ComposeMarks`), and TRAVEL (`TravelKey`), live while the trip has no refusal (`CareerFeature.Travel`), which then takes the cursor. B, a click on no row or a press on any other row but TRAVEL closes the tag (`Unpick`), B leaving the cursor on the port. TRAVEL makes the trip at once and drops the pick so the moored note tells of the trip. The zeppelin then glides from its last mooring to the new one over `LogbookMotion.VoyageTime` (a `Voyage` arrival) while the rail counts the days up (`Day`), and the event the trip or the arrival rolled waits for it to land (`Settle`). An ambushed trip (`Voyage.Held`, #501) glides only to `StrikeShare` of its route and the zeppelin waits there, on any later visit or reload too, while the rail reads `HeldDay`; the skip row's CONTINUE TRAVEL, once the defence is over, glides it on from there and the moored note tells of the whole trip. Any press, Back or tab step while it glides lands it instead (`Skip`). On a co-op guest whose Chart shows, `FollowVoyage` glides the voyage between the followed career before a host's save and the one after it (`OriginalLogbookScreen`'s guest step calls it) and tells its trip in the moored note. Only a TRAVEL proven by the fuel paid on the departure day, or a CONTINUE TRAVEL of the same career, glides (`Passage.Out`, `Passage.On`, which the host's presses share); a later save keeps a running glide, and a guest on another page lands moored. The moored note in the Gulf (`CareerMapContent.StatusLines`) heads the bridge's own rows with their keys: WAIT A DAY, the skip, FLY while a board contract is taken (`CareerBridgePage.FlyKey`, CONTRACTS' FLY, greyed while `Jobs.CanFlyContract` is false; a taken defence or event sortie has its own row) and the pending event sortie; SCUTTLE is the roster's (`CareerRosterShelf`), not the Chart's. A press on one goes to the bridge's presses (`OriginalLogbookScreen.Bridge`). MAIN MENU has no plaque: Back on the Chart with no tag open asks before closing the career (`OriginalLogbookScreen.Back`). Each paper is a card thrown on the chart, laid with `BoardLayers.AddPage` at a small fixed tilt of its own (`CareerLogbookChrome.Card`), its words turning with it: the telegram, the coming events, the figures, the moored note, each stopwatch and the port's tag, whose TRAVEL plaque is drawn on the tag's card (`ComposeRow` skips it) and keeps its square hit box; the free plaques stay upright. The coming events' note is a row too (`ComingKey`, drawn only as its focus mark over the paper), and a press opens the Timeline tab; the telegram's (`OrdersKey`) opens the Contracts tab. The telegram, the coming events and the figures (`CareerChartContent`), the heat and fame stopwatches (`ComposeWatches` over `CareerLogbookChrome.ComposeStopwatch`, the call the sortie sheet's corners share) and the closed log stand where no pin or tag can be: `TagAt` takes the first of four spots round the pin that stays on the chart and covers no other pin and no `Furniture`, and every port has one. The figures note moves from the prototype's spot over the Kingdom of Hawaii to the open Pacific off Mexico, since Kapuai's tag needs the room. `ComposeUnder` draws the map with no port ringed, the paper with no tag and the closed log for the router to lay under an open spread; it lists no row, so nothing of it takes a press. The page keeps its pick and trip for the open career only (`Follow`). On a hub arrival the notes and stopwatches drop in turn and the hands tick up (`LogbookMotion`); the zeppelin bobs, and the picked port pulses at the end of the marching route. While the log flies home the closed log's row draws nothing, the router drawing the flight, and `ComposeUnder` leaves the corner empty while the log flies out. Over a network door that is not a co-op guest's, CO-OP (`CoopKey`, at `CoopPlaque` over the closed log and clear of the column) opens `CareerCoopPage` (`OriginalLogbookScreen.OpenCoop`).

## src/UI/Menu/Original/CareerContractsSpread.cs
The logbook's Contracts tab (`CareerContracts`), the contract board as a spread over `CareerContractsContent`'s words. The left page heads CONTRACT BOARD over the offers, each a list row covering its block (the head in the row's size, the sides and terms lines faded under it). Seven fill the page; a longer board scrolls as a `CareerLogbookChrome.Scroll` down to the page's foot, and a new pick scrolls into view. The picked offer is washed, and the focused other offer wears a string tag (`CareerLogbookChrome.ComposeTag`) with what the radio reveals, only while it reveals something. The tag hangs over the list beside that offer (`TagTop`: below it while it fits on the page, else above, never on it), laid as a page of its own over the other offers' words, its thread pinned to the offer row's end. The right page heads THE JOB: the taken contract, else the raid closing in (`CareerContractsContent.Job`, a base defence or an ambush met on the way, while the offers grey and none picks), else the pick (nothing while none stands), with its head (`ComposeHead`), its story and its lines (sides, terms, standing terms, support, reveals, negotiated terms, why it cannot fly), then its employer and target each named with its tier and standing over the Standing tab's gauge (`CareerStandingSpread.Gauge`), a rival gang's strength and grudge faded under it (no aces). They stand in turn down the page (`Flow`): the story's type is the smallest the renderer fits a block to, so its box is its estimated wrap (`CareerLogbookChrome.WordRows`, held to the real face by the `career-story-fit` suite) and the lines start under it. The points left and each term's minus and plus rows follow, never above a fixed top, then ACCEPT's refusal in red, and ACCEPT, FLY and ABANDON along the foot (`FootPlaque`). Every row keeps `CareerContractsPage`'s key and its enabled rule, and a press goes to that page, which keeps the pick (`Bargain`), so the `:contracts` aids pose the spread through it.

## src/UI/Menu/Original/CareerHangarSpread.cs
The logbook's Hangar tab (`CareerHangar`), the hangar deck as a spread over `CareerHangarContent`'s words. The left page heads HANGAR DECK with the planes on it against its places (`DeckHeading`), each plane a list row (`PlaneRowPrefix`, a press picks it) with its state line faded under it, closer on a full deck. The right page heads with the pick's name, the first plane until another is picked, over its zones' armour, engine, guns and hardpoints (`FitLines`) and one line with its damage and its work's hours and price (`DamageLine`). The shop queue stands at the page's foot as the prototype's design D draws it: SHOP QUEUE with the hours a day moored here (`RateLine`) over numbered job tickets in work order (`Tickets`, rows `TicketRowPrefix`, a press picks the ticket's plane), each a plain card with its plane, its job (repair, refit, or both on one work order), its hours left and its done day, all from `Workshop.WorkOrders`. Under them a line names the planes whose repair is not queued with its hours, price and refusal (`NotQueued`). A short queue sits on that line and grows upward, four tickets a window and then a `CareerLogbookChrome.Scroll` bar; the picked plane's ticket is framed and carries UP, FIRST and DROP. The foot's two rows of plaques are QUEUE REPAIR and QUEUE ALL over REFIT and STRIP ALL; REFIT only with a hangar feature (`CareerHangarPage.CanRefit`), and STRIP ALL live only with one and while `Workshop.CanStrip`. Those rows keep `CareerHangarPage`'s keys and enabled rules (DROP its own `DropRowPrefix`, live while the repair is queued), and a press goes to that page. Stripping a plane (PLAN-career-logbook decision 7) is REFIT's flow: the refit hangar's gun or engine list offers none, and a part taken off goes into the hold at once (`Workshop.FitGun`, `Workshop.FitEngine`), READY queuing the hours of taking it off. STRIP ALL does that for every gun and the engine in one press (`CareerFeature.StripPlane`, `Workshop.Strip`), its key `CareerHangarPage.StripRowPrefix`. `:hangar` lands on the spread; the logbook's `career:hangar-picked`, `career:hangar-stripped` and `career:hangar-tickets` pose a pick, a stripped plane and three tickets. REFIT (`ShowBlueprint`) opens a refit visit (`CareerRefitPage`) on the table in place of the spread (`Spread` false), the Hangar tab still lit, with the cursor on the work order's engine row; the original hangar screen is Instant Action's alone. While it lies there the page's rows, lists, presses, Back and drawing are the visit's. BOOK THE WORK and SCRAP IT, or Back on the work order, take it up with the plane picked and the cursor on its REFIT. Every way out but BOOK THE WORK (SCRAP IT, Back on the work order, another tab, LB and RB) first raises `AskLeave`'s box when the visit changed the career (`CareerRefitPage.Changed`): Book it books the work, Scrap it puts the career back, and Stay, also Back's answer, keeps the visit. A visit that changed nothing leaves at once, and `LeaveRefit` scraps it as the tab is left. `ClickOff` closes the refit's open paint list. The HOLD bookmark (`HoldKey`), a tab plate standing out of the log's right edge level with the headings, turns a leaf (`OriginalLogbookScreen.TurnLeaf`) to the hold's spread (`TurnTo`): THE HOLD's rounds and rockets down the left page and PARTS' guns and engines down the right, each kind with any stock under its bold heading, each line a name with its count at the end, each page a `CareerLogbookChrome.Scroll`. The TREASURE bookmark under it (`TreasureKey`) turns to the treasures, those to sell on the left page and the collection (refused a buyer) on the right (`CareerHangarContent.Treasures`). The showing leaf (`HangarLeaf`) has no bookmark, and those of the leaves before it stand out of the left edge. HANGAR (`HangarKey`), the HANGAR plate or Back turns back to the deck, the cursor going to the bookmark of the leaf left; leaving the tab leaves it on the deck. `career:hold` and `career:treasure` pose them stocked.

## src/UI/Menu/Original/CareerRefitBlueprint.cs
REFIT's blueprint, drawn by `CareerRefitPage` while its visit lies on the table. `ComposeTable` lays the strategic chart as the sortie frame does, and `Compose` lays the veil, the `blueprint` slot at `CareerSortiePage.Sheet` and the plane's top view from `HangarBlueprint.For` in `Drawing` (half the picture's pixels, on a page of its own marked `BoardLayers.Linear`, so it is sampled smoothly). Over them, on pages of their own, come the title boxes (REFIT SHEET with the plane and the gang; WEIGHT with `HangarEconomy.Price`'s total against the capacity, and its bar) and the pins on `slot_pin`. The pins mark the armour (A, at the bounds' middle), the engines (E, from `PlaneEngines`), each gun slot's two muzzles (1 to 4, unjoined, faded while the slot is empty) and each wing's pylons (filled where the fit hangs one, an H under them). A pin's mark has its capitals' middle on the head's. The work order slot `Compose` is given (`EngineSlot` and on) lights its pins on the slot art's second frame, and its PARTS row. A pin that would cover one placed before it steps aside on a leader. The PARTS list right of the plane gives E and each slot on one line in short words (`ShortEngineWords`, `ShortGunWords`); the nose's armour stands above the plane, and under it each wing's armour and hardpoints from its wingtip beside the tail's (`ZoneWords`). Until the top view lands, the paper carries the plane's `FitLines`. Tests: `CSVM.Tests/OriginalLogbookTests.cs`. `Compose` takes the `unroll`: the paper is cropped at its edge with the sortie sheet's roll riding there, and the drawing, marks and pins wait until it is out.

## src/UI/Menu/Original/CareerRefitPage.cs
REFIT on the logbook's Hangar spread (C37): one plane's visit to the hangar, which `CareerHangarSpread.ShowBlueprint` opens and holds while it lies on the table. It takes the career's `Snapshot` as it opens (the plane as it stood, `_before`, for the hours) and draws `CareerRefitBlueprint` on the sortie frame's sheet with a `CareerClipboard` (`RefitSheet`: work order, parts, armour, paint) in the document column. The work order (`NameKey`, then a row a slot, `SlotKey`: engine, the four guns by the airframe's own slot titles (`AirframeStats.SlotTitle`, the original GUNS tab's), the armour, each wing's hardpoints, paint) writes each slot as the visit found it (a gun in `CareerHangarContent.ShortGunWords`), the change, its hours (`Workshop.RefitParts`) and what its picks paid (the cash each successful pick took), then the plane's weight against its capacity with a bar, the work's hours and the visit's cost; BOOK THE WORK (`CareerFeature.CommitRefit` from the entry snapshot) and SCRAP IT (`CareerFeature.Restore`) close it. The name box renames the plane with every keystroke through `CareerFeature.RenamePlane` (`OriginalHangarScreen.TypeInto`'s character rule), a refused draft staying in the box with its reason. A slot's row lifts the sheet: the engine and a gun to `Workshop.EngineChoices` or `GunChoices` (`PickKeyPrefix`, each with the hold's stock and the plane's weight after it, scrolled above a strip with the focused part's `HangarDescriptions` box: its figures less the catalogue price, then its prose), the armour and either hardpoints to the presses (`StepKey`: nose, both wings together as `Workshop.FitArmour` sets them, tail, then each wing's hardpoints), the paint to the Instant Action paint tab's arrangement in the logbook's ink: a Pattern box, three Colour boxes beside three Shade boxes, the Nose, Tail and Wing decal tiles from the hangar's decal sheet (`DecalArt`), and the paint's description under them. Each box is a `PaintKey` row whose press opens its list over the sheet (`ItemKey` rows: the airframe's wearable patterns, `HangarPaintTables`' swatches in their default shade, the colour's shades, or the decals as a `CareerDecalGrid`). A pick goes through `HangarFeature`'s static paint rules and `CareerFeature.Repaint`; left and right step a box's pick with a wrap (`StepSideways`), and up and down walk the boxes in reading order. APPLY TO GANG (`CareerFeature.PaintGang`) stays at the foot. Every pick goes through the career at once and saves; a refusal (`Workshop.FitRefusal`) is written in red and changes nothing. Back closes an open paint list, drops a lifted sheet, and on the work order puts the career back as SCRAP IT does (`Scrap`). `Changed` says whether the visit changed the career, and `Book` books it. The pins are no rows: the cursor walks the work order or a lifted sheet, and the blueprint lights the focused row's slot, or the lifted sheet's. Tests: `CSVM.Tests/OriginalLogbookTests.cs`; the `career-refit` coverage journey. Its clipboard and writing drop as one after the blueprint unrolls (`LogbookMotion.DropDocument`).

## src/UI/Menu/Original/CareerCrewSpread.cs
The logbook's Crew tab (`CareerCrew`), the crew page as a spread over `CareerCrewContent`'s words. The left page heads THE CREW with the crew against the quarters' bunks (`CrewHeading`) over the members, each a list row (`MemberRowPrefix`, a press picks it) with its morale cell against the right edge (red when `Articles` marks it) and one line under it (`ListLine`, an injury in red), the cause of the last morale move faded at that line's right end (`MoraleCauseWords`). Seven fill the window; a longer crew scrolls as a `CareerLogbookChrome.Scroll` with its count and bar, and a new pick scrolls into view. Under the list stand THE ARTICLES with the wage bill, the line naming those in force and those signed (`ArticlesLine` without its first-day hint) and what those in force pay a hand (`ArticlesPay`), over CHANGE (`ChangeKey`). CHANGE opens the choice in its place: WAGES, SHARES and MIXED along the foot, the cursor on the Articles signed or in force, the focused one wearing its `ArticlesTip` tag above the Articles. A choice signs and closes onto CHANGE, and Back closes it unsigned. With nobody picked the right page heads RECRUITS: the week's candidates, each a name row (`RecruitRowPrefix`) with its fee and HIRE at the end and its lines under it, and HIRE's refusals in red at the foot. Picking a member lays the personnel file over the right page and hides the recruits: a sheet thrown at a slight tilt (`CareerLogbookChrome.Card`, plain fills, the pips and rules smoothed strokes), headed PERSONNEL FILE with FIRE, the name, the role with the morale cell, the photo in its frame beside BIOGRAPHY's rules with the hand's notes on them (`CrewMember.File` through `CrewFiles`; without a photo the frame reads PHOTO). The captain's sheet has EDIT (`EditKey`, dead on a guest's copy) in FIRE's place. A captain the player made shows their picture and, in the biography's place, the folded clipping (`ClippingKey`). A press lays the article over the log under a veil, where its CLOSE is the spread's one live row, and Back or a click on the log closes it too. A rolled captain's frame reads PHOTO over empty rules, then SKILLS on `StatRows` (six) ruled rows: a pilot's six stats each with its rating's pips out of 9, its figure and a RAISE plaque at the row's end, a ground hand's one skill, the captain none, the rest left empty. The caption lines (`CrewLines`, the injury in red) stand under the rows. A pilot's traits stand at the end of the role-and-wage line, on the file and on a recruit's block alike, each a cell of its own (`TraitRowPrefix`, indexed by the owner times eight plus the trait's bit, the owner a recruit's slot or `FileOwner`) that wears its `TraitTip` tag on the left page while focused and does nothing pressed. FIRE and the raises draw on the card, so they turn with it, and a never-live `SheetKey` row over its paper keeps a click on it from closing it. Back (after an open choice) or a click on no row (`ClickOff`, through the router's `CloseDropdown`) puts the file away; a member who leaves closes it, the pick being held by id. FIRE, the raises, HIRE and the choices keep `CareerCrewPage`'s keys and enabled rules, and a press goes to that page, which asks before a firing. Between the list and the Articles stands THE BRIG while it holds captives (an empty brig is not drawn): the captives against its cells, each a list row (`CaptiveRowPrefix`) with the faction it was taken from and its ransom at the end under a Ransom column head, the list's foot raised over them (`Scroll.Cut`). Picking a captive lays its file on the same card: CAPTIVE with RANSOM, RECRUIT and RELEASE at the title's end, the name and what it was with the faction it flew for (the tag's first lines), the ransom, PHOTO and BIOGRAPHY, the skills of the member RECRUIT would enlist (`Captive.Recruit`, pure in its seed, not enlisted), the recruit's terms (`RecruitLines`' first) and the tag's recruit and release lines, then each refused control's words in red. Those three keep the port's `CareerPortPage.TradeRowPrefix` keys at `CareerPrizesContent.CaptiveTop` and its `CaptiveLines`' refusals; a press turns the port page to its sale table and goes to it. The pick is held by the captive, so one that leaves closes the file. A press on a recruit's name lays its file on the same card, with the fee in the morale cell's place and HIRE under the list's own key, where the cursor goes; a refusal stands in red under the terms, a hire closes it, and Back returns to the name. The `:crew` aid lands on the spread with the recruits; `career:crew-picked`, `crew-trait`, `crew-hire`, `crew-recruit`, `crew-scrolled`, `crew-brig` and `articles` pose a pilot's file, that file with its Gunslinger's tag, a refused HIRE, the first recruit's file, a crew past the window with the last member's file, the brig aid's rival ace's file, and the open choice.
`Biography` picks the file's text, a player's own person's in place of the drawn notes, and the type that fits it on its rules, which close up with it. A text too long for the smallest type is cut at a word.

## src/UI/Menu/Original/PersonPhotos.cs
The pictures of the player's own people (`ModPeople`) for the personnel file, decoded on the first look and kept. `Print` crops to the photo box, a wide picture on both sides and a tall one at its foot, and tones it with the steps `data/crew_photos/crew_photos.py` prints the shipped photos in, unless the file keeps its colours, on their white paper edge. Null, for a picture that is missing or does not decode, shows the hand's shipped photo. `Packed` turns a file into the bytes an `OwnCaptain` keeps, and `OfCaptain` prints them the same way, once for each array. `ArtOf` is what shows an `OwnCaptain`: that print, else the shipped photo.

## src/UI/Menu/Original/CareerMarketSpread.cs
The logbook's Market tab (`CareerPort`), the prototype's market (PLAN-career-logbook C39): one table of the shelf's and the hold's ammunition, parts and cargo over `CareerMarketContent.Items`. Five paper tabs stand up from the left page's top edge (`FilterPrefix`: ALL, AMMO with the rockets, PARTS, CARGO, BROKER; plain fills, the showing one pale), and the pad's triggers step them (`StepFilter`), their controls standing either side of the tabs (`CareerLogbookChrome.ComposeHint`: LT and RT on a pad, nothing on the shipped keyboard, which binds no filter key). No other page steps a filter. THE MARKET heads the table: each line a list row (`ItemRowPrefix`) with four cells under bold column heads, Hold and Shelf right-aligned either side of the name (packages, a part-package to one decimal, a nought as "-") and the price at the right edge, in a `CareerLogbookChrome.Scroll` with its count and bar. The right page heads with the pick's name over its flavour text (`ProseOf`, wrapped by an estimate of the note type's glyph width, in italics, five lines showing and the rest scrolled as the `ProseKey` list), its figures as bars (`CareerMarketContent.Stats`, off the launch's `WeaponDefs`, none without them), its facts (in the hold, on the shelf, for a crate the cargo hold's count of its cap, the price, what the port pays, the planes it fits), the port's and the broker's lines, the buy refusal in red, then BUY and BUY ALL in a row and SELL and SELL ALL under them, each greyed while it cannot move one. A press on a line picks it; from a key or a pad it goes on to BUY (to SELL where nothing can be bought and something is held, and stays on the line where neither moves one) by the logbook's pad rule (`CareerLogbookPage.PickKey`), the cursor stepping across to BUY ALL and down to SELL. The pointer's press (`IOriginalScreenHost.Press`) adds two ways: a double-click on a line's Shelf cell buys one, on its Hold cell sells one (`CellBounds`), and Shift with a click on either cell, or on BUY or SELL, moves ten. Every trade goes through `CareerMarketContent.Buy` or `Sell`; the pick follows its item as the table changes. The spread builds its table in `BuildRows` and keeps it for `Lists`, `Compose` and every `ComposeRow`; a trade or a filter drops it, so a frame builds it once for each time the shell asks for rows. `career:market-buy` (the first part picked, the cash a dollar short of it) and `career:market-sell` (a package and a part of rounds, guns, an engine, rockets and crates in the hold, the rounds picked) pose it, and `career:market-goods` and `career:market-goods-bought` (CARGO, a captured crate in the hold, the port's first cheap good picked, before and after buying up to two) pose its goods.

## src/UI/Menu/Original/CareerMarketContent.cs
What the Market tab trades and says, pure over the career's state. `Items` is the table under a `MarketFilter`: rounds (the shelf's in the calibres the gang mounts and every one the hold has, slug never), rockets, guns (a damaged one apart, never on the shelf), engines and the crates (the port's cheap goods on the shelf, #465, and the hold's), one `MarketItem` a stock with what is held, what the shelf has and a package's count. `BuyPrice` is a package's, a part's, a crate's (`Market.CargoBuyPrice`) or nothing (a damaged part); `SalePrice` the next sale's, a package or the part left; `Price` the table's cell. `BuyCount` caps a buy at the shelf, the cash (`Market.Affordable`) and, for a crate, the cargo hold's room (`Market.CargoRoom`), `Buy` and `Sell` trade through `CareerFeature` (`int.MaxValue` all of it), and `BuyRefusal` is a crate's full cargo hold, else the cash's refusal. `Prose` is the item's flavour text: `CareerMarketTexts`' entry (`TextKey`), else the original's prose (ammunition `IDS_AMMODESCRIPTION` by kind, rockets `IDS_ROCKETDESCRIPTION` by `CareerFeature.RocketRow`, guns `HangarDescriptions.GunProse`), else none. `Stats` gives a round's, a gun's (its slug round's) or a rocket's figures off the shipped weapons, each a share of the most its class has; `Fits` the gang's planes a round, a rocket or an engine fits. Under `MarketFilter.Broker`, `BrokerItems` lists the brokers' lines (`Session.Career.Broker`): each tip on sale, each order of parts they seek (sold whole by SELL through `CareerFeature.FillOrder`), each deal in port and each lot searched for with its price in `MarketItem.Cost` (one to a press, BUY taking it through `CareerFeature.BuyTip`, `BuyDeal` or `Search`, a plane deal refused with the hangar deck full), then the requests on their way (the price cell their due day) and the radio's reports of deals at other ports (the price cell their km), which buy nothing; `BrokerFacts` gives such a line's facts in place of the shelf's, led by the broker's name and tier and a trusting traveller's next port. No other filter lists them.

## src/UI/Menu/Original/CareerMarketTexts.cs
The Market tab's own flavour texts from the committed `CSVM/data/market_texts.json`, by item key (`ammo:<kind>`, `rocket:wep_NN`, `gun:<calibre id>`, `engine:<size>-<id>`, `cargo:<goods>`). An entry overrides the original game's prose for its item; cargo and the engines, which the game has none for, take theirs from here, and the guns' replace the original's. Read through `res://` (`Shipped`), which the test assembly binds to the repository's file; a missing or unreadable file is `None`.

## src/UI/Menu/Original/CareerAircraftSpread.cs
The logbook's Aircraft tab (`CareerAircraft`), the port's planes as a spread over `CareerPortContent.AircraftLines`, with BUY and SELL paper tabs (`BuyKey`, `SellKey`) as the Market spread has. BUY heads AIRCRAFT ON OFFER over the shelf's airframes, new and then used (a used sheet's type line names it used), with the port's `Market.PlaneMarkup` faded at the heading line's right end ("Markup 34 %"), where a scroll count would stand; BUY's few lines never need one; SELL heads THE DECK over the found planes, marked PRIZE in the count column, then the gang's planes. Each line is a list row (`ItemRowPrefix`, a press picks it) with its count or PRIZE, name and price, faded while refused, in a `CareerLogbookChrome.Scroll`. The right page is the pick's sheet: its name, its type line, a plain box in place of a picture (no plane art exists yet), its condition report (`CareerHangarContent.FitLines`) and damage with the repair quote (`ConditionLine`), the price, the refusal in red, and the plaques: BUY, SELL, or a prize's SELL and KEEP. Only the hangar's data is shown, no flight figures. Each plaque keeps its `CareerPortPage` trade key and enabled rule; a press turns the port page to its market or sale table and goes to it. A KEEP on a full deck makes the port page ask (`CareerPortPage.Keeping`): the spread lays a sheet over the right page headed THE DECK IS FULL with a SELL plaque per gang plane, its price on it, and CANCEL, the port page's own question rows by key, so a sale for room and its refusals are the port's. CANCEL, Back, a click off the rows and a sub-tab put the question away. `career:aircraft-buy`, `career:aircraft-used`, `career:aircraft-pad` (a pad's A on the first line, the cursor on BUY), `career:aircraft-sell` (and `prizes`) and `career:aircraft-full` pose it.

## src/UI/Menu/Original/CareerZeppelinSpread.cs
The logbook's Zeppelin tab (`CareerZeppelin`), the port's zeppelin page as a spread over `CareerZeppelinContent`'s words. The left page heads THE ZEPPELIN, with the ship's name in a text box beside it (`NameKey`, drawn by `CareerLogbookChrome.ComposeNameBox` as the refit's is, each character renaming the ship through `CareerFeature.RenameZeppelin`; a pad's A opens the on-screen keyboard and a guest's is grey), over a table with the content's columns (Level, System, Days, Price): a list row per module (`ModuleRowPrefix`, indexed by `ZeppelinModule`), and while the cells are wrecked the yard's and the shop's repair rows (`CellsRowPrefix` 0 and 1). Every row is live, since a press picks (a repair row picks the gas cells); a row the content refuses reads faded. Under the table stand the content's `Lines`, the wrecked cells' line in red, then CAPTURED ZEPPELINS with each prize's SELL and RANSOM rows (`PrizeRowPrefix`, `CareerPrizesContent.ZeppelinLines`), which settle on a press; prizes past the page's foot are left off. The right page heads with the pick's name (the hangar deck until another is picked) over the cutaway: the `zeppelin_cutaway` slot with the pick's `zeppelin_highlight` frame over it, the frames standing in `ZeppelinModule` order. Once `ZeppelinBlueprint` has drawn the gang's class, its side view and compartments replace the cutaway's ship and the frames. The pick's tag (`ModuleTip`) stands under it, then each control's refusal in red as the content words it, named by its control, and the controls along the foot: UPGRADE, and for the wrecked cells REPAIR AT YARD and REPAIR IN SHOP. The controls keep `CareerPortPage`'s zeppelin keys and the content's enabled rules, and a press goes to the port page (`OriginalLogbookScreen.Port`). The tab is reachable at any port, so away from a shipyard UPGRADE and REPAIR AT YARD grey under "No shipyard at this port", as the content gives it. `career:zeppelin` and `career:zeppelin-away` pose it. The row under the table's modules (`HullKey`) names the hull's class; picked, the right page heads ZEPPELIN CLASSES over the cutaway with a row per class for sale (`ClassRowPrefix`) and a last one for the strafe wires, each of which a press buys, the focused class's side view drawn over the cutaway; `career:zeppelin-hull` poses it. The row under it (`LiveryKey`) names the faction whose livery the hull wears; picked, the right page heads HULL LIVERIES with no cutaway over a row per livery of `Zeppelin.Liveries` (`LiveryRowPrefix`), the worn one marked Worn, which a press picks free of charge; `career:zeppelin-livery` poses it. The Logo row at the hull row's end (`LogoKey`) wears the hull's logo as a tile; picked, the right page heads HULL LOGO over the livery's own (`OwnLogoKey`) and a `CareerDecalGrid` (`DecalPrefix`), a press on either going to `CareerFeature.PickZeppelinLogo`; `career:zeppelin-logo` poses it. Tests: `CSVM.Tests/CareerDecalTests.cs`.

## src/UI/Menu/Original/CareerDecalGrid.cs
The career's decal picker, which the refit's paint sheet and the Zeppelin spread share: `Hangar/DecalFolder.cs`'s list as tiles ten across, scrolled where they pass the window. `Pick` puts an item on a plane's slot for the hangar and the refit alike, and `Tile` draws one decal, stock or own. A co-op guest's grid holds the stock decals alone. Tests: `CSVM.Tests/CareerDecalTests.cs`.

## src/UI/Menu/Original/CareerStandingSpread.cs
The logbook's Standing tab (`CareerReputation`), the reputation page as a spread over `CareerReputationContent`'s words. Each faction of `Gauged` (those met, then the rival gangs not met yet) is a list row keyed `StandingRowPrefix` with its index there. A row writes its name, and its kind and standing against its right edge (`KindLine`, "Nation -70", red below 0), and a gauge under it from `Standing.Min` to `Max`: a faint bed, the fill from 0 to the standing (red below 0), a tick at each `HeatTunes.StandingTierFloors` and a darker one at 0. Plain board fills and strokes, no art slot. Nothing else: no tier word, no lines of what a tier gives and no tag. The left page heads STANDING over the factions that are not rivals, every block the same height. The right page heads RIVALS over the rival gangs, each row labelled with its name and home (`Gang`), its strength and grudge faded under the gauge, then an ace a line and its `Pacts` a faded line each; every gang's block takes the height of the longest roster with its shown records. Each page's list is a `CareerLogbookChrome.Scroll` (keys `CareerLogbookChrome.ListKey` and `RivalListKey`) that scrolls once it runs past the page's foot, with its bar and no count. Heat and fame are not on the spread: the chart's stopwatches carry them. The rows do nothing on a press. `:reputation` lands on the spread with the hated nation's row scrolled into view and focused (`OriginalLogbookScreen.RevealStanding`); `Reveal` scrolls a faction's row into view for the `career:standing-rivals` pose. `Gauge` and `RivalOf` serve the Contracts spread's job sides too.

## src/UI/Menu/Original/CareerLedgerSpread.cs
The logbook's Ledger tab (`CareerLedger`), the ledger page as a spread over `CareerLedgerContent`'s words. The left page heads THIS WEEK over the week's cash in and out (`Week`), then each category's total for the week (`WeekByKind`), its amount against the writing's right edge, red where it cost the gang. The right page heads THE LEDGER over the ledger's cash and debt, then every day's entries summed by category, newest first (`Entries`), each a line of text in the left page's detail type, not bold, with its day and category and its amount at the right. The entries are a `CareerLogbookChrome.Scroll` (key `CareerLogbookChrome.ListKey`) with a bar and no count, past the page's foot. They are not rows and take no cursor: the wheel over them, the right stick and an up or down press scroll them a line (`StepVertical`, asked before the cursor moves, so the cursor stays on the LEDGER tab), and a press at either end moves nothing. Only the ledger's own lines show: the prototype's worth block (aircraft, parts, cargo, a net), its record (sorties, contracts, kills, prizes, planes lost), its payday forecast and its wage list have no source in the ledger and stay out, as do heat and fame (the chart's stopwatches). The `:ledger` aid lands on the spread; `career:ledger-payday` adds a fee that pays three more paydays in full, then two sales on one day, which read as one line.

## src/UI/Menu/Original/CareerTimelineSpread.cs
The logbook's Timeline tab (`CareerTimeline`), the coming days as a spread over `CareerTimelineContent`'s words, laid as the prototype's design D Timeline. The left page heads this week (WEEK n, numbered as the rail numbers it) over its days from today, the right page the next week whole. Each day is a row: "Day n" in the row's bold type (today's in red), its facts beside it in the detail type, one under another, a fact too long for its line wrapped onto the next rather than scrolled (`CareerLogbookChrome.WrapRows` estimates its lines), and a faint rule under the day. Today with nothing due reads the map's "Moored at" line, faded. Facts past the next week follow the right page's days as "Later, day n:" lines. The right page's foot holds two plaques (`CareerLogbookChrome.FootPlaque`), the bridge's WAIT A DAY and skip with `CareerBridgePage`'s keys, words and enabled rules (`CareerBridgeContent.CanWait`, `SkipLabel`, live until the career ends); a press goes to the bridge's presses (`OriginalLogbookScreen.Bridge`), and the spread redraws from the new day. A page whose facts run past its foot closes its pitch to fit, the right page's above its plaques. The Chart's COMING EVENTS note opens it.

## src/UI/Menu/Original/CareerChartContent.cs
What the Chart hub writes on its paper, pure over a `CareerState`, every line the career's own state in the bridge's and the contract board's words: the standing-orders telegram (`Orders`: the taken contract's head and terms, else "No contract taken", then the camera plane; a finished career's two lines), the coming events (`Coming`: raiders closing in, an event waiting, the hunted region while the law hunts one (`Notoriety.HuntedRegion`, which the heat stopwatch does not show), the next payday, the shop's front job, a hurt captain and the shipyard's work, each on its day, the events `CareerState.NextEvent` chooses from) and the figures (`Figures`: the debt, then each plane's state).

## src/UI/Menu/Original/CareerTimelineContent.cs
What the logbook's Timeline writes, pure over a `CareerState`: `Weeks`, this week from today to its last day and the next week whole, each with its heading; and `Entries`, every dated fact the state knows as a day and a line, in day order. The facts are the events `CareerState.NextEvent` chooses from, in the hub's and the bridge's words: raiders closing in and an event waiting (today), each shop job out of shop on its `Workshop.WorkOrders` done day (a job nobody works has none and is left out), the captain fit to fly, the payday and the shipyard done (with the zeppelin page's module and level). Then each hurt pilot fit to fly the day its `CrewMember.InjuryDaysLeft` runs out, and the last day of each board offer ("Offer ends") and of the taken contract ("Contract ends", not a base defence's or an event sortie's), named by job and employer without the hidden threat. Each alliance formed or broken (`Rivals.News`) is a fact on its own day; since the page starts at today, only a payday's own news shows. A trip's arrival and a rival ace's return are not on it, by the user's call. A finished career has only "No payday comes any more".

## src/UI/Menu/Original/CareerLogbookChrome.cs
The logbook chrome every career screen draws with: the wide layout in the prototype's design D placement at 1/1.2 (the rail's height, the ten tab plates' pitch and size, the open log's leather and its two pages), the table and the rail with the gang, its day and the cash odometer (`ComposeTable`), the tab commands' controls on the day's line just outside the rail art's two brass posts, so no plate moves (`ComposeRailHints`; `ComposeHint` draws one control ending or starting at a point, a glyph larger than its line and centred on its capitals, a key's words smaller on its baseline), a tab plate in its off or on frame with its word and focus mark, stretched to its row (a sortie's four step plates are wider) and greyed while the row is off (`ComposeTab`, `TabRow`), the open log with the veil under it below the rail (`ComposeLog`, without its left half while the log opens on its spine) and the log's cover row (`LogCover`). A plaque is a picture under a line rather than a `BoardPlaque`, which draws its art at its pixel size (one narrower than its two rounded ends, a term's minus or plus, lays no middle): `ComposePlaque` stretches the `plaque` slot round any row, greys it while the row is off and scrolls a long word. `ComposeStopwatch` places a pocket stopwatch by its case's top left, its word and figure on the face, the hand a picture turned about the face's pivot once for 0 to 100 (it keeps turning past 100, fame being open), the rim's four-colour band baked into the face; the sortie sheet places the same call through `CareerChartPage.ComposeWatches`. `ComposeClosedLog` draws the closed cover with the words on its plate, and `ComposeSpine` a log standing spine out (the `spine` slot, a gang's or the blank one) with its words turned to run down its label (`SpineLabel`), from the top with a caret for the roster's name box; a `lean` turns the picture, its words and its focus mark together clockwise about the foot's right corner. `ComposeOpenLog` lays a smaller open log on the table, `ComposeLog`'s boards and pages stretched with no veil, and `OpenPages` gives its two pages; `ComposeFocus` is the bare focus mark. `Card` makes the layers of one card thrown on a chart, turned a fixed number of degrees about its middle. A spread's metrics are the chrome's, so every page sets its writing alike: the inset from the paper's edges (`PageInset`, `TextWidth`, `TextX`), the heading's and the body's tops (`HeadingTop`, `BodyTop`, `ComposeHeading`), the foot (`PageFoot`) with its plaques sharing the writing width (`FootPlaque`), the type (`HeadingSize`, `RowSize`, `DetailSize`) and the inks (`Ink`, `Faded`, `Alarm`). `ComposeListRow` draws a page's list row, washed while picked, its words in row type or, `plain`, the detail type; `Write` is one line kept to its width, `Block` lines wrapped at one pitch, and `ComposeTag` a string tag with its lines, the Chart's port tag, the board's reveals and the Standing tip alike. A tag sizes to its text: `TagHeightFor` fits the body to the title, the block's lines as the tag's width wraps them (estimated from a mean glyph width, `WrapRows`) and the margins, no less than 48, and the card is three crops of the `string_tag` slot (`TagCard`: top and foot as drawn, the plain middle stretched). Nothing is cut: the title is one line that the renderer shrinks to its box (`BoardLine.Height`), and the block shrinks if the estimate ran short. The Chart's port tag keeps the full height, since TRAVEL stands on it. A tag is pinned to what it labels with two pushpins seen at an angle: the briefing's `pin_objective` head without a number (20 square) up and aside of a thin needle (a 1.4-wide `Smooth` stroke) whose tip stands on the spot. The anchor pin's tip is the anchor the page names, its head leaning toward the tag; the corner pin's tip is just inside the tag's corner nearest it (`TagCorner`), its head leaning out, clear of the text (`PinHead`). A thread sags between the heads by a share of its span, a quadratic curve of short `Smooth` strokes. The needles and the thread are one page laid over the tag at its own turn, the heads a second, and a turned card's anchor is unturned into its frame first, so the needle's tip lands on the board point. `TagTop` hangs a tag of a given height beside a list row, below it while it fits on the page, else above. The `string_tag` art has no eyelet or curl of its own (the render script hides the prototype's). A focus mark is four strokes (`Outline`), since a board draws strokes over its pictures and a fill under them. `ListRow` is a list row at a default size its page resizes, `ListKey` a page's scrolled list's key, and `Scroll` a page's scrolled list: entries at one pitch down a page, or across a given writing's left and width (a clipboard's sheet), between two tops, as many as fit showing (`Shown`, `Y`), the rest reached by the wheel, by a walk off either end and by dragging the thumb, all through the shell's `OriginalList` (`List`). `Reveal` brings one into view, `Cut` moves the foot for a block under the list that grows, `ComposeCount` writes "1 to 5 of 7" at the heading's right end, and `ComposeBar` draws the bar of a list that scrolls in the paper's margin right of the writing, plain fills like the gauges: a faint track the window's height and the thumb, its height and place the part that shows (`ListWindow.ThumbHeightFor`, `ThumbYFor`). The thumb's grip is wider than its drawing, and a list that fits has no bar. Every picture is a `data/logbook/` slot (`slots.json`) drawn at its authored size, half its pixels, or stretched to a drawn size (`Picture`); a strip's file is at its authored size, so its pictures pass a scale of 1. `Part` cuts from laid layers what stands in a rectangle, a shape by its top left and a laid page by its pivot or first shape: one page of a spread's writing, or one sheet's. It holds the `LogbookMotion` every page reads (`Motion`). `ComposeCover` draws the closed log's cover stretched round any rectangle, as it flies (`ComposeCoverWords` its plate's words alone), and `ComposeVeil` the veil at any opacity; `ComposeStopwatch` takes the hand's `sweep`.

## src/UI/Menu/Original/CareerWords.cs
The words every career page's content shares, engine-free: `Money`, `Words` (an enum as words), `GunName`, `EngineName` and `RoundsName` (a stock in the port's words), `Short` (a buy's refusal), `Cells` (a table row's tab-separated count, name and price) and the refusals a greyed row names.
