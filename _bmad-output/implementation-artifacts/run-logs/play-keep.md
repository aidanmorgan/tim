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

## Entry 2 — repair of both reviews (31 December 2026, implementation owner)

Repairs the findings on `e7e3dadb`. The code is the commit that adds this entry.

| Finding | Native test (`KeepingTests`) | Chrome, Release build |
| :--- | :--- | :--- |
| A: a second window's newer machine was overwritten | `ALevelOpensWithWhatAnotherWindowMadeOfIt` | Two tabs over one store, then a change and a reload |
| B, C: a slow read lost the kept machine | `AMachineThatComesLateIsWaitedFor`, `OneMachineThatCannotBeFetchedIsToldEachTimeAndCostsNoOther` | An answer after 3 s, at the start and in the picker; no answer at all, told at each opening, and the stored machine is there after a reload |
| D: what became of the stored machine | `ALevelOpensWhateverTheBrowserKeeps` | Storage that refuses, is silent, or throws |
| E: a refused kept machine (Capacity, InvalidConstruction) | `AKeptMachineThatIsRefusedGivesWayToTheLevel` | none |
| 1: Load without Undo | `OneUndoBringsBackWhatALoadReplaced`, `EachLevelKeepsItsOwnMachine` | Load from a lesson, one Undo, a reload |
| 2: empty Save | `SaveReplacesAMachineOnlyByAMachine` | The sentence without "Load opens" |
| 3: one failed write stopped the others | `OneMachineThatCannotBeFetchedIsToldEachTimeAndCostsNoOther` | none |
| 4: edits after an opening that did not get through (they were accepted) | `AMachineThatDidNotGetThroughAtTheStartIsStillKept` | none |
| Start again: difficulty, older steps, one part | `StartAgainPutsTheLevelBackAndUndoBringsTheMachine` | none |

**One defect that only Chrome showed.** When the browser drops a request instead of answering it, the .NET runtime cancels it, and the level did not open. The store now reports that as no answer. Played with an answer held back for ever and with one dropped.

**Chrome:** on the final build, 14 checks of the two silences and the 26 checks of Entry 1, none missing. The other 18 checks (empty Save, two tabs, Load, late answer) were played on the build before the fix above, which only changes how a cancelled request is reported; none missing. **Opening time,** in turns with `634e90b7`: first visit 5,122 and 5,209 ms (before: 5,070 and 5,149), reload 1,848 to 1,912 ms (before: 1,846 to 1,928).

**Checks:** 5,676 tests of the game in the affected, registration, scan and static-gate classes. One failed: the scan for half-precision names met the word "Half" in a new test comment. The comment is reworded, and that scan and the page tests pass on the result. The four tool test projects (398, 140, 378 and 28) and the worker classes (754) pass; 0 skipped; policy with maintainability and lint pass.

## Entry 3 — repair of the second review pass (31 December 2026, implementation owner)

Repairs the findings on `fcdf4196`. Code: `fc2436c7`; checked as `bf01831f`, its merge with main `91c5f330`.

| Finding | Native test (`KeepingTests`) | Chrome, Release build of `bf01831f` |
| :--- | :--- | :--- |
| N1: changes ignored after an unwritten machine did not get through | `EveryStateOfALevelHasOneAnswerToEveryEvent`, `AMachineThatCouldNotBeWrittenIsKeptOnceTheBrowserWorksAgain` | A lesson whose writes fail, left and opened again, then kept after a reload. "Did not get through" itself: none |
| N2: one level's failure hid a later one | The same two | All writes stop after one lesson failed: the Free workshop is told |
| N3: Undo left the slider at the old difficulty | `StartAgainPutsTheLevelBackAndUndoBringsTheMachine` | Forgiving, a part, Precise, a part, two Undos: Forgiving; Precise can be chosen again |
| A: a machine without room was overwritten | `AKeptMachineThatIsRefusedGivesWayToTheLevel`, `AMachineWithoutRoomComesBackWhenThereIsRoom` | none |
| One shared wait at the start | `TheStartWaitsOnceForTheNameAndTheMachine` | none |
| Save on an empty bench held up later presses | `AnEmptySaveHoldsUpNothing` | none |

**Found while walking the table.** The end of an older write, while the machine has changed, was two events in the code and a sentence in the contract. If the device had no room for the newer machine at that moment, it counted as written and could be lost. It is now an event of its own: `AnOlderWriteNeverPassesForTheNewerMachine`.

**Checks:** 5,721 tests of the game in the affected, registration, scan and static-gate classes; the tool test projects (410, 140, 378 and 28); the worker classes and the tests of the six new parts (883). None failed, 0 skipped; policy with maintainability and lint pass. A run before it had two failures, both rules for handlers and catches that this repair had broken; the code was changed, and the boundary `WriteKeptAsync` is now `UnwaitedAsync` in the list of permitted catches, still one.

