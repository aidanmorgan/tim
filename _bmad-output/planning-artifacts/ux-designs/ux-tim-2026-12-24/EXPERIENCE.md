---
name: Curious Contraptions, connecting parts
status: proposed
updated: 2026-12-24
sources:
  - docs/design/player-experience.md
  - docs/design/visual-and-ux-design.md
  - _bmad-output/playtest-plan.md
---

# EXPERIENCE: connecting parts

A working document: the evidence, the reasons, the flows and the slices. The binding rules are in [Player Experience](../../../../docs/design/player-experience.md). They are not repeated here; if anything differs, that document counts. The look is in [DESIGN.md](DESIGN.md).

**Vision, the owner's words (24 December 2026):** "I think we need to invest a lane in the playability of the game - connecting ropes and power etc. is quite difficult and non obvious at all, the UX really needs some work."

## Foundation

- The game is a physics puzzle, played in the angled 3D view, in Chrome on an Android phone and on a computer.
- **Finding:** the player looks at the bench, but connecting happens in a panel. Nothing on the bench says that a part can be connected, where to press or what fits. The numbers are in the [playtest plan](../../../playtest-plan.md).
- **Answer:** connecting moves onto the bench and the panel steps for it are deleted.

## Information Architecture

| Place | Before | After |
| :--- | :--- | :--- |
| Bench | Parts and strands only to look at | Points, strand in hand, names, reasons, Remove |
| Parts panel or drawer | Connect, confirm, disconnect, cut, move, turn, remove | The list, and four tools with words |
| Status line | The only prompt | Repeats what the bench says |

## Voice and Tone

Short, plain, about the thing in the player's hand. "Signal lamp takes a signal, not power." No identifiers, no "socket", "invalid" or "rejected". "Choose", not "click" or "tap".

Names for the declared sockets of today [ASSUMPTION; the package owns the final word]:

| Declared id | Name |
| :--- | :--- |
| `Supply`, `PowerIn` | Power out, Power in |
| `ActivationOut` | Signal out |
| `ActivationIn` | lamp: Signal in; cannon: Fire; counter: Count; fan, delay, timer: Start; spring: Let go |
| `Drive`, `DriveIn` | Turning out, Turning in |
| `Tie`, `TieA`, `TieB` | Rope; Rope left, Rope right |
| `FirstIn`, `SecondIn`, `SetIn`, `ResetIn` | First, Second, Set, Reset |
| `ExtendIn`, `RetractIn`, `ExtendedOut`, `RetractedOut` | Push out, Pull back, Power when out, Power when in |

## The coordinator's ideas, tested against the evidence

| Idea | Verdict |
| :--- | :--- |
| A selected part shows large, coloured, named points | Yes. It replaces the rings, which today cover the part and its sockets. |
| Pressing one lights what fits, fades the rest, live strand | Yes. Today the bench does not change at all after "Connect". |
| Dropping near a part connects to its best socket, asks if two fit | Changed. There is no "best": one fits, or the player chooses. Requirement 269 says the same. |
| A fresh part offers its neighbour | Kept, but last and narrow: one missing socket, exactly one neighbour. More would solve puzzles and fill the bench with offers. |
| A tap on a strand selects it and offers Remove | Yes, and its ends can be moved, so that a mistake is not a new start. |
| Colour and shape | Yes, and the strand has a pattern too: power and belt are both navy today. |
| Reason at the finger | Yes, with parts that take this kind. The placement lane's panel is used. |
| Missing sockets show before Run | Yes, and during Run, where the question "why does nothing move?" comes up. It needs a declared fact. |
| One wordless demonstration | Kept, last: if points work, most players will not need it. |
| *Added* | Start from either end; rope that goes on over a pulley; pulley dropped on a rope; tools with words. All four come from failures seen. |

## Component Patterns and State Patterns

A point is: shown, lit, snapped, taken, or missing. A strand is: in hand, connected, selected, loose (rope), or cut. A part is: plain, selected, fitting or faded. The rules say when.

