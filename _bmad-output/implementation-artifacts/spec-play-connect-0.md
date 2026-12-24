---
id: SPEC-play-connect-0
title: 'What fits, and why not: one typed answer for a changed machine (PLAY-CONNECT-0)'
type: 'feature'
created: '2026-12-24'
status: 'draft'
baseline_revision: 'engine-signal-nodes 01f3865a; merge the published main that contains it once, before the build'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/element-packages-and-bundles.md'
---

# What fits, and why not

## Why

A player cannot see where a wire, rope or belt can go, and a refusal does not say what is wrong. The [player experience contract](../../docs/design/player-experience.md) needs one engine answer for both. Today the engine can only try a whole machine and throw, one value (`WorkshopEditRejection.InvalidConnection`) stands for most reasons, and no refusal says which part is in the way. The page sees no new marks until PLAY-CONNECT-1.

## Capabilities

- **CAP-1, the question.** *Intent:* "this construction, minus these connections, plus these: does it fit, or which cause?" *Success:* A1 to A5.
- **CAP-2, the offers.** *Intent:* the same question for one socket in hand against many others, over one prepared machine. *Success:* A6, A7, A11.
- **CAP-3, the refusal.** *Intent:* one cause for each reason, with the typed identities that the words need. *Success:* A8 to A10.

Minus and plus cover every gesture: a new strand is one plus; moving an end is one minus and one plus; a rope over a guide is several plus; a guide dropped on a rope is one minus and two plus.

## The refusal

It carries the cause, the part and socket that were refused, and what is in the way: the connections, and the part, which may stand further down the wire. Identities are typed. It has no text; words belong to PLAY-CONNECT-3.

When several causes apply, the first in this order is the answer, in question and commit alike. Letting go on a part whose sockets fail for different reasons tells the cause furthest down the list, because that socket came nearest to fitting; between equals, the first declared socket counts.

**Machine rule, asked first**

| # | Value of `WorkshopEditRejection` | Meaning | Reached with delivered parts |
| :- | :--- | :--- | :--- |
| 1 | `ConnectionsNotAllowed` (new, out of `PuzzleSettings`) | The puzzle allows no connections (11 of the 15 entries today) | Any pair in such a puzzle |

**Socket-to-socket rule: the two declared sockets alone**

| # | Value | Meaning | Reached with delivered parts |
| :- | :--- | :--- | :--- |
| 2 | `PartHasNoSocket` (new) | The other part declares none | Battery, Ramp |
| 3 | `SocketKindDiffers` (new) | Different kinds | Battery Supply, Signal lamp |
| 4 | `SocketDirectionSame` (new) | Both give, or both take | Two Battery supplies |
| 5 | `InactivePort` | The part's settings switch this socket off | Battery, Fan set to run by a belt |
| 6 | `SamePart` (new) | Both ends on one part, for a rope or turning only | Conveyor Drive to its own DriveIn; Impact lever TieA to TieB |
| 7 | `LevelDrivesLevelInputOnly` | A lasting signal into an input for short ones | State latch, Delay box |
| 8 | `PulseIntoLevelInput` (new) | A short signal into an input for lasting ones only | **None today**: a test declaration with a boolean signal node |

**Machine rule, for pairs that pass**

| # | Value | Meaning | Reached with delivered parts |
| :- | :--- | :--- | :--- |
| 9 | `AlreadyConnected` (new) | This pair is connected, for a rope in either order | The same Battery and Motor twice |
| 10 | `PowerInputSupplied` | This power input has its one supplier | A second Battery to a Motor |
| 11 | `DriveInputTaken`, `DriveOutputTaken` (new) | This turning input is driven; this turning output already drives something | A second Motor to a Conveyor; a Motor to a second Conveyor |
| 12 | `RopeEndTaken` (new) | An end has its one rope, or a guide its two | A third Weight on a Pulley |
| 13 | `LevelInputFollowsOneLevel` | A further signal into an input that follows a lasting one | State latch on a Signal lamp, then an Impact switch |
| 14 | `LevelIntoPulsedInput` (new) | A lasting signal into an input that already gets short ones | Impact switch on a Signal lamp, then a State latch |
| 15 | `RopeTooShort`, `RopeTooLong` (new) | Under 0.05 m or over 200 m as placed | Two Rope anchors with their ties together; two at opposite corners of the admitted positions |
| 16 | `RopeClosesRing`, `RopeEndsOnOnePart` (new) | The rope has no ends, or both on one body | Three Pulleys in a ring; Impact lever TieA over a Pulley to TieB |
| 17 | `NonmonotoneFeedback` | A loop that cannot settle: through a negating gate, or a signal loop without a delay | Electrical NAND Supply to its own FirstIn; a Counter's output to its own input |
| 18 | `SecondPowerSource` (new, out of `PowerInputSupplied`) | Two sources or stores would reach a part that is paid by one, perhaps further down the wire; that part is in the way | Battery to Impact switch to Bumper, then a second Battery to the switch |
| 19 | `StoreRouteTarget` | A power store cannot feed a part down the wire | **None today**: a test declaration |

- Power and signal may return to their own part. A Delay box on itself fits; only row 17 refuses.
- `MalformedConnection` (new) is the defect value for what no player can cause: an absent part or socket, an empty name, an undefined kind, a missing or misplaced length, a package socket without a usable endpoint. The question never answers with it, and it gets no words.
- `InvalidConnection` is deleted from `WorkshopEditRejection`. `WorkshopSaveRejection.InvalidConnection` is the save's own value and stays, and so does `SupplyTopologyRefusal.InvalidConnection`.

