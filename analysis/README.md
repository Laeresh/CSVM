# `analysis/` — durable analysis scripts

Read-only scripts that answer a question about the game data, kept **in version control on
purpose**. They read `extracted/**` at runtime and embed no game data themselves, so the hard
"no game assets in VCS" rule does not reach them — but check that again before adding anything
here, and never commit a script with data pasted into it.

**Why this directory exists.** `.scratch/` is git-ignored *and* swept by `CleanScratch.ps1`.
That is correct for probe images and one-off dumps, and wrong for an instrument that took a day
to build and whose conclusion the project still depends on. It has already cost us once:
`.scratch/probe_exempt.py` — the static-collider probe that reproduced the runtime collider
counts in 6 of 8 chapters — no longer exists anywhere, so its backlog item now means "rewrite
the probe first". Anything that is *evidence* rather than *output* belongs here instead.

**What belongs here:** an instrument whose result is cited in `docs/`, or that a backlog item
would have to rebuild before it could be picked up.
**What does not:** rendered frames, hexdumps, screenshots, extraction output, anything derived
from the game's own bytes.
**When it leaves:** a directory that no live file (`docs/`, `playtest.md`, an open issue, source
or test comments) cites any more is deleted. Git keeps every version, and the tag
`analysis-archive` marks the tree before the bulk retirement, so
`git show analysis-archive:analysis/<dir>/FINDINGS.md` recovers a retired one and
`git log -p -- analysis/<dir>` its history.

Each subdirectory carries its own `FINDINGS.md` with the verdict, the numbers, and — just as
importantly — the instrument bugs hit on the way, labelled measured / inferred / assumed.

