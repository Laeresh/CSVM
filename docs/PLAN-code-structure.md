# Code structure and allocations

**ACTIVE PLAN** (written 2026-12-27). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan holds the result of a code audit with three subjects: god classes, circular dependencies and
unnecessary memory allocations. It delivers the changes the audit recommends, and it is the record of
the audit's figures. The structure figures can be produced again with
[`analysis/code-structure/`](../analysis/code-structure/FINDINGS.md); the scripts behind the allocation
rates are not in the repo. The audit read commit `6beb7d2`; every path is relative to `CSVM/src/` and every line number
belongs to that commit unless an item says otherwise.

No item is drawn from a `backlog` issue. The audit covers production code: `Testing/` is left out of
every count and of the dependency graph. It had no original game data and no graphics card, so the
campaign, the zeppelins, the animations and the generated worlds were read, not run.

## Milestone goal

- An idle menu screen allocates little enough that the garbage collector does not pause it.
- The flight loop's measured allocations are gone where a small change removes them.
- The dependency order that holds between namespace families also holds inside them, and a test keeps
  it from getting worse.
- The largest classes have lost the parts that share no state with the rest, and the long build
  methods read as named steps.

**No item changes what the game does or draws.** Every item is a refactor or an allocation change, so a
moved golden, a changed pixel or a changed simulation value is a defect of the item.

## Decisions (2026-12-27, 2026-12-28)

The user asked that old decisions not weigh too heavily, or that they be put forward for confirmation
again. Rows 3 to 19 come from a question round over the open points, rows 20 and 21 from the one C24 asks for.
Nothing in this table is open.

| # | Question | Decision |
|---|---|---|
| 1 | Are the five prototype allocation changes taken over? | **Yes**, landed as A1 |
| 2 | Is a moving logbook composed anew every frame? | **No**, the standing board and the moving pictures are separated (A2) |
| 3 | Does `AnimRuntime` stay one facade, split only on the event-kind axis ([ADR 0001](adr/0001-dispatch-axis-families-for-animruntime.md))? | **The facade stays the only entry point, and its inside may also be cut along other lines**: conditions, vehicle parts, target resolution (C21, C22). [ADR 0002](adr/0002-types-of-their-own-inside-animruntime.md) supersedes 0001 |
| 4 | Does the order rule bind families only (`CSVM.Tests/FamilyOrderTests.cs`)? | **No.** It also binds the namespaces inside a family, with a list of exceptions that only shrinks (B13) |
| 5 | Does everything stay in one assembly? | **Yes, and the players' build leaves `Testing` out.** The Linux release, the one whose gate runs the suites, is exported twice from one commit: the export with tests runs all suites as today, and the players' export gets the payload and copy checks that exist and a start check (D32) |
| 6 | May `Tooling` read `Testing`? | **At its one documented place.** `ProbeRunner`'s call of the harness stays, and is compiled out of the players' build (D32) |
| 7 | Are the net messages listed by hand? | **Yes.** The cycle of 87 types it makes is harmless |
| 8 | How does the order test see a `const`? | **By a text scan of the source.** The same test rejects every upward `using static` (B12) |
| 9 | Must A3 to A6 first show that they pay? | **No, all four are built.** For A3 to A5 the user runs two prepared commands before and after the change, together with the item's gate, and the figures go into the commit message |
| 10 | When does a menu screen build its rows? | **Only in a frame that reads them**: one with a real input or a reported change (A6) |
| 11 | How far is `FlightController` thinned out? | **Presence only.** Weapon handling and damage get a fresh decision once C21 to C23 have landed (C24) |
| 12 | May a capped size grow? | **Only with a reason**: a `Size-Cap:` line in the commit message, as `Goldens:` does for a moved shot (C25) |
| 13 | How far does the list of exceptions shrink? | **To zero, in stages** that merge on their own (B14) |
| 14 | How is `Mech3` split? | **One part at a time**: the file readers with the rest of the animation, then painting; the generated world and the scene last (D31) |
| 15 | `SessionSpec` or `CareerTunes`? | **Both.** 13 readers take the parts of `SessionSpec` they read, and `CareerTunes` gets six nested groups (D33) |
| 16 | Which order holds inside the families? | The one under "The order inside the families", with `Flight.Weapons` below `Flight.Airframe` |
| 17 | How does the work reach main? | **Item by item**, starting with A1, A2 and this plan. The user runs the complete `RunTests.ps1` with the goldens on their machine before each merge |
| 18 | In which sequence? | **Guards first**, as under "Dependency and parallelism notes" |
| 19 | Is the structure analyser kept? | **Yes**, in `analysis/code-structure/`, and no gate runs it |
| 20 | Does the weapon handling leave `FlightController`? | **The firing part does**, with the firable guns, the aim slots, the first-shot log flags and the gun-loop flag. Selection, rearm and repair stay (C26) |
| 21 | Do damage and crash leave `FlightController`? | **Taking hits does**, with the canopy holes and the warning-shot count. `Crash` and `Destroy` stay, beside the lifecycle and the camera (C27) |

## ⚠ Read this before implementing anything

| # | The wrong claim | How it died |
|---|---|---|
| 1 | A green `FamilyOrderTests` means that no family reads upward | The test reads IL, where a `const` is already inlined, as its header says. Reading the source finds five upward reads (B11) |
| 2 | The five prototype changes also cure the collector's pauses on the career chart | The prototype lowered the chart from 27.0 to 16.2 MB/s and the pauses stayed between 5 and 10 ms/s. They come from composing the board every frame (A2) |
| 3 | A cache in `MapSheets` is safe for the pins' hit boxes | The unit suites run in parallel, and an unguarded dictionary there is a race. The cache is a `Lazy` in `CareerChartPage`, beside `Walks` |
| 4 | Allocations can be measured on the normal build | The Debug DLL is not optimised and allocates differently. Build with `--no-incremental -p:Optimize=true` first |
| 5 | `Testing` can simply leave the game's assembly | The release gate runs the engine suites inside the exported tarball (`sandbox/LinuxRelease.ps1:252`), so a build without them cannot pass it. Hence the two exports of D32 |
| 6 | Suites read a tunes file, so D33 has to keep its format | No tunes file exists. The values are initialisers in `CareerTunes`, and `CareerState` does not save them (`CareerState.cs:570`) |
| 7 | The order with the fewest upward references can become the rule as it is | It puts `Flight.Camera` below `Flight.Airframe` and `UI.Menu` above `UI.Hangar`, and the rules `FamilyOrderTests` holds demand the opposite of both. The order that respects them has 163 exceptions, not 156 |
| 8 | A headless run shows what an idle menu costs a player | Headless renders at 64x64 (`render=64x64` in the log). Every `BoardLine.Marquee` caption overflows its box at that size and scrolls, so its text is drawn each frame, and `DrawMarquee` makes finalisable objects. At 1280x720 none of the career chart's captions scrolls. Measure a menu in a window (Xvfb will do), and compare per frame |

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code** | A1, A2, A6, B11, B12 | Confirm the trace, then implement. |
| **Direction sound, magnitude a judgement call** | A3, A5, B13, B14, C21, C22, C23, C24, C25, C26, C27, D31, D32, D33 | The counts are measured. The size of the gain is not. |
| **Leads only** | A4 | The allocating calls are read out of the source and were not measured. |

## What the audit measured

### How it was measured

- **Structure.** A Roslyn program over the compiled project counted lines, methods, fields and
  cyclomatic complexity per type, and the type-to-type references with their source line. It reads
  source, so it sees a `const`. Cycles are strongly connected components of that graph.
- **Cohesion.** For each large class, methods were clustered by the fields they use, leaving out the
  few fields that nearly all methods touch. "Shared fields" are the cluster's fields that methods outside
  it also use.
- **The order inside the families.** All orders of a family's namespaces were counted, and among those that
  keep the rules `FamilyOrderTests` holds already, the one with the fewest upward references was taken.
- **Allocation rates.** Godot 4.7 headless through `RunProbe.ps1`, optimised build, `--perf` (its
  `[perf] gc` and `[perf] alloc` rows). Call sites come from `dotnet-trace collect --providers
  Microsoft-Windows-DotNETRuntime:0x80000000039:5`; .NET 10 reports samples as event 303, which
  TraceEvent does not name yet.
- **Scenarios.** Flight: `--synthetic-data --stage=empty --ai=probe_plane:n=12 --ai-attack --fire
  --seed=7 --perf --mute`. Menus: `--synthetic-data --menu=career:chart --perf --mute`, the same with
  `career:hangar`, and with a bare `--menu`.

### Allocation rates at commit `6beb7d2`

Headless, about 145 frames/s in the menus, windows of 10 s. The menu rows overstate what a player's
window costs (claim 5 above); they compare with each other, not with A2's figures from a window.

| Scenario | MB/s | Finalisable objects/s | GC pause, ms per second |
|---|---|---|---|
| Career chart, idle | 27.0 | 3,860 to 3,880 | 8.4 to 12 |
| Career hangar, idle | 19.6 to 20.2 | 6,960 to 13,890 | 7.2 to 19.2 |
| Main menu, idle | 0.79 | 0 | 0 |
| Flight, 12 AI aircraft | 0.63 to 1.37 | 0 | 0 |

With the five changes of A1 (a prototype of them): the chart 16.2 MB/s with pauses of 5.1 to 10.2 ms/s,
the flight 0.28 to 0.96 MB/s. Per simulation tick the human's aircraft went from 700 to 504 bytes and
the twelve AI aircraft from 4,396 to 2,440 bytes (medians).

### Where the career screens allocate (before A1 and A2)

| Site | Chart | Hangar |
|---|---|---|
| `MapSheets.PinBox` (every port against every other, the window looked up by LINQ) | 40.4% | |
| `OriginalLogbookScreen.BuildRows` | 5.8% | 8.9% |
| The page's own `BuildRows` (`CareerChartPage`, `CareerHangarSpread`) | 4.8% | 5.9% |
| `MapSheets.Compose` and `PortNames` | 8.0% | 9.0% |
| `ComposedBoardView.DrawMarquee` through `Font.GetOpentypeFeatures` and `Font.GetRids` (finalisable) | 1.5% | 5.9% |
| `PlaneInstance.Fixes` through `Workshop.WorkOrders` | | 6.4% |
| `Lines.Text` | 1.2% | 3.6% |
| `CareerLogbookChrome` tabs and plaques | 3.0% | 5.3% |
| `BoardPanel.InDrawOrder` (an iterator per panel, with an array of layers) | 3.0% | 4.2% |
| `CareerChartPage.TagAt` and `Skull` | 6.6% | |

The rows are built twice in a frame that also composes: once in `OriginalShell.ApplyFrame` and once in
`OriginalShell.Compose`. The main menu's 0.79 MB/s is almost only `OriginalShell.ScreenRows` and
`Button`, called from `ApplyFrame` every frame.

### Where the flight allocates (before A1)

| Site | Share | State |
|---|---|---|
| `Config.GetFloat`, which boxed the fallback on each read (`Utils/Config.cs:139`, `:294`), out of `FlightModel.Step` and `FlightController.BuildHudState` | 17 to 22% | A1 |
| `Loadout.FirableGuns` and the gauges' enumerators, out of `FlightHud.UpdateWeaponGauges` | 20 to 24% | A1 |
| `IntersectRay` results: `AircraftContactSweep` (`SweepProbes`, `CenterRayContact`), `FlightController.ProbeGroundBlow`, `ProjectilePool.SimStep` | 15 to 20% | stays, see A3 |
| HUD drawing: `HorizonGauge` (`DrawBall`, `DrawBankPointer`), `HeadingTape` (`DrawVignette`, `DrawMark`), `TargetHud` (`DrawArrow`, `EdgeLines`), `InstrumentInk.Outlined` | about 10% | A3, landed |
| `GroundShadowPass` (`NearestPlayerFactor`, the ground ray, a `StringName` per place) | about 6% | A1 and A3, landed; the ray stays |
| `Pads.Listed` through `Input.GetConnectedJoypads`, out of `StickPump` and `MenuSeatDevices.Sync` | 3.5 to 6% | A3, landed |
| `ProjectilePool.TracerFloor`, enumerating `IReadOnlyList<Camera3D>` | 4.4% | A3, landed |
| `GunGroup.MuzzleMidpoint`, enumerating `IReadOnlyList<Node3D>` | 3.5% | A3, landed |
| `AiRocketeer.Solve`, enumerating `IReadOnlyList<RocketPylonView>` | 1.5 to 2.2% | A3, landed |
| `TextureUpload.Replace` and `Park`, out of `GroundShadowSilhouette.Raster` | about 3% | A3, landed |

### Clusters that separate from their class

M is methods, F is fields, "shared" the fields among them that the rest of the class also uses.

| Class | Cluster | Lines | M | F | Shared |
|---|---|---|---|---|---|
| `ProjectilePool` | Blast damage: `ApplyDamage`, `ApplyDisabling`, `GatherWorldCandidates`, `GatherAircraftCandidates`, `BlastCoverBetween`, `NearestBlastPoint`, `BlastCentre` | 244 | 10 | 13 | **0** |
| `ProjectilePool` | Lights and muzzle flashes: `EmitLight`, `FlashMuzzleLight`, `AgeLights`, `CommitAircraftFlashes`, `QueuePointFlash`, `SubmitPointFlashes` | 234 | 16 | 9 | 2 |
| `ProjectilePool` | Tangler clouds and conflict tests: `StepTanglerClouds`, `SpawnTanglerCloud`, `ProximityFuseTriggered`, `RegisteredBodyOf` | 191 | 16 | 5 | 2 |
| `ProjectilePool` | Flyout animation: `StartFlyoutAnim`, `AdvanceFlyoutAnim`, `FlyoutDefFor`, `AcquireEmitter`, `RenderSprites` | 376 | 13 | 11 | 3 |
| `ProjectilePool` | Tracers: `RenderTracers`, `TracerSides`, `TracerFloor` | 112 | 4 | 6 | 3 |
| `AnimRuntime` | Conditions: `EvaluateCondition`, `UndercoverExclusion`, `NodeUndercover`, `CountCondition` | 129 | 10 | 6 | **0** |
| `AnimRuntime` | Vehicle parts: `VehiclePart`, `ShellOf`, `IndexSpawnedVehicle`, `PlacedRotationOf` | 75 | 6 | 3 | **0** |
| `AnimRuntime` | Mission triggers and hook seeds: `PlayCore`, `PlayMissionTrigger`, `ParkDockingHook`, `SeedFromExtend` | 221 | 15 | 8 | 2 |
| `AnimRuntime` | Effect copies and their lifetimes: `PlayEffectAt`, `SweepEffectTtls`, `ResetCheckedOutCopies`, `CopyRootOf` | 212 | 17 | 9 | 2 |
| `AnimRuntime` | Target resolution: `ResolveTargets`, `TargetsOf`, `IndexWorld`, `CallTargetNames`, `Bootstrap` | 510 | 41 | 12 | 3 |
| `AnimRuntime` | Range gates: `TickDeferredByRange`, `RunAmbientPasses`, `PlayerInRange`, `ClaimRangeStart` | 342 | 21 | 16 | 5 |
| `CampaignDirector` | Callback host: `LaunchHookCallback`, `BindCallbackHost`, `RemoveNamedWingman`, `FirstDormantOf` | 84 | 7 | 3 | **0** |
| `CampaignDirector` | Player lost: `WirePlayerDeath`, `OnPlayerDown`, `StepPlayerLost`, `DecideFieldLost` | 101 | 5 | 5 | 1 |
| `CampaignDirector` | Roster build: `BuildRoster`, `ActivateDormantRoster`, `PlaceSurface`, `PlaceOnPath`, `BindWingman` | 339 | 13 | 8 | 3 |
| `WeatherRig` | Cloud deck dimming: `CollectDeckTiles`, `SetDeckDimmed`, `SetDeckUndimmedMeshes` | 62 | 3 | 3 | **0** |
| `WeatherRig` | Lightning: `TickSkyLight`, `Lightning`, `Bolts`, `LoadWeather` | 160 | 6 | 8 | 2 |
| `WeatherRig` | Zone changes: `ApplyZone`, `ForceZone`, `ApplyZoneEdge`, `ZoneFog`, `TickDustLight` | 225 | 18 | 5 | 2 |
| `SceneBuilder` | Collision: `CollidersForMesh`, `AttachCollision`, `CountSidedness` | 97 | 3 | 5 | 1 |
| `SceneBuilder` | Replacement art: `MappedReplacement`, `Replacement`, `Imported`, `PackKey`, `SurfaceArrays` | 176 | 10 | 11 | 3 |
| `SceneBuilder` | Material caches: `BuildMaterial`, `GetCylindricalMaterial`, `GetGlowMaterial`, `GetBillboardShader` | 270 | 16 | 11 | 5 |
| `CareerDirector` | Relaunch and wire words: `TakeWord`, `CaptainDown`, `RelaunchOn`, `StepOffer`, `GrantRelaunch` | 242 | 15 | 10 | 2 |
| `CareerDirector` | Guests' start: `JoinGuests`, `HoldGuests`, `SeatStarts`, `PlaceOffDrop` | 82 | 8 | 3 | 1 |
| `GameSession` | Airframe swaps: `SwapPlayerAirframe`, `SwapCareerCaptain`, `SwapTunedAirframe`, `ReseatCockpitPass` | 118 | 8 | 2 | 1 |
| `GameSession` | Courses: `ResolveCourse`, `LoadStuntRun`, `Courses` | 114 | 6 | 6 | 5 |
| `Launcher` | XR start and options: `Relaunch`, `ApplyOptions`, `StartXrMode`, `SweepXrShaderCache` | 94 | 6 | 3 | 2 |
| `Launcher` | Game-file screen: `ShowSourceScreen`, `LeaveSourceScreen`, `BindGameData`, `ShowTexturePrepare` | 180 | 7 | 3 | 2 |
| `OriginalShell` | Credits and dialogs: `ActivateCredits`, `RaiseDialog`, `ShowNotice`, `AboutMessage` | 73 | 13 | 4 | 2 |
| `OriginalShell` | Net info and seat panels: `AskNetInfo`, `RememberNetInfo`, `CampaignSeatPanel` | 137 | 9 | 4 | 3 |
| `FlightController` | Presence: `Inert`, `ApplyPresence`, `Parked`, `Rule`, `StopPositionalLoops` | 62 | 12 | 3 | 1 |
| `FlightController` | Weapon handling: `ApplyFireOutcome`, `AssistedGunDirection`, `GunReachesTarget`, `Rearm`, `LeadPointFor` | 246 | 14 | 17 | 9 |
| `FlightController` | Damage and crash: `TakeProjectileHit`, `Crash`, `Destroy`, `PerformContact`, `TryChokeEngine` | 543 | 29 | 25 | 13 |

