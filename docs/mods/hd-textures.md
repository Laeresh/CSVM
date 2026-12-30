# HD textures: decals and mementos

An HD texture pack replaces one piece of the game's art with a larger image, by name. The general
rules are in `Extraction/HdTextures.cs` ([architecture/Extraction.md](../architecture/Extraction.md));
this page covers two kinds of art a player changes one at a time: the plane decals and the cabin
mementos.

## A pack

- Packs live in `Mods/HD` under the data root; the older `HD` is read before it (`textures.hd` in `config.json`, `--hd=<folder>` for one
  launch). A `--det` run reads none unless `--hd=` names one.
- A pack is a subfolder or a `.zip` in that folder. Its own top folder is dropped, so
  `Mods/HD/my-decals/21ace_star.png` and a zip entry `my-decals/21ace_star.png` both key `21ace_star`.
  A file lying directly in `Mods/HD` is not a pack and is not read; a zip needs one top folder.
- Packs load in name order and a later one wins a name it shares, so a small pack named after a
  large one (`zz-my-decals` beside `CS-HD-Pack.zip`) overrides it.
- Names match without case. PNG and JPG are read. Texels with alpha 0 are blackened on load, so a
  key colour behind a cut-out does not bleed onto its edges.
- A replacement draws at the original's size on screen or on the model, so keep the original's
  aspect ratio; any larger resolution is used.
- The log names the folder and its count at start: `HD textures: N replacements from <path>`.

## Decals

A plane's three decal slots (nose, tail, wing) take one of 50 numbered textures every chapter
ships, 64x64 with alpha. The models carry only 16x16 placeholders, which the painter swaps for the
chosen decal at load, looking the decal's name up in the HD packs first
(`Mech3/Paint/PlanePainter.cs`). The numbering and where each slot lands are in
[formats/paint.md](../formats/paint.md), "The decal set".

| Index | Names |
|---|---|
| 00-20 (logos) | `00BBomber_logo1` `01BBomber_logo2` `02BlackHat_logo1` `03Blake_logo1` `04British_logo1` `05BSwan_logo1` `06CCCP_logo1` `07Fhunter_logo1` `08Fhunter_logo2` `09Hknights_logo1` `10Hknights_logo2` `11Hughes_logo1` `12ITS_logo1` `13Luftwaffe_logo1` `14Medusa_logo1` `15Sacredtrust_logo1` `16Colorado_logo1` `17Hawaii_logo1` `18Pacifica_logo1` `19Texas_logo1` `20Dixie_logo1` |
| 21-49 (nose art) | `21Ace_star` `22AintyerHoney` `23BigHairy` `24BigLug` `25bigstink` `26biscuit` `27bushpilots` `28Crusher` `29DaddyO` `30FourofaKind` `31Fury` `32Giveemhell` `33GreenwEnvy` `34HaveaDay` `35hawgwild` `36joker` `37Lacey` `38LittleGreenMen` `39MissTake` `40ohSoBlue` `41SheerJoy` `42sittinDuck` `43SkyPirate` `44speeddemon` `45SuckerPunch` `46TomCat` `47Viking` `48Gypsy` `49Ace_Star2` |

- `<pack>/21ace_star.png` replaces decal 21 in every chapter. `<pack>/C3/rtexture12/21ace_star.png`
  replaces it in that chapter's archive only and beats the bare name there.
- The `_1` twins (`21ace_star_1`) are the decal's half-size LOD and are never swapped onto a plane;
  a pack need not carry them.
- A replacement shows on every plane that wears that decal. The set is fixed at 50; a pack cannot
  add a decal or give one airframe its own version.
- The original art to paint over: `CSVM.exe --dump=<folder> --chapter=C1` writes every texture of
  the chapter's archive as `<name>.png` and quits ([cli.md](../cli.md)).

## Mementos

A memento is the picture a campaign profile hangs in the cabin, chosen on the CHANGE MEMENTO
screen from the 23 the campaign awards (`Session/Campaign/CampaignMementos.cs`). The same picture
is drawn from two sources, so a full replacement carries two files per memento:

| Where it shows | Original | Pack file |
|---|---|---|
| The cabin wall, the memento chooser, and the scrapbook pages that show it | `crimson.rof`, `ASSETS/GRAPHICS/SCRAPBOOK/<name>.jpg` | `<pack>/rof/ASSETS/GRAPHICS/SCRAPBOOK/<name>.jpg` (or `.png`) |
| The campaign load screen and the pause screen | `rimage.zbd`, `<name>` lower case | `<pack>/rimage/<name>.png` |

The names, in the chooser's order, are `MS_P_InitialPinup1` (the one a new profile hangs),
`MS_P_InitialPinup3`, `MS_P_JustineBattleax`, `MS_P_Mom`, `MS_P_DoggiePhoto`,
`MS_P_Swan&NathaninCabin`, `MS_P_ZacharyandPlane`, `MS_P_02_01_hawaiianPrinces2`,
`MS_P_05_01_TreasureGirl`, `MS_P_06_02_BSwanPortrait`, `MS_P_IllsaandSparks`,
`MS_P_10_01_SoldierGirl`, `MS_P_11_01_LanaCooperGlam`, `MS_P_12_01_BettysScreentest2`,
`MS_P_12_02_Charlie`, `MS_P_13_02_NathanGetsTrophy`, `MS_P_15_01_MyShoe`, `MS_P_16_01_Strip3`,
`MS_P_17_04_Shangri-LaPinup`, `MS_P_19_01_SwanTheMorningAfter`, `MS_P_19_01_SwanWelcomeHome1`,
`MS_P_24_01_SwanPinup` and `MS_P_24_01_theFinalKiss`. The first seven are held from the start;
each later one is awarded by the mission its number names.

- The scrapbook photograph is 415x515. `--dump` writes the rimage copy with the rest of that
  archive, at its own size; it does not read `crimson.rof`, so the scrapbook JPG has no export.
- A memento cannot be added: the award table is the executable's, and a name outside it falls back
  to `MS_P_InitialPinup1`. Replacing a memento's two files is how a player hangs a picture of their
  own.
