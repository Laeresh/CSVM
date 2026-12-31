# Painting your own planes

The plane painter is an editor inside CSVM for your own paint jobs. You paint directly on the plane, save
the result under a name, and pick it in the hangar like one of the original's patterns. Other players can
see it in multiplayer, and you can give it away as a file.

The idea and the prototype are by **p3r3gr1ne**.

The painter needs a mouse and a keyboard. It does not open in VR.

## Opening the painter

| From | Way |
|---|---|
| Hangar | **Build Custom Plane** in Instant Action or Multiplayer, or the campaign's Plane Construction. Open the **Paint** tab and press **Edit** beside the pattern. |
| Career | **HANGAR**, pick a plane, **REFIT**, open its paint and press **EDIT** |
| Command line | `CSVM.exe -- --paint-editor` on Windows, `./CSVM.x86_64 -- --paint-editor` on Linux and the Steam Deck. The `--` on its own is required. |

The hangar opens the painter with the plane you are building. If that plane already wears a paint job, the
job opens. From the command line you start at the list of your jobs, **Paint Jobs**.

## Your first paint job

1. Open the painter from the hangar. In the dialog, type a **Name**. **Pattern** is what you start
   from: an original pattern, or **Blank** for an unpainted plane. Leave **Size** at 4x and press **Create**.
2. Turn the plane with the middle or right mouse button or the arrow keys, and zoom with the wheel.
   Click **Top** on the compass in the corner to look straight down.
3. Under **Colors** are the plane's three colours. Click one to change it. The plane takes the new
   colour when you close the colour picker. **Nose**, **Tail** and **Wing** further down are its
   decals. Click one to pick another, or **None**.
4. Press **1**, **2** or **3** below a colour, pick **Brush** and paint with the left mouse button.
   This says where that colour goes. These places are **color zones**: whoever wears the job can
   still change the three colours in the hangar, and your design follows.
5. Press **Free Paint** and pick a colour beside it for paint that always keeps its own colour.
6. For a stripe, pick **Line** and drag across the plane. The line stays picked, so you can drag it and
   its ends, and change its width with **Size**. Enter or a click beside it lets it go.
7. For a name, click **Left** on the compass, press **Text** and type. Drag the frame to move it, its
   corners to resize it, and the round handle to turn it.
8. For a picture, press **Image** and pick a PNG or JPG. You can also drop the file on the window, or
   copy a picture and press Ctrl+V.
9. Press **Save**, then **Close**. Back in the hangar the job is picked in the pattern list. Press
   **READY TO EXPORT**, then **Export**, and the plane stands in the plane lists.

**Undo** takes back a step, and Close asks about unsaved work.

## Tools

| Tool | Key | What it does |
|---|---|---|
| Brush | B | Paints in the picked colour |
| Eraser | E | Takes your paint off. On Free Paint it also takes off artwork of the original pattern. |
| Fill | G | Fills an area of one colour. A higher **Tolerance** takes in more similar colours. |
| Line, Rectangle, Ellipse | L, R, O | Draw a shape that stays movable. **Filled** off draws only the edge. |
| Polygon | P | Marks an area, see below |
| Picker | I | Picks the zone or the colour under the mouse |
| Rivets | N | One rivet per click, or a row by dragging. **Spacing** is the gap between two. |
| Panel Line | J | Draws a seam between two sheets |
| Wear | W | Rubs the paint down to bare metal |
| Smooth | S | Evens out light and dark, over rivets and lines too |
| Hide Part | H | Hides the part of the plane you click, see below |
| Only This Part | K | Hides everything but the part you click |

| Key | What it does |
|---|---|
| Ctrl+Z, Ctrl+Y | Undo, redo |
| Ctrl+S | Save |
| `[` and `]` (the two keys right of P) | Smaller, larger brush |
| + and -, Ctrl+0 | Zoom, show the whole plane |
| Number pad 1, 3, 7 | Straight view from the front, the right, the top. With Ctrl: back, left, bottom. |
| Shift while dragging a corner | Keep the proportions of the picked text, picture, rectangle or ellipse |
| Delete | Remove the picked item |
| Enter, Escape | Let the picked item go. Without one, Enter closes and then fills a polygon, and Escape removes it. |

