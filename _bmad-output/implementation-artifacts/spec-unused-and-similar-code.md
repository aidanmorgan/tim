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

Three packages are never reported as unused: `typescript` and `knip`, because knip leaves them out itself, and `jscpd`, because the check always names it.

A tracked file that a `.gitignore` names is not checked, by this check or by the strict types check. A module that is imported whole and passed on (`import * as all`) counts as used with all its exports. knip also obeys a tag inside other text, in a comment directly before an export: `me@beta.example`, `@public-channel`, `@beta/name`. The search lets those pass, because they are ordinary text.

A `node --test` script in `package.json` makes `test-*.ts` and `test/**` count as started, and a `.mcp.json` can start files. A new package can switch on a part of knip that counts more files as started: with `vitest`, every `*.spec.ts`. That, an exception added to `knip.jsonc`, a script added to `package.json` that starts a file, and a starter added to an entry file are changes that a reviewer sees; nothing refuses them.

# Acceptance

| Row | Proof |
|---|---|
| The tree's own unused code is gone: six exports of the test tools, no shipped file | Commit 44275af2; `npm run -s lint:check` |
| Unused export, type, file and package; missing package and file; a sound project with a built `.js`, an absent generated file and a package that only the check starts; each finding with the line of the project's own file | `UnusedCodeTests.OnlyWhatIsUnusedOrMissingIsReportedWithItsLine` (8 cases) |
| A suppressions file or a second configuration does not switch it off | `UnusedCodeTests.AnotherFileInTheTreeDoesNotSwitchTheCheckOff` (2 cases) |
| A key of `package.json` that hides code is refused by its name | `UnusedCodeTests.AKeyOfPackageJsonThatHidesCodeIsRefusedByItsName` (3 cases) |
| A pattern that matches no file is a fault that names it | `UnusedCodeTests.APatternOfTheConfigurationThatMatchesNoFileIsAFault` (2 cases) |
| A tag that hides an export is refused in TypeScript, not in C#, and not in ordinary text; the check names the tag | `CSharpStaticGateTests.TheSuppressionSearchRefuses...` (8 new cases), `CheckCommandTests.ATagAndASwitchedOffRule...` (2 cases) |
| No TypeScript file | `UnusedCodeTests.AFolderWithoutTypeScriptIsAFault` |
| Its findings and faults in the check's output | `CheckCommandTests.AFindingIsReported...`, `AToolThatDidNotRunProperly...` |
| It is in the table, with the programs of the others | `CSharpStaticGateTests.TheCodeCheckOfACommit...` |
| A copy with other names is listed, in C# and TypeScript, before and after its commit; old similar code is not, also after a small edit | `SimilarCodeTests.ACopyWithOtherNames...` (2 cases) |
| No file to compare, or no `origin/main` | `SimilarCodeTests.WithoutCodeToCompare...` (2 cases) |

Time on this busy Mac, three alternating runs of each: the check 2.2 to 2.5 s, before this change 2.0 to 2.2 s. The list takes 0.7 s. After the repairs below, six runs of the check: 2.3 to 3.6 s.

# Review of 05c44e4a

One independent review, 1 January 2027: Fail, on ways to switch knip off from inside the tree. It confirmed the list of similar code, the lock file, the removals and the shared modules. The new cases were tried on the unrepaired code first: 8 of 16 in `UnusedCodeTests` failed, and the unrepaired search let the three tags pass.

| Finding | Repair |
|---|---|
| A `.knip-suppressions.json` or a `knip` key in `package.json` switches knip off | The file has no effect (`--no-suppressions`). The key is refused by its name. A second configuration file has no effect, because the check names its own; a case proves it |
| `@public`, `@beta` and `@alias` hide an unused export | Refused in TypeScript by `no-suppressions.sh`. `@internal` stays allowed: in knip 6.59.0 it acts only with `--production`, which the check does not use |
| A pattern of `knip.jsonc` that matches nothing was hidden | It is a fault that names the pattern |
| The Forward-Only Auditor's prompt did not name `npm run -s similar` | One instruction in `bmad-build-auto.toml`. Its check is `VerifyPolicy.cs` with `--bmad-check --route Auto` |
| Every package finding named line 1 | The copy keeps the lines of `package.json` |
| The packages that are never reported were not named | Named above |

Found in the same look through knip's options, and closed: the keys of `package.json` that make a file count as started (`main`, `module`, `browser`, `bin`, `exports`, `types`, `typings`, `typesVersions`, `publishConfig`), `workspaces`, and `peerDependencies` and `optionalDependencies`, whose packages knip does not report; and `.mts` and `.cts` files, which the copy left out. What stays open is under "What it does not see".

# Review of e437933a

Pass, with three low findings. Tests on that commit: 307 passed, 0 failed, 0 skipped. The new cases were run first: the three with ordinary text and the one on the message failed.

| Finding | Repair |
|---|---|
| The search refused a mail address, `@public-channel` and an import from `@beta/…` | They pass |
| The check's message for a tag spoke of a lint rule | It names the tag and says that it hides an unused export. The export's own name is not given, because the search reads single lines |
| Two ways to count as started were not named | Named above, with the tags inside other text |
