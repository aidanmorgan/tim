# Run log: PLAY-NEXT

Append-only. Nobody reads it fully; a prompt cites the entry it needs.

## Entry 1: part A built and played in Chrome (1 January 2027, implementation owner)

Code: `210df8e2`, `37dad6a2`, `8e05c05b` and `a0aac02a`, with main merged up to `a733a16c`. The contract is [PLAY-NEXT](../spec-play-clear.md#play-next).

| Row | Native test | Chrome, Release build, mouse and keyboard, 1440 × 900 |
| :--- | :--- | :--- |
| N1 | `ABallThatMissesSaysWhereItLies`, `ALampThatMissesItsTurnSaysHow`, `TwoSignalsInTheWrongOrderAreNamed`, `ABalloonThatIsNotStruckIsStillWhole`, `TheFreeWorkshopHasNothingToSolve`, `EveryKindOfGoalHasItsReason` | A ball on the bench; a lamp too early; a Domino never set off. Rim, fallen ball and balloon: none |
| N2 | `ASolvedLessonLeadsToTheNext`, `TheLastLessonSaysThatItWasTheLast` | Lessons 1 to 3 through Next lesson. The last lesson: none |
| N3 | `TheLessonsAreNumberedAndTheFreeWorkshopStandsApart`, `ALevelChosenDuringARunEndsItFirst` | Numbers, ticks, ticks after a reload, a lesson chosen in a Run |
| N7 | `SettingsLeavesTheButtonsOfThePartWhereTheyAre` | The buttons before and after Settings |
| N9 | `PausedStandsBesideTheClock` | Paused with Menu closed |
| N10 | `ForgivingAndPreciseStandAtTheEndsOfTheSlider` | Both words at their ends |
| N11 | none: only a player can show it | Open. The implementer knows the game, so this needs someone who does not |
| N18 | Cases of `PageTests` at 853 × 533 and 720 × 450 | The same two sizes and 1280 × 720 |
| N19 | `ANumberBeyondALimitSaysWhichLimitItTook`, `TheDepthSaysHowFarItGoes`, `ARefusedNumberIsForgottenOnceOneIsTyped`, `TheWordsAboutANumberGoWithItsRow`, `ARefusedSettingIsNamedAgainOnlyUntilANumberIsTyped`, `TheKeysOnThePageTakeTheNumberThatItHad`, `ARefusedNumberIsForgottenWithWhatWaitedBehindIt`, `TheLimitsOfANumberTakeNoPlaceOnTheBench`, `ANumberThatIsTypedOverAMarkedOneTakesItsPlace`, `ANumberOfARunCountsBeforeTheClickThatLeavesIt`, `TheWritingKeysBelongToTheFieldWithTheRing`, `SpaceInANumberRunsTheMachine`, `TabMarksTheNumberThatItLeadsTo`, `EscapeDropsWhatWasTypedInANumber`, `EscapeDropsWhatWasTypedInARun`, `AClickThatLeavesANumberDoesNotAskForAnother`, `TheKeysWorkAgainAfterANumberIsLeft`, `NumberRowTests` | A Wall's height, a Cage's gate, a motor's speed in a Run and the depth: beyond the limits, letters, then the same number |
| N20 | `FineRotateOpensInSight` | Fine rotate at 1440 × 900 |
| N21 | `UndoSaysWhenItGoesBackNoFurther` | none |
| N22 | `AKeyThatBuildsSaysWhyItRestsInARun` | One key in a Run |
| N23 | `HeldCameraKeysKeepTheBenchOnThePage` | Two pairs of keys held |
| N24 | `AShortcutWritesNoLetterIntoANumber`, `APartStandsOnTheBenchAtEverySize`, `APartInTheAirKeepsItsHeightWhenItsSizeChanges`, `AWallPulledHigherStaysOnTheBench`, `ABallMadeLargerRestsOnTheBenchInARun` | Ctrl+G and Command+J in a field; a Tennis ball made larger, at rest and in a Run |

**What only playing showed.**
- After a change of size, Undo said "Tennis ball moved", because a part that stands on the bench gets a new place too. It says "changed" now, and `APartStandsOnTheBenchAtEverySize` holds it.
- The playing tool could not find the lessons 10 to 15 in the numbered list: 20 of 28 checks passed. The list was right, and the tool is repaired.

**Known limits.**
- A part that stands on another part which is made larger is not moved.
- The reason for a ball that hangs at rest and touches nothing has no test.
- A narrower window does not fit the view again, so at 720 units the parts list covers some of the bench. It did so before.

**Checks.**
- On `a0aac02a`: 50 affected, guard and source-reading classes of `CuriousContraptions.tests`, 3,261 passed; `E2eRunner.Tests`, 696 passed; the harness `playtest-judgement`, 38 passed.
- On `ae3262d5`, which brought the rope repair: the eight classes that lay or draw a rope, or read the lessons or parts, 1,349 passed. The full play-through of its Release build, 28 of 28 checks.
- On the merge of `a733a16c`: `AgentHooksTests` only, because nothing else it changed is executed by the tests or the page.
- 0 failed and 0 skipped in all of them. One process of an earlier run ended inside libgodot with signal 11, the rare known crash in `deferred-work.md`; it did not come back.
- The pictures of the table are from the build before the merges of `d88a8ff7` and `166a20c4`; the play-through is from after them.

## Entry 2: repair after the first review (1 January 2027, implementation owner)

Code: `52ad2835`, with main merged up to `ea4a1035` in `ae1c227f`. All rows belong to N1, except the third.

| Finding | Repair | Native test |
| :--- | :--- | :--- |
| A reason is ambiguous when parts share a title | "the marked Domino", and that part has the ring of a chosen part while the line stands | `TheDominoThatIsMeantIsMarked`, `OfTwoBasketballsTheGoalsIsMeant` |
| After a fall, every sentence gave way to the reason | Only the sentence about the fall gives way | `AfterAFallWordsStillHaveTheirReadingTime` |
| N3: a refused change of lesson did not assert the words | Test only | `ALevelChosenDuringARunEndsItFirst` |
| Two reasons had no test | Test only: a ball on a Ramp, and a tied Balloon that hangs at rest | `APartThatIsHeldUpSaysSo` |
| The two times were not asserted, and could read the same | Both times are asserted; equal times are said in words | `ASignalThatCameTooEarlySaysBothTimes`, `ALampThatMissesItsTurnSaysHow` |

- `TwoSignalsInTheWrongOrderAreNamed` is gone. `ASignalThatCameWithoutTheFirstIsNamed` and `ASignalThatCameTooEarlySaysBothTimes` cover its two cases.
- The limit of Entry 1 about a ball that hangs at rest is gone.
- While a part is marked, the part that the player chose has no ring. It has it again afterwards.
- **Checks on `ae1c227f`:** the 50 classes of Entry 1, 3,268 passed; `WorkshopWallTests`, 10 passed; `E2eRunner.Tests`, 714 passed; the harness, 38 passed. 0 failed and 0 skipped. `tsc -p tools/e2e` and the lint check are clean.
- **Open:** the look in Chrome. The Release build was stopped for the full round of another lane. To see: whether the ring on the Domino is plain enough in a Run, and that it goes with Back to building.

## Entry 3: three small repairs after the re-review of `51a62cbf` (1 January 2027, implementation owner)

- Only the fall of the goal's own part gives way to the reason at once. `AFallAfterTheGoalsPartHasItsReadingTime`.
- `TheDominoThatIsMeantIsMarked` also pauses and resumes: the chosen part has the ring while the line says "Paused", and the goal's Domino has it again after Resume.
- Signals at the same moment have one wording, with or without a minimum time: "and has to come later".

## Entry 4: the name beside the marked part (1 January 2027, implementation owner)

- Checks on `5dadc956`: 18 affected, guard and source-reading classes, 2,058 passed, 0 failed, 0 skipped.
- Seen in Chrome on `5dadc956`: the ring is on the right part and goes with Back to building, but it can hardly be seen: `#efffbd` on the cream bench. The ring stays as it is here; its edge belongs to PLAY-CONTRAST, where the note now stands. The contrast was not measured.
- So the marked part also has its name beside it, in the lit box and with the thin line that the connection points already use. `TheDominoThatIsMeantIsMarked`, `TheNameOfTheMarkedPartGoesWithTheView`, `OfTwoBasketballsTheGoalsIsMeant`.
- Seen in Chrome on the Release build of `d65c3f2a`: the name is plain to see beside the Domino and beside the Basketball, after a turn of the view and at 853 by 480 and 720 by 450, and it goes with Back to building.
- After the review: the test also moves the view until the part has left the page and back.
- Main merged up to `4e553d76`.

## Entry 5: the words about a number, N19 (2 January 2027, implementation owner)

- Checks on `8eb0eeaa`: 21 affected, guard and source-reading classes, 2,208 passed, 0 failed, 0 skipped; the maintainability gate found nothing; the cases of N19 were right in Chrome on the local Release build.
- Live playtest of `c94fa205`: cases 1, 2, 3, 5 and 6 passed, case 4 failed. 50 and then 2.5 in the Height of a Wall left the limits on the line: 3 of 3 at 60 ms between keys and 200 ms after Enter, never at 90 and 300 ms.
- Cause, shown natively with real clicks and keys: a double click on 2.5 marked only the 5, and the refusal of 50 between the clicks and the first digit took the mark away. The order of the words was right.
- Repair in `NumberRow`. `ANumberThatIsTypedOverAMarkedOneTakesItsPlace`: 7 of its 8 cases failed before it, and the eighth is the plain triple click. `ANumberThatIsOnlyMarkedStays`.
- Checks on the repair before its commit: `PalettePlacementTests`, `RunCommandOrderTests` and `PlayerWordsTests`, 1,474 passed, 0 failed, 0 skipped.
- Found in the review of `d465eb35`, older than this repair: in a Run a click on the bench chose before the typed number was sent, so the number was lost and the line said nothing. `ANumberOfARunCountsBeforeTheClickThatLeavesIt`, on the real machine: all 6 cases failed before the repair in `Workshop.ClickInARun`.
- In the run before that repair `TheMachineOnTheBenchCannotBeDeleted` failed too, with "Handle is not initialized", the fault of the Godot test host in `deferred-work.md`. With the repair `PalettePlacementTests` had 1,228 passed, 0 failed, 0 skipped.
- Found by the break-it agent for words and controls, older than this slice: after Enter the field kept its ring but heard no key, so a digit took a tool and Backspace removed the part. One rule now: a field with the ring has the keys that write. 11 of the 13 new cases failed before the repair.
- `TheKeysWorkAgainAfterANumberIsEntered` held the old rule and is now `TheKeysWorkAgainAfterANumberIsLeft`: the tools and the camera have their keys back after Escape, no longer after Enter.
- The sentences on the line have a kind. Before, a sentence said during a long wait was put back as a refusal, so "Pausing." stood for good; 7 cases of `RunCommandOrderTests` failed. `ASlowAnswerStaysToBeRead` now expects that in a Run the reason of a refused press comes back after a further wait; before, the words of a running machine took its place.
- Closing repair after the reviews of `634b48fb`. Undo, Redo, `Page Up` and `Page Down` never belong to a number field, and a field that is switched off has no keyboard. New tests: `UndoAfterEnterTakesTheNumberBack`, `UndoDropsWhatIsTypedInANumber`, `TheDepthKeysWorkInANumber`, `ADepthKeyLeavesTheLimitsOfARefusedNumber`, `TheKeysThatBuildSayWhyTheyRestInANumber`, `ANumberThatIsOffLeavesThePageItsKeys`. All failed before the repair, except the two cases that this Mac does not swallow: `Ctrl+Z` after Enter, and the `Z` of the keys that build.
- "The typed number is not taken." only confirms what the player did, so it is Told and holds no news back: `ADroppedNumberDoesNotHoldTheSentenceBack`, red before.
- The first repair returned before the letter of `Ctrl+Z` was taken out of the key, so the field wrote a "z". The new tests showed it, which call the keys by the way of the game.
- Open: the same paces, the number of a Run and the keys of a field in Chrome.
