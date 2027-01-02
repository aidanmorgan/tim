---
id: SPEC-panel-numbers
title: 'The number fields of the settings panel (PANEL-NUMBERS)'
type: 'bugfix'
created: '2027-01-02'
status: 'in-review'
baseline_revision: '8f048ce6352331a04c70712669d8337f5443e169'
sources:
  - '{project-root}/docs/design/player-experience.md'
---

# The number fields of the settings panel

Seven faults and two small ones, found by playing on 2 January 2027. The binding rule is [Player Experience 10](../../docs/design/player-experience.md#numbers), which this slice changes. Page slice; one read-only question is added to the placement code, in general terms.

## What holds afterwards

- **F1, edge of the bench.** A size that would carry the part over the edge is cut to the greatest (or least) one that fits where the part stands. The same check serves typing, − and +, and the handles of Resize, which had none. It compares each side of the bench with the part's real outline before and after: no side may be passed further than before. So a part that already hangs over can shrink, and can grow in a direction that stays inside. The part is moved only by the rule that it keeps its foot (10.11).
- **F2, keyboard.** A control that gets the keyboard by a key is brought into sight in every list around it, a number together with its name. A mouse press scrolls nothing, because the button must stay under the pointer.
- **F3, Undo of a number.** The part stays chosen and its panel open, and the field is active with the whole number marked.
- **F4, overlap.** Allowed. After a change of size, a move or a turn the line names both parts. The test is the one that placing uses. Parts that are joined at their mouths do not count. A rope that had to grow is told behind it.
- **F5, − or + with a refused text.** Nothing is stepped, the line names the limits, the text stays marked in the active field. A typed number beyond the limit of a setting that takes its limit is no refused text: the limit is taken, and the step starts there.
- **F6, − or + at a limit.** The line says the limit. Where the same change also carries the part into another or makes a rope longer, one sentence says all of it: the limit, the other part, the rope. The change itself puts it together when it is done.
- **F7, Menu.** Move, Turn and Remove stay where they are, and work.
- **Small.** "no less than" in place of "at least"; the Counter's setting is named "Target count"; a number with more than three decimals shows two.

## The field

```mermaid
stateDiagram-v2
    [*] --> Resting
    Resting --> Marked: click, Tab, Undo of this number
    Marked --> Typed: a key that writes
    Typed --> Marked: Enter, and the number is given
    Typed --> Marked: Enter with a text that is refused, and the old number stands again
    Typed --> Refused: − or + with a text that is refused
    Refused --> Refused: − or +
    Refused --> Typed: a key that writes
    Refused --> Marked: Enter, and the old number stands again
    Refused --> Marked: Undo drops the text
    Marked --> Resting: − or +, stepped
    Refused --> Resting: press elsewhere, and the old number stands again
    Typed --> Resting: press elsewhere, and the number is given
    Typed --> Resting: − or +, given and stepped
    Typed --> Marked: Undo drops the text
    Marked --> Resting: press elsewhere, Escape
    Typed --> Resting: Escape drops the text
    Refused --> Resting: Escape drops the text
```

## Cases and tests

All in `CuriousContraptions.tests/PanelNumbersTests.cs`, through the page.

| Case | Test |
|---|---|
| F1 typed, by + and by a handle; a size inside is taken | `ASizeStopsWhereThePartWouldLeaveTheBench` |
| F1 turned part | `ATurnedPartStopsByItsRealOutline` |
| F1 already over the edge: smaller, larger, and larger another way | `APartThatHangsOverTheEdgeCanOnlyHangOverLess` |
| F2 Tab to the end and on, Shift+Tab back; a mouse press scrolls nothing | `TheKeyboardBringsWhatItReachesIntoSight`, `AMousePressScrollsNoList` |
| F3 number; control: a move | `UndoOfANumberLeavesItsFieldReady` |
| F3 with the keyboard in another field, untouched or with a text there | `UndoLeadsBackToItsNumberFromAnotherField` |
| F4 by size and by move; control: clear of each other | `ThePageSaysWhenOnePartReachesIntoAnother` |
| F4 and F1 when a rope also grows | `ALongerRopeTakesNoOtherWordsAway` |
| F4 parts that are joined by a drag | `PartsThatJoinDoNotReachIntoEachOther`; control: `PipesThatCrossReachIntoEachOther` |
| F5 unreadable and beyond the limit, − and + | `AStepWithARefusedTextStepsNothing` |
| F5 a setting that takes its limit, − and + | `AStepGoesOnFromTheLimitOfANumberBeyondIt` |
| F6 both ends, a whole number too; control: one step off the limit | `AStepAtALimitSaysTheLimit` |
| F6 a hold past a limit, of the setting and of the bench; the answer at once and late | `AHoldPastALimitSaysWhereTheNumberEnded` |
| F6 with F4: a hold or another press past the limit, and into another part; the answer at once and late | `ALimitTakesNoWordsOfTheSameChangeAway` |
| F6 while another setting is on its way, and in a Run | `AStepAtALimitWaitsForTheChangeBeforeIt`, `AStepPastALimitInARunSaysTheLimit` |
| F7 with the menu and with the saves | `TheMenuMovesNoField` |
| Small, decimals | `ANumberShowsTwoDecimalsAndKeepsItsValue` |

## Left out

- While a handle of Resize is dragged the part is still drawn past the edge. It goes back to the size that fits when it is let go, and the line says why.
- A hold on + counts on to the setting's own limit and is cut when it ends.
