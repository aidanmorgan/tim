# Run log: element batch 5

Append-only. Contract: [spec-element-batch-5.md](../spec-element-batch-5.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

Read from native Runs of the shipped parts. These are measurements, not acceptance bounds.

- **Airlift** (before the repair in E6, at 8 m/s). 9 N leaves a Basketball at the foot; 14 N raises it. A Bowling ball needs about 60 N, which takes a Battery of 480 W. A Cannonball weighs 58.9 N and stays down at the greatest force: 480 W is 60 N at 8 m/s, and no Battery gives more.
- **Brake.** It holds a motor a tenth weaker than its own torque and slips against one a tenth stronger. Its default is 30 N·m. At 200 N·m it stops a motor of 100 N·m and 20 rad/s with a Cannonball on the belt.
- **Electric mixer.** At speed 10 and the default 8 N·m, with a Cannonball in the bowl, it turns 30 to 33 rad in 20 s and keeps the ball in. At 12 N·m it turns 163 to 175 rad and throws the ball out.
- **Ball blaster.** The default store is 8 J. A Tennis ball leaves at 6.7 to 6.8 m/s and a Baseball at about 10.3 m/s. A store of 50 J gives six shots and 98 J gives twelve.
- **Hanging bucket.** It keeps a Bowling ball and a Tennis ball when it stops short from up to 3.6 m/s. A ball dropped on its handle bounces off. Balls up to 0.7 m across go in beside it.
- **Cage.** It keeps its ball when it stops short from 3.1 m/s.
- **Hook.** With a 1 kg Weight on it, a lift that stops short lets the Weight slip 0.10 m against 1.5 kg and 0.33 m against 2 kg; it stays on. Against 4 kg it is flung off, and against 8 kg it was flung off and caught again.

## E2 Adversarial probes

- **Carriers stopped on the way, loaded.** Bucket, cage and hook each lifted a load and were stopped short. Bucket and cage kept it. The hook kept it up to twice the load's mass, so its row stops there and its description says that a fast lift that stops suddenly can throw the load off.
- **The heaviest ball at the greatest speed.** The Cannonball does not rise in the Airlift, so the row expects that and the description says it. The mixer and the Brake pass with it.
- **Both chains of the larger machine**, in seven cases of a test that was not committed, on the engine after the merge of `ba91b74b`. A Basketball is too light to lift the cage through the bucket; a Bowling ball does it.

## E3 Changes the tests forced

- **Ball diverter.** Its nose was blunt enough to balance a Pool ball at Wedge position 0. The nose is now sharper, and a test sends the ball down the exact middle.
- **Airlift.** The flat roof under the exit became a round bend.
- **Mixer.** The square bowl became one with six sides and two sills.
- **Cage.** A visible back rail replaced a hidden weight. The slope in its test is 4 m long.
- **Ball blaster.** The drawn barrel states the wall that the ball touches.
- **Colours.** The bucket is coral, the Brake's plate blue and the Hook navy. Matte surfaces have a roughness of 0.48.
- **From the review of batch 4.** Loaded stops, the heaviest ball, tests that first show the movement, and rows that read the drawn lamp were added to the parts they concern. Two descriptions changed: Airlift (a Cannonball is too heavy) and Hook (a sudden stop).
- **From the first run of the whole test project.** Four ids changed to `brake`, `hanging_bucket`, `cage` and `hook`, because the old ones held words that the solver uses for physics. The Cage's ring sits 2 cm lower, in the roof instead of only touching it. The Ball blaster declares the power event of its own supply, and the test that lists the parts with an event cue names it.

## E4 Verification

| Check | Commit | Result |
|---|---|---|
| Whole `CuriousContraptions.tests`, first run | `e2bdfc97` | 11,920 passed, 6 failed, 0 skipped |
| Whole `CuriousContraptions.tests`, after the repairs | `48414523` | 11,934 of 11,934, 0 skipped (run `20261231T215625.3232010Z-1fdb2adb`) |
| Registration classes of the four tool projects, first run | `48414523` | 495 passed, 1 failed, 0 skipped |
| Registration classes of the four tool projects, after the repair | `438464ea` | 496 of 496, 0 skipped (run `20261231T230518.4899480Z-d180f539`) |
| `npm run lint:check` | `48414523` | clean |
| Maintainability | `48414523` | 0 violations |
| Compiler logs | `48414523` | five logs, 0 warnings |

- **First whole run.** Five failures were ours; E3 names their repairs. The sixth, `PalettePlacementTests.AHoldOnASettingIsOneChangeAndOneUndo(counter, target_count)`, ended in "Handle is not initialized", the fault of the Godot test host that `deferred-work.md` records. It passed in the second run.
- **First registration run.** The Hook and the Hanging bucket gave "none" as their mode record, which is not a mode. They have no settings, so it is now `Configuration=Fixed`.
- **After the second whole run** only these two document lines changed. No test of `CuriousContraptions.tests` reads them, so its result stands.

## E5 Page check

Played on a local Release web build in Chrome, in the angled 3D view, with the parts list, the arrows, the settings and the connection tools. The Airlift, Large clear pipe, Brake, Electric mixer, Hanging bucket, Cage and Ball diverter were played on the build of `fb18abf7`; the Ball blaster, the Hook and the machine of eight on the build of `717adacc`. `717adacc` adds only the merge of `7230a43d` (tools and rules). No Run showed a fault or a console message, and Back to building restored the same picture each time.

### Each part

Each of the eight was placed, set and run, and then saved, loaded into a new page and run for the full 30 s.

- **Airlift.** Without power the ball stays at the foot. With power it rises through the clear tube and leaves at the top. At Force 9 it stays down. With the Battery switched off during the Run it falls back, and it rises again when the Battery is on.
- **Large clear pipe.** A ball 1.4 m across rolls through two joined pipes, over the joint.
- **Brake.** The Conveyor stands still while the Brake has power and runs once its Battery is off. At Holding force 10 the Brake slips and the Conveyor runs.
- **Electric mixer.** It throws the balls out at its default speed and only stirs them at Speed 1.
- **Hanging bucket.** The ball drops in beside the handle and takes the bucket down; empty, it goes up. A second rope from the foot turns it over, the ball falls out and the empty bucket goes back up.
- **Cage.** It goes down with the ball and up without it. Gate opening 0.9 shows the raised gate.
- **Hook.** With its bowl through the ring of a 4 kg Weight and 7 kg on the other end, it lifts the Weight and holds it to the end of the Run.
- **Ball blaster.** Aimed up under a Repeating clock, it shoots a Tennis ball, catches it again and shoots it again.
- **Ball diverter (repair).** At Wedge position 0 a Pool ball on the exact middle goes by, and a Basketball stops, as described.

### The machine of eight

Positions are x, y, z in metres; the bench top is at −0.46. Where two numbers stand, they are x and z on the bench.

- **Belt half:** Electric motor (−5.2, 2.2, −2.4), Brake (−3, 2.2, −2.4), Conveyor belt (−0.75, 2.5, −2.28) with a Bowling ball at x −1.5; Batteries at (−0.4, 3.6) for the motor and (2.6, 3.6) for the Brake; belts from motor to Brake to Conveyor.
- **Lifting half:** Hanging bucket (1.9, 0.9, −2.28), Pulleys at (2.3, 4.6, −2.4) and (4.5, 4.6, −2.4), Cage on the bench at (4.9, −2.28) with a Tennis ball in it, Hook (4.9, 1.145, −2.28) in the ring of the Cage.
- **Ball half:** Repeating clock (−6, 3.6), Ball blaster (−5.4, 0.57, 1.4) with a Tennis ball, Airlift (−3, 1.4) with Exit height 3, Large clear pipe (0.3, 2.29, 1.4) at −8 degrees, Electric mixer (3.4, 1.4) turned 180 degrees; Batteries at (−3.4, 3.6) and (1, 3.6).

The clock fires the blaster. The ball flies into the Airlift, rises, rolls down through the pipe and drops into the mixer's bowl at about 4.5 s. The mixer has it out over the open side by 4.9 s, and it rolls off the front of the bench (seen in close pictures of the ball half played alone). Meanwhile the Brake holds the belt. When its Battery is switched off, the Conveyor carries the Bowling ball into the bucket, the bucket goes down, and the Hook lifts the Cage with its ball. With the Battery left on, the belt stands still for the whole 30 s. That second case was run after Save and Load.

### Again after the last repairs

The Cage's lower ring, the four new ids and the Ball blaster's added event came after the check above. So the Cage, the Hook, the Ball blaster and the machine of eight were played again on the build of `48414523`, with the Hook in the cage's ring at height 1.125. All four passed, with Save, Load and 30 s, without a fault or a console message, and Back to building restored each picture. The pictures show the Hook lifting the Cage with its ball after the Bowling ball lands in the bucket.

### Where the page script slipped

None of these was a fault of the game; each shows where a player has to look.

- A click on the middle of the blaster or of the mixer takes the ball inside. The grip and the mixer's head take the part.
- The Rope tool shows two marks where the Hook sits in a ring: the Hook's own mark floats above, with a line to it, and the ring keeps its mark. A click on the ring ties the rope to the ring.
- A click on the middle of the Brake takes "Turning in". "Turning out" is the right pulley.
- The Hanging bucket has two rope points, so a click on its middle asks which one.
- Shift snaps a move to 0.1 m. In the ring of a 1 kg Weight the Hook did not fit at any of the snapped heights tried; a larger ring takes it, and a drag without Shift can stop at any height.

## E6 Repair after the first review

- **Brake.** Its drive was rated at 20 rad/s, which only sized its request: 600 W by default. It is now rated at 0.01 rad/s and asks for 0.3 W; holding and slipping are the same. On the old rating both rows with a holding Brake beside an Airlift failed (the ball stayed at the foot), and the rows for holding on one Battery and for slipping at speed passed.
- **Airlift.** The air is 4 m/s instead of 8 and the default force 20 N instead of 14, so it asks for 80 W instead of 112. Measured at 20 N: a Basketball is out of a 4 m tower after 2.6 s (2.8 s before) and of a 7 m one after 4.2 s; a Tennis ball, Pool ball and Baseball are out at 7 m after 2.1 to 2.5 s; a Bowling ball at 60 N and 240 W after 3.2 s at 3 m and 6.1 s at 7 m. A Cannonball stays. On one ordinary Battery a Basketball is out after 2.6 s beside a mixer, a Linear pusher or a Brake. Beside a Motor it stays at the foot.
- **Ball blaster.** Two balls in the barrel answer "ambiguous" to every signal and neither moves; while the second still bounces at the mouth the answer is "obstructed". Only taking one out while building frees the barrel. With 8 J it shoots once.
- **Hook.** The spec said that a load comes free when it is set down. It does not. In eight cases (1 and 4 kg, the hook facing either way, the belt started at once or after 3 s) the belt took the hook along in the ring. The spec, the scope correction and the description now say so, and H11 tests it.
- **Ball diverter.** Two lost spaces in its scene file are back.

The repair is `83dab536`. The checks ran on `2f9fd60a`, its merge with main `8159c01b` (element batch 4):

| Check | Result |
|---|---|
| Registration, catalogue, guard and touched classes of the five test projects | 3,176 of 3,176, 0 skipped (run `20270101T010044.2426450Z-7bd77e69`) |
| Compiler logs | five logs, 0 warnings |
| `npm run lint:check` | clean |
| Maintainability | 0 violations |
| Chrome, local Release web build, angled 3D view | no fault, no console message; Back to building restored each picture |

In Chrome a Basketball left the Airlift's top with a holding Brake on the same Battery. The Airlift, the Ball blaster and the machine of eight played again, each with Save, Load and 30 s. With the slower Airlift the Tennis ball still lands in the mixer's bowl at about 4.5 s and is thrown out at about 4.9 s. The panels of the Airlift, Electric mixer, Ball blaster and Hook show the new texts.
