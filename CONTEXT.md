# CSVM domain language

Terms this project has fixed, and the words to avoid for them. Use the term as written here in
code comments, docs, backlog entries and commit messages. A concept with no entry is not
forbidden; it is untracked, and inventing a fifth word for a concept that already has one is what
this file exists to stop.

The original game's own names are a separate authority and always win: `cs_name` node names,
`zrdr` reader keys, `PUFFER_STATE` / `LIGHT_STATE` / `SOUND_NODE`, chapter IDs `C1` to `C5`. Never
rename those to something tidier. See `docs/agents/domain.md`.

## Decode and remake

**The original**:
The shipped 1998 program and its data, as the authority a behaviour is measured against.
_Avoid_: the engine, the game, the binary, retail, mech3

**Decode**:
A behaviour worked out from the original's data or code, reproducible from that evidence.
_Avoid_: port, derive, mirror, reproduce (as nouns for the result)

**Tune**:
A constant calibrated to a measured original with no decoded mechanism behind it. A tune is
replaced when a mechanism is found, never added to.
_Avoid_: fudge, hack, approximation, guess, magic number

**Remake-only rule**:
Behaviour with no counterpart in the original, kept deliberately and with a measured reason.
_Avoid_: divergence, deviation, our own, deliberate departure

## Teams

**Team id**:
The one integer space every combat actor shares: `0` neutral, `1` the player's side, `2` and up
hostile sides. Two actors are hostile when their ids differ and neither is `0`. There is no second
space and no per-kind mapping; an aircraft, an emplacement and a world object are compared as
plain integers.
_Avoid_: engine team, engine-space team, team index, side id, faction, alliance

**Authored team**:
The team id a data file carries. The same integer as the team id, with no conversion on load; an
absent `TEAM` key means `2`.
_Avoid_: original team id, raw team, data team, loader team

**Versus band**:
Where the extra humans of a splitscreen `--vs` session sit, kept clear of the ids world data
authors so a player cannot inherit an emplacement's side. A remake-only rule: the original has no
per-pilot team ladder. A co-op campaign does not use it: every human sits on team id `1`.
_Avoid_: team band, emplacement band, pilot team offset

**Lobby team**:
A free-form named team players form in the Multiplayer Lobby, known by its team number from `1`
(`0` for a player on no team), with a captain whose leave disbands it. `NetSeat.TeamId` carries the
team number, which is not a team id and is never compared as one: lobby team `1` is not the
player's side. A team Dogfight flies lobby team `N` as the team id `AimAssist.LobbyTeam(N)`.
_Avoid_: squadron, side, lobby team index

## Campaign co-op

**Scripted player**:
The one aircraft an authored `player` token resolves to. Always P1, whatever else is joined.
_Avoid_: the player, P1 (as a stand-in for the concept rather than the slot itself)

**Human field**:
Every human aircraft in the session. An objective condition reads the whole field and is satisfied
by the first human to meet it.
_Avoid_: player field, human roster, party

**Guest**:
A human pilot who seats no profile. A guest flies, shoots, captures and dies, and nothing about
them persists.
_Avoid_: second player, extra pilot, co-op player

**Seated profile**:
The one campaign profile a co-op sortie reads and writes. A guest can neither spend nor change
anything in it.
_Avoid_: active profile, player profile, current save

**Episode owner**:
The human whose trigger started a cutscene episode. The airframe swap puts them in the new
aeroplane, and staging places them on the marker.
_Avoid_: triggering player, cutscene owner, episode player

## Clutter

**Stamp**:
One placement of a decoration by the UV-lattice stamper. Not a Godot instance, which is the
rendering mechanism a stamp may be drawn by.
_Avoid_: place, scatter, plant, dress, decorate

## Aircraft assembly

**Flight roster**:
The session's aircraft set: the human field prepared at session start and the AI aircraft introduced later by missions, waves, or generators.
_Avoid_: AI roster (it excludes the human field)

**World query**:
The one seam onto the live physics world, `IWorldQuery`: `Sweep`, a shape cast along a motion,
`Ray`, a single ray, and `Overlaps`, a standing-pose touch test. `IRayQuery` is its ray alone.
`GodotWorldQuery` is the only Godot adapter over `DirectSpaceState`, its ray half `GodotRayQuery`.
_Avoid_: probe (taken by `Tooling/Probes.cs`, `ProbeGroundBlow` and `ProbeBlocked` already)

## Contact

**Contact**:
The event: an aircraft touching anything solid, world or another aeroplane. It names the whole
family, whatever the outcome, and it is what the airframe sweep detects.
_Avoid_: collision, hit, touch, strike (as nouns for the event)

**Impact**:
The point a contact happened at, in world space. A position, never the event.
_Avoid_: contact point, hit point, collision point, impact event

