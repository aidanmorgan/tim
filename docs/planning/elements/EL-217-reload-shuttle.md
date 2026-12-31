# EL-217 · Reload shuttle with chamber interlock — named-identity spec

**Current delivery (22 November 2026):** [EL-217 ledger entry](../invest/named-elements.md#element-217), ledgered 21 November 2026; no earlier spec and no legacy to harvest. Values are f32. Tests are native; browser qualification is pending. Repaired 22 November 2026 after the independent audit (`docs/planning/elements/readiness/audits/elements-new-identities.md`, F1, F6, F18–F20). Propagated 23 November 2026 to the [element-spec decisions of 22 November 2026](readiness/owner-decisions-2026-11-22.md).

## 1. Identity and disposition

| Field | Value |
| --- | --- |
| ID / name / type | EL-217 · Reload shuttle with chamber interlock · Mechanical |
| Requirement anchor | [todo-398](../requirements.md#todo-398) (`sequence-task-353`) |
| Ledger entry / owner | [element-217](../invest/named-elements.md#element-217); slice `named-el-217`, no earlier S owner |
| Disposition | **Delivered as a single element in element batch 2.** Not a duplicate of the Linear pusher: it has a pocket, a shutter, an interlock and its own ports. Not a family with EL-241: ports and control law differ. |
| Package | id `reload_shuttle`, directory `elements/ReloadShuttle/` |
| Related | [CAT-039 Linear pusher](CAT-039-linear_pusher.md) (declaration shape), [CAT-016 Cannon](CAT-016-cannon.md), [EL-241 Ball hopper](EL-241-ball-hopper.md) |
| Status | Built with native proof (`ReloadShuttleTests`, rows A1–A10) in element batch 2, 24 December 2026 (contract `_bmad-output/implementation-artifacts/spec-element-batch-2.md`). Independent review and publication are recorded there; browser qualification is pending post-catalogue |

## 2. Declaration

Follows `elements/LinearPusher/LinearPusherElementDeclaration.cs`: a static frame carrying one supplied slider.

- **Interfaces.** `ISliderElement`, `ISupplyElement`, `ISignalElement`, `ISceneGeometryElement`.
- **Static frame (body 0).** A deck whose top is the part's origin, x −1.3 to 1.45 m and 1.2 m wide, with a 0.9 m square drop hole at x 0.45 to 1.35; an inlet collar (square ring, inner 0.8 m, its two end walls 0.12 m thick so that the 0.1 m placement grid has a row on each rim and not on its very edge, up to 1.21 m above the deck; its lower edge is at 0.44 m, just over the pocket, and at 0.81 m on the outlet side, where the ball in the pocket leaves under it) on two posts above the pocket's home at x −0.3; under the hole a back wall, two side rails and a chute sloping 15° down to a **level outlet pad** 0.9 × 0.05 × 1.1 m, x 1.55 to 2.45, 1.195 m below the deck. The pad is the load region, an unrotated box. A ball that cannot leave rests on the pad. Material: restitution 0, friction 0.08, rolling resistance 0.035.
- **Pocket (body 1, dynamic, on the slider).** Two cross walls 0.1 × 0.42 × 1 m, 0.8 m apart, two side rails 0.4 m tall, and a shutter plate 1.2 × 0.06 × 1 m trailing behind the pocket at the wall tops, 0.43 m above the deck. Mass 0.8 kg, the inertia of that compound. The pocket has no floor: the ball rolls on the deck and the walls push it. Frictionless.
- **Slider.** Along +X, limits 0 to 1.2 m, no spring. Drive: `PrismaticTargetSelection.Directional`, `PrismaticInactiveResponse.SelfLock`, stopping acceleration 8 m/s², power bound force × speed: 180 W at the defaults. A default Battery gives 120 W, which is enough at every setting: the full force is there as a stroke starts; on a default Battery a pocket that is then held pushes with at most 120 W ÷ speed. Three settled Cannonballs cost at most 82 J. While it has supply the drive reserves its power bound, so on a shared Battery it takes most of the 120 W: a Powered gate that opens 1.55 m on its own then opens 0.52 m. The description therefore asks for a Battery of its own.

| Parameter | Type, unit | Range | Default | Editor | Reason |
| --- | --- | --- | --- | --- | --- |
| `speed` | Real, m/s | 0.5–2 | 1 | Reject, build-only | A 1.2 s stroke reads as one step |
| `force` | Real, N | 160–240 | 180 | Reject, build-only | Queues of 2 to 5 balls of 6 kg that settle before Send comes on never held the pocket at 120 N or more. At 100 N, 80 N and 60 N some did |
| `minimum_mass` | Real, kg | 0.1–1 | 0.1 | Reject, build-only | The pad sensor sees every supported ball |

| Port | Name shown | Domain | Direction, role | Position (m) | Meaning |
| --- | --- | --- | --- | --- | --- |
| `PowerIn` | Power in | Electrical | Input, PowerIn | (−1.25, −0.06, 0.6) | Supply |
| `AdvanceIn` | Send | Electrical | Input, PowerIn | (−0.22, −0.06, 0.6) | Feed command (a level) |
| `ReturnedIn` | Launcher back | Electrical | Input, PowerIn | (0.8, −0.06, 0.6) | Launcher has returned |
| `HomeOut` | Pocket home | Electrical | Output, Supply | (−0.5, 1.1, 0.6), on the collar | Pocket at home |
| `DeliveredOut` | Pocket out | Electrical | Output, Supply | (2.3, −1, 0.55), on the outlet's rail | Pocket over the outlet |

The three inputs stand a metre apart in a row on the deck's front, and each output stands where the pocket is when it is on. On the opening page every mark therefore keeps its own place (they need 48 pixels between them), so a player tells the five apart by place as well as by name.

- **Signal nodes.** A contact load on the solid deck ("on deck": any mass, assert hold 0.1 s, release hold 0.8 s) says that a ball lies in the pocket. As it asserts it sets a memory, which a passage under the drop hole ("left") resets. A contact load on the outlet pad, minimum mass from `minimum_mass`, release hold 0.6 s, so a ball a wall sends back up the chute still counts as at the outlet; the pocket is still on its way home then, so the hold costs no time.
- **Supply graph.** A ball is aboard when the deck is loaded or the memory is set. `go` = `AdvanceIn` and `ReturnedIn` and a ball aboard and not outlet-loaded. `go` is the drive's positive command, not-`go` the negative one. A logic node has at least two inputs, so each "not" is an exclusive-or with the always-on supply. Without a supply neither command holds and the drive locks. `HomeOut` and `DeliveredOut` are endpoint contacts. No store.
- **Presentation.** Pocket body binding; three lamps on the deck's front edge: the pocket (held slate, moving cyan, blocked gold), a ball aboard (gold), a ball at the outlet (coral).
- **Palette.** Motion, "Reload shuttle"; order 135 (coordinator decision 36, [palette allocation](readiness/palette-allocation.md)).

### Art and solidity

| Node | Mesh | Class | Moved by |
| --- | --- | --- | --- |
| Deck, collar, back wall, chute, side rails | Boxes, cream `#fff8e9` (owner decision 4) | Solid, one box collider each | nothing |
| Posts, legs, five port sockets | Boxes and spheres, navy | Solid | nothing |
| Outlet pad | Box, coral | Solid | nothing |
| Pocket walls, rails, shutter | Boxes, sky blue `#7ebcd4` | Solid, box colliders on body 1 | body pose |
| Three lamps | Discs on the deck's front face | Decorative: printed flat | presentation binding (colour) |

Icon: a rail with an open square pocket and an arrow. It differs from the Linear pusher by the open pocket and the drop hole, not by colour.

### Behaviour and numbers

1. At home the pocket is under the collar; one queued ball drops in and rests on the deck. **Supported balls are 0.62–0.78 m across** (owner decision 8, 22 November 2026: the shuttle feeds singly for balls 0.62–0.78 m, with no size setting): the Basketball (0.68 m), the Soccer ball and the Cannonball (0.64 m), and a Tennis ball set to such a size. These are the balls a Cannon takes. **Smaller balls are not supported**, and the description says so: a Bowling ball (0.56 m) feeds when the queue stands straight, but a leaning queue can wedge between the pocket's wall and the collar at any force, and a Tennis ball (0.5 m) or a Pool ball (0.4 m) leaves two at a time.
2. **Why one ball only.** A second ball dropping from the collar settles beside and above the first, and sinks deepest when the two stand in opposite corners. In a square space of width W = 0.8 m their centres are then up to h = √2 × (W − d) apart across, so the second one's underside is at √(d² − h²): 0.57 m for d = 0.62. The pocket's walls and shutter end at 0.43 m, so the pocket slides out from under it, the shutter closes behind and the collar holds it. The ball leaving still pushes the leaning one up a little on its way, which is what the force is for. A third ball that leans on the second adds its weight, and a queue that has settled holds hardest. The collar holds three balls of 0.62 to 0.64 m, or two of 0.78 m; a further one rolls off, or stops on the collar's rim, where it waits until something moves it. (Earlier shapes jammed: walls of 0.58 m and 0.8 m on a heavy or small second ball; walls of 0.48 m under a collar that ended at 0.81 m all round on Cannonballs that leaned, in half of the queues at 40 N.) For a Bowling ball the underside is at 0.45 m at best, and lower once the pocket moves; three shapes and up to 160 N did not cure that, so its size stays outside the range.
3. When `go` holds, the pocket slides 1.2 m. Over the hole the ball drops to the chute, rolls down it and crosses the outlet pad. A stroke out and home takes about 2.7 s at 1 m/s.
4. **A ball is aboard while it lies on the deck, and until it has fallen through the hole.** Only a ball in the pocket can lie on the deck: a waiting one lies on the shutter, and one that falls down the open hole never settles there. So a stray down the hole changes nothing, the pocket never sets out empty, and a ball placed in the pocket by hand is fed. The 0.1 s keeps out a ball that bounces. The 0.8 s lets the slowest pocket push a ball from the hole's edge clear of the deck. The memory is for a longer cut there: without it the pocket would reverse when the supply is back and wedge the tipped ball against the edge. One case remains: a stray clears the memory while the ball waits, and the supply is then cut for longer than 0.8 s just as that ball tips over the edge. A heavy ball can wedge then, until Reset.
5. While a ball is on the outlet pad `go` is false and the pocket goes home and waits, with the next ball in it. This is the chamber interlock; nothing is deleted.
6. Supply loss mid-stroke: SelfLock holds the pocket where it is, with the ball still on the deck. When the command goes instead, the pocket takes its ball home.
7. A resting shuttle, and a queue resting in its collar, sleep with their island under `ENGINE-ISLANDS-SLEEP`'s general rule ([Physics Core §5.3](../../design/physics-core-and-soa.md#sleep-rule)). The part adds no sleep rule.
8. It works turned about the vertical and on a 10° fall towards the outlet. On a 10° rise a ball stays on the uphill pad and the interlock holds the queue. Upside down or on end it does nothing; its description tells the player that it works only upright.

The requirement's "launcher has returned" is an input, not a sensor in the shuttle: wire `ReturnedIn` from the Linear pusher's `RetractedOut`, or from the supply for a launcher with no return stroke (the Cannon).

## 3. Engine capabilities

| Capability | Mark | Symbol | Test |
| --- | --- | --- | --- |
| Directional supplied slider that self-locks | present | `PrismaticTargetSelection.Directional` | `ReloadShuttleTests.ACutMidStrokeLosesNoBall` |
| Endpoint contacts as outputs | present | `PrismaticContactControl` | `ReloadShuttleTests.TheEndContactsReportHomeAndDelivered` |
| Slider pushing cargo along a surface | present | `ISliderElement` | `ReloadShuttleTests.TwoQueuedBallsLeaveOnePerStroke` |
| Contact-load sensor on an unrotated box of a static frame | present | `SignalContactLoadDescriptor` | `ReloadShuttleTests.ABlockedOutletHoldsTheNextBall` |
| A load's crossing setting, and a passage resetting, a memory that closes a supply contact | present | `SignalThresholdDescriptor`, `SignalPassageDescriptor`, `SignalMemoryDescriptor` | `ReloadShuttleTests.ACutWithTheBallOnTheEdgeOfTheHoleStillFeedsIt` |
| A load contact inverted inside the package and commanding a drive | present | `SupplyLogicDescriptor` | `ReloadShuttleTests.ABlockedOutletHoldsTheNextBall` |
| A supplied drive's work debited from its source within the source's power bound | present | the drive ledger (`ENGINE-ROW-KERNEL`) | `ReloadShuttleTests.ItsSettingsAllFeed` |

Counts: 7 present, 0 untested, 0 narrower, 0 missing.

### Engine conformance (owner addendum, 22 November 2026)

- **Declaration data only.** A static frame, one slider with a supplied directional drive, one passage, a memory, two load sensors, four logic nodes, five contacts and five ports. No element code, callback or engine branch.
- **Generic laws.** One ball per stroke: rigid contact and the declared geometry (item 2). Interlock: the contact-load rule feeding the supply network's logic, which commands the drive law. Self-lock: the drive's inactive response.
- **Three layers.** Colliders (physics): 17 boxes and 5 spheres on body 0 and 5 boxes on the pocket, as hidden `col_` proxies. Visuals: the art nodes, none a collider. Animation: colour bindings read from the committed drive phase, memory and load state; they write nothing back.
- **One-way flow and typing.** Physics → animation → renderer. Port roles, drive selection and phases are enums; values f32.
- **Flat state.** 2 bodies; 27 colliders; 1 prismatic joint; 1 drive; 1 passage; 1 memory; 2 load sensors; 4 logic nodes; 5 contacts; 3 consumers; 0 stores; 1 body-pose and 9 colour bindings.
- **Tests are scenarios.** Every row below runs the production simulation on the package declaration.

## 4. Sources and legacy

- **Requirement.** [todo-398](../requirements.md#todo-398): "Supplied sliding pocket advances one physical queued ball only when chamber is empty and launcher has returned. Show queue, occupied pocket and jam; never delete overflow."
- **Campaign.** Chapter 5 "Ready, Set, Throw!" (levels 41–50); [coverage row](../requirements.md#campaign-element-coverage) "… hopper/escapement, reload shuttle …", shuttle first use 41–50.
- **Legacy.** None.
- **Files harvested.** None.

## 5. Acceptance outline

Tolerances: position ±0.02 m; stall guard 20 s of game time; counts are exact.

| Row | Given / When | Then | Control and boundary | Test |
| --- | --- | --- | --- | --- |
| A1 | Two Balls queued in the collar, supply and both inputs on | The first goes down the hole while the second is still above the deck; then the second follows | Controls: no `AdvanceIn`, or no supply, and none leaves. Boundary: Tennis balls of radius 0.31 and 0.39 m | `ReloadShuttleTests.TwoQueuedBallsLeaveOnePerStroke` |
| A1b | Two balls that fall to opposite sides of the collar, on the lowest force: Cannonballs, and 6 kg balls of 0.62 m and 0.78 m | They go down the hole one at a time | Failure: a pocket that wedges part way out under the waiting ball | `ReloadShuttleTests.AQueueThatLeansToBothSidesNeverJams` |
| A1e | Three Cannonballs settle in the collar, each leaning on the one below, before `AdvanceIn` comes on; the lowest force, at 0.5, 1 and 2 m/s | All three are fed | Failure: a pocket that the queue holds at home, as at 40 N | `ReloadShuttleTests.ASettledQueueOfThreeHeavyBallsIsFed` |
| A1c | A Ball waits in the pocket with `AdvanceIn` off, and another falls straight down the open hole; then `AdvanceIn` comes on | The lamp stays lit and the waiting Ball is fed | Control: no second Ball | `ReloadShuttleTests.ABallDownTheOpenHoleLeavesTheWaitingBallAboard` |
| A1d | An empty pocket, everything on, and a Ball falls down the open hole; a ball reaches the collar later | The pocket stays home for the first, feeds the later one, goes home and stays | — | `ReloadShuttleTests.AnEmptyPocketStaysHomeWhenABallFallsDownTheHole` |
| A2 | `ReturnedIn` from a Linear pusher that is out for 4 s, then comes back | The pocket stays home with its ball, then feeds one | Boundary: 6 kg balls, the second settled as deep as it goes | `ReloadShuttleTests.ItWaitsForTheLauncherToReturn` |
| A3 | Two Cannonballs; the slowest and weakest setting, and the fastest and strongest | Both balls are fed | — | `ReloadShuttleTests.ItsSettingsAllFeed` |
| A4 | Supply cut mid-stroke, then restored; or the command cut instead | The pocket holds within 0.02 m, or goes home; the ball stays on the deck; both balls are fed afterwards | — | `ReloadShuttleTests.ACutMidStrokeLosesNoBall` |
| A4b | Supply cut for 3 s while a Cannonball tips over the hole's edge | It is fed when the supply is back, and the next one after it | Failure: a pocket that reverses and wedges the ball | `ReloadShuttleTests.ACutWithTheBallOnTheEdgeOfTheHoleStillFeedsIt` |
| A5 | A Wall at the end of the pad | The first ball rests on the pad; the pocket goes home and stays for 8 s with the second ball in it | Control: A1, no wall | `ReloadShuttleTests.ABlockedOutletHoldsTheNextBall` |
| A6 | A Ball detector at the outlet counts into a Counter, which through an Electrical Nor holds `AdvanceIn` | With a target of 2, exactly two of three balls leave | Control: target 3, all three | `ReloadShuttleTests.ACounterStopsTheFeed` |
| A7 | Run, Reset mid-stroke, Run; Save, Load | Pocket home, no ball remembered; a further Run delivers again | — | `ReloadShuttleTests.ResetAndASaveKeepTheMachine` |
| A8 | An activation wire into `AdvanceIn`; a shaft into `PowerIn`; each parameter just outside its range | Each refused | — | `ReloadShuttleTests.WrongConnectionsAndSettingsAreRefused` |
| A9 | `HomeOut` and `DeliveredOut` each feed a Motor through one stroke | Each is on only at its own end | — | `ReloadShuttleTests.TheEndContactsReportHomeAndDelivered` |
| A10 | The compiled slider at the default settings | Limits 0 to 1.2 m, no spring, frame (−0.3, 0, 0) along +X, no contact between pocket and frame | — | `ReloadShuttleTests.ItsSliderIsTheAuthoredOne` |

**Integration.** Cannon, Linear pusher, Funnel, Counter, Conveyor, Battery (delivered); EL-241 Ball hopper (chapter 3). A level that places it also needs lesson fixtures bound to a named package (S8).

**Delivery.** Files: the `elements/ReloadShuttle/` package, `CuriousContraptions.tests/ReloadShuttleTests.cs` and the hand-edited registration lists.

## 6. Open questions

1. *How does the shuttle know the launcher's chamber is empty?* Resolved under the standing delegation: by its own outlet pad. The Cannon exposes no occupancy output, and a staged ball that cannot enter the chamber rests on the pad, which is the state that matters.
2. *Trigger kind.* Resolved (D19): a level command, so a Counter or gate can stop it; no pulse input.
3. *Pocket size.* Resolved by owner decision 8, 22 November 2026: the shuttle feeds singly for balls 0.62–0.78 m, with no size setting (the fixed pocket of D13). The Bowling ball (0.56 m) stays outside it.

Needs the owner: nothing.

## Package source binding

**Package:** reload_shuttle.
**Named identity:** [EL-217](../invest/named-elements.md#element-217).
**Acceptance:** [todo-398](../requirements.md#todo-398), [sequence-task-353](../requirements.md#sequence-task-353).
**Mode records:** Configuration=Adjustable.
