# Run log: element batch 4

Append-only. Contract: [spec-element-batch-4.md](../spec-element-batch-4.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

Native runs of the production engine, on main `e018a413` with this branch.

- **Cams, lift.** Single-lobe 0.150 m once a turn, Double-lobe 0.120 m twice, Rise-hold-fall 0.122 m once, in both directions of turning.
- **Cams, following.** At 1 rad/s the table is at most 0.7 mm off the drawn outline. At 12, 6 and 6 rad/s it is 0.000, 0.000 and 0.001 m off; at 20 rad/s 0.063, 0.131 and 0.130 m. A Motor's default is 6 rad/s, so a cam that is joined to it directly follows its lobe. The texts name the limits as turns a second.
- **Rise-hold-fall.** At the top for 0.31 of a turn, and the same at twice the speed; the Single-lobe cam for 0.11.
- **Cams, load.** A Tennis ball and a Bowling ball stay aboard for ten seconds on a Motor at its default.

## E2 Changes the tests forced

- **Names.** The ids `cam_single`, `cam_double` and `cam_dwell` broke the guard on element names in solver code, which uses those words. See the contract's decision.
- **Rise-hold-fall cam.** Its declared inertia left out a product term; `CompoundInertiaTests` found it.
- **Docking lift, base.** Two lifts in a row lost a Pool ball: the base reached 0.2 m past the tray on the open side, so a neighbour's tray could not come nearer than 0.26 m to the plate, and the ball fell between them. The base now ends with the tray.
- **Docking lift, drawing.** Plate and posts were drawn as tall as their height squared, because a bound scale multiplies the scale that the scene gives the node. The scene's scale is 1 now, in the ferry's rails too. The drawn-and-solid check found it.
- **First runs.** The Single-lobe cam's own tests were first run when its package was already there, so they were not seen to fail without it. The other parts' tests were.