| Directory | Question | Verdict |
|---|---|---|
| `item9-depth-bias/` | Can a conflict-local depth bias fix the C1B/C5 z-fighting? | Viable for C1B, structurally incapable for C5 — they are two different bugs. See `FINDINGS.md`. |
| `m4-ai-data/` | Where is the per-pilot skill vector in the AI vehicle tables (`aiv.zrd.json`), and how many stats did the game actually ship? | Slots 22–30 — **nine** stats on a 1–9 scale, authored only for named pilots (29 blocks); `ia.zrd.json`'s `ace_stats` independently fixes the count at nine. The slot→stat *order* is unresolved. See `FINDINGS.md`. |
| `bl-229-emitter-host-deactivation/` | May an `OBJECT_ACTIVE_STATE … INACTIVE` stop a puffer emitter that started in the same instant? | No — and it must still stop every other one. The 414 activate/emit/deactivate pairs split 32 same-instant (4 shapes, the splash family, every one authoring a 0.6 s run) against 382 a median 3.5 s later (`BL-224`'s population), with the smallest later gap at 1 ms. See `FINDINGS.md`. |
| `campaign-coop-4p-perf/` | What is the frame cost and hitch behaviour of four panes over the heaviest shipped campaign mission (PLAN-campaign-coop D33)? | `CM18` (C4/M03) at 1P/4P x external/cockpit: draws grew 5.7x from 1P to 4P because the root viewport drew the world behind the panes; with that gone they grow 4.0x, the pane count, and the cockpit subtree is a fixed ~175 draws per pilot in a 16:9 pane. The mission's one dominant frame-time event, a ~300 ms `ai_spawn` hitch at two fixed sim frames, is identical at 1P and 4P, so it is not a splitscreen cost (filed as `BL-641`). See `FINDINGS.md`. |
| `cm23-host-perf/` | Where does the frame go when CM23 (C5/M03) runs as a 2P network co-op host, against 1P and splitscreen, Enhanced and Original? | Nowhere near 30 fps on the author's PC at 5120x1440, TAA, Ultra shadows: every case holds the 120 Hz floor (8.3 to 9.5 ms median), the host reads the same as 1P within the spread, the sim clock holds 60 Hz. The build before C5's clutter cells read 12.5 to 14.4 ms, GPU-bound. Hosted at the controls with the Deck as guest, 103 to 120 fps. See `FINDINGS.md`. |
| `net-real-link/` | What do the guest clock slew, the match-state tick and the remote aeroplane's position error read over a real two-machine link? | On the house Wi-Fi (17 ms round trip, almost no loss): no snap, corrections under 62 ms, ticks a second apart within 52 ms, and a windowed position error of 0.3 to 0.4 m mean and 0.8 to 1.1 m worst, the same as two processes on one PC, so the floor is the machines' step timing. The method and its floor are in `analyze.py`'s header. |
| `issue-124-deck-c5-splitscreen/` | Which lever brings C5 splitscreen under Enhanced to 60 fps on the Steam Deck at two and four panes without changing what the spyglass disc shows? | None measured does. The flight's base is 49.0 fps at two panes and 30.0 at four. The disc's screen passes are 1.6 ms of the four-pane frame. The disc on every 3rd frame saves 8.4 ms and the clutter cells left out of it 4.9 ms, and both visibly change the disc. Two panes clear a 60 fps mean with the disc on every 3rd frame or with combinations, and four panes peak at 52.7 with no disc and view distance Normal. See `FINDINGS.md`. |
| `veg-ground-survey/` | Which ground textures could carry vegetation the original leaves bare, and which decoration cards each chapter carries? | C3 has about 26 km² of undressed jungle canopy, C1 about 11 km² of fields and 13 km² of grassland; no grass or crop card exists anywhere in the install. See `FINDINGS.md`. |
| `city-hulls/` | Which building hulls does C5 place, at what size, colour and count, and do the substitutes differ in shape? | 71 building models in 61 shapes: 45 building shapes in 32 boxes plus 16 `det` dressing shapes; 10 of 39 substitutes are the source's shape with other textures. Per tile 16 to 25 buildings; 54,194 buildings and 12,569 `det` halves placed, 2.38 M triangles. `cblock7` draws 6 shapes in 4 boxes. See `FINDINGS.md`. |
| `c5-ground/` | How does C5's painted `cblock` ground fit the building sets standing on it, how much ground does each combination cover, and do the diagonal districts' streets form a grid? | 180.13 km² of ground: `cblock7` with its own set 75.76 km², `cblock1` 51.47 km², flagged ground with no buildings 12.96 km² (7.2 %), no `cblock4` exposed. The paint never fitted the footprints in any of eight frames. `cblock2` and `cblock3` carry one 45-degree street per tile and no crossing street, so only a stripe lattice of variant cells exists. See `FINDINGS.md`. |
| `ci-suite-survey/` | Which of the 495 in-engine suites can run on CI with no extraction, and what unblocks the rest? | 56 read nothing from the install, 3 use a chapter only as ground, 83 need only a plane, 87 need a few inventable records, and 266 check the shipped data and stay local. Inferred from each suite's gates and assertions, not from a run. See `FINDINGS.md`. |
| `career-ui-prototype/` | Which layout should the career's out-of-mission screens take? | Design D of four in `index.html`: the map on a table on every screen, a tab rail on top and the flight log laid over the map for each tab. `docs/PLAN-career-logbook.md` builds it. |
| `plane-painter/` | Which texture areas do the stock planes share, which HD models keep the layout, and what do painting at 4x, sending it and projecting it through the view cost? | Most skins are shared almost everywhere, and not only left to right. Layout is a property of a skin, not of a model. A CPU rectangle at 4x costs about 3 ms, a plane packs to at most 5.1 MB, and a stripe paints across seams on all eleven planes. See `FINDINGS.md`. |
| `airframe-mesh/` | How far aft of the leading edge does each damage panel's node origin lie, and how much of the Firebrand's fixed tail logo does its rudder cover? | No panel origin lies ahead of a leading edge on any of the eleven airframes; the nearest is the Hellhound's `pdp2` at 0.21 m. Yaw to the right hides 98 % of the logo's aft half at 0.5 degrees and all of it at 14. See `FINDINGS.md`. |
| `code-structure/` | Which types depend on each other in a circle, which references break the family order, and which parts of the largest classes share no state with the rest? | 49 cycles, the largest of 125 types in `Mech3`; 163 of 9,134 references between namespaces point upward, all inside a family. Program and evaluation are kept, because the items of `docs/PLAN-code-structure.md` start from their output. See `FINDINGS.md`. |
