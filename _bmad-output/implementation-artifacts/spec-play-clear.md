---
id: SPEC-play-clear
title: 'What a new player stumbles over: words, a place that does not fit, pale things, depth, the hardest lesson, the keyboard'
type: 'feature'
created: '2026-12-26'
status: 'ready for review'
baseline_revision: 'main once it contains PLAY-TOOLS and DRAW-ON-CHANGE'
companions:
  - '{project-root}/_bmad/custom/project-engineering-contract.md'
  - '{project-root}/_bmad/custom/element-free-engine-design.md'
  - '{project-root}/_bmad/custom/element-free-engine-review.md'
  - '{project-root}/docs/testing-guidance.md'
sources:
  - '{project-root}/docs/design/player-experience.md'
  - '{project-root}/docs/design/visual-and-ux-design.md'
  - '{project-root}/_bmad-output/implementation-artifacts/spec-play-tools.md'
---

# What a new player stumbles over

## Why

The game at `3fee2812` was played in Chrome on 26 December 2026 in the role of a new player. What annoyed most is repaired here, in six slices, each with its own update of the live site. This contract takes in the draft for placement cues, which is deleted: its points are in `PLAY-WORDS`, `PLAY-FITS`, `PLAY-CUES` and `PLAY-FOCUS`.

Desktop only, with mouse and keyboard, at the [page sizes](../../docs/design/player-experience.md#scope).

| Order | Slice | What the player gets | Why here |
| :--- | :--- | :--- | :--- |
| 1 | `PLAY-WORDS` | Every sentence in plain words, and the lesson's task on the page when it opens | The first screen of the first lesson speaks of "physical nudging" |
| 2 | `PLAY-CONTRAST` | Strands, the part in hand and clear parts stand out from the bench | From the second lesson on the player has to see wires, and the next slice gives him more of them |
| 3 | `PLAY-STRANDS`, then `PLAY-LENGTHS` | Strands over several parts, then their lengths. They have their own contracts: [strands](spec-play-strands.md), [lengths](spec-play-lengths.md) | The owner asked for both in so many words |
| 4 | `PLAY-FITS` | A place that does not fit shows it before the click | Every lesson begins with putting down a part |
| 5 | `PLAY-CUES` | Depth and distance can be read | "The domino effect" took six Runs and a look at the answer |
| 6 | `PLAY-PREPARED` | "Saved for later" with three connections in place of seven | It is the last playable lesson; fewer players meet it |
| 7 | `PLAY-FOCUS` | One way through the page with `Tab` | Nobody with a mouse is stopped by it |

The coordinator set this order on 26 December 2026. The slices of this contract need nothing of each other, except that `PLAY-CUES` uses what `PLAY-CONTRAST` measured, and that `PLAY-PREPARED` changes one hint of `PLAY-WORDS` and uses its finding. Each merges main once.

**What the tool bar already brings.** Read on 26 December 2026 in the working tree of `play-tools`, on top of `8bfca4e6` and not committed there yet. It is not repeated here: the status line names every button under the pointer or with the keyboard and says what it does or why it is off; it shows every text whole, on two lines where it must; every lesson opens in the angled view; a late answer to Pause says whether the machine stands or runs. Whoever starts a slice reads the published tool bar again first.

**The parts list needs no search now.** It has 54 parts in five groups, and a lesson shows a handful. If the Free workshop's list grows past about 100 parts, or testers are seen scrolling up and down for a part, it gets one.

## What was measured

Read from pixels of the playtest's pictures, and calculated by the WCAG formula. In the picture the lit bench is `#ffffea`, much lighter than its source colour, and the sky is `#91cbed`.

| Colour | On the bench | On the sky |
| :--- | :--- | :--- |
| Wall of the clear pipe, as it looks | 1.02 | 1.08 |
| Skirt of the bumper, as it looks | 1.01 | |
| Connected wire of `3fee2812`, its brightest difference | 1.19 | |
| Gold `#f7cb52` (signal) | 1.52 | 1.14 |
| Coral `#de7058` (power) | 3.16 | 1.82 |
| Brown `#9c743f` (rope) | 4.16 | 2.40 |
| Slate `#556573` | 5.93 | 3.42 |
| Navy `#293954` (belt, edges) | 11.48 | 6.62 |

So only navy and slate are clear of both grounds. The design already asks for a navy edge on every strand; the code of `8bfca4e6` draws none.

## What makes the page draw

DRAW-ON-CHANGE draws a picture only when something is written to it, and equal values are not written. Each slice below names what makes its things draw again. Each such line becomes a row of the table in the contract of DRAW-ON-CHANGE, with its test. What a comparison leaves out stays stale on the page, so it covers everything the picture is made from. Nothing here moves by itself: after the last change ten frames bring no new picture.

## PLAY-WORDS

### What changes

1. **The lesson's task is on the page when it opens.** Today it stands in the closed Goal panel. The status line shows the task until the player chooses something; then `BuildStatus` speaks. Goal shows the task and the hint as now.
2. **A lesson has three texts: `title`, `task`, `hint`.** `status` and `precision_status` go from the data, from `PuzzlePresentation` and from the page. A playable lesson also loses the second `title`, `description` and `hint` beside `presentation`, which the page does not show. The planned lessons have no `presentation` and keep theirs; `subtitle` stays, because it carries the plan's level and a test reads it. A task has at most 90 characters.
3. **One sentence after a change of difficulty,** for all lessons: "Forgiving: easier to solve." / "Balanced." / "Precise: harder to solve." In the Free workshop, where the slider changes nothing, it is not shown.
4. **`BuildStatus` alone says what can be done now.** Choosing a part, putting one down, `Escape`, going back to building, a change of tool and the end of a drag use it. News of a Run, of a drag under way, and a refusal keep their own sentences.
5. **After an Undo the part in hand keeps its name** above the button that puts it away.
6. **One name for one thing.** The part "Receiver" is called "Basket", as four lessons already call it. "Impact Lever" becomes "Impact lever", "Passive impact scoop" becomes "Ball scoop", "Set/Reset latch" becomes "Latch". These are display names in the packages; the identities stay.
7. **The names of points and settings stay where PLAY-CONNECT-1a put them:** declared by each package. Nothing gets a second list of names.
8. **First of all, "Saved for later" is tried without its own part.** Before any text is changed, a native test plays the lesson with its stored solution less the Hold timer, and one wire from battery to motor. What happens is written into this contract, under [PLAY-PREPARED](#play-prepared): the date, the commit, won or not, and when the ball arrived. A lesson that can be solved without its own part teaches nothing. This slice only finds out and records; the repair is in `PLAY-PREPARED`, with the test that keeps it.

### The lessons

| Lesson | Task | Hint |
| :--- | :--- | :--- |
| First principles | Place the two ramps so that the ball rolls into the basket. | Put the first ramp under the ball and tilt it a little towards the basket. Let the second one carry on where the first one ends. |
| Wait for it | Light the lamp one second after the ball hits the switch. | Place the Delay. Take the Signal tool. Connect the switch to the Delay, then the Delay to the lamp. |
| The domino effect | Make the last domino fall and light the lamp. | Stand four dominoes in a row between the ball and the last domino, one metre from middle to middle. Connect the last domino to the lamp with the Signal tool. |
| A little sidekick | Kick the ball back up the slope and into the basket. | The ball rolls down the slope. Stand the bumper at its foot. |
| Bounce into depth | Kick the ball up the slope into the basket at the back. | Hold the right mouse button and drag to see the slope from the side. Stand the bumper at its lower end. |
| Build the rebound | Kick the ball back up the slope and stop it over the basket. | Stand the bumper at the foot of the slope and the wall just behind the basket. A thicker wall is easier to hit. |
| Spring forward | Let the springboard throw the falling ball into the basket. | Stand the springboard under the ball and tilt it a little towards the basket. |
| Ready to rebound | Place the basket where the ball comes down. | The springboard is pressed and lets go when you press Run. Watch where the ball falls, then put the basket there. |
| Through the looking tube | Guide the falling ball through the pipe into the basket. | Hold the upper end of the pipe under the ball and tilt it down towards the basket. |
| A gentle turn | Turn the falling ball towards the basket with the bend. | Point one opening up, under the ball. The other one sends the ball down to the left. |
| Around the corner | Send the falling ball sideways into the basket. | Point one opening up, under the ball, and the other to the left, towards the basket. |
| Meet in the middle | Join the pipe to the bend so that the ball reaches the basket. | Choose Resize and make the pipe shorter. Tilt it, then move its lower end to the upper opening of the bend. |
| A change of lift | Burst the rising balloon. | Place the bowling ball high above the balloon, so that it lands on it hard. |
| Wind, then release | Wind the spring, then let it shoot the ball into the basket. | Put the spring under the ball, leaning a little towards the basket. Power: battery to motor. Belt: motor to spring. Signal: switch to Delay, then Delay to spring. |
| Saved for later | Run the motor only briefly. The spring shoots the ball after it has stopped. | Place the Hold timer. Power: battery to Hold timer, Hold timer to motor. Belt: motor to spring. Signal: switch to the first Delay; first Delay to the Hold timer and to the second Delay; second Delay to spring. |

How high and how far turned a part has to stand is the work of `PLAY-POSE`. It may add a height or an angle to these hints and keeps their style.

### The sentences of the page

| Today | From this slice on |
| :--- | :--- |
| "Placement rejected: the part would reach outside the bench there." | "The part would stick out over the edge of the bench here." |
| "Placement rejected: joining the other part there …" | "Joined to that part, this one would stick out over the edge of the bench." |
| "Placement rejected: resting there would lift the part outside the bench." | "Standing here, the part would reach too high." |
| "Placement rejected: resting there would push the part into another part." | "There is no room here. Another part is in the way." |
| "There is no room for this part here. …" | "There is no room here. Point at a free place, or move something first." |
| "Fixed puzzle instances cannot be edited." | "This part belongs to the puzzle and stays as it is." |
| "This part has no editable parameters." | "This part has nothing to set." |
| "Part identity is exhausted." / "Puzzle identities are exhausted." | "This machine cannot take any more parts." |
| "Select a movable part, choose a layer, then move it here." / "Select a movable part first." / "Choose a part to place, or select a movable part first." | "Choose a part that can be moved first." |
| "Paused. Step advances one tick; Resume continues from here." | "Paused. Resume goes on. Step goes on by a moment." |
| "12.00 s elapsed. Press Back to building to change the machine." | "The Run is over after 12 s. Press Back to building to change the machine." |
| "Cut queued. It takes effect on the next physical step." | "The rope is cut in a moment." |
| "WAITING FOR WORKER" / "Reliable response exceeded 50 ms; …" | Nothing. After a second without an answer the existing "The last change is still being checked." |
| "CHECKING PLACEMENT", "OPERATION TIMED OUT", "SIMULATION STOPPED" | "ONE MOMENT", "THIS TAKES LONGER", "THE MACHINE STOPPED" |
| "Construction saved in this browser." | "Saved in this browser." |
| "Load acknowledgement is incomplete; recover the session." | "It is not clear whether the save was loaded. Reload the page." |
| "Construction stored. Session acknowledgement is incomplete; do not retry automatically." / "… is indeterminate: …" | "Saved in this browser." The missing answer goes to the log only. |
| "The session cannot acknowledge another save." | "Your last save is still being written. Try again in a moment." |
| "No construction has been saved in this browser." | "Nothing is saved in this browser yet." |
| "This save uses different simulation settings." | "This save comes from another version of the game and cannot be opened." |
| "Construction loaded. Ready to run." | "Loaded." |
| "Construction loaded; scene restoration is incomplete." / "Construction loaded; presentation could not finish." | "Loaded, but not everything can be shown. Reload the page." |
| "Free Workshop keeps the capture region's settings unchanged." | Goes, by point 3. |

The tool bar settled when the words about Pause come; "tick" is still in them and goes here.

The implementer reads what stands behind each sentence before he replaces it. Where a sentence here would say something untrue, truth wins and the contract is corrected. In particular the two about saving: the player reads "Saved" only when the save can be loaded again. The page's start messages ("GPU UNAVAILABLE" and the like) belong to the loading lane and stay out, and so do the reasons for connections, which are `PLAY-CONNECT-3`.

**Draws again:** a label whose text changes, by the engine's own controls. No row is added.

### Acceptance

- **W1** Each playable lesson opens with its task on the status line without a press. After a part is chosen the line says what can be done with it. That the line shows it whole is the tool bar's rule; its test takes in the new texts.
- **W2** No developer word reaches the player. A test walks through the page as it is played (each lesson, a part chosen, in hand, moved, refused in each way that a refusal has, difficulty, Run, Pause, end, Save, Load, Undo) and reads every visible text; a second one reads every `presentation` of `content/puzzles.json`, every declared name and every value of the enums that have words. Neither finds an identifier (an underscore, a capital inside a word that is not all capitals) or a word of a short list kept beside the test: placement, rejected, payload, receiver, simulation, session, acknowledge, authored, committed, construction, instance, parameter, worker, tick, nudging, transport, capture. Control: each of today's sentences in the table above is found by the same rule, or is on the list by name in the test.
- **W3** Undo with a part in hand: its name still stands above the button that puts it away. Control: with nothing in hand there is no name and no button.
- **W4** After each of these the line says what `BuildStatus` says: choosing, putting down, `Escape`, back to building, a tool taken and put away, the end of a drag. Control: a refusal stays until something is accepted or chosen.
- **W5** A change of difficulty says the same kind of sentence in every lesson.
- **W6** Chrome, by someone who has not seen the answers: the first three lessons, reading only what the page says. Every word that needs a question is written down.
- **W7** The one-wire trial of "Saved for later" has been run and its result stands in this contract.

## PLAY-FITS

### What changes

1. **The preview stays when the place does not fit.** It stands where the pointer is, at its usual strength, with the sign "no": a coral disc with a navy edge and a cross on the bench under it, `20` layout units wide. The status line gives the reason, in the words of the refusal table, and no longer asks for a click. A dragged part does the same, and goes back to its start when it is let go there.
2. **A click there still answers,** with the same sentence beside the pointer. One function gives the sentence for both.
3. **On the sky there is no place,** so there is no preview. The line says: "Point at the bench. To hold the part higher, choose Move afterwards and drag the green arrow." A click says the same. The draft had the green arrow alone, but since the tool bar it shows only after Move.
4. **Three looks, three meanings:** usual strength = a click puts it here; much paler = not known yet (the 0.2 s rule stays); usual strength with the sign = it does not fit.
5. **A pointer at rest asks once.** The search remembers for what it gave its last answer: the place pointed at, the part and its size and settings, its turn, the height it is held at, the depth in use, the view and the state of the machine. While all are the same, the answer stands and no search starts. Any other one asks again. This replaces the new search in every frame.
6. A preview that has no pointer over the bench (the pointer is over a panel) stays as it is now.

**Draws again:** the answer to a search, by the place and look of the preview and by the visibility of the sign; the line by its text. Rows: "a place that does not fit: the sign", "from no room to free: the sign goes".

### Acceptance

- **F1** With a part in hand over a place without room, over the edge and into another part: the preview and the sign are there and the line gives the reason, before any click. Control: at a free place there is no sign, and a click puts the part where the preview stood.
- **F2** For every value of `PlacementRefusal`: the sentence before the click and the one after it are the same, and the click changes nothing in the machine.
- **F3** The pointer rests for 60 frames, over a free place and over a full one: one search is made, and after its answer no picture is drawn. Control: turning the part, another height, another setting, the part beside it moved away or a turn of the view each bring exactly the answer for the new state.
- **F4** The pointer on the sky: no preview, the sentence stands on the line, a click keeps the part in hand.
- **F5** A drag onto a full place shows the sign, and letting go brings the part back to its start with the reason.
- **F6** Chrome, in the crowded machine of 133 parts: the pointer from free to full and back; reason and sign appear without a click, and nothing flickers while the pointer rests.

## PLAY-CONTRAST

### The rule

It goes into [Visual Design](../../docs/design/visual-and-ux-design.md#on-the-bench): what the player has to find on the bench has an outline with a contrast of at least 3 to 1 with what lies behind it, in the picture as it is shown. Fills keep the approved palette. The edge is navy `#293954`, drawn without light so that it keeps its value.

1. **One technique for every edge,** in one place: for strands, the part in hand, clear parts, and any other part that turns out to need one. It takes a width in layout units and keeps it at every zoom, so that the edge holds at a distance as it does near by. A trial in the web build chooses between two: a second pass that draws the shape a little larger behind itself, or an edge in the shape's own surface where it turns away from the viewer, which needs no further drawing call. The trial has four cases: a signal wire, a ramp in hand, a clear pipe with a ball in it, and the machine of 131 parts. One technique stays. If neither serves all four, the slice stops and reports; it does not build two.
2. **Strands:** a navy edge on both sides, `1.5` layout units wide, on all four kinds, whole, in hand and loose. The belt, itself navy, has a cream `#fff8e9` line between its two strands instead. The hanging curves and dashes of `PLAY-STRANDS` take the edge from here.
3. **The part in hand:** the edge at full strength around the 50 % preview.
4. **Clear parts:** navy at the outline and clear in the middle, so that the ball inside stays visible. One material for everything clear, used by the packages of the pipes and by later clear parts. Their cream collars get a navy ring at the mouth, as artwork.
5. **The bumper's skirt** gets a navy band around its foot, as artwork.
6. **All other parts are measured,** at the opening view, on the bench and before the sky: at least half of the outline has 3 to 1. Where a part falls short its package gets a navy or slate band or base, as real things have. If more than eight parts fall short, the parts named above are published first and the others follow as `PLAY-CONTRAST-2`; the list then stands in this contract.

No colour outside the palette, no glow, and nothing in engine or page code names a part.

**Draws again:** a strand when its ends, its kind, its state (in hand, chosen, pale) or the zoom changes, because the edge keeps its width on the page; the preview's edge with the preview; artwork with its part. Rows: "a strand's edge keeps its width at another zoom", "the outline comes and goes with the part in hand".

### Acceptance

- **C1** The drawn strand of every kind has its edge, also in hand and while a tool fades it: the faded edge still has 3 to 1 for the kind whose tool is taken. A test over all values of the kinds fails for a new kind without it.
- **C2** Measured in Chrome pictures at 1366 × 650, over the bench and before the sky, at the opening view, at the nearest zoom (`8`) and at the farthest (`22`), and in the machine of 131 parts: across a strand, at 20 places along it, the darkest pixel has at least 3 to 1 with the ground beside it, at 19 of them or more. The same for the outline of the part in hand, for each pipe, bend and for the bumper, at 20 places around it. The same measurement on `3fee2812` fails for the signal wire, the pipe and the bumper. The measuring script is TypeScript in `tools/`, and is not a gate of the local round.
- **C3** A ball inside a clear pipe is seen in the picture: it has at least 3 to 1 at its own outline over half of its length in the pipe.
- **C4** Text and marks of the kinds stay as they are: the tool bar's tests stay green, unchanged.
- **C5** The edges cost no pictures. Measured as the drawing lane does it in `spec-draw-on-change.md`: Chrome, each version twice in turns before, after, after, before, at full speed and slowed four times, while the machine runs, while the view turns and while a part is dragged, with the playtest's machine of 131 parts and that lane's of 133 and 142. New pictures a second do not fall below the range measured before, and the page work a picture stays within its range. The drawing calls are written down beside them. Building with nothing moving still draws nothing.

## PLAY-CUES

Shown only: where a click or a drag puts a part does not change.

1. **Upright line.** While a part is in hand or being moved, every floating part has a dashed line from its underside straight down to its outline on the bench, and so has the part in hand once it is lifted. A part floats when its drawn underside is more than 0.05 m above the bench and it stands on no other part. With nothing in hand there are no lines.
2. **Metre marks.** Short marks along the bench's edges at each whole metre, while building. No grid across the bench: the design excludes it.
3. **Distance.** While a part is moved, or a new one is in hand at a place that fits, the distance to its nearest neighbour stands beside it: metres with one decimal, from middle to middle along the bench. This is what the domino hint calls "one metre from middle to middle".
4. **The domino lesson forgives.** With 1 to 3 in place it is played again without the answer. If the first domino must still be right to 0.1 m, the lesson's data is changed so that it is won with that domino anywhere within 0.2 m either side of its answer. No rule of the engine changes for it.

Lines and marks go through `PlacementShadows`, as further lines with their colour in the meshes it already has; no node for each part. They use the ochre of the bench outlines, with a dash on the sky side in navy if the measurement of `PLAY-CONTRAST` shows that ochre fails there (it has 2.04). Which part floats comes from the placed parts and their shapes.

**Draws again:** the lines when a part is taken in hand, put down or given up, when any part or its outline changes, and with the part in hand while it moves (its own small mesh, as its outline today); the marks at Run and back; the distance when the part in hand or its neighbour changes. Rows: "a part taken in hand: the upright lines", "the lifted part: its own line", "Run and back: the metre marks", "the part in hand moves: the distance".

### Acceptance

- **D1** With a part in hand each floating part has one line from its underside to its own outline. Controls: a part on the bench and one on another part have none; with nothing in hand nobody has one.
- **D2** The part in hand has a line once it is lifted and none while it stands.
- **D3** The lines go when the part is put down, when it is given up and at Run.
- **D4** A click puts the part in the same place with and without a neighbour's line. The placement tests stay green, unchanged.
- **D5** The distance shown is the distance measured after the part is put down, for a moved part and for a new one. Two parts at the same distance show one number and no flicker.
- **D6** If point 4 applies: the domino lesson is won with the first domino at its answer and at 0.2 m on either side; without the first domino it is not.
- **D7** Chrome: "Wind, then release" and "The domino effect" are solved in the angled view alone at 1366 × 650, by someone who has not seen the answers.

## PLAY-PREPARED

### Why seven is too many

"Wind, then release" is the lesson before. There the player makes four connections and learns: power to a motor, a belt to a spring, a signal through a Delay that lets it go. "Saved for later" asks for all of this again and adds one new part, the Hold timer, with three connections. Only these three are new.

### What changes

1. **A lesson can come with connections already made.** A new field `connections` in the lesson's data, in the same form as `solution_connections`, between fixed parts only. `solution_connections` then holds what the player adds. The start of the lesson and its solution are built from the same two lists.
2. **A connection that came with the lesson belongs to it,** as its fixed parts do: it cannot be removed or moved, and a press on it with its tool says "This connection belongs to the puzzle." The engine refuses the change with its own cause. Undo, Reset, Save and Load keep it. A save of the lesson that lacks it is refused with the words for a save of another version. The save's format stays, because the lesson itself says what it came with. No other lesson gets the field now.
3. **"Saved for later" comes with four:** the belt from motor to spring, switch to the first Delay, first Delay to the second, second Delay to the spring. The player places the Hold timer and connects battery to Hold timer, Hold timer to motor, first Delay to Hold timer.
4. **The goal checks what the task says.** By reading, a wire straight from the battery to the motor solves the lesson even today: the goal asks only for the ball in the basket. With four connections prepared that would be a solution in one wire that leaves out the new part. `PLAY-WORDS` tries it. If it is won, a goal can also name a fixed part that must have no power at that moment, by a declared state of that part. For this lesson: the ball is in the basket while the motor has no power. If it is not won, this point falls away.

   Result of the trial: not run yet.
5. **The new hint:** "The belt and the signals to the spring are ready. Place the Hold timer. Power: battery to Hold timer, Hold timer to motor. Signal: the Delay that the switch starts, to the Hold timer." It is three steps, in the order in which they are done.

Not chosen: a lesson between the two (the campaign already gives the Hold timer its place there), and step-by-step instructions with their own state on the page (a second way to teach, for one lesson).

**Draws again:** strands of a lesson when it opens, as after Load. Row "Undo, Load, Reset" of the table gets "another lesson".

### Acceptance

- **P1** The lesson opens with its four connections, drawn like any other. After Run, Reset, Save and Load, and Undo of everything that the player did, the same four are there.
- **P2** The four with the player's three win the lesson. Controls: without the Hold timer's signal it is not won; with the battery wired straight to the motor it is not won.
- **P3** Removing or moving a prepared connection is refused with its cause, from the page and in the engine; the player's own can be removed.
- **P4** Data that connects a part of the player's list, or names an unknown part, is refused when the content is read. A lesson without the field has no connections at its start.
- **P5** All other lessons are won as before by their stored solutions.
- **P6** Chrome: a tester who has just solved "Wind, then release" solves it with the Hold timer, without help beyond the hint. The number of Runs is written down, not judged.

## PLAY-FOCUS

### The rule

It is [rule 9.2](../../docs/design/player-experience.md#keyboard) of the player experience in detail.

1. **One order.** `Tab` goes: level picker, the tools, Goal, Menu, an open panel's rows, the parts list, the selected part's panel, Run, Undo, and again from the start. `Shift+Tab` goes back. During a Run: level picker, Goal, Menu, an open panel, the controls of the selected part, Pause, Resume and Step as far as they are on, "Back to building". What is switched off or hidden is left out.
2. **On a fresh page the first `Tab` goes to the first stop;** no click is needed before it.
3. **A list is one stop.** Up and Down go through its rows, `Home` and `End` to its ends, and it scrolls along. `Tab` leaves it. Coming back, it is at the row where it was.
4. **It is always seen.** The stop has a ring of navy `#293954`, `2` units wide, `2` units outside its edge, on every kind of control. Never is a hidden or switched-off thing the stop.
5. **`Enter` presses, `Space` is Run and Back to building, everywhere.** While a number is typed, both belong to the number, as now.
6. **A mouse press leaves no ring** and does not keep the keyboard, on any control. This is the rule of the parts list, made one for all. It also removes the reason why level picker and tools take no keyboard today: a picker that kept it after a click opened again at the next `Enter`.
7. **When the stop goes away** (Run, a closed panel, a part put down) the ring goes to Run, or "Back to building" during a Run. If there was no ring, there is none after it.
8. `Escape` does what it does now, and closes an open panel; the ring goes to the button that opened it.

The bench is no stop yet. Choosing parts and points on it with the arrow keys comes with `PLAY-CONNECT-6`, as one stop between the parts list and the part's panel. A part can be taken from the list by keyboard here, but not put down: that still needs the mouse, and this slice does not claim more.

The order is one list in one place. Controls register nothing by themselves, and a new control without a place in the list fails a test.

**Draws again:** the ring, by the control that has the keyboard, in the engine's own drawing. Row: "`Tab`: the ring goes to the next stop".

### Acceptance

- **K1** From a fresh page, `Tab` alone reaches every control that can be used, once, in the order of rule 1, and comes back to the first. The same during a Run, paused, with Goal open, with Menu open and with a part selected. `Shift+Tab` gives the reverse order.
- **K2** At every stop the ring is inside the page, not covered by a panel, and the stop can be used with `Enter`.
- **K3** `Tab` to the parts list, Down, `Enter`: the outlined part is in hand.
- **K4** `Space` starts and ends a Run from every stop, and presses nothing.
- **K5** After a mouse press on each kind of control there is no ring, and `Enter` does nothing. The level picker does not open again.
- **K6** Run pressed by keyboard with the stop on Undo: the ring is on "Back to building". Ending the Run brings it to Run.
- **K7** Every visible control of the page that takes a press is in the order; one that is not fails the test by name.
- **K8** Chrome at 1366 × 650 and 1440 × 900: K1 on the live site, with pictures of the ring on a tool, on a row of the list, on Run and in the Menu.

## For every slice

- Native tests play the real page (`NativeSceneFixture`) with mouse and key input. Pictures and the word "seen" need Chrome on the live site with human controls only.
- The slice takes its rows from here to `docs/design` as present behaviour, and takes the "not built yet" away there.
- `Workshop.cs`, `WorkshopGuidance.cs` and `WorkshopConnections.cs` do not grow.
- `PLAY-WORDS`, `PLAY-FITS`, `PLAY-CUES` and `PLAY-FOCUS` change the page and its content: affected tests while building, one full local round for the merged commit. `PLAY-CONTRAST` changes the drawing of all parts, `PLAY-PREPARED` the reading of lessons and the goal: the same, and all stored solutions are played.

## Not in this package

- The reasons why a connection does not fit (`PLAY-CONNECT-3`), what is missing (`PLAY-CONNECT-4`), the drawn hand and the bench by keyboard (`PLAY-CONNECT-6`), height and turn in a lesson (`PLAY-POSE`).
- The phone.
- The descriptions in the packages, for example "Lights when its ActivationIn socket receives a signal." The page shows none of them. Whoever shows them first rewrites them.
- Any new rule for where a click puts a part.

## To check at the start of a slice

This contract was written by reading `8bfca4e6`, while the tool bar was still being built, and from pictures of `3fee2812`. Nothing in it was tried in the running game except the measurements above. Before building:

- `PLAY-WORDS`: whether the wire from battery to motor solves "Saved for later", and whether the new parts list shows every name whole. The tool bar's T1 asks for it; if it is so, "Ball scoop" is still the better name.
- `PLAY-CONTRAST`: which technique for the edge works in the web build, and what the measurement says of all 54 parts.

No question is open for the owner.