`GameSession` and `Launcher` have no large cluster with few shared fields. Their size comes from build
sequences, so C23 applies to them and C21 does not.

The five clusters that share no field are types of their own (C21), so `analyse.py clusters` no longer prints them.
`CampaignDirector` still shows one without a shared field, 68 lines round the host's warp picks and `Removed`. It is no
cluster of its own: the nested `World`, which the count takes as another type, reads the same members.

### The order inside the families

The families keep the ranks they have in `FamilyOrderTests`. Inside a family, lowest first:

| Family | Order | Exceptions |
|---|---|---|
| `Mech3` | `Files` < `Paint` < `Mech3` < `Vegetation` < `City` < `Generated` < `Scene` < `Anim` | 0 |
| `Flight` | `Weapons` < `Modes` < `Airframe` < `Camera` < `Audio` < `Ai` < `Hud` < `Rigs` < `Hangar` | 0 |
| `Session` | `Objectives` < `Roster` < `World` < `Campaign` < `InstantAction` < `Career` | 0 |
| `UI` | `Menu` < `Hangar` < `Campaign` < `Paint` < `Screens` < `Menu.Original` < `Overlays` < `Labs`; `UI.Boards` is a family of its own | 0 |

`Flight.Airframe` below `Flight.Weapons` would cost 135 exceptions in `Flight`. `UI.Menu` stands below
`UI.Hangar` because `FamilyOrderTests` lets `UI.Hangar` read `UI.Menu`; the reverse cost the same 15 at `aedb2ad`.

At `aedb2ad`, 168 of 9,138 references between namespaces pointed upward in the source: 163 inside a family, and
the five constants of B11, which crossed between families. B13's test counted 165, because it also sees a type
that the code uses without its name: `PlaneStats` in `TargetPool` and `RayReport` in `TurretController`. B14 took
all of them away, and the table above counts what is left. The pairs of each stage are in the commits of B14.

### Cycles between types

At `aedb2ad` there were 46 cycles. The eight largest had 125, 90, 87, 45, 42, 39, 16 and 13 types; without the
168 references above they have 115, 87, 60, 45, 39, 16, 13 and 10. B11 has since split the 90 into 65 and 10,
and B14's second stage took the 65 to 60, without `CampaignDirector`, `CampaignRosterPlan`, `ObjectiveSites`,
`NetWorldLink` and `CutsceneController`. Its third stage split the 125 into 73 (the generated world), 33 (the
painting), 10 (`AnimRuntime` and its modules) and 2. Its fourth stage split the 42 of `Flight` into 31, which
`FlightController` holds, and 9 inside `Flight.Weapons`. The fifth took the 31 to 27, without
`AircraftPresentation`, `FlightControllerBuild`, `AiEngineAudio` and `AiWeaponAudio`. C26 and C27 cut
`FlightController` into more types and brought it to 30, and the sixth stage ended it: 7 types round `AiPilot` are what
is left. What the largest ones hung on at `aedb2ad`:

| Types | Where | Verdict | The types most referenced inside it |
|---|---|---|---|
| 125 | `Mech3` | matters | `GameZ` 32, `SceneBuilder` 29, `GeneratedWorld` 29, `BiomeProfile` 24, `AnimRuntime` 19, `GeneratedLines` 17, `TextureArchive` 15. Without `AnimRuntime` it falls to 72 and 33 |
| 90 | career and `Spec` | matters | `SessionSpec` 18, `Factions` 17, `MissionGenerator` 17, `CareerSorties` 14, `CareerState` 14, `Scenario` 13. Without `SessionSpec` it is 77 |
| 87 | `Net` messages | harmless | the registration of the messages makes it; without `NetMessage` it is 21 |
| 45 | `UI.Menu.Original` | matters | `OriginalLogbookScreen` 26, `CareerLogbookChrome` 24, `CareerLogbookPage` 12, `OriginalShell` 12. Without `OriginalLogbookScreen` it is 24 |
| 42 | `Flight` | matters | `FlightController` 25, `ProjectilePool` 16, `AiPilot` 11, `TurretController` 9, `TargetPool` 8. Without `FlightController` it is 16, without `ProjectilePool` 39 |
| 39 | settings in `Utils` | harmless | `WordSetting` 33 |
| 16 | `UI.Paint` | small | `PaintTool` 11, `PaintPlaneView` 9 |
| 13 | `UI.Campaign` | small | `CampaignFlow` 12, `CampaignPage` 10 |

Members of the cycles of five types and more:

- **125**: AirframeLivery, AnimDefs, AnimProgram, AnimRuntime, BiomeProfile, BodyTwins, CanopyClumps,
  CanopyMask, CityDressing, CityGround, CityHighway, CityModels, CityTraffic, CloudPuffs, ClumpTile,
  ClutterActivation, ClutterBuilder, ClutterCull, ClutterInstances, CoastProfile, CockpitInstruments,
  CockpitPlate, CockpitTransplant, ConflictRank, CoverPick, DestructibleDamage, DestructibleRegistry,
  EmitterDirector, FaceTree, ForestCover, FromToMotion, GameZ, GeneratedCamps, GeneratedCoalTowns,
  GeneratedCrossings, GeneratedDescents, GeneratedEffects, GeneratedFarms, GeneratedFences, GeneratedForest,
  GeneratedLines, GeneratedMap, GeneratedModels, GeneratedRail, GeneratedRoads, GeneratedSettlements,
  GeneratedStage, GeneratedStones, GeneratedTownRoads, GeneratedTrack, GeneratedTrees, GeneratedTrestles,
  GeneratedWater, GeneratedWorld, GroundCover, GunsightReticle, HangarFootprints, HdArt, MapEdgeExtender,
  MarkerRig, MissionCutscenes, MissionSetup, ModAirframes, ModTint, ModeShader, MotionRuntime, MotionSet,
  OpacityFade, OpacityWriter, PaintBitmap, PaintClip, PaintCoat, PaintDocument, PaintFace, PaintJob,
  PaintJobFile, PaintJobPlane, PaintJobSkins, PaintJobs, PaintModel, PaintModelSkin, PaintParts,
  PaintPicture, PaintPlacing, PaintProjection, PaintScheme, PaintSheet, PaintSkinSize, PaintedPlane,
  ParallelRidges, PatternLibrary, PlaneBuilder, PlanePainter, PlaneRigPatch, PlaneSurfaces, PoseChannel,
  RaceGhost, RailRoute, ReceivedPaint, RockFace, SavedGrid, SceneBuilder, ScriptPlayback, SeamTiles,
  ShaderTwins, SoundChannel, StereoFacing, SubtreeBounds, SurfaceCopies, SurfacePaint, TakenGround,
  TextureArchive, TextureCycler, TextureImage, TexturePack, TextureSet, TextureZbd, TileSolver,
  VegetationEntry, VegetationGround, VegetationModels, VegetationScatter, VegetationVariation, WorldBuilder,
  WorldCollision
- **90**: AircraftSpec, BotSeats, Broker, BrokerLot, CampaignDirector, CampaignRosterPlan, CareerBriefing,
  CareerCoop, CareerDirector, CareerEvents, CareerLandSites, CareerSorties, CareerState, CargoHull,
  ClearGround, ContractBoard, ContractModifiers, CoopDoorText, CrateHook, CutsceneController, Deal,
  DealReport, DogfightBots, DogfightLobby, Factions, FlakBattery, GameData, GangFlight, GeneratedSites,
  GroundPlacer, Hands, Heat, HostReach, HostSpec, HumanFieldPlanes, InstantActionDirector, InternetDoor,
  Jobs, KeelClearance, LabSpec, Legends, LiveryResolver, LoadedScenario, LookSpec, Market, MatchSpec,
  MissionGenerator, MissionSpec, ModdingFolder, ModeSpec, Mooring, NetIdentity, NetPlayFeature,
  NetPlayerInfo, NetWorldLink, Notoriety, ObjectiveSites, Opposition, Pickup, PlacementResult,
  PlacementSpec, PortShelf, PortState, ProbeSpec, Relaunch, Rivals, RolledAce, SalvageItem, Scenario,
  ScenarioLibrary, ScenarioMission, ScenarioRead, SearchRequest, SessionSpec, ShipNames, Site,
  SiteCatalogue, SortieOrder, Spoils, Standing, SupplyDump, Traffic, Train, UniqueContracts, UsedOffer,
  Voyage, Workshop, WorldGroundProbe, WorldSpec, Zeppelin
- **87**: AiFireMessage, AiHitMessage, AiSpawnMessage, AiStateMessage, AircraftStateMessage,
  BuildVersionMessage, ClockPingMessage, CoopCareerMessage, CoopFilmMessage, CoopFit, CoopFlowMessage,
  CoopHangarMessage, CoopPersistMessage, CoopPickMessage, CoopSeatFitMessage, CoopWingmanMessage,
  CutsceneSkipMessage, DamageMessage, DamagePools, DeathMessage, DeathNoticeMessage, DestructibleHitMessage,
  DirectorTransitionMessage, DogfightOptionsMessage, DogfightRosterMessage, FireMessage, FireTarget,
  FlagRequestMessage, FlagTableMessage, FlightChatMessage, HandshakeMessage, HitMessage,
  JoinPasswordMessage, LobbyChatMessage, LobbyCourseMessage, LobbyPlaneRulesMessage, LobbyTeamActionMessage,
  LobbyTeamsMessage, MatchStateMessage, ModSetMessage, NetBuildVersion, NetChannels, NetClockPing,
  NetDecalInbox, NetInstruments, NetLobby, NetMessage, NetMessageReader, NetMessageWriter, NetPaintShare,
  NetPlaneBuild, NetPlaneRules, NetSeat, NetSeatEntry, NetSeats, NetSession, NetTeamBook,
  OrdnanceFireMessage, PaintAskMessage, PaintHash, PaintOfferMessage, PaintPartMessage, PaintWantedMessage,
  PlaneBuildMessage, PlaneDecalMessage, PlanePaintMessage, PositionalStartMessage, RaceCallMessage,
  RaceRunMessage, RaceStandingMessage, RaceStateMessage, RaceTouchMessage, RoundDownMessage,
  RoundHitMessage, RoundName, ScoreMessage, SeatRosterMessage, SeatedBot, SessionAdvertMessage,
  SessionClosedMessage, SpawnAtMessage, SpawnMessage, SpawnRequestMessage, StartGateMessage,
  SurfaceVehicleStateMessage, WorldEventMessage, ZeppelinStateMessage
- **45**: CareerActionPage, CareerAircraftSpread, CareerBridgePage, CareerChartPage,
  CareerClipboard<TSheet>, CareerContractsPage, CareerContractsSpread, CareerCoopPage, CareerCrewPage,
  CareerCrewSpread, CareerDecalGrid, CareerGuestPage, CareerHangarPage, CareerHangarSpread,
  CareerLedgerSpread, CareerLogbookChrome, CareerLogbookPage, CareerMarketSpread, CareerPortContent,
  CareerPortPage, CareerPoseAid, CareerRefitBlueprint, CareerRefitPage, CareerRosterPage, CareerRosterShelf,
  CareerSortieBriefing, CareerSortieDebrief, CareerSortieFlightCheck, CareerSortieHost, CareerSortiePage,
  CareerStandingSpread, CareerTimelineSpread, CareerZeppelinSpread, MapSheets, OriginalCampaignScreen,
  OriginalCheats, OriginalConnectionScreen, OriginalHangarScreen, OriginalInstantActionScreen,
  OriginalLobbyScreen, OriginalLocalLobby, OriginalLogbookScreen, OriginalNetInfoBox, OriginalShell,
  OriginalTeamBox
- **42**: AcquiringShooter, AiEngineAudio, AiEscort, AiGunner, AiModeMachine, AiPilot, AiRocketeer,
  AiWeaponAudio, AiWeaponsDrive, AircraftBody, AircraftContactSweep, AircraftHit, AircraftPresentation,
  AircraftWeapons, Ballistics, EscortLeader, FirstPersonDressing, FlightController, FlightControllerBuild,
  FlightHud, GunnerAcquisition, HudLayoutEditor, HudMessages, ISurfaceVehicles, KeyboardInputSource,
  ManeuverExecutor, MovingHull, PilotInputSource, ProjectilePool, PursuitQuarry, PylonOrdnance,
  SeatControls, SeatTargeting, SeatWiring, SmokeScreens, SurfaceGunner, SurfaceVehicle, TargetHud,
  TargetPool, TargetSelection, TargetingFrame, TurretController
- **39**: AntiAliasingSetting, AudioMix, BracketScaleSetting, CloudGlowSetting, CloudShadowSetting,
  CrosshairPickSetting, FlagMarksSetting, GlobalIlluminationSetting, GroundCoverSetting,
  HeadTrackingSetting, HorizonGaugeSetting, HudLayoutSetting, HudModeSetting, InstrumentsSetting,
  OptionsDef, OptionsStore, OthersDecalsSetting, PostProcessingSetting, ReduceFlashingSetting,
  RenderScaleSetting, ShadowDistanceSetting, ShadowQualitySetting, SoundModeSetting, SpeedWispsSetting,
  SpyglassScaleSetting, SubtitlesSetting, SunShadow, TextureCompressionSetting, VegetationModelsSetting,
  VegetationQualitySetting, ViewDistance, ViewportQuality, VolumetricCloudsSetting, VrRenderScaleSetting,
  VrVignetteSetting, WaterQualitySetting, WordSetting, WordSettings, WordValues
- **16**: PaintBrushTool, PaintDetailTool, PaintFillTool, PaintHand, PaintItemHand, PaintOutsideHand,
  PaintPartTool, PaintPickTool, PaintPlaneHand, PaintPlaneView, PaintPolygonTool, PaintSelection,
  PaintShapeTool, PaintTool, PaintToolBar, PaintWorkbench
- **13**: CampaignAmmoSource, CampaignBriefingPage, CampaignCabinPage, CampaignFlightCheckPage,
  CampaignFlow, CampaignMementoPage, CampaignPage, CampaignPlaceholderPage, CampaignPlaneSelectionPage,
  CampaignPreviousMissionsPage, CampaignRosterPage, CampaignScrapbookPage, CampaignScrapbookZoomPage
- **8**: CabinReturn, CoopGuestReturn, DebriefReturn, FreeFlightReturn, InstantActionReturn,
  LocalDogfightReturn, MenuReturnDestination, TopLevelReturn
- **7**: CustomPlaneBuild, CustomPlaneDef, HangarBill, HangarEconomy, ModPlane, ModPlanes, PlaneEngines
- **6**: CompassTape, GaugeCluster, HeadingTape, HorizonGauge, HudLayoutPlacement, ThrottlePlate
- **5**: CampaignProfileDef, CampaignProgression, MissionAttempt, MissionResult, MissionRun
- **5**: BoardMenuHost, BoardMenuView, ResultsBoard, ShotViewer, StuntShotStrip

### Types over 1,000 lines

70 types. Fan-out is the number of project types the type uses, fan-in the number that use it. The most
changed since October: `GameSession` 39 commits, `CareerDirector` 31, `Launcher` 31, `GeneratedWorld` 30,
`FlightController` 29, `Site` 29, `GeneratedModels` 27, `AiFlightAssembler` 26, `WeatherRig` 25,
`ZeppelinRuntime` 24, `HumanFlightAdapter` 24.

`FlightController` is the critical one: it uses 175 types and 87 use it. `OriginalShell`'s constructor
takes 22 parameters, `TurretController`'s 15.