**Graze**:
A contact the striking aircraft survives: it slides along the surface, spends the contact's damage
pair, and keeps flying.
_Avoid_: scrape, glance, bump, survivable collision, minor hit

**Crash**:
A contact the striking aircraft does not survive, whatever made it fatal (the doom rule, health
exhausted, an airframe that cannot un-embed, no damage data). Also the ground contact that ends a wreck's
fall, which is the same word for the same reason.
_Avoid_: death, destruction, fatal hit, kill (a kill is what a shooter is credited with)

## Damage and death

**Damage**:
Spending armor and health, and the injure staging those ledgers fire: pools, thresholds, stage
tears and repairs.
_Avoid_: destruction (that is the choreography), hurt, harm

**Destroy choreography**:
Everything a death dispatches: the destroy def's arms, wreck pieces and their flights, crash rigs,
callbacks, and the stops that end them.
_Avoid_: death effects, destruction sequence, kill animation

**Respawn rule**:
A seat's standing terms for flying again, fixed for the launch: how long the crash camera holds,
whether the return then waits for Fire Guns, who places the return (the spawn, this machine's
rotation, or the host), and whether a live respawn is allowed. The mode picks it and a network
session may only tighten it. Losing the last life or the aircraft ends the return without changing
the rule.
_Avoid_: respawn pin, respawn policy, respawn settings

**Live respawn**:
The respawn control used on an aircraft still flying, which puts it back at its spawn repaired,
restocked and refuelled. Allowed only where nothing counts that would make it free: free flight and
the stunt runs, races included.
_Avoid_: in-flight respawn, reset

## Boards and the sim clock

**Menu presentation**:
One selectable realization of the menus, owning their screen graph, artwork, layout,
animation and interaction while sharing the state and operations that configure and launch play.
_Avoid_: menu renderer, menu theme, menu skin

**Original presentation**:
The menu presentation that follows the original's screen composition and evidenced interaction,
scaling its authored 4:3 canvas uniformly while preserving the extracted artwork's pixelated look.
_Avoid_: original renderer, classic skin, pixel-perfect menu

**Options**:
Process-wide player preferences persisted independently of profiles. The menu presentation is not
one of them: the command line alone selects it. A seated profile never owns or overrides them.
_Avoid_: profile settings, campaign options, preferences (as a separate store)

**Decoded menu layout**:
The structured screen geometry, artwork roles and widget metadata produced before play from the
original's menu data. Runtime consumes it but performs no format or executable analysis.
_Avoid_: runtime decode, binary menu layout, hardcoded screen

**Menu input source**:
One seat's producer of semantic menu commands, independent of whether keyboard, mouse, pad or a
future flight-control setup supplied them.
_Avoid_: pad reader, controller input (as the menu abstraction), input device

**Board**:
A full-screen overlay panel drawn over the flight, in the shared board style.
_Avoid_: overlay, screen, popup, dialog, panel

**Results board**:
The boards shown when a run is over: the Instant Action wrap-up, the dogfight result, the race
result, the solo stunt result.
_Avoid_: end screen, endscreen, game over screen, wrap-up screen

**Board menu**:
The cursor and item list a board carries, driven by pad, keyboard or the menu owner's mouse rather
than Godot focus.
_Avoid_: pause menu (it appears on results boards too), overlay menu, button list

**Menu owner**:
The one player whose input drives a board menu. Every other pad is inert while it is up.
_Avoid_: focus (Godot focus is deliberately unused here), active player, controlling player

**Halt**:
The sim clock is not advancing, whatever the cause.
_Avoid_: freeze, frozen, stop, stopped

**Halt reason**:
One cause of a halt. The clock advances only when there are none.
_Avoid_: halt flag, pause flag, halt source

**Session simulation**:
The haltable, ordered advancement of a running session's flight, combat, mission, radio, effects,
and match state. Authored animation and presentation are outside it.
_Avoid_: game loop, world simulation, physics loop, world tick

**Pause**:
A player-requested halt, as distinct from a halt any other reason caused.
_Avoid_: using it for a halt a results board caused

**Rerun**:
Resetting the running mode in place to its start, same world, with no session teardown. What the
race, the dogfight and a free flight do. Distinct from a respawn, which returns one plane to the
air mid-run.
_Avoid_: restart (that is the other mechanism, below), soft restart, reset

