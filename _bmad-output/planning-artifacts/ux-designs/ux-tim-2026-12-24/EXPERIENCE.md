---
name: Curious Contraptions, connecting parts
status: proposed
updated: 2026-12-25
sources:
  - docs/design/player-experience.md
  - docs/design/visual-and-ux-design.md
  - _bmad-output/playtest-plan.md
---

# EXPERIENCE: connecting parts

A working document: the evidence, the reasons, the flows and the slices. The binding rules are in [Player Experience](../../../../docs/design/player-experience.md). They are not repeated here; if anything differs, that document counts. The look is in [DESIGN.md](DESIGN.md).

**Vision, the owner's words.** 24 December 2026: "I think we need to invest a lane in the playability of the game - connecting ropes and power etc. is quite difficult and non obvious at all, the UX really needs some work." 25 December 2026: "For rope, chains, power etc, we should have separate buttons, at the top of the screen that enable creating or editing them, we need to be able to connect ropes across multiple elements for example, ropes, power cords etc should have configurable length sections as well".

## Foundation

- The game is a physics puzzle, played in the angled 3D view, in Chrome on a desktop or laptop computer with mouse and keyboard. The phone is deferred.
- **Finding:** the player looks at the bench, but connecting happens in a panel. Nothing on the bench says that a part can be connected, where to press or what fits. The numbers are in the [playtest plan](../../../playtest-plan.md).
- **Finding:** at 1366 × 650 the page uses 1040 of 1366 pixels, and part names are about 10 pixels high ([picture](mockups/tools-0-today.png)).
- **Answer:** tools at the top of the page lay and edit strands on the bench. The panel steps are deleted. The page fills the window.

## Information Architecture

| Place | Before | After |
| :--- | :--- | :--- |
| Top row | Level, Goal, Menu | Level, the tools, Goal, Menu |
| Bench | Parts and strands only to look at | With a tool: points, strand in hand, names, reasons, the chosen strand with its length |
| Parts panel | Connect, confirm, disconnect, cut, move, turn, remove | The list; Move, Turn, Settings and Remove for a chosen part |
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

## Why it is so

| Question | Answer and reason |
| :--- | :--- |
| Do points still show on a selected part? | No. One way for one thing: the tool shows the points of all parts, so a part need not be chosen first. |
| A separate edit mode? | No. A click on a point lays, a click on a strand chooses it. |
| Does a rope go on at a tie by itself? | No, but at a pulley it does. See the count below. |
| A length for each rope or each section? | Each section between two ties. Over a pulley the rope slides, so its legs cannot have lengths of their own; at a knot they must. |
| What does a cord do at its full length? | It holds the part back, like a rope. It is seen before Run and is the same each time. A plug that pulls out needs a law of breaking and stops a machine out of sight. |
| What if nothing is set? | A rope is as short as fits, a cord follows its ends and never holds. So every lesson and machine plays as before. |
| What if a part is moved? | A tight rope stays tight, a set length stays set and grows only if it must. A move is never refused for a rope. |

**Presses for a rope,** counted without the press that takes the tool:

| The rope has | It ends at a tie; a click on the knot goes on (chosen) | It goes on at every tie; Escape ends it |
| :--- | :--- | :--- |
| Two ends | 2 | 3 |
| One knot | 4 | 4 |
| Two knots | 6 | 5 |

Pulleys add one press each in both. Two ends are by far the usual rope: both rope lessons have no knot. Going on by itself also ties an unwanted section when the player forgets to stop. The double click on a tie makes the chosen way feel like one step.

## Component Patterns and State Patterns

A tool is: shown, taken, or not there. A point is: shown, lit, snapped, taken, or missing. A strand is: in hand, connected, chosen, loose, open (rope), or cut. A part is: plain, selected, fitting or faded. The rules say when.

## HUD, Interaction and Input