| Type | Lines | Methods | Fields | Fan-out / fan-in | Longest method, lines |
|---|---|---|---|---|---|
| `Mech3.Generated.GeneratedWorld` | 5567 | 85 | 0 | 47 / 51 | BuildChunk 477 |
| `Mech3.Anim.AnimRuntime` | 5039 | 209 | 138 | 48 / 77 | Dispatch 423 |
| `Flight.Weapons.ProjectilePool` | 4651 | 168 | 104 | 78 / 48 | SimStep 174 |
| `Launch.GameSession` | 4286 | 90 | 107 | 297 / 5 | BuildFlightRigs 770 |
| `Flight.Airframe.FlightController` | 4265 | 154 | 146 | 175 / 87 | SimStep 383 |
| `Mech3.Scene.SceneBuilder` | 3779 | 105 | 91 | 34 / 91 | BiasShaderCode 470 |
| `Tooling.Probes` | 3062 | 48 | 0 | 47 / 2 | FlightEnvelope 312 |
| `UI.Menu.Original.OriginalShell` | 3002 | 116 | 57 | 129 / 14 | ApplyFrame 234 |
| `Launch.Launcher` | 2844 | 72 | 55 | 247 / 0 | _Ready 787 |
| `Mech3.Scene.ClutterBuilder` | 2774 | 61 | 49 | 40 / 18 | Build 173 |
| `UI.Menu.Original.OriginalLobbyScreen` | 2755 | 113 | 33 | 91 / 4 | Activate 243 |
| `UI.Menu.Original.OriginalHangarScreen` | 2650 | 98 | 21 | 61 / 5 | ComposeOpenList 117 |
| `Session.Campaign.CampaignDirector` | 2550 | 59 | 53 | 92 / 15 | BuildRoster 154 |
| `Session.World.WeatherRig` | 2514 | 94 | 60 | 45 / 11 | Tick 172 |
| `UI.Menu.Original.OriginalPresentation` | 2172 | 37 | 38 | 138 / 3 | Activate 456 |
| `Mech3.Generated.GeneratedRail` | 2119 | 68 | 13 | 8 / 15 | Plan 228 |
| `Session.World.ZeppelinRuntime` | 2115 | 92 | 23 | 43 / 23 | StepBroadside 96 |
| `Session.World.VolumetricClouds` | 2011 | 43 | 33 | 21 / 6 | MarchCode 561 |
| `UI.Menu.Original.ScenarioEditorScreen` | 1979 | 93 | 39 | 66 / 1 | BuildOrders 157 |
| `Session.Career.CareerDirector` | 1943 | 59 | 49 | 103 / 12 | Step 267 |
| `UI.Menu.Original.OriginalLogbookScreen` | 1919 | 65 | 25 | 134 / 28 | Pose 323 |
| `UI.Menu.Original.OriginalInstantActionScreen` | 1899 | 86 | 22 | 59 / 2 | ActivateInstantAction 139 |
| `Mech3.Generated.GeneratedModels` | 1886 | 62 | 14 | 20 / 22 | Step 92 |
| `Session.Career.CareerStore` | 1865 | 46 | 1 | 89 / 3 | Serialize 385 |
| `UI.Menu.Original.OriginalCampaignScreen` | 1825 | 74 | 21 | 69 / 5 | Activate 72 |
| `UI.Menu.DogfightLobby` | 1753 | 111 | 32 | 51 / 15 | SendToGuests 61 |
| `Tooling.SyntheticZrdr` | 1739 | 24 | 0 | 4 / 1 | Vehicle 646 |
| `Session.Career.CareerTunes` | 1681 | 17 | 436 | 15 / 78 | For 41 |
| `Mech3.Generated.BiomeProfile` | 1663 | 21 | 45 | 5 / 57 | Parse 89 |
| `UI.Menu.NetPlayFeature` | 1596 | 59 | 40 | 60 / 20 | StepDoor 145 |
| `Session.World.CutsceneController` | 1576 | 52 | 60 | 21 / 9 | Host 87 |
| `Session.Career.Site` | 1527 | 42 | 39 | 89 / 7 | Start 115 |
| `UI.Menu.CampaignFeature` | 1526 | 70 | 40 | 47 / 13 | ContinuePlayer 49 |
| `UI.Boards.ComposedBoardView` | 1516 | 57 | 27 | 33 / 8 | DrawText 74 |
| `Mech3.Paint.PaintDocument` | 1503 | 51 | 14 | 20 / 16 | Settle 79 |
| `UI.Labs.NodeLab` | 1498 | 52 | 32 | 14 / 1 | BuildUi 95 |
| `UI.Labs.MeshLab` | 1492 | 52 | 54 | 6 / 1 | BuildUi 92 |
| `Mech3.Generated.GeneratedLines` | 1484 | 70 | 16 | 6 / 23 | PlanRiver 99 |
| `Session.Career.MissionGenerator` | 1472 | 52 | 0 | 50 / 19 | WithSites 80 |
| `Launch.SessionNet` | 1437 | 51 | 50 | 89 / 5 | WireCombat 77 |
| `Mech3.Scene.WorldBuilder` | 1421 | 56 | 16 | 16 / 18 | Build 74 |
| `Mech3.Generated.GeneratedForest` | 1393 | 41 | 40 | 16 / 4 | BuildSurface 141 |
| `UI.Menu.HangarFeature` | 1365 | 84 | 28 | 31 / 11 | DeleteSaved 49 |
| `Mech3.Scene.MapEdgeExtender` | 1342 | 50 | 39 | 20 / 7 | AddCellClutter 102 |
| `Effects.OceanMaskRaster` | 1269 | 40 | 0 | 1 / 5 | SpraySites 111 |
| `Effects.OceanShader` | 1226 | 23 | 0 | 7 / 3 | ShaderCode 548 |
| `Extraction.MenuLayoutDecoder` | 1198 | 28 | 0 | 16 / 2 | Decode 159 |
| `Session.World.VersusDirector` | 1181 | 44 | 25 | 63 / 5 | Wire 65 |
| `UI.Labs.WeaponLab` | 1174 | 39 | 54 | 19 / 1 | BuildUi 144 |
| `Flight.Hud.TargetHud` | 1174 | 51 | 30 | 34 / 11 | WorldMarks 71 |
| `Flight.Hud.GaugeCluster` | 1156 | 44 | 43 | 13 / 8 | _Draw 85 |
| `Mech3.City.CityDressing` | 1152 | 29 | 12 | 12 / 4 | Slots 129 |
| `Mech3.Files.TextureArchive` | 1149 | 50 | 25 | 15 / 61 | Build 90 |
| `Flight.Hud.FlightHud` | 1147 | 49 | 42 | 53 / 16 | Draw 51 |
| `Flight.Weapons.TurretController` | 1126 | 42 | 48 | 30 / 23 | SimStep 113 |
| `Session.World.WorldSession` | 1108 | 11 | 19 | 69 / 3 | Build 489 |
| `Net.NetLobby` | 1103 | 40 | 57 | 45 / 9 | Keep 240 |
| `Session.Objectives.ObjectiveGraph` | 1097 | 52 | 19 | 17 / 11 | ApplyTransition 60 |
| `Effects.Puffer` | 1087 | 41 | 40 | 18 / 13 | Advance 146 |
| `Flight.Camera.CameraController` | 1085 | 52 | 44 | 21 / 12 | Chase 50 |
| `Mech3.Generated.GeneratedFarms` | 1074 | 33 | 0 | 13 / 11 | LayBlock 212 |
| `UI.Menu.Original.OriginalGameOptionsPage` | 1073 | 36 | 9 | 48 / 4 | CSVM.UI.Menu.Original.IOriginalOptionsPage.Activate 57 |
| `Mech3.Generated.ForestCover` | 1060 | 59 | 24 | 13 / 6 | Clear 125 |
| `Mech3.Anim.NameResolver<TNode>` | 1056 | 39 | 32 | 2 / 2 | DropNodes 66 |
| `UI.Menu.Original.CareerRefitPage` | 1034 | 51 | 14 | 55 / 2 | BuildRows 89 |
| `Session.Roster.HumanFlightAdapter` | 1018 | 19 | 16 | 114 / 2 | Assemble 495 |
| `Session.Career.Opposition` | 1010 | 44 | 24 | 82 / 4 | SpawnEnemy 143 |
| `Flight.Modes.StuntMission` | 1009 | 32 | 32 | 28 / 29 | FitLine 114 |
| `Flight.Ai.AiModeMachine` | 1009 | 33 | 49 | 7 / 16 | Update 103 |
| `Flight.Airframe.PlaneStats` | 1008 | 11 | 101 | 10 / 38 | LoadCore 520 |

### Methods of 150 lines and more

146 methods have 100 lines or more. Complexity is cyclomatic. The shader sources and the synthetic data
tables in the list are text and need no split.

| Method | Lines | Complexity | At |
|---|---|---|---|
| `Launch.Launcher._Ready` | 787 | 155 | `Launch/Launcher.cs:263` |
| `Launch.GameSession.BuildFlightRigs` | 770 | 127 | `Launch/GameSession.cs:2317` |
| `Tooling.SyntheticZrdr.Vehicle` | 646 | 1 | `Tooling/SyntheticZrdr.cs:75` |
| `Session.World.VolumetricClouds.MarchCode` | 561 | 1 | `Session/World/VolumetricClouds.cs:921` |
| `Effects.OceanShader.ShaderCode` | 548 | 8 | `Effects/OceanShader.cs:686` |
| `Flight.Airframe.PlaneStats.LoadCore` | 520 | 122 | `Flight/Airframe/PlaneStats.cs:549` |
| `Session.Roster.HumanFlightAdapter.Assemble` | 494 | 139 | `Session/Roster/HumanFlightAdapter.cs:168` |
| `Session.World.WorldSession.Build` | 489 | 116 | `Session/World/WorldSession.cs:117` |
| `Mech3.Generated.GeneratedWorld.BuildChunk` | 477 | 193 | `Mech3/Generated/GeneratedWorld.cs:1190` |
| `Mech3.Scene.SceneBuilder.BiasShaderCode` | 470 | 196 | `Mech3/Scene/SceneBuilder.cs:3053` |
| `UI.Menu.Original.OriginalPresentation.Activate` | 456 | 129 | `UI/Menu/Original/OriginalPresentation.cs:540` |
| `Launch.GameSession.StartSession` | 448 | 90 | `Launch/GameSession.cs:592` |
| `Mech3.Anim.AnimRuntime.Dispatch` | 423 | 128 | `Mech3/Anim/AnimRuntime.cs:3319` |
| `Tooling.SyntheticZrdr.Weapons` | 388 | 1 | `Tooling/SyntheticZrdr.cs:805` |
| `Session.Career.CareerStore.Serialize` | 385 | 58 | `Session/Career/CareerStore.cs:63` |
| `Flight.Airframe.FlightController.SimStep` | 383 | 79 | `Flight/Airframe/FlightController.cs:1852` |
| `UI.Menu.Original.CareerPoseAid.Pose` | 373 | 101 | `UI/Menu/Original/CareerPoseAid.cs:76` |
| `Mech3.Generated.GeneratedWorld.Grid` | 358 | 92 | `Mech3/Generated/GeneratedWorld.cs:2946` |
| `UI.Menu.Original.OriginalLogbookScreen.Pose` | 323 | 101 | `UI/Menu/Original/OriginalLogbookScreen.cs:270` |
| `Tooling.Probes.FlightEnvelope` | 312 | 16 | `Tooling/Probes.cs:1304` |
| `Launch.GameSession.BuildWorldStage` | 307 | 59 | `Launch/GameSession.cs:1921` |
| `Session.Career.CareerDirector.Step` | 267 | 94 | `Session/Career/CareerDirector.cs:1015` |
| `Video.AudioSubbandSynthesis.Transform` | 267 | 1 | `Video/AudioSubbandSynthesis.cs:143` |
| `Session.Career.CareerStore.Deserialize` | 266 | 90 | `Session/Career/CareerStore.cs:453` |
| `Mech3.Generated.GeneratedWorld.Apply` | 257 | 59 | `Mech3/Generated/GeneratedWorld.cs:301` |
| `Tooling.Probes.Damage` | 250 | 48 | `Tooling/Probes.cs:785` |
| `UI.Menu.Original.OriginalLobbyScreen.Activate` | 243 | 79 | `UI/Menu/Original/OriginalLobbyScreen.cs:756` |
| `Tooling.SyntheticZrdr.Sounds` | 243 | 1 | `Tooling/SyntheticZrdr.cs:1414` |
| `Flight.Airframe.FlightModel.Step` | 242 | 30 | `Flight/Airframe/FlightModel.cs:580` |
| `Net.NetLobby.Keep` | 240 | 59 | `Net/NetLobby.cs:685` |
| `Session.InstantAction.InstantActionDirector.BuildActors` | 239 | 31 | `Session/InstantAction/InstantActionDirector.cs:181` |
| `UI.Menu.Original.OriginalShell.ApplyFrame` | 234 | 96 | `UI/Menu/Original/OriginalShell.cs:1071` |
| `Mech3.Generated.GeneratedRail.Plan` | 228 | 46 | `Mech3/Generated/GeneratedRail.cs:617` |
| `UI.Menu.Original.OriginalPresentation.Tick` | 233 | 44 | `UI/Menu/Original/OriginalPresentation.cs:997` |
| `Session.World.VolumetricClouds.SlabShader` | 218 | 2 | `Session/World/VolumetricClouds.cs:542` |
| `Session.Roster.AiFlightAssembler.Assemble` | 210 | 34 | `Session/Roster/AiFlightAssembler.cs:106` |
| `Mech3.Generated.GeneratedFarms.LayBlock` | 212 | 83 | `Mech3/Generated/GeneratedFarms.cs:305` |
| `Flight.Airframe.FlightController._Process` | 211 | 59 | `Flight/Airframe/FlightController.cs:2250` |
| `Mech3.Paint.PaintProjection.Cover` | 205 | 60 | `Mech3/Paint/PaintProjection.cs:159` |
| `Mech3.Generated.GeneratedWater.AddRibbon` | 202 | 65 | `Mech3/Generated/GeneratedWater.cs:153` |
| `Session.Career.CareerDirector.TryCreate` | 191 | 80 | `Session/Career/CareerDirector.cs:422` |
| `Session.InstantAction.InstantActionDirector.WireEndConditions` | 183 | 46 | `Session/InstantAction/InstantActionDirector.cs:552` |
| `Mech3.Scene.SceneBuilder.BuildMesh` | 180 | 68 | `Mech3/Scene/SceneBuilder.cs:2358` |
| `Mech3.Anim.MotionRuntime.Create` | 178 | 37 | `Mech3/Anim/MotionRuntime.cs:200` |
| `Mech3.Scene.SceneBuilder.FillSubtree` | 174 | 38 | `Mech3/Scene/SceneBuilder.cs:1745` |
| `Flight.Weapons.ProjectilePool.SimStep` | 174 | 30 | `Flight/Weapons/Projectile.cs:1511` |
| `Mech3.Scene.ClutterBuilder.Build` | 173 | 44 | `Mech3/Scene/Clutter.cs:588` |
| `Flight.Weapons.ProjectilePool.Spawn` | 173 | 41 | `Flight/Weapons/Projectile.cs:1282` |
| `Session.World.WeatherRig.Tick` | 172 | 51 | `Session/World/WeatherRig.cs:1095` |
| `UI.Menu.Original.OriginalPresentation.OpenLobbyAid` | 163 | 39 | `UI/Menu/Original/OriginalPresentation.cs:1517` |
| `Mech3.Scene.ClutterBuilder.PlaceAdded` | 163 | 14 | `Mech3/Scene/Clutter.cs:1583` |
| `Session.Campaign.CampaignRosterPlan.Build` | 160 | 34 | `Session/Campaign/CampaignRoster.cs:231` |
| `Tooling.Probes.Ai` | 160 | 25 | `Tooling/Probes.cs:426` |
| `Mech3.Files.AnimDefs.ToEvent` | 159 | 56 | `Mech3/Files/AnimDefs.cs:256` |
| `Extraction.MenuLayoutDecoder.Decode` | 159 | 23 | `Extraction/MenuLayoutDecoder.cs:68` |
| `UI.Menu.Original.ScenarioEditorScreen.BuildOrders` | 157 | 32 | `UI/Menu/Original/ScenarioEditorScreen.cs:1070` |
| `Spec.LabSpec.Take` | 155 | 103 | `Spec/LabSpec.cs:351` |
| `Session.Campaign.CampaignDirector.BuildRoster` | 154 | 38 | `Session/Campaign/CampaignDirector.cs:547` |
| `Bindings.DefaultBindings.BuildFlight` | 152 | 2 | `Bindings/DefaultBindings.cs:98` |
| `Mech3.Generated.TileSolver.TrySolve` | 150 | 32 | `Mech3/Generated/TileSolver.cs:317` |

### Per-frame allocations found by reading only

None of these ran in the measured scenarios, so their cost is unknown. "Conversions" counts the
`string` to `StringName` or `NodePath` conversions reachable each frame; each makes a finalisable object.
93 other places already hold a `static readonly StringName`.

