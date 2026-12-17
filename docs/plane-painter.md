# Plane painter: design summary

The plane painter is an editor inside CSVM for making new paint jobs. A player paints a plane on its
flat textures or directly on the 3D model, saves the result under its own name, and wears it like one
of the original's patterns. The same tool makes the paint jobs of the career's factions.

The idea and the prototype are by **p3r3gr1ne**. The prototype is a browser page that edits
the flat textures of one Devastator model. It has no 3D view and carries that plane's game textures
inside the page, so it can neither cover other planes nor be shared. The editor takes over its three
layers and its surface tools.

How it gets built is in [`PLAN-plane-painter.md`](PLAN-plane-painter.md). The paint data it edits is
described in [`formats/paint.md`](formats/paint.md) and [`formats/rof.md`](formats/rof.md).

## What a paint job is

- A name, three default colours, suggested decals, and painted skins for any number of planes.
- It stands beside Fortune, Hughes and the other original patterns in the hangar, on the planes it has
  skins for. The original patterns stay as they are.
- The player still picks the three colours and the nose, tail and wing decals in the hangar.
- It holds only the painter's own work. The game takes the original panel lines, rivets and untouched
  areas from the player's own `crimson.rof`, so a paint job can be shared and shipped without passing on
  original art.
- It is drawn at 1x, 2x or 4x the original texture size, 4x unless changed.
- It lives in `Mods/Paint` as a folder or one zip.

## Layers

| Layer | What it holds |
|---|---|
| Colour zones | Where each of the hangar's three colours goes, and how strongly |
| Free paint | The painter's own colours with opacity, drawn over the zones, and worn metal |
| Surface | Light and dark detail: rivets, panel lines |

Images, text, lines and shapes stay separate objects that can be moved, resized, reordered or deleted
until they are flattened into their layer. They lie above the brushed paint of that layer.

## The editor

A plain tool window for mouse and keyboard: tools on the left, the live 3D plane in the middle, layers and
colours on the right. A button on the hangar's paint screen opens it on the plane being built, and
`--paint-editor` opens it directly.

Texture View puts the flat texture with its UV outline beside the plane, with the texture list and the flat
view's buttons. It is off until the player turns it on, and every tool works on the plane without it. The editor
remembers the choice for the next visit, in the player's options and not in the paint job.

**Views.** A small compass in the corner of the 3D view names the plane's six sides and turns with the camera. A click on a
label looks straight at that side, with the whole plane in view.

| | Rule |
|---|---|
| Perspective | Next to none on a side, so a circle stays round and text keeps its proportions. Turning the plane away brings the usual perspective back at the same size. |
| Up | From above and from below the nose is up, so text across the wings is upright, its top at the leading edge. Text along the fuselage is placed from the left or the right, or turned a quarter. |
| Keys | Number pad 1 front, 3 right, 7 top. With Ctrl the opposite side: back, left, bottom. |
| While the mouse holds the plane | A stroke or a drag of an item goes on in the view it began in. |

| Tool | Where it works |
|---|---|
| Brush, eraser, fill, colour picker | Flat texture and 3D plane |
| Image and text placement | Flat texture and 3D plane |
| Line, rectangle, ellipse | Flat texture and 3D plane |
| Polygon | 3D plane |
| Hide Part, Only This Part, Show All | 3D plane |
| Rivet, panel-line and smoothing brushes | Surface layer |
| Wear brush | Free paint |
| Undo and redo | Paint and items of the open plane. The three default colours and an added plane have no undo. |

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

**Other paint programs.** Edit Outside in the right column writes the shown texture's three layers as PNG files and opens their
folder. Each time Krita, GIMP, Photoshop or another program saves one of them, the plane shows it within a second. The job has to
stay open.

| Question | Rule |
|---|---|
| What comes in | Only what changed since the last save of that file. One save is one undo step. |
| Paint on both sides | Both stay. Where they meet, the last save wins, and undo brings the other back. |
| Paint made in the editor after the press | It is not in the files already handed out. The button hands out a fresh copy in a folder of its own, and the older one goes on working. |
| Undo in the editor | The other program does not know of it. What was undone stays undone unless that place is painted again. |
| Another surface or plane | Each copy belongs to the surface it was made of. A save for a plane that is not open waits until it is. |
| Zones | Red, green and blue are the amounts of the colours 1, 2 and 3. Where they sum to more than is possible they share. Black is bare metal. |
| Rubbed out | In the free paint file, no paint. In the zones and surface files, the original shows again. |
| Placed images and texts | They are not in the files and stay above what comes back. |
| Another size, or no PNG | Refused with a line at the foot, and the layer stays. |
| Every texel a little off | Up to 4 of 255 is no change. If more than half of the picture is off by a little more, the file is refused, since that is a colour profile at work. |
| Saving and closing | Both take in what was saved outside first. Closing asks before a refused file is lost. |

The folder is `PaintOutside/<texture>` in user data, beside the recovery copies. The files hold original art, so a place in a git
working tree is refused. Closing the job deletes them and the program's backups of them. A file saved there under another name,
such as a `.kra`, stays. What a crash leaves is deleted when the editor opens, once nobody has saved there for a day.

Over the shading, the job stores the painter's own coat and not the picture that came back: a soft dark brush is stored as black at
its strength. ⚠ Detail of the original that the player clones, smudges or copies to another place is the player's picture then,
and it does go into the job. The check on shipped jobs looks for such pictures.

