---
id: SPEC-play-clear
title: 'What a new player stumbles over: words, a place that does not fit, pale things, depth, the hardest lesson, the keyboard'
type: 'feature'
created: '2026-12-26'
status: 'ready for review'
baseline_revision: 'main 8b58acd9, which contains PLAY-TOOLS and DRAW-ON-CHANGE'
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

The game at `3fee2812` was played in Chrome on 26 December 2026 in the role of a new player. What annoyed most is repaired here, in nine slices, each with its own update of the live site. This contract takes in the draft for placement cues, which is deleted: its points are in `PLAY-WORDS`, `PLAY-FITS`, `PLAY-CUES` and `PLAY-FOCUS`.

Desktop only, with mouse and keyboard, at the [page sizes](../../docs/design/player-experience.md#scope).

| Order | Slice | What the player gets | Why here |
| :--- | :--- | :--- | :--- |
| 1 | `PLAY-WORDS` | Every sentence in plain words, and the lesson's task on the page when it opens | The first screen of the first lesson speaks of "physical nudging" |
| 2 | `PLAY-KEEP` | A reload or another lesson no longer loses the machine | It is the only point of the list that destroys what the player made |
| 3 | `PLAY-PARTS` | The page says what each part does, and which socket a wire or a rope takes | The list has over fifty parts and gives only their names; a wire at the wrong socket looks like one at the right socket |
| 4 | `PLAY-NEXT` | The page says why a Run did not solve the lesson, and leads from a solved lesson to the next | A new player meets it in the first Run; its marks for solved lessons use what `PLAY-KEEP` builds |
| 5 | `PLAY-CONTRAST` | Strands, the part in hand and clear parts stand out from the bench | From the second lesson on the player has to see wires, and the next slice gives him more of them |
| 6 | `PLAY-STRANDS`, then `PLAY-LENGTHS` | Strands over several parts, then their lengths. They have their own contracts: [strands](spec-play-strands.md), [lengths](spec-play-lengths.md) | The owner asked for both in so many words |
| 7 | `PLAY-FITS` | A place that does not fit shows it before the click | Every lesson begins with putting down a part |
| 8 | `PLAY-CUES` | Depth and distance can be read | "The domino effect" took six Runs and a look at the answer |
| 9 | `PLAY-PREPARED` | "Saved for later" with three connections in place of seven | It is the last playable lesson; fewer players meet it |
| 10 | `PLAY-FOCUS` | One way through the page with `Tab` | Nobody with a mouse is stopped by it |

The coordinator set this order on 26 December 2026; `PLAY-KEEP` and `PLAY-NEXT` came in on 30 December, `PLAY-PARTS` on 31 December. Since 1 January 2027 both parts of `PLAY-STRANDS` come before `PLAY-CONTRAST`; the order that counts stands in [Player Experience](../../docs/design/player-experience.md#delivery).

**The second playtest.** The tool bar (`c310faeb`, live in `8b58acd9`) was played with mouse and keyboard as by a new player. All kinds of strand can be laid, removed and undone. Where he hesitated goes here:

| What was seen | Slice |
| :--- | :--- |
| 1. The Rope tool on an empty bench does not say that nothing there takes a rope | `PLAY-WORDS` 10 |
| 2. A click on the empty bench drops the strand without a word | `PLAY-WORDS` 11 |
| 3. A laid strand cannot be clicked and has no length to set | `PLAY-STRANDS`, `PLAY-LENGTHS`, as planned |
| 4. A Weight with its rope still lights up as a start; the refusal does not say which end | `PLAY-WORDS` 9 and 13 |
| 5. At a Pulley the strand leaves the hand, and nothing says that an end is missing | `PLAY-WORDS` 12; whole in `PLAY-STRANDS` |
| 6. Two identical rows "Disconnect rope" | `PLAY-WORDS` 14; the rows go in `PLAY-STRANDS` |
| 7. The status line does not change when a part is chosen | `PLAY-WORDS` 4 |
| 8. Save and Load are pictures without words | `PLAY-WORDS` 15 |
| 9. The Delay asks which point, though only one can begin | `PLAY-WORDS` 9 |
| 10. "Wait for it" shows a Power button that it does not need | `PLAY-WORDS` 16 |
| 11. A reload empties the bench | `PLAY-KEEP` |
| 12. The rope goes straight to the top of the Pulley | `PLAY-STRANDS`, stage 5 |

Ropes over pulleys that shrink, and moving a roped pulley, are in repair elsewhere and are not planned here.

**The third playtest.** On 30 December 2026 somebody who knew neither the game nor its answers played the first three lessons on the page of `PLAY-WORDS` (`1c6e0a04`). He solved them in 2, 1 and 2 Runs from the page's words alone, without opening a hint. The implementer's own check of the same page adds the points marked "own check".

| What was seen | Slice |
| :--- | :--- |
| 1. The ball lies on the basket's rim, and the page says only "Back to building restores the starting arrangement." | `PLAY-NEXT` 1 |
| 2. After "SOLVED!" nothing leads on, the list does not show what is solved, and it does not open during a Run | `PLAY-NEXT` 2 and 3 |
| 3. Under "SOLVED!" the same sentence sounds as if the solution were lost (own check) | `PLAY-NEXT` 2 |
| 4. Nothing says what the dashed outlines of a part are | `PLAY-NEXT` 4 |
| 5. "First principles" does not say that a ramp can be tilted and lifted | `PLAY-NEXT` 5. How far and how high is `PLAY-POSE` |
| 6. The first screen is the Free workshop and does not say that there are lessons | `PLAY-KEEP` opens the first lesson; `PLAY-NEXT` 3 names the lessons as lessons |
| 7. Rings and arrows do not say what they turn or move | `PLAY-NEXT` 6 |
| 8. Settings pushes Move, Turn, Resize and Remove away under the pointer | `PLAY-NEXT` 7 |
| 9. A part of the puzzle "stays as it is", yet offers Settings (own check) | `PLAY-NEXT` 8 |
| 10. Once another sentence has replaced "Paused.", only the stopped clock shows the pause (own check) | `PLAY-NEXT` 9 |
| 11. "Precise" stands near the middle of the difficulty slider (own check) | `PLAY-NEXT` 10 |
| 12. "Nothing on the bench fits here yet." does not say that the motor already has power (own check) | `PLAY-CONNECT-3` |
| 13. Another lesson and back: the machine is gone without a warning, and Undo is grey | `PLAY-KEEP` |
| 14. "The domino effect" speaks of one metre, and the bench has no scale | `PLAY-CUES` 2 and 3 |
| 15. It does not say that the ball must clip the edge of the first domino | `PLAY-CUES` 4 |

The slices of this contract need nothing of each other, except that `PLAY-NEXT` keeps its marks where `PLAY-KEEP` keeps the machines, that `PLAY-CUES` uses what `PLAY-CONTRAST` measured, and that `PLAY-PREPARED` changes one hint of `PLAY-WORDS` and uses its finding. Each merges main once.

**What the tool bar already brings.** Read on 26 December 2026 before it was published; the parts about strands, the status line, the Menu and saving were read again in `8b58acd9`. It is not repeated here: the status line names every button under the pointer or with the keyboard and says what it does or why it is off; it shows every text whole, on two lines where it must; every lesson opens in the angled view; a late answer to Pause says whether the machine stands or runs. Whoever starts a slice reads the published tool bar again first.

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
4. **`BuildStatus` alone says what can be done now.** After a part is chosen the line still says "Choose a part to place it …" today; then it says "Drag the part to slide it, or choose Move or Turn.", and for a fixed part "This part belongs to the puzzle and stays as it is." Choosing a part, putting one down, `Escape`, going back to building, a change of tool and the end of a drag use it. News of a Run, of a drag under way, and a refusal keep their own sentences.
5. **After an Undo the part in hand keeps its name** above the button that puts it away.
6. **One name for one thing.** The part "Receiver" is called "Basket", as four lessons already call it. "Impact Lever" becomes "Impact lever", "Passive impact scoop" becomes "Ball scoop", "Set/Reset latch" becomes "Latch", and "Capture cradle", which came to the list after this contract, becomes "Ball cradle". These are display names in the packages; the identities stay.
7. **The names of points and settings stay where PLAY-CONNECT-1a put them:** declared by each package. Nothing gets a second list of names.
8. **First of all, "Saved for later" is tried without its own part.** Before any text is changed, a native test plays the lesson with its stored solution less the Hold timer, and one wire from battery to motor. What happens is written into this contract, under [PLAY-PREPARED](#play-prepared): the date, the commit, won or not, and when the ball arrived. A lesson that can be solved without its own part teaches nothing. This slice only finds out and records; the repair is in `PLAY-PREPARED`, with the test that keeps it.

### Laying strands without guessing

From the playtest of `c310faeb`. It is the second commit of the slice, after the texts, in the same publication.

9. **Only a point that can begin a strand looks like one.** A point can begin when at least one point of another part on the bench fits it, asked of the one rule (`ConnectionAdmission`). The others are faint. It is judged a portion at a time, as with a strand in hand, and stops at the first point that fits; until then the mark stays plain.
   - A press on a part with several points counts only those that can begin. After switch to Delay, a press on the Delay takes "Signal out" at once. "Delay has more than one point. Choose one." comes only when two can begin.
   - A press where nothing can begin says why at the pointer. If the point is full, its own sentence, whatever else is on the bench: "Weight already has a rope.", "This part already gets power.", "Something already turns this part." If everything that would fit is connected to it: "These are already connected." If a signal wire from it could only close a loop that never settles: "This wire would make a loop that never stops switching. Connect it to another part." Otherwise: "Nothing on the bench fits here yet."
10. **A tool with nothing to do says so.** When no point on the bench can begin, the line says one of two things in place of "choose where it starts". With no strand of the kind yet: "Nothing here can be joined by a rope yet. Put down Weight first." With some: "Every rope that fits here is laid." The other kinds read "a power wire", "a signal wire", "a belt", from the table of kinds. The part named is the first of the list that fits a free point already on the bench. Where none does, both are needed: "Put down Weight and Pulley first." names the first two different ones of the list that fit together. Parts are judged with the settings that they are put down with. If the list has none, the second sentence of the first text is left out. A part of which none is left is not named. In the front view: "Nothing at this depth can be joined by a rope yet. …" and "Every rope that fits at this depth is laid."
11. **Putting a strand away is said:** "The rope is put away. Choose where a new one starts." This is the same for a press on the empty bench and for `Escape`. A press on the empty bench with nothing in hand changes nothing and keeps the line.
12. **At a pulley the rope stays in hand.** When a rope has been tied to a guide that has a free side, it goes on from there: "The rope runs over Pulley. Choose where it goes on. Escape leaves the end loose." It goes on over any number of guides.
    - **What ends it:** a part that holds the end, such as a Weight ("Connected: Pulley to Weight."); `Escape` or a press on the empty bench ("The rope ends loose at Pulley. Click Pulley to go on."); another tool, a part from the list, Undo, Save or Run.
    - If the player has begun something else before the answer comes, nothing is put into his hand.
    - A rope that began at a pulley and has reached a Weight is out of the hand, and the line adds: "The other end is still loose at Pulley." A rope that lies loose at two pulleys says "Both ends are still loose." when it leaves the hand.
    - It asks the declared role of the socket (`RopeAttachmentRole.Guide`), no part. Each leg is still its own step of Undo. [PLAY-STRANDS](spec-play-strands.md) replaces this by a rope that is one change and one step.
13. **A rope that is refused says where.** "A rope is already tied here." becomes "Weight already has a rope.", and at a guide "Pulley already has a rope running over it." The part is the one at the end that the refusal names (`ConnectionRefusal.Fault`). The other causes get their names in `PLAY-CONNECT-3`.
14. **The rows of a part's panel say what they take away:** "Remove rope to Weight", "Remove power from Battery". While the pointer or the keyboard is on such a row, that strand keeps its strength and the others fade, so that two ropes to two Weights can be told apart. `PLAY-STRANDS` takes the rows away.
15. **Save and Load carry their words** beside their pictures, as Undo and Reset do, and so does every button of the Menu that has only a picture there today.
16. **A lesson shows a tool only for two sockets of different parts.** "Wait for it" shows Power because the switch can also switch power, and its own way out fits its own way in. The rule in `LessonTools` leaves such a pair out. The connection itself stays allowed in the engine.

**Draws again:** a mark when its judgement comes, by the row that marks have now; the faded strands when a row of the panel is pointed at. Rows: "a point that cannot begin turns faint", "a row of the panel shows its strand".

### The lessons

| Lesson | Task | Hint |
| :--- | :--- | :--- |
| First principles | Place the two ramps so that the ball rolls into the basket. | Put the first ramp under the ball and tilt it a little towards the basket. Let the second one carry on where the first one ends. |
| Wait for it | Light the lamp one second after the ball hits the switch. | Place the Delay. Take the Signal tool. Connect the switch to the Delay, then the Delay to the lamp. |
| The domino effect | Make the last domino fall and light the lamp. | Stand four dominoes in a row between the ball and the last domino, one metre from middle to middle. Connect the last domino to the lamp with the Signal tool. |
| A little sidekick | Kick the ball back up the slope and into the basket. | The ball rolls down the slope. Stand the bumper at its foot. |
| Bounce into depth | Kick the ball up the slope into the basket at the back. | You see the slope from its side. Stand the bumper at its lower end. |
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
| "Cut queued. It takes effect on the next physical step." | "The rope is cut in a moment." While the machine is paused nothing happens until it goes on, so then: "The rope is cut when the machine goes on." A changed supply or speed says the same: "Supply changes when the machine goes on." |
| "WAITING FOR WORKER" / "Reliable response exceeded 50 ms; …" | Nothing. After a second without an answer the existing "The last change is still being checked." |
| "CHECKING PLACEMENT", "OPERATION TIMED OUT", "SIMULATION STOPPED" | "ONE MOMENT", "THIS TAKES LONGER", "THE MACHINE STOPPED" |
| "Construction saved in this browser." | "Saved in this browser." |
| "Load acknowledgement is incomplete; recover the session." | "It is not clear whether the save was loaded. Reload the page." |
| "Construction stored. Session acknowledgement is incomplete; do not retry automatically." / "… is indeterminate: …" | "Saved in this browser." The missing answer goes to the log only. |
| "The session cannot acknowledge another save." | "This machine cannot be saved any more." (Its counter of saves is used up; no save is under way.) |
| "No construction has been saved in this browser." | "Nothing is saved in this browser yet." |
| "This save uses different simulation settings." | "This save comes from another version of the game and cannot be opened." |
| "Construction loaded. Ready to run." | "Loaded." |
| "Construction loaded; scene restoration is incomplete." / "Construction loaded; presentation could not finish." | "Loaded, but not everything can be shown. Reload the page." |
| "Free Workshop keeps the capture region's settings unchanged." | Goes, by point 3. |
| The text of an exception after a refused edit | One sentence for each kind of refusal: "The lesson does not allow this, so nothing changed.", "This lesson does not use this part.", "There are no more of these parts to place.", "This game does not have this part.", and one for each other value. No message of an exception is passed on. |
| The text of an exception after a refused Load | Words about the save, never those of an edit: "This save does not fit this lesson any more.", "This save uses a part that this game does not have.", "This save connects parts in a way that this game does not allow.", for a setting its name and limits, otherwise "This save is damaged and cannot be opened." "Your machine stays as it is." follows, once. |
| "Undone: …" after a later slide, turn or removal | What can be done now (point 4). "The rope was too short for this and is longer now." stands before it. |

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
- **W8** The Rope tool on an empty bench names two parts of the list that a rope can join; on a bench with one Weight it names one that fits the Weight. Once what it names is put down, a strand can begin, for each tool and each part alone on the bench. Control: with Weight and Pulley there both points can begin, and the line asks where the rope starts.
- **W9** A Weight with its rope is faint as a start and says "Weight already has a rope." A free Weight beside it is not faint. "Wait for it": after switch to Delay, one press on the Delay takes "Signal out" in hand. Control: a part with two points that can begin still asks.
- **W10** A strand put away by a press on the bench and by `Escape` says so, for each kind. Control: with nothing in hand the line stays.
- **W11** Weight, Pulley, Pulley, Weight: four clicks, three legs, the rope is complete and nothing is in hand. `Escape` at the second Pulley leaves two legs and says where the end is loose; a click on that Pulley goes on. Control: a wire to a lamp leaves the hand at once. A tool changed before the answer comes stays as the player chose it.
- **W12** The Pulley's panel shows two rows with two different names, and pointing at each leaves that strand alone at its strength. Save and Load show their words.
- **W13** "Wait for it" shows Signal alone. Every playable lesson shows the tools that its stored solution uses. Control: "Wind, then release" shows Power, Signal and Belt.

## PLAY-KEEP

### Why before contrast

A reload empties the bench without a word. So does another lesson in the picker. A pale wire makes a player look twice; this takes his evening's work, and he learns it only afterwards. The owner builds machines of over a hundred parts in the Free workshop. The slice is small, because the save's bytes and their check exist. `PLAY-WORDS` still goes first: it is ready to build, and every player meets it in the first minute.

### What changes

[The machine is kept](../../docs/design/player-experience.md#kept) says what the player gets, with the exact words. It replaces the shape with one save and one kept machine for each level, which this slice had first (owner, 31 December 2026: more than one save, and no thought for older ones).

**In the code.** The browser's store is a list of entries. Each has a place, a time, the bytes of a save and a number that the store gives it: the player's own saves, the machines kept of a `PuzzleId`, and the name of the level that was open last. An entry is never changed. The page writes the next state of a machine as a new entry and takes the one that it wrote before away in the same step, so two tabs cannot write over each other, and the highest number is the newest. The store itself drops kept machines beyond the twenty newest of a level. `MachineKeeper` knows which entry the bench writes to and what is not written yet. The call that keeps stands where every accepted machine passes, `SubmitConstructionAsync`. A Load and "Start again" exchange the machine through one method, whose Undo gives the bench its former entry back. No part and no lesson is named.

**Settled while building:**

- The times begin when the rest of the start is ready, and in the picker when the level is chosen; before that the busy page could not have taken an answer. At the start the name of the last level and its machine share one wait of ten seconds. Where the name does not come, the first lesson opens, and the name stays stored for the next reload.
- A refused write holds up no other, of its own level either. It is tried again at the next change. If an older machine of a level could be written only after the newest one, the newest one is written once more, so that a reload brings it.
- "Your last machine here is back." is said instead of "Your machine is as you left it." The machine may be one that another tab made, and this sentence is true for both.
- A kept machine that equals the level at first opens with the task, as an untouched level does. The difficulty is a choice and no change; "Start again" keeps it. Undo names the button that exchanged the whole machine: "Undone: Start again." or "Undone: Load."
- The words for a lost connection end with "Your machine is kept.", or with the sentence of a machine that the browser does not keep.
- A lesson or a difficulty that the simulation refuses has its own words, not those of a placed part.
- A browser that does not carry out a "Delete" is told of: "The browser did not delete this."
- Where a browser blocks site data, the page cannot start its workers, and the loading screen says so: "The game needs site data, and this browser blocks it. Allow site data for this page, then reload."
- The page writes a fault to the browser's console without the .NET stack frame of the caller. The published build has no such frame, so `GD.PushError` threw there, and a browser whose storage refuses never got past "Starting the workshop".
- **Engine-affecting, for review at the engine tier: the start of the Animation worker.** The page asks the worker directly to show or hide something, and the machine that this is about reaches the worker by another route. Nothing orders the two, so the request could come first; it was refused, and the page waited for ever. This happened in about a third of the reloads with a kept machine, and could happen at the next level and at Run. Now the worker holds one request that names a later machine than the installed one, and answers it when that machine is installed; if that machine is taken back, the page gets the answer "Rejected" and goes on. A request for an older machine is refused as before. The rule knows no element, and the wire format, the solver, collision and the order of the substeps stay as they are.
- Small words that came with the slice: a repeated fall is counted ([the status line](../../docs/design/visual-and-ux-design.md)); the Fan runs on "Power" or "Belt"; the Balloon's point is "Rope"; and "Bounce lost", "Reach", "Turning force", "Catch reach", "Pull reach" and "Speed in wind" replace Damping, Stroke, Torque, the two margins and Speed per force.

**Draws again:** the parts of another machine, as after Load. No row is added.

### Acceptance

- **M1** Build a machine with parts, all four kinds of strand, a turned part and a setting; reload: the machine is equal to the one before, the same level is open, the line says so, and Run gives the same outcome. Control: a fresh browser opens the first lesson with its task.
- **M2** Level A changed, level B changed, back to A: A's machine stands there as it was left, and the line says so. After a reload too each has its own machine.
- **M3** "Start again" gives the level as it was at first; one Undo brings the machine back; a reload after either shows what stood there last. It is off on an untouched level.
- **M4** Ten changes made while the first write is slow end with the tenth kept, and none of them waited for a write.
- **M5** A store that refuses everything, one that refuses or never gives this machine, one that holds a machine that this game cannot read, and a device without room for it: the level opens with its sentence, building and Run work, and what is built is there after a reload. The older machine still stands under "Kept by the game". A machine that comes after some seconds is waited for. Controls: after a write that works, the next failure is said again; one level that cannot be fetched costs no other its machine.
- **M6** A reload during a Run opens the machine as it was built.
- **M7** Chrome on the live site: M1, M3 and the list of saves in the Free workshop, and once with the machine of 131 parts. The time from opening the page to the first possible press, each version four times in turns, was measured on 31 December 2026 and accepted by the coordinator: a first visit 5,133 to 5,397 ms, before 5,120 to 5,388; a reload 1,873 to 2,075 ms (median 1,986), before 1,871 to 2,021 (median 1,953).
- **M8** Two tabs with the same level: neither writes over the other's machine. The level opens with the one that was changed last, and the other stands under "Kept by the game".
- **M9** Two saves of one level both stand in the list, newest first, with level, time and number of parts. A press on the older one brings it, also into another level, and one Undo leads back to the machine and the level from before. The same save twice, and an empty bench, are answered and not stored.
- **M10** "Delete" takes one save away after the second press on the same place, and no other. The second half of a double-click, a press elsewhere, another key and `Escape` delete nothing. Saves that cannot be read are counted in one line and go together.
- **M11** The browser's answers to Save: stored, refused, silent for ten seconds. Of two Saves the newer one's answer stands last, and after a change or in another level the words say which machine they mean. A list that does not come says so. A lesson changed while the browser does not answer, and left at once, is told of in the Free workshop by its name, once, and not over a refusal that has just come.
- **M12** After an Undo of "Start again", of a Load or of a change made at another difficulty, the slider and its word show the machine's difficulty, and the one from before the Undo can be chosen again.
- **M13** At random, with two tabs, refusals, missing answers, Loads, "Start again", Undos and reloads: every save stands in the list until it is deleted; every machine that was changed on a bench is in a save or a kept place, within the twenty; and the newest kept one of a tab is there after a reload.
- **M14** The list on the smallest page: every row can be read whole and reached with mouse and keyboard.

## PLAY-PARTS

### Why before the reasons of a Run

The live playtest of the second element batch, of 31 December 2026, met parts that a new player cannot know. Each part declares what it does, and the page showed none of it. The Flipper has two power sockets, and every sentence about a wire was the same for both.

### What changes

1. **Every part says what it does.** While the mouse rests on a row of the parts list, or the keyboard has it, the status line says "Battery: Gives power through a power wire. ..."; a grey row says first why it is grey. The panel of a chosen part, placed or fixed and also in a Run, has the same words under its name. Nothing floats and nothing has to be closed. The words are the part's own `Description`, rewritten for all parts: what it does when something happens to it, what it needs, and what surprises. A description is plain, consists of whole sentences and fits the two lines of the status line in the smallest window.
2. **A connection names its socket.** Where a part declares more than one socket of the same kind and direction, the sentences and the rows of the panel name the one that was taken, at each end by itself: "Connected: Battery to Flipper, Strike.", "Disconnected: Battery from Flipper, Strike.", "Undone: Battery connected to Flipper, Strike." In a panel the socket of its own part stands behind in brackets: "Remove power from Battery (Strike)". A part with one such socket keeps the short sentence.
3. **The point that a click takes stands out before the click.** Under the pointer its mark gets a wider ring than the others that fit, and where the names of the part are shown, its name lights up.
4. **The names of points never cover each other or a mark.** A name stands beside its mark, away from the part, or as near as there is room all round. One that has to stand off, or that stands near another mark, has a thin line to its own.
5. **With nothing on the bench each tool names a giver and a taker that show something at once.** Of all pairs that fit, the page takes the one whose taker moves, lights up or hangs by itself, then the one whose giver has energy of its own, then the one that needs the fewest further connections, then the first of the list. With something on the bench the one part that it names is chosen in the same way. All of it is read from the declarations.

**In the code.** `SocketWords` is the one place that names an end of a connection. `LessonTools` ranks the pairs. `SocketMarks.Names` finds the places and the lines. No part is named in any of them.

**Draws again:** the status line and the panel by their text; the marks when another one is under the pointer, as before.

### Acceptance

- **P1** Each row says the whole description at 1440 × 900, 1366 × 650 and 1280 × 720, over no control, by mouse and by keyboard; a grey row says why first, in a Run and when a lesson has no more of the part.
- **P2** The panel says it for a placed and for a fixed part, also in a Run, and not when no part is chosen. The words are whole in the panel at 1366 × 650 for every part and take at most half of it.
- **P3** Every description is plain by the rule of `PLAY-WORDS`, consists of whole sentences and speaks of no socket that the part does not have.
- **P4** Battery to Flipper at Strike and at Power in, and a Linear pusher's output to the Flipper: connected, both panels, taken off and undone. Control: Battery to Electric motor keeps the short sentences.
- **P5** Between two free sockets the one that the click then takes has the wider ring and its name; with the names shown, its name is lit. The same on the body of a part where one socket fits; where several fit, none stands out.
- **P6** On an empty bench each tool names a pair by the rule of 5, and once both are put down the tool has something to do.
- **P7** The names of every part with several points of a kind, from 25 angles and at the edge of the page: whole, clear of each other and of every mark, and each beside its own mark or with a line to it. Away from the edge no line runs under another name. While the view turns, a name stays on its side of the mark as long as there is room.
- **P8** Chrome in the angled view with a player's controls: rows under the mouse (no key reaches them before `PLAY-FOCUS`), panels, both sockets of the Flipper, one wire taken off, the names of the Reload shuttle and the Linear pusher, the empty bench with each tool.

## PLAY-NEXT

### Two parts

The slice is delivered in two parts (1 January 2027). **Part A is what stops a player:** items 1, 2, 3, 7, 9 and 10 below and items 23 to 29, with rows N1, N2, N3, N7, N9, N10, N11 and N18 to N24. Its rules stand in [player experience](../../docs/design/player-experience.md#lessons), which counts where the words differ. **Part B is a slice of its own, not begun:** items 4, 5, 6, 8, 11 to 13 and 15 to 22, with rows N4, N5, N6, N8, N12 and N15 to N17, and the small points from the live playtests of element batches 2, 4 and 5, each of which gets its row when part B starts:

- The cams speak of turns a second, the motor's panel of rad/s. One unit in both places.
- With only a Rack drive on the bench a motor's belt is refused with "Nothing on the bench fits here yet." while the Rack drive stays lit. It needs the sentence about two that give.
- A Docking lift with only Power in or only Up joined stands still in a Run, and nothing says why.
- After Load a big machine is drawn about 13 pixels lower. Find out whether the camera or the page's layout moves.
- Docking lift: "Give the lift its own Battery for heavy balls." Ball blaster: "By default it holds enough for several shots."
- "Saved, without what you changed since." does not fit after Load or "Start again".
- The Tennis ball's Radius reads 0.063 and its limit is 0.0625. A Pool cue at full stretch looks as if it touched a ball that it does not reach.

### What changes

1. **A Run that did not solve the lesson says so and why.** When everything has come to rest and [nothing more can happen](spec-lesson-verdict.md#rules), or when the Run is over, the line says what is missing, for example "Not solved yet: Basketball lies on Basket, not in it. Press Back to building to change the machine." The reason comes from the declared goal and from what the Run showed, with the titles of the parts. One function has a row for every value of `WorkshopGoalKind`:

   | Goal | Reasons |
   | :--- | :--- |
   | `Captured` | The body lies on the target and not in it; it lies on another part, or on the bench; it came to rest before it reached the target, for example a tied balloon; it fell off the bench; it was still moving when the Run ended |
   | `ActivatedAfter` | The source never came on; the source came on and the target did not; the target came on too early, with both times, or at the same moment |
   | `IntegrityBroken` | The part is still whole |

   No lesson has a rule or a sentence of its own. While something still moves, the line stays as it is now. The Free workshop has no goal and gets no such sentence.

   Where several parts share the title of the goal's part, the line says "the marked Domino", and that part has its name beside it in a lit box, and the ring of a chosen part, for as long as the line stands:

   ```mermaid
   stateDiagram-v2
       [*] --> Chosen
       Chosen: No name box. The ring is on the part that the player chose
       state "The line calls a part marked" as Marked {
           [*] --> Seen
           Seen: Name box beside the part, and the ring
           Away: No box, because the page does not show the part
           Seen --> Seen: the view, the page or the part moves, and the box goes with it
           Seen --> Away: the part leaves the page or goes behind a panel
           Away --> Seen: the part is in sight again
       }
       Chosen --> Marked: the line gives a reason with a marked part
       Marked --> Chosen: the line says something else, as at Pause or when the goal is reached
       Marked --> Chosen: Back to building
   ```
2. **A solved lesson leads on.** With "SOLVED!" comes a button "Next lesson" beside it. It opens the next lesson of the list in one press, also out of the Run. The line says: "Solved. Go on to the next lesson, or press Back to building; your machine is still there." After the last lesson there is no button, and the line says that it was the last.
3. **The list shows the way.** Lessons have their number, "1. First principles", also in the closed picker. The Free workshop stands apart from them at the end, not between the first two. A solved lesson has a tick, which the browser keeps beside the machines of `PLAY-KEEP`. The list opens during a Run too, and choosing a lesson there ends the Run first.
4. **The dashed outlines are explained once,** when the first part is put down in this browser: "The dashed outlines show where the part stands: below, behind and beside it." The next sentence replaces it.
5. **"First principles" says what a ramp can do.** Its task gets a second sentence: "Turn tilts a ramp, Move lifts it."
6. **Rings and arrows say what they do** on the line while the pointer is on them: "Drag to tilt the part to the left or right.", "Drag to lift or lower the part." One table has a row for every handle of Move, Turn and Resize.
7. **Settings opens below Move, Turn, Resize and Remove.** These four do not move when it opens or closes.
8. **A part of the puzzle shows its values without promising a change.** Its settings are named "Values", cannot be changed ([rule 10.7](../../docs/design/player-experience.md#numbers)), and the line says "This part belongs to the puzzle. You can look at its values."
9. **A pause can be seen as long as it lasts:** "Paused" stands beside the clock, whatever the line says and with the Menu closed.
10. **"Forgiving" and "Precise" stand at the two ends** of the difficulty slider.

**From the live playtest of the plain words (31 December 2026), worst first:**

11. **A refused connection names the tool.** In place of "This part takes something else." the line says what the part takes and which tool brings it, for example "AND gate takes power. Choose Power at the top." The gates need Power although they stand beside Delay and Latch, which use Signal.
12. **Two ends of the same kind say what to do.** "Both of these give, or both take. One has to do the other." gets the next step: press the other point, or another part.
13. **The hint of "The domino effect" can be followed.** Nothing on the page shows a metre, so "one metre from middle to middle" goes. The hint says that the ball falls straight down and must catch the top of the first domino; a domino moved 0.2 m under the ball solved it. This is the same place as `PLAY-CUES` 3 and 4; whichever slice comes first does it.
14. Done in `PLAY-PARTS` 5: on an empty bench each tool names two parts that work together.
15. **Fine rotate explains itself.** Tip, Turn and Tilt each have their own words; a step reads "5 degrees further" and not "on by 5 degrees", which sounds like switching on; "Layer" and "depth in use" are explained or replaced; "1 parts" is "1 part". Its buttons are reached without scrolling, and Move and Turn stay in sight while the line names them.
16. **Settings have names that a player can choose by.** Still to do: Stiffness, Tension, Winding per turn, Lift, Air drag, Shot energy, Charging power, Capacity, and "Charge at start (0 to 1)", which becomes a share in percent. The Battery's "Supply: Enabled" and the Fan's "Switch: On" get one wording. Damping, Stroke, Torque and the Fan's "Runs on" were done in `PLAY-KEEP`.
17. **Sockets say what they do:** a gate's First, Second and Power in; Set, Reset and Turning out. That "Connected" and the rows of the panel name the socket is done in `PLAY-PARTS` 2.
18. **A refusal beside the pointer stays readable** at the left edge, where it now slides under the parts list. Seen with a Battery in hand at about (-8.6, 2.4): "The part would stick out over the edge of the bench here." is partly covered there; at the bottom edge it is whole.
19. **The two turning rings can be told apart where they overlap.** The ring that lights up is the one that a press takes.
20. **A part that leaves the top of the picture is named** as a fallen one is. The Balloon now goes without a word.
21. **Everything on the page explains itself when the pointer rests on it:** also the lesson chooser, Atmosphere, Difficulty and the depth box. The rows of parts do since `PLAY-PARTS`.
22. **Milder words:** Atmosphere "Standard" and "Vacuum", Hold timer, Linear pusher, Clutch, and the sign for "without end", each with a word or an explanation that needs no schooling.

**From the attempt to break the live game (1 January 2027), worst first. All of it is in part A:**

23. **Goal and Menu never lie over the tools,** also on a page of 853 or 720 units, which is a laptop's page at 150 and 200 % zoom. The words of the tools give way, then the width of the level list.
24. **A number field names its limits.** "abc", an empty field and "-" get the limits in words; a number beyond a limit takes the limit and says so, or changes nothing and names the limits, as the setting declares; the depth shows its range.
25. **"Fine rotate" opens in sight:** the Menu scrolls until its button stands at the top.
26. **Undo says why it ends** after 40 changes.
27. **The keys that only build say during a Run what to press first.** The level list works there (item 3).
28. **The camera's keys cannot push the bench off the page.**
29. **A shortcut writes no letter into a number,** and **a part that stands on something stays standing on it when its size changes.** It is a rule of the page: the engine is unchanged.

**Draws again:** the line and the word beside the clock by their text, the button with "SOLVED!", the list when it opens. No row is added for the bench.

### Acceptance

- **N1** A Run that comes to rest unsolved names the reason: the ball on the rim, on the bench and off it; a lamp that never came on, one that came on too early and one at the same moment; a balloon still whole. Where parts share a title, the goal's part alone is marked, with its name in a lit box clear of the part and the panels at every page size and in every view, until the line changes or the player goes back to building. Controls: a solved Run, one in which something still moves, and the Free workshop have no such sentence. A new kind of goal without its row fails a test.
- **N2** After "SOLVED!" one press opens the next lesson with its task; after the last lesson no button is offered; Back to building shows the machine that solved it.
- **N3** The list has numbered lessons, a tick at each solved one, also after a reload, and none at the others. During a Run it opens, and the chosen lesson is ready to build.
- **N4** The first part put down in a fresh browser brings the sentence about the outlines; the second part and a reload do not bring it again.
- **N5** "First principles" opens with a task that says how a ramp is tilted and how it is lifted.
- **N6** With the pointer on each ring and arrow the line says what a drag does, and the drag does that.
- **N7** A press on Settings and a second press at the place of Remove, Move, Turn or Resize meets the button that stood there before.
- **N8** A part of the puzzle shows its values, none can be changed, and no sentence on the page says otherwise.
- **N9** Paused, Menu closed, a part chosen: "Paused" is still seen. It goes with Resume.
- **N10** "Precise" ends at the right end of the slider, "Forgiving" begins at its left end.
- **N11** Chrome: someone who has not seen the game goes from opening the page through three lessons without being told where the next one is.
- **N12** A connection refused because of its kind names what the part takes and the tool for it, one row for each kind of strand; the tool that it names then connects the part. Two giving and two taking ends each name the next step.
- **N13** Done in `PLAY-PARTS` (P6).
- **N14** Done in `PLAY-PARTS` (P4).
- **N15** Near the left edge a refusal is wholly beside the parts list. Where two rings overlap, the lit one turns the part.
- **N16** A Balloon that leaves the top of the picture is named on the line; one that stays in it is not.
- **N17** Fine rotate, the names of settings and the explanations of items 21 and 22 are read in Chrome by someone who does not know the game; Fine rotate is used at 1440 by 900 without scrolling.
- **N18** At 853 and 720 units every tool, Goal, Menu and the picker are clear of each other and on the page, and each click takes what it points at. Control: at 1440 the tools have their words and key numbers.
- **N19** Text that is no number names the limits and changes nothing; a number beyond each limit takes it and the line says which, or is refused with the limits, as the setting declares; a number within them says nothing of limits, and takes what the line said of them away, also when it is the number that the row had. So do a change of the number by anything else and the going of its row. What was added to these words about presses that waited goes with them, and none of them stand on the bench. Control: newer words of something else stay. The same for every number: the settings, the numbers of a Run and the depth. A double click marks the whole number, and an answer that changes a marked number leaves the new one marked, so what is typed takes its place. A number that is only marked stays as it is.

  What was wrong until 2 January 2027: a double click marked only the digits on one side of the point, and an answer that came after the clicks took the mark away. 2.5 typed over 2.5 then gave "2.2.5" or "2.52.5", which is no number, and the line named the limits for the right number. The browser counts quick clicks across two numbers as a double click, so a quick typist met it with three clicks too.

  One rule for a number field: as long as it shows the ring, the keys that write belong to it. Digits, Backspace and Delete never take a tool or remove a part then. Until 2 January 2027 the field kept its ring after Enter and after Escape but heard no key: Backspace removed the chosen part without a word, and a digit took a tool.

  ```mermaid
  stateDiagram-v2
      [*] --> Idle
      Idle: No ring. The keys belong to the page
      Caret: Ring. The caret stands in the number, nothing is marked
      Marked: Ring. The whole number is marked
      Typing: Ring. What the player has typed or emptied so far
      Given: The typing ends and the number goes to the machine
      Refused: It is no number, or the machine refuses it. The number that holds is back, and the line names the limits
      Idle --> Caret: a click
      Idle --> Marked: a double click at its lift, Tab or Shift+Tab
      Caret --> Marked: a double click
      Marked --> Caret: a single click
      Caret --> Typing: a digit, Backspace or Delete where the caret stands
      Marked --> Typing: a digit takes the number's place, Backspace or Delete empties the field
      Marked --> Marked: Enter, or an answer changes the number
      Caret --> Marked: Enter
      Typing --> Typing: a digit, Backspace, Delete or an answer
      Typing --> Given: Enter, Tab, Space or a press elsewhere
      Typing --> Idle: Escape. The number that holds is back, and the line says that the typed one is not taken
      Typing --> Marked: Undo. The same, and the field stays active
      Typing --> Given: Page Up or Page Down, and then the page does what the key says
      Marked --> Marked: Undo, Page Up or Page Down. The page does it, or says why not
      Caret --> Marked: the same
      Given --> Marked: after Enter, Page Up or Page Down
      Given --> Idle: after Tab, which marks the next number, after a press elsewhere, and after Space, which runs the machine
      Given --> Refused
      Refused --> Marked: after Enter, Space, Page Up or Page Down, and the last three do nothing more
      Refused --> Idle: after Tab or a press elsewhere
      Caret --> Idle: Escape, Tab or a press elsewhere, and nothing is sent
      Marked --> Idle: Escape, Tab or a press elsewhere, and nothing is sent
  ```

  Space writes nothing and is Run, as everywhere. In a Run it goes back to building, which drops an open number. Escape takes one step: it leaves the field, and the next Escape does what it does without a field.

  Undo, Redo, Page Up and Page Down never belong to the field. Until 2 January 2027 the field swallowed them: after Enter, Ctrl+Z did not take the number back and nothing said so. A field that is switched off, in a Run or for a part that the lesson has fixed, gives up the keyboard and does not take it at a click, so the page keeps its keys.

  A click on a part while a number is being typed gives the number and chooses the part. Only a drag can't begin while the machine still works on the number, and the line says so once the pointer really drags. Until 2 January 2027 it said so at the click too.

  A click on the bench during a Run ends the typing before it chooses anything, whether it meets a part, a strand or nothing. Until 2 January 2027 it chose first, and the typed number was lost without a word.

  ```mermaid
  stateDiagram-v2
      [*] --> TypingInARun
      TypingInARun: The number of the chosen part is being typed
      TypingInARun --> Asked: a click on the bench, and the number can be taken
      TypingInARun --> Refused: a click on the bench, and it cannot
      Asked: The machine is asked for the number, then the click chooses
      Refused: The part stays chosen, its number is the old one, the line names the limits
      Refused --> Chosen: the next click
      Asked --> Chosen
  ```

  **The sentences on the status line.** The line knows of each sentence what it is, and which one it is. That alone decides who may replace whom; no words are compared.

  | Kind | Sentences | What a change or the machine has done, said late |
  |---|---|---|
  | Told | what can be done next, "Pausing." and what else is on its way, an answer, a typed number that was dropped, news such as a solved lesson | replaces it |
  | Where a strand starts | "Rope: choose where it starts.", or what to put down first | replaces it; until then it follows what is found out about the points, also after a wait |
  | Waiting | "This takes longer than usual.", "The last change is still being checked." | replaces it, but if it covers a sentence that the next two rows leave standing, that one comes back instead |
  | Chosen strand | the words of the strand that is chosen | leaves it if the strand was chosen after the press |
  | Not done | a refusal, the limits of a number, what waited and is not done | leaves it if it was said after the press |

  "The press" is the last one that asked the machine for something. For Run it is the press itself, not the later moment at which its turn comes. Who says a sentence decides how it is said:

  - **What a change or the machine has done** asks the line first. That is the answer to Run or to a press in a Run, and the words of a change that was asked for before Run: a connection, an Undo, a new difficulty, "Started again.", "Loaded." The last column says when it is not said. This is the ordinary way: whatever does not say otherwise asks.
  - **The answer to the press of this moment, and news that must stand,** is always said: a refusal, the words of a clicked strand, "Going back to building.", the end of a Run, a machine that stopped. News can wait before it is said: the goal and fallen parts wait behind "Not done".
  - **A waiting sentence** is said once and then leaves every newer one.

  The sentence under a waiting one is forgotten as soon as the player's next action is answered on the line, so it does not come back after he has moved on. A change that ends while Run still waits is no action of his and leaves it there. When the words about a number stop holding, they don't come back from under a waiting sentence either. What the browser says of a Save takes the place of the words under which it was asked for, but not of a reason that is newer than Run.

  ```mermaid
  stateDiagram-v2
      [*] --> Asked: Run, Pause, Resume, Step, a number or a cut
      Asked: Told. What is on its way
      Newer: Chosen strand or Not done, newer than the press
      Waits: Waiting
      Answered: Told. What the machine has done
      Asked --> Asked: a change from before Run is done and says so
      Asked --> Waits: the answer is late
      Newer --> Waits: the answer is late, and the newer sentence is covered
      Asked --> Newer: the player chooses a strand, or asks for what can't be done
      Waits --> Newer: the same, and what was covered is forgotten
      Newer --> Asked: the strand is let go
      Waits --> Asked: the next press
      Asked --> Answered: the answer
      Waits --> Answered: the answer, and nothing newer is covered
      Waits --> Newer: the answer, and a newer sentence is covered
      Newer --> Newer: the answer, or a change from before Run
      Newer --> Asked: the next press
  ```

  At the end of a wait the page is brought up to date. A sentence that was said during the wait then stays what it was: "Pausing." is still on its way, and the answer to Pause replaces it. Until 2 January 2027 it was put back as a refusal, and "Pausing." stood for good.
- **N20** At 1440 × 900 and on a smaller page the controls of Fine rotate are in sight after one press.
- **N21** After more than 40 changes the last Undo and the switched-off button say that older ones are not kept. Control: with fewer, there is nothing to undo.
- **N22** In a Run each key that only builds says "Press Back to building first."; while building it does its work.
- **N23** With each pair of camera keys held, part of the bench stays on the page.
- **N24** Ctrl or Command with a letter leaves the number as it is. Every part with a size setting, on the bench and made larger and smaller, still stands on it, neither in it nor above it; one in the air keeps its height; a Wall pulled higher by its handle stays on the bench.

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

From PLAY-NEXT (1 January 2027): the ring of a chosen part, `#efffbd`, is almost lost on the cream bench. It was seen on a Domino and on a Basketball in Chrome and has not been measured. It needs an edge as well.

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
4. **The domino lesson forgives.** With 1 to 3 in place it is played again without the answer. If the first domino must still be right to 0.1 m, the lesson's data is changed so that it is won with that domino anywhere within 0.2 m either side of its answer. No rule of the engine changes for it. In the third playtest the player also had to find out that the ball must clip the edge of the first domino. If that is still so after the change, the hint says it.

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

   **Result of the trial, 30 December 2026, at `dd930897`: won.** The stored solution without the Hold timer and with one wire from battery to motor brings the ball into the basket after 7.04 s (Forgiving), 7.13 s (difficulty 45) and 7.24 s (Precise). The lesson can be solved without its own part, so the goal has to name the motor as this point describes.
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
- `PLAY-WORDS`, `PLAY-KEEP`, `PLAY-PARTS`, `PLAY-NEXT`, `PLAY-FITS`, `PLAY-CUES` and `PLAY-FOCUS` change the page and its content. By the table Proportionate testing in [AGENTS.md](../../AGENTS.md) that is the row "Page, client or interface": the hook, the affected test classes, the source-scan and static-gate classes, the affected Node harnesses and a short Chrome check. No full round, because nothing here touches the solver, collision, wire format or substep order. `PLAY-CONTRAST` changes the drawing of all parts, `PLAY-PREPARED` the reading of lessons and the goal: the same, and all stored solutions are played.

## Not in this package

- The reasons why a connection does not fit (`PLAY-CONNECT-3`), what is missing (`PLAY-CONNECT-4`), the drawn hand and the bench by keyboard (`PLAY-CONNECT-6`), height and turn in a lesson (`PLAY-POSE`).
- The phone.
- Any new rule for where a click puts a part.

## To check at the start of a slice

This contract was written by reading `8bfca4e6`, while the tool bar was still being built, and from pictures of `3fee2812`. The points of the second playtest and `PLAY-KEEP` were written by reading `8b58acd9`. Nothing in it was tried in the running game except the measurements above. Before building:

- `PLAY-WORDS`: whether the wire from battery to motor solves "Saved for later", and whether the new parts list shows every name whole. The tool bar's T1 asks for it; if it is so, "Ball scoop" is still the better name.
- `PLAY-NEXT`: whether the page can already read that everything rests, that nothing is still timed, and on which part a body lies. If one is missing, it is a general reading of the engine for any body, and comes first as a slice of its own.
- `PLAY-CONTRAST`: which technique for the edge works in the web build, and what the measurement says of all 54 parts.
- `PLAY-FOCUS`: seen in Chrome in `PLAY-PARTS`: after a click on Goal or Menu, `Tab`, `Shift+Tab` and the arrow keys leave the ring on that button for good, because it stands directly on the page's canvas layer. Inside the parts list `Tab` goes from row to row, but no key brings a player there. So K8 also reads a row's description by keyboard; `PLAY-PARTS` proved those words natively only. `AButtonReachedWithTheKeyboardIsNamed` counts steps and not buttons, and passes with a ring that never moves.

No question is open for the owner.

## Publication receipt of PLAY-WORDS, 31 December 2026

- **Published:** commit `634e90b723b40738286190630cd2972f9dc0b6fa`, Pages run 52796188053 success, build mark 639342472420382234. SnapshotApproval: not recorded.
- **Live playtest: PASS**, 31 December 2026, with a player's controls only: the messages, buttons and tools, lessons 1 to 3 from their words, the four kinds of connection made and refused, a fallen ball named under a resting pointer, and whole Runs with Save and Load. No page or console error. The words that still hindered are under [PLAY-NEXT](#play-next).

## Publication receipt of PLAY-PARTS, 31 December 2026

- **Published:** commit `1f0ca479`, Pages run 52955940883 success, build mark 639343144895288987. During the playtest `e018a413` replaced it (Pages run 52961496828 success, build mark 639343168955756893), with the same game: it changes only tools, their tests and documents. SnapshotApproval: not recorded.
- **Live playtest: PASS** for both commits, 31 December 2026, in Chrome in the angled view, with a player's controls only. No page or console error.
  - The rows of all 60 parts give their description, also after scrolling. The panels of fixed parts in a lesson and of placed parts show their words whole.
  - Every socket that is switched on shows its name with its tool, on every part that has sockets, among them both of the Flipper, five of the Reload shuttle and five of the Linear pusher. The names are whole at the four edges and in the four corners of the page, and follow the view while it turns.
  - Each tool on the empty bench names two parts that work together.
  - A click takes the part under the pointer after a move, a resize, Undo and Reset.
  - A machine of more than 13 parts with all four kinds of strand ran, came back with Reset, and was the same after Save, Load and a reload.
  - The committed playing tool, on `e018a413`: 29 of 29 checks passed; it read all 60 parts from the list, solved three lessons, and measured about 60 frames a second.
- **Left over, small:**
  - On a crowded bench the name at the pointer can cover part of another mark, against [rule 1.5](../../docs/design/player-experience.md#points). It follows the pointer, so it blocks little.
  - A name with a thin line can stand right beside the mark of a neighbouring part, and then reads as that part's name.
  - No key brings a player to a row of the parts list; `PLAY-FOCUS` has it.