| Site | What it allocates | Reached from |
|---|---|---|
| `Effects/Ocean.cs` (`PublishShips`), `Effects/WindStreaks.cs` (`Update`), `Session/World/WorldFlareRig.cs` (`Tick`) | 4, 4 and 6 conversions; A4, landed | their frame, unconditional while they draw |
| `Session/World/WeatherRig.cs` (`WriteGlobals`, `TickSkyLight`, `ShowVolumeDome`) | 4, 5 and 1 conversions; A4, landed | `WeatherRig.Tick`, while a light or a fog moves |
| `Session/World/VolumetricClouds.cs` (`FollowCamera`, `SlabFloat`, `SlabColour`, `StepTemporal`) | 2, 9, 2 and 5 conversions; A4, landed | `RenderingServer.FramePreDraw` |
| `Flight/Modes/CourseVisuals.cs` (`CutPylon.Show`), `Mech3/WorldLights.cs` (`Commit`) | 7 and 3 conversions; A4, landed | their frame, while a pylon moves or a count changes |
| `Flight/Hud/XrSpyglassDisc.cs` (`Show`), `XrMarkers.cs` (`PlaceRing`), `Display/HeadLockedQuads.cs`, `UI/Boards/ComfortQuads.cs` | 4, 3, 2 and 2 conversions; A4, landed | their `_Process`, headset only |
| `WeatherRig` (`ApplyZone` and its two lighting arms), `VolumetricClouds.FollowKnobs`, `Display/TheaterScreen.cs`, `XrMarkers.cs` (a new card) | conversions on a change alone, no work for A4 | a zone's edge, a lab's edit, a screen change |
| `Mech3/Vegetation/CanopyClumps.cs`, `Mech3/Generated/GeneratedForest.cs` (`Band`, `Dress`) | conversions and LINQ on a build or a changed setting alone, no work for A4 | `VegetationStage.FollowCanopyClumps`, `GeneratedForest.Show` |
| `Session/Career/CareerDirector.cs:1260` | 19 LINQ calls in `Step` | each simulation tick |
| `Session/Career/Opposition.cs:417` to `:425` | 9 LINQ calls and two lists in `StepWaves` | each simulation tick |
| `Session/World/ZeppelinRigger.cs:310` (`Sag`) | `FindChildren`, LINQ and 3 conversions, only when a gas bag's stage changes | `ZeppelinRuntime.SimStep` |
| `Mech3/Scene/ZoneGate.cs:76` (`HeldDomeZone`) | LINQ | `WeatherRig.Tick` |
| `Flight/Hud/XrHudPanel.cs:100` (`Draws`) | `GetChildren` arrays | `XrHudPanel._Process` |
| `Flight/Weapons/BombRing.cs:53`, `Display/HudMetrics.cs:133`, `Mech3/Generated/GeneratedTumbleweeds.cs:71` | `GetViewport` and `GetCamera3D` return engine objects; whether a call allocates is not checked | their `_Process` |

## Ground rules

- **Original-game data drives everything.** Read the reader/compiled JSON before writing a handler;
  never guess a value. Inventing content is the mistake this project makes most often.
- **Evidence is a lead to verify, not a finding to implement.** Confirm every claim against the
  data/code before building on it; **a correct disproof that lands no code is a success here**, not a
  failure. Mark each item's Evidence with its confidence (traced-to-code / direction-sound-magnitude-
  TUNE / lead-only).
- **`PROJECT_CONTEXT.md` + the module's entry in `docs/architecture/<Namespace>.md` (plus its index
  bullet in `docs/architecture.md`) / `docs/formats/` are updated in the same turn** as each landed
  item; a landed item gets its record in the landing commit's message and its issue is **closed**. New decodes land with their `docs/formats/` page.
- **Read `docs/verification.md` before measuring anything**, the instruments here mislead; cite the
  rule that bites per item.
- **Verify against a full 8-chapter `--freecam --chapter=<X>` regression** (zero errors, same
  mesh/node counts unless the change is meant to add coverage) plus a targeted capture at the
  location the report came from.
- **Read the module's entry in `docs/architecture/<Namespace>.md` (found through the index in
  `docs/architecture.md`) before modifying it,** then the comments on the members you touch; dead
  ends are in the landing commits (`git log --grep=<ID>`), so search those before re-chasing one.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, allocations

1. ☑ A1 Drop five per-frame allocations in flight and on the career chart
2. ☑ A2 Separate the logbook's standing board from its moving pictures
3. ☑ A3 Remove the remaining measured flight allocations
4. ☑ A4 Hold the per-frame `StringName`s as constants
5. ☑ A5 Take LINQ out of the career's simulation tick
6. ☑ A6 Build a menu screen's rows only when they can have changed

### Wave B, dependencies

11. ☑ B11 Remove the five upward reads through a `const`
12. ☑ B12 Let the order test see a `const`
13. ☑ B13 Hold the order inside the families, with exceptions that only shrink
14. ☑ B14 Bring the list of exceptions to zero, in stages

### Wave C, god classes

21. ☑ C21 Extract the clusters that share no field
22. ☑ C22 Extract the clusters that share one to three fields
23. ☑ C23 Cut the long build methods into named steps
24. ☑ C24 Take the presence out of `FlightController`
25. ☑ C25 Cap type and method sizes at today's values
26. ☑ C26 Take the firing out of `FlightController`
27. ☑ C27 Take the intake of hits out of `FlightController`

### Wave D, organisation

31. ☑ D31 Split `Mech3`, one part at a time
32. ☑ D32 Leave `Testing` out of the players' build
33. ☑ D33 Narrow the readers of `SessionSpec` and group `CareerTunes`

## Dependency and parallelism notes

The guards come first, so that the later items cannot make worse what they are about to change:

1. B11, B12, B13: the order test, complete and inside the families.
2. C25: the size caps, before the extractions that lower them.
3. A6: the menu rows.
4. A3, A4, A5: the flight and career allocations.
5. D32: the players' build.
6. C21, C22, C23: the clusters and the long build methods.
7. C24, C26, C27: the presence, the firing and the intake of hits out of `FlightController`.
8. D33: `SessionSpec` and `CareerTunes`.
9. D31: `Mech3`, part by part.
10. B14: the small moves as soon as B13 is in, the other stages between the items above,
    `FlightController`'s own references last.

Fixed in this sequence: B11 before B12, or B12 lands red. B12 before B13, which reuses its scan. B13 before
B14, which works off its list. C25 before C21. C21 to C23 before D31, since `GeneratedWorld` and
`SceneBuilder` hold the largest cycle of `Mech3` together. C26 and C27 before B14's last stage.

File contention: C21, C22 and A3 all edit `Flight/Weapons/Projectile.cs`. C21, C22 and D31 edit
`Mech3/Anim/AnimRuntime.cs` and `Mech3/Scene/SceneBuilder.cs`. C22, C23, C24, C26 and C27 edit
`Flight/Rigs/FlightController.cs` or its builders. D31 touches every file that reads `Mech3`, 966 of them.
None of these runs beside another. A4, A5, B11 and D32 touch files no other item needs.

---

# Wave A, allocations

## A1 ☑ Drop five per-frame allocations in flight and on the career chart

**Landed.** Commit `f89574d42`. `Config.Register` takes its fallback generically, so a read of a known key
does not box. `Loadout.FirableGuns` is built once with the loadout. `FlightHud`'s gauges and
`GroundShadowPass.NearestPlayerFactor` index their lists. `CareerChartPage` measures each port's hit box
once in a `Lazy`, beside `Walks`.

**Verified.** Units `Tier!=Release` 10,473 passed and 417 skipped for want of game data; engine `tier:ci`
190 of 190; `tier:quick` 7 passed and 6 skipped, `ground-shadow` and `loadout-bind` among the skipped,
which are the two that read the changed places. `gun-hit-rate` fails on synthetic data with and without
the change. The goldens and the complete gate did not run. The rates in "What the audit measured" are the
prototype's; the landed commit was not measured again.

## A2 ☑ Separate the logbook's standing board from its moving pictures

**Landed.** A panel may follow a clock. `BoardPanel.Repose` holds the panel's composer and
`BoardLayers.AddMoving` lays such a panel. `ComposedBoardView` gives each one a part of its own, a child
canvas item, and `PoseMoving` draws those parts anew while every other canvas item keeps its draw
commands. `LogbookMotion.Advance` asks for a compose only until one has drawn the arrival's last motion at
its end. Given the `LogbookMotion`, `MapSheets.Compose` lays the zeppelin with its route on one moving panel
and the pulse on another, and `CareerSortieBriefing.ComposePins` lays the sortie's route on one. Without it
both draw straight into the layers.

**Verified.** Idle rates of optimised builds in a 1280x720 window on Xvfb with software rendering, one
run at a time, in windows of 10 s after the first:

| Screen | Before (`f89574d42`) | After |
|---|---|---|
| Career chart | 6.2 MB/s at 55 frames/s, 113 KB a frame | 2.1 MB/s at 55 frames/s, 39 KB a frame |
| Career hangar | 5.1 to 5.5 MB/s at 37 frames/s, 140 KB a frame | 1.1 to 1.2 MB/s at 39 frames/s, 30 KB a frame |

The build before collected first between 13 and 23 s of uptime on both screens, for 68 and 82 ms. The build
after did so between 33 and 43 s on the chart (60 ms) and between 73 and 83 s in the hangar (72 ms), each
the only collection in 93 s. The frame rate is the software renderer's and says nothing about a graphics
card.

Units `Tier!=Release` 10,492 passed and 417 skipped for want of game data; `tier:ci` 190 of 190;
`tier:quick` 7 passed and 6 skipped. 13 logbook poses render byte-identical to the build before, and 8
more with a stand-in for the zeppelin's icon, which the synthetic data lacks. With the clock running,
grabs of the chart differ in the route and the pulse alone. `CSVM.Tests/OriginalLogbookTests.cs` holds 17
poses to the rule that no compose is asked once the arrival has landed and that the panels on the clock
alone show what a compose would draw. The goldens and the complete gate did not run.

**Original approach (kept for reference).** `OriginalPresentation.Tick`
(`UI/Menu/Original/OriginalPresentation.cs:1197`) reported a change in every frame in which the logbook
showed, because its loops never rest. That composed the whole board anew for a zeppelin that moves by a
few pixels. The audit named `ComposedBoardView.HoldMoving` as the ready answer.

**⚠ Traps.**
- A moving panel's composer may read only the clock and what holds until the next compose. Reading
  anything else shows a stale picture.
- `HoldMoving` was not the answer: it holds pictures over the whole board, and the route and the zeppelin
  lie under the ports' names.
- Two costs stay: a moving pointer still composes the board, and an arrival composes every frame until it
  lands. A6 took the rows out of an idle frame.

## A3 ☑ Remove the remaining measured flight allocations

**Landed.** The HUD's points and colours lie on the stack, and Godot's span overloads draw them, so no buffer
can be longer than its picture (`HorizonGauge`, `HeadingTape`, `InstrumentInk`, `TargetHud`).
`ProjectilePool.TracerFloor`, `GunGroup.MuzzleMidpoint`, `AiRocketeer.Solve` and `GroundShadowPass.Tick` go by
index, and `GroundShadowPass` holds its parameter name. `TextureUpload` keeps up to 64 emptied hold arrays for
the next uploads. `Pads.Listed` and `Pads.Connected` answer kept `int[]` lists that `joy_connection_changed`
drops. The subscription stands before the first read, so a pad that arrives in between is never missed.

Four sites were not in the list. `GameSession.PollStickSkip` made a closure on every frame, and a crashed
aircraft a delegate on every tick (`FlightController.AutoRespawnDue`). The tape's counters and the edge markers'
clock lines were formatted per frame; the tape now keeps its strings, and `Lines.Numbered` keeps a filled line
per number. `Lines.Find` split its key into new strings on every lookup.

**Verified.** An optimised build, headless without a graphics card, in the flight below, 10 s windows: 0.96,
0.74, 0.35, 0.28 and 0.25 MB/s before, 0.60, 0.37, 0.20, 0.21 and 0.18 MB/s after. `HumanAircraft` went from
248 to 24 bytes per tick. An allocation trace has none of the sites above, and three quarters of what it has
is `IntersectRay`. Two scripted flights, drawn with software rendering before and after, gave byte-identical
pictures: the horizon compass at frame 240, and the new instruments with the horizon gauge, the tape and the
edge arrows in a bank at frames 300 and 301. The suite `pads-roster` holds the roster's rules, and the units,
`tier:ci` and `tier:quick` pass.

**Measured on the Steam Deck.** The flight under "Before", on optimised builds of `b8914945` (without A3 and A4) and
`c50f2f65` (with both), flown in turn:

| Build | MB/s | Finalisable objects/s | GC pause, ms per second | Heap, MB |
|---|---|---|---|---|
| Without, flight 1 | 0.669 | 499 | 1.34 | 16.8 |
| Without, flight 2 | 0.675 | 489 | 1.33 | 18.5 |
| With, flight 1 | 0.483 | 362 | 1.14 | 17.8 |
| With, flight 2 | 0.477 | 364 | 1.18 | 17.3 |

That is 29 % less allocated, 27 % fewer finalisable objects and 13 % less pause. `HumanAircraft` falls from 526 to 366
bytes per tick. The complete gate passes at `0ebf21ce`, and no golden moves that its commit does not declare.

**Not tested.** A second pad plugged in and out by hand, in the menu and in flight. `pads-roster` holds the rules only.

**Original item.**

**Goal.** The flight loop with 12 AI aircraft allocates less than after A1, with the same picture and the
same simulation values.

**Evidence (confidence: direction-sound).** The shares in "Where the flight allocates". The rate after A1
is 0.28 to 0.96 MB/s and no collection ran within 40 s, so this item buys headroom, not a visible fix.

**Approach.** By site: reuse the point and colour buffers in `HorizonGauge`, `HeadingTape` and
`TargetHud`; iterate by index in `ProjectilePool.TracerFloor`, `GunGroup.MuzzleMidpoint` and
`AiRocketeer.Solve`; answer `Pads.Listed` from a list that the joypad connection signal refreshes; hold
`GroundShadowPass`'s parameter name as a `static readonly StringName`. `IntersectRay` allocates its result
dictionary inside the engine binding, so only fewer rays help, and that changes the simulation. Leave the
rays alone.

**Model recommendation.** Medium, low effort. The changes are mechanical and each is local.

**Verify.** The flight scenario above on an optimised build before and after, the `[perf] alloc` bytes per
tick, then `tier:ci` and `tier:quick`. The HUD suites and the goldens cover the drawing, on a machine with
the game data. The user runs the storm course of A4 before and after as well, and both figures go into the
commit message.

**Before, on the Steam Deck.** An optimised build of `bfde3662d`, two minutes per flight, means without the first `gc`
window. The flight is `--synthetic-data --stage=empty --ai=probe_plane:n=12 --ai-attack --fire --seed=7 --mute --perf`.

| Flight | MB/s | Finalisable objects/s | GC pause, ms per second | Heap, MB |
|---|---|---|---|---|
| 1 | 0.66 | 469 | 1.33 | 18.1 |
| 2 | 0.66 | 460 | 1.34 | 17.5 |

The last `[perf] alloc` row has `Projectiles` at 3,021 and 3,005 bytes per tick, `HumanAircraft` at 526 and
`CapturedAiAircraft` at 2,427 and 2,429.

**⚠ Traps.** Godot's draw calls that take arrays copy them, so a reused buffer is safe only if its length
is exact. A longer buffer draws its stale tail. `Pads.Listed` must also be right before the first signal
arrives.

## A4 ☑ Hold the per-frame `StringName`s as constants

**Landed.** Every name a frame or a tick writes is a `static readonly StringName` beside its user. `WeatherRig` and
`WorldFlareRig` keep theirs in a nested class, since unit tests read those types' other statics with no engine.
`VolumetricClouds` asks for its slab's uniforms by names that the dictionary `SlabNames` converts once.

The table was a list of candidates. A list of every converted `string` that a `_Process`, `_Draw` or `SimStep` can
reach showed which of them convert on a change alone, and those stay as they are; the table names them. It also
showed sites that the table did not have:

- The keys that read a ray's answer. `hit["position"]` makes a `Variant` with a finaliser per read, for every ray
  that hits. `GodotRayQuery` holds the keys, and the contact sweep, the rounds, the guns' part sight, the bomb ring,
  the ground shadow and falling wreckage read by them.
- `CockpitOverlay.Sync`, `CockpitGauges` (`Retexture`), `FlagBanner.Rebuild`, `Precipitation.Follow`,
  `LightningBolt.Light`, and a zeppelin's charring and cooling meshes.

**Verified.** The same list has 95 conversions fewer and none of the sites above. The units, `tier:ci` and
`tier:quick` pass. 86 more suites on clouds, weather, water, cockpits, zeppelins, turrets and the headset report the
same with and without A3 and A4 over the synthetic data: 32 pass, 43 skip and 11 fail. The gate over the game's files
decides those 54. A3's two scripted flights draw byte-identical pictures with A4 too.

**Measured on the Steam Deck.** The storm race under "Verify", on the same two builds as in A3:

| Build | MB/s | Finalisable objects/s | GC pause, ms per second | Heap, MB |
|---|---|---|---|---|
| Without, flight 1 | 1.873 | 1,541 | 2.85 | 427.1 |
| Without, flight 2 | 1.734 | 1,490 | 3.01 | 428.8 |
| With, flight 1 | 1.546 | 799 | 2.15 | 428.1 |
| With, flight 2 | 1.545 | 749 | 2.23 | 428.2 |

That is 14 % less allocated, 49 % fewer finalisable objects and 25 % less pause.

**Left as it is.** `GeneratedForest` still converts one name per frame while its lab holds a haze.

**Original item.**

**Goal.** No converted `string` per frame in the sites listed under "Per-frame allocations found by reading
only".

**Evidence (confidence: lead-only).** The conversions are read out of the source with their call chains.
Their cost was not measured, since no measured scenario had an ocean, weather or a course.

**Approach.** Give each literal a `static readonly StringName` beside its user, as 93 other places do.
Start with `Ocean.PublishShips`, the only unconditional site.

**Model recommendation.** Medium, low effort. It is a mechanical change over many files.

**Verify.** The user runs this on an optimised build with the game data, before and after:

```
.\scripts\RunProbe.ps1 -TimeoutSec 120 --course=C1/sample_out_and_back --graphics=enhanced --water-quality=waves --weather=storm --perf
```

