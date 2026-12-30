# Run log: PLAY-KEEP

Append-only. Nobody reads it fully; a prompt cites the entry it needs.

## Entry 1 — built and played in Chrome (31 December 2026, implementation owner)

Code: `0cb79a4c`, `a881cca6` and `3b857a4e`, from main `634e90b7`. The contract is [PLAY-KEEP](../spec-play-clear.md#play-keep).

| Row | Native test (`KeepingTests`) | Chrome, Release build of `3b857a4e`, mouse and keyboard |
| :--- | :--- | :--- |
| M1 | `AReloadBringsBackTheMachineAsItWasBuilt` | Reload and a new window: 0.000 % of the bench differs (empty bench: 5.6 %); Run gives the same picture after 5 s |
| M2 | `EachLevelKeepsItsOwnMachine` | Two lessons and the Free workshop, each as it was left, also after a reload |
| M3 | `StartAgainPutsTheLevelBackAndUndoBringsTheMachine` | Start again, Undo, and a reload after either |
| M4 | `ASlowBrowserKeepsTheLastOfManyChanges` | none |
| M5 | `ALevelOpensWhateverTheBrowserKeeps`, `EachTimeTheBrowserStopsKeepingIsToldOnce` | Storage that refuses, never answers, or throws: the page opens; the sentence was read for the one that refuses |
| M6 | in the M1 test | Reload during a Run: the machine as it was built |
| M7 | none | Local figures below; the live site is played after publication |
| Rule 9 | `ALostMachineSaysWhatAReloadBrings` | none |
| Empty bench | `SaveReplacesAMachineOnlyByAMachine` | Save, Start again, Save, Load: the sentence, then the machine is back |
| Refused lesson or difficulty | `ARefusedLevelOrDifficultyIsAnsweredAsSuch` | none |
| 131 parts | none | Kept, opened again, and run |

**Two defects that only Chrome showed.**

- **The page hung on a third of the reloads** (12 of 33) with a kept machine. The page's request to the Animation worker came before the machine that it named. After the repair: 40 reloads with an empty bench and 40 with 131 parts, no page error and none stuck; then six rounds of six quick level changes, each ending at the level chosen last.
- **A browser whose storage refuses never got past the loading screen,** because `GD.PushError` threw while it reported the fault. It needs a stack frame, which the published build does not have.

**Opening time,** on the Mac that all lanes share, eight openings and sixteen reloads of each version in turns:

| | `634e90b7` | `3b857a4e` |
| :--- | :--- | :--- |
| First visit | 5,120 to 5,388 ms | 5,133 to 5,397 ms |
| Reload, range | 1,871 to 2,021 ms | 1,873 to 2,075 ms |
| Reload, median | 1,953 ms | 1,986 ms |

The new version is about 30 ms slower at a reload, and its slowest readings lie 9 ms (first visit) and 54 ms (reload) above the old range. By the letter of M7 that is not met. The page now reads the browser's store before it opens the level, and nothing shorter does that. A player does not notice 30 ms in 2 s.

**The rare fault of the test renderer** was not reproduced in two tries; what is known stands in [deferred work](../deferred-work.md).

**Checks on the code of `3b857a4e`:** the affected, registration, scan and static-gate classes, the four tool test projects and the worker classes, 0 failed and 0 skipped; policy with maintainability, lint and the commit hook pass.
