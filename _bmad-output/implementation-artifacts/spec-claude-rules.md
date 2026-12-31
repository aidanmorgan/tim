---
title: 'Short files in .claude/rules say how to write the code of each area'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '8d4b16c2'
review_tier: 'one informed review'
---

# Contract

Owner, 31 December 2026: "can we write .claude/rules entries to steer the code the way we want rather than just using skills as well?"

**Behaviour.** An agent that opens a file gets the short rules of its area: engine, interface, parts, tests or TypeScript. A rule with a full text elsewhere is a reminder with a link. `AGENTS.md` keeps what planners, reviewers and other tools need, and tells an agent that does not get these files to read them.

**The test.** `AgentRuleFilesTests` in `tools/E2eRunner.Tests`; no class for agent configuration existed. A rules file that Claude Code cannot read is left out without a message. The test reads the real files, requires one simple form of `paths`, a tracked file for each pattern, and a target for each local link and anchor. It judges no words, so decision 24ac (no tests of document text) stands.

**Decisions of the owner**, recorded as 24aw (drawing rate), 24ax (no TODO in TypeScript), 24ay (enums in tools) and 24az (no `async void`).

**Consequence to tell the owner.** 24aw also ends the fixed order "physics always updates faster than rendering" of 5 October, because 144 is more than 120 ticks. The owner did not say this; the record says so.

**Not here.** The files in the memory folder and in `~/.claude`. No tick or animation rate changes.

# Result for each line of MOVES.md

`MOVES.md` lists each instruction with its source. *Kept* means: the source stays the full rule and the rules file is the reminder. Lines are those of `AGENTS.md` at the baseline.

| File | Kept | Changed |
|---|---|---|
| engine | All other lines | `float` line: AGENTS 100 shortened. "No version number", "no alias, no fallback" and "second numeric repair" left out of the file: lint, or AGENTS 107 to 112 and `tests.md`, say them |
| parts | All other lines | Outline like the real object: written only in memory before, now in the visual design. Palette: AGENTS 145 deleted; the engineering contract (E6) keeps it and links the visual design |
| typescript | All other lines | "Only what C# cannot do" and "tests run the built output": AGENTS 139 to 143 is one entry. "No hand-written `.js`" and "no TODO" stand only in AGENTS |
| tests | All other lines | Fixed seeds left out: lint reports it. "Do not fit to the output" left out: the testing guidance says it. Added: static values that need Godot or the bundle are properties or `Lazy` |
| interface | All other lines | Tools at the top: AGENTS 11 shortened, the owner's words stay in the player experience. `async void` handlers replaced by `Startup = StartAsync()`; the full rule is in AGENTS. The kept machine follows 24au. Added: the drawing rate |

| Proposed cut in AGENTS.md | Result |
|---|---|
| 139 to 143 TypeScript | Done. The sentence about converting old `.js` is gone: no such file is tracked |
| 100 numbers and execution | Done. The pose ring is gone from it; types of integers and adapters, and "no legacy models or CPU fallback", stay |
| 11 connections | Done |
| 34 lesson deadlines | **Not done.** It is part of the owner's fidelity policy of 28 October |
| 145 palette | Done |

`AGENTS.md`: 33,537 bytes before, 33,314 after, with three new owner rules and the pointer to the rules files. The five files: 16,452 bytes; the drafts were 16,453.

# Contradictions of the plan

| Contradiction | Result |
|---|---|
| 1 Phones | Contract E6, player experience (aim), delivery workflow (stage 2) and the visual checklist now say desktop. The finger rules of player experience 10 stay: its scope paragraph defers them and the owner keeps the touch code. Mobile rows of the release checklist stay for that gate |
| 2 Pose ring | AGENTS 100 and contract E2 and E3 now name the tick ring |
| 3 Drawing rate | 24aw, in every current document that named a rate or the order |
| 4 Hand-written offsets | The worker document no longer claims there are none. `EventRingBuffer.cs` holds some too |
| 5 Solver passes | Kick added in the delivery workflow and `invest/engine.md` |
| 6 Connection tools | The player experience names the four slices that are built |
| 7, 8 Memory | Outside the repository; for the coordinator |
| 9 Anvil | AGENTS already says it |

Records keep their old words: `_bmad-output/planning-artifacts`, `docs/work-orders`, readiness audits, coordinator decision 40.

# Checks

- The test was red before the files existed (1 of 24 failed: no rules file), then green.
- `tools/E2eRunner.Tests`: `AgentRuleFilesTests`, `SelectionTests` and `BrowserDeferralTests`, 94 passed, 0 failed, 0 skipped.
- `tools/Coverage.Tests`: the four classes that read `docs/planning/invest`, 123 passed, 0 failed, 0 skipped.
- `npm run lint:check` passed. The commit hook builds everything and runs its own gate classes.
- The cadence code (`WorkshopCadenceSettings.Rejection`) admits 144 and demands no order between ticks, animation and drawing.
- No full round: no game code changed.
- The hook does not run the new class, so the delivery workflow now asks for it when a rules file changes.
- The numbers above are those of `7496922b`, before the repairs below. The passes after them are in the record of `tools/TestRound`.
- **Not proven:** that Claude Code loads each file for its paths, and for reviewer agents. The test uses its own reading of the patterns.

# Review

One informed review of `7496922b`: Fail, small repairs only. The rules files, the cuts in `AGENTS.md` and 24aw to 24az were confirmed.

| Finding | Repair |
|---|---|
| 1. The delivery workflow asked for a test after a moved heading, against "documents run no tests" | That half is deleted; a change to a rules file still runs `AgentRuleFilesTests` |
| 2. The delivery workflow still asked for mobile checks of each part | Deleted. The new search found the same in the requirements: a scope sentence stands at their top, and three places that asked for touch in every change are corrected. The rows for phones stay and wait |
| 3. Old copies in `_bmad-output/` could hide a renamed folder | Patterns are not matched against that folder; one more case shows it |
| 4. "Do not extend" the browser suites also hit the playing tool | `playtest*` in `tools/e2e` is excepted |
| 5. Is `PLAY-NEXT` built? | No: main has no "Next lesson" button, no reason for an unsolved Run and no tick in the list. The sentence was right and stays |
| 6. `ui/NumberPad.cs` draws words at 12 px, the rule says 13 | Not here: it changes the game and gets its own slice |