`fin_per_s` in the `[perf] gc` row must be above zero before the change and lower after it. The command is
put together from `docs/cli.md` and has not been run. It reaches the ocean, the weather, the clouds and the
course. It does not reach the headset's sites, the theater screen, or `CanopyClumps` and `GeneratedForest`,
which need `--stage=generated:<biome>,<seed>`; those are checked by reading. Then `tier:ci`.

**Before, on the Steam Deck.** The command above with `--mute`, an optimised build of `bfde3662d`, two minutes per
flight, means without the first `gc` window. This is A3's second scenario too.

| Flight | MB/s | Finalisable objects/s | GC pause, ms per second | Heap, MB |
|---|---|---|---|---|
| 1 | 1.87 | 1,458 | 2.99 | 428.2 |
| 2 | 1.86 | 1,467 | 3.16 | 427.7 |

The last `[perf] alloc` row has `HumanAircraft` at 1,215 bytes per tick and `AnimAdvance` at 373 and 368.

## A5 ☑ Take LINQ out of the career's simulation tick

**Landed.** A career step in which nothing happens allocates no managed memory on the host. `CareerDirector.Step`,
`Opposition`, `Site`, `GangFlight`, `Mooring`, `CrateHook` and `ExhibitionShow` walk their lists by index. What a step
collects goes into lists that the instance keeps and refills. The step that releases a wave, meets an objective or
boards a prize still uses LINQ, since it runs once. `StepWaves` still judges every reserve stage before it releases any.
A step still writes a HUD line, and allocates it, while a plane is over a smuggling run's ceiling or a relaunch offer is
open. `ZoneGate.HeldDomeZone` walks the domes the same way.

The step reaches further than the item's list, so these changed with it:

- `TargetSelection.Select`, `ZvzBotObjective.Pick`, `ZeppelinRuntime.CollectHullParts`,
  `FlightOrders.Due`, `MissionGenerator.SmuggleClock` and the path `ModelAnimations.Of` looks a hull up by.
- `WorldGroundProbe.Sample`, which a smuggling run asks for each seated plane every step. A recon now asks for the
  ground under a plane only when it is near enough to wake the net, so most of its steps cast no ray.

**Verified.** `career-wave-order` was written against the old code and passes on both. It makes two legs, two stages,
the ambush and a third party due on one step and holds their order, then a stage that has to come a step after the one
it waits for. `career-idle-tick` holds the zero on five jobs, one of them with a recon net asleep. Both run in
`tier:ci`.

A temporary comparison flew 450 random sorties, 30 of each of the 15 jobs, on the old code and on the new, over
synthetic aircraft and hulls built by hand. Every plane's state, HUD line and log line was the same after every step.
It reached each release, the double-cross, leashes, recon nets, raiders, the ceiling, the crate, the hookup, the way
out, the traitor and the prize's boarding, some of them only a few times. An idle host step of 75 such sorties cost
6,088 to 13,856 bytes before and 0 after. A co-op guest's costs 80 bytes on every 30th step, its report.

Units `Tier!=Release` 10,560 passed and 417 skipped for want of game data; `tier:ci` 195 of 195; `tier:quick` 7 passed
and 6 skipped. 86 more suites report the same as before D33 over the synthetic data.

Over the game's files the complete gate passes on the Steam Deck at `81a1f9a9c`, `career-scenario-waves` and
`career-recon-nets` in it. The other four suites under "Verify", which only `RunTests.ps1 -Release` runs, pass there too,
each in a process of its own.

**Measured on the Steam Deck.** The strike under "Verify", three minutes with the load, in Original graphics and without
the shader warm list, on optimised builds of `81fef3122` (without) and `5df5693e3` (with):

| Build | MB/s | GC pause, ms per second | Finalisable objects/s | Heap, MB | Career step, bytes per tick: median | highest |
|---|---|---|---|---|---|---|
| Without, flight 1 | 1.428 | 2.05 | 684 | 639.4 | 11,384 | 68,552 |
| Without, flight 2 | 1.447 | 2.23 | 715 | 637.5 | 11,384 | 68,552 |
| With, flight 1 | 0.782 | 1.90 | 697 | 641.9 | 0 | 62,064 |
| With, flight 2 | 0.806 | 1.81 | 683 | 641.6 | 0 | 61,944 |

That is 45 % less allocated and 13 % less pause. The finalisable objects stay as they were. The highest step is one that
releases a wave, which still allocates.

**Left as it is.** The ray that a ground sample casts goes through the engine and was not measured.

**Original item.**

**Goal.** `CareerDirector.Step` and `Opposition.StepWaves` allocate nothing on a tick in which nothing
happens.

**Evidence (confidence: lead-only).** `Session/Career/CareerDirector.cs:1015` (`Step`, 267 lines) reaches
19 LINQ calls, the check at `:1260` and the end-of-mission check after it among them.
`Session/Career/Opposition.cs:417` to `:425` builds two lists on each tick. No career sortie was measured.

**Approach.** Loops by index over `Mission.Objectives` and `_enemies`, with the scratch list for
`CareerSorties.StageDue` held on the instance. `WeatherRig.Tick`'s `ZoneGate.HeldDomeZone`
(`Mech3/Scene/ZoneGate.cs:76`) is the same change.

**Model recommendation.** Medium. The conditions are subtle, and their order matters: a stage is judged
before any release, so that it joins a step after the one it waits for.

**Verify.** The engine suites `career-scenario-waves`, `career-waypoint-patrol`, `career-recon`,
`career-recon-nets`, `career-smuggling` and `career-sortie`. All six need the game data. The units
`CareerBonusTests`, `CareerDefenceTests`, `CareerEscortTests`, `CareerSortieEndTests`, `CareerTrainAttackTests`
and `CareerTrainDefenceTests` cover the ending. The user runs this before and after, and compares the
`[perf] alloc` row:

```
.\scripts\RunProbe.ps1 -TimeoutSec 120 --career-contract-seed=1 --career-job=strike --perf
```

**The load's memory.** The load fits the Steam Deck's 16 GB. In Enhanced graphics, which the Deck's saved
options use, the career flight peaks at 8,619 MB with the 144-shader warm list and at 6,685 to 7,344 MB without one, where
it flies at 60 fps. In Original the two peaks are 3,522 and 3,027 MB.

Compiled shaders hold most of what the flights differ in. A C1 flight in Enhanced peaks at 3,794 to 3,905 MB without a
warm list and at 5,805 to 5,858 MB with it, which is 21 to 22 MB per shader. Godot holds that memory, not the driver:
4.9 of 5.8 GB is live `malloc` memory. Enhanced loads 28 variants per scene shader and Original 8. `ShaderTwins`' warm
list therefore keeps one list per graphics mode and drops an entry after three loads that do not wear it, and the
zeppelin rigger takes its shaders from `ShaderTwins.Pooled`. With both, the career flight writes a list of 70 shaders and
peaks at 5,908 to 5,987 MB on the Deck, over three flights.

**⚠ Traps.** No unit test calls `StepWaves`; only `StageDue` has one. Write units for the order of the
releases first, against the code as it is.

## A6 ☑ Build a menu screen's rows only when they can have changed

**Landed.** `OriginalRest` says whether the shell is at rest: the last whole frame asked for nothing and
changed nothing, and the screen, the messagebox, the network box and the focus are still the same. A frame at
rest returns from `OriginalShell.ApplyFrame` before the rows, and `FocusedKey` answers the key it kept. Any
command and any other pointer ends the rest, and no row list is kept, so a press always meets rows built in
its own frame. `OriginalShell.Report` takes the changes from outside the frame. `Compose` ends the rest too,
which carries the reports raised after the seats over to the next frame.

Of the four places that might change rows unreported, one did. `MenuControlsSeats.Sync` now returns whether it
moved a player row, and the menu and the pause leaf report it. The career's and the campaign's co-op rows
follow a network word, which moves the door's `Revision`, or a local press. `Advance` still reports in the
frame in which the chart lands. The work inside `BuildRows` that the traps list depends on the screen, the
career, an open list and the focus, and doing it again changes nothing.

**Verified.** Idle rates of optimised builds on the synthetic data, in a 1280x720 window on Xvfb with software
rendering, one run at a time, in windows of 10 s after the first:

| Screen | Before (`5d18b2e52`) | After |
|---|---|---|
| Main menu | 0.60 to 0.67 MB/s at 122 frames/s, 5.0 to 5.7 KB a frame | 0.14 MB/s at 111 frames/s, 1.3 KB a frame |
| Career chart | 2.4 to 2.5 MB/s at 64 frames/s, 38 to 39 KB a frame | 0.64 to 0.71 MB/s at 63 frames/s, 10 to 12 KB a frame |
| Career hangar | 1.3 to 1.4 MB/s at 46 frames/s, 29 to 31 KB a frame | 0.23 to 0.24 MB/s at 49 frames/s, 4.8 to 5.0 KB a frame |

`CSVM.Tests/OriginalIdleFrameTests.cs` holds every command and every pointer input to a build in its own
frame, and a new command has to be read by `MenuCommands.Silent` to pass.
`OriginalCoverageTests.AnIdleFrameOfEveryScreenBuildsNoRows` stands still on every screen the synthetic layout
reaches. With a temporary check that rebuilt the rows in each skipped frame, the shell's unit suites stood
idle after every step, more than 32,000 skipped frames. The rows differed only in three tests that change the
model by hand between two frames.

Units `Tier!=Release` 10,552 passed and 417 skipped for want of game data; `tier:ci` 191 of 191; `tier:quick` 7
passed and 6 skipped. The goldens and the complete gate did not run.

**Goal.** An idle Original menu screen does not build its row list every frame.

**Original approach (kept for reference).** `OriginalShell.ApplyFrame`
(`UI/Menu/Original/OriginalShell.cs:1071`) calls `ScreenRows` every frame. That is nearly all of the main
menu's 0.79 MB/s. On the career chart it is more than half of what A2 left: `BuildRows`
of `OriginalLogbookScreen` 17.5% and of `CareerChartPage` 13.4%, `TagAt` 12%, which places the picked port's
tag anew on each call, and the rows' keys and labels about 9% (headless trace).

Three places build the rows in an idle frame (line numbers of this item at `aedb2ad`):
- `ApplyFrame` builds them for `EnsureFocus` (`OriginalShell.cs:1114`).
- It builds them again for `HitTest` (`:1148`), because a mouse's `Pointer` is set in every frame, moved or
  not.
- `FocusedKey` (`:619`) builds them for every caller, `CapturingText` and `FollowKeyboard` among them.

**Approach.** The shell builds rows only in a frame that reads them. Such a frame has a pointer that moved,
clicked, wheeled or is held, a move, a scroll, an Accept or an Unbind, or it has a reported change. A frame
without any of these returns before `ScreenRows`, and `FocusedKey` answers from the last build. No row list is
kept across a frame with an input, so a press always meets rows built in its own frame.

**Model recommendation.** High. A row list that is one frame stale is a wrong press.

**Verify.** The idle rates of the main menu, the chart and the hangar before and after, in a window as for A2;
the menu unit suites; the engine's menu suites. A unit that counts the row builds of an idle frame on every
screen, and one per kind of input that sees exactly the rows of its frame.

**⚠ Traps.**
- Net news, a co-op host's words and a finished background render change rows without an input. Some reports
  are raised after the seats have run (`OriginalPresentation.cs:1184` to `:1197`), so they must carry over to
  the next frame.
- Four places may change rows without a report today. This is read out of the source and not proven:
  `SyncControlsSeats` returns nothing (`OriginalPresentation.cs:1059`, `:1158`), the career host's `StepCoop`
  (`OriginalLogbookScreen.cs:1022`), `OriginalCampaignScreen.cs:755`, and `Advance`, which judges its motion
  before `Chart.Settle()` runs (`OriginalLogbookScreen.cs:905`).
- Several screens do work inside `BuildRows` that an idle frame would then skip. Look at each before the change:
  `OriginalLogbookScreen.cs:634`, `:654`; `CareerLogbookChrome.cs:795`, `:872`; `CareerChartPage.cs:179`,
  `:723`; `CareerMarketSpread.cs:492`; `CareerRosterShelf.cs:100`; `CareerSortieFlightCheck.cs:754`;
  `OriginalInstantActionScreen.cs:843`; `OriginalHangarScreen.cs:1419`; `OriginalLobbyScreen.cs:675`;
  `OriginalBotPanel.cs:173`; `OriginalGameOptionsPage.cs:481`; `OriginalVideoPage.cs:366`.

# Wave B, dependencies

## B11 ☑ Remove the five upward reads through a `const`

**Landed.** Each constant stands in the lowest family that reads it. Four upper names stay as
aliases, because many callers use them.

| Constant | Home | The upper name |
|---|---|---|
| The shipped game port | `Net.NetPorts.ShippedGame`, as before; `MatchSpec` reads it directly | `NetPlayFeature.DefaultPort` stays its alias |
| The stand-in aircraft | `Spec.AircraftSpec.SyntheticPlaneName` | `SyntheticPlane.Plane` |
| The hand-over cut | `Display.XrFade.HandOverCut` | none, `XrRig` reads it there |
| The boards' 720p reference | `UI.Boards.BoardMenuView.ReferenceHeight` | `ResultsBoard.ReferenceHeight` |
| `strings.dll` | `Extraction.GameFileSource.StringsFile` | `Messages.GameFile` |

**Verified.** `analysis/code-structure/` finds no reference between families that points upward, where it found
five, and the same 163 inside them. Units `Tier!=Release` 10,492 passed and 417 skipped for want of game data,
`FamilyOrderTests` among the passed; engine `tier:ci` 190 of 190; `tier:quick` 7 passed and 6 skipped. No value
changed. The goldens and the complete gate did not run.

**Side effect.** The cycle of 90 types fell apart into 65 (the career), 10 (`SessionSpec` and its parts) and 8
(the network doors of the menu). `MatchSpec`'s read of the menu's port was what tied them together.

**Original item (kept for reference).**

**Goal.** No type reads a constant out of a family or namespace above its own.

**Evidence (confidence: traced).** All five constants, read in eight lines, stand in the source at `f89574d42`:

| Read at | Reads |
|---|---|
| `Spec/MatchSpec.cs:143`, `:150`, `:263` | `UI.Menu.NetPlayFeature.DefaultPort` |
| `Spec/AircraftSpec.cs:487` | `Tooling.SyntheticPlane.Plane` |
| `UI/Boards/ComfortQuads.cs:115` | `Flight.Camera.XrRig.HandOverCut` |
| `UI/Boards/BoardMenuView.cs:24`, `:25` | `UI.Screens.ResultsBoard.ReferenceHeight` |
| `Extraction/GameFileCopy.cs:33` | `Mech3.Messages.GameFile` |

**Approach.** `NetPlayFeature.DefaultPort` is itself `NetPorts.ShippedGame`, so `MatchSpec` reads that.
The other four constants move down to the lowest family that reads them, and the upper type reads them
there.

**Verify.** `dotnet build`, `FamilyOrderTests`, and B12's reader once it exists.

## B12 ☑ Let the order test see a `const`

**Landed.** `CSVM.Tests/SourceReferenceScan.cs` reads the source as text and lists every type that stands in
front of a dot. It resolves a name as the compiler does: the enclosing types, the file's namespace outward, then
the using directives. `FamilyOrderTests` joins its pairs with those of the metadata, and a test of its own
rejects a `using static` of a type in a higher family. The scan resolves types and not declared constants, as
the approach below has it. That needs no table of constants and also covers enum members, which the compiler
inlines the same way.

**Verified.** Against the Roslyn list of `analysis/code-structure/`: of the 1,598 pairs that read a constant the
scan finds 1,587. Seven of the rest come through a `using static` and four through a base class, which the
metadata names. 9 of its 7,413 pairs exist only in the scan, all in the same namespace or downward: a member
that shares its name with a type, or a name in a log string. The scan takes about a second. With B11's five
files put back the test names exactly the five pairs, and it names a `using static` of `NetPlayFeature` in
`MatchSpec` with its line. Units `Tier!=Release` 10,509 passed and 417 skipped for want of game data. No game
code changed, so no engine suite ran.

**Original item (kept for reference).**

**Goal.** A new upward read of a constant fails a test.

**Evidence (confidence: traced).** `CSVM.Tests/FamilyOrderTests.cs` scans compiled metadata, and its own
header says that an inlined `const` is invisible to it. That is how the five reads of B11 went unseen.

**Approach.** A text scan of `CSVM/src` beside the scan of the metadata: every qualified name `A.B` in a file,
resolved over the file's namespace and its using directives against the constants the source declares. The
same test fails on a `using static` of a type in a higher family, because that is the one form whose
constants the scan cannot place. The source holds 57 `using static CSVM...` lines.

A trial of the scan took 1.5 s and found the same eight lines as Roslyn, which took 16 s.

**Verify.** The test fails when one of the reads that B11 removed is put back, fails on an upward
`using static`, and passes without either.

**⚠ Traps.** The pattern must match overlapping names, with a lookahead. A plain one reads
`Tooling.SyntheticPlane.Plane` as `Tooling.SyntheticPlane` and misses the constant.

## B13 ☑ Hold the order inside the families, with exceptions that only shrink

**Landed.** `FamilyOrderTests` holds the order of the namespaces beside the family ranks, and
`CSVM.Tests/FamilyOrderExceptions.cs` listed the type pairs that broke it, 165 of them. B14 emptied the list and took the
file away, so any pair fails now. Until then an unlisted pair failed, and so did a listed pair the code no longer had. A `using static` may not point upward inside a family either. The
list between families was empty and is gone, so nothing can be excepted there. A namespace new to a family needs
a place in the order. `Flight.Camera` keeps its narrower rule as a test of its own. `analyse.py` reads the order
from the test, so there is one copy.

