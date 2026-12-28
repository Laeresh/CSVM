# Code structure and allocations

**ACTIVE PLAN** (written 2026-12-27). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan holds the result of a code audit with three subjects: god classes, circular dependencies and
unnecessary memory allocations. It delivers the changes the audit recommends, and it is the record of
the audit's figures, because the analysers that produced them were throwaway programs that are not in
the repo. The audit read commit `6beb7d2`; every path is relative to `CSVM/src/` and every line number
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

## Decisions (2026-12-27)

The user asked that old decisions not weigh too heavily, or that they be put forward for confirmation
again. Rows 1 and 2 are settled. Rows 3 to 7 are open, and the items that need them say so.

| # | Question | Decision |
|---|---|---|
| 1 | Are the five prototype allocation changes taken over? | **Yes**, landed as A1 |
| 2 | Is a moving logbook composed anew every frame? | **No**, the standing board and the moving pictures are separated (A2) |
| 3 | Does `AnimRuntime` stay one facade, split only on the event-kind axis ([ADR 0001](adr/0001-dispatch-axis-families-for-animruntime.md))? | <TODO: the user's call.> The audit recommends **no**: the condition evaluation, the vehicle parts and the target resolution separate cleanly on another axis (C21, C22) |
| 4 | Does the order rule bind families only (`CSVM.Tests/FamilyOrderTests.cs`)? | <TODO: the user's call.> The audit recommends **no**: extend it to namespaces with a list of exceptions that may only shrink (B13) |
| 5 | Does everything stay in one assembly? | <TODO: the user's call.> The audit recommends **no**, starting with `Testing` (D32) |
| 6 | May `Tooling` read `Testing`? | <TODO: the user's call.> The audit recommends **no**, once `Testing` stands on its own (D32) |
| 7 | Are the net messages listed by hand? | <TODO: the user's call.> The audit recommends **yes, keep it**. The cycle of 87 types it makes is harmless |

## ⚠ Read this before implementing anything

| # | The wrong claim | How it died |
|---|---|---|
| 1 | A green `FamilyOrderTests` means that no family reads upward | The test reads IL, where a `const` is already inlined, as its header says. Reading the source finds five upward reads (B11) |
| 2 | The five prototype changes also cure the collector's pauses on the career chart | The prototype lowered the chart from 27.0 to 16.2 MB/s and the pauses stayed between 5 and 10 ms/s. They come from composing the board every frame (A2) |
| 3 | A cache in `MapSheets` is safe for the pins' hit boxes | The unit suites run in parallel, and an unguarded dictionary there is a race. The cache is a `Lazy` in `CareerChartPage`, beside `Walks` |
| 4 | Allocations can be measured on the normal build | The Debug DLL is not optimised and allocates differently. Build with `--no-incremental -p:Optimize=true` first |
| 5 | A headless run shows what an idle menu costs a player | Headless renders at 64x64 (`render=64x64` in the log). Every `BoardLine.Marquee` caption overflows its box at that size and scrolls, so its text is drawn each frame, and `DrawMarquee` makes finalisable objects. At 1280x720 none of the career chart's captions scrolls. Measure a menu in a window (Xvfb will do), and compare per frame |

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code** | A1, A2, B11, B12 | Confirm the trace, then implement. |
| **Direction sound, magnitude a judgement call** | A3, A6, B13, B14, C21, C22, C23, C24, C25 | The counts are measured. The size of the gain is not. |
| **Leads only** | A4, A5, D31, D32, D33 | Budget for investigation; an item may end in a disproof. |

## What the audit measured

### How it was measured

- **Structure.** A Roslyn program over the compiled project counted lines, methods, fields and
  cyclomatic complexity per type, and the type-to-type references with their source line. It reads
  source, so it sees a `const`. Cycles are strongly connected components of that graph.
- **Cohesion.** For each large class, methods were clustered by the fields they use, leaving out the
  few fields that nearly all methods touch. "Shared fields" are the cluster's fields that methods outside
  it also use.
- **The order inside families.** A search over orderings of the namespaces for the fewest references that
  point upward. The result is a heuristic minimum, so a slightly better order may exist.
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
| `IntersectRay` results: `AircraftContactSweep` (`SweepProbes`, `CenterRayContact`), `FlightController.ProbeGroundBlow`, `ProjectilePool.SimStep` | 15 to 20% | A3 |
| HUD drawing: `HorizonGauge` (`DrawBall`, `DrawBankPointer`), `HeadingTape` (`DrawVignette`, `DrawMark`), `TargetHud` (`DrawArrow`, `EdgeLines`), `InstrumentInk.Outlined` | about 10% | A3 |
| `GroundShadowPass` (`NearestPlayerFactor`, the ground ray, a `StringName` per place) | about 6% | partly A1, rest A3 |
| `Pads.Listed` through `Input.GetConnectedJoypads`, out of `StickPump` and `MenuSeatDevices.Sync` | 3.5 to 6% | A3 |
| `ProjectilePool.TracerFloor`, enumerating `IReadOnlyList<Camera3D>` | 4.4% | A3 |
| `GunGroup.MuzzleMidpoint`, enumerating `IReadOnlyList<Node3D>` | 3.5% | A3 |
| `AiRocketeer.Solve`, enumerating `IReadOnlyList<RocketPylonView>` | 1.5 to 2.2% | A3 |
| `TextureUpload.Replace` and `Park`, out of `GroundShadowSilhouette.Raster` | about 3% | A3 |

### Clusters that separate from their class

M is methods, F is fields, "shared" the fields among them that the rest of the class also uses.

| Class | Cluster | Lines | M | F | Shared |
|---|---|---|---|---|---|
| `ProjectilePool` | Blast damage: `ApplyDamage`, `ApplyDisabling`, `GatherWorldCandidates`, `GatherAircraftCandidates`, `BlastCoverBetween`, `NearestBlastPoint`, `BlastCentre` | 244 | 10 | 13 | **0** |
| `ProjectilePool` | Lights and muzzle flashes: `EmitLight`, `FlashMuzzleLight`, `AgeLights`, `CommitAircraftFlashes`, `QueuePointFlash`, `SubmitPointFlashes` | 234 | 16 | 9 | 2 |
| `ProjectilePool` | Tangler clouds and conflict tests: `StepTanglerClouds`, `SpawnTanglerCloud`, `DeepestConflict`, `ProximityFuseTriggered` | 217 | 16 | 5 | 2 |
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

