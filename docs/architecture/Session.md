# Session

The session-build clusters `GameSession` (`Launch.md`) delegates to. Six sub-namespaces, one folder each, and one page for all of them: `Session.InstantAction`, `Session.Campaign` (the director and the profile), `Session.Roster` (who flies and how each got an aeroplane), `Session.World` (the simulation step and the non-aeroplane things in the world), `Session.Objectives` (the mission script and its rules) and `Session.Career` (the career mode's engine-free state). The module index in `docs/architecture.md` groups the entries by sub-namespace.

One `## src/...` entry per module, body at most 8 lines, 12 for the highest-traffic modules.

Traps do not live here; the rule is in `docs/architecture.md`.

## src/Session/World/SessionSimulation.cs
The session simulation: one plain-C# module owning hold admission and the exact order of flight,
combat, mission, radio, effects and match advancement. `Step(dt)` snapshots eligible AI
membership at entry, then advances incoming fire, projectiles, human aircraft, zeppelins,
emplacements, generators, surface vehicles, captured AI, landing approaches, Instant Action,
campaign, radio, smoke, tags, AI voice and Versus. Authored animation, cutscene presentation,
weather, lens flare, terrain extension and wall-time watches stay outside it, with
`GameSession`. `ISessionSimulationRuntime` is the named recording and production seam rather
than a participant registry. Read `GameSession.cs` for who owns each phase.

## src/Session/Roster/LiveryResolver.cs
Resolves which livery each player flies: the shipped paint catalog and the per-pattern
region-mask library (both lazy and cached), `PatternsForPlane`, and the per-player `SchemeFor`
pick that reads a `SessionSpec`'s `--paint=`/`--paint-color=`/`--paint-decal=` overrides; `CatalogScheme` is a militia pattern's shipped colours.
Constructed once per session build, so a relaunch resolves against the fresh spec. With no
override every aircraft wears `DefaultPattern`, the only pattern covering all eleven airframes;
an AI spawn prefers an explicit scheme, then its own def's `paint_*`, and reaches that default
only when neither is authored. Instant Action enemies are the exception, for the reason
`InstantActionRuntime.cs` gives. Paint decode: [../org/paint.md](../org/paint.md).

## src/Session/Roster/HumanFieldPlanes.cs
Which aircraft each human in the field flies, read off a `SessionSpec`: `PlaneFor(spec, index)`
gives a player their own pick, or the last plane named when the list is shorter, and
`InstantActionOverride(spec, node)` says whether an Instant Action def's one `player_plane` binds
every human (a def read off a file) or is only player 1's pick (the launchscreen wizard's def).
Pure over the spec. The built aircraft's display name is `Flight/Airframe/PlaneRoster.cs`'s.

## src/Session/Roster/SpawnPicker.cs
Resolves each player's flight spawn: `LoadSpawnList` (which list the session walks: the mission's
`ia.json` scenario, a Dogfight's `net.zrd` block, the whole table when `SeatTeams` names a team,
which `PlanTeams` walks by team block, or on `--stage=empty` the `SpawnRing` or whole `SpawnTable`),
`ChooseSpawnBase` (the shared `--spawn=`-or-random index), `ChooseSpawn` (a player's position and
look-at from that list, `PLAYER_INIT`, or the `--pos=` override), `StartState` (the field's throttle
and speed) and `LogSpawn`. Built once per session. Also the plain `IFlightStarts`: `ChooseStarts`
loops `ChooseSpawn` for every session but a splitscreen race or a co-op campaign mission, and
`StartGrid` and `SharedSpawnStarts` take their anchor from here, so this type owns it. Data: [spawns](../formats/spawns.md), [net](../formats/net-spawns.md).

## src/Session/Roster/IFlightStarts.cs
Where every pilot in a session starts: `ChooseStarts(spawns, missionZrdrPath, spawnBase,
playerCount)` returns one `FlightStart` per player, the same `(pos, lookAt)` pair
`FlightController.Setup` takes. Three implementations: `SpawnPicker`, the plain per-player walk of
the mission's spawn list, `StartGrid` and `SharedSpawnStarts`. `HumanFlightAdapter` holds the interface and resolves
the field lazily on its first `Assemble`. Answering for the whole field at once is the point of
the seam, and the constraints that keep it so sit on the interface's own members.

## src/Session/Roster/StartGrid.cs
The abreast starting grid and second `IFlightStarts`: it fans slots symmetrically across one
anchor heading, then lifts the whole field by its lowest terrain clearance. Anchor selection
stays with `SpawnPicker`, preserving mission `PLAYER_INIT`, Instant Action lists, fallbacks and
`--pos`; the heading comes from the anchor's position-to-look-at pair, so `--direction` survives.
Terrain is an injected `Func<Vector3, float?>`, production using `GameSession.GroundSampler()`,
and `startGrid.slotSpacing`/`startGrid.groundClearance` are registered TUNE values.
`GameSession` selects this grid for multiplayer campaign sessions alone; a stunt race starts every
pilot on one point (`SharedSpawnStarts`), and solo and Dogfight keep their own placement paths.

## src/Session/Roster/SharedSpawnStarts.cs
A time-attack race's `IFlightStarts`: every pilot on the one spawn player 1 takes, position,
heading, throttle and speed alike, so every run starts in the same state. The spawn itself is
`SpawnPicker`'s, so the mission list, `PLAYER_INIT` and `--pos` hold. Safe only because racers do
not collide. `GameSession` builds it for a race outside `--det`, which keeps the plain walk.

## src/Session/InstantAction/InstantActionDirector.cs
The engine side of one Instant Action mission, behind `GameSession`'s one nullable `_iaDirector`
field: a plain sealed class that builds no node of its own, so every actor it makes parents under
the handed world root. `TryCreate` takes the wizard's def or `--ia=<path>`; `BuildActors` is the
contiguous actor phase (the chapter's first patrol net, the ace, the wingman fan and its escort
chain, every configured wave built inert at the world origin, each actor's walk seated where it spawns and kept on activation, each actor named on its `AiSpawn.PilotName`: the ace's `ace_name`, a wave's `enemy_name`, a wingman slot's fixed pilot); `Step` ticks the sequencer and activates what it returns; `WireEndConditions` routes each mode's own win signal (none for a multi-seat stunt run, whose race window ends it, whose pilots may rerun in flight and whose lives are waived, so it cannot be lost), the lives
ledger and the wrap-up, which it reaches only through `IaWrapupSnapshot.cs`'s seam (the board `Launch/SessionBoards.cs` builds, or the menu page), snapshotting the four counters at the ending and holding the pilots' seats (not the world, not the cameras) until the hold runs out and the board is due: a win keeps the stick and loses the commands, a loss loses both, and a hull lost inside the hold spends no life and takes no pane. The decoded rules stay engine-free in
`InstantActionRuntime.cs` and `InstantActionWaves.cs`; this class owns every `ia:` log line, and `Scenario`, `IsStuntRun` and `PlayerPlaneOverride` settle the mission's spawn table, its stunt objective and the aircraft it forces on the humans.

## src/Session/Roster/SpectateHandoff.cs
The shared pane handoff for an Instant Action pilot out of lives, a lost campaign human and a race's
pilot with no run left (`RaceSpectate.cs`). `Begin` pins the aircraft (`FlightController.Spectating`),
releases the pane camera (`CameraOwned`) and creates a `SpectatorCamera` at the crash view's last pose;
a pilot still flying also leaves the cockpit view for the spectator's HUD and is held (`FlightControlHold.All`).
It follows the first other rig still `InPlay`, or starts free, with the pilot's own device filter; a
false result means the pane already has a spectator. The pilot's seat keeps the pointer hidden while
it spectates, and its spectator's look writes no mouse mode (`SeatHidesPointer`). `ReleaseControls` drops the hold while the
spectator stays, and `HandBack` undoes all of it on every pane and frees the tracked spectators.

## src/Session/Roster/RaceSpectate.cs
A race's spectators, stepped by `StuntRaceDirector` after the race and its link. In the final run a pane
with no run left (lost, finished, or out at time up) waits `FlightController.CrashCameraSeconds`,
then `SpectateHandoff.Begin` puts it onto a seat still in a run, its target key cycling over those
seats alone; a watcher whose racer leaves its run moves on, one its pilot released stays free. The pane keeps its run HUD alone, over a wreck too (`FlightController.SetSpectatorHud`), naming the racer followed.
A guest watches through the copies it flies. Nothing is handed over before time up, onto nobody, or to a bot.
`RaceCompleted` releases a held stick, so R reaches the board however the race ended. A finished
aeroplane cannot ram: a race keeps every body off the aircraft layer (`race-presence`). `HandBack`
runs at the top of every new window (`StuntRaceDirector.Rerun`).

## src/Session/InstantAction/IaWrapupSnapshot.cs
What one ended Instant Action mission hands its wrap-up. `IaWrapupSnapshot` is the final numbers,
read once at the ending and flattened to strings and photograph records so it outlives the session;
it travels to the Original presentation's page inside `UI/Menu/MenuReturnDestination.cs`.
`IIaWrapupBoard` is the in-flight board as `InstantActionDirector` drives it: the launch builds a
`UI/Screens/IaWrapupBoard.cs` behind it, so the director never names a screen. Read
`InstantActionDirector.cs` next.

## src/Session/InstantAction/InstantActionRuntime.cs
Owns one Instant Action mission's actor set: the loaded `InstantActionDef`, the ace's spawn draw and
rating, the wingmen's fan placement, each wave's per-member draws, the objective-zeppelin selection,
and the mission's end with the decoded `WrapupHoldS` that `Advance` spends before the `WrapupDue`
cue for the board; a race's `WaiveLives` makes every death free and leaves the def's count. The static, engine-free helpers `InstantActionDirector` calls are here
(`ChooseAceSpawn`, `RepresentativeRating`, `WingmanSlotFor`/`FlownWingmen`, `RandomPilotStats`/
`ResolveWaveAccentId`, `VoiceAccentIds` (voice prewarm), the zeppelin lookups, `ShotPercent`).
The end half holds no engine type and calls no `GD.*`, like `VersusMatch`, and the director owns
every log line about it. Format and decode: [../formats/instant-action.md](../formats/instant-action.md).

## src/Session/InstantAction/InstantActionWaves.cs
The decoded wave sequencer's own selection, trigger and geometry logic (`FUN_0045b9d0`): pure
state over `Start`/`Step` calls, in the shape of `GeneratorCycle`, pinned off-engine by
`CSVM.Tests/InstantActionWavesTests.cs`. `InstantActionDirector.BuildActors` builds every
configured wave's members inert at the world origin, then calls `Start()` and activates whatever
it returns; the director's `Step` ticks this once per sim step, and its `ActivateWave` resolves
the spawn draw against every live human's current position before activating each member. Format
and decode: [../formats/instant-action.md](../formats/instant-action.md).

## src/Session/Objectives/ObjectiveScript.cs
One mission's `objectives.zrd`, parsed into the typed shape `ObjectiveGraph` runs. `Load` takes a
mission zrdr scope and yields an empty script for a mission with no file, which is what every
Instant Action and multiplayer stub amounts to. Two parser rules are the original's and are what
keep the shipped data honest: blocks are read `OBJECTIVE1`, `OBJECTIVE2` and stop at the first
missing number, and every directive is found by exact name over the block's flat alternating
list, so a truncated or misspelled key lands in no field and stays dead. The four target
directives and `SET_HELP_LABEL` read `Flight/Weapons/ObjectiveTarget.cs` values, where a nested list is ONE
path keyed `parent/child`. Format and decode: [../formats/objectives.md](../formats/objectives.md).

## src/Session/Objectives/ObjectiveSites.cs
The flown mission's flagged target sites, offered to each player's `TargetPool` carrying the flag
their own record authors: `CollectFlagged` runs once per `TargetFlag`, over `targets.zrd`'s
`objective` half (the Enemy cycle) and then its `other_target` half (the Non-Aircraft cycle), the
curated list admitting a mission's chosen structures and no other destructible. A campaign director's script edits both with
`ADD_`/`REMOVE_`; the director-free constructor is what Instant Action and the multiplayer modes
take, their table unedited, and the empty stage's Capture the Flag arena passes its own node finder. World SITES only, one `Flight/Weapons/ObjectiveSite.cs` per `ObjectiveTarget.Key`, re-read every frame so
a site tracks a moving node (a replacement measured by its gamez model) and reads `Live` off its `DestructibleRegistry` state and whether its node is switched on; a roster block that flags itself
rides its own aeroplane. Under Enhanced a match's rearm base flagged only `other_target` is marked `AlsoObjective`, a remake-only second place on the Enemy cycle. `Sides` lets a team mode label, place or hide a key. Bound by `GameSession`; [../org/targeting.md](../org/targeting.md).

## src/Session/Campaign/CampaignHumanField.cs
Engine-free objective rules over every joined human, represented by `HumanState` position, captured
group, and wreck state. `CampaignDirector.World.SnapshotHumans` is the sole producer, over every
seat: a guest flown elsewhere is read at its buffered pose, one read-behind late, and its wreck is
the one its own death report plays. `Travelers` uses the nearest human, so approaching succeeds on
the first arrival and departing on the last exit; wrecks keep reporting their positions.
`LiveInGroup` counts non-wrecked humans in a captured group and ignores cutscene inertia. The
scripted player stays a separate P1 identity for authored `player` tokens, roster leaders and
anchored net trailers. Rules are pinned by `CSVM.Tests/CampaignHumanFieldTests.cs`.

## src/Session/Campaign/CampaignDangerZones.cs
A campaign mission's own danger zones: the `dzpathN` names its `objectives.zrd` authors inside
`DANGER_ZONES_COMPLETED`, narrowed by the mission's `dzones.zrd` `disable` list and resolved
against the world's gate geometry, with `Load` answering null when a mission arms none. The same
file's `objective_numbers` and `nosnapshot` ride on each armed zone and `TryZone` answers them: that
number is the zone's completed-objective bit and names the scrapbook photograph it writes. A zone is
a route ribbon plus a material-matched pair of gate polygons, crossed by a segment passing inside
each in either order, the rule `Flight/Modes/StuntMission.cs` reads off `ia.json`'s zone list; the two differ by authoring surface, not by mechanism. Crossings are tracked per human, each with its own previous position.
Gate decode: [../formats/missions.md](../formats/missions.md).

