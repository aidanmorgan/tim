# Run log: element batch 5

Append-only. Contract: [spec-element-batch-5.md](../spec-element-batch-5.md). Entries are cited by anchor; nobody reads this file in full.

## E1 Measured behaviour

Read from native Runs of the shipped parts. These are measurements, not acceptance bounds.

- **Airlift.** 9 N leaves a Basketball at the foot; 14 N raises it. A Bowling ball needs about 60 N, which takes a Battery of 480 W. A Cannonball weighs 58.9 N and stays down at the greatest force: 480 W is 60 N at 8 m/s, and no Battery gives more.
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
