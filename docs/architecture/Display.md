# Display

The display rig the flight view, the HUD, the boards and the headset share: the splitscreen panes, the canvas-layer order, the chrome type scale, the HUD's sizing rule, control prompt glyphs, and the stereo theater screen and head-locked quads. It sits above `Mech3`, `Effects`, `Bindings` and `Net`, and below `Flight`, `Session`, `UI` and `Launch`; no file here names a `Flight`, `Session` or `UI` type. The cull-mask bits that the scene builder and effects also read live in `Utils/CullLayers.cs`.

One `## src/...` entry per module, body at most 8 lines, 12 for the highest-traffic modules.

## src/Display/BoardFit.cs
How the original's fixed 800x600 campaign dialog space lands on an arbitrary window: one uniform
scale on both axes, the board centred, the remainder letterboxed. A `record struct`, so every
element goes through the same mapping and only the scale changes; a viewport with no area falls back
to 1:1 rather than a scale nothing can draw at. The rejected alternatives and why the art is sampled
nearest are in [../org/campaign-board.md](../org/campaign-board.md), and bind every campaign screen.
A career screen is authored 1067 wide (`WideWidth`, the same 600 rows) and fits through the three-argument `For`, whose two-argument twin keeps the 800 board's arithmetic. The wide fit scales on the exact 16:9 of 600 rows, `min(w * 9 / 9600, h / 600)`, not on 1067: a fit on 1067 is width-limited at every 16:9 window (1.79944 at 1920x1080, not 1.8) and samples the art on another nearest grid.
The wide scale therefore equals the 4:3 board's bit for bit at a 16:9 window, and the 1067th column's third of a pixel is clipped (`CSVM.Tests/BoardFitTests.cs`).