**Chrome:** 69 checks, all seen. One was missing at first: the slider section followed another in the same browser, which had used up the lesson's ramps, so there was no step to undo. Played alone in a fresh browser on the same build, its 4 checks are seen.

## Entry 4 — closing repair (31 December 2026, implementation owner)

Repairs the findings of the third review pass on `da000643`. The code is the commit that adds this entry.

| Finding | Native test (`KeepingTests`) | Chrome, Release build |
| :--- | :--- | :--- |
| C1: changes were not kept after Undo of a Load had brought back a machine that had no room before, written or not | `AMachineWithoutRoomComesBackWhenThereIsRoom` | none |
| C2: the late second sentence of an empty Save replaced a refusal | `AnEmptySaveHoldsUpNothing` | An answer after 9.5 s: added when nothing else was said, left out after a placement. A refusal itself: none |
| C3: a write that failed after its level was left was not told | `AMachineThatIsLostAfterItsLevelWasLeftIsToldWithTheLevel` | A lesson changed, left at once, no answer: named in the Free workshop after about 11 s, and the change is gone after a reload. Control: nothing is said |

**The reviewer's random play** on this code: 4,500 steps each with refusing, damaged and silent storage; every loss was told. On `da000643` the silent storage gave 50 losses without a word. The example that was not traced (seed 9) left its level by a Load instead of the picker, and is C3 too.

**Checks:** 2,053 tests in the page's, affected, scan and static-gate classes; 0 failed, 0 skipped. Policy with maintainability and lint pass.

**Chrome:** 29 checks, all seen. Two were missing at first, both through the play itself: it let the browser drop the held request at once, so the sentence came before the lesson was left; and it was slower than the late answer. Both sections were corrected and played again on the same build.

## Entry 6 — repair after the live playtest (31 December 2026, implementation owner)

Repairs the four faults of the live playtest (Entry 5, on the branch `playtest-lane`). Code: `b9cafedc` and `eb159ff4`, which holds main `41eac175`.

| Fault | Native test (`KeepingTests`) or page test | Chrome, Release build of `eb159ff4` |
| :--- | :--- | :--- |
| 1: Save replaced the only earlier save | `SaveAsksBeforeItReplacesAnotherMachine`, `TheQuestionOfSaveEndsWithTheNextDeed`, `SaveAsksBeforeItReplacesOneOfAnotherVersion`, `AnUntouchedLevelIsNotSaved` | A Save in a lesson asks, asks again after an edit, answers a double click, and then replaces |
| 2: the last of two tabs won | `ATabNeverReplacesWhatAnotherTabHasMadeSince`, `AMachineChangedInAnotherTabIsNamedOnceItsLevelIsLeft` | Two tabs, both changed, both reloaded, and a Save in one |
| 2, in the moment between look and write | `AWriteOnItsWayDoesNotReplaceWhatAnotherTabStoresMeanwhile`, `ASaveOnItsWayAsksAboutWhatAnotherTabSavesMeanwhile`; `workshop-save-storage.test.ts` | The moment itself: none |
| 3: blocked site data | `workshop-isolation.test.ts` | Site data turned off in Chrome's settings: the page says what to allow. Turned on again and Reload: the game starts |
| 4: Undo of a Load from a lesson | `OneUndoTakesALoadBack` | Back in the lesson with its machine, an older step can be undone, the workshop has its own machine back |

**The save that players already have** is the one save. It is read as before and never replaced unasked. Nothing is converted.

**Checks on `eb159ff4`:** 2,308 tests in the page's, affected, scan and static-gate classes and in three tool test projects, and the 282 page tests in Node; 0 failed, 0 skipped. Policy and lint pass, both with the complexity limits.

**Chrome:** 31 checks, all seen.

**The reviewer's random play:** 4,500 steps each with refusing, damaged and silent storage: no loss without a word. 4,500 steps with whole storage: no wrong machine, 91 Loads undone. That play first reported differences, because it expected the old Undo of a Load; it now follows the new rule.

## Entry 7 — repair after the first review pass (31 December 2026, implementation owner)

Repairs the findings of both reviewers on `7201aea6`. Code: `1fe2ed09` and the commit of this entry, on main `41eac175`.

