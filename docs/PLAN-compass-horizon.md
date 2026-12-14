# Compass and horizon gauge

**ACTIVE PLAN** (written 2026-12-14). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan replaces the original's heading tape, cockpit compass drum and cockpit horizon ball with CSVM's own instruments,
behind an option, and adds an artificial horizon gauge to the outside views, where Enhanced's clouds
make it easy to lose which way is up. All of it is remake-only presentation: no decoded value
changes, and the original's instruments stay available unchanged.

Out of scope: the other cockpit dials, bearings for anything but
the selected target, and a target marker on the Original tape or in the cockpit. No item comes from
a `backlog` issue.

## Milestone goal

- A Game Options row **Instruments**, New or Original, starting on New, switches the HUD tape, the
  cockpit compass and the cockpit horizon together.
- The New tape is sharp at any resolution, runs East to the right of North, shows letters, numbers
  and the exact heading, and marks the selected target's bearing.
- A Game Options row **Horizon Gauge**, Off, Horizon or Horizon + Compass, starting on Horizon,
  draws an artificial horizon at the bottom centre of the outside views. Horizon + Compass adds a
  heading ring and hides the tape.
- All 11 player cockpits carry one shared new compass model and one shared new horizon model.

**Original means the original.** With Instruments on Original and Horizon Gauge on Off, the HUD and
cockpit draw what they draw today.

## Decisions (2026-12-14)

| # | Question | Decision |
|---|---|---|
| 1 | Purpose | **Sharper and easier to read**, with target bearings as a trial. |
| 2 | Replace or option | **Option, New by default.** One row, Instruments, covers the tape, the cockpit compass and the cockpit horizon. |
| 3 | Heading direction | **East right of North on the tape and the ring.** The cockpit drum stays a whiskey card, headings increasing to the left, since it is a physical card. |
| 4 | Tape markings | **Eight letters, numbers every 30 degrees, ticks every 5, a centre pointer and the exact heading.** |
| 5 | Bearings | **The selected target only**, in its friend or foe colour. |
| 6 | Chase gauge | **Artificial horizon, heading ring optional.** The ring replaces the tape, so heading never shows twice. |
| 7 | Gauge default and place | **Horizon, bottom centre.** |
| 8 | Cockpit compass | **A whole new instrument**, housing, glass and card, one model shared by all 11 planes. |
| 9 | Tape look | **C, the framed instrument**: dark metal housing with screws, olive-lit card, red lubber line, counter window for the heading. |
| 10 | Gauge look | **C, muted blue and brown**: grey-blue sky, brown ground, numbered pitch lines, yellow bank pointer. |
| 11 | Cockpit housing look | **A, black with a steel lip** and four screws. |
| 12 | Cockpit card attitude | **The original's own**: the same centre, radius and tilt in every plane, far side lower, so the near rim is the highest point where the eye is below the dial's axis. |
| 13 | Cockpit horizon | **Replaced too, in the gauge's look C**, at each plane's own dial position, tilt and size. |
| 14 | Order | **HUD parts first, cockpit model last.** |

Assumptions the user confirmed with the summary: the ring carries the target marker too; a target
outside the tape's visible range shows an arrow at the nearer end; the gauge sits low enough to clear
Low subtitles; the gauge follows the HUD mode, the cockpit hide, splitscreen and the `Shift+F2`
editor; option text ships in en, de and ja.

