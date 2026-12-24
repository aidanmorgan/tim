---
title: 'Draw and cut a rope by its connection'
type: 'bugfix'
created: '2026-12-25'
status: 'in-review'
baseline_commit: 'bed5c2e9'
---

# Rope artwork by connection

## Fault

On the live site a rope tied to an Impact lever was never drawn, the page reported "Missing committed rope observation", and the lever
offered no Cut. The page looked for a connection's rope by comparing the rope's two body ids with the two part ids. The lever's ties lie
on its beam, a second body of the part, so nothing matched. Two ropes between the same two parts matched twice.

## Rule

A rope connection names one installed span: the span between the bodies and body-local anchors that its two sockets resolve to
(`MachineWorld.RopeOf`). Drawing, the Cut choice and Cut all ask it. Disconnect removes the authored connection itself, as before.

- The committed observation, the wire schema and the simulation do not change.
- Limit: two ropes that join the same two anchors of the same two bodies are not told apart. That needs two sockets of one body at one
  point on both parts; no delivered part declares two rope sockets at one point.

## Acceptance

| # | The player sees | Defect it excludes | Test (`RopeArtworkTests`) |
|---|---|---|---|
| 1 | The ropes of a lever run from its ties to a Weight and to a Rope anchor in Build, while the beam turns, and after Reset; Cut on the lever takes the chosen one | Not drawn, no Cut, or drawn to the resting tie | `RopesOfAMovingBeamAreDrawnFromItsTiesAndCutTakesTheChosenOne` |
| 2 | Two ropes between the same two levers are both drawn, and Cut takes the chosen one | One drawn twice, or the wrong one cut | `CutTakesTheChosenOneOfTwoRopesBetweenTheSameTwoParts` |
| 3 | A rope from a lever over a Pulley has knots at its two ends only, and Cut on the Weight takes the Weight's span | A knot on the wheel, or none on the beam | `ARopeFromABeamOverAPulleyIsKnottedOnlyAtItsEndsAndCutTakesTheChosenSpan` |
| 4 | Anchor to Weight, and anchor to anchor over a Pulley, stay as they are | A regression of the single-body case | Existing rope tests in `WorkshopIntegrationHarnessTests` |

Each row runs with the connection made in either direction, except row 2, which has one rope in each direction.

Chrome proof is pending.
