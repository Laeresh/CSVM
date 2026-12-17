# Plane painter survey

**Question.** Which texture areas do the stock planes use more than once, which installed HD models keep
the original texture layout, what does a skin at 4x cost to rebuild and to send, and can paint be projected
through the view across several textures? Asked by PLAN-plane-painter item A1, which holds the verdicts and
recommendations.

**Instrument.** `PaintSurveyProbe.cs` holds five in-engine suites, and `ScreenProjection.cs` the projection
routine they test. Neither is part of the build. To run them, copy both into `CSVM/src/Testing/`, build with
`-p:Optimize=true`, and run `scripts\RunProbe.ps1 "--run-tests=<suite>"`. Delete the copies afterwards.

| Suite | Writes to `.scratch/a1/` |
|---|---|
| `probe-paint-uv` | `uv.txt`: shared areas, layout fit of the packs, UV hashes |
| `probe-paint-cost` | `cost.txt`: composite, mipmaps and upload at 1x, 2x, 4x |
| `probe-paint-gpu` | `gpu.txt`: a compute shader against `PlanePainter`'s arithmetic |
| `probe-paint-size` | `size.txt`: packed difference layers. `CSVM_PROBE_PHOTO` names the picture |
| `probe-paint-project` | `project.txt` and captures. `CSVM_PROBE_PLANES` lists the planes to capture |

`probe-paint-uv` and `probe-paint-cost` read copies of the HD packs from `.scratch/a1/packs/` (`v10`,
`ZLack`, `ZLackZip`, and `export`, an unedited export of the Devastator). The captures show original art and
stay out of the repo.

## Shared areas per skin (measured)

Nearest LOD, rasterised at 2x. All shares are percent of the skin's used area. "Mirror" is an exact left
and right pair and nothing else. "Sides" is what stays shared when left and right are apart, "parts" when
every part on each side is apart too. "Places" is the most places one texel appears in. The two faces of a
plate count as two places.