### Upward references inside the families

The order with the fewest upward references, lowest first:

`Utils` < `Bindings` < `Sticks` < `Extraction` < `Mech3` < `Mech3.Anim` < `Effects` < `Net` <
`Flight.Weapons` < `Video` < `Display` < `Flight.Camera` < `UI.Boards` < `Flight.Modes` < `Flight.Audio` <
`Flight.Airframe` < `Flight.Hangar` < `Flight.Ai` < `Session.Objectives` < `Flight.Hud` < `Spec` <
`Session.Roster` < `Session.World` < `Session.Campaign` < `UI.Hangar` < `Session.InstantAction` <
`Session.Career` < `UI.Menu` < `UI.Paint` < `UI.Campaign` < `Tooling` < `UI.Screens` < `UI.Overlays` <
`UI.Labs` < `UI.Menu.Original` < `Launch`

156 of 9,138 type references point upward in it. Without them the 23 namespaces that now form one cycle
(`Flight.*`, `Session.*`, nearly all of `UI.*`, `Spec`, `Tooling`) are layered, and so are `Extraction`,
`Mech3` and `Mech3.Anim`, which form a second one.

| From, to | Count | Types |
|---|---|---|
| `Flight.Weapons` to `Flight.Airframe` | 27 | BombRing: AircraftWeapons, CollisionLayers, FlightController; IncomingFire: AircraftWeapons, FlightController; ProjectilePool: AircraftBody, AircraftWeapons, BeeperTags<TAircraft>, CollisionLayers, CraterAsk, CraterGate, DisablingIntensity, EffectCatalogue, FlightController, PhysicsConstants; SeatTargeting: FlightController; TargetPool: FlightController, PlaneDamage, PlaneRoster; TurretController: AircraftBody, CollisionLayers, FlightController, GodotWorldQuery, IWorldQuery, PlaneStats, TurretMount, ZeppelinDamage |
| `Mech3` to `Mech3.Anim` | 22 | AnimRuntime: CutsceneFastForward, DefinitionEnds, DestructibleDamage, EmitterCensusRow, EmitterDirector, EmitterPrewarm, IAnimMotion, IEmitterFactory, Landing, LightChannel, MotionSet, NameResolver<TNode>, PoseChannel, RangeGateAuthority, SoundChannel, SpentEmitterFactory, SpinMotion, TemplateStage<TNode>; MissionSetup: NameResolver<TNode>; WorldSession: EmitterDirector, IEmitterFactory, MotionSet |
| `Flight.Airframe` to `Flight.Ai` | 17 | AircraftPresentation: AiEngineAudio, AiWeaponAudio; FlightController: AcquiringShooter, AiEngineAudio, AiGunner, AiModeMachine, AiNetFollower, AiPilot, AiRocketeer, AiWeaponAudio, AiWeaponsDrive, AiWeaponsShooter, BreakOffTurn, GunnerAcquisition, ManeuverExecutor; FlightControllerBuild: AiPilot; ZeppelinMotion: AiNetFollower |
| `Flight.Airframe` to `Flight.Hud` | 15 | AircraftContactSweep: HudMessages; AircraftPresentation: SpeedCue; DamageLab: GaugeCluster; FlightController: CanopyHoleCue, CompassTape, FirstPersonDressing, FlightHud, FlightHudState, HudLayoutEditor, HudMessages, OrderPad, OrderPadHud, SpeedCue, TargetHud, WarningShotCue |
| `Flight.Camera` to `Flight.Airframe` | 11 | CameraController: IWorldQuery; MouseCapture: MouseFlight; PlayerRig: FlightController; SeatLook: AnalogAxes, FlightModel, PlaneStats; SeatMouse: MouseFlight; StaticCameras: CollisionLayers, IWorldQuery, RayReport; XrRig: FlightController |
| `UI.Screens` to `UI.Menu.Original` | 10 | LoadBoard: OriginalWidgets; PausePreferences: OriginalArtSizes, OriginalAudioPage, OriginalGameOptionsPage, OriginalOptionsScreen, OriginalPresentation, OriginalScreen, OriginalShell, OriginalStep, PointerSeat |
| `Flight.Weapons` to `Flight.Ai` | 9 | ISurfaceVehicles: SurfaceVehicle; ProjectilePool: AiNetFollower, AiPilot, SurfaceVehicle; TargetPool: SurfaceVehicle; TurretController: AiPilot, AiTargetRanking, SurfaceVehicle, WeatherSight |
| `Flight.Audio` to `Flight.Airframe` | 6 | EngineAudioCurves: DamagedEngineTimer, FlightModel, PlaneStats, SoundCurve; EnhancedSoundTuning: SoundCurve; FlightAudio: PlaneStats |
| `Flight.Weapons` to `Flight.Hud` | 6 | FireControl: WeaponCursor; ProjectilePool: ScreenSize; PylonOrdnance: CockpitVisibility, XrCockpit; SeatTargeting: TargetHud; TargetingFrame: TargetHud |
| `Session.Roster` to `Session.World` | 5 | AiFlightAssembler: WorldEffectsFactory; CrashRigQueue: WorldEffectsFactory; FlightRoster: WorldEffectsFactory; FlightWorldBindings: SurfaceVehicleRuntime; HumanFlightAdapter: WorldEffectsFactory |
| `Flight.Modes` to `Flight.Airframe` | 3 | CourseVisuals: FlightController; PauseState: HaltReason; StartCount: PhysicsConstants |
| `Flight.Modes` to `Flight.Hud` | 3 | StuntRunHud: HudMetrics, MarkerDraw; VersusStatusLine: HudMetrics |
| `UI.Screens` to `UI.Overlays` | 3 | LoadScreens: MissionMap; PauseReadout: MissionMap; PauseScreens: MissionMap |
| `Flight.Weapons` to `Flight.Audio` | 2 | TurretController: GunVoice, GunVoiceHome |
| `Flight.Weapons` to `Flight.Modes` | 2 | TargetPool: SeatModes, StuntZone |
| `Session.Campaign` to `Session.Career` | 2 | CampaignDirector: CareerSorties, CareerTunes |
| `Session.World` to `Session.Campaign` | 2 | NetWorldLink: CampaignDirector; SurfaceVehicleRuntime: RosterSpawnPlan |
| `UI.Campaign` to `UI.Overlays` | 2 | CampaignBriefingPage: MissionMap; LegendsBriefing: MissionMap |
| `Extraction` to `Mech3` | 1 | GameFileCopy: Messages |
| `Flight.Audio` to `Flight.Hud` | 1 | FlightAudio: CanopyHoleCue |
| `Session.Objectives` to `Session.Campaign` | 1 | ObjectiveSites: CampaignDirector |
| `Session.Roster` to `Session.Campaign` | 1 | FlightRoster: CampaignProgression |
| `Session.Roster` to `Session.Career` | 1 | FlightRosterPolicy: CareerDirector |
| `Session.Roster` to `Session.InstantAction` | 1 | BotSeats: InstantActionRuntime |
| `Spec` to `Tooling` | 1 | AircraftSpec: SyntheticPlane |
| `Spec` to `UI.Menu` | 1 | MatchSpec: NetPlayFeature |
| `UI.Boards` to `UI.Screens` | 1 | BoardMenuView: ResultsBoard |