| Do | Mouse | Keyboard |
| :--- | :--- | :--- |
| Take or leave a tool | Its button | 1 to 4, Escape |
| Lay a strand | Click point after point, or drag | Tab, Enter |
| Go on from a knot | Click it, or double click when tying | Enter on it |
| Put away | Empty bench | Escape |
| Choose a strand, remove it | Click, Remove | Tab, Delete |
| Move an end, add a part | Pull it to a lit point | Enter on the end, Tab, Enter |
| Set a length | − and +, or type | Type, Enter |
| Move the view meanwhile | Right-drag, wheel | Q, E, WASD |

## Accessibility Floor

- Everything a drag does, two presses do too (WCAG 2.2, 2.5.7).
- Kinds differ by shape. Edges have at least 3:1 contrast. No text is smaller than 13 pixels.
- No time limit, no movement with reduced motion. Status words are readable text.

## Key Flows

1. **Mia, eleven: power.** She puts down a battery and a motor and sees Power at the top. She presses it: a bolt lights on both, everything else fades. She clicks one and then the other. **Climax:** Run, and the wheel turns. *If it fails:* she clicks the lamp; "Signal lamp takes a signal, not power." stands at her pointer, and the cord is still in her hand.
2. **Tom: one rope over two pulleys.** He takes Rope and clicks the weight, the first pulley, the second, the other weight. **Climax:** one weight sinks, the other rises. *If it fails:* he had tied the weights directly; he pulls the rope onto the pulley.
3. **Ann: a pendulum that is too short.** She clicks the rope of her weight and presses + until it hangs low enough to hit the switch. **Climax:** one press for each 10 cm, and she sees it hang. *If it fails:* she presses "As short as fits".

## Inspiration & Anti-patterns

- From sources that could be read: magnetic snapping with a preview, a target that reaches beyond its edge, and another way than dragging (Nielsen Norman Group on drag and drop; WCAG 2.2).
- From general knowledge only, not checked: Contraption Maker and The Incredible Machine draw a rope from part to part with pulleys on the way; Besiege and Poly Bridge show where a piece will hold before it is put down. Nothing of their artwork is used.
- Anti-patterns, all in the live game: names from the code, confirmation far from the act, silence after a press.

## Slices, in the order of delivery

Each case that a player can see is played on the live site with mouse and keyboard at the [page sizes](../../../../docs/design/player-experience.md#scope).

| Slice | What a player gains | Engine work |
| :--- | :--- | :--- |
| **a. [PLAY-TOOLS](../../../implementation-artifacts/spec-play-tools.md)** | A readable page; any two points in two clicks | None |
| **b. [PLAY-STRANDS](../../../implementation-artifacts/spec-play-strands.md)** | One rope over many parts, knots, mistakes put right on the bench | A tie holds several ropes; a drawn leg names its connection |
| **c. [PLAY-LENGTHS](../../../implementation-artifacts/spec-play-lengths.md)** | Pendulums, slack, leashes: first ropes, then cords | One measure of the way, shared over the legs; the rope's row for a cord |
| **d. [PLAY-CHAIN](../../../implementation-artifacts/spec-play-chain.md)** | A chain that hangs | The material on a rope connection |
| Then reasons, what is missing, help and keyboard | As in the [delivery table](../../../../docs/design/player-experience.md#delivery) | `SocketNeed` |

## Other obstacles, by weight

1. Raising a part, for example a pulley, needs the arrows of a tool.
2. Run says nothing when nothing can happen ("what is missing", for connections only).
3. The first connecting lesson says of a signal "The cable shows where the power will go." It teaches the mistake that battery to lamp then punishes.
4. The Goal text is closed at the start (its button gets a word in slice a).
5. A slack rope is drawn through the bench top (slice c).
6. In Run the parts list stays, grey, and takes a fifth of the page.

## Open for the owner

Nothing must be answered before slice a. These can be changed cheaply when seen: the word "Belt", the keys, brown for ropes, and where a rope ends.
