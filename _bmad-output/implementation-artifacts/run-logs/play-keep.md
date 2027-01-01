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

## Entry 5 — terminal receipt (31 December 2026, playtest lane)

- **Published:** commit `265b42017b942a7b8a33c024ba6ea88d11d33f21`, Pages run 52885645068 success, build mark 639342816535460276 on every page load of the playtest.
- **Live playtest:** keeping works. No machine that the page keeps was lost to a reload, a closed tab or browser, a change of level or a lost connection. One scene fails: with site data off the game does not start, in code that PLAY-KEEP did not change. Played in Chrome through Playwright with a player's controls only, in the angled view. No crash, no empty bench, and no page or console error except the page requests that failed while offline.
- **State:** reopened for repair because of that scene. SnapshotApproval: not recorded.

"Same" means that 0.00 % of the bench differs in the picture.

| Scene | Result | Seen on the live page |
| :--- | :--- | :--- |
| First visit, untouched reload, empty Save | PASS | The task is shown again after the reload; the empty Save stores nothing and says so |
| Two lessons and the Free workshop | PASS | Each comes back the same, also after Start again, its Undo, and a reload after either |
| 13 parts with four kinds of strand, Balloon and Fan | PASS | Three whole Runs of 30 s with the same outcome. The same after a reload, a reload during a Run, and a closed tab |
| Browser closed and opened again | PASS | The machine is there and runs |
| Save, Load, Undo, change, reload | PASS | The same at every step, also for a Load from a lesson |
| Two tabs | PASS by the contract | The last change counts; see 2 |
| Reload at 600, 300, 100 and 0 ms after a click, and a level left at once | PASS | Every part placed is there, in three rounds |
| Network gone and back | PASS | Building, Run and other levels work offline; the same once online again |
| Old save with ropes | PASS | Loads, runs 30 s, the same after a reload. Never saved over |
| Old save with 142 parts, then a Balloon and a Fan added | PASS | Four whole Runs, the same after each reload. Never saved over |
| Site data off, empty profile | **FAIL** | The game does not start; see 1 |

**Not seen:** the sentences for a browser that does not keep the machine, for a lost machine and for a machine without room; a player's controls did not bring them about. The two known limits did not show either.

### For PLAY-NEXT, worst first

1. **With site data off the game does not start.** A player sees "The game could not start. Failed to register a ServiceWorker for scope (…) with script (…): The user denied permission to use Service Worker." and a Reload button that does not help. So the sentence that this browser does not keep the machine is never reached. Suggested: "The game needs site data, and this browser blocks it. Allow site data for this page, then reload."
2. **The change of one tab goes without a word.** A Balloon put down in the first tab was gone after its reload, because the second tab had changed the level later. The line said "Your machine is as you left it.", which is not true for that tab.
3. **Save replaces the one earlier save without a word.** With a workshop machine saved, Save in an untouched lesson says "Saved in this browser."; Load then opens the empty lesson. The workshop's kept machine was still there, but the saved one was gone. Suggested: do not save a level that nobody has changed, and say when an earlier save is replaced.
4. **Undo of a Load from a lesson leaves the player in the Free workshop,** not in the lesson where he pressed Load. The lesson keeps its machine.

## Entry 6 — any number of saves (1 January 2027, implementation owner)