| Plane | Skin | Size | Used | Shared | Mirror | Sides | Parts | Places |
|---|---|---|---|---|---|---|---|---|
| Hoplite | `agyro_fusalage1` | 256x128 | 54 | 76 | 51 | 24 | 19 | 6 |
| Hoplite | `agyro_fusalage2` | 256x128 | 31 | 96 | 91 | 1 | 1 | 2 |
| Hoplite | `agyro_fusalage3` | 256x128 | 51 | 77 | 54 | 23 | 19 | 5 |
| Hoplite | `agyro_noglare` | 64x64 | 97 | 5 | 5 | 0 | 0 | 2 |
| Hellhound | `hel_engine` | 128x128 | 66 | 100 | 2 | 98 | 98 | 8 |
| Hellhound | `hel_fusalage1` | 256x64 | 42 | 98 | 98 | 0 | 0 | 2 |
| Hellhound | `hel_spinner` | 64x64 | 98 | 100 | 1 | 97 | 97 | 10 |
| Hellhound | `hel_wing` | 256x128 | 81 | 98 | 2 | 97 | 97 | 15 |
| Balmoral | `bal_bunghole` | 64x64 | 100 | 100 | 0 | 99 | 53 | 8 |
| Balmoral | `bal_flap` | 64x64 | 100 | 100 | 0 | 100 | 100 | 29 |
| Balmoral | `bal_fuslage` | 256x128 | 69 | 97 | 72 | 24 | 22 | 8 |
| Balmoral | `bal_spinner` | 64x64 | 67 | 98 | 0 | 95 | 95 | 4 |
| Balmoral | `bal_wing` | 256x128 | 69 | 100 | 20 | 80 | 74 | 14 |
| Bloodhawk | `blo_fin` | 128x128 | 55 | 74 | 74 | 0 | 0 | 2 |
| Bloodhawk | `blo_fusalagebottom` | 256x128 | 59 | 5 | 0 | 5 | 1 | 3 |
| Bloodhawk | `blo_fusalagetop` | 256x128 | 51 | 19 | 1 | 13 | 10 | 4 |
| Bloodhawk | `blo_wing` | 256x128 | 50 | 85 | 3 | 82 | 82 | 11 |
| Brigand | `bri_engine` | 64x64 | 97 | 100 | 2 | 93 | 93 | 4 |
| Brigand | `bri_flap` | 64x64 | 100 | 100 | 0 | 100 | 100 | 11 |
| Brigand | `bri_fuselage` | 256x64 | 55 | 96 | 96 | 0 | 0 | 2 |
| Brigand | `bri_reartop` | 128x32 | 39 | 0 | 0 | 0 | 0 | 1 |
| Brigand | `bri_spinner` | 64x64 | 60 | 92 | 92 | 0 | 0 | 2 |
| Brigand | `bri_wingbottom` | 256x128 | 46 | 98 | 98 | 0 | 0 | 2 |
| Brigand | `bri_wingcenter` | 128x128 | 100 | 99 | 0 | 97 | 89 | 13 |
| Brigand | `bri_wingctrbtm` | 128x128 | 100 | 99 | 0 | 97 | 53 | 5 |
| Brigand | `bri_wingtop` | 256x128 | 71 | 95 | 2 | 93 | 92 | 13 |
| Devastator | `dev_engine` | 128x128 | 60 | 96 | 96 | 0 | 0 | 2 |
| Devastator | `dev_fusalage1` | 256x64 | 74 | 95 | 86 | 9 | 8 | 4 |
| Devastator | `dev_spinner` | 32x32 | 43 | 99 | 1 | 46 | 46 | 2 |
| Devastator | `dev_wing` | 256x128 | 89 | 100 | 4 | 95 | 95 | 16 |
| Devastator | `dev_wingedge` | 32x32 | 100 | 100 | 0 | 100 | 100 | 61 |
| Devastator | `dev_wingflap` | 128x128 | 100 | 99 | 0 | 99 | 99 | 6 |
| Firebrand | `fir_engine` | 64x64 | 75 | 87 | 9 | 1 | 1 | 4 |
| Firebrand | `fir_fusalage` | 256x128 | 64 | 25 | 2 | 20 | 11 | 3 |
| Firebrand | `fir_fusalagebot` | 256x128 | 66 | 15 | 0 | 15 | 8 | 2 |
| Firebrand | `fir_spinner` | 64x64 | 74 | 100 | 8 | 91 | 89 | 6 |
| Firebrand | `fir_tail` | 128x128 | 61 | 99 | 1 | 98 | 98 | 4 |
| Firebrand | `fir_wing` | 256x128 | 66 | 92 | 6 | 85 | 85 | 7 |
| Fury | `fur_cannon` | 64x64 | 98 | 96 | 30 | 65 | 65 | 7 |
| Fury | `fur_engine` | 64x64 | 100 | 100 | 0 | 100 | 100 | 17 |
| Fury | `fur_fusalage1` | 256x128 | 69 | 98 | 98 | 0 | 0 | 2 |
| Fury | `fur_spinner` | 32x32 | 56 | 87 | 87 | 0 | 0 | 2 |
| Fury | `fur_wing` | 256x128 | 85 | 99 | 3 | 95 | 95 | 14 |
| Kestrel | `kes_flap` | 64x64 | 100 | 100 | 0 | 100 | 100 | 25 |
| Kestrel | `kes_fuselage` | 256x64 | 71 | 81 | 16 | 65 | 65 | 5 |
| Kestrel | `kes_gunhousing` | 32x128 | 57 | 96 | 90 | 6 | 6 | 3 |
| Kestrel | `kes_wingbottom` | 256x128 | 64 | 97 | 86 | 11 | 0 | 5 |
| Kestrel | `kes_wingtop` | 256x128 | 71 | 100 | 19 | 80 | 73 | 10 |
| Peacemaker | `pea_cowling` | 128x128 | 70 | 97 | 0 | 97 | 97 | 4 |
| Peacemaker | `pea_cowlingback` | 64x64 | 66 | 0 | 0 | 0 | 0 | 1 |
| Peacemaker | `pea_flap` | 64x64 | 73 | 100 | 3 | 96 | 96 | 4 |
| Peacemaker | `pea_fuslage` | 256x64 | 56 | 98 | 1 | 95 | 95 | 4 |
| Peacemaker | `pea_spinner` | 64x64 | 70 | 73 | 0 | 53 | 53 | 3 |
| Peacemaker | `pea_wing` | 256x128 | 88 | 100 | 0 | 100 | 100 | 16 |
| Warhawk | `war_engine` | 32x64 | 59 | 100 | 0 | 100 | 91 | 6 |
| Warhawk | `war_fin` | 128x128 | 33 | 50 | 6 | 0 | 0 | 2 |
| Warhawk | `war_fusalage1` | 256x128 | 45 | 98 | 61 | 37 | 36 | 6 |
| Warhawk | `war_spinner` | 64x64 | 44 | 99 | 1 | 98 | 93 | 6 |
| Warhawk | `war_wing` | 256x128 | 86 | 100 | 2 | 98 | 98 | 12 |

