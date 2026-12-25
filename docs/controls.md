# Controls

The keys and pad buttons the game ships with, grouped by the mode that owns
them. These are **defaults**, not the definition of the keymap. Every gameplay
site reads a named action rather than a key or a pad button, and the shipped set
is data in [`CSVM/src/Bindings/DefaultBindings.cs`](../CSVM/src/Bindings/DefaultBindings.cs),
one `ActionMap` per input context: flight, menus and boards, and the free
camera. This page is the record of that table, so a row here and a line there
say the same thing.

A control can mean different things in different contexts, which is why the map
is per context rather than per player alone: `W` targets the next ally in flight,
moves a menu cursor up on a board, and flies forward in the free camera; `Space`
fires the guns in flight and confirms on a board; `Esc` pauses in flight and
closes a menu screen.

These are the defaults, not the whole keymap. The launchscreen's Options screen
carries a Controls door where each seat rebinds any action here, and the rows
below are the starting point a new player gets and the set that screen's reset
returns to. All three contexts read what that screen saved: a seat loads its own
player's file as it is built, per action, falling back to the row below for
anything the file does not carry (`Bindings/LaunchBindings.cs`). A `--det` or
`--run-tests` launch reads no file at all, so a scripted run is a function of the
committed tree and not of whoever ran it.

Not every row here is a bindable action. The debug overlays and the lab panels
(`F10` through `F24`, and the viewer and weapon-lab keys) are
development instruments and sit deliberately outside the action set, so no
rebinding screen offers them and no player can break their own diagnostics on
them. The few gameplay controls in the same position say so in their own row.

The **scripted twin** column names the CLI flag that does the same thing without
a human at the controls, for use in `--screenshot`/`--det` runs. Flags are
specified in [`cli.md`](cli.md).

## Flight (`--fly`, `--stunt`)

The keyboard column is the original's own shipped table, command by command: the
64 defaults `FUN_004936c0` emits, with the captions read off its keybind pages
(`docs/org/input.md`, `OriginalScreenshots/Keybinds *.png`). Where the original
binds a command this port has no action for, that key is simply free here; where
this port has an action the original never had, its row names the free key it
took and why. The pad column is this port's own throughout, since the original's
joystick column is ten buttons and a hat rather than a modern pad.

A modifier is part of a binding's identity, so `E` and `Shift+E` are two controls
driving two actions. A bare key stands down while a modifier the same keymap
holds that key under is down, which is how one letter carries a class's three
targeting rows. The rule is that keymap's own and not global, so the free
camera's bare keys keep working under its `Shift` boost.

⚠ **A saved keymap keeps whatever it saved.** A seat's file lists every action
and the store does not reset a profile when the shipped table changes, so this
table reaches only a player whose Controls door has never written a flight
profile. Anyone else sees their own rows, and reaches these through that screen's
reset (INSTR-64).

