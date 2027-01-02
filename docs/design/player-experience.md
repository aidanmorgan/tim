# Player Experience: Connecting Parts

This document says how a player connects parts, sees what is connected, changes it and learns why something does not fit. [Rule 10](#numbers) says how a player sets a number. How it looks (colours, marks, strands, sizes) is in [Visual Design & UX](visual-and-ux-design.md#connection-kinds). What a valid connection is stays in the [port compatibility contract](element-packages-and-bundles.md#multi-domain-port-contract).

**The aim:** a player who sees the game for the first time, on a computer, connects a rope, a belt, power and a signal without help.

<a id="scope"></a>
**For now the game is made for a desktop or laptop computer, with mouse and keyboard** (owner, 25 December 2026: "Actually let's ignore phone for now, let's focus on desktop or laptop play only"). The page sizes are 1280 × 720, 1366 × 768 (about 1366 × 650 inside the browser), 1440 × 900 and 1920 × 1080. The phone is deferred: what the rules below and the contracts ask for a phone or a finger is not required until the owner takes the phone up again, and nothing of it counts as proven. Finger controls that already work stay, with their native tests. When the phone is taken up again it is held horizontally only, and its controls are larger (owner, 25 December 2026: "By sideways screen I mean holding it horizontal, we do not support vertical, the part pickers etc. Will need to be larger").

**Status:** rules 1 to 5 were designed again on 25 December 2026 around the tools at the top of the page (owner, that day: "For rope, chains, power etc, we should have separate buttons, at the top of the screen that enable creating or editing them, we need to be able to connect ropes across multiple elements for example, ropes, power cords etc should have configurable length sections as well"). The tools at the top (`PLAY-TOOLS`), `PLAY-WORDS`, `PLAY-KEEP`, `PLAY-PARTS` and part A of `PLAY-NEXT` are built. The [delivery table](#delivery) names the slice that builds each part and the present behaviour that the slice deletes. Until a slice is published, the live game works as that last column says.

## Words

- **Kind:** what a connection carries: power, a signal, a rope, or turning (a belt or shaft). One kind is one `WorkshopConnectionDomain`.
- **Point:** the mark of one socket on the bench. It gives, takes, or does both (a rope end).
- **Tool:** a button at the top of the page that lays and edits one kind of strand.
- **Tie:** a point that holds the end of a rope (`RopeAttachmentRole.Anchor` or `Load`). A **guide** (`RopeAttachmentRole.Guide`) lets the rope slide through.
- **Strand:** a drawn connection: a rope, a chain, a cord for power or a signal, or a belt.
- **Section:** the piece of a rope between two ties. It may run over any number of guides, and has one length, because the rope slides there. A **leg** is the straight piece between two neighbouring points of a section. A cord is one section.
- **In hand:** the strand that the player is laying now.
- **Click:** a press that ends within 10 layout units of where it began. A longer movement is a **drag**.

## Rules

<a id="points"></a>
### 1. The tools at the top

1. One button with a picture, a word and its key stands at the top of the page for each kind of strand: Rope `1`, Power `2`, Signal `3`, Belt `4`. A kind gets its button when it is delivered; there is no button without a function. The buttons and their order come from the table of kinds. On a page too narrow for the whole row, first the title gives way, then the key numbers on the buttons, then their words, and last the picker gets narrower; no button overlaps another or leaves the page. A button without its word still names itself on the status line under the pointer. This holds down to a page of 720 × 450, which is a laptop's page at 200 % zoom.
2. A puzzle that allows no connections shows no tools. A lesson shows a tool only when two sockets of that kind on two different parts, on the bench and in its list, can fit together. A socket that a setting can switch on counts for this. The Free workshop shows all.
3. A press on the button takes the tool, and a second press puts it away. Taking a tool lets go of the selected part and its panel. `Escape` first gives up everything that still waits for its turn, and the status line says so; when nothing waits, it goes one step back each time: the strand in hand, the chosen strand, the tool. Choosing a part from the list, Run and another lesson put it away too. During Run the tools are not shown.
4. While a tool is taken, every point of its kind on every part shows at once, no part has to be chosen first. The strands of the kind stand out, and all other parts and strands fade. Parts cannot be dragged then. In the front view the points and presses are those of the chosen layer, with a tool and without; the other parts are pale and take no press. A strand in hand stays when the layer is changed, so it can go from one layer to another.
5. A mark stands on its socket and keeps one size at every zoom. A press within 24 layout units of its middle takes it. Marks that would stand closer than 48 units move apart, each with a thin line to its place. Where a mark would have to stand more than 96 units from its socket, one mark with the number of the part's points stands on the part instead, and a press on it spreads them with their names. A socket that a setting has switched off has no mark. Names never cover each other or a mark, from any side: a name stands beside its mark, away from the part, or as near as there is room all round, and one that stands off or near another mark has a thin line to its own. The line runs under another name only near the edge of the page, where the search finds no other place. While the view turns, a name stays on its side of the mark as long as there is room.
6. The name "<part>: <point>" shows when the pointer rests on a mark; a part with one point of the kind shows the part's name alone. A part is chosen without a tool as today; then it shows its tools with words (Move, Turn, Settings, Remove, and Resize where it can be resized), no points. The rings and arrows appear only after the player chooses Turn or Move.
7. The mark that a click takes shows it before the click: under the pointer its ring is wider than those of the other marks that fit, and where the part's names are shown, its name lights up. This also holds when the pointer rests on the body of a part and a click there takes a point ([rule 2.3](#drawing)). Where the click would open a choice, no mark stands out.

<a id="drawing"></a>
### 2. Laying a strand

1. Click the point where the strand begins, giving or taking, then the next point. The strand is in hand as soon as the button goes down, so dragging does the same: let go on a point or a part, it counts as a press there; let go over a panel, within 10 units of where it began, on the empty bench or on the part it started from, it stays in hand. The game puts the giving end first when it makes the connection.
2. While a strand is in hand it runs to the pointer. Points that fit stay lit, the others fade. The strand snaps to a lit point within 24 units. In a large machine the points are judged one after the other: one that is not judged yet is neither lit nor faded, and can still be chosen.
3. A press on a part takes its point where only one fits. With more than one, the part's points show with their names and nothing is chosen: the game never chooses between two. A press on a part with none says why (rule 6). This is the same with nothing in hand, where every point counts that can begin a strand: one that fits a point of another part on the bench. The others are faint. When no point can begin, the status line says so: "Nothing here can be joined by a rope yet. Put down Weight first." names one part of the list that fits a point that is already on the bench. Where none does, as on an empty bench, it names two that fit each other, the giving one first: "Put down Battery and Powered gate first." A part that is on the bench already goes before all of these when one of its settings is all that keeps it from a strand: "In the settings of Fan, set "Runs on" to "Belt" first." A part of the puzzle cannot be set, and a setting that would cut off a connection the part has is not named. Of all that fit it names the one whose taking part shows something by itself, because it moves, lights up or hangs; then the one whose giving part has energy of its own; then the one that needs the fewest further connections; then the first of the list. "Every rope that fits here is laid." stands there once strands of the kind are laid. A press where nothing can begin says why, and a point that is full or already connected says that first, whatever else is on the bench. A part whose setting switches its point off names that setting, in the words of its own panel: "This part is not set to use that. In its settings, set "Runs on" to "Belt"." A strand stays in hand until its second point is pressed. From then on the connection is asked for, and nothing done with the hand changes it: no press on the empty bench, no further press and no other tool. If it has to wait, the status line says so. Undo and Remove pressed after it are done after it, so Undo takes back that connection. The strand stays in hand until the machine has answered. If it is refused in its turn, it is still in hand, what waits behind it is not done, and the page says both.
4. On the part a strand started from, only a point takes it, never the body. The point is judged like any other. A second press on the starting point changes nothing. After a press on that body or point the status line says that the strand begins there.
5. A cord or a belt ends at its second point. The tool stays taken, so the next strand can begin at once.
6. A press on empty bench puts the strand in hand away, as `Escape` does, and the status line says so: "The rope is put away. Choose where a new one starts." Without one it lets go of the chosen strand. The tool stays. The right mouse button and the wheel move the view at any time.
7. Each finished strand is one step of Undo, and the status line says what was joined, removed or taken back. Where a part declares more than one socket of the same kind and direction, the words name the one that was taken: "Connected: Battery to Flipper, Strike." So does the panel of a [chosen strand](#strands). A rope over several parts is named by its two ends. A part with one such socket is named alone. Run, Undo, Remove and Save first put away a strand that has no second point yet.

<a id="ropes"></a>
### 3. A rope across several parts

1. **Over a guide the rope goes on by itself.** After a click on a pulley the strand stays in hand, over any number of them, until it reaches a tie. The status line says so, and it names the pulley where an end is left loose, or says that both ends are. When the rope is laid, the strand stays in hand until the machine has answered; what the player asks for meanwhile waits behind it. With the first end in hand the line names a guide: "Rope: choose where it ends. It may run over Pulley on the way." It names one only when it stands on the bench without a rope. One of the list is not named, because taking a part from the list puts the strand in hand away.
2. **At a tie the rope is tied and finished.** Two ends are then two clicks. If it went on by itself there, every such rope would need a third press to stop. With one knot both ways take four presses, with two knots this way takes six and the other five; most ropes have two ends.
3. **A click on a knot goes on from it.** The next section begins there, so a double click on a tie ties the rope and goes on at once. This works for the knot just made and for any other. The line says so after a rope is tied: "Connected: Rope anchor to Weight. Click Weight again to go on from there." It does not when a click on that part would begin nothing, or would ask which point is meant. `Escape` or a press on empty bench then stops at the knot. Sections laid on from one another without a break are one step of Undo.
4. **What it does.** Over a guide the rope slides: when one leg gets shorter another gets longer. At a knot it does not: each section pulls on the part by itself and has its own length. A tie holds any number of ropes. A guide holds one rope.
5. A rope that is put away at a guide keeps the legs already laid, as one step of Undo. Until it is put away or reaches a tie, its legs belong to the strand in hand and not yet to the machine. It is drawn dashed, holds nothing, and its open end counts as [missing](#missing) (`RopeTopology.Route.Complete` is false). A click on that end goes on from it.

<a id="strands"></a>
### 4. Editing a strand

1. **A click on a strand chooses it, without a tool, as a click chooses a part** (owner, 1 January 2027: "we need a way to easily remove the rope, belts, wires etc. as well as easily connect them - they should be selectable and able to be removed"). Under the pointer it has a light band, and the hint line names it: "Power wire: Battery to Flipper, Strike. Click to choose it." It is named when the pointer comes to it: what the page has just said stays until the pointer moves on, also when a strand comes to lie under it. Chosen, it has an edge and a ring at both ends, and the panel shows its kind, its two ends and Remove. Of a rope the whole section is chosen, with all its legs over its guides. `Delete` and `Backspace` do the same as Remove: they take this section and leave the others, as one step of Undo. A part and a strand are never chosen at once. `Escape`, a press on the empty bench and Run let go of it. A section also shows its [length](#length), and the sections tied to it show theirs.
2. **Move an end:** drag it to another lit point, or click it and then the point. An end put back on its own point changes nothing. If the new place does not fit, the strand stays as it was.
3. **Add a part:** pull the rope from its middle onto a lit point. At a guide the rope runs over it. At a tie it is tied there and becomes two sections.
4. **Take a part out:** a chosen section shows "Take out" at the guide under the pointer; the rope then runs straight on. At a knot of exactly two sections the same button joins them into one.
5. Each of these is one step of Undo.
6. A strand is taken within 22 layout units of its line, and over a part only on the line itself: half its drawn width and 5 units more. Where strands cross, the nearest is taken, and a further click on the same place takes the next, and after the last strand the part under it.
7. During Run a click on a rope chooses the leg that was clicked, and the panel offers "Cut rope" for it, also where two ropes run between the same two parts. A click on a wire or a belt names it and says: "Press Back to building to remove it." `Delete` cuts nothing.
8. **Hidden strands.** Without a tool a strand is not taken where a part hides it; the player turns the view. With its tool taken, the strands of a kind are drawn in front of the parts and can be taken there. In the front view strands are drawn whole and can be chosen at every depth, whichever layer is chosen; pale parts do not hide them.
9. **With a tool taken** a click takes strands of its kind, and the tool stays. One of another kind is not chosen: the press takes what lies under it, and on the empty bench the line says "This is a power wire. Put the Rope tool away to choose it." A press on a point that has no room for a further strand gives the reason and chooses the one that ends there.
10. **A connection that belongs to the puzzle** is chosen and named like any other, without Remove: "This power wire belongs to the puzzle and stays as it is." No lesson has one yet (`PLAY-PREPARED`). What the player has connected to a fixed part he can remove.
11. There is no list of connections in a part's panel and no other way to remove one, except that a removed part takes its connections with it.

<a id="length"></a>
#### How long a strand is

1. The chosen section shows its length in metres in a number row ([rule 10](#numbers)), in steps of 0.1 m. It is never shorter than the way between its two ends over its guides; there − is off. The way runs straight between the wheels and along the arc on each, as the rope does in a Run. A section is at most 200 m long, and each of its legs at least 0.05 m.
2. **A rope is as short as fits** unless the player says otherwise. The button "As short as fits" is lit then and brings it back. A longer rope hangs loose by the difference, and holds only when it is pulled straight.
3. **A cord has no set length** unless the player gives it one. Without one it follows its ends and never holds anything, as every cord does today. With one it obeys the same law as a rope: at its full length it holds the moving part back. It never pushes and never pulls out of its socket. It still collides with nothing. Where neither end can move, the length changes only how the cord looks, and the page then says "how it hangs", not that it holds.
4. **When a socket moves in Build,** because its part is moved, turned, resized or set differently (a heavier Weight is larger), a rope that was as short as fits stays so. A set length stays as set, and the strand hangs more or less loose. Where the new way is longer than the set length, the strand gets exactly as long as the way, and the status line says so; the change is never refused for it. During a drag the picture shows it, and only the place where the part is put down counts.
5. A new end, a part added or taken out, or a joined knot: a section as short as fits is measured again, a longer one keeps its length by the same rule. The legs that a longer one keeps stay as long as they are, and a new leg gets its way. A tied section that is split gives each half its own way, and what hung loose goes to the half that was pulled.
6. Pulling a chosen strand from its middle to an empty place makes it so long that it reaches the pointer. This is left out if the first trial shows that it gets in the way of adding a part.
7. The save holds the length on the connection, as it does for a rope today. A belt has no length of its own.
8. A saved rope is loaded with the length it has, also where that differs from the way as it is measured now. The rule for a moved part applies to a section from its first change. In a Run no rope is shorter than its way: one that is stored too short starts just tight and pulls nothing in by itself. A leg is at most 200 m, also where its way is longer; parts on the bench never come that far apart.

<a id="press-order"></a>
### 5. What a press takes

The first of these that lies under the press. With a tool: a panel or button; an end of the chosen strand; a lit point; a strand of the kind; a part; the empty bench. Without a tool: a panel or button; a handle of Move, Turn or Resize; a strand; a part; the empty bench. During Run: a panel or button; a strand; a part; the empty bench. With a strand in hand no laid strand is taken.

**A part stays as easy to drag as if no strand ran in front of it.** Where a strand lies in front of a part, a press that moves on drags the part, and one that is let go without moving chooses the strand. A further click there chooses the part.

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
| A rope runs over the guide already | "Pulley already has a rope running over it." |
| A second signal beside a lasting one | "This already follows a signal that stays on." |
| A lasting signal where short ones arrive | "This already gets short signals. One that stays on needs it alone." |
| A rope too short or too long | "These are too close for a rope." / "These are too far apart for a rope." |
| A rope that closes a ring | "A rope needs two ends." |
| A rope that meets one part twice | "This rope would meet Impact lever twice." |
| A loop that cannot settle | "This wire would make a loop that never stops switching. Connect it to another part." |
| A second power source down the wire | "Bumper takes power from one source only." Slice 3 finds other words for a part that only two power stores may not feed, such as Electric motor: two batteries may feed it. |
| A power store that cannot feed this | "<part> cannot run on stored power." |

A fault that no player can cause has its own defect value and no words. The values, their order and an example of each are in the [spec of PLAY-CONNECT-0](../../_bmad-output/implementation-artifacts/spec-play-connect-0.md).

<a id="missing"></a>
### 7. What is still missing

1. A package declares for each socket whether its part does nothing without it. While such a socket has no connection, a small open mark of its kind stays on the part, also without a tool. In Build a click on the mark takes the tool of its kind with a strand from that socket in hand. In Run the marks are shown and take no press.
2. Run always starts. If something is missing, the status line names the first one, in the order of the parts' identities: "Electric motor has no power."
3. The mark says only that nothing is connected there. It does not say how to solve a puzzle.
4. A need is declared for one socket alone. "One of these two" cannot be declared, and such a part shows no mark.

<a id="help"></a>
### 8. Help without words

1. The first time two parts on the bench fit each other, and the player does nothing for three seconds, a drawn hand shows the way: the tool, the first point, the second. It plays twice at most and ends at any press. It is never shown again on that device after the player has made a connection. With reduced motion it is one still picture.
2. After a part is put down beside a part it fits, one pale dashed strand offers the connection for a socket that is still missing. A press on it connects. Any other press puts it away. It is offered only when exactly one neighbour within 3 m fits, so it never makes a choice for the player.

<a id="keyboard"></a>
### 9. Keyboard

1. `1` to `4` take a tool, except while a number field is active ([rule 10.12](#number-field)). `Escape` goes one step back ([rule 1.3](#points)).
2. `Tab` and `Shift+Tab` go through the page in one order, also during a Run, and leave out what is hidden or switched off. The place where the keyboard is has a ring that is always seen. A list is one stop with the arrow keys inside. `Enter` presses; `Space` is Run and Back to building everywhere, in a number field too. A mouse press leaves no ring and does not keep the keyboard. What the keyboard reaches is in sight: each list around it scrolls until it is, a number together with its name. A mouse press scrolls nothing. The order and the details are in the [contract of `PLAY-FOCUS`](../../_bmad-output/implementation-artifacts/spec-play-clear.md#play-focus).
3. The bench is one stop too. The arrow keys go from part to part, or with a tool through the points that can be taken and the strands of the kind, to the nearest one in that direction on the page. `Enter` chooses, takes or connects. The words beside a point are the words a pointer would show.

<a id="numbers"></a>
### 10. Numbers

1. Every number that the player can set looks and works the same: the working depth, a setting of a part, and what can be set during Run. The number stands between − and +. One with more than three decimals shows two, or three significant figures if it is below 0.1; the part keeps the whole value.
2. A tap on − or + is one step. Held for 0.4 s it steps on, ten times a second, until the hold ends. The button where the finger landed says which way, wherever the finger slips. A swipe that begins there scrolls and makes no step. A mouse can hold them too.
3. A number counts at once. Each step shows, and the change is made once, when the tap, the hold or the typing ends. A choice from a list counts when it is chosen. There is no button to confirm. The row stays in place, so a second tap meets the same button. Opening the Menu or the saves moves nothing in the panel either: Move, Turn and Remove stay above the numbers.
4. For a setting of a part, one Undo takes the whole hold or the typed number back. Where the changed part is the chosen one, it stays chosen with its panel open, and the field of that number is active with the whole number marked, so the next number is typed at once. Undo of anything else leaves no part chosen. The working depth belongs to no machine and has no Undo. During Run one value is sent at the end of the hold, without Undo; Reset restores the authored value.
5. A lift, a cancelled touch, a panel that the player closes and a page that loses the focus or is hidden end a hold or the typing and keep the number. − or + ends the typing first and then steps. After a text that is refused it steps nothing: the line names the limits, and the text stays in the active field, all of it marked.
6. **Whatever uses the machine first settles the number.** Run, Undo, Save, Load, Remove, placing, moving or turning a part, choosing another part or lesson and making a connection first make the change that is still open. While building, all of these and every number stand in one line: they are done in the order in which the player asked for them, and each begins when the one before is wholly over. Save is over once it has taken its copy and the machine has taken note of it; the browser stores the copy while the rest goes on. They stay usable meanwhile; only a drag that begins during the wait moves nothing, and the status line says why once the pointer drags; a click has done all it was for, and the line says nothing of it. If one is refused or cancelled, what waits behind it is not done, the old number stands there again and the status line says why. `Escape` and "Back to building" drop everything that waits, and the status line says so; in an active number field `Escape` first does what [rule 10.12](#number-field) says. What waits for a machine that Load or another lesson has replaced is forgotten. A tap elsewhere ends the typing and also does what it hit. So does a click on the bench during a Run: the machine first gets the number, and after a number that is refused the click chooses nothing. Reset during a run, which "Back to building" is too, drops an open number. What is asked of the machine during a Run has a line of its own: [Presses During a Run](visual-and-ux-design.md#presses-during-a-run). A list that is rebuilt never changes the machine.
7. A number that is set again while its change is on the way is sent next, whatever the answer was, and what was asked for after it hangs on the newer answer. Without a newer one next in the line a refused number goes back to the last accepted one. A locked part shows its numbers with − and + off.
8. A finger that taps the number opens the game's own small number panel: digits, minus, point, delete and done. Minus and point are left out where the number cannot have them. It never covers the number that it sets; where it has to cover the number's name, it says the name and the unit itself. The number stands in dark ink on the light panel colour and has a strong dark outline and a caret while it is typed; the caret is at least one real pixel wide at every page size. The phone's keyboard is not used. A mouse and a real keyboard type into the field itself. A decimal comma and a point mean the same.
9. −, + and every key of the panel are at least 44 × 44 units.
10. **The line names the limits.** What cannot be read as a number, such as "abc" or an empty field, changes nothing: "Capacity must be between 60 and 14400 J." For a typed number beyond a limit, the setting's declaration decides. Some settings take the limit, and the line says so: "Capacity can be at most 14400 J, so it is set to that.", or "no less than" at the other end. The others keep their number, and the line names the limits as for "abc". A press of − or + that finds a number at its limit says that limit in the same words, for every setting. The name of the working depth shows its range. For every number, while building and in a Run, these words stand on the line alone, never on the bench. They go when the number changes, whatever changes it, or when its row goes from the page; what it must be goes also when a number that can be read is typed there, even the one it had. "What was still waiting is not done." goes with them where it was added to them. Newer words of something else stay. A double click on a number marks all of it, also what stands behind the point, so what is typed next takes its place. If an answer of the machine changes a marked number, the new one is marked. A number that is only marked stays as it is. A shortcut such as Ctrl+Z writes no letter into a number.
11. **A part that stands on something stands on it after a change of size too:** it grows upwards, and it sinks with its foot when it gets smaller. A part that hangs in the air keeps its middle, unless it has grown down into what is below it. This counts for every setting and for the handles of Resize. What stands on top of the changed part is not moved with it.
    - **A size ends at the edge of the bench.** What would carry the part over the edge is cut to the greatest size that fits where the part stands, as it is turned: "Width can be at most 4 m here, so that it stays on the bench." Typing, − and +, and the handles of Resize have this one rule. A part that hangs over the edge already can always be made smaller, and never hangs over further. The part is not moved to make room.
    - **Parts may overlap, and the line says so.** When a part has been moved, turned or changed so that it now lies in another one, the line names both: "The Wall now reaches into the Basketball." The test is the one that putting a part down uses. Parts that are joined at their mouths, such as a pipe at an Airlift, do not count as lying in each other.
    - **The line says all that came of one change,** in this order: where the size ended, what the part lies in now, and that a rope was too short and is longer now.
12. <a id="number-field"></a>**As long as a number field shows that it is active, the keys that write belong to it.** Digits take no tool, letters do not move the view, and `Delete` and `Backspace` remove no part.
    - `Enter` gives the number. The field stays active with the whole number marked, so the next number takes its place.
    - `Tab` and `Shift+Tab` mark the whole number of the field that they lead to.
    - `Escape` leaves the field. What was typed and not yet given is dropped, the number that holds stands there again, and the line says: "The typed number is not taken." If nothing was typed, the line says nothing. The next `Escape` goes one step back.
    - `Space` gives the number and then is Run, as the Run button is. In a Run it goes back to building.
    - Undo and Redo never belong to the field. If something typed is not given yet, Undo drops it: the number that holds stands there again, all of it marked, the line says "The typed number is not taken.", and the field stays active. Otherwise the page undoes the last change, and in a Run it says why it cannot.
    - `Page Up` and `Page Down` belong to the page. They give the typed number first, as `Space` does, and then do their work or say why they cannot. The field then shows the number that holds, all of it marked.
    - A number field that is switched off gives up the keyboard and does not take it at a click. The page keeps all its keys.

<a id="height-and-turn"></a>
### 11. Height and turn in a lesson

1. Where a part of a lesson's answer has to stand raised or turned, the player can find out both without guessing: how high, and which way and how far it is turned. The place itself shows it, or the hint says it. A place that can only be seen and tapped is not enough.
2. It shows what the lesson asks for within its tolerance, not a single exact number, and it does not place the part for the player.
3. While the player lifts or turns the part, the page shows its present height and turn, so that they can be compared with what the lesson asks for.
4. It can be read and done with a mouse and with one finger, in the angled 3D view in which a lesson opens. Nothing appears only under a resting pointer.

Acceptance: for every lesson with a raised or turned part in its answer, that height and turn can be read before the part is placed, and the part can be brought there with human controls only, by mouse at the [page sizes](#scope). The lessons are found from their answers, not from a list. Control: a lesson whose parts all stand unturned on the bench shows nothing of the kind.

<a id="run-undo-and-the-view"></a>
### 12. Run, Undo and the view

1. **Run does what it says at the moment of the press.** As soon as Run is asked for, the button says "Back to building", also while a slow change is still being checked, and a press then leads back to building. The second half of a double-click belongs to the first press and does nothing, in both directions. Each press of `Space` counts; the repeats of a held key do not. There is no time limit for any of this.
2. **Undo is on when it can take something back:** while building, when there is a change to take back or when one is being checked or waits. During a Run and on the way back it is switched off. During a Run its key says "Press Back to building first."; on the way back "Going back to building." stays on the status line. Undo goes back 40 changes, and when older ones are gone it says so: "Undo goes back no further: it keeps the last 40 changes." The keys that only build, which are those of the tools, `Delete`, `Backspace`, `Page Up` and `Page Down`, say the same as Undo does during a Run.
3. **Pause and then Step,** pressed at once, are both done. However late the answer comes, the status line then says whether the machine stands or runs. The late answer to Run or to any press in a Run leaves the words of a strand that the player has chosen since, and the reason why a later press is not done. For Run, "since" counts from the press, also when it waits behind a change, and the change that is done before the start leaves that reason too, whatever it has to say. Where "This takes longer than usual." covers such words, they come back with the answer, unless the player has gone on to something else. A refusal by the machine is always said.
4. **Every lesson, a loaded machine and the Free workshop open in the angled view.** The front view is only an option that the player picks. A Run and the way back keep the player's camera. The camera's keys move the view no further than to the edge of the bench, so the bench never leaves the page.
5. **"Paused" stands beside the clock** as long as the machine is paused, whatever the line says and with the Menu closed.

<a id="kept"></a>
### 13. The machine is kept

1. What the player has built is not lost by a reload or by choosing another level, within the limit in item 6. The browser keeps the machine of each level and of the Free workshop by itself, after every accepted change, Undo, Load and "Start again". The game opens where the player was, with the machine that was kept there last, ready to build: "Your last machine here is back." A Run is not continued, and Undo starts empty. A level without a changed machine opens with its task, and a browser that has kept nothing opens the first lesson.
2. "Start again" in the Menu puts the level back as it was at first, at the difficulty that is set; in the Free workshop it empties the bench. It is one step of Undo, and off when nothing has been changed and during a Run.
3. **There can be any number of saves** (owner, 31 December 2026), and none takes the place of another. Save puts the machine on the bench away as a new save and asks nothing. What is saved is the machine as it was at the press. While the browser stores it, the page says "Saving your machine. One moment.", and the player can build on. Once the browser has stored it, the page says "Saved. Load shows all your saves." If the browser refuses it: "This browser did not save your machine." If it does not answer within ten seconds: "The browser does not answer. Look in Load whether your machine was saved." An empty bench is not saved: "The bench is empty, so nothing was saved." A machine that is the same as the newest save of its level is not saved twice: "This machine is saved already." These sentences are about the machine on the bench. If the bench has another one by the time that the answer is told, the page says instead: "Saved, without what you changed since.", also of a machine that was saved already; "Your last Save did not work: this browser did not store that machine."; or "The browser does not answer. Look in Load whether your last Save worked." After a change of level the sentence names the level of the Save: "Your last Save in "First principles" worked. Load shows all your saves." The answer to the newest Save stands last. An older Save that is answered after a newer one was pressed says nothing if it worked or if the same machine was saved again; otherwise it is told first: "An earlier Save did not work: this browser did not store that machine." or "The browser did not answer an earlier Save. Look in Load whether it worked." Load shows the list of saves, newest first, each with its level, the day and time and the number of parts. Below them stand the machines of the open level that the browser kept by itself, under "Kept by the game". The machine on the bench is not among those: there is nothing to load, and it cannot be deleted by mistake. A press on a row opens that machine. This is one step of Undo, as "Start again" is: "Loaded. Undo brings your machine back." If the machine belongs to another level, that level opens with it, and the Undo leads back to the level where the player was. What stood in the other level before is then under "Kept by the game" there. Each row has a "Delete" that asks for a second press on the same place, "Delete for good". The second half of a double-click does nothing, and the question ends when the player does anything else. If the browser refuses the delete: "The browser did not delete this." If it does not answer within ten seconds: "The browser does not answer. Look in Load whether it was deleted." `Escape` closes the list, and what the browser answers to a list that was closed is not shown. If the browser does not give the list, it says "Your saves could not be fetched. Close this and press Load again." The list waits for the saves that are under way, ten seconds for all of them together, and then shows what is stored. The list works with mouse and keyboard, and its rows can be read at every [page size](#scope). Without a save the list says "No saves yet. Save puts the machine on the bench away."
4. Building never waits for the browser, during a Save either. What the browser answers late, and what the page says below, does not take the place of words that the player has not had time to read. If a machine cannot be written, or the browser has refused everything from the start, the page says once: "This browser does not keep your machine. A reload loses it." If the player has left that level by then, the sentence names it: "This browser does not keep your machine in "First principles". A reload loses it." The game goes on. A machine that could not be written is tried again at the next change, and after a write that worked, a new failure is told again. A level that opens waits for its machine as long as ten seconds, and from the second one on the page says "Fetching your machine from this browser. One moment." If the browser then has not given it, or refuses it, the level opens as at first: "Your machine here could not be fetched. It may still be in Load." If the device has no room for it now, the level opens as at first too: "Your last machine here is now too large for this device. It is still in Load." In both cases what the player builds from then on is kept, beside the older machine.
5. **A save has to open only in the version of the game that made it** (owner, 31 December 2026). What this version cannot read is never converted, and no change of the game is held back, refused or announced because of older saves. The list leaves such saves out, whoever made them, and one line with a "Delete" of its own says how many there are: "2 saves cannot be opened in this version of the game." If the newest machine kept in a level cannot be read, the level opens as at first: "Your last machine here cannot be opened in this version of the game." The save and the kept machines from before there was a list are deleted unread and not counted.
6. **What the page keeps by itself replaces only an earlier state of the same machine.** A kept machine is written again with each change that the player makes to it. A machine that comes to the bench in any other way gets a place of its own: when the page or a level opens, by a Load, by "Start again", and where a level opens as at first because its machine did not come. So no tab writes over what another has made, and a level opens with the machine that was kept there last, whichever tab made it. The browser keeps the twenty newest for each level and drops older ones by itself. A machine that was not changed after it came to the bench from a kept place takes no second one. Saves of the player are never dropped.

<a id="what-a-part-does"></a>
### 14. What a part does

1. Every part says what it does, in its own `Description`. While the mouse rests on its row in the parts list, or the keyboard has the row, the status line says it: "Battery: Gives power through a power wire. A machine that uses a lot can empty it." On a grey row the reason comes first: "Battery: press Back to building first." and then the description.
2. The panel of a chosen part, placed or fixed, has the same words under the part's name, also in a Run. They stand there whole, and the panel's first controls are in sight without scrolling.
3. A description says what the part does when something happens to it, what it needs for that, and what surprises. It consists of whole plain sentences, follows the rules for the player's words, names sockets as they are named on the bench, and fits the status line of the smallest window.

<a id="lessons"></a>
### 15. Lessons

1. **A Run that did not solve the lesson says why.** When everything on the bench has been at rest for a quarter of a second of the machine's own time, with no timer counting and no clock due to signal, or when the Run is over, the line says what is missing: "Not solved yet: Basketball lies on Basket, not in it. Press Back to building to change the machine." A part that has fallen off does not hold this up. While something still moves the line stays as it is, and words that the player asked for stay until he has had time to read them, and so does the news that another part has fallen off. Only the fall of the goal's own part gives way at once, because the reason says the same. If the machine starts to move again, the sentence goes, with the marks it put on the parts, and the reason is worked out afresh at the next rest. The Free workshop has no goal and no such sentence.
2. The reason comes from the kind of the declared goal (`WorkshopGoalKind`), from what the Run showed and from the titles of the parts, never from the lesson. Every kind has its row in one table.

   | Goal | Reasons |
   | :--- | :--- |
   | `Captured` | The body lies on the target and not in it; it lies on another part or on the bench; it came to rest before it reached the target; it fell off the bench; it was still moving when the Run ended |
   | `ActivatedAfter` | The first part was never set off; the second never came on; it came on too early, with both times, or at the same moment when both times would read the same |
   | `IntegrityBroken` | The part is still whole |

   When several parts on the bench have the title of the goal's part, the title does not say which one is meant. The line then says "the marked Domino", and that part, and no other, is marked until the line says something else or the player goes back to building. Its name stands beside it in the lit box that a connection point has when a click takes it, with a thin line to the part, and it wears the ring of a chosen part. The box covers neither the part nor a panel, moves with the part and the view, and takes no press. A part that the page does not show has no box. Afterwards the chosen part has the ring again. A part that has fallen off cannot be marked, so it is "the Domino that the goal needs".

3. **A solved lesson leads on.** Beside "SOLVED!" stands the button "Next lesson", which opens the next lesson of the list in one press, also out of the Run. The line says: "Solved. Go on to the next lesson, or press Back to building; your machine is still there." After the last lesson there is no button, and the line says: "Solved. That was the last lesson. Press Back to building; your machine is still there."
4. **The list shows the way.** Each lesson has its number, "1. First principles", also in the closed list. The Free workshop stands apart from them at the end. A lesson that the player has solved has a tick, which the browser keeps beside [the kept machines](#kept) and never drops by itself. If the browser does not give the ticks, the list stands without them.
5. The list opens during a Run too. Choosing a level there ends the Run first, as "Back to building" does, and then opens the level. If the machine does not go back to building, the level on the bench stays, and the line says why.
6. "Forgiving" and "Precise" stand at the two ends of the difficulty slider that they mean.
7. **A lesson has its own air.** Each lesson declares its atmosphere, because its task is only sure to be one in that air: in a vacuum a balloon falls. The setting "Atmosphere" shows in the Free workshop only, which keeps the air that the player chose.

<a id="generic"></a>
## Nothing names a part

- Points, names, directions, kinds and needs come from the declared sockets. The words, colour and shape of a kind come from one table over `WorkshopConnectionDomain`. A test over every value of the enum fails when a kind has no row.
- Declared names are plain words for what the socket does for the player ("Power in", "Fire", "Set"), at most three words, never an identifier. The settings of a part have declared names of the same kind ("Time between pulses"), with their unit.
- **One rule decides what fits.** Its first part compares two sockets, its second part looks at the machine. The points that light, the refusal at the finger and the commit use both. Suggestions from the inventory use only the first. The engine is asked when a strand is taken in hand and when the machine changes, not on every frame.

What the engine and the package schema must supply:

| Need | Why | Slice |
| :--- | :--- | :--- |
| An answer to "this construction, minus these connections, plus these: does it fit, or which cause?", and the same for one socket against many | Rules 2.2, 2.3, 3, 4 and 6 | `PLAY-CONNECT-0` |
| One value of a closed enum for each cause in rule 6, with the identities of what was refused and what is in the way | A refusal that does not say who is in the way cannot be shown at the finger. The values are in `WorkshopEditRejection`; the [table of causes](../../_bmad-output/implementation-artifacts/spec-play-connect-0.md#the-refusal) says which case gets which | 0 |
| The connection of each drawn leg, by both sockets | Two ropes may run between the same two parts. `MachineWorld.RopeOf` of the rope lane gives it | `PLAY-STRANDS` |
| A tie that holds any number of ropes, each section between two ties a route of its own | Rule 3.4. A general change of `RopeTopology`; the solver stays | `PLAY-STRANDS` |
| The way between two ties, and a length shared over the legs of a section | Rule 4, "How long a strand is" | `PLAY-LENGTHS` |
| The tensile row of a rope for a cord that has a set length | The same | `PLAY-LENGTHS` |
| A declared material of a strand | A chain beside the rope | `PLAY-CHAIN` |
| `Label` on `ParameterDescriptor`, written by every package and carried by the bundle | A setting has only a key today, and the page shows it | 1a |
| `SocketNeed` on `PortDescriptor`: `Optional` or `Required`, written by every package and carried by the bundle | Rule 7 cannot be derived: a gate with one free input still works | 4 |

The save holds the length on each connection already; it is there for any strand once `PLAY-LENGTHS` is built. Only `PLAY-CHAIN` changes the format, by the material. Undo stays as it is.

<a id="delivery"></a>
## Delivery

The slices of the tools give a player the most. The table lists all slices of connecting; the order after `PLAY-TOOLS` stands below it.

| Slice | Rules | What it deletes |
| :--- | :--- | :--- |
| `PLAY-CONNECT-0` What fits ([spec](../../_bmad-output/implementation-artifacts/spec-play-connect-0.md)) | The engine's part of 2 to 6; nothing new to see | The shared `InvalidConnection` cause; validation by trying the whole machine |
| `PLAY-CONNECT-1a` A sound phone page with plain names ([spec](../../_bmad-output/implementation-artifacts/spec-play-connect-1a.md)) | The words of a part's tools in 1.6, plain names | Identifiers as names and in prompts; "click" in the page's and the lessons' words; the engine's own popup lists; the second scaling of the page |
| `PLAY-NUMBERS` Numbers by touch ([spec](../../_bmad-output/implementation-artifacts/spec-play-numbers.md)) | 10 | The engine's number field; "Apply parameters", "Set" and the settings' "Cancel" |
| `PLAY-TOOLS` The tool bar ([spec](../../_bmad-output/implementation-artifacts/spec-play-tools.md)) | 1, 2, 5, the kinds' marks and colours, a page that fills the window | "Connect", "A to B" and the connecting "Cancel" in the parts panel with their code; rings on selection; the pictures of single sockets; one colour for power and belts; the black bars |
| `PLAY-STRANDS` part 1, Choose and remove ([spec](../../_bmad-output/implementation-artifacts/spec-play-strands.md#part-1)) | 4.1 and 4.6 to 4.9 and 4.11, 5 | The rows "Remove …" and "Cut rope" in a part's panel; the rule that a strand is not taken without its tool |
| `PLAY-STRANDS` part 2, Connect easily ([spec](../../_bmad-output/implementation-artifacts/spec-play-strands.md#part-2)) | 3, 4.2 to 4.5, the kinds' strands | The rule that a tie holds one rope; a change and a step of Undo for each leg |
| `PLAY-LENGTHS` Lengths of ropes, then of cords ([spec](../../_bmad-output/implementation-artifacts/spec-play-lengths.md)) | How long a strand is. Built with the [rope repair](../../_bmad-output/implementation-artifacts/spec-play-move-pulley.md): the way of a rope, and a rope that follows every edit | The names `RopeLength` and `has_rope_length` |
| `PLAY-CHAIN` A hanging chain ([spec](../../_bmad-output/implementation-artifacts/spec-play-chain.md)) | A fifth tool, Chain `5` | The rope without a material |
| `PLAY-CONNECT-3` Reasons, the words only | 6 | Technical refusal texts for connections. Until then the page may show them |
| `PLAY-CONNECT-4` What is missing | 7, `SocketNeed` | |
| `PLAY-CONNECT-6` Help and the bench by keyboard | 8, 9.3 | Lesson hints that explain the controls |
| `PLAY-POSE` Height and turn in a lesson | 11 | Hints that leave the height or the turn to guessing |

Each slice of the tools can be played by itself. A drive chain that turns wheels is the element [EL-201](../planning/elements/EL-201-drive-chain.md) and comes with its engine story.

The order after `PLAY-TOOLS` (1 January 2027): `PLAY-WORDS`, `PLAY-KEEP`, `PLAY-PARTS`, `PLAY-NEXT` part A, `PLAY-STRANDS` part 1, `PLAY-STRANDS` part 2, then two repairs, then `PLAY-NEXT` part B, `PLAY-CONTRAST`, `PLAY-LENGTHS`, `PLAY-FITS`, `PLAY-CUES`, `PLAY-PREPARED`, `PLAY-FOCUS`, then `PLAY-CHAIN` and the rest of the first table. Choosing and removing connections, and connecting them easily, come first among what is open, because the owner asked for it on 1 January 2027. The two repairs, in this order: every strand follows its part while the part is dragged, turned or resized, where it stays behind today and jumps on release; and a rope that is cut at a Pulley in a Run comes free on both sides, where it stays tied to the wheel on one side today.

Nine of them are small slices for what a new player stumbles over ([one contract](../../_bmad-output/implementation-artifacts/spec-play-clear.md)):

| Slice | What it brings | What it deletes |
| :--- | :--- | :--- |
| `PLAY-WORDS` | Plain words in lessons, status line and refusals; the lesson's task on the page when it opens; only points that can begin a strand look like it, and a rope stays in hand at a pulley (1.2, 2.3, 2.6, 3.1) | Two of a lesson's texts and the doubles of three; developers' sentences; a tool that only one part could use with itself |
| `PLAY-KEEP` | [The machine is kept](#13-the-machine-is-kept) | A bench that is empty after a reload or another level; the one save that the next one replaced; the one kept place that tabs shared |
| `PLAY-PARTS` | [What a part does](#what-a-part-does); a connection names its socket; names that can be read; a first pair that shows something (1.5, 1.7, 2.3, 2.7) | Descriptions that nobody could read; the pair that came first in the list |
| `PLAY-NEXT` part A | [Lessons](#lessons): a Run that did not solve the lesson says why, a solved lesson leads to the next, the list shows what is solved; the row at the top on a narrow page; limits in words; a resized part stays standing (1.1, 10.10, 10.11, 12) | A Run that ends with the same sentence whether or not it solved the lesson; a level list that is dead during a Run; the general sentence about a range |
| `PLAY-NEXT` part B | Dashed outlines, rings and arrows explained; refusals that name the tool; names and words that need no schooling | The settings button of a part of the puzzle that promises a change |
| `PLAY-CONTRAST` | [What stands on the bench can be seen](visual-and-ux-design.md#on-the-bench) | Strands without an edge; the pipes' pale wall |
| `PLAY-FITS` | A place that does not fit shows it before the click | The preview that vanishes; the search that begins again under a pointer at rest |
| `PLAY-CUES` | Upright lines, metre marks, the distance to the nearest part | |
| `PLAY-PREPARED` | A lesson that comes with connections already made | Four of the seven connections that "Saved for later" asks for |
| `PLAY-FOCUS` | 9.2 | Controls that `Tab` cannot reach |

Slice 0 is complete when its native acceptance rows pass. Every other slice is complete when its cases pass on the live site with human controls only, with mouse and keyboard at the [page sizes](#scope). The cases, the evidence and the reasons for these choices are in the [working experience document](../../_bmad-output/planning-artifacts/ux-designs/ux-tim-2026-12-24/EXPERIENCE.md).
