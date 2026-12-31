---
title: 'Unused code is refused, similar code is listed'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '7230a43d'
review_tier: 'set by the coordinator'
---

# Contract

Owner, 31 December 2026: "add dead code detection into the linters as well", and jscpd. Both join the [one code check](../../_bmad/custom/bmad-loop-protocol.md#one-code-check)'s runner. New development packages: knip 6.59.0 and jscpd 5.5.0, installed without install scripts.

**Unused code (a gate).** `tools/lint/unused-code.ts` runs knip as one more tool of the check. It refuses unused files, exports, types and packages, and missing packages, programs and files. It runs in a temporary copy of the TypeScript, JSON and ignore files that `sourceFiles` names, the function that the strict types check uses. So it reads the staged content in the hook, and no build output. No TypeScript file at all is a fault.

**Similar code (a signal).** `npm run -s similar` lists the matches of jscpd where at least half of the lines of one side are new since the worktree left `origin/main`, the longest first, ten at most, all of them in the raw file. Names do not count; tests are left out. It ends with 0 with or without a match, and with 2 on a fault.

**Decided.**

- `knip.jsonc` names only what is started from outside the TypeScript. The programs that the check starts by name come from its table, so a new tool still needs one edit.
- The members of an enum are not reported: a closed set may have a member that no TypeScript names yet.
- The half rule: a small edit in old similar code is not a new copy. A match with less new code is not listed.

# What it does not see

An unused export of an entry file: knip cannot know which exports C# or the browser calls. Today `captureMode` (`workshop-client.ts`) has no caller, and `isolationEvidence` (`workshop-isolation.ts`) only a test. Both are with the coordinator.

# Acceptance

| Row | Proof |
|---|---|
| The tree's own unused code is gone: six exports of the test tools, no shipped file | Commit 44275af2; `npm run -s lint:check` |
| Unused export, type, file and package; missing package and file; a sound project with a built `.js`, an absent generated file and a package that only the check starts | `UnusedCodeTests.OnlyWhatIsUnusedOrMissingIsReported` (7 cases) |
| No TypeScript file | `UnusedCodeTests.AFolderWithoutTypeScriptIsAFault` |
| Its findings and faults in the check's output | `CheckCommandTests.AFindingIsReported...`, `AToolThatDidNotRunProperly...` |
| It is in the table, with the programs of the others | `CSharpStaticGateTests.TheCodeCheckOfACommit...` |
| A copy with other names is listed, in C# and TypeScript, before and after its commit; old similar code is not, also after a small edit | `SimilarCodeTests.ACopyWithOtherNames...` (2 cases) |
| No file to compare, or no `origin/main` | `SimilarCodeTests.WithoutCodeToCompare...` (2 cases) |

Time on this busy Mac, three alternating runs of each: the check 2.2 to 2.5 s, before this change 2.0 to 2.2 s. The list takes 0.7 s.
