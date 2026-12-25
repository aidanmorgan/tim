---
id: SPEC-play-lengths
title: 'How long a strand is: ropes first, then cords (PLAY-LENGTHS)'
type: 'feature'
created: '2026-12-25'
status: 'ready'
baseline_revision: 'main once it contains PLAY-STRANDS'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-strands.md'
---

# How long a strand is

## Why

The owner, 25 December 2026: "ropes, power cords etc should have configurable length sections as well". The binding rules are [How long a strand is](../../docs/design/player-experience.md#length). Pictures: [lengths of a rope](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-4-editing-lengths.png), [a loose power cord](../planning-artifacts/ux-designs/ux-tim-2026-12-24/mockups/tools-5-loose-power-cord.png).

Two parts, each published by itself: **c1 ropes**, then **c2 cords**.

## Where a cord's length matters

A cord holds something back only if one of its ends can move. Of the parts of today that is the Domino alone, with its signal. Every part of today with a power socket stands fixed. Of the planned parts, these move and take a signal: [EL-090 Steerable blimp](../../docs/planning/elements/EL-090-steerable-blimp.md), [EL-092 Toy rocket](../../docs/planning/elements/EL-092-toy-rocket.md) and [EL-105 Toy missile](../../docs/planning/elements/EL-105-toy-missile.md): a signal cord of set length would be their leash. No planning page was found that puts a power socket on a moving body. So the length of a power cord changes only how it hangs, and the page says so ("how it hangs"). The law is general and applies as soon as such a part is declared.

## Engine work

**c1**
1. **One function for the way** between two ties over their guides. It is the path that is drawn and solved, `RopeGeometry.EvaluateRoute`: tangents and the arcs on the wheels. Today `MeasureRope` adds the straight distances to the guide's socket, which is a different number. First write down the difference for both rope lessons. A stored rope keeps its stored length, so lessons and saved machines play as before; only a section that a player lays or edits is measured the new way.
2. **A section's length is shared over its legs** in proportion to their ways, so that no leg is shorter than its own way. The way of a leg is its straight piece and half of the arc at each of its guides, so the legs together are the section. The solver reads only the sum. A leg keeps the limits of today, 0.05 to 200 m; the whole section is at most 200 m, which the number row enforces.
3. **Every edit that moves a socket** (move, turn, resize, a setting, the mass of a Weight) gives each section that touches it its new length by the rule, in the same step of Undo: as short as fits is measured again, a set length stays, and grows to the way if it must. As short as fits means: at most 0.005 m, half of the last shown digit, longer than its way. Nothing is saved for it. One function does it for all these edits, from the construction before and the one after; it asks for no kind of edit.
4. **The check "An immovable rope exceeds its authored length" goes** (`PhysicsDeclarations.ValidateTensile`). It compares the straight distance of single legs, so it would refuse a leg between two fixed parts that is shorter than that, though the rope as a whole is long enough. It is not moved to the route: a saved rope from anchor over pulley to anchor, measured the old way, would then no longer load. Nothing needs it: the solver gives a rope between two fixed ends no row (`CouplingRowAssembly.Span`), and rule 3 keeps every edited section long enough.
5. **Loading** checks a stored length only against 0.05 and 200 m, never against the way. The rule applies to a section from its first change.

**c2**

6. A power or signal connection may carry a length. `ConnectionDomains.CarriesLength` becomes a closed enum: Never for a belt, Optional for power and signal, Always for a rope. `has_rope_length` and `rope_length` of `ConnectionRecord` become `has_length` and `length`; their place and type stay, so the format of the save does not change.
7. A cord with a length compiles to one `TensileSpanDeclaration` of its own between the bodies of its two sockets: a complete route without guides, the same row as a rope. No span where both ends are on static bodies or on one part. Without a length: nothing, as today. `MachineWorld.RopeOf` is asked only for a connection that has a span.
8. **The span declares whether it can be cut.** A cord's says no, and the worker refuses the cut with a reason of its own in `WorkshopRejection`; the page offers none. This adds a field to the compiled scene on the wire and nothing to the save. Signal and power never depend on a cord's length.

No branch may ask for a part, and none for a kind outside the table that says which kinds carry a length.

## Why a cord holds and does not pull out

A cord that holds can be seen before Run and does the same each time; it uses the rope's row. A plug that pulls out needs a law of breaking (`ENGINE-FRACTURE`), and a machine that stops because a plug came out somewhere looks broken. It can come later as a declared property of a socket.

## Decisions for the page

1. The length row is the number row of PLAY-NUMBERS with its hold, typing and Undo. It stands at the middle of the section, clear of its marks. A typed number under the way becomes the way, and the status line says so.
2. "As short as fits" for a rope, "No set length" for a cord: lit while it is so, one press to go back to it.
3. A loose strand is drawn with `RopeGeometry.Evaluate`, in Build too. Where the curve would go under the bench top it lies on it. This repairs a slack rope that is drawn through the bench. Other parts do not hold it up; the strand still collides with nothing.
4. Pulling a strand to an empty place to make it longer is tried last. It is left out if it gets in the way of adding a part, and the rule then goes from the design.

## What goes

- `MeasurementPersistsAcrossMovesAndMassEditsButReconnectMeasuresAgain` in `RopeTests` states the old rule for a move and for a mass. It is replaced by L4 and L12. Its checks that a reversed rope measures the same and that a save keeps the length stay.
- `StaticFeasibleRoutesDisplayAndImmovableOverlengthRoutesRefuseAtomically` in `RopeTests`: its second half goes with the check. The first half, that a rope between two fixed ends is shown, stays, and L13 covers the short one.
- These places state the old rules or name these tests, and change in c1: [CAT-058](../../docs/planning/elements/CAT-058-rope_anchor.md) lines 39, 54 and 55, [CAT-053](../../docs/planning/elements/CAT-053-pulley.md) lines 63 and 123, [EL-205](../../docs/planning/elements/EL-205-rope.md) line 50, [EL-067](../../docs/planning/elements/EL-067-steel-cable.md) line 88. CAT-058 (39) and CAT-053 (123) also claim that a rope without a moving part is refused; the code has no such refusal, so the claim goes. Row R16 of CAT-058 (line 82) keeps its record of the old engine and is no longer carried forward.
- `MeasureRope`'s own distance, for the one function of the way; the names `RopeLength` and `has_rope_length`.

## Acceptance

Native, real page and real engine.

- **L1** (c1) A weight on an anchor, as short as fits, hangs where it was put. With 1 m more it falls 1 m and is held there, within 0.05 m.
- **L2** Over two pulleys a longer rope lets the lighter weight stay on the bench until the slack is gone. No leg is shorter than its way.
- **L3** − is off at the way; a smaller typed number becomes the way.
- **L4** A tight rope is still tight after its part is moved nearer and farther. A rope with 1 m of slack keeps its length after a small move, and has exactly the way after a far one; the status line says so. One Undo takes back the move and the length. A second section of the same part follows its own rule.
- **L5** Two sections at a knot have different lengths and each holds at its own.
- **L6** Both rope lessons are solved by their stored answers as before, and a stored rope is not changed by loading it.
- **L7** The drawn curve of a loose strand is as long as its length, within 1 %, and nowhere under the bench top.
- **L8** (c2) A Domino with a signal cord of set length to a fixed lamp is stopped by it when it is pushed farther. Control: without a set length it goes on.
- **L9** A cord between two fixed parts and a cord from a part to itself run with any length, with no fault and no force; power and signal arrive as without a length.
- **L10** A machine and every lesson with cords and no set length give the same construction, and no tensile row more than before.
- **L11** Save, load and Reset keep every length, and its absence.
- **L12** A weight on a rope as short as fits is made heavier: the rope is measured again and is tight, in one Undo with the mass.
- **L13** A rope between two anchors over a pulley, stored with the straight measure, loads, runs and is unchanged; after its pulley is moved it is as long as its way.
- **L14** A cut of a cord that is sent past the page is refused with its own reason, and the machine goes on.

In Chrome on the live site, with mouse and keyboard only: L1, L4, L5, and a loose power cord by picture.

c1 changes the measure of every rope and c2 the compile of every connection: one full local round for each.

## Plan

Written after reading the code on branch `play-tools`. Nothing here is built. Each stage is one commit that compiles and passes its tests.

### c1, ropes

**Stage 1. The way of a section** (new `engine/gpu/RopeSections.cs`; L2, L6)
- One function takes a construction and a route of `RopeTopology.Compile` and gives the way of each leg and their sum, from `RopeGeometry.EvaluateRoute` with the guide frames of the placed parts. An arc is halved between the legs on both sides of its guide.
- First a table for both rope lessons: stored length, straight measure and way. It goes into this spec before anything else changes.
- `WorkshopConnections.Distance` and `MeasureRope` go. `MeasureRope` is called in about fifteen places of the tests and once on the page; a route without a guide keeps its number, so most of those tests keep theirs.

**Stage 2. One rule for every edit** (`RopeSections`; L4, L5, L12, L13)
- A function of the construction before, the one after and nothing else. A section whose way has changed is measured again if it was as short as fits, and otherwise grown to its way if it must.
- It is called in one place, where the page submits an undoable construction. Loading does not pass there, so a stored rope stays as it is.
- "As short as fits" compares with the way before the edit, never with the old straight measure. A lesson's rope over a pulley, measured the old way, is therefore shorter than its way and counts as short as fits: its first edit measures it again. L13 covers this.

**Stage 3. The check for immovable ropes goes** (`PhysicsDeclarations.ValidateTensile`, the second half of its test in `RopeTests`; L13).

**Stage 4. The length row and the loose curve** (new `ui/StrandLength.cs`; L1, L3, L7)
- The number row of PLAY-NUMBERS at the middle of the chosen section, "As short as fits", and `RopeGeometry.Evaluate` in Build, laid on the bench top.
- Pulling a strand longer comes last and may be left out (decision 4 for the page).

### c2, cords

**Stage 5. A length that may be absent** (`ConnectionDomains`, `ConnectionMachine`, `schemas/workshop_wire.fbs`; L10, L11)
- `CarriesLength` becomes a closed enum of three. `ConnectionMachine` compares it in two places, when it makes a link and when it judges one.
- The fields of `ConnectionRecord` are renamed in the schema and both bindings are generated again. Place and type stay.

**Stage 6. A cord holds** (`WorkshopPhysicsCompiler.CompileConnections`, `TensileSpanDeclaration`; L8, L9, L14)
- After the ropes, one span for each cord with a length whose ends lie on two bodies that are not both static. Ropes come first, so that their numbers stay.
- `TensileSpanDeclaration` says whether it can be cut; the worker refuses with a new cause in `WorkshopRejection`. Both sides of the wire are generated from the schema.
- `ValidateTensile` admits static and dynamic bodies only. Before this stage, list the parts with a power or signal socket on any other kind of body. If there is one, the span ties to it as to a fixed one, or this spec is changed first.

**Stage 7. The page for cords**: the same row with "No set length", and "how it hangs" for power.

**Risks**
- Stage 2 reads "as short as fits" out of two numbers and saves no mark. A player who sets a length within 0.005 m of the way gets a rope that is measured again. That is the rule of this spec and is said on the page by the lit button.
- Stage 1 changes the start of every rope that a player lays over a pulley. Tests that hold a measured length over a guide have to be judged one by one, not adjusted to the new number.
