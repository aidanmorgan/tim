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
| Rules that find real faults | 29 untyped rules in `.oxlintrc.json`; the type-aware rules in `.oxlintrc.typed.json`, for the shipped files and for `tools/` except `tools/e2e` |
| One style | the explicit types and the one form for each thing |
| Files that other lanes were changing | `cat-014`, `cat-023a`, `cat-023b`, `cat-052`, `cat-052-lamp` and `playtest-player.ts`; with them go on `no-loop-func`, `no-promise-executor-return`, `no-shadow`, `promise/param-names`, `unicorn/consistent-existence-index-check`, `unicorn/no-array-callback-reference`, `unicorn/no-array-reverse` and `unicorn/no-array-sort` |

# Rules that stay off

| Rule | Reason |
|---|---|
| `oxc/no-map-spread` | It contradicts `prefer-object-spread`, which is on: `({ tool: result.tool, ...firstFindings(result) })` in `check-tools.ts` |
| `typescript/promise-function-async` | It contradicts `require-await`: `skipWaiting: () => { tookOver++; return Promise.resolve(); }`. In shipped code it would also change when a caller goes on |
| `typescript/no-unnecessary-condition`, in `tools/` only | The tools compile without `noUncheckedIndexedAccess`, so the types call an element present that may be absent, and the rule calls its check unnecessary |

# For the reviewer

`hasFailed(client)` in `workshop-client.ts` is there because a test `if (client.failure)` tells the compiler that the failure is an object of no known kind, which `only-throw-error` refuses. The failure is unknown and is thrown on as it came, which the rule's own option allows.

# What differs

- The names of three failures end in `Error`: `FileError`, `MemoryError`, `BootstrapError`. The browser's console and the detail that C# receives show them. The player's text does not.
- Some failures are now a `TypeError` with the same text.
- A reason that is empty now also ends the wait for the isolation worker as a failure. Before, it ended as a success. No caller gives an empty reason.
- In the playtest tool, a port that cannot be opened ends the start with its reason. Before, it waited for ever.