| Finding | Test (`KeepingTests` where no file is named) | Chrome, Release build |
| :--- | :--- | :--- |
| 1, 8: a slow browser made Save ask for ever; the press decides now | `ASlowBrowserStillTakesTheAnswerToTheQuestionOfSave`, `ThePressItselfDecidesWhetherItAnswersTheQuestionOfSave` | A double click is answered and a later press replaces; a slow browser: none |
| 2: a save that cannot be read made Save impossible | `SaveAsksBeforeItReplacesOneThatCannotBeOpened`; `workshop-save-storage.test.ts` | A damaged save is asked about, and replaced by the second press |
| 3: a Load replaced another tab's machine without a word | `ALoadNamesWhatItReplacesInItsLevel` | The Load names it, and Undo brings it back |
| 4: a silent browser locked the bench | `ABrowserThatFallsSilentLeavesTheBenchFree` | None |
| 5: "in another tab" was lost after a refused opening | `AMachineOfAnotherTabIsNamedWhenItIsFirstShown` | None |
| 6: a machine that cannot be opened was promised back | `ALoadNamesWhatItReplacesInItsLevel` | None |
| 7: the words claimed that the save was another machine | `SaveAsksBeforeItReplacesAnotherMachine` | The question is read in both tabs |
| 9: the guard for a waiting Save had no test | The guard is deleted; the moment of the press covers it | A double click |
| Blocked site data with a hidden service worker | `workshop-isolation.test.ts` | Site data blocked, then allowed: the game starts |
| The words for a save of another version stood twice | `WorkshopFormatTests`, `SaveAsksBeforeItReplacesOneThatCannotBeOpened` | With finding 2 |

Two guards failed on `1fe2ed09` and hold now: `WorkshopFormatTests.NoProductionSourceNamesAFormatVersion`, because the page had its own sentence for a save of another version, and `WireEnumMirrorTests.EveryProductionEnumHasExactlyOneWireRole`, because the new enum `Workshop.SaveOutcome` had no role. The question now uses the sentences that Load has. The enum was listed as one that is never sent, and went with fault B below.

**The whole project `CuriousContraptions.tests`,** once, on `aad8a98d`: 11,512 passed, 1 failed, 0 skipped. `BundlePortsTests.NoHandWrittenPortTableFootprintTableOrLocatorAliasIsReAdded` read a quoted word in a comment of `ui/WorkshopRejectionWords.cs` as the name of a port. `2cb9f1b5` words that comment differently. A comment reaches only the tests that read source text; those ran again: 2,355 and 106 in the tool projects, 0 failed, 0 skipped. The coordinator agreed that the whole project need not run again.

Three faults that the blind reviewer found on `45a6977e`, which holds main `09f38c81`:

| Fault | Test, seen to fail first | Repair |
| :--- | :--- | :--- |
| A: news took the place of the question, and the next Save still counted as its answer | `NewsOfThePageEndsTheQuestionOfSave` | News ends the question; it is told once, so the asking ends too |
| B: "An earlier save stays as it was" while a write without an answer could still replace it | `WhileAWriteHasNoAnswerNobodyIsToldThatTheEarlierSaveStays` | Every failure says "not clear" until all writes are answered |
| C: after a refused Load, an Undo replaced another tab's machine unseen | `ARefusedLoadDoesNotMakeAMachineOfAnotherTabKnown` | What a Load read and did not show stays unknown |
| C1, in the repair of C: a level without room, whose machine is also the save, lost another tab's machine after a refused and then a successful Load | `ALoadedMachineThatHadNoRoomDoesNotReplaceWhatAnotherTabMadeOfIt` | A withheld level keeps what was read |
| C2, beside C1 and found by the implementation owner: a refused Load made a level that was never fetched count as fetched, and its first change replaced the unseen machine | `ARefusedLoadDoesNotMakeAMachineThatWasNeverFetchedKnown` | Such a level stays "not fetched" |

The informed reviewer found one more, in words only: the rule and the contract promised that Save asks nothing for the whole visit. They now name the steps after which the page asks: opening a level, "Start again", and the Undo of a Load or a "Start again".

**Checks:** all page tests, 1,058, and the Node harnesses, 285, on `1fe2ed09`; 0 failed, 0 skipped.

**Chrome:** 33 checks on two tabs, Save, Load and Undo with the final words, and 2 on blocked site data on `1fe2ed09`; all seen. An earlier run missed two of the 33 because its script took the second tab's picture in the wrong level.

**Random play of the player's own save:** 6,000 steps each with whole, slow, silent and unreadable storage: no save was replaced without a question, and no Save stayed stuck.

**Random play beside another tab,** added for C1: 6,250 steps with openings and Loads that find no room and a level that the browser does not always give. The unrepaired code lost a machine of the other tab four times, twice on the way of C1. The repaired code lost none in the same plays.

**Checks after C1,** on `ce584fb2`, the merge with main `1f0ca479` (`PLAY-PARTS`): all page tests, the save classes, the classes of `PLAY-PARTS`, the source scans and the static gates: 2,461 passed, 0 failed, 0 skipped. The Undo of a Load or a "Start again" has the words of this slice, every other Undo those of `PLAY-PARTS`. The later merge with main `e018a413` brings only tools, their tests and documents.
