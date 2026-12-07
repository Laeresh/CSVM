# Scenarios

How CSVM reads a career scenario: one authored mission, a world, a job, its placed markers and
the flights in the air, written by the scenario editor or by hand and passed between players as a
file. This is a CSVM format, not a decode of the original. Every file is untrusted, so the reader
checks every field and refuses a file with a reason per fault.

## Contents

- [Conceptual model](#conceptual-model)
- [Reference](#reference): [the file](#the-file), [top level](#top-level), [`world`](#world),
  [`gang`](#gang), [`markers`](#markers), [`enemies` and `allies`](#enemies-and-allies),
  [a flight](#a-flight), [a zeppelin](#a-zeppelin), [where scenarios are found](#where-scenarios-are-found)
- [Reader rules and edge cases](#reader-rules-and-edge-cases)
- [Evidence & limits](#evidence--limits)

## Conceptual model

A scenario names its world, one chapter's ground or one generated biome at a seed, and the job
flown there. It holds the briefing, the markers that place the sortie (or `generated`, which
leaves placement to the career's generator), the enemy and allied flights with their militia and
skill, the zeppelins in the air and the gang's seats. A seat with a plane is a loan for that sortie;
a seat left `null` is the player's pick at the flight check.

A scenario carries nothing the career pays out. Threat, fee and standing are computed by the
career from the opposition, and a file that sets one is refused.
A career offers a loaded scenario once as a unique contract on the board of the port flying its
world (`UniqueContracts.ScenarioAt`), pricing it from its enemy flights alone; an offer remembers
the file's hash, and a file changed or removed afterwards no longer flies under it.

## Reference

### The file

One JSON object, UTF-8, `format: 1`. Keys are spelt with case as below.

```json
{
  "format": 1,
  "_note": "keys starting with _ are prose",
  "name": "Swan Song",
  "world": { "map": "plains", "seed": 1357640977 },
  "job": "Strike",
  "briefing": "Two depots on the river road.",
  "placement": "here",
  "gang": { "captainPlane": "Fury", "wingmanSeats": [null, "Brigand"] },
  "markers": [
    { "kind": "start", "x": -6144, "z": 812 },
    { "kind": "target", "x": -5000, "z": 1200 }
  ],
  "enemies": {
    "flights": [
      { "militia": "Medusa", "plane": "Kestrel", "count": 4, "wave": 1, "skill": "Veteran" },
      { "militia": "Black Swan", "plane": "Fury", "count": 1, "wave": 2,
        "stats": { "dareDevil": 9, "deadEye": 9 }, "ace": "MSG_BSWAN_NAME" }
    ],
    "laterWavesJoinWhen": "TimeElapsed",
    "delaySeconds": 90,
    "zeppelin": { "type": "military", "at": { "x": -7000, "z": 900 } }
  },
  "allies": { "flights": [], "zeppelin": null },
  "gangZeppelin": null
}
```

### Top level

| Key | Rule |
|---|---|
| `format` | Required, the whole number 1. |
| `name` | Required. 1 to 80 characters, not blank, no control character. |
| `world` | Required, an object: [`world`](#world). |
| `job` | Required. One of `Patrol`, `Strike`, `GroundDefence`, `Defence`, `ClientDefence`, `Escort`, `ZeppelinAssault`, `CargoRaid`, `Bounty`, `Duel`, `Recon`, `Smuggling`, `Exhibition` (the career's jobs less the air race and the rescue). |
| `briefing` | At most 4000 characters; line breaks and tabs allowed, no other control character. Absent, empty. |
| `placement` | `here` (the markers place the sortie) or `generated` (the career's generator places it). Absent, `here`. |
| `gang` | An object: [`gang`](#gang). Absent, every seat open and no wingman seat. |
| `markers` | A list of at most 64 markers: [`markers`](#markers). Absent, none. |
| `enemies`, `allies` | Objects: [`enemies` and `allies`](#enemies-and-allies). Absent, no flight. |
| `gangZeppelin` | The gang's own zeppelin in the air, [a zeppelin](#a-zeppelin), or `null` for none. |

### `world`

| Key | Rule |
|---|---|
| `map` | Required. A chapter's world, `C1`, `C1B`, `C1C`, `C2`, `C2B`, `C3`, `C4` or `C5`, or a generated biome, one per `<biome>_profile.json` in `CSVM/data/generated_tiles` (`appalachia`, `desert`, `islands`, `plains`). |
| `seed` | A generated biome's world seed, a whole number from 0 to 2147483646, required for a biome. A chapter's world takes none (absent or `null`). |

### `gang`

| Key | Rule |
|---|---|
| `captainPlane` | The captain's plane as a loan, a stock plane's name, or `null` for the player's pick. |
| `wingmanSeats` | A list of at most 3 seats (`MissionGenerator.MaxWingmen`), each a stock plane's name or `null` for the player's pick. A `Duel` has none. |

The career flies exactly these seats, the captain and one wingman a seat. A seat with a plane flies it
on loan: an unworn stock build, whose damage or loss costs the gang nothing. A `Duel` also has no
allied flight and no allied zeppelin.

A plane is one of the eleven stock airframes by its Instant Action name: `Autogyro`, `Hellhound`,
`Balmoral`, `Bloodhawk`, `Brigand`, `Devastator`, `Firebrand`, `Fury`, `Kestrel`, `Peacemaker`,
`Warhawk` ([instant-action.md](instant-action.md), "Militias and aircraft").

### `markers`

Each marker is `{ "kind", "x", "z" }`. `kind` is one of `start` (the player's start), `entry` (the
enemies' entry), `target` (a ground target), `asset` (a building to defend), `waypoint` (a patrol or
route point, an exhibition's danger zone), `checkpoint` and `drop` (a recon or smuggling run's).
`x` and `z` are positions in metres in the remake's world frame, each a finite number
from -100000 to 100000.

### `enemies` and `allies`

| Key | Rule |
|---|---|
| `flights` | A list of at most 16 flights: [a flight](#a-flight). |
| `zeppelin` | A zeppelin on that side, [a zeppelin](#a-zeppelin), or `null` for none. |
| `laterWavesJoinWhen` | `enemies` only. What releases waves 2 to 4: `HalfFirstWaveDown` (the default), `TimeElapsed`, `FirstTargetDestroyed` or `Alert`. Each later wave joins on it counted from the wave before: the delay from that wave's join, half of that wave down, or a target or alert after its join, and on every trigger that wave all down. |
| `delaySeconds` | `enemies` only. Required with `TimeElapsed` and refused with any other trigger: a whole number of seconds from 0 to 3600. |

### A flight

| Key | Rule |
|---|---|
| `plane` | Required, a stock plane's name. |
| `count` | Required, a whole number from 1 to 8. |
| `wave` | Required, a whole number from 1 to 4. Wave 1 flies from the start. |
| `militia` | One of the thirteen Instant Action militias (`Black Hat`, `Black Swan`, `Blake Aviation`, `British`, `Fortune Hunter`, `Hollywood Knight`, `Hughes Aviation`, `Medusa`, `Russian`, `Sacred Trust`, `German`, `Studio Security`, `Broadway Bomber`), or `null` for none. The plane must be one the militia flies, as the setup screen's aircraft mask allows ([instant-action.md](instant-action.md), "Militias and aircraft"). |
| `skill` | A tier: `Rookie`, `Regular`, `Veteran` or `Ace`. |
| `stats` | The pilots' ratings instead of a tier: an object of any of `dareDevil`, `naturalTouch`, `sixthSense`, `deadEye`, `quickDraw`, `steadyHand`, `stunRecovery`, `talker`, `constitution`, each a whole number from 0 to 9. A rating left out is the airframe's own, as a roster's unset rating is ([ai-rosters.md](ai-rosters.md)). The ratings fly as written, with no difficulty shift; the career values the flight at the tier whose flown rating is nearest their mean. |
| `ace` | `true` for a flight of an ace, or the ace's name, 1 to 60 characters. Absent or `false`, no ace. The flight's first plane is the ace and the rest fly with it; a sortie has one ace, the first flight's so marked, and it replaces the ace the career would roll. |

A flight gives exactly one of `skill` and `stats`.

### A zeppelin

| Key | Rule |
|---|---|
| `type` | `cargo`, `passenger` or `military`. Absent, none named. |
| `at` | Where it starts, `{ "x", "z" }` as a marker's position. Absent, the generator places it. |

### Where scenarios are found

- **Shipped**: `CSVM/data/scenarios/<id>.json`, read as `res://data/scenarios` and exported in the
  pck through the preset's `data/*.json` filter. They are game data and read-only; the editor
  duplicates one to change it.
- **The player's**: `<dataRoot>/Mods/Scenarios` (the mods folder follows `--mods=`), one subfolder
  or `.zip` each, its id the folder or zip name. It holds `scenario.json` at its top, or a zip under
  its one top folder, as a plane mod holds `plane.json` ([mod-planes.md](mod-planes.md)). Other
  files in it are ignored. A `--det` or `--run-tests` run reads no player scenarios unless `--mods=`
  names a folder.
- A file over 256 KiB is refused before it is read. A plane may be a plane mod's id where that mod
  is installed and loaded; a militia flies it if it flies the mod's parent. A scenario naming a
  plane mod the player lacks is refused (`unknown plane "<id>", no stock plane or installed plane
  mod`).
- A player id a shipped scenario or an earlier player one holds, matched without case, is
  skipped. Every skipped file is logged with its reason and listed for a menu to show.
- **What the editor writes**: Save writes `<id>/scenario.json` in the player's folder, the id minted
  from the name (lower-case letters and digits, other runs a hyphen, then `-2`, `-3` past any id
  held) and kept on later saves. Import copies a `.json` or a zip's `scenario.json` there unchanged,
  the id minted from the file's name, after it loads with no reason. Export writes the scenario as
  one `.json`. A zip in the folder stays read-only, as a shipped file does.
- **Content hash**: SHA-256 of `scenario.json`'s bytes, lower-case hex, so a folder and a zip of
  the same file hash alike.

## Reader rules and edge cases

- **`format` first.** A `format` other than 1 is the one reason given, `format 2 is newer than
  this build`, whatever else the file holds; a missing or fractional `format` is refused the same
  way.
- **Every other fault is named**, as `<path>: <what>` (`enemies.flights[0].plane: Medusa flies
  no Fury`), and every fault in the file is listed, not only the first. A file with any fault loads
  as no scenario.
- **Unknown keys are refused** at every level, so a file a newer build wrote says which key this
  build does not know. A key starting with `_` is prose and skipped. A key given twice is refused.
- **Nothing that pays.** `threat`, `fee`, `standing` and every other key the table does not list
  are refused as unknown.
- **`null` is absence** for every optional key.
- **Round trip.** The writer writes every key it holds; a file it wrote reads back to a scenario
  that writes the same text.
- Text is shown as text: a name holding markup is a name, never markup.

## Evidence & limits

The format is the scenario editor prototype's (`prototype/scenario-editor`,
`analysis/scenario-editor-prototype/index.html`, its `out()` and `fromFormat()`), with the
prototype's placeholder lists replaced by the game's tables: the chapters of the install, the
generated biomes' profiles, and `Mech3.InstantAction`'s airframes and militias. The prototype's
derived keys (`world.chapter`, `world.biome`, `tasking`, `objectives`) are not part of the file;
the job and the map give them. Target ids for `target` and `asset` markers, spawn headings and
heights are not in `format: 1` yet. A flown scenario (`ScenarioMission`) reads only the first `start` marker and the `target` markers;
the other kinds wait for the builder to read them. The 19 Instant Action presets convert to scenarios at load
(`UniqueContracts.ScenarioOf`) and each reads back the same; no preset ships as a file. The reader is `CSVM/src/Session/Career/Scenario.cs`, discovery `ScenarioLibrary.cs` beside it.
