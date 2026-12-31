---
title: 'A part that holds a strand can be edited (PLAY-MOVE-PULLEY)'
type: 'bugfix'
created: '2026-12-30'
status: 'in-review'
baseline_revision: '8b58acd9'
context:
  - '{project-root}/docs/testing-guidance.md'
  - '{project-root}/docs/design/player-experience.md'
---

# A part that holds a strand can be edited

**Aim.** The player moves, turns, sets or removes any part that a strand holds, and goes on building. The binding rule is [How long a strand is](../../docs/design/player-experience.md#length), rules 4 and 8.

**The fault.** On `c310faeb` a Pulley with a finished rope over it could not be moved or turned, nor could its fixed anchor be slid: "Something went wrong, and it was logged." The bench stood still until Back to building.

**Cause.** A rope kept the length of its old place. `PhysicsDeclarations.ValidateTensile` refused each leg between two fixed parts that was shorter than their straight distance, and it did so with an `ArgumentException`, which is a defect and no refusal. By the history of the code, without a run: the check is of 30 October 2026 (`d2862ebe`) and could be met since ropes run over guides, 5 November (`25b18d17`).

**A second fault.** The page said "it was logged", and the text stood only in the page's own journal. Neither the console nor the page log carried it.

## What changed

1. `RopeLengths.Follow` compares the ropes of the machine before and after an edit. It asks for no kind of edit and no kind of part. A rope with the same legs and the same way keeps its length. For every other rope there is one rule, whether its part moved, it got or lost a leg, or two ropes were joined: a leg whose rope was longer than its way, by more than 0.005 m, keeps its length; each other leg, a new one too, is as short as fits. Where the legs together are then shorter than the way, the rope is exactly as long as its way, and the status line says so in place of the words for the edit.
2. `SubmitUndoableConstruction` applies it, so each edit that the player can take back passes it once, and one Undo takes back the edit and the length. Loading, Undo and the start of a lesson change no length.
3. Each defect of the page or of a worker is written to the engine's error log with its whole text and its place. A browser shows it in the console. Refusals are not written there. The text holds the program's own messages and no data of the player.
4. No edit is refused because a leg became too short: a leg has at least 0.05 m, as at the start of a Run. A new rope between two points that are nearer than that is refused in words, as before.
5. Undo and Disconnect know a leg by its ends, because its length may be another one by now.
6. The measure itself, `RopeSections.Ways`, the end of the check in `ValidateTensile` and the rule for the start of a Run came with `fb8fb17d` and `abbf5950` of the rope lane ([SPEC-rope-creep](spec-rope-creep.md)). Both slices are published together.

## Tests

Through the page, with the real machine behind it (`ConnectedPartEditTests.cs`):

- Every part of seven ropes in eight ways: one leg, two legs, two Pulleys, two anchors, a movable part at both ends, an unfinished rope. The rope is as long as one that is laid there now, and Undo brings back both.
- Both ends of a wire, a belt and a signal cord in the same eight ways.
- A loose rope that gets a leg, loses one or is joined to another, each with a tight rope as control; a rope stored shorter than its way; the words for a rope that grew after a drag, a changed setting and a new leg.
- A loose rope, the mass of a Weight, the removal of each part of a rope, a step that does not fit, and a Run after the Pulley was moved.

The first of them failed before the repair with the text of the fault.

Twelve tests that cause a fault on purpose, and the start of the test engine, now expect its text in the engine's log. Two further tests had a hidden fault of their own: their save failed, because the parts of the test had numbers that the page had not given out. They passed all the same, since nobody saw the failure. They now save.

**Before the commit,** on `abbf5950` with this change: the affected classes, the guards and the static gates with fresh compiler logs, 2,006 tests, 0 failed, 0 skipped; the maintainability gate passed.

**After the first review.** One of 1,072 tests had failed once in the reviewer's run, its name lost. The same classes, now 1,084 tests, passed three times (0 failed, 0 skipped) at loads of 16 to 30, so the cause is not proven. The clocks of 5 s in `PalettePlacementTests` and `RopeTests` measure real time and can run out on a busy computer alone: whole tests there took up to 3.3 s. They are stall guards of 60 s now. Before the repair commit, the affected classes, the guards and the static gates with fresh compiler logs: 2,033 tests, 0 failed, 0 skipped; the maintainability gate passed.

## Not in this slice

- Buttons for a length and the sections at a knot. They belong to [PLAY-LENGTHS](spec-play-lengths.md). No button of today makes a rope loose; only a stored machine can hold one.
- The page has Undo and no Redo.

## Publication receipt, 30 December 2026

Published as `90c442eb`; live playtest PASS on 30 December 2026. The receipt is in [ENGINE-ROPE-CREEP](spec-rope-creep.md#publication-receipt-30-december-2026).
