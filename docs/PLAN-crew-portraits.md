# Crew portraits and biographies: a photo and three file notes on every personnel file

**ACTIVE PLAN** (written 2026-12-26). It sits in `docs/`, which by this repo's convention makes it
a live plan; PROJECT_CONTEXT.md's "Current status" names it. When every item lands, the closing
commit deletes this file, records the completion in its message, and clears the "Current status"
pointer; any live prose linking this file by path is unlinked in the same commit.

This plan delivers #485. The career's personnel file already has an empty PHOTO box and an empty
BIOGRAPHY block. Each pilot, ground hand, recruit on offer and captive gets a photo and three short
file notes there, drawn once and kept for the career. A recruit's file can be opened before hiring.

Out of scope: the captain's file, which keeps its empty frame; portraits for the rival aces on the
Standing page; a picker for the captain's own photo; portraits from mods; notes or photos that
change with the career; German and Japanese notes (#615).

The content comes from a grilling session on #485. #485 was re-verified still open against the
tracker (state open, no comments) and against the code (`CareerCrewSpread.ComposeSheet` draws the
PHOTO word and bare rules, and no commit names the issue).

## Milestone goal

- Every file but the captain's shows three notes, and a photo once the photos are in the repo.
- A hand keeps the same photo and notes from the offer through hire, save, reload and capture.
- A press on a recruit's name opens the file, with HIRE on it.
- A career saved before this plan gets its files on loading.

**Nothing a player decides or a sortie flies depends on a file.** It is flavour, and no existing
dice draw moves.

## Decisions (2026-12-26)

| # | Question | Decision |
|---|---|---|
| 1 | What are the portraits? | **Generated sepia photographs of invented 1930s people**, picked by the user. No original game art and no real person. |
| 2 | Who gets a file? | **Pilots, ground crew, recruits on offer and captives.** The captain's file stays as it is. |
| 3 | What voice? | **Clipped file notes with no he or she**, so no text needs a pronoun placeholder. |
| 4 | How is a biography built? | **Three drawn notes**: where from, what before, what they are like. The third follows a trait the hand holds. |
| 5 | How many photos? | **96**: 24 each of men and women pilots in flying gear, and men and women ground crew in work clothes. A photo repeats among the hands on show only when its group has run out. A photo that shows a trade goes to that job alone. |
| 6 | How does a recruit show it? | **The same file, laid as paper over the logbook**, with HIRE on it. The list keeps its own HIRE. |
| 7 | Does a file change? | **No.** The record lines below the skills already tell the rest. |
| 8 | Who makes the photos? | **A style test of about 4 first**, for the user to judge. The user's service makes images only on its website, so the generator is a **local model**, Z-Image Turbo. |
| 9 | How does a file persist? | **The draw is saved**, not redrawn, because a longer list would otherwise change every pick. Fields are optional on read, so the save version stays. |
| 10 | Which photo for which name? | **Each first name is marked man, woman or either.** A captive or ace has only a nickname and surname, and draws either. |
| 11 | How is the tone checked? | **About 20 sample notes first**, for the user to judge before the rest is written (#634 is open on career texts that sound machine-written). |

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
  location the report came from. This plan touches no world code, so its regression surface is the
  career units, the `career` and `menu-original` engine suites and the logbook captures instead.
- **Read the module's entry in `docs/architecture/<Namespace>.md` (found through the index in
  `docs/architecture.md`) before modifying it,** then the comments on the members you touch; dead
  ends are in the landing commits (`git log --grep=<ID>`), so search those before re-chasing one.

## Checklist

Statuses: ☐ open · ◐ in progress · ☑ done · ❌ closed/disproven. **Keep this in sync as items land.**

### Wave A, the file

1. ☑ A1: the note and photo pool, and the draw
2. ☑ A2: every hand is filed once, and the save keeps it

### Wave B, the page

3. ☑ B3: the notes and the photo on the personnel file
4. ☑ B4: a recruit's file, with HIRE on it

### Wave C, the texts

5. ◐ C5: the full set of notes, after the user has judged the samples

### Wave D, the photos

6. ☑ D6: the prompt list and the style test
7. ☑ D7: the generator for the batch
8. ◐ D8: the 96 photos, picked and committed

### Wave E, the close

9. ☐ E9: the user's look at the pages, and #485 closed

## Dependency and parallelism notes

A1 → A2 → B3 → B4 is a chain; B3 and B4 both edit `CareerCrewSpread.cs`. C5 needs A1's sample notes
judged. D6 needs only the user's verdict. D8 needs D6, D7 and B3. The game
side runs with no photo in the repo: a hand whose photo list is empty is filed without one and gets
it once the photos are there. No parallel worktrees.

---

# Wave A, the file

## A1 ☑ The note and photo pool, and the draw

**Landed.** `PersonnelFile` and `CrewFiles` in `CSVM/src/Session/Career/PersonnelFile.cs`, over
`CSVM/data/career_crew_files.json` with 23 sample notes, 30 towns, 10 outfits and every first name
marked. The photo lists are empty.

**Verified.** `CrewFilesTests`: the marks, the fit of every combination with the longest town and
outfit, the draw's purity, the photo's group and its sharing rule, and a stem no list holds.

**Goal.** Given a career seed and a hand (name, role, traits), a pure function returns the hand's
file: a photo not yet in use and three notes that fit the box.

**Evidence (confidence: traced).** `CareerDice.For(seed, stream, ...)` is pure in the seed, a stream
name and integers, and its `Range` takes the draw modulo the list's length
(`CSVM/src/Session/Career/CareerDice.cs`), so a longer list moves every later pick. A name is fixed
from the offer on (`CrewMember.Name` has no setter), while the id is -1 until the hand is enlisted
(`CrewMember.Id`). `CrewMember.GivenNames` holds 56 first names of men and women with nothing marking
which; a captive's and an ace's name is `'Nickname' Surname` (`Brig.cs`, `Captive.Name`). `ShipNames`
and `AceNames` are the pattern for a committed list read through `res://` and bound by the tests.
The box is 232 units wide and the caption type is 13, so with the logbook's glyph estimate of 0.48 a
line holds about 37 characters and five lines about 185.

**Original approach (kept for reference).** `CSVM/src/Session/Career/PersonnelFile.cs`: the record (photo stem or none, and the
list positions of the town, the outfit and the three notes, with the trait the third follows) and the
pool `CrewFiles` over `CSVM/data/career_crew_files.json`. The draw's dice are keyed on the hand's name
on a stream of its own, so an ace ransomed and taken again prefers the same photo. The data file holds
the marked first names, the towns, the outfits, the notes by kind, and the photo stems by group.

**Model recommendation.** Medium: one pure module with units.

**Verify.** Units: the same name and seed give the same file; every first name of
`CrewMember.GivenNames` is marked; a photo follows the mark and the role; no photo repeats while its
group has a free one; the third note's trait is one the hand holds; every combination of notes, towns
and outfits wraps within five lines.

**⚠ Traps.** Do not add a draw to `CrewMember.Roll` or `RecruitPool.Restock`: each earlier recruit
would reroll. Never key on `string.GetHashCode`. The lists are append-only once released, since a save
holds positions; a line may be reworded in place. A photo stem from a save, or from a co-op host's
save, becomes a file path, so it is used only when the pool lists it.

## A2 ☑ Every hand is filed once, and the save keeps it

**Landed.** `CareerState.FileHands` files the crew but the captain, the moored port's recruits and
the captives. `CareerFeature` calls it at its one save step and on opening a career, which covers every
way a hand comes on show, so the hub, the voyage and the spoils call nothing. A photo counts as in use
over every port's recruits, so a port returned to in the same week brings no double.

**Verified.** `CrewFilesTests`: a recruit's file through hire, save and reload, a captive's through
recruiting, and an older save filed on opening. The career and logbook units stay green.

**Goal.** Every hand on show has a file, and it is the same after a hire, a save, a reload and a
capture.

**Evidence (confidence: traced).** Hands come on show at a new career (`CareerState.New`), at a payday
restock (`CareerState.Payday`), on mooring (`CareerState.Travel`), on enlisting (`Hands.Enlist`, which
the event hires use), on capture (`Spoils.TakeCaptives`, `Spoils.Imprison`) and on loading a save.
Crew fields past the id, name and role are optional on read (`CareerStore.WriteCrew`). A port's
recruits are rerolled from the seed on load and only the hired slots are saved
(`CareerStore.ReadPort`), so a recruit's file needs a place of its own there. A captive is a record in
the `brig` array. A guest receives the host's save whole (`CareerFeature.Snapshot`), so files reach
guests with it.

**Original approach (kept for reference).** `CrewMember.File` and `Captive.File`, both null until filed. One step on the hub files
every unfiled hand on show: the crew but the captain, the moored port's candidates and the captives.
It is called at the points above and changes nothing for a hand already filed, except that one filed
before the photos existed gets its photo. `Captive.Recruit` hands the captive's file to the member, and
a captured turncoat keeps the one they had. The store writes one optional `file` object per hand.

**Model recommendation.** Medium: it touches the hub and the store.

**Verify.** Units: a recruit's file is unchanged by hire, save and reload; a captive's by recruiting;
a save without files loads with every hand filed and saves again unchanged; two hands on show never
share a photo while the group has a free one. The existing save round-trip units stay green.

**⚠ Traps.** Only the moored port's recruits are filed. Filing all twelve ports' would use up the
photos. A file is never drawn while a page is composed, because a co-op guest's draw could then
differ from the host's.

# Wave B, the page

## B3 ☑ The notes and the photo on the personnel file

**Landed.** `CareerCrewSpread.ComposeFile` writes the notes on five of the six rules and lays the
photo in its frame.

**Verified.** `OriginalLogbookTests`, and captures of a pilot's, a captive's and the last member's file.
The photo's drawing was captured with a throwaway picture that is not in the repo.

**Goal.** A member's and a captive's file shows the three notes on the ruled lines and the photo in
its box.

**Evidence (confidence: traced).** `CareerCrewSpread.ComposeSheet` draws both files. The box is 96 by
116, the rules stand 18 apart, and the skills below use all six stat rows, so the block cannot grow
downwards. Loose committed art draws from a `.png.bin` or `.jpg.bin` path
(`CareerLogbookChrome.Picture`, the chart's `career_map_chart.jpg.bin`), and a card turns its pictures
with it.

**Original approach (kept for reference).** The notes as one wrapped block at the rules' pitch, with a sixth rule so five lines of
writing each stand on one. The photo fills the box under its border; without one, and on the captain's
file, the box reads PHOTO as it does today.

**Model recommendation.** Medium.

**Verify.** `OriginalLogbookTests`: a pilot's, a mechanic's and a captive's file show their own notes,
and the captain's shows none. Captures of `career:crew-picked`, `crew-scrolled` and `crew-brig`.

**⚠ Traps.** The wrap is an estimate from a mean glyph width. The longest combination needs a capture,
not only the unit.

## B4 ☑ A recruit's file, with HIRE on it

**Landed.** A recruit's name is a row (`RecruitRowPrefix`) that opens the file with HIRE on it. The
cursor goes to HIRE and comes back to the name. A co-op guest may open the file and not hire.

**Verified.** `ARecruitsName_OpensTheirFile_WithHireOnIt` and the `career:crew-recruit` capture.

**Goal.** A press on a recruit's name lays their file over the list, with HIRE at the title's end.

**Evidence (confidence: traced).** Recruits have HIRE, trait and skill rows but none for the name
(`CareerCrewSpread.BuildRows`). A captive's file already shows someone not enlisted. The list's HIRE is
keyed by the candidate's place (`CareerCrewPage.HireRowPrefix`), and the page's pick is held by the
member's id, which a recruit does not have.

**Original approach (kept for reference).** A name row per recruit, a third kind of pick held by the member itself, and
`ComposeSheet` with the recruit's lines and HIRE's refusal in red. HIRE keeps its key, so the press and
its refusals stay `CareerCrewPage`'s. After a hire the file closes. Back and a click off close it.

**Model recommendation.** Medium.

**Verify.** `OriginalLogbookTests`: a press opens the file with the recruit's name, notes, skills and
HIRE; HIRE there hires; Back returns to the list; with no cash HIRE is grey and the refusal shows. A
new `career:crew-recruit` pose and its capture. The pad reaches the name, HIRE, traits and skills.

**⚠ Traps.** No sentence explains that a name can be pressed; labels, figures and refusals only.

# Wave C, the texts

## C5 ◐ The full set of notes, after the user has judged the samples

**Goal.** Enough notes that two hands rarely read alike, in a tone the user has accepted.

**Evidence (confidence: lead-only).** Decisions 3, 4 and 11. #634 lists the habits to avoid: a
tacked-on closing clause, a quip or moral at the end, "not X but Y", lists of three, one rhythm
throughout.

**Approach.** The user accepted the 23 samples. The full set holds 146 notes, and two hands on show share
one only once its list is used up. The user has yet to read the full set. The notes were written by
hand into the data file: where from (shared), what before (per role), what they are like (per trait,
and for hands with none). Towns lie in the career's own world and outfits are invented.

**Model recommendation.** High: it is prose the user will judge.

**Verify.** A1's length unit over the full set, and a printed sample of 30 whole files for the user.

**⚠ Traps.** Rewording is free, reordering is not, once a release has shipped the lists.

# Wave D, the photos

## D6 ☑ The prompt list and the style test

**Goal.** The user accepts one photo style from about 4 pictures.

**Evidence (confidence: lead-only).** Decisions 1, 5 and 8.

**Approach.** `CSVM/data/crew_photos/prompts.txt` holds one prompt per portrait, each naming age, build,
features, hair and clothing, over one shared style line and one of four settings. The look imitates the
original's briefing portraits in `rimage` (hard light, a body turned aside, one brown tone, scratched
prints), by description only: no original picture goes into the model. Two of each group are the test,
made with D7's script. The user accepted the look and asked for younger people, so pilots are
described as 21 to 42 and ground crew as 20 to 48.

**Model recommendation.** Medium.

**Verify.** The user's verdict on the four pictures at the box's size on the page.

**⚠ Traps.** Fast image models give similar faces for similar prompts, so the variety has to be in the
prompts. No prompt names or describes a real person. Judge the picture at 96 by 116 as well as at full
size.

## D7 ☑ The generator for the batch

**Goal.** One command makes the candidates for all 96 prompts and carries on where it stopped.

**Evidence (confidence: lead-only).** The user's service has no image generation in its API. The user's
PC has an RTX 5080 with 16 GB, and Z-Image Turbo is Apache 2.0.

**Approach.** `CSVM/data/crew_photos/crew_photos.py` runs stable-diffusion.cpp once per prompt. The tool
and the models stand in the git-ignored `tmp/crew-photos/` of the main checkout, which can be deleted
after D8. Candidates go to `.scratch/crew-photos/`, with a contact sheet per group.

**Model recommendation.** Medium.

**Verify.** The four style-test prompts give four candidates each and a sheet per group. A second run
makes nothing new.

**⚠ Traps.** A run competes with the test battery for the graphics card, so never run both at once.

## D8 ◐ The 96 photos, picked and committed

**Goal.** Every file shows a photo.

**Evidence (confidence: lead-only).** Decision 5. The box is 96 by 116 authored units, which a 4K
screen draws at about four times that.

**Approach.** All 96 photos are in, with the picks suggested to the user, who may still change any: a
new number in the picks file and another `--picks` run replaces that photo. The script's `--picks`
crops, tones and sizes the picks to 384 by 464 as `CSVM/data/crew_photos/<stem>.jpg.bin`, and the data
file lists their stems. The script's head names the generator and says the people are invented. Eleven
ground photos show a trade (doctor's coat, radio headphones, storekeeper), and the data file lists each
under its job.

**Model recommendation.** Medium.

**Verify.** A unit that every listed stem has its file and every group has 24; captures of the four
poses. The export's `data/*.bin` filter reaches every folder under `CSVM/data`, as it does for `logbook`.

**⚠ Traps.** Check the chosen model's licence on its own page before anything is committed. A photo
decoded while a page is moving can cost a frame, so see whether `OriginalLogbookScreen.WarmArt` has to
cover it.

# Wave E, the close

## E9 ☐ The user's look at the pages, and #485 closed

**Goal.** The user has accepted the pages, and the issue and this plan are closed.

**Evidence (confidence: traced).** `docs/career-mode.md` lists "portraits and biographies (#485)"
under roadmap phase 8.

**Approach.** Captures of a pilot's, a mechanic's, a recruit's and a captive's file for the user.
Then the landing, the roadmap line, the "Current status" pointer, the closing comment on #485 and this
file's deletion.

**Model recommendation.** Medium.

**Verify.** `.\scripts\Land.ps1` green.

**⚠ Traps.** Nothing is pushed or landed without the user's word.