## src/Session/Campaign/CampaignSnapshot.cs
The campaign Danger Zone photograph through `Flight/Modes/DangerZonePhotograph.cs`, written into the flying profile's
directory under the `Snap_<mission>_<objective>` name a capture row resolves against. `Window` frames the pane's
centred 4:3 part, a wider pane's flanks dropped, and the file is the 640x480 every retail photograph is. `Stage`
requests one zone's still on the crossing frame, and a worker writes it under a `.PN_` pending name when the
frame lands. `Commit` sweeps ids 10 to 31 at mission end, keeping them under their scrapbook names on a win and
deleting them on a loss (the original's two-step); a still landing after the sweep takes the verdict left for it.
`Flight/Modes/StuntCapture.cs` is the other camera: an Instant Action run has no mission slot or objective to be named
by. Rows and gate: [../formats/campaign-screens.md](../formats/campaign-screens.md).

## src/Session/Objectives/ObjectiveGraph.cs
The objectives runtime over a parsed script, pure state over `Step` calls in the shape of
`InstantActionWaves`: no Godot type, no logging, pinned off-engine by
`CSVM.Tests/ObjectiveGraphTests.cs`, with `CampaignDirector` owning every log line about it.
Implemented as decoded, shipped quirks included: the four states per objective, at most one
completion per tick from a rotating scan, dependency gating on an AWAKE target, the wake
executor's truncating early return, the nap that clears a completed flag, and the condition
families' OR, whose `DEDG` arm also widens the watched group's engagement volume on every tick it is tested. Four endings reach it, three from the script and `NotifyDockingComplete` from the
animation. `Replicate` hands the graph to another machine's: it then evaluates no condition and lets no timer expire, and changes only through the `Apply*` calls that replay the host's events, each running the same bookkeeping the host's own transition ran; a transition replayed late starts its private timer, nap and countdown that far along, and the replicated step runs those clocks pinned at zero. World seam: `IObjectiveWorld`. Decode: [../formats/objectives.md](../formats/objectives.md).

## src/Session/Campaign/CampaignDirector.cs
The engine side of one campaign mission and the sibling of `InstantActionDirector`: a plain sealed
class building no node of its own. `ResolveSpec` runs in `GameSession`'s constructor and turns a
`--campaign=<profile>:<seq>` position into a chapter and mission; `BuildRoster` plans and spawns
the `aiv` blocks through `CampaignRoster.cs`, seating each netted one's walk where it spawns, and a wake moves an off-path block by its net's trailer (`AiNetFollower.Carry`); `Attach` arms the graph once every runtime a
directive can touch is up; `BindCallbackHost` takes the `CALLBACK` slot ahead of the generator
runtime's, where 801 to 803 reactivate the lowest-numbered still-deactivated Black Hat of their
family, CM19's only launch path; `WarpDrawn` raises the world stream's `WARP_VEHICLE` pick, and `TakeWarpsFromHost` makes a guest director wait for the host's instead of drawing; 968 takes C4/M03's escorting wingman out of the world as that mission's docking film says her name, and a `TRAVELERS ... DELETE_ON_SUCCESS` takes the aircraft it counted out for good (`Removed`); `Step` runs the graph, the escort repair, the music and the danger-zone tracker, whose completed zones photograph into the profile through `CampaignSnapshot`, raise the flight's praise line through `WorldInputs.DangerZoneSpoken` and make `DangerZoneMask`, the id 18 to 30 half of the completed-objective mask. The
nested `World` is the `IObjectiveWorld`, a directive with no seam here a named no-op, and `WidenGroupEngagement` is where an awake `DEDG` reaches its group's live members; `Memento` is the picture the flying profile hangs, which the pause sheet's own slot takes; mission end records the attempt, folds the persist log into the profile and holds before the cabin behind `LeavingFade`, the ramp `UI.Screens.MissionEndFade` paints. A replicated graph's end builds the result and holds the world the same way but records nothing, since the attempt is the host's; `HasStore` says whether this director writes a profile at all, which a co-op guest's never does. A guest's `TryCreate` binds `wingman_1` from the host's co-op wingman word (`CoopWingmanOf` writes it), never from its own default profile, and takes the host's persist log (`CoopPersistedOf` writes it) into its in-memory profile, so its world opens on the host's wreckage. A human's death under the loss rule pins that aircraft `CrashIsFinal`, so neither the respawn button nor its prompt reaches the wreck. `WakeGenerators` is `--wake-generators`' whole-credit grant and `TraceObjectives` the parent-driven clock's objective trace. Debrief: [../org/debrief.md](../org/debrief.md).

## src/Session/Objectives/NetDirectorLink.cs
The objectives graph over the wire, a static pair of calls with no state of its own. `Publish`
subscribes to the host's graph and sends every event it raises (a transition, a settled completion,
the countdown's expiry, the decided ending and the mission's end) as one reliable
`DirectorTransitionMessage` stamped with the host's clock, in the order it was raised; `Follow`
replicates a guest's graph and replays each arrival through the graph's `Apply*` calls, through
`NetDirectorCatchUp` when one is given. Cutscene codes are never sent: a guest's own animation
runtime raises them from the definitions its replayed `WAKE_ANIM` starts. The replay and derive
mapping, and the code and id layout: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/Session/Objectives/NetDirectorCatchUp.cs
A guest's catch-up on a director event that arrived late. The lateness is the guest's shared clock
minus the event's host stamp, never negative. It applies the event with that lateness, so the
graph's timers start as far along as the host's, and sets it on `WorldSounds` and `MissionRadio`
for the event's sounds. It then has `AnimRuntime.CatchUp` step the instances the event started.
`Enabled` off is the suite's control. What is advanced and what is not:
[../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/Session/World/NetWorldLink.cs
The host-owned world over the wire, one per network session. `Admit` names each AI by its roster
ordinal: the host hooks its fire, death, hull and presence; a guest gives it a pose buffer and
claims its own seat's rounds. `StepSends` sends every host AI on the seat cadence and every zeppelin
and hull path each half second. `FollowZeppelins` puts a guest's zeppelins on those samples by
placement index, `FollowVehicles` its hulls by spawn index and `NameKey` hash plus the host's
`WARP_VEHICLE` picks, and `FollowGenerators` has it build the host's generator launches at the
host's ordinals. Pools go out off `DestructibleDamaged` at once and `DestructibleChipped` once per
seat tick, and apply through `ApplyReplicatedHealth`. `FollowVoice` relays each `AiVoiceRuntime.Raised` by ordinal as world event 7, which a guest hands to `TakeRaise`, and feeds a guest's hull events to `TakeHull`. Layouts: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/Session/World/VersusDirector.cs
The engine side of one Dogfight (`--vs`), split screen or over the wire, the sibling of `InstantActionDirector` and `CampaignDirector`: `TryCreate` builds the `VersusMatch`, teamed off the lobby's seats, ahead of the roster, and `Wire` feeds it every seat's Downed report (reported to the host on the wire; scored here in a local match, which posts the death lines too), sets each pilot's crash-cam respawn (a bot seat's never waits for Fire Guns, whatever Auto Respawn says) and builds the `VersusSpawnRotation` of the host or the local machine, which relaxes its one-living-seat-per-point rule for a field larger than the table rather than failing. Having a wire and having a seat roster are separate questions: a local match with bots holds a roster and no wire, and decides its returns, scores and rematch itself.
`WireSpawns` puts placement on the wire under one rule: the OPENING spawn is the shared seed's walk over the mission table and crosses no wire, while every later return is GRANTED by the host's single rotation, a table entry every peer applies through the call the owner would have made (`SpawnsTaken`, `SpawnEntries`). `WireMatchState` makes the host the only writer of the match: the clock, both limits and the ending go out as one reliable message, change-driven plus a `MatchStateCadence` tick that carries the host clock into every guest's `NetClockSlew`, and a guest hands its match over, its rematch the host's (`RematchIsTheHosts`). `ScoreDeath` is the host's one scoring site; it sends the scores, then the death notice every machine posts once, and the ending only after the scores that settled the round. The scoreboard itself is never sent. The ending carries the winner the host ranked (`VersusMatch.Winner`), and every machine posts the ending into each local pane as its end turns to one: a lost hull's lines, reason 4's "Game Over:" over "No Enemies Left", and for a time or score end "Game Over:" over the winner named from that state, never a guest's own ranking (`HudMessages.PostResult`, worded by `VersusMatch.NameOf` with the seat's `NetSeats.SeatName`). A draw rides as `MatchStateMessage.DrawWinner`; a state that names no winner, an older host's, leaves "Game Over:" alone. `DecidedWinner` is that same winner for the results board, `VersusMatch.Winner` on a host, a local match, or a guest of an older host. A local match, with no state to send, decides the same ending in `StepMatch` (`DecideEnd`, the host's one end ranking) and posts the same lines, a seat with no callsign named by its player tag as the board names it.
`StepMatch` advances the clock, holds a pilot out of lives spectating (`VersusMatch.OutOfLives`), posts its lives line, and in a Deathmatch flies each bot with no target at the nearest enemy (`Flight/Ai/DeathmatchBotObjective.cs`, `BotObjective` turns it off); the session steps the flags and the rearm bases ahead of it. Where the session hands it `LandOnScores` (a lobby match whose host lands on Game Scores, which builds no results board and arms no rematch key), it counts `EndHoldS`, the original's five seconds, of the ended world flying on and then lands once, the count starting again whenever the match runs again; a guest's count starts when the host's end message completes its match. Any other match's results board (`RaiseBoard`) rises on the same count, and its rematch key does nothing until then. `WireFlags`, `WireZeppelinVersus` and `WireRearmBases` open `FlagRuntime.cs`, `ZeppelinVersusRuntime.cs` (whose return is a `SpawnAtMessage` and whose Restart leaves for the lobby rather than rerunning on burnt hulls) and `RearmRuntime.cs`, whose rearm nodes the world or the empty stage's arena holds. Decode: [../org/multiplayer-scoring.md](../org/multiplayer-scoring.md).

## src/Session/World/FlagRuntime.cs
Capture the Flag in a network match, built by `VersusDirector.WireFlags` for a `--ctf` launch: one
`FlagMatch` flag per lobby team whose `cs_flag_n` the mission world, or the empty stage's arena, holds. Each machine checks its
own seats and asks the host (`FlagRequestMessage`); the host decides, scores through
`VersusMatch.AddScore` and sends its `FlagTableMessage`. Every machine moves the props from the
changes, hangs the carried flag under the holder's `cf_light`, speaks the `snd_CTF*` lines and posts
the flag rows and a capture's score line, read once the capture is scored there. A death, a drop or `Eject` (the console's `ejectflag`, relayed by the host) floats a
flag everywhere, and the host sends it home when the throw runs out. `SideOf` labels the three
markers, and the carrier carries its tag. `StepBots` hands the host's bots `Flight/Ai/CtfBotObjective.cs`'s orders (`BotObjective` turns it off). Each carried flag has a `FlagBanner.cs` it hangs on the carrier. Decode: [../org/multiplayer-ctf.md](../org/multiplayer-ctf.md).

## src/Session/World/FlagBanner.cs
The carried flag under `GraphicsMode.Enhanced`, one per team's carried flag, built by `FlagRuntime`
and towed by its `Carry` and `Loose`. Each frame after the flight rigs it reads the mount's drawn
pose: a chain trails the tow point, each point one segment behind the one ahead, drawn as a tow line
and a banner in the billboard's texture whose shader ripples faster with airspeed. Under Original,
or with the flag not carried, it draws nothing and the billboard draws. `Follow` is the chain step a
suite drives. Rule: [../org/multiplayer-ctf.md](../org/multiplayer-ctf.md), "Towed banner".

## src/Session/World/StuntRaceBots.cs
The stunt race bots a machine flies, built by `StuntRaceDirector.Wire` beside the race: one
`Flight/Ai/StuntBotObjective.cs` per bot seat with a run of the course, stepped ahead of the seats.
It sets each bot's `AiPilot.RailPace` and decides every zone end's run once at build, against the
built world, for every bot, at the slowest and the fastest bot's pace. It steers each bot for its next zone, starts the ribbon run, and starts a completed run again while
the window is open. On a course each entry's `Route` is its own line, so the bots fly the sequence
in order and shoot what blocks a line as they do a zone's route; a `StuntBotStart.Join` order locks onto the line at once. The run's own gate test counts every zone, so the race and a network host hear a
bot as any seat. Each bot's approach is drawn on its seat's own seeded stream, apart from the fluffs.
`BotObjective` turns the objective off. Rule: [../org/aiPilot.md](../org/aiPilot.md) "Stunt race bots".

## src/Session/World/BotOrderLog.cs
Which bot order changes a team mode's host step logs: `Admit` notes a bot seat's reason each step
and answers true when it changed and the seat still has one of its `LinesPerSeat` lines left, so a
long match does not log every run. `FlagRuntime.StepBots`, `ZeppelinVersusRuntime.StepBots` and
`StuntRaceBots.Step` share it in one shape: only the host steps a bot (the two team runtimes guard
on the host, and a guest builds no `StuntRaceBots`, since only the host gives a bot a pilot), a
loop over the bot seats the machine flies, each runtime's own `BotObjective` switch (a suite control turns it off), and one
"bot seat {seat} {why}" line, the switched-off reason being `ObjectiveOff`.

## src/Session/World/ZeppelinVersusRuntime.cs
Zeppelin vs Zeppelin in a network match, built by `VersusDirector.WireZeppelinVersus` for a `--zvz`
launch over the `MP3` world's `ZeppelinRuntime`: hull 0 goes to the first side's lobby team and
hull 1 to the second (`SetTeam`), both broadsides engaged with rounds named for their hull and both hulls' turrets awake. Off
`PartDestroyed` the host scores each gas bag to the seat whose hit killed it; every machine speaks
the gas bag line. `ZeppelinKilled` ends the match on the host. `RespawnPoint` is the host's return
and `SideOf` labels each hull's marker and rearm base. `StepBots` notes each hull's last attacker
and hands the host's bots `Flight/Ai/ZvzBotObjective.cs`'s targets (`BotObjective` turns it off).
Decode: [../org/multiplayer-zvz.md](../org/multiplayer-zvz.md).

## src/Session/World/RearmRuntime.cs
The multiplayer rearm bases in any Dogfight, built by `VersusDirector.WireRearmBases`: the world's
`rearm_node_n` (or the empty stage arena's) serving lobby team `n`, or in Zeppelin vs Zeppelin each hull's `zep_rearm_node_n`
serving its side while the hull lives. Each machine steps only the seats it flies through
`RearmBases`, and on entry calls `FlightController.Rearm` and posts "Rearmed!" in the seat's own
pane. The restored ledger reaches every other machine in the next `0x40` damage report, where a
hurt copy reading full again takes its stages off. A bot's `Flight/Ai/AiRearmOrder.cs` is updated
there after the restore check, with its pylons, its hull, the nearest serving base and the restore.
Decode: [../org/multiplayer-rearm.md](../org/multiplayer-rearm.md).

## src/Session/World/NetCutsceneLink.cs
The cutscene skip over the wire, one per network session with a cutscene host. On the host it
broadcasts every skip `CutsceneController.Skipped` reports, its own and the guests' asks it took,
and takes an ask only from the machine that owns the seat. On a guest it binds `SkipAsked`, so a
skip input sends the ask and ends nothing locally, and hands each skip the host sends to
`TakeSkip`, which ends only the episode the key and ordinal name. Layout and episode naming:
[../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/Session/World/NetChatLink.cs
The in-flight chat over the wire, one per network session. `Open` puts the entry under a seat's
prompt, `Submit` posts the echo and sends the line: a guest's to the host, which forwards an
all-chat to every machine and a team line only to machines flying a seat on the typist's lobby
team, once each. `TakeKey` is the typing seat's keys, and `HoldsKeyboard` keeps that seat's
flight keys idle until every key pressed into a line is up. A line whose first word is the original
console's `ejectflag` is no chat: it runs `EjectFlag` for the typist. It owns the machine's
`Flight/Hud/FlightChat.cs`. Layout: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/Session/World/StuntRaceDirector.cs
The engine side of one stunt race, split screen or over the wire, the sibling of `VersusDirector`.
`TryCreate` runs ahead of the roster: a stunt run races with a second seat or as a lobby Stunt Race,
in the window the launch asked for (zero under `--debug-scoreboard`), and opens SessionNet's
`NetRaceLink` on that race. `Wire` builds the bots, the spectators, the board's exit and withheld
restart (`--debug-race-end` poses a split screen board as a network one's) and the best times.
`StepBots` runs before the seats, `Step` after them. `Rerun` opens a new window on every local
seat; a guest's waits for the host's call through the link.

## src/Session/World/NetRaceLink.cs
A stunt race over the wire, one per network race session, opened before the roster so `Feed`
takes each local seat's run. The host's race follows its own seats and takes each guest's
`RaceRunMessage`s, dropping a spoofed seat, another window, a repeated start or approach or a superseded run;
`Step` sends every changed racer's line, then the clock once a second and on each change of phase.
A guest's race is a `StuntRace.Replicate` copy fed by those lines and that clock. Its opening
catches up to the host's by the reading's lateness, and `CatchUp` skips each local seat's count
alike. The host's `CallRerun` opens a guest's next window through `Rerun` ahead of its lines, `Leave` sends a guest's leaving (`GuestLeft` on the host) or an ended race's return to the lobby (`LobbyCalled` on a guest), and `SeatLeft` marks a departed seat's racer on every machine. `Feed` also sends each local course pylon touch, which the host relays; a remote touch reaches only `TouchShown`, the course visuals' cut. Layout: [../org/multiplayer-messages.md](../org/multiplayer-messages.md). Read
`Flight/Modes/StuntRace.cs` next.

## src/Session/Campaign/NetPositionalStartLink.cs
The landing rows, the ladder switch and the code-raising range gates over the wire, one per network
session with any of them bound. On the host it sends each row start, holder change and gate verdict
from `LandingApproachRuntime.Started`, `LadderSwitchRuntime.HolderChanged` and
`RangeGateAuthority.Decided`, and gives a guest's copy the held auto-land button that seat's own
machine reports. On a guest it replicates both runtimes, starts the row the host named for that
seat's rig, takes the host's holder, answers each gate with the host's verdict, and `Step` reports
its own seats' held button when it changes. Kinds and replay mapping: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).

## src/Session/Campaign/CampaignProgression.cs
The campaign's progression rules over a profile: recording one mission attempt with the original's
best-of merge, raising the position, and granting the aircraft awards. The position is a single
monotonic integer that only a completed primary objective raises, because `cm_sequence.zrd` is a
flat list with no predicate and no alternates. `Record` also works out what a mission pays, since
the reward table is gated on what the profile has already banked, and reports it back through
`MissionRecorded`. The four-attempt skip offer is raised here and answered by `AcceptSkip` on the
screen that shows the result. `AirframeCount` fixes the kill tallies' width. Reward table:
[../org/hangar.md](../org/hangar.md).

## src/Session/Campaign/CampaignMementos.cs
The pictures a campaign profile may hang on its cabin wall: the executable's own award table (name,
the mission that awards it and which bit of that mission's merged objective mask admits it) and the
rule that reads a profile's records to say which rows it holds. Seven rows carry no mission and are
held from the first frame, so a chooser is never empty; `Current` answers what an absent or unknown
stored name draws as, and `Bitmap` is the truncation the drawn file name takes. `BitmapFor` is the
one name the cabin wall, the pause sheet and the campaign load screen all draw, so a chosen picture
cannot reach one and miss another. The table, its addresses and the row it can never admit:
[../org/pause-screen.md](../org/pause-screen.md).

## src/Session/Campaign/CampaignProfileStore.cs
JSON persistence for one campaign profile under `user://Profiles/<folder>/profile.json`, after
`ScoreStore` and `CustomPlaneStore`: funds, owned planes with their ammunition and ordnance picks,
each mission's latest and best-of record with its failed-attempt counter, the completed-mission
count, granted awards, the chosen memento and the destruction log. An owned plane names a build in
`user://Planes/` rather than copying it; one on a plane mod adds `modAirframe` beside its parent's id, and `OwnedPlane.ModIn`/`FlownNode` fly the parent while the mod is missing, never rewriting the id.
A field a file predates reads at rest. The folder is the identity: `Save` writes a loaded profile back to its `Folder`, and a file whose `"name"` points at
another folder (a copy, a hand rename) is read under the folder's name with a warning. `ForSession`
is a launch's store, `--profiles=` or `user://Profiles/`. Format: [../formats/saved-games.md](../formats/saved-games.md).

## src/Session/Campaign/CoopPlanePool.cs
The rule that settles a co-op campaign sortie's own plane picks, for splitscreen seats and network
guests alike. `Resolve` runs the picks in seat order: a seat keeps a pick no earlier seat holds,
compared by name, and otherwise takes the first free plane, else `Stock` (the shared stock
Devastator, `StockAirframe`), so on a same-moment clash the earlier seat wins. `Wingman` comes after
every human: its saved plane while no seat holds it, else the first free plane, else `Stock`.
Engine-free: the host settles, and the wire carries only the answer. Wire: [../org/multiplayer-messages.md](../org/multiplayer-messages.md).
Coverage: `CSVM.Tests/CoopPlanePoolTests.cs`.

## src/Session/Campaign/ChapterCinema.cs
Which film plays before a campaign chapter, and the one handoff to the passenger cabin that
follows it. The chapter is `seq / 5 + 1` over the profile's own position, so no screen passes a
chapter number in, and chapter N plays `chapN.mpg`. `CampaignCabinPage.MapPinCount` reads the same
story chapter for the cabin map's pins; `CampaignSequence.Chapter` is a different number, the world
folder. Its skip set is its own `Keys`. Playing is a `Video/CinemaHandoff.cs` `CinemaPlay` the caller supplies, `LaunchAudio.PlayCinema`
being what it is handed, which leaves the film to `UI/Screens/CinemaScreen.cs` and keeps every decision here
testable with no engine present; the cabin opens through that file's `Once`. `Launch/ProcessMenu.cs` holds the process's one instance and hands it to `Menu/CampaignFeature.cs`, which is how both presentations' cabin doors reach it (`UI/Campaign/CampaignFlow.cs`, `UI/Menu/Original/OriginalCampaignScreen.cs`). A co-op guest's `Play` plays the chapter its host named and leaves the latch alone, and `Stop` (`LaunchAudio.StopCinema`) ends it when the host's film ends. Films: [../formats/cinemas.md](../formats/cinemas.md).

## src/Session/Campaign/ClosingCinema.cs
Whether the campaign's closing film plays before the scrapbook a flown mission opens, and the one
handoff to that book. The gate is the mission just flown, its result and its story position: a win
on the campaign's last mission plays the film, first flight and replay alike, and any other ending
reaches the book with no film, which is what the original's own script does when its gate callback
answers false. Nothing is latched and completion state decides nothing, so the flown result travels
with the menu return (`Menu/MenuReturnDestination.cs`). The film is the `FinalCinema` layout row's
name and its `Keys` are Escape and the left mouse alone, narrower than `ChapterCinema.cs`'s on
purpose; playing is a `Video/CinemaHandoff.cs` `CinemaPlay` (`LaunchAudio.PlayCinema`) whose `Once` opens the book, and `Launch/ProcessMenu.cs` holds the one instance and hands it to `Menu/CampaignFeature.cs`. A co-op guest's `Play` has no gate, since the film is its host's, and `Stop` ends it with the host's. Films: [../formats/cinemas.md](../formats/cinemas.md).

## src/Session/Campaign/CampaignPersistLog.cs
The cross-mission state log: what a campaign mission left destroyed, carried into later missions
of the SAME chapter, keyed by chapter, by the capturing mission's story position and by gamez node
index. `Capture` reads the live world through the pool the hit path damages; `Through`/`ApplyTo`
take the position of the most recent earlier mission of the chapter and carry only what positions
at or before it captured; `AnimRuntime.CarryState` re-applies the states silently, so a later hit
on a carried kill is a no-op. Only `PERSIST_LOG` defs are carried; the readers are where that flag
is authored, and `AnimProgram` hands it to whichever def its dedup keeps. The prohibitions on the cut and on the replay path sit on the members they
bind. Decode: [../formats/saved-games.md](../formats/saved-games.md).

## src/Session/Campaign/CampaignLoadout.cs
The bridge between a campaign profile's stored picks and a flying aircraft's fit: one `OwnedPlane`'s
ammunition and ordnance arrays as the `LoadoutChoice` a launch hands the session, which
`Loadout.Bind` lays over the aircraft's base fit. Engine-free, and both encodings are the campaign
screens' own rather than the original's undecoded per-pylon ordnance id, so an unset pylon is left to
the base. `PylonRow` is the one decoder of the stored one-based value; a cell travels as a cell (a
wing and an ordinal), never a pylon number, since which pylon a wing's second cell is depends on what
the aircraft hangs. The same reading serves an exported `CustomPlaneDef`, which is how a campaign
plane flown from Instant Action carries its fit, and a co-op seat's `Net.CoopFit` (`For`, `FitOf`). [../formats/campaign-screens.md](../formats/campaign-screens.md).

## src/Session/Roster/AirframeSwap.cs
The three `CALLBACK` codes that hand the player a different airframe in mid mission, and what each
names: the def, the planes.zbd node, an optional award template, and whether the rebuild draws
shipped skins. `AirframeSwapOrder` is one raised swap (airframe, raising root, episode owner) and
`AirframeSwapResult` says whether an aircraft was replaced and which one left the world. A swap is
always to the player's OWN rig; what it does not rebuild is stated at the request record.
`AirframeHandover` splits what a capture carries: the captured livery rides 966 and 967 (966 falls
back to `bhatwarhawk`'s scheme with no live rig), its damage and roster group 967 alone. Callback table: [../formats/anim-definitions/cutscenes.md](../formats/anim-definitions/cutscenes.md).

## src/Session/Campaign/CampaignRoster.cs
The engine-free half of the campaign roster spawner: `CampaignRosterPlan.Build` turns
`AiSkills.LoadRoster`'s blocks into one `RosterSpawnPlan` each, resolving the def behind a block
name, its `mode`, its player airframe and the chapter's `AiNet` for an authored `netids`. The
decoded fork lives here and nowhere else: `Escorts` is `mode wingman` with no authored net, `Net`
is any authored net the chapter carries, and a plan never has both. `ApplyPlan` is the
after-the-spawn half (volumes, maneuvers, gunner ratings), shared by the campaign placement and
the generator launch so the two cannot drift; `BuildGeneratorTemplate`/`ResolveGeneratorLaunch`
serve the enemy generators, and `WidenForDedg` is the one write an awake `DEDG` makes to a member's activation radius. Nets and modes: [../org/aiPilot.md](../org/aiPilot.md).

## src/Session/World/ScriptedPathVehicles.cs
One campaign mission's scripted-path vehicles. `Place` binds a spawned body to its authored
`ScriptedPath`, snapping it onto waypoint 0 facing down the first leg and freezing it there;
`Release` is what `START_TAXI` calls, and `Step` drives each follower and writes its pose onto the
body, or hands it to the caller's `setPose` where a simulation of its own owns that pose. A
finished vehicle raises its handoff callback with the speed the path left it at and leaves the
registry. The following law is `Flight/Ai/PathFollower.cs`, the route `Mech3/ScriptedPath.cs`.

## src/Session/World/SurfaceVehicleRuntime.cs
Builds and steps a mission's surface vehicles, the `mode ship` blocks (`patrolboat`, `t_truck`)
with no player airframe: each is a copy of the chapter's library-root model under the world root
at its authored spot, its height read off the water, indexed on the world runtime so the chapter's
definitions anchor on it and register its destructible pool. `GameSession` builds one lazily for
the roster phase and the generator block; `SessionSimulation` steps it after the generators that
may launch another hull. A plane reads it as `Flight/Weapons/ISurfaceVehicles.cs`. `CollectVehicles` offers every hull to the aim assist's vehicle list
([../org/aim-assist.md](../org/aim-assist.md)); `Projectiles`/`Weapons`/`Voices` arm and voice its gun on the attack radius `AttackRadiusOf` resolves in the engine's own write order, the block's and net's slot over the def's `attack` over the decoded 400 m default and never a zero reach ([../org/aiPilot.md](../org/aiPilot.md)); `Strings` names it, slot 20 else the def's title into `MarkerName`.
A guest's `Replicate`d runtime puts every hull it holds or spawns on the host's samples. Read `Flight/Ai/SurfaceVehicle.cs` next.

## src/Session/World/CutsceneController.cs
The host a story mission's intro or landings definition raises its `CALLBACK` codes to, and the
session state those codes describe: the world and objectives held, the chrome off and the view off
the aircraft, the humans out of flight with the episode owner posed on the staged `player` marker
and the runtime's range gates reading where they last flew rather than where the film puts them,
the AI parked (at the start of a mission of any type, and again before any intro plays whether or not its own data authors 913, lifted by code 914 from whichever definition the mission bootstraps), the mid-mission airframe swap, the re-placement, the clearing of every round still in flight, and one restore at the definition's end or at a skip, refused once the mission has ended under the episode so the leaving fade keeps the film's shot. It also owns the held-input fast-forward (`Mech3/Anim/CutsceneFastForward.cs`), scoped to the episode's call closure and offered only where no skip is armed. A `Node`
only so it can tick last in the frame, after the animation advance that poses `camera1`. Which
definition and which human an episode belongs to is the slot `Own` claims, not the raiser of the first code; an episode nobody claimed belongs to the scripted player, the host's first seat on a network guest. That human's own airframe is staged into the animation runtime's node table as the episode takes the session, so a hookup resolves the landing pilot's aeroplane rather than the seat that was staged at the bind. `BeginScripted` opens an episode no definition owns, the career's trapeze launch: codes 2 and 11 and the skip armed, no world held, ended by `EndScripted` or a skip. Decode: [../formats/anim-definitions/cutscenes.md](../formats/anim-definitions/cutscenes.md).

## src/Session/Campaign/LandingApproachRuntime.cs
The mid-mission cutscene trigger: a story mission's resolved `LandingApproaches`, or a near career sortie's Pandora hookup (ticked only while `CareerDirector.HookOpen`), are tested each
frame against every flying human (arming gate, speed band, attitude cone, condition volume), and
the first passing row is started as an explicit mission trigger with `CutsceneController.Own` given
both the row and the human who flew it. A row fires once per entry into its volume; an `auto` row
lights the auto-land prompt in each passing human's pane instead of starting anything. Its bind also
claims a range-gated start for the seat the runtime names as episode owner. `Started` reports each start; a `Replicate`d trigger on a
network guest starts only what `StartRow` names, still offering its own humans the prompt and
recording a held button (`Pressing`). `Approaches` lists the rows bound, for a suite to fly one. Next: `CutsceneController.cs`, [../formats/anim-definitions/cutscenes.md](../formats/anim-definitions/cutscenes.md).

## src/Session/Campaign/LadderSwitch.cs
The original's rope-ladder switch as an engine-free rule and state machine: the ladder is wanted
when the aircraft is within 45 degrees of upright and inside an active `pickups.zrd` sensor, and
the switch starts `drop_ladder` or `retract_ladder` to match, one transition at a time, holding a
transient state until the running definition's own callback settles it. `Holder` is the co-op half,
one incumbent human keeping the switch until they stop qualifying. Decode:
[../org/ladderSwitch.md](../org/ladderSwitch.md); the flown half is `LadderSwitchRuntime.cs`.

## src/Session/Campaign/LadderSwitchRuntime.cs
`LadderSwitch` flown against the built world: outside a cutscene it reads each flying human's
attitude and position against the mission's pickup sensors, resolves the one holder, and starts the
ladder definitions as mission triggers, so the drop's `OBJECT_ADD_CHILD` can materialize the
library rope ladder. It takes the runtime's `CALLBACK` host slot and chains to the cutscene host
behind it, which is where the original registers the switch on each definition. Bound with the
landings trigger, story missions only. `HolderChanged` reports a new holder; a `Replicate`d switch
steps on the holder `TakeHolder` hands it. Read `LadderSwitch.cs` for the rule it flies.

## src/Session/Roster/GeneratorCycle.cs
The decoded egen launch timing law for ONE generator, pure over `Step` calls (no clock, no
randomness, no nodes) so a unit test pins it off-engine: the timer always advances, blocking holds
rather than cancels, and the individual and wave periods compose. `DoorOpen` runs the decoded
hangar-door timings and holds a spawn behind a door that has to travel; `HostDied` starts the wreck grace
the bay keeps launching through, after which the cycle disables permanently. `GrantCapacity` is
the one way launches arrive. Format and decode:
[../formats/mission-entities/enemy-generators.md](../formats/mission-entities/enemy-generators.md).
Read `AiGeneratorRuntime.cs` for what drives it.

## src/Session/Objectives/NetTrailerTargets.cs
Resolves a patrol net's TRAILER name to a live position supplier, the session half of "an anchored
net rides its target", so `Flight/Ai/AiNetFollower` can do the arithmetic knowing nothing about
players or world nodes. `For(net)` answers only the anchored-and-named shape; the other shipped
shapes get null, which means "fly the authored coordinates". `player` is the scripted player's rig
and anything else a world node through the same lookup `ZeppelinRuntime` uses, while `OffsetOf` is
the overlay's read of the same offset. Every follower the session builds shares one instance.
Census of the shipped shapes: [../formats/ai-nets.md](../formats/ai-nets.md).

## src/Session/Roster/AiGeneratorRuntime.cs
Runs a mission's egen generators behind `--generators`: one `GeneratorCycle` per surviving
`EnemyGeneratorDef`, host altitude read live off the resolved host node, and spawns through the
handed roster callback at the origin node's live position. An air host drops its launch (`Mech3/EnemyGenerators.DropDirection`); a surface
host flies its own take-off path held to the decoded release point. Doors play the authored anims
scoped to the host, `GrantWaveCapacity` is the one credit, and `NotifyHostDied` starts the wreck
grace. `AircraftLaunched` reports each aircraft launch; after `Replicate` the spawner refuses the
cycles' own and `LaunchReplicated` builds the host's. Every drop, launch and door prints an `egen:`
line. Decode: [../formats/mission-entities/enemy-generators.md](../formats/mission-entities/enemy-generators.md).

## src/Session/World/ZeppelinRuntime.cs
Runs a mission's zeppelins behind `--zeppelins`: a `ZeppelinDef` whose node and net resolve is
switched on, placed at its authored pose and flown by `ZeppelinMotion`; an animation-driven hull is
neither placed nor stepped. `WireDamage` builds the part pools, `PollDamage` owns the kill (and
`PartDestroyed`, each part's with its killing shooter), the Instant Action engine count and the
generator disable; `CollectTargetParts` makes a structure selectable under `TargetPool`'s torpedo
gate, and `CollectHullParts` lists one hull's parts for the Zeppelin vs Zeppelin bots. A def with no net is held; `--zep=` grafts one on. Script arms: `SetStopPoint`, `Hold`, `Wake`, `SetNet` and `SetTeam`. `WakeTurrets` wakes a hull's turrets, for Zeppelin vs Zeppelin. Networked, the host sends
`TryReadPath` and a guest's `Replicate` gives each hull a `ZeppelinReplica` that `TakePath` feeds in place of the follower. `GateWeaponDamage`, the round pool's world gate, refuses a weapon without `DAMAGES_ZEPPELIN` on a gasbag and, under `OwnTeamRefused` (set on a career's hulls), any round on any pool of a hull on the round's own team (the gang's rounds on its hull and a client's, the enemy's on an assault's target or a raid's transport; a neutral round has no side). A career's hulls take a seat (`seatOf`) and a team (`teamOf`) per record. `EnginesDead` strikes a career prize's colours and `CannonsDown` answers a zeppelin assault's secondary. `Surrender` holds a prize as `Hold` does, disengages its broadside and switches its guns off; from then both gates refuse every round and ram on its pools and `CollectTargetParts` offers none of them, and since a held hull is not polled no gas bag can burst it after the capture (`IsSurrendered`). `SealGasbags` arms a hull's self-sealing, which each step brings a damaged, unburst bag back toward its maximum once it has gone a delay without a hit (`ZeppelinDamage.Sealed`), a base defence's gas cells at level 3. `ScaleGasbags` multiplies a hull's undamaged gas bag pools' hp, a career base defence's gas cells. Decode: [../formats/mission-entities.md](../formats/mission-entities.md).

## src/Session/World/ZeppelinRuntime.Cannons.cs
The broadside half of `ZeppelinRuntime`, the second file of that partial class. `WireCannons`
resolves the hardcoded `wep_28` round and each cannon's node and damage pool; per step the runtime
resolves the record's authored `targets`, gates on the authored fire range and the decoded arc,
plays the deploy and retract anims scoped to the hull, and fires real rounds scattered by the
record's inaccuracy. A career base defence and a client's hull set `BroadsideOnHostiles`, which replaces the authored targets with the nearest live aircraft of any team hostile to the hull's own (`AimAssist.Hostile`: the raiders and any third party), and `BroadsideInaccuracyDeg`, which replaces the record's scatter. `NamesHullRounds` names the broadside's and turrets' rounds for their hull;
otherwise they are unowned. The broadside stays off until a script arms it through the
`COMPLETED_ZEPCANNONS` seam or Zeppelin vs Zeppelin arms both hulls, and a destroyed cannon thins
the volley. Decode: [../formats/mission-entities.md](../formats/mission-entities.md), "Broadside firing".

## src/Session/World/TurretEmplacementRuntime.cs
The world AA emplacements: the standalone `ai.zrd` turret family resolved against the built chapter
world, registered with the shared projectile pool so every player's aim assist sees them, and
stepped by `SessionSimulation` after the zeppelin runtime so a slung mount reads its ride's moved
pose. Built unconditionally with a chapter flight, as the original's own placement pass is.
`SetActivatedUnder` is the Instant Action builder's subtree write, `SetTeamUnder` the same walk for
the team a zeppelin record fans across its airship, `PreferOrdnanceUnder` the same walk for an airship's guns' round preference, `WakeAll` the `--wake-turrets` stand-in, and `SleepAll` a race session's whole-session sleep.
`Adopt` builds and registers the guns on a subtree added later (a career strike's copied AA gun).
Format and decode, with the wake ordering and the awake-by-data census: [../formats/turrets.md](../formats/turrets.md).

## src/Session/Roster/AiVoiceRuntime.cs
Wires the combat-voice dispatcher into a running flight session, built with the rigs wherever the world has a `WorldSounds`
and ticked on the sim clock: an accented AI spawn is registered as a speaker on its own `FlightController.Team` with the pilot its accent's pool deals it in registration order (so every network end deals the same one), each human
rig as a damage source whose rounds draw the ally distress out of a teammate they strike (a network seat's rig, flown here through `RegisterPlayer` or elsewhere through `RegisterRemotePlayer`, also speaks as the pilot its player chose, the lines each end derives for it), and the mode machine and death report of EVERY aircraft handed over are watched, accented or not,
because the bearing call-out, the taunt, the killer's gloat and the flight's enemy-down call on a player kill are spoken by an aircraft other than the one the event reached.
An evade episode's end speaks the successful-shake taunt, and only once the machine's own evade flag has cleared.
`Step` raises the rest of the pursue path for every AI in play whose gunner holds a hostile human, at the slot cooldown's own interval rather than on a mode edge, so a commit inside the mute window is not lost: the taunt the pursuer's own nose against that human picks, its `WA-Attack`, and the flight's bearing call-out; it also raises the taunt of every hostile player flown elsewhere within range of a local one.
`RegisterBot` takes a bot seat on every machine as a player flown elsewhere, its pilot dealt from its militia's accent by the same registration turn. `RegisterAi` and `RegisterRemotePlayer` write the constitution chance they are handed onto the aircraft's `BailChance`, and a death cry speaks the aircraft's `BailedOut`, so the cry and the career's result read one fact. `RegisterAi` also mirrors `InPlay` into the speaker's liveness, and the dispatcher's `LiveTeam` reads each handed-over aircraft's current `Team`, so a career traitor's broadcasts follow its turn. A replicated AI (`RemoteOwned`) raises nothing here: the raises that read the flying end's own state fire `Raised` for the network link to relay, and a guest replays them through `TakeRaise` and derives the DI tiers through `TakeHull`.
Lines play flat through `MissionRadio.Speak` (the queue the objective callouts share) with the speaker id that answers the "already talking" hook; every roll and first "no clip" refusal prints an `ai voice:` line. `WatchTurrets` adds the one non-aircraft source, a gunner's acquisition of a human player off the shared `ProjectilePool`, broadcast on that player's team, and `DangerZoneCompleted` the other, the flight's praise for a player's run through the gates, which the campaign's own completion report raises. [../formats/combat-voice.md](../formats/combat-voice.md).

## src/Session/Roster/FlightRoster.cs
The session-owned aircraft aggregate. `BuildPlayers` commits the whole human field in ascending player order and `SpawnAi` commits one
later mission, wave or generator aircraft; both publish only finished controllers, preserve the shared livery and spawn streams, and roll
back new nodes and registrations on failure. It owns the live human and AI membership views, the target-source fan-out, and
`VehicleDowned`, the AI death report the HUD kill line is fed from. `SwapPlayerAirframe` is the third commit path, a mission putting one
player into a different airframe mid-flight (a build and its fit may ride it, a career relaunch's spare; `AirframeSwapRequest.Fit` is the one fit a swap flies), and `RunSwap` the whole order a cutscene code raises. The loading screen builds the coming
waves' aeroplanes through `OrderWaveAirframes` and `BuildOrderedAirframe`, and `PumpDeferredCrashRigs` takes one more off the owed list
per quiet frame, never on a frame a crash rig or a launch already builds on. A network bot seat is a member of the human field, not of the AI list. `HumanFlightAdapter.cs`, `AiFlightAssembler.cs` and
`AiAirframePool.cs` are the private assembly paths; the swap decode is [../formats/anim-definitions/cutscenes.md](../formats/anim-definitions/cutscenes.md).

## src/Session/Roster/FlightRosterInputs.cs
The grouped construction facts `FlightRoster` accepts: the copied flight policy, the immutable
aircraft and archive resources, the live world services, and the human-session bindings. These
contracts keep the roster from taking all of `SessionSpec` or exposing either assembler, while
leaving its required dependencies explicit at the production seam. `HumanRosterBindings.RigCount`
counts SEATS, guests on other machines included, and `NetSeats` is that roster indexed by seat,
empty outside a network match, `SeatLeft` says which guest's seat has left it, and `SeatFit` is a co-op seat's loadout. `SoloStuntBoard` is how a
solo stunt run gets its results board without the roster naming a screen, and `CourseScores` how a course run's HUD opens the session's score store, to read its bests and record its segments, without the roster resolving which file that is. `FlightWorldBindings.Racing` is the session's race flag, which both assemblers read. Read `FlightRoster.cs` next.

## src/Session/Roster/CrashRigQueue.cs
The session's queue of crash rigs whose aeroplane is already flying. A mid-flight AI introduction is
the one aircraft build that lands on a frame the player is watching, and the crash rig is the only
block of it the aeroplane does not need in order to be in the world, so `AiFlightAssembler` opens
the rig and hands it here instead of building it. `Pump`, once a frame from the session, advances
the head build by one step, while `Defer` arms the aeroplane itself so any reader of the rig builds
it in place first. `Drop` is the rollback path and `Discard` the membership clear's. Read
`WorldEffectsFactory.cs` for the build being stepped.

## src/Session/Roster/AiAirframePool.cs
The wave aeroplanes a mission is going to need, built before it starts and held outside the tree, so
a launch costs the bind, the loadout and the tree insert instead of the painted model, its collision
hulls and its animators. One slot per airframe and livery, `Order`ed off the roster blocks the waves
launch from, `BuildOne` per loading-screen step and per quiet frame in play, `Claim` at the launch,
`Discard` at teardown. A claim on an empty ordered slot counts a miss and the caller builds in place,
which is what every spawn did before the pool; `Claims`/`Misses`/`Owed`/`Ready` are what the hitch
suite reads. It holds no spawn index, the jitter draws its own at the launch, so nothing here moves
the spawn streams. Read `AiFlightAssembler.cs` for the build it calls.

## src/Session/Roster/AiFlightAssembler.cs
`FlightRoster`'s private AI assembly path: authored or fallback pilot skills and maneuvers, then the airframe, controller, livery,
loadout (a spawn's fit through `Loadout.BindWingman` ahead of the AI def's `weapons`; a career wingman's `AiSpawn.Build` adds its engine power, its guns and pylons under the fit, and the person's zoned damage ledger with its bought armour) and ordnance (`HangLoadout`, which a bot's militia fit shares), damage visuals, the positional engine and weapon voices that stand in for the own-ship `FlightAudio`, the
optional crash runtime, then the node placed. The airframe (painted model, hulls, prop, wing-light and surface animators) is CLAIMED
from `AiAirframePool.cs` where one is ready and built in place otherwise, over one shared `PlaneCollider` per airframe and one shared
`PlanePainter` per airframe and livery (PERF-22). That runtime is OPENED rather than built wherever the caller supplied a queue, so the
launch frame carries no rig and the prop choreography plays from the queue's completion hook. It chains the durability override ahead of
the enemy scale and the spawn jitter, the engine's own order ([../org/vehicleDamage.md](../org/vehicleDamage.md)), resolves the readout's
title, stamps the block's objective marker and the session's race flag, and owns the AI skills cache. Every AI it builds picks its far-field plant on `PersonPositions`, the roster's one `HumanFlightAdapter.PersonSeatPositions`, so a host's AI beside a guest flies the full plant. The danger-zone look's daredevil chance is drawn from that cache here and zeroed for anything but a `jet`, the original's own class gate on the arm that rolls it. `ArmSeatPilot` arms a network bot seat's pilot (gunner, ordnance, mode machine and the airframe's ranges) on a personality rolled off `Rng.Bots` and shifted by the seat's tier (`BotSeats.cs`), its gunner preferring no player so a Dogfight ranks a person and a bot alike and its rocketeer on the wingman rule with a failed roll launching (no world AI passes through it), for the human path that builds the seat's aeroplane, so no tier reaches its hull. Read `FlightRoster.cs` next.

## src/Session/Roster/BotSeats.cs
What a network bot seat is once its host seats it, engine-free. `Resolve` turns the command line's
bot field into seats: each bot a militia/airframe pair off the Instant Action militia table
(`DrawPair`: any pair at equal odds for a Random plane, a militia flying it for a picked one, the
torpedo pair capped at one a team in Zeppelin vs Zeppelin; each registered plane mod on a copy of its parent's pairs), that militia's accent, and for an
unnamed bot a callsign drawn once from `CallsignPool`, cut to the Callsign box's 12 characters.
`Named` checks a named plane at seating, since mods register after the command line is parsed: an unknown node is Random. Every field, the wire's too, seats mods, since a guest holds the host's. `Personality` is Instant Action's five-row roll and `Ratings` shifts it by the seat's tier, the whole
of a tier's effect. Under a lobby's outlaw list, or a race course's plane list, the draw passes over each airframe it refuses, asked as `AirframeAdmitted`, and each pair whose def it would strip, asked as `ArmsAdmitted`; a bot it leaves no airframe for is left out. `LegalFit` is the stock fit a bot flies under the list, each outlawed ammunition or rocket replaced by the first allowed one, never the torpedo. Only the host calls it; a guest reads the roster. Decodes:
[../formats/missions.md](../formats/missions.md#message-table), [../formats/instant-action.md](../formats/instant-action.md). Read `HumanFlightAdapter.cs` next, which arms and paints a bot by its militia.

## src/Session/Roster/HumanFlightAdapter.cs
`FlightRoster`'s private seat path: `Assemble` builds the painted model, `FlightController`, loadout and ordnance, carried turrets, HUD and instruments, damage visuals, audio, stunt and match bindings, target selection, the start placement, the Danger Zone eye, the crash runtime, and last
the `UI.Boards.SplitScreen.SeatAirframe` stamp that keeps the model out of this pilot's spyglass disc and the cockpit-hidden body out of this pilot's pane alone. The cockpit bind hands `PlaneBuilder.Cockpit` and `CockpitPanel` to `CockpitVisibility.Bind` and skips `CockpitReseat` for a body cockpit; under the stereo path a body cockpit's panel is what `XrCockpit.Body` lifts, mirroring `PlaneBuilder.StereoBody`'s twins, whose originals leave the pilot's pane by `Reseat`; on the flat screen the dressing's `Interior` is that panel and its `Body` holds `PlaneBuilder.FlatBody`'s twins, made after the ghost stamp and before the stores hang, which the cockpit pass mirrors (`FirstPersonDressing.BuildPass`), so on the pilot's pane the body hides a store behind it, as the stereo body does. A seat of the bindings' `NetSeats` without a pane
(flown elsewhere, or a host's bot) takes the aeroplane, paint, loadout, spawn slot and score row, only one flown elsewhere is built with the `RemotePoseBuffer` that IS its ownership, and
both skip every pane, HUD, camera, listener, pad and pause key, the roster's airframe pick and a co-op seat's `SeatFit` beating this machine's launch flags. A bot seat is AI-piloted
(`IsHumanPiloted` false) on every machine, so each plays its hits, shakes and `ai_crash_*` wreck alike, with `IsBotSeat` set so its contacts take a person's rule (it grazes and bounces where world AI dies outright), and on the host it flies an `AiPilot` armed by `AiFlightAssembler.ArmSeatPilot`
under its seat index as `PlayerIndex`, its far-field plant measured against `PersonSeatPositions` (every seat's aeroplane but a bot's or a departed guest's, the panes outside a network match, the one rule roster AI reads too), and given an `AiRearmOrder` probing the world's lines. Its seat's militia gives it, on every machine, that militia's livery (the shipped skins for Broadway Bomber, the session's for Fortune Hunter) and the weapons block of the def the militia flies its airframe as (`Mech3/MilitiaFits.cs`), the stock fit where no def exists; `BotSeats.ArmsFor` decides that order, a race seat's stock fit first (`SeatArms.Race`). Every later return of that aeroplane, through `FlightController.Respawned`, starts the pilot over with `AiPilot.ResetForSpawn` on its new placement's course. It stays in the seat list, never in the roster's AI, so the world link never admits it and the seat paths carry its state, fire, hits and death.
It reads only the roster's copied policy plus the grouped aircraft, world and human-session contracts; player order decides the paint and spawn draws. An airframe swap lays its captured scheme and own build over
that assembly, the one path a bought plane takes. A racer, in Instant Action too, joins the `Race` with its run followed, its solo score key and its network seat's callsign; a seat with no pane here runs no course and joins no local race, and every stunt seat outside `--det` carries the rerun count and opens on its first count; `BuildDamageVisuals` opens AI damage too. Under the race flag a seat is built with no loadout, ordnance or carried turret, a ghost-keyed airframe stamped by `RaceGhost` with its own first-person layer (a pane-less seat with `SplitScreen.EveryCameraLayer`), and `TargetHud.RaceMarks` on. `--debug-race-ghost` (`FlightRosterPolicy.DebugRaceGhost`) builds every local seat ghost-keyed and stamps it with `EveryCameraLayer`, so its own cameras draw it as a ghost, race or no race. Read `FlightRoster.cs` next.

## src/Session/World/WorldEffectsFactory.cs
Builds the two effect stages a session needs and the runtimes bound to them: the world-effects
runtime for impacts and destruction, and the per-plane crash runtime, which despite its name binds
every def that plays ON one aircraft (the crash-def vector, the destroy def, the panel damage shims,
the prop choreography, and on a human rig the canopy holes, whose `PLAYER_1ST_PERSON` branch this rig's own pilot answers). Both stages are built in pool slots sized from `data/effect_pools.json`
and handed to their runtime sealed, and both pre-warm their emitters after the bind so a first burst
finds its puffers already made; `EnsureWorldEffects` hands the effects runtime the world's `WorldLights` as a contributor, so a burst's authored `LIGHT_STATE` renders on both presentations, and `FollowGraphicsMode` re-reads the replaced-light set and frees the heat shimmer on a live switch. `BeginFlightCrashRuntime` opens the crash build as a handle a caller
steps a phase at a time (`CrashRigQueue.cs`), where the pre-warm itself repeats a slice at a time so a rig's two hundred emitters never
land on one frame, and `BuildFlightCrashRuntime` is the one-call form. The wreck step builds the airframe's `destroyed` subtree, and for a plane mod also runs `Flight/Airframe/AutoWreck.cs` before the bind indexes the rig: its pieces when the model ships no wreck, and its fire anchors for each stock anchor name the model lacks. The bind step also snapshots the built parent, pose and visibility of the airframe, the wreck and every template a bound def adopts (`OBJECT_ADD_CHILD`'s child, the eject's `cpilot`), which is what a respawn restores. The names it binds are `Flight/Airframe/EffectCatalogue.cs`; the slot mechanism is `Mech3/TemplateStage.cs`.

## src/Session/World/WeatherRig.cs
Applies the flown mission's weather, driving each rig's skydome, whiteout, deck regime and zone gate every frame, plus the one session-wide `ObjectZoneGate.cs` pass; the whiteout is one pane-filling overlay per rig, carrying the cloud band and the fog-volume curtain on `HudLayers.Whiteout`, under that pane's own cockpit pass, so the window whites out and the interior stays clear.
Each rig keeps its own fog (`FogOf`) and vertex light (`SunOf`), moved by its own camera-state edge and published through `FogViewTable.cs`; the first rig's edge (or a change of first rig) also runs `ApplyZone`, the one-per-session scene sun and ambient and the plain globals, through one arm per
graphics mode, mirrored onto every registered extra (sun, env) pair so a cockpit overlay crosses
zones too; both arms put the ambient half through `WriteColorAmbient`, colour-sourced and never a sky
contribution, so a night zone's scene fill is darker than a day zone's. `ApplyFogState` is the
animation runtime's `FOG_STATE` sink, writing only the fields the event carries under the same
last-writer order. Under Enhanced every zone apply takes the zone's `Effects/ZoneLighting.cs` tune from `LightingTable.cs` or the lighting lab, and `ForceZone` holds every view in one zone while the lab asks. The tune's `shadow_strength` sets `ShadowStrength` in both modes, `god_rays` sets `GodRays` for the volumetric clouds, and its `sdfgi_energy` sets the Environments' SDFGI. While SDFGI stands, `WriteGiGlobals` turns `ambient_floor` and `self_lit_emission` into the `csky_gi_*` emission globals (`Effects/GlobalIllumination.cs`), and zeroes them otherwise. Enhanced mode also caps a night zone (`IsNightZone`: a dark fog colour, or a mission `LightingTable.cs` flags `night`), paints the sky the zone's own fog colour and
pushes a day zone's fog range out, which the sun's shadow distance follows; a night zone keeps its authored range, so a lit city fades into its near-black fog with the ground. Outside an armed fog volume an Enhanced view's fog also blends toward the volume zone's (`BlendFog`, range in reciprocal metres) over its camera's last 100 m to the nearest volume (`VolumeApproachMetres`), and its rig shows the volume zone's dome veiled in the outside fog colour, so the scene greys as a whole instead of jumping at the camera-state edge. `PublishVolumeFog` hands the shaders that zone's fog and every armed volume's face planes (`VolumeFogData`, globals registered by `RegisterGlobals`) and, under Enhanced, draws the volumes' body on the outside state's zone layer: each pixel seen through a volume from outside greys over the stretch of its view ray inside the volume, up to the scene depth. `SunlightRgb` publishes the applied pair scaled by its authored colours, for the reader that needs the light rather than an energy. Under Enhanced `ApplyZone` aims the sun at the zone's dome's `sun` billboard, or its `moon` for a night zone, where the chapter draws one (`LightOrientation`, `SkyAnchorOrientation`), so its shadow maps and the terrain bake agree with the sky; Original wears the authored bearing. Both arms also set `csky_sun_dir` and `csky_sun_light`, the same bearing and pair uncollapsed, for the lit cloud cards, which shade per vertex off normals that turn with the camera, and `csky_sun_ambient_rgb`/`csky_sun_diffuse_rgb` (`SunVertexLight`, the bicolored rule) for the in-flight aircraft's per-vertex term ([../org/vertexLighting.md](../org/vertexLighting.md)), plus `csky_sun_fill_rgb` (`PhotographFill`), the Danger Zone photograph's raised ambient half. Under Enhanced the zone apply also writes `csky_interior_lift` (`InteriorLift`, read back as `InteriorLiftWritten`): a grey linear fill of max(`InteriorLightFloor` minus `ZoneLight`, 0), where `ZoneLight` is the luminance of the colour ambient alone in linear light and the floor, 0.35, is in the same units. The sun is left out of the measure because the panel sits under the airframe facing aft and takes little of it. The cockpit interior's shaded surfaces add it on their albedo (`SceneBuilder.InteriorAmbientFloor`); every night zone and the dimmer day zones (C1's, C1C's and C2's `ZONE1`, C4's in-cloud `ZONE2`) fall below the floor, and `ResetProcessState` zeroes it. The Enhanced arm writes `csky_vegetation_light` (`VegetationLightOf`, mirrored as `VegetationLight`), the level ground's light times `VegetationLightGain`, one in a white-lit day zone and tinted in the three coloured ones ([../org/weather.md](../org/weather.md)), which the unshaded Enhanced vegetation multiplies in; Original writes one. Decode: [../org/weather.md](../org/weather.md), authored side [../formats/weather.md](../formats/weather.md).

## src/Session/World/CloudNoise.cs
The volumetric clouds' tiling noise, baked on first use and held for the process: a 128³ shape texture (Perlin-Worley in red, Worley sums at rising frequency in green to alpha), a 32³ detail texture (Worley sums), and the coverage's lattices. The lattices hold `csky_pc_hash3`'s corner values (a 256³ warp pair and the crowns' 256² plane); read at a corner plus the smoothed fraction, their linear filter reproduces `csky_pc_noise3` exactly, so the slab's coverage matches its ground shadow. Read by `VolumetricClouds.cs`, which publishes them as the `csky_pc_shape_tex` and lattice globals.

## src/Session/World/VolumetricClouds.cs
Volumetric clouds in place of the cloud deck, the fogvol cloud field and the placed cloud sprites, under Enhanced while the
Volumetric Clouds option (`Utils/VolumetricCloudsSetting.cs`) stands on any word but `off`; `GameSession.FollowVolumetricClouds` builds or frees
the node live, and its exit restores the zone, night, fog and deck at once. The session's exit also puts the process-wide light state back (`WeatherRig.ResetProcessState`: `NightOff`, the terrain shadow's strength, GI's energy and sky light).
The zone is held before the terrain bake only for a build with the option on; a live toggle leaves the bearing to the on-demand bake.
The slab is one full-screen raymarch through the mission's cloud band over `shaders/csky_volumetric_clouds.gdshaderinc`, a deck
torn by rifts with shafts under them; a band far above every placed cloud is refitted to their heights, or draws nothing with none
placed. The cloud body is `CloudNoise.cs`'s baked noise under the cloud shadows' coverage: the coverage thresholds the Perlin-Worley shape, a detail noise erodes it, and the light is a six-tap sun march with multiple-scattering octaves over a height ambient. A weather preset sets the march's uniforms (`ClearPreset`, `DeckPreset` for a deck chapter, `StormPreset` for a mission with rain or snow, whose layer stands `StormDepthM` deep); the chapter's saved `look` block (`Effects/CloudShadowChapters.cs`) applies over it, then the cloud lab's live edits (`LookValue` reads each stage). The march runs without dither: a search strides the clear air by the gap to the nearest surface, the first bracket is bisected to the eroded surface outside the loops, and the lit steps advance by optical depth from a sample every ray takes at the same depth inside that surface, since a depth left to the steps draws arcs round the eye. The control channel's `cloud` verb (`ControlSet`) writes any uniform live; its `temporal=0` and `od_step=0` give the per-pixel fixed-step march that measurements are scored against. The field leaves a bubble of clear air round each of the mission's zeppelins and each world structure the chapter's `bubbles` list names (`ZeppelinRuntime.CollectHosts`, `CloudShadowChapters.Bubbles`, the host's bounding radius plus `BubbleMarginM`, published as the four `csky_pc_bubble*` globals by `FollowCamera`), so an eye flying inside it sees the hull clear while one outside still sees the cloud round it. A bubble cuts the coverage, so its wall is a cloud's own face; thinning the density there leaves a deep haze that shows the march's steps as terraces. `csky_pc_veil_at` reads the same bubbles, so smoke and hits on a hull in its bubble draw undimmed; the ground shadow and the sun's taps ignore them. A canvas `SubViewport` traces the view's camera, with the scene ignored, into an HDR target, the layer's weights in one half and the shafts' light by quarter of the ray in the other; `FollowCamera` aims it at `RenderingServer.FramePreDraw`. At `MarchDivisor` 1 or 2 (the option's `full` or `half`, read each frame, so a move between resolutions only re-marches) the march is temporal: the target is half the word's size and traces one pixel of each 2x2 block a frame, and `ResolveShader` reprojects the other three from its previous result, dropped where its cloud's distance leaves the span of the fresh traces round the pixel and clamped to those traces otherwise (`StepTemporal`). At 4 (`quarter`) the target is a quarter of the view with no resolve. The quad samples the result where its own depth stands outside the marched span, so edges against terrain stay at full resolution, and marches the rest itself, as it does for a headset, a pane or the spyglass. `MarchTime` and `ResolveTime` are their GPU times, which `gpu_ms` leaves out. `FollowCamera` also publishes the trace the quad reads (two fixed targets, written only when the march's mode changes), the camera it traced, and the slab's light, fog and shaft uniforms, as the `csky_pc_trace*` and `csky_pc_march` globals the puffers' mix composite rebuilds its background from; the slab and that composite share their lighting and fog functions in the include. The slab draws after the world's ground layer, its cutouts and the world flare, at `UI/Boards/HeadLockedQuads.cs`'s `CloudSlabPriority`, the table of the late transparent tiers, then the world's blended surfaces (`Mech3/SceneBuilder.cs`'s `OverSlabPriority`), the puffers and the weapon sprites (`Flight/Weapons/Projectile.cs`), which it moves past itself while it stands (`Effects/EmitterRenderer.cs`'s `DrawPriority`) and which `csky_pc_veil_at` dims by its transmittance to each fragment or particle, then the rain (`Effects/Precipitation.cs`'s `DrawPriority`, which it also moves past itself and resets), and the stereo head-locked tiers last. It hides the deck (`WeatherRig.HideDeck`), field and sprites, which `Follow` restores on the faithful path. It holds every camera's weather state (`WeatherRig.HoldZone`), and each camera then draws zones 1 and 2 both (`Mech3/ZoneGate.cs`'s `HeldCullMask`), so the content above the deck stands under the slab. `PublishGround`
writes the `csky_pc_*` globals, named once in `Effects/CloudShadow.cs`, and reads the slab's, march's and resolve's uniform defaults from their shader text (`UniformDefaults`). The heads' taper and the deck's sun and ambient shares come from the chapter's cloud tune (`CloudShadow.Live`), and the zone tune's `WeatherRig.GodRays` scales the shafts' gain; `FollowKnobs` rewrites the taper and the gain on the frame either moves. It sits in `Session.World` because it drives `WeatherRig`. Read `Effects/CloudShadow.cs` next.

## src/Session/World/LightingTable.cs
The shipped Enhanced lighting tune, `CSVM/data/lighting.json`, keyed chapter, then an optional mission
folder, then weather zone. A chapter zone block holds the `Effects/ZoneLighting.cs` fields that differ from
the defaults, and a mission block those that differ from its chapter's, so a chapter edit still
reaches the mission. A zone block may carry a `clouds` and a `gi` layer, sparse blocks of the same fields that apply over the resolved zone, chapter then mission, while their option's word stands on (`ActiveLayers`); `gi` applies after `clouds`, and `WeatherRig.LightingFor` reads the words on every zone apply, so a live toggle takes the right layers.
A mission's `night` flag makes it a moonlit mission: `WeatherRig` marks its zones (`WeatherState.SetMoonlit`), which `IsNightZone` counts as night under Enhanced alone. It ships
empty, and a malformed entry is a warning. `WithZone` is the lighting lab's write into the base block or a layer (a `ZoneBlock` names the chapter, mission, zone and layer), the
night flag with it, keeping every other key in place; it never writes a field that belongs in one layer (`Belongs`, `ZoneLighting.Field.Layer`) into another or the base. `--dump-moonlit` prints the candidates (`Tooling/Probes.Moonlit`). Rule: [../org/weather.md](../org/weather.md).

## src/Session/World/FogViewTable.cs
The per-view atmosphere table: every camera drawing the shared world (each splitscreen pane and each
live spyglass picture) with the fog colour, range, altitude and world light of its own rig's zone in
the `csky_view_0`..`_7` mat4 globals, and that zone's vertex light (the `csky_sun_*` set) in
`csky_view_sun_0`..`_7`, with the `csky_view_count` global that `shaders/csky_atmosphere.gdshaderinc`
searches, nearest eye first. While every view carries the same records the count stays 0 and the
shaders read the plain `csky_fog_*` and `csky_sun_*` globals, so a single view renders as it always
did. `WeatherRig.cs` fills it each frame; a session teardown and the test harness clear it.

## src/Session/Objectives/ObjectZoneGate.cs
The per-object half of the zone gate, ticked by `WeatherRig` over the session's aircraft and
zeppelins. Each frame an object's merged world extent (a replacement's gamez model) is judged against the cloud band's midpoint
(`Effects/Weather.cs`'s `ObjectZone`) and its meshes move onto that zone's `Mech3/ZoneGate.cs` layer,
so a camera on the far side of the band does not draw it at all, which is the original's per-object
zone assignment plus its camera zone gate. The extent is measured once per root because an airframe
is rigid, and the walk takes whatever hangs under it, so an effect parented to an aircraft rides
along; a mesh already wearing a layer of its own (the own-airframe hide, a per-pane copy) is left
alone. `--no-fog` and `--no-zone-cull` open the gate. Decode: [../formats/weather/atmosphere.md](../formats/weather/atmosphere.md).

## src/Session/World/LensFlareRig.cs
The sun's lens flare: four screen-space sprites strung along the sun-to-screen-centre vector, plus a
full-screen white wash whose opacity is about linear in the sun's screen distance from centre. It
mirrors `WeatherRig`, constructed once per session beside it, `Build` once and `Tick` from the same
per-rig block, one instance per pane. The per-pane state lives here rather than on `PlayerRig`
because an instance is several nodes plus fade state. `--no-flare` suppresses the effect so a
capture stays usable for unrelated comparisons. The spec is measured from capture footage; method
and calibration: `git show analysis-archive:analysis/bl-165-lens-flare/FINDINGS.md`.

## src/Session/World/WorldFlareRig.cs
The same flare drawn in the world: the core and three rings as view-space quads at sky depth on the great circle from
the sun to the view axis, so in a flat pane each lands on the screen rig's pixel at its size whatever the field of view.
The core is depth-tested; the rings skip the seat. Each element adds in gamma space over the opaque picture, as the
canvas does. Every stereo and every flat Enhanced session builds it in place of `LensFlareRig` (`--screen-flare` restores
the screen rig in flat Enhanced; `Launch/SkyStage.cs` chooses at the build); stereo places it for the tracked head and
hands its wash to `UI/Boards/HeadLockedQuads`. AgX tonemaps these quads and not the canvas, so under Enhanced the rings
take a per-ring gain (`EnhancedGain`, measured in `docs/org/weather.md`). Each pane's quads stand on its own
`UI.Boards.SplitScreen.WorldFlareLayer` (`LayerOf`), which no picture camera draws.

## src/Session/Career/CareerState.cs
One career's whole state: name, seed, day, ledger, planes, crew, hold, the ports and the active
contract. `Ports` holds a `PortState` per port of `CareerPorts.All`, each with its shelf, recruit pool and board, and `Moored` is the port the zeppelin is at; `Shelf`, `Recruits` and `Board` answer the moored port's, so every trade, hire and acceptance happens there. `PortAt` finds a port's state by id, and the internal `MoorAt` moves the mooring with the calendar unmoved (the store's and travel's seam). A new career moors at `CareerPorts.Start`, Hawaii. `New` takes the starting planes' builds from the caller, who makes each with `Starter`
from the tunes' starting airframes and the stock loadouts, and wears each zone by the tunes' share. `Starter` and `Bare` planes wear stock paint (`CustomPlaneDef.StockPattern`'s defaults), as a fresh hangar build does. It rolls the starting crew from the seed (`EnlistStartingCrew`): the captain, one pilot per plane past the captain's, and the tunes' ground crew.
`Enlist` gives a member the next id, never reused; `Dismiss` (firing, free) never takes the captain; `Hire` enlists a candidate off `Recruits` at once for `HireFee`, `HireFeeWeeks` of its asking wage under `LedgerCategory.Wages`, refused when cash cannot cover it. `WageBill` sums the wages the Articles in force pay (`Articles.WageOf`), which the payday charges. The Articles in force are `ArticlesMode`, wages on a new career and an older save. `SetArticles` signs a mode as `ArticlesSigned`, which the next payday puts in force, so a week's pay is never switched under it; on day 0 it takes effect at once. Under shares or mixed Articles a met primary's fee and bonuses, and each salvage item sold at once, charge the crew's shares (`Articles.ShareOf` summed over the crew) as one `LedgerCategory.Shares` line. Morale moves with each cause: each payday a member paid a wage gains `MoralePayMet` when cash covered the bill and loses `MoraleUnpaid` when it did not; a week with no trip day (`DaysAway`, counted by the day loop and reset at payday) adds `MoraleWeekInPort`; sound gas cells add `MoraleWellKept` and each crew quarters level above 1 `MoralePerQuartersLevel`. A met primary adds `MoraleWin` to everyone, a share paid adds `MoralePayMet`, a member killed takes `MoraleDeath` from the rest (in `RollInjury`), a trip longer than `LongTripDays` takes `MoraleLongTrip`, and a flown job in `CodeBreakingJobs` takes `MoraleCodeBroken` from a Loyal hand. The captain's morale never moves. On arrival each member below `LeaveMoraleLine` is dismissed with a zero `Wages` ledger note naming them and the port. `AngryCrew` lists the members `Articles.Angry` counts, and `MutinyBrewing` is true when they are at least `MutinyAngryShare` of the crew past the captain and at least `MutinyMinAngry`; nothing raises a mutiny on it here. Each payday rolls every member's `Traitor` on the `traitor` stream keyed by the week and the member's id against `Articles.TraitorChance`; once set it stays. `Accept` lets each traitor mechanic damage a sound gun of a flyable plane at `SabotageChance` (`sabotage` stream), and `Travel` adds `TipOffAmbushRise` to the ambush chance when a traitor ground hand tips the raiders off at `TipOffChance` (`tipoff` stream), so a crew with no traitor rolls as before. The best fit radio operator who is no traitor catches either at `RadioCatchPerSkill` a skill point: the act fails and the `traitor-suspicion` event waits over the culprit. `Turncoat(order)` names the traitor wingman who turns in flight (`TraitorTurnChance` on `traitor-turn` by the contract's seed), and `CompleteSortie` settles `SortieResult.Turned` last: shot down, the plane stays a wreck in the hangar and the traitor is killed or, bailed out with room, jailed; still up, the plane leaves the gang and the traitor joins the deepest-grudge rival (else a seeded one) through `Rivals.Join`. `Heat` (0 to `Heat.Max`) and `Fame` are the gang's, 0 on a new career and an older save. `CompleteSortie` adds `Heat.FameOf` and `Heat.GainOf` (the terms' No questions points applied); a gain also sets `HeatRegion`, the moored port's region, and `HeatThisWeek`. After each payday a payday spent moored charges `LawFee` (the moored port's, when lawful) under `LedgerCategory.LawFee`, then a week with `HeatThisWeek` unset takes `HeatDecayPerWeek` off; the flag clears, and `HeatRegion` with heat at 0. The lines are facts later work reads: `HuntersOut` from 50, `PortsClosed` from 75, when `TripQuote` refuses a lawful port ("The law has closed the port") and `HuntedRegion` is `HeatRegion`, and `HuntOn` at 100. `Travel` into the hunted region adds `Heat.Hunted` to its ambush roll, so an unhunted trip rolls as before. The fame lifts every board's new offers (`ContractBoard.Refresh`) and each payday's recruit pools (`Heat.RecruitLift`).
`AwardExperience` credits a result to the members a plane-to-crew-id map names: sorties and kills for whoever flew, the tunes' experience per sortie and per kill for a pilot only, crashed or not. A member on two planes (a relaunched captain) is credited the sortie and its experience once, the kills of both. `RaiseSkill` spends a pilot's experience on one skill point at the tunes' cost for the current rating, up to 9, and raises the pilot's asking wage by `RaiseWageShare` of the step `WageFor` takes on the four skills' mean, so a trained pilot asks less than a recruit of the same skills.
The port's trade goes through it: `BuyRounds`, `BuyRockets`, `BuyAirframe` (a `Bare` plane with no engine and no guns joins the planes), `BuyGuns` and `BuyEngine` take shelf stock into the hold or the hangar, and `SellRounds`, `SellRockets`, `SellGuns`, `SellEngine` and `SellPlane` sell out of them. Every price passes `BuyPrice` or `SellPrice` (the tunes' `SellRate`, times `DamagedSellShare` for a damaged part); slug is never sold. Each port's restock (`New` and every payday) rolls a broker at `BrokerChance` (`RollsBroker`, the `broker` stream keyed by the port's seed and the week); `BrokerAt` and `BrokerInPort` read it. While one is at the moored port, `SellPrice` of a `salvaged` part pays `BrokerSellRate`, and `SellRockets`, `SellGuns` and `SellEngine` take the hold's salvage-marked parts first; without one they take the unmarked first, so the mark waits. A plane's sale and salvage sold at once pay the port's rate. `SellPlane` puts the plane's engine and guns in the hold, damaged ones as damaged, sells the airframe with its hardpoints and remaining armour, and is refused when no other plane could fly (`CanSellPlane`). `BuyPrice` takes off, and `SellPrice` adds, the best fit quartermaster's skill times the tunes' share; with none the catalogue and sell rate stand. The hangar's career mode fits through it. `EngineChoices` and `GunChoices` list what an engine bay or a gun slot can take: its own part, none, then the hold's fitting engines or the calibres, single or twinned, the hold has the barrels for. `FitEngine` and `FitGun` take the part out of the hold and put the old one back as it was, the plane's `DamagedParts` following the part; a turret slot charges nothing. `FitArmour` (both wings together) and `FitHardpoints` charge each press or hardpoint added at `BuyPrice` of the catalogue price under `LedgerCategory.Fitting` and refund nothing; armour never comes off below a zone's damaged units. Every fit is tried on a copy first and refused, changing nothing, when cash cannot cover it or the plane would end up over its weight capacity and heavier than before; `FitRefusal` names the last refusal (overweight, cash or damaged armour) for the hangar to show, unsaved. `PaintGang` copies one plane's pattern, colours and shades onto the others, decals not, a pattern only where the airframe can wear it.
Every operation that passes time goes through `AdvanceDays`, which refreshes every port's board daily, works the one work queue, and runs the payday weekly, which also restocks every port's shelf and recruit pool, moored there or not; stock bought out at a port stays bought until that restock. Only a player's ask passes days: a wait, `SkipToNextEvent`, a sortie's days and a trip's. `NextEvent` names the first of a plane leaving the queue (the front job's hours left over `ShopHoursPerDay`, the moored rate), the captain fit and payday, earliest first with ties in that order, and `SkipToNextEvent` passes the days to it. `CompleteSortie` applies a `SortieResult` and closes the contract: after the planes' damage it calls `AwardExperience` once with each report's `Pilot`, then rolls each crashed flier's injury (`RollInjury`, once per flier: a relaunched captain crashed twice keeps the worse report), then keeps that pairing as `LastPairing`, keyed by the plane's build name so a plane leaving the gang shifts no other plane's pairing. `RollInjury` draws on the `injury` dice stream keyed by the day and the plane; the odds row is picked by the report's `Bailed` and whether the plane lost `HeavyDamageShare` of its armour capacity in the sortie (`HeavyDamage`, `InjuryOf`). An outcome the report carries (`PlaneReport.Injury`, which the session rolls at the down, decision 15) stands, and only the days and the skill point are rolled. A killed pilot is dismissed, a killed captain is badly hurt instead, and a badly hurt pilot may lose a point of a random rated skill. The days out are rolled in the tunes' band and cut by the best surgeon's skill at the roll; `AdvanceDays` counts every hurt member down a day at a time. The sortie's days pass after the result is applied, and work only planes already in the queue, so a flier's fresh damage stays until repaired. A hurt captain does not move the calendar: `CaptainDaysToFit` counts the days, and `CanFlyContract` and `SortieOrder.Create` refuse a sortie until it is 0. `CompleteSortie` also replaces the salvage pool (`RollSalvage`, decisions 17 to 20): only a met primary leaves one, from each `EnemyDown` that is `ByGang` and `OverLand`. Each gun mount, the engine and each rocket id's unfired stack is ruined at `SalvageRuinChance`, one draw per part on the `salvage` stream keyed by the sortie's day and the down's index, and a `Bailed` down adds its airframe. The pool is ordered dearest first, and the contract's skulls set `SalvagePicks`. `PickSalvage` spends a pick on one item: into the hold with the salvage mark (a gun by `AddGun`, the engine sized by the wreck's airframe, the rockets) or a plane joining `Bare` and marked `ShippedSkins`, the enemy's look, since a career enemy flies its airframe's shipped skins; or sold at once for `SalvageSalePrice` under `LedgerCategory.Sale`. The last pick, the pool's last item, or `EndSalvage` hands the rest to the employer. `PaintGang` clears every plane's `ShippedSkins`. Every repair and refit is a work order in one queue (decision 27). `Shop` is that queue, `ShopJob`s by plane build name in working order, which `QueueRepair` (refused for `QueueRepairRefusal`: queued, nothing to repair, or `ShopQuote` outrunning cash while a plane flies; a grounded gang queues on credit), `QueueAllRepairs` (every plane `QueueRepair` takes, in the gang's order), `RenamePlane` (a plane's name, its queued job and its `LastPairing` entry following it; refused for a blank name, one past the build's limit, or one another plane, a found plane or `GasCellsJob` carries), `MoveRepairUp`, `MoveRepairFirst` (the job to the front, every job keeping its worked hours) and `UnqueueRepair` order; `Repair` is `QueueRepair`. A queued plane is `InShop` and cannot fly. Each day `AdvanceDays` spends `WorkHoursPerDay` down the queue fix by fix, then on the job's `Refit` hours, charging each fix as a bill when done, at the tunes' in-house share while `MechanicAboard` (a fit mechanic) and at the yard's price otherwise; an unfinished fix keeps its hours, and a plane leaves the shop with its last fix. A job with `Repair` false is a refit alone, which works none of the plane's damage; `QueueRepair` on it sets `Repair`, and `UnqueueRepair` on a job with refit hours clears `Repair` and keeps the job. A sale takes a plane out of the queue; the last mechanic's dismissal drops only the `GasCellsJob`. `RefitHours` prices a hangar visit's work by comparing the plane before and after (an engine or gun fitted, swapped by `RefitSwapFactor` or taken off by `RefitRemoveShare`, armour units at `ArmourUnitsPerHour`, `HardpointHours` a hardpoint, paint none), and `QueueRefit` adds them to the plane's queued job or a new refit job at the queue's end. Either way a plane whose `LastPairing` pilot is aboard and Careful pays the tunes' Careful share. It keeps the `Zeppelin`. `Upgrade` raises one module a level at a shipyard port (`Moored.Shipyard`) for `UpgradeQuote`'s price and days, applied when `AdvanceDays` passes them; `UpgradeRefusal` names why not (no shipyard, the shipyard already at work, no cash, the top level), and while `Zeppelin.InYard` the zeppelin cannot travel but contracts still fly. `WeeklyUpkeep`, which the payday charges, is the tunes' base plus their share per module level above 1. `HangarDeckCap` and `CrewQuartersCap` (the captain counted) come from their modules' levels; with `HangarFull`, `BuyAirframe` and an airframe kept from salvage are refused (selling it at once still works), and with `QuartersFull`, `Hire` is refused. A save over a cap keeps everything. `WorkHoursPerDay(inPort)` is the fit mechanics' hours summed times the machine shop's factor, times `ShipyardWorkFactor` moored at a shipyard, `PortWorkFactor` at another port and 1 on a trip; without a fit mechanic it is `YardHoursPerDay` moored and 0 on a trip. `ShopHoursPerDay` is the moored rate. `TravelDaysFactor` (the engines' factor, times `WreckedCellsDaysFactor` while the cells are wrecked) and `FuelPerDayFactor` are travel's; `GunDeckFactor`, `GasCellsHullFactor` and `GasCellsSealRate` are the base defence's, which `CareerDirector` applies to the broadside's re-fire, the gas bags' hp and their self-sealing. `GunnerSkill` and `NavigatorSkill` are the best fit gunner's and navigator's skill, 0 with none aboard, by the quartermaster's rule (the highest skill among the fit members of the role); the base defence aims the gun deck by `GunnerSkill`, and travel reads `NavigatorDaysFactor` (1 less the tunes' cut per skill point; travel rounds the days and keeps at least one) and `NavigatorAmbushCut` (the tunes' probability per skill point). `CargoHoldCap` and `BrigCap` are the cargo hold's crates and the brig's captives at their levels, and `NegotiationPoints` the points the radio room's level gives every contract. `NegotiationPointsFor(contract)` adds its employer's standing tier's `StandingNegotiationPoints` (+1 from 25, +2 from 60, fewer when disliked, never below none). `Accept(id, terms)` takes an offer on a `Negotiation`, its points fixed on the accepted contract's `Terms`, and is refused, the board unchanged, for a negative term or more than the offer's `NegotiationPointsFor` spent; `Accept(id)` takes it on none. `Standing` is the gang's `Standing`: `CompleteSortie` weighs it after the crew's morale (`Standing.Weigh`), every board refresh rolls its offers' terms by it, `BuyPrice` takes the moored port owner's `StandingPriceFactors`, and each payday restocks a port's shelf and market by its owner's `StandingStockFactors`. `CompleteSortie` reads the terms from `ActiveContract`, never from the flight's own contract, which a menu sortie rebuilds from the launch spec with none: a met primary pays `Negotiation.FeeOf` the base fee while the secondaries' bonus stays on the base fee, the Salvage points add `ExtraPicks` to the skulls' picks, and the Expenses points credit `LedgerCategory.Expenses`, met primary or not, with `ExpensesShare` of the stock fired at its catalogue price (slug has none) and of the `ShopQuote` rise the sortie's damage caused. `RadioOperatorAboard` and `RadioOperatorSkill` read the best fit radio operator by the same rule; `Reveals(hidden)` is how many of a contract's hidden items the board shows: none without a fit operator, at most the radio room's reveal (`RadioRoomReveals`, `CareerTunes.RevealAll` for all), and `WeakOperatorRevealCut` fewer, never below none, from an operator below `RadioOperatorFullSkill`. `RevealCap` is `Reveals(RevealAll)`. `CompleteSortie` also takes the sortie's capture (`TakePrizes`), met primary or not: the result's `Crates` go into the cargo hold (`Crates`, `CrateCount`) dearest first up to `CargoHoldCap`, the rest sold at once at `Cargo.AtOncePrice` under `LedgerCategory.Sale`; a captured zeppelin joins `ZeppelinPrizes` at `ZeppelinPrizePerThreat` times the contract's skulls, and `SettleZeppelinPrize` sells it (`Sale`) or takes its ransom (`LedgerCategory.Ransom`); each captured transport rolls `Cargo.FoundAirframe`, a `Starter` build of the airframe's stock fit (the optional `stockFit` lookup `CompleteSortie` takes, gunless without one) at no wear, which joins the planes or, with the hangar deck full, waits in `FoundPlanes`. A found plane leaves only by `SellFoundPlane` (its sale as `SellPlane`'s, engine and guns into the hold) or `KeepFoundPlane`, which may first sell one gang plane (allowed when the found plane alone could then fly) and is refused while the deck would stay full. While `PrizePending` (a found plane or a zeppelin waits) `Accept` is refused; travel and the rest are not. `SellCargo` sells crates at `CargoPrice`, the moored port's `Cargo.PortPrice` raised by the quartermaster as `SellPrice` is. `FreeName` skips the waiting planes' names too. `TakeCaptives` then puts each prize's `Captives` (`Captive.Roll`, the first of each prize its captain, a pilot) in the brig, `Captives`, pilots before crew and each in boarding order up to `BrigCap`, and names the rest released in the outcome's `CaptiveOutcome`; a full brig blocks nothing. `RansomCaptive` takes one's fixed ransom under `LedgerCategory.Ransom` at whatever port the zeppelin is moored at. The internal `WreckGasCells` wrecks the cells. `RepairGasCells` mends them at a shipyard for the tunes' price and days, holding the shipyard as an upgrade does (`GasCellsRepairRefusal`); `QueueGasCells` puts them in the mechanic's queue as a `ShopJob` named `GasCellsJob` with the tunes' hours as its refit, billed at the in-house share when done. `NextEvent` adds `UpgradeDone` for the shipyard's work, last on a tie, and names a front `GasCellsJob` as `ShopDone`. `TripQuote` prices a trip to a port (`CareerTravel.BaseDays` times `TravelDaysFactor` and `NavigatorDaysFactor`, rounded, at least one day; the tunes' `FuelPerDay` times `FuelPerDayFactor` a day) and names why `Travel` refuses it: an unknown or the moored port, a pending base defence, an accepted contract, the shipyard at work, the port's owner (`Port.Nation`) at a standing below `MooringRefusedBelow` ("<owner> refuses the zeppelin a mooring"), or no cash for the fuel. `Travel` pays the fuel at departure under `LedgerCategory.Fuel`, rolls the ambush (`CareerTravel.Ambushed` at the destination region's threat floor less `NavigatorAmbushCut`), passes the days through the one day loop with the shipyard paused and the queue at the trip's rate, and moors at the destination. An ambush sets `PendingDefence`, the destination, whose setter is the store's and the base defence's seam; while it is set `Accept` and `Travel` are refused and `NextEvent` answers `BaseDefence` in 0 days, so the skip passes none. Nothing in flight reads it. `DefenceContract` is the pending defence as a contract (`JobType.Defence`, no fee, the destination region's threat floor, its world, a seed by the day on its `PendingDefenceKind`'s own stream: `defence` for an ambush, `collectors`, `hunt`), and `TakeDefence` makes it the `ActiveContract`, so the flight check, the launch and `CompleteSortie` fly and apply it as any contract. On a defence `CompleteSortie` charges no ferry fee and `EndDefence` clears `PendingDefence`: a loss (primary not met) pays `DefencePlunderShare` of the cash under `LedgerCategory.Plunder` and wrecks the gas cells, and a win wrecks them when `SortieResult.GasbagsLost` is above 0. Salvage picks follow the contract's threat, the floor. `AbandonContract` on a defence concedes it through `EndDefence` as a loss. A defence of kind `Collectors` won clears `MissedInstalment`; lost with `SortieResult.HullLost` it plunders nothing and sets `Finished` instead (decision 4); every other loss cripples. The design is [../career-mode.md](../career-mode.md); persisted
by `CareerStore`. Events between sorties: `PendingEvent` is the event fired and not yet answered (its id, day and drawn subjects, `CareerEvents`'s `PendingEvent`), and `PendingEventDef` its table entry. While it is set `Accept` and `Travel` are refused ("An event waits for an answer"), the public `AdvanceDays` passes no day, so a wait passes none either, and `NextEvent` answers `CareerEventKind.Event` in 0 days after a pending base defence. A sortie's own days still pass under it, since a payday can raise an event while a contract waits. A payday spent moored rolls `EventTrigger.Payday`; a payday on a trip rolls none. `Travel` without an ambush rolls `EventTrigger.Trip` on mooring, then `EventTrigger.Arrival`, so a trip's event comes first; one event waits at a time. No event fires within `EventCooldownDays` of `LastEventDay`. `AnswerEvent(choice)` clears it and applies the `EventChoice`: cash under `LedgerCategory.Event` (a cost charged as a bill, its shortfall arrears), debt through `Ledger.Owe`, the event's member's morale or everyone's, standing with its faction, heat (a gain marking the week and the region as a sortie's does), fame, its rival's grudge, its member dismissed with a ledger note, a hand of the choice's role rolled on the `event-crew` stream by the day and enlisted while the quarters have room, the gas cells wrecked, and `PendingEventSortie`, which nothing here waits on, with `EventSortieCrew` (below). It answers null, changing nothing, with none pending or no such choice. The moneylender's collectors (decision 11): each payday takes `Ledger.ServiceDebt`'s shortfall. The first short instalment is kept as `MissedInstalment`, the debt warning, and raises the `debt-warning` event unless another waits. A choice with `PayArrears` pays `ArrearsDue` (the shortfall and `CareerTunes.ArrearsPenalty`) when cash covers it, which clears the warning; otherwise it pays nothing. A cleared debt or the collectors beaten clear it too. A second short instalment while it stands sets `PendingDefence` at the mooring with `PendingDefenceKind` `Collectors`; a payday after the law's decay with `HuntOn` sets one of kind `Hunt`. Neither replaces a defence pending or flown, and one raised on a trip's payday moves to the destination, where an ambush takes its place. `Finished` is the end of a career: the calendar stops, and `Accept`, `TakeDefence`, `Travel` ("The career is over"), `Hire`, `AnswerEvent`, every purchase, the repair queue and the shipyard are refused. The save stays. Event sorties (B16): a choice asking for a pilot duel keeps its member in `EventSortieCrew`, a mutiny the first `MutinyDeserters` of `AngryCrew` at the answer. `EventSortieContract` is the pending one as a contract at the moored port's threat floor and world, rolled on `event-sortie` by the day, `Contract.Event` naming the kind and `EmployerKind.Militia` its employer kind: the duel a `Duel`, the merchant a `ClientDefence` for the port's owner (fee `MerchantFeeShare` of the band's low end) or a `CargoRaid` on it, the mutiny a `Patrol`, the hunters a `Defence` against a security company. `TakeEventSortie` makes it the `ActiveContract` as `TakeDefence` does (refused behind a contract, a base defence or an event; a duel or mutiny with nobody left to fly is dropped), and the camera plane has none: `Accept` marks the contract taken with it. `EventRebels` names the active duel's or mutiny's members with the gang plane each takes (their own last plane, else the last free; the captain's last plane, or the first, never), which `SortieOrder` and the flight check never seat. `CompleteSortie` wrecks each downed rebel's plane and settles `SortieResult.Rebels` after the traitor: a duel moves the opponent's morale by `DuelBeatenMorale` or `DuelWonMorale`; a mutiny's deserters leave the crew, downed killed or, bailed out with room, jailed, still up gone with the plane (`SortieOutcome.Deserters`). A duel or mutiny draws no heat or fame, the studio pays `CameraPlaneFeeShare` of the fee for `CameraFilmed` at a met primary (`StudioPay`), and a flown or abandoned event sortie empties the slot.

## src/Session/Career/CareerStore.cs
JSON persistence for careers, one file each under `user://Careers/<name>.json`, after `CampaignProfileStore`. A save first copies the previous file to `<name>.json.bak`, and a file that does not read loads from the backup. Plane builds are nested in `CustomPlaneStore`'s own JSON. A plane saved on pattern 0 that its airframe cannot wear, which an older save's new planes carry, loads in stock paint. A plane's optional `shippedSkins`, written only when set, is its `PlaneInstance.ShippedSkins`; its optional `rockets` (eight cells, a rocket id or null), written only when a cell is set, is `PlaneInstance.Rockets`.
It writes version 3, which carries the crew (`crew.nextId`, `crew.members`) and every port: `port`, the moored port's id, and `ports`, an object keyed by port id each holding that port's `shelf`, `recruits` and `board`. A member writes its `role` by name, so a role added to `CrewRole` shifts no saved one, and only its role's fields; and every field past id, name and role reads as optional, so a later field needs no version bump. The optional `crew.pairing` is the last pairing (plane build name, crew id), a plane gone from the gang dropped on write. A member's optional `morale` is written only away from the default tunes' starting morale, `traitor` only when true and `rival` only when set; a member without them is at the starting morale, no traitor and of no rival. The root's optional `articles` (a mode by name, written only when not wages), `articlesSigned` and `daysAway` (written only above 0) read as wages, nothing signed and no day away when absent. The root's optional `heat` and `fame` (written only above 0), `heatRegion` (a region by name) and `heatThisWeek` (written only when true) read as heat 0, fame 0, no region and a quiet week when absent; they are read before the ports, whose fresh boards the fame lifts. A port's optional `recruits.lift` is the skill lift its pool was rolled with, written only above 0, and the pool rerolls with it on load. A contract's `terms` carry an optional `noQuestions`, written only when spent, so the other three terms' keys stay as they were and an older contract reads 0. The root's optional `standing` (each faction off 0, by id) is read before the ports, so a port the file lacks refills its board at that standing; a file without it is at 0 with every faction. A contract's optional `support` and `cross` (its double-cross), true, are written only when set and read as none when absent.
Each port's recruit pool rerolls from the port's seed, so only its hired slots are written (optional `recruits.hired`). The hold's loose guns and engines (`hold.guns`, `hold.engines`) and a port's market (`shelf.airframes`, `shelf.guns`, `shelf.engines`) are optional too: a file without them holds no parts and rolls the week's market from the port's seed. A port the file lacks rolls the week's shelf and the day's board. A contract writes its `chapter`, read as `C3` when absent, and its optional `terms` (`fee`, `salvage`, `expenses`, the negotiation points), written only when one is spent and read as none when absent. An unknown `port` reads as nothing. An unpicked salvage pool is written as the optional `salvage` (`picks`, `items`), only while one waits, so a quit on the salvage page keeps it. The optional `shop` array is the work queue (plane build name, hours worked, and the optional `refit` hours and `repair` false of a refit job), read empty when absent; a job whose plane is gone is dropped. A plane's `yardDays`, which a save from before the one queue may hold, is never written: on load each day becomes `YardHoursPerDay` refit hours on the plane's job, or on a refit job at the queue's end. The optional `zeppelin` holds `levels`, each module's level by name, the optional `work` (`module`, `days` and `repair` when true) and the optional `cellsWrecked`; it is read before the `shop`, whose `GasCellsJob` is kept only while the cells are wrecked. A file without it, version 3 or older, has every module at level 1. The optional `defence`, the port id of a pending base defence, is written only while one waits; an unknown id reads as nothing. Beside it the optional `defenceKind` is written for a kind other than an ambush, which a file without it reads. The optional `missed` (the debt warning's shortfall) and `finished` (true) are written only when set. The hold's optional `salvaged` (`rockets`, `guns`, `engines` in the hold's shapes) is the salvage-marked share of its counts, written only while a part carries the mark, and a port's optional `broker`, true, is written only while one is there this week; a file without them holds nothing marked and has no broker until the next payday. The hold's optional `cargo` (crate counts by goods name), the optional `foundPlanes` (planes in the planes' shape) and the optional `zeppelinPrizes` (`node`, `price`) are written only while set, so a quit at the debrief keeps every waiting prize; a file without them has an empty cargo hold and no prize. The optional `brig` (`seed`, `rank` by name, `ransom` per captive, and a captured rival ace's `ace` roster id and `aceName`) is written only while the brig holds someone; a file without it has an empty brig. The root's `rivals` (`nextAce`, `gangs`, `aces`, `taken`; a gang's `beaten` and `openings`, an ace's `grudge`, `returns` and `leader` written only when set) is read last; a version 3 file without it rolls the career's rivals from its seed, with no version bump. The root's optional `event` (`id`, `day`, and the `crew`, `faction` and `rival` subjects when set), `eventDay` and `eventSortie` (a kind by name) are written only when set; a file without them has no event waiting, none fired and no event sortie, and an event id the table no longer holds reads as none. The root's optional `eventSortieCrew` (crew ids) and a contract's optional `event` (an `EventSortieKind` by name) are written only when set (B16); a contract with an `event` keeps the factions it names, none included, and is never assigned the seed's.
A version 2 file kept one port's `shelf`, `recruits` and `board` at its root: they become the start port's (Hawaii), the career moors there, and every other port rolls fresh. A version 1 file loads the same way, with the starting crew rolled from its seed. A file of another version, or with any malformed part, reads as nothing.

## src/Session/Career/CrewMember.cs
One member of the gang's crew, by `CrewRole`: the captain (an injury state only, no skills, no
wage), a pilot (Gunnery, Airmanship, Nerve and Teamwork rated 0 to 9 through the `PilotSkill`
indexer, banked experience, `PilotTraits`, an `InjuryState` with its days left, kills and sorties)
or ground crew (mechanic, quartermaster, surgeon, gunner, navigator or radio operator, one skill kept for life). Each member's weekly
asking wage is fixed when they join, from `CareerTunes.WageFor`; the Articles pay from it. `Roll` makes an unenlisted member from a
`CareerDice` stream and a skill band, with a name from a small fixed list, the tunes' starting morale and no traits. `Morale` clamps to 0 to `MaxMorale` 100. `Traitor` is the weekly roll's fact, and `Rival` the rival gang a `RivalAce` member came from, null until the rivals attach one.
The traits after Hothead are Greedy (a bigger asking wage and share), Loyal (never angry, never a traitor, holding the code `CareerTunes.CodeBreakingJobs` breaks) and RivalAce (ace of another gang). `InjuryOutcome` (unhurt, wounded, badly hurt, killed) is what a crash roll came to.

## src/Session/Career/Articles.cs
`ArticlesMode` (wages, shares, mixed) and the pure rules on a member, the mode and the tunes. `WageOf` is the paid wage: the
asking wage in full, none, or `MixedWageShare` of it. `ShareOf` is the fraction of each payment a member takes: none under
wages, `SharesShare` or `MixedShare`, times `GreedyShareFactor` for a Greedy hand. `SkillPenalty` is `LowMoraleSkillStep`
below `LowMoraleLine`, which `SortieOrder.PilotOf` takes off every skill a seat carries into the flight, never below 0;
a fresh crew starts at `StartingMorale`, above the line, so a pinned `--career-seed` sortie flies its own skills. `Leaves`
is morale below `LeaveMoraleLine`, `Angry` morale below `AngryMoraleLine` in a hand not Loyal, and `TraitorChance` the
weekly chance, linear from `TraitorChanceAtFullMorale` to `TraitorChanceAtNoMorale`, 0 for a Loyal hand. `BreaksCode` is a
Loyal hand on a job in `CodeBreakingJobs`. None of them applies to the captain.

## src/Session/Career/Heat.cs
Heat's and fame's rules, pure in a contract, a sortie's result and the tunes; `CareerState` holds the two numbers. `GainOf` is a flown contract's heat, each source once: `HeatBrokerWork` for a broker's contract, `HeatNationTarget` for a target of kind nation, `HeatCivilianJob` for a job in `CivilianJobs` (a cargo raid, which robs merchants), `HeatPerPrize` per prize boarded, and being seen: `HeatSeenFailed` for a primary not met (the enemy left flying) and `HeatPerWitness` per enemy pilot who bailed out. The sum is cut by the contract's No questions points (`Negotiation.HeatShare`). A base defence draws none.
`FameOf` is `FamePerContract` for a met primary, `FamePerAce` more on a met bounty or duel (its primary is the ace) and `FamePerPrize` per prize, and `FamePerThirdDown` per team 3 plane the gang downed (`EnemyDown.Third`, B11). The four lines are constants: `FeeLine` 25, `HuntersLine` 50, `ClosedLine` 75 and `HuntLine` 100. `Lawful` is a port whose owner (`Port.Nation`) is a faction of kind nation; every shipped port is one. `LawFee` is `LawFeePerHeat` a heat point from the fee line.
`Hunted` is the hunters' ambush roll on a trip into the hunted region, on its own `hunt-<port id>` stream keyed by the departure day at `HuntedAmbushChance`. `ReachesHigh` is whether a board offer takes the higher of its two threat draws, on the port's `fame` stream by offer id at `FameBoardReachPerPoint` a fame point up to `FameBoardReachMax`, false at fame 0 with no draw. `RecruitLift` is a skill point of the recruit band per `FamePerRecruitPoint`. So at heat 0 and fame 0 no board, recruit or ambush draw moves. Every number is provisional.

## src/Session/Career/CareerTunes.cs
Every economy number the career uses, each a tune for playtesting: starting money and debt, the
weekly upkeep and its share per module level above 1, the zeppelin's per-level rows (`UpgradeCosts` and `UpgradeDays`, the hangar deck and crew quarters caps, the machine shop, gun deck, gas cells and engines factors, the radio room's negotiation points and reveals, the cargo hold and brig caps, read through `AtLevel`), the cargo's crate prices, per-port goods and factors, the share a crate sold at once fetches, a captured zeppelin's price per skull and ransom share and the fitted-plane chance, a captive's ransom per skull for crew and for a pilot, the radio operator's full skill and a weaker one's reveal cut, what one negotiation point buys (`NegotiatedFeeShare`, `NegotiatedSalvagePicks`, `NegotiatedExpensesShare`), a contract's modifiers (the weather's chance, threat and fee shift, the ambush's chance and threat, the bonuses' count, chance, pay share and time limit, and the jobs each bonus suits, `BonusSuits`), the wrecked cells' days factor and their repair price, days and mechanic hours, the pilot and ground crew wage bands (`WageFor`, linear in skill), a hire's fee in weeks of wage (`HireFeeWeeks`) and a raised skill's share of the wage step (`RaiseWageShare`), the starting crew's
skill band and ground crew, the recruit pool's size, pilot share, skill band and trait odds, the Articles' rates (the Greedy wage and share factors, the mixed wage share, the shares and mixed share per member), morale's starting value, its gain or loss per cause and its lines (low skill, angry, leave, the mutiny's share and minimum) and the traitor chance at full and no morale, the traitors' turn chance, warning second and gap, sabotage and tip-off chances, the tip-off's ambush rise and the radio operator's catch per skill, experience per sortie and per kill and the skill point cost curve (`SkillPointCosts`), the injury odds by bail-out and damage, the days out, the skill loss chance and the surgeon's cut, a wingman's Talker and the Gunslinger's aim and fire-cone bonuses, the flight orders' Teamwork delay and Cover me leash (`OrderDelay`, `CoverLeash`, linear in Teamwork) and the Use rockets wait share, the yard's repair prices, the mechanic's hours by skill (`MechanicHoursFor`) and per fix, a refit's swap factor, removal share and hours a hardpoint, the port crew's hours a day and the port and shipyard factors on the mechanics' (`YardHoursPerDay`, `PortWorkFactor`, `ShipyardWorkFactor`), the in-house and Careful repair shares, the quartermaster's buy and sell shares per skill, the navigator's days and ambush cuts per skill, travel's km a day, days band, fuel a day and ambush chance with its step per threat floor point, the board's size, each region's threat floor (`ThreatFloors`, `ThreatFloorOf`) and the fee bands, the standing a contract moves (`StandingGain`, `StandingTargetLoss`, `StandingOtherEnemyLoss`, `StandingFailedLoss`), its tiers (`StandingTierFloors`) and the per-tier rows on negotiation points, fees, buy prices and stock, the mooring refusal line and the support flight's chance, the rivals' count, starting strength and lieutenants, their weekly growth, shrink and bounds, take chance per strength point and lieutenant replacement weeks, the grudge per contract, down, prize and ace, an escaped ace's weeks away and dearer-plane chance, and a captured ace's ransom factor, ammunition and rocket
prices and shelf stock, the market's weekly airframes, guns and engines, the sell rate, the broker's rate and weekly chance (`BrokerSellRate`, `BrokerChance`), the salvage ruin chance and picks per skull (`SalvagePicks`), and the gang zeppelin's mooring radius and floor, trapeze hang, homeward window, ferry fee per plane and skull and relaunch wait (`MooringRadius`, `MooringMinAltitude`, `TrapezeHangSeconds`, `HomewardSeconds`, `FerryFeePerThreat`, `RelaunchWaitSeconds`). Plane, gun, engine and armour prices are not here; they are
`Flight/Hangar/HangarEconomy`'s decode. Starting values: [../career-mode.md](../career-mode.md),
"Economy tunes". Heat and fame's block holds each heat source's gain and `CivilianJobs`, the weekly decay, the No questions cut, the law's fee per heat point, the hunted ambush chance, the fame per contract, ace and prize, and fame's reach on the board and points on the recruits, every one provisional. The events' block holds `EventChances`, each trigger's chance, and `EventCooldownDays`, both provisional; `Quiet` is the defaults with every chance gone, for a test's career that must not be blocked by an event it did not ask for.

## src/Session/Career/CareerDice.cs
The career's randomness, a pure function of the career's seed, a stream name and up to three
integer keys, through splitmix64. Kept apart from `Utils/Rng`, whose master changes per sortie;
a career's seed is saved with it. The board keys by offer id and the shelf by week, each on its
port's seed: the start port's is the career's own, every other port's a draw keyed by its id.

## src/Session/Career/Ledger.cs
Cash, debt and the entries that moved them, by day and category (`Fitting` is armour and hardpoints the hangar bought, `Fuel` a trip's fuel, `Ferry` a near sortie's planes brought home off the hook, `Expenses` the employer's negotiated share of a sortie's stock and repairs, `Ransom` what an owner paid for a captured zeppelin or a captive, `Plunder` the cash raiders take from a lost base defence, `Shares` the crew's shares under the Articles, `LawFee` a lawful port's weekly fee to a wanted gang, `Event` what an event's answer earned, cost or owed). `TrySpend` refuses a purchase
cash cannot cover; `Charge` pays a bill and turns the shortfall into debt as arrears; `Owe` moves the debt with no cash, never below none; `PayDebt` pays debt from cash, refused when cash cannot cover it; `ServiceDebt`
adds the weekly interest, pays the instalment and returns what of it cash could not cover. Cash never goes below zero.

## src/Session/Career/PlaneInstance.cs
One owned plane: a `CustomPlaneDef` build unchanged, the armour units each zone has lost, the
damaged parts (four gun slots, the engine), and sorties and kills as flavour. A zone holds its
build's presses times five units, and the two wings stay independent. `Fixes` splits a full repair
into `RepairFix`es in the queue's order (the engine, each damaged zone, each damaged gun), each with its yard price (the tunes and the hangar economy's part prices) and its work hours;
`Mend` makes one fix good. `CanFly` needs the plane out of the work queue (`InShop`), an engine fitted and working and every
armoured zone holding, so a bare plane cannot fly. `BareValue` is what a sale prices: the airframe, its hardpoints and the armour it still holds.
`ShippedSkins` marks a plane that flies its airframe's shipped skins under no scheme (a salvaged one until it is painted), its build keeping stock paint underneath for the Paint tab. A wingman seat carries the mark into `AiSpawn.ShippedSkins`; the captain's seat launches `FlownBuild()`, a copy in the first pattern the airframe cannot wear with its decals kept, which the player's painter leaves unpainted. The hangar's live picture shows the shipped skins too.
`Rockets` is the player's rocket choice per pylon cell, kept on the plane through seat changes and sorties; each sortie's flight check starts from it, and an uncovered rack flies empty without clearing it.

## src/Session/Career/Hold.cs
The zeppelin's hold: gun rounds per calibre and kind (`AmmoLine`, which `OfWeapon` reads off a gun's `wep_30` to `wep_73` id), rockets per `wep_*` id, loose guns by calibre row (`GunStock`, one count
a barrel, so `AddGun` puts a twin mount in as two) and loose engines (`EngineStock`: the engine id and one of the three engine sizes the airframes' engine bases price, so it fits only airframes of its
size). A damaged gun or engine counts apart from a whole one. A flight check loads ammunition from it and a debrief returns what was not fired. Of the rockets, guns and engines, a share carries the
salvage mark (`SalvagedRocketsOf`, `SalvagedGunsOf`, `SalvagedEnginesOf`, added with `salvaged`). A take spends the unmarked first unless `salvagedFirst`, and the marked share never exceeds what is
left, so a part fitted onto a plane and taken off again comes back unmarked. The ammunition vocabulary is [../formats/loadouts.md](../formats/loadouts.md)'s.

## src/Session/Career/CareerPorts.cs
The eight ports as a static table, one per world (`Port`: id, name, world, `CareerRegion`, lat/long,
shipyard, nation), the start port first; a save keys a port by its id. `Nation` is the map nation the
port lies in, the `Factions` id that owns it and is the law there. It is `CareerNations.NationAt`'s
answer where the simplified polygons hold the port (a unit test keeps the two agreeing), and named for
Kapuai, La Push and Catalina, which they leave at sea, so the career reads no polygons. A `Lawless` port (Sky Haven, phase 5 decision 16) answers to no one: no law's fee, never closed by heat, never refused for its owner's standing. `PortState` is what a career keeps of one port, its
`PortShelf`, `RecruitPool` and `ContractBoard`, all drawn on the port's own seed. The table and its
provisional positions are the plan's (`docs/PLAN-career-zeppelin-travel.md`, A1).

## src/Session/Career/Zeppelin.cs
The gang's zeppelin as state only: each `ZeppelinModule` (hangar deck, machine shop, crew quarters,
gun deck, gas cells, engines, radio room, cargo hold, brig) at a level 1 to `MaxLevel` 3, every one 1 on a new career; `Work`, the
shipyard's `YardWork` in progress (a module raised a level, or with `Repair` the gas cells mended, and
its days left), with `InYard` true while it runs; and `GasCellsWrecked`. The internal `SetLevel` is
the store's and the upgrade's seam. `CareerState` prices, refuses and passes the days, reading what a
level does from the tunes' per-level rows.

## src/Session/Career/CareerTravel.cs
Travel's arithmetic between two ports, engine-free: `Km`, the great-circle distance by the haversine
formula on a 6371 km sphere; `BaseDays`, the km over `CareerTunes.KmPerTravelDay`, rounded up and
clamped to `TravelDays`; `AmbushChance`, the tunes' base plus their step per threat floor point above
1, less the navigator's cut, never below 0; and `Ambushed`, the roll on the destination's own
`ambush-<id>` stream keyed by the departure day. `Trip` is what `CareerState.TripQuote` and
`CareerState.Travel` return: days, fuel, the refusal or null, and whether an ambush struck.

## src/Session/Career/PortShelf.cs
One port's shelf. Slug is never sold, since every gun carries it without limit; specialist rounds and rockets come from a
stock rolled each week from the port's seed, rounds in lots of a hundred. The market beside it
(`RestockMarket`, on a dice stream of its own) rolls `MarketAirframes` bare airframes weighted by the
inverse of the catalogue's availability threshold, up to `MaxMarketGuns` guns per calibre and
`MarketEngines` engines. Both take a stock factor, the port owner's `StandingStockFactors`, which scales every count after the roll (rounds in whole lots), so the draws never move. The shelf holds stock only; `CareerState` prices and pays.

## src/Session/Career/RecruitPool.cs
One port's weekly recruit pool: `CareerTunes.RecruitPoolSize` candidates rolled from the port's
seed and the week, each a pilot by the tunes' share or else one of the six ground roles at even odds,
skills in the recruit band, a pilot with up to two of Gunslinger, Careful, Hothead, Greedy, Loyal and RivalAce, and the
`WageFor` asking wage, a Greedy pilot's times `GreedyWageFactor`. Trait t draws the pick stream's index 2 + t in that
order, so the appended traits keep every earlier recruit's draws. `Take` removes a hired candidate until the next weekly restock; only the
hired slots are saved. `Restock`'s lift (`SkillLift`, fame's `Heat.RecruitLift`) shifts the whole band up, kept within the top skill, so every draw keeps its value and a skill rises by the lift; the save keeps the lift.

## src/Session/Career/ContractBoard.cs
One port's contract board, the `Contract` record and the `Negotiation` record, the points an accepted contract spent on Fee, Salvage and Expenses with what each buys at the tunes' rates (`FeeOf`, `ExtraPicks`, `ExpensesShare`, the last capped at all); an offer and an older save's contract carry `Negotiation.None`. Each day expired offers drop and empty slots
refill to the board size. An offer's threat is the lower of two draws above the port's region's floor, its fee a draw in its threat's band, and its seed is what the mission generator builds the sortie from. Its `Chapter` is the port's world, `C3` for a contract made without a port.
Its job is drawn evenly among those the world can fly (`CareerDirector.CanFly`): patrol, strike, bounty, duel, client defence, zeppelin assault, cargo raid, escort and ground defence, a world with no target model offering no strike and no ground defence. Patrol, strike, bounty and duel are a modulo over draw 3; each job appended after them then takes the slot on a draw of its own at 1 in its count in the list so far (reservoir sampling), so every job stays as likely and a seed changes job only when a later job takes it.
The fee drawn in the band is times `CareerTunes.FeeFactor(job)` (a bounty's, a duel's, a client defence's, an escort's and a ground defence's at the client defence's, and an assault's above 1), still in hundreds. Offer ids are unique on one port's board.
Each offer then takes its `EmployerFaction` and `TargetFaction` from `Factions.Assign`, which draws on the contract's own seed, so no `"board"` draw moves and `EmployerKind` keeps its four values; appending one would re-roll every pinned `--career-seed=` offer. A save writes the two ids as optional keys, and a contract saved without them rolls them from its seed on load, with no store version bump.
`Refresh` takes the career's `Standing` (none is neutral), and each offer's terms follow its employer's tier after the roll, never by rolling differently: a neutral employer's offer is the roll as it fell. A hated or disliked one still offers its work, its fee drawn as before times `StandingFeeFactors`. A trusted one offers the higher of the two threat draws, its fee from the same fee draw in that threat's band, and `Support`, a friendly flight, at `SupportFlightChance` on the `"support"` stream keyed by the contract's seed. Nothing flies the support yet. `Negotiation`'s fourth term, `NoQuestions`, takes `NoQuestionsHeatCut` of the contract's heat off per point (`HeatShare`, never below none); it defaults to 0, so a three-term construction and an older save's contract spend none on it. `Refresh` takes the gang's fame: an offer `Heat.ReachesHigh` picks takes the higher of its two threat draws, its fee then drawn in that threat's band on the same draw; at fame 0 nothing moves. `Refresh` also takes `held`, the offers rivals took that have not yet expired (`Rivals.HeldAt`), and keeps that many slots empty, so a take moves no later offer. `Contract.Event` (B16) names an event sortie's kind, or the camera plane on a contract taken with it; the board never rolls it.

## src/Session/Career/ContractModifiers.cs
What a contract carries beside its job, pure in its seed and world on the `"modifiers"` dice stream at fixed draw indices, so nothing is saved and no generator draw moves: its weather (a `WeatherVariant`, mission folder and label, or none), its world's night, a hidden ambush (never on a duel, an escort or a base, client or ground defence, `AmbushSuits`) and up to `MaxBonuses` hidden `BonusObjective`s, each paying a share of the base fee, drawn among the kinds the job suits (`CareerTunes.BonusJobs`).
The double-cross (B13, decision 9) is the one hidden item the board rolls and saves: `Crosses` rolls `Contract.DoubleCross` on the `"cross"` stream (`CrossStream`, key 0) as `ContractBoard` draws the offer, at `DoubleCrossChance`, plus `DoubleCrossBrokerChance` on broker work and the employer's tier's `DoubleCrossTierChances` (hated and disliked), so a later change of standing never moves it. It takes the jobs an ambush suits and an employer faction; a crossed contract rolls no ambush, so `DoubleCross` takes the ambush's place among the hidden items.
The board shows the weather and night always and `CareerState.Reveals(Hidden)` of the hidden items, the ambush or double-cross first, then the bonuses in roll order; revealing never changes the roll. `Fee` adds the weather's share, `Threat` the weather's skulls and, once shown, the ambush's.
`CareerWeather` reads the committed `CSVM/data/career_weather.json` (folder names and derived labels, no game data): per world its night flag and the campaign missions whose `weather.json` differs from `IA1`'s. The release tier's `career-weather` suite measures it from the install, fails on drift and writes the fresh file to its scratch folder, and checks every variant keeps its world's day or night. C3 and C5 ship one weather and roll none.
A sortie flies the rolled weather: `SkyStage` hands `WeatherRig.Build` the folder `MissionSpec.WeatherMission` names. The Enhanced lighting tune and its clouds and GI layers key on that folder; `lighting.json`'s night flag stays keyed on the world's `IA1`, so no roll changes a world's day or night.
`BonusObjective.Met` is a bonus's rule over the ending's `BonusFacts`, every kind needing the primary met: no transport lost (no friendly hull lost or hurt), finish under its `Seconds`, capture instead of destroy (a boarding), a kill by the captain with its `Weapon`, and a duel's `HitRate` (the captain's cannon hits over rounds fired above `CareerTunes.DuelHitRate`), which a duel rolls in the weapon kill's place (`CareerTunes.BonusSuits`). An escort rolls no finish time, its primary being a time. A ground defence rolls neither no transport lost nor capture instead of destroy. A pilot duel or mutiny (`Contract.Event`, B16) carries no weather, ambush or bonus.

## src/Session/Career/RolledAce.cs
A bounty's or a duel's ace, pure in the contract's seed on the `"ace"` dice stream at fixed draw indices, so nothing is saved and no generator or modifier draw moves. It holds a name, a stock airframe drawn in proportion to `MissionGenerator.PlaneValue` among the eleven the generator's enemies fly in every world, a militia of the Instant Action table that flies that airframe (its paint, the player's own excluded), four pilot skills in `CareerTunes.AceSkill` with `AceTrait` at `AceTraitChance`, and `Value`, the airframe's value times the top skill factor, what it costs the opposition budget.
`Stats` gives the nine original stats through `CareerDirector.SkillsOf`. `AceNames` reads the committed `CSVM/data/career_ace_names.json`, nicknames and surnames written for the remake; a missing file names every ace `RolledAce.Unnamed`. `AceNames.Shipped` is that file read on first use, which the rivals' roster names its aces from; the test assembly binds it from the repository's file. `Mint` makes a rival's roster ace from a seed of its own: `Roll`'s name, skills and trait, and an airframe drawn on the `"ace-mint"` stream over the gang's airframes in its livery. A name already in `taken` (every name ever on a roster) is re-rolled on `"ace-rename"`, so `Roll`'s own stream never moves. `Of` turns a roster ace's launch values (`CareerAceSpec`) into the ace a sortie spawns, with its `Roster` id.

## src/Session/Career/Cargo.cs
The cargo's vocabulary and prices. `GoodsKind` is what a crate holds, priced by `CareerTunes.CrateBasePrices`; `Cargo.PortPrice` is the base times the port's factor (`CargoPortGoods` names per port one kind at `CargoDearFactor` and one at `CargoCheapFactor`, every other kind at the base), and `AtOncePrice` is the base times `CrateAtOnceShare`, what a crate fetches sold at the debrief with the hold full.
`PrizeKind` (transport, zeppelin) is what a `CapturedPrize` is: both carry crates, only a transport rolls the find and only a zeppelin is sold or ransomed whole. `ZeppelinPrize` is a captured hull waiting for that call, by node and price, with its `Ransom`. `PrizeOutcome` is what the debrief shows of a capture: crates stowed, crates sold at once and their cash, and the planes found.
`FoundAirframe` is the fitted-plane find, pure in the career's seed, the day and the prize's index on the `plane-find` stream: draw 0 against `FittedPlaneChance`, draw 1 the airframe weighted by the availability column.

## src/Session/Career/Brig.cs
The brig's vocabulary. A `Captive` is one prisoner held for ransom: its `CaptiveRank` (crew, or a pilot, a prize's captain), its ransom fixed at the capture (`CareerTunes.CaptiveCrewRansom` or `CaptivePilotRansom` times the contract's skulls) and its seed, drawn by `Roll` on the `captive` stream keyed by the day, the prize and the captive. Its `Name` is pure in that seed on the `captive-name` stream, from `AceNames`, the rolled aces' committed list; with none loaded it is `Captive.Unnamed`. `CaptiveOutcome` is what the debrief shows of a sortie's captives, held and released. A captured rival ace keeps its roster id (`Ace`) and its name (`AceName`), which `Name` returns. `Faction` is the faction it flew for: the contract's target faction, or a rival ace's gang; a captive saved before factions has none, and its release moves no standing. `Recruit` turns a captive into a crew member, not yet enlisted, at `CareerTunes.CaptiveRecruitMorale`: a rival ace's roster entry makes a pilot with its name, skills and traits plus `PilotTraits.RivalAce`, its gang as `CrewMember.Rival`; otherwise a pilot captive rolls a pilot and a crew captive a ground hand of a role drawn at index 8, through `CrewMember.Roll` on the `captive-recruit` stream keyed by its seed, under the captive's name.
`CareerState` holds the brig (`Captives`, `TakeCaptives`, `RansomCaptive`, `RecruitCaptive`, `ReleaseCaptive`) and `CareerStore` saves it, `faction` an optional key. Recruiting costs no fee and is refused with the quarters full or the career finished; a recruited ace's roster entry becomes `Defected` and its gang's grudge rises by `CaptiveRecruitGrudge`. Releasing raises the faction's standing by `CaptiveReleaseStanding` and fame by `CaptiveReleaseFame`; a released ace goes back to its gang active with its grudge flag cleared, and the gang's grudge falls by `CaptiveReleaseGrudgeCut`. A ransomed ace goes back active with its grudge flag kept.

## src/Session/Career/Boarding.cs
Phase 4 decision 10's surrender and boarding rule, engine-free and keyed on one hull rather than a job. `Surrenders` is a prize's engines dead or an escort of at least one plane all down. `Boards` asks a surrendered prize, a level plane (`LadderSwitch.IsLevel`, 45 degrees) and `InCone`, the cone placed under the boarding point the caller passes: apex at the point, axis straight down `BoardingConeLength`, base radius `BoardingConeRadius`. The point is a cargo hull's side crane hook (`hookpoint`), else the hull's origin. `ZeppelinCargo` is a captured zeppelin's crates, `PrizeZeppelinCrates` of one goods kind on the `prize-cargo` stream, pure in the contract's seed. `RaidCargo` is a boarded cargo raid's crates, `PrizeZeppelinCrates` plus `CargoRaidCratesPerThreat` a skull, each crate's goods drawn on the `raid-cargo` stream. `CareerDirector` runs it.

## src/Session/Career/SiteCatalogue.cs
The places on one chapter world a generated sortie can use, harvested at runtime and never committed: routes from the chapter's `AiNets` (a net with a trailer is dropped, its points being offsets around a moving target), ground candidates under them one per 400 m cell, each mission's `PLAYER_INIT` start and its zeppelin starts.
`CareerDirector.HarvestSites` hands it the chapter's campaign missions and its Instant Action mission `IA1` (every chapter ships exactly one); the nets are chapter-wide, so the missions add starts and zeppelins, never ground.
Terrain is not judged here: `CareerLandSites` drops the sea before generation, and flat ground is the placer's check. Area queries measure on the ground plane.
Each `ZeppelinSite` names its record (hull node, mission folder, authored team), and `Mooring` is the world's mooring (decision 13): a Pandora record (`PandoraNode`, `piratezep`, authored in every world's campaign missions) before a friendly one before any, the one nearest the mean of the mission starts. It is computed at runtime from the harvest, never committed. `Client` is the hull a client defence guards and an escort keeps alive: the first harvested record authored `ally`, else the first cargo hull not authored `enemy`, else `IA1`'s `multiplayer1zep` (`ClientFallbackNode`), never a Pandora. That reads `cargozep1` (M01) on C3, `cargozep2` (M05) on C4, `workersvoyagezep` (M02) on C5 and `multiplayer1zep` on the other five. `Assault` is a zeppelin assault's target, `IA1`'s `multiplayer1zep` on every world. `Cargo` is a cargo raid's transport: the first cargo hull authored `enemy`, else the first not authored `ally`, else `Assault`'s hull. That reads `cargozep2` (M05, enemy) on C2, `cargozep1` (M01, unauthored, `deactivated`) on C3, `cargozep1` (M03, enemy) on C5 and `multiplayer1zep` on the other five (C4's cargo hulls are both `ally`).

## src/Session/Career/CareerLandSites.cs
Which ground candidates stand on land, per chapter, read from the committed
`CSVM/data/career_land_sites.json` (positions to the metre, no game data). The generator runs before
any world exists, so this keeps a strike off the sea and the briefing true to what flies. A
candidate is listed when `WorldGroundProbe` finds land under it and a lone supply dump finds a spot
near it by the placer's own ring search. The release tier's `career-worlds` suite measures all eight
worlds, fails on drift and writes the fresh file to its scratch folder; the gate's `career-land-sites`
measures C3 alone. The thin worlds list none (C1B, C1C and C2B), which no strike reads, since
those worlds ship no target model. A chapter the file does not list keeps every candidate.

## src/Session/Career/CareerNations.cs
The nations of the strategic map as lat/long rings, read from the committed
`CSVM/data/career_nations.json`, and `NationAt`, which answers the nation a position lies in by
point in polygon, or none at sea. `scripts/ConvertCareerNations.ps1` writes the file from the fan
atlas's KMZ, which stays local. A nation is a list of rings and a point in any of them is inside;
where two borders overlap the first nation by name wins. A missing file reads everywhere as sea.

## src/Session/Career/Factions.cs
The career's factions, read from the committed `CSVM/data/career_factions.json`, so a later faction is a row with no code change. A `Faction` has an id, a display name, a `FactionKind` (pirate gang, corporation, security company, militia, nation), a livery (an Instant Action militia name, or null for the shipped skins), its enemies (faction ids) and the jobs it offers.
The rows are Instant Action's twelve livery groups in the user's kinds (Fortune Hunter, the player's own, is no faction) and the five map nations that own a port, each with its polygon's name as its id and no livery. Kinds are the user's; enemies, jobs and the weight below are provisional tunes.
`Assign` gives a contract its employer and target, pure in the contract's seed on the `"faction"` stream at fixed draws (0 the employer, 1 the target). The employer is of a kind `KindsOf(EmployerKind)` names (a nation; a corporation or security company; a militia or pirate gang; any for a broker), among those offering the job where one does, the port's own nation weighed `CareerTunes.HomeNationWeight`.
The target is one of the employer's enemies, a pirate gang on a client defence, an escort or a ground defence where it has one. A base defence names neither. The table's order is the draw order, so a new faction is appended.
`Shipped` is the committed table read through `res://` on first use; the test assembly binds it from the repository's file at load, since `res://` needs the engine.
`AirframesOf` is a faction's stock airframes, its livery's Instant Action group's aircraft (`InstantAction.Militias`), empty for a faction with no livery.
`CareerDirector.SortieOf` puts the target on `CareerSortieSpec.Target`, which the launch's contract carries back to the generator, and its livery on `CareerSortieSpec.Livery`; the director paints every enemy but the ace in it (`MilitiaPaint`, as an Instant Action wave is painted); an ace keeps its own militia's paint.

## src/Session/Career/Standing.cs
The gang's standing with each faction by id, clamped to -100 to 100, 0 for a faction never moved; `All` holds only the factions off 0. `Weigh` applies a flown contract: met, the employer gains `CareerTunes.StandingGain`, the target loses the smaller `StandingTargetLoss` and each other enemy of the employer the smaller again `StandingOtherEnemyLoss`, so a gang can keep a balance; failed, the employer loses `StandingFailedLoss`. A base defence names no faction and moves none. A met double-crossed contract (B13) then takes the gain back off its employer and `DoubleCrossStandingLoss` more, in `CareerState.CompleteSortie`.
`Tier` maps a standing to 0 (hated) to 4 (trusted) by `StandingTierFloors` (below -60, below -25, neutral, from 25, from 60), and each per-tier tune row is read at it: the employer's negotiation points (`StandingNegotiationPoints`), the offer's fee factor (`StandingFeeFactors`), the port owner's buy price and stock factors (`StandingPriceFactors`, `StandingStockFactors`). The neutral tier, 2, changes nothing, so a career at standing 0 rolls, prices and stocks as before. `SupportStream` is the `"support"` dice stream a trusted offer's support flight rolls on.
`CareerState.Standing` holds it and `CareerStore` saves it. Every number is a provisional tune.

## src/Session/Career/Rivals.cs
The career's active rival gangs and their named aces' roster, engine-free and saved whole. `Rivals.Roll` picks `CareerTunes.RivalCount` of the faction table's pirate gangs (all of them when the tune asks for more), without repeats on the `"rivals"` stream, so a pirate gang appended to the table joins the draw with no code change. Each `Rival` gets a home `CareerRegion` (distinct on `"rival-home"`, repeating only past five rivals), a strength in `RivalStrength` and its lieutenant count in `RivalLieutenants` (on `"rival"` keyed by its index among the pirate gangs), a `Grudge` of 0 clamped to 0 to 100, and a leader and its lieutenants minted at once.
A `RosterAce` has a stable roster id (`NextAceId`, never reused), its gang, a name, a stock airframe, the militia it wears, four skills, traits, an `AceState` (active, captive, dead, defected to the gang), the `Grudge` flag and `ReturnsOnWeek`; `Available(week)` is active and back, and `Spec` is its plain launch values. `Mint` rolls one from a seed on the `"rival-ace"` stream keyed by its roster id through `RolledAce.Mint`: `RolledAce.Roll`'s name, skills and trait on that seed's own `"ace"` stream, an airframe drawn over the gang's `Factions.AirframesOf` and the gang's livery, or the rolled airframe and militia for a faction with none. No contract's `"ace"` draw moves, and no two aces ever on the roster share a name.
`Tick` is the weekly simulation, run last at `CareerState`'s payday. Each rival's strength grows by `RivalGrowth`, or shrinks by `RivalShrink` when `Beaten` since the last payday, within `RivalMinStrength` and `RivalMaxStrength`. A rival whose leader is no longer active promotes its best lieutenant by skill sum (a new ace when none is left) and its grudge resets to 0: the gang goes on. A lieutenant short of the rival's count is due `RivalReplaceWeeks` on (`Openings`) and minted when due. Then, at `RivalTakeChancePerStrength` a strength point on the `"rival-take"` stream keyed by the week and the faction's table index, the rival takes one offer not aimed at itself from a board of its home region. The offer leaves the board as a `TakenOffer` (port, id, expiry, rival), and `HeldAt` keeps its slot empty until it would have expired, so every other offer of the board is the one a career with no take rolls.
`Weigh` applies a flown contract whose `TargetFaction` is an active rival: its grudge rises by `RivalGrudgeFlown`, `RivalGrudgePerDown` for each enemy the gang downed (a team 3 plane, another gang's, adds none) and `RivalGrudgePerPrize` for each prize taken, and a met primary marks it beaten. `Escape` sends an ace away for `AceReturnWeeks` with the grudge flag, and brings it back either in the cheapest of its gang's airframes dearer than its own (at `AceReturnPlaneChance` on `"ace-return"`, or always when every skill is 9) or with a point on its lowest skill. `Join` puts a defecting crew member on a rival's roster with their name, skills, traits and the airframe they flew off in, in the gang's livery and with the grudge. `Attach` gives a `PilotTraits.RivalAce` member with no `CrewMember.Rival` an active rival on `"rival-recruit"` keyed by the crew id.
`CareerState.Rivals` holds it: `New` rolls it, every board refresh holds its taken slots, `CompleteSortie` calls `Weigh` after the standing, `Hire` calls `Attach`, and `SettleAce(aceId, downed, bailed, threat)` is the sortie result's seam for an ace's fate. Downed, the ace's gang is beaten and gains `RivalGrudgePerAce`; bailed out with room in the brig it is captured as a pilot `Captive` keeping its roster id and name, ransomed at `AceRansomFactor` times a pilot's; downed without a bail-out it is killed; alive at the end, or bailed out with the brig full, it escapes. B12 flies them. `Target` is the ace a bounty or a duel against an active rival hunts, `Flying(gang, week, seed)` one of the gang's available aces drawn on `"rival-fly"` by the contract's seed (null with none, which leaves the contract its rolled ace), and `LawAce` is B15's heat-100 law ace: a roster ace of the nation's faction in no gang, minted when the nation has no active one and null while it is away, settled by `SettleAce` as any other with no grudge to raise. `CompleteSortie` settles each roster ace of the result after the prisoners, a down by its `EnemyDown.Ace` and `Bailed`, one still up through `SortieResult.AcesAlive`, and returns the fates in `SortieOutcome.Aces`. Every number is a provisional tune.

## src/Session/Career/CareerEvents.cs
The events between sorties, read from the committed `CSVM/data/career_events.json`, so a new event is a row with no code change. The rows are deserialized strictly: an unknown key, trigger, role, trait, module or sortie kind fails the file, which then loads as `None` with a warning; an event with no id or no choice is dropped. `Shipped` is the table read through `res://` on first use; the test assembly binds it from the repository's file at load.
A `GangEvent` has an id, an `EventTrigger` (arrival, a payday spent moored, a trip), a weight, its `EventConditions`, a text and its `EventChoice`s. The conditions are bounds on heat, standing, cash, debt and a module's level, and the flags mutiny brewing (`CareerState.MutinyBrewing`), a lawful moored port, sound gas cells, a captive in the brig, room in the quarters and a fit member of a role aboard. Whose standing is read is `Faction`: the moored port's owner, the faction the gang stands best with, or an id. The member fields (a role, a trait, a traitor, a morale band and a count) pick the event's crew member past the captain, never of the role asked aboard; a choice moving one member's morale or dismissing them also needs one. A grudge bound, or a choice moving a grudge, needs a rival, the one with the highest grudge, the table's order breaking a tie.
A choice's outcome is cash, debt, the member's morale, everyone's, standing, heat, fame, the grudge, the member leaving, a hand of a role joining, the gas cells wrecked, and an `EventSortieKind` (the pilots' duel, the merchant defended or robbed, the camera plane, the mutiny, the bounty hunters) kept pending for `CareerState.TakeEventSortie` (B16), and `PayArrears`, the debt warning's payment. An event of weight 0 is never drawn: the career raises it (`DebtWarning`). `PendingEvent` is a fired event's id, day and subjects (crew id, faction, rival), which `CareerState` holds and `CareerStore` saves.
`Roll(state, trigger)` is pure in the state, on the `"event"` stream keyed by the day and the trigger: draw 0 against the tunes' `EventChances`, draw 1 a weighted pick among the trigger's events whose conditions hold, in the table's order, draw 2 the member among those who qualify. So no other system's draw moves, and the same seed and day pick the same event. `Fill` names the subjects in a text's `{crew}`, `{faction}`, `{rival}` and `{port}`. The fifteen events' text is the remake's own; every amount, weight and chance is provisional.

## src/Session/Career/MissionSpec.cs
A generated sortie as plain data, the one input the session builds a career sortie from: the
area's centre, the flight's start and heading, the wingman seats (up to three), every enemy
aircraft with its wave and value, every ground target as a prefab id on a ground point, the
objectives, and what releases the reserve wave (`ReserveTrigger`: a delay, the first target
destroyed, or half the first wave down on a base defence). Built by `MissionGenerator`. `Zeppelin` is the
gang's zeppelin at the mooring on a near sortie and on every base defence, set by `CareerDirector.Generate`
outside the opposition budget; null on a far one and on every duel. `Client` is a client defence's or an escort's hull at its record's position, also outside the budget; `ObjectiveKind.EscortHull` asks an escort's hull to stay flying for `CareerTunes.EscortSeconds`, or every raider down. `EnemyZeppelin` is a zeppelin assault's target or a cargo raid's transport at its record's position, its `CareerTunes.ZeppelinHullValue` in `Spent`; `ObjectiveKind.DestroyZeppelin` asks for its hull down or its capture, `DestroyCannons` for every broadside cannon and `CaptureCargo` for its boarding alone. `Ace` is a bounty's or a duel's `RolledAce`, a rival's roster ace (B12, its `Roster` id set) or one rolled from the seed, flown by the one `EnemyFlight` marked `Ace`, its `Value` in `Spent`; `RivalAce` is the roster ace leading the rival's team 3 flight, marked `Ace` in `ThirdParties`; `ObjectiveKind.DestroyAce` asks for it down. `WeatherMission` is the contract's rolled weather (`ContractModifiers.Weather`), the mission folder of the same world whose `weather.json` the sky flies, set by `CareerDirector.TryCreate`; null flies `IA1`'s. `Bonuses` are the contract's rolled bonus objectives, also set there, the first `RevealedBonuses` of them the ones the board revealed (the launch spec's `CareerSortieSpec.Shown`); they stay out of `Objectives`, since the ending waits for every objective. A contract's rolled ambush is an `EnemyWave.Ambush` wave `MissionGenerator.WithAmbush` appends there, in no objective; `AmbushRevealed` says the board showed it. `ThirdParties` holds B11's third-party flights (`EnemyWave.Third`, each `EnemyFlight` with its engine `Team`, its `Faction` and the second it joins, `Arrives`), kept out of `Enemies`, the budget and every objective. `Event` is the contract's event sortie (B16); an `EnemyFlight`'s `Rebel` indexes the gang seat it flies against the gang (`CareerSortieSpec.Rebels`), and `Camera` marks the studio's camera plane in `ThirdParties`.

## src/Session/Career/MissionGenerator.cs
A contract and a `SiteCatalogue` into a `MissionSpec`, every draw from the contract's seed. The threat rating is an opposition budget in hangar dollars; an enemy costs its airframe, middle engine and stock armour at the decoded prices times its skill factor. A third of the air budget is one reserve wave.
Every enemy of every wave but a rolled ace draws its airframe uniformly over `EnemyAirframes`: the contract's target faction's own (`Factions.AirframesOf`), else, for a map nation or no target, the airframes whose campaign unlock threshold (the decoded availability column) is no higher than `CareerTunes.UnlockedByThreat` at the contract's threat. It is one draw per enemy, so a target moves no other draw.
A patrol flies a fixed route; a strike places two to five targets and flak from a cluster of ground candidates. A base defence centres on the catalogue's `Mooring` and buys two raider waves, each at least one plane: the first abreast on the flight's side, the second from the far side once half the first is down, both primaries. A client defence buys the same raid (`Raid`) on the catalogue's `Client` at its record's position and sets `MissionSpec.Client`. An escort buys that raid on that hull too, its one objective `EscortHull` in place of the waves. A zeppelin assault centres on the catalogue's `Assault` at its record's position, takes `ZeppelinHullValue` off the budget for the hull and buys its escort from the rest, a ring at `DefenderRing` about the hull and the reserve from the far side; the hull down or captured is the primary and its cannons a secondary. A cargo raid is the same template (`Escorted`) on the catalogue's `Cargo`, its one objective `CaptureCargo`. A ground defence draws a strike's cluster (`Cluster`, the anchor and its nearest land candidates) inside `GroundDefenceRadius`, places the dumps and the flak a strike's budget share would buy (`Site`) at no cost to the raid, then buys `Raid` on the cluster's centre; its draws come after the site's, so a strike's are unchanged. Tunes are in `CareerTunes`. Null when the catalogue lacks the job's sites.
A bounty and a duel fly the roster ace `Generate` is handed (B12), else roll the contract's `RolledAce` (named from the `AceNames` passed in, `RolledAce.Unnamed` without) on its own stream, so neither moves a `"mission"` draw of another job. A bounty is patrol-shaped: the ace leads the first wave from the route's first point, its escort bought from the budget the ace leaves (possibly none), the ace's down the primary and the escort and reserve secondaries.
A duel draws a route's centre and a bearing and puts the captain and the ace `DuelDistance` apart across it, head-on at one altitude, with no wingman seat and the ace's down the only objective.
`Generate` never buys an ambush. `WithAmbush` appends one to a generated spec on the `"ambush"` stream (`AmbushStream`), so nothing else moves: `AmbushThreatShift` skulls of planes on top of the budget (`Budget` and `Spent` both grow), at least one, abreast at the flight's start and `AmbushHeight` above it.
`WithThirdParties` adds the third parties (B11, decision 6) on the `"third"` stream (`ThirdStream`), one key per `ThirdParty` so no party moves another or any contract draw. Bounty hunters fly on the enemy team from heat 50 (`HunterChanceAtLine`, certain at 100), following the flight in. Hunters after a pirate gang target fly on the gang's team once its fame reaches `PirateHunterFame` (`PirateHunterChance`), from the far side. A grudging rival of the moored region flies on team 3 (`ThirdTeam`, hostile to both sides) at its grudge over 100 from `RivalGrudgeLine`, across the line; it is never the target itself. The employer's support (`Contract.Support`) flies on the gang's team from behind the start. A hunter flies a security company's planes and livery, the others their own faction's (`EnemyAirframes`). Each party is bought from its `ThirdBudgetShares` of the threat budget, at least one plane, and joins at its `ThirdArrivalSeconds`. A rival's roster ace handed in (`rivalAce`) flies in its party's first plane's place, on the ace tier. A duel, a base defence and a mutiny take none; at heat 0, fame 0, neutral standing and no grudge nothing is drawn.
`WithDoubleCross` appends a crossed contract's employer flight (B13) to `ThirdParties` in `EnemyWave.DoubleCross`: the employer's planes (`EnemyAirframes`) on the enemy team, bought from `DoubleCrossBudgetShare` of the threat budget on the `"cross"` stream's key 1, at least one plane, across the centre from where a rival comes. B16: a pilot duel or mutiny (`Contract.Event`) is laid out as a duel (`Rebels`): one rebel flight and no wingman seat for the duel, `MutinyDeserters` abreast 200 m apart with the wingman seats for the mutiny, each with its `Rebel` index and no airframe or value of its own, their downs the one primary. `Generate` copies the contract's `Event` onto the spec. `WithCameraPlane` appends the studio's `CameraPlaneAirframe` to `ThirdParties` on the gang's team, 300 m behind the start and 200 m aside.

## src/Session/Career/GroundPlacer.cs
Stands a `MissionSpec`'s ground targets on the world, targets before flak. A spot must be land,
rise no more than the slope limit across the prefab's footprint, be clear of the original's nodes
and of targets already placed; a failing spot is searched outward in rings up to the maximum shift,
and a target with no spot is dropped. The height is the lowest ground sample, so no corner floats.
The world is read through `IGroundProbe`, whose engine adapter is `WorldGroundProbe`. Footprints and
limits are in `CareerTunes`.

## src/Session/Career/WorldGroundProbe.cs
`IGroundProbe` over a built world, every answer a ray straight down through `IWorldQuery`. A hit is
water by its collider's surface id, and ground when its mesh is in `SceneBuilder.ShadowlessMeshes`
(water sheets and ground tiles with no building wall). Anything else a ray meets on the footprint
is an original node, which occupies the spot. `ForScene` builds it over a session's scene.

## src/Session/Career/SortieResult.cs
What a flown sortie hands back to the career, plain data the session fills in: whether the
primary was met, how many secondaries, and per gang plane its flier's crew id, the armour lost per
zone, parts hit, a crash and whether its pilot bailed, whether it withdrew at the captain's down (`Withdrawn`), the injury rolled at its crash (`Injury`), kills, and rounds and rockets fired (a relaunched captain's second plane has its own); and the captain's cannon
rounds fired and hit, the debrief's Gun Hit Ratio. `EnemyDowns` holds an `EnemyDown` per enemy
down: its airframe, guns per slot as the hangar's `GunChoice` (`CalibreOf` reads the three gun
weapon tiers), engine, unfired rockets, `OverLand`, `Bailed` and `ByGang`, what salvage reads, and `Third` for a team 3 rival's plane (B11), which fame reads, and `Ace`, a roster ace's roster id (B12). `AcesAlive` names each roster ace that flew and was still up at the end, and `Turned` the crew id of a wingman who turned traitor, whose plane's report it names; the outcome's `TraitorOutcome` is that traitor's fate.
`Ferried`, the one field set at the sortie's end rather than when the result is fixed, says a near sortie ended off the hook. `Crates` (by `GoodsKind`, collected or aboard a prize) and `Prizes` (a `CapturedPrize` each: kind, world node, captives aboard) are the capture, which the session fills and an older sortie leaves empty. `GasbagsLost` counts a base defence's gang hull's gas bags down at the ending, and `HullLost` says the defended hull or site fell. `BonusesMet` names the bonus objectives met by kind and `WeatherFlown` says the sortie flew its contract's rolled weather. `SortieOutcome` is what `CareerState.CompleteSortie` did with it: fee (with the weather's share), bonus, every bonus objective as a `BonusOutcome` (met, revealed or hidden, paid at its rolled pay), stock drawn, planes
wrecked, a `CrewInjury` per crashed flier, one for a captain crashed twice (member, outcome, days out, skill lost), the ferry fee charged, the capture's `PrizeOutcome` and its `Captives` (held and released), a base defence's plunder and whether it wrecked the gas cells, for the debrief. `SalvageItem` is one item of the salvage pool by `SalvageKind` (a gun mount, an engine, one rocket id's stack, an airframe) with the wreck's airframe; `Count` and `UnitPrice` give its sale. `Rebels` (B16) reports each gang plane flown against the gang (`RebelReport`: crew id, plane, downed, bailed) and `CameraFilmed` the studio's camera plane still flying at a met primary; the outcome's `Deserters` and `StudioPay` are what the career made of them.

## src/Session/Career/SortieOrder.cs
What the career's flight check hands the launch, plain data: the contract and, per seat, the gang plane, a load per gun
group and pylon, and the flier as a `Spec.CareerPilotSpec` (crew id, four skills, trait bits; `PilotOf`, each skill `Articles.SkillPenalty` lower for a low-morale member), the captain on
seat 0. `Create` is the only way to build one and refuses a plane `Offered` refuses (the one test of which planes the
flight check offers), a repeated plane, more than four seats, no contract, a hurt captain, and a wingman seat without a distinct fit pilot
(decision 27). `DefaultPlanes` is the planes the flight check seats (`UI/Campaign/CareerSortiePages.cs`): the last sortie's, read off `CareerState.LastPairing` (the captain's plane on seat 0, the wingmen's in their seat order) while they can fly, then every other fit plane in gang order. `DefaultPilots` seats each wingman plane with its `LastPairing` pilot while fit, then the best remaining
by skill sum. A specialist round or rocket loads only as a full load (a gun's cluster size, halved on a single mount; a
pylon's rack) the hold still covers after the seats before it (decision 36). A rocket it cannot cover, or one on a pylon the plane lacks, leaves that pylon empty and refuses nothing, so a plane's kept choice flies empty until the hold refills it; slug is unlimited and never in the hold
(decision 42). The order draws nothing from the hold; `SeatOrder.Fit` reads a seat's loads as a launch seat's `LoadoutChoice`. `Spares` are the captain's relaunch planes (decision 15): every fit plane not seated, as a `SeatOrder` flown by the captain on slug and its kept `PlaneInstance.Rockets`, each rack claimed from what the seats left in the hold. A pilot duel's or mutiny's rebels (`CareerState.EventRebels`, B16) are never seated: `Create` refuses their planes and pilots ("flies against the gang"), and `DefaultPlanes`, `DefaultPilots` and `Spares` pass them over.

## src/Session/Career/CareerDirector.cs
The engine side of a career sortie, `GameSession`'s nullable director beside the Instant Action one. It resolves the launch's contract (`--career-seed=` or the menu's `CareerSortieSpec`) onto
its world's `IA1` (`HostMission`), harvests that world's `SiteCatalogue` and runs `Generate`, then builds the spec: the start, enemies through `FlightRoster.SpawnAi` with the reserve inert, and targets as world-model copies placed by `GroundPlacer`, their flak adopted and woken.
A sortie's world comes from one place, `ChapterOf(contract)`, the contract's `Chapter`: the menu launch passes it to `SessionSpec.FromCareer`, a seed launch's `ResolveSpec` reads it off the board's first offer, and everything after reads the spec's chapter. Each world copies its own model per prefab (`ModelFor`, a table the `career-worlds` suite checks: a damage pool and death sequence of its own, a gun's emplacement adopted). `CanFly` says which jobs a world can fly, which the port's board reads; `Generate` refuses what a world cannot place: with no target model it offers no ground site, so a strike is null (C1B, C1C, C2B), and with no gun model a strike buys no flak (C2, C5). A sortie whose centre, targets and first-wave starts all lie within `CareerTunes.MooringRadius` of the catalogue's `Mooring` on the ground plane (`NearMooring`) carries the mooring as `MissionSpec.Zeppelin`, raised to `MooringMinAltitude`; `TryCreate` then reads that record from its own mission folder as `GangHull`, which the session hands `OppositionStage.BuildZeppelins`. The hull is the world's own Pandora node, which every `IA1` builds switched off, so a far sortie shows none. Its broadside stays disengaged except on a base defence (`Defence`, `JobType.Defence`, which always carries the mooring and which `CanFly` keeps off every board). There `Begin` finds the session's `ZeppelinRuntime` by its node name above the hull and arms it from the launch's `CareerDefenceSpec` (`SortieOf(order, career)` fills it): the broadside engaged on every team hostile to its own (`BroadsideOnHostiles`), its scatter `BroadsideScatter` of the gunner's skill, its re-fire `BroadsideDelay` over the gun deck's factor, and the gas bags' hp times the gas cells' factor (`ScaleGasbags`), sealing at level 3 (`SealGasbags`). Each raider flies `DefenceRaiderOrdnance` on every pylon and ranks its own targets, since only a `DAMAGES_ZEPPELIN` round reaches a gas bag. Left to the ranking alone a raider dogfights the gang and never launches, so `Step` hands every raider of a base defence, a client defence and an escort `Flight/Ai/ZvzBotObjective.cs`'s pick over the defended hull (`StepRaiders`): a gang plane on its tail, a gas bag while a torpedo is ready (`GunnerAcquisition.GasbagOrdnanceReady`), else the hull's cannons, turrets and engines, ordered through `AiGunner.OrderTarget`. `Step` ends a defence lost when `ZeppelinRuntime.IsDead` says the hull fell (no way home), and every ending records `SortieResult.GasbagsLost`. A client defence (`ClientDefence`, `JobType.ClientDefence`) reads `MissionSpec.Client`'s record as `ClientHull`, lost at half its gas bags down whatever its record's threshold (`ClientRequired`), which the session hands `BuildZeppelins` beside any `GangHull`; the gang's hull, when near, stays index 0 and disengaged. `Begin` wakes the client's hull (C3's `cargozep1` record is `deactivated`) and engages its broadside on the raiders where its record has one (`multiplayer1zep`'s three a side; the cargo and ally hulls carry none); its raiders fly as a base defence's, and `Step` ends it lost when the client's hull falls. The gang's friendly-fire block covers the client's hull too. An escort (`Escort`, `JobType.Escort`) builds the client's hull with no seat in `Hulls`, so it flies its record's net on the player's team, and is armed, raided and lost as a client defence is; `EscortHull` is met at `CareerTunes.EscortSeconds` of the sortie's clock or once every raider, the second wave included, is down. A zeppelin assault (`Assault`, `JobType.ZeppelinAssault`) reads `MissionSpec.EnemyZeppelin`'s record as `EnemyHull`, re-aimed with `Targets = ["player"]` since `IA1`'s authors none; `Hulls` lists what the session builds, the gang's at its seat, a client's at its record and the target with no seat, so it flies its record's net on the enemy team. `Begin` wakes the target's guns; `Step` engages its broadside once a gang plane is within its `cannon_fire_range`, meets `DestroyCannons` when every cannon pool is destroyed, and ends the sortie at the primary, a standing cannon lost with it. The target is a prize (B13, `Boarding`, keyed on the hull): its engines dead or its whole escort down strike its colours (`ZeppelinRuntime.Surrender`, a HUD line), and a human flying level through the cone under it then boards it, which records a `CapturedPrize` (`PrizeZeppelinCaptives` prisoners) and `Boarding.ZeppelinCargo`'s crates on the `SortieResult`. `DestroyZeppelin` is met when the hull falls (a kill, no prize) or at the boarding; a prize struck but never boarded counts it met at the ending, paid as a kill with no prize. A cargo raid (`CargoRaid`, `JobType.CargoRaid`) builds its transport the same way as `EnemyHull`, and `Begin` wakes it (C3's `cargozep1` record is `deactivated`). A target from a mission other than `HostMission` is first posed by that mission's RESET_STATEs (`MissionAnim`, the session's `GameData.LoadMissionAnim`, through `AnimRuntime.ApplyResetsWithin`), so C2's `cargozep2` shows no burnt panel or broken crane; a raid also hides the hull's `brokenzep` cranes, C2/M05's story pods (provisional). A transport with a side crane is boarded under its `hookpoint` (`BoardingPoint`), which `Sites` marks as `BoardingSite` once it strikes and `StepPrize` selects for the captain. The boarding there plays C4/M03's docking (`DockingRun`): `cg_hookup_player`'s player script rides a carriage under the hook while `cg_hook_motion`'s two scripts swing `zcrane` and `zcrane_hook` (the crane rig is the same on every world), then `cg_unhook_player`'s script lets the plane go along its nose; `CaptureCargo` counts only once it lets go, and an ending during the film lets go and counts it. Without the film's archive the boarding takes no time. Its boarding meets `CaptureCargo` and records a `PrizeKind.Transport` prize (its crew as captives, no zeppelin kept, A4's fitted-plane roll) with `Boarding.RaidCargo`'s crates. The transport falling ends the raid with the primary unmet and nothing taken (decision 12), and one struck but never boarded leaves it unmet too. A bounty's or a duel's ace spawns from `MissionSpec.Ace`: its nine stats as `RosterSkills`, its name on the readout, `Ace`, an objective marker, its militia's pattern in its shipped colours (`MilitiaPaint`, `LiveryResolver.CatalogScheme`, which needs the build inputs' `Messages`) and its militia's accent. A duel (`Duel`) flies the ace on its stock guns with every pylon empty, empties the captain's racks before the loads are counted so the hold keeps the rockets, never moors and offers no relaunch. A ground defence (`GroundDefence`, `JobType.GroundDefence`) places its targets as a strike does but on the player's team (`PlaceCopy` takes the team: the dumps' pools and the flak's adopted guns), and `Begin` wraps the round pool's `WorldDamageGate` so the player's team's rounds damage no pool under a placed copy, decision 26 on the site. Its raiders fly their stock fit and rank their own targets with `AiGunner.StructuresWithAircraft` set and a `rating_biases` entry of `GroundDefenceSiteBias` on the targets' holders (`career_target_*`), so they go for the site while the gang is in reach. On a near sortie `Begin` first stows the hull (`AnimRuntime.ApplyAdmittedResetsWithin`: the RESET_STATE of each mooring-mission definition the program did not load, `AnimProgram.AdmittedResets`, less the broadside's deploys), so the burnt panels, still props and cargo crane `IA1` leaves shown are hidden. It then launches from the hull: each wingman drops out of its `cargobay` the generator's way (`Activate` with `EnemyGenerators.DropDirection` and the carrier drop, before the carried damage goes on), and `HangOnTrapeze` plays CM01's launch (`generic_intro`'s calls): it opens the launch doors, shows the hull's `interior` and hides `pzhookup_crane`, lights the hangar's four lamps (`pzep_interior_light`, which the hookup film plays with the interior it shows), carries the plane on the trapeze node driven by `gi_player1` and `gi_player2` (the Balmoral and the Warhawk only drop), then releases it level at its spawn speed towards the flight's start and closes the doors (every call restarts from the first pose, so the relaunch replays it at the first drop's speed; a world without the scripts hangs `TrapezeHangSeconds`). The launch is a film: `BeginLaunchFilm` opens the cutscene host's scripted episode (the captain out of flight, so no gun fires, and the skip armed), `camera1` flies `gi_cam3` and `gi_cam4b` under the hull, `letterbox` plays and `player_extend_hook` puts the hook out on the first step. The drop ends it (`EndLaunchFilm`) and retracts the hook; a skip drops the plane at once from the drop's last pose. The session admits `HookupAnims` into the program, compiled from the mooring's mission so the hookup film plays its camera and player scripts, and arms the landing trigger; `HookArmed` says its Pandora rows bound, and the way home's window stands still while the film plays (`FilmPlaying`). The gang's rounds never damage its hull (`ZeppelinRuntime.OwnTeamRefused`, decision 26). A win then flies home instead of out: MISSION COMPLETED fixes the result, `pzhomebase` opens the hull, `HookOpen` lets the trigger tick for `HomewardSeconds` with every control live (the auto-land key reaches `pz_auto_land`), `Sites` marks the manual cone's wide end (`DockSite`, `DockEntry`) and selects it for the captain, and the hookup film's code 13 (`HookUp`) hands the result on unferried, the frame held through the fade (`LeavingOnHook`). The window running out, a quit, a down, or any ending before the objectives hands it on `Ferried`.
Each `CareerSeatSpec` flies its gang plane: seat 0 the captain, the rest wingmen through `AiSpawn.Build`, in the build's paint or, for a seat whose `ShippedSkins` is set, under no scheme as a career enemy flies; a seed launch seats a fresh gang (`SeatFreshGang`, its default pilots), a menu launch the order's planes and fliers (`SortieOf(order, career)`). A seat's
`Pilot` is all flight knows of its flier; `BuildWingmen` reads it there, and each `PlaneReport` carries its id back. `SkillsOf` turns a pilot into the original's nine-stat `AiSkillVector` by decision 4's table (a Gunslinger's DeadEye and QuickDraw raised by its tunes), which `BuildWingmen` passes as the
spawn's `RosterSkills` so it outranks the airframe's stats and the flat rating, and whose Constitution sets the bail chance. Teamwork feeds no stat: it stays on each `GangPlane.Seat.Pilot`, and `BuildWingmen` hands it and the Hothead bit to `FlightOrders`. `Begin` puts the carried damage on, makes the
captain a scored shooter for the cannon counters, and hooks `FlightController.FlightOrdered` on the captain when a wingman flies: `Order` queues the order, which the captain's `Flight/Hud/OrderPad.cs` shows. `Step` applies each order come due (`Obey`: Attack my target orders the captain's target, a supply dump's site read as its damage pool, onto the gunner through `AiGunner.OrderTarget`, so no stale rank snapshot lets the hold re-rank it away) and every wingman's standing order (`Stand`: `AiEscort.FreeToEngage` and `LeashM`, Cover me's nearest attacker of the captain on the gunner, `AiRocketeer.RefireScale`). `Step` applies decision 14 and 43 (a breached zone damages its guns and silences their muzzles in it, a gun's rounds going to zero only once no muzzle fires; and its engine, through `FlightController.ThrustScale`), releases the reserve (`ReserveDue`: a timed one also with the first wave down, a defence's at half the first wave down) and, at half the first wave down on any job, the ambush `TryCreate` appended when the contract rolled one (`AmbushReleased`, "AMBUSH!" on the HUD; `Begin` posts "RADIO: AMBUSH EXPECTED" for a revealed one), and marks objectives. A released ambush holds the ending until it is down; it never counts toward the primary. `TryCreate` adds the third parties (`MissionGenerator.WithThirdParties`) from the launch spec's `Heat`, `Fame`, `Rival` and `Grudge` and the contract's `Support`, which `SortieOf` fills (the rival is the moored region's deepest grudge from `RivalGrudgeLine`; `ContractFor` carries the employer and support back). `SortieOf` also carries B12's roster aces, `Ace` for a bounty or duel against an active rival and `RivalAce` for the rival's flight; a `--career-seed=` launch hunts the ace `Rivals.Roll` of that seed names. An ace spawns with its name, airframe, livery and skills, the rival's with no objective marker; each `EnemyDown` carries its roster id, and the ending names each one still up and in play. Each spawns on its team in its faction's livery, inert until its `Arrives` ("BOUNTY HUNTERS INBOUND", "RIVAL GANG INBOUND, HOSTILE TO ALL", "FRIENDLY FLIGHT INBOUND"), and stays apart from the enemies (`ThirdParties`), so no objective, raider pick or surrender count reads one and the ending never waits for one. Hunters hold the captain as the enemy do, the rival ranks every hostile, and a flight on the gang's team escorts the captain free to engage, outside `FlightOrders`; the relaunch re-points them too. Every AI down counts by team (`DownsOf`). The spec's `Traitor` wingman, still flying at `TraitorWarnSeconds`, is named on the HUD ("RADIO: WINGMAN ON A PRIVATE CHANNEL", `Turncoat`); `TraitorTurnGapSeconds` later it leaves `FlightOrders` and the escort for the enemy team, its gunner ordered onto the captain. It is no enemy: its down meets no objective, is no `EnemyDown` and rolls no injury, it scores nothing, and the result names it `Turned`. A hostile third party's down is an `EnemyDown` (salvage), a team 3 one marked `Third` for `CareerTunes.FamePerThirdDown` and no grudge on the target. A crossed contract (B13) spawns its employer's flight (`MissionGenerator.WithDoubleCross`, carried as `CareerSortieSpec.DoubleCross`) in the employer's livery, hunting the captain and inert until every primary is met; then `Step` turns it ("DOUBLE-CROSS!", `DoubleCrossReleased`; `Begin` posts "RADIO: DOUBLE-CROSS EXPECTED" for a revealed one). A turned flight holds the ending until it is down, or the captain gets home: on a near sortie the hookup opens at the turn (`HookOpen`) and hooking up wins it with the flight still up, on a far one the captain still flying `DoubleCrossEscapeSeconds` after the turn wins it. Its downs are ordinary `EnemyDown`s, so they pay salvage. Every ending, a pause-menu `Quit`
included, pays the objectives met so far, the primary counted met only when every primary objective is, fills a `SortieResult` (zone pools, loads counted at `Begin`, crashes with `FlightController.BailedOut`, kills by shooter id, the bonus objectives met by `BonusObjective.Met`) and raises `Ended` for the Launcher (`Hand`; on the way home at its end). `Begin` posts each revealed bonus ("BONUS: ...") and a won ending each revealed one met ("BONUS COMPLETE: ..."); a captain's kill reaches the weapon-kill bonus through the enemy's `FlightController.KillingWeapon` (`CaptainKill`). Any ending but a quit then runs the fly-out, Instant Action's `WrapupHoldS` with its `ControlHold`, nothing in it reaching the result; `LeavingFade` feeds `UI/Screens/MissionEndFade.cs` and `FlownOut` tells the Launcher to leave. Each enemy's `Downed` records an `EnemyDown` from the loadout it carries at that moment; an enemy spawns with no build, so its engine is the stock id 1. Land or water is the `WorldGroundProbe` that `PlaceTargets` keeps, sampled under the down point; with no built world every down reads as not over land. Every gang plane's injury is rolled at its down (`CareerState.InjuryOf`, the contract's seed and the plane) onto its report. The relaunch (decision 15): `Spares` are the seats past the captain's and the wingmen's, which `SortieOf(order, career)` fills from `SortieOrder.Spares` with their fits; the session sets `SwapCaptain` (`GameSession.SwapCareerCaptain`, `FlightRoster.SwapPlayerAirframe` on the seat's build and fit). The captain's down asks `RelaunchRefusal` (a duel, no zeppelin or no `SwapCaptain`, the relaunch used, no spare, a badly hurt roll); otherwise it holds the seat whole, so its own respawn is refused, and a `RelaunchOffer` stands for `RelaunchWaitSeconds`, read off the seat by edges through `FlightController.HoldsThroughHold` (respawn opens, the pitch pair or the order arms move the pick, respawn or fire launches) and drawn by `Flight/Hud/RelaunchHud.cs`. A refused relaunch posts its reason (NO RELAUNCH: ..., none on a duel). A pick settles the wreck's report, rebuilds the captain on the spare through `SwapCaptain`, re-points the wingmen's escort and the gunners and hangs the plane through `HangOnTrapeze`, which first stops a stow still playing; its own `GangPlane` reports beside the first. Waiting it out, a second down or the objectives met meanwhile end the sortie as a down, and a captain's down marks every wingman still flying `PlaneReport.Withdrawn` (decision 21). B16: an event sortie carries `Contract.Event` as `CareerSortieSpec.Event` (`ContractFor` rebuilds it; a seed launch takes the spec's job with it), and `SortieOf(order, career)` fills `Rebels` from `CareerState.EventRebels`. A flight with a `Rebel` index spawns that gang seat (`SpawnRebel`) as a wingman spawns, but on the enemy team after the captain, guns only, on its pilot's skills; its down is no `EnemyDown`, so it leaves no salvage, and the result names it in `Rebels`. A mutiny's deserters still flying at `DeserterEscapeSeconds` get away ("THE DESERTERS GET AWAY"), losing the fight. A contract carrying the camera plane adds `WithCameraPlane` after the third parties: it escorts the captain never free to engage, `Begin` posts its bonus, its down posts on the HUD, and `CameraFilmed` says it flew to a met primary.

## src/Session/Career/FlightOrders.cs
The captain's orders to a sortie's AI wingmen, engine-free. Each wingman holds a standing targeting
order (Attack my target, Cover me or Engage at will) and a Use rockets flag beside it. `Give` queues
an order on every wingman for its Teamwork delay (`CareerTunes.OrderDelay`), a Hothead dropping
Cover me; `Due` hands back what came due, in the order given, already on the standing order; `Remove` takes a turned wingman out. A
wingman starts on Cover me, the decoded wingman's formation escort, and a Hothead on Engage at will.
`CareerDirector` applies the result to the aircraft.

## src/Session/Career/CareerBriefing.cs
A short campaign-style briefing from a `MissionSpec`: the job and threat, the area's distance and
compass bearing from the start, each wave's size and what releases the reserve, the targets and
their flak, and the objectives. A bounty and a duel name the ace, its airframe and its militia's
paint, and a duel says the ace waits ahead and the flight is guns only. A client defence names the client's hull and that losing it loses the fee; an assault names its target and that only torpedoes reach its gas bags; a cargo raid names its transport and that bringing it down loses the cargo; an escort names the client's hull on its route; a ground defence names the client's site with its flak and that losing more than half of it loses the fee. `Title` is a job's name as
a board heads it ("Base defence", "Client defence", "Zeppelin assault", "Cargo raid", "Escort", "Ground defence"), which the board's offer head upper-cases, and `Primary` the primary a job asks, which the
debrief names. Engine-free; the session logs it, and the career briefing page shows it. An event sortie (B16) adds a line after the first: the gang's quarrel, the deserters and their escape time, the camera plane's bonus or the hunters; a pilot duel names its opponent as the gang's own pilot.
