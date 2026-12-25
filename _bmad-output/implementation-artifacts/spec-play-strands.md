---
id: SPEC-play-strands
title: 'Editing strands, ropes across several parts, knots (PLAY-STRANDS)'
type: 'feature'
created: '2026-12-25'
status: 'ready'
baseline_revision: 'main once it contains PLAY-TOOLS and the rope lane 131afa6c'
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
2. **The drawn leg says which connection it is,** by both sockets, so that the page finds it when two ropes run between the same two parts. `RopeSpanReadRecord` in `schemas/workshop_wire.fbs` gets the two sockets; both bindings are generated. The save does not change.
3. A knot is no body. It is a point of the part it is tied to. A rope tied to a rope is not offered.

## Decisions

1. Nothing about sections is saved. A section is worked out from the connections by `RopeTopology`, the one place that knows it.
2. Every edit is one construction, minus some connections and plus others, judged by `ConnectionAdmission` and sent once through `SubmitUndoableConstruction`: laying on, moving an end, adding a part, taking one out, joining, removing. If it is refused, nothing has changed.
3. Laying on from a knot without a break replaces the last step of Undo by one that holds all of it. A press elsewhere, another command or putting the tool away ends the row.
4. A guide laid into a rope keeps the rope's two ends. A tie laid into it makes two sections.
5. A new or changed leg is measured, as a new rope is today. Setting a length is the next slice.
6. The end of a strand is taken before a lit point (rule 5), so pulling an end never begins a new strand. A click on a knot without a strand in hand goes on from it; if a section is chosen there, a drag moves its end and a click goes on.
7. A strand is reached within 22 units of its drawn line, on what can be seen of it. The drawn line is the one the picture uses, sagging or over a wheel.

## What goes

- "Disconnect" and "Cut rope" in the parts panel with `DisconnectLabel`, and all of `ConnectionChoices` once it is empty.
- The search for a rope by its two parts (`Single` in `ui/WorkshopConnections.cs`).
- The rule that a tie holds one rope, in `RopeTopology`, in its tests, and in the pages [CAT-058](../../docs/planning/elements/CAT-058-rope_anchor.md) and [EL-205](../../docs/planning/elements/EL-205-rope.md). "A rope is already tied here." stays for a pulley that has its rope.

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

In Chrome on the live site, with mouse and keyboard only: S1, S2, S7 and S8, and both rope lessons.

`RopeTopology` and the wire are shared by all, so one full local round runs at the end.
