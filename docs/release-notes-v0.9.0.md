## CSVM v0.9.0

CSVM is a fan-made remake engine for **Crimson Skies** (2000, Zipper Interactive / Microsoft). It
plays the original game from your own retail install, and neither download contains any game data.

### What you can play

- **The campaign**, with its cabin, briefing and flight-check screens and its cutscene films.
- **Instant Action's** four mission types, free flight, and the **Stunt Race** for one to four
  players, over the Danger Zones or an air race course.
- **Splitscreen Campaign Co-op, Dogfight and Stunt Race** for 2 to 4 players on one machine.
- **Multiplayer over a LAN or the internet:** Deathmatch, team Deathmatch, Capture the Flag,
  Zeppelin vs. Zeppelin, the Stunt Race, and the campaign in co-op. Bots can fill the empty seats.
- **11 aircraft and 8 chapter worlds** in the original's liveries, with the original's weather,
  world animation, music and sound, and **plane mods** that add aircraft of your own.
- **Gamepads, flight sticks, keyboard and mouse**, with both control screens for binding them, and
  an optional Assisted control scheme.
- **PC VR headsets** on Windows, seated, as an experimental mode.

### New in v0.9.0

**Plane mods**

A plane mod adds an aircraft built on one of the stock planes: a 3D model and a short definition
file that names its parent plane and what it changes. A mod plane flies, takes paint, breaks apart,
sits in the hangar and the campaign, and can be flown by bots. A mod goes into `Mods/Planes/`, as a
folder or a zip. In multiplayer every player needs the host's mods with identical files, and a join
that differs is refused with the mod named. `docs/mods/plane-mods.md` in the repository says how to
build one, its cockpit included.

**Hangar**

- **A live 3D plane:** under Enhanced graphics, the plane builder shows a 3D model of the plane you
  are building, with its rockets and paint, in place of the blueprint.
- **Import your old planes:** an **Import** button in the hangar reads the custom planes you saved
  in the original Crimson Skies and adds them to your inventory. Instant Action takes them too.
- **Paint:** a paint pattern brings its company decals with it, and a new plane starts in the
  Fortune Hunters' colours. Paint skins keep the original's shading where the pattern leaves the
  plane unpainted.

**Multiplayer**

- **A host who quits a game in flight** takes everybody back to the lobby instead of leaving the
  guests in an empty world.
- **The start hold:** Esc asks before you leave. A guest returns to the Multiplayer Games list, and
  a host returns everybody to the lobby.
- **The load screen** writes "Waiting for other players" on the chalkboard while the others load,
  and it no longer lets game sound or input through, or opens the pause menu.
- **Game Over:** time, score and Capture the Flag ends post a Game Over line naming the winner, in
  network games and local splitscreen matches alike. A capture posts a score line.
- **In the lobby,** Ready waits until you have picked a team in team modes, and the status line
  names players by their nickname.

**Options**

- **Bracket Size:** a new row on Game Options sizes the on-screen target brackets.
- **Reduce Flashing:** a new row on Game Options turns off the lights that flash with gunfire: the
  muzzles, the rounds in flight and the gun hits. It is meant for players sensitive to flashing
  light.

**Bots**

- AI pilots steer clear of other aircraft when they see a collision coming, so a circling wingman no
  longer flies into a slow player. The original game has no such rule.

**Other changes**

- Under Enhanced, C5's traffic drives the highway too.
- Under Flash and Sonic weapons, the target marker disappears while the wash blinds you.
- A short CSVM logo card follows the engine's splash at startup. Any press skips it.
- The exported build opens its window on the screen, in the mode and at the size you last used.
- The menu screens keep the mouse inside the window.
- Mission loads, the hangar and the first shots of a flight stutter less: weapon models, effects and
  plane previews are prepared ahead of time.

### Fixed in v0.9.0

**Controls**

- The Thrustmaster T.16000M stick and TWCS Throttle are read as flight sticks, so the throttle lever
  and the throttle's buttons can be bound (#437).

**Campaign and co-op**