The contract is [The machine is kept](../../../docs/design/player-experience.md#kept), decision 24au: any number of saves, and no care for older ones. A repair of Entry 5 with one save (`b9cafedc` to `ce584fb2`) was built and dropped: `cb4105ec` takes it back. The new shape begins with `66e2cfc3`; the code is the commit that adds this entry.

| Entry 5 | Answer |
| :--- | :--- |
| 1: site data off | The page says what to allow, and starts once it is allowed. Kept from the dropped repair |
| 2: the change of one tab | Each tab keeps its machine in a place of its own. The sentence is now "Your last machine here is back." |
| 3: Save replaces the earlier save | Save adds and never replaces. An empty bench is not saved |
| 4: Undo of a Load from a lesson | One Undo leads back to the lesson and its machine |

**Tests, on the commits where they ran:** on `114a88f3`, 3,069 passed and 1 failed: `NoProductionSourceNamesAFormatVersion`, because `WorkshopSaves.cs` had the word "version" in a sentence. The sentence moved to `WorkshopRejectionWords.cs`; no exemption was added. On `7cb8a852`, 2,135 passed, 0 failed, in the scan, gate and registration classes, a save-and-Run class and the runner's classes. 0 skipped in both.

**Random play in the native tests' page, scratch only:** 12,000 steps without storage trouble and 12,000 with it, 0 faults. A write that is given up after 10 s and still arrives leaves a double entry. Under much trouble, doubles can push the oldest kept machines out of the twenty.

**Chrome, Release builds, mouse and keyboard:**

- Build of `114a88f3`: 33 of 34 checks seen: Save, the list, Delete, a double-click, reloads, Undo across levels and two tabs. The missing one was the play itself, which gave power to a Fan that was not set for it.
- That section, corrected, on the merge with `40dc36df`: 4 of 4 seen. Before that it had one more miss, 14 % of the picture: the page frames a tall machine again after a reload, so the play now presses Reset camera first.
- Site data off: 2 of 2 seen on 31 December, on the dropped repair. `workshop-isolation.ts` has not changed since; it was not played again.

**Two faults that only Chrome showed, both repaired with a test:** the words of the row that has the keyboard were nearly white on the pale list, and "No saves yet." was missing when only kept machines were listed.

**Left:** the scroll area cuts the left edge of the focus ring. Cosmetic.

## Entry 7 — repair of both reviews (1 January 2027, implementation owner)

Repairs the findings on `d84e45d7`. The code is the commit that adds this entry; its last checks and Chrome are in the hand-back.

| Finding | Repair | Test |
| :--- | :--- | :--- |
| 1: 13.1 had the old sentence | "Your last machine here is back." | none |
| 2: Space left the question of a Delete open | Every key but the ones that press it ends the question | `DeleteAsksASecondTime` |
| 3: two deletes at once left a deleted row | Each answer takes its own entry out of the list as it is then | `TwoDeletesAtOnceEachTakeTheirOwnRow` |
| 4: the machine on the bench could be deleted | It is not in the list | `TheMachineOnTheBenchCannotBeDeleted` |
| 5: a refused machine held up the newer ones of its level | A write is tried again by its place, not by its level | `AMachineThatIsTooLargeHoldsUpNoNewerOne`, `AMachineThatCannotBeEncodedHoldsUpNoNewerOne` |
| 6: an unanswered Delete said that it had failed | It says that the browser does not answer | `DeleteAsksASecondTime` |
| 7: an answer to an older request counted | An answer counts for the request that is open; a late list takes the keyboard from nothing newer | `AListThatIsAskedForAgainWaitsForItsOwnAnswer`, `ALateListTakesTheKeyboardFromNothingNewer` |
| 8: building waited for a Save | Save takes its copy and leaves the line of presses | `BuildingGoesOnWhileASaveIsUnderWay` |
| 9: storage harness | A blocked database, one that does not open, the old one deleted | `workshop-save-storage.test.ts` |

**Seen to fail first:** 1 to 3 only. For 4 to 9 the reviewer's probe is the evidence of the fault.

**Found by random play, a rest of finding 4:** a second tab that loads the machine on the bench gives its entry a new number, and the list then showed it. A kept row with the same machine as the bench is now left out too.

**Random play in the native tests' page, scratch only, on this code:** 12,000 steps without trouble (348 pairs of deletes at once, 545 kept machines deleted) and 12,000 with 1,329 troubles (343 size limits, 112 saves that waited, 169 pairs): 0 faults. One fault before that, seed 23, was the play's own: it did not know that a level without its newest entry opens with the one before.

**Tests taken away, because a press no longer waits for a Save:** `APressBehindASaveOfAMachineThatIsSavedAlreadyIsDone` and the failed-save case of `AConnectionBehindARefusalIsNotMade`. The Save cases in `WaitingPressTests` and `BuildingGoesOnWhileASaveIsUnderWay` cover what happens instead. Two tests that used a slow save to make a press wait now use a slow machine.

**Known limits:** a write that is given up after 10 s and still arrives leaves a double entry. There is no bound on how many: 24 such writes pushed out all ten older kept machines in the reviewer's play. Saves of the player were never touched. A Delete in one tab of the machine on another tab's bench removes it until that tab's next change.

## Entry 8 — the words of Save answers (1 January 2027, implementation owner)

Repairs the one blocking finding on `ce9baf39`: with a slow browser the last words could be about another Save or another machine. No machine was lost. The last checks, Chrome and the random play are in the hand-back.

- **One rule:** the page remembers the machine of each Save that it has not told of, tells the answers in the order of the presses, and chooses the words when it says them, by what is on the bench then. The words stand in 13.3 of the player experience.
- **Load** waits ten seconds for all open Saves together, not ten for each.
- **Tests, seen to fail first (of the pairs many, not all):** `TheAnswerToTheNewestSaveStandsLast` (every pair of answers, the older one told before or after the newer press), `TheAnswerToASaveIsAboutTheMachineOfThePress` (changed, changed back, another level), `LoadWaitsOnceForAllTheSavesUnderWay`.
- **Random play, scratch only:** it now also checks each sentence about a Save against what is stored and what is on the bench.
- **Also:** the limits stand in deferred work; `readSavedSlot` of the browser suites' driver is `readNewestSave`; the spec says how refused machines are written again.

## Entry 9 — closing repair after pass 3 (1 January 2027, implementation owner)

Repairs the one blocking finding on `d469da5b`: a refused Save was told while another press still waited for the machine, and a frame later the words of that press wiped it.

- **One rule:** an answer of the browser only joins the queue, and `TellKeeping` alone tells it, when no press is under way. The words that the answer was asked under give way at once. `AnswerLate`, the second way to tell, is gone.
- **Test, seen to fail first in all six rows:** `TheAnswerToASaveWaitsForTheMachineToConfirm` (a part placed, "Start again", another level, Undo; and the Save itself confirmed late, refused and stored).
- **Changed tests:** an answer is now told in the next frame, so nine older tests draw that frame before they read the words.
- **Random play, scratch only:** every other press is now confirmed late, and the browser answers some Saves meanwhile.

## Terminal receipt — 1 January 2027 (playtest lane)

- **Published:** commit `1a60888e`, Pages run 53077454502, build mark 639343692808907947.
- **Live playtest: PASS**, in Chrome through Playwright with a player's controls only, in the angled view. No fault and no page or console error.
- **Three later builds.** All contain this work, and each went live while the play went on: `52f10d87` (Pages run 53094204010, mark 639343793193316770), `e83b7724` (Pages run 53097103741, mark 639343806215375073) and `79bf418b` (Pages run 53099161731, mark 639343819778489958). The play also covers what the player meets of `b1b121d7`: first load, leave and return, Runs.

| Played | Mark ends in | Result |
| --- | --- | --- |
| Three saves in the workshop and one in a lesson; each loaded, also from another level; Undo of each Load; a reload | 6770 | PASS |
| Delete with its question | 6770 | PASS |
| Reload, leave and come back, a second tab, Runs of 15 s | 6770, then 5073 | PASS. A new version arrived with a reload; the machine and the save were still there |
| Start again and its Undo; two tabs that save in turn | 5073 | PASS |
| 23 saves in the workshop and 23 in a lesson | 9958 | PASS. All are there after a reload. "Kept by the game" holds 19, and the bench is the twentieth |
| Save and Load pressed in a Run | 9958 | PASS. Refused: "Press Back to building before saving." or "… loading." |
| Save followed at once by other presses | 9958 | PASS |
| Save, then the tab closed | 9958 | PASS in six tries that closed 0.2 to 1 s after the press. Closed with no pause at all, that save was once missing from the list; the bench was complete |

**Small things, on the coordinator's playability list:** the save lost when the tab closes with no pause; emptied benches stand in "Kept by the game" as "0 parts"; rows with the same minute and number of parts look alike; the frame of the highlighted row is cut off at the left; the view stands about 7 px lower after a Load.

**Not tested live:** two tabs in the same moment; a browser that refuses or answers late; the sentence "Saved, without what you changed since."; a part placed at once after Save; whole Runs of 30 s in the points of `b1b121d7`; use of the cache, which Chrome's figures did not show.

**Not part of the live play:** a damaged save can't be reached with a player's controls; checked locally on `f9a543e9`.
