---
id: SPEC-play-numbers
title: 'Numbers by touch (PLAY-NUMBERS)'
type: 'feature'
created: '2026-12-25'
status: 'ready-for-dev'
baseline_revision: 'playability-ux after 74bbf8ee'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-connect-1a.md'
---

# Numbers by touch

## Why

On the live page the arrows of the depth field are about 4 CSS pixels wide on an upright phone (seen in the picture of the Chrome run of `58154830`). No finger can aim at that. A number cannot be typed either, because the page has no on-screen keyboard. A changed setting counts only after a second button, "Apply parameters", further down.

The binding rule is [Player Experience 10](../../docs/design/player-experience.md#numbers). This contract says how it is met, what goes, and how it is proven.

## Decisions

Decided by the coordinator on 25 December 2026 after the informed review.

- **One row for every number.** `NumberRow` in `ui/WorkshopNumbers.cs` is the only place that builds one: the depth, a part's settings, the run controls. The file and `NumberStep`, which finds the next round value, come from phone-play (`957eee66`) unchanged in what they compute, so that the later merge meets one function.
- **− and + are one kind of control, a step button, and it does the stepping.** It steps once when it is pressed and let go. Held for 0.4 s it steps, and then ten times a second. The first frame of a hold adds nothing to its time and every other at most 0.1 s, so a slow frame makes no burst of steps. For a mouse the button itself notices the hold. For a finger `SwipeList` decides, as for every control in a list, that the finger rests and tells the button that its hold begins and ends. The stepping that `SwipeList` does itself since `cd61b409` moves into the button, so there is one clock for the steps.
- **A value counts at once.** Each step changes the number that is shown. The machine is changed once, when the hold, the tap or the typing ends. A choice from a list counts when it is chosen. "Apply parameters", "Set ..." and the settings panel's "Cancel" go.
- **The row survives its own commit.** The answer to a change writes the accepted number into the same row, and the list is not rebuilt for it, so a second tap meets the same button. Undo, another selection, Run and Reset rebuild it as today.
- **One change at a time.** While a change waits for its answer the row can be set further. What stands there when the answer comes is sent next, as one change. So quick taps on a slow phone are not lost, and may be one step of Undo together.
- **A refused number** goes back to the last accepted one, and the status line says why. A setting that clamps (`EditorValue`) shows the number it was clamped to. A hold that ends where it began changes nothing and is no step of Undo.
- **The three kinds of number and their way back:**

| Number | What changes, and when | The way back |
| :--- | :--- | :--- |
| The depth in the menu | The working depth, at each step. `SetLayer` changes no machine | None is needed: no Undo step |
| A setting of a part | The construction, once, at the end | One Undo takes the whole hold or the typed number back |
| A run control | One value is sent, at the end | Reset restores the authored value. No Undo step |

- **The ends of a hold.** A lift, a cancelled touch, a closed panel and a rebuilt list keep the number that is shown and commit it. On the web a cancelled touch looks like a lift. When the phone changes to another app the lift may never arrive, so a hold also ends, in the same way, when the page loses the focus or is hidden. When Run is pressed, the number is committed first, also one that is being typed, and Run waits for the answer. If it is refused, the machine does not start and the row shows the old number.
- **Typing with a finger: a number panel of the game.** It has the ten digits, minus, point, delete and done, each key at least 44 × 44 units. It opens only when a finger taps a number. It stands where it does not cover the number that it sets, which shows what is typed, and it stays inside the page. Done, a tap elsewhere and closing the settings end the typing like the end of a hold. Something that is no number is refused like any other. The panel's key writes a point. Where a real keyboard types, a comma counts as the point, because "1,5" is read as 1 by the engine's field today. Minus is off where the range has no negative number, and the point is off for a whole number.
- **The phone's own keyboard is never asked for,** and `experimentalVK` stays off. The engine's request for a keyboard with numbers probably has no effect in a browser, the ordinary keyboard may move the page, and a trial would need the owner's phone before anything could be built.
- **A mouse and a real keyboard** type into the field between the buttons, as today. `Enter` and leaving the field end the typing.
- **Sizes.** − and + are at least 44 × 44 units, the number between them at least 72 wide. On phone-play's page a unit is 1.2 CSS pixels, so that is 53. On this branch's page before that merge a unit is 0.29 CSS pixels on an upright phone, so there the size is right in units only. A phone gets the benefit when both are published together.

## What goes

- The engine's `SpinBox` for the depth, with `OnLayerDepthChanged` and `LayerDepthInput`, and in `SwipeList` the stepping of a `SpinBox` (`Holds`, `_holdsUp`, `StepTime`). The code around the engine's own timer is already gone.
- "Apply parameters", "Set" with the setting's name, and "Cancel" in the settings, with the two dictionaries of fields and choices.
- `Refuse("Enter valid parameter values.")` in phone-play's step button: the field always holds a number or is being typed in.

## Tests that change

- `PalettePlacementTests` presses "Apply parameters" in about 35 places. One helper sets a number and ends the typing instead; what each test asks for stays. The part of a test that proves "Cancel changes nothing" goes with the button, and P3 proves the way back.
- `PalettePlacementTests` and `SmallWindowTests` on the `SpinBox` of the depth: the hold tests of the hotfix move to the step button with the same cases.
- Phone-play's test of `NumberStep` over every declared setting comes with the function.

## Acceptance

Native, on the real page scene with real touches at 412 × 915 and 915 × 412, unless a row says otherwise.

- **P1, a hold.** The depth goes from 0 to −4 by one hold on −, each value once and evenly, and stops at the limit. It comes back to 0.5 by a hold and taps. Undo is not offered for it.
- **P2, slips and slow frames.** A finger that slips onto the other half, off the button and off the row keeps its way and pace. A swipe that begins on + scrolls and makes no step, also after slow frames. A mouse that holds + steps in the same way.
- **P3, a setting.** For a part of each kind of setting (number, whole number, choice): a hold changes the machine once, one Undo restores it, and a hold that ends where it began adds no step. A second tap right after the first meets the same button and counts, also when the first answer is slow.
- **P4, during Run.** A hold on a motor's speed sends one value, the running machine reads it back, Undo gains nothing, and after Reset the authored speed is there.
- **P5, the ends.** Lift, cancelled touch, closed panel, rebuilt list, lost focus and a hidden page, the last two without any lift, each keep and commit the number, and nothing steps afterwards. Run during a hold and during typing starts with the new number. With a refused number the machine stays in Build, the row shows the old number and the status line says why.
- **P6, typing.** −1.5 is typed with the panel for the depth and 2.5 for a setting, by finger only. Digits, delete and done work; minus and point are off where they cannot be used. The panel does not open for a mouse, and then the field takes a real keyboard. "1,5" and "1.5" both give 1.5. An unfinished number ("-") is refused and the old one returns.
- **P7, places and sizes.** At every page size of A25 of [1a](spec-play-connect-1a.md), for the depth, the first and the last setting of the part with the most settings, and a run control: the panel lies inside the page and off its number, and every key, − and + is at least 44 × 44 units.
- **P8, in Chrome by touch at both sizes,** after the merge with phone-play: P1, one setting with Undo, one run control with Reset, and −1.5 typed. The sizes are measured in CSS pixels.

Not proven by these: a real phone. The run log says so.

## Constraints

- No part is named in page code; P3 and P7 find their parts by the declared settings.
- Main thread only. No worker message, solver or save change.
- Forward-only: one row, one step button, one clock.
- `Workshop.cs` and `WorkshopGuidance.cs` do not grow. The step button and the number panel have files of their own.
- **What it needs.** `SwipeList` from the hotfix must be on main and merged here before the finger's side is finished. Placement is not needed. It is published together with 1a and never alone.
- Tests in proportion: the page classes and the guards by class name; no full round of its own.