Four shipped skins have no triangle on the near model: `blo_cock`, `blo_spinner`, `kes_spinner`, and on the
`ZDevastator` pack `dev_spinner`. Many skins wrap their UVs past the unit square, so every texel index needs
a modulo.

## Other geometry on the same skins (measured)

- CSVM never draws the far LOD. Its UVs often put paint up to 1 m from where the near model has it.
- Intact damage panels match the skin, except the Kestrel's.
- Wreck pieces often use other texels (median 1.2 m off on the Warhawk), as under the original liveries.

## Painting through the view, the product code (measured)

`PaintProjectionProbe.cs` measures `PaintProjection` on the real planes and is not part of the build. Copy it into
`CSVM/src/Testing/`, build with `-p:Optimize=true`, run `probe-paint-view` and delete the copy. It writes `view.txt` and
captures to `.scratch/b7/`. `CSVM_PROBE_PLANES` lists node names, and `CSVM_PROBE_STRESS=1` draws 12,000 strokes a plane without a time
limit. The HD Devastator comes from a copy of its pack in `.scratch/b7/packs/v10/`. The figures are in the plan's item B7.

- Godot's vector operators run as calls in the editor's build. Counting in `System.Numerics` cut them out.
- Most of a dab was one search of the whole plane per texel. Asking once per block of 16 texels what could hide it
  leaves a few faces to test.
- An early version stopped once and ended once with exit code 0xC0000409 in a long stroke on the Hellhound. The cause was
  not found. The present code drew 24,000 such strokes there without either, and 76,000 more through the editor.

## Painting on the 3D view of the editor (measured)

`PaintEditorProbe.cs` drives the running editor by input events over real frames and is not part of the build. Copy it into
`CSVM/src/Testing/` and have `Launcher.OpenPaintEditor` add `new PaintEditorProbe(editor)` beside the editor, with a recovery
folder of its own. Build with `-t:Rebuild -p:Optimize=true` and run `RunProbe.ps1 --paint-editor=<job> --mods=<folder>
--portable --mute --det --no-focus`. `CSVM_PROBE_OUT` is the output folder and `CSVM_PROBE_MODE` the work: `make` makes a
job per plane, then `latency`, `stress` (`CSVM_PROBE_STROKES`, `CSVM_PROBE_SEED`), `texel`, `ridge`, `alone`, or captures. The flat view is off at first, and the probe turns it on for every capture but `alone`.

- `--hd-models=` names the folder that holds the packs. With the pack's own folder the stock mesh is drawn and only the
  count of replacements is logged, so check the number of faces the probe writes (51,329 on the HD Devastator).