### Cycles between types

46 cycles. The eight largest have 125, 90, 87, 45, 42, 39, 16 and 13 types; without the 156 references above they
have 115, 87, 60, 45, 39, 16, 13 and 10. What the largest ones hang on:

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

71 types. Fan-out is the number of project types the type uses, fan-in the number that use it. The most
changed since October: `GameSession` 39 commits, `CareerDirector` 31, `Launcher` 31, `GeneratedWorld` 30,
`FlightController` 29, `Site` 29, `GeneratedModels` 27, `AiFlightAssembler` 26, `WeatherRig` 25,
`ZeppelinRuntime` 24, `HumanFlightAdapter` 24.

`FlightController` is the critical one: it uses 171 types and 92 use it. `OriginalShell`'s constructor
takes 22 parameters, `TurretController`'s 15.

| Type | Lines | Methods | Fields | Fan-out / fan-in | Longest method, lines |
|---|---|---|---|---|---|
| `Mech3.GeneratedWorld` | 5567 | 85 | 0 | 47 / 51 | BuildChunk 477 |
| `Mech3.AnimRuntime` | 5054 | 209 | 138 | 44 / 109 | Dispatch 423 |
| `Flight.Weapons.ProjectilePool` | 4681 | 168 | 104 | 80 / 45 | SimStep 174 |
| `Launch.GameSession` | 4286 | 90 | 107 | 293 / 5 | BuildFlightRigs 770 |
| `Flight.Airframe.FlightController` | 4266 | 154 | 146 | 171 / 92 | SimStep 383 |
| `Mech3.SceneBuilder` | 3779 | 105 | 91 | 34 / 91 | BiasShaderCode 470 |
| `Tooling.Probes` | 3062 | 48 | 0 | 47 / 2 | FlightEnvelope 312 |
| `UI.Menu.Original.OriginalShell` | 3002 | 116 | 57 | 129 / 14 | ApplyFrame 234 |
| `Launch.Launcher` | 2844 | 72 | 55 | 247 / 0 | _Ready 787 |
| `Mech3.ClutterBuilder` | 2774 | 61 | 49 | 40 / 18 | Build 173 |
| `UI.Menu.Original.OriginalLobbyScreen` | 2755 | 113 | 33 | 91 / 4 | Activate 243 |
| `UI.Menu.Original.OriginalHangarScreen` | 2650 | 98 | 21 | 61 / 5 | ComposeOpenList 117 |
| `Session.Campaign.CampaignDirector` | 2550 | 59 | 53 | 92 / 15 | BuildRoster 154 |
| `Session.World.WeatherRig` | 2514 | 94 | 60 | 45 / 11 | Tick 172 |
| `UI.Menu.Original.OriginalPresentation` | 2172 | 37 | 38 | 138 / 3 | Activate 456 |
| `Mech3.GeneratedRail` | 2119 | 68 | 13 | 8 / 15 | Plan 228 |
| `Session.World.ZeppelinRuntime` | 2115 | 92 | 23 | 43 / 23 | StepBroadside 96 |
| `Session.World.VolumetricClouds` | 2011 | 43 | 33 | 21 / 6 | MarchCode 561 |
| `UI.Menu.Original.ScenarioEditorScreen` | 1979 | 93 | 39 | 66 / 1 | BuildOrders 157 |
| `Session.Career.CareerDirector` | 1943 | 59 | 49 | 103 / 12 | Step 267 |
| `UI.Menu.Original.OriginalLogbookScreen` | 1919 | 65 | 25 | 134 / 28 | Pose 323 |
| `UI.Menu.Original.OriginalInstantActionScreen` | 1899 | 86 | 22 | 59 / 2 | ActivateInstantAction 139 |
| `Mech3.GeneratedModels` | 1886 | 62 | 14 | 20 / 22 | Step 92 |
| `Session.Career.CareerStore` | 1865 | 46 | 1 | 89 / 3 | Serialize 385 |
| `UI.Menu.Original.OriginalCampaignScreen` | 1825 | 74 | 21 | 69 / 5 | Activate 72 |
| `UI.Menu.DogfightLobby` | 1753 | 111 | 32 | 51 / 15 | SendToGuests 61 |
| `Tooling.SyntheticZrdr` | 1739 | 24 | 0 | 4 / 1 | Vehicle 646 |
| `Session.Career.CareerTunes` | 1681 | 17 | 436 | 15 / 78 | For 41 |
| `Mech3.BiomeProfile` | 1663 | 21 | 45 | 5 / 57 | Parse 89 |
| `UI.Menu.NetPlayFeature` | 1596 | 59 | 40 | 60 / 20 | StepDoor 145 |
| `Session.World.CutsceneController` | 1576 | 52 | 60 | 21 / 9 | Host 87 |
| `Session.Career.Site` | 1527 | 42 | 39 | 89 / 7 | Start 115 |
| `UI.Menu.CampaignFeature` | 1526 | 70 | 40 | 47 / 13 | ContinuePlayer 49 |
| `UI.Boards.ComposedBoardView` | 1516 | 57 | 27 | 33 / 8 | DrawText 74 |
| `Mech3.PaintDocument` | 1503 | 51 | 14 | 20 / 16 | Settle 79 |
| `UI.Labs.NodeLab` | 1498 | 52 | 32 | 14 / 1 | BuildUi 95 |
| `UI.Labs.MeshLab` | 1492 | 52 | 54 | 6 / 1 | BuildUi 92 |
| `Mech3.GeneratedLines` | 1484 | 70 | 16 | 6 / 23 | PlanRiver 99 |
| `Session.Career.MissionGenerator` | 1472 | 52 | 0 | 50 / 19 | WithSites 80 |
| `Launch.SessionNet` | 1437 | 51 | 50 | 89 / 5 | WireCombat 77 |
| `Mech3.WorldBuilder` | 1421 | 56 | 16 | 16 / 18 | Build 74 |
| `Mech3.GeneratedForest` | 1393 | 41 | 40 | 16 / 4 | BuildSurface 141 |
| `UI.Menu.HangarFeature` | 1365 | 84 | 28 | 31 / 11 | DeleteSaved 49 |
| `Mech3.MapEdgeExtender` | 1342 | 50 | 39 | 20 / 7 | AddCellClutter 102 |
| `Effects.OceanMaskRaster` | 1269 | 40 | 0 | 1 / 5 | SpraySites 111 |
| `Effects.OceanShader` | 1226 | 23 | 0 | 7 / 3 | ShaderCode 548 |
| `Extraction.MenuLayoutDecoder` | 1198 | 28 | 0 | 16 / 2 | Decode 159 |
| `Session.World.VersusDirector` | 1181 | 44 | 25 | 63 / 5 | Wire 65 |
| `UI.Labs.WeaponLab` | 1174 | 39 | 54 | 19 / 1 | BuildUi 144 |
| `Flight.Hud.TargetHud` | 1174 | 51 | 30 | 34 / 11 | WorldMarks 71 |
| `Flight.Hud.GaugeCluster` | 1156 | 44 | 43 | 13 / 8 | _Draw 85 |
| `Mech3.CityDressing` | 1152 | 29 | 12 | 12 / 4 | Slots 129 |
| `Mech3.TextureArchive` | 1149 | 50 | 25 | 15 / 61 | Build 90 |
| `Flight.Hud.FlightHud` | 1147 | 49 | 42 | 53 / 16 | Draw 51 |
| `Flight.Weapons.TurretController` | 1127 | 42 | 48 | 31 / 23 | SimStep 113 |
| `Mech3.WorldSession` | 1108 | 11 | 19 | 67 / 3 | Build 489 |
| `Net.NetLobby` | 1103 | 40 | 57 | 45 / 9 | Keep 240 |
| `Session.Objectives.ObjectiveGraph` | 1097 | 52 | 19 | 17 / 11 | ApplyTransition 60 |
| `Effects.Puffer` | 1087 | 41 | 40 | 18 / 13 | Advance 146 |
| `Flight.Camera.CameraController` | 1085 | 52 | 44 | 21 / 12 | Chase 50 |
| `Mech3.GeneratedFarms` | 1074 | 33 | 0 | 13 / 11 | LayBlock 212 |
| `UI.Menu.Original.OriginalGameOptionsPage` | 1073 | 36 | 9 | 48 / 4 | CSVM.UI.Menu.Original.IOriginalOptionsPage.Activate 57 |
| `Mech3.ForestCover` | 1060 | 59 | 24 | 13 / 6 | Clear 125 |
| `Mech3.Anim.NameResolver<TNode>` | 1056 | 39 | 32 | 2 / 2 | DropNodes 66 |
| `Session.World.WorldEffectsFactory` | 1043 | 28 | 13 | 45 / 7 | BuildWorldEffectsRuntime 78 |
| `UI.Menu.Original.CareerRefitPage` | 1034 | 51 | 14 | 55 / 2 | BuildRows 89 |
| `Session.Roster.HumanFlightAdapter` | 1019 | 19 | 16 | 112 / 2 | Assemble 495 |
| `Session.Career.Opposition` | 1010 | 44 | 24 | 82 / 4 | SpawnEnemy 143 |
| `Flight.Modes.StuntMission` | 1009 | 32 | 32 | 28 / 29 | FitLine 114 |
| `Flight.Ai.AiModeMachine` | 1009 | 33 | 49 | 7 / 16 | Update 103 |
| `Flight.Airframe.PlaneStats` | 1008 | 11 | 101 | 10 / 38 | LoadCore 520 |