**Verified.** The list holds the 163 pairs of the source count and two more, which the table under "The order
inside the families" now includes. No pair is missing through `nameof`. Each of these failed the test by name: a
constant of `Session.Career.Heat` read in `Session.Roster`, a `using static` the same way, a listed pair taken
out, and an invented pair put in. Units `Tier!=Release` 10,510 passed and 417 skipped for want of game data. No
game code changed, so no engine suite ran.

**Original item (kept for reference).**

**Goal.** A new upward reference between two namespaces of one family fails a test, and removing one
forces its entry out of the list.

**Evidence (confidence: direction-sound).** 163 references stand against the order under "The order inside the
families". It was chosen for its count, within the rules the test holds already.

**Approach.** Extend `FamilyOrderTests` to the order of the namespaces and a list of the type pairs that break
it. The test fails on a pair that is not listed and on a listed pair that no longer exists, as `Allowed` does
for the families. The new order holds three of the four rules in `WithinFamilyRulesHold`. The fourth is
narrower than the order and stays: `Flight.Camera` names only `Flight.Airframe` in `Flight`.

**Verify.** Put one new upward reference in and see it fail; remove a listed one and see it fail. The list the
test produces has the 163 pairs of the table, or the difference is explained.

**⚠ Traps.** The 163 were counted in the source. The test reads the metadata and B12's scan, so a pair that
exists only through `nameof` is missing from its list.

## B14 ☑ Bring the list of exceptions to zero, in stages

**Landed, stage 1.** 17 pairs are gone and none came in, so 148 are left. Each type went to the lowest place
its readers and its own references allow:

| Type | From | To | Why there |
|---|---|---|---|
| `CollisionLayers` | `Flight.Airframe` | `Utils`, beside `CullLayers` | `Flight.Camera` reads it, and may name only `Flight.Airframe` inside `Flight` |
| `IRayQuery`, `RayReport` | `IWorldQuery` in `Flight.Airframe` | `Utils` | `IWorldQuery` itself names `PlaneCollider.Part`, so only its ray came down. `IWorldQuery` extends it |
| `PhysicsConstants`, `ScreenSize` | `Flight.Airframe`, `Flight.Hud` | `Flight.Weapons` | the lowest namespace that reads them |
| `HaltReason` | `Flight.Airframe` | `Flight.Modes` | beside `PauseState`, the one writer |
| `HudMetrics`, `MarkerDraw` | `Flight.Hud` | `Display` | `Flight.Modes`, `Flight.Hud` and `UI` draw by them |
| `MissionMap` | `UI.Overlays` | `UI.Campaign` | the lowest namespace that reads it |

`HudMetrics` named the stereo panel's nested `PanelSurface`. That type is `Display.HudPanelSurface` now, which
ends the circle between `HudMetrics` and `XrHudPanel`. The size caps carry no namespace, so none changed.

**Verified, stage 1.** `FamilyOrderTests` named exactly these 17 pairs as gone and no new one, and the table under
"The order inside the families" agrees with the list pair for pair. `analyse.py upward` counts 147, the 148
without `PlaneStats` in `TargetPool`, and 48 type cycles instead of 49. Units `Tier!=Release` 10,510 passed and
417 skipped for want of game data, `tier:ci` 190 of 190, `tier:quick` 7 passed and 6 skipped. The goldens have
not run on it.

**Landed, stage 2.** 23 pairs are gone and none came in, so 125 are left, and `Session` and `UI` hold their
order without an exception. Behaviour is unchanged. Seven of the changes move something:

| What | From | To |
|---|---|---|
| `PausePreferences` | `UI.Screens` | `UI.Menu.Original`, whose shell it hosts |
| `StripMeasure`: a strip's and a plaque's size | `OriginalWidgets` | `UI.Boards`, for `LoadBoard` and the menu |
| `CrashRigFactory`, `CrashRigBuild`, `EffectTemplates` | `WorldEffectsFactory` | `Session.Roster` |
| `RosterSpawnPlan` | `Session.Campaign` | `Session.Roster`, a file of its own |
| `AwardPlanes`: the builds of the award planes | `CampaignProgression` | `Flight.Hangar` |
| `WavePilots`: a wave pilot's stats and accent | `InstantActionRuntime` | `Session.Roster` |
| `FlightWorldBindings.SurfaceVehicles` | typed `SurfaceVehicleRuntime` | typed `ISurfaceVehicles`, which exists |

`WorldEffectsFactory` was split rather than moved. Its crash rig half and its world half shared only the
template staging and the pool sizes, and each had its own readers. It has 346 lines instead of 1043 and no size
cap any more.

The other four turn a reference around. `CampaignDirector` implements `IMissionObjectives` for `ObjectiveSites`
and `IWarpDraws` for `NetWorldLink`. `FlightRosterPolicy.From` takes the AI's share of sight from the launch,
and `RosterInputs.PilotSkills` reads a crew pilot's skills. Both fail loudly where a career forgets them,
since a default would fly it with other ranges or skills unnoticed.

**Verified, stage 2.** `FamilyOrderTests` named exactly these 23 pairs as gone and no new one. `analyse.py
upward` counts 124 of 9,216, the 125 without `PlaneStats` in `TargetPool`. There are 50 type cycles instead of
48: `CampaignDirector` and `CampaignRosterPlan` are a pair now that they are out of the career's, and
`CrashRigBuild` is no longer nested in the factory that makes it. Units outside `Tier=Release`, `tier:ci` and
`tier:quick` pass. The goldens and the suites that need the game data have not run on it.

**Landed, stage 3.** 22 pairs are gone and none came in, so 103 are left, all of them in `Flight`. Behaviour is
unchanged. The animation runtime stands above the rest of `Mech3` now, and nothing below names it:

| What | From | To |
|---|---|---|
| `AnimRuntime`, `MissionSetup`, `AircraftStage`, `RosterMarkers`, `ModelAnimations` | `Mech3` | `Mech3.Anim` |
| `WorldSession` and the `SessionArchives` that set its options | `Mech3` | `Session.World`, whose one caller is `Launch` |
| `NameMeta`, `IndexMeta`, `AppendedMeta`, `NameOf` | `AnimRuntime` | `BuiltNode` in `Mech3`, for the 12 types there that read them |
| `HighLod` | `AnimRuntime` | `AnimDefs`, which reads the token |

Three interfaces in `Mech3` turn the references around that were left. `GeneratedModels` takes an
`IDestructibleHost`, `WorldMerge` takes `INodeClaims`, and `HangarFootprints` asks `INodeSwitches`. The first two
are `AnimRuntime`, the third is `MissionSetup`.

`AnimRuntime` moved whole, so this went ahead of C21, C22 and the painting and file parts of D31. It is still
the one entry point ([ADR 0002](adr/0002-types-of-their-own-inside-animruntime.md)), and C21 and C22 cut the
same members as before.

**Verified, stage 3.** `FamilyOrderTests` named no new pair with the 22 out of its list. `analyse.py upward`
counts 102 of 9,318, the 103 without `PlaneStats` in `TargetPool`. The largest cycle of `Mech3` falls from 125
types to 73. 69 types use members of `AnimRuntime` instead of 104: 32 read nothing but the node keys. Units
outside `Tier=Release`, `tier:ci` and `tier:quick` pass. The goldens and the suites that need the game data
have not run on it.

**Landed, stage 4.** 42 pairs are gone and none came in, so 61 are left. The 41 that started in `Flight.Weapons`
are all gone, and `FlightController` no longer names `GunVoice`. Behaviour is unchanged. `Flight.Weapons` names no
other part of `Flight` now. What only the weapons and types above them read went down:

| What | From | To in `Flight.Weapons` |
|---|---|---|
| `AircraftWeapons`, `SmokeScreens`, `BeeperTags`, `CraterGate`, `DisablingIntensity` | `Flight.Airframe` | whole files |
| `WeatherSight` and `WeaponCursor` | `Flight.Ai` and `Flight.Hud` | whole files |
| `TurretMount` | `PlaneStats` | a file of its own |
| the gas bag's penetration tiers | `ZeppelinDamage` | `GasbagGate` |
| `AircraftFirst` and `WeightScale` | `AiTargetRanking` | `PickerRules` |

Two went up or sideways. The conflict scan of the AI pilots left `ProjectilePool` for `Ai.ConflictScan`, and the ray half
of `GodotWorldQuery` is `Utils.GodotRayQuery`. The other references go through interfaces that the upper type implements:

| Interface in `Flight.Weapons` | Implemented by | Read by |
|---|---|---|
| `ICombatAircraft` | `FlightController` | `ProjectilePool`, `TurretController`, `TargetPool`, `SmokeScreens`, `BombRing`, `IncomingFire`, `SeatTargeting` |
| `IAircraftBody` | `AircraftBody` | `ProjectilePool`, `TargetPool`, `TurretController` |
| `ISurfaceHull` | `SurfaceVehicle` | `ISurfaceVehicles`, `ProjectilePool`, `TargetPool`, `TurretController` |
| `IDangerZone` | `StuntZone` | `TargetPool` |
| `IGunVoice`, `IGunVoices` | `GunVoice`, `GunVoiceHome` | `TurretController` |
| `ISpyglassSwitch` | `TargetHud` | `SeatTargeting`, `TargetingFrame` |

`PylonOrdnance` hangs its stereo copies through a callback, `StereoStoreHanger`. The four objective properties of
`FlightController` are one `ObjectiveMark`. That offsets the lines of the new contract, so no size cap rose.

**Verified, stage 4.** `FamilyOrderTests` named no new pair with the 42 out of its list, and `analyse.py upward` counts
the same 61 of 9,303. The `Flight` cycle of 42 types falls to 31, and 86 types use `FlightController` instead of 92.
There are 55 type cycles instead of 53: the 9 of the weapons and the pair `GunVoice`, `GunVoiceHome` stand alone now.
Two deterministic flights of 3,600 frames on the synthetic data write the same debug log before and after, timings
aside. They are 12 armed AI aircraft each on its own side with a firing player, and 6 against 6 on a patrol net with
`--incoming`. Units outside `Tier=Release`, `tier:ci` and `tier:quick` pass, `carried-turrets`, `gasbag-ordnance-gate` and
`smoke-screen` among them. The goldens and the suites that need the game data have not run on it. No run covers the
stereo cockpit's stores, whose callback is checked by reading alone.

**Landed, stage 5.** 35 pairs are gone and none came in, so 26 are left: the 21 of the stage, and 14 that
`FlightController` started to the same types. Every pair left starts in `FlightController`. Behaviour is unchanged.
These types went to where their readers stand:

| What | From | To |
|---|---|---|
| `PlaneShake`, `ShakeDefs`, `PilotViewMode` with `PilotView`, `MouseCapture`, `SeatMouse` | `Flight.Camera` | `Flight.Airframe` |
| `WarningShotCue`, `CanopyHoleCue` | `Flight.Hud` | `Flight.Airframe` |
| `HitConfirmCue`, and `EngineDrive` out of `EngineAudioCurves` | `Flight.Audio` | `Flight.Airframe` |
| `AiNetFollower` | `Flight.Ai` | `Flight.Airframe` |
| `SpeedCue` | `Flight.Hud` | `Effects`, beside `WindStreaks` |
| `DamageLab` with its two targets | `Flight.Airframe` | `UI.Labs`, beside the other labs |
| `FlipPastRad` | `LevelChase` | `AssistedFlight`, which `LevelChase` reads |
| `IsAeroplane` | `HudMessages` | `Mech3.VehicleDefs`, on the def's `mode` |

The other references go through interfaces or arguments:

| Contract | Implemented by | Read by |
|---|---|---|
| `Flight.Airframe.IOwnShipAudio` | `FlightAudio` | `AircraftPresentation`, `AircraftBody`, `FlightController` |
| `Flight.Airframe.IEngineVoice`, `IWeaponVoice` | `AiEngineAudio`, `AiWeaponAudio` | `AircraftPresentation`, `FlightController` |
| `Flight.Airframe.IFlightPane` | `PlayerRig` | `GroundShadowPass` |

`CourseVisuals` takes the runs themselves, and `Flight.Hud.CourseSeats` reads them off the seats and panes. A second
interface on `PlayerRig` would have named `Flight.Modes`, which the camera may not. `DangerZonePhotograph.Build` takes
the field of view, and `FlightController.Bind` takes the AI pilot beside the build instead of in it. A suite that reads
what a voice plays gets the class through `Testing/VoiceSuiteHelper.cs`.

**Verified, stage 5.** `FamilyOrderTests` named no new pair with the 35 out of its list, and `analyse.py upward` counts
the same 26 of 9,297. The `Flight` cycle of 31 types falls to 27. There are still 55 type cycles. Two deterministic
flights of 3,600 frames on the synthetic data write the same debug log before and after, timings aside. They are 12 armed
AI aircraft each on its own side with a firing player, and 6 against 6 on a patrol net with `--incoming`. Units outside
`Tier=Release`, `tier:ci` and `tier:quick` pass, `engine-note`, `ai-weapon-emitters`, `hud-kill-line`, `course-shared-cuts`
and `danger-zone-photograph-fill` among them. The goldens and the suites that need the game data have not run on it:
`net-seats`, the airframe swaps, the wingmen and `course-visuals` are the ones nearest to the change.

**Landed, stage 6.** The last 26 pairs are gone, all of them from `FlightController`. The list and its file are gone too:
`FamilyOrderTests` fails on any upward pair inside a family. Behaviour is unchanged.

`FlightController` hands out `AiPilot`, `CameraController`, `FlightHud` and others as what they are, and dozens of types
in `Session` and `Launch` read them. An interface for each would have been a second copy of 26 types. The types below it
read little of it, so the node went up instead, to the new `Flight.Rigs`, and what stood below reads it through interfaces.

| What | From | To `Flight.Rigs` |
|---|---|---|
| `FlightController`, `FlightControllerBuild`, `SeatWiring` | `Flight.Airframe` | whole files |
| `PilotInputSource`, `KeyboardInputSource` | `IFlightInputSource.cs` | `AircraftInputSources.cs` |
| `PlayerRig` with `HorizonDome`, `XrRig` | `Flight.Camera` | whole files |
| `XrMarkers`, `CourseSeats` | `Flight.Hud` | whole files |

Each interface extends the one before, except the last, and `FlightController` implements them all:

| Interface | Adds | Read by |
|---|---|---|
| `Flight.Weapons.ICombatAircraft`, there since stage 4 | position, side, marker name | also `AiGunner`, `AiEscort`, `SurfaceGunner`, `GunnerAcquisition` now |
| `Flight.Airframe.IFlownAircraft` | stats, model, presentation, wreck state, the hit it takes | `AircraftBody`, `IFlightPane`, `GroundShadowPass`, `HudMessages` |
| `Flight.Ai.IPilotedAircraft` | its AI pilot, the break-off claim, whether it is held | `ConflictScan`, `AiPilot`, `PursuitQuarry`, `GunnerAcquisition` |
| `Flight.Hud.IMarkedAircraft` | selection, pilot name, gun reach and lead | `TargetHud` |
| `Flight.Hud.IHudEditorSeat` | the seat's HUD, pads and held keys | `HudLayoutEditor` |

`IXrInterior` is gone: `XrRig` stands above `Flight.Hud` now and names `XrCockpit`, its one implementation.
`ChatPanel.ForPane` is `PlayerRig.BuildChat`, and `AiGunner.AircraftTarget` had no reader left. `FlightController` grew by
the 13 lines of the new interface members, so its size cap rose to 3,726.

**Verified, stage 6.** `FamilyOrderTests` passes without a list, and `analyse.py upward` counts 0 of 9,602. The `Flight`
cycle of 30 types is gone, and the 7 left are `AiPilot`, `AiEscort`, `AiModeMachine`, `ConflictScan`, `IPilotedAircraft`,
`ManeuverExecutor` and `PursuitQuarry`. 66 types use `FlightController` instead of 81.
Two deterministic flights of 3,600 frames on the synthetic data write the same debug log before and after, timings aside.
They are 12 armed AI aircraft each on its own side with a firing player, and 6 against 6 on a patrol net with `--incoming`.
Units outside `Tier=Release`, `tier:ci` and `tier:quick` pass. The goldens and the suites that need the game data have not
run on it, and neither has a session in a headset, whose rig and markers moved.

**Goal.** B13's list is empty.

**Evidence (confidence: direction-sound).** The table under "The order inside the families".

**Approach.** Each stage merges on its own.

| Stage | Pairs | What it takes |
|---|---|---|
| 1. Small moves, landed | 17 | `CollisionLayers`, `PhysicsConstants`, `IWorldQuery` with its `RayReport` and `HaltReason` go below `Flight.Airframe`; `HudMetrics`, `ScreenSize` and `MarkerDraw` below `Flight.Hud`; `MissionMap` below `UI.Overlays` |
| 2. `UI` and `Session`, landed | 23 | `PausePreferences` alone makes 9 of the 10 from `UI.Screens` to `UI.Menu.Original`, and `WorldEffectsFactory` 4 of the 5 from `Session.Roster` to `Session.World` |
| 3. `Mech3`, landed | 22 | `AnimRuntime` makes 18, `WorldSession` 3 and `MissionSetup` 1. They stand above the other types of `Mech3` |
| 4. `Flight.Weapons`, landed | 42 | moves down, seven interfaces at the lower side and one callback. One of the 42 started in `FlightController` |
| 5. The rest of `Flight`, landed | 35 | moves down, four interfaces at the lower side and three arguments. 14 of the 35 started in `FlightController` |
| 6. `FlightController`, landed | 26 | moves up into `Flight.Rigs`, four interfaces at the lower side. Last, after C26 and C27 |

