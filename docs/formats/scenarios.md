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
    { "kind": "start", "x": -6144, "z": 812, "heading": 90, "height": 600 },
    { "kind": "target", "x": -5000, "z": 1200, "id": "supply_dump" },
    { "kind": "entry", "x": -9000, "z": 1200, "wave": 2 }
  ],
  "enemies": {
    "flights": [
      { "militia": "Medusa", "plane": "Kestrel", "count": 4, "wave": 1, "skill": "Veteran" },
      { "militia": "Black Swan", "plane": "Fury", "count": 1, "wave": 2,
        "stats": { "dareDevil": 9, "deadEye": 9 }, "ace": "MSG_BSWAN_NAME" }
    ],
    "laterWavesJoinWhen": "TimeElapsed",
    "delaySeconds": 90,
    "waves": [{ "wave": 2, "joinWhen": "WaveHalfDown", "afterWave": 1 }],
    "zeppelin": { "type": "military", "at": { "x": -7000, "z": 900 }, "name": "Iron Heron" }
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
| `job` | Required. One of `Patrol`, `Strike`, `GroundDefence`, `Defence`, `ClientDefence`, `Escort`, `ZeppelinAssault`, `CargoRaid`, `Bounty`, `Duel`, `Recon`, `Smuggling`, `Exhibition` (the career's jobs less the air race and the rescue). `Exhibition` is refused on a map with no danger zones: `C1C`, `C2B` and every biome. |
| `briefing` | At most 4000 characters; line breaks and tabs allowed, no other control character. Absent, empty. The career's briefing gives the `name`, then each non-blank line of it, after its first line. |
| `placement` | `here` (the markers place the sortie) or `generated` (the career's generator places it). Absent, `here`. |
| `gang` | An object: [`gang`](#gang). Absent, every seat open and no wingman seat. |
| `markers` | A list of at most 64 markers: [`markers`](#markers). Absent, none. |
| `enemies`, `allies` | Objects: [`enemies` and `allies`](#enemies-and-allies). Absent, no flight. |
| `gangZeppelin` | The gang's own zeppelin in the air, [a zeppelin](#a-zeppelin): the career seats the gang's hull at its `at`, or at the world's mooring, however far the sortie lies. `null` leaves it to the career, which brings the hull only to a sortie near its mooring. A `Defence`'s raid and start move with the hull. A `Duel` has none. |

### `world`

| Key | Rule |
|---|---|
| `map` | Required. A chapter's world, `C1`, `C1B`, `C1C`, `C2`, `C2B`, `C3`, `C4` or `C5`, or a generated biome, one per `<biome>_profile.json` in `CSVM/data/generated_tiles` (`appalachia`, `desert`, `islands`, `plains`). |
| `seed` | A generated biome's world seed, a whole number from 0 to 2147483646, required for a biome. A chapter's world takes none (absent or `null`). |
| `time` | A generated biome's time of day, `dawn`, `day`, `dusk` or `night`; absent is `day`, and the writer leaves out `day`, so a file without it round-trips byte for byte. The sortie flies the biome's default sky of that time (`BiomeProfile.SkyTune.Default`), or its day where the biome has none of that time. It pays nothing extra and adds no skull. A chapter's world takes none (absent or `null`). |
| `weather` | The weather kind laid over the sky, one the map offers (`Scenario.WeatherKinds`): a biome's from its profile's `sky.weather`, a chapter's `authored`, `clear`, `medium`, `heavy`, `rain` or `storm`. Absent is the map's default, `light` on a biome and `authored` on a chapter, and the writer leaves the default out, so a file without it round-trips byte for byte. A kind the map does not offer is a fault. The sortie flies it in a test flight, on a career board and for a co-op guest, which reads it from its own copy of the file; `--weather=` beats it. |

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

Each marker is `{ "kind", "x", "z" }` with the optional keys its kind takes. `x` and `z` are
positions in metres in the remake's world frame, each a finite number from -100000 to 100000. A
marker is read only with `placement` `here`; the career's generator places whatever no marker gives.

| `kind` | What it places | Jobs that read it | Optional keys |
|---|---|---|---|
| `start` | The player's start; at most one. | every job | `heading`, `height` |
| `entry` | Where a wave of the enemy flights comes in; at most one a wave. | every job but `Duel` | `heading`, `height`, `wave` |
| `target` | A ground target to destroy. | `Strike` | `id` |
| `asset` | A building to defend. | `GroundDefence` | `id` |
| `waypoint` | A route point, flown in file order, each a primary. | `Patrol` | |
| `checkpoint` | A checkpoint, flown in file order, each a primary. | `Recon`, `Smuggling` | |
| `drop` | The smuggling run's last checkpoint; at most one. | `Smuggling` | |

| Key | Rule |
|---|---|
| `id` | The ground target's id, one of `SiteCatalogue.TargetIds`: `supply_dump`, `flak_battery`. Absent, `supply_dump`. A strike's placed targets need one that is not `flak_battery`. |
| `heading` | The compass heading flown from the start, a whole number from 0 to 359: 0 is north (-z), 90 east (+x), as the cockpit compass reads. Absent, nosed at the area's centre. |
| `height` | The altitude in metres over the world's zero, a whole number from 50 to 5000. Absent, the flying height of the nearest route point the career knows on that world. A generated world lifts it to clear its ground; a chapter's world flies it as written, so a low height under a hill puts the plane in the hill. |
| `wave` | The enemy wave the entry brings in, 1 to 20, a wave some enemy flight flies (1 or 2 with no flight). Absent, 1. |

A marker kind the job does not read, a second `start` or `drop`, and a second `entry` for one wave
are refused by name. These keys are part of `format: 1`: no scenario had shipped before they came,
so the format number did not move.

How the career flies them (`ScenarioMission.Placed`): the targets, assets or route points have
their middle as the area's centre, and whatever the generator placed round its own centre (the
start, the enemies, a recon's nets and flak) moves with it. An entry's wave stands abreast across
its line to the centre, 200 m apart; a raid's first wave is still held out for the gang's head
start. A target or asset on ground that cannot hold a building (water, a slope, the original's
nodes) is moved by the career's ground placer to the nearest spot that can, within 1000 m, and
dropped with a log line where there is none. When every target that is not flak would drop, each
is placed again from the nearest ground the career's generator stands its own targets on. The
loader cannot check the ground: the world is not built when a scenario loads.

### `enemies` and `allies`

| Key | Rule |
|---|---|
| `flights` | A list of at most 32 flights: [a flight](#a-flight). |
| `zeppelin` | A zeppelin on that side, [a zeppelin](#a-zeppelin), or `null` for none. The enemy's is the hull of a `ZeppelinAssault` or a `CargoRaid`. The allied one is the world's client hull: a `ClientDefence`'s or an `Escort`'s own, else held on the gang's side where that hull is neither the enemy's nor the gang's. |
| `laterWavesJoinWhen` | `enemies` only. What releases each later wave with no trigger of its own in `waves`: `HalfFirstWaveDown` (the default), `TimeElapsed`, `FirstTargetDestroyed` or `Alert`. Such a wave waits for the wave before to join, then joins on it counted from that wave: the delay from that wave's join, half of that wave down, or a target or alert after its join. Past wave 2 that wave all down also releases it on every trigger. `Alert` is refused on any job but `Smuggling` and `FirstTargetDestroyed` on any but `Strike` while some later wave uses it, and a later wave with no wave-1 flight is refused. |
| `delaySeconds` | `enemies` only. Required with `TimeElapsed` and refused with any other trigger: a whole number of seconds from 0 to 3600. |
| `waves` | `enemies` only. A list of at most 19 [wave triggers](#a-wave-trigger), each a later wave's own in place of `laterWavesJoinWhen`. Absent, none: every later wave joins on `laterWavesJoinWhen`. |

### A wave trigger

A later wave with its own trigger counts from the mission start, not from the wave before. Waves
whose triggers come true on the same step join together, in any order.

| Key | Rule |
|---|---|
| `wave` | Required, a whole number from 2 to 20, a wave some enemy flight flies. One trigger a wave. |
| `joinWhen` | Required: `MissionStart`, `TimeElapsed` (a delay after the start), `WaveHalfDown` or `WaveAllDown` (of the wave `afterWave` names, once that wave has joined), `FirstTargetDestroyed` or `Alert`. The last two are refused on the jobs `laterWavesJoinWhen` refuses them on. |
| `delaySeconds` | Required with `TimeElapsed` and refused with any other: a whole number of seconds from 0 to 3600. |
| `afterWave` | Required with `WaveHalfDown` and `WaveAllDown` and refused with any other: a whole number from 1 to 20, a wave some enemy flight flies. |

Waves that wait on each other, through `afterWave` or through a wave with no trigger of its own
waiting on the wave before, are refused: none of them would ever join.

### A flight

| Key | Rule |
|---|---|
| `plane` | Required, a stock plane's name. |
| `count` | Required, a whole number from 1 to 8. |
| `wave` | Required, a whole number from 1 to 20. Wave 1 flies from the start. |
| `militia` | One of the thirteen Instant Action militias (`Black Hat`, `Black Swan`, `Blake Aviation`, `British`, `Fortune Hunter`, `Hollywood Knight`, `Hughes Aviation`, `Medusa`, `Russian`, `Sacred Trust`, `German`, `Studio Security`, `Broadway Bomber`), or `null` for none. The plane must be one the militia flies, as the setup screen's aircraft mask allows ([instant-action.md](instant-action.md), "Militias and aircraft"). |
| `skill` | A tier: `Rookie`, `Regular`, `Veteran` or `Ace`. |
| `stats` | The pilots' ratings instead of a tier: an object of any of `dareDevil`, `naturalTouch`, `sixthSense`, `deadEye`, `quickDraw`, `steadyHand`, `stunRecovery`, `talker`, `constitution`, each a whole number from 0 to 9. A rating left out is the airframe's own, as a roster's unset rating is ([ai-rosters.md](ai-rosters.md)). The ratings fly as written, with no difficulty shift; the career values the flight at the tier whose flown rating is nearest the mean of the nine, a rating left out counted at the 4 (a quick draw at the 2) every stock airframe flies. |
| `ace` | `true` for a flight of an ace, or the ace's name, 1 to 60 characters. Absent or `false`, no ace. The flight's first plane is the ace and the rest fly with it; a sortie has one ace, the first flight's so marked, and it replaces the ace the career would roll. |
| `ring` | `enemies` only. The radius in metres of the circle the flight patrols: 0 for no patrol, else 200 to 5000. Absent, 800. A plane circles its own spawn point: a wave 1 plane, and a later wave's placed at its entry marker. A later wave with no entry marker spawns far out, so once released it flies in and circles the centre (the enemy hull where there is one). With 0, a plane flies straight at the centre; one that has flown past it with no target circles the centre at 800 m until it has a target. |
| `net` | `enemies` only. The name of a world net the flight patrols instead of its ring, as the world's site catalogue names it (a chapter's `ne0…` net, a generated world's `gen_lane_*` or `gen_base_*`). The reader takes any name; a world without that net flies the flight on its default ring and logs a warning. |
| `engage` | `enemies` only, for a flight with a patrol. How close, in metres, a gang plane must come before the flight attacks: to the plane itself, or to the nearest point of its ring or net while the plane is that close to it too. 200 to 20000. Absent, 2000, or 1200 when the scenario flies at night (a written range stands at night). Until then the flight flies its patrol, or on to it, and takes no target. |
| `leash` | `enemies` only, for a flight with a patrol. How far, in metres from its ring or net, the flight chases before it breaks off and flies back to its patrol: 200 to 20000, and longer than the engage range. Absent, 3000. A plane that engages farther out than its leash, on its way in, is leashed to the point where it engaged. Flying back, it attacks only on the patrol rule until it is within its engage range of its patrol again. A recon's flights keep the recon net's wake rule, and the raiders of a defence, escort or ground defence fly unleashed, since they go for a hull or site rather than the gang. |

A flight gives exactly one of `skill` and `stats`, and at most one of `ring` and `net`. The
Instant Action presets convert with `ring` 0, so they fly no patrol.

An allied flight flies as the career's support flight does, on the gang's side from the start,
abreast behind the flight's start. It takes `wave` 1 and no `ace`; any other wave or an ace is
refused by name. It costs the opposition nothing and does not lower the threat.

### A zeppelin

| Key | Rule |
|---|---|
| `type` | A zeppelin class by its file's name under `CSVM/data/zeppelins/` ([zeppelin-classes.md](zeppelin-classes.md)), such as `chicago` or `stonewall`. The enemy hull (an assault's target, a raid's transport) and the allied hull (the client) fly that class on the slot's borrowed record; the gang's zeppelin ignores it. An unknown name is refused as `<path>.type: unknown zeppelin class "<name>"`. Absent, the career picks the hull as for a contract ([career-mode.md](../career-mode.md#hulls-in-job-slots)). |
| `at` | Where it starts, `{ "x", "z" }` as a marker's position, at the hull's own height. Absent, the generator places it. Where the hull is the sortie's centre (an assault's or a cargo raid's enemy hull, a client defence's or an escort's client), the generated sortie moves with it. |
| `name` | The ship's name, 1 to 20 letters, digits, blanks and `-`, `'`, `.` and `&`, which beats the name the career rolls for the slot's owner. Two scenarios with one name tell of one ship. Absent, the career rolls one ([career-mode.md](../career-mode.md#hulls-in-job-slots)). Refused on `gangZeppelin`, whose name is the player's. |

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
  way. Text .NET cannot read as a string (a lone surrogate escape) is the one reason `not readable
  text`. A file reports at most its first 20 faults, then `and <n> more`.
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
the job and the map give them. The prototype's eight target types were placeholders; a marker's
`id` names one of the career's own ground targets instead, and its `site` number is not in the
format (every placed target is the strike's one site). A zeppelin's `type` names a zeppelin class. The 19 Instant Action presets convert to scenarios at load
(`UniqueContracts.ScenarioOf`) and each reads back the same; no preset ships as a file. The reader is `CSVM/src/Session/Career/Scenario.cs`, discovery `ScenarioLibrary.cs` beside it.