- Move to shown, median / 90 % / most, for a brush of 24 and one of 100 texels: Devastator 4 / 27 / 188 and 11 / 48 / 130 ms,
  HD Devastator 10 / 42 / 311 and 10 / 39 / 164 ms, Balmoral 14 / 50 / 139 and 13 / 46 / 90 ms, Hellhound 7 / 23 / 349 and
  10 / 27 / 90 ms. 42 to 60 moves each, the CPU at 62 to 98 % before the first run and 27 to 60 % before the others.
- A brush of 512 texels dragged for 1.2 s, debug build, headless, the CPU at 55 to 93 %, the Devastator at 4x. With one whole
  projection a move, a drag of 1500 pixels a second with 1000 events a second queued 1192 projections of about 19 ms and took 21 to
  25 s to finish after the release. 71 % was the sight test of texels, 19 % the search for blocks and 10 % the margins. With waiting moves in
  one piece and `PaintPast`, it finishes with the release: 16 to 17 ms behind the mouse at the median, up to 140 to 320 ms in 95 % of frames. At
  200 pixels a second it stays within 23 to 27 ms in 95 %.
- Slivers are the cost on the Balmoral: 260,000 to 390,000 rays for about 2600 texels, nearly all of them for a single face.
- In a stroke's inside, 75 of 89 wrong pixels had a bare texel of another part of the surface within 7 texels. None lay at
  the skin's end, so the texture's wrapping is not the reason. The other 14 were not traced.

## One brush step on the flat view (measured)

`PaintStepProbe.cs` times a 256x256 dab into a `PaintDocument`, then `PaintPicture.Update`, then the wait until the renderer took
the texture. It is not part of the build. Copy it into `CSVM/src/Testing/`, rebuild with `-t:Rebuild -p:Optimize=true`, run
`RunProbe.ps1 "--run-tests=suite:probe-paint-step"` and delete the copy. It uses noise, so it needs no game data.

| Skin | Dab | With tint, mipmaps and hand-over | With the upload done |
|---|---|---|---|
| 1024x512 | 0.2 / 0.2 to 1.2 | 1.1 to 1.4 / 1.5 to 5.1 | 1.3 to 1.7 / 1.9 to 7.0 |
| 4096x1024 | 0.2 / 0.3 to 0.6 | 5.4 to 5.8 / 7.3 to 9.1 | 7.5 to 8.0 / 20.5 to 24.8 |

Milliseconds, median / 95 % of 300 steps, the range over three layers and two runs. The CPU stood at 12 to 26 % before each
run and at 40 to 99 % after it, so other work fell into both. Runs on a machine at 80 to 97 % were up to three times slower.
The slowest steps wait for the render thread. What it does in that time was not traced.

- Each dab has to be a stroke of its own. In one long stroke the small skin is soon painted over, and the dabs that change
  nothing cost nothing.

## Limits

- **Measured:** every figure above and in the plan. Cost ran on a quiet machine, twice, optimised both
  times; an unoptimised build was not measured. The projection's times did not wait for a quiet machine.
- **Measured on few samples:** layout fit, on two packs and one export of a single plane.
- **Size depends on the picture.** The heavy case used `appalachia_talus_scree.png.bin` from
  `CSVM/data/generated_ground/hd/`, which is close to the worst for a real picture. It fills the free-paint
  layer only; zones and surface add to it.
- **Assumed:** control surfaces at rest, and one upload path (Forward+ on one NVIDIA card).

## Instrument bugs

- A suite runs inside one frame, so nothing flushes nested transforms to the renderer. The first captures
  showed the camera at the origin and the plane's parts out of place, which read as missed paint. Call
  `ForceUpdateTransform` on the camera and on every node before drawing.
- A smooth wallpaper packed to a tenth of the size of a detailed texture. Look at the sample picture first.
- `-p:Optimize=false` on an incremental build does not recompile; read the `code optimised=` line.