**Race window**:
The shared time a race runs for, numbered from zero and one more for each rerun; every run, report
and line names its window.
_Avoid_: round (the lobby's match)

**Restart**:
Freeing the session and building a fresh one from the same settings, behind the load screen. What
an Instant Action mission does, because its opposition lives in the world and cannot be put back
in place. An unpinned restart draws a new mission; a pinned one repeats.
_Avoid_: relaunch, reload, hard reset

**Theater screen**:
Under VR, the quad ahead of the seated player that shows the menus, boards, load screens and
cinemas, drawn from the root's board layers (`Display/TheaterScreen.cs`). Distinct from
`CinemaScreen`, which is one cinema on a canvas layer and shows on the theater screen under VR.
_Avoid_: virtual screen, VR screen, cinema screen, menu quad

**Hand controllers**:
Under VR, the headset's two tracked controllers, one device in the keymap (`DeviceKind.Xr`) whose
buttons are named by role (`Bindings/XrControls.cs`). Their **laser** is the ray from the pointing
hand's aim pose that points and clicks on the theater screen (`UI/Boards/TheaterPointer.cs`).
_Avoid_: motion controllers, Touch (a profile, not the device), XR pad, VR mouse

**Load screen**:
The board drawn over the whole window while a session builds. Carries no progress: a build is one
synchronous block.
_Avoid_: loading screen, splash, please-wait

## HUD markers

**HUD mode**:
How much flight HUD an outside view draws: **Full** (the original's HUD), **Minimal** (the dial
cluster, compass tape and throttle plate replaced by the flight text block) or **None** (only the
pipper, the lead marker, messages, prompts and scores). A remake-only rule; the cockpit view
ignores it.
_Avoid_: minimal HUD option, HUD toggle, HUD level, clean HUD

**HUD layout**:
Where an outside view places the dial columns, compass tape and throttle plate: **Original** (the
original's placement), **Sides** (the preset with the dial columns at the original's height, moved
out to the pane's edges) or **Custom** (placed in the layout editor, measured from the pane's edges). A
setting apart from the HUD mode, shared by every splitscreen pane. A remake-only rule; the cockpit
view draws none of the three.
_Avoid_: HUD position, HUD arrangement, HUD preset (for the setting), side HUD

**Edge marker**:
The off-screen presentation of a marked world target: the marker clamped into the inset screen
edge, with an arrow pointing outward to the pane's own edge and a clock-hour bearing.
_Avoid_: off-screen indicator, edge arrow (that is one styled part of it), waypoint marker

**Clock-hour bearing**:
A target's bearing relative to the pilot's own heading, in clock hours: 12 ahead, 3 right,
6 behind, 9 left. The original's "N o'clock" suffix.
_Avoid_: o'clock value, clock direction, relative bearing in hours

**Spyglass**:
The round live picture of the selected target drawn at its edge marker while the target is off
screen and inside the range gate. The picture alone is the **disc**.
_Avoid_: zoom window, magnifier, picture-in-picture, scope

## Enhanced look and sound

**Moonlit mission**:
A mission picked by hand to be lit as night under Enhanced graphics, though its authored light is
day-level. A dome that draws a moon makes a mission a candidate, not a moonlit mission, since
daylit missions draw a moon too.
_Avoid_: night mission (for these), moon mission, dark mission

**Enhanced Sound**:
The sound mode that remixes the original's own sounds for clearer engine and hit feedback, chosen
apart from the graphics mode. **Original Sound** plays them as authored.
_Avoid_: sound mod, HD sound, remastered audio

**Hit confirm**:
A sound played when the player's rounds strike an enemy aircraft, its own option in either sound
mode. A remake-only rule.
_Avoid_: hit marker, hit sound (the original's hits on the player's own aircraft)

**Sound pack**:
A zip or folder of replacement recordings in the `Mods/HDSounds` folder, each named after the original
WAV it replaces, with an optional override of the Enhanced Sound values. Heard under Enhanced Sound
alone.
_Avoid_: sound mod, HD sound (for the mode)

**Headlight**:
The forward light a human pilot switches on at the aircraft's nose, drawn under Enhanced graphics
alone. A remake-only rule: the original has no such light on any aircraft.
_Avoid_: spotlight, landing light, searchlight

## Air race courses

**Course**:
An authored air race layout for one chapter, one file per course: a gate pool, a sequence, and a
start point. Remake-only content flown under Stunt Flying, distinct from the Danger Zones the
original authors. Its file name is its id; its optional title is the name a player sees, the file
name standing in where it has none.
_Avoid_: track, route (a `dzpathN` ribbon is a route), circuit, map

**Course gate**:
One fly-through element of a course's gate pool: a pylon gate, a balloon ring or a tower gate, placed once and
named by its id however often the sequence uses it.
_Avoid_: gate alone where a Danger Zone aperture could be meant, checkpoint, waypoint

**Pylon gate**:
A course gate made of two course pylons standing a width apart on the ground or the sea.
_Avoid_: pylon pair, air gate

**Course pylon**:
One inflatable column of a pylon gate. Never "pylon" alone: a pylon is a weapon hardpoint
(`MarkerKind.Pylon`).
_Avoid_: pylon, post, cone, tower

**Balloon ring**:
A course gate made of a vertical ring hung under a small zeppelin. The ring is a soft touch; the
zeppelin is solid.
_Avoid_: hoop, loop, ring gate

**Tower gate**:
A course gate made of two solid chequered towers standing a width apart on the ground. A plane
that hits a tower crashes as it would into a building.
_Avoid_: solid pylon gate, course pylon (a course pylon is soft)

**Sequence entry**:
One step of a course's sequence: the course gate it names and the direction it is flown through,
forward along the gate's heading or reverse. A gate may have several.
_Avoid_: checkpoint, lap, waypoint, gate index

## Zeppelin classes

**Zeppelin class**:
A named design of zeppelin from the Zeppelin Pilot's Journal (Chicago, Stonewall): one role, one
size, and the mounts every zeppelin of that design carries. A zeppelin in a session is one hull of
a class.
_Avoid_: zeppelin type, zeppelin model (a model is the 3D file), variant

**Role**:
What a zeppelin class was designed for, from the journal's list (Cargo, Passenger, Patrol, Frigate,
Destroyer, Battleship, Carrier and the rest). A career job asks for a role, never for a class.
_Avoid_: type, category, purpose

