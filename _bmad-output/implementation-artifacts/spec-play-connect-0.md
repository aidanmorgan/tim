---
id: SPEC-play-connect-0
title: 'What fits, and why not: one typed answer for a changed machine (PLAY-CONNECT-0)'
type: 'feature'
created: '2026-12-24'
status: 'in-review'
baseline_revision: 'bed5c2e9c9e8c55b5ff1f39f1ead73886ec0dd81, merged as ba16f611'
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

A player cannot see where a wire, rope or belt can go, and a refusal does not say what is wrong. The [player experience contract](../../docs/design/player-experience.md) needs one engine answer for both. Today the engine can only try a whole machine and throw, one value (`WorkshopEditRejection.InvalidConnection`) stands for most reasons, and no refusal says which part is in the way. The page sees no new marks until PLAY-CONNECT-1b.

## Capabilities

- **CAP-1, the question.** *Intent:* "this construction, minus these connections, plus these: does it fit, or which cause?" *Success:* A1 to A5.
- **CAP-2, the offers.** *Intent:* the same question for one socket in hand against many others, over one prepared machine. *Success:* A6, A7, A11.
- **CAP-3, the refusal.** *Intent:* one cause for each reason, with the typed identities that the words need. *Success:* A8 to A10.

Minus and plus cover every gesture: a new strand is one plus; moving an end is one minus and one plus; a rope over a guide is several plus; a guide dropped on a rope is one minus and two plus.

## The refusal

It carries the cause, both ends (part and socket), which end is at fault or neither, and what is in the way: the connections, and the part, which may stand further down the wire. Identities are typed. It has no text; words belong to PLAY-CONNECT-3.

**Order of the ends.** The giving end is first. A socket gives when it is declared `PortDirection.Output`; a rope tie, `Bidirectional`, neither gives nor takes. Where not exactly one end gives (two rope ends, or both give or both take), the end with the lower part identity is first, then the lower socket id. A question may start from either end; the answer has this order.

**Which end is at fault.** The end without a socket (row 2), switched off (5), or full (12); if that is true of both, the first. The taking end in rows 7, 8, 10, 13, 14 and for `DriveInputTaken`; the giving end for `DriveOutputTaken`. Neither in the other rows.

**Several connections at once.** The minus is taken away first. The plus are then judged one after the other, in stored order, each on the machine with those before it. The first that does not fit is the answer. Whether the whole fits does not depend on the order, because adding a connection never makes a refused machine valid.

When several causes apply to one connection, the first in this order is the answer, in question and commit alike; in a row with two causes, the first named counts. Letting go on a part whose sockets fail for different reasons tells the cause furthest down the list, because that socket came nearest to fitting; between equals, the first declared socket counts.

**Machine rule, asked first**

| # | Value of `WorkshopEditRejection` | Meaning | Reached with delivered parts |
| :- | :--- | :--- | :--- |
| 1 | `ConnectionsNotAllowed` (new, out of `PuzzleSettings`) | The puzzle allows no connections (11 of the 15 entries today) | Any pair in such a puzzle |

**Socket-to-socket rule: the two declared sockets, and the signal node and terminal each is bound to**

| # | Value | Meaning | Reached with delivered parts |
| :- | :--- | :--- | :--- |
| 2 | `PartHasNoSocket` (new) | The other part declares none | Battery, Ramp |
| 3 | `SocketKindDiffers` (new) | Different kinds | Battery Supply, Signal lamp |
| 4 | `SocketDirectionSame` (new) | Both give, or both take | Two Battery supplies |
| 5 | `InactivePort` | The part's settings switch this socket off | Battery, Fan set to run by a belt |
| 6 | `SamePart` (new) | Both ends on one part, for a rope or turning only | Conveyor Drive to its own DriveIn; Impact lever TieA to TieB |
| 7 | `LevelDrivesLevelInputOnly` | A lasting signal into an input for short ones | State latch, Delay box |
| 8 | `PulseIntoLevelInput` (new) | A short signal into an input whose node accepts lasting ones only | **None today**: a test declaration with a boolean signal node |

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
| 16 | `RopeClosesRing`, `RopeMeetsBodyTwice` (new) | The rope has no ends; or it meets one resolved body twice, at an end or a guide. That body's part is in the way | Three Pulleys in a ring; Impact lever TieA over a Pulley to TieB |
| 17 | `NonmonotoneFeedback` | A loop that cannot settle: through a negating gate, or a signal loop without a delay | Electrical NAND Supply to its own FirstIn; a Counter's output to its own input |
| 18 | `SecondPowerSource` (new, out of `PowerInputSupplied`) | Two sources or stores would reach a part that is paid by one, perhaps further down the wire; that part is in the way | Battery to Impact switch to Bumper, then a second Battery to the switch |
| 19 | `StoreRouteTarget` | A power store cannot feed a part down the wire | **None today**: a test declaration |