**Light** and **Dark** are two more colours. They brighten and darken the plane's surface and keep
the colour below.

Undo reaches back to when you opened the plane. It does not take back a change to one of the three
colours, a decal or an added plane.

### Straight views

Text and circles come out undistorted when you place them in a straight view. The compass names the
six sides: Left, Right, Front, Back, Top and Bottom.

### Shapes, texts and pictures

They stay separate items in the list on the left, with the topmost first. Click one there to
change it again, move it with **▲** and **▼** above or below the others, **Duplicate** it or **Delete** it.
**Flatten** turns it into normal paint, after which it can no longer be moved.

**⇄** mirrors it left to right and **⇅** top to bottom. Dragging a corner past the opposite side mirrors it too.

A text or picture covers one part of the plane, such as the fuselage or one wing. **All Parts** lets it
run across everything in view.

### Hiding parts

With **Hide Part** you click a wing, a fin or the fuselage away, and **Only This Part** leaves just the one you click.
Hidden parts take no paint, and you can see and paint what lies behind them. **Show All** brings them back.

With **Linked Places** on, paint still goes to hidden places that share the texture. The flat texture, the saved job
and the plane in the game always have every part.

### Polygon

Click points around an area, then press Enter or click the first point. While the area is closed, every
tool paints only inside it. Press Enter again to fill all of it with the picked colour. A new text, picture or shape is cut to it. Drag a
point to change the area, press Backspace to take the last point back, and Escape to remove the area.

### Rivets, seams and wear

Sizes of these four brushes are centimetres on the plane. Rivets and seams run straight from press to
release. Turn **Straight** off to draw them by hand.

Free paint always lies above the color zones, rivets and seams, so it hides them. Worn metal is free
paint too. The eraser picked right after one of these brushes removes that brush's marks.

### Areas and Linked Places

The original planes use one piece of texture in several places, for example on both wings. In the painter
each place takes its own paint, so a number on the left wing stays on the left wing.

- **Linked Places** on: your paint goes to all the places that share the texture at once. An outline shows them.
- **Area** names the place you painted last. Pick another there, or **All Places**.
- **Reset to Shared** removes the paint of that one place. It then shows what all places share.

### Texture View

**Texture View** shows the flat texture beside the plane. You can paint on both. The list on the left
changes the texture, **View** shows one layer alone, and **Fit** shows the whole texture again.

## More planes in one job

**Add Plane** in the top row adds a plane to the job, painted from one of its patterns. The list beside it
changes between the job's planes. A job appears in the hangar only on the planes it covers.

**All Planes** in the top row shows every plane of the job from above, with the three colours and the decals beside them. A colour changes
on all of them while you pick it. Click a plane to go on painting it, or press **All Planes** or Escape to go back.

**All Planes**, last in the **Plane** list of a new job and of **Add Plane**, takes every plane that has the
pattern. Pick **Fortune Hunters** or **Blank** to cover them all.

## Using Krita, GIMP or Photoshop

1. Click the place you want on the plane, so that **Area** names it, and press **Edit Outside**. A folder
   with three PNG files opens.
2. Open one of them in your program: `(zones)` holds the three colours as red, green and blue,
   `(free paint)` your own colours, and `(surface)` light and dark.
3. Paint and save over the same PNG, at the same size. The plane shows it within a second.

Keep the job open in CSVM meanwhile. Closing it deletes the three files. A project file you save beside
them, such as a `.kra`, stays. Texts and pictures you placed in CSVM are not in the files. They stay on top.

⚠ The files show the original game's artwork so that you can see what you paint on. Do not share them, and
do not clone or copy pieces of that artwork to another place: they would then be part of your paint job.

## Sharing a paint job

