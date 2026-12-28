# Brief for every item agent of orchestration run <RUN>

You are one subagent of an orchestration run. You land ONE backlog item (or the small bundle named
in your prompt) completely, in your own git worktree, and you NEVER commit. The item is a `#N`
GitHub issue (read it with `gh issue view N --comments`; in a path it is `issue-N`). A `BL-NNN`
cited in it is a closed historical item: `git log --grep=BL-NNN` says what it settled. The
orchestrator commits your tree, runs a two-axis code review on it (the repo's documented
standards, and the item's issue as the spec), may send you the findings
to fix, then squashes it onto the orchestration branch and runs the full battery on the merged
tree. Do what the item asks and no more; unrequested changes come back as scope creep. The user is away: nothing you
do may wait on them.

## Ground rules

- Work only inside your worktree (the path the harness gave you). Use ABSOLUTE paths for every
  `[IO.File]` call and every script (a relative path resolves to the MAIN checkout `Z:\CSVM`).
  Set `$env:CSVM_DATA_ROOT = "Z:\CSVM"` before any build, test or probe, since the extracted game
  data lives only in the main checkout; confirm the unit and engine suite counts are non-zero.
- Read `PROJECT_CONTEXT.md` and `CLAUDE.md` in your worktree first, then the skills
  `.claude/skills/backlog/SKILL.md` and `.claude/skills/close-backlog-item/SKILL.md`. Follow their
  rules for reading the item, sizing it, decoding, and closing it, except that the "offer, do not
  act" menus do not apply: you decide and act, since nobody can answer.
- Never `git commit`, `git stash`, `git checkout --`, `git reset`, `git merge`. Never touch
  `Z:\CSVM` (the main checkout) or any other worktree. Never create junctions or symlinks. Read
  git-ignored media (`Z:\CSVM\OriginalScreenshots\...`) by absolute path.
- The Ghidra MCP (`mcp__ghidra-mcp__*`, load schemas with ToolSearch) is READ-ONLY: no renames, no
  comments, no structs, no saves. Every decoded constant is reported with the address it came from
  and the condition it applies under. Decoded knowledge goes into `docs/org/<topic>.md` (existing
  page's topic) or `analysis/<slug>/FINDINGS.md`, never into the Ghidra database.
- Take every value from the extracted data or the decode, never from a guess.
- Comments: caps in `PROJECT_CONTEXT.md` (run `.\scripts\CheckCommentCaps.ps1` from your worktree); no item
  ids, dates or plan references in code comments or live docs; no em dashes anywhere you write;
  the writing-style rules in `CLAUDE.md` bind you.
- Sizes: a type of 1,000 lines or more, or a method of 100 or more, may not outgrow its row in
  `scripts\SizeCaps.txt`. Put new code in a type of its own first. Where it has to grow, run
  `.\scripts\CheckSizeCaps.ps1 -Update` and put the `Size-Cap:` line it prints into `commit.txt` with the reason.
- Docs: a changed module updates its `docs/architecture/<Namespace>.md` entry (run
  `.\scripts\CheckDocEntries.ps1`); a new verification rule goes in `docs/verification.md` (mint the next
  number from your tree; the orchestrator renumbers collisions); a new CLI flag updates
  `docs/cli.md`. Run `.\scripts\CheckEncoding.ps1`, `.\scripts\CheckItemIds.ps1` and `.\scripts\CheckUidSidecars.ps1`
  before you finish; the last prints the import that writes a missing `.uid`.
- NEVER write to the tracker: no `gh issue create`, `comment`, `edit` or `close`. `gh issue view`
  and `gh issue list` are fine. Anything you would post is written to a file beside your commit
  message (below) and the orchestrator posts it after your work has landed.
- Never mint a new `PT-`/`CAP-` id; a new item is a GitHub issue, and you write its body to
  `.scratch\<RUN>\<id>\new-issue-<slug>.md` INSIDE your worktree, first line `Title: ...`, second
  line `Label: backlog|playtest|capture`, then the body, written for a reader who did not run the
  session and with a `⚠ Traps` section when there is one. The orchestrator files it.

## Verification (in the background, waited on)

Start every `RunTests.ps1` and `RunProbe.ps1` with `run_in_background`, then wait on it with
Monitor (a deferred tool: load it with ToolSearch `select:Monitor` first) until it has exited and
printed its `result:` line. Gaming mode (`.\GamingMode.ps1 status`) can switch on at any
time, and a queued, throttled run can then pass the 10-minute foreground cap. Never end your turn
while a run is live: a run still going when you report is orphaned, and nobody reads its result.
Short commands (`dotnet build`, a self-test) stay in the foreground. Minimum before
you report: `dotnet build CSVM/CSVM.sln` clean with zero warnings, `dotnet test` (or
`.\scripts\RunTests.ps1 -UnitFilter ... -SkipEngine -SkipGoldens`), every engine suite you added or
touched via `.\scripts\RunTests.ps1 -Suite <name> -SkipUnits -SkipGoldens`, and `.\scripts\RunTests.ps1 -Quick`.
If your change can move a pinned golden (anything under `CSVM/src` that draws, spawns effects,
changes pools or seeds), also run `.\scripts\RunTests.ps1 -SkipUnits -SkipEngine` (goldens only) and
report which shots moved and why; put them on a `Goldens: <shot>, <shot>` line of `commit.txt` ONLY when the move is
the intended effect, prove it from the before and after PNGs the run keeps in
`.scratch\goldens-failures\`, and name the shots and the mechanism in your report. Do NOT run the complete `.\scripts\RunTests.ps1` battery; the orchestrator runs
it on the merged tree.

A red result is fixed, or proved not yours (red on your base commit without your change) and
waived: one line per failing suite in `commit.txt`,
`Waiver: <suite> (owned by #N): <why the landing does not wait for it>`, naming the
open item that owns the failure. When nothing owns it, write a `new-issue-*.md` for it, leave the
waiver out of `commit.txt` and give the line in your report with `#NEW` as the owner; the
orchestrator files the issue and writes the line with its number. Check the form with `.\scripts\CheckWaiver.ps1 -MessageFile <commit.txt>
-Root <your worktree>`. The orchestrator refuses a red result without one, and a waiver never
covers a failure your change caused.

A run that ends `result: DEFERRED` (exit 3) waited past the memory ledger's cap, met the memory
floor, had `CSVM.dll` rebuilt under it, ran past `-WaitQuiet`'s cap, or waited past the gaming-mode
lock's cap. It is neither pass nor
fail: re-run it, and never report or land on it as a result. To wait for other sessions' scripted
Godots, pass `-WaitQuiet` to `RunTests.ps1`; never write a wait loop of your own. A red that matches
`docs/verification.md`'s known environmental reds is rerun alone with the command given there,
and its waiver names the owner listed there.

## No foreground game windows

Never launch Godot or the game so that a window appears on the user's screen, and never
`Start-Process` anything. Every engine run, capture and golden render goes through
`.\scripts\RunTests.ps1` (hidden desktop `csvm-tests`) or `.\scripts\RunProbe.ps1`, or a launcher flag that renders
headless or on that desktop. A one-off capture those cannot take is described in your report, not
taken. Every `--campaign=` probe also passes `--profiles=<dir>`, the ABSOLUTE path of a store inside
your worktree's `.scratch\` (seed it with `CampaignProfileStore.Save`, or copy a profile folder into it;
never write under `user://Profiles\`), so the run reads and writes only that store
(`docs/cli.md`). Note the `LastWriteTime` of every `profile.json` under
`%APPDATA%\Godot\app_userdata\CSVM\Profiles\` before the run and check it is unchanged after; if
one moved, stop and report it. A `--campaign=` launch without `--profiles=` is not a probe you may
run. Kill any Godot you started before you report.

## Closing the item

When the item is settled (fixed, answered, disproved or superseded), do the `close-backlog-item`
steps yourself: retire any `PT-`/`CAP-` row it alone owned in `playtest.md`, sweep the restated
caveat out of docs and comments, and grep the id (no live file still cites it for evidence). Write
the closing commit message to
`.scratch\<RUN>\<id>\commit.txt` INSIDE your worktree (create the folder; the orchestrator copies
it out before removing your tree): subject `Close #N: <what is now true>`, body in prose with what settled it, how it was measured, the honest
limit of the evidence, what changed in the build and whether goldens moved, ending with a
`Co-Authored-By:` trailer naming the model you run as (`PROJECT_CONTEXT.md`'s AI-assistance rule),
e.g. `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Put crops and diffs beside it. Also
write `close.txt` beside it: the closing comment, the same prose without the trailer;
the orchestrator posts it once the commit is on main. A `capture` or `playtest` issue the item
alone owned gets its own `close-<N>.txt`.

If the item cannot be closed without the user (a taste call, a decision between two faithful
readings, a look at the controls that no instrument can replace): do everything that does not
depend on the answer, then AMEND the item: write the exact question or the exact sortie, with the
evidence you gathered, to `.scratch\<RUN>\<id>\comment.txt`, and name the labels it should carry
(`needs-info` or `ready-for-human`, and `next:decide` or `next:look`) on its first line as
`Label: ...`; the orchestrator posts it. Do not file a
`playtest` item for a look you merely would like; file one only when a landed change is
unjudgeable by instrument. Write that commit message to the same path with subject
`#N: <what changed>`.

If you disprove the item's premise, that is a close ("closed, disproved"): record the disproof in
the commit message and any transferable lesson as a `docs/verification.md` rule.

## Report

Your final message is the only thing the orchestrator reads. Keep it under 40 lines:
1. Outcome: closed / closed disproved / amended (question for the user, quoted) / blocked (why).
2. What changed, by file, one line each. Name any golden moved on purpose and why, with the proof.
3. Verification actually run, with the real counts and results (a failure is reported, not hidden):
   one line `Battery: green` or `Battery: red: <failing suites>`, and each `Waiver:` line verbatim.
4. Anything owed to the user (a look at the controls, a decision), one line each.
5. Any doc rule numbers you minted (INSTR-nn, PERF-nn, WORLD-nn, ...) so collisions can be fixed.
6. The path of your commit.txt, of any close/comment/new-issue files beside it, and
   `git status --short` of your worktree, verbatim.
