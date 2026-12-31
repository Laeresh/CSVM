# Paint jobs

How CSVM stores a new paint job: one named design for any number of planes, made in the plane painter
and passed between players as a folder or one zip. This is a CSVM format, not a decode of the
original. It builds on the original's skins, which [rof.md](rof.md#bitmap-textures) and
[paint.md](paint.md) describe. Every file is untrusted, so the reader checks it before it decodes a
pixel and refuses it with a reason.

## Contents

- [Conceptual model](#conceptual-model)
- [Reference](#reference): [where a job sits](#where-a-job-sits), [`job.json`](#jobjson),
  [a faction](#a-faction), [a plane](#a-plane), [a skin](#a-skin), [the layout of a skin](#the-layout-of-a-skin),
  [a picture](#a-picture), [the layers](#the-layers), [placed items](#placed-items)
- [Rebuilding a skin](#rebuilding-a-skin)
- [Planes drawn by a pack or a mod](#planes-drawn-by-a-pack-or-a-mod)
- [Exported files](#exported-files)
- [Layers edited in another program](#layers-edited-in-another-program)
- [Shipped jobs](#shipped-jobs)
- [Reader rules and edge cases](#reader-rules-and-edge-cases)
- [Evidence & limits](#evidence--limits)

## Conceptual model

A finished skin has three parts the painter can change: how much of each of the three paint colours a
texel takes, the artwork over that, and the shading map that carries panel lines and rivets. The
original ships them as one `.BM` per pattern and skin.

A job holds only what the painter put down, never an original texel. Each layer picture stores a value
and an amount per texel. An amount of 0 is a texel never touched, 255 replaces what is below, and
anything between blends. A soft brush stroke therefore stores the brush's own colour and strength and
not the mixture with the original beneath it. The game takes the rest from the player's own
`crimson.rof`.

A layer belongs to a skin, and every place that uses the skin shows it. A surface of the plane can have
a copy of the skin to itself. Its layers lie over the skin's, so they hold only what differs.

## Reference

### Where a job sits

| | |
|---|---|
| Folder | `Mods/Paint` under the data root, or `Paint` under the folder `--mods=<folder>` names. Each subfolder and each `.zip` directly in it is one job. |
| Id | The folder or zip name without `.zip`, matched without case. The file holds no id of its own, so there is one answer to what a job is called on disk. Of two jobs with one id the first in name order loads, a folder before a zip. |
| `job.json` | At the top of the folder or zip. In a zip it may sit under the one top folder instead. |
| `images/<sha-256>.png` | Every picture of the job, named by the SHA-256 of its file in lower-case hex. |

Two uses of one picture share one file. Other files are ignored and left alone.

### `job.json`

UTF-8 JSON, at most 1 MiB. Keys are spelt with case as below.

```json
{
  "format": 1,
  "_note": "keys starting with _ are prose",
  "name": "Black Tulip",
  "colors": [[200, 20, 20], [20, 20, 20], [240, 240, 240]],
  "decals": [21, 7, 7],
  "scale": 4,
  "factions": { "british": {}, "Pacifica": { "colors": [[20, 60, 120], [20, 20, 20], [240, 240, 240]] } },
  "planes": {
    "player_pfighter": {
      "base": "FORTUNE",
      "skins": {
        "dev_wing": {
          "size": [256, 128],
          "layers": {
            "paint": { "at": [12, 40], "size": [300, 64], "file": "<sha-256>" }
          },
          "surfaces": {
            "wing-l_top": {
              "zones": { "at": [0, 0], "size": [512, 200], "file": "<sha-256>" }
            }
          }
        }
      },
      "items": [
        {
          "kind": "text",
          "layer": "paint",
          "data": { "text": "Tulip" },
          "drawn": [
            { "skin": "dev_wing", "surface": "wing-l_top", "at": [80, 30], "size": [120, 24], "file": "<sha-256>" }
          ]
        }
      ]
    }
  }
}
```

| Key | Rule |
|---|---|
| `format` | Required, the whole number 1. |
| `name` | Required. The name a player sees, 1 to 64 characters, not blank, no control character. |
| `colors` | Required. The default colours of paint slots 1 to 3, each `[red, green, blue]` from 0 to 255. |
| `decals` | The suggested nose, tail and wing decal, each 0 to 49 or -1 for none ([paint.md](paint.md#the-decal-set)). Absent, no suggestion. |
| `scale` | Required: 1, 2 or 4. The painted texels along each side of one texel of the game texture, for each skin without a `scale` of its own. |
| `factions` | The career factions the job repaints on this machine, at most 64, each [a faction](#a-faction) by its `id` in `CSVM/data/career_factions.json`. Absent, none. A CSVM from before this key refuses the job by the key's name. |
| `planes` | Required. One entry per plane, by its model node (`player_pfighter`), or a plane mod's id. |

### A faction

| Key | Rule |
|---|---|
| `colors` | The three colours the faction wears, as the job's `colors`. Absent, the job's. |
| `decals` | Its nose, tail and wing decal, as the job's `decals`. Absent, the job's, and where the job has none either, the faction's shipped ones. |

The editor writes an empty object, so the faction follows the job. An id is 1 to 64 characters, not blank, no control character,
and is matched with case. An id the faction table lacks is kept and does nothing: the job may come from a CSVM with other
factions, and saving it must not lose them.

The editor's Assign, for the player's own job:

| | Rule |
|---|---|
| What it writes | The faction's id into the job's `factions`. The game's files, the career save and what a co-op host sends stay as they are. |
| What the faction wears | The job's colours and decals as they are at the time, so a later change of the job's colours reaches the faction too. |
| Planes the job lacks | They keep the faction's shipped paint, or its militia's. Fortune is the player's own gang's pattern, so it would look out of place on them. |
| One job a faction | Assign takes the faction from every other job in the folder, and the dialog names the job it replaces. A job can repaint several factions. |
| The list | Each job shows the factions that wear it in square brackets, before its planes. |
| Ending it | Clear in the dialog, or removing the job. A copy of a job starts without factions. |
| In the running game | The next sortie flies it. |

Where a player's repaint shows:

| Place | Shows |
|---|---|
| The sortie's enemies and third parties of that faction | Yes. A scenario's flight that names a militia keeps that militia's paint. |
| The faction's aces | Yes, unless its Aces boxes keep their own paint or decals. A co-op guest's ace wears its militia's paint. |
| The faction's zeppelins of CSVM's own classes, also one that only passes by | The three colours and the logo. A zeppelin of the original keeps its own paint. |
| Logbook, reputation, contracts, sortie page, crew and prizes | No. They show a faction's name alone, and a captured plane its shipped skins. |
| The livery lab and the paint editor | The job itself |
| `scripts/livery-editor.html` | No. It shows the game's data. |

### A plane

| Key | Rule |
|---|---|
| `base` | Required. The pattern untouched texels come from, a folder name under `ASSETS/GRAPHICS`. |
| `blank` | `true` takes only the shading of `base`, without its zones and artwork. Absent, `false`. |
| `skins` | The edited skins, by the `.BM`'s name without extension. The Devastator's fuselage sides are `dev_fusalage1` here and `dev_fusalage` on the model ([paint.md](paint.md#which-bm-a-model-texture-is-painted-from)). |
| `items` | The [placed items](#placed-items), bottom first. |

A plane with no skins is covered by the job and wears `base` unchanged.

### A skin

| Key | Rule |
|---|---|
| `size` | Required. Width and height of the **game texture** the skin replaces, not of the `.BM`. |
| `layers` | The layers every place shows, by [name](#the-layers). |
| `surfaces` | The surfaces with their own copy, each with its own layers. An entry with no layers is a copy that still looks like the skin. |
| `scale` | The skin's own scale: 1, 2, 4 or 8. Absent, the job's. 8 is for small text, which blurs at 4. A CSVM from before this key refuses the job by the key's name. |
| `layout` | The [layout](#the-layout-of-a-skin) the skin was painted for. Absent, the original's. A CSVM from before this key refuses the job by the key's name: its own job is left out with that reason, a received one shows as the sender's pattern. |

The painted grid is `size` times the skin's `scale`, else the job's. The size is the texture's because three `FORTUNE` skins ship a
smaller `.BM` than the other patterns do for the same skin ([rof.md](rof.md#known-limits)). Taken from the
`.BM`, one skin would have a different grid under each base pattern, and the Fury's fuselage would be
twice as fine across as down. It is also the size the skin keeps the game texture's transparency at.

A surface's name is 1 to 64 lower-case ASCII letters, digits, `_` and `-`. The format reads one thing into it: a
surface whose name ends in `_` and a number, and that has no entry, takes the entry of the name before the `_`
([paint.md](paint.md#surfaces)). The editor gives each such surface an entry of its own.

### The layout of a skin

A model pack or a plane mod may lay a texture out in its own way. Paint for one layout is nonsense on another, so a skin
painted on such a model carries 64 points that say where on the plane its texels show.

`layout` is a list of 320 whole numbers, five for each point:

| Number | Meaning | Range |
|---|---|---|
| 1, 2 | Column and row of the place in the texture, in 1/4096 of its width and height, rows top down | 0 to 4095 |
| 3, 4, 5 | x, y and z of that place in the plane's own frame at rest, in centimetres, 10 cm out from the surface | -10000 to 10000 |

The 10 cm tell the two faces of a thin wing apart. Any other count, a fraction or a number out of range refuses the job.

**A layout fits a model** when at least 85 % of its points show within 20 cm of their place. A texel that shows in several
places counts by the nearest. The numbers behind the two bounds, over the stock Devastator, two HD Devastators and a plane mod:

| Compared | Points within 20 cm |
|---|---|
| The same layout on another mesh, such as a pack that only rounds the body | 92 to 100 % |
| Another layout of a skin with the same name | 14 % at most |

A wing or a body whose texture is moved by 1 % of its width still fits. One moved by 10 % or mirrored does not. Small skins such as
a spinner tolerate more.

A hash of the texture coordinates is not stored. It differs for nearly every skin a pack has touched, also where the
layout is kept, and the comparison takes no noticeable time.

### A picture

| Key | Rule |
|---|---|
| `at` | The column and row of the picture's top left texel on the painted grid. Absent, `[0, 0]`. |
| `size` | Required. The picture's width and height. It has to fit inside the grid and equal the PNG's own. |
| `file` | Required. The PNG's SHA-256, which is its name in `images/`. |

A PNG has 8 bits per channel, RGB or RGBA with straight alpha, and is not interlaced. Rows run top down,
where a `.BM`'s run bottom up. A layer picture covers only the touched part of the skin. The writer sets
the colour of every texel with alpha 0 to black.

### The layers

| Name | Red, green, blue | Alpha |
|---|---|---|
| `zones` | The amounts of paint colours 1, 2 and 3, which should sum to 255 or less | How far they replace the amounts below |
| `erase` | Not read | How much of the artwork below goes away |
| `paint` | The painter's own colour | Its opacity over the artwork and zones below |
| `shading` | The value of the shading map | How far it replaces the one below |

`erase` is a layer of its own because `paint` can only add: without it, nothing in the file could say
that a part of the base pattern's artwork is gone.

### Placed items

An image, a line of text, a line or a shape that can still be moved is an item. It lies over the brushed
texels of its layer.

| Key | Rule |
|---|---|
| `kind` | Required. What the item is, in the form of a surface name. |
| `layer` | Required: `zones`, `paint` or `shading`. |
| `image` | The picture the item was made from, [a picture](#a-picture) at any size up to the limits. |
| `data` | An object with the kind's own fields. The reader checks only that it is an object and keeps it as it is. |
| `drawn` | Required. What the item paints: a list of pictures, each with the `skin` and, for a surface's copy, the `surface` it lies on. Both have to be listed under `skins`. |

`drawn` is the finished result, so the game needs neither the font nor the view an item was placed
through. A reader that does not know a `kind` still shows the item and writes it back unchanged. An
editor can offer such an item for reordering, copying, flattening or deletion and nothing else.

### The editor's items

The editor writes the kinds `image`, `text`, `line`, `rectangle` and `ellipse`. An item is a box that lies on a view
of the plane or on a skin. Its `data`:

| Key | Kinds | Rule |
|---|---|---|
| `at` | All | The middle of the box: two numbers, in pixels of the view or texels of the painted grid. |
| `size` | All | Its width and height before the turn. A line runs along its width, and its height is 0. Under zero, an image or a text is mirrored left for right (width) or top for bottom (height), before the turn. Neither is 0 for these two, and the other kinds have none under zero. A build that does not know mirrored items shows the finished drawing and cannot edit the item. |
| `turn` | All | One number in a list: radians about the middle, clockwise. |
| `ink` | All | Red, green and blue that the item puts down. An image on `paint` has its own colours instead. |
| `strength` | All | 1 to 100 percent. |
| `width` | Line, rectangle, ellipse | The line's or the outline's width in texels. |
| `hardness` | Line | 0 to 100 percent. |
| `filled` | Rectangle, ellipse | `false` for the outline alone. |
| `text`, `font` | Text | 1 to 64 characters each. The item's `image` holds the drawn letters, whose alpha alone counts. |
| `view`, `eye`, `pixels`, `linked` | Placed on the plane | The camera's 16 clip numbers by column, its place in the plane's frame, the view's width and height, and whether the item paints the skins all surfaces share. |
| `part` | Image, text on the plane | `true` to cover only the [part](paint.md#parts) under the middle. Without it the item covers everything in view. |
| `clip` | All | What the item is cut to: an object with a `view`, `eye` and `pixels` of its own and an `outline`, the x and y of at most 512 points in that view. Without it nothing is cut. |
| `behind` | Placed on the plane, or cut | A place in the plane's frame on each part that was hidden when the item was placed, at most 256 of x, y, z. The item lies past those parts as if they were not there. Without it nothing was hidden. |
| `skin`, `surface` | Placed on a skin | The skin, and the surface where it lies on that one's copy. |

An item whose `data` breaks one of these rules, or is out of range, shows and stays in the job like one of a kind nobody
knows. Positions reach 65,536 to each side.

## Rebuilding a skin

1. Take the base pattern's `.BM`. With `blank`, clear its zones and its artwork.
2. Scale it to the painted grid. Both sides have to be whole multiples, each with its own factor.
3. Apply the skin's layers in the order `zones`, `erase`, `paint`, `shading`, then its items in order.
4. For a surface's copy, apply that surface's layers in the same order, then its items.
5. Tint the result as an original skin ([paint.md](paint.md#implementing-this-in-the-remake)).

A skin with nothing to apply is the base `.BM` at its own size.

**The filters are part of the format.** Another filter would change the look of every saved job. All
arithmetic is on whole numbers, so every machine gets the same texels.

| Part | Filter | Why |
|---|---|---|
| Zones | Bilinear between texel centres, the edge texel held outside them | Closest to the original's look: the renderer smooths the original's borders the same way, and repeated texels show as steps. |
| Shading | The same | It carries soft light and panel lines, which would turn into blocks. |
| Artwork | The same, each colour weighted by its alpha | The weighting keeps the colour of fully transparent texels out. |

For a factor `f` the target texel `i` sits at `p = 2i + 1 + f` in parts of `2f`. Its first source texel is
`p / 2f - 1`, and the next one's share is the remainder of that division. The weighted sum rounds to the
nearest value, halves up.

The slots compound ([paint.md](paint.md#implementing-this-in-the-remake)), so between two zones a little bare
shading comes through. Between two dark colours that can show as a thin lighter line.

Three amounts that sum to 255 can round to a sum of 256. That does no harm: the tint applies each amount on
its own and needs only that each is at most 255, and the original's own amounts sum to as much as 260
([rof.md](rof.md#paint-region-masks)). At a factor of 1 on both axes every byte of the base is kept.

**The layers** use the same integer arithmetic as the tint, with `a` the stored amount:

```
zones, shading:  v = div255(a * put + (255 - a) * v)
erase:           alpha = div255(alpha * (255 - a))
paint:           over = 255 * a,  under = (255 - a) * alpha,  whole = over + under
                 colour = (over * put + under * colour + whole / 2) / whole
                 alpha  = 255 - div255((255 - a) * (255 - alpha))
```

## Planes drawn by a pack or a mod

Each texture of the model is judged alone, so one plane can wear a job on some skins and not on others.

| The model's texture | What a job does |
|---|---|
| Has an original's name and that one's layout | Takes every skin without `layout`. The pattern of `base` lies under the paint. |
| Has an original's name and a layout of its own | Takes a skin whose `layout` fits. |
| Has a name of its own | The same. Its skin goes by the material's name and only where that has nothing but letters, digits, spaces, `_` and `-`. |
| Is missing on the model | Its skin is worn on whatever still uses the original's texture, such as a wreck piece, if it has no `layout`. |

A skin that does not fit is not worn. The plane wears there what it would wear without the job.

**What lies under the paint** of a texture with a layout or a name of its own: the pack's or mod's `.BM` or region mask for
the pattern of `base`, in the order of [model-packs.md](model-packs.md#liveries), else the model's own picture without any
zones. ⚠ That picture is the pack author's work. It stays on the machine that has the pack, and the job holds the
painter's layers alone, as for the original.

**Size.** A texture with an original's name keeps the game texture's size, whatever size the pack's picture has. One with a name
of its own gets a quarter of its picture's size, so that 4x is the picture's own size. A small picture is enlarged until its
longer side has 1024 texels at 4x. A base of another size is resampled, each texel the mean of those it covers.

**Surfaces.** A texture laid out as the original's keeps the original's surface names. Any other is divided by the same rules
([paint.md](paint.md#surfaces)) over the model's own triangles.

**On disk and in the editor.** The editor writes `layout` when a skin is first painted and keeps that first one, so that small
changes of a pack do not add up. A skin that does not fit the model at hand is put aside and written back as it was. The editor shows
it in Fortune with the job's colours, and it takes no paint.

**What takes paint.** Each texture of the model, but not its glass, cut-outs and decals, and no surface without a texture.

**What stands in** for a skin that does not fit: the build's own pattern in the hangar, a faction's shipped paint, the sender's pattern in a
lobby game, Fortune elsewhere.

**Parts.** As on the stock plane under a pack. A mod of more than 4000 triangles is one part, so an image or a text covers all it can
see, and no part of it can be hidden.

Limits:

- A pack's highlights brighter than its mask's plain grey are cut off under the paint.
- Wreck pieces that a pack does not replace are stock pieces, and wear paint made for the pack's layout wrongly.
- Two players with different models of one plane see a job only where it fits their own model.
- A job holds one paint for each texture of a plane. For the original and a pack, the player makes a copy of the job.

## Exported files

The editor's Export button writes the finished skins for use elsewhere. ⚠ Unlike the job, these files hold the original's
texels, so they are not for sharing. An export is a new folder named after the job, with a number where that name is
taken. It holds every texture the base pattern paints, edited or not.

| Kind | Files |
|---|---|
| Model pack | `planes/<model node>/paint/<PATTERN>/<skin>.BM`, a [model pack](model-packs.md#liveries) that repaints the pattern the player picks. It works in a CSVM without the job. |
| Finished textures | `<plane>/<skin>.png` in the job's default colours, opaque |
| Layers | `<plane>/<skin> (zones).png`, `(free paint).png` and `(surface).png` |

- An edited skin has the size of the painted grid, an untouched one the size of its `.BM`.
- Under a pack or a mod the files show the model at hand: its textures, its layout and its own paint below. Skins that do not
  fit it are left out. A plane mod's `.BM`s go into the mod's own `paint` folder to take effect.
- A surface's own copy is a PNG of its own, `<skin> <surface>.png` and the same before the layer's name. A pack holds one
  image a skin, so it leaves the copies out, and the dialog lists them.
- A layer's picture is that part of the finished skin, the original's texels included: the three zone amounts in red,
  green and blue, the artwork with its straight alpha, and the shading map. Rows run top down.
- The export is written beside its place as `<random>.tmp` and renamed once it is whole. A failure deletes it. Only a killed
  process leaves such a folder behind.
- A folder in a git working tree is refused, also through a link, so that original art never gets into a repository.

## Layers edited in another program

Edit Outside writes the three files of one skin or copy, as the Layers export names them, but without the placed items. What comes
back becomes ordinary paint of the job. The format knows nothing of it.

- **Touched texels.** A file is compared with what the same file held when it was last taken. A texel counts from a difference of
  more than 4 of 255 in a channel, its colour counted by its alpha. So a program may drop the colour under transparent texels, and
  one that rounds changes nothing. A smaller difference stays noted, so slow steps add up.
- **Shifted files.** A file is refused where more than half of its texels are 5 to 32 off. A changed colour profile does that, and
  taking it would put a picture made from the whole original layer into the job. A faint brush over that much is refused as well.
- **The least coat.** A finished texel under a soft brush is mostly the original's, and a job holds no original texels. So the job stores the
  purest colour at the lowest opacity that gives the wanted texel over what lies below. Half-strength black over the
  shading is stored as black at 50 %. The result is within 4 of 255 of the file.
- **The painter's own.** Where the wanted texels vary by less than an eighth of what lies below, in 3x3, they are stored whole and
  opaque. Otherwise the coat over a flat tone would hold the detail it hides, as a negative.
- **Back to the original.** A texel that is the original's again is cleared from the layer.
- ⚠ **What still gets in.** Original detail that is cloned, smudged or pasted to another place, or sharpened, differs from the
  texel below it, so its coat holds a picture of it. Opaque paint with a texture of its own over detail can keep a faint trace of that
  detail. `ShippedPaintCheck` looks for originals in jobs that ship.
- **PNGs.** Grey, palette and 16-bit files are read by their numbers. A colour profile and `gAMA` are ignored. An interlaced file is
  refused. The size in the header is compared before anything is decoded.

What the player can rely on:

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

## Shipped jobs

The game ships paint jobs for the career's factions in `CSVM/data/paint_jobs`. A faction's `paint.pattern` in
`CSVM/data/career_factions.json` names one by its id.

| | |
|---|---|
| Files | `<id>/job.json` and `<id>/images/<sha-256>.png.bin`. A picture is the same PNG as in a player's job, and its name is the hash of its bytes. Godot imports every `.png`, so the ending keeps it as it is. No zips. |
| Checks | Those of a player's job. A job that fails one is left out and logged, and its faction flies Fortune. |
| What a faction flies | The job on the planes it covers, in the three colours and decals of the faction's `paint`. Fortune in the same colours on every other plane, as for a pattern the plane lacks. |
| Items | Finished layers alone. The pictures and fields an item was made from stay in the author's own job, which is the one to paint on. |
| Layouts | None. The game ships no pack, so a skin with a `layout` is refused: nobody without that pack would see it. |
| Factions | None. The faction table alone says who wears a shipped job, so `factions` stays in the author's own job and the checks refuse it here. |

**Who an id belongs to.** Shipped jobs and the player's are two lists, so neither hides the other.

- A `paint.pattern` looks in the shipped list alone. A player's job of the same id changes no faction.
- A player's `factions` entry means that job and goes over the faction's shipped paint on the planes the job covers.
- Where two of the player's jobs name one faction, the last in id order is worn whole, and the log names both.
- The hangar, the refit and the paint editor list the player's jobs alone.
- A name of an original pattern always means that pattern. The editor refuses to ship a job under one.
- `--paint=job:shipped:<id>` and the livery lab reach a shipped job, and `job:<id>` the player's.

**Only the painter's own work.** A shipped job is committed, so it must hold no original texel. Three checks guard that:

| Where | What it refuses |
|---|---|
| Assign in the paint editor | A picture that shows an original skin: its shading, zones or artwork, or its look in the job's colours, at the job's scale. At least 64 pairs of neighbouring texels, and a quarter of those where the skin itself changes, have to match. |
| `scripts/CheckPaintJobs.ps1`, before each commit | A file that is not the job's, a picture whose name is not its hash or that `job.json` does not name, a PNG with more than its pixels, an item with its source. |
| `CSVM.Tests/ShippedPaintTests.cs`, over the committed jobs | The same, and a `job.json` the writer would not write, a picture that does not decode, and colour under a transparent texel. With the game's files at hand, also what Assign refuses. |

⚠ An original skin that was resized, turned or recoloured before it was painted in passes all three, and no check knows a
pack's pictures. Refusing a `layout` keeps out what was painted on a pack's own layout, but not a pack's picture pasted onto an
original's. A person has to look at a job before committing it.

## Reader rules and edge cases

- **A job that breaks a rule is left out whole**, logged with its reason. The painter's job list names it with that reason. A key no table here lists is
  refused by name, one starting with `_` is prose, and a key given twice is refused. A file of another
  `format` gives that as its only reason.
- **No path comes out of the file.** A picture is found by its hash alone. A zip that holds an entry with
  `..`, a drive or a leading slash is refused, though nothing is ever unpacked.
- **Sizes are checked before decoding**, from `job.json` and the first 33 bytes of each PNG:

  | What | Limit |
  |---|---|
  | `job.json` | 1 MiB, which also bounds every count in it |
  | Files listed in a zip | 4096 |
  | Side of a picture or a painted skin | 4096 texels |
  | All pictures of one plane together | 67,108,864 texels |
  | All painted skins and surface copies of one plane together | 67,108,864 texels |
  | One PNG | the size of its own pixels stored raw, plus 0.1 % and 64 KiB |

- **A picture is read when it is needed.** One that is missing, does not match its name or does not decode
  by then is logged and left out, and the rest of the skin still shows. A picture edited in place in
  another program no longer matches its name.
- **A base that does not fit** (its `.BM` does not divide the painted grid) is logged, and the skin wears
  the base pattern. A base pattern without the skin leaves the skin to the plane's own texture.
- **Saving keeps the old version until the new one is whole.** A zip is written beside the old one and
  moved over it. In a folder the pictures go first, then `job.json` is replaced, then pictures no longer
  named are deleted. The writer reads its own result back first, so it never writes a job the reader would
  refuse.
- **The content hash of a plane** is the SHA-256 of a JSON text with `format`, `scale` and that plane's
  entry as the writer spells it, without whitespace. The pictures count through their names. A folder and
  a zip of one job hash alike, and the job's name, colours, decals and other planes do not change it.

## Evidence & limits

| Claim | Where |
|---|---|
| File names, checks, limits, hash | `CSVM/src/Mech3/Paint/PaintJobFile.cs`, `CSVM.Tests/PaintJobTests.cs` |
| Filters and layer arithmetic | `CSVM/src/Mech3/Paint/PaintJobSkins.cs`, pinned by the same tests |
| Finding the jobs, and the skins a plane in one wears | `CSVM/src/Mech3/Paint/PaintJobs.cs`, `CSVM.Tests/PaintJobWearTests.cs`, the `paint-job-worn` suite |
| Folder names, renaming and removing | `CSVM/src/Mech3/Paint/PaintJobStore.cs`, `CSVM.Tests/PaintSessionTests.cs` |
| The editor's items | `CSVM/src/Mech3/Paint/PaintPlacing.cs`, `CSVM.Tests/PaintItemTests.cs`, `CSVM.Tests/PaintClipTests.cs`, the `paint-items`, `paint-part` and `paint-polygon` suites |
| Shipped jobs | `CSVM/src/Mech3/Paint/ShippedPaintCheck.cs`, `CSVM/src/Session/Career/ShippedPaint.cs`, `CSVM.Tests/ShippedPaintTests.cs`, the `paint-assign` and `career-faction-job` suites |
| A player's faction repaints | `Factions.PaintOf` in `CSVM/src/Session/Career/Factions.cs`, `CSVM.Tests/FactionRepaintTests.cs`, the `paint-assign` and `net-coop-faction-repaint` suites |
| Layouts, and planes drawn by a pack or a mod | `CSVM/src/Mech3/Paint/PaintLayout.cs`, `CSVM/src/Mech3/Paint/PaintModel.cs`, `CSVM.Tests/PaintLayoutTests.cs`, the `paint-own-layout` suite |
| Exported files | `CSVM/src/Mech3/Paint/PaintExport.cs`, `CSVM.Tests/PaintExportTests.cs`, the `paint-export` suite |
| Layers edited in another program | `CSVM/src/Mech3/Paint/PaintOutside.cs`, `CSVM/src/Mech3/Paint/PaintCoat.cs`, `CSVM.Tests/PaintOutsideTests.cs`, the `paint-outside` suite |
| The three smaller `.BM`s | [rof.md](rof.md#known-limits) |

- Every pattern ships all skins of each plane it covers, so a base pattern either has every skin of a
  plane or none.
- Measured over the original's 184 skins at 4x, against the finished 1x skin interpolated as the renderer does:
  interpolated zones differ by 1.4 of 255 (root mean square) in red, black and white, and 2.2 in three dark
  colours. Repeated zones differ by 4.0 and 2.3.
- The editor takes at most 50 items a plane, so that `job.json` stays inside its limit, and one more is refused with a message of its own. The reader has no such rule.
- An item on a shared skin also draws on a surface's copy, as far as that copy's own paint of the layer would hide it there.
  The look is exact where that paint is whole or absent and close where it is thin.
- The hangar's paint tab, the career's refit page and the livery lab list a job for the planes it covers, after the
  original patterns. A saved plane names it by id ([paint.md](paint.md#how-the-remake-stores-one)).
- In a lobby game whose host ticks Allow Custom Paint, the flown plane's part of a job goes to the other players
  ([the messages](../org/multiplayer-messages.md)). It is a zip of this format with that plane alone, without the job's name,
  its `factions` or the items' sources. A received job that has `factions` is refused. Without the rule nothing about the job is sent: the other players see the plane in
  Fortune Hunters' pattern and its three colours, and its pilot's own machine still flies it in the job. A co-op guest is offered no job.
  A job that has not arrived when the flight starts is worn from the next round on.
- A received job is limited to 8 MB packed and 24 million texels (25,165,824), counted over its pictures and again over the skins and
  copies it makes. Its names may hold letters, digits, spaces, `_` and `-` alone. It is kept as
  `PaintCache/<content hash>.zip` in the user data folder, 256 MB in all, the longest unused going first
  (`CSVM/src/Mech3/Paint/ReceivedPaint.cs`, `CSVM.Tests/NetPaintShareTests.cs`).
- The folder is read when the game starts, and again after each change the paint editor makes in it.
- The editor names a new job's folder after the job, with a number where that name is taken. Renaming a job changes `name`
  alone: the id stays, since saved planes name it.