### Methods of 150 lines and more

146 methods have 100 lines or more. Complexity is cyclomatic. The shader sources and the synthetic data
tables in the list are text and need no split.

| Method | Lines | Complexity | At |
|---|---|---|---|
| `Launch.Launcher._Ready` | 787 | 155 | `Launch/Launcher.cs:262` |
| `Launch.GameSession.BuildFlightRigs` | 770 | 127 | `Launch/GameSession.cs:2317` |
| `Tooling.SyntheticZrdr.Vehicle` | 646 | 1 | `Tooling/SyntheticZrdr.cs:75` |
| `Session.World.VolumetricClouds.MarchCode` | 561 | 1 | `Session/World/VolumetricClouds.cs:921` |
| `Effects.OceanShader.ShaderCode` | 548 | 8 | `Effects/OceanShader.cs:686` |
| `Flight.Airframe.PlaneStats.LoadCore` | 520 | 122 | `Flight/Airframe/PlaneStats.cs:560` |
| `Session.Roster.HumanFlightAdapter.Assemble` | 495 | 139 | `Session/Roster/HumanFlightAdapter.cs:169` |
| `Mech3.WorldSession.Build` | 489 | 116 | `Mech3/WorldSession.cs:115` |
| `Mech3.GeneratedWorld.BuildChunk` | 477 | 193 | `Mech3/GeneratedWorld.cs:1190` |
| `Mech3.SceneBuilder.BiasShaderCode` | 470 | 196 | `Mech3/SceneBuilder.cs:3053` |
| `UI.Menu.Original.OriginalPresentation.Activate` | 456 | 129 | `UI/Menu/Original/OriginalPresentation.cs:540` |
| `Launch.GameSession.StartSession` | 448 | 90 | `Launch/GameSession.cs:592` |
| `Mech3.AnimRuntime.Dispatch` | 423 | 128 | `Mech3/AnimRuntime.cs:3335` |
| `Tooling.SyntheticZrdr.Weapons` | 388 | 1 | `Tooling/SyntheticZrdr.cs:805` |
| `Session.Career.CareerStore.Serialize` | 385 | 58 | `Session/Career/CareerStore.cs:63` |
| `Flight.Airframe.FlightController.SimStep` | 383 | 79 | `Flight/Airframe/FlightController.cs:1868` |
| `UI.Menu.Original.CareerPoseAid.Pose` | 373 | 101 | `UI/Menu/Original/CareerPoseAid.cs:76` |
| `Mech3.GeneratedWorld.Grid` | 358 | 92 | `Mech3/GeneratedWorld.cs:2946` |
| `UI.Menu.Original.OriginalLogbookScreen.Pose` | 323 | 101 | `UI/Menu/Original/OriginalLogbookScreen.cs:270` |
| `Tooling.Probes.FlightEnvelope` | 312 | 16 | `Tooling/Probes.cs:1304` |
| `Launch.GameSession.BuildWorldStage` | 307 | 59 | `Launch/GameSession.cs:1921` |
| `Session.Career.CareerDirector.Step` | 267 | 94 | `Session/Career/CareerDirector.cs:1015` |
| `Video.AudioSubbandSynthesis.Transform` | 267 | 1 | `Video/AudioSubbandSynthesis.cs:143` |
| `Session.Career.CareerStore.Deserialize` | 266 | 90 | `Session/Career/CareerStore.cs:453` |
| `Mech3.GeneratedWorld.Apply` | 257 | 59 | `Mech3/GeneratedWorld.cs:301` |
| `Tooling.Probes.Damage` | 250 | 48 | `Tooling/Probes.cs:785` |
| `UI.Menu.Original.OriginalLobbyScreen.Activate` | 243 | 79 | `UI/Menu/Original/OriginalLobbyScreen.cs:756` |
| `Tooling.SyntheticZrdr.Sounds` | 243 | 1 | `Tooling/SyntheticZrdr.cs:1414` |
| `Flight.Airframe.FlightModel.Step` | 242 | 30 | `Flight/Airframe/FlightModel.cs:580` |
| `Net.NetLobby.Keep` | 240 | 59 | `Net/NetLobby.cs:685` |
| `Session.InstantAction.InstantActionDirector.BuildActors` | 239 | 31 | `Session/InstantAction/InstantActionDirector.cs:181` |
| `UI.Menu.Original.OriginalShell.ApplyFrame` | 234 | 96 | `UI/Menu/Original/OriginalShell.cs:1071` |
| `Mech3.GeneratedRail.Plan` | 228 | 46 | `Mech3/GeneratedRail.cs:617` |
| `UI.Menu.Original.OriginalPresentation.Tick` | 224 | 44 | `UI/Menu/Original/OriginalPresentation.cs:997` |
| `Session.World.VolumetricClouds.SlabShader` | 218 | 2 | `Session/World/VolumetricClouds.cs:542` |
| `Session.Roster.AiFlightAssembler.Assemble` | 213 | 34 | `Session/Roster/AiFlightAssembler.cs:107` |
| `Mech3.GeneratedFarms.LayBlock` | 212 | 83 | `Mech3/GeneratedFarms.cs:305` |
| `Flight.Airframe.FlightController._Process` | 211 | 59 | `Flight/Airframe/FlightController.cs:2266` |
| `Mech3.PaintProjection.Cover` | 205 | 60 | `Mech3/PaintProjection.cs:159` |
| `Mech3.GeneratedWater.AddRibbon` | 202 | 65 | `Mech3/GeneratedWater.cs:153` |
| `Session.Career.CareerDirector.TryCreate` | 191 | 80 | `Session/Career/CareerDirector.cs:422` |
| `Session.InstantAction.InstantActionDirector.WireEndConditions` | 183 | 46 | `Session/InstantAction/InstantActionDirector.cs:552` |
| `Mech3.SceneBuilder.BuildMesh` | 180 | 68 | `Mech3/SceneBuilder.cs:2358` |
| `Mech3.Anim.MotionRuntime.Create` | 178 | 37 | `Mech3/Anim/MotionRuntime.cs:200` |
| `Mech3.SceneBuilder.FillSubtree` | 174 | 38 | `Mech3/SceneBuilder.cs:1745` |
| `Flight.Weapons.ProjectilePool.SimStep` | 174 | 30 | `Flight/Weapons/Projectile.cs:1511` |
| `Mech3.ClutterBuilder.Build` | 173 | 44 | `Mech3/Clutter.cs:588` |
| `Flight.Weapons.ProjectilePool.Spawn` | 173 | 41 | `Flight/Weapons/Projectile.cs:1282` |
| `Session.World.WeatherRig.Tick` | 172 | 51 | `Session/World/WeatherRig.cs:1095` |
| `UI.Menu.Original.OriginalPresentation.OpenLobbyAid` | 163 | 39 | `UI/Menu/Original/OriginalPresentation.cs:1508` |
| `Mech3.ClutterBuilder.PlaceAdded` | 163 | 14 | `Mech3/Clutter.cs:1583` |
| `Session.Campaign.CampaignRosterPlan.Build` | 160 | 34 | `Session/Campaign/CampaignRoster.cs:231` |
| `Tooling.Probes.Ai` | 160 | 25 | `Tooling/Probes.cs:426` |
| `Mech3.AnimDefs.ToEvent` | 159 | 56 | `Mech3/AnimDefs.cs:256` |
| `Extraction.MenuLayoutDecoder.Decode` | 159 | 23 | `Extraction/MenuLayoutDecoder.cs:68` |
| `UI.Menu.Original.ScenarioEditorScreen.BuildOrders` | 157 | 32 | `UI/Menu/Original/ScenarioEditorScreen.cs:1070` |
| `Spec.LabSpec.Take` | 155 | 103 | `Spec/LabSpec.cs:351` |
| `Session.Campaign.CampaignDirector.BuildRoster` | 154 | 38 | `Session/Campaign/CampaignDirector.cs:547` |
| `Bindings.DefaultBindings.BuildFlight` | 152 | 2 | `Bindings/DefaultBindings.cs:98` |
| `Mech3.TileSolver.TrySolve` | 150 | 32 | `Mech3/TileSolver.cs:317` |

