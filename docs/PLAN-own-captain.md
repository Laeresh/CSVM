# Your own captain, and pilot stats you feel in flight

**ACTIVE PLAN** (written 2026-12-27). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

One plan for two issues. #739 lets the player make the career's captain: a name, a picture and a
newspaper article put together from an interview. #740 gives the captain the six pilot stats and
makes every stat improve the plane a player flies. Waves A and B close #739 and can land on their
own. Waves C to E close #740.

Both issues were filed with this plan, and the code was read at `2f669e9a5`: neither is built. Out
of scope are stronger enemies (decision 27), qualities and perks on loot (#629), the second
article at retirement (#487) and texts in other languages than English, which the rest of the career
does not have either (#615).

Texts, points and numbers marked **DRAFT** were not part of the interview with the user. They are
proposals to correct.

## Milestone goal

- A new career starts with a captain the player made, or with one press on a random button.
- The captain's personnel file shows a photo and a folded newspaper clipping that opens to an
  article about them, and EDIT changes both at any time.
- The captain has six stats, first given by the interview and four own points, then raised by levels
  as a wingman's are.
- Each stat improves the plane a player flies, the captain's and a co-op guest's.

**A rating of 0, or the switch off, flies exactly as today.** Everything outside the career, every AI
pilot and every golden stays as it is.

## Decisions (2026-12-27)

| # | Question | Decision |
|---|---|---|
| 1 | When is the captain made | **On a page after the gang's name and options**, with a random button that fills everything |
| 2 | The name | **Three fields: first name, call sign, surname**, pre-filled with a rolled name. The call sign may be empty |
| 3 | Pronouns | **A he / she / they choice** for the article. Pictures do not depend on it |
| 4 | Pictures | **The 48 shipped pilot photos and every PNG or JPG in `Mods/Captains`**. A shipped photo in use is not given to the crew |
| 5 | An own picture | **A copy goes into the save**, as own decals do |
| 6 | Co-op | **Only the host's captain.** Guests see picture and article and make none |
| 7 | Changing it | **EDIT in the captain's file, any time**, also in running careers, which keep their rolled name until then |
| 8 | The interview | **Five questions, five answers each**: origin, flying before, why they left, how the paper sees them (sets the headline), parting words |
| 9 | Where it shows | **A folded clipping in the captain's file**, which opens the whole article. The space below stays free for the stats |
| 10 | Own text | **Only the parting words**, up to 80 characters |
| 11 | Start options | **The region picks the newspaper, the position adds a sentence**, the gang is named |
| 12 | What a rating means for a player | **Bonuses only**: 0 is today's plane, every point adds |
| 13 | Which stat does what | **One theme a stat**, the table in wave D |
| 14 | How strong | **Clearly felt**: at 9 +15 % fire rate, +10 % roll and turn, +5 % speed, scatter and shake halved, nitro +30 % |
| 15 | First stats | **1 in each, 8 points from the first four answers, 4 the player places**, 18 in all |
| 16 | A later edit | **Never moves stats.** A running career settles them at its captain's first edit |
| 17 | Growth | **As a wingman's**: same experience, same level costs, two points a level. Past sorties and kills count |
| 18 | Who has bonuses | **The captain, and a guest with the stats of the wingman whose seat they take** |
| 19 | The switch | **In the game options**, for every career at once |
| 20 | Air races | **Bonuses on, no course record written** |
| 21 | Shape | **Two issues, one plan** |
| 22 | SixthSense | **A chance to dodge**, 20 % at 9: a gun round does nothing, a rocket half its damage |
| 23 | The most a stat starts at | **6** |
| 24 | The captain page's layout | **The newspaper on the table**: the front page with the photo on the left, where each answer adds its sentence, a name card and a question card on the right |
| 25 | Themes after the Discord round | **DeadEye is eyes and aim, SteadyHand shake and accuracy, Constitution the body**: flash to DeadEye, aim assist to SteadyHand, sonic to Constitution |
| 26 | SixthSense and the marker | **From 5, the target marker shows an enemy's damage, finer each point**, on top of the dodge |
| 27 | Do enemies grow with the captain | **No**: enemies that rise by the same level would make the levels pointless |

Assumed, told to the user and not objected to: the switch is on by default, the host's switch counts
for guests, and a running career's captain has 1 in every stat until the first edit.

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

For this plan the chapter regression applies to wave D alone. Waves A to C touch no world.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, the captain as data (#739)

1. ☑ The captain's record: name parts, pronouns, answers, picture, saved and read with caps
2. ☑ The article: the text file and the builder
3. ☑ The pictures: shipped photos and `Mods/Captains`

### Wave B, the pages (#739)

4. ☑ The captain page after the gang's name
5. ☑ The captain's file: photo, clipping, the unfolded article, EDIT
6. ☑ Co-op: a guest sees the host's captain

### Wave C, the captain's stats (#740)

7. ☑ First stats, levels, and running careers
8. ☑ The points on the page and in the file, with what each stat does for a player

### Wave D, felt in flight (#740)

9. ☑ The seam: a flight's bonuses from its pilot, the switch, the guests
10. ☑ DeadEye and QuickDraw: scatter, flash blinding, fire rate
11. ☑ NaturalTouch: roll, turn, top speed
12. ☑ SteadyHand and Constitution: shake, aim assist, nitro, injuries, sonic wash
13. ☑ SixthSense: a chance to dodge a hit, an enemy's damage on the marker
14. ☑ Air races write no course record

### Wave E, flown (#740)

15. ◐ The user flies it: strength and balance

## Dependency and parallelism notes

A1 comes first, everything reads it. A2 and A3 are independent of each other. B4 needs all of A, B5
needs A2, A3 and the EDIT entry of B4, B6 needs B5. C7 needs A1, C8 needs C7 and B4. D9 needs C7. D10
to D13 need D9 and all edit `PlaneStats` or `FlightController`, so they run one after another. D14
needs D9. E15 is last.

Waves A and B are one landing, C to E a second. C must not land without D: the file would explain
bonuses nobody feels.

---

# Wave A, the captain as data

## A1 ☑ The captain's record

**Landed.** `OwnCaptain` on `CareerState`, set by `MakeCaptain`, saved as `captain`. The names are capped
at 12, 10 and 14 letters so that a whole name keeps the 40 every crew name has.

**Verified.** `OwnCaptainTests`: round trip, a foreign save's long texts and five broken pictures, a broken
name, and the starting crew and recruits of a seed unchanged.

**Original approach (kept for reference).**

**Goal.** A career holds who its captain is, and a save, a reload and an older save all read well.

**Evidence (confidence: traced).** `Hands.EnlistStartingCrew` (`Hands.cs:266`) rolls the captain
first on the `start-crew` stream, counter 0. `CrewMember.Roll` draws the name as
`First 'Call' Surname` from draws 0, 1 and 8 and gives the captain no stats, no wage and starting
morale. `CareerState.FileHands` (`CareerState.cs:273`) skips the captain, which is why the file is
empty. `CrewMember.Bio` and `Person` (#738) are other people's fields and stay so.

**Approach.** One record on the career, `Captain`: the three name parts, the pronoun, five answers,
the own parting words, the shipped photo's name or the own picture, and whether the stats are settled
(C7). Null for a career without one. The captain's `CrewMember.Name` is written from the parts, so
every page and the radio follow. `CareerStore` writes it as optional fields; answers are saved by a
fixed word, not by position.

**Model recommendation.** high: a save format, read from other people's machines too.

**Verify.** Unit tests: round trip with every field, an older save, an unknown answer word, a text
over its cap, a picture over its cap. The starting crew of a fixed seed is unchanged.

**⚠ Traps.** Keep the captain's roll in `EnlistStartingCrew` even though its name is replaced: without
it every starting pilot of a seed changes. The surname and call sign lists serve the crew too, so a
captain's typed name has to be in the `taken` names. `ModPeople.Plain` already cleans text.

## A2 ☑ The article

**Landed.** `CSVM/data/career_captain.json` and `CaptainStory`, with `Roll` for the random button. The
texts are still DRAFT: the user has read one whole article and has not judged the rest. A web search
found no newspaper of the five names.

**Verified.** `OwnCaptainTests` prints all 3,125 interviews with every pronoun: no empty slot, 80 to 130
words. A brace in the player's own names or words stays as typed.

**Original approach (kept for reference).**

**Goal.** Any combination of answers gives a readable article of about 90 to 120 words.

**Evidence (confidence: lead-only).** The texts below are DRAFT and unread by the user. The notes of
the personnel files (`CSVM/data/career_crew_files.json`) are the model for a text file with slots.

**Approach.** `CSVM/data/career_captain.json` holds newspapers, questions, answers, headlines and
points; one engine-free class fills the slots. The article is the opening, the position's sentence,
answers 1 to 4 and the parting words.

Slots: `{name}`, `{first}`, `{last}`, `{tag}` (the call sign, or the surname without one), `{gang}`,
`{they}`, `{them}`, `{their}`. A capital letter in the slot gives one in the text. Sentences are in the
past tense wherever a pronoun is the subject, so "they" needs no verb form of its own.

**DRAFT newspapers.** Hawaii: The Island Lantern. Northwest: The Timber Coast Courier. Hollywood: The
Boulevard Star. Colorado: The High Country Ledger. Manhattan: The East River Examiner.

**DRAFT opening.** "{name} has taken command of a gang called {gang} and is looking for work."

**DRAFT position.**

- Debt-ridden: "The zeppelin was bought on a moneylender's loan, and the first payment is due soon."
- Privateer: "{They} showed our reporter a letter of marque, stamped and signed."
- Notorious: "{Their} picture already hangs in more than one police station."

**DRAFT answers and points** (each answer gives one point to each of its two stats):

| Question | Answer | Sentence | Points |
|---|---|---|---|
| Where are you from? | A farm | {last} grew up on a wheat farm and drove a tractor before {they} could read. | Constitution, SteadyHand |
| | A harbour town | {last} comes from a harbour town, where the family mended fishing nets. | NaturalTouch, SixthSense |
| | The big city | {last} grew up in the city, six floors above a streetcar stop. | QuickDraw, SixthSense |
| | A mining camp | {last} was born in a mining camp and started work there at fourteen. | Constitution, DeadEye |
| | That is my business | Asked about {their} home town, {last} changed the subject twice. | DeadEye, QuickDraw |
| What did you fly before? | The mail | {They} flew the mail for two years and lost one sack, which was later found in a lake. | NaturalTouch, Constitution |
| | A flying circus | {They} spent three summers with a flying circus, on the wing as often as in the cockpit. | NaturalTouch, QuickDraw |
| | A militia squadron | {They} flew with a militia squadron and left with two medals and a reprimand. | DeadEye, SteadyHand |
| | Night freight | {They} hauled freight at night, and nobody at the airfield asked what was in the crates. | SixthSense, SteadyHand |
| | Crop dusters | {They} dusted crops for a living, seldom higher than the telephone wires. | NaturalTouch, DeadEye |
| Why did you leave? | They stopped paying | That ended when the wages stopped, and {they} kept the aeroplane instead. | QuickDraw, Constitution |
| | The bank took the plane | That ended on the day the bank came for the aeroplane. | SteadyHand, Constitution |
| | A crash | That ended with a crash that {they} blamed on the weather and the weather office blamed on {them}. | SixthSense, NaturalTouch |
| | They shot down a friend | That ended when raiders shot down a friend, and {they} went to look for the men who did it. | DeadEye, QuickDraw |
| | I was bored | {They} left without a quarrel, because the work had become dull. | NaturalTouch, QuickDraw |
| How shall we describe you? | A hero | People at the airfield speak well of {them}, and children have started to ask for autographs. | SteadyHand, Constitution |
| | A menace | Shipping companies should take note, and so should their insurers. | DeadEye, QuickDraw |
| | A mystery | This newspaper sent two letters to {their} last address, and both came back unopened. | SixthSense, NaturalTouch |
| | A joke | {Their} first landing here took three attempts and part of a fence. | Constitution, SixthSense |
| | A business | {Their} prices are said to be fair, and payable in advance. | SteadyHand, SixthSense |

Over all 20 answers a stat gets 6 or 7 points: Constitution, NaturalTouch, SixthSense and QuickDraw
7, SteadyHand and DeadEye 6.

**DRAFT headlines.** Hero: "{tag} makes the county proud". Menace: "Lock up your cargo, {tag} is
flying". Mystery: "Who is {name}?" Joke: "{tag} leaves the ground at last". Business: "New captain open
for business".

**DRAFT parting words**, after "Before leaving, {last} had one thing to add:"

- "I pay my debts. Ask anyone who owes me."
- "The sky is big enough. The airfields are crowded."
- "Write that I am taller."
- "If you can read my tail number, you are too close."
- "No comment. You can print that."

**Model recommendation.** high for the texts, which the user reads; medium for the builder.

**Verify.** A unit test builds all 3,125 combinations with every pronoun, region and position. None
has an empty slot, a double space or more words than the page holds. The user reads five whole
articles before B4 starts.

**⚠ Traps.** The original game has its own newspaper, the Aloha Daily
(`docs/formats/campaign-screens.md`): use neither its name nor its art. Check each invented name
against real papers. Append answers, never reorder them. The gang's name and the parting words are the
player's own text and can hold a brace, so fill slots in one pass and never fill a filled text again.

## A3 ☑ The pictures

**Landed.** `CaptainPictures` lists `Mods/Captains`, `PersonPhotos.Packed` turns a file into the save's
bytes and `OfCaptain` prints them. The save holds one byte of grey a pixel, deflated, and no JPG: a
guest must never decode an image file a peer sent, the rule own decals already keep. `docs/mods/people.md`
names the folder.

**Verified.** `career-captain-photo`: the packed picture prints pixel for pixel as the file does after the
file is gone.

**Original approach (kept for reference).**

**Goal.** The player picks a shipped photo or a picture of their own, and an own picture outlives its
file.

**Evidence (confidence: traced).** `CSVM/data/crew_photos` holds 24 `pilot_man` and 24 `pilot_woman`
photos, about 47 KB each. `PersonPhotos.Print` crops to 384 by 464, tones and adds the paper edge.
`CrewFiles.Taken` and the `inUse` set in `CareerState.FileHands` keep a photo from being used twice.
Own decals stand once in the save's `pictures`, read through a cap (`DecalPixels.MaxDeflated`,
`MaxOfCareer`).

**Approach.** List `Mods/Captains` beside the shipped photos. A pick runs through `PersonPhotos.Print`
once, and the finished picture goes into the save as a JPG. The captain's shipped photo joins `inUse`.
Add the folder to `docs/mods/`.

**Model recommendation.** medium.

**Verify.** Unit tests for the folder list and the caps, and a suite that prints an own picture, saves,
removes the file and reads it back. The suite builds its folder in scratch.

**⚠ Traps.** A photo a crew member already has cannot be taken from them in a running career: offer it
as in use, or let both have it. `ModPeople.IsPng` checks a file's head before a decode; a large picture
must be refused by its size before it is decoded.

# Wave B, the pages

## B4 ☑ The captain page after the gang's name

**Landed.** `CareerCaptainPage`, a screen of its own (`CareerCaptain`), which the blank log's START opens. The
answer under the cursor prints at once, and the question's sentence is lit. A press on a sentence opens its
question on the picked answer. `BoardNote` gained a face, a colour, the lit entry and a report of where its
entries were drawn. With pictures in `Mods/Captains` the page opens on the first of them. The parting
words about the airfields are shorter than drafted, so that every answer fits its row.

**Verified.** `OriginalLogbookTests` makes a captain by pad after the gang's name, by typing and by RANDOM, and
goes back and forth. `career-captain-page` puts an own picture into a save. Posed captures `career:captain` at
1920x1080 and `career:captain-done` at 1280x800. In the same suite, measured in the newspaper's own type at both sizes, a press on
each sentence opens its question, and the longest article possible draws at 11 of 14 or larger. The page has not been used in the headset or on a Deck.

**Original approach (kept for reference).**

**Goal.** START on the blank log opens the captain page, and its own START begins day 1.

**Evidence (confidence: traced for the page, lead-only for the layout).** The blank log is
`CareerRosterShelf` (`_blank`, `ComposeBlank`), with the name box, six option rows and START. Typing
goes through `OriginalHangarScreen.TypeInto`. The page has a left and a right side.

**Approach.** The table's wood with three papers on it (decision 24). Left: the newspaper, with the
picture and its arrows, the headline's gap and the article, one sentence an answer. Right: a card with
the three name fields and the pronoun row, and under it a card with one question at a time. A random
button fills every field and jumps to the end. B leads back to the options with everything kept. The
same page serves EDIT, and the newspaper alone is the open article (B5).

**Model recommendation.** high: layout and input on pad, keyboard, mouse and headset.

**Verify.** A suite makes a captain by pad alone and by keyboard, and one by the random button. Posed
captures through `CareerPoseAid`, viewed before they are shown. The look is the user's call.

**⚠ Traps.** No hint lines that explain the controls. The Steam Deck and the headset have no keyboard:
every field must be usable as pre-filled. The gang must not be saved before the last START, or leaving
the page leaves a half-made career on the shelf.

## B5 ☑ The captain's file

**Landed.** The captain's file shows the picture and a folded clipping with the headline, which opens the
article over the log. The article is the captain page's front page (`CareerNewspaper`), with the photo on the
left and one column of text, in place of the two columns drafted. EDIT opens the captain page on the career's
captain, and DONE there changes them (`CareerFeature.EditCaptain`). The photos the crew wears are not on offer,
and a recruit whose photo the captain takes gets another. A finished career and a guest's copy have no EDIT.

**Verified.** `OriginalLogbookTests` opens and closes the clipping, edits, leaves an edit, and gives a rolled
captain their first article. `career-captain-page` keeps an own picture through an edit after its file is gone.
Posed captures `career:crew-captain`, `crew-article` and `crew-rolled`. Not used in the headset or on a Deck.

**Original approach (kept for reference).**

**Goal.** The captain's file shows the photo and a folded clipping, a press opens the article, and EDIT
opens the captain page.

**Evidence (confidence: traced).** `CareerCrewSpread` draws a personnel file: the photo frame, the
biography box of about 170 characters, and below it the stat rows and their raise buttons for a pilot.
The captain's frame reads PHOTO today.

**Approach.** The clipping takes the biography box, with the headline as its text. The article lies
over the page as paper, with the newspaper's name, the headline, the photo and two columns. A captain
without a record keeps today's empty file, with EDIT.

**Model recommendation.** high.

**Verify.** Posed captures of the file, the open article with the shortest and the longest text, an own
picture, and a captain without a record. A suite presses the clipping, closes it and edits.

**⚠ Traps.** Leave the stat rows' space alone, C8 fills it. The photo is already toned: capture it on
the article as it is before adding any newsprint effect.

## B6 ☑ A guest sees the host's captain

**Landed.** The record travels in the career's text. The own picture is kept in an own decal's bytes, which it
fits, so it crosses as a decal does: once to each guest, under the host's CUSTOM DECALS and the guest's Hide
Others' Decals. Where either keeps it back, the guest sees a shipped photo that goes with the pronoun. No
network message was added, and a picture over the cap cannot be made, since its size is fixed.

**Verified.** `CareerDecalTests` sends a captain in a picture of noise, the largest there is, from a host to a
guest over two doors: held back, allowed, sent once, and hidden. `net-coop-career-decals` still passes.

**Original approach (kept for reference).**

**Goal.** A guest's copy of the career shows the captain's name, picture and article.

**Evidence (confidence: direction-sound).** The host sends its career as a save text, with own decals
as keys (`DecalPixels.KeyOf`, `CoopHostFlow.cs:107`) whose pictures travel on their own.

**Approach.** The record travels with the save text. For the own picture, use the way decals travel,
or send it once when a guest joins and on a change. A packed picture is up to 179 KB. Read that code before choosing. A guest who hides
other players' decals sees a shipped photo instead.

**Model recommendation.** high: a network payload with somebody else's picture in it.

**Verify.** A two-peer suite with an own picture, and one with a picture over the cap.

**⚠ Traps.** That on every save the host makes is too much. The host saves after each action.

# Wave C, the captain's stats

## C7 ☑ First stats, levels, and running careers

**Landed.** `CaptainStory.Stats` adds the answers' points up and `Hands.SettleCaptain` gives them to the captain
once, with the experience of the sorties flown so far. Until then a captain has 1 in each stat and banks
nothing. The settled captain is known by the ratings alone (`CrewMember.Settled`), so the save gained no new
field. A badly hurt captain loses no point. A guest's request to raise the captain is refused. A launch off
`--career-seed=` keeps a captain at 0 in every stat, so probes and goldens fly the plane as it is.

**Verified.** `OwnCaptainTests` runs all 625 interviews, settles a running career and pays it once over a
reload and a second edit. `CareerCoopTests` sends a guest's request for the captain.

**Original approach (kept for reference).**

**Goal.** The captain has six stats from day 1 and raises them as a wingman does.

**Evidence (confidence: traced).** `CrewMember.IsPilot` is the `Pilot` role alone, and it gates
experience (`Hands.AwardExperience`), `LevelUp` and `RaiseSkill`. The captain's `Sorties` and `Kills`
are counted and saved already. `ExperiencePerSortie` and `ExperiencePerKill` are 10 each, a level gives
2 points, and level costs run from 30 to 260.

**Approach.** Open those three gates to the captain. First stats: 1 in each, the answers' 8 points,
then 4 own. No stat starts above 6 (decision 23), because four fitting answers and four own points would
reach 9 on day 1. A captain settled in a running career also gets the experience of its counted sorties
and kills, once.

**Model recommendation.** high.

**Verify.** Unit tests: every answer combination gives 8 points, the total is 18, the cap holds, a
running career is paid once and not again after a reload or a second edit.

**⚠ Traps.** `IsPilot` also gates wages, morale, seats and mutiny. Add a second test for "has stats"
and do not widen `IsPilot`. `RaiseSkill` raises the wage, and the captain draws none. A badly hurt
pilot may lose a point: apply it to the captain only if the user wants it, since it was not asked.
`docs/career-mode.md` says that the captain gains no skills and has to change with this item.

## C8 ☑ The points on the page and in the file

**Landed.** The stats are the question card's last, after the parting words, with a minus and a plus a stat and
the effect written under each. Every point has to be placed before START. The captain's file has the raise
rows and a tag a stat; a wingman's tag gained a line for a co-op guest. The six effects are one text each, used
in all three places. The cursor no longer leaves the first answer when the article's sentences appear, and
an arrow shut by its own press hands the cursor to its neighbour.

**Verified.** `OriginalLogbookTests` places the points by pad and by pointer, takes one back through a changed
answer, raises a stat in the file and edits a settled captain. `career-captain-page` places them in the engine.
Posed captures `career:captain-stats` and `career:crew-captain-stat`. Not used in the headset or on a Deck.

**Original approach (kept for reference).**

**Goal.** The player sees what the answers gave, places four points, and later spends a level's points,
always reading what a stat does for the plane they fly.

**Evidence (confidence: traced).** `CareerCrewContent.SkillTip` holds one tag a stat, written for the
AI ("how oblique a shot the pilot takes"). The raise rows are drawn for `IsPilot` alone.

**Approach.** A stats block on the captain page after the interview, with the answers' points marked
and four to place. The captain's file gets the raise rows. The captain's tags say what the player
feels. A wingman's tag keeps its text and gains a line for the co-op guest who flies the seat. EDIT
shows settled stats without arrows.

**Model recommendation.** medium.

**Verify.** Posed captures of the block, the file and one tag. A suite places the points and starts.
The user reads the twelve texts.

**⚠ Traps.** New lines go into `data/text`, career texts in English alone. With the switch off (D9) the
tags must not promise an effect.

# Wave D, felt in flight

| Stat | Effect on a player's plane | At 9 | Source |
|---|---|---|---|
| DeadEye | scatter | × 0.5 | decision 14 |
| | flash blinding time | × 0.5 | decision 25 |
| QuickDraw | guns' and rockets' fire rate | × 1.15 | decision 14 (guns), DRAFT (rockets) |
| NaturalTouch | roll, pitch and rudder torque | × 1.10 | decision 14 |
| | top speed | × 1.05 | decision 14 |
| SteadyHand | shake when hit | × 0.5 | decision 14 |
| | aim assist catch-up | × 1.5 | decision 25 |
| Constitution | nitro burn time | × 1.3 | decision 14 |
| | chance of an injury | × 0.7 | DRAFT |
| | sonic wash time | × 0.5 | decision 25 |
| SixthSense | chance to dodge a hit | 20 % | decision 22 |
| | an enemy's armor and hull on the target marker, from 5 | exact | decision 26 |

A rating `r` gives `1 + (full - 1) * r / 9`, and the dodge `0.2 * r / 9`. The marker's
reading comes in steps of 50, 25, 10, 5 and 1 percent at 5 to 9. All full values stand in one place, `CareerTunes`.

## D9 ☑ The seam

**Landed.** `PilotBonus` holds the factors, `CareerSorties.BonusOf` makes one from six ratings, and
`HumanFlightAdapter` gives it to a person's seat on every machine. `PlaneStats.WithPilot` scales a copy and
returns the same object for no bonus. The option is Pilot Stats on the game options page (`PilotStatsSetting`,
`--pilot-stats=`), and a launch writes it into its sortie, so a guest flies by the host's word.
`--career-captain-skill=<0-9>` poses the captain.

**Verified.** `PilotBonusTests` holds 0 and the switch off to the very same `PlaneStats`, and each stat to its own
effects. `net-coop-career-strike` finds the guest's factors on both machines, and none on an AI in a seat.

**Original approach (kept for reference).**

**Goal.** A player's plane knows its pilot's bonuses, or none, and nobody else's does.

**Evidence (confidence: traced).** `CareerSeatSpec.Pilot` carries a `CareerPilotSpec` with six skills
to every machine, the captain's all 0 (`SessionSpec.cs:195`). `PlaneStats` copies itself for one plane
in `WithEnginePower`, `WithEnemyDurability` and `WithAiSpawnJitter`. A guest on a loaner or a Legends
spare has no pilot and so no bonuses.

**Approach.** One small record of factors, made from six ratings, all 1 without a pilot. It is made
where a human's plane is built (`HumanFlightAdapter`) and reaches flight code as plain numbers, so
`Flight` never names the career. What `PlaneStats` holds is scaled on a copy, `WithPilot`. The option
"Pilot stats in flight" joins the game options as `AimAssistSetting` did, and the host's value goes to
guests with the sortie.

**Model recommendation.** high.

**Verify.** Unit tests: 0 gives today's numbers bit for bit, the shared `PlaneStats` never changes, the
switch off gives none. A two-peer suite shows a guest with their wingman's factors and the host's
switch applied. An AI that takes over a guest's seat flies without them.

**⚠ Traps.** A rating of 0 must return the same object, uncopied, as `WithEnemyDurability` does at 1.
The captain's skills were all 0 until now: check each reader of `CareerPilotSpec.Skills` for one that
flies an AI on them. Low morale takes points off a wingman's skills in `PilotOf`; leave that standing
for a guest.

## D10 ☑ DeadEye and QuickDraw

**Landed.** Scatter goes through `WithPilot`, the fire rate through `FireControl.RateFactor`, gun and rocket alike. The
aim assist moved to SteadyHand and the flash blinding came here (decision 25).

**Verified.** `PilotBonusTests` fires ten seconds at 0, 5 and 9: 101, 109 and 116 rounds, 47, 51 and 55 rockets.
`pilot-stats-felt` measures a cone of 0.98, 0.71 and 0.49 degrees. `disabling-hits` shortens a flash by its own factor alone.

**Original approach (kept for reference).**

**Goal.** A trained shot groups tighter and fires faster.

**Evidence (confidence: traced, magnitudes TUNE).** Scatter is `StickyBulletInaccuracy`, shipped at 1
degree and used in `FlightController` with `_aimRng`; the catch-up is `StickyBulletCatchupRate`. Gun and
rocket intervals are `1 / FireRate` in `FireControl.cs:379` and `:484`, and a gun may carry its own
`RefireSeconds`.

**Approach.** The first two through `WithPilot`. The fire rate as a factor on `FireControl`, both
intervals and `RefireSeconds`.

**Model recommendation.** medium.

**Verify.** A suite fires for ten seconds at 0, 5 and 9 and counts rounds and rockets, and measures the
cone of a hundred rounds. Suites on another machine's view of the same plane: sound and tracers keep
pace.

**⚠ Traps.** The number of random draws a round takes must not change. A faster gun empties its racks
sooner, which costs money in the career: say so in the tag.

## D11 ☑ NaturalTouch

**Landed.** The three torques and the engine power scale, `FdSpeed` stays. The power a level speed takes grows by the
speed to the 2.57 to 2.72, so one exponent of 2.63 serves every airframe.

**Verified.** `PilotBonusTests` flies the Fury, the Bloodhawk and the Balmoral level: 5 % faster at 9 on each. The
Bloodhawk rolls once in 4.17, 3.97 and 3.82 s and loops in 22.9, 22.1 and 21.5 s at 0, 5 and 9, so a tenth more
torque turns into 6 to 9 % less time.

**Original approach (kept for reference).**

**Goal.** A trained hand turns a little tighter and flies a little faster.

**Evidence (confidence: direction-sound).** `PitchTorque`, `RollTorque` and `RudderTorque` set the
turning. Top speed follows from `FdSpeed`, `EnginePower` and drag together; which one to scale is not
measured yet.

**Approach.** Scale the three torques. For speed, measure level flight at full throttle with
`EnginePower` scaled and with `FdSpeed` scaled, on a light and a heavy plane, and take the one that
gives 5 % on both and disturbs least.

**Model recommendation.** high: the flight model.

**Verify.** Level speed, roll time through 360 degrees and turn time at 0, 5 and 9 on three airframes.
Full chapter regression. Goldens unchanged.

**⚠ Traps.** `FdSpeed` also scales the shake, the sound, the camera's speed effect and the dive limit
(`FlightModel.cs:800`), so a scaled one shifts all of these. The torque's damping can eat most of a
10 % gain: tune to the turn time, not to the factor.

## D12 ☑ SteadyHand and Constitution

**Landed.** A hit's three kicks take `HitShake`, the aim assist's rate `AimCatchup`. `NitroSystem.BoostLength` eases the
burn, so the tank, the refill and both lines stay. The captain's injury odds take `Injury`; a guest's
wingman's do not, since their Constitution decides the bail-out already. A sonic wash takes `SonicSeconds`.

**Verified.** `pilot-stats-felt` reads a hit's kick at 0.0049, 0.0035 and 0.0024. `disabling-hits` halves a sonic wash
from 5 to 2.5 s at the same weight. `PilotBonusTests` counts injuries over the whole roll and times the boost.

**Original approach (kept for reference).**

**Goal.** A steady captain keeps the sight on the target under fire, and a tough one boosts longer and
is hurt less often.

**Evidence (confidence: traced, magnitudes TUNE).** `PlaneShake.BulletHit`, `MissileHit` and
`ExplosionAt` are the hits' kicks. The blinding is `PlayBlinding` with the seconds
`DisablingIntensity` gives. The nitro tank is constants: capacity 30, burn 4 a second, recharge 1 a
second. An injury is `Hands.InjuryOf` on a drawn roll, pure, called at the down and again by
`RollInjury`.

**Approach.** A factor on the three kicks alone: the gun's own buzz, the nitro wobble and the buffet
stay. A factor on the blinding's seconds. The burn rate divided by the factor. The three hurt odds times
the factor.

**Model recommendation.** medium.

**Verify.** A suite measures shake amplitude, blinding time and boost time at 0, 5 and 9. A unit test
counts injuries over the whole roll range.

**⚠ Traps.** `NitroSystem` is shared with the AI and with the replica of a remote plane, so its burn
rate must follow the owner's. Constitution already sets a wingman's chance to bail out: a guest's
wingman must not count it twice. The target marker hides while the blinding shows, and must come back
with the shorter one.

## D13 ☑ SixthSense

**Landed.** A dodged round takes the absorbed round's path, sound and shake; a dodged rocket or blast costs half. The
draws come from `Rng.Dodge`, made at a rated pilot's first hit. From 5 points a red target's marker reads its AP
and HP under the name (`TargetHud.Reading`), in steps by `CareerTunes.SixthSenseStatusSteps` (decision 26).

**Verified.** `pilot-stats-felt` lands 1.00, 0.89 and 0.80 of the rounds and 1.00, 0.97 and 0.91 of the rockets' damage at
0, 5 and 9, draws nothing at 0, and reads the marker blank, rough and exact. `PilotBonusTests` holds the steps,
the round-up and who shows nothing. Posed flights show the line in view. Not seen in the headset or at the
screen edge.

**Original approach (kept for reference).**

**Goal.** A captain with a sixth sense dodges some of the hits, and the player hears it.

**Evidence (confidence: traced, magnitudes TUNE).** `FlightController.TakeProjectileHit` already
discards a gun round on a human's plane while the shield of the first 2 s is armed (`OnCannonHit`,
`WarningShotCue.Absorbs`): the round shakes the plane, rings `warning_shot_sound` and spends no
damage. The game has no warning of a rocket on its way and no range limit on a target marker, which is
why the effects first agreed on were dropped.

**Approach.** The dodge joins that rule. A gun round that the shield lets through is discarded with the
chance of the rating, on the same path and with the same sound. A rocket or a blast that is dodged
spends half its damage through `damageScale`, since its explosion still stands at the plane. The shield
itself stays as it is.

**Model recommendation.** medium.

**Verify.** A suite fires a thousand rounds and a hundred rockets at 0, 5 and 9 on a fixed seed and
compares the damage. At 0 the stream is not touched.

**⚠ Traps.** The dodge draws from a stream of its own, never from `_aimRng`. The hit counter behind the
shield and the canopy holes counts a dodged round, as it counts an absorbed one. A hit is settled on its
owner's machine: check that no other machine books the damage of a dodged round. Check whether one
rocket calls `TakeProjectileHit` more than once, for it has to be dodged once.

## D14 ☑ Air races write no course record

**Landed.** Nothing to build: `SessionSpec.ScoresThrowaway` already keeps every career race's times out of the store,
bonuses or not. The race's people feel their pilots' ratings through `WorldSpec.RaceWing`.

**Verified.** Read in the code: the store a career race opens is in memory and never saved. `career-air-race-flags`
flies one at 9 and finds the full bonus on the captain's plane.

**Original approach (kept for reference).**

**Goal.** A race wager flown with bonuses leaves the Stunt Race records alone.

**Evidence (confidence: traced to the writers, not run).** `StuntRaceDirector.RecordBest` and
`StuntRunHud` write to the `ScoreStore` that `GameSession.cs:2663` opens for every session, under the
solo run's key. `SessionSpec.World.CareerRace` marks a career race.

**Approach.** A career race with the switch on gets a store that keeps nothing. With the switch off it
records as today.

**Model recommendation.** medium.

**Verify.** First confirm that a career race writes a record today. Then a suite finishes one with the
switch on and one with it off.

**⚠ Traps.** The race's own result, which pays the wager, must not go through the store.

# Wave E, flown

## E15 ◐ The user flies it

**Flown so far.** The threat 3 ace duel at `--career-seed=129`: the stats feel good, the AP and HP line is
readable, and its rough steps are fine as they are. Enemies stay as they are (decision 27). The
threat 5 patrol with ten enemies at `--career-seed=301`, at 1 and at 9: the weapon stats and the turn rate
are clearly noticeable and not too strong, so the numbers stay. The air race, at 1 and at 9: good. The
switch off and co-op with a guest are open.

**Goal.** The strength is right, and it is settled whether enemies grow with the captain.

**Evidence (confidence: lead-only).** Decision 14's numbers are estimates.

**Approach.** One ordered batch: a contract with 1 in every stat, the same one with 5 and with 9, each
as a ready launch command. Then a race, a sortie with the switch off, and co-op with one guest. Ask
after each step. `--career-captain-skill=<n>`, beside the existing `--career-wingman-skill`, poses the
ratings.

**Model recommendation.** the user, with a medium agent beside them.

**Verify.** The answers go into the closing commit. Stronger enemies become an issue of their own if the
user wants them.

**⚠ Traps.** Compare on the same seed and contract, or the difference is the contract's.