**Model recommendation.** Medium for the moves, high for stage 6.

**Verify.** `FamilyOrderTests` passes with a list shorter by the pairs named in the commit, and `tier:ci`
passes.

**⚠ Traps.** A moved type can bring its own references up with it. Count again after each move with
`python analysis/code-structure/analyse.py upward`.

# Wave C, god classes

## C21 ☑ Extract the clusters that share no field

**Landed.** Five commits, one per cluster. Each type stands beside the class it came from, which builds it and
forwards the entries that others call, so no caller changed.

| Type | Out of | Takes from the class | The class, lines |
|---|---|---|---|
| `Blast` | `ProjectilePool` | the pool's node, the aircraft list | 4,636 to 4,236 |
| `AnimConditions` | `AnimRuntime` | the registry, name and range lookups, the player's position | 5,039 to 4,847 |
| `SpawnedVehicles` | `AnimRuntime` | nothing | 4,847 to 4,760 |
| `CampaignCallbackHost` | `CampaignDirector` | the roster's names, an aircraft's lookup, the launch | 2,543 to 2,443 |
| `CloudDeckDimming` | `WeatherRig` | nothing | 2,482 to 2,392 |

[ADR 0002](adr/0002-types-of-their-own-inside-animruntime.md) supersedes 0001 with the caller census it asked for.
`Blast` took the cover ray with it, so the pool keeps a ray of its own for the ground under a script's burst.

**Verified.** A temporary suite per step drove the old and the new code in both trees with the same stand-ins and
compared what they wrote: 1,713 lines for the blast, 702 for the conditions and the spawned rigs, 903 for the callback
host and the deck. All are the same. `Tier!=Release` and `tier:ci` pass on each commit. Open until the complete gate
runs on a machine with the game's files: the goldens for the blast and the deck, and the suites over built missions,
`campaign-launch-hook` and `campaign-wingman-removal` among them.

**Original item (kept for reference).**

**Goal.** Five clusters are types of their own, and their classes only hold and call them.

**Evidence (confidence: direction-sound).** From "Clusters that separate from their class": blast damage
out of `ProjectilePool` (244 lines), conditions (129) and vehicle parts (75) out of `AnimRuntime`, the
callback host (84) out of `CampaignDirector`, cloud deck dimming (62) out of `WeatherRig`. None of their
fields is used by the rest of the class.

**Approach.** One commit per cluster: move the fields and the methods into a type beside the class, pass
in what the methods read from it. `AnimRuntime` stays the only entry point for its callers, and the two types
out of it are internal to `Mech3.Anim`. They come with an ADR that supersedes
[ADR 0001](adr/0001-dispatch-axis-families-for-animruntime.md), which declined a split on the mode axis and asks
for a fresh caller census before it is reopened. The census: 69 types use 147 members of `AnimRuntime`;
77 name it, 66 of them outside `Mech3`. `WorldSession` uses 34 members, `WorldEffectsFactory` 26, `Probes` 16,
`CrashRigBuild` 15, `CutsceneController` 13 and `DestructibleDamage` 12. 82 members have one user.
`analyse.py users AnimRuntime` prints the list.

**Model recommendation.** Medium.

**Verify.** The suites of the class, `tier:ci`, and the goldens for the blast damage and the cloud deck.

**⚠ Traps.** The clusters were computed from field use. Methods they call on the class, and the order of
the calls within a simulation step, are not in that count.

## C22 ☑ Extract the clusters that share one to three fields

**Landed.** Seventeen commits, one per cluster, eighteen types. Each stands beside the class it came from, which builds
it and forwards the entries that others call. `ShaderText` is the exception: the 48 files that read shared shader text
name it now.

| Type | Out of | Takes from the class | The class, lines |
|---|---|---|---|
| `FlyoutAnims` | `ProjectilePool` | the pool's node, the anim program, the textures, the wind, sound and effect calls | 4,236 to 3,717 |
| `ShotLights` | `ProjectilePool` | the pool's node, its random stream, the players' positions | 3,717 to 3,379 |
| `ChokerClouds` | `ProjectilePool` | the aircraft list, the engine-dead bounds | 3,379 to 3,318 |
| `GunCasings` | `ProjectilePool` | the gamez, its scene builder, the anim program, the random stream | 3,318 to 3,130 |
| `ImpactModels` | `ProjectilePool` | the gamez, its scene builder, the textures | 3,130 to 2,874 |
| `TracerStreaks`, `BandedPool` | `ProjectilePool` | the pool's node, the textures, the cameras, the cloud band | 2,874 to 2,543 |
| `CampaignFieldLoss` | `CampaignDirector` | the human field, the objectives, the spectate call | 2,443 to 2,317 |
| `ShaderText` | `SceneBuilder` | nothing | 3,642 to 3,512 |
| `SceneShaders` | `SceneBuilder` | the arms and the tint | 3,512 to 2,699 |
| `MeshColliders` | `SceneBuilder` | the gamez, a mesh's pivot | 2,699 to 2,497 |
| `FogVolumeBody` | `WeatherRig` | the world's root, the volumes, their zone's fog | 2,408 to 2,269 |
| `ObjectiveTrace` | `CampaignDirector` | the script; the graph, the runtime and the player's aircraft per step | 2,317 to 2,257 |
| `RosterObjectiveMarkers` | `CampaignDirector` | the script, the live roster, the graph | 2,257 to 2,179 |
| `CampaignSeatStrip` | `OriginalShell` | the network session, the seat count, the focused seat | 3,031 to 2,885 |
| `AirframeSwaps` | `GameSession` | the roster, the wire, the cockpit pass's replacement | 4,286 to 4,192 |
| `GameDataBinding` | `Launcher` | the paths, the launch's spec, a chapter's textures | 2,844 to 2,793 |
| `GameFileScreen` | `Launcher` | the binding of a pick, the quit, the way into the menu | 2,793 to 2,699 |

`ProjectilePool` lost 1,693 lines here, `SceneBuilder` 1,145, `CampaignDirector` 265, `OriginalShell` 146,
`Launcher` 145, `WeatherRig` 139 and `GameSession` 94. `GunCasings`, `ImpactModels`, `ObjectiveTrace`,
`RosterObjectiveMarkers` and `FogVolumeBody` were not in the table. `ShaderText` and `SceneShaders` come out of the
material caches, whose cached materials stay in the builder.

**What stays.** The table counts the fields a cluster shares. It leaves out the methods and properties a cluster calls
on its class. With those counted, most of what these clusters read is used by the rest of the class too, so a type of
their own would take most of the class with it or read it back member by member:

| Class | Cluster | Lines | Members of the class it reads | Of them used by the rest too |
|---|---|---|---|---|
| `AnimRuntime` | Target resolution, what is left beside its resolver type | 84 | 8 | 8 |
| `AnimRuntime` | Effect copies and their lifetimes | 142 | 17 | 15 |
| `AnimRuntime` | Mission triggers and hook seeds | 149 | 22 | 13 |
| `SceneBuilder` | Replacement art | 203 | 25 | 20 |
| `CampaignDirector` | Roster build | 230 | 16 | 15 |
| `WeatherRig` | Lightning | 154 | 41 | 26 |
| `WeatherRig` | Zone changes | 139 | 34 | 27 |
| `CareerDirector` | Relaunch and wire words | 150 | 31 | 24 |
| `CareerDirector` | Guests' start | 64 | 11 | 8 |
| `Launcher` | XR start and options | 85 | 10 | 7 |
| `OriginalShell` | Credits and dialogs | 34 | 16 | 12 |

The roster build is one long sequence and belongs with C23. The dialogs of `OriginalShell` set the shell's own focus.
`OriginalShell`'s remembered network details are 40 lines over 4 fields, too small for a type. The blend base of
`AnimRuntime`'s hook seeds stays by [ADR 0002](adr/0002-types-of-their-own-inside-animruntime.md).

**Verified.** Sixteen of the cuts ran old and new code in both trees under a temporary suite and compared what it
wrote: 12,099 lines for the pool, 34,773 shader texts, 1,837 collision bodies, 731 lines for the airframe swaps and
2,311 for the game-file screen, among others. The seat strip compared the strips that eight menu suites composed. All
are the same. `Tier!=Release`, `tier:ci` and `tier:quick` pass on each commit.

**Open** until the complete gate runs on a machine with the game's files: the goldens for the pool, the shaders and the
fog volumes, and the suites over full sessions, `campaign-swap-cockpit-pass`, `net-swap-rewire`, `career-relaunch`,
`campaign-player-death` and `campaign-coop-death` among them.

**Original item (kept for reference).**

**Goal.** The same for the clusters with one to three shared fields in the table.

**Evidence (confidence: direction-sound).** The largest are target resolution in `AnimRuntime` (510 lines,
3 shared), flyout animation in `ProjectilePool` (376, 3), the roster build in `CampaignDirector` (339, 3),
the relaunch in `CareerDirector` (242, 2), and lights and muzzle flashes in `ProjectilePool` (234, 2).

**Approach.** As C21, with the shared fields passed in or owned by the new type and read back through it.

**Model recommendation.** High for `AnimRuntime`'s target resolution, medium for the others.

**Verify.** As C21.

## C23 ☑ Cut the long build methods into named steps

**Landed.** Four commits, one per method. Each method is a list of calls, in the order its code had. A step is a method
of the same class and takes the context, so no order moved to another file.

| Method | Lines before | Lines now | Steps | Longest step, lines | Context |
|---|---|---|---|---|---|
| `GameSession.StartSession` | 448 | 77 | 17 | `HostCutscenes`, 51 | `BuildState` |
| `GameSession.BuildFlightRigs` | 770 | 34 | 30 | `BuildActors`, 65 | `BuildState`, `FlightBuild` |
| `HumanFlightAdapter.Assemble` | 494 | 25 | 19 | `BindController`, 74 | `SeatAssembly` |
| `Launcher._Ready` | 787 | 83 | 35 | `RunsDataProbe`, 65 | `LaunchRoots` |

Two types came out on the way: `AirframeStats` with a flight's numbers per airframe, and `ShaderGlobals` with the
registration of the global shader parameters. The classes grew by the steps' signatures: `GameSession` 4,192 to 4,405,
`HumanFlightAdapter` 1,018 to 1,147 and `Launcher` 2,699 to 2,833.

A step of `Launcher._Ready` that can end the launch answers true for it, and carries a name in the third person
(`PacksTextures`, `RefusesToRun`). A step whose closure outlives the build reads the context into locals first, so
nothing keeps a context alive after the build.

**What stays.** `GameSession.BuildWorldStage` (307 lines) and the roster build of `CampaignDirector` (230) are sequences
too and are not among the four. The other methods over 150 lines are under "Methods of 150 lines and more".

**Verified.** A check over the syntax trees puts the steps back into each method and compares it with the old one token
by token, 15,700 tokens in all; each commit names the few places that differ. Nineteen headless starts of the old and
the new launcher give the same exit codes and log lines, eleven of them launches that end early. `Tier!=Release`,
`tier:ci` and `tier:quick` pass on each commit.

**Open** until the complete gate runs on a machine with the game's files: the goldens and every suite over a full
session, since each session start runs through the four methods, and one start in a headset.

**Original item (kept for reference).**

**Goal.** `Launcher._Ready` (787 lines), `GameSession.BuildFlightRigs` (770), `GameSession.StartSession`
(448) and `HumanFlightAdapter.Assemble` (495) read as a list of named steps over one context object.

**Evidence (confidence: direction-sound).** Their lengths and complexities are under "Methods of 150 lines
and more". They are sequences, so what couples their parts is the local variables. `GameSession` uses 293
types and `Launcher` 247, mostly through these methods.

**Approach.** One record per method for what the steps hand on; `BuildFlightRigs` already takes a
`BuildState`. Move the locals into it, then cut at the places where the comments already start a new
subject. The order of the steps does not change.

**Model recommendation.** High. The order carries behaviour that only a comment names, if anything does.

**Verify.** `tier:ci`, `tier:quick`, and the complete gate with the goldens, since the start of every
session runs through them.

## C24 ☑ Take the presence out of `FlightController`

**Landed.** `AircraftPresence` holds the model and the physics body and writes what the engine keeps as state: the
airframe drawn, the body on the aircraft collision layer, and the world-positioned loops stopped. `FlightController`
wrote these in five places. It builds the type and forwards `PlaneModel`, `Body` and `Shootable`, so no caller
changed. `Inert`, `Parked` and `Rule` were forwards to `AircraftLifecycle` and stay so. `FlightController` 4,265 to
4,221 lines.

**Verified.** A temporary suite took four aircraft through 30 steps each in the old and the new code and compared the
flags, the visibility, the layer, the calls to the voices and the events: 421 lines, all the same. Its aircraft carry
no turrets, so the stop of a turret's voice is moved unchanged and not compared. `Tier!=Release`, `tier:ci` and
`tier:quick` pass. The goldens and the determinism suites are open until the complete gate runs on a machine with the
game's files.

**Decided after it.** With the figures of `analyse.py clusters FlightController` after this cut, the firing leaves the
class (C26) and so does the intake of hits (C27). `Crash` and `Destroy` stay. The whole cluster of damage and crash
reads 30 members that the rest uses too, since a death touches the lifecycle, the camera, the propellers, the weapons
and the wreck.

**Original item (kept for reference).**

**Goal.** The presence of `FlightController` (4,265 lines, 146 fields) is a type of its own: `Inert`,
`ApplyPresence`, `Parked`, `Rule`, `StopPositionalLoops` and the members around them.

**Evidence (confidence: direction-sound).** The cluster has 62 lines and shares one field, `_lifecycle`.
`FlightController` uses 176 types and 86 use it, more than any other pair of figures in the code.

**Approach.** As C22. Its other two clusters are not part of this item: weapon handling (246 lines, 9 shared
fields) and damage and crash (543 lines, 13 shared). Once C21 to C23 have landed, run
`analyse.py clusters FlightController` again and put the two to the user with the figures of that day. The
question is then which side owns each shared field, and B14's last stage waits for the answer.

**Model recommendation.** High.

**Verify.** The complete gate with the goldens, and the determinism suites.

## C25 ☑ Cap type and method sizes at today's values

**Landed.** `scripts/CheckSizeCaps.ps1` is a check of the content gate, and `scripts/SizeCaps.txt` holds 209
rows: 70 types and 139 methods. A type or method over its row blocks, and so does one that reaches the limit
without a row. A row that is raised or new needs a `Size-Cap:` line with the reason, in the commit's message or
in an earlier commit of the branch. `-Update` sets the rows to the sizes the tree has and prints the line to
complete. A row for something that is gone or under the limit has to go.

The exemptions are two. Lines inside a string that spans several do not count, so shader text is free; this is
why there are 209 rows and not 71 and 146. A row of `-` marks a data table: `SyntheticZrdr` with `Sounds`,
`Vehicle` and `Weapons`, `SyntheticEffects.Anims` and `DefaultBindings.BuildFlight`. Rows carry no namespace, so
a move between namespaces (B14, D31) leaves them alone.

A cap does not fall by itself. C21 to C24 and D32 run `-Update` in the commit that shortens a type, or the type
may grow back without a reason.

**Verified.** The sizes come from the text, without a build. They equal Roslyn's for all 2,252 types and all
18,804 methods, with the string lines taken out of both. 24 new rows in the gate's self-test hold the four
cases below, both exemptions, the form of the line, a branch against its base and a commit end to end; 140 of
140 pass. On the tree, one line added to `GameSession.StartSession` blocks both the method and the type. The
check takes 2.5 s of a gate of about 20 s. It compiles as C# 5, which Windows PowerShell needs, but has run under
PowerShell 7 only. No game code changed, so no unit or engine suite ran.

**Original item (kept for reference).**

**Goal.** No type and no method on the lists above grows, and no new one joins them.

**Evidence (confidence: direction-sound).** 71 types over 1,000 lines and 146 methods of 100 lines or more.
Five of the largest types are also among the most often changed files since October.

**Approach.** A check in the content gate with today's values as the caps, in one file. It follows
`scripts/CheckCommentCaps.ps1` and is called from `CheckCommitContent.ps1`, so that every harness gets it. A
commit may lower a cap freely. One that raises a cap or adds a row needs a `Size-Cap: <type or method>: <why>`
line in its message. `CheckWaiver.ps1` reads such lines out of a message file, and
`GoldenBaseCore.ps1` reads `Goldens:` lines out of the commits since the base.

**Verify.** The gate's own self-test: a type that grows with and without a `Size-Cap:` line, one that shrinks,
and a new type over the limit.

**⚠ Traps.** Shader sources and data tables are long on purpose, so the check needs an exemption for them.

## C26 ☑ Take the firing out of `FlightController`

**Landed.** `AircraftFiring` builds the fire control over a loadout and takes each step's `FireOutcome` to the muzzles,
the pylons, the smoke screens, the voices and the pad. It owns the firable guns, the aim slots, the first-shot log
flags and the gun-loop flag. `IGunnerAim`, which `AiGunner` implements, and the step's `FiringContext` bring in the
AI's aim, so the airframe names no further type of `Flight.Ai`. `FlightController` 4,221 to 3,937 lines.
`ApplyFireOutcome` and `_Ready` left the list of long methods.