- Power and signal may return to their own part. A Delay box on itself fits; only row 17 refuses.
- `SignalTerminals` decides rows 7 and 8, not the declared signal kind alone. Signal lamp declares a lasting input, but its node is an Indicator and also takes short signals. The input of a boolean node declares the same and refuses them.
- `NonmonotoneFeedback` answers for both graphs: the supply graph's refusal of that name and the signal graph's `SignalTopologyRejection.InstantaneousCycle`.
- `MalformedConnection` (new) is the defect value for what no player can cause: an absent part, a socket that its part does not declare, an empty name, an undefined kind, a missing or misplaced length, a package socket without a usable endpoint, a record whose one giving end is not first, or whose Domain is not the kind of its first socket. Rope records are valid in either order. A record that names a socket on a part without any gets row 2. `Ask` and `Drop` answer it only for an end that the machine does not have, such as an absent part; it gets no words.
- `InvalidConnection` is deleted from `WorkshopEditRejection`. `WorkshopSaveRejection.InvalidConnection` is the save's own value and stays, and so does `SupplyTopologyRefusal.InvalidConnection`.

## Acceptance

Native tests with the loaded bundle and the real engine; one scenario for each row.

- **A1 All pairs.** For every ordered pair of sockets of all delivered parts, also of two equal parts and of one part with itself, question and commit agree in answer, cause, both ends, the end at fault, and what is in the way. The test builds each record in the stated order of the ends, with the kind of the first.
- **A2 The same in a full machine.** A1 holds where every kind has taken sockets, a rope runs over a guide, and power and signal chains exist.
- **A3 Moving an end.** With its own connection as the minus, an end put back on its own socket fits, an end moved to a free fitting socket fits, and an end moved to a taken one gets the cause of that socket.
- **A4 A guide.** Two weights tied over a pulley by two plus fit. A pulley spliced into an existing rope (one minus, two plus) fits, and the result is one complete rope between the same ends. Two plus of which the second does not fit give the second's cause; in the other order the whole is refused too.
- **A5 A question changes nothing.** The machine equals itself before and after, whatever the answer.
- **A6 Offers.** The offers for a socket equal the single questions for each pair, from either end of a pair, and also when taken in portions.
- **A7 A puzzle without connections offers nothing.** Every answer is `ConnectionsNotAllowed`, and the commit says the same.
- **A8 Each cause.** One scenario for each value in the tables, with a control that differs in one thing and fits. Rows 8 and 19 use a test declaration. Row 16 also has a test part with two guides on one body: a rope over both is `RopeMeetsBodyTwice`. An Impact switch on a Signal lamp fits. A turned-round record and one with a wrong Domain are `MalformedConnection`.
- **A9 Who is at fault, who is in the way.** For the second Battery on a Motor the Motor's end is at fault; for a Motor on a second Conveyor the first Motor's end is. The second Battery on a Motor names the first Battery and its wire. Row 18 names the Bumper, not the switch. A full Pulley names both ropes. A loop names its parts.
- **A10 One part, several reasons.** Dropping power on a Motor that has power says `PowerInputSupplied`, not that its turning socket is of another kind.
- **A11 Unknown parts.** Test packages with sockets of existing kinds, declared in either order, get the expected answers without an engine change.
- **A12 What fits can run.** Each fitting machine of A1 and A2 compiles to a physics scene.
- **A13 Cost.** With about 150 delivered parts and 300 sockets, connected in all four kinds, the run log records the median, the worst time and the allocation of the offers for a power, a signal, a rope and a turning socket. The aim is a median of 10 ms on the development computer, a tenfold margin to the 100 ms for visible feedback; above it the design is revised before review. The test fails only when the median is above 100 ms, as a stall guard; the worst time is recorded, not judged. Nothing is claimed for a browser or phone: PLAY-CONNECT-1b measures there.

## Constraints

- **Behavior and scope:** the three capabilities. Run, Reset and the save format stay. Machines valid today stay valid, except those whose rope meets a body twice (row 16); the physics scene refuses these already.
- **Reusable primitive:** one admission rule in two parts. The socket-to-socket part reads two declarations: kind, direction, availability, and through `SignalTerminals` the signal node and terminal. The machine part reads the prepared machine. Commit and offers use both. Suggestions from the inventory use the first part only and therefore say "takes", never "fits".
- **Declared composition:** nothing new is declared. `SocketNeed` is not in this slice; it has no reader before PLAY-CONNECT-4.
- **Execution and ownership:** a pure read on the main thread. It returns a result and does not throw. No worker message, clock or kept state. The commit alone changes the machine.
- **One rule (E5):** the commit asks the same question in this slice; no second validation stays beside it. A save or lesson is admitted as an empty machine plus its connections. The loop, source and rope laws stay in `SupplyTopology`, `SignalTopology` and `RopeTopology`, and the offers use them there, not a copy. Two more second paths go: `WorkshopConnections.MeasureRope` only measures and no longer validates, and the three passes in `WorkshopSavePrevalidation.CheckConnections` (ports by part, signal graph, whole validation) become this one question. The save's own checks of its records stay before it.
- **Cost:** the whole validation is never run per candidate. The socket rule goes first; the machine rule judges the survivors over one graph, prepared once for each question. Portions let a slow page light its points progressively.
- **Generality (E1, E7):** A1, A2, A8 and A11.
- **Forward-only change (E5):** `InvalidConnection` and its producers go. The assertions that name it (about 60) change to the exact cause; none is loosened to "refused". No alias.
- **Interim, stated:** until PLAY-CONNECT-3 the page may show a refusal as exception text. `ChooseConnectionTarget` in `ui/WorkshopConnections.cs`, today's second and weaker rule for what fits, is deleted by PLAY-CONNECT-1b. No page file changes here.
- **Maintainability (E9):** the rule has its own file; `WorkshopConnections` does not grow by it.
- **Prerequisites and uncertainty:** signal nodes is published. Row 16 is confirmed by a run on the unchanged engine: the edit accepted an Impact lever tied over a Pulley to its own other end, and the physics scene refused it, because both ties are on the lever's body 1 (`PhysicsDeclarations.ValidateTensileRoutes`). The same rope to a second lever compiled.
- **Capability probe:** none; A12 and A13 are the first tests written.
- **Delivery shape and review tier:** one candidate. A shared engine change, so one full local round on the merged commit.
- **Required now:** A1 to A13. **Deferred:** everything the player sees, and browser proof.
- **Planning gate:** Pass for e012f773.

