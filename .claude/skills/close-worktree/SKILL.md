---
name: close-worktree
description: Close out the current worktree — commit outstanding work, close its GitHub issue if eligible, merge main in and back out, then remove the worktree. Use when a worktree's work is finished and ready to land on main.
---

Streamlines the repeat closing procedure for a `.claude/worktrees/` branch: commit, gate on backlog
closure, sync with main both ways, land on main, clean up. Runs from **inside the worktree** — it
takes no arguments and refuses to run from the main checkout (`Z:/CSVM` itself has no worktree
branch to close).

Each step below runs in order and any abort stops the whole skill — do not skip ahead.

## 1. Commit outstanding work

`git status --short` in the worktree. If clean, skip to step 2.

Otherwise stage and commit everything as one commit:
- `git add -A`
- Compose a message: subject describing what landed, matching this repo's commit style
  (`git log --oneline -5` for the pattern); body only if there's a verification record or dead-end
  worth keeping. Multi-line message → `Write` it to a file and `git commit -F <file>` (per
  CLAUDE.md) — never a shell heredoc.
- End with a `Co-Authored-By:` trailer naming whichever agent/model is running this session.
- Commit to the worktree's own branch. Do not push.

Note the resulting commit hash for the final report.

## 2. Gate on backlog closure

Extract an item token from the worktree's branch name (case-insensitive, ignoring surrounding
prefixes like `worktree-` or trailing description words): a GitHub issue shape, digits directly
after `issue` or `gh` (`worktree-issue12-session-split` → `#12`, `gh7-utils-leaf` → `#7`).

**No token found** → this worktree isn't for a backlog item. Skip to step 3. A `BL-NNN` shape
(`worktree-bl394-ai-identity`) names a historical item that is already closed
(`git log --grep=BL-394`), so it also skips to step 3, and the report says so.

**Token found** → read the issue's thread with
`gh issue view N --comments` (`docs/agents/issue-tracker.md`), in particular its goal and its
*"how you'd know it worked"* line. Diff the worktree branch against `main`
(`git diff main...HEAD`) and judge, on the entry's own terms, whether that bar is actually met —
not just touched.

⚠ `main...HEAD` diffs from the merge base, which is this branch's own work only while main's history
is intact. A rewritten main (step 3) moves that base back to an old fork point, and the diff then
carries everything since, which is no basis for judging one item. If the diff is far larger than
this branch's own commits account for, run step 3's classification first and diff against the fork
point it identifies instead.

- **Not met** → state plainly which part of the entry's bar the diff doesn't satisfy (missing
  verification, partial fix, wrong symptom addressed, etc.), then **stop the entire skill here**.
  The step-1 commit stands; nothing merges; the worktree stays open for you to keep working in.
