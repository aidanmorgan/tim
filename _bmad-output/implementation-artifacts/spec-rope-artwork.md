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

## Length

Review of 84a29a20 found that a new rope was measured from the part's pose, not from the beam that carries the tie: 0.89 m too long at
+30 degrees and 0.91 m too short at -30. A new rope is now as long as the distance between its ties, each placed on its own body where
the compiled scene starts that body. `ElementPortCatalogue.Anchor` names a socket's body and place for both this and `RopeOf`.

A tied rope keeps its length when its part is moved, turned or configured, the tilt included, and is measured again only when it is tied
again. A part moved closer leaves slack; a part moved away leaves the rope too short, and it pulls when the Run starts. This is the
present rule and does not change.

Not in this slice: `SocketWorld`, the end of a signal or power wire, uses the part's pose. It needs the body's present pose, not its
starting pose, and no delivered part has such a socket on a moving body.

## Acceptance

| # | The player sees | Defect it excludes | Test (`RopeArtworkTests`) |
|---|---|---|---|
| 1 | The ropes of a lever run from its ties to a Weight and to a Rope anchor in Build, while the beam turns, and after Reset; Cut on the lever takes the chosen one | Not drawn, no Cut, or drawn to the resting tie | `RopesOfAMovingBeamAreDrawnFromItsTiesAndCutTakesTheChosenOne` |
| 2 | Two ropes between the same two levers are both drawn, and Cut takes the chosen one | One drawn twice, or the wrong one cut | `CutTakesTheChosenOneOfTwoRopesBetweenTheSameTwoParts` |
| 3 | A rope from a lever over a Pulley has knots at its two ends only, and Cut on the Weight takes the Weight's span | A knot on the wheel, or none on the beam | `ARopeFromABeamOverAPulleyIsKnottedOnlyAtItsEndsAndCutTakesTheChosenSpan` |
| 4 | Anchor to Weight, and anchor to anchor over a Pulley, stay as they are | A regression of the single-body case | Existing rope tests in `WorkshopIntegrationHarnessTests` |
| 5 | A rope from a lever tilted 0, +30 or -30 degrees to a Rope anchor or a Weight is as long as its gap, and the lever rests when the Run starts | A slack rope, or a lever that jumps | `ARopeTiedToATiltedBeamIsAsLongAsItsGapAndLeavesTheBeamAtRest` |
| 6 | The same over a Pulley, span by span | A first span 6 cm short, which turns the lever | `ARopeFromATiltedBeamOverAPulleyIsAsLongAsItsGapsAndLeavesTheBeamAtRest` |
| 7 | Tilting the lever after tying keeps the rope's length; tying again measures it | A tilt that follows another rule than a move | `TiltingTheBeamAfterTyingKeepsTheRopesLengthUntilItIsTiedAgain` |

Rows 1 and 3 run with the connection made in either direction, row 2 has one rope in each direction, and row 5 measures both ways.

## Release note

Ropes tied to an Impact lever are now drawn and can be cut. A new rope tied to a tilted lever has the right length. A rope already saved
from a tilted lever keeps its old, wrong length until it is tied again.

## Merge with main 727a140a

No conflicts. One file changed on both sides, `engine/MachineWorld.Gpu.cs`: main deleted the presentation telemetry there, and nothing
here used it. None of the parts of element batch 1 has a rope socket, so no test rope was added.

The full round on the merge and the Chrome proof are pending.
