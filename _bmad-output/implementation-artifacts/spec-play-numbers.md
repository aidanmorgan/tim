---
id: SPEC-play-numbers
title: 'Numbers by touch (PLAY-NUMBERS)'
type: 'feature'
created: '2026-12-25'
status: 'ready-for-dev'
baseline_revision: 'dfaa3834 on playability-ux'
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

On the live page the arrows of the depth field are about 4 CSS pixels wide on an upright phone (seen in the picture of the Chrome run of `58154830`). No finger can aim at that. A number cannot be typed either, because the page has no on-screen keyboard. A changed setting counts only after a second button, "Apply parameters", further down. And the settings are named `minimum_mass (0.1–16 kg)`, which is the key of the package and not the name that it declares.

The binding rule is [Player Experience 10](../../docs/design/player-experience.md#numbers). This contract says how it is met, what goes, and how it is proven.

## Decisions

Decided by the coordinator on 25 December 2026 after two informed reviews.

- **One row for every number.** `NumberRow` in `ui/WorkshopNumbers.cs` is the only place that builds one: the depth, a part's settings, the run controls. The file and `NumberStep`, which finds the next round value, come from phone-play (`957eee66`) unchanged in what they compute, so that the later merge meets one function.
- **− and + are one kind of control, a step button, and only it measures time and steps.** It steps once when it is pressed and let go. Held for 0.4 s it steps, and then ten times a second. The first frame of a hold adds nothing to its time and every other at most 0.1 s, so a slow frame makes no burst of steps. A mouse holds it like any button. For a finger `SwipeList` tells it that the finger has landed, strayed or lifted, and asks it whether it has stepped, because from then on the finger belongs to the button. `SwipeList` loses the stepping that it does itself since `cd61b409`.
- **A value counts at once.** Each step changes the number that is shown. The machine is changed once, when the hold, the tap or the typing ends. A choice from a list counts when it is chosen. "Apply parameters", "Set ..." and the settings panel's "Cancel" go. Each tap on a setting is a step of Undo of its own; Undo keeps 40 steps as today.
- **− or + first ends the typing.** What was typed is committed like any typed number, and the step starts from there.
- **The rows of the settings stay.** The answer to a change writes the accepted numbers into the rows that are there, so a second tap meets the same button. The rows go when another part is selected, when a run begins or ends, and when their part is gone or no longer what it was. The connection buttons beside them are compared after each accepted change, because a setting can change which sockets a part has: one whose work is the same stays, and only the others come and go.
- **B1. One line for everything that uses the machine while building.** Run, Undo, Save, Load, Remove, a press on the bench (another part, a new part, a connection), another lesson, Atmosphere, Difficulty, the buttons that move or turn a part, a finished drag and every number stand in one line, in the order in which the player asked for them.
  1. A press first ends the open hold, typing or drag of the slider. That number joins the line, and the press joins behind it.
  2. The next one starts when the one before is wholly over: its answer, its step of Undo and its line of status. One loop starts them all. Nothing that waits has a loop of its own, so the order does not depend on how or where the page's work goes on after an answer.
  3. A newer value replaces a waiting one only when that is the last in the line and is the same number of the same open panel. If something was asked for in between, both are done, each in its place.
  4. After a refusal, a cancelled change or a defect everything that waits is dropped, the numbers show what the machine has, and the reason stays in the status line. One exception: if the refused one is a number and the next in the line is a newer value of the same number, that value is sent, because it replaces the refused one and does not build on it. What waits behind it hangs on its answer.
  5. When another machine comes onto the bench by Load or another lesson, the waiting numbers of the old one's panels are dropped, and so is a waiting press that names one of its connections. A number whose part is gone when its turn comes changes nothing.
  6. "Back to building" goes past the line and empties it.
  Whether a press on Run means "run" or "back to building" is decided when it is pressed, so a double tap never starts and stops the machine. A second tap on a socket, on Disconnect or on Remove that finds its work done does nothing and says nothing.
- **It holds while building for every press,** whatever is on the way: a change, a save or a load. A press on Run or Space, on the bench, on Undo, Delete, turn, lift, a step of the layer, "Move selected here", Connect, Disconnect, Configure, a lesson, the parts list, Atmosphere, Difficulty, Save or Load is done after the answer, or a true sentence says why not. The layer list and the depth change no machine and act at once. So these controls stay usable during the wait.
- **A tap on the bench waits like every other use of the machine.** A drag that begins before the answer moves no part, and the status line says why.
- **A press that waited behind a Run** finds a machine that cannot be changed. It is not done, and the status line says "Return to building first."
- **The button that opens the settings stays** in the same way, so a finger that is on it or on a connection button keeps its tap.
- **"Back to building" is the same as Reset:** it drops the open number and is never held up by a refused one.
- **Only the last answer for a number counts.** If the newest was accepted, the waiting work is done.
- **The difficulty slider makes one change, when it is let go** or when something else is asked for during the drag. Set again meanwhile, the newest value counts.
- **Two lines, one mechanism.** `WaitingLine` keeps the order: first in, first out, one under way. Both lines hold one, and each keeps its own rule beside it:
  - building (`WorkshopPresses`): a refusal drops what waits, with the exception of B1.4; the numbers of an old panel are dropped with their machine; nothing is joined except a newer value of the last number;
  - during a run (the rope lane's `RunWishes`): it opens and closes with the run, joins presses of one kind, goes on after a refusal, and Reset empties it.

  `RunWishes.IsOpen` says which of the two a press belongs to. At the merge `RunWishes` takes `WaitingLine` for its order, and the run controls, Pause, Resume and Reset of this slice go over to it. Nothing of them stays here.
- **A tap elsewhere ends the typing and does what it hit.** The typing ends after the lift, so that the answer to the number does not take a button away from under the finger. If the button that was hit uses the machine, it settles the number itself.
- **Rebuilding a list never changes the machine.** A row that goes away drops what is open in it. Whoever closes the settings for the player settles first. Reset during a run does not: it drops the open number.
- **Set again while its change is on the way.** The newer number is sent next, whatever the answer was, unless something else was asked for in between: then the newer one has its own place in the line. Only when no newer one waits next does a refused row go back to the last accepted number, and the status line says why. Numbers that are set in two rows are two changes and two steps of Undo.
- **The limits that the page names can be set.** The Fan's Reach and Width begin at 0.1 m. A save with a number outside its range is not loaded; the status line names the part, the setting and its limits.
- **A refused number** never stays. A setting that clamps (`EditorValue`) shows the number it was clamped to. A hold that ends where it began changes nothing and is no step of Undo.
- **The three kinds of number and their way back:**

| Number | What changes, and when | The way back |
| :--- | :--- | :--- |
| The depth in the menu | The working depth, at each step. `SetLayer` changes no machine | None is needed: no Undo step |
| A setting of a part | The construction, once, at the end | One Undo takes the whole hold or the typed number back |
| A run control | One value is sent, at the end | Reset restores the authored value. No Undo step |

- **A locked part** shows its settings with − and + off and the field closed for typing, in Build and in Run.
- **Lost focus.** When the phone changes to another app the lift may never arrive. The engine then sends `NotificationWMWindowFocusOut`: in a browser its canvas has lost the focus (`blur`). A row that hears it ends its hold and its typing and commits the number. Checked on 25 December 2026 with a plain page in headless Chrome: a canvas that has the focus hears `blur` when another tab comes to the front and when the window is minimised, also with a finger down. So the page needs no bridge of its own for it. Not seen: Chrome on Android when the player changes to another app. The case by touch at the merge with phone-play checks the game itself; if the signal is missing there, the page's own TypeScript takes the focus from the canvas when `visibilitychange` says hidden.
- **Typing with a finger: a number panel of the game.** It has the ten digits, minus, point, delete and done, each key at least 44 × 44 units. It opens only when a finger taps a number. It stands where it does not cover the number that it sets, which shows what is typed, and it stays inside the page. Done and a tap elsewhere end the typing like the end of a hold. Something that is no number is refused like any other. The panel's key writes a point. Where a real keyboard types, a comma counts as the point, because "1,5" is read as 1 by the engine's field today. Minus is left out where the range has no negative number, and the point for a whole number. The panel leaves the number's name free too where there is room, and says name and unit in its head where there is not. The number is dark on the light panel colour, contrast at least 4.5 to 1, with a dark outline while it is typed.
- **A finger never gives the field the keyboard.** Seen in Chrome with the release bundle of `4067e710`: when the field has the keyboard, the engine moves the browser's focus from the canvas to an editable element of its own, ten times a second. On a phone that may open the phone's keyboard, and the canvas then hears no `blur`: a + that was held after a number had been typed by finger went on to the limit while another tab was in front. So the field takes the keyboard only from a mouse, − and + take it away, and the panel shows the caret without it.
- **The phone's own keyboard is never asked for,** and `experimentalVK` stays off. The engine's request for a keyboard with numbers probably has no effect in a browser, the ordinary keyboard may move the page, and a trial would need the owner's phone before anything could be built.
- **A mouse and a real keyboard** type into the field between the buttons, as today. `Enter` and leaving the field end the typing.
- **Sizes.** − and + are at least 44 × 44 units, the number between them at least 72 wide. On phone-play's page a unit is 1.2 CSS pixels, so that is 53. On this branch's page before that merge a unit is 0.46 CSS pixels on a phone, so there the size is right in units only. A phone gets the benefit when both are published together.
- **The words.** A setting and a run control show `ParameterDescriptor.Label` and never the key: "Lightest load (0.1 to 16 kg)", in Run "Speed: 8 rad/s". Limits are rounded for reading to at most three decimals; what is refused or clamped is still the real limit. The four prompts of a connection and the lines after them are written as [1a](spec-play-connect-1a.md) words them, without a socket's identifier and without "Escape", which a finger does not have; the Cancel button is there. This part of 1a is built here, because this work rewrites the same lines, and 1a is finished only with it.
- **Closing the settings.** 1a's panel closes them, with the rule above. Until it is there, the settings close with the selection, and the connection buttons stand below them. Both are published together.

## What goes

- The engine's `SpinBox` for the depth, with `OnLayerDepthChanged` and `LayerDepthInput`, and in `SwipeList` the stepping of a `SpinBox` (`Holds`, `_holdsUp`, `StepTime`). The code around the engine's own timer is already gone.
- The sentence in [visual-and-ux-design.md](../../docs/design/visual-and-ux-design.md) about a finger that rests on an arrow of a number field. It now names − and + and points to rule 10.
- "Apply parameters", "Set" with the setting's name, and "Cancel" in the settings, with the two dictionaries of fields and choices.
- `Refuse("Enter valid parameter values.")` in phone-play's step button: the field always holds a number or is being typed in.
- The silent return of Undo and Run while a change is on the way.
- "Click a part with a PowerIn socket. Escape cancels." and the three like it.

## The merge with the rope lane

Written on 25 December 2026 from the informed review of `4067e710` against the rope lane's `131afa6c`. The merge waits for the coordinator's word; nine files conflict. The rope lane's rule is "Presses During a Run" in its visual design.

1. **Run during a slow change.** `WishAsync` takes Run only when `CanEdit` holds, so it would drop a Run that is pressed while a change is on its way. The building line is settled first, then the run line opens. `WaitingLine` gets one read-only list of the items that have no answer yet, the one under way included, and `RunWishes.ValueOf` reads it; there is no second list. `RunWish` becomes a record class.
   **Across both lines:** while a Run waits in the building line, a later Pause or "Back to building" is not sent before that Run. If a refusal while building drops the Run, they go with it, and `RunWishes.IsOpen` closes.
2. **A second press on Run.** What a press on Run means is fixed when it is pressed, also while the first one still waits: the button then says "Back to building", and a second press does that, as in the rope lane. Only the second half of a double-click does nothing. The whole rule, with its tests, is [the Run button](spec-play-tools.md#run-button). It replaces the present rule here, by which it starts the machine once: the last paragraph of B1, "starts the machine once" in P5 and the comment on `ToggleRun` change with it.
3. **The open panel.** `PanelForm` asks `InBuild` and not `CanEdit`, and leaves the rows where `SettingsStay` holds. Otherwise rows vanish under the finger.
4. **Run controls.** `RunWishes.ValueOf` and its line replace `AskNumber` in the run controls and the value that the switch keeps for itself. A refused value goes back only when no newer one waits.
5. **An open number before Pause or Cut** ends first and joins the run line ahead of the press. Reset drops it. Reset also drops a press that waits behind a slow run control; the scenario of this point tests both.
6. **What goes:** `Ask` for a playback command and for a cut, and `_numberRefused` in the run controls.
7. **Words after Reset.** The rope lane writes its last refusal back in every frame. It must not cover the words of building after a Reset.
8. **The design.** Rule 10.6 is limited to building and names "Presses During a Run" for the rest.

9. **A second Reset while the first is overdue** (from the review of the rope merge `23feff95`, by reading). When a Reset has had no answer for 2 s and the player presses Reset again, `ResetRunAsync` sends a Cancel. If the worker still prepares that Reset, the Cancel takes it away, the line refuses the second press, and the player reads "Reset rejected: Cancelled". No Cancel is sent while a Reset is already in the line. The comment "The Reset follows either way" and the status "Reset asks it to stop" are put right for that case. The test holds a Reset back in the worker for more than 2 s, presses Reset again and finds the machine back in building with no refusal; control: an overdue edit is still cancelled by the first Reset.
10. **A missing space** in the comment on `WorkshopRejectionWords.OfCancel`: "Cancel.A request" becomes "Cancel. A request".
11. **Technical words when Reset is pressed on an overdue command.** The rope lane shows "Cancel outcome: Rejected. The original request remains tracked." for a moment. `CancelOverdueAsync` takes its words from `WorkshopRejectionWords.OfCancel` instead, and `SendResetAsync` takes its refusal from `OfReset`; the merge must not keep the rope lane's lines there. After the merge a Reset always follows the Cancel, so "Too late to cancel." alone would sound as if the Reset had failed. It becomes "Too late to cancel. Reset follows." in `OfCancel`, in its rows of `PlayerWordsTests`, in `PalettePlacementTests` (line 5290) and in the words of [PLAY-CONNECT-1a](spec-play-connect-1a.md). These words do not replace those of an answer that has come in the meantime. The test holds an edit back for more than 2 s, presses Reset and answers the Cancel with "already committed": the status line reads "Too late to cancel. Reset follows.", and the machine is then back in building. Control: a Cancel that comes in time reads "Cancelled."
12. **The caret and the field in use** (seen on the live page, 25 December 2026: at 1366 × 650 no caret and only a thin grey outline, at 1440 × 900 the caret shows). The live page still has the old fields. The number rows give the field in use a dark outline of 2 units, but set no width for the caret. The likely cause, by reading: the engine's caret is one unit wide, and the page draws a unit as 650/900 = 0.72 pixel there. In `NumberRow.Dress` the caret gets `caret_width` 2 and the outline of the field in use becomes 3 units; that is 1.4 and 2.2 pixels at 1366 × 650, the smallest scale of the listed sizes. The same look serves the field that the game's own keys type into. A native test reads the caret's width times the page's scale at every listed size and finds at least one pixel. That both can be seen is judged in Chrome (P8a).
13. **Text on a switched-off button** (seen on the live page of `23feff95`: "Rope cut" is pale on grey and hard to read, most of all at 1366 × 650). By reading: no button or list of the page sets a colour for "switched off", so all of them get the engine's own look, and the small text buttons of the parts panel are 12 units high. Two repairs, for one rule ([Text and states](../../docs/design/visual-and-ux-design.md#text-and-states)):
    - **A state is text, not a button.** "Cut queued" and "Rope cut" stand as a label in the place of the button; only "Cut rope" is a button.
    - **One look for "switched off",** set in one place for every button and list: text in the secondary ink `#48556a`, no fill of its own, a thin edge `#c5bca8`, no change under the pointer. By calculation that is 7.1 to 1 on the panel and 6.0 to 1 on the ground of the level picker, which keeps its ground. The small text buttons become 14 units, like the labels beside them.

    Other switched-off controls that tell the player something: the level picker (the level's name), the layer list, the atmosphere, a run control without a row (its value), and the choice of a locked part. The names and counts in the parts list have a readable ink of their own already. Settings, Run, Reset, Pause, Resume, Step, "Move selected here" and "More surface friction" only name what they do; they get the same look.

    A native test looks at every button and list of the page while building, during a run and with a locked part chosen: the switched-off text has at least 4.5 to 1 with its ground on the panel. After a cut "Rope cut" is a label and no button says it. `RopeArtworkTests`, `RunCommandOrderTests` and `WorkshopIntegrationHarnessTests` look for "Cut queued" and "Rope cut" on buttons today; they look for the labels instead.

Each of 1, 2, 3, 5, 7, 9 and 11 gets a scenario on the real page in the merge, and the rule across both lines one of its own: a slow change, then Run, Pause and "Back to building", once with the change accepted and once with it refused.

## The merge with phone-play, deferred with the phone

- **The number between the keys and the page.** A phone is held horizontally only, so the low pages count most. On the page of 473 × 267 units, a window of 568 × 320 CSS pixels, the keys would cover a number in the middle of the page that is wider than about 73 units. The rows of phone-play are looked at in Chrome at that size, and the panel's place is changed if a number is covered.
- **The upright rows of the tests go in this merge.** `SmallWindowTests`, `NumberRowTests`, `BenchPointsTests` and `BenchDrawingTests` still have rows for an upright phone. They are deleted when a phone that is held upright is asked to be turned instead of being given a page. Where such a row has no sideways partner, the same case is played at the sideways size (915 × 412, 740 × 360 or 568 × 320), so that no behaviour loses its test.
- **By touch in Chrome at 915 × 412:** P1, one setting with Undo, one run control with Reset, and −1.5 typed; a hold and a half typed number each end when the page is hidden, also when the player changes to another app. The sizes are measured in CSS pixels.

## Tests that change

- `PalettePlacementTests` presses "Apply parameters" in about 35 places. One helper sets a number and ends the typing instead; what each test asks for stays. The part of a test that proves "Cancel changes nothing" goes with the button, and P3 proves the way back.
- `PalettePlacementTests` and `SmallWindowTests` on the `SpinBox` of the depth: the hold tests of the hotfix move to the step button with the same cases.
- Tests that hold a key or an old prompt: two in `PalettePlacementTests`, one in `ReverseTransmissionArtTests`, four rows in `SupplyControlPortRouteTests`.
- `ElectricalNandTests.LongLoopRefusalNamesTheFirstPartsAndCountsTheRest` and the constant `StatusLineBudget` are deleted. The sentence for a refused loop named the identities of its parts, which mean nothing to a player. It is now one sentence for a loop of any length, so nothing is left to shorten or count. That a loop is refused stays with `ZeroDelayFeedbackThroughTheGateIsRefusedAtomicallyBeforeAnySolve` of the NAND, NOR and XOR gates and with `ConnectionAdmissionTests`. The sentence itself is read on the page in `PalettePlacementTests`. No test has a loop of 41 parts any more.
- Phone-play's test of `NumberStep` over every declared setting comes with the function.

## Acceptance

Native, on the real page scene, unless a row says otherwise.

**The phone is [out of scope for now](../../docs/design/player-experience.md#scope).** Required are the rows as a player with mouse and keyboard meets them. Deferred with the phone, and not counted as proven: the phone's page sizes in P7, where 1440 × 900 stays; the number panel by finger in P6, where the real keyboard stays; and the finger, the swipe and the cancelled touch in P1, P2 and P5. That behaviour is live, so its native tests stay and pass.

- **P1, a hold.** The depth goes from 0 to −4 by one hold on −, in falling steps, and stops at the limit. It comes back to 0.5 by a hold and taps. Undo is not offered for it. While a change of the machine is on the way it can be set too, and the answer leaves it.
- **P2, slips and slow frames.** A finger that slips onto the other half, off the button and off the row keeps its way and pace. A swipe that begins on + scrolls and makes no step, also after slow frames. A mouse that holds + steps in the same way.
- **P3, a setting.** For a part of each kind of setting (number, whole number, choice): a hold changes the machine once, one Undo restores it, and a hold that ends where it began adds no step. A second tap right after the first meets the same button and counts, also when the first answer is slow and when it is a refusal. Numbers that are set in two rows go one after the other. For a part whose sockets depend on a choice, the choice is changed, the socket is connected and the choice is changed back: the connection buttons are always those of the machine, with the same rows still there. No delivered part has a socket of its own to connect from that depends on a choice, so the button that disconnects is what can be seen to change. A locked part shows its numbers and none can be changed.
- **P4, during Run.** A hold on a motor's speed sends one value, the running machine reads it back, Undo gains nothing, and after Reset the authored speed is there. Reset with a number half typed sends nothing.
- **P5, the ends.** Lift, cancelled touch and lost focus, the last without any lift, each keep and commit the number, and nothing steps afterwards. A list that is rebuilt during a hold changes nothing. For Run, Undo, Save, Remove, another part, another lesson and a connection, each with a number half typed and a slow answer: the number is in the machine first and the work is done after it. The same with a refused number: the work is not done, the row shows the old number and the status line says why. A cancelled change drops the Run that waited for it; the test client answers every Cancel with "too late", so this shares its path with a refusal and has no test of its own. A double tap on Run during a slow change starts the machine once. A button that is tapped while a number is being typed gets its tap.
  **Every press while building** that the rule names, with a slow change, a refused one, a slow save, a failed one, a number half typed and one that cannot be read: it is done after the answer, or not done and the status line says the reason, and the next press is done.
- **P6, typing.** −1.5 is typed with the panel for the depth and 2.5 for a setting, by finger only. Digits, delete and done work; minus and point are left out where they cannot be used. The panel does not open for a mouse, and then the field takes a real keyboard. "1,5" and "1.5" both give 1.5. An unfinished number ("-") is refused and the old one returns. + after a typed number steps from the typed one.
- **P7, places and sizes.** At every page size of A25 of [1a](spec-play-connect-1a.md), for the depth, the first and the last setting of the part with the most settings, and a run control: the panel lies inside the page and off its number, and every key, − and + is at least 44 × 44 units. Its place is also worked out for the pages of phone-play, down to 473 × 267 units, with the number at every place of the page.
- **P8, in Chrome with a mouse at 1440 × 900:** P1, one setting with Undo, one run control with Reset, and −1.5 typed.
- **P8a, in Chrome with a mouse at 1366 × 650 and at 1440 × 900, pixel ratio 1:** the depth, a setting and a run control are each clicked. By picture, the caret is seen in the field, also after a digit is typed and in the middle of the number, and the field in use is told at a glance from the fields beside it. Control: after a click elsewhere no field shows a caret or the dark outline.
- **P8b, in Chrome with a mouse at 1366 × 650 and at 1440 × 900, pixel ratio 1:** a rope is cut during a run. "Rope cut" is read from the picture without enlarging it, and so are the level's name, the layer and the atmosphere during the run.
- **P9, no identifier.** For every delivered part: every text of its settings in Build, its run controls in Run, its connection buttons and the four prompts contains no key, no socket id and no name of an enum value. The status line after a refusal is one of 1a's sentences, never an enum's name.
- **P10, the line.** Every ordered pair of turn, remove, number, disconnect, atmosphere, Undo, Save, Load, lesson and Run, asked for behind a slow change, ends in the same commands and the same machine as for a player who waits for each answer. It is played with the page's work going on at once, posted for later, and without any context, as in a browser. With the slow change refused, and with the first of the pair refused, nothing behind it is done and the reason can be read. A refused number with a newer value behind it: the newer one is sent, then Run; if that is refused too, Run is dropped. In Chrome: turn, Save and Remove, each with Run at once after it.

Not proven by these: a real phone. The run log says so.

## Constraints

- No part is named in page code.
- Main thread only. No worker message, solver or save change.
- Forward-only: one row, one step button, one clock, one rule before every use of the machine.
- `Workshop.cs` and `WorkshopGuidance.cs` do not grow. The step button and the number panel have files of their own.
- **What it needs.** `SwipeList` from the hotfix is merged here. Placement is not needed. It is published together with 1a and never alone.
- Tests in proportion: the page classes and the guards by class name; no full round of its own.
