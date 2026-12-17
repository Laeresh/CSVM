# Career UI prototype: which layout for the career's out-of-mission screens?

`index.html` is a throwaway HTML prototype, one file, opened in a browser. It draws four layout
designs for the same eleven career screens on a 1280x720 stage. The bar at the bottom, or the left
and right arrow keys, changes design; the hash is `<design>-<screen>`, for example `#d-contracts`.
Nothing in it is wired to the game, and every name and figure is placeholder content. It embeds no
game data and no game art; every shape is drawn in CSS and inline SVG.

| Design | Idea |
|---|---|
| A, instrument bridge | A brass tab rail on top, room scenes behind, black instrument panels for lists and detail |
| B, flight log | The scrapbook kept, with leather index tabs down its edge and one spread per screen |
| C, chart table | The strategic map as the hub, drawers along the foot, a dossier folder laid over the map |
| D, logbook on the chart | The map on a table on every screen, A's tab rail, B's logbook laid over the map for each tab, animated |

## Verdict

**Design D.** The user picked it at the prototype, with pocket stopwatches for heat and fame whose
rim carries a four-colour band, one colour per 25 step. `docs/PLAN-career-logbook.md` builds it and
holds the decisions that followed (16:9 at a fixed authored size, own art, the ten tabs, the
changeover).

Design D also draws the sortie's screens, listed as "D only" in the screen list and reached from
its Chart ("Fly the patrol") or its Contracts spread ("Fly"). The user accepted them at the
prototype: a sortie chart unrolled over the strategic chart with the objectives pinned on it; the
flight check as a clipboard whose top sheet is the four seats with Launch, and whose pilot, plane
and ammunition choices are sheets under it; ammunition types chosen per mount from what the hold
has; and the debrief on the same chart, stamped. The picks and loads change the prototype's
in-memory state.

Design D also draws the refit, reached from its Hangar spread ("Refit"): the plane's blueprint
unrolled over the chart with a pin on every slot, and the mechanic's work order as the clipboard's
top sheet, with a parts sheet, an armour and hardpoints sheet and a paint sheet under it. The user
asked for it to be prototyped and has not judged it yet.

Design D's Hangar spread holds the shop queue as numbered job tickets on its right page. The
picked ticket moves up, to the front or out, Queue repair and Queue all add jobs, and a refit kept
with Ready to purchase joins the queue with its hours.

## What the prototype is evidence for

- **Measured:** nothing. It is a look and placement study.
- **Judged by the user:** the placement of the hub's notes, the tab rail, the log over the map, the
  stopwatches, and the feel of the log's opening, the page turn and the map's ambient motion.
- **Assumed:** every figure, name, tier word and price on its screens. No page content in it is a
  source for the game. On the sortie screens that includes the drawn chart, the stock numbers and
  the rule that a gun group takes a full magazine of one type.

The plan's placeholder art (item B11) is rendered from this file, so it stays until that item's art
is replaced.
