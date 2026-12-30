---
id: SPEC-play-strands
title: 'Editing strands, ropes across several parts, knots (PLAY-STRANDS)'
type: 'feature'
created: '2026-12-25'
status: 'ready'
baseline_revision: 'main once it contains PLAY-CONTRAST and the rope lane 131afa6c'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-tools.md'
---

# Editing strands, several parts, knots

## Why

The owner, 25 December 2026: "we need to be able to connect ropes across multiple elements". Today each leg is laid by itself, a part holds one rope end, and a mistake is taken away in the parts panel.

The binding rules are [Player Experience](../../docs/design/player-experience.md#ropes) 3 and 4, without "How long a strand is". Pictures: [over pulleys and a knot](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-3-over-pulleys-and-a-knot.png), [editing](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-4-editing-lengths.png) (its lengths come with the next slice).

## Engine work

1. **A tie holds any number of ropes.** In `RopeTopology`:
   - `Full` refuses a guide that has two spans, and no longer an anchor or load that has one.
   - `Rope` and `Compile` end a route at a tie. A route begins at each span that leaves a tie, or at an open guide, and runs over guides only.
   - Ring and "meets a part twice" are judged for one route, as today.
   - Two legs between the same two sockets are `AlreadyConnected`.

   The rule reads the declared `RopeAttachmentRole` and no part. The solver stays: it already takes many spans on one body, and each route is one length row. The order of `Compile` must not depend on the order in which ropes were laid.
2. **No change of the wire.** `MachineWorld.RopeOf(connection)` of the rope lane finds the span of a connection by both sockets. The page uses it for drawing, choosing and cutting.
3. A knot is no body. It is a point of the part it is tied to. A rope tied to a rope is not offered.

## Decisions

1. Nothing about sections is saved. A section is worked out from the connections by `RopeTopology`, the one place that knows it.
2. **Laying over guides.** The legs stay on the page until the rope reaches a tie or is put away; then they go to the machine as one change. Until then the offers judge the machine with these legs added. Run, Undo, Remove and Save put the strand away first, so they wait behind that change, and Undo takes these legs back. Load and another lesson drop them.
3. Every edit is one construction, minus some connections and plus others, judged by `ConnectionAdmission` and sent once through `SubmitUndoableConstruction`: laying on, moving an end, adding a part, taking one out, joining, removing. If it is refused, nothing has changed.
4. Laying on from a knot without a break replaces the last step of Undo by one that holds all of it. A press elsewhere, another command or putting the tool away ends the row.
5. A guide laid into a rope keeps the rope's two ends. A tie laid into it makes two sections.
6. A new or changed leg is measured, as a new rope is today. Setting a length is the next slice.
7. The end of a strand is taken before a lit point (rule 5), so pulling an end never begins a new strand. A click on a knot without a strand in hand goes on from it; if a section is chosen there, a drag moves its end and a click goes on.
8. A strand is reached within 22 units of its drawn line, on what can be seen of it. The drawn line is the one the picture uses, sagging or over a wheel.

## What goes

- "Disconnect" and "Cut rope" in the parts panel with `DisconnectLabel`, and all of `ConnectionChoices` once it is empty.
- Any search for a rope by its two parts that the rope lane has left.
- The rule that a tie holds one rope, in `RopeTopology`, in its tests, and in the pages [CAT-058](../../docs/planning/elements/CAT-058-rope_anchor.md) and [EL-205](../../docs/planning/elements/EL-205-rope.md). "Pulley already has a rope running over it." stays for a pulley that has its rope; "Weight already has a rope." goes.

Every test that asserts `RopeEndTaken` on an anchor or a load now states the new rule; on a guide it stays.

## Acceptance

Native, real page and real engine.

- **S1** Weight, two pulleys, weight: four clicks, one rope, one Undo. In Run the heavier weight sinks and the other rises.
- **S2** Anchor, weight, double click there, second weight: one row, one Undo. In Run both hang still, the lower under the upper. Cutting the upper leg lets both fall; cutting the lower leg drops the second alone.
- **S3** Two ropes from two anchors hold one weight between them; with one removed it swings to the other. A third rope on it is taken too.
- **S4** Control for S2: the same three parts with a pulley in the middle share one length: pulling one end down raises the other.
- **S5** Put away over a pulley: the laid legs stay, are dashed, and hold nothing in Run; a click on the open end goes on. `RopeTopology.Route.Complete` is false until then.
- **S6** For each kind: a click chooses a strand, `Delete` and Remove take it, Undo brings it back equal. Removing one section leaves its neighbours.
- **S7** An end is moved by a drag and by two clicks. Onto a part that does not fit: the reason shows and the machine is equal to before. Back onto its own point: no step of Undo.
- **S8** A pulley is added to a rope and taken out: the rope has its two ends each time. A weight tied into it makes two sections; "Take out" joins them; at a knot of three sections it is not offered.
- **S9** Two ropes between the same two levers, at different sockets: each is chosen, cut and removed by itself. Two crossing strands: a second click takes the other.
- **S10** The same machine laid in another order gives the same routes. Save, load and Reset give it back.
- **S11** "A helping weight" and "The long way round" are solved by their stored answers as before.
- **S12** Undo pressed with two legs laid over pulleys and the strand still in hand leaves the machine as it was before the rope. Run pressed there starts with the open rope laid. Save pressed there holds the open rope.

In Chrome on the live site, with mouse and keyboard only: S1, S2, S7 and S8, and both rope lessons.

`RopeTopology` is shared by all, so one full local round runs at the end.

## Plan

Written after reading the code on branch `play-tools`. Nothing here is built. Each stage is one commit that compiles and passes its tests.

**Stage 1. Ties hold many ropes** (`engine/gpu/RopeTopology.cs`, `engine/gpu/ConnectionMachine.cs`; S3, S4, S10)
- `Full` refuses only a guide with two spans.
- `Rope(end)` answers `[end]` for a tie. For a guide it follows its one span until a tie or an open guide. The route a new span would make is both of these lists together; ring and "meets a part twice" are judged on it, as today.
- `Compile` walks the endpoints in their order. A route begins at each unvisited span of a tie, and at a guide with one span; it ends at the next tie. The spans of one tie are taken in the order of their other endpoints. Today they stand in the order in which they were laid, which would make S10 fail as soon as a tie has two.
- The same two sockets twice is `AlreadyConnected`. The cause exists; first test whether `ConnectionMachine` already gives it for a rope.
- `WorkshopPhysicsCompiler.CompileConnections` and `ValidateTensileRoutes` take routes one by one and should need no change. A test on a tie with three ropes shows it.
- Failing tests first: three ropes on one anchor; two orders of laying, one result; anchor, weight, weight with separate lengths; the pulley control.

**Stage 2. One edit, one construction** (new `ui/StrandEdits.cs`; S6 to S8)
- One function takes the connections to drop and the pairs to join, asks `ConnectionAdmission.Prepare(without)` and `Ask(joins)`, and sends the result once through `SubmitUndoableConstruction`. Laying, moving an end, adding a part, taking one out and removing all use it. `ReconnectAsync` then goes.
- Laying on from a knot replaces the last step of Undo (decision 4). This needs one new operation of the Undo list: replace the last step if it is this strand's.

**Stage 3. Legs in hand** (`ui/WorkshopStrands.cs`, `ui/StrandOffers.cs`; S1, S2, S5, S12)
- [PLAY-WORDS](spec-play-clear.md#laying-strands-without-guessing) already keeps the rope in hand at a guide, with each leg sent by itself. This stage replaces that: one change and one step of Undo for the whole rope. Its sentences stay.
- The tool holds the end in hand and the legs laid so far. `StrandOffers` is prepared for the construction with these legs.
- A tie or putting away sends them all. Run, Undo, Remove and Save put away first and then wait in the same queue; Load and a lesson drop them.

**Stage 4. Choosing a strand** (new `ui/StrandPicking.cs`; S6, S7, S9)
- The picture and the press read one list of drawn curves on the page: what is drawn is what can be hit, within 22 units. Order of a press: end of the chosen strand, lit point, strand, part.
- Remove, `Delete`, the marks at the ends and "Take out" on a knot.

**Stage 5. Look and removal**
- A rope over a wheel is drawn along its rim: it meets the wheel where the engine's way touches it and follows the rim to where it leaves. `c310faeb` draws it straight to the top of the Pulley. Test: at a Pulley between two Weights every drawn point lies at least the wheel's radius from its axle, and both legs hang beside the wheel. Control: at a tie the rope ends at the socket.
- Hanging curve and twin belts, which PLAY-TOOLS left out; dashes for an open rope. The navy edge is there from [PLAY-CONTRAST](spec-play-clear.md#play-contrast); new shapes of a strand use that one technique.
- "Disconnect" and "Cut rope" leave the parts panel with `DisconnectLabel` and `ConnectionChoices`. Cutting in Run is a press on the rope, so stage 4 has to stand first.
- CAT-058 and EL-205.

**Risks**
- Drawing and hitting read the rope's present curve. For a rope in Run that is the observation of the engine, in Build the construction. Both go through `RopeOf`, which throws while the installed scene is older than the construction; the page must keep the last curve until the answer is there.
- Picking 150 strands on every move of the pointer has to stay within a frame. Boxes around the curves come first, the exact distance second.
