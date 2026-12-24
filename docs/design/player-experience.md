# Player Experience: Connecting Parts

This document says how a player connects parts, sees what is connected, changes it and learns why something does not fit. How it looks (colours, marks, strands, sizes) is in [Visual Design & UX](visual-and-ux-design.md#connection-kinds). What a valid connection is stays in the [port compatibility contract](element-packages-and-bundles.md#multi-domain-port-contract).

**The aim:** a player who sees the game for the first time, on a phone or a computer, connects a rope, a belt, power and a signal without help.

**Status:** designed on 24 December 2026 and not built. The [delivery table](#delivery) names the slice that builds each part and the present behaviour that the slice deletes. Until a slice is published, the live game works as that last column says.

## Words

- **Kind:** what a connection carries: power, a signal, a rope, or turning (a belt or shaft). One kind is one `WorkshopConnectionDomain`.
- **Point:** the mark of one socket on the bench. It gives, takes, or does both (a rope end).
- **Strand:** a drawn connection: a wire, a rope or a belt.
- **In hand:** the strand that the player is drawing now.

## Rules

<a id="points"></a>
### 1. A selected part shows its points

1. Selecting a part in Build shows a point for each of its sockets that the present settings make available. A point stands where the socket is, also when the part hides that place, and it has the socket's declared name beside it.
2. A point keeps one size on the screen at every zoom. A press within half a finger's width (24 layout units) of its middle takes it. Points that would stand closer than that move apart, each with a thin line to its true place.
3. Points are the first thing a selected part shows. The rings and arrows for turning and moving appear only after the player chooses Turn or Move, and the points go away while they show. Dragging the part itself still moves it.
4. The tools of a selected part (Move, Turn, Settings, Remove) have words. Where the parts list is a drawer they stand in one row directly above Run, within reach of the thumb that holds the phone.

<a id="drawing"></a>
### 2. Drawing a strand

1. A strand starts at any point, whether it gives or takes. The game puts the giving end first when it makes the connection.
2. **Two presses and one drag are equal.** Press a point and press where it should go, or drag from the point and let go there. Nothing needs a drag, a hover or a second hand.
3. While a strand is in hand, every point that fits is shown and lit on every part. Parts without one fade. The strand runs from its point to the finger or pointer.
4. Near a lit point the strand snaps to it, and the words "<part>: <point>" stand clear of the finger. Letting go there connects.
5. Letting go on the body of a part with one lit point connects to that point. With more than one, the strand stays in hand and only that part's points stay lit, with their names: the player chooses one. The game never chooses between two that fit.
6. A press on empty bench, `Escape`, the Cancel button or a cancelled touch puts the strand away and changes nothing. Two fingers still move the view while a strand is in hand. After a point was pressed and released, one finger does too.
7. Each finished strand is one step of Undo. The status line says what Undo took back.

<a id="ropes"></a>
### 3. Ropes over pulleys

1. A socket that guides a rope (`RopeAttachmentRole.Guide`) passes it on. After the rope reaches one, the strand stays in hand from that socket until it reaches a socket that holds an end. The whole rope is one step of Undo.
2. Putting the strand away at a guide keeps the part already laid. Its loose end counts as [missing](#missing).
3. A guide's point can be dropped on an existing rope. The rope then runs through the guide, between the same two ends, as one step of Undo. Its length is measured again.

<a id="strands"></a>
### 4. A strand can be touched

1. A press on a strand selects it: both ends and their names show, with a Remove button at the middle of the strand. `Delete` does the same.
2. Dragging one of its ends, or pressing the end and then a point, moves only that end. If the new place does not fit, the strand stays as it was.
3. A strand is taken within 22 layout units of its line. Where strands cross, the nearest one is taken, and a further press on the same place takes the next.
4. During Run a selected rope offers Cut in the same place.

<a id="press-order"></a>
### 5. What a press takes

The first of these that lies under the press: a panel or button; a point; an end or the button of the selected strand; a handle of Move or Turn; a part; a strand; the empty bench.

<a id="refusals"></a>
### 6. Why it does not fit

1. The reason stands at the finger or pointer and on the status line, in the panel that refused edits already use. It names the part and says what it takes. A second line names at most two parts of the present inventory that would fit, found from their declared sockets.
2. The strand stays in hand after a refusal, so that the player can go on to another part.
3. The engine gives one typed cause for each reason. The words belong to the cause. No text of an exception is shown.

| Cause | Words |
| :--- | :--- |
| No socket of this kind | "Signal lamp takes a signal, not power." and "Impact switch and Delay give a signal." |
| The part has no sockets | "Ramp has nothing to connect." |
| Both give, or both take | "Both of these give power. One has to take it." |
| The socket is taken | "Electric motor already gets power from Battery." |
| A rope end is taken | "A rope is already tied here." |
| These two are already connected | "These are already connected." |
| The part itself | "A part cannot be connected to itself." |
| A lasting signal into an input for a short one | "Delay needs a short signal. Latch gives one that stays on." |
| A second signal beside a lasting one | "This input already follows a signal that stays on." |
| A loop that cannot settle | "This would switch itself on and off for ever." |
| A rope that closes a ring | "A rope needs two ends." |
| A rope too short or too long | "These are too close for a rope." / "These are too far apart for a rope." |
| A power store that cannot feed this | "<part> cannot run on stored power." |

<a id="missing"></a>
### 7. What is still missing

1. A package declares for each socket whether its part does nothing without it. While such a socket has no connection, a small open mark of its kind stays on the part in Build and in Run, also when the part is not selected. A press on the mark starts a strand from it.
2. Run always starts. If something is missing, the status line names the first one: "Electric motor has no power."
3. The mark says only that nothing is connected there. It does not say how to solve a puzzle.

<a id="help"></a>
### 8. Help without words

1. The first time a selected part has a point that fits another part on the bench, and the player does nothing for three seconds, a drawn hand shows one drag between the two. It plays twice at most and ends at any press. It is never shown again on that device after the player has made a connection. With reduced motion it is one still picture.
2. After a part is put down beside a part it fits, one pale dashed strand offers the connection for a socket that is still missing. A press on it connects. Any other press puts it away. It is offered only when exactly one neighbour within 3 m fits, so it never makes a choice for the player.

<a id="keyboard"></a>
### 9. Keyboard

On the bench, `Tab` and `Shift+Tab` go from part to part, then with `Enter` into the points of the selected part. `Enter` takes the point in hand, `Tab` then goes through the lit points only, and `Enter` connects. `Escape` goes one step back. The words beside a point are the words a pointer would show.

<a id="generic"></a>
## Nothing names a part

- Points, names, directions, kinds and needs come from the declared sockets. The words, colour and shape of a kind come from one table with one row for each connection domain. A new domain without a row does not build.
- Declared names are plain words for what the socket does for the player ("Power in", "Fire", "Set"), at most three words, never an identifier.
- **One rule decides what fits.** The query that lights points, the refusal at the finger and the commit use the same engine validation. The query answers once when a strand is taken in hand and again when the machine changes, not on every frame.

What the engine and the package schema must supply:

| Need | Why |
| :--- | :--- |
| A query: for one socket and the present machine, each other socket with "fits" or a typed cause | Rules 2.3, 2.5 and 6 |
| One value of a closed enum for each cause in the table of rule 6 | Today `WorkshopEditRejection.InvalidConnection` covers most of them |
| `SocketNeed` on `PortDescriptor`: `Optional` or `Required`, written by every package and carried by the bundle | Rule 7 cannot be derived: a gate with one free input still works |

Ropes over guides, moving an end and Undo use the present connection records.

<a id="delivery"></a>
## Delivery

| Slice | Rules | What it deletes |
| :--- | :--- | :--- |
| `PLAY-CONNECT-1` Points and drawing | 1, 2, 5, plain names | The "Connect" and "A to B" buttons in the parts panel; rings on selection; identifiers as names |
| `PLAY-CONNECT-2` Strands | 4, the kinds' look | The "Disconnect" and "Cut rope" buttons; one colour for power and belts |
| `PLAY-CONNECT-3` Reasons | 6 | Technical refusal texts for connections; the shared `InvalidConnection` cause |
| `PLAY-CONNECT-4` What is missing | 7 | |
| `PLAY-CONNECT-5` Ropes over pulleys | 3 | |
| `PLAY-CONNECT-6` Help and keyboard | 8, 9 | Lesson hints that explain the controls |

A slice is complete when its cases pass on the live site with human controls only, at 412 × 915 and 915 × 412 with touch and at 1440 × 900 with a mouse. The cases, the evidence and the reasons for these choices are in the [working experience document](../../_bmad-output/planning-artifacts/ux-designs/ux-tim-2026-12-24/EXPERIENCE.md).