## Acceptance

Native tests with the loaded bundle and the real engine; one scenario for each row.

- **A1 All pairs.** For every ordered pair of sockets of all delivered parts, also of two equal parts and of one part with itself, question and commit agree in answer, cause, refused part and socket, and what is in the way.
- **A2 The same in a full machine.** A1 holds where every kind has taken sockets, a rope runs over a guide, and power and signal chains exist.
- **A3 Moving an end.** With its own connection as the minus, an end put back on its own socket fits, an end moved to a free fitting socket fits, and an end moved to a taken one gets the cause of that socket.
- **A4 A guide.** Two weights tied over a pulley by two plus fit. A pulley spliced into an existing rope (one minus, two plus) fits, and the result is one complete rope between the same ends.
- **A5 A question changes nothing.** The machine equals itself before and after, whatever the answer.
- **A6 Offers.** The offers for a socket equal the single questions for each pair, from either end of a pair, and also when taken in portions.
- **A7 A puzzle without connections offers nothing.** Every answer is `ConnectionsNotAllowed`, and the commit says the same.
- **A8 Each cause.** One scenario for each value in the tables, with a control that differs in one thing and fits. Rows 8 and 19 use a test declaration.
- **A9 Who is in the way.** The second Battery on a Motor names the first Battery and its wire. Row 18 names the Bumper, not the switch. A full Pulley names both ropes. A loop names its parts.
- **A10 One part, several reasons.** Dropping power on a Motor that has power says `PowerInputSupplied`, not that its turning socket is of another kind.
- **A11 Unknown parts.** Test packages with sockets of existing kinds, declared in either order, get the expected answers without an engine change.
- **A12 What fits can run.** Each fitting machine of A1 and A2 compiles to a physics scene.
- **A13 Cost.** With about 150 delivered parts and 300 sockets, connected in all four kinds, the run log records the median, the worst time and the allocation of the offers for a power, a signal, a rope and a turning socket. The aim is a median of 10 ms on the development computer, a tenfold margin to the 100 ms for visible feedback; above it the design is revised before review. The test fails only above 100 ms, as a stall guard. Nothing is claimed for a browser or phone: PLAY-CONNECT-1 measures there.

## Constraints

- **Behavior and scope:** the three capabilities. Run, Reset and the save format stay. Machines valid today stay valid, except the lever rope of row 16.
- **Reusable primitive:** one admission rule in two parts. The socket-to-socket part reads two declarations: kind, direction, availability, signal kind. The machine part reads the prepared machine. Commit and offers use both. Suggestions from the inventory use the first part only and therefore say "takes", never "fits".
- **Declared composition:** nothing new is declared. `SocketNeed` is not in this slice; it has no reader before PLAY-CONNECT-4.
- **Execution and ownership:** a pure read on the main thread. It returns a result and does not throw. No worker message, clock or kept state. The commit alone changes the machine.
- **One rule (E5):** the commit asks the same question in this slice; no second validation stays beside it. A save or lesson is admitted as an empty machine plus its connections. The loop, source and rope laws stay in `SupplyTopology`, `SignalTopology` and `RopeTopology`, and the offers use them there, not a copy.
- **Cost:** the whole validation is never run per candidate. The socket rule goes first; the machine rule judges the survivors over one graph, prepared once for each question. Portions let a slow page light its points progressively.
- **Generality (E1, E7):** A1, A2, A8 and A11.
- **Forward-only change (E5):** `InvalidConnection` and its producers go. The assertions that name it (about 60) change to the exact cause; none is loosened to "refused". No alias.
- **Interim, stated:** until PLAY-CONNECT-3 the page may show a refusal as exception text. `ChooseConnectionTarget` in `ui/WorkshopConnections.cs`, today's second and weaker rule for what fits, is deleted by PLAY-CONNECT-1. No page file changes here.
- **Maintainability (E9):** the rule has its own file; `WorkshopConnections` does not grow by it.
- **Prerequisites and uncertainty:** signal nodes is published. One point comes from reading, not from a run: the edit accepts an Impact lever tied over a Pulley to its own other end, but the physics scene appears to refuse a rope that visits one body twice (`PhysicsDeclarations.ValidateTensileRoutes`). A12 is written first to settle it. If the scene accepts such a rope, `RopeEndsOnOnePart` is dropped here and in the contract.
- **Capability probe:** none; A12 and A13 are the first tests written.
- **Delivery shape and review tier:** one candidate. A shared engine change, so one full local round on the merged commit.
- **Required now:** A1 to A13. **Deferred:** everything the player sees, and browser proof.
- **Planning gate:** Incomplete until the independent reviewer has passed the repaired documents.

## Neighbour lanes

New parts are covered by A1 without a change to its test. Batch 1 (seen at f5e9a49e): only the Weight tray has sockets (PowerIn, ActivationOut, Supply); Cannonball, Cradle, Pool ball, Pool pocket, Size grate, Soccer ball and Tipsy platform have none. Batch 2 (seen at d4602418): sockets on Boxing glove, Dynamo, Flipper, Mouse motor and Reload shuttle; the Trap door has none.

## Non-goals

- Words, marks, strands, and which part to suggest.
- What a part needs (`SocketNeed`, PLAY-CONNECT-4).
- A choice of rope material, and routes laid by hand.
- A new kind of connection, or a new limit on connections.

## Success signal

PLAY-CONNECT-1 can light the right points and PLAY-CONNECT-3 can write one sentence for each cause, and neither decides for itself what fits.

## Assumptions

- An answer holds for the parts as placed. After a part moves, the page asks again.