## HUD, Interaction and Input

| Do | Finger | Mouse | Keyboard |
| :--- | :--- | :--- | :--- |
| Take a point | Tap or drag | Click or drag | Enter |
| Go to what fits | Tap or let go | Click or let go | Tab, Enter |
| Put away | Tap empty bench, Cancel; letting go of a drag there keeps the strand | the same, Escape | Escape |
| Select a strand, remove | Tap, Remove | Click, Remove | Tab, Delete |
| Move the view meanwhile | Two fingers; one after a tap | Right-drag, wheel | Q, E, WASD |

A hint of vibration when the strand snaps, where the browser allows it [ASSUMPTION].

## Accessibility Floor

- Everything a drag does, two presses do too (WCAG 2.2, 2.5.7).
- Targets are at least 44 CSS pixels at phone size. Kinds differ by shape. Edges have at least 3:1 contrast.
- No time limit, no hover, no movement with reduced motion. Status words are readable text.

## Key Flows

1. **Mia, eleven, phone: power.** She puts down a battery and a motor. The motor carries a small open bolt. She taps it: the battery's bolt lights and everything else fades. She drags to it; a coral wire snaps in. **Climax:** Run, and the wheel turns. *If it fails:* she drags to the lamp; "Signal lamp takes a signal, not power." stands above her finger, and the strand is still in her hand.
2. **Tom, on a computer: two weights over a pulley.** He takes the rope point of the left weight and clicks the pulley. The rope goes on from the pulley to his pointer. He clicks the right weight. **Climax:** one weight sinks, the other rises. *If it fails:* he had tied the weights directly; he drops the pulley's point on the rope and it runs over the wheel.
3. **Ann, one hand, phone sideways: a mistake.** She has wired the switch to the wrong lamp. She taps the wire, drags its end to the other lamp. **Climax:** one gesture, nothing built again. *If it fails:* the other lamp is taken; the wire goes back and the words say why.

## Inspiration & Anti-patterns

- From sources that could be read: magnetic snapping with a preview, a target that reaches beyond its edge, the finger not covering the feedback, and another way than dragging (Nielsen Norman Group on drag and drop; WCAG 2.2).
- From general knowledge only, not checked: Contraption Maker and The Incredible Machine draw a rope from part to part with pulleys on the way; Besiege and Poly Bridge show where a piece will hold before it is put down; LittleBigPlanet and Zelda's building games mark a joint with a glow and undo it by a direct act on the joint. No page found describes these in detail. Nothing of their artwork is used.
- Anti-patterns, all in the live game: names from the code, confirmation far from the act, silence after a press.

## Slices, in the order of delivery