- **Met** → invoke the `close-backlog-item` skill for this #N now, inline, in this
  worktree. Let it make its doc/playtest edits and draft its closing commit message. Then commit
  those edits as their **own commit** (separate from step 1's), using `close-backlog-item`'s own
  subject convention: `Close #N: <what is now true>`, via
  `git commit -F <file>`. Run whatever verification `close-backlog-item`'s own step 6 calls for
  given what it touched. The `gh issue close` it drafted is **not** run here: the
  closing comment names a commit that is not on main yet, so it runs in step 5, after the merge.

Note this commit hash too, if made.

## 3. Check whether main has moved

⚠ **Run every git command in this step from inside the worktree, with no `-C` redirect.** A session
that entered through `EnterWorktree` is isolated to that worktree, and a hook refuses any git
command that redirects to the shared checkout (`git -C Z:/CSVM ...`) with "a worktree-isolated
session's git operations must target its own worktree". No redirect is needed anyway: `main` is a
shared ref, readable from any worktree of the same repository.

No fetch and no `merge-base --is-ancestor` against a remembered tip: just read the branch's own
divergence.

```
git log --oneline HEAD..main
```

Any output means main has moved since this branch diverged.

**No output (main hasn't moved)** → skip to step 4.

**Main has moved** → classify what moved before choosing the operation, because a rewritten history
and ordinary new work need opposite treatment.

### Is it new work, or a rewritten history?

A history rewrite (a trailer backfill, an author correction, any filter over old commits) leaves main
carrying the same content under new hashes. A branch still on the old lineage then reads as deeply
diverged from main when nearly all of that divergence is the same content counted twice. Merging in
that state replays every rewritten commit as though it were new work, folding a second copy of the
project's history under one merge commit.

Read both directions before deciding:

```
git log --oneline <worktree-branch>..main
git log --oneline main..<worktree-branch>
```

**A commit subject that appears in BOTH lists is the tell.** Confirm it on the trees, which a rewrite
leaves untouched:

```
git rev-parse <commit-on-your-side>^{tree} <same-subject-commit-on-main>^{tree}
```

Identical trees, with the same author and the same commit date, mean only the message changed: that
is a rewrite. Differing trees mean ordinary new work. A rewrite you cannot account for is worth
raising with the user before going further; either way, do not merge.

**Rewritten history** → replay only your own commits onto main's new tip instead of merging:

1. Find the fork point. Your own commits are the entries of `main..<worktree-branch>` whose subjects
   do NOT also appear in `<worktree-branch>..main`; everything else in that range is old-lineage.
   The fork point is the parent of the oldest of your own: `git log -1 --format=%H <oldest-own>^`.
2. Confirm the range holds your work and nothing else:
   `git log --oneline <fork-point>..<worktree-branch>`.
3. Pin main's tip by SHA rather than using the bare `main` ref, since other sessions land on main
   while this runs: `git rev-parse main`.
4. `git rebase --onto <pinned-main-sha> <fork-point> <worktree-branch>`

A rewrite leaves the fork point with a content-identical twin on main, so nothing moves under the
branch; what it picks up is only whatever is genuinely new on main since the fork. Conflicts here are
real conflicts against that new work, so `resolving-merge-conflicts` applies as it does for a merge.
The rebase rewrites this branch's own hashes, so record the new ones for the final report and treat
any verification recorded in an earlier commit message as describing a tree that no longer exists.

**Ordinary new work** → nothing to do by hand. Step 4's `Land.ps1` merges main in under the landing
queue; merging it here as well would only be tested against a main that moves again before landing.

## 4. Land through `Land.ps1`

`scripts/Land.ps1` does the merge of main into the branch, the complete battery on that tree, a
`Verification:` commit recording it, and the `--no-ff` merge into main, all in one process holding a
machine-wide mutex. Landings from other sessions queue behind it instead of each invalidating the
last one's battery (the merge cascade). ⚠ **Never merge this branch into main by hand around it**:
a landing outside the queue is what restarts the cascade.

Run it from the worktree, with `run_in_background`, and wait for it to exit (it prints which landing
it is queued behind while it waits):

```
<worktree-path>\scripts\Land.ps1 -Worktree <worktree-path> -Message "Merge <worktree-branch>: <one-line of what landed>"
```

Its git calls into the main checkout happen inside the script, so a worktree-isolated session needs
no `-C` redirect. A merged tree whose `CSVM/`, `CSVM.Tests/` and `analysis/goldens/` equal main's
(documentation and tooling changes) lands without the battery, and one that matches a green stamp
passes it at once. With other landings queued behind it, it runs `-Quick` instead and the last
landing in the queue runs the complete battery for all of them; an exit 1 then lists the earlier
`-Quick` landings as suspects too.

| Exit | Meaning | Next |
|---|---|---|
| 0 | landed | step 5 |
| 1 | battery FAIL, nothing landed | report the failures and **stop the skill**; a waiver landing (PROJECT_CONTEXT.md) is the user's call |
| 2 | refused before anything changed | read its reason (uncommitted changes, dirty main checkout, nothing to land) |
| 3 | battery DEFERRED | rerun later; report the landing as owed, never merge by hand |
| 4 | merging main in conflicted, merge aborted | `git merge main` in the worktree, resolve with `resolving-merge-conflicts`, commit, rerun `Land.ps1` |
| 5 | main moved outside the queue during the battery | rerun `Land.ps1` |
| 6 | the format gate failed | fix the StyleCop warnings or build error on the branch, commit, rerun `Land.ps1` |
| 7 | the content checks failed | fix the findings on the branch, commit, rerun `Land.ps1` |

A golden that moves on the merged tree is judged against main. If this branch moves it on purpose,
a commit on the branch names it on a `Goldens: <shot>, <shot>` line; add one before rerunning if none
does. A type or method that outgrew its size cap is declared the same way, on the `Size-Cap:` line that
`.\scripts\CheckSizeCaps.ps1 -Update` prints. On a conflict in `scripts/SizeCaps.txt` take either side and run
`-Update`.
After a step-3 rebase, the `Verification:` commit `Land.ps1` writes is the only record of what was
gated, since the rebased commits' own messages describe a tree that no longer exists.

## 5. Leave the worktree and clean up

Windows refuses to remove a directory a process is sitting in, so leave the worktree first. Call
`ExitWorktree` with `action: "keep"` (the branch is merged, but `"remove"` would skip the
`branch -d` check below):

- **It exits** → the session is in the main checkout. Plain git, no redirect:

  ```
  git worktree remove <worktree-path>
  git branch -d <worktree-branch>
  ```

- **It reports no active worktree session** → this session never entered through `EnterWorktree`,
  so it is not isolated, but it may still be standing inside the worktree it is about to delete.
  Change out of that directory first, then use the redirect:

  ```
  git -C Z:/CSVM worktree remove <worktree-path>
  git -C Z:/CSVM branch -d <worktree-branch>
  ```

`branch -d` (not `-D`) deliberately refuses if the branch isn't fully merged — treat that refusal
as a signal something upstream of this step went wrong, not something to force past. `worktree
remove` likewise refuses on uncommitted changes; there should be none left, and if there are,
something after step 1 was never committed — go back and fix that rather than forcing.

If step 2 closed a GitHub issue, post its close now that the closing commit is on main, with the
merge-back commit's hash added to the drafted comment. `gh issue close` has no `--comment-file`, so
post the record first, then close, then read the state back:
`gh issue comment N --body-file <the drafted comment>`, `gh issue close N`,
`gh issue view N --json state`.

## Report

One final message: what got committed in steps 1-2 (hashes + one-line subjects, or "nothing to
commit"), the #N outcome (closed / not applicable / aborted-with-reason), whether main had
moved and whether it was merged in or rebased onto (say which, and why, when it was a rewrite),
what verification ran, the merge-back commit, and confirmation the worktree and branch
are gone. If the skill stopped early (steps 2 or 3's abort paths), say so clearly and name exactly
what's left in the worktree for you to pick back up.
