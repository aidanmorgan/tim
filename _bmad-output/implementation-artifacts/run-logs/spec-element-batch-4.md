# Run log: element batch 4

Append-only. Contract: [spec-element-batch-4.md](../spec-element-batch-4.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

Native runs of the production engine, on main `e018a413` with this branch.

- **Cams, lift.** Single-lobe 0.150 m once a turn, Double-lobe 0.120 m twice, Rise-hold-fall 0.122 m once, in both directions of turning.
- **Cams, following.** At 1 rad/s the table is at most 0.7 mm off the drawn outline. At 12, 6 and 6 rad/s it is 0.000, 0.000 and 0.001 m off; at 20 rad/s 0.063, 0.131 and 0.130 m. A Motor's default is 6 rad/s, so a cam that is joined to it directly follows its lobe. The texts name the limits as turns a second.
- **Rise-hold-fall.** At the top for 0.31 of a turn, and the same at twice the speed; the Single-lobe cam for 0.11.
- **Cams, load.** A Tennis ball and a Bowling ball stay aboard for ten seconds on a Motor at its default.
- **Docking lift.** A Basketball rolls out at 0.500, 2.000 and 6.000 m after 2.2, 3.6 and 7.6 s. At 20 N a Bowling ball stays at 0.000 m and the empty tray reaches 2.000 m; at 100 N the Bowling ball reaches 2.000 m. A Wall across the way stops the tray at 0.737 m.
- **Docking ferry.** A Basketball leaves the deck at 1.500 m after 1.8 s at 2.5 m/s, and at 5.993 m after 2.3 s at 4 m/s. Two balls handed over by a lift in a row stay aboard, with a Tennis ball or a Pool ball behind a Tennis ball.
- **Rack drive.** A Bowling ball sinks the bar 0.600 m; gear and Conveyor roller turn 3.000 rad each. A Pool ball sinks it 0.017 m and a Tennis ball 0.011 m. A Basketball that also has to turn a cam with a Bowling ball on it sinks 0.032 m.
- **On end.** Cams follow their lobes upright and on every side, and do not upside down (now in their texts and in row C11). Lift and ferry run their whole stroke on three ends.
- **Too large a ball** (probes, not kept as tests). The lift let a ball of 0.8 m out at the top and kept one of 0.9 m. The ferry took 0.7 to 1.2 m across. The cams carried 0.7 to 1.2 m set down in the middle. The Rack drive took 1.0 m; at 1.2 m the ball would have started inside it.

## E2 Changes the tests forced

- **Names.** The ids `cam_single`, `cam_double` and `cam_dwell` broke the guard on element names in solver code, which uses those words. See the contract's decision.
- **Rise-hold-fall cam.** Its declared inertia left out a product term; `CompoundInertiaTests` found it.
- **Docking lift, base.** Two lifts in a row lost a Pool ball: the base reached 0.2 m past the tray on the open side, so a neighbour's tray could not come nearer than 0.26 m to the plate, and the ball fell between them. The base now ends with the tray.
- **Docking lift, drawing.** Plate and posts were drawn as tall as their height squared, because a bound scale multiplies the scale that the scene gives the node. The scene's scale is 1 now, in the ferry's rails too. The drawn-and-solid check found it.
- **Docking lift, sleeves.** They stood out past the plate and would have caught a neighbour; they are level with it now.
- **Docking ferry.** Two balls in a row and balls that start at the front were thrown over the lip or left behind. Slope 8 degrees, lip 0.30 m, near dock 0.42 m, push 25 N, distance 1.5 to 6 m and speed 2.5 to 4 m/s hold every start and size that was tried. A fast ball of 70 cm leaves up to 0.12 m before the deck stands, so that row allows 0.2 m, the radius of the smallest ball: no gap is left that a ball falls into.
- **Rack drive.** The teeth are 4 cm high in place of 3.5 cm, on the grid that `CompoundInertiaTests` samples. The gear's friction went from 1.4 to 1.8 N·m, because a Pool ball crept down 0.27 m.
- **First runs.** The Single-lobe cam's own tests were first run when its package was already there, so they were not seen to fail without it. The other parts' tests were.