## Code map

| File | What it holds, and who reads it |
| :--- | :--- |
| `engine/gpu/ConnectionAdmission.cs` | The question, the offers, letting go on a part, the commit (`Require`), and the causes in their order. Read by `WorkshopConstruction.Validate`, `WorkshopConnections.Validate` and `WorkshopSavePrevalidation`; by the page from PLAY-CONNECT-1b |
| `engine/gpu/ConnectionSocketRule.cs` | The socket-to-socket part |
| `engine/gpu/ConnectionMachine.cs`, `engine/gpu/ConnectionLaws.cs` | The prepared machine, and for each kind a translation to its graph law |
| `engine/gpu/WorkshopConnectionRoutes.cs` | One row for each kind: directions, usable sockets, pair rule, law |
| `engine/gpu/SupplyAdmission.cs`, `SignalAdmission` in `SignalTopology.cs`, `RopeTopology.Admission` | Each graph law, written as one step: why one more edge does not fit. `SupplyTopology`, `SignalTopology` and `RopeTopology` admit a whole graph by the same step, edge after edge. Read by the worker's scene admission and the compilers too |

One law moved with this: "two sources reach a storage, a work or a standing draw" was in the bindings of `WorkshopSupplyCompiler`, and is now in `SupplyTopology` (`ConsumerSources`), so a decoded scene is held to it as well.

## Acceptance to tests

| Row | Test |
| :--- | :--- |
| A1, A2 | `ConnectionCatalogueTests.QuestionAndCommitAgreeForEveryPairOfSockets`, `QuestionAndCommitAgreeInABusyMachine` |
| A3 | `ConnectionAdmissionTests.AMovedEndFitsWhereItWasAndWhereItIsFree` |
| A4 | `ConnectionAdmissionTests.ARopeGoesOverAGuideInOneChange` |
| A5 | `ConnectionCatalogueTests.AQuestionChangesNothing` |
| A6 | `ConnectionCatalogueTests.OffersAreTheSingleQuestions` |
| A7 | `ConnectionAdmissionTests.APuzzleWithoutConnectionsOffersNone` |
| A8, A9 | `ConnectionAdmissionTests.EachCauseNamesWhatIsInTheWay` (one case for each value), `ASignalLoopNamesItsParts`, `ARopeOverTwoGuidesOfOneBodyMeetsItTwice`, `ARecordTurnedRoundOrOfAWrongKindIsMalformed` |
| A10 | `ConnectionAdmissionTests.LettingGoOnAPartTellsTheNearestSocket` |
| A11 | `ConnectionAdmissionTests.UnknownPartsGetTheirAnswers` |
| A12 | `ConnectionCatalogueTests.WhatFitsCanRun` |
| A13 | `ConnectionOfferCostTests.OffersInALargeMachineComeBeforeAPlayerWaitsForThem`: 156 parts, 304 sockets, 193 connections; medians 0.8 to 1.6 ms for the four sockets when run alone, worst 15.2 ms (the first question), about 0.8 MiB for each question; debug build, development computer |

## Neighbour lanes

New parts are covered by A1 without a change to its test. Batch 1 (seen at f5e9a49e): only the Weight tray has sockets (PowerIn, ActivationOut, Supply); Cannonball, Cradle, Pool ball, Pool pocket, Size grate, Soccer ball and Tipsy platform have none. Batch 2 (seen at d4602418): sockets on Boxing glove, Dynamo, Flipper, Mouse motor and Reload shuttle; the Trap door has none.

## Non-goals

- Words, marks, strands, and which part to suggest.
- What a part needs (`SocketNeed`, PLAY-CONNECT-4).
- A choice of rope material, and routes laid by hand.
- A new kind of connection, or a new limit on connections.

## Success signal

PLAY-CONNECT-1b can light the right points and PLAY-CONNECT-3 can write one sentence for each cause, and neither decides for itself what fits.

## Assumptions

- An answer holds for the parts as placed. After a part moves, the page asks again.
