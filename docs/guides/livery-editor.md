# Painting the career factions

Every career faction can have its own paint job: a pattern, three colours and three decals, worn by
all its planes in career sorties. The paint is stored in the faction's `paint` field in
`CSVM/data/career_factions.json`. The livery editor is a page in the repository that edits those
fields with a preview of each plane.

The editor works on a source checkout. It reads the repository's data files and art that CSVM
exports from your game install, and it writes the factions file in place.

## Before you start

The preview needs the paint screen's art from your game files. From the repository root, run:

```
.\scripts\RunProbe.ps1 --dump
```

This writes the game files into `.scratch/dump/`, the paint screen's art into `.scratch/dump/ui/`,
and quits. Run it once per checkout. The art comes from your own install and stays out of commits.

The preview of a [shipped paint job](../formats/paint-jobs.md#shipped-jobs) needs a picture of each plane the job covers. The
paint editor draws them into `.scratch/paint-previews/` when it assigns the job to a faction. They show original art and stay
out of commits too, so a fresh checkout has none until the job is assigned there again.

The editor needs Chrome or Edge, since it saves through the browser's folder access.

## Opening the editor

Open `scripts/livery-editor.html` in the browser. Click **Open repo folder**, pick the root of the
checkout you dumped into, and allow the browser to edit it.

The left column lists the factions in the file's order, each with chips of its paint's colours. A dot
after a name marks unsaved changes.

## Giving a faction a paint

A faction without a paint shows what its planes wear now: its militia's paint, or the shipped skins
for a faction with no militia. **Add paint** starts from that militia's paint, or from FORTUNE's
defaults.

- **Pattern** picks the paint scheme. Picking one loads its default colours and decals. Below the original patterns stand the
  paint jobs of `CSVM/data/paint_jobs`. A job without decals of its own keeps the faction's.
- **Colours** sets the Body, Dark trim and Light trim colours.
- **Decals** sets the Nose, Tail and Wing decals. Click a decal to open the picker: None, the fifty
  stock decals, then the pictures in the repository's `Mods/Decals` folder. Click it again to close it.
- **Aces** lets the faction's aces keep their own paint (**Own paint**) or their own decals (**Own
  decals**). With both off, aces wear the faction's paint like everyone else.
- **Remove paint** takes the faction's paint away, so its planes wear their militia's paint again.

### Pictures as decals

A picture from the `Mods/Decals` folder is saved by its file name, without the extension. The game looks
for a picture of that name in the player's decal folder (`Mods/Decals` under the data root, or the folder
`--decals=` names). For a player who doesn't have it, **Without picture** sets the stock decal used
instead.

## The plane previews

The previews show every plane the faction flies, in the pattern and colours. They don't show the
decals.

Patterns are per aircraft, and only FORTUNE covers all eleven planes. A plane the pattern has no
skin for carries a FORTUNE badge: the game paints it with FORTUNE in the faction's colours.

A plane in a paint job is shown from the front and above instead of flat, and follows the colours too. Without its picture it
carries a **No picture** badge and shows the pattern the job is painted over. The game still flies the job.

**Copy launch** under a plane copies a command line that opens it in the model viewer with the paint
and decals. Run it from the repository root:

```
.\RunDev.ps1 -- --viewer --plane=player_fury --paint=hughes "--paint-color=200,30,30/40,40,40/220,220,220" "--paint-decal=12,none,my_logo"
```

## Shipping a paint job for a faction

A job painted in the [plane painter](plane-painter.md) can become a faction's paint for everyone. This works only in a game
started from a source checkout.

1. Open the painter's **Paint Jobs** list, pick the job and press **Assign**.
2. Set **Save In** to **Game Data**, pick the **Faction** and press **Assign**.

That writes the job's finished layers to `CSVM/data/paint_jobs/<id>/`, with the job's folder name as the id, and the job's id,
colours and decals into the faction's `paint`. A job without decals keeps the faction's. Planes the job doesn't cover fly
FORTUNE in the faction's colours. The painter also draws the pictures this page previews the job with.

Your own job in `Mods/Paint` stays the one to paint on. Assign it again to replace the shipped copy. To end it, press
**Remove paint** on this page, save, and delete the job's folder. The dialog's **Clear** is for repaints in your own game.

Assign refuses a job that shows an original skin, one whose id is an original pattern's name, and one painted on an HD
model's own texture layout.

Before you commit:

- Look at every plane of the job. A piece of original art that was resized, turned or recoloured passes every check.
- Run `.\scripts\CheckPaintJobs.ps1`, which the commit hook runs as well, and the unit tests in
  `CSVM.Tests/ShippedPaintTests.cs`. What they check is in
  [the format page](../formats/paint-jobs.md#shipped-jobs).
- Commit `CSVM/data/paint_jobs/<id>/` together with `CSVM/data/career_factions.json`.

## Saving

**Save** writes the changed factions' `paint` fields into `CSVM/data/career_factions.json` and
leaves the rest of the file as it was. If the file changed on disk since the editor read it, the
editor asks before overwriting it. Commit the file like any other change.

## How the game uses the paint

- The faction's `livery` field still names its militia, which picks the planes it flies. The paint
  only changes how they look.
- The paint is worn by the sortie's target faction, by third-party flights that have no militia of
  their own, and by the faction's aces unless the Aces boxes say otherwise.
- A faction without a paint keeps its militia's paint.