Each case that a player can see is played on the live site with human controls, with mouse and keyboard at the [page sizes](../../../../docs/design/player-experience.md#scope) of a computer. What this document says about a phone is deferred with it.

| Slice | Player benefit and acceptance | Work and conflicts |
| :--- | :--- | :--- |
| **0. What fits** | Nothing new to see. The engine answers what fits, and names one cause and what is in the way. Native rows are in the [spec](../../../implementation-artifacts/spec-play-connect-0.md). | The rule in its own engine file, `WorkshopConnections.cs`, `RopeTopology.cs`, the signal and supply graphs, the refusal enum and about 60 assertions. After signal nodes is published. One full test round. |
| **1a. A sound phone page** | Every lesson opens and is played by touch. Move, Turn, Settings and Remove have words and stand above Run. The present buttons say "Connect Power in". Rows are in the [spec](../../../implementation-artifacts/spec-play-connect-1a.md). | phone-play merged with the placement lane, its open findings, the names in every package with sockets, the lesson texts that say "click". |
| **1b. Points and drawing** | Battery to motor, motor to conveyor, switch to lamp and weight to anchor, each in 3 taps, and each with one drag. Starting from the motor works. A delay box can be wired to itself. Set/Reset latch with a switch: the player is shown two named points. A selected ball-sized part can still be dragged by its middle at the default zoom of a phone, with the camera of phone-play. A drag let go over empty bench keeps the strand; a second finger during a drag connects nothing. A lesson without connections shows no points. Putting the strand away changes nothing. Undo takes back one strand. No identifier is on the page. The time until all points are lit is measured on a slow phone with a large machine. | `ui/WorkshopConnections.cs` (`ChooseConnectionTarget` goes), `Workshop.cs`, new files for points and strand in hand. After slices 0 and 1a. Lesson hints that say "choose Connect" change here. The e2e driver and tests that look for "Connect ..." change with it. Element lanes that add packages must use plain names. |
| **2. Strands** | Four kinds can be told apart in a grey picture. A tap on each kind selects it; Remove, Undo; an end moves to another part. Two crossing strands can both be chosen. A short strand under its parts is reached by its taken point. An end put back on its own socket changes nothing. Cut in Run cuts the leg that was tapped, also with two ropes between the same two levers; Remove takes the whole rope. | `ui/WorkshopConnections.cs` finds a rope by its two parts with `Single`, which throws when two ropes run between them: match by both sockets, or let the drawn leg carry its connection. The play-faults lane changes how ropes are read there. |
| **3. Reasons** | Battery to lamp, two batteries to one motor, latch to delay, a second rope on an anchor, a ramp: each gives its sentence at the finger and names a part that takes this kind. | Words only: one sentence for each cause, and the technical texts go. |
| **5. Ropes over pulleys** | Two weights over a pulley in 4 taps. A pulley dropped on a rope. One Undo each. A rope with a loose end is drawn dashed. | `ui` only; needs 2. The missing mark on a loose end comes with slice 4. |
| **4. What is missing** | A motor without a wire shows an open bolt; Run says "Electric motor has no power."; wiring it removes the mark. A gate with one free input shows none. In Run the marks take no press. A drag that starts on a mark moves the part. | `SocketNeed` on `PortDescriptor`, the bundle, every package with sockets. Conflicts with the element-batch lanes and other schema changes: agree the order first. |
| **6. Help and keyboard** | A new player on a fresh browser sees the hand once and never after the first connection. All of slice 1 with the keyboard. One neighbour is offered, two are not. | `ui/WorkshopGuidance.cs`, a setting stored in the browser. Decide after five people have played slices 1 to 3: drop the offer if nobody needs it. |

Later, without a slice yet: the choice of a strand's material, offered on the selected strand.

**On the neighbour lanes.** Kept as they are: one-finger view, parts moved by dragging, the refusal panel, the drawer, "choose". Changed by this design: rings no longer come up on selection, so the phone lane's small ring handles (22 px) stop being in the way of the first press; part tools stand above Run on a small page instead of in the drawer, which answers its open findings that the Goal panel covers them upright and that they have no words. Those two findings can be solved in slice 1 and not in that branch.

## Other obstacles, by weight

1. On phones the game is a strip between black bars with unreadable words (phone-play repairs this).
2. The parts list does not scroll by swiping, and fingers cannot turn the view (phone-play).
3. New parts hang 3 m above the bench, and the game refuses places that clearly show free bench (placement lane).
4. Run says nothing when nothing can happen (slice 4 for connections only).
5. Raising a part, for example a pulley, needs the arrows of a tool without words.
6. Rings cover the selected part (slice 1).
7. The first connecting lesson says of a signal "The cable shows where the power will go." It teaches the mistake that battery to lamp then punishes.
8. The Goal text is behind a light bulb without a word, and closed at the start.
9. A slack rope is drawn through the bench top.
10. Undo does not say what it took back (slice 1 for strands).
11. In Run the parts list stays, grey, and takes a fifth of the page.
12. Lessons still open in the front view, against the owner's wish (placement lane).

## Open for the owner

Nothing must be answered before slice 1. Two choices can be changed cheaply when seen: brown for ropes, and tools above Run on phones.
