---
title: 'The TypeScript that the player gets is checked with types'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '1a60888e'
review_tier: 'one informed review'
---

# Contract

Owner, 31 December 2026: "Can we also add checks to make sure that we are always using strict types". Part 1 is [spec-strict-types-guard.md](spec-strict-types-guard.md).

**Shipped TypeScript** (every `.ts` file outside `tools/`) compiles with `noUncheckedIndexedAccess`, `noPropertyAccessFromIndexSignature` and `exactOptionalPropertyTypes`. It has no `!`, neither behind a value nor in a declaration, and no promise whose failure nobody handles.

**All TypeScript except `tools/e2e` and the fixtures of `E2eRunner.Tests`** passes the eight type-aware rules against `any` and unchecked assertions. `.oxlintrc.typed.json` holds this boundary once, with the reasons.

**A value from outside** (a message, the browser's storage, JSON) is unknown until the code has looked at it. What does not fit is refused with a reason.

**The stage.** `tools/lint/check.ts` has two more steps, `tsc-shipped` and `oxlint-typed`. They need files that the builds write, so a commit runs them after its C# steps and GitHub runs `check.ts --built` after the C# gate. The quick form names them in `notRun`. Exit codes are those of the check: 1 for findings, 2 when a tool did not work or a generated file is missing.

**One compiler decides the options.** The pinned `tsc` does; `oxlint` runs without `--type-check`.

**Why a second `tsc` run.** The build's `tsconfig.runtime.json` also covers the harnesses in `tools/`, which do not meet the three options yet. So `tsconfig.shipped.json` holds them for the shipped files. When the harnesses meet them, the options move to the build's project and this run goes.

**Not here.** The three options for `tools/`, and `tools/e2e` (part 3).

# Acceptance

| Row | Proof |
|---|---|
| An option removed or overridden, a shipped file outside the project, a wrong signpost `tsconfig.json` | planted cases of `tools/lint/strict-types.ts`, on each run |
| `name!: type` is refused in shipped code | `tools/lint/tests/no-definite-assignment-ts-test.yml` |
| The stage ends with 0, 1, and 2 when generated files are missing; `--built` with `--commit` is refused | `CheckCommandTests` |
| The commit and GitHub run the stage after the builds | `CSharpStaticGateTests` (one check) |
| A start that breaks before the engine is asked for shows its reason | `workshop-bootstrap.test.ts`; failed before the repair |
| A Simulation message that fails ends the worker with its reason | `workshop-observation.test.ts`; failed before the repair |
| A stored entry that is no machine refuses the list and is named | `workshop-save-storage.test.ts` |

# What differs for the player

- A start that breaks early replaces the loading screen with its reason. Before, the loading screen stayed.
- A message that the Simulation fails on ends the worker with its reason. Before, the page heard nothing.
- A stored entry that is no machine gives a readable refusal instead of a raw error. An incomplete start marker in the session storage is ignored whole.
- A page without its silence notice is refused when the session starts, not when the silence comes.
- `isolationQualified` no longer reads the clock. Its number had no reader, and a clock that ran backwards would have refused a game that had started.
- The page needs `Promise.withResolvers`, which Chrome has since version 119.

No time limit was added. The two promises reach the failure message only through a rejection.

# Deleted and moved

- Deleted, because nothing reads them: `captureMode(id)` and `Client.captureMode` in `workshop-client.ts`, `isolationEvidence` and `navigationToUsableMilliseconds` in `workshop-isolation.ts`, and their stand-ins in the harnesses. The handshake's capture mode and its comparison stay.
- Moved: the two assertions that read `isolationEvidence()` in `workshop-isolation.test.ts` now ask `startupMilliseconds()` and `waitForQualification()`.

# Left as it is

Four calls with `void` in front of a promise. The default form of `no-floating-promises` admits them. They end a failure path or send a notice that may be lost: one in `workshop-isolation-worker.ts`, two in `workshop-bootstrap.ts`, one in `workshop-start.ts`.

# Run log

- First round of 15 classes: 575 passed, 1 failed, 0 skipped. `EventRingConsumerTests` refused a `DataView` in the Simulation's `worker.ts`, where the events' words had been a `BigUint64Array`. The worker has its `BigUint64Array` again; the test was not changed.
- After that repair, with five new compiler logs, the same 15 classes: 576 passed, 0 failed, 0 skipped.
- 15 more classes that read the page, the workers or the workflow: 452 passed, 0 failed, 0 skipped. 13 deferred browser tests were left out by the listed exception.
- `check.ts`, quick form: 2.9 s and 4.3 s on a shared machine. `check.ts --built`: 2.2 s.
- Chrome, on a local Release publish, with a new profile: ready in 6.9 s; no silence notice in 15 s left alone; Run and Reset; Save; reload from the cache in 3.3 s; the list of saves; Load brought the machine back. No console problem and no fault on the status line.
- The silence notice came 10.4 s after Chrome's debugger held the Simulation worker (`Debugger.pause`), went away when the worker went on, and a Run worked afterwards. No control of the player can make a worker silent. Everything else used the player's controls.
- The session had no Playwright connector, so the repository's own player (`tools/e2e/playtest-player.ts`) drove the installed Chrome.