**Size class**:
One of the journal's five length bands, Extra Small to Extra Large.
_Avoid_: size tier, scale

**Mount**:
A place on a hull where one part sits: an engine pod, a turret, a battery, a hangar bay or a hook.
A class lists its mounts.
_Avoid_: hardpoint and pylon (an aircraft's weapon station), slot, socket

**Gas bag**:
One lifting cell of a zeppelin. A zeppelin with too few gas bags left sinks.
_Avoid_: gas cell (the career module is Gas Cells), balloon, lift cell

**Section**:
The length of hull around one gas bag: its canvas, and the frame a burnt gas bag leaves.
_Avoid_: segment, compartment, bay

**Armor grade**:
A zeppelin class's level of hull protection: none, light, average or heavy. It decides which
weapons hurt the gas bags. It is not the armor ledger that damage spends.
_Avoid_: armor level, armor class, armor rating

**Penetration tier**:
A weapon's rank, 0 to 3, for getting through hull protection. A weapon hurts a gas bag when its
tier is at least the hull's armor grade.
_Avoid_: armor-piercing level, weapon class, calibre class

**Gun turret**:
A turret on a mount that fires a machine gun of one calibre from one or two barrels.
_Avoid_: machine-gun nest, MG turret

**Flak turret**:
A turret on a mount that fires the flak rocket. The journal's rocket pods are flak turrets.
_Avoid_: rocket pod, AA turret, flak gun

**Battery**:
A group of broadside cannons behind one set of doors. A class carries batteries in pairs, one on
each flank. The journal's "set" of siege guns is one battery.
_Avoid_: set, gun deck (the career module is Gun Deck), cannon bank, broadside (the broadside is a
flank's cannons firing)

**Hangar bay**:
A bay with doors through which a zeppelin launches aircraft.
_Avoid_: hangar alone (the Hangar is where a pilot picks a plane), launch bay

**Reserve**:
The aircraft a zeppelin still has to launch. It starts at the class's aircraft count and one launch
spends one.
_Avoid_: capacity (the original's dead `capacity` key), complement, stock

**Hook**:
A fitting on a zeppelin that an aircraft hangs from. There are three kinds: the trapeze under the
hull, the side crane and the stern crane. Each kind has its own approach. The crate hook is a
plane's own and is not one of them.
_Avoid_: sky hook, landing hook, docking point, stern boom

## Code layout

**Family**:
A ranked group of namespaces in the family order `CSVM.Tests/FamilyOrderTests.cs` enforces: a
top-level namespace such as `Flight` or `Session`, or `UI.Boards`, which ranks apart from the rest
of `UI`. A type names only types in its own family or a lower one, and the namespaces inside a
family are ordered the same way. Distinct from a **Format
family**, which groups data formats.
_Avoid_: layer, tier, module (a module is one file's entry in `docs/architecture/`)

## Format documentation

**Format family**:
A coherent group of related original-game data formats documented under one canonical page in `docs/formats/`.
_Avoid_: format page

**Format-family landing page**:
The canonical entry page for a format family; it routes independent detailed subtopics to child pages.
_Avoid_: parent page

**Format reader path**:
The explanation order: at a glance, conceptual model, reference, reader rules and edge cases, then evidence and related pages.
_Avoid_: boilerplate

**Format child page**:
An independently useful subtopic with its own source, evidence, terminology, or implementation concerns. A 25–30 KB landing page is a review prompt, not an automatic split.
_Avoid_: overflow page
