# Player Experience: Connecting Parts

This document says how a player connects parts, sees what is connected, changes it and learns why something does not fit. [Rule 10](#numbers) says how a player sets a number. How it looks (colours, marks, strands, sizes) is in [Visual Design & UX](visual-and-ux-design.md#connection-kinds). What a valid connection is stays in the [port compatibility contract](element-packages-and-bundles.md#multi-domain-port-contract).

**The aim:** a player who sees the game for the first time, on a phone or a computer, connects a rope, a belt, power and a signal without help.

<a id="scope"></a>
**For now the game is made for a desktop or laptop computer, with mouse and keyboard** (owner, 25 December 2026: "Actually let's ignore phone for now, let's focus on desktop or laptop play only"). The page sizes are 1280 × 720, 1366 × 768 (about 1366 × 650 inside the browser), 1440 × 900 and 1920 × 1080. The phone is deferred: what the rules below and the contracts ask for a phone or a finger is not required until the owner takes the phone up again, and nothing of it counts as proven. Finger controls that already work stay, with their native tests. When the phone is taken up again it is held horizontally only, and its controls are larger (owner, 25 December 2026: "By sideways screen I mean holding it horizontal, we do not support vertical, the part pickers etc. Will need to be larger").

**Status:** designed on 24 December 2026 and not built. The [delivery table](#delivery) names the slice that builds each part and the present behaviour that the slice deletes. Until a slice is published, the live game works as that last column says.

## Words

- **Kind:** what a connection carries: power, a signal, a rope, or turning (a belt or shaft). One kind is one `WorkshopConnectionDomain`.
- **Point:** the mark of one socket on the bench. It gives, takes, or does both (a rope end).
- **Strand:** a drawn connection: a wire, a rope or a belt. A rope over pulleys is one strand with several **legs**.
- **In hand:** the strand that the player is drawing now.
- **Tap:** a press that ends within 10 layout units of where it began. A longer movement is a **drag**.

## Rules

<a id="points"></a>
### 1. A selected part shows its points

1. Selecting a part in Build shows a point for each of its sockets that the present settings make available. A puzzle that allows no connections shows no points and no open marks.
2. Points stand just outside the part's outline on the screen, each on the side where its socket is, with a thin line to the true place and the socket's declared name beside it. The middle of the part stays free: a finger there drags the part, at the default zoom of a phone too.
3. A point keeps one size on the screen at every zoom. A press within half a finger's width (24 layout units) of its middle takes it. Points that would stand closer than 48 units move apart, so that their places to press do not overlap. Where a point or its name finds no room, a list of the part's sockets with their marks and names stands for all of its points and does the same, so the player sees either every point or the list. The list never covers the middle of the part. It covers no point of another part and no panel either, except on a page so full that no such place is left: then it covers points, and a panel only where the panels alone leave no room. It scrolls where its room is too low. While the view moves, points stay points and the list stays where it is.
4. Points are the first thing a selected part shows. The rings and arrows for turning and moving appear only after the player chooses Turn or Move, and the points go away while they show.
5. The tools of a selected part (Move, Turn, Settings, Remove, and Resize where the part can be resized) have words. Where the parts list is a drawer they stand in one row directly above Run, within reach of the thumb that holds the phone; on a page lower than 500 units that is wide enough for both, they stand to the left of Run in the same row, where they hide less of the machine. Run does not move when they appear, and an open panel ends above them.

<a id="drawing"></a>
### 2. Drawing a strand

1. A strand starts at any point, whether it gives or takes. The game puts the giving end first when it makes the connection.
2. **Two taps and one drag are equal.** Tap a point and tap where it should go, or drag from the point and let go there. Nothing needs a drag, a hover or a second hand.
3. While a strand is in hand, every part with a point that fits shows one lit mark on the part itself, and the other parts fade. Parts stand too close together for points around each of them. The strand runs from its point to the finger or pointer. Power and signals may return to their own part, so that part's fitting points light as well. In a large machine the parts are judged one after the other: a part not judged yet is neither lit nor faded, and can still be chosen.
4. The nearest lit point within 24 units takes a press. Without one, the nearest mark or middle of a part within 24 units takes it, and otherwise the part under it. Lit points stand clear of the middles of other parts where there is room. The name of what would be taken shows before the finger is lifted.
5. Near a lit point or mark the strand snaps to it, and the words "<part>: <point>" stand clear of the finger. Letting go or tapping there connects.
6. Letting go on, or tapping, a part with one point that fits connects to that point. With more than one, the strand stays in hand and only that part's points are shown, spread as in rule 1.3 and lit, with their names: the player chooses one. A tap on the middle of that part brings the marks of all parts back. The game never chooses between two that fit. Letting go on the starting point or on the starting part itself keeps the strand in hand.
7. A tap on empty bench, `Escape`, the Cancel button or a cancelled touch puts the strand away; a cancelled touch never connects. While parts are still being judged a tap on empty bench does not, because a mark may be about to appear there. Letting go of a drag over empty bench does not: the strand stays in hand. Putting it away changes nothing, except that legs already laid stay (rule 3.2).
8. Two fingers move the view while a strand is in hand. When a second finger comes down during a drag, no lift connects, and the strand stays in hand. After a point was tapped, one finger moves the view too.
9. Undo, Run, Remove and Settings first put the strand away and then do their work.
10. Each finished strand is one step of Undo. The status line says what Undo took back.

<a id="ropes"></a>
### 3. Ropes over pulleys

1. A socket that guides a rope (`RopeAttachmentRole.Guide`) passes it on. After the rope reaches one, the strand stays in hand from that socket until it reaches a socket that holds an end. The whole rope is one step of Undo.
2. Putting the strand away at a guide keeps the legs already laid, as one step of Undo. The rope's loose end counts as [missing](#missing). A rope is loose when `RopeTopology.Route.Complete` is false.
3. A guide's point can be dropped on an existing rope. The rope then runs through the guide, between the same two ends, as one step of Undo. The length of each new leg is measured.

<a id="strands"></a>
### 4. A strand can be touched

1. A tap on a strand selects it: both ends and their names show, with a Remove button at the middle of the strand. `Delete` does the same. Remove takes the whole rope with all its legs.
2. Dragging one of its ends, or tapping the end and then a point, moves only that end. The rope is measured again. If the new place does not fit, the strand stays as it was. Putting an end back on its own socket is allowed and changes nothing.
3. A strand is taken within 22 layout units of its line. Where strands cross, the nearest one is taken, and a further tap on the same place takes the next.
4. A short strand may lie under its parts. A tap on a taken point that has room for one connection only selects that connection's strand.
5. During Run a tap on a rope offers Cut in the same place. It cuts the leg that was tapped, also where two ropes run between the same two parts.

<a id="press-order"></a>
### 5. What a press takes

The first of these that lies under the press: a panel or button; a point of the selected part or a lit point; an end or the button of the selected strand; a handle of Move or Turn; a part; a strand; the empty bench. An open mark on a part that is not selected takes a tap only. A drag that starts there moves the part.

<a id="refusals"></a>
### 6. Why it does not fit

1. The reason stands at the finger or pointer and on the status line, in the panel that refused edits already use. It names the part and says what it takes. A second line names at most two parts of the present inventory that take this kind, found from their declared sockets. It says "takes", because only the bench can tell whether one fits.
2. The strand stays in hand after a refusal, so that the player can go on to another part.
3. The engine gives one typed cause for each reason, with both ends, the end at fault if there is one, and the part and connections in the way. The words belong to the cause. No text of an exception is shown.
4. When several causes apply, the first in this table counts. When the sockets of a part fail for different reasons, the cause furthest down counts: that socket came nearest to fitting.

| Cause | Words |
| :--- | :--- |
| Connections not allowed here | "This puzzle is solved without connections." |
| The part has no sockets | "Ramp has nothing to connect." |
| No socket of this kind | "Signal lamp takes a signal, not power." and "Impact switch and Delay give a signal." |
| Both give, or both take | "Both of these give power. One has to take it." |
| The part's settings switch the socket off | "Fan is set to run by a belt." |
| A rope or belt from a part to itself | "Choose another part for the other end." |
| A lasting signal into an input for short ones | "Delay needs a short signal. Latch gives one that stays on." |
| A short signal into an input for lasting ones only | "<part> needs a signal that stays on." |
| These two are already connected | "These are already connected." |
| The power input is supplied | "Electric motor already gets power from Battery." |
| The turning input is driven | "Conveyor is already turned by Electric motor." |
| The turning output drives something | "Electric motor already turns Conveyor." |
| A rope end is taken, or a guide is full | "A rope is already tied here." |
| A second signal beside a lasting one | "This already follows a signal that stays on." |
| A lasting signal where short ones arrive | "This already gets short signals. One that stays on needs it alone." |
| A rope too short or too long | "These are too close for a rope." / "These are too far apart for a rope." |
| A rope that closes a ring | "A rope needs two ends." |
| A rope that meets one part twice | "This rope would meet Impact lever twice." |
| A loop that cannot settle | "This would never settle." |
| A second power source down the wire | "Bumper takes power from one source only." Slice 3 finds other words for a part that only two power stores may not feed, such as Electric motor: two batteries may feed it. |
| A power store that cannot feed this | "<part> cannot run on stored power." |

A fault that no player can cause has its own defect value and no words. The values, their order and an example of each are in the [spec of PLAY-CONNECT-0](../../_bmad-output/implementation-artifacts/spec-play-connect-0.md).

<a id="missing"></a>
### 7. What is still missing

1. A package declares for each socket whether its part does nothing without it. While such a socket has no connection, a small open mark of its kind stays on the part, also when the part is not selected. In Build, a tap on the mark starts a strand from it. In Run the marks are shown and take no press.
2. Run always starts. If something is missing, the status line names the first one, in the order of the parts' identities: "Electric motor has no power."
3. The mark says only that nothing is connected there. It does not say how to solve a puzzle.
4. A need is declared for one socket alone. "One of these two" cannot be declared, and such a part shows no mark.

<a id="help"></a>
### 8. Help without words

1. The first time a selected part has a point that fits another part on the bench, and the player does nothing for three seconds, a drawn hand shows one drag between the two. It plays twice at most and ends at any press. It is never shown again on that device after the player has made a connection. With reduced motion it is one still picture.
2. After a part is put down beside a part it fits, one pale dashed strand offers the connection for a socket that is still missing. A press on it connects. Any other press puts it away. It is offered only when exactly one neighbour within 3 m fits, so it never makes a choice for the player.

<a id="keyboard"></a>
### 9. Keyboard

On the bench, `Tab` and `Shift+Tab` go from part to part, then with `Enter` into the points of the selected part. `Enter` takes the point in hand, `Tab` then goes through the lit points and marks only, and `Enter` connects. `Escape` goes one step back. The words beside a point are the words a pointer would show.

<a id="numbers"></a>
### 10. Numbers

1. Every number that the player can set looks and works the same: the working depth, a setting of a part, and what can be set during Run. The number stands between − and +.
2. A tap on − or + is one step. Held for 0.4 s it steps on, ten times a second, until the hold ends. The button where the finger landed says which way, wherever the finger slips. A swipe that begins there scrolls and makes no step. A mouse can hold them too.
3. A number counts at once. Each step shows, and the change is made once, when the tap, the hold or the typing ends. A choice from a list counts when it is chosen. There is no button to confirm. The row stays in place, so a second tap meets the same button.
4. For a setting of a part, one Undo takes the whole hold or the typed number back. The working depth belongs to no machine and has no Undo. During Run one value is sent at the end of the hold, without Undo; Reset restores the authored value.
5. A lift, a cancelled touch, a panel that the player closes and a page that loses the focus or is hidden end a hold or the typing and keep the number. − or + ends the typing first and then steps.
6. **Whatever uses the machine first settles the number.** Run, Undo, Save, Load, Remove, placing, moving or turning a part, choosing another part or lesson and making a connection first make the change that is still open. While building, all of these and every number stand in one line: they are done in the order in which the player asked for them, and each begins when the one before is wholly over. They stay usable meanwhile; only a drag that begins during the wait moves nothing, and the status line says why. If one is refused or cancelled, what waits behind it is not done, the old number stands there again and the status line says why. What waits for a machine that Load or another lesson has replaced is forgotten. A tap elsewhere ends the typing and also does what it hit. Reset during a run, which "Back to building" is too, drops an open number. A list that is rebuilt never changes the machine.
7. A number that is set again while its change is on the way is sent next, whatever the answer was, and what was asked for after it hangs on the newer answer. Without a newer one next in the line a refused number goes back to the last accepted one. A locked part shows its numbers with − and + off.
8. A finger that taps the number opens the game's own small number panel: digits, minus, point, delete and done. Minus and point are left out where the number cannot have them. It never covers the number that it sets; where it has to cover the number's name, it says the name and the unit itself. The number stands in dark ink on the light panel colour and has a dark outline while it is typed. The phone's keyboard is not used. A mouse and a real keyboard type into the field itself. A decimal comma and a point mean the same.
9. −, + and every key of the panel are at least 44 × 44 units.

<a id="height-and-turn"></a>
### 11. Height and turn in a lesson

1. Where a part of a lesson's answer has to stand raised or turned, the player can find out both without guessing: how high, and which way and how far it is turned. The place itself shows it, or the hint says it. A place that can only be seen and tapped is not enough.
2. It shows what the lesson asks for within its tolerance, not a single exact number, and it does not place the part for the player.
3. While the player lifts or turns the part, the page shows its present height and turn, so that they can be compared with what the lesson asks for.
4. It can be read and done with a mouse and with one finger, in the angled 3D view in which a lesson opens. Nothing appears only under a resting pointer.

Acceptance: for every lesson with a raised or turned part in its answer, that height and turn can be read before the part is placed, and the part can be brought there with human controls only, by mouse at the [page sizes](#scope). The lessons are found from their answers, not from a list. Control: a lesson whose parts all stand unturned on the bench shows nothing of the kind.

<a id="generic"></a>
## Nothing names a part

- Points, names, directions, kinds and needs come from the declared sockets. The words, colour and shape of a kind come from one table over `WorkshopConnectionDomain`. A test over every value of the enum fails when a kind has no row.
- Declared names are plain words for what the socket does for the player ("Power in", "Fire", "Set"), at most three words, never an identifier. The settings of a part have declared names of the same kind ("Time between pulses"), with their unit.
- **One rule decides what fits.** Its first part compares two sockets, its second part looks at the machine. The points that light, the refusal at the finger and the commit use both. Suggestions from the inventory use only the first. The engine is asked when a strand is taken in hand and when the machine changes, not on every frame.

What the engine and the package schema must supply:

| Need | Why | Slice |
| :--- | :--- | :--- |
| An answer to "this construction, minus these connections, plus these: does it fit, or which cause?", and the same for one socket against many | Rules 2.3, 2.6, 3, 4.2 and 6 | 0 |
| One value of a closed enum for each cause in rule 6, with the identities of what was refused and what is in the way | A refusal that does not say who is in the way cannot be shown at the finger. The values are in `WorkshopEditRejection`; the [table of causes](../../_bmad-output/implementation-artifacts/spec-play-connect-0.md#the-refusal) says which case gets which | 0 |
| The connection of each drawn leg, by both sockets | Today the page finds a rope by its two parts, which fails when two ropes run between the same two | 2 |
| `Label` on `ParameterDescriptor`, written by every package and carried by the bundle | A setting has only a key today, and the page shows it | 1a |
| `SocketNeed` on `PortDescriptor`: `Optional` or `Required`, written by every package and carried by the bundle | Rule 7 cannot be derived: a gate with one free input still works | 4 |

Connection records, the save format and Undo stay as they are.

<a id="delivery"></a>
## Delivery

In this order:

| Slice | Rules | What it deletes |
| :--- | :--- | :--- |
| `PLAY-CONNECT-0` What fits ([spec](../../_bmad-output/implementation-artifacts/spec-play-connect-0.md)) | The engine's part of 2 to 6; nothing new to see | The shared `InvalidConnection` cause; validation by trying the whole machine |
| `PLAY-CONNECT-1a` A sound phone page with plain names ([spec](../../_bmad-output/implementation-artifacts/spec-play-connect-1a.md)) | 1.5, plain names | Identifiers as names and in prompts; "click" in the page's and the lessons' words; the engine's own popup lists; the second scaling of the page |
| `PLAY-NUMBERS` Numbers by touch ([spec](../../_bmad-output/implementation-artifacts/spec-play-numbers.md)) | 10 | The engine's number field; "Apply parameters", "Set" and the settings' "Cancel" |
| `PLAY-CONNECT-1b` Points and drawing ([spec](../../_bmad-output/implementation-artifacts/spec-play-connect-1b.md)) | 1, 2, 5, the kinds' marks and colours | The "Connect" and "A to B" buttons in the parts panel, with `ChooseConnectionTarget`, today's second rule for what fits; rings on selection; the pictures of single sockets; one colour for power and belts |
| `PLAY-CONNECT-2` Strands | 4, the kinds' strands | The "Disconnect" and "Cut rope" buttons; finding a rope by its two parts |
| `PLAY-CONNECT-3` Reasons, the words only | 6 | Technical refusal texts for connections. Until then the page may show them |
| `PLAY-CONNECT-5` Ropes over pulleys | 3 | |
| `PLAY-CONNECT-4` What is missing | 7, `SocketNeed` | |
| `PLAY-CONNECT-6` Help and keyboard | 8, 9 | Lesson hints that explain the controls |
| `PLAY-POSE` Height and turn in a lesson | 11 | Hints that leave the height or the turn to guessing |

Slices 1a, 1b and 2 follow the placement lane. Slice 1a does not need slice 0. `PLAY-NUMBERS` does not need placement to be built, and is published together with 1a.

Slice 0 is complete when its native acceptance rows pass. Every other slice is complete when its cases pass on the live site with human controls only, with mouse and keyboard at the [page sizes](#scope). The cases, the evidence and the reasons for these choices are in the [working experience document](../../_bmad-output/planning-artifacts/ux-designs/ux-tim-2026-12-24/EXPERIENCE.md).