The approved pictures and the scripts that drew them are in the user's tree at
`Z:\CSVM\.scratchKeep\compass\` (git-ignored): `sheet_tape.png`, `sheet_gauge.png`,
`sheet_flight.png`,
`sheet_cock.png` (housing A, B and C close up), `fit_a.png` and `fit_b.png` (the compass in all 11
cockpits through the game's own camera), `fit_horizon.png` and `fit_full.png`, `hud.py` (all HUD geometry in 1440p
reference pixels), `strip2.py` (the card) and `comp3.py` (the cockpit
instruments in Blender, placed from `planes.json`).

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

### Wave A, the HUD

1. ☑ The Instruments and Horizon Gauge options
2. ☑ The New heading tape
3. ☑ The selected target's marker on the tape
4. ☑ The horizon gauge, movable in the layout editor
5. ☑ The heading ring, which hides the tape

### Wave B, the cockpit

11. ☑ The shared compass model and its card
12. ☑ Fit the compass into all 11 cockpits
13. ☑ The cockpit horizon, modelled and fitted

### Wave C, at the controls

21. ☐ The user's check, flat and in VR

## Dependency and parallelism notes

A1 blocks every other item. A2 to A3 and A4 to A5 are chains, and A5 also needs A3's marker and A2's
tape to hide. A2 to A5 all edit `FlightHud.cs`, so run Wave A in order. B11 makes new files only and
may run beside Wave A; B12 needs A1 and B11, and B13 follows B12, since both edit
`CockpitGauges.cs`. C21 is last and collects every owed look in one batch.

---

# Wave A, the HUD

## A1 ☑ The Instruments and Horizon Gauge options

**Landed.** Both are `WordSettings` registry entries with the flags `--instruments=` and
`--horizon-gauge=`, so no store, page or launch code names them.

**Goal.** Two Game Options rows exist, are saved, and apply to a running flight, with nothing drawn
by them yet.

**Evidence (confidence: traced).** `CSVM/src/Utils/HudModeSetting.cs` is the same kind of setting.
Its path is `OptionsStore.cs` (186, 419, 506), `OptionsChoices.cs` (72, 225, 265),
`OriginalGameOptionsPage.cs` (55, 187, 308), `LiveSettings.cs` (170, 217) and `Launcher.cs` (1767).

**Approach.** Add `InstrumentsSetting` (`new`, `original`) and `HorizonGaugeSetting` (`off`, `horizon`,
`horizonCompass`) on that pattern, without a cycle key. Text goes into `CSVM/data/text/{en,de,ja}`.

**Model recommendation.** Medium: it copies a worked pattern across known files.

**Verify.** Units for word lookup and the options round trip; the options-page and display-det-guard
suites. Check that the Game Options page still fits both new rows.

**⚠ Traps.** A `--det` run reads no saved word and takes the default, so the new defaults reach the
goldens as soon as A2 and A4 draw. Keep one `SavedWord(bool)` shape per setting: display-det-guard
finds readers by reflection.

## A2 ☑ The New heading tape

**Landed.** `HeadingTape.cs`. Lettering is the engine's own face, emboldened and squeezed. The run and
match status lines start at reference pixel 100, so the tape is drawn at 0.9 of the approved picture,
6 pixels from the top, and ends at 96.

**Goal.** With Instruments on New, the outside views show look C's framed tape with the correct heading.

**Evidence (confidence: traced).** `CompassTape.cs` draws the original's tape from `compassticks2`
and `compasstxt` and is fed `HeadingDeg` by `FlightHud.Draw`. `ThrottlePlate.cs` is the pattern for
our own sharp art: an SVG written by a Python script, rasterised at the drawn size.

**Approach.** A new control beside `CompassTape`, with the housing as an SVG written by a script in
`CSVM/data/hud/` and the moving card drawn in `_Draw`. Geometry comes from `tapeC` in `hud.py`.
`CompassTape` stays untouched as Original. `HudLayoutPlacement.OriginalRect` takes the size of the
tape that is showing.

**Model recommendation.** Medium.

**Verify.** A unit for the projection: at heading 000, East lies right of centre; at 350, the scale
wraps through North. Captures at 720p, 1440p and in a splitscreen pane beside `sheet_flight.png`.
The Original tape's capture is unchanged against a baseline taken first.

**⚠ Traps.** Godot's SVG rasteriser reads no `<text>` and no filters. The pictures use Bahnschrift,
a Windows font that cannot ship. High subtitles start at 8 % of the pane height, which is 115 reference pixels;
look C's counter window ends near 118, so the tape moves up or loses a few pixels. The new tape also
draws when the chapter archive lacks the two original textures, where the Original tape is absent.

## A3 ☑ The selected target's marker on the tape

**Landed.** The diamond wears `TargetHud.MarkerColor`, the brackets' colour.

**Goal.** The selected target's direction shows as a diamond on the New tape, in its friend or foe
colour, with an arrow at the nearer end when it is out of range.

**Evidence (confidence: traced).** `TargetHud.Selected` (`TargetHud.cs:247`) is the selection.
`CompassTape.ReadingDeg` turns a direction into the tape's heading.

**Approach.** `FlightHud.Draw` computes the bearing from the aircraft's position to the target and
feeds the tape a nullable bearing and colour. Reuse the marker HUD's own colour rule.

**Model recommendation.** Medium.

**Verify.** Units for a target ahead, right, behind and across North, and for no selection. A capture
with a target selected, where the diamond agrees with the target's bracket on screen.

**⚠ Traps.** `AiPilot.HeadingDegOf` runs the other way round and agrees only at north and south.
Axis-aligned test poses hide that fault, so test a diagonal one. The marker is a trial: the user may
drop it at C21.

## A4 ☑ The horizon gauge, movable in the layout editor

**Landed.** `HorizonGauge.cs`, a layout saved without a gauge reading as `HudLayout.GaugePlace`.

**Goal.** With Horizon Gauge on Horizon, an artificial horizon in look C stands at the bottom centre
of the outside views and shows the aircraft's true bank and pitch.

**Evidence (confidence: traced).** `FlightHud.Draw` already computes `Gauges.HorizonPitchRad` and
`HorizonRollRad` every frame through `GaugeCluster.HorizonAngles`, and no flat control reads them.
Low subtitles end at 86 % of the pane height (`SubtitleLine.BaseFraction`), 1238 of 1440.

**Approach.** A new control with the bezel as an SVG and the ball drawn in `_Draw`, radius 85, centre
at 1340 in the 1440 frame, geometry from `gauge` in `hud.py`. Add `HudElement.HorizonGauge` with a
place in Original, Sides and the editor. Visibility joins `FlightHud.ApplyVisibility` with the dials.

**Model recommendation.** High: it touches saved player data and the attitude signs.

**Verify.** Units for the signs: a right bank raises the horizon's right end, a climb shows more sky.
A unit that a saved four-element layout still loads. Captures level, banked, inverted and inside a
cloud, and with Low subtitles up.

**⚠ Traps.** `HudLayout.TryParse` refuses a layout that lacks an element, so adding one would discard
every saved Custom layout. A missing gauge clause must read as the gauge's default place. The ball's
angles are the decoded ones in the engine's frame; `CockpitGauges.Horizon` shows how they are signed
here. Read attitude from the aircraft, never from the chase camera.

## A5 ☑ The heading ring, which hides the tape

**Landed.** The ring's radius is 97, so both sizes share the 8-pixel bottom margin and clear Low subtitles.

**Goal.** Horizon + Compass draws the gauge with a turning heading ring and the target diamond, and
the tape at the top is gone.

**Evidence (confidence: direction-sound).** Drawn and approved in `sheet_gauge.png`. With the ring
the gauge's radius is 100, centre 1338, which reaches exactly to the subtitle line.

**Approach.** The ring turns under a fixed pointer, East clockwise of North, and reuses A3's bearing.
The hide applies to both the New and the Original tape.

**Model recommendation.** Medium.

**Verify.** A unit for the ring's angle. Captures in both gauge modes with each Instruments value. The
layout editor still shows and places the tape while the ring hides it.

**⚠ Traps.** The gauge changes size between modes, so its layout rectangle must follow the mode.

# Wave B, the cockpit

## B11 ☑ The shared compass model and its card

**Landed.** `CSVM/data/cockpit_models/instruments.py` writes `compass.glb.bin` and `horizon.glb.bin`. The
card's letters are strokes the script draws, so no typeface ships.

**Goal.** One model file holds look A's housing, glass, lubber line and a separate card node.

**Evidence (confidence: traced).** In `extracted/planes/nodes.json` the 11 planes use two drum sizes.
Seven (Bloodhawk, Fury, autogyro, Avenger, Kestrel, Peacemaker, Balmoral) have a drum radius of
1.732 and a window front 3.52 by 0.52. Four (Devastator, `fbrand`, Brigand, Warhawk) have 1.382 and
2.77 by 0.39. The proportions are close enough for one model at two scales.

**Approach.** Build from `comp3.py` and `strip2.py` with the script beside the model, following the
shipped models in `CSVM/data/generated_models/` and `race_gate_models/`. The card is a full round
drum, not a flattened half, with headings increasing to the left, centred 1.85 behind the window in
the wide size, as the original's is. The housing is 3.80 by 0.80 in the wide size, its centre 0.025
below the window's, which covers the painted frames without passing the Bloodhawk panel's edge.

**Model recommendation.** High: modelling judged by eye.

**Verify.** A model test for the node names and bounds. A render beside `fit_a.png`.

**⚠ Traps.** No game texture may enter the model. The card needs the same shippable typeface as A2.

## B12 ☑ Fit the compass into all 11 cockpits

**Landed.** `Mech3/CockpitInstruments.cs` mounts the compass and `CockpitGauges` shows and turns it, checked
by the suite `own-instruments-cockpit` and by captures of all 11 planes. The Fury's
draws nearer by 11 percent of its distance, ahead of that plane's cover plate. Through the stand-in headset,
with the head 12 cm above the seat, no drum shows over its housing.

**Goal.** With Instruments on New, every player cockpit shows the new compass in place of the original's,
turning with the heading, with no part of the old one visible.

**Evidence (confidence: direction-sound).** `fit_a.png` and `fit_b.png` place the
model at each plane's own `comp` position and tilt and render it through the decoded eye, pitch and
field of view; the window and the card's curve land on the original's in all 11. What the panel mesh
hides or cuts is unproven until it runs in the engine.

**Approach.** `CockpitGauges` mounts the model at the outer `comp` node, scales it by the drum's
radius, hides the original `compass` and `g730` nodes, and turns the new card through the existing
`CompassDrum` write. Original restores the old nodes in a running flight.

**Model recommendation.** High.

**Verify.** Cockpit captures of all 11 planes at two headings, against the same 11 with Original. The
new card, the old drum and the tape agree on the heading, and the card's
curve matches the original's in every plane.

**⚠ Traps.** The card turns by `+heading` here, not the engine's `-heading`; the error is invisible
at north. The Fury has its own cover plate over the compass and the Bloodhawk and Peacemaker their
own painted frames, which the housing must cover. The tilt runs from 3.2 degrees (`fbrand`) to 22 (Peacemaker),
so on `fbrand` the card curves the other way, as the original's does there.
Plane mods on a stock parent inherit the parent's cockpit and must keep working.

## B13 ☑ The cockpit horizon, modelled and fitted

**Landed.** The bezel is 0.92 of the face's half-width, which covers the panel's dial hole in every plane.

**Goal.** With Instruments on New, every player cockpit shows the blue and brown horizon in place of
the original's ball and dial, with a bank pointer on a fixed scale.

**Evidence (confidence: traced).** The original's ball is `pfhorizon`, radius 0.91, centred 1.007
behind a dial face of half-width 1 on nine planes; `fbrand`'s is 0.75 and the Balmoral's 0.705, each
with a smaller ball. The face art leaves a margin, so the visible bezel is about 0.875 of that
half-width. `fit_horizon.png` shows the new one in all 11 planes, level and banked.

**Approach.** One model from `comp3.py` with four parts: bezel and scale, ball, bank pointer, wings
bar. Mount it at the dial face's place, scale it by the face's half-width times 0.875, hide the
original face and ball, and turn the ball through `CockpitGauges.Horizon`. The bank pointer takes the
roll alone.

**Model recommendation.** High.

**Verify.** Captures of all 11 planes level, banked and climbing, where the cockpit horizon, the
chase gauge and the world outside agree. With Original, the 11 cockpits match a baseline taken first.

**⚠ Traps.** Find the dial from `pfhorizon` upwards, never by the face's name, which is `horizn`,
`horiz` or `horizm`. Test the bank sign at a diagonal attitude, not at level.

# Wave C, at the controls

## C21 ☐ The user's check, flat and in VR

**Goal.** The user has flown the new instruments and settled what stays.

**Evidence (confidence: lead-only).** How the gauge reads in a headset has not been looked at.

**Approach.** One ordered batch: the tape in a turn, the gauge inside a cloud, the target marker in a
dogfight, the cockpit compass and horizon in several planes, then the same in VR.

**Model recommendation.** Medium, to prepare the batch.

**Verify.** The user's answers.

**⚠ Traps.** Whether the target marker stays is the user's decision, as is every look.
