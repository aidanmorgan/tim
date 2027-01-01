# Run log: PLAY-STRANDS

Append-only. Nobody reads it fully; a prompt cites the entry it needs.

## Entry 1: part 1, choose and remove (1 January 2027, implementation owner)

The contract is [PLAY-STRANDS](../spec-play-strands.md), part 1.

| Row | Native test |
| :--- | :--- |
| R1 | `AClickOnAStrandChoosesIt`, `EveryConnectionThatTwoPartsAdmitIsDrawn` |
| R2 | `TheStrandUnderThePointerIsMarkedAndNamed`, `APointedAndAChosenStrandAreDrawnOnce` |
| R3 | `AChosenStrandIsRemovedAndBroughtBack` |
| R4 | `ARopeOverPulleysIsChosenAndRemovedWhole` |
| R5 | `AChosenStrandIsLetGo`, and with a tool `AToolChoosesTheStrandsOfItsKind` |
| R6 | `FurtherClicksGoOnToTheOtherStrand`, `StrandPickingTests` |
| R7 | `AClickTakesAStrandInFrontOfAPartAndNoneBehindIt` |
| R8 | `ADragBegunOnAStrandMovesThePartBehindIt` |
| R9 | `AToolChoosesTheStrandsOfItsKind`, `AToolNamesAStrandOfAnotherKind`, `AFullPointChoosesWhatTakesItsRoom` |
| R10 | `ACutInARunningMachineIsShownOnTheChosenRopeOnly` (running), `AChangeOfAPausedMachineComesWhenItGoesOn` (paused), `AWireInARunIsNamedAndStays` |

**Whether a part hides a strand** is a ray against the drawn meshes of the parts whose outline holds the pointer. Measured with 40 parts, 20 ropes of 480 pieces each and 2,020 places of the pointer, 220 of them on a strand: median 0.004 ms, 99 % below 0.126 ms, worst 1.237 ms. It is cheap enough, so the convex hull decides nothing here.

**Decided on the way.**
- A rope that is cut in a Run is let go, and the line says "Rope cut." The panel has no "Rope cut" label any more, because nothing is chosen then.
- The panel shows the cut of the chosen rope only. Before, it listed every rope of the part.
- Remove takes what was clicked before it, also when that click still waits behind a slow change, and never what is clicked after it. An earlier version read the choice at the press and took the part chosen before the click; `PressesBehindASlowChangeAreDoneInTheirOrder` found it.
- While the reason for "Not solved yet" stands in a Run, a click on a strand puts the strand's name on the line, and the name box and the ring of the goal's part go. They come back when the strand is let go, or after the usual reading time, so that a player who keeps a rope chosen still learns the reason.
- A press on a point that is "already connected" chooses that connection too, as on a full point.

**Tests that went, and why.**
- `ARowOfThePanelShowsItsStrand` and `AStrandIsDrawnWhenItsRowIsPointedAt`: the rows are gone. The two tests of R2 hold the same for the strand itself.
- `APartHasARopeAttachmentExactlyWhenItDeclaresARopeDomainPort`: `HasRopeAttachment` had no caller left and is deleted.

- In `TheWordsLeaveTheControlsInSight` the bound "the words take at most half of the panel" went. Without the rows the panel of a Hook is shorter than twice its words, and still shows all of itself. That Remove and the handles are in sight is asserted directly.
- `TheRunControlToggle…` expected a switched-off "Settings" button in a Run. It was never shown; now it is not made.

## Entry 2: the closing repair after the reviews of b8ed50a7 (2 January 2027, implementation owner)

Added tests: R1 `AStrandIsChosenOverThePartThatItBeginsAt`; R7 `AStrandHiddenByAPartIsNotTakenBesideThePart`, `AStrandBehindAPalePartIsChosenInTheFrontView`; R8 `AStrandBeforeALockedPartIsChosenAndADragMovesNothing`; R10 `ARopeIsOfferedItsCutOnce`.

- **The cut has one state** (`RopeCut`): offered, asked for, done. The button, the words in its place and the status line read it. So the panel again says "Rope cut", which entry 1 had taken away: the other leg of a cut rope is still drawn and can be chosen.
- **A strand hidden at its nearest place** is neither marked nor taken, also over the free bench beside the part.
- **See-through by surface.** Every drawn mesh of all 80 delivered kinds has one surface, so judging the first judges the whole mesh. No change.
- **Removing one leg of a rope** was possible for tests only and is gone. Tests that took one leg off now take the rope off whole and lay the legs that they need; what they prove about the remaining legs is unchanged.
- **Cost of one look for the strand**, Debug, 320 parts and 60 strands at 1440 x 900, with the pointer on a strand: median 0.07 ms, 90 % below 0.09. When every part is drawn anew before each look: median 0.55 ms, 90 % below 0.74, worst 2.8. Before the repair, with only the outlines drawn anew, the median was 4.8 ms.

- **The second look (N1).** The mark under a resting pointer could be out of date, because it was worked out again only when one of eight things changed, and the parts and the depth were not among them. That list is gone: the strand under the pointer is now looked for in each frame by the rule of the click, in a Run and while building. Added `TheMarkUnderARestingPointerFollowsAPartThatFallsPast`; `AStrandBehindAPalePartIsChosenInTheFrontView` now also covers the depth, and `AStrandHiddenByAPartIsNotTakenBesideThePart` a part that goes away while building.
- **The words of a strand that comes back.** A strand that goes and comes back under a resting pointer is not one that the player has come to, so its words no longer cover what was said since, as that a part fell off the bench. Once the pointer has moved away the strand speaks again. `TheMarkUnderARestingPointerFollowsAPartThatFallsPast` shows both.
- **`RopeCut` has its row** in the roles of the enums: it is never on the wire.

**A slip.** One word in `ChosenStrandTests.cs` (`moving_bucket` to `hanging_bucket`) was changed with `sed`, against the rule to change files only with Edit and Write. The change itself is right.
