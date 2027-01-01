---
paths:
  - "**/ui/**/*.cs"
  - "**/scenes/*.tscn"
  - "**/CuriousContraptions.web/**/*.html"
  - "**/CuriousContraptions.web/*.cs"
---

# Page and player controls

Before you code new or changed behaviour, [draw its states](../../_bmad/custom/bmad-loop-protocol.md#draw-the-states).

**Who it is for**
- A player at a desktop or laptop with mouse and keyboard, at page sizes from 1280 × 720 to 1920 × 1080. Add nothing for phones; leave the existing touch code and its tests in place.
- Everything opens in the angled 3D view. The front view is only an option.

**No part is named here**
- Build every control from the part's declarations. Do not test for a part or write its name.
- What differs by kind of connection is one row in the table in [ConnectionKinds.cs](../../ui/ConnectionKinds.cs), keyed by the enum. An unknown value throws; it gets no default.
- Keep enums as enums. Turn them into words only where the text is shown.

**Connections**
- The player makes and edits ropes, belts, power and signals with the tools at the top of the page. A tool belongs to a kind of connection, not to a part.
- One rule decides what fits. The lit points, the refusal and the final edit all use it.

**Presses and tasks**
- Presses and edits stand in one line and are done in order. If one is refused, what waited behind it is dropped. Use [WorkshopPresses.cs](../../ui/WorkshopPresses.cs); start no second path.
- Commands to the machine go through `AskMachine` ([WorkshopRunCommands.cs](../../ui/WorkshopRunCommands.cs)).
- Show the result of Run and "Back to building" at the press, not when the answer comes.
- Write no `async void`: `void _Ready() => Startup = StartAsync();`. The task catches its own failure, passes it to `HandlerFailed` and stays where its owner can await it. Nor an async lambda given to an event or an `Action`: lint or the build refuses it.
- A method that catches everything has its name in the CA1031 list in `.editorconfig`.
- Slowness ends nothing. Say what is happening and let the player decide.

**Words**
- A refusal is a typed cause turned into plain words by [WorkshopRejectionWords.cs](../../ui/WorkshopRejectionWords.cs), shown at the pointer and on the status line. Say what the player can do. Exception text goes only to the log.
- The player reads "Back to building", never "Reset".
- A button that is off says why on the status line. Use no tooltips and no floating bars.
- Give no button to something that does not work yet.

**Looks and keyboard**
- Take colours, sizes and contrast from the [visual design](../../docs/design/visual-and-ux-design.md). The smallest text on the page is 13 px.
- Colour is never the only difference between two things.
- Every control can be reached with the keyboard. `Space` is only Run and Back to building.

**Work per frame**
- Aim for 30 to 144 drawn frames a second, paced by the display. 32 is the guide for playable. Neither is a gate.
- Do the page's work once in each drawn frame. Use nothing from Godot's physics step: it repeats in a late frame and makes a slow page slower.
- Compare before you write. What has not changed is not built or drawn again.
- Everything shown in one frame (bodies, ropes, lamps, clock) is read from the one playhead.

**[The kept machine](../../docs/design/player-experience.md#kept)**
- Save adds and never replaces. No old save is converted. Building never waits for the browser's storage.

More: [player experience](../../docs/design/player-experience.md). The linked files in `ui/` are the ones to copy.