## src/Display/ChromeType.cs
The type scale for chrome the original never painted, read by the join board, the in-flight
overlays and `FlightHud`'s text block, every results board, the pause board and the board menu.
It owns the face (the theme's default font, varied for italic and bold), one
size ladder (`ChromeSize`) in frame units, and metres for a printed distance. A frame unit is the
board's own authored pixel, 1/600 of the frame's height, so a composed board takes a rung as
authored and a surface stated at another reference (1440 for the HUD through `HudMetrics`, 720 for
a results board) converts it through `InReference`. Painted original artwork
carries no type scale: `BoardPalette` and the composed campaign boards keep their layout's own sizes.

## src/Display/ChromeSize.cs
The rungs of `ChromeType`'s ladder, largest first: 72 for a start count's figure, 26, 22, 19, 17,
15 and 13 frame units for the boards, 11, 8 and 6 for in-flight text. Each member's comment names where the rung stands today.

## src/Display/HudMetrics.cs
The one place the flight HUD decides how big it draws: `Scale(control, reference = 1440)` is
window height over the reference, damped by `PaneFactor`, the square root of pane height over
window height, inside a splitscreen pane. `hud.statusTextScale` and `hud.markerTextScale` multiply
only their matching flight-HUD text within a clamp, leaving arrows and layout at the base scale; `SpyglassScale`, the player's Spyglass Size (`Utils/SpyglassScaleSetting.cs`), clamped to 1..2, multiplies the spyglass disc alone, and `BracketScale`, the player's Bracket Size (`Utils/BracketScaleSetting.cs`), clamped the same, the on-screen bracket box alone.
`ReadingBox`: a full-screen view's box is the reference 16:9 at full height, centred; a splitscreen
pane (`IsSplitPane`) is its own box. `ColumnOutdent` gives a narrower pane's columns all but a minimal border back.
`WindowSize` is the window these measure against: the stereo HUD panel's surface
(`HudPanelSurface.cs`) for a HUD drawn on it, else the root window.

## src/Display/HudPanelSurface.cs
The SubViewport of the stereo session's cockpit-locked HUD panel, which `Flight/Hud/XrHudPanel.cs`
builds. It is a type of its own so that `HudMetrics.WindowSize` can tell a HUD drawn on the panel
from one drawn on a screen without naming the panel.

## src/Display/MarkerDraw.cs
The world marker's drawing primitives, shared by `TargetHud` and `StuntRunHud`: the shadowed
reticle, the edge arrow with its tail stroke, and the centred text block with the pane-clamped
variant an off-screen marker needs. Owns the marker blue and the drop shadow, while colour and
scaled sizes stay with the caller, since each HUD scales through its own `HudMetrics.Scale`.
Where a marker goes is `EdgeMarker`'s, which is the module to read next; this is only what it
looks like. `Text`, and `TargetHud`'s box, tag and arrow, draw through the canvas item's own
`RenderingServer` calls rather than `CanvasItem.Draw*`, which refuse outside `_Draw`: the drawn
result is the same, and a suite (`course-hud`) can draw a HUD frame its single frame never redraws.

## src/Display/ControlGlyphs.cs
The per-control picture set, keyed the way `BindingControl` is: `GlyphKey` is a control's kind, its
index inside that kind and the sign an axis binding names, with deadzone and modifiers left out
because they decide when a control fires rather than what it looks like. `ControlGlyphSet` is the
swappable set (which controls it draws, how wide one is at a line's height, how to draw one) and
`ControlGlyphs.Set` the one holder every composing site reads, so replacing the whole look is one
assignment. The shipped `PromptFontGlyphs` draws pad controls as characters of PromptFont (SIL OFL 1.1, `CSVM/data/promptfont.ttf.bin`): its controller-neutral glyphs for the face buttons (the four-button cluster with the pressed one filled), the d-pad, the stick directions and clicks and the three menu buttons, and its Xbox-lettered shoulders and triggers, the font having no neutral ones. A button with no glyph, or every control when the font file is missing, draws as a lettered plaque; it declines keys, mouse buttons and hats, which is how a keyboard seat keeps `BindingLabels`' words. The file carries an extension Godot does not import and is read as bytes, so an export's `--import` leaves the tree clean and `export_presets.cfg`'s include filter packs it. The original ships no such art, so the set and its size on the line are judgements at the controls, not a decode.
`PadA`, `PadB` and `PadStart` are the three buttons named outright rather than through a binding, which is what the
join board's gestures need: a pad with no seat has no keymap for `For` to look a prompt up in.

## src/Display/ControlLine.cs
One prompt line with one control in it, and the row of them a board's footer is. `Compose` fills the
message table's `%1` slot through `Messages.Fill` with a sentinel, then splits the filled line, so
the halves either side of the control are exactly what a real fill would have written and no prompt
is ever built by concatenation; `Text` is the whole line in words, which is what a suite or a log
reads. `For` picks the binding through `ActiveDevice.PromptBinding`, so one seat names one device (with `otherSide` off, nothing where that device has no binding).
`Draw` writes a glyph-less line as a single string, the way a plain label always drew it, and only a
line carrying a glyph is drawn in parts. `ControlHintBar` lays several lines out in a row and
centres them in its own box; its items are composed one at a time so the device gate holds per item. `Around` builds the same line from a prefix, a suffix and a control named outright, for a caller writing its own words rather than filling a message template, and a line whose only content is its glyph still counts as something to draw.

## src/Display/HudLayers.cs
The canvas-layer ordering for everything drawn over the 3D view, in one place, so "does the collider
overlay draw above the cloud whiteout?" is answered by reading one file rather than nine literals.
The order is measured off the original's footage rather than chosen, except for the debug and lab
layers, which the original never had and which sit above the sun wash on purpose. The three negative
tiers are the world seen from the seat: the flare sprites and the cloud whiteout are the sky, and the
cockpit pass draws over both, since the original's whiteout is a fog term the interior never takes.
The burst wash stays above the pass, being a framebuffer effect over the whole picture. The evidence
for the wash-over-HUD ordering is a verification rule; the weather decode is [../org/weather.md](../org/weather.md).

## src/Display/SplitScreen.cs
The splitscreen rig for two to four players (one player never constructs it): the black gutter
backdrop, one `SubViewport` pane per player sharing the main `World3D`, and the player colour
table (the tag is `Net.NetSeats.PlayerTag`). The main viewport draws no world while the rig stands (`Disable3D`). Two panes stack, or
stand side by side from 2:1 out (`SideBySide`); three and four are the 2x2 grid. **Every pane is a
3D audio listener**, or nothing positional is audible: Godot takes the per-channel maximum over
listener-enabled viewports. `Fill(true)` gives pane 1 the window for a cutscene; `NoteSkip` names a
skipper. Per seat, `OwnAirframeLayer` is dropped only by that pilot's disc and `FirstPersonLayer` only
by that pilot's pane (`SeatAirframe` writes both); no pane draws `SpyglassSunLayer` or carries `FlatSeaLayer` (no geometry, the disc's flat-sea marker), the disc no `SunLayer`, which also carries the near vegetation models (`Mech3.Vegetation.VegetationModels.Layer`). Every camera draws `EveryCameraLayer`, the race ghost owner a seat flown elsewhere names. `HeadsetLayer` carries the theater screen and laser, which a picture camera (the stereo cutscene's) leaves out. `HeadOverlayLayer`, bit 28, carries the head-locked quads and the flight markers: both pane masks add it, the cutscene pair draws it and the spyglass picture leaves it out with `HeadsetLayer`. `WorldFlareLayer`, one per seat in bits 20 to 23, above Godot's 20 named layers, carries that seat's world flare: only its pane (`PlayerCullMask`, or `PaneCullMask` for the first) draws it, and the spyglass and photograph drop the whole `WorldFlareBand`.

## src/Display/HeadLockedQuads.cs
A stereo session's full-view colour layers, which a stereo viewport cannot draw as canvas layers: the
cloud whiteout, the `ScreenFlash` wash, the sun wash and the mission-end fade, one quad each copying
its flat layer's colour every frame, so the flat layers stay untouched. The shader places each quad in
view space, locked to the head, composited in gamma space as the canvas is. Its render priorities are
the stereo twin of `HudLayers`: the cockpit-locked HUD panel's (`Flight/Hud/XrHudPanel.cs`), the flight markers' world cards under it and their head ring over it (`Flight/Rigs/XrMarkers.cs`), then the ring's spyglass picture (`SpyglassPriority`). Under them sit the world's late transparent tiers, which the modules drawing them read from here: the world flare's core, the volumetric cloud slab, what the slab veils, the rain over it, and the flare's rings. The quads stand on `CullLayers.HeadOverlayLayer`, off the spyglass picture. The whiteout alone
is depth-tested at the seat clearance, which keeps the in-world interior clear of it as the flat
cockpit pass does. The sun wash's quad alone dims by the cloud slab toward the sun (`FollowSun`), as the flat wash does. `Launch/GameSession.cs` builds and wires it when the launcher hands it an XR head.

## src/Display/TheaterScreen.cs
A stereo session's theater screen: the menus, boards, load screens, cinemas and cutscenes on a quad ahead of the
seated eye, in the XR origin's frame and placed from `Launch/XrEyeFeed.cs` as the stereo cockpit is.
`CanvasRehost.cs` moves every root canvas layer from `HudLayers.Board` up into its SubViewport, while
the controls keep the root's layout and input. Its geometry and resolution are `TheaterLayout.cs`. Under a stereo root the boards and cinemas ground only the board's rect, so the surround shows where flat play letterboxes.
With no flight live it stands in a dark surround and the camera takes a plain environment, so no AgX
or glow touches the boards; in flight a board or cinema raises it over the world dimmed to 60 %, and a presenting cutscene in the full surround with the plain environment: two `SubViewport`s draw the world from `StereoPair.cs`'s cameras, and the shader picks each eye's picture by `VIEW_INDEX` in the board's 4:3 rect, under any board, and shows only the film rows between the card's bars (`CutsceneController.FilmRows`). For that frame the camera's mask is cut to `HeadsetLayer` alone, after the pair has read it, and put back before the next physics and process pass, so the headset draws no world, sky or sun shadow behind the surround.
Its geometry stands on `CullLayers.HeadsetLayer`, which the pair leaves out, so it never draws into its own picture. Its render priorities sit over `HeadLockedQuads`'
fade and under `ComfortQuads.cs`' fade, which `BoardShown` drops under it. `Launch/Launcher.cs` builds it beside `XrSession`; the laser (`TheaterPointer.cs`) reaches it through `Hit`, `PointAt` and `LayoutPoint`. `Build`'s `boardWidth` names the shown board's authored width (`BoardWidth`): the launcher passes the Original menu's while no flight is live, 800 otherwise, and `Refresh` resizes the surface and quad when it changes, which is at a screen change.

## src/Display/CanvasRehost.cs
Draws the root viewport's canvas layers of chosen numbers into a SubViewport through
`CanvasLayer.CustomViewport`, taking each as it enters the tree and handing it back to the root as it
leaves, which keeps Godot's own signal bookkeeping paired. Only the drawing moves: the controls stay
in the root's tree, lay out against its visible rect and take its input. `TheaterScreen.cs` uses it
for the boards. The HUD panel (`Flight/Hud/XrHudPanel.cs`) parents its layers instead, since the
HUD must lay out on the panel's own 16:9 surface rather than the eye-size root.

## src/Display/TheaterLayout.cs
The theater screen's seat, size and resolution, engine-free: where the quad stands in the XR origin's
frame, how big it is for a given 2D layout (the board `BoardFit` inscribes is the seat's height),
the surface size at two texels per authored board pixel, which canvas layers it shows and which raise
it in flight, where a pointer ray meets it and where a screen point stands (`PointAt`). A cutscene
plays in the inscribed board's rect (`CutsceneRect`), each eye drawn at `CutsceneSize`, the board's
4:3 at the same two texels. Under a stereo root the layout is one eye's render target, sized by the
runtime. Pinned by `CSVM.Tests/TheaterLayoutTests.cs`.
`SurfaceScale`, `SurfaceSize`, `SizeM`, `Hit` and `PointAt` take the board's width (800 by default): a 1067 board stands the seat's 1.53 m tall and 2.72 m wide, still two texels a pixel, where at the 800 quad it would draw at three quarters of that on 1.5 texels. The cutscene rect stays the 800 board's.

## src/Display/StereoPair.cs
The 3D-cinema pair a cutscene plays as on the theater screen, engine-free, and `TheaterCutscene`, the
camera and convergence the session hands the screen. Two cameras stand on the authored one, the
runtime's interocular distance apart along its right axis, frusta shifted to meet the authored camera's at the
convergence, so that depth lands on the screen plane. It converges on the letterbox card (7.5 m): the card's frame stands on
the screen plane, where the screen masks the bars, and the scene recedes behind it. On the default seat, framed at 55.76°, infinity lies 12.1 mm behind
(0.6 % of the width) and appears 3.1 m away; a point 3 m from the camera stands out at 1.9 m. Converging at 1.45 m
instead makes the screen an undistorted window but its far parallax reaches the interocular. `ConvergenceOfCard` is the knob.

## src/Display/StereoEyes.cs
The two eyes a headset's frame is drawn with (`StereoEye`: the eye's camera in the world and its
projection), raised as `Located` before any viewport of that frame draws. `Launch/XrEyeFeed.cs` publishes
them from the render thread, asked for as the renderer asks a moment later, so a target traced with them
matches the eye's picture exactly. A handler runs on that thread and writes through `RenderingServer` alone.
`Span` is the one view midway between them that holds both, with its size over one eye's, for a trace of what
stands far off. Read by `Session/World/VolumetricClouds.cs`, whose march traces that view.

## src/Display/XrFade.cs
The comfort fade's clock, engine-free: clear, darkening, black, clearing. A cut the game makes snaps to
black on its own frame and clears over `DefaultInS` (0.3 s); a cut the player asks for, a view key,
darkens over `DefaultOutS` (0.15 s) through `Cover`, which `Flight/Camera/CameraController.cs` calls
every frame until it reports black and then cuts. A black nobody holds clears on the next frame, so a
dropped request cannot leave the headset dark. Both durations are TUNE. Pinned by
`CSVM.Tests/XrComfortTests.cs`.

## src/Display/PanelFocus.cs
`Strip(subtree, who)` makes every control under a panel unfocusable and logs the tally, the
invariant every panel hosted in a flight session must hold. A focused button answers Space with
"press me again", so the pilot's fire key re-fires the last stepper instead of the guns and the
arrow keys walk the focus chain instead of reaching the aircraft or the lab's orbit camera.
