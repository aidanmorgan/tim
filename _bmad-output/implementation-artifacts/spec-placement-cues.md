# Specification draft: placement cues — see how deep a part stands and how far it is from its neighbour

Status: draft, no code yet. It follows the placement, parts list and ONE-TICK package.

## 1. Fault
Two lessons were played by hand in the angled view at 1366 by 650, on the page built from 151949ec.

- **"Wind, then release":** the ball floats 4.8 m up. With the pointer on the bench just below the ball in the picture, the spring in hand looks exactly under the ball but stands metres behind it. Only the ball's small dashed outline, further forward, tells where "under the ball" is, and nothing links the two.
- **The same lesson, a little higher:** the pointer is on the sky. No spring is shown, and a click answers "Placement rejected: the part would reach outside the bench there." It does not say what to do.
- **"The domino effect":** the hint says "one metre apart", but nothing shows a metre. The first domino won at -4.0 m. At about -3.9 m the ball fell past it and at about -4.1 m it clipped the top edge without knocking it over. Both figures are estimates from the drag. The lesson took six Runs and a look at the answer.
- **Keyboard:** Tab does not lead from the menu button to the parts list (`deferred-work.md`).

## 2. Change
Points 1 to 4 are shown only: where a click or a drag puts a part does not change.

1. **Upright line.** While a part is in hand or being moved, every floating part has a dashed line from its underside straight down to its outline on the bench, and so does the part in hand once it is lifted. A part floats when its drawn underside is more than 0.05 m above the bench and it stands on no other part. With nothing in hand there are no lines.
2. **Metre marks.** Short marks stand along the bench edges at each whole metre, during building only. There is no grid across the bench: the design excludes it.
3. **Distance.** While a part is being moved, or a new one is in hand, the distance to its nearest neighbour is shown beside it, in metres with one decimal, measured from middle to middle along the bench. The hint's "one metre apart" means the same distance.
4. **Click on the sky.** The refusal says: "Point at the bench. Lift the part with the green arrow afterwards." The refusal for a place the part does not fit stays as it is.
5. **Lesson margin.** With 1 to 3 in place "The domino effect" is played again without the answer. If the first domino must still be right to 0.1 m, the lesson's data gets a wider margin: the row wins with the first domino anywhere within 0.2 m either side of its answer.
6. **Tab to the parts list.** Tab from the menu button reaches the parts list, and Enter takes the part that has the focus.

## 3. How it is drawn
- Lines and marks go through the dashed drawing of `PlacementShadows`, into its one mesh. There is no node for each part. The drawing lane is merging those outlines into one mesh, so this work starts after that merge.
- Which part floats comes from the placed parts and their shapes. No part kind is named.
- The mesh is built again only when a part, the part in hand or the view of the bench changes.

## 4. Acceptance
| Behaviour | Proof |
| --- | --- |
| With a part in hand, each floating part has one line from its underside to its own outline; a part on the bench or on another part has none | test on the drawn lines, with a standing part as control |
| The part in hand has a line once lifted and none while it stands | test through the green arrow |
| Lines go when the part is put down, cancelled or at Run | test for each of the three |
| A click puts the part in the same place with and without a floating neighbour's line | existing placement tests stay green, unchanged |
| The distance shown is the distance after the part is put down, for a moved part and for a new one | test: move, read, put down, measure |
| A click on the sky says what to do and the part stays in hand | test on the shown text |
| The first domino wins within 0.2 m either side of its answer, if point 5 applies | test in `LaunchLessonSolveTests` |
| Tab from the menu button comes to the parts list and Enter takes a part | test through key input, and Chrome |
| After an Undo with a part in hand, the parts panel still names that part (first item, `deferred-work.md`) | test on the shown name |
| A row of the parts list pressed and held while the answer to a change arrives still gives its part | Chrome |
| Both lessons are solved in the angled view alone, at 1366 by 650, without the answer | Chrome, by hand, by someone who has not seen the answers |

## 5. Not in this package
- Lessons opening in the angled view, and the status line cut off at 650 px height: tool bar lane.
- Any new rule for where a click puts a part.