**Finished files.** The Export button in the open job's header writes one plane or all of them, as a model pack of `.BM`
files for a pattern the player picks, as finished PNGs, or as a PNG per layer. Those contain original art, and the dialog
says so. It also names the surfaces a pack leaves out. Nothing is overwritten, and nothing goes into a git working tree.

## Planes

The painter opens the eleven stock planes as they are drawn on this machine, so under a model pack it shows and paints the
pack's model. Plane mods stand in the same list under their own names. Every tool works on all of them, in both views.

| | Rule |
|---|---|
| What can be painted | Each texture of the model: the original's by name, and the pack's or mod's own. Its glass, cut-outs and decals take no paint, and neither does a surface without a texture. |
| What lies under the paint | The pack's or mod's own paint for the pattern, else the original's where the texture is laid out as the original's, else the model's own picture. |
| What the job keeps | For each texture that is laid out differently, which layout it was painted for ([the format](formats/paint-jobs.md#the-layout-of-a-skin)). No pixel of the pack. |
| A texture whose layout does not fit | Wears what the plane would wear without the job: the build's own pattern in the hangar, a faction's shipped paint, the sender's pattern in a lobby game, Fortune elsewhere. The plane's other textures keep the job. |
| In the editor | Such a texture shows Fortune in the job's colours and takes no paint. Saving keeps its paint, and it shows again with the model it was made for. |
| Both layouts in one job | No. A job holds one paint for each texture of a plane. For the original and a pack, the player makes a copy of the job. |
| A pack taken away, added or replaced by another version | Each texture is compared with the model at hand, whatever the pack is called. A texture may shift by about 1 % of its width. |
| Parts | As on the stock plane under a pack. A mod of more than 4000 triangles is one part, so an image or a text covers all it can see. |

## Factions

A paint job can be assigned to a career faction. The job list's Assign button asks for the faction. The assignment is saved in
the player's own job and repaints the faction in that player's game. In a source checkout the dialog also has Save In, with My
Mods first and Game Data second. Game Data puts the job into the game's shipped data.

**In the player's own job:**

| | Rule |
|---|---|
| What it writes | The faction's id into the job's [`factions`](formats/paint-jobs.md#a-faction). The game's files, the career save and what a co-op host sends stay as they are. |
| What the faction wears | The job's colours and decals as they are at the time, so a later change of the job's colours reaches the faction too. |
| Planes the job lacks | They keep the faction's shipped paint, or its militia's. Fortune is the player's own gang's pattern, so it would look out of place on them. |
| One job a faction | Assign takes the faction from every other job in the folder, and the dialog names the job it replaces. A job can repaint several factions. |
| The list | Each job shows the factions that wear it in square brackets, before its planes. |
| Ending it | Clear in the dialog, or removing the job. A copy of a job starts without factions. |
| In the running game | The next sortie flies it. |

**In the game's data:**

| | Rule |
|---|---|
| What it writes | A copy of the job into `CSVM/data/paint_jobs`, and the faction's `paint` in `CSVM/data/career_factions.json`: the job's id, its colours and its decals. A job without decals leaves the faction's. Nothing else in that file changes. |
| Painting on | The player's own job stays the one to edit. Assigning it again replaces the shipped copy, and the dialog opens on the faction that wears it. |
| Planes the job lacks | Fortune in the faction's colours. |
| In the running game | The next sortie flies it. |
| Refused | A job that shows an original skin, and an id that is the name of an original pattern. |
| Ending it | Remove paint on the page below. The dialog's Clear is for the player's own job alone. |

`scripts/livery-editor.html` stays as the quick way to set pattern, colours and decals across all
factions, and lists the new paint jobs as patterns. Assign also draws the pictures that page shows of the job.

**Where a player's repaint shows:**

| Place | Shows |
|---|---|
| The sortie's enemies and third parties of that faction | Yes. A scenario's flight that names a militia keeps that militia's paint. |
| The faction's aces | Yes, unless its Aces boxes keep their own paint or decals. A co-op guest's ace wears its militia's paint. |
| The faction's cargo airship | Its three colours and its logo |
| Logbook, reputation, contracts, sortie page, crew and prizes | No. They show a faction's name alone, and a captured plane its shipped skins. |
| The livery lab and the paint editor | The job itself |
| `scripts/livery-editor.html` | No. It shows the game's data. |

## Multiplayer

- A plane's custom paint is sent once, compressed, and kept by its content hash. A player who already
  has it downloads nothing.
- The host allows custom paint with the lobby's Allow Custom Paint, off at first, and Hide Others' Decals hides it too.
- A pilot always sees their own paint job on their own plane. While the host does not allow custom paint, the others see
  Fortune and nothing about the job is sent.
- A player who cannot show a paint job sees Fortune in the same three colours. The load screen waits up to 30
  seconds for jobs still on their way. After that the round starts, and a plane whose job is missing keeps Fortune
  for the round. Nothing is repainted in flight.
- A plane's part of a job crosses up to 8 MB packed. Others see a heavier one as Fortune.
- The job itself, its name and the pictures it was made from stay with the player: only the finished layers of the flown
  plane are sent.
- In co-op a paint job shows only on the machine that has it.
- A player's faction repaints show only on that player's machine.
