# Run log: PLAY-PARTS

Append-only. Nobody reads it fully; a prompt cites the entry it needs.

## Entry 1 — built and played in Chrome (31 December 2026, implementation owner)

Code: `10805af3`, `824ba824` and `4c4ef8f6`, from main `b44e0774`; checked as `dfa8c84f`, its merge with main `41eac175`. The contract is [PLAY-PARTS](../spec-play-clear.md#play-parts).

| Row | Native test | Control and boundary | Chrome, Release build, mouse and keyboard, 1440 × 900 |
| :--- | :--- | :--- | :--- |
| P1 | `EveryRowSaysWhatItsPartDoes`, `ARowReachedWithTheKeyboardSaysWhatItsPartDoes`, `AGreyRowSaysWhyAndWhatItsPartDoes`, `ARowWithoutPartsSaysThatAllAreUsed` | The line before and after; three page sizes; the longest text | Six rows under the mouse. By keyboard: none, see below |
| P2 | `ThePanelSaysWhatTheChosenPartDoes`, `TheWordsLeaveTheControlsInSight` | No part chosen; every part at 1366 × 650 | Wall, Linear pusher, Battery, and the Flipper with two wires: words and all buttons in sight. A fixed part and a Run: none |
| P3 | `WhatIsWrittenInDataAndForEachReasonIsPlain` | `AnOldSentenceIsFound` | Every description was read against the declaration of its part. That no socket is named that the part does not have rests on this reading; no test covers it |
| P4 | `TheWordsNameTheSocket` | Battery to Electric motor keeps the short sentences | Battery to Flipper at Power in and at Strike, both panels, Strike taken off and undone. From the Linear pusher: none |
| P5 | `TheSocketThatAClickTakesStandsOut`, `TheNameOfTheAimedPointStandsOut` | The other free socket; the pointer away | Both sockets of the Flipper: the wider ring and the name before the click. The lit name: none |
| P6 | `AnEmptyBenchGetsAPairThatShowsSomething`, `WhatTheLineNamesMakesAStrandPossible` | The four tools | The four tools |
| P7 | `TheNamesOfEveryPartCanBeReadFromEveryAngle` | 25 angles; the edge of the page | The names of the Reload shuttle and the Linear pusher from the opening angle. Turned twice: the marks only |
| P8 | none | none | The rows above |

All native tests are in `PalettePlacementTests`, except P3 (`PlayerWordsTests`) and P7 (`BenchPointsTests`). The run that executed them is the whole game project below.

**No key brings a player to a row of the parts list yet.** After a click on Goal or Menu, `Tab`, `Shift+Tab` and the arrow keys leave the ring on that button. The page did that before this slice, and `PLAY-FOCUS` repairs it; what was seen is noted there. So the words of a row that the keyboard has are proven natively only.

**What only playing showed.** The first pair for the Belt tool was a Windmill and a Conveyor belt, and a Windmill does nothing without wind. A giver with energy of its own now goes first.

**Checks on `dfa8c84f`:** the whole of `CuriousContraptions.tests` with compiler logs of the same code, 11,510 passed; `BundleElements.Tests` 410, `Coverage.Tests` 140, `E2eRunner.Tests` 378, `WorkerAotGuard.Tests` 28. 0 failed, 0 skipped. Policy with maintainability and lint pass. After it only this log and three sentences in the documents were written. No Node harness was run: the slice changes no TypeScript.

**Close note.** Published, live playtest pending, once it is on main. The live playtest looks at the rows, the panel of a fixed part, both sockets of the Flipper, the names of the Reload shuttle and the Linear pusher, and the empty bench with each tool.

## Entry 2 — repair after the first review (31 December 2026, implementation owner)

Eight findings on `019fbd39`. None was wrong; 8 needed no repair of its own.

| Finding | Before | Now | Test |
| :--- | :--- | :--- | :--- |
| 1 The advice of an empty bench was worked out in every frame of a turning view | 20 frames allocate 28.3 MB, 0.43 MB without the advice | Kept until the machine, the tool, the layer or the list changes | `PlayWordsTests.TurningTheViewDoesNotAskForTheAdviceAgain` |
| 2 Names jumped while the view turned | 1,036 jumps and 528 flickers of 177 names in a full turn each | 92 flickers; a name keeps its direction while there is room. Jumps were 490 before the rule about lines below and were not counted again; the test holds each part to one in 30° for each name | `BenchPointsTests.ANameStaysOnItsSideWhileTheViewTurns` |
| 3 Words of the Reload shuttle | No word about the full outlet or the balls that fit | Both said | none for the meaning; read against the declaration |
| 4 "The lightest ball" and the like | A Tennis ball can be set lighter | No comparison with all others | as 3 |
| 5 The body of a part with one fitting socket marked nothing | The click took a socket that nothing showed | The mark stands out by the rule of the click; none where a choice opens | `SocketWordsTests.ThePointThatAClickOnTheBodyTakesStandsOut` |
| 6 P3 had no test for names | Read only (Entry 1) | Every part, and a control | `PlayerWordsTests.TheWordsAboutAPartUseNamesThatThePlayerFinds`, `AStrangeNameIsFoundInTheWordsAboutAPart` |
| 7 The test of the panel did not look at Remove and Move | | It does, at 1366 × 650 | `PartWordsTests.TheWordsLeaveTheControlsInSight` |
| 8 Cost of the names on a crowded bench | At most 0.58 ms for five names, 425 marks, Debug | At most 0.76 ms | measured, not kept as a test |

**What only Chrome showed.** The line to "Power in" ran under the name "Send" and read as a line to that one. The search did this before the repair too. A place with such a line now comes after every other place. In the middle of the page it no longer happens at any of the tested angles; with the part in the corner of the page 21 lines remain in 525 pictures, and the player can move the view.

**Chrome**, Release build of this code, 1440 × 900, mouse and keyboard: the panel of the Reload shuttle; the body of the Battery, whose socket stands out; the body of the Reload shuttle, where nothing does; its names over eight turns of the view; a wire begun by a click on the body of the Battery. No console problem.

## Entry 3 — closing repair (31 December 2026, implementation owner)

Four points on `5fffa604`, all right.

| Point | Before | Now | Test |
| :--- | :--- | :--- | :--- |
| 1 Pointing built the outline of every part again | 98 parts, Debug, Power tool taken: a move of the pointer 0.86 ms (median) and 132 KB, a turning view 7.0 ms and 655 KB | 0.23 ms and 48 KB; 4.5 ms and 460 KB. Without a tool a frame takes 0.18 to 0.33 ms. What is left of a turn is placing the marks | `SocketWordsTests.PointingAtAnUnchangedBenchWorksOutNoOutlines`, `WhileTheViewTurnsNoBodyIsLookedFor` |
| 2 The name at a body stood beside a mark far away | 70 units from the pointer in the test | At the pointer, and off the mark. Without the second half the name covered the mark that stands out, which Chrome showed. In a corner of the page a mark up to 71 units away can lie on both places that are left at the pointer; only there the name stands past the mark | `SocketWordsTests.ThePointThatAClickOnTheBodyTakesStandsOut`, `BenchDrawingTests.TheWordsStayAtThePointerAndOffAMarkFartherAway` |
| 3 No test that the page keeps the directions of the names | | | `SocketWordsTests.TheNamesOnThePageStayOnTheirSidesWhileTheViewTurns`; its control names the part afresh in the same view, and the names stand elsewhere |
| 4 Rule 1.5 promised more than the search does | "only where the edge of the page leaves no other place" | "only near the edge of the page, where the search finds no other place" | none: words |

The times were taken on a busy Mac; the bytes do not depend on it. The outlines are kept for the view, the page and each part's pose and artwork, inside the one lookup that the pointer and the click share. So a part that moves, by the player or in a Run, is found where it stands.

**Checks on this repair:** `BenchDrawingTests`, `BenchPointsTests`, `PlayerWordsTests`, `ConnectionOfferCostTests`, `RunCommandOrderTests`, `WorkshopHintTests` and all of `PalettePlacementTests`, 1,378 passed, 0 failed, 0 skipped. The classes of source scans, static gates, guards and registration run with compiler logs on the merge with main that follows this commit. Chrome, Release page, 38 parts, Power tool: with the pointer on the Battery's body its mark stands out and its name stands at the pointer, off the mark; no error in the console. The rest of the project was not run again: the repair changes only the page's lookup under the pointer and the place of one name, and no engine, element or tool code.

**Checks on `5fffa604`:** the whole of `CuriousContraptions.tests` with compiler logs of the same code, 11,574 passed; `BundleElements.Tests` 410, `Coverage.Tests` 140, `E2eRunner.Tests` 378, `WorkerAotGuard.Tests` 28. 0 failed, 0 skipped.
