# Zeppelin classes

How CSVM defines a zeppelin class: one JSON file per class under `CSVM/data/zeppelins/`, holding
the figures the Zeppelin Pilot's Journal prints for it, and one shared `rules.json` that turns those
figures into game numbers. This is a CSVM format, not a decode of the original. The journal is a fan
document kept outside the repository; a class file copies its figures only.

## Contents

- [Conceptual model](#conceptual-model)
- [Reference](#reference): [class file](#class-file), [`journal`](#journal), [turrets](#turrets),
  [siege guns](#siege-guns), [`shape`](#shape), [hooks](#hooks), [hangar bays](#hangar-bays), [strafe wires](#strafe-wires), [sounds](#sounds), [`route_motion`](#route_motion), [`overrides`](#overrides),
  [`rules.json`](#rulesjson), [the cargo zeppelin](#the-cargo-zeppelin)
- [Reader rules and edge cases](#reader-rules-and-edge-cases): [resolution](#resolution),
  [refusals](#refusals)
- [Evidence & limits](#evidence--limits)

## Conceptual model

A class's numbers come from three places, in this order of precedence: an `overrides` entry, a
figure the journal prints for the class, and the class's role template in `rules.json`. The reader
(`CSVM/src/Mech3/Files/ZeppelinClass.cs`) resolves a class file and the rules into one record of final
game numbers, and refuses a file it cannot resolve completely. The class files are not open to mods.
The game reads the folder through `CSVM/src/Session/World/ZeppelinCatalogue.cs`, which also hands
`rules.json`'s penetration tiers to the gas bag gate. `CSVM/src/Session/World/ZeppelinRigger.cs`
puts a class on a borrowed route's record, where the hull dies once fewer than a majority of its gas
bags survive. It refuses a model whose `envelope<n>`, `leng<n>`/`reng<n>`, `turret<n>`, `flak_turret<n>` and
`lbattery<n>`/`rbattery<n>` and `hangar<n>` node counts differ from the class's gas bags, engines, gun turrets, flak
turrets, batteries and hangar bays.

## Reference

### Class file

`<class>.json`, where `<class>` is the class's name in lower case (`echo.json`). UTF-8, a byte
order mark is tolerated. Four top-level keys, no others:

| Key | Required | Meaning |
|---|---|---|
| `journal` | yes | the journal's figures for the class, below |
| `shape` | no | what the model generator needs and the journal does not print; the reader reads its `hooks` alone |
| `route_motion` | no | `true` where the class flies its borrowed route's motion, below; default `false` |
| `overrides` | no | resolved numbers replaced outright, below |

### `journal`

| Key | Form | Journal line | Effect |
|---|---|---|---|
| `nation` | string, required | the nation heading | recorded |
| `maker` | string, required | the manufacturer heading | recorded |
| `role` | string, required | Role | names a role template in `rules.json` (`Cargo`, `Patrol`, `Battleship`, `Luxury Passenger`) |
| `size` | string, required | Size | names a size class: `Extra Small`, `Small`, `Average`, `Large` or `Extra Large` |
| `length_ft` | number, or `[low, high]` | Size, in feet | length; a range takes its middle |
| `engines` | whole number | Speed, "N Engines" | engine pod count, also the engine pool count |
| `engine_note` | string | Speed, the words after the count | recorded |
| `speed` | string | Speed, a band word | a speed band: `Slow`, `Average` or `Fast` |
| `mph` | number, or a string ending in `?` | Speed, a printed mph | top speed; a figure marked `?` is ignored |
| `lift_tons` | number, or a list | Lift | gas bags; where two tonnages are printed the larger is used |
| `armor` | string | Armor | an armor word from `rules.json`'s `armor_words` |
| `turrets` | list | Weapons | the turrets, below |
| `siege_guns` | object | Weapons, siege guns | the batteries, below |
| `gondolas` | whole number | Usable Space | recorded |
| `aircraft` | whole number | Usable Space, "N Aircraft" or "N Fighters" | adds to the reserve |
| `squadrons` | whole number | Usable Space, "N Squadron Hangar" | adds `squadron_aircraft` each to the reserve |
| `comfort` | string | Comfort | recorded |

A role line such as "Civil Heavy Cargo" is written as the role template it belongs to (`Cargo`); one
that names two roles, as "Military Frigate Carrier", takes the first military one (`Frigate`), and one whose
class prints no weapons takes the first that fits an unarmed hull ("Military Cargo Carrier" is `Cargo`). A
class whose journal prints "NA" for weapons has no `turrets` key. `nation` holds the career faction's
id where the nation is one (`Republic of Texas`, `german`), so `HullChoice` and traffic prefer the
class for that faction. An armor line that adds a strafing wire ("Yes, Straffing Wire") is written as
its armor word (`Yes`) with the wires in `shape.wires`. An unnumbered "heavy turret" is a gun turret of
the heaviest calibre, `.70`.

### Turrets

Each entry of `turrets` is one journal turret line and becomes `count` turrets, in list order:

| Key | Form | Meaning |
|---|---|---|
| `count` | whole number 1 to 99 | how many turrets the line lists |
| `kind` | `gun` or `flak` | a gun turret has a calibre; "rocket pods" and "AA Defence" are flak turrets |
| `place` | a `turret_places` entry | where the journal places it: `engine`, `outrigger`, `nose`, `tail`, `gondola`, `dorsal`, `pod`, `side` or `boom` |
| `calibre` | a `gun_weapons` key | a gun turret's calibre (`.50`); a flak turret takes none |
| `barrels` | 1 or 2 | a gun turret's barrels, 2 for the journal's "Double"; default 1; a flak turret takes none |
| `mount` | `top` or `ball` | how an `outrigger`, `tail`, `side` or `boom` turret is hung: on top of its gangway's platform, or as a ball turret in an open socket at the gangway's end or, for `side`, in a drum on the flank; default `top`, and any other place takes `top` alone |
| `part` | a kit design | the part the mount takes from the part kit (below), in place of the class default its kind, barrels and mount give |

A gun turret fires the weapon `gun_weapons` maps its calibre to, a flak turret fires `flak_weapon`.
Each turret is a pool of the class's turret hit points and goes quiet when its pool is spent. A double
turret fires from one muzzle between its barrels at half its gunner's refire window, the rate the original
gives a twin turret slot ([loadouts.md](loadouts.md), "Turrets"). The gunner is the chapter's AA gun entry
(`MSG_TUR_AAA`), whose `aagun**` pattern binds every turret's site; the rigger names the weapon and barrel
count on the site, and its range, scatter and refire window are that entry's.

**Firing arcs.** The entry authors no arcs, so the rigger names each mount's own on its site, the arcs the original's
zeppelin turrets take at the same places ([turrets.md](turrets.md)). Elevation is from the horizon, traverse from dead
ahead, astern at the tail:

| Place | Elevation | Traverse | The original's entry |
|---|---|---|---|
| `engine` | 10° down to 55° up | outboard, from 10° past dead ahead to 130° | `MSG_TUR_LEFT`, `MSG_TUR_RIGHT`, held off its own nacelle and propeller |
| `outrigger`, `pod`, `boom` | 30° down to 55° up | outboard, from 10° past dead ahead to 170° | `MSG_TUR_LEFT`, `MSG_TUR_RIGHT` |
| `side`, top | 30° down to 55° up | outboard, from dead ahead to dead astern | `MSG_TUR_LEFT`, `MSG_TUR_RIGHT`, held off the envelope |
| `side`, ball | the half outside the plane square to its socket's axis | all round its socket's axis | the same |
| a ball turret, `outrigger`, `tail` or `boom` | every way but a cone back into its mount, measured about its socket's axis: 56° half-angle for a single gun, 53.5° for a double | all round its socket's axis | none; the original has no ball turret |
| `nose`, `tail` | 22.5° down to 85° up | 90° to either side | `MSG_TUR_NOSE` |
| `dorsal` | 30° down to 60° up | all round | `MSG_TUR_TOP` |
| `gondola` | 60° down to 30° up | all round | `MSG_TUR_BELLY` |

Each placed part's lowest elevation is its clear elevation, the lowest its guns swing at every traverse with 0.3 m to
spare off its own base: a top turret's seat and collar, a ball's flange, pintle, bearing and socket base (`clear_pitch` in
the kit). It is 9° down for a single top gun, 9.5° for a double and 37° for a flak rack, so a top turret's elevation stops
at the higher of its row above and its part's. The generator sweeps each part's arc against its drawn base and refuses a
bake whose guns cross it (`check_clear`). A hull baked with no part kit keeps the table's rows, and a ball a 40° cone.
A turret holds its fire at a target outside its arcs, where the original's still fires up to 15° past an end stop. A ball
turret's arcs leave its own mount and the hull in its way; its gunner's sight line, which the hull blocks, keeps it from
firing through them. A ball turret keeps its line's gun and its pool.

**Where a mount lands.** The generator numbers gun turrets `turret<n>` and flak turrets `flak_turret<n>`,
each kind from 0 in the class file's order, and the rigger reads them back in the same order, so turret
`n` of a kind fires the `n`-th listed turret of that kind. Each place is filled in list order:

| Place | On the model |
|---|---|
| `engine` | in the deck of an engine pod's nacelle, behind its exhaust, one a pod: the first half of them on `leng1` on, the rest on `reng1` on, so fewer turrets than pods leave the last pods of both sides bare; more than the pods is refused |
| `outrigger` | on a platform at the end of a railed gangway off an engine pod's nacelle, out from its middle only as far as its guns' line of fire, swung as far inboard of dead astern as its arcs reach, passes 1 m outside the propeller's disc in the disc's plane (`outrigger_out`; 5.6 m for a single ball and 6.0 m for a double on a `medium` engine), one a pod on the pods each side after those carrying an `engine` turret, the first half of them on the port side, at 0.6 of the other mounts' size, after the Pandora's; more `engine` and `outrigger` turrets on a side than its pods is refused. A ball turret takes no platform: the gangway runs on to within 0.1 m of its socket's ring, and girder arms off the gangway's edges and underside hold the ring and ball out past its end, the upper pair a handhold, its axis outboard 0.4 m under the gangway's deck (`socket_base`'s bracket, `BRACKET_DECK`). The kit's drum and sponson bases stand off a platform instead |
| `pod` | in the deck of a gun pod of its own, starboard and port in turn, each pair at a station spread evenly from 30% to 70% of the length; refused where a pod would run into an engine's nacelle |
| `side` | on the envelope's flank, clear of any engine, starboard and port in turn, each pair at `shape.side`'s station and height, or at the waist at 0.10, 0.39, 0.60 and 0.81 of the length, where the original's hulls of four a side carry theirs, and other counts spread over the same run. A ball stands in a drum let into the canvas, its axis square to the envelope, so the hull curves away from its fire, and its barrels rest toward the bow; a top turret stands on a platform 4.7 m out, at the end of a short gangway, at 0.6 of the other mounts' size. Refused where its guns' sweep meets an engine, a gun pod or a siege gun, or its foot an engine's struts or condensers. It dies with its own pool or its gas bag, never with an engine |
| `boom` | at the end of a girder boom of its own off the envelope's flank, after the original's side turrets, at the same stations as a `side` turret's or `shape.boom`'s, its guns' pivot 15 m out. The boom is an outrigger's railed gangway on a slim girder as far as a king post at 0.6 of its length, with a truss on from there (`BOOM_KEEL`), and four stays hold the post to the envelope above, below, fore and aft (`boom_stays`), drawn and not solid. The turret stands or hangs as an `outrigger`'s, at 0.6 of the other mounts' size, and rests toward the bow. Refused as a `side` turret is, and where the boom or its guns stand in a siege gun's line of fire. It dies as a `side` turret does and leaves its boom |
| `nose` | on the bow's back at 4% of the length, or further aft where the back's slope has eased to 0.36, looking ahead; one at most |
| `tail` | as an outrigger's turned aft: a railed gangway leaves a doorway in a small plated housing on the stern cone, where the cone falls inside the housing's top 2.7 m over the axis, and runs aft along the axis to a platform, or for a ball to the outrigger's bracket with the socket's axis astern on the hull's axis, at 0.6 of the other mounts' size. The platform stands at least its radius past the stern's point and as near it as keeps the guns' sweep 1 m off every fin and rudder face within the arcs, and the turret's body 1 m off them everywhere (`tail_platform`): 2.7 to 3.9 m past the point on most tails, 19.7 m on Scimitar's and 21.4 m on Sealth's, whose fins run that far past the stern with their roots 2.4 to 2.9 m off the axis all the way, so no station nearer the point clears them. The stern closes on its own taper. One at most; refused on a class that also has a stern crane |
| `dorsal` | on the spine, spread evenly from 25% to 65% of the length, or at `shape.dorsal`'s stations |
| `gondola` | hanging under the gondolas' flat floors, dealt to each in turn and spread evenly along the floor left once each bay door, hangar bay and trapeze door or folded boom is kept 5.8 m clear of; refused on a hull with none or a car with no floor left |

A turret rests at the middle of its arcs: outboard on a flank, ahead elsewhere, astern at the tail. A gun turret's cupola is a glazed
ball on a steel ring that turns in the seat's collar: the ball, 2 m in radius about a point 1 m over the traverse
pivot, is lofted about the trunnion axis and framed in raised steel ribs round panes of glass, with a steel boss
over each trunnion and a dark slot 2.2 m wide that runs from the ring up its front and 15° past its crown. The guns
elevate in the slot. They stay in it from 17° down to straight up, and below 17° down they meet the seat's collar. The cupola's metal is bare steel under every livery, never the owner's painted
plate. A flak turret is a low drum holding a rack of six rockets. A ball turret is a gunner's armoured ball in an open
socket at the free end of its mount: a steel flange and a pintle 2 m out of the mount, a bearing on it carrying a fork
whose cheeks hold the trunnions and an open steel lip flaring round the ball's back toward the free end, which together
traverse about the socket's axis, and a plated ball 1.85 m in radius, its middle 2.4 m past the bearing, that elevates
whole about the trunnions, with a steel mantlet the guns pass through, a glazed port over it and two bolted bands round
it (`gunner_ball` and `socket_frame` in the kit, `GUNNER_BALL`, `GUNNER_PORT`, `SOCKET`). Its guns clear the lip and the
fork down to the cone it cannot fire into. A dead one leaves the whole ball burnt.

**The part kit.** Turrets and nacelles are parts, baked once for every class into `zeppelin_parts.glb.bin` on one atlas,
`zeppelin_parts_fit`, which the hull's compositor paints for the owner as it paints the hull's fittings
(`zeppelin.py --kit`). Each piece is a node `<part>__<piece>`, each mark `<part>__<mark>`, about the part's foot. A
part is named by its design and its size in hundredths: `gun1_top`, `gun2_top` and `flak_top` stand in a seat,
`gun1_ball` and `gun2_ball` in a socket, with `_bracket`, `_drum` or `_sponson` for the base an outrigger's socket
stands in (`socket_base`; bracket is the default, drum a side turret's), and `nacelle_<design>_<size>_<plain or seated>` is an engine's body
with its turret's seat, propeller, wreck, collision hull and loose pieces. `strut_steel`, `strut_girder` and `strut_plate` are one timber each, `condenser` one condenser panel,
and `walk_<engine size>_<turret design>` the gangway of an outrigger turret (`walk_hull_<turret design>` a side turret's, `walk_boom_<turret design>` a boom).

Everything an engine is made of is placed: its nacelle, its struts, each a timber stretched to its length, its condensers, and its box
in the `mid` stand-in. A class model keeps the seats of the turrets on its envelope, gondolas and gun pods. Its mounts file,
`<class>_mounts.json.bin`, lists for each part on a node the names its pieces and marks take, a turret's clear elevation and
`places`, each twelve numbers: the foot and the frame's three rows. Reading the model,
`GeneratedModels` places each piece at each place under today's names (`turret<n>`, `gun<n>`, `turret<n>_wreck`,
`col_turret<n>`, `leng<n>`, `leng<n>_prop`, `leng<n>_wreck`, `leng<n>_pod_wreck`, `leng<n>_loose<i>`, `leng<n>_hub`, `col_leng<n>`), so a nacelle's body joins its struts and a
dead part shows its kit wreck.

A change of a class's engine design, size, rows or engine, outrigger, side and boom turrets therefore writes its mounts file alone
(`-MountsOnly`, seconds) and leaves the hull's bake as it is. It is refused where the strafe wires, which are the hull's own, would move
clear of the new parts; then the class takes a bake. A part the kit does not hold yet is named, and `-Kit` bakes the kit. Moved
engines also move their soot, which `-PaintOnly` draws. The class default is the kind's design, and a mount line's `part` names another.

**What a turret stands on.** Every turret stands in a seat: a steel ring collar round the turret's foot, 3.35 m in
radius and 0.25 m over the traverse pivot, on a plinth that fairs from the surface under it in to the collar. The plinth
is of what it stands on: the envelope's canvas, so the owner's paint runs onto it and it reads as the hull swelling up
to the turret, a gallery's canvas, a plain car's plate, a gun pod's plate or an engine
nacelle's steel. The plinth's foot reaches 0.3 m into that surface and each of its rings follows the surface under it,
so on a curve it neither floats nor sinks. A ring point that would stand less than 0.25 m over the surface, as where a
bow rises behind the seat, goes 0.3 m under it instead, and a band with all four corners under is left out, so no
plinth face lies along the skin it would flicker against. On the envelope (`nose`, `dorsal`) and under a gondola's floor the plinth
reaches out to 4.8 m, and further where the collar stands more than 2.5 m over the surface at the plinth's foot, 0.6 m
for each metre more, to at most 8.2 m, so down a steep bow it fairs in rather than standing as a skirt. On the envelope the
turret is raised only as far as leaves 0.2 m of the level collar over the canvas where it rises behind the seat, as on
a steep bow. An `engine` or `pod` turret's seat is set in a deck, and a top turret on an outrigger's or the tail's platform stands in one at the turret's size: the part's back flattens into a deck 0.3 m
under the pivot, and the collar stands out of it with next to no plinth. An engine nacelle with a turret widens behind its exhaust into
the deck and falls away under the seat's back to the propeller's hub; one without keeps its round cowl. A gun pod is a
plated body with no engine, 26 m long and 5.2 m in radius, round-nosed and closing to a point aft, its middle 60% of the
half-height under the waist and as far out as an engine's nacelle, on the same outrigger, with a collision hull of its own.

### Siege guns

`siege_guns` is `{ "sets": N, "calibre": "4in" }`, with an optional `guns`. A set is one battery on
each flank. A battery has `guns` guns, or `battery_guns` where the journal prints no number. The
battery's damage factor on the cannonball is `siege_damage_factor[calibre]`.

**Spread over the gas bags.** A battery's guns may stand together, 9 m apart about one station, or each at a station
of its own (`shape.batteries`' `at` as a list), each in a casemate of one gun. A torpedo (`wep_14`) bursts within
30 m of its target and harms everything whose surface lies inside that radius, so guns standing together die to one
torpedo. The generator refuses a class file that puts more of a flank's guns under one gas bag than spreading them
evenly over the bags needs. Stonewall stands each flank's three guns at stations 0.13, 0.47 and 0.80, one to a gas
bag, 177 m and more apart, and Kyritz its three at 0.3, 0.5 and 0.7, one to each of its middle bags. San Jacinto's
six guns a flank over five bags stand two to a bag at the six ports of its picture, 0.241 to 0.728, and Zodiac, Zephir and
River, whose pictures draw the same six, carry theirs there too. Sealth's two guns
stand at 0.225 and 0.565, under its first two bags and clear of its engines and its wire rings, and Legacy's three at
three of its picture's four ports, 0.346, 0.499 and 0.653. Paladin's six stand between its engines, 0.135 to
0.785, at most two to a bag. Each gun keeps its own door, its own pool and its place in the broadside's order, battery
1's guns bow first, and the battery's one deploy action opens every door of it wherever its guns stand.

**How a battery fights.** The batteries are the original's broadside, fed to its runtime
([mission-entities.md](mission-entities.md), "Broadside firing") through the hull's record, which the
rigger writes in the original's shape:

- `left_cannons` and `right_cannons` hold the guns `lbroad1` to `lbroad<n>` and `rbroad1` to `rbroad<n>`,
  battery 1's guns first. Each gun's deploy and retract both name its battery's one action,
  `deploy_lbattery<i>` or `deploy_rbattery<i>`, so the retract plays the deploy backward. The deploy
  runs 4 s: the doors swing open over the first 2.5 s and the guns run out from 1 s to 4 s, the
  original's door swing over a gun extension.
- `cannon_health` gives each gun a pool of 200, the original's figure on all its entries, with no
  damage stages; a dead gun leaves its port and drops out of the volley. Every gun binds the middle
  gas bag, a binding nothing reads on a class hull.
- `cannon_fire_delay` and `cannon_fire_range` are the borrowed route's, or 10 s and 3000 m (the
  original's multiplayer zeppelins) where it authors none.
- A round is the original's cannonball `wep_28`, fired with `siege_damage_factor` times its damage.
  The factor is the hull's own; every original hull's rounds keep the entry as read.

A broadside fires only once engaged and only at a resolved target. On a hull CSVM places itself (a career's, traffic,
`--zeppelin=`, the zeppelin lab) it fires at another zeppelin alone, the user's rule
(`ZeppelinRuntime.BroadsideSparesAircraft`): at a plane in its arc it runs its guns out, where they can be shot, and holds
its fire. The original's missions never engage one on a plane either. An assault's hull, hostile traffic and a
`--zeppelin=` hull are engaged this way, aimed at `player`, since the record they borrow authors no `targets`.

### `shape`

What the model generator (`CSVM/data/generated_models/zeppelin.py`) needs and the journal does not print.
The C# reader reads `hooks`, the count of `hangars`, `wires` and each mask's `name` and `owners` alone; the generator refuses an unknown or missing key or a malformed value, naming
the file and the key (`chicago.json shape.fins: unknown fin form ...`). A class with an empty `shape` has no
model. A station is a share of the hull's length, 0 at the bow and 1 at the stern. Every key is required
except an area's `above` and `below`, a mask's `gallery` and `owners` (and its `name` where it stands alone), a gondola's `decks` and `form`, an engine row's `size`, `dorsal`, `side`, `nose`, `hooks`, `bay_doors`, `hangars` and `wires`, and
`batteries` on a class with no siege guns.

| Key | Form | Meaning |
|---|---|---|
| `beam`, `height` | metres | the envelope's greatest width and height, at the journal's size as every metre here (`journal_scale`) |
| `bow` | share of the length | the bow's taper; a short bow is a blunt one |
| `nose` | `round`, `fair` or `pointed` | the bow's form: over the bow the radius is (1 − u²)^e, u the way from the shoulder to the tip; `round` is an ellipse (e 0.5), `fair` a lean bow with a small round tip (0.75), `pointed` a bow whose sides meet at an angle (1); default `round` |
| `stern`, `stern_power`, `stern_tip` | share, exponent, share of the radius | the stern's taper: over the last `stern` of the length the radius falls as 1 − u^`stern_power` to `stern_tip` (0 for a point) |
| `fins` | a fin form, below | the class's one tail, written as the node `fins` |
| `gondolas` | list of `{from, to, width, height, decks, form, loads}` | a car under the envelope from station `from` to `to`, metres wide and tall, its top at the envelope's lowest point over its length; `form` is a plain car's form, or `freight` or `tiered`, below; `loads` stand on a freight deck; with `decks` it is a gallery, below, and takes no `form`; the cars, a gallery counting once per deck, must number the journal's `gondolas` where printed |
| `engine_rows` | list of `{from, to, count, height, size}` | `count` pods a side spaced evenly from station `from` to `to`, at `height` × half the envelope's height (negative below the waist); the counts of a side add up to half the class's engines; `size` is the row's engine size, below, default `large` |
| `batteries` | list of `{at, height}` | one entry per battery a flank, mirrored to both: its middle gun's station, or a list of a station for each gun, and its ports' `height` × half the envelope's height; the count must equal the journal's `sets`, and no gas bag may hold more of a flank's guns than an even spread puts under it |
| `logo` | `{at, half, above}` | the flank logo's station, half its side in metres, and degrees above the waist |
| `masks` | `nation`, `corporation`, `security`, `pirate` | each owner kind's paint jobs: one mask, or a list of named masks, below |
| `masts` | list of `{at, on}` | a raked mast of canvas in the hull's paint at each station, on the `spine` over a low deckhouse or on the `keel`; default none |
| `hooks` | list of `{kind, at, flank}` | the hooks a plane boards on, below; default none |
| `bay_doors` | list of stations | a cargo bay in the floor of the plain car at each station, its two leaves shut as built; default none |
| `hangars` | list of `{at}` | the hangar bays a plane launches from, below; default none |
| `wires` | `true` or `false` | the class's hull stands with its strafe wires, below; default `false` |
| `dorsal` | list of stations | where each `dorsal` turret stands, in the class file's order; default the even spread of "Where a mount lands" |
| `side` | list of `{at, height}` | where each pair of `side` turrets stands, one entry a pair in the class file's order: its station and its `height` × half the envelope's height there (-0.8 to 0.8, negative below the waist); default the stations of "Where a mount lands" |
| `boom` | list of `{at, height}` | the same for each pair of `boom` turrets |
| `canvas` | `strips`, `taped`, `patched` or `ribbed` | how the canvas looks, below |
| `engine` | `barrel`, `egg`, `radial`, `tandem` or `shaft` | the design of the class's engines, below |
| `seams` | `true` or `false` | a line runs round the hull between each two gas bags, as on Imperial and Kyritz; default `false` |

Gas bags, the engine count and the length come from the resolved class, not from `shape`: one section per
gas bag, cut evenly along the hull, and one pod per engine, split evenly port and starboard.

**Engine designs.** Every engine of a class takes the class's one `engine` design (`ENGINES` in the kit), and a class of one
maker takes that maker's, but for the warships whose engines stand inside the hull (`shaft`):

| Design | After | Look |
|---|---|---|
| `barrel` | the original's nacelle | a round cowl with exhaust stubs along its back and a radiator under it |
| `egg` | the Hindenburg's cars | a smooth egg of plate, its intake shuttered in the nose, a row of ports along each side |
| `radial` | an aeroplane's engine | a radial's cylinders bare in a ring cowl, a slim steel body behind |
| `tandem` | the R100's cars | a boat-shaped car with a flat roof and a propeller at each end |
| `shaft` | the USS Akron's | the engine is inside the hull and the propeller turns at the end of an outrigger, under a column of condenser panels on the flank |

A `barrel`, `egg` or `radial` nacelle has a deck a turret's seat can stand in. A tandem's two propellers are one node,
`<engine>_prop`, and `ZeppelinRigger` gives a propeller part deeper than `TandemDepth` a blur disc at each end.

**Engine sizes.** A row's `size` scales its nacelles, propellers, outriggers, wrecks and collision hulls, and a turret
in a nacelle's deck with its nacelle (`ENGINE_SIZES` in the kit). The original's nacelles run from 13.0 m by 3.8 m, on
most hulls, to 15.5 m by 7.4 m on the Pandora.

**An engine's death.** A dead engine takes the turret in its nacelle's deck, top or ball, with it half a second
later, as a dead gas bag takes its section. A turret on an outrigger platform beside the nacelle, on the flank or on a boom stays. The wreck
`<engine>_pod_wreck` is the nacelle with its cowling torn open where `TEARS` in the kit puts the blast: ribs, stringers and
the engine show, the edges stand out in tongues and the windows are broken. Soot baked into the atlas and its paint mask
blackens it round the fire and thins with the distance (`soot`), so the far end keeps the owner's paint. Its struts,
`<engine>_wreck`, are scorched face by face (`scorched`) and stay on the hull. The fire burns at the opening.

The pieces `<engine>_loose<n>`, hidden until then, fly off as it dies: each propeller, still turning, and each torn
plate, cut from the live nacelle on the same texels (`loose_parts`). They fall under gravity and come to rest on the
ground (`ZeppelinDebris`). The second explosion of its sounds shows as well, 5 s after the first, and the torn
nacelle then drops its nose 9° about its middle.

**What is solid.** An engine, a gondola, a gun pod, a mast and each outrigger's and the tail's gangway are solid as they are drawn, struts up to
the envelope included and windows and trim left out. A freight deck is its deck, its control car, its loads and its
A-frames' legs. A fin is solid without its rudder's slot, a turret without its guns and the same from every side, and a
crane's jib as a closed girder. A hangar bay's hull stands 0.5 m under its floor, so a shot at the shut door reaches it.

| `size` | Nacelle, length by width | Propeller | Middle off the envelope | Classes |
|---|---|---|---|---|
| `small` | 8.8 m by 3.1 m | 6.7 m | 6.3 m | Imperial |
| `medium` | 13.3 m by 4.1 m | 10.1 m | 9.5 m | Every other class |
| `large` | 15.7 m by 6.9 m | 11.8 m | 11.2 m | the cargo zeppelin, Hercules, Scimitar |

**A battery on the model.** Each battery is a mark `lbattery<i>` or `rbattery<i>` at its guns' middle. Each gun has its
own plated casemate `lbroad<n>_case` standing proud of the flank, with a port in it lined in light girder steel inside a
steel frame, so a gun run out reads against it. The game darkens the casemate to a dark plate as it loads (`CasemateTint` in `CargoHull`),
since the journal draws every port dark, and leaves the lining as baked. The guns stand 9 m apart along the hull so they join
into one, or one at each of the battery's stations. A dead gas bag takes the guns standing on it, each with its casemate
and door. Behind each port is a gun `lbroad<n>` with its hull `col_lbroad<n>`, and over it a door `lbroad<n>_door` hinged along its top. A gun's origin is
its muzzle, where its rounds leave; the deploy swings each door 100° up and out and runs each gun 3.6 m out. A door's
inside is bare light plate under any livery, so an open door shows apart from the flank.

**A plain car.** A gondola without `decks` is a plated car: a straight stretch with a flat floor and straight walls,
a row of windows down each wall from half to four fifths of its height, struts up to the envelope, and an end at
each side of the stretch. Its `form` chooses the ends:

| `form` | Ends |
|---|---|
| `box` (the default) | each end tapers over the lesser of 18% of the car's length and 2.5 times its height to a flat face, the nose to 45% of the width and 60% of the height, the tail to 55% and 65%; the window band carries on round the nose's slanted walls and across its face |
| `streamlined` | a nose over the lesser of 20% of the length and 2.2 times the height, rounded in plan, its keel rising to a short stem under the window band, which is glazed all the way round it with a mullion at each ring; a tail over the lesser of 30% and 4 times the height, drawn in to a thin edge as its keel sweeps up, its top rising onto the envelope where that rises; after the control cars of period airships |

**The bridge's nose.** The front gondola, the one nearest the bow, is glazed round its nose and down over its lower
curve almost to the floor, after the Macon's control car, so its crew looks down and ahead at a plane on the hook. On a
box car's nose and a freight deck's control car the tall panes run round both slanted walls and across the end from
0.1 of the height to the band's head, in a steel grid with a rail at the band's foot, and the taper's underside is glazed
over its forward 60%, leaning down and ahead (`macon_nose` in the kit, `MACON`). On a tiered car the lowest deck's
forward faces take the same tall panes. On a streamlined nose every face from the band down round the curve is glazed
over the nose's forward rings but the two either side of the keel, framed by a rail at each ring and a mullion along
each edge (`STREAM_CHIN`), and on a gallery's bow the faces from the wall down round the chamfers are glazed the same
way, the keel's two plated (`GALLERY_CHIN`). The cargo zeppelin's control car keeps its own lower row of windows.

The straight stretch is where a part mounts: a gondola turret, a bay door, a hangar bay and a side crane's wall door.
The generator refuses a bay door or a hangar bay that runs past it, as it refuses a floor or wall door that does, so
a longer end can leave a part without room, and the refusal names the part and the stretch.

**A freight deck.** A gondola of the form `freight` is a flat deck 1.2 m thick along its whole length, hung under the
envelope on cross-braced frames 20 m apart, so the space between stays open. A glazed control car 24 m long hangs under its
fore end. Its `loads` stand on the deck, each a `{kind, from, to}` stretch inside the gondola's own: `tanks` are cradled
cylinders 20 m long with pointed ends, as many as fit the stretch, in colours drawn from the class's seed; `shed` is a
plated freight house closed up to the envelope, open ahead, with a door in each wall. The first gondola turret hangs under
the control car and the rest along the deck aft of it. Any class file can carry one. Its collision hulls are the deck, the
car, each load and the frames' legs, so a plane can pass between the frames.

**A tiered gondola.** A gondola of the form `tiered` is a liner's passenger decks, as many as fit its height at about
3.6 m each. Each deck is rounded at both ends, shorter and narrower than the one over it, with a window row all the way
round and a white sill at its floor. A canvas fairing in the hull's paint closes the top deck to the envelope.

A trapeze stands under either form. Neither holds a hangar bay or a side crane, and the generator refuses one there. A
trapeze at a station under a shed stows into the shed behind a floor door in the deck, as over a gallery.

**A gallery.** A gondola with `decks`, a list of `[from, to]` stretches inside its own, is the kit's `gallery`: one
long car shaped like a keel boat, widest half way down and closing through two chamfers to a flat floor about half its
width. Its ends keep their top on the envelope: the bow narrows over its first eighth to an edge a quarter of its depth
deep, and the stern over its last fifth through a long curve to a thin edge, so both close on the hull (`GALLERY_BOW`
and `GALLERY_STERN`, the bow measured off the original's lower unit). Its body is canvas, so it takes the
owner's paint through the masks' `gallery` colour. Frames every 12 m across its body under the wall and a stringer along
each chamfer stand 0.06 m proud in the canvas a tone darker (`GALLERY_RIB`), so a new hull in one colour still shows its
structure. They run on round both ends, following the skin as it narrows, but not across the chin's glass. A wall stands along its upper flanks, from inside the envelope down a
fifth of its height and to that depth into the ends; over each deck the wall is plated with four floors of windows
painted on it, the first floor's frame standing on a painted 0.6 m steel sill along the foot (`GALLERY_FLOORS`,
`GALLERY_SILL`), the Workers' Voyage's four rows, fewer where the envelope comes lower,
with plain plate above them to the envelope, and elsewhere it is canvas. The windows are set from the original's textures (Evidence & limits), rounded where a frame takes part of the painted glass: a deck's wall holds rows of panes 1.5 m
wide at a 2.39 m pitch, 0.75 m of glass in a steel frame at a 1.83 m row pitch (`WINDOW`, `WINDOW_ROW`), after the
Workers' Voyage's gallery skin, each row a floor, with a steel band 0.3 m tall midway between each two floors
(`LEDGE`). As in the original, which paints them into `zep_russ_skin2`, they are a picture and not faces: the wall
wears `hull_gallery`, a skin one pane pitch wide holding the floors (`gallery_skin`), mapped in metres from the deck's
start so the panes keep their pitch, and the bake copies it into the class's near atlas like any other material; that atlas is 4096 texels
where it holds a painted gallery, so a pane stays a pane up close. The skin
stacks one copy for each count of floors, and each face of the wall takes the copy its height holds, so the envelope
never cuts a row. The floors count up from the wall's foot, which stands at one height on every ring, so they run
level while the wall's head follows the envelope. Where a deck holds the bow, the bow's wall is plated as the bridge, with a mullion at each ring, and
the deck's floors are painted on round it at the same heights, each face fitting a whole number of panes, as
they do round the stern's taper where a deck reaches it. The glazed
chin carries one row of the bow skin's glass on each face: 1 m tall (`BRIDGE`), in panes about 2.5 m wide
(`BRIDGE_PANE`). A front car's glazed nose, a streamlined car's band and a tiered bridge carry the same rows in panes,
at most two up any face (`BRIDGE_ROWS`) with a floor band 0.5 m proud between, and one on a nose's underside. A plain
or streamlined car's walls carry the band's floor of panes at the gallery's pane size and pitch, and under it as many
more at the bow skin's 2.2 m pitch as leave room for a floor band over the rail along the car's foot (`car_floors`): a
car taller than about 5.8 m shows two floors or more, as the pirate gondola does, and a lower one one. The cars' and
bridges' panes are drawn faces, each a frame and its glass. A bay door at a
station over the gallery sits in its floor; a trapeze or a hangar bay sits behind a floor door, below. Imperial's
gallery has two decks, the journal's two gondolas.

**A floor door.** A trapeze or a hangar bay over a gallery sits behind a door cut from the gallery's own floor
(`hull_door` in the kit): two leaves of the gallery's canvas, from the keel out to a hinge on the lower chamfer 16 m
apart, shut flush in the floor's shape and painted with it, each plated inside. A dark seam 0.3 m wide (`DOOR_LINE`)
runs round each leaf's outer face in the skin's own plane, so a shut door reads without standing proud, and keeps its
colour under any livery. Behind it the dark well `door_well` closes the opening. The leaves are `<part>_door_l` and
`<part>_door_r` on the hull's atlas, `<part>` the trapeze's crane or the bay. A door must lie in the gallery's full
section, and the generator refuses one that runs into an end. A plain car tall enough for a hangar bay's well holds
the bay behind a floor door the same way, its two plated leaves hinged at the car's walls (Chicago's `hangar0`). A side
crane's door in a car's wall is the same part over the wall's ring points: one plated leaf `<crane>_door_r` (or `_l`
on port) hinged at its foot, which swings out and down to lie level with the jib passing over it.

**Fin forms.** A form is drawn for the cargo zeppelin's hull and scaled to the class's half-length and
half-height. Each but `fins_h` and `fins_tri_y` is a cross of four fins.

| Form | Shape |
|---|---|
| `fins` | rounded |
| `fins_flat` | a long raked leading edge under a flat top |
| `fins_steep` | short and upright (Paladin) |
| `fins_long` | its rudder past the stern (Kyritz, Legacy, Machiavellie) |
| `fins_swept` | the rudder raked aft (Hercules) |
| `fins_arc` | a flat top over a rounded leading edge |
| `fins_raked` | large, raked hard, its tip trailing past the stern (Chicago) |
| `fins_low` | long and low, nearly rectangular, ending ahead of a pointed tail (Stonewall) |
| `fins_fish` | a fish tail: crescent lobes reaching out past the envelope, swept back to tips past the stern (Liberty) |
| `fins_vane` | a level top at the envelope's radius from the stern's shoulder on, the trailing edge raked out to a tip past the stern (San Jacinto, Zodiac, Zephir, River) |
| `fins_notch` | a trailing edge notched to two points past the stern (Altsoba) |
| `fins_box` | square slabs reaching far past the stern, the leading corner cut (Lorain, Cleveland, Scimitar) |
| `fins_round` | an upright leading edge and a flat top, the trailing edge one round curve past the stern (Sentinel) |
| `fins_flare` | a leading edge steep off the hull, round over a shoulder and nearly level to a sharp tip past the stern, over a hollow trailing edge; the tailplanes reach out 1.4 times as far as the upright fins (Stratoliner) |
| `fins_tri_y` | an inverted Y of three swept fins, one under the keel and two raised 30 degrees off the waist; the leading edge rises steeply off the hull, runs shallower across the middle and rakes back to a tip past the stern, through the original's outline (`TRI_Y`) (Imperial) |
| `fins_star` | a star of five vanes 72° apart, one on the spine; each a long blade whose leading edge rakes straight back from 0.7 of the hull's half-length to a tip past the stern, its trailing edge level past the stern, reaching out 1.65 times the half-height (Sealth) |
| `fins_h` | a tailplane each side with an end plate on its tip |

Every form but `fins_h` carries a rudder along each fin's trailing edge (`fin` in the kit): a panel of up to 18 m
chord, scaled with the hull, and at most half the fin's chord, so it narrows with the fin toward its tip and ends where
it would be under 1.5 m. Its hinge is one straight line whatever the trailing edge does, between the chord's places at
the panel's two ends, or where `HINGES` puts it on a form with a hollow trailing edge (`fins_fish`, `fins_tri_y`), with two
hinge straps across the slot on each face. It starts short of the root, and further out on a form in `RUDDER_FROM`, past the fin logo. It
is four tenths of the fin's thickness at its hinge and tapers to the trailing edge, so the fin's end stands as a step
round it, and a slot 0.25 m wide parts the two along the hinge and at both ends. The rudder and the slot are the fins'
canvas a tone darker (`hull_tape`), so the panel takes the fins' colour and reads by its shade. The rudders do not move.

A new form goes into `TAILS` in `zeppelin_kit.py` (with its span in `SPANS` where it is not the standard
one, and its fins' directions in `ARMS` where it is not a cross of four). The fin logo stands on the upper fin of a
cross or of a form in `ARMS` with a fin on the spine, and on the lower fin of one with a fin under the keel, ahead of the rudder (`LOGO_Z` moves it forward on a form whose rudder
reaches further forward). The cargo zeppelin's seed draws only from its own six forms, so a new
form never joins its roll.

**Masks.** A mask is one paint job: it gives each canvas texel an owner colour from 1 to 3, or 0 for bare canvas. An
owner kind holds one mask, or a list of masks with names of their own, each a paint job of the class. The generator bakes
a kind's first mask to `<class>_mask_<kind>.jpg.bin` and each further one to `<class>_mask_<kind>_<name>.jpg.bin`.

**A hull's paint files.** A hull has three atlases: its skin `<class>` (envelope, fins and stand-ins), its fixed parts
`<class>_near` (gondolas, turret seats, door leaves) and its frames `<class>_frame`. The frames are thousands of small pieces seen
only through a burnt section, so on the skin's sheet they would crowd it out. The skin and the fixed parts hold clean new canvas with its
shadows. The game lays pictures on the same UV over them as the hull is built: `<class>_lines.jpg.bin`, the canvas's look
(`canvas`, `seams`) as a brightness from black to white, on the skin alone; the paint job's mask, whose
red, green and blue are how much of each texel takes the owner's colours 1 to 3; and the wear map, below. The fixed parts' mask is
`<class>_near_mask_<kind>`. `<class>_canvas.jpg.bin` and `<class>_near_canvas.jpg.bin` mark in white which texels are canvas; the generator reads them, the game does not. `-PaintOnly`
([tooling.md](../tooling.md), "Zeppelin classes") draws the lines, their relief, the masks and the wear maps again off the written model, so a
change to `canvas`, `seams` or `masks` needs no bake. A bake lays the UV out anew, so a picture painted for one bake does not
fit the next.

**The canvas.** The cloth is stretched over girders that run from bow to stern (`canvas()` in the kit), so each strip between
two girders is one flat face and takes the light as one tone, with a step at each girder. Photographs of the rigid airships
show those steps on every ship, while how far the seams show differs. `canvas` picks one of four looks, each after such a photograph:

| `canvas` | After | Look | Classes |
|---|---|---|---|
| `strips` | the Hindenburg, the USS Akron | 36 clean strips, almost no seams | Chicago, Hercules, Paladin, Sealth, Sentinel, Stratoliner, Zodiac |
| `taped` | the Graf Zeppelin | 24 strips, thin dark tape over the girders and main frames with some runs faint, dope brushed on along the hull | Kyritz, Zephir |
| `patched` | the USS Los Angeles | 24 strips, panels of newer and older cloth, ragged strips of fresh dope along some girders | Cleveland, Lorain, Machiavellie, Ridgerunner, Scimitar, Stonewall, the cargo zeppelin |
| `ribbed` | the R100 | 18 strips, the cloth drawn in deeply between the girders, so each strip is dark under its upper girder and pale over its lower one | Altsoba, Echo, Imperial, Legacy, Liberty, River, San Jacinto |

One maker's hulls share a look. Which look a maker has is this project's choice, not something the journal states. A main frame stands at each ring girder a burnt section shows. The seams fade out where the girders draw
together at the bow and the stern. A fin has ribs along the hull every 4.5 m of its reach and posts across them every 9 m.
The strips' faces and dips are also the skin's normal map, `<class>_n.jpg.bin`, which the paint step writes over the bake's
flat one, so Enhanced graphics lights each strip.

**The hull's shade.** The game bakes a light into each corner of the skin and the fixed parts as the hull loads
(`CargoHull.KeelLight`), by how far the surface faces down: full to 30° under the waist, 175 of 255 at 60° and 71 at the keel, the values of the
original's Vostok (`vostokzep`, C1B). A fin's underside keeps at least 114, as that ship's does. Engines and
turrets carry none, since they may turn. Both graphics modes draw it, as they do the original's hulls.

| Key | Form | Meaning |
|---|---|---|
| `name` | one lower case word | the paint job's name, after the ship or operator its pattern is read from; required in a list, unique in it; it names the mask file and is what a save stores |
| `colours` | object of `"1"` to `"3"`, each three whole numbers 0 to 255 | owner colours the paint job fixes whoever wears it, sRGB; default none |
| `label` | text | what the zeppelin lab and the career's livery row show for the paint job, named after its pattern; default the name |
| `owners` | list of faction ids | the factions that always wear this paint job; default none |
| `base` | 0 to 3 | the colour under every area |
| `fins` | 0 to 3 | the fins' colour, over every area |
| `fin_edge` | 0 to 3 | the colour of a band 3.5 m deep along each fin's leading edge; without it the edge takes `fins` |
| `fin_areas` | list of `{colour, reach, stations}` | each painted over `fins` and over the ones before it, under `fin_edge`: the part of every fin between two shares of its reach, 0 at the hull's axis and 1 at the tip, and between two stations; either pair left out takes the whole |
| `gallery` | 0 to 3 | a gallery's body's colour, over every area; without it the body takes the areas like the envelope |
| `areas` | list of `{colour, stations, above, below}` or `{blocks, stations, above, below}` | each painted over the ones before it: the stretch from `stations[0]` to `stations[1]` between a lower edge `above` and an upper edge `below`, in degrees above the waist (−90 the keel, 90 the spine, the same on both flanks); each edge is a `[first, last]` pair running straight along the stretch, and defaults to the keel and the spine |

A sloped edge draws a sweep or a diagonal; equal pairs draw a stripe along the hull; an area without edges is
a band round it. Every edge is straight, as masked paint on a hull is. An area with `blocks` in place of `colour` is a block camouflage: `{colours, count, length, height}`
draws `count` rectangles inside the area's stations and between its edges' first values, each `length` long in
stations and `height` tall in degrees, both drawn from their `[least, most]` range, in the two `colours` in turn, each
over the ones before. The draws are seeded by the class, the mask and the area's place in the list, so a rebake paints
the same blocks. The pattern lives in the mask, the colours never do: the game tints colour 1, 2 and 3 with
the owning faction's colours. A turret seat's canvas plinth takes the colour of the canvas under it.

**Wear.** `<class>_wear.jpg.bin` and `<class>_near_wear.jpg.bin` hold how a hull ages (`wear()` in the kit): red the dirt, as soot
trailing aft of each engine, rain streaks down the flanks and a grimy belly; green how soon the paint goes, in flakes or a whole patched panel; blue how far the sun
bleaches it, most on the back. A hull has one of four states, 0 factory new, 1 in service, 2 worn and 3 run down, and
`CargoHull.Wears` gives the share of each that shows. Factory new reads no wear map. `CargoHull.Wear` draws the state from the owner's id and the
hull's node, the same on every peer and after a load: 0 or 1 for a nation, a security company or a corporation's passenger
class, 1 or 2 for a corporation's other classes, 2 or 3 for a pirate gang. The player's own zeppelin is always 1. The engines, turrets and other fittings look the same in every state.

**Which paint job a hull wears.** `CargoHull.PaintJob` picks among the jobs of the owner's kind: the one the caller
names, else the first that lists the owner among its `owners`, else one drawn from the owner's id and the hull's node
name, so every co-op peer and every load of a save paints a hull alike. The gang's own hull wears the job its save names
(`paint`, picked on the zeppelin page by pressing the worn livery's row again), else its owner's, else its kind's first,
and the sortie carries the name to a co-op guest. The logo is the livery's, or the stock decal or picture the gang chose for its own hull
(`Zeppelin.LogoOf`), which `CargoHull.Build` takes as its `logo` whatever the job. A job whose mask is missing falls back to the kind's first with one
warning, and the build logs the job it wears on its `painted as` line.

| Class | Kind | Paint jobs after the first | Picture | Always worn by |
|---|---|---|---|---|
| `echo` | nation | `legacy`: a belly in colour 2 rising from the ends to 28° under the waist amidships, fins 3 | Legacy | Republic of Texas |
| `echo` | pirate | `sanjacinto`: the whole hull in colour 2, fins 3 | San Jacinto | Black Swan |
| `chicago` | corporation | `schaumburg`: a stripe in colour 2 from 18° to 36° over the waist from the bow to the stern, sweeping down aft of 0.64 into a belly in colour 2, fins 2 | Schaumburg Freight | |
| `stonewall` | nation, pirate | `bullrun`: 220 blocks in colours 2 and 3 over colour 1, the caps and fins in colour 2 | Bull Run | Confederation of Dixie (nation) |
| `imperial` | nation, corporation | `caledonia`: the bare canvas, a waistband of ±4° in colour 2, the gallery 2, fins 2 | Caledonia | Empire State (nation) |
| `imperial` | nation, corporation | `worker`: a waistband of ±7° in colour 2, the gallery 3, fins 2 | Worker | Russian (nation) |
| `san_jacinto` | nation | `legacy`: the flanks under 35° below the waist in colour 2, fins 3 | Legacy | |
| `kyritz` | nation | `doppelganger`: colour 2 over 6° above the waist, the band from 0.145 to 0.18 in colour 3, fins 2 | the journal's account of the Doppelganger's black and grey skin | |
| `sealth` | nation | `utah`: colour 2, colour 1 over 30° above the waist, a waistband of ±6° in colour 3, fins 1 | none; Utah flies the most exported Sealths | |
| `legacy` | nation | `yellowrose`: colour 1, colour 2 over 40° above the waist, the flanks under 50° below it in colour 3, fins 2 | none; the class's flagship | |
| `ridgerunner` | nation | `hellsheights`: colour 2 under the waist, colour 1 over 12° above it, a line of colour 3 between, fins 1 | none | |
| `ridgerunner` | pirate | `moonshine`: 130 blocks in colours 2 and 3 over colour 1, fins 3 | Ridgerunner | |
| `altsoba` | nation | `windwarriors`: the first job's toothed bands over colour 1, the nose and fins in colour 2 | Altsoba | |
| `paladin` | corporation | `flyinghangar`: colour 2 with two broad bands of colour 1, the first edged in colour 3, fins 1 | none | |
| `lorain` | corporation | `cleveland`: colour 1, the flanks under 20° below the waist in colour 3 with a line of colour 2 over them, fins 3 | none | |
| `cleveland` | corporation | `lakefreight`: colour 2, colour 1 over 30° above the waist with a line of colour 3 under it, a leaning band of colour 3, fins 3 | none | |
| `hercules` | corporation | `workhorse`: colour 1, the flanks under 30° below the waist and the nose in colour 2 with a line of colour 3, fins 2 | none | |
| `machiavellie` | nation | `curelom`: colour 1, the nose and a band in colour 2, the band edged in colour 3, fins 2 | none | |
| `machiavellie` | pirate | `prince`: two sweeps in colours 2 and 3 over colour 1, fins 3 | none | |
| `scimitar` | pirate | `cutlass`: the same two sweeps | none | |
| `sentinel` | nation | `lookout`: the bare canvas, the nose in colour 1, two bowed bands in colours 2 and 1, fins 1 | none | |
| `liberty` | nation | `appalachia`: colour 1, colour 2 under 20° below the waist, fins 2 | none; Appalachia flies six Libertys | |
| `zodiac` | corporation | `leo`: colour 1, the nose under 60° above the waist and the fins in colour 2, a waistband of ±3° in colour 3 | none | |
| `zephir` | nation | `keelline`: colour 1, colour 2 over 38° above the waist with a line of colour 3 under it, fins 2 | none | |
| `zephir` | pirate | `darkderby`: two sweeps in colours 2 and 3 over colour 1, fins 3 | none | |
| `river` | nation | `amur`: colour 1, the flanks under 35° below the waist in colour 2 with a line of colour 3 over them, fins 2 | none | |
| `cargo_hull` | corporation | `lorain`: colour 1, a band of colour 2 from 5° to 32° over the waist crossed by two bands of colour 1, three pinstripes of colour 3 | Lorain | |
| `cargo_hull` | pirate | `phoenix`: colour 1 over the waist, colour 3 under it, a line of colour 1 at the waist with a row of colour 1 teeth hanging from it every 48 m | Phoenix | |

San Jacinto's, Kyritz's, Sealth's, Legacy's, Liberty's and Stratoliner's first nation jobs follow their own pictures and are always worn
by their nations: `sanjacinto`, the whole hull in colour 1 and the fins 2 (Republic of Texas); `kyritz`, colour 1 with a
band round the hull from 0.145 to 0.18 in colour 2 holding a stripe of colour 3 from 0.155 to 0.17 under the logo, the
fins 1 (German); `tacoma`, colour 2 over colour 1 below 15° above the waist from 0.02 aft, so the nose stays colour 2,
the edge clean, the fins 2 (Pacifica); `bluebonnet`, colour 2 with the flanks under 50° below the waist in colour 3, the
fins 3 (Republic of Texas); `liberty`, the bare canvas with a waistband of ±16° in colour 1, the fins bare (Empire State); and `stratoliner`, the bare
canvas with three pointed stripes, the keel over the decks and the fins in colour 1, their leading edges bare, and the nose in colour 2 (British). Its `redline` job, for nations and corporations, draws the same stripes with
colour 1 fixed to red (168, 36, 30).

Zodiac's, Zephir's and River's first jobs follow their pictures too and are always worn by their makers' sides: `gemini`, the whole
hull in colour 1 and the fins 3 with a stripe of colour 2 along them (Hughes Aviation); `beowulf`, colour 1 with a band of colour 2 from 0.142 to
0.179 under the logo, two lines of colour 3 on it, and the fins 3 with the same band across them (German); and `volga`, colour 1 with the fins
2 edged in colour 3 (Russian). `beowulf` fixes its three colours to grey, red and pale grey, since the German livery's own are
all near black.
Paladin's first corporation job, colour 1 with the fins 2, is always worn by Blake Aviation, and Sentinel's first nation job, three bowed bands in
colour 2 over colour 1, by the Nation of Hollywood.

A band round the hull can lean or bow: an area's edges take values past ±90°, so a pair such as `[-90, 250]` draws an edge
that climbs the whole flank within a short stretch (Cleveland, Hercules, Sentinel).

The pictures are the journal's; a paint job takes only the placement of its bands and blocks, never their colours,
lettering or emblems.

### Hooks

Each entry of `shape.hooks` is one hook the generator builds from the shared kit (`zeppelin_kit.py`'s
`crane_<kind>`), in list order:

| Key | Form | Meaning |
|---|---|---|
| `kind` | a key of `rules.json`'s `hooks` | `trapeze`, `side` or `stern` |
| `at` | station | where the hook point hangs along the hull; a stern crane's lies past the stern, above 1 |
| `flank` | `starboard` or `port` | a side crane's flank, required on a side crane and refused on any other |

| Kind | On the model | Stowed |
|---|---|---|
| `trapeze` | a girder boom after the Pandora's hookup crane: three square lattice stages, each slimmer than the one above, down to a triangular hoop, hinged under a base plate on a girder scissor mount; the mount stands on the envelope's skin, or on the floor of a plain car under its station, with the hinge 3.5 m under it, the hook point 13.5 m under the skin or floor; over a gallery, the hinge is 11 m over the floor, behind a floor door from 4 m ahead of the hook to 26 m aft of it; a ladder climbs the boom's forward face and goes on from its hinge to a hatch standing open in the skin, the floor or the well's ceiling | folded aft under the mount, 90 degrees about its hinge, over 3 s; over a gallery, folded aft up into the well, and the door then shuts over 1.5 s |
| `trapeze` at a hangar bay's own station | the same boom, 13.5 m under the bay's opening, between two guide beams across it, its ladder leading into the hangar (Legacy, San Jacinto) | raised 14.3 m into the hull over 3 s, the bay's own leaves then shut over 1.5 s |
| `trapeze` at a bay door's station | the same boom through the bay door's opening, between guide beams across the car (Liberty) | raised 14.3 m into the hull over 3 s, the bay door's leaves then shut over 1.5 s, in the crane's action as well as `bay_doors` |
| `trapeze` under a freight deck's shed | as over a gallery, behind a door in the deck under the shed, its well rising into the shed (Lorain) | folded aft up into the shed, and the door then shuts over 1.5 s |
| `side` | a lattice jib out from a mast standing 2.5 m inside the wall of the plain car under its station, the jib's top 1.2 m under the car's roof, through a door in the wall; a hoist with a triangular hoop hangs from its tip, the hook point 11 m under its floor and out only as far as a hung plane of 13 m half-span (the Balmoral's, the widest airframe a player flies; Evidence & limits) keeps 2 m off the car's wall and off each engine, propeller disc and outrigger or pod turret's sweep on its flank within 13 m of the hook's height, from 13 m ahead of the hook aft (`side_out`): on Chicago and Liberty the car's wall binds, 15 m off it, since their engines and outriggers ride above that band, and the cargo zeppelin's hook stands 28 m out from its middle where the original's `cargozep2` hooks at 85.1 m; a rope ladder beside the cable leads up to a railed gangway in the jib, and that to a door in the well's back wall | the hoist reeled up to the tip over 1 s, the jib swung aft into the car, 90 degrees about the mast, over 4 s, and the door then shuts over 1.5 s |
| `stern` | a lattice boom out of the tail cone, the hook point 75 m aft of the boom's root; a ladder beside the cable leads to a platform and a railed gangway along the boom, and that to a doorway in a plated housing where it meets the cone. A hull whose spine fin reaches within 2 m of that doorway is refused | drawn 75 m forward into the hull, over 5 s |

The generator names the first hook of a kind `crane_<kind>` and the next `crane_<kind>1` and so on.
Each is a fixed base, its moving arm `crane_<kind>_arm` with the arm's hull `col_crane_<kind>_arm`, and the
mark `hookpoint_<kind>` at the hook. The action `crane_<kind>` swings the arm from deployed, as drawn, to
stowed. A side crane's hoist is the node `<crane>_hoist`, keyed in the same action. A crane behind a door keys the
door's leaves into the same action too: open while the arm moves, shut
once it has stowed (a trapeze in a hangar bay keys that bay's leaves), so a deploy opens the door before the arm comes out and a co-op guest replays both by the one
name. A built hull stands each crane stowed, deploys it when its objective opens (the prize strikes, the
hookup opens, a launch hangs a plane), and stows it once that objective ends. A side crane or a bay door needs a gondola under its station, and the generator
refuses one without, as it refuses an unknown kind. A side crane also needs a plain car, not a gallery, tall enough to
hold its jib, with its door inside the car's straight stretch. The C# reader refuses an unknown kind too, naming the
file and the key (`test.json shape.hooks[0].kind: names no hook kind "boom"`).

The leaves of each bay door are `bay_door<i>_l` and `bay_door<i>_r`, hinged at the bay's outer edges, and
the one action `bay_doors` opens them all 80 degrees over 2 s. Behind them the car's floor is open over the bay, 16 m long
and the car's width, into a dark well with walls on all four sides and a back up to 6 m over the floor, or 1 m under the
car's roof in a lower car, as a hangar bay's in a car. They stand open while a plane hangs on any of
the hull's hooks.

### Hangar bays

Each entry of `shape.hangars` is one hangar bay at station `at` (0 to 1), built from the kit's `hangar`. It sits
in the floor of the gondola under its station, or under the envelope's keel where no gondola is. The generator
refuses a station outside 0 to 1 and a bay on a class whose reserve is 0.

On the model the bay is `hangar<i>`, numbered from 0 in list order: a plated well hanging 3 m under its floor
with its hull `col_hangar<i>`, the burnt casing `hangar<i>_wreck`, the leaves `hangar<i>_door_l` and
`hangar<i>_door_r` hinged at the opening's outer edges, and the mark `hangar<i>_origin` 9 m under the opening.
The opening is 16 m wide and 22 m long, narrower in a gondola that cannot hold it. The action `open_hangar<i>`
swings both leaves 90 degrees down over 2.5 s. Over a gallery, or in a plain car more than 6.5 m tall, the bay sits
behind a floor door instead (`hangar_in`):
its leaves are the door's, its casing the dark well 6 m deep behind it, its hull standing 1.5 m under the floor so a
shot at the shut door reaches it, and its origin 9 m under the floor.

**How a bay launches.** The rigger gives each bay a pool at the class's engine hit points and writes one plane
generator per bay for the original's generator runtime ([enemy-generators.md](mission-entities/enemy-generators.md)):

| Key | Value |
|---|---|
| `node` | the hull's own node |
| `nets` | the borrowed route's net |
| `max_active` | the user's: 2 a bay for `--zeppelin=` |
| `wave_size`, `ind_period`, `wave_period` | 1, 2 s and 8 s, a launch every 10 s |
| `open_anim`, `close_anim` | `open_hangar<i>`, the close playing it backward |
| `origin`, `rotation` | `hangar<i>_origin`, `[-90, 0, 0]` |
| `min_altitude` | 100 m |
| `healthy` | `hangar<i>_healthy`, the node holding the bay's casing and hull, so a wrecked bay stops launching |

`capacity` stays 0. The hull's bays draw on one launch budget, credited once with the class's reserve when the
generators are built, and each launch from any bay spends one. No bay launches once it is spent. A
`--zeppelin=` hull's bays launch the owner's planes (its livery's Instant Action group, in turn) on the enemy
team, in their shipped skins.

### Strafe wires

Strafe wires are cables strung around the envelope that a plane strafing close alongside the hull flies into.
On the model they are one drawn node `wires`, holding every ring, and a hull `col_wire<i>` for each ring, which the
model reader builds into colliders under `wires` as it builds any part's `col_` hulls. A model without the nodes has
no wires.

**The rings.** The kit's `wires` strings the Pandora's ring, below, at each of the class's gas bag seams, each ring
standing square across the hull, in the plane across its long axis at its station. Its offsets off the envelope scale with the envelope's mean radius at the
seam over the Pandora's 38.8 m: five posts at 30°, 90°, 150°, 210° and 330° round from starboard toward the spine,
reaching 18.3 m out, and a flat cable 6.5 m and another 14.2 m out between each pair of neighbouring posts from 330°
over the spine to 210°, so the bottom stays open and nothing runs along the hull. A post is 0.5 m square and a cable
0.2 m wide along the hull and 0.12 m thick, all scaled with the ring. Each run's hull is its drawn bar, so a plane strikes a wire only where it
meets the drawn cable or post. A plane's contact sweep runs every second 1/60 s step and tests its motion against the
wire where it stands then, and a wire moves with its hull up to 1.52 m along it between sweeps (Liberty at 37.6 m/s,
turning and pitching at full rate). The player's airframe is metres deep along that motion, so a moving wire cannot
pass through it unseen. An AI plane sweeps a single ray, which strikes only a face it enters, so a wire coming
head-on would pass it between two sweeps however thick the wire's hull is. Its ray is therefore swept against the
hull's motion too ("Probes against a moving hull" below), and it strikes a wire it flies into on every sweep phase.

**Probes against a moving hull.** Where an AI plane's ray strikes nothing, a second ray asks about each hull that moved
since the plane's last sweep. It runs from where the plane then stood on the hull, carried to where that point of the
hull is now, to where the plane is now, and it meets that hull's bodies alone. So two sweeps join on the hull, turning
or sinking, and everything on it is covered: wires, turrets, gondolas, pods. A crane's arm swings on its hull and is
followed on its own. A battery's guns run out 3.6 m in 3 s, 4 cm a sweep, which is not followed, nor are the gas bags an
original hull drops as it breaks up. The poses are those the physics server holds, which the rays meet. A hull that has
not moved, one whose box, 4 m wider all round (`MovingHull.NearM`), the plane's path misses, and one that was put down
elsewhere add no ray: a step over 7.45 m (`TurretController.MaxPlatformSpeed` over 1/60 s) counts as put down. The first
sweep after a ram's grace spans the whole grace and is not swept this way. The decoded severity reads the plane's own
velocity alone, so a wire that comes on from beside or behind destroys the AI plane and stands unharmed itself.

**Where a ring stands.** The generator measures each ring against the hull's parts and strings it only where
every run stands at least 2 m clear of each: the fins (grown 3 m), each engine pod and its propeller disc (3 m), each
turret's guns over their traverse (8 m), the gondolas and a gallery (3 m), each crane, a side crane's swing and the
line a plane flies in on its hook, the trapeze's line under the keel, each hangar bay's launch path, each battery
gun's casemate and its 45° line of fire, the gun pods and the logos. A ring that fouls at its seam slides along the
hull, a metre at a time, fore and aft in turn, to the nearest station where it stands clear, at most a quarter of the
shorter neighbouring gas bag's length from the seam, so two rings never meet; a seam with no clear station within that
reach has no ring. A ring clear at its seam stays there. The build log names each seam, where its ring went, or that it
has none, and the three nearest parts.

| Model | Seams | Strung | Nearest part to a strung ring |
|---|---|---|---|
| `echo` | 0.5 | at the seam | the logos, 5.9 m |
| `chicago` | 0.25, 0.5, 0.75 | all at the seam | the struts of `leng2`, 16.2 m; the logos, 2.5 m; the struts of `leng7`, 2.3 m |
| `stonewall` | 0.25, 0.5, 0.75 | 0.25 slid 6 m forward, clear of an engine pod; 0.5 and 0.75 at the seam | `leng1_shell`, 2.9 m; the middle siege guns' line of fire, 8.3 m; the aft siege guns' line of fire, 16.3 m |
| `imperial` | eight | the first slid 18 m forward, clear of the nose turret; the third, fourth and fifth slid 1 to 9 m forward and the sixth and seventh 8 and 14 m aft, each clear of its engine pod (the second meets a logo and the last the fins within their reach) | `gun0`, 2.7 m; `leng3_prop`, 2.3 m; `leng4_prop`, 2.4 m; `leng5_prop`, 2.5 m; `leng6_prop`, 2.6 m; `leng8_prop`, 2.1 m |
| `san_jacinto` | 0.2, 0.4, 0.6, 0.8 | 0.2 at the seam; 0.4 slid 3 m aft and 0.6 slid 22 m forward, clear of the boom turrets (0.8 meets the fins and a boom turret within its reach) | the struts of `leng2`, 5.1 m; `gun2`, 2.9 m; `gun4`, 2.9 m |
| `kyritz` | 0.2, 0.4, 0.6, 0.8 | 0.4 and 0.6 at the seam; 0.2 slid 22 m aft, between its engine pods; 0.8 slid 6 m forward, clear of the fins | `leng1_prop`, 2.5 m; `leng5_shell`, 14.1 m; `leng8_prop`, 4.9 m; the fins, 2.0 m |
| `zodiac` | 0.2, 0.4, 0.6, 0.8 | 0.2 at the seam; 0.4 slid 2 m aft, clear of the boom turrets (0.6 meets a logo and a boom turret, and 0.8 the fins and a boom turret, within their reach) | the struts of `leng2`, 5.2 m; `gun2`, 2.1 m |
| `zephir` | 0.2, 0.4, 0.6, 0.8 | 0.4 slid 2 m aft and 0.6 slid 22 m forward, clear of the boom turrets (0.2 meets a logo and an engine pod, and 0.8 the fins and a boom turret, within their reach) | `gun2`, 2.1 m; `gun4`, 2.8 m |
| `river` | 0.2, 0.4, 0.6, 0.8 | 0.4 slid 2 m aft and 0.6 slid 22 m forward, clear of the boom turrets (0.2 meets a logo and an engine pod, and 0.8 the fins and a boom turret, within their reach) | `gun2`, 2.4 m; `gun4`, 2.5 m |
| `sealth` | 1/3, 2/3 | both at the seam | `leng2_prop`, 17.3 m; `leng5_prop`, 15.9 m |
| `legacy` | six | the first three slid 5 to 13 m along the hull, between its engine pods; the next two at the seam; the last meets the fins within its reach | `leng1_shell`, 2.1 m; `leng3_prop`, 2.6 m; `leng5_prop`, 3.0 m; `leng7_prop`, 4.3 m; `leng9_prop`, 11.6 m |
| `liberty` | 1/3, 2/3 | both at the seam | the second and fifth broadside guns' lines of fire, 8.5 m and 7.8 m |
| `ridgerunner` | 0.5 | at the seam | `leng3_shell`, 6.9 m |
| `altsoba` | 0.5 | slid 5 m forward, clear of a spine turret | `gun9`, 3.0 m |
| `paladin` | 0.2, 0.4, 0.6, 0.8 | slid 13 m forward, then 10 m, 7 m and 1 m aft, clear of the engines and the broadside's casemates | `leng1_shell`, 2.8 m; `lbroad3`'s line of fire, 2.4 m; `leng4_prop`, 2.9 m; `lbroad6`, 2.4 m |
| `lorain` | 0.25, 0.5, 0.75 | all at the seam | the gondola, 18.1 m from both of the first two, as it runs under both; the struts of `leng5`, 7.6 m |
| `stratoliner` | 0.2, 0.4, 0.6, 0.8 | the first three at the seam; 0.8 slid 20 m forward, clear of the spine mast | the keel mast, 34.9 m; `leng1_shell`, 18.1 m; `leng3_shell`, 18.1 m; the spine mast, 2.0 m |
| `cleveland` | five | the first four at the seam; the last slid 7 m forward, clear of an engine's struts | the struts of `leng1`, 3.3 m, and of `leng2`, 17.9 m; `gun0`, 21.4 m; the logos, 2.9 m; the struts of `leng4`, 2.3 m |
| `hercules` | 0.25, 0.5, 0.75 | 0.25 slid 9 m and 0.5 slid 14 m forward, each clear of an engine pod; 0.75 at the seam | `leng1_shell`, 2.3 m; `leng2_shell`, 2.5 m; the fins, 34.9 m |
| `machiavellie` | five | the first, second and fourth at the seam; the third slid 9 m aft, clear of a turret (the last meets the fins within its reach) | the fore gondola, 27.9 m; the struts of `leng2`, 15.5 m; `gun4`, 2.2 m; the struts of `leng5`, 6.5 m |
| `scimitar` | 0.5 | at the seam | `gun1`, 9.3 m |
| `sentinel` | 1/3, 2/3 | the first slid 11 m forward, clear of a spine turret; the second at the seam | `gun0`, 2.9 m; the struts of `leng3`, 6.1 m |
| `cargo_hull` | z −194, −64, 64, 194 | −194 at the seam; −64 slid 32 m forward, clear of the deck; 194 slid 1 m forward, clear of the fins (64 crosses the deck within its reach) | `gun0`, 32.4 m; the deck, 2.6 m; the fins, 2.8 m |

A built hull shows `wires` where its class's `shape.wires` is `true` (Kyritz, Sealth) and its owner strings them, or where
the caller asks for them, as the career does for the gang's own hull when the save has bought them ([career-mode.md](../career-mode.md)). Otherwise
the node is hidden, and a hidden subtree's colliders are disabled, so the wires neither draw nor stop a plane. The owner's draw is per owner and hull, on the career dice
(`CargoHull.Strung`): a pirate's, nation's or security company's hull strings them seven times in ten, a corporation's
or any liner's two in ten, and a hull with no owner always. Asked for on a model without the nodes, the build logs one line and strings nothing. A plane that strikes a wire collides
as it does with the hull's own colliders. The wires carry no pool and no damage rule, and they fall with the hull until its back breaks, which hides them.

The original's only wired hull is the Pandora (`piratezep`), whose nodes `battlement1`, `battlement2`, `battlement3`
and `battlement5` hang under its gas bags and are polygon-tested like any hull part; no script, record or pool names
them. Each is a ring at a gas bag seam, four along the hull: five posts out from the envelope's top and sides, and
two rings of four cables between them, about 6.5 m and 14 m off the envelope, open across the bottom.

### Sounds

A class hull plays the original's zeppelin sounds, named by their ids in the original's sound table and read
from the installed game like every original sound. A session prewarms them all, since the hull is built after
the sound archive closes.

| Event | Sound | Where |
|---|---|---|
| Engine running | `snd_zepengine`, looped, from the hull's build as the original's `OnStartup` propeller definitions start it | each engine's `<engine>_prop`, at its hub; the death that hides the propeller silences it |
| Engine shot dead | `zep_engine_boom`'s sounds twice, at the death and 5 s later: `air_mixed_exp_sg` at once and 0.15 s later, one of `snd_metalbend1` to `4` at 1 s | the engine's effect origin |
| Turret shot dead | a nose gun's death: `air_mixed_exp_sg` at 0.1 s and 0.35 s | the turret's wreck |
| Part struck by a round | a rip on a gas bag and a clank on any other part, or a dull knock where the round cost it nothing, over the round's own thud ([sounds.md](sounds.md#hits-on-a-zeppelin)) | where the round struck |
| Gas bag shot dead | one of `snd_gasbagexp1` to `4`, and `snd_fire1` looped until the bag's death definition ends with its burn | the bag's effect origin |
| Hull falling | `snd_zepfall1`, repeated until the fall ends: the hull meets the ground, or the wreck is switched off | the hull's node |
| Back breaking | one of `snd_metalbend1` to `4` | the joint that breaks |
| Hull grounding | once, at the frame the hull first meets the surface: `zeppelin_crash` on land, `snd_exp_water_a` on water; the fall's loop stops in the same frame | the hull's node at that frame |

The deaths' sounds are `SOUND` and `SOUND_NODE` events in the parts' generated definitions, picked from a
list through the original's ladder of equal `RANDOM_WEIGHT`s. Where this differs from the original:

- The original's port gas bags play `fire1`, which no sound defines, so only its starboard bags burn audibly.
  Every class gas bag plays `snd_fire1`.
- `snd_zepfall1` is not a looped sound, and the one original hull that plays it plays it once. A class hull
  repeats it for as long as it falls.
- The original plays a death's sounds alongside its effects in a definition of their own (`zep_engine_boom`); a
  class part plays them in its death sequence after its bursts, so a sound due before the bursts are past
  (an engine's second explosion, due at 0.15 s) plays when they are, 0.3 s into an engine's death.
- A battery gun and a hangar bay play no sound at their deaths.
- The original has no sound for a hull meeting the ground. `zeppelin_crash` is the one sound the repository ships:
  a Creative Commons 0 recording at `CSVM/data/sounds/zeppelin_crash.mp3.bin`, credited in the `credits.txt`
  beside it, decoded as MP3 and played on `snd_zepfall1`'s definition (bus, range, level). A hull that falls into
  the sea plays `snd_exp_water_a`, the original's sound for a plane's water crash; the keel probe's hit answers
  water by the surface id a crash reads. A hull with no ground probe falls for 45 s, is switched off and plays
  neither.

### A hull's death

A class hull dies in a fall of our own (`ZeppelinWreck`, and `ZeppelinRuntime.Ignite`); an original hull keeps its
decoded one. Every number is a TUNE by eye.

1. The fire runs from the gas bag that killed the hull to both ends, one bag every 1.8 s. Each bag dies as one shot dead
   does, with its fireballs, its section's engines and guns and the turrets under the gallery. Its canvas burns off from
   the side the fire comes from, a logo painted on it too, and leaves the girders glowing until they cool, 14 s later.
2. The hull tips toward the end that lost its gas bags, 0.5 rad at the steepest, and falls up to 22 m/s.
3. After 7 s, or as it strikes, the back breaks at the joint between two sections nearest the middle, drawn toward the
   last bag shot. What runs the hull's whole length is cut there and both halves droop.
4. The first end to meet the surface sets off five explosions along the hull, with dust and lasting fires on land, or
   spray and steam on water. The halves then lie down along the ground, and the burning wreck stays.

The fall comes from the hull and the clock alone, so every peer of a session sees the same one.

### `route_motion`

A hull flies a chapter route borrowed from a mission's zeppelin record. With `route_motion` `true` it
keeps that record's `max_speed`, `max_accel`, `max_rate_yaw` and `max_rate_pitch`, and the class's
resolved top speed, acceleration, turn and climb limits are not used. With it absent or `false` the
class's own replace them. Any other value is refused.

### `overrides`

Any resolved number, keyed by the record's field name in snake case: `length_m`, `max_speed`,
`gas_bags`, `engines`, `bag_hp`, `engine_hp`, `turret_hp`, `batteries_per_flank`, `battery_guns`,
`battery_damage_factor`, `reserve`, `max_accel`, `max_rate_yaw_deg`, `max_rate_pitch_deg`
and `price`. A count must be a whole number. An override is for a fact a derivation cannot express; the cargo
hull's `length_m` is the original hull's own 666 m, which `journal_scale` does not enlarge. The armed classes with `shaft`
engines (Machiavellie, River, San Jacinto, Scimitar, Sentinel, Zephir, Zodiac) set `engine_hp` to about one and a half times the derived value, since a shaft engine
stands inside the hull behind its armor and only its propeller leg hangs outside. A hangar bay has `engine_hp` too, so theirs
are as much tougher. The classes whose journal prints no
lift set `gas_bags`. Imperial's `gas_bags` 9 is the original hull's count, where its 420 tons derive 7. Its bags
keep the unarmored 120 hit points each, so the hull holds 1080 in its bags instead of 840 and dies once five are burnt
instead of four. `price` has no derivation: the shipyard's price
in dollars, before the career's cost scale, where it is not the size class's. Legacy sets 120000, under the Large
Stonewall's 150000, since an Extra Large hull at 250000 would cost more than the stronger Stonewall.

### `rules.json`

Every key is required, and an unknown key is refused.

| Key | Meaning |
|---|---|
| `speed_bands` | top speed in m/s per band, the band's upper mph converted: Slow 18, Average 27, Fast 34 |
| `mph_to_mps`, `feet_to_m` | 0.44704 and 0.3048 |
| `journal_scale` | 1.32: how much larger than its journal figure a hull is built. The original builds the Pandora, a Liberty, 556 m long against the journal's 420 to 427, and the Workers Voyage, an Imperial, 740 m against 561. The generator applies it to the length and to the shape's metres (`beam`, `height`, a gondola's `width` and `height`, the logo's `half`); engines, turrets, cranes and bays keep their size |
| `tons_per_gas_bag` | 60 tons of lift per gas bag |
| `gas_bag_round_up_from` | the fraction of a gas bag's tonnage past which a part bag counts as a whole one |
| `armor_words` | journal armor word to armor grade; `null` records the word with no effect ("Hardened Prow", "Strafing Wire") |
| `base_hp` | `bag`, `engine` and `turret` hit points before the armor factor: the cargo zeppelin's 120, 70 and 60 |
| `armor_hp_factor` | the hit-point factor per armor grade (`none`, `light`, `average`, `heavy`) |
| `penetration_tiers` | weapon id to penetration tier 0 to 3 |
| `gun_weapons` | gun calibre to the weapon id a gun turret fires |
| `flak_weapon` | the weapon id a flak turret fires |
| `turret_places` | the places a turret may be listed at: `engine`, `outrigger`, `nose`, `tail`, `gondola`, `dorsal`, `pod`, `side`, `boom` |
| `siege_damage_factor` | siege gun calibre to the cannonball's damage factor, 4in being 1 and the others in proportion to their bore (2in 0.5, 5in 1.25, 6in 1.5, 7in 1.75) |
| `battery_guns` | guns in a battery where none is printed, 3 |
| `squadron_aircraft` | aircraft in a squadron, 18 |
| `size_classes` | per size class, `max_rate_yaw_deg` (°/s) and `max_accel` (m/s²) |
| `lift_bands` | per lift band (`Low`, `Average`, `High`), the climb limit as `max_rate_pitch_deg` (°/s) |
| `roles` | per role, a template of `speed` (band), `lift` (lift band) and `armor` (grade); each optional |
| `hooks` | per hook kind, its approach: `offset`, `from`, `start_m` and `radius_m`, below |

A hook kind's approach is measured from its hook point, deployed. `offset` ([x, y, z] metres) is where the
boarding's hook-on volume hangs, `Boarding.Approach`, C4's `cg_initiate_hookup` half cone on
`cg_manual_hook`, 2.7 m over the original's side crane hook point. `from` ([x, y, z], the hull's frame,
+z astern) is the direction a plane comes from. The approach is the cylinder of `radius_m` from the offset
out along `from` to `start_m`; a plane inside it deploys the crane, and a crane takes a plane only once it
stands deployed. The game and the generator read the same table, whose first values are:

| Kind | `offset` | `from` | `start_m` | `radius_m` |
|---|---|---|---|---|
| `trapeze` | [0, 2.7, 0] | [0, −0.3, 1] | 450 | 80 |
| `side` | [0, 2.7, 0] | [0, 0, 1] | 700 | 120 |
| `stern` | [0, 2.7, 0] | [0, 0, 1] | 560 | 120 |

Each `start_m` is at least the crane's swing time at 98 m/s, the top of the boarding speed band, so the crane
stands out before the fastest plane it takes arrives. The swings take 6.5 s (side), 5 s (stern), and 3 s (trapeze)
or 4.5 s where the trapeze hangs behind doors.

The penetration tiers are: 0 for the .30 and .40 calibre guns, 1 for .50 and .60, 2 for .70 and
the armor-piercing rocket (`wep_05`), 3 for the aerial torpedo (`wep_14`) and the cannonball
(`wep_28`). Each calibre's player rounds (`wep_30` to `wep_73`), base gun (`wep_00` to `wep_03`)
and AI gun (`wep_130` to `wep_170`) are listed ([weapons.md](weapons.md)). A gun turret fires the
AI gun of its calibre, `wep_130` to `wep_170`, the tier the original's turrets mostly fire
([turrets.md](turrets.md), "Weapons"). A flak turret fires the AA flak rocket `wep_27`.

A role template takes one value per stat from the journal's role list; where the journal prints a
range ("Slow - Average") it takes the lower end. The journal's role words map onto the rules'
words as follows. For speed, Low is `Slow`, Med and Average are `Average`, and High, Fast and Fastest
are `Fast`. For lift, Low is `Low`, Med and Average are `Average`, and High is `High`. For armor, Low
is `light`, Med and Average are `average`, and High and Heavy are `heavy`.

### Armor by function

A class's armor follows what it is for. Where the journal's own word or the role's template gives another grade, the class
file's `armor` sets it, so that key is not always the journal's print.

| Grade | Function | Classes |
|---|---|---|
| `none` | civilian, printed "NA" | Chicago, Imperial |
| `light` | freighters and liners | the cargo zeppelin, Hercules, Lorain, Stratoliner |
| `average` | patrol ships, frigates and destroyers; freighters armed as warships or printed as armored; a carrier printed "Yes" | Altsoba, Echo, Ridgerunner, Scimitar, Sentinel, San Jacinto, Sealth, Zodiac, Kyritz, Liberty, Cleveland, River |
| `heavy` | battleships and the heavy carrier | Legacy, Machiavellie, Stonewall, Zephir, Paladin |

The journal prints no armor for Liberty, Scimitar, Sentinel, Paladin, Zodiac and Zephir, and "Yes" for Legacy.

### The cargo zeppelin

`cargo_hull.json` is the career's own cargo airship, the model `cargo_hull.py` builds; it is not a
journal class. Its `journal` block holds that hull's own figures in the journal's form (2185 ft, 8
engines, 300 tons of lift for 5 gas bags, two dorsal and two gondola turrets). It sets
`route_motion`, so it flies the borrowed route's speed and limits. Its `shape` holds `masks`, which names its paint
jobs and nothing more, since `cargo_hull.py` draws each in code (`LAYOUTS`, a layout by its mask's suffix), and `hooks`, the three
cranes its own script builds, of which a seed shows one: a starboard side crane at 0.5695, the trapeze at
0.5 and the stern crane at 1.0631. A seed never draws the stern crane with the `fins_long` tail, whose upper fin would
stand in the crane's doorway. Its role
sets its armor, light. Its `overrides` set its length. Under the envelope hangs a freight deck (above) with goods
on it (`LOTS`: crates, pipes, tarpaulins, lorries, goods vans, timber, drums) and a closed room aft, which holds the side crane behind its door. The control car hangs ahead of the deck, on a walkway. Its turrets fire the chapter's AA gun
(`MSG_TUR_AAA`'s `wep_27`) at that entry's rate, since its build asks the rigger for chapter guns, so
their calibre and barrels are recorded only. Since they fire flak, the model draws them as flak turrets under their gun
turret nodes `turret0` to `turret3`.

## Reader rules and edge cases

### Resolution

| Number | Rule |
|---|---|
| length | `length_ft` × `feet_to_m` × `journal_scale` |
| top speed | `mph` × `mph_to_mps`, else the band of `speed`, else the role's speed band |
| gas bags | ⌊ lift / `tons_per_gas_bag` + 1 − `gas_bag_round_up_from` ⌋ |
| armor grade | the grade of `armor`, else the role's armor (also when the word has no effect) |
| hit points | `base_hp` × `armor_hp_factor[grade]`, for bag, engine and turret |
| batteries | `sets` per flank, `guns` or `battery_guns` each, factor from `siege_damage_factor`; none without `siege_guns` |
| reserve | `aircraft` + `squadrons` × `squadron_aircraft` |
| turn, acceleration | the size class's `max_rate_yaw_deg` and `max_accel` |
| climb | the role's lift band's `max_rate_pitch_deg` |

Then each `overrides` entry replaces its number.

### Refusals

The reader throws, naming the file and the key (`echo.json journal.armor: ...`), on:

- an unknown key at the top level, in `journal`, in a turret or siege gun entry, or in `overrides`;
- a `route_motion` or a `shape.wires` that is neither `true` nor `false`;
- a role, size class, armor word, speed band, turret kind, turret place, calibre or hook kind that
  `rules.json` does not name;
- a hook kind's approach whose `from` is no direction;
- a malformed value (a string where a number belongs, a count out of range);
- a number neither the class, its role template nor an override resolves (no `lift_tons` leaves
  `gas_bags` unresolved), and an armor grade neither the class nor its role resolves.

## Evidence & limits

- The windows' scale is read off the Workers' Voyage (C5's `workersvoyagezep`, its model `underneath/windows`, gamez
  model 2738) and its textures in `extracted/C5/rtexture14/`. Its gallery wall polygon from z −132.2 to −200.8
  (68.6 m) runs u 0.512 to 7.707 (7.195 tiles) and from y −23.8 to −36.7 (12.9 m) runs v 0.809 to 2.160 (1.351 tiles),
  so one tile of `zep_russ_skin2` (128 × 128 px) covers 9.53 × 9.55 m, 0.0745 m a texel. Taking texels under 0.55 of
  the tile's mean luminance as glass, it holds four rows at texels 23–33, 47–57, 72–82 and 96–106 down the tile:
  11 texels (0.82 m, the glass with its dark inner frame) at a 24.3 texel pitch (1.81 m). Across, its second row
  holds four panes of 21 to 23 texels (1.57 to 1.71 m), four to the tile (2.39 m apart); the first holds eight of 7
  to 8 texels, the third two of 51 and the fourth one band. The bow's polygons 25 to 27 wear `zep_russ_skin3`
  (64 × 128 px) from y −31.1 to −36.1 (5.0 m) over v 0.605 to 0.98, 13.3 m a tile tall and 0.104 m a texel; that
  stretch of the tile (texels 77 to 128) holds two of its rows of glass, texels 89–95 and 110–118 (0.73 and 0.94 m),
  at its 22 texel pitch (2.29 m), in panes 15 to 16 texels across (about 2.5 m at 10.5 m a tile). The Black Swan's
  control car (`zepwindow1`) shows panes about 0.88 × 0.75 m at a 1 m pitch.
- The floors are read off the pirate zeppelin's gondola (C1's `piratezep`, the windowed car under its bow from z −105
  to −75). It has two floors of windows, each one tile of `piratezep_cab01` (64 × 64 px) tall: the upper from y −38.34
  to −41.04 (2.70 m), the lower from −41.04 to −43.29 (2.25 m), its wall stepped 0.51 m in at the floor between
  (x 5.70 to 5.19). Along it a tile covers 2.96 m (eight tiles over 23.66 m), and the tile's window, glass with its
  frame, is texels 17–47 across and 17–31 down: 1.43 m wide and 0.53 to 0.63 m tall, one a tile.
- The side crane's span is the widest airframe a player flies, measured off `extracted/planes/` from each
  `player_<plane>` node's meshes with the destroyed, shadow, cockpit and wingtip flare and propeller nodes left out:
  the Balmoral's half-span 13.00 m (13.50 m to its flares, which are light sprites), then the Firebrand's 9.46 m and
  the Warhawk's 9.23 m; the Kestrel 7.37, the Peacemaker 7.21, the Hellhound (`player_avenger`) 7.13, the Brigand
  5.94, the Bloodhawk 5.80, the Fury and the Devastator (`player_pfighter`) 5.46 and the Hoplite (`player_autogyro`)
  2.82 m.
- The reader is `Mech3/Files/ZeppelinClass.cs` and `Mech3/Files/ZeppelinRules.cs`, covered by
  `CSVM.Tests/ZeppelinClassTests.cs`: every shipped class resolves, one test per derivation uses the
  journal's own figure, and each refusal is checked.
- The weapon ids are read from the install's `weapons.zrd` ([weapons.md](weapons.md)): every
  calibre the journal prints from .30 to .70 has its own gun.
- The hit-point factors, the size class and lift band limits and `gas_bag_round_up_from` are first
  values for tuning, not figures from the journal. So are the hook approaches' `start_m`, `radius_m` and
  `from`, and the swings' angles and times.
- `CSVM.Tests/ZeppelinModelTests.cs` reads each class model that has a `shape` and checks it holds exactly
  the sections, engine pods and turrets of each kind the class resolves to, with each engine mount on its pod,
  and the hooks it lists, each hook point at its station. A `shape` is read from the journal's picture of the
  class for its silhouette and where the paint bands sit; its colours, lettering and logo are not copied.
  San Jacinto's and Kyritz's are measured off their journal side views: the length to diameter, the bow and the stern's
  taper, the cars' stations, the engines' rows and San Jacinto's six gun ports a flank. San Jacinto's ten engines, its fins and
  Imperial's eight light turrets are read off the journal's drawings too. Kyritz's picture draws its fins
  out to the envelope's radius from where the stern starts to taper, longer than `fins_long`'s; its engines stand in two
  groups, not the picture's even rows, so its rings clear them. Sealth's and Legacy's are measured off their side
  views the same way, with Sealth's guns placed between its engines and Legacy's at three of its four drawn ports.
  Legacy's picture draws a hull 109 m across, which its printed helium would fill at about 55 m; the model keeps the
  picture's, 108 m. Its fins run into the hull over a long root, which `fins_long` draws shorter, and its engines are
  single pods, not the journal's doubled ones.
  Liberty's beam and height are the 182 ft its journal entry prints, the one class that prints its diameter; its bow, its
  stern's taper, its fish tail, its car's place and its two engine rows are measured off its side view. Its picture's car
  runs from 0.15 to 0.40; the model's runs to 0.47, since a side crane's jib stows along a car's straight stretch. The
  picture shows no crane, cargo bay or gun and the entry lists none; the side crane and the bay door follow Chicago, and
  the trapeze lowers through the bay door, under cover, where the picture draws it under the bow. Its weapons are the
  Pandora's, read off the original's hull, a light gun on an outrigger at each engine, three under the car, flak at the
  nose and on the spine, and six broadside guns a flank, two to a gas bag, with the outriggers' guns as ball turrets
  at their platforms' tips, the user's choice, so they fire down as well as up. A light ball turret on a gangway past the stern, which the Pandora lacks, stands
  off the picture's pointed tail, which ends 2.9 m round (`stern_tip` 0.08).
  Zodiac's, Zephir's and River's pictures draw the San Jacinto's hull, ports, engine rows and cars, so their shapes are that one
  at the length and the diameter each entry prints. No entry prints a calibre: their light turrets and siege guns are the San Jacinto's and
  a "heavy" turret is .70, as on Kyritz and Sealth. River's two quarter turrets stand on gun pods. Zephir's
  "two to four squadrons" count as three and River's "at least one" as one. River's 264 tons count four gas bags, and an
  override gives it the five of the original's ship of its class (`vostokzep`).
  Eight warship classes (Altsoba, Echo, Kyritz, Legacy, Paladin, Ridgerunner, Sealth and Stonewall) split
  their engine turrets, the user's choice: the fore pods' on top of their nacelles, the aft pods' as ball turrets at the
  tips of outrigger platforms (Altsoba 4 and 4, Echo 2 and 2, Kyritz 8 and 8, Legacy 10 and 8, Paladin 6 and 4, Ridgerunner 4
  and 2, Sealth 6 and 6, Stonewall 8 and 8); the cargo classes and the liners keep theirs on top, where they leave an
  attack angle from below. The eight "broadside turrets" of Zodiac, Zephir, San Jacinto and River stand on booms, as on the original's ships of their
  classes (Gemini, Beowulf, Black Swan and Vostok). The original's hulls of eight side turrets hold each about 20 m off a 43 m hull, on a girder and a truss of
  their own at the waist, 33 to 43 m from the nearest engine, with stays to the hull. The boom's 15 m is that at our hulls' size.
  Ridgerunner's, Altsoba's and Lorain's are read off their journal pictures. Lorain's trapeze hangs under its freight
  house, under cover, where the picture shows none. The journal's length for Altsoba
  ("7 Hexes?") does not fit its lift, so its 620 ft is a guess; its double mounts are pods in stacked pairs.
  Paladin's speed is its entry's "Full", 64 mph, the user's choice over the 85 mph maximum, since the entry calls the hull
  too slow to escort transports. Its length, engines, lift, broadside and rocket turrets are its journal entry's. Its envelope is fuller than
  the entry's 215 ft: 84 m across, curving from bow to stern, the user's choice, since the entry calls the hull almost
  round and the original's hulls look alike. Its fittings follow the Promised Land, the Paladin of the original's C1/M04 (`hk_zep`, 419 m long and 73 m high, moored, with no zeppelin
  record): the upright fins, the two small cars, the gun ports between the engines and the rocket turret on
  the bow. That hull has eight engines, four guns a flank, five gas bags and twelve gun turrets, one at each engine and two
  under each car. The model has the journal's ten engines and six guns a flank and stands the twelve turrets as ten at the
  engines and two under the cars. An override keeps the five bags, where the journal's 258 tons make four. The entry's
  prose gives it one 7 inch gun a flank against the twelve 6 inch guns of its weapons list; the list counts. The two flank rocket turrets stand on pods amidships, where the original's stand beside the tail. The two .30 guns
  at each turret and the twelve broadside machine guns are not modelled. The journal prints no lift for Lorain and Stratoliner, so
  `overrides` counts their gas bags. For Lorain it prints the maker, the engines and the speed alone, and for Stratoliner
  the role and the engines alone: their lengths, sizes and Lorain's guns are guesses from the pictures. The picture shows
  Lorain's deck empty ahead of its freight house; the tanks on it are those the journal draws on the Cleveland, the same
  hull's slower form. Stratoliner's picture also shows three pods a side under its engines, which its count of eight leaves out.
  Cleveland's, Hercules's, Machiavellie's, Scimitar's (the journal's "Scimatar") and Sentinel's are read off their journal
  pictures, with leaner bows than drawn on Machiavellie and Scimitar. For these five the journal prints the maker and the
  role, Cleveland's and Scimitar's engines and Scimitar's turret places; their lengths, sizes, gas bags and gun calibres
  are guesses. Machiavellie's picture sets a ball turret straight into each flank at the waist fore and aft, at about 0.09 and 0.80 of the length; its
  `side` turrets stand there. Sentinel's picture droops its nose, which the kit does not draw.
  Imperial's is measured from the original game's hull of the same ship (`workersvoyagezep`, C1 and C5), scaled to the
  journal's length: its proportions, ends, fins, gallery and decks, the gallery's section, ends and floor-door hinge,
  the fins' outline, pod and bag stations and its paint bands. Only those numbers are taken; the model is the kit's own.
- The bows and sterns follow the journal's side views: each bow share and nose form starts from its picture's outline, and
  Chicago's, San Jacinto's, Kyritz's and Sealth's bows are drawn longer and leaner than their pictures by choice. Echo's is by
  eye. The `small` engine is the size the journal draws on the Imperial, and `fins_fish`'s outline and its hinge are
  read off the Imperial's upper fin.
- The paint jobs are covered by `ZeppelinModelTests` (the reader lists each kind's jobs and owners, and a baked mask
  lies beside each class model for every job its file names), `CareerZeppelinClassTests` (a named job wins, then the
  owner's, then a draw that repeats for the same owner and node; the save keeps the gang's pick and a new livery clears
  it) and `zeppelin-strafe-wires` (Imperial built for the Russian nation reads the `worker` mask). Every paint job's
  bands and blocks are first values the user has not judged.
- Stonewall's batteries are covered by `ZeppelinModelTests` (its census and the record's cannon lists),
  `ModelAnimationFileTests` (each battery's action) and the engine suite `zeppelin-class-flag`, which flies
  `--zeppelin=stonewall` through a deploy, a volley, a gun's death and a retract, and a flak turret's fire.
  `ZeppelinModelTests` also checks that Stonewall's model stands each flank's guns one to a gas bag, more than
  30 m apart. The battery's timing and travel, the 9 m gun spacing and Stonewall's whole `shape` are first values
  the user has not judged.
- The hangar bay is covered by `ZeppelinModelTests` (each class's bay nodes and the generator records the
  rigger writes), `GeneratorCycleTests` (two cycles on one reserve) and the release-tier suite
  `zeppelin-hangar-bay`, which flies `--zeppelin=stonewall` on a reserve spent down to 3 and wrecks the bay of a
  fresh hull. The bay's size, its pool, the launch timing and Stonewall's and Chicago's bay and hook stations are
  first values the user has not judged.
- The engine suites `zeppelin-class-live-<class>` (`cargo-hull` for the cargo zeppelin), one per class file, fly `--zeppelin=<class>` and check
  every subsystem the class file lists, reading the counts and hit points from the class: each pool on the
  hull's team, every animation of the model to its end pose and back, each hook's crane armed by a plane on its
  approach, the first gun and flak turret firing their mount's weapon, a battery's volley and a bay's launch on a
  reserve spent down to one. Each also builds a copy of the model with its first mount dropped and checks that
  the rigger refuses it, naming the part. `zeppelin-class-live-stonewall` runs in the landing gate, since
  Stonewall mounts every subsystem and its run costs about 4 s; the other classes run in the release tier.
- The strafe wires are covered by `ZeppelinModelTests`, which checks that every class model holds `wires` and
  `col_wire0`, and by the release-tier suite `zeppelin-strafe-wires`, which builds Echo's model with
  its own ring twice: asked for, the node shows, its hulls span no more than a post's side along the hull; in each of 24 phases spread over one sweep, the player's hulls and the AI's contact test strike a drawn cable of the ring moving head-on and across at the fleet's longest wire travel a sweep, and turning at the fastest yaw and pitch of any class; the AI's own ray alone strikes it in 19, 2 and 23, so the check fails without the hull's motion; the AI strikes a still ring's spine and flank cables with no ray more than its own, and 0.3 m clear of the ring nothing its own ray does not; the player's own hulls swept along the spine through the ring's
  top post strike it and swept 12 m over the post pass clear; not asked, the node is hidden and neither sweep
  strikes. It also builds Imperial for the Russian nation with its wires asked for, its slid rings shown and solid,
  wearing the `worker` paint job. No suite checks that an AI plane's attack run keeps clear of them. The rings' sizes and the 2 m
  clearance are first values the user has not judged.
  The Pandora's wire layout is read from the user's game data; only the numbers above are taken.
