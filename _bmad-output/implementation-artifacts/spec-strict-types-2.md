---
title: 'The TypeScript that the player gets is checked with types'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '1a60888e'
review_tier: 'one blind and one informed review'
---

# Contract

Owner, 31 December 2026: "Can we also add checks to make sure that we are always using strict types". Part 1 is [spec-strict-types-guard.md](spec-strict-types-guard.md).

**Shipped TypeScript** (every `.ts` file outside `tools/`) compiles with `noUncheckedIndexedAccess`, `noPropertyAccessFromIndexSignature` and `exactOptionalPropertyTypes`. It has no `!`, neither behind a value nor in a declaration, and no promise whose failure nobody handles.

**All TypeScript except `tools/e2e` and the fixtures of `E2eRunner.Tests`** passes the eight type-aware rules against `any` and unchecked assertions. `.oxlintrc.typed.json` holds this boundary once, with the reasons.

**A value from outside** (a message, the browser's storage, JSON) is unknown until the code has looked at it. What does not fit is refused with a reason. A damaged save is the exception: it is left out of the list, counted and deletable, as [the design](../../docs/design/player-experience.md#kept) says.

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
| A typed rule that is deleted from `.oxlintrc.typed.json`, or stops running, fails the quick check | one planted fault for each of the 13 rules in `tools/lint/lint-canary.sh` |
| A start that breaks before the engine is asked for shows its reason | `workshop-bootstrap.test.ts`; failed before the repair |
| The first failure of a start stays on the page: `godot.js` missing, `godot.js` with a syntax error, and a game file that does not fit during the start | `workshop-bootstrap.test.ts`, three cases; failed before the repair |
| A Simulation message that fails ends the worker with its reason | `workshop-observation.test.ts`; failed before the repair |
| A damaged stored entry is handed on without bytes, so the game counts it among the saves that cannot be opened and the player can delete it; the others stay ([the machine is kept](../../docs/design/player-experience.md#kept), item 5, decision 24au) | `workshop-save-storage.test.ts`, two cases (no machine, no usable time); failed before the repair |
| A page without the silence notice refuses the session when it starts, and names what is missing | `workshop-client-lifecycle.test.ts` |
| A start marker with a part missing is ignored whole, so the planned reload is still there | `workshop-isolation.test.ts` |
| A file whose page cannot be found is served all the same, and no rejection goes unseen | `isolation-worker.test.ts`; failed before the repair |
| Shipped code does not use `Promise.withResolvers` | `tsconfig.runtime.json` no longer names that library, so the compiler refuses it |

# What differs for the player

- A start that breaks early replaces the loading screen with its reason. Before, the loading screen stayed.
- A message that the Simulation fails on ends the worker with its reason. Before, the page heard nothing.
- A start that fails shows its first failure and keeps it. What breaks afterwards goes to the console only.
- A damaged stored entry no longer hides the other saves or stops Save. It counts as one save that cannot be opened, and can be deleted. An incomplete start marker in the session storage is ignored whole.
- A page without its silence notice is refused when the session starts, not when the silence comes.
- `isolationQualified` no longer reads the clock. Its number had no reader, and a clock that ran backwards would have refused a game that had started.

No time limit was added. The two promises reach the failure message only through a rejection.

# Deleted and moved

- Deleted, because nothing reads them: `captureMode(id)` and `Client.captureMode` in `workshop-client.ts`, `isolationEvidence` and `navigationToUsableMilliseconds` in `workshop-isolation.ts`, and their stand-ins in the harnesses. The handshake's capture mode and its comparison stay.
- Moved: the two assertions that read `isolationEvidence()` in `workshop-isolation.test.ts` now ask `startupMilliseconds()` and `waitForQualification()`.
- Renamed: `tools/lint/complexity-canary.sh` is `tools/lint/lint-canary.sh`, because it now holds the typed rules' planted faults too.
- Replaced: the case in `workshop-save-storage.test.ts` that expected one damaged entry to refuse the whole list. It fixed the wrong outcome.

# Left as it is

Four calls with `void` in front of a promise. The default form of `no-floating-promises` admits them. They end a failure path or send a notice that may be lost, and the review checked each. `announce` in `workshop-isolation-worker.ts` now catches its own error.

# Review

The blind review of `ae9d340c` found 1 to 4, the informed review 2, 5 and 6. All are repaired.

1. A later failure overwrote the reason that the start script had shown. The start script's `recover` now keeps the first one, for both callers.
2. One damaged save hid all others, stopped Save and could not be deleted.
3. `Promise.withResolvers` left older browsers at the loading screen for ever. The ordinary constructor takes its place.
4. Two behaviours had no case: the missing silence notice and the incomplete start marker.
5. Two sentences of the loop protocol were out of date.
6. Nothing noticed when a typed rule was deleted.

The blind re-check of `f9a543e9` passed with one low finding: the note of `no-definite-assignment-ts` still advised `Promise.withResolvers()`. It now shows the ordinary constructor.

# Repair after the publication

`b1b121d7` is on main, but GitHub did not deploy it (run 53090557887): the export packed `tsconfig.json` and `tsconfig.shipped.json`, and the publish check refuses a pack with files that are not the game's. No check before the push had shown it.

- `export_presets.cfg`: every preset leaves out `tsconfig*.json`.
- `CSharpStaticGateTests.NoExportPacksTheSettingsFilesOfTheRepository`: every `.json` file in the repository's own folder must be left out by every preset. The commit hook runs this class, so the next such file stops at its commit.

# Run log

- First round of 15 classes: 575 passed, 1 failed, 0 skipped. `EventRingConsumerTests` refused a `DataView` in the Simulation's `worker.ts`, where the events' words had been a `BigUint64Array`. The worker has its `BigUint64Array` again; the test was not changed.
- After that repair, with five new compiler logs, the same 15 classes: 576 passed, 0 failed, 0 skipped.
- 15 more classes that read the page, the workers or the workflow: 452 passed, 0 failed, 0 skipped. 13 deferred browser tests were left out by the listed exception.
- `check.ts`, quick form: 2.9 s and 4.3 s on a shared machine. `check.ts --built`: 2.2 s.
- Chrome, on a local Release publish, with a new profile: ready in 6.9 s; no silence notice in 15 s left alone; Run and Reset; Save; reload from the cache in 3.3 s; the list of saves; Load brought the machine back. No console problem and no fault on the status line.
- The silence notice came 10.4 s after Chrome's debugger held the Simulation worker (`Debugger.pause`), went away when the worker went on, and a Run worked afterwards. No control of the player can make a worker silent. Everything else used the player's controls.
- After the repairs, from the clean commit `f9a543e9` with five new compiler logs: the same 30 classes, 1028 passed, 0 failed, 0 skipped (812 in `CuriousContraptions.tests`, 216 in `E2eRunner.Tests`; 13 deferred browser tests left out by the listed exception). Recorded as run `20270101T043505.0471060Z-1ecdb2dd`. Logs: `/var/folders/bg/f_3jxb251pnfck7qpwb9xmxc0000gn/T/test-round-kcyCcb`; compiler logs: `/private/tmp/claude-501/s/627390078414/scratchpad/strict2.l7Xvac/logs3`.
- The classes were not repeated for the later change of a rule's note and of this record: the note is only the text that a finding shows, and cannot change a result. The rule's own cases and the commit hook ran on it.
- `check.ts` after the repairs: 3.5 s quick, with the typed planted faults in it, and 1.7 s with `--built`.
- After the repairs, Chrome again, on a new local Release publish with new profiles. First load: ready in 7.1 s; Run and Reset. Save, then one damaged entry put into the browser's storage by a script, because no control makes one: the list showed the good save and "1 save cannot be opened in this version of the game", its Delete took only that entry, and a Save after it was listed beside the first. No console problem and no fault.
- From a copy of that publish without `godot.js`: the page said that the game has just been updated, to wait a minute and reload, and "(godot.js could not be loaded.)", with Reload offered. "Engine is not defined" did not appear.
- The session had no Playwright connector, so the repository's own player (`tools/e2e/playtest-player.ts`) drove the installed Chrome.
