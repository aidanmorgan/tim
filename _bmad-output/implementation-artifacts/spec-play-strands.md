---
id: SPEC-play-strands
title: 'Choose and remove a connection, then connect easily (PLAY-STRANDS, two parts)'
type: 'feature'
created: '2026-12-25'
status: 'ready'
baseline_revision: 'main once it contains PLAY-NEXT part A (branch play-next, read at ae1c227f)'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-tools.md'
---

# Choose and remove a connection, then connect easily

## Why

The owner, 1 January 2027: "we need a way to easily remove the rope, belts, wires etc. as well as easily connect them - they should be selectable and able to be removed".

The owner, 25 December 2026: "we need to be able to connect ropes across multiple elements".

Today a connection cannot be clicked. To remove one, the player chooses a part at one of its ends and finds the right row, such as "Remove power to Toy cannon", in that part's panel. In a Run a rope is cut by the button "Cut rope" in the same panel.

The slice is published in two parts, one after the other:

| Part | What the player gets | Engine |
| :--- | :--- | :--- |
| 1. [Choose and remove](#part-1) | A click chooses any connection; `Delete`, `Backspace` or Remove takes it away; in a Run a click leads to the cut | No change |
| 2. [Connect easily](#part-2) | One rope over many parts, an end that can be moved, a part put into a rope or taken out | `RopeTopology`: a tie holds many ropes |

The binding rules are [Player Experience](../../docs/design/player-experience.md#strands) 4 and 5 for part 1, and [3](../../docs/design/player-experience.md#ropes) and 4 for part 2, without "How long a strand is". The code was read on branch `play-next` at `ae1c227f`. Nothing here is built.

<a id="part-1"></a>
## Part 1: Choose and remove

### The states of a press

```mermaid
stateDiagram-v2
    [*] --> Nothing
    Nothing: Nothing chosen
    Part: Part chosen
    Open: Button down on a strand in front of a part
    Strand: Strand chosen
    Hand: Strand in hand (a tool is taken)
    Run: Run, nothing chosen
    RunStrand: Run, strand chosen

    Nothing --> Part: press on a part
    Nothing --> Strand: press on a strand over the bench
    Nothing --> Open: press on a strand over a part
    Part --> Open: the same press
    Strand --> Open: the same press
    Open --> Part: moved 6 units or more, the part is dragged
    Open --> Strand: let go before that
    Strand --> Strand: next click there, another strand
    Strand --> Part: next click there, no strand left
    Part --> Strand: press on a strand over the bench
    Strand --> Nothing: Escape, empty bench, removed, Undo, Load, another level
    Part --> Nothing: Escape, empty bench, removed, Undo, Load, another level
    Nothing --> Hand: press on a point that can begin
    Strand --> Hand: press on a point that can begin
    Hand --> Nothing: joined, Escape, empty bench
    Nothing --> Run: Run
    Part --> Run: Run, the part stays chosen for its controls
    Strand --> Run: Run, the strand is let go
    Run --> RunStrand: click on a strand
    RunStrand --> Run: Escape, empty bench, rope cut, click on a part
    Run --> Nothing: Back to building
    RunStrand --> Nothing: Back to building
```

Resting the pointer on a strand is no state: it changes the look and the hint line and nothing else. Escape in "Button down" gives up the press. While a strand is in hand, no laid strand can be chosen.

What can go wrong on the way:

| Case | What happens |
| :--- | :--- |
| The removal waits behind another change | It stands in the one line of presses (`AskToBuild(..., ofThisMachine: true)`) and the strand stays drawn and chosen until its turn |
| `Delete` is pressed twice | The second finds it gone and says nothing; it never takes something else |
| The machine refuses, or no answer comes | The strand stays and stays chosen; the page gives the reason |
| Undo, Load or another level before the turn | The strand that is no longer there is not removed; nothing else is |
| The chosen strand vanishes, because its part was removed or the rope was cut | It is let go |
| A second tab, a reload | Nothing is chosen; the kept machine is there |
| The window loses the button's release | The next press gives the old one up, as for a part today (`_Input`) |

### What a press takes

The first of these that lies under the press.

- **Building, no tool:** panel or button; a handle of Move, Turn or Resize; the place of a part in hand; a strand; a part; the bench.
- **Building, with a tool:** panel or button; a lit point; a strand of the tool's kind; a part; the bench. Part 2 puts the end of the chosen strand before the points.
- **In a Run:** panel or button; a strand; a part; the bench.

**A strand and a part under the same press**, without a tool:

1. Parts stay as easy to take hold of as today. Wherever a press takes a part today, a press that moves on by 6 units or more (`PartDragThresholdPixels`) drags that part, from the place of the press, whatever strand runs in front of it.
2. Over a part a strand is taken only on its line: half its drawn width and 5 units more. Over the free bench it is taken within 22 units. "Over a part" is wherever today's rule (`BenchPoints.Press`) finds one. Points 2, 4 and 5 count in a Run too, where nothing is dragged and every press chooses at once.
3. If the button is let go before those 6 units, it was a click, and the strand is chosen. Nothing is shown as chosen until then. Everywhere else a press chooses at once, as today.
4. A strand that the part hides at that place is not taken there; the part is, as today. The same holds over the free bench beside the part: a strand whose nearest place is hidden is neither marked nor taken.
5. **A further click on the same place goes on** to the next that lies there: the other strands, nearest first, then the part, then the first strand again. "The same place" is within 6 units of the last click, with the same picture.

**With a tool**

1. A strand of its kind is chosen and the tool stays taken. Over a part the same narrow line counts. These strands are drawn in front of the parts then, as the points are, so one that runs behind a part or between two that touch can be seen and clicked.
2. A strand of another kind is not chosen. The press takes what lies under it. Where that is the empty bench and no strand is in hand, the page says: "This is a power wire. Put the Rope tool away to choose it."
3. A press on a point that cannot begin a strand because of a connection that ends there says why, as today, and chooses that connection: "Weight already has a rope. It is chosen now, and Remove takes it away." This is the one improvement to connecting in part 1: a wrong connection is found and removed where the player meets it.

### What the player sees

1. **Under the pointer** a strand gets a light band along its whole length, in front of everything. The hint line, where buttons explain themselves, says what it is: "Power wire: Battery to Flipper, Strike. Click to choose it." Nothing floats at the pointer. The pointer shows exactly what a click there would take; over a strand in front of a part that is the strand.
2. **Chosen,** the band has a navy edge too, and a ring stands at both ends. So it differs by shape and not by colour alone. It is drawn over the parts, so the player sees where the strand goes. The look is in [Connection Kinds](../../docs/design/visual-and-ux-design.md#connection-kinds).
3. **The panel** on the right shows its kind as the heading, "Power wire", and below it "Battery to Flipper, Strike", with the same Remove button that a part has. Move, Turn, Resize and Settings are not shown. The line says: "Power wire: Battery to Flipper, Strike. Delete or Remove takes it away."
4. Choosing a strand lets go of the part, and the reverse. There is never more than one thing chosen.
5. **Removed,** the line says what it says today: "Disconnected: Battery from Flipper, Strike." Undo brings back the same connection, a rope with its length, and says what it says today.
6. `Delete` with nothing chosen says: "Choose a part or a connection first." Today's sentence speaks of parts only.
7. In the front view strands can be chosen at every depth, because they are drawn whole there at every depth. Pale parts neither hide them nor take a press.

### A whole rope

While building, a click on any leg of a rope that runs over Pulleys chooses the whole rope, from end to end, and Remove takes all of it in one change and one step of Undo. The words name its two ends and not the Pulleys: "Rope: Weight to Rope anchor." `RopeTopology.Compile` already gives the route; `LooseEndsOf` reads it today. The last leg alone is taken back by Undo.

In a Run the clicked leg alone is chosen and cut, as the button does today.

### In a Run

1. A click on a rope chooses the leg and the panel offers "Cut rope". The words afterwards are those of today: "Cut in a moment", "Cut when the machine goes on" while paused, "Rope cut".
2. The cut is a button and not the click itself: a click only looks, as everywhere in the game, and a rope cut by mistake can only be had back by starting the Run again.
3. A click on a wire or a belt names it and offers nothing: "Power wire: Battery to Flipper, Strike. Press Back to building to remove it."
4. `Delete` cuts nothing. It says "Press Back to building first.", as today.
5. A strand hidden behind a part is reached by turning the view, also while paused.

### Connections that belong to the puzzle

No lesson has any today: a lesson file has no field for them (`solution_connections` is the stored answer), and `WorkshopConnection` has no mark for it. [`PLAY-PREPARED`](spec-play-clear.md#play-prepared) brings them. It then also gives a click on one its words, "This power wire belongs to the puzzle and stays as it is.", as a fixed part says it, with its name and band and without Remove. Part 1 writes no code for a case that cannot occur. What the player himself connects to a fixed part, he can remove.

### Nothing is lost

Every connection that has a row today can be reached by the click. Checked in the code:

- Ropes, power wires and signal wires are drawn from socket to socket (`DrawnConnections`). Belts are drawn where both sockets have a wheel (`MechanicalLinkCompiler.DrawnLinks`), and every turning socket of every present part declares one (15 packages, 19 sockets). A connection that is not drawn could not be clicked, so the theory of row R1 goes over the kinds from the table, and a test asserts for the whole catalogue that each connection two parts admit is drawn.
- A socket with a connection cannot be switched off by a setting (`InactivePort` refuses it), so both ends always have their point while the tool is taken.
- A tool is offered as long as two parts on the bench or in the list fit by its kind, so a laid connection always has its tool.
- **Hidden behind a part:** turn the view, or take its tool: then it is drawn in front of the parts (see above). Without a tool, a strand that parts cover completely cannot be chosen.
- **Between two parts that stand close:** take its tool, click a used point at one end, and press `Delete`. The point says "These are already connected. The signal wire is chosen now, and Remove takes it away." Tried in Chrome with a Signal lamp 0.3 and 0.5 m beside, in front of and behind an Impact switch: it worked at all five places, where without the tool 0 to 2 of about 160 tried places marked the wire.
- **Connections of a fixed part** have a row today; the click reaches them in the same way.

### What goes

- The rows "Remove rope to …" and so on in the parts panel, with `AddConnectionChoices`, `RemoveButton`, `ConnectionKinds.RemoveLabel`, `SocketWords.Remove` and the field `Connection` of `PartButton`.
- "Cut rope" for each rope in the panel of a part. The one button of the chosen rope takes its place, and `_cutViews` becomes that one view.
- `ConnectionAtHand`: the other strands no longer fade while the pointer is on a row.
- The box that holds the settings keeps its place but not its name: `_connectionChoices` and "ConnectionChoices" get a name that says settings. A part without a setting or control has an empty box, which is not shown.
- The sentence of [PLAY-TOOLS](spec-play-tools.md) that a strand takes no press until this slice.

There is no second way to remove beside the click: no list, no row, no key of its own.

### Acceptance of part 1

Native, real page and real engine, in the angled view that a level opens in. "Each kind" is a theory over the table of kinds.

| | The player | sees |
| :--- | :--- | :--- |
| **R1** | clicks a strand of each kind, in the middle and near an end; a rope where it sags; a belt where it runs round the wheel | That strand alone is marked; panel and line name its kind and both ends; the part that was chosen is let go. Control: a click 40 units beside it chooses nothing |
| **R2** | rests the pointer on a strand, then moves off | The band and the hint line's words, and after that neither. What is marked is what the click then takes. If the page says something newer meanwhile, the line keeps that and names the strand again only once the pointer has left it and come back; [part 2](#strand-named-again) changes this |
| **R3** | presses `Delete`, `Backspace` or Remove, for each kind, and then Undo once | The connection is gone, both parts stay, the line says so; Undo brings back an equal machine, a rope with its length. `Delete` twice removes one |
| **R4** | clicks the middle leg of a rope that runs over two Pulleys and presses Remove, then Undo | The whole rope is marked and named by its two ends; all legs go, and one Undo brings all back |
| **R5** | with a strand chosen presses `Escape`; or clicks the bench, a part, Run | It is let go and is still there. With a tool taken the first `Escape` lets go of the strand and the second puts the tool away |
| **R6** | clicks twice where two strands cross | First the nearer, then the other |
| **R7** | clicks a strand where it runs in front of a part, and once more there | First the strand, then the part. Where the part hides a strand, the first click takes the part |
| **R8** | presses at that same place and drags | The part moves exactly as by the same drag begun beside the strand, and the strand is not chosen |
| **R9** | with a tool taken clicks a strand of its kind, also one behind a part; a point that is full; a strand of another kind | The strand is chosen and the tool stays; the reason and the connection there, chosen; the sentence that names the kind and the tool to put away |
| **R10** | in a Run clicks one of two ropes between the same two parts and presses "Cut rope", running and paused; then clicks a wire | That leg alone is cut, with today's words; the wire is named and has no button; Back to building brings the rope back |

In Chrome on the live site, with mouse and keyboard only: R1, R3, R7 and R8 for each kind, R4, R9 and R10, and removing a wire in a lesson.

### Files and tests

| File | Change |
| :--- | :--- |
| new `ui/StrandPicking.cs` | Pure: from drawn lines on the page, a pointer and a reach to the strands there, nearest first, boxes before exact distances; and the next one of a further click |
| new `ui/WorkshopChosenStrand.cs` | The strand under the pointer and the chosen one, its words, Remove, cut, letting go |
| `ui/WorkshopConnections.cs` | Each drawn segment knows its connection, so what is drawn is what is hit; the rows go |
| `ui/WorkshopStrands.cs`, `ui/WorkshopStrandWords.cs` | The press with a tool; the point that is full; drawn in front; `RemoveButton` and `ConnectionAtHand` go |
| `ui/Workshop.cs`, `ui/WorkshopGuidance.cs` | The open press in `ClickAsync` and the release; `DeleteAsync` for both; Remove shown for both. Neither file grows |
| `ui/WorkshopBenchPress.cs` | The order of a press; whether a part hides the strand |
| `ui/WorkshopTools.cs`, `ui/WorkshopButtonWords.cs`, `ui/WorkshopPartWords.cs`, `ui/WorkshopBuildWords.cs` | The step of `Escape`; the hint line; panel heading; what can be done |
| `ui/WorkshopSettings.cs`, `ui/ConnectionKinds.cs`, `ui/SocketWords.cs`, `ui/UndoWords.cs` | What goes, above; one sentence for a whole rope |
| `ui/BenchDrawing.cs` | The band and the rings |

New tests: `StrandPickingTests` (distances, crossing, order, next click) and `ChosenStrandTests` (R1 to R10). Tests that press a row or read it today and now click the strand: `RopeArtworkTests`, `RunCommandOrderTests`, `WaitingPressTests`, `PressOrderTests`, `NumberRowTests`, `SocketWordsTests`, `PlayWordsTests`, `PlayerWordsTests`, `DrawOnChangeTests` and `WorkshopIntegrationHarnessTests`. `HandTests` and `ReverseTransmissionArtTests` call `ChangeConnectionAsync` and follow if it is renamed; `PalettePlacementTests` finds the settings by the name "ConnectionChoices". What they prove of waiting, order and refusal stays; only the way to the press changes. The sentences about rows end with the rows. `tools/e2e/workshop-driver.ts` counts panel rows for the browser suites, which are deferred; correct its count and comments.

Testing before the push: page and interface, so the hook, these classes, the source-scan and static-gate classes, the affected Node harnesses, and a short Chrome check. No full round.

### How to build it

One commit each, compiling and passing:

1. `StrandPicking` with its tests; segments know their connection. Nothing to see yet.
2. Choose, band, names, panel, letting go (R1, R2, R5, R6).
3. Strand against part: the open press, hiding, the next click (R7, R8). On its own, because it touches how parts are dragged.
4. Remove, Undo, a whole rope (R3, R4).
5. The tool and the full point (R9).
6. The Run (R10), and in the same commit the rows, "Cut rope" in the part's panel and their helpers go; the tests above move to the click.

To find out first, before commit 3: how to tell whether a part hides the strand at the pointer. The outline of a part is a convex hull and covers empty space, and the placing search uses solids where they were built, not where they are in a Run. Proposed: the ray against the drawn meshes (`AuthoredRenderMeshes`) of only those parts whose outline holds the pointer, and no hiding by a part that is seen through. If that costs too much at each move of the pointer, keep the answer until pointer, view or part changes; do not go back to the hull.

Risks:

- `MachineWorld.RopeOf` throws while the installed scene is older than the construction. Choose from what is drawn, and look up the rope only on a newly installed construction, as `DrawnConnections` does.
- In a Run ropes move under a pointer at rest, so the strand under it is worked out again in each frame, by the rule of the click; what is drawn changes only when the answer does. With 150 strands a move of the pointer stays within a frame.
- The page draws only when something changes (DRAW-ON-CHANGE). Band and rings compare before they write.

<a id="part-2"></a>
## Part 2: Connect easily

It begins when part 1 is live. What makes connecting hard today, worst first, from the code and the two rounds of trying to break the live game on 1 January 2027:

| What the player meets | What he gets | Stage |
| :--- | :--- | :--- |
| "Weight already has a rope.": a second rope cannot be tied to a part, so nothing can hang from two ropes, or under a part that already hangs | A tie holds any number of ropes | 1 |
| A rope over three parts is three changes and three steps of Undo | One rope, one step | 2, 3 |
| A wrong end means removing and laying anew | The end is moved | 4 |
| A Motor's belt beside a Rack drive, which gives turning too: "Nothing on the bench fits here yet." while the Rack drive is brightly lit | Only what fits is lit, and the sentence says that both give | 4 |
| A Pulley cannot be put into a rope that lies already | Pull the rope onto it; "Take out" | 5 |

<a id="strand-named-again"></a>

**First, before stage 1: a strand is named again when the pointer moves along it.** Left over from part 1, found in Chrome on 2 January 2027.

- **Fault:** when the page says something newer while the pointer is on a strand, the line does not name that strand again until the pointer has left it once. The band is drawn and a click chooses the strand all that time.
- **How a player meets it:** he pulls a part, presses `Escape` and moves along its rope. Or he rests on a rope, presses Undo and moves along it: the line stays at "Undone: Rope anchor moved."
- **Cause:** `ShowButtonWords` in `ui/WorkshopButtonWords.cs` takes a strand as newly reached only when it is another one than before.
- **Repair, about 3 lines there:** a strand whose words were covered is newly reached once the pointer is further than `PartDragThresholdPixels` from where the strand last spoke. So newer words stay while the hand rests or trembles, and a refusal stays as now.
- **Test:** `TheStrandUnderThePointerIsMarkedAndNamed`, extended: Undo with the pointer on the rope, rest there and the message stays, move along the rope and the name comes. It must fail first.

**The very short wire.** A signal wire between two parts 0.3 m apart can be 9 to 12 units long on the page. At the zoom a level opens in, the parts cover it and no click without a tool chooses it; the way by the tool works ([Nothing is lost](#nothing-is-lost)). When part 2 changes what a press takes, that way has to stay.

Refusals that name the part and the tool stay with `PLAY-CONNECT-3` and `PLAY-NEXT` part B, and marks for what is missing with `PLAY-CONNECT-4`. Part 2 may be published in two steps, stages 1 to 3 and then 4 to 6.

### Engine work

1. **A tie holds any number of ropes.** In `RopeTopology`:
   - `Full` refuses a guide that has two spans, and no longer an anchor or load that has one.
   - `Rope` and `Compile` end a route at a tie. A route begins at each span that leaves a tie, or at an open guide, and runs over guides only.
   - Ring and "meets a part twice" are judged for one route, as today.
   - Two legs between the same two sockets are `AlreadyConnected`.

   The rule reads the declared `RopeAttachmentRole` and no part. The solver stays: it already takes many spans on one body, and each route is one length row. The order of `Compile` must not depend on the order in which ropes were laid.
2. **No change of the wire.** `MachineWorld.RopeOf(connection)` finds the span of a connection by both sockets.
3. A knot is no body. It is a point of the part it is tied to. A rope tied to a rope is not offered.

### Decisions of part 2

1. Nothing about sections is saved. A section is worked out from the connections by `RopeTopology`, the one place that knows it.
2. **Laying over guides.** The legs stay on the page until the rope reaches a tie or is put away; then they go to the machine as one change. Until then the offers judge the machine with these legs added. Every command puts the strand down first and depends on the answer: it waits behind that change, and is not done if the change is refused. Undo then takes these legs back. Opening a save or another lesson is such a command, so the legs are kept with the machine that is left. The list of saves alone is none.
3. Every edit is one construction, minus some connections and plus others, judged by `ConnectionAdmission` and sent once through `SubmitUndoableConstruction`: laying on, moving an end, adding a part, taking one out, joining, removing. If it is refused, nothing has changed. The removal of part 1 goes through it too.
4. Laying on from a knot without a break replaces the last step of Undo by one that holds all of it. A press elsewhere, another command or putting the tool away ends the row.
5. A guide laid into a rope keeps the rope's two ends. A tie laid into it makes two sections. From then on a click chooses the section, which until part 2 is always the whole rope.
6. A new or changed leg is measured, as a new rope is today. Setting a length is the next slice.
7. The end of the chosen strand is taken before a lit point (rule 5), so pulling an end never begins a new strand. A click on a knot without a strand in hand goes on from it; if a section is chosen there, a drag moves its end and a click goes on. At a tie this replaces "the full point chooses its rope" of part 1, because no tie is full any more; for a guide, a power input and a turning socket that stays.
8. **Three lines say what the player could not find out** in Chrome; no press changes. The words are in the player experience, [rules 2.3, 3.1 and 3.3](../../docs/design/player-experience.md#drawing). The setting comes from the part's declared parameter and the port's `Availability`, the guide from the ports' `AttachmentRole`, so no part is named in the code.
   - After a rope is tied: "Click Weight again to go on from there." "Again" is true for a double click and for a later single click.
   - A switched-off point names its setting, in the refusal and in the advice.
   - The first line with a rope in hand names a guide that it can run over, if a free one stands on the bench. One of the list is not named: taking it from there puts the rope away.

<a id="strand-in-hand"></a>
### The strand in hand, state by state

Drawn before stage 3, as decision 24be asks, and drawn again before the repair of each review. "Legs" are the legs laid over guides that are still on the page only.

```mermaid
stateDiagram-v2
    [*] --> Empty: a tool is taken
    Empty --> InHand: click on a point
    InHand --> InHand: click on a guide with room, one leg more
    InHand --> InHand: click on what does not fit, the reason shows
    InHand --> Sending: click on a tie, a wire or a belt point
    InHand --> Sending: put down with legs
    InHand --> Empty: put down without legs
    Sending --> Empty: accepted, one step of Undo
    Sending --> Refused: refused, the same strand, the page says why
    Refused --> InHand: click on a guide, or on what does not fit
    Refused --> Sending: click on a tie, or a command
    Refused --> Empty: Escape or the free bench, nothing is laid
    Empty --> InHand: click on the knot, goes on in the same step of Undo
    Empty --> [*]: Escape leaves the tool, or another machine is opened
```

**Waiting is no state of the hand.** Each click with the tool, each putting down and each command is one press in the page's one line. What the click was on is noted at the click; what it does is decided in its turn, when the presses before it are done. With an empty line that is at once. So quick clicks do what slow ones do.

"Put down" is `Escape`, a click on the free bench, a second press on the tool, another tool, a part of the list, and each command of this table. It looks at the hand in its turn too.

| Pressed | Nothing in hand | In hand, no legs | In hand with legs |
| :--- | :--- | :--- | :--- |
| Run | Run | Put down, then Run | The open rope is laid, then Run starts with it |
| Undo | Takes back the last step | Put down, then takes back the last step | The legs are laid and taken back: the machine is as before the rope |
| Remove | Removes what is chosen | Put down; nothing is chosen | The open rope is laid; nothing is chosen |
| Save, Start again | Done | Put down, then done | The open rope is laid, then done |
| Load | The list of saves opens | The same; the strand stays in hand | The same; the strand stays in hand |
| A save or another lesson is opened | It opens | Put down, then it opens | The open rope is laid, then it opens. Undo after a load, or coming back to the lesson, shows the rope |
| Another difficulty | It is set | Put down, then it is set | The open rope is laid, then it is set |
| Another air or gravity | It is set | The same; the strand stays in hand | The same; the strand stays in hand |
| `Escape` | Lets go of the chosen strand, then of the names, then of the tool | Put down | The open rope is laid, its end is loose |

| Pressed while a change is checked | What happens |
| :--- | :--- |
| A click with the tool | What was clicked is marked, and the line says that it goes on once the last change is done. It is done in its turn |
| A command, another tool, a part | The putting down and then the command stand behind the clicks. The hand is empty by then if a click has finished the strand, so nothing is laid twice |
| `Escape`, and clicks or commands wait | They are dropped and the line says so. The strand stays as it is |
| A click on the free bench with nothing in hand, chosen or named, and no click waits | The line says nothing, because nothing comes of it |
| `Escape`, and nothing waits but earlier steps back | The next step back joins the line, and the page says what this step puts away. No `Escape` drops the step of another |
| A save or another lesson is opened | It stands in the line as every command does, behind the putting down |

- **A click that waited** counts only if its point is still there, switched on, and at the place where the page showed it. Otherwise it is refused with the reason, and the row of ropes that one Undo takes back ends there. The same holds when the tool has changed.
- **The hand is emptied by the answer alone.** While the machine checks the strand, the strand lies still up to the point that was clicked. A refusal leaves it in hand, so nothing is ever put back.
- **If the laying is refused,** what waits behind it is not done, as for every press that waits. The page says both, and nothing in the machine has changed. This holds too when the refusal comes at once, before the command stands in the line.
- **If a click asks which point is meant,** the clicks behind it are dropped and the page says so. They were made before the player could see the question, which stays.
- **No dead end:** each state has a way out by `Escape`, and no state waits for anything but the answer to a change that was sent. The next `Escape` after a refusal drops the strand without sending it again. A reload of the page loses a strand in hand, as it loses every change that is not saved.
- **The legs are kept as pairs of points** and measured when they are sent. So a change that was still under way when they were laid cannot leave them with a wrong length.

### What goes with part 2

- The rule that a tie holds one rope, in `RopeTopology`, in its tests, and in the pages [CAT-058](../../docs/planning/elements/CAT-058-rope_anchor.md) and [EL-205](../../docs/planning/elements/EL-205-rope.md). "Pulley already has a rope running over it." stays for a pulley that has its rope; "Weight already has a rope." goes.
- Each leg sent by itself.

Every test that asserts `RopeEndTaken` on an anchor or a load now states the new rule; on a guide it stays.

### Acceptance of part 2

Native, real page and real engine.

- **S1** Weight, two pulleys, weight: four clicks, one rope, one Undo. In Run the heavier weight sinks and the other rises.
- **S2** Anchor, weight, double click there, second weight: one row, one Undo. In Run both hang still, the lower under the upper. Cutting the upper leg lets both fall; cutting the lower leg drops the second alone.
- **S3** Two ropes from two anchors hold one weight between them; with one removed it swings to the other. A third rope on it is taken too.
- **S4** Control for S2: the same three parts with a pulley in the middle share one length: pulling one end down raises the other.
- **S5** Put away over a pulley: the laid legs stay, are dashed, and hold nothing in Run; a click on the open end goes on. `RopeTopology.Route.Complete` is false until then.
- **S6** Removing one section leaves its neighbours, and one Undo brings it back.
- **S7** An end is moved by a drag and by two clicks. Onto a part that does not fit: the reason shows and the machine is equal to before. Back onto its own point: no step of Undo.
- **S8** A pulley is added to a rope and taken out: the rope has its two ends each time. A weight tied into it makes two sections; "Take out" joins them; at a knot of three sections it is not offered.
- **S9** A Motor and a Rack drive alone: with the belt in hand neither is lit as fitting, and a press says that both give.
- **S10** The same machine laid in another order gives the same routes. Save, load and Reset give it back.
- **S11** "A helping weight" and "The long way round" are solved by their stored answers. Both lessons are planned, so the game does not open them yet, and their content still has the earlier form. The test builds their machines from it, with each Weight's stored middle turned into the place of its base.
- **S12** Undo pressed with two legs laid over pulleys and the strand still in hand leaves the machine as it was before the rope. Run pressed there starts with the open rope laid. Save pressed there holds the open rope.

| Row | Test | Stage |
| :--- | :--- | :--- |
| S1 | `FourClicksLayOneRopeOverTwoPulleys`, `ARopeGoesOnOverPulleysUntilAPartHoldsIt` | 3 |
| S2 | `AWeightIsHungUnderAWeightWithoutABreak`, `AQuickDoubleClickGoesOnFromTheKnot`; the two cuts in `KnotTests.AWeightUnderAWeightHangsByASectionOfItsOwn` | 1, 3 |
| S3 | `KnotTests.ManyRopesHoldOneWeightBetweenThem`, `KnotTests.OneAnchorHoldsThreeWeights` | 1 |
| S4 | `KnotTests.AWeightUnderAWeightHangsByASectionOfItsOwn` | 1 |
| S5 | `ARopePutAwayAtAPulleyHoldsNothingUntilItGoesOn`; that the open rope is dashed comes with stage 6 | 3 |
| S6 | `OneRopeOfARowIsTakenAwayAlone` | 2 |
| S7, S8, S9 | Not built yet | 4, 5 |
| S10 | `KnotTests.TheOrderOfLayingDoesNotChangeTheRopes` | 1 |
| S11 | `KnotTests.ARopeLessonLightsItsLampWithItsStoredAnswer`. A control: it passes without this slice too, and shows only that the lessons still work | 3 |
| S12 | `ARopeLeavesTheHandAtAPulley`, `RunPressedTwiceWithARopeInHand` | 3 |

The [states of the strand in hand](#strand-in-hand):

| What happens | Test |
| :--- | :--- |
| Clicks while a change is checked are done in their turn | `QuickClicksLayTheSameRopeAsSlowOnes`, `ALegThatDoesNotFitLeavesTheOnesBeforeInHand` |
| A click that waits shows at once, and a second one there does nothing more | `ASecondClickOnAPartThatWaitsChangesNothing` |
| A click that waited is refused when its part is elsewhere, turned or gone | `AClickThatWaitedIsRefusedWhenItsPartIsNotWhereItWas`, `AConnectionToAPartThatHasGoneSaysWhy` |
| A command pressed twice while the rope is checked | `ARopeIsLaidOnceWhateverIsPressedWhileItIsChecked` |
| A refusal leaves the strand in hand, and what waits is not done | `ARopeOfManyLegsThatTheMachineRefusesStaysInHand`, `ARefusedConnectionStaysInHand` |
| A command behind a strand that is refused at once is not done | `NothingIsDoneBehindARopeThatIsRefusedAtOnce` |
| A save or another lesson keeps the legs with the machine that is left | `ARopeLeavesTheHandAtAPulley` (Load, Lesson) |
| Another difficulty lays the rope in hand first, and is not set if that is refused | `AnotherDifficultyLaysTheRopeInHandFirst`, `ADifficultyBehindARefusedRopeIsNotSet` |
| A click that is out of date ends the row of ropes | `AnOutOfDateClickEndsTheRowOfRopes` |
| A click that asks which point drops the clicks behind it | `AQuestionDropsTheClicksBehindIt` |
| A click on the free bench waits only when something comes of it | `AClickOnTheFreeBenchWaitsOnlyWithSomethingInHand` |
| `Escape`, step by step and after a refusal | `EachEscapeGoesOneStepBack`, `EscapeSaysWhatItsNextStepPutsAway`, `EscapeDropsARopeThatTheMachineHasRefused` |
| The list of saves | `TheListOfSavesLeavesTheRopeInHand` |
| Undo names a rope that went on by its two ends | `UndoNamesARopeThatWentOnByItsTwoEnds` |
| The line offers a further click only where it goes on | `AWeightIsHungUnderAWeightWithoutABreak`, `TheLineOffersNoFurtherClickWhereItBeginsNoRope` |
| The line names a Pulley only where a free one stands on the bench | `TheLineNamesAPulleyOnlyWhereThereIsOne`, `AStrandThatIsPutAwayIsSpokenOf` |
| The refusal and the advice name the setting | `APartThatIsSetOtherwiseNamesTheSetting`, `AToolWithNothingToDoNamesTheSettingThatHelps` |
| Each of these lines fits at 1280 × 720 | `EveryRefusalStandsWholeOnTheHintLine` |

In Chrome on the live site, with mouse and keyboard only: S1, S2, S7 and S8. Both rope lessons join them once the game opens those lessons.

`RopeTopology` is shared by all, so one full local round runs at the end.

### Plan of part 2

Each stage is one commit that compiles and passes its tests.

**Stage 1. Ties hold many ropes** (`engine/gpu/RopeTopology.cs`, `engine/gpu/ConnectionMachine.cs`; S3, S4, S10)
- `Full` refuses only a guide with two spans.
- `Rope(end)` answers `[end]` for a tie. For a guide it follows its one span until a tie or an open guide. The route a new span would make is both of these lists together; ring and "meets a part twice" are judged on it, as today.
- `Compile` walks the endpoints in their order. A route begins at each unvisited span of a tie, and at a guide with one span; it ends at the next tie. The spans of one tie are taken in the order of their other endpoints. Today they stand in the order in which they were laid, which would make S10 fail as soon as a tie has two.
- The same two sockets twice is `AlreadyConnected`. The cause exists; first test whether `ConnectionMachine` already gives it for a rope.
- `WorkshopPhysicsCompiler.CompileConnections` and `ValidateTensileRoutes` take routes one by one and should need no change. A test on a tie with three ropes shows it.
- Failing tests first: three ropes on one anchor; two orders of laying, one result; anchor, weight, weight with separate lengths; the pulley control.

**Stage 2. One edit, one construction** (new `ui/StrandEdits.cs`; S6)
- One function takes the connections to drop and the pairs to join, asks `ConnectionAdmission.Prepare(without)` and `Ask(joins)`, and sends the result once through `SubmitUndoableConstruction`. `ReconnectAsync` and the removal of part 1 then go through it.
- Laying on from a knot replaces the last step of Undo (decision 4). This needs one new operation of the Undo list: replace the last step if it is this strand's. `PLAY-NEXT` moved that list to `ui/WorkshopUndo.cs`.

**Stage 3. Legs in hand** (`ui/WorkshopStrands.cs`, `ui/StrandOffers.cs`; S1, S2, S5, S12)
- [PLAY-WORDS](spec-play-clear.md#laying-strands-without-guessing) already keeps the rope in hand at a guide, with each leg sent by itself. This stage replaces that: one change and one step of Undo for the whole rope. Its sentences stay.
- The tool holds the end in hand and the legs laid so far. `StrandOffers` is prepared for the construction with these legs.
- A tie or putting away sends them all. Every command puts the strand away first and then waits in the same queue, also opening a save and another lesson.

**Stage 4. Moving an end** (S7, S9)
- The rings at the ends of the chosen strand can be taken. First find out why the Rack drive is lit; the sentence for two that give exists.

**Stage 5. A part put in and taken out** (S8)

**Stage 6. Look**
- A rope over a wheel is drawn along its rim: it meets the wheel where the engine's way touches it and follows the rim to where it leaves. `c310faeb` draws it straight to the top of the Pulley. Test: at a Pulley between two Weights every drawn point lies at least the wheel's radius from its axle, and both legs hang beside the wheel. Control: at a tie the rope ends at the socket.
- Hanging curve and twin belts, which PLAY-TOOLS left out; dashes for an open rope. The navy edge comes with [PLAY-CONTRAST](spec-play-clear.md#play-contrast).
- What is drawn stays what is hit, so the choosing of part 1 follows.
- CAT-058 and EL-205.

## Known faults with slices of their own

Neither part repairs these:

- A rope cut at a Pulley in a Run stays tied to the wheel on one side.
- A rope, wire or belt stays behind while its part is dragged, turned or resized, and jumps to it on release.
