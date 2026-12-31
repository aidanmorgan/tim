---
id: SPEC-rope-creep
title: 'A rope over a pulley pulls nothing in by itself (ENGINE-ROPE-CREEP)'
type: 'bugfix'
created: '2026-12-30'
status: 'in-review'
baseline_revision: '8b58acd9ea1fbd05403b9f39f2ccff1d594e8d85'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-lengths.md'
---

# A rope over a pulley pulls nothing in by itself

## Goal

A Weight on the bench, roped over a pulley to an anchor, slid to the pulley during Run although nothing pulled it. A hanging Weight was lifted. Both stay where they are put.

## Cause

A rope had two measures. When it was laid, each leg was measured straight from socket to socket, and a pulley's socket is the mark on top of its wheel. During Run the solver measures the way: tangent, arc on the wheel, tangent. The way is longer, so the rope was laid too short, and its row drew the difference in at the push limit of 0.15 m/s until the way was as short as the rope or the Weight met the wheel.

By reading the history, both measures have stood side by side since 30 October 2026. Older builds were not run.

## Law

1. `RopeSections.Ways` is the one measure: the path of `RopeGeometry.EvaluateRoute`, leg by leg, with half of each arc for the leg on either side.
2. At the start of a Run a rope between two ends is never shorter than its way. `RopeSections.StartLengths` gives the compiled scene its lengths. The stored length does not change. A player who sets a rope shorter than its way sees a rope that is just tight.
3. A longer rope keeps its length and hangs loose. An unfinished rope holds nothing and keeps its lengths.
4. A rope between two fixed ends is no longer refused for being short. It moves nothing.

No rule asks for a part. The solver and its row are unchanged.

What goes: `WorkshopConnections.MeasureRope` and `Distance`; the check "An immovable rope exceeds its authored length" with its helper.

## Figures

Native runs of 30 s at 120 Hz, a 4 kg Weight. "Short" is the way less the straight measure.

| Layout | Short | Before | After |
| :--- | :--- | :--- | :--- |
| Bench, Weight 0.5 m right of the pulley, 1.3 m in front | 1.41 m | drawn to the wheel | still |
| Bench, 1 m right | 1.29 m | drawn to the wheel | still |
| Bench, 0.5 m left | 0.17 m | drawn about 0.2 m | still |
| Hanging at the wheel's side, low anchor | 0.25 m | lifted by that | still |

A Weight that is hung under the wheel's middle instead of its side is not lifted either, but swings about the side, as a pendulum does.

The 1.41 m is not the long way round: in the six layouts that were calculated the shorter side of the wheel is taken. With both ends on one side the rope does pass round the far side of the wheel. The page draws each leg straight to the mark on the wheel, so the picture does not show the way that is solved.

## The two rope lessons

`counterweight` and `pulley_depth` are the only lessons with ropes. Both are planned, in the old content form, which the game does not build, and nothing reads their `rope_length`. They were rebuilt by hand from their stored places with the parts of today; so this is evidence about the machines, not a run of the content.

| | Stored | Way | As written | Weight 0.2 m lower |
| :--- | :--- | :--- | :--- | :--- |
| `counterweight` | 9.812 m | 10.567 m | refused: the Weight starts in the pulley's rim | the load reaches the switch, tick 88 before, tick 90 with the way |
| `pulley_depth` | 10.284 m | 11.039 m | refused, the same | tick 88 before, tick 90 with the way |

The refusal is older than this repair and is recorded in [deferred work](deferred-work.md#pulley-lesson-weight-start). The content is unchanged.

## Tests

- `RopeSectionTests`: the way over one wheel and two, in both orders, with an end in front of the wheel, and of an unfinished rope.
- `RopeStartTests`: the bench and hanging layouts for a whole Run with a rope too short, as short as fits and loose; the control without a pulley; a longer rope lets the Weight fall by the difference; a heavy end lifts a light one by as much as it falls; a saved short rope loads, runs and keeps its stored length; ways outside the limits of a leg start.
- `RopeTests`: a rope between two fixed ends runs, also when it is set too short. This replaces the test of the refusal.

"Still" means within 2 cm, one unit of the page in the opening view.

## Not done

- The rule for edits, and so the length of a rope that a player completes or whose part is moved: stage 2 of [SPEC-play-lengths](spec-play-lengths.md#plan). Until then the page stores the straight measure for a leg to a pulley, and the start rule makes up for it.
- An eye in front of a wheel's axis: the way jumps there. It is [the next slice](deferred-work.md#rope-wheel-side), design first.
- The drawn rope does not follow the arc. The next slice draws it along the way that is solved.
- No proof in a browser before publication.

## Publication receipt, 30 December 2026

- **Published:** commit `90c442eb9a83e1ed01bb7726bb0d045bc149e59f`, together with [PLAY-MOVE-PULLEY](spec-play-move-pulley.md), Pages run 52715725748 success, build mark 639342189148196567. SnapshotApproval: not recorded.
- **Live playtest: PASS**, 30 December 2026, with a player's controls only: a rope over a Pulley that is slid, turned and lifted, a loose rope, hanging Weights for 30 s, old saves, the tool bar, every part in the list and five whole Runs. A Weight is no longer drawn up by itself. No page or console error. The last two parts, the Signal tool, the Fan and the large machines were played on `9a0efe33` (build mark 639342201955991073), which has the same game code.
