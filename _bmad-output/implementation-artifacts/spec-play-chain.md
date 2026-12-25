---
id: SPEC-play-chain
title: 'A hanging chain (PLAY-CHAIN)'
type: 'feature'
created: '2026-12-25'
status: 'ready'
baseline_revision: 'main once it contains the ropes of PLAY-LENGTHS'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/_bmad-output/planning-artifacts/epics.md'
---

# A hanging chain

## Why

The owner, 25 December 2026: "For rope, chains, power etc, we should have separate buttons". The coordinator decided the same day: first the chain that hangs and pulls like a rope; the drive chain that turns wheels ([EL-201](../../docs/planning/elements/EL-201-drive-chain.md)) later, with `ENGINE-MECHANICAL-LINKS`.

## What the player gets

A fifth tool, Chain, key `5`. It uses the points of the rope and everything the rope can do: pulleys, knots, lengths, cutting in Run. It looks like a chain of steel links. A rope and a chain can be tied to the same part. One section is all rope or all chain.

**To say plainly:** in this slice a chain plays as a rope does and differs by its look alone. It has no weight of its own, and like the rope of today nothing collides with it. A different stiffness would not be seen: with the solver's 60 Hz a hanging weight stretches a rope by about 0.07 mm (calculated). What would make a chain play differently is that scissors cannot cut it; that needs the cutting story.

## Engine work

The smallest useful part of `ENGINE-CONNECTION-MATERIALS` ([epics](../planning-artifacts/epics.md)):

1. **A material record** in the bundle, not placeable: a typed id, the domain it serves, its strand art, and the word, picture and key of its tool. Two are declared, Rope and Chain.
2. **The id on each rope connection,** through construction, wire, save and read. An unknown id, a missing one, one of another domain, and two materials in one section are refused with a typed cause before anything changes.

The solver does not change, and the engine knows no material by name. This needs neither `ENGINE-SPATIAL-QUERIES` nor `ENGINE-CAPABILITY-INSTANCES`; those are for solid strands. The rest of the story stays there: stiffness, damping, diameter, cutting resistance, solid and straight static strands, cords and hoses. Its text in the epics is shortened to that rest in the same commit.

**The save changes here.** Nothing is filled in or converted, by the rule of the project: a machine with a rope that was saved before this slice is refused with a clear reason. The coordinator is told before publication. The lessons' ropes are written with their material in the same commit.

## Decisions

1. The tools at the top are one table: a row for each kind, and for a kind with materials one for each material. The keys of the first four do not move.
2. With the Chain tool the strands of the chain stand out and those of the rope fade, and the other way round. Points show with both.
3. Laying on from a knot takes the material of the tool, so a rope can end where a chain begins.
4. The links are one instanced mesh along the drawn curve, over wheels too. They do not turn with physics.

## What goes

The rope connection without a material, and the rope's own artwork path once both are drawn from the record.

## Acceptance

Native, real page and real engine.

- **C1** Everything of S1, S2, S5 to S8 (PLAY-STRANDS) and L1, L4 (PLAY-LENGTHS) holds with a chain.
- **C2** The tool lays its own material: the same two clicks with Rope and with Chain give connections that differ in the material alone, and the drawn strand is the declared one.
- **C3** A pulley between a rope leg and a chain leg is refused with its reason; at a tie both hold.
- **C4** Unknown, missing and wrong material in a save: refused, and the present machine is unchanged.
- **C5** Both rope lessons are solved as before.
- **C6** Save, load, Undo and Reset keep the material.
- **C7** A third material that only the test declares is laid, saved and drawn without a change of the engine.

In Chrome on the live site, with mouse and keyboard only: a weight on a chain over a pulley, laid, lengthened and cut.

The wire and the bundle are shared by all, so one full local round runs at the end.
