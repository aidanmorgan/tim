---
title: 'The remaining lint rules are on'
type: 'chore'
created: '2027-01-01'
status: 'in-progress'
baseline_commit: 'ae9d340c'
review_tier: 'one informed review'
---

# Contract

Owner, 31 December 2026: "Don't plan rules, add them and ship them". A rule goes on in the commit that brings its findings to zero, without a suppression, a list of excused files, `any` or a cast that only silences.

| Commit | Rules |
|---|---|
| ast-grep, `05d9b3ca` | `no-async-void` also refuses an async lambda given to an event or an `Action` |
| Rules that find real faults | 30 untyped rules in `.oxlintrc.json`; the type-aware rules in `.oxlintrc.typed.json`, for the shipped files and for `tools/`; for `tools/e2e` since [its own repairs](#the-type-aware-rules-in-the-browser-suites) |
| One style, `6c296eba` | 7 rules, repaired by `oxlint --fix` alone; its message holds the command, which another lane can run on its own files |
| One style, `92088337` | `prefer-template`, `typescript/prefer-enum-initializers`, `typescript/no-inferrable-types`; repaired by a script, which cannot be run again elsewhere |
| One style, by hand | 17 rules: `typescript/method-signature-style`, `typescript/explicit-module-boundary-types`, `unicorn/switch-case-braces`, `import/first`, `unicorn/no-useless-undefined`, `unicorn/prefer-spread`, `func-names`, `unicorn/no-useless-spread`, `arrow-body-style`, `prefer-named-capture-group`, `unicorn/no-negated-condition`, `unicorn/prefer-ternary`, `unicorn/no-lonely-if`, `import/no-duplicates`, `no-duplicate-imports`, `unicorn/prefer-class-fields`, `unicorn/prefer-global-this`. Every other file is also repaired for the 12 rules in the next row |
| The last 20 rules, by hand | `cat-014`, `cat-023a`, `cat-023b`, `cat-052`, `cat-052-lamp` and `playtest-player.ts` were repaired last, because other lanes were changing them. With them went on, first, `no-loop-func`, `no-promise-executor-return`, `no-shadow`, `promise/param-names`, `unicorn/consistent-existence-index-check`, `unicorn/no-array-callback-reference`, `unicorn/no-array-reverse` and `unicorn/no-array-sort`; and of the style rules `typescript/explicit-function-return-type` (`allowExpressions`), `typescript/consistent-type-imports`, `typescript/no-import-type-side-effects`, `typescript/consistent-type-definitions`, `import/consistent-type-specifier-style`, `no-nested-ternary`, `unicorn/no-array-for-each`, `require-unicode-regexp`, `curly` (`multi-line`), `unicorn/import-style`, `unicorn/relative-url-style` (`always`) and `unicorn/prefer-at` |

# Rules that stay off

| Rule | Reason |
|---|---|
| `typescript/promise-function-async` | It contradicts `require-await`: `skipWaiting: () => { tookOver++; return Promise.resolve(); }`. In shipped code it would also change when a caller goes on |

Two reasons given earlier were wrong, and both rules are on. `oxc/no-map-spread` does not contradict `prefer-object-spread`: an object written out in full passes both. `typescript/no-unnecessary-condition` had nine findings in `tools/`, and each had an ordinary repair.

No rule waits any more, and no folder is left out of the type-aware rules except what the builds write.

The last 20 rules had findings in those six files only, checked beforehand with all 20 switched on in a scratch settings file. Two of them had findings elsewhere, repaired earlier. The merge had brought one of `promise/param-names`, at `workshop-isolation.ts:37`. `528e1907` had brought three of `no-shadow` in `tools/lint/strict-types.ts`, where a parameter `path` hid the new import of that name; the check after that commit had left out the eight earlier rules.

# For the reviewer

`hasFailed(client)` in `workshop-client.ts` is there because a test `if (client.failure)` tells the compiler that the failure is an object of no known kind, which `only-throw-error` refuses. The failure is unknown and is thrown on as it came, which the rule's own option allows.

`tools/lint/active-rules.ts`, which `lint-canary.sh` starts, compares each settings file with the configuration that oxlint makes of it (`--print-config`). Every rule named must be in force at the level error, so a plugin that is missing from the list is found, and no override may switch a rule off or name other plugins. The only exception is the two complexity limits in tests. It cannot see a rule that somebody deletes from a settings file: nothing else names the rules, and a second list of them would have to be kept in step by hand.

`no-async-void` reads the syntax only. Every `+=` counts, so a lambda for an event of `Func<Task>` is refused too; the tree has none.

`tools/lint/lint-canary.sh` plants one fault for every rule in `.oxlintrc.typed.json`, each in a file of its own, and requires its report. A rule that is added there without a planted fault fails the check too.

`tsconfig.shipped.json` names its own libraries. The harnesses may sort with `toSorted`; the shipped code may not, because older browsers lack it, and the compiler refuses it there.

`unicorn/relative-url-style` is set to `always`, because knip finds a script that is started by its address only when that reads `new URL('./x.js', import.meta.url)`.

`no-duplicate-imports` allows one import of types beside one of values from the same module: `import/consistent-type-specifier-style` asks for that form.

`tools/runtime/external-runtime.d.ts` declares a module with a pattern for its name, and TypeScript refuses a relative import in one. `tsconfig.runtime.json` therefore gives `worker-contracts.ts` a name of its own.

`lastOf` in `tools/e2e/last-of.ts` gives the last recorded row, and says so when there is none. Before, that failed on a property of `undefined`.

One C# guard is corrected for the style rules, `GuardOnlyTheEventRingMemoryViewsTheRingAndEveryAccessorIsAtomic` in `EventRingConsumerTests`. It lists every typed array that `workshop-client.ts` makes. `new Uint8Array(session)` was `session.slice()`, which the guard did not count, so its list has one entry more. That array is a copy of `session`, the 16 bytes of the session's start that `create` has itself copied from its argument `bootstrapBytes`. It cannot be the ring's memory: a typed array made from another typed array always gets memory of its own, and the page refuses an event ring that arrives before that point. The same guard holds the text of `postTo`, which now names its return type, `: void`. Nothing in it is loosened: every view, every access to `.buffer` and every use of `Atomics` is still compared with a complete list.

# Closed sets in the browser suites

The informed review of `8a60f638` found closed sets in `tools/e2e` that were unions of texts, which decision 24ay does not allow. They are enums now: in the driver `WorkshopLevel`, `ToolKind`, `HeldKey`, `PartMode`, `Precision` and `ConnectPanel`; beside them `TubePart`, `MouthEnd` and `Coordinate` in `tube-mouths.ts`, and the scenes of `cat-015a-sidekick`, `cat-037`, `cat-052` and `cat-052-lamp`. Every member keeps its old text, so names of tests, messages and pictures are unchanged. This command finds the unions of texts that are left:

`ast-grep run -l ts --kind union_type tools/e2e | rg "'"`

They are seven lines in `workshop-wire.ts` and `cat-020.test.ts`, and each names properties of a generated record for `Pick` or `Omit`. Those are keys of a type, no set of values. The callers need no search: `tsc -p tools/e2e` refuses a text where an enum is expected. Two things stay texts. IDs of saved parts, such as `powered_gate` in a saved construction, are compared with decoded data. `signalLampTarget` in `cat-037` gives an animation target, which is an ID like `LATCH_TARGET`, so its type is `string` in place of `'9' | '8'`.

`LiteralPlacementsAndLevelsAreDeclared` in `TimingDeclarationTests` looked for texts in the calls that place a part or choose a level. It now looks for the members of the driver's enums and reads their texts from the driver, so it compares the same names with the catalogue as before. It also fails when a call is given a text, when a member does not exist, and when it finds no placement or no level at all.

# The types of the browser suites

The one code check compiles `tools/e2e` too, after the builds, as the step `tsc-e2e`. Before, only two tests did, and those waited for the browser phase, so a type error in the playtest came out only when somebody played. `package.json` pins `playwright` (the owner approved the package). Installs start no scripts, so no browser is downloaded.

The suites and the playtest also run with that pinned package. Before, eight files loaded the Playwright of the Homebrew MCP by its path, so the types and the run could come from two versions (the review of `62174d1d`). Six of them read only Playwright's picture reader, which is part of `playwright-core`; it is pinned by name too, and the few types they need are in `playwright-pictures.d.ts`. The lint rule `no-second-playwright-ts` refuses a path to another installation, also a relative one.

Deleted: `TypeCheck.cs`, a second compiler (6.0.3) with its own type packages from the npx cache, that nothing but tests started, and `TypeCheckTests` with its two deferred tests. The step `tsc-e2e` covers the first, that every suite compiles. `TheCompilerRefusesAMemberThatPlaywrightDoesNotHave` covers the second, that the real compiler refuses a member that is not there; it runs in every round. Two tests in `TypeCheckBoundaryTests` go with that compiler; they refused when it was missing. 13 tests of the runner stay deferred.

A file elsewhere that only `tools/e2e` imports counts as checked now, so `strict-types.ts` needs no folder for each project any more.

`LiteralPlacementsAndLevelsAreDeclared` also refuses a suite that imports one of the two enums under another name, because it would find nothing to compare in that suite (the blind re-review of `ea4a1035`).

# The type-aware rules in the browser suites

The type-aware rules had 784 findings in `tools/e2e`, 574 of them `no-non-null-assertion`. All are repaired, and **the rules are on for every file of `tools/e2e`**. `.oxlintrc.typed.json` leaves out only `.wire` and `.enums`, which the builds write.

- A missing value now fails where it is read, with its name. `present` has moved from `tools/runtime` to `tools/present.ts`, for both folders, and takes the name of what is missing. `workshop-wire.ts` has the readers that the suites share (`savedConstruction`, `instanceAt`, `positionOf`, `workStore` and others) in place of a copy in each suite.
- `json-fields.ts` reads the element bundle and the puzzles and checks each field. The player's tool reads its parts, its lessons and the recognised text through it too. A shipped lesson without a title now stops the playtest at its start with the field's name; before, it had an empty name. Every shipped lesson has one.
- `member` decodes an enum field of a generated record, which the generator types as a plain number. That it takes only the table of its own enum is now a case in `run-reset-snapshot.test.ts`.
- A suite whose launch failed closes with `WorkshopDriver.closeAfterSuite(driver)`, which accepts that there is no driver. Every suite now closes that way, so the method of the same name on the driver itself is gone.
- `poseOf` reads one body's pose by its id, for `cat-014` and `cat-023b`. `stateWithCentre` has moved from `cat-062b` to `workshop-wire.ts` and replaces `cat-023b`'s own `bodyState`; the centre of mass is still compared.
- The first test of `cat-050-joined` could not pass before: it read `parts`, `difficulty` and `properties`, which `content/puzzles.json` no longer has. It now reads the present format and asserts the same facts. The cast had hidden that from the compiler.

`noUncheckedIndexedAccess` is not part of this. It has 361 errors in 40 files of `tools/e2e`, mostly arithmetic on vectors and samples taken by index.

Both reviews of `ae889124` passed (1 January 2027). The commit after it repairs the layout of two C# lines and adds two entries to the deferred work: [the exporter's crash](deferred-work.md#godot-exporter-crash) and [the row count of `arch-9a-catalogue`](deferred-work.md#arch-9a-row-count).

# The merge of `f9a543e9`

The repaired behaviour stands in each function that both sides had changed: the first failure shown stays, a damaged save is one row that cannot be opened and can be deleted, `Promise.withResolvers` is gone from the shipped code, and the cases for the silence notice, the start marker and the unknown page run.

# What differs

- The names of three failures end in `Error`: `FileError`, `MemoryError`, `BootstrapError`. The browser's console and the detail that C# receives show them. The player's text does not. A search of all `.cs`, `.ts`, `.html`, `.sh` and `.md` files for `FileFailure`, `MemoryFailure` and `BootstrapFailure` finds no comparison with an old name: C# has an enum `FileFailure` of its own, in `tools/E2eRunner`, for the results of test files, and one older record mentions the class. The harnesses decide with `instanceof` on the new classes.
- Some failures are now a `TypeError` with the same text. Only `scriptFailure` in `workshop-isolation.ts` looks for that kind, and only at what the browser's own `register` and `update` refuse.
- `pendingCleanup` in `workshop-isolation.ts` now always refuses. Before, an empty reason would have ended the wait as a success. No caller can send one while a wait is open, so nothing changes. `stopIsolation` is its only caller, and these call that:
  - the page's two listeners for failures, which go on only with an `Error` in hand;
  - `changedController`, with an `Error` that it makes;
  - `prepareIsolation`, with what its own code or the browser threw: an `Error` or a `DOMException`;
  - the end of the page's start, and `create`, `fail` and `activate` in `workshop-client.ts`: these run only after the preparation has ended, when no wait is open, or stop at `requireIsolation`, which throws an `Error`.
- The code check names the settings file to oxlint (`-c .oxlintrc.json`). Without it, a settings file in a subfolder takes over for that folder and can switch a rule off, which `active-rules.ts` would not see. The tree has no such file.
- In the event ring's stress test, a thread with an unknown role now stops at the check of its data, with an uncaught error. Before, it sent the error as a message. The test fails either way.
- In the playtest tool, a port that cannot be opened ends the start with its reason. Before, it waited for ever.

The style rules change no behaviour. The compiled scripts of the shipped files, compared with those of `79bf418b`, differ in these points and in layout only. The enums of the wire schema are still written out as numbers, and no script imports anything new.

- All scripts: `length > 0` for `length !== 0` or a bare `length`, and templates for joined texts.
- `event-ring-cursor.js`: capitals in hexadecimal numbers, three fields with their first values in place of a constructor, and one `for` loop in place of `forEach`.
- `workshop-bootstrap.js`: two caught values are named `error`; the start function has a name, `startGame`; the choice between two notices has a line of its own; `append` for `appendChild`; a list spread in place of `concat`; `/u` on one pattern.
- `workshop-client.js`: two imports stand at the top; the choice of the waiting state is a function, `waitingState`; `new Uint8Array(session)` for `session.slice()`; an empty function for one that returns `undefined`; `String.raw` for a doubled backslash.
- `workshop-isolation-worker.js`: `globalThis` for `self`, which is the same object in a worker; `null` for `undefined` when the browser's store has no answer, which the next line treats alike. The harness's stand-in now makes the worker's scope its global object, as a browser does.
- `workshop-isolation.js`: `./` before the worker's file name, which gives the same address.
- `workshop-start.js`: the build's pattern has a named group and `/u`.

# Checks

The logs are in `/private/tmp/claude-501/s/627390078414/scratchpad/lint`.

- Closing entry for `0a523e17`, the type-aware rules on for `tools/e2e`. Its review approved tree `7544cbbb`, the hook passed, and it was pushed to main on 2 January 2027 at 11:10.
  - GitHub: run `53240238893` on `0a523e17` succeeded, the build from 03:10:38 to 03:30:54 UTC and the deployment done at 03:31:13. The live page has the mark `639344574338965091`.
  - The live playtest, in full, on that mark: 28 of 28 checks, among them all 80 parts offered, all 15 lessons opened, three of them solved, and a saved machine that came back; about 60 frames a second. Report: `~/.claude/plans/tim-evidence/typed-lint-2027-01-02/report.md`.
  - A local bundle: `playtest.ts --smoke --bundle`, 5 of 5 checks, so `freePort` has run. The bundle was the Release publish in `lane-test-runner`. Report: `playtest-step2-bundle/report.md`, in the folder above this one.
  - 23 classes that read these files or the settings: 431 passed in `E2eRunner.Tests`, 201 in `CuriousContraptions.tests` and 330 in `CodeGate.Tests`, 0 failed, 0 skipped; 5 deferred browser tests are left out. `workshop-close-findings.test.js`: 8 passed, 0 skipped. TestRound did not record the run for reuse, because the commit was made while it ran; the content was the same tree throughout. `CSharpStaticGateTests` read the compiler logs of `logs-step1-1b39ec13`; no C# had changed since. Logs: `logs-step2-7544cbbb`, with the output of the planted finding in `planted-finding.log`.
- The type-aware rules on for `tools/e2e`, with the repairs of `cat-014`, `cat-023a` and `cat-023b`, on main at `1b39ec13`, before the commit:
  - `lint:check` and `check.ts --built` passed, with 0 findings. A planted `names.get('planted')!` in a new file of `tools/e2e` was refused by `check.ts --built` with `no-non-null-assertion`, its file and line; without that file the check passed again.
  - On the commit, results in the closing entry: the play-through of a local bundle with `playtest.ts --smoke --bundle`, which uses `freePort`, and the test classes that read these files or the settings.
  - Not run: the three suites and `cat-062b`. They were compiled and wait for the browser phase.
- The typed repairs of the player's tool, `cat-052` and `cat-052-lamp`, which are in the same commit, checked before the entry above:
  - Five new compiler logs with 0 warnings; `lint:check` and `check.ts --built` passed; `playtest-judgement.test.ts` and `run-reset-snapshot.test.ts`: 105 passed, 0 skipped. Logs: `logs-step1-1b39ec13`.
  - 41 classes, among them all that name a `.ts` or `.js` file: 634 passed in `E2eRunner.Tests` and 637 in `CuriousContraptions.tests`, 0 failed; 328 passed and 2 failed in `CodeGate.Tests`; 0 skipped; 13 deferred browser tests are left out. One test each failed in `CSharpStaticGateTests` and `WireSchemaGuards`, because `playtest.binlog` had been made with the command that main no longer uses. With a log made by main's command, both classes were run again in full: 218 passed, 0 failed.
  - The live page, which was `539f6b3a`: `playtest.ts --smoke --film "Pulley"`, 6 of 6 checks. The clip, which the changed `playtest-clip.ts` read, plays: 6.5 s, 345 frames. Report: `playtest-539f6b3a-clip/report.md`, in the folder above this one.
  - Not run: `cat-052` and `cat-052-lamp`, which were compiled and wait for the browser phase.
- The typed repairs of the browser suites, on main at `fb5a8f9c`, before their commit, which adds only this entry: five new compiler logs with 0 warnings; `lint:check` and `check.ts --built` passed; 41 classes, among them all that name a `.ts` or `.js` file: 598 passed in `E2eRunner.Tests` and 910 in `CuriousContraptions.tests`, 0 failed, 0 skipped; 13 deferred browser tests are left out. `workshop-close-findings.test.js`: 8 passed; `run-reset-snapshot.test.ts`: 27 passed. Logs: `logs-typed-e2e-2`. The repaired Chrome suites were compiled and not run: they wait for the browser phase.
- On the clean commit `6f01a9c9`, which changes only the rule `no-second-playwright-ts` and its cases: the hook and `lint:check` passed; `CSharpStaticGateTests` and `CheckCommandTests`: 141 and 57 passed, 0 failed, 0 skipped. Run `20270101T123456.8972140Z-0f0a8807`. Logs: `logs-playwright-rule`. The run before it, `20270101T123440.8224990Z-aa435e78`, failed: 11 tests of `CSharpStaticGateTests` refused to start because `CSHARP_STATIC_GATE_BINLOGS` was not set. The run that passed used the compiler logs of `73751ff4`; no C# lies between the two commits.
- On the clean commit `73751ff4`, the types of the browser suites: five new compiler logs with 0 warnings; `check.ts --built` passed, with `tsc-e2e` in it; 25 classes: 589 passed in `E2eRunner.Tests` and 362 in `CuriousContraptions.tests`, 0 failed, 0 skipped; 5 deferred browser tests are left out. Run `20270101T121145.2554470Z-17b51f56`. Logs: `logs-e2e-types-3`. `playtest.ts --smoke` on the live page: 5 of 5, in the installed Google Chrome; no browser was downloaded. Report: `playtest-73751ff4/report.md`.
- On the clean commit `48d5491f`, which holds main at `6342a2bb` (the asynchronous rules for C#): five new compiler logs with 0 warnings; `check.ts --built` passed; `CSharpStaticGateTests`, `EventRingConsumerTests` and `ElementIsolationTests`: 263 passed, 0 failed, 0 skipped. Run `20270101T081359.3834480Z-0da14347`. Logs: `logs-style-merge-2`. The results below stand for it: between `528e1907` and `48d5491f` no `.ts` or `.json` file changed. The merge did change C#, `.editorconfig`, `Directory.Build.props` and `Directory.Build.targets`, and `WorkshopWireBuildTests` and `TypeCheckBoundaryTests` build with copies of some of these. Main's own runs cover that part: 910 and 378 passed on `6342a2bb`, and the Chrome start on `7b909676`, after which only texts and the ring guard changed.
- On the clean commit `528e1907`, the style rules on main at `79bf418b`. Logs: `logs-style-final`.
  - Five new compiler logs with 0 warnings; `check.ts --built` passed; `CSharpStaticGateTests`, `NodeHarnessTests`, `CheckCommandTests` and `CommitHooksTests`: 225 passed, 0 failed, 0 skipped. Run `20270101T070532.7125300Z-4f828ab9`.
  - The other 34 classes in files that name a `.ts` or `.js` file: 1062 passed, 1 failed, 0 skipped; 15 deferred browser tests are left out. Run `20270101T073054.8146340Z-8a49cf04`. The one failure is the ring guard. This branch needed the two corrections above; the guard's stale name `animationControl` came from main, where `6342a2bb` repairs it. The array's entry is in `3764ebbe`, before the merge of that commit; the text of `postTo` is in `48d5491f`, after it, because the first failure had hidden it.
  - The Node harnesses: 338 passed, 0 failed, 0 skipped.
  - Chrome, on a local publish: 28 of 28 checks of `playtest.ts`, and the refused start. `BundleElements --check-pack` passed on the same publish.
- On the clean commit `cff4db9b`, which holds main at `e83b7724` (the Conveyor's dimensions): five new compiler logs with 0 warnings; `check.ts --built` passed; `CSharpStaticGateTests`, `NodeHarnessTests`, `CheckCommandTests` and `CommitHooksTests`: 225 passed, 0 failed, 0 skipped (141 in `CuriousContraptions.tests`, 84 in `E2eRunner.Tests`). Recorded as run `20270101T060738.2217720Z-852e5fd5`. Logs: `logs-conveyor`. The same classes had passed on `b49d1ed0`, before that merge (`logs-repairs`); they were repeated because `CSharpStaticGateTests` reads every C# source. The new C# has no finding of `no-async-void`.
- On the clean commit `b49d1ed0`, which holds main at `52f10d87`:
  - The Node harnesses by themselves: 338 passed, 0 failed, 0 skipped. Log: `logs-repairs/harnesses.tap`.
  - Chrome, on a local publish, the whole of `playtest.ts`: 28 of 28 checks passed, among them the first start, Run and Reset, Save, reload and Load, and the saved machine on a second visit. Report: `logs-repairs/playtest/report.md`.
  - Chrome, on the same publish, a refused start: without the list of file sizes the page gave the reason and offered Reload, and the reload started the game. Log: `logs-repairs/refused.log`.
- The harnesses and Chrome were not repeated on `cff4db9b`: that merge changed no TypeScript, page, wire schema or harness file. Its own C# was tested in its own slice.
- The guard of the lint settings, in copies of the real settings (`faults`), through `lint-canary.sh`: unchanged, it passes. Without the plugin `promise`, it names the 11 rules of that plugin as not in force. With `no-alert` switched off, it names that rule. With `typescript/no-deprecated` switched off for `tools/**`, it names the rule and the folder.