**Verified.** A temporary suite flew a person's and an AI's armed aircraft in the old and the new code and compared
every round, voice call, log line and ammo count: 4,148 lines, all the same. Its aircraft has one gun group, so a
switch of groups is not compared, nor is a structure, a turret or a surface vehicle as the assist's target.
`tier:ci` and `tier:quick` pass, and `Tier!=Release` passed on its second run. In the first,
`ScreenKeyboardTests.LeavingTheFieldLowersIt` failed. That test records through the static `ScreenKeyboard.Shell` and
runs in parallel with the menu tests, whose calls can land in its list. The goldens and the determinism suites are
open until the complete gate runs on a machine with the game's files.

**Original item (kept for reference).**

**Goal.** What performs a step of `FireControl` is a type of its own: `ApplyFireOutcome`, `AssistedGunDirection`,
`StopGunLoop`, `ReportWeaponFired` and `PlaneFramed`.

**Evidence (confidence: direction-sound).** 172 lines in 5 members, entered from 3 others. Seven members of the class
serve only it. It shares `_firableGuns`, `_aimSlots`, `_gunLoggedFirst` and `_gunLoopOn` with the rest.

**Approach.** As C22. The type owns those four fields, and `FlightController` asks it for the selected gun, the tick
of the aim slots and the gun loop. The AI rocketeer's launch direction comes in as an argument, because
`Flight.Airframe` may not name `Flight.Ai` and the list of exceptions only shrinks.

**Model recommendation.** High.

**Verify.** The recorded rounds of a scripted flight in the old and the new code, then the complete gate with the
goldens and the determinism suites.

**⚠ Traps.** The aim assist draws from its own random numbers, so the order of the draws is part of the behaviour.

## C27 ☑ Take the intake of hits out of `FlightController`

**Landed.** `AircraftHits` runs a round, a ram's struck half and a mirrored ledger through one aircraft: the spend, its
stages, the shake, the incoming-fire shield and the glass. It owns the damage ledger, the no-damage flag, the
warning-shot count and the canopy holes. It answers a round with a `SpentHit`, and `FlightController` runs `Destroy`,
raises `DamageApplied` and tells the AI machine. `Damage` and `NoDamage` are forwards, so no caller changed.
`FlightController` 3,937 to 3,713 lines.

**Verified.** A temporary suite sent rounds, rams, a mirrored ledger and grazes at a person's and an AI's aircraft in
the old and the new code: 7,578 lines, all the same. They hold the pools of every zone, the damage stages, the dial's
blink, the shake, the pad, the voices, the glass, the attackers, the log and the events. A planted mistake changed 913
of them. The Dogfight rule, a seat without the shield, is moved unchanged and not compared. `Tier!=Release`, `tier:ci`
and `tier:quick` pass. The goldens and the determinism suites are open until the complete gate runs on a machine with
the game's files.

**Original item (kept for reference).**

**Goal.** What a round, a ram or a remote copy's ledger does to the aircraft is a type of its own: `TakeProjectileHit`,
`TakeCollisionHit`, `ShowRemoteDamage`, `SpendDamage`, the cannon-hit cues, the shake and the canopy holes.

**Evidence (confidence: direction-sound).** 231 lines in 11 members, entered from 3 others. Five members of the class
serve only it, and it reads 20 that the rest uses too.

**Approach.** As C22. The type owns the canopy holes and the warning-shot count. It reports a kill to
`FlightController`, which keeps `Crash` and `Destroy`. The AI machine hears of the damage through the class, for the
reason C26 gives.

**Model recommendation.** High.

**Verify.** The recorded hits of a scripted aircraft in the old and the new code, then the complete gate with the
goldens and the determinism suites.

**⚠ Traps.** A hit has a fixed order: the crash rig, the attacker's record, the absorbed round, the shake, the rumble,
the spend, the kill, the event.

# Wave D, organisation

## D31 ☑ Split `Mech3`, one part at a time

**Goal.** The file readers, the animation, the painting, the generated world and the scene are namespaces of
their own.

**Landed.** Eight namespaces, and nothing in them names a type above it. `FamilyOrderTests` holds the order without an
exception.

| Namespace | Files | Types | Lines | Types outside that use it |
|---|---|---|---|---|
| `Mech3.Files` | 54 | 125 | 15,394 | 377 |
| `Mech3.Paint` | 40 | 72 | 10,570 | 93 |
| `Mech3` | 19 | 26 | 3,753 | 209 |
| `Mech3.Vegetation` | 16 | 28 | 5,755 | 29 |
| `Mech3.City` | 5 | 5 | 3,446 | 13 |
| `Mech3.Generated` | 33 | 35 | 26,105 | 68 |
| `Mech3.Scene` | 33 | 38 | 16,613 | 101 |
| `Mech3.Anim` | 35 | 45 | 12,464 | 77 |

- `Mech3.Files`: the readers of the game's files, and what they hold. Three references pointed up. `IsFogVolumeNode` went
  to `FogVolumeSpec`, and `SceneBuilder.ClassifySurface` is `SurfaceClass.Of`. Six of the files came with the painting,
  which reads them: `HdModelMeshes`, `ModAirframes`, `PlaneRig`, and the rules for what the name of an aircraft's node
  means (`AirframeParts`, `ControlSurfaces`, `PropParts`).
- `Mech3.Paint`: the painting of a plane, with `AirframeLivery`. `PaintModels` builds a plane to read its `PaintModel`,
  so it stays beside `PlaneBuilder`. A plane mod's paint is given to `AirframeLivery.Bring` after its graft, which no
  longer carries it.
- `Mech3.Anim`: the interpreter (`SequenceRunner`, `AnimInstance`, `ISequenceHost`, `EventDispatch`),
  `LandingApproaches`, `EffectCycles` and `ScriptedPath` joined the runtime. No cut was needed.
- `Mech3.Vegetation` and `Mech3.City` are namespaces of their own and not a part of the generated world. They stand on
  the chapters' own ground too, and only six references tied them to it. The city reads the vegetation and is not read
  by it.
- `Mech3` itself keeps what every part above reads: the keys on a built node, the shader text and its twins, the
  destructibles, the music and the radio.

The generated world and the scene named each other in 31 places, mostly for small things that belong to neither. These
stand below both:

| Type | What it took |
|---|---|
| `Mech3.Files.WorldParts` | what a world node or texture is, out of `WorldBuilder` and `SceneBuilder` |
| `Mech3.Files.SurfaceClass` | the names of the open sea's sheet and of the surf ring, out of `SceneBuilder` |
| `Mech3.Files.ILaidGround` | what the vegetation asks a generated ground; the slot `GameZ.LaidGround` is of this type |
| `Mech3.BuiltNode` | the other meta keys of a built node and its collider, out of `SceneBuilder` |
| `Mech3.DrawOrder` | the render priorities and the slab the blended materials follow, out of `SceneBuilder` |
| `Mech3.PackedPictures` | the reading of CSVM's own pictures, out of `GeneratedWorld` and `TexturePack` |
| `Mech3.Vegetation.UvTriangle`, `VegetationShaderText`, `ICardKind` | the stamper's triangle, the shared shader lines and a card kind, out of `ClutterBuilder` |

`GeneratedStones` takes its drawn meshes from the caller. `WorldPartitionGrid.DefaultBlockCells` and
`EffectsLevel.RangeEnd` came out of `MapEdgeExtender` and `ClutterInstances`.

The largest cycle of `Mech3` went from 73 types to 64 with the first parts and to 28 with the last, all of it in the
generated world. The painting's went from 33 to 25.

**Verified.** The unit tests, `tier:ci` and `tier:quick` pass for each part. The goldens and the suites that read the
game's files run in the landing gate.

**Original item (kept for reference).**

**Approach.** Each part is a merge of its own: cut its upward references, move the files and the namespace, add the
namespace to B13's order.

**Model recommendation.** High for the cuts, medium for the moves.

**Verify.** B13's test with the new namespaces in its order, `tier:ci`, and the goldens, which a pure move leaves
unchanged.

**⚠ Traps.**
- A type that reads wrong in its part stays where it makes sense, and its reference is cut instead.
- A comment whose qualified name changes counts as edited, so the commit hook holds it to the sentence cap.

## D32 ☑ Leave `Testing` out of the players' build

**Landed.** `CSVM_SHIP=1` in the environment of an export leaves `src/Testing/**` out, and `--run-tests` then
says that the build holds no suites and exits 2. `Invoke-PresetExport` and `macos-release.yml` set it, and both
refuse a `CSVM.dll` that names `CSVM.Testing`. `ExportRelease.ps1 -Linux` packs a second tarball of the same
commit with the suites in it, `CSVM-v<version>-linux-x64-tests.tar.gz`. `LinuxRelease.ps1` runs the payload,
copy and start stages on the players' tarball and the suites on the second one. `PublishRelease.ps1` uploads
the players' archives alone. The checks workflow compiles the players' build on Linux, and `FamilyOrderTests`
allows the reference into `Testing` to `ProbeRunner` alone.

Only the Linux archive is made twice. No release check runs the suites on the Windows or the macOS archive, so
a second export there would have no reader.

**Verified.** On Linux, with Godot's own 4.7 export template: `CSVM.dll` is 21.3 MB with the suites and 13.8 MB
without. Exports in the order players', tests, players', with no clean between them, each got their own
assembly. The players' export starts, builds a session on the synthetic data and refuses `--run-tests`.
With stand-ins for `wsl.exe` and the install, `LinuxRelease.ps1` failed its start stage on a world that does not
load, passed it on the log of a healthy session, and refused the tests archive as the players' one. The export
with tests and the normal build register the same 890 suites. `net-coop-faction-repaint` read a file of the
checkout, which no export has, and now reads it through `res://`.

Units `Tier!=Release` 10,558 passed and 417 skipped for want of game data; `tier:ci` 191 of 191; `tier:quick` 7
passed and 6 skipped. The goldens, the game-data suites and the complete gate did not run.

`PublishRelease.ps1 -DryRun` on Windows with WSL and the original game, at `4368a297c`: the payload, copy and
start stages pass, a healthy C1 prints no `ERROR [` line, the macOS workflow passes, and the Windows zip starts,
loads C1 and refuses `--run-tests`. The engine stage failed on two findings, neither from leaving `Testing` out:

- `career-air-race` expected a chart over a generated world, which needs a renderer or a filled map cache. A
  headless run now lays that map from blank tiles (`BlankMapTiles`).
- 215 engine error lines from the paint editor's popups. Godot's release template prints them for any popup
  opened twice (godotengine/godot#87626, fixed for 4.8). `releaseEngineErrors` in
  `analysis/headless-limits.json` lists them, and only `LinuxRelease.ps1` reads that map.

The same dry run at `6ba3f8b9a`, which holds both fixes, ends with exit 0: the payload, copy, start and engine stages
pass, the engine stage with 861 suites and no failure, and the macOS workflow passes.

**Goal.** The build that players download holds no test code, and the release gate still runs every suite.

**Evidence (confidence: direction-sound).** `Testing` has about 186,000 lines and is compiled into the game.
A trial build without it compiles, and `CSVM.dll` of the `ExportRelease` configuration falls from 21.3 to
13.8 MB. It was compiled only, not exported and not started. No type under `src/Testing` derives from a Godot
type and no scene names one. The only reference into it is `Tooling/ProbeRunner.cs:248` to `:273`.

**Original approach (kept for reference).** The environment variable `CSVM_SHIP=1`, which MSBuild reads as a property, removes
`src/Testing/**` from the compile and defines a symbol. `#if` on that symbol guards the block in `ProbeRunner`,
and in the players' build `--run-tests` prints that the build has no suites and exits non-zero.
`ExportRelease.ps1` (`Invoke-PresetExport`) and `.github/workflows/macos-release.yml` make both exports of one
commit. `sandbox/LinuxRelease.ps1` runs the suites on the export with tests, and the payload check, the copy
check and a new start check on the players' export. `PublishRelease.ps1` uploads the players' export alone.

**Model recommendation.** High for the release scripts, medium for the rest.

**Verify.** `--run-tests` finds the same suites in the export with tests. The players' export starts, answers
`--run-tests` as above and holds no `CSVM.Testing` type. One complete release run without the upload.

**⚠ Traps.**
- The suites never run in the archive that players get. The two exports must come from one commit and differ in
  this one property, and the start check has to load a world, not only the menu.
- An export that reused the last build's output would put the first archive's assembly into the second. It does
  not, and `Assert-ExportSuites` reads each exported assembly to keep it so.

## D33 ☑ Narrow the readers of `SessionSpec` and group `CareerTunes`

**Landed.** Twelve of the 13 readers take the parts of `SessionSpec` they read, and `Det` as a plain flag.
`CampaignDirector` is unchanged: `ResolveSpec` and `ResolveSeatedPlane` take the whole spec because they return a
changed one, and nothing else in it names the type. `CareerCoop.GuestSpec` keeps the spec for the same reason.

`CareerTunes` holds six records, read as `tunes.Heat.X`, and goes from 1,694 to 317 lines:

| Record | Values | Property |
|---|---|---|
| `ContractTunes` | 117 | `Contracts` |
| `SortieTunes` | 61 | `Sortie` |
| `CrewTunes` | 60 | `Crew` |
| `MarketTunes` | 56 | `Market` |
| `HeatTunes` | 53 | `Heat` |
| `TravelTunes` | 30 | `Travel` |

59 values stay on `CareerTunes`, because several groups or only a small reader read them. A helper such as `WageFor`
stands with the values it reads. Two readers changed groups from the table below: `Articles`, how the crew is paid,
counts to the crew, and `Notoriety`, the gang's heat, to the heat. A type that reads tunes still takes the whole
`CareerTunes`. The group's name at each read shows which part it depends on.

**Verified.** A temporary unit listed every value and every helper's result of `Default`, `Quiet` and both with each
option set: 16,164 lines, the same before the first group and after each. With one cost left out of `For` on purpose, it
differed. `Tier!=Release`, `tier:ci` and `tier:quick` pass on every commit, and 86 more suites give the results they
gave before. The goldens and the career
suites that need the game's files are open until the complete gate runs on a machine that has them.

**Original item (kept for reference).**

**Goal.** A reader of one group of settings does not depend on all of them.

**Evidence (confidence: direction-sound).** Since B11, `SessionSpec` stands in a cycle with its own nine parts and
in none with its readers, so narrowing them shortens no cycle. 13 of its readers use one or two of its parts:

| Reader | Parts |
|---|---|
| `Opposition`, `Site`, `CareerCoop` | `World` |
| `GltfExporter` | `Probes` |
| `SessionVoices`, `SeatFields` | `Aircraft`, `Match` |
| `GangFlight` | `Probes`, `World` |
| `CareerDirector` | `Det`, `World` |
| `CampaignDirector` | `Aircraft`, `World` |
| `WeatherRig` | `Look`, `World` |
| `VersusDirector` | `Kind`, `Match` |
| `BasePaths`, `ModdingFolder` | `Det`, `Host` |

`CareerTunes` has 436 values. 415 are read, 329 of them by one type and 65 by two. By reader they fall into six
groups, and 64 are shared between groups or belong to a small reader such as `CareerState` (14):

| Group | Values | Read by |
|---|---|---|
| `Contracts` | 110 | `MissionGenerator`, `ContractModifiers`, `Jobs`, `ContractBoard`, `UniqueContracts`, `CareerBriefing`, `Negotiation`, `Deal` |
| `Sortie` | 58 | `Opposition`, `CareerDirector`, `GangFlight`, `GroundPlacer`, `Site`, `Pickup`, `CareerSorties`, `Mooring`, `CrateHook`, `Traffic`, `Train` |
| `Market` | 56 | `Market`, `Broker`, `PortShelf`, `Articles`, `Cargo`, `Workshop`, `Spoils`, `SalvageItem`, `GoodsRoom` |
| `Heat` | 50 | `Heat`, `Rivals`, `Factions`, `Standing`, `Legends` |
| `Crew` | 47 | `Hands`, `CrewMember`, `RecruitPool`, `PilotTraits`, `CareerCrewContent`, `Notoriety` |
| `Travel` | 30 | `Zeppelin`, `CareerTravel`, `Voyage`, `CareerZeppelinContent`, `CareerEvents` |

**Approach.** Two changes that land separately.
- `SessionSpec`: the 13 readers take the parts they read. `CampaignDirector` and `CareerCoop` also call
  `With...` and `From...` members of the whole spec, so those calls move to their callers or keep the spec as
  an argument of that one method.
- `CareerTunes`: six nested records (`ContractTunes` and so on), read as `tunes.Heat.X`. A shared value stays on
  `CareerTunes`. A test that changes one writes `tunes with { Heat = tunes.Heat with { X = 1 } }`. One group per
  commit.

**Model recommendation.** Medium.

**Verify.** `dotnet build` finds every reader. A unit written first lists every value of `CareerTunes.Default` and
of `For` with each option, and reads the same after each group. Then the career units and suites.

**⚠ Traps.**
- `CareerTunes.For` scales the costs it holds and folds the Killed odds into BadlyHurt, so it has to reach into
  the groups. A value it misses stays unscaled without an error.
- About 105 places build a tunes object with `with` or `new`, and 92 files in `CSVM.Tests` name the type.
- Neither half shortens a cycle. The gain is that a reader shows which settings it depends on.