- In co-op, a player's start slot no longer sits on an AI wingman, who used to crash into them at the
  start (CM03, #422).
- Quitting a Free Flight or a local Dogfight returns you to the screen you started it from instead
  of the main menu (#419).

**Graphics**

- In CM08 under Enhanced, your plane is no longer drawn black beside the zeppelin.
- Under Enhanced, trees and bushes on a slope turned away from the sun darken with the ground.
- Enhanced vegetation no longer grows in the water where an island is switched off (C3, #421),
  inside the rearm and Capture the Flag hangars, or within 5 m of a building (#420).
- The headlight shadows everything in its 400 m beam.

**Menus**

- Enter confirms the name on the Plane Name screen (#413).
- The plane builder's description box scrolls its text with the scrollbar beside it, not over it.
- In C5 multiplayer, the target cycle reaches the rearm station, and under Enhanced it answers E as
  well as R (#397).

**Translated editions**

- Japanese text wraps between characters, in the menus and in subtitles, instead of running off the
  board.
- Japanese menu text draws at the original's size instead of about a fifth larger.
- On a translated install, the starting planes' names, Instant Action's mission names, planes,
  militias, skill levels and labels, and the campaign's flight check, ammo, plane selection and
  scrapbook results labels come from the game's own string table instead of staying English.
- A string-table row's own line break is kept, so German's "Abgeschossene Flugzeuge insgesamt" no
  longer runs together and into its value.
- German Instant Action's instruction above the mission list fits its box instead of overlapping
  the first mission.

**Performance**

- The scrapbook page and its zoomed articles no longer slow the game down; a Japanese article
  dropped to about 10 frames a second while the mouse moved.

This is still an early build. Neither download is code-signed, so Windows SmartScreen warns you the
first time you run the Windows build; the `README.md` inside each download says how to check the
file against the SHA-256 below instead.

### What you need

**Windows:**

- Windows 10 or 11, 64-bit.
- A graphics card with a working Vulkan or Direct3D 12 driver. Below that line the program starts
  and vanishes a few seconds later, at the intro film, with no message; the `README.md` in the zip
  says how to recognise that case from the log.
- A retail Crimson Skies install on the same machine, or the game disc or an image of it. It is
  only read, never modified.
- For VR: a PC VR headset and an OpenXR runtime, such as Virtual Desktop or SteamVR.

**Linux and Steam Deck:**

- x86_64 Linux with a working Vulkan driver (current Mesa for AMD and Intel, or NVIDIA's own
  driver). SteamOS on the Deck has what it needs.
- A copy of the folder a Windows install of Crimson Skies creates, the one holding `ZBD` and
  `GOSDATA` side by side, or the game disc or an image of it. The case of the file names does not
  matter.
- For a flight stick only, the system's SDL2 library (`libSDL2-2.0.so.0`). SteamOS and most desktop
  distributions have it already.

**Both:** about 1 GB of free disk space only if you copy the game files beside CSVM. Nothing else
has to be installed; the .NET runtime the engine needs and the WebRTC library internet play uses
are inside the download.

### Setup

1. Unzip or unpack the download into a folder of its own. The Linux tarball's files sit at its
   root, so make the folder first (`README-linux.md` has the commands).
2. Start `CSVM.exe` (Windows) or `CSVM.x86_64` (Linux). If it does not find your game files by
   itself, it asks for them. Choose **Copy, then play** or **Play**.
3. Pick a mode, chapter and plane in the menu.

On the Steam Deck, add `CSVM.x86_64` to Steam as a non-Steam game, leave the compatibility tool off,
and start it the first time in Desktop mode to choose the game files. After that it starts from Game
mode like any other game. `README-linux.md` has the steps.

**Coming from v0.8.0 or earlier:** unpack v0.9.0 into a new folder. Your saved games, settings and
custom planes live outside the game folder and carry over. Move whatever you keep beside the old
executable into the new folder: a copy of the game files (`CrimsonSkiesGame`, `GAME` or an `.iso`),
`HD`, `HDModels` and `HDSounds` packs, plane mods, a `Courses` folder, a `config.json`, and in
portable mode `portable.txt` and `userdata`.

### Multiplayer

- **Modes:** Deathmatch, team Deathmatch, Capture the Flag, Zeppelin vs. Zeppelin and the Stunt
  Race from the Multiplayer Lobby, with or without bots, and the campaign in co-op for up to four
  players, where guests follow the host through the cabin, briefing, hangar and debrief.
- **Courses:** a Stunt Race host picks a course in the Course box on Mission Options, and guests
  see its title in theirs. A guest who cannot take the host's course, or whose plane the course
  refuses, is told why and cannot stand Ready. A network course race starts from the lobby only.
- **Joining:** the Multiplayer Games list shows the public games on the internet and the games on
  the same network. A guest picks one, or enters the host's join code with Join by Code.
- **Hosting over the internet:** a host gets a join code from the master server, and a guest who
  joins by code needs no router setup on either side. The first time you host on Windows, the
  firewall asks whether to allow CSVM on your network; allow it.
- Every player needs version 0.9.x. A v0.8 build cannot join a v0.9.0 game, and is told so when it
  tries. Each player's graphics options are their own: one player can fly with volumetric clouds
  while another flies without.

### Known issues

Nothing here stops a mission from ending or loses progress. Only the larger ones are listed
here.

**Freeze on NVIDIA**

- **The game can freeze** on an NVIDIA card under Windows: the picture stops, the game stops
  responding and has to be closed, and the graphics card stays busy. It has happened on the
  development PC (RTX 5080) every 30 to 60 minutes of play on some days and not at all on others,
  with Enhanced graphics, Global Illumination and SSIL on (#380). Starting the game with
  `--render-thread safe` on its command line (a shortcut's target, or the launch options in Steam)
  may avoid it, at some cost in frame rate; that is not yet confirmed. If it happens to you, a bug
  report with the log helps.

**Volumetric clouds and global illumination**

- **Cost:** the clouds are the most expensive option CSVM has. On an RTX 5080 at 5120x1440, Full
  costs about 5 to 11 ms of GPU time a frame, less at lower resolutions. On the Steam Deck even
  Quarter costs too much, so leave them Off there. Global Illumination costs a dedicated card about
  1 ms a frame and the Deck 6 to 12 ms, which is why it starts Off on integrated graphics.
- **Not yet checked:** the clouds' current look in a VR headset and their cost at Half and Quarter
  on the Steam Deck (#348).

**C5's new city**

- **Traffic:** cars can drive through each other where two loops cross at a junction.

**VR**

- **Runtimes:** VR has been flown with a Quest 3 only, on Virtual Desktop's runtime and on SteamVR
  through Steam Link. Other headsets have not been tried yet. Hand controllers other than Meta
  Touch and Pico 4 reach the game through the runtime's own button mapping, such as SteamVR's
  binding screen, and the Controls pages name every controller's buttons by the Touch layout.
- **Graphics card:** the VR quality profile was sized on an RTX 5080. A slower card may need a
  lower VR Render Scale, a lower resolution in the runtime, or Original graphics. Global
  Illumination is off in the headset.
- **Shadows:** in the headset the sun's shadows are hard-edged. The engine version CSVM uses makes
  the soft shadow cost more the farther you fly from one corner of the map, and that cost is too
  high for 90 Hz in VR.
- **Cockpit gaps:** the original cockpit models were never meant to be seen in VR. They are very
  simple and have many gaps, so in some cockpits the world is visible through the cockpit, around
  the gauges and beside the Bloodhawk's centre panel, and parts are missing (#207).
- **Starting with VR Mode on** shows the flat window for a moment before the game restarts in the
  headset.
- **The desktop mouse** does not line up with the theater screen. Use a hand controller's laser, a
  pad or the keyboard in the headset's menus.
- **Cutscenes:** something close to the camera at the left or right edge of the picture is cut off
  by the screen's edge. The campaign films play flat on the screen, as they were made.
- **Linux:** VR is Windows only.

**Network play**

- **Co-op hitches under Enhanced:** in two-player network co-op on C5's third mission (CM23) under
  Enhanced graphics, both machines hold their frame rate but hitch now and then, with single frames
  of up to about 0.3 s (#246).

**General**

- **Race bots:** on a course they ride fixed lines through the gates instead of flying them on the
  flight model (#322).
- **Performance:** on the Steam Deck, splitscreen under Enhanced Graphics runs well below 60 frames
  per second, and C3's Rich jungle canopy costs a solo flight 3.5 to 5.5 ms a frame. Vegetation set
  to Original or 3D Scenery Off gives that back.
- **Graphics switch:** the first switch to Enhanced in a session can wait 5 to 10 seconds behind
  its cover screen.
- **Graphics:** some details still differ from the original, among them the ground shadow on steep
  slopes.

### Reporting a problem

Bugs go in an issue through the bug report form at
<https://github.com/Laeresh/CSVM/issues/new?template=bug_report.yml>. It asks for your system
(Windows, Linux or Steam Deck), the build version and the newest file in the `logs` folder beside
the executable, which between them usually identify a fault without a round trip. The page icon
beside the version number in the menu opens that folder. Security problems go through the
repository's `SECURITY.md` rather than an issue.

### Thanks

- Thanks to **@SVMungMan** for the T.16000M and TWCS Throttle report and its logs (#437).
- Thanks to **groundzero0** on Discord for testing the Japanese edition and reporting its line breaks, untranslated labels and text size.

### AI assistance disclosure

This project is developed with the help of AI coding agents. Parsers, engine code and
documentation are AI-assisted and human-reviewed; commit trailers in the repository name the
specific agent and model that did each piece of work.
