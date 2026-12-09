# Generated worlds, the ridge-and-valley biome

**ACTIVE PLAN** (written 2026-12-03). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

**Status.** Every item has landed but the dam, which is parked on the branch `ap-f17` (decision 85).
C29, F15, F17, G18 and G19 keep their open notes, G20 names the open issues and the owed checks at the
controls, and the branch reaches main with the career milestone.

This plan builds the second biome no chapter shows: the Ridge-and-Valley Appalachians of Pennsylvania
and Virginia in the 1930s. Long parallel forested ridges stand over narrow valleys, a river breaks
through the ridges at water gaps, a rail line follows it, and coal towns, farms, lumber camps and
pirate hideouts lie in the valleys. The user's goal is an AA experience: this biome is the test of how
far a generated biome's quality can be taken, so it pushes the forest, the atmosphere, the water and
the models' detail beyond what the Plains reached. It follows
[`generated-biomes.md`](generated-biomes.md)'s look-brief route, with the Plains as the worked example.

Four pieces of machinery do not exist yet and are built here so that every biome can use them: a
world-space line layer (rivers and rails, from #452), inland water at its own level, a forest cover,
and a biome's own sky and light (#454). It also builds our own explosion, fire, smoke and debris
effects (#455) and our own flak battery (#470), since no chapter lends this biome anything that is
seen. #452, #454, #455 and #470 were open on GitHub when this was written, and a read-only survey found
no line code, no inland water, no sky key and no generated flak in the tree.

Out of scope: a graded road network (it stays in #452), moving trains, new career job kinds (recon
#471, smuggling run #472 and rescue #473, filed in this session), strip mines and quarries, overcast and
night skies, a finer ground mesh than the 64 m quads, and destroying the viaduct, the tunnel or the dam.
The work lives on the `genworld` branch and reaches main only with the career milestone; nothing lands
on main.

## Milestone goal

- `--stage=generated:appalachia,<seed>` lays four to six parallel ridges 250 to 350 m over their
  valleys, a river that crosses them at water gaps with creeks joining it, and a rail line along it.
- The ridges carry a continuous early-autumn forest, 3D trees up close and a merged canopy far off,
  opened by cut-over slopes; the valley floors carry farms, meadow and towns.
- The biome has its own sky and light in two states, a hazy afternoon and a morning with mist in the
  valleys, and its river and reservoir read as water with reflections, shallows and rapids.
- Coal towns with spoil heaps, valley farms, lumber camps and pirate hideouts with a dirt landing strip
  stand in it, built from generated models with public-domain photo materials, each with a wreck and a
  far stand-in. No chapter lends a model: the trees, the flak battery and the sortie's dump are
  generated too, and they burn, smoke and break up with our own effects.
- Three set pieces: a viaduct at the water gap on every world, a rail tunnel through a ridge on about
  two worlds in three, a dam and reservoir on about half. A plane can fly through the arches and the
  tunnel.
- Missions route through the valleys and gaps and name the set pieces, towns and hideouts; Bluefield's
  board offers the biome's contracts, and every career job flies over it.
- The desktop at 5120x1440 with Enhanced and Rich sets the look; the Steam Deck holds 16.6 ms on the
  same options by drawing less.
- The desert's, the islands' and the Plains' worlds do not move.

**The new machinery is generic, the content is this biome's.** The line layer, the inland water, the
forest cover and the sky keys are profile groups that lay nothing in the other biomes and that a later
biome can turn on (rails in the Mojave or the Dust Bowl). No other biome is given lines, forest or a
sky in this plan.

## Decisions (2026-12-03)

| # | Question | Decision |
|---|---|---|
| 1 | Lines (rivers, rails, roads) | **Rivers and rail**, built as a world-space line layer first. The user: "this should be generic enough to reuse it in other biomes. Rails could be used in the mojave or dust bowl too". Roads stay dirt tracks painted near towns; moving trains are later work |
| 2 | Season | **Early autumn**: mostly green ridges turning rust, ochre and red on the upper slopes, darker pines on the crests, pale pasture and stubble in the valleys |
| 3 | Where the AA goal pushes | **Forest, atmosphere, water, and model quality and detail.** A finer ground mesh was offered and not picked |
| 4 | How models are made | **Our generator scripts with CC0 photo materials** (Poly Haven) for timber, brick, corrugated iron and coal, more geometry, baked shading and dirt; every model, wreck and far stand-in from one script |
| 5 | Ridge scale | **Tightened**: full height (250 to 350 m over the valley), a ridge every 2.5 to 4 km, four to six a world, floors 600 to 1,500 m wide; the brief's elevation data sets the exact numbers |
| 6 | Frame budget | **Desktop sets the look, the Deck scales down**: the Deck holds 16.6 ms on the same options with fewer near trees, a shorter 3D tree band and simpler water. Each phase reports both machines, and the user judges the reduced tier on the Deck |
| 7 | Set pieces | **Viaduct at the water gap** (arches wide enough for the largest plane), **rail tunnel through a ridge** (flown through), **dam and reservoir** (a lake at its own level, a powerhouse and pylons below) |
| 8 | Set-piece odds | **Viaduct on every world, tunnel on about two in three, dam on about half**; a world can hold all three |
| 9 | Settlement | **Coal towns** (mine head and tipple, company-house rows, a store, a church, spoil heaps, a rail siding), **valley farms** (stone farmhouses, bank barns, pasture, corn and hay in irregular strips, fencerows), **lumber camps and cut-over slopes**, **pirate hideouts at dead mines with a dirt landing strip**. No strip mines or quarries |
| 10 | Water | **One main river 60 to 120 m wide with creeks** down the side valleys; shallows and rapids in the gaps; the dam closes one valley on its course |
| 11 | Atmosphere | **Hazy afternoon** (the default, and the montage look) **and morning valley mist** (crests clear of the mist, smoke rising through). A career sortie rolls one |
| 12 | Destruction | **The landmarks stand, their works are targets**: the dam's powerhouse, transformer yard and pylons, the signal box and water tower at the viaduct, parked rolling stock, the tunnel's portal works |
| 13 | Missions | **Existing jobs, routed through the valleys**: patrols down the valleys and through the gaps, circuits round the set pieces, strikes on a hideout or a set piece's works, ground defences of a coal town. Recon, smuggling and rescue are #471, #472 and #473 |
| 14 | Port | **Bluefield**: Coal (a new trade good) and Liquor cheap, Medicine and Machine Parts dear; region Manhattan; its nation is the atlas polygon it stands in |
| 15 | Borrowed models | **None. Every model is built new for this biome.** The user: "Dont use C1 as borrowed chapter, rebuild the models new for this". No chapter lends a tree, a building, a flak gun, a sortie target or a water tower; the trees, the flak battery (#470) and the sortie's dump are generated |

## Brief verdicts (A1)

| # | Question | Decision |
|---|---|---|
| 16 | Pictures | **All 44 kept**; the subjects with no picture (a still, a dirt airstrip, a supply dump, a burning spoil heap, a log pond, an Appalachian cut-over slope) are judged against the brief's descriptions |
| 17 | Height, spacing and floors together | **The floor is capped by the spacing**: ridges 250 to 350 m (300 typical, varying about 40 m along a ridge), 2.5 to 4 km apart, a floor no wider than the spacing minus 1,700 m (minus 2,000 m for a 350 m ridge), so every flank stays within what the real ridges reach |
| 18 | Forest make-up | **Oak forest with dead chestnuts**: oaks 40 %, maples 15 %, hickory 10 %, tulip poplar, birch and others 10 %, pines 12 %, hemlock 8 %, grey chestnut snags 5 %; red held to about a seventh of the crowns |
| 19 | Host chapter and effects | **C2 underneath with nothing of it seen, and our own effects too** (#455): explosions, fire, smoke and debris are built for this biome. Sounds, the zeppelins and the mission scripts stay the original game's |
| 20 | The remaining points | **Signed as proposed**: the name `appalachia`; a ridge heading per world from the seed; asymmetric ridges, the steep side the same way round on a world; crests 130 to 320 m broad; a water gap 180 to 300 m wide at the river and 600 to 900 m at half height; up to two saddles a ridge, 150 to 250 m deep; pines on dry crests and hemlock in hollows; static destructible hoppers, boxcars and a locomotive at the sidings; ground about 60 % forest, 15 % meadow, 12 % fields, the rest rock, water and built |

## Later verdicts

| # | Question | Decision |
|---|---|---|
| 21 | Which effects E22 replaces | **Only the effects of the biome's own models.** The user: "only the effects for the models now. Planes i would do globally for enhanced graphics later". A shot-down plane's explosion and the weapon effects stay the original game's over this biome; #495 holds the global rework |
| 22 | Does the ridge land's shape pass | **Pass, keep building.** Judged on B3's montage and relief maps, bare of forest and water. The steep flanks stay at 0.30 to 0.41 against the real 0.21 to 0.31 |
| 23 | What happens with the sandstone patches and the missing talus | **Decide once the forest stands.** The rock is judged in the forested shots (C8), and a fade layer over the ground squares is built only if it still reads as slabs |
| 24 | The river's layout: trellis or staircase | **Keep the trellis:** long valley reaches and two water gaps a world |
| 25 | Does the inland water pass | **Pass for now, judge again with forest.** The sun's disc on calm water is fixed in passing; the final verdict comes with the forested banks |
| 26 | Is the forest's look in the game good enough to build on | **"Yes, build the forest cover on it."** Judged on the prototype's game frames at 5120x1440 (along a valley, banked at 300 m, straight down from 400 m) beside the Blender renders C7 was passed on. C7's pass, given on renders only, stands |
| 27 | How the forest behaves on the Steam Deck | **It follows the 3D Scenery option, and the Deck's default for this forest is Off:** canopy surface and flat card trees, aimed at 60 fps. Near and above add the 3D trees, at about 40 fps low in a valley on the Deck. The Deck's default for 3D Scenery in the chapters stays Near |
| 28 | Does the rail line pass | **Pass, keep building.** Judged on B6's game sheets with no forest. The viaduct, the tunnel portals and the dam come with the set-piece items, and the track's look is judged again once forest and towns stand around it |
| 29 | Which other biomes get a rail | **The Plains and the desert** (item B23). The user: "Island doesn't need rails (could be shipping lanes later)" |
| 30 | Do the coal-town models pass | **Pass, keep building.** Judged on E11's game sheets on flat test ground with no town placed. They are judged again standing in a town with forest, track and smoke around them |
| 31 | The rail tunnel's bore | **Both sizes, rolled per world, about half each.** A 40 m bore passes every plane (the Balmoral, 27.2 m of span, with 6.4 m a side); a 24 m bore passes the fighters and not the Firebrand, the Warhawk or the Balmoral. The user, asked to pick one: "Can we do both?". The portal's size tells a pilot which it is |
| 32 | The viaduct's height | **The rail crosses 30 m over the river** on stone arches of 40 m clear span, the Balmoral with 6.3 m a side. F17 raises the rail from B6's 20 m: about 670 m more approach at each end at the 1.5 % grade |
| 33 | Does the forest cover pass | **Pass, keep building.** Judged on C8's game frames at 5120x1440 with river, rail and rock in view, 3D Scenery on Extreme. It is judged again with towns, sky and mist, and on the Deck |
| 34 | Do the set-piece models pass | **Pass, keep building.** Judged on E13's game sheets on test ground. They are judged again placed in the land by F17 |
| 35 | How many Plains and desert worlds get a rail | **About two in three.** A world without one keeps today's ground |
| 36 | Rail or sites first on those worlds | **Rail first, sites after,** picked off its earthwork, as the Career-Mode session recommended. Sites on a railed world may move, and career's fixed-seed tests are re-pinned where the new site is sound |
| 37 | The sandstone, judged with forest round it (decision 23) | **Rework the rock's look** (item B24): a soft edge into the forest, talus at the foot, broken ledges where one striped sheet stands, and no stepped strip under 3D Scenery Off |
| 38 | The inland water, judged with forested banks (decision 25) | **Pass, with the sun-disc fix still to do.** The fix moves to D9, the sky and light item. The water is judged again with the dam's lake and the morning mist |
| 39 | How 3D Scenery Off behaves | **One Off tier on every machine, as cut for the Deck** (stand-ins to 700 m, thinned from 150 m). The user judges it on the Deck in the closing batch, and it is retuned then if it reads too bare |
| 40 | Clouds in this biome's sky | **A few scattered clouds, no cloud deck.** The user: "Add a few clouds to the sky too, no clouddeck". Both sky states (the hazy afternoon and the morning mist) keep the sky open above the ridges |
| 41 | Do the farm, lumber-camp and hideout models pass | **Pass, keep building.** Judged on E12's game shots of the three groups on test ground. They are judged again placed in the valleys by F15 and F16 |
| 42 | Does the rail on the Plains and the desert pass | **Pass, with three follow-ups** (item B25): bend the Plains line; "there are two tracks that merge, but that does not look right" (desert 17 and desert 8, where a siding leaves the line); and "there are some bright patches around the track" (desert 17, at the edge). The user: "file an issue or if its small do it now" |
| 43 | Where a biome's weather and lighting live | **In files of the biome's own, not shared with a chapter.** The user: "They independent biomes should get their own weather and lighting files not share it with a chapter". No generated biome's values sit in a chapter-keyed table. The Plains, the desert and the islands get their own files too, starting as a copy of what each borrows |
| 44 | Which direction the biome's own effects take | **Our sprites on the existing effect path, with the baked version's lighting** (the fire lighting the ground, the burst flash, soft edges, bouncing embers), judged on E22's prototype of one house three ways. The user: "reduce the dark outline of the single sprites. It looks more like multiple small explosions". The fluid-simulation flipbooks are not built on; their script and atlases are kept outside the repository |
| 45 | The hazy afternoon, first round | **A second round:** "Pull the gold back on the valley floors" and "Tame the river's sun path". The haze's colour and range stand; a bluer haze was offered and not picked. The round also gives original graphics its few clouds (decision 40) |
| 46 | Own weather for the Plains, the desert and the islands (decision 43) | **Later, as its own item per biome.** Each gets an authored weather file and a generated dome when that biome is next worked on. Until then they read the borrowed chapter's weather, which is game data and is not copied into the repository. Their lighting and cloud files are their own already |
| 47 | The hazy afternoon, second round | **One more change:** "River: more sparkle toward the sun". The yellow-green meadows and the dome's painted clouds were offered for change and not picked, so they stand |
| 48 | The river's sparkle band, third round | **Pass, land the sky.** Whether the fine sparkles shimmer in motion is checked at the controls in the closing batch |
| 49 | The biome's own effect set | **Pass, land it.** A smaller blast flash, differing columns in a burning row and a calmer fireball under original graphics were offered and not picked. Everything in motion is checked at the controls in the closing batch |
| 50 | The rail's follow-ups (B25) | **Pass, close the item.** The bent Plains line, the line through the map edge, the siding turnouts and the bed's patches are accepted from the stills |
| 51 | The sandstone's look (B24) | **Pass with a follow-up.** "why is the resolution of the seams so much lower then the rest of the textures?": the talus was drawn at the ground's 256 m repeat beside rock at 48 m. Drawn at the rock's repeat the user called it "Better. Can we bring the colors closer? it has hard edges": the talus's colours move toward the rock's and its outline fades in place of a hard cut |
| 52 | The morning mist (D10) | **Not yet.** "Reduce the fogs strength. Try to reduce the rectangles they are very visible." The mist thins, and the ground's rectangles seen through it are found and reduced |
| 53 | The vegetation along the creeks | A new item (C26): "the vegetation around creeks is very jagged, need to smooth that" |
| 54 | When the branch lands on main | After the look verdicts, through `Land.ps1` |
| 55 | The talus, blended | **Yes, land it and close B24.** The talus at the rock's repeat, blended with a soft fade, its tone between the rock and the meadow |
| 56 | The mist's strength | **A sight distance of 450 m** inside the mist, picked from 260 (judged too strong), 450, 700 and 1100 m |
| 57 | The coal towns and spoil heaps (F14) | **Pass, land and close.** Tidy house rows, towns on the flat floor, a short plume in the stills and the older brown hatched streaks near the heaps were named and not picked |
| 58 | The desert's rail share | **Leave it.** The desert lays a rail on 35 of 60 worlds, a little under two in three; `rail_share` stays, so no career-pinned seed moves |
| 59 | The mist's straight patches on the valley floor | **A floor layer, 20 m deep and 2.5 times as dense at the river.** The fog is even on every surface; the patches are ground kinds with straight borders seen through thin mist. Picked from three columns over no layer, a 25 m layer at 4 times, and softening the ground's own borders |
| 60 | The flak battery and supply dump models (E21) | **Pass.** Judged on `models.jpg` at 12 m and 30 m, healthy and wrecked, in both graphics modes |
| 61 | The mist's verdict after the floor layer | **Passed, then taken back.** "Looking at the last picture there are clearly triangles visible that is not visible without fog. in the river, and on the left side of the image there is a hard nearly vertical line in the fog", and "is the fog grid based? that could create those lines". The mist share must depend on the pixel's place alone |
| 62 | The red light under a firing flak battery in Enhanced | **Tone it down now.** A rocket's in-flight light fades in over the distance it has flown, so it does not flood the gun it leaves; chapter AA guns take the same change |
| 63 | The brown and pale blades on flat ground | **Add an item (C27) and look in the other biomes too.** "i've seen such streaks too perhaps its a general problem" |
| 64 | The mist after the smoothed ground (round 4) | **Land it, keep fixing Original.** Enhanced reads clean; under original graphics the vertical edge and the wedges at a hill's foot remain and stay in work |
| 65 | The mist after the integer hash and the canopy's fray (round 5) | **Pass, close the mist.** The looks in motion, on the Deck and in the headset stay in the batch at the end |
| 66 | The forest's outline along the marked hillside creek (C26, round 3) | **Pass, land it.** The per-pixel forest edge lands; the creek's own pale strip is asked separately |
| 67 | How a creek looks on a hillside | **Narrow, under the trees.** A few metres wide on a slope, trees to its banks, the far canopy closed over it, wider on the valley floor (C28) |
| 68 | The ground blades after the first fix (C27) | **Land it, fix the rest too.** This biome is clean; the islands' and the Plains' remaining streaks are fixed next and shown before they land |
| 69 | The narrow hillside creek (C28, first round) | **Land it, fix the meadow stretch.** The forest slope is good; the pale line across the meadow at the hill's foot and the swinging width are fixed next |
| 70 | The islands' and the Plains' edges after the diagonal fix (C27, part 2) | **Land it, close C27.** The streaks along edges become a short ragged fringe in both shipped biomes |
| 71 | The creek across the meadow at a hill's foot (C28, part 2) | **Pass, close C28.** The slate line under original graphics and the gravel triangles close up stay as open notes |
| 72 | When the branch lands on main | **After the farms.** The landing goes through `Land.ps1` once the user has ruled on F15 |
| 73 | The valley farms, round 1 (F15) | **Round 2: all of it.** A continuous patchwork along the valley in place of islands of rectangles |
| 74 | Field, crop and track techniques (F15) | **Reuse the Plains' techniques; corn and hay are shared crops.** A new feature is shared machinery a profile turns on, with no biome in its code or asset names. The larger reordering of the generator is #539 |
| 75 | The valley farms, round 2 (F15) | **Round 3: edges, crops, gaps.** No brown outline, crops that read close up, the gaps of seed 2 filled |
| 76 | The valley farms, round 4 (F15) | **Pass.** The layout, the edges, the hedges and the colours pass. Corn close up and the build time stay open |
| 77 | How a hideout's landing strip is used (F16) | **Scenery plus AI take-offs.** The engine has no physical landing. The strip is level scenery, and pirate planes at a hideout start from it with the original's scripted take-off roll. A scripted landing or a flown touchdown can follow later |
| 78 | Where zeppelins fly over this biome (G18) | **Stay over the ridges.** Hulls keep their level loops above the crests |
| 79 | Bluefield's nation, its rival, Coal's dear ports and the place name (G19) | **Keep all as built**: the Confederation of Dixie at the real coordinate, the Empire State as its rival, Coal dear at Manhattan alone, "the Pocahontas coalfield" |
| 80 | When the branch lands on main, second ruling | **Together with the performance run**, when the user says the machine is free of other sessions. It replaces decision 72's timing |
| 81 | Corn close up (F15) | **Pass, land it.** Rows 2 m apart with dark lanes, a 2.4 m wall at the field's edge and tan tassel tips. Broad leaves stay an open note |
| 82 | Where a hideout sits (F16) | **Valley floor, but remote.** The strip needs 480 m of level ground, so a hideout lies on a valley floor, with no field, farmstead or track within about 600 m and no town near. It replaces the plan's side hollows |
| 83 | Hideouts and lumber camps, round 2 (F16) | **Pass both, land it.** The lumber yard's hard rectangle and its straight track stay as open notes |
| 84 | How a hideout's reserve stands (F16) | **As built.** The first wave waits in the air; the reserve appears lined up on the strip when it is called, rolls and lifts off. Planes parked from the sortie's start, or destroyable on the ground, can follow later |
| 85 | How the dam goes on (F17) | **Park it; the viaduct and the tunnel come first.** The rail runs beside the river on every world, so a river dam drowns it. The dam built on a side creek's valley reads as a levee with a ribbon lake and fits 3 worlds in 40; it stays on the branch `ap-f17`, unmerged |
| 86 | The forest's switch distances (C29) | **A lab the user tunes in flight.** The user sees two hard rings where the tree models switch and asks for a lab to set the distances. A lab opened in flight frees the mouse and gives it back on close |
| 87 | The viaduct as built (F17) | **Land it, then fix the ends, and fix the embankment's texture.** The earth bank beside each abutment ends in a sheer face. The user on the rail embankment: "It's really low res and clashes with the world" |
| 88 | The tunnel as built (F17) | **Pass, land it.** Tunnels stand on 20 worlds in 40. The trees in a cutting, the bore's flat black roof panels and a sheer cutting side stay as open notes |
| 89 | The embankment, round 6 (F17) | **Pass, with the fine detail on the bank and the ground.** Land it, then keep an end fill out of the river where the river runs under the deck at an angle |
| 90 | The longer viaducts (F17) | **Land it.** Each deck takes the fewest bays, up to seven, with no end fill, track or raised ground over the river's water |

## ⚠ Read this before implementing anything

No claim here has been disproven yet. The evidence is uneven:

| Confidence | Items | What that means for you |
|---|---|---|
| **Traced to an exact mechanism in code, with the data that proves it** | none | |
| **Direction sound, magnitude a judgement call** | B3 | The ridge targets are measured from real elevation data (A1); how they look is the user's call. |
| **Leads only, no mechanism yet** | A2, B4 to G20, E21, E22 | Everything rests on the grilling, on `generated-biomes.md`'s recipe and on one read-only survey of the machinery. Re-read each member before building on it, and correct the recipe wherever it proves incomplete. |

**⚠ Worktree hazard.** `git stash` is repo-global and shared across worktrees, never use it in a
worktree session here; use a local commit or a file copy. Item agents run in their own worktrees.

**⚠ The four new layers are each larger than any Plains item.** Each starts with a throwaway prototype
on one seed and a montage for the user before the real implementation, so a wrong technique costs a day
and not a wave.

## What the data actually ships

What a read-only survey of the genworld tree established in this session. Each line is a lead with the
place to re-read, not a traced fact.

- **Size.** A world is 16 x 16 tiles of 1,024 m (`GeneratedWorld.cs:19-22`); no profile key changes it.
  The outer border cells repeat forever (`MapEdgeExtender`), so anything built in world space folds with
  `FoldBorder` (`GeneratedWorld.cs:817`) and a line that leaves the world must meet its own repeat.
- **Height.** Nothing clamps the ground's height; the islands' cone reaches 490 m. The sea is one flat
  sheet at y = 0, a landlocked biome keeps its land over `beach_top` (20 m), and planes fly to 2,500 m.
- **Mesh.** Heights are sampled every 32 m but the drawn and collided mesh has a vertex every 64 m with
  no level of detail (`GeneratedWorld.cs:26`, `:909-931`). A crest narrower than about 128 m cannot read
  round. Ground textures map top-down in world space; a quad steeper than 45 degrees maps on the tilted plane facing down it.
- **Fields.** `swell`, `hills`, `ridges` (the highlands) and `channels` are isotropic noise; crest lines
  wander in random directions (`Crests`, `GeneratedWorld.cs:3110-3127`). The Plains' `breaks` is the one
  directional field, a single bent line across the map at a seeded heading (`:2004-2010`). No field lays
  parallel ridges.
- **Water.** One global level at y = 0. No lake or river exists at another height; the Enhanced `Ocean`
  is built only where a sea-level sheet is (`Ocean.cs:128`).
- **Lines.** None. The Plains' tracks are an edge overlay on axis-aligned quad sides (`AddSurvey`,
  `GeneratedWorld.cs:1518-1555`). AI lanes come from the tiles' `paths` pieces (`GeneratedSites`), each
  point lifted to `lane_clearance` over the highest ground near it.
- **Forest.** Nothing covers a world in trees. The islands' jungle is a ground role that takes C3's
  painted-canopy picks; `GeneratedTrees` lays only belts and yard trees; ground cover takes `grass`,
  `crop` or `wheat`. Caps: 100 stamps a hectare (`VegetationSet.MaxDensity`), 4,096 candidates a repeat
  (`VegetationScatter.MaxPerRepeat`). C1 and C3 draw far canopy clumps (`CanopyClumps`); C4's `treeline`
  set is marked `mass` for them.
- **Sky.** A generated world takes the borrowed chapter's sky, weather and fog unchanged; a career
  sortie rolls one of the chapter's `weather.json` files. `BiomeProfile` has no fog, haze, sun or sky
  key; its `tone` darkens and warms vertex colours only.
- **What the chapters ship, none of it used (decision 15).** C1 has firs, a flak gun, a dump, a water
  tower, a scrolling waterfall and a `river2` texture; its train runs on an authored track animation the
  career does not drive. No chapter ships track pieces, mine buildings or broadleaf trees other than
  C5's `citytree`. A host chapter's own plants come with its vegetation and are dropped with
  `plants.drop_models`, as the Plains drop C2's palms.
- **Sortie models come from the chapter today.** A strike's dump and flak battery are the host
  chapter's models by name (`CareerSorties.PrefabModels`, `CareerSorties.cs:47`), and a chapter with
  no gun gets no flak (`CareerSorties.cs:136`, #470). A biome cannot yet name its own.
- **Jobs.** The board offers Patrol, Strike, Bounty, Duel, ClientDefence, ZeppelinAssault, CargoRaid,
  Escort and GroundDefence (`ContractBoard.cs:9-44`). A strike or ground defence needs the borrowed
  chapter's target models (`CareerSorties.cs:47`), ground the placer accepts, and settlements or pads
  from `SiteCatalogue`.
- **Career data.** The atlas has an `Appalachian Territory` polygon (`career_nations.json:7`).
  `GoodsKind` has no coal (`Cargo.cs:10-21`). `CareerRegion` is Hawaii, Northwest, Hollywood, Colorado
  and Manhattan.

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

Rules of this run, on top of those:

- **The look is the user's.** Every item that changes what is seen ends with a montage at the framing
  the user flies (low obliques at 30 to 150 m, a wide view, Rich on and off, both sky states once they
  exist), each shot's pose named, and waits for the verdict.
- **The other biomes do not move.** Every item that touches shared code proves the desert's, the
  islands' and the Plains' worlds byte-identical over seeds 1 to 40 before it lands.
- **New groups are inert elsewhere.** A new profile group is added to every profile with values that
  lay nothing, and new noise and placement run on their own seeded streams.
- **Both machines are measured.** An item that adds drawing reports frame time on the desktop and on
  the Deck (`ssh deck@steamdeck2`, `--ground-cover=cards`) at named poses, before and after.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, the reference

1. ☑ The look brief, signed off
2. ☑ Ground pictures and palette contact sheet

### Wave B, the land and its lines

3. ☑ Profile and tiles: parallel ridges, valleys and gaps
4. ☑ The line layer, and the river's course
5. ☑ Inland water: the river, the creeks and a lake level
6. ☑ The rail line
23. ☑ A rail across the Plains and the desert
24. ☑ The sandstone's look: soft edges, talus and ledges
25. ☑ The rail's follow-ups: a bent Plains line, the map-edge seam, the pale patches

### Wave C, the forest

7. ☑ Tree models for an early-autumn forest
8. ☑ The forest cover, and the cut-over slopes
26. ☑ The creek-side vegetation's jagged outline
27. ☑ Stretched ground edge strips on flat ground, in every biome
28. ☑ Narrow hillside creeks under the trees
29. ◐ The forest's switch rings in flight, and a lab to tune them

### Wave D, the atmosphere

9. ☑ A biome's own sky and light: the hazy afternoon
10. ☑ Morning valley mist, and the sortie's roll

### Wave E, the models

11. ☑ The generator with photo materials, and the coal-town set
12. ☑ Farm, lumber-camp and hideout models
13. ☑ Set-piece models: viaduct, tunnel portals, dam
21. ☑ Our own flak battery and sortie dump (#470)
22. ☑ Our own explosion, fire, smoke and debris effects (#455)

### Wave F, the settlement

14. ☑ Coal towns and their spoil heaps
15. ◐ Valley farms and their fields
16. ☑ Lumber camps and pirate hideouts with a landing strip
17. ◐ The set pieces placed: viaduct, tunnel, dam and reservoir

### Wave G, missions and the close

18. ◐ Valley lanes, landmarks and sites
19. ◐ The Bluefield port, and every career job flown
20. ☑ Both machines measured, the recipe updated

## Dependency and parallelism notes

A1 blocks everything. A2 then B3 is a chain, each waiting for the user's verdict. B4 needs B3; B5 and
B6 need B4. B23 needs B6, touches the line layer and the rail planner, and is announced to Career-Mode
because it moves the Plains' and the desert's ground. B24 needs C8, edits the ground's pictures and the
forest's rock margin, and runs beside no other item that edits the profiles. C7 and E11 need only A1 and run beside wave B (Blender and the vegetation generator, no
world code). C8 needs B3 and C7, and should follow B4 so the forest keeps off the lines. D9 needs B3 for
something to look at and touches no world code, so it runs beside B4 to B6; D10 needs D9 and B5 (the
mist lies over the water). E12 and E13 need E11's pipeline. F14 needs B6 and E11; F15 needs B5; F16
needs C8 and E12; F17 needs B5, B6 and E13. E21 needs E11's pipeline and is numbered out of order
because it joined the plan after the first numbering, as is E22. E22 needs E11 (the wreck pieces its
debris throws come from the generator) and should land before F14, whose spoil heaps and stacks smoke.
G18 needs wave F and E21; G19 needs G18; G20 is last.

File contention: B3, B4, B5, B6, C8 and F14 to F17 all edit `appalachia_profile.json`, `BiomeProfile.cs`
and `GeneratedWorld.cs`; never run two of them in parallel worktrees. E11, E12 and E13 share the
generator script; run them in order. Two items at a time at most, one from the world chain and one from
C7, D9 or wave E.

---

# Wave A, the reference

## A1 ☑ The look brief, signed off

**Landed.** The brief is `Z:\CSVM\.scratchKeep\appalachia-brief\brief.md`, outside the repo, with its
questions, 44 numbered public-domain or CC0 pictures (`pictures\sources.md` gives each one's source and
licence statement), a contact sheet, and the elevation script, results and one profile plot per window.
The user's verdicts are decisions 16 to 20 above.

**Verified.** The user signed it. The numbers the later items build on, from thirteen 12 km windows at
64 m spacing over the Pennsylvania and Virginia ridges (AWS Terrain Tiles of USGS 3DEP):

| Measure | Real ridges | Target |
|---|---|---|
| Crest over the valley floor | Pennsylvania median 305 m, p90 405 m; Virginia median 350 m, p90 470 m | 250 to 350 m, 300 typical, varying about 40 m along a ridge |
| Crest-to-crest spacing | 2.5 to 4.0 km at the median in seven windows, 6.4 and 7.4 km in two | 2.5 to 4 km |
| Steep flank, mean slope | 0.21 to 0.31 at the median in twelve windows of thirteen, up to 0.47 at p90 | within that; rock only on the steepest stretches (64 m slope near 0.7) |
| Gentle flank, mean slope | 0.14 to 0.23 at the median in most windows, 0.04 to 0.11 in three | the gentle side takes about 63 % of the two flanks' run |
| Crest width (within 20 m of the top) | 192 m at the median in most windows, 128 m at p10 | 192 m typical, never under 128 m, up to 320 m |
| Valley floor width | 450 to 900 m at the median in most windows, up to 1,500 m | no wider than the spacing minus 1,700 m (minus 2,000 m at 350 m) |
| Water gap | 128 to 192 m at river level (undercounted where the river bends), 640 to 960 m at half height, cutting 250 to 530 m | 180 to 300 m at the river, 600 to 900 m at half height |
| Saddles | 157 to 275 m deep | up to two a ridge, 150 to 250 m deep |
| Strike | 30 to 74 degrees | any heading per world |

The real tight sections already have a ridge every 2.5 to 4 km, so decision 5 copies real ridges and
does not squeeze them. A 2.5 km spacing with a 1.5 km floor would need flanks of slope 0.84 to 1.17,
which is why decision 17 caps the floor.

Not measured: creek widths and reliable river-level gap widths (the method reads along the strike), and
the forest's and the ground's shares, which are proposals from the literature and the geometry. No
public-domain picture was found for a moonshine still, a dirt airstrip, a supply dump, a burning spoil
heap, a log pond or an Appalachian cut-over slope; the brief describes them in words.

**Original approach (kept for reference).**

**Goal.** A brief on `generated-biomes.md`'s template that the user has signed: the land in their
words, the decisions above, proposals P1 to P6 settled, target numbers from real elevation data, and
numbered public-domain pictures with the user's strikes.

**Evidence (confidence: lead-only).** The decisions table is this session's grilling. The Plains brief
is the model: `Z:\CSVM\.scratchKeep\plains-brief\` holds its `brief.md`, `sources.md` and the elevation
script (AWS Terrain Tiles of USGS 3DEP, 12 km windows at 64 m spacing; slope across 64 m, relief within
512 m, peaks over the lowest ground within 1.5 km).

**Approach.** Reuse the Plains elevation script on windows over the Pennsylvania ridges (Tuscarora,
Bald Eagle, Blue Mountain at the Susquehanna and Lehigh gaps) and the Virginia ridges near Bluefield.
Measure ridge height over the valley, spacing, flank slope, gap width and floor width, and state beside
each what decision 5's tightening does to it. Gather pictures for: ridges from the air, a water gap, a
coal town and its spoil heaps, a tipple, company houses, a stone-arch viaduct, a tunnel portal, a
concrete dam, a bank barn, a lumber camp and a cut-over slope, early-autumn forest, and morning valley
mist. Write the brief in `Z:\CSVM\.scratchKeep\appalachia-brief\`, outside the repo. Ask P1 to P6 and
the brief's open questions one multiple-choice question at a time.
<TODO: the windows' coordinates; the picture list with source and licence>

**Model recommendation.** high. Research and judgement, no code.

**Verify.** The user signs the brief. The target table has a row per window and the tightened targets
per landform; every picture names its source and licence.

**⚠ Traps.** The reference images in `Z:\CSVM\tmp\` are watermarked stock photographs and never go
into the repo or the brief's kept set. Numbers frame the land; they settled no look question on the
Plains. A window that straddles the Great Valley measures a plain, not the ridges.

## A2 ☑ Ground pictures and palette contact sheet

**Landed.** `CSVM/data/generated_ground/appalachia_ground.py` writes fourteen kinds, 84 files at 256 px
and 1,024 px. Five take the code's roles: meadow (sand), leaf litter (scrub, the forest floor),
bedded sandstone (rock), river gravel (beach) and cinder (paved). Nine wait as world-layer grounds for
later items: needle duff, hay, corn, talus, bank mud, coal waste, red ash, cut-over ground and packed
dirt. Every file name sits in the recipe's `FILES` until B3 writes the profile; `ground_textures.py`
now treats a missing profile as empty `grounds`. Hay and corn carry rows (`ROWS` 2 and 1 m,
`ROW_FADE` 0, 0) that are gone from the first mip level on.

**Verified.** The user passed the palette and the soft grounds on the first contact sheet, asked for
the rock again ("Pass, rework the rock") and warned that the striped kinds "tend to have moire
patterns"; the second sheet's sandstone, talus, hay and corn passed ("Pass, build the land on them").
The recipe reruns to identical bytes, and the desert's, the islands' and the Plains' 114 pictures keep
their bytes after rerunning their recipes. Sheets and the moire figures are in
`Z:\CSVM\.scratchKeep\appalachia-brief\a2\`. Nothing was seen in the game.

**Owed to later items.**
- B3: the rock picture maps top-down with its beds running along world x and is never rotated
  (`GeneratedWorld.cs`, the rock UV near line 1045), so on an east or west flank the beds run down the
  slope. Rotating the rock's UV by the world's strike needs a profile key that is 0 in the other
  biomes. The sandstone's beds repeat every 190 m in a flat tiling; judge it on a long cliff.
- B3 and F15: the fields' moire was measured in a numpy model of the filtering, not in the engine.
  Show hay and corn at low grazing angles in the game. The rows are faint by choice; the row weight in
  the recipe's `field` trades visibility against moire.
- C8: the litter's colour has no brief picture behind it; judge it under the canopy.

**Original approach (kept for reference).**

**Goal.** `appalachia_ground.py` writes the biome's ground pictures, and the user has passed their
contact sheet.

**Evidence (confidence: lead-only).** The recipe interface is `ground_textures.py` (`BIOME`, `SEED`,
`GROUNDS`, `RELIEF`, `PALETTES`, `EDGE`, `GROUPS`, optional `ROWS`, `ROW_FADE`, `OVERLAYS`); the
profile's `grounds` are the code's five roles (sand, scrub, rock, paved, beach).

**Approach.** Pictures for: forest floor in leaf litter (what shows between and under the trees),
meadow and rough pasture, hay and corn stubble strips, sandstone outcrop and talus for the rock role,
river gravel and bank mud, coal waste (black culm), bare cut-over ground with brush, cinder ballast and
yard dirt, and the hideout's dirt strip. Assign each to a role or to a world layer's own `grounds`
entry as the Plains' field kinds are. Show the sheet at 256 px and 1,024 px beside the brief's pictures.
<TODO: the final list of kinds follows A1's pictures>

**Model recommendation.** high.

**Verify.** The user's verdict on the contact sheet. `python appalachia_ground.py` reruns to the same
bytes. The other biomes' pictures keep their bytes.

**⚠ Traps.** A recipe's `OVERLAYS` draw on generators seeded after its groups, so a group added later
moves their bytes: fix the group list before adding overlays. Regular patterns shimmer; lay any rows by
eye.

# Wave B, the land and its lines

## B3 ☑ Profile and tiles: parallel ridges, valleys and gaps

**Landed.** `--stage=generated:appalachia,<seed>` lays the land. `ParallelRidges` (new, under `Mech3`)
is a world-space field read by `GeneratedWorld` when the profile's `parallel_ridges` group is live: one
strike per world, ridge lines spaced by a jittered period and bent by their own noise, asymmetric
flanks with the steep side one way round, floors capped by the spacing, up to two saddles a ridge,
noses, crest knobs, a ledge under the crest on the steep side, hollows with spurs and fans, and a
rolling terraced floor whose middle line stays smooth. The ridge set shifts and bends so that large
pads and pins fall on floors, and a ridge that still meets one takes a gap through
`ParallelRidges.Cut(index, along, floor)`. The field folds at the border as `FoldBorder` does, rounded
over `fold_round`. One valley tile class at 200 m (`appalachia_tiles.py`, 29 tiles). The host chapter's
plants are dropped. `rock_turn` turns the rock picture's UV to the strike. Every new key is required in
every profile and inert in the other three.

**What B4 reads** on `GeneratedWorld.Grid`: `ParallelRidges.Along`, `Heading`, `Across`, `SteepSign`;
`RidgeLines` (index, crest points every 64 m, saddles with position and depth); `ValleyLines` (the ridge
below, floor points every 64 m running downhill, the fall); `RidgeGaps` (index, position, floor width,
half-height width); and `ParallelRidges.Cut` to open a gap for the river.

**Verified.** Seeds 1 to 8 on the 64 m grid with A1's measuring definitions: crest over floor 276 to
320 m at the median, spacing 2.9 to 3.8 km, gentle flank 0.19 to 0.22, steep flank 0.30 to 0.41 (inside
decision 5's range, steeper than A1's real 0.21 to 0.31), crest width 192 to 256 m, rock 0.9 to 2.1 %
of the land, highest over lowest ground 375 to 421 m. The desert's, islands' and Plains' meshes are
unchanged: 189 mesh hashes identical before and after. The default unit tier passes with the ridge
tests in it. The orchestrator reviewed two rounds of in-game montages and hillshades and sent the first
back for square notches where a pad's held box crossed a ridge, sandstone drawn as hard-edged slabs, and
land too smooth at low level. The user passed the shape of the land on the montage and the relief maps
(decision 22), steep flanks included. No frame time was measured and no battery was run.
Pictures are in `Z:\CSVM\.scratchKeep\appalachia-brief\b3\`.

**Open, for the verdict or a later item.**
- The sandstone still reads as pale patches about 250 m across with a chevron in the picture where the
  turned UV meets itself. It lies where it should (the ledge face and the deepest steep hollows).
- No talus lies under the rock band: laying `appalachia_talus` needs a sixth ground role or a fade
  overlay, a new mechanism either way. The same holds for every waiting world-layer ground.
- A gap asked for with floor 0 is 240 m wide at the floor and 1,000 to 1,240 m at half height with
  `gap_slope` 0.6, wider than decision 20's 600 to 900 m; that width needs a slope near 0.8, steeper
  than the steep flanks. A gap forced by a large pad is about 2 km wide (seeds 7 and 8).
- By A1's measuring definition 3 to 22 floors of about 50 exceed the cap, most on seeds 4 and 6 where
  ridges pinch; by the field's own floor none do.
- Faint rings remain in the border block's corners. C2's fog hides the next ridge; D9 owns the sky.

**Original approach (kept for reference).**

**Goal.** `--stage=generated:appalachia,1` lays four to six parallel ridges at the brief's height,
spacing and slope, with rounded crests, level valley floors, and low points where a river can cross.

**Evidence (confidence: lead-only).** No existing field is parallel (survey, Fields). The recipe prefers
a world-space field over tile classes, and the Plains run one plain tile class under fields.

**Approach.** The targets are A1's table and decisions 17 and 20: asymmetric ridges with the steep side
the same way round on a world, the floor capped by the spacing, up to two saddles a ridge. One valley
tile class at a height well over `beach_top`, and a new directional ridge
field as a profile group that lays nothing in the other profiles: a strike heading drawn from the seed,
ridge lines spaced by a jittered period across the strike, each line bent by low-frequency noise along
its length so ridges curve, pinch, merge and end in noses, a rounded crest profile with a flank slope
from the brief, and crest height varying along the ridge. Gaps are not cut here; B4's river cuts them,
but the field exposes each ridge's line and its lowest saddles for B4 to read. The rock role draws on
the steepest flanks only. Report a table of now against the brief's targets, steepest slope checked at
the 32 m samples.

**Model recommendation.** max. New field maths in the shared grid, with the fold at the border.

**Verify.** The slope, relief and spacing table against A1's targets on seeds 1 to 8; a montage (wide,
down a valley at 100 m, across the ridges at 300 m) for the user's verdict; the other biomes
byte-identical; `RunTests.ps1 -Quick`.

**⚠ Traps.** The ridge lines must fold at the border so the repeated edge matches. A crest under about
128 m across facets on the 64 m mesh. Pins (the airfield, pads) must be held level as every field holds
them. Spawn is over the grid centre at 600 m, which a 350 m ridge on a 250 m floor reaches; raise
`spawn_altitude` or keep the centre in a valley.

## B4 ☑ The line layer, and the river's course

**Landed.** `GeneratedLines` (new, under `Mech3`) is the world-space line layer, driven by the profile
group `lines` and inert in the other three biomes. A line is a list of points 16 m apart, each with a
position, water height, width, flow direction, metres from source, valley-floor width and a gap flag; a
creek records the line it joins and where. On this biome the planner lays one main river as a trellis:
it follows a valley, turns through a water gap, and follows the next valley, turning back after most
gaps. Each gap sits at the lowest crest of its window and is cut by `ParallelRidges.Cut` with a 300 m
floor and rock walls at slope 1.4. In the river's valleys the floor is regraded to pools with an 8 to
14 m rapid at each gap. The ground is carved to a bed 2.5 m under the water, and a creek gets a
shallow swale. The bed draws as a ribbon in 16 m parts that lie exactly on the ground mesh and are
clipped to the distance from the line, in river gravel fading into bank mud. `--dump-generated-map`
draws the lines.

**What B5, B6 and F17 read** on the grid's `Lines`: `All`, `River`, `Gaps`; `WaterGap` (ridge, metres
along the river, crossing point, drop, the cut, and `Bench`, the room left for a rail beside the water);
`Nearest`, `DistanceTo`, `At(line, along)` for water height, width, direction and floor width;
`Crossings(a, b)`; `Narrowest(line, rise)` for a dam site; `Near` and `OnBed` for placers.

**Verified.** Seeds 1 to 8: the main river is 19 to 31 km long with two gaps on every seed; total fall
21 to 31 m, 73 to 86 % of it within 300 m of the gaps; water never rises downstream; width 46 to 120 m,
0.7 times that in a gap; 8 to 10 creeks a world. A gap is 200 to 240 m wide at river level and 624 to
792 m at half height (decision 20: 180 to 300 m and 600 to 900 m), cut 250 to 333 m deep; one gap on
seed 3 reads 1,312 m at half height where its shoulder is low. The other biomes' 189 mesh hashes are
identical before and after. The line and ridge tests pass in both tiers, and the default unit tier
passes on the merged tree. The orchestrator reviewed the map views, hillshades and in-game shots of
seeds 1 and 2. The user keeps the trellis as built, long valley reaches and two gaps a world, over a
staircase that crosses each ridge in turn (decision 24). No frame time was measured, the ribbon's build cost per chunk is unknown, and no
battery was run. Pictures and the full table are in `Z:\CSVM\.scratchKeep\appalachia-brief\b4\`.

**Open, for B5 and later.**
- With no water the ribbon reads as a gravel road; B5 owns the surface.
- In the river's valleys `ParallelRidges`' `ValleyLines` still take their direction from the field's
  own floor fall, so they can point upstream there. Readers of a valley's fall use `Lines` on a river
  valley until that is reconciled.
- One or two creeks a world run off the map down valleys that never meet the river.
- No three-gap course passes the rule that a gap needs a full ridge 1,500 m either side.
- Placers of ground cover and trees must keep off the bed with `OnBed`.
- A gap's bench is 190 m from the river's middle to the floor's far edge by the plan, not measured on
  the ground.

**Original approach (kept for reference).**

**Goal.** A world-space line layer exists as a generic profile group, and on this biome it lays a
river course that runs down a main valley, crosses two or three ridges at water gaps and takes creeks
from the side valleys, with the ground carved to its bed and each gap cut through its ridge.

**Evidence (confidence: lead-only).** #452 asks for a network layer laid in world space, as the pads
and the survey grid are, that grades the ground and carries its own mesh or mask, because a line crosses
quads at any angle and the ground textures one quad at a time. No line code exists (survey, Lines).

**Approach.** A line is a polyline with a kind (river, creek, rail), a width and a grade rule, laid on
its own seeded stream after the fields and before settlements. The layer offers: routing over the height
field (a cost of climb and turn, with the river taking the lowest path and crossing a ridge at its lowest
saddle), grading (the river carves a bed and widens each gap into a notch with steep rock sides; a rail
grades cuts and fills within a maximum grade), a ribbon mesh or mask per line that follows it across
quads, and read-only access for the placers, lanes and missions. This item builds the layer and the
river and creek courses with their carving; the water surface is B5 and the rail B6. Start with a
prototype on one seed that draws the course as a flat ribbon, for the user's verdict on the layout.
<TODO: routing algorithm and the mesh-against-mask choice, settled by the prototype>

**Model recommendation.** max. The plan's largest piece of new shared machinery.

**Verify.** A map view and low obliques of the river course and two gaps on seeds 1 to 8; every world
has at least one gap; the course descends monotonically; the other biomes byte-identical with the group
at its inert values; unit tests for the routing and the fold; `-Quick`.

**⚠ Traps.** The world repeats at its border, so a river that leaves must meet the repeat at the same
height and place. A river needs to descend, and the valley tile class is level: the carve has to create
the fall. A gap's carve must not undercut a pin. Do not paint quads for a line.

## B5 ☑ Inland water: the river, the creeks and a lake level

**Landed.** `GeneratedWater` (new, under `Mech3`) lays a water ribbon on every line of the layer, cut
into 1,024 m cells that share one vertex pool. Each vertex carries the flow's seconds along the line, so
the surface runs downstream and faster where the water is narrow or falling. The river has a shader of
its own that borrows the ocean's time, atmosphere, fog, terrain-shadow and specular terms; the ocean
is a camera-centred sheet at sea level and was left alone. Under Enhanced with water quality `waves` the
water is tea-brown over the shallows grading to deep olive, reflects sky above a per-vertex horizon
taken from the valley's flanks and dark hillside below it, carries wind patches and glassy slicks, and
at each gap breaks into two or three ledges with a dark tongue, broken white water, rocks and trailing
foam. The plain tier (the basic graphics mode and the Deck's default `flat`) draws one scrolling foam
texture with the depth tint and the white water. The river's width swings by 40 % over about 500 m
(`width_swing`, `width_metres` in the `lines` group), each bank wanders, bends carry point bars, wide
reaches carry a mid-channel bar, and the course meanders more on wide floors. Creeks read dark with
glints. `Lines.Flood(dam, level)` floods a valley to a level as a lake that follows the ground's
contour; `--debug-lake[=metres]` shows one behind the river's narrowest reach.

**What a plane meets.** Each cell's wet triangles are a collider tagged as sea water, so the water
crash, bullet splashes, the AI's ground rays and the radar altimeter read inland water through the
sea's own path. None of these was flown or fired in a session.

**What F17 and D10 read.** `Lines.Narrowest(river, rise)` for the dam point; `Flood` before the water
is built, returning the lake's level, dam, span and wet cells; `Lakes`, `LakeAt(x, z)`, `WaterAt(x, z)`
and `OnBed`, which now covers lakes. In a regraded river valley `ParallelRidges`' `ValleyLines` split at
the floor's lowest point into two downhill lines, so they agree with the river.

**Verified.** The sea is unchanged: fixed-pose screenshots of an islands world and of C3 against a
build of the commit before differ by 0 pixels. The other biomes' 189 mesh hashes are identical. The
water, line and ridge tests pass and the default unit tier passes on the merged tree. The water adds
about 30 to 40 thousand primitives and 30 to 60 draw calls at a low pose on seed 1. The orchestrator
reviewed two rounds of montages and sent the first back: it read as a canal of constant width in one
grey-blue, with rapids as long straight stripes. The user passed it as a first version, to be judged
again once the forest stands on the banks (decision 25). No frame
time was measured, nothing was run on the Deck, and no battery was run. Pictures are in
`Z:\CSVM\.scratchKeep\appalachia-brief\b5\`.

**Open, for the verdict or a later item.**
- The reflected bank is one dark olive, not a mirror of the bank; the forest on the banks (C8) will do
  most of what is missing.
- The sun's highlight can show as a bright disc on calm water at a grazing angle (seed 2, the calm reach
  from 300 m).
- From 300 m up a ledge's white water reads as a soft bar across the channel.
- A grey gravel margin runs parallel to the banks in the carved channel from 40 m.
- The plain tier keeps the engine's sky reflection and stays silver-grey.
- The rich water turns the engine's ambient light off; that was judged only under this biome's borrowed
  sky, and D9 changes the sky.
- Water stops at the map's edge and is not repeated past the grid. The cells have no cull of their own
  beyond the far clip.
- B4's figures for the course predate this item's meander and width values; the gap figures stand.

**Original approach (kept for reference).**

**Goal.** The river and creeks carry water that reads as flowing, with reflections, shallows and
rapids at the gaps and banks that blend into the ground, and the layer can hold a level lake for F17's
reservoir. The Deck draws a simpler water inside its budget.

**Evidence (confidence: lead-only).** One water level exists, at y = 0, and the Enhanced ocean is built
only on a sea-level sheet (survey, Water). The water's textures are generated; no chapter's are used.

**Approach.** A water surface mesh along each river line at the bed's level plus a depth, descending
with it, and a level polygon for a lake. Read `Ocean.cs` and its shader before choosing between reusing
it at another height and a river shader of its own with a flow direction. Shallows and rapids come from
depth and gradient: paler water and gravel bars where shallow, white water where the fall is steep. The
basic graphics tier gets a plain scrolling texture. Collision treats inland water as the sea is treated.
Prototype one reach and one gap first, for the user's verdict, on the desktop and on the Deck.
<TODO: the water technique and what a plane does on touching inland water, settled by the prototype>

**Model recommendation.** max.

**Verify.** A montage of a calm reach, a gap's rapids and a creek mouth, low and from 300 m, in the
default sky; frame time at those poses on both machines; the islands' sea pixel-identical at fixed poses;
`-Quick`.

**⚠ Traps.** Rule out the rig before calling a regression: a one-frame suite capture drew differently
from a live launch on the Plains. A sea-level assumption may sit in code that reads "water" (surf,
stones' `DryAbove`, the beach rule); grep for y = 0 uses before placing water higher.

## B6 ☑ The rail line

**Landed.** A rail is a second kind of line on the line layer (`LineKind.Rail`, `GeneratedLines.Rail`),
planned by `GeneratedRail` at the end of the carve and drawn by `GeneratedTrack`. A single track runs
beside the river's longest run, 90 m off the water's edge and 3 m over the water, within a 1.5 % grade
and a 300 m radius. Through a gap it keeps to the wall side of the floor, 6 m over the water. It changes
bank once a world, about 450 m below a gap, and that crossing is the viaduct's span; on a seeded two
worlds in three it cuts a straight chord through a ridge nose where the river loops, which is the
tunnel's span. Both spans are recorded and left without track for F17. The ground within 92 m is cut
and filled toward the grade and never stands over the rail outside a tunnel; a fill keeps 64 m off any
line's water so it cannot dam a creek. Creeks are crossed on deck-girder bridges of 12 m spans: an open
timber deck on two dark plate girders, on battered stone piers and abutments, built from boxes in
`GeneratedTrack`. The track is a ribbon with a dark tie-and-cinder middle, pale ballast slopes and two
rails drawn at least a pixel wide past 300 m; the ties fade into an averaged far picture once a pixel
spans a fifth of the tie spacing, and the ribbon widens with distance so the line holds a pixel.
Telegraph poles stand every 45 m on the side away from the river, visible to 1,500 m. Two to four level
sidings of 200 to 400 m a world are recorded for F14. `rail_textures.py` generates the two pictures. 17
keys (`rail_*`, `siding*`, `rail_texture`) join the `lines` group, inert outside appalachia.

**What F14, F17, E13 and C8 read.** `Rail.Sidings` (middle, heading, length); `Rail.Viaducts` (ends,
headings, the rail's height, the water's height, the river's width; every one is 400 m long with the
rail about 20 m over the water); `Rail.Tunnels` (both portals' positions, headings and heights, 544 to
1,376 m); `Rail.OnBed`, `Near` and `Nearest`, folded into `GeneratedLines.OnBed` and `Near`, so trees
and stones keep off the formation. The track's collider carries the ground's surface id.

**Verified.** The other biomes' 189 mesh hashes are identical. Seeds 1 to 8: 15 to 29 km of rail, grade
1.50 %, radius 305 m or more, no point under water, one viaduct on every seed, a tunnel on six (seed 5
offers no chord, seed 7's roll fell no), two to three sidings, three to five creek bridges.
`GeneratedRailTests` holds the limits, the dry bed, the dam check against a rail-free world, a bridge
or span at every crossing, the ground never over the rail, and the viaduct's bounds in the default
tier, with a sweep of seeds 1 to 8 in the release tier. The default unit tier passes on the merged tree.
On seed 1 the track is 49 thousand triangles and 432 poles, and adds about 30 draw calls and 50 to 63
thousand primitives at a low pose. The orchestrator reviewed two rounds of montages and sent the first
back: no viaduct on any seed, the track on the flat floor in the gaps, a track that read as a grey
road and vanished by 1.5 km, pale concrete bridges. The user passed the rail as a first version
(decision 28). No frame
time was measured, nothing was run on the Deck or in a headset, and no battery was run. Pictures are in
`Z:\CSVM\.scratchKeep\appalachia-brief\b6\`.

**Open, for the verdict or a later item.**
- The viaduct and tunnel spans are gaps in the track until F17. A viaduct's ends stand 10 to 22 m over
  the ground and draw as raw earth banks; where a portal has only about 10 m of cover (seed 1's far
  portal) the track stops in a meadow.
- Every viaduct is exactly 400 m: the cap sets it, not the land.
- ~~The stone-retained drop toward the river in a gap barely shows~~; F17 draws a gap's fill as an earth bank.
- No telegraph wire. The piers are plain grey stone.
- The bridges are boxes built in code, not models from the generator; E11's pipeline can replace them.
- A plane meeting the track, trees and stones keeping off the bed in a drawn world, and the original
  graphics mode were not checked.

**Original approach (kept for reference).**

**Goal.** A single-track rail line follows the river through the gaps on a graded bed with ballast,
ties and rails, bridges the creeks, and leaves sidings where F14's towns will stand, built on the line
layer so another biome can lay one.

**Evidence (confidence: lead-only).** No chapter ships track pieces (survey, What C1 can lend). Decision
1 asks for a layer other biomes reuse.

**Approach.** Route the rail on the line layer beside the river with a maximum grade and a minimum curve
radius, cutting and filling the ground. Draw it as a ribbon mesh with a generated ballast-and-track
texture near and a thin dark line far. Small creek bridges are a generated girder model placed by the
layer. Mark on the line where it must cross the river (the viaduct's place, at a gap) and where it meets
a ridge with no gap near (the tunnel's place), and leave both spans unbuilt for F17. Sidings are short
parallel spurs at flat reaches.

**Model recommendation.** high.

**Verify.** A montage along the line at 50 m and from 300 m; grade and curve limits met on seeds 1 to
8; the line never under water or through a pin; the other biomes byte-identical; `-Quick`.

**⚠ Traps.** Two lines in one narrow gap (river and rail) need room: the gap's carve in B4 must leave a
bench for the rail. Rail texture rows are a regular pattern and will shimmer at a distance; fade to the
far line by distance band.

## B23 ☑ A rail across the Plains and the desert

**Landed.** The Plains and the desert lay a single-track rail from one map edge to the opposite one on
about two worlds in three (decision 35), drawn and graded by B6's track, earthwork and girder bridges.
The islands lay none. A profile's `rail_route` picks the planner: `river` (this biome, B6's route
along the river), `open` (the Plains and the desert) or `none`. The open route (`RailRoute.cs`,
`GeneratedRail.PlanOpen`) is a corridor search over a 128 m lattice between two opposite edges,
simplified to corners and refined at 640, 320 and 160 m. It prices cut, fill, depth, washes and
corners, and bars pins, large pads, water and the sea. The profile is a grade-held running mean with
wash floors as low limits, the sidings levelled and vertical curves smoothed in. The Plains' line is
close to one tangent (`rail_curve` 2,000 m, grade 1.2 %); the desert's bends round the plateau walls
and buttes (800 m, 1.5 %). Each has its own track picture from `rail_textures.py`: cinder and weeds
on the Plains, bleached ballast and ties with drifted sand in the desert. The new key `rail_skirt`
holds the tints of the ballast edge, of a fill and of a cut, and every profile carries it.

**What later items read.**
- The rail is laid before the pads and after the butte and the mesas (decision 36), so the line
  routes round a landform and the sites are picked off its earthwork. On an open-route world
  `GeneratedSites` refuses a ground site within `RailClear` (40 m) of the line, and a field quad or
  a settlement keeps off the earthwork through `SettleClear`. Both apply to open-route worlds only.
- A wash or a creek is crossed on B6's girder bridge; on the Plains these run 12 to 17 spans of 12 m.
- Where the land forces it, a deep run of at most 1,500 m and 25 to 55 m deep is recorded in
  `Rail.Viaducts` and left without track or fill, as B6 leaves this biome's, and a cut over 30 m deep
  becomes a tunnel. A course that needs more than 1.2 km of spans or a span over 55 m deep lays no
  rail, which is why the desert's `rail_share` is 0.85 and the Plains' 0.67. No item places the kit
  on the desert's recorded spans or opens its tunnels; F17 covers this biome only.
- Two to four level sidings are recorded per line, on one seeded side shared with the telegraph
  poles. Nothing stands on them; a settlement item of those biomes reads them.
- The Plains' dry rivers are too shallow for E13's stone arches: 38 wash crossings over seeds 1 to 20
  are 128 to 384 m wide and 3.7 to 9.5 m under the formation, and the kit's arch springs at 23 m. A
  low stone variant would be new models with shorter piers on a pitch of 20 to 25 m. The Plains'
  breaks are 40 to 80 m deep and would take the kit, but the planner runs along them and crosses none
  in 60 seeds.
- `GeneratedSettlements.Site.Approach` refuses a section track anywhere under a barn's passage. The
  earlier test skipped the barn's own footprint, and a barn stood on a track on Plains seeds 2 and 39.

**Verified.** On the merged tree the default unit tier passes (10,081) with the release tier of the
generated-world, forest, model and career classes (18), and the engine suites `generated-models` and
`career-zeppelin-heights` with no engine error. The 189-line mesh hash against the forest's landing:
the islands identical on all 40 seeds; the Plains differ on 32 railed seeds, on seed 39 (the barn) and
in seed 26's pinned column; the desert differs on 25 railed seeds and in the pinned columns of 9 whose
rail is laid only with pins; the desert coast on 15 railed seeds and seed 36's pinned column; every
other line identical. Railed worlds over seeds 1 to 60: Plains 42, desert 38, desert coast 21.
`GeneratedOpenRailTests` holds the grade and radius limits, the line out of the sea and off pins and
large pads, the ground never over the track, a bridge at every wash, a viaduct's ground untouched, the
sidings level, the sites off the earthwork, and the share. Career's pins pass unchanged
(`CareerGeneratedWorldsTests`, `CareerCoopTests`, `OriginalLogbookTests`, `GeneratedSitesTests`);
both raid worlds of `career-zeppelin-heights` are railed and every keel clears. This biome's solved
state (heights, rail, trees, sites, objects, pads) hashes the same before and after on seeds 1 and 2.

**Open.**
- The user passed the rail with three follow-ups (decision 42), which B25 built.
- The desert coast lays a rail on 21 of 60 worlds, well under two in three: its shorelines and
  walls decline most courses.
- A `--det` frame of this biome is not pixel-stable: two runs of one build differ in about 40
  pixels on tree and water edges, and the frames before and after this item in 182. No golden names a
  generated stage. The cause is not found; the forest's workers are the first suspect.
- The Plains' line is faint from 300 m and gone by 1.5 km, and under original graphics the desert's
  ballast edge is a bright cream against the Enhanced grey.
- The desert's recorded viaduct spans and tunnels are gaps in the line until an item builds them.
- Not seen on the Deck or in the headset.

**Original approach (kept for reference).**

**Goal.** The Plains and the desert each lay a single-track rail across open ground on a route of
their own, drawn and graded by B6's track and earthwork. The islands lay none (decision 29; shipping
lanes are their later counterpart and are outside this plan).

**Evidence (confidence: traced).** The track, the earthwork, the creek bridges, the siding records, the
map drawing and the bed query read only a rail line's points and the profile's `rail_*` keys, which
every profile already carries. The route does not travel: the line layer is planned only where the
biome has the parallel-ridge field (`GeneratedLines.cs:294`), and `GeneratedRail.Lay` returns nothing
without a river (`GeneratedRail.cs:154`), because the route is the river's course offset to one bank.
This is a reading of the two entry conditions and the planner's inputs; no rail has been laid on
another biome.

**Approach.** Lift the ridge condition off the line layer so a biome with no ridge field can hold
lines. Give the rail a second route planner, picked by the profile, that needs no river: it joins two
points on opposite map edges through one to three waypoints (flat reaches for sidings, a pass between
the desert's mesas, the Plains' gentlest ground), within the grade and radius limits, keeping off pins,
large pads, water and the sea, and smoothed to long tangents. A dry wash or a creek it meets is bridged
by B6's girder bridge. Record the sidings as B6 does, for a later settlement item of those biomes. The
desert's track takes a ballast and tie tone of its own from its profile. A profile's `rail_share`
keeps the rail off a share of worlds.
The rail is laid first and sites are harvested after it, off its earthwork: `GeneratedSites` reads flat
pads, settlements and landmarks from the built world, so a rail that yielded to sites would need them
before the terrain is final (decision 36). About two worlds in three lay a rail (decision 35); a world
whose roll lays none keeps its ground. The rail is not kept off the seeds career pins; those tests
should cover railed worlds.

**Model recommendation.** high.

**Verify.** A montage along the line on two seeds of each biome; grade and radius limits and the dry
bed on seeds 1 to 8 of each; the islands' meshes byte-identical, and the Plains' and the desert's
identical on a seed whose roll lays no rail; the release tier of the generated-world classes; the user's
verdict. Career's pins on these biomes are run on the merged tree, and Career-Mode is told which moved:
the engine suite `career-zeppelin-heights` (two cargo raids over `generated:plains`, world seeds
1357640977 and 892308632, each hull's keel clear of the ground along its route),
`CareerGeneratedWorldsTests` (desert seeds 1, 5 and 1234), `CareerCoopTests` (desert seed 41),
`OriginalLogbookTests` (desert seed 5) and `GeneratedSitesTests` (desert 1 and 3, desert-coast 3). No
golden shot names a generated stage. A moved expectation is re-pinned where the new site is sound.

**⚠ Traps.** The rail's earthwork moves the Plains' and the desert's ground, so their mesh hashes and
any golden shot over a railed seed change: this item replaces the "other biomes byte-identical" proof
for those two, and Career-Mode is told before it lands, since its ports and sorties stand on those
worlds. A site, a pad's approach or a zeppelin mooring placed before the rail must not end up in a
cutting. The many-seed sweeps live in the release tier, which a `Tier!=Release` run does not include.
## B24 ☑ The sandstone's look: soft edges, talus and ledges

**Landed.** The user passed it with the talus reworked (decisions 51 and 55). A sandstone face is its own piece of ground (`RockFace.cs`),
turned on by the profile group `rock_face`, which the other three profiles carry at zero.
- **The outline leaves the quads.** A 64 m quad the rock's outline crosses is cut into cells of
  `cut_metres` (21 m, three a side), and the outline is frayed by noise (`fray`, `fray_metres`), so
  no drawn run of it follows a quad line for more than 66 m on seeds 1 and 2. This holds at every 3D
  Scenery setting, since it is ground and not trees.
- **A face breaks into ledges.** Tiers of unequal height (0.5 to 2.1 times `ledge_height`, 15 m)
  step at knots every `knot_metres` along the strike and pinch out on a quarter of them, so bands
  never run parallel for long. A share of knots (`bench_keep`) carries a narrow bench
  (`bench_share` of the tier) drawn as rock under a scrub fringe; the forest keeps a bench to 0.12 of
  its cover, so a bench holds a few trees and never a stand.
- **The rock is mapped on a tilted plane down the fall.** `RockFace.Fall` picks, per quad, which of the
  strike's four headings the land drops along, and `RockFace.Map` projects on a 45-degree plane facing
  that way, so the picture's stretch stays between 1 and 1.41 within a heading and 2.13 at worst on
  seed 1. A riser's lip is shaded and tilted (`lip_shade`, `lip_tilt`) for the low sun.
- **Talus lies below a face.** For `talus_metres` (48 m) below a face the ground shows a tiling scree
  picture (`appalachia_talus_scree`, from `appalachia_scree.py`) on the same map at the rock's 48 m
  repeat, so its grain matches the rock's. It is blended: the fade travels as vertex alpha
  (`GameZPolygonPass.Alphas`) over the picture's own soft alpha, so the talus thins into the ground
  with no cut line, and its colours sit between the sandstone's and the meadow's. Stones stand on it
  at `talus_per_ha`, and the forest opens over its upper half.

**What later items read.**
- A texture coordinate cannot be laid along a fade that is interpolated over uncut 64 m triangles:
  a strip mapped that way smears along whatever direction the fade changes slowly. Carry a fade as
  vertex alpha under a tiling picture's own alpha.
- A picture is blended and not scissored when fewer than 45 % of its texels stand at alpha 200 or
  above (`TextureArchive.AlphaIsSoft`), judged on the 256 px picture, whose box filter raises that
  share. A blended pass multiplies vertex alpha by picture alpha, so the whole band fades together;
  patches that thin out one by one would need a soft threshold in the shader.
- A ground picture drawn beside the rock takes the rock's repeat. At the ground's 256 m repeat a
  texel is 25 cm and reads blurred beside rock at 5 cm.
- Within a face's reach (two quads) no rock-edge strip is drawn; the cut outline and the talus draw
  that border. Elsewhere the edge strips are as before.
- `GameZPolygonPass.Alphas` is null for every pass but the scree's, and `SceneBuilder.EmitTriangle`
  then keeps the polygon's own vertex alpha, so chapters draw as before.
- The ground mesh on seed 1 grows from 251,554 to 396,268 triangles and the overlays from 103,613
  to 163,305; seed 2 stands at 434,459 and 173,471. `cut_metres` rounds to whole cells a side, so the
  next cheaper step is 32 m (two cells), at half the outline's resolution. The overlay draws one
  more material.
- The forest's open share rises on worlds with much rock: `ForestCoverTests` bounds it at 0.46,
  set from seed 7's measured 0.454 with the earlier bound's margin.
- A face changes trees and stones near it, never heights: the solved heights of seeds 1 and 2 hash
  as before.

**Verified.** On the merged tree the default unit tier passes (10,173) with the release tier of the
generated-world, forest, model, island and career classes (31), and the engine suites
`generated-models`, `career-zeppelin-heights` and `career-worlds` with no engine error. The 189-line
mesh hash is identical to the rail follow-ups' landing on every line, so the Plains, the desert and
the islands did not move, and their frames before and after are identical. `RockFaceTests` holds that
only this profile draws faces, the outline off the quad lines, talus below a face, trees off the drawn
rock with the benches held, and the map's stretch at 2.25 or less. The solved heights of this
biome's seeds 1 and 2 hash as before.

**Open.**
- The pictures the user judged are `gap.jpg`, `flank.jpg`, `close.jpg`, `talus.jpg`, `original.jpg`,
  `scale.jpg` and `soft.jpg`, with the earlier rounds beside them.
- The rock under Enhanced is olive and fairly dark, not pale sandstone; the rock picture itself was
  not retuned.
- Under Enhanced from 150 m the talus is subdued, a grey-olive stone field; more stone contrast was
  offered and not picked (decision 55).
- The talus's fade is linear across a 64 m triangle and not along the fall line, and where the talus
  reaches a 64 m quad edge outside its two-quad reach it can end on a straight line.
- A straight seam shows where `Fall` flips between neighbouring quads, at a crest, a gap corner or on
  flat ground.
- Seed 2's ground mesh is 434,459 triangles; the cost on the Deck is not measured (G20).
- Not seen in motion, on the Deck or in the headset.

**Original approach (kept for reference).** Blend rock into the forest floor across a noise-shaped
band and not at a quad's edge. Break a large face into ledges with forest on the benches between. Lay
talus below a face: a scree ground with stones thinning downslope. Give the faces relief the low sun
can read. Show it at the gap walls and on a flank, under Extreme and under Off. Five rounds changed
this: benches of half a face with full trees read as thinned forest, so benches became narrow rock
with a scrub fringe; a top-down map streaked on steep ground, so the rock is mapped on a tilted plane
down the fall; and a talus strip mapped along its fade smeared, so the talus became a tiling picture
cut out by alpha.

**⚠ Traps.** The plan's standing trap: the 64 m quad shows wherever a natural edge follows it. The
forest's rock margin reads where rock stands, so a changed rock mask moves trees. Rock
steepness was passed as it is (decision 22); this item changes the look, not the land.
## B25 ☑ The rail's follow-ups: a bent Plains line, the map-edge seam, the pale patches

**Landed.** The four parts of decision 42 are built on all three railed biomes, and the user passed them (decision 50).
- **The Plains' line bends.** A profile's new key `rail_bends` (the Plains 3, every other profile 0)
  gives a straight course two or three seeded waypoints on alternate sides, each moved to cheaper
  ground within 500 m. The bent course is kept only when every curve holds `rail_radius` and it needs
  no span or tunnel the straight one did not; otherwise the straight course stands. Over seeds 1 to 60
  the railed Plains worlds carry 3 to 5 curves on 38 of 41, and one stays straight (seed 7).
- **A rail runs on to the mirror.** An open route's ends are corners on the map edge; from there the
  line runs square through the border block to the block's mirror, straight and level for its last
  200 m, and its image carries it to the grid's edge. This biome's line is carried on beside the
  river, laid where the rounded fold shows its folded place, with bends tighter than `rail_radius`
  eased (`GeneratedRail.Ease`).
- **A siding leaves on a turnout.** Its ribbon starts at the switch, sunk under the main line's
  ballast and rising to full height between 2.8 and 3.8 m of offset, with the diverging rails drawn
  over the shared ballast.
- **The pale patches are gone.** They were the earthwork skirt's own triangles, not ground quads:
  a skirt triangle lying wholly under the ground rose through the creases of the 64 m ground mesh on
  its 16 m chords, in the sand picture with the `rail_skirt` tint. The strip now draws no skirt
  triangle without a corner above the ground. On desert 17 that was 574 triangles standing up to
  4.4 m out of the ground.

**What later items read.**
- Spans count toward the 1,200 m limit only inside the map's inner square, and every viaduct, the
  border block's included, must stay within the kit's 55 m pier depth. The depth rule on the block
  declines some courses: railed worlds over seeds 1 to 60 are now Plains 41, desert 35, desert coast
  18. The desert's count sits on the lower bound of `AboutTwoWorldsInThreeLayARail` (35 to 47).
- Past the inner square the grade holds the ground value at the inner edge
  (`RailRoute.HeldAtEdge`), so the border block's relief does not lift or sink the line inside.
- Sidings lie on reaches straighter than the larger of 1,500 m and twice `rail_curve`.
- `GeneratedPadsTests` lets off-pad ground move within 200 m of either world's rail, since a rail
  routes round the pads and its earthwork moves with them.
- A pinned world is solved apart from the unpinned one and lays its own rail, so a seed's pinned
  mesh can change where its unpinned one lays none.

**Verified.** On the merged tree the default unit tier passes (10,082) with the release tier of the
generated-world, forest, model, island and career classes (23), and the engine suites
`generated-models` and `career-zeppelin-heights` with no engine error. The 189-line mesh hash, read
beside a list of which worlds lay a rail: the islands are identical on all 40 seeds; every world that
lays no rail, pinned or not, hashes as it did before any rail was laid (against B23's base file);
every railed world differs from the sky's landing. `GeneratedOpenRailTests` and `GeneratedRailTests`
hold the Plains' bends, the line meeting its image at the mirror (the Plains, the desert and its coast
on seeds 1 to 20, this biome on 1 to 8), a turnout at each siding end and no buried skirt drawn.
Career's pins pass unchanged. On this biome's seeds 1 and 2 every rail point of the earlier line keeps
its place and height, and every moved height sample lies within 250 m of the rail.

**Open.**
- A turnout is small from 50 m and hard to make out in the stills.
- At the grid's edge the line ends on a visible earthwork end face (desert 17 from the side).
- The desert lays a rail on 35 of 60 worlds and the desert coast on 18, both under two in three,
  which the user accepted (decision 58).
- `Ease` moves this biome's line off the exact folded place by up to a few metres in the border
  block.
- B23's side pose on Plains 1 now looks at pale farmland, because the line moved away from it.
- Not seen at the controls, on the Deck or in the headset.

**Original approach (kept for reference).** Bend the Plains' route with two or three broad seeded
curves inside its radius limit, toward towns and round rises where they exist, with the sidings on the
tangents between. Carry a rail through the border block to the mirror as a river is carried, on all
three railed biomes, so the line leaves the map and does not end on a stub. Give a siding a turnout:
its ribbon leaves the main line at a point, with the switch's diverging rails drawn over the shared
ballast. Find the pale quads' cause and fix it at its root. The plan guessed the patches were ground
quads that took the earthwork's ground or tint; the tint was right and the geometry was the skirt's.

**⚠ Traps.** A bent line moves the Plains' ground again on every railed seed, and career's two raid
worlds are railed. The border block's mirror and the siding's ribbon are shared by every railed biome, this one included.
# Wave C, the forest

## C7 ☑ Tree models for an early-autumn forest

**Landed.** `CSVM/data/vegetation_models/appalachiatree.py` and `APPALACHIA/`: seven species in three
tiers, 33 models and `palette.json`. A `_hero` near model has a branched skeleton and a crown of
alpha-tested leaf-cluster cards (oak and maple 2,160 to 2,492 triangles, hickory and poplar 1,848 to
2,088, pine 2,062 and 2,294, hemlock 770, snag 188 and 216); the middle model has 220 to 282 (snag 56
and 62); the `_far` stand-in is a lumpy cap with no trunk (63, pine 174, hemlock 84, snag 18). The
broadleaf textures are neutral grey and take their crown colour from a per-instance tint. No C# and no
shader changed: the vegetation shader already draws cutout, two-sided cards with the model's normals.

**Verified.** Three rounds on Blender renders of single trees and of a closed-canopy ridge of 135,000
trees. The user's verdicts: "Raise the detail, calm the colour" on the first set, which was built to
the old trees' 150 to 230 triangles and read as coloured balls on sticks; "Broadleaves pass, conifers
once more"; then "Pass, land the trees". The palette's crown shares are green and olive 56 %, bronze
and tan 22 %, gold to orange 11 %, dark red 6 %, grey snags 5 %. The filtered vegetation and generated-
models unit tests pass. Nothing was seen in the game and no frame time was measured. Sheets are in
`Z:\CSVM\.scratchKeep\appalachia-brief\c7\`.

**Owed to C8.**
- Three tiers: hero inside 150 m, middle to the end of the 3D band, far beyond; the Deck draws the
  middle model near and no hero. A tree keeps its variant index across tiers (`hero[i]` and `mid[i]`
  are one shape).
- Tint per tree from `palette.json`'s stops and weights, turned colours biased to the upper slopes and
  to groups, brightness jittered about 10 % (16 % on conifers). The shader tints the whole mesh, so the
  wood needs one uniform-gated line, off by default, that leaves the atlas's wood quarter untinted.
- Placement: pines mixed with oaks in clumps on dry crest knobs, never a stripe; hemlock as ragged
  ribbons in hollows and north coves; the odd snag.
- To judge in the game: how dark the crest pines read from afar (lightening the far tier removed a dark
  band and most of the clumps' contrast), the snags' share and brightness (bright spikes up close), the
  near pine's narrow shape, the cards seen from directly below, and the cost of the hero tier on both
  machines.

**Original approach (kept for reference).**

**Goal.** Generated tree models for the brief's species in early-autumn colours, each with a far
stand-in and colour variants, pass the user's contact sheet.

**Evidence (confidence: lead-only).** The vegetation generator in `CSVM/data/vegetation_models/` built
the Plains' cottonwood, cedar and dead tree and C3's crowns; the chapters ship no broadleaf tree but
C5's `citytree`.

**Approach.** Add the broadleaf species, a pine and a hemlock to the generator (no chapter's fir is
used, decision 15), with crown colour drawn per tree
from a palette that runs green through ochre and rust to red, so one model set gives the turning forest.
Render a contact sheet at near and far distances beside the brief's pictures. The species and their
shares are decision 18; the grey chestnut snag is a dead-tree model.

**Model recommendation.** high.

**Verify.** The user's verdict on the contact sheet and on a small stand placed in a world.

**⚠ Traps.** A garish red across a whole ridge was the stated risk of peak autumn; keep red a minority.
Triangle counts matter more here than on the Plains because C8 draws these by the thousand.

## C8 ☑ The forest cover, and the cut-over slopes

**Landed.** `ForestCover` holds the forest's mask and every tree's place without the engine, cached per
grid; `GeneratedForest` streams and draws it. Ridges and upper valley sides are closed forest. Floors
are meadow with woodlots, ragged fencerows in the strike frame (clumps, gaps over about a third of a
row, one tree to a thicket wide), a river strip that crowds the outside of a bend and leaves the point
bar bare, and lone trees; the forest's edge frays by noise. Trees keep off beds and water, the rail
plus 15 m (tunnels exempt), a siding by 150 m, viaduct and portal clearances, pads, pins, and rock with
a soft noise-varied margin where pines stand. Two to four cut-overs a world hold young growth, stumps
and slash over a dull brush-and-litter ground with pale flecks, and are recorded. Trees draw in three
bands over a canopy surface: `_hero` models to 120 m in 64 m cells, middle models to 350 m in 128 m
cells, baked stand-ins (three upright cards and a level one, from `impostors.py`) in 256 m cells to 2
km, 3 km on a cell holding a crest point, thinned past 550 m; the surface runs under and beyond them
and a sheet takes over from 4 km. Cells build on workers with pooled buffers and reach the scene inside
a 2 ms main-thread budget. The forest draws with GI off and one cloud-shadow tap a vertex. A `forest`
group joins the profile (mask and species, floors and edge, clearances, cut-overs, bands, look), all
zero outside appalachia. The dead chestnuts' bark is darkened (mean 0.215 to 0.079 linear) and a
stand-in's trunk texels take the bark tint (C29 says how a baked card marks them).

**Tiers.** The bands follow the 3D Scenery option (`VegetationModelsSetting.Forest`), read each frame,
so a change applies live. Metres:

| Word | Hero | Middle | Stand-ins | On crest cells | Thinned from | Sheet from |
|---|---|---|---|---|---|---|
| off | 0 | 0 | 700 | 700 | 150 | 2,500 |
| near | 0 | 275 | 1,200 | 2,000 | 450 | 2,500 |
| far | 0 | 350 | 1,600 | 2,500 | 500 | 3,200 |
| veryfar | 120 | 350 | 1,800 | 2,700 | 550 | 3,600 |
| extreme | 120 | 350 | 2,000 | 3,000 | 550 | 4,000 |

On a SteamOS device with the option unset the forest draws Off (rule `default_steamos_forest`,
decision 27); the chapters keep Near. With Rich vegetation off or under original graphics the canopy
surface draws alone, from 250 m out. Drawn alone it lies on the ground where the forest is a small wood, a
riparian strip or a closed forest's edge, so no canopy hangs over open ground with nothing under it.

**What F14, F15, F16 and G18 read.** `ForestCover.DensityAt`, `TreeAt`, `TreesIn`, `CutOverAt`,
`CutOvers` (the lumber camps' slopes), `Survey` and `BandsFor`. A settlement keeps trees off through
`pad_clear`, `pin_clear` and `siding_clear`; a new kind of clearing is one more test in
`ForestCover.Clear`.

**Verified.** The other biomes' 189 mesh hashes are identical on the merged tree, and Plains and C3
frames under `--det` were pixel-identical before and after. Desktop, a quiet machine, the user's
options at 5120x1440, median GPU ms of three rounds without forest and on Extreme: valley 9.03 and
9.45, skyline 8.07 and 8.31, crest 7.50 and 8.68, meadow 8.85 and 9.45, straight down from 400 m 8.90
and 6.77, banked at 300 m 9.43 and 9.52; a flight line at 100 m/s 8.02 and 8.27 with a p99 of 10.1 ms
or less. Off and Near cost less than no forest at every pose but the banked one. A crest view on
Extreme submits 5.0 million primitives. Managed allocation on the flight line is 8.2 MB/s with the
forest against 4.1 without. Steam Deck at 1280x800, Enhanced with Rich vegetation, GPU ms without
forest, Off and Near, two rounds: valley 13.1 / 14.0 / 14.7, skyline 11.3 / 12.9 / 15.9, crest 12.5 /
14.9 and 16.7 / 20.9, meadow 13.7 / 16.4 / 20.0, straight down 10.8 / 12.9 / 14.4, banked 11.3 / 11.8 /
11.8, flight p99 12.1 / 15.4 / 16.1. `ForestCoverTests` holds the mask's rules and a sweep of seeds 1
to 8 with a re-solve check in the release tier. On the merged tree the default unit tier passes
(10,057) with the release-tier sweeps of the generated-world, forest and vegetation classes (16). The
orchestrator reviewed two rounds of sheets and
sent the first back: a crest view at 15.9 million primitives and 10 to 18 ms, 184 MB/s of allocation
on the Deck, fencerows in orchard rows, rectangular thin patches along rock, a bright yellow cut-over,
black stand-in trunks. A complete battery in the item's worktree moved ten release-only golden shots;
the same eight Enhanced shots move to the same hashes on main, and the two menu shots carry career's
own menu button, so none is the forest's. Nothing was seen in a headset. Pictures and logs are in
`Z:\CSVM\.scratchKeep\appalachia-brief\c8\`.

**Open, for the verdict or a later item.**
- The user passed the forest on the desktop (decision 33); the look on the Deck is owed.
- Off was cut back to hold 16.6 ms on the Deck, and the cut applies on every machine: stand-ins end at
  700 m and thin from 150 m, so distant fencerows and river strips vanish and a far flank is canopy
  surface alone. One of two Deck rounds at the crest still read 16.7 ms.
- Near on the Deck runs 20 to 21 ms over a crest and a meadow.
- Under Off the sandstone patches show as blocky strips on a flank where trees no longer hide them
  (decision 23).
- On a machine busy with another agent's captures, Near's flight line stalled for 1.3 to 2.5 s in
  main-thread script time with forest streaming at 3.8 ms; it did not repeat on the quiet machine and
  its call was not found.
- From 400 m straight down part of the view is canopy surface between crowns. A screenshot needs
  `--det`, so look and cost come from different runs.

**Original approach (kept for reference).**

**Goal.** The ridges and upper valley sides carry a continuous forest: 3D trees inside the near band, a
canopy that reads as merged crowns from afar with colour varying by height and slope, pines on crests,
meadow edges that fray into brush, and pale cut-over patches. It shows with Rich off, and the Deck draws
a reduced tier inside its budget.

**Evidence (confidence: lead-only).** Nothing covers a world in trees today; the caps are 100 stamps a
hectare and 4,096 candidates a repeat; C1 and C3 draw far canopy clumps from a density mask (survey,
Forest). The Plains' trees are render-side and outside the hashed world.

**Approach.** A forest mask field in world space (height over the valley floor, slope, a noise, and
holes for lines, settlements, pads and cut-over patches), kept render-side so no hash moves. Prototype
two techniques on one seed and show both: far canopy clumps with near models in the 3D band, as C3's
canopy does from its mask, against instanced trees with stand-ins throughout. The ground under the
forest is A2's leaf-litter picture, darkened where the canopy is dense. Cut-over slopes are mask holes
with their own ground, stumps and brush. The reduced tier shortens the near band and thins the near
trees.

**Settled by the prototype** (pictures, the quiet-run logs and the Deck kit are in
`Z:\CSVM\.scratchKeep\appalachia-brief\c8p\`). The item was built from it, and decisions 26 and 27 bind it.
Its figures are the prototype's; the landed ones are above.
- **Technique.** `_hero` models to 120 m, middle models to 350 m in 256 m cells, then baked impostors
  to 2 km (3 km on cells holding a crest point), thinned to 30 % past 550 m, over a canopy surface that
  runs under and beyond them. An impostor is three upright hexagon cards and a level card baked from
  the hero model by `impostors.py` (14 triangles, neutral albedo so the palette tint colours it, alpha
  closed so a crown keeps its cover down the mips). Trees keep off rock with a wobbled margin; colour
  follows a patch field with class odds matched to `palette.json`'s shares and the red class turned by
  -13 degrees of hue.
- **What the cost depends on.** One instance per tree past 600 m costs 30 ms; cells must be small so
  nothing is submitted and discarded; the depth pre-pass stays on (without it the forest costs 3 ms
  more); the forest draws with GI off; a tree vertex takes one cloud-shadow tap, where the stock
  vegetation shader marches the clouds per vertex and cost the forest 2.6 ms.
- **Desktop, measured** on a quiet machine under the user's options (5120x1440, Enhanced, shadows
  ultra and far, GI, view distance veryfar, 3D Scenery extreme, SMAA), three rounds within 0.1 ms: the
  forest adds 4.4 ms of GPU time along a valley at 60 m and 4.3 ms toward a skyline (7.0 to 11.4 ms,
  6.8 to 11.1 ms), 2.4 ms over a crest, and costs less than bare ground from above (top-down from 400
  m: 8.8 to 7.3 ms). A flight line at 100 m/s runs at a 9.0 ms median with a p99 of 10.8 ms.
- **Steam Deck, measured** once, forced to Enhanced with the 3D trees on: 10.6 ms without forest; with
  the lightest tier (no hero, middle to 275 m, impostors to 900 m) 23.7 ms along a valley, 24.5 ms
  toward a skyline, 17.1 ms median on the flight line. The cost is the middle band. The tier with no
  3D trees was not measured on the Deck.
- **Tiers follow the 3D Scenery option** (decision 27): Off draws the canopy surface and impostors
  with no 3D tree, Near and above add the middle and hero bands and lengthen the reach. On the Deck
  the option's default for this forest is Off, and that tier must hold 60 fps low in a valley there.
- **The snags are wrong.** The user, on the frames from above: "the dead trees read nearly white and a
  bit like an anomaly or error. Can they be more grey/darker or have more texture to them instead of
  uniform". The snag models and their impostors take a darker weathered grey with bark texture.
- **Open.** From 400 m straight down about a fifth of the view is canopy surface between crowns. The prototype's `ForestProbe` has a comment over cap and no architecture
  entry. Screenshots work only under `--det`, so look and cost come from different runs.

**Model recommendation.** max.

**Verify.** A montage from inside a valley at 50 m, along a crest, and wide from 600 m, Rich on and off;
frame time on both machines at those poses; the user's verdict on the desktop and on the Deck; no tree on
a line, a pad, a building or in water.

**⚠ Traps.** The 64 m quad shows wherever a natural edge follows it: the forest edge is a noise field,
never a quad edge. A layer faded at one distance shows as a stripe; fade tree by tree across a band.
Subagent captures of forest in one frame may miss streamed cells; confirm in a live launch.

## C26 ☑ The creek-side vegetation's jagged outline

**Landed, passed by the user (decision 66).** The forest's edge along a creek, and its outer edge on the
valley floor, is a smooth line at every distance.
- **The far canopy's edge is drawn per pixel.** `ForestCover.Raster` bakes `DensityAt` over the whole
  world at 16 m texel centres into an R8 texture with mipmaps (`forest_mask`, `forest_mask_rect`), on a
  background task started when the forest is constructed. The canopy surface's shader samples it and
  discards against a two-octave fray. The density carried per vertex (`ForestCover.MeanDensity`, a mean
  over a 3 by 3 square) now only decides which vertices lift to crown height, and stands in for the
  texture on the map edge's mirrored copies, which lie outside its rect.
- **The creek strip tapers.** `ForestCover.Riparian` narrows and thins a stretch into its gap along a
  warped line, with an edge octave on a lattice turned 37 degrees, so no break cuts square across it.
- **The bank's clearance wanders** 0 to 20 m by noise in `ForestCover.Clear`, so a creek's bed leaves no
  straight wall of trunks. The bed itself stays clear.

**What later items read.**
- A threshold on a value carried per vertex of the 32 m grid or the 64 m sheet draws a zigzag wherever
  the edge runs obliquely to the grid, whatever the vertices hold. Better vertex values and a noise fray
  only shrink the teeth. An edge finer than the grid needs a per-pixel source.
- The stepped opening on seed 1's left hill is B24's sandstone face with its ledges, and no creek.
- `ForestCover` is null outside this biome, so the other biomes and the chapters are unchanged.

**Verified.** On the merged tree the default unit tier passes (10,202) with the release tier of the
generated-world, forest and biome classes (23) and the engine suites `generated-models`, `fog-state` and
`career-worlds` with no engine error. `TheCreekStripTapersIntoItsGaps`, `AFarCanopyClosesOverAForestCreek`
and `TheRasterHoldsTheMaskAtTexelCentres` hold the three changes. At the user's marked creek on seed 1
the regular teeth are gone at 1 km and at 2.5 km in both graphics modes; from 4 km teeth of one or two
pixels remain. The frame cost at that pose does not move (2.34 and 2.47 ms against 2.58 and 2.37 under
Enhanced, 0.44 against 0.45 under original graphics); the bake takes 0.67 s on 16 cores off the main
thread, which waited 1 ms for it. A mist frame at the hill foot under original graphics is unchanged.

**Open.**
- From 4 km a few teeth of one or two pixels remain: 16 m texels and a discard with no anti-aliasing.
- The tree patches along a creek on the valley floor show from far as flat dark blobs.
- Under original graphics seed 2's creek keeps a stair-stepped bare strip along its bed.
- The creek on a hillside is a wide pale strip from far; that is C28.
- The Deck's bake time on four cores and the headset are not measured (G20).

**Original approach (kept for reference).** Find where the creek-side cover is decided (`ForestCover` and
the line layer's creeks) and why its outline steps. The first round fixed the valley creeks' strips; the
user meant the creek down a hillside, where the cause was the canopy surface's per-vertex edge.

**⚠ Traps.** The plan's standing trap: the 64 m quad shows wherever a natural edge follows it.
## C27 ☑ Stretched ground edge strips on flat ground, in every biome

**Landed, passed by the user (decisions 68 and 70).** The user, shown the blades at a sortie site and near the coal heaps: "yes add it,
and look in the other biomes i've seen such streaks too perhaps its a general problem" (decision 63).
- **The cause.** The blades were B11's rock and scrub edge fades (`AddFade`) on triangles whose
  across-edge texture coordinate barely changes over 64 m, so the picture varies only along the strip and
  draws parallel blades.
- **Plateaus with no edge near them.** `Edges()` clamps the edge noise, which holds the field flat at
  -0.05 where no rock or scrub quad is near, and `FieldMetres` (the field over its slope) put such a
  plateau's rim 22 to 54 m from an edge that does not exist. `Grid.EdgeMetres` now measures the distance
  to the field's 0 contour on the mesh triangles, capped at the fade, and `FieldMetres` reads it, so a
  plateau with no contour in reach takes no overlay.
- **A corner clamped at the fade's end.** A triangle with one corner inside the ramp spread the
  picture's first rows over itself. `Ramped` and `Ramp` now cut each soft piece where each of its fades
  (rock, scrub, blended beach) begins and ends before the polygons are made, and `AddFade` reads the
  values stored at the cut corners. `FieldMetres` reads a triangle's diagonal (96 m) past the fade, so a
  piece is also cut where the fade ends.
- **The strip's picture ran along one fixed world diagonal.** Where an edge lay near the other diagonal
  the corners along it shared one texture column, so the strip drew one column of its picture along the
  edge: the streaks beside the islands' beaches, the hatching at their jungle edges and the Plains'
  comb of tips at the breaks. `AddFade` now runs the picture along whichever diagonal lies nearer the
  edge, per piece (`AcrossSign`), as the heap fade does.

**What later items read.**
- An edge overlay's distance comes from `Grid.EdgeMetres`, never from a field value over its slope: a
  clamped noise field has plateaus where that quotient is a distance to nothing.
- The cut and the overlay share one eligibility rule (`RanIn`, `Edged` in `GeneratedWorld`).
- The Plains' and the islands' `mesh` hashes moved on every seed (their edge overlays and cuts changed);
  the desert's are identical. The proof's baseline from here on is
  `.scratchKeep\appalachia-brief\c27\hashes_c27p2merged.txt`.
- `Grid.EdgeMetres` costs world build time: the islands' meshes take about 1.4 to 1.5 s against 0.9 to
  1.0 s, this biome's about 7.1 to 7.3 s against 6.6 s. It skips cells the contour misses; without that
  the wider reach cost seconds.
- The culm fringe at a spoil heap's foot is the heap's own fade (F14), a different overlay.

**Verified.** On the merged tree, with main merged in, the default unit tier passes (10,234) with the
release tier of the generated-world, ridge, biome, forest, rock, tile, island-site, career and logbook
classes (32) and the engine suites `generated-models`, `career-worlds`, `career-overland`,
`career-zeppelin-heights`, `career-weather` and `fog-state` with no engine error. The mesh hash proof:
the desert's 80 lines are identical, and the Plains' 40 and the islands' 40 move in the mesh field only.
`AnIslandsEdgeOverlaysAreNotStretchedAlongTheirEdges` holds the stretched area on the islands' seed 1
under 50,000 square metres (about 1.48 million before the diagonal fix, about 11,000 after), and
`APlateauWithNoEdgeInReachTakesNoOverlay` holds that no rock or jungle overlay lies without a contour in
reach. This biome's meadow and spoil-heap views on seeds 1 and 2 show no blade in either graphics mode;
the islands' streaks beside a beach and at a jungle edge on a hill, and the Plains' comb of tips at the
breaks, are a short ragged fringe after, before beside after in both modes.

**Open.**
- The islands' base grass still stretches down steep hillsides; that is the ground's own top-down
  mapping and no edge overlay.
- A few short dark dashes remain on one island beach, and the lagoon shallows' streaky picture is not
  this item's.
- The sortie site where the user first saw the blades was not re-shot; seeds past 1 and 2 were not
  surveyed in pictures.
- The Plains' and the islands' goldens, if any frame an edge, move with this; the complete battery has
  not run on genworld.
**Original approach (kept for reference).** Survey the four biomes for the blades first, then fix the
mapping or the fade where the edge field's gradient is near zero; B24's talus went from scissored to
blended for the same reason.

**⚠ Traps.** A fix in the shared edge strip moves the other biomes' goldens and career-pinned looks;
show the change per biome before landing it.
## C28 ☑ Narrow hillside creeks under the trees

**Landed, passed by the user (decisions 67, 69 and 71).** The user, on the creek down seed 1's middle
hill: "But this is a creek? or sandstone? Why is it changing color and only has water at the bottom", and
then "Narrow, under the trees".
- **One width, by the grade.** `GeneratedLines.Settle` sets a creek's width through `SlopeWidths`: where
  the water falls `creek_slope_grade` (0.04) or more the creek narrows to `creek_slope_width` (4 m),
  starting at a quarter of that grade and eased over about 200 m; a floor creek keeps its planned width.
  The keys are 0 in the other biomes' profiles. Every reader takes `LinePoint.Width` and follows without
  an edit: the carve, `OnBed`, `WaterAt`, the water ribbon, the forest's clearance and riparian strip,
  the coal towns' sidings, the map, and the rail's bridges.
- **A creek widens once.** Above its last stretch that is at least half narrowed, a creek's width never
  exceeds the width just downstream, so a bench or a toe above a step stays a hill stream instead of
  swinging wide and narrow. Floor riffles below that stretch keep their eased widths; a running minimum
  over the whole course would pinch kilometres of floor creek above a mild riffle near the mouth.
- **The bed and the banks scale with it.** The bed's fade past the water runs in proportion on a creek
  narrower than `creek_width_min`, and the forest's wandering bank clearance is limited to the water's
  width, so trees stand at a narrow creek's banks.
- **The water lies on the ground.** Where the coarse ground stands over a creek's water level the ribbon
  takes the ground's height at its middle, so the water shows down the slope. That was "only has water
  at the bottom": the ground hid the ribbon and the pale strip was the bed.
- **A far creek is a dark line.** On a creek the white water fades by 80 % from 300 to 1,200 m, the sun's
  glints fade out from 150 to 600 m, the sheen fades by 80 % from 300 to 1,200 m, and the far water turns
  opaque over its gravel. The dotted white line across a meadow was the sun's glint on a creek a few
  metres wide. Rivers are unchanged.
- **Trees mark a creek across open ground.** `ForestCover.Riparian` thins along a creek but never breaks
  into gaps, and a lumber cut-over is lightened within about 30 m of a creek, so a creek through a
  cut-over keeps a strip of standing trees.
- **The far canopy closes over a narrow creek.** The forest mask carries two channels: R is `DensityAt`
  (where trees stand, 0 on the bed) and G is `ForestCover.CanopyAt`, which over a creek no wider than
  its slope width takes the lesser cover of its two banks. The canopy surface reads R near the camera
  and blends to G from 500 to 800 m. The second channel costs no measurable frame time.

**What later items read.**
- A creek's width is `LinePoint.Width` and nothing else; a new reader takes it from there.
- No tree stands in water: `DensityAt` stays 0 on the bed, and only the far canopy surface closes.
- A creek across open ground carries a continuous strip of trees; fields and yards placed beside a creek
  meet that strip and not bare bank.
- The rail's creek bridges stand on floor creeks, whose widths did not change (seed 1: 132, 120 and
  132 m; seed 2: 36 and 108 m).
- The proof's harness has no rows for this biome; its ground moved wherever a creek narrowed.

**Verified.** On the merged tree the default unit tier passes (10,235) with the release tier of the
generated-world, ridge, biome, forest, rock, tile, island-site and career classes (32) and the engine
suites `generated-models`, `career-worlds`, `career-overland`, `career-zeppelin-heights` and `fog-state`
with no engine error. The mesh hash proof matches `hashes_c27p2merged.txt` on all 189 lines, so the
Plains, the desert and the islands are unchanged. `ACreekNarrowsDownASlope` (with the width hold),
`TheFarCanopyClosesOverANarrowForestCreek`, `ACreekKeepsItsTreesThroughACutOver` and the raster test's
two channels hold the change. At the user's pose the pale strip down the forested slope and the dotted
white line across the meadow are gone in both graphics modes; from 1 km a line of trees follows the
creek from the forest's edge to the river; seed 1's marked creek holds 4 m to its last step and then
widens once to 12 m at the mouth.

**Open.**
- Under original graphics, which draws no near tree models, the creek across the meadow is a thin
  slate-blue line from 300 m and can read as a road.
- Flying low along the meadow stretch, pale gravel triangles of the bed show in the channel where the
  ground stands 3 to 5 m over the water.
- From about 450 m a forest creek on seed 2 is hidden completely.
- The width hold changed most hill creeks' bench and toe stretches on seeds 1 to 5; the rail bridges were
  checked through their widths and not in a picture.

**Original approach (kept for reference).** Narrow a creek's width by its grade in the line layer, so its
carving, its water ribbon and the forest's bank clearance all follow; let the forest mask close over a
narrow creek so the far canopy covers it; check what reads the creek's width.

**⚠ Traps.** A creek's width feeds its carving, so this biome's terrain meshes move. The rail's
creek bridges and the towns' sidings read the creeks.

## C29 ◐ The forest's switch rings in flight, and a lab to tune them

**The lab and a first retune are landed; the user's own tune in flight is open (decision 86).** The
user, flying seed 1 at 5120x1440: "its like having two circles around the plane where the better models
pop in ... in motion there are two hard circular cuts where the models switch. Perhaps we could use a
tuning lab to control/tune the lod distance".
- **What the rings are.** The hero models give way to the mid models at `hero_metres`, and the mid
  models to the baked stand-in cards at `mid_metres`, where the canopy surface dithers in over the
  same band. Past `thin_metres` the stand-ins thin to `thin_keep` at their own width (`thin_widen` 0),
  a weaker third ring: widened to fill the thinned ground, a kept tree in open ground read as a much
  wider crown than the tree it replaced, and the canopy surface fills the thinned forest instead. Each
  tree dithers over a quarter of its band, and the hero fade was a fixed 82 % of the reach, a 22 m ring
  at 120 m.
- **A stand-in's size.** `impostors.py` bakes each card from its hero model at the crown's own size:
  the three upright cards span the crown radius, and the level card is the top view's square, one
  crown radius each way, with the view's holes filled by a dilation and erosion that keeps the outline
  where the leaves end. Against its mid model (orthographic, alpha over a half) a card's width is 0.87
  to 1.23 of the model's from the side, from 8 and 35 degrees down and from above, and its height 0.95
  to 1.10, for every species but the bare chestnut snag, whose few branches differ between its hero
  and mid models.
- **A stand-in's colour.** The bake renders each view twice, the second time with the hero's wood
  quarter white, so it knows its wood texels. It stores wood as grey with blue raised by `WOOD_MARK`,
  and the forest shader reads that mark as trunk on an `_imp` card (`forest_card_mark`) and gives it the
  bark tint; every other texel takes the tree's crown tint, as on the model. A far model standing in
  keeps the old test, its darkest grey. Where the model is see-through the card shows the crown's far
  side, which the bake lifts, hue kept, to half the crown's median brightness, the colour of its
  shadowed leaves.
- **The canopy surface under the cards.** From above, the cards' crowns stand on the canopy surface,
  which closes the roof between them: it sinks a tenth of its lift under the stand-ins (`sink` 0.1),
  draws the baked canopy tile at full contrast (`bump` 1), so it reads as crowns with dark gaps, and
  takes `surface_tint` 0.99, 0.95, 0.86, which puts a forested crop seen straight down within a few
  levels of the card-covered roof's mean colour.
- **The forest lab (Ctrl+F9).** In every session over a generated forest, flight included, a panel
  holds a slider per band of the current 3D Scenery word: `hero_metres`, `hero_fade`, `mid_metres`,
  `mid_fade`, `stand_metres`, `thin_metres`, `thin_keep`, `surface_metres`, `surface_far_metres`,
  `sheet_metres`, the share of a band one tree dithers over (`hero_dither`, `mid_dither`, a quarter by
  default; the canopy surface follows the mid value) and the stand-in cards' saturation
  (`card_saturation`, 1 by default) and how far a thinned stand-in widens (`thin_widen`, 1 fills the thinned ground, 0, the default, keeps the tree's width). Reset puts every number back to the profile the forest was built from. An edit reaches the forest a moment after the last move through
  `GeneratedForest.Retune`, the rebuild the 3D Scenery option uses, with no restart. The panel shows the
  frame and GPU time and the trees and triangles each tier draws. Save writes the numbers into the
  biome's profile through `BiomeProfile.Write` and is refused in an exported build.
  `CSVM_DEBUG_FOREST_LAB` scripts it.
- **The mouse.** `MouseCapture.Panel` marks a panel open; `FlightController.OwnsDesktopMouse` leaves
  the mouse free while one is, and the capture returns at the same cursor on close. The damage lab,
  the sound lab and the forest lab mark themselves. Keys and pads keep flying, and the seat reads every
  mouse button as up while a panel is open (`SeatDeviceState`), so a click on a slider fires nothing.
- **Profile.** `hero_fade` and `mid_fade` are lists with a value per 3D Scenery word in all four
  profiles. The retune widens the fades for Very Far and Extreme (`hero_fade` 0.82 to 0.5, `mid_fade`
  0.7 to 0.55 and 0.5, `mid_metres` 350 to 400 on Extreme, `thin_metres` 550 to 650 and 750); Off, Near
  and Far keep their numbers.

**What later items read.** G20's measurement on both machines has to be taken on the bands the user
saves. On Extreme the retune costs about 0.2 to 0.4 ms of GPU time over forest at 1600x900 on a loaded
machine (2.73 to 3.20 million primitives on a forested flank).

**Verified.** On the merged tree the unit tier passes (10,288) and the mesh hash proof matches on all
189 lines; `generated-models`, `graphics-vegetation-quality`, `career-worlds` and `fog-state` pass with
no engine error. A probe in flight raised `hero_metres` from 120 to 300 and the hero trees drawn went
from 350 to 5,363 with no restart, and the seat's mouse read captured, free while the panel was open,
and captured again. The orchestrator viewed the panel's capture and a before and after crop of the mid
switch at full size.

**Open.**
- The user has not flown the lab; the rings are judged in motion alone.
- A wider fade puts more trees in mid dither at once, which shows as a screen-door stipple.
- The mouse release is read on the stand-in mouse mode of a scripted run, not on the real captured mouse.
- The panel overlaps the right-hand dials at 1600x900.

**Original approach (kept for reference).** None; the item was opened by the user's flight.

**⚠ Traps.** Triangles grow with the square of a reach, so a ring pushed out costs more than a ring
faded wider. The canopy surface's band is the mid band, so moving `mid_metres` moves two switches.
# Wave D, the atmosphere

## D9 ☑ A biome's own sky and light: the hazy afternoon

**Landed.** Every generated biome reads its Enhanced light and its cloud tune from files of its own
beside its profile, `<biome>_lighting.json` and `<biome>_cloud_shadows.json`, in the shared tables'
form under the biome's name (decision 43). The shared `lighting.json` and `cloud_shadows.json` are
unchanged, and the lighting lab and the cloud lab save a biome's retune into the biome's files. The
Plains', the desert's and the islands' files are copies of the entries they borrowed, so those biomes
draw as before; their weather and dome stay the borrowed chapter's (decision 46).

This biome also names a sky state in its profile (`"sky": { "states": ["afternoon"] }`) and reads
`appalachia_afternoon_weather.zrd.json`, a weather file in the chapters' reader form: haze of
`184, 200, 224` from 500 to 8,000 m (Enhanced draws twice the range), thinning between 700 and
1,200 m of height, a sun 24 degrees up at bearing 166, and two keys of our own, `CLOUD_LAYER`
(1,900 to 2,700 m) and `SKY_ZENITH`. A state gets a generated dome (`BiomeSky.cs`): a zenith-to-haze
gradient with a sun glow, and a few painted heaps that draw only while the volumetric pass does not,
so original graphics has its clouds (decision 40). Under Enhanced the volumetric clouds draw a
scattered cover of 0.035 from the biome's cloud tune.

The haze shows the repeated map edge at 16 km, so a border cell's canopy sheet is built once per
source cell (`GeneratedForest.Copy`) and `MapEdgeExtender` carries it on every edge cell; the hills
behind the first ridge are forested.

The river's sun reflection (decisions 38, 45, 47 and 48) is a band of sparkles about the sun's bearing
from the eye, full within about 2.5 degrees and gone by 10, drawn on the flow picture's cells in both
tiers; outside the band the water is rough and keeps its colour and sky reflection.

**What later items read.**
- A state is a name in `sky.states` with its weather file; its Enhanced light goes under the
  state's name as the mission key in `appalachia_lighting.json`. D10 added `mist`.
- `WorldSpec.Sky` picks the state: the one `--sky=` names, else a career sortie's roll on its
  contract seed, else the profile's first (D10).
- The cloud tune is per biome, not per state.
- The haze is one colour, one distance ramp and one altitude band; D10's valley mist is a second
  term beside it with its own key.
- A `CLOUD_COVER` band would arm the whiteout and the cloud deck, which decision 40 forbids;
  `CLOUD_LAYER` only places the scattered clouds.
- Under `--det` cloud shadows are off; `CloudShadow.PatternStands` keeps the tuned pattern published
  at no darkness for a sky with a cloud layer, so a `--det` frame shows the tuned cover.
- The edge's forest sheets share the forest's surface material, which `GeneratedForest.Show` re-bands
  on a live change of 3D Scenery or Rich vegetation.
- Only this biome lays inland water: a river needs a ridge field, an open rail route plans none and
  the islands' line share is 0. A later biome with a river gets this sparkle band with it.

**Verified.** On the merged tree the default unit tier passes (10,082) with the release tier of the
generated-world, forest, model and career classes (18), and the engine suites `generated-models` and
`career-zeppelin-heights` with no engine error. The 189-line mesh hash is identical to the rail's
landing on every line. `EveryBiomeReadsItsSkyFromItsOwnFiles` holds that every profile's files parse,
that a generated stage resolves to its own files and a chapter to none, that the three copies equal
the chapter's resolved tune, that this biome's weather file loads with a cloud layer, a zenith and
no cover band, and that a cloud lab save into a biome's file reads back. Six fixed `--det` frames
(the islands twice under Enhanced; the Plains, the desert, the islands and C2 under original graphics)
are pixel-identical before and after. Enhanced frames over C2's sky are not pixel-stable run to run;
after stays within the spread of two base runs. The user judged the look over three rounds.

**Open.**
- The user tuned by verdict, not at the controls: the meadows' yellow-green, the sparkle band and the
  painted clouds are stills. The fine sparkle cells may shimmer in motion; the lever is the facet
  sample's mip bias in `GeneratedWater`.
- The haze is a pale grey-blue. A bluer haze with stronger ridge steps was offered and not picked.
- The painted clouds are soft blobs, plainer than the volumetric ones, and were not seen from above
  the cloud layer.
- No lab save was pressed; the save path is proven by the log's lab lines and the unit round trip.
- `GeneratedForest.Copy` has no unit test.
- The edge window grows to 969 built cells with a forest sheet each; its cost is not measured (G20).
- Not seen in an exported build, in splitscreen, on the Deck or in the headset.

**Original approach (kept for reference).** Give the profile a sky group that names one or more
weather states of its own, each in the form the chapters' weather files take, so the existing sky,
fog and cloud code draws them and the other profiles name none. Tune the afternoon state in the
existing labs and save it. A weather file alone did not make a sky: cloud cover and size live in the
cloud tune, Enhanced light in the lighting tune, and the dome was chapter art with no key, so the
state needed a generated dome and two keys of its own.

**⚠ Traps.** A retune made in a lab may not be saved; check the file on disk and the log's lab lines
before committing on it. The fog's far distance sizes the repeated edge's window, so heavy haze changes
what the edge draws.

## D10 ☑ Morning valley mist, and the sortie's roll

**Landed, passed by the user (decision 65).** The biome has a second sky state, `mist`: a sun 9 degrees up,
white mist lying in the valley floors with the crests clear, and smoke rising through its top.
- **The mist is the fog's own function.** Every fogged surface in both graphics modes calls
  `csky_fog_amount` in `csky_atmosphere.gdshaderinc`, so the mist is a second term there and no new
  pass: a global `csky_mist` (top in world metres, thinning depth, extinction, how far the top
  wanders), zero by default, under which the function returns the haze unchanged. The mist's density
  is integrated in closed form along the sight line, full below the thinning band and none above the
  top, and two octaves of noise make the top wander.
- **The weather key.** `VALLEY_MIST [top over the river, thinning depth, sight distance, wander,
  floor layer's top over the river, floor layer's density]` in a state's weather file, read into
  `WeatherState.ValleyMist` and `ValleyMistFloor`. `appalachia_mist_weather.zrd.json` sets
  `[60, 40, 450, 20, 20, 2.5]` (decisions 56 and 59). No other file names the key.
- **The floor layer.** A second ramp, 20 m deep and 2.5 times as dense at the river, lies on the
  valley floor (`csky_mist_floor`), so the ground there whitens while the sight across the valley at
  flying height keeps the mist's own distance.
- **The mist reads a smoothed ground.** `BiomeSky.MistGround` bakes `Grid.HeightAt` once per world
  into a texture of 32 m texels, blurred over 96 m (`csky_mist_ground`, folded over the border block
  as the Grid is). A fragment within 4 m of the smoothed ground reads the smoothed height, and from 4
  to 16 m above it a blend hands over to its true height, so a spoil heap and a tree still rise out
  of the mist. The sight line is summed in eight segments, each under the top over its own middle,
  so no level line falls at the eye's horizon. A segment's wander fades out where the smoothed ground
  under it lies below the full-density level, and each octave fades to its mean once a segment spans
  its cells.
- **The wander's hash is an integer hash** (`csky_mist_hash`, the forest's `cell_hash` scheme). A
  float hash gives two neighbouring noise cells different values at the corner they share, and the
  mist's top then steps along the cell borders as hard straight edges.
- **The far canopy under original graphics fogs as the ground under it** while the mist is on
  (`CanopyFogLines` in `GeneratedForest.SurfaceMaterial`), and drops out crown by crown where the mist
  share at its foot runs from 0.02 to 0.2 (`CanopyMistLines`, a world-space noise at crown scale).
- **The top follows the world.** `BiomeSky.Mist` puts it at the median water level of the built
  world's river plus the key's height (252 m on seed 1). A world with no river gets no mist.
  `SkyStage.Build` writes zero at every build, since a shader global outlives its session.
- **Picking a state.** `--sky=<state>` picks one by hand; a name the biome does not list is warned
  about and ignored. A career sortie rolls one from its contract seed
  (`BiomeProfile.SkyTune.Roll`, every state as likely), as a pure function on the world spec, so
  the sky stage, the weather rig and a co-op guest agree with nothing saved. A chapter and a biome
  without states get no sky state and fly the weather their contract rolls, as before.

**What later items read.**
- A surface that multiplies or lifts over the ground must fade by the mist share of the ground under
  it, or it shows through: the forest's litter sheet (a multiply pass) fades to white by
  `csky_mist_amount`, and under original graphics the far canopy surface (the ground lifted to the
  crown tops) fogs as the ground and frays away crown by crown by the mist share at its foot. A
  screen-door dither there showed as dots, and the surface fogged at its own height showed as dark
  patches, because it sits a few metres off the coarse ground.
- The world arm biases depth by scaling the view-space vertex toward the eye; under mist `fog_world`
  divides the bias back out, so layered ground surfaces read the mist at their own height.
- The mist wears the haze's colour; there is no mist colour key. The cloud tune stays per biome.
- Seen from above at a grazing angle the mist's share changes by about 0.4 for each metre of the end
  point's height. Any height step therefore draws itself in the mist: a 64 m ground facet, a graded
  flat's border, a river bed. That is why the mist reads the smoothed ground, and why a new surface
  that sits a few metres off the ground on a straight outline will show in it.
- No arm fogs per vertex and `fog_world` is continuous across every node and overlay edge; the
  depth-bias division was checked and is not a cause of lines.
- The mist's top is one level per world. The river falls about 30 m across a world, so the mist is
  about 30 m deeper downstream than upstream.
- Nothing in the AI, the lanes or the weapons reads fog distance. The spyglass's range gate, the map
  edge's window and the clutter read `FOG_RANGES`, which the mist does not change.
- There is no lab control for the state: switching it live means rebuilding the weather rig.
- `CareerDirector` logs which sky a sortie flies; `ContractModifiers`, `CareerWeather`,
  `career_weather.json` and `MissionSpec.WeatherMission` are untouched.

**Verified.** On the merged tree the default unit tier passes (10,199) and the engine suites
`fog-state`, `fog-per-view`, `career-weather`, `career-weather-flown`, `generated-models` and
`career-worlds` with no engine error. With the mist off, five fixed `--det` frames are pixel-identical
before and after: the Plains, the desert and the islands and C2 under original graphics, and the islands
under Enhanced. The fog share rendered alone (the fog colour forced black, then white, and the two frames
differenced) shows the floor's panels, the 64 m facets and the river's wedge before the smoothed ground and
none of them after, in both graphics modes. The ground texture costs about 0.1 ms at one valley pose on
the desktop (4.73 and 4.78 ms against 4.64 and 4.66), and its bake 31 ms once per world.
`ACareerSortieRollsTheBiomesOwnSky` holds that 400 contract seeds give both states about evenly and the
same state for the same seed, and that a chapter and the other three biomes get none. After the integer
hash and the canopy's fray the unit tier passes again (10,199) with `fog-state`, `fog-per-view`,
`career-weather`, `career-weather-flown` and `generated-models`; under original graphics the fog share
alone shows no vertical edge, no wedges and no dots at the hill feet of seeds 1 and 2 along the valley
and from above, and the Enhanced frames at the same poses are no worse.

**Open.**
- Under original graphics the far canopy ends in a ragged treeline a little above the mist with bare
  ground under it, and seed 2 keeps a notch of about 20 pixels where that edge kinks at one hill.
- Faint straight lines remain on the floor (the rail, bank lines near the camera).
- The canopy's fray was not judged in motion.
- The morning light reads cool grey-blue; a warmer low sun on the crests was the goal's wording and
  was not tuned for.
- The gap reads as a brighter notch on seed 2 toward the sun and weakly on seed 1.
- No AI flight ran inside the mist: the sortie flown starts above it.
- No frame covers the map edge with the smoothed ground; the Deck's cost is not measured (G20).
- Not seen in motion, in splitscreen, on the Deck or in the headset.
**Original approach (kept for reference).** Mist as a fog layer bounded in height, its top a little
over the valley floor and under the crests, thinning upward. Add the biome's two states to the
career's roll for a port with this biome, and a launch flag or lab control to pick a state by hand.
The roll was planned at the career director's call site; it sits on the world spec, because the
director runs after the session spec is fixed and a guest must reach the same state.

**⚠ Traps.** Mist hides the valley floor from above, which the user wants for ambushes, but lanes and
the AI still fly there; check an AI flight through it. The career's files belong to the career branch;
the roll's edit is small and is announced to the Career-Mode session before it lands.

# Wave E, the models

## E11 ☑ The generator with photo materials, and the coal-town set

**Landed.** The Plains generator's building blocks are a shared module, `CSVM/data/model_kit/model_kit.py`,
with new blocks for windows, doors, stairs, railings, trestle bents, wheels and sheaves; `plains.py`
imports it. `model_kit/model_bake.py` bakes each model in Cycles into one atlas for the near and far
meshes and one for the wreck: the photo's colour, ambient occlusion, a grime band at the ground and the
photo's relief, as `ap_<model>.jpg.bin`, `ap_<model>_wreck.jpg.bin` and a half-size normal map
`ap_<model>_n.jpg.bin`. `CSVM/data/appalachia_models/appalachia.py` writes 15 models into
`appalachia_models/models/` (58 files, 9.4 MB): the company house in three paints (`company_house`,
`_2`, `_3`, sharing one wreck), company store, church, depot, water tower, hopper loaded and empty,
boxcar, caboose, a 2-8-0 locomotive with tender, and the mine as three destructibles (`tipple`,
`headframe`, `powerhouse`). `GeneratedModels` reads the set from `AppalachiaFolder`, loads an `ap_`
stem as JPEG with its normal map, and holds each model's hit points; `--debug-models` stands them, a
complex's name stands its parts, and `model@dx:dz` stands one model off the row. No town is placed.
`MATERIALS.md` in the models' folder lists the 13 Poly Haven CC0 assets with page and licence; the
downloads are kept outside the repository in `Z:\CSVM\.scratchKeep\appalachia-brief\e11\polyhaven\`.

**The two questions the item opened with.** The material path takes a normal map and no roughness map:
`TextureArchive.AddGenerated` stores a normal, and only the Enhanced world-lit arm of `SceneBuilder`
draws it, with roughness, metallic and specular fixed. The original graphics mode lights per vertex, so
occlusion, grime and relief are baked into the colour atlas. The normal map's y is negated in the bake,
which a decode of a baked test wall through `SceneBuilder.GroundNormalLines`' math confirms. The
generator script's default Blender is 5.3: every committed Plains file carries the 5.3 exporter's stamp.

**What F14, F17, E12, E13 and E22 read.**
- The mine is placed about one point: `GeneratedModels.Complexes["mine"]` holds the headframe at
  (-8, -84) and the powerhouse at (26, -112) from the tipple, and `appalachia.py`'s `MINE` holds the
  same offsets. The tipple's house is 44 m by 14 m on bents, its floor 9 m up, over three tracks along
  x at z = -4.65, 0 and 4.65 with 6.4 m of clearance; a 70 m gallery runs to the headframe's bin house
  and a 41 m slate conveyor points toward the spoil heap. The headframe's sheaves top out at 30 m. The
  powerhouse's stack is 42 m, and `GeneratedModels.SmokeOf("powerhouse")` answers its mouth
  (the file's `smoke0` node). The whole mine spans about 150 m.
- Rolling stock stands with its wheels on y = 0 at 1.435 m gauge; the locomotive with tender is 21.7 m.
- Hit points: houses, store, church, depot and water tower 60, tipple 120, headframe 100, powerhouse
  80, a car 20, the locomotive 40 with a 20 m blast of 15. All are TUNE.
- No model is built to be flown through. The largest plane spans about 27 m.

**Verified.** Regenerated through the shared module, the Plains' 69 files are byte-identical to a run of
the generator before the split, and the committed Plains files are untouched. (Sixty of that run's files
match the committed ones; nine differ only in mesh datablock names, which follow run order and which
the loader does not read.) Triangles near, far and wreck: tipple 10,530 / 440 / 3,314; headframe 2,420 / 260 /
1,757; powerhouse 2,006 / 48 / 566; a car 2,500 to 2,916 / 26 to 58 / 622 to 807; locomotive 6,506 /
78 / 2,405; a house 1,690 / 34 / 217; store 1,956 / 30 / 360; church 1,280 / 34 / 287; depot 1,402 /
26 / 165; water tower 1,078 / 94 / 514. Far meshes have no end range: the mine draws at 3 km, where at
2,560 px its stack is about 2 px wide and 17 px tall. `AppalachiaModelsTests` holds the file list, the
mine's parts and the `smoke0` point. On the merged tree the default unit tier passes
(10,050), as do the release-tier sweeps of the generated-world classes (15) and the engine suite
`generated-models`, which stands every model in `Names`, with no engine error. The orchestrator reviewed two
rounds of sheets and sent the first back: a tipple barely twice a house and gone by 1.5 km, cars and
locomotive nearly black with little detail, a sawtooth store wreck, car wrecks that were the body on
its side. The user passed the models as a first version (decision 30). No frame time was measured; nothing was run on the Deck, in a headset or against a plane's
collision. Pictures are in `Z:\CSVM\.scratchKeep\appalachia-brief\e11\` (`sheet.jpg`, `montage.jpg`,
`mine.jpg`, `pairs.jpg`).

**Open, for the verdict or a later item.**
- At 3 km the headframe's legs are about a pixel wide; thicker legs on its far mesh would hold it.
- The hopper and boxcar wrecks read as sagged burnt tubs more than as cars.
- The mine's offsets are held in the generator and in `GeneratedModels`, with no test that they agree.
- A part's debris and death effects start at its own origin: for the tipple that is the house's middle,
  not the gallery or the slate tower.
- The models were shot on flat ground. F14 checks the mine on a hillside and against a siding's room.

**Original approach (kept for reference).**

**Goal.** A generator pipeline that builds models with CC0 photo materials and more geometry than the
Plains', and with it the coal-town set: mine head and tipple, company house, company store, church,
depot, water tower, and static rolling stock. Each has a wreck and a far stand-in and is destructible.

**Evidence (confidence: lead-only).** The Plains pipeline is `CSVM/data/plains_models/plains.py` with a
destructible definition built in code (`GeneratedModels`); decision 4 picks Poly Haven materials.

**Approach.** Extend the Plains generator into a shared module and write `appalachia.py` on it. Fetch
the chosen CC0 materials once, record their names and licence in the models' folder, and bake them with
ambient shading and dirt into each model's texture set. Raise the geometry: framing, trusses, windows
with depth, stairs, chutes and pipes. Show a contact sheet of every model, its wreck and its stand-in.

**Model recommendation.** high.

**Verify.** The user's verdict on the contact sheet and on the models standing in a world, in both sky
states once they exist; `RunTests.ps1 -Suite generated-models`; each model dies into its wreck.

**⚠ Traps.** Only CC0 sources; a Sketchfab or other licensed asset is not this decision. Size anything
flown through or near for the largest plane. The Plains' models must keep their bytes when their
generator becomes a shared module.

## E12 ☑ Farm, lumber-camp and hideout models

**Landed.** Twenty-six models written by `CSVM/data/appalachia_models/farms.py` on E11's pipeline, each
a destructible with a wreck, debris hulls and a far stand-in, 103 files and 8.7 MB.
- The farm: a two-storey fieldstone `farmhouse` with a porch and gable chimneys and its second paint
  `farmhouse_2` (tan stone, brown tin, the first one's wreck), a `bank_barn` (stone lower storey, red
  board upper, forebay, cupolas, an earth ramp to the upper doors), `springhouse`, `corn_crib`,
  `silo`, `chicken_house`, `wagon_shed` with a hay wagon, `pump_trough`, and two 24 m fence runs,
  `fence_split` (a worm fence) and `fence_wire` (posts, wire and a gate).
- The lumber camp: an open-sided `sawmill` with a boiler house and stack, `log_deck`,
  `lumber_stacks`, `bunkhouse`, `cookhouse`, `camp_stable`, `log_loader` (an A-frame with
  cable) and a `log_car` on E11's standard-gauge truck, so it stands on B6's rails.
- The hideout: a `tipple_ruin` with a fallen gallery, a boarded `mine_portal` in a mound, a `still`
  under a lean-to, a `plane_shelter` under netting, a `fuel_dump` under a tarp, a `lookout` tower
  and a `radio_mast` with a hut. The Plains' tents and crates stand with them unchanged.

**What F15 and F16 read.**
- `GeneratedModels.Complexes` holds three groups with (x, z) offsets about one point: `farmstead`
  (ten parts within about 50 m), `lumber_camp` (eight parts, the sawmill at the origin, quarters 50 m
  to one side) and `hideout` (eleven parts, the shelter at (46, 38)). `--debug-models` stands each
  by its name. `FarmModelsTests` holds the offsets equal to `farms.py`'s tables, which it reads with
  a pattern over the dict literals.
- The level bank barn is the only barn: its ramp faces -Z and its forebay the yard. No sloped variant
  was built, since a yard is levelled.
- The plane shelter is 36 m wide and 22 m deep with 10.8 m clear under the front truss. The Balmoral
  (27.2 m, 9.4 m tall) stands under it with 4.4 m a side and about 1.4 m over the fin. Nothing is flown
  through it.
- The mine portal's hill is a free-standing mound. F16 sets it against a slope.
- Smoke: `SmokeOf("sawmill")` is the file's `smoke0` node at the stack's mouth.
- Hit points, all TUNE: bank barn 80; farmhouse, sawmill and tipple ruin 60; bunkhouse, cookhouse and
  plane shelter 40; silo and mine portal 30; springhouse, wagon shed, camp stable, log loader, log car,
  radio mast and fuel dump 20; corn crib, chicken house, log deck, lumber stacks, lookout and still 15;
  pump and fences 5. The fuel dump blasts 20 over 25 m and the still 10 over 12 m.
- The Plains' code-built post-and-rail fences still serve a yard; the two fence models are for field
  edges.

**Verified.** The 119 model files E11 and E13 committed are unchanged, and `model_kit.py` is
untouched. On the merged tree the default unit tier passes (10,071), with the release-tier sweeps of
the neighbouring classes (16) and the engine suite `generated-models` with no engine error. Triangles
near, far and wreck: farmhouse 3,637 / 66 / 589, bank barn 3,114 / 28 / 894, sawmill 1,741 / 78 / 507,
tipple ruin 2,501 / 52 / 606, plane shelter 1,848 / 48 / 1,097; the props run 168 to 1,804 near. The
game sheets show every model intact and wrecked at the first pad of seed 1, and each group from 150 m
and 600 m, under Enhanced, with the hideout under original graphics as well.

**Open.**
- The user passed the models as a first version (decision 41).
- Most wrecks hold 15 to 30 % of the near count, under the third the brief asked.
- The chicken house, springhouse and corn crib are under 1,000 triangles each.
- The bark on the log deck and log car reads grey and mottled, and the corn crib's stand-in is a
  strong gold.
- The plane shelter's netting is one flat rectangle, and the tipple ruin still reads as a standing
  building from 150 m.
- Every shot stands on flat pad ground. Nothing has been placed on a slope or seen with a plane under
  the shelter.
- The bank barn's atlas is 2,048 px and 1.15 MB; 1,024 px would save about 0.85 MB.
- Six more Poly Haven CC0 photos are listed in `MATERIALS.md`.

**Original approach (kept for reference).**

**Goal.** Stone farmhouse, bank barn and outbuildings; sawmill, log stacks and a bunkhouse; a collapsed
tipple, a still, and what a hideout needs beside the Plains' tents and crates. Each with a wreck and a
stand-in.

**Evidence (confidence: lead-only).** Decision 9. The Plains' tents and crates were built to be reused
on every map.

**Approach.** Write them on E11's pipeline. Reuse the Plains' tents, crates and fences as they are.

**Model recommendation.** high.

**Verify.** As E11.

**⚠ Traps.** A bank barn is built into a slope; give it a level variant, since yards are levelled.
## E13 ☑ Set-piece models: viaduct, tunnel portals, dam

**Landed.** The set pieces are kits of whole pieces in files, written by
`CSVM/data/appalachia_models/setpieces.py` on E11's pipeline, and `SetPieceKit` turns a span into the
list of pieces and their places. The viaduct is stone, with semicircular arches of 40 m clear span on a
45 m pitch: a bay, piers of 4 to 32 m in 4 m steps, a starling for a pier in the river, and an abutment
with raked wing walls. The tunnel has two bores (decision 31), 40 m wide with its crown at 22 m and 24
m wide with its crown at 15 m: a portal each (the large one with a tall parapet, pilasters and a double
ring, the small one plain), a 48 m mouth lining behind each portal and a deep lining between. The
lining's inside is a self-lit node with its light baked in: a soot-black crown, dark brick, daylight
falling off over 60 to 80 m from a mouth, a lamp at a refuge niche every 12 m on alternating walls with
a pool on wall and floor. Its outer shell casts the sun's shadow, so the bore is shaded without ground
over it. The dam is pale weathered concrete with lift lines, joints and streaks: blocks of 10 to 50 m,
a four-bay gated spillway with a stilling basin, an abutment with a stair, an intake tower, a crest
road with parapet and lamps. The landmark pieces have no hit points and no wreck (decision 12). Their
works are destructibles with a wreck and a far stand-in each: `hydro_powerhouse` (three penstocks from
the dam's face), `transformer_yard`, `pylon`, `signal_box`, `tool_house`, `vent_house` and `tie_stack`.
61 files, 8.1 MB; three more Poly Haven CC0 photos are listed in `MATERIALS.md`.

**The two questions the item opened with.** The largest plane is the Balmoral, 27.2 m of span and 9.4 m
tall, read from the flight models' boxes; the Warhawk is 21.9 m and the Firebrand 19.4 m. An arch
passes it with 6.3 m a side at the rail's 30 m (decision 32), the large bore with 6.4 m; the small bore
passes Kestrel, Peacemaker, Avenger, Brigand, Fury, Bloodhawk and the Autogyro with 3 m or more a side.
A model cannot be built per world: the loader reads fixed files, so a set piece is assembled from
whole pieces and the remainder of a span goes to the bank or the cutting.

**What F17 reads, and must still do.**
- `SetPieceKit.Viaduct(length, ground, water)`, `Tunnel(length, small)`, `Dam(crest, ground)`, `Toe`,
  `Assembly` (the debug sets), each a list of `Piece(Model, Along, Across, Y, Heading)`; a piece is
  placed by its own origin through `PlacedObject`'s `Origin` flag. `--debug-models` stands `viaduct`
  (30 m), `viaduct20`, `viaduct40`, `tunnel`, `tunnel_small` and `dam`.
- The rail: `GeneratedRail.ViaductAbove` 18 to 28 for a formation 30 m over the water, and
  `GeneratedRailTests`' height range with it; the span stays straight and level, since whole bays
  leave a 0.7 m gap at the parapet on a 300 m curve; `rail_tunnel_depth` above the bore's height plus
  cover.
- The ground: its triangles removed inside the bore at each portal, opened under the dam, the lake
  flooded, the fan house stood on the ridge over the bore, the bore's size rolled per world.
- Light: `SetPieceKit.LampsOf` and `Lamps` answer the lamp points (the files' `lampN` nodes). Real
  lights go through `WorldLights.AddSource`, which ranks the nearest and lights planes and rolling
  stock in both graphics modes; a start is colour (1.0, 0.80, 0.46), range 3 to 10, scalar 0.5,
  submitted within about 150 m of a viewer. The lining ignores scene light, so its baked pools stay.
  The sky's ambient light still reaches a plane inside, and original graphics has no sun shadow: an
  object inside is dimmed through `SceneBuilder.TintParam` per instance.
- Wires: the pylon's `wire0` to `wire6` nodes. Smoke: the fan house's `smoke0`.
- Hit points, all TUNE: powerhouse 150, transformer yard 60, pylon 40, signal box 40, tool house 20,
  `vent_house` 60, tie stack 15.

**Verified.** E11's committed files are unchanged. `SetPieceKitTests` holds the kits' sums, the lamp
rhythm through both bores and the files' lamp nodes. On the merged tree the default unit tier passes
(10,065) with the release-tier sweeps of the neighbouring classes (16) and the engine suite
`generated-models`, which casts rays through an arch and a bore, with no engine error. A boxcar 150 m
inside the bore is shaded under Enhanced with no sun patch on the ballast. Triangles near and far:
viaduct bay 2,282 / 58, portal 1,274 and 902 / 67, a lining 60 / 36 with 1,250 to 2,414 self-lit, dam
block 460 to 766 / 60, spillway 1,109 / 78, abutment 2,187 / 33, intake 3,362 / 20, powerhouse 3,258 /
90, transformer yard 3,210 / 70, pylon 3,424 / 44. Far meshes have no end range. The orchestrator
reviewed two rounds of sheets and sent the first back: a dam that read as a brown earth ramp, a bore
lit like a bright brick hall, ziggurat wing walls, a large portal with no presence. No frame time was
measured; nothing was run on the Deck or in a headset. Pictures are in
`Z:\CSVM\.scratchKeep\appalachia-brief\e13\` (`sheet.jpg`, `montage.jpg`, `pairs.jpg`, `reference.jpg`).

**Open, for the verdict or a later item.**
- The user passed the models as a first version (decision 34). The flight through an arch and each
  bore in a live session is owed (the suite has ray probes only).
- A dam block is 460 to 766 triangles, under the detail of the works; the detail is in the spillway,
  abutment and intake.
- The bore's walls read reddish brown, and from 150 m a mouth shows a dim lit inside, not a black hole.
- At 4 km the dam is a pale strip and the viaduct is faint.
- The dam was shot on dry ground and the tunnel with no ridge over it.

**Original approach (kept for reference).**

**Goal.** A many-arched stone or concrete viaduct, a tunnel's two portals with its lining, and a
concrete dam with its powerhouse, transformer yard and pylons, each built to fit the span or valley it
is given, with collision a plane can fly through or past.

**Evidence (confidence: lead-only).** Decisions 7 and 12. The Plains' fly-through barn was first sized
for small planes and a larger plane crashed in it.

**Approach.** Parametric generators: the viaduct takes a length and a height and lays whole arches; the
dam takes a crest length and a height; the tunnel takes a length. Produce a small set of sizes the
placer picks from, or build per world if the loader allows. The landmarks have no wreck; their works
(powerhouse, pylons, signal box, water tower, portal works) are separate destructible models.

**Model recommendation.** high.

**Verify.** The user's verdict on a contact sheet; each arch and the tunnel flown with the largest plane
in a live `--fly` session.

**⚠ Traps.** A one-frame harness can miss enabled collision shapes; settle a collider claim in a live
session.

## E21 ☑ Our own flak battery and sortie dump (#470)

**Landed.** The user passed the models (decision 60). A strike or a ground defence over this biome
places a flak battery and a supply dump of the biome's own, named in the profile group `sortie`,
which the other three profiles carry empty.
- **Models** (`data/appalachia_models/sortie.py`, `-Species sortie`): `flak_pit` (its textures keep the stem `ap_flak_battery`; `flak_battery` is the Plains battery), a sandbagged pit
  with a gun on a pedestal mount and an ammunition stack beside it, and the dump's `dump_stack`,
  `dump_tarp` and `dump_drums`, each with a wreck and a far stand-in. The battery's file carries
  `turret0` and `gun0` beside `near0` and the empties `turret`, `gun` and `firepoint`.
- **The gun is the chapter AA gun's.** `SupplyDump.Battery` builds the model under a node named so
  that `ai.zrd`'s `MSG_TUR_AAA` entry (`aagun**`, parts `turret`, `gun`, `firepoint`) binds it, and
  `TurretEmplacementRuntime.Adopt` wakes it as it wakes a chapter copy. It fires the same round at
  the same rate: the adoption line reads `MSG_TUR_AAA wep_27 refire 1-1.8 s range 500 m ammo 9999`
  for our battery and for a chapter `aagun01` copy alike.
- **Its pool is its own.** The battery dies by a `GeneratedModels` pool of 30 HP (class `Ammo`) into
  its wreck with debris. `AnimRuntime.IndexNames` indexes the copy's names without the pool of the
  chapter definition its name matches, so no `destroy_aagun**` write runs against it.
- **A biome's battery buys flak.** `CareerSorties.Generate` takes the profile's battery name, so a
  borrowed chapter that ships no gun still gets flak here; `CareerDirector` passes
  `grid.Profile.Sortie.Battery`. A profile with `"sortie": { "battery": null, "dump": {} }` places
  what it placed before.
- **The dump is per biome inside `SupplyDump`.** `KitFor` takes the profile's map from dump part to
  model, and the layout spaces each part by its model's footprint.
- **Guns follow their dump on a generated world.** `Site.PlaceTargets` wraps the grid `Settle` in
  `SupplyDump.Follow`, as main does on a chapter world, so a battery keeps its place on the dump's
  ring when the dump moves to clear ground.

**What later items read.**
- A new sortie model goes in `GeneratedModels.Specs` (a battery with a `Gun` rig matching its file's
  empties, which `AppalachiaModelsTests` compares) and, for a dump part, `GeneratedSettlements.Halves`.
- The battery's rounds are `wep_27`, the AA flak rocket. Under Enhanced each round in flight carries
  the rocket light (`Projectile.SubmitInFlight`, `RocketGlow`), and a flak rocket leaves the gun
  slowly, so a firing battery stands in a red pool of light. Chapter AA guns do the same.
- `--reduce-flashing` takes a word: the bare flag reads as off.
- #470's wider ask (the battery for C5, the desert and the Plains) is a profile line per biome now.

**Verified.** On the merged tree the default unit tier passes (10,199) with the release tier of the
generated-world, model, career, supply dump and turret classes (32), and the engine suites
`generated-models`, `career-overland`, `career-worlds` and `career-zeppelin-heights` with no engine error.
In a seed 14 Appalachia strike under `--det` our battery logs the chapter gun's adoption line, its rounds
hit the player (`shot hit P1 (tail->tail): wep_27`), it dies under fire into its wreck with 7 debris
pieces, and no `destroy_aagun**` no-op line is written; `career-worlds` logs 23 adoption lines, all the
same. `SupplyDumpTests.DumpsSettleOnOneGround` holds a gun to its moved dump.

**Open.**
- Pale and brown blades lie flat on the ground round some sites (the debug row at -1660, -6066 and a
  field in the seed 14 sortie). They are the world's alpha-scissor ground surfaces, not a model part:
  they stay with the models moved 250 m away and with vegetation off, and go only when the
  `scissor-surfaces` class is hidden.
- A battery that follows its dump can move up to 72 m; one unit assertion and one sortie cover it.
- The battery dies sooner under `--fire` from the nose view than from the chase view; the cause is
  the player's own fire path and is not traced.
- Not seen in motion, in multiplayer, on the Deck or in the headset.

**Original approach (kept for reference).** Build the battery and a dump on E11's pipeline. Let a
biome's profile name its own dump and battery models, chosen inside `SupplyDump` and `PlaceDump` and
falling back to what they build today where it names none, so every other world places what it
places today. The first round set the chapter's `destroy_aagun**` pool dormant on the copy; the
second indexes names only.

**⚠ Traps.** The career branch owns `CareerSorties.cs`; announce a change to the Career-Mode session
before it lands. A changed model table moves no draw only if the fallback path draws exactly as today.

## E22 ☑ Our own explosion, fire, smoke and debris effects (#455)

**Landed.** Every destructible of this biome dies with effects of our own, named by class in
`GeneratedModels`, one place per model. The effects are sprite emitters on the engine's existing
effect path (decision 44): `GeneratedEffects.cs` builds their definitions in code over the compiled
`PUFFER_STATE` schema under `apfx_` names, from 14 sprites painted by `effects.py`
(`CSVM/data/appalachia_models/effects/`, 0.27 MB), and stages them only on a world that places a
model naming them. The Plains' models, the landmarks and every chapter keep the original's effects
(decision 21).

| Class | Models | What plays | Smoke gone at |
|---|---|---|---|
| House | houses, store, church, depot, signal box, vent house, farmhouse, bank barn, camp buildings, plane shelter | blast, fire for 21 s, a dark leaning column | 33.5 s |
| Works | tipple, headframe, powerhouses, transformer yard, sawmill, tipple ruin | 1.8 times a house's, at two or three sites along a long model | 56.5 s |
| Small | train cars, sheds, small props, mine portal | half a house's | 22.5 s |
| Engine | locomotive | a house's blast and smoke over a small fire | 33.5 s |
| Fuel | fuel dump, still | an oil blast, three small blasts after it, a tall fire for 85 s under a black column | 105.5 s |
| Timber | log deck, lumber stacks, tie stack, fences | no fireball; a long fire with sparks, a pale column, a smoulder | 100.5 s |
| Mast | pylon, radio mast, lookout, water tower, silo | the model tips over whole, collapse dust, a small fire | 15 s |
| Standing | the powerhouse's, the sawmill's and the vent house's stacks | 8 s stretches called again as they stop | while it stands |

The fireball is one body: lumps born together out of one hot core, hot to the edge, with the soot
arriving in the first smoke ball. Debris is the wreck pieces a model's file exports, thrown on a
closed-form arc (`GeneratedModels.Arc`) and landing in `apfx_debris_dust`. Under Enhanced a blast adds
a burst light and a heat shimmer and a fire lights the ground through `WorldLights`; original graphics
plays the same sprites as painted.

Four emitter keys are ours, each defaulting to the original's behaviour: a spawn-shape multiply,
`near_soft` (our sprites fade in between 12 and 40 m of view depth, where the original's `NEAR_FADE`
culls at 70 m), `bounce` (embers off the level plane through the emitter) and `soft_particles` on
smoke (the depth fade the chapters' flames already use).

**What later items read.**
- F14 calls `GeneratedEffects.Stand()` for a spoil heap's smoke (`apfx_heap_smoke`); no model uses
  it yet. Standing smoke keeps the nearest 6 sources within 3.2 km of the camera.
- Standing smoke needs the effects runtime, which a flight session builds at start. A `--freecam`
  stage without `--destroy` builds none and its stacks do not smoke.
- Pools: 16 houses burn at once; a 17th death inside 33.5 s takes the copy called longest ago and
  that house's fire and column vanish. The timber pool covers 4 fences, so a strafed fence line
  recycles. Landing dust is never recycled: a piece landing with all 24 copies busy lands without it.
- A mast's wreck holds the fallen structure as static mesh, so the standing model's own meshes are
  turned about the foot and handed back at the landing. The falling model is not solid.
- Effect sites and the ember bounce sit on the level plane through a model's anchor, not on a slope.
- The killing hit plays no damage stage for our sets; gradual damage still plays the chapter's smoke
  and fire stages.
- The engine gives a burst light and shimmer to weapon impacts only;
  `WorldEffectsFactory.RouteGenerated` registers both for our blasts.
- A fluid-simulation flipbook path (six-way lit smoke) was prototyped and not built on. Its bake
  script and atlases are outside the repository.

**Verified.** On the merged tree the default unit tier passes (10,088) with the release tier of the
generated-world, forest, model and career classes (18), and the engine suites `generated-models` and
`career-zeppelin-heights` with no engine error. `GeneratedEffectsTests` holds the definitions against
the schema and every model's class. A chapter's and a Plains model's death are pixel-identical before
and after at two moments each. Two `--det` runs of one model of every class killed at once, and of a
fuel dump's chain through a tool house, a boxcar and a still, print the same death, at-rest and
damage lines. The user judged the prototype and the set from stills.

**Open.**
- Twelve houses killed in one frame cost about 0.2 ms a frame on the desktop at 1920x1080 (2.37 ms in
  the second after the blasts against 2.14 ms as the smoke clears). The first second shares its
  window with the world's load and is not measured, and the Deck's cost is G20's.
- Nothing was judged in motion: the near fade, the masts tipping, the embers, a pool recycle.
- A blast lights the meadow orange out to about 180 m for most of a second; twelve at once is a lot
  of light. It is the engine's large-fireball shape.
- The columns of a burning row are copies with one flat top.
- Under original graphics every lump of the fireball shows its yellow core.
- The stack plume is about 30 m tall and ends abruptly.
- A wreck's standing stump pops back as a toppled mast lands, and a topple was not seen on a
  multiplayer client.
- Not seen on the Deck or in the headset; the depth fade's stereo view rests on the chapters' flames
  using the same term.

**Original approach (kept for reference).** Start with a prototype of one fireball, one smoke column
and one debris throw on a coal house, shown beside the original effect at the same framing for the
user's verdict. Then build the set and point this biome's definitions at it. The prototype showed the
house dying three ways (borrowed, sprites, baked flipbooks) and the user chose the sprites.

**⚠ Traps.** Debris and chain damage are simulation state and must stay deterministic. `Puffer.cs`,
`EmitterRenderer.cs`, `PufferState.cs` and `AnimProgram.cs` are shared with every chapter, so a new
emitter key defaults to the original's behaviour and a change there is proved on a chapter's frame.

# Wave F, the settlement

## F14 ☑ Coal towns and their spoil heaps

**Landed.** The user passed it (decision 57). A railed world of this biome lays one to three coal
towns, each at a siding, behind the profile group `coal_towns`, which the other three profiles carry
at zero.
- **Siting.** `GeneratedCoalTowns.Lay` runs from the `Grid` after the settlements, on a seeded stream
  of its own, and tries the sidings in a seeded order. A town that does not fit puts the ground back
  (`Grid.SaveHeights`, `RestoreHeights`) and the next siding is tried.
- **A town stands in its siding's frame** (along the siding, and up, away from the main line), and
  every building faces the track. The tipple stands near the siding's outer end with its middle track
  on the siding, or on the main line where its legs would float. The headframe and powerhouse take
  the mine complex's offsets from `GeneratedModels.Complexes`, the vent house and portal stand up the
  slope, loaded hoppers stand under the tipple and empties along the siding, and half the towns get a
  locomotive. The depot and water tower stand by the rail bed, the store and church on the street
  above, and the house rows (`rows_min` to `rows_max`, one paint a row) step up to 12 m to stay on
  the contour.
- **A footprint is checked every 4 m**: clear of water, rock, pads, beds, pins and the main line, a
  rise of at most `rise` (1.2 m) or `works_rise` (6 m) for the mine's buildings, and 2 m from every
  other footprint. A model rests at its footprint's lowest point, and no building's ground moves.
  Under a tipple leg more than half a metre over the ground the quads are filled to the rail's graded
  level (`Grid.Reshape`).
- **Spoil heaps are ground, cut fine.** Each quad a heap touches is cut into 8 m cells
  (`GeneratedCoalTowns.HeapCutMetres`, `Grid.HeapsOn`), each corner lifted onto the heap's shape, a
  cone from a point or a ridge from a crest line, 30 to 50 m high on a radius of 50 to 82 m, with
  flanks of 28 to 38 degrees. `Grid.HeightAt` reads the same cells and collision is built from the
  drawn triangles, so a plane hits what it sees. A heap stands 100 m off the rail, 40 m off water,
  clear of every footprint, and only where the ground under it varies by less than half its height.
- **Coal-waste ground and a clearing.** Heap quads and the quad under each mine building draw the
  profile's `yard` ground (`appalachia_culm`), take no tree, litter or stone, and `ForestCover.Clear`
  opens a frayed clearing of `forest_clear` metres round every footprint and heap foot.
- **One heap smokes.** `WorldSession` stands the heap smoke (a thin pale plume in the effect kit, no
  new sprite) on the first heap's real top.

**What later items read.**
- `Grid.CoalTowns` lists each town as `Town(Siding, Origin, Along, Up, Models, Heaps, Smoke,
  Footprints, Clear)` with `Heading`, `Bounds` and `Distance`, for the landmarks and sites of G18 and
  the port of G19.
- A landform smaller than about three quads cannot ride the 64 m mesh: 18 to 34 m over a 70 to 110 m
  radius drew as flat stains. Cut the quads it touches and carry the heights in the cut, and make
  `HeightAt` read the same cells.
- In a world with coal towns no natural edge strip (B11's scrub and rock strips) is drawn over yard
  ground; they showed as pale blades on the culm. The Plains' yards are unchanged.
- A tipple pad reshapes the valley floor after the valley line is recorded, so
  `ParallelRidgesTests.AssertLines` skips floor points inside a town's bounds.
- E12's boarded `mine_portal` stands in for a working portal; no model exists for one.
- A heap quad costs 128 triangles for 2: seed 1 adds 2,016 and seed 2 adds 10,962, on top of B24's cut.
- Seeds 1 to 8 lay 2, 3, 2, 3, 2, 1, 2, 2 towns before the flatness rule for heaps, which dropped
  one on seed 1; a seed can lay fewer than `towns_min` when its sidings run out.

**Verified.** On the merged tree the default unit tier passes (10,176) with the release tier of the
generated-world, forest, model, island and career classes (32), and the engine suites `generated-models`,
`career-zeppelin-heights`, `career-overland` and `career-worlds` with no engine error. The 189-line mesh
hash is identical to the sandstone's landing on every line, so the Plains, the desert and the islands did
not move. `GeneratedCoalTownsTests` holds, on seed 1 in the unit tier and on seeds 1 to 8 in the release
tier: each town at its siding with its heading and its required parts; footprints on their ground within
5 cm and within the rise; clear of bed, rail, water, rock, pads and forest, with no overlaps outside the
mine's own parts; heaps clear of the rail and the buildings, on culm, free of forest, with flanks of 28 to
38 degrees; the smoke point on a heap's top; two seeds laying the same towns twice; the other biomes
laying none.

**Open.**
- Brown hatched streaks lie on the grass near the seed 2 heaps. They are B11's scrub edge strips,
  stretched along the strip on flat ground; they show with the coal towns off and go with
  `ground_edges.fade` at 0. The user saw them named and did not pick them (decision 57).
- The plume is short in the stills (2.5 s into a flight); it is not seen grown or in motion.
- At 20 m a few stretched texels show in the frayed edge at a heap's foot, and seed 2's ridge heap
  can look flat-topped from a low angle along its 128 m crest.
- The house rows are tidy grids and most towns sit on the flat floor, not against the ridge foot.
- Seeds past 8 are not surveyed; the Deck's cost is not measured (G20); provisional desktop cost at
  50 m from a town is gpu_ms 2.24 to 2.52 with the first round's heaps.
- Not seen in motion, in multiplayer, on the Deck or in the headset.

**Original approach (kept for reference).** A town kind placed where the rail has a siding and the
floor is wide enough. Spoil heaps are a small world-space landform (conical and ridge-shaped mounds
in the coal-waste ground) with a borrowed smoke effect on some. The count is a profile group the
other biomes set to 0. The first round lifted the heaps on the 64 m mesh, which could not carry them.

**⚠ Traps.** Settlement tests are the slow ones of the unit phase; share one solved world per test
class and keep many-seed sweeps in the release tier.

## F15 ◐ Valley farms and their fields

**Landed after four rounds; the user passed the layout, the edges and the colours (decision 76) and the
corn close up (decision 81). The build time is open.**
- **Layout.** `GeneratedFarms.Lay` lays blocks of strip fields along each valley's floor line
  (`ParallelRidges.ValleyLine`), on both sides of the valley lane, from the floor line outward. A floor
  stretch where no block fits tries two half blocks, and a block whose end side leans more than 31
  degrees is dropped. The strips of a block bend together at a node every `bend_step` (160 m) by up to
  `strip_bend` (14 m), and each field is one convex piece per node span.
- **Where a field may lie.** `Arable` holds a point to the floor (within `floor_above`, 24 m, of the
  floor line), to a gentle slope, off river and creek beds and their keeps (`GeneratedLines.BedOrWithin`),
  off the rail (`GeneratedRail.Within`), off pads, towns, rock and woodlots. A piece with a corner that
  fails is dropped, and so is a field holding rock or water on an 8 m grid.
- **Ground.** A field is a set of convex pieces cut into the ground mesh in `BuildChunk`
  (`Grid.Farms`, `PlotsOn`, `PlotAt`). Its ground is one of the Plains' field kinds through the shared
  `GeneratedWorld.FieldKind` (ripe and young wheat, fallow, stubble), pasture, or one of two shared kinds
  written by `field_ground.py`: `field_corn` and `field_hay`. All pieces of a field share one row
  direction.
- **Crops close up.** Corn and hay are parameter sets of the Plains' wheat cover, the slightly crossed
  cards of `GroundCover.Cover.Wheat`, picked through `GeneratedWorld.CoverPicks`. Hay stands 0.45 m with
  `cover_min_saturation` 0.52, so its cards grow on the windrows alone. Corn stands 2.4 m in rows 2 m
  apart (`cover_rows`): the 256 px ground picture draws one texel a metre, so a row fills one texel and
  its lane the next, the picture shows the rows without cards, and the cards stand on the picture's rows
  in direction, spacing and phase. Its cards turn tan from 82 % of their height (`cover_top_tint`,
  `cover_top_from`) and their art is stretched along the row (`cover_art_span`). Each cover pick with a
  look of its own has its own material (`GroundCover.Look`); a pick with the defaults draws as before.
- **Edges.** Two fields meet with nothing between them. A side with no field within 6 m past it takes a
  rim in the meadow's own picture (`appalachia_meadow_edge`) that fades by the nearest side. A share of
  sides carries a hedge, the meadow darkened by `hedge_tone` with a tree row on it
  (`ForestCover.FarmRows`), a dark green line under original graphics. A verge is cut round yards only.
- **Farmsteads.** The Plains' yard is reused with changes; `GeneratedFences` is not.
- **Lanes.** Every lane is a road of the shared `GeneratedRoads` module, which knows no farm or biome.
  A caller builds a `Network` of nodes (a node may pin a heading, and the metres along at which a road
  starting there begins) and links, and `Plan(network, profile.Roads)` returns each `Road`'s
  centreline, metres along and half width per sample. `Road.Pieces` cuts a road into convex pieces
  that the ground mesh cuts as it cuts a field, so a road lies on any biome's ground. A chain of links
  through two-link nodes is one road. At a node of three or more links the two nearest opposite run
  through and the others are spurs whose mouths flare as a curb return. A corner rounds on an arc of
  `roads.turn_radius` (25 m), made of cubic Beziers, and a link between two headed nodes eases as a
  cubic Bezier. The picture of the meadow and of the track strip runs in metres along the road and
  across it (`Piece.Map`), so neither a curve nor a joint shows a seam. Each block plans its lanes
  before its fields (`GeneratedFarms.Lanes`). The valley lane eases in from the last block's end
  where the ground is open, over the shortest stretch that keeps to the radius (`Join`), and its
  picture runs on from the last block's. The farmstead lane climbs its strip side with a node at each
  bend and joins the valley lane at a flared T (`junction_radius` 8 m); a spur leaves its junction
  on its own link's way. A valley lane's end that no eased start meets rounds off on open ground
  (`Road.Rounded`, a half circle) and lies along the block's end side where an earlier block's ground
  lies past it, so a lane ends at its last field and none reaches the map's border band or the
  extension past it. A block is laid as
  before: its fields and hedges are drawn and kept by the same rules, and the later blocks' checks
  read the ground the straight lanes took (the floor's band, a straight link, the farmstead's
  strips), so the seeded stream and every block's extent, yard and crops stay as they were. Only then
  do the drawn lanes, the block's and the earlier blocks', clip its fields and hedges
  (`GeneratedFarms.GiveWay`): a plot keeps what lies past either edge of each lane piece reaching
  into it. A field keeps only its largest part, where that is a quarter of it and as wide as
  `roads.sliver` (40 m) or half its own width, so no strip is left across a road; a hedge keeps each
  part over a quarter. A field or hedge between the floor line and the valley lane shallower across
  than the sliver goes. The eased starts, the flares and the arcs take field ground. Every farm keeps
  its extent, yard and crop order. A lane piece whose corner reaches a creek bed is dropped.
  After the farms, `GeneratedCamps.Link` joins each lumber camp and coal town to the lanes with roads
  `Plan` flares onto them (`onto`): a camp's track meeting a lane ends there in a junction, its way on
  past the lane a second spur, and one meeting none runs on to the nearest lane point within
  `track_reach` that it meets at 45 degrees or more over open ground. A town's road leaves 20 m past
  its buildings the same way, a joined camp's road counting as a lane. A camp or town no straight way
  reaches goes by the rail: along either side of it, 24 m from its middle, and over it square at a
  level crossing where the ground lies at the formation's level, off a siding, a bridge, a viaduct and
  a tunnel. No road crosses a field or water no ford crosses, and a hideout keeps its quiet ground. The profile's `roads` group (`width` 7 m, `turn_radius`,
  `junction_radius`, `keep` 0, `sliver`, `texture`) stands in all four profiles, zero outside this
  biome.
- **Forest.** `ForestCover` lays no forest in a field (`Clear` is 0 there) and keeps woodlots
  (`Woodlot`).
- **Profile.** The `farms` group (`BiomeProfile.FarmTune`) stands in all four profiles, zero outside this
  biome. A Plains profile grows corn by a profile edit alone
  (`APlainsProfileGrowsCornByAProfileEditAlone`).
- **Seed 1.** About 5,800 fields cover 60 % of the open floor; seeds 1 to 5 lie between 58 and 66 %.

**What later items read.**
- `Grid.PlotAt` and `Grid.Farms` say where fields lie; a camp, a hideout, a strip or a set piece keeps
  off them or must be laid before `GeneratedFarms.Lay`, which runs after the coal towns in the `Grid`
  constructor. A reservoir (F17) has to flood before the farms are laid; `Arable` reads lakes through
  `GeneratedLines.OnBed`.
- The measurement rig for a quiet machine is kept in `.scratchKeep\appalachia-brief\f15\perf`
  (`cost.ps1` for the frame cost at the poses `valley80` and `cornB60`, `instrumented-r4` for the
  per-stage build clock).

**Verified.** On the merged tree the default unit tier passes (10,282) with the release tier of the
generated-world, farm and career classes (41) and the engine suites `generated-models`,
`career-worlds`, `career-overland`, `career-zeppelin-heights`, `career-waypoint-patrol`, `career-ground-defence`, `graphics-vegetation-quality` and `fog-state` with no engine error; the mesh hash
proof matches on all 189 lines, so the other biomes' ground is unchanged. `FarmsHoldOverSeeds` holds the
rules over seeds 1 to 40: no field on a line, in water, on rock or under forest, and none on a slope.
The orchestrator viewed the round 3 and round 4 tiles at full size: the valley at 80 m is a patchwork of
strips with hedges and tree rows, seeds 1 and 3 are dense from above, and hay reads as straw on its
windrows.

**Open.**

- **Build time.** On seed 1 the world's solve and meshes take about 3 to 6 s longer with farms than
  without, measured on a loaded machine, against a budget of about 2 s. `Lay` takes 1.4 to 2.5 s, and
  the ground carries about 109,000 more polygons (418,000 against 309,000): each plotted quad is split
  into its triangles and cut by field sides, rims and meadow fragments. A smaller share does not meet
  the budget either (56 % of the floor: +4.2 s; 45 %: +3.0 s). A measurement on a quiet machine is
  owed. Drawing the fields per pixel from a mask, as the forest's edge is drawn, in place of cut pieces
  is untried.
- **Frame cost.** After round 2 the frame cost rose from 2.35 to about 2.74 ms at `valley80` and from
  2.72 to about 3.10 ms at the crest pose; it is not retaken since.
- **Corn.** The leaves are thin blades, not broad corn leaves; a card art of its own costs one more
  draw per corn cell. From 60 m the rows are very regular. The frame cost at the 60 m corn pose rose
  from about 2.36 to 2.69 ms on a loaded machine. Nothing is seen with an HD pack, where the 1,024 px
  picture draws.
- **Seed 2.** The bank across the river stays mostly empty; slope is its main cause and the slope rule
  is unchanged.
- Treeless hedges and pasture read lime green against the yellow meadow under Enhanced.
- **Lanes.** The user has not judged the eased starts and the flared T junctions by eye. Beside an
  eased start the field it crosses keeps the side away from the valley lane, so a wedge of meadow
  lies between the curve and the lane. Every coal town on seeds 1 and 12 has a road; one across a
  river from every lane on its own side of the rail would have none, as no road bridges a river. A
  level crossing's ribbon runs under the track's ballast and rails, with no planks or sign. No other
  biome lays roads yet;
  one that does needs plot grounds in its palette (`Palette.Plots`), as the farms' have.
- Round 4 was not captured under original graphics. Nothing is seen in motion, on the Deck or at the
  controls, and the farm buildings' destruction is not flown.

**Original approach (kept for reference).** Fields as world-space polygons laid outward from the river
and the rail on the floor, long strips at a right angle to the river, their ground from A2 and their
cover from the existing `crop` and `grass` kinds. Reuse `GeneratedFences` for the yards.

**⚠ Traps.** The fields cannot follow the 64 m quads here; their edges cross quads. A raster of
arable nodes puts a crop on a slope that falls between gentle nodes, and it saves no time because the
layout asks about once per node. Sampling a run every 32 m fails the slope rule. A rim cut between two
fields draws a brown outline round every field. A field whose pieces turn their rows at each bend shows
a straight seam. A hedge can run through its own block's field, a pasture can land on rock between
samples, and a track piece's corner can touch a creek bed: each has a guard and a seed in the test.
## F16 ☑ Lumber camps and pirate hideouts with a landing strip

**Landed; the user passed both looks (decisions 82 and 83) and the take-offs as built (decision 84).**
- **Module.** `GeneratedCamps.Lay` lays the hideouts, then the lumber camps and their tracks, in the
  `Grid` constructor after the forest's cut-overs are planned (`ForestCover.PlanCutOvers`) and before
  `GeneratedFarms.Lay`, which keeps off the camps' ground, the hideouts' quiet ground and the tracks.
  The camps' ground plots stand in front of the farms' in `Grid.Farms`.
- **Hideouts.** Two to four on every seed from 1 to 40, on a valley floor (decision 82). A valley
  with a coal town, a lumber camp or the rail is tried after every quiet one. A hideout keeps
  `hideout_keep` (1,800 m) from a coal town with its buildings as well as its site point, and
  `hideout_spacing` (3,000 m) from the next hideout. Its quiet ground is the strip, its departure runs
  and the grove, grown by `hideout_remote` (600 m): no farm plot lies in it, no lumber track crosses
  it, and `ForestCover` scatters clumps of trees over its floor. The buildings stand in a grove
  (`ForestCover.Grove`) with a clearing that opens onto the strip.
- **The strip.** 480 by 40 m of dirt (`Crop.Dirt`, the picture `appalachia_strip`), on a plane fitted
  to the ground and held to `strip_grade` (1.5 %). The heights are levelled a quad diagonal past the
  strip and eased back over 64 m, so the 64 m mesh draws it flat. `departure_metres` (300 m) past each
  end is kept free of forest, objects and fields, and a 3 degree approach is open over
  `approach_metres` (1,000 m). The edge is the fields' fringe: a thin frayed band of meadow along a
  straight line. The `Strip` record carries both ends on the ground, the width, the heading and a
  parking point beside the shelter, 5 to 60 m off the strip, with a forest-free way to it.
- **Lumber camps.** Two or three on 39 of the seeds 1 to 40, each below a cut-over, largest cut-over
  first, tried on a 48 m lattice up to 1,200 m past the cut, on a plane tilted along the fall by at
  most `camp_grade` (0.08). A spot no track reaches within `track_reach` (900 m) is passed over, so
  every camp has a track to the valley lane or the rail. A track fords a stream up to 12 m wide and
  keeps off coal towns. The yard is a dirt plot.
- **Reuse.** The levelling is `Grid.Reshape` with `SaveHeights` and `RestoreHeights`; the strip, the
  yard and the tracks are farm plots and the farms' lane segments; the fringe is the fields' rim.
- **Sites.** `GeneratedSites` offers a hideout as a `Base` and a lumber camp as a `Town`;
  `MissionGenerator.Hideouts` lists the hideouts. A strike from Bluefield names a hideout and puts
  its buildings on the enemy team.
- **Profile.** The `camps` group stands in all four profiles, zero or empty outside this biome.
- **Take-offs.** A hideout's `SettlementSite` carries its strip, turned by `GeneratedSites.Departing`
  so the planes leave over the end whose ground rises least. On a strike at a hideout the reserve,
  called when the first target is destroyed, stands on the strip's centre line 40 m apart
  (`MissionGenerator.OnStrip`), four to a 480 m strip, later planes following from the rear slot 5 s
  apart. `Opposition` starts each on a `TakeOffRun`, the held run a generator's surface launch uses
  (`AiGeneratorRuntime`, `Flight/Ai/PathFollower`), and hands it to the flight model at the strip's far
  end, about 55 m up at 53 m/s. A plane on its run has no collision. The first wave starts in the air.

**What later items read.**
- `SettlementSite.Strip` and `EnemyFlight.TakeOff` with `TakeOffDelay` are what a sortie reads to start
  planes on a strip; a set-piece circuit or a hideout strike of G18 can start any flight there.
  `Strip.Parking` is unused so far.
- `Camp.Reach` and `Camp.Quiet` are the ground a set piece or a reservoir (F17) keeps off. A lake has
  to be decided before `GeneratedCamps.Lay`, or the camps have to read lakes through
  `GeneratedLines.BedOrWithin`, as their `Clear` reads the lines.
- On seed 1 the solve and the meshes take about 0.3 s longer, measured before round 2; planning the
  cut-overs moved out of `ForestCover.Of` into the constructor, about 0.7 s.

**Verified.** On the merged tree the default unit tier passes (10,285) with the release tier of the
generated-world, farm, camp and career classes (42) and the engine suites `generated-models`,
`career-worlds`, `career-overland`, `career-zeppelin-heights`, `career-waypoint-patrol`,
`career-ground-defence` and `career-multi-site-strike` with no engine error; the mesh hash proof matches
on all 189 lines, so the other biomes' ground is unchanged. `CampsHoldOverSeeds` holds the rules over
seeds 1 to 40: a flat strip, an open approach, no field in the quiet ground, no camp on a coal town's
ground, a track to every lumber camp. A strike flown by a probe from Bluefield named a hideout as its
pirate base and was won. The orchestrator viewed ten round 2 tiles at full size: the hideout from 600 m
lies among scattered woods with no field near, the strip's corners are clean, and a lumber camp stands
at the forest's foot with its track running down between the fields. With the take-offs on the merged
tree the unit tier passes again (10,286) with the career and camp release classes (15) and the suites
`career-worlds`, `career-multi-site-strike`, `career-ground-defence`, `campaign-surface-vehicles`,
`generator-roster-params`, `net-ai-spawn` and `campaign-cabbie-run`. A probe flew a hideout strike: an
autogyro and a Balmoral rolled on the centre line, left the ground 214 m along and were handed over
475 m along at 54 and 58 m, and neither sank or was downed in the next 30 s.

**Open.**
- The take-offs are not seen in motion, not flown with more planes than the line-up holds, and not
  checked for a multiplayer guest or over a forested departure. The planes appear on the strip when
  the reserve is called and are not parked before.
- The lumber yard is a hard-edged rectangle of dirt, and its track runs dead straight. The cut-over
  stands up to 1.2 km from its camp and is not in one view with it.
- The strip has no wheel ruts; they need a picture of their own.
- Seed 29 has no lumber camp: its two cut-overs fail the level cut and no valley floor lies in track
  reach.
- Under original graphics the scattered woods read as flat patches from above.
- The pictures predate the last placement fixes (a camp off a coal town's ground, a farmstead yard out
  of the quiet ground). Nothing is seen in motion, on the Deck or at the controls.

**Original approach (kept for reference).** A hideout kind placed in a side valley away from towns, up
side hollows at dead mines, with a levelled strip in the dirt ground aligned with the hollow, cleared of
forest on its approach. A lumber camp kind placed at the foot of a cut-over patch from C8.

**⚠ Traps.** A hideout is meant to be hard to find from high up, but a strike has to find it; the
briefing and the lane must lead there. Among the farms a hideout reads as a field with a grove. A
farmstead yard sampled every 8 m skips its far side and reaches into the quiet ground. A hideout's site
point can keep its distance from a coal town while its buildings do not. A track that never crosses a
field leaves a third of the camps with none, so the tracks are laid before the farms. A camp track
fords streams, so the farms' water check leaves the camps' ground to the camps' test.
## F17 ◐ The set pieces placed: viaduct, tunnel, dam and reservoir

**The viaduct (decision 87) and the tunnel (decision 88) are landed; the dam is parked (decision 85).**
- **The tunnel.** `GeneratedRail.Tunnel` trims each stretch `AddTunnels` marks to the longest run where
  the drawn ground covers the crown, the lining and 1.5 m, then to two portals and whole 24 m linings.
  The pieces ride in `Span.Pieces`, reversed for the border block's images, and stand along the line,
  so a curved or graded bore works.
- **The ground at a portal.** `PortalGround` cuts the approach between the wing walls and raises a 28 m
  hill from 12 m behind each face, reaching at most half the bore; those quads draw on an 8 m grid and
  `HeightAt` reads the same ground. A ground piece with a corner inside the bore is dropped, mesh and
  collision both, and the ridge above stays closed. `Grade` stops its clamp at the faces and `OnBed`
  keeps placed things out of the cuttings. The AI's lanes and its obstacle probe read the ridge.
- **Seeds 1 to 40:** 23 bores on 20 seeds, 80 to 920 m long, several curved; a Balmoral clears 6.4 m a
  side and 12.6 m under the crown. The tool house, the tie stack and the fan house are destructible;
  the portals and linings are landmarks.
- **The crossing is planned from the river.** `GeneratedRail.PlaceViaduct` looks along 800 m of river
  either side of the planned crossing for a reach that runs nearly straight, tries the squarest turn
  first (90 down to 20 degrees) and takes the fewest whole 45 m bays, at most seven, that put both
  abutments 10 m or more off the water. No creek may run within 60 m past an abutment. Arcs at the
  rail's radius lead into the deck's ends.
- **The deck** is a straight, level span that carries the `SetPieceKit` pieces (bays, piers on their
  starlings in the water, abutments, signal box, water tower). The models carry no track: the drawn
  track's ribbon runs on across the deck between the parapets with no skirts, the same picture as the
  rest of the line. The formation stands 28 m or more over the water.
- **The viaduct's LODs.** Each viaduct piece's far mesh is its near mesh, baked alone into the
  `ap_viaduct` atlas at a lower texel density, so both LODs bake the same occlusion and grime and a
  deck that crosses the 500 m LOD distance reads as one stone.
- **The banks.** The fill runs 16 m in under the wing walls. Where a bank lies lower than an
  abutment's foot (`SetPieceKit.AbutmentDepth`, 40 m under the formation), `Grade` raises the corners
  of the foot's ground quad by the shortfall.
- **The lake's walls.** `GeneratedLines.Narrowest` and `Flood` take ground for a valley wall only
  where it stays over the level for 96 m (`WallHold`), so a rail embankment beside the river is not
  one.
- **Seeds 1 to 40:** one viaduct each with the whole river under the arches; 142 m (two bays) on 12
  seeds, 187 m on 16, 232 m on 12; the turn to the river 86 to 90 degrees on 34 seeds and 55 to 76 on
  seeds 1, 20, 24, 34 and 36; the formation 29.6 to 43.0 m over the water; a Balmoral resting on the
  water clears an arch with 6.2 m a side on every seed.
- The desert's and the Plains' spans get no models, as before. The pieces are landmarks without hit
  points (decision 12).

**What later items read.** `AddTunnels` runs on the final points after the crossing is laid, so a
change to the crossing moves the tunnels. `Rail.Faces` holds each portal's face; `RockFaceTests` skips
rock quads within 200 m of one, where the cutting is steeper than a ledge. A bridge strike needs hit
points and a wreck for the bays, or a target on the signal box. G18's circuits can lead a player
through a bore, never an AI lane.

**Verified.** On the merged tree the unit tier passes (10,289), the release tier of the generated,
biome and career classes passes (43, with `GeneratedViaductTests.ViaductsHoldOverSeeds` over forty
seeds and `GeneratedRailTests.TheRailHoldsOverManySeeds`), the mesh hash proof matches on all 189
lines, and `generated-models`, `career-worlds`, `career-overland`, `fog-state` and
`graphics-vegetation-quality` pass with no engine error. The orchestrator viewed six captures of
seeds 1 and 2 at full size. With the tunnel on the merged tree the unit tier passes again (10,290) with
the release tier of the same classes (44, `GeneratedTunnelTests.TunnelsHoldOverSeeds` among them),
the hash proof matches on all 189 lines, and `generated-models`, `career-worlds`, `career-overland`, `career-zeppelin-heights` and `fog-state` pass. The orchestrator viewed the tunnel's six
captures of seeds 1 and 2 at full size.

**The embankment (decision 89).** A viaduct's end fill holds the formation to the abutment, so no
track hangs in the air at a deck's end on any of seeds 1 to 40 (`GeneratedViaductTests`). The end
fill's crest runs on between its two sides under the first arch, so no slot opens through the bank
under the deck. The skirt draws the ground's picture mapped top-down at the ground's repeat, in the
ground's own tone (`GeneratedWorld.Shade`, its sun term read off the bank's slope), so a bank reads
as the meadow beside it; `rail_skirt`'s fill and cut factors are 1 in Appalachia. A fill in a water
gap is an earth bank as everywhere else, with no stone retaining wall. A fine detail layer
(`lines.rail_detail`, `grounds.detail`, 1.5 in Appalachia, 0 elsewhere) sharpens the bank and the
ground up close. Each skirt row's last column stands where the 2 in 3 slope meets the ground, so the
toe is one straight edge; the columns past it sit 1 m under the ground (`GeneratedTrackMeshTests`).
The forest keeps off the bank. With it on the merged tree the unit tier passes (10,294), the release
tier of the same classes passes (44), the hash proof matches on all 189 lines, and `generated-models`,
`career-worlds`, `career-overland`, `graphics-vegetation-quality` and `fog-state` pass.

**Open.**
- ~~Near the camera the bank reads lighter than the meadow beside it, so its toe shows as a colour edge.~~
  The bank takes the ground's own tone and mapping.
- The bank has no normal relief and no per-repeat mirroring, which the ground has, so its picture
  does not continue the ground's pattern across the toe.
- The tunnel's lining still carries its own modelled track.
- Seeds 33 and 34 (the formation at 40 and 43 m) and seed 34's raised bank are not seen in a picture.
- No flight through an arch, no frame cost, no look under original graphics from the air.
- The tunnel stands on 20 seeds in 40, short of the goal's two in three.
- Tunnel faults seen in pictures: tree models stand on seed 1's cutting floor beside the track (placed
  by something other than the forest), the bore's crown reads as flat black panels, and one side of
  seed 1's cutting is a tall sheer rock face with the fan house standing on it.
- The rock skirt and the steep hill behind a headwall take the ground's top-down mapping, so their
  texture stretches beside the headwall.
- No plane is flown through a bore; the short curved bores and the border block's images are not seen.

**The parts still to build** follow as planned.

**Goal.** Every world has the viaduct carrying the rail over the river at a water gap; about two in
three have the rail tunnel through a ridge, open to fly through; about half have the dam closing a
valley with its lake behind and its works below.

**Evidence (confidence: lead-only).** Decisions 7, 8 and 12. No generated world opens its ground
today.
<TODO: how to open the ground mesh and its collision for the tunnel's bore; whether a tunnel can be a
model set into a cut with the ridge closed over it>

**Approach.** The viaduct stands on the span B6 left at the gap. The tunnel replaces the stretch B6
marked, with the ground cut for the portals and the bore open between them. The dam is placed across a
valley on the river's course where the sides are close, B5's lake fills to its crest, and the river
continues below. Each draws its odds from the seed.

The dam is parked (decision 85). The rail lies beside the river along its whole course, about 150 m off
and 3 m over the water, so a lake on the river drowns the track; a river dam needs the rail on a bench
above the lake. The branch `ap-f17` holds a dam on a long creek's valley (`GeneratedLines.PlaceDam`,
`dam_share`, `dam_rise`, the kit stood through `DamModels`, `Grid.WaterAt` reading lakes), untested: its
lake reaches the border block on most seeds, and the shore draws as a dark sheet with a hard line.

**Model recommendation.** max. The tunnel changes the ground mesh.

**Verify.** A montage of each set piece at the framing a pilot meets it; the arches and the tunnel
flown with the largest plane in a live session; the odds over seeds 1 to 40; the other biomes
byte-identical.

**⚠ Traps.** The AI's obstacle probe and the lane lifter read the ground height; a lane must not be led
through the tunnel. The lake drowns part of the valley, so towns, farms and the rail above the dam are
placed after it.

# Wave G, missions and the close

## G18 ◐ Valley lanes, landmarks and sites

**Partly landed: the routes run down the valleys and through the water gaps, the viaduct and the
tunnel's portals have circuits, the works and the hideouts are strike sites, coal towns are sites, and a
strike, ground defence, patrol or escort on any generated world flies a loop of its own. The dam is
parked (decision 85); the items under Open remain.**
- **The key.** `valley_clearance` (`BiomeProfile.ValleyClearance`) is 150 here and 0 in the other three
  profiles. A world with the key on and valley lines takes its routes from those lines in place of the
  tile lanes; no biome is named in code.
- **Valley routes.** `GeneratedSites.ValleyPaths` returns the valley floors (every other floor point,
  128 m apart) and the passes. `Build` cuts the floors into routes `gen_valley_<x>_<z>` over the same
  windows as the tile lanes, each point 150 m over the highest ground within 128 m, unmoved by the wander.
  The end points of a valley route fly 100 m higher (`EndLift`), so a plane turning back at a dead end
  keeps its height over ground.
- **Passes.** Each water gap is a route of its own, `gen_valley_pass_<n>`: an arm of about 1 km along the
  floor on each side, a curve from 400 m up the floor onto the link, and the link straight through the
  gap. No point of a curve or link turns more than 30 degrees and a pass has no junction.
- **Waypoint legs.** `SiteCatalogue.Follows` holds a patrol's waypoint leg within `LegReach` (300 m, half
  the narrowest floor) of a lane, and `MissionGenerator.WithWaypoints` draws again a few times when a leg
  runs into a valley's end. A catalogue with no reach draws once, as before.
- **Coal towns.** `GeneratedSites.From` adds `Grid.CoalTowns` as `Town` settlements, so a strike and a
  ground defence name one, and recon and smuggling checkpoints prefer them as named sites.
- **The turn limit.** `ValleyPaths` joins two floors that meet end to end into one line, then eases each
  floor and each pass (`GeneratedSites.Eased`): a step longer than 128 m is split, and a point turning more
  than `ValleyTurn` (30 degrees) is pulled toward its neighbours' middle until none does. No point of a
  valley route with two neighbours turns more than 30 degrees on seeds 1 to 40.
- **Set-piece circuits.** Each built viaduct (`viaduct`, at the deck's middle) and each tunnel portal
  (`portal`, at its face) is a landmark with a circuit, `gen_viaduct` and `gen_portal_<n>`: the nearest
  valley route joined by a straight link to a ring. The ring is 400 m (`SetPieceRing`) or 300 m across the
  radius, round the landmark or passing over it on one of eight sides, whichever ring's highest point flies
  lowest, so a portal's ring keeps off the ridge its bore runs into. Its legs are 128 m or less, each point
  flies 150 m over its ground as a lane's does, the climbs are graded as a lane's, and the link leaves a
  point the lane runs through, so a follower meets a junction and not a dead end. A patrol on a valley world
  draws any of its routes, circuits among them; on a world with no leg reach a circuit is the patrol's, as
  before. Recon and smuggling checkpoints take the set pieces as named sites.
- **Works.** Each built span's destructible works (the signal box and water tower of a viaduct, the tool
  house, tie stack and fan house of a tunnel) within `WorksReach` (150 m) of its ends are a
  `GeneratedSettlements.Works` site. A strike draws it beside the hideouts and the towns; its targets are
  the works' own models, put on the enemy team as a hideout's are (`MissionGenerator.OwnTargets`,
  `Site.AdoptCamp`), with the flak round its middle.
- **Hideouts.** A hideout keeps about 300 m off its floor's line, and a valley route passes within 300 m on
  most worlds. A hideout no route passes within `HideoutReach` (428 m), its floor cut off by a window that
  kept a longer lane, gets its floor's stretch, 3.3 km long, as a route `gen_valley_base_<n>`.
- **A sortie's own loop.** A generated catalogue carries a loop builder (`SiteCatalogue.Loop`), and
  `MissionGenerator.WithLoop`, the last step of `CareerSorties.Generate`, builds one for a strike, ground
  defence, patrol or escort round the sortie's centre: its target, hideout, works or town, or the
  patrol's area. It is a set piece's circuit with the same rules, named `gen_loop`. Its link leaves the
  lane point within 3 km (`LoopReach`) whose straight link flies lowest, and a loop that would fly higher
  than every lane, over a ridge from the nearest valley, is not built. The first wave flies it: an
  escort's raiders keep their head start, the others start on the ring. `Opposition` finds the loop
  beside the catalogue's routes, and the AI net overlay draws it. A waypoint patrol, an event sortie and
  a patrol on a landmark's circuit keep their routes; a chapter's world has no builder, so its sorties
  are unchanged. On the Plains, the desert and the islands every generated strike, ground defence and
  escort now flies a loop, and so does a patrol on a world without a landmark circuit.
- **Hulls.** A zeppelin hull keeps its level loop over the ridges, placed from the tile lanes as before.
  Its route flies at the borrowed record's height or higher to clear the ground within `MooringLook` of
  its start, and the career's one height rule (`CareerDirector.ClearRoutes`) raises it in the built
  world. `career-zeppelin-heights` holds a cargo raid from Bluefield in `LowHullSorties`. The user keeps
  hulls over the ridges (decision 78); on seed 1 only some valleys would hold a cargo hull below the
  crest.

**What later items read.**
- A set piece's landmark names its circuit in `LandmarkSite.Route`: `gen_viaduct`, `gen_portal_<n>`.
  A follower on a circuit meets a junction where the link joins the lane, and turns back only at the
  lane's own ends.
- `ValleyLaneTests` fails when a lane crosses the middle 70 % of a tunnel span, so no lane is led through
  the bore, and when a route point with two neighbours turns more than `ValleyTurn`.
- A strike draws a hideout (`Base`) or a set piece's works (`Works`) through `SettlementFor`; both fly
  against their own models (`MissionGenerator.OwnTargets`). Every hideout has a route within
  `HideoutReach`.
- A sortie's own loop rides `MissionSpec.Loop`, its first wave's `Route` naming `gen_loop`; it is not in
  the catalogue, so the sites stand as before.
- A patrol flies through a gap only when it draws a pass route, 2 of about 15 to 19 routes on seeds 1
  and 2.
- A valley stretch outside the route windows near the map's edge carries no lane, as the tile lanes had
  none there.

**Verified.** On the merged tree the default unit tier passes (10,276) with the release tier of the
generated-world and career classes and `ValleyLaneTests` (40 and 4), and the engine suites
`generated-models`, `career-worlds`, `career-overland`, `career-zeppelin-heights`,
`career-waypoint-patrol`, `career-recon`, `career-smuggling`, `career-escort` and
`career-ground-defence` with no engine error. The sites of the Plains, the desert and the islands over
seeds 1 to 12 are byte-identical to those before the change, and the mesh hash proof matches on all 189
lines. From Bluefield a patrol's route lies 152 to 156 m over ground with every point below the crest,
recon and smuggling checkpoints lie inside their ceilings, and every job still ends won. Six AI planes
on each of seeds 1 and 2 flew their gap three or four times in 200 s with no avoidance of ground and no
crash; away from the gaps the lowest turn at a dead end is about 100 m over ground.

With the circuits, works and turn limit the default tier passes (10,486), with the release tier of the
same classes (44) and the engine suites above and `career-multi-site-strike`. `ValleyLaneTests` passes
its route, circuit, works and hideout checks on seeds 1, 2 and 7. The other biomes' sites over seeds 1
to 12 and the mesh hash proof's 189 lines are unchanged.

With the sorties' own loops the default tier passes (10,505), the release tier of the same classes
with `ValleyLaneTests` passes (47), and thirteen engine suites pass with no engine error, `career-sortie`
among them. `ValleyLaneTests` now checks every loop of 60 strikes, 3 ground defences and 3 patrols on
seeds 1, 2 and 7 against the routes' clearance, crest, turn and tunnel rules, and holds a hull's route
level and clear within `MooringLook` of its start. The other biomes' sites over seeds 1 to 12 are
byte-identical to genworld's. Over contract seeds 1 to 20 on world seeds 1 to 3, every strike, ground
defence and escort on the desert, the Plains and the islands builds a loop; a patrol does on the desert
and on islands seeds 2 and 3, and none on the Plains, whose patrols fly an elevator's circuit. On this
biome 13 to 20 of 20 strikes build one; seed 1's viaduct works and five strikes on ground at the map's
edge get none. Six AI planes of a threat 5 strike flew its loop for 200 s: on seed 1 round a hideout
with no avoidance of ground and the lowest 155 m over it, on seed 2 round a coal town with 3 avoidances
by one plane and the lowest 44 m; none crashed. Seed 1 has 23 routes (16 valley, 2 pass, 5 circuits: the
viaduct and 4 portals), 3 works and 2 hideouts; seed 2 has 16 routes (11 valley, 2 pass, 3 circuits:
the viaduct and 2 portals), 2 works and 4 hideouts. Six AI planes flew each of `gen_viaduct` and
`gen_portal_0` on seeds 1 and 2 for 200 s with no crash; three of the four circuits saw no avoidance of
ground, seed 1's viaduct circuit saw 2, with the lowest plane 57 m over ground. A works strike on each
world adopts the signal box and water tower as targets and ends when they fall.

**Open.**

- On passes a plane still avoids ground at times: with the easing 7 avoidances over four passes and the
  lowest plane 71 m over ground, against 10 and 37 m without it. One fast plane cut a pass's link on
  seed 1 and came to 75 m over ground with ground at its height 96 m away.
- Over seeds 1 to 40 three route points fly less than 25 m over the highest ground near them: seed 20's
  and seed 27's `gen_portal_0` rings (22 m and 1 m) and seed 29's `gen_valley_2_0` dead end (13 m), a
  floor fault that predates the circuits.
- A sortie whose loop would cross a ridge flies the catalogue's routes: seed 1's viaduct works, whose
  ring stands higher than every lane, and strikes on ground at the map's edge.
- A sortie's ring is the lowest of the set pieces' candidates, so on seed 1's tunnel works it passes
  beside the works rather than round them.
- Nothing is seen at the controls; no picture yet shows an AI plane on a circuit or a loop.

**Original approach (kept for reference).** Build this biome's lanes from the line layer (the river's
course is a route below the crests) and join them to the tile lanes. Expose the viaduct, the dam and the
tunnel's portals as landmarks with circuits, and the works as a strike's or defence's site.

**⚠ Traps.** A gap's link cut off at its mouth by a route window ends in a dead end facing the
slope, and planes avoid ground there: a gap is a route of its own with an arm on each side. Lifting a
pass's points by a wider ground look makes the lane climb and drop, and planes pitching with it avoid
ground in the gap. Zeppelin routes need level air clear of ground; a valley may be too narrow for a hull.
The other biomes' lanes must not change. A borrowed hull's level route height in `GeneratedSites.Hulls`
is the higher of `lane_clearance` over the highest ground within `MooringLook` (1,000 m) of its start
and the borrowed record's own height. The career's one height rule (`CareerDirector.ClearRoutes`) then
raises a flown route in the built world until the keel (the node height less the hull's depth, 84 m
for the cargo hull) clears every ground, water and building top under the route, and half a hull past
its ends, by `CareerTunes.HullClearance`. The release-tier engine suite `career-zeppelin-heights` holds
it, and flies Bluefield's cargo raid among its `LowHullSorties`.

## G19 ◐ The Bluefield port, and every career job flown

**Partly landed: Bluefield is a port and Coal a trade good, and every C2 job from its board and both
base defences build and end won over world seeds 1 and 2; Rescue is flown to a win over world seed 1.
What stays open is listed below.**
- **The port.** `career_ports.json` carries `bluefield` as its last row: world C2, biome `appalachia`,
  region Manhattan, 37.27 N 81.22 W, no shipyard, lawful, place name "the Pocahontas coalfield"; Medicine
  and Machine Parts dear, Coal and Liquor cheap.
- **Coal.** `GoodsKind.Coal` is appended as value 9, base price 120, with its market text. It is dear at
  Manhattan, so every cheap kind is some other port's dear kind.
- **The nation.** The coordinate lies in the atlas polygon of the Confederation of Dixie, about 5 km
  south of the Appalachian Territory's border, in the shipped atlas and in the unsimplified source. The
  faction table had no row for it, so a Nation row is appended last, with the Empire State as its rival
  and the four gangs listing it as an enemy.
- **What the region gains.** A trip into the Manhattan region meets its ambush overland over a
  ridge-and-valley world, and Manhattan's board adds a Bluefield offer after its own.
- **The chart.** `CareerChartPage.TagAt` slides a crowded pin's tag along the row below, then above;
  every other port's tag keeps its corner. `--menu=career:chart-<port id>` and
  `--menu=career:market-goods-<port id>` are screenshot poses.
- **Every job flown.** The probe takes the first offer of each job on Bluefield's board (career seeds 1
  to 3) and flies it over world seeds 1 and 2 in place of the offer's own world, then a base defence
  of each kind (an ambush at the port with the gang's hull moored, and an overland trip). One pass lets
  the AI fly its nets for 120 s with the captain held inert, counting avoidances of ground, losses with
  no shooter and the lowest heights; a second pass, with no AI time, judges the win.

| Job | Enemies' net | Ground avoidances (seed 1 / 2) | Lowest enemy over ground (m) |
|---|---|---|---|
| Patrol | waypoint legs | 0 / 4 | 155 / 28 |
| Strike | `gen_loop` | 11 / 9 | 52 / 89 |
| Bounty | `gen_valley_pass_17` / `gen_valley_2_2` | 6 / 1 | 14 / 5 |
| Duel | the ace, no route | 0 / 1 | off the map / 106 |
| Client Defence | raiders on the hull | 1 / 3 | off the map |
| Zeppelin Assault | escorts, no route | 0 / 1 | 61 / 212 |
| Cargo Raid | escorts, no route | 6 / 3 | 65 / 18 |
| Escort | `gen_loop` | 4 / 6 | 77 / 5 |
| Ground Defence | `gen_loop` | 13 / 15 | off the map / 5 |
| Recon | the checkpoints' nets | 5 / 0 | 32 / 68 |
| Smuggling | asleep in their nets | 1 / 1 | none woke |
| Defence, ambush | raiders on the hull | 14 / 11 | 6 / 25 |
| Defence, overland | raiders | 7 / 0 | 3 / 6 |

  No plane is lost to the ground in either pass. The two losses with no shooter are a collision 2 s
  after a strike's spawn, 159 m over ground, and one 1,209 m up in an assault. On seed 1's ground
  defence the avoidances fall while the enemies pursue the wingmen 33 to 45 m over ground, off their
  loop. An enemy comes within 3 to 6 m of the ground in a bounty, an escort, a ground defence and an
  overland defence. "Off the map" marks a plane that left the map, where the probe reads no ground.
- **Hulls.** No hull flies lower than 217 m over the ground under its middle in any job: the gang's
  moored hull 217 to 314 m, a client's 336 to 444 m, the prize of an assault or cargo raid 276 to 404 m.
  The cargo hull's keel lies 84 m under its node.
- **The way out flown.** Eight sorties fly from where the fight ends straight to the edge, 150 m over the
  highest ground on the line, with no warp: patrols on both seeds, an escort, a strike, a duel, a recon
  and both ground defences. Each crosses 2.1 to 8.0 km in 14 to 67 s, comes no lower than 147 m over
  ground and ends won.

**What later items read.**
- Bluefield's board offers every job C2 can fly: Patrol, Strike, Bounty, Duel, Client Defence, Zeppelin
  Assault, Cargo Raid, Escort, Ground Defence, Recon, Smuggling and Rescue. Each of the first eleven
  and both base defences builds its world over this biome and ends won on world seeds 1 and 2.
- **Rescue flown.** `career-rescue` (release tier) flies the `--career-seed=42` rescue over
  `--stage=generated:appalachia,1` as it does over plains world 1, and it wins. The site is the pad at
  (-7936, -512), the same place plains world 1 names; the pickup comes in from (-7491, 483, -67), 120 m
  over touchdown, descends north-west to the ground at 363 m, rolls about 300 m to its stop, waits,
  takes off and is handed to its pilot. The flight adds about 70 s to the suite (29 s to 99 s alone).
- A sortie far from the mooring builds no gang zeppelin, so it ends at the map's edge, up to about
  8 km from the fight here.
- The new Nation row grew the nation employer pool and every gang's enemy list, so first-offer draws
  moved on many seeds. The pinned duel seed is 284 (it was 129).
- The per-job probe is kept as text at `.scratchKeep\appalachia-brief\g19\G19ProbeSuites.cs.txt`; it
  takes `G19_PORT`, `G19_JOBS`, `G19_WORLDS`, `G19_AI_SECONDS` and `G19_EDGE`. It is not an engine suite:
  both seeds take about 40 minutes.

**Verified.** On the merged tree the default unit tier passes (10,275) with the release tier of the
generated-world, ridge, biome, forest, rock, tile, island-site and career classes (40) and the engine suites
`generated-models`, `career-worlds`, `career-overland`, `career-zeppelin-heights`, `career-bounty-duel`,
`career-weather` and `fog-state` with no engine error; the mesh hash proof matches on all 189 lines. A
save written before the port loads and rolls Bluefield's offers; tests hold the eleven earlier port ids
in order and the goods' order with Coal at 9. The chart shows Bluefield's tag, its board five offers
over the Pocahontas coalfield, and its market Coal at 96 dollars a crate.

With F15's roads merged, the probe's win pass ends won for all eleven jobs and both base defences on
world seeds 1 and 2 with no engine error, the default unit tier (10,510) and the release tier of the
generated-world and career classes with `ValleyLaneTests` (47) pass, and no game code changes.

**Open.**

- A probe captain with no hands loses where a player would not, and those runs are not counted: held
  inert for 120 s it lets a ground defence's raiders take the site, released by a prize's crane it glides
  into a ridge, and flying to the edge after a cargo raid it is shot down by the last enemy.
- Nothing is seen at the controls.
- One all-career engine run died in a garbage-collector finalizer after `career-traitor` had passed; the
  unfinished suites passed on a rerun and the crash was not chased.

**Original approach (kept for reference).** Append the port, the Coal kind and the nation row. Probe each
job from the port's board and a base defence at the port.

**⚠ Traps.** A new faction row moves pinned employer draws. A probe script written before the way
out, the patrol waypoints and the recon job stalls on those jobs in every biome; compare against a fresh
run of another biome, not a kept log.
## G20 ☑ Both machines measured, the recipe updated

**Landed.** Both machines are measured at named poses in both sky states, the Deck's Off tier is cut in
three fix rounds, the other biomes are proved unmoved, and `generated-biomes.md` describes the line layer,
the inland water, the forest cover, the sky group and what this run learned (its step 6, its Lessons and
"The ridge-and-valley, the second worked example"). `Mech3.md`'s `GeneratedForest` and `WorldMerge`
entries carry the fix rounds.
- **The ground's far version.** The ground draws about a third of a desktop frame at the valley: its
  chunk meshes in view with their edge overlays, ledges and fine rock cuts, every map-edge copy included.
  Under Off a tile's edge overlays (edge strips, talus, bank mud, field fringes) stop 1,700 m from its
  middle (`edge_metres`), and past 1,500 m (`far_metres`) the core and the copies draw a far version
  without overlays, ledges or fine cuts; together they save 0.3 to 0.6 ms a pose on the Deck. Every other
  word draws each tile whole. A twinned tile is left out of `WorldMerge`, so Off flies unmerged.
- **Stand-ins and the canopy.** A thinned-out stand-in shrinks away over the thin band instead of
  stippling, and a kept one takes the dither cells its predecessor gives up. A tree in the last tier (the
  thinned one under Off, the stand-ins where nothing thins) shrinks away over its forest's end band (581
  to 700 m under Off) instead of dithering, since no tier takes over there; the same trees stay. A canopy
  triangle down to an unlifted vertex, the skirt's foot included, frays away over its lower half, so no
  level seam or forest edge stands as a streaked wall.
- **The litter material.** The forest builds its litter material behind the load screen, with the
  forest. Built on the first litter cell, its texture decode, mipmaps and upload made one 38 to 45 ms
  frame on every fly run at every tier, the only frame over 33 ms on the desktop fly route.

**The Deck, 3D Scenery Off.** Appalachia seed 1 under `--freecam --det --perf --no-vsync`, the Deck's
set (`--graphics=enhanced --vegetation-quality=rich --vegetation-models=off --shadow-quality=high
--water-quality=flat --ground-cover=cards --global-illumination=off --cloud-glow=off`), in Desktop Mode,
fullscreen on the Deck's 1280x800 panel under Vulkan. GPU time in ms, median / p90, the mean of the
rounds. Before is the build ahead of the fix rounds (two rounds); after is the last fix round's build.

| Pose | Afternoon before | Afternoon after | Mist before | Mist after |
|---|---|---|---|---|
| valley | 16.1 / 16.2 | 15.6 / 15.6 | 17.0 / 17.1 | 16.4 / 16.5 |
| skyline | 13.6 / 13.8 | 12.7 / 14.5 | 15.1 / 15.1 | 14.1 / 14.1 |
| crest | 16.3 / 16.5 | 15.7 / 15.9 | 18.7 / 19.1 | 17.2 / 17.5 |
| meadow | 17.7 / 17.9 | 17.3 / 17.3 | 19.9 / 20.1 | 19.1 / 19.1 |
| top400 | 9.9 / 10.0 | 10.0 / 10.0 | 11.9 / 12.0 | 11.8 / 11.8 |
| bank300 | 12.2 / 12.3 | 12.2 / 12.3 | 12.2 / 12.3 | 12.2 / 12.3 |
| river | 16.4 / 16.5 | 15.8 / 15.8 | 17.5 / 17.5 | 16.8 / 16.9 |
| town | 17.6 / 17.8 | 17.0 / 17.1 | 19.2 / 19.4 | 18.5 / 18.6 |
| viaduct | 16.2 / 16.2 | 16.0 / 16.0 | 17.3 / 17.4 | 17.0 / 17.1 |
| portal | 15.6 / 15.8 | 14.8 / 15.4 | 16.2 / 16.5 | 15.6 / 15.6 |

Near costs up to 22.1 ms in the afternoon and 24.3 ms in the mist (the crest and the meadow) before the
fix rounds, and the rounds move it by less than 0.5 ms.

**The desktop.** The same tour on the RTX 5080, GPU time median in ms, afternoon / mist, the mean of two
interleaved rounds. The user's options are their saved set (Enhanced, Extreme 3D Scenery, Rich, waves,
full volumetric clouds, GI on); the Deck set is the row above.

| Pose | 5120x1440, user | 1920x1080, user | 5120x1440, Deck set |
|---|---|---|---|
| valley | 7.0 / 7.0 | 3.0 / 3.0 | 3.9 / 4.1 |
| skyline | 6.4 / 6.6 | 2.9 / 3.0 | 3.3 / 3.8 |
| crest | 7.8 / 8.2 | 4.0 / 4.1 | 3.8 / 4.3 |
| meadow | 7.9 / 8.3 | 3.5 / 3.7 | 4.0 / 4.7 |
| top400 | 6.0 / 6.3 | 2.4 / 2.5 | 3.0 / 3.2 |
| bank300 | 6.6 / 6.4 | 2.5 / 2.5 | 4.1 / 4.0 |
| river | 6.4 / 6.6 | 2.8 / 2.8 | 4.0 / 4.2 |
| town | 7.6 / 7.7 | 3.3 / 3.3 | 4.2 / 4.5 |
| viaduct | 7.2 / 7.0 | 3.1 / 3.0 | 4.4 / 4.5 |
| portal | 7.2 / 6.9 | 3.3 / 3.1 | 3.8 / 3.9 |

**Fly mode.** `--fly` over the valley route from (-4600, 1000, -5450), 35 windows, afternoon / mist.
Only a fly run builds `WorldMerge`; the freecam tour does not.

| Set | GPU median ms | Frame median ms | Worst window ms | `WorldMerge` |
|---|---|---|---|---|
| 5120x1440, user | 5.8 / 6.1 | 8.8 / 9.2 | 38.7 to 43.6 | 1,535 surfaces of 256 nodes into 74 meshes |
| 1920x1080, user | 2.7 / 2.8 | 4.1 / 4.2 | 40.3 to 41.8 | the same |
| 5120x1440, Deck set | 3.2 / not run | 3.6 / not run | 39.5 to 40.1 | none, Off flies unmerged |

The worst windows are the litter material's frame. With it built at load, the flight route's worst
frame at 1920x1080 (`--fly --frames=2400`):

| Set and round | Worst frame before / after (ms) | Frames over 16.7 ms before / after | Over 33 ms before / after |
|---|---|---|---|
| user, round 1 | 45.3 / 11.2 | 1 / 0 | 1 / 0 |
| user, round 2 | 39.7 / 14.9 | 1 / 0 | 1 / 0 |
| Deck set, round 1 | 40.0 / 23.8 | 6 / 1 | 1 / 0 |
| Deck set, round 2 | 40.4 / 28.6 | 3 / 4 | 2 / 0 |

**The other biomes.** `G20OtherBiomeHashTests` hashes main 31e51e868 against genworld 6679346a5: 1,120
lines over the Plains, the desert landlocked and coastal, and the islands, seeds 1 to 40. 530 lines
differ, every one explained by B23's rails, B23's barn-approach fix (Plains seeds 26 and 39) and C27's
edge-strip fix (the islands' mesh and the unrailed Plains mesh). Nothing else moved.

Tables, logs and picture pairs: `Z:\CSVM\.scratchKeep\appalachia-brief\g20\` (`deck\`, `deckfix\`,
`desktop\`, `hitch\`, `hashes\`).

**Open.**

- **The Deck set's late-route frames (#596).** The Deck set's frames of 18 to 29 ms late on the route come
  from outside `_Process` and are not attributed. The map-edge window builds one whole cell a frame, so a
  cell crossing is not among them.
- **The Deck's budget.** Under Off the meadow (17.3 ms) and the town (17.0 ms) stay over 16.6 ms in the
  afternoon, and in the mist the crest, the meadow, the river, the town and the viaduct (16.8 to 19.1 ms).
- **The mist's stripes (#569).** Flying into the valley mist shows a level line and stripes at its top.
- **The user's look at Off on the Deck (decision 39).** The user has not judged the forest's Off tier on
  the Deck itself; it is retuned then if it reads too bare.
- **The owed checks at the controls.** The river's sparkle in motion (decision 48), the effects in
  motion (decision 49), the mist in motion, on the Deck and in the headset (decision 65), the forest's
  switch rings in the lab (C29, decision 86), the farms, camps and hideout take-offs in motion (F15, F16),
  the AI on a circuit or a loop (G18) and the career jobs (G19).
- The complete `RunTests.ps1` on the career branch runs after its merge.

**Original approach (kept for reference).** Measure both sky states at the forest, river, town and
set-piece poses, interleaved, on both machines. The user looks at the forest's Off tier on the Deck
itself (decision 39). Hash the three other biomes over seeds 1 to 40. Update the recipe and `Mech3.md`,
close #454, and comment on #452 with what remains (roads, moving trains). The hash harness is kept
outside the repository, at `Z:\CSVM\.scratchKeep\appalachia-brief\harness\A1LiftHashTests.plains.cs.txt`;
it writes 189 lines.

**⚠ Traps.** After a layout change the same pose frames different content; report what a spot costs
now. `--ground-cover=on` is not a valid word on the Deck runs; use `cards`. A game launched over SSH in
the Deck's Game Mode is not shown; measure in Desktop Mode on the panel. A freecam tour builds no
`WorldMerge`.