### Per-frame allocations found by reading only

None of these ran in the measured scenarios, so their cost is unknown. "Conversions" counts the
`string` to `StringName` or `NodePath` conversions reachable each frame; each makes a finalisable object.
93 other places already hold a `static readonly StringName`.

| Site | What it allocates | Reached from |
|---|---|---|
| `Effects/Ocean.cs:503` to `:506` (`PublishShips`) | 5 conversions, unconditional | `Ocean._Process` |
| `Session/World/WorldFlareRig.cs:321` | 6 conversions | `SkyStage.TickFlares` |
| `Effects/WindStreaks.cs:154` | 4 conversions | `FlightController._Process` |
| `Session/World/WeatherRig.cs:1686`, `:2147`, `:2200`, `:1387` | 5, 4, 6 and 4 conversions | `WeatherRig.Tick` |
| `Session/World/VolumetricClouds.cs:1910` | 4 conversions | `VolumetricClouds._Process` |
| `Flight/Modes/CourseVisuals.cs:820` | 7 conversions | `CourseVisuals._Process` |
| `Flight/Hud/XrSpyglassDisc.cs:132`, `XrMarkers.cs:332`, `:484` | 6, 4 and 3 conversions | `XrMarkers._Process` |
| `Mech3/CanopyClumps.cs:400`, `:851`, `:894` | 8, 7 and 4 conversions, and 37 LINQ calls in `Build` (`:351`) | `VegetationStage.FollowCanopyClumps` |
| `Mech3/GeneratedForest.cs:1094`, `:1104` | 4 and 6 conversions, and LINQ in `Read` (`:1251`) | `GeneratedForest._Process` |
| `Mech3/WorldLights.cs:417` | 3 conversions | `ProjectilePool.CommitAircraftFlashes` |
| `Display/TheaterScreen.cs:263`, `:418`, `HeadLockedQuads.cs:187`, `UI/Boards/ComfortQuads.cs:168` | 3, 2, 2 and 2 conversions | their `_Process` |
| `Session/Career/CareerDirector.cs:1260` | 19 LINQ calls in `Step` | each simulation tick |
| `Session/Career/Opposition.cs:417` to `:425` | 9 LINQ calls and two lists in `StepWaves` | each simulation tick |
| `Session/World/ZeppelinRigger.cs:310` (`Sag`) | `FindChildren`, LINQ and 3 conversions, only when a gas bag's stage changes | `ZeppelinRuntime.SimStep` |
| `Mech3/ZoneGate.cs:76` (`HeldDomeZone`) | LINQ | `WeatherRig.Tick` |
| `Flight/Hud/XrHudPanel.cs:100` (`Draws`) | `GetChildren` arrays | `XrHudPanel._Process` |
| `Flight/Weapons/BombRing.cs:53`, `Flight/Hud/HudMetrics.cs:133`, `Mech3/GeneratedTumbleweeds.cs:71` | `GetViewport` and `GetCamera3D` return engine objects; whether a call allocates is not checked | their `_Process` |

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
3. ☐ A3 Remove the remaining measured flight allocations
4. ☐ A4 Hold the per-frame `StringName`s as constants
5. ☐ A5 Take LINQ out of the career's simulation tick
6. ☐ A6 Build a menu screen's rows only when they can have changed

