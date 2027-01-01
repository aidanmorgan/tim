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
| Rules that find real faults | 30 untyped rules in `.oxlintrc.json`; the type-aware rules in `.oxlintrc.typed.json`, for the shipped files and for `tools/` except `tools/e2e` |
| One style | the explicit types and the one form for each thing |
| Files that other lanes were changing | `cat-014`, `cat-023a`, `cat-023b`, `cat-052`, `cat-052-lamp` and `playtest-player.ts`; with them go on `no-loop-func`, `no-promise-executor-return`, `no-shadow`, `promise/param-names`, `unicorn/consistent-existence-index-check`, `unicorn/no-array-callback-reference`, `unicorn/no-array-reverse` and `unicorn/no-array-sort` |

# Rules that stay off

| Rule | Reason |
|---|---|
| `typescript/promise-function-async` | It contradicts `require-await`: `skipWaiting: () => { tookOver++; return Promise.resolve(); }`. In shipped code it would also change when a caller goes on |

Two reasons given earlier were wrong, and both rules are on. `oxc/no-map-spread` does not contradict `prefer-object-spread`: an object written out in full passes both. `typescript/no-unnecessary-condition` had nine findings in `tools/`, and each had an ordinary repair.

The eight rules that wait for the files of other lanes have findings in those files only. The merge had brought one more, `promise/param-names` at `workshop-isolation.ts:37`; it is repaired.

# For the reviewer

`hasFailed(client)` in `workshop-client.ts` is there because a test `if (client.failure)` tells the compiler that the failure is an object of no known kind, which `only-throw-error` refuses. The failure is unknown and is thrown on as it came, which the rule's own option allows.

`tools/lint/active-rules.ts`, which `lint-canary.sh` starts, compares each settings file with the configuration that oxlint makes of it (`--print-config`). Every rule named must be in force at the level error, so a plugin that is missing from the list is found, and no override may switch a rule off or name other plugins. The only exception is the two complexity limits in tests. It cannot see a rule that somebody deletes from a settings file: nothing else names the rules, and a second list of them would have to be kept in step by hand.

`no-async-void` reads the syntax only. Every `+=` counts, so a lambda for an event of `Func<Task>` is refused too; the tree has none.

`tools/lint/lint-canary.sh` plants one fault for every rule in `.oxlintrc.typed.json`, each in a file of its own, and requires its report. A rule that is added there without a planted fault fails the check too.

`tsconfig.shipped.json` names its own libraries. The harnesses may sort with `toSorted`; the shipped code may not, because older browsers lack it, and the compiler refuses it there.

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

# Checks

- On the clean commit `68710fdd`, which holds main at `b1b121d7`: five new compiler logs with 0 warnings; `check.ts --built` passed; `CSharpStaticGateTests`, `NodeHarnessTests`, `CheckCommandTests` and `CommitHooksTests`: 224 passed, 0 failed, 0 skipped (140 in `CuriousContraptions.tests`, 84 in `E2eRunner.Tests`). Recorded as run `20270101T051117.9293740Z-0ea84222`. Logs: `/private/tmp/claude-501/s/627390078414/scratchpad/lint/logs-merge`, the tests' in its folder `tests`.
- The Node harnesses by themselves, on the merged tree before the commit: 338 passed, 0 failed, 0 skipped.
- Chrome, on a local publish of `da503e55`, before the merge: 5 of 5 checks passed. It was not repeated on the merged code.
