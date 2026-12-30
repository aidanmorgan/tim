# Playtest Plan: connecting parts

**Build played:** the live site on 24 December 2026. **Version:** 1.0, 24 December 2026.

## Overview

**Objective.** Can a first-time player connect a rope, a belt, power and a signal without help, see what is connected, change it, and understand a refusal?

**Success.** At least 4 of 5 new players make each of the four connections within 60 seconds, with at most one failed attempt and no help [ASSUMPTION: thresholds]. In the expert count, a connection needs 3 taps or fewer from an unselected part.

**Ignore in this session:** speed on slow phones, pictures of parts, puzzle difficulty.

## Participants

Five people who have not played the game [ASSUMPTION], at least three on an Android phone in Chrome, one of them holding it sideways; at least one with a colour vision deficiency, if one can be found. Nobody from the project. The owner's own play counts as a sixth session.

## Session (25 minutes)

1. **Before (3 min).** "We test the game, not you. Think aloud. I will not help." Ask whether the screen may be recorded.
2. **Play (15 min), Free workshop, one task at a time, in these words:**
   - "Make the motor run." (power)
   - "Make the motor move the conveyor." (belt)
   - "Make the lamp light when something hits the switch." (signal)
   - "Hang the weight from the anchor." (rope)
   - "Hang two weights over the pulley." (rope over a guide)
   - "Take the wire off the motor again."
   - "Try to light the lamp with the battery." (refusal)
3. **After (7 min).** "What did the coloured marks mean?" "What was the first thing you pressed, and why?" "Why would the lamp not take the battery?" "What would you change?"

**Observer:** for each task write the first press, the number of taps, the failed attempts, the time, and the words the player says at a stop. Do not explain. Help only after 3 minutes, and then count the task as failed.

| Task | First press | Taps | Failed attempts | Seconds | Said | Done alone |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| | | | | | | |

## Baseline: what one session on the live site showed

Played by the agent as a new player with taps, clicks and keys only, in the angled view, at 412 × 915, 915 × 412 (touch) and 1440 × 900 (mouse). It knows the code, so its failures are a lower limit. No person has been observed yet.

Taps are counted with the parts already standing and nothing selected.

| Kind | Tried at | Taps today | Taps in the design | What failed or was missing |
| :--- | :--- | :---: | :---: | :--- |
| Rope, two parts | 412 × 915 | 4 | 3, or 1 and a drag | Dragging the weight to the anchor only moves it. Tapping one part and then the other does nothing. After "Connect Tie" nothing changes on the bench. |
| Rope over a pulley | 1440 × 900 | 8 | 4 | Two separate connections. A pulley cannot go into an existing rope: "Ropes cannot branch or attach to an undeclared endpoint." With one half tied the game says "Rope connected."; in Run the weight falls and nothing says why. |
| Belt | 915 × 412, 1440 × 900 | 4 | 3 | "Click a part with a DriveIn socket." The belt is drawn, and the words say "Shaft connected." |
| Power | 915 × 412, 1440 × 900 | 4 | 3 | The motor offers no power connection: it can start only at the battery, and nothing says so. Run without power: nothing moves, no word. |
| Signal | 1440 × 900 | 4 | 3 | Battery to lamp, the first thing a new player tries: "These parts have no matching sockets. Choose another part." The finished strand is a thin pale line that is hard to see on the pale bench. |
| Chain, gas | | | | The game has no such connection today. |
| Removing | 412 × 915, 1440 × 900 | 2 | 2 | A tap on the strand does nothing. The player must select an end part and find "Disconnect". |

**Where to look:** choosing a socket, the partner and the confirmation all happen in the parts panel, on a phone in words about 4 pixels high; the only prompt is a line at the bottom edge.

**Not tried:** a full lesson from start to end, the other gates and timers, a real phone, a person.

## After the session

Sort each stop into: did not see it, did not understand it, could not press it, was refused. A stop seen with two players is repaired before the next slice. Compare the table with the baseline above.