| Input | Pad | Does |
|---|---|---|
| `↑` · `↓` | left stick | point the nose down and up, the original's "Point Nose Down" and "Point Nose Up". `↑` is nose down, the way a stick pushed forward is |
| `←` · `→` | left stick | roll left and right |
| `,` · `.` | shoulders | rudder, the original's "Turn Left" and "Turn Right" |
| `=` · `-` | triggers | throttle up / down |
| `1`–`9` | | set the throttle to an absolute eighth, `1` for idle through `9` for full: the original's own Throttle page, which is why no other flight action may take a digit. The key names the **desired** lever and the live one traverses to it at the rate the two keys above move it, which is the original's desired/live split rather than a jump |
| `Space` · LMB | B | fire guns. The mouse button is this port's own row: the original binds no mouse button to anything, and a pilot flying with the mouse has the trigger under the hand already on it. The KEYS AND BUTTONS page captures no left click, a click there being how a pointer confirms the row it is rebinding, so a player who takes this binding off the guns reaches it again through that page's reset |
| `X` · RMB | A | fire rockets, one per pull. The mouse button is this port's own row, for the same reason as the guns above |
| `F3` | D-pad → | cycle the guns clockwise: step the gun-group selector forward (one group fires at a time). The pad side follows the cockpit dial: the **GUNS** gauge is in the right column, **ROCKETS** in the left (`docs/formats/hud.md`, "Weapon gauges") |
| `F5` | D-pad ← | cycle the rockets clockwise: step the hardpoint selector one mount along the belt, skipping every pylon that is spent |
| `F4` · `F6` | D-pad → / ← **held** | cycle the guns and the rockets counterclockwise, over the same order and skipping the same empties, so a press each way returns to the slot you started on. These four are the original's own keys, by the name its keybind page displays (`OriginalScreenshots/Keybinds Weapons.png`: `F3`/`F4` guns, `F5`/`F6` rockets; the names are inverted against the message keys behind them, `docs/org/input.md`). The pad has one button per class rather than two, as the original's joystick column does, so holding it past 250 ms steps that class the other way, one step per hold, and the tap resolves on release so a spent hold never also steps forward. A keyboard hold does nothing: each direction has its own key |
| `N` | X | nitro boost (the original's "Use Nitro-Booster"): engages only with a nitrous engine fitted and the tank at 99 % or more, then burns the whole tank (9.5 s) with no way to stop it, and re-arms after a 28 s refill. The nitro dial appears at the bottom of the right column, below the speedometer, with the injector fitted (`docs/org/flightModel.md`, "Nitro") |
| `F19` | | damage lab on the flown plane, `--damage=`; opened and closed within a second it repairs the plane, a career sortie's broken guns and engine included |
| `B` | | weapon lab panel, `--weapon-lab` sessions only; its steppers arm the plane's live loadout and Space/`X` then fire it (`--weapon-lab=` picks the weapon, `--weapon-mount=` the mount, `--weapon-cycle=` steps the list) |
| click | | weapon lab: park the held plane on the surface under the cursor, at the panel's stand-off, nose on it. The left button is also the gun trigger in flight, and the lab holds no commands, so a placing click pulls it too; `--weapon-click=x,y`, or `--weapon-target=x,y,z` / `--weapon-surface=<registry name>` (any of the fourteen surface ids; `dirt` means id 13, not "untagged") to place without a mouse at all |
| shift-click | | weapon lab: aim at that point without moving the plane, `--weapon-click=x,y,aim` |
| stand-off slider | | weapon lab: how far back every placement parks (15–1100 m, default 90), `--weapon-standoff=` |
| `V` | | weapon lab: hand the view to a free camera and back, fly out and watch an impact from a metre away, then `V` returns the orbit where you left it. `--weapon-camera=free\|<frames>` |
| `WASD` / numpad `+`/`−` | | weapon lab: swing and zoom the orbit around the held plane (the Zoom In/Out actions, numpad `+` in and `−` out by default; it reads no stick input while held). With `V` out, the freecam's own controls apply instead |
| `Backspace` | Y | respawn · restart while a results board is up (the direct route to that board's Restart item, and nothing on a network guest's dogfight or race board, which offers none). A campaign mission, Instant Action and every Dogfight mode (Deathmatch, team Deathmatch, Capture the Flag, Zeppelin vs Zeppelin), split screen, solo or networked, with bots or without, read it only from a crash, where it skips the crash camera; a respawn while still flying would repair, restock and refuel for free. In a networked match the host grants that return. Free flight and the stunt runs take it any time, where it means "put me back at the spawn", and so does a Stunt Race, split screen or networked. Every other network session, a networked free flight and the co-op campaign included, reads it only from a crash. Each press respawns once, the press that skips a crash camera included; holding the button does not respawn again. **In a stunt run it splits by hold length**, at the same 250 ms d-pad up splits on: a tap, resolved on release, puts the aircraft on the route through the Danger Zone cleared most recently, abeam the gate it left that zone by and heading the way it was flown, at the mission's spawn speed, with the zones and the clock kept (before any zone is cleared, the start, clock kept); a hold restarts the run from the start the moment it crosses 250 ms, zones and clock cleared, and its release does nothing more. A restart, and a solo run's first start, run a 3, 2, 1, GO count on rails into the start: the stick, the throttle, the weapon controls and this control do nothing until GO (the views and the target cycle still answer), anything still held acts on the first frame after it, and the run clock starts at GO; a tap never runs it. The crash camera's own timer returns a pilot as the tap does. Each splitscreen seat splits its own button. A solo Instant Action stunt run reads both only from a crash, as above; a split screen stunt race, in Instant Action or not, and a network stunt race take both any time, each machine placing its own seats, since every machine times its own runs. A race's window opens behind one shared READY, 3, 2, 1, GO on every seat, and a hold restarts a run only while that window is open: not during the opening count, and not once time is up, when a run in progress may only finish as the final run. A hold taken before time up still grants its run: that run may start after time up, when its count or its flight to a course's first gate runs past it, and it counts like any run finished in the final run. In the final run a tap does not return either, and a crashed aeroplane stays down, its run (or a held run still on its approach) stopped where it stood. R on the race's results board opens a new window over the same course; in a network race only the host's does, for every machine. This port's own action: the original's single player has no respawn (its multiplayer returns a pilot automatically, or on Fire Guns with the lobby's Auto Respawn off, and the remake's Dogfight does the same beside this key), and `Backspace` is a key it binds nothing to and one the flying hand does not brush, which matters for a control that throws the airframe away. Its own Ctrl+`X` bail-out stays free for the bail-out this port does not have. A crashed pilot is prompted with whichever of these two controls the seat can use, on its own centred line over the crash camera (the rest of the HUD is hidden there), so a pad-only splitscreen player is named the pad button and never the key, and reads that button as a glyph drawn in the slot the control's name fills for a keyboard seat |
| `A` | left stick click | auto-land: only does something inside a story mission's `auto` approach sphere, where it starts the same hookup animation the manual approach cone would. The original's own key for it ("Auto-Dock", `OriginalScreenshots\Keybinds Other.png`). The HUD prompt is the original's own wording with whichever of these two controls the seat can use in it, so a pad-only splitscreen player is named the stick click and never the key, and reads that click as a glyph drawn in the slot the control's name fills for a keyboard seat |
| `E` · `Shift+E` · `Ctrl+E` | D-pad ↑ | the enemy/objective cycle: step it forward, step it **back** (wrapping off the head onto the tail), and restart it at its head from wherever the pilot had walked to. "Head" is the head of the decoded sector order (objectives, then ahead, behind, left, right), not the nearest thing in space. Forward reaches whoever shot you first, and objectives ride this cycle ahead of everything else, so in a stunt run it is also what steps the Danger Zone marker: a zone is an objective and has no key of its own. In a stunt race, pressed on anything but the next zone (a course gate or a Danger Zone), forward selects that zone first, ahead of the attacker queue, a remake-only rule. A hostile boat, ship or truck is on this cycle too, not the non-aircraft one: that class holds what a mission flagged, not what fails to fly (`docs/org/targeting.md`). The original lays its whole targeting scheme across one run of the top row, `Q W E R T`, with Shift stepping a cycle back and Ctrl restarting it (`OriginalScreenshots/Keybinds Targeting.png`, decoded in `docs/org/input.md`). D-pad up is the pad's one targeting binding: a tap steps this cycle and a hold selects the nearest, split by hold length inside the consumer rather than by two bindings. The original gives this action joystick button 3, one of only two targeting actions it puts on a pad at all |
| `W` · `Shift+W` · `Ctrl+W` | | the ally cycle, the same three directions over the friendly aircraft |
| `R` · `Shift+R` · `Ctrl+R` | | the non-aircraft cycle (turret emplacements, zeppelin sub-parts), the same three. The original gives this class's forward step its other pad targeting binding, joystick button 6 |
| `Q` | | target whatever is nearest the crosshair, a hard 15° cone about the **nose**, 2 km max, friend or foe; the nearest by range, or the one nearest the nose with Game Options' Target Ahead set to Centred. The pad reaches it by holding d-pad up past 250 ms, which is the target-cycle binding above dispatched by hold length, so this action carries no pad default of its own |
| `T` | | target nothing, clears the selection, and it **stays** cleared until one of the keys above |
| `F8` | D-pad ↓ tap | cycle the views (a held d-pad down is the headlight, below): Cockpit → Nose → Chase → Cockpit, the original's own three-stop walk confirmed at its controls, `--view=cockpit` / `--view=nose` / `--view=chase`. The original's binding for "Cycle Cockpit Views" (`OriginalScreenshots/Keybinds Views 1.png`, which also gives it a joystick button); the D-pad slot is this port's pick of the free buttons, and gives a pad-only seat its way in. In VR the left hand controller's upper face button (Y on Touch) as well |
| (none) | (none) | select the chase view directly, without walking the cycle, `--view=chase` (the default). This port's own action, and it ships on no control at all: the `F8` cycle above reaches the chase view already, so a default here would spend a key and a pad button on a second way in. It stays a flight action, so the controls page can give it either |
| `F7` | | the flyby camera, `--view=flyby`. The view leaves the aeroplane and takes a spot ahead of it and off to one side, holds that spot while the aircraft runs past within a few metres, then re-sites itself a few seconds later. The original's own binding, labelled "Access Chase View" (`OriginalScreenshots/Keybinds Views 1.png`), which its own code settles as camera mode 9 rather than the following chase view. `F8` or `F6` leaves it; so does a respawn. Placement, radii and timing all come from `camparam.json` (`docs/formats/camparam.md`) |
| `Shift+S` | Misc1 | arm or disarm the spyglass, on at level load. Armed, a selected target that is off screen and inside the fog-derived range gate is shown in a round inset picture at its edge marker, framed to a constant apparent size. The original's own chord ("Toggle Spyglass", `OriginalScreenshots/Keybinds Views 1.png`, which also gives it joystick button 5); Misc1 is the one pad control no other flight action holds |
| `numpad 1–9` (not `5`) | | head-look, in **every** view, read through whichever look mode is live. In snap mode (`K`, the mode a level load starts in) hold a direction and the head swings to that key's fixed angle, release and it returns straight ahead. In smooth mode (`J`) a held direction pans the head at the decoded 2 rad/s the way the key points, diagonals included, and a released key leaves the head where it got to; `numpad 5` or `J` recentres it. A direction never changes the mode itself. **The original's own bindings** (`OriginalScreenshots/Keybinds Views 2.png`): `Kp8` Look Up, `Kp4`/`Kp6` Look Left/Right, `Kp2` Look Back, `Kp7`/`Kp9` Look Up/Left and Up/Right, `Kp1`/`Kp3` Look Up/Left/Rear and Up/Right/Rear. So in snap mode dead ahead looks straight **up**, every diagonal 45° up, and the flanks and astern look level. In Cockpit or Nose the head aims; in the chase view the same head swings the camera around the aeroplane, so looking left puts the camera on the aircraft's starboard side and `Kp8` gives the belly plan view. One head, so a bearing taken in the cockpit is the bearing the chase view shows, and several keys down compose as one direction rather than the lowest digit winning |
| `numpad 5` | | recenter the head, in every view, the original's `Kp5` "Look Forward" (same screenshot), the middle of the cluster its eight directions surround |
| MMB-held mouse | | free-look, in every view: the head pans at the decoded 2 rad/s in whichever direction the mouse moves, stopping hard at dead astern (±180°, the original's own stop) and at straight up. A mouse that has stopped moving under the held button holds the pose it reached. **Letting the button go follows the look mode**, the same two rules the numpad follows: in snap mode (`K`) the head springs back to straight ahead, and in smooth mode (`J`) it stays where the mouse left it, since that mode leaves a frame with no look input alone (the original's own state 1), until `numpad 5` or `J` recentres it. The original has no mouse look; this row is the port's addition, fitted to the original's two modes. Elevation floors at straight down in every view, the floor the original passes the controller for the chase view (it floors Cockpit and Nose at level). Direction only, so a slow movement pans as fast as a quick one, the original's input is a hat switch. The middle button leaves the two buttons beside it to the guns and the rockets; the freecam's own look posture stays on RMB, which it reads as an event rather than through the shipped table. In snap mode the pad does **not** ride this path: a stick has an absolute position to map and a mouse has none, so there the stick aims absolutely; in smooth mode the stick turns the head at this same rate, scaled by its deflection (the right-stick row below). The mode is written only by the original's own `K`, `L` and `J` selectors (the three rows below) and by padlock's own exit; neither the mouse nor the numpad changes it |
| `K` | | snap look mode, the original's "Access Snap Look Mode" (`OriginalScreenshots/Keybinds Views 1.png`). A head in this mode sits straight ahead whenever nothing is pressed, or wherever the autohead points, which is where a released numpad direction or a released mouse pan returns it and where a level load starts it. The right stick aims absolutely in this mode, and a let-go stick returns the view. Stated on the press edge. Keyboard only, as the original has it: it reaches no joystick button there |
| `L` | | Track Target, the original's `Views 1 → Track Target` (same screenshot) and its third look mode. Toggle it on and the head holds the selected target's own bearing every frame, in the cockpit as an aim and in the chase view as a swing of the camera onto the far side of the aeroplane, so target and aircraft stay in one frame. The bearing is taken whole: no rate limit of its own beyond the head's shared easing, no azimuth limit, so a target passing astern is followed across the tail by the short way round, and the only bound is the head's straight-down floor. With nothing selected the head idles as a released snap does, autohead included. **Any** look direction leaves the state, a numpad snap or a pan alike, and it leaves to snap rather than back to smooth; `numpad 5` and the pad's absolute stick do not, they are inert while it holds. A second `L` leaves it the same way. The same press-edge rule and the same keyboard-only default as `K`: the original gives it no joystick button either |
| `J` | | smooth look mode, the original's "Access Smooth Look Mode" (same screenshot). It centres the head as the original's own handler does, then leaves it wherever an input puts it: a held numpad direction or a mouse pan moves it at 2 rad/s and releasing either leaves it there. The right stick sets how fast the view turns rather than where it points: a full stick turns it at the same 2 rad/s, half a stick at about half that, and a let-go stick leaves the view where it got to, in the chase view and in first person alike. `numpad 5`, `J` again or `K` return a turned view. Autohead never runs in this mode. The same press-edge rule and the same keyboard-only default as `K` |
| `numpad 0` | | hold the look-behind: in an external view the back camera (ahead of the nose looking back, at the authored `back_dist` range, `--view=back`); in Cockpit or Nose a head look-back, the head snapping to dead astern while held and returning on release, as the original does in both cockpit views |
| `numpad +`/`−`, **outside first person** | | chase-camera zoom: hold `−` to back off, `+` to come back in. The view rests at its NEAR end, so the only travel available is outward, up to the decoded flat 10 m; the axis moves at the decoded 2/s and eases at 1.5/s, clamped `[0, 1]` (the original's External Camera Zoom In/Out, `OriginalScreenshots/Keybinds Views 2.png`, decode in `docs/org/cameraViews.md`). Shared by the chase camera, a snapped or panned chase view and the pad look-around, which read the same radius; the look-behind takes its own bounds and no zoom. The pair is the `Zoom In`/`Zoom Out` actions on the Views 1 page, so both keys are rebindable; in the weapon lab (above) the same two actions drive the free orbit's dolly instead. The Game Options **Keep Camera Zoom** box, on by default, keeps the zoom through a view change, the free-look centre key, a reload and the next mission; off, the original's decoded resets apply (camera init, entering the chase view from another view, the free-look centre key), and the zoom is not saved |
| | right stick | look, in every view, following the look mode. In snap mode (`K`, the mode a level load starts in) it aims the view absolutely: stick position is view position, over one shared envelope of ±150° round and ±60° up and down, returning to the settled pose as the stick centres. In smooth mode (`J`) it turns the view instead: each frame the stick's deflection adds a turn at the keyboard's decoded 2 rad/s times that deflection, so a full stick turns as fast as a held numpad key and half a stick about half as fast, inside the keyboard pan's bounds of dead astern and straight up, and straight down, as the numpad and the mouse pan do. A let-go stick adds nothing and leaves the view where it got to; a second push turns it further, a push the other way turns it back, and `numpad 5`, `J` or `K` return it. The rest of this row is the snap mode's absolute aim. Outside first person it swings the camera around the plane, turning the ordinary chase pose rigidly about the aircraft, so a centred stick is exactly the chase camera, lag and look-ahead included; in Cockpit or Nose it aims the head. Not in the original, a UX call for this port (`BL-372`); the scripted twin is `--look=x,y`. A pad reaches neither the straight-up of `numpad 8` nor the dead astern of the stick click; the envelope is a UX call. The raw stick passes a small centre band and a 40 ms lag before it aims anything, in both views, so the wobble a stick reports around a held position does not become the view's. The band is taken off the deflection rather than gating it, so the view leaves centre continuously. Letting go is not lagged, in either mode: a stick back inside the band reads as released on the frame it gets there. In snap mode both views return to centre from there at the head's decoded rates (5/s round, 3/s up and down), and a stick taken again picks the view up mid-return. In smooth mode the turn stops on that frame, so the filter's lag never keeps the view turning; the head's own easing still carries the shown view onto where the turn stopped, as it does after a numpad pan. The pad shares the keyboard's two mode keys rather than carrying its own. In the chase view stick right carries the camera to the aircraft's right in both modes |
| | click right stick | hold to look back, the pad twin of `numpad 0` (`BL-372`), with the same split: external back camera outside, in-cockpit head look-back in the first-person views |
| `G` | | switch the graphics mode between Original and Enhanced on the running world, for an A/B comparison, and save it as the Options row does. This port's own flight action, "Toggle Graphics Mode", so both Controls pages list and rebind it and the steal rule keeps `G` off every other flight action. Keyboard only; silent under photo mode and the pause's options page. The viewer has no flight seat, so its mesh lab keeps `G` for its normals density. The flight holds under a "switching graphics" board until the frames after the switch settle, and a pause already up stays up. A network game ignores it |
| `H` | D-pad ↓ **held** | switch the headlight on or off: a warm white beam ahead of the aircraft's nose on the ground, the aircraft and the vegetation, drawn under Enhanced graphics alone and casting shadows unless Shadow Quality is Off. It is off at every level load and kept through a respawn, and a network match shows every human pilot's. Under Original graphics the switch still moves and nothing draws, so `G` to Enhanced shows a beam left on. This port's own flight action, "Headlight", so both Controls pages list and rebind it. The pad reaches it by holding d-pad down past 250 ms, the view cycle's button dispatched by hold length, so a short press still cycles the view |
| `U` · `I` · `O` · `P` | Y **held** + D-pad ↑ / ↓ / → / ← | career sorties only: order the AI wingmen to Attack my target, Cover, Engage at will or Use rockets ([career-mode.md](career-mode.md), "Wingman orders"). Held Y shows a d-pad glyph in the lower left naming each direction's order, the standing one glowing; a key order shows it for two seconds. This port's own flight actions, "Order Attack My Target" and the three beside it, on keys the flight table leaves free. On the pad, Y is the respawn, which a flying aircraft never reads: held, it takes the d-pad from the target cycle, the two selectors and the view cycle until each direction is let go, and with Y up the d-pad is its own again. Nothing reads them while crashed, where Y is the respawn alone, nor outside a career sortie |
| `F2` | | step the HUD mode of the outside views, Full, Minimal, None and back to Full, and save it as the Game Options **HUD Mode** row does. Full is the original's HUD; Minimal swaps the dial cluster, heading tape, throttle plate and horizon gauge for the flight text block; None keeps only the pipper, the lead marker (when its option is on), messages, prompts and the held scores. The cockpit view ignores it, a look-behind or held numpad view from the cockpit counting as outside. Each press posts one line such as `HUD: Minimal` in every pane's message stack, and in splitscreen a press on any seat steps every pane together. This port's own flight action, "Cycle HUD Mode", on a key the original binds nothing to (`F2` is absent from its 64 defaults, `docs/org/input.md`). Keyboard only; silent under photo mode and the pause's options page. A `--det` run starts in Full and writes nothing. The vegetation lab's `Shift+F2` is a free-camera key, where no flight seat reads `F2` |
| `Shift+F2` | | open the HUD layout editor over this seat's pane: the view halts with the HUD over it, the dial columns, heading tape, throttle plate and horizon gauge shown whatever the HUD mode, each outlined. Drag an element with the left mouse button, or pick one with `Tab` (`Shift+Tab` back) and move it with the arrows (8 reference pixels a press, 1 under `Shift`); `S` loads the Sides preset and `O` the original placement. `Enter` saves the draft as the Game Options **HUD Layout** row's Custom layout and posts `HUD Layout: Custom` in every pane; `Escape` drops it. Positions are kept from the nearest edge of the pane in 1440p reference pixels, so an element can stand at an ultrawide pane's real edge and one layout serves every pane shape and every splitscreen pane. This port's own flight action, "Edit HUD Layout", on the keyboard. A pad opens the editor from the pause: PREFERENCES, GAME OPTIONS, the **HUD Layout** list's Edit Custom, and the pause comes back when the editor closes; the same item on the menu's Game Options page opens it over a plain backdrop before any flight. Under the editor the seat's pad reads its menu bindings: the left stick or d-pad nudges the selected element 8 reference pixels a step, a shoulder selects, A saves and B cancels. Not opened from Shift+F2 while paused, nor at all in a network session or under a headset. A `--det` run saves to no file |
| `F20` | | show the built colliders, coloured by the surface id they resolve to (see `--collision`), `--debug-colliders` |
| `F21` | | colour world objects by class (destructible/facade/clutter/scenery), `--debug-classoverlay` |
| `Esc` | Start | pause, the original's "Pause/Quit/Objectives". The board it opens is in the "Any mode" table below. In VR the left hand controller's menu button as well ([VR hand controllers](#vr-hand-controllers)) |
| `` ` `` · Shift+`` ` `` | | network play only: open a chat line to everyone, or to your lobby team (the original's "Chat to Everyone" and "Chat to Team"). In a match without teams both open a line to everyone. Type, `Enter` sends, `Esc` drops the line, `Backspace` takes a character back; while the line is open your keys fly nothing and your pad flies on. Received lines stand at the top left of every pane for ten seconds. Keyboard only, so a pad-only splitscreen player reads the chat and types nothing. A line reading `ejectflag` is the original's developer console command, not chat: in Capture the Flag it lets the flag you carry go, and it floats on every machine |
| `Tab` | Back | hold to show the scores, the original's "Display Scores (Multiplayer Only)", in a split screen or network stunt race (place, pilot, aircraft, best, gap, runs) or Dogfight (place, pilot, score, kills, deaths, a team match's lines first). The scores stand in the holding seat's own pane only while the control is held, and that pane's chat lines step aside for them. They are the original's own HUD text, yellow monospaced lines at the top left (a Dogfight in its name and score columns with this port's kills and deaths after them, a race in the same grid). Nothing shows in a mode that keeps no scores, solo or campaign. The original's press shows the table for four seconds; held is this port's rule. Back is the pad button no other flight action holds. `--debug-scores` holds it on every seat for a screenshot |
| `Home` | touchpad click · back paddle 1 | VR only: recenter the headset, bringing the seated eye back onto the cockpit eye and the view's heading onto the aircraft's nose, the head's tilt kept. "Recenter Headset", this port's own flight action, inert in flat play. `Home` is a key the original leaves free; every common pad button is spent above, so the pad rows are the touchpad click (PlayStation pads) and the first back paddle (Elite-style pads). The runtime's own recenter (holding the headset's system button) does the same on any pad, and the game also recenters once when the headset session gains focus. The left hand controller's stick click does it as well ([VR hand controllers](#vr-hand-controllers)), and so do Look Forward (`numpad 5`) and Look Behind (`numpad 0`, the right-stick click) in a headset flight, once per press, which gives a standard pad its recenter |
| - | | VR only: the headset turns the head, so the head-look rows above are inert in a headset flight: the numpad cluster, the MMB pan, `K`, `L` and `J`, the right stick and the chase zoom. `numpad 5`, `numpad 0` and the right-stick click recenter the headset instead (the row above). `F8` walks the same three views, each switch (and `F7`'s) darkening for 0.15 s and landing on a black frame, the chase rides the aircraft rigidly, and a flight opens in Cockpit (`docs/org/cameraViews.md`, "Views under a headset") |
| - | | the original's commands this port has no action for leave their keys free: Shift+`L` level off, Ctrl+`X` bail out, and `F9`, the first of its four external cameras (Shift+`F9` opens the sound lab, under `--sound-lab` alone). The other three external-camera keys, `F10` through `F12`, are the one place this port sits on an original command's key: they carry the gltf export, the placement print and the screenshot, which are instruments rather than flight actions and are not in the shipped table a Controls door can rebind |

## VR hand controllers

Under a headset (`--xr-mode on`, or the Options VR mode) the two hand controllers
are one device in the keymap, `xr`, beside the keyboard, the mouse and the pads.
Flying stays on the pad, the stick or the keyboard; the controllers carry three
flight actions and the screen pointer. Their buttons are named by role so another
controller maps onto the same names: the lower and upper face buttons are X and Y
on Meta Touch's left hand and A and B on its right. The OpenXR action map that
names them is `CSVM/openxr_action_map.tres`, Godot's own default map.

| Touch | Does |
|---|---|
| left menu (☰) | pause, beside `Esc` and Start. It is the one app menu button Touch has; the right hand's Meta button belongs to the runtime and never reaches the game |
| left stick click | Recenter Headset, beside `Home`. A deliberate press no flight action holds. The runtime's own recenter (holding the Meta button) does the same |
| Y (left upper face) | Cycle Cockpit Views, beside `F8` and D-pad ↓ |
| right trigger | click on the theater screen, where the right hand's laser points |
| left trigger | hand the laser to the left hand, without clicking; its next pull clicks. The right trigger hands it back. Only while a screen is up: in flight a trigger moves no laser |

All three actions sit on the left hand because the right hand holds the laser by
default. The laser is a ray from the pointing hand's aim pose, drawn as a thin beam
with a dot where it meets the theater screen, and it is the pointer every menu,
board and the pause's options page reads under a headset. It shows only while the
screen does. With no controller on, the desktop mouse is the pointer: while a menu or
board is up the game holds the mouse in its window and its movement carries the dot
over the whole screen, the left button clicking where the dot stands. The mouse is
free again once the window loses focus (`Alt+Tab`) or a controller comes on.

Both Controls pages list the `xr` rows and capture them while a headset session is
live: a hand button, a hand stick pushed past half travel, or a trigger pulled past
half travel, which binds as "VR L Trigger" or "VR R Trigger" and fires past half its
pull, as a pad trigger does. A capture takes a trigger only on a pull begun after it
opened, so the pull that clicked the cell binds nothing, and while a capture listens
the laser clicks nothing and changes no hand: the pull that binds is the capture's
alone. With a capture open, Escape or pad B abandons it; every hand control binds. A
bound trigger acts in flight while no screen is up. On a menu or a board both
triggers keep the laser's click and hand switch, and the flight is not reading them
then: a pause holds the clock (a network pause holds the seat instead), and a fire or
other command bound to the pull that clicks Resume waits for it to be let go. Without a headset the pages hide the `xr`
rows, so flat play's pages read as they always did, and the rows resolve to nothing.
A keymap saved before the `xr` device existed (file version 3 or older) keeps the
shipped `xr` row on every action it names.

### The cockpit tuning lab (`--xr-tune`)

A development lab, off unless `--xr-tune` is on the command line of a headset or
`--xr-sim` flight (`docs/cli.md`). Every control reads only while the **right grip**
is held, so with the grip up the right hand does what the table above says and
nothing else. The controls are raw instruments, not keymap actions, and no Controls
page lists them. A pause or the photo mode holds them. The readout stands at the top
left of the HUD panel: one line with the grip up, the full card with it held.

| Right grip held, then | Does |
|---|---|
| right stick left / right | the flown plane's interior scale down / up by 0.025 (1 mm per interior unit), repeating while held |
| right stick forward / back | the seated eye forward / aft by 1 cm along the sight line, repeating while held |
| B / A | the seated eye up / down by 1 cm |
| right trigger | save the flown plane's values into `CSVM/data/vr_cockpits.json` of the tree the game runs from |
| right stick click | reset the flown plane to the file's values |
| left stick left / right | swap to the previous / next plane in the file's order, once per push, at the pose being flown |

The **left grip** held turns the right stick and B / A onto the pylon stores: stick
forward / back moves them fore / aft and B / A up / down by 1 cm, stick left / right
their spread from the centreline by 0.05. The trigger, the stick click and the plane
swap work under either grip.

The keyboard's twin, in the debug block from `F13`: `F24` marks the next row of the
card (plane, scale, aft, up), `F22` / `F23` step the marked row down / up (repeating
while held), Shift+`F24` saves and Ctrl+`F24` resets.

### The zeppelin lab (`--zeppelin-lab`)

A development lab, off unless `--zeppelin-lab` is on the command line (`docs/cli.md`).
It opens with the flight, and Shift+`F7` hides or shows its panel down the right edge.
`F7` alone stays the flyby camera.

**Class**, **Owner**, **Paint job**, **Strafe wires** and **Cargo hull fitting** (the cargo hull's side, stern or trapeze crane, or its landing deck) take effect on **Respawn**,
which rebuilds the session and reads the class files and baked models from disk again.
**Free camera** holds the plane where it is and flies the view with the spectator
camera's keys; a respawn keeps that view. Each hook has **Swing**, which keeps its crane
out until pressed again, and **Plane to approach**, which puts the plane in flight on the
hook's approach and swings that hook's crane out until the plane is released. With **Take the plane** on, a crane
standing out takes the plane in its hook-on volume and reels it in to hang; **Release plane** lets it fall a few metres
clear of the hull before it flies on, let go where a raid's crane lets it go (under the tail's lower fin off a stern crane). The **Deck**
fitting lands the plane on the deck in place of a crane and has a **deck** row: **Plane to approach** puts the plane astern of the deck, the deck takes it on its approach and
sets it down, and **Release plane** lets it fly on from over the deck. A destroyed hull sinks onto the stage's ground and crashes there. **Owner** offers every faction and the
Fortune Hunters. The buttons
under **Animations** play each one to its end and back, and those under **Destroy**
spend that part's hit points. **Colliders** draws every solid shape as a wireframe, as `F20` does. **Turret fire rate** paces
the gun turrets at their own rate, or at half or all of the rate a plane's gun of the same calibre fires at, and a
respawn keeps it. **Fight** turns the hull hostile: its turrets fire at the plane
and its broadside runs out without firing, until it is switched off. Under the free camera the held plane is not
hurt, so the guns can be watched. A player's fire does the same, as it does to
traffic. A respawned hull starts neutral.

### The sound lab (`--sound-lab`)

A development lab, off unless `--sound-lab` is on the command line (`docs/cli.md`).
Every flight of that launch, a menu flight included, carries it, and Shift+`F9` shows
or hides its panel down the right edge. Without the flag nothing reads Shift+`F9`.
`F9` is a key no flight action holds (the original's first external camera, which
this port does not have), and the panel is outside the `F13` debug block so it works
without the extended keypad.

The panel holds one slider per Enhanced Sound amount (`docs/formats/sounds.md`,
"Enhanced Sound") with Original Sound's value beside it, and a pick of the hit
confirm's sound group. A move plays at once on the flown aircraft, and is heard only
while the AUDIO page says Enhanced. The readout gives player 1's throttle and the
engine slot's pitch and gain. **Original values** and **Revert to saved** reset the
sliders; **Save** writes `CSVM/data/enhanced_sound.json` from the source tree and is
off in an exported build. While a sound pack carries an override file, the panel
starts from the shipped values with the override over them, and **Save** writes the
override file alone; an override inside a zip turns **Save** off. The panel takes the mouse's left button and no key, so the
flight keeps its controls; a seat flying by mouse holds the pointer, so turn mouse
flying off to drag.

## Flying with the mouse

A seat can fly with the mouse instead of leaving it to head-look. The choice is
per seat and per player, and it lives on the launchscreen's CONTROLS page, on
the Mouse panel's title line above the original's Mouse Sensitivity slider: the
row reads **Look** for the scheme above and **Fly** for this one. Both are staged like every other edit there, so ACCEPT CHANGES is what keeps it and CANCEL CHANGES puts it back, and it
is saved in that player's own keymap file (`bindings_p<n>.json`) beside the rows
the KEYS AND BUTTONS page writes. Accepted over the pause, it takes hold on the
seat already flying, with no restart. A pad-only splitscreen seat cannot take it,
having no mouse of its own. The Controls page is where the other two schemes are
chosen, so the third one is chosen there too, rather than in a preferences row
that no seat owns.

While the scheme is on, where the cursor stands in that seat's pane is a stick
position: across the pane banks, down the pane pulls the nose up, and the middle
is a centred stick. The reading is the original's own mouse arm
(`FUN_00487460`, `docs/org/flightModel.md`): each source is dead inside its own
deadzone (0.1 of the travel for the cursor's two axes, 0.3 for the third axis)
and the travel left over is rescaled so the pane's edge is full deflection. The
mouse's deflections are SUMMED with the keys and the pad rather than replacing
them, which is what the original's arm does to the same slots.

The original's third mouse axis has no counterpart here, so that source is always
zero: an aeroplane takes no yaw from the mouse.

**An autogyro flies the same two cursor axes on a different pair of slots.** The
original exchanges its two lateral sources, so sideways motion yaws it where it
banks an aeroplane, and its bank comes off the third axis. With no third axis
here the autogyro's mouse is exactly two axes: **across the pane yaws, down the
pane pulls the nose up, and its bank stays on the roll keys**, which the mouse
sums into rather than replacing. The sideways travel carries its own 0.1
deadzone on the yaw slot, not the third axis's 0.3, so the cursor offset that
banks an aeroplane yaws an autogyro by the same amount; gating it at the absent
device's wider band left every ordinary offset flying nothing. That narrower
band is this port's rule, not a decoded one.

**Free look is hold-to-look under both mouse schemes.** The free-look control
(middle mouse button by default, rebindable on the KEYS AND BUTTONS page's Views 1
tab) routes the mouse to the head for exactly as long as it is held: while the
scheme is on that takes the stick off the mouse for the same span, and the frame
the control comes up the stick has the cursor back. Off the scheme the control is
read the same way, which is what it always was, so the keyboard and pad schemes
are untouched. A still mouse under a held control holds the look rather than
recentring; what a released control does follows the look mode, the free-look row
above.

**A flight session holds the mouse, under both schemes.** Player 1's seat takes
the pointer while it flies and hides it, so the cursor cannot be left behind on a
second monitor or clicked onto another window mid-sortie. Under capture the OS
pointer stops moving, so the stick and head-look read relative motion instead:
the travel is accumulated into a cursor confined to the pane, which reads through
the same offset, the same gate and the same hold-to-look as the visible cursor
did. Every board that draws its own pointer gets it back, since each of
them halts the session: the pause sheet, the preferences page behind its
PREFERENCES row, photo mode's free camera and the wrap-up boards. The resume
takes it again with the stick centred, never from where the OS pointer stands,
which after a board or the launch is the menu button last clicked. An open lab panel over the flight (the damage lab
`F19`, the sound lab Shift+`F9`, the forest distance lab Ctrl+`F9`) also gets the pointer back without halting
anything: the keys and the pads keep flying, no mouse button reaches a flight action, a mouse-flown stick holds where it stood, and the panel's close takes the
mouse again from that same stick. A pilot out of lives keeps the pointer, its
pane being the spectator camera's. Nothing is taken on a headless host, in a
`--det` run or in a scripted one, so the test desktop and the pinned shots read
the mouse mode their launch set.

**The captured stick is scaled in mouse counts, not pane pixels.** Relative
motion arrives in the mouse's own counts, and adding those to the pane unscaled
made full deflection half the pane's width in counts: 960 counts on a 1920-wide
pane, 15 mm of hand travel on a 1600 dpi mouse, and shorter still on a narrower
window. So each axis is scaled to put the pane's edge at
`MouseCapture.FullDeflectionCounts` (2000) counts from the middle, on any pane
size and on both axes alike:

| mouse | full deflection | centre band |
|---|---|---|
| 800 dpi | 64 mm | 13 mm |
| 1600 dpi | 32 mm | 6.4 mm |
| 3200 dpi | 16 mm | 3.2 mm |

The centre band is `MouseCapture.CentreBand`, 0.2 of that travel (400 counts),
twice the original's 0.1, so a hand resting on the mouse holds the stick
centred. Past the band the deflection rises in a straight line to full at the
edge. Both numbers are this port's, chosen for the captured path only: the
original read the desktop pointer over an 800x600 window, and the visible
pointer (a seat that holds no capture) still flies the decoded 0.1 over pane
pixels.

**The sensitivity divides that travel.** Full deflection is
`FullDeflectionCounts / s` counts, where `s` is the seat's sensitivity
(`Bindings/SensitivityScale.cs`), so a higher setting needs less hand travel,
and the centre band shrinks with it. `s` runs from 0.25 to 4 with 1 as the
default, which keeps a keymap file written without it flying the table above.
The table is worked for 1600 dpi; a factor of four either way puts the same
32 mm of travel within reach of any mouse from 400 to 6400 dpi. The original's
slider was authored 1 to 100 around 50, and it moved the desktop cursor, not a
captured stick. This port's slider runs 0 to 100 with 50 as 1, and each 25
levels doubles `s` (`s = 2^((level - 50) / 25)`), so the ends land exactly on
0.25 and 4 and every step reads the same in either direction. A step is 5
levels, the slider's own key step, which multiplies `s` by about 1.15.

## Head tracking

The Game Options **Head Tracking** row (`--head-tracking=on`) lets
[opentrack](https://github.com/opentrack/opentrack) aim the pilot's head in the
Cockpit and Nose views. Opentrack runs beside the game with any of its trackers
(a webcam, a phone, an IR clip). No vJoy device is needed.

Setting up opentrack:

1. **Input:** pick your tracker and check that opentrack's preview moves with
   your head.
2. **Output:** pick **UDP over network**. Open its settings (the hammer button)
   and set the IP address to `127.0.0.1` and the port to `4242`.
3. **Mapping:** keep Yaw and Pitch. The game reads no other axis, so X, Y, Z
   and Roll can stay as they are. Shape the curves to taste: the head turns as
   far as the curve's output says.
4. **Options → Output:** leave every axis uninverted and unswapped. Opentrack's
   own signs are the ones the game expects.
5. **Options → Shortcuts:** bind a key to **Center**. Recentre with it, not with
   the game's centre key.
6. Press **Start** in opentrack, tick **Head Tracking** on Game Options, and fly
   in the Cockpit or Nose view.

Another port goes in the `headLook.trackingPort` config key and is read from the
next start.

Only yaw and pitch are read, the two angles the head has. The head looks from
straight down to straight up and no further round than dead astern. While
packets arrive the tracker's aim replaces the look stick's; a held numpad
direction, Look Back and Track Target still win. When opentrack stops sending,
the other look controls take the head back within a quarter second. The chase
view ignores the tracker, and so does a headset flight.

## Assisted controls

One remake-only choice, per seat and per player, stands on the launchscreen's
CONTROLS page in a third panel under the Mouse panel: **Controls**, reading
**Original** or **Assisted**. Original is the original's controls and the
original's chase camera; Assisted is the assist below and the level chase camera
below, always together. It reads Original on a new install, so the port flies
as the original until a player opts in, and it applies under Original and
Enhanced graphics alike. It is staged and saved like the mouse scheme above:
ACCEPT CHANGES keeps it, CANCEL CHANGES puts it back, and it is written to that
player's own keymap file (`bindings_p<n>.json`, field `controlScheme`). A
pad-only splitscreen seat takes it too. A keymap file that still names a
`chaseCamera` field loads normally; the field is ignored and the next save drops
it.

With Controls on Assisted, every device that flies the seat (keys, pad, flight
stick and the mouse) steers through an assist: sideways stick turns the plane
and stick back or forward climbs or dives against the horizon, while the assist
works aileron, rudder and elevator ([assisted-flight.md](assisted-flight.md)).
The autogyro takes the stick the same way, so sideways mouse travel banks and
turns it rather than yawing it. A centred stick levels the wings and holds the
climb, including while a network pause sheet takes the seat's flight input.

With Controls on Assisted the chase view also follows the aircraft's heading and pitch but
not its bank, so a turn never tilts the horizon. It follows the aircraft over the
top of a loop, the world upside down there, and rolls upright as the aircraft
rolls upright. The view stays level until the bank passes knife-edge by 20
degrees, so a held knife-edge keeps it; past that it rolls half a turn to the
other level, the way the aircraft is rolling.

The cockpit and nose views take the same level view: the eye stays in the seat,
the horizon stays level, and the cockpit rolls around it. Track Target keeps the
selected target in view in every one of these views, and the cockpit's autohead
option leads a banked turn along the horizon. The VR views are unchanged.

## Any mode

| Input | Pad | Does |
|---|---|---|
| `Esc` | Start | pause, halts the sim and opens the pause board's menu (Resume · Photo Mode · Restart · Exit). Splitscreen: any player's press pauses everyone, and the board names who paused (`BL-373`), only that player resumes it and only that player drives the cursor. Network play: the sheet halts nothing, the world runs on and your aeroplane flies as trimmed, taking no flight input, until you close it. Only the host's sheet offers Restart |
| ↑↓ · `W`/`S` | d-pad ↑↓ · left stick | move the board menu's cursor. The stick counts as a press past half its travel |
| ←→ · `A`/`D` | d-pad ←→ · left stick | step the value under the cursor, on the rows that carry one |
| `Enter` · numpad `Enter` · `Space` | A | confirm the highlighted item |
| `Esc` | B | close the pause menu, which Start also does from inside it. A results board's menu has no way back and reads none; on its photographs it closes an open one, else returns the cursor to Photo Mode |
| - | - | every results board carries a footer naming Select and Confirm for the seat driving it; neither pause board carries one, as the original's pause sheet has none. It is composed off that seat's own bindings and the device it last used, so a pad seat reads its controls as glyphs where a keyboard seat reads key names, and it is rewritten the moment that seat reaches for the other device |
| `L` | Y | on a menu screen, open the loadout for whatever the screen is about (a wingman's fit, a locked player seat's) |
| `P` | X | on a menu screen, open its contents list, which is the Instant Action presets today |
| `PgUp` / `PgDn` | LB / RB | the previous-tab and next-tab commands, raised from anywhere on a menu screen and never while a text field takes the keyboard. No screen reads them yet; the career logbook's tab rail will |
| | LT / RT | on the career logbook's Market tab, steps its filter tabs back or on (EVERYTHING, AMMUNITION, PARTS, CARGO), wrapping. No keyboard default, where the tabs are rows |
| | right stick ↑ / ↓ | on an Original menu screen, scrolls a list a row without moving the cursor, repeating while held: the list the cursor stands in, else the first on screen that runs past its window, such as the career debrief's report. No keyboard default, where walking off a list's end scrolls it |
| | A · B · Start | the join board's three gestures, and the only place a pad joins: A signs the pad onto the next open seat, B on a seated pad gives that seat back, and the captain's Start (the first pad to sign on) casts off with the manifest as it stands. The board is behind the main menu's JOIN BOARD door; every other screen reads the roster it wrote and takes no join gesture of its own. Which pad pressed is a raw device read rather than an action, because a seat's bindings answer for every pad it holds at once and cannot say which one moved, so these three have no bindings of their own |
| mouse · LMB | | on a menu screen, the pointer focuses whatever row it stands on and a click confirms it |
| double-click · Shift+click | | on the career logbook's Market tab, a double-click on a line's Shelf cell buys one package or part and on its Hold cell sells one; Shift with a click on either cell, or on BUY or SELL, moves ten |
| mouse wheel · thumb drag | | on an Original menu screen, a wheel step over a list moves that list's window by one row, and its scrollbar thumb can be dragged down the track, the window following in proportion. Every list takes both: the scrapbook's contents page, an open drop-down on a campaign board or in Plane Construction, Instant Action's dropdowns and its contents window. The wheel is a remake comfort on top of the decoded screens; the lists' own arrows are unchanged, and a list that fits its window ignores the wheel |
| - | | a results board (mission wrap-up, dogfight, race, stunt run) halts the sim and carries its own Photo Mode · Restart · Exit menu, driven by player 1. The pause key does nothing while one is up. Photo Mode leads because the resting row must be the harmless one, and on a results board Restart throws away the run just finished. A network guest's dogfight board has no Restart row and reads "The host calls the rematch" over the other two, since the host's Restart runs the round again for every machine; in Zeppelin vs Zeppelin every machine keeps the row, which takes it back to the lobby. A match whose host launched it from the Original presentation's lobby raises no board on any machine: its ended world flies on for five seconds under the end lines, and every machine then leaves for its lobby, on Game Scores. A network race's host board names its exit Lobby, which takes every machine to the lobby's Game Scores, and a guest's race board reads "Waiting for the host" over Photo Mode and Leave |
| ↑ from Photo Mode · mouse over a photograph | d-pad ↑ · left stick | on a stunt run's results board (the solo scoreboard and Instant Action's wrap-up board), moves the cursor onto the Danger Zone photographs, which stand above the menu as a grid: arrows walk the landed ones, a photograph whose frame is still on its way refuses the cursor, and ↓ out of the grid's last row returns to Photo Mode. Confirm or a click opens the photograph full size over the board; `Esc` (pad `B`), confirm or a click closes it with the cursor still on it. On Original's wrap-up page each landed print is a row that takes the same cursor, pointer and viewer |
| - | | **while any board is up the camera holds still.** It keeps the pose it had when the board appeared, so moving the menu cursor no longer swings the view (`BL-429`); the free look is the Photo Mode row |
| Photo Mode row | | hands that player's pane to the `--freecam` controls over the frozen world, hides the board and the whole pilot HUD, and starts locked onto your own aircraft so entering never jumps. The halt is never dropped, so it stays a still frame with the audio paused. `Esc` (pad `B`) brings the board back, leaving the camera where you flew it. Splitscreen: only the pausing player's pane, the other panes stay frozen |
| - | | a pilot out of lives watches from the `--freecam` controls (WASD/QE move, RMB look, `F`/pad `X` to lock onto an aircraft) on its own pane. So does a race's pilot with no run left in the final run (crashed, finished, or out of a run at time up), after the crash camera's time, locked onto a racer still in a run and moving on when that racer leaves its run, with `F`/pad `X` cycling over those racers alone; a finished pilot's aeroplane flies on as trimmed meanwhile, and the race's new window hands the pane back. Splitscreen: each downed pilot's spectator reads only its own pad/keyboard (`BL-375`), two players watching at once move independently, not lockstep. Mouse look stays shared (one physical mouse) |
| any key · any button | any button | during a cutscene: skip it where the mission's own definition arms one (the intros, callback 20), which ends it the way the original's force-stop does. `Esc` is exempt, being the way out of the session. Splitscreen names who skipped |
| any key held · any button held | any button held | during a cutscene the mission arms no skip on (every mid-mission scene), holding that same input fast-forwards the picture and its sound to 4x over a quarter-second ramp instead, and releasing it spools back down. A remake-only rule with nothing in the original behind it: every authored beat still plays, in order, only sooner. A network session has no fast-forward, since it would end the scene for one player only (`docs/formats/anim-definitions/cutscenes.md`) |
| stick Skip Cutscene (generic default: button 0, the trigger) | | player 1's flight stick skips and fast-forwards a cutscene as a pad button does, and ends every cinema and boot film or still a pad button ends. A stick raises no input event, so it takes a bound row: the generic default has one, and a profile without it gets one on either controls screen (Menu tab, or the KEYS AND BUTTONS page's Other tab). The row shares the trigger with menu accept rather than taking it (`docs/org/input.md`, "Skip Cutscene, the stick's skip") |
| `P` · `.` | | in `--freecam` and `--viewer`: `P` halts the sim, `.` steps it one frame and held runs it. Neither is read in flight, where both keys belong to the rebindable keymap (`.` is Yaw Right) |
| `F12` | | screenshot, from any screen: in flight, in the viewer and on every menu screen. Every shot lands in the repo's git-ignored `Screenshots/` folder, or in a `Screenshots/` folder beside the executable in an exported build, so one folder collects them however they were taken. The menu screens poll their input and leave the key unhandled, so the launcher's own F12 takes the shot there too, which is what makes a menu defect showable rather than only describable (`BL-489`) |
| `F13` | | AI patrol-net overlay (chapter worlds only), `--debug-ainets`. First tenant of the F13–F24 range reserved for debug overlays and lab panels. A gameplay action may not take a key in this range, and an instrument that has to leave a lower function key moves into it (the damage lab on `F19` left `F5` to the original's rocket selector) |
| `F14` | | frame-cost readout: fps / current frame cost / worst recent frame, cycling Off → Compact → Full, `--debug-fps=`. Works at the launchscreen too |
| `F15` | | targeting overlay, `--debug-targets`. A line from every turret gunner and AI gunner to the target it has acquired: red firing, amber tracking, grey held; the HUD names the gate holding each one (blocked / slewing / shot clock / bored / no solution) |
| `F16` | | all-aircraft markers on the targeting HUD, `--debug-markers`. Every live aircraft at once instead of the one selected target, each carrying its identity, slant range, health, armour and AI mode, red for a hostile team and blue for your own. Flight only, and it toggles every splitscreen pane at once. The node-name labels have no key and stay on `--debug-names`, being a viewer instrument rather than a flight one |
| `F17` | | kill the currently selected target through its own death path (an aircraft crashes, a zeppelin sub-part is destroyed), the playtester's escape hatch for a stray enemy blocking an objective chain. No CLI flag. Inert with nothing selected; also inert on a turret selection, which carries no `HEALTH` key in the decoded data (`BL-534`) |
| `F11` | | print a ready-to-paste line that reproduces the camera that drew the frame, `--freecam --chapter=<c> --pos=<eye> --direction=<forward>` (`--anim-lab` in the lab), with `--fov=` added when a cockpit view drew at its own angle. In flight, chase, cockpit and photo mode alike, it prints one `placement camera:` line from the pane's camera and one `placement aircraft:` line with the `--fly` placement of the plane; splitscreen prints both per pane, labelled `P1`, `P2`, ... A pane's line keeps its vertical angle, so a full-window replay shows more to the sides. The cockpit interior is not drawn by `--freecam`. In `--viewer` it prints `--pos=` / `--lookat=`, the orbit pivot |
| `F10` | | export the plane on screen (current livery + damage) to a timestamped `.glb` under `Exports/`, its cockpit interior beside it as `<file>_cockpit1.glb`, the `--export-gltf=` twin |
| `Esc` | | on a menu screen: back, and quit from the main menu. In flight it opens the pause board instead, a board menu's Exit item is what leaves a session, so a pad can reach it too. On the Controls screen `Esc` (or the pad's B) abandons an armed capture rather than being bound: the original writes Escape into the cell, and keeping a way out that needs no controller is a deliberate departure |
| `Esc` · `Space` · `Return` · LMB | any button | end a cinema early. The sets are the original's own: the chapter cinema takes all four, the closing cinema `Esc` or a click alone, and the boot sequence's films and stills take any press at all. A pad button is in every set, because a player holding one has no key to offer |

## `--viewer`

| Input | Does | Scripted twin |
|---|---|---|
| `F19` | damage lab | `--damage=` |
| `L` | livery lab | |
| `M` | mesh lab | `--debug-mesh=` |
| `K` | marker overlay | |

## `--freecam`, `--anim-lab`

| Input | Does | Scripted twin |
|---|---|---|
| `WASD` / arrows · left stick | move | |
| `Q` / `E` (alt `Z` / `U`) · shoulders | descend / ascend | |
| `Shift` · RT | move faster while held. The trigger counts from half its travel, where the dolly below reads the whole of it | |
| `Ctrl` · LT | move slower while held, on the same half-travel gate | |
| RMB-held mouse (alt `IJKL`) · right stick | look. The mouse path is an event handler rather than a bound control, so it is the one look input the default table does not carry | |
| `F` · pad `X` | lock onto the nearest aircraft and orbit it; press again to step outward, wrapping past the farthest back to the nearest. The only way back into a lock once you have flown off one (`BL-428`). Inert where the session offers no aircraft (the static viewer, an empty stage) | |
| RMB-drag · right stick | while locked: swing the orbit. Any translation (WASD/QE, left stick) releases the lock and flies off instead | |
| wheel · triggers | while locked: dolly the orbit (RT out, LT in). Unlocked, the wheel sets the fly speed | |
| click an object | select it | `--debug-select=` |
| `PgUp` / `PgDn` | walk the selection's `cs_name` ancestor ladder | |
| `Home` / `End` | jump to the ends of that ladder | |
| `N` | node lab | `--debug-nodelab=` |
| `M` | mesh lab, on that selection alone | `--debug-mesh=` |
| `F20` | show the built colliders, coloured by the surface id they resolve to (see `--collision`), also bound in `--fly`/`--stunt` | `--debug-colliders` |
| `F21` | colour world objects by class (destructible/facade/clutter/scenery), also bound in `--fly`/`--stunt` | `--debug-classoverlay` |
| `F19` | damage lab on the selected destructible | `--debug-damage=` |
| `Shift+F1` | ocean lab: the chapter's sea on sliders, live, with Save into `CSVM/data/ocean_seas.json`. `--freecam` on a sea chapter only, where no flight control reads `F1`. Outside the F13 to F24 debug range so the lab works without the extended keypad | `--debug-ocean=` |
| `Shift+F2` | vegetation lab: the chapter's sidecar entry on sliders (seed and each listed kind's values), a texture pick and a mask brush (left click on the world), applied to the clutter live, with Save into `CSVM/data/vegetation.json` and `CSVM/data/vegetation/<chapter>.bin`. `--freecam` on C1, C1B, C2, C3 or C4 only; the edits draw under Enhanced at Vegetation Quality Rich. Outside the F13 to F24 debug range for the same reason as the ocean lab | |
| `Shift+F4` | cloud lab: the Enhanced cloud shadows' tunes and drift and the volumetric clouds' head taper and deck shares on sliders, live, a red tint, a button stepping the Volumetric Clouds option through off, quarter, half and full for the flight (unsaved), with Save into `CSVM/data/cloud_shadows.json`, or over a generated biome into its own `<biome>_cloud_shadows.json`. A second column holds the volumetric clouds' look on sliders (layer depth, shape, erosion, density, light, march), with its own Save into the chapter's `look` block. `--freecam` only; the shadows draw under Enhanced in a cloudy day mission. Outside the F13 to F24 debug range for the same reason as the ocean lab | |
| `Shift+F5` | lighting lab: the zone's Enhanced sun, ambient, sky and fog tint (the dome with the haze), cloud tint (the deck, the cloud sprites and the whiteout; Shift on any tint's slider moves its red, green and blue together), exposure, Post-processing grade (while Post-processing is on), shadow tune, god rays and the GI ambient floor and SDFGI energy on sliders, live, editing the `gi` layer while Global Illumination is on, else the `clouds` layer while Volumetric Clouds is, else the base tune, with a zone dropdown that holds the world in one zone, a parked plane with heading, pitch and bank, an Entry off switch, a Night switch (the mission lit as a moonlit mission, saved with either Save), and Save to the chapter or this mission into `CSVM/data/lighting.json`, or over a generated biome into its own `<biome>_lighting.json`. `--freecam` over a world with weather only. Outside the F13 to F24 debug range for the same reason as the ocean lab | `--debug-lighting=` |
| `Shift+F6` | biome lab: the generated world's biome profile numbers on sliders beside the file's values; Apply restarts the session on the edit, keeping the camera and the panel, and Save writes the applied profile into `CSVM/data/generated_tiles/<biome>_profile.json`. `--freecam` over a generated world only. Outside the F13 to F24 debug range for the same reason as the ocean lab | `--debug-biome=` |
| `Ctrl+F9` | forest distance lab: the draw bands of the 3D Scenery word the generated forest draws (hero, middle and stand-in reaches, fade starts and per-tree fade shares, thinning and the thinned stand-ins' widening, canopy surface and sheet) and the stand-ins' saturation on sliders, applied live with no restart, the frame and GPU time and each tier's trees and triangles beside them, with Save into `CSVM/data/generated_tiles/<biome>_profile.json` and Reset back to the numbers the forest was built from. Any flight or `--freecam` over a generated forest; it takes the pointer from the flight while open. `F9` holds no flight action | `CSVM_DEBUG_FOREST_LAB` |
| `F18` | anim lab: the def picker. Moved off `F`, which the camera's lock key now owns, the camera polls raw key state, so one key could not serve both (`BL-428`) | |