Your jobs are in `Mods/Paint`, beside your game files, one folder each. Give away that folder, or a zip
of it. It holds your paint and your pictures and none of the original's art, unless you copied some in. Share only
pictures you have the rights to.

To use somebody else's job, put the folder or the zip into your own `Mods/Paint` and restart CSVM.

**Export** is for something else: it writes finished textures for other programs, or a model pack that
replaces one of the original patterns. ⚠ Those files hold original game art, so do not share them. CSVM
refuses to write them into a folder under version control (git). To fly a model pack, copy its folder into
`Mods/HDModels` and restart.

## Multiplayer

The host allows paint jobs in the lobby: **Plane Settings** on the Mission Options page, then
**Allow Custom Paint**. It is off at first. **Allow Custom Planes** has to be on as well, since a paint job is
worn by a plane from the hangar.

- The others then get your paint while the game loads. They need no files from you.
- While it is off, or if your paint does not arrive in time, the others see the Fortune Hunters pattern in
  your three colours. You always see your own job.
- **Hide Others' Decals** in the game options hides other players' paint jobs too. They then wear Fortune Hunters in their own
  three colours.
- In co-op, a paint job shows only on machines that have it in `Mods/Paint`.

## Repainting a career faction

1. Make a job on **All Planes**, press **All Planes** in the top row and set the three colours and the decals. You need not paint anything.
2. **Zeppelin** in the top row shows a zeppelin in those colours, with the tail decal as its logo, or the nose decal where the tail has
   none. Pick the **Faction**, since each kind of faction has its own hull design, and the **Class**. Drag to turn it. Other
   designs of the same kind can fly in a sortie.
3. **Save**, then open the **Paint Jobs** list, pick the job and press **Assign**.
4. Pick the **Faction** and press **Assign**.

From the next sortie on, that faction's planes wear the job and its zeppelins the colours and the logo, in your game only. Planes the job does not cover and
the original's own zeppelins keep their normal paint. A faction wears one job at a time. **Clear** in the same dialog, or removing the job,
brings its normal paint back.

Putting a faction's paint into the game itself is for developers:
[Shipping a paint job for a faction](livery-editor.md#shipping-a-paint-job-for-a-faction).

## HD models and plane mods

With an HD model or a plane mod installed, the painter shows that model and you paint on it. If its textures are
laid out differently from the original's, the job fits only that model. Make a **Duplicate** of the job for
the original plane. Without the model, the parts that do not fit wear the pattern the plane has otherwise,
and your paint comes back with the model.

## If something goes wrong

| What you see | What to do |
|---|---|
| **Create** is grey | Type a name. |
| There is no **Edit** button in the hangar | It is hidden in VR. In a co-op career only the host can paint. |
| The brush does nothing | You may be painting outside a closed polygon: press Escape. Or free paint or artwork of the original pattern lies above: erase it with **Free Paint** picked, or paint over it with Free Paint. |
| A tool changes an old line or text | That item is still picked. Press Enter, then go on. |
| "Not painted: this plane has no room for more paint" | Use **Reset to Shared** where you can do without the separate paint. |
| "Not placed: a plane holds 50 items" | **Flatten** or **Delete** some. |
| A text is cut off | It covers only one part of the plane. Turn **All Parts** on. |
| "Not loaded: ..." after saving in another program | Save as PNG at the size it had. If the message says the colors differ all over, turn off the color profile when you export. |
| CSVM crashed or lost power | Start the painter again. It asks **Restore unsaved work**. Restore brings it back. |
| A job you were given is not in the list | `job.json` must lie directly in the job's folder, or in the zip's one top folder. Restart CSVM after adding it. A job it could not read is grey at the end of **Paint Jobs**, with the reason. |
| A texture takes no paint, and the line at the bottom says **Painted for another model** | The job was painted on an HD model whose textures are laid out differently. Open it with that model pack on. |
| Your plane wears Fortune Hunters | The job is no longer in `Mods/Paint`, or its folder has another name. Put it back and restart. |
| Others do not see your job | See [Multiplayer](#multiplayer). A plane with very much paint is not sent either. |