### Wave B, dependencies

11. ☐ B11 Remove the five upward reads through a `const`
12. ☐ B12 Let the order test see a `const`
13. ☐ B13 Hold the order inside the families, with exceptions that only shrink
14. ☐ B14 Shorten the list of exceptions, largest groups first

### Wave C, god classes

21. ☐ C21 Extract the clusters that share no field
22. ☐ C22 Extract the clusters that share one to three fields
23. ☐ C23 Cut the long build methods into named steps
24. ☐ C24 Thin out `FlightController`
25. ☐ C25 Cap type and method sizes at today's values

### Wave D, organisation

31. ☐ D31 Split `Mech3`
32. ☐ D32 Move `Testing` into its own assembly
33. ☐ D33 Divide `SessionSpec` and `CareerTunes`

## Dependency and parallelism notes

The recommended order is A1, A2, B11, C21, C23, then the namespaces and assemblies (B13, B14, D31, D32).
B11 comes before B12, or B12 lands red. B12 comes before B13, which reuses its reader. B14 needs B13's
list. D31 is easier after B14 and C21, since `GeneratedWorld`, `SceneBuilder` and `AnimRuntime` hold the
125-type cycle together. D32 needs decision 5 and settles decision 6 with it.

File contention: C21, C22 and A3 all edit `Flight/Weapons/Projectile.cs`. C21, C22 and D31 edit
`Mech3/AnimRuntime.cs` and `Mech3/SceneBuilder.cs`. C22, C23 and C24 edit
`Flight/Airframe/FlightController.cs` or its builders. None of these pairs runs in parallel. A4, A5 and
B11 touch files no other item needs and can run beside anything.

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
- Three costs stay: the rows are still built each frame (A6), a moving pointer still composes the board,
  and an arrival composes every frame until it lands.

## A3 ☐ Remove the remaining measured flight allocations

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
the game data.

**⚠ Traps.** Godot's draw calls that take arrays copy them, so a reused buffer is safe only if its length
is exact. A longer buffer draws its stale tail. `Pads.Listed` must also be right before the first signal
arrives.

