# Run log: strong parts

Append-only. Nobody reads it fully; a prompt cites the entry it needs.

## Entry 1 — closing repair: which warm state (30 December 2026, implementation owner)

After a kick, the next substep used to start from the grip the kick had pressed up, and a ball kicked on a slope could stop dead. Two repairs were compared: the warm state leaves out the kick wholly, or only the friction impulses do. The second was taken (coordinator, 30 December 2026).

- **Marks, set before the figures:** a build fails when a measure is more than about a third above main in both halves of the seeds, when a kick pays more than its share, or when a slope scene stops dead.
- **Slopes:** both builds give the same scenes, to within 0.01 m in two peak heights, and none stops dead.
- **Scenes:** [the saved probe](../evidence-strong-parts/GainCompare.cs.txt), 1,320 seeds with stores, 700 ticks each. A tick counts when the energy rose by more than 2 % beyond what the stores paid. Main is `3ad98036`. The first build was measured on 660 seeds only.

| first half / second half | main | friction only (taken) |
|---|---|---|
| no kick: ticks | 27 / 25 | 18 / 20 |
| no kick: scenes | 19 / 17 | 16 / 14 |
| no kick: sum | 493 / 244 J | 329 / **336** J |
| no kick: ticks giving one body over 5 m/s | 7 / 5 | 5 / 4 |
| no kick: worst tick | 71.29 J of 216, 48.80 J of 821 | 85.62 J of 174, 65.43 J of 148 |
| no kick: most speed on one body | 15.12 / 19.11 m/s | 8.53 / 19.11 m/s |
| kick tick or next: ticks | 1 / 4 | 2 / 2 |
| kick tick or next: scenes | 1 / 3 | 2 / 1 |
| kick tick or next: sum | 18.9 / 55.9 J | **44.3** / 18.5 J |
| kick tick or next: ticks giving one body over 5 m/s | 1 / 1 | 0 / 0 |
| kick tick or next: worst tick | 18.91 J of 448, 18.54 J of 76 | 31.65 J of 542, 15.40 J of 87 |
| kick tick or next: most speed on one body | 6.59 / 5.12 m/s | 4.78 / 2.12 m/s |
| stores below zero | 0 | 0 |

- **Above main in one half:** the two sums in bold, by 38 % and by 134 %. The second is two ticks against one. Neither is above main in the other half, so the build passes the marks.
- **Kick gains over a window** (the kick tick or the next, and every gaining tick that follows without a break): main 18.9 / 55.9 J, the taken build **110.0** / 18.5 J. 97.4 J of the 110.0 are seed 11.
- **Seed 11, traced:** the taken build gains 31.65, 52.73 and 13.01 J of 542 J in ticks 160 to 162, main nothing. The kick does not make this energy. It falls in tick 159 on another ball (0.96 kg), pays 74.45 J of the 2,772 J offered and gives 73.04 J, in one full pass. With that kick taken out, the three gains are the same to 0.01 J. With the old carry-over from tick 155 or 159 on they are the same too, and from tick 60 on the same to 0.05 J; from tick 40 on or earlier the scene runs another course and the pinch does not arise, as on main. The gain is the known contact fault: a ball of 0.034 kg in the corner of two walls under a ball of 12 kg, with friction rows doing positive work in Relax. It is the sixth saved scene of the [contact slice](../deferred-work.md).
- **Without stores** (400 seeds) both builds give the same figures: 42 ticks in 19 scenes, 624 J in all, at worst 46.65 J of 582 J, at most 20.47 m/s on one body. This fault is on main and goes to its own contact slice ([deferred work](../deferred-work.md)).

## Entry 2 — what the Kick pass's second solve costs (30 December 2026, implementation owner)

Measured on `0fb1950e` against `3ad98036`, whose engine code is identical to main `4c13b518`. The mark was at most a tenth above main. It holds without a kick; for held kicks it is **missed and accepted** (coordinator, 30 December 2026).

- **No kick, windows of 0.25 s over 6 s:** four machines (210 parts in lanes, a 256-body mixed pile, drive and airflow, 200 rolling balls), 24 windows each, one round per build, the least of 3 repeats per tick. In all 96 windows the instruction count is within 0.1 % of main. In every window over 1 ms per tick the time is at most 0.2 % above main.
- **The kick tick alone, main to this slice** (6 alternating rounds, 25 repeats each, least value):

| Kicks | Alone | Beside 200 rolling balls |
|---|---|---|
| 1 free | 30 to 29 µs | 2.33 to 2.39 ms (+3 %) |
| 1 held | 37 to 44 µs (**+20 %**) | 2.34 to 2.36 ms (+1 %) |
| 10 free | 193 to 197 µs (+2 %) | 2.55 to 2.60 ms (+2 %) |
| 10 held | 294 to 359 µs (**+22 %**) | 2.73 to 2.82 ms (+3 %) |
| 10 held on ropes | 0.90 to 1.23 ms (**+36 %**) | 3.33 to 3.74 ms (**+12 %**) |
| 40 free | 0.76 to 0.87 ms (**+14 %**) | 3.29 to 3.45 ms (+5 %) |
| 40 held | 1.23 to 1.64 ms (**+33 %**) | 3.87 to 4.28 ms (**+11 %**) |
| 40 held on ropes | 3.54 to 4.89 ms (**+38 %**) | 6.28 to 7.62 ms (**+21 %**) |

- **Ticks 5 to 40 of the same scenes, on average:** at most 3 % above main, except 10 held kicks on ropes alone, 8 % (120 to 130 µs).
- **Why it is accepted:** the extra cost falls on the single tick of the kick, is at most 1.35 ms of the 8.3 ms a tick has (40 kicks on ropes), and costs nothing in the 96 windows without a kick.
- **Limits:** Debug build, native, one thread; main is represented by `3ad98036`.
- **Seen on the way:** the 256-body pile takes 0.18 to 0.92 s per tick from about 3.5 s on, on main as here ([deferred work](../deferred-work.md)).

## Entry 3 — terminal receipt (written 31 December 2026, playtest lane)

- **Published:** commit `40e465fac9c03b12d92d10b4e76556d68f6c2eeb`, Pages run 52762464242 success, build mark 639342360622459927. SnapshotApproval: not recorded.
- **Live playtest: PASS**, 30 December 2026, with a player's controls only: the first Load after the update, Pinball bumper, Toy cannon, Fan, three lessons, the Balloon and two large saved machines. No page or console error.
