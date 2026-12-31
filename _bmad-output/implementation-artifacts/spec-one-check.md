---
title: 'One code check that cannot be skipped'
type: 'chore'
created: '2027-01-01'
status: 'in-review'
baseline_commit: '40dc36df'
review_tier: 'set by the coordinator'
---

# Contract

Owner decision 24ba, 31 December 2026. The rule is [One code check](../../_bmad/custom/bmad-loop-protocol.md#one-code-check).

**Behaviour.** `tools/lint/check.ts` runs every quick tool at once and prints one line of JSON. With `--commit <repository>`, which only the commit hook gives, the C# builds, the staged-test check and the gate tests follow. A finding ends with 1. A tool that is missing, crashes or writes something unreadable ends with 2. The complete output of each tool with a finding stays in a folder of that run alone.

**Callers.** The commit, merge and push hooks, `full-round.sh`, and GitHub before it builds.

**Agents.** A PreToolUse hook refuses the known ways round the hooks.

**Decided.**

- Merges and pushes run the quick tools only, not the C# builds.
- Without `--commit` the line says that the C# part did not run. The same when a quick tool found something, with that reason.
- The commit hook calls the check directly. Anvil's lint step did nothing more than `pnpm lint:check`, so `pnpm` goes too.
- `.claude/hooks/anvil-check.sh` keeps its own two calls. It checks one file with two tools and must be fast; the table's commands read the whole tree, so sharing it would need a second form of each entry.

# Ways round it that the agent hook does not see

An alias, a script, `sh -c`, `eval`, `GIT_CONFIG_*` variables, an included configuration file, `git config --edit`, a changed or deleted file in `.git/hooks/`, and plumbing such as `git commit-tree`. Git also runs no hook for a cherry-pick or a fast-forward. The push hook catches the commits made in these ways, unless the push is made in such a way too. GitHub catches both, but only the quick tools and the C# builds: the staged-test check and the gate tests run in the commit hook alone.

The hook reads words and not programs: every unquoted `git` starts a git command. So it also refuses some commands that skip nothing, such as an unquoted `echo git commit -n`, `rg git commit -n` or `git log git commit -n`, and any unquoted word `ANVIL_SKIP_HOOKS=…`, also as a search text. Quotes round the text let it through. In return, a quoted `"git"` or `"ANVIL_SKIP_HOOKS=1"` that is not the first word of its command is taken for text.

# Acceptance

| Row | Proof |
|---|---|
| Clean: one short line, no files left | `CheckCommandTests.ACleanTree...`, `ACleanCommit...` |
| A finding of each tool, with its place and its raw file; the other tools still run. A syntax error and a path with a space are findings | `AFindingIsReported...` (11 cases), `ACSharpFinding...` (4 cases) |
| Two tools with findings | `TwoToolsWithFindings...` |
| More findings than are printed | `ManyFindings...` |
| Missing tool; crash or unreadable output; empty test run | `AMissingTool...`, `AToolThatDidNotRunProperly...`, `AnEmptyRun...` |
| No option narrows it | `AnUnknownArgument...` |
| Two runs at once | `TwoRunsAtOnce...` |
| The C# part is reported as not run after a quick finding | `ACommitWithAQuickFinding...` |
| An unusable temporary folder | `ATemporaryFolder...` |
| A killed tool; an interrupted check ends its tools and leaves no file | `AToolThatDidNotRunProperly...` (`kill -9`), `AnInterruptedCheck...` |
| Commit and merge; the staged tree counts, not the working tree | `ACommitIsChecked...`, `AMergeWithoutConflicts...` |
| Conflicted merge, squash merge | `AMergeThatEndsWithACommitByHand...` |
| Cherry-pick then push; rebase then forced push | `ACherryPick...`, `ARebasedBranch...` |
| Several refs in one push, a deleted branch, one commit under two names | `EveryPushedRef...`, `ACommitPushedUnderTwoNames...` |
| A pushed commit without the check | `APushedCommitWithoutTheCheck...` |
| A lane without the hooks is told so, and Git goes on | `ABranchWithoutTheHooks...` |
| The installation overwrites no other hook, stops while `core.hooksPath` is set, and can be repeated | `TheInstallation...` (2) and the set-up of the class |
| Spellings that the agent hook refuses (46) and lets through (31) | `HookBypassTests` |
| The table and the exact calls of `dotnet`, as the programs receive them | `CSharpStaticGateTests.TheCodeCheckOfACommit...` |
| Every caller still calls it | `EveryCallerStillRunsTheOneCheck`, `GitHubRunsTheOneCheck...` |
| A full round shows the finding | `TestRoundTests.AFullRoundShowsWhatTheCodeCheckFound` |

Twelve of the text pins on `.githooks/pre-commit` moved into the test of the exact calls. The pin on Anvil's lint step became the pin on the check.

# Review of a0217a84

Two independent reviews, 1 January 2027. Both: Fail, on the first finding below. Neither found a lost check or a false clean result. Tests on that commit: 349 passed, 0 failed, 0 skipped, and 78 policy checks. The new tests were run against the unrepaired code first: 22 failed.

| Finding | Repair |
|---|---|
| High: a push of two refs at one commit was refused | Each commit is checked once |
| A pushed commit without the check ended in a stack trace | It is refused with the way out |
| The agent hook misread `$'…'`, the end of a here-document and `<<` in arithmetic, and missed git behind `env -u X`, `sudo -u me`, `xargs -I {}` and `rtk` | The shell's own rules for the first three. For the last, every unquoted `git` counts, and the list of leading programs is gone |
| An unusable temporary folder ended with 1 and a stack trace | 2, with JSON |
| A syntax error and a path with a space were reported as faults of the tool | Findings; the rule of the first is `parse-error` |
| The installation reported success with `core.hooksPath` set | It stops and names the command that removes the setting |
| An interrupted check left tools and files behind | It ends each tool with all that the tool started, and removes its folders. The quick tools' own temporary files are in one of them; those of `dotnet` are not, and stay when it is interrupted. Nothing can react to a `kill -9` of the check itself: its tools then run to their end, and its folders stay |
| A test could wait for ever | The wait has an end, and then the test fails |
| Two sentences claimed too much | Corrected |

# At landing

The coordinator installs the shared hooks as [tools/anvil/README.md](../../tools/anvil/README.md#install-and-verify) says. A lane that has not merged this is then told at each merge and push that nothing was checked. The installed `pre-commit` is the same file as before, so it stays.

No rule refuses a push to main without the hooks (coordinator, 1 January 2027): a commit that can be pushed there without force already holds main's hooks, and the guard test covers their removal.