## A4 ☐ Hold the per-frame `StringName`s as constants

**Goal.** No converted `string` per frame in the sites listed under "Per-frame allocations found by reading
only".

**Evidence (confidence: lead-only).** The conversions are read out of the source with their call chains.
Their cost was not measured, since no measured scenario had an ocean, weather or a course.

**Approach.** Give each literal a `static readonly StringName` beside its user, as 93 other places do.
Start with `Ocean.PublishShips`, the only unconditional site.

**Model recommendation.** Medium, low effort. It is a mechanical change over many files.

**Verify.** <TODO: a scenario that runs the ocean, the weather and a course.> Its `fin_per_s` in the
`[perf] gc` row must be above zero before the change and lower after it. Then `tier:ci`.

## A5 ☐ Take LINQ out of the career's simulation tick

**Goal.** `CareerDirector.Step` and `Opposition.StepWaves` allocate nothing on a tick in which nothing
happens.

**Evidence (confidence: lead-only).** `Session/Career/CareerDirector.cs:1015` (`Step`, 267 lines) reaches
19 LINQ calls, the check at `:1260` and the end-of-mission check after it among them.
`Session/Career/Opposition.cs:417` to `:425` builds two lists on each tick. No career sortie was measured.

**Approach.** Loops by index over `Mission.Objectives` and `_enemies`, with the scratch list for
`CareerSorties.StageDue` held on the instance. `WeatherRig.Tick`'s `ZoneGate.HeldDomeZone`
(`Mech3/ZoneGate.cs:76`) is the same change.

**Model recommendation.** Medium. The conditions are subtle, and their order matters: a stage is judged
before any release, so that it joins a step after the one it waits for.

**Verify.** <TODO: name the career suites that cover StepWaves and the ending.> A career sortie's
`[perf] alloc` row before and after.

## A6 ☐ Build a menu screen's rows only when they can have changed

**Goal.** An idle Original menu screen does not build its row list every frame.

**Evidence (confidence: direction-sound).** `OriginalShell.ApplyFrame`
(`UI/Menu/Original/OriginalShell.cs:1071`) calls `ScreenRows` every frame. That is nearly all of the main
menu's 0.79 MB/s. On the career chart it is more than half of what A2 left: `BuildRows`
of `OriginalLogbookScreen` 17.5% and of `CareerChartPage` 13.4%, `TagAt` 12%, which places the picked port's
tag anew on each call, and the rows' keys and labels about 9% (headless trace).

**Approach.** <TODO: choose one of two directions.> The rows are kept until a change is reported, or they
are kept until an input arrives that reads them. The logbook's spreads also read the career
in `BuildRows` (`Workshop.WorkOrders` and `PlaneInstance.Fixes` in the hangar), so what invalidates the
rows has to be settled per screen.

**Model recommendation.** High. A row list that is one frame stale is a wrong press.

**Verify.** The idle rates of the main menu, the chart and the hangar before and after; the menu unit
suites; the engine's menu suites.

**⚠ Traps.** Net news, a co-op host's words and a finished background render all change rows without an
input. Each reports its change today, because it also has to ask for a compose. A cache must listen to the
same reports.

# Wave B, dependencies

## B11 ☐ Remove the five upward reads through a `const`

**Goal.** No type reads a constant out of a family or namespace above its own.

**Evidence (confidence: traced).** All five stand in the source at `f89574d42`:

| Read at | Reads |
|---|---|
| `Spec/MatchSpec.cs:143`, `:150`, `:263` | `UI.Menu.NetPlayFeature.DefaultPort` |
| `Spec/AircraftSpec.cs:487` | `Tooling.SyntheticPlane.Plane` |
| `UI/Boards/ComfortQuads.cs:115` | `Flight.Camera.XrRig.HandOverCut` |
| `UI/Boards/BoardMenuView.cs:24` | `UI.Screens.ResultsBoard.ReferenceHeight` (inside the family `UI`) |
| `Extraction/GameFileCopy.cs:33` | `Mech3.Messages.GameFile` |

**Approach.** `NetPlayFeature.DefaultPort` is itself `NetPorts.ShippedGame`, so `MatchSpec` reads that.
The other four constants move down to the lowest family that reads them, and the upper type reads them
there.

**Model recommendation.** Medium, low effort.

**Verify.** `dotnet build`, `FamilyOrderTests`, and B12's reader once it exists.

## B12 ☐ Let the order test see a `const`

**Goal.** A new upward read of a constant fails a test.

**Evidence (confidence: traced).** `CSVM.Tests/FamilyOrderTests.cs` scans compiled metadata, and its own
header says that an inlined `const` is invisible to it. That is how the five reads of B11 went unseen.

**Approach.** Read the source as well. <TODO: choose between a Roslyn reference in CSVM.Tests, which
resolves names exactly and costs a compile, and a text scan for qualified names and using directives,
which is cheap and approximate.>

**Model recommendation.** Medium.

**Verify.** The test fails when one of B11's reads is put back, and passes without it.

## B13 ☐ Hold the order inside the families, with exceptions that only shrink

**Goal.** A new upward reference between two namespaces of one family fails a test, and removing one
forces its entry out of the list.

**Evidence (confidence: direction-sound).** 156 of 9,138 references stand against an order of all
namespaces. The order and the references are under "Upward references inside the families".

**Approach.** Extend `FamilyOrderTests` to an order of namespaces and a list of the 156 type pairs. The
test fails on a pair that is not listed and on a listed pair that no longer exists. Needs decision 4.

**Model recommendation.** Medium.

**Verify.** Put one new upward reference in and see it fail; remove a listed one and see it fail.

**⚠ Traps.** The order comes out of a search that minimises the count, not out of the design. Look at it
before it becomes a rule: it puts `Flight.Weapons` below `Flight.Airframe` and `UI.Menu.Original` above
`UI.Labs`, and either may read wrong to the person who has to follow it.

## B14 ☐ Shorten the list of exceptions, largest groups first

**Goal.** The groups that make most of the 156 are gone.

**Evidence (confidence: direction-sound).** `Flight.Weapons` to `Flight.Airframe` 27, `Mech3` to
`Mech3.Anim` 22, `Flight.Airframe` to `Flight.Ai` 17 and to `Flight.Hud` 15, `Flight.Camera` to
`Flight.Airframe` 11, `UI.Screens` to `UI.Menu.Original` 10. Those six are 102 of the 156.

**Approach.** Small types that stand in the wrong namespace go first, since moving them costs nothing:
`CollisionLayers`, `PhysicsConstants`, `IWorldQuery`, `MouseFlight`, `AnalogAxes` and `HaltReason` are read
from below `Flight.Airframe`; `MissionMap` is read from below `UI.Overlays`; `HudMetrics`, `ScreenSize` and
`MarkerDraw` from below `Flight.Hud`. The rest needs an interface at the lower side or a callback.
`PausePreferences` alone makes 9 of the 10 references from `UI.Screens` to `UI.Menu.Original`, and
`WorldEffectsFactory` 4 of the 5 from `Session.Roster` to `Session.World`.

**Model recommendation.** Medium for the moves, high for the groups around `FlightController`.

**Verify.** B13's list is shorter by the pairs named in the commit, and `tier:ci` passes.

# Wave C, god classes

## C21 ☐ Extract the clusters that share no field

**Goal.** Five clusters are types of their own, and their classes only hold and call them.

**Evidence (confidence: direction-sound).** From "Clusters that separate from their class": blast damage
out of `ProjectilePool` (244 lines), conditions (129) and vehicle parts (75) out of `AnimRuntime`, the
callback host (84) out of `CampaignDirector`, cloud deck dimming (62) out of `WeatherRig`. None of their
fields is used by the rest of the class.

**Approach.** One commit per cluster: move the fields and the methods into a type beside the class, pass
in what the methods read from it. The two out of `AnimRuntime` need decision 3 and an ADR that supersedes
[ADR 0001](adr/0001-dispatch-axis-families-for-animruntime.md). That ADR declined a split on the mode axis
and says it can be reopened from a fresh caller census; these clusters lie on neither axis.

**Model recommendation.** Medium.

**Verify.** The suites of the class, `tier:ci`, and the goldens for the blast damage and the cloud deck.

**⚠ Traps.** The clusters were computed from field use. Methods they call on the class, and the order of
the calls within a simulation step, are not in that count.

## C22 ☐ Extract the clusters that share one to three fields

**Goal.** The same for the clusters with one to three shared fields in the table.

**Evidence (confidence: direction-sound).** The largest are target resolution in `AnimRuntime` (510 lines,
3 shared), flyout animation in `ProjectilePool` (376, 3), the roster build in `CampaignDirector` (339, 3),
the relaunch in `CareerDirector` (242, 2), and lights and muzzle flashes in `ProjectilePool` (234, 2).

**Approach.** As C21, with the shared fields passed in or owned by the new type and read back through it.

**Model recommendation.** High for `AnimRuntime`'s target resolution, medium for the others.

**Verify.** As C21.

## C23 ☐ Cut the long build methods into named steps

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

## C24 ☐ Thin out `FlightController`

**Goal.** `FlightController` (4,266 lines, 146 fields) loses its presence, its weapon handling and its
damage and crash handling.

**Evidence (confidence: direction-sound).** It uses 171 types and 92 use it, more than any other pair of
figures in the code. The clusters share more fields here than elsewhere: presence 1, weapon handling 9,
damage and crash 13.

**Approach.** Presence first. For the other two, decide which side owns each shared field before moving a
method. <TODO: an ownership table of the 9 and the 13 shared fields.>

**Model recommendation.** Max. It has the largest blast radius in the project.

**Verify.** The complete gate with the goldens, and the determinism suites.

## C25 ☐ Cap type and method sizes at today's values

**Goal.** No type and no method on the lists above grows, and no new one joins them.

**Evidence (confidence: direction-sound).** 71 types over 1,000 lines and 146 methods of 100 lines or more.
Five of the largest types are also among the most often changed files since October.

**Approach.** A check in the content gate with today's values as the caps, in a file that a commit may only
lower. It follows `scripts/CheckCommentCaps.ps1` and is called from `CheckCommitContent.ps1`, so that every
harness gets it.

**Model recommendation.** Medium.

**Verify.** The gate's own self-test, with a row for a type that grows and one for a type that shrinks.

**⚠ Traps.** Shader sources and data tables are long on purpose, so the check needs an exemption for them.

# Wave D, organisation

## D31 ☐ Split `Mech3`

**Goal.** The file readers, the generated world, the animation and the painting are namespaces of their own.

**Evidence (confidence: lead-only).** `Mech3` holds about 99,000 lines and a cycle of 125 types. Its members
are listed under "Cycles between types".

**Approach.** <TODO: assign each type to one of the four parts and count the references between them.>
`GameZ`, `SceneBuilder`, `GeneratedWorld`, `BiomeProfile` and `AnimRuntime` are the types the cycle hangs on,
so they decide where the cuts can go.

**Model recommendation.** High.

**Verify.** B13's test with the new namespaces in its order.

## D32 ☐ Move `Testing` into its own assembly

**Goal.** The game's assembly holds no test code.

**Evidence (confidence: lead-only).** `Testing` has about 186,000 lines and is compiled into the game.
Needs decisions 5 and 6.

**Approach.** First a trial: <TODO: does Godot load scripts from a second assembly cleanly, in the editor,
under --run-tests and in an export?> If it does not, the item closes as disproven and the size stays.

**Model recommendation.** High for the trial, medium for the move.

**Verify.** `--run-tests` finds the same suites, and the exported build starts.

## D33 ☐ Divide `SessionSpec` and `CareerTunes`

**Goal.** A reader of one group of settings does not depend on all of them.

**Evidence (confidence: lead-only).** `CareerTunes` has 436 fields and 78 users. `SessionSpec` is the type
most referenced inside the cycle of 90; without it the cycle has 77 types.

**Approach.** <TODO: group CareerTunes' fields by their users.>

**Model recommendation.** Medium.

**Verify.** <TODO: name the suites that read the tunes file; every tuned value must read back unchanged.>
